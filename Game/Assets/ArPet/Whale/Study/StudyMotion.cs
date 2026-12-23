// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using System.Collections.Generic;

namespace ArPet.Whale {
 public sealed partial class WhaleStudy {
    // Imported clips and the tracked hand must never compete for the world
    // transform. Sample on a mesh-free proxy, including wrists and clavicles.
    // Each layer then owns just the joints it needs, before the final pin/IK.
    readonly Dictionary<string,AnimationClip> motionClips=new Dictionary<string,AnimationClip>();
    readonly Transform[] sourcePose=new Transform[16];
    readonly Vector3[] socketRest=new Vector3[2];
    readonly HashSet<string> sampledTakes=new HashSet<string>();
    Transform reader;
    void InitMotion(){
        earL=rig.head.Find("Ear.L");earR=rig.head.Find("Ear.R");
        foreach(var c in Resources.LoadAll<AnimationClip>("StudyMotions"))motionClips.Add(c.name,c);
        Transform Joint(Transform p,string name){
            var t=new GameObject(name).transform;t.SetParent(p,false);return t;
        }
        reader=Joint(transform,"Motion sampler");
        var hip=Joint(reader,"Root");
        sourcePose[0]=Joint(hip,"Spine");sourcePose[1]=Joint(sourcePose[0],"Head");
        for(int i=0;i<2;i++){
            string side=i==0?".L":".R";int b=2+5*i;
            sourcePose[b]=Joint(sourcePose[0],"Upper"+side);
            sourcePose[b+1]=Joint(sourcePose[b],"Lower"+side);
            sourcePose[12+i*2]=Joint(sourcePose[b+1],"Hand"+side);
            sourcePose[13+i*2]=Joint(sourcePose[0],"Clavicle"+side);
            socketRest[i]=upper[i].localPosition;
            sourcePose[b+2]=Joint(hip,"Thigh"+side);
            sourcePose[b+3]=Joint(sourcePose[b+2],"Shin"+side);
            sourcePose[b+4]=Joint(sourcePose[b+3],"Foot"+side);
        }
        // Generic clips also need a live Animator in standalone players.
        var animator=reader.gameObject.AddComponent<Animator>();
        animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
        animator.applyRootMotion=false;
        Debug.Log($"STUDY_MOTION clips={motionClips.Count}");
    }
    void ReadTake(string name,float u){
        var c=motionClips[name];
        c.SampleAnimation(reader.gameObject,Mathf.Clamp01(u)*c.length);
        if(check)sampledTakes.Add(name);
    }
    Quaternion SourceJoint(int index,bool mirror=false){
        int mapped=index;
        if(mirror&&index>=2)mapped=index>=12?index^2:index<7?index+5:index-5;
        var q=sourcePose[mapped].localRotation;
        return mirror?new Quaternion(q.x,-q.y,-q.z,q.w):q;
    }
    static void RotateTo(Transform bone,Quaternion q,float weight){
        if(weight>0)bone.localRotation=Quaternion.Slerp(bone.localRotation,q,weight);
    }
    void BlendTake(float spine,float head,float arms,float legs=0,bool mirror=false,bool watching=false){
        RotateTo(rig.chest,SourceJoint(0,mirror),spine);
        var look=SourceJoint(1,mirror);
        if(watching)look*=Quaternion.Euler(gaze);
        RotateTo(rig.head,look,head);
        for(int i=0;i<2;i++){
            int b=2+i*5;
            RotateTo(upper[i],SourceJoint(b,mirror),arms);
            RotateTo(lower[i],SourceJoint(b+1,mirror),arms);
            if(arms>0){
                RotateTo(mitts[i],SourceJoint(12+i*2,mirror),arms);
                // Short clavicles on the printed model share a pivot with the
                // sleeve. Move the socket, never stretch either arm segment.
                Vector3 lever=Vector3.right*(i==0?.0042f:-.0042f);
                var delta=SourceJoint(13+i*2,mirror)*lever-lever;
                upper[i].localPosition=Vector3.Lerp(upper[i].localPosition,socketRest[i]+delta,arms);
            }
            RotateTo(thigh[i],SourceJoint(b+2,mirror),legs);
            RotateTo(shin[i],SourceJoint(b+3,mirror),legs);
            RotateTo(i==0?rig.footA:rig.footB,SourceJoint(b+4,mirror),legs);
        }
    }
    float attentive;
    // Recovery blends to these same curves, including the occasional look
    // to the side. Leave the feet planted and breathe through the shoulders.
    void RestTake(float dt,float weight=1){
        ReadTake("Breath",Mathf.Repeat(MotionClock/4.4f,1));
        BlendTake(.73f*weight,.48f*weight,.68f*weight);
        float idle=Mathf.Repeat(MotionClock,15);
        attentive=Mathf.MoveTowards(attentive,nearHand==null&&reaction==null?1:0,dt*5);
        float looking=Ease((idle-6)/1.15f)*(1-Ease((idle-10)/1.45f))*attentive*weight;
        ReadTake("Resting",Mathf.Repeat(MotionClock/2.5f,1));
        BlendTake(.16f*weight,.25f*weight,.32f*weight);
        if(looking>0){
            ReadTake("Look",(idle-6)/5.45f);
            BlendTake(.62f*looking,.74f*looking,.42f*looking);
        }
        float beat=Mathf.Sin(MotionClock*2.55f)*weight;
        rig.chest.localRotation*=Quaternion.Euler(-.88f*beat,0,.18f*beat);
        // Step restores both shoulder sockets before each sample. The chest
        // translation can be unkeyed across takes, so never accumulate on it.
        for(int i=0;i<2;i++)upper[i].localPosition+=Vector3.up*(.00032f*beat);
        fringe.localRotation*=Quaternion.Euler(9*beat,0,0);
        tail.localRotation*=Quaternion.Euler(-5*beat,9*Mathf.Sin(MotionClock*3.1f)*weight,0);
        tailTip.localRotation*=Quaternion.Euler(13*Mathf.Sin(MotionClock*3.1f-.7f)*weight,0,0);
    }
    void StruggleTake(float airborne,float effort,float tired){
        // Slide through two different playground captures. The original
        // performer's hands hold a bar, so only the legs use their motion.
        float u=Mathf.Repeat(struggleTime*.66f,1);
        float second=Ease((u-.24f)/.24f)*(1-Ease((u-.73f)/.24f));
        float kick=airborne*(.37f+.37f*effort)*(1-.93f*tired);
        ReadTake("Dangle",u);
        BlendTake(.23f*kick,0,0,kick);
        if(second>0){
            ReadTake("Swing",Mathf.Repeat(u+.16f,1));
            BlendTake(.17f*second*kick,0,0,second*kick*.56f,true);
        }
        // Leave room for the pose of the elbows from the character-specific clip.
        ReadTake("Paddle",Mathf.Repeat(struggleTime*.87f,1));
        BlendTake(.18f*effort,.10f*effort,.11f*(1-tired)+.23f*effort);
        ReadTake("Flail",Mathf.Repeat(struggleTime*1.44f,1));
        BlendTake(.11f*effort,.09f*effort,.22f*effort);
        if(tired>0){
            ReadTake("Weary",Mathf.Repeat(MotionClock/2.6f,1));
            BlendTake(.29f*tired,0,.22f*tired);
        }
    }
    // Transfer the compression and recovery curves, not the human stride
    // length. Both heels are solved from the resulting bend in LandingPose.
    float LandCompression(float t,float amount,bool hard){
        if(amount<=0)return 0;
        float u=t<.068f?Mathf.InverseLerp(hard?-.032f:0,.068f,t)*.166f:
              Mathf.Lerp(.166f,.75f,Mathf.InverseLerp(.068f,hard?.174f:.20f,t));
        ReadTake(hard?"Landing":"SoftLand",hard?u:u*1.11f);
        float bend=-Mathf.DeltaAngle(0,SourceJoint(5).eulerAngles.x);
        return amount*Mathf.Lerp(.68f,1.04f,Mathf.InverseLerp(32,110,bend));
    }
    void RecoveryTake(float t,float seat,float push,float dizzy,bool hard){
        if(t<0){
            float air=Ease((-t)/.087f);
            float into=Mathf.Clamp01(1+t/Mathf.Max(.001f,throwTime));
            ReadTake(hard?"Flail":"Gather",into*.59f);
            BlendTake(.34f*air,.3f*air,.53f*air,.46f*air);
            if(hard){
                ReadTake("TipBack",into*.94f);
                float flare=Ease(into*2)*air;
                BlendTake(.24f*flare,.25f*flare,.63f*flare,0,velocity.x<0);
            }
        }
        float contact=Ease((t+.066f)/.066f)*(1-Ease((t-.072f)/.128f));
        if(contact>0){
            ReadTake(hard?"Landing":"SoftLand",Mathf.InverseLerp(-.042f,.2f,t)*(hard?.49f:.88f));
            float w=contact*(hard?1:.54f);
            BlendTake(.48f*w,.34f*w,.75f*w);
        }
        if(!hard)return;
        if(t>-.078f&&t<.335f){
            float catchWeight=Ease((t+.078f)/.111f)*(1-Ease((t-.168f)/.167f));
            ReadTake("BraceFall",Mathf.InverseLerp(-.078f,.28f,t));
            BlendTake(.40f*catchWeight,.18f*catchWeight,.76f*catchWeight);
        }
        if(seat>0){
            ReadTake("Ground",Mathf.InverseLerp(.11f,2.09f,t));
            BlendTake(.16f*seat,.18f*seat,.19f*seat);
            float weight=seat*(1-Ease((t-1.48f)/.22f));
            if(t<.34f)ReadTake("FloorDown",Mathf.InverseLerp(.025f,.34f,t));
            else ReadTake("FloorRest",Mathf.InverseLerp(.34f,1.66f,t));
            BlendTake(.47f*weight,.17f*weight,.58f*weight);
        }
        if(dizzy>0){
            ReadTake("Uneasy",Mathf.InverseLerp(.21f,1.56f,t));
            BlendTake(.15f*dizzy,.38f*dizzy,.23f*dizzy);
        }
        if(t>1.29f&&t<1.74f){
            float w=Ease((t-1.29f)/.13f)*(1-Ease((t-1.58f)/.16f));
            ReadTake("Shake",(t-1.29f)/.45f);BlendTake(0,.57f*w,0);
        }
        if(push>0){
            ReadTake("GetUp",Mathf.Lerp(.69f,1,Mathf.InverseLerp(1.49f,2.07f,t)));
            BlendTake(.26f*push,.23f*push,.24f*push);
            ReadTake("PressUp",Mathf.InverseLerp(1.49f,2.07f,t));
            BlendTake(.45f*push,.23f*push,.61f*push,0,velocity.x<0);
        }
        if(t>=1.48f&&t<2.28f){
            float w=Ease((t-1.48f)/.22f)*(1-Ease((t-2.01f)/.27f));
            ReadTake("FloorUp",Mathf.InverseLerp(1.48f,2.22f,t));
            BlendTake(.43f*w,.34f*w,.47f*w);
        }
    }
    void SeatTake(float blend,bool work){
        if(mode==Mode.Hop){
            float u=Mathf.Clamp01(age/.465f);
            float air=Mathf.Sin(u*Mathf.PI);
            ReadTake(hopHeight>0?"Rise":"Sit",u);
            BlendTake(.55f*air,.45f*air,.68f*air,.51f*air);
            ReadTake(u<.34f?"Takeoff":"InAir",u<.34f?u/.34f:Mathf.InverseLerp(.34f,1,u));
            BlendTake(.34f*air,.21f*air,.65f*air,.37f*air);
        }
        if(blend>0){
            float weight=blend*(mode==Mode.Desk&&!voice.Busy?1-Ease(curtain/.36f):1);
            ReadTake("Seated",Mathf.Repeat(MotionClock/1.667f,1));
            BlendTake(.28f*weight,.26f*weight,.19f*weight,.42f*blend);
            ReadTake("Keys",Mathf.Repeat(MotionClock/2,1));
            BlendTake(.59f*weight,.76f*weight,(work?.68f:.36f)*weight,.38f*blend);
            if(mode==Mode.Desk){
                float u=Mathf.Repeat(age,5.87f)/2.82f;
                if(u<1){
                    ReadTake("ChairFeet",u);
                    BlendTake(0,0,0,.78f*weight*Ease(u*6)*(1-Ease((u-.86f)/.14f)));
                }
            }
        }
    }
    void ReactTake(float t,float amount,float side){
        float progress=Mathf.Clamp01(t/duration);
        void Play(string name,float phase,float hands,float neck,float spine,bool mirror=false){
            ReadTake(name,phase);
            BlendTake(amount*spine,amount*neck,amount*hands,0,mirror,true);
        }
        float impact=Mathf.Clamp01(t/.53f);
        switch(reaction){
            case "slap": case "punch":
                Play(reaction=="slap"?"HeadHit":"ChestHit",impact,.37f,.69f,.53f,side>0);break;
            case "feed":Play("Bite",Mathf.Min(1,t/.97f),.93f,.75f,.68f,side>0);break;
            case "cup":Play("Sip",progress,.92f,.76f,.65f,side>0);break;
            case "pet":Play("Nod",progress,.42f,.66f,.48f);break;
            case "love":Play("Invite",progress,.67f,.43f,.55f,side>0);break;
            case "tap":case "poke":Play("Shrug",progress,.66f,.54f,.61f,side>0);break;
            case "butterfly":
                if(power>.2f)Play("Reach",progress,.26f,.24f,.22f,side<0);
                break;
            case "flower":
                Play("Wave",progress,.42f,.45f,.44f,side>0);
                Play("Hello",progress,.58f,.14f,.30f,side>0);break;
            case "ring":
                Play("Cheer",progress,.40f,.31f,.32f);
                Play("Delight",progress,.55f,.20f,.41f);break;
            case "block":Play("Hold",progress,.78f,.60f,.7f);break;
            case "ball":Play("Reach",.18f+.67f*progress,.60f,.43f,.6f,side<0);break;
            case "bubble":case "spring":
                switch(moment){
                    case ToyMoment.Stream:
                        // Alternate the same reach take between paws. Both ends
                        // of the stroke fade out before the mirror switches.
                        float swipe=t*2.7f;
                        float u=Mathf.Repeat(swipe,1);
                        float a=Mathf.Sin(u*Mathf.PI);
                        Play("Reach",u,.67f*a,.23f*a,.31f*a,(Mathf.FloorToInt(swipe)%2==0)==(side<0));break;
                    case ToyMoment.Globe:Play("Hold",Mathf.Repeat(t/3.6f,1),.65f-.43f*interest,.28f,.46f);break;
                    case ToyMoment.Pop:Play("Startled",progress,.54f,.28f,.48f);break;
                    case ToyMoment.Stretch:Play("Tug",Mathf.Clamp01(interest*.91f+.072f*wobble),.49f,.32f,.63f);break;
                    case ToyMoment.Recoil:Play("Laugh",progress,.42f,.67f,.44f);break;
                    case ToyMoment.Bump:Play("ChestHit",impact,.46f,.42f,.61f,side>0);break;
                }
                break;
        }
        if(food.StageUp01>0&&reaction!="slap"&&reaction!="punch"){
            float up=1-food.StageUp01;
            float w=Mathf.Sin(up*Mathf.PI);
            Play("Celebrate",up,.48f*w,.44f*w,.41f*w);
        }
    }
 }
}
