// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ArPet.Whale {
    internal sealed partial class StudyChatSettings {
        static readonly Color32 Ink=new(48,63,99,255), Blue=new(63,92,147,255), Dusk=new(87,101,128,255),
            Milk=new(255,250,237,255), Sand=new(255,232,185,255), Gold=new(236,175,99,255),
            Line=new(224,205,177,255), Petal=new(255,221,220,255), Berry=new(172,60,93,255),
            Sky=new(222,237,248,255), Mist=new(238,245,251,255), Tea=new(253,240,215,255),
            Mint=new(199,235,222,255), Pine=new(36,105,95,255);
        const string NameId="chat.nick", RoleId="chat.role", NoteId="chat.memory", SecretId="chat.secret";
        Texture2D icons;
        Font font;
        GUIStyle label,field,multi;
        readonly GUIContent content=new();
        Vector2 roleScroll,noteScroll;
        int roleCaret,noteCaret,opened;
        float scale,x,y,lastComposition;
        Keyboard keyboard;
        bool composing,discard;
        string focus;
        bool CommitInProgress => composing || Time.unscaledTime-lastComposition<.13f;

        internal void Open() {
            if(Editing)return;
            draft=card.Draft();
            entered="";
            clearKey=discard=false;
            opened=Time.frameCount;
            roleScroll=noteScroll=Vector2.zero;
            roleCaret=noteCaret=-1;
            composing=false;lastComposition=-1;
            issue=cardUnreadable?"读不到本机角色卡，暂用默认设定。":
                vaultUnknown?"暂时读不到已存密钥。请检查 Windows 凭据后重试。":"";
            focus=null;
        }
        void AskClose() {
            if(CommitInProgress)return;
            if(!Dirty){Close();return;}
            discard=!discard;
            GUI.FocusControl(null);
        }
        void Close() {
            Bind(null);
            GUI.FocusControl(null);
            GUIUtility.keyboardControl=0;
            draft=null;
            entered=issue=content.text="";
        }
        public void Dispose() {
            Bind(null);
            Key=entered="";
            draft=null;
            if(icons)UnityEngine.Object.Destroy(icons);
            if(font)UnityEngine.Object.Destroy(font);
        }
        void Bind(Keyboard k) {
            if(k==keyboard)return;
            if(keyboard!=null)keyboard.onIMECompositionChange-=Composition;
            if(k!=null)k.onIMECompositionChange+=Composition;
            keyboard=k;
            composing=false;
        }
        void Composition(IMECompositionString c) {
            if(composing && c.Count==0)lastComposition=Time.unscaledTime;
            composing=c.Count!=0;
        }
        void Prepare() {
            if(label!=null)return;
            font=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei UI","Microsoft YaHei","SimHei","Arial"},32);
            label=new GUIStyle(GUIStyle.none) {font=font,richText=false,clipping=TextClipping.Clip};
            field=new GUIStyle(label){alignment=TextAnchor.MiddleLeft};
            field.normal.textColor=field.hover.textColor=field.active.textColor=field.focused.textColor=Ink;
            multi=new GUIStyle(field){wordWrap=true,alignment=TextAnchor.UpperLeft};
            var atlas=Resources.Load<TextAsset>("WhaleStudy/SeaLetters");
            if(atlas) {
                icons=new Texture2D(2,2,TextureFormat.RGBA32,true);
                icons.LoadImage(atlas.bytes,true);
                icons.wrapMode=TextureWrapMode.Clamp;
                icons.filterMode=FilterMode.Trilinear;
            }
        }
        Rect Box(float a,float b,float w,float h)=>new(Mathf.Round(x+a*scale),Mathf.Round(y+b*scale),
            Mathf.Round(w*scale),Mathf.Round(h*scale));
        void Paint(float a,float b,float w,float h,Color c,float radius=0) =>
            GUI.DrawTexture(Box(a,b,w,h),Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,c,0,radius*scale);
        void Text(float a,float b,float w,float h,string s,int size,Color color,bool bold=false,bool center=false) {
            label.fontSize=Mathf.Max(1,Mathf.RoundToInt(size*scale));
            label.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
            label.normal.textColor=color;
            label.alignment=center?TextAnchor.MiddleCenter:TextAnchor.MiddleLeft;
            GUI.Label(Box(a,b,w,h),s,label);
        }
        bool Button(float a,float b,float w,float h,string s,bool primary=false,bool alert=false) {
            Rect r=Box(a,b,w,h);
            bool hot=r.Contains(Event.current.mousePosition);
            Paint(a,b,w,h,primary?hot?Blue:Ink:alert?Petal:hot?Sand:Tea,Mathf.Min(h/2,14));
            Text(a,b,w,h,s,16,primary?Milk:alert?Berry:Ink,true,true);
            return GUI.Button(r,GUIContent.none,GUIStyle.none);
        }
        void Border(float a,float b,float w,float h,string id) {
            bool active=GUI.GetNameOfFocusedControl()==id;
            Paint(a,b,w,h,active?Blue:Line,13);
            Paint(a+1.5f,b+1.5f,w-3,h-3,Color.white,12);
        }
        string Area(float top,float height,string id,string s,ref Vector2 scroll,ref int caret) {
            Border(28,top,512,height,id);
            Rect view=Box(41,top+9,492,height-18);
            float width=view.width-Mathf.Max(22,18*scale);
            content.text=s;
            var body=new Rect(0,0,width,Mathf.Max(view.height,multi.CalcHeight(content,width)+6*scale));
            scroll=GUI.BeginScrollView(view,scroll,body);
            GUI.SetNextControlName(id);
            string value=GUI.TextArea(body,s,16384,multi);
            if(GUI.GetNameOfFocusedControl()==id && GUIUtility.keyboardControl!=0 && value==s) {
                var editor=GUIUtility.GetStateObject(typeof(TextEditor),GUIUtility.keyboardControl) as TextEditor;
                if(editor!=null && caret!=editor.cursorIndex) {
                    caret=Mathf.Clamp(editor.cursorIndex,0,s.Length);
                    float cy=multi.GetCursorPixelPosition(body,content,caret).y;
                    scroll.y=Mathf.Clamp(scroll.y,Mathf.Max(0,cy+multi.lineHeight+2*scale-view.height),Mathf.Max(0,cy));
                }
            }
            GUI.EndScrollView();
            return value;
        }
        void Counter(float top,string id,int count,int limit) {
            if(count<=limit && GUI.GetNameOfFocusedControl()!=id)return;
            Text(418,top,122,28,count+" / "+limit,14,count>limit?Berry:Dusk,false,true);
        }
        void Role() {
            Text(29,76,98,42,"我的称呼",17,Ink,true);
            Border(126,76,414,42,NameId);
            GUI.SetNextControlName(NameId);
            bool showAddressCount=GUI.GetNameOfFocusedControl()==NameId || draft.address.Length>NameLimit;
            draft.address=GUI.TextField(Box(139,78,showAddressCount?280:388,38),draft.address,512,field);
            Counter(83,NameId,draft.address.Length,NameLimit);
            Text(29,128,288,28,"性格与语气",17,Ink,true);
            Counter(128,RoleId,draft.role.Length,RoleLimit);
            draft.role=Area(161,163,RoleId,draft.role,ref roleScroll,ref roleCaret);
            Text(29,333,288,28,"记忆",17,Ink,true);
            Counter(333,NoteId,draft.note.Length,NoteLimit);
            draft.note=Area(366,72,NoteId,draft.note,ref noteScroll,ref noteCaret);
        }
        void Switch(float top,string title,ref bool on) {
            Rect hit=Box(574,top,292,76);
            bool hot=hit.Contains(Event.current.mousePosition);
            Text(582,top,210,76,title,17,Ink,true);
            Paint(810,top+25,48,26,on?Pine:hot?Blue:new Color32(138,154,175,255),13);
            Paint(on?834:813,top+28,20,20,Color.white,10);
            if(GUI.Button(hit,GUIContent.none,GUIStyle.none))on=!on;
        }
        void Connection() {
            Paint(560,76,320,362,Mist,21);
            Text(582,94,184,38,"DeepSeek Flash",20,Ink,true);
            bool hasKey=!clearKey && (entered.Length!=0 || Key.Length!=0);
            bool showClear=hasKey || clearKey || vaultUnknown;
            Paint(772,98,86,30,hasKey?Mint:Tea,15);
            Text(772,98,86,30,clearKey?"待清除":entered.Length>0?"待保存":vaultUnknown?"读取失败":stored?"已记住":"待设置",15,hasKey?Pine:Dusk,true,true);
            Text(582,150,112,34,"API Key",17,Ink,true);
            if(Button(786,150,72,34,"粘贴") && !preview) {
                // Only a deliberate click reads the clipboard. Keep its contents
                // out of the card, labels and any error messages.
                string pasted=(GUIUtility.systemCopyBuffer??"").Trim();
                if(ValidKey(pasted)) {
                    entered=pasted;clearKey=false;issue="";
                    GUI.FocusControl(null);
                } else issue="剪贴板里没有完整的 API Key。";
            }
            if(showClear) {
                if(Button(706,150,72,34,clearKey?"撤回":"清除",false,!clearKey)) {
                    entered="";clearKey=!clearKey && (Key.Length!=0 || vaultUnknown);
                    GUI.FocusControl(null);
                }
            }
            Border(580,194,280,44,SecretId);
            GUI.SetNextControlName(SecretId);
            string value=GUI.PasswordField(Box(593,196,254,40),entered,'●',KeyLimit+1,field);
            if(value!=entered) { entered=value;clearKey=false; }
            if(stored && !clearKey && entered.Length==0 && GUI.GetNameOfFocusedControl()!=SecretId)
                Text(593,196,254,40,"●●●●●●●●",15,Dusk);
            Paint(582,262,276,1,Sky);
            Switch(263,"联网搜索",ref draft.web);
            Paint(582,339,276,1,Sky);
            Switch(340,"分享书房近况",ref draft.includeRoom);
        }
        void DrawPanel() {
            const float w=908,h=522;
            scale=Mathf.Max(.1f,Mathf.Min(Screen.width/(w+48),Screen.height/(h+58)));
            scale=Mathf.Min(scale,Mathf.Lerp(1,2.3f,Mathf.InverseLerp(720,2160,Screen.height)));
            x=(Screen.width-w*scale)*.5f;
            y=(Screen.height-h*scale)*.5f;
            field.fontSize=multi.fontSize=Mathf.Max(1,Mathf.RoundToInt(17*scale));
            GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),Texture2D.whiteTexture,ScaleMode.StretchToFill,
                true,0,new Color(.08f,.12f,.22f,.55f),0,0);
            Paint(0,7,w,h,new Color(.1f,.11f,.2f,.27f),30);
            Paint(0,0,w,h,Ink,30);
            Paint(2,2,w-4,h-4,Color.white,28);
            Paint(5,5,w-10,h-10,Milk,25);
            if(icons)GUI.DrawTextureWithTexCoords(Box(22,10,56,56),icons,new Rect(0,.8f,.25f,.2f));
            Text(86,16,362,44,"角色卡",24,Ink,true);
            if(Button(838,18,42,40,"×")) { AskClose(); return; }
            bool enabled=GUI.enabled;
            GUI.enabled=enabled&&!discard;
            Role();
            Connection();
            GUI.enabled=enabled;
            Paint(28,454,852,1,Line);
            if(discard) {
                Text(29,467,520,40,"放弃未保存的修改？",17,Berry,true);
                if(Button(642,467,108,40,"放弃修改",false,true))Close();
                if(Button(762,467,118,40,"继续编辑",true))discard=false;
            } else {
                if(Button(28,467,134,40,"恢复默认性格")) {
                    draft.role=DefaultRole;roleScroll=Vector2.zero;
                    GUI.FocusControl(null);
                }
                if(issue.Length>0)Text(177,467,460,40,issue,15,Berry);
                if(Button(654,467,96,40,"取消")) { AskClose(); return; }
                if(Button(762,467,118,40,"保存",true) && !CommitInProgress) { Save(); return; }
            }
            if(focus!=null && Event.current.type==EventType.Repaint){GUI.FocusControl(focus);focus=null;}
        }
        internal void Draw() {
            if(!Editing)return;
            Prepare();
            Bind(Application.isFocused ? Keyboard.current:null);
            var e=Event.current;
            if(e.type==EventType.KeyDown) {
                if(e.keyCode==KeyCode.Escape || e.keyCode==KeyCode.F6) {
                    if(Time.frameCount!=opened)AskClose();
                    e.Use();return;
                }
                if(e.control && e.keyCode==KeyCode.S) {
                    if(!discard && !CommitInProgress)Save();
                    e.Use();return;
                }
                if(e.keyCode==KeyCode.Tab || e.character=='\t') {
                    if(!discard && !CommitInProgress) {
                        var items=new[]{NameId,RoleId,NoteId,SecretId};
                        int i=Array.IndexOf(items,GUI.GetNameOfFocusedControl());
                        focus=items[(i+(e.shift?3:1))%4];
                    }
                    e.Use();
                }
            }
            var old=GUI.color;
            GUI.color=Color.white;
            try { DrawPanel(); }
            finally { GUI.color=old; }
        }
    }
}
