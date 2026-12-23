// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using static ArPet.DeskArt;
namespace ArPet {
internal sealed partial class Journey {
    Toy can,wand;
    Transform nozzle,water,wandTip,fly,film;
    readonly Transform[] flowers=new Transform[3];
    readonly Transform[] wings=new Transform[2];
    internal float watered;
    internal int Popped {get;private set;}
    internal Vector3 FirstBubble=>System.Array.Find(floating,a=>a.bubble&&a.life>0)?.tr.position??Vector3.zero;
    internal Vector3 WaterCentre=>water.position;
    internal bool HasRipple=>splash<.9f;
    internal bool InAir(bool bubbles)=>System.Array.Exists(floating,a=>a.bubble==bubbles&&a.life>0);
    float ringClock,splash,wet;
    sealed class Particle {
        internal Transform tr;
        internal Vector3 velocity;
        internal float life,radius,age,phase;
        internal bool bubble;
        internal int index;
    }
    const int BubbleSlots=96;
    readonly Particle[] floating=new Particle[BubbleSlots+3*36];
    void BuildGarden(){
        watered=ringClock=wet=0;
        pouring=false;System.Array.Clear(pools,0,pools.Length);wake=Vector3.zero;splash=2;
        var pot=Node(root,"Oxblood iris vase",48,0,64);
        var pc=pot.gameObject.AddComponent<BoxCollider>();pc.size=V(85,60,85);pc.center=V(0,30,0);
        Plant(pot);

        var tin=Node(root,"Watering can",-182,52,52);
        GardenPart("Can",tin);
        var handle=Node(tin,"Side grip").Tilt(0,-19);
        handle.gameObject.AddComponent<GripSite>().Set(HoldStyle.Handle);
        Vector3 Arc(float a)=>V(-47-44*Mathf.Cos(a),5+38*Mathf.Sin(a),0);
        for(int i=0;i<14;i++)
            Segment(handle,Arc((i-7)*Mathf.PI/14),Arc((i-6)*Mathf.PI/14),.0075f);
        Segment(tin,V(42,-24,0),V(111,50,0),.009f);
        nozzle=Node(tin,"Rose",115,53,0).Tilt(0,0,-48);
        var rose=nozzle.gameObject.AddComponent<CapsuleCollider>();rose.height=.024f;rose.radius=.014f;
        // A flat foot below the round body, with the neck clear for refilling.
        var belly=tin.gameObject.AddComponent<SphereCollider>();belly.radius=.055f;belly.center=V(0,4,0);
        for(int j=0;j<3;j++)Solid(Node(tin,"Foot",0,-45,0).Tilt(0,j*60),59,12,34);
        can=MakeToy(tin,.16f);can.Cols[0].sharedMaterial.bounciness=.02f;
        can.Body.centerOfMass=V(-4,-17,0);
        BuildWater();
        var basin=Node(root,"Footed coupe",166,0,-42);
        GardenPart("Bowl",basin,Liquid(5,3005));
        GardenPart("GiltEdge",basin);
        GardenPart("Bath",basin,Liquid(9,3001));
        for(int i=0;i<20;i++){
            var side=Node(basin,"Side").Tilt(0,i*18);
            Solid(Node(side,"Rim",64,34,0).Tilt(0,0,-30),5,23,21);
            Solid(Node(side,"Lower wall",48,20,0).Tilt(0,0,-66),6,31,17);
        }
        water=Part(basin,PoolMesh(),dishSurface,0,34,0);
        wand=BubbleStick();
        BuildDandelions();
        Popped=0;SoilJets=0;
        fly=Node(root,"Butterfly",78,181,14);
        GardenPart("Moth",fly);
        BuildButterflyLegs();
        for(int i=0;i<2;i++){
            wings[i]=Node(fly,"Wing");
            GardenPart("Wing"+i,wings[i]);
        }
        for(int i=0;i<floating.Length;i++){
            bool bubble=i<BubbleSlots;
            Transform tr=bubble?Ell(root,0,0,0,32,32,32,soap):Part(root,botanicalParts["Sail"],gardenPaint);
            tr.gameObject.SetActive(false);
            floating[i]=new Particle{tr=tr,bubble=bubble,index=i};
        }
        GardenFrame(0);
    }
    static void Segment(Transform parent,Vector3 from,Vector3 to,float radius){
        var tr=Node(parent,"Contact");
        tr.localPosition=(from+to)*.5f;
        tr.localRotation=Quaternion.FromToRotation(Vector3.up,to-from);
        var c=tr.gameObject.AddComponent<CapsuleCollider>();
        c.radius=radius;c.height=(to-from).magnitude+2*radius;
    }
    Toy BubbleStick(){
        var t=Node(root,"Bubble wand",2,9,-106).Tilt(0,-9);
        GardenPart("Wand",t);
        Segment(t,V(-59,0,0),V(26,0,0),.006f);
        wandTip=Node(t,"Tip",42,0,0);
        BuildFilm(wandTip);
        for(int i=0;i<8;i++){
            var sector=Node(wandTip,"Ring").Tilt(0,45*i);
            Solid(Node(sector,"Edge",18,0,0),7,8,15);
        }
        var stick=MakeToy(t,.026f,HoldStyle.BubbleWand);
        stick.Cols[0].sharedMaterial.bounciness=.03f;
        return stick;
    }
    void GardenFrame(float dt){
        Blossom(dt);DrawWater();
        Vector3 surface=water.position;
        ringClock-=dt;splash+=dt;
        foreach(var hand in Hands)if(hand.Present){
            Vector3 tip=hand.Pad(1);Vector3 d=tip-surface;
            if(Vector3.ProjectOnPlane(d,Vector3.up).sqrMagnitude<.062f*.062f&&Mathf.Abs(d.y)<.014f){
                if(ringClock<=0&&(splash>1||Vector3.Distance(wake,tip)>.009f))Disturb(tip);
            }
        }
        dishSurface.SetVector("_PreviousWake",prevWake);
        prevWake.w+=dt;
        dishSurface.SetVector("_Wake",new Vector4(wake.x,wake.y,wake.z,splash));
        wet-=dt;
        DandelionFrame(dt);
        if(wand.Owner!=null&&WandGrip.TouchesWater(wandTip,surface)){
            if(wet<=0&&ringClock<=0)Disturb(wandTip.position);
            if(wet<=0)Tell(mic?"举到身前，对着麦克风慢慢吹气":"按 V 开麦克风，再把圆环举到身前吹气");
            wet=16;
        }
        SoapStep(dt);
        foreach(var a in floating)if(a.life>0){
            a.life-=dt;
            if(a.bubble)DriftBubble(a,dt);
            else{
                a.age+=dt;
                float drift=Mathf.Sin(a.phase+elapsed*2.3f);
                a.velocity=Vector3.Lerp(a.velocity,V(26*drift,-27+8*Mathf.Cos(a.phase+elapsed*3),17),1-Mathf.Exp(-dt*1.6f));
                a.tr.position+=a.velocity*dt;
                a.tr.localScale=Vector3.one*(1.16f*Mathf.Clamp01(a.life*2));
                a.tr.rotation=Quaternion.Euler(18*Mathf.Cos(3*a.age+a.phase),a.phase*57+a.age*44,
                    Mathf.Clamp(-a.velocity.x*160,-35,35)+15*Mathf.Sin(a.phase+a.age*4));
            }
            if(a.life<=0)a.tr.gameObject.SetActive(false);
        }
        FollowButterfly(dt);
    }
}
}
