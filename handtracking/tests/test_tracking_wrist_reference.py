# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Deterministic camera-free tests for reference correction and association."""
from types import SimpleNamespace
import unittest

import numpy as np

from whalehands.tracking.wrist_reference import WristReference


class ReferenceTests(unittest.TestCase):
    def setUp(self):
        self.ref = WristReference(SimpleNamespace(
            rect_intrinsics=dict(fx=696., cx=640., cy=480.),
            size=(1280, 960), baseline_mm=65.))
        self.joints = np.zeros((21, 3))
        self.joints[:, 2] = .5
        self.joints[[5, 9, 13, 17], 2] += [.036, .018, -.018, -.036]
        self.left = np.tile([640., 480.], (21, 1))
        self.right = self.left.copy()
        self.right[:, 0] -= self.ref.fb/self.joints[:, 2]

    def observe(self, t=1.):
        self.ref.observe(t, (self.left, self.right), self.joints, .5)

    def test_reentry_after_bad_depth_seed(self):
        self.right[0, 0] -= 64.  # Wrong feature matched at the wrist
        self.right[5, 1] += 16.  # Fails the vertical check
        self.observe()
        bad = np.array([.1, .1, .72])
        np.testing.assert_allclose(self.ref.initial(1.02, bad), [0., 0., .50], atol=1e-8)
        np.testing.assert_equal(self.ref.initial(1.10, bad), bad)

    def test_near_field_consensus_needs_two_observations(self):
        self.right[:, 1] += 9.
        self.observe()
        self.assertFalse(self.ref.paired)
        self.observe(1.025)
        self.assertTrue(self.ref.paired)
        self.assertTrue(self.ref.provisional)
        self.assertAlmostEqual(self.ref.z, .5)
        # Relaxed vertical checks must not snap a newly acquired slot.
        seed = np.array([0., 0., .65])
        np.testing.assert_equal(self.ref.initial(1.03, seed), seed)
        self.right[:, 1] += 20.
        self.observe(1.05)
        self.assertFalse(self.ref.paired)

    def test_stationary_wrist_rejects_width_change_alone(self):
        self.left[[5, 9, 13, 17], 1] += 80.
        self.left[[5, 17], 0] += [-45., 45.]
        for i in range(9):
            self.left[[5, 17], 0] += [-2., 2.]
            # A changing apparent width alone cannot validate bad raw depth.
            ts = 1.+i/60.
            self.ref.observe(ts, (self.left, None), self.joints, .50-.004*i)
        self.assertLess(self.ref.reach_ts, 0)
        self.assertLess(self.ref.lift_ts, 0)

    def test_clipped_correspondences_cannot_vote(self):
        self.right[[0, 5, 9], 0] = 3.
        self.observe()
        self.assertFalse(self.ref.paired)
        last = np.array([0., 0., .5])
        self.assertIs(self.ref.initial(1.01, last), last)

    def test_single_detection_spike_and_invalid_palm(self):
        self.observe()
        self.left[:, 0] += 250
        self.observe(1.02)
        self.assertEqual(self.ref.ts, 1.)
        self.left[:, 0] -= 248
        self.observe(1.04)
        self.assertEqual(self.ref.ts, 1.04)
        self.left[9, 0] = np.nan
        self.observe(1.06)
        self.assertTrue(np.isfinite(self.ref.palm_v).all())
        self.assertEqual(self.ref.ts, 1.04)

    def test_stale_and_reset(self):
        self.observe()
        self.ref.velocity[:] = .9
        _, _, xy, depth = self.ref.constrain(1.12, np.array([0., 0., .5]),
                                            np.ones(2)*.1, .15, 1., 1., 0., False)
        self.assertLessEqual(xy, .035)
        self.assertLessEqual(depth, .025)
        np.testing.assert_array_equal(self.ref.velocity, np.zeros(3))
        self.ref.reset()
        self.assertIsNone(self.ref.centre)
        self.assertIsNone(self.ref.z)
