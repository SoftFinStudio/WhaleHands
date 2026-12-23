// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using static ArPet.DeskArt;

namespace ArPet {
internal sealed partial class Journey {
    // A small pool of reflected droplets traces the breaking surface.
    struct Glint {
        internal Transform tr;
        internal Vector3 velocity;
        internal float life,width;
    }
    readonly Glint[] soapDrops=new Glint[42];
    int nextGlint;
    void BuildSparkles(){
        nextGlint=0;
        for(int i=0;i<soapDrops.Length;i++){
            var tr=Ell(root,0,0,0,2,2,2,i%3==0?spray:soap);
            tr.gameObject.SetActive(false);soapDrops[i]=new Glint{tr=tr};
        }
    }
    void Burst(Vector3 centre,float radius){
        Popped++;WaterSound(true,centre);
        int count=Mathf.RoundToInt(Mathf.Lerp(8,42,Mathf.InverseLerp(.014f,.128f,radius)));
        for(int i=0;i<count;i++){
            float a=i*2.399963f+elapsed;
            float y=(i+.5f)*2/count-1;
            float r=Mathf.Sqrt(1-y*y);
            var dir=new Vector3(r*Mathf.Cos(a),y,r*Mathf.Sin(a));
            ref var d=ref soapDrops[nextGlint];
            nextGlint=(nextGlint+1)%soapDrops.Length;
            d.velocity=dir*(.13f+.13f*Mathf.Abs(Mathf.Cos(2*a)))+Vector3.up*.053f;
            d.life=.14f+.10f*Mathf.Abs(Mathf.Cos(a));
            d.width=(.0016f+.031f*radius)*(.72f+.28f*Mathf.Sin(a*3.5f));
            d.tr.position=centre+dir*radius;
            d.tr.localScale=Vector3.one*d.width;d.tr.gameObject.SetActive(true);
        }
    }
    void AdvanceSparkles(float dt){
        for(int i=0;i<soapDrops.Length;i++){
            ref var d=ref soapDrops[i];if(d.life<=0)continue;
            d.life-=dt;
            if(d.life<=0){d.tr.gameObject.SetActive(false);continue;}
            d.velocity+=Vector3.down*(dt*2.1f);d.tr.position+=d.velocity*dt;
            d.tr.localScale=Vector3.one*(d.width*Mathf.SmoothStep(0,1,d.life/.14f));
        }
    }
}
}
