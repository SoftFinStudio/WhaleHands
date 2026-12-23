// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using static ArPet.DeskArt;
namespace ArPet {
    // Physical contacts are driven towards the visible fingertips, never the reverse.
    // The pinch state belongs to this hand only, even when two hands overlap.
    public sealed class PlayHand {
        readonly StarDesk desk;
        readonly int[] joints={4,8,12,16,20,0,5,9,17,3,7,11,15,19};
        readonly SphereCollider[] pads;
        readonly Rigidbody[] bodies;
        readonly Vector3[] targets;
        readonly Transform[] debug;
        readonly Transform cue,intent;
        Vector3 grip,localPoint,settlePoint;
        Quaternion palm,localRotation;
        float missing,warmup,restore;
        bool armed,valid,pressed;
        Toy pending;
        Vector3 palmToGrip,lastBase,recentLocal,wrist;
        float opening,blocked,recentTime,lateTime;
        bool closing;
        float lastOpenGap,closingGap;
        Vector3 closingPoint;
        Grasp recentKind;
        int openSamples;
        double lastSample;
        Pickup recent;
        bool followPalm;
        Journey.TurnGrip turnGrip;
        Toy endContact;
        float endTime;
        bool shieldSpring;
        readonly MittenGrip mitten=new();
        internal readonly GripMotion Motion=new GripMotion();
        internal Toy Held {get; private set;}
        internal bool Present=>valid&&warmup>.035f;
        internal bool Squeezed=>Present&&measured.Closed;

        internal Vector3 Wrist=>wrist;
        internal Vector3 Pad(int index)=>targets[index];
        internal Vector3 Pinch=>(targets[0]+targets[1])*.5f;
        float indexGap,middleGap;
        FingerGrip measured,heldShape,before,last;
        internal string GripStatus {
            get{
                if(!valid)return Held!=null?"短暂遮挡 · 保持抓取":"未检测到手";
                string gesture=measured.Relaxed?"张手":measured.Closed?measured.Kind switch {
                    Grasp.Tripod=>"三指",Grasp.Middle=>"拇指和中指",Grasp.Wrap=>"握拳",_=>"拇指和食指"
                }:"半开";
                string state=Held!=null?(opening>0?"正在松开":"已拿住"):
                    !armed?"先张开手":cue.gameObject.activeSelf?"可以拿起":"靠近物体";
                return $"{gesture} · {state}     拇食 {indexGap:F0}   拇中 {middleGap:F0} mm";
            }
        }
        public PlayHand(StarDesk owner,string label){
            desk=owner;
            int n=joints.Length;
            pads=new SphereCollider[n]; bodies=new Rigidbody[n];targets=new Vector3[n];debug=new Transform[n];
            var root=Node(owner.transform,label+" contacts");
            var debugDye=Paint("17CFEC",0,6);
            for(int i=0;i<n;i++){
                var a=Node(root,"Pad "+i);
                a.gameObject.layer=28;
                var rb=bodies[i]=a.gameObject.AddComponent<Rigidbody>();
                rb.useGravity=false;rb.mass=i<5?.021f:.032f;
                rb.constraints=RigidbodyConstraints.FreezeRotation;rb.maxDepenetrationVelocity=.36f;
                rb.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
                var c=pads[i]=a.gameObject.AddComponent<SphereCollider>();
                c.radius=i<5?.007f:i==5?.023f:i<9?.015f:.008f;
                c.contactOffset=.0007f;c.enabled=false;rb.isKinematic=false;
                debug[i]=Ell(a,0,0,0,c.radius*2100,c.radius*2100,c.radius*2100,debugDye);
                debug[i].gameObject.SetActive(false);
            }
            intent=Ell(root,0,0,0,15,15,15,Paint("FF4968",0,6)); intent.gameObject.SetActive(false);
            cue=Star(root,0,0,0,6,Paint("FFE444",0,6));cue.gameObject.SetActive(false);
        }
        internal void ShowDebug(bool enabled){
            for(int i=0;i<pads.Length;i++)debug[i].gameObject.SetActive(enabled&&valid);
            intent.gameObject.SetActive(enabled&&valid);
        }
        void ContactWith(Toy t,bool allow){
            if(allow&&Afternoon&&desk.Trip.IsCoil(t)&&desk.Trip.InHands)allow=false;
            foreach(var pad in pads)foreach(var c in t.Cols)Physics.IgnoreCollision(c,pad,!allow);
        }
        void Restore(){
            if(pending!=null){ContactWith(pending,true);pending=null;}
        }
        void StopPads(){
            endContact=null;endTime=0;shieldSpring=false;
            for(int i=0;i<pads.Length;i++){
                pads[i].enabled=false;bodies[i].linearVelocity=Vector3.zero;
            }
            cue.gameObject.SetActive(false);ShowDebug(false);
            valid=false;warmup=0;armed=false;pressed=false;closing=false;lateTime=lastOpenGap=0;
            measured=default;
        }
        internal void Missing(float dt){
            missing+=dt;
            if(valid){
                mitten.Reset();StopPads();opening=0;openSamples=0;recentTime=0;
                before=last=default;
                if(Held!=null)Held.ClearTravel();
            }
            if(Held!=null&&missing>.29f)Drop(false);
        }
        internal void Reset(){
            Drop(false);Restore();StopPads();missing=0;recentTime=0;Motion.Clear();
        }
        // This score is invariant under palm rotation. Require a real palm
        // span so a collapsed or missing skeleton cannot initiate a fist.
        internal static float Curl(Vector3[] p){
            float span=Vector3.Distance(p[0],p[9]);
            if(!(span>.052f&&span<.135f)||Vector3.Distance(p[5],p[17])<.031f)return 0;
            float pooled=0;
            for(int i=12;i<=20;i+=4)pooled+=Vector3.Distance(p[i],p[0])/span;
            float three=Mathf.InverseLerp(1.42f,1.015f,pooled/3);
            float index=Mathf.InverseLerp(1.68f,1.21f,Vector3.Distance(p[8],p[0])/span);
            return Mathf.Min(three,index);
        }
        static Vector3 HandBase(Vector3[] pts)=>(pts[0]+pts[5]+pts[9]+pts[17])*.25f;

