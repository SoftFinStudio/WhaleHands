// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;

namespace ArPet.Whale {
 public sealed partial class WhaleStudy {
    [HideInInspector] public Transform studyRoom,railCar;
    [HideInInspector] public Transform studyMonitor,railMonitor;
    public bool OnTrain {get; private set;}
    bool InTransit=>passageTime>=0;
    float RailMotion {get;set;}
    float passageTime=-1,segmentTime,railMetres;
    int station,completedLegs;
    bool boarded;
    StudyScenery vista;
    const float BoardAt=.48f,Transition=1.1f;
    const float RailPeriod=51f;
    const float RailSpeed=.246f;
    // SmoothStep integrated over 4.5 s of acceleration, 33.5 s at
    // track speed and 5 s of braking. Stop at the same point at any FPS.
    internal const float LegMetres=RailSpeed*38.25f;
    static float RailDistance(float seconds){
        static float Pull(float t,float span){
            float u=Mathf.Clamp01(t/span);return span*u*u*u*(1-.5f*u);
        }
        if(seconds<4.5f)return RailSpeed*Pull(seconds,4.5f);
        if(seconds<38)return RailSpeed*(seconds-2.25f);
        return LegMetres-RailSpeed*Pull(43-seconds,5);
    }
    static readonly string[] RailStops={"灯塔湾","风车岭","星灯港"};
    readonly Transform[] straps=new Transform[3];
    static readonly Vector3 StrapBase=new Vector3(-.0921f,.2828f,.2668f);
    void ToggleTrain(){
        if(InTransit)return;
        if(!railCar||!railMonitor){Hint("列车还在准备中");return;}
        if(AtWindow){WakeAtWindow();return;}
        if(!RoomAvailable||!CanPlay){
            Hint("忙碌中",1.6f);return;
        }
        // Start the curtain before changing any transforms. Never throw a
        // held object away or interrupt a queued voice task during boarding.
        passageTime=0;boarded=false;
        foreach(var hand in paws){hand.Lose();Shadow(hand);}
        invitationTime=0;
        nearHand=null;
        if(mode==Mode.Walk)Enter(Mode.Idle);
        roamWait=20;
    }

    void TickTransit(float dt){
        if(!InTransit)return;
        passageTime+=dt;
        if(passageTime>=BoardAt&&!boarded){
            if(command||voice.Busy||Occupied||owner>=0){passageTime=-1;return;}
            boarded=true;
            SelectPlay(-1);ResetRoomLife();
            OnTrain=!OnTrain;
            studyRoom.gameObject.SetActive(!OnTrain);
            railCar.gameObject.SetActive(OnTrain);
            if(OnTrain&&!straps[0])for(int i=0;i<straps.Length;i++)
                straps[i]=railCar.Find("Swing loop "+(i+1));
            if(OnTrain&&!vista){
                vista=railCar.gameObject.AddComponent<StudyScenery>();
                vista.Make();
            }
            display=OnTrain?railMonitor:studyMonitor;
            BindDeck(OnTrain?railCar:studyRoom);
            reaction=null;gaze=Vector3.zero;
            approaching=windowShopping=false;
            pos=Home;facing=Face;Enter(Mode.Idle);
            way=0;roamWait=18;
            windowBlend=0;orbit=tilt=0;zoom=1;
            segmentTime=railMetres=RailMotion=0;station=completedLegs=0;saluted=false;
            View();TickRail(0);
        }
        if(passageTime>=Transition){
            passageTime=-1;
        }
    }

    void DrawTransit(){
        if(!InTransit)return;
        bool toTrain=boarded?OnTrain:!OnTrain;
        float dark=Ease(passageTime/.393f)*(1-Ease((passageTime-.654f)/.434f));
        Paint(new Rect(0,0,sw,sh),new Color(.058f,.10f,.174f,dark));
        float across=Ease(passageTime/Transition);
        float x=sw*.5f;
        float y=sh*.48f;
        var amber=new Color(1,.822f,.531f,dark);
        var quiet=new Color(.87f,.79f,.663f,.64f*dark);
        Paint(new Rect(x-160,y+35,320,2),quiet);
        for(int k=-1;k<=1;k++)Paint(new Rect(x+154*k-5,y+30,12,12),amber,6);
        Paint(new Rect(x+(across-.5f)*308-10,y+26,20,20),amber,10);
        TextAt(new Rect(x-245,y-35,490,54),toTrain?"黄 昏 列 车":"海 边 书 房",31,new Color(1,.964f,.867f,dark),true);
    }

    // The carriage never moves in hand space. Rail speed drives the layers
    // behind the glass, sound and the tension in the hanging straps.
    void TickRail(float dt){
        if(!OnTrain){
            RailMotion=0;Shader.SetGlobalVector("_StudyRail",Vector4.zero);
            return;
        }
        float last=segmentTime;
        if(!InTransit)segmentTime+=dt;
        if(last<43&&segmentTime>=43&&RoomAvailable&&mode==Mode.Idle&&kit<0&&
           voice.NoticeUntil<Time.unscaledTime)Hint("列车到站    ·    "+RailStops[station],3.6f);
        if(segmentTime>=RailPeriod){
            segmentTime-=RailPeriod;
            completedLegs++;
            station=(station+1)%RailStops.Length;
        }
        float depart=Ease(segmentTime/4.5f);
        float coast=1-Ease((segmentTime-38f)/5f);
        RailMotion=depart*coast;
        float distance=RailDistance(segmentTime);
        railMetres=completedLegs*LegMetres+distance;
        float stop=Ease((segmentTime-38.4f)/4.2f);
        // A small eccentric sway, plus inertia on departure and braking.
        // Straps return to vertical before each door opens.
        float accel=depart*(1-depart)-coast*(1-coast);
        for(int i=0;i<straps.Length;i++){
            float phase=i*.41f;
            float swing=RailMotion*(2.8f*Mathf.Sin(4.63f*global+phase)+
                .55f*Mathf.Sin(7.81f*global+phase*2.4f))-13*accel;
            RotatePart(straps[i],StrapBase+Vector3.right*(i*.0745f),Quaternion.AngleAxis(swing,Vector3.forward));
        }
        var route=new Vector4(railMetres,RailMotion,station,1);
        if(vista)vista.Ride(railMetres,distance,segmentTime,station,global,completedLegs!=0);
        Shader.SetGlobalVector("_StudyRail",route);
        float night=Ease((station*RailPeriod+segmentTime-8)/126f);
        if(station==0&&completedLegs>0)night=Mathf.Max(night,1-Ease((segmentTime-4)/23f));
        Shader.SetGlobalVector("_RailStop",new Vector4(segmentTime,stop,global,night));
    }
 }
}
