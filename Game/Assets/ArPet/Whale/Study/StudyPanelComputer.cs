// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;

namespace ArPet.Whale {
    public sealed partial class WhaleStudy {
        string lastSources="";
        float copiedUntil=-1;
        string displayedQuery,displayedAnswer;
        GUIStyle answerStyle,questionStyle;
        readonly GUIContent question=new(),response=new();
        float laidOutWidth=-1,laidOutScale=-1,qHeight,aHeight;
        bool EditingCard=>voice&&voice.Settings!=null&&voice.Settings.Editing;
        int chatModalFrame=-1;
        bool CanTalk=>owner<0&&!Occupied&&!RiceBusy&&!command&&!InTransit&&!voice.Busy&&!voice.Recording&&
                      (mode==Mode.Idle||mode==Mode.Walk);
        void ChatButtons(){
            var r=ToolAt(sw,0);
            bool enabled=!InTransit&&owner<0&&!Occupied&&!voice.Recording&&!voice.Busy&&!command;
            IconBed(r,false);
            ChatIcon(r);
            if(enabled&&Hit(r)&&!check){if(CanTalk)StartChat();else{CloseDrawers();panel=true;}}
        }
        void StartChat(){
            if(!CanTalk)return;
            CloseDrawers();Enter(Mode.Idle);roamWait=16;windowShopping=approaching=false;
            typing=focus=true;help=panel=false;DismissBubble();voice.Message("",0);
            draftScroll=Vector2.zero;
        }
        void ConfigureChat(){
            if(InTransit||voice.Busy||command||Occupied||owner>=0||RiceBusy||voice.Recording)return;
            CloseDrawers();help=false;panel=false;
            voice.Settings.Open();chatModalFrame=Time.frameCount+1;
        }
        void ForgetDialogue(){
            DismissBubble();lastAnswer=lastQuery=lastSources="";
            waitingReply=null;spaceQueued=false;deskCue=null;
            scroll=Vector2.zero;displayedAnswer=displayedQuery=null;
            response.text=question.text="";
        }
        void Computer(){
            if(typing){ChatField();return;}
            bool waiting=voice.Busy||command||waitingReply!=null;
            bool blank=!waiting&&string.IsNullOrEmpty(lastAnswer);
            bool show=!waiting&&!blank;
            string text=waiting?ChatProgress:lastAnswer;
            if(show&&!string.IsNullOrEmpty(lastSources))text+="\n\n来源\n"+lastSources;
            string query=waiting?voice.job.text:lastQuery;
            float w=blank?422:Mathf.Clamp(sw*.56f,622,754);
            float body=0;
            if(!blank){
                MeasureDeskPage(Px(new Rect(0,0,w-72,1)),query,text);
                body=Mathf.Clamp((qHeight+aHeight)/ui+(qHeight>0?18:0),38,sh*.77f-176);
            }
            float h=blank?82:body+(waiting?120:176);
            var r=new Rect((sw-w)*.5f,(sh-h)*.5f,w,h);
            Veil();Shell(r,Milk,25);
            float x=r.x,y=r.y;
            float mid=y+(blank?40:34);
            Stamp(0,x+15,mid-23,46);
            TextAt(new Rect(x+68,mid-20,118,40),"对话",21,Ink,true,true);
            if(CloseButton(new Rect(r.xMax-54,mid-18,36,36))){
                GUI.FocusControl(null);panel=false;dismissing=true;return;
            }
            bool offerChat=CanTalk&&!waiting&&(voice.Ready||!blank);
            if(!waiting&&!RiceBusy&&owner<0&&!Occupied&&!voice.Recording){
                float side=blank&&offerChat?98:0;
                if(SmallButton(new Rect(r.xMax-167-side,mid-20,100,40),voice.Ready?"角色卡":"设置密钥",!voice.Ready)){
                    GUI.FocusControl(null);ConfigureChat();return;
                }
            }
            if(!blank){
                var paper=new Rect(x+18,y+66,w-36,body+36);
                Paint(paper,Line,17);Paint(Shrink(paper,1.3f),Color.white,16);
                ReadPage(Px(Shrink(paper,18)));
            }
            float row=r.yMax-60;
            if(show){
                if(SmallButton(new Rect(x+19,row,99,40),Time.unscaledTime<copiedUntil?"已复制":"复制")){
                    GUIUtility.systemCopyBuffer=text;copiedUntil=Time.unscaledTime+1.6f;
                }
                if(SmallButton(new Rect(x+128,row,105,40),"清空对话")){
                    voice.Clear();ForgetDialogue();return;
                }
            }
            if(!waiting&&CanTalk){
                var rect=blank?new Rect(r.xMax-154,mid-20,87,40):new Rect(r.xMax-122,row,103,40);
                if(offerChat&&SmallButton(rect,blank?"聊天":"回复",true)){StartChat();return;}
                var e=Event.current;
                if(e.type==EventType.KeyDown&&e.keyCode==KeyCode.T&&!e.alt&&!e.control){e.Use();StartChat();}
            }
        }
        static float PageStep(float current,float height,float total,KeyCode key) {
            float last=Mathf.Max(total-height,0);
            float distance=height*.87f; // Keep a couple of lines in common.
            return key switch {
                KeyCode.PageUp=>Mathf.Clamp(current-distance,0,last),
                KeyCode.PageDown=>Mathf.Clamp(current+distance,0,last),
                KeyCode.Home=>0, KeyCode.End=>last, _=>current
            };
        }

