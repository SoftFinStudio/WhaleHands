// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using static ArPet.DeskArt;

namespace ArPet {
    // Use the actual Summer Room builders, moving pivots and continuous helix.
    // The diorama has different units and input, so only its controllers change.
    internal sealed partial class Journey {
        internal void BeginStudyKit(Transform parent){
            root=Node(parent,"Toy chest");
            root.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
            BuildToys();AddStudyLinks();
            // The new controllers use room-space contacts. Do not leave copies of
            // the full-size desk colliders competing with fingers in the room.
            foreach(var t in items){
                t.Body.interpolation=RigidbodyInterpolation.None;
                t.Body.collisionDetectionMode=CollisionDetectionMode.Discrete;
                t.Body.isKinematic=true;t.Body.detectCollisions=false;
            }
            foreach(var c in root.GetComponentsInChildren<Collider>())c.enabled=false;
            var shader=Resources.Load<Shader>("WhaleStudy/StudyToy");
            foreach(var o in owned)if(o is Material m){
                var color=m.GetColor("_BaseColor");
                var kind=m.GetFloat("_Kind");
                m.shader=shader;m.SetColor("_BaseColor",color);m.SetFloat("_Kind",kind);
            }
        }
        internal void EndStudyKit(){
            foreach(var t in items)if(t&&t.Cols[0])UnityEngine.Object.Destroy(t.Cols[0].sharedMaterial);
            foreach(var o in owned)if(o)UnityEngine.Object.Destroy(o);
            if(root)foreach(var f in root.GetComponentsInChildren<MeshFilter>(true))
                if(f.sharedMesh&&f.sharedMesh.name!="Drop")UnityEngine.Object.Destroy(f.sharedMesh);
        }
        internal Transform StudyRoot=>root;
        internal void StudyCoil(Vector3 a,Vector3 b,Vector3 bend,bool reset){
            endA.transform.position=a;endB.transform.position=b;
            sag=root.InverseTransformVector(bend);
            if(reset){
                drawAxis=direction=(b-a).normalized;
                cross=Vector3.up;
            }
            SpringMesh();
        }
        // Twice as many scissor pairs retain the original solid link lengths
        // when reaching across the floor, even at miniature scale.
        const int StudyLinks=ArmLinks*2;
        readonly Transform[,] studyArms=new Transform[StudyLinks,2];
        readonly Transform[] studyPins=new Transform[StudyLinks];
        void AddStudyLinks(){
            for(int i=0;i<StudyLinks;i++){
                studyPins[i]=i<ArmLinks?hubs[i]:UnityEngine.Object.Instantiate(hubs[i-ArmLinks],mitten.parent,false);
                studyPins[i].localScale=new Vector3(.72f,1,.72f);
                for(int j=0;j<2;j++){
                    var bar=studyArms[i,j]=i<ArmLinks?scissors[i,j]:UnityEngine.Object.Instantiate(scissors[i-ArmLinks,j],mitten.parent,false);
                    bar.localScale=new Vector3(1,1,.8f);
                }
            }
        }
        internal static float StudyReach(float amount)=>Reach(0)+525*amount;
        internal void StudyArm(float amount){
            float segment=(StudyReach(amount)-46.5f)/StudyLinks;
            float alpha=Mathf.Acos(segment/33f)*Mathf.Rad2Deg;
            for(int i=0;i<StudyLinks;i++){
                float mid=-27-segment*(i+.5f);
                studyPins[i].localPosition=V(mid,4,0);
                for(int j=0;j<2;j++){
                    var bar=studyArms[i,j];bar.localPosition=V(mid,j==0?-1.65f:1.65f,0);
                    bar.localRotation=Quaternion.Euler(0,j==0?alpha:-alpha,0);
                }
            }
            mitten.localPosition=V(-StudyReach(amount),0,0);
            button.localPosition=V(4,15-3*amount,6);
        }
    }
}

