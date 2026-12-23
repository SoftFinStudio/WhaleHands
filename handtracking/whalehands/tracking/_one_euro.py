# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Wrist filter extracted from rigid_palm."""
from __future__ import annotations

import math

import numpy as np


def _one_euro_alpha(dt: float, cutoff: float) -> float:
    tau = 1.0 / (2.0 * math.pi * max(cutoff, 1e-4))
    return 1.0 / (1.0 + tau / max(dt, 1e-4))


class _OneEuro3D:
    """Smooth a position using gated innovations and lower gain on sudden reversals."""

    def __init__(self, min_cutoff: float = 1.15, beta: float = 28.0, d_cutoff: float = 1.8,
                 max_innov_m: float = 0.0085, max_speed_mps: float = 2.2):
        self.min_cutoff = min_cutoff
        self.beta = beta
        self.d_cutoff = d_cutoff
        self.max_innov_m = max_innov_m
        self.max_speed_mps = max_speed_mps
        self.x: np.ndarray | None = None
        self.dx: np.ndarray | None = None
        self._prev_raw: np.ndarray | None = None
        self._prev_step: np.ndarray | None = None

    def reset(self):
        self.x = None
        self.dx = None
        self._prev_raw = None
        self._prev_step = None

    def filter(self, raw: np.ndarray, dt: float) -> np.ndarray:
        raw = np.asarray(raw, dtype=np.float64)
        if self.x is None or dt > 0.35:
            self.x = raw.copy()
            self.dx = np.zeros(3, dtype=np.float64)
            self._prev_raw = raw.copy()
            self._prev_step = np.zeros(3, dtype=np.float64)
            return self.x.copy()
        dt = float(np.clip(dt, 1e-3, 0.15))

        raw_step = raw - self._prev_raw
        self._prev_raw = raw.copy()
        step_mag = float(np.linalg.norm(raw_step))
        prev_mag = float(np.linalg.norm(self._prev_step))
        is_reversal = False
        if step_mag > 0.003 and prev_mag > 0.003:
            cos_a = float(np.dot(raw_step, self._prev_step) / (step_mag * prev_mag + 1e-9))
            if cos_a < -0.45:
                is_reversal = True
        self._prev_step = raw_step

        pred = self.x + self.dx * (dt * 0.75)
        innov = raw - pred
        innov_mag = float(np.linalg.norm(innov))
        max_in = self.max_innov_m * (dt / (1.0 / 60.0))
        if innov_mag > max_in:
            clamped_mag = max_in + 0.18 * (innov_mag - max_in)
            raw_gated = pred + innov * (clamped_mag / innov_mag)
        else:
            raw_gated = raw

        diff = raw_gated - self.x
        max_step = self.max_speed_mps * dt
        dmag = float(np.linalg.norm(diff))
        if dmag > max_step:
            diff = diff * (max_step / dmag)

        v = diff / dt
        ad = _one_euro_alpha(dt, self.d_cutoff)
        self.dx = ad * v + (1.0 - ad) * self.dx
        speed = float(np.linalg.norm(self.dx))

        eff_speed = max(0.0, speed - 0.016)
        cutoff = float(np.clip(self.min_cutoff + self.beta * eff_speed, self.min_cutoff, 20.0))
        if is_reversal:
            cutoff = min(cutoff, self.min_cutoff * 1.1)
        a = _one_euro_alpha(dt, cutoff)
        self.x = self.x + a * diff
        return self.x.copy()
