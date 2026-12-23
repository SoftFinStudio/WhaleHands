# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""D1 pose alignment. One instance per hand, for rectified pinhole cameras."""
from __future__ import annotations

import math
import time
import threading
import numpy as np


def _so3_log(R: np.ndarray) -> np.ndarray:
    tr = float(np.clip(0.5 * (np.trace(R) - 1.0), -1.0, 1.0))
    theta = math.acos(tr)
    if theta < 1e-6:
        return 0.5 * np.array([R[2, 1] - R[1, 2], R[0, 2] - R[2, 0], R[1, 0] - R[0, 1]], dtype=np.float64)
    s = theta / (2.0 * math.sin(theta))
    return s * np.array([R[2, 1] - R[1, 2], R[0, 2] - R[2, 0], R[1, 0] - R[0, 1]], dtype=np.float64)


def _so3_exp(w: np.ndarray) -> np.ndarray:
    theta = float(np.linalg.norm(w))
    if theta < 1e-8:
        wx, wy, wz = w
        return np.array([[1.0, -wz, wy], [wz, 1.0, -wx], [-wy, wx, 1.0]], dtype=np.float64)
    k = w / theta
    K = np.array([[0.0, -k[2], k[1]], [k[2], 0.0, -k[0]], [-k[1], k[0], 0.0]], dtype=np.float64)
    return np.eye(3, dtype=np.float64) + math.sin(theta) * K + (1.0 - math.cos(theta)) * (K @ K)


