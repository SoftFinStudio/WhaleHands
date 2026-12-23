// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
namespace ArPet.Whale {
 internal sealed partial class StudyScenery {
    static Kit Pole(){
        var k=new Kit();
        k.Rod(P(0,-.053f),P(0,.167f),.0038f,.0021f,Ink);
        k.Box(P(.005f,.152f),P(.029f,.003f,.007f),Ink);
        k.Bar(P(.014f,.151f),P(0,.129f),.00095f,Ink);
        for(int j=-1;j<=1;j++){
            var insulator=P(.009f*j+.005f,.153f);
            k.Bar(insulator,insulator+Vector3.up*.005f,.0013f,j==0?Teal:Sand);
        }
        for(int i=0;i<14;i++){
            Vector3 Wire(float t)=>P(.014f+PoleStep*t,.158f-.053f*t*(1-t),.003f);
            k.Bar(Wire(i/14f),Wire((i+1)/14f),.00055f,Ink,4);
        }
        k.Box(P(0,.048f,-.0034f),P(.01f,.017f,.003f),Rust);
        k.Box(P(0,.049f,-.0052f),P(.0076f,.0039f,.001f),Shell);
        return k;
    }
    static void Tree(Kit k,Vector3 root,float h,int color){
        float s=h*.31f;
        k.Rod(root,root+Vector3.up*h*.69f,.109f*s,.054f*s,Ink,5);
        k.Rod(root+Vector3.up*h*.21f,root+Vector3.up*h*.78f,s,s*.14f,color,7);
        k.Rod(root+Vector3.up*h*.47f,root+Vector3.up*h,s*.72f,0,color==Pine?Jade:color,7);
    }
    static Kit Brush(){
        var k=new Kit();
        k.Box(P(.353f,.006f,-.002f),P(.706f,.0021f,.0019f),Ink);
        k.Box(P(.353f,.00735f,-.002f),P(.706f,.0006f,.0019f),0x9D7159);
        var rng=new System.Random(572);
        for(int i=0;i<9;i++){
            float x=i*.706f/9;
            k.Box(P(x,0,-.002f),P(.0021f,.025f,.0021f),Fir);
            k.Box(P(x,.013f,-.002f),P(.0024f,.0017f,.0024f),Sand);
            if(i==0||i==2||i==3||i==8)continue;
            for(int j=0;j<9;j++){
                float z=.011f*(float)rng.NextDouble();
                float h=.012f+.031f*(float)rng.NextDouble();
                var root=P(x+j*.0081f,-.012f,z);
                k.Rod(root,root+P(.004f,h,0),h*.38f,.003f,j%2==0?Fir:Pine,6);
                if(j%3==1)k.Bar(root+P(.004f,h,0),root+P(.004f,h+.002f,0),.00135f,Terra);
            }
        }
        return k;
    }
    static Kit Cutter(){
        var k=new Kit();
        k.Rod(P(0,-.001f),P(0,.004f),.009f,.016f,Ink,7);
        k.Bar(P(0,.004f),P(0,.036f),.00064f,Fir);
        k.Tri(P(-.0014f,.034f),P(-.0014f,.006f),P(-.014f,.006f,-.001f),Shell);
        k.Tri(P(.0014f,.026f),P(.013f,.007f),P(.0014f,.007f),Sand);
        k.Tri(P(0,.038f),P(.008f,.036f),P(0,.034f),Rust);
        k.Box(P(0,.004f,-.005f),P(.006f,.0024f,.005f),Glow);
        return k;
    }
    static Kit Village(int seed){
        var k=new Kit();
        var rng=new System.Random(seed*437);
        for(int i=0;i<6;i++){
            float x=i*.022f-.064f;
            float h=.016f+.013f*Mathf.Sin(.64f*i);
            k.Rod(P(x,-.021f,.003f),P(x,h,.004f),.034f,.019f,Fir,7);
            if(i!=3)Tree(k,P(x,h,.004f),.016f+.031f*(float)rng.NextDouble(),i%2==0?Pine:Fir);
            else Cabin(k,P(x,h,-.011f),.65f,seed%2==0?Teal:Terra);
        }
        for(int i=0;i<4;i++){
            var p=P(.085f+i*.011f,.006f);
            k.Bar(p,p+P(0,.009f),.0011f,Ink);
        }
        k.Box(P(.093f,.016f),P(.059f,.0023f,.011f),Ink);
        k.Box(P(.116f,.018f,-.001f),P(.0027f,.004f,.0027f),Glow);
        return k;
    }
    static void Cabin(Kit k,Vector3 baseAt,float scale,int roof){
        Vector3 V(float x,float y,float z)=>baseAt+P(x,y,z)*(.001f*scale);
        void Box(float x,float y,float z,float w,float h,float d,int c)=>k.Box(V(x,y,z),P(w,h,d)*(.001f*scale),c);
        Box(0,9,0,31,18,21,Sand);
        Box(0,16.6f,0,33,1.7f,23,Ink);
        foreach(int sign in new[]{-1,1}){
            k.Tri(V(-15.5f,18,10.5f*sign),V(0,29,10.5f*sign),V(15.5f,18,10.5f*sign),Sand);
            k.Panel(V(0,30.7f,-13.1f),V(0,30.7f,13.1f),V(19*sign,16,13.1f),V(19*sign,16,-13.1f),roof);
            k.Bar(V(0,30.2f,-13.3f),V(19*sign,16,-13.3f),.0014f*scale,roof);
            Box(9*sign,10,-10.7f,6,7,1,Ink);
            Box(9*sign,10,-11.4f,4.5f,5.4f,1,Glow);
            Box(9*sign,10,-12,.55f,5.6f,.5f,Ink);
        }
        Box(0,6,-11,6,12,1.3f,Teal);
        Box(0,21,-11,3.6f,3.6f,1,Glow);
        Box(10,26,4,4,10,4,Rust);
    }
    static Kit Destination(int id){
        var k=new Kit();
        // Broad rock base, with a different profile at each stop.
        for(int i=-5;i<=5;i++){
            float h=.001f-.00115f*i*i;
            var top=P(i*.023f,h,.009f);
            k.Rod(P(top.x,-.071f,.009f),top,.047f,.025f,i%2==0?Fir:0x3C4D66,8);
            k.Rod(top-Vector3.up*.006f,top+Vector3.up*.002f,.028f,.021f,i%3==0?Moss:Pine,8);
            if(Mathf.Abs(i)>2)Tree(k,top,.031f+.015f*Mathf.Sin(i*8.3f+id),i%2==0?Pine:Fir);
        }
        Cabin(k,P(-.047f,-.003f,-.003f),1.12f,id==1?Teal:Terra);
        Cabin(k,P(.051f,-.002f,-.003f),.82f,id==1?Rust:Teal);
        Tree(k,P(.032f,.001f,.006f),.047f,Pine);
        Tree(k,P(-.028f,.001f,.006f),.032f,Fir);
        if(id==0)Beacon(k);
        else if(id==1)Mill(k);
        else Pier(k);
        return k;
    }
    static void Beacon(Kit k){
        for(int j=0;j<5;j++){
            float h=.014f*j,r=.019f-j*.00172f;
            k.Rod(P(0,h),P(0,h+.014f),r,r-.00172f,j%2==0?Shell:Rust,14);
            if(j%2==0)k.Box(P(0,h+.008f,-r+.00014f),P(.004f,.0064f,.002f),Teal);
        }
        k.Rod(P(0,.070f),P(0,.074f),.018f,.018f,Ink,16);
        k.Rod(P(0,.074f),P(0,.091f),.0092f,.0092f,Glow,12);
        for(int i=0;i<12;i++){
            float a=i*Mathf.PI/6;
            var r=P(Mathf.Cos(a),0,Mathf.Sin(a));
            k.Bar(r*.0165f+P(0,.073f),r*.0165f+P(0,.081f),.00055f,Fir);
            if(i%3==1)k.Bar(r*.0095f+P(0,.074f),r*.0095f+P(0,.091f),.00086f,Ink);
            k.Bar(r*.0165f+P(0,.081f),P(.0165f*Mathf.Cos(a+Mathf.PI/6),.081f,.0165f*Mathf.Sin(a+Mathf.PI/6)),.00054f,Ink);
        }
        k.Rod(P(0,.091f),P(0,.104f),.0145f,.0019f,Rust,14);
        k.Bar(P(0,.102f),P(0,.11f),.0011f,Gold);
    }
    static void Mill(Kit k){
        k.Rod(P(0,0),P(0,.062f),.022f,.013f,Shell,10);
        k.Rod(P(0,.061f),P(0,.081f),.018f,.003f,Terra,10);
        k.Box(P(0,.01f,-.021f),P(.009f,.019f,.002f),Teal);
        k.Bar(P(0,.067f,-.0169f),P(0,.067f),.0037f,Ink);
        for(int i=0;i<3;i++)k.Box(P(0,.027f+i*.011f,-.0178f+i*.0014f),P(.0045f,.0054f,.002f),Glow);
    }
    static Kit Sails(){
        var k=new Kit();
        for(int i=0;i<4;i++){
            var q=Quaternion.AngleAxis(90*i,Vector3.forward);
            Vector3 V(float x,float y,float z=0)=>q*P(x,y,z);
            k.Bar(V(0,0),V(0,.048f),.00125f,Ink);
            k.Panel(V(0,.011f),V(.0065f,.011f),V(.011f,.045f),V(0,.045f),Shell);
            for(int j=0;j<6;j++)k.Bar(V(0,.011f+j*.0068f,-.0006f),
                V(.0068f+j*.0009f,.011f+j*.0068f,-.0006f),.00054f,Rust);
        }
        k.Bar(P(0,0,-.0034f),P(0,0),.0042f,Gold,10);
        return k;
    }
    static void Pier(Kit k){
        for(int j=-1;j<=1;j+=2){
            k.Box(P(j*.027f,.029f,-.011f),P(.0032f,.059f,.004f),Ink);
            k.Bar(P(j*.027f,.057f,-.011f),P(j*.088f,.028f,.008f),.00082f,Ink);
            for(int i=0;i<7;i++)
                k.Bar(P(j*(.031f+.008f*i),.051f-.0038f*i,-.012f+.0025f*i),
                      P(j*(.031f+.008f*i),.055f-.0038f*i,-.012f+.0025f*i),.0016f,i%2==0?Glow:Lamp);
            k.Bar(P(j*.027f,.056f,-.011f),P(0,.079f,-.011f),.0019f,Fir);
        }
        k.Box(P(0,.010f,-.029f),P(.094f,.004f,.021f),Ink);
        for(int i=0;i<6;i++)k.Box(P(-.039f+.0156f*i,.001f,-.035f),P(.004f,.042f,.004f),Fir);
        Vector3 Ray(int i,float z){
            float r=i%2==0?.022f:.0098f;float a=i*Mathf.PI/5;
            return P(r*Mathf.Sin(a),.055f+r*Mathf.Cos(a),z);
        }
        for(int i=0;i<10;i++){
            k.Tri(P(0,.055f,-.02f),Ray(i,-.014f),Ray(i+1,-.014f),i%2==1?Glow:Lamp);
            k.Panel(Ray(i,-.014f),Ray(i+1,-.014f),Ray(i+1,-.008f),Ray(i,-.008f),Gold);
        }
    }
 }
}
