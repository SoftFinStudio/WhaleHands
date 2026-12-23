# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Small NumPy adapter for providers that already return 21 metric joints per hand."""
from __future__ import annotations

from dataclasses import dataclass
import math
from typing import Mapping

import numpy as np

from ._one_euro import _OneEuro3D, _one_euro_alpha
from .hand_association import SIDES


@dataclass(frozen=True)
class TrackedHand:
    """A copy of the filtered pose. Score measures freshness, not detector confidence."""

    joints: np.ndarray
    coast: bool
    score: float


class _Slot:
    def __init__(self, t: float, points: np.ndarray):
        self.wrist = _OneEuro3D(min_cutoff=2.4, beta=48., d_cutoff=4., max_innov_m=.013)
        self.wrist.filter(points[0], 0.)
        self.raw_wrist = points[0].copy()
        self.offsets = points - self.raw_wrist
        self.joints = points.copy()
        self.seen = t
        self.pending: np.ndarray | None = None

    def accept(self, t: float, points: np.ndarray) -> None:
        dt = t - self.seen
        new = points[0]
        # Two nearby detections must agree before a large displacement can
        # reseed the filter. An isolated jump cannot pull the next pose back.
        if np.linalg.norm(new - self.raw_wrist) > .035 + 2.2 * dt:
            if self.pending is None or np.linalg.norm(new - self.pending) > .065:
                self.pending = new.copy()
                return
            self.wrist.reset()
            self.offsets = points - new
        self.pending = None
        wrist = self.wrist.filter(new, dt)
        self.raw_wrist = new.copy()

        # Smooth relative to the wrist, so rigid translation cannot stretch
        # fingers. Use one gain per chain to avoid lag between adjacent joints.
        target = points - new
        delta = (target[1:] - self.offsets[1:]).reshape(5, 4, 3)
        movement = np.linalg.norm(delta, axis=2).max(axis=1)
        gain = np.clip(_one_euro_alpha(dt, 3.) + 42. * np.maximum(movement - .002, 0.), 0., 1.)
        self.offsets[1:] += (gain[:, None, None] * delta).reshape(20, 3)
        self.joints = wrist + self.offsets
        self.seen = t


class HandFilter:
    """Filter identified rectified left-camera joints, with a short hold on loss.

    Times are increasing capture times in seconds. X points right, Y down,
    Z forward in metres. The first point is the wrist and the following five
    groups of four run from thumb to little finger, base to tip. A missing or
    invalid pose cannot generate a new measurement during the hold.
    """

    def __init__(self, hold_s: float = .10):
        if not math.isfinite(hold_s) or hold_s < 0:
            raise ValueError("hold_s must be finite and nonnegative")
        self.hold_s = hold_s
        self._slots: dict[str, _Slot] = {}
        self._time = -math.inf

    def reset(self, side: str | None = None) -> None:
        """Forget both tracks and restart the clock, or forget just one side."""
        if side is None:
            self._slots.clear()
            self._time = -math.inf
        elif side in SIDES:
            self._slots.pop(side, None)
        else:
            raise ValueError("Expected Left or Right")

    def update(self, t: float, hands: Mapping[str, np.ndarray]) -> dict[str, TrackedHand]:
        """Submit one frame, including empty frames. Results own their arrays."""
        t = float(t)
        if not math.isfinite(t) or t <= self._time:
            raise ValueError("Capture times must be finite and strictly increasing")
        valid = {}
        for side, value in hands.items():
            if side not in SIDES:
                raise ValueError("Expected Left or Right")
            points = np.asarray(value, dtype=np.float64)
            if points.shape != (21, 3):
                raise ValueError("Expected 21x3 joints per hand")
            if np.isfinite(points).all() and np.all(points[:, 2] > 0.):
                valid[side] = points

        self._time = t
        result = {}
        for side in SIDES:
            slot = self._slots.get(side)
            if slot is not None and t >= slot.seen + max(.10, self.hold_s):
                del self._slots[side]
                slot = None
            if side in valid:
                if slot is None:
                    slot = self._slots[side] = _Slot(t, valid[side])
                else:
                    slot.accept(t, valid[side])
            if slot is None:
                continue
            age = t - slot.seen
            if age == 0.:
                result[side] = TrackedHand(slot.joints.copy(), False, 1.)
            elif t < slot.seen + self.hold_s:
                result[side] = TrackedHand(slot.joints.copy(), True, 1. - age / self.hold_s)
            else:
                del self._slots[side]
        return result
