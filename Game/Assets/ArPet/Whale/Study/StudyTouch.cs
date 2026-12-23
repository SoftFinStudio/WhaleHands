// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
namespace ArPet.Whale {
 public sealed partial class WhaleStudy {
    Vector3? nearHand;
    Vector3 gaze,hitDirection,spot;
    string reaction;
    float sootheUntil,started,duration,power,swatAfter,reactAfter,sayAfter,loveAfter;
    float Affinity=>food?food.Affection01:.3f;
    float invitationTime,inviteAgain;
    bool approaching;
    // A still, outstretched hand is an invitation only after there is trust.
    // A held snack, on the other hand, gets her attention even when she is shy.
    void Invitation(float dt){
        Vector3? target=null;
        bool offer=false;
        foreach(var p in paws){
            if(!p.tracked)continue;
            if(p.held!=null&&p.held.StartsWith("food",System.StringComparison.Ordinal)){
                if(p.pinch.y>.047f&&Vector3.Distance(PetHead,p.pinch)<.23f){
                    target=p.pinch;offer=true;break;
                }
            }else if(!p.mouse&&p.held==null&&!p.closed&&!(kit==2&&garden.Inviting(p.side))&&p.palmSpeed.sqrMagnitude<.0036f&&
                     p.palm.y>.067f&&p.palm.y<.185f&&Vector3.Distance(PetHead,p.palm)<.20f&&Affinity>=.65f)
                target=p.palm;
        }
        if(!target.HasValue||reaction!=null||command){
            invitationTime=0;
            if(mode==Mode.Idle)approaching=false;
            return;
        }
        Vector3 v=target.Value-pos;v.y=0;
        float stop=offer?.072f:.056f;
        if(v.magnitude<stop+.024f||offer&&mode==Mode.Walk&&!approaching){
            if(mode==Mode.Walk)Enter(Mode.Idle);
            roamWait=Mathf.Max(roamWait,3);windowShopping=false;
            approaching=false;invitationTime=0;
            return;
        }
        if(mode!=Mode.Idle||global<inviteAgain)return;
        if((invitationTime+=dt)<(offer?.53f:1.1f))return;
        invitationTime=0;
        var to=OpenFloor(pos+Vector3.ClampMagnitude(v-v.normalized*stop,.114f));
        float dist=(to-pos).magnitude;
        if(dist<.023f)return;
        inviteAgain=global+3.5f;
        destination=to;approaching=true;moveTime=dist/.081f;Enter(Mode.Walk);
    }
    static Vector3 Closest(Vector3 a,Vector3 b,Vector3 q){
        var line=b-a;
        return a+line*Mathf.Clamp01(Vector3.Dot(q-a,line)/Mathf.Max(1e-9f,line.sqrMagnitude));
    }
    // Test the swept palm against a smaller volume than the touch shell.
    // The high hairline is reserved for pats, even during a quick stroke.
    void Touch(StudyPaw hand,float dt){
        var head=PetHead;
        Vector3 tip=hand.index;
        if(hand.mouse&&mouseStill>.39f||hand.closed||!hand.continuous){
            hand.touchAge=hand.touchDistance=0;hand.touching=false;return;
        }
        if(BrushCheek(hand,dt))return;
        float dp=Vector3.Distance(hand.palm,head);
        float di=Vector3.Distance(tip,head);
        Vector3 nearest=dp<di?hand.palm:tip;
        if(!hand.mouse)for(int j=12;j<=20;j+=4)
            if((hand.joints[j]-head).sqrMagnitude<(nearest-head).sqrMagnitude)nearest=hand.joints[j];
        if((nearest-head).sqrMagnitude<.17f*.17f&&(!nearHand.HasValue||
            (nearest-head).sqrMagnitude<(nearHand.Value-head).sqrMagnitude))nearHand=nearest;
        Vector3 speed=hand.palmSpeed;var delta=hand.palm-hand.oldPalm;
        Vector3 contact=Closest(hand.oldPalm,hand.palm,head);
        Vector3 sideways=Vector3.ProjectOnPlane(speed,Vector3.up);
        float horizontal=sideways.magnitude;
        bool cross=horizontal>(hand.mouse?.83f:.66f)&&horizontal>Mathf.Abs(speed.y)*1.35f&&
            Mathf.Abs(Vector3.Dot(sideways,cam.transform.right))>horizontal*.58f;
        bool incoming=Vector3.Dot(delta.normalized,(head-hand.oldPalm).normalized)>.33f;
        bool open=hand.mouse||Vector3.Distance(hand.joints[16],hand.joints[0])>.055f;
        if(open&&cross&&incoming&&hand.touchAge<.061f&&global>swatAfter&&(contact-head).sqrMagnitude<.05f*.05f&&
            contact.y<head.y+.018f&&contact.y>head.y-.038f&&delta.magnitude>.0018f){
            Feedback("slap",contact,speed,Mathf.InverseLerp(.55f,1.65f,horizontal)*.68f+.32f);
            hand.touching=false;return;
        }
        bool crown=false;
        var touchPoint=nearest;
        for(int i=0;i<5;i++){
            Vector3 p=i==0?hand.palm:hand.joints[4+4*i];
            if(RiceWorn){
                // Brushing the side of the lid to take it off is not a pat.
                var top=basin.Root.InverseTransformPoint(p);
                if(top.y<-.017f||top.y>.010f||top.x*top.x+top.z*top.z>.032f*.032f)continue;
                crown=true;touchPoint=p;break;
            }
            if((p-head).sqrMagnitude<.061f*.061f&&p.y>head.y+.018f){
                crown=true;touchPoint=p;break;
            }
        }
        if(crown){
            hand.freeAge=0;hand.touchAge+=dt;
            var path=Vector3.ProjectOnPlane((hand.index-hand.oldIndex+delta)*.5f,Vector3.up);
            if(path.magnitude>dt*.029f)hand.touchDistance+=Mathf.Min(.007f,path.magnitude);
            if(hand.touchAge>.095f&&hand.touchDistance>.013f&&global>reactAfter){
                Feedback("pet",touchPoint,speed,.74f);
                hand.touchDistance=0;hand.touchAge=.08f;
            }
        }else if((hand.freeAge+=dt)>.075f)hand.touchAge=hand.touchDistance=0;
        bool hit=di<.049f||dp<.05f;
        bool body=Vector3.Distance(PetChest,tip)<.033f;
        if(!crown&&(body||hit)&&!hand.touching&&global>reactAfter&&
               (tip-hand.oldIndex).magnitude>.00024f&&horizontal<.53f){
            Feedback(body||di>dp?"tap":"poke",nearest,speed,.51f);
        }
        hand.touching=hit||body||crown||(hand.touching&&di<.061f);
    }
    internal void FinishSnack(string id){
        // Update both numbers before publishing this event to the companion.
        bool filling=food.Taste(id)>0;
        food.Respond("feed",LipSurface,1,filling);
        Share("snack");
    }
    public void Feedback(string kind,Vector3 point,Vector3 v,float power01=1){
        if(!CanPlay||RiceBusy)return;
        if(kind=="pet"&&ReplyActive&&(reply==Reply.Comfort||reply==Reply.Cuddle||reply==Reply.Praise)&&
           ReactionAge<duration-.09f){
            spot=Vector3.Lerp(spot,point,.38f);
            return;
        }
        bool repel=kind=="slap"||kind=="punch";
        if(repel&&global<swatAfter)return;
        bool gift=kind=="feed"||kind=="cup"||kind=="block"||kind=="ring"||kind=="ball";
        if(!repel&&!gift&&global<reactAfter)return;
        if(mode==Mode.Walk)Enter(Mode.Idle);
        approaching=false;invitationTime=0;
        windowShopping=false;roamWait=Mathf.Max(roamWait,5);
        power=Mathf.Clamp01(power01);
        spot=point;
        hitDirection=Vector3.ProjectOnPlane(v,Vector3.up);
        if(hitDirection.sqrMagnitude<.0001f)hitDirection=Vector3.ProjectOnPlane(PetHead-point,Vector3.up);
        hitDirection.Normalize();
        reaction=kind;started=global;
        duration=kind switch{
            "feed"=>1.37f,"pet"=>1.17f,"slap"=>1.48f,"punch"=>1.18f,
                "love"=>1.75f,"butterfly"=>power<.2f?2.78f:2.08f,"flower"=>1.28f,"block"=>1.52f,
            "poke"=>.79f,"tap"=>.64f,_=>1.05f
        };
        ContinueGesture(kind);
        sootheUntil=global+duration/MotionRate+.36f;
        reactAfter=global+(repel?.86f:kind=="feed"?1.03f:kind=="pet"?.71f:.51f);
        if(repel)swatAfter=global+.94f;
        // The presentation can start on release. Credit the food only
        // when the held portion actually reaches her mouth.
        if(kind!="feed")food.Respond(kind,point,power);
        switch(kind){
            case "pet":
                if(RiceWorn&&!ReplyActive)TapHat();
                else Share(reply==Reply.Comfort?"comfort":"pat");
                break;
            case "poke":case "tap":pokePending=global+.58f;break;
            case "cup":Share("cup");break;
            case "butterfly":Share("butterfly");break;
        }
        if(global>sayAfter||repel||kind=="feed"){
            string clip=kind switch{
                "slap" or "punch"=>"dizzy","feed"=>"done",
                "butterfly" when power>.2f=>"want",
                "pet" or "love"=>"ok","bubble" or "flower" or "spring"=>"want",_=>"curious"
            };
            if(!Breathing)Say(clip,repel?.62f:.49f);
            sayAfter=global+2.4f;
        }
        GiftSound(kind,point);
    }
    // Applied to a newly sampled pose every frame. The movement layer never
    // modifies the animation source, the grip origin or the speech state machine.
    void Act(float dt){
        if(mode!=Mode.Idle||!CanPlay){reaction=null;gaze=Vector3.zero;return;}
        float t=ReactionAge;
        if(reaction!=null&&t>=duration)reaction=null;
        var head=PetHead;
        Vector3? watch=nearHand;
        bool offering=false;
        foreach(var paw in paws){
            if(!paw.tracked||paw.held==null||!paw.held.StartsWith("food",System.StringComparison.Ordinal))continue;
            if(Vector3.Distance(paw.pinch,head)<.21f){watch=paw.pinch;offering=true;}
        }
        if(reaction==null&&watch.HasValue&&Affinity>=.65f&&global>loveAfter&&!Occupied){
            if((head-watch.Value).sqrMagnitude<.09f*.09f){
                loveAfter=global+17;Feedback("love",watch.Value,Vector3.zero);t=0;
            }
        }
        Vector3 target=Vector3.zero;
        if(reaction=="butterfly"&&kit==2&&garden&&garden.Perched)spot=garden.Visitor;
        if(reaction!=null)watch=spot;
        if(watch.HasValue){
            var local=Quaternion.Inverse(facing)*(watch.Value-head);
            target.x=Mathf.Clamp(local.y*180,-10,12);
            float turn=WatchingToy?39:25;
            target.y=Mathf.Clamp(-local.x*230,-turn,turn);
            target.z=Mathf.Clamp(local.x*72,-6,6);
            if(offering&&reaction==null)Mood(3);
        }
        gaze=Vector3.Lerp(gaze,target,1-Mathf.Exp(-dt*10));
        rig.head.localRotation*=Quaternion.Euler(gaze);
        // Once familiar she tilts towards a hovering finger. At the two
        // highest stages a waiting open hand also becomes an invitation.
        if(reaction==null){
            if(watch.HasValue&&food.StageIndex>=2&&!offering){
                float near=1-Ease((Vector3.Distance(watch.Value,head)-.05f)/.105f);
                float tilt=Mathf.Clamp(Vector3.Dot(watch.Value-head,rig.transform.right)*120,-8,8);
                rig.head.localRotation*=Quaternion.Euler(0,0,near*tilt);
                tail.localRotation*=Quaternion.Euler(0,near*18*Mathf.Sin(MotionClock*8.4f),0);
                if(food.StageIndex==4){
                    float welcome=near*(.86f+.14f*Mathf.Sin(MotionClock*8));
                    for(int i=0;i<2;i++)upper[i].localRotation*=Quaternion.Euler(58*welcome,0,(i==0?18:-18)*welcome);
                    if(near>.6f)Mood(1);
                }
            }
            return;
        }
        float a=Ease(t/.115f)*Ease((duration-t)/.31f);
        float beat=Mathf.Sin(t*11),side=Vector3.Dot(spot-head,rig.transform.right)>=0?1:-1;
        float arm=0,spread=0,nod=0,roll=0,tiltBody=0,sway=0,bounce=0,alternate=0,lean=0;
        int expression=2;
        switch(reaction){
            case "slap":case "punch":{
                float amp=Mathf.Lerp(.68f,1.1f,power);
                float kick=Ease(t/.071f)*Mathf.Exp(-t*4.7f);
                float d=Vector3.Dot(hitDirection,rig.transform.right)>=0?1:-1;
                float recoil=(kick*1.43f+.24f*a)*amp;
                var shift=hitDirection*(.032f*recoil*(1.25f-Affinity*.49f));
                root.position+=shift;
                tiltBody=-d*13*recoil;nod=9*recoil;
                roll=-d*(18*recoil+4*beat*a);
                arm=56*recoil;spread=25*recoil;
                bounce=.005f*amp*Mathf.Max(0,Mathf.Sin(Mathf.Min(Mathf.PI,t*15)));
                expression=t<.15f?9:t<.49f&&power>.72f?10:6;
                break;}
            case "feed":
                float chew=Mathf.Sin(t*24);
                nod=(-8+5*chew)*a;roll=3*beat*a;
                arm=67*a;spread=-9*a;
                bounce=.0018f*a*(chew+1);sway=11*beat*a;
                expression=t<.295f?3:t<.53f?4:1;break;
            case "love":case "pet":
                bool cuddle=reaction=="love";
                nod=(6+3*beat)*a;roll=(side*7+Mathf.Sin(t*7)*6)*a;
                tiltBody=side*3*a;
                arm=(cuddle?62:13+Affinity*29)*a;spread=(cuddle?21:7)*a;
                bounce=a*(.0021f*beat+(cuddle?.004f:-.0008f));
                sway=17*Mathf.Sin(t*14)*a;
                expression=Affinity<.15f&&t<.45f?2:1;break;
            case "tap":case "poke":
                nod=-7*a;roll=-side*10*a;arm=22*a;
                expression=t<.10f?9:reaction=="poke"?4:2;break;
            case "spring":case "bubble":{
                var pose=PlayPose(t,dt,a);
                arm=pose.arm;spread=pose.spread;alternate=pose.alternate;
                nod=pose.nod;roll=pose.roll;tiltBody=pose.roll*.44f;lean=pose.lean;
                sway=pose.sway;bounce=pose.bounce;expression=pose.mood;
                break;}
            case "butterfly":
                // No hops when the butterfly has landed. GardenPose uses
                // the upper body only and keeps both shoes on the ground.
                expression=t<.34f?2:power>.35f?1:3;break;
            case "flower":
                nod=10*a;roll=side*7*a;arm=(55+17*beat)*a;spread=11*a;
                bounce=power<.42f?.005f*a*Mathf.Max(0,Mathf.Sin(t*8)):0;sway=11*beat*a;
                expression=t<.34f?2:8;break;
            case "ring":
                nod=16*a;arm=62*a;spread=26*a;roll=9*beat*a;
                bounce=.017f*Mathf.Max(0,Mathf.Sin(t*7))*a;sway=25*beat*a;
                expression=t<.34f?3:1;break;
            case "cup":
                nod=(7+Mathf.Sin(t*20)*3)*a;arm=61*a;spread=-14*a;
                expression=t<.5f?5:1;break;
            case "block":
                nod=-10*a;arm=60*a;spread=-26*a;roll=3*a*beat;
                sway=10*beat*a;expression=t<.38f?2:1;break;
            case "ball":
                nod=-10*a;arm=70*a;spread=-6*a;roll=side*7*beat*a;tiltBody=side*5*a;
                sway=17*beat*a;expression=t<.23f?2:1;break;
            default:
                nod=8*beat*a;roll=side*6*a;arm=(40+19*beat)*a;spread=16*a;
                bounce=.006f*a*Mathf.Max(0,Mathf.Sin(t*9));sway=20*beat*a;
                expression=t<.35f?2:1;break;
        }
        if(food.StageUp01>0&&reaction!="slap"&&reaction!="punch"){
            float rise=(1-food.StageUp01)*1.55f;
            // Finish the first bite before the little celebratory bounce.
            float wave=Mathf.Clamp01((rise-.38f)/.59f);
            float spring=Mathf.Sin(wave*Mathf.PI)*a;
            arm+=28*spring;spread+=21*spring;roll+=7*spring;
            sway+=24*spring*Mathf.Sin(wave*Mathf.PI*2);
            bounce+=.011f*spring*spring;
            if(wave>.3f)expression=1;
        }
        root.localPosition+=Vector3.up*bounce;
        root.localRotation*=Quaternion.Euler(lean,0,tiltBody);
        rig.head.localRotation*=Quaternion.Euler(nod,0,roll);
        fringe.localRotation*=Quaternion.Euler(-nod*.58f,0,-roll*.45f);
        tail.localRotation*=Quaternion.Euler(-arm*.15f,sway,0);
        tailTip.localRotation*=Quaternion.Euler(sway*.82f,0,0);
        for(int i=0;i<2;i++){
            float sign=i==0?1:-1;
            float reach=arm+sign*alternate;
            if(WatchingToy){
                // Her resting sleeves point outwards. Turn the palm forward
                // before spreading, or the higher arm folds behind her hair.
                float around=sign*(.38f*reach-.34f*spread);
                upper[i].localRotation*=Quaternion.Euler(.82f*reach,around,sign*.40f*spread);
                lower[i].localRotation*=Quaternion.Euler(reach*.36f,sign*reach*.09f,0);
                float tuck=Mathf.Clamp01(bounce/.014f)*(1+.27f*sign*Mathf.Sin(9*t));
                thigh[i].localRotation*=Quaternion.Euler(12*tuck,0,0);
                shin[i].localRotation*=Quaternion.Euler(-25*tuck,0,0);
                continue;
            }
            upper[i].localRotation*=Quaternion.Euler(reach,0,sign*spread);
            lower[i].localRotation*=Quaternion.Euler(reach*.37f,-sign*reach*.24f,0);
        }
        ReactTake(t,a,side);
        if(t<duration-.079f)Mood(expression);
    }
 }
}
