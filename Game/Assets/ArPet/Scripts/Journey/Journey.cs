// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using static ArPet.DeskArt;

namespace ArPet {
internal sealed partial class Journey {
    readonly StarDesk desk;
    readonly bool testing;
    internal int Page {get;private set;}
    internal int Count {get;private set;}=3;
    Transform root;
    readonly List<Toy> items=new();
    readonly List<UnityEngine.Object> owned=new();
    internal Journey(StarDesk stage,bool check){desk=stage;testing=check;}
    const string SaveKey="WhaleHands.Source.WindowDay.Chapter";
    float elapsed,delay,noticeTime;
    bool unlocked;
    string notice;
    Font font;
    readonly string[] names={"风过午后","玻璃花房","黄昏列车","灯下","在一起"};
    internal PlayHand[] Hands=>desk.Players;
    readonly bool summerSession=Application.dataPath.EndsWith("/Summer_Data")||Array.IndexOf(Environment.GetCommandLineArgs(),"-summer")>=0;
    internal void Begin(){
        desk.Cam.transform.position=desk.transform.position+V(0,315,-478);
        desk.Cam.transform.rotation=Quaternion.Euler(25.6f,0,0);
        font=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei","SimHei","Arial"},24);
        bool flowersFirst=Array.IndexOf(Environment.GetCommandLineArgs(),"-glasshouse")>=0;
        bool railFirst=Array.IndexOf(Environment.GetCommandLineArgs(),"-twilight")>=0;
        Load(railFirst?2:flowersFirst?1:testing||summerSession?0:Mathf.Clamp(PlayerPrefs.GetInt(SaveKey,0),0,4));
    }
    T Keep<T>(T item) where T:UnityEngine.Object{owned.Add(item);return item;}
    void Clear(){
        RestoreRefraction();
        foreach(var h in Hands)h?.Reset();
        if(root){
            root.gameObject.SetActive(false);
            foreach(var f in root.GetComponentsInChildren<MeshFilter>(true))
                if(f.sharedMesh&&f.sharedMesh.name!="Drop"&&!f.sharedMesh.name.StartsWith("House/"))UnityEngine.Object.Destroy(f.sharedMesh);
            foreach(var t in items)if(t&&t.Cols.Length>0)UnityEngine.Object.Destroy(t.Cols[0].sharedMaterial);
            UnityEngine.Object.Destroy(root.gameObject);
        }
        foreach(var o in owned)if(o)UnityEngine.Object.Destroy(o);
        owned.Clear();items.Clear();artParts.Clear();looseProps.Clear();propRoot=null;
    }
    internal void Dispose(){
        RestoreRefraction();
        Shader.SetGlobalFloat("_SummerHands",0);
        StopMic();Shader.SetGlobalVector("_TripLight",Vector4.zero);
        Shader.SetGlobalVector("_TripLamp",Vector4.zero);
        foreach(var mesh in apartment)UnityEngine.Object.Destroy(mesh);
        apartment.Clear();
        foreach(var mesh in windParts)UnityEngine.Object.Destroy(mesh);
        windParts.Clear();
        foreach(var mesh in greenhouse)UnityEngine.Object.Destroy(mesh);
        greenhouse.Clear();botanicalParts.Clear();
        foreach(var mesh in railArt)UnityEngine.Object.Destroy(mesh);
        railArt.Clear();
        if(font)UnityEngine.Object.Destroy(font);
    }
    internal void Load(int n){
        Clear();Page=n;elapsed=delay=noticeTime=0;unlocked=false;
        if(n!=1&&n!=2)StopMic();
        desk.Cam.transform.position=desk.transform.position+(Page==0?V(0,307,-507):Page==1?V(0,272,-495):Page==2?V(0,274,-490):V(0,315,-478));
        desk.Cam.transform.rotation=Quaternion.Euler(Page==0?22.5f:Page==1?19.6f:Page==2?15.5f:25.6f,0,0);
        root=Node(desk.transform,names[n]);
        if(RenderSettings.sun)RenderSettings.sun.transform.forward=
            (Page==0?new Vector3(.47f,-1,-1.18f):Page==1?new Vector3(-.605f,-1,-1.23f):Page==2?new Vector3(.48f,-.51f,-1):new Vector3(.72f,-1,-.62f)).normalized;
        BuildRoom();Soundscape();
        switch(n){
            case 0: BuildPuzzle();BuildBell();BuildToys();FurnishDesk();break;
            case 1: BuildGarden();break;
            case 2: BuildTrain();break;
            case 3: BuildLamp();break;
            case 4: BuildFriend();BuildBell();if(Now<7||Now>=18)BuildLamp();break;
        }
        desk.toys=items.ToArray();
        foreach(var c in root.GetComponentsInChildren<Collider>())c.contactOffset=.0005f;
        Physics.SyncTransforms();
        foreach(var prop in looseProps.Values)prop.Body.Sleep();
        LightRoom();
        if(!testing&&!summerSession&&(n==4||PlayerPrefs.GetInt(SaveKey,0)!=4)){
            PlayerPrefs.SetInt(SaveKey,n);PlayerPrefs.Save();
        }
    }
    internal void Reset()=>Load(Page);
    internal void Keys(Keyboard kb){
        for(int i=0;i<=4;i++)if(kb[(Key)((int)Key.Digit1+i)].wasPressedThisFrame){Load(i);return;}
        if(kb.nKey.wasPressedThisFrame||kb.rightArrowKey.wasPressedThisFrame)Load((Page+1)%5);
        if(kb.leftArrowKey.wasPressedThisFrame)Load((Page+4)%5);
        if(kb.tKey.wasPressedThisFrame&&Page==0)ToggleCount();
        if(Page<=2&&kb.f6Key.wasPressedThisFrame){
            SetLook((Look+1)%3);
            Tell(Look==0?"原色":Page==2?(Look==1?"晚霞":"流金"):Page==1?(Look==1?"林荫":"透光"):(Look==1?"旧课本":"夏日午睡"),1.5f);
        }
        if(kb.vKey.wasPressedThisFrame&&(Page==1||Page==2))ToggleMic();
    }
    internal void ToggleCount(){Count=7-Count;Load(0);}
    void Tell(string msg,float duration=2){notice=msg;noticeTime=duration;}
    void Finish(string msg){
        if(unlocked)return;
        unlocked=true;Tell(msg,4);DeskSound.PlayChime(1.28f);
    }
    internal bool Pickable(Toy t){
        if(!t||!t.gameObject.activeInHierarchy)return false;
        if(Page==0&&items.IndexOf(t)<Count)return FreeDisc(t);
        if(Page==1&&Flower(t) is Dandelion d)return d.picked||d.Ripe;
        return true;
    }
    Toy MakeToy(Transform tr,float mass,HoldStyle style=HoldStyle.Free){
        var t=tr.gameObject.AddComponent<Toy>();t.Init(false,mass,style);items.Add(t);return t;
    }
    internal void Fixed(float dt){
        foreach(var h in Hands)h.Step(dt);
        foreach(var t in items){
            if(t.AirTime>0)t.AirTime-=dt;
            if(t.Owner!=null||t.Body.isKinematic)continue;
            var p=t.Body.position-root.position;
            if(IsDeskProp(t)){RecoverProp(t,p);continue;}
            // A dangling end is not a loose toy. Never reset just one end
            // while swinging through the normal tabletop recovery bounds.
            if(IsCoil(t)){RecoverSpring(p);continue;}
            if(p.y<-.075f||(t.AirTime<=0&&(Mathf.Abs(p.x)>.344f||p.z<-.219f||p.z>.234f))){
                if(Page==0&&items.IndexOf(t)<Count){
                    // Off-desk recovery leaves the disk at the front, never on a peg.
                    t.Body.position=root.position+V((items.IndexOf(t)-1)*150,28,-115);
                    t.Body.linearVelocity=t.Body.angularVelocity=Vector3.zero;
                    Tell("盘子掉到桌外了，已放在桌前");
                }else if(Page==1&&Flower(t) is Dandelion d)PlantAgain(d);
                else t.HomeNow();
            }
        }
        switch(Page){
            case 0: PuzzleStep(dt);ToyStep(dt);break;
            case 1: GardenStep(dt);break;
            case 2: SlimeStep(dt);break;
            case 4: FriendStep(dt);break;
        }
    }
    internal void Frame(float dt){
        elapsed+=dt;noticeTime-=dt;
        if(Page==1||Page==2)ReadBreath(dt);
        if(Page==0||Page==4)BellStep(dt);
        if(Page==0)ToyFrame(dt);
        if(Page==1)GardenFrame(dt);
        if(Page==2)TrainFrame(dt);
        if(Page>=3&&cord)CordStep(dt);
        if(Page>=3&&bird)FriendFrame(dt);
        RoomFrame(dt);SoundFrame(dt);
    }
    string Help(){
        if(noticeTime>0)return notice;
        switch(Page){
            case 0:
                if(armToy.Owner!=null)return "对准风铃或书本，食指稍松再弯一下。摊开手放下玩具";
                if(solved)return "完成了。按 T 换盘数，或去花房";
                if(wrong)return "大盘不能压在小盘上，试着拿走上面的一盘";
                return elapsed<6?"伸手轻拨风铃，或捏起最上面的小盘":"把整摞移到右边。一次一盘，大盘不能压小盘";
            case 1:
                if(wand.Owner!=null)return wet<=0?"先把圆环蘸进右边的玻璃浅盆":!mic?"按 V 打开麦克风，稍等半秒再吹气":
                    Attached?(BubbleHeight>.26f?"快撑破了！轻晃泡泡棒放飞它":"慢吹还能更大，晃一下手或加一口气让它飘走"):
                    !WandReady?"把圆环举到身前，靠近嘴边":"缓缓吹大一颗，或用力吹出一串";
                if(can.Owner!=null||TapOn||Filling||Millilitres<1){
                    string level=$"水壶  {Mathf.RoundToInt(Millilitres)} / {Capacity:0} mL    ";
                    if(Filling)return level+(Millilitres>=Capacity?"接满了，拨白瓷扳手关水":"正在接水");
                    if(pouring)return level+"把水浇在花盆的土里";
                    if(TapOn)return level+"把壶口放在水流下，再拨一下扳手关水";
                    return level+(Millilitres<1?"轻碰左边的白瓷扳手，把壶口对准水龙头":"提起水壶，向右倾斜浇花");
                }
                if(CarryingFlower)return "轻轻来回摇动，或举到身前吹气。空格也能吹";
                if(ButterflyLanded)return "它停在食指上了，收起食指就会飞走";
                if(RipeCount>0)return "摘下蒲公英，吹一吹或摇一摇。只伸食指，等蝴蝶停落";
                return "提起左边的壶，向右倾斜，浇湿花土让蒲公英长出来";
            case 2:return stuck?"用指尖托住它，或捏住下缘揭下来":slime.Owner!=null?"把软泥扔到车窗上，也可以按上去再松手":
                CentreFog>70?"用指尖在雾气上写字，也可以拿软泥擦玻璃":"V 开麦哈气，或按住空格起雾。伸出食指在车窗上画画";
            case 3:return lightOn?"再拉一次熄灯，或进入陪伴":"捏住灯下的木珠，往下拉一下";
            default:return "把球轻推给它，或伸手摸摸它";
        }
    }
    GUIStyle text,small;
    internal void Gui(bool help){
        if(!root)return;
        var mat=GUI.matrix;
        float scale=Mathf.Clamp(Mathf.Min(Screen.height/850f,Screen.width/1260f),.55f,4);
        float w=Screen.width/scale,h=Screen.height/scale;
        GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
        if(text==null){
            text=new GUIStyle(GUI.skin.label){font=font,fontSize=19,alignment=TextAnchor.MiddleCenter};
            small=new GUIStyle(text){fontSize=16};
        }
        void Label(Rect r,string label,GUIStyle style){
            GUI.color=new Color(.02f,.05f,.10f,.83f);GUI.Label(new Rect(r.x+1,r.y+1,r.width,r.height),label,style);
            GUI.color=Color.white;GUI.Label(r,label,style);
        }
        bool Button(Rect r,string s,bool on=false){
            GUI.color=new Color(.055f,.12f,.16f,r.Contains(Event.current.mousePosition)?.92f:on?.81f:.59f);
            GUI.DrawTexture(r,Texture2D.whiteTexture);
            Label(r,s,small);return GUI.Button(r,"",GUIStyle.none);
        }
        if(Page<=2&&!help&&!desk.DebugHands&&
           !(Mouse.current!=null&&Mouse.current.position.ReadValue().y>Screen.height-96*scale)){
            if(noticeTime>0||(Page==2?elapsed<8:Page==0?(elapsed<7||wrong||armToy.Owner!=null):(elapsed<8||can.Owner!=null||TapOn||Filling||CarryingFlower||wand.Owner!=null||ButterflyLanded))){
                var hint=new Rect(w/2-252,h-59,504,35);
                GUI.color=new Color(.04f,.065f,.08f,.52f);
                GUI.DrawTexture(hint,Texture2D.whiteTexture);
                Label(hint,Page!=0||noticeTime>0||wrong||armToy.Owner!=null?Help():"伸手拨风铃，或捏住彩虹圈拉开       H  帮助     F6  色调",small);
            }
            GUI.color=Color.white;GUI.matrix=mat;return;
        }
        string time=Page==4?DateTime.Now.ToString("HH:mm"):TimeSpan.FromHours(Hour).ToString(@"hh\:mm");
        for(int i=0;i<5;i++)if(Button(new Rect(22+116*i,22,113,35),(Page==i?"· ":"")+names[i],i==Page))Load(i);
        GUI.color=new Color(.055f,.12f,.16f,.58f);GUI.DrawTexture(new Rect(602,22,77,35),Texture2D.whiteTexture);
        Label(new Rect(604,20,73,39),time,text);
        if(Button(new Rect(w-209,22,82,35),"R  复位"))Reset();
        if(Button(new Rect(w-123,22,100,35),Page==4?"重温旅程":"下一站  ›"))Load((Page+1)%5);
        if(Page==0&&Button(new Rect(22,62,144,32),Count==3?"T   换成四盘":"T   换成三盘"))ToggleCount();
        if((Page==1||Page==2)&&Button(new Rect(22,62,256,32),(mic?"V    麦克风开":"V    麦克风关")+(Page==1?"     吹泡泡":"     空格哈气"),mic))ToggleMic();
        if(Page==2&&Button(new Rect(283,62,128,32),"取回软泥"))RecoverSlime();
        if(!desk.DebugHands){
            var r=new Rect(w*.5f-258,h-68,516,40);
            GUI.color=new Color(.027f,.068f,.095f,.60f);GUI.DrawTexture(r,Texture2D.whiteTexture);
            Label(r,Help(),text);
            if(help||elapsed<6)Label(new Rect(w-207,h-68,184,42),"H  操作说明",small);
        }
        if(help){
            var r=new Rect(w/2-471,80,942,77);
            GUI.color=new Color(.04f,.08f,.13f,.91f);GUI.DrawTexture(r,Texture2D.whiteTexture);
            Label(r,"1 – 5  选场景      N  下一站      R  复位      T  盘数      V  麦克风      空格  蒲公英 / 哈气      Esc  退出\n靠近后两指捏住，松开即放下      F3  触点      F8  平移      M  静音      C  标定      F11  窗口",small);
        }
        if(help&&Page==0){
            var toys=new Rect(w/2-471,157,942,58);
            GUI.color=new Color(.035f,.065f,.085f,.82f);GUI.DrawTexture(toys,Texture2D.whiteTexture);
            Label(toys,"黄星提示抓取位置。提起彩虹圈一端，另一手张开包住下端再收紧，双手拉开。\n拿起伸缩拳头，食指稍松再弯一下，试试敲响风铃。汉诺塔从最上面一盘开始搬到右边。",small);
        }
        if(help&&Page==1){
            var t=new Rect(w/2-471,157,942,71);
            GUI.color=new Color(.035f,.065f,.085f,.82f);GUI.DrawTexture(t,Texture2D.whiteTexture);
            Label(t,"拨白瓷扳手接水。提壶向右倾斜浇花，摘下蒲公英，举到身前吹气，或来回摇一摇。\n按 V 开麦克风，蘸湿圆环。慢吹养大泡，晃手放飞，用力吹出一串。在花前只伸食指，稍停片刻，等蝴蝶落下。",small);
        }
        if(help&&Page==2){
            var t=new Rect(w/2-471,157,942,66);
            GUI.color=new Color(.035f,.065f,.085f,.82f);GUI.DrawTexture(t,Texture2D.whiteTexture);
            Label(t,"按 V 开麦，向玻璃哈气，或按住空格。把手伸到玻璃上，用指尖写字。\n捏起软泥贴上车窗或向前扔，试着托住下缘、揭下来。F6 切换暮色，N 去下一站。",small);
        }
        if(elapsed<.48f&&Page>0){
            GUI.color=new Color(.02f,.035f,.09f,1-Mathf.SmoothStep(0,1,elapsed/.48f));
            GUI.DrawTexture(new Rect(0,0,w,h),Texture2D.whiteTexture);
        }
        GUI.color=Color.white;GUI.matrix=mat;
    }
}
}
