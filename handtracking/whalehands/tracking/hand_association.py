# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Short, independent identity histories for Hybrid two-hand occlusions.

All coordinates are rectified left-eye pixels at observation time. The scout
thread owns this state. It never changes wrist filters or synthesises a hand.
"""
from __future__ import annotations

import math
from dataclasses import dataclass

import numpy as np


SIDES = ("Left", "Right")


def _distance(a, b):
    d = a - b
    return .65*math.hypot(*d[:2]) + .35*math.hypot(*d[2:])


def _position(hand):
    p = hand.points
    palm = .25*(p[5]+p[9]+p[13]+p[17])
    return np.array([*p[0], *palm], dtype=float)


@dataclass
class _Track:
    point: np.ndarray
    velocity: np.ndarray
    time: float

    def distance(self, point, t):
        dt = t - self.time
        if dt > .28:
            return 150.
        # Limit the extrapolation to a few frames. Do not integrate motion
        # through an extended occlusion.
        ahead = self.point + self.velocity*min(dt, .055)
        return .35*_distance(point, self.point) + .65*_distance(point, ahead)

    def update(self, point, t):
        dt = t - self.time
        if .003 < dt < .095:
            v = (point - self.point)/dt
            v *= min(1., 1450./max(1., math.hypot(*v[:2])))
            self.velocity += .48*(v-self.velocity)
        else:
            self.velocity.fill(0.)
        self.point, self.time = point, t


class PairHistory:
    """Disambiguate a recent pair, leaving independent single hands alone."""

    def __init__(self, width):
        # Thresholds below are expressed at 1280 px regardless of input size.
        self.scale = width / 1280.
        self.tracks = {}
        self.supported = {}
        self.last_pair = -1.e9
        self.last_seen = -1.e9
        self.grace = .65
        self.pending = {}
        self.conflict = None
        self.last_close = -1.e9

    def _confirmed(self, side, point, t):
        prev = self.pending.get(side)
        self.pending[side] = (point, t)
        return (prev is not None and .002 < t - prev[1] < .065
                and _distance(point, prev[0]) < 65.)

    @staticmethod
    def _strong(left, right, side):
        return (right is not None and left.label == right.label == side
                and min(left.score, right.score) > .82)

    def resolve(self, t, hands, matches, proposal, evidence):
        """Return slot names, a possible rejected detection, and reset requests."""
        if t - self.last_seen > .28:
            self.tracks.clear()
            self.supported.clear()
            self.last_pair = self.last_close = -1.e9
            self.pending.clear()
            self.conflict = None
        n = len(hands)
        reset = set()
        if not n:
            self.conflict = None
            return [], reset
        pts = [_position(h)/self.scale for h in hands]
        tracks = self.tracks
        slots = list(proposal)
        in_pair = t - self.last_pair < self.grace
        recent = [s for s in SIDES if s in tracks and t - tracks[s].time < .18]
        if n == 2:
            sep = _distance(*pts)
            if not in_pair or sep < 145 or len(recent) != 2:
                self.last_close = t
            if recent:
                # One-to-one matching of the two trajectories. A handedness
                # vote has limited influence whilst both tracks are reliable.
                def cost(i, side):
                    track = tracks.get(side)
                    d = track.distance(pts[i], t) if track else 150.
                    confidence = 13. if side in recent else 36.
                    return min(d, 210.) + confidence*evidence[i]*(1 if side == "Left" else -1)
                cost_lr = cost(0, "Left")+cost(1, "Right")
                cost_rl = cost(0, "Right")+cost(1, "Left")
                if abs(cost_lr - cost_rl) > 10.:
                    slots = list(SIDES if cost_lr < cost_rl else SIDES[::-1])
            # Correct an initially ambiguous pair after a split only with
            # persistent, independent evidence from BOTH eyes. Never flip on
            # one unreliable frame during a simultaneous palm turn.
            contrary = (sep > 160 and t - self.last_close < 1.25 and
                        all(self._strong(h, r, "Right" if s == "Left" else "Left")
                            for h, r, s in zip(hands, matches, slots)))
            if contrary:
                if self.conflict is None:
                    self.conflict = t
                elif t - self.conflict >= .125:
                    slots.reverse()
                    reset.update(SIDES)
                    self.conflict = None
            else:
                self.conflict = None
            for i, s in enumerate(slots):
                if s in reset or s not in recent:
                    continue
                tr = tracks[s]
                # A new observation hundreds of pixels away from a fresh
                # track may be a duplicate crop, not a teleport.
                leap = math.hypot(*(pts[i][:2]-tr.point[:2]))
                weak = matches[i] is None and (hands[i].label != s or hands[i].score < .75)
                if (tr.distance(pts[i], t) > 115.+1800.*(t - tr.time) or
                        (weak and leap > 90. + 950.*(t - tr.time))):
                    if not self._confirmed(s, pts[i], t):
                        slots[i] = None
                    else:
                        reset.add(s)
        elif in_pair and recent:
            self.conflict = None
            point = pts[0]
            want = "Right" if evidence[0] > 0 else "Left"
            other = "Left" if want == "Right" else "Right"
            dist = {s: tracks[s].distance(point, t) if s in tracks else 150. for s in SIDES}
            strong = self._strong(hands[0], matches[0], want)
            if len(recent) == 2:
                # Last known positions grow stale at different rates while
                # one hand is hidden. Do not let the older track win a tie.
                age_gap = tracks[want].time - tracks[other].time
                recency = max(-32., min(32., 235.*age_gap))
                support = 44. if strong else 16.*abs(evidence[0])
                slots[0] = want if dist[want] <= dist[other]+support+recency else other
            else:
                active = recent[0]
                slots[0] = active
                # A detector can transition gradually between overlapping
                # hands. Compare against the last *supported* observation too.
                anchor, stamp = self.supported.get(active, (point, -1.e9))
                drift = (t - stamp < .42 and _distance(anchor, point) > 76.
                         and abs(evidence[0]) > .85 and t - self.last_close < 2.5)
                if want != active and (dist[active] > 55. or dist[want]+35. < dist[active] or drift):
                    if strong or (abs(evidence[0]) > .65 and self._confirmed(want, point, t)):
                        slots[0] = want
                    elif abs(evidence[0]) > .65 or dist[active] > 95.:
                        slots[0] = None
            if slots[0] in recent:
                s = slots[0]
                if dist[s] > 110.+1400.*(t - tracks[s].time):
                    if not self._confirmed(s, point, t):
                        slots[0] = None
                    else:
                        reset.add(s)
        if n == 2 and None not in slots:
            self.last_pair = t
            # Keep the old single-hand correction timing for separate hands.
            # Only a close pass calls for longer identity protection.
            self.grace = 2.6 if sep < 340. else .65
        for p, s, ev in zip(pts, slots, evidence):
            if s is None:
                continue
            self.pending.pop(s, None)
            if n == 1 and in_pair and len(recent) == 1 and recent[0] != s:
                self.last_pair = t
            if (s == "Right" and ev > .80) or (s == "Left" and ev < -.80):
                self.supported[s] = p, t
            if s not in tracks or s in reset:
                tracks[s] = _Track(p, np.zeros(4), t)
            else:
                tracks[s].update(p, t)
            self.last_seen = t
        return slots, reset
