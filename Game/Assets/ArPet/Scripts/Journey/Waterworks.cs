// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using static ArPet.DeskArt;

namespace ArPet {
internal sealed partial class Journey {
    const int Sources=6,History=42,Edges=9;
    internal const float Capacity=520;
    internal static readonly Vector3 CanGrip=V(-86,5,-30);
    internal float Millilitres {get;private set;}
    internal int SoilJets {get;private set;}
    internal bool IsPouring=>pouring;
    internal bool TapOn {get;private set;}
    internal Vector3 LeverPoint=>lever.TransformPoint(V(0,9,-38));
    internal Vector3 TapPoint=>root.position+V(-181.83f,222,52.12f);
    internal bool Filling=>fillTime>0;
    internal bool WaterInFlight=>liquidVisible;
    Transform lever,reservoir,inside;
    Material reservoirGlass,meniscus;
    Vector4 prevWake;
    Vector3 lastCanSpeed,slosh,sloshRate;
    const float InnerRadius=.052f;
    // Polar grid. Waves deform the surface; the outside ring stays on the glass.
    static Mesh PoolMesh(){
        const int segments=104,rings=34;
        var p=new Vector3[segments*rings+1];
        var ids=new int[(rings*2-1)*segments*3];int k=0;
        for(int r=0;r<rings;r++)for(int j=0;j<segments;j++){
            int a=r*segments+j+1,b=r*segments+(j+1)%segments+1;
            float theta=2*Mathf.PI*j/segments;
            p[a]=new Vector3(Mathf.Cos(theta),0,Mathf.Sin(theta))*(.06365f*(r+1)/rings);
            ids[k++]=b;ids[k++]=a;ids[k++]=r==0?0:a-segments;
            if(r!=0){ids[k++]=b;ids[k++]=a-segments;ids[k++]=b-segments;}
        }
        var mesh=new Mesh{name="Clear water",vertices=p,triangles=ids};
        mesh.RecalculateNormals();return mesh;
    }
    static float LiquidHeight(float amount){
        // Invert the spherical cap volume. The rolled lip and thick foot
        // leave a little head space and keep the level inside the glass.
        float v=Mathf.Lerp(.012f,.942f,amount/Capacity);
        return InnerRadius*2*Mathf.Sin(Mathf.Asin(2*v-1)/3);
    }
    float tiltFlow,tapSpeed,fillTime,leverAngle,leverWait;
    bool touchedLever,pouring,liquidVisible;
    Vector3 prevRose;
    // Keep a small set of recent impacts. Nearby droplets grow the same
    // patch, while moving the spout leaves a short trail across the wood.
    readonly Vector4[] pools=new Vector4[6]; // x, z, retained volume, age
    internal bool DeskWet=>System.Array.Exists(pools,w=>w.z>0);
    void Spill(Vector3 at,float amount){
        int best=0;
        for(int i=0;i<pools.Length;i++){
            var p=pools[i];
            float dx=at.x-p.x,dz=at.z-p.y;
            if(p.z>0&&dx*dx+dz*dz<.018f*.018f){best=i;break;}
            if(p.z<pools[best].z)best=i;
        }
        var patch=pools[best];
        float d=(new Vector2(at.x-patch.x,at.z-patch.y)).sqrMagnitude;
        if(d>.018f*.018f||patch.z==0)patch=new Vector4(at.x,at.z,0,0);
        patch.z=Mathf.Min(38,patch.z+amount);patch.w=0;
        pools[best]=patch;
    }
    void DryDesk(float dt){
        for(int i=0;i<pools.Length;i++){
            pools[i].w+=dt;
            pools[i].z=Mathf.Max(0,pools[i].z-dt*(.82f+pools[i].z*.41f));
        }
        gardenPaint.SetVectorArray("_Spills",pools);
    }
    Vector3 wake;
    struct Parcel {
        internal Vector3 p,v;
        internal float amount,age,width;
        internal bool impact,inNeck;
    }
    readonly Parcel[,] rain=new Parcel[Sources,History];
    readonly Parcel[] sprayDrops=new Parcel[26];
    readonly Transform[] droplets=new Transform[26];
    int newest,spark;
    Mesh ribbons;
    Transform falls;
    readonly Vector3[] flowPoint=new Vector3[Sources*History*Edges];
    readonly Vector3[] flowNormal=new Vector3[Sources*History*Edges];
    readonly int[] surfaceIds=new int[Sources*(History-1)*Edges*6];
    readonly Vector2[] sections=new Vector2[Edges];
    void BuildWater(){
        Millilitres=Capacity*.5f;
        newest=spark=SoilJets=0;tiltFlow=tapSpeed=fillTime=leverAngle=leverWait=0;
        touchedLever=TapOn=pouring=liquidVisible=false;
        System.Array.Clear(rain,0,rain.Length);System.Array.Clear(sprayDrops,0,sprayDrops.Length);
        prevRose=nozzle.position;
        GardenPart("Tap",root);
        Segment(root,V(-245,6,109),V(-245,235,109),.011f);
        Segment(root,V(-245,235,109),V(-222,257,88),.008f);
        Segment(root,V(-222,257,88),V(-191,255,60),.008f);
        Segment(root,V(-191,255,60),V(-182,238,52),.008f);
        Segment(root,V(-182,238,52),V(-182,229,52),.009f);
        lever=Node(root,"Porcelain handle",-274,153,109);
        GardenPart("Lever",lever);
        GardenPart("CanGlass",can.transform,Liquid(6,3005));
        reservoirGlass=Liquid(7,3001);
        reservoir=GardenPart("Reservoir",can.transform,reservoirGlass);
        meniscus=Liquid(10,3003);
        inside=Disc(can.transform,0,0,0,InnerRadius*1000,.38f,meniscus);
        lastCanSpeed=slosh=sloshRate=Vector3.zero;
        prevWake=new Vector4(0,0,0,2);
        ribbons=new Mesh{name="Flowing water"};ribbons.MarkDynamic();
        falls=Part(root,ribbons,spray);
        for(int k=0;k<Edges;k++){
            float a=k*2*Mathf.PI/Edges;
            sections[k]=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
        }
        for(int i=0;i<droplets.Length;i++){
            droplets[i]=Ell(root,0,0,0,2,3,2,spray);
            droplets[i].gameObject.SetActive(false);
        }
    }
    void Disturb(Vector3 p){
        if(splash>.52f)WaterSound(false,p);
        prevWake=new Vector4(wake.x,wake.y,wake.z,splash);
        wake=p;ringClock=.125f;splash=0;
    }
    void Valve(float dt){
        leverWait-=dt;
        float nearest=1;
        foreach(var hand in Hands)if(hand.Present&&hand.Held==null)
            for(int i=0;i<5;i++)nearest=Mathf.Min(nearest,Vector3.Distance(hand.Pad(i),LeverPoint));
        if(nearest<.022f&&!touchedLever&&leverWait<=0){
            TapOn=!TapOn;touchedLever=true;leverWait=.32f;
            DeskSound.PlayClick(TapOn?.89f:.73f);
            Tell(TapOn?"水开了。把壶口放到水流下面":"水龙头关好了",1.7f);
        }
        if(nearest>.056f)touchedLever=false;
        leverAngle=Mathf.MoveTowards(leverAngle,TapOn?39:0,dt*279);
        lever.localRotation=Quaternion.Euler(leverAngle,0,0);
        tapSpeed=leverAngle/39;
    }
    void Splash(Vector3 p,int lane){
        if((newest+lane*3)%(lane==5?3:8)!=0)return;
        spark=(spark+1)%sprayDrops.Length;
        float a=2.399f*spark+elapsed;
        sprayDrops[spark]=new Parcel{p=p,v=new Vector3(Mathf.Sin(a)*.175f,.22f+.14f*Mathf.Cos(3*a),Mathf.Cos(a)*.175f),
            amount=.086f,width=.0014f+.00073f*Mathf.Sin(a)};
    }
    static bool Crossed(Vector3 from,Vector3 to,float height,out Vector3 hit){
        hit=from;
        if(from.y<height||to.y>height||from.y<=to.y)return false;
        hit=Vector3.Lerp(from,to,(from.y-height)/(from.y-to.y));return true;
    }
    bool Land(int j,Vector3 from,ref Parcel parcel,ref int mask){
        ref Vector3 to=ref parcel.p;
        float amount=parcel.amount;
        var offset=root.position;
        Vector3 at;
        if(j==5){
            var tr=can.transform;
            var local=tr.InverseTransformPoint(to);
            if(tr.up.y>.78f&&Crossed(tr.InverseTransformPoint(from),local,.044f,out at)&&
               at.x*at.x+at.z*at.z<.039f*.039f){
                parcel.inNeck=true;
            }
            if(parcel.inNeck){
                float level=tr.position.y+LiquidHeight(Millilitres);
                if(to.y>level)return false;
                if(Millilitres<Capacity&&Millilitres+amount>=Capacity)Tell("水壶满了。再拨一下白瓷扳手关水",2);
                Millilitres=Mathf.Min(Capacity,Millilitres+amount);
                fillTime=.11f;to.y=level;
                Splash(to,j);return true;
            }
            if(Crossed(tr.InverseTransformPoint(from),local,.032f,out at)&&at.x*at.x+at.z*at.z<.054f*.054f){
                Splash(to,j);return true;
            }
        }
        var soil=offset+V(48,56,64);
        if(j<5&&((Crossed(from,to,soil.y,out at)&&(at-soil).sqrMagnitude<.044f*.044f)||
                (Crossed(from,to,offset.y+.025f,out at)&&InSeedbed(at-offset)))){
            Irrigate(amount);
            mask|=1<<j;
            watered=Mathf.Min(1,watered+amount/68);
            to=at;Splash(at,j);return true;
        }
        var bowl=water.position+V(0,1,0);
        if(Crossed(from,to,bowl.y,out at)&&(at-bowl).sqrMagnitude<.061f*.061f){
            if(ringClock<=0)Disturb(at);
            to=at;Splash(at,j);return true;
        }
        if(to.y>offset.y+.0008f)return false;
        at=to;at.y=offset.y+.001f;
        Spill(at,amount);to=at;
        Splash(at,j);return true;
    }
    void GardenStep(float dt){
        Valve(dt);fillTime-=dt;
        var velocity=can.Body.linearVelocity;
        var impulse=Vector3.ProjectOnPlane(velocity-lastCanSpeed,Vector3.up);
        lastCanSpeed=velocity;
        sloshRate+=Vector3.ClampMagnitude(impulse,.37f)*19-(slosh*184+sloshRate*6.7f)*dt;
        slosh=Vector3.ClampMagnitude(slosh+sloshRate*dt,.16f);
        float tilt=-can.transform.right.y;
        bool lifted=can.Body.position.y-root.position.y>.071f;
        pouring=lifted&&Millilitres>.001f&&tilt>(pouring?.154f:.216f)&&nozzle.position.y-root.position.y>.012f;
        float strength=Mathf.InverseLerp(.15f,.83f,tilt);
        tiltFlow=pouring?Mathf.Lerp(.44f,1,strength):0;
        float dose=Mathf.Min(Millilitres,dt*55*tiltFlow);
        Millilitres-=dose;
        if(dose>0&&Millilitres<=.001f)Tell("没水了。拨左侧白瓷扳手，把壶口接到水流下",3);
        newest=(newest+1)%History;
        Vector3 speed=Vector3.ClampMagnitude((nozzle.position-prevRose)/dt,.38f);
        prevRose=nozzle.position;
        int mask=0;
        for(int j=0;j<Sources;j++){
            for(int i=0;i<History;i++){
                ref var drop=ref rain[j,i];if(drop.amount<=0)continue;
                if(drop.impact){drop.amount=0;continue;}
                var p=drop.p;
                drop.p+=drop.v*dt+Vector3.down*(4.905f*dt*dt);
                drop.v+=Vector3.down*(9.81f*dt);drop.age+=dt;
                // Keep the last cross-section through the contact frame. Otherwise
                // the stream stops one simulation step short of the surface.
                if(Land(j,p,ref drop,ref mask))drop.impact=true;
            }
            if(j==5){
                if(tapSpeed>0)rain[j,newest]=new Parcel{p=TapPoint,v=Vector3.down*.63f,
                    amount=tapSpeed*dt*145,width=.0052f*Mathf.Sqrt(tapSpeed)};
            }else if(dose>0){
                float a=j*Mathf.PI*.5f;
                var ray=j==0?Vector3.zero:nozzle.right*Mathf.Cos(a)+nozzle.forward*Mathf.Sin(a);
                var origin=nozzle.position+.0042f*nozzle.up+.008f*ray;
                var v=nozzle.up*(.19f+.17f*strength)+.048f*ray+speed*.65f;
                rain[j,newest]=new Parcel{p=origin,v=v,amount=dose/5,width=(j==0?.00175f:.00132f)*Mathf.Sqrt(tiltFlow)};
            }
        }
        SoilJets=0;for(int j=0;j<5;j++)SoilJets+=(mask>>j)&1;
        for(int k=0;k<sprayDrops.Length;k++){
            ref var d=ref sprayDrops[k];if(d.amount<=0)continue;
            d.amount-=dt;d.v+=Vector3.down*(dt*9.81f);d.p+=d.v*dt;
            if(d.p.y<root.position.y+.001f)d.amount=0;
        }
    }
    void DrawWater(){
        bool hasWater=Millilitres>.001f;
        if(reservoir.gameObject.activeSelf!=hasWater){
            reservoir.gameObject.SetActive(hasWater);inside.gameObject.SetActive(hasWater);
        }
        if(hasWater){
            float h=LiquidHeight(Millilitres);
            Vector3 up=(Vector3.up+slosh).normalized;
            Vector3 surface=can.transform.position+up*h;
            inside.SetPositionAndRotation(surface,Quaternion.FromToRotation(Vector3.up,up));
            float radius=Mathf.Sqrt(1-h*h/(InnerRadius*InnerRadius));
            inside.localScale=new Vector3(radius,1,radius);
            reservoirGlass.SetVector("_Level",new Vector4(up.x,up.y,up.z,Vector3.Dot(up,surface)));
            meniscus.SetFloat("_Surge",slosh.magnitude+(Filling?.15f:0));
        }
        int idx=0;
        for(int j=0;j<Sources;j++){
            bool connected=false;
            Vector3 normal=j==5?Vector3.right:nozzle.forward;
            for(int k=0;k<History;k++){
                ref var w=ref rain[j,(newest-k+History)%History];
                if(w.amount<=0){connected=false;continue;}
                Vector3 tangent=w.v.normalized;
                normal=Vector3.ProjectOnPlane(normal,tangent).normalized;
                if(normal.sqrMagnitude<.1f)normal=Vector3.Cross(tangent,Vector3.right).normalized;
                Vector3 around=Vector3.Cross(tangent,normal);
                float waviness=.05f+(j==5?.045f:.33f)*Mathf.InverseLerp(.04f,.16f,w.age);
                float rad=w.width*Mathf.Sqrt(Mathf.Min(1,(j==5?.68f:.38f)/Mathf.Max(.01f,w.v.magnitude)))*
                    (1+waviness*Mathf.Sin(w.age*227-elapsed*39+j*3.8f));
                int start=(j*History+k)*Edges;
                for(int n=0;n<Edges;n++){
                    var dir=normal*sections[n].x+around*sections[n].y;
                    flowPoint[start+n]=w.p-root.position+dir*rad;
                    flowNormal[start+n]=dir;
                    if(!connected)continue;
                    int a=start+n,b=start+(n+1)%Edges;
                    surfaceIds[idx++]=a-Edges;surfaceIds[idx++]=b-Edges;surfaceIds[idx++]=a;
                    surfaceIds[idx++]=a;surfaceIds[idx++]=b-Edges;surfaceIds[idx++]=b;
                }
                connected=true;
            }
        }
        liquidVisible=idx!=0;
        if(falls.gameObject.activeSelf!=liquidVisible)falls.gameObject.SetActive(liquidVisible);
        if(liquidVisible){
            ribbons.vertices=flowPoint;ribbons.normals=flowNormal;
            ribbons.SetTriangles(surfaceIds,0,idx,0,true);
        }
        for(int k=0;k<sprayDrops.Length;k++){
            var p=sprayDrops[k];var tr=droplets[k];
            if(tr.gameObject.activeSelf!=(p.amount>0))tr.gameObject.SetActive(p.amount>0);
            if(p.amount<=0)continue;
            tr.position=p.p;tr.localScale=Vector3.one*p.width*Mathf.Clamp01(p.amount*30);
        }
    }
}
}
