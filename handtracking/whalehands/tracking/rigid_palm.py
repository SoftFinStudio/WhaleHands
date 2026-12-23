# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Local wrist flow, stereo disparity and delayed landmark corrections."""
from __future__ import annotations

import math
from collections import deque
from dataclasses import dataclass
from typing import Protocol

import cv2
import numpy as np

from ._one_euro import _OneEuro3D


class StereoRig(Protocol):
    rect_intrinsics: dict[str, float]
    baseline_mm: float
    v_offset: float


# 解剖刚性掌骨 4 点（手腕 0、食指根 5、中指根 9、无名指根 13，不含拇指与小指）
RIGID_IDXS = np.array([0, 5, 9, 13], dtype=np.int64)
MIN_DISP_PX = 40.0
MAX_DISP_PX = 265.0

_LK_PARAMS = dict(
    winSize=(15, 15),
    maxLevel=2,
    criteria=(cv2.TERM_CRITERIA_EPS | cv2.TERM_CRITERIA_COUNT, 12, 0.03),
)


def kabsch_se3(src: np.ndarray, dst: np.ndarray,
               weights: np.ndarray | None = None,
               allow_scale: bool = False) -> tuple[np.ndarray, np.ndarray, float, float]:
    """Fit dst = scale * (R @ src) + translation via weighted Kabsch."""
    src = np.asarray(src, dtype=np.float64)
    dst = np.asarray(dst, dtype=np.float64)
    n = len(src)
    w = np.ones(n, dtype=np.float64) if weights is None else np.asarray(weights, dtype=np.float64)
    w_sum = float(np.sum(w))
    if w_sum < 1e-9 or n < 3:
        t = (np.mean(dst, axis=0) - np.mean(src, axis=0)) if n > 0 else np.zeros(3)
        return np.eye(3, dtype=np.float64), t, 1.0, 0.0

    wn = w / w_sum
    cs = wn @ src
    cd = wn @ dst
    X = src - cs[None, :]
    Y = dst - cd[None, :]
    H = (X.T * wn) @ Y
    U, S, Vt = np.linalg.svd(H)
    d = np.linalg.det(Vt.T @ U.T)
    D = np.diag([1.0, 1.0, -1.0 if d < 0 else 1.0])
    R = Vt.T @ D @ U.T

    if allow_scale:
        var_x = float(np.sum(wn * np.sum(X * X, axis=1)))
        s = float(np.sum(S * np.diag(D)) / max(var_x, 1e-9)) if var_x > 1e-7 else 1.0
        s = float(np.clip(s, 0.80, 1.25))
    else:
        s = 1.0

    t = cd - s * (R @ cs)
    pred = s * (src @ R.T) + t[None, :]
    rms = float(np.sqrt(np.sum(wn * np.sum((pred - dst) ** 2, axis=1))))
    return R, t, s, rms


@dataclass
class RigidPalmState:
    active: bool
    wrist_3d: np.ndarray        # (3,) 米，60Hz 刚性腕部 3D 锚点（左目校正相机系）
    wrist_uv: np.ndarray        # (2,) 校正左图腕部像素坐标
    inliers: int                # 当前左目光流皮肤内点数
    ncc_hits: int               # 当前直接双目 NCC 命中点数（0~9）
    source: str                 # "flow_ncc" / "flow_hold" / "inactive"
    speed_pxps: float           # 腕部 2D 像素速度（px/s）
    z_m: float                  # 当前双目绝对深度（米）
    disp_px: float = 0.0
    palm_span_px: float = 90.0