        static readonly Grasp[] Pairs={Grasp.Index,Grasp.Middle};
        static bool TouchesBoth(Toy toy,Vector3[] pts,Grasp kind){
            Vector3 thumb=pts[4],other=FingerGrip.Opposing(pts,kind);
            bool a=false,b=false;
            foreach(var col in toy.Cols){
                a|=(col.ClosestPoint(thumb)-thumb).sqrMagnitude<.014f*.014f;
                b|=(col.ClosestPoint(other)-other).sqrMagnitude<.014f*.014f;
                if(a&&b)return true;
            }
            return false;
        }

        void Grab(Pickup site,Vector3 handBase,Grasp kind,Vector3[] pts){
            var t=site.Toy;
            if(t==null||t.Owner!=null||(desk.Trip!=null&&!desk.Trip.Pickable(t)))return;
            Restore();
            desk.Trip?.BeforeGrab(t);
            endTime=0;endContact=null;
            turnGrip=Afternoon&&desk.Trip.IsCoil(t)?desk.Trip.TakeTurns(t,site.Touch):default;
            Held=t;t.Owner=this;
            grip=site.Point;
            localPoint=Quaternion.Inverse(t.Body.rotation)*(grip-t.Body.position);
            Quaternion pickup=site.Style==HoldStyle.BubbleWand
                ?WandGrip.AtPickup(desk.Cam.transform,desk.Players[0]==this):t.Body.rotation;
            // Present a plucked flower just beyond the pinching fingers.
            // Capture the offset once, then leave yaw and roll to the wrist.
            if(site.Style==HoldStyle.Dandelion)
                pickup=Quaternion.Euler(4,0,desk.Players[0]==this?-23:23);
            localRotation=Quaternion.Inverse(palm)*pickup;
            palmToGrip=Quaternion.Inverse(palm)*(grip-handBase);
            followPalm=kind==Grasp.Wrap;
            before=last=heldShape=measured;
            opening=blocked=0;openSamples=0;
            Motion.Bind(site,handBase,desk.Players[0]==this,kind,pts);
            // Let the contact on the object settle into the pinch, so the
            // wrist doesn't have to chase an offset picked up near the edge.
            settlePoint=site.Style==HoldStyle.BubbleWand?WandGrip.Socket:localPoint;
            if(site.Style==HoldStyle.Dandelion)settlePoint=GripMotion.StemSocket;
            if(site.Style==HoldStyle.Gel&&Motion.Precision)settlePoint=Vector3.zero;
            if(site.Style==HoldStyle.Mitten){
                mitten.Reset();
                mitten.Place(pts,desk.Players[0]==this,palm);
                settlePoint=MittenGrip.Socket;
                grip=mitten.Centre;
            }
            if(Motion.Precision&&desk.Trip==null)settlePoint+=Quaternion.Inverse(t.Body.rotation)*
                Vector3.ClampMagnitude(Motion.ContactCentre-grip,.016f);
            t.Begin();ContactWith(t,false);
            cue.gameObject.SetActive(false);
            DeskSound.PlayClick(1.12f);
        }

