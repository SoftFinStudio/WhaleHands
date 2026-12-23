// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using static ArPet.DeskArt;

namespace ArPet {
    internal sealed partial class Journey {
        internal Transform StudyBallModel(Transform parent){
            root=Node(parent,"Catch");
            root.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
            var shader=Resources.Load<Shader>("WhaleStudy/StudyToy");
            Material DyeBall(string hex){
                var m=Keep(new Material(shader));
                m.SetColor("_BaseColor",Dye(hex));return m;
            }
            var body=Node(root,"Tide • catch");
            var cream=DyeBall("FFF0C4");var gold=DyeBall("FFAC39");
            Ell(body,0,0,0,38,38,38,DyeBall("328FAB"));
            Loop(body,0,0,0,18.6f,.95f,cream).Tilt(27);
            Loop(body,0,0,0,18.6f,.58f,gold).Tilt(-22,0,-34);
            for(int s=-1;s<=1;s+=2){
                var badge=Node(body,"Medallion").Tilt(0,s==1?0:180);
                Disc(badge,0,0,-18.35f,6.8f,1.45f,cream).Tilt(90);
                Star(badge,0,0,-19.07f,5.3f,gold).localScale=new Vector3(1,1,.5f);
            }
            return body;
        }
    }
}

namespace ArPet.Whale {
    public sealed class StudyEvening:MonoBehaviour {
        internal const float Radius=.0196f,Floor=.00162f,Base=Floor+Radius;
        const float Drag=.40f,Gravity=4.6f;
        static readonly Vector3 Place=new Vector3(.113f,Base,-.16f);
        WhaleStudy room;
        Journey scene;
        Transform ball;
        StudyPaw holding,sender;
        Vector3 speed,fromPlayer;
        float lostBall,quiet,restTime;
        bool rollingBack,lofted;

        public Vector3 Ball=>ball.position;
        public Vector3 Target{get;private set;}
        public int Returns{get;private set;}
        public int Throws{get;private set;}
        public bool Passing{get;private set;}
        internal bool Locked{get;private set;}
        internal int PlayId{get;private set;}
        internal bool Grounded=>Ball.y<=Base+.0001f&&Mathf.Abs(speed.y)<.03f;
        internal bool Ready=>Grounded&&speed.sqrMagnitude<.0025f;
        internal bool Noticed=>quiet>.12f||Flat(Ball-room.PetChest).sqrMagnitude<.065f*.065f;
        internal Vector3 Lead=>Flat(Vector3.ClampMagnitude(speed*.16f,.054f));

        public void Init(WhaleStudy study){
            room=study;
            scene=new Journey(null,room.Testing);
            ball=scene.StudyBallModel(transform);
            ResetBall();
        }
        void ResetBall(){
            if(holding!=null&&holding.held=="ball")holding.held=null;
            holding=sender=null;
            lostBall=quiet=restTime=0;
            Passing=Locked=rollingBack=lofted=false;
            Returns=Throws=0;speed=Vector3.zero;PlayId++;
            ball.SetPositionAndRotation(Place,Quaternion.Euler(17,-23,0));
            Target=fromPlayer=Place;
        }
        void OnDisable(){if(scene!=null)ResetBall();StudyToys.ClearShade();}
        void OnDestroy()=>scene?.EndStudyKit();

