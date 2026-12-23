// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using static ArPet.DeskArt;
namespace ArPet {
internal sealed partial class Journey {
    internal Toy armToy;
    const int ArmLinks=9;
    const float Folded=59.5f,Travel=210f;
    static float Reach(float f)=>46.5f+Folded+Travel*f;
    internal Transform button,mitten;
    readonly Transform[,] scissors=new Transform[ArmLinks,2];
    readonly Transform[] hubs=new Transform[ArmLinks];
    float extend,playTime,chill,strokeLimit;
    Vector3 lastTip;
    // The thumb and outer knuckles reach about 21 mm from the axis.
    const float FistRadius=.0215f;
    readonly RaycastHit[] sweepHits=new RaycastHit[48];
    readonly Collider[] tipOverlaps=new Collider[48];
    internal int contactsMade {get;private set;}
    internal Collider LastImpact {get;private set;}
    Vector3 Tip(float at){
        var body=armToy.Body;
        return body.position+body.rotation*V(-Reach(at)-5,0,6);
    }
    internal bool PopMitten(PlayHand h){
        if(Page!=0||h==null||armToy.Owner!=h||chill>0)return false;
        strokeLimit=1;lastTip=Tip(extend);LastImpact=null;
        pops++;playTime=.46f;chill=.37f;
        DeskSound.PlayClick(1.29f);
        return true;
    }
    internal int pops;
    void BuildArm(){
        extend=playTime=chill=0;pops=contactsMade=0;strokeLimit=1;LastImpact=null;
        var red=PlayPaint("D93417");var scarlet=PlayPaint("ED4320");
        var yellow=PlayPaint("F4C927");var orange=PlayPaint("F46A16");
        var green=PlayPaint("E9E729");var tan=PlayPaint("E89023");
        var toy=Node(root,"伸缩拳头",198,19,-116).Tilt(0,-5);
        var grip=Node(toy,"Hand grip",10,-2,-24).Tilt(0,-12);
        Slab(grip,0,0,0,35,23,75,7,red,4);
        Solid(grip,34,23,73);
        for(int j=0;j<6;j++)Slab(grip,0,11,-24+7*j,27,2.7f,3.5f,1.6f,scarlet);
        Slab(grip,0,0,-35,36,25,9,4,orange,2);
        Slab(toy,0,0,6,63,27,40,10,scarlet,4);
        Slab(toy,0,0,6,64,2,41,10,red);
        Solid(Node(toy,"Frame",0,0,6),62,27,39);
        Slab(toy,-25,0,6,17,29,39,5,red,2);
        button=Disc(toy,4,15,6,13,6,yellow);
        Loop(toy,4,13.6f,6,14.5f,1.1f,tan);
        Loop(button,0,2.89f,0,10,.74f,tan);
        var emblem=Star(button,0,3.3f,0,9,red).Tilt(90);
        emblem.localScale=new Vector3(1,1,.36f);
        for(int s=-1;s<=1;s+=2){
            Slab(toy,-10,0,26.2f*s,25,9,1,1,red);
            for(int j=0;j<3;j++)Slab(toy,-16+j*6,0,27*s,3,8,1.35f,.65f,yellow).Tilt(0,0,-25);
            for(int j=0;j<6;j++)Slab(grip,s*17,0,-23+j*7,2,15,3,1,scarlet);
            for(int j=0;j<4;j++)Disc(toy,-29+j*7,s*14,18,1.65f,1.6f,orange);
        }
        Slab(toy,-10,0,-18,10,17,12,4,yellow,3).Tilt(0,-12);
        Slab(toy,-12,0,-25,8,15,8,3,tan,2);
        for(int s=-1;s<=1;s+=2)Disc(toy,23,13.5f,6+12*s,2.3f,1.1f,red);
        var joint=Node(toy,"Accordion",0,0,6);
        for(int i=0;i<ArmLinks;i++){
            for(int j=0;j<2;j++)
                scissors[i,j]=Slab(joint,0,0,0,36,2.9f,3.2f,1.5f,j==0?green:yellow);
            hubs[i]=Disc(joint,0,4,0,2.5f,3,orange);
            Disc(hubs[i],0,1.4f,0,1.42f,.65f,tan);
        }
        mitten=Node(joint,"Soft vinyl hand");
        Disc(mitten,13,0,0,15,10,scarlet).Tilt(0,0,90);
        Disc(mitten,10,0,0,15.7f,4,yellow).Tilt(0,0,90);
        Slab(mitten,-1,0,0,32,29,37,11,orange,8);
        for(int k=0;k<4;k++){
            float z=14.7f-9.5f*k;
            Ell(mitten,-13,1,z,22,29-(k==3?5:0),12,orange).Tilt(0,0,-9);
            Ell(mitten,-12,8,z,18,15,11,orange);
        }
        Ell(mitten,-2,10,-13,28,16,15,orange).Tilt(0,25,8);
        // The rigid contact spans the folded toy. Extension is a soft sweep
        // so a moving pad can never become trapped between the links.
        Solid(Node(toy,"Folded", -60,0,6),62,19,25);
        var pad=toy.gameObject.AddComponent<SphereCollider>();pad.center=V(-105,0,6);pad.radius=.017f;
        armToy=MakeToy(toy,.083f,HoldStyle.Mitten);armToy.Cols[0].sharedMaterial.bounciness=.045f;
        ArmBallast();
        ArmVisual();
    }
    void ArmBallast(){
        // A low centre of gravity keeps the wide top button accessible.
        armToy.Body.centerOfMass=V(-30,-6,0);
    }
    bool CanStrike(Collider c){
        if(c.isTrigger)return IsChime(c);
        var rb=c.attachedRigidbody;
        if(!rb)return c.transform.IsChildOf(root);
        if(rb==armToy.Body)return false;
        return rb.TryGetComponent<Toy>(out _);
    }
    // Sweep the soft end between physics samples. The first obstacle
    // absorbs this stroke; neither the scissor links nor the return hit.
    bool SweepTip(Vector3 start,Vector3 end,out Collider first,out Vector3 spot,out float fraction){
        first=null;spot=default;fraction=1;
        var move=end-start;
        float distance=move.magnitude;
        if(distance<.000001f)return false;
        var dir=move/distance;
        // SphereCast omits colliders already touching the start sphere.
        int n=Physics.OverlapSphereNonAlloc(start,FistRadius,tipOverlaps,1,QueryTriggerInteraction.Collide);
        float best=float.PositiveInfinity;
        for(int i=0;i<n;i++){
            var c=tipOverlaps[i];
            if(!CanStrike(c))continue;
            var p=c.ClosestPoint(start);
            var offset=p-start;
            if(Vector3.Dot(offset,dir)<.0002f&&offset.sqrMagnitude>.0000001f)continue;
            if(offset.sqrMagnitude>=best)continue;
            first=c;spot=p;best=offset.sqrMagnitude;
        }
        if(first){fraction=0;return true;}
        n=Physics.SphereCastNonAlloc(start,FistRadius,dir,sweepHits,distance,1,QueryTriggerInteraction.Collide);
        for(int i=0;i<n;i++){
            var hit=sweepHits[i];
            if(hit.distance>=best||!CanStrike(hit.collider))continue;
            first=hit.collider;best=hit.distance;spot=hit.point;
        }
        if(!first)return false;
        fraction=Mathf.Clamp01(best/distance);
        return true;
    }
    void PushAt(Collider c,Vector3 at,Vector3 axis){
        contactsMade++;LastImpact=c;
        if(IsChime(c)){StrikeChime(axis,at,c);return;}
        if(c==guard){NudgeFan(axis,at);return;}
        var body=c.attachedRigidbody;
        if(body&&!body.isKinematic&&body.GetComponent<Toy>().Owner==null){
            // Use the point on the hit collider so an off-centre tap tips
            // a standing book. Cap speed for the loose pencil and light rings.
            float speed=Mathf.Clamp(.098f/body.mass,.32f,.91f);
            if(body==endA.Body||body==endB.Body)speed=.54f;
            var push=axis*speed+Vector3.up*(.072f*Mathf.Max(0,axis.z+.28f));
            body.AddForceAtPosition(push,at,ForceMode.VelocityChange);
        }
        DeskSound.PlayClick(body!=null ? .85f : .72f);
    }
    void ArmStep(float dt){
        chill-=dt;
        float old=extend;
        playTime=Mathf.Max(0,playTime-dt);
        float t=.46f-playTime;
        extend=strokeLimit*(t<.14f?Mathf.SmoothStep(0,1,t/.14f):1-Mathf.SmoothStep(0,1,(t-.18f)/.28f));
        if(extend<=old)return;
        Vector3 tip=Tip(extend);
        if(SweepTip(lastTip,tip,out var c,out var p,out var fraction)){
            var axis=armToy.Body.rotation*Vector3.left;
            strokeLimit=extend=Mathf.Lerp(old,extend,fraction);
            playTime=.28f;
            PushAt(c,p,axis);
        }
        lastTip=tip;
    }
    void ArmVisual(){
        float segment=(Folded+Travel*extend)/ArmLinks;
        float alpha=Mathf.Acos(segment/33f)*Mathf.Rad2Deg;
        for(int i=0;i<ArmLinks;i++){
            float mid=-27-segment*(i+.5f);
            hubs[i].localPosition=V(mid,4,0);
            for(int j=0;j<2;j++){
                var link=scissors[i,j];link.localPosition=V(mid,j==0?-1.65f:1.65f,0);
                link.localRotation=Quaternion.Euler(0,j==0?alpha:-alpha,0);
            }
        }
        mitten.localPosition=V(-Reach(extend),0,0);
        button.localPosition=V(4,15-3*extend,6);
    }
}
}
