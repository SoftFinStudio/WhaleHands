# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Synthetic calibration tests. No camera, weight files or local settings."""
import json
import unittest

import numpy as np

from whalehands.calibration import (
    CalibrationError, DeskFrame, PlayerProfile, fit_desk, fit_player, validate_motion,
)


def _camera(pitch=60, roll=0, yaw=0):
    p, r, y = np.deg2rad([pitch, roll, yaw])
    up = np.array([0., -np.cos(p), -np.sin(p)])
    forward = np.array([0., np.sin(p), -np.cos(p)])
    right = np.cross(forward, up)
    camera = np.array([.025, .465, .16])
    roll_matrix = np.array([[np.cos(r), -np.sin(r), 0],
                            [np.sin(r), np.cos(r), 0], [0, 0, 1]])
    yaw_matrix = np.array([[np.cos(y), 0, np.sin(y)], [0, 1, 0],
                           [-np.sin(y), 0, np.cos(y)]])
    axes = yaw_matrix @ np.stack([right, up, forward]) @ roll_matrix
    return -camera @ axes, axes


def _hands(scale=1.0):
    # Independent anatomical left and right hands, each with a 66 mm palm.
    hand = np.array([[0, 0], [27, 15], [41, 36], [52, 61], [60, 80],
                     [33, 74], [34, 103], [36, 124], [38, 144],
                     [0, 80], [0, 112], [0, 138], [0, 162],
                     [-18, 78], [-20, 108], [-21, 130], [-23, 154],
                     [-33, 74], [-37, 96], [-40, 110], [-43, 126]], dtype=float)
    pose = np.zeros((2, 21, 3))
    pose[:, :, (0, 2)] = hand * (.001 * scale)
    pose[1, :, 0] *= -1
    pose[:, :, 0] += np.array([[-.100], [.100]])
    pose[:, :, 1] = .011
    pose[:, :, 2] -= .0612 * scale
    return np.repeat(pose[None], 36, axis=0)


def _capture(hands, mount=None):
    origin, axes = _camera() if mount is None else mount
    return origin + hands @ axes


