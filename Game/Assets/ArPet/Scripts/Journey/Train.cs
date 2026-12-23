// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using UnityEngine.Rendering.Universal;
using System.Collections.Generic;
using static ArPet.DeskArt;
namespace ArPet {
internal sealed partial class Journey {
    readonly List<Mesh> railArt=new();
    readonly Transform[] poles=new Transform[3],rushes=new Transform[2],islands=new Transform[2];
    Transform ferry;
    Material carriage;
    void RailRoom(){
        LoadMeshes("Twilight",railArt);
        desk.Cam.farClipPlane=13;desk.Cam.fieldOfView=49.5f;
        var camera=desk.Cam.GetUniversalAdditionalCameraData();
        oldOpaque=camera.requiresColorOption;
        camera.requiresColorTexture=true;
        view=Keep(new Material(Resources.Load<Shader>("Journey/Twilight")));
        carriage=Keep(new Material(Resources.Load<Shader>("Journey/RailCabin")));
        foreach(var m in railArt){
            switch(m.name.Substring(6)){
                case "OutsideHarbour":for(int i=0;i<2;i++)islands[i]=Part(root,m,view);break;
                case "OutsideFerry":ferry=Part(root,m,view);break;
                case "OutsidePost":for(int i=0;i<3;i++)poles[i]=Part(root,m,view);break;
                case "OutsideRushes":for(int i=0;i<2;i++)rushes[i]=Part(root,m,view);break;
                case "OutsideLight":Part(root,m,view);break;
                default:Part(root,m,carriage);break;
            }
        }
        Solid(Node(root,"Table",0,-18,-117),1480,36,520);
        Solid(Node(root,"Sill",0,14,137),1100,28,34);
        Solid(Node(root,"Journal",-252,11,-42).Tilt(0,-13),160,22,191);
        var cup=Node(root,"Tea",252,48,44).gameObject.AddComponent<CapsuleCollider>();
        cup.radius=.042f;cup.height=.101f;
        Node(root,"Mandarin",297,28,-49).gameObject.AddComponent<SphereCollider>().radius=.033f;
        Node(root,"Clementine",222,24,-58).gameObject.AddComponent<SphereCollider>().radius=.029f;
    }
    void RollBy(){
        view.SetFloat("_Clock",elapsed);carriage.SetFloat("_Clock",elapsed);
        var q=slime.Body.position-root.position;
        carriage.SetVector("_Jelly",q);
        for(int i=0;i<2;i++){
            islands[i].localPosition=Vector3.right*(i*10.6f-Mathf.Repeat(.043f*elapsed,10.6f));
            rushes[i].localPosition=Vector3.right*(i*5.8f-Mathf.Repeat(1.72f*elapsed,5.8f));
        }
        ferry.localPosition=Vector3.right*(3.27f-Mathf.Repeat(.081f*elapsed+3.27f,6.54f));
        for(int i=0;i<3;i++)poles[i].localPosition=Vector3.right*((i-1)*3.74f+1.5f-Mathf.Repeat(1.27f*elapsed,3.74f));
    }
    float cling,impact,grace,resting;
    internal bool stuck;
    Toy slime;
    Vector3 top;
    void BuildTrain(){
        stuck=false;cling=impact=grace=resting=0;
        Solid(Node(root,"Glass",0,208,150),900,420,10);
        WindowMist();MakeSlime();TrainFrame(0);
    }
    const int W=640,H=304;
    const float PaneZ=.145f,Radius=.027f,PixelsPerMetre=800;
    Texture2D mist;
    Material condensate;
    readonly byte[] pixels=new byte[W*H],capacity=new byte[W*H];
    readonly Vector3[,] traces=new Vector3[2,5];
    bool dirty;
    float fogTimer,breathAge;
    int humidity;
    internal int FogAt(float x,float y){
        int i=Mathf.Clamp(Mathf.RoundToInt(W*.5f+x*PixelsPerMetre),0,W-1);
        int j=Mathf.Clamp(Mathf.RoundToInt((y-.030f)*PixelsPerMetre),0,H-1);
        return pixels[j*W+i];
    }
    internal int CentreFog=>FogAt(0,.130f);
    void WindowMist(){
        breathAge=fogTimer=0;humidity=0;
        System.Array.Clear(traces,0,traces.Length);
        System.Array.Clear(pixels,0,pixels.Length);
        if(capacity[W*(H/2)+W/2]==0){
            // Broad warm centre with a slower, irregular fringe.
            for(int j=0;j<H;j++)for(int i=0;i<W;i++){
                float n=Mathf.PerlinNoise(i*.037f,j*.037f);
                float x=(i-W*.5f+8*n)/230,y=(j-H*.398f)/134;
                float density=Mathf.SmoothStep(0,1,Mathf.Clamp01(1.19f-x*x-y*y+.21f*n));
                capacity[j*W+i]=(byte)((200+39*n)*density);
            }
        }
        mist=Keep(new Texture2D(W,H,TextureFormat.R8,false,true));
        mist.wrapMode=TextureWrapMode.Clamp;
        condensate=Keep(new Material(Resources.Load<Shader>("Journey/Condensation")));
        condensate.SetTexture("_Mist",mist);Upload();
        Part(root,Sheet(800,380),condensate,0,220,144);
    }
    void Upload(){mist.SetPixelData(pixels,0);mist.Apply(false);dirty=false;}
    void ClearFog(Vector3 point,float radius){
        Vector3 p=point-root.position;
        int x=Mathf.RoundToInt(W*.5f+p.x*PixelsPerMetre);
        int y=Mathf.RoundToInt((p.y-.03f)*PixelsPerMetre);
        int r=Mathf.CeilToInt(radius*PixelsPerMetre);
        for(int j=Mathf.Max(0,y-r);j<=Mathf.Min(H-1,y+r);j++)
            for(int i=Mathf.Max(0,x-r);i<=Mathf.Min(W-1,x+r);i++){
                int d=(x-i)*(x-i)+(y-j)*(y-j);
                if(d>=r*r)continue;
                float t=d/(float)(r*r);
                int k=j*W+i;
                pixels[k]=(byte)Mathf.Min(pixels[k],230*t*t*t*t);
            }
        dirty=true;
    }
    void TrainFrame(float dt){
        RollBy();
        Sculpt(dt);
        condensate.SetFloat("_Dusk",Mathf.Clamp01(elapsed/230));
        bool exhale=breath>0;
        breathAge=Mathf.MoveTowards(breathAge,exhale?1:0,dt*(exhale?1.56f:2.5f));
        fogTimer+=dt;
        if(fogTimer>=1/30f&&(exhale||humidity>0)){
            // Accumulate fractional drying time, independent of frame rate.
            float step=Mathf.Min(fogTimer,.092f);
            int change=Mathf.Max(1,Mathf.RoundToInt(step*(exhale?408:29)));
            fogTimer=0;
            if(exhale){
                // The cold rim fogs last. A new short puff cannot erase
                // moisture that is still present from a longer breath.
                int rim=Mathf.RoundToInt(185*(1-breathAge)*(1-breathAge));
                for(int k=0;k<pixels.Length;k++){
                    int target=capacity[k]-rim;
                    if(pixels[k]<target)pixels[k]=(byte)Mathf.Min(target,pixels[k]+change);
                }
                humidity=255;
            }else{
                for(int k=0;k<pixels.Length;k++)pixels[k]=(byte)Mathf.Max(0,pixels[k]-change);
                humidity=Mathf.Max(0,humidity-change);
            }
            dirty=true;
        }
        if(humidity>0){
            for(int side=0;side<2;side++)for(int i=0;i<5;i++){
                var h=Hands[side];var p=h.Pad(i);
                if(!h.Present||h.Held!=null||p.z-root.position.z<PaneZ-.022f){
                    traces[side,i]=Vector3.zero;continue;
                }
                var start=traces[side,i];float d=Vector3.Distance(start,p);
                if(start!=Vector3.zero&&d<.094f)
                    for(float l=.0035f;l<d;l+=.0035f)ClearFog(Vector3.Lerp(start,p,l/d),.0088f);
                ClearFog(p,.0088f);traces[side,i]=p;
            }
            var pos=slime.Body.position;
            if(stuck||pos.z-root.position.z>PaneZ-Radius-.004f)ClearFog(pos,.036f);
        }else if(!exhale){
            fogTimer=0;
            if(dirty)System.Array.Clear(traces,0,traces.Length);
        }
        if(dirty)Upload();
    }
    const int JellySlices=52,Layers=38;
    readonly Vector3[] skinPoints=new Vector3[(Layers+1)*JellySlices];
    readonly Vector3[] orb=new Vector3[(Layers+1)*JellySlices];
    Mesh slimeMesh;
    Transform blob;
    Material resin;
    float spread,squash,held,extension;
    Vector3 inertia;
    void MakeSlime(){
        var t=Node(root,"Sea glass",0,29,-63);
        t.gameObject.AddComponent<SphereCollider>().radius=Radius;
        slime=MakeToy(t,.054f,HoldStyle.Gel);
        slime.Cols[0].sharedMaterial.bounciness=.015f;
        slime.Body.angularDamping=18;
        spread=held=extension=0;squash=1;inertia=Vector3.zero;
        slimeMesh=new Mesh{name="Sea glass membrane"};slimeMesh.MarkDynamic();
        int[] indices=new int[Layers*JellySlices*6];
        for(int j=0;j<=Layers;j++){
            float a=(j/(float)Layers-.5f)*3.139f,rad=Mathf.Cos(a);
            for(int k=0;k<JellySlices;k++){
                float b=k*Mathf.PI*2/JellySlices;
                int n=j*JellySlices+k;
                orb[n]=new Vector3(rad*Mathf.Cos(b),Mathf.Sin(a),-rad*Mathf.Sin(b));
                if(j==Layers)continue;
                int m=j*JellySlices+(k+1)%JellySlices;
                indices[n*6]=n;indices[n*6+1]=m;indices[n*6+2]=n+JellySlices;
                indices[n*6+3]=n+JellySlices;indices[n*6+4]=m;indices[n*6+5]=m+JellySlices;
            }
        }
        slimeMesh.vertices=orb;slimeMesh.triangles=indices;
        resin=Keep(new Material(Resources.Load<Shader>("Journey/SeaGlass")));
        blob=Part(root,slimeMesh,resin);
    }
    // A single surface from the contact patch to the neck. Gravity stretches
    // the upper rings while the lower lobe keeps its weight.
    void Sculpt(float dt){
        var body=slime.Body;
        var p=body.position;
        float baseY=p.y-root.position.y;
        float gap=PaneZ-(p.z-root.position.z);
        float compress=stuck?1:1-Mathf.InverseLerp(.028f,.038f,gap);
        float floor=slime.Owner==null&&!stuck?1-Mathf.InverseLerp(Radius,Radius+.013f,baseY):0;
        spread=Mathf.Lerp(spread,compress,1-Mathf.Exp(-dt*(stuck?49:24)));
        held=Mathf.Lerp(held,slime.Owner!=null?1:0,1-Mathf.Exp(-dt*21));
        squash=Mathf.Lerp(squash,floor,1-Mathf.Exp(-dt*27));
        extension=Mathf.Lerp(extension,stuck?Mathf.Clamp(top.y-p.y,0,.091f):0,1-Mathf.Exp(-dt*24));
        inertia=Vector3.Lerp(inertia,stuck?Vector3.zero:Vector3.ClampMagnitude(body.linearVelocity,1.5f),1-Mathf.Exp(-dt*16));
        float bulge=stuck?(.36f*Mathf.Min(impact,1.6f)+.22f)*Mathf.Exp(-cling*5.5f):0;
        float sway=Mathf.Sin(elapsed*7)*.019f;
        var pinch=slime.Owner==null?Vector3.right:(slime.Owner.Pad(1)-slime.Owner.Pad(0)).normalized;
        blob.position=p;
        for(int j=0;j<=Layers;j++){
            float y=orb[j*JellySlices].y;
            float pull=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.16f,.99f,y));
            float neck=1-.69f*Mathf.SmoothStep(0,1,pull*1.64f)*Mathf.Clamp01(extension*25)+.21f*pull*pull;
            for(int k=0;k<JellySlices;k++){
                int n=j*JellySlices+k;
                Vector3 u=orb[n];
                float warp=1+.05f*u.x*u.z+.048f*(u.x*u.x-3*u.z*u.z)*u.x+sway*(u.z*u.z-y*y);
                Vector3 v=u*(Radius*warp*(1+.10f*held));
                v-=pinch*(Vector3.Dot(pinch,v)*held*.26f);
                v+=inertia*(Vector3.Dot(inertia,v)*.108f);
                v.x+=.004f*squash*u.z;
                var table=V(u.x*37*warp*(1-.24f*y),Mathf.Max(-26.95f,-11+22*y),u.z*35*warp*(1-.24f*y));
                var glass=V(u.x*36*warp*(1+bulge)*neck,y*33*(1+.49f*bulge),
                    14+u.z*16*neck+pull*8);
                glass.y+=extension*pull;glass.z=Mathf.Min(.0258f,glass.z);
                v=Vector3.Lerp(Vector3.Lerp(v,table,squash),glass,spread);
                if(baseY>=0)v.y=Mathf.Max(-baseY+.00006f,v.y);
                v.z=Mathf.Min(gap-.0012f,v.z);
                skinPoints[n]=v;
            }
        }
        slimeMesh.vertices=skinPoints;slimeMesh.RecalculateNormals();slimeMesh.RecalculateBounds();
        resin.SetFloat("_Clock",elapsed);resin.SetFloat("_Spread",spread);
    }
    internal void RecoverSlime(){
        Peel();slime.HomeNow();grace=.36f;
    }
    void Peel(){
        stuck=false;grace=.32f;
        var b=slime.Body;b.isKinematic=false;b.useGravity=true;
        b.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
    }
    internal void BeforeGrab(Toy toy){
        if(Page==1&&Flower(toy) is Dandelion d)Pluck(d);
        if(Page==2&&toy==slime&&stuck){GelNote(true);Peel();}
    }
    void SlimeStep(float dt){
        var b=slime.Body;Vector3 p=b.position;
        float gap=PaneZ-(p.z-root.position.z)-Radius;
        grace-=dt;
        if(!stuck){
            // A flattened gel pad dissipates lateral energy rapidly on wood.
            if(slime.Owner==null&&p.y-root.position.y<Radius+.001f&&!b.IsSleeping()){
                var speed=b.linearVelocity;
                float damping=Mathf.Exp(-dt*20);
                b.linearVelocity=new Vector3(speed.x*damping,speed.y,speed.z*damping);
                b.angularVelocity*=damping;
            }
            if(gap>.006f)impact=Mathf.Max(0,b.linearVelocity.z);
            if(slime.Owner==null&&gap<=.003f&&gap>-.012f&&p.y-root.position.y>.056f&&p.y-root.position.y<.35f&&Mathf.Abs(p.x-root.position.x)<.355f&&grace<=0){
                b.linearVelocity=b.angularVelocity=Vector3.zero;
                b.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;
                b.isKinematic=true;slime.AirTime=0;stuck=true;top=p;cling=resting=0;
                GelNote(false);Tell("试试用手指托住下缘，或捏住它揭下来",2.8f);
            }
            return;
        }
        cling+=dt;
        bool caught=false;
        foreach(var h in Hands)if(h.Present&&h.Held==null){
            for(int i=0;i<6;i++){
                var d=h.Pad(i)-p;
                if(Mathf.Abs(d.x)>.036f||d.y>-.012f||d.y<-.058f||Mathf.Abs(d.z)>.042f)continue;
                p.x+=Mathf.Clamp(d.x,-dt*.09f,dt*.09f);caught=true;break;
            }
        }
        if(caught)resting+=dt;
        else if(cling>.42f){
            resting=0;
            p.y-=dt*Mathf.Min(.048f,.013f+.0075f*cling);
        }
        if(cling>5.7f||resting>1.8f||p.y-root.position.y<.055f){
            GelNote(true);Peel();b.linearVelocity=V(0,-43,-69);return;
        }
        b.MovePosition(p);top=Vector3.MoveTowards(top,p,dt*.007f);
    }
}
}
