// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using static ArPet.DeskArt;

namespace ArPet {
internal sealed partial class Journey {
    // Each rosette has its own crop. While rooted, the hand can reach the
    // stem but the physics pads, spout and wand cannot knock it loose.
    // Detect travel and a reversal at the seed head. A lift, a stop, or
    // camera jitter alone must never strip a flower on the way to the face.
    struct Shake {
        Vector3 point,origin,peak,axis;
        float primed,window,still;
        internal Vector3 Swing(Vector3 sample,float dt){
            if(dt<=0)return Vector3.zero;
            if(primed<.14f||(sample-point).sqrMagnitude>.098f*.098f){
                point=origin=sample;axis=Vector3.zero;
                primed=primed<.14f?primed+dt:0;still=window=0;
                return Vector3.zero;
            }
            var move=(sample-point)*(1-Mathf.Exp(-dt*23));
            point+=move;
            var v=move/dt;
            still=v.sqrMagnitude<.096f*.096f?still+dt:0;
            window+=dt;
            if(still>.125f||window>.38f){
                origin=point;axis=Vector3.zero;window=0;
            }
            if(axis==Vector3.zero){
                var delta=point-origin;
                if(delta.sqrMagnitude>.024f*.024f&&v.sqrMagnitude>.17f*.17f){
                    axis=delta.normalized;peak=point;window=0;
                }
            }else{
                float advance=Vector3.Dot(point-peak,axis);
                if(advance>0)peak=point;
                if(advance<-.021f&&Vector3.Dot(v,axis)<-.155f){
                    axis=(point-peak).normalized;peak=point;window=0;
                    return Vector3.ClampMagnitude(v,.92f);
                }
            }
            return Vector3.zero;
        }
    }
    sealed class Dandelion {
        internal Toy stem;
        internal Transform growth,tip,parachutes,rosette,stalk;
        internal readonly Transform[] bracts=new Transform[11];
        internal readonly Bud[] tufts=new Bud[6];
        internal Shake motion;
        internal int seeds;
        internal float dose,age,rest,delay,half;
        internal bool picked;
        internal bool Ripe=>!picked&&age>=1;
    }
    readonly Dandelion[] meadow=new Dandelion[3];
    internal int RipeCount {
        get{int n=0;foreach(var d in meadow)if(d.Ripe)n++;return n;}
    }
    internal int Seeds(int i)=>meadow[i].seeds;
    internal bool CarryingFlower {
        get{foreach(var d in meadow)if(d.stem.Owner!=null)return true;return false;}
    }
    internal bool IsDandelion(Toy t)=>Page==1&&Flower(t)!=null;
    Dandelion Flower(Toy t){
        foreach(var d in meadow)if(d!=null&&d.stem==t)return d;
        return null;
    }
    static bool InSeedbed(Vector3 p){
        float x=(p.x+.026f)/.071f,z=(p.z+.021f)/.035f;
        return x*x+z*z<1;
    }
    void BuildDandelions(){
        GardenPart("Seedbed",root);
        Solid(Node(root,"Ceramic tray",-26,13,-21),130,26,58);
        for(int i=0;i<meadow.Length;i++){
            var d=meadow[i]=new Dandelion();
            var t=Node(root,"Dandelion "+(i+1));
            var basePoint=V(-69+i*43,25,i==1?-11:-25);
            d.half=i==0?33:i==1?49:40;
            t.localRotation=Quaternion.Euler(i==0?-21:i==1?7:-6,0,11-i*11);
            t.localPosition=basePoint+t.localRotation*V(0,d.half,0);
            d.growth=Node(t,"Scape");
            d.growth.localPosition=V(0,-d.half,0);
            d.rosette=Node(root,"Rosette");
            d.rosette.localPosition=basePoint;
            GardenPart("Rosette"+i,d.rosette);
            d.stalk=Part(d.growth,botanicalParts["Puff"],gardenPaint);
            d.parachutes=Node(d.growth,"Crown");
            Part(d.parachutes,botanicalParts["Receptacle"],gardenPaint);
            for(int k=0;k<d.bracts.Length;k++){
                float a=k*2*Mathf.PI/d.bracts.Length;
                d.bracts[k]=Part(d.parachutes,botanicalParts["Bract"],gardenPaint,2.1f*Mathf.Cos(a),-2,-2.1f*Mathf.Sin(a));
            }
            for(int k=0;k<6;k++)d.tufts[k]=FoldingPart("Tuft"+k,d.parachutes,Vector3.zero);
            d.tip=Node(t,"Seed head",0,d.half,0);
            var stem=t.gameObject.AddComponent<CapsuleCollider>();
            stem.height=d.half*.002f;stem.radius=.0031f;
            d.tip.gameObject.AddComponent<SphereCollider>().radius=.015f;
            d.stem=MakeToy(t,.008f,HoldStyle.Dandelion);
            d.stem.Cols[0].sharedMaterial.bounciness=.015f;
            PlantAgain(d);
        }
    }
    static void PlantAgain(Dandelion d){
        var b=d.stem.Body;
        b.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;
        b.isKinematic=true;b.useGravity=false;
        b.position=d.stem.Home;b.rotation=d.stem.HomeRotation;
        foreach(var c in d.stem.Cols)c.isTrigger=true;
        d.growth.gameObject.SetActive(false);
        d.dose=d.age=d.rest=d.delay=0;d.seeds=0;d.picked=false;d.motion=default;
        d.rosette.localScale=new Vector3(.86f,.67f,.86f);
        foreach(var tuft in d.tufts)tuft.tr.gameObject.SetActive(true);
    }
    void Irrigate(float ml){
        for(int i=0;i<meadow.Length;i++){
            var d=meadow[i];
            if(!d.picked)d.dose=Mathf.Min(68,d.dose+ml);
        }
    }
    void Pluck(Dandelion d){
        if(!d.Ripe)return;
        d.picked=true;
        foreach(var c in d.stem.Cols)c.isTrigger=false;
        var b=d.stem.Body;
        b.isKinematic=false;b.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
        b.ResetInertiaTensor();
        Tell(mic?"举到身前轻吹，或轻轻来回摇动":"来回摇一摇，或按 V 开麦克风轻吹",2);
    }
    void Unfold(Dandelion d,int i){
        float t=d.age;
        // Keep the root fixed. Leaves spread first, then the scape pushes
        // a nodding, still closed head above them and rights itself.
        float leaf=Ease(0,.32f,t);
        d.rosette.localScale=new Vector3(.86f+.14f*leaf,.67f+.33f*leaf,.86f+.14f*leaf);
        float rise=Ease(.055f,.70f,t);
        float length=d.half*(.04f+.96f*rise);
        float straighten=Ease(.24f,.71f,t);
        float spring=Mathf.Sin(t*Mathf.PI*2)*Mathf.Sin(t*Mathf.PI);
        d.growth.localRotation=Quaternion.Euler(7*spring,0,(1-i)*(-15*(1-rise)+6*spring));
        d.stalk.localPosition=V(0,length,0);
        d.stalk.localScale=new Vector3(.79f+.21f*rise,length/42,.79f+.21f*rise);
        var crown=d.parachutes;
        crown.localPosition=V(0,2*length,0);
        crown.localRotation=Quaternion.Euler(29*(1-straighten),0,(i==1?-1:1)*(38*(1-straighten)+7*spring));
        crown.localScale=Vector3.one*Mathf.Lerp(.43f,1,Ease(.09f,.52f,t));
        for(int k=0;k<d.bracts.Length;k++){
            float a=k*360f/d.bracts.Length;
            float bend=Ease(.42f+.03f*(k%3),.77f+.02f*(k%4),t);
            d.bracts[k].localRotation=Quaternion.Euler(0,a,0)*Quaternion.AngleAxis(5-bend*(149+5*(k%3)),Vector3.forward);
        }
        for(int k=0;k<d.tufts.Length;k++){
            float offset=((k*5+i)%6)*.025f;
            float open=Ease(.50f+offset,.87f+offset,t);
            d.tufts[k].Open(open);
        }
    }
    void DandelionFrame(float dt){
        Dandelion closest=null;
        float distance=float.MaxValue;
        for(int i=0;i<meadow.Length;i++){
            var d=meadow[i];
            if(!d.picked){
                if(d.dose<8+18*i||d.Ripe)continue;
                if(d.age==0)d.growth.gameObject.SetActive(true);
                d.age=Mathf.Min(1,d.age+dt/(i==0?2.35f:i==1?2.87f:2.62f));
                Unfold(d,i);
                if(d.Ripe)d.seeds=d.tufts.Length;
                continue;
            }
            d.delay-=dt;
            if(d.stem.Owner==null){
                d.motion=default;d.rest+=dt;
                if(d.seeds==0&&d.rest>2.4f)PlantAgain(d);
                continue;
            }
            d.rest=0;
            if(!d.stem.Owner.Present){d.motion=default;continue;}
            if(d.seeds==0)continue;
            var swing=d.motion.Swing(d.tip.position,dt);
            if(swing!=Vector3.zero&&d.delay<=0){
                Scatter(d,.88f,swing);
                continue;
            }
            var head=d.tip.position-root.position;
            if(head.y<.084f||(head.z>-.031f&&head.y<.15f))continue;
            float gap=(head-V(0,155,-186)).sqrMagnitude;
            if(gap<distance){closest=d;distance=gap;}
        }
        if(watered>=1&&!unlocked&&RipeCount>0)Finish("蒲公英长出来了，摘一朵吹吹，或者轻轻摇一摇");
        float force=breath>0?1:airflow.pressure;
        if(closest!=null&&force>=.075f&&closest.delay<=0)Scatter(closest,force,Vector3.zero);
    }
    void Scatter(Dandelion d,float force,Vector3 swing){
        int spawned=0;
        bool shake=swing!=Vector3.zero;
        for(int i=BubbleSlots;i<floating.Length;i++){
            var a=floating[i];
            if(a.life>0)continue;
            float angle=spawned*2.4f+d.seeds+elapsed;
            a.phase=angle;a.age=0;a.life=3.25f+.5f*Mathf.Sin(angle);
            a.tr.position=d.tip.position+V(12*Mathf.Cos(angle),12*Mathf.Sin(angle),4);
            a.velocity=V(86*Mathf.Sin(angle),56+37*Mathf.Cos(angle),22*Mathf.Sin(angle*3))+
                (shake?swing*.32f+V(0,28,26):V(0,0,65+133*force));
            a.tr.localScale=Vector3.one;a.tr.rotation=Quaternion.Euler(0,angle*57,angle*7);
            a.tr.gameObject.SetActive(true);
            if(++spawned==6)break;
        }
        if(spawned==0)return;
        d.delay=shake?.095f:Mathf.Lerp(.34f,.13f,force);
        d.tufts[--d.seeds].tr.gameObject.SetActive(false);
    }
}
}