namespace ArPet.Whale {
    public sealed class StudyToys:MonoBehaviour {
        const float Ground=.00162f,Scale=.61f,Radius=.031f*Scale,Rest=.081f*Scale;
        static readonly Vector3 StartGun=V(177,Ground*1000+11,-202);
        static readonly Quaternion StartFacing=Quaternion.Euler(0,-8,0);
        static readonly Vector3 Socket=MittenGrip.Socket;
        WhaleStudy room;
        Journey kit;
        Transform gun;
        StudyPaw holder;
        Vector3 gunSpeed,prevTip;
        readonly float[] closing=new float[2];
        float cycle,reach,limit,cooldown,loose,lowest,highest,gripTime;
        bool ready,prevTrigger;
        public Vector3 Grip=>gun.TransformPoint(Socket);
        public int Shots {get;private set;}
        public int Hits {get;private set;}
        public Vector3 EndA=>end[0];
        public Vector3 EndB=>end[1];

        public void Init(WhaleStudy study){
            room=study;
            kit=new Journey(null,room.Testing);
            kit.BeginStudyKit(transform);
            kit.StudyRoot.position=Vector3.up*Ground;
            kit.StudyRoot.localScale=Vector3.one*Scale;
            gun=kit.armToy.transform;
            ResetToys();
        }

        internal static void Shade(int slot,Vector3 point,float size){
            Shader.SetGlobalVector(slot==0?"_StudyToy0":slot==1?"_StudyToy1":"_StudyToy2",
                new Vector4(point.x,point.y,point.z,size));
        }
        internal static void ClearShade(){
            for(int i=0;i<3;i++)Shade(i,Vector3.zero,0);
        }
        void OnDisable(){if(kit!=null)ResetToys();ClearShade();}
        void OnDestroy()=>kit?.EndStudyKit();
        void ResetToys(){
            if(holder!=null&&holder.held=="gun")holder.held=null;
            holder=null;gunSpeed=Vector3.zero;cycle=reach=cooldown=0;Shots=Hits=0;
            gun.SetPositionAndRotation(StartGun,StartFacing);
            kit.StudyArm(0);
            for(int i=0;i<2;i++){
                if(owner[i]!=null&&owner[i].held=="spring")owner[i].held=null;
                owner[i]=null;
                end[i]=V(237+(i==0?3:-3),1000*(Ground+Radius),-220+(i==0?-24.5f:24.5f));
                speed[i]=Vector3.zero;
            }
            bend=bendSpeed=Vector3.zero;
            axis=(EndB-EndA).normalized;kit.StudyCoil(EndA,EndB,bend,true);
            against=pulled=false;ringDelay=recoilDelay=0;
        }

        public void Tick(float dt){
            if(room.ResetItems){ResetToys();return;}
            dt=Mathf.Clamp(dt,.0001f,.05f);
            foreach(var p in room.paws){
                if(!p.tracked||!p.closed){closing[p.side]=1;continue;}
                closing[p.side]=p.pressed?0:closing[p.side]+dt;
                if(p.held!=null||!p.Picking||closing[p.side]>.14f)continue;
                // Tighten around an object even if the grip began just above it.
                if(!p.pressed&&p.mouse)continue;
                int which=NearestEnd(p,out float gap);
                float gripGap=Vector3.Distance(Grip,p.pinch);
                bool gunClose=p.mouse?room.MouseNear(Grip,.024f)||room.MouseNear(gun.position,.021f):
                    gripGap<.031f||Vector3.Distance(p.palm,Grip)<.024f||Vector3.Distance(p.pinch,gun.position)<.024f;
                if(holder==null&&gunClose&&(which<0||gripGap<gap)){
                    holder=p;p.held="gun";gunSpeed=Vector3.zero;
                    lowest=highest=p.curl;ready=p.curl<.5f;
                    prevTrigger=p.trigger;gripTime=loose=0;
                }else if(which>=0){
                    owner[which]=p;p.held="spring";
                    missing[which]=0;
                    offset[which]=Vector3.ClampMagnitude(end[which]-p.pinch,Radius);
                }
            }
            StepGun(dt);
            StepCoil(dt);
            Shade(0,gun.TransformPoint(V(-29,0,0)),.034f);
            Shade(1,EndA,Radius);Shade(2,EndB,Radius);
        }

