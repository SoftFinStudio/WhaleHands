// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System.Collections.Generic;
using UnityEngine;

namespace ArPet.Whale {
    public sealed partial class WhaleStudy {
        Rect bubbleHit;
        string bubbleText="";
        bool bubbleError,bubbleSearch;
        List<string> bubblePages;
        int pageIndex, pageFrame=-1, pageFont;
        float pageTime, pageDuration, pageScale, pageBody, scrollReady;
        float bubbleAt;
        bool BubbleVisible=>!string.IsNullOrEmpty(bubbleText);
        bool SeveralPages=>bubblePages!=null&&bubblePages.Count>1;
        bool HasNextPage=>SeveralPages&&pageIndex+1<bubblePages.Count;

        void DismissBubble(){
            if(!BubbleVisible)return;
            StopChatter();
            bubbleText="";bubblePages=null;bubbleHit=default;
            pageTime=pageDuration=pageBody=0;pageIndex=0;
            measuredLine=wrappedLine=null;
        }
        void SpeakBubble(string text,bool failed,bool searched){
            DismissBubble();
            spokenUnits=0;turnNumber++;
            bubbleError=failed;bubbleSearch=searched;
            bubbleText=text??"";
            bubbleAt=Time.unscaledTime;
            scrollReady=0;
        }
        static int PageUnits(string text){
            int n=0;
            foreach(char c in text)if(!char.IsWhiteSpace(c)&&!char.IsLowSurrogate(c))n++;
            return n;
        }
        void ShowReplyPage(int index,bool fresh=false){
            pageIndex=Mathf.Clamp(index,0,bubblePages.Count-1);
            string text=bubblePages[pageIndex];
            float seconds=0;
            foreach(char c in text){
                if(!char.IsLowSurrogate(c))seconds+=c<128?.065f:.155f;
            }
            pageDuration=SeveralPages?Mathf.Clamp(1.65f+seconds,4.4f,11f):
                Mathf.Clamp(4.5f+text.Length*.2f,8,23);
            if(SeveralPages&&!HasNextPage)pageDuration=Mathf.Max(pageDuration,8);
            pageTime=0;
            pageFrame=Time.frameCount;
            MarkPageVoice(fresh);
        }