class _RigidWristSlot:
    """Track a wrist using local flow and stereo patch matching."""

    def __init__(self, slot_name: str, fx: float, fy: float, cx: float, cy: float, B: float,
                 use_ncc_bias: bool = True):
        self.slot_name = slot_name
        self.fx, self.fy, self.cx, self.cy, self.B = fx, fy, cx, cy, B
        self.use_ncc_bias = use_ncc_bias
        self.min_disp: float = float(max(24.0, (fx * B) / 1.15))
        self.max_disp: float = float(min(420.0, (fx * B) / 0.16))

        self.active: bool = False
        self.wrist_uv: np.ndarray | None = None    # (2,) 校正左图腕部 0 像素坐标
        self.disp_sm: float | None = None
        self.disp_vel: float = 0.0
        self.disp_buf: deque[float] = deque(maxlen=3)
        self.ncc_raw_ring: deque[tuple[float, float]] = deque(maxlen=30)
        self.ncc_bias_px: float = -2.2
        self.uv_ring: deque[tuple[float, np.ndarray]] = deque(maxlen=30)  # 延迟观测 VIO 时间对齐缓冲（500ms）
        self.w3d_ring: deque[tuple[float, np.ndarray]] = deque(maxlen=30)
        self.uv_hist: deque[np.ndarray] = deque(maxlen=10)
        self.wrist_3d: np.ndarray | None = None    # (3,) 米（单级物理门控平滑输出）
        self.wrist_flt = _OneEuro3D(min_cutoff=1.10, beta=28.0, d_cutoff=1.8, max_innov_m=0.0085, max_speed_mps=2.2)
        self._pending_drift_uv: np.ndarray = np.zeros(2, dtype=np.float64)
        self.rigid4_disp_latest: float | None = None
        self.rigid4_disp_t: float = -1e9
        self._ncc_miss_cnt: int = 0
        self._big_err_cnt: int = 0

        self.palm_axis_uv: np.ndarray = np.array([0.0, 1.0], dtype=np.float64)
        self.palm_span_px: float = 90.0
        self.palm_center_off_uv: np.ndarray = np.array([0.0, 60.0], dtype=np.float64)  # 掌指核 [5,9,13,17] 相对腕点 0 的 2D 偏移
        self.palm_dz_m: float = 0.0
        self._palm_dz_inited: bool = False
        self.last_t: float = -1e9
        self.speed_pxps: float = 0.0
        self.last_inliers: int = 0
        self.last_net_uv_disp: float = 0.0

        self.feat_l: np.ndarray | None = None      # (N, 2) float32
        self.frames_since_reseed: int = 0

    def reset(self):
        self.active = False
        self.wrist_uv = None
        self.disp_sm = None
        self.disp_vel = 0.0
        self.disp_buf.clear()
        self.ncc_raw_ring.clear()
        self.ncc_bias_px = -2.2
        self.uv_ring.clear()
        self.w3d_ring.clear()
        self.uv_hist.clear()
        self.rigid4_disp_latest = None
        self._ncc_miss_cnt = 0
        self._big_err_cnt = 0
        self.wrist_3d = None
        self.wrist_flt.reset()
        self._pending_drift_uv = np.zeros(2, dtype=np.float64)
        self.feat_l = None
        self.last_inliers = 0
        self.last_net_uv_disp = 0.0
        self.speed_pxps = 0.0
        self.palm_center_off_uv = np.array([0.0, 60.0], dtype=np.float64)
        self.palm_dz_m = 0.0
        self._palm_dz_inited = False

    def set_palm_dz(self, dz_m: float):
        """Set palm minus wrist depth in metres for converting palm disparity."""
        dz_c = float(np.clip(dz_m, -0.105, 0.105))
        if not self._palm_dz_inited:
            self.palm_dz_m = dz_c
            self._palm_dz_inited = True
        else:
            self.palm_dz_m = 0.70 * self.palm_dz_m + 0.30 * dz_c

    def _uv_disp_to_3d(self, uv: np.ndarray, disp: float) -> np.ndarray:
        if self.use_ncc_bias:
            z = float(np.clip(self.fx * self.B / max(disp, 1.0), 0.16, 1.15))
        else:
            z = float(np.clip(self.fx * self.B / max(disp, 1.0) + 0.012, 0.16, 1.15))
        return np.array([(uv[0] - self.cx) / self.fx * z,
                         (uv[1] - self.cy) / self.fy * z,
                         z], dtype=np.float64)

    def lookup_ncc_raw_at(self, ts: float) -> float | None:
        """Interpolate raw historical disparity at exposure time."""
        if not self.ncc_raw_ring:
            return None
        if ts <= self.ncc_raw_ring[0][0]:
            return float(self.ncc_raw_ring[0][1])
        if ts >= self.ncc_raw_ring[-1][0]:
            return float(self.ncc_raw_ring[-1][1])
        prev_t, prev_d = self.ncc_raw_ring[0]
        for cur_t, cur_d in self.ncc_raw_ring:
            if cur_t >= ts:
                span = cur_t - prev_t
                if span > 1e-6:
                    a = (ts - prev_t) / span
                    return float((1.0 - a) * prev_d + a * cur_d)
                return float(cur_d)
            prev_t, prev_d = cur_t, cur_d
        return float(self.ncc_raw_ring[-1][1])

    def update_ncc_bias_from_stereo(self, solved_wrist_z_m: float, scout_ts: float):
        """Estimate a slowly varying surface-to-joint disparity bias."""
        if not self.use_ncc_bias or not self.active or solved_wrist_z_m < 0.16 or solved_wrist_z_m > 1.15:
            return
        d_true = float(self.fx * self.B / solved_wrist_z_m)
        if not (self.min_disp <= d_true <= self.max_disp):
            return
        d_raw = self.lookup_ncc_raw_at(scout_ts)
        if d_raw is None:
            return
        bias_obs = float(np.clip(d_true - d_raw, -18.0, 18.0))
        step = float(np.clip(bias_obs - self.ncc_bias_px, -3.5, 3.5))
        self.ncc_bias_px = float(np.clip(self.ncc_bias_px + 0.20 * step, -18.0, 18.0))

    def _lookup_uv_at(self, ts: float) -> np.ndarray:
        """Interpolate image position for an asynchronous landmark sample."""
        if not self.uv_ring:
            return self.wrist_uv.copy()
        if ts <= self.uv_ring[0][0]:
            return self.uv_ring[0][1].copy()
        if ts >= self.uv_ring[-1][0]:
            return self.uv_ring[-1][1].copy()
        prev_t, prev_uv = self.uv_ring[0]
        for cur_t, cur_uv in self.uv_ring:
            if cur_t >= ts:
                span = cur_t - prev_t
                if span > 1e-6:
                    alpha = (ts - prev_t) / span
                    return (1.0 - alpha) * prev_uv + alpha * cur_uv
                return cur_uv.copy()
            prev_t, prev_uv = cur_t, cur_uv
        return self.uv_ring[-1][1].copy()

    def lookup_wrist3d_at(self, ts: float) -> np.ndarray | None:
        """Interpolate 3D position for an asynchronous pose sample."""
        if not self.w3d_ring:
            return None if self.wrist_3d is None else self.wrist_3d.copy()
        if ts <= self.w3d_ring[0][0]:
            return self.w3d_ring[0][1].copy()
        if ts >= self.w3d_ring[-1][0]:
            return self.w3d_ring[-1][1].copy()
        prev_t, prev_p = self.w3d_ring[0]
        for cur_t, cur_p in self.w3d_ring:
            if cur_t >= ts:
                span = cur_t - prev_t
                if span > 1e-6:
                    a = (ts - prev_t) / span
                    return (1.0 - a) * prev_p + a * cur_p
                return cur_p.copy()
            prev_t, prev_p = cur_t, cur_p
        return self.w3d_ring[-1][1].copy()

    def _skin_mask_roi(self, bgr_roi: np.ndarray) -> np.ndarray:
        """Use a permissive YCrCb mask to reduce background features."""
        ycrcb = cv2.cvtColor(bgr_roi, cv2.COLOR_BGR2YCrCb)
        mask = cv2.inRange(ycrcb, (35, 130, 80), (245, 180, 136))
        if int(np.count_nonzero(mask)) < 80:
            # 极端逆光兜底：返回全 1，由多边形限制在掌根内
            return np.full(bgr_roi.shape[:2], 255, dtype=np.uint8)
        return mask

    def _seed_skin_features(self, bgrL: np.ndarray, gL: np.ndarray):
        """Restrict corners to the proximal palm and wrist."""
        if self.wrist_uv is None:
            return
        H, W = gL.shape[:2]
        w_uv = self.wrist_uv
        u_dir = self.palm_axis_uv
        v_dir = np.array([-u_dir[1], u_dir[0]], dtype=np.float64)
        plen = max(45.0, min(self.palm_span_px, 180.0))

        half_w = 13.0
        p_back = w_uv - u_dir * 6.0
        p_front = w_uv + u_dir * min(26.0, plen * 0.34)
        poly = np.array([
            p_back - v_dir * half_w,
            p_back + v_dir * half_w,
            p_front + v_dir * half_w,
            p_front - v_dir * half_w,
        ], dtype=np.int32)

        x0 = max(8, int(np.min(poly[:, 0])) - 4)
        y0 = max(8, int(np.min(poly[:, 1])) - 4)
        x1 = min(W - 8, int(np.max(poly[:, 0])) + 4)
        y1 = min(H - 8, int(np.max(poly[:, 1])) + 4)
        if x1 - x0 < 20 or y1 - y0 < 20:
            return

        poly_mask = np.zeros((y1 - y0, x1 - x0), dtype=np.uint8)
        cv2.fillConvexPoly(poly_mask, poly - np.array([[x0, y0]], dtype=np.int32), 255)
        skin_mask = self._skin_mask_roi(bgrL[y0:y1, x0:x1])
        mask = cv2.bitwise_and(poly_mask, skin_mask)
        if int(np.count_nonzero(mask)) < 60:
            mask = poly_mask

        corners = cv2.goodFeaturesToTrack(
            gL[y0:y1, x0:x1], maxCorners=24, qualityLevel=0.012, minDistance=5, mask=mask, blockSize=5
        )
        if corners is not None and len(corners) >= 4:
            self.feat_l = (corners.reshape(-1, 2).astype(np.float32) + np.array([[x0, y0]], dtype=np.float32))
            self.frames_since_reseed = 0

    def _lk_left_roi(self, prev_g: np.ndarray, cur_g: np.ndarray, pts: np.ndarray,
                     pad: int = 38) -> tuple[np.ndarray, np.ndarray]:
        """Check forward and backward Lucas-Kanade flow in a local crop."""
        H, W = cur_g.shape[:2]
        x0 = max(0, int(math.floor(float(np.min(pts[:, 0])))) - pad)
        y0 = max(0, int(math.floor(float(np.min(pts[:, 1])))) - pad)
        x1 = min(W, int(math.ceil(float(np.max(pts[:, 0])))) + pad)
        y1 = min(H, int(math.ceil(float(np.max(pts[:, 1])))) + pad)
        if x1 - x0 < 20 or y1 - y0 < 20:
            return np.zeros((len(pts), 2), dtype=np.float32), np.zeros(len(pts), dtype=bool)

        off = np.array([[x0, y0]], dtype=np.float32)
        p0_loc = (pts - off).reshape(-1, 1, 2)
        rp = prev_g[y0:y1, x0:x1]
        rc = cur_g[y0:y1, x0:x1]
        p1_loc, st1, _ = cv2.calcOpticalFlowPyrLK(rp, rc, p0_loc, None, **_LK_PARAMS)
        if p1_loc is None:
            return np.zeros((len(pts), 2), dtype=np.float32), np.zeros(len(pts), dtype=bool)
        pb_loc, stb, _ = cv2.calcOpticalFlowPyrLK(rc, rp, p1_loc, None, **_LK_PARAMS)
        p1_2 = p1_loc.reshape(-1, 2)
        fb = np.linalg.norm(pb_loc.reshape(-1, 2) - (pts - off), axis=1)
        ok = (st1.ravel() == 1) & (stb.ravel() == 1) & (fb < 1.2)
        return p1_2 + off, ok

    def _ncc_one(self, gL: np.ndarray, gR: np.ndarray, u: float, v: float,
                 v_offset: float, d_est: float | None,
                 half: int = 15, search_r: int = 24, min_std: float = 2.0) -> tuple[float | None, float]:
        """Match one epipolar patch, checking gradient, peak sharpness and uniqueness."""
        H, W = gL.shape[:2]
        iu, iv = int(round(u)), int(round(v))
        if iu - half < 0 or iu + half >= W or iv - half < 0 or iv + half >= H:
            return None, 0.0
        tpl = gL[iv - half: iv + half + 1, iu - half: iu + half + 1]
        t_std = cv2.meanStdDev(tpl)[1][0, 0]
        if t_std < min_std:
            return None, 0.0
        gx = cv2.norm(tpl[:, 2:], tpl[:, :-2], cv2.NORM_L1) / (tpl.shape[0] * (tpl.shape[1]-2))
        if gx < 0.60:
            return None, 0.0

        d_lo = max(self.min_disp, d_est - search_r) if d_est is not None else self.min_disp
        d_hi = min(self.max_disp, d_est + search_r) if d_est is not None else self.max_disp
        vr = int(round(v - v_offset))
        ry0 = max(0, vr - half - 4)
        ry1 = min(H, vr + half + 5)
        rx0 = max(0, int(math.floor(u - d_hi)) - half)
        rx1 = min(W, int(math.ceil(u - d_lo)) + half + 1)
        if ry1 - ry0 < 2 * half + 1 or rx1 - rx0 < 2 * half + 5:
            return None, 0.0

        res = cv2.matchTemplate(gR[ry0:ry1, rx0:rx1], tpl, cv2.TM_CCOEFF_NORMED)
        _, mv, _, ml = cv2.minMaxLoc(res)
        min_mv = 0.72 if t_std < 3.2 else 0.58
        if mv < min_mv:
            return None, float(mv)
        mx, my = ml
        row_c = res.max(axis=0)
        L_c = len(row_c)
        l6 = float(row_c[max(0, mx - 6)])
        r6 = float(row_c[min(L_c - 1, mx + 6)])
        sharp = float(mv - 0.5 * (l6 + r6))
        if sharp < 0.012:
            return None, float(mv)
        if L_c >= 28:
            far = np.abs(np.arange(L_c) - mx) >= 12
            if np.any(far) and (float(mv) - float(row_c[far].max())) < 0.022:
                return None, float(mv)

        sub_x = float(mx)
        if 0 < mx < res.shape[1] - 1:
            c0, c1, c2 = float(res[my, mx - 1]), float(res[my, mx]), float(res[my, mx + 1])
            dn = c0 - 2.0 * c1 + c2
            if abs(dn) > 1e-6:
                sub_x += float(np.clip(0.5 * (c0 - c2) / dn, -0.5, 0.5))
        disp = float(u - (rx0 + sub_x + half))
        if not (self.min_disp <= disp <= self.max_disp):
            return None, float(mv)
        return disp, float(mv)

    def _measure_palm_band_disp(self, bgrL: np.ndarray, gL: np.ndarray, gR: np.ndarray,
                                v_offset: float, d_wrist_est: float | None,
                                search_r: int = 34, full_scan: bool = False) -> tuple[float | None, float, float]:
        """Match a horizontal palm band and convert disparity to the wrist."""
        if self.wrist_uv is None:
            return None, 0.0, 0.0
        H, W = gL.shape[:2]
        cu = float(self.wrist_uv[0] + self.palm_center_off_uv[0])
        cv_y = float(self.wrist_uv[1] + self.palm_center_off_uv[1])
        span = float(np.clip(self.palm_span_px, 50.0, 175.0))
        hx = int(np.clip(round(span * 0.58), 32, 62))
        hy = int(np.clip(round(span * 0.28), 15, 28))

        d_palm_est = None
        if d_wrist_est is not None and self.min_disp <= d_wrist_est <= self.max_disp:
            z_w = float(np.clip(self.fx * self.B / max(d_wrist_est, 1.0), 0.16, 1.15))
            z_p = float(np.clip(z_w + self.palm_dz_m, 0.16, 1.15))
            d_palm_est = float(np.clip(self.fx * self.B / z_p, self.min_disp, self.max_disp))

        if full_scan:
            if self.disp_sm is not None and (cu - self.disp_sm) < float(hx + 16):
                return None, 0.0, 0.0
            if cu < 110.0:
                return None, 0.0, 0.0
        elif d_palm_est is not None:
            avail_r = cu - d_palm_est - 8.0
            if avail_r < 24.0:
                return None, 0.0, 0.0
            if avail_r < hx:
                hx = int(max(24, avail_r))

        iu, iv = int(round(cu)), int(round(cv_y))
        if iu - hx < 0 or iu + hx >= W or iv - hy < 0 or iv + hy >= H:
            return None, 0.0, 0.0

        patch_bgr = bgrL[iv - hy: iv + hy + 1, iu - hx: iu + hx + 1]
        ycrcb = cv2.cvtColor(patch_bgr, cv2.COLOR_BGR2YCrCb)
        sk_m = cv2.inRange(ycrcb, (35, 130, 80), (245, 180, 136))
        if float(np.count_nonzero(sk_m)) < 0.35 * sk_m.size:
            return None, 0.0, 0.0

        tpl = gL[iv - hy: iv + hy + 1, iu - hx: iu + hx + 1]
        gx = float(np.mean(np.abs(tpl[:, 2:].astype(np.float32) - tpl[:, :-2].astype(np.float32))))
        if gx < 1.4:
            return None, 0.0, 0.0

        if full_scan or d_palm_est is None:
            d_lo, d_hi = self.min_disp, self.max_disp
        else:
            d_lo = max(self.min_disp, d_palm_est - search_r)
            d_hi = min(self.max_disp, d_palm_est + search_r)

        vr = int(round(cv_y - v_offset))
        ry0 = max(0, vr - hy - 4)
        ry1 = min(H, vr + hy + 5)
        rx0 = max(0, int(math.floor(cu - d_hi)) - hx)
        rx1 = min(W, int(math.ceil(cu - d_lo)) + hx + 1)
        if ry1 - ry0 < 2 * hy + 1 or rx1 - rx0 < 2 * hx + 5:
            return None, 0.0, 0.0

        res = cv2.matchTemplate(gR[ry0:ry1, rx0:rx1], tpl, cv2.TM_CCOEFF_NORMED)
        _, mv, _, ml = cv2.minMaxLoc(res)
        min_mv = 0.76 if full_scan else 0.72
        if mv < min_mv:
            return None, float(mv), 0.0

        mx, my = ml
        row_c = res.max(axis=0)
        L_c = len(row_c)
        l6 = float(row_c[max(0, mx - 6)])
        r6 = float(row_c[min(L_c - 1, mx + 6)])
        sharp = float(mv - 0.5 * (l6 + r6))
        far = np.abs(np.arange(L_c) - mx) >= 10
        margin = float(mv - float(row_c[far].max())) if np.any(far) else sharp
        min_margin = 0.065 if full_scan else 0.040
        if sharp < 0.018 or margin < min_margin:
            return None, float(mv), float(margin)

        sub_x = float(mx)
        if 0 < mx < res.shape[1] - 1:
            c0, c1, c2 = float(res[my, mx - 1]), float(res[my, mx]), float(res[my, mx + 1])
            dn = c0 - 2.0 * c1 + c2
            if abs(dn) > 1e-6:
                sub_x += float(np.clip(0.5 * (c0 - c2) / dn, -0.5, 0.5))
        d_palm = float(cu - (rx0 + sub_x + hx))
        if not (self.min_disp <= d_palm <= self.max_disp):
            return None, float(mv), float(margin)

        z_palm = float(np.clip(self.fx * self.B / max(d_palm, 1.0), 0.16, 1.15))
        z_wrist = float(np.clip(z_palm - self.palm_dz_m, 0.16, 1.15))
        d_wrist = float(np.clip(self.fx * self.B / z_wrist, self.min_disp, self.max_disp))
        return d_wrist, float(mv), float(margin)

    def _is_skin_patch(self, bgrL: np.ndarray, u: float, v: float, r: int = 6, min_frac: float = 0.68) -> bool:
        """Check the fraction of pixels passing the YCrCb mask."""
        H, W = bgrL.shape[:2]
        iu, iv = int(round(u)), int(round(v))
        if iu - r < 0 or iu + r >= W or iv - r < 0 or iv + r >= H:
            return False
        patch = bgrL[iv - r: iv + r + 1, iu - r: iu + r + 1]
        ycrcb = cv2.cvtColor(patch, cv2.COLOR_BGR2YCrCb)
        m = cv2.inRange(ycrcb, (35, 130, 80), (245, 180, 136))
        return float(np.count_nonzero(m)) >= min_frac * m.size

    def _measure_direct_wrist_disp(self, bgrL: np.ndarray, gL: np.ndarray, gR: np.ndarray,
                                   v_offset: float, search_r: int = 24,
                                   d_center: float | None = None,
                                   ref_disp: float | None = None) -> tuple[float | None, int, float, int]:
        """Combine several wrist and palm patch matches using confidence weights."""
        if self.wrist_uv is None:
            return None, 0, 0.0, 0
        w_uv = self.wrist_uv
        u_dir = self.palm_axis_uv
        v_dir = np.array([-u_dir[1], u_dir[0]], dtype=np.float64)
        d_est_use = d_center if d_center is not None else self.disp_sm
        max_span_anat = (float(d_est_use) * 0.85) if (d_est_use is not None and d_est_use >= self.min_disp) else 150.0
        span = float(np.clip(self.palm_span_px, 48.0, min(155.0, max(90.0, max_span_anat))))

        grid_spec = (
            # (along_frac, lat_px, half, require_skin, base_w)
            (0.00,   0.0, 15, True, 1.3),
            (0.00, +10.0, 15, True, 1.1),
            (0.00, -10.0, 15, True, 1.1),
            (0.22,   0.0, 14, True, 1.3),
            (0.22, +13.0, 14, True, 1.0),
            (0.22, -13.0, 14, True, 1.0),
            (0.42,   0.0, 14, True, 1.1),
            (0.42, +13.0, 14, True, 0.85),
            (0.42, -13.0, 14, True, 0.85),
        )
        gate_px = 28.0 if (d_est_use is None or d_est_use < 150.0) else 34.0
        obs = []  # (du, dv, d, w, sc, is_wrist_row)
        for af, lp, hf, req_skin, bw in grid_spec:
            pt = w_uv + u_dir * (af * span) + v_dir * lp
            if d_est_use is not None and (float(pt[0]) - float(d_est_use)) < (hf + 6.0):
                continue
            if req_skin and not self._is_skin_patch(bgrL, float(pt[0]), float(pt[1]), r=6, min_frac=0.68):
                continue
            d, sc = self._ncc_one(gL, gR, float(pt[0]), float(pt[1]), v_offset, d_est_use, half=hf, search_r=search_r, min_std=2.0)
            if d is not None and sc >= 0.68:
                if ref_disp is not None and abs(float(d) - ref_disp) > gate_px:
                    continue
                du = (float(pt[0]) - float(w_uv[0])) * 0.01
                dv = (float(pt[1]) - float(w_uv[1])) * 0.01
                q_sc = max(0.05, float(sc) - 0.55)
                obs.append((du, dv, float(d), float(bw * (q_sc * q_sc)), float(sc), af == 0.0))

        if len(obs) < 2:
            for af_fb in (0.00, 0.20):
                pt = w_uv + u_dir * (af_fb * span)
                if d_est_use is not None and (float(pt[0]) - float(d_est_use)) < 26.0:
                    continue
                if not self._is_skin_patch(bgrL, float(pt[0]), float(pt[1]), r=8, min_frac=0.62):
                    continue
                d, sc = self._ncc_one(gL, gR, float(pt[0]), float(pt[1]), v_offset, d_est_use, half=20, search_r=search_r, min_std=1.8)
                if d is not None and sc >= 0.74:
                    if ref_disp is not None and abs(float(d) - ref_disp) > gate_px:
                        continue
                    du = (float(pt[0]) - float(w_uv[0])) * 0.01
                    dv = (float(pt[1]) - float(w_uv[1])) * 0.01
                    q_sc = max(0.05, float(sc) - 0.55)
                    obs.append((du, dv, float(d), float(1.4 * (q_sc * q_sc)), float(sc), af_fb == 0.0))

        # 极端光照/戴袖兜底：若实心皮肤全部被过滤，退回宽容腕心 3 点匹配
        if not obs:
            for lp in (0.0, +10.0, -10.0):
                pt = w_uv + v_dir * lp
                if d_est_use is not None and (float(pt[0]) - float(d_est_use)) < 20.0:
                    continue
                d, sc = self._ncc_one(gL, gR, float(pt[0]), float(pt[1]), v_offset, d_est_use, half=15, search_r=search_r, min_std=2.0)
                if d is not None and sc >= 0.68:
                    if ref_disp is not None and abs(float(d) - ref_disp) > gate_px:
                        continue
                    q_sc = max(0.05, float(sc) - 0.55)
                    obs.append((0.0, 0.0, float(d), float(q_sc * q_sc), float(sc), True))

        if not obs:
            return None, 0, 0.0, 0

        order = sorted(obs, key=lambda o: o[2])
        w_tot = sum(o[3] for o in order)
        acc = 0.0
        d_med = order[len(order) // 2][2]
        for o in order:
            acc += o[3]
            if acc >= 0.5 * w_tot:
                d_med = o[2]
                break
        obs = [o for o in obs if abs(o[2] - d_med) <= 12.0]
        if not obs:
            return d_med, 1, 0.70, 0
        mean_sc = float(np.mean([o[4] for o in obs]))

        wrist_obs = [o for o in obs if o[5]]
        n_w_hits = len(wrist_obs)
        if len(obs) >= 4 and len(wrist_obs) < len(obs):
            A = np.array([[1.0, o[0], o[1]] for o in obs], dtype=np.float64)
            y = np.array([o[2] for o in obs], dtype=np.float64)
            w = np.array([o[3] for o in obs], dtype=np.float64)
            reg = np.diag([0.0, 0.35, 0.35])
            theta = np.array([d_med, 0.0, 0.0], dtype=np.float64)
            for _ in range(2):
                res = np.abs(A @ theta - y)
                hw = w * np.where(res <= 2.5, 1.0, 2.5 / np.maximum(res, 1e-6))
                AtW = A.T * hw[None, :]
                try:
                    theta = np.linalg.solve(AtW @ A + reg, AtW @ y)
                except np.linalg.LinAlgError:
                    break
            d_est = float(np.clip(theta[0], float(np.min(y)), float(np.max(y))))
            good_w = [o[2] for o in wrist_obs if o[4] >= 0.84]
            if len(good_w) >= 2:
                w_med = float(np.median(good_w))
                if abs(w_med - d_est) <= 7.0:
                    d_est = 0.35 * w_med + 0.65 * d_est
            return d_est, len(obs), mean_sc, n_w_hits

        order2 = sorted(obs, key=lambda o: o[2])
        w_tot2 = sum(o[3] for o in order2)
        acc2 = 0.0
        for o in order2:
            acc2 += o[3]
            if acc2 >= 0.5 * w_tot2:
                return float(o[2]), len(obs), mean_sc, n_w_hits
        return float(order2[len(order2) // 2][2]), len(obs), mean_sc, n_w_hits

    def step_60hz(self, prev_gL: np.ndarray | None, bgrL: np.ndarray,
                  gL: np.ndarray, gR: np.ndarray, v_offset: float, ts: float,
                  freeze_flow: bool = False) -> RigidPalmState:
        """Update wrist pixels by temporal flow and depth by absolute disparity."""
        if not self.active or self.wrist_uv is None or self.disp_sm is None:
            return RigidPalmState(False, np.zeros(3), np.zeros(2), 0, 0, "inactive", 0.0, 0.0)

        dt = max(1e-3, min(ts - self.last_t, 0.1)) if self.last_t > 0 else (1.0 / 60.0)
        self.last_t = ts
        self.frames_since_reseed += 1

        if freeze_flow:
            self.uv_ring.append((ts, self.wrist_uv.copy()))
            self.uv_hist.append(self.wrist_uv.copy())
            self.w3d_ring.append((ts, self.wrist_3d.copy()))
            return RigidPalmState(
                active=True,
                wrist_3d=self.wrist_3d.copy(),
                wrist_uv=self.wrist_uv.copy(),
                inliers=0,
                ncc_hits=0,
                source="flow_hold",
                speed_pxps=0.0,
                z_m=float(self.wrist_3d[2]),
                disp_px=float(self.disp_sm),
                palm_span_px=float(self.palm_span_px),
            )

        # 1) 60Hz 左目皮肤光流更新 wrist_uv（2D 纯平移）
        n_in = 0
        if prev_gL is not None and self.feat_l is not None and len(self.feat_l) >= 4:
            p1, ok = self._lk_left_roi(prev_gL, gL, self.feat_l)
            if int(np.sum(ok)) >= 4:
                d_uv = p1[ok] - self.feat_l[ok]
                med_d = np.median(d_uv, axis=0)
                dev = np.linalg.norm(d_uv - med_d[None, :], axis=1)
                thr = max(1.2, 2.5 * float(np.median(dev)))
                inl = dev <= thr
                n_in = int(np.sum(inl))
                if n_in >= 3:
                    step_uv = np.mean(d_uv[inl], axis=0)
                    mag = float(np.linalg.norm(step_uv))
                    if mag < 0.14:
                        step_uv = step_uv * (mag / 0.14)
                        mag = float(np.linalg.norm(step_uv))
                    elif mag > 55.0:
                        step_uv = np.zeros(2, dtype=np.float64)
                        n_in = 0
                    H, W = gL.shape[:2]
                    self.wrist_uv = np.clip(self.wrist_uv + step_uv, [8.0, 8.0], [W - 8.0, H - 8.0])
                    self.feat_l = p1[ok][inl].astype(np.float32)
                    self.speed_pxps = 0.60 * self.speed_pxps + 0.40 * (mag / dt)

        if float(np.linalg.norm(self._pending_drift_uv)) > 0.05:
            H, W = gL.shape[:2]
            step_drift = self._pending_drift_uv * 0.25
            self._pending_drift_uv -= step_drift
            self.wrist_uv = np.clip(self.wrist_uv + step_drift, [8.0, 8.0], [W - 8.0, H - 8.0])

        self.last_inliers = n_in
        if n_in < 8 or self.frames_since_reseed >= 25:
            self._seed_skin_features(bgrL, gL)

        # 记录历史轨迹（供后台异步侦察按时间戳精准对齐误差）与短期净位移
        self.uv_ring.append((ts, self.wrist_uv.copy()))
        self.uv_hist.append(self.wrist_uv.copy())
        net_uv_disp = float(np.linalg.norm(self.wrist_uv - self.uv_hist[0])) if len(self.uv_hist) >= 5 else 0.0
        self.last_net_uv_disp = net_uv_disp

        bias_now = self.ncc_bias_px if self.use_ncc_bias else 0.0
        fresh_w0 = (self.rigid4_disp_latest if (self.rigid4_disp_latest is not None and (ts - self.rigid4_disp_t) < 0.25) else None)
        ref_raw = (fresh_w0 - bias_now) if fresh_w0 is not None else None
        cur_z = float(np.clip(self.fx * self.B / max(self.disp_sm, 1.0), 0.16, 1.15))
        dz_per_px = (cur_z * cur_z) / max(self.fx * self.B, 1e-6)
        sr_use = int(np.clip(round(0.065 / max(dz_per_px, 1e-5)), 20, 38))
        if ref_raw is not None and abs((self.disp_sm - bias_now) - ref_raw) > 34.0:
            d_search_center = float(np.clip(ref_raw, self.min_disp, self.max_disp))
            sr_use = max(sr_use, 32)
        else:
            d_search_center = float(np.clip(self.disp_sm - bias_now, self.min_disp, self.max_disp))

        d_grid, ncc_hits, grid_sc, n_w_hits = self._measure_direct_wrist_disp(
            bgrL, gL, gR, v_offset, search_r=sr_use, d_center=d_search_center, ref_disp=ref_raw
        )

        d_band = None
        band_mv = 0.0
        band_mg = 0.0
        strong_grid = (d_grid is not None and ncc_hits >= 4 and n_w_hits >= 2 and grid_sc >= 0.84)
        if not strong_grid:
            d_band, band_mv, band_mg = self._measure_palm_band_disp(
                bgrL, gL, gR, v_offset, d_search_center, search_r=max(sr_use, 34), full_scan=False
            )
            weak_or_none_grid = (d_grid is None) or (ncc_hits == 1 and grid_sc < 0.78)
            if d_band is None and weak_or_none_grid and self._ncc_miss_cnt >= 2:
                d_band, band_mv, band_mg = self._measure_palm_band_disp(
                    bgrL, gL, gR, v_offset, None, full_scan=True
                )

        d_raw = None
        if strong_grid:
            d_raw = d_grid
        elif d_band is not None and d_grid is not None:
            if n_w_hits == 0 and band_mg >= 0.085 and band_mv >= 0.80:
                d_raw = d_band
            elif abs(d_band - d_grid) <= 14.0:
                if ncc_hits >= 3 and n_w_hits >= 1 and grid_sc >= 0.80:
                    w_b = 0.25
                else:
                    w_b = 0.72 if band_mg >= 0.08 else 0.50
                d_raw = w_b * d_band + (1.0 - w_b) * d_grid
            elif band_mg >= 0.085 and band_mv >= 0.80 and (n_w_hits == 0 or ncc_hits <= 2 or grid_sc < 0.84):
                d_raw = d_band
            else:
                d_raw = d_grid
            ncc_hits = max(ncc_hits, 4)
        elif d_band is not None:
            d_raw = d_band
            ncc_hits = max(ncc_hits, 4)
        elif d_grid is not None:
            d_raw = d_grid

        d_obs = None
        if d_raw is not None:
            if d_band is not None or ncc_hits >= 2 or grid_sc >= 0.78:
                self._ncc_miss_cnt = 0
            else:
                self._ncc_miss_cnt += 1
            self.ncc_raw_ring.append((ts, float(d_raw)))
            d_obs = float(np.clip(d_raw + bias_now, self.min_disp, self.max_disp))
        else:
            self._ncc_miss_cnt += 1
            if self._ncc_miss_cnt >= 4 and fresh_w0 is not None:
                d_obs = float(self.disp_sm + 0.25 * (fresh_w0 - self.disp_sm))

        source = "flow_ncc"
        if d_obs is not None:
            self.disp_buf.append(d_obs)
            d_med = float(np.median(self.disp_buf))
            max_step_d = float(np.clip((1.60 * dt) / max(dz_per_px, 1e-5), 3.2, 13.0))
            diff_d = float(np.clip(d_med - self.disp_sm, -max_step_d, max_step_d))
            self.disp_sm = float(np.clip(self.disp_sm + 0.55 * diff_d, self.min_disp, self.max_disp))
        else:
            source = "flow_hold"

        raw_3d = self._uv_disp_to_3d(self.wrist_uv, self.disp_sm)
        self.wrist_3d = self.wrist_flt.filter(raw_3d, dt)
        self.w3d_ring.append((ts, self.wrist_3d.copy()))
        return RigidPalmState(
            active=True,
            wrist_3d=self.wrist_3d.copy(),
            wrist_uv=self.wrist_uv.copy(),
            inliers=n_in,
            ncc_hits=ncc_hits,
            source=source,
            speed_pxps=self.speed_pxps,
            z_m=float(self.wrist_3d[2]),
            disp_px=float(self.disp_sm),
            palm_span_px=float(self.palm_span_px),
        )

    def fuse_left_scout(self, pts_l_rect: np.ndarray, bgrL: np.ndarray,
                        gL: np.ndarray, gR: np.ndarray, v_offset: float, ts: float,
                        pts_r_rect: np.ndarray | None = None,
                        scout_ts: float | None = None) -> bool:
        """Seed the track or apply a time-aligned correction from the detector."""
        p0_l = pts_l_rect[0].astype(np.float64)
        p9_l = pts_l_rect[9].astype(np.float64)
        vec = p9_l - p0_l
        plen = float(np.linalg.norm(vec))
        is_stationary = (self.active and self.last_inliers >= 8 and self.last_net_uv_disp < 5.0)

        p_mcp_c = np.mean(pts_l_rect[[5, 9, 13, 17]].astype(np.float64), axis=0)
        new_p_off = p_mcp_c - p0_l
        if not self.active:
            self.palm_center_off_uv = new_p_off
        else:
            self.palm_center_off_uv = 0.65 * self.palm_center_off_uv + 0.35 * new_p_off

        if plen > 15.0:
            new_axis = vec / plen
            a_ax = 0.18 if is_stationary else 0.50
            blended = (1.0 - a_ax) * self.palm_axis_uv + a_ax * new_axis
            bn = float(np.linalg.norm(blended))
            if bn > 1e-6:
                self.palm_axis_uv = blended / bn
            self.palm_span_px = 0.7 * self.palm_span_px + 0.3 * plen

        if pts_r_rect is not None:
            W_img = float(gR.shape[1])
            pr_min_all = float(np.min(pts_r_rect[[0, 5, 9, 13, 17], 0]))
            pr_max_all = float(np.max(pts_r_rect[[0, 5, 9, 13, 17], 0]))
            u0_r = float(pts_r_rect[0, 0])
            if pr_min_all >= 18.0 and pr_max_all <= (W_img - 18.0) and 24.0 <= u0_r <= (W_img - 24.0):
                dx0 = float(pts_l_rect[0, 0] - u0_r)
                dy0 = abs(float(pts_l_rect[0, 1] - pts_r_rect[0, 1]))
                if self.min_disp <= dx0 <= self.max_disp and dy0 < 5.5:
                    # 用掌指关节做物理合理性交叉验证（腕部与指节深度差物理上限 ~12cm）
                    dx_mcp = pts_l_rect[[5, 9, 13], 0] - pts_r_rect[[5, 9, 13], 0]
                    dy_mcp = np.abs(pts_l_rect[[5, 9, 13], 1] - pts_r_rect[[5, 9, 13], 1])
                    ok_m = (dx_mcp >= self.min_disp) & (dx_mcp <= self.max_disp) & (dy_mcp < 7.0)
                    if int(np.sum(ok_m)) >= 2:
                        d_m = float(np.median(dx_mcp[ok_m]))
                        max_palm_dd = max(28.0, 0.12 * (dx0 * dx0) / max(self.fx * self.B, 1e-6))
                        if abs(dx0 - d_m) <= max_palm_dd:
                            # 解剖腕心比背侧皮肤略远 ~10mm（换算视差 +2.5px 作为皮肤 NCC 参考中心）
                            self.rigid4_disp_latest = float(dx0 + min(5.0, 0.010 * (dx0 * dx0) / max(self.fx * self.B, 1e-6)))
                            self.rigid4_disp_t = ts
                    else:
                        self.rigid4_disp_latest = dx0
                        self.rigid4_disp_t = ts

        if not self.active or self.wrist_uv is None or self.disp_sm is None:
            self.wrist_uv = p0_l.copy()
            init_center = self.rigid4_disp_latest
            init_sr = 36 if init_center is not None else 110
            d_grid0, hits0, sc0, wh0 = self._measure_direct_wrist_disp(
                bgrL, gL, gR, v_offset, search_r=init_sr, d_center=init_center, ref_disp=init_center
            )
            d_raw0 = None
            if d_grid0 is not None and hits0 >= 3 and sc0 >= 0.85:
                d_raw0 = d_grid0
            elif init_center is None:
                d_b0, bmv0, bmg0 = self._measure_palm_band_disp(bgrL, gL, gR, v_offset, None, full_scan=True)
                if d_b0 is not None and bmv0 >= 0.80 and bmg0 >= 0.08:
                    d_raw0 = d_b0
                elif d_grid0 is not None:
                    d_raw0 = d_grid0
                elif d_b0 is not None:
                    d_raw0 = d_b0
            else:
                d_raw0 = d_grid0
            if d_raw0 is not None:
                self.ncc_raw_ring.clear()
                self.ncc_raw_ring.append((ts, float(d_raw0)))
                bias0 = self.ncc_bias_px if self.use_ncc_bias else 0.0
                d0 = float(np.clip(d_raw0 + bias0, self.min_disp, self.max_disp))
            else:
                d0 = self.rigid4_disp_latest
            if d0 is None:
                return False
            self.disp_sm = d0
            self.disp_buf.clear()
            self.disp_buf.append(d0)
            self._ncc_miss_cnt = 0
            self.disp_vel = 0.0
            self.uv_ring.clear()
            self.uv_ring.append((ts, self.wrist_uv.copy()))
            self.uv_hist.clear()
            self.uv_hist.append(self.wrist_uv.copy())
            self.wrist_3d = self._uv_disp_to_3d(self.wrist_uv, self.disp_sm)
            self.wrist_flt.reset()
            self.wrist_flt.filter(self.wrist_3d, 0.016)
            self.w3d_ring.clear()
            self.w3d_ring.append((ts, self.wrist_3d.copy()))
            self._pending_drift_uv = np.zeros(2, dtype=np.float64)
            self.active = True
            self.last_t = ts
            self._seed_skin_features(bgrL, gL)
            return True

        ref_uv = self._lookup_uv_at(scout_ts if scout_ts is not None else ts)
        drift_vec = p0_l - ref_uv
        err_2d = float(np.linalg.norm(drift_vec))

        if err_2d > 75.0 or (self.last_inliers < 3 and err_2d > 26.0):
            self._big_err_cnt += 1
            if self._big_err_cnt >= 2:
                self._big_err_cnt = 0
                if err_2d > 140.0:
                    H, W = gL.shape[:2]
                    self.wrist_uv = np.clip(self.wrist_uv + drift_vec, [8.0, 8.0], [W - 8.0, H - 8.0])
                    ref_r = self.rigid4_disp_latest
                    sr_r = 36 if ref_r is not None else 60
                    d_new_raw, _, _, _ = self._measure_direct_wrist_disp(
                        bgrL, gL, gR, v_offset, search_r=sr_r, d_center=ref_r, ref_disp=ref_r
                    )
                    if d_new_raw is not None:
                        self.ncc_raw_ring.append((ts, float(d_new_raw)))
                        bias_now = self.ncc_bias_px if self.use_ncc_bias else 0.0
                        d_new = float(np.clip(d_new_raw + bias_now, self.min_disp, self.max_disp))
                        self.disp_sm = d_new
                        self.disp_buf.clear()
                        self.disp_buf.append(d_new)
                    raw_3d = self._uv_disp_to_3d(self.wrist_uv, self.disp_sm)
                    self.wrist_3d = self.wrist_flt.filter(raw_3d, 0.016)
                else:
                    self._pending_drift_uv = 0.65 * drift_vec
                self._seed_skin_features(bgrL, gL)
            return True
        self._big_err_cnt = 0

        if err_2d > 3.0:
            t_err = float(np.clip((err_2d - 3.0) / 22.0, 0.0, 1.0))
            base_a = 0.06 if is_stationary else 0.14
            a_xy = base_a + (0.36 - base_a) * (t_err * t_err)
            self._pending_drift_uv = a_xy * drift_vec
            if err_2d > 22.0:
                self._seed_skin_features(bgrL, gL)
        return True


class RigidStereoPalmTracker:
    """Track both hands in rectified frames. Supply periodic landmark detections."""

    def __init__(self, rig: StereoRig, use_ncc_bias: bool = True):
        self.rig = rig
        ri = rig.rect_intrinsics
        fx, fy, cx, cy = float(ri["fx"]), float(ri["fy"]), float(ri["cx"]), float(ri["cy"])
        B = float(rig.baseline_mm) * 1e-3

        self.slots: dict[str, _RigidWristSlot] = {
            "Left": _RigidWristSlot("Left", fx, fy, cx, cy, B, use_ncc_bias=use_ncc_bias),
            "Right": _RigidWristSlot("Right", fx, fy, cx, cy, B, use_ncc_bias=use_ncc_bias),
        }
        self._prev_gL: np.ndarray | None = None

    def step_frame(self, rect_l: np.ndarray, rect_r: np.ndarray, ts: float,
                   freeze_slots: set[str] | None = None, *, left_gray=None) -> dict[str, RigidPalmState]:
        gL = left_gray
        if gL is None:
            gL = cv2.cvtColor(rect_l, cv2.COLOR_BGR2GRAY) if rect_l.ndim == 3 else rect_l
        gR = cv2.cvtColor(rect_r, cv2.COLOR_BGR2GRAY) if rect_r.ndim == 3 else rect_r
        v_off = float(self.rig.v_offset)
        fz = freeze_slots or set()
        out = {}
        for sn, sl in self.slots.items():
            out[sn] = sl.step_60hz(self._prev_gL, rect_l, gL, gR, v_off, ts, freeze_flow=(sn in fz))
        self._prev_gL = gL
        self._right_bgr, self._right_gray = rect_r, gR
        self.gray_pair = (gL, gR)
        return out

    def migrate_slot(self, src_name: str, dst_name: str):
        """Move a live track when the side label is corrected."""
        if src_name == dst_name:
            return
        s = self.slots[src_name]
        d = self.slots[dst_name]
        if not s.active or s.wrist_uv is None or s.disp_sm is None or s.wrist_3d is None:
            s.reset()
            return
        d.reset()
        d.active = True
        d.wrist_uv = s.wrist_uv.copy()
        d.disp_sm = float(s.disp_sm)
        d.disp_buf.clear()
        d.disp_buf.extend(s.disp_buf)
        d.ncc_bias_px = float(s.ncc_bias_px)
        d.uv_ring.extend((t, u.copy()) for t, u in s.uv_ring)
        d.w3d_ring.extend((t, p.copy()) for t, p in s.w3d_ring)
        d.uv_hist.extend(u.copy() for u in s.uv_hist)
        d.wrist_3d = s.wrist_3d.copy()
        d.wrist_flt.reset()
        d.wrist_flt.filter(d.wrist_3d, 0.016)
        d.palm_axis_uv = s.palm_axis_uv.copy()
        d.palm_span_px = float(s.palm_span_px)
        d.palm_center_off_uv = s.palm_center_off_uv.copy()
        d.palm_dz_m = float(s.palm_dz_m)
        d.last_t = s.last_t
        d.feat_l = None if s.feat_l is None else s.feat_l.copy()
        d.last_inliers = s.last_inliers
        s.reset()

    def fuse_left_scout(self, slot_name: str, pts_l_rect: np.ndarray,
                        rect_l: np.ndarray, rect_r: np.ndarray, ts: float,
                        pts_r_rect: np.ndarray | None = None,
                        scout_ts: float | None = None) -> bool:
        gL = self._prev_gL if self._prev_gL is not None else cv2.cvtColor(rect_l, cv2.COLOR_BGR2GRAY)
        if rect_r is getattr(self, "_right_bgr", None):
            gR = self._right_gray
        else:
            gR = cv2.cvtColor(rect_r, cv2.COLOR_BGR2GRAY) if rect_r.ndim == 3 else rect_r
        return self.slots[slot_name].fuse_left_scout(
            pts_l_rect, rect_l, gL, gR, float(self.rig.v_offset), ts,
            pts_r_rect=pts_r_rect, scout_ts=scout_ts,
        )

    def deactivate(self, slot_name: str):
        self.slots[slot_name].reset()
