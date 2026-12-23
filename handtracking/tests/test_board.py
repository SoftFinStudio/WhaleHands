# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Offline stereo calibration on projected synthetic ChArUco boards."""
import contextlib
import io
from pathlib import Path
import re
import tempfile
import unittest
import xml.etree.ElementTree as ET

import numpy as np

from whalehands import board

try:
    import cv2
except ImportError:
    cv2 = None


def _rasterize(svg):
    """Render the actual marker rectangles in SVG units for a round-trip check."""
    root = ET.fromstring(svg)
    path = root.findall("{http://www.w3.org/2000/svg}path")[-1]
    image = np.full((1050, 1470), 255, dtype=np.uint8)
    for rect in re.findall(r"M(\d+) (\d+)h(\d+)v(\d+)H\d+Z", path.attrib["d"]):
        x, y, w, h = map(int, rect)
        image[y:y+h, x:x+w] = 0
    return image


def _project_pairs(folder):
    pattern = _rasterize(board.board_svg())
    h, w = pattern.shape
    source = np.float32([[0, 0], [w, 0], [w, h], [0, h]])
    corners = np.float32([[-.105, -.075, 0], [.105, -.075, 0],
                          [.105, .075, 0], [-.105, .075, 0]])
    camera = np.array([[720., 0., 384.], [0., 720., 270.], [0., 0., 1.]])
    rng = np.random.default_rng(41)
    for i in range(18):
        rotation = rng.uniform([-.42, -.52, -.20], [.42, .52, .20])
        center = rng.uniform([-.04, -.05, .46], [.10, .05, .69])
        views = []
        for offset in (0., .065):
            projected, _ = cv2.projectPoints(corners, rotation, center - [offset, 0., 0.],
                                             camera, None)
            warp = cv2.getPerspectiveTransform(source, projected.reshape(4, 2))
            view = cv2.warpPerspective(pattern, warp, (768, 540), borderValue=255)
            views.append(cv2.GaussianBlur(view, (3, 3), .7))
        ok, raw = cv2.imencode(".png", np.hstack(views))
        if not ok:
            raise RuntimeError("Synthetic pair encoding failed")
        raw.tofile(folder / f"{i:02d}.png")


@unittest.skipUnless(hasattr(getattr(cv2, "aruco", None), "CharucoDetector"),
                     "Optional OpenCV ChArUco support is missing")
class TestBoard(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.folder = Path(temp.name)

    def call(self, *args):
        with contextlib.redirect_stdout(io.StringIO()), contextlib.redirect_stderr(io.StringIO()):
            return board.main([str(v) for v in args])

    def test_board_size_and_detection(self):
        from whalehands.vision.calib import make_board, detect_charuco
        svg = board.board_svg()
        attrs = ET.fromstring(svg).attrib
        self.assertEqual((attrs["width"], attrs["height"]), ("297mm", "210mm"))
        image = _rasterize(svg)
        result = detect_charuco(np.pad(image, 40, constant_values=255), make_board())
        self.assertEqual(len(result[1]), 24)
        with self.assertRaises(ValueError):
            board.board_svg(50)

    def test_offline_solve_and_load(self):
        from whalehands.vision.calib import StereoCalib
        _project_pairs(self.folder)
        target = self.folder / "stereo.json"
        self.assertEqual(self.call("calibrate", "--input", self.folder, "--output", target), 0)
        result = StereoCalib.load(str(target))
        self.assertEqual(result.image_size, (768, 540))
        self.assertAlmostEqual(result.baseline_mm, 65, delta=3)
        self.assertLess(result.rms_stereo, 1.)
        reversed_order = self.folder / "reversed.json"
        self.assertEqual(self.call("calibrate", "--input", self.folder, "--output",
                                   reversed_order, "--swap"), 2)
        self.assertFalse(reversed_order.exists())

    def test_rejects_bad_images(self):
        target = self.folder / "bad.json"
        for i in range(12):
            (self.folder / f"{i}.png").write_bytes(b"")
        self.assertEqual(self.call("calibrate", "--input", self.folder, "--output", target), 2)
        self.assertFalse(target.exists())

    def test_existing_output_is_untouched(self):
        for command, filename in [("generate", "board.svg"), ("calibrate", "stereo.json")]:
            target = self.folder / filename
            target.write_bytes(b"previous output")
            args = ["--input", self.folder] if command == "calibrate" else []
            self.assertEqual(self.call(command, "--output", target, *args), 2)
            self.assertEqual(target.read_bytes(), b"previous output")


if __name__ == "__main__":
    unittest.main()
