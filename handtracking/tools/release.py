# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Build portable source, Unity, and optional Python archives using an explicit, reviewed file list."""
from __future__ import annotations

import argparse
from email.parser import BytesParser
import gzip
import hashlib
from io import BytesIO
import json
from pathlib import Path, PurePosixPath
import re
import shutil
import subprocess
import tarfile
from tempfile import TemporaryDirectory
import zipfile

ROOT = Path(__file__).resolve().parents[1]
DISALLOWED = re.compile(
    r"(?i)(?:[a-z]:[\\/](?:users|wb|home)[\\/]|/(?:Users|home)/|"
    r"\b(?:sk|ghp)[-_][a-z0-9_-]{24,}|-----BEGIN [A-Z ]*PRIVATE KEY-----)"
)


def inputs(root=ROOT):
    root = root.resolve()
    files = {}
    manifest = root / "tools/files.txt"
    if manifest.resolve() != manifest:
        raise ValueError("Linked file list")
    for key in manifest.read_text(encoding="utf-8").splitlines():
        p = PurePosixPath(key)
        if (not key or p.is_absolute() or key != p.as_posix()
                or ".." in p.parts or "\\" in key or ":" in key or key in files):
            raise ValueError(f"Unexpected path: {key}")
        path = root / key
        if path.resolve() != path or not path.is_file():
            raise ValueError(f"Missing or linked input: {key}")
        if key not in {"LICENSE", ".gitignore", ".gitattributes", "unity/package.json",
                       "tools/files.txt", "pyproject.toml"} and p.suffix not in {
                ".py", ".md", ".html", ".asmdef", ".cs", ".shader", ".meta"}:
            raise ValueError(f"Review this file before including: {key}")
        data = path.read_text(encoding="utf-8")
        if DISALLOWED.search(data):
            raise ValueError(f"Review possible private content in {key}")
        files[key] = data.encode("utf-8")
    verify_license(files)
    return files


def verify_license(files):
    if files["LICENSE"] != files["unity/LICENSE.md"]:
        raise ValueError("License copies differ")
    body = files["LICENSE"]
    spdx = b"LicenseRef-MITNC-1.0"
    marker = b"SPDX-License-Identifier: " + spdx
    # Allow only the project attribution to differ from the upstream template.
    normalized = re.sub(rb"(?m)^Copyright \(c\) [0-9]{4} [^\n]+$", b"Copyright (c) 2026 The Shop", body, count=1)
    upstream_sha256 = "2090f6c6012b88de074e5c60de0a0fcd54bccae4b6250be747ebe0e90c9dfb71"
    if hashlib.sha256(normalized).hexdigest() != upstream_sha256:
        raise ValueError("Expected the original MITNC-1.0 terms")
    if json.loads(files["unity/package.json"]).get("license") != "SEE LICENSE IN LICENSE.md":
        raise ValueError("Check Unity license metadata")
    config = files["pyproject.toml"].splitlines()
    if b'license = "' + spdx + b'"' not in config or b'license-files = ["LICENSE"]' not in config:
        raise ValueError("Check Python license metadata")
    for key, data in files.items():
        if key.endswith((".py", ".cs", ".shader", ".html")):
            header = b"<!-- " + marker + b" -->" if key.endswith(".html") else (
                b"# " if key.endswith(".py") else b"// ") + marker
            if header not in data.splitlines()[:2]:
                raise ValueError(f"Check license header in {key}")
        if key.endswith(".html") and b'<pre lang="en">' + body + b'</pre>' not in data:
            raise ValueError(f"Check complete license in {key}")


def versions(files):
    package = json.loads(files["unity/package.json"])
    release = package.get("version", "")
    match = re.fullmatch(r"(\d+\.\d+\.\d+)-preview\.(\d+)", release)
    if package.get("name") != "org.whalehands.unity" or not match:
        raise ValueError("Unexpected Unity package metadata")
    py = f"{match[1]}a{match[2]}"
    if (f'version = "{py}"'.encode() not in files["pyproject.toml"].splitlines()
            or f'__version__ = "{py}"'.encode() not in files["whalehands/__init__.py"].splitlines()):
        raise ValueError("Unity and Python version mismatch")
    return release, py


