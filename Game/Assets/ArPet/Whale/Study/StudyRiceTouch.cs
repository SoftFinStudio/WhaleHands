// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;

namespace ArPet.Whale {
 public sealed partial class WhaleStudy {
    float brushedGrain=-10,hatTap=-10;
    bool Wiping=>mode==Mode.Idle&&!RiceBusy&&owner<0&&MotionSince(brushedGrain)<.91f&&
        !ReplyActive&&(reaction=="poke"||reaction=="tap");
    bool TappedHat=>RiceWorn&&mode==Mode.Idle&&!ReplyActive&&reaction=="pet"&&MotionSince(hatTap)<1.1f;

    // A short stroke can lift the last grain. A closed pinch still belongs
    // to the usual grab/record gesture, even when touching this cheek.
    bool BrushCheek(StudyPaw paw,float dt){
        if(basin==null||!basin.Grain||!basin.Grain.gameObject.activeSelf||global>=grainUntil||
           global<feastEnd+.19f||global-brushedGrain<1||RiceBusy||mode!=Mode.Idle||
           ReplyActive||global<leavingGift[paw.side])return false;
        float travel=(paw.index-paw.oldIndex).magnitude;
        if(travel<dt*.013f||travel>dt*.62f)return false;
        var grain=basin.Grain.position;
        if(paw.mouse?!MouseNear(grain,.011f):Vector3.Distance(paw.index,grain)>.0115f)return false;
        if(reaction!="poke"&&reaction!="tap"){
            if(global<reactAfter)return false;
            Feedback("poke",grain,paw.velocity,.42f);
        }
        if(ReplyActive||reaction!="poke"&&reaction!="tap")return false;
        brushedGrain=global;started=global;duration=.91f;
        grainUntil=global+.235f;pokePending=-1;reactAfter=global+.69f;
        paw.touching=true;paw.touchDistance=0;
        Share("grain");
        return true;
    }
    void TapHat(){
        if(!RiceWorn||global-hatTap<1.14f)return;
        hatTap=global;
        RiceSound("tock",BasinSeat);
        Share("tock");
    }
    void AfterMealTouch(){
        if(Wiping){
            float t=MotionSince(brushedGrain);
            float w=Ease(t/.21f)*Ease((.91f-t)/.35f);
            ReadTake("Nudge",t/.91f);
            BlendTake(.18f*w,.21f*w,.33f*w,0,false,true);
            float tilt=5.6f*w;
            rig.head.localRotation*=Quaternion.Euler(2*w,-tilt,tilt);
            fringe.localRotation*=Quaternion.Euler(0,2*w,-tilt*.78f);
            tailTip.localRotation*=Quaternion.Euler(10*w*Mathf.Sin(t*14),0,0);
        }else if(TappedHat){
            float t=MotionSince(hatTap);
            float spring=Mathf.Exp(-t*9)*Mathf.Sin(t*30);
            float w=Ease((t-.21f)/.26f)*Ease((1.1f-t)/.29f);
            rig.head.localRotation*=Quaternion.Euler(-6.3f*spring+3*w,0,-6*w);
            fringe.localRotation*=Quaternion.Euler(7*spring,0,4*w);
            tailTip.localRotation*=Quaternion.Euler((spring+w)*14,0,0);
        }
    }
 }
}
