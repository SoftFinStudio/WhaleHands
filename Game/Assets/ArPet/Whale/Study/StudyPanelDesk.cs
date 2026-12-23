// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ArPet.Whale {
    public sealed partial class WhaleStudy {
        const int DeskCharLimit=2000;
        Keyboard deskKeyboard;
        bool deskComposing, holdDeskReturn;
        float deskCommittedAt=-1;

        Vector2 draftScroll;
        readonly GUIContent draftContent=new();
        float draftWidth, draftHeight;
        int draftCursor=-1, draftFont;

        // Only observe the composition flag while the editor is visible. In
        // particular, accepting a Chinese IME candidate is not a send action.
        void Update() {
            if (check) return;

            BindDeskKeyboard(typing && !EditingCard && Application.isFocused?Keyboard.current:null);
        }
        void OnDisable() => BindDeskKeyboard(null);
        void BindDeskKeyboard(Keyboard next) {
            if (deskKeyboard==next) return;
            if (deskKeyboard!=null) deskKeyboard.onIMECompositionChange-=DeskComposition;
            deskKeyboard=next;
            if (deskKeyboard!=null) deskKeyboard.onIMECompositionChange+=DeskComposition;
            holdDeskReturn=deskComposing=false; deskCommittedAt=-1;
        }
        void DeskComposition(IMECompositionString composition) {
            if (composition.Count==0 && deskComposing) deskCommittedAt=Time.unscaledTime;
            deskComposing=composition.Count>0;
        }
        static bool DeskReturn(KeyCode code,bool shift,bool composing,float sinceCommit) =>
            (code==KeyCode.Return || code==KeyCode.KeypadEnter) && !shift && !composing && sinceCommit>.12f;

        // Never send a silently truncated pasted paragraph as a real command.
        static int DeskCount(string text) {
            int count=0;
            for (int i=0;i<text.Length;i++,count++) {
                if (text[i]=='\0') return -1;
                if (!char.IsSurrogate(text[i])) continue;
                if (!char.IsSurrogatePair(text,i)) return -1;
                i++;
            }
            return count;
        }
        static bool DeskValid(string value) {
            if (string.IsNullOrWhiteSpace(value)) return false;
            int length=DeskCount(value);
            return length>0 && length<=DeskCharLimit;
        }

        float MeasureDraft(float boxWidth) {
            field.fontSize=Mathf.RoundToInt(18*ui);
            field.wordWrap=true; field.richText=false;
            field.alignment=TextAnchor.UpperLeft; field.clipping=TextClipping.Clip;
            field.padding.left=field.padding.right=field.padding.top=field.padding.bottom=0;
            float width=Mathf.Round((boxWidth-25)*ui)-Mathf.Max(24,19*ui);
            if (draftContent.text!=draft || draftWidth!=width || draftFont!=field.fontSize) {
                draftFont=field.fontSize;
                draftContent.text=draft; draftWidth=width;
                draftHeight=field.CalcHeight(draftContent,width)+2;
            }
            float line=Mathf.Max(1,field.lineHeight);
            return Mathf.Max(49,Mathf.Ceil(Mathf.Min(draftHeight,5*line+2))/ui+16);
        }
        void DeskEditor(Rect box) {
            Paint(box,Blue,17); Paint(Shrink(box,1.5f),Color.white,16);
            float line=Mathf.Max(1,field.lineHeight);
            // A fractional pixel of overflow would show a scrollbar on a single line.
            float height=Mathf.Ceil(Mathf.Max(line+2,Mathf.Min(5*line+2,draftHeight)))/ui;
            var viewport=Px(new Rect(box.x+15,box.center.y-height*.5f,box.width-25,height));
            bool overflow=draftHeight>viewport.height+1;
            var area=new Rect(0,0,draftWidth,overflow?draftHeight:viewport.height);
            if(!overflow)draftScroll=Vector2.zero;

            draftScroll=GUI.BeginScrollView(viewport,draftScroll,area);
            GUI.SetNextControlName("command");
            draft=GUI.TextArea(area,draft,16384,field);
            if (focus && Event.current.type==EventType.Repaint) {
                focus=false; GUI.FocusControl("command"); draftCursor=-1;
            }
            if (GUI.GetNameOfFocusedControl()=="command" && GUIUtility.keyboardControl!=0) {
                var editor=GUIUtility.GetStateObject(typeof(TextEditor),GUIUtility.keyboardControl) as TextEditor;
                if (editor!=null) {
                    // Keep the caret visible when pasting long material, while
                    // still allowing a separate scroll back to the beginning.
                    int cursor=Mathf.Clamp(editor.cursorIndex,0,draft.Length);
                    if (cursor!=draftCursor && draftContent.text==draft) {
                        draftCursor=cursor;
                        float y=field.GetCursorPixelPosition(area,draftContent,cursor).y;
                        draftScroll.y=Mathf.Clamp(draftScroll.y,Mathf.Max(0,y+line+2*ui-viewport.height),Mathf.Max(0,y));
                    }
                }
            }
            GUI.EndScrollView();
        }
        void ChatField() {
            // The text area expands upwards. Keep its lower edge and the
            // primary action in the same place while editing multiple lines.
            const float width=734;
            float boxWidth=width-243;
            float h=MeasureDraft(boxWidth)+28;
            var r=new Rect((sw-width)*.5f,sh-h-28,width,h);
            Shell(r,Milk,28);
            var avatar=new Rect(r.x+11,r.yMax-64,50,50);
            if(Hot(avatar))Paint(avatar,Sky,25);
            Stamp(0,avatar.x,avatar.y,avatar.width);
            if(Hit(avatar)){
                GUI.FocusControl(null);focus=true;ConfigureChat();return;
            }
            if(CloseButton(new Rect(r.xMax-51,r.yMax-57,36,36))){
                GUI.FocusControl(null);typing=false;dismissing=true;return;
            }
            var e=Event.current;
            bool enter=false;
            if(e.type==EventType.KeyUp&&(e.keyCode==KeyCode.Return||e.keyCode==KeyCode.KeypadEnter))
                holdDeskReturn=false;
            if(e.type==EventType.KeyDown&&!focus&&GUI.GetNameOfFocusedControl()=="command"&&
               !e.shift&&(e.keyCode==KeyCode.Return||e.keyCode==KeyCode.KeypadEnter)){
                enter=!holdDeskReturn&&DeskReturn(e.keyCode,e.shift,deskComposing,Time.unscaledTime-deskCommittedAt);
                holdDeskReturn=true;if(!deskComposing)e.Use();
            }
            var box=new Rect(r.x+69,r.y+13,boxWidth,h-28);
            DeskEditor(box);
            int count=DeskCount(draft);
            bool invalid=count<0||count>DeskCharLimit;
            bool send=!voice.Busy&&!voice.Recording&&!deskComposing&&!invalid&&!string.IsNullOrWhiteSpace(draft);
            var button=new Rect(box.xMax+11,r.yMax-61,99,44);
            if(invalid||count>DeskCharLimit-200){
                var counter=new Rect(box.xMax-135,r.y-37,134,31);
                Paint(counter,invalid?Petal:Milk,15);
                TextAt(counter,count<0?"文本无效":count+" / "+DeskCharLimit,15,invalid?Berry:Dusk,true);
            }
            if(!voice.Ready){
                if((SmallButton(button,"设置密钥",true)||enter)&&!check){
                    GUI.FocusControl(null);focus=true;ConfigureChat();
                }
            }else if(send) {
                if((SmallButton(button,"发送",true)||enter)&&!check&&DeskValid(draft)){
                    GUI.FocusControl(null);typing=false;
                    voice.Text(draft);draft="";draftScroll=Vector2.zero;
                }
            }else{
                Paint(button,Sky,15);TextAt(button,"发送",16,Dusk,true);
            }
        }
    }
}
