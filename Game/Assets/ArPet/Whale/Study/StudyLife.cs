// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using static ArPet.Whale.WhaleRig;

namespace ArPet.Whale {
 public sealed partial class WhaleStudy {
    static readonly Vector3 Horizon=new Vector3(.008f,.109f,-.075f);
    float headroom,extraRange;
    float lens=1,lensSpeed,riseSpeed,dollySpeed,previousLift,leadRate;
    float frameHold,heldRise,heldDistance;
    readonly float[] visibleFor=new float[2];
    bool framingLift;
    float orbit,yaw,tilt,pitch,range,focusAtDesk;
    Vector3 cameraFocus=Horizon;
    // A separate, calibrated wrist board for the overlay. Neither the camera
    // nor the character's enlarged high-lift range changes its coordinates.
    const float MenuHalfWidth=.19f,MenuBottom=-.028f,MenuTop=.157f;
    // Gate before clamping. An overhead sweep or a reach far into the room
    // can otherwise park the cursor at a corner while the wrist still moves.
    bool StudyMenuInRange(int side){
        var axis=hands.MenuAxis(side);
        return axis.y<=MenuTop+.025f&&axis.z<=.014f;
    }
    static Vector2 StudyMenuUV(Vector3 axis)=>new Vector2(
        Mathf.InverseLerp(-MenuHalfWidth,MenuHalfWidth,axis.x),
        Mathf.InverseLerp(MenuBottom,MenuTop,axis.y));
    Vector2 StudyMenuPoint(int side){
        var uv=StudyMenuUV(hands.MenuAxis(side));
        return new Vector2(Screen.width*uv.x,Screen.height*uv.y);
    }
    void View(float dt=0){
        cam.orthographic=false;cam.fieldOfView=44;
        bool following=mode==Mode.Run||mode==Mode.Return||mode==Mode.Hop||mode==Mode.Desk;
        bool lockGrip=owner>=0||mode==Mode.Air||Occupied;
        if(!lockGrip||dt==0){
            float a=dt==0?1:1-Mathf.Exp(-dt*10);
            yaw=Mathf.Lerp(yaw,orbit,a);
            pitch=Mathf.Lerp(pitch,tilt,a);
            focusAtDesk=Mathf.Lerp(focusAtDesk,following?1:0,dt==0?1:1-Mathf.Exp(-dt*4));
            // The scroll wheel and overview switch set destinations. Keep the
            // same continuous lens motion if they change again mid-transition.
            if(dt==0){lens=zoom;lensSpeed=0;}
            else lens=Mathf.SmoothDamp(lens,zoom,ref lensSpeed,.265f,2.85f,dt);
            float wide=Ease((lens-1)/.72f);
            Vector3 look=pos+Vector3.up*.079f;
            if(mode==Mode.Desk||mode==Mode.Hop)look=Vector3.Lerp(look,display.position,.33f);
            var target=Vector3.Lerp(Horizon,new Vector3(.027f,.117f,-.03f),wide);
            target=Vector3.Lerp(target,look,Mathf.Max(Ease((1-lens)/.33f),focusAtDesk));
            target=RoomFocus(target,dt,ref a);
            cameraFocus=Vector3.Lerp(cameraFocus,target,a);
            float fit=Mathf.Max(1,1.56f/cam.aspect);
            range=Mathf.Lerp(range,Mathf.Lerp(.722f*lens,.42f,focusAtDesk)*fit,a);
            // Only a deliberate orbit rotates the horizontal hand space.
            // Previously a wheel zoom also turned both hands by up to six degrees.
            cam.transform.rotation=Quaternion.Euler(25+pitch+wide*5,-23-yaw,0);
        }
        if(dt==0){
            headroom=extraRange=riseSpeed=dollySpeed=0;
            heldRise=heldDistance=frameHold=leadRate=0;
            framingLift=false;
            previousLift=pos.y;
        }
        cam.transform.position=cameraFocus+cam.transform.up*headroom-cam.transform.forward*(range+extraRange);
        float size=sky.localPosition.z*Mathf.Tan(cam.fieldOfView*.5f*Mathf.Deg2Rad)*2+.01f;
        sky.localScale=new Vector3(cam.aspect*size,size,1);
    }
    // In view space, a rise of h and a dolly of d must cover BOTH edges:
    // h + topSlope*d >= top,   -h + bottomSlope*d >= bottom.
    // Measuring the lower edge matters for a low pickup beside the near rail,
    // especially with the other hand raised or the camera tilted down.
    struct HandFrame {
        readonly float topSlope,bottomSlope,sideSlope,distance;
        float top,bottom,side;
        public HandFrame(float tan,float aspect,float range){
            topSlope=tan*.735f;bottomSlope=tan*.91f;sideSlope=tan*aspect*.94f;
            distance=range;top=side=0;bottom=float.NegativeInfinity;
        }
        public void Include(Vector3 local,float radius,float sideWeight=1){
            float depth=distance+local.z;
            top=Mathf.Max(top,local.y+radius-depth*topSlope);
            bottom=Mathf.Max(bottom,-local.y+Mathf.Min(radius,.016f)-depth*bottomSlope);
            side=Mathf.Max(side,sideWeight*((Mathf.Abs(local.x)+radius)/sideSlope-depth));
        }
        public void Solve(out float up,out float back){
            // Preserve the existing 55/45 split unless it would crop the floor.
            back=Mathf.Max(Mathf.Max(side,.45f*top/topSlope),
                Mathf.Max(bottom/bottomSlope,(top+bottom)/(topSlope+bottomSlope)));
            up=Mathf.Max(0,Mathf.Min(.55f*top,back*bottomSlope-bottom));
        }
        public bool SideOnly=>side>0&&side*topSlope>top&&side*bottomSlope>bottom;
    }
    // C1 approximation of max(0, x). Blend over a few centimetres on both
    // sides of the boundary so the safety rail never changes camera speed
    // discontinuously at a single screen coordinate.
    static float MarginBlend(float x,float band){
        if(x<=-band)return 0;
        return x>=band?x:(x+band)*(x+band)/(4*band);
    }
    // Fit in camera space after the skeleton is sampled. Only translation changes:
    // a high lift must never rotate the hand coordinate frame or move its targets.
    void FrameHands(float dt){
        var tr=cam.transform;
        float tan=Mathf.Tan(.5f*cam.fieldOfView*Mathf.Deg2Rad);
        var bounds=new HandFrame(tan,cam.aspect,range);
        bool lifting=mode==Mode.Held&&owner!=2;
        bool skip=lost>0||owner>=0&&owner<2&&paws[owner].tracked&&!paws[owner].continuous;
        float rise=(pos.y-previousLift)/Mathf.Max(.001f,dt);
        previousLift=pos.y;
        // Filter signed camera velocity before taking its positive part. Doing
        // this in reverse turned zero-mean 2 mm jitter into a sustained dolly
        // at 120 Hz. The actual hands, grip, release and swing are untouched.
        leadRate=!lifting||skip?0:Mathf.Lerp(leadRate,Mathf.Clamp(rise,-1.55f,1.55f),1-Mathf.Exp(-dt*26));
        float upward=Mathf.Max(0,leadRate-.085f);
        // Only a genuinely fast lift needs a long look-ahead. The old
        // .19 s projection plus a raised hand used the full upper margin
        // before it was needed, even during a gentle offer or set-down.
        // Reacquisition is already eased at the grip. Preserve the safety
        // lead for its short rise, even at modest measured speed.
        float rapid=lifting&&resumeLeft>0?1:Ease((upward-.40f)/.67f);
        float macro=Ease((.72f-range)/.39f);
        float lead=Mathf.Lerp(.062f,.19f,Mathf.Max(rapid,macro));
        float ahead=Mathf.Min(.22f,Mathf.Min(upward*lead,Mathf.Max(0,.442f-pos.y)));
        var inverse=Quaternion.Inverse(tr.rotation);
        float ceiling=0,edge=0,entry=0;
        var landing=inverse*(new Vector3(pos.x,FloorHeight(pos),pos.z)-cameraFocus);
        // The mouse uses a screen-space drag plane. Moving it during a drag
        // would feed the camera correction back into the pointer.
        if(owner!=2&&mode!=Mode.Desk&&mode!=Mode.Run&&mode!=Mode.Hop&&mode!=Mode.Return){
            if(lifting||mode==Mode.Air){
                bounds.Include(inverse*(PetHead+Vector3.up*ahead-cameraFocus),.067f);
                bounds.Include(landing,.012f);
            }
            if(hands)for(int i=0;i<2;i++){
                if(!hands.Visible(i)){visibleFor[i]=0;continue;}
                visibleFor[i]+=dt;
                var local=inverse*(hands.Contact(i)-cameraFocus);
                // At macro zoom a newly visible hand can be a full frame
                // outside the side of the shot. Let it enter before dollying
                // all the way out. The vertical fit, grabs and normal lens
                // retain their original response from the first frame.
                float closeEntry=owner<0&&!Occupied&&mode==Mode.Idle?
                    Ease((.57f-range)/.24f)*(1-Ease((visibleFor[i]-.06f)/.37f)):0;
                if(owner<0&&!Occupied&&mode==Mode.Idle)
                    entry=Mathf.Max(entry,Ease((.57f-range)/.24f)*(1-Ease((visibleFor[i]-.59f)/.40f)));
                // Follow a free hand sooner only in the last 13% at the top
                // or 6% along a side. Keep the original delay in the room,
                // on the first frame after loss and during a held lift.
                if(!lifting&&paws[i].continuous){
                    float span=Mathf.Max(.04f,(range+extraRange+local.z)*tan);
                    float y=(local.y-headroom)/span;
                    float outer=Mathf.Max(-y,Mathf.Abs(local.x)/(span*cam.aspect));
                    ceiling=Mathf.Max(ceiling,Ease((y-.74f)/.18f));
                    edge=Mathf.Max(edge,(1-closeEntry)*Ease((outer-.89f)/.12f));
                }
                bounds.Include(local,.044f,1-closeEntry);
                bounds.Include(inverse*(hands.Palm(i)-cameraFocus),.041f,1-closeEntry);
            }
        }
        bounds.Solve(out float up,out float back);
        // An idle hand near the rug or grazing the margin should not move
        // the lens for a few millimetres. The soft gate avoids a hard step.
        if(!lifting&&mode!=Mode.Air&&range>.54f){
            back*=Ease(back/.045f);
            up*=Ease(up/.017f);
        }
        // Hold the high point briefly instead of pumping the view on every
        // finger wobble. Damping preserves velocity as the direction changes.
        if(owner!=2&&!(paws[0].mouse&&paws[0].held!=null)){
            if(up>heldRise||back>heldDistance||framingLift&&!lifting)frameHold=.105f;
            if((frameHold-=dt)<=0){heldRise=up;heldDistance=back;}
            else {heldRise=Mathf.Max(heldRise,up);heldDistance=Mathf.Max(heldDistance,back);}
            // With a close lens a small lift can already fill the view. Begin
            // earlier there, without speeding up ordinary idle hand motion.
            float close=lifting&&!skip?Ease((.75f-range)/.46f):0;
            float open=Mathf.Lerp(Mathf.Lerp(.32f,.135f,close),Mathf.Lerp(.17f,.10f,close),
                Ease(upward/Mathf.Lerp(.75f,.33f,close)));
            float oldRise=headroom;
            float panTime=Mathf.Lerp(open,.085f,ceiling);
            // Keep the floor and crown in frame on a very fast close-up,
            // but let the camera pan gently before drawing back at normal
            // desk heights. This never alters the actual hand coordinates.
            float urgent=lifting?Mathf.Max(rapid,close):0;
            float response=Mathf.Lerp(.60f,.285f,Mathf.InverseLerp(.3f,1,PullSpeed));
            float backTime=Mathf.Lerp(response,open,urgent);
            backTime=Mathf.Lerp(backTime,Mathf.Max(.19f,.65f*response),Mathf.Max(ceiling,edge));
            headroom=Mathf.SmoothDamp(headroom,heldRise,ref riseSpeed,heldRise>headroom?panTime:.48f,1.25f,dt);
            float speed=Mathf.Lerp((lifting?1.63f:1.26f)*PullSpeed,2.65f,urgent);
            if(entry>0&&bounds.SideOnly&&heldDistance>extraRange)
                speed=Mathf.Lerp(speed,range*.78f,entry);
            extraRange=Mathf.SmoothDamp(extraRange,heldDistance,ref dollySpeed,heldDistance>extraRange?backTime:.55f,speed,dt);
            // During a very fast lift, the vertical pan can get ahead of the
            // dolly. Leave room for her landing without snapping on a slot jump.
            if(lifting){
                // Pan into unused space first. Only if that would cut off
                // the return to the rug do we need extra distance. This is
                // derived from the current pose, independent of zoom speed.
                var crown=inverse*(PetHead+Vector3.up*.063f-cameraFocus);
                float minRise=crown.y-(range+extraRange+crown.z)*tan*.892f;
                float limit=landing.y+(range+extraRange+landing.z)*tan*.948f;
                float fit=MarginBlend(minRise-limit,.036f)/(tan*(.892f+.948f));
                float room=Mathf.Min(fit,1.8f*dt);
                extraRange+=room;
                minRise-=room*tan*.892f;
                limit+=room*tan*.948f;
                headroom+=Mathf.Min(MarginBlend(minRise-headroom,.032f),
                    Mathf.Max(0,oldRise+1.27f*dt-headroom));
                if(headroom>Mathf.Max(0,limit)){
                    headroom=Mathf.Max(Mathf.Max(0,limit),oldRise-.4f*dt);
                    riseSpeed=Mathf.Min(riseSpeed,Mathf.Max(0,(headroom-oldRise)/Mathf.Max(.001f,dt)));
                }
            }
        }else riseSpeed=dollySpeed=0;
        framingLift=lifting;
        tr.position=cameraFocus+tr.up*headroom-tr.forward*(range+extraRange);
    }
    Vector3 OpenFloor(Vector3 p){
        p.x=Mathf.Clamp(p.x,-.261f,.161f);
        p.z=Mathf.Clamp(p.z,-.165f,.121f);
        if(p.x>.118f&&p.z<-.065f)p.x=.118f;
        p.y=FloorHeight(p);
        return p;
    }
    static float FloorHeight(Vector3 p){
        float u=Mathf.Min(.208f-Mathf.Abs(p.x+.049f),.13f-Mathf.Abs(p.z+.0791f));
        return Mathf.Lerp(.00041f,.0016f,Ease(.5f+u/.019f));
    }
    // Short excursions within the unobstructed area. Pauses are long enough
    // to make a deliberate pickup easy, and walking never opens the microphone.
    readonly Vector3[] places={
        new Vector3(-.234f,0,-.079f), new Vector3(-.09f,0,.036f),
        new Vector3(.052f,0,.104f), new Vector3(.106f,0,-.035f),
        new Vector3(.026f,0,-.13f), Home
    };
    readonly float[] glance={73,148,194,-79,-10,-29};
    int way;
    float roamWait=21;
    bool windowShopping;
    void Rest(float dt){
        if(command||voice.Busy||typing||panel)return;
        bool close=nearHand.HasValue || global<sootheUntil;
        if(close){roamWait=Mathf.Max(roamWait,3);windowShopping=false;}
        var look=windowShopping&&roamWait>3?Quaternion.Euler(0,glance[(way+places.Length-1)%places.Length],0):Face;
        facing=Quaternion.Slerp(facing,look,1-Mathf.Exp(-dt*3.55f));
        if((roamWait-=dt)>0)return;
        destination=OpenFloor(places[way]);way=(way+1)%places.Length;
        float dist=Vector3.Distance(pos,destination);
        if(dist<.019f){roamWait=4;return;}
        Enter(Mode.Walk);moveTime=dist/.049f;
    }
    void Wander(float dt){
        float u=Mathf.Clamp01(age/moveTime);
        var dir=destination-origin;dir.y=0;
        facing=Quaternion.Slerp(initial,Quaternion.LookRotation(-dir),Ease(age/.384f));
        pos=Vector3.Lerp(origin,destination,u);pos.y=FloorHeight(pos);
        rig.transform.SetPositionAndRotation(pos,facing);
        float mix=Ease(Mathf.Min(age,moveTime-age)/.255f);
        // An invitation covers .081 m/s, versus .049 m/s when wandering.
        // Match those velocities to the original 24 and 19.5 mm steps.
        int gait=approaching?Trot:Walk;
        float cadence=approaching?1.097f:1.2564f;
        rig.Sample(gait,Mathf.Repeat(age*cadence,rig.clips[gait].length),Drop,0,1-mix);
        Mood(Mathf.Repeat(MotionClock,4.36f)>4.22f?9:0);
        if(u>=1){Enter(Mode.Idle);windowShopping=!approaching;approaching=false;roamWait=Random.Range(6.5f,12.5f);}
    }
 }
}
