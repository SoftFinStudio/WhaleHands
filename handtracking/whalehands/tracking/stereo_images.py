# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Rectify both views in parallel with the original floating-point calibration maps."""
from concurrent.futures import ThreadPoolExecutor

import cv2
import numpy as np


class StereoImages:
    def __init__(self, rig):
        self.size = tuple(rig.size)
        # Up to six stripes per eye. Limit nested OpenCV workers
        # once at process startup, never change thread counts mid-frame.
        bands = min(6, self.size[1])
        self.jobs = []
        for eye, (mx, my) in enumerate(((rig.m1x, rig.m1y), (rig.m2x, rig.m2y))):
            if mx.shape != self.size[::-1] or my.shape != mx.shape:
                raise ValueError("Unexpected rectification map")
            for i in range(bands):
                rows = slice(i * mx.shape[0] // bands, (i + 1) * mx.shape[0] // bands)
                self.jobs.append((eye, rows, mx[rows], my[rows]))
        self.pool = ThreadPoolExecutor(max_workers=2 * bands, thread_name_prefix="stereo-image")

    @staticmethod
    def _tile(raw, mx, my, colour, gray):
        # The right colour image is only needed for the grayscale conversion.
        bgr = cv2.remap(raw, mx, my, cv2.INTER_LINEAR, dst=colour)
        cv2.cvtColor(bgr, cv2.COLOR_BGR2GRAY, dst=gray)

    def prepare(self, left, right):
        w, h = self.size
        if not all(a.shape == (h, w, 3) and a.dtype == np.uint8 for a in (left, right)):
            raise ValueError("Expected two calibrated BGR views")
        # A GPU job can still be reading the previous colour frame. Nothing
        # returned here may be recycled on the next call.
        colour = np.empty(left.shape, np.uint8)
        grays = (np.empty((h, w), np.uint8), np.empty((h, w), np.uint8))
        tasks = [self.pool.submit(self._tile, right if eye else left, mx, my,
                                  None if eye else colour[rows], grays[eye][rows])
                 for eye, rows, mx, my in self.jobs]
        for task in tasks:
            task.result()
        return colour, grays[1], grays[0]

    def close(self):
        self.pool.shutdown(wait=True)
