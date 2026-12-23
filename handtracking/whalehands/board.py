# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Printable ChArUco board and offline side-by-side stereo calibration."""
from __future__ import annotations

import argparse
from dataclasses import asdict
from itertools import chain
import json
from pathlib import Path
import sys

import numpy as np


def _board_path(board) -> tuple[str, int]:
    # 210 units per square gives the 22/30 marker exactly 154 units and each
    # marker bit exactly 22 units. Combine equal rows into vector rectangles.
    unit = 210
    image = board.generateImage((7 * unit, 5 * unit))
    breaks = np.flatnonzero(np.any(image[1:] != image[:-1], axis=1)) + 1
    rows = np.r_[0, breaks, len(image)]
    paths = []
    for y, end in zip(rows, rows[1:]):
        edges = np.diff((image[y] == 0).astype(np.int8), prepend=0, append=0)
        for left, right in np.flatnonzero(edges).reshape(-1, 2):
            paths.append(f"M{left} {y}h{right-left}v{end-y}H{left}Z")
    return "".join(paths), unit


def board_svg(square_mm: float = 30) -> str:
    """Create a standalone landscape A4 SVG with vector markers and a scale bar."""
    from .vision.calib import make_board

    if not 10 <= square_mm <= 32:
        raise ValueError("A4 printing needs a square between 10 and 32 mm")
    path, unit = _board_path(make_board(square_mm))
    x, y = (297 - 7 * square_mm) / 2, (210 - 5 * square_mm) / 2
    return f"""<svg xmlns="http://www.w3.org/2000/svg" width="297mm" height="210mm" viewBox="0 0 297 210">
<rect width="297" height="210" fill="white"/>
<g fill="#192b41" font-family="sans-serif">
<text x="16" y="14" font-size="5" font-weight="bold">WhaleHands</text>
<text x="281" y="14" text-anchor="end" font-size="3.8">ChArUco 7 × 5 · 5x5_100 · {square_mm:g} mm squares</text>
<text x="16" y="198" font-size="3.6">A4 landscape · Print at 100% · No scaling</text>
<text x="177" y="198" text-anchor="end" font-size="3.6">100 mm</text>
</g>
<path d="M181 196.5h100 M181 194v5 M281 194v5" fill="none" stroke="black" stroke-width=".28"/>
<path transform="translate({x:g} {y:g}) scale({square_mm / unit:.12g})" fill="black" d="{path}"/>
</svg>
"""


def solve_folder(folder: Path, square_mm: float, swap: bool = False):
    """Process synchronous side-by-side images one at a time in filename order."""
    import cv2
    from .vision.calib import calibrate, make_board

    if not 1 <= square_mm <= 500:
        raise ValueError("Check the measured square length in millimetres")
    files = sorted(p for p in folder.iterdir() if p.is_file()
                   and p.suffix.lower() in {".png", ".jpg", ".jpeg", ".bmp"})
    if len(files) < 12:
        raise ValueError("Supply at least 12 side-by-side images, preferably 25 or more")

    def pairs():
        expected = None
        for path in files:
            raw = np.fromfile(path, dtype=np.uint8)
            flags = cv2.IMREAD_GRAYSCALE | cv2.IMREAD_IGNORE_ORIENTATION
            frame = cv2.imdecode(raw, flags) if raw.size else None
            if frame is None or frame.shape[1] % 2:
                raise ValueError(f"Expected an even-width stereo image: {path.name}")
            if expected is None:
                expected = frame.shape
            elif frame.shape != expected:
                raise ValueError(f"Image dimensions changed: {path.name}")
            left, right = np.hsplit(frame, 2)
            yield (right, left) if swap else (left, right)

    stream = pairs()
    first = next(stream)
    result = calibrate(chain((first,), stream), board=make_board(square_mm),
                       image_size=first[0].shape[::-1])
    translation = np.asarray(result.T).ravel()
    if result.baseline_mm <= 0 or -translation[0] <= np.linalg.norm(translation[1:]):
        raise ValueError("Expected horizontal left-to-right stereo. Check the layout or try --swap")
    if min(k[i][i] for k in (result.K1, result.K2) for i in (0, 1)) <= 0:
        raise ValueError("Invalid focal length. Use sharper images and more varied board angles")
    return result


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    verbs = parser.add_subparsers(dest="command", required=True)
    generate = verbs.add_parser("generate", help="Make an A4 landscape SVG")
    solve = verbs.add_parser("calibrate", help="Fit intrinsics and extrinsics from paired stills")
    for verb in (generate, solve):
        verb.add_argument("--output", required=True, type=Path, help="New file path")
        verb.add_argument("--square-mm", default=30., type=float,
                          help="Length of one square in mm (default 30)")
    solve.add_argument("--input", required=True, type=Path, help="Folder of side-by-side images")
    solve.add_argument("--swap", action="store_true", help="Right image is stored first")
    args = parser.parse_args(argv)
    try:
        import cv2
        if not hasattr(getattr(cv2, "aruco", None), "CharucoDetector"):
            raise ImportError("cv2.aruco.CharucoDetector")
    except ImportError:
        print("Install the optional OpenCV dependencies with ChArUco support.", file=sys.stderr)
        return 2

    try:
        extension = ".svg" if args.command == "generate" else ".json"
        if args.output.suffix.lower() != extension:
            raise ValueError(f"Choose an output ending in {extension}")
        if args.output.exists():
            raise FileExistsError(f"Output already exists: {args.output}")
        if args.command == "generate":
            payload = board_svg(args.square_mm)
        else:
            result = solve_folder(args.input, args.square_mm, args.swap)
            payload = json.dumps(asdict(result), indent=2, allow_nan=False) + "\n"
            print(f"Per eye {result.image_size}, baseline {result.baseline_mm:g} mm, "
                  f"stereo RMS {result.rms_stereo:.3f} px")
            if result.rms_stereo > 1:
                print("High residual. Check synchronisation and coverage before use.", file=sys.stderr)
        args.output.parent.mkdir(parents=True, exist_ok=True)
        with args.output.open("x", encoding="utf-8", newline="\n") as f:
            f.write(payload)
        print(f"Saved {args.output}")
        return 0
    except (OSError, ValueError, RuntimeError, cv2.error) as exc:
        print(f"Calibration error: {exc}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
