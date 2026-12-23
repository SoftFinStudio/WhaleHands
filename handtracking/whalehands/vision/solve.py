# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Correspondence and motion history for two rectified detections per eye."""
from __future__ import annotations

from itertools import product

import numpy as np

from ..pipeline import SIDES
from ..tracking import PairHistory
from .d1 import D1Refiner
from .stereo_hand import StereoHandSolver, MIN_Z_M, MAX_Z_M

PALM = [0, 5, 9, 13, 17]


def match(left, right, fb, width):
    """Minimum-cost one-to-one assignment. An eye may have missing landmarks."""
    scale = width / 1280.

    def cost(a, b):
        p, q = a.points, b.points
        delta = (p - q)[PALM]
        disp = np.median(delta[:, 0])
        dy = np.median(np.abs(delta[:, 1]))
        size = np.linalg.norm(p[5] - p[17]) + np.linalg.norm(p[0] - p[9])
        other = np.linalg.norm(q[5] - q[17]) + np.linalg.norm(q[0] - q[9])
        change = abs(size - other) / max(1., size, other)
        if (not fb / MAX_Z_M <= disp <= fb / MIN_Z_M or
                dy > 26 * scale or change > .40):
            return np.inf
        spread = np.median(np.abs(delta[:, 0] - disp))
        penalty = 12 * min(a.score, b.score) if a.label != b.label else 0.
        return (dy + spread * .55) / scale + 30. * change + penalty

    costs = [[cost(a, b) for b in right] + [45.] for a in left]
    choices = product(range(-1, len(right)), repeat=len(left))
    unique = (c for c in choices if len(set(c) - {-1}) == len(c) - c.count(-1))
    best = min(unique, key=lambda c: sum(row[j] for row, j in zip(costs, c)))
    return [right[j] if j >= 0 else None for j in best]


class StereoTracker:
    """Pass rectified pixel landmarks with label, points, score, optional world."""

    def __init__(self, intrinsics, baseline_m, desk=None, refine=False):
        self.width = intrinsics["width"]
        self.args = tuple(float(intrinsics[k]) for k in ("fx", "fy", "cx", "cy")) + (baseline_m,)
        self.fb = self.args[0] * baseline_m
        self.history = PairHistory(self.width)
        self.desk, self.refine = desk, refine
        self.solver, self.corrector = {}, {}
        self.last = {}

    def _restart(self, side):
        s = StereoHandSolver(*self.args, hand_sign=-1 if side == "Left" else 1)
        if self.desk is not None:
            s.set_desk_plane_cv(self.desk.origin, self.desk.axes[1])
        self.solver[side] = s
        if self.refine:
            self.corrector[side] = D1Refiner(*self.args, self.width)

    def update(self, t, left, right):
        if len(left) > 2 or len(right) > 2:
            raise ValueError("At most two hands per eye")

        def evidence(h):
            if h is None or h.label not in SIDES:
                return 0.
            return h.score if h.label == "Right" else -h.score

        matches = match(left, right, self.fb, self.width)
        votes = [(evidence(a) + evidence(b)) / (1 + int(b is not None))
                 for a, b in zip(left, matches)]
        labels = ["Right" if x > 0 else "Left" for x in votes]
        if len(left) == 2:
            labels = list(SIDES if votes[0] < votes[1] else SIDES[::-1])
        slots, reset = self.history.resolve(t, left, matches, labels, votes)
        out = {}
        for side in reset:
            self.last.pop(side, None)
        for a, b, side in zip(left, matches, slots):
            if side is None or b is None:
                continue  # Let HandFilter handle losses instead of inventing fresh depth.
            if t - self.last.get(side, -1e9) > .50:
                self._restart(side)
            result = self.solver[side].solve(a.points, b.points, getattr(a, "world", None),
                                             t, side, a.score)
            if result is None or result.stereo_n < 4:
                continue
            p = result.pts3d
            if self.refine:
                p = self.corrector[side].refine(p, a.points, b.points)
            if np.isfinite(p).all() and np.min(p[:, 2]) > 0:
                out[side] = p
                self.last[side] = t
        return out, reset
