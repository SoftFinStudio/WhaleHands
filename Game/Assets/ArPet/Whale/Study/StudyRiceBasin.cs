// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;
using Object = UnityEngine.Object;

namespace ArPet.Whale {
    // All modelling coordinates below are millimetres. Root sits on the
    // annular foot, not at the centre of the bowl's bounding box.
    internal sealed class StudyRiceBasin : IDisposable {
        public Transform Root { get; }
        public Transform Bite { get; }
        public Transform Grain { get; }

        readonly Transform steam;
        readonly GameObject[] cuts=new GameObject[3];
        readonly Material[] serving=new Material[3];
        readonly Material steel,rice,vapour;
        readonly List<Mesh> meshes=new List<Mesh>(7);
        static readonly int Portion=Shader.PropertyToID("_Portion");
        static readonly int Seconds=Shader.PropertyToID("_Seconds");
        const float Tau=2*PI;
        bool disposed;
        float last=-1;

        public StudyRiceBasin(Transform parent){
            var body=Resources.Load<Shader>("WhaleStudy/StudyBasin");
            var mist=Resources.Load<Shader>("WhaleStudy/StudySteam");
            if(!body||!mist)throw new InvalidOperationException("Missing StudyBasin or StudySteam in Resources/WhaleStudy");
            steel=new Material(body){name="Rolled stainless steel"};
            rice=new Material(body){name="Steamed short grain"};
            vapour=new Material(mist){name="Rising steam"};
            rice.SetFloat("_Rice",1);
            var builder=new Builder();
            Root=Part(parent,builder.Basin(),steel);
            LoadServings(steel);
            steam=Part(Root,builder.Steam(),vapour);
            Bite=Part(parent,builder.Mouthful(),rice);
            Grain=Part(parent,builder.Single(),rice);
            Bite.gameObject.SetActive(false);
            Grain.gameObject.SetActive(false);
            Fill(1,0);
        }

