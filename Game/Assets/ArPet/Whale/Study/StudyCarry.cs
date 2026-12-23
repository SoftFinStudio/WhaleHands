// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using static ArPet.Whale.WhaleRig;

namespace ArPet.Whale {
 public sealed partial class WhaleStudy {
    // Cache the pose at the two real transitions. Releasing halfway through
    // a kick must preserve the actual limbs, not restart the demo clip.
    Transform[] carryJoints;
    Vector3[] carryOffsets;
    Quaternion[] carryRotations;
    readonly Transform[] dizzyStars=new Transform[3];
    Transform gripBone,hem,locks,temple;
    Vector3 pinLocal,carryMotion,tailRest,templeRest,locksRest;
    float struggleTime,stillTime,restingWeight,effortNow;
    float seatContact;
    Vector3 lagAngle,lagRate;
    Transform ends,earL,earR,bendTail;
    int carryMood;
    Vector3 resumeFrom;
    float resumeLeft,resumeTime;

    void CaptureCarry(){
        if(carryJoints==null){
            carryJoints=root.GetComponentsInChildren<Transform>();
            carryOffsets=new Vector3[carryJoints.Length];
            carryRotations=new Quaternion[carryJoints.Length];
            for(int j=0;j<3;j++)dizzyStars[j]=rig.head.Find("Star."+j);
            hem=root.Find("Hem");
            ends=locks.Find("Ends");
            bendTail=tail.Find("Tail.2");
        }
        for(int i=0;i<carryJoints.Length;i++){
            carryOffsets[i]=carryJoints[i].localPosition;
            carryRotations[i]=carryJoints[i].localRotation;
        }
        carryMood=Mathf.RoundToInt(rig.expression);
    }
    void CarryBlend(float amount){
        if(amount>=1)return;
        for(int i=0;i<carryJoints.Length;i++){
            var joint=carryJoints[i];
            joint.SetLocalPositionAndRotation(Vector3.Lerp(carryOffsets[i],joint.localPosition,amount),
                Quaternion.Slerp(carryRotations[i],joint.localRotation,amount));
        }
    }
    void BeginCarry(Vector3 p){
        CaptureCarry();
        resumeLeft=0;
        gripBone=(p-PetHead).sqrMagnitude<=(p-PetChest).sqrMagnitude?rig.head:rig.chest;
        pinLocal=gripBone.InverseTransformPoint(p);
        carryMotion=lagAngle=lagRate=Vector3.zero;
        hanging.Reset(p,p.y-pos.y);
        stillTime=restingWeight=struggleTime=effortNow=0;
    }
    // A closed grip can return far from the last valid observation. Rejoin
    // only across a real hole in the stream. Ordinary fast tugs bypass this
    // path, and the release / microphone timers run before it in FollowLift.
    void FollowTrackedGrip(Vector3 point,float dt){
        bool reset=false;
        if(lost>0){
            float gap=Vector3.Distance(point,last);
            reset=lost>.12f||gap>.04f;
            resumeLeft=0;
            if(gap>.04f&&(lost>=.075f||gap>.125f)){
                resumeFrom=last;
                // A floor-to-overhead return needs enough time to open the
                // close camera. Ordinary lateral corrections stay short.
                float limit=Mathf.Lerp(.195f,.36f,Mathf.InverseLerp(.13f,.42f,Mathf.Abs(point.y-last.y)));
                resumeLeft=resumeTime=Mathf.Clamp(gap/.96f,.075f,limit);
            }
            lost=0;
        }
        if(resumeLeft>0){
            resumeLeft=Mathf.Max(0,resumeLeft-dt);
            point=Vector3.Lerp(point,resumeFrom,Ease(resumeLeft/resumeTime));
            reset=true;
        }
        if(reset){last=point;velocity=Vector3.zero;}
        Carry(point,dt);
        // Never convert the interpolation or a missed sample to a throw.
        if(reset)hanging.Rebase(grip+pos-origin);
    }
    // Secondary follow-through of the fringe, curls and tail.
    static void FollowSwing(ref Vector3 angle,ref Vector3 rate,Vector3 target,float hz,float dt){
        int n=Mathf.Max(1,Mathf.CeilToInt(dt*120));
        float h=dt/n;
        float omega=2*Mathf.PI*hz;
        for(int j=0;j<n;j++){
            rate+=h*(omega*omega*(target-angle)-1.15f*omega*rate);
            angle+=h*rate;
        }
    }
    // Two bone solve in chest space. Drive the padded glove through a small
    // arc, leave the elbow pointed out, and keep both bone lengths unchanged.
    void ReachAcross(int i,Vector3 goal,float weight){
        if(weight<=0)return;
        var u=upper[i];var l=lower[i];
        var a=l.localPosition;var b=mitts[i].localPosition;
        float d=Mathf.Clamp(goal.magnitude,Mathf.Abs(a.magnitude-b.magnitude)+.0001f,a.magnitude+b.magnitude-.00015f);
        var axis=goal.normalized;
        var pole=Vector3.ProjectOnPlane(new Vector3(i==0?1:-1,-.68f,.22f),axis).normalized;
        float x=(a.sqrMagnitude+d*d-b.sqrMagnitude)/(2*d);
        var elbow=x*axis+Mathf.Sqrt(Mathf.Max(0,a.sqrMagnitude-x*x))*pole;
        var shoulder=Quaternion.FromToRotation(a,elbow);
        var forearm=Quaternion.FromToRotation(b,Quaternion.Inverse(shoulder)*(axis*d-elbow));
        RotateTo(u,shoulder,weight);RotateTo(l,forearm,weight);
    }
    void HeldPose(float dt,float motionDt){
        float airborne=Ease((pos.y-FloorHeight(pos)-.003f)/.028f);
        Vector3 v=lost>0?Vector3.zero:Quaternion.Inverse(facing)*velocity;
        carryMotion=Vector3.Lerp(carryMotion,v,1-Mathf.Exp(-dt*9));
        float speed=carryMotion.magnitude;
        if(speed>.225f||airborne<.35f)stillTime=0;
        else stillTime+=dt;
        float tiredGoal=Ease((stillTime-2.08f)/1.24f);
        restingWeight=Mathf.MoveTowards(restingWeight,tiredGoal,motionDt*(tiredGoal>restingWeight?1.4f:5.3f));
        float tired=Ease(restingWeight)*airborne;
        float alert=Ease((speed-.108f)/.254f);
        struggleTime+=motionDt*(.92f+.11f*Mathf.Cos(age*3.7f)+.38f*alert)*(1-.63f*tired);
        float frame=HoldFrame(struggleTime);
        if(tired>0)rig.Sample(Drop,frame/60f,Drop,0,tired);
        else rig.Sample(Drop,frame/60f);
        var path=rig.Frame(frame);
        root.localPosition-=(1-tired)*new Vector3(path.y,path.x,0);
        float lift=Ease(age/.15f);
        float wave=Mathf.Sin(10.7f*age);
        // Match the non-uniform kicking rhythm baked into the 66..186 take.
        // A separate clock can cancel a kick precisely when it should peak.
        float phase=(frame-66)*Mathf.PI/60;
        float beat=6*phase+.51f*Mathf.Sin(2*phase-.7f)+.39f*Mathf.Sin(3*phase+.35f);
        float pulse=Mathf.Pow(.5f+.5f*Mathf.Cos(2*phase-1.1f),.76f);
        float effort=airborne*Ease((struggleTime-.18f)/.37f)*(1-tired)*Mathf.Lerp(.27f+.73f*pulse,1,.52f*alert);
        effortNow=effort;
        float reachBeat=Mathf.Sin(beat+.6f);
        var anchor=grip+pos-origin;
        var sway=hanging.Step(anchor,dt,airborne);
        var direction=Quaternion.Inverse(facing)*(sway*Vector3.down);
        float lean=-Mathf.Atan2(direction.z,-direction.y)*Mathf.Rad2Deg;
        float roll=Mathf.Atan2(direction.x,-direction.y)*Mathf.Rad2Deg;
        float twist=effort*4*Mathf.Cos(beat)-carryMotion.x*6;
        var swingAngle=new Vector3(lean,twist,roll);
        FollowSwing(ref lagAngle,ref lagRate,swingAngle,2.9f,dt);
        var follow=Vector3.ClampMagnitude(lagAngle-swingAngle,20);
        root.localRotation=Quaternion.Euler(1.8f*effort*reachBeat,twist,2.4f*effort*reachBeat)*root.localRotation;
        Quaternion look=Quaternion.Euler(14-.16f*lean+3*wave*effort-8*tired+1.8f*tired*Mathf.Sin(age*3.6f),
            6*Mathf.Sin(age*3.1f)-.57f*twist,-.18f*roll-6*tired);
        rig.head.localRotation*=look;
        // Preserve the free swing of the long hair behind the shoulders.
        Quaternion counter=Quaternion.Inverse(look);
        locks.localRotation=counter*locks.localRotation;
        locks.localPosition=Vector3.Lerp(locksRest,counter*locksRest,.80f);
        ends.localRotation*=Quaternion.Euler(.48f*follow.x,follow.y,.57f*follow.z);
        fringe.localRotation*=Quaternion.Euler(-.64f*follow.x,0,-.8f*follow.z);
        float droop=11*tired+4.8f*effort*Mathf.Sin(beat-.62f)+10*carryMotion.y;
        earL.localRotation*=Quaternion.Euler(0,0,-droop-.4f*follow.z);
        earR.localRotation*=Quaternion.Euler(0,0,droop-.4f*follow.z);
        tail.localRotation*=Quaternion.Euler(6-4.8f*effort*wave,.85f*(14-10*tired)*Mathf.Sin(age*6.5f)+roll*.34f,0);
        bendTail.localRotation*=Quaternion.Euler(.6f*follow.x,.68f*follow.z,0);
        tailTip.localRotation*=Quaternion.Euler(14*effort*Mathf.Sin(age*10.7f-1.3f),0,0);
        hem.localRotation*=Quaternion.Euler(10*effort,0,0);
        for(int i=0;i<2;i++){
            float side=i==0?1:-1;
            float kick=side*Mathf.Sin(beat+1.35f);
            float reach=-side*Mathf.Sin(beat+1.78f);
            float bend=-side*Mathf.Sin(beat+1.12f);
            upper[i].localRotation=Quaternion.Slerp(upper[i].localRotation,
                Quaternion.Euler(36+22*reach,side*(5+6*reach),side*(17-8*reach)),effort);
            lower[i].localRotation=Quaternion.Slerp(lower[i].localRotation,
                Quaternion.Euler(29+15*bend,side*(4+9*bend),side*6),effort);
            thigh[i].localRotation*=Quaternion.Euler((1+7*kick)*effort,0,side*(11+6*kick)*effort);
            shin[i].localRotation*=Quaternion.Euler((-10+7*kick)*effort,0,0);
            var foot=i==0?rig.footA:rig.footB;
            foot.localRotation*=Quaternion.Euler((8+17*side*Mathf.Sin(beat+.83f))*effort,0,0);
        }
        StruggleTake(airborne,effort,tired);
        for(int i=0;i<2;i++){
            float side=i==0?1:-1;
            float stroke=beat+(i==0?.18f:3.39f);
            float up=.5f+.5f*Mathf.Sin(stroke);
            float outward=Mathf.Cos(stroke-.33f);
            var reach=new Vector3(side*(.0125f+.006f*outward),-.013f+.019f*up,-.0115f-.005f*up+.003f*outward);
            ReachAcross(i,reach,.92f*effort);
            mitts[i].localRotation*=Quaternion.Euler(19*effort*Mathf.Sin(stroke-.8f),0,side*7*effort*outward);
            // When tired her elbows hang down and the shoes point out.
            ReachAcross(i,new Vector3(side*.0167f,-.0174f,-.0066f),tired);
            RotateTo(mitts[i],Quaternion.Euler(5,0,-side*17),tired);
            RotateTo(thigh[i],Quaternion.Euler(5+side*3*Mathf.Sin(age*3),0,side*3),tired);
            RotateTo(shin[i],Quaternion.Euler(-11-side*4,0,0),tired);
            RotateTo(i==0?rig.footA:rig.footB,Quaternion.Euler(-9,-side*13,0),tired);
        }
        CarryBlend(lift*(.22f+.78f*airborne));
        // The pinch can be on the side of her face or on the apron. Pin
        // that very point after rotations, including the turn to the player.
        root.rotation=sway*root.rotation;
        root.position+=anchor-gripBone.TransformPoint(pinLocal);
        float footY=Mathf.Min(rig.footA.position.y,rig.footB.position.y);
        root.position+=Vector3.up*Mathf.Max(0,FloorHeight(pos)+.0082f-footY);
        if(age<.18f||airborne<.28f)Mood(2);
        else if(tired>.55f)Mood(Mathf.Repeat(age,3.45f)<.13f?9:7);
        else if(alert>.55f&&age>.56f)Mood(2);
        else if(age>.42f)Mood(effort>.70f?11:6);
    }

