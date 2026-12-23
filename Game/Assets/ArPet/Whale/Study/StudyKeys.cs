// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;

namespace ArPet.Whale {
 public sealed partial class WhaleStudy {
    // Centre coordinates from workstation() in room_geometry.py, shared by
    // both rooms. Units on this small keyboard are millimetres.
    static readonly Vector2[] TypeKeys={
        new Vector2(249.07f,0),new Vector2(271.3f,0),
        new Vector2(250.71f,1),new Vector2(269.7f,0),
        new Vector2(254.53f,0),new Vector2(272.51f,1),
        new Vector2(250.71f,1),new Vector2(274.4f,0),
        new Vector2(249.07f,0),new Vector2(270.4f,0),
        new Vector2(254.53f,0),new Vector2(268.15f,1)
    };
    static readonly float[] TypeAt={0,.164f,.354f,.508f,.718f,.872f,1.213f,1.374f,1.531f,1.743f,1.916f,2.086f};
    const float Phrase=2.576f;
    readonly Vector3[] boardTarget=new Vector3[2];
    float keysSince=-1,boardError;
    int lastClick=-1,boardClick=-1;
    void TypeAtDesk(bool working){
        boardClick=-1;boardError=0;
        if(mode!=Mode.Desk){keysSince=-1;lastClick=-1;return;}
        if(working&&keysSince<0)keysSince=age;
        float elapsed=working?Mathf.Max(0,age-keysSince):0;
        float phase=Mathf.Repeat(elapsed-.283f,Phrase);
        int cycle=Mathf.FloorToInt((elapsed-.283f)/Phrase);
        float weight=Ease(age/.215f)*(voice.Busy?1:1-Ease(curtain/.19f));
        if(weight<=0)return;
        // Sit on the forward portion of the cushion and square the shoulders.
        // Preserve the imported foot motion. Lower the eyes between phrases.
        root.position+=new Vector3(.0026f,.00145f,.0045f)*weight;
        rig.chest.localRotation*=Quaternion.Euler(-7.2f*weight,-16.5f*weight,0);
        float glance=working?Ease((phase-1.78f)/.36f)*(1-Ease((phase-2.26f)/.25f)):0;
        rig.head.localRotation*=Quaternion.Euler((22+5*glance)*weight,8*weight,0);
        for(int i=0;i<2;i++){
            int a=i;
            for(int j=i+2;j<TypeAt.Length;j+=2)if(phase>=TypeAt[j])a=j;
            int b=(a+2)%TypeAt.Length;
            float since=phase-TypeAt[a];
            if(since<0){b=a;a=TypeAt.Length-2+i;since=phase+Phrase-TypeAt[a];}
            float span=TypeAt[b]-TypeAt[a];if(span<=0)span+=Phrase;
            float until=span-since;
            float lift=Ease((since-.02f)/.097f)*Ease((until-.02f)/.092f);
            Vector2 key=Vector2.Lerp(TypeKeys[a],TypeKeys[b],Ease((since-.034f)/(span-.068f)));
            float h=working?lift*(2.38f+.33f*Mathf.Sin(age*18+i*2f)):2.65f;
            var top=new Vector3(key.x,99.4f+.11f*key.y+h,220.4f+4*key.y)*.001f;
            boardTarget[i]=top;
            float side=i==0?1:-1;
            var q=Quaternion.LookRotation(new Vector3(0,-1,-.38f),new Vector3(-.66f*side,.24f,-.75f));
            // Contact offsets measured on the two independently skinned palms.
            var pad=i==0?new Vector3(-.00186f,-.00398f,.00427f):new Vector3(.00189f,-.00403f,.00442f);
            var goal=top-pad;
            var u=upper[i];var hand=mitts[i];
            var off=goal-u.position;
            float max=lower[i].localPosition.magnitude+hand.localPosition.magnitude-.00024f;
            u.position+=off.normalized*Mathf.Clamp(off.magnitude-max,0,.0032f)*weight;
            ReachAcross(i,u.parent.InverseTransformPoint(goal)-u.localPosition,weight);
            hand.rotation=Quaternion.Slerp(hand.rotation,q,weight);
            if(weight>.999f)boardError=Mathf.Max(boardError,Vector3.Distance(hand.position,goal));
            int eventId=cycle*TypeAt.Length+a;
            if(working&&eventId>lastClick&&since<.10f){lastClick=eventId;boardClick=i;}
        }
    }
 }
}