        bool Afternoon=>desk.Trip!=null&&desk.Trip.Page==0;

        void CheckRelease(FingerGrip fingers,bool fresh,float dt,Vector3[] pts){
            // Keep the tight part of each grasp as a reference. Updating it
            // through the opening itself would erase a gradual release.
            bool spreading=fresh&&fingers.Spreading(before,last);
            if(fresh){
                before=last;last=fingers;
                if(fingers.Tightens(heldShape))heldShape=fingers;
            }
            if(!fingers.OpensFrom(heldShape,out bool clear)){
                opening=0;openSamples=0;
                return;
            }
            if(openSamples==0){
                Held.SaveThrow();
                // On a swing the preceding packet can already show opening.
                // Do not wait for another frame after that motion is confirmed.
                if(spreading&&Held.ThrowSpeed>=.48f){Drop(true);return;}
            }
            opening+=dt;
            if(fresh)openSamples++;
            // During a lift the raw fingertips can separate for two packets
            // even while the tracked pads still form a tight pinch. Confirm
            // only this ambiguous case once more. Never wait on the posed mesh.
            bool uncertain=Afternoon&&Motion.Precision&&!clear&&!fingers.Relaxed&&!spreading&&
                (pts[4]-FingerGrip.Opposing(pts,Motion.Fingers)).sqrMagnitude<.033f*.033f;
            if(openSamples>=(uncertain?3:2)&&(clear||opening>=.025f))Drop(true);
        }

        void CatchEnd(Vector3[] pts,Vector3 point,FingerGrip fingers,float dt,ref Pickup site){
            var free=desk.Trip.FreeEnd;
            endTime-=dt;
            if(!free||!armed||closing||!desk.Trip.AtEnd(free,point))return;
            bool wrap=fingers.Kind==Grasp.Wrap;
            bool across=desk.Trip.StraddlesEnd(free,pts,fingers.Kind);
            if(across&&!fingers.Closed){
                endContact=free;endTime=.105f;
            }
            bool deliberate=fingers.Closed&&lastOpenGap-fingers.Gap>.012f&&endTime>0&&endContact==free;
            if(!across&&!deliberate)return;
            if(site.Toy==free&&!wrap)return;
            site=new Pickup{Toy=free,Point=point,Touch=point,Wrap=wrap};
        }

