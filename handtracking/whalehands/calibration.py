# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Desk geometry and per-player reach in metres, with no capture or file I/O.

Each observation is an ordered pair [anatomical left, anatomical right] of
21 landmarks in the rectified left camera's OpenCV frame. Mark a missing hand
with NaNs. Feed independent observations, excluding predicted/coasting poses.
"""
from __future__ import annotations

from dataclasses import dataclass
from numbers import Real
from typing import Any

import numpy as np


class CalibrationError(ValueError):
    """The sample or saved settings are unsuitable for calibration."""


_PALM = [0, 5, 9, 13, 17]
_WIDTH_MIN = 0.035
_WIDTH_MAX = 0.125


def _number(value: Any, low: float, high: float, name: str) -> float:
    if isinstance(value, bool) or not isinstance(value, Real) or not low <= value <= high:
        raise CalibrationError(f"Invalid {name}, expected {low} to {high} metres")
    return float(value)


def _array(value: Any) -> np.ndarray:
    try:
        data = np.asarray(value)
    except (ValueError, TypeError, OverflowError) as exc:
        raise CalibrationError("Invalid landmark array or calibration data") from exc
    if data.dtype.kind not in "fiu":
        raise CalibrationError("Expected numeric coordinates in metres")
    return data.astype(np.float64, copy=False)


def _points(value: Any) -> np.ndarray:
    p = _array(value)
    if p.shape[-1:] != (3,) or not np.isfinite(p).all():
        raise CalibrationError("Expected finite points with shape (..., 3)")
    return p


def _constant(value: Any, shape: tuple[int, ...]) -> np.ndarray:
    a = _points(value).copy()
    if a.shape != shape or np.max(np.abs(a)) > 3:
        raise CalibrationError("Invalid saved vector or matrix")
    a.setflags(write=False)
    return a


def _record(data: Any, fields: tuple[str, ...]) -> tuple:
    if (not isinstance(data, dict) or type(data.get("version")) is not int
            or data["version"] != 1 or not all(k in data for k in fields)):
        raise CalibrationError("Missing calibration fields or unsupported version")
    return tuple(data[k] for k in fields)


@dataclass(frozen=True, slots=True, eq=False)
class DeskFrame:
    """Origin and row basis in CV. Output axes are right, up and screenward."""

    origin: np.ndarray
    axes: np.ndarray
    rms_m: float
    palm_offset_m: float = 0.011

    def __post_init__(self) -> None:
        object.__setattr__(self, "origin", _constant(self.origin, (3,)))
        object.__setattr__(self, "axes", _constant(self.axes, (3, 3)))
        object.__setattr__(self, "rms_m", _number(self.rms_m, 0, .010, "plane RMS"))
        object.__setattr__(self, "palm_offset_m",
                           _number(self.palm_offset_m, 0, .035, "palm offset"))
        if (not np.allclose(self.axes @ self.axes.T, np.eye(3), atol=1e-5)
                or np.linalg.det(self.axes) >= 0):
            raise CalibrationError("Expected an orthonormal left-handed desk frame")
        if (self.origin[2] <= .10 or not .18 <= self.camera_height_m <= 1.3
                or self.camera_height_m < .32 * np.linalg.norm(self.origin)):
            raise CalibrationError("Check the mount height, downward tilt and input units")

    @property
    def camera_height_m(self) -> float:
        return float(-self.axes[1] @ self.origin)

    def transform(self, points: Any) -> np.ndarray:
        """Map CV landmarks to desk coordinates, retaining signed height."""
        return (_points(points) - self.origin) @ self.axes.T

    def to_dict(self) -> dict:
        return dict(version=1, origin=self.origin.tolist(), axes=self.axes.tolist(),
                    rms_m=self.rms_m, palm_offset_m=self.palm_offset_m)

    @classmethod
    def from_dict(cls, data: dict) -> DeskFrame:
        return cls(*_record(data, ("origin", "axes", "rms_m", "palm_offset_m")))


@dataclass(frozen=True, slots=True, eq=False)
class PlayerProfile:
    """A player's resting centre on this desk and anatomical palm widths."""

    center: np.ndarray
    left_width_m: float
    right_width_m: float

    def __post_init__(self) -> None:
        object.__setattr__(self, "center", _constant(self.center, (3,)))
        if abs(self.center[1]) > .06 or np.linalg.norm(self.center) > 1.5:
            raise CalibrationError("Player centre is outside the desk workspace")
        for name in ("left_width_m", "right_width_m"):
            width = _number(getattr(self, name), _WIDTH_MIN, _WIDTH_MAX, name)
            object.__setattr__(self, name, width)

    @property
    def palm_width_m(self) -> float:
        return (self.left_width_m + self.right_width_m) * .5

    def width_m(self, side: str) -> float:
        if side == "Left":
            return self.left_width_m
        if side == "Right":
            return self.right_width_m
        raise CalibrationError("Expected anatomical side Left or Right")

    def pinch_thresholds(self, side: str) -> tuple[float, float]:
        """Thumb-to-index distances for entering and leaving a pinch."""
        close = min(.030, max(.012, .30 * self.width_m(side)))
        return close, close * 1.5

    def transform(self, desk_points: Any) -> np.ndarray:
        """Translate X and Z only. One metre of motion stays one metre."""
        return _points(desk_points) - self.center * (1., 0., 1.)

    def to_dict(self) -> dict:
        return dict(version=1, center=self.center.tolist(),
                    left_width_m=self.left_width_m, right_width_m=self.right_width_m)

    @classmethod
    def from_dict(cls, data: dict) -> PlayerProfile:
        return cls(*_record(data, ("center", "left_width_m", "right_width_m")))


