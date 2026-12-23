// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using ArPet.Whale;
using static ArPet.DeskArt;

namespace ArPet.Whale {
    // The original glasshouse model has a single geometry pack. Read it once
    // per room and discard the building, keeping just the movable props.
    internal sealed class StudyBotanicalModels : MonoBehaviour {
        internal Journey source;
        void OnDestroy() => source?.UnloadStudyPack();
    }

    public sealed class StudyBubbles : MonoBehaviour {
        Journey props;
        public void Init(WhaleStudy room) {
            props = new Journey(null,room.Testing);
            props.AttachStudyBench(room,transform);
            props.SetupStudyWand();
        }
        public Vector3 Grip => props.StudyWandGrip;
        internal bool Listening => props?.StudyAirActive == true;
        internal void StopBreath() => props?.StopStudyAir();
        public int Blown => props.Blown;
        public float FilmHeight => props.BubbleHeight;
        public void CheckBreath(float value) => props.CheckStudyBreath(value);
        public void Tick(float dt) => props.StepStudyWand(Mathf.Clamp(dt,0,.05f));
        void OnDisable() => props?.RestStudyWand();
        void OnDestroy() => props?.ReleaseStudyBench();
    }
}

namespace ArPet {
internal sealed partial class Journey {
    WhaleStudy studio;
    internal bool StudyAirActive => mic;
    internal void StopStudyAir() { if (mic) StopMic(); }
    StudyPaw wandUser;
    Transform brass;
    Quaternion wandLift,wandAnchor;
    float quietLoss,simulatedAir,wandRest;
    static readonly Vector3 WandPlace = new Vector3(-.212f,.008f,-.206f);
    static readonly Quaternion WandFlat = Quaternion.Euler(0,-24,0);
    internal Vector3 StudyWandGrip => brass.TransformPoint(WandGrip.Socket);