        static bool Dropped(StudyPaw hand,ref float missing,float dt){
            if(hand.tracked){missing=0;return !hand.closed||hand.released;}
            missing+=dt;return missing>.17f;
        }
        static Vector3 Flat(Vector3 v){v.y=0;return v;}
        // The two rooms share the rug, with a bed on one side and a
        // low table / trolley on the other. Keep the corners accessible
        // without losing a rolling ball under either piece of furniture.
        internal static float RightEdge(float z){
            float front=Mathf.Clamp01((-.164f-z)/.093f);
            float back=Mathf.Clamp01((z+.064f)/.093f);
            return Mathf.Min(Mathf.Min(.289f,.255f-z),.162f+.125f*front+.107f*back);
        }
        Vector3 Inside(Vector3 p){
            p.y=Mathf.Clamp(p.y,Base,.254f);
            p.z=Mathf.Clamp(p.z,-.264f,.113f);
            // Project onto the sloping back corners instead of snapping
            // sideways when the player's hand reaches the bed or stool.
            if(lofted&&p.y>.066f)return p;
            float left=Mathf.Max(0,p.z-p.x-.274f)*.5f;
            float right=Mathf.Max(0,p.x+p.z-.255f)*.5f;
            p.z=Mathf.Max(-.264f,p.z-left-right);p.x+=left-right;
            p.x=Mathf.Clamp(p.x,-.287f,RightEdge(p.z));
            if(room.SnackTrayOpen&&p.y<Base+.016f&&p.x>-.151f&&p.x<.105f)p.z=Mathf.Max(p.z,-.18f);
            return p;
        }
        void StartPlay(StudyPaw p,bool grab){
            // A sweep can contact the same ball with both the palm and
            // the finger. The first contact owns the return address.
            if(grab||!Passing||sender!=p||quiet>.16f)fromPlayer=Ball;
            sender=p;quiet=restTime=0;Locked=rollingBack=lofted=false;
            Passing=!grab;PlayId++;
        }
        void TryTake(StudyPaw p){
            if(holding!=null||Locked||!p.tracked||p.held!=null||!p.closed||!p.Picking)return;
            if(!(p.mouse?room.MouseNear(Ball,.031f):Vector3.Distance(p.pinch,Ball)<.031f))return;
            StartPlay(p,true);
            holding=p;p.held="ball";lostBall=0;speed=Vector3.zero;
        }
        void Bat(StudyPaw p,float dt){
            if(!p.tracked||p.held!=null||p.mouse||!p.continuous)return;
            void Push(Vector3 from,Vector3 to,float r){
                Vector3 move=to-from;
                if(move.sqrMagnitude<1e-9f)return;
                var closest=from+move*Mathf.Clamp01(Vector3.Dot(Ball-from,move)/move.sqrMagnitude);
                if((closest-Ball).sqrMagnitude>(Radius+r)*(Radius+r))return;
                Vector3 n=(Ball-from).normalized;
                float approach=Vector3.Dot(move,n)/dt;
                float towards=approach-Vector3.Dot(speed,n);
                // A resting palm receiving a pass must not send it again.
                if(approach<(rollingBack?.071f:.027f)||towards<.027f)return;
                StartPlay(p,false);
                speed=Vector3.ClampMagnitude(speed+n*Mathf.Min(1.1f,towards*1.18f),.97f);
            }
            Push(p.oldPalm,p.palm,.016f);Push(p.oldIndex,p.index,.007f);
        }
        internal Vector3 Aim(){
            var at=Ball;
            Vector3 target=Inside(Flat(fromPlayer)+Vector3.up*Base);
            // A low, still hand waiting on the player's side takes priority
            // over the old location. Never retarget a pass in mid-flight.
            if(sender!=null&&sender.tracked&&!sender.mouse&&!sender.closed&&sender.held==null&&
               sender.palmSpeed.sqrMagnitude<.0144f&&sender.index.y<.104f&&sender.index.z<-.078f){
                var hand=Inside(Flat(sender.index)+Vector3.up*Base);
                if(Flat(hand-at).magnitude>.112f)target=hand;
            }
            if(Flat(target-at).magnitude<.087f){
                target=Place;
                if(Flat(target-at).magnitude<.12f)target=new Vector3(-.065f,Base,-.158f);
            }
            return target;
        }
        internal void Trap(Vector3 target){
            Target=target;speed=Vector3.zero;
        }
        internal void CarryBall(Vector3 at){
            Locked=true;ball.position=at;
            StudyToys.Shade(0,Ball,Radius);
        }
        internal void Abandon(){
            if(!Passing)return;
            Passing=Locked=false;PlayId++;
        }
        internal void Send(bool toss){
            Passing=Locked=false;rollingBack=true;lofted=toss;Returns++;
            Vector3 line=Flat(Target-Ball);
            if(toss){
                Throws++;
                // Ballistic flight under the same gravity as a player toss.
                // The last few centimetres are a low bounce and a roll.
                float duration=Mathf.Lerp(.32f,.46f,Mathf.InverseLerp(.09f,.58f,line.magnitude));
                float travel=Mathf.Max(0,line.magnitude-.027f);
                speed=line.normalized*(travel/duration);
                speed.y=(Base-Ball.y)/duration+.5f*Gravity*duration;
            }else speed=line.normalized*Mathf.Sqrt(2*Drag*line.magnitude);
            room.ToySound(StudyFoley.Felt,Ball,toss?.139f:.19f,toss?1.34f:1.08f);
        }
        void Roll(float dt){
            Vector3 at=Ball;
            foreach(var p in room.paws)Bat(p,dt);
            int count=Mathf.CeilToInt(dt*180);
            float sub=dt/count;
            for(int i=0;i<count;i++){
                Vector3 pos;
                if(at.y<=Base+.00001f&&speed.y<=0&&speed.y>-.03f){
                    speed.y=0;
                    var after=Vector3.MoveTowards(speed,Vector3.zero,Drag*sub);
                    pos=at+(speed+after)*(.5f*sub);pos.y=Base;speed=after;
                }else{
                    pos=at+speed*sub-Vector3.up*(.5f*Gravity*sub*sub);
                    speed.y-=Gravity*sub;
                    if(pos.y<=Base){
                        if(speed.y<-.36f)room.ToySound(StudyFoley.Felt,pos,Mathf.Min(.205f,-speed.y*.21f));
                        if(lofted){
                            // Account for the part of this substep below the floor.
                            pos-=speed*((Base-pos.y)/Mathf.Max(.01f,-speed.y));
                            var remain=Flat(Target-pos);
                            const float bounce=.178f;
                            float airTime=2*bounce/Gravity;
                            float v=Mathf.Sqrt(2*Drag*remain.magnitude+Drag*Drag*airTime*airTime)-Drag*airTime;
                            speed=remain.normalized*v+Vector3.up*bounce;lofted=false;
                        }else speed.y=speed.y<-.21f?-speed.y*.49f:0;
                        pos.y=Base;
                    }
                }
                var next=Inside(pos);
                if(next.x!=pos.x)speed.x*=-.54f;
                if(next.z!=pos.z)speed.z*=-.54f;
                if(next.y!=pos.y)speed.y=-Mathf.Abs(speed.y)*.49f;
                at=next;
                // Intercept an incoming low ball. Don't arrest one rolling
                // away from her and don't initiate a turn on a rebound.
                var towards=Flat(room.PetChest-at);
                if(Passing&&room.CanPlay&&at.y<Base+.008f&&speed.y<.1f&&
                   towards.sqrMagnitude<.052f*.052f&&Vector3.Dot(towards,speed)>0){
                    speed=Vector3.zero;break;
                }
            }
            var d=Flat(at-Ball);
            if(d.sqrMagnitude>1e-12f)ball.Rotate(Vector3.Cross(Vector3.up,d).normalized,
                d.magnitude/Radius*Mathf.Rad2Deg*(at.y>Base+.003f?.32f:1),Space.World);
            ball.position=at;
            if(rollingBack&&Ready&&(restTime+=dt)>.22f)rollingBack=false;
        }
        public void Tick(float dt){
            if(room.ResetItems){ResetBall();return;}
            dt=Mathf.Clamp(dt,.0001f,.05f);
            if(room.CanPlay)foreach(var p in room.paws)TryTake(p);
            if(holding!=null&&Dropped(holding,ref lostBall,dt)){
                speed=holding.tracked?Vector3.ClampMagnitude(holding.velocity,1.1f):Vector3.zero;
                if(Flat(Ball-room.PetChest).magnitude<.061f)speed=Vector3.zero;
                if(holding.mouse)speed.y=0;
                Passing=holding.tracked&&room.CanPlay;quiet=0;
                holding.held=null;holding=null;
            }
            if(holding!=null){
                if(holding.tracked)ball.position=Inside(holding.pinch);
            }else if(!Locked){
                quiet+=dt*WhaleStudy.MotionRate;
                Roll(dt);
            }
            StudyToys.Shade(0,Ball,Radius);
        }
    }
}
