# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Local stereo motion check for the Hybrid wrist only. Distances are metres."""
from __future__ import annotations

import math

import cv2
import numpy as np


# Track identical small image regions in *time*, separately in each eye.
# No reprojection from fingers and no integration of velocity into depth.
_RADIUS = 40
_GRID = np.array([(x + _RADIUS, y + _RADIUS)
                  for y in (-14, -7, 0, 7, 14) for x in (-14, -7, 0, 7, 14)], np.float32)
_LK = dict(winSize=(17, 17), maxLevel=1,
           criteria=(cv2.TERM_CRITERIA_EPS | cv2.TERM_CRITERIA_COUNT, 9, .025))


def _shift(old, new):
    matches, status, err = cv2.calcOpticalFlowPyrLK(old, new, _GRID, None, **_LK)
    if matches is None:
        return None
    ok = (status.ravel() == 1) & (err.ravel() < 11.)
    if ok.sum() < 12:
        return None
    delta = matches[ok] - _GRID[ok]
    # A compressed or low-texture patch can produce spurious corners. Require
    # a consistent neighbourhood, not a single point standing still.
    med = np.median(delta, axis=0)
    inside = np.sum((delta-med)**2, axis=1) < 1.55**2
    if inside.sum() < max(10, .56*len(delta)):
        return None
    return delta[inside].mean(axis=0)


class _PalmRoll:
    """Estimate twist about the wrist-to-knuckles axis, independent of translation."""

    def __init__(self):
        self.reset()

    def reset(self):
        self.history = []
        self.level = 0.
        self.speed = 0.
        self.support = 0.
        self.agreed_speed = 0.

    @staticmethod
    def _width(points):
        if points is None:
            return None
        # Signed apparent width: reverses when the hand turns edge-on.
        x, y = points[9]-points[0]
        span = math.hypot(x, y)
        if span < 25:
            return None
        dx, dy = points[5]-points[17]
        return (x*dy-y*dx)/span

    def update(self, ts, dt, palm, uv, scout, metres_per_px):
        if palm is None:
            if self.history:
                self.reset()
            return
        axis = palm[9]-palm[0]
        axis = axis / max(np.linalg.norm(axis), .001)
        side = palm[5]-palm[17]
        side = side - (axis @ side)*axis
        span = np.linalg.norm(side)
        if not .025 <= span < .14:
            self.reset()
            return
        side /= span
        left, right = scout if scout is not None else (None, None)
        widths = (self._width(left), self._width(right))
        wrist = tuple(p[0].copy() if p is not None else None for p in (left, right))
        while self.history and ts-self.history[0][0] > .10:
            self.history.pop(0)
        self.history.append((ts, axis, side, widths, uv.copy(), wrist))
        t0, a0, s0, prior, origin, prev = self.history[0]
        elapsed = ts-t0
        if elapsed < .03:
            return
        # Roll from the fitted 3D palm, plus a faster cue from simultaneous
        # changes in the two projected palm widths. A single bad eye is ignored.
        sine = float(np.cross(s0, side) @ ((axis+a0)*.5))
        angle = abs(math.atan2(sine, max(.01, float(s0 @ side))))
        if None not in widths and None not in prior:
            l, r = widths[0]-prior[0], widths[1]-prior[1]
            if l*r > 0:
                angle = max(angle, min(abs(l),abs(r))*metres_per_px/max(.05,span))
        self.speed = max(min(9., angle/elapsed), self.speed*math.exp(-dt/.115))
        self.level = float(min(1., max(0., (self.speed-1.15)/1.5)))
        # Real translation moves both the wrist landmark and the tracked patch.
        # During a roll the skin can move in the opposite direction to the joint.
        self.support = 0.
        self.agreed_speed = 0.
        if self.level > 0:
            du = (uv-origin)*metres_per_px/elapsed
            votes = []
            spread = 0.
            for u0, u1 in zip(prev, wrist):
                if u0 is None or u1 is None:
                    continue
                dv = (u1-u0)*metres_per_px/elapsed
                votes.append(float(du @ dv)/max(.001, np.linalg.norm(du), np.linalg.norm(dv)))
                spread = max(spread, np.linalg.norm(du-dv))
            self.support = max(0., min(votes)) if votes else 0.
            if len(votes) == 2 and spread < max(.017, .5*self.support):
                self.agreed_speed = 1.4*self.support

    def limit(self, xy_cap, z_cap, lateral, axial, axial_agrees):
        # A rotating wrist can have substantial surface velocity even when its
        # centre is at rest. Ignore only the part explained by rotation.
        fast = max(0., (lateral-.48)/.24)
        common = max(0., (self.support-.085)/.105)
        xy_guard = self.level * max(0., 1.-max(fast, common))
        supported_xy = max(self.agreed_speed, 1.15*self.support-.035)
        supported_z = min(1.2, axial*1.45) if axial_agrees else 0.
        xy = min(xy_cap, .005 + supported_xy + (1.-xy_guard)**2 * xy_cap)
        z = min(z_cap, .004 + supported_z + (1.-self.level)**2 * z_cap)
        return xy, z