        static bool LetGo(StudyPaw p,ref float missing,float dt){
            if(p.tracked){missing=0;return !p.closed||p.released;}
            missing+=dt;return missing>.16f;
        }
        void StepGun(float dt){
            cooldown-=dt;
            if(holder!=null&&LetGo(holder,ref loose,dt)){
                gunSpeed=Vector3.ClampMagnitude(holder.velocity*.38f,.37f);
                holder.held=null;holder=null;
                if(cycle>.29f){limit=reach;cycle=.29f;}
            }
            if(holder==null){
                if(gun.position.y>StartGun.y||gunSpeed.sqrMagnitude>.000001f||
                   Quaternion.Angle(gun.rotation,StartFacing)>.01f){
                    gunSpeed.y-=4.7f*dt;
                    Vector3 pt=gun.position+gunSpeed*dt;
                    if(pt.y<=StartGun.y){pt.y=StartGun.y;gunSpeed=Vector3.zero;}
                    pt.x=Mathf.Clamp(pt.x,-.203f,.298f);pt.z=Mathf.Clamp(pt.z,-.246f,.105f);
                    gun.SetPositionAndRotation(pt,Quaternion.RotateTowards(gun.rotation,StartFacing,dt*740));
                }
            }else if(holder.tracked){
                gripTime+=dt;
                Vector3 grip=holder.pinch;
                // Keep the grip inside the hand. The measured knuckles, not
                // the curling trigger fingertip, define the barrel direction.
                if(!holder.mouse){
                    var knuckle=holder.joints[9];
                    grip=Vector3.Lerp(grip,knuckle+Vector3.ClampMagnitude(grip-knuckle,.021f),.77f);
                }
                grip.y=Mathf.Max(grip.y,Ground+.026f);
                var dir=holder.mouse?room.PetHead-(grip+Vector3.up*.023f):holder.forward;
                if(dir.sqrMagnitude<.0001f)dir=Vector3.forward;
                dir.Normalize();
                Vector3 top=Vector3.ProjectOnPlane(Vector3.up,dir);
                if(top.sqrMagnitude<.002f)top=Vector3.ProjectOnPlane(gun.forward,dir);
                if(top.sqrMagnitude<.002f)top=Vector3.ProjectOnPlane(Vector3.right,dir);
                if(!holder.mouse){
                    var fingerSide=Vector3.ProjectOnPlane(holder.joints[5]-holder.joints[17],dir);
                    if(fingerSide.sqrMagnitude>.000025f)
                        top=Vector3.RotateTowards(top.normalized,fingerSide.normalized,.84f,0);
                }
                var r=Quaternion.LookRotation(top,Vector3.Cross(dir,top));
                r=Quaternion.Slerp(gun.rotation,r,gripTime<.08f?.61f:1-Mathf.Exp(-55*dt));
                Vector3 origin=grip-r*(Socket*Scale);
                origin.y=Mathf.Max(origin.y,Ground+.011f-Mathf.Min(0,(r*V(-110,0,6)).y*Scale));
                gun.SetPositionAndRotation(origin,r);
                highest=Mathf.Max(highest,holder.curl);
                if(!ready&&highest-holder.curl>.15f){lowest=holder.curl;ready=true;}
                lowest=Mathf.Min(lowest,holder.curl);
                bool bent=holder.curl-lowest>.21f&&holder.curl>.29f;
                bool squeeze=holder.trigger&&!prevTrigger;
                if(cooldown<=0&&(squeeze||(!holder.mouse&&ready&&gripTime>.065f&&bent))){
                    ready=false;highest=lowest=holder.curl;
                    Shots++;cycle=.47f;limit=1;cooldown=.39f;
                    prevTip=Tip(reach);
                    room.ToySound(StudyFoley.LatchOn,gun.position,.195f,1.18f);
                }
                prevTrigger=holder.trigger;
            }
            if(cycle<=0)return;
            cycle=Mathf.Max(0,cycle-dt);
            float old=reach,elapsed=.47f-cycle;
            reach=limit*(elapsed<.15f?Mathf.SmoothStep(0,1,elapsed/.15f):1-Mathf.SmoothStep(0,1,(elapsed-.18f)/.29f));
            var tip=Tip(reach);
            if(reach>old){
                float hit=2;Vector3 spot=Vector3.zero;
                void Check(Vector3 c,float r){
                    var axis=tip-prevTip;
                    float ray=axis.magnitude;
                    if(ray<.000001f)return;
                    axis/=ray;
                    var d=c-prevTip;
                    float along=Vector3.Dot(d,axis);
                    float w=(r+.013f)*(r+.013f)-d.sqrMagnitude+along*along;
                    if(w<0||along<-r)return;
                    float fraction=Mathf.Max(0,along-Mathf.Sqrt(w))/ray;
                    if(fraction>=hit)return;
                    hit=fraction;spot=c+(prevTip+axis*(ray*hit)-c).normalized*r;
                }
                Check(room.PetHead,.044f);Check(room.PetChest,.030f);
                float floor=tip.y<Ground+.011f?Mathf.InverseLerp(prevTip.y,tip.y,Ground+.011f):2;
                if(hit<=1||floor<=1){
                    reach=limit=Mathf.Lerp(old,reach,Mathf.Min(hit,floor));cycle=.29f;
                    if(hit<=floor){
                        Hits++;
                        room.Feedback("punch",spot,gun.rotation*Vector3.left*1.2f,.8f);
                    }
                    room.ToySound(StudyFoley.Felt,tip,.217f);
                }
            }
            prevTip=tip;kit.StudyArm(reach);
        }
        Vector3 Tip(float fraction)=>gun.TransformPoint(V(-Journey.StudyReach(fraction)-5,0,6));

