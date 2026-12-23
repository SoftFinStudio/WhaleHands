// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using Receiver = global::WhaleHands.WhaleHandsReceiver;
using SourceHand = global::WhaleHands.TrackedHand;

namespace ArPet.Whale
{
    [DisallowMultipleComponent]
    public sealed class WhaleHands : MonoBehaviour
    {
        sealed class Hand
        {
            public readonly Vector3[] raw = new Vector3[21];
            public readonly Vector3[] scene = new Vector3[21];
            public Vector2 point;
            public Vector3 rest;
            public bool tracked, closed, armed;
            public double packet;
            public float missing,loss;
            public bool visible,holdingPet,rejoining;
            public Vector3 contact,palm;
            public void Loss(float value) => loss = Mathf.Clamp01(value);
            public FingerGrip previous, last, tight;
            int closing, opening;
            public bool Opening => closed && opening > 0;
            public Grasp kind;

            public void Reset()
            {
                tracked = closed = armed = holdingPet = rejoining = false;
                previous = last = tight = default;
                closing = opening = 0;
                packet = -1;
                kind = Grasp.Index;
            }

            // An open hand before an occlusion cannot authorize a new grab
            // afterwards. Existing grips keep their release hysteresis.
            public void Disarm()
            {
                if (closed) return;
                armed = false;
                closing = 0;
            }

            // Evaluate a gesture once per camera sample, even at a higher render rate.
            // Opening for a frame during a held command must not send it by accident.
            public void Gesture(double stamp, float strength)
            {
                if (packet == stamp) return;
                packet = stamp;
                var fingers = new FingerGrip(raw, strength, last.RestingMiddle, !closed && !armed);
                if (!closed)
                {
                    if (fingers.Open && !fingers.Closed) armed = true;
                    // A loose curl can carry a toy but should not open the microphone.
                    // Require thumb/index opposition on two independent packets.
                    bool pinch = Vector3.Distance(raw[4], raw[8]) < .031f;
                    closing = armed && fingers.Closed && pinch ? closing + 1 : 0;
                    if (closing >= 2)
                    {
                        closed = true;
                        armed = false;
                        closing = 0;
                        tight = fingers;
                        kind = fingers.Kind;
                    }
                }
                else
                {
                    if (fingers.Tightens(tight)) tight = fingers;
                    if (fingers.OpensFrom(tight, out bool clear))
                    {
                        int count = clear || fingers.Spreading(previous, last) ? 2 : 3;
                        if (++opening >= count)
                        {
                            closed = false;
                            armed = true;
                            opening = 0;
                        }
                    }
                    else opening = 0;
                }
                previous = last;
                last = fingers;
            }
        }

        public const float Stay=3f;
        const float Fade=.32f;
        internal const float RejoinLimit=1.52f;
        // A solver may identify a hand at the opposite edge of the desk
        // after occlusion. A fixed 105 ms interpolation used to cover even
        // that distance. Rejoin the *presentation* at a bounded speed. No
        // gesture, menu click, bat, pinch or mic sample while traversing.
        static Vector3 Present(Hand h,Vector3 target,float dt){
            if(h.visible&&h.missing>0)h.rejoining=true;
            h.visible=true;
            h.missing=0;
            if(h.rejoining){
                float gap=Vector3.Distance(target,h.contact);
                float limit=RejoinLimit*Mathf.Clamp(dt,0,.055f);
                if(gap>limit){
                    h.tracked=false;
                    h.Loss(.20f+.62f*Mathf.SmoothStep(0,1,(gap-.075f)/.19f));
                    return Vector3.MoveTowards(h.contact,target,limit);
                }
                h.rejoining=false;
            }
            h.Loss(0);h.tracked=true;
            return target;
        }
        readonly Hand[] hands = { new Hand(), new Hand() };
        Receiver receiver;
        double lastReceived = -1;
        Camera view;

