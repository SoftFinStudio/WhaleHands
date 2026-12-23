// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;

namespace ArPet.Whale {
 public sealed partial class WhaleStudy {
    // Each expression is a small movement over the original idle gaze. It
    // belongs to the study camera, never to the shared character or clips.
    enum Look {
        Idle, Soft, Wonder, Nibble, Chew, Hurt, Drowsy, Closed,
        Start, Dizzy, Pull, Sip, Think, Listen, LeanIn, Proud,
        Flinch, Pout, Warm, Wait, Finish, Sigh, Surprise, Snooze
    }
    struct FacePose {
        public Vector4 lids,lips,tint;
        public float cant,shake;
        internal FacePose(float close=0,float left=0,float right=0,float width=0,float opening=0,
                          float smile=0,float offset=0,float flush=0,float cheek=0,float tear=0,
                          float dizzy=0,float cant=0,float shake=0,float wink=0){
            lids=new Vector4(Mathf.Clamp01(close+wink),Mathf.Clamp01(close-wink),left,right);
            lips=new Vector4(width,opening,smile,offset);
            tint=new Vector4(flush,cheek,tear,dizzy);
            this.cant=cant;this.shake=shake;
        }
        public static FacePose Between(FacePose a,FacePose b,float k){
            return new FacePose{
                lids=Vector4.Lerp(a.lids,b.lids,k),lips=Vector4.Lerp(a.lips,b.lips,k),
                tint=Vector4.Lerp(a.tint,b.tint,k),cant=Mathf.Lerp(a.cant,b.cant,k),
                shake=Mathf.Lerp(a.shake,b.shake,k)
            };
        }
        public void Apply(float clock,bool legacy){
            Shader.SetGlobalVector("_WhaleLids",lids);
            Shader.SetGlobalVector("_WhaleLips",lips);
            Shader.SetGlobalVector("_WhaleTint",tint);
            Shader.SetGlobalVector("_WhaleDetail",new Vector4(cant,shake,clock,legacy?0:1));
        }
    }
    bool classicFaces;
    FacePose expressionFrame;
    Look currentLook;
    float lookAge;
    static FacePose ExpressionFor(Look mood,float t){
        float chew=.5f+.5f*Mathf.Cos((t+.015f)*24);
        return mood switch {
            Look.Soft=>new FacePose(width:21,smile:9,flush:.62f),
            Look.Wonder=>new FacePose(right:12,width:12,opening:10,flush:.13f),
            Look.Nibble=>new FacePose(0,4,7,23,18,1,flush:.22f),
            Look.Chew=>new FacePose(0,2,-1,11+3*chew,0,1+3*chew,13+4*chew,.4f,.69f+.31f*chew),
            Look.Hurt=>new FacePose(0,1,1,15,0,-4,0,.47f,0,.97f,0,5.5f,.36f),
            Look.Drowsy=>new FacePose(.39f+.03f*Mathf.Sin(2*t),-3,-3,cant:4),
            Look.Closed=>new FacePose(1),
            Look.Start=>new FacePose(0,8,9,13,12,flush:.15f),
            Look.Dizzy=>new FacePose(.045f,-2,3,23,0,0,0,.46f,dizzy:.89f,cant:1,shake:3.8f),
            Look.Pull=>new FacePose(.16f,-2,2,15,6+.9f*Mathf.Sin(t*14),-2,flush:.44f,cant:4,shake:.63f),
            Look.Sip=>new FacePose(.18f,0,0,7,5,offset:2,flush:.21f),
            Look.Think=>new FacePose(.11f,6,-2,12,0,-1,-4,.05f,cant:-2,wink:.06f),
            Look.Listen=>new FacePose(0,8,1,6,0,0,2,.16f),
            Look.LeanIn=>new FacePose(0,3,1,8,6,flush:.19f),
            Look.Proud=>new FacePose(0,4,2,23,0,10,-1,.92f),
            Look.Flinch=>new FacePose(1,-2,-2,13,0,-2,flush:.34f,cant:-2),
            Look.Pout=>new FacePose(.14f,-1,-2,15,0,-3,7,.56f,.58f,cant:-2),
            Look.Warm=>new FacePose(.08f,-2,0,18,0,8,0,.99f),
            Look.Wait=>new FacePose(0,0,6),
            Look.Finish=>new FacePose(0,2,1,18,0,7,1,.67f),
            Look.Sigh=>new FacePose(.38f,-1,0,9,6,0,0,.11f),
            Look.Surprise=>new FacePose(0,7,3,16,13,flush:.38f),
            Look.Snooze=>new FacePose(1,-2,-2,5,0,1,flush:.28f),
            _=>default
        };
    }
    static Look OldState(int n)=>n switch{
        1=>Look.Soft,2=>Look.Wonder,3=>Look.LeanIn,4=>Look.Chew,
        5=>Look.Warm,6=>Look.Hurt,7=>Look.Drowsy,8=>Look.Sigh,
        9=>Look.Closed,10=>Look.Dizzy,11=>Look.Flinch,_=>Look.Idle
    };