        internal void Sample(Vector3[] pts,Quaternion rot,float pinch,bool unreliable,float dt,
                             Vector3[] raw=null,double stamp=0){
            if(unreliable){Missing(dt);return;}
            bool fresh=stamp<=0||stamp!=lastSample;
            if(fresh)lastSample=stamp;
            var fingers=new FingerGrip(raw??pts,pinch,measured.RestingMiddle,Held==null&&!armed&&!closing);
            measured=fingers;
            if(desk.DebugHands){
                var sensed=raw??pts;
                indexGap=1000*Vector3.Distance(sensed[4],sensed[8]);
                middleGap=1000*Vector3.Distance(sensed[4],sensed[12]);
            }
            var kind=fingers.Kind;
            Vector3 point=FingerGrip.Centre(pts,kind);
            Vector3 handBase=HandBase(pts);
            if((valid||Held!=null)&&(handBase-lastBase).sqrMagnitude>.14f*.14f){
                Drop(false);StopPads();
            }
            lastBase=handBase;wrist=pts[0];
            palm=rot;missing=0;
            float curl=fingers.Curl;
            if(Held==null)grip=point;
            else if(Motion.Style==HoldStyle.Mitten){
                mitten.Place(pts,desk.Players[0]==this,palm);
                grip=mitten.Centre;
            }else if((Motion.Style==HoldStyle.BubbleWand||Motion.Style==HoldStyle.Dandelion||Motion.Style==HoldStyle.Gel)&&Motion.Precision){
                // Follow the tracked pinch even if the fingers bend independently
                // of the wrist. Keep the last offset during a wrap or release.
                if(fingers.Closed&&kind!=Grasp.Wrap){
                    Motion.UpdateFingers(kind);
                    grip=Motion.OppositionPoint(pts);
                    palmToGrip=Quaternion.Inverse(palm)*(grip-handBase);
                }else grip=handBase+palm*palmToGrip;
            }else{
                Vector3 fixedPoint=handBase+palm*palmToGrip;
                // Switching from pinch to a wrap must not slide a held item.
                if(kind==Grasp.Wrap)followPalm=true;
                if(fingers.Closed&&kind!=Grasp.Wrap)Motion.UpdateFingers(kind);
                Vector3 pad=Motion.OppositionPoint(pts);
                grip=fixedPoint+(followPalm?Vector3.zero:Vector3.ClampMagnitude(pad-fixedPoint,.010f));
            }
            for(int i=0;i<pads.Length;i++){
                Vector3 p=pts[joints[i]];
                if(i==5)p=(pts[0]+pts[9])*.5f;
                p.y=Mathf.Max(p.y,pads[i].radius+.0002f);
                targets[i]=p;
                if(!valid)bodies[i].position=p;
            }
            valid=true;warmup+=dt;
            intent.position=grip;
            // After a dropout only the pads and new pickups need warmup.
            bool carrying=Held!=null;
            if(carrying&&Motion.Style==HoldStyle.Mitten){
                if(fresh&&mitten.Read(raw??pts,this,desk.Trip))Drop(false);
            }else if(carrying)CheckRelease(fingers,fresh,dt,pts);
            // Remember an open hand seen during startup, but wait until
            // the contact pads have settled before allowing any pickup.
            if(!carrying&&(warmup>=.035f||Afternoon)&&fingers.Open&&!fingers.Closed){
                armed=true;closing=false;lateTime=0;
                lastOpenGap=Mathf.Max(lastOpenGap-dt*.024f,fingers.Gap);
            }
            if(warmup<.035f)return;
            if(!pads[0].enabled){
                foreach(var c in pads)c.enabled=true;
                if(Afternoon)shieldSpring=!desk.Trip.InHands;
                if(Held!=null)ContactWith(Held,false);
                if(pending!=null)ContactWith(pending,false);
                ShowDebug(desk.DebugHands);
            }
            if(carrying){pressed=false;return;}
            pressed=!fingers.Closed&&pinch<.49f&&curl<.4f&&desk.KeyContact(pts[8],pressed);
            bool wrapping=kind==Grasp.Wrap;
            var site=desk.FindSite(point,wrapping);
            if(Afternoon)CatchEnd(pts,point,fingers,dt,ref site);
            if(Afternoon&&wrapping&&armed&&site.Toy==null&&desk.Trip.AroundTurns(pts,point,out var wrapped))
                site=wrapped;
            if(kind==Grasp.Tripod){
                // An extra finger may rest beside the same rim. Prefer the
                // tripod centre, but allow either real contact to reach it.
                foreach(Grasp pair in Pairs){
                    var hit=desk.FindSite(FingerGrip.Centre(pts,pair));
                    if(hit.Toy!=null&&hit.Distance+.005f<site.Distance)site=hit;
                }
            }
            if(curl>.43f&&!wrapping&&site.Toy==null){
                var inside=desk.FindSite(FingerGrip.Centre(pts,Grasp.Wrap),true);
                if(inside.Toy!=null&&curl>=.64f){site=inside;kind=Grasp.Wrap;}
            }
            // Keep a short approach history in both directions: finger
            // shapes can arrive just before or just after translated pads.
            bool coil=desk.Trip!=null&&desk.Trip.IsCoil(site.Toy);
            if(coil){
                recentTime=0;
                // A light spring can roll as the open pads touch it. Only
                // remember direct contact with a free, compressed spring.
                if(armed&&!closing&&!wrapping&&site.Distance<.009f&&desk.Trip.Packed(site.Toy)){
                    recent=site;recentTime=.060f;recentLocal=site.Toy.Body.position;
                }
            }else if(armed&&site.Toy!=null){
                recent=site;recentTime=.095f;recentKind=kind;
                recentLocal=site.Toy.transform.InverseTransformPoint(site.Touch);
            }else recentTime-=dt;
            cue.gameObject.SetActive(armed&&site.Toy!=null);
            if(site.Toy!=null)cue.position=site.Touch+V(0,10,0);
            if(!armed)return;
            // A wider pinch is meaningful only if both pads straddle a real
            // surface. Hovering over the hole or sliding one finger won't do.
            // The pads can still be on the released toy while the grip pose
            // unwinds. Require a new squeeze before accepting another wide grab.
            if(pending!=null&&site.Toy==pending)lastOpenGap=fingers.Gap;
            bool wide=false;
            if(!fingers.Closed&&!fingers.IndexReady&&(!Afternoon||!fingers.Open)&&fingers.CloseEnough&&
               lastOpenGap-fingers.Gap>.007f&&site.Toy!=null){
                // The spring's solid collision sphere fills the hole. Use the
                // real wire distance here too, with less tolerance than a pinch.
                wide=coil?site.Distance<.006f&&lastOpenGap-fingers.Gap>.012f&&
                    (pts[4]-FingerGrip.Opposing(pts,kind)).sqrMagnitude<.052f*.052f:
                    site.Distance<(Afternoon?.015f:.009f)&&TouchesBoth(site.Toy,pts,kind);
            }
            if(!fingers.Closed&&!wide){
                if(closing&&(lateTime-=dt)<=0)armed=false;
                return;
            }
            // A moving end may arrive just after the first part of a
            // squeeze. Require a NEW measurement tightening at the same
            // edge. A stationary closed hand cannot catch a passing coil.
            if(coil&&closing){
                bool nearStart=(site.Touch-closingPoint).sqrMagnitude<.016f*.016f;
                if(!nearStart||lateTime<.045f||closingGap<.026f){
                    armed=closing=false;recentTime=0;return;
                }
                if(!fresh||closingGap-fingers.Gap<.007f||site.Distance>=.007f){
                    lateTime-=dt;return;
                }
            }
            bool justClosed=!closing;
            if(justClosed){
                closing=true;lateTime=.085f;
                closingGap=fingers.Gap;closingPoint=point;
            }
            if(site.Toy==null&&recentTime>0&&recent.Toy!=null&&recent.Toy.Owner==null){
                if(Afternoon&&desk.Trip.IsCoil(recent.Toy)){
                    var t=recent.Toy;
                    if(justClosed&&desk.Trip.Packed(t)&&
                       (point-recent.Touch).sqrMagnitude<.016f*.016f&&
                       (t.Body.position-recentLocal).sqrMagnitude<.024f*.024f&&
                       desk.Trip.CoilTouch(t,point,wrapping,out var wire,out var gap,true)){
                        site=recent;site.Point=point;site.Touch=wire;site.Distance=gap;
                    }
                }else{
                    var q=recent.Toy.transform.TransformPoint(recentLocal);
                    if(Vector3.Distance(q,point)<.037f&&(recentKind==kind||!wrapping)){
                        site=recent;site.Point=point;site.Touch=q;
                    }
                }
            }
            if(site.Toy!=null)Grab(site,handBase,kind,pts);
            if(Held!=null||(lateTime-=dt)<=0){recentTime=0;armed=false;closing=false;lastOpenGap=0;}
        }
        void Drop(bool toss){
            if(Held==null)return;
            Restore();pending=Held;restore=.115f;
            recentTime=lateTime=lastOpenGap=0;closing=false;
            if(toss)Motion.Release(Held.ThrowSpeed>.42f);else Motion.Clear();
            Held.Owner=null;Held.LetGo(toss);Held=null;armed=false;openSamples=0;opening=0;
        }
        internal void Step(float dt){
            if(pending!=null&&(restore-=dt)<=0)Restore();
            if(valid&&pads[0].enabled){
                // The rolling spheres fill the empty bore. During a hand-off
                // they must not kick the free end away from approaching pads.
                if(Afternoon&&shieldSpring!=desk.Trip.InHands){
                    shieldSpring=desk.Trip.InHands;
                    ContactWith(desk.Trip.endA,!shieldSpring&&pending!=desk.Trip.endA);
                    ContactWith(desk.Trip.endB,!shieldSpring&&pending!=desk.Trip.endB);
                }
                for(int i=0;i<pads.Length;i++){
                    var rb=bodies[i];
                    Vector3 d=targets[i]-rb.position;
                    if(d.sqrMagnitude>.075f*.075f){
                        // Only recover a blocked pad when there is empty space.
                        if(!Physics.CheckSphere(targets[i],pads[i].radius*.96f,1,QueryTriggerInteraction.Ignore)){
                            rb.position=targets[i];rb.linearVelocity=Vector3.zero;continue;
                        }
                    }
                    rb.linearVelocity=Vector3.ClampMagnitude(d*(.80f/dt),1.65f);
                }
            }
            if(Held==null)return;
            var body=Held.Body;
            if(!valid){body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;return;}
            bool wand=Motion.Style==HoldStyle.BubbleWand||Motion.Style==HoldStyle.Dandelion;
            bool snap=Motion.Style==HoldStyle.Mitten||wand;
            if(turnGrip.Active)settlePoint=desk.Trip.FollowTurn(Held,ref turnGrip,dt);
            localPoint=Vector3.MoveTowards(localPoint,settlePoint,(turnGrip.Active?1.5f:snap?1.2f:Motion.Style==HoldStyle.Gel?.56f:.23f)*dt);
            float separation=Vector3.Distance(grip,body.position+body.rotation*localPoint);
            blocked=separation>.112f?blocked+dt:0;
            if(separation>(snap?.25f:.185f)||blocked>(snap?.32f:.105f)){Drop(false);return;}
            Held.Record(dt,wrist);
            Quaternion desired=Motion.Style==HoldStyle.Mitten?mitten.Rotation:palm*localRotation;
            Quaternion aim=Quaternion.RotateTowards(body.rotation,desired,(wand?1070:snap?1250:560)*dt);
            Quaternion error=aim*Quaternion.Inverse(body.rotation);
            if(error.w<0)error=new Quaternion(-error.x,-error.y,-error.z,-error.w);
            error.ToAngleAxis(out float degrees,out Vector3 axis);
            body.angularVelocity=degrees>.08f?axis*(degrees*Mathf.Deg2Rad*.74f/dt):Vector3.zero;
            Vector3 target=grip-aim*localPoint;
            body.linearVelocity=Vector3.ClampMagnitude((target-body.position)*(.84f/dt),2.8f);
        }
    }
}
