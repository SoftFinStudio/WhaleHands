# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Synthetic geometry and loss/reacquisition tests. No camera or model required."""
import unittest
from importlib.util import find_spec
from types import SimpleNamespace

import numpy as np

if find_spec("cv2") is None:
    raise unittest.SkipTest("Stereo image tests require OpenCV")

import cv2

from whalehands.tracking.hybrid_motion import FingerMotion, CHAINS, norm
from whalehands.tracking.rigid_palm import _RigidWristSlot
from whalehands.tracking.stereo_images import StereoImages


class HybridTests(unittest.TestCase):
    def setUp(self):
        rig = SimpleNamespace(rect_intrinsics=dict(fx=700., fy=700., cx=640., cy=480.),
                              size=(1280,960), baseline_mm=65.)
        self.m = FingerMotion(rig)
        self.p = np.zeros((21,3))
        self.p[:,2] = .48
        self.p[1:,0] = np.repeat(np.arange(-2,3)*.02,4)
        self.p[1:,1] = np.tile([.07,.10,.12,.14],5)
        self.uv = self.p[:,:2]*self.m.f/.48 + self.m.c
        self.r = self.uv - [self.m.fb/.48,0]

    def feed(self, t=1., right=True):
        self.m.observe(t, self.uv, self.r if right else None, np.zeros(21),
                       self.p[0], self.p)

    def test_correct_direction_preserve_lengths(self):
        self.uv[8,0] += 15
        self.r[8,0] += 15
        self.feed()
        result=self.m.apply(self.p,1.016,self.p[0],True)
        self.assertGreater(result[8,0], self.p[8,0])
        self.assertGreater(self.m.stereo_points,15)
        np.testing.assert_allclose(norm(np.diff(result[CHAINS],axis=1)),
                                   norm(np.diff(self.p[CHAINS],axis=1)),atol=1e-10)

    def test_palm_registration_is_rigid_and_bounded(self):
        self.uv[1:,0] += 20
        self.r[1:,0] += 20
        for i in range(8):
            self.feed(1+i/60)
        self.assertLessEqual(np.linalg.norm(self.m.turn),.145001)
        self.assertGreater(np.linalg.norm(self.m.turn),.01)
        result=self.m.apply(self.p,1.13,self.p[0],True)
        np.testing.assert_array_equal(result[0], self.p[0])
        np.testing.assert_allclose(norm(result[1::4]-result[0]),norm(self.p[1::4]-self.p[0]))
        np.testing.assert_allclose(norm(np.diff(result[CHAINS],axis=1)),norm(np.diff(self.p[CHAINS],axis=1)))

    def test_missing_bad_and_expired(self):
        self.feed(right=False)
        self.assertEqual(self.m.stereo_points,0)
        self.feed(.96)
        self.assertEqual(self.m.ts,1.)
        self.uv[4,0] = np.nan
        self.feed(1.02)
        self.assertEqual(self.m.ts,1.)
        self.assertTrue(np.isfinite(self.m.apply(self.p,1.04,self.p[0],False)).all())
        np.testing.assert_array_equal(self.m.apply(self.p,1.2,self.p[0],True),self.p)
        self.assertEqual(self.m.weight,0)
        self.m.reset()
        self.assertIsNone(self.m.target)

    def test_bad_epipolar_match(self):
        self.r[:,1] += 20
        self.feed()
        self.assertEqual(self.m.stereo_points,0)

    def test_lead_cap_stop_reversal_loss(self):
        self.feed()
        # Isolate rigid prediction from the direction correction under test above.
        self.m.enabled = False
        for i,x in enumerate([0.,.016,.032,.016,.016,.032,.048]):
            wrist=self.p[0]+[x,0,0]
            o=self.m.apply(self.p,1+i*.016,wrist,i!=6)
            if i==2:
                self.assertAlmostEqual(self.m.predicted_mm,9.)
            if i in (0,1,3,4,6):
                self.assertEqual(self.m.predicted_mm,0)
            self.assertAlmostEqual(np.linalg.norm(o[4]-o[8]), np.linalg.norm(self.p[4]-self.p[8]))

    def test_desk_guard_and_disable(self):
        self.feed()
        for i in range(3):
            o=self.m.apply(self.p,1+i*.016,self.p[0]+[0,0,i*.01],True,
                           np.array([0,0,.485]), np.array([0,0,-1.]))
        self.assertAlmostEqual(self.m.predicted_mm,0)
        self.m.enabled=False
        self.m.horizon=0
        np.testing.assert_array_equal(self.m.apply(self.p,1.048,self.p[0]+[0,0,.03],True),self.p)

    def test_reacquire_large_displacement(self):
        tracker=_RigidWristSlot("Right",700.,700.,640.,480.,.065)
        tracker.active=True
        tracker.wrist_uv=np.array([310.,460.])
        tracker.disp_sm=94.
        tracker._measure_direct_wrist_disp=lambda *args,**kwargs:(97.,4,.92,1)
        tracker._seed_skin_features=lambda *args:None
        bgr=np.zeros((960,1280,3),dtype=np.uint8)
        for i in range(2):
            tracker.fuse_left_scout(self.uv,bgr,bgr[:,:,0],bgr[:,:,0],0.,1+i*.016)
        self.assertTrue(np.isfinite(tracker.wrist_3d).all())
        self.assertEqual(tracker._big_err_cnt,0)


class ParallelImageTests(unittest.TestCase):
    def test_original_rectification_with_padded_views(self):
        w, h = 137, 103  # uneven stripe boundaries
        y, x = np.indices((h, w), dtype=np.float32)
        rig = SimpleNamespace(size=(w, h), m1x=x+.27, m1y=y-.31, m2x=x-.19, m2y=y+.58)
        prep = StereoImages(rig)
        self.addCleanup(prep.close)
        raw = np.random.default_rng(310).integers(0, 256, (h, 2*w, 3), dtype=np.uint8)
        left, right = raw[:, :w], raw[:, w:]
        rl = cv2.remap(left, rig.m1x, rig.m1y, cv2.INTER_LINEAR)
        rr = cv2.remap(right, rig.m2x, rig.m2y, cv2.INTER_LINEAR)
        color, gray_r, gray_l = prep.prepare(left, right)
        # Overwrite the input and start the next job before consuming frame one.
        raw.fill(0)
        prep.prepare(left, right)
        np.testing.assert_array_equal(color, rl)
        np.testing.assert_array_equal(gray_l, cv2.cvtColor(rl, cv2.COLOR_BGR2GRAY))
        np.testing.assert_array_equal(gray_r, cv2.cvtColor(rr, cv2.COLOR_BGR2GRAY))
        self.assertRaises(ValueError, prep.prepare, left[:, :-1], right)
        self.assertRaises(ValueError, prep.prepare, left, right[:, :, 0])


if __name__=='__main__':
    unittest.main()
