// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using static ArPet.DeskArt;

namespace ArPet {
    // The accordion toy has its own socket. Use measured fingers for gestures,
    // and the continuity-corrected knuckles for the moving attachment frame.
    internal sealed class MittenGrip {
        internal static readonly Vector3 Socket=V(12,-2,-31);
        internal Quaternion Rotation {get;private set;}
        internal Vector3 Centre {get;private set;}
        int bent,opening,age;
        bool ready,cycled;
        float relaxed,mostBent;
        internal void Reset(){
            age=bent=opening=0;ready=cycled=false;relaxed=1;mostBent=0;
        }
        internal void Place(Vector3[] hand,bool left,Quaternion palm){
            Vector3 forward=hand[9]-hand[0],top=hand[5]-hand[17];
            bool good=forward.sqrMagnitude>.0016f&&top.sqrMagnitude>.0006f;
            forward=good?forward.normalized:palm*Vector3.forward;
            top=Vector3.ProjectOnPlane(top,forward).normalized;
            if(!good||top.sqrMagnitude<.5f)top=palm*(left?Vector3.right:Vector3.left);
            Vector3 back=Vector3.Cross(forward,top)*(left?1:-1);
            Vector3 p=good?hand[9]-back*.029f+forward*.004f:hand[0]+palm*V(0,-29,85);
            // Avoid rolling over as the palm turns. Keep the index end higher.
            Vector3 up=Vector3.ProjectOnPlane(Vector3.up,forward);
            if(up.sqrMagnitude>.04f)top=Vector3.RotateTowards(up.normalized,top,1.36f,0);
            Rotation=Quaternion.LookRotation(top,Vector3.Cross(forward,top));
            Vector3 origin=p-Rotation*Socket;
            float clearance=Mathf.Max(.022f+.06f*Mathf.Abs(top.y),.026f-.106f*forward.y);
            origin.y=Mathf.Max(origin.y,clearance);
            Centre=origin+Rotation*Socket;
        }
        // Ratios use chain length, independent of camera scale or hand size.
        // Ignore repeated renders of one packet. A held bend cannot repeat.
        internal bool Read(Vector3[] q,PlayHand owner,Journey trip){
            float span=(q[0]-q[9]).magnitude;
            if(span<.05f||span>.14f||(q[5]-q[17]).magnitude<.03f){Reset();return false;}
            int extended=0;
            for(int i=12;i<=20;i+=4)if((q[i]-q[0]).magnitude>span*1.43f)extended++;
            bool spread=extended>=2&&(q[4]-q[12]).magnitude>.53f*span&&(q[4]-q[8]).magnitude>.50f*span;
            opening=spread?opening+1:0;
            if(spread){ready=false;bent=age=0;relaxed=1;mostBent=0;return opening>=2;}
            var a=q[6]-q[5];var b=q[7]-q[6];var c=q[8]-q[7];
            float length=a.magnitude+b.magnitude+c.magnitude;
            if(length<.036f||length>.134f||a.magnitude<.01f||b.magnitude<.006f||c.magnitude<.005f){
                bent=0;return false;
            }
            float folded=Vector3.Dot(a.normalized,c.normalized);
            float reach=Vector3.Dot((q[9]-q[0])/span,q[8]-q[5])/length;
            // Take either a hinge bend or a knuckle bend. Track the most
            // relaxed position of this particular grip, not a straight pose.
            float hinge=Mathf.Clamp01((1-folded)*.69f);
            float root=Mathf.Clamp01(1-reach);
            float press=.56f*root+.44f*hinge;
            mostBent=Mathf.Max(press,mostBent);
            if(++age<=2)return false;
            if(!ready){
                if((cycled||press>.40f)&&mostBent-press<.13f)return false;
                ready=true;relaxed=press;
            }
            relaxed=Mathf.Min(relaxed,press);
            float travel=press-relaxed;
            bool close=travel>=.17f&&press>.22f;
            bent=close?bent+1:0;
            if(bent>=2&&trip.PopMitten(owner)){
                ready=false;cycled=true;mostBent=press;relaxed=1;bent=0;
            }
            return false;
        }
    }
}
