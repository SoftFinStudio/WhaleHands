# SPDX-License-Identifier: LicenseRef-MITNC-1.0
"""Time-aligned checks for the optional Hybrid wrist stabilizer. Metres and pixels."""
import math

import numpy as np


class WristReference:
    """Check proposed translation against the last independently detected wrist.

    The fast surface tracker can slip on rotating skin. Its displacement alone
    cannot justify releasing a large accumulated position correction. A matched
    detection supplies an additional centre ray and, when consistent, a range.
    """
    def __init__(self, rig):
        p = rig.rect_intrinsics
        self.c = np.array([p['cx'], p['cy']])
        self.f = float(p['fx'])
        self.fb = self.f * rig.baseline_mm * .001
        self.w, self.h = rig.size
        self.reset()

    def reset(self):
        self.ts = self.z_ts = -1.e9
        self.centre = None
        self.z = self.measurement = None
        self.velocity = np.zeros(3)
        self.last_time = None
        self.palm_xy = None
        self.palm_v = np.zeros(2)
        self.vz = 0.
        self.range_motion = False
        self.provisional = False
        self.near_z = None
        self.near_ts = self.reach_ts = -1.e9
        self.raw_vz = 0.
        self.reach_history = []
        self.lift_ts = -1.e9
        self.lift_sign = 0.
        self.reach_sign = 0.
        self.scale_agrees = False
        self.v = np.zeros(2)
        self.edge = self.interior = self.central_single_view = False
        self.paired = False
        self.previous_wrist = None
        self.travel = np.zeros(2)
        self.step = np.zeros(2)
        self.trust = 0.
        self.rejects = 0

    def _depth(self, left, right, joints, *, near=False):
        if right is None:
            return None
        # Convert each stereo match to a wrist-depth vote by subtracting
        # its *own* offset. Do not substitute raw knuckle disparity for wrist.
        votes = []
        wrist = None
        for j in (0, 5, 9, 13, 17):
            u, v = left[j]
            x, y = right[j]
            d = u-x
            if not (14 < x < self.w-14 and 14 < y < self.h-14 and
                    14 < u < self.w-14 and 14 < v < self.h-14 and
                    self.fb/1.12 < d < self.fb/.15):
                continue
            if near:
                # A 6 px vertical residual is just 2 mm near the camera.
                # Bound the physical mismatch, not only its image size.
                if self.fb/d > .53 or abs(y-v) > min(21., .009*self.f*d/self.fb):
                    continue
            elif abs(y-v) >= 6.:
                continue
            vote = self.fb/d - (joints[j, 2]-joints[0, 2])
            if not math.isfinite(vote):
                continue
            votes.append(vote)
            if j == 0:
                wrist = vote
        if len(votes) < 3:
            return None
        votes.sort()
        med = votes[len(votes)//2]
        agree = [z for z in votes if abs(z-med) < (.015 if near else .028)]
        if len(agree) < 3:
            return None
        z = sum(agree)/len(agree)
        if not near and wrist is not None and abs(wrist-z) < .045:
            z += .33*(wrist-z)
        return z

    def observe(self, ts, scout, joints, z):
        if scout is None or ts <= self.ts or joints is None:
            return
        left, right = scout
        if left is None:
            return
        u, v = left[0]
        if not (-12 < u < self.w+12 and -12 < v < self.h+12):
            # On the right border the right camera may still see the wrist.
            if not (right is not None and self.w <= u < self.w+32
                    and 0 < right[0, 0] < self.w and 0 < v < self.h
                    and abs(right[0, 1]-v) < 5):
                return
        xy = left[0].astype(float)
        mcp = .25*(left[5]+left[9]+left[13]+left[17])
        if not (math.isfinite(mcp[0]) and math.isfinite(mcp[1])):
            return
        dt = ts-self.ts
        if self.centre is None or dt > .12:
            self.v.fill(0.)
            self.palm_v.fill(0.)
        else:
            step = xy-self.centre
            length = math.hypot(*step)*z/self.f
            if length > .045 + 1.9*dt and self.rejects == 0:
                self.rejects = 1
                return
            self.palm_v += .4*((mcp-self.palm_xy)/max(dt,.008)-self.palm_v)
            self.v += .4*(step/max(dt,.008)-self.v)
            self.v *= min(1., 1.6*self.f/(max(.16,z)*max(1.,math.hypot(*self.v))))
        self.rejects = 0
        self.ts = ts
        self.centre = xy
        self.palm_xy = mcp
        margin = min(u-self.fb/max(.18,z), self.w-u, v, self.h-v)
        self.edge = margin < 45
        self.interior = margin > .10*self.h
        self.central_single_view = margin > .17*self.h and right is None
        measured = self._depth(left, right, joints)
        self.provisional = False
        if measured is None and right is not None and self.interior:
            candidate = self._depth(left, right, joints, near=True)
            gap = ts-self.near_ts
            if (candidate is not None and self.near_z is not None and gap < .070
                    and abs(candidate-self.near_z) < .012 + .85*gap
                    and (abs(candidate-z) < .058 or (self.z is not None and
                         ts-self.z_ts < .080 and abs(candidate-self.z) < .045))):
                measured = candidate
                self.provisional = True
            self.near_z, self.near_ts = candidate, ts
        else:
            self.near_z, self.near_ts = measured, ts
        self._observe_reach(ts, left, z, measured)
        self.paired = measured is not None
        self.measurement = measured
        if measured is None:
            return
        gap = ts-self.z_ts
        if self.z is None or gap > .16:
            self.z, self.vz = measured, 0.
            self.range_motion = False
        else:
            step = measured-self.z
            limit = .012 + .95*gap
            alpha = min(.82, .32+abs(step)*16.)
            accepted = alpha*min(limit, max(-limit, step))
            # Look for a sustained range change across successive paired
            # observations, even when surface texture is weak or clipped.
            self.range_motion = (abs(self.vz) > .10 and step*self.vz > 0
                                 and .008 < abs(step) < .025+1.3*gap)
            self.z += accepted
            self.vz += .4*(accepted/max(.008,gap)-self.vz)
        self.z_ts = ts

    def _observe_reach(self, ts, left, z, measured):
        # An approach to a slanted camera can have almost no image-plane
        # translation. Compare signed range changes to both dimensions of
        # the palm, which still change during an axial movement.
        span = math.hypot(*(left[5]-left[17]))
        length = math.hypot(*(left[0]-self.palm_xy))
        hist = self.reach_history
        while hist and ts-hist[0][0] > .110:
            hist.pop(0)
        if hist and ts-hist[-1][0] > .070:
            hist.clear()
        if not hist or not self.interior:
            self.reach_ts = self.lift_ts = -1.e9
            self.scale_agrees = False
        if hist and self.interior:
            t0, z0, d0, w0, h0, u0, v0, m0 = hist[0]
            delta = z-z0
            changing = abs(delta) > .002 and ts-t0 >= .028
            lateral_m = abs(self.centre[0]-u0)*z/self.f
            if changing and lateral_m < max(.009, .85*abs(delta)):
                dw = z0*(w0/max(1.,span)-1.)
                dh = z0*(h0/max(1.,length)-1.)
                visible = min(w0,h0,span,length) > 38.
                scale_ok = visible and .28 < dw/delta < 2.5 and .28 < dh/delta < 2.5
                stereo_ok = (measured is not None and d0 is not None and
                             .35 < (measured-d0)/delta < 2.4 and abs(z-measured) < .055)
                strong = (visible and .67 < dw/delta < 1.45 and .67 < dh/delta < 1.45)
                if strong or (stereo_ok and abs(delta) > .012 and scale_ok):
                    self.reach_ts = ts
                    self.reach_sign = math.copysign(1., delta)
                    self.scale_agrees = strong
            # A changing apparent palm width can activate the roll guard on
            # a straight reach. Require sustained translation of both wrist
            # and knuckles in addition to two independent depth changes.
            if (ts-t0 > .045 and d0 is not None and measured is not None
                    and abs(delta) > .006 and abs(z-measured) < .055
                    and (measured-d0)*math.copysign(1.,delta) > .012):
                direction = math.copysign(1., delta)
                dy = direction*(self.centre[1]-v0)*z/self.f
                palm_dy = direction*(self.palm_xy[1]-m0)*z/self.f
                # Knuckles can spread away from the wrist as the hand gets
                # closer. Check their common translation as well as scale.
                expanding = direction*(span-w0) < -3. and direction*(length-h0) < -3.
                if dy > .005 and (palm_dy > .002 or (expanding and palm_dy > -.003)):
                    self.lift_ts = ts
                    self.lift_sign = direction
        hist.append((ts,z,measured,span,length,*self.centre,self.palm_xy[1]))

    def _follow_reach(self, ts, age, z, dz, z_cap, roll):
        """Permit smooth axial motion without requiring a lateral swipe."""
        if not self.interior or self.previous_wrist is None:
            return dz, z_cap
        current = self.previous_wrist[2]
        if (ts-self.reach_ts < .075 and age < .070 and roll < .32
                and (self.paired or self.scale_agrees)):
            delta = current-z
            consistent = (abs(current-self.z) < .045 if self.paired
                          else self.scale_agrees and self.central_single_view and abs(delta) < .030)
            if (consistent and delta*self.reach_sign > 0 and abs(delta) < .080
                    and self.raw_vz*self.reach_sign > .012):
                if self.paired:
                    delta += .25*(self.z+self.vz*min(.05,age+.012)-current)
                if self.scale_agrees or delta*dz > 0.:
                    dz = .75*delta+.25*dz
                    z_cap = max(z_cap, min(.85,abs(self.raw_vz)*1.55))
        # A confirmed combined lift and reach may override a false roll
        # indication, but only on the depth axis.
        if self.paired and ts-self.lift_ts < .080 and age < .065:
            blended = .50*(current+self.z+self.vz*min(.04,age+.010))
            direction = self.lift_sign
            if (direction*(blended-z) > .004 and direction*(current-z) > 0
                    and abs(current-self.z) < .055 and direction*self.raw_vz > .025):
                dz = blended-z
                z_cap = max(z_cap, min(.72,abs(self.raw_vz)*1.35+abs(dz)/.12))
        return dz, z_cap

    def observe_motion(self, dt, wrist):
        # Motion of the original 3D wrist, before the changing anatomical fit,
        # prediction and roll correction. Use angular velocity in m/s at wrist Z.
        prior = self.previous_wrist
        self.previous_wrist = wrist.copy()
        if prior is not None and dt <= .05:
            self.step = (wrist[:2] - prior[:2]*(wrist[2]/prior[2]))/dt
            self.raw_vz += min(1.,dt/.045)*((wrist[2]-prior[2])/dt-self.raw_vz)
        if prior is None or dt > .05 or math.hypot(*self.step) > 1.8:
            self.raw_vz = 0.
            self.step.fill(0.)
            self.travel.fill(0.)
            self.trust = 0.
        self.travel += min(1., dt/.035)*(self.step-self.travel)

    def initial(self, ts, desired):
        # A new slot at an image edge may be seeded on the desk. Only correct
        # it if the separate calibrated palm-depth estimates agree.
        if self.centre is None or not self.paired or self.provisional or ts-self.z_ts > .06:
            return desired
        if abs(desired[2]-self.z) <= .065:
            return desired
        ray = (self.centre-self.c)/self.f
        return np.array([ray[0]*self.z, ray[1]*self.z, self.z])

    def _follow_translation(self, velocity, dt, z, requested, err, pace, roll):
        """Blend the transverse velocity in place and return the motion weight."""
        # Keep the high-rate wrist translation. Correct the accumulated
        # offset gradually while an independent palm observation agrees.
        along = min(self.v@self.travel, self.palm_v@self.travel)*(z/self.f)/max(pace,.005)
        support = min(1.,max(0.,(along-.006)/.032))
        drive = min(1.,max(0.,(pace-.007)/.017))
        confidence = drive*(.45+.55*support)
        self.trust += min(1., dt/.033)*(confidence-self.trust)
        weight = self.trust*min(1.,max(0.,(.39-pace)/.24))
        # Yield to the absolute landmark on occlusion or tracker slip.
        weight *= max(0., min(1., (.036-err)/.019))
        # Skin moving during a turn needs stronger landmark agreement.
        weight *= 1.-roll*(1.-support**2*min(1.,pace/.18)**2)
        if self.edge:
            weight *= .35 if self.paired else 0.
        # Release the transport term quickly on a stop or reversal.
        if self.step @ self.travel <= 0:
            weight *= .12
        instant = math.hypot(*self.step)
        weight *= min(1., instant/.015, .65/max(.1,instant))
        if weight > .001:
            residue = requested*z-self.step*dt
            residue *= max(0., 1.-.006/max(.006, math.hypot(*residue)))
            correction = (velocity-self.step)*.09 + residue*13.
            limit = .011+.44*pace
            correction *= min(1.,limit/max(1.e-6, math.hypot(*correction)))
            follow = .74*self.step + .26*self.travel + correction
            velocity += (follow-velocity)*weight
        return weight

    def constrain(self, ts, last, du, dz, xy_cap, z_cap, roll, axial_agrees, axial_onset=False):
        age = ts-self.ts
        dt = min(.075, ts-self.last_time) if self.last_time is not None else 1./60
        self.last_time = ts
        if self.centre is None:
            return du, dz, xy_cap, z_cap
        if age > .090:
            self.travel.fill(0.)
            self.trust = 0.
            self.velocity.fill(0.)
            return du, dz, min(xy_cap, .035), min(z_cap, .025)
        z = last[2]
        scale = z/self.f
        vel = math.hypot(*self.v)*scale
        # Transport only the coherent part of motion since exposure. Do not
        # track the surface's own direction when rolling at a fixed pivot.
        agree = max(0., self.palm_v @ self.v)*scale/max(1., math.hypot(*self.palm_v),math.hypot(*self.v))
        moving = min(1.,max(0.,(agree-.055)/.16))
        lead = min(.050, max(0.,age))*moving
        ray = (self.centre + self.v*lead - self.c)/self.f
        requested = ray-last[:2]/z
        err = math.hypot(*requested)*z
        diff = du-requested
        mismatch = math.hypot(*diff)*z
        radius = .009 + min(.008,vel*age*.24)
        # Where the wrist and palm centre translate together, reduce the
        # allowance in the trailing direction. Keep the motion of an already
        # aligned fast tracker, including the bounded prediction.
        if moving > 0 and diff @ self.v < 0 and err > .008:
            radius *= 1.-.7*moving
        if mismatch > radius:
            du = requested + diff * (radius/mismatch)
        # Recover progressively when the landmark is well outside the normal
        # noise band. Small movements still follow the high-rate optical flow.
        catch = max(0.,err-.014)/.065
        confidence = .12 + .88*moving
        floor = min(1.7, confidence*(catch+.95*min(1.3,agree)*min(1.,max(0.,err-.007)/.014)))
        ceiling = .035+min(vel,.06+agree)*1.15+max(0.,err-.007)/.095
        # Do not manufacture a small correction during a settled pinch or
        # tilt. Require more than the landmark noise band to lift a quiet cap.
        if err < .022 and agree < .14:
            floor = 0.
        aligned = mismatch < .004 and self.paired
        if not aligned:
            xy_cap = min(1.8, max(floor,min(xy_cap,ceiling)))
        agree_z = (self.paired and age < .045 and abs(self.measurement-z-dz) < .007
                   and self.vz*dz > 0 and abs(self.vz) > .02)
        reaching = (self.paired and self.range_motion and age < .075
                    and self.vz*dz > 0 and abs(self.vz) > .14 and roll < .65)
        if self.z is not None and ts-self.z_ts < .10 and self.paired:
            ref = self.z + self.vz*min(.055, ts-self.z_ts+.014)
            delta = ref-z
            margin = .020
            if abs(dz-delta) > margin:
                dz = delta + math.copysign(margin,dz-delta)
            catch = max(0.,abs(delta)-.033)/.084*(.25+.75*max(moving,min(1.,abs(self.vz)/.28)))
            speed = abs(self.vz)
            upper = .045+speed*.98+max(0.,abs(delta)-.015)/.085
            if not axial_agrees:
                z_cap = min(z_cap,upper)
            if reaching or (agree_z and (abs(delta) > .015 or abs(self.vz) > .18)):
                catch = max(catch, min(.55,abs(self.vz)*1.55))
            z_cap = min(1.6,max(z_cap,catch))
        elif not axial_agrees:
            limit = .09 if self.edge else .22
            z_cap = min(z_cap,limit)
        # Quiet hand: stereo landmark jitter is often larger than the actual
        # movement of the wrist. Suppress it only near the existing solution.
        if agree < .15 and err < .024:
            if mismatch > .004 and vel < .14:
                xy_cap = min(xy_cap, .012 + .95*max(0., vel-.025))
            depth_moving = axial_agrees or axial_onset or reaching or (agree_z and roll < .45)
            if not depth_moving and (not self.paired or abs(self.z-z) < .055):
                z_cap = min(z_cap, .005 + .5*max(0., agree-.045))
        dz, z_cap = self._follow_reach(ts, age, z, dz, z_cap, roll)
        # Fast, corroborated translation has no extra velocity ramp. Avoid
        # treating an anchored correction as a real fast movement on release.
        # The scalar limits below are in metres per second.
        v = np.empty(3)
        v[:2] = du * min(z/dt, xy_cap/max(1e-8,math.hypot(*du)))
        v[2] = max(-z_cap, min(z_cap, dz/dt))
        pace = math.hypot(*self.travel)
        weight = self._follow_translation(v[:2], dt, z, requested, err, pace, roll)
        step = v-self.velocity
        mag = math.sqrt(step @ step)
        speed = math.sqrt(v @ v)
        # Avoid integrating momentum into a stop or reversal.
        authority = max(moving,min(1.,abs(self.vz)/.32) if self.paired else 0.)
        alpha = min(1., dt*(22.+16*min(1.,speed)+17.*authority))
        blend = min(alpha,.06+dt*(4.+9.*min(1.,speed)+8.*authority)/max(.0001,mag))
        self.velocity += step*blend
        if moving > 0 and v[:2] @ self.v > 0:
            self.velocity[:2] += step[:2]*(1.-blend)*(.95-.50*roll)*moving
        if aligned:
            self.velocity[:2] += (v[:2]-self.velocity[:2])*max(0.,1.-weight*3.)
        if axial_agrees or (agree_z and (axial_onset or abs(self.vz) > .18 or roll < .45)):
            self.velocity[2] = v[2]
        # When moving across the image, a noisy disparity can briefly agree
        # with the depth estimate. Avoid snapping to it for just one update.
        if not (axial_onset or axial_agrees) and weight > .0:
            gain_z = min(1., dt/.047 + .60*pace)
            mix = min(1., weight*2.)
            self.velocity[2] += mix*(v[2] - step[2]*(1.-gain_z) - self.velocity[2])
            z_cap = max(z_cap, abs(self.velocity[2])*.88*mix)
        if weight > .001:
            du = v[:2]*dt/z
            xy_cap = max(xy_cap, math.hypot(*v[:2]))
        if self.velocity[:2] @ du <= 0:
            self.velocity[:2] *= .18
        if self.velocity[2]*dz <= 0:
            self.velocity[2] *= .18
        # Retain a small share of continuous travel if the cap drops for
        # one update. This allowance disappears on a stop or reversal.
        xy_limit = min(xy_cap, math.hypot(*du)*z/dt) + weight*min(.10,.65*pace)
        z_limit = min(z_cap, abs(dz)/dt)
        return self.velocity[:2]*dt/z, self.velocity[2]*dt, xy_limit, z_limit