    Look ReadFeeling(int state){
        if(RicePlaying)return RiceLook();
        if(AtReport||HomeReport)return DeskLook(AtReport?curtain:MotionSince(deskReturn));
        if(mode==Mode.Doze)return leavePerch?(eyeRest>.43f?Look.Drowsy:Look.Wonder):
            eyeRest>.77f?Look.Snooze:eyeRest>.16f?Look.Drowsy:age<.43f?Look.Wonder:
            state==9?Look.Closed:age<1.25f?Look.Soft:Look.Idle;
        if(mode==Mode.WindowHop||mode==Mode.WindowDown)
            return age<.14f?Look.Wait:age<.56f?Look.Wonder:Look.Closed;
        if(mode==Mode.Held){
            if(age<.105f)return Look.Idle;
            if(age<.385f)return Look.Start;
            if(state==7||state==9)return OldState(state);
            if(restingWeight>.31f&&effortNow<.32f)return Look.Sigh;
            if(state==2)return Look.Surprise;
            if(state==11)return Look.Pull;
            return age<1.6f?Look.Pout:Look.Think;
        }
        if(mode==Mode.Fall||mode==Mode.Settle||mode==Mode.Air)return OldState(state);
        if(mode==Mode.Desk){
            if(!voice.Busy)return state==1?Look.Proud:Look.Wonder;
            float typeBeat=Mathf.Repeat(age,5.22f);
            return typeBeat<.61f?Look.Think:typeBeat>5.1f?Look.Closed:typeBeat>3.91f?Look.Wait:Look.Idle;
        }
        if(mode==Mode.Run||mode==Mode.Hop)return age<.32f?Look.Listen:OldState(state);
        if(reaction!=null){
            float t=Mathf.Max(0,ReactionAge);
            if(ReplyActive)return ReplyLook(t);
            if(Wiping)return t<.11f?Look.Closed:t<.43f?Look.Wonder:t<.59f?Look.Wait:Look.Warm;
            if(TappedHat){
                float post=MotionSince(hatTap);
                return post<.087f?Look.Closed:post<.36f?Look.Idle:post<.73f?Look.Wonder:Look.Soft;
            }
            switch(reaction){
                case "feed":return t<.095f?Look.LeanIn:t<.32f?Look.Nibble:
                    t<.82f?Look.Chew:t<.96f?Look.Closed:Look.Soft;
                case "cup":return t<.15f?Look.LeanIn:t<.63f?Look.Sip:t<.83f?Look.Sigh:Look.Finish;
                case "love":case "pet":return t<.12f?Look.Wait:
                    Affinity<.15f&&t<.5f?Look.Wonder:t<.40f?Look.Soft:Look.Warm;
                case "tap":case "poke":return t<.09f?Look.Closed:t<.32f?Look.Wonder:
                    reaction=="poke"?Look.Pout:Look.Think;
                case "punch":case "slap":
                    if(t<.123f)return Look.Flinch;
                    if(t<.42f&&power>.72f)return Look.Dizzy;
                    return t<.43f?Look.Think:Look.Hurt;
                case "ball":return t<.20f?Look.Wait:t<.51f?Look.Pull:Look.Proud;
                case "flower":case "butterfly":return GardenLook(t);
                case "ring":case "block":return t<.16f?Look.Idle:t<.51f?Look.Wonder:Look.Proud;
                case "spring":case "bubble":
                    if(moment==ToyMoment.Stream&&global<blinkTo)return Look.Closed;
                    if(moment==ToyMoment.Recoil)return t<.14f?Look.Closed:t<.46f?Look.Pout:Look.Warm;
                    if(moment==ToyMoment.Pop||moment==ToyMoment.Bump)
                        return t<.11f?Look.Flinch:t<.48f?Look.Surprise:Look.Think;
                    if(moment==ToyMoment.Globe)return t<.38f?Look.Wait:Look.Wonder;
                    if(moment==ToyMoment.Stretch)return t<.24f?Look.Wonder:Look.Pull;
                    return t<.21f?Look.Wonder:t<.84f?Look.Soft:Look.Warm;
            }
        }
        int ticket=TicketFeeling;
        if(ticket!=0){
            float t=TicketFeelingTime;
            if(ticket==4)return t<.24f?Look.Surprise:t<1.3f?Look.Proud:Look.Warm;
            if(ticket==3)return t<.15f?Look.Wait:t<.67f?Look.Wonder:Look.Think;
            if(ticket==5)return t<.61f?Look.LeanIn:Look.Soft;
            return ticket==1?Look.Wait:t<.21f?Look.Closed:t<.62f?Look.Wonder:Look.Soft;
        }
        if(state==9)return Look.Closed;
        if(danceMix>.6f)return state==1?Look.Soft:Look.Listen;
        if(approaching)return Look.LeanIn;
        if(nearHand.HasValue&&state==0&&mode==Mode.Idle)return Look.Wait;
        return AsideLook(OldState(state));
    }

    void UpdateFace(float dt){
        var mood=ReadFeeling(Mathf.RoundToInt(rig.expression));
        // The exertion pulse can touch a threshold for just one frame.
        // Let a held syllable finish without carrying it into a release.
        if(mode==Mode.Held&&age>.38f&&lookAge<.104f&&
           (currentLook==Look.Pull||currentLook==Look.Pout||currentLook==Look.Surprise||
            currentLook==Look.Think||currentLook==Look.Sigh))mood=currentLook;
        if(mood!=currentLook){currentLook=mood;lookAge=0;}
        else lookAge+=dt;
        var target=ExpressionFor(mood,lookAge);
        if(mode==Mode.Doze&&eyeRest>.005f&&!leavePerch){
            float closed=Ease((eyeRest-.04f)/.94f);
            target.lids.x=target.lids.y=closed;
        }
        // Upper lids close faster than they open. The lower face catches up
        // after the initial glance. Both use seconds, independent of FPS.
        float k=1-Mathf.Exp(-dt*23);
        float lk=1-Mathf.Exp(-dt*(target.lids.x>.84f?63:32));
        if(dt<=0||ResetItems||InTransit){expressionFrame=target;}
        else {
            var lids=Vector4.Lerp(expressionFrame.lids,target.lids,lk);
            expressionFrame=FacePose.Between(expressionFrame,target,k);
            expressionFrame.lids=lids;
        }
        expressionFrame.Apply(lookAge,classicFaces);
    }
 }
}
