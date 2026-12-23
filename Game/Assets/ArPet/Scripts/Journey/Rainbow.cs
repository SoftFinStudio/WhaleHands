// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using static ArPet.DeskArt;

namespace ArPet {
internal sealed partial class Journey {
    internal Toy endA,endB;
    const int Turns=30, Slices=Turns*28, Tube=6;
    const float CoilRest=.081f,CoilRadius=.031f;
    BoxCollider writingSurface;
    Mesh spring;
    Vector3 sag,bendSpeed,midLast,direction,cross,drawAxis;
    readonly Vector3[] wire=new Vector3[(Slices+1)*Tube],normals=new Vector3[(Slices+1)*Tube];
    readonly Vector2[] helix=new Vector2[Slices+1],section=new Vector2[Tube];
    Material PlayPaint(string hex,int kind=0){
        var mat=Keep(new Material(Resources.Load<Shader>("Journey/Playroom")));
        mat.SetColor("_BaseColor",Dye(hex));mat.SetFloat("_Kind",kind);return mat;
    }
    void BuildToys(){
        BuildSpring();BuildArm();
    }
    void ToyStep(float dt){
        SpringForce(dt);ArmStep(dt);
    }
    void ToyFrame(float dt){
        SpringMesh();ArmVisual();
    }
    void BuildSpring(){
        Toy End(string name,float s){
            var tr=Node(root,name,-161+s*40.5f,34,-133+s*6);
            var c=tr.gameObject.AddComponent<SphereCollider>();c.radius=CoilRadius;
            var t=MakeToy(tr,.039f);
            c.sharedMaterial.bounciness=.09f;c.sharedMaterial.dynamicFriction=.52f;
            t.Body.angularDamping=6;t.Body.linearDamping=1.6f;
            return t;
        }
        bundle=null;support=0;
        endA=End("Pink end",-1);endB=End("Blue end",1);
        drawAxis=direction=(endB.Home-endA.Home).normalized;cross=Vector3.forward;
        sag=bendSpeed=Vector3.zero;midLast=(endA.Home+endB.Home)*.5f;
        spring=new Mesh{name="Rainbow"};spring.MarkDynamic();
        var tris=new int[Slices*Tube*6];
        var colors=new Color32[wire.Length];
        static Vector2 Angle(float f)=>new Vector2(Mathf.Cos(f*Mathf.PI*2),Mathf.Sin(f*Mathf.PI*2));
        for(int k=0;k<Tube;k++)section[k]=Angle((float)k/Tube);
        int id=0;
        for(int i=0;i<=Slices;i++){
            float f=(float)i/Slices;
            helix[i]=Angle(f*Turns);
            float hue=Mathf.Repeat(.94f+.84f*f,1);
            Color32 col=Color.HSVToRGB(hue,.93f,.99f).linear;
            for(int j=0;j<Tube;j++){
                int n=i*Tube+j,next=i*Tube+(j+1)%Tube;
                colors[n]=col;
                if(i==Slices)continue;
                tris[id++]=n;tris[id++]=n+Tube;tris[id++]=next;
                tris[id++]=next;tris[id++]=n+Tube;tris[id++]=next+Tube;
            }
        }
        SpringMesh();spring.colors32=colors;spring.triangles=tris;
        Part(root,spring,PlayPaint("FFFFFF",4));
    }
    void RecoverSpring(Vector3 p){
        if(endA.Owner!=null||endB.Owner!=null||endA.AirTime>0||endB.AirTime>0)return;
        if(p.y>-.095f&&Mathf.Abs(p.x)<.48f&&p.z>-.305f&&p.z<.29f)return;
        endA.HomeNow();endB.HomeNow();
        sag=bendSpeed=Vector3.zero;
        midLast=(endA.Home+endB.Home)*.5f;
        cross=Vector3.forward;drawAxis=direction=(endB.Home-endA.Home).normalized;
    }
    internal bool IsCoil(Toy t)=>Page==0&&t!=null&&(t==endA||t==endB);
    // Match the same centreline and local planes used by SpringMesh.
    // At rest each handle can carry its half of the tightly packed turns.
    // Once lifted, only the last few turns of the free end can be claimed.
    Toy bundle;
    Vector3 bundleOffset;
    float support;
    Toy Opposite(Toy t)=>t==endA?endB:endA;
    internal bool Packed(Toy t)=>IsCoil(t)&&Opposite(t).Owner==null&&
        (endA.Body.position-endB.Body.position).sqrMagnitude<.112f*.112f;

