// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;

namespace ArPet.Whale {
 public sealed partial class WhaleStudy {
    // The desk plane is hardware calibration. These values are just
    // room preferences. None is applied to the solved finger pose or the UI.
    const string FeelKey="WhaleHands.Source.Feel.v3.";
    static readonly string[] feelNames={"左右移动","前后伸手","抬起放下","镜头拉远","摔坐高度"};
    static readonly string[] feelOptions={"细致","一比一","宽范围"};
    static readonly int[] feelMin={55,55,55,30,3}, feelMax={200,220,170,100,10};
    // X, Z, Y in panel order. No hidden far-edge boost.
    static readonly int[,] distances={{80,80,80},{100,100,100},{190,220,150}};
    const int DefaultFallCm=6;
    readonly int[] feel={100,100,100,60,DefaultFallCm};
    float DizzyHeight=>feel[4]*.01f;
    Vector3 Sensitivity=>new Vector3(feel[0],feel[2],feel[1])*.01f;
    internal static Vector3 WideReach=>new Vector3(distances[2,0],distances[2,2],distances[2,1])*.01f;
    float PullSpeed=>feel[3]*.01f;
    static int SnapFeel(int row,float value)=>Mathf.Clamp(row==4?Mathf.RoundToInt(value):5*Mathf.RoundToInt(value/5f),feelMin[row],feelMax[row]);
    void LoadHandFeel(){
        if(check)return;
        for(int j=0;j<feel.Length;j++){
            int stored=PlayerPrefs.GetInt(FeelKey+j,feel[j]);
            if(stored>=feelMin[j]&&stored<=feelMax[j])feel[j]=SnapFeel(j,stored);
        }
    }
    void ApplyHandFeel(){
        if(hands)hands.Travel=Sensitivity;
    }
    void SaveHandFeel(){
        ApplyHandFeel();
        if(check)return;
        for(int j=0;j<feel.Length;j++)PlayerPrefs.SetInt(FeelKey+j,feel[j]);
        PlayerPrefs.Save();
    }
    int tuningRow=-1;
    void FinishTuning(){
        if(tuningRow<0)return;
        tuningRow=-1;SaveHandFeel();
    }
    int CurrentFeel{
        get{
            for(int k=0;k<3;k++)
                if(feel[0]==distances[k,0]&&feel[1]==distances[k,1]&&feel[2]==distances[k,2])return k;
            return -1;
        }
    }
    void ChooseHandFeel(int preset){
        for(int j=0;j<3;j++)feel[j]=distances[preset,j];
        SaveHandFeel();
    }
    string NudgeHandFeel(int n){
        for(int j=0;j<3;j++)feel[j]=SnapFeel(j,feel[j]+n);
        SaveHandFeel();
        return $"左右 {feel[0]}%    前后 {feel[1]}%    上下 {feel[2]}%";
    }

    void GuideFeel(float left,float top){
        for(int j=0;j<3;j++){
            var cap=new Rect(left+143*j,top,135,44);
            bool chosen=CurrentFeel==j;
            Paint(cap,chosen?Pine:Hot(cap)?Sand:Mint,15);
            TextAt(cap,feelOptions[j],17,chosen?Milk:Pine,true);
            if(Hit(cap,UIKey.FeelPreset+j))ChooseHandFeel(j);
        }
        if(SmallButton(new Rect(left+429,top,127,44),"恢复默认",false,UIKey.FeelReset)){
            feel[3]=60;feel[4]=DefaultFallCm;ChooseHandFeel(1);
        }
        for(int j=0;j<feel.Length;j++)FeelRow(left,top+57+j*48,j);
    }
    void FeelRow(float x,float y,int j){
        bool camera=j==3,landing=j==4;
        int step=landing?1:5;
        var mid=new Rect(x+152,y,277,42);
        var track=new Rect(mid.x+7,mid.center.y-4,mid.width-14,8);
        float u=Mathf.InverseLerp(feelMin[j],feelMax[j],feel[j]);
        float defaultMark=Mathf.InverseLerp(feelMin[j],feelMax[j],landing?DefaultFallCm:camera?60:100);
        Paint(new Rect(x,y,556,42),landing?Tea:camera?Sky:Color.white,15);
        TextAt(new Rect(x+14,y,82,42),feelNames[j],17,Ink,true,true);
        int v=feel[j];
        bool Nudge(bool plus){
            var b=new Rect(x+(plus?439:97),y+2,48,38);
            Paint(b,Hot(b)?Sand:Milk,13);
            TextAt(b,plus?"＋":"－",20,Blue,true);
            return Hit(b,UIKey.FeelDown+2*j+(plus?1:0));
        }
        if(Nudge(false))v-=step;
        if(Nudge(true))v+=step;
        Paint(track,Line,5);
        float width=track.width*u;
        if(width>0)Paint(new Rect(track.x,track.y,width,8),camera?Blue:Pine,5);
        Paint(new Rect(track.x+track.width*defaultMark-1,track.y-6,2,20),Gold,1);
        float cx=track.x+width;
        Paint(new Rect(cx-10,track.y-6,20,20),Ink,10);
        Paint(new Rect(cx-7,track.y-3,14,14),Hot(mid)?Gold:Milk,7);
        TextAt(new Rect(x+487,y,68,42),v+(landing?" 厘米":"%"),16,Blue,true);
        var e=Event.current;
        int ReadAt(float at)=>SnapFeel(j,Mathf.Lerp(feelMin[j],feelMax[j],Mathf.InverseLerp(track.x,track.xMax,at)));
        bool start=e.type==EventType.MouseDown&&e.button==0&&Px(mid).Contains(e.mousePosition);
        bool drag=tuningRow==j&&e.type==EventType.MouseDrag;
        bool release=tuningRow==j&&e.rawType==EventType.MouseUp&&e.button==0;
        bool pinch=Gesture(mid,UIKey.FeelBar+j);
        if(!InTransit&&(start||drag||release)){
            tuningRow=j;
            feel[j]=ReadAt(e.mousePosition.x/ui);
            ApplyHandFeel();
            if(release){FinishTuning();PanelSound();}
            if(e.type!=EventType.Used)e.Use();
            return;
        }
        if(pinch){v=ReadAt(clickedPoint.x);PanelSound();}
        v=SnapFeel(j,v);
        if(v!=feel[j]){feel[j]=v;SaveHandFeel();}
    }
 }
}
