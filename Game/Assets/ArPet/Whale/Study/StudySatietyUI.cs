// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;

namespace ArPet.Whale {
    public sealed partial class WhaleStudy {
        bool askedForRice;
        bool WantLunch => food && food.stomach.Hungry && !askedForRice &&
            global > 7.2f && Time.unscaledTime >= voice.NoticeUntil &&
            !HomeReport && !spaceQueued && !makingSpace && !RiceWorn && !food.AtLips;

        // A brief unscripted glance down at the apron, then back up. Reuse
        // the same two-bone reach as the sleeve and basin actions and leave
        // locomotion, the hand target, eye artwork and all sounds alone.
        void HungryPose(float u, float w) {
            ReadTake("FoldSleeves",u);
            BlendTake(.34f*w,.21f*w,.54f*w);
            float down = Ease(u/.34f)*(1-Ease((u-.49f)/.22f));
            float up = Ease((u-.46f)/.30f);
            float stroke = Mathf.Sin((u-.29f)*Mathf.PI*7)*down;
            for(int i=0;i<2;i++) {
                float side=i==0?1:-1;
                var palm = new Vector3(-side*.0115f+stroke*.0027f,
                    -.0155f + .0028f*side + .0019f*stroke, -.022f);
                ReachAcross(i,palm,.92f*w);
            }
            rig.head.localRotation *= Quaternion.Euler((6*up-12*down)*w,0,(4*up-2*down)*w);
            rig.chest.localRotation *= Quaternion.Euler(-2.8f*down*w,0,0);
            fringe.localRotation *= Quaternion.Euler(4*down*w,0,-3*up*w);
        }

        void SatietyPanel(Rect r) {
            bool low=food.stomach.Hungry;
            int value=food.Satiety;
            float x=r.x,y=r.y;
            Paint(r,low?Tea:Mist,16);
            TextAt(new Rect(x+15,y+4,r.width-127,30),"饱食度   "+value+" / 100",17,Ink,true,true);
            var tag=new Rect(r.xMax-105,y+7,90,25);
            Paint(tag,low?Sand:Mint,12);
            TextAt(tag,food.SatietyName,15,low?Ink:Pine,true);
            var bar=new Rect(x+16,y+40,r.width-32,9);
            Paint(bar,low?Line:new Color32(212,228,229,255),5);
            float gain=food.LastGain*(1-Ease((Time.unscaledTime-food.EatenAt)/.35f));
            float pixels=bar.width*Mathf.Clamp01((value-gain)*.01f);
            if(pixels>0) Paint(new Rect(bar.x,bar.y,pixels,bar.height),low?
                new Color32(220,128,57,255):new Color32(70,163,142,255),5);
        }

        // Display a small receipt only after a real bite. Never leave an
        // extra bar on screen or overwrite the voice/task message channel.
        void SatietyNotice() {
            float t=Time.unscaledTime-food.EatenAt;
            bool low=interlude==Aside.Peckish && asideMix>.55f && asideAge>.48f && asideAge<3.59f;
            if((!low && t>2.55f)||voice.Busy||voice.Recording||command||owner>=0||InTransit)return;
            float lift=low?1:Ease(t/.20f)*Ease((2.55f-t)/.26f);
            var r=new Rect(26,87+(1-lift)*7,low?139:181,44);
            Shell(r,low?Tea:Mist,21);
            Stamp(4,r.x+8,r.y+3,34);
            if(low) {
                TextAt(new Rect(r.x+43,r.y,r.width-50,40),"有点饿了",16,Ink,true);
                return;
            }
            int inc=food.LastGain;
            if(inc==0) {
                TextAt(new Rect(r.x+37,r.y,r.width-42,40),"吃饱了",16,Pine,true);
                return;
            }
            TextAt(new Rect(r.x+44,r.y,100,40),"饱食度  "+food.Satiety,16,Ink,true);
            var point=new Rect(r.xMax-56,r.y+7,44,26);
            Paint(point,Mint,13);
            TextAt(point,"+"+inc,16,Pine,true);
        }
    }
}