class StereoWristAnchor:
    def __init__(self, fx, *, rig=None):
        self.fx = fx
        self.reference = None
        if rig is not None:
            from .wrist_reference import WristReference
            self.reference = WristReference(rig)
        self.reset()

    def reset(self):
        if self.reference is not None:
            self.reference.reset()
        self.last_t = -1.e9
        self.ref = None
        self.last_out = None
        self.last_uv = None
        self.centers = None
        self.bias = None
        self.velocity = []
        self.weak_time = 0.
        self.roll = _PalmRoll()
        self.last_z_speed = 0.
        self.prev_uv_speed = 0.
        self.state = 'idle'
        self.correction_mm = 0.

    @staticmethod
    def _crops(images, centers, origins):
        pair = []
        for i, image in enumerate(images):
            x,y = centers[i]
            if origins is not None:
                x -= origins[i,0]
                y -= origins[i,1]
            r = _RADIUS
            if x < r or y < r or x+r > image.shape[1] or y+r > image.shape[0]:
                return None
            pair.append(image[y-r:y+r,x-r:x+r])
        return pair

    def adjust(self, ts, images, uv, disparity, v_offset, wrist, bias, desired,
               *, origins=None, palm=None, scout=None, scout_ts=None, roll_enabled=True):
        """Return the wrist position in the rectified left camera frame.

        images are the pair of rectified greyscale frames. For cached wrist
        crops, origins gives their top-left coordinates in each full frame.
        desired already contains the shape fit and optional prediction.
        palm contains the current 3D joints. scout is the latest pair of 2D
        landmarks, when available. scout_ts is their capture time.
        """
        dt = ts-self.last_t
        if not .002 <= dt <= .075:
            self.reset()
            dt = 1/60
        self.last_t = ts
        centers = np.rint([uv, uv-[disparity, v_offset]]).astype(int)
        z = float(wrist[2])
        self.roll.update(ts, dt, palm if roll_enabled else None, uv, scout, z/self.fx)
        ref = self.reference if scout_ts is not None else None
        if ref is not None:
            ref.observe(scout_ts, scout, palm, z)
            ref.observe_motion(dt, wrist)
        elif self.reference is not None and self.reference.centre is not None:
            self.reference.reset()
        if self.bias is None:
            self.bias = bias.copy()
        current = self._crops(images, self.centers, origins) if self.ref else None
        flow = [None, None]
        if current is not None:
            flow = [_shift(im, patch) for im,patch in zip(self.ref,current)]
        patches = self._crops(images, centers, origins)
        self.centers = centers
        self.ref = tuple(p.copy() for p in patches) if patches else None
        if self.last_out is None:
            output = desired if ref is None else ref.initial(ts, desired)
            self.state = 'init'
        else:
            duv = uv-self.last_uv
            # Wrist landmark drift alone must not trigger a fast update.
            left, right = flow
            px = z/self.fx/dt
            uv_speed = np.linalg.norm(duv)*px
            speed = uv_speed
            if left is not None:
                speed = min(speed+.015, np.linalg.norm(left)*px)
            elif right is not None:
                speed = min(speed+.02, np.linalg.norm(right)*px)
            # An apparently stationary background must not trap a fast hand.
            speed = max(speed, min(uv_speed, self.prev_uv_speed)-.12)
            self.prev_uv_speed = uv_speed
            self.weak_time = self.weak_time+dt if left is None or right is None else 0.
            disparity_speed = 0.
            if left is not None and right is not None and abs(left[1]-right[1]) < 1.6:
                disparity_speed = (left[0]-right[0])/dt
            vz = -disparity_speed*z/max(disparity,32.)
            self.velocity.append([speed, vz])
            if len(self.velocity)>4:
                self.velocity.pop(0)
            med = np.median(self.velocity,axis=0)
            # Motion in the image or persistent motion in binocular disparity
            # is enough to release the wrist. Fast swipes bypass the history.
            lateral = max(speed-.095,med[0])
            axial = abs(med[1])
            flow_speed = max(lateral,axial*.4)
            gain = float(np.clip((flow_speed-.043)/.112,0,1))
            self.state = 'moving' if gain>.5 else 'damping'
            # Registration adjusts the anatomical centre slowly. The fast path
            # follows rigid displacement, never finger flexion alone.
            self.bias += (bias-self.bias)*(1.-math.exp(-(.85+7*gain)*(1.-.90*self.roll.level)*dt))
            target = desired+self.bias-bias
            # Independent angular and range limits keep a false depth jump
            # from stealing the motion budget of a real sideways gesture.
            du = target[:2]/target[2] - self.last_out[:2]/self.last_out[2]
            dz = float(target[2]-self.last_out[2])
            xy_cap = .002 + max(0.,lateral-.010)*1.45 + gain**2*.98
            z_cap = .002 + max(0.,flow_speed-.020)*.9 + gain**2*1.25
            # Preserve slow deliberate writing when left image flow agrees
            # with the tracked wrist. At rest don't let a slow change in
            # anatomical fit keep pulling a stationary wrist across the desk.
            if left is not None and right is not None:
                if max(np.linalg.norm(left),np.linalg.norm(right)) < .08 and uv_speed < .005:
                    xy_cap = min(xy_cap,.0006)
                    z_cap = min(z_cap,.0006)
                elif .004 < uv_speed < .040 and np.linalg.norm(left-duv)*px < .005:
                    xy_cap = max(xy_cap,1.35*uv_speed)
            # Pure approach/recession has little left-image flow. Accept a
            # directionally consistent stereo delta even for very slow moves.
            signed = np.array([v[1] for v in self.velocity])
            same = (signed*dz > 0)
            axial_agrees = same.sum() >= 3 and np.median(abs(signed-med[1])) < max(.018, .45*axial)
            if axial_agrees:
                z_cap = max(z_cap, 1.9*axial)
            axial_onset = dz*vz > 0 and .65 < abs(vz*dt/dz) < 1.5 and abs(vz) > .15
            if axial_onset:
                z_cap = max(z_cap, abs(vz)*2.)
            if self.weak_time > .10:
                # Do not indefinitely hold the last depth near a clipped edge.
                z_cap = max(z_cap, min(.20, (self.weak_time-.10)*.50))
            z_cap = min(1.8, max(z_cap, self.last_z_speed*.32))
            xy_cap = min(1.8, xy_cap)
            if self.roll.level > 0:
                xy_cap, z_cap = self.roll.limit(xy_cap, z_cap, lateral, axial, axial_agrees)
                if self.roll.level > .5:
                    self.state = "rolling"
            if ref is not None:
                du, dz, xy_cap, z_cap = ref.constrain(
                    ts, self.last_out, du, dz, xy_cap, z_cap, self.roll.level, axial_agrees, axial_onset)
            self.last_z_speed = z_cap
            if self.weak_time > .10:
                self.state = "weak"
            depth = self.last_out[2] + min(dt*z_cap,max(-dt*z_cap,dz))
            ray = self.last_out[:2]/self.last_out[2]+du*min(1.,dt*xy_cap/max(np.linalg.norm(du)*z,1.e-8))
            output = np.array([ray[0]*depth,ray[1]*depth,depth])
        self.last_out = output
        self.last_uv = uv.copy()
        self.correction_mm = float(np.linalg.norm(output-desired)*1000.)
        return output
