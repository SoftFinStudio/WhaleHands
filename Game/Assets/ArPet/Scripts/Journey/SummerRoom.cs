// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static ArPet.DeskArt;

namespace ArPet {
internal sealed partial class Journey {
    internal int Look{get;private set;}=1;
    readonly Vector4[] contacts=new Vector4[9];
    Material house;
    Transform rotor,headMount;
    Collider guard;
    float fanKick,fanSpeed;
    void NudgeFan(Vector3 axis,Vector3 at){
        float offset=Vector3.Dot(at-headMount.position,Vector3.right);
        fanSpeed=Mathf.Clamp(fanSpeed+Mathf.Sign(offset*.8f-axis.x*.05f)*104,-145,145);
        DeskSound.PlayClick(.79f);
    }
    // Shared immutable geometry, local animation pivots. No per-reset file reads.
    readonly System.Collections.Generic.List<Mesh> apartment=new();
    void LoadMeshes(string name,System.Collections.Generic.List<Mesh> meshes){
        if(meshes.Count!=0)return;
        var pack=Resources.Load<TextAsset>("Journey/"+name+"Geometry");
        using var data=new System.IO.BinaryReader(new System.IO.MemoryStream(pack.bytes));
        int parts=data.ReadInt32();
        for(int j=0;j<parts;j++){
            string id=System.Text.Encoding.ASCII.GetString(data.ReadBytes(data.ReadInt32()));
            int count=data.ReadInt32(),indices=data.ReadInt32();
            var v=new Vector3[count];var normal=new Vector3[count];
            var tone=new Color32[count];var kind=new Vector2[count];
            var tri=new int[indices];
            for(int i=0;i<count;i++)v[i]=new Vector3(data.ReadSingle(),data.ReadSingle(),data.ReadSingle());
            for(int i=0;i<count;i++)normal[i]=new Vector3(data.ReadSingle(),data.ReadSingle(),data.ReadSingle());
            for(int i=0;i<count;i++)tone[i]=new Color32(data.ReadByte(),data.ReadByte(),data.ReadByte(),data.ReadByte());
            for(int i=0;i<count;i++)kind[i].x=data.ReadByte();
            System.Buffer.BlockCopy(data.ReadBytes(indices*4),0,tri,0,indices*4);
            var mesh=new Mesh{name="House/"+id,indexFormat=count>65534?IndexFormat.UInt32:IndexFormat.UInt16,
                vertices=v,normals=normal,colors32=tone,uv=kind,triangles=tri};
            if(id=="ReaderJacket"||id=="MathJacket")mesh.uv2=new[]{Vector2.zero,Vector2.up,Vector2.one,Vector2.right};
            meshes.Add(mesh);
        }
        if(name=="Greenhouse")LoadFolds(data,meshes);
        foreach(var mesh in meshes)mesh.UploadMeshData(name!="Greenhouse"||
            (mesh.name!="House/MothLegs"&&!folds.ContainsKey(mesh.name.Substring(6))));
        Resources.UnloadAsset(pack);
    }
    VolumeProfile roomProfile;
    ColorAdjustments colors;
    SplitToning split;
    WhiteBalance balance;
    LiftGammaGain fade;
    void InitGrade(){
        if(!roomProfile){
            roomProfile=desk.GetComponentInChildren<Volume>().profile;
            colors=roomProfile.Add<ColorAdjustments>(true);
            split=roomProfile.Add<SplitToning>(true);
            balance=roomProfile.Add<WhiteBalance>(true);
            fade=roomProfile.Add<LiftGammaGain>(true);
        }
    }
    void SummerRoom(){
        InitGrade();
        LoadMeshes("Room",apartment);
        house=Keep(new Material(Resources.Load<Shader>("Journey/House")));
        house.SetTexture("_ReaderPrint",Resources.Load<Texture2D>("Journey/Chinese1A"));
        var maths=Keep(new Material(house));
        maths.SetTexture("_ReaderPrint",Resources.Load<Texture2D>("Journey/Math1A"));
        var outside=Keep(new Material(house));outside.SetFloat("_Finish",6);
        headMount=Node(root,"Oscillation",-392,166,152);
        rotor=Node(headMount,"Rotation");
        fanKick=fanSpeed=0;
        // The protective grille turns with the head. Keep the base weighted.
        var cage=Node(headMount,"Fan grille").Tilt(0,-63);
        var cover=cage.gameObject.AddComponent<BoxCollider>();
        cover.size=V(172,174,58);cover.center=V(0,0,-4);guard=cover;
        foreach(var mesh in apartment){
            string id=mesh.name.Substring(6);
            var tr=Part(root,mesh,id=="MathJacket"?maths:id.StartsWith("Outside")||id=="Plaster"||id=="Casement"?outside:house);
            artParts.Add(id,tr);
            if(id=="Oscillator"||id=="Rotor")tr.SetParent(id=="Rotor"?rotor:headMount,true);
        }
        var top=Node(root,"Writing desk",0,-15,-33);
        Solid(top,1540,30,624);
        writingSurface=top.GetComponent<BoxCollider>();
        Solid(Node(root,"Fan base",-392,16,152).Tilt(0,-27),154,31,123);
        Solid(Node(root,"Window sill",-87.5f,39,300),576,22,46);
        desk.Cam.farClipPlane=Mathf.Max(desk.Cam.farClipPlane,9);
        desk.Cam.fieldOfView=50.5f;
        SetLook(Look);
        DrawLace();
    }
    internal void SetLook(int index){
        Look=index;
        Shader.SetGlobalFloat("_SummerHands",Page<=2?1:0);
        if(roomProfile==null)return;
        bool active=Page<=2&&Look!=0;
        bool sun=Look==2;
        colors.active=split.active=balance.active=fade.active=active;
        roomProfile.TryGet<Bloom>(out var glow);
        roomProfile.TryGet<DepthOfField>(out var focus);
        roomProfile.TryGet<Vignette>(out var edge);
        glow.threshold.Override(active?.76f:.90f);
        glow.intensity.Override(active?(sun?.48f:.36f):.135f);
        glow.scatter.Override(active?.84f:.66f);
        glow.tint.Override(active?Dye("FFE0F2"):Color.white);
        edge.intensity.Override(active?.32f:.137f);
        // Gaussian depth of field uses the opaque building behind the lace,
        // which cuts rectangular gaps into the transparent foreground.
        focus.active=Page>2;
        if(Page==2&&active){
            glow.tint.Override(Dye("FFE7D1"));
            glow.threshold.Override(.97f);glow.intensity.Override(sun?.41f:.215f);
            colors.contrast.Override(6);colors.saturation.Override(sun?-3:-10);
            colors.postExposure.Override(sun?.21f:.04f);
            edge.intensity.Override(.29f);balance.temperature.Override(sun?5:0);
            fade.lift.Override(new Vector4(1,1,1,0));
        }
        colors.saturation.Override(sun?-13:-14);
        colors.contrast.Override(sun?-5:-1);
        colors.postExposure.Override(sun?.21f:.04f);
        balance.temperature.Override(sun?6:2);balance.tint.Override(sun?-1:1);
        split.shadows.Override(sun?new Color(.48f,.52f,.53f):new Color(.475f,.49f,.525f));
        split.highlights.Override(sun?new Color(.60f,.54f,.45f):new Color(.547f,.496f,.489f));
        split.balance.Override(4f);
        fade.lift.Override(new Vector4(1,1,1,sun?.004f:.003f));
        fade.gamma.Override(new Vector4(1,1,.985f,0));
        fade.gain.Override(new Vector4(1,1,.985f,0));
        if(Page==1&&active){
            glow.tint.Override(Dye("FFF0CC"));
            glow.threshold.Override(.91f);glow.intensity.Override(sun?.35f:.18f);
            colors.saturation.Override(-8);colors.contrast.Override(8);
            colors.postExposure.Override(sun?.22f:0);
            balance.temperature.Override(2);
            split.shadows.Override(new Color(.483f,.50f,.49f));
            split.highlights.Override(new Color(.54f,.512f,.466f));
            edge.intensity.Override(.36f);
            fade.lift.Override(new Vector4(1,1,1,0));
        }
    }
    void SummerFrame(float dt){
        for(int i=0;i<contacts.Length;i++){
            contacts[i]=Vector4.zero;
            if(i>=items.Count||IsDeskProp(items[i]))continue;
            var t=items[i];
            float r=t==armToy?.033f:t==endA||t==endB?.031f:i<Count?.037f:.017f;
            var p=t.transform.position;
            contacts[i]=new Vector4(p.x,p.y,p.z,r);
        }
        Vector3 tip=mitten.position;
        contacts[7]=new Vector4(tip.x,tip.y,tip.z,.022f);
        Vector3 sock=armToy.transform.TransformPoint(V(10,0,-37));
        contacts[8]=new Vector4(sock.x,sock.y,sock.z,.024f);
        house.SetVectorArray("_Props",contacts);
        house.SetVector("_PinkEnd",endA.transform.position);
        house.SetVector("_BlueEnd",endB.transform.position);
        float step=Mathf.Min(dt,.03f);
        fanSpeed+=(-79*fanKick-6.9f*fanSpeed)*step;
        fanKick=Mathf.Clamp(fanKick+fanSpeed*step,-13,13);
        headMount.localRotation=Quaternion.Euler(0,19*Mathf.Sin(elapsed*.67f)+fanKick,0);
        rotor.localRotation=Quaternion.AngleAxis(elapsed*468,Quaternion.Euler(0,-63,0)*Vector3.forward);
        WindLace(dt);
    }
    void DrawLace(){
        cloth=new Mesh{name="Net curtain"};cloth.MarkDynamic();
        var tris=new int[(Columns-1)*(Rows-1)*6];int k=0;
        var uv=new Vector2[fabric.Length];
        for(int j=0;j<Rows;j++)for(int i=0;i<Columns;i++){
            int a=j*Columns+i;
            uv[a]=new Vector2(i/(Columns-1f),j/(Rows-1f));
            if(i==Columns-1||j==Rows-1)continue;
            tris[k++]=a;tris[k++]=a+Columns;tris[k++]=a+1;
            tris[k++]=a+1;tris[k++]=a+Columns;tris[k++]=a+Columns+1;
        }
        cloth.vertices=fabric;cloth.uv=uv;cloth.triangles=tris;
        System.Array.Clear(deflect,0,deflect.Length);System.Array.Clear(speed,0,speed.Length);
        BuildTrim();WindLace(0);
        var voile=Keep(new Material(Resources.Load<Shader>("Journey/Lace")));
        Part(root,cloth,voile);
    }
    // Three-dimensional crochet edge, stitched to the deforming bottom row.
    const int Loops=48,Links=Loops*12+1,Round=5;
    Mesh edging;
    readonly Vector3[] stitch=new Vector3[Links*Round],path=new Vector3[Links];
    readonly Vector2[] circle=new Vector2[Round];
    void BuildTrim(){
        edging=new Mesh{name="Crochet"};edging.MarkDynamic();
        int[] indices=new int[(Links-1)*Round*6];int n=0;
        for(int j=0;j<Round;j++){
            circle[j]=new Vector2(Mathf.Cos(2*Mathf.PI*j/Round),Mathf.Sin(2*Mathf.PI*j/Round));
            for(int i=0;i<Links-1;i++){
                int a=i*Round+j,b=i*Round+(j+1)%Round;
                indices[n++]=a;indices[n++]=b;indices[n++]=a+Round;
                indices[n++]=a+Round;indices[n++]=b;indices[n++]=b+Round;
            }
        }
        edging.vertices=stitch;edging.triangles=indices;
        Part(root,edging,Paint("E8D4B0",.1f));
    }
    void Hem(){
        for(int i=0;i<Links;i++){
            float a=i*(Columns-1f)/(Links-1f);int j=Mathf.Min((int)a,Columns-2);
            float arc=(i%12)*Mathf.PI/6;
            path[i]=Vector3.Lerp(fabric[j],fabric[j+1],a-j)+V(-1.36f*Mathf.Sin(arc),3.8f*Mathf.Cos(arc)-2.3f,-.28f);
        }
        Vector3 side=Vector3.back;
        for(int i=0;i<Links;i++){
            Vector3 axis=(path[Mathf.Min(i+1,Links-1)]-path[Mathf.Max(i-1,0)]).normalized;
            Vector3 up=Vector3.Cross(axis,side).normalized;
            side=Vector3.Cross(up,axis);
            for(int j=0;j<Round;j++)stitch[i*Round+j]=path[i]+(side*circle[j].x+up*circle[j].y)*.00065f;
        }
        edging.vertices=stitch;edging.RecalculateNormals();edging.RecalculateBounds();
    }
    readonly float[] deflect=new float[Columns],speed=new float[Columns];
    void WindLace(float dt){
        dt=Mathf.Min(dt,.033f);
        for(int i=0;i<Columns;i++){
            float u=i/(Columns-1f),x=-352+383*u;
            float breeze=(21+111*u*u)*(.44f+.39f*Mathf.Sin(4*u+elapsed*1.23f)+.17f*Mathf.Sin(elapsed*2.7f+u));
            foreach(var h in Hands)if(h!=null&&h.Present){
                var p=h.Pad(1)-root.position;
                if(p.y>.043f&&p.z>.135f)breeze-=44*Mathf.Clamp01(1-Mathf.Abs(p.x-x*.001f)/.069f);
            }
            float restore=(breeze-deflect[i])*38-speed[i]*5.2f;
            if(i>0&&i<Columns-1)restore+=109*(deflect[i-1]+deflect[i+1]-2*deflect[i]);
            speed[i]+=restore*dt;deflect[i]+=speed[i]*dt;
            for(int j=0;j<Rows;j++){
                float v=j/(Rows-1f),w=1-v,d=deflect[i]*w*w;
                float a=42*u+1.64f*Mathf.Sin(9*u+1.2f*v)+.42f*Mathf.Sin(25*u-.4f*v)+w*(.57f*Mathf.Sin(elapsed*1.27f+5*u)+2*u);
                float fold=13*Mathf.Cos(a)+3.9f*Mathf.Cos(2*a+.48f)+2.1f*Mathf.Sin(3*a);
                float hem=2.85f*Mathf.Cos(2*Mathf.PI*12*u)+4*Mathf.Sin(16*u)+2.1f*Mathf.Sin(32*u)+9*Mathf.Sin(4*u);
                float side=10*w*Mathf.Sin(9*u+elapsed*.73f+v*3);
                fabric[j*Columns+i]=V(x+(.22f+.44f*u)*d+1.8f*w*Mathf.Sin(a)+side,
                    63+372*v+w*(hem+fold*.37f)+Mathf.Abs(d)*(.27f+.31f*u),231+fold-d-5*w*Mathf.Sin(u*29+v*5+elapsed));
            }
        }
        cloth.vertices=fabric;cloth.RecalculateNormals();cloth.RecalculateBounds();Hem();
    }
}
}
