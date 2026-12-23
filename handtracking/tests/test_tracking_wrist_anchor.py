# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Offline regression tests for wrist stabilization. No camera, GPU or UDP."""
import unittest
from importlib.util import find_spec

if find_spec("cv2") is None:
    raise unittest.SkipTest("Stereo wrist tests require OpenCV")

import cv2
import numpy as np

from whalehands.tracking.wrist_anchor import StereoWristAnchor


class WristTests(unittest.TestCase):
    def setUp(self):
        self.fx = 696.
        self.fb = self.fx * .065
        self.guard = StereoWristAnchor(self.fx)
        rng = np.random.default_rng(38)
        noise = rng.integers(20, 232, (240, 480), dtype=np.uint8)
        self.patch = cv2.GaussianBlur(noise, (5,5), .95)
        self.origin = np.array([0., 0., .50])

    def test_false_depth_and_shape_translation(self):
        # Stationary appearance in both eyes, bogus 60 mm forward jump plus
        # 20 mm of fitted translation, followed by recovery.
        uv = np.array([290.,120.])
        err = []
        for i in range(36):
            jump = 9 <= i <= 23
            measured = self.origin + [0.,0.,-.060 if jump else 0.]
            bias = np.array([.012,0.,-.016]) if jump else np.zeros(3)
            desired = measured + bias
            output = self.guard.adjust(1+i/60, (self.patch,self.patch), uv,
                                       self.fb/measured[2], 0., measured, bias, desired)
            err.append(np.linalg.norm(output-self.origin))
        self.assertLess(max(err),.001)

    def trajectory(self, direction, speed):
        self.guard.reset()
        error = []
        for i in range(44):
            dist = min(.3,max(0,(i-10)/60.))*speed
            xyz = self.origin + np.array(direction)*dist
            uv = xyz[:2]*self.fx/xyz[2]+[290,120]
            d = self.fb/xyz[2]
            images = []
            for x in (uv[0],uv[0]-d):
                scale = .5/xyz[2]
                m = np.array([[scale,0,x-240*scale],[0,scale,uv[1]-120*scale]])
                images.append(cv2.warpAffine(self.patch,m,(480,240)))
            output = self.guard.adjust(1+i/60,images,uv,d,0.,xyz,np.zeros(3),xyz)
            error.append(np.linalg.norm(output-xyz))
        return max(error), error[-1]

    def test_pure_depth_no_left_wrist_displacement(self):
        for sign in [-1,1]:
            for speed in [.02,.05,.10,.25,.50]:
                with self.subTest(sign=sign,speed=speed):
                    peak,end = self.trajectory([0,0,sign],speed)
                    self.assertLess(peak,.004)
                    self.assertLess(end,.001)

    def test_lateral_movement_and_stop(self):
        for speed in [.02,.10,.25,.50]:
            peak,end = self.trajectory([1,0,0],speed)
            self.assertLess(peak,.003)
            self.assertLess(end,.0015)

    def test_lost_texture_and_reentry(self):
        blank = np.zeros_like(self.patch)
        for i in range(40):
            xyz = self.origin+[0,0,.035 if i>5 else 0]
            p = self.guard.adjust(1+i/60,(blank,blank),np.array([9.,12.]),
                                  80.,0.,xyz,np.zeros(3),xyz)
        np.testing.assert_allclose(p,xyz,atol=.001)
        self.assertEqual(self.guard.state,'weak')
        p = self.guard.adjust(3.,(blank,blank),np.array([290.,120.]),90.,
                              0.,self.origin,np.zeros(3),self.origin)
        np.testing.assert_array_equal(p,self.origin)
        self.assertEqual(self.guard.state,'init')


if __name__ == '__main__':
    unittest.main()