def portable(files, dest):
    release, _ = versions(files)
    prefix = "WhaleHands-" + release
    src = dest / (prefix + ".zip")
    unity = dest / ("org.whalehands.unity-" + release + ".tgz")
    with zipfile.ZipFile(src, "w") as z:
        for key, data in sorted(files.items()):
            zi = zipfile.ZipInfo(prefix + "/" + key)
            zi.create_system = 3
            zi.external_attr = 0o100644 << 16
            z.writestr(zi, data, compress_type=zipfile.ZIP_DEFLATED)
    # Fix the gzip header too. tarfile's w:gz otherwise includes wall time.
    with unity.open("wb") as f, gzip.GzipFile(
            fileobj=f, mode="wb", filename="", mtime=0, compresslevel=9) as gz, \
            tarfile.open(mode="w", fileobj=gz) as tar:
        for key, data in sorted(files.items()):
            if key.startswith("unity/"):
                info = tarfile.TarInfo("package/" + key[6:])
                info.size = len(data)
                tar.addfile(info, BytesIO(data))
    return [src, unity]


def verify_python(files, wheel, sdist):
    """Reject missing, changed, duplicate, or unlisted files after the build."""
    _, py = versions(files)
    name = "whalehands-" + py
    dist = name + ".dist-info/"
    expected_wheel = {k: v for k, v in files.items() if k.startswith("whalehands/")}
    expected_wheel[dist + "licenses/LICENSE"] = files["LICENSE"]
    metadata = {dist + k for k in ("METADATA", "WHEEL", "RECORD", "entry_points.txt")}
    with zipfile.ZipFile(wheel) as z:
        names = [entry.filename for entry in z.infolist() if not entry.is_dir()]
        if len(names) != len(set(names)) or set(names) != set(expected_wheel) | metadata:
            raise ValueError("Unexpected wheel contents")
        for key, data in expected_wheel.items():
            if z.read(key) != data:
                raise ValueError("Changed wheel file: " + key)
        wheel_meta = z.read(dist + "METADATA")
    expected_sdist = {name + "/" + k: v for k, v in files.items()}
    pkg_info = name + "/PKG-INFO"
    with tarfile.open(sdist, "r:gz") as tar:
        members = [entry for entry in tar if not entry.isdir()]
        if (any(not entry.isfile() for entry in members)
                or len(members) != len(expected_sdist) + 1
                or {entry.name for entry in members} != set(expected_sdist) | {pkg_info}):
            raise ValueError("Unexpected source distribution contents")
        for key, data in expected_sdist.items():
            if tar.extractfile(key).read() != data:
                raise ValueError("Changed source distribution file: " + key)
        source_meta = tar.extractfile(pkg_info).read()
    for data in (wheel_meta, source_meta):
        headers = BytesParser().parsebytes(data, headersonly=True)
        if (headers["Name"] != "whalehands" or headers["Version"] != py
                or headers["License-Expression"] != "LicenseRef-MITNC-1.0"
                or headers["License-File"] != "LICENSE"):
            raise ValueError("Unexpected Python package metadata")


def python_packages(files, stage):
    uv = shutil.which("uv")
    if not uv:
        raise RuntimeError("Install uv 0.11.x to build the Python packages offline")
    _, py = versions(files)
    # uv's own include globs and Git ignore rules are not a privacy boundary.
    source = stage / "source"
    source.mkdir()
    for key, data in files.items():
        path = source / key
        path.parent.mkdir(exist_ok=True, parents=True)
        path.write_bytes(data)
    subprocess.run([uv, "build", "--offline", "--no-python-downloads", "--no-config",
                    "--no-cache", "--out-dir", str(stage.resolve())],
                   cwd=source, check=True)
    wheel = stage / f"whalehands-{py}-py3-none-any.whl"
    sdist = stage / f"whalehands-{py}.tar.gz"
    verify_python(files, wheel, sdist)
    return [wheel, sdist]


def build(root, dest, with_python=False):
    files = inputs(root)
    if dest.resolve() != dest.absolute():
        raise ValueError("Refusing a linked output directory")
    dest.mkdir(parents=True, exist_ok=True)
    outputs = []
    with TemporaryDirectory(dir=dest) as temp:
        stage = Path(temp)
        paths = portable(files, stage)
        if with_python:
            paths.extend(python_packages(files, stage))
        for path in paths:
            outputs.append(path.replace(dest / path.name))
    return outputs


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--python", action="store_true",
                        help="Also build and verify Python packages via offline uv")
    args = parser.parse_args()
    for path in build(ROOT, ROOT / "dist", args.python):
        print(hashlib.sha256(path.read_bytes()).hexdigest(), path.name)


if __name__ == "__main__":
    main()
