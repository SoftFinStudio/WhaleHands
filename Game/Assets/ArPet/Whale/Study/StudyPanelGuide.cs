// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;

namespace ArPet.Whale {
    public sealed partial class WhaleStudy {
        int guidePage, sliderIndex = -1, settingsSlider = -1;
        static readonly string[] chapterNames = { "画面", "声音", "手追", "手感" };
        static readonly float[] barHeights = { 12, 22, 31, 18, 10 };

        void AudioGlyph(float x, float y) {
            for (int i = 0; i < barHeights.Length; i++) {
                float h = muted ? Mathf.Max(7,barHeights[i]*.72f) : barHeights[i];
                float left = x - 16 + 6.65f * i;
                Paint(new Rect(left, y-h*.5f, 5.5f, h), Ink, 3);
                Paint(new Rect(left+1.35f, y-h*.5f+1.35f, 2.8f, h-2.7f), i == 2 ? Gold : new Color32(124,183,225,255), 1.4f);
            }
            if (muted) {
                Paint(new Rect(x+1,y-2,20,20), Ink, 10);
                Paint(new Rect(x+2.5f,y-.5f,17,17), Petal, 9);
                Stamp(13, x+3, y, 16);
            }
        }

        static int SliderValue(float left, float width, float at) =>
            Mathf.RoundToInt(100 * Mathf.InverseLerp(left, left+width, at));
        void VolumeRow(int index, Rect r, ref int active) {
            float y = r.center.y;
            var zone = new Rect(r.x+76, r.y, r.width-135, r.height);
            var track = new Rect(zone.x+10, y-4, zone.width-20, 8);
            bool hover = Hot(zone) || active == index;
            var ev = Event.current;
            bool mouseDown = ev.type == EventType.MouseDown && ev.button == 0 && Px(zone).Contains(ev.mousePosition);
            bool dragging = active == index && ev.type == EventType.MouseDrag;
            bool released = active == index && ev.type == EventType.MouseUp && ev.button == 0;
            bool pinch = Gesture(zone, UIKey.Volume+index);
            if (!InTransit && (mouseDown || dragging || released || pinch)) {
                if (mouseDown) active = index;
                int v = SliderValue(track.x, track.width, pinch ? clickedPoint.x : ev.mousePosition.x / ui);
                if (levels[index] != v) { levels[index] = v; SoundChanged(); }
                if (released || pinch) { active = -1; PanelSound(); }
                if (!pinch) ev.Use();
            }
            if (hover) Paint(r, Tea, 14);
            TextAt(new Rect(r.x+10, r.y, 68, r.height), busNames[index], 17, Ink, true, true);
            Paint(track, new Color32(220,223,231,255), 4);
            float filled = levels[index] * .01f * track.width;
            if (filled > 0)
                Paint(new Rect(track.x, track.y, filled, track.height), muted?Dusk:Blue, 4);
            float cx = track.x + filled;
            Paint(new Rect(cx-10,y-10,20,20), Ink, 10);
            Paint(new Rect(cx-8,y-8,16,16), hover ? Gold : Milk, 8);
            Paint(new Rect(cx-4,y-4,8,8), muted?Dusk:hover?Milk:Gold, 4);
            TextAt(new Rect(r.xMax-54,r.y,54,r.height), levels[index]+"%", 15, muted?Dusk:Blue, true);
        }

        void Mixer(Rect rows, ref int active) {
            Paint(rows,Color.white,17);
            for(int i=0;i<levels.Length;i++)
                VolumeRow(i,new Rect(rows.x+6,rows.y+6+i*44,rows.width-12,42),ref active);
            float w=(rows.width-12)*.5f;
            if(SmallButton(new Rect(rows.x,rows.yMax+12,w,44),"恢复默认",false,UIKey.Defaults)){
                System.Array.Copy(audioDefaults,levels,levels.Length);
                muted=false;SoundChanged();
            }
            if(SmallButton(new Rect(rows.x+w+12,rows.yMax+12,w,44),muted?"恢复声音":"全部静音",true,UIKey.Mute))
                ToggleMute();
        }
        void SoundMenu(Rect r) {
            Shell(r,Milk,26);
            AudioGlyph(r.x+40,r.y+33);
            TextAt(new Rect(r.x+69,r.y+10,118,44),"声音",21,Ink,true,true);
            if(muted){
                var note=new Rect(r.x+125,r.y+18,72,28);
                Paint(note,Petal,14);TextAt(note,"已静音",15,Berry,true);
            }
            if(CloseButton(new Rect(r.xMax-57,r.y+14,38,38)))CloseDrawers();
            Mixer(new Rect(r.x+18,r.y+62,r.width-36,230),ref sliderIndex);
        }

