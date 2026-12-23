# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Stereo reconstruction with online bone-length estimates and a kinematic prior."""
from __future__ import annotations

import math
import time
from dataclasses import dataclass

import numpy as np

from .kinematic_hand import KinematicHandModel

# 20 根解剖运动学骨骼
KIN_BONES: tuple[tuple[int, int], ...] = (
    (0, 1), (1, 2), (2, 3), (3, 4),          # 拇指
    (0, 5), (5, 6), (6, 7), (7, 8),          # 食指
    (0, 9), (9, 10), (10, 11), (11, 12),     # 中指
    (0, 13), (13, 14), (14, 15), (15, 16),   # 无名指
    (0, 17), (17, 18), (18, 19), (19, 20),   # 小指
)

# 6 条掌部刚性桁架边（锁死掌面三维朝向与尺度，消除单点噪声扭曲）
PALM_TRUSS: tuple[tuple[int, int], ...] = (
    (5, 9), (9, 13), (13, 17),
    (5, 17), (1, 5), (1, 9),
)

ALL_BONES: tuple[tuple[int, int], ...] = KIN_BONES + PALM_TRUSS

# 标准成人手部参考骨长（米），仅作冷启动初值与合理区间锚定；
# 运行后约 1 秒内会自动从双目实测中在线学习当前用户的真实骨长。
PRIOR_BONE_M: dict[tuple[int, int], float] = {
    (0, 1): 0.036, (1, 2): 0.033, (2, 3): 0.030, (3, 4): 0.025,
    (0, 5): 0.095, (5, 6): 0.041, (6, 7): 0.026, (7, 8): 0.021,
    (0, 9): 0.100, (9, 10): 0.045, (10, 11): 0.028, (11, 12): 0.022,
    (0, 13): 0.095, (13, 14): 0.041, (14, 15): 0.026, (15, 16): 0.021,
    (0, 17): 0.086, (17, 18): 0.033, (18, 19): 0.021, (19, 20): 0.018,
    # 掌部桁架
    (5, 9): 0.024, (9, 13): 0.022, (13, 17): 0.023,
    (5, 17): 0.068, (1, 5): 0.072, (1, 9): 0.082,
}

# 预构建边表数组（加速向量化）
_EDGE_A = np.array([a for a, _ in ALL_BONES], dtype=np.int32)
_EDGE_B = np.array([b for _, b in ALL_BONES], dtype=np.int32)
_PRIOR_L = np.array([PRIOR_BONE_M[e] for e in ALL_BONES], dtype=np.float64)
_MIN_L = _PRIOR_L * 0.50
_MAX_L = _PRIOR_L * 1.55

MIN_Z_M = 0.15
MAX_Z_M = 1.40


def _procrustes(src: np.ndarray, dst: np.ndarray, weights: np.ndarray | None = None):
    """加权相似变换：求 (s, R, t) 使 s * R @ src + t ≈ dst。"""
    if weights is None:
        w = np.ones(len(src), dtype=np.float64)
    else:
        w = np.asarray(weights, dtype=np.float64)
    w_sum = float(w.sum())
    if w_sum < 1e-9:
        return 1.0, np.eye(3), np.zeros(3)
    wn = (w / w_sum).reshape(-1, 1)
    mu_s = (src * wn).sum(axis=0)
    mu_d = (dst * wn).sum(axis=0)
    S = src - mu_s
    D = dst - mu_d
    cov = (D * wn).T @ S
    U, sig, Vt = np.linalg.svd(cov)
    d = 1.0 if np.linalg.det(U @ Vt) > 0 else -1.0
    R = U @ np.diag([1.0, 1.0, d]) @ Vt
    var_s = float(((S ** 2) * wn).sum())
    if var_s < 1e-12:
        return 1.0, np.eye(3), mu_d - mu_s
    s = float((sig * np.array([1.0, 1.0, d])).sum() / var_s)
    t = mu_d - s * (R @ mu_s)
    return s, R, t


