# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Prevent partial license changes across distribution formats."""
import unittest

from tools.release import inputs, verify_license
from whalehands.viewer import page


class ReleaseTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.files = inputs()

    def test_viewer_has_full_terms_online_and_offline(self):
        for html in (page(), self.files["demo/index.html"]):
            self.assertIn(self.files["LICENSE"], html)
            self.assertIn(b'id="terms"', html)

    def test_reject_inconsistent_terms_headers_or_metadata(self):
        for key in ("unity/LICENSE.md", "unity/package.json", "pyproject.toml",
                    "demo/index.html", "whalehands/viewer.html", "whalehands/__main__.py",
                    "unity/Runtime/TrackedHand.cs"):
            with self.subTest(key=key), self.assertRaises(ValueError):
                broken = self.files.copy()
                broken[key] = b"{}"
                verify_license(broken)

    def test_reject_modified_template_even_if_copies_match(self):
        changed = {k: v.replace(b"Anthropic", b"Example") for k, v in self.files.items()}
        with self.assertRaisesRegex(ValueError, "original MITNC"):
            verify_license(changed)
