// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;

namespace ArPet.Whale {
    internal enum ToyMoment { None, Stream, Globe, Pop, Stretch, Recoil, Bump }

    public sealed partial class WhaleStudy {
        readonly Transform[] mitts=new Transform[2];
        struct Signal {
            internal ToyMoment kind;
            internal Vector3 point;
            internal float size,rank,swing;
        }
        Signal cue;
        ToyMoment moment;
        float interest,wobble,blinkTo,blinkAgain,protectTo;
        bool WatchingToy=>reaction=="bubble"||reaction=="spring";

        // All foam particles and both ends of the spring compete for one gaze.
        // Never restart a gesture for every particle in a stream.
        internal void NoticeToy(ToyMoment kind,Vector3 at,float size,float rank,float swing=0){
            if(rank<=cue.rank||!CanPlay)return;
            cue=new Signal{kind=kind,point=at,size=Mathf.Clamp01(size),rank=rank,swing=Mathf.Clamp(swing,-1,1)};
        }
        internal bool MeetsMitten(Vector3 p,float radius){
            for(int i=0;i<2;i++){
                if(!mitts[i])continue;
                var pad=Closest(lower[i].position,mitts[i].position,p);
                if((pad-p).sqrMagnitude<(radius+.009f)*(radius+.009f))return true;
            }
            return false;
        }
        internal void BlinkAtFoam(){
            if(global<blinkAgain||!CanPlay)return;
            blinkTo=global+.105f/MotionRate;blinkAgain=global+.65f;
        }
        void ForgetToy(){
            if(WatchingToy){reaction=null;reactAfter=global;}
            moment=ToyMoment.None;
            cue=default;protectTo=blinkTo=blinkAgain=interest=wobble=0;
            toyPose=default;
        }
        void ListenToToys(float dt){
            if(!CanPlay||cue.kind==ToyMoment.None)return;
            bool impact=cue.kind==ToyMoment.Pop||cue.kind==ToyMoment.Bump||cue.kind==ToyMoment.Recoil;
            if(!WatchingToy&&reaction!=null&&global<reactAfter)return;
            if(WatchingToy&&global<protectTo&&!impact&&cue.kind!=moment)return;
            float follow=1-Mathf.Exp(-dt*10);
            bool start=!WatchingToy||moment!=cue.kind;
            if(start){
                if(!WatchingToy){toyPose=default;spot=cue.point;}
                if(mode==Mode.Walk)Enter(Mode.Idle);
                approaching=windowShopping=false;invitationTime=0;
                moment=cue.kind;
                if(moment==ToyMoment.Pop||moment==ToyMoment.Bump)Remember("startle");
                bool soap=moment==ToyMoment.Stream||moment==ToyMoment.Globe||moment==ToyMoment.Pop;
                reaction=soap?"bubble":"spring";
                started=global;
                duration=moment switch{
                    ToyMoment.Globe=>1.55f,ToyMoment.Stream=>1.28f,
                    ToyMoment.Pop=>1.18f,ToyMoment.Stretch=>1.14f,_=>1.02f
                };
                protectTo=global+(impact?.82f:.16f)/MotionRate;
                reactAfter=global+.27f;
                interest=cue.size;wobble=0;
                // Looking alone earns nothing. A real puff, pull or tap shares
                // the normal play reward and its existing cooldown.
                if(moment!=ToyMoment.Pop&&moment!=ToyMoment.Recoil)
                    food.Respond(reaction,spot,Mathf.Max(.15f,interest));
                if(!Breathing&&global>=sayAfter&&!voice.Recording){
                    Say(impact?"curious":moment==ToyMoment.Globe?"want":"ok",.47f);
                    sayAfter=global+2.6f;
                }
            }
            if(!impact)duration=Mathf.Max(duration,ReactionAge+.59f);
            spot=Vector3.Lerp(spot,cue.point,follow);
            interest=Mathf.Lerp(interest,cue.size,follow);
            wobble=Mathf.Lerp(wobble,cue.swing,follow);
            sootheUntil=started+duration/MotionRate+.21f;roamWait=Mathf.Max(roamWait,3);
        }

