// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using static ArPet.DeskArt;

namespace ArPet.Whale {
    // The stamp base, grip and printed paper all use the same local metre
    // coordinates. A mouse targets the paper plane. A tracked hand must lift
    // the wooden handle before a downstroke is eligible to print.
    public sealed partial class StudyTickets : MonoBehaviour {
        enum Phase { Ready, Holding, Press, Return, Turn, Album }
        const string StampGrip="ticketStamp", CardGrip="ticketCard";
        const float PaperY=.016f, GripY=.032f, AimRadius=.014f;
        static readonly Vector3 Dock=V(55,16,-10), FlatCard=V(-21,16,-14);
        static readonly Vector3[] Marks={V(18,0,0),V(12,0,-4),V(24,0,4)};
        static readonly string[] Stations={"灯塔湾","风车岭","星灯港"};
        readonly bool[] over=new bool[2];
        readonly Vector3[] prints=new Vector3[3];
        WhaleStudy room;
        StudyPaw hand;
        Phase state;
        Vector3 foot,offset,start,imprint,mousePick;
        float age,clock,lost,aboveFor,view,hit=-9,miss=-9,inspect=-9;
        int next;
        bool lifted,printed,suspended;
        internal int Count {get;private set;}
        internal int Card {get;private set;}
        internal int Sets {get;private set;}
        internal int Misses {get;private set;}
        internal bool Holding=>state==Phase.Holding;
        internal bool Viewing=>view>.8f;
        internal bool Album=>state==Phase.Album;
        internal bool Active=>Feeling!=0;
        // Only her performance follows the character clock. The press, page
        // turn and highlight still use the unscaled stamp and pointer times.
        internal int Feeling=>Holding?1:MissAge*WhaleStudy.MotionRate<1.14f?3:
            Count==3&&HitAge*WhaleStudy.MotionRate<1.86f?4:
            Count>0&&HitAge*WhaleStudy.MotionRate<1.15f?2:view>.05f||(clock-inspect)*WhaleStudy.MotionRate<1.28f?5:0;
        internal float FeelingTime=>Feeling switch{
            1=>age,2 or 4=>HitAge,3=>MissAge,5=>clock-inspect,_=>0
        };
        internal bool OverDesk(int side)=>over[side];
        internal float HitAge=>clock-hit;
        internal float MissAge=>clock-miss;
        internal Vector3 Grip=>transform.TransformPoint(foot+Vector3.up*GripY);
        internal Vector3 Goal=>transform.TransformPoint(FlatCard+Marks[Card]);
        internal Vector3 Page=>transform.TransformPoint(FlatCard+V(-17,0,0));
        internal Vector3 Badge(int i)=>medals[i].TransformPoint(V(0,1.7f,0));
        internal Vector3 Again=>transform.TransformPoint(Dock+V(0,45,0));
        internal int TakeFrame=-1;

        internal void Init(WhaleStudy study){
            room=study;
            // Face the viewer so the wooden cap never hides the star badge
            // at the standard seat. Leave a gap beside the snack tray.
            transform.SetPositionAndRotation(V(-236,.5f,-215),Quaternion.Euler(0,-18,0));
            BuildDesk();
            ResetDesk();
        }
        static float Smooth(float u)=>Mathf.SmoothStep(0,1,u);
        static float Gap(Vector3 a,Vector3 b){
            a.y=b.y=0;
            return Vector3.Distance(a,b);
        }
        static Vector3 Arc(Vector3 from,Vector3 to,float u,float height){
            u=Smooth(u);
            return Vector3.Lerp(from,to,u)+Vector3.up*(height*4*u*(1-u));
        }
        void Sound(string action,Vector3 world,float level=1){
            if(TakeFrame>=0)Debug.Log($"STUDY_TICKET_SOUND frame={TakeFrame} action={action} amount={level:F2}");
            room.TicketSound(action,world,level);
        }
        void Release(){
            if(hand!=null&&(hand.held==StampGrip||hand.held==CardGrip)){
                hand.held=null;hand.Consume();
            }
            hand=null;lost=aboveFor=0;lifted=false;
        }
        void Enter(Phase now){state=now;age=0;}
        void Settle(){
            Release();
            Enter(Count==3?Phase.Album:Phase.Ready);
            if(Count<3)Card=Count;
            foot=Dock;view=0;printed=false;
            hit=miss=inspect=-9;over[0]=over[1]=false;
            PresentDesk(0,true);
        }
        void ResetDesk(){
            Sets=Misses=Count=Card=0;clock=0;
            suspended=false;TakeFrame=-1;
            Settle();
        }
        void OnApplicationFocus(bool focused){
            if(room&&!room.Testing&&!focused){Settle();suspended=true;}
        }
        void OnDisable(){
            if(!room)return;
            ResetDesk();StudyToys.ClearShade();
        }
        void OnDestroy()=>ReleaseDesk();

