// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;

namespace ArPet.Whale {
 public sealed partial class WhaleStudy {
    // One recent event gives the next gesture context. These short local
    // windows do not change the saved relationship, hit tests or voice queue.
    enum Reply { None, Comfort, Peek, Satisfied, Praise, Cuddle }
    Reply reply;
    string lastKind,replyKind;
    float lastEvent,replyStart;
    bool stillTearful;
    bool ReplyActive=>reply!=Reply.None&&reaction==replyKind&&started==replyStart&&mode==Mode.Idle;
    void ClearReplies(){
        lastKind=replyKind=null;
        lastEvent=replyStart=-100;
        reply=Reply.None;
    }
    void Remember(string kind){
        lastKind=kind;lastEvent=global;
    }
    void ContinueGesture(string kind){
        float since=global-lastEvent;
        stillTearful=(lastKind=="slap"||lastKind=="punch")&&since<1.58f;
        bool pat=kind=="pet"||kind=="love";
        reply=Reply.None;
        if(pat&&(lastKind=="slap"||lastKind=="punch"||lastKind=="fall"||lastKind=="startle")&&since<6.5f)
            reply=Reply.Comfort;
        else if(pat&&lastKind=="album"&&since<7.5f)
            reply=Reply.Praise;
        else if(pat&&(lastKind=="pet"||lastKind=="love")&&since<3.3f)
            reply=Reply.Cuddle;
        else if(kind=="cup"&&lastKind=="feed"&&since<9.5f)
            reply=Reply.Satisfied;
        else if((kind=="poke"||kind=="tap")&&(lastKind=="poke"||lastKind=="tap")&&since<2.75f)
            reply=Reply.Peek;
        replyKind=kind;replyStart=global;
        if(reply!=Reply.None){
            duration=reply switch {
                Reply.Comfort=>1.84f,Reply.Peek=>1.14f,Reply.Satisfied=>1.48f,
                Reply.Praise=>1.65f,_=>1.55f
            };
            if(check)Debug.Log($"STUDY_REPLY {lastKind}>{kind} {reply} dt={since:F3}");
        }
        Remember(kind);
    }
    Look ReplyLook(float t)=>reply switch{
        Reply.Comfort=>t<.217f?(stillTearful?Look.Hurt:Look.Wonder):t<.498f?Look.Wait:t<.885f?Look.Closed:t<1.21f?Look.Sigh:Look.Warm,
        Reply.Peek=>t<.103f?Look.Closed:t<.35f?Look.Pout:t<.629f?Look.Think:t<.96f?Look.Wonder:Look.Wait,
        Reply.Satisfied=>t<.15f?Look.LeanIn:t<.61f?Look.Sip:t<.76f?Look.Closed:t<1.06f?Look.Sigh:Look.Finish,
        Reply.Praise=>t<.156f?Look.Wait:t<.389f?Look.Wonder:t<.93f?Look.Proud:Look.Warm,
        Reply.Cuddle=>t<.30f?Look.Soft:t<.726f?Look.Closed:t<1.23f?Look.Warm:Look.Finish,
        _=>Look.Idle
    };
    // A reply is a second phrase, layered on the original accepted touch.
    // No root movement or translation of the contact target takes place.
    void FollowThrough(float t){
        float w=Ease(t/.188f)*Ease((duration-t)/.346f);
        if(w<=0)return;
        float side=Vector3.Dot(spot-PetHead,rig.transform.right)>0?1:-1;
        float u=t/duration;
        float lean=0,nod=0,roll=0,fin=0;
        switch(reply){
            case Reply.Comfort:{
                float settle=Ease((t-.33f)/.56f);
                float shy=1-settle;
                ReadTake("Wilt",.75f+.25f*settle);
                BlendTake(w*shy*.40f,w*shy*.42f,w*shy*.52f,0,side>0);
                ReadTake("Invite",settle);
                BlendTake(w*settle*.32f,w*settle*.22f,w*settle*.39f,0,side>0);
                nod=-7*shy+4*settle;roll=side*(-5+9*settle);
                lean=-side*3.4f*settle;fin=settle*10;
                break;
            }
            case Reply.Peek:{
                float avoid=1-Ease((t-.26f)/.39f);
                float glance=Ease((t-.48f)/.22f);
                ReadTake("Shrug",Mathf.Min(1,1.4f*u));
                BlendTake(.31f*w,.12f*w,.52f*w,0,side>0);
                lean=side*(8*avoid-3*glance);
                roll=side*(-7*avoid+9*glance);
                nod=-4+6*glance;
                rig.head.localRotation*=Quaternion.Euler(0,side*w*(12*avoid-7*glance),0);
                fin=9;
                break;
            }
            case Reply.Satisfied:{
                // A second, shallow swallow. Leave the cup contact to the
                // existing rim solver and relax the sleeves after the sip.
                float swallow=Ease((t-.53f)/.21f)*(1-Ease((t-.84f)/.34f));
                nod=6*swallow;
                roll=side*3*swallow;
                fin=9*Ease((t-.45f)/.41f);
                break;
            }
            case Reply.Praise:{
                float proud=Ease((t-.11f)/.3f)*(1-Ease((t-.75f)/.55f));
                ReadTake("Pride",Mathf.InverseLerp(.093f,1.21f,t));
                BlendTake(.34f*w*proud,.33f*w*proud,.72f*w*proud,0,side>0);
                nod=6*proud;roll=side*4;
                fin=14;
                break;
            }
            case Reply.Cuddle:{
                float rub=Mathf.Sin((t-.213f)*6.6f);
                ReadTake("Nod",u);
                BlendTake(.24f*w,.37f*w,.16f*w,0,side>0);
                lean=side*(-3.6f+2.2f*rub);
                roll=side*7*rub;nod=3.5f*Mathf.Cos(5.8f*t);
                fin=10;
                break;
            }
        }
        rig.chest.localRotation*=Quaternion.Euler(0,0,lean*w);
        rig.head.localRotation*=Quaternion.Euler(nod*w,0,roll*w);
        fringe.localRotation*=Quaternion.Euler(-nod*w*.59f,0,-roll*w*.54f);
        tail.localRotation*=Quaternion.Euler(0,fin*w*Mathf.Sin(8*t),0);
        tailTip.localRotation*=Quaternion.Euler(fin*w*Mathf.Sin(8*t-.71f),0,0);
    }
 }
}
