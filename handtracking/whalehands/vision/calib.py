# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""ChArUco stereo intrinsics and extrinsics in metres."""
from __future__ import annotations

import json
import os
from dataclasses import dataclass, asdict
from typing import Sequence

import cv2
import numpy as np

CALIB_DIR = os.path.expanduser("~/.whalehands")
DEFAULT_OUT = os.path.join(CALIB_DIR, "stereo.json")

# 棋盘物理尺寸（米）
SQUARES_X, SQUARES_Y = 7, 5
SQUARE_LEN = 0.030
MARKER_LEN = 0.022
DICT_ID = cv2.aruco.DICT_5X5_100


def make_board(square_mm: float = SQUARE_LEN * 1000,
               marker_mm: float | None = None,
               squares_x: int = SQUARES_X, squares_y: int = SQUARES_Y,
               dict_id: int = DICT_ID):
    """square_mm / marker_mm 单位毫米。marker 默认按原比例缩放（22/30）。"""
    if marker_mm is None:
        marker_mm = square_mm * (MARKER_LEN / SQUARE_LEN)
    dictionary = cv2.aruco.getPredefinedDictionary(dict_id)
    return cv2.aruco.CharucoBoard((squares_x, squares_y),
                                  square_mm / 1000.0, marker_mm / 1000.0, dictionary)


def detect_charuco(img: np.ndarray, board) -> tuple[np.ndarray, np.ndarray] | None:
    """返回 (corners Nx1x2 float32, ids Nx1 int32)，失败返回 None。"""
    gray = cv2.cvtColor(img, cv2.COLOR_BGR2GRAY) if img.ndim == 3 else img
    detector = cv2.aruco.CharucoDetector(board)
    ch_corners, ch_ids, _, _ = detector.detectBoard(gray)
    if ch_ids is None or len(ch_ids) < 6:
        return None
    return ch_corners.astype(np.float32), ch_ids.astype(np.int32)


@dataclass
class StereoCalib:
    image_size: tuple[int, int]
    K1: list; D1: list
    K2: list; D2: list
    R: list; T: list
    rms_left: float
    rms_right: float
    rms_stereo: float
    baseline_mm: float

    def save(self, path: str = DEFAULT_OUT):
        os.makedirs(os.path.dirname(os.path.abspath(path)), exist_ok=True)
        with open(path, "w", encoding="utf-8") as f:
            json.dump(asdict(self), f, indent=2, ensure_ascii=False)
        return path

    @staticmethod
    def load(path: str = DEFAULT_OUT) -> "StereoCalib":
        with open(path, encoding="utf-8") as f:
            d = json.load(f)
        c = StereoCalib(**{**d, "image_size": tuple(d["image_size"])})
        if (len(c.image_size) != 2 or any(type(x) is not int or x <= 0 for x in c.image_size)
                or c.image_size[0] * c.image_size[1] > 40_000_000):
            raise ValueError("Expected a valid single-eye image size")
        for matrix in (c.K1, c.K2, c.R):
            arr = np.asarray(matrix, dtype=float)
            if arr.shape != (3, 3) or not np.isfinite(arr).all():
                raise ValueError("Invalid calibration matrix")
        for distortion in (c.D1, c.D2):
            arr = np.asarray(distortion, dtype=float)
            if arr.size not in (4, 5, 8, 12, 14) or not np.isfinite(arr).all():
                raise ValueError("Invalid distortion coefficients")
        shift = np.asarray(c.T, dtype=float)
        if (shift.size != 3 or not np.isfinite(shift).all()
                or not 0 < c.baseline_mm < 1000
                or not np.isclose(np.linalg.norm(shift) * 1000, c.baseline_mm, atol=.05)):
            raise ValueError("Expected T in metres and its length in baseline_mm")
        return c


