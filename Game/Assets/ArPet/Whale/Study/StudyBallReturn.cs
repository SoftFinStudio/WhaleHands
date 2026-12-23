// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using static ArPet.Whale.WhaleRig;

namespace ArPet.Whale {
 public sealed partial class WhaleStudy {
    // A turn belongs to the last real touch. The pet's gait runs on motion
    // time, but catching, the spin and the trajectory stay on wall time.
    enum BallStep { None, Chase, LineUp, WindUp, Follow }
    BallStep passStep;
    Vector3 strikeAt,kickDir,reachDir;
    Quaternion ballFacing;
    int passId,kickingFoot;
    bool scooping,checkedHand;
    float deltaAtPlan,passTime,chaseDistance,runWeight,around;
    bool PlayingBall=>kit==4&&evening&&(evening.Passing||passStep==BallStep.Follow);
    bool RunningForBall=>PlayingBall&&runWeight>.18f;
    static Vector3 Level(Vector3 a)=>new Vector3(a.x,0,a.z);
    static Quaternion TowardsBall(Vector3 dir)=>Quaternion.LookRotation(-dir);
    const float ShoeAhead=.04954f,ShoeSide=.00925f,HandAhead=.0465f;
    const float KickBeat=.214f,GrabBeat=.29f,ThrowBeat=.845f;
    float StrikeBeat=>scooping?ThrowBeat:KickBeat;

    Vector3 PlayFloor(Vector3 p){
        p.z=Mathf.Clamp(p.z,-.249f,.115f);
        p.x=Mathf.Clamp(p.x,Mathf.Max(-.275f,p.z-.247f),
            Mathf.Min(.249f,StudyEvening.RightEdge(p.z)-.022f));
        if(SnackTrayOpen&&p.x>-.171f&&p.x<.123f)p.z=Mathf.Max(p.z,-.16f);
        p.y=FloorHeight(p);return p;
    }
    bool ClearLane(Vector3 a,Vector3 b,bool standing){
        for(int j=1;j<=12;j++){
            Vector3 p=Vector3.Lerp(a,b,j/12f);
            if(standing){
                if(Level(PlayFloor(p)-p).sqrMagnitude>.000002f)return false;
            }else if(p.x>StudyEvening.RightEdge(p.z)-.0001f||
                    SnackTrayOpen&&p.x>-.151f&&p.x<.105f&&p.z<-.18f)return false;
        }
        return true;
    }
    void LineUp(bool pickUp=false){
        Vector3 ball=evening.Ball,target=evening.Aim();
        evening.Trap(target);
        var line=Level(target-ball);kickDir=line.normalized;
        // Choose the foot nearest the pass line, leaving the planted shoe
        // beside it. If there's no room behind the ball, pick it up facing
        // the edge, then turn towards the player with the ball in both hands.
        Vector3 right=TowardsBall(kickDir)*Vector3.right;
        kickingFoot=Vector3.Dot(pos-ball,right)>0?1:0;
        bool close=Level(pos-ball).sqrMagnitude<.027f*.027f;
        scooping=pickUp||!ClearLane(ball,target,false)||!close&&line.magnitude>.29f;
        if(!scooping){
            for(int test=0;test<2;test++){
                var mark=ball-kickDir*ShoeAhead-right*(kickingFoot==0?ShoeSide:-ShoeSide);
                strikeAt=PlayFloor(mark);
                if(Level(strikeAt-mark).magnitude<.001f)break;
                kickingFoot=1-kickingFoot;
                if(test==1)scooping=true;
            }
        }
        // Running round to kick from a narrow pocket would put her
        // between the table and the chair. Approach from the open side.
        if(!scooping&&!close&&!ClearLane(pos,strikeAt,true))scooping=true;
        if(scooping){
            Vector3 near=Level(pos-ball);
            if(near.sqrMagnitude<.00001f)near=-kickDir;
            float best=float.PositiveInfinity;
            for(int j=0;j<32;j++){
                var outward=Quaternion.AngleAxis((j%2==0?1:-1)*((j+1)/2)*11.25f,Vector3.up)*near.normalized;
                var mark=ball+outward*HandAhead;
                var foot=PlayFloor(mark);
                float error=Level(mark-foot).magnitude;
                float cost=error*60+(ClearLane(pos,foot,true)?0:.1f)+Level(pos-foot).magnitude+.009f*(1+Vector3.Dot(outward,kickDir));
                if(cost<best){best=cost;strikeAt=foot;}
            }
            reachDir=Level(ball-strikeAt).normalized;
        }else reachDir=kickDir;
        var here=Level(pos-ball);var goal=Level(strikeAt-ball);
        around=Mathf.Sign(Vector3.SignedAngle(here,goal,Vector3.up));
        passStep=BallStep.LineUp;passTime=0;deltaAtPlan=Level(pos-strikeAt).magnitude;
    }

