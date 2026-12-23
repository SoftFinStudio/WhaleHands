// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System.Collections.Generic;
using UnityEngine;
using static ArPet.DeskArt;

namespace ArPet {
    public sealed partial class StarDesk {
        // Reuse just the bear pencil, leaving the desk camera and players alone.
        internal Transform StudyPencil(Vector3 at){
            enabled=false;pegs[2]=at;Pencil(2);
            return caps[2];
        }
    }
}
namespace ArPet.Whale {
    public sealed class StudyStars:MonoBehaviour {
        const float Floor=.00162f,Tube=.00576f,Spacing=.0116f,Hoop=.0288f;
        const float Top=Floor+.058f;
        enum Mode {Rest,Hand,Air,Visit,Back}
        sealed class Piece {
            public string key;
            public Transform tr;
            public Vector3 home,offset,v,begin;
            public Quaternion beginPose;
            public float lost,t,soak;
            public Mode mode;
            public StudyPaw owner;
            public bool around,drank;
            public bool IsRing=>key=="ring";
            public float Height=>IsRing?Tube:key=="block"?.014f:.0205f;
        }
        readonly Piece[] toys=new Piece[5];
        readonly Dictionary<Material,Material> finishes=new Dictionary<Material,Material>();
        WhaleStudy room;
        Transform desk,bear,drink;
        Toy mug;
        float bounce,water;
        Vector3 freeGrip;
        float sipBlend,cupTurn,cupLean;
        Piece cup=>toys[3];
        Piece block=>toys[4];
        public Vector3 Peg=>V(121,1.62f,-121);
        public Vector3 Cup=>cup.tr.position;
        internal bool AtLips=>cup.mode==Mode.Hand&&cup.soak>0;
        public Vector3 Block=>block.tr.position;
        internal bool Embracing=>block.mode==Mode.Visit;
        internal Vector3 BlockGrip(int side){
            // A 36 mm block, scaled to fit her sleeves, meets the padding
            // just in front of each wrist. Hold it a little below centre.
            float halfWidth=block.tr.localScale.x*.018f;
            return Block+block.tr.rotation*new Vector3((side==0?1:-1)*(halfWidth+.0036f),-.0016f,.0067f);
        }
        // The bead in StarDesk.AddMug is a torus, r=31 mm with a 2.5 mm
        // round section. The grip transform begins 31 mm above the foot.
        internal float CupContact=>DistanceToRim(room.LipSurface);
        internal float DistanceToRim(Vector3 p){
            var v=cup.tr.InverseTransformPoint(p);
            float d=new Vector2(new Vector2(v.x,v.z).magnitude-.031f,v.y-.032f).magnitude;
            return cup.tr.localScale.x*Mathf.Abs(d-.0025f);
        }
        public Vector3 Ring=>toys[0].tr.position;
        public int Rings {get;private set;}
        public int Sips {get;private set;}
        public int Gifts {get;private set;}

