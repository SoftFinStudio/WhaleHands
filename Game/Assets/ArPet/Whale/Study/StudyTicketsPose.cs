// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;

namespace ArPet.Whale {
    public sealed partial class WhaleStudy {
        float ticketFocus,ticketYaw,ticketLift;
        bool ticketCheer,ticketMirror;
        int TicketFeeling=>kit==7&&OnTrain&&tickets&&CanPlay&&mode==Mode.Idle&&reaction==null&&!ResetItems?
            tickets.Feeling:0;
        float TicketFeelingTime=>TicketFeeling==0?0:tickets.FeelingTime*MotionRate;

        internal void WatchTickets(){
            if(!OnTrain||!CanPlay||reaction!=null)return;
            if(mode==Mode.Walk)Enter(Mode.Idle);
            approaching=windowShopping=false;invitationTime=0;
            roamWait=Mathf.Max(roamWait,4);
        }
        internal void TicketImprint(bool completed){
            WatchTickets();Share("stamp");
            ticketMirror=rig.chest.InverseTransformPoint(tickets.Goal).x>0;
            if(!completed||!CanPlay||MicBusy)return;
            food.Respond("ticket",PetHead,1);
            Remember("album");
            ticketCheer=true;
        }
        // The source arms are adult length. Transfer rotations and the short
        // shoulder lever independently, preserving her actual elbow and cuff.
        void TicketSleeve(int i,float weight,bool mirror=false){
            if(weight<=0)return;
            int bone=2+5*i;
            RotateTo(upper[i],SourceJoint(bone,mirror),weight);
            RotateTo(lower[i],SourceJoint(bone+1,mirror),weight);
            RotateTo(mitts[i],SourceJoint(12+2*i,mirror),weight);
            var lever=Vector3.right*(i==0?.0042f:-.0042f);
            var at=socketRest[i]+SourceJoint(13+2*i,mirror)*lever-lever;
            upper[i].localPosition=Vector3.Lerp(upper[i].localPosition,at,weight);
        }
        void ShowTicketMark(float hit,float weight){
            float reach=weight*Ease((hit-.26f)/.25f)*(1-Ease((hit-.82f)/.32f));
            if(reach<=0||!motionClips.ContainsKey("Show"))return;
            var mark=tickets.Goal;
            int side=ticketMirror?0:1;
            ReadTake("Show",Mathf.Lerp(.07f,.91f,Mathf.InverseLerp(.26f,1.14f,hit)));
            TicketSleeve(side,.91f*reach,ticketMirror);
            // Point the existing sleeve at the paper below eye level. Keep
            // the recorded elbow flexion and limit the shoulder correction.
            var shoulder=upper[side];
            var aim=Quaternion.FromToRotation(mitts[side].position-shoulder.position,mark-shoulder.position);
            shoulder.rotation=Quaternion.RotateTowards(Quaternion.identity,aim,24*reach)*shoulder.rotation;
        }
        void ProudOfTickets(float hit,float weight){
            float invite=Ease((hit-.23f)/.24f)*(1-Ease((hit-.55f)/.29f));
            if(invite>0){
                ReadTake("Invite",Mathf.InverseLerp(.23f,.84f,hit)*.37f);
                BlendTake(.18f*invite,.08f*invite,.54f*invite);
            }
            if(weight<=0||!motionClips.ContainsKey("Pride"))return;
            ReadTake("Pride",Mathf.Lerp(.04f,.96f,Mathf.InverseLerp(.39f,1.79f,hit)));
            BlendTake(.29f*weight,.09f*weight,0);
            TicketSleeve(1,.93f*weight);
            TicketSleeve(0,.88f*weight*Ease((hit-.49f)/.34f));
        }
        void TicketPose(float dt){
            if(kit!=7||!OnTrain||!tickets||mode!=Mode.Idle||!CanPlay||ResetItems||reaction!=null){
                ticketCheer=false;ticketFocus=ticketYaw=ticketLift=0;
                return;
            }
            float hit=tickets.HitAge*MotionRate, miss=tickets.MissAge*MotionRate;
            if(ticketCheer&&hit>.30f){
                if(hit<.53f&&!MicBusy&&global>=sayAfter){Say("ok",.42f);sayAfter=global+2.8f;}
                ticketCheer=false;
            }
            bool engaged=tickets.Active;
            if(engaged)roamWait=Mathf.Max(roamWait,2);
            ticketFocus=Mathf.MoveTowards(ticketFocus,engaged?1:0,dt*(engaged?5.5f:3.7f));
            if(ticketFocus<=0)return;
            float w=Ease(ticketFocus);
            float finish=tickets.Count==3?Ease((hit-.39f)/.34f)*(1-Ease((hit-1.34f)/.45f)):0;
            float nod=Mathf.Sin(Mathf.PI*Ease((hit-.13f)/.51f));
            float hmm=Ease((miss-.17f)/.26f)*(1-Ease((miss-.65f)/.44f));
            float browse=TicketFeeling==5?Ease((TicketFeelingTime-.18f)/.36f)*(1-Ease((TicketFeelingTime-.91f)/.34f)):0;
            var focus=TicketFeeling==5?tickets.Page:TicketFeeling==2?tickets.Goal:tickets.Grip;
            var direction=Quaternion.Inverse(facing)*(focus-PetHead);
            float yaw=Mathf.Clamp(Mathf.Atan2(-direction.x,Mathf.Max(.066f,-direction.z))*Mathf.Rad2Deg,-41,41);
            float follow=1-Mathf.Exp(-dt*11);
            ticketYaw=Mathf.Lerp(ticketYaw,yaw*(1-finish),follow);
            ticketLift=Mathf.Lerp(ticketLift,Mathf.InverseLerp(.044f,.102f,tickets.Grip.y),follow);
            float tilt=(6+10*hmm-8*finish-14*browse)*w;
            float pitch=(-15+12*ticketLift-10*nod+17*finish+9*browse)*w;
            rig.chest.localRotation*=Quaternion.Euler(-3*nod*w,.31f*ticketYaw*w,2*w);
            rig.head.localRotation*=Quaternion.Euler(pitch,.69f*ticketYaw*w,tilt);
            fringe.localRotation*=Quaternion.Euler(-pitch*.39f,0,-tilt*.48f);
            float sweep=Mathf.Sin(MotionClock*4.6f);
            tail.localRotation*=Quaternion.Euler(-8*w,(8+13*finish)*sweep*w,-5*nod*w);
            tailTip.localRotation*=Quaternion.Euler(10*sweep*w,0,0);
            // She lifts a mitten with the stamp, then makes a small matching
            // downstroke. Her feet stay attached to the normal train pose.
            float tap=(20+48*ticketLift+17*(1-nod))*w;
            upper[0].localRotation*=Quaternion.Euler(tap,22*w,14*w);
            lower[0].localRotation*=Quaternion.Euler(.38f*tap,-15*w,0);
            upper[1].localRotation*=Quaternion.Euler(17*w,-12*w,-16*w);
            if(nod>.01f&&finish<.1f){
                ReadTake("Tap",Mathf.InverseLerp(.13f,.64f,hit));
                BlendTake(.33f*nod,.11f*nod,.52f*nod);
            }else if(hmm>.01f){
                ReadTake("Shrug",Mathf.InverseLerp(.14f,1.08f,miss));
                BlendTake(.24f*hmm,.17f*hmm,.64f*hmm);
            }else if(browse>.01f){
                ReadTake("Hold",Mathf.InverseLerp(.18f,1.24f,TicketFeelingTime));
                BlendTake(.22f*browse,.04f*browse,.74f*browse);
            }
            if(TicketFeeling==2)ShowTicketMark(hit,w);
            if(TicketFeeling==4)ProudOfTickets(hit,w*finish);
            if(w>.3f){
                if(finish>.18f||nod>.62f)Mood(1);
                else if(hmm>.3f)Mood(2);
                else if(ticketLift>.63f)Mood(5);
            }
        }
    }
}
