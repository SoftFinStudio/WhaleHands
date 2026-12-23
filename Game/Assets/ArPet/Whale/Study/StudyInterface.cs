// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System.Collections.Generic;
using UnityEngine;

namespace ArPet.Whale {
 public sealed partial class WhaleStudy {
    bool panel, typing, focus;
    string draft = "", lastAnswer = "", lastQuery = "";
    Vector2 scroll;
    bool drawerOpen, bondCard, treatCard, soundCard, dismissing;
    float expandedAt, changedAt = -9, promotedAt = -9, shown;
    int lastScore = -1, lastStage = -1, change;
    Texture2D icons;
    Font letters;
    GUIStyle field;
    float ui, sw, sh;
    readonly Dictionary<int, GUIStyle> type = new();
    static readonly Color32 Ink = new(48,63,99,255), Blue = new(63,92,147,255), Dusk = new(87,101,128,255),
        Milk = new(255,250,237,255), Sand = new(255,232,185,255), Gold = new(236,175,99,255),
        Line = new(224,205,177,255), Petal = new(255,221,220,255), Berry = new(172,60,93,255),
        Sky = new(222,237,248,255), Mist = new(238,245,251,255), Tea = new(253,240,215,255),
        Mint = new(199,235,222,255), Pine = new(36,105,95,255);
    static readonly string[] playNames = {
        "泡泡与弹簧",null,"玻璃花房",null,"接皮球","星星套圈",null,"车票集章"
    };
    static readonly string[] nextNames = { "熟悉", "亲近", "信赖", "挚友" };
    static readonly int[] stageBegins = { 0, 15, 40, 65, 90 };

    // Logical coordinates for layout and touch targets, but native pixels for
    // glyph rasterization. A small window gives more space to each character.
    static float ScaleFor(float width, float height) {
        float design = Mathf.Lerp(774, 914, Mathf.InverseLerp(720, 1440, height));
        return Mathf.Max(.1f, Mathf.Min(height / design, width / 1056));
    }
    static float UiScale => ScaleFor(Screen.width, Screen.height);
    static Rect Badge => new Rect(20, 16, 185, 64);
    int VisibleKits => KitCount(OnTrain);
    // The six symbols use one surface. Keep the full height available for
    // the existing hand dwell, even where the painted icon is smaller.
    static Rect ToolAt(float w,int i) => new Rect(w-384+60*i,20,57,57);
    static Rect TravelTab(float w) => ToolAt(w,1);
    static Rect ToysTab(float w) => ToolAt(w,2);
    static Rect TreatsTab(float w) => ToolAt(w,3);
    static Rect SoundTab(float w) => ToolAt(w,4);
    static Rect GuideTab(float w) => ToolAt(w,5);
    static Rect Toolbar(float w) => new Rect(w-390,17,369,64);
    static bool InNavigation(Vector2 p, float width) => Badge.Contains(p)||Toolbar(width).Contains(p);
    void IconBed(Rect r,bool active) {
        if(Hot(r)||active)Paint(Shrink(r,3),Hot(r)?Sand:Sky,22);
    }
    void ChatIcon(Rect r) {
        float x=r.center.x-19,y=r.center.y-(Hot(r)?19:17);
        void Dot(float x0,float y0,float d,Color color)=>Paint(new Rect(x+x0,y+y0,d,d),color,d*.5f);
        Dot(5,21,14,Ink);
        Paint(new Rect(x,y,39,30),Ink,14);
        Dot(7.1f,23,9.4f,Color.white);
        Paint(new Rect(x+2.2f,y+2.2f,34.6f,25.6f),Color.white,12);
        Paint(new Rect(x+4,y+4,31,21),Sky,10);
        Dot(8.4f,12,5,Blue);Dot(17,12,5,Terracotta);Dot(25.6f,12,5,Blue);
    }
    bool OverStudyUI(Vector2 screenPixels) {
        if (dismissing) {
            // The press dismissing a popover cannot also grab a toy.
            dismissing = UnityEngine.InputSystem.Mouse.current?.leftButton.isPressed == true;
            if (dismissing) return true;
        }
        if (InTransit || EditingCard || typing || panel || help || drawerOpen) return true;
        float k = UiScale;
        var hit=new Vector2(screenPixels.x,Screen.height-screenPixels.y)/k;
        return InNavigation(hit, Screen.width/k) || (BubbleVisible&&bubbleHit.Contains(hit));
    }