def _width(hands: np.ndarray) -> np.ndarray:
    return np.linalg.norm(hands[..., 5, :] - hands[..., 17, :], axis=-1)


def _pairs(frames: Any) -> np.ndarray:
    x = _array(frames)
    if x.ndim != 4 or x.shape[1:] != (2, 21, 3):
        raise CalibrationError("Expected (N, 2, 21, 3) in [Left, Right] order")
    good = (np.isfinite(x) & (np.abs(x) < 3)).all(axis=(1, 2, 3))
    good &= ((x[..., 2] > .10) & (x[..., 2] < 2.5)).all(axis=(1, 2))
    observed = x[good]
    width = _width(observed)
    paired = observed[((width >= _WIDTH_MIN) & (width <= _WIDTH_MAX)).all(axis=1)]
    if len(paired) < max(12, .70 * len(x)):
        raise CalibrationError("Keep both complete hands in view for at least 12 paired frames")
    return paired


def _unit(v: np.ndarray) -> np.ndarray:
    length = np.linalg.norm(v)
    if length < 1e-6:
        raise CalibrationError("Cannot determine hand direction")
    return v / length


def _still(frames: Any) -> np.ndarray:
    pairs = _pairs(frames)
    pose = np.median(pairs, axis=0)
    deviation = np.linalg.norm(pairs - pose, axis=-1)
    # Reject movement instead of averaging the player's reach into the origin.
    steady = (np.median(deviation, axis=2) < .018).all(axis=1)
    if steady.sum() < max(12, .75 * len(pairs)):
        raise CalibrationError("Hold both hands still on the desk")
    pose = np.median(pairs[steady], axis=0)
    lengths = np.linalg.norm(pose[:, 12] - pose[:, 0], axis=1)
    if np.any((lengths < .080) | (lengths > .285)):
        raise CalibrationError("Extend both middle fingers towards the screen")
    return pose


def _plane(points: np.ndarray) -> tuple[np.ndarray, np.ndarray, float]:
    # Use medians from independent samples, then trim isolated depth outliers.
    # Check coverage along both axes before accepting an apparent plane.
    active = points
    for step in range(3):
        center = active.mean(axis=0)
        _, singular, vt = np.linalg.svd(active - center, full_matrices=False)
        if singular[1] < .010 * np.sqrt(len(active)):
            raise CalibrationError("Spread fingers and separate the hands")
        up = vt[-1]
        if up @ center > 0:
            up = -up
        residual = (points - center) @ up
        if step < 2:
            active = points[np.argsort(np.abs(residual))[:int(.90 * len(points))]]
    if np.quantile(np.abs(residual), .85) > .016:
        raise CalibrationError("Keep both palms and fingertips flat on the same surface")
    return center, up, float(np.sqrt(np.mean(((active - center) @ up) ** 2)))