        void SettingsGlyph(float x,float y) {
            for(int i=0;i<3;i++){
                float cy=y+(i-1)*10, cx=x+(i==0?-6:i==1?6:-2);
                Paint(new Rect(x-16,cy-1.6f,32,3.2f),Ink,1.6f);
                Paint(new Rect(cx-5.5f,cy-5.5f,11,11),Ink,5.5f);
                Paint(new Rect(cx-3.3f,cy-3.3f,6.6f,6.6f),i==1?Gold:Sky,3.3f);
            }
        }

        const float SettingsWidth=596;
        void Guide() {
            Veil();
            // A fixed header keeps the tab and close targets under the pointer.
            float x=(sw-SettingsWidth)*.5f,y=(sh-354)*.5f;
            int page=guidePage;
            float height=page switch {1=>386,2=>177,3=>390,_=>281};
            Shell(new Rect(x,y,SettingsWidth,height),Milk,27);
            SettingsGlyph(x+42,y+40);
            for(int i=0;i<chapterNames.Length;i++){
                var tab=new Rect(x+79+i*112,y+18,104,44);
                bool selected=page==i;
                if(selected||Hot(tab))Paint(tab,selected?Ink:Tea,16);
                TextAt(tab,chapterNames[i],18,selected?Milk:Ink,true);
                if(Hit(tab,UIKey.Chapter+i)) { guidePage=i;settingsSlider=-1; }
            }
            if(CloseButton(new Rect(x+SettingsWidth-58,y+20,38,38))){
                help=false;settingsSlider=-1;return;
            }
            float left=x+20,top=y+78;
            switch(page){
                case 0: DisplayControls(left,top); break;
                case 1: Mixer(new Rect(left,top,SettingsWidth-40,230),ref settingsSlider);break;
                case 2: TrackingControls(left,top);break;
                case 3: GuideFeel(left,top);break;
            }
        }

        void DisplayControls(float x,float y) {
            bool Choice(int row,string label,string first,string second,bool value,UIKey start) {
                float top=y+row*64;
                Paint(new Rect(x,top,SettingsWidth-40,56),Color.white,16);
                TextAt(new Rect(x+19,top,168,56),label,18,Ink,true,true);
                bool changed=false;
                for(int j=0;j<2;j++){
                    bool chosen=value==(j==1);
                    var button=new Rect(x+214+j*169,top+6,161,44);
                    Paint(button,chosen?Mint:Hot(button)?Sand:Mist,13);
                    TextAt(button,j==0?first:second,17,chosen?Pine:Ink,true);
                    if(Hit(button,start+j)&&!chosen)changed=true;
                }
                return changed;
            }
            if(Choice(0,"显示","窗口","全屏",Screen.fullScreen,UIKey.DisplayMode)&&!check&&!Application.isEditor)
                SetDisplay(!Screen.fullScreen);
            if(Choice(1,"视角","标准","远景",zoom>1.35f,UIKey.ViewMode)){
                zoom=zoom>1.35f?1f:1.54f;tilt=orbit=0;
            }
            if(Choice(2,"表情","天然呆","原版",classicFaces,UIKey.FaceMode))
                classicFaces=!classicFaces;
        }

        void TrackingControls(float x,float y) {
            Paint(new Rect(x,y,SettingsWidth-40,76),Color.white,18);
            TextAt(new Rect(x+20,y,111,76),"双目手追",18,Ink,true,true);
            int seen=hands?((hands.Tracked(0)?1:0)+(hands.Tracked(1)?1:0)):0;
            string state=!hands?"未连接":hands.Calibrating?"校准中":seen==2?"双手":seen==1?"单手":"等待信号";
            var tag=new Rect(x+121,y+22,91,32);
            Paint(tag,seen>0?Mint:Mist,16);TextAt(tag,state,15,seen>0?Pine:Dusk,true);
            var action=new Rect(x+373,y+15,165,46);
            if(Occupied||owner>=0||command||voice.Busy||hands&&hands.Calibrating){
                Paint(action,Mist,14);TextAt(action,"稍候",16,Dusk);return;
            }
            if(!SmallButton(action,hands?"手位校准":"连接",true,UIKey.HandCenter)||check)return;
            if(!hands){Connect();return;}
            help=false;dismissing=true;
            foreach(var p in paws)p.Lose();
            Hint(hands.Calibrate(false),3);
        }
    }
}