class _AxisOneEuro:
    """分关节（掌部 vs 手指）且 XY / Z 分离的 3D One-Euro 滤波器（带微抖死区与单点毛刺抑制）。

    为什么单独处理手指：
    - 指尖/远节在 2D 识别上的像素噪声约是掌根的 2 倍；
    - 之前未加速度死区，1.5mm 单帧噪点在 50fps 下等价 0.075m/s，会把 beta 顶起来放行抖动；
    - 扣除 ~1.8cm/s 的速度噪声底后，静止/慢动时手指稳如磐石，真正挥手/捏合时照样零滞后跟手。
    """

    def __init__(self, d_cutoff: float = 1.2):
        self.d_cutoff = float(d_cutoff)
        # 逐关节 (21, 3) 截止频率与速度响应系数
        self.min_cutoff = np.empty((21, 3), dtype=np.float64)
        self.beta = np.empty((21, 3), dtype=np.float64)
        self.deadzone = np.empty((21, 3), dtype=np.float64)

        palm_set = {0, 1, 5, 9, 13, 17}
        tip_set = {4, 8, 12, 16, 20}
        for i in range(21):
            if i in palm_set:
                self.min_cutoff[i] = [1.8, 1.8, 0.90]
                self.beta[i] = [9.0, 9.0, 5.5]
                self.deadzone[i] = [0.014, 0.014, 0.022]
            elif i in tip_set:
                self.min_cutoff[i] = [1.1, 1.1, 0.65]
                self.beta[i] = [7.5, 7.5, 4.5]
                self.deadzone[i] = [0.020, 0.020, 0.030]
            else:
                self.min_cutoff[i] = [1.35, 1.35, 0.75]
                self.beta[i] = [8.0, 8.0, 5.0]
                self.deadzone[i] = [0.018, 0.018, 0.026]

        self.x: np.ndarray | None = None
        self.dx: np.ndarray | None = None
        self.last_t: float | None = None

    def reset(self) -> None:
        self.x = None
        self.dx = None
        self.last_t = None

    def __call__(self, pts: np.ndarray, ts: float | None = None) -> np.ndarray:
        now = time.perf_counter() if ts is None else float(ts)
        if self.x is None or self.last_t is None or self.x.shape != pts.shape:
            self.x = pts.copy()
            self.dx = np.zeros_like(pts)
            self.last_t = now
            return self.x.copy()

        dt = max(min(now - self.last_t, 0.2), 1e-3)
        self.last_t = now

        # 整体大瞬移（手离开后重进画面）直接重置
        jump = float(np.median(np.linalg.norm(pts - self.x, axis=1)))
        if jump > 0.25:
            self.x = pts.copy()
            self.dx = np.zeros_like(pts)
            return self.x.copy()

        # 单指孤立毛刺抑制：手腕几乎没动，某根手指单帧爆跳 >3.2cm 时先压回 30%
        wrist_move = float(np.linalg.norm(pts[0] - self.x[0]))
        pts_clean = pts
        if wrist_move < 0.015:
            per_j = np.linalg.norm(pts - self.x, axis=1)
            spike = per_j > 0.032
            if spike.any():
                pts_clean = pts.copy()
                pts_clean[spike] = self.x[spike] + 0.30 * (pts[spike] - self.x[spike])

        raw_dx = (pts_clean - self.x) / dt
        a_d = 1.0 / (1.0 + 1.0 / (2.0 * math.pi * self.d_cutoff * dt))
        self.dx = a_d * raw_dx + (1.0 - a_d) * self.dx

        # 速度死区：扣除微抖噪声底，防止静止抖动顶高截止频率
        eff_speed = np.maximum(0.0, np.abs(self.dx) - self.deadzone)
        cutoff = self.min_cutoff + self.beta * eff_speed
        alpha = 1.0 / (1.0 + 1.0 / (2.0 * math.pi * cutoff * dt))
        self.x = alpha * pts_clean + (1.0 - alpha) * self.x
        return self.x.copy()


