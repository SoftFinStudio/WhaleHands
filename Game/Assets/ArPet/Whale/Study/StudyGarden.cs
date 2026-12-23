// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using UnityEngine.Rendering.Universal;
using ArPet.Whale;
using static ArPet.DeskArt;

namespace ArPet.Whale {
    public sealed class StudyGarden : MonoBehaviour {
        Journey props;
        public Vector3 CanGrip => props.StudyCanGrip;
        public Vector3 Seedbed => props.StudySoil;
        internal bool Listening => props?.StudyAirActive == true;
        internal void StopBreath() => props?.StopStudyAir();
        public int Ripe => props.RipeCount;
        public float Water => props.Millilitres;
        public Vector3 FirstFlower => props.StudyFlower;
        public bool Perched => props.ButterflyLanded;
        public bool OnFinger => props.AtFinger;
        internal bool Inviting(int side)=>props.InvitesButterfly(side);
        internal bool OnHair=>props.AtCrown;
        internal Vector3 Visitor=>props.ButterflyPosition;
        internal Vector3 Antennae=>props.ButterflyForward;
        internal int FootHits=>props.FootHits;
        internal float FootMiss=>props.StudyFootMiss;
        internal void AlignCrown()=>props.AfterStudyPose();
        public void Init(WhaleStudy room){
            props=new Journey(null,room.Testing);
            props.AttachStudyBench(room,transform);
            props.SetupStudyGarden();
        }
        public void Tick(float dt)=>props.StepStudyGarden(Mathf.Clamp(dt,.0001f,.05f));
        void OnDisable()=>props?.PauseStudyGarden();
        void OnDestroy()=>props?.ReleaseStudyBench();
    }
}

namespace ArPet {
internal sealed partial class Journey {
    const float Mini=.65f;
    readonly Vector3 canDock=new Vector3(-.235f,.0352f,-.216f);
    readonly Vector3 traySpot=new Vector3(.169f,.00055f,-.212f);
    Transform faucet;
    StudyPaw carrier,gardener;
    Dandelion cut;
    Quaternion canStart;
    float unattended,plantLost,tipAngle,gardenCooldown,canBack,flowerBack,seekHair;
    bool triggerReady;
    internal Vector3 StudySoil=>traySpot+V(0,25,0);
    internal Vector3 StudyFlower=>meadow[0].stem.transform.position;
    internal Vector3 StudyCanGrip=>can.transform.TransformPoint(CanGrip);
    Vector3 StudyFaucet=>faucet.TransformPoint(V(-182,222,52));

