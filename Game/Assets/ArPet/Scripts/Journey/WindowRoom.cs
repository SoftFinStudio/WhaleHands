// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System;
using UnityEngine;
using static ArPet.DeskArt;

namespace ArPet {
internal sealed partial class Journey {
    static readonly float[] Hours={14,16,17.65f,19.5f,22};
    float Now=>(float)DateTime.Now.TimeOfDay.TotalHours;
    float Hour=>Page==4?Now:Mathf.Lerp(Hours[Page],Hours[Page+1]-.02f,Mathf.Clamp01(elapsed/230+(unlocked?.18f:0)));
    Material view;
    void Scenery(){
        LoadMeshes("Room",apartment);
        desk.Cam.farClipPlane=10;
        view=Keep(new Material(Resources.Load<Shader>("Journey/Landscape")));
        view.SetFloat("_Page",sky);
        foreach(var m in apartment){
            if(m.name=="House/OutsideSky"){
                var dome=Part(root,m,view);dome.localScale=Vector3.one*1.39f;
            }else if(sky!=2&&m.name=="House/OutsideTree"){
                var tree=Part(root,m,view);
                tree.localScale=Vector3.one*(sky==1?1.92f:1.12f);
                tree.localPosition=V(sky==1?0:-1352,sky==1?-88:-672,0);
            }else if(sky!=2&&sky!=1&&m.name=="House/OutsideBlock"){
                for(int s=-1;s<=1;s+=2){
                    var block=Part(root,m,view,s*2000,sky==3?-1330:-1164,1217);
                    block.localScale=Vector3.one*.52f;
                }
            }
        }
        if(sky==3){
            var moon=Ell(root,994,-175,4830,205,205,205,Paint("FFF2BB",0,6));
            moon.GetComponent<Renderer>().shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }
    int sky;
    const int Columns=113, Rows=49;
    readonly Vector3[] fabric=new Vector3[Columns*Rows];
    Mesh cloth;
    Material Veil(string hex,float alpha,float edge=0){
        var m=Keep(new Material(Resources.Load<Shader>("Journey/Veil")));
        var c=Dye(hex);c.a=alpha;m.SetColor("_BaseColor",c);m.SetFloat("_Edge",edge);return m;
    }
    static Transform Rod(Transform parent,Vector3 a,Vector3 b,float radius,Material m){
        var tr=Disc(parent,0,0,0,radius,(b-a).magnitude*1000,m);
        tr.localPosition=(a+b)*.5f;tr.localRotation=Quaternion.FromToRotation(Vector3.up,b-a);
        return tr;
    }
    static Mesh Sheet(float width,float height,float left=0,float low=0,float span=1,float rise=1){
        var mesh=new Mesh{name="Window"};
        float x=width/2,y=height/2;
        mesh.vertices=new[]{V(-x,-y,0),V(x,-y,0),V(x,y,0),V(-x,y,0)};
        mesh.uv=new[]{new Vector2(left,low),new Vector2(left+span,low),new Vector2(left+span,low+rise),new Vector2(left,low+rise)};
        mesh.triangles=new[]{0,2,1,0,3,2};mesh.RecalculateNormals();return mesh;
    }
    int SkyIndex=>Page<4?Page:Now<7||Now>=18?3:0;
    void BuildRoom(){
        sky=SkyIndex;lightOn=false;cord=null;cloth=null;bird=null;
        if(Page==0){SummerRoom();return;}
        if(Page<=2)InitGrade();
        SetLook(Look);
        if(Page==1){Glasshouse();return;}
        if(Page==2){RailRoom();return;}
        Scenery();
        desk.Cam.fieldOfView=49.5f;
        var trim=Paint("DFD8C5",.35f);
        var trimDark=Paint("67584A");
        var wood=Paint("CEA47B",.25f,1);
        var board=Slab(root,0,-15,4,1740,30,636,15,wood,5);Solid(board,1740,30,636);
        Slab(root,0,14,327,1750,63,48,10,trim,4);
        Slab(root,0,44,313,1760,9,67,5,trim,3);
        Slab(root,0,47,294,1660,4,5,2,trimDark);
        foreach(int s in new[]{-1,1})
            Panel(root,1290*s,260,363,1660,620,24,5,trim);
        foreach(int sign in new[]{-1,1}){
            Slab(root,sign*446,295,349,32,600,39,6,trim);
            Slab(root,sign*426,295,352,8,600,14,3,trimDark);
        }
        MakeCurtain();
        Stereo();
        Books();
    }
    void Books(){
        var books=Node(root,"Summer reading",-342,0,160).Tilt(0,-9);
        for(int j=0;j<3;j++){
            var book=Node(books,"Volume",j*3,24*j+12,0).Tilt(0,j*7);
            Material binding=Paint(j==0?"2C6767":j==1?"A74C32":"B59461",.1f);
            Slab(book,0,0,0,166,21,176,3,Paint("E7D7BB"));
            Slab(book,-81,0,0,11,24,182,5,binding,4);
            for(int s=-1;s<=1;s+=2)Slab(book,0,s*11,0,172,2,182,3,binding);
            for(int i=-2;i<=2;i++)Slab(book,1,i*3,0,162,.45f,176.5f,1,Paint("C5A683"));
        }
        var pot=Node(books,"Cutting",10,72,2);
        Turn(pot,0,0,0,Paint("537D7D",.72f),0,0,31,0,40,12,45,40,32,57,16,63,16,77,12,77,12,54);
        for(int i=0;i<7;i++){
            var stem=Node(pot,"Sprig",0,69,0).Tilt(0,i*137);
            float h=55+14*(i%4);
            Rod(stem,V(0,-12,0),V(38,h,0),1.3f,Paint("687B35"));
            Ell(stem,40,h,0,38,72,6,Paint(i%2==0?"476C41":"809747")).Tilt(-30,i*32,48);
        }
    }
    void Stereo(){
        var t=Node(root,"MiniDisc",321,0,195).Tilt(0,-14);
        var silver=Paint("B5C6C6",.54f);
        var rim=Paint("46585C",.45f);
        Panel(t,0,57,0,208,113,76,15,silver,5);
        Panel(t,0,58,-39,192,96,4,11,rim);
        Panel(t,0,58,-42,185,90,4,9,Paint("DDDACB",.26f));
        Disc(t,-43,57,-46,39,6,Paint("45585F",.25f,4)).Tilt(90);
        Loop(t,-43,57,-49,38,1.6f,silver).Tilt(90);
        Panel(t,42,77,-46,77,29,5,4,rim);
        Panel(t,42,77,-49,70,23,2,3,Paint("84C8A9",0,6));
        for(int i=0;i<14;i++){
            float h=4+Mathf.Sin(i*.89f)*3+3;
            Panel(t,14+i*4.2f,70+h/2,-50.5f,2,h,1,.45f,rim);
        }
        for(int j=0;j<4;j++)Disc(t,11+j*13,41,-47,4.4f,7,j==0?Paint("B95836"):silver).Tilt(90);
        Disc(t,68,41,-52,12,17,rim).Tilt(90);
        Disc(t,68,41,-61,10,2,silver).Tilt(90);
        Rod(t,V(65,108,20),V(118,314,25),2,silver);
        var casework=Node(root,"Jewel case",335,0,26).Tilt(0,12);
        Slab(casework,0,4,0,133,8,123,3,rim);
        Disc(casework,3,9,0,57,1,Paint("96BCCA",.9f));
        Loop(casework,3,9.6f,0,51,.5f,Paint("E8E8C9",.9f));
        Disc(casework,3,10,0,19,1,Paint("426563"));Disc(casework,3,11,0,8,1,silver);
    }
    void MakeCurtain(){
        cloth=new Mesh{name="Muslin"};cloth.MarkDynamic();
        var tris=new int[(Columns-1)*(Rows-1)*6];int k=0;
        for(int j=0;j<Rows-1;j++)for(int i=0;i<Columns-1;i++){
            int a=j*Columns+i;
            tris[k++]=a;tris[k++]=a+Columns;tris[k++]=a+1;
            tris[k++]=a+1;tris[k++]=a+Columns;tris[k++]=a+Columns+1;
        }
        cloth.vertices=fabric;cloth.triangles=tris;Drape();
        var shade=Veil(sky==3?"B4C6E8":"FFFDE9",sky==3?.26f:.60f,.27f);
        foreach(int s in new[]{-1,1})Part(root,cloth,shade).localScale=new Vector3(s,1,1);
    }
    float wind=>.53f+Breeze(elapsed);
    void Drape(){
        for(int j=0;j<Rows;j++)for(int i=0;i<Columns;i++){
            float u=i/(Columns-1f),v=j/(Rows-1f),w=(1-v)*(1-u);
            float fold=Mathf.Sin(u*39+v*1.2f+wind*w*2),swell=Mathf.Sin(v*4+elapsed*2.2f+2*u);
            fabric[j*Columns+i]=V(321+u*445-62*w*wind+13*swell*(1-v),
                48+440*v+8*fold+38*w*wind,271+22*fold-155*wind*w+30*swell*w);
        }
        cloth.vertices=fabric;cloth.RecalculateNormals();cloth.RecalculateBounds();
    }
    void LightRoom(){
        float t=Page==4?Mathf.Abs(Now-12)/6:Mathf.Clamp01(elapsed/230);
        Vector4 c=sky==3?new Vector4(.17f,.26f,.48f,1):sky==2?
            new Vector4(1-.48f*t,.66f-.30f*t,.56f-.14f*t,1):new Vector4(1,.99f-.13f*t,.94f-.18f*t,1);
        Shader.SetGlobalVector("_TripLight",c);
        Vector3 p=root.position+V(98,178,57);
        Shader.SetGlobalVector("_TripLamp",new Vector4(p.x,p.y,p.z,lightOn?1:0));
        if(Page<=1)return;
        view.SetFloat("_Hour",t);
        if(Page==2)carriage.SetFloat("_Hour",t);
    }
    void RoomFrame(float dt){
        if(Page==4&&sky!=SkyIndex&&Hands[0].Held==null&&Hands[1].Held==null){Load(4);return;}
        if(Page==0){SummerFrame(dt);LightRoom();return;}
        if(cloth)Drape();
        LightRoom();
    }
}
}