        // The visible desk polygon extends far under the camera. Its centroid
        // is not where the player rests their hands. Keep this origin local to
        // the study, never feed it back into the physical desk or the solver.
        const string ReachKey="WhaleHands.Source.Reach.";
        static readonly Vector3 DefaultOrigin=Vector3.zero;
        Vector3 origin=DefaultOrigin;
        readonly Vector3[] samples=new Vector3[72];
        int count,mask;
        double until,latest;
        public bool Calibrating=>until>0;
        string result;
        public string Calibrate(bool reset)
        {
            result=null;
            if(reset){
                until=0;
                origin=DefaultOrigin;
                Travel = Vector3.one;
                PlayerPrefs.DeleteKey(ReachKey+"x");PlayerPrefs.DeleteKey(ReachKey+"y");PlayerPrefs.DeleteKey(ReachKey+"z");
                PlayerPrefs.Save();
                return "已恢复手位与一比一速度";
            }
            count=mask=0;latest=-1;until=Time.unscaledTimeAsDouble+1.65;
            return "双手低放在桌面中央，稍停一下";
        }
        public string ReadResult(){
            var message=result;result=null;return message;
        }
        void SampleOrigin(double now)
        {
            if(!Calibrating||now<until-.65)return;
            int seen=(hands[0].tracked?1:0)|(hands[1].tracked?2:0);
            double current=System.Math.Max(hands[0].packet,hands[1].packet);
            if(seen!=0&&current!=latest&&count<samples.Length){
                latest=current;
                // Prefer two hands. Never mix one-handed and two-handed origins.
                if(seen==3&&mask!=3){mask=3;count=0;}
                if(mask==0)mask=seen;
                if(seen==mask)samples[count++]=seen==3?(hands[0].rest+hands[1].rest)*.5f:hands[seen-1].rest;
            }
            if(now<until)return;
            until=0;
            if(count<7||!Application.isFocused){result="没看清手，保持手在桌面中央再按 C";return;}
            if(!TryOrigin(samples,count,out var next)){
                result="双手放低，轻轻停住后再按 C";return;
            }
            origin=next;
            PlayerPrefs.SetFloat(ReachKey+"x",origin.x);
            PlayerPrefs.SetFloat(ReachKey+"y",origin.y);
            PlayerPrefs.SetFloat(ReachKey+"z",origin.z);
            PlayerPrefs.Save();
            result=mask==3?"已记住双手的位置":"已按单手位置居中";
        }
        internal static bool TryOrigin(Vector3[] data,int length,out Vector3 center)
        {
            // A few frames may still show the hand returning from the keyboard.
            // Find a stable cluster instead of averaging this travel into the origin.
            center=Vector3.zero;
            if(length<7)return false;
            int best=0;
            for(int i=0;i<length;i++){
                int kept=0;
                var sum=Vector3.zero;
                for(int j=0;j<length;j++){
                    if((data[i]-data[j]).sqrMagnitude>.022f*.022f)continue;
                    sum+=data[j];kept++;
                }
                if(kept>best){best=kept;center=sum/kept;}
            }
            if(best<length*.66f||center.y>.12f)return false;
            center.y=Mathf.Clamp(center.y-.039f,.008f,.081f);
            return true;
        }
        // Move the solved palm in metric desk space. No acceleration by height,
        // distance or speed. A 1 cm translation is 1 cm on each default axis,
        // including while carrying. Only the rendered fingers use hand scale.
        internal const float SkinScale=.59f;
        internal Vector3 Travel { get; set; }=Vector3.one;
        internal static Vector3 Anchor(Vector3 delta,Vector3 fingers,Quaternion yaw)=>
            Anchor(delta,fingers,yaw,Vector3.one);
        internal static Vector3 Anchor(Vector3 delta,Vector3 fingers,Quaternion yaw,Vector3 sensitivity)
        {
            var travel=Vector3.Scale(delta,sensitivity);
            var p=new Vector3(-.026f,0,-.107f)+yaw*(travel+fingers*SkinScale);
            p.x=Mathf.Clamp(p.x,-.40f,.40f);
            p.z=Mathf.Clamp(p.z,-.28f,.282f);
            p.y=Mathf.Clamp(p.y,.007f,.61f);
            return p;
        }
        public bool Visible(int side)=>hands[side].visible;
        public Vector3 Contact(int side)=>hands[side].contact;
        public Vector3 Palm(int side)=>hands[side].palm;
        // Menus only. Use the already solved desk-space wrist while tracked.
        // A pinch lifts the knuckles even when the wrist is stationary. Applying
        // the room's nonlinear lift to those knuckles moves the cursor a row.
        // Menu targets stay fixed as the player changes room sensitivity.
        internal Vector3 MenuAxis(int side){
            var wrist=hands[side].raw[0]-origin;
            return wrist;
        }
        public bool Tracked(int side) => hands[side].tracked;
        public bool Pinched(int side) => hands[side].tracked && hands[side].closed;
        internal bool Opening(int side) => hands[side].Opening;
        public Vector2 Point(int side) => hands[side].point;

