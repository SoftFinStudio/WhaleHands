# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""MediaPipe Tasks adapter. Provide your own licensed local model."""
from __future__ import annotations

import os
import time
from dataclasses import dataclass, field

import cv2
import mediapipe as mp
import numpy as np
from mediapipe.tasks.python import BaseOptions, vision

# 21 点索引
WRIST = 0
THUMB_TIP, INDEX_TIP, MIDDLE_TIP, RING_TIP, PINKY_TIP = 4, 8, 12, 16, 20


@dataclass
class Hand:
    label: str                      # "Left" / "Right"（MediaPipe 语义：以镜像后的用户视角）
    score: float
    points: np.ndarray              # (21, 2) 像素坐标 x,y
    world: np.ndarray               # (21, 3) 手部局部坐标（米，非桌面坐标！）
    z_rel: np.ndarray               # (21,) MediaPipe 相对深度

    def finger_tip(self, idx: int) -> np.ndarray:
        return self.points[idx]


@dataclass
class HandResult:
    hands: list[Hand] = field(default_factory=list)
    latency_ms: float = 0.0


class HandTracker:
    def __init__(self, model_path: str, num_hands: int = 2,
                 min_detect: float = 0.35, min_presence: float = 0.22,
                 min_track: float = 0.22, delegate: str = "CPU"):
        # 检测阈值 0.35 挡住背景误检；跟踪/存在阈值 0.22 防止手平放、侧转或快动时闪丢
        if not os.path.exists(model_path):
            raise FileNotFoundError(f"缺少模型文件: {model_path}")
        delegate_enum = (BaseOptions.Delegate.GPU if delegate.upper() == "GPU"
                         else BaseOptions.Delegate.CPU)
        opts = vision.HandLandmarkerOptions(
            base_options=BaseOptions(model_asset_path=model_path, delegate=delegate_enum),
            running_mode=vision.RunningMode.VIDEO,
            num_hands=num_hands,
            min_hand_detection_confidence=min_detect,
            min_hand_presence_confidence=min_presence,
            min_tracking_confidence=min_track,
        )
        self._lm = vision.HandLandmarker.create_from_options(opts)
        self._last_ts = 0

    def detect(self, bgr: np.ndarray, timestamp_ms: int | None = None) -> HandResult:
        h, w = bgr.shape[:2]
        rgb = cv2.cvtColor(bgr, cv2.COLOR_BGR2RGB)
        img = mp.Image(image_format=mp.ImageFormat.SRGB, data=rgb)

        ts = timestamp_ms if timestamp_ms is not None else int(time.time() * 1000)
        if ts <= self._last_ts:            # VIDEO 模式要求严格递增
            ts = self._last_ts + 1
        self._last_ts = ts

        t0 = time.perf_counter()
        res = self._lm.detect_for_video(img, ts)
        dt = (time.perf_counter() - t0) * 1000

        hands: list[Hand] = []
        for i, lms in enumerate(res.hand_landmarks):
            pts = np.array([[lm.x * w, lm.y * h] for lm in lms], dtype=np.float32)
            zrel = np.array([lm.z for lm in lms], dtype=np.float32)
            world = np.zeros((21, 3), dtype=np.float32)
            if i < len(res.hand_world_landmarks):
                world = np.array([[p.x, p.y, p.z] for p in res.hand_world_landmarks[i]],
                                 dtype=np.float32)
            label, score = "Unknown", 0.0
            if i < len(res.handedness) and res.handedness[i]:
                c = res.handedness[i][0]
                label, score = c.category_name or "Unknown", float(c.score or 0.0)
            hands.append(Hand(label=label, score=score, points=pts, world=world, z_rel=zrel))
        return HandResult(hands=hands, latency_ms=dt)

    def close(self):
        try:
            self._lm.close()
        except Exception:
            pass