class D1Refiner:
    """Refine a metric pose prior with observed left and optional right pixels."""

    def __init__(self, fx, fy, cx, cy, baseline_m, width):
        if (not np.isfinite([fx, fy, cx, cy, baseline_m, width]).all()
                or min(fx, fy, baseline_m, width) <= 0):
            raise ValueError("Invalid camera")
        self.fx, self.fy, self.cx, self.cy = fx, fy, cx, cy
        self.B, self.img_w = baseline_m, width
        self.min_disp, self.max_disp = fx * baseline_m / 1.15, fx * baseline_m / .16
        self.lock = threading.RLock()
        self.R_align = np.eye(3)
        self._prev_dR_al = np.zeros(3)
        self._prev_dtb = np.zeros(3)
        self.t_bias_cam = np.zeros(3)
        self.tip_corr_rel = np.zeros((21, 3))
        self.diag = {}
        self.hand_scale = 1.
        self.scale_calibrated = False
        self.scale_samples = []

    def refine(self, joints_cv, left, right=None):
        def matrix(value, dim):
            x = np.asarray(value, dtype=float)
            if x.shape != (21, dim) or not np.isfinite(x).all():
                raise ValueError(f"Expected 21 finite {dim}D landmarks")
            return x

        pose, pl = matrix(joints_cv, 3), matrix(left, 2)
        pr = None if right is None else matrix(right, 2)
        if np.min(pose[:, 2]) <= 0:
            raise ValueError("Pose must be in front of the camera")
        with self.lock:
            self.j_rel_wrist = pose - pose[0]
            self._refine_stereo_reproj_d1(pl, pr, pose[0])
            return ((self.j_rel_wrist * self.hand_scale) @ self.R_align.T
                    + pose[0] + self.t_bias_cam + self.tip_corr_rel)

    def _refine_stereo_reproj_d1(self, pts_l_rect: np.ndarray, pts_r_rect: np.ndarray | None,
                                 wrist_prior: np.ndarray,
                                 shared_scale_buf: list[float] | None = None) -> float | None:
        with self.lock:
            j_rel = None if self.j_rel_wrist is None else self.j_rel_wrist.copy()
            R_cur = self.R_align.copy()
            t_bias = self.t_bias_cam.copy()
            hand_scale = self.hand_scale
        if j_rel is None:
            return None

        s_buf = shared_scale_buf if shared_scale_buf is not None else self.scale_samples
        if len(s_buf) >= 2:
            hand_scale = float(np.clip(np.median(s_buf), 0.88, 1.12))
            with self.lock:
                self.hand_scale = hand_scale
                if len(s_buf) >= 5:
                    self.scale_calibrated = True

        pl = pts_l_rect.astype(np.float64)
        pr = pts_r_rect.astype(np.float64) if pts_r_rect is not None else None

        fit_idxs = (0, 5, 9, 13, 17, 4, 8, 12)
        fit_w_l = (2.6, 2.4, 2.6, 2.2, 2.0, 0.80, 0.85, 0.45)
        fit_w_r = (2.4, 2.2, 2.4, 2.0, 1.8, 0.75, 0.80, 0.40)

        Q = j_rel * hand_scale
        R_prev = R_cur.copy()
        tb_prev = t_bias.copy()
        t_cur = wrist_prior + t_bias
        fx, fy, cx, cy, B = self.fx, self.fy, self.cx, self.cy, self.B

        r_edge_trust = 0.0
        if pr is not None:
            pr_key_x = pr[list(fit_idxs), 0]
            margin_r = float(min(np.min(pr_key_x), (self.img_w - 1.0) - np.max(pr_key_x)))
            r_edge_trust = float(np.clip((margin_r - 8.0) / 38.0, 0.0, 1.0))

        r_valid: dict[int, tuple[float, float]] = {}
        n_palm_stereo = 0
        palm_q_sum = 0.0
        if pr is not None and r_edge_trust > 0.05:
            for j in fit_idxs:
                u_r = float(pr[j, 0])
                if u_r < 22.0 or u_r > (self.img_w - 22.0):
                    continue
                dx = float(pl[j, 0] - u_r)
                dy = abs(float(pl[j, 1] - pr[j, 1]))
                if self.min_disp <= dx <= self.max_disp and dy < 7.0:
                    q_epi = r_edge_trust / (1.0 + (dy / 3.5) ** 2)
                    r_valid[j] = (u_r, q_epi)
                    if j in (0, 5, 9, 13, 17) and dy < 5.0:
                        n_palm_stereo += 1
                        palm_q_sum += q_epi

        stereo_trust = float(np.clip(palm_q_sum / 2.6, 0.0, 1.0)) * r_edge_trust
        strong_stereo = (stereo_trust >= 0.65 and n_palm_stereo >= 3)

        lam_r0 = 70.0 * (0.25 + 0.75 * stereo_trust)
        lam_r_hold = 380.0 * (1.0 - stereo_trust)
        lam_txy0 = 1.5e5 * (0.25 + 0.75 * stereo_trust)
        lam_txy_hold = 2.6e5 * (1.0 - stereo_trust)
        lam_tz0 = 2.2e4 * stereo_trust
        lam_tz_hold = 4.5e5 * (1.0 - stereo_trust)
        w_l_scale = 0.55 + 0.45 * stereo_trust

        for _ in range(5):
            H = np.zeros((6, 6), dtype=np.float64)
            g = np.zeros(6, dtype=np.float64)
            w_tot = _so3_log(R_cur)
            w_diff = _so3_log(R_cur @ R_prev.T)
            tb_cur = t_cur - wrist_prior
            tb_diff = tb_cur - tb_prev

            H[0, 0] += lam_r0 + lam_r_hold
            H[1, 1] += lam_r0 + lam_r_hold
            H[2, 2] += lam_r0 + lam_r_hold
            g[:3] += lam_r0 * w_tot + lam_r_hold * w_diff

            H[3, 3] += lam_txy0 + lam_txy_hold
            H[4, 4] += lam_txy0 + lam_txy_hold
            H[5, 5] += lam_tz0 + lam_tz_hold
            g[3] += lam_txy0 * tb_cur[0] + lam_txy_hold * tb_diff[0]
            g[4] += lam_txy0 * tb_cur[1] + lam_txy_hold * tb_diff[1]
            g[5] += lam_tz0 * tb_cur[2] + lam_tz_hold * tb_diff[2]

            for k, j in enumerate(fit_idxs):
                q = R_cur @ Q[j]
                P = q + t_cur
                Z = max(float(P[2]), 0.12)
                invZ = 1.0 / Z
                invZ2 = invZ * invZ
                qx, qy, qz = float(q[0]), float(q[1]), float(q[2])
                X, Y = float(P[0]), float(P[1])

                uL_p = fx * X * invZ + cx
                vL_p = fy * Y * invZ + cy
                ruL = uL_p - float(pl[j, 0])
                rvL = vL_p - float(pl[j, 1])
                err_l = math.hypot(ruL, rvL)
                hw_l = (fit_w_l[k] * w_l_scale) * (1.0 if err_l <= 14.0 else (14.0 / err_l))

                du_dX = fx * invZ
                du_dZ = -fx * X * invZ2
                dv_dY = fy * invZ
                dv_dZ = -fy * Y * invZ2

                juL = np.array([du_dZ * qy, du_dX * qz - du_dZ * qx, -du_dX * qy, du_dX, 0.0, du_dZ], dtype=np.float64)
                jvL = np.array([-dv_dY * qz + dv_dZ * qy, -dv_dZ * qx, dv_dY * qx, 0.0, dv_dY, dv_dZ], dtype=np.float64)

                H += hw_l * (np.outer(juL, juL) + np.outer(jvL, jvL))
                g += hw_l * (juL * ruL + jvL * rvL)

                if j in r_valid:
                    uR_obs, q_epi = r_valid[j]
                    XmB = X - B
                    uR_p = fx * XmB * invZ + cx
                    ruR = uR_p - uR_obs
                    ae = abs(ruR)
                    hw_r = fit_w_r[k] * q_epi * (1.0 if ae <= 14.0 else (14.0 / ae))
                    duR_dZ = -fx * XmB * invZ2
                    juR = np.array([duR_dZ * qy, du_dX * qz - duR_dZ * qx, -du_dX * qy, du_dX, 0.0, duR_dZ], dtype=np.float64)
                    H += hw_r * np.outer(juR, juR)
                    g += hw_r * (juR * ruR)

            try:
                delta = -np.linalg.solve(H, g)
            except np.linalg.LinAlgError:
                break
            dw = delta[:3]
            dt = delta[3:]
            wn = float(np.linalg.norm(dw))
            if wn > 0.25:
                dw = dw * (0.25 / wn)
            tn = float(np.linalg.norm(dt))
            if tn > 0.025:
                dt = dt * (0.025 / tn)
            R_cur = _so3_exp(dw) @ R_cur
            t_cur = t_cur + dt
            if wn < 1e-4 and tn < 1e-4:
                break

        w_final = _so3_log(R_cur)
        ang = float(np.linalg.norm(w_final))
        if ang > 0.68:
            w_final = w_final * (0.68 / ang)
        R_clamped = _so3_exp(w_final)

        tb_final = t_cur - wrist_prior
        tbn = float(np.linalg.norm(tb_final))
        if tbn > 0.036:
            tb_final = tb_final * (0.036 / tbn)

        pts_after = (Q @ R_clamped.T) + (wrist_prior + tb_final)[None, :]

        if pr is not None and r_edge_trust >= 0.8 and len(s_buf) < 80:
            ok_p = [j for j in (0, 5, 9, 13, 17)
                    if (self.min_disp <= float(pl[j, 0] - pr[j, 0]) <= self.max_disp
                        and abs(float(pl[j, 1] - pr[j, 1])) < 4.5)]
            if len(ok_p) >= 4:
                P_ok = pts_after[ok_p]
                Z_ok = np.maximum(P_ok[:, 2], 0.12)
                uvL_p = np.stack([fx * P_ok[:, 0] / Z_ok + cx, fy * P_ok[:, 1] / Z_ok + cy], axis=-1)
                uvR_p = np.stack([fx * (P_ok[:, 0] - B) / Z_ok + cx, fy * P_ok[:, 1] / Z_ok + cy], axis=-1)
                pL_c = uvL_p - uvL_p.mean(axis=0, keepdims=True)
                oL_c = pl[ok_p] - pl[ok_p].mean(axis=0, keepdims=True)
                pR_c = uvR_p - uvR_p.mean(axis=0, keepdims=True)
                oR_c = pr[ok_p] - pr[ok_p].mean(axis=0, keepdims=True)
                denom = float(np.sum(pL_c * pL_c) + np.sum(pR_c * pR_c))
                if denom > 2500.0:
                    r_rel = float((np.sum(pL_c * oL_c) + np.sum(pR_c * oR_c)) / denom)
                    ratio = hand_scale * r_rel
                    if 0.86 <= ratio <= 1.14:
                        s_buf.append(ratio)
                        new_sc = float(np.clip(np.median(s_buf), 0.88, 1.12))
                        with self.lock:
                            self.hand_scale = new_sc
                            if len(s_buf) >= 5:
                                self.scale_calibrated = True

        tip_tgt = np.zeros((21, 3), dtype=np.float64)
        if pr is not None and r_edge_trust > 0.25:
            for j_tip, j_par in ((4, 3), (8, 7)):
                if float(pr[j_tip, 0]) < 24.0 or float(pr[j_tip, 0]) > (self.img_w - 24.0):
                    continue
                dx = float(pl[j_tip, 0] - pr[j_tip, 0])
                dy = abs(float(pl[j_tip, 1] - pr[j_tip, 1]))
                if self.min_disp <= dx <= self.max_disp and dy < 4.8:
                    Zt = (fx * B) / dx
                    Pt_obs = np.array([(float(pl[j_tip, 0]) - cx) / fx * Zt,
                                       (float(pl[j_tip, 1]) - cy) / fy * Zt,
                                       Zt], dtype=np.float64)
                    v_pred = pts_after[j_tip] - pts_after[j_par]
                    v_obs = Pt_obs - pts_after[j_par]
                    l_pred = float(np.linalg.norm(v_pred))
                    l_obs = float(np.linalg.norm(v_obs))
                    if l_pred > 0.010 and l_obs > 0.010:
                        Pt_bone = pts_after[j_par] + v_obs * (l_pred / l_obs)
                        corr = Pt_bone - pts_after[j_tip]
                        cn = float(np.linalg.norm(corr))
                        if cn > 0.014:
                            corr = corr * (0.014 / cn)
                        q_tip = r_edge_trust / (1.0 + (dy / 2.5) ** 2)
                        tip_tgt[j_tip] = corr * q_tip

        a_rot = 0.22 + 0.26 * stereo_trust
        a_tb = 0.16 + 0.22 * stereo_trust
        with self.lock:
            dw_step = _so3_log(self.R_align.T @ R_clamped)
            dw_n = float(np.linalg.norm(dw_step))
            pw_n = float(np.linalg.norm(self._prev_dR_al))
            if dw_n > 0.03 and pw_n > 0.03 and float(np.dot(dw_step, self._prev_dR_al)) < -0.35 * dw_n * pw_n:
                a_rot *= 0.32
            self._prev_dR_al = dw_step.copy()
            dw_apply = dw_step * a_rot
            dwa_n = float(np.linalg.norm(dw_apply))
            max_rot_step = 0.09 if stereo_trust >= 0.5 else 0.045  # 单拍最大 5.2° / 边缘 2.6°
            if dwa_n > max_rot_step:
                dw_apply = dw_apply * (max_rot_step / dwa_n)
            self.R_align = self.R_align @ _so3_exp(dw_apply)

            dtb_step = tb_final - self.t_bias_cam
            dtb_n = float(np.linalg.norm(dtb_step))
            ptb_n = float(np.linalg.norm(self._prev_dtb))
            if dtb_n > 0.002 and ptb_n > 0.002 and float(np.dot(dtb_step, self._prev_dtb)) < -0.35 * dtb_n * ptb_n:
                a_tb *= 0.32
            self._prev_dtb = dtb_step.copy()
            dtb_apply = dtb_step * a_tb
            dtba_n = float(np.linalg.norm(dtb_apply))
            max_tb_step = 0.0045 if stereo_trust >= 0.5 else 0.0025  # 单拍最大 4.5mm / 边缘 2.5mm
            if dtba_n > max_tb_step:
                dtb_apply = dtb_apply * (max_tb_step / dtba_n)
            self.t_bias_cam = self.t_bias_cam + dtb_apply

            self.tip_corr_rel = 0.68 * self.tip_corr_rel + 0.32 * tip_tgt
            self.diag["gn_has_pr"] = (pr is not None)
            self.diag["gn_n_palm"] = int(n_palm_stereo)
            self.diag["gn_edge_trust"] = round(r_edge_trust, 3)
            self.diag["gn_stereo_trust"] = round(stereo_trust, 3)
            self.diag["gn_R_raw"] = np.round(_so3_log(R_clamped), 4).tolist()
            self.diag["gn_R_sm"] = np.round(_so3_log(self.R_align), 4).tolist()
            self.diag["gn_tb_raw"] = np.round(tb_final, 4).tolist()
            self.diag["gn_tb_sm"] = np.round(self.t_bias_cam, 4).tolist()
            self.diag["gn_ts"] = float(time.perf_counter())
        return None