    int DrawerId => bondCard ? 1 : treatCard ? 2 : soundCard ? 3 : 0;
    void CloseDrawers() {
        drawerOpen = bondCard = treatCard = soundCard = false;
        sliderIndex = -1;
    }
    void PreviewDrawer(int id) {
        drawerOpen = true;
        bondCard = id == 1;
        treatCard = id == 2;
        soundCard = id == 3;
        expandedAt = Time.unscaledTime - .25f;
    }
    void ToggleCard(int id) {
        if (drawerOpen && id == DrawerId) { CloseDrawers(); return; }
        if (owner >= 0 || Occupied) return;
        CloseDrawers(); PreviewDrawer(id);
        expandedAt = Time.unscaledTime;
    }
    void PrepareUI() {
        icons = new Texture2D(2, 2, TextureFormat.RGBA32, true);
        icons.LoadImage(Resources.Load<TextAsset>("WhaleStudy/SeaLetters").bytes, true);
        icons.wrapMode = TextureWrapMode.Clamp; icons.filterMode = FilterMode.Trilinear;
        letters = Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Arial"}, 32);
        field = new GUIStyle(GUI.skin.textField){ font=letters, alignment=TextAnchor.MiddleLeft };
        field.normal.background = field.hover.background = field.active.background = field.focused.background = null;
        field.normal.textColor = field.hover.textColor = field.active.textColor = field.focused.textColor = Ink;
    }
    void OnDestroy() {
        StopChatter();
        basin?.Dispose();
        SaveStudySound();
        if (icons) Destroy(icons);
        if (letters) Destroy(letters);
    }
    Rect Px(Rect r) => new Rect(Mathf.Round(r.x*ui), Mathf.Round(r.y*ui),
                                Mathf.Round(r.width*ui), Mathf.Round(r.height*ui));
    bool Hot(Rect r) => Px(r).Contains(Event.current.mousePosition) || HandHot(r);
    bool Hit(Rect r, UIKey key = UIKey.None, bool audible = true) {
        if (InTransit) return false;
        bool mouse = GUI.Button(Px(r), GUIContent.none, GUIStyle.none);
        bool hand = Gesture(r, key);
        if (!mouse && !hand) return false;
        if (audible) PanelSound(key == UIKey.Book || (int)key >= (int)UIKey.Chapter && (int)key < (int)UIKey.Volume);
        return true;
    }
    GUIStyle Letter(int size, bool bold = false) {
        int id = size + (bold ? 128 : 0);
        if (!type.TryGetValue(id, out var style)) {
            style = new GUIStyle(GUIStyle.none){ font=letters, fontStyle=bold?FontStyle.Bold:FontStyle.Normal,
                richText=false, clipping=TextClipping.Clip, alignment=TextAnchor.MiddleCenter };
            type.Add(id, style);
        }
        style.fontSize = Mathf.Max(1, Mathf.RoundToInt(size*ui));
        return style;
    }
    void TextAt(Rect r, string s, int size, Color color, bool bold = false, bool left = false) {
        var style = Letter(size, bold);
        style.normal.textColor = color;
        style.alignment = left ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
        GUI.Label(Px(r), s, style);
    }
    void Paint(Rect r, Color c, float round = 0) =>
        GUI.DrawTexture(Px(r), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, c, 0, ui*round);
    static Rect Shrink(Rect r, float t) => new Rect(r.x+t, r.y+t, r.width-2*t, r.height-2*t);
    void Shell(Rect r, Color cover, float radius = 24, bool lit = false) {
        Paint(new Rect(r.x, r.y+5, r.width, r.height), new Color(.115f,.112f,.209f,.22f), radius);
        Paint(r, Ink, radius);
        var edge = Shrink(r, 1.8f);
        Paint(edge, lit ? Gold : Line, radius-1.8f);
        edge.height -= 2.6f;
        Paint(edge, Color.white, radius-1.8f);
        Paint(Shrink(edge, 2), cover, radius-4);
    }
    void Stamp(int id, float x, float y, float size, float amount=1) {
        if (amount <= 0) return;
        GUI.DrawTextureWithTexCoords(Px(new Rect(x,y,size*amount,size)), icons,
            new Rect(id%4*.25f, .8f-id/4*.2f, .25f*amount, .2f));
    }
    bool SmallButton(Rect r, string text, bool primary = false, UIKey key = UIKey.None) {
        bool hover = Hot(r);
        Paint(r, primary ? hover?Blue:Ink : hover?Sand:Tea, 15);
        TextAt(r, text, 16, primary ? Milk : Ink, true);
        return Hit(r, key);
    }
    bool CloseButton(Rect r) {
        var hit = Shrink(r, -4);
        Paint(r, Hot(hit)?Petal:Tea, r.width/2);
        Stamp(13, r.x+8, r.y+8, r.width-16);
        return Hit(hit, UIKey.Close);
    }
    void Relationship() {
        float now = Time.unscaledTime;
        int score = food.Affection;
        if (lastScore < 0) shown = score;
        if (lastScore >= 0 && lastScore != score) {
            change = score-lastScore; changedAt = now;
            if (food.StageIndex > lastStage) promotedAt = now;
        }
        lastStage = food.StageIndex; lastScore = score;
        if (Event.current.type == EventType.Repaint)
            shown = Mathf.Lerp(shown, score, 1-Mathf.Exp(-Time.unscaledDeltaTime*10));
        bool hot = Hot(Badge) || bondCard;
        float wave = Mathf.Sin(Mathf.Clamp01((now-changedAt)/.53f)*Mathf.PI);
        Shell(new Rect(28,20,176,56),hot?Tea:Milk,28,hot);
        float breath=Mathf.Sin(now*2)*.85f;
        Stamp(0,17-wave*2,13+breath-wave*2,69+wave*4);
        for(int i=0;i<5;i++){
            float amount=Mathf.Clamp01(shown/20f-i);
            float size=21+(change>0 && score>=i*20 && score-20*i<=20?wave*4:0);
            float x=87+i*20.25f-(size-21)*.5f, y=36-(size-21)*.5f;
            if(amount<1)Stamp(2,x,y,size);
            Stamp(1,x,y,size,amount);
        }
        if (!drawerOpen) SatietyNotice();
        if (Hit(Badge, UIKey.Badge)) ToggleCard(1);
        if (!drawerOpen && now-promotedAt<2.65f) {
            float y = 30-Ease((now-promotedAt)/2.65f)*7;
            Shell(new Rect(213,y,98,40),Sand,20,true);
            Stamp(12,220,y+5,27);
            TextAt(new Rect(248,y,51,37),food.StageName,16,Ink,true);
        } else if (!drawerOpen && now-changedAt<1.7f) {
            float y = 38-Ease((now-changedAt)/1.7f)*19;
            Shell(new Rect(206,y,80,40),change>0?Petal:Sky,20);
            Stamp(change>0?1:19,221,y+7,23);
            TextAt(new Rect(244,y,42,37),(change>0?"+":"")+change,18,change>0?Berry:Blue,true);
        }
    }
    void Navigation() {
        Relationship();
        var travel = TravelTab(sw); var toys = ToysTab(sw); var treats = TreatsTab(sw);
        var book = GuideTab(sw); var audioTab = SoundTab(sw);
        Shell(Toolbar(sw),Milk,31);
        void Tab(Rect r,int icon,bool active){
            IconBed(r,active);
            Stamp(icon,r.center.x-21,r.center.y-(Hot(r)?24:22),42);
            if(!active)return;
            Paint(new Rect(r.center.x+10,r.y+37,13,13),Milk,6.5f);
            Paint(new Rect(r.center.x+12,r.y+39,9,9),Peacock,4.5f);
        }
        ChatButtons();
        TravelButton(travel);
        Tab(toys,3,kit>=0 || drawerOpen && DrawerId==0);
        Tab(treats,4,food.TrayOpen || treatCard || bowl!=BasinState.Stored);
        Paint(new Rect(audioTab.x-2,35,1.5f,25),Line,1);
        IconBed(audioTab,soundCard);
        AudioGlyph(audioTab.center.x,audioTab.center.y-(Hot(audioTab)?4:2));
        IconBed(book,false);
        SettingsGlyph(book.center.x,book.center.y-(Hot(book)?4:2));
        if (Hit(toys,UIKey.Toys)) ToggleCard(0);
        if (Hit(treats,UIKey.Treats)) ToggleCard(2);
        if (Hit(audioTab,UIKey.Sound)) ToggleCard(3);
        if (Hit(book,UIKey.Book) && owner<0 && !Occupied) { CloseDrawers(); help=true; guidePage=0; }
        if (drawerOpen) {
            float rise = 9*(1-Ease((Time.unscaledTime-expandedAt)/.16f));
            var menu = DrawerRect(sw, DrawerId, rise, OnTrain);
            if (bondCard) Bond(menu);
            else if (treatCard) TreatMenu(menu);
            else if (soundCard) SoundMenu(menu);
            else ToyMenu(menu);
            var e = Event.current;
            if (e.type==EventType.MouseDown && !Px(menu).Contains(e.mousePosition) &&
                !InNavigation(e.mousePosition / ui, sw)) {
                dismissing = e.button==0; CloseDrawers(); e.Use();
            }
        }
    }
    static Rect DrawerRect(float width, int id, float rise = 0, bool train = false) => id switch {
        1 => new Rect(21,90+rise,363,208),
        2 => new Rect(width-379,90+rise,358,389),
        3 => new Rect(width-412,90+rise,391,368),
        _ => new Rect(width-409,90+rise,388,train?347:280)
    };
    void Bond(Rect r) {
        Shell(r,Milk);
        float x=r.x,y=r.y;
        int stage=food.StageIndex;
        Stamp(1,x+18,y+15,36);
        TextAt(new Rect(x+62,y+12,224,40),"好感度   "+food.Affection+" / 100",20,Ink,true,true);
        if (CloseButton(new Rect(r.xMax-56,y+15,38,38))) CloseDrawers();
        string next = stage<4 ? nextNames[stage] : "满心";
        TextAt(new Rect(x+24,y+65,120,25),food.StageName+"  "+stageBegins[stage],16,Blue,true,true);
        TextAt(new Rect(x+233,y+65,122,25),next+"  "+food.NextStage,16,Blue,true);
        var bar = new Rect(x+25,y+99,313,13);
        Paint(bar,new Color32(246,217,212,255),7);
        float progress = food.StageProgress;
        if (progress>0) Paint(new Rect(bar.x,bar.y,bar.width*progress,bar.height),new Color32(236,125,148,255),7);
        Stamp(1,Mathf.Lerp(bar.x,bar.xMax,progress)-12,bar.y-6,25);
        SatietyPanel(new Rect(x+19,y+130,r.width-38,61));
    }
    static Rect TileAt(Rect r, int slot) {
        if (slot<4) return new Rect(r.x+17+slot%2*181,r.y+63+slot/2*103,173,96);
        return new Rect(r.x+17,r.y+269,354,60);
    }
    // Match the gold stripe and star on the actual ball.
    void BallGlyph(float x,float y) {
        void Circle(float a,float b,float size,Color c) =>
            Paint(new Rect(x+a,y+b,size,size),c,size*.5f);
        Circle(3,4,62,Ink);
        Circle(5.5f,6.5f,57,new Color32(49,123,162,255));
        Circle(7,7,51,new Color32(92,181,208,255));
        Circle(12,11,33,new Color32(120,202,224,255));
        Sash(12,26,44,10,4,new Color32(255,233,172,255));
        Sash(13,33,40,11,2.2f,Gold);
        Circle(23,20,26,Ink);
        Circle(25,22,22,Milk);
        Stamp(12,x+26,y+23,20);
        Circle(19,15,7,Color.white);
        Circle(15,22,3.6f,Color.white);
        void Sash(float start,float top,float width,float rise,float thick,Color c) {
            for (int j=0;j<=32;j++) {
                float u=j/32f;
                Circle(start+width*u,top+rise*u-5*4*u*(1-u),thick,c);
            }
        }
    }
    void ToyMenu(Rect r) {
        Shell(r,Milk,26);
        float x=r.x,y=r.y;
        TextAt(new Rect(x+23,y+11,108,42),"玩具箱",21,Ink,true,true);
        if(kit>=0&&SmallButton(new Rect(r.xMax-148,y+15,83,35),"收起",true,UIKey.Store)){
            CloseDrawers();SelectPlay(-1);return;
        }
        if(CloseButton(new Rect(r.xMax-55,y+14,36,36)))CloseDrawers();
        for(int slot=0;slot<VisibleKits;slot++){
            int i=KitOrder[slot];
            var tile=TileAt(r,slot);
            bool current=i==kit,over=Hot(tile);
            Paint(tile,current?Sky:over?Sand:Tea,17);
            if(i==7){
                TicketGlyph(tile.center.x-83,tile.y+(over?2:5));
                TextAt(new Rect(tile.center.x-2,tile.y,104,60),playNames[i],17,Ink,true,true);
            }else{
                float top=tile.y+(over?-4:-2);
                if(i==4)BallGlyph(tile.center.x-34,top);
                else Stamp(5+i,tile.center.x-31,top+2,62);
                TextAt(new Rect(tile.x,tile.y+63,tile.width,26),playNames[i],16,Ink,true);
            }
            if(current)Stamp(12,tile.xMax-31,tile.y+6,24);
            if(Hit(tile,UIKey.Toy+i)){CloseDrawers();SelectPlay(current?-1:i);return;}
        }
    }
    void DrawMealBadge(float x,float y) {
        // The blue rolled rim and three little steam trails echo the real prop.
        void Part(float a,float b,float w,float h,Color c,float r)=>Paint(new Rect(x+a,y+b,w,h),c,r);
        Part(9,55,57,7,new Color(.1f,.24f,.32f,.14f),4);
        Part(17,40,41,18,Ink,9);
        Part(12,31,51,24,Ink,12);
        Part(14,31,47,21,Blue,10);Part(21,34,39,20,Sky,10);
        Part(25,9,3,7,Color.white,2);Part(36,3,3,11,Color.white,2);Part(47,8,3,8,Color.white,2);
        Part(13,22,48,17,Ink,9);Part(20,16,36,19,Ink,9);
        Part(15,24,44,13,Color.white,8);Part(22,18,32,15,Color.white,8);
        Part(30,22,4,2,Line,1);Part(38,26,3,2,Line,1);Part(46,21,4,2,Line,1);
        Part(8,30,59,10,Ink,5);Part(10,32,55,6,Sky,3);Part(15,32,17,3,Color.white,2);
        Part(52,33,10,3,Color.white,2);Part(29,42,18,3,Milk,2);
    }
    void TreatMenu(Rect r) {
        Shell(r,Milk);
        float x=r.x,y=r.y;
        TextAt(new Rect(x+23,y+11,162,42),"餐点",21,Ink,true,true);
        if(CloseButton(new Rect(r.xMax-55,y+14,36,36)))CloseDrawers();
        SatietyPanel(new Rect(x+17,y+63,324,61));
        var favorite=new Rect(x+17,y+134,324,71);
        Paint(favorite,Hot(favorite)?Sand:Mint,17);
        DrawMealBadge(favorite.x+5,favorite.y+3);
        string dish=RiceWorn?"摘下铁盆":bowl==BasinState.AtFoot?(bowlLevel>0?"收起白米饭":"添饭"):
            bowl==BasinState.Stored&&bowlLevel<=0?"取出空盆":"铁盆白米饭";
        TextAt(new Rect(x+102,y+134,142,71),dish,19,Ink,true,true);
        var star=new Rect(x+258,y+155,63,28);
        Paint(star,Milk,14);
        TextAt(star,"最爱",15,Pine,true);
        if(Hit(favorite,UIKey.Rice)){CloseDrawers();OrderRice();return;}
        Paint(new Rect(x+17,y+215,324,98),Tea,17);
        void Dish(int slot,int icon,string name){
            float left=x+22+slot*79;
            Stamp(icon,left+12,y+221,54);
            TextAt(new Rect(left,y+275,78,31),name,16,Ink,true);
        }
        Dish(0,16,"蜜橘");Dish(1,17,"玉米");Dish(2,4,"布丁");Dish(3,18,"草莓");
        if(SmallButton(new Rect(x+17,y+324,324,46),food.TrayOpen?"收起点心盘":"摆上点心盘",true,UIKey.Tray)){
            CloseDrawers();ShowTray(!food.TrayOpen);
        }
    }
    void Veil() => Paint(new Rect(0,0,sw,sh),new Color(.105f,.148f,.265f,.37f));
    void OnGUI() {
        if (!voice || !food) return;
        if ((utterance||playOnReveal)&&(EditingCard||panel||typing||help||drawerOpen||
            InTransit||owner>=0)) StopChatter();
        if (EditingCard) {
            chatModalFrame=Time.frameCount+1;
            voice.Settings.Draw();return;
        }
        if (!icons) PrepareUI();
        ui=UiScale; sw=Screen.width/ui; sh=Screen.height/ui;
        BeginPanelFrame();
        if (panel || typing) { CloseDrawers(); Computer(); }
        else if (help) { CloseDrawers(); Guide(); }
        else { Navigation(); if (!drawerOpen) { Notice(); Dialogue(); } }
        DrawPanelFingers();
        DrawTransit();
    }
 }
}