class TestCalibration(unittest.TestCase):
    def setUp(self):
        self.flat = _capture(_hands())
        self.desk = fit_desk(self.flat)
        self.player = fit_player(self.desk, self.flat)

    def test_mount_and_signed_metric_coordinates(self):
        for pitch, roll, yaw in [(32, 12, 18), (60, 0, 0), (84, -16, 24)]:
            with self.subTest(pitch=pitch):
                mount = _camera(pitch, roll, yaw)
                desk = fit_desk(_capture(_hands(), mount))
                probes = np.array([[-.045, -.002, .095], [.020, .19, -.04]])
                self.assertAlmostEqual(desk.camera_height_m, .465)
                self.assertAlmostEqual(np.linalg.det(desk.axes), -1.)
                np.testing.assert_allclose(desk.transform(_capture(probes, mount)), probes,
                                           atol=1e-8)

    def test_noisy_measurements_and_outliers(self):
        rng = np.random.default_rng(198)
        data = self.flat + rng.normal(0, .0025, self.flat.shape)
        data[:4, 1] = np.nan
        data[4:7, :, :, 0] -= .062
        data[:, 0, 4, 2] += .033
        desk = fit_desk(data)
        self.assertLess(desk.rms_m, .003)
        self.assertLess(abs(desk.camera_height_m - .465), .005)
        self.assertGreater(desk.axes[1] @ self.desk.axes[1], .999)
        self.assertAlmostEqual(fit_player(desk, data).width_m("Left"), .066, delta=.003)

    def test_noisy_mount_sweep(self):
        # Deterministic synthetic geometry, not measured camera accuracy.
        rng = np.random.default_rng(1001)
        for i in range(200):
            mount = _camera(rng.uniform(32, 84), rng.uniform(-15, 15), rng.uniform(-27, 27))
            data = _capture(_hands(scale=rng.uniform(.69, 1.28)), mount)
            data += rng.normal(0, [.0014, .0014, .0045], data.shape)
            data[:3, 0] = np.nan
            data[8:10, :, 3] += [.011, -.020, .030]
            with self.subTest(case=i):
                desk = fit_desk(data)
                fit_player(desk, data)
                self.assertAlmostEqual(desk.camera_height_m, .465, delta=.004)
                self.assertGreater(desk.axes[1] @ mount[1][1], .999)

    def test_changing_player_preserves_desk_and_scale(self):
        before = self.desk.to_dict()
        first = self.player.to_dict()
        flat = _hands(.75)
        flat += [.039, .002, -.036]
        second = fit_player(self.desk, _capture(flat))
        self.assertEqual(before, self.desk.to_dict())
        self.assertEqual(first, self.player.to_dict())
        self.assertAlmostEqual(second.palm_width_m, .0495)
        np.testing.assert_allclose(second.center, [.039, .013, -.036], atol=1e-8)
        a = second.transform([.039, .013, -.036])
        b = second.transform([.139, .113, .064])
        np.testing.assert_allclose(a, [0., .013, 0.], atol=1e-8)
        np.testing.assert_allclose(b - a, [.1, .1, .1], atol=1e-8)
        for side in ("Left", "Right"):
            close, open_ = second.pinch_thresholds(side)
            self.assertLess(close, open_)
            self.assertLess(close, self.player.pinch_thresholds(side)[0])
        with self.assertRaises(CalibrationError):
            second.pinch_thresholds("Unknown")

    def test_each_palm_has_its_own_pinch_scale(self):
        flat = _hands()
        flat[:, 1] = _hands(1.15)[:, 1]
        player = fit_player(self.desk, _capture(flat))
        self.assertGreater(player.width_m("Right"), player.width_m("Left"))
        self.assertGreater(player.pinch_thresholds("Right")[0], player.pinch_thresholds("Left")[0])

    def test_invalid_observations_leave_old_settings_untouched(self):
        record = self.desk.to_dict(), self.player.to_dict()
        missing = self.flat.copy()
        missing[:14, 0] = np.nan
        hidden = self.flat.copy()
        hidden[:, 1] = 0
        noisy = self.flat.copy()
        noisy[:, 0, :, 0] += np.linspace(0, .12, len(noisy))[:, None]
        curled = _hands()
        curled[:, :, 12] = curled[:, :, 0]
        for sample in [self.flat[:11], self.flat[:, 0], self.flat[:, ::-1],
                       self.flat * 1000, missing, hidden, noisy, _capture(curled)]:
            with self.assertRaises(CalibrationError):
                fit_desk(sample)
            with self.assertRaises(CalibrationError):
                fit_player(self.desk, sample)
        self.assertEqual(record, (self.desk.to_dict(), self.player.to_dict()))

    def test_tilted_or_raised_hand(self):
        for height in (.038, .085):
            flat = _hands()
            flat[:, 1, :, 1] += height
            with self.assertRaises(CalibrationError):
                fit_desk(_capture(flat))
            with self.assertRaises(CalibrationError):
                fit_player(self.desk, _capture(flat))

    def test_player_does_not_silently_reorient_an_old_mount(self):
        for mount in [_camera(pitch=32), _camera(yaw=44)]:
            with self.assertRaises(CalibrationError):
                fit_player(self.desk, _capture(_hands(), mount))

    def test_serialization_rejects_corruption(self):
        for obj in [self.desk, self.player]:
            record = json.loads(json.dumps(obj.to_dict()))
            self.assertEqual(type(obj).from_dict(record).to_dict(), obj.to_dict())
            for invalid in [None, {"version": 1}, dict(record, version=2)]:
                with self.assertRaises(CalibrationError):
                    type(obj).from_dict(invalid)
        for invalid in [dict(axes=np.eye(3)), dict(axes=np.zeros((3, 3))),
                        dict(rms_m=float("nan")), dict(origin=[0, 0, 0])]:
            with self.assertRaises(CalibrationError):
                DeskFrame.from_dict({**self.desk.to_dict(), **invalid})
        for value in [-1, 70, True, float("inf"), "0.07"]:
            with self.assertRaises(CalibrationError):
                PlayerProfile.from_dict(dict(self.player.to_dict(), right_width_m=value))
        with self.assertRaises(ValueError):
            self.desk.axes[0, 0] = 22
        with self.assertRaises(CalibrationError):
            self.desk.transform([np.nan, 0, 0])

    def stroke(self, delta):
        data = _hands()
        travel = np.clip(np.linspace(-.2, 1.2, len(data)), 0., 1.)
        data[:, 1] += travel[:, None, None] * np.array(delta)
        return _capture(data)

    def test_validate_independent_strokes(self):
        for kind, delta in [("slide", [-.12, 0, 0]), ("forward", [0, 0, .12]),
                            ("lift", [0, .12, 0])]:
            result = validate_motion(self.desk, self.player, self.stroke(delta), kind)
            self.assertAlmostEqual(result["distance_m"], .12)
            self.assertAlmostEqual(result["cross_m"], 0.)
            self.assertEqual(result["frames"], len(self.flat))
            self.assertEqual(result["kind"], kind)

    def test_rejects_wrong_or_diagonal_strokes(self):
        for delta in [[0, .01, 0], [0, .08, .09], [0, -.08, 0]]:
            with self.assertRaises(CalibrationError):
                validate_motion(self.desk, self.player, self.stroke(delta), "lift")


if __name__ == "__main__":
    unittest.main()