    internal void SetupStudyGarden(){
        // Authoring pivots remain in millimetres in the same coordinate
        // system as Glasshouse. Only the kettle and its tap are miniatures.
        var bench=root;
        var tin=Node(root,"Garden can",-182,52,52);
        GardenPart("Can",tin);
        nozzle=Node(tin,"Rose",115,53,0).Tilt(0,0,-48);
        can=tin.gameObject.AddComponent<Toy>();
        faucet=Node(bench,"Faucet");root=faucet;
        BuildWater();
        root=bench;
        falls.SetParent(root,false);
        foreach(var tr in droplets)tr.SetParent(root,false);
        foreach(var c in faucet.GetComponentsInChildren<Collider>())c.enabled=false;
        faucet.localScale=Vector3.one*Mini;
        faucet.position=canDock-V(-182,52,52)*Mini;
        tin.localScale=Vector3.one*Mini;
        Keep(inside.GetComponent<MeshFilter>().sharedMesh);
        // Reuse all six folded tuft meshes per flower, with their original
        // hinges, staggered opening and individual airborne seeds.
        root=Node(bench,"Seedbed tray");
        root.position=traySpot+V(26,0,21);
        BuildDandelions();
        foreach(var c in root.GetComponentsInChildren<Collider>(true))c.enabled=false;
        foreach(var d in meadow){
            d.stem.Body.interpolation=RigidbodyInterpolation.None;
            Keep(d.stem.Cols[0].sharedMaterial);
            foreach(var b in d.tufts)Keep(b.mesh);
        }
        root=bench;
        for(int i=BubbleSlots;i<floating.Length;i++){
            var seed=Part(root,botanicalParts["Sail"],gardenPaint);
            seed.gameObject.SetActive(false);
            floating[i]=new Particle{tr=seed,index=i};
        }
        fly=Node(root,"Swallowtail",78,181,14);
        GardenPart("Moth",fly);
        BuildButterflyLegs();
        for(int i=0;i<2;i++){
            wings[i]=Node(fly,"Wing");
            GardenPart("Wing"+i,wings[i]);
        }
        fly.localScale=Vector3.one*.72f;
        movingAir=Node(root,"Spring water").gameObject.AddComponent<AudioSource>();
        movingAir.clip=GardenAudio("Sprinkle");movingAir.loop=true;
        movingAir.playOnAwake=false;movingAir.volume=0;
        PauseStudyGarden();
    }
    internal void PauseStudyGarden(){
        if(carrier?.held=="can")carrier.held=null;
        if(gardener?.held=="puff")gardener.held=null;
        carrier=gardener=null;cut=null;
        StopMic();
        if(oldOpaque.HasValue&&studio&&studio.cam)
            studio.cam.GetUniversalAdditionalCameraData().requiresColorOption=oldOpaque.Value;
        oldOpaque=null;
        if(!movingAir)return;
        movingAir.Stop();movingAir.volume=0;
        can.transform.SetPositionAndRotation(canDock,Quaternion.identity);
        Millilitres=Capacity*.56f;TapOn=pouring=touchedLever=false;
        canBack=flowerBack=elapsed=gardenCooldown=tipAngle=leverWait=leverAngle=watered=0;
        lever.localRotation=Quaternion.identity;
        slosh=sloshRate=Vector3.zero;
        System.Array.Clear(rain,0,rain.Length);
        System.Array.Clear(sprayDrops,0,sprayDrops.Length);
        DrawStudyWater();
        foreach(var d in meadow){PlantAgain(d);d.growth.localScale=Vector3.one;}
        for(int i=BubbleSlots;i<floating.Length;i++){
            floating[i].life=0;floating[i].tr.gameObject.SetActive(false);
        }
        visitor=-1;wary=folded=planted=seekHair=0;watch[0]=watch[1]=default;
        System.Array.Copy(restLegs,posedLegs,restLegs.Length);
        legMesh.vertices=posedLegs;legMesh.RecalculateNormals();
        flight=Flight.Forage;flightClock=3.25f;
        flightVelocity=Vector3.zero;
        fly.position=StudySoil+V(-49,114,48);
        destination=StudySoil+V(13,78,-5);
    }
    internal void StepStudyGarden(float dt){
        if(studio.ResetItems){PauseStudyGarden();return;}
        if(!oldOpaque.HasValue){
            var c=studio.cam.GetUniversalAdditionalCameraData();
            oldOpaque=c.requiresColorOption;c.requiresColorTexture=true;
        }
        elapsed+=dt;gardenCooldown-=dt;
        if(!testing&&!movingAir.isPlaying)movingAir.Play();
        HandleStudyCan(dt);
        int sub=Mathf.Max(1,Mathf.CeilToInt(dt*75));
        for(int i=0;i<sub;i++)StepStudyWater(dt/sub);
        DrawStudyWater();
        GrowStudyPlants(dt);StudyButterfly(dt);
        PlaceStudyShadow("_StudyToy0",can.transform.position,.043f);
        PlaceStudyShadow("_StudyToy1",StudySoil,.062f);
        PlaceStudyShadow("_StudyToy2",fly.position,.022f);
        float gain=studio.ToyGain;
        gardenFoley.volume=gain;
        movingAir.volume=gain<=0?0:Mathf.Lerp(movingAir.volume,TapOn||pouring?.18f*gain:0,dt*10);
    }
    void HandleStudyCan(float dt){
        leverWait-=dt;
        bool contact=false;
        Vector3 knob=lever.TransformPoint(V(0,9,-38));
        foreach(var h in studio.paws){
            if(!h.tracked||h.held!=null)continue;
            if(h.mouse?h.pressed&&studio.MouseNear(knob,.016f):Vector3.Distance(h.index,knob)<.017f){
                contact=true;
                if(!touchedLever&&leverWait<=0){
                    leverWait=.36f;TapOn=!TapOn;
                    studio.ToySound(TapOn?StudyFoley.LatchOn:StudyFoley.LatchOff,knob,.155f);
                }
                continue;
            }
            if(carrier!=null||!h.Picking)continue;
            bool handle=h.mouse?studio.MouseNear(StudyCanGrip,.019f):Vector3.Distance(h.pinch,StudyCanGrip)<.026f;
            bool body=h.mouse?studio.MouseNear(can.transform.position,.041f):Vector3.Distance(h.pinch,can.transform.position)<.049f;
            if(!handle&&!body)continue;
            carrier=h;h.held="can";unattended=0;
            triggerReady=!h.trigger;
            canStart=Quaternion.Inverse(StudyPalm(h));
        }
        touchedLever=contact;
        leverAngle=Mathf.MoveTowards(leverAngle,TapOn?39:0,dt*278);
        lever.localRotation=Quaternion.Euler(leverAngle,0,0);
        if(carrier!=null){
            var h=carrier;
            unattended=h.tracked?0:unattended+dt;
            if(h.held!="can"||unattended>.19f||h.tracked&&(h.released||!h.closed)){
                if(h.held=="can")h.held=null;
                carrier=null;canBack=.32f;
            }else if(h.tracked){
                if(!h.trigger)triggerReady=true;
                var turn=StudyPalm(h)*canStart;
                float wanted=Mathf.Clamp(-Mathf.DeltaAngle(0,turn.eulerAngles.z)*1.38f,0,77);
                if(h.mouse)wanted=0;
                if(h.trigger&&triggerReady)wanted=75;
                tipAngle=Mathf.Lerp(tipAngle,wanted,1-Mathf.Exp(-dt*15));
                var q=Quaternion.Euler(0,0,-tipAngle);
                var pos=h.pinch-q*(CanGrip*Mini);
                if(h.mouse){
                    var aim=studio.MouseAt(StudySoil.y);
                    pos=aim+V(-84,111,0);
                }
                pos.y=Mathf.Max(pos.y,canDock.y+tipAngle*.00084f);
                can.transform.SetPositionAndRotation(pos,q);
                var kick=Vector3.ProjectOnPlane(h.velocity-lastCanSpeed,Vector3.up);
                sloshRate+=Vector3.ClampMagnitude(kick,.24f)*14;
                lastCanSpeed=h.velocity;
            }
        }
        if(carrier==null&&canBack>0){
            float t=Mathf.Clamp01(dt/canBack);canBack-=dt;
            var tin=can.transform;
            tin.SetPositionAndRotation(Vector3.Lerp(tin.position,canDock,t),Quaternion.Slerp(tin.rotation,Quaternion.identity,t));
            tipAngle=0;
        }
        sloshRate-=(slosh*182+sloshRate*9)*dt;
        slosh=Vector3.ClampMagnitude(slosh+sloshRate*dt,.16f);
    }
    bool StudyImpact(int lane,Vector3 before,ref Parcel drop){
        var p=drop.p;
        Vector3 at;
        if(lane==5){
            var kettle=can.transform;
            float height=kettle.position.y+.041f*Mini;
            if(kettle.up.y>.78f&&Crossed(before,p,height,out at)&&
                Vector3.ProjectOnPlane(at-kettle.position,Vector3.up).sqrMagnitude<.028f*.028f){
                if(Millilitres<Capacity&&Millilitres+drop.amount>=Capacity)
                    studio.Hint("水壶已满",2);
                Millilitres=Mathf.Min(Capacity,Millilitres+drop.amount);
                drop.p=at;Splash(at,lane);return true;
            }
        }else{
            if(Crossed(before,p,StudySoil.y,out at)){
                var d=at-StudySoil;
                if(d.x*d.x+3.3f*d.z*d.z<.072f*.072f){
                    Irrigate(drop.amount);
                    watered=Mathf.Clamp01(watered+drop.amount/64);
                    drop.p=at;Splash(at,lane);return true;
                }
            }
            if((studio.PetHead-p).sqrMagnitude<.046f*.046f){
                if(gardenCooldown<=0){
                    studio.Feedback("tap",p,drop.v,.35f);gardenCooldown=1.7f;
                }
                Splash(p,lane);return true;
            }
        }
        if(p.y>root.position.y)return false;
        drop.p.y=root.position.y;Splash(drop.p,lane);return true;
    }
    void StepStudyWater(float dt){
        pouring=carrier!=null&&carrier.tracked&&tipAngle>28&&Millilitres>0;
        float dose=pouring?Mathf.Min(Millilitres,dt*63*Mathf.InverseLerp(17,67,tipAngle)):0;
        if(dose>0){
            Millilitres-=dose;
            if(Millilitres<=0)studio.Hint("水壶已空",3);
        }
        newest=(newest+1)%History;
        for(int j=0;j<Sources;j++){
            for(int i=0;i<History;i++){
                ref var d=ref rain[j,i];if(d.amount<=0)continue;
                if(d.impact){d.amount=0;continue;}
                Vector3 before=d.p;
                d.p+=d.v*dt+Vector3.down*(4.905f*dt*dt);
                d.v+=Vector3.down*(9.81f*dt);d.age+=dt;
                d.impact=StudyImpact(j,before,ref d);
            }
            if(j==5){
                if(leverAngle>0)rain[j,newest]=new Parcel{p=StudyFaucet,v=Vector3.down*.53f,
                    amount=leverAngle/39*dt*145,width=.0033f*Mathf.Sqrt(leverAngle/39)};
            }else if(dose>0){
                float a=j*Mathf.PI*.5f;
                var dir=j==0?Vector3.zero:nozzle.right*Mathf.Cos(a)+nozzle.forward*Mathf.Sin(a);
                rain[j,newest]=new Parcel{p=nozzle.position+.003f*nozzle.up+.005f*dir,v=nozzle.up*.24f+.041f*dir,
                    amount=dose/5,width=j==0?.0013f:.00096f};
            }
        }
        for(int i=0;i<sprayDrops.Length;i++){
            ref var d=ref sprayDrops[i];if(d.amount<=0)continue;
            d.amount-=dt;d.v+=Vector3.down*(9.81f*dt);d.p+=d.v*dt;
            if(d.p.y<root.position.y+.001f)d.amount=0;
        }
    }
    void DrawStudyWater(){
        DrawWater();
        if(Millilitres<=0)return;
        var up=(Vector3.up+slosh).normalized;
        var surface=can.transform.position+up*(LiquidHeight(Millilitres)*Mini);
        inside.position=surface;
        reservoirGlass.SetVector("_Level",new Vector4(up.x,up.y,up.z,Vector3.Dot(up,surface)));
    }
    void GrowStudyPlants(float dt){
        for(int i=0;i<3;i++){
            var d=meadow[i];
            if(d.picked||d.dose<8+18*i)continue;
            if(!d.Ripe){
                if(d.age==0)d.growth.gameObject.SetActive(true);
                d.age=Mathf.Min(1,d.age+dt/(i==0?2.35f:i==1?2.87f:2.62f));
                Unfold(d,i);
                if(d.Ripe){
                    d.seeds=6;
                    if(i==0){
                        studio.Feedback("flower",d.tip.position,Vector3.zero,.35f);
                    }
                }
            }
            if(!d.Ripe||cut!=null||studio.MicBusy)continue;
            foreach(var h in studio.paws){
                if(!h.tracked||!h.Picking||h.held!=null)continue;
                var t=d.stem.transform;
                var p=t.InverseTransformPoint(h.pinch);
                p.y-=Mathf.Clamp(p.y,-d.half*.0007f,d.half*.001f);
                bool reach=h.mouse?studio.MouseNear(t.position,.019f)||studio.MouseNear(d.tip.position,.02f):p.sqrMagnitude<.024f*.024f;
                if(!reach)continue;
                gardener=h;cut=d;h.held="puff";d.picked=true;plantLost=0;
                StartStudyAir();
                break;
            }
        }
        if(cut!=null)CarryStudyFlower(dt);
        for(int i=BubbleSlots;i<floating.Length;i++){
            var a=floating[i];if(a.life<=0)continue;
            a.life-=dt;a.age+=dt;
            float drift=Mathf.Sin(a.phase+elapsed*2.3f);
            a.velocity=Vector3.Lerp(a.velocity,V(26*drift,-24+8*Mathf.Cos(a.phase+elapsed*3),17),1-Mathf.Exp(-dt*1.6f));
            a.tr.position+=a.velocity*dt;
            a.tr.localScale=Vector3.one*Mathf.Clamp01(a.life*2);
            a.tr.rotation=Quaternion.Euler(18*Mathf.Cos(3*a.age+a.phase),a.phase*57+a.age*44,15*drift-a.velocity.x*145);
            if((a.tr.position-studio.PetHead).sqrMagnitude<.047f*.047f){
                if(gardenCooldown<=0){
                    gardenCooldown=1.65f;
                    studio.Feedback("flower",a.tr.position,a.velocity,.65f);
                }
                a.life=0;
            }
            if(a.life<=0||a.tr.position.y<.005f){a.life=0;a.tr.gameObject.SetActive(false);}
        }
    }
    void CarryStudyFlower(float dt){
        var d=cut;var h=gardener;var t=d.stem.transform;
        if(h==null){
            if(d.seeds>0){
                float f=Mathf.Clamp01(dt/Mathf.Max(.0001f,flowerBack));
                t.SetPositionAndRotation(Vector3.Lerp(t.position,d.stem.Home,f),Quaternion.Slerp(t.rotation,d.stem.HomeRotation,f));
            }else d.growth.localScale=Vector3.one*Mathf.Clamp01(flowerBack*3);
            flowerBack-=dt;
            if(flowerBack<=0){
                if(d.seeds==0){PlantAgain(d);d.growth.localScale=Vector3.one;}
                else d.picked=false;
                cut=null;
            }
            return;
        }
        plantLost=h.tracked?0:plantLost+dt;
        if(h.held!="puff"||plantLost>.2f||h.tracked&&(h.released||!h.closed)||studio.MicBusy){
            if(h.held=="puff")h.held=null;
            d.motion=default;gardener=null;StopMic();flowerBack=.34f;
            return;
        }
        if(!h.tracked)return;
        t.SetPositionAndRotation(h.pinch,Quaternion.Euler(9,0,-12));
        d.delay-=dt;
        float pressure=StudyAir(dt);
        if(d.seeds<=0||d.delay>0)return;
        var swing=d.motion.Swing(d.tip.position,dt);
        if(Vector3.Distance(d.tip.position,studio.Mouth)<.045f){
            if(gardenCooldown<=0){
                studio.Feedback("flower",d.tip.position,Vector3.zero,1);
                gardenCooldown=2;
            }
            Scatter(d,.87f,(d.tip.position-studio.Mouth).normalized*.46f);
        }else if(swing.sqrMagnitude>0)Scatter(d,.87f,swing);
        else if(pressure>.075f||h.mouse&&h.trigger)Scatter(d,h.mouse&&h.trigger?1:pressure,Vector3.zero);
        if(d.seeds==0)StopMic();
    }