        Transform Part(Transform parent,Mesh mesh,Material finish){
            meshes.Add(mesh);
            var go=new GameObject(mesh.name);
            go.transform.SetParent(parent,false);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=finish;
            if(finish==vapour)
                renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        // Only this study's temporary hair copy gets a crown-compression shape.
        // Restore the same imported mesh (including its original bindings) when
        // the basin leaves. No shader variants or additional draws are needed.
        SkinnedMeshRenderer hair;
        Mesh originalHair,underBasin;
        int compression;
        public bool CanTuck=>underBasin;
        public bool Tucked=>hair&&underBasin&&hair.sharedMesh==underBasin;

        public void FitCrown(WhaleRig rig) {
            var part=rig.transform.Find("Tresses");
            if(!part||!part.TryGetComponent(out hair))return;
            originalHair=hair.sharedMesh;
            if(!originalHair||!originalHair.isReadable)return;
            var delta=originalHair.vertices;
            // The imported vertex stream uses metres in rig rest space.
            // Only the top knot and the wide upper side locks need room.
            // Preserve the divided lower fringe, eyes, jaw and low curls.
            for(int i=0;i<delta.Length;i++){
                var v=delta[i];
                float h=v.y-.072f;
                delta[i]=Vector3.zero;
                if(h<=.017f)continue;
                float r=Sqrt(v.x*v.x+v.z*v.z);
                float draw=.125f*SmoothStep(0,1,(h-.017f)/.020f)*SmoothStep(0,1,(r-.024f)/.015f);
                float sink=.52f*Max(0,h-.034f)*SmoothStep(0,1,(h-.034f)/.007f);
                delta[i]=new Vector3(-draw*v.x,-sink,draw*(.003f-v.z));
            }
            underBasin=Object.Instantiate(originalHair);
            underBasin.name="Tresses under empty basin";
            compression=underBasin.blendShapeCount;
            underBasin.AddBlendShapeFrame("RiceCrown",100,delta,null,null);
        }
        public void Tuck(float weight){
            if(!CanTuck||!hair)return;
            if(weight<=0){
                if(Tucked)hair.sharedMesh=originalHair;
                return;
            }
            if(!Tucked)hair.sharedMesh=underBasin;
            hair.SetBlendShapeWeight(compression,Clamp01(weight)*100);
        }

        // Three independent spoon cuts. Packed local visibility keeps the
        // translucent rice shaded from the room even in a moving hand.
        // No individual objects, particles or per-frame geometry rebuilds.
        void LoadServings(Material steelFinish){
            var raw=Resources.Load<TextAsset>("WhaleStudy/StudyRice");
            if(!raw)throw new InvalidOperationException("Missing StudyRice in Resources/WhaleStudy");
            byte[] data=raw.bytes;
            Resources.UnloadAsset(raw);
            int cursor=0;
            int Word(){
                int v=BitConverter.ToInt32(data,cursor);
                cursor+=4;
                return v;
            }
            if(Word()!=0x31454352)throw new InvalidOperationException("Invalid spoon cut version");
            for(int i=0;i<cuts.Length;i++){
                int count=Word(),indexCount=Word();
                if(count<3||count>200000||indexCount<3||indexCount>1200000||indexCount%3!=0||
                   data.Length-cursor<count*28+indexCount*4)
                    throw new InvalidOperationException("Invalid spoon cut bounds");
                var m=new Mesh {name="Rice · "+(i+1)+" left"};
                m.SetVertexBufferParams(count,
                    new VertexAttributeDescriptor(VertexAttribute.Position),
                    new VertexAttributeDescriptor(VertexAttribute.Normal),
                    new VertexAttributeDescriptor(VertexAttribute.TexCoord0,VertexAttributeFormat.UNorm8,4));
                m.SetVertexBufferData(data,cursor,0,count*28,0,MeshUpdateFlags.DontRecalculateBounds);
                cursor+=count*28;
                m.SetIndexBufferParams(indexCount,IndexFormat.UInt32);
                m.SetIndexBufferData(data,cursor,0,indexCount*4,MeshUpdateFlags.DontRecalculateBounds);
                cursor+=indexCount*4;
                var bounds=new Bounds(Vector3.up*.029f,new Vector3(.104f,.060f,.104f));
                m.subMeshCount=1;
                m.SetSubMesh(0,new SubMeshDescriptor(0,indexCount){bounds=bounds,vertexCount=count},
                    MeshUpdateFlags.DontRecalculateBounds);
                m.bounds=bounds;
                m.UploadMeshData(true);
                serving[i]=new Material(steelFinish){name="Steamed rice "+(i+1)};
                serving[i].SetFloat("_Rice",2+i);
                cuts[i]=Part(Root,m,serving[i]).gameObject;
            }
        }

        // During the short scoop only two cuts overlap. At rest the next
        // cut is fully hidden and submits neither geometry nor shadows.
        public void Fill(float remaining,float time){
            if(disposed)return;
            float f=Clamp01(remaining);
            if(last!=f){
                bool visible=f>0;
                if(last<0||visible!=(last>0))steam.gameObject.SetActive(visible);
                float left=3*f;
                if(Abs(left-Round(left))<.00001f)left=Round(left);
                int top=CeilToInt(left)-1;
                for(int i=0;i<cuts.Length;i++){
                    bool draw=visible&&(i==top||i==top-1&&left<top+1);
                    if(cuts[i].activeSelf!=draw)cuts[i].SetActive(draw);
                    if(draw)serving[i].SetFloat(Portion,left/3);
                }
                steel.SetFloat(Portion,f);
                rice.SetFloat(Portion,f);
                vapour.SetFloat(Portion,f);
                last=f;
            }
            if(f>0)vapour.SetFloat(Seconds,time);
        }
        public void Dispose(){
            if(disposed)return;
            disposed=true;
            Tuck(0);
            if(underBasin)Object.Destroy(underBasin);
            if(Root)Object.Destroy(Root.gameObject);
            if(Bite)Object.Destroy(Bite.gameObject);
            if(Grain)Object.Destroy(Grain.gameObject);
            foreach(var m in meshes)Object.Destroy(m);
            meshes.Clear();
            foreach(var material in serving)Object.Destroy(material);
            Object.Destroy(steel);
            Object.Destroy(rice);
            Object.Destroy(vapour);
        }

        // The buffers and local random stream are only needed at construction.
        sealed class Builder {
            readonly List<Vector3> p=new List<Vector3>();
            readonly List<Vector3> n=new List<Vector3>();
            readonly List<Vector4> detail=new List<Vector4>();
            readonly List<int> ix=new List<int>();
            readonly System.Random seed=new System.Random(86721);
            float Rand(float min,float max)=>Lerp(min,max,(float)seed.NextDouble());

            Mesh Bake(string name,Bounds? limits=null){
                var m=new Mesh {name=name};
                m.SetVertices(p);
                if(n.Count!=0)m.SetNormals(n);
                m.SetUVs(0,detail);
                m.SetTriangles(ix,0);
                if(n.Count==0)m.RecalculateNormals();
                if(limits.HasValue)m.bounds=limits.Value;
                m.UploadMeshData(true);
                p.Clear();n.Clear();ix.Clear();detail.Clear();
                return m;
            }
            void Tri(int a,int b,int c){ix.Add(a);ix.Add(b);ix.Add(c);}
            void Join(int row,int sides){
                for(int i=0;i<sides;i++){
                    int a=row+i,b=row+(i+1)%sides;
                    Tri(a,a+sides,b);
                    Tri(b,a+sides,b+sides);
                }
            }
            void Pole(int centre,int ring,int sides,bool end){
                for(int i=0;i<sides;i++){
                    int a=ring+i,b=ring+(i+1)%sides;
                    if(end)Tri(centre,b,a);else Tri(centre,a,b);
                }
            }

            // Follow a continuous section from the underside, over the rolled
            // lip and back along the inside. The lower recess and bearing ring
            // are real geometry, also visible when the basin is worn upside down.
            public Mesh Basin(){
                const int sides=144;
                var section=new List<Vector3>(104);
                void Knot(float radius,float height,float ao=1)=>section.Add(new Vector3(radius,height,ao));
                void Bend(float cr,float cy,float r,float y,int steps,float ao=1){
                    var a=section[section.Count-1];
                    var b=new Vector3(cr,cy,(a.z+ao)*.5f);
                    var c=new Vector3(r,y,ao);
                    for(int k=1;k<=steps;k++){
                        float f=(float)k/steps;
                        section.Add((1-f)*(1-f)*a+2*f*(1-f)*b+f*f*c);
                    }
                }
                Knot(0,1.42f);
                Knot(12,1.42f);
                Knot(22.5f,1.42f);
                Bend(23.15f,1.42f,23.6f,1.27f,3);
                Bend(24,1.13f,24.45f,1.27f,4,.96f);
                Bend(24.9f,1.42f,25.45f,1.42f,3);
                Knot(28.7f,1.42f);
                Bend(29.84f,1.42f,30.67f,.68f,4,.90f);
                Bend(31.38f,0,32.05f,0,4);
                Knot(32.94f,0);
                Bend(33.92f,0,34.11f,.88f,5);
                Bend(34.44f,2.49f,35.54f,3.62f,4);
                Bend(37.50f,5.63f,39.16f,9.67f,6);
                Bend(41.34f,14.88f,43.62f,21.50f,6);
                // A shallow pressed bead below the shoulder catches light.
                Bend(43.77f,21.94f,44.08f,22.22f,3);
                Bend(44.86f,22.87f,44.76f,23.66f,5,.95f);
                Bend(44.71f,24.19f,44.89f,24.68f,3);
                Bend(46.05f,27.91f,47.53f,28.19f,6,.82f);
                Bend(48.03f,28.27f,48.72f,28.20f,3,.74f);
                // The rolled edge turns back on itself under the lip.
                for(int j=0;j<=18;j++){
                    float a=(-137+227*j/18f)*Deg2Rad;
                    Knot(50.28f+1.72f*Cos(a),29.28f+1.72f*Sin(a),Lerp(.80f,1,Min(1,j*.21f)));
                }
                int lip=section.Count-1;
                Bend(47.20f,31,46.08f,29.01f,7);
                Bend(45.19f,27.45f,44.08f,24.37f,5);
                Bend(43.91f,23.91f,43.99f,23.46f,3,.91f);
                Bend(44.03f,23.10f,43.62f,22.81f,3,.91f);
                Bend(43.20f,22.49f,43.02f,21.99f,3);
                Bend(40.78f,15.40f,38.46f,10.01f,6);
                Bend(36.61f,5.68f,34.14f,3.76f,6,.94f);
                Bend(32.32f,2.24f,28.67f,2.24f,6,.95f);
                Knot(24.85f,2.24f);
                Bend(24.33f,2.24f,24.09f,2.16f,3);
                Bend(23.80f,2.08f,23.52f,2.16f,3,.95f);
                Bend(23.18f,2.24f,22.74f,2.24f,3);
                Knot(13,2.24f);
                Knot(0,2.24f);

                float path=0;
                for(int j=0;j<section.Count;j++){
                    var a=section[j];
                    bool pole=j==0||j==section.Count-1;
                    var prev=section[Max(0,j-1)];
                    var next=section[Min(section.Count-1,j+1)];
                    var left=new Vector2(a.x-prev.x,a.y-prev.y);
                    var right=new Vector2(next.x-a.x,next.y-a.y);
                    var slope=(left.normalized+right.normalized).normalized;
                    path+=left.magnitude;
                    int row=p.Count;
                    for(int i=0;i<(pole?1:sides);i++){
                        float theta=Tau*i/sides,x=Cos(theta),z=Sin(theta);
                        p.Add(new Vector3(a.x*x,a.y,a.x*z)*.001f);
                        n.Add(new Vector3(slope.y*x,-slope.x,slope.y*z));
                        detail.Add(new Vector4(path,a.z,Clamp01((j-lip)/6f),0));
                    }
                    if(j==1)Pole(0,row,sides,false);
                    else if(j>1&&pole)Pole(row,row-sides,sides,true);
                    else if(j>1)Join(row-sides,sides);
                }
                return Bake("Rice basin · spun stainless steel");
            }

            void Pearl(Vector3 point,float ao,float ivory,float sheen){
                p.Add(point*.001f);
                detail.Add(new Vector4(ao,ivory,sheen,0));
            }
            // A short, plump japonica kernel. The shoulders are not rotationally
            // symmetric: one end is fuller and the inner seam curves inwards.
            void Kernel(Vector3 centre,Vector3 up,float heading,float tilt,float scale,int sides=8){
                var along=new Vector3(Cos(heading),0,Sin(heading));
                var side=Vector3.Cross(along,up).normalized;
                along=(Vector3.Cross(up,side)+up*tilt).normalized;
                up=Vector3.Cross(side,along).normalized;
                float length=Rand(1.85f,2.41f)*scale,width=Rand(.84f,1.10f)*scale;
                float depth=Rand(.80f,1.02f)*scale;
                float ivory=Rand(.17f,.96f),sheen=Rand(.48f,.98f);
                float bow=Rand(-.43f,.43f),lift=Rand(.09f,.34f);
                int start=p.Count;
                Pearl(centre-length*along,.51f,ivory,sheen);
                int bands=sides<=8?6:9;
                for(int j=0;j<bands;j++){
                    float u=-Cos(PI*(j+1)/(bands+1));
                    float mid=1-u*u;
                    float f=Pow(mid,.432f)*(1-.136f*u);
                    var axis=centre+length*u*along+mid*(bow*side+lift*up);
                    int row=p.Count;
                    for(int i=0;i<sides;i++){
                        float a=Tau*i/sides,h=Cos(a),s=Sin(a);
                        float groove=.21f*mid*Max(0,1-4*Abs(h))*Max(0,s);
                        var point=axis+f*(up*((h+.09f*s*u)*depth)-side*((s-groove)*width));
                        Pearl(point,.51f+.49f*h*Sqrt(mid),ivory,sheen);
                    }
                    if(j==0)Pole(start,row,sides,false);else Join(row-sides,sides);
                }
                int lastPoint=p.Count;
                Pearl(centre+length*along,.51f,ivory,sheen);
                Pole(lastPoint,lastPoint-sides,sides,true);
            }
            public Mesh Mouthful(){
                // A small pinched clump with grains crossing between layers.
                for(int j=-1;j<=1;j++){
                    float offset=j*.68f;
                    int count=j==0?12:9;
                    for(int i=0;i<count;i++){
                        float a=Tau*i/count+offset;
                        float r=Rand(2.24f,2.88f)-.56f*Abs(j);
                        var centre=new Vector3(r*Cos(a),j*1.44f+Rand(-.31f,.31f),r*Sin(a));
                        Kernel(centre,Vector3.up,a+PI*.5f+Rand(-.88f,.88f),Rand(-.51f,.51f),.96f,12);
                    }
                    Kernel(new Vector3(.13f,j*1.57f,.1f),Vector3.up,offset+.8f,Rand(-.12f,.12f),1,10);
                }
                return Bake("A bite of rice");
            }
            public Mesh Single(){
                Kernel(Vector3.zero,Vector3.up,0,0,1.19f,18);
                return Bake("A grain for her cheek");
            }
            public Mesh Steam(){
                // Each plume gets a separate depth, width and phase, but the
                // billboards are one transparent draw, with no particle system.
                for(int j=0;j<7;j++){
                    float a=Tau*j/7;
                    float r=j==0?0:Rand(9,23);
                    var origin=new Vector3(r*Cos(a),0,r*Sin(a))*.001f;
                    float offset=Rand(0,12)+j,spread=Rand(.72f,1.27f);
                    int row=p.Count;
                    for(int k=0;k<4;k++){
                        p.Add(origin);
                        n.Add(Vector3.up);
                        detail.Add(new Vector4((k%2)*2-1,k/2,offset,spread));
                    }
                    Tri(row,row+2,row+1);Tri(row+1,row+2,row+3);
                }
                return Bake("Steam",new Bounds(Vector3.up*.065f,new Vector3(.13f,.165f,.13f)));
            }
        }
    }
}
