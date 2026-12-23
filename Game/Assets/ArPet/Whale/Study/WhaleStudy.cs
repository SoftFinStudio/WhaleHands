// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System;
using System.Collections;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using static ArPet.Whale.WhaleRig;

namespace ArPet.Whale {
 public sealed partial class WhaleStudy:MonoBehaviour {
    public Camera cam;
    public WhaleRig rig;
    public Transform sky,display;
    public static readonly Vector3 Home=new Vector3(-.097f,.00162f,-.099f);
    static readonly Vector3 Seat=new Vector3(.2575f,.0305f,.189f);
    static readonly Vector3 StepPoint=new Vector3(.229f,.0005f,.151f);
    static readonly Quaternion Face=Quaternion.Euler(0,-29,0);
    static readonly Quaternion Desk=Quaternion.LookRotation(new Vector3(-.36f,0,-1));
    enum Mode { Idle, Walk, Held, Air, Settle, Fall, Run, Hop, Desk, Return,
                ToWindow, WindowHop, Doze, WindowDown, FromWindow }
    Mode mode;
    // Clip durations are authored in motion seconds. Only the pet advances
    // at this rate. Keep input, voice, UI, sound stamps and ballistics on
    // the original frame clock, including the instant a throw touches down.
    internal const float MotionRate=.87f;
    float age,lost,throwTime,moveTime,global,hopHeight;
    float MotionClock=>global*MotionRate;
    float MotionSince(float when)=>(global-when)*MotionRate;
    float ReactionAge=>MotionSince(started);
    Vector3 pos=Home,origin,destination,velocity;
    Quaternion facing=Face,initial;
    int owner=-1;
    Vector3 grip,last;
    const float Gravity=9.81f;
    bool hardLanding,interrupted;
    bool check,command,acknowledged,heardCrash;
    string previous="";
    AudioSource sound;
    readonly Dictionary<string,AudioClip> sounds=new Dictionary<string,AudioClip>();
    StudyVoice voice;
    WhaleHands hands;
    Transform root,fringe,tail,tailTip;
    Transform[] upper=new Transform[2],lower=new Transform[2],thigh=new Transform[2],shin=new Transform[2];
    float curtain;
    bool Flag(string name)=>Array.IndexOf(Environment.GetCommandLineArgs(),name)>=0;
    void Start(){
        Application.runInBackground=true;Application.targetFrameRate=120;
        QualitySettings.vSyncCount=0;QualitySettings.maxQueuedFrames=1;
        // The source distribution does not include the scene or rig.
        if (!cam || !rig || !rig.head || !rig.chest || !rig.transform.Find("Root") || !Resources.Load<TextAsset>("WhaleStudy/SeaLetters")) {
            Debug.LogError("WhaleStudy requires a replacement rig and scene resources. Use StudyHandPreview for an empty scene.",this);
            enabled=false;
            return;
        }
        check=false;
        classicFaces=Flag("-classicFaces");
        if(!Application.isEditor&&!check){
            string[] args=Environment.GetCommandLineArgs();
            int index=Array.IndexOf(args,"-screen-fullscreen");
            if(index<0||index+1>=args.Length||args[index+1]!="0")SetDisplay(true);
        }
        voice=gameObject.AddComponent<StudyVoice>();sound=gameObject.AddComponent<AudioSource>();
        sound.spatialBlend=0;sound.playOnAwake=false;
        foreach(string n in new[]{"lift","ok","dizzy","done","hello","want","curious"})
            sounds[n]=Resources.Load<AudioClip>("WhaleVoice/"+n);
        root=rig.transform.Find("Root");
        fringe=rig.head.Find("Fringe");tail=root.Find("Tail.1");tailTip=tail.Find("Tail.2/Tail.3/Fluke");
        tailRest=tail.localPosition;
        temple=rig.head.Find("TempleLocks");templeRest=temple.localPosition;
        locks=rig.head.Find("Locks");locksRest=locks.localPosition;
        for(int i=0;i<2;i++){
            string suffix=i==0?".L":".R";
            upper[i]=rig.chest.Find("Upper"+suffix);lower[i]=upper[i].Find("Lower"+suffix);
            mitts[i]=lower[i].Find("Hand"+suffix);
            thigh[i]=root.Find("Thigh"+suffix);shin[i]=thigh[i].Find("Shin"+suffix);
        }
        voice.Settings.Changed+=ForgetDialogue;
        LoadHandFeel();
        InitStudySound();
        InitRoomLife();
        InitMotion();
        StudyPolish.Apply(cam,rig);
        View();Step(0);InitPlay();
        if(Flag("-whaleHands"))Connect();
        if(Flag("-whaleChatSettings"))ConfigureChat();
        Say("hello",.66f);
    }
    // Tame the uneven peaks of the older reaction clips before the player fader.
    static float ReactionGain(string clip)=>clip switch{
        "hello"=>.35f,"done"=>.46f,"ok"=>.39f,"lift"=>.55f,
        "want"=>.59f,"curious"=>.64f,"dizzy"=>.58f,_=>.58f
    };
    float lastCall=-10;
    string lastSpoken;
    void Say(string clip,float v=.8f){
        if(Level(AudioBus.Whale)<=0||!sounds[clip]||utterance&&sound.clip==utterance&&sound.isPlaying)return;
        if(global-lastCall<(lastSpoken==clip?1.2f:.39f))return;
        lastSpoken=clip;lastCall=global;
        sound.Stop();sound.clip=sounds[clip];sound.pitch=.95f;
        SetWhaleVolume(v*ReactionGain(clip));sound.Play();
        if(StudyAudioPreview)Debug.Log($"STUDY_AUDIO t={global:F4} clip={clip} volume={sound.volume:F4} pan=0 pitch={sound.pitch:F3}");
    }
    void Connect(){
        if(!hands)hands=gameObject.AddComponent<WhaleHands>();
        hands.Connect(cam);
        ApplyHandFeel();
    }
    void Enter(Mode m){makingSpace=false;mode=m;age=0;origin=pos;initial=facing;}
    float Unit=>cam.pixelHeight/(2*Mathf.Max(.01f,cam.WorldToScreenPoint(PetHead).z)*Mathf.Tan(cam.fieldOfView*.5f*Mathf.Deg2Rad));
    Vector2 ScreenPoint(Vector3 p)=>cam.WorldToScreenPoint(p);
    bool RayNear(Vector2 p,Vector3 center,float radius){
        Ray ray=cam.ScreenPointToRay(p);
        float t=Vector3.Dot(ray.direction,center-ray.origin);
        return t>0 && (ray.GetPoint(t)-center).sqrMagnitude<radius*radius;
    }
    bool Hits(Vector2 p)=>RayNear(p,PetHead,.053f)||RayNear(p,PetChest,.038f);
    bool NearBody(Vector3 p)=>Vector3.Distance(p,PetHead)<.058f||Vector3.Distance(p,PetChest)<.041f;
    Vector3 ScreenPlane(Vector2 p,Vector3 center)=>cam.ScreenToWorldPoint(new Vector3(p.x,p.y,cam.WorldToScreenPoint(center).z));
    void Pick(Vector2 p,int id){
        if(Hits(p))Lift(ScreenPlane(p,PetHead),id);
    }
    void Lift(Vector3 point,int id){
        if(!CanPlay||Occupied||owner>=0||RiceBusy||!NearBody(point))return;
        owner=id;grip=last=point;lost=0;interrupted=false;velocity=Vector3.zero;
        if(id<2)paws[id].held="pet";
        windowShopping=false;roamWait=20;reaction=null;
        BeginCarry(point);
        Enter(Mode.Held);StopChatter();sound.Stop();
        if(recordSource)recordSource.volume=0;
        if(!check&&voice.CanListen&&PrepareStudyMicrophone())voice.Begin();
        if(!voice.Recording)Say("lift");
    }
    void Drag(Vector2 p,float dt)=>Carry(ScreenPlane(p,grip)+cam.transform.forward*mouseDepth,dt);
    void Carry(Vector3 point,float dt){
        var d=point-grip;
        pos=OpenFloor(origin+d);
        facing=Quaternion.Slerp(initial,Face,Ease(age/.22f));
        pos.y=Mathf.Max(pos.y,origin.y+Mathf.Min(.44f,d.y+.004f*Ease(age/.16f)*(1-Ease(d.y/.026f))));
        var speed=(point-last)/Mathf.Max(.003f,dt);
        velocity=Vector3.Lerp(velocity,Vector3.ClampMagnitude(speed,.68f),1-Mathf.Exp(-dt*24));
        last=point;
    }
    void FollowLift(StudyPaw paw,float dt){
        // Let a returning, visibly open hand finish the existing release
        // test before moving the grip to the new location.
        if(!paw.tracked||lost>0&&hands&&hands.Opening(paw.side)){
            lost+=dt;
            // Stop and discard audio on the same short timeout used before.
            // A visible hand may support her, never start or submit a task.
            if(lost>.26f&&!interrupted){
                interrupted=true;
                voice.End(false);velocity=Vector3.zero;
                voice.Message("手暂时离开了，已取消收音",2);
            }
            if(lost>=WhaleHands.Stay)DropIt(true);
            return;
        }
        if(!paw.closed){DropIt(interrupted&&lost>0);return;}
        FollowTrackedGrip(paw.pinch,dt);
    }
    void DropIt(bool cancel){
        if(owner<0)return;
        if(owner<2)paws[owner].held=null;
        mouseDepth=0;owner=-1;voice.End(!cancel&&!interrupted);
        if(cancel){velocity=Vector3.zero;voice.Message("已取消收音");}
        CaptureCarry();
        // A high lift followed by a gentle set-down is still a gentle set-down.
        float height=Mathf.Max(0,pos.y-FloorHeight(pos));
        // Subtracting the rug height can put an exact boundary a float ulp below it.
        hardLanding=!cancel&&height+.000001f>=DizzyHeight;
        heardCrash=false;
        velocity.y=Mathf.Clamp(velocity.y,-.65f,.32f);
        if(height<.002f&&velocity.y<.045f){
            throwTime=0;pos.y=FloorHeight(pos);Enter(Mode.Settle);return;
        }
        throwTime=TimeToFloor(height,velocity.y);
        // Account for a throw that crosses the slightly raised rug edge.
        throwTime=TimeToFloor(Mathf.Max(0,pos.y-FloorHeight(OpenFloor(pos+velocity*throwTime))),velocity.y);
        Enter(Mode.Air);
    }
    static float TimeToFloor(float height,float vy)=>
        Mathf.Max(.001f,(vy+Mathf.Sqrt(vy*vy+2*Gravity*height))/Gravity);
    void OnApplicationFocus(bool focused){
        if(!focused&&!check){
            StopChatter();FinishTuning();DropIt(true);foreach(var paw in paws)paw.Lose();
        }
    }
    void LateUpdate(){
        if(check)return;
        float dt=Mathf.Min(Time.unscaledDeltaTime,.055f);
        if(EditingCard||Time.frameCount<=chatModalFrame){return;}
        TickTransit(dt);View(dt);InputStep(dt);
        if(EditingCard)return;
        Step(dt);FrameHands(dt);
    }
    float zoom=1;
    Coroutine changeDisplay;
    void SetDisplay(bool fullscreen){
        var current=Screen.mainWindowDisplayInfo;
        int width=current.width>0?current.width:Display.main.systemWidth;
        int height=current.height>0?current.height:Display.main.systemHeight;
        var mode=fullscreen?FullScreenMode.FullScreenWindow:FullScreenMode.Windowed;
        if(!fullscreen){
            float fit=Mathf.Min(1f,Mathf.Min(width*.92f/1440,height*.88f/900));
            width=Mathf.RoundToInt(1440*fit);height=Mathf.RoundToInt(900*fit);
        }
        if(changeDisplay!=null)StopCoroutine(changeDisplay);
        changeDisplay=StartCoroutine(ApplyDisplay(width,height,mode));
    }
    IEnumerator ApplyDisplay(int width,int height,FullScreenMode mode){
        // The native window can take another frame to resize after switching styles.
        Screen.SetResolution(width,height,mode);
        for(int i=0;i<4;i++)yield return null;
        if(Screen.width!=width||Screen.height!=height||Screen.fullScreenMode!=mode){
            Screen.SetResolution(width,height,mode);
            for(int i=0;i<4;i++)yield return null;
        }
        var pipeline=UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
        Debug.Log($"STUDY_RESOLUTION {Screen.fullScreenMode} output={Screen.width}x{Screen.height} camera={cam.scaledPixelWidth}x{cam.scaledPixelHeight} renderScale={pipeline?.renderScale} msaa={pipeline?.msaaSampleCount}");
        changeDisplay=null;
    }
    readonly bool[] panelGrip=new bool[2];
    void InputStep(float dt){
        var k=Keyboard.current;var m=Mouse.current;
        ResetItems=false;
        if(InTransit){
            if(hands)hands.Tick(dt);
            TrackStudyPanel(dt);
            return;
        }
        if(k!=null&&!EditingCard){
            if(k.f6Key.wasPressedThisFrame&&owner<0&&!Occupied&&!voice.Busy&&!command&&!RiceBusy){
                ConfigureChat();return;
            }
            if(!Application.isEditor&&k.f11Key.wasPressedThisFrame)SetDisplay(!Screen.fullScreen);
            if(k.escapeKey.wasPressedThisFrame){
                if(owner>=0)DropIt(true);
                else if(drawerOpen)CloseDrawers();
                else if(panel||typing||help)panel=typing=help=false;
                else if(voice.Busy||command){voice.Message("等我一小会儿……",1.8f);}
                else if(BubbleVisible) DismissBubble();
                else if(AtWindow)WakeAtWindow();
                else Application.Quit();
            }
            if(!typing&&owner<0){
                if(k.tabKey.wasPressedThisFrame&&!Occupied){CloseDrawers();panel=!panel;help=false;}
                if(k.f1Key.wasPressedThisFrame&&!Occupied){CloseDrawers();help=!help;panel=false;}
                if(k.f3Key.wasPressedThisFrame&&!Occupied&&!panel&&!RiceBusy){
                    CloseDrawers();help=!(help&&guidePage==3);guidePage=3;
                }
                if(k.hKey.wasPressedThisFrame&&!hands)Connect();
                if(k.tKey.wasPressedThisFrame&&!Occupied&&!RiceBusy&&!panel&&!voice.Busy&&!command&&(mode==Mode.Idle||mode==Mode.Walk)){StartChat();}
                if(!panel){
                    if(!help&&!drawerOpen){
                        if(k.jKey.wasPressedThisFrame){ToggleTrain();if(InTransit)return;}
                        if(k.gKey.wasPressedThisFrame)SwitchRecord();
                        if(k.nKey.wasPressedThisFrame)ToggleWindow();
                    }
                    if(k.f2Key.wasPressedThisFrame){zoom=zoom>1.35f?1f:1.54f;tilt=orbit=0;}
                    if(k.f4Key.wasPressedThisFrame){
                        classicFaces=!classicFaces;
                        Hint(classicFaces?"原版表情":"天然呆表情",2.1f);
                    }
                    if(k.rKey.wasPressedThisFrame&&!command&&!voice.Busy){
                        CloseDrawers();help=false;
                        ResetRoomLife();
                        pos=Home;facing=Face;zoom=1;orbit=tilt=0;windowShopping=false;roamWait=20;
                        reaction=null;Enter(Mode.Idle);ResetItems=true;
                    }
                    if(hands&&!Occupied&&!command&&!voice.Busy){
                        bool more=k.equalsKey.wasPressedThisFrame||k.numpadPlusKey.wasPressedThisFrame;
                        bool less=k.minusKey.wasPressedThisFrame||k.numpadMinusKey.wasPressedThisFrame;
                        if(more||less){
                            CloseDrawers();help=false;
                            foreach(var p in paws)p.Lose();
                            Hint(NudgeHandFeel(more?5:-5),2);
                        }
                    }
                    if(k.cKey.wasPressedThisFrame&&!Occupied&&!command&&!voice.Busy){
                        CloseDrawers();help=false;
                        if(hands){
                            foreach(var p in paws)p.Lose();
                            if(k.shiftKey.isPressed)ChooseHandFeel(1);
                            Hint(hands.Calibrate(k.shiftKey.isPressed),3);
                        }
                        else Hint("手追未连接");
                    }
                    if(k.digit9Key.wasPressedThisFrame){CloseDrawers();help=false;OrderRice();}
                    if(k.bKey.wasPressedThisFrame){CloseDrawers();help=false;ShowTray(!food.TrayOpen);}
                    foreach(int i in KitOrder)if(k[(Key)((int)Key.Digit1+i)].wasPressedThisFrame){
                        CloseDrawers();help=false;SelectPlay(kit==i?-1:i);
                    }
                }
            }
        }
        if(tuningRow>=0&&(!help||guidePage!=3||!Application.isFocused||m==null||(!m.leftButton.isPressed&&!m.leftButton.wasReleasedThisFrame)))
            FinishTuning();
        if(hands){
            bool sampling=hands.Calibrating;
            hands.Tick(dt);
            if(sampling&&!hands.Calibrating)Hint(hands.ReadResult(),3);
        }
        TrackStudyPanel(dt);
        if(InTransit)return;
        bool usingMouse=!hands||(!hands.Visible(0)&&!hands.Visible(1)&&owner<0&&!Occupied)||owner==2||
                         (paws[0].mouse&&paws[0].held!=null);
        bool blocked=false;
        if(m!=null){
            pointer=m.position.ReadValue();
            blocked=drawerOpen||help||OverStudyUI(pointer);
            if(owner<0&&!Occupied&&!panel&&!typing&&!blocked){
                zoom=Mathf.Clamp(zoom-m.scroll.ReadValue().y*.00047f,.405f,1.75f);
                if(m.rightButton.isPressed){
                    orbit=Mathf.Clamp(orbit+m.delta.ReadValue().x*.115f,-17f,26f);
                    tilt=Mathf.Clamp(tilt-m.delta.ReadValue().y*.088f,-11f,20f);
                }
            }
            if(!blocked&&!typing&&!panel&&m.leftButton.wasPressedThisFrame&&!Occupied&&owner<0){
                if(MouseOnBasin()||kit==4&&evening&&!evening.Locked&&MouseNear(evening.Ball,.031f)){usingMouse=true;}
                else if(Hits(pointer)){
                    if(AtWindow)WakeAtWindow();else Pick(pointer,2);
                }else if(IsScreen(pointer)){panel=true;help=false;}
                else if(UseFurniture(pointer))blocked=true;
            }
            if(owner==2){
                ShiftDepth(dt);Drag(pointer,dt);
                if(!m.leftButton.isPressed)DropIt(false);
            }
        }
        for(int i=0;i<2;i++){
            var paw=paws[i];
            if(usingMouse&&i==0&&m!=null&&(!blocked||paw.held!=null)&&!typing&&!panel&&owner!=2&&!m.rightButton.isPressed&&Application.isFocused)
                ReadMouse(paw,dt);
            else if(hands&&!usingMouse&&Application.isFocused)hands.Read(paw,dt);
            else paw.Lose();
            if(PanelHandBusy(i))paw.Lose();
            bool menu=panel||typing||drawerOpen||help||hands&&hands.Calibrating;
            if(panel&&!EditingCard&&paw.tracked&&!paw.mouse&&paw.closed&&!panelGrip[i])panel=false;
            if(paw.tracked)panelGrip[i]=paw.closed;
            if(menu)paw.Lose();
            if(paw.tracked&&!paw.mouse&&paw.pressed&&owner<0&&!Occupied&&!panel){
                var local=display.InverseTransformPoint(paw.pinch);
                if(Mathf.Abs(local.z)<.03f&&Mathf.Abs(local.x)<.54f&&Mathf.Abs(local.y)<.56f){
                    panel=true;paw.Lose();
                }
            }
            if(owner==i)FollowLift(paw,dt);
            if(paw.tracked&&!paw.mouse&&!menu&&owner<0&&!Occupied){
                if(UseFurniture(paw,dt))paw.Consume();
            }else deckTouch[i]=DeckTouch.Clear;
            Shadow(paw);
        }
        UpdatePlay(dt);
    }
    bool IsScreen(Vector2 p){
        var ray=cam.ScreenPointToRay(p);
        if(!new Plane(display.forward,display.position).Raycast(ray,out float distance))return false;
        var local=display.InverseTransformPoint(ray.GetPoint(distance));
        return Mathf.Abs(local.x)<.54f&&Mathf.Abs(local.y)<.56f;
    }
    float HoldFrame(float t)=>t<.70f?24+t*60:66+Mathf.Repeat(t*60-42,120);
    static float Ease(float f)=>Mathf.SmoothStep(0,1,Mathf.Clamp01(f));
    void StartRun(bool home=false){
        Enter(home?Mode.Return:Mode.Run);destination=home?Home:StepPoint;
        moveTime=Mathf.Max(.37f,Vector3.Distance(pos,destination)/.157f);
    }
    void Brain(){
        var state=voice.State;
        if(voice.Busy||voice.Recording)DismissBubble();
        if(previous!=state){
            previous=state;
            if(state=="pending"){
                command=true;acknowledged=false;deskCue=null;deskReturn=-10;AcknowledgeSearch();
            }
            if(state=="done"||state=="error")waitingReply=voice.job;
            if(state=="thinking"||state=="recognizing"){deskCue=null;deskReturn=-10;}
            if(state=="empty"&&mode==Mode.Idle)Say("curious",.44f);
        }
        if(command&&(mode==Mode.Idle||mode==Mode.Walk)&&state=="pending")StartRun();
        if(waitingReply!=null&&!command&&mode==Mode.Idle&&!voice.Busy){
            if(waitingReply==voice.job)DeskReport(voice.State=="done");
            waitingReply=null;
        }
    }
    void Step(float dt){
        Brain();
        float motionDt=dt*MotionRate;
        age+=mode==Mode.Air?dt:motionDt;
        global+=dt;
        tail.localPosition=tailRest;
        seatContact=0;
        temple.localPosition=templeRest;
        locks.localPosition=locksRest;
        for(int i=0;i<2;i++)upper[i].localPosition=socketRest[i];
        if(passStep!=BallStep.None||kit==4)MoveForBall(motionDt);
        rig.transform.localScale=Vector3.one;
        rig.transform.SetPositionAndRotation(pos,facing);
        switch(mode){
            case Mode.ToWindow:case Mode.WindowHop:case Mode.Doze:
            case Mode.WindowDown:case Mode.FromWindow:
                StepWindow(motionDt);break;
            case Mode.Walk:
                bool aside=makingSpace;
                Wander(motionDt);
                if(aside&&mode==Mode.Idle)FinishSpace();
                break;
            case Mode.Idle:
                if(!PlayingBall&&(typing||voice.Busy||HomeReport)&&!command&&!Occupied&&!RiceBusy){
                    windowShopping=false;
                    facing=Quaternion.Slerp(facing,Face,1-Mathf.Exp(-motionDt*6.25f));
                    rig.transform.rotation=facing;
                }else if(!PlayingBall&&!voice.Busy&&!SeveralPages)Rest(motionDt);
                rig.Sample(Drop,0);
                float beat=Mathf.Sin(MotionClock*2.55f);
                rig.head.localRotation*=Quaternion.Euler(11f+2.5f*beat,5*Mathf.Sin(MotionClock*1.23f),-3*Mathf.Sin(MotionClock*1.6f));
                RestTake(motionDt);
                Mood(Mathf.Repeat(MotionClock,4.36f)>4.22f?9:age<1.3f&&voice.State=="done"?1:0);
                break;
            case Mode.Held:
                HeldPose(dt,motionDt);
                break;
            case Mode.Air:
                float t=Mathf.Min(age,throwTime);
                pos=OpenFloor(origin+velocity*t);
                pos.y=Mathf.Max(pos.y,origin.y+velocity.y*t-.5f*Gravity*t*t);
                rig.transform.position=pos;
                // Only the remainder of a crossing frame belongs to recovery.
                float after=age-throwTime;
                if(after>0)after*=MotionRate;
                LandingPose(t+Mathf.Max(0,after),after,hardLanding);
                if(age>=throwTime){
                    pos.y=FloorHeight(pos);
                    Enter(hardLanding?Mode.Fall:Mode.Settle);
                    age=after;
                }
                break;
            case Mode.Settle:
                LandingPose(age+throwTime,age,false);
                if(age>=.20f)Enter(Mode.Idle);
                break;
            case Mode.Fall:
                if(command&&age>.40f)age+=motionDt*.82f;
                if(age>.275f&&!heardCrash){if(!command&&!voice.Busy)Say("dizzy",.61f);heardCrash=true;}
                LandingPose(age+throwTime,age,true);
                if(age>=Recovery){roamWait=17;Enter(Mode.Idle);if(!command){Remember("fall");Share("fall");}}
                break;
            case Mode.Run:case Mode.Return:
                float prog=Mathf.Clamp01(age/moveTime);
                var dir=destination-origin;dir.y=0;
                Quaternion travel=dir.sqrMagnitude>1e-7f?Quaternion.LookRotation(-dir):Face;
                facing=Quaternion.Slerp(initial,travel,Ease(age/.185f));
                if(mode==Mode.Return)facing=Quaternion.Slerp(facing,Face,Ease((prog-.75f)*4));
                pos=Vector3.Lerp(origin,destination,prog);pos.y=FloorHeight(pos);
                rig.transform.SetPositionAndRotation(pos,facing);
                rig.Sample(Sprint,Mathf.Repeat(age*1.27f,rig.clips[Sprint].length));
                if(prog>=1){
                    if(mode==Mode.Run)Enter(Mode.Hop);
                    else{command=false;facing=Face;roamWait=19;Enter(Mode.Idle);deskReturn=global;spaceQueued=deskCue=="space";}
                }
                break;
            case Mode.Hop:
                Hop();break;
            case Mode.Desk:
                if(!acknowledged&&voice.State=="pending"){Share("desk");voice.AtDesk();acknowledged=true;}
                bool working=voice.State=="working";
                if(!voice.Busy){
                    facing=Quaternion.Slerp(Desk,Face,.78f*Ease(curtain/.49f));
                    rig.transform.rotation=facing;
                }
                Sit(1,working);
                if(voice.Busy)curtain=0;
                else if((curtain+=motionDt)>1.42f){Enter(Mode.Hop);hopHeight=1;}
                break;
        }
        Act(motionDt);
        Repertoire(motionDt);
        TicketPose(motionDt);
        TickRail(dt);
        TickStudySound(dt);
        TickRoomLife(dt);
        DeskPerformance();
        if(passStep!=BallStep.None)BallAction();
        RicePose(motionDt);
        if(kit==2&&garden&&garden.OnHair)garden.AlignCrown();
        UpdateFace(motionDt);
        if(food)food.AlignBite();
        PlaceRice(dt);
        if(kit==5&&stars)stars.AlignSip(dt);
        Vector3 mid=(rig.footA.position+rig.footB.position)*.5f;
        Shader.SetGlobalVector("_WhaleFeet",mid);
        StudyPolish.ShoeShadows(rig);
        var tailBase=tail.TransformPoint(0,-.015f,.008f);
        Shader.SetGlobalVector("_StudyTailSeat",new Vector4(tailBase.x,tailBase.y,tailBase.z,seatContact));
        Shader.SetGlobalVector("_WhaleBody",rig.chest.position);
        Shader.SetGlobalVector("_WhaleHead",rig.head.TransformPoint(0,.033f,0));
        int screen=voice.State=="working"?1:voice.State=="error"?3:
            voice.State=="done"?2:0;
        int type=0;
        Shader.SetGlobalVector("_WorkMode",new Vector4(screen,type,screen==1?age:global-reportedAt,0));
    }
    void Hop(){
        bool leaving=hopHeight>0;
        float s=Mathf.Clamp01(age/.465f);
        var dest=leaving?StepPoint:Seat;
        pos=Vector3.Lerp(origin,dest,Ease(s))+Vector3.up*(.048f*4*s*(1-s));
        facing=Quaternion.Slerp(initial,leaving?Face:Desk,Ease(s));
        rig.transform.SetPositionAndRotation(pos,facing);
        Sit(leaving?1-Ease(s*1.6f):Ease((s-.28f)*1.47f),false);
        fringe.localRotation*=Quaternion.Euler(Mathf.Sin(s*6)*25,0,0);
        if(s==1){
            if(leaving){hopHeight=0;StartRun(true);}
            else{curtain=0;Enter(Mode.Desk);}
        }
    }
    void Mood(int value){rig.expression=value;rig.Paint();}
    void Sit(float blend,bool working){
        rig.Sample(Drop,0);
        float bob=Mathf.Sin(MotionClock*5);float pulse=working?Mathf.Sin(age*19):0;
        root.localPosition+=Vector3.up*(.0013f*bob*blend);
        rig.head.localRotation*=Quaternion.Euler(blend*(-6+2*bob),6*Mathf.Sin(MotionClock*2),-2*bob);
        if(mode==Mode.Desk&&!voice.Busy)rig.head.localRotation*=Quaternion.Euler(22*Ease(curtain/.38f),28*Ease(curtain/.42f),-8*Ease(curtain/.34f));
        tail.localRotation*=Quaternion.Euler(-11*blend,13*Mathf.Sin(MotionClock*3),0);
        tailTip.localRotation*=Quaternion.Euler(12*bob,0,0);
        for(int i=0;i<2;i++){
            float sign=i==0?1:-1;
            float reach=blend*(mode==Mode.Desk&&!voice.Busy?1-Ease(curtain/.27f):1);
            thigh[i].localRotation*=Quaternion.Euler((79+4*sign*bob)*blend,0,0);
            shin[i].localRotation*=Quaternion.Euler((-63+10*sign*bob)*blend,0,0);
            upper[i].localRotation*=Quaternion.Euler(reach*(96+sign*6*pulse),sign*reach*22,0);
            lower[i].localRotation*=Quaternion.Euler(reach*(11+sign*10*pulse),0,0);
        }
        SeatTake(blend,working);
        TypeAtDesk(working);
        Mood(working?0:voice.State=="done"?1:2);
    }
 }
}
