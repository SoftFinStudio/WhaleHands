// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;

namespace ArPet.Whale {
 public sealed class StudyPaw {
    public int side;
    public bool tracked,closed,pressed,released,trigger,mouse;
    public Vector3 pinch,palm,index,thumb,velocity,forward,normal;
    public readonly Vector3[] joints=new Vector3[21];
    public float curl;
    public string held;
    internal bool continuous,wrapOnly;
    float reachTime;
    // The fingers can close just before they reach the handle. Keep the
    // edge for a short approach, never after this grip has taken anything.
    internal bool Picking=>pressed||(!mouse&&tracked&&closed&&held==null&&reachTime>0);
    internal void Consume(){reachTime=0;}
    internal Vector3 oldPalm,oldIndex,palmSpeed;
    internal float touchDistance,touchAge,freeAge;
    internal bool touching;

    internal void Lose(){
        reachTime=0;
        pressed=trigger=tracked=continuous=wrapOnly=false;
        released=closed;closed=false;
        velocity=palmSpeed=Vector3.zero;
        touching=false;touchAge=touchDistance=0;
    }
    internal void UpdatePose(Vector3 center,bool closing,float dt,bool simulated=false,bool fire=false){
        if(simulated)wrapOnly=false;
        var j=joints;
        oldPalm=palm;oldIndex=index;
        palm=(j[0]*2+j[5]+j[9]+j[13]+j[17])/6;
        thumb=j[4];index=j[8];
        forward=(j[9]-j[0]).normalized;
        normal=Vector3.Cross(j[17]-j[5],forward).normalized*(side==0?-1:1);
        // Remove sideways splay before measuring flexion. A pointing index can
        // angle across the knuckles without bending inward to pull a trigger.
        Vector3 lateral=Vector3.Cross(normal,forward);
        var proximal=Vector3.ProjectOnPlane(j[6]-j[5],lateral);
        var distal=Vector3.ProjectOnPlane(j[8]-j[7],lateral);
        curl=Mathf.InverseLerp(12,103,Vector3.Angle(proximal,distal));
        if((held=="gun"||held=="can") && !simulated){
            // Leave the index free to pull the trigger. Three curled fingers carry the grip.
            float span=Vector3.Distance(j[0],j[9]);
            if(Vector3.Distance(j[16],j[0])+Vector3.Distance(j[20],j[0])<2.78f*span)closing=true;
        }
        continuous=tracked&&simulated==mouse&&dt>.0001f&&dt<.08f&&
                Vector3.Distance(palm,oldPalm)<Mathf.Min(.104f,.026f+dt*2.8f);
        var gain=1-Mathf.Exp(-dt*41);
        palmSpeed=continuous?Vector3.Lerp(palmSpeed,(palm-oldPalm)/dt,gain):Vector3.zero;
        velocity=continuous?Vector3.Lerp(velocity,(center-pinch)/dt,gain):Vector3.zero;
        pinch=center;
        pressed=closing&&!closed&&(simulated||continuous);
        // A close belongs to one continuous approach. A slot jump (including
        // a swap across hands) must not carry the old edge to a new target.
        reachTime=held!=null||simulated||!closing||!continuous?0:pressed?.142f:Mathf.Max(0,reachTime-dt);
        released=!closing&&closed;
        closed=closing;mouse=simulated;tracked=true;
        trigger=simulated?fire:curl>(trigger?.36f:.62f);
    }
 }
}