    // A fingertip invitation is maintained through small tracking gaps, and
    // slow motion after landing carries the insect rather than startling it.
    static bool StudyPointing(StudyPaw h,bool soft){
        if(!h.tracked||h.held!=null||h.mouse||h.index.y<.034f)return false;
        var j=h.joints;
        float span=Vector3.Distance(j[0],j[9]);
        if(span<.018f)return false;
        float extra=soft?.094f:0;
        float reach=Vector3.Distance(j[0],j[8])/span;
        if(h.curl>.28f+extra||reach<1.44f-extra||Vector3.Distance(j[8],j[4])<.36f*span)return false;
        for(int i=12;i<=20;i+=4){
            float length=Vector3.Distance(j[i],j[0])/span;
            if(length>1.48f+extra||reach-length<.18f-extra)return false;
        }
        return true;
    }
    internal bool AtCrown=>visitor==2&&ButterflyLanded;
    internal float StudyFootMiss{
        get{
            float gap=0;
            for(int i=0;i<6;i++)gap=Mathf.Max(gap,Vector3.Distance(Toe(i),toeSites[i]));
            return gap;
        }
    }
    // The final pose is evaluated after input. Translate the six planted
    // feet alongside the body, preserving the fitted leg shape.
    Vector3 crownBeforePose;
    internal void AfterStudyPose(){
        if(!AtCrown)return;
        var delta=studio.GardenCrown-crownBeforePose;
        fly.position+=delta;perchCentre+=delta;
        for(int i=0;i<6;i++)toeSites[i]+=delta;
        crownBeforePose=studio.GardenCrown;
    }
    void StudyPerch(Vector3 tip,Vector3 axis,bool hair){
        if(axis.sqrMagnitude<.001f)axis=Vector3.back;
        axis.Normalize();
        var up=Vector3.ProjectOnPlane(hair?studio.GardenUp:Vector3.up,axis);
        if(up.sqrMagnitude<.021f){
            up=Vector3.ProjectOnPlane(perchNormal,axis);
            if(up.sqrMagnitude<.01f)up=Vector3.ProjectOnPlane(Vector3.back,axis);
        }
        up.Normalize();
        perchNormal=up;
        var across=Vector3.Cross(up,axis);
        var centre=hair?tip:tip+axis*.006f;
        FootHits=0;
        Vector3 sum=Vector3.zero;
        for(int i=0;i<6;i++){
            int pair=i%3;
            float side=(i<3?-1:1)*(pair==1?.0022f:.0018f);
            float height=hair?0:Mathf.Sqrt(.0042f*.0042f-side*side);
            var site=centre+axis*((1-pair)*.003f)+across*side;
            if(!hair&&studio.StudyIndexPatch(visitor,site,up,out var hit)){
                toeSites[i]=hit;FootHits++;
            }else toeSites[i]=site+up*height;
            sum+=toeSites[i];
        }
        perchCentre=sum/6+up*(hair?.0051f:.0054f);
        var rootward=hair?axis:(studio.paws[visitor].joints[5]-tip).normalized;
        var faced=Vector3.RotateTowards(axis,rootward,12*Mathf.Deg2Rad,0);
        perchRotation=Quaternion.LookRotation(faced,up);
    }
    void StudyEscape(){
        visitor=-1;watch[0]=watch[1]=default;
        flight=Flight.Flee;flightClock=1.1f;wary=2.4f;
        destination=StudySoil+V(-28,192,33);
    }
    void ObserveStudyPaws(float dt){
        for(int i=0;i<2;i++){
            var h=studio.paws[i];ref var w=ref watch[i];
            bool visiting=visitor==i;
            if(!StudyPointing(h,w.active)){
                w.absent+=dt;
                if(visiting&&(w.absent>PoseGrace||h.held!=null)){StudyEscape();return;}
                if(!visiting)w=default;
                continue;
            }
            if(wary>0)continue;
            var tip=h.index;
            if(visiting&&ButterflyLanded){
                if(w.MovingFast(tip,dt)){StudyEscape();return;}
                w.absent=0;
            }else{
                if(!w.active){w.active=true;w.centre=w.anchor=tip;}
                w.absent=0;
                w.centre=Vector3.Lerp(w.centre,tip,1-Mathf.Exp(-dt*15));
                if((w.centre-w.anchor).magnitude>.019f){
                    if(visiting){StudyEscape();return;}
                    w.quiet=0;w.anchor=w.centre;
                }
                if((w.centre-tip).magnitude<.016f)w.quiet+=dt;
                if(!visiting&&(visitor<0||visitor==2)&&w.quiet>InviteAfter){
                    visitor=i;visiting=true;flight=Flight.Inspect;flightClock=.74f;
                }
            }
            if(visiting){
                var axis=(h.joints[7]-tip).normalized;
                if(axis.sqrMagnitude<.05f)axis=(h.joints[5]-tip).normalized;
                StudyPerch(tip,axis,false);
            }
        }
    }
    internal bool AtFinger=>ButterflyLanded&&(visitor==0||visitor==1);
    internal bool InvitesButterfly(int side)=>visitor==side||watch[side].active;
    void StudyButterfly(float dt){
        flightClock-=dt;wary-=dt;
        ObserveStudyPaws(dt);
        bool hair=visitor==2;
        if(hair){
            if(!studio.CanPlay||studio.MovingLid)StudyEscape();
            else if(ButterflyLanded&&flightClock<=0){
                // Leaving her hair voluntarily is not a scare. Preserve any invitation
                // that already started on a player's finger.
                visitor=-1;flight=Flight.Forage;flightClock=2.1f;
                destination=StudySoil+V(-42,142,51);
            }
        }
        if(visitor<0&&flightClock<=0){
            if(studio.CanPlay&&!studio.MovingLid&&wary<=0&&elapsed>=seekHair){
                visitor=2;flight=Flight.Inspect;flightClock=1;seekHair=elapsed+Vary(28,46);
            }else{
                flight=Flight.Forage;flightClock=2.1f;
                destination=StudySoil+V(Vary(-66,37),Vary(89,150),Vary(-9,87));
            }
        }
        if(visitor==2){
            crownBeforePose=studio.GardenCrown;
            StudyPerch(crownBeforePose,Vector3.ProjectOnPlane(Vector3.back,studio.GardenUp),true);
            foreach(var h in studio.paws)
                if(h.tracked&&!h.mouse&&(h.index-fly.position).magnitude<.024f)StudyEscape();
        }
        Vector3 goal=destination;
        float speed=.157f,response=5,settle=0;
        if(flight==Flight.Forage){
            // Leave the pot clear as the can rises, before the first jet
            // reaches the leaves. Resume the foraging path once it is down.
            if(carrier!=null)goal=StudySoil+V(-104,143,98);
            goal+=V(17*Mathf.Sin(elapsed*4),12*Mathf.Cos(elapsed*6),11*Mathf.Sin(elapsed*3));
        }
        if(carrier!=null&&flight!=Flight.Flee&&
            (Vector3.Distance(fly.position,nozzle.position)<.056f||Vector3.Distance(fly.position,can.transform.position)<.067f)){
            StudyEscape();
            goal=destination=StudySoil+V(-123,157,112);
        }
        if(flight==Flight.Flee){speed=.35f;response=8;}
        if(flight==Flight.Inspect){
            goal=perchCentre+V(17*Mathf.Cos(elapsed*3.4f),39+6*Mathf.Sin(elapsed*5),7);
            speed=.21f;
            if(flightClock<0&&(goal-fly.position).magnitude<.046f){flight=Flight.Descend;flightClock=.65f;}
        }
        if(flight==Flight.Descend||ButterflyLanded){
            goal=perchCentre;
            float dist=Vector3.Distance(goal,fly.position);
            if(!ButterflyLanded&&(dist<.004f||flightClock<=0&&dist<.012f)){
                flight=Flight.Landed;flightClock=2.8f;
                // A spontaneous visit is only a reaction. Affection is
                // earned when the player deliberately offers a finger.
                studio.Feedback("butterfly",goal,flightVelocity,visitor==2?.08f:.55f);
            }
            response=8;speed=.125f;
            settle=ButterflyLanded?1:1-Mathf.InverseLerp(.005f,.022f,dist);
        }
        folded=Mathf.MoveTowards(folded,settle,dt*(settle>folded?3.5f:9));
        var target=Vector3.ClampMagnitude((goal-fly.position)*response,speed);
        flightVelocity=Vector3.Lerp(flightVelocity,target,1-Mathf.Exp(-dt*11));
        if(ButterflyLanded){
            flightVelocity=Vector3.zero;
            fly.position=Vector3.Lerp(fly.position,perchCentre,folded*folded);
        }else fly.position+=flightVelocity*dt;
        float bank=Mathf.Clamp(-flightVelocity.x*94,-24,24);
        float yaw=Mathf.Atan2(flightVelocity.x,flightVelocity.z)*Mathf.Rad2Deg;
        float pitch=Mathf.Clamp(-flightVelocity.y*92,-28,19)-6;
        var body=flight==Flight.Descend||ButterflyLanded?perchRotation:Quaternion.Euler(pitch,yaw,bank);
        fly.rotation=Quaternion.Slerp(fly.rotation,body,1-Mathf.Exp(-dt*(ButterflyLanded?20:9)));
        PlantFeet(dt);
        flightBeat+=dt*(flight==Flight.Flee?12:7+Mathf.Cos(elapsed*3))*2*Mathf.PI;
        float angle=Mathf.Lerp(16+44*Mathf.Sin(flightBeat),38+21*Mathf.Sin(elapsed*2.8f)+4*Mathf.Sin(elapsed*6),folded);
        for(int i=0;i<2;i++)wings[i].localRotation=Quaternion.Euler(0,0,(i==0?-1:1)*angle);
    }
}
}
