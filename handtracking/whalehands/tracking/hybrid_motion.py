# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Time-stamped finger observations for a slower 3D pose estimator.

Only the tracking thread touches this state. Optical flow/NCC owns wrist position.
Fast observations change bone directions, never the length of the 3D chains.
All distances are in rectified left-camera metres.
"""
from __future__ import annotations

import cv2
import numpy as np

# Each row is a finger, with MCP (CMC for thumb) followed by three moving bones.
CHAINS = np.arange(1, 21).reshape(5, 4)
ROOTS = CHAINS[:, 0]
PALM = [0, 5, 9, 13, 17]


def norm(x):
    return np.sqrt(np.sum(x*x, axis=-1, keepdims=True))


def unit(x):
    return x / np.maximum(norm(x), 1.e-8)


class FingerMotion:
    def __init__(self, rig, prediction_ms=12.0):
        p = rig.rect_intrinsics
        self.c = np.array([p['cx'], p['cy']])
        self.f = np.array([p['fx'], p['fy']])
        self.bounds = np.array(rig.size)
        self.fb = self.f[0] * rig.baseline_mm * 0.001
        self.enabled = True
        self.horizon = float(np.clip(prediction_ms, 0, 20)) / 1000
        self.reset()

    def reset(self):
        self.ts = self.last_fit = -1.e9
        self.target = None
        self.turn = np.zeros(3)
        self.prev_wrist = None
        self.prev_step = None
        self.last_output_ts = -1.e9
        self.weight = 0.
        self.predicted_mm = 0.
        self.stereo_points = 0
        self.strength = np.zeros((5, 1, 1))

    def observe(self, ts, left, right, relative_z, wrist_at_capture, prior_joints):
        """Convert one matched observation into relative 3D directions at its capture time."""
        if ts <= self.ts or relative_z is None or wrist_at_capture is None or prior_joints is None:
            return
        if not all(np.isfinite(x).all() for x in (left, relative_z, prior_joints, wrist_at_capture)):
            return
        if not 0.14 < wrist_at_capture[2] < 1.2:
            return

        # The crop's relative Z is a weak cue only. Off-axis, compensate for
        # perspective and bound disagreement with the registered 3D prior.
        rays = (left-self.c)/self.f
        ray = rays[PALM].mean(axis=0)
        xy = (rays-rays[0])*wrist_at_capture[2]
        dz = (relative_z-relative_z[0])*self.bounds[0]*wrist_at_capture[2]/self.f[0]
        dz = (dz-xy@ray)/(1+ray@ray)
        prior = prior_joints[:, 2]-prior_joints[0, 2]
        z = wrist_at_capture[2] + prior + .32*np.clip(dz-prior, -.045, .045)
        if z.min() < 0.085:
            return
        q = np.zeros(21)
        if right is not None and np.isfinite(right).all():
            d = left[:, 0]-right[:, 0]
            dy = np.abs(left[:, 1]-right[:, 1])
            valid = ((d > self.fb/1.15) & (d < self.fb/.14) & (dy < 5) &
                     (right > 18).all(axis=1) & (right < self.bounds-18).all(axis=1))
            stereo_z = self.fb/np.maximum(d, 1)
            good = valid[PALM] & (np.abs(stereo_z[PALM]-z[PALM]) < .045)
            if good.sum() >= 3:
                # Common Z error belongs to the wrist tracker. Only use coherent
                # differential depth, with bounded influence on individual tips.
                diff = stereo_z-z
                diff -= np.median(diff[PALM][good])
                q = valid * np.clip(1-np.abs(diff)/.032, 0, 1)/(1+(dy/2.5)**2)
                z += .55*q*diff

        pts = np.column_stack((rays*z[:, None], z))
        bones = np.diff(pts[CHAINS], axis=1)
        lens = norm(bones)[:, :, 0]
        ref = norm(np.diff(prior_joints[CHAINS], axis=1))[:, :, 0]
        if not np.isfinite(lens).all():
            return
        error = np.abs(lens-ref)/np.maximum(ref,.012)
        quality = np.clip(1.25-.7*error.mean(axis=1)-.45*error.max(axis=1), 0, 1)
        margin = np.minimum(left, self.bounds-left)[CHAINS].min(axis=(1, 2))
        quality *= np.clip((margin-3)/23, 0, 1)
        quality *= (lens.min(axis=1)>.005) & (lens.max(axis=1)<.075)
        if not np.any(quality):
            return
        # Small rigid palm correction from MCP rays relative to the observed
        # wrist. Solve only the rotation supported by the image, regularising
        # the unobservable axis. Never translate towards an old detection.
        idx = PALM[1:]
        v = prior_joints[idx]-prior_joints[0]
        x,y,z0 = v.T
        u,w = rays[idx].T
        rx = np.column_stack((-u*y, z0+u*x, -y))
        ry = np.column_stack((-z0-w*y, w*x, x))
        a = np.vstack([rx,ry])
        err = (rays[idx]-rays[0])*wrist_at_capture[2] + rays[idx]*z0[:,None] - v[:,:2]
        robust = np.minimum(.012/np.maximum(norm(err), 1.e-6), 1.)
        wa = a*np.tile(robust, (2,1))
        turn = np.linalg.solve(a.T@wa+.004*np.eye(3), wa.T@err.T.reshape(-1))
        turn *= min(1., .145/max(np.linalg.norm(turn), 1.e-6))
        if np.median(norm(err)) > .045 or margin[1:].min() < 5:
            turn.fill(0.)
        self.turn += .42*(turn-self.turn)
        self.stereo_points = int((q > .2).sum())
        dirs = unit(bones)
        gap = ts-self.ts
        if self.target is None or gap > .10:
            self.target = dirs
            self.strength.fill(0.)
            self.turn.fill(0.)
        else:
            # Reject isolated impossible turns. A fast genuine curl moves several
            # joints together. Smooth small residuals more than intentional motion.
            delta = norm(dirs-self.target)
            quality *= np.where((delta.max(axis=1)[:, 0] > 1.75) &
                                (gap < .035), .08, 1.)
            alpha = np.clip(.13 + 2.2*np.maximum(delta-.04, 0), .13, .93)
            alpha *= quality[:, None, None]
            self.target = unit(self.target + alpha*(dirs-self.target))
        confidence = (.61+.20*q[CHAINS[:, 1:]].mean(axis=1))*quality
        self.strength += .27*(confidence[:, None, None]-self.strength)
        self.ts = ts

    def apply(self, pts, ts, wrist, reliable, desk_o=None, desk_n=None):
        """Rebuild fingers at the current wrist. Never extrapolate the pinch aperture."""
        out = pts.copy()
        age = ts-self.ts
        self.weight = 0.
        if self.enabled and self.target is not None and 0 <= age < .105:
            fade = np.clip((.105-age)/.067, 0, 1)
            rotation = cv2.Rodrigues(self.turn*(.75*fade))[0]
            pts = (pts-pts[0]) @ rotation.T + pts[0]
            out = pts.copy()
            chain = np.diff(pts[CHAINS], axis=1)
            directions = unit(chain)
            # Avoid blending opposing unit vectors to a degenerate bone.
            agreement = np.sum(directions*self.target, axis=2, keepdims=True)
            w = self.strength*fade
            w = w*np.clip((agreement+.82)/.55, 0., 1.)
            self.weight = float(w.mean())
            blended = unit(directions+w*(self.target-directions))*norm(chain)
            out[CHAINS[:, 1:]] = pts[ROOTS, None, :]+np.cumsum(blended, axis=1)

        # Predict only coherent rigid translation. Require two consecutive valid
        # steps, suppress reversals, and remove normal lead on approach to the desk.
        lead = np.zeros(3)
        dt = ts-self.last_output_ts
        velocity = None
        if reliable and self.prev_wrist is not None and .004 <= dt <= .043:
            velocity = (wrist-self.prev_wrist)/dt
            speed = np.linalg.norm(velocity)
            if speed > 1.9:
                velocity = None
            elif self.prev_step is not None and speed > .08 and 0 <= age < .06:
                prev_speed = np.linalg.norm(self.prev_step)
                cosine = (velocity@self.prev_step)/max(speed*prev_speed, 1.e-8)
                gain = np.clip((cosine-.50)*2, 0, 1)*np.clip((speed-.08)/.20, 0, 1)
                lead = velocity * (gain*min(self.horizon, .009/speed))
                if desk_o is not None and desk_n is not None:
                    clearance = np.min((out-desk_o)@desk_n)
                    lead -= (lead@desk_n)*desk_n*np.clip((.035-clearance)/.025, 0, 1)
        self.prev_wrist = wrist.copy() if reliable else None
        self.prev_step = velocity
        self.last_output_ts = ts
        self.predicted_mm = float(np.linalg.norm(lead)*1000)
        return out+lead
