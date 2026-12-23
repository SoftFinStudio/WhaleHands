# SPDX-License-Identifier: LicenseRef-MITNC-1.0
from types import SimpleNamespace
from unittest import TestCase

import numpy as np

from whalehands import synthetic
from whalehands.pipeline import SIDES, Profile
from whalehands.vision.d1 import D1Refiner
from whalehands.vision.solve import StereoTracker, match

K = dict(fx=720., fy=720., cx=640., cy=480., width=1280)
B = .065


def project(p, dx=0.):
    return (p[:, :2] - [dx, 0.]) * 720 / p[:, 2:] + [640., 480.]


def eye(pose, dx=0.):
    return [SimpleNamespace(points=project(hand, dx), score=.99, label=side)
            for side, hand in zip(SIDES, pose)]


class VisionTests(TestCase):
    def test_stereo_matching(self):
        p = synthetic.rest()[0]
        left = eye(p)
        right = eye(p, B)[::-1]
        paired = match(left, right, K["fx"] * B, K["width"])
        self.assertIs(paired[0], right[1])
        self.assertIs(paired[1], right[0])
        self.assertEqual(match(left, [], 46.8, 1280), [None, None])
        self.assertEqual(match([], right, 46.8, 1280), [])
        right[0].points[:, 1] += 120.
        self.assertIsNone(match(left, right, 46.8, 1280)[1])

    def test_known_camera_and_both_hands_to_calibration(self):
        p = synthetic.rest()[0]
        tracker = StereoTracker(K, B)
        frames = []
        for i in range(40):
            h, _ = tracker.update(i / 30, eye(p), eye(p, B)[::-1])
            frames.append(np.array([h[k] for k in SIDES]))
        self.assertLess(np.median(np.linalg.norm(frames[-1] - p, axis=-1)), .003)
        profile = Profile.fit(frames[20:], "sim")
        self.assertLess(abs(profile.desk.camera_height_m - .46), .015)
        self.assertEqual(tracker.update(1.38, eye(p), [])[0], {})

    def test_d1_reduces_pose_bias(self):
        p = synthetic.rest()[0, 0]
        prior = p + [.005, -.003, .004]
        refiner = D1Refiner(720, 720, 640, 480, B, 1280)
        for _ in range(9):
            result = refiner.refine(prior, project(p), project(p, B))
        self.assertLess(np.linalg.norm(result-p), np.linalg.norm(prior-p) / 3)
        self.assertTrue(np.isfinite(refiner.refine(prior, project(p))).all())
        with self.assertRaises(ValueError):
            refiner.refine(p, np.full((21, 2), np.nan))
        with self.assertRaises(ValueError):
            refiner.refine(p[:, :2], project(p))

    def test_camera_workflow_without_camera(self):
        from pathlib import Path
        from tempfile import TemporaryDirectory
        from unittest.mock import patch
        from contextlib import redirect_stdout
        import io
        try:
            import cv2
        except ImportError:
            self.skipTest("OpenCV is optional")
        from whalehands.__main__ import main
        from whalehands.vision.calib import StereoCalib
        from whalehands.vision import stream
        intr = [[720., 0., 640.], [0., 720., 480.], [0., 0., 1.]]
        config = StereoCalib((1280, 960), intr, [0.]*5, intr, [0.]*5,
                             np.eye(3).tolist(), [[-B], [0.], [0.]], 0., 0., 0., B * 1000)
        stable = synthetic.rest()[0]
        def source(a, rig, stack):
            for i in range(98):
                t = i / 20
                gesture = stable.copy()
                if a.check_motion:
                    gesture[1] += synthetic.MOUNT[1] * .10 * synthetic.ease(t, 2., 3.)
                yield t, eye(gesture), eye(gesture, B)
        with TemporaryDirectory() as folder, patch.object(stream, "frames", source):
            path = Path(folder)
            rig = config.save(path / "stereo.json")
            profile = path / "desk.json"
            args = ["track", "--model", "unused.task", "--camera", "0", "--stereo",
                    str(rig), "--profile", str(profile), "--no-udp", "--fast"]
            with redirect_stdout(io.StringIO()) as log:
                main(args + ["--calibrate"])
                before = Profile.load(profile)
                main(args + ["--new-player"])
                self.assertEqual(before.desk.to_dict(), Profile.load(profile).desk.to_dict())
                main(args + ["--check-motion", "lift"])
                self.assertIn("cross-axis", log.getvalue())