    internal bool CoilTouch(Toy t,Vector3 p,bool wrap,out Vector3 contact,out float gap,bool rolling=false,bool pad=false){
        Vector3 a=t.Body.position,d=Opposite(t).Body.position-a;
        bool second=Opposite(t).Owner!=null;
        float reach=second?(pad?.014f:.010f):rolling?.022f:wrap?.016f:.015f;
        contact=a;gap=float.PositiveInfinity;
        // Match the coloured end band along the axis, without inflating
        // the grab distance outside its rim or stealing the middle.
        if(second&&Vector3.Dot(p-a,d)>.36f*d.sqrMagnitude)return false;
        int turns=Packed(t)?Turns/2:second?Mathf.Clamp(Mathf.FloorToInt(.046f*Turns/Mathf.Max(.001f,d.magnitude)),2,7):2;
        float best=float.PositiveInfinity;
        for(int k=0;k<=turns;k++){
            float u=k/(float)Turns;
            Vector3 delta=p-(a+u*d+4*u*(1-u)*sag);
            Vector3 axis=d+4*(1-2*u)*sag;
            float len2=axis.sqrMagnitude;
            if(len2<.000001f)continue;
            float along=Vector3.Dot(axis,delta);
            if(along*along>=len2*reach*reach)continue;
            Vector3 radius=delta-axis*(along/len2);
            if(radius.sqrMagnitude<.00016f)continue;
            Vector3 error=delta-.03025f*radius.normalized;
            if(error.sqrMagnitude<best){best=error.sqrMagnitude;contact=p-error;}
        }
        gap=Mathf.Sqrt(best);
        return gap<reach;
    }

    internal bool InHands=>endA.Owner!=null||endB.Owner!=null;
    internal Toy FreeEnd=>endA.Owner!=null?(endB.Owner==null?endB:null):endB.Owner!=null?endA:null;
    internal bool AtEnd(Toy t,Vector3 p){
        Vector3 d=Opposite(t).Body.position-t.Body.position;
        float len=d.magnitude;
        if(len<.025f)return false;
        Vector3 delta=p-t.Body.position;
        float along=Vector3.Dot(delta,d)/len;
        return along>=-.014f&&along<Mathf.Min(.052f,.35f*len)&&
               delta.sqrMagnitude-along*along<=.041f*.041f;
    }
    // A hand may grasp across the mouth of a hanging coil. Check actual
    // opposed fingertips, not the grip centre inside the collision sphere.
    internal bool StraddlesEnd(Toy t,Vector3[] pts,Grasp kind){
        Vector3 a=t.Body.position,d=Opposite(t).Body.position-a;
        if(!CoilTouch(t,pts[4],true,out _,out _,false,true))return false;
        int first=kind==Grasp.Middle?12:8;
        int last=kind==Grasp.Wrap?20:kind==Grasp.Tripod?12:first;
        for(int j=first;j<=last;j+=4){
            if(Vector3.ProjectOnPlane(pts[4]-pts[j],d).sqrMagnitude<.039f*.039f)continue;
            if(CoilTouch(t,pts[j],true,out _,out _,false,true))return true;
        }
        return false;
    }

    // A palm enclosing the whole coil puts the grip centre in empty
    // space. Require opposed contact on the actual turns, never the bore.
    internal bool AroundTurns(Vector3[] pts,Vector3 p,out Pickup site){
        site=default;
        if(endA.Owner!=null||endB.Owner!=null||!Packed(endA))return false;
        Vector3 a=endA.Body.position,b=endB.Body.position;
        if(((a+b)*.5f-p).sqrMagnitude>.072f*.072f)return false;
        Vector3 axis=(b-a).normalized,thumb=pts[4];
        if(!OnTurns(thumb))return false;
        for(int i=8;i<=20;i+=4){
            if(Vector3.ProjectOnPlane(pts[i]-thumb,axis).sqrMagnitude<.045f*.045f||!OnTurns(pts[i]))continue;
            var nearest=(a-p).sqrMagnitude<(b-p).sqrMagnitude?endA:endB;
            site=new Pickup{Toy=nearest,Point=p,Touch=p,Wrap=true};
            return true;
        }
        return false;
    }
    bool OnTurns(Vector3 pad)=>
        CoilTouch(endA,pad,false,out _,out float da)&&da<.012f||
        CoilTouch(endB,pad,false,out _,out float db)&&db<.012f;