        // Only run font-dependent work on a fresh reply or a change of scale.
        // On resize, keep the first visible character on screen.
        void PrepareReplyPages(GUIStyle style){
            if(bubblePages!=null&&pageScale==ui&&pageFont==style.fontSize)return;
            bool firstLayout=bubblePages==null;
            int offset=0;
            for(int i=0;i<pageIndex;i++)offset+=PageUnits(bubblePages[i]);
            pageScale=ui;pageFont=style.fontSize;
            float width=337*ui;
            var probe=new GUIContent();
            float MeasurePage(string text){
                probe.text=DeskDisplayText(text,style,width);
                return style.CalcHeight(probe,width);
            }
            float limit=Mathf.Min(128*ui,4*style.lineHeight+4*ui);
            bubblePages=StudyReplyPages.Split(bubbleText,s=>MeasurePage(s)<=limit);
            if(bubblePages.Count==0){DismissBubble();return;}
            pageBody=0;
            int chosen=0,position=0;
            for(int i=0;i<bubblePages.Count;i++){
                if(position<=offset)chosen=i;
                position+=PageUnits(bubblePages[i]);
                pageBody=Mathf.Max(pageBody,MeasurePage(bubblePages[i])/ui);
            }
            ShowReplyPage(chosen,firstLayout);
        }
        // Only time spent actually reading counts. IMGUI runs multiple passes
        // per frame and a hidden window can occasionally report large deltas.
        void CountReplyTime(float dt,bool paused){
            if(!BubbleVisible||bubblePages==null||paused)return;
            pageTime+=dt;
            if(pageTime<pageDuration)return;
            if(HasNextPage)ShowReplyPage(pageIndex+1,true);
            else DismissBubble();
        }
        void ReadFullReply(){
            panel=true;dismissing=true;
        }
        void FollowReplyClick(Rect r,Vector2 point){
            if(!SeveralPages){
                if(bubbleSearch||bubbleError)ReadFullReply();
                else StartChat();
                return;
            }
            if(point.y>=r.yMax-45){
                if(point.x>=r.xMax-81){ReadFullReply();return;}
                if(point.x>=r.xMax-231&&point.x<r.xMax-188){
                    if(pageIndex>0)ShowReplyPage(pageIndex-1);
                    return;
                }
            }
            if(HasNextPage)ShowReplyPage(pageIndex+1);
            else if(point.y<r.yMax-45)ReadFullReply();
        }
        void PageArrow(Rect hit,bool right,bool enabled){
            Color c=enabled?Blue:Line;
            if(enabled&&Px(hit).Contains(Event.current.mousePosition))Paint(Shrink(hit,3),Sky,16);
            var mid=hit.center;
            for(int j=-6;j<=6;j++){
                float dx=(3-Mathf.Abs(j))*(right?1:-1);
                Paint(new Rect(mid.x+dx-1.55f,mid.y+j-1.55f,3.1f,3.1f),c,1.55f);
            }
        }
        void DrawPager(Rect r,bool reading){
            float x=r.xMax,y=r.yMax-26;
            var track=new Rect(r.x+24,y-2,r.width-264,4);
            Paint(track,new Color32(223,229,229,255),2);
            float amount=Mathf.Clamp01(pageTime/pageDuration);
            var fill=new Rect(track.x,track.y,Mathf.Max(4,amount*track.width),4);
            Paint(fill,reading?Gold:Peacock,2);
            PageArrow(new Rect(x-231,y-19,43,38),false,pageIndex>0);
            TextAt(new Rect(x-189,y-16,66,31),(pageIndex+1)+" / "+bubblePages.Count,15,Ink,true);
            PageArrow(new Rect(x-125,y-19,42,38),true,HasNextPage);
            var detail=new Rect(x-77,y-16,59,31);
            Paint(detail,Px(detail).Contains(Event.current.mousePosition)?Sand:Tea,14);
            TextAt(detail,"全文",15,Ink,true);
        }
        void ReplyNavigation(Rect r,bool hover){
            var e=Event.current;
            if(SeveralPages&&!check){
                int move=0;
                if(e.type==EventType.KeyDown&&!e.alt&&!e.control){
                    if(e.keyCode==KeyCode.LeftArrow||e.keyCode==KeyCode.PageUp)move=-1;
                    if(e.keyCode==KeyCode.RightArrow||e.keyCode==KeyCode.PageDown)move=1;
                }else if(hover&&e.type==EventType.ScrollWheel&&e.delta.y!=0){
                    if(Time.unscaledTime>=scrollReady){
                        move=e.delta.y>0?1:-1;
                        scrollReady=Time.unscaledTime+.20f;
                    }
                    e.Use();
                }
                if(move!=0){
                    if(pageIndex+move>=0&&pageIndex+move<bubblePages.Count)ShowReplyPage(pageIndex+move);
                    if(e.type!=EventType.Used)e.Use();
                }
            }
            if(Hit(r,audible:false)&&!check)FollowReplyClick(r,e.mousePosition/ui);
            if(e.type==EventType.Repaint&&pageFrame!=Time.frameCount){
                pageFrame=Time.frameCount;
                float dt=check&&Time.captureFramerate>0?1f/Time.captureFramerate:Time.unscaledDeltaTime;
                CountReplyTime(Mathf.Min(dt,.1f),!check&&(!Application.isFocused||hover));
            }
        }
        string measuredLine,wrappedLine;
        float measuredWidth=-1;
        int measuredFont=-1;
        // Balance all the lines, including the last one. Break only between
        // text elements, favour punctuation and keep a closing quote attached.
        string BalanceReply(string text,GUIStyle style,float width){
            if(text==measuredLine&&measuredWidth==width&&measuredFont==style.fontSize)return wrappedLine;
            measuredLine=text;measuredWidth=width;measuredFont=style.fontSize;wrappedLine=text;
            var box=new GUIContent(text);
            float total=style.CalcSize(box).x;
            if(total<=width)return text;
            var cuts=StudyReplyPages.Boundaries(text);
            var lines=new List<string>();
            int start=0;
            while(total>width){
                int rows=Mathf.CeilToInt(total/width);
                float best=float.MaxValue;
                int cut=-1;
                for(int j=1;j<cuts.Count-1;j++){
                    int i=cuts[j];
                    if(i<=start)continue;
                    char a=text[i-1],b=text[i];
                    if("《（「“‘【".IndexOf(a)>=0||
                       "。，、！？）》」”’】；：,.!?".IndexOf(b)>=0||a=='…'&&b=='…')continue;
                    if(a<128&&b<128&&!char.IsWhiteSpace(a)&&!char.IsWhiteSpace(b))continue;
                    box.text=text.Substring(start,i-start).TrimEnd();
                    float l=style.CalcSize(box).x;
                    if(l>width)break;
                    box.text=text.Substring(i).TrimStart();
                    float right=style.CalcSize(box).x;
                    if(right>(rows-1)*width)continue;
                    float cost=Mathf.Abs(l-right/(rows-1))/width+
                        ("。！？…".IndexOf(a)>=0?0:"，、； ".IndexOf(a)>=0?.13f:.39f);
                    if(cost>=best)continue;
                    best=cost;cut=i;
                }
                if(cut<0)return text;
                lines.Add(text.Substring(start,cut-start).TrimEnd());
                start=cut;
                while(start<text.Length&&char.IsWhiteSpace(text[start]))start++;
                box.text=text.Substring(start);
                total=style.CalcSize(box).x;
            }
            lines.Add(text.Substring(start));
            wrappedLine=string.Join("\n",lines);
            return wrappedLine;
        }
        // Rounded speech panel with a little trail following the crown, all in
        // logical pixels. Keep the eyes unobstructed, even at close zoom.
        void Dialogue(){
            bool wait=voice.Busy&&voice.State!="recognizing"||command;
            if((!BubbleVisible&&!wait)||voice.Recording||InTransit||owner>=0){bubbleHit=default;return;}
            var screen=cam.WorldToScreenPoint(PetHead);
            if(screen.z<=0)return;
            var anchor=new Vector2(screen.x,Screen.height-screen.y)/ui;
            float radius=Mathf.Clamp(.054f*Unit/ui,32,205);
            var style=Letter(20,false);
            style.alignment=TextAnchor.UpperLeft;style.wordWrap=true;style.richText=false;
            style.normal.textColor=Ink;
            if(!wait){
                PrepareReplyPages(style);
                if(!BubbleVisible){style.wordWrap=false;return;}
            }
            bool paged=!wait&&SeveralPages;
            float enter=wait?1:Ease((Time.unscaledTime-bubbleAt)/.19f);
            float alpha=wait?1:enter*(HasNextPage?1:Ease((pageDuration-pageTime)/.32f));
            var old=GUI.color;
            GUI.color=new Color(1,1,1,alpha);
            string line=wait?ChatProgress:bubblePages[pageIndex];
            var content=new GUIContent(line);
            if(!wait){
                string wrapped=DeskDisplayText(line,style,337*ui);
                content.text=wrapped.Contains("\n")?wrapped:BalanceReply(wrapped,style,337*ui);
            }
            float w=wait?Mathf.Clamp(style.CalcSize(content).x/ui+75,174,348):
                paged?416:Mathf.Clamp(style.CalcSize(content).x/ui+80,127,416);
            float body=style.CalcHeight(content,(w-74)*ui)/ui;
            if(paged)body=Mathf.Max(pageBody,body);
            float textBox=Mathf.Max(body+32,61);
            float h=wait?58:textBox+(paged?38:0);
            float left=Mathf.Clamp(anchor.x-w*.5f,19,sw-w-19);
            float top=anchor.y-radius-h-25;
            bool side=top<108;
            if(side){
                float space=sw-anchor.x;
                left=space>anchor.x?anchor.x+radius+26:anchor.x-radius-w-26;
                top=anchor.y-radius-h*.53f;
            }
            top=Mathf.Clamp(top,111,sh-h-56)+7*(1-enter);
            var r=new Rect(Mathf.Clamp(left,15,sw-w-15),top,w,h);
            var toward=anchor-r.center;
            var edge=r.center+toward/Mathf.Max(1,Mathf.Max(Mathf.Abs(toward.x)*2/w,Mathf.Abs(toward.y)*2/h));
            edge.x=Mathf.Clamp(edge.x,r.x+10,r.xMax-10);
            edge.y=Mathf.Clamp(edge.y,r.y+10,r.yMax-10);
            var dir=toward.normalized;
            for(int i=0;i<3;i++){
                var at=edge+dir*(9+i*10);
                float size=18-i*5;
                var dot=new Rect(at.x-size*.5f,at.y-size*.5f,size,size);
                Paint(dot,Ink,size*.5f);Paint(Shrink(dot,1.4f),Milk,size*.5f);
            }
            Shell(r,Milk,26);
            if(wait){
                for(int i=0;i<3;i++){
                    float t=Mathf.Sin(Time.unscaledTime*5-i*.94f);
                    Paint(new Rect(r.x+17+i*11,r.center.y-4-t*3,8,8),i==1?Gold:Blue,4);
                }
                TextAt(new Rect(r.x+59,r.y,w-71,h-2),line,17,Ink,true,true);
                bubbleHit=default;
            }else{
                float iconY=r.y+textBox*.5f-15;
                if(bubbleError){
                    var errorIcon=new Rect(r.x+15,iconY,28,28);
                    Paint(errorIcon,Petal,14);
                    TextAt(errorIcon,"!",17,Berry,true);
                }else if(bubbleSearch)Stamp(14,r.x+13,iconY-2,32);
                else Stamp(1,r.x+15,iconY,28);
                style.alignment=TextAnchor.MiddleLeft;
                var ink=GUI.color;
                if(paged&&pageIndex>0&&pageTime<.15f)
                    GUI.color=new Color(1,1,1,alpha*(.45f+.55f*Ease(pageTime/.15f)));
                GUI.Label(Px(new Rect(r.x+53,r.y+7,w-74,textBox-17)),content,style);
                GUI.color=ink;
                bool hover=Px(r).Contains(Event.current.mousePosition);
                if(paged)DrawPager(r,!check&&hover);
                bubbleHit=r;
                RevealPageVoice();
                ReplyNavigation(r,hover);
            }
            style.wordWrap=false;
            GUI.color=old;
        }
    }
}
