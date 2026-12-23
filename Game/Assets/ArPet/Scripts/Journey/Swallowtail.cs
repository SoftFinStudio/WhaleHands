// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using static ArPet.DeskArt;

namespace ArPet {
internal sealed partial class Journey {
    enum Flight { Forage, SampleFlower, Inspect, Descend, Landed, Flee }
    Flight flight;
    internal Vector3 ButterflyPosition=>fly.position;
    internal Vector3 ButterflyForward=>fly.forward;
    internal bool ButterflyLanded=>flight==Flight.Landed;
    internal bool ButterflyStartled=>flight==Flight.Flee;
    internal bool ButterflyInspecting=>flight==Flight.Inspect||flight==Flight.Descend;
    float flightBeat,folded,flightClock,wary;
    Vector3 flightVelocity,destination,landingSite;
    int blossomTarget,route,visitor;
    // Filter only the butterfly's estimate of stillness. Contact pads and
    // interaction poses stay on the normal, low-latency hand path.
    struct PerchWatch {
        internal Vector3 centre,anchor,contact,velocity;
        internal float quiet,absent,fast;
        // Only the startle decision uses this filter. A hand can travel
        // any distance slowly. A single bad camera packet must not launch it.
        internal bool MovingFast(Vector3 tip,float dt){
            const float liftSpeed=.32f,confirm=.040f;
            if(absent>0){
                centre=tip;velocity=Vector3.zero;fast=0;
            }
            float a=1-Mathf.Exp(-dt/.042f);
            Vector3 prior=centre;
            centre=Vector3.Lerp(prior,tip,a);
            velocity=Vector3.Lerp(velocity,(centre-prior)/dt,a);
            fast=velocity.sqrMagnitude>liftSpeed*liftSpeed?fast+Mathf.Min(dt,.033f):0;
            return fast>=confirm;
        }
        internal bool active;
    }
    readonly PerchWatch[] watch=new PerchWatch[2];
    const float InviteAfter=1.2f,PoseGrace=.18f;
    // +Z points to the antennae. Each leg has four rings from hip to toe.
    const int RingPoints=6,LegStride=4*RingPoints;
    readonly Vector3[] toeSites=new Vector3[6];
    readonly Vector3[] jointRest=new Vector3[6*4];
    Mesh legMesh;
    Vector3[] restLegs,posedLegs;
    Vector3 perchCentre,perchNormal;
    Quaternion perchRotation;
    float planted;
    internal int FootHits{get;private set;}
    internal Vector3 Toe(int leg){
        int start=leg*LegStride+3*RingPoints;
        Vector3 centre=Vector3.zero;
        for(int k=0;k<RingPoints;k++)centre+=posedLegs[start+k];
        return fly.TransformPoint(centre/RingPoints);
    }
    void BuildButterflyLegs(){
        legMesh=Object.Instantiate(botanicalParts["MothLegs"]);
        legMesh.name="Swallowtail feet";legMesh.MarkDynamic();
        restLegs=legMesh.vertices;posedLegs=new Vector3[restLegs.Length];
        for(int i=0;i<jointRest.Length;i++){
            Vector3 centre=Vector3.zero;
            for(int k=0;k<RingPoints;k++){
                int j=i*RingPoints+k;
                restLegs[j]-=fly.localPosition;
                centre+=restLegs[j];
            }
            jointRest[i]=centre/RingPoints;
        }
        System.Array.Copy(restLegs,posedLegs,restLegs.Length);
        legMesh.vertices=posedLegs;
        // The source mesh was in bench space. Keep both poses inside the
        // culling volume after moving the vertices into butterfly space.
        legMesh.bounds=new Bounds(Vector3.zero,Vector3.one*.045f);
        Part(fly,legMesh,gardenPaint);
        planted=0;FootHits=0;
    }
    void FitPerch(PlayHand hand){
        var tip=hand.Pad(1);
        var end=hand.Pad(10);
        var rootward=(hand.Pad(6)-tip).normalized;
        // Locate the last phalanx, not the empty space beyond the nail.
        var axis=(end-tip).normalized;
        if(axis.sqrMagnitude<.5f)axis=rootward;
        var up=Vector3.ProjectOnPlane(Vector3.up,axis);
        if(up.sqrMagnitude<.035f){
            up=Vector3.ProjectOnPlane(perchNormal,axis);
            if(up.sqrMagnitude<.01f)up=Vector3.ProjectOnPlane(Vector3.back,axis);
        }
        perchNormal=up.normalized;
        var across=Vector3.Cross(perchNormal,axis).normalized;
        var centre=tip+axis*.011f;
        Vector3 sum=Vector3.zero;FootHits=0;
        for(int leg=0;leg<6;leg++){
            int pair=leg%3;
            float side=(leg<3?-1:1)*(pair==1?.0038f:.0031f);
            var site=centre+axis*((1-pair)*.0047f)+across*side;
            toeSites[leg]=site+perchNormal*Mathf.Sqrt(.007f*.007f-side*side);
            sum+=toeSites[leg];
        }
        perchCentre=sum/6+perchNormal*.0072f;
        var facing=Vector3.RotateTowards(axis,rootward,12*Mathf.Deg2Rad,0);
        perchRotation=Quaternion.LookRotation(facing,perchNormal);
    }
    void PlantFeet(float dt){
        if(!ButterflyLanded&&planted==0)return;
        planted=Mathf.MoveTowards(planted,ButterflyLanded?1:0,dt*14);
        for(int leg=0;leg<6;leg++){
            int b=leg*4;
            var foot=fly.InverseTransformPoint(toeSites[leg]);
            var knee=Vector3.Lerp(jointRest[b],foot,.43f)+V(leg<3?-1.9f:1.9f,1.35f,0);
            var ankle=foot+V(leg<3?.42f:-.42f,1.05f,leg%3==0?-.6f:.55f);
            for(int j=1;j<4;j++){
                var joint=j==1?knee:j==2?ankle:foot;
                var delta=Vector3.ClampMagnitude(joint-jointRest[b+j],.013f)*planted;
                for(int k=0;k<RingPoints;k++){
                    int index=(b+j)*RingPoints+k;
                    posedLegs[index]=ButterflyLanded?restLegs[index]+delta:
                        Vector3.Lerp(restLegs[index],posedLegs[index],planted);
                }
            }
        }
        legMesh.vertices=posedLegs;legMesh.RecalculateNormals();
    }
    readonly System.Random flutterPath=new System.Random(8943);
    float Vary(float min,float max)=>Mathf.Lerp(min,max,(float)flutterPath.NextDouble());
    Vector3 Nectar(){
        // Follow the upper fold of a moving outer petal, including stem sway.
        return rays[blossomTarget,0].TransformPoint(V(7,19,-26))+V(0,6,0);
    }
    void VisitFlower(){
        flight=Flight.Forage;
        // Alternate short glides at the casement with visits to actual flowers.
        route++;
        if(route%3==0){
            blossomTarget=-1;
            destination=root.position+V(Vary(112,202),Vary(182,251),Vary(106,185));
        }else{
            blossomTarget=route%3==1?1:route%2==0?0:2;
            if(irisAge[blossomTarget]<.80f)blossomTarget=1;
            destination=Nectar()+V(Vary(-19,18),32,-19);
        }
        flightClock=Vary(1.2f,1.85f);
    }
    void Escape(Vector3 threat){
        visitor=-1;flight=Flight.Flee;wary=Vary(3.1f,4.6f);flightClock=.84f;
        float side=fly.position.x>threat.x?1:-1;
        var p=fly.localPosition+V(side*92,85,79);
        destination=root.position+new Vector3(Mathf.Clamp(p.x,-.111f,.221f),Mathf.Clamp(p.y,.19f,.275f),Mathf.Min(.196f,p.z));
        flightVelocity+=Vector3.ClampMagnitude(destination-fly.position,.12f)*1.2f;
        watch[0]=watch[1]=default;
    }
    // In a pointing pose the thumb often rests against the folded middle
    // finger. That counts as a grip for picking up a prop, not a closed index.
    static bool OffersIndex(PlayHand h,bool continuing){
        var wrist=h.Wrist;
        float span=Vector3.Distance(wrist,h.Pad(7)); // wrist to middle knuckle
        if(!(span>.052f&&span<.135f))return false;
        var tip=h.Pad(1);
        float index=Vector3.Distance(tip,wrist)/span;
        float margin=continuing?.065f:0;
        if(index<1.50f-margin||Vector3.Distance(tip,h.Pad(6))<(.59f-margin)*span||
           Vector3.Distance(tip,h.Pad(0))<.40f*span)return false;
        // Shorter fingers have a smaller natural reach even in a flat hand.
        for(int j=2;j<=4;j++){
            float reach=Vector3.Distance(wrist,h.Pad(j))/span;
            float limit=j==2?1.51f:j==3?1.44f:1.29f;
            if(reach>limit+margin||index-reach<.17f-margin)return false;
        }
        return true;
    }
    void ObserveHands(float dt){
        int candidate=-1;float nearest=float.PositiveInfinity;
        for(int i=0;i<Hands.Length;i++){
            var hand=Hands[i];
            ref var w=ref watch[i];
            bool visiting=i==visitor;
            var tip=hand.Pad(1);
            var local=tip-root.position;
            // A waiting finger in front of the flowers is visible from the
            // window as well. Don't make the player chase a moving insect.
            bool inReach=local.y>.055f&&local.y<.345f&&
                new Vector2(local.x-.024f,local.z+.012f).sqrMagnitude<.244f*.244f;
            bool offer=hand.Present&&hand.Held==null&&(visiting||inReach)&&OffersIndex(hand,w.active);
            if(!visiting&&hand.Present&&flight!=Flight.Flee){
                for(int j=0;j<5;j++){
                    var p=hand.Pad(j);
                    // Distinguish the insect passing an already still finger
                    // from a finger actually poking it.
                    if(j==1&&offer&&w.quiet>.25f&&Vector3.Distance(p,w.centre)<.018f)continue;
                    if((p-fly.position).sqrMagnitude<.029f*.029f){Escape(p);return;}
                }
            }
            if(!offer||(!visiting&&wary>0)){
                w.absent+=dt;
                if(w.absent>=PoseGrace||hand.Held!=null){
                    w=default;
                    if(visiting){Escape(landingSite);return;}
                }
                continue;
            }
            if(visiting&&ButterflyLanded){
                if(w.MovingFast(tip,dt)){Escape(tip);return;}
                w.absent=0;
                // Fit every frame even if the hand has moved beyond the
                // original invitation area. Keep the feet on the live skin.
                landingSite=w.contact=tip;
                FitPerch(hand);
                continue;
            }
            w.absent=0;
            if(!w.active){
                w.active=true;w.anchor=w.centre=w.contact=tip;
            }
            w.centre=Vector3.Lerp(w.centre,tip,1-Mathf.Exp(-dt*15));
            // Only require the original still spot until touchdown.
            if(Vector3.Distance(w.centre,w.anchor)>(visiting?.025f:.021f)){
                if(visiting){Escape(tip);return;}
                w.quiet=0;w.anchor=w.centre;
            }
            if(Vector3.Distance(tip,w.centre)>.020f)continue;
            w.contact=tip;
            w.quiet+=dt;
            if(visiting){
                landingSite=w.centre;
                FitPerch(hand);
                continue;
            }
            if(visitor>=0||w.quiet<InviteAfter||!OffersIndex(hand,false))continue;
            float distance=(fly.position-w.centre).sqrMagnitude;
            if(distance<nearest){nearest=distance;candidate=i;}
        }
        if(candidate<0)return;
        visitor=candidate;landingSite=watch[visitor].centre;
        watch[visitor].anchor=landingSite;
        perchNormal=Vector3.zero;
        FitPerch(Hands[visitor]);
        flight=Flight.Inspect;flightClock=Vary(.86f,1.21f);
    }
    void FollowButterfly(float dt){
        if(dt<=0){
            flightBeat=folded=wary=0;visitor=-1;route=0;
            watch[0]=watch[1]=default;
            flightVelocity=Vector3.zero;VisitFlower();return;
        }
        float t=elapsed;
        flightClock-=dt;wary=Mathf.Max(0,wary-dt);
        ObserveHands(dt);
        Vector3 goal=destination;
        float speed=.146f,response=4,settle=0;
        switch(flight){
            case Flight.Forage:
                goal+=V(13*Mathf.Sin(t*4.3f),9*Mathf.Cos(t*5.9f),8*Mathf.Sin(t*3.2f));
                if(flightClock<=0){
                    if(blossomTarget<0)VisitFlower();
                    else {flight=Flight.SampleFlower;flightClock=Vary(2.6f,4.8f);}
                }
                break;
            case Flight.SampleFlower:
                goal=Nectar()+V(1.2f*Mathf.Sin(t*2),1.1f*Mathf.Sin(t*3),0);
                speed=.088f;response=6;
                settle=1-Mathf.InverseLerp(.004f,.023f,Vector3.Distance(fly.position,goal));
                if(flightClock<=0)VisitFlower();
                break;
            case Flight.Inspect:
                goal=landingSite+V((visitor==0?1:-1)*(26+13*Mathf.Sin(t*4.1f)),49+7*Mathf.Cos(t*6),12+16*Mathf.Sin(t*3.6f));
                speed=.184f;response=5;
                if(flightClock<=0&&(fly.position-goal).sqrMagnitude<.055f*.055f){
                    flight=Flight.Descend;flightClock=.74f;
                }
                break;
            case Flight.Descend:
            case Flight.Landed:
                goal=perchCentre+(landingSite-watch[visitor].contact);
                float distance=Vector3.Distance(fly.position,goal);
                // After the descent let the legs reach a gently swaying pad
                // even if the fingertip never crosses the centre of the arc.
                if((distance<.006f||flightClock<=0&&distance<.017f)&&watch[visitor].absent==0)
                    flight=Flight.Landed;
                response=7;speed=.106f;
                settle=ButterflyLanded?1:1-Mathf.InverseLerp(.006f,.026f,distance);
                break;
            case Flight.Flee:
                speed=.39f;response=8;
                if(flightClock<=0)VisitFlower();
                break;
        }
        folded=Mathf.MoveTowards(folded,settle,dt*(settle>folded?3.5f:9));
        var target=Vector3.ClampMagnitude((goal-fly.position)*response,speed);
        flightVelocity=Vector3.Lerp(flightVelocity,target,1-Mathf.Exp(-dt*(flight==Flight.Flee?16:9)));
        if(ButterflyLanded){
            // Once its feet touch down they ride the actual pad, not the
            // filtered flight target. Ease the final few millimetres only.
            flightVelocity=Vector3.zero;
            fly.position=Vector3.Lerp(fly.position,perchCentre,folded*folded);
        }else fly.position+=flightVelocity*dt;
        float bank=Mathf.Clamp(-flightVelocity.x*97,-24,24);
        float yaw=Mathf.Atan2(flightVelocity.x,flightVelocity.z)*Mathf.Rad2Deg;
        float pitch=Mathf.Clamp(-flightVelocity.y*92,-28,19)-6;
        Quaternion body=flight==Flight.Descend||ButterflyLanded?perchRotation:
            Quaternion.Slerp(Quaternion.Euler(pitch,yaw,bank),Quaternion.Euler(-8,34,0),folded);
        fly.rotation=Quaternion.Slerp(fly.rotation,body,1-Mathf.Exp(-dt*(ButterflyLanded?20:9)));
        PlantFeet(dt);
        float glide=flight==Flight.Forage?Mathf.SmoothStep(0,1,Mathf.InverseLerp(.56f,1,Mathf.Sin(t*4.2f))):0;
        float frequency=flight==Flight.Flee?12:Mathf.Lerp(8+Mathf.Cos(t*3),3,glide);
        flightBeat+=dt*frequency*2*Mathf.PI;
        float flap=16+44*Mathf.Sin(flightBeat)*(1-.85f*glide);
        float fold=38+21*Mathf.Sin(t*2.8f)+4*Mathf.Sin(t*6);
        float angle=Mathf.Lerp(flap,fold,folded);
        for(int i=0;i<2;i++)wings[i].localRotation=Quaternion.Euler(0,0,(i==0?-1:1)*angle);
    }
}
}
