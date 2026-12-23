// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;

namespace ArPet.Whale {
 public sealed partial class WhaleStudy {
    enum Aside { None, Shift, Dream, Fold, Inspect, Salute, Peckish }
    Aside interlude;
    int quietIndex;
    float quietFor,asideAge,asideMix;
    bool saluted;

    // This layer never owns the lower body or the locomotion clock. A hand
    // at her face takes priority over every incidental action, including a
    // station greeting. Lifting and falling bypass the layer entirely.
    void Repertoire(float dt){
        if(ResetItems||InTransit||mode==Mode.Held||command)ClearReplies();
        if(!OnTrain||segmentTime>5)saluted=false;
        if(RiceBusy||mode!=Mode.Idle||!CanPlay||ResetItems||InTransit){
            interlude=Aside.None;
            asideAge=asideMix=quietFor=0;
            return;
        }
        if(reaction!=null){
            FinishGesture(ReactionAge);
            if(ReplyActive)FollowThrough(ReactionAge);
            interlude=Aside.None;
            asideAge=asideMix=quietFor=0;
            return;
        }
        bool free=kit<0&&!recordDance&&danceMix<.001f&&nearHand==null&&!Occupied&&
                   (!windowShopping||age>1.04f)&&!voice.Recording&&global>sootheUntil&&roamWait>.61f;
        quietFor=free?quietFor+dt:0;
        if(food && food.Satiety>35)askedForRice=false;
        if(interlude==Aside.None&&free){
            if(OnTrain&&!saluted&&segmentTime>.19f&&segmentTime<2.4f){
                interlude=Aside.Salute;saluted=true;
            }else if(WantLunch&&quietFor>1.4f&&roamWait>4.2f){
                interlude=Aside.Peckish;askedForRice=true;
            }else if(quietFor>(windowShopping?1.42f:4.4f)){
                var candidate=(Aside)(1+quietIndex%4);
                // After a walk, let her settle and look around first. Leave
                // enough time to relax before the next footstep.
                if(roamWait>(candidate==Aside.Dream?5.28f:4.19f)&&(!windowShopping||age<4)){
                    interlude=candidate;
                    quietIndex=(quietIndex+1)%4;
                }
            }
            if(interlude!=Aside.None){asideAge=0;quietFor=0;}
        }
        if(interlude==Aside.None)return;
        asideAge+=dt;
        bool welcome=interlude==Aside.Salute;
        float span=welcome?2.22f:interlude==Aside.Dream?4.72f:3.71f;
        if(asideAge>=span){interlude=Aside.None;asideMix=quietFor=0;return;}
        asideMix=Mathf.MoveTowards(asideMix,free?1:0,dt*(free?3.1f:9));
        if(!free&&asideMix<=0){interlude=Aside.None;quietFor=0;return;}
        float u=asideAge/span;
        float w=Ease(asideMix)*Ease(u/.208f)*Ease((1-u)/.245f);
        float pulse=Mathf.Sin(u*Mathf.PI*2);
        switch(interlude){
            case Aside.Peckish:
                HungryPose(u,w);
                break;
            case Aside.Shift:
                ReadTake("ChangeWeight",u);
                BlendTake(.63f*w,.64f*w,.49f*w);
                rig.chest.localRotation*=Quaternion.Euler(0,2*w,5*w*pulse);
                rig.head.localRotation*=Quaternion.Euler(0,0,-2.2f*w*pulse);
                break;
            case Aside.Dream:
                ReadTake("Daydream",u);
                BlendTake(.58f*w,.73f*w,.58f*w);
                rig.head.localRotation*=Quaternion.Euler(4*w,0,-5.6f*w);
                fringe.localRotation*=Quaternion.Euler(-4*w,0,3*w);
                break;
            case Aside.Fold:
                ReadTake("FoldSleeves",u);
                BlendTake(.49f*w,.59f*w,.77f*w);
                for(int i=0;i<2;i++)ReachAcross(i,new Vector3(i==0?-.004f:.004f,i==0?.003f:-.004f,-.018f),.64f*w);
                rig.head.localRotation*=Quaternion.Euler(-7*w,0,4*w);
                break;
            case Aside.Inspect:
                ReadTake("Akimbo",u);
                BlendTake(.57f*w,.68f*w,.78f*w);
                rig.head.localRotation*=Quaternion.Euler(2*w,12*pulse*w,-3*w);
                break;
            case Aside.Salute:
                ReadTake("Conductor",u);
                BlendTake(.26f*w,.33f*w,.74f*w);
                rig.head.localRotation*=Quaternion.Euler((3+6*pulse)*w,-4*w,6*w);
                break;
        }
        tail.localRotation*=Quaternion.Euler(-3*w,(welcome?16:7)*w*Mathf.Sin(asideAge*(welcome?7.4f:3.7f)),0);
    }

