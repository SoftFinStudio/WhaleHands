// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;

namespace ArPet.Whale {
 public sealed partial class WhaleStudy {
    // Use the existing fingertip capsule path for the public joint-only rig.
    internal bool StudyIndexPatch(int side,Vector3 site,Vector3 up,out Vector3 hit){
        hit=site;
        return false;
    }
    Look GardenLook(float t){
        if(reaction=="flower"){
            if(power<.42f)return t<.38f?Look.Wonder:Look.Soft;
            if(power>.81f)return t<.18f?Look.LeanIn:t<.55f?Look.Sip:t<.76f?Look.Closed:Look.Finish;
            // Only a drifting seed near her cheek tickles.
            return t<.18f?Look.Wait:t<.37f?Look.Think:t<.53f?Look.Flinch:t<.81f?Look.Wonder:Look.Soft;
        }
        if(power<.2f)return t<.22f?Look.Idle:t<.61f?Look.Wonder:t<1.4f?Look.Wait:
            t<1.53f?Look.Closed:t<2.31f?Look.Think:Look.Soft;
        return t<.19f?Look.Wait:t<.61f?Look.Wonder:t<.78f?Look.Think:t<1.51f?Look.Soft:Look.Warm;
    }
    void GardenPose(float t,float env,bool right){
        float side=right?1:-1;
        if(reaction=="flower"){
            if(power>.42f&&power<.81f){
                float hold=Ease((t-.07f)/.19f);
                float sneeze=Ease((t-.325f)/.14f);
                float tip=env*(7*hold-22*sneeze)*(1-Ease((t-.47f)/.29f));
                rig.head.localRotation*=Quaternion.Euler(tip,0,side*tip*.31f);
                fringe.localRotation*=Quaternion.Euler(-tip*.56f,0,0);
                tailTip.localRotation*=Quaternion.Euler(0,-tip,0);
            }
            return;
        }
        if(power<.2f){
            // Don't swat at a butterfly sitting on her own head. She raises
            // both sleeves just a little and tries to keep very still.
            float hold=env*Ease((t-.17f)/.34f);
            float release=Ease((t-1.49f)/.72f);
            float nod=hold*(5-3.6f*release);
            rig.head.localRotation*=Quaternion.Euler(nod,0,-3.7f*hold);
            fringe.localRotation*=Quaternion.Euler(-nod*.57f,0,1.2f*hold);
            for(int i=0;i<2;i++)upper[i].localRotation*=Quaternion.Euler(hold*8,0,(i==0?1:-1)*hold*12);
            tail.localRotation*=Quaternion.Euler(0,9*hold*release*Mathf.Sin(6*t),0);
            return;
        }
        float lean=Ease(t/.38f)*(1-Ease((t-.52f)/.44f));
        float lift=Ease((t-.51f)/.37f)*(1-Ease((t-1.58f)/.40f));
        float Wing(float time)=>.5f-.5f*Mathf.Cos(4*Mathf.PI*Mathf.Clamp01((time-.74f)/.79f));
        float pulse=Wing(t);
        float w=env*lift;
        rig.head.localRotation*=Quaternion.Euler(env*(-6*lean+3*lift),0,side*env*(8*lean-4*lift));
        rig.chest.localRotation*=Quaternion.Euler(-6*env*lean,0,-2.7f*side*w);
        for(int i=0;i<2;i++){
            float sign=i==0?1:-1;
            float beat=sign==side?pulse:Wing(t-.045f);
            RotateTo(upper[i],Quaternion.Euler(24+17*beat,sign*8,sign*(37+27*beat)),w*.88f);
            RotateTo(lower[i],Quaternion.Euler(23-16*beat,0,sign*(13-19*beat)),w*.8f);
            mitts[i].localRotation*=Quaternion.Euler(15*w*beat,0,sign*12*w);
        }
        tail.localRotation*=Quaternion.Euler(-7*w,(pulse-.5f)*25*w,0);
        tailTip.localRotation*=Quaternion.Euler(15*w*(pulse-.5f),0,0);
    }
 }
}