        // IMGUI may clip a single unbroken file name, URL or code fragment.
        // Wrap just the display string. Clipboard contents stay byte-for-byte
        // the job result, and long values are measured only on a layout change.
        static string DeskDisplayText(string raw,GUIStyle style,float width) {
            if (string.IsNullOrEmpty(raw)) return "";
            int threshold=Mathf.Max(8,Mathf.FloorToInt(width/(1.2f*Mathf.Max(1,style.fontSize))));
            if (raw.Length<=threshold) return raw;
            System.Text.StringBuilder display=null;
            GUIContent probe=null;
            int copied=0;
            for (int i=0;i<raw.Length;) {
                int start=i;
                while (i<raw.Length && raw[i]>' ' && raw[i]<'\u007f') i++;
                if (start==i) { i++; continue; }
                while (i-start>threshold) {
                    probe ??= new GUIContent();
                    int lo=1, hi=Mathf.Min(i-start,256);
                    while (lo<hi) {
                        int mid=(lo+hi+1)/2;
                        probe.text=raw.Substring(start,mid);
                        if (style.CalcSize(probe).x<=width-2) lo=mid;
                        else hi=mid-1;
                    }
                    if (start+lo==i) break;
                    start+=lo;
                    display ??= new System.Text.StringBuilder(raw.Length+32);
                    display.Append(raw,copied,start-copied).Append('\n');
                    copied=start;
                }
            }
            return display==null?raw:display.Append(raw,copied,raw.Length-copied).ToString();
        }

        // Scroll the query and the complete answer together. Use separate
        // non-rich-text styles: angle brackets in a response are plain text.
        void MeasureDeskPage(Rect area,string query,string result) {
            if (query!=displayedQuery || result!=displayedAnswer) {
                displayedQuery=query; displayedAnswer=result;
                laidOutWidth=-1;
                scroll=Vector2.zero; copiedUntil=-1;
            }
            answerStyle ??= new GUIStyle(GUIStyle.none) {
                font=letters,richText=false,wordWrap=true,alignment=TextAnchor.UpperLeft,clipping=TextClipping.Clip
            };
            questionStyle ??= new GUIStyle(answerStyle);
            answerStyle.normal.textColor=Ink;
            answerStyle.fontSize=Mathf.RoundToInt(18*ui);
            questionStyle.normal.textColor=Blue;
            questionStyle.fontSize=Mathf.RoundToInt(17*ui);
            float width = area.width-Mathf.Max(24, 19*ui);
            // Long read-only results can stay open while she plays. Only
            // measure them again if the text or the window dimensions change.
            if (laidOutWidth!=width || laidOutScale!=ui) {
                laidOutWidth=width;
                laidOutScale=ui;
                question.text=DeskDisplayText(query,questionStyle,width-28*ui);
                response.text=DeskDisplayText(result,answerStyle,width);
                qHeight=string.IsNullOrEmpty(query)?0:questionStyle.CalcHeight(question,width-28*ui)+25*ui;
                aHeight=answerStyle.CalcHeight(response,width)+12*ui;
            }
        }

