// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System.IO;
using UnityEngine;

namespace ArPet.Whale {
 public sealed partial class WhaleStudy {
    string deskCue,chosenPlay;
    void BringToyHome(){
        if(string.IsNullOrEmpty(chosenPlay)||mode!=Mode.Idle||command||voice.Busy)return;
        string toy=chosenPlay;chosenPlay=null;
        int id=toy switch{"garden"=>2,"ball"=>4,"rings"=>5,_=>-1};
        if(id<0||owner>=0||Occupied||RiceBusy||InTransit||ResetItems)return;
        if(kit!=id)SelectPlay(id);
        if(kit!=id)return;
        Share("pick_"+toy);
        if(check)Debug.Log($"STUDY_AGENT_TOY {toy} kit={kit} home={mode}");
    }
    float reportedAt=-10;
    float deskReturn=-10,sharedAt=-5;
    string sharedLast;
    float pokePending=-1;

    void Share(string story){
        if(!voice||!voice.Ready||!food||check)return;
        if(sharedLast==story&&global-sharedAt<1.3f)return;
        sharedAt=global;sharedLast=story;
        voice.Describe(OnTrain,food.Affection,RiceWorn,food.Satiety,story);
    }
    StudyVoice.Job waitingReply;
    void DeskReport(bool success){
        reportedAt=deskReturn=global;
        var j=voice.job;
        lastQuery=j.text;
        lastAnswer=success?j.result:j.error;
        lastSources=j.sources;
        // Keep affectionate reactions local. A model response cannot call
        // a function, pick a toy or trigger any system action.
        bool comfort=success&&!j.searched&&
            (lastQuery.Contains("累死")||lastQuery.Contains("好累")||lastQuery.Contains("坐一会"))&&
            (lastAnswer.Contains("挪")||lastAnswer.Contains("坐"));
        deskCue=!success?"think":comfort?"space":j.searched?"proud":
            lastQuery.Contains("喜欢你")?"shy":lastQuery.Contains("你好")?"wave":"soft";
        windowShopping=false;spaceQueued=comfort;
        roamWait=19;scroll=Vector2.zero;
        SpeakBubble(lastAnswer,!success,j.searched);
    }

    // Let the same walking and contact logic run as during ordinary play.
    // New input interrupts at any time. Record a seat only when she arrives.
    bool spaceQueued,makingSpace;
    void MakeSpace(){
        if(!spaceQueued)return;
        if(mode!=Mode.Idle||command||voice.Busy||reaction!=null||owner>=0||Occupied||
           RiceBusy||InTransit||ResetItems||deskCue!="space"){
            spaceQueued=false;
            return;
        }
        if(MotionSince(deskReturn)<.31f)return;
        spaceQueued=false;
        Vector3 step=Face*Vector3.right*.089f;
        var to=OpenFloor(pos+step);
        float walk=Vector3.Distance(to,pos);
        if(walk<.055f||walk>.105f)return;
        windowShopping=approaching=false;invitationTime=0;
        destination=to;moveTime=walk/.049f;
        Enter(Mode.Walk);makingSpace=true;
    }
    void FinishSpace(){
        windowShopping=false;roamWait=21;
        deskReturn=global;
        Share("space");
        if(BubbleVisible&&bubblePages!=null)pageDuration=Mathf.Max(pageDuration,pageTime+5);
    }

    // She turns to report at the desk, then performs a second, interruptible
    // gesture after walking back. Never move the feet or override a new touch.
    bool AtReport=>!string.IsNullOrEmpty(deskCue)&&mode==Mode.Desk&&!voice.Busy;
    bool HomeReport=>!string.IsNullOrEmpty(deskCue)&&mode==Mode.Idle&&MotionSince(deskReturn)<1.68f&&
                     !command&&reaction==null&&!Occupied&&global>=deskReturn;
    Look DeskLook(float t){
        if(t<.15f)return Look.Wait;
        return deskCue switch{
            "space"=>t<.44f?Look.Listen:t<.56f?Look.Closed:t<.98f?Look.Soft:Look.Warm,
            "cheer"=>t<.38f?Look.Wonder:t<.98f?Look.Proud:Look.Warm,
            "shy"=>t<.42f?Look.Wonder:t<.63f?Look.Closed:Look.Warm,
            "proud"=>t<.31f?Look.Listen:Look.Proud,
            "wave"=>t<.43f?Look.Soft:t<.55f?Look.Closed:Look.Finish,
            "think"=>t<.32f?Look.Wonder:t<.85f?Look.Think:Look.Wait,
            _=>t<.4f?Look.Listen:Look.Soft
        };
    }
    void DeskPerformance(){
        BringToyHome();
        MakeSpace();
        // The open index often grazes her as the player reaches to pick her
        // up. React locally, but only remember a tap that stayed a tap.
        if(pokePending>0){
            if(owner>=0||command||Occupied||RiceBusy||ResetItems||InTransit)pokePending=-1;
            else if(global>=pokePending){pokePending=-1;Share("poke");}
        }
        if(voice.Ready&&food&&!check)voice.Describe(OnTrain,food.Affection,RiceWorn,food.Satiety);
        bool at=AtReport;
        if(!at&&!HomeReport)return;
        if(ResetItems||InTransit||RiceBusy)return;
        float t=at?curtain:MotionSince(deskReturn);
        float u=t/(at?1.42f:1.68f);
        float w=Ease((u-.034f)/.21f)*Ease((1-u)/.32f);
        bool shy=deskCue=="shy", unsure=deskCue=="think",wave=deskCue=="wave";
        string take=deskCue switch{
            "cheer"=>"Cheer","shy"=>"FoldSleeves","proud"=>"Pride","wave"=>"Wave","think"=>"Shrug","space"=>"Invite",_=>"Nod"
        };
        bool rest=deskCue=="space";
        ReadTake(at?(unsure||rest?"Look":"Hello"):take,Mathf.Clamp01(u));
        BlendTake((at?.12f:.39f)*w,(at?.13f:.34f)*w,(at?.53f:.86f)*w,0,false,true);
        float nod=unsure?-5:shy?-8:3+4*Mathf.Sin(t*8.5f);
        float roll=unsure?11:shy?-6:wave?8:3;
        if(rest){
            nod=at?-3:2-6*Mathf.Sin(Mathf.PI*u);
            roll=at?5:-7;
        }
        rig.head.localRotation*=Quaternion.Euler(nod*w,rest&&!at?13*w:0,roll*w);
        fringe.localRotation*=Quaternion.Euler(-.6f*nod*w,0,-.72f*roll*w);
        tailTip.localRotation*=Quaternion.Euler((unsure?4:13)*Mathf.Sin(t*10)*w,0,0);
        if(wave&&!at)lower[0].localRotation*=Quaternion.Euler(-8*w,0,14*w*Mathf.Sin(t*13));
    }
 }
}