        readonly Vector3[] end=new Vector3[2],speed=new Vector3[2],offset=new Vector3[2],goal=new Vector3[2];
        readonly StudyPaw[] owner=new StudyPaw[2];
        readonly float[] missing=new float[2];
        Vector3 bend,bendSpeed,axis;
        bool against,pulled;
        float ringDelay,recoilDelay;
        int NearestEnd(StudyPaw p,out float gap){
            int best=-1;gap=float.PositiveInfinity;
            for(int i=0;i<2;i++){
                if(owner[i]!=null)continue;
                bool other=owner[1-i]!=null;
                Vector3 chord=end[1-i]-end[i];
                float portion=other?.28f:.5f;
                float u=Mathf.Clamp(Vector3.Dot(p.pinch-end[i],chord)/Mathf.Max(.0001f,chord.sqrMagnitude),0,portion);
                Vector3 near=end[i]+chord*u+4*u*(1-u)*bend;
                float dist=Vector3.Distance(p.pinch,near);
                if(p.mouse){
                    if(!room.MouseNear(end[i],Radius+.006f)&&!room.MouseNear(near,Radius+.003f))continue;
                }else{
                    if(other&&Vector3.Dot(p.pinch-end[i],chord)>.38f*chord.sqrMagnitude)continue;
                    if(dist>Radius+(other?.009f:.013f))continue;
                }
                float score=dist+.12f*Vector3.Distance(end[i],p.pinch);
                if(score<gap){best=i;gap=score;}
            }
            return best;
        }
        static Vector3 Bounds(Vector3 p){
            p.x=Mathf.Clamp(p.x,-.262f,.30f);p.z=Mathf.Clamp(p.z,-.272f,.126f);
            p.y=Mathf.Max(Ground+Radius,p.y);return p;
        }
        void StepCoil(float dt){
            ringDelay-=dt;recoilDelay-=dt;
            bool wasBoth=owner[0]!=null&&owner[1]!=null;
            for(int i=0;i<2;i++){
                var p=owner[i];
                if(p!=null&&LetGo(p,ref missing[i],dt)){
                    p.held=null;owner[i]=null;speed[i]=Vector3.ClampMagnitude(p.velocity,.58f);
                }
                goal[i]=owner[i]!=null&&p.tracked?Bounds(p.pinch+offset[i]):end[i];
            }
            bool both=owner[0]!=null&&owner[1]!=null;
            if(both){
                // Collapse to the packed length as the hands come together;
                // do not let a zero tangent invert the end planes.
                Vector3 d=goal[1]-goal[0];
                if(d.magnitude<Rest*.84f){
                    Vector3 mid=(goal[0]+goal[1])*.5f;
                    var along=d.magnitude<.01f?axis:d.normalized;
                    goal[0]=Bounds(mid-along*(.42f*Rest));goal[1]=Bounds(mid+along*(.42f*Rest));
                }
            }
            int steps=Mathf.CeilToInt(180*dt);
            float sub=dt/steps;
            Vector3 wasA=EndA,wasB=EndB;
            for(int k=0;k<steps;k++){
                for(int i=0;i<2;i++)if(owner[i]!=null){
                    speed[i]=Vector3.ClampMagnitude((goal[i]-end[i])/((steps-k)*sub),2.4f);
                    end[i]+=speed[i]*sub;
                }
                Vector3 chord=EndB-EndA;
                float len=chord.magnitude;
                if(len>.003f)axis=chord/len;
                float axial=Vector3.Dot(speed[1]-speed[0],axis);
                float pull=Mathf.Clamp(162*(len-Rest)+axial*9.4f,-27,34);
                for(int i=0;i<2;i++)if(owner[i]==null){
                    Vector3 a=(i==0?pull:-pull)*axis-Vector3.up*4.35f;
                    a-=Vector3.ProjectOnPlane(speed[i],axis)*3.25f;
                    var v=Vector3.ClampMagnitude(speed[i]+a*sub,1.37f);
                    var at=end[i]+sub*v;
                    if(at.y<=Ground+Radius){
                        v.y=v.y<-.29f?-v.y*.12f:0;
                        v=Vector3.MoveTowards(v,Vector3.up*v.y,1.76f*sub);
                    }
                    end[i]=Bounds(at);speed[i]=v;
                }
                chord=EndB-EndA;len=chord.magnitude;
                if(!both&&len<Rest*.80f){
                    Vector3 expand=axis*(Rest*.80f-len);
                    if(owner[0]==null)end[0]=Bounds(EndA-expand*(owner[1]==null?.5f:1));
                    if(owner[1]==null)end[1]=Bounds(EndB+expand*(owner[0]==null?.5f:1));
                }
                float weight=Mathf.Lerp(.005f,.056f,Mathf.InverseLerp(Rest,.20f,len));
                var sag=Vector3.ProjectOnPlane(Vector3.down*weight-.014f*(speed[0]+speed[1]),axis);
                bendSpeed+=((sag-bend)*148-11.7f*bendSpeed)*sub;
                bendSpeed=Vector3.ProjectOnPlane(bendSpeed,axis);
                bend=Vector3.ClampMagnitude(Vector3.ProjectOnPlane(bend+sub*bendSpeed,axis),Mathf.Min(.062f,len*len/(10*Radius)));
                if(bend.y<0)bend*=Mathf.Clamp01(((EndA.y+EndB.y)*.5f-Ground-Radius)/-bend.y);
            }
            if((wasA-EndA).sqrMagnitude+(wasB-EndB).sqrMagnitude>1e-12f||bendSpeed.sqrMagnitude>1e-7f)
                kit.StudyCoil(EndA,EndB,bend,false);
            bool held=owner[0]?.tracked==true||owner[1]?.tracked==true;
            float tension=Mathf.InverseLerp(Rest*1.1f,.18f,Vector3.Distance(EndA,EndB));
            Vector3 middle=(EndA+EndB)*.5f+bend;
            Vector3 fast=speed[0].sqrMagnitude>speed[1].sqrMagnitude?speed[0]:speed[1];
            // Hysteresis prevents one oscillating loose end from triggering
            // several startles. A stationary, unheld spring gives no signal.
            if(held&&tension>.4f&&recoilDelay<=0)pulled=true;
            if(pulled&&((wasBoth&&!both)||(held&&tension<.12f)||(owner[0]==null&&owner[1]==null))){
                room.ToySound(StudyFoley.Spring,middle,.162f);
                room.NoticeToy(ToyMoment.Recoil,middle,1,7);
                recoilDelay=.6f;pulled=false;
            }
            if(held&&(Mathf.Max(EndA.y,EndB.y)>Ground+Radius+.009f||tension>.08f||fast.magnitude>.075f))
                room.NoticeToy(ToyMoment.Stretch,middle,tension,2,2.4f*fast.x+1.2f*fast.y);
            bool near=false;
            for(int i=0;i<=10;i++){
                float f=i*.1f;
                var p=Vector3.Lerp(EndA,EndB,f)+4*f*(1-f)*bend;
                if(Vector3.Distance(p,room.PetHead)>.044f+Radius&&Vector3.Distance(p,room.PetChest)>.031f+Radius)continue;
                near=true;
                var v=Vector3.Lerp(speed[0],speed[1],f);
                if(!against&&ringDelay<=0&&(held||v.magnitude>.032f)){
                    ringDelay=1.1f;
                    room.NoticeToy(ToyMoment.Bump,p,Mathf.Clamp(v.magnitude*1.6f,.24f,1),8);
                }
            }
            against=near;
        }
    }
}
