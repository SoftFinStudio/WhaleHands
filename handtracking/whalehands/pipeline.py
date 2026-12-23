# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Shared output stage. Only metric hand landmarks cross the process boundary."""
from __future__ import annotations

from dataclasses import dataclass
import hashlib
import json
from pathlib import Path
from tempfile import NamedTemporaryFile

import numpy as np
from .calibration import DeskFrame, PlayerProfile, fit_desk, fit_player
from .tracking import HandFilter

SIDES = ("Left", "Right")


def rig_id(path):
    """Keep a fingerprint, never a camera serial number or the local path."""
    data = json.loads(Path(path).read_text(encoding="utf-8-sig"))
    return hashlib.sha256(json.dumps(data, sort_keys=True).encode()).hexdigest()


@dataclass(frozen=True)
class Profile:
    desk: DeskFrame
    player: PlayerProfile
    rig: str

    @classmethod
    def fit(cls, frames, rig, previous=None, palm_offset_m=.011):
        if previous is not None and rig != previous.rig:
            raise ValueError("Stereo calibration changed. Recalibrate the desk.")
        desk = (previous.desk if previous is not None
                else fit_desk(frames, palm_offset_m=palm_offset_m))
        return cls(desk, fit_player(desk, frames), rig)

    @classmethod
    def load(cls, file, rig=None):
        data = json.loads(Path(file).read_text(encoding="utf-8"))
        if data.get("version") != 1 or not isinstance(data.get("rig"), str):
            raise ValueError("Unsupported profile format")
        if rig is not None and rig != data["rig"]:
            raise ValueError("Stereo calibration changed. Recalibrate the desk.")
        return cls(DeskFrame.from_dict(data["desk"]),
                   PlayerProfile.from_dict(data["player"]), data["rig"])

    def save(self, file):
        path = Path(file)
        if path.exists():
            # Avoid overwriting unrelated JSON or a calibration for a different rig.
            self.load(path, self.rig)
        data = dict(version=1, rig=self.rig, desk=self.desk.to_dict(),
                    player=self.player.to_dict())
        payload = json.dumps(data, indent=2, allow_nan=False)
        path.parent.mkdir(exist_ok=True, parents=True)
        tmp = NamedTemporaryFile(mode="w", encoding="utf-8", dir=path.parent, delete=False)
        try:
            with tmp:
                tmp.write(payload + "\n")
            Path(tmp.name).replace(path)
        finally:
            Path(tmp.name).unlink(missing_ok=True)


class Pipeline:
    def __init__(self, profile: Profile):
        self.profile = profile
        self.filter = HandFilter()
        self.pinches = set()
        self.seq = 0
        self.last_seen = {}

    def forget(self, side):
        self.filter.reset(side)
        self.pinches.discard(side)
        self.last_seen.pop(side, None)

    def frame(self, t, raw):
        """Convert {Left/Right: 21x3 CV metres} into one protocol-v1 sample."""
        tracked = self.filter.update(t, raw)
        hands = []
        self.pinches.intersection_update(tracked)
        for side, track in tracked.items():
            p = self.profile.player
            xyz = p.transform(self.profile.desk.transform(track.joints))
            if not track.coast:
                if t - self.last_seen.get(side, -1e9) >= self.filter.hold_s:
                    self.pinches.discard(side)
                self.last_seen[side] = t
                close, release = p.pinch_thresholds(side)
                gap = float(np.linalg.norm(xyz[4] - xyz[8]))
                if gap <= close:
                    self.pinches.add(side)
                elif gap >= release:
                    self.pinches.discard(side)
            hands.append(dict(side=side, score=round(float(track.score), 4),
                              joints=xyz.round(6).ravel().tolist(),
                              pinch=side in self.pinches and not track.coast,
                              coast=bool(track.coast)))
        packet = dict(v=1, seq=self.seq, t=float(t), hands=hands)
        self.seq += 1
        return packet


def encode(packet):
    return json.dumps(packet, allow_nan=False, separators=(",", ":")).encode("utf-8")
