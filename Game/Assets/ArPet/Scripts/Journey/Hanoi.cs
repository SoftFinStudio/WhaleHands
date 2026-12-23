// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using System.Collections.Generic;
using static ArPet.DeskArt;

namespace ArPet {
internal sealed partial class Journey {
    internal bool solved,wrong;
    const int Sectors=20;
    static Vector3 Peg(int n)=>V(165*(n-1),7,8);
    float PegHeight=>Count==4?78:60;
    void BuildPuzzle(){
        solved=wrong=false;
        var wood=PlayPaint("B28A62",1);
        var spindle=PlayPaint("C39B65",2);
        var plinth=Slab(root,0,3.5f,8,496,7,155,9,wood,1.8f);
        Solid(plinth,496,7,155);
        for(int i=0;i<3;i++){
            var p=Node(root,"Spindle",165*(i-1),7,8);
            var shaft=Turn(p,0,0,0,spindle,0,0,6,0,6,54,5.8f,55.6f,5,57.3f,3.5f,58.9f,1.5f,59.8f,0,60);
            shaft.localScale=new Vector3(1,PegHeight/60,1);
            Loop(p,0,.01f,0,6.1f,.4f,Paint("765031",0));
            var c=p.gameObject.AddComponent<CapsuleCollider>();
            c.radius=.006f;c.height=PegHeight*.001f;c.center=V(0,PegHeight*.5f,0);
        }
        for(int i=0;i<Count;i++){
            int size=Count-1-i;
            float r=39+12*size;
            var disc=Node(root,"Hanoi "+size,-165,15.5f+16.6f*i,8);
            var lacquer=PlayPaint(size==0?"EF210A":size==1?"055EE6":size==2?"FFD211":"129C49",3);
            float[] profile={24,-8,r-3,-8,r-1,-7,r,-5,r,5,r-1,7,r-3,8,24,8,22,7,21,5,21,-5,22,-7};
            var closed=new List<float>(profile){24,-8};
            Turn(disc,0,0,0,lacquer,closed.ToArray());
            // The paint wears most on the two rounded lips.
            var arc=Keep(Sector(profile));
            for(int k=0;k<Sectors;k++){
                var part=Node(disc,"Rim").Tilt(0,360f*k/Sectors);
                var c=part.gameObject.AddComponent<MeshCollider>();c.convex=true;c.sharedMesh=arc;
            }
            var t=MakeToy(disc,.056f+size*.025f);
            var mat=t.Cols[0].sharedMaterial;
            mat.dynamicFriction=.14f;mat.staticFriction=.22f;mat.bounciness=0;
            mat.frictionCombine=PhysicsMaterialCombine.Minimum;
            t.Body.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;
        }
    }
    // Extrude a bevelled radial section. The INNER flat is tangent at 21 mm.
    static Mesh Sector(float[] profile){
        int n=profile.Length/2;
        var v=new Vector3[n*2];var faces=new List<int>();
        float half=Mathf.PI/Sectors;
        for(int i=0;i<n;i++){
            float x=profile[i*2],y=profile[2*i+1];
            if(x>24)x*=Mathf.Cos(half);
            float z=x*Mathf.Tan(half);
            v[i]=V(x,y,-z);v[i+n]=V(x,y,z);
            int j=(i+1)%n;
            faces.AddRange(new[]{i,j,j+n,i,j+n,i+n});
            if(i>0&&i<n-1)faces.AddRange(new[]{0,j,i,n,i+n,j+n});
        }
        return new Mesh{name="Bevel",vertices=v,triangles=faces.ToArray()};
    }
    internal int Through(Toy t){
        Vector3 center=t.Body.position-root.position;
        Vector3 up=t.Body.rotation*Vector3.up;
        if(Mathf.Abs(up.y)<.50f)return -1;
        for(int i=0;i<3;i++){
            var q=Peg(i);
            float height=Vector3.Dot(center-q,up)/up.y;
            if(height<.004f||height>=(PegHeight-.1f)*.001f)continue;
            if((q+Vector3.up*height-center).sqrMagnitude<.016f*.016f)return i;
        }
        return -1;
    }
    bool FreeDisc(Toy t){
        int peg=Through(t);
        for(int i=0;i<Count;i++){
            var other=items[i];
            if(other==t)continue;
            if(other.Owner!=null)return false;
            if(peg>=0&&other.Body.position.y>t.Body.position.y+.005f&&Through(other)==peg)return false;
        }
        return true;
    }
    // Deliberately read-only. Placement is entirely due to rigid body contacts.
    void PuzzleStep(float dt){
        bool full=true,invalid=false;
        for(int i=0;i<Count;i++){
            var t=items[i];var b=t.Body;
            if(t.Owner!=null||b.linearVelocity.sqrMagnitude>.0004f||b.angularVelocity.sqrMagnitude>.18f){
                delay=0;wrong=false;return;
            }
            int peg=Through(t);
            if(peg!=2)full=false;
            if(peg<0)continue;
            for(int j=0;j<i;j++)
                if(Through(items[j])==peg&&items[j].Body.position.y>b.position.y+.005f)invalid=true;
        }
        if((delay+=dt)<.20f)return;
        if(invalid&&!wrong)DeskSound.PlayClick(.78f);
        wrong=invalid;
        if(full&&!wrong&&!solved){solved=true;Finish("最后一盘落好了。下一站，玻璃花房");}
    }
}
}