    internal void AttachStudyBench(WhaleStudy room,Transform parent){
        studio=room;Page=1;
        root=Node(parent,"Glasshouse");
        root.position=Vector3.up*.00162f;
        if(!room.TryGetComponent<StudyBotanicalModels>(out var library)){
            library=room.gameObject.AddComponent<StudyBotanicalModels>();
            library.source=new Journey(null,room.Testing);
            library.source.LoadStudyPack();
        }
        foreach(var part in library.source.botanicalParts)botanicalParts.Add(part.Key,part.Value);
        foreach(var f in library.source.folds)folds.Add(f.Key,f.Value);
        gardenPaint=Keep(new Material(Resources.Load<Shader>("Journey/Greenhouse")));
        gardenPaint.SetVector("_TripLight",new Vector4(1.23f,1.28f,1.37f,1));
        spray=Liquid(3,3008);
        gardenFoley=Node(root,"Glasshouse sounds").gameObject.AddComponent<AudioSource>();
        dipNote=GardenAudio("Dip");popNote=GardenAudio("Pop");
    }
    void LoadStudyPack(){
        LoadMeshes("Greenhouse",greenhouse);
        foreach(var model in greenhouse){
            var id=model.name.Substring(6);
            switch(id){
                case "Bench": case "Ironwork": case "Specimens": case "Slides": case "OutsideWoodland":
                case "Border": case "Folio": case "Motes": case "Bowl": case "GiltEdge": case "Bath":
                    Object.Destroy(model);break;
                default:botanicalParts.Add(id,model);break;
            }
        }
        greenhouse.Clear();
    }
    internal void UnloadStudyPack(){
        foreach(var model in botanicalParts.Values) Object.Destroy(model);
        botanicalParts.Clear();folds.Clear();
    }
    internal void ReleaseStudyBench(){
        StopMic();
        foreach(var item in owned)if(item)Object.Destroy(item);
        owned.Clear();
        if(membrane)Object.Destroy(membrane);
        if(legMesh)Object.Destroy(legMesh);
        if(ribbons)Object.Destroy(ribbons);
    }
    // Open only after pickup. BreathMeter is the same calibrated detector as
    // the flower room. No audio file is written and no sample leaves Unity.
    void StartStudyAir(){
        if(testing||studio.MicBusy||mic||!studio.PrepareStudyMicrophone())return;
        ToggleMic();
        studio.Hint(mic?"麦克风已开启":"麦克风不可用",1.6f);
    }
    internal void CheckStudyBreath(float value){
        if(testing)simulatedAir=Mathf.Clamp01(value);
    }
    float StudyAir(float dt){
        if(studio.MicBusy)return 0;
        if(testing)return simulatedAir;
        if(!mic)return 0;
        ReadBreath(dt);
        if(!mic)studio.Hint("麦克风暂时不可用",2);
        return airflow.pressure;
    }
    static Quaternion StudyPalm(StudyPaw h){
        if(h.forward.sqrMagnitude<.01f||Vector3.Cross(h.forward,h.normal).sqrMagnitude<.01f)
            return Quaternion.identity;
        return Quaternion.LookRotation(h.forward,h.normal);
    }
    internal void SetupStudyWand(){
        soap=Liquid(2,3010);
        brass=Node(root,"Brass wand",2,9,-106).Tilt(0,-9);
        GardenPart("Wand",brass);
        wandTip=Node(brass,"Tip",42,0,0);
        BuildFilm(wandTip);
        for(int i=0;i<BubbleSlots;i++)
            floating[i]=new Particle{tr=Ell(root,0,0,0,32,32,32,soap),bubble=true,index=i};
        // ShedBubble scans this array, including the dormant flower slots.
        for(int i=BubbleSlots;i<floating.Length;i++)floating[i]=new Particle();
        RestStudyWand();
    }
    internal void RestStudyWand(){
        if(wandUser?.held=="wand")wandUser.held=null;
        wandUser=null;StopMic();ResetDome();
        simulatedAir=stableHold=readyAir=quietLoss=wandRest=0;
        Blown=Popped=0;
        if(!brass)return;
        brass.SetPositionAndRotation(WandPlace,WandFlat);
        previousTip=wandTip.position;tipVelocity=Vector3.zero;
        wet=16;film.gameObject.SetActive(true);SkinFilm();
        for(int i=0;i<BubbleSlots;i++){
            floating[i].life=0;floating[i].tr.gameObject.SetActive(false);
        }
        for(int i=0;i<soapDrops.Length;i++){
            soapDrops[i].life=0;soapDrops[i].tr.gameObject.SetActive(false);
        }
    }
    bool StudyWandReach(StudyPaw h){
        // A narrow capsule along the handle leaves the neighbouring plate
        // selectable. Also allow the end loop to be picked up off the rug.
        var local=brass.InverseTransformPoint(h.pinch);
        local.x-=Mathf.Clamp(local.x,-.057f,.052f);
        if(!h.mouse)return local.sqrMagnitude<.025f*.025f;
        for(int i=-48;i<=48;i+=24)
            if(studio.MouseNear(brass.TransformPoint(V(i,0,0)),.018f))return true;
        return false;
    }
    void PickStudyWand(StudyPaw h){
        wandUser=h;h.held="wand";quietLoss=0;
        wandLift=WandGrip.AtPickup(studio.cam.transform,h.mouse||h.side==0);
        wandAnchor=Quaternion.Inverse(StudyPalm(h));
        previousTip=h.pinch+wandLift*V(75,0,0);
        stableHold=0;tipVelocity=Vector3.zero;
        StartStudyAir();
    }
    void PutStudyWand(){
        if(wandUser.held=="wand")wandUser.held=null;
        wandUser=null;StopMic();simulatedAir=0;
        if(Attached)ShedBubble();
        ResetDome();SkinFilm();wandRest=.28f;
    }
    static void PlaceStudyShadow(string key,Vector3 p,float radius){
        Shader.SetGlobalVector(key,new Vector4(p.x,p.y,p.z,radius));
    }
    internal void StepStudyWand(float dt){
        if(studio.ResetItems){RestStudyWand();return;}
        elapsed+=dt;
        AdvanceSparkles(dt);
        if(wandUser==null&&!studio.MicBusy){
            foreach(var h in studio.paws){
                if(!h.tracked||h.held!=null||!h.Picking||!StudyWandReach(h))continue;
                PickStudyWand(h);break;
            }
        }
        if(wandUser!=null){
            var h=wandUser;
            quietLoss=h.tracked?0:quietLoss+dt;
            if(studio.MicBusy||h.held!="wand"||quietLoss>.19f||(h.tracked&&(h.released||!h.closed)))PutStudyWand();
            else if(h.tracked){
                // The loop faces the viewer at pickup only. Thereafter both
                // its position and its orientation are relative to the palm.
                var rot=h.mouse?wandLift:StudyPalm(h)*wandAnchor*wandLift;
                brass.SetPositionAndRotation(h.pinch-rot*WandGrip.Socket,rot);
                float floor=.005f-Mathf.Min(brass.position.y,wandTip.position.y-.018f*Mathf.Sqrt(Mathf.Clamp01(1-wandTip.up.y*wandTip.up.y)));
                if(floor>0)brass.position+=Vector3.up*floor;
                StudyFilm(dt,StudyAir(dt));
            }else{
                stableHold=0;tipVelocity=Vector3.zero;
            }
        }
        if(wandUser==null&&wandRest>0){
            float f=Mathf.Min(1,dt/Mathf.Max(.0001f,wandRest));wandRest-=dt;
            brass.SetPositionAndRotation(Vector3.Lerp(brass.position,WandPlace,f),Quaternion.Slerp(brass.rotation,WandFlat,f));
        }
        gardenFoley.volume=studio.ToyGain;
        PlaceStudyShadow("_StudyToy3",wandTip.position,.023f);
        for(int i=0;i<BubbleSlots;i++)if(floating[i].life>0)StudyDrift(floating[i],dt);
    }
    void StudyFilm(float dt,float pressure){
        Vector3 tip=wandTip.position;
        if(dt>0&&stableHold>0){
            var speed=Vector3.ClampMagnitude((tip-previousTip)/dt,1.3f);
            tipVelocity=Vector3.Lerp(tipVelocity,speed,1-Mathf.Exp(-dt*32));
        }
        previousTip=tip;stableHold+=dt;
        if(stableHold<.08f||tip.y<.023f)pressure=0;
        // The study wand has a self-wetting rim. Reuse the original film
        // simulation, including the pressure hysteresis and neck dynamics.
        wet=16;
        if(!film.gameObject.activeSelf)film.gameObject.SetActive(true);
        int popped=Overblown;
        Vector3 before=LobeCentre();
        int steps=pressure>.56f||jet?Mathf.Max(1,Mathf.CeilToInt(240*dt)):1;
        for(int i=0;i<steps&&wet>0;i++)AdvanceFilm(pressure,tip,dt/steps);
        if(wet<=0){
            if(Overblown!=popped)studio.NoticeToy(ToyMoment.Pop,before,1,9);
            return;
        }
        var breeze=wandTip.InverseTransformDirection(Vector3.up*.013f-Vector3.ClampMagnitude(tipVelocity,.66f)*.096f);
        breeze.y=0;
        flutter=Vector3.Lerp(flutter,breeze*Mathf.Clamp01(dome/.10f),1-Mathf.Exp(-dt*17));
        var lift=root.position.y+dome*NeckFraction+.008f-LobeCentre().y;
        if(Attached&&lift>0)flutter+=wandTip.InverseTransformDirection(Vector3.up)*(lift/(1-NeckFraction));
        SkinFilm();
        if(dome*NeckFraction>=LargeStudyBubble)
            studio.NoticeToy(ToyMoment.Globe,LobeCentre(),GlobeSize(dome*NeckFraction),5);
    }
    const float LargeStudyBubble=.033f;
    static float GlobeSize(float r)=>Mathf.InverseLerp(.028f,.112f,r);
    bool TouchStudyBubble(Particle a,Vector3 p){
        foreach(var h in studio.paws)if(h.tracked&&h!=wandUser){
            for(int i=4;i<=20;i+=4)
                if((p-h.joints[i]).sqrMagnitude<(a.radius+.004f)*(a.radius+.004f))return true;
        }
        if(a.age<.04f)return false;
        bool touch=Vector3.Distance(studio.PetHead,p)<.047f+a.radius||
            Vector3.Distance(studio.PetChest,p)<.029f+a.radius||studio.MeetsMitten(p,a.radius);
        if(touch&&a.radius<LargeStudyBubble)studio.BlinkAtFoam();
        return touch;
    }
    void StudyDrift(Particle a,float dt){
        a.life-=dt;a.age+=dt;
        var p=a.tr.position;
        float w=a.phase+a.age*2.3f;
        var wind=V(31*Mathf.Sin(w)+7,16+13*Mathf.Cos(w*.74f),22);
        a.velocity=Vector3.Lerp(a.velocity,wind,1-Mathf.Exp(-dt*2.05f));
        for(int i=a.index+1;i<BubbleSlots;i++){
            var b=floating[i];if(b.life<=0)continue;
            var d=p-b.tr.position;float gap=a.radius+b.radius;
            if(d.sqrMagnitude>=gap*gap)continue;
            float length=Mathf.Max(.00001f,d.magnitude);
            var push=d*((gap-length)*dt*74/length);
            a.velocity+=push;b.velocity-=push;
        }
        p+=a.velocity*dt;
        a.tr.position=p;
        float x=Mathf.Lerp(.066f,.031f,Mathf.InverseLerp(.02f,.13f,a.radius))*Mathf.Exp(-3.3f*a.age)*Mathf.Sin(26*a.age)+.012f*Mathf.Sin(3*w);
        a.tr.localScale=new Vector3(1+x,1-x*1.5f,1+x*.5f)*(2*a.radius);
        a.tr.rotation=Quaternion.Euler(12*Mathf.Sin(w),22*Mathf.Cos(w),8*Mathf.Sin(w*.7f));
        // Follow fresh bubbles even if the wand points past the pet. Older
        // particles become interesting again only when they approach her.
        float distance=Vector3.Distance(studio.PetHead,p)-a.radius;
        bool big=a.radius>=LargeStudyBubble;
        if(big&&(a.age<2.3f||distance<.18f))
            studio.NoticeToy(ToyMoment.Globe,p,GlobeSize(a.radius),4.5f-.1f*a.age);
        if(!big&&(a.age<.65f||distance<.14f))
            studio.NoticeToy(ToyMoment.Stream,p,.48f,2.6f-distance-.12f*Mathf.Abs(a.age-.18f));
        if(TouchStudyBubble(a,p)||p.z>.283f-a.radius||p.x<-.41f+a.radius||p.y<root.position.y+a.radius||p.y>.365f||a.life<=0){
            if(big&&(distance<.22f||a.age<2.3f))studio.NoticeToy(ToyMoment.Pop,p,1,9);
            a.life=0;Burst(p,a.radius);a.tr.gameObject.SetActive(false);
        }
    }
}
}