    const float Recovery=2.36f;
    void LandingPose(float flight,float after,bool hard){
        // Negative time counts down through the actual ballistic flight.
        float t=after;
        float mix=Ease(flight/Mathf.Min(.128f,hard?throwTime:throwTime+.055f));
        float Gate(float begin,float end)=>Ease((t-begin)/(end-begin));
        float hit=hard?Mathf.InverseLerp(1.38f,2.95f,Gravity*throwTime-velocity.y):0;
        float brace=hard?1-Gate(.018f,.19f):0;
        float compress=hard?Gate(-.032f,.068f)*(1-Gate(.068f,.174f)):Gate(0,.062f)*(1-Gate(.062f,.20f));
        float seat=0;
        if(hard&&t>.031f&&t<2.22f){
            // The source folds the legs under a tall pelvis. Use the bend
            // timing, but map it onto a seated silhouette with heels in front.
            bool goingDown=t<.30f;
            if(goingDown||t>1.48f){
                ReadTake(goingDown?"FloorDown":"FloorUp",goingDown?Gate(.031f,.30f)*.58f:Mathf.InverseLerp(1.48f,2.22f,t));
                float bend=Mathf.DeltaAngle(0,SourceJoint(4).eulerAngles.x);
                float folded=Ease((bend-2f)/90f);
                float baseSeat=goingDown?Gate(.067f,.225f):1-Gate(1.68f,2.10f);
                // Fade through the ends of the captured bends. Neither take
                // ends exactly at the seated angle, even on the first frame.
                float source=goingDown?.36f*(1-Gate(.22f,.30f)):
                    .60f*Gate(1.48f,1.61f)*(1-Gate(2.10f,2.22f));
                seat=Mathf.Lerp(baseSeat,folded,source);
            }else seat=1;
        }
        float dizzy=hard?Gate(.21f,.37f)*(1-Gate(1.31f,1.56f)):0;
        float wobble=dizzy*Mathf.Sin((t-.24f)*8.3f);
        float push=hard?Gate(1.49f,1.81f)*(1-Gate(1.81f,2.07f)):0;
        float recoil=hard?Gate(.19f,.29f)*(1-Gate(.29f,.43f)):0;
        float upright=hard?Gate(2.00f,2.34f):Gate(.08f,.20f);
        float shake=hard?Gate(1.31f,1.43f)*(1-Gate(1.48f,1.68f))*Mathf.Sin(t*32):0;
        float wave=hard?Mathf.Sin(29*(t-.22f))*Mathf.Exp(-Mathf.Max(0,t-.22f)*8)*Gate(.16f,.24f):0;
        compress=LandCompression(t,compress,hard);
        float knees=compress*(hard?30+4*hit:15)+push*23;
        float sitting=seat*(1-.088f*recoil-.18f*push);
        float hip=knees+79*sitting;
        float knee=-1.88f*knees-12*sitting;
        float toe=61*sitting;
        seatContact=sitting;
        rig.Sample(Drop,0);
        // Roll back from a flat sole to the heel as the knees give way.
        // Solve both hip height and depth from the planted shoe, in metres.
        for(int i=0;i<2;i++){
            var foot=i==0?rig.footA:rig.footB;
            float side=i==0?1:-1;
            // Retain the sampled stance (small toe-out and knee bend) at
            // the end, so neither shoe snaps sideways on the first idle tick.
            thigh[i].localRotation=Quaternion.Slerp(Quaternion.Euler(hip,0,0),thigh[i].localRotation,upright);
            shin[i].localRotation=Quaternion.Slerp(Quaternion.Euler(knee,0,0),shin[i].localRotation,upright);
            // Turn the toe around the heel axis. Swinging the heel sideways
            // during this move made both shoes skate even with fixed roots.
            var rolled=Quaternion.Euler(-hip-knee,0,0)*Quaternion.AngleAxis(toe,Vector3.right)
                *Quaternion.AngleAxis(-side*19*sitting,new Vector3(0,1,-.98926f));
            foot.localRotation=Quaternion.Slerp(rolled,foot.localRotation,upright);
        }
        var heel=rig.transform.InverseTransformPoint(rig.footA.TransformPoint(0,-.00745f,.00737f));
        // Compensate for the rounded heel as each toe turns out and up.
        root.localPosition+=new Vector3(0,.000225f*sitting-heel.y,.00937f-heel.z)*(1-upright);
        // The knees carry the front hem with them, even as she braces to rise.
        hem.localRotation*=Quaternion.Euler(17*Ease(hip/72)+2*wave,0,0);
        tail.localPosition=tailRest+Vector3.up*(.00425f*sitting);
        tail.localRotation*=Quaternion.Euler(-7*sitting-8*compress+2*wave-9*brace,10*wobble,0);
        tailTip.localRotation*=Quaternion.Euler(20*wave+8*wobble+10*compress,0,0);
        float nod=(hard?13:7)*compress;
        rig.chest.localRotation*=Quaternion.Euler(7*seat-nod-16*push+3*wave,0,5*wobble);
        rig.head.localRotation*=Quaternion.Euler(11-4*brace+5*seat-nod+6*wave-5*push+
            2.5f*upright*Mathf.Sin(MotionClock*2.55f),7*shake+5*wobble+upright*5*Mathf.Sin(MotionClock*1.23f),
            8*wobble+4*dizzy+5*wave-3*upright*Mathf.Sin(MotionClock*1.6f));
        locks.localRotation*=Quaternion.Euler(-18*seat-6*brace-7*wave-5*push,0,-11*wobble-3*dizzy);
        temple.localPosition=templeRest+Vector3.up*(.006f*brace+.002f*seat);
        fringe.localRotation*=Quaternion.Euler(-11*brace+17*compress+20*wave,0,-8*wobble);
        for(int i=0;i<2;i++){
            float side=i==0?1:-1;
            float reach=51*brace+14*compress+seat*(9+side*10+7*side*wobble)+58*push;
            float spread=19*brace+2*seat+6*wave;
            upper[i].localRotation*=Quaternion.Euler(reach,-side*9*brace,side*spread);
            lower[i].localRotation*=Quaternion.Euler(17*brace+20*push+seat*(-8+side*6),0,side*5*seat);
        }
        if(hard)for(int j=0;j<3;j++){
            float a=(t-.23f)*5.3f+j*Mathf.PI*2/3;
            float show=Gate(.208f+j*.018f,.31f+j*.018f)*(1-Gate(1.29f+j*.024f,1.46f+j*.024f));
            var star=dizzyStars[j];
            star.localPosition=Vector3.up*.037f+show*new Vector3(.033f*Mathf.Cos(a),.056f+.004f*Mathf.Sin(2*a),.022f*Mathf.Sin(a));
            star.localRotation=Quaternion.Euler(0,10*Mathf.Sin(a),30*Mathf.Cos(a));
        }
        RecoveryTake(t,seat,push,dizzy,hard);
        if(hard){
            float thump=Gate(.083f,.197f)*(1-Gate(.197f,.32f));
            float settle=Gate(.181f,.323f)*(1-Gate(.323f,.52f));
            float rock=Gate(1.42f,1.58f)*(1-Gate(1.58f,1.80f));
            float onFeet=Gate(1.94f,2.06f)*(1-Gate(2.06f,2.28f));
            rig.chest.localRotation*=Quaternion.Euler(5*rock-7*push+4*onFeet,3*push,-3*push);
            rig.head.localRotation*=Quaternion.Euler(6*thump-6*settle+5*push,0,3*settle);
            float fold=14*thump-6*settle+6*dizzy;
            earL.localRotation*=Quaternion.Euler(0,0,-fold);
            earR.localRotation*=Quaternion.Euler(0,0,fold);
            ends.localRotation*=Quaternion.Euler(9*settle-6*push,0,5*wobble);
            bendTail.localRotation*=Quaternion.Euler(-10*thump+5*settle,-5*wobble,0);
            for(int i=0;i<2;i++){
                float s=i==0?1:-1;
                var palm=new Vector3(s*(.012f+.003f*settle),-.018f,-.006f-.013f*push);
                ReachAcross(i,palm,.56f*seat*(1-.34f*push));
            }
        }
        // Fade into the actual idle curves, including the sockets and wrists.
        if(upright>0)RestTake(0,upright);
        CarryBlend(mix);
        int face=hard?(t<-.043f?2:t<.255f?11:t<1.39f?10:t<1.59f?9:t<1.82f?7:t<2.04f?11:t<2.26f?6:0)
                     :(compress>.59f?9:t>.105f?0:2);
        Mood(mix<.3f?carryMood:face);
    }
 }
}
