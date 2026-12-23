// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
namespace ArPet.Whale {
 // A model railway outside the carriage. Two stencil bits, written by the
 // window glass, keep every passing object inside the correct window even
 // during a free orbit. No colliders, no moving room or tracked hand origin.
 internal sealed partial class StudyScenery:MonoBehaviour {
    const int Ink=0x302F49, Fir=0x275462, Pine=0x386D69, Jade=0x51857B, Moss=0x76957F;
    const int Rust=0xAE4942, Terra=0xD56856, Sand=0xF4C596, Shell=0xFFEACE, Teal=0x337395;
    const int Gold=0xFFCE67, Glow=0x1FFE17A, Lamp=0x1FFF5B8;
    const float PoleStep=WhaleStudy.LegMetres/16;
    Material bay,side;
    Transform[] line,fence,headlands,farBank,boats,landmark;
    Transform rotor,beaconLamp;
    readonly List<Mesh> shapes=new List<Mesh>();
    static Vector3 P(float x,float y,float z=0)=>new Vector3(x,y,z);
    static Quaternion Side=>Quaternion.Euler(0,-90,0);
    internal bool Ready=>bay&&side&&landmark!=null&&rotor&&beaconLamp;
    // Build once per room, then move only the tile origins and moving parts.
    internal void Make(){
        var shader=Resources.Load<Shader>("WhaleStudy/StudyRailVista");
        if(!shader){Debug.LogError("Missing carriage window shader");return;}
        bay=new Material(shader){name="Beyond the tide line",renderQueue=1940};
        side=new Material(bay){name="West coast",renderQueue=1940};
        side.SetFloat("_Window",2);
        line=Repeat(Pole(),"Catenary",5);
        fence=Repeat(Brush(),"Rose hips",4);
        headlands=new Transform[5];farBank=new Transform[4];
        for(int k=0;k<headlands.Length;k++)
            headlands[k]=Place("Clifftop "+k,Village(k+3),transform,bay);
        for(int k=0;k<farBank.Length;k++){
            farBank[k]=Place("Western shore "+k,Village(k+9),transform,side);
            farBank[k].localRotation=Side;
        }
        boats=Repeat(Cutter(),"Fishing smack",3);
        landmark=new Transform[3];
        for(int i=0;i<landmark.Length;i++){
            var geo=Destination(i);
            landmark[i]=Place("Headland "+(i+1),geo,transform,bay);
            if(i==1){
                rotor=Place("Sails",Sails(),landmark[i],bay);
                rotor.localPosition=P(0,.067f,-.0172f);
            }
            if(i==0){
                var lamp=new Kit();
                lamp.Box(P(.011f,0,0),P(.006f,.0055f,.0055f),Lamp);
                lamp.Box(P(-.011f,0,0),P(.006f,.0055f,.0055f),Lamp);
                beaconLamp=Place("Beacon",lamp,landmark[i],bay);
                beaconLamp.localPosition=P(0,.083f,0);
            }
        }
        Debug.Log($"STUDY_COAST parts={shapes.Count} live={Ready}");
    }
    Transform[] Repeat(Kit geo,string label,int count){
        var group=new Transform[count];
        group[0]=Place(label,geo,transform,bay);
        for(int i=1;i<count;i++){
            group[i]=Instantiate(group[0],transform);
            group[i].name=label+" "+(i+1);
        }
        return group;
    }
    Transform Place(string label,Kit geo,Transform parent,Material material){
        var g=new GameObject(label,typeof(MeshFilter),typeof(MeshRenderer));
        g.transform.SetParent(parent,false);
        var shape=geo.Finish(label);
        g.GetComponent<MeshFilter>().sharedMesh=shape;
        var renderer=g.GetComponent<MeshRenderer>();
        renderer.sharedMaterial=material;
        renderer.shadowCastingMode=ShadowCastingMode.Off;
        renderer.receiveShadows=false;
        renderer.lightProbeUsage=LightProbeUsage.Off;
        renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
        shapes.Add(shape);
        return g.transform;
    }
    void OnDestroy(){
        foreach(var mesh in shapes)if(mesh)Destroy(mesh);
        if(bay)Destroy(bay);
        if(side)Destroy(side);
    }
    static float Tile(int i,int n,float size,float metres,float start){
        float repeat=n*size;
        return Mathf.Repeat(start+size*i-metres+repeat*.5f,repeat)-repeat*.5f;
    }
    // Integral of the smooth acceleration and braking curves, in seconds
    // at full speed. A station remains visible into the next departure.
    static float FromRest(float t,float duration){
        if(t>=duration)return t-.5f*duration;
        float u=Mathf.Clamp01(t/duration);
        return duration*u*u*u*(1-.5f*u);
    }
    internal void Ride(float metres,float legDistance,float time,int stop,float seconds,bool departed){
        if(!Ready)return;
        for(int i=0;i<line.Length;i++)
            line[i].localPosition=P(Tile(i,line.Length,PoleStep,legDistance,-.175f),.086f,.338f);
        for(int i=0;i<fence.Length;i++)
            fence[i].localPosition=P(Tile(i,fence.Length,.706f,metres,.067f),.108f,.349f);
        for(int i=0;i<headlands.Length;i++)
            headlands[i].localPosition=P(Tile(i,headlands.Length,.476f,.47f*metres,-.286f),.095f,.448f);
        for(int i=0;i<farBank.Length;i++)
            farBank[i].localPosition=P(-.512f,.102f,Tile(i,farBank.Length,.551f,.374f*metres,.056f));
        for(int i=0;i<boats.Length;i++){
            boats[i].localPosition=P(Tile(i,boats.Length,.724f,.197f*metres+.0025f*seconds,-.021f),
                                      .083f+.0007f*Mathf.Sin(2*seconds+i),.561f);
            boats[i].localRotation=Quaternion.Euler(0,i*12-13,3*Mathf.Sin(2.26f*seconds+i));
        }
        int previous=(stop+landmark.Length-1)%landmark.Length;
        for(int i=0;i<landmark.Length;i++){
            float offset= i==stop ? FromRest(43-time,5) :
                       i==previous&&departed ? -FromRest(time,4.5f) : 25;
            float x=-.0495f+.147f*offset;
            bool seen=Mathf.Abs(x)<1.34f;
            var g=landmark[i];
            if(g.gameObject.activeSelf!=seen)g.gameObject.SetActive(seen);
            if(seen)g.localPosition=P(x,.123f,.411f);
        }
        rotor.localRotation=Quaternion.AngleAxis(-seconds*24,Vector3.forward);
        beaconLamp.localRotation=Quaternion.AngleAxis(seconds*51,Vector3.up);
    }

