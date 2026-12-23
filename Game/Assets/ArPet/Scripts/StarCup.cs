// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using static ArPet.DeskArt;
namespace ArPet {
public sealed partial class StarDesk {
    // Foot origin. A thick rolled rim, real cavity and a loop large enough
    // for a fingertip. Each grip group uses the same solid parts as PhysX.
    internal static Toy AddMug(Transform scene){
        var cup=Node(scene,"Morning star",219,1,30).Tilt(0,23);
        var outside=Node(cup,"Glaze");
        var handle=Node(cup,"Ear");
        var foot=Node(cup,"Foot");
        outside.gameObject.AddComponent<GripSite>().Set(HoldStyle.Side);
        handle.gameObject.AddComponent<GripSite>().Set(HoldStyle.Handle);
        foot.gameObject.AddComponent<GripSite>().Set(HoldStyle.Base);
        var glaze=Paint("FFF1CE",.72f);
        var pool=Paint("5CCBD7",.78f);
        Turn(outside,0,0,0,glaze,0,2,24,2,27,3,30,6,31,10,32,18,33,58,
             33,63,32,65,30.5f,65.6f,29,65,28.4f,63,27,16,26,12,24,10,0,10);
        Disc(foot,0,2,0,25,4,pool);
        Loop(outside,0,63,0,31,2.5f,pool);
        Loop(outside,0,54,0,32.6f,.95f,pool);
        Loop(outside,0,51,0,32.6f,.7f,Paint("FFAC5B",.53f));
        for(int i=0;i<9;i++){
            float ang=i*40+10;
            var patch=Node(outside,"Sprinkles").Tilt(0,ang);
            if(i!=0&&i!=2&&i!=3)Star(patch,0,32,-32,5.5f,Paint(i%2==0?Amber:"FF97AA",.4f)).Tilt(0,0,ang);
        }
        Star(outside,0,32,-32,14,Paint("FFAC30",.44f)).Tilt(0,0,9);
        for(int j=-1;j<=1;j+=2)Ell(outside,j*4,33,-36,1.8f,2.8f,1.8f,Paint(Ink));
        Ell(outside,0,30,-36.3f,3,1.3f,1.4f,Paint(Ink));
        var bottom=foot.gameObject.AddComponent<BoxCollider>();
        bottom.center=V(0,4.5f,0);bottom.size=V(38,9,38);
        var cross=Node(foot,"Base support").Tilt(0,45);
        Solid(cross,38,9,38);cross.GetComponent<BoxCollider>().center=V(0,4.5f,0);
        for(int j=0;j<16;j++){
            var face=Node(outside,"Wall").Tilt(0,j*22.5f);
            var wall=face.gameObject.AddComponent<BoxCollider>();
            wall.center=V(0,36,29.7f);wall.size=V(12.6f,57.5f,5);
            var edge=Node(foot,"Heel").Tilt(0,j*22.5f);
            var heel=edge.gameObject.AddComponent<BoxCollider>();
            heel.center=V(0,6,23);heel.size=V(11.6f,7.7f,13);
        }
        // Circular D handle. The inner hole has no collision proxy.
        var loop=Loop(handle,39,35,0,20,5.3f,pool).Tilt(90);
        Mesh arch=loop.GetComponent<MeshFilter>().sharedMesh;
        var verts=arch.vertices;var ns=arch.normals;var uv=arch.uv;
        for(int i=0;i<verts.Length;i++){
            var bend=Quaternion.Euler(0,118+124*uv[i].x,0);
            verts[i]=bend*verts[i]; ns[i]=bend*ns[i];
        }
        arch.vertices=verts;arch.normals=ns;arch.RecalculateBounds();
        for(int i=0;i<16;i++){
            float a=2*Mathf.PI*i/16;
            if(Mathf.Cos(a)<-.52f)continue;
            var part=Node(handle,"Porcelain",39+19.6f*Mathf.Cos(a),35+19.6f*Mathf.Sin(a),0).Tilt(0,0,i*22.5f);
            var pad=part.gameObject.AddComponent<CapsuleCollider>();
            pad.direction=1;pad.height=.0184f;pad.radius=.00535f;
        }
        foreach(int j in new[]{-1,1})Ell(handle,32,35+j*18,0,14,13,13,pool);
        var toy=cup.gameObject.AddComponent<Toy>();
        toy.Init(false,.116f,HoldStyle.Side);
        toy.Body.centerOfMass=V(2,27,0);
        return toy;
    }
}
}