        struct ToyPose {
            internal float arm,alternate,spread,lean,roll,nod,sway,bounce;
            internal int mood;
        }
        ToyPose toyPose;
        ToyPose PlayPose(float t,float dt,float envelope){
            var next=new ToyPose();
            float side=Vector3.Dot(spot-PetHead,rig.transform.right)>=0?1:-1;
            float wave=Mathf.Sin(t*9.5f);
            float hop=Mathf.Max(0,Mathf.Sin(Mathf.PI*Mathf.Clamp01((t-.074f)/.41f)));
            switch(moment){
                case ToyMoment.Stream:{
                    // Bat at successive bubbles, leading with the nearer arm.
                    float bat=Mathf.Sin(t*10.8f+.8f);
                    next.arm=61+12*Mathf.Cos(t*10.8f);
                    next.alternate=side*(39*bat+7);
                    next.spread=18+10*wave;
                    // One little skip followed by a grounded swat.
                    float skip=Mathf.Max(0,Mathf.Sin(10.8f*t-.45f));
                    next.bounce=.013f*skip*(2-skip);
                    next.roll=-8*bat*side;next.nod=6+4*Mathf.Cos(t*21.6f);
                    next.sway=29*bat;
                    next.mood=global<blinkTo?9:t<.22f?2:1;break;}
                case ToyMoment.Globe:
                    // The arms open to match the expanding film before release.
                    next.arm=38+50*interest;
                    next.spread=15+39*interest;
                    next.lean=4+8*interest;
                    next.nod=8+8*interest;
                    next.roll=side*(6-4*interest);
                    next.bounce=.0015f*interest;
                    next.sway=17*Mathf.Sin(t*5.7f);
                    next.mood=interest>.36f?3:2;break;
                case ToyMoment.Bump:{
                    float tap=Mathf.Exp(-t*3.6f)*Mathf.Sin(18*t);
                    next.roll=-side*(20*tap+7*hop);
                    next.nod=7*hop;next.lean=(10+8*interest)*tap;
                    next.arm=56+24*hop;next.alternate=side*32*hop;
                    next.spread=11;next.sway=26*wave;
                    next.mood=t<.23f?11:t<.54f?2:1;break;}
                case ToyMoment.Recoil:{
                    // Copy the two ends folding together and springing apart.
                    float ring=Mathf.Exp(-t*2.95f)*Mathf.Cos(19*t);
                    next.spread=25+40*ring;next.arm=69-30*ring;
                    next.nod=24*ring;next.roll=side*11*wave;
                    next.bounce=.016f*hop*(2-hop);next.sway=27*wave;
                    next.mood=t<.16f?9:t<.43f?4:1;break;}
                case ToyMoment.Pop:{
                    float recoil=Mathf.Exp(-t*3.3f)*Mathf.Sin(t*18);
                    next.bounce=.026f*hop*(2-hop);
                    next.lean=21*recoil;
                    next.nod=11*recoil;next.roll=-side*(18*recoil+7*wave);
                    next.arm=36+64*hop+15*recoil;
                    next.spread=22+27*hop;
                    next.sway=36*Mathf.Sin(t*16);
                    next.mood=t<.16f?9:t<.43f?4:1;break;}
                case ToyMoment.Stretch:
                    // Mirror the distance between her playmate's hands and
                    // follow the swinging free end with a little delay.
                    next.arm=44+31*interest;
                    next.spread=5+55*interest;
                    next.alternate=19*wobble;
                    next.roll=12*wobble+4*wave;next.nod=5*wave-3;
                    next.bounce=.011f*Mathf.Abs(wobble)*Mathf.Max(0,wave);
                    next.sway=25*Mathf.Sin(t*11);
                    next.mood=interest>.44f||Mathf.Abs(wobble)>.28f?1:2;break;
            }
            float k=1-Mathf.Exp(-dt*29);
            float Mix(float x,float y)=>Mathf.Lerp(x,y*envelope,k);
            toyPose.arm=Mix(toyPose.arm,next.arm);toyPose.spread=Mix(toyPose.spread,next.spread);
            toyPose.alternate=Mix(toyPose.alternate,next.alternate);
            toyPose.lean=Mix(toyPose.lean,next.lean);toyPose.roll=Mix(toyPose.roll,next.roll);
            toyPose.nod=Mix(toyPose.nod,next.nod);toyPose.sway=Mix(toyPose.sway,next.sway);
            toyPose.bounce=Mix(toyPose.bounce,next.bounce);
            toyPose.mood=next.mood;
            return toyPose;
        }
    }
}
