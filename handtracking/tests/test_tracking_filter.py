# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Metric, identified landmarks. No camera, model or OpenCV required."""
import unittest

import numpy as np

from whalehands.tracking import HandFilter


def open_hand():
    points = np.zeros((21, 3))
    points[:, 2] = .54
    points[1:, 0] = np.repeat(np.linspace(-.04, .04, 5), 4)
    points[1:, 1] = np.tile([-.06, -.09, -.11, -.13], 5)
    return points


class FilterTests(unittest.TestCase):
    def setUp(self):
        self.filter = HandFilter()
        self.p = open_hand()

    def test_owned_results_and_independent_tracks(self):
        left, right = self.p.copy(), self.p + [.15, 0., 0.]
        first = self.filter.update(1., {"Left": left, "Right": right})
        self.assertEqual(first["Left"].joints.dtype, np.float64)
        left.fill(0.)
        first["Left"].joints.fill(.8)
        second = self.filter.update(1.04, {"Right": right})
        np.testing.assert_array_equal(second["Left"].joints, self.p)
        np.testing.assert_allclose(second["Right"].joints, right)
        self.assertTrue(second["Left"].coast)
        self.assertAlmostEqual(second["Left"].score, .6)
        self.assertFalse(second["Right"].coast)
        self.assertEqual(second["Right"].score, 1.)
        self.assertNotIn("Left", self.filter.update(1.1, {"Right": right}))

    def test_reentry_and_reset(self):
        self.filter.update(1., {"Left": self.p, "Right": self.p})
        self.filter.reset("Left")
        self.assertEqual(set(self.filter.update(1.02, {})), {"Right"})
        self.assertEqual(self.filter.update(1.11, {}), {})
        shifted = self.p + [.25, 0., 0.]
        new = self.filter.update(1.12, {"Right": shifted})
        np.testing.assert_array_equal(new["Right"].joints, shifted)
        self.filter.reset()
        self.assertEqual(self.filter.update(0., {}), {})

    def test_explicit_short_or_disabled_hold(self):
        for hold in [0., .02]:
            tracker = HandFilter(hold_s=hold)
            tracker.update(0., {"Left": self.p})
            self.assertEqual(tracker.update(.02, {}), {})
            shifted = self.p + [.25, 0., 0.]
            new = tracker.update(.04, {"Left": shifted})
            self.assertFalse(new["Left"].coast)
            np.testing.assert_array_equal(new["Left"].joints, shifted)

    def test_invalid_observations_expire(self):
        self.filter.update(0., {"Left": self.p})
        for i, value in enumerate([np.nan, np.inf, 0., -.1]):
            bad = self.p.copy()
            bad[4, 2] = value
            hand = self.filter.update(.02 * (i+1), {"Left": bad})["Left"]
            self.assertTrue(hand.coast)
            np.testing.assert_array_equal(hand.joints, self.p)
        self.assertEqual(self.filter.update(.11, {"Left": bad}), {})

    def test_validation_preserves_previous_packet(self):
        for hold in [-.01, np.inf, np.nan]:
            with self.assertRaises(ValueError):
                HandFilter(hold)
        self.filter.update(1., {"Left": self.p})
        for t in [.99, 1., np.nan, np.inf]:
            with self.assertRaises(ValueError):
                self.filter.update(t, {})
        for packet in [{"Left": self.p + .02, "Right": self.p[:20]}, {"left": self.p}]:
            with self.assertRaises(ValueError):
                self.filter.update(1.01, packet)
        result = self.filter.update(1.01, {})
        np.testing.assert_array_equal(result["Left"].joints, self.p)

    def test_suppress_single_jump_and_confirm_relocation(self):
        self.filter.update(1., {"Left": self.p})
        moved = self.p + [.28, -.05, 0.]
        self.assertTrue(self.filter.update(1.02, {"Left": moved})["Left"].coast)
        back = self.filter.update(1.04, {"Left": self.p})["Left"]
        self.assertFalse(back.coast)
        np.testing.assert_allclose(back.joints, self.p)
        self.assertTrue(self.filter.update(1.06, {"Left": moved})["Left"].coast)
        confirmed = self.filter.update(1.08, {"Left": moved})["Left"]
        self.assertFalse(confirmed.coast)
        np.testing.assert_allclose(confirmed.joints, moved)

    def test_jitter_and_translation_lag(self):
        for fps in [30, 60, 120]:
            with self.subTest(fps=fps):
                self.filter.reset()
                noise = np.random.default_rng(14).normal(0., .002, (2 * fps, 3))
                raw = self.p + noise[:, None, :]
                wrists = [self.filter.update(i / fps, {"Right": p})["Right"].joints[0]
                          for i, p in enumerate(raw)]
                self.assertLess(np.std(wrists, axis=0).mean(), np.std(noise, axis=0).mean() * .7)
                self.filter.reset()
                for i in range(fps):
                    t = i / fps
                    x = np.clip((t - .2) * .6, 0., .15)
                    moved = self.p + [x, 0., 0.]
                    hand = self.filter.update(t, {"Left": moved})["Left"]
                    self.assertFalse(hand.coast)
                    self.assertLess(abs(hand.joints[0, 0] - x), .009)
                    # Whole-hand translation should preserve relative positions.
                    np.testing.assert_allclose(hand.joints - hand.joints[0], self.p - self.p[0])

    def test_finger_curl_does_not_drag_other_fingers(self):
        self.filter.update(0., {"Left": self.p})
        curled = self.p.copy()
        curled[6:9, 2] += [.01, .02, .03]
        result = self.filter.update(.02, {"Left": curled})["Left"]
        np.testing.assert_allclose(result.joints, curled)
