# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Explicit local inputs only. Images are not stored or served."""
from __future__ import annotations

from contextlib import ExitStack
import time

import cv2
import numpy as np

from .solve import StereoTracker
from .stereo import StereoRig
from ..calibration import validate_motion
from ..pipeline import Profile, Pipeline, SIDES, rig_id


def frames(a, rig, stack):
    from .hands import HandTracker

    w, h = rig.size
    eyes = []
    for _ in range(2):
        model = HandTracker(str(a.model))
        stack.callback(model.close)
        eyes.append(model)
    if a.camera is not None and a.camera < 0:
        raise ValueError("Choose an explicit nonnegative camera number")
    if a.video is not None and (not a.video.is_file() or
            a.video.suffix.lower() not in {".avi", ".mov", ".mp4", ".mkv", ".webm"}):
        raise ValueError("Provide a local side-by-side video")
    cap = cv2.VideoCapture(str(a.video.resolve()) if a.video else a.camera)
    stack.callback(cap.release)
    if not cap.isOpened():
        raise OSError("Unable to open stereo input")
    if a.camera is not None:
        cap.set(cv2.CAP_PROP_FOURCC, cv2.VideoWriter_fourcc(*"MJPG"))
        cap.set(cv2.CAP_PROP_FRAME_WIDTH, 2 * w)
        cap.set(cv2.CAP_PROP_FRAME_HEIGHT, h)
    fps = cap.get(cv2.CAP_PROP_FPS)
    if a.video and (not np.isfinite(fps) or not 0 < fps <= 1000):
        raise ValueError("Recording has no valid frame rate")
    start = time.perf_counter()
    i = 0
    if a.calibrate or a.new_player:
        print("Place both hands flat, fingers toward the screen. Sampling starts in 2 s.", flush=True)
    while a.frames is None or i < a.frames:
        ok, img = cap.read()
        if not ok:
            if i == 0 or a.camera is not None:
                raise OSError("Camera or file stopped delivering frames")
            break
        if img.shape[:2] != (h, 2 * w):
            raise ValueError(f"Expected {2*w}x{h} stereo, received {img.shape[1]}x{img.shape[0]}")
        t = i / fps if a.video else time.perf_counter() - start
        pair = [img[:, :w], img[:, w:]]
        if a.swap_eyes:
            pair.reverse()
        detections = []
        for detector, image, rectify in zip(eyes, pair, (rig.left_raw_to_rect, rig.right_raw_to_rect)):
            hands = detector.detect(image, int(t * 1000)).hands
            for hand in hands:
                hand.points = rectify(hand.points)
                if a.swap_labels and hand.label in SIDES:
                    hand.label = "Right" if hand.label == "Left" else "Left"
            detections.append(hands)
        yield t, *detections
        i += 1


def packets(a):
    ident = rig_id(a.stereo)
    rig = StereoRig(str(a.stereo))
    if rig.P2[0, 3] >= 0 or abs(rig.P2[1, 3]) > 1e-5:
        raise ValueError("Expected calibrated horizontal left/right pair, positive disparity")
    calibrating = a.calibrate or a.new_player
    profile = None if a.probe or a.calibrate else Profile.load(a.profile, ident)
    pipe = Pipeline(profile) if profile is not None and not calibrating else None

    def tracker(desk):
        return StereoTracker(rig.rect_intrinsics, rig.baseline_mm / 1000., desk, a.refine)

    solver = tracker(pipe.profile.desk if pipe else None)
    checking = a.check_motion
    if checking:
        print("Start with hands flat. Wait for the cue to move one hand.", flush=True)
    observations, count, seen, both, first = [], 0, 0, 0, None
    with ExitStack() as stack:
        for t, left, right in frames(a, rig, stack):
            hands, resets = solver.update(t, left, right)
            count += 1
            seen += bool(hands)
            both += len(hands) == 2
            if a.probe:
                if count % 60 == 0:
                    print(f"Frames {count}, at least one hand {seen}, both {both}", flush=True)
                continue
            if checking:
                if t < 1.:
                    continue
                observations.append([hands.get(k, np.full((21, 3), np.nan)) for k in SIDES])
                if first is None and t >= 2.:
                    first = t
                    print(f"Move now: {checking}. Travel 10 cm, hold the end pose.", flush=True)
                if t >= 4.5:
                    result = validate_motion(profile.desk, profile.player, observations, checking)
                    print(f"{checking}: {result['distance_m'] * 100:.1f} cm, "
                          f"cross-axis p90 {result['cross_m'] * 1000:.1f} mm")
                    return
                continue
            if calibrating:
                if t < 2.:
                    continue
                if not observations:
                    print("Hold still. Sampling both hands...", flush=True)
                observations.append([hands.get(k, np.full((21, 3), np.nan)) for k in SIDES])
                if t < 3.5 or len(observations) < 20:
                    continue
                profile = Profile.fit(observations, ident, profile, a.palm_offset_mm * .001)
                profile.save(a.profile)
                print(f"Profile saved. Plane RMS {profile.desk.rms_m * 1000:.1f} mm. "
                      "Ready to move.", flush=True)
                solver = tracker(profile.desk)
                pipe = Pipeline(profile)
                calibrating = False
                continue
            if first is None:
                first = t
            for side in resets:
                pipe.forget(side)
            yield pipe.frame(t - first, hands)
    if checking:
        raise ValueError('Insufficient frames for motion check')
    if calibrating:
        raise ValueError("Insufficient calibration frames. Hold both hands visibly on the desk.")
    if a.probe:
        print(f"Probe: {count} frames, at least one hand {seen}, both {both}")
        if not seen:
            raise ValueError("No stereo pair found. Check lighting, image order and rectification.")