def _forward(pose: np.ndarray, up: np.ndarray) -> np.ndarray:
    directions = []
    for hand in pose:
        v = hand[12] - hand[0]
        projected = v - up * (up @ v)
        if np.linalg.norm(projected) < .85 * np.linalg.norm(v):
            raise CalibrationError("Lay both hands flat")
        directions.append(_unit(projected))
    if directions[0] @ directions[1] < .45:
        raise CalibrationError("Point both middle fingers towards the screen")
    return _unit(directions[0] + directions[1])


def _check_rest(pose: np.ndarray, desk: DeskFrame) -> np.ndarray:
    p = desk.transform(pose)
    palms = p[:, _PALM].mean(axis=1)
    if palms[1, 0] - palms[0, 0] < .075:
        raise CalibrationError("Check anatomical left/right labels and uncross the hands")
    if _forward(p, np.array([0., 1., 0.]))[2] < .90:
        raise CalibrationError("Face the screen or recalibrate the desk")
    heights = np.abs(p[..., 1] - desk.palm_offset_m)
    if np.any(np.quantile(heights, .85, axis=1) > .022):
        raise CalibrationError("Check desk height and keep both hands flat")
    return palms.mean(axis=0)


def fit_desk(frames: Any, *, palm_offset_m: float = .011) -> DeskFrame:
    """Fit the plane with both hands flat and middle fingers pointing forward."""
    offset = _number(palm_offset_m, 0, .035, "palm offset")
    pose = _still(frames)
    plane, up, rms = _plane(pose.reshape(-1, 3))
    local = [_plane(hand) for hand in pose]
    for _, normal, _ in local:
        if normal @ up < .95:
            raise CalibrationError("Place both palms at equal height and angle")
    # A single raised palm can tilt the combined plane even when the residual
    # is small. Test the separation along the independent normals as well.
    mean_up = _unit(local[0][1] + local[1][1])
    if abs((local[1][0] - local[0][0]) @ mean_up) > .025:
        raise CalibrationError("Both palms must touch the same surface")
    forward = _forward(pose, up)
    right = _unit(np.cross(forward, up))
    center = pose[:, _PALM].mean(axis=(0, 1))
    origin = center - up * (offset + (center - plane) @ up)
    desk = DeskFrame(origin, np.stack([right, up, forward]), rms, offset)
    _check_rest(pose, desk)
    return desk


def fit_player(desk: DeskFrame, frames: Any) -> PlayerProfile:
    """Measure a new player without altering the desk or any prior profile."""
    if not isinstance(desk, DeskFrame):
        raise CalibrationError("Calibrate the desk before fitting a player")
    pose = _still(frames)
    center = _check_rest(pose, desk)
    return PlayerProfile(center, *_width(pose))


def validate_motion(desk: DeskFrame, player: PlayerProfile, frames: Any, kind: str) -> dict:
    """Measure one unidirectional stroke from rest. Either hand can lead it."""
    if not isinstance(desk, DeskFrame) or not isinstance(player, PlayerProfile):
        raise CalibrationError("Fit the desk and player before testing movement")
    if not isinstance(kind, str) or kind not in ("forward", "slide", "lift"):
        raise CalibrationError("Motion must be forward, slide or lift")
    axis = {"slide": 0, "lift": 1, "forward": 2}[kind]
    pairs = _pairs(frames)
    p = player.transform(desk.transform(pairs))[:, :, _PALM].mean(axis=2)
    n = max(2, len(p) // 8)
    start = np.median(p[:n], axis=0)
    if np.max(np.abs(start[:, 1])) > .060 or np.linalg.norm(start.mean(axis=0)) > .14:
        raise CalibrationError("Start near the resting position with both palms down")
    delta = np.median(p[-n:], axis=0) - start
    side = int(np.argmax(np.abs(delta[:, axis])))
    travel = float(delta[side, axis])
    if kind == "slide":
        travel = abs(travel)
    if travel < .05:
        raise CalibrationError("Move at least five centimetres in the indicated direction")
    off = np.delete(p[:, side] - start[side], axis, axis=1)
    cross = float(np.quantile(np.linalg.norm(off, axis=1), .90))
    if cross > max(.025, .33 * travel):
        raise CalibrationError("Too much cross-axis motion, check the desk alignment")
    return dict(kind=kind, distance_m=travel, cross_m=cross, frames=len(pairs))