    Look AsideLook(Look other){
        if(other!=Look.Idle||interlude==Aside.None||asideMix<.58f)return other;
        if(interlude==Aside.Salute&&asideAge>.46f&&asideAge<1.72f)return asideAge<.77f?Look.Wonder:Look.Soft;
        if(interlude==Aside.Dream&&asideAge>1&&asideAge<3.84f)return asideAge<2.11f?Look.Drowsy:Look.Sigh;
        if(interlude==Aside.Fold&&asideAge>.55f&&asideAge<2.73f)return Look.Think;
        if(interlude==Aside.Inspect&&asideAge>.4f&&asideAge<2.73f)return Look.Wait;
        if(interlude==Aside.Peckish&&asideAge>.56f&&asideAge<3.21f)return asideAge<1.84f?Look.Think:Look.Wait;
        return other;
    }

    void FinishGesture(float t){
        float env=Ease(t/.102f)*Ease((duration-t)/.246f);
        if(env<.0001f)return;
        bool mirror=Vector3.Dot(spot-PetHead,rig.transform.right)>0;
        switch(reaction){
            case "butterfly":case "flower":
                GardenPose(t,env,mirror);break;
            case "feed":case "cup":{
                // Only the pickup precedes the original mouth-contact solver.
                float w=env*(1-Ease((t-.112f)/.157f));
                if(w>0){
                    ReadTake("Accept",.46f+.42f*Ease(t/.34f));
                    BlendTake(.23f*w,.13f*w,.29f*w,0,mirror,true);
                }
                if(reaction=="feed"){
                    float chew=Ease((t-.29f)/.09f)*(1-Ease((t-.74f)/.13f));
                    float bounce=chew*Mathf.Sin(24*(t-.321f));
                    locks.localRotation*=Quaternion.Euler(-2*bounce,0,3*chew);
                    tailTip.localRotation*=Quaternion.Euler(8*bounce,0,0);
                }
                break;
            }
            case "block":{
                float w=Ease((t-.33f)/.28f)*env;
                if(w>0){
                    ReadTake("Offer",Mathf.InverseLerp(.23f,.98f,t)*.68f);
                    BlendTake(.42f*w,.19f*w,.56f*w,0,mirror,true);
                }
                if(kit==5&&stars&&stars.Embracing){
                    float hold=Ease((t-.024f)/.177f)*(1-Ease((t-.991f)/.16f));
                    for(int i=0;i<2;i++){
                        Vector3 target=upper[i].parent.InverseTransformPoint(stars.BlockGrip(i));
                        ReachAcross(i,target-upper[i].localPosition,hold);
                    }
                }
                break;
            }
            case "ball":{
                float w=env*Ease(t/.22f)*(1-Ease((t-.46f)/.38f));
                ReadTake("Nudge",Mathf.InverseLerp(.07f,.85f,t));
                BlendTake(.56f*w,.24f*w,.59f*w,0,mirror,true);
                break;
            }
            case "slap":case "punch":{
                float w=env*Ease((t-.362f)/.306f);
                if(w>0){
                    ReadTake("Wilt",Mathf.InverseLerp(.30f,duration,t));
                    BlendTake(.59f*w,.42f*w,.61f*w,0,mirror);
                    tailTip.localRotation*=Quaternion.Euler(9*w,0,0);
                }
                break;
            }
        }
    }
 }
}