        public void Connect(Camera camera)
        {
            view = camera;
            if (!TryGetComponent(out receiver)) receiver = gameObject.AddComponent<Receiver>();
            receiver.FrameReceived -= OnFrame;
            receiver.FrameReceived += OnFrame;
            receiver.StreamLost -= ForgetStream;
            receiver.StreamLost += ForgetStream;
            origin = new Vector3(PlayerPrefs.GetFloat(ReachKey+"x",0),
                PlayerPrefs.GetFloat(ReachKey+"y",0),PlayerPrefs.GetFloat(ReachKey+"z",0));
            ForgetStream();
        }

        void ForgetStream()
        {
            lastReceived = -1;
            foreach (var h in hands) {
                h.Reset();
                h.visible = h.rejoining = h.holdingPet = false;
                h.missing = 0;
            }
        }

        void OnFrame() => lastReceived = Time.unscaledTimeAsDouble;

        // Only the latest frame may move a paw. Repainting it cannot count
        // as two packets for the grip test. A coast never starts a grab.
        public void Tick(float dt)
        {
            if (!view || !receiver) return;
            double now = Time.unscaledTimeAsDouble;
            for (int i = 0; i < 2; i++) {
                var source = i == 0 ? receiver.Left : receiver.Right;
                if (!receiver.Connected || !source.CanInteract || lastReceived < 0 || now - lastReceived > .10)
                    Lost(hands[i], dt);
                else Draw(hands[i], source, dt);
            }
            SampleOrigin(now);
        }

        static void Lost(Hand hand, float dt)
        {
            hand.tracked = false;
            hand.Disarm();
            if (!hand.visible) return;
            hand.missing += dt;
            float fade = Mathf.Clamp01((hand.missing-Stay)/Fade);
            hand.Loss(Mathf.SmoothStep(0,.2f,(hand.missing-.20f)/.28f)+.8f*fade);
            if (hand.missing < Stay+Fade) return;
            hand.visible = false;
            hand.missing = 0;
            hand.Reset();
        }

        // Keep the study's metric mapping and grip hysteresis. Do not depend
        // on a private skin mesh, bone lengths or per-device camera pose.
        void Draw(Hand hand, SourceHand frame, float dt)
        {
            if (hand.missing > .30f && !hand.rejoining && !(hand.holdingPet && hand.closed))
                hand.Reset();
            for (int j = 0; j < 21; j++) hand.raw[j] = frame[j];
            var forward = Vector3.ProjectOnPlane(view.transform.forward, Vector3.up);
            if (forward.sqrMagnitude < .0001f) forward = Vector3.forward;
            var yaw = Quaternion.LookRotation(forward);
            hand.rest = (frame[5] + frame[9]) * .5f;
            var pinch = frame.PinchPoint;
            var anchor = Anchor(hand.rest-origin, pinch-hand.rest, yaw, Travel);
            hand.contact = Present(hand, anchor, dt);
            if (hand.tracked) {
                float gap = Vector3.Distance(frame[4],frame[8]);
                hand.Gesture(lastReceived, Mathf.InverseLerp(.052f,.016f,gap));
            }
            for (int j = 0; j < 21; j++)
                hand.scene[j] = hand.contact + yaw * ((frame[j]-pinch)*SkinScale);
            hand.palm = hand.contact + yaw * ((hand.rest-pinch)*SkinScale);
            hand.point = view.WorldToScreenPoint(hand.contact);
        }

        public void Read(StudyPaw paw, float dt)
        {
            var hand = hands[paw.side];
            hand.holdingPet = paw.held == "pet";
            if (!hand.tracked) { paw.Lose(); return; }
            System.Array.Copy(hand.scene, paw.joints, 21);
            bool single = hand.closed;
            paw.wrapOnly = !single && (hand.last.Curl>.74f || hand.last.Kind==Grasp.Middle&&hand.last.Closed
                || paw.closed&&paw.held!=null&&paw.held!="pet"&&!hand.last.Open&&hand.last.Curl>.45f);
            var grip = paw.wrapOnly ? hand.last.Kind : Grasp.Index;
            var center = grip == Grasp.Wrap ? (paw.joints[4]+paw.joints[8]+paw.joints[12])/3f
                : FingerGrip.Centre(paw.joints,grip);
            paw.UpdatePose(center,single||paw.wrapOnly,dt);
        }

        void OnDestroy()
        {
            if (!receiver) return;
            receiver.FrameReceived -= OnFrame;
            receiver.StreamLost -= ForgetStream;
        }
    }
}
