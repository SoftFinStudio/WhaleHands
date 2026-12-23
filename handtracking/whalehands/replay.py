# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Read metric camera-space landmarks and measure only the pose filtering stage."""
from __future__ import annotations

from collections.abc import Iterator
from dataclasses import dataclass, field
import json
import math
from pathlib import Path
from time import perf_counter_ns

import numpy as np

from . import synthetic
from .tracking import HandFilter
from .tracking.hand_association import SIDES

Frame = tuple[float, dict[str, np.ndarray]]
_STATIC_FRAMES = 180
_FPS = 60


def _poses(items) -> dict[str, np.ndarray]:
    hands = {}
    for side, value in items:
        if side not in SIDES or side in hands:
            raise ValueError("Expected each side at most once")
        points = np.asarray(value, dtype=np.float64)
        if (points.shape != (21, 3) or not np.isfinite(points).all()
                or np.any(points[:, 2] <= 0.)):
            raise ValueError("Expected finite 21x3 camera points with positive depth")
        hands[side] = points
    return hands


def read_frames(path: Path) -> Iterator[Frame]:
    """Stream JSONL in capture order, normalizing each recording to start at zero.

    The compact schema has t and hands. Legacy nested output packets may repeat
    across input frames. Retain only the first packet for an output index, and
    drop coasted poses so the new filter owns the entire missing interval.
    """
    first = None
    previous = -math.inf
    indices = set()
    with Path(path).open(encoding="utf-8-sig") as stream:
        for number, line in enumerate(stream, 1):
            if not line.strip():
                continue
            try:
                record = json.loads(line)
                if not isinstance(record, dict):
                    raise ValueError("Expected a JSON object")
                if "output" in record:
                    packet = record["output"]
                    if packet is None:
                        continue
                    index = packet["i"]
                    if type(index) is not int:
                        raise ValueError("Expected integer output index")
                    if index in indices:
                        continue
                    indices.add(index)
                    entries = packet["hands"]
                    if not isinstance(entries, list):
                        raise ValueError("Expected a list of observations")
                    hands = _poses((h["slot"], h["pts3d"]) for h in entries
                                   if not h.get("coast", False))
                else:
                    packet = record
                    hands = _poses(packet["hands"].items())
                stamp = packet["t"]
                if type(stamp) not in (float, int) or not math.isfinite(stamp):
                    raise ValueError("Expected numeric time")
                if first is None:
                    first = stamp
                t = float(stamp - first)
                if not math.isfinite(t) or t <= previous:
                    raise ValueError("Expected increasing capture times")
            except (ValueError, TypeError, KeyError, OverflowError, AttributeError):
                # Avoid echoing private frame contents, paths or identifiers.
                raise ValueError(f"Invalid JSONL frame or timestamp at line {number}") from None
            previous = t
            yield t, hands


def _sequence() -> Iterator[Frame]:
    # A stationary known target followed by a moving pair and two occlusion lengths.
    rng = np.random.default_rng(42)
    origin = synthetic.sample(0.)
    for i in range(_STATIC_FRAMES):
        hands = {side: p + rng.normal(0., .002, 3) for side, p in origin.items()}
        yield i / _FPS, hands
    for i in range(round(synthetic.PERIOD * _FPS)):
        yield (_STATIC_FRAMES + i) / _FPS, synthetic.sample(i / _FPS)


@dataclass
class _Stats:
    times_ns: list[int] = field(default_factory=list)
    both_observed: int = 0
    both_output: int = 0
    held_frames: int = 0
    short_gaps: int = 0
    bridged_gaps: int = 0
    long_gaps: int = 0
    static_error: list[tuple[float, float]] = field(default_factory=list)

    def measure(self, frames: Iterator[Frame], *, simulated: bool = False) -> None:
        tracker = HandFilter()
        last = {}
        gaps = {}
        start = len(self.times_ns)
        truth = synthetic.sample(0.) if simulated else {}
        for i, (t, hands) in enumerate(frames):
            before = perf_counter_ns()
            tracked = tracker.update(t, hands)
            self.times_ns.append(perf_counter_ns() - before)
            self.both_observed += len(hands) == 2
            self.both_output += len(tracked) == 2
            self.held_frames += any(h.coast for h in tracked.values())

            for side in SIDES:
                if side not in hands:
                    if side in last:
                        gaps[side] = (gaps.get(side, True) and
                                      side in tracked and tracked[side].coast)
                    continue
                if side in gaps:
                    held = gaps.pop(side)
                    if t < last[side] + tracker.hold_s:
                        self.short_gaps += 1
                        self.bridged_gaps += held and side in tracked and not tracked[side].coast
                    else:
                        self.long_gaps += 1
                last[side] = t
                if simulated and 12 <= i < _STATIC_FRAMES:
                    target = truth[side][0]
                    self.static_error.append((
                        float(np.sum((hands[side][0] - target)**2)),
                        float(np.sum((tracked[side].joints[0] - target)**2))))
        if len(self.times_ns) == start:
            raise ValueError("Recording contains no frames")


def benchmark(files: list[Path]) -> dict:
    """Print one aggregate JSON object and return it for local tooling."""
    stats = _Stats()
    if files:
        for path in files:
            stats.measure(read_frames(path))
    else:
        stats.measure(_sequence(), simulated=True)
    n = len(stats.times_ns)
    p50, p95 = np.percentile(stats.times_ns, [50, 95]) / 1.e6
    report = {
        "source": "jsonl" if files else "synthetic",
        "sessions": len(files) or 1,
        "input_frames": n,
        "both_observed_ratio": round(stats.both_observed / n, 5),
        "both_output_ratio": round(stats.both_output / n, 5),
        "coast_frames": stats.held_frames,
        "short_gaps": stats.short_gaps,
        "bridged_short_gaps": stats.bridged_gaps,
        "long_gaps": stats.long_gaps,
        "filter_ms": {"p50": round(float(p50), 5), "p95": round(float(p95), 5)},
    }
    if stats.static_error:
        raw, filtered = 1000. * np.sqrt(np.mean(stats.static_error, axis=0))
        report["static_wrist_rmse_mm"] = {
            "before": round(float(raw), 3), "after": round(float(filtered), 3)}
    print(json.dumps(report, allow_nan=False))
    return report