    // Facets share vertices within a face but never across a sharp crease.
    // Bits 0..23 are sRGB, bit 24 denotes a lamp or a lit window.
    sealed class Kit {
        readonly List<Vector3> v=new();
        readonly List<int> tris=new();
        readonly List<Color32> tint=new();
        void Vertex(Vector3 p,int c){
            v.Add(p);
            tint.Add(new Color32((byte)(c>>16),(byte)(c>>8),(byte)c,(byte)(c>0xFFFFFF?255:0)));
        }
        void Face(int i,int j,int k){tris.Add(i);tris.Add(j);tris.Add(k);}
        public void Tri(Vector3 a,Vector3 b,Vector3 c,int col){
            int i=v.Count;Vertex(a,col);Vertex(b,col);Vertex(c,col);Face(i,i+1,i+2);
        }
        public void Panel(Vector3 a,Vector3 b,Vector3 c,Vector3 d,int col){
            int i=v.Count;Vertex(a,col);Vertex(b,col);Vertex(c,col);Vertex(d,col);
            Face(i,i+1,i+2);Face(i,i+2,i+3);
        }
        public void Box(Vector3 center,Vector3 size,int col){
            Vector3 x=P(size.x*.5f,0),y=P(0,size.y*.5f),z=P(0,0,size.z*.5f);
            void Sides(Vector3 d,Vector3 u,Vector3 v){
                var c=center+d;Panel(c-u-v,c+u-v,c+u+v,c-u+v,col);
                c=center-d;Panel(c-u-v,c-u+v,c+u+v,c+u-v,col);
            }
            Sides(z,x,y);Sides(x,y,z);Sides(y,z,x);
        }
        public void Rod(Vector3 a,Vector3 b,float bottom,float top,int color,int count=8){
            Vector3 axis=(b-a).normalized;
            Vector3 u=Vector3.Cross(axis,Mathf.Abs(axis.y)>.92f?Vector3.forward:Vector3.up).normalized;
            Vector3 w=Vector3.Cross(axis,u);
            Vector3 now=u;
            for(int i=1;i<=count;i++){
                float angle=i*(2*Mathf.PI/count);
                Vector3 next=Mathf.Cos(angle)*u+Mathf.Sin(angle)*w;
                var x=a+now*bottom;var y=a+next*bottom;
                var s=b+now*top;var t=b+next*top;
                if(top>0){Panel(x,y,t,s,color);Tri(b,s,t,color);}else Tri(x,y,b,color);
                Tri(a,y,x,color);
                now=next;
            }
        }
        public void Bar(Vector3 a,Vector3 b,float r,int c,int n=5)=>Rod(a,b,r,r,c,n);
        public Mesh Finish(string label){
            var m=new Mesh{name=label};
            if(v.Count>65000)m.indexFormat=IndexFormat.UInt32;
            m.SetVertices(v);m.SetTriangles(tris,0,true);
            m.SetColors(tint);m.RecalculateNormals();
            m.UploadMeshData(true);
            return m;
        }
    }
 }
}
