# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""An end-to-end Hybrid example with a moving textured plane and two synthetic views."""
from importlib.util import find_spec
from types import SimpleNamespace
import unittest

import numpy as np

if find_spec("cv2") is None:
    raise unittest.SkipTest("Stereo image tests require OpenCV")

from whalehands.tracking.hybrid_motion import CHAINS, FingerMotion
from whalehands.tracking.rigid_palm import RigidStereoPalmTracker
from whalehands.tracking.wrist_anchor import StereoWristAnchor


class StereoTests(unittest.TestCase):
    def setUp(self):
        self.rig = SimpleNamespace(
            rect_intrinsics=dict(fx=650., fy=650., cx=320., cy=240.),
            baseline_mm=60., v_offset=0., size=(640, 480))
        self.palms = RigidStereoPalmTracker(self.rig)
        self.motion = FingerMotion(self.rig, prediction_ms=0)
        self.anchor = StereoWristAnchor(650., rig=self.rig)
        noise = np.random.default_rng(17).integers(-40, 41, (480, 640, 1))
        self.texture = (np.array([80, 126, 177]) + noise).astype(np.uint8)
        self.pixels = np.tile([320., 190.], (21, 1))
        self.pixels[1:, 0] += np.repeat([-60., -30., 0., 30., 60.], 4)
        self.pixels[1:, 1] += np.tile([75., 110., 130., 155.], 5)

    def views(self, dx):
        left = np.roll(self.texture, dx, axis=1)
        return left, np.roll(left, -80, axis=1)

    def test_combined_flow_disparity_fingers_and_reference(self):
        # Pose prior belongs to the wrist frame. Camera and model files are unnecessary.
        z = self.motion.fb / 80.
        prior = np.zeros((21, 3))
        prior[:, :2] = (self.pixels - self.pixels[0]) * z / self.motion.f
        lengths = np.linalg.norm(np.diff(prior[CHAINS], axis=1), axis=2)
        outputs = []
        for i in range(12):
            t = 1. + i / 60.
            left, right = self.views(2 * i)
            state = self.palms.step_frame(left, right, t)["Right"]
            if i % 3 == 0:
                captured = t
                a = self.pixels + [2 * i, 0.]
                b = a - [80., 0.]
                self.assertTrue(self.palms.fuse_left_scout(
                    "Right", a, left, right, t, pts_r_rect=b, scout_ts=captured))
                at_capture = self.palms.slots["Right"].lookup_wrist3d_at(captured)
                self.motion.observe(captured, a, b, np.zeros(21), at_capture, prior)
            if i == 0:
                # The first detection seeds the slot for the next frame.
                self.assertFalse(state.active)
                continue
            self.assertTrue(state.active)
            self.assertGreaterEqual(state.inliers, 4)
            self.assertGreaterEqual(state.ncc_hits, 2)
            self.assertEqual(state.source, "flow_ncc")
            np.testing.assert_allclose(state.wrist_uv, self.pixels[0] + [2*i, 0], atol=.3)
            self.assertLess(abs(state.z_m - z), .02)

            wrist = state.wrist_3d
            reliable = state.source == "flow_ncc" and state.ncc_hits >= 2
            pose = self.motion.apply(prior + wrist, t, wrist, reliable)
            anchor = self.anchor.adjust(
                t, self.palms.gray_pair, state.wrist_uv, state.disp_px, self.rig.v_offset,
                wrist, np.zeros(3), pose[0], palm=pose, scout=(a, b), scout_ts=captured)
            pose = pose + (anchor - pose[0])
            np.testing.assert_allclose(np.linalg.norm(np.diff(pose[CHAINS], axis=1), axis=2),
                                       lengths, atol=1.e-10)
            outputs.append(pose[0])
        self.assertGreater(self.motion.stereo_points, 15)
        self.assertGreater(outputs[-1][0] - outputs[0][0], .006)
        self.assertLess(np.ptp(np.array(outputs)[:, 2]), .02)

    def test_freeze_then_migrate_and_deactivate(self):
        left, right = self.views(0)
        self.palms.step_frame(left, right, 1.)
        self.assertTrue(self.palms.fuse_left_scout(
            "Left", self.pixels, left, right, 1., pts_r_rect=self.pixels - [80., 0.]))
        frozen = self.palms.step_frame(left, right, 1.02, freeze_slots={"Left"})["Left"]
        self.assertEqual(frozen.source, "flow_hold")
        self.assertEqual(frozen.ncc_hits, 0)
        self.palms.migrate_slot("Left", "Right")
        states = self.palms.step_frame(left, right, 1.04, freeze_slots={"Right"})
        self.assertFalse(states["Left"].active)
        self.assertTrue(states["Right"].active)
        np.testing.assert_array_equal(frozen.wrist_3d, states["Right"].wrist_3d)
        self.palms.deactivate("Right")
        states = self.palms.step_frame(left, right, 1.06)
        self.assertFalse(any(s.active for s in states.values()))
