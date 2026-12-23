// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using static ArPet.DeskArt;
namespace ArPet {
internal sealed partial class Journey {
    const int Hoops=44,SectorsFilm=72;
    const float MaxDome=.307f,BigFilm=.056f,DetachHeight=.038f;
    const float NeckFraction=.482f;
    const float Rim=.0154f;
    readonly Vector3[] filmPoints=new Vector3[(Hoops+1)*SectorsFilm];
    readonly Vector3[] spokes=new Vector3[SectorsFilm];
    Mesh membrane;
    float dome,neck,stopped,readyAir,jetTime,overfill,releasePower,swingTime,stableHold;
    bool jet;
    Vector3 flutter,tipVelocity,previousTip,releaseCarry;
    internal bool Attached=>dome>=DetachHeight;
    internal float ApertureFacing=>Vector3.Dot(wandTip.up,(wandTip.position-desk.Cam.transform.position).normalized);
    internal int Overblown {get;private set;}
    internal float BubbleHeight=>dome;
    internal int Blown {get;private set;}
    internal float LastRadius {get;private set;}
    internal bool Blowing=>dome>.001f;
    internal bool WandReady=>wet>0&&wand.Owner!=null&&wandTip.position.y-root.position.y>.082f&&
        (wandTip.position.z-root.position.z<-.025f||wandTip.position.y-root.position.y>.148f);
    void BuildFilm(Transform end){
        var mat=Liquid(4);mat.SetFloat("_Side",0);
        membrane=new Mesh{name="Soap film"};membrane.MarkDynamic();
        var ids=new int[Hoops*SectorsFilm*6];
        int k=0;
        for(int i=0;i<SectorsFilm;i++){
            float a=i*2*Mathf.PI/SectorsFilm;
            spokes[i]=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
            for(int j=0;j<Hoops;j++){
                int p=j*SectorsFilm+i,q=j*SectorsFilm+(i+1)%SectorsFilm;
                ids[k++]=p;ids[k++]=p+SectorsFilm;ids[k++]=q;
                ids[k++]=q;ids[k++]=p+SectorsFilm;ids[k++]=q+SectorsFilm;
            }
        }
        membrane.vertices=filmPoints;membrane.triangles=ids;
        film=Part(end,membrane,mat);
        Blown=Overblown=0;stableHold=readyAir=LastRadius=0;ResetDome();
        previousTip=end.position;tipVelocity=Vector3.zero;BuildSparkles();
        film.gameObject.SetActive(false);
    }
    void ResetDome(){
        dome=neck=stopped=jetTime=overfill=releasePower=swingTime=0;
        jet=false;flutter=releaseCarry=Vector3.zero;
    }
    // A spherical cap pinned to the aperture. As pressure rises the
    // contact circle draws into a thin neck, leaving a round distal lobe.
    void SkinFilm(){
        float h=Mathf.Max(.00006f,dome);
        float radius=(Rim*Rim+h*h)/(2*h);
        float theta=2*Mathf.Atan(h/Rim);
        float pinch=Mathf.SmoothStep(0,1,neck);
        for(int j=0;j<=Hoops;j++){
            float t=j/(float)Hoops;
            float angle=theta*(1-t);
            float rr=radius*Mathf.Sin(angle),z=h-radius*(1-Mathf.Cos(angle));
            if(j==0){rr=Rim;z=0;}
            if(t<.15f){
                float u=t/.15f;
                rr=Mathf.Lerp(rr,Mathf.Lerp(Rim,.00038f,Mathf.Sin(u*Mathf.PI*.5f)),pinch);
                z=Mathf.Lerp(z,u*(1-2*NeckFraction)*h,pinch);
            }else{
                float u=Mathf.PI*(t-.15f)/.85f;
                rr=Mathf.Lerp(rr,NeckFraction*h*Mathf.Sin(u),pinch);
                z=Mathf.Lerp(z,h*(1-NeckFraction-NeckFraction*Mathf.Cos(u)),pinch);
            }
            for(int i=0;i<SectorsFilm;i++){
                float wobble=1+.022f*Mathf.Sin(2*i*2*Mathf.PI/SectorsFilm+elapsed*7)*t;
                filmPoints[j*SectorsFilm+i]=spokes[i]*(rr*wobble)+Vector3.up*z+flutter*(z/h);
            }
        }
        membrane.vertices=filmPoints;membrane.RecalculateNormals();membrane.RecalculateBounds();
    }
    Vector3 LobeCentre()=>wandTip.TransformPoint((Vector3.up*dome+flutter)*(1-NeckFraction));
    void ShedBubble(){
        Particle slot=null;
        foreach(var a in floating)if(a.bubble&&a.life<=0){slot=a;break;}
        if(slot==null)return;
        float radius=dome*NeckFraction;
        slot.radius=LastRadius=radius;slot.age=0;
        slot.phase=Blown*2.4f;slot.life=6+Mathf.Sin(slot.phase);
        slot.tr.position=LobeCentre();
        // A large bubble drifts off slowly. A hard exhale fans the smaller
        // bubbles out along the jet. Retain momentum from the unclipped flick.
        float spread=jet?.255f:.028f;
        var drift=new Vector3(spread*Mathf.Sin(slot.phase+.39f),
            (jet?.085f:.022f)+(jet?.14f:.012f)*Mathf.Sin(slot.phase*1.56f),.041f);
        var axis=wandTip.up;
        axis.y=Mathf.Max(axis.y,-.08f);
        float push=jet?.44f+.075f*Mathf.Cos(slot.phase*1.36f):.14f;
        slot.velocity=axis*(.071f+releasePower*push)+drift+releaseCarry*.47f;
        slot.tr.localScale=Vector3.one*(radius*2);
        slot.tr.gameObject.SetActive(true);Blown++;
        wet-=jet?.105f:Mathf.Lerp(.75f,3.7f,Mathf.InverseLerp(.025f,.15f,radius));
    }
    void StartNeck(float power,bool shake=false){
        releasePower=power;
        releaseCarry=Vector3.ClampMagnitude(tipVelocity,shake?.61f:.16f);
        neck=.001f;
    }
    void PopFilm(){
        Overblown++;
        Burst(LobeCentre(),dome*.49f);
        wet=0;ResetDome();film.gameObject.SetActive(false);
    }
    void GrowFilm(float pressure,float dt){
        stopped=0;
        // Hysteresis prevents a consonant or a fluctuation in a gentle
        // breath from ejecting the large film between two microphone blocks.
        if(pressure>.62f)jetTime+=dt;
        else if(pressure<.50f)jetTime=0;
        if(!jet&&dome>=BigFilm&&jetTime>=.049f){
            if(dome>.183f&&pressure>.87f)PopFilm();
            else StartNeck(pressure);
            return;
        }
        if(dome<BigFilm&&jetTime>=.038f)jet=true;
        if(jet){
            // A strong breath repeatedly distends the renewed sheet. The
            // cap volume is proportional to h*(h*h+3*r*r).
            float strength=Mathf.InverseLerp(.56f,1,pressure);
            float flux=Mathf.Lerp(.00128f,.00285f,strength)*dt;
            float volume=dome*(dome*dome+3*Rim*Rim)+flux;
            float q=Mathf.Max(.014f,dome);
            for(int i=0;i<4;i++)q-=(q*(q*q+3*Rim*Rim)-volume)/(3*(q*q+Rim*Rim));
            dome=q;
            float limit=.0305f+.009f*Mathf.Sin(Blown*2.4f)+.005f*(1-strength);
            if(dome>=limit)StartNeck(pressure);
            return;
        }
        // Intentionally amplify a gentle breath so the player can grow one
        // spectacular film over several breaths, without a fixed shed timer.
        float growthRate=(.047f+.092f*pressure)*(1+.39f*Mathf.Exp(-dome*35));
        dome=Mathf.Min(MaxDome,dome+dt*growthRate);
        if(dome>=MaxDome){
            overfill+=dt;
            if(overfill>.54f)PopFilm();
        }
    }
    void SoapStep(float dt){
        AdvanceSparkles(dt);
        Vector3 tip=wandTip.position;
        if(dt>0){
            Vector3 v=Vector3.ClampMagnitude((tip-previousTip)/dt,1.3f);
            tipVelocity=Vector3.Lerp(tipVelocity,v,1-Mathf.Exp(-dt*32));
        }
        previousTip=tip;
        if(wet<=0||wand.Owner==null){
            ResetDome();stableHold=readyAir=0;
            if(film.gameObject.activeSelf!=(wet>0))film.gameObject.SetActive(wet>0);
            if(wet>0)SkinFilm();
            return;
        }
        if(!film.gameObject.activeSelf)film.gameObject.SetActive(true);
        bool held=wand.Owner.Present;
        stableHold=held?stableHold+dt:0;
        readyAir=WandReady&&held?readyAir+dt:0;
        float pressure=readyAir>.08f?airflow.pressure:0;
        // Advance film formation and neck closure at a finer cadence than
        // rendering. Keep the unused fraction of each camera frame for the
        // next lobe. Skin and upload the membrane only once per frame.
        int steps=(jet||jetTime>=.038f||pressure>.56f)?Mathf.Max(1,Mathf.CeilToInt(240*dt)):1;
        for(int i=0;i<steps&&wet>0;i++)AdvanceFilm(pressure,tip,dt/steps);
        if(wet<=0)return;
        var breeze=wandTip.InverseTransformDirection(Vector3.up*.013f-
            Vector3.ClampMagnitude(tipVelocity,.66f)*.096f);
        breeze.y=0;
        flutter=Vector3.Lerp(flutter,breeze*Mathf.Clamp01(dome/.10f),1-Mathf.Exp(-17*dt));
        float lift=root.position.y+dome*NeckFraction+.008f-LobeCentre().y;
        if(Attached&&lift>0)flutter+=wandTip.InverseTransformDirection(Vector3.up)*(lift/(1-NeckFraction));
        SkinFilm();
    }
    void AdvanceFilm(float pressure,Vector3 tip,float dt){
        // A release on the last substep can leave a fresh, empty jet.
        // Silence must disarm it before the next gentle breath.
        if(dome==0&&jet&&pressure<=.07f)ResetDome();
        if(neck>0){
            neck+=dt*(jet?Mathf.Lerp(37,53,Mathf.InverseLerp(.56f,1,releasePower)):11.5f);
            if(neck>=1){
                bool continuing=jet&&pressure>.28f;
                ShedBubble();ResetDome();
                // Confirm the jet only once per breath. The next lobe can
                // immediately start forming behind the one just released.
                if(continuing){jetTime=.038f;jet=true;}
            }
        }else{
            // A flick can separate an inflated bubble, never make one.
            // Use sustained displacement, not the instantaneous rigidbody
            // speed of a single camera update or a tracking reacquisition.
            if(stableHold>.095f&&Attached&&tipVelocity.sqrMagnitude>.32f*.32f)swingTime+=dt;
            else swingTime=0;
            if(swingTime>=.027f)StartNeck(.05f,true);
            else if(pressure>.07f)GrowFilm(pressure,dt);
            else if(dome>0){
                stopped+=dt;
                if(stopped>.05f)jetTime=0;
                if(jet&&stopped>.06f&&dome>=.024f)StartNeck(.42f);
                else if(!Attached&&stopped>.16f){
                    dome=Mathf.MoveTowards(dome,0,dt*.091f);
                    if(dome==0)ResetDome();
                }else if(Attached&&stopped>3){
                    dome=Mathf.MoveTowards(dome,0,dt*.009f);
                }
                if(stopped>.3f&&tip.y-root.position.y<.047f)ResetDome();
            }
        }
    }
    void DriftBubble(Particle a,float dt){
        a.age+=dt;
        var p=a.tr.position;
        float w=a.phase+a.age*2.3f;
        Vector3 airspeed=new Vector3(.041f*Mathf.Sin(w)+.006f,Mathf.Lerp(.020f,.010f,Mathf.Clamp01(a.radius*7))+.016f*Mathf.Cos(w*.74f),.026f);
        a.velocity=Vector3.Lerp(a.velocity,airspeed,1-Mathf.Exp(-dt*2.05f));
        // Each pair contributes equal and opposite separation once.
        for(int i=a.index+1;i<BubbleSlots;i++){
            var other=floating[i];if(other.life<=0)continue;
            var d=p-other.tr.position;
            float gap=a.radius+other.radius;
            if(d.sqrMagnitude>=gap*gap)continue;
            float distance=Mathf.Max(.00001f,d.magnitude);
            var push=d*((gap-distance)*dt*74/distance);
            a.velocity+=push;other.velocity-=push;
        }
        a.tr.position+=a.velocity*dt;
        float x=Mathf.Lerp(.066f,.031f,Mathf.InverseLerp(.02f,.13f,a.radius))*Mathf.Exp(-3.3f*a.age)*Mathf.Sin(26*a.age)+.012f*Mathf.Sin(3*w);
        a.tr.localScale=new Vector3(1+x,1-x*1.5f,1+x*.5f)*(2*a.radius);
        a.tr.rotation=Quaternion.Euler(12*Mathf.Sin(w),22*Mathf.Cos(w),8*Mathf.Sin(w*.7f));
        bool burst=p.z-root.position.z>.323f-a.radius||p.y-root.position.y<a.radius;
        foreach(var h in Hands)if(h.Present&&(a.age>.13f||h!=wand.Owner)){
            for(int i=0;i<5;i++){
                if(Vector3.Distance(h.Pad(i),p)<a.radius+.007f){burst=true;break;}
            }
        }
        if(burst){a.life=0;Burst(p,a.radius);}
    }
}
}
