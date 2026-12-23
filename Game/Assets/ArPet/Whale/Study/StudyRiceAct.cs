// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;

namespace ArPet.Whale {
 public sealed partial class WhaleStudy {
    static readonly float[] BitesAt={.49f,1.373f,2.314f};
    float ChewStart=>bowlAge-BitesAt[bowlAge<BitesAt[1]?0:bowlAge<BitesAt[2]?1:2];
    int BiteId=>bowlAge<BitesAt[1]?0:bowlAge<BitesAt[2]?1:2;
    float MouthPush=>Ease((ChewStart+.045f)/.207f)*(1-Ease((ChewStart-.32f)/.301f));
    float Swallow=>Ease((bowlAge-2.816f)/.237f)*(1-Ease((bowlAge-3.085f)/.32f));
    float DinnerWeight=>Ease(bowlAge/.39f)*Ease((DinnerTime-bowlAge)/.24f);
    float RiceMeasure=>1-(BiteId+Ease((ChewStart-(BiteId==2?.065f:.122f))/.218f))/3f;
    Vector3 riceTouch;
    float wristGap,lipGap;
    Look RiceLook(){
        if(bowl==BasinState.Meal){
            if(bowlAge<.21f)return Look.Wonder;
            if(bowlAge<.392f)return Look.Soft;
            if(bowlAge>3.189f)return Look.Proud;
            if(bowlAge>3.064f)return Look.Sigh;
            if(bowlAge>2.925f)return Look.Closed;
            float t=ChewStart;
            if(t<.092f)return Look.LeanIn;
            if(t<.298f)return Look.Nibble;
            if(t<.622f)return Look.Chew;
            if(t<.754f)return BiteId==1?Look.Closed:Look.Finish;
            return Look.Wait;
        }
        if(bowl==BasinState.Hand)return inviteRice<.402f?Look.Wait:inviteRice<.71f?Look.Wonder:Look.Soft;
        if(bowl==BasinState.Fitting)return bowlAge<.209f?Look.Wait:Look.Wonder;
        float a=MotionSince(clangAt);
        return a<.113f?Look.Closed:a<.464f?Look.Idle:a<.79f?Look.Wait:a<1.14f?Look.Wonder:Look.Think;
    }
    float hatGaze,hatGazeSpeed;
    void RicePose(float dt){
        if(!RiceWorn||mode!=Mode.Idle)hatGaze=hatGazeSpeed=0;
        if(basin==null||mode!=Mode.Idle)return;
        AfterMealTouch();
        if(bowl==BasinState.Meal){
            float w=DinnerWeight;
            float c=ChewStart;
            float bite=MouthPush;
            float chew=Ease((c-.276f)/.11f)*(1-Ease((c-.665f)/.11f));
            float pulse=chew*Mathf.Sin(24*(c-.29f));
            float side=BiteId==1?-1:1;
            ReadTake("Accept",Ease(bowlAge/.62f));
            BlendTake(.31f*w,.12f*w,.55f*w,0,false,true);
            ReadTake("Bite",Mathf.Clamp01(c/.89f));
            BlendTake(.25f*w,.20f*w,.33f*w,0,side<0,true);
            float nod=(-6.4f-8*bite+3.1f*pulse+12*Swallow)*w;
            float roll=side*(1+2.3f*chew+1.6f*bite)*w;
            rig.head.localRotation*=Quaternion.Euler(nod,1.7f*side*w,roll);
            // Aim at the middle of the rim while swallowing. The authored
            // take can turn to one side when chewing, after she lowers it.
            var look=Vector3.ProjectOnPlane(rig.head.forward,Vector3.up);
            float centre=Vector3.SignedAngle(look,facing*Vector3.forward,Vector3.up);
            rig.head.rotation=Quaternion.AngleAxis(centre*Ease(bite*1.45f)*w,Vector3.up)*rig.head.rotation;
            fringe.localRotation*=Quaternion.Euler(-.66f*nod,0,-.6f*roll);
            rig.chest.localRotation*=Quaternion.Euler((-3.4f*bite+4.1f*Swallow)*w,0,-roll*.36f);
            tail.localRotation*=Quaternion.Euler(0,(12+7*bite)*w*Mathf.Sin(bowlAge*12),0);
            tailTip.localRotation*=Quaternion.Euler(w*(7*pulse+14*Mathf.Sin(bowlAge*12-.46f)),0,0);
            locks.localRotation*=Quaternion.Euler(-2.3f*pulse,0,roll*.6f);
            if(scoops<3&&bowlAge>=BitesAt[scoops]+.151f){
                scoops++;RiceSound("scoop",LipSurface);
            }
            if(scoops==2)grainUntil=global+3;
            Mood(c<.3f?3:c<.66f?4:1);
        }else if(RicePlaying&&bowl==BasinState.Hand){
            float w=Ease((inviteRice-.162f)/.32f);
            ReadTake("Invite",Mathf.Min(.76f,inviteRice/.94f));
            BlendTake(.21f*w,.16f*w,.56f*w);
            tailTip.localRotation*=Quaternion.Euler(17*w*Mathf.Sin(inviteRice*13),0,0);
        }else if(RiceWorn&&MotionSince(clangAt)<1.53f&&reaction==null){
            float t=MotionSince(clangAt);
            float ring=Mathf.Exp(-t*10.3f)*Mathf.Sin(32*t);
            float w=Ease((t-.268f)/.393f)*Ease((1.53f-t)/.434f);
            ReadTake("Shrug",t/1.53f);
            BlendTake(.26f*w,.26f*w,.51f*w);
            rig.head.localRotation*=Quaternion.Euler(-8*ring+5.6f*w,0,4*ring-9*w);
            fringe.localRotation*=Quaternion.Euler(6*ring,0,7*w);
            tailTip.localRotation*=Quaternion.Euler(15*w*Mathf.Sin(t*7),0,0);
            if(t>.40f&&t<.58f&&!askedAboutHat&&!StudyListening){
                askedAboutHat=true;Say("curious",.46f);
            }
        }else if(!RiceWorn)askedAboutHat=false;
        if(RiceWorn)LookUnderRim(dt);
    }
    // From a steep front view let her peek up instead of sliding the bowl
    // away from the bangs. Measure the freshly sampled pose before adding
    // this layer; the bowl and its visitor follow the same final head bone.
    void LookUnderRim(float dt){
        if(!basin.CanTuck||!CanPlay||owner>=0||Occupied||StudyListening||reaction!=null||
           Wiping||TappedHat||nearHand.HasValue||recordDance||danceMix>.001f||kit>=0){
            hatGaze=hatGazeSpeed=0;
            return;
        }
        float goal=0;
        if(interlude==Aside.None&&global>sootheUntil&&roamWait>.6f){
            var v=rig.head.InverseTransformPoint(cam.transform.position)-new Vector3(0,.022f,-.021f);
            float horizontal=Mathf.Max(.001f,Mathf.Sqrt(v.x*v.x+v.z*v.z));
            float elevation=Mathf.Atan2(v.y,horizontal)*Mathf.Rad2Deg;
            float front=Ease((-v.z/horizontal-.30f)/.52f);
            // A lowered idle pose needs more compensation than a neutral
            // chin at the same camera pitch. At desk height the goal is zero.
            goal=Mathf.Clamp((elevation-14f)*.82f,0,22f)*front;
        }
        if(dt>0)hatGaze=Mathf.SmoothDamp(hatGaze,goal,ref hatGazeSpeed,.164f,72f,dt);
        if(hatGaze>.001f)rig.head.localRotation*=Quaternion.Euler(hatGaze,0,0);
    }
    bool askedAboutHat;
    // The sleeve mesh includes the little mitten. Cache its rigid points
    // once in wrist space. No skin readback or runtime mesh replacement.
    readonly Vector3[][] ricePads=new Vector3[2][];
    void PrepareRicePads(){
        for(int side=0;side<2;side++){
            var part=rig.transform.Find(side==0?"Sleeve.L":"Sleeve.R");
            if(!part||!part.TryGetComponent<SkinnedMeshRenderer>(out var arm))continue;
            int index=System.Array.IndexOf(arm.bones,mitts[side]);
            var mesh=arm.sharedMesh;
            if(index<0||!mesh||!mesh.isReadable)continue;
            var w=mesh.boneWeights;
            var v=mesh.vertices;
            var toHand=mesh.bindposes[index];
            var samples=new System.Collections.Generic.List<Vector3>(600);
            for(int i=0;i<v.Length;i++)if(w[i].boneIndex0==index)
                samples.Add(toHand.MultiplyPoint3x4(v[i]));
            ricePads[side]=samples.ToArray();
        }
    }
    // Outer surface at a given height, including the lower bead and the
    // rolled lip. Coordinates here and in Builder.Basin are millimetres.
    static float SteelEdge(float y){
        if(y<21.50f)return 43.62f+(y-21.50f)*.359f;
        if(y<23.66f)return Mathf.Lerp(43.62f,44.82f,(y-21.50f)/2.16f);
        if(y<24.68f)return 44.89f;
        if(y<27.53f)return Mathf.Lerp(44.89f,46.59f,(y-24.68f)/2.85f);
        // The rolled metal itself has radius 1.72 mm. Allow the skin
        // between the hard wrist samples to flex by another 0.12 mm in
        // dish space, including poses between the original 60 Hz frames.
        const float supportedRadius=1.72f+.12f;
        float h=y-29.28f;
        if(h>supportedRadius)return 0;
        return 50.28f+Mathf.Sqrt(Mathf.Max(0,supportedRadius*supportedRadius-h*h));
    }
    float PalmOffset(int id,Transform dish){
        var points=ricePads[id];
        if(points==null||points.Length==0)return 0;
        var toBowl=dish.worldToLocalMatrix*mitts[id].localToWorldMatrix;
        float dz=-100;
        for(int i=0;i<points.Length;i++){
            var p=toBowl.MultiplyPoint3x4(points[i])*1000;
            float outer=SteelEdge(p.y);
            if(outer<=0)continue;
            float need=Mathf.Sqrt(Mathf.Max(0,outer*outer-p.x*p.x))-p.z;
            dz=Mathf.Max(dz,need);
        }
        return dz<=-99?0:Mathf.Clamp(dz*.001f,-.0035f,.0035f);
    }
    void PlaceMeal(){
        var lip=LipSurface;
        float t=ChewStart;
        float b=MouthPush;
        float w=DinnerWeight;
        float up=Ease(bowlAge/.408f);
        float lower=Ease((bowlAge-3.013f)/.52f);
        float size=.79f;
        float tip=BiteId==0?7.5f:BiteId==1?16.5f:34f;
        var rot=facing*Quaternion.Euler(b*tip-2,0,1.4f*Mathf.Sin(bowlAge*6));
        // Contact is on the rounded outside of the rolled steel, at its
        // support point in the direction of the face.
        var toward=Quaternion.Inverse(rot)*rig.head.forward;
        float ny=Mathf.Clamp(toward.y,-.29f,.82f);
        var localMouth=new Vector3(0,.02928f+.00172f*ny,.05028f+.00172f*Mathf.Sqrt(1-ny*ny));
        var toLip=lip-rot*(localMouth*size)-rig.head.forward*.000085f;
        Vector3 lowerBy=(Vector3.down*.0122f+facing*Vector3.forward*-.0038f)*(1-b);
        var at=toLip+lowerBy+Vector3.down*(.011f*lower);
        at.y=Mathf.Max(.004f,at.y);
        BowlPose(Vector3.Lerp(bowlFrom,at,up),Quaternion.Slerp(bowlOld,rot,up),Mathf.Lerp(oldSize,size,up));
        var root=basin.Root;
        riceTouch=root.TransformPoint(localMouth);
        lipGap=Vector3.Distance(riceTouch,lip);
        wristGap=0;
        for(int k=0;k<2;k++){
            // The paws support the near side of the rolled wall, not the
            // unreachable centre of the large bowl.
            float side=k==0?1:-1;
            // Contact arc is just under the rolled steel lip. Each palm
            // wraps round from above the wrist while the shoulder rolls ahead.
            float x=side*(.0183f-.0012f*b);
            float z=Mathf.Sqrt(.0602f*.0602f-x*x);
            var shoulder=upper[k].position;
            float span=Vector3.Distance(upper[k].position,this.lower[k].position)+
                Vector3.Distance(this.lower[k].position,mitts[k].position)-.00023f;
            var armPose=upper[k].localRotation;
            var elbowPose=this.lower[k].localRotation;
            // Solve the fully supported pose first, then approach it once
            // with the actual blend. No grip jump on the last approach frame.
            for(int pass=0;pass<3;pass++){
                bool final=pass==2;
                if(final){
                    upper[k].localRotation=armPose;
                    this.lower[k].localRotation=elbowPose;
                }
                float amount=final?w:1;
                var goal=root.TransformPoint(x,.0245f,z);
                var offset=goal-shoulder;
                upper[k].position=shoulder+offset.normalized*Mathf.Clamp(offset.magnitude-span,0,.0065f)*amount;
                Vector3 reach=upper[k].parent.InverseTransformPoint(goal)-upper[k].localPosition;
                ReachAcross(k,reach,amount);
                if(final)wristGap=Mathf.Max(wristGap,Vector3.Distance(goal,mitts[k].position));
                else z+=PalmOffset(k,root);
            }
        }
        bowlLevel=Mathf.Max(0,RiceMeasure);
        bool showing=t>.017f&&t<.331f;
        var bite=basin.Bite;
        if(showing!=bite.gameObject.activeSelf)bite.gameObject.SetActive(showing);
        if(showing){
            // Each portion starts on the measured surface of a different
            // spoon cut. The remaining rice is off-centre on the last bite.
            float rise=Ease((t-.012f)/.213f);
            int id=BiteId;
            var start=id==0?new Vector3(.009f,.0327f,.029f):
                      id==1?new Vector3(-.019f,.020f,.026f):
                            new Vector3(-.011f,.014f,.017f);
            var c1=new Vector3(start.x*.87f,start.y+.0017f,id==2?.030f:.036f);
            var c2=new Vector3(-.002f,id==0?.0374f:.0332f,.0391f);
            var end=new Vector3(0,.03241f,.0462f);
            float u=1-rise;
            var point=u*u*u*start+3*u*u*rise*c1+3*u*rise*rise*c2+rise*rise*rise*end;
            if(id==2){
                // The final spoonful follows the same curved slide as the
                // last visible grains in StudyBasin.Shape.
                float flow=Ease((t-.065f)/.218f);
                var bend=new Vector3(-.002f,.00655f,.032f);
                var lead=Vector3.Lerp(Vector3.Lerp(start,bend,flow),Vector3.Lerp(bend,end,flow),flow);
                point=Vector3.Lerp(point,lead,.89f);
            }
            var surface=lip-rig.head.forward*.00115f-Vector3.up*.00046f;
            bite.position=Vector3.Lerp(root.TransformPoint(point),surface,Ease((t-(id==2?.218f:.186f))/(id==2?.053f:.073f)));
            bite.rotation=rot*Quaternion.Euler(18-36*rise,35*rise,7*(id-1));
            float k=Ease((t-.017f)/.078f)*Ease((.331f-t)/.101f);
            bite.localScale=new Vector3(.89f,.69f,.86f)*k;
        }
    }
    void PlaceRice(float dt){
        if(basin==null)return;
        float t=bowlAge;
        switch(bowl){
            case BasinState.Meal: PlaceMeal();break;
            case BasinState.Fitting:{
                float s=Ease(t/.336f);
                var seat=BasinSeat;
                var offset=Vector3.ProjectOnPlane(bowlFrom-seat,Vector3.up);
                float side=Ease((offset.magnitude-.012f)/.023f);
                float align=Ease(t/.224f);
                var p=Vector3.Lerp(bowlFrom,seat,s)-offset*((align-s)*side);
                p+=Vector3.up*((.018f*s+.016f*side*(1-s))*Mathf.Sin(Mathf.PI*s));
                BowlPose(p,Quaternion.Slerp(bowlOld,BasinLid,align),Mathf.Lerp(oldSize,1,s));
                break;
            }
            case BasinState.Hat:{
                BowlPose(LidPosition,LidRotation);
                break;
            }
            case BasinState.Return:{
                float s=Ease(t/.556f);
                float high=Mathf.Clamp01((bowlFrom.y-.084f)/.054f);
                var start=bowlFrom;
                var arc=Vector3.up*(.043f+.061f*high)-facing*Vector3.forward*.068f;
                if(liftBeforeReturn){
                    // A key return or a quick pinch/release can start with
                    // the bowl still seated. Lift clear before turning over.
                    var lift=Vector3.Lerp(Vector3.up,bowlOld*Vector3.down,.42f);
                    start+=lift*(.076f*Ease(t/.157f));
                    s=Ease((t-.122f)/.434f);
                    arc=Vector3.up*.063f-facing*Vector3.forward*.033f;
                }
                Vector3 p=Vector3.Lerp(start,BasinFoot,s)+arc*Mathf.Sin(s*Mathf.PI);
                var q=Quaternion.Slerp(bowlOld,Quaternion.identity,Ease((s-.18f)/.69f));
                BowlPose(p,q,Mathf.Lerp(oldSize,BowlSize,s));
                break;
            }
            case BasinState.AtFoot:{
                float a=Ease(t/.206f);
                BowlPose(BasinFoot+Vector3.up*(.007f*Mathf.Sin(a*Mathf.PI)),
                    Quaternion.identity,BowlSize*(bowlFresh?.85f+.15f*a:1));
                break;
            }
        }
        // Match the compression to the physical distance, even on a manual
        // lift, a quick release, a cancelled gesture or the 9-key return.
        if(basin.CanTuck&&(RiceWorn||bowl==BasinState.Fitting||basin.Tucked)){
            float height=rig.head.InverseTransformPoint(basin.Root.position).y;
            float tucked=RiceWorn?1:Ease((.088f-height)/(.088f-HatSeatHeight-.003f));
            basin.Tuck(tucked);
            // This bone drives the little tuft only. Fold it in as the steel
            // makes contact without changing the two side locks or her face.
            if(tucked>0)fringe.localRotation=Quaternion.Slerp(fringe.localRotation,Quaternion.identity,tucked);
        }
        if(bowl!=BasinState.Stored)basin.Fill(bowlLevel,global);
        var grain=basin.Grain;
        bool stick=global<grainUntil&&mode==Mode.Idle&&!InTransit&&!command;
        if(stick!=grain.gameObject.activeSelf)grain.gameObject.SetActive(stick);
        if(stick){
            grain.SetPositionAndRotation(rig.head.TransformPoint(-.0101f,.00815f,-.02375f),
                rig.head.rotation*Quaternion.Euler(-15,21,-24));
            if(global-brushedGrain<.235f){
                float u=Ease((global-brushedGrain)/.235f);
                grain.position+=rig.head.rotation*new Vector3(-.003f*u,-.005f*u*u,-.003f*u);
            }
            grain.localScale=new Vector3(.844f,.90f,.843f)*Ease((grainUntil-global)/.24f);
        }
        if(kit<0){
            if(bowl==BasinState.Stored||RiceWorn)StudyToys.Shade(2,Vector3.zero,0);
            else StudyToys.Shade(2,basin.Root.position,.042f);
        }
    }
 }
}
