# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Rectify a horizontal pair and triangulate landmarks."""
from __future__ import annotations

import os

import cv2
import numpy as np

from .calib import DEFAULT_OUT, StereoCalib, build_rectify, raw_to_rect, triangulate


class StereoRig:
    def __init__(self, calib_path: str = DEFAULT_OUT, alpha: float = 0.0):
        self.calib_path = calib_path
        self.calib = StereoCalib.load(calib_path)
        self.size = tuple(self.calib.image_size)          # (w, h)
        (self.m1x, self.m1y, self.m2x, self.m2y,
         self.P1, self.P2, self.Q,
         self.R1, self.R2) = build_rectify(self.calib, alpha=alpha)
        self.alpha = alpha
        self.K1 = np.array(self.calib.K1, np.float64)
        self.D1 = np.array(self.calib.D1, np.float64)
        self.K2 = np.array(self.calib.K2, np.float64)
        self.D2 = np.array(self.calib.D2, np.float64)
        # 在线极线垂直漂移补偿（手动拧动对焦环可能引入 1~4px 的微弱垂直偏移）
        self.v_offset: float = 0.0

    def estimate_v_offset(self, raw_left: np.ndarray, raw_right: np.ndarray) -> float:
        """利用静态画面特征点自动估计左右目校正后的垂直极线偏移 y_l - y_r（像素）。"""
        rl = self.rectify_left(raw_left)
        rr = self.rectify_right(raw_right)
        gl = cv2.cvtColor(rl, cv2.COLOR_BGR2GRAY) if rl.ndim == 3 else rl
        gr = cv2.cvtColor(rr, cv2.COLOR_BGR2GRAY) if rr.ndim == 3 else rr
        orb = cv2.ORB_create(800)
        kp1, des1 = orb.detectAndCompute(gl, None)
        kp2, des2 = orb.detectAndCompute(gr, None)
        if des1 is None or des2 is None or len(kp1) < 20 or len(kp2) < 20:
            return self.v_offset
        ms = cv2.BFMatcher(cv2.NORM_HAMMING, crossCheck=True).match(des1, des2)
        dys = []
        for m in ms:
            if m.distance > 35:
                continue
            p1, p2 = kp1[m.queryIdx].pt, kp2[m.trainIdx].pt
            dx = p1[0] - p2[0]
            dy = p1[1] - p2[1]
            if 20.0 < dx < 280.0 and abs(dy) < 15.0:
                dys.append(dy)
        if len(dys) >= 20:
            arr = np.asarray(dys, dtype=np.float64)
            med = float(np.median(arr))
            mad = float(np.median(np.abs(arr - med)))
            if mad < 2.0 and abs(med) < 12.0:
                self.v_offset = med
        return self.v_offset

    # ---------- 校正 ----------
    def rectify_left(self, img: np.ndarray) -> np.ndarray:
        return cv2.remap(img, self.m1x, self.m1y, cv2.INTER_LINEAR)

    def rectify_right(self, img: np.ndarray) -> np.ndarray:
        return cv2.remap(img, self.m2x, self.m2y, cv2.INTER_LINEAR)

    def rectify_pair(self, left: np.ndarray, right: np.ndarray):
        return self.rectify_left(left), self.rectify_right(right)

    # ---------- 点坐标变换（检测用原始图，只有点走这一步）----------
    def left_raw_to_rect(self, pts: np.ndarray) -> np.ndarray:
        return raw_to_rect(pts, self.K1, self.D1, self.R1, self.P1)

    def right_raw_to_rect(self, pts: np.ndarray) -> np.ndarray:
        out = raw_to_rect(pts, self.K2, self.D2, self.R2, self.P2)
        if abs(self.v_offset) > 1e-4:
            out = out.copy()
            out[:, 1] += self.v_offset
        return out

    # ---------- 内参 ----------
    @property
    def rect_intrinsics(self) -> dict:
        P = self.P1
        return {"fx": float(P[0, 0]), "fy": float(P[1, 1]),
                "cx": float(P[0, 2]), "cy": float(P[1, 2]),
                "width": self.size[0], "height": self.size[1]}

    # ---------- 三角测量 ----------
    def triangulate(self, pts_l: np.ndarray, pts_r: np.ndarray) -> np.ndarray:
        return triangulate(self.P1, self.P2, pts_l, pts_r)

    def reprojection_error(self, pts3d: np.ndarray,
                           pts_l: np.ndarray, pts_r: np.ndarray) -> np.ndarray:
        """返回每个点的总重投影误差（像素）。用于剔除误匹配。"""
        n = len(pts3d)
        X = np.hstack([pts3d, np.ones((n, 1))])           # (N,4)
        proj_l = X @ self.P1.T                            # (N,3) 齐次 (x, y, w)
        proj_r = X @ self.P2.T
        proj_l = proj_l[:, :2] / proj_l[:, 2:3]           # 除以 w（第 3 列，不是第 4 列）
        proj_r = proj_r[:, :2] / proj_r[:, 2:3]
        el = np.linalg.norm(proj_l - np.asarray(pts_l, float), axis=1)
        er = np.linalg.norm(proj_r - np.asarray(pts_r, float), axis=1)
        return el + er

    @property
    def baseline_mm(self) -> float:
        return self.calib.baseline_mm

    @property
    def focal_px(self) -> float:
        return float(self.P1[0, 0])

    def depth_error_per_px(self, z_mm: float) -> float:
        """给定深度处，1 像素视差误差对应多少毫米深度误差。"""
        f = self.focal_px
        b = self.baseline_mm
        return (z_mm * z_mm) / (f * b)


def load_rig_if_available(calib_path: str = DEFAULT_OUT) -> "StereoRig | None":
    if not os.path.exists(calib_path):
        return None
    try:
        return StereoRig(calib_path)
    except Exception as e:
        print(f"[stereo] 标定文件载入失败：{e}", flush=True)
        return None