    // A centre pinch carries the bundle, leaving a little flex. A pinch
    // near an end lets the other end hang freely, as before.
    // Carry the radial offset around the changing tangent in the body's
    // frame. Holding a fixed point on the spherical collider loses the wire
    // as soon as gravity tips the free end down.
    internal struct TurnGrip {
        internal Vector3 axis,radius;
        internal float portion;
        internal bool Active=>radius.sqrMagnitude>.0001f;
    }
    internal TurnGrip TakeTurns(Toy t,Vector3 contact){
        bundle=null;support=0;
        var body=t.Body;
        Vector3 d=Opposite(t).Body.position-body.position;
        if(d.sqrMagnitude<.0001f)return default;
        bool packed=Packed(t);
        float u=Mathf.Clamp(Vector3.Dot(contact-body.position,d)/d.sqrMagnitude,0,packed?.5f:2f/Turns);
        Quaternion inv=Quaternion.Inverse(body.rotation);
        if(packed){
            support=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.12f,.40f,u));
            if(support>0){
                bundle=t;bundleOffset=inv*d;
            }
        }
        var axis=(d+4*(1-2*u)*sag).normalized;
        var radial=Vector3.ProjectOnPlane(contact-body.position-u*d-4*u*(1-u)*sag,axis);
        if(radial.sqrMagnitude<.00016f||axis.sqrMagnitude<.5f)return default;
        return new TurnGrip{portion=u,axis=inv*axis,radius=inv*(.03025f*radial.normalized)};
    }
    internal Vector3 FollowTurn(Toy t,ref TurnGrip grip,float dt){
        var other=Opposite(t);
        // During a two-hand stretch transfer the load to the end turns.
        if(other.Owner!=null)grip.portion=Mathf.MoveTowards(grip.portion,0,dt*3);
        float u=grip.portion;
        var inv=Quaternion.Inverse(t.Body.rotation);
        var d=other.Body.position-t.Body.position;
        var axis=inv*(d+4*(1-2*u)*sag).normalized;
        if(axis.sqrMagnitude>.5f){
            grip.radius=Quaternion.FromToRotation(grip.axis,axis)*grip.radius;
            grip.axis=axis;
        }
        return inv*(u*d+4*u*(1-u)*sag)+grip.radius;
    }
    float CarryBundle(float dt){
        if(!bundle||bundle.Owner==null||Opposite(bundle).Owner!=null){bundle=null;return 0;}
        var held=bundle.Body;var free=Opposite(bundle).Body;
        var arm=held.rotation*bundleOffset;
        Vector3 offset=held.position+arm-free.position;
        var target=held.GetPointVelocity(held.position+arm)+Vector3.ClampMagnitude(offset*36f,1.45f);
        var acceleration=Vector3.ClampMagnitude((target-free.linearVelocity)*Mathf.Min(68f,1f/dt)-Physics.gravity,65f);
        free.AddForce(acceleration*support,ForceMode.Acceleration);
        return support;
    }
    // Two spheres let the ends bend independently, but they also roll
    // lengthwise and coast even with large material friction. On the desk
    // only rotation around the horizontal coil axis represents real rolling.
    bool RestsOnWood(Rigidbody body){
        var p=body.position;
        var offset=p-writingSurface.ClosestPoint(p);
        return offset.y>0&&offset.sqrMagnitude<=(CoilRadius+.00045f)*(CoilRadius+.00045f)
            &&Mathf.Abs(body.linearVelocity.y)<.10f;
    }
    static float ResistRoll(Rigidbody body,Vector3 axis,float loss){
        if(body.IsSleeping())return 0;
        var v=body.linearVelocity;
        var spin=body.angularVelocity;
        // Shed speed and its matching spin together, without reversing at
        // zero or affecting the vertical bounce. PhysX still handles slip.
        var flat=new Vector3(v.x,0,v.z);
        var horizontalSpin=new Vector3(spin.x,0,spin.z);
        if(axis!=Vector3.zero)horizontalSpin=Vector3.Dot(axis,spin)*axis;
        horizontalSpin=Vector3.MoveTowards(horizontalSpin,Vector3.zero,loss/CoilRadius);
        body.linearVelocity=Vector3.MoveTowards(flat,Vector3.zero,loss)+v.y*Vector3.up;
        body.angularVelocity=horizontalSpin+spin.y*Vector3.up;
        return Vector3.Dot(axis,horizontalSpin);
    }
    const float RollingLoss=.12f;
    bool DeskResistance(Rigidbody a,Rigidbody b,float dt){
        if(InHands)return false;
        bool left=RestsOnWood(a),right=RestsOnWood(b);
        if(!left&&!right)return false;
        var axis=left&&right?new Vector3(direction.x,0,direction.z).normalized:Vector3.zero;
        float loss=RollingLoss*Mathf.Abs(Physics.gravity.y)*dt;
        float spinA=left?ResistRoll(a,axis,loss):0;
        float spinB=right?ResistRoll(b,axis,loss):0;
        // Advance the helix seam with the rolling body. This rotation is
        // independent of the frame transport used for airborne bending.
        float spin=(spinA+spinB)*.5f;
        if(Mathf.Abs(spin)>.001f)cross=Quaternion.AngleAxis(spin*dt*Mathf.Rad2Deg,drawAxis)*cross;
        return left&&right;
    }
    // Only the free end feels the return force when held.
    void SpringForce(float dt){
        var a=endA.Body;var b=endB.Body;
        Vector3 d=b.position-a.position;
        float len=d.magnitude;
        if(len>.002f)direction=d/len;
        bool resting=DeskResistance(a,b,dt);
        float lengthSpeed=Vector3.Dot(b.linearVelocity-a.linearVelocity,direction);
        float tension=Mathf.Clamp((len-CoilRest)*6.15f+lengthSpeed*.335f,-1.1f,2.5f);
        // At rest the desk supports small residual tension. Otherwise a
        // fresh internal impulse each tick makes the two supports creep.
        // The bodies stay dynamic, so another touch moves them immediately.
        if(resting&&Mathf.Abs(lengthSpeed)<.012f&&
           Mathf.Abs(tension)<RollingLoss*a.mass*Mathf.Abs(Physics.gravity.y))tension=0;
        Vector3 force=direction*tension;
        if((endA.Owner==null)!=(endB.Owner==null)){
            // Dampen sideways velocity on the free mass, leaving gravity
            // and the axial spring to provide the bounce.
            var free=endA.Owner==null?a:b;
            var sideways=Vector3.ProjectOnPlane(free.linearVelocity,direction);
            free.AddForce(-3.25f*sideways,ForceMode.Acceleration);
        }
        if(tension!=0){
            if(endA.Owner==null)a.AddForce(force);
            if(endB.Owner==null)b.AddForce(-force);
        }
        float carried=CarryBundle(dt);
        Vector3 mid=(a.position+b.position)*.5f;
        var inertia=Vector3.ClampMagnitude((midLast-mid)/dt,.8f);midLast=mid;
        float droop=.010f+.074f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.085f,.33f,len));
        var target=Vector3.ProjectOnPlane(Vector3.down*droop+inertia*.057f,direction);
        if(endA.Owner==null&&endB.Owner==null)target*=.3f;
        target*=1-.94f*carried;
        bendSpeed+=((target-sag)*148-9.5f*bendSpeed)*dt;
        // A bend parallel to a suddenly reversed axis can make a tangent
        // vanish and the coils turn inside out. Bound the curvature by the
        // tube radius and keep the bend orthogonal to the current chord.
        bendSpeed=Vector3.ProjectOnPlane(bendSpeed,direction);
        float limit=Mathf.Min(.095f,len*len/(10f*.03025f));
        sag=Vector3.ClampMagnitude(Vector3.ProjectOnPlane(sag+dt*bendSpeed,direction),limit);
        if(sag.y<0)sag*=Mathf.Clamp01((mid.y-.031f)/-sag.y);
    }
    internal Vector3 EndVertex=>root.position+wire[Slices*Tube];
    internal float DistanceToWire(Vector3 pos){
        float best=float.PositiveInfinity;
        for(int i=0;i<wire.Length;i+=Tube)
            best=Mathf.Min(best,(root.position+wire[i]-pos).sqrMagnitude);
        return Mathf.Sqrt(best);
    }
    void SpringMesh(){
        var a=endA.transform.localPosition;var b=endB.transform.localPosition;
        var d=b-a;
        // Transport a consistent radial frame as the coil goes vertical.
        Vector3 tangent=(d+4*sag).normalized;
        if(tangent.sqrMagnitude<.5f)tangent=direction;
        // Transport the seam from the previous rendered end plane, not
        // the physics step's chord. The latter can lag the render pose.
        cross=(Quaternion.FromToRotation(drawAxis,tangent)*cross).normalized;
        drawAxis=tangent;
        Vector3 radial=cross;
        for(int i=0;i<=Slices;i++){
            float f=i/(float)Slices;
            var spine=a+d*f+4*f*(1-f)*sag;
            Vector3 axis=d+4*(1-2*f)*sag;
            if(axis.sqrMagnitude>.00001f)tangent=axis.normalized;
            radial=Vector3.ProjectOnPlane(radial,tangent).normalized;
            Vector3 other=Vector3.Cross(tangent,radial);
            Vector3 radius=radial*helix[i].x+other*helix[i].y;
            var center=spine+radius*.03025f;
            for(int j=0;j<Tube;j++){
                int k=i*Tube+j;
                var n=radius*section[j].x+tangent*section[j].y;
                var p=center+n*(i<28||i>Slices-28?.00165f:.00124f);
                p.y=Mathf.Max(.00025f,p.y);
                wire[k]=p;normals[k]=n;
            }
        }
        spring.vertices=wire;spring.normals=normals;spring.RecalculateBounds();
    }
}
}
