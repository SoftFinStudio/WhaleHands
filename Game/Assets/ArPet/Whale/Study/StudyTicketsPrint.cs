// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System.Collections.Generic;
using UnityEngine;
using static ArPet.DeskArt;

namespace ArPet.Whale {
    public sealed partial class StudyTickets {
        // Original miniature travel posters. All contours are printed onto
        // the moving card mesh, so even a close inspection needs no screen UI.
        static readonly string[] Inks={"156F72","BC582B","514789"};
        static readonly string[] Skies={"95D7CF","F8C98A","BAB9E5"};
        const string Parchment="FFF2CE", Gold="EEB254", Dark="333345";
        sealed class Print {
            readonly List<Vector3> vertices=new();
            readonly List<int> indices=new();
            readonly List<Color32> colors=new();
            float height=.014f;
            public void Raise(){height+=.022f;}
            int Point(Vector2 p,Color32 ink){
                vertices.Add(V(p.x,height,p.y));colors.Add(ink);
                return vertices.Count-1;
            }
            public void Tri(Color32 ink,Vector2 a,Vector2 b,Vector2 c){
                bool clockwise=(b.x-a.x)*(c.y-a.y)<(b.y-a.y)*(c.x-a.x);
                indices.Add(Point(a,ink));
                indices.Add(Point(clockwise?b:c,ink));
                indices.Add(Point(clockwise?c:b,ink));
            }
            public void Block(Color32 c,float x,float z,float w,float d){
                float l=x-w/2,r=x+w/2,t=z+d/2,b=z-d/2;
                Tri(c,new(l,b),new(l,t),new(r,t));Tri(c,new(l,b),new(r,t),new(r,b));
            }
            public void Line(Color32 c,float x,float z,float x1,float z1,float w){
                Vector2 a=new(x,z),b=new(x1,z1);
                var n=new Vector2(z-z1,x1-x).normalized*(w*.5f);
                Tri(c,a-n,a+n,b+n);Tri(c,a-n,b+n,b-n);
            }
            static Vector2 Unit(float rad)=>new(Mathf.Cos(rad),Mathf.Sin(rad));
            public void Circle(Color32 color,float x,float z,float r,float w=0,int segments=48,int skip=0){
                Vector2 mid=new(x,z);
                float inner=Mathf.Max(0,r-w);
                for(int k=0;k<segments;k++){
                    if(skip>0&&k%skip==skip-1)continue;
                    var a=Unit(k*2*Mathf.PI/segments);var b=Unit((k+1)*2*Mathf.PI/segments);
                    if(w<=0)Tri(color,mid,mid+a*r,mid+b*r);
                    else{
                        Tri(color,mid+a*r,mid+b*r,mid+a*inner);
                        Tri(color,mid+a*inner,mid+b*r,mid+b*inner);
                    }
                }
            }
            public void Spark(Color32 color,float x,float z,float r){
                Vector2 mid=new(x,z);
                for(int j=0;j<10;j++){
                    float theta=Mathf.PI*j/5+Mathf.PI/2;
                    Tri(color,mid,mid+Unit(theta)*(j%2==0?r:r*.455f),
                        mid+Unit(theta+Mathf.PI/5)*(j%2==0?r*.455f:r));
                }
            }
            public void Engine(Color32 paint,Color32 window){
                Block(paint,-1,-2.5f,20,1.55f);Block(paint,1,1,10,6.5f);
                Block(paint,-6,2,6.4f,8.5f);Block(paint,-6,6.4f,8.6f,1.5f);
                Block(paint,6.2f,3.5f,2.1f,4.8f);Block(paint,6.2f,6,3.9f,1.56f);
                for(int k=-1;k<=1;k++)Circle(paint,k*6,-4.5f,2.45f,0,20);
                Raise();Block(window,-6,3.1f,3.5f,3.5f);
            }
            public void Icon(int station,Color32 ink,Color32 white,float x,float z,float scale){
                Vector2 P(float a,float b)=>new(x+a*scale,z+b*scale);
                void Rect(float a,float b,float w,float h)=>Block(ink,x+a*scale,z+b*scale,w*scale,h*scale);
                void Ray(float a,float b,float c,float d,float w)=>Line(ink,x+a*scale,z+b*scale,x+c*scale,z+d*scale,w*scale);
                void Tower(){
                    Tri(ink,P(-3.7f,-5.6f),P(-2.1f,3),P(2.1f,3));
                    Tri(ink,P(-3.7f,-5.6f),P(2.1f,3),P(3.7f,-5.6f));
                }
                if(station==0){
                    Tower();Rect(0,3,6.6f,1.2f);Rect(0,5,4,3.3f);
                    Tri(ink,P(-3.2f,6.4f),P(3.2f,6.4f),P(0,8.6f));
                    for(int j=-1;j<=1;j+=2){
                        Ray(j*3.7f,4.6f,j*6.7f,3.7f,1);Ray(j*3.7f,5.6f,j*6.2f,6.3f,1);
                    }
                    Rect(0,-5.7f,11,1.5f);Rect(0,-8,7,.95f);
                    Raise();Block(white,x,z+scale*5,scale*1.75f,scale*1.95f);
                    Line(white,x-scale*2.4f,z-scale*1.3f,x+scale*2.3f,z+scale*.27f,scale*1.72f);
                }else if(station==1){
                    Tower();Rect(0,-6,11,1.35f);
                    Raise();
                    Circle(white,x,z+2*scale,3*scale,0,16);
                    Block(white,x,z-4.5f*scale,1.7f*scale,2.1f*scale);
                    Raise();
                    var mid=P(0,2);
                    for(int k=0;k<4;k++){
                        float t=(.18f+.50f*k)*Mathf.PI;
                        var u=Unit(t)*scale;var v=Unit(t+Mathf.PI/2)*scale;
                        var tip=mid+u*7;
                        Line(ink,mid.x,mid.y,tip.x,tip.y,scale);
                        Tri(ink,mid+u*2,tip+v*.54f,tip-v*2.6f);
                    }
                    Circle(ink,x,z+2*scale,1.4f*scale,0,16);
                }else{
                    Spark(ink,x,z+1.65f*scale,6.7f*scale);
                    Spark(ink,x-6.4f*scale,z-.75f*scale,1.68f*scale);
                    Spark(ink,x+6.1f*scale,z-2.4f*scale,1.43f*scale);
                    Ray(-6,-5,0,-6.15f,1.4f);Ray(0,-6.15f,6,-5,1.4f);
                    Rect(0,-8,6.4f,1);
                }
            }
            public Transform Make(Transform parent,Material ink,string label){
                var mesh=new Mesh{name=label};
                var normals=new Vector3[vertices.Count];var uv=new Vector2[vertices.Count];
                for(int i=0;i<vertices.Count;i++){normals[i]=Vector3.up;uv[i]=new Vector2(3,0);}
                mesh.SetVertices(vertices);mesh.SetColors(colors);mesh.normals=normals;mesh.uv=uv;
                mesh.SetTriangles(indices,0);
                return Part(parent,mesh,ink);
            }
        }

