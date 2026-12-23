# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Two-hand replay edge cases, without a GPU, camera or model files."""
import unittest
from types import SimpleNamespace

import numpy as np

from whalehands.tracking.hand_association import PairHistory, SIDES


def hand(x, side):
    pts = np.tile([float(x), 310.], (21, 1))
    pts[5::4, 1] -= 95.
    return SimpleNamespace(points=pts, label=side, score=.98)


class AssociationTests(unittest.TestCase):
    def setUp(self):
        self.history = PairHistory(1280)

    def frame(self, t, xs, labels=SIDES, proposal=None, stereo=True):
        left = [hand(x, s) for x, s in zip(xs, labels)]
        right = [hand(x-88, s) if stereo else None for x, s in zip(xs, labels)]
        ev = [(1 if h.label == 'Right' else -1)*(2 if stereo else 1) for h in left]
        return self.history.resolve(t, left, right, list(proposal or labels), ev)

    def test_single_hand_keeps_existing_assignment(self):
        for t in (0., .03, .08):
            self.assertEqual(self.frame(t, [600], ['Left'], ['Right']), (['Right'], set()))

    def test_both_palms_roll_and_detector_reorders(self):
        self.frame(0., [920, 520])
        for t in (.02, .04, .06, .08):
            self.assertEqual(self.frame(t, [521, 921]), (['Right', 'Left'], set()))
        self.assertEqual(self.frame(.10, [920, 520]), (list(SIDES), set()))

    def test_crossing_tracks_do_not_depend_on_screen_half(self):
        for i in range(13):
            offset = 175 - 30*i
            self.assertEqual(self.frame(i*.025, [640+offset, 640-offset],
                                        proposal=SIDES[::-1] if i else SIDES),
                             (list(SIDES), set()))

    def test_overlap_handoff_and_return(self):
        self.frame(0., [795, 521])
        for t in (.02, .06, .12, .19, .25):
            self.assertEqual(self.frame(t, [522], ['Right']), (['Right'], set()))
        self.assertEqual(self.frame(.27, [790], ['Left'], ['Right']), (['Left'], set()))
        self.assertEqual(self.frame(.29, [527, 791], SIDES[::-1], SIDES),
                         (['Right', 'Left'], set()))

    def test_one_bad_crop_does_not_discard_the_good_hand(self):
        self.frame(0., [920, 520])
        self.assertEqual(self.frame(.02, [922, 100], stereo=False), (['Left', None], set()))
        self.assertEqual(self.frame(.04, [924, 530]), (list(SIDES), set()))

    def test_repeated_far_observation_requests_fresh_shape(self):
        self.frame(0., [920, 520])
        self.frame(.02, [920, 110], stereo=False)
        self.assertEqual(self.frame(.04, [920, 113], stereo=False), (list(SIDES), {'Right'}))

    def test_after_split_consistent_stereo_votes_can_fix_bad_initial_ids(self):
        self.frame(0., [920, 520], labels=SIDES[::-1])
        for i in range(1, 8):
            self.assertEqual(self.frame(i*.02, [920, 520]), (list(SIDES[::-1]), set()))
        self.assertEqual(self.frame(.16, [920, 520]), (list(SIDES), set(SIDES)))
        self.assertEqual(self.frame(.18, [920, 520]), (list(SIDES), set()))

    def test_old_track_does_not_take_over_on_noisy_single_view(self):
        self.frame(0., [690, 600])
        # The left wrist goes missing. The right wrist moves toward its old
        # location and jitters for a frame without a second camera vote.
        for i in range(1, 8):
            self.assertEqual(self.frame(.02*i, [600 + 7*i], ['Right'], stereo=False),
                             (['Right'], set()))
        self.assertEqual(self.frame(.16, [689], ['Right'], ['Left'], stereo=False),
                         (['Right'], set()))

    def test_close_pass_protection_does_not_delay_ordinary_single_hand(self):
        self.frame(0., [1000, 350])
        self.assertEqual(self.history.grace, .65)
        for i in range(1, 10):
            self.frame(i*.1, [355], ['Right'])
        self.assertEqual(self.frame(1., [352], ['Left']), (['Left'], set()))
        self.frame(2., [735, 600])
        self.assertGreater(self.history.grace, 1.)
        for i in range(1, 10):
            self.frame(2.+i*.1, [600], ['Right'])
        self.assertEqual(self.frame(3., [602], ['Left']), (['Right'], set()))

    def test_no_permanent_switch_from_persistent_single_camera_error(self):
        self.frame(0., [880, 380])
        for i in range(1, 22):
            self.assertEqual(self.frame(i*.02, [880, 380], labels=SIDES[::-1], stereo=False),
                             (list(SIDES), set()))

    def test_unrelated_outliers_cannot_confirm_each_other(self):
        self.frame(0., [930, 320])
        self.assertEqual(self.frame(.02, [935, 610], stereo=False), (['Left', None], set()))
        self.assertEqual(self.frame(.04, [609, 322], stereo=False), ([None, 'Right'], set()))
        self.assertEqual(self.frame(.06, [930, 325]), (list(SIDES), set()))

    def test_empty_then_reenter_forgets_old_positions(self):
        self.frame(0., [920, 520])
        self.assertEqual(self.frame(.05, []), ([], set()))
        self.assertEqual(self.frame(.38, [520, 920]), (list(SIDES), set()))