@dataclass
class StereoHandOutput:
    pts3d: np.ndarray          # (21, 3) 米，左目校正相机系（已滤波）
    pts3d_raw: np.ndarray      # (21, 3) 米，未滤波优化结果
    stereo_ok: np.ndarray      # (21,) bool，本帧有高可信双目观测的点
    reproj_l: np.ndarray       # (21,) 左目重投影误差（px）
    reproj_r: np.ndarray       # (21,) 右目重投影误差（px；无右目时全 0）
    epi_med: float             # 极线垂直误差中位数（px）
    source: str                # "stereo_opt" | "mono_hold"
    stereo_n: int              # 高可信双目点数
    bone_err_mm: float         # 优化后骨长平均偏差（mm）
    bone_calibrated: bool      # 是否已完成在线骨长学习


class StereoHandSolver:
    """单只手槽的真双目 21 点联合三维求解器（带在线骨长学习 + 3D 滤波）。"""

    def __init__(self, fx: float, fy: float, cx: float, cy: float, baseline_m: float,
                 hand_sign: float = 1.0):
        self.fx = float(fx)
        self.fy = float(fy)
        self.cx = float(cx)
        self.cy = float(cy)
        self.B = float(baseline_m)
        self.hand_sign = 1.0 if hand_sign >= 0.0 else -1.0

        # 在线学习到的 26 条骨骼/桁架长度（米）
        self.bones = _PRIOR_L.copy()
        self._bone_samples: list[list[float]] = [[] for _ in ALL_BONES]
        self._bone_counts = np.zeros(len(ALL_BONES), dtype=np.int32)
        self.bone_calibrated = False

        self.prev_raw: np.ndarray | None = None
        self.prev_w_st: np.ndarray | None = None
        self.prev_ts: float = 0.0
        self.filter = _AxisOneEuro()
        self.kin = KinematicHandModel(self.fx, self.fy, self.cx, self.cy, self.B, hand_sign=self.hand_sign)
        self.desk_origin_cv: np.ndarray | None = None
        self.desk_nup_cv: np.ndarray | None = None

    def set_desk_plane_cv(self, origin_cv: np.ndarray | None, n_up_cv: np.ndarray | None) -> None:
        if origin_cv is None or n_up_cv is None:
            self.desk_origin_cv = None
            self.desk_nup_cv = None
        else:
            self.desk_origin_cv = np.asarray(origin_cv, dtype=np.float64).reshape(3)
            n = np.asarray(n_up_cv, dtype=np.float64).reshape(3)
            self.desk_nup_cv = n / max(float(np.linalg.norm(n)), 1e-9)
        self.kin.set_desk_plane(self.desk_origin_cv, self.desk_nup_cv)

    def reset(self, clear_handedness: bool = False) -> None:
        self.prev_raw = None
        self.prev_w_st = None
        self.prev_ts = 0.0
        self.filter.reset()
        self.kin.reset(clear_handedness=clear_handedness)

    def _update_bone_lengths(self, raw_tri: np.ndarray, stereo_w: np.ndarray) -> None:
        """从高可信双目三角测量点中在线学习真实骨长。"""
        for idx in range(len(ALL_BONES)):
            a, b = int(_EDGE_A[idx]), int(_EDGE_B[idx])
            if stereo_w[a] < 0.55 or stereo_w[b] < 0.55:
                continue
            L = float(np.linalg.norm(raw_tri[b] - raw_tri[a]))
            if not (_MIN_L[idx] <= L <= _MAX_L[idx]):
                continue
            cnt = int(self._bone_counts[idx])
            if cnt < 45:
                buf = self._bone_samples[idx]
                buf.append(L)
                self._bone_counts[idx] = cnt + 1
                if len(buf) >= 8:
                    # 截尾中位数，免疫偶发误匹配
                    self.bones[idx] = float(np.median(buf))
            else:
                # 已收敛后极慢速自适应，防止噪声漂移
                if abs(L - self.bones[idx]) < 0.015:
                    self.bones[idx] = 0.985 * self.bones[idx] + 0.015 * L
        # 至少 15 根骨收集够 10 帧即认为完成手型自适应
        if not self.bone_calibrated and int((self._bone_counts >= 10).sum()) >= 15:
            self.bone_calibrated = True

    def _triangulate_and_score(self, pts_l: np.ndarray, pts_r: np.ndarray):
        """对 21 点做快速闭式三角测量并按极线误差/视差一致性打分。"""
        disp = pts_l[:, 0] - pts_r[:, 0]
        epi = np.abs(pts_l[:, 1] - pts_r[:, 1])

        valid_d = (disp >= self.fx * self.B / MAX_Z_M) & (disp <= self.fx * self.B / MIN_Z_M)
        safe_d = np.where(valid_d, disp, 100.0)
        z = (self.fx * self.B) / safe_d
        x = (pts_l[:, 0] - self.cx) * z / self.fx
        y = (0.5 * (pts_l[:, 1] + pts_r[:, 1]) - self.cy) * z / self.fy
        raw3d = np.stack([x, y, z], axis=1)

        palm_mask = np.zeros(21, dtype=bool)
        palm_mask[[0, 1, 5, 9, 13, 17]] = True

        # 拒绝远离标定桌面的点，给标定误差保留余量。
        above_desk = np.ones(21, dtype=bool)
        if self.desk_origin_cv is not None and self.desk_nup_cv is not None:
            heights = (raw3d - self.desk_origin_cv) @ self.desk_nup_cv
            above_desk = (heights >= -0.08) & (heights <= 0.55)

        good_palm = palm_mask & valid_d & above_desk & (epi <= 10.0) & (z >= MIN_Z_M) & (z <= MAX_Z_M)
        good_base = valid_d & above_desk & (epi <= 12.0) & (z >= MIN_Z_M) & (z <= MAX_Z_M)
        if int(good_base.sum()) < 3:
            good_base = valid_d & above_desk & (epi <= 22.0) & (z >= MIN_Z_M) & (z <= MAX_Z_M)
        if int(good_base.sum()) == 0:
            return raw3d, np.zeros(21, dtype=np.float64), float(np.median(epi)), None

        anchor_mask = good_palm if int(good_palm.sum()) >= 3 else good_base
        z_med = float(np.median(z[anchor_mask]))
        d_med = float(np.median(disp[anchor_mask]))

        z_ok = np.abs(z - z_med) <= 0.20
        d_ok = np.abs(disp - d_med) <= 34.0
        epi_ok = epi <= 16.0
        ok = valid_d & above_desk & z_ok & d_ok & epi_ok

        # 按极线垂直误差赋予平滑双目置信权重（0..1）
        w_st = np.where(ok, 1.0 / (1.0 + (epi / 4.5) ** 2), 0.0)

        # 用解剖骨长粗检二次降权明显炸飞的孤立关节点
        if int(ok.sum()) >= 5:
            bad_cnt = np.zeros(21, dtype=np.int32)
            deg_ok = np.zeros(21, dtype=np.int32)
            for idx in range(len(KIN_BONES)):
                a, b = int(_EDGE_A[idx]), int(_EDGE_B[idx])
                if not (ok[a] and ok[b]):
                    continue
                deg_ok[a] += 1
                deg_ok[b] += 1
                L = float(np.linalg.norm(raw3d[b] - raw3d[a]))
                if L > _MAX_L[idx] * 1.25 or L < _MIN_L[idx] * 0.6:
                    bad_cnt[a] += 1
                    bad_cnt[b] += 1
            for i in range(21):
                if deg_ok[i] > 0 and bad_cnt[i] >= min(deg_ok[i], 2):
                    w_st[i] *= 0.15

        epi_med = float(np.median(epi[good_base])) if good_base.any() else float(np.median(epi))
        return raw3d, w_st, epi_med, z_med

    def _build_world_prior(self, world: np.ndarray | None,
                           ref3d: np.ndarray, ref_w: np.ndarray) -> np.ndarray | None:
        """把 MediaPipe 局部 world 骨架刚体+尺度对齐到双目 3D 点，提供遮挡点形状先验。"""
        if world is None:
            return None
        w = np.asarray(world, dtype=np.float64)
        if w.shape != (21, 3) or not np.isfinite(w).all() or float(np.abs(w).sum()) < 1e-6:
            return None
        valid = ref_w > 0.25
        if int(valid.sum()) < 5:
            return None
        s, R, t = _procrustes(w[valid], ref3d[valid], ref_w[valid])
        if not (0.5 < s < 2.0):
            return None
        aligned = (s * (R @ w.T)).T + t
        # 校验拟合残差，残差离谱说明 world 本身姿态错乱，弃用
        res = float(np.median(np.linalg.norm(aligned[valid] - ref3d[valid], axis=1)))
        if res > 0.045:
            return None
        return aligned

    def _init_points(self, pts_l: np.ndarray,
                     raw3d: np.ndarray | None, w_st: np.ndarray,
                     z_med: float | None, world: np.ndarray | None) -> tuple[np.ndarray, np.ndarray | None]:
        """构造 63 维优化初值 X0 和对齐后的 world 先验。"""
        # 确定默认深度
        if z_med is not None:
            z0 = float(z_med)
        elif self.prev_raw is not None:
            z0 = float(np.median(self.prev_raw[:, 2]))
        else:
            z0 = 0.55

        # 先按左目射线投到 z0
        X0 = np.empty((21, 3), dtype=np.float64)
        X0[:, 0] = (pts_l[:, 0] - self.cx) * z0 / self.fx
        X0[:, 1] = (pts_l[:, 1] - self.cy) * z0 / self.fy
        X0[:, 2] = z0

        # 高可信双目点直接填入真实三角测量 3D
        world_prior = None
        if raw3d is not None and int((w_st > 0.35).sum()) >= 4:
            hi = w_st > 0.35
            X0[hi] = raw3d[hi]
            world_prior = self._build_world_prior(world, raw3d, w_st)
            if world_prior is not None:
                lo = ~hi
                X0[lo] = world_prior[lo]
            elif self.prev_raw is not None:
                # 没 world 时用上一帧相对偏移补弱点
                shift = np.median(X0[hi] - self.prev_raw[hi], axis=0)
                X0[~hi] = self.prev_raw[~hi] + shift
        elif self.prev_raw is not None:
            # 单目保持帧：沿左目射线保留上一帧深度
            z_prev = np.clip(self.prev_raw[:, 2], MIN_Z_M, MAX_Z_M)
            X0[:, 0] = (pts_l[:, 0] - self.cx) * z_prev / self.fx
            X0[:, 1] = (pts_l[:, 1] - self.cy) * z_prev / self.fy
            X0[:, 2] = z_prev
            world_prior = self._build_world_prior(world, X0, np.ones(21))
        elif world is not None:
            world_prior = self._build_world_prior(world, X0, np.ones(21))
            if world_prior is not None:
                X0 = world_prior.copy()

        # 保证深度严格为正
        X0[:, 2] = np.clip(X0[:, 2], MIN_Z_M, MAX_Z_M)
        return X0, world_prior

    def _optimize(self, X_init: np.ndarray,
                  pts_l: np.ndarray, pts_r: np.ndarray | None,
                  w_st: np.ndarray,
                  world_prior: np.ndarray | None,
                  prev_raw: np.ndarray | None,
                  n_iters: int = 6) -> np.ndarray:
        """63 维解析雅可比 Gauss-Newton / LM 联合优化（向量化 NumPy，< 1ms/手）。"""
        X = X_init.copy()
        fx, fy, cx, cy, B = self.fx, self.fy, self.cx, self.cy, self.B
        bones = self.bones
        has_r = pts_r is not None and float(w_st.sum()) > 0.5

        W_L = 2.0
        n_kin = len(KIN_BONES)
        wb_vec = np.empty(len(ALL_BONES), dtype=np.float64)
        wb_vec[:n_kin] = 1.8e6
        wb_vec[n_kin:] = 3.2e6

        huber_delta = 5.0
        idx0 = np.arange(0, 63, 3)
        idx1 = idx0 + 1
        idx2 = idx0 + 2
        diag63 = np.arange(63)
        ia0 = _EDGE_A * 3
        ib0 = _EDGE_B * 3

        # 预计算不随迭代变化的先验权重
        if world_prior is not None:
            if has_r:
                occ = np.maximum(0.0, 1.0 - w_st)
                wp_vec = 400.0 + (occ * occ) * 2.5e4
            else:
                wp_vec = np.full(21, 2.5e4, dtype=np.float64)
        else:
            wp_vec = None

        if prev_raw is not None:
            if has_r:
                occ = np.maximum(0.0, 1.0 - w_st)
                wt_vec = np.where(occ > 0.45, (occ * occ) * 2.5e4, 0.0)
            else:
                # 右目偶发漏检 1~2 帧时强力锁住深度 Z，防止深度瞬间跳变
                wt_vec = np.full(21, 1.8e5, dtype=np.float64)
        else:
            wt_vec = None

        for _ in range(n_iters):
            H = np.zeros((63, 63), dtype=np.float64)
            g = np.zeros(63, dtype=np.float64)

            xi = X[:, 0]
            yi = X[:, 1]
            zi = np.maximum(X[:, 2], 0.08)
            inv_z = 1.0 / zi
            inv_z2 = inv_z * inv_z

            # 1) 左目重投影（向量化）
            rl_x = fx * xi * inv_z + cx - pts_l[:, 0]
            rl_y = fy * yi * inv_z + cy - pts_l[:, 1]
            rl_norm = np.hypot(rl_x, rl_y)
            wl = W_L * np.where(rl_norm <= 8.0, 1.0, 8.0 / np.maximum(rl_norm, 1e-9))

            j00 = fx * inv_z
            j02 = -fx * xi * inv_z2
            j11 = fy * inv_z
            j12 = -fy * yi * inv_z2

            H[idx0, idx0] += wl * j00 * j00
            h02 = wl * j00 * j02
            H[idx0, idx2] += h02
            H[idx2, idx0] += h02
            H[idx1, idx1] += wl * j11 * j11
            h12 = wl * j11 * j12
            H[idx1, idx2] += h12
            H[idx2, idx1] += h12
            H[idx2, idx2] += wl * (j02 * j02 + j12 * j12)

            g[idx0] += wl * j00 * rl_x
            g[idx1] += wl * j11 * rl_y
            g[idx2] += wl * (j02 * rl_x + j12 * rl_y)

            # 2) 右目重投影（真双目核心：水平视差 u_R 决定全部深度，给满权重；
            #    垂直 v_R 已用于极线质量门控，只给 0.2 权重，避免微小镜头垂偏把 AR 3D 手拉离左目实景）
            if has_r:
                xr = xi - B
                rr_x = fx * xr * inv_z + cx - pts_r[:, 0]
                rr_y = fy * yi * inv_z + cy - pts_r[:, 1]
                rr_norm = np.hypot(rr_x, rr_y)
                wr_x = np.where(
                    w_st > 0.02,
                    w_st * np.where(rr_norm <= huber_delta, 1.0, huber_delta / np.maximum(rr_norm, 1e-9)),
                    0.0,
                )
                wr_y = 0.2 * wr_x
                jr02 = -fx * xr * inv_z2
                H[idx0, idx0] += wr_x * j00 * j00
                hr02 = wr_x * j00 * jr02
                H[idx0, idx2] += hr02
                H[idx2, idx0] += hr02
                H[idx1, idx1] += wr_y * j11 * j11
                hr12 = wr_y * j11 * j12
                H[idx1, idx2] += hr12
                H[idx2, idx1] += hr12
                H[idx2, idx2] += wr_x * (jr02 * jr02) + wr_y * (j12 * j12)

                g[idx0] += wr_x * j00 * rr_x
                g[idx1] += wr_y * j11 * rr_y
                g[idx2] += wr_x * (jr02 * rr_x) + wr_y * (j12 * rr_y)

            # 3) 形状先验（仅兜底遮挡点）
            if wp_vec is not None:
                dxp = X - world_prior
                H[idx0, idx0] += wp_vec
                H[idx1, idx1] += wp_vec
                H[idx2, idx2] += wp_vec
                g[idx0] += wp_vec * dxp[:, 0]
                g[idx1] += wp_vec * dxp[:, 1]
                g[idx2] += wp_vec * dxp[:, 2]

            # 4) 弱时间深度锚定（仅遮挡/单目保持帧）
            if wt_vec is not None:
                H[idx2, idx2] += wt_vec
                g[idx2] += wt_vec * (X[:, 2] - prev_raw[:, 2])

            # 5) 26 条刚性骨骼与掌部桁架长度约束
            v = X[_EDGE_B] - X[_EDGE_A]                      # (26, 3)
            dist = np.linalg.norm(v, axis=1)                 # (26,)
            valid_e = dist > 1e-6
            u = np.zeros_like(v)
            u[valid_e] = v[valid_e] / dist[valid_e, None]
            r_b = dist - bones
            uu_all = (wb_vec[:, None, None] * u[:, :, None] * u[:, None, :])  # (26, 3, 3)
            gu_all = (wb_vec * r_b)[:, None] * u                              # (26, 3)
            for e_idx in np.flatnonzero(valid_e):
                ia, ib = int(ia0[e_idx]), int(ib0[e_idx])
                uu = uu_all[e_idx]
                gu = gu_all[e_idx]
                H[ia:ia + 3, ia:ia + 3] += uu
                H[ib:ib + 3, ib:ib + 3] += uu
                H[ia:ia + 3, ib:ib + 3] -= uu
                H[ib:ib + 3, ia:ia + 3] -= uu
                g[ia:ia + 3] -= gu
                g[ib:ib + 3] += gu

            H[diag63, diag63] += 50.0
            try:
                step = np.linalg.solve(H, -g)
            except np.linalg.LinAlgError:
                break
            if not np.isfinite(step).all():
                break

            step3 = step.reshape(21, 3)
            max_s = float(np.max(np.linalg.norm(step3, axis=1)))
            if max_s > 0.05:
                step3 *= 0.05 / max_s
            X += step3
            X[:, 2] = np.clip(X[:, 2], MIN_Z_M, MAX_Z_M)
            if max_s < 1e-4:
                break

        return X

    def _project_errors(self, X: np.ndarray, pts_l: np.ndarray,
                        pts_r: np.ndarray | None) -> tuple[np.ndarray, np.ndarray]:
        z = np.maximum(X[:, 2], 1e-4)
        ul = self.fx * X[:, 0] / z + self.cx
        vl = self.fy * X[:, 1] / z + self.cy
        err_l = np.hypot(ul - pts_l[:, 0], vl - pts_l[:, 1])
        if pts_r is None:
            return err_l, np.zeros(21, dtype=np.float64)
        ur = self.fx * (X[:, 0] - self.B) / z + self.cx
        vr = self.fy * X[:, 1] / z + self.cy
        err_r = np.hypot(ur - pts_r[:, 0], vr - pts_r[:, 1])
        return err_l, err_r

    def solve(self, pts_l: np.ndarray, pts_r: np.ndarray | None,
              world: np.ndarray | None = None,
              ts: float | None = None,
              label: str = "Right",
              score: float = 0.9) -> StereoHandOutput | None:
        pts_l = np.asarray(pts_l, dtype=np.float64)
        if pts_l.shape != (21, 2) or not np.isfinite(pts_l).all():
            return None

        now = time.perf_counter() if ts is None else float(ts)
        # 超过 1.5 秒没更新才清手性锁；超过 0.5 秒清轨迹历史
        if self.prev_raw is not None:
            gap = now - self.prev_ts
            if gap > 1.5:
                self.reset(clear_handedness=True)
            elif gap > 0.5:
                self.reset(clear_handedness=False)

        self.kin.update_handedness(label, score)

        raw3d = None
        w_st = np.zeros(21, dtype=np.float64)
        epi_med = 0.0
        z_med = None
        use_r = pts_r is not None

        if use_r:
            pts_r = np.asarray(pts_r, dtype=np.float64)
            if pts_r.shape != (21, 2) or not np.isfinite(pts_r).all():
                pts_r = None
                use_r = False

        if use_r:
            raw3d, w_st, epi_med, z_med = self._triangulate_and_score(pts_l, pts_r)
            if int((w_st > 0.35).sum()) >= 4:
                self._update_bone_lengths(raw3d, w_st)
                self.kin.update_palm_template(raw3d, w_st)
                self.kin.sync_finger_lengths(self.bones)
                # 极线置信权重时间平滑：防止临界极线点在“信任/丢弃”间逐帧反复横跳导致手指抽搐
                if self.prev_w_st is not None:
                    w_st = np.where(w_st > 0.02, 0.65 * w_st + 0.35 * self.prev_w_st, 0.0)
                self.prev_w_st = w_st.copy()
            else:
                # 右目配对极差（几乎没有有效极线点），本帧退回单目保持
                use_r = False
                w_st[:] = 0.0

        X0, world_prior = self._init_points(pts_l, raw3d if use_r else None, w_st, z_med, world)
        # 阶段 1：3 轮快速双视角 3D 点云对齐（提供高精度双目初值）
        X_opt = self._optimize(
            X0, pts_l, pts_r if use_r else None, w_st,
            world_prior, self.prev_raw, n_iters=3,
        )
        if not np.isfinite(X_opt).all():
            return None

        # 阶段 2：27 自由度人体解剖运动学双视角 IK + 关节角空间 One-Euro 滤波
        X_kin = self.kin.solve(X_opt, pts_l, pts_r if use_r else None, w_st, now)
        if not np.isfinite(X_kin).all():
            X_kin = self.filter(X_opt, ts=now)

        self.prev_raw = X_kin.copy()
        self.prev_ts = now

        err_l, err_r = self._project_errors(X_kin, pts_l, pts_r if use_r else None)
        cur_lens = np.linalg.norm(X_kin[_EDGE_B[:len(KIN_BONES)]] - X_kin[_EDGE_A[:len(KIN_BONES)]], axis=1)
        bone_err_mm = float(np.mean(np.abs(cur_lens - self.bones[:len(KIN_BONES)])) * 1000.0)

        stereo_ok = w_st > 0.35
        stereo_n = int(stereo_ok.sum())
        return StereoHandOutput(
            pts3d=X_kin,
            pts3d_raw=X_opt,
            stereo_ok=stereo_ok,
            reproj_l=err_l,
            reproj_r=err_r,
            epi_med=epi_med,
            source="stereo_opt" if stereo_n >= 4 else "mono_hold",
            stereo_n=stereo_n,
            bone_err_mm=bone_err_mm,
            bone_calibrated=self.bone_calibrated,
        )
