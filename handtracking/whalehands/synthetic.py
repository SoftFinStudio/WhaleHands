# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Procedural desk, two 21-joint hands, a pinch and brief occlusions. No recordings."""
import numpy as np

from .pipeline import Profile

PERIOD = 6.
MOUNT = np.array([[-1., 0, 0], [0, -.5, -np.sqrt(.75)], [0, np.sqrt(.75), -.5]])
CAMERA = np.array([0, .46, .232])
FLAT = np.array([
    [0, 0, 0],
    [-28, 0, 24], [-49, 0, 48], [-62, 0, 71], [-71, 0, 91],
    [-23, 0, 73], [-27, 0, 112], [-29, 0, 136], [-31, 0, 154],
    [0, 0, 78], [0, 0, 120], [0, 0, 146], [0, 0, 166],
    [21, 0, 73], [24, 0, 112], [26, 0, 136], [28, 0, 154],
    [41, 0, 63], [47, 0, 93], [51, 0, 113], [54, 0, 129],
], dtype=float) * .001
CLOSED = FLAT.copy()
CLOSED[1:9] = np.array([
    [-29, -4, 23], [-42, -11, 53], [-41, -13, 81], [-36, -13, 104],
    [-23, 1, 73], [-23, 20, 107], [-23, 4, 122], [-24, -13, 114]
]) * .001


def camera(points):
    return (points - CAMERA) @ MOUNT


def rest(n=40):
    l = FLAT * [-1, 1, 1] + [-.12, .011, -.0574]
    r = FLAT + [.12, .011, -.0574]
    return np.repeat(camera([l, r])[None], n, axis=0)


def profile():
    return Profile.fit(rest(), "synthetic")


def ease(t, a, b):
    v = min(1., max(0., (t - a) / (b - a)))
    return v * v * (3 - 2 * v)


def sample(t):
    t %= PERIOD
    # The closed hand is anchored at the midpoint of landmarks 4 and 8.
    grip = ease(t, .65, 1.08) - ease(t, 3.13, 3.53)
    reach = ease(t, .02, .77) - ease(t, 4.1, 5.8)
    lift = ease(t, 1.32, 2.65) - ease(t, 3.97, 5.5)
    move = ease(t, 2.72, 3.23) - ease(t, 3.96, 5.44)
    target = np.array([.09 - .09 * lift - .034 * move, .055 + .107 * lift, .02 * lift])
    right = FLAT + (CLOSED - FLAT) * grip
    right += target - (CLOSED[4] + CLOSED[8]) / 2
    right += np.array([.062, .032, -.043]) * (1 - reach)
    left = FLAT * [-1, 1, 1] + [-.16, .033, -.083]
    wave = np.sin(2 * np.pi * t / PERIOD)
    left[:, 0] -= .018 * wave
    left[:, 1] += .035 * (1 - wave) * .5 + .32 * (left[:, 2] + .083) * (.5 - .5 * wave)
    hands = {}
    if not 1.74 <= t < 1.80:
        hands["Left"] = camera(left)
    if not 4.66 <= t < 5.00:
        hands["Right"] = camera(right)
    return hands
