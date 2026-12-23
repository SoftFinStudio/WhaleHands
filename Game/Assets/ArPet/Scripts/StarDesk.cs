// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static ArPet.DeskArt;
namespace ArPet {
public sealed partial class StarDesk : MonoBehaviour {
    internal Journey Trip;
    public Camera Cam;
    readonly Transform[] bulbs=new Transform[3], caps=new Transform[3], loops=new Transform[3];
    readonly Vector3[] pegs={V(-127,0,63),V(0,0,92),V(127,0,63)};
    readonly string[] fruit={Pink,Amber,Mint};
    public void Make(){
        foreach(Light l in FindObjectsByType<Light>(FindObjectsSortMode.None))l.enabled=false;
        foreach(Volume vol in FindObjectsByType<Volume>(FindObjectsSortMode.None))vol.enabled=false;
        Cam=Camera.main;
        if(!Cam){Cam=Node(transform,"Lens").gameObject.AddComponent<Camera>();Cam.tag="MainCamera";Cam.gameObject.AddComponent<AudioListener>();}
        Cam.clearFlags=CameraClearFlags.SolidColor; Cam.backgroundColor=Dye("FFE9BF");
        Cam.transform.position=V(0,337,-473);Cam.transform.rotation=Quaternion.Euler(26.8f,0,0);
        Cam.fieldOfView=54;Cam.allowHDR=true;Cam.allowMSAA=true;Cam.nearClipPlane=.02f;Cam.farClipPlane=6;
        Cam.GetUniversalAdditionalCameraData().renderPostProcessing=true;
        var volume=Node(transform,"Soft focus").gameObject.AddComponent<Volume>();volume.isGlobal=true;volume.priority=10;
        var blur=volume.profile.Add<DepthOfField>(true);
        blur.mode.Override(DepthOfFieldMode.Gaussian);blur.gaussianStart.Override(.78f);blur.gaussianEnd.Override(1.36f);
        blur.gaussianMaxRadius.Override(.92f);blur.highQualitySampling.Override(true);
        volume.profile.Add<Tonemapping>(true).mode.Override(TonemappingMode.None);
        var glow=volume.profile.Add<Bloom>(true);glow.threshold.Override(.90f);glow.intensity.Override(.135f);glow.scatter.Override(.66f);
        var v=volume.profile.Add<Vignette>(true);v.intensity.Override(.137f);v.smoothness.Override(.46f);
        RenderSettings.skybox=null;RenderSettings.fog=false;
        RenderSettings.ambientMode=AmbientMode.Trilight;
        RenderSettings.ambientSkyColor=Dye("FFF4EF");RenderSettings.ambientEquatorColor=Dye("D2D0DB");
        RenderSettings.ambientGroundColor=Dye("E8BF9C");
        Light sun=Node(transform,"Four o'clock").gameObject.AddComponent<Light>();
        sun.type=LightType.Directional;sun.shadows=LightShadows.Soft;sun.intensity=1.25f;
        sun.shadowBias=.16f;sun.shadowNormalBias=.32f;sun.shadowStrength=.86f;
        sun.color=Dye("FFEDCF");sun.transform.forward=new Vector3(.72f,-1,-.62f).normalized;RenderSettings.sun=sun;
        transform.position=V(0,0,45);Cam.transform.position=V(0,337,-428);
        for(int i=0;i<3;i++)pegs[i]+=transform.position;
        if(Trip!=null)return;
        Room(); Notebook(); Player(); Dressing(); Keepsakes();
        for(int i=0;i<3;i++){
            Pencil(i);
            loops[i]=Node(transform,"Bangle "+i,(i-1)*135,10,i==1?-82:-58).Tilt(0,26-19*i);
            Loop(loops[i],0,0,0,45,9,Paint(fruit[i],.94f,3));
        }
    }
    Transform charm;
    readonly Transform[] motes=new Transform[22];
    readonly Vector3[] drift=new Vector3[22];
    void Keepsakes(){
        charm=Node(transform,"Window charm",203,428,388);
        Disc(charm,0,-85,0,.82f,173,Paint("EEB566",.45f));
        for(int i=0;i<5;i++)Ell(charm,0,-94-i*15,0,10,12,10,Paint(i%2==0?Cream:Pink,.64f));
        Loop(charm,0,-191,0,25,2.2f,Paint("FFAE45",.66f)).Tilt(90);
        Star(charm,0,-191,0,19,Paint("FFBF36",.84f)).Tilt(0,0,12);
        Ell(charm,0,-220,0,8,8,8,Paint(Cream,.54f));
        Ell(charm,0,-236,0,13,24,13,Paint("44C8D6",.82f));
        var rnd=new System.Random(481);
        for(int i=0;i<motes.Length;i++){
            float r=(float)rnd.NextDouble()*1.8f+.96f;
            drift[i]=V(rnd.Next(-423,424),rnd.Next(98,324),rnd.Next(125,343));
            motes[i]=Ell(transform,0,0,0,r,r,r,Paint("FFFFD9",0,6));
        }
        // Bent wire bookmarks on the pile at the right.
        for(int i=0;i<2;i++){
            var clip=Node(transform,"Paper clip",331+i*54,29,117-i*3).Tilt(24,0,20-i*39);
            var wire=Paint(i==0?Pink:Blue,.52f);
            void Pin(float ax,float ay,float bx,float by){
                float length=Mathf.Sqrt((ax-bx)*(ax-bx)+(ay-by)*(ay-by));
                var tr=Disc(clip,(ax+bx)*.5f,(ay+by)*.5f,0,1.9f,length+1,wire);
                tr.localRotation=Quaternion.FromToRotation(Vector3.up,new Vector3(bx-ax,by-ay,0));
            }
            Pin(-13,-24,-13,21);Pin(13,21,13,-24);Pin(-6,-24,-6,14);Pin(6,14,6,-16);
            for(int j=0;j<12;j++){
                float a=j*Mathf.PI/12,b=(j+1)*Mathf.PI/12;
                Pin(13*Mathf.Cos(a),21+13*Mathf.Sin(a),13*Mathf.Cos(b),21+13*Mathf.Sin(b));
                Pin(3.5f+9.5f*Mathf.Cos(a),-24-9.5f*Mathf.Sin(a),3.5f+9.5f*Mathf.Cos(b),-24-9.5f*Mathf.Sin(b));
                Pin(6*Mathf.Cos(a),14+6*Mathf.Sin(a),6*Mathf.Cos(b),14+6*Mathf.Sin(b));
            }
            var filters=clip.GetComponentsInChildren<MeshFilter>();
            var parts=new CombineInstance[filters.Length];
            for(int j=0;j<filters.Length;j++){
                parts[j].mesh=filters[j].sharedMesh;
                parts[j].transform=clip.worldToLocalMatrix*filters[j].transform.localToWorldMatrix;
                filters[j].gameObject.SetActive(false);
            }
            var mesh=new Mesh{name="Bent wire"};mesh.CombineMeshes(parts);
            Part(clip,mesh,wire);
        }
    }
    void Breeze(){
        float t=Time.time;
        charm.localRotation=Quaternion.Euler(0,Mathf.Sin(t*.61f)*19,Mathf.Sin(t*1.8f)*4);
        for(int i=0;i<motes.Length;i++){
            float u=t*(.28f+.07f*(i%5))+i*3.76f;
            motes[i].localPosition=drift[i]+V(Mathf.Sin(u)*16,Mathf.Cos(u*1.6f)*22,Mathf.Sin(u*.8f)*9);
            float s=.67f+.55f*Mathf.Sin(u*2);
            motes[i].localScale=Vector3.one*(s*.0027f);
        }
    }
    void Room(){
        var t=Node(transform,"After school");
        var desk=Slab(t,0,-26,10,1550,40,915,63,Paint("ECC08D",.04f,1),5);
        Solid(desk,1550,40,915);
        Material cream=Paint(Cream);
        Slab(t,0,13,439,1900,38,123,8,cream,5);
        Slab(t,0,36,453,1850,12,114,8,Paint("F6CC97",.1f,1),4);
        var sky=Paint("FFFFFF",0,5);sky.SetTexture("_MainTex",Resources.Load<Texture2D>("StarDesk/School"));
        Mesh quad=new Mesh{name="Out the window"};
        quad.vertices=new[]{V(-1060,-98,0),V(-1060,481,0),V(1060,481,0),V(1060,-98,0)};
        quad.uv=new[]{Vector2.zero,Vector2.up,Vector2.one,Vector2.right};quad.triangles=new[]{0,1,2,0,2,3};quad.RecalculateNormals();
        Part(t,quad,sky,0,0,610);
        for(int side=-1;side<=1;side+=2){
            Slab(t,side*513,306,465,42,560,69,6,cream);
            Slab(t,side*556,306,482,27,567,49,5,Paint("EAC49E"));
            for(int j=0;j<6;j++) Ell(t,side*(660+j*42),258,393-14*(j%2),84,625,66,Paint(j%2==0?"FFD9B4":"FFF1D6",0));
        }
    }
    void Notebook(){
        var t=Node(transform,"Exercise book");
        var book=Slab(t,0,-5,-4,581,9,374,26,Paint("45AAC3",.46f),3);
        Slab(t,0,-2.7f,-4,570,5,368,23,Paint("FFDB9D"));
        Slab(t,0,-1,-4,567,2,365,22,Paint("FFF8D9",.0f,2),.7f);
        Solid(book,574,10,370);
        // rounded separator tabs
        for(int i=0;i<3;i++) {
            Slab(t,291,-3.1f,88-i*53,44,4,42,10,Paint(fruit[i],.42f));
            Star(t,299,-.8f,89-i*53,7,Paint(Paper)).Tilt(90);
        }
        for(int i=0;i<12;i++){
            float z=-148+i*26.6f;
            Ell(t,-265,0,z,9,1,9,Paint("916376"));
            Loop(t,-279,1,z,13,2,Paint("F9AE58",.62f)).Tilt(90);
        }
        Slab(t,-241,.13f,-5,1.1f,.22f,354,.3f,Paint("FDA39A"));
        for(int i=0;i<3;i++){
            Vector3 p=(pegs[i]-transform.position)*1000;
            Disc(t,p.x,.25f,p.z,58,.45f,Paint(new[]{"FFD4CE","FFE4A3","AFF2E2"}[i]));
            Loop(t,p.x,.54f,p.z,55,.68f,Paint(Cream));
            for(int j=-1;j<=1;j+=2)Star(t,p.x+j*36,1,p.z-27,5,Paint(Paper)).Tilt(90,j*20);
        }
        for(int i=0;i<2;i++){
            var patch=Node(t,"Sticker",i==0?-189:196,.6f,i==0?112:-120).Tilt(0,i==0?-20:16);
            Star(patch,0,0,0,18,Paint("FFFFFF")).Tilt(90).localScale=new Vector3(1,1,.10f);
            Star(patch,0,.5f,0,14,Paint(i==0?Amber:Blue)).Tilt(90).localScale=new Vector3(1,1,.10f);
            Star(patch,21,0,9,7,Paint(Pink)).Tilt(90).localScale=new Vector3(1,1,.18f);
        }
    }
    void Pencil(int i){
        var t=Node(transform,"Pencil post "+i);t.position=pegs[i];
        var c=Paint(fruit[i],.43f); var biscuit=Paint("E99D58",.23f);var trim=Paint(Cream,.4f);
        Disc(t,0,3,0,26,5,biscuit);Disc(t,0,6,0,24,3,trim);Disc(t,0,8,0,21,2,c);
        float h=i==1?80:62;
        Disc(t,0,h*.5f,0,11.6f,h,c);
        Disc(t,0,h-8,0,12.5f,11,trim);
        foreach(float a in new[]{-12,-9,-4})Disc(t,0,h+a,0,12.8f,1,Paint("E7A258",.78f));
        Star(t,0,23,-11.5f,6.8f,trim).Tilt(0,0,12);
        var head=caps[i]=Node(t,"Eraser",0,h+11,0).Tilt(19,10*(i-1));
        string dough=i==0?"FFCBCC":i==1?"FFE89E":"BCF7DA";
        Material icing=Paint(dough,.23f),choc=Paint("552C3C",.32f);
        Ell(head,0,0,0,39,34,35,icing);
        for(int j=-1;j<=1;j+=2){
            if(i!=1){
                Ell(head,11*j,13,0,i==0?9:11,i==0?22:11,9,icing).Tilt(0,0,-j*12);
                Ell(head,11*j,14,-3.6f,5,i==0?14:6,2.4f,Paint(Pink)).Tilt(0,0,-j*12);
            }
            Ell(head,6.8f*j,1,-16.4f,3.1f,4.6f,2.3f,choc);
            Ell(head,6.8f*j-.5f,2,-17.65f,1,1,.48f,Paint("FFFFFF",0,6));
            Ell(head,10*j,-3,-14.8f,5,2.8f,1.8f,Paint("FF7B7D")).Tilt(0,-j*27);
        }
        if(i==1){
            Ell(head,0,-2,-17.9f,8,4,3.5f,Paint("FF792E",.4f));
            Ell(head,-3,17,0,5,10,5,c).Tilt(0,0,37);Ell(head,3,17,0,5,9,5,c).Tilt(0,0,-32);
        }else{
            Ell(head,0,-1,-17.7f,3,2,1,choc);
            for(int j=-1;j<=1;j+=2)Ell(head,1*j,-2.6f,-17.5f,1,2.8f,1,choc).Tilt(0,0,j*40);
        }
        var pole=t.gameObject.AddComponent<CapsuleCollider>();pole.radius=.012f;pole.height=h*.001f+.012f;
        pole.center=V(0,h/2,0);
        var cap=t.gameObject.AddComponent<SphereCollider>();cap.radius=.0196f;cap.center=V(0,h+11,0);
        var baseCol=t.gameObject.AddComponent<SphereCollider>();baseCol.radius=.026f;baseCol.center=V(0,-17,0);
    }
    void Player(){
        var t=Node(transform,"Pocket stereo",-310,50,287).Tilt(-9,-14,0);
        var caseMat=Paint("68CFDC",.61f);
        var shell=Panel(t,0,0,0,234,119,64,30,caseMat,17);
        Solid(shell,226,60,112);
        Panel(t,0,0,-23,227,108,27,27,Paint("A8F6ED",.66f),10);
        Panel(t,0,0,-33,216,99,13,25,Paint("FFF0CE",.52f),5);
        Panel(t,-30,8,-40,123,63,7,15,Paint("CE976F",.37f),2);
        Panel(t,-30,9,-43,118,57,7,12,Paint("385776",.55f),2);
        Panel(t,-30,9,-47,108,46,2,8,Paint("8BEECF",.27f,6));
        for(int i=0;i<3;i++){
            bulbs[i]=Star(t,-62+i*32,9,-50,15,Paint("459996",.1f));
        }
        for(int i=0;i<5;i++)
            Panel(t,-77+i*22,-32,-41,17,11,6,4,Paint(i==0?Pink:i==1?Amber:"B9C4CC",.6f),2);
        Disc(t,69,4,-40,32,4,Paint("FAB589",.3f)).Tilt(90);
        Disc(t,69,4,-43,29,4,Paint("F9C898",.1f)).Tilt(90);
        Loop(t,69,4,-45,32,3,Paint("FAD277",.57f)).Tilt(90);
        for(int j=-3;j<=3;j++){
            int k=3-Mathf.Abs(j);
            for(int i=-k-1;i<=k+1;i++)Ell(t,69+6*i,4+6*j,-45.3f,3.6f,3.6f,1.4f,Paint("BC7255"));
        }
        for(int i=0;i<3;i++)Disc(t,-66+i*35,60,0,11,7,Paint(i==0?Pink:Cream,.57f));
        var handle=Node(t,"Carry handle",0,56,5);
        foreach(int q in new[]{-1,1})Panel(handle,q*74,14,0,11,37,12,5,caseMat,4);
        Panel(handle,0,32,0,158,13,13,6,caseMat,5);
        Panel(handle,0,32,0,87,16,17,7,Paint(Cream,.46f),5);
    }
    void Books(Transform t){
        var pages=Paint("FFEAC7");
        for(int i=0;i<3;i++){
            var book=Node(t,"Book",i*4,13+i*37,0).Tilt(0,i*9-12);
            var cover=Paint(new[]{"758ADB","F19387","FFE38C"}[i]);
            Solid(Slab(book,0,0,0,216,31,159,10,pages,3),217,36,160);
            for(int j=-1;j<=1;j+=2)Slab(book,0,17*j,0,220,4,162,10,cover);
            Slab(book,-108,0,0,12,37,162,5,cover,5);
            Slab(book,33,14,-73,23,1.5f,55,2,Paint(i==1?Mint:Pink)).Tilt(0,-8);
            for(int j=0;j<4;j++)Slab(book,0,j*6-11,-79.5f,195,.7f,.7f,.25f,Paint("E8B989"));
        }
    }
    void Dressing(){
        var t=Node(transform,"Desk treasures");
        Books(Node(t,"Stories",419,0,237).Tilt(0,-12));
        Books(Node(t,"Atlas",-510,0,130).Tilt(0,18));
        // Big ribbed flower pot and a spray of stems.
        var pot=Node(t,"Buttercups",-458,101,127);
        Turn(pot,0,0,0,Paint("FFA49C",.48f),0,0,48,0,52,6,63,88,69,91,69,104,63,106,57,100,50,23,0,20);
        Disc(pot,0,94,0,58,5,Paint("894933"));
        var green=Paint("62B993",.23f);
        for(int j=0;j<11;j++){
            var stem=Node(pot,"Sprig",0,89,0).Tilt(0,j*137,0);
            var stalk=Node(stem,"Stalk").Tilt(0,0,16+j*4);
            float h=134-(j%3)*21;
            Disc(stalk,0,h*.35f,0,2,h*.70f,green);
            Ell(stalk,12,h*.73f,0,25,65,35,j%2==0?green:Paint("A8D95F")).Tilt(0,0,-42);
            if(j%2==0){
                Disc(stalk,0,h*.85f,0,2,h*.31f,green);
                var bloom=Node(stalk,"Daisy",0,h,0);
                bloom.rotation=Quaternion.Euler(-17,-22+j*3,j*17);
                for(int k=0;k<7;k++){
                    float a=360*k/7f;
                    Ell(bloom,17*Mathf.Sin(a*Mathf.Deg2Rad),17*Mathf.Cos(a*Mathf.Deg2Rad),0,15,29,12,Paint(Paper)).Tilt(0,0,-a);
                }
                Ell(bloom,0,0,-7,22,23,15,Paint(Amber));
            }
        }
        var cup=Node(t,"Pencil tin",411,105,242).Tilt(0,12);
        Turn(cup,0,0,0,Paint("A292E2",.47f),0,0,47,0,55,9,59,128,58,133,54,134,52,127,46,13,0,13);
        Disc(cup,0,21,0,54,16,Paint("F8BE80",.58f));
        Loop(cup,0,131,0,57,4,Paint("FFE9BD",.6f));
        Star(cup,0,79,-59,26,Paint(Cream)).Tilt(0,0,13);
        Star(cup,0,79,-63,19,Paint(Amber,.66f)).Tilt(0,0,13);
        for(int i=0;i<6;i++){
            var pen=Node(cup,"Colour stick",0,12,(i%3-1)*24).Tilt(i%2*10-6,0,16-i*6);
            float h=186+i*13;
            Disc(pen,0,h/2,0,10,h,Paint(new[]{Pink,Blue,Amber,Mint,"FFAEB9","78CAFF"}[i],.3f));
            Turn(pen,0,h,0,Paint("FFD1AB"),10,0,3,20);
            Turn(pen,0,h,0,Paint(Ink),3,20,0,26);
        }
        // Tiny town built from erasers.
        for(int i=0;i<3;i++){
            var house=Node(t,"House",106+61*i,-5,365-i*9).Tilt(0,12-i*9);
            float h=i==1?91:65;
            Panel(house,0,h/2,0,51,h,46,6,Paint(Cream),4);
            for(int j=-1;j<=1;j+=2)Panel(house,j*16,h+5,0,43,10,60,4,Paint(fruit[i])).localRotation=Quaternion.Euler(0,0,-j*32)*Quaternion.Euler(-90,0,0);
            Panel(house,0,13,-24,14,25,3,6,Paint("AD6255"));
            Disc(house,0,h-14,-24,9,3,Paint("78C7E1",.43f)).Tilt(90);
            Solid(house,52,2*h,49);
        }
        // Loose tape rolls.
        for(int i=0;i<2;i++){
            var tape=Node(t,"Washi",378+i*8,8+i*27,16);
            Turn(tape,0,0,0,Paint(i==0?Mint:Pink,.26f),33,-13,44,-13,45,-12,45,12,44,13,33,13);
            Turn(tape,0,0,0,Paint(Cream),35,13,31,13,31,-13,35,-13);
            for(int j=0;j<16;j++){
                float a=j*Mathf.PI/8;
                Ell(tape,45*Mathf.Sin(a),0,45*Mathf.Cos(a),6,6,6,Paint(Cream));
            }
            Solid(tape,77,26,77);
        }
    }
}
}