        void ReadPage(Rect area) {
            float width=laidOutWidth;
            // A long pasted document must not push live progress or the
            // answer several screens down. Keep the entire query underneath.
            bool longQuery=qHeight>Mathf.Max(136*ui,area.height*.46f);
            float start=!longQuery && qHeight>0 ? qHeight+17*ui : 0;
            float queryY=longQuery?aHeight+17*ui:0;
            float total=longQuery?queryY+qHeight:start+aHeight;
            var contentRect=new Rect(0,0,width,Mathf.Max(area.height,total));
            bool pages=contentRect.height>area.height+1;
            var e=Event.current;
            if (pages && e.type==EventType.KeyDown) {
                float next=PageStep(scroll.y,area.height,contentRect.height,e.keyCode);
                if (next!=scroll.y) { scroll.y=next; e.Use(); }
            }
            if(!pages)area.x+=(area.width-width)*.5f;
            scroll=GUI.BeginScrollView(area,scroll,contentRect);
            if(qHeight>0){
                float span=Mathf.Min(width,questionStyle.CalcSize(question).x+30*ui);
                float left=width-span;
                GUI.DrawTexture(new Rect(left,queryY,span,qHeight),Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,Mist,0,14*ui);
                GUI.Label(new Rect(left+14*ui,queryY+11*ui,span-28*ui,qHeight-15*ui),question,questionStyle);
            }
            GUI.Label(new Rect(0,start,width,aHeight),response,answerStyle);
            GUI.EndScrollView();
        }

        string ChatProgress=>voice.State=="recognizing"?"听写中……":
            voice.State=="pending"?"我去查一下……":voice.State=="working"?"查资料中……":
            command&&voice.State=="error"?"没查到……这就回来。":command?"查完了，这就回来。":"让我想一想……";
        void Notice(){
            bool listening=voice.Recording;
            string msg=listening?"正在听   "+Mathf.FloorToInt(recordingTime)+" / 30 秒":
                voice.State=="recognizing"?"听写中……":
                voice.Busy||command||BubbleVisible?null:
                Time.unscaledTime<voice.NoticeUntil?voice.Notice:null;
            if (string.IsNullOrEmpty(msg)) return;
            var style=Letter(17);
            var content=new GUIContent(msg);
            float margin=48+(listening?72:0);
            float width=Mathf.Min(Mathf.Min(875,sw-40),style.CalcSize(content).x/ui+margin);
            style.wordWrap=true;
            float height=Mathf.Max(48,style.CalcHeight(content,(width-margin+4)*ui)/ui+20);
            var rect=new Rect((sw-width)*.5f,sh-height-26,width,height);
            Paint(new Rect(rect.x,rect.y+3,width,height),new Color(.08f,.08f,.21f,.23f),23);
            Paint(rect,Ink,23);
            TextAt(new Rect(rect.x+19,rect.y,width-margin+10,height),msg,17,Milk);
            style.wordWrap=false;
            if (listening) for (int i=0;i<8;i++) {
                float a=4+voice.Level*(9+12*Mathf.Abs(Mathf.Sin(i*.76f+Time.unscaledTime*8)));
                Paint(new Rect(rect.xMax-79+7*i,rect.center.y-a*.5f,4,a), Sand,2);
            }
        }
    }
}
