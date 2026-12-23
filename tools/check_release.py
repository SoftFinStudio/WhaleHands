# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Audit the Git index and confirm that the offline demo is synthetic.

Use only on a reviewed checkout: regenerating the demo imports local Python code.
A successful run does not review ownership or prior commits.
"""
import hashlib
from pathlib import Path, PurePosixPath
import posixpath
import re
import subprocess
import sys
from urllib.parse import unquote

ROOT = Path(__file__).resolve().parents[1]
TOP = {".gitattributes", ".gitignore", "LICENSE", "NOTICE.md", "README.md",
       "CONTRIBUTING.md", "tools/check_release.py", "Game/FILES.txt"}
SECRET = re.compile(
    r"(?i)(?:[a-z]:[\\/](?:users|windows|wb|home)[\\/]|/(?:home|users)/|"
    r"\b(?:sk-|gh[pousr]_|github_pat_)[a-z0-9_-]{22,}|"
    r"-----BEGIN [A-Z ]*PRIVATE KEY-----|data:(?:image|video|audio)/)"
)


def require(ok, reason):
    if not ok:
        raise SystemExit(reason)


def index_files():
    def git(*args, data=None):
        return subprocess.run(["git", *args], cwd=ROOT, check=True, input=data,
                              stdout=subprocess.PIPE).stdout
    items = {}
    for entry in git("ls-files", "--stage", "-z").split(b"\0"):
        if not entry:
            continue
        meta, path = entry.split(b"\t", 1)
        mode, oid, stage = meta.split()
        name = path.decode("utf-8")
        require(mode == b"100644" and stage == b"0", f"Unexpected mode or conflict: {name}")
        require(name.isascii() and re.fullmatch(r"[A-Za-z0-9_./~-]+", name)
                and ".." not in name and not name.startswith("/"), f"Unexpected path: {name}")
        items[name] = oid
    require(len({p.lower() for p in items}) == len(items), "Case collision")
    blobs = git("cat-file", "--batch", data=b"".join(v + b"\n" for v in items.values()))
    result = {}
    pos = 0
    for name, expected in items.items():
        header = blobs.index(b"\n", pos)
        actual, kind, size = blobs[pos:header].split()
        require(kind == b"blob" and actual == expected and int(size) < 512000, f"Bad blob: {name}")
        data = blobs[header+1:header+1+int(size)]
        pos = header + int(size) + 2
        require(b"\0" not in data and b"\r" not in data, f"Not LF text: {name}")
        local = ROOT / name
        require(local.resolve() == local and local.read_bytes().replace(b"\r\n", b"\n") == data,
                f"Working copy and index differ: {name}")
        result[name] = data.decode("utf-8")
    return result


def main():
    files = index_files()
    expected = set(TOP)
    for folder, manifest in [("Game", "FILES.txt"), ("handtracking", "tools/files.txt")]:
        rows = files[folder+"/"+manifest].splitlines()
        require(rows and len(set(rows)) == len(rows), f"Invalid {folder} manifest")
        expected.update(folder+"/"+r for r in rows)
    require(set(files) == expected, f"Unexpected or missing files: {sorted(set(files)^expected)}")
    for name, text in files.items():
        suffix = PurePosixPath(name).suffix
        if name.startswith("Game/"):
            require(suffix in {".cs",".py",".md",".hlsl",".shader"} or name=="Game/FILES.txt",
                    f"Unexpected game file: {name}")
        if suffix in {".py",".cs",".hlsl",".shader",".html"}:
            require("SPDX-License-Identifier: LicenseRef-MITNC-1.0" in "\n".join(text.splitlines()[:2]),
                    f"Missing license identifier: {name}")
        require(not SECRET.search(text), f"Inspect possible private data: {name}")
        if name != "handtracking/demo/index.html":
            require(not re.search(r"[A-Za-z0-9+/]{300,}", text), f"Inspect embedded data: {name}")
        links = []
        if suffix in {".shader", ".hlsl"}:
            links = [p for p in re.findall(r'#include\s+"([^"]+)"', text) if not p.startswith("Packages/") and p != "UnityCG.cginc"]
        if suffix == ".md":
            links = [unquote(p.split("#")[0]) for p in re.findall(r'\]\(([^) ]+)\)', text)
                     if not p.startswith(("https://","http://","#"))]
        for item in links:
            key = posixpath.normpath(posixpath.join(posixpath.dirname(name), item))
            require(key in files or any(p.startswith(key+"/") for p in files), f"Broken link {name} -> {item}")
    require(files["LICENSE"] == files["handtracking/LICENSE"] == files["handtracking/unity/LICENSE.md"],
            "License mismatch")
    sys.path.insert(0, str(ROOT/"handtracking"))
    from tools.release import inputs
    from whalehands.viewer import page
    hands = inputs()
    regenerated = page(offline=True)
    require(regenerated == hands["demo/index.html"], "Offline samples differ from deterministic generator")
    print(f"OK: {len(files)} text files, {len(hands)} hand-tracking inputs, "
          f"{len(files['Game/FILES.txt'].splitlines())} game inputs")
    print("Synthetic viewer SHA-256:", hashlib.sha256(regenerated).hexdigest())


if __name__ == "__main__":
    main()
