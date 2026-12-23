// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using static ArPet.DeskArt;
namespace ArPet {
internal sealed partial class Journey {
    // Mesh vertices are baked in room coordinates. The matching oriented
    // boxes and pivots are exported by the same modelling pass.
    readonly Dictionary<string,Transform> artParts=new();
    readonly Dictionary<string,Toy> looseProps=new();
    internal Toy Prop(string id)=>looseProps[id];
    internal int PropCount=>looseProps.Count;
    internal bool IsDeskProp(Toy t)=>Page==0&&t&&t.transform.parent==propRoot;
    Transform propRoot;
    byte[] bodyData;
    void FurnishDesk(){
        propRoot=Node(root,"Loose desk items");
        if(bodyData==null)bodyData=Resources.Load<TextAsset>("Journey/RoomBodies").bytes;
        using var r=new BinaryReader(new MemoryStream(bodyData));
        string Name()=>System.Text.Encoding.ASCII.GetString(r.ReadBytes(r.ReadInt32()));
        Vector3 Point()=>V(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
        int n=r.ReadInt32();
        for(int i=0;i<n;i++){
            string id=Name(),jacket=Name();
            var pivot=Node(propRoot,id);
            pivot.localPosition=Point();
            pivot.localRotation=new Quaternion(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            Vector3 size=Point();
            float mass=r.ReadSingle()*.001f;
            artParts[id].SetParent(pivot,true);
            if(jacket.Length!=0)artParts[jacket].SetParent(pivot,true);
            if(id=="RedPencil"){
                var rod=pivot.gameObject.AddComponent<CapsuleCollider>();
                rod.radius=size.x*.5f;rod.height=size.y;
            }else{
                pivot.gameObject.AddComponent<BoxCollider>().size=size;
                if(id=="EnamelMug"){
                    Solid(Node(pivot,"Pencils",0,71,3),31,75,30);
                    Solid(Node(pivot,"Loop",43,3,0),19,46,7);
                }
            }
            var t=MakeToy(pivot,mass);
            looseProps.Add(id,t);
            var mat=t.Cols[0].sharedMaterial;
            mat.bounciness=.018f;mat.staticFriction=.54f;mat.dynamicFriction=.31f;
            mat.frictionCombine=PhysicsMaterialCombine.Average;
            t.Body.angularDamping=1.8f;
            t.Body.maxAngularVelocity=13;
            t.Body.maxDepenetrationVelocity=.42f;
            t.Body.solverIterations=16;
            t.Body.solverVelocityIterations=6;
            if(id=="EnamelMug")t.Body.centerOfMass=V(0,-7,0);
        }
        // The metal bookends stay in place after volumes leave the row.
        var row=Node(root,"Bookends",302,0,188).Tilt(0,4);
        Solid(Node(row,"Left",-13,54,0),1.6f,108,103);
        Solid(Node(row,"Right",222,54,0),1.6f,108,103);
        Solid(Node(root,"Back wall",0,155,313),1540,332,25);
        artParts.Clear();
    }
    void RecoverProp(Toy t,Vector3 p){
        if(p.y>-.11f&&Mathf.Abs(p.x)<.80f&&p.z>-.40f&&p.z<.335f)return;
        // A fallen volume cannot be reinserted into an occupied shelf.
        // Return it above a clear spot at the near edge and let it settle.
        var b=t.Body;
        b.linearVelocity=b.angularVelocity=Vector3.zero;
        b.rotation=t.HomeRotation;
        Vector3 pos=root.position+V(0,126,-201);
        for(int i=0;i<5;i++){
            var slot=pos+V((i%2==0?1:-1)*((i+1)/2)*175,0,0);
            if(!Physics.CheckBox(slot,V(90,106,100),Quaternion.identity,1,QueryTriggerInteraction.Ignore)){
                pos=slot;break;
            }
        }
        b.position=pos;b.WakeUp();
    }
}
}