        Vector3 Local(StudyPaw p)=>transform.InverseTransformPoint(p.mouse?
            room.MouseAt(transform.position.y+PaperY):p.pinch);
        bool Over(StudyPaw p){
            if(!p.tracked)return false;
            var at=Local(p);
            return (Mathf.Abs(at.x)<.087f&&Mathf.Abs(at.z)<.055f&&at.y<.115f&&at.y>-.02f)
                ||p.mouse&&(room.MouseNear(Grip,.020f)||room.MouseNear(Again,.016f));
        }
        bool Near(StudyPaw p,Vector3 center,float radius)=>p.mouse?room.MouseNear(center,radius):
            Vector3.Distance(center,p.pinch)<radius+.006f;
        float PickDistance(StudyPaw p,Vector3 at,float radius){
            if(!Near(p,at,radius))return float.PositiveInfinity;
            return Vector3.Distance(p.mouse?room.MouseAt(at.y):p.pinch,at);
        }
        void TryTake(StudyPaw p){
            if(!p.tracked||!p.closed||!p.Picking||p.wrapOnly||p.held!=null)return;
            if(state==Phase.Album){
                if(view>.12f)return;
                // At an oblique view the badge hit areas can overlap. Pick
                // the nearer centre instead of always preferring the left one.
                float best=Mathf.Min(PickDistance(p,Again,.021f),PickDistance(p,Grip,.020f));
                int badge=-1;
                for(int i=0;i<3;i++){
                    float distance=PickDistance(p,Badge(i),.0145f);
                    if(distance<best){best=distance;badge=i;}
                }
                if(best<float.PositiveInfinity){
                    p.Consume();
                    if(badge<0)StartPage(0,true);
                    else if(badge!=Card)StartPage(badge,false);
                    return;
                }
                var d=Local(p)-FlatCard;
                if(Mathf.Abs(d.x)<.046f&&Mathf.Abs(d.z)<.023f&&Mathf.Abs(d.y)<.028f){
                    hand=p;p.held=CardGrip;p.Consume();inspect=clock;room.WatchTickets();
                    Sound("flip",Page,.68f);
                }
                return;
            }
            if(state!=Phase.Ready||!Near(p,Grip,.0205f)&&!Near(p,Grip-Vector3.up*.019f,.0165f))return;
            hand=p;p.held=StampGrip;p.Consume();lost=0;
            Enter(Phase.Holding);
            mousePick=Local(p);offset=Dock-mousePick;
            foot=Dock;lifted=p.mouse;
            Sound("pickup",Grip,.83f);
            room.WatchTickets();
        }
        void Back(bool retry){
            Release();start=foot;Enter(Phase.Return);
            if(!retry)return;
            Misses++;miss=clock;
            room.Hint("未盖上",1.8f);
        }
        void Land(Vector3 at){
            var center=FlatCard+Marks[Card];
            if(Gap(at,center)>AimRadius){Back(true);return;}
            // Preserve a trace of the player's placement. A forgiving edge
            // keeps the ink inside the paper even on the small last ticket.
            at.y=PaperY;
            imprint=center+Vector3.ClampMagnitude((at-center)*.32f,.0025f);
            start=foot;printed=false;
            Release();Enter(Phase.Press);
        }
        void Carry(float dt){
            if(hand==null||hand.held!=StampGrip){Back(false);return;}
            if(!hand.tracked){
                lifted=false;aboveFor=0;lost+=dt;
                if(lost>.16f)Back(false);
                return;
            }
            if(lost>0&&(!hand.closed||hand.mouse)){Back(false);return;}
            lost=0;
            var at=Local(hand);
            if(hand.mouse){
                // Decay the original screen offset only while the mouse is
                // moving. The cursor then points at the centre of the die.
                float moved=Gap(at,mousePick);
                at+=offset*(1-Smooth(moved/.030f));
                at.y=PaperY+.025f*Smooth(age/.14f);
            }else{
                at+=offset;
                // The brass ring seats the die as the grip closes. Average
                // only lateral noise inside that ring, before any real lift.
                if(!lifted&&age<.087f&&Mathf.Abs(at.y-PaperY)<.009f&&Gap(at,Dock)<.014f){
                    var settle=(Dock-at)*(1-Mathf.Exp(-dt*14));
                    settle.y=0;offset+=settle;at+=settle;
                }
            }
            at.x=Mathf.Clamp(at.x,-.088f,.088f);
            at.z=Mathf.Clamp(at.z,-.052f,.064f);
            at.y=Mathf.Clamp(at.y,PaperY,PaperY+.135f);
            if(!hand.mouse&&!hand.continuous){
                lifted=false;aboveFor=0;
                if(!hand.closed)Back(false);
                return;
            }
            float before=foot.y;
            foot=Vector3.Lerp(foot,at,1-Mathf.Exp(-dt*46));
            // A clear lift arms immediately. A very small lift must settle
            // above the rim, so lateral jitter cannot print a dragged ticket.
            float high=Mathf.Min(at.y,foot.y)-PaperY;
            aboveFor=high>.012f?aboveFor+dt:0;
            if(high>.018f||aboveFor>=.057f)lifted=true;
            bool released=hand.released||!hand.closed;
            bool press=lifted&&foot.y<=PaperY+.0042f&&before>PaperY+.0042f;
            if(released||press){
                if(Gap(at,Dock)<.024f){
                    // A slight lift and settle over the brass socket is
                    // common while gripping. Only opening puts it back.
                    if(released)Back(false);
                    else lifted=false;
                    return;
                }
                // Score the pictured die, not a noisy horizontal sample at
                // the instant of contact. A mouse release uses the cursor.
                if(lifted&&(hand.mouse||at.y<=PaperY+.012f))Land(hand.mouse?at:foot);
                else Back(true);
            }
        }
        void StartPage(int index,bool restart){
            next=index;
            if(restart){
                Count=0;hit=miss=inspect=-9;

            }else if(Count==3){
                inspect=clock;room.WatchTickets();
                room.Hint("「"+Stations[index]+"」",2.4f);
            }
            else room.Hint("下一枚   ·   "+Stations[index],1.7f);
            Sound("flip",Page,.82f);Enter(Phase.Turn);
        }
        void Press(){
            var bottom=imprint-Vector3.up*.00082f;
            foot=Vector3.Lerp(start,bottom,Smooth(age/.095f));
            if(!printed&&age>=.095f){
                printed=true;hit=clock;miss=-9;
                prints[Card]=imprint-FlatCard;Count++;
                Sound("stamp",Goal);
                if(Count==3)Sets++;
                room.TicketImprint(Count==3);
            }
            if(age<.235f)return;
            foot=Arc(bottom,Dock,(age-.235f)/.405f,.022f);
            if(age<.73f)return;
            foot=Dock;
            if(Count<3)StartPage(Count,false);
            else{
                Enter(Phase.Album);
                Sound("seal",Page,.9f);
                room.Hint("集齐啦",1.8f);
            }
        }
        internal void Tick(float dt){
            if(room.ResetItems){ResetDesk();return;}
            for(int i=0;i<3;i++)StudyToys.Shade(i,transform.TransformPoint(V((i-1)*49,4,0)),.040f);
            if(!room.OnTrain||!room.CanPlay||room.MicBusy||!room.Testing&&!Application.isFocused){
                if(!suspended)Settle();
                suspended=true;return;
            }
            dt=Mathf.Clamp(dt,.0001f,.055f);clock+=dt;age+=dt;
            for(int i=0;i<2;i++)over[i]=Over(room.paws[i]);
            if(state==Phase.Ready||state==Phase.Album){
                if(hand!=null){
                    if(!hand.tracked||!hand.closed||hand.held!=CardGrip)Release();
                }else if(!suspended){
                    foreach(var p in room.paws){
                        TryTake(p);
                        if(hand!=null||state==Phase.Turn)break;
                    }
                }
            }else if(state==Phase.Holding)Carry(dt);
            else if(state==Phase.Press)Press();
            else if(state==Phase.Return){
                foot=Arc(start,Dock,age/.37f,.017f);
                if(age>=.37f){foot=Dock;Sound("rest",Grip,.65f);Enter(Phase.Ready);}
            }else if(state==Phase.Turn&&age>=.64f){
                Card=next;Enter(Count==3?Phase.Album:Phase.Ready);
            }
            suspended=false;
            PresentDesk(dt,false);
        }
    }
}
