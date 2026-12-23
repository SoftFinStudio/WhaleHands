# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Articulated hand model with a rigid palm and constrained finger chains."""
from __future__ import annotations

import math
import time

import numpy as np

# 掌部 6 点索引
PALM_INDICES = (0, 1, 5, 9, 13, 17)

# 四指运动学链：(mcp_idx, pip_idx, dip_idx, tip_idx, 对应 palm_tpl 下标)
FINGER_CHAINS = (
    (5, 6, 7, 8, 2),      # 食指
    (9, 10, 11, 12, 3),   # 中指
    (13, 14, 15, 16, 4),  # 无名指
    (17, 18, 19, 20, 5),  # 小指
)

# 右手局部坐标系标准掌模板（米）：
#   0 = 腕部原点，+Y = 腕→中指根，+X = 小指→食指（拇指侧），+Z = 掌心朝向（弯曲侧）
DEFAULT_PALM_RIGHT = np.array([
    [ 0.000, 0.000, 0.000],  # 0 腕
    [ 0.025, 0.024, 0.006],  # 1 拇指 CMC
    [ 0.032, 0.088, 0.004],  # 5 食指 MCP
    [ 0.000, 0.098, 0.005],  # 9 中指 MCP
    [-0.023, 0.091, 0.004],  # 13 无名指 MCP
    [-0.044, 0.078, 0.002],  # 17 小指 MCP
], dtype=np.float64)

# 15 根指骨默认长度（米）：[拇指(1-2,2-3,3-4), 食指, 中指, 无名指, 小指]
DEFAULT_FINGER_LENS = np.array([
    0.034, 0.030, 0.024,   # 拇指
    0.041, 0.026, 0.021,   # 食指
    0.045, 0.028, 0.022,   # 中指
    0.041, 0.026, 0.021,   # 无名指
    0.033, 0.021, 0.018,   # 小指
], dtype=np.float64)

# 21 个关节角生理硬限位（弧度），对应 θ[6:27]
# θ[6:11]  = 拇指 [cmc_abd, cmc_opp, cmc_roll, mcp_f, ip_f]
# θ[11:15] = 食指 [abd, mcp_f, pip_f, dip_f]
# θ[15:19] = 中指 [abd, mcp_f, pip_f, dip_f]
# θ[19:23] = 无名指 [abd, mcp_f, pip_f, dip_f]
# θ[23:27] = 小指 [abd, mcp_f, pip_f, dip_f]
_D = math.pi / 180.0
ANGLE_MIN = np.array([
    # 拇指：外展、对掌、旋前、MCP、IP
    -52 * _D, -38 * _D, -50 * _D, -25 * _D, -32 * _D,
    # 食指
    -30 * _D, -22 * _D,  -5 * _D,  -5 * _D,
    # 中指
    -20 * _D, -22 * _D,  -5 * _D,  -5 * _D,
    # 无名指
    -20 * _D, -22 * _D,  -5 * _D,  -5 * _D,
    # 小指
    -32 * _D, -22 * _D,  -5 * _D,  -5 * _D,
], dtype=np.float64)

ANGLE_MAX = np.array([
    # 拇指
     52 * _D,  78 * _D,  50 * _D,  78 * _D,  92 * _D,
    # 食指
     30 * _D,  98 * _D, 115 * _D,  88 * _D,
    # 中指
     20 * _D,  98 * _D, 115 * _D,  88 * _D,
    # 无名指
     20 * _D,  98 * _D, 115 * _D,  88 * _D,
    # 小指
     32 * _D,  98 * _D, 115 * _D,  88 * _D,
], dtype=np.float64)


def _rodrigues(rv: np.ndarray) -> np.ndarray:
    """旋转向量 (3,) → 旋转矩阵 (3, 3)。"""
    th = float(math.sqrt(rv[0] * rv[0] + rv[1] * rv[1] + rv[2] * rv[2]))
    if th < 1e-10:
        return np.eye(3, dtype=np.float64)
    kx, ky, kz = rv[0] / th, rv[1] / th, rv[2] / th
    c, s = math.cos(th), math.sin(th)
    t = 1.0 - c
    return np.array([
        [t * kx * kx + c,      t * kx * ky - s * kz, t * kx * kz + s * ky],
        [t * kx * ky + s * kz, t * ky * ky + c,      t * ky * kz - s * kx],
        [t * kx * kz - s * ky, t * ky * kz + s * kx, t * kz * kz + c],
    ], dtype=np.float64)


def _log_so3(R: np.ndarray) -> np.ndarray:
    """旋转矩阵 (3, 3) → 旋转向量 (3,)。"""
    tr = float(R[0, 0] + R[1, 1] + R[2, 2])
    c = max(-1.0, min(1.0, 0.5 * (tr - 1.0)))
    th = math.acos(c)
    if th < 1e-8:
        return np.zeros(3, dtype=np.float64)
    if abs(th - math.pi) < 1e-4:
        A = 0.5 * (R + np.eye(3))
        d = np.maximum(np.diag(A), 0.0)
        i = int(np.argmax(d))
        k = A[:, i] / max(math.sqrt(float(d[i])), 1e-9)
        n = float(np.linalg.norm(k))
        return (k / n) * th if n > 1e-9 else np.zeros(3, dtype=np.float64)
    s = 2.0 * math.sin(th)
    return np.array([
        (R[2, 1] - R[1, 2]) / s * th,
        (R[0, 2] - R[2, 0]) / s * th,
        (R[1, 0] - R[0, 1]) / s * th,
    ], dtype=np.float64)


