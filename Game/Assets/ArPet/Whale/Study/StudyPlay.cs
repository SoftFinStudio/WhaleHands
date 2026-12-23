// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using UnityEngine.InputSystem;

namespace ArPet.Whale {
 public sealed partial class WhaleStudy {
    public readonly StudyPaw[] paws={new StudyPaw{side=0},new StudyPaw{side=1}};
    public Vector3 PetHead=>rig.head.TransformPoint(0,.033f,0);
    public Vector3 PetChest=>rig.chest.position;
    // Preserve the generous hand target. It is in front of her face, by design.
    public Vector3 Mouth=>PetHead+rig.head.rotation*new Vector3(0,-.017f,-.041f);
    // Two hands can carry a cup and a snack at once. Reserve only the bite
    // or sip already in progress, and let the other offer wait in the hand.
    internal bool TakingBite=>RiceAtLips||food.AtLips||reaction=="feed"&&ReactionAge<.95f;
    internal bool TakingSip=>kit==5&&stars&&stars.AtLips||reaction=="cup"&&ReactionAge<.63f;
    // Surface under the mouth ink, measured on the front UV shell of the
    // original Face mesh at (256,638). The study shader moves it slightly.
    // A 1 px displacement is 0.094 mm here. No runtime skinned mesh reads.
    internal Vector3 LipSurface {
        get {
            float px=classicFaces?0:expressionFrame.lips.w;
            float cheek=classicFaces?0:expressionFrame.tint.y;
            return rig.head.TransformPoint(.00009394f*px,.0074653f-.0002351f*cheek,
                -.0245188f+.000000174f*px*px+.0000208f*cheek);
        }
    }
    public bool CanPlay=>!InTransit&&!command&&!voice.Busy&&!typing&&!panel&&!drawerOpen&&!help&&(mode==Mode.Idle||mode==Mode.Walk);
    public bool MicBusy=>voice.Recording||owner>=0||voice.Busy||typing||panel;
    public bool Testing=>check;
    public bool ResetItems{get;private set;}
    public void Hint(string text,float seconds=3){if(!check&&!MicBusy)voice.Message(text,seconds);}
    bool Occupied=>paws[0].held!=null||paws[1].held!=null;
    static bool UsingBreath(string id)=>id=="wand"||id!=null&&id.StartsWith("puff",System.StringComparison.Ordinal);
    bool Breathing=>UsingBreath(paws[0].held)||UsingBreath(paws[1].held);
    StudyFeeding food;
    internal bool SnackTrayOpen=>food.TrayOpen;
    StudyToys toys;
    StudyBubbles bubbles;
    StudyGarden garden;
    StudyEvening evening;
    StudyStars stars;
    StudyTickets tickets;
    bool help;
    int kit=-1;
    // The keyboard still uses the original toy ids, including gaps.
    static readonly int[] KitOrder={0,2,4,5,7};
    static int KitCount(bool train)=>KitOrder.Length-(train?0:1);
    readonly GameObject[] sets=new GameObject[8];
    void InitPlay(){
        var tray=new GameObject("Afternoon tea");tray.transform.SetParent(transform,false);
        food=tray.AddComponent<StudyFeeding>();food.Init(this);
        Shader.SetGlobalFloat("_StudyTray",0);
    }
    void ShowTray(bool open){
        if(food.TrayOpen==open)return;
        if(command||voice.Busy||Occupied||RiceBusy||owner>=0){Hint("双手占用中",2);return;}
        food.SetTray(open);
        Shader.SetGlobalFloat("_StudyTray",open?1:0);
    }
    void SelectPlay(int n){
        if(n==kit||n!=-1&&System.Array.IndexOf(KitOrder,n)<0)return;
        if(n==7&&!OnTrain){Hint("列车限定");return;}
        if(n>=0&&AtWindow){WakeAtWindow();Hint("稍等一下",2);return;}
        if(command||voice.Busy){Hint("忙碌中",2);return;}
        if(Occupied||RiceBusy||owner>=0){Hint("双手占用中",2);return;}
        if(n>=0)StoreBasin();
        if(kit==0)ForgetToy();
        if(kit>=0&&sets[kit])sets[kit].SetActive(false);
        for(int i=0;i<4;i++)Shader.SetGlobalVector("_StudyToy"+i,Vector4.zero);
        kit=n;
        if(n<0)return;
        if(!sets[n]){
            var g=sets[n]=new GameObject(playNames[n]);g.transform.SetParent(transform,false);
            switch(n){
                case 0:
                    toys=g.AddComponent<StudyToys>();toys.Init(this);
                    bubbles=g.AddComponent<StudyBubbles>();bubbles.Init(this);break;
                case 2:garden=g.AddComponent<StudyGarden>();garden.Init(this);break;
                case 5:stars=g.AddComponent<StudyStars>();stars.Init(this);break;
                case 4:evening=g.AddComponent<StudyEvening>();evening.Init(this);break;
                case 7:tickets=g.AddComponent<StudyTickets>();tickets.Init(this);break;
            }
        }else sets[n].SetActive(true);
    }
    void TickKit(float dt){
        switch(kit){
            case 0:
                cue=default;
                toys.Tick(dt);bubbles.Tick(dt);
                if(ResetItems)ForgetToy();
                else ListenToToys(dt);
                break;
            case 2:garden.Tick(dt);break;
            case 5:stars.Tick(dt);break;
            case 4:evening.Tick(dt);break;
            case 7:tickets.Tick(dt);break;
        }
    }
    readonly float[] leavingGift=new float[2];
    void UpdatePlay(float dt){
        nearHand=null;
        // A hand that has just offered something may still brush her cheek
        // when the thumb opens. Reserve only this hand, only while withdrawing.
        foreach(var p in paws){
            if(!p.tracked||ResetItems){leavingGift[p.side]=0;continue;}
            string held=p.held;
            bool delivery=held!=null&&(held==BowlId||held=="cup"||held=="block"||held.StartsWith("food",System.StringComparison.Ordinal));
            if(delivery&&(p.pinch-Mouth).sqrMagnitude<.084f*.084f)leavingGift[p.side]=global+.36f;
            else if((p.index-PetHead).sqrMagnitude>.089f*.089f&&(p.palm-PetHead).sqrMagnitude>.092f*.092f)
                leavingGift[p.side]=0;
        }
        TickBasin(dt);
        food.Tick(dt);
        if(kit>=0&&sets[kit].activeSelf)TickKit(dt);
        if(ResetItems){foreach(var p in paws)p.held=null;return;}
        for(int i=0;i<2;i++){
            var p=paws[i];
            bool busy=RiceBusy||kit==7&&tickets.OverDesk(p.side);
            if(p.held!=null||busy)p.Consume();
            if(!CanPlay||!p.tracked||p.held!=null||busy){
                p.touchAge=p.touchDistance=0;p.touching=false;continue;
            }
            if(!p.mouse&&p.Picking&&!p.wrapOnly&&NearBody(p.pinch)){Lift(p.pinch,i);continue;}
            if(global<leavingGift[p.side]){
                p.touchAge=p.touchDistance=0;p.touching=true;continue;
            }
            Touch(p,dt);
        }
        if(CanPlay){
            if(PlayingBall||RiceBusy||bowl==BasinState.Hand||!Occupied&&kit==7&&tickets.Active)invitationTime=0;
            else Invitation(dt);
        }
    }
    static void Shadow(StudyPaw paw){
        float weight=paw.tracked&&!paw.mouse?1:0;
        var p=paw.palm;var q=paw.pinch;
        Shader.SetGlobalVector(paw.side==0?"_Palm0":"_Palm1",new Vector4(p.x,p.y,p.z,weight));
        Shader.SetGlobalVector(paw.side==0?"_Pinch0":"_Pinch1",new Vector4(q.x,q.y,q.z,weight));
    }
    Vector2 pointer;
    float mouseDepth,mouseStill;
    Vector2 previousPointer;
    Vector3 mouseAnchor;
    public bool MouseNear(Vector3 center,float radius)=>RayNear(pointer,center,radius);
    public Vector3 MouseAt(float height){
        var ray=cam.ScreenPointToRay(pointer);
        if(new Plane(Vector3.up,Vector3.up*height).Raycast(ray,out float dist))
            return ray.GetPoint(Mathf.Min(2,dist));
        return ray.GetPoint(2);
    }
    void ShiftDepth(float dt){
        var k=Keyboard.current;if(k==null)return;
        mouseDepth=Mathf.Clamp(mouseDepth+dt*.26f*((k.wKey.isPressed?1:0)-(k.sKey.isPressed?1:0)),-.18f,.25f);
    }
    void ReadMouse(StudyPaw paw,float dt){
        ProjectMouse(paw,dt,Mouse.current.leftButton.isPressed,Keyboard.current!=null&&Keyboard.current.spaceKey.isPressed);
    }
    void ProjectMouse(StudyPaw paw,float dt,bool pressed,bool fire=false){
        mouseStill=(pointer-previousPointer).sqrMagnitude<.25f?mouseStill+dt:0;
        previousPointer=pointer;
        if(paw.held==null)mouseDepth=0;else ShiftDepth(dt);
        bool isFood=paw.held!=null&&paw.held.StartsWith("food",System.StringComparison.Ordinal);
        if(paw.held==null)mouseAnchor=MouseAt(.015f);
        bool near=paw.held=="ring"||paw.held=="ball"||paw.held=="gun"||paw.held=="spring"||paw.held=="wand";
        Vector3 grab=paw.held==null?mouseAnchor:ScreenPlane(pointer,paw.held==BowlId?(bowlLevel>0?Mouth:PetHead):isFood||paw.held=="cup"?Mouth:near?mouseAnchor:PetHead)+cam.transform.forward*mouseDepth;
        if(paw.held=="ball"||paw.held==null&&kit==4&&evening&&MouseNear(evening.Ball,.031f))
            grab=MouseAt(StudyEvening.Base);
        Vector3 finger=paw.held!=null?grab:ScreenPlane(pointer,PetHead);
        for(int j=0;j<21;j++)paw.joints[j]=finger;
        paw.joints[0]=finger-cam.transform.forward*.032f;
        paw.joints[5]=finger+cam.transform.right*.007f;
        paw.joints[17]=finger-cam.transform.right*.007f;
        paw.UpdatePose(grab,pressed,dt,true,fire);
    }
 }
}
