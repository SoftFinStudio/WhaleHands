// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;

namespace ArPet.Whale {
 public sealed partial class WhaleStudy {
    // There is only one basin, even when the tray is put away. Wearing,
    // holding, eating and showing it on the floor are exclusive locations.
    enum BasinState { Stored, AtFoot, Hand, Meal, Return, Fitting, Hat }
    const string BowlId="rice";
    const float DinnerTime=3.56f;
    static readonly Vector3 BasinFoot=new Vector3(.148f,.00152f,-.216f);
    StudyRiceBasin basin;
    BasinState bowl;
    StudyPaw bowlHand;
    float bowlAge,bowlScale,bowlNear,bowlLost,bowlRoll,bowlLevel=1,grainUntil=-10;
    float inviteRice,feastEnd=-10,clangAt=-10,riceCall=-10;
    Vector3 bowlFrom,bowlHold;
    Quaternion bowlOld;
    float oldSize;
    bool fromHair,canCover,bowlFresh,liftBeforeReturn;
    int scoops,swallowed;
    bool dinnerFilled;
    internal bool MovingLid=>basin!=null&&bowlLevel<=0&&(bowl==BasinState.Hand||bowl==BasinState.Fitting);
    internal Vector3 GardenCrown=>RiceWorn?LidPosition+LidRotation*new Vector3(.011f,.00142f,-.002f):PetHead+new Vector3(-.013f,.043f,0);
    internal Vector3 GardenUp=>RiceWorn?LidRotation*Vector3.down:Vector3.up;
    bool RiceWorn=>bowl==BasinState.Hat;
    bool RiceBusy=>bowl==BasinState.Meal||bowl==BasinState.Fitting;
    bool RicePlaying=>mode==Mode.Idle&&(RiceBusy||RiceWorn&&MotionSince(clangAt)<1.53f&&reaction==null||
        bowl==BasinState.Hand&&bowlLevel>0&&inviteRice>.16f&&reaction==null);
    internal bool RiceAtLips=>bowl==BasinState.Meal||global<feastEnd+.22f;
    Vector3 BowlCenter=>basin.Root.TransformPoint(0,.019f,0);
    // Keep the loose bowl clear of her uncompressed hair until release.
    // The lower seat and the crown shape are one fitted pair.
    const float HatSeatHeight=.061f;
    Vector3 ClearCrown=>rig.head.TransformPoint(.001f,.0845f,.003f);
    Vector3 BasinSeat=>basin!=null&&basin.CanTuck?rig.head.TransformPoint(0,HatSeatHeight,.003f):ClearCrown;
    Quaternion BasinLid=>rig.head.rotation*(basin!=null&&basin.CanTuck?
        Quaternion.Euler(5.7f,0,177.8f):Quaternion.Euler(-5.4f,0,174.7f));
    float LidBounce=>Mathf.Exp(-10*(MotionSince(clangAt)))*Mathf.Sin(36*(MotionSince(clangAt)));
    Vector3 LidPosition=>BasinSeat+rig.head.up*(Mathf.Abs(LidBounce)*.0036f);
    Quaternion LidRotation=>BasinLid*Quaternion.Euler(0,0,-3.6f*LidBounce+
        (TappedHat?3.1f*Mathf.Exp(-9*(MotionSince(hatTap)))*Mathf.Sin(34*(MotionSince(hatTap))):0));
    Vector3 MealSpot=>Mouth-facing*Vector3.forward*.024f-Vector3.up*.016f;
    float BowlSize=>bowlLevel>0?.90f:.94f;
    void BasinMode(BasinState s){
        bowl=s;bowlAge=0;bowlLost=bowlNear=0;
        if(basin==null)return;
        liftBeforeReturn=s==BasinState.Return&&basin.Tucked;
        var t=basin.Root;
        bowlFrom=t.position;bowlOld=t.rotation;
        oldSize=t.localScale.x;
        if(check&&(Flag("-studyRice")||Flag("-studyAgent")))Debug.Log($"STUDY_BASIN t={global:F3} state={s} rice={bowlLevel:F3} hand={bowlHand?.side??-1}");
    }
    void BowlPose(Vector3 p,Quaternion q,float s=1){
        var t=basin.Root;
        t.SetPositionAndRotation(p,q);
        t.localScale=Vector3.one*Mathf.Max(.001f,s);
        bowlScale=s;
    }
    void SetBasinOnFloor(bool fresh){
        bowlFresh=fresh;
        if(fresh)bowlLevel=1;
        basin.Root.gameObject.SetActive(true);
        basin.Fill(bowlLevel,global);
        BowlPose(BasinFoot,Quaternion.identity,BowlSize);
        BasinMode(BasinState.AtFoot);
    }
    void OrderRice(){
        if(command||owner>=0||Occupied||RiceBusy||voice.Busy||InTransit||bowl==BasinState.Return){
            Hint("忙碌中",2);return;
        }
        if(AtWindow){WakeAtWindow();return;}
        if(mode!=Mode.Idle&&mode!=Mode.Walk)return;
        if(RiceWorn){
            if(kit>=0)SelectPlay(-1);
            BasinMode(BasinState.Return);
            Share("off");return;
        }
        if(bowl==BasinState.AtFoot&&bowlLevel>0){StoreBasin();return;}
        if(kit>=0)SelectPlay(-1);
        if(basin==null){
            basin=new StudyRiceBasin(transform);
            basin.FitCrown(rig);
            PrepareRicePads();
        }
        bool getEmpty=bowl==BasinState.Stored&&bowlLevel<=0;
        SetBasinOnFloor(!getEmpty);
        if(mode==Mode.Walk)Enter(Mode.Idle);
        roamWait=Mathf.Max(8,roamWait);
        windowShopping=false;
        RiceSound("put",BasinFoot);
        if(getEmpty)return;
        if(global>riceCall&&!StudyListening){Say("want",.56f);riceCall=global+4.5f;}
    }
    void StoreBasin(bool reset=false){
        if(basin==null||!reset&&(RiceWorn||RiceBusy||bowl==BasinState.Hand))return;
        Unhand();
        if(reset){brushedGrain=hatTap=grainUntil=clangAt=feastEnd=-10;bowlLevel=1;basin.Grain.gameObject.SetActive(false);}
        basin.Tuck(0);
        basin.Root.gameObject.SetActive(false);
        basin.Bite.gameObject.SetActive(false);
        BasinMode(BasinState.Stored);inviteRice=0;
    }
    void Unhand(){
        if(bowlHand!=null&&bowlHand.held==BowlId){
            if(bowlHand.tracked){
                leavingGift[bowlHand.side]=global+.48f;
                bowlHand.touching=true;
            }
            bowlHand.held=null;bowlHand.Consume();
        }
        bowlHand=null;
    }
    bool MouseOnBasin(){
        if((!RiceWorn&&bowl!=BasinState.AtFoot)||!CanPlay||basin==null)return false;
        if(!RiceWorn)return MouseNear(BowlCenter,.043f);
        // The rolled rim now lies below the old head-centre cutoff. Intersect
        // the visible cap in its own frame, leaving her eyes and cheeks free.
        var ray=cam.ScreenPointToRay(pointer);
        var o=basin.Root.InverseTransformPoint(ray.origin);
        var d=basin.Root.InverseTransformDirection(ray.direction);
        return LidSlice(o,d,-.003f,.012f,.041f)||LidSlice(o,d,.012f,.026f,.047f)||
            LidSlice(o,d,.026f,.033f,.054f);
    }
    static bool LidSlice(Vector3 o,Vector3 d,float lo,float hi,float radius){
        float a=0,b=float.PositiveInfinity;
        if(Mathf.Abs(d.y)<.00001f){
            if(o.y<lo||o.y>hi)return false;
        }else{
            float t0=(lo-o.y)/d.y,t1=(hi-o.y)/d.y;
            a=Mathf.Max(0,Mathf.Min(t0,t1));b=Mathf.Max(t0,t1);
            if(a>b)return false;
        }
        float t=Mathf.Clamp(-(o.x*d.x+o.z*d.z)/Mathf.Max(.0000001f,d.x*d.x+d.z*d.z),a,b);
        float x=o.x+t*d.x,z=o.z+t*d.z;
        return x*x+z*z<=radius*radius;
    }
    bool CatchBasin(StudyPaw p){
        if(!p.tracked||!p.Picking||p.wrapOnly||!p.closed||p.held!=null||!CanPlay)return false;
        bool worn=RiceWorn;
        var d=basin.Root.InverseTransformPoint(p.pinch);
        if(p.mouse){
            if(!MouseOnBasin())return false;
        }else{
            float r2=d.x*d.x+d.z*d.z;
            if(r2>.065f*.065f||d.y<-.020f||d.y>(worn?.041f:.066f))return false;
            // A pinch beside the head can take the rolled edge. Closer to
            // the centre, below the metal, it remains a character grab.
            if(worn&&d.y>.023f&&r2<.036f*.036f)return false;
        }
        bowlHand=p;p.held=BowlId;p.Consume();
        fromHair=worn;canCover=!worn;
        bowlRoll=worn?1:0;
        inviteRice=0;
        bowlHold=p.mouse?Vector3.zero:Vector3.ClampMagnitude(
            Vector3.ProjectOnPlane(BowlCenter-p.pinch,Vector3.up),.041f);
        BasinMode(BasinState.Hand);
        if(worn){
            Share("off");
        }
        RiceSound("take",BowlCenter);
        return true;
    }
    // Lids are placed only on a real release above her head. A timeout,
    // loss of focus or an ascent with a full bowl never counts as an offer.
    void MoveBasin(float dt){
        var p=bowlHand;
        if(p==null){BasinMode(BasinState.Return);return;}
        bool valid=p.tracked&&p.held==BowlId;
        bowlLost=valid?0:bowlLost+dt;
        if(!valid&&bowlLost<.19f)return;
        bool release=!valid||!p.closed||p.released;
        Vector3 anchor=p.pinch+bowlHold;
        var relative=anchor-PetHead;
        float hz=Vector3.ProjectOnPlane(relative,Vector3.up).magnitude;
        bool close=hz<.066f&&relative.y>.009f&&relative.y<.157f;
        bool empty=bowlLevel<=0;
        if(fromHair&&!canCover&&(hz>.081f||relative.y<-.014f||relative.y>.116f))canCover=true;
        bool cover=valid&&empty&&close&&canCover&&CanPlay;
        if(valid){
            float flip=empty?Ease((relative.y+.043f)/.097f)*(1-Ease((hz-.079f)/.127f)):0;
            if(fromHair&&!canCover)flip=1;
            bowlRoll=Mathf.MoveTowards(bowlRoll,flip,dt*3.86f);
            Quaternion q=Quaternion.Slerp(Quaternion.identity,Quaternion.Euler(0,0,179),Ease(bowlRoll));
            var lean=Vector3.ClampMagnitude(p.velocity,.62f);
            q=Quaternion.Euler(lean.z*13,0,-lean.x*13)*q;
            float t=Ease(bowlAge/.128f);
            var bias=q*Vector3.up*.018f;
            Vector3 want=anchor-bias;
            want.y=Mathf.Max(.0016f+.031f*bowlRoll+.036f*Mathf.Sin(bowlRoll*Mathf.PI),want.y);
            if(empty){
                if(cover||fromHair&&!canCover&&close){
                    want.y=Mathf.Max(want.y,ClearCrown.y+.008f+.039f*(1-bowlRoll));
                    want=Vector3.Lerp(want,ClearCrown+Vector3.up*.012f,
                        (1-Ease((hz-.018f)/.051f))*(1-Ease((relative.y-.045f)/.072f))*.53f);
                }
                // Keep the flipped lip clear of the head while passing over it.
                if(hz<.094f&&relative.y>-.01f){
                    // At the centre the tuft fits inside the bowl. Approaching
                    // from the side, the far lip needs to pass over it first.
                    float offset=.022f*Ease((hz-.009f)/.023f);
                    want.y=Mathf.Max(want.y,ClearCrown.y+(.013f+offset+.038f*(1-bowlRoll))*
                        (1-Ease((hz-.065f)/.03f)));
                }
            }else{
                var local=Quaternion.Inverse(facing)*(anchor-PetHead);
                bool near=local.z<-.001f&&Mathf.Abs(local.x)<.080f&&relative.y<.028f;
                float range=Vector3.Distance(anchor,MealSpot);
                float sit=near?(1-Ease((range-.024f)/.071f)):0;
                var forward=facing*Vector3.forward;
                var presented=LipSurface-forward*.048f-Vector3.up*.037f;
                want=Vector3.Lerp(want,presented,sit);
                if(hz<.085f&&relative.y>-.046f&&relative.y<.071f){
                    float pull=Vector3.Dot(want-PetHead,forward);
                    if(pull>-.065f)want-=forward*((pull+.065f)*(1-Ease((hz-.05f)/.036f)));
                }
                // The brim should not occupy her face just because a pinch
                // was detected above it.
                if(hz<.076f&&relative.y>=.065f)
                    want.y=Mathf.Max(want.y,ClearCrown.y+.009f);
                if(range<.235f&&relative.y<.05f&&anchor.y>.042f){
                    if(mode==Mode.Walk){Enter(Mode.Idle);approaching=false;}
                    roamWait=Mathf.Max(roamWait,4);inviteRice+=dt*MotionRate;
                    nearHand=anchor;
                }else inviteRice=0;
                bool serve=CanPlay&&!TakingBite&&!TakingSip&&near&&relative.y<.004f&&relative.y>-.074f&&
                    (range<(bowlNear>0?.069f:.058f)||Vector3.Distance(anchor,Mouth)<.044f);
                bowlNear=serve?bowlNear+dt:0;
            }
            var smooth=Vector3.Lerp(basin.Root.position,want,1-Mathf.Exp(-dt*49));
            var start=bowlFrom;
            if(fromHair&&empty&&bowlAge<.182f){
                // Raise first, then move sideways. A quick tug must not drag
                // the far rim through the hair as it springs back.
                start+=rig.head.up*(.044f*Ease(bowlAge/.123f));
                t=Ease((bowlAge-.076f)/.106f);
            }
            BowlPose(Vector3.Lerp(start,smooth,t),Quaternion.Slerp(bowlOld,q,t),Mathf.Lerp(oldSize,BowlSize,t));
        }
        if(!empty&&valid&&bowlNear>0&&(release||bowlNear>=.145f)){
            if(release)Unhand();
            StartDinner();return;
        }
        if(!release)return;
        Unhand();
        if(cover){
            if(mode==Mode.Walk)Enter(Mode.Idle);
            approaching=windowShopping=false;roamWait=8;reaction=null;gaze=Vector3.zero;
            ClearReplies();BasinMode(BasinState.Fitting);
        }else BasinMode(BasinState.Return);
    }
    void StartDinner(){
        if(mode==Mode.Walk)Enter(Mode.Idle);
        reaction=null;gaze=Vector3.zero;
        approaching=windowShopping=false;inviteRice=invitationTime=0;
        ClearReplies();interlude=Aside.None;quietFor=asideAge=asideMix=0;
        roamWait=10;sootheUntil=global+DinnerTime/MotionRate+.51f;
        swallowed=0;dinnerFilled=false;
        scoops=0;grainUntil=-10;basin.Grain.gameObject.SetActive(false);
        BasinMode(BasinState.Meal);
    }
    void FinishDinner(){
        bowlLevel=0;basin.Fill(0,global);
        basin.Bite.gameObject.SetActive(false);
        feastEnd=global;
        grainUntil=global+5.6f;
        food.Respond("rice",LipSurface,1,dinnerFilled&&swallowed==BitesAt.Length);
        Remember("feed");Share("rice");
        if(!StudyListening)Say("done",.55f);
        if(bowlHand!=null&&bowlHand.tracked&&bowlHand.closed&&bowlHand.held==BowlId){
            fromHair=false;canCover=true;bowlRoll=0;inviteRice=0;
            bowlHold=Vector3.zero;
            BasinMode(BasinState.Hand);
        }else{Unhand();BasinMode(BasinState.Return);}
    }
    void TickBasin(float dt){
        if(basin==null)return;
        if(ResetItems){StoreBasin(true);return;}
        // The accepted meal and her two hands have one phase. A bowl
        // still in the player's fingers, including the flip, stays real time.
        bowlAge+=bowl==BasinState.Meal?dt*MotionRate:dt;
        switch(bowl){
            case BasinState.Hat:case BasinState.AtFoot:
                if(bowl==BasinState.Hat||bowlAge>.055f)foreach(var p in paws)if(CatchBasin(p))break;
                break;
            case BasinState.Hand:MoveBasin(dt);break;
            case BasinState.Meal:
                if(bowlHand!=null&&(!bowlHand.tracked||!bowlHand.closed||bowlHand.held!=BowlId))Unhand();
                // All three trajectories reach the lip by .271 seconds.
                // Count once per bite in simulation, never from a render pass.
                while(swallowed<BitesAt.Length&&bowlAge>=BitesAt[swallowed]+.273f){
                    swallowed++;
                    dinnerFilled|=food.Taste(BowlId)>0;
                }
                if(bowlAge>=DinnerTime)FinishDinner();
                break;
            case BasinState.Fitting:
                if(bowlAge>=.34f){
                    BasinMode(BasinState.Hat);clangAt=global;
                    RiceSound("hat",BasinSeat);Share("basin");
                }
                break;
            case BasinState.Return:
                if(bowlAge>=.56f){
                    if(kit>=0)StoreBasin();
                    else{SetBasinOnFloor(false);RiceSound("put",BasinFoot);}
                }
                break;
        }
    }
 }
}