        void Postcard(Transform card,int line){
            var print=new Print();
            var ink=Dye(Inks[line]);var sky=Dye(Skies[line]);var paper=Dye(Parchment);
            print.Block(ink,-38.8f,0,5,36);
            for(int j=-6;j<=6;j++)print.Block(ink,-32,j*3,.55f,1.65f);
            for(int k=0;k<2;k++)print.Block(ink,5,(k==0?-1:1)*19,70,.9f);
            print.Block(sky,-16.2f,.3f,26,30);
            print.Raise();
            for(int k=-1;k<=1;k++)print.Block(paper,-38.8f,k*7,2,3.25f);
            print.Circle(Dye(line==2?"FFF3BB":"FFF0B8"),-22.5f,8,4);
            print.Tri(ink,new(-29,-13),new(-29,-3),new(-13,-13));
            print.Tri(ink,new(-22,-13),new(-3.3f,-4),new(-3.3f,-13));
            print.Block(ink,-16.2f,-13.8f,26,2);
            print.Raise();
            print.Line(paper,-26,-10,-21,-10,.75f);
            print.Line(paper,-9,-11,-5,-11,.75f);
            print.Icon(line,ink,paper,-15.6f,.4f,1.2f);
            for(int i=0;i<=line;i++)print.Circle(ink,line==2?3:38,12-i*4,1.18f,0,12);
            var m=Marks[line]*1000;
            print.Circle(sky,m.x,m.z,13.9f,.89f,60,3);
            print.Make(card,lettering,"Destination · "+Stations[line]);
            var seal=new Print();
            seal.Circle(ink,0,0,12,1.15f);
            seal.Circle(ink,0,0,10.15f,.48f,60,5);
            seal.Icon(line,ink,paper,0,0,1);
            imprints[line]=seal.Make(card,lettering,"Postmark");
            imprints[line].localRotation=Quaternion.Euler(0,7-6*line,0);
            var back=new Print();
            var faded=Color.Lerp(ink,paper,.28f);
            back.Engine(faded,paper);
            for(int side=-1;side<=1;side+=2){
                back.Block(faded,0,side*17f,74,.79f);
                back.Block(faded,side*24,0,20,1.2f);
                back.Circle(faded,side*34,0,2.1f,0,16);
            }
            var reverse=back.Make(card,lettering,"Reverse · railway emblem");
            reverse.localPosition=V(0,-1.15f,0);
            reverse.localRotation=Quaternion.Euler(180,0,0);
        }
        // Thin cardstock with physical half-round notches on both ends.
        // Each section is a matching strip on both faces and on each edge.
        void PaperLeaf(Transform parent,Material paper){
            var vertices=new List<Vector3>();var tris=new List<int>();
            void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d){
                int j=vertices.Count;
                vertices.Add(a);vertices.Add(b);vertices.Add(c);vertices.Add(d);
                tris.AddRange(new[]{j,j+1,j+2,j+2,j+3,j});
            }
            Vector3 L(float x,float z)=>V(-x,0,z);
            Vector3 R(float x,float z)=>V(x,0,z);
            var below=V(0,-1.12f,0);
            var a=L(43,-22);var b=R(43,-22);
            Quad(a,b,b+below,a+below);
            void Slice(float width,float z){
                var c=L(width,z);var d=R(width,z);
                Quad(a,c,d,b);Quad(a+below,b+below,d+below,c+below);
                Quad(a,a+below,c+below,c);Quad(b,d,d+below,b+below);
                a=c;b=d;
            }
            Slice(45,-20);
            for(int i=0;i<=18;i++){
                float angle=(i/18f-.5f)*Mathf.PI;
                Slice(45-3.8f*Mathf.Cos(angle),3.8f*Mathf.Sin(angle));
            }
            Slice(45,20);Slice(43,22);
            Quad(a,a+below,b+below,b);
            var mesh=new Mesh{name="Notched stock"};
            mesh.SetVertices(vertices);mesh.SetTriangles(tris,0);mesh.RecalculateNormals();
            Part(parent,mesh,paper);
        }
    }
}
