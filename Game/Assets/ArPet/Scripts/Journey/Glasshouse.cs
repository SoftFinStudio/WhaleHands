// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using static ArPet.DeskArt;

namespace ArPet {
internal sealed partial class Journey {
    readonly List<Mesh> greenhouse=new();
    readonly Dictionary<string,Mesh> botanicalParts=new();
    readonly Transform[,] rays=new Transform[3,8];
    readonly Bud[,] petals=new Bud[3,8];
    readonly Transform[] stems=new Transform[3];
    readonly float[] irisAge=new float[3];
    static readonly Vector3[] heads={V(-23,112,9),V(20,151,4),V(64,110,16)};
    Material gardenPaint,dishSurface,spray,soap;
    CameraOverrideOption? oldOpaque;
    void RestoreRefraction(){
        if(!oldOpaque.HasValue)return;
        // Unity can already have destroyed the camera on application quit.
        if(desk.Cam)desk.Cam.GetUniversalAdditionalCameraData().requiresColorOption=oldOpaque.Value;
        oldOpaque=null;
    }
    Material Liquid(int kind,int queue=3000){
        var mat=Keep(new Material(Resources.Load<Shader>("Journey/GardenGlass")));
        mat.SetFloat("_Mode",kind);mat.renderQueue=queue;return mat;
    }
    // All exported meshes share a bench origin. Preserve the authored pose
    // when transferring a moving part to its physical or botanical pivot.
    Transform GardenPart(string id,Transform parent,Material paint=null){
        var tr=Part(root,botanicalParts[id],paint?paint:gardenPaint);
        if(parent!=root)tr.SetParent(parent,true);
        return tr;
    }
    void Glasshouse(){
        LoadMeshes("Greenhouse",greenhouse);botanicalParts.Clear();
        foreach(var m in greenhouse)botanicalParts.Add(m.name.Substring(6),m);
        gardenPaint=Keep(new Material(Resources.Load<Shader>("Journey/Greenhouse")));
        var camera=desk.Cam.GetUniversalAdditionalCameraData();
        oldOpaque=camera.requiresColorOption;
        camera.requiresColorTexture=true;
        desk.Cam.farClipPlane=10;
        spray=Liquid(3,3008);dishSurface=Liquid(0,3003);soap=Liquid(2,3010);
        var glass=Liquid(1,2990);
        var panes=Part(root,Sheet(719,663),glass,0,340,267);
        panes.name="Casement glass";
        foreach(string id in new[]{"Bench","Ironwork","Border","Folio","Specimens"})GardenPart(id,root);
        GardenPart("Slides",root,Liquid(8,2992));
        GardenPart("Motes",root).GetComponent<Renderer>().shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        var garden=GardenPart("OutsideWoodland",root);
        garden.GetComponent<Renderer>().shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        Solid(Node(root,"Walnut",0,-11,-30),905,22,568);
        Solid(Node(root,"Window sill",0,6,249),900,12,24);
        Solid(Node(root,"Casements",0,338,266),870,680,14);
        Solid(Node(root,"Herbarium",365,16,-156).Tilt(0,4),110,31,163);
        desk.Cam.fieldOfView=47;
    }
    // Paired vertex positions and normals from the botanical model. Share
    // the frames across all three heads and only update moving parts.
    sealed class Folds {
        internal readonly Vector3[][] p=new Vector3[3][],n=new Vector3[3][];
        internal Vector3[] scratch;
        internal Vector3[] Blend(Vector3[][] frames,int step,float t){
            var a=frames[step];var b=frames[step+1];
            for(int i=0;i<a.Length;i++)scratch[i]=Vector3.LerpUnclamped(a[i],b[i],t);
            return scratch;
        }
    }
    readonly Dictionary<string,Folds> folds=new();
    void LoadFolds(System.IO.BinaryReader data,List<Mesh> meshes){
        if(data.ReadInt32()!=1)throw new System.IO.InvalidDataException("Unknown botanical fold data");
        int count=data.ReadInt32();
        for(int i=0;i<count;i++){
            string name=System.Text.Encoding.ASCII.GetString(data.ReadBytes(data.ReadInt32()));
            var mesh=meshes.Find(m=>m.name=="House/"+name);
            var f=folds[name]=new Folds();
            f.p[0]=mesh.vertices;f.n[0]=mesh.normals;
            f.scratch=new Vector3[mesh.vertexCount];
            Vector3[] Frame(Vector3[] rest){
                var v=new Vector3[rest.Length];
                for(int j=0;j<v.Length;j++)v[j]=rest[j]+new Vector3(data.ReadSingle(),data.ReadSingle(),data.ReadSingle());
                return v;
            }
            for(int k=1;k<=2;k++){f.p[k]=Frame(f.p[0]);f.n[k]=Frame(f.n[0]);}
        }
    }
    sealed class Bud {
        internal Mesh mesh;
        internal Transform tr;
        internal Folds shape;
        float last;
        internal void Open(float amount){
            float fold=2*(1-amount);
            if(last==fold)return;
            last=fold;
            int k=fold<1?0:1;
            mesh.vertices=shape.Blend(shape.p,k,fold-k);
            mesh.normals=shape.Blend(shape.n,k,fold-k);
        }
    }
    Bud FoldingPart(string name,Transform pivot,Vector3 origin){
        var mesh=Object.Instantiate(botanicalParts[name]);
        mesh.name="Bloom/"+name;mesh.MarkDynamic();
        var tr=Part(pivot,mesh,gardenPaint);tr.localPosition=-origin;
        return new Bud{mesh=mesh,shape=folds[name],tr=tr};
    }
    static float Ease(float from,float to,float x)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(from,to,x));
    void Plant(Transform pot){
        System.Array.Clear(irisAge,0,irisAge.Length);
        GardenPart("Pot",pot);
        for(int i=0;i<3;i++){
            var stalk=stems[i]=Node(pot,"Iris stem",0,55,0);
            GardenPart("Stem"+i,stalk);
            var head=flowers[i]=Node(stalk,"Blossom");
            head.localPosition=heads[i];
            GardenPart("Core"+i,head);
            for(int j=0;j<8;j++){
                var hinge=rays[i,j]=Node(head,"Petal");
                petals[i,j]=FoldingPart("Ray"+i+j,hinge,root.InverseTransformPoint(hinge.position));
            }
        }
    }
    void Blossom(float dt){
        for(int i=0;i<3;i++){
            bool central=i==1;
            // Water starts a bud. Righting the can never halts a petal
            // mid-unfurl, even if only one of the two buds was watered.
            float required=central?.035f:i==0?.18f:.62f;
            if(watered>=required)irisAge[i]=Mathf.Min(1,irisAge[i]+dt/(central?1.6f:i==0?2.58f:2.73f));
            float age=irisAge[i];
            // Stalk extension leads opening. The nodding bud straightens
            // before the heavier outer falls turn down, one at a time.
            float rise=Ease(0,.59f,age),open=Ease(.23f,.96f,age);
            float h=Mathf.Lerp(central?.94f:.74f,1,rise);
            var stem=stems[i];
            float sway=1.7f*Mathf.Sin(elapsed*1.43f+i)+.53f*Mathf.Sin(elapsed*2.57f+3*i);
            float dip=0;
            foreach(var hand in Hands)if(hand.Present){
                var d=flowers[i].position-hand.Pad(1);
                dip+=Mathf.Sign(d.x)*Mathf.Clamp01(1-d.magnitude/.048f);
            }
            float lean=central?0:(1-i)*(6*(1-rise)-2.6f*Mathf.Sin(rise*Mathf.PI));
            stem.localScale=new Vector3(1,h,1);
            stem.localRotation=Quaternion.Slerp(stem.localRotation,Quaternion.Euler(0,0,sway+lean-dip*14),1-Mathf.Exp(-10*dt));
            float tilt=central?-14:Mathf.Lerp(-2,-14,open)+6*Mathf.Sin(rise*Mathf.PI);
            flowers[i].localRotation=Quaternion.Euler(tilt+1.6f*Mathf.Sin(elapsed*2+i),
                central?-29:23-i*24+13*(1-open),(central?0:(i-1)*19*(1-rise))+2.6f*Mathf.Sin(i*4+elapsed));
            flowers[i].localScale=new Vector3(1,1/h,1);
            for(int j=0;j<8;j++){
                bool fall=j<6&&j%2==0;
                float order=((j/2+i)%3)*.069f;
                float start=fall?.19f:j<6?.32f:.40f;
                float f=central?1:Ease(start+order,start+order+.46f,age);
                petals[i,j].Open(f);
                var hinge=rays[i,j];
                float a=j<6?j*Mathf.PI/3-1.32f:(j-6)*Mathf.PI+.35f;
                float bend=(fall?-7:3)*Mathf.Sin(f*Mathf.PI)+
                    f*(.82f*Mathf.Sin(elapsed*2.1f+.7f*j)+.47f*Mathf.Sin(elapsed*3.7f+i));
                hinge.localRotation=Quaternion.AngleAxis(bend,new Vector3(-Mathf.Sin(a),0,Mathf.Cos(a)));
                float size=central?1.05f:i==0?.69f:.78f;
                hinge.localScale=Vector3.one*size;
            }
        }
        void Shade(string name,Transform t,float r){
            var p=t.position;gardenPaint.SetVector(name,new Vector4(p.x,p.y,p.z,r));
        }
        Shade("_Can",can.transform,.057f);Shade("_Wand",wandTip,.021f);
        gardenPaint.SetFloat("_Moisture",watered);
        DryDesk(dt);
    }
}
}
