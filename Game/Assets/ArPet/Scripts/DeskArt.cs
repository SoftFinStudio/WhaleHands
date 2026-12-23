// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System.Collections.Generic;
using UnityEngine;

namespace ArPet
{
    // All art dimensions are in millimetres. Transforms, hands and physics stay in metres.
    internal static class DeskArt
    {
        public const string Cream="FFF2CD", Pink="FF668B", Amber="FFAD28", Blue="7088FF", Mint="2AD7BC", Ink="55364B", Paper="FFF9E9";
        static readonly Dictionary<string,Material> materials=new();
        static Mesh sphere;
        public static Vector3 V(float x,float y,float z)=>new Vector3(x,y,z)*.001f;
        public static Color Dye(string hex){ ColorUtility.TryParseHtmlString("#"+hex,out Color c); return c; }
        public static Material Paint(string hex,float coat=.15f,int finish=0) {
            string id=hex+"."+coat+"."+finish;
            if(materials.TryGetValue(id,out Material m)&&m) return m;
            m=new Material(Resources.Load<Shader>("StarDesk/Sugar")){name=id};
            m.SetColor("_BaseColor",Dye(hex)); m.SetFloat("_Coat",coat);m.SetFloat("_Finish",finish);
            materials[id]=m; return m;
        }
        public static Transform Node(Transform t,string name,float x=0,float y=0,float z=0){
            Transform tr=new GameObject(name).transform; tr.SetParent(t,false);tr.localPosition=V(x,y,z);return tr;
        }
        public static Transform Part(Transform t,Mesh mesh,Material m,float x=0,float y=0,float z=0) {
            var tr=Node(t,mesh.name,x,y,z);
            tr.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var r=tr.gameObject.AddComponent<MeshRenderer>();r.sharedMaterial=m;
            if(m.GetFloat("_Finish")>=5)r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            return tr;
        }
        public static Transform Ell(Transform t,float x,float y,float z,float a,float b,float c,Material m){
            if(!sphere){
                var profile=new Vector2[25];
                for(int i=0;i<=24;i++){
                    float th=(i/24f-.5f)*Mathf.PI;
                    profile[i]=new Vector2(.5f*Mathf.Cos(th),.5f*Mathf.Sin(th));
                }
                sphere=ArPetMeshKit.CreateLatheMesh("Drop",profile,36);
            }
            var tr=Part(t,sphere,m,x,y,z); tr.localScale=V(a,b,c);return tr;
        }
        public static Transform Turn(Transform t,float x,float y,float z,Material m,params float[] ry){
            var p=new Vector2[ry.Length/2];for(int i=0;i<p.Length;i++)p[i]=new Vector2(ry[2*i],ry[2*i+1])*.001f;
            return Part(t,ArPetMeshKit.CreateLatheMesh("Turned",p,48),m,x,y,z);
        }
        public static Transform Disc(Transform t,float x,float y,float z,float r,float h,Material m){
            float b=Mathf.Min(h*.32f,r*.16f),j=h*.5f;
            return Turn(t,x,y,z,m,0,-j,r-b,-j,r,-j+b,r,j-b,r-b,j,0,j);
        }
        public static Transform Loop(Transform t,float x,float y,float z,float radius,float tube,Material m){
            var mesh=ArPetMeshKit.CreateTorusMesh("Loop",radius*.001f,tube*.001f,96,24);
            var n=mesh.normals;var uv=mesh.uv;
            for(int i=0;i<n.Length;i++) {
                float a=uv[i].x*2*Mathf.PI,b=uv[i].y*2*Mathf.PI;
                n[i]=new Vector3(Mathf.Cos(a)*Mathf.Cos(b),Mathf.Sin(b),Mathf.Sin(a)*Mathf.Cos(b));
            }
            mesh.normals=n;return Part(t,mesh,m,x,y,z);
        }
        // A single continuous perimeter with a rounded bevel on both faces.
        public static Transform Slab(Transform t,float x,float y,float z,float w,float h,float d,float radius,Material m,float bevel=1.1f){
            float r=Mathf.Min(radius,Mathf.Min(w,d)*.499f);
            float b=Mathf.Min(r*.96f,h*.49f,bevel);
            var verts=new List<Vector3>();var norm=new List<Vector3>();var faces=new List<int>();
            const int N=40;
            for(int j=0;j<8;j++){
                float a=(j<4?j-3:j-4)*Mathf.PI/6f;
                for(int k=0;k<N;k++){
                    float th=((k/10)+(k%10)/9f)*Mathf.PI*.5f;
                    float cx=Mathf.Cos(th),cz=Mathf.Sin(th),rad=r-b+b*Mathf.Cos(a);
                    int i=verts.Count;
                    verts.Add(V(((k/10==1||k/10==2)?-1:1)*(w*.5f-r)+cx*rad,(j<4?-1:1)*(h*.5f-b)+b*Mathf.Sin(a),
                                (k>=20?-1:1)*(d*.5f-r)+cz*rad));
                    norm.Add(new Vector3(cx*Mathf.Cos(a),Mathf.Sin(a),cz*Mathf.Cos(a)));
                    int next=k==N-1?i-N+1:i+1;
                    if(j>0)faces.AddRange(new[]{i-N,i,next-N,i,next,next-N});
                    if(k>0&&k<N-1&&j==0)faces.AddRange(new[]{0,i,next});
                    if(k>0&&k<N-1&&j==7)faces.AddRange(new[]{7*N,next,i});
                }
            }
            Mesh mesh=new Mesh{name="Pillow"};mesh.SetVertices(verts);mesh.SetNormals(norm);mesh.SetTriangles(faces,0);
            return Part(t,mesh,m,x,y,z);
        }
        public static Transform Panel(Transform t,float x,float y,float z,float w,float h,float d,float r,Material m,float b=1.1f){
            var a=Slab(t,x,y,z,w,d,h,r,m,b);a.localRotation=Quaternion.Euler(-90,0,0);return a;
        }
        public static Transform Star(Transform t,float x,float y,float z,float r,Material m){
            // Rounded five-pointed candy, facing -Z.
            const int n=50;
            var p=new List<Vector3>();var tris=new List<int>();
            for(int j=0;j<9;j++) {
                float h=(j-4)*Mathf.PI/8;
                for(int k=0;k<n;k++){
                    float a=k*2*Mathf.PI/n;
                    float s=r*Mathf.Cos(h)*(.794f+.19f*Mathf.Cos(a*5)+.024f*Mathf.Cos(a*10));
                    p.Add(V(s*Mathf.Sin(a),s*Mathf.Cos(a),r*.29f*Mathf.Sin(h)));
                    int i=j*n+k,l=j*n+(k+1)%n;
                    if(j>0)tris.AddRange(new[]{i-n,i,l-n,i,l,l-n});
                }
            }
            Mesh mesh=new Mesh{name="Sugar star"};mesh.SetVertices(p);mesh.SetTriangles(tris,0);mesh.RecalculateNormals();
            return Part(t,mesh,m,x,y,z);
        }
        public static void Solid(Transform tr,float w,float h,float d){
            tr.gameObject.AddComponent<BoxCollider>().size=V(w,h,d);
        }
        public static Transform Tilt(this Transform tr,float x,float y=0,float z=0){
            tr.localRotation=Quaternion.Euler(x,y,z);return tr;
        }
    }
}
