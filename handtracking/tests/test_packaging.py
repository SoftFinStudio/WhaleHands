# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Offline regression tests for the portable archives and staged Python builds."""
from pathlib import Path
import shutil
import tarfile
from tempfile import TemporaryDirectory
import unittest
import zipfile

from tools import release


class PackagingTests(unittest.TestCase):
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.work = Path(temp.name).resolve()
        self.source = self.work / "handtracking"
        self.dest = self.work / "dist"
        self.files = release.inputs()
        for key, data in self.files.items():
            path = self.source / key
            path.parent.mkdir(exist_ok=True, parents=True)
            path.write_bytes(data)
        # Synthetic placeholders catch accidental use of broad package globs.
        for key in ("tests/extra.avi", "docs/desk.json", "whalehands/vision/local.task",
                    "whalehands/unlisted.py", "demo/private.png", "unity/private.cs"):
            (self.source / key).write_bytes(b"unlisted test placeholder")

    def test_deterministic_archives_match_manifest(self):
        paths = release.build(self.source, self.dest)
        first = [p.read_bytes() for p in paths]
        self.assertEqual(first, [p.read_bytes() for p in release.build(self.source, self.dest)])
        src, tgz = paths
        self.assertEqual(tgz.read_bytes()[4:8], bytes(4))
        with zipfile.ZipFile(src) as z:
            contents = {p.partition("/")[2]: z.read(p) for p in z.namelist()}
            self.assertEqual(self.files, contents)
        with tarfile.open(tgz) as tar:
            actual = {m.name: tar.extractfile(m).read() for m in tar}
            expected = {"package/" + k[6:]: v for k, v in self.files.items() if k.startswith("unity/")}
            self.assertEqual(expected, actual)

    def test_version_mismatch_stops_packaging(self):
        (self.source / "whalehands/__init__.py").write_bytes(
            self.files["whalehands/__init__.py"].replace(b"__version__", b"__missing__"))
        with self.assertRaisesRegex(ValueError, "version mismatch"):
            release.build(self.source, self.dest)

    @unittest.skipUnless(shutil.which("uv"), "Offline Python packaging requires uv 0.11.x")
    def test_python_build_uses_only_the_manifest(self):
        _, _, wheel, sdist = release.build(self.source, self.dest, with_python=True)
        with zipfile.ZipFile(wheel) as z:
            self.assertEqual({p for p in z.namelist() if p.startswith("whalehands/") and not p.endswith("/")},
                             {k for k in self.files if k.startswith("whalehands/")})
        with tarfile.open(sdist) as tar:
            self.assertEqual({m.name.partition("/")[2] for m in tar if m.isfile()},
                             set(self.files) | {"PKG-INFO"})
        with zipfile.ZipFile(wheel, "a") as z:
            z.writestr("whalehands/unlisted.py", b"test placeholder")
        with self.assertRaisesRegex(ValueError, "Unexpected wheel contents"):
            release.verify_python(self.files, wheel, sdist)