def _rx(a: float) -> np.ndarray:
    c, s = math.cos(a), math.sin(a)
    return np.array([[1.0, 0.0, 0.0], [0.0, c, -s], [0.0, s, c]], dtype=np.float64)


def _ry(a: float) -> np.ndarray:
    c, s = math.cos(a), math.sin(a)
    return np.array([[c, 0.0, s], [0.0, 1.0, 0.0], [-s, 0.0, c]], dtype=np.float64)


def _rz(a: float) -> np.ndarray:
    c, s = math.cos(a), math.sin(a)
    return np.array([[c, -s, 0.0], [s, c, 0.0], [0.0, 0.0, 1.0]], dtype=np.float64)


def _wrap_pi(a: float) -> float:
    return (a + math.pi) % (2.0 * math.pi) - math.pi


def _kabsch_rigid(src: np.ndarray, dst: np.ndarray, weights: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """加权刚体配准（纯旋转 + 平移，不缩放）：使 R @ src + t ≈ dst。"""
    w = np.maximum(np.asarray(weights, dtype=np.float64), 1e-4)
    wn = (w / float(w.sum())).reshape(-1, 1)
    mu_s = (src * wn).sum(axis=0)
    mu_d = (dst * wn).sum(axis=0)
    S = src - mu_s
    D = dst - mu_d
    U, _, Vt = np.linalg.svd((D * wn).T @ S)
    d = 1.0 if np.linalg.det(U @ Vt) > 0 else -1.0
    R = U @ np.diag([1.0, 1.0, d]) @ Vt
    t = mu_d - R @ mu_s
    return R, t


class _PoseOneEuro:
    """27 自由度专用 One-Euro 滤波器（平移 XY/Z 分离 + SO(3) 旋转平滑 + 21 关节角平滑）。"""

    def __init__(self, d_cutoff: float = 1.4):
        self.d_cutoff = float(d_cutoff)
        # 腕部平移 (3,): XY 跟手, Z 稳压
        self.t_min_c = np.array([2.2, 2.2, 1.0], dtype=np.float64)
        self.t_beta = np.array([10.0, 10.0, 5.5], dtype=np.float64)
        self.t_dz = np.array([0.012, 0.012, 0.020], dtype=np.float64)

        # 手掌旋转角速度 (rad/s)
        self.r_min_c = 2.0
        self.r_beta = 2.2
        self.r_dz = 0.08

        # 21 个手指关节角 (rad/s)：比坐标滤波顺滑得多，且保证骨长恒定 0 变形
        self.a_min_c = np.full(21, 1.8, dtype=np.float64)
        self.a_beta = np.full(21, 2.4, dtype=np.float64)
        self.a_dz = np.full(21, 0.10, dtype=np.float64)
        # 远节 DIP 噪声偏大，截止频率略低
        for idx in (4, 8, 12, 16, 20):
            self.a_min_c[idx] = 1.35
            self.a_dz[idx] = 0.14

        self.t_f: np.ndarray | None = None
        self.dt_f: np.ndarray | None = None
        self.R_f: np.ndarray | None = None
        self.dr_f: np.ndarray | None = None
        self.a_f: np.ndarray | None = None
        self.da_f: np.ndarray | None = None
        self.last_t: float | None = None
        self._pos_reject: int = 0
        self._rot_reject: int = 0

    def reset(self) -> None:
        self.t_f = None
        self.R_f = None
        self.a_f = None
        self.last_t = None
        self._pos_reject = 0
        self._rot_reject = 0

    def __call__(self, theta: np.ndarray, ts: float) -> np.ndarray:
        t_in = theta[:3]
        R_in = _rodrigues(theta[3:6])
        a_in = theta[6:27]

        if self.t_f is None or self.last_t is None:
            self.t_f = t_in.copy()
            self.dt_f = np.zeros(3, dtype=np.float64)
            self.R_f = R_in.copy()
            self.dr_f = np.zeros(3, dtype=np.float64)
            self.a_f = a_in.copy()
            self.da_f = np.zeros(21, dtype=np.float64)
            self.last_t = ts
            self._pos_reject = 0
            self._rot_reject = 0
            return theta.copy()

        dt = max(min(ts - self.last_t, 0.2), 1e-3)
        self.last_t = ts

        # 绝不能立刻把滤波器重置到坏位置（那会把飞到地下的坏帧当真值），
        # 必须连续 5 帧都在新位置才确认是手离开重进，否则拒绝该毛刺。
        pos_jump = float(np.linalg.norm(t_in - self.t_f))
        if pos_jump > 0.12:
            self._pos_reject += 1
            if self._pos_reject < 5:
                out = np.empty(27, dtype=np.float64)
                out[:3] = self.t_f
                out[3:6] = _log_so3(self.R_f)
                out[6:27] = self.a_f
                return out
            # 连续 5 帧都在新位置 → 确认是手重新进入，干净重置
            self.t_f = t_in.copy()
            self.dt_f = np.zeros(3, dtype=np.float64)
            self.R_f = R_in.copy()
            self.dr_f = np.zeros(3, dtype=np.float64)
            self.a_f = a_in.copy()
            self.da_f = np.zeros(21, dtype=np.float64)
            self._pos_reject = 0
            self._rot_reject = 0
            return theta.copy()
        self._pos_reject = 0

        a_d = 1.0 / (1.0 + 1.0 / (2.0 * math.pi * self.d_cutoff * dt))

        # 1) 腕部平移
        raw_dt = (t_in - self.t_f) / dt
        self.dt_f = a_d * raw_dt + (1.0 - a_d) * self.dt_f
        sp_t = np.maximum(0.0, np.abs(self.dt_f) - self.t_dz)
        c_t = self.t_min_c + self.t_beta * sp_t
        al_t = 1.0 / (1.0 + 1.0 / (2.0 * math.pi * c_t * dt))
        self.t_f = al_t * t_in + (1.0 - al_t) * self.t_f

        d_rv = _log_so3(R_in @ self.R_f.T)
        d_ang = float(np.linalg.norm(d_rv))
        if d_ang > 0.73:  # > 42° 单帧翻转
            self._rot_reject += 1
            if self._rot_reject < 4:
                d_rv = d_rv * (0.12 / max(d_ang, 1e-6))
        else:
            self._rot_reject = 0
        raw_dr = d_rv / dt
        self.dr_f = a_d * raw_dr + (1.0 - a_d) * self.dr_f
        sp_r = max(0.0, float(np.linalg.norm(self.dr_f)) - self.r_dz)
        c_r = self.r_min_c + self.r_beta * sp_r
        al_r = 1.0 / (1.0 + 1.0 / (2.0 * math.pi * c_r * dt))
        self.R_f = _rodrigues(al_r * d_rv) @ self.R_f

        # 3) 21 个手指关节角（单帧最大 ±0.42 rad ≈ 24° 限幅：50fps 下等价 1200°/s 足够快动，又能挡住单帧抽搐）
        da_step = np.clip(a_in - self.a_f, -0.42, 0.42)
        a_clamped = self.a_f + da_step
        raw_da = da_step / dt
        self.da_f = a_d * raw_da + (1.0 - a_d) * self.da_f
        sp_a = np.maximum(0.0, np.abs(self.da_f) - self.a_dz)
        c_a = self.a_min_c + self.a_beta * sp_a
        al_a = 1.0 / (1.0 + 1.0 / (2.0 * math.pi * c_a * dt))
        self.a_f = np.clip(al_a * a_clamped + (1.0 - al_a) * self.a_f, ANGLE_MIN, ANGLE_MAX)

        out = np.empty(27, dtype=np.float64)
        out[:3] = self.t_f
        out[3:6] = _log_so3(self.R_f)
        out[6:27] = self.a_f
        return out


class KinematicHandModel:
    """单只手槽的 27 自由度解剖运动学手模型 + 双视角立体 IK。"""

    def __init__(self, fx: float, fy: float, cx: float, cy: float, baseline_m: float,
                 hand_sign: float = 1.0):
        self.fx = float(fx)
        self.fy = float(fy)
        self.cx = float(cx)
        self.cy = float(cy)
        self.B = float(baseline_m)

        self.hand_sign: float = 1.0 if hand_sign >= 0.0 else -1.0
        self._hand_locked: bool = True

        # 物理桌面硬底约束（OpenCV 相机系下的桌面原点与朝上法向，防止手穿进地下）
        self.desk_origin_cv: np.ndarray | None = None
        self.desk_nup_cv: np.ndarray | None = None

        # 在线学习到的局部刚性掌部模板 (6, 3) 与 15 根指骨长度 (15,)
        self.palm_tpl = DEFAULT_PALM_RIGHT.copy()
        self.palm_tpl[:, 0] *= self.hand_sign
        self._palm_samples: list[np.ndarray] = []
        self.finger_lens = DEFAULT_FINGER_LENS.copy()

        self.prev_theta: np.ndarray | None = None
        self.filter = _PoseOneEuro()

    def set_desk_plane(self, origin_cv: np.ndarray | None, n_up_cv: np.ndarray | None) -> None:
        if origin_cv is None or n_up_cv is None:
            self.desk_origin_cv = None
            self.desk_nup_cv = None
        else:
            self.desk_origin_cv = np.asarray(origin_cv, dtype=np.float64).reshape(3)
            n = np.asarray(n_up_cv, dtype=np.float64).reshape(3)
            self.desk_nup_cv = n / max(float(np.linalg.norm(n)), 1e-9)

    def reset(self, clear_handedness: bool = False) -> None:
        self.prev_theta = None
        self.filter.reset()

    def update_handedness(self, label: str, score: float) -> None:
        """兼容接口：手性由专用 Left/Right 槽位永久固定，不再动态翻转。"""
        return

    def sync_finger_lengths(self, bones_26: np.ndarray) -> None:
        """同步 StereoHandSolver 学到的 15 根真实指骨长度（与 KIN_BONES 顺序一致）。"""
        # KIN_BONES 下标：拇指 (1,2,3)，食指 (5,6,7)，中指 (9,10,11)，无名指 (13,14,15)，小指 (17,18,19)
        idx = [1, 2, 3, 5, 6, 7, 9, 10, 11, 13, 14, 15, 17, 18, 19]
        self.finger_lens = np.asarray(bones_26[idx], dtype=np.float64).copy()

    def update_palm_template(self, raw3d: np.ndarray, w_st: np.ndarray) -> None:
        """从高质量双目帧在线学习当前用户的刚性 6 点手掌模板。"""
        p_w = w_st[list(PALM_INDICES)]
        if int((p_w > 0.55).sum()) < 6:
            return
        P = raw3d[list(PALM_INDICES)]
        # 构造当前帧的规范局部掌系（0 为原点，0→9 为 +Y，(5-17)*hand_sign 决定 +X 侧，+Z = 掌心侧）
        y_ax = P[3] - P[0]                       # 0 → 9
        ny = float(np.linalg.norm(y_ax))
        if not (0.060 <= ny <= 0.140):
            return
        y_ax = y_ax / ny
        x_raw = (P[2] - P[5]) * self.hand_sign   # 17 → 5（右手指向拇指侧，左手指向小指侧）
        x_ax = x_raw - float(x_raw @ y_ax) * y_ax
        nx = float(np.linalg.norm(x_ax))
        if not (0.045 <= nx <= 0.115):
            return
        x_ax = x_ax / nx
        z_ax = np.cross(x_ax, y_ax)              # 右手正交，严格指向掌心侧！
        R_loc = np.stack([x_ax, y_ax, z_ax], axis=1)  # 列为基向量
        loc = (R_loc.T @ (P - P[0]).T).T         # (6, 3)

        # 合理性校验：掌弓厚度不超过 2.5cm，防止异常噪点污染模板
        if float(np.max(np.abs(loc[:, 2]))) > 0.025:
            return
        if len(self._palm_samples) < 40:
            self._palm_samples.append(loc)
            if len(self._palm_samples) >= 8:
                self.palm_tpl = np.median(np.stack(self._palm_samples, axis=0), axis=0)
        else:
            self.palm_tpl = 0.99 * self.palm_tpl + 0.01 * loc

    # ---------------- 正运动学 FK(θ) ----------------
    def fk_local(self, angles: np.ndarray) -> np.ndarray:
        """21 维关节角 → 局部掌系下的 21×3 关节坐标（米）。"""
        X = np.empty((21, 3), dtype=np.float64)
        for k, p_idx in enumerate(PALM_INDICES):
            X[p_idx] = self.palm_tpl[k]

        hs = self.hand_sign
        L = self.finger_lens

        # 1) 拇指 (1 → 2 → 3 → 4)
        c_abd, c_opp, c_roll, t_mcp, t_ip = angles[0], angles[1], angles[2], angles[3], angles[4]
        R_cmc = _rz(hs * (-0.55 + c_abd)) @ _rx(0.25 + c_opp) @ _ry(hs * (-0.85 + c_roll))
        p1 = self.palm_tpl[1]
        d1 = R_cmc[:, 1]
        p2 = p1 + L[0] * d1
        c2, s2 = math.cos(t_mcp), math.sin(t_mcp)
        d2 = R_cmc[:, 1] * c2 + R_cmc[:, 2] * s2
        p3 = p2 + L[1] * d2
        a3 = t_mcp + t_ip
        c3, s3 = math.cos(a3), math.sin(a3)
        d3 = R_cmc[:, 1] * c3 + R_cmc[:, 2] * s3
        p4 = p3 + L[2] * d3
        X[2], X[3], X[4] = p2, p3, p4

        # 2) 食 / 中 / 无名 / 小指（严格单平面铰链）
        for f, (mcp, pip, dip, tip, p_k) in enumerate(FINGER_CHAINS):
            base = 5 + 4 * f
            abd, f1, f2, f3 = angles[base], angles[base + 1], angles[base + 2], angles[base + 3]
            ca, sa = math.cos(abd), math.sin(abd)
            l_off = 3 + 3 * f
            cur = self.palm_tpl[p_k]

            a_cum = f1
            cf, sf = math.cos(a_cum), math.sin(a_cum)
            cur = cur + L[l_off] * np.array([-sa * cf, ca * cf, sf])
            X[pip] = cur

            a_cum += f2
            cf, sf = math.cos(a_cum), math.sin(a_cum)
            cur = cur + L[l_off + 1] * np.array([-sa * cf, ca * cf, sf])
            X[dip] = cur

            a_cum += f3
            cf, sf = math.cos(a_cum), math.sin(a_cum)
            cur = cur + L[l_off + 2] * np.array([-sa * cf, ca * cf, sf])
            X[tip] = cur

        return X

    def fk(self, theta: np.ndarray) -> np.ndarray:
        """27 维参数 θ → 相机系下 21×3 关节坐标（米）。"""
        R0 = _rodrigues(theta[3:6])
        X_loc = self.fk_local(theta[6:27])
        return (R0 @ X_loc.T).T + theta[:3]

    # ---------------- 解析逆运动学初值（把 3D 点投影到合法解剖角空间） ----------------
    def project_points_to_theta(self, X_3d: np.ndarray, w_st: np.ndarray | None = None) -> np.ndarray:
        """把 21×3 点云解析投影到 27 维严格合法的生理角度初值。"""
        theta = np.zeros(27, dtype=np.float64)
        p_w = np.ones(6, dtype=np.float64) if w_st is None else (0.3 + w_st[list(PALM_INDICES)])
        R0, t0 = _kabsch_rigid(self.palm_tpl, X_3d[list(PALM_INDICES)], p_w)
        theta[:3] = t0
        theta[3:6] = _log_so3(R0)

        P = (R0.T @ (X_3d - t0).T).T  # 局部掌系 (21, 3)
        hs = self.hand_sign
        prev_a = self.prev_theta[6:27] if self.prev_theta is not None else np.zeros(21, dtype=np.float64)

        # 1) 四指解析角提取
        for f, (mcp, pip, dip, tip, _) in enumerate(FINGER_CHAINS):
            base = 5 + 4 * f
            v1 = P[pip] - P[mcp]
            v2 = P[dip] - P[pip]
            v3 = P[tip] - P[dip]
            n1 = float(np.linalg.norm(v1))
            if n1 < 1e-5:
                theta[6 + base:6 + base + 4] = prev_a[base:base + 4]
                continue
            # 当近节几乎垂直指向掌心 (+Z) 时，XY 投影短、外展角病态，平滑混合上一帧外展角
            xy1 = math.hypot(float(v1[0]), float(v1[1]))
            if xy1 > 0.30 * n1:
                abd = math.atan2(-float(v1[0]), float(v1[1]))
            else:
                abd = float(prev_a[base])
            abd = float(np.clip(abd, ANGLE_MIN[base], ANGLE_MAX[base]))

            ca, sa = math.cos(-abd), math.sin(-abd)
            def _to_yz(v):
                return float(sa * v[0] + ca * v[1]), float(v[2])  # (y', z')

            y1, z1 = _to_yz(v1)
            y2, z2 = _to_yz(v2)
            y3, z3 = _to_yz(v3)
            a1 = math.atan2(z1, y1)
            f1 = float(np.clip(a1, ANGLE_MIN[base + 1], ANGLE_MAX[base + 1]))
            a2 = math.atan2(z2, y2)
            f2 = float(np.clip(_wrap_pi(a2 - f1), ANGLE_MIN[base + 2], ANGLE_MAX[base + 2]))
            a3 = math.atan2(z3, y3)
            f3 = float(np.clip(_wrap_pi(a3 - (f1 + f2)), ANGLE_MIN[base + 3], ANGLE_MAX[base + 3]))

            theta[6 + base] = abd
            theta[6 + base + 1] = f1
            theta[6 + base + 2] = f2
            theta[6 + base + 3] = f3

        # 2) 拇指解析角提取
        tv1 = P[2] - P[1]
        tv2 = P[3] - P[2]
        tv3 = P[4] - P[3]
        nt1 = float(np.linalg.norm(tv1))
        if nt1 > 1e-5:
            u1 = tv1 / nt1
            # R_z(hs*(-0.55+abd)) @ R_x(0.25+opp) @ [0,1,0]
            # = [-sin(phi)*cos(psi), cos(phi)*cos(psi), sin(psi)]
            psi = math.asin(max(-0.99, min(0.99, float(u1[2]))))
            c_opp = float(np.clip(psi - 0.25, ANGLE_MIN[1], ANGLE_MAX[1]))
            phi = math.atan2(-float(u1[0]), float(u1[1]))
            c_abd = float(np.clip(phi * hs + 0.55, ANGLE_MIN[0], ANGLE_MAX[0]))

            # 用 tv2 在基座系下的方向反推最佳旋前角 c_roll 与 MCP 屈曲角 t_mcp
            R_base = _rz(hs * (-0.55 + c_abd)) @ _rx(0.25 + c_opp)
            u2_b = R_base.T @ (tv2 / max(float(np.linalg.norm(tv2)), 1e-6))
            # 在 R_y(gamma) 后，[0, cos(m), sin(m)] 变成 [sin(gamma)*sin(m), cos(m), cos(gamma)*sin(m)]
            sin_m = math.hypot(float(u2_b[0]), float(u2_b[2]))
            if sin_m > 0.20:
                gamma = math.atan2(float(u2_b[0]), float(u2_b[2]))
                c_roll = float(np.clip(gamma * hs + 0.85, ANGLE_MIN[2], ANGLE_MAX[2]))
            else:
                c_roll = float(prev_a[2])

            R_cmc = R_base @ _ry(hs * (-0.85 + c_roll))
            v2_c = R_cmc.T @ tv2
            v3_c = R_cmc.T @ tv3
            a2 = math.atan2(float(v2_c[2]), float(v2_c[1]))
            t_mcp = float(np.clip(a2, ANGLE_MIN[3], ANGLE_MAX[3]))
            a3 = math.atan2(float(v3_c[2]), float(v3_c[1]))
            t_ip = float(np.clip(_wrap_pi(a3 - t_mcp), ANGLE_MIN[4], ANGLE_MAX[4]))
            theta[6:11] = [c_abd, c_opp, c_roll, t_mcp, t_ip]
        else:
            theta[6:11] = prev_a[:5]

        return theta

    # ---------------- 27 维直接双视角立体投影 Gauss-Newton 精修 ----------------
    def refine_stereo(self, theta_init: np.ndarray,
                      pts_l: np.ndarray, pts_r: np.ndarray | None,
                      w_st: np.ndarray, n_iters: int = 4) -> np.ndarray:
        """在 27 维解剖流形上直接最小化左右目重投影误差 + 生理限位投影。"""
        theta = theta_init.copy()
        theta[6:27] = np.clip(theta[6:27], ANGLE_MIN, ANGLE_MAX)
        fx, fy, cx, cy, B = self.fx, self.fy, self.cx, self.cy, self.B
        has_r = pts_r is not None and float(w_st.sum()) > 0.5
        huber_r = 5.0
        huber_l = 8.0

        # 微小步长构造 27 维数值雅可比（只 27 列，利用局部稀疏性，每轮 < 0.25ms）
        eps = np.empty(27, dtype=np.float64)
        eps[:3] = 5e-4       # 0.5mm
        eps[3:6] = 2e-3      # ~0.11°
        eps[6:27] = 3e-3     # ~0.17°

        # 温和正则：保持指间生物力学自然耦合（遮挡指尖不乱飘），极弱不干涉清晰双目
        reg_diag = np.full(27, 20.0, dtype=np.float64)
        reg_diag[:3] = 100.0
        reg_diag[3:6] = 15.0
        # 外展角正则略强，抑制手指左右乱摆
        for idx in (11, 15, 19, 23):
            reg_diag[idx] = 60.0

        prev_a = self.prev_theta[6:27] if self.prev_theta is not None else theta_init[6:27]

        for _ in range(n_iters):
            X0 = self.fk(theta)
            z0 = np.maximum(X0[:, 2], 0.08)
            inv_z0 = 1.0 / z0
            inv_z0_2 = inv_z0 * inv_z0

            # 左目残差与权重 (21, 2)
            rl_x = fx * X0[:, 0] * inv_z0 + cx - pts_l[:, 0]
            rl_y = fy * X0[:, 1] * inv_z0 + cy - pts_l[:, 1]
            rl_n = np.hypot(rl_x, rl_y)
            wl = 2.0 * np.where(rl_n <= huber_l, 1.0, huber_l / np.maximum(rl_n, 1e-9))

            # 右目残差与权重（水平满权重定深，垂直 0.2 权重防拉离左目实景）
            if has_r:
                xr0 = X0[:, 0] - B
                rr_x = fx * xr0 * inv_z0 + cx - pts_r[:, 0]
                rr_y = fy * X0[:, 1] * inv_z0 + cy - pts_r[:, 1]
                rr_n = np.hypot(rr_x, rr_y)
                wr_x = np.where(
                    w_st > 0.02,
                    w_st * np.where(rr_n <= huber_r, 1.0, huber_r / np.maximum(rr_n, 1e-9)),
                    0.0,
                )
                wr_y = 0.2 * wr_x
            else:
                rr_x = rr_y = wr_x = wr_y = None

            # 每个关节投影对 3D 坐标的链式导数 (21, 3)
            # ∂u_l/∂X = [fx/z, 0, -fx*x/z²], ∂v_l/∂X = [0, fy/z, -fy*y/z²]
            du_l = np.stack([fx * inv_z0, np.zeros(21), -fx * X0[:, 0] * inv_z0_2], axis=1)
            dv_l = np.stack([np.zeros(21), fy * inv_z0, -fy * X0[:, 1] * inv_z0_2], axis=1)
            if has_r:
                du_r = np.stack([fx * inv_z0, np.zeros(21), -fx * (X0[:, 0] - B) * inv_z0_2], axis=1)

            # 计算 dX/dθ_k (27, 21, 3) 并投影为像素雅可比
            J_ul = np.zeros((21, 27), dtype=np.float64)
            J_vl = np.zeros((21, 27), dtype=np.float64)
            J_ur = np.zeros((21, 27), dtype=np.float64) if has_r else None

            # 0..2: 平移（精确解析）
            J_ul[:, 0] = du_l[:, 0]
            J_ul[:, 2] = du_l[:, 2]
            J_vl[:, 1] = dv_l[:, 1]
            J_vl[:, 2] = dv_l[:, 2]
            if has_r:
                J_ur[:, 0] = du_r[:, 0]
                J_ur[:, 2] = du_r[:, 2]

            # 3..26: 角度扰动（利用局部 FK 增量）
            R0 = _rodrigues(theta[3:6])
            X_loc0 = self.fk_local(theta[6:27])

            # 3..5: 手掌旋转（复用 X_loc0，免重算 fk_local）
            for k in (3, 4, 5):
                rv_p = theta[3:6].copy()
                rv_p[k - 3] += eps[k]
                dX = ((_rodrigues(rv_p) - R0) @ X_loc0.T).T / eps[k]
                J_ul[:, k] = (du_l * dX).sum(axis=1)
                J_vl[:, k] = (dv_l * dX).sum(axis=1)
                if has_r:
                    J_ur[:, k] = (du_r * dX).sum(axis=1)

            # 6..10: 拇指（只局部重算关节 2, 3, 4，避免重复算其余四指）
            th_idx = [2, 3, 4]
            hs = self.hand_sign
            p1_th = self.palm_tpl[1]
            L = self.finger_lens
            th5 = theta[6:11]
            for local_k in range(5):
                k = 6 + local_k
                a5 = th5.copy()
                a5[local_k] += eps[k]
                R_cmc = _rz(hs * (-0.55 + a5[0])) @ _rx(0.25 + a5[1]) @ _ry(hs * (-0.85 + a5[2]))
                q2 = p1_th + L[0] * R_cmc[:, 1]
                c2, s2 = math.cos(a5[3]), math.sin(a5[3])
                q3 = q2 + L[1] * (R_cmc[:, 1] * c2 + R_cmc[:, 2] * s2)
                a3 = a5[3] + a5[4]
                c3, s3 = math.cos(a3), math.sin(a3)
                q4 = q3 + L[2] * (R_cmc[:, 1] * c3 + R_cmc[:, 2] * s3)
                dX_loc = (np.stack([q2, q3, q4], axis=0) - X_loc0[th_idx]) / eps[k]
                dX = (R0 @ dX_loc.T).T
                J_ul[th_idx, k] = (du_l[th_idx] * dX).sum(axis=1)
                J_vl[th_idx, k] = (dv_l[th_idx] * dX).sum(axis=1)
                if has_r:
                    J_ur[th_idx, k] = (du_r[th_idx] * dX).sum(axis=1)

            # 11..26: 四指（每根只影响自己的 3 个关节，极速解析局部更新）
            for f, (mcp, pip, dip, tip, p_k) in enumerate(FINGER_CHAINS):
                f_idx = [pip, dip, tip]
                base = 11 + 4 * f
                l_off = 3 + 3 * f
                p_base = self.palm_tpl[p_k]
                ang4 = theta[base:base + 4]
                for local_k in range(4):
                    k = base + local_k
                    a4 = ang4.copy()
                    a4[local_k] += eps[k]
                    ca, sa = math.cos(a4[0]), math.sin(a4[0])
                    ac = a4[1]
                    c1, s1 = math.cos(ac), math.sin(ac)
                    q1 = p_base + L[l_off] * np.array([-sa * c1, ca * c1, s1])
                    ac += a4[2]
                    c2, s2 = math.cos(ac), math.sin(ac)
                    q2 = q1 + L[l_off + 1] * np.array([-sa * c2, ca * c2, s2])
                    ac += a4[3]
                    c3, s3 = math.cos(ac), math.sin(ac)
                    q3 = q2 + L[l_off + 2] * np.array([-sa * c3, ca * c3, s3])
                    dX_loc = (np.stack([q1, q2, q3], axis=0) - X_loc0[f_idx]) / eps[k]
                    dX = (R0 @ dX_loc.T).T
                    J_ul[f_idx, k] = (du_l[f_idx] * dX).sum(axis=1)
                    J_vl[f_idx, k] = (dv_l[f_idx] * dX).sum(axis=1)
                    if has_r:
                        J_ur[f_idx, k] = (du_r[f_idx] * dX).sum(axis=1)

            # 组装 27×27 正规方程
            H = (J_ul.T * wl) @ J_ul + (J_vl.T * wl) @ J_vl
            g = J_ul.T @ (wl * rl_x) + J_vl.T @ (wl * rl_y)
            if has_r:
                H += (J_ur.T * wr_x) @ J_ur + (J_vl.T * wr_y) @ J_vl
                g += J_ur.T @ (wr_x * rr_x) + J_vl.T @ (wr_y * rr_y)

            # 握拳/捏合时双目掌点减少或右目偶发闪丢，没有这个锚定单目 PnP 会把整只手甩进地下。
            if self.prev_theta is not None:
                n_palm_st = int((w_st[list(PALM_INDICES)] > 0.35).sum()) if has_r else 0
                if not has_r or n_palm_st < 3:
                    wt_z = 2.5e5
                    wt_r = 180.0
                    wt_a = 45.0
                else:
                    # 正常双目帧：极温和阻尼，既不拖慢跟手又压住单帧噪点
                    wt_z = 2.5e3
                    wt_r = 22.0
                    wt_a = 14.0

                # 腕部 Z 锚定（XY 有左目 2D 射线 ~5e6 锁死，只锚 Z 即可）
                H[2, 2] += wt_z
                g[2] += wt_z * (theta[2] - self.prev_theta[2])
                # 手掌旋转锚定（用 SO(3) 相对差向量避免 Rodrigues 跨 π 跳变）
                d_rot = _log_so3(_rodrigues(theta[3:6]) @ _rodrigues(self.prev_theta[3:6]).T)
                for k in range(3):
                    H[3 + k, 3 + k] += wt_r
                    g[3 + k] += wt_r * d_rot[k]
            else:
                wt_a = 12.0 if has_r else 45.0

            for k in range(6, 27):
                H[k, k] += wt_a
                g[k] += wt_a * (theta[k] - prev_a[k - 6])

            # 生物力学 DIP ≈ 0.65 * PIP 极弱协同先验（仅在指尖被遮挡时自然弯曲）
            for f in range(4):
                kp = 11 + 4 * f + 2  # pip
                kd = 11 + 4 * f + 3  # dip
                r_c = theta[kd] - 0.65 * theta[kp]
                wc = 6.0
                H[kd, kd] += wc
                H[kp, kp] += wc * 0.65 * 0.65
                H[kd, kp] -= wc * 0.65
                H[kp, kd] -= wc * 0.65
                g[kd] += wc * r_c
                g[kp] -= wc * 0.65 * r_c

            H[np.arange(27), np.arange(27)] += reg_diag
            try:
                step = np.linalg.solve(H, -g)
            except np.linalg.LinAlgError:
                break
            if not np.isfinite(step).all():
                break

            # 步长限幅并严格投影回生理限位盒
            step[:3] = np.clip(step[:3], -0.04, 0.04)
            step[3:27] = np.clip(step[3:27], -0.35, 0.35)
            theta += step
            theta[6:27] = np.clip(theta[6:27], ANGLE_MIN, ANGLE_MAX)
            if float(np.max(np.abs(step[:3]))) < 2e-4 and float(np.max(np.abs(step[3:]))) < 2e-3:
                break

        return theta

    def _clamp_above_desk(self, theta: np.ndarray) -> np.ndarray:
        """Apply the lower bound of the calibrated desk.

        若任一关节落到已校准桌面下方超过 8mm，沿桌面法向将手托回桌面表面。
        """
        if self.desk_origin_cv is None or self.desk_nup_cv is None:
            return theta
        X = self.fk(theta)
        heights = (X - self.desk_origin_cv) @ self.desk_nup_cv
        h_min = float(np.min(heights))
        if h_min < -0.008:
            lift = (-0.008) - h_min
            theta = theta.copy()
            theta[:3] += lift * self.desk_nup_cv
        # 同样挡住离奇飘上天花板（> 55cm 离桌几乎贴到镜头里）
        h_wrist = float((theta[:3] - self.desk_origin_cv) @ self.desk_nup_cv)
        if h_wrist > 0.50:
            theta = theta.copy()
            theta[:3] -= (h_wrist - 0.50) * self.desk_nup_cv
        return theta

    def solve(self, X_stereo: np.ndarray,
              pts_l: np.ndarray, pts_r: np.ndarray | None,
              w_st: np.ndarray, ts: float) -> np.ndarray:
        """完整管线：抗翻掌热启动 → 27 维双视角立体精修 → 桌面硬底保护 → 关节角空间滤波 → FK 输出。"""
        theta_ik = self.project_points_to_theta(X_stereo, w_st)

        if self.prev_theta is not None:
            pos_jump = float(np.linalg.norm(theta_ik[:3] - self.prev_theta[:3]))
            rot_jump = float(np.linalg.norm(
                _log_so3(_rodrigues(theta_ik[3:6]) @ _rodrigues(self.prev_theta[3:6]).T)
            ))
            n_palm_st = int((w_st[list(PALM_INDICES)] > 0.35).sum()) if pts_r is not None else 0
            if pos_jump > 0.08 or rot_jump > 0.70 or n_palm_st < 3:
                theta0 = self.prev_theta.copy()
                # 仅把 XY 沿上一帧深度对齐到当前左目腕点，保证横向照样跟手
                z_keep = float(np.clip(self.prev_theta[2], 0.16, 1.20))
                theta0[0] = (pts_l[0, 0] - self.cx) * z_keep / self.fx
                theta0[1] = (pts_l[0, 1] - self.cy) * z_keep / self.fy
                theta0[2] = z_keep
                # 手指角温和朝 IK 方向混合 40%，避免手指卡死
                theta0[6:27] = np.clip(0.6 * self.prev_theta[6:27] + 0.4 * theta_ik[6:27], ANGLE_MIN, ANGLE_MAX)
            else:
                theta0 = theta_ik
        else:
            theta0 = theta_ik

        theta_opt = self.refine_stereo(theta0, pts_l, pts_r, w_st, n_iters=3)
        theta_opt = self._clamp_above_desk(theta_opt)

        # 若优化后依然发生离谱瞬移（>12cm），不污染 prev_theta
        if self.prev_theta is None or float(np.linalg.norm(theta_opt[:3] - self.prev_theta[:3])) <= 0.12:
            self.prev_theta = theta_opt.copy()

        theta_filt = self.filter(theta_opt, ts)
        theta_filt = self._clamp_above_desk(theta_filt)
        return self.fk(theta_filt)