def calibrate(pairs: Sequence[tuple[np.ndarray, np.ndarray]], board=None,
              image_size: tuple[int, int] | None = None) -> StereoCalib:
    """pairs: [(left_img, right_img), ...]，至少 12 对，建议 25+。

    image_size 约定为 (width, height)。
    """
    board = board or make_board()
    obj_pts, pts_l, pts_r = [], [], []
    used = 0
    for li, ri in pairs:
        dl = detect_charuco(li, board)
        dr = detect_charuco(ri, board)
        if dl is None or dr is None:
            continue
        cl, il = dl
        cr, ir = dr
        # 双目必须使用共同可见的角点
        common, ia, ib = np.intersect1d(il.ravel(), ir.ravel(), return_indices=True)
        if len(common) < 8:
            continue
        all_obj = board.getChessboardCorners()
        obj_pts.append(all_obj[common].astype(np.float32))
        pts_l.append(cl[ia].astype(np.float32))
        pts_r.append(cr[ib].astype(np.float32))
        used += 1

    if used < 8:
        raise RuntimeError(f"有效标定对只有 {used} 组（需 ≥8，建议 25+）")

    # image_size 为 (width, height)
    if image_size:
        w, h = int(image_size[0]), int(image_size[1])
    else:
        h, w = pairs[0][0].shape[:2]
    size = (w, h)

    # 广角镜头若放开 k3，标定板未覆盖极角时多项式易在边缘向内折返，
    # 导致 stereoRectify(alpha=0) 强行放大裁剪损失 40% 视野。固定 k3=0 最稳。
    mono_flags = cv2.CALIB_FIX_K3
    rms_l, K1, D1, _, _ = cv2.calibrateCamera(obj_pts, pts_l, size, None, None, flags=mono_flags)
    rms_r, K2, D2, _, _ = cv2.calibrateCamera(obj_pts, pts_r, size, None, None, flags=mono_flags)

    flags = cv2.CALIB_FIX_INTRINSIC
    rms_s, K1, D1, K2, D2, R, T, E, F = cv2.stereoCalibrate(
        obj_pts, pts_l, pts_r, K1, D1, K2, D2, size,
        flags=flags,
        criteria=(cv2.TERM_CRITERIA_EPS + cv2.TERM_CRITERIA_MAX_ITER, 100, 1e-6),
    )
    baseline = float(np.linalg.norm(T)) * 1000.0
    return StereoCalib(
        image_size=size,
        K1=K1.tolist(), D1=D1.tolist(),
        K2=K2.tolist(), D2=D2.tolist(),
        R=R.tolist(), T=T.tolist(),
        rms_left=float(rms_l), rms_right=float(rms_r), rms_stereo=float(rms_s),
        baseline_mm=round(baseline, 2),
    )


def build_rectify(c: StereoCalib, alpha: float = 0.0):
    """返回 (map1x, map1y, map2x, map2y, P1, P2, Q, R1, R2)

    alpha=0 只保留有效像素（无黑边，视野略窄）
    alpha=1 保留全部源像素（有黑边，视野完整）

    R1/R2 是校正旋转，用于 undistortPoints 把原始图像坐标直接换算到校正坐标，
    从而避免为了检测而对整幅图做 remap（remap 会明显模糊，伤检测精度）。
    """
    size = tuple(c.image_size)
    K1 = np.array(c.K1, dtype=np.float64); D1 = np.array(c.D1, dtype=np.float64)
    K2 = np.array(c.K2, dtype=np.float64); D2 = np.array(c.D2, dtype=np.float64)
    R = np.array(c.R, dtype=np.float64); T = np.array(c.T, dtype=np.float64)
    R1, R2, P1, P2, Q, _, _ = cv2.stereoRectify(
        K1, D1, K2, D2, size, R, T, flags=cv2.CALIB_ZERO_DISPARITY, alpha=alpha
    )
    m1x, m1y = cv2.initUndistortRectifyMap(K1, D1, R1, P1, size, cv2.CV_32FC1)
    m2x, m2y = cv2.initUndistortRectifyMap(K2, D2, R2, P2, size, cv2.CV_32FC1)
    return m1x, m1y, m2x, m2y, P1, P2, Q, R1, R2


def raw_to_rect(pts: np.ndarray, K, D, R, P) -> np.ndarray:
    """原始图像像素坐标 -> 校正图像像素坐标（只变换点，不动整幅图）。"""
    p = np.asarray(pts, dtype=np.float64).reshape(-1, 1, 2)
    out = cv2.undistortPoints(p, np.asarray(K, np.float64), np.asarray(D, np.float64),
                              R=np.asarray(R, np.float64), P=np.asarray(P, np.float64))
    return out.reshape(-1, 2)


def triangulate(P1: np.ndarray, P2: np.ndarray,
                pts_l: np.ndarray, pts_r: np.ndarray) -> np.ndarray:
    """pts_*: (N,2) 校正后图像坐标 -> (N,3) 左目相机坐标系三维点（米）。"""
    l = np.asarray(pts_l, dtype=np.float64).reshape(-1, 2).T
    r = np.asarray(pts_r, dtype=np.float64).reshape(-1, 2).T
    X = cv2.triangulatePoints(P1, P2, l, r)
    X /= X[3]
    return X[:3].T