        public void Init(WhaleStudy study){
            room=study;
            desk=Node(transform,"Star Desk • keepsakes");
            desk.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
            var mount=Node(desk,"Mint post");
            bear=mount.gameObject.AddComponent<StarDesk>().StudyPencil(Peg);
            bear.parent.localScale=Vector3.one*.61f;
            bear.parent.rotation=Quaternion.Euler(0,-30,0);
            for(int i=0;i<3;i++){
                var tr=Node(desk,"Sprinkle ring "+i);
                toys[i]=new Piece{key="ring",tr=tr,home=V(150,0,-223)+Vector3.up*(Floor+Tube+Spacing*(2-i))};
                Loop(tr,0,0,0,45,9,Paint(i==0?Pink:i==1?Amber:Mint));
                for(int j=0;j<16;j++){
                    var patch=Node(tr,"Confetti").Tilt(0,j*22.5f);
                    if(j%8==0){
                        Disc(patch,45,0,0,9.18f,10,Paint(Cream)).Tilt(90);
                        for(int s=-1;s<=1;s+=2)Loop(patch,45,0,s*6.4f,9,.45f,Paint("FFE699")).Tilt(90);
                    }else Ell(patch,45,8.8f,0,2.9f,.87f,2.9f,Paint(Paper));
                }
            }
            var grip=Node(desk,"Cream porcelain");
            mug=StarDesk.AddMug(grip);
            mug.Body.interpolation=RigidbodyInterpolation.None;
            mug.Body.collisionDetectionMode=CollisionDetectionMode.Discrete;
            mug.Body.isKinematic=true;mug.Body.detectCollisions=false;
            mug.transform.localPosition=V(0,-31,0);
            mug.transform.localRotation=Quaternion.identity;
            grip.localScale=Vector3.one*.66f;
            drink=Disc(grip,0,19,0,27.6f,2,Paint("83D4F0"));
            Loop(drink,0,1,0,26.6f,.67f,Paint("E0FAFF"));
            Ell(drink,-11,1,-10,10,.53f,4,Paint(Paper));
            toys[3]=new Piece{key="cup",tr=grip,home=V(-214,22.1f,-205)};
            var cube=Node(desk,"Letter block");
            Slab(cube,0,0,0,36,35,36,5,Paint("F5AB5B"),4);
            Panel(cube,0,0,-17,29,28,2.2f,4,Paint(Cream));
            Star(cube,0,0,-18,11,Paint(Pink)).Tilt(0,0,10);
            Disc(cube,0,17.7f,0,10,1,Paint(Cream));Disc(cube,0,18.4f,0,6,1,Paint(Mint));
            Panel(cube,17,0,0,29,28,2.2f,4,Paint(Cream)).Tilt(-90,-90);
            Loop(cube,18.5f,0,0,7.5f,1.7f,Paint(Blue)).Tilt(0,0,-90);
            cube.localScale=Vector3.one*.8f;
            toys[4]=new Piece{key="block",tr=cube,home=V(238,15.62f,-222)};
            foreach(var c in desk.GetComponentsInChildren<Collider>())c.enabled=false;
            var shader=Resources.Load<Shader>("WhaleStudy/StudyToy");
            foreach(var r in desk.GetComponentsInChildren<MeshRenderer>()){
                Material m=r.sharedMaterial;
                if(!finishes.TryGetValue(m,out var replacement)){
                    replacement=new Material(shader);replacement.SetColor("_BaseColor",m.GetColor("_BaseColor"));
                    finishes[m]=replacement;
                }
                r.sharedMaterial=replacement;
            }
            ResetStars();
        }
        static Quaternion Pose(Piece item)=>item.IsRing?Quaternion.identity:Quaternion.Euler(0,-22,0);
        void ResetStars(){
            Rings=Sips=Gifts=0;bounce=0;water=.019f;
            foreach(var item in toys){
                if(item.owner?.held==item.key)item.owner.held=null;
                item.owner=null;item.mode=Mode.Rest;
                item.tr.SetPositionAndRotation(item.home,Pose(item));
                if(item.IsRing)item.tr.localScale=Vector3.one*.64f;
                else item.tr.localScale=Vector3.one*(item==cup?.66f:.8f);
                item.lost=item.t=item.soak=0;item.around=item.drank=false;
            }
            drink.localPosition=Vector3.up*water;
            bear.localRotation=Quaternion.Euler(19,10,0);
        }
        void OnDisable(){
            if(toys[4]!=null)ResetStars();
            StudyToys.ClearShade();Shader.SetGlobalVector("_StudyToy3",Vector4.zero);
        }
        void OnDestroy(){
            foreach(var m in finishes.Values)Destroy(m);
            if(mug&&mug.Cols[0])Destroy(mug.Cols[0].sharedMaterial);
            if(desk)foreach(var f in desk.GetComponentsInChildren<MeshFilter>(true))
                if(f.sharedMesh&&f.sharedMesh.name!="Drop")Destroy(f.sharedMesh);
        }
        static Vector3 Flat(Vector3 v){v.y=0;return v;}
        static float Gap(Vector3 a,Vector3 b)=>Flat(a-b).magnitude;
        float StackAt(Piece item,Vector3 p){
            float bottom=Floor+Tube;
            for(int j=0;j<3;j++){
                var ring=toys[j];
                if(ring!=item&&ring.mode==Mode.Rest&&Gap(ring.tr.position,p)<.058f)
                    bottom=Mathf.Max(bottom,ring.tr.position.y+Spacing);
            }
            return bottom;
        }
        void TryTake(StudyPaw hand){
            if(!hand.tracked||!hand.Picking||!hand.closed||hand.held!=null)return;
            Piece best=null;float distance=1;
            foreach(var item in toys){
                if(item.mode!=Mode.Rest)continue;
                var at=item.tr.position;
                if(item.IsRing&&StackAt(item,at)>at.y+.001f)continue;
                float r=item.IsRing?.042f:.029f;
                float d=Vector3.Distance(hand.pinch,at);
                bool near=hand.mouse?room.MouseNear(at,r):d<r;
                if(item==cup){
                    var ear=cup.tr.TransformPoint(V(57,4,0));
                    near|=hand.mouse?room.MouseNear(ear,.016f):Vector3.Distance(ear,hand.pinch)<.022f;
                }
                if(!near||d>=distance)continue;
                best=item;distance=d;
            }
            if(best==null)return;
            best.mode=Mode.Hand;best.owner=hand;hand.held=best.key;
            if(!best.IsRing)room.GiftSound("take",best.tr.position);
            best.lost=best.soak=0;
            if(best==cup){freeGrip=Cup;sipBlend=cupTurn=cupLean=0;}
            best.offset=hand.mouse?Vector3.zero:Vector3.ClampMagnitude(best.tr.position-hand.pinch,best.IsRing?.03f:.027f);
        }
        void Visit(Piece item){
            item.mode=Mode.Visit;item.t=0;item.begin=item.tr.position;
            if(item.IsRing)Rings++;else Gifts++;
            room.Feedback(item.key,item.begin,Vector3.zero,1);
        }
        static void Back(Piece item){
            item.mode=Mode.Back;item.t=0;item.begin=item.tr.position;
            item.beginPose=item.tr.rotation;
        }
        void Carry(Piece item,float dt){
            var hand=item.owner;
            item.lost=hand.tracked?0:item.lost+dt;
            if(!hand.tracked&&item.lost<.16f)return;
            if(!hand.tracked||!hand.closed||hand.released){
                item.owner=null;hand.held=null;
                if(!hand.tracked){Back(item);return;}
                if(item==block&&room.CanPlay&&Vector3.Distance(Block,room.PetChest)<.069f)Visit(item);
                else if(item.IsRing&&room.CanPlay&&Gap(item.tr.position,room.PetHead)<.055f&&item.tr.position.y>room.PetHead.y-.015f)Visit(item);
                else if(item.IsRing){
                    item.mode=Mode.Air;
                    item.v=hand.mouse?Vector3.zero:Vector3.ClampMagnitude(hand.velocity*.84f,1.1f);
                    if(item.around)item.v=Vector3.zero;
                }else Back(item);
                return;
            }
            var target=hand.pinch+item.offset;
            if(item.IsRing&&hand.mouse){
                target=room.MouseAt(Top);
                target.y=Top+.03f;
                if(room.MouseNear(room.PetHead,.062f))target=room.PetHead+Vector3.up*.072f;
            }
            target.y=Mathf.Max(target.y,Floor+item.Height);
            if(item.IsRing){
                if(item.around&&target.y<Top){
                    var shift=Vector3.ClampMagnitude(Flat(target-Peg),.0135f);
                    target.x=Peg.x+shift.x;target.z=Peg.z+shift.z;
                }else item.around=false;
                if(Gap(target,Peg)<.045f){
                    if(Gap(target,Peg)>.0135f)target.y=Mathf.Max(target.y,Top);
                    else item.around=target.y<Top;
                }
                target.y=Mathf.Max(target.y,StackAt(item,target));
                float wide=room.CanPlay?Mathf.InverseLerp(.105f,.05f,Gap(target,room.PetHead))*Mathf.InverseLerp(.055f,.107f,target.y):0;
                item.tr.localScale=Vector3.Lerp(item.tr.localScale,Vector3.one*Mathf.Lerp(.64f,1.94f,wide),1-Mathf.Exp(-dt*27));
            }
            if(item==cup){
                Vector3 outwards=Flat(room.Mouth-room.PetHead).normalized;
                var lip=target+Vector3.up*.019f-outwards*.016f;
                float direct=Vector3.Distance(room.Mouth,hand.pinch);
                float d=Mathf.Min(Vector3.Distance(room.Mouth,lip),direct);
                float mix=room.CanPlay&&!room.TakingBite?Mathf.InverseLerp(.07f,.024f,d):0;
                if(mix>0&&!hand.mouse){
                    // Keep the old pickup volume, but don't pull the cup
                    // out of a hand passing above or behind her mouth.
                    var delta=hand.pinch-(room.LipSurface+outwards*.020f-Vector3.up*.014f);
                    float reachable=Mathf.Min(Mathf.InverseLerp(.046f,.032f,delta.magnitude),
                        Mathf.InverseLerp(.037f,.027f,Mathf.Abs(delta.y)));
                    // Keep the original direct target usable while she nods.
                    float centred=Mathf.InverseLerp(.031f,.019f,direct)
                        *Mathf.InverseLerp(.049f,.039f,delta.magnitude);
                    mix=Mathf.Min(mix,Mathf.Max(reachable,centred));
                }
                item.soak=mix>.48f?item.soak+dt:0;
                if(item.soak>.21f&&!item.drank){
                    item.drank=true;Sips++;room.Feedback("cup",room.Mouth,Vector3.up,.88f);
                }
                float tilt=mix*Mathf.SmoothStep(0,1,item.soak*5);
                item.tr.localScale=Vector3.Lerp(item.tr.localScale,Vector3.one*Mathf.Lerp(.66f,.536f,mix),1-Mathf.Exp(-dt*20));
                // Ease in over the original hold interval. The hand retains
                // its own trajectory so reaching away immediately lets go.
                freeGrip=Vector3.Lerp(freeGrip,target,1-Mathf.Exp(-dt*52));
                float settle=Mathf.SmoothStep(0,1,item.soak*5);
                float join=Mathf.Lerp(mix,1,settle);
                // She may still be coming down from the ring jump. If the
                // player re-centres an accepted offer, rejoin within 100 ms.
                float rate=join<sipBlend?14:item.drank?10:8;
                sipBlend=Mathf.MoveTowards(sipBlend,join,dt*rate);
                float angle=tilt*15;
                var pose=Quaternion.AngleAxis(-angle,Vector3.Cross(Vector3.up,outwards))*Pose(item);
                var up=Vector3.Slerp(item.tr.up,pose*Vector3.up,1-Mathf.Exp(-dt*24));
                item.tr.rotation=Quaternion.FromToRotation(Vector3.up,up)*Pose(item);
                item.tr.position=freeGrip;
                return;
            }
            item.tr.position=Vector3.Lerp(item.tr.position,target,1-Mathf.Exp(-dt*52));
        }
        // Run after the final head pose and the current mouth expression.
        // Use the smoothed, actual cup axis, not the requested future angle.
        internal void AlignSip(float dt){
            if(cup.mode!=Mode.Hand||cup.lost>0)return;
            var tr=cup.tr;
            var up=tr.up;
            var upright=Quaternion.FromToRotation(Vector3.up,up)*Pose(cup);
            var outward=Flat(room.Mouth-room.PetHead).normalized;
            var radial=Vector3.ProjectOnPlane(outward,up).normalized;
            float scale=tr.localScale.x;
            var at=room.LipSurface-up*(.032f*scale);
            var hand=cup.owner;
            // A small turn around the lip brings the outer arc of the D
            // handle to the fingertips. Do not move the tracked hand or
            // chase a hand that passes over the centre of the cup.
            var offset=Vector3.ProjectOnPlane(hand.pinch-at,up);
            var reach=offset-radial*(.0335f*scale);
            float follow=hand.mouse?0:Mathf.SmoothStep(0,1,(cup.soak-.105f)/.11f)
                *Mathf.InverseLerp(.005f,.012f,reach.magnitude);
            float side=Vector3.Dot(Vector3.Cross(radial,up),reach.normalized);
            // StarCup's handle bends around (39,4) with a 20 mm radius.
            // Aim for the rounded section at the actual finger height.
            float dy=Mathf.Clamp(Vector3.Dot(hand.pinch-at,up)/scale-.004f,-.019f,.019f);
            float arc=.039f+Mathf.Sqrt(.020f*.020f-dy*dy);
            float shift=(arc*scale-reach.magnitude)/(.0335f*scale);
            float lean=Mathf.Clamp(shift*side*Mathf.Rad2Deg,-18,18);
            cupLean=Mathf.Lerp(cupLean,follow*lean,1-Mathf.Exp(-dt*22));
            radial=Quaternion.AngleAxis(cupLean,up)*radial;
            tr.position=Vector3.Lerp(freeGrip,at+scale*.0335f*radial,sipBlend);
            var target=Vector3.ProjectOnPlane(hand.pinch-tr.position,up);
            float a=Vector3.SignedAngle(upright*Vector3.right,target,up);
            // Bring a left-handed grip around on the way up, rather than
            // spinning the handle through her face during the swallow.
            bool left=hand.side==0&&!hand.mouse&&cup.offset.x>-.018f;
            // A hand can cross the midline. Once the fingers reach an edge
            // the contact direction takes precedence over handedness.
            a=98+Mathf.DeltaAngle(98,a);
            follow*=Mathf.InverseLerp(160,125,Mathf.Abs(a-98));
            float approach=left?153*Mathf.SmoothStep(0,1,(freeGrip.y-.025f)/.073f):0;
            float turn=Mathf.Lerp(approach,Mathf.Clamp(a,-8,194),follow);
            cupTurn=Mathf.MoveTowards(cupTurn,Mathf.Lerp(cupTurn,turn,1-Mathf.Exp(-dt*26)),dt*355);
            tr.rotation=Quaternion.AngleAxis(cupTurn,up)*upright;
            drink.rotation=Quaternion.identity;
            StudyToys.Shade(1,Cup,.024f);
        }
        void Fall(Piece item,float dt){
            var p=item.tr.position;
            item.v.y-=4.3f*dt;
            var next=p+item.v*dt;
            float gap=Gap(next,Peg);
            if(!item.around&&next.y<Top&&gap<.044f){
                if(gap<=.0135f&&p.y>Top-.013f){
                    item.around=true;item.v=Vector3.zero;
                }else{
                    var n=gap<.0001f?Vector3.right:Flat(next-Peg).normalized;
                    next=Peg+n*.045f+Vector3.up*(next.y-Floor);
                    item.v=n*.14f+Vector3.up*.075f;
                }
            }
            item.tr.position=next;
            item.tr.localScale=Vector3.Lerp(item.tr.localScale,Vector3.one*.64f,dt*14);
            if(room.CanPlay&&Gap(next,room.PetHead)<.046f&&next.y>=room.PetHead.y){Visit(item);return;}
            float y=StackAt(item,next);
            if(next.y>y)return;
            if(!item.around){Back(item);return;}
            next.y=y;item.tr.position=next;item.mode=Mode.Rest;Rings++;bounce=.67f;
            room.ToySound(StudyFoley.Wood,Peg,.17f,1.14f);
            room.Feedback("ring",Peg,Vector3.up,.6f);
        }
        void Animate(Piece item,float dt){
            // Her hug owns this phase. Grip, free flight and returns stay live.
            if(item.mode==Mode.Visit)dt*=WhaleStudy.MotionRate;
            item.t+=dt;
            if(item.mode==Mode.Visit){
                var outwards=Flat(room.Mouth-room.PetHead).normalized;
                Vector3 to=room.PetChest+outwards*.031f;
                if(item.IsRing){
                    float u=Mathf.SmoothStep(0,1,item.t/.68f);
                    to=room.PetHead;to.y=Mathf.Lerp(room.PetHead.y+.062f,Floor+.009f,u);
                    item.tr.localScale=Vector3.Lerp(item.tr.localScale,Vector3.one*2.05f,1-Mathf.Exp(-dt*28));
                    item.tr.rotation=Quaternion.Euler(0,item.t*149,0);
                }else{
                    to=room.PetChest+outwards*.026f;
                    to.y+=.010f+.0015f*Mathf.Sin(9*item.t);
                    float k=1-Mathf.Exp(-dt*23);
                    item.tr.localScale=Vector3.Lerp(item.tr.localScale,Vector3.one*.64f,k);
                    item.tr.rotation=Quaternion.Slerp(item.tr.rotation,Quaternion.LookRotation(-outwards),k);
                }
                item.tr.position=Vector3.Lerp(item.begin,to,Mathf.SmoothStep(0,1,item.t*7));
                if(item.t>1.16f)Back(item);
            }else{
                float u=Mathf.Clamp01(item.t/.55f);
                var rest=item.home;
                if(item.IsRing)rest.y=StackAt(item,rest);
                var at=Vector3.Lerp(item.begin,rest,Mathf.SmoothStep(0,1,u));
                if(item.IsRing)at.y+=.063f*Mathf.Sin(u*Mathf.PI);
                else{
                    // Lower the cup on release. The old high return arc
                    // carried the cup and block directly across her eyes.
                    float drop=Mathf.SmoothStep(0,1,Mathf.Min(1,1.72f*u));
                    at.y=Mathf.Lerp(item.begin.y,rest.y,drop)+.005f*Mathf.Sin(u*Mathf.PI);
                    at.z-=.021f*Mathf.Sin(u*Mathf.PI);
                    item.tr.localScale=Vector3.Lerp(item.tr.localScale,Vector3.one*(item==cup?.66f:.8f),Mathf.InverseLerp(.081f,.74f,u));
                }
                item.tr.position=at;
                if(item==cup){
                    // Leave and arrive at rest without a fast mid-return
                    // spin, including the longer left-hand rotation.
                    float settle=u<.2f?3.125f*u*u:u>.8f?1-3.125f*(1-u)*(1-u):1.25f*u-.125f;
                    var up=Vector3.Slerp(item.beginPose*Vector3.up,Vector3.up,settle);
                    item.tr.rotation=Quaternion.AngleAxis(cupTurn*(1-settle),up)*
                        Quaternion.FromToRotation(Vector3.up,up)*Pose(item);
                }else item.tr.rotation=Quaternion.Slerp(item.tr.rotation,Pose(item),u);
                if(item.IsRing)item.tr.localScale=Vector3.Lerp(item.tr.localScale,Vector3.one*.64f,Mathf.InverseLerp(.15f,.82f,u));
                if(u>=1){
                    room.ToySound(item==cup?StudyFoley.China:StudyFoley.Wood,rest,.126f);
                    item.mode=Mode.Rest;item.around=item.drank=false;
                }
            }
        }
        public void Tick(float dt){
            if(room.ResetItems){ResetStars();return;}
            dt=Mathf.Clamp(dt,.0001f,.05f);
            foreach(var hand in room.paws)TryTake(hand);
            foreach(var item in toys){
                switch(item.mode){
                    case Mode.Hand:Carry(item,dt);break;
                    case Mode.Air:Fall(item,dt);break;
                    case Mode.Visit:case Mode.Back:Animate(item,dt);break;
                }
            }
            water=Mathf.MoveTowards(water,cup.drank?-.003f:.019f,.046f*dt);
            drink.localPosition=Vector3.up*water;
            drink.rotation=Quaternion.identity;
            bounce=Mathf.Max(0,bounce-dt);
            bear.localRotation=Quaternion.Euler(19+28*bounce*Mathf.Sin(21*bounce),10,13*bounce*Mathf.Cos(21*bounce));
            StudyToys.Shade(0,Peg,.031f);StudyToys.Shade(1,Cup,.024f);StudyToys.Shade(2,Block,.019f);
            Shader.SetGlobalVector("_StudyToy3",new Vector4(Ring.x,Ring.y,Ring.z,.034f));
        }
    }
}