    // Go around the rim of the snack tray and the side table. Their open
    // sides are different, so first leave a pocket before cutting across.
    Vector3 RouteTo(Vector3 goal){
        if(ClearLane(pos,goal,true))return goal;
        if(SnackTrayOpen&&(pos.z<-.16f||goal.z<-.16f)){
            var side=pos.z<-.16f?pos:goal;
            var gate=new Vector3(side.x<0?-.18f:.13f,0,-.148f);
            if(Level(pos-gate).magnitude>.005f)return gate;
        }
        if(pos.x>.139f||goal.x>.139f){
            var side=pos.x>.139f?pos:goal;
            return new Vector3(.132f,0,side.z<-.116f?-.214f:-.02f);
        }
        return goal;
    }
    bool RunForBall(float dt){
        var ball=evening.Ball;
        Vector3 goal=passStep==BallStep.Chase?PlayFloor(ball+evening.Lead):strikeAt;
        var to=Level(RouteTo(goal)-pos);
        Vector3 here=Level(pos-ball),there=Level(goal-ball);
        float gap=here.magnitude;
        bool lining=passStep==BallStep.LineUp;
        if(lining){
            passTime+=dt;
            if(!checkedHand&&gap<.106f){
                checkedHand=true;
                // Recheck once as she arrives, so an offered hand can
                // move while she runs but can't steer a ball in flight.
                if(Level(evening.Aim()-evening.Target).magnitude>.024f){LineUp();return true;}
            }
            if(!scooping&&passTime>1f+deltaAtPlan/.19f){LineUp(true);return true;}
        }
        if(lining&&!scooping&&gap>.034f&&gap<.145f&&Vector3.Angle(here,there)>43f&&
           Level(Closest(pos,pos+to,ball)-ball).magnitude<.041f){
            // Step around a ball that passed her, instead of running through it.
            var turn=Quaternion.AngleAxis(around*37,Vector3.up)*here.normalized;
            var next=PlayFloor(ball+turn*.056f);
            if(Level(next-pos).magnitude>.006f)to=Level(next-pos);
        }
        var delta=Level(goal-pos);
        if(!lining&&gap<.058f)to=Vector3.zero;
        if(lining&&delta.magnitude<.023f)to=delta;
        float step=Mathf.Min(.203f*dt,to.magnitude);
        float weight=Mathf.Min(1,step/(.146f*dt+.000001f));
        runWeight=Mathf.MoveTowards(runWeight,weight,dt*9);
        var dir=to.sqrMagnitude>.00001f?to.normalized:Level(ball-pos).normalized;
        if(lining&&delta.magnitude<.086f)dir=reachDir;
        if(dir.sqrMagnitude>.01f)facing=Quaternion.RotateTowards(facing,TowardsBall(dir),dt*740);
        if(step>0){
            var after=PlayFloor(pos+to.normalized*step);
            // A pass can begin immediately after she landed at a boundary.
            pos=Vector3.MoveTowards(pos,after,step+.00002f);
            pos.y=FloorHeight(pos);chaseDistance+=step;
        }
        if(!lining||Level(pos-goal).magnitude>.00002f||Quaternion.Angle(facing,TowardsBall(reachDir))>2)return true;
        pos=goal;facing=ballFacing=TowardsBall(reachDir);
        passStep=BallStep.WindUp;passTime=0;
        Feedback("ball",ball,kickDir,.85f);
        return false;
    }
    void EndBallPlay(){
        passStep=BallStep.None;passTime=runWeight=0;
        if(reaction=="ball")reaction=null;
    }
    void MoveForBall(float dt){
        if(!PlayingBall||!CanPlay||Occupied||RiceBusy||TakingBite||makingSpace||ResetItems){
            if(passStep!=BallStep.None)EndBallPlay();
            if(kit==4&&evening&&evening.Passing)evening.Abandon();
            return;
        }
        if(mode==Mode.Walk)Enter(Mode.Idle);
        windowShopping=approaching=false;invitationTime=0;roamWait=Mathf.Max(roamWait,5);
        if(passId!=evening.PlayId||passStep==BallStep.None){
            EndBallPlay();passId=evening.PlayId;passStep=BallStep.Chase;chaseDistance=0;checkedHand=false;
        }
        if(passStep==BallStep.Chase&&!evening.Noticed)return;
        if(passStep==BallStep.Chase&&evening.Ready)LineUp();
        if(passStep==BallStep.Chase||passStep==BallStep.LineUp){
            if(RunForBall(dt))return;
        }
        runWeight=Mathf.MoveTowards(runWeight,0,dt*10);
        passTime+=dt;
        if(scooping)facing=Quaternion.Slerp(ballFacing,TowardsBall(kickDir),Ease((passTime-.41f)/.36f));
        else facing=ballFacing;
        if(passTime>StrikeBeat+.39f){passStep=BallStep.None;runWeight=passTime=0;}
    }
    void BallAction(){
        if(passStep==BallStep.None||!CanPlay||mode!=Mode.Idle)return;
        if(runWeight>0){
            float clock=Mathf.Repeat(chaseDistance/.157f*1.27f,rig.clips[Sprint].length);
            rig.Sample(Sprint,clock,Drop,0,1-runWeight);
            rig.head.localRotation*=Quaternion.Euler(-12*runWeight,0,0);
            Mood(0);
        }
        if(passStep!=BallStep.WindUp&&passStep!=BallStep.Follow)return;
        // Preserve the planted ankle: no jump from an affection celebration
        // or lateral tilt from the upper-body Nudge layer at the strike.
        float t=passTime;
        float blend=Ease(t/.107f)*(1-Ease((t-StrikeBeat-.095f)/.29f));
        root.localRotation=Quaternion.Slerp(root.localRotation,Quaternion.identity,blend);
        root.localPosition=Vector3.Lerp(root.localPosition,new Vector3(0,.000053825f,0),blend);
        if(scooping)ScoopBall(t,blend);else KickBall(t,blend);
        if(passStep==BallStep.WindUp&&t>=StrikeBeat){
            evening.Send(scooping);
            passStep=BallStep.Follow;
        }
    }
    void KickBall(float t,float w){
        int i=kickingFoot;
        float sign=i==0?1:-1;
        var foot=i==0?rig.footA:rig.footB;
        float swing=Ease((t-.098f)/(KickBeat-.098f));
        float follow=Ease((t-KickBeat)/.083f);
        float down=Ease((t-KickBeat-.085f)/.25f);
        float hip=Mathf.Lerp(-9,55,swing)+9*follow;
        float knee=Mathf.Lerp(-38,-18,swing);
        float ankle=Mathf.Lerp(30,-23,swing)-6*follow;
        RotateTo(thigh[i],Quaternion.Euler(hip*(1-down),0,0),w);
        RotateTo(shin[i],Quaternion.Euler(knee*(1-down),0,0),w);
        RotateTo(foot,Quaternion.Euler(ankle*(1-down),0,0),w);
        rig.chest.localRotation*=Quaternion.Euler(-4*w,sign*(7-14*swing)*w,-6*sign*w);
        upper[1-i].localRotation*=Quaternion.Euler(-29*w,0,-sign*24*w);
        tail.localRotation*=Quaternion.Euler(10*w,sign*17*w*swing,0);
    }
    void ScoopBall(float t,float w){
        float bend=Ease(t/GrabBeat);
        float low=Ease((t-GrabBeat)/.185f),high=Ease((t-GrabBeat-.165f)/.185f);
        float extend=Ease((t-.676f)/(ThrowBeat-.676f));
        float a=(52-24*low-28*high)*bend;
        var ankle=rig.footA.position;
        for(int i=0;i<2;i++){
            RotateTo(thigh[i],Quaternion.Euler(a,0,0),w);
            RotateTo(shin[i],Quaternion.Euler(-2*a,0,0),w);
            RotateTo(i==0?rig.footA:rig.footB,Quaternion.Euler(a,0,0),w);
        }
        root.position+=ankle-rig.footA.position;
        RotateTo(rig.chest,Quaternion.Euler(-15*a/52,0,0),w);
        RotateTo(rig.head,Quaternion.Euler(10*a/52+7*extend,0,-4*high),w);
        var center=rig.transform.TransformPoint(0,.0196f+.0154f*low+.014f*high+.012f*extend,
            -.0465f+.0005f*low+.004f*high-.007f*extend);
        if(passStep==BallStep.WindUp&&t>=GrabBeat){
            if(!evening.Locked)ToySound(StudyFoley.GiftTake,center,.114f);
            evening.CarryBall(center);
        }
        for(int k=0;k<2;k++){
            var goal=center+facing*new Vector3((k==0?1:-1)*(.012f+.001f*(low+high-extend)),
                .011f-.004f*low-.002f*high-.004f*extend,.0207f+.001f*low+.0002f*high+.0006f*extend);
            var u=upper[k];var reach=goal-u.position;
            float span=lower[k].localPosition.magnitude+mitts[k].localPosition.magnitude-.00023f;
            float grip=Ease(t/.257f)*w;
            u.position+=reach.normalized*Mathf.Clamp(reach.magnitude-span,0,.003f)*grip;
            ReachAcross(k,u.parent.InverseTransformPoint(goal)-u.localPosition,grip);
            RotateTo(mitts[k],Quaternion.identity,grip);
        }
    }
 }
}
