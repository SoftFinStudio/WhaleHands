// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System.Collections.Generic;
using UnityEngine;
using static ArPet.DeskArt;
namespace ArPet {
internal sealed partial class Journey {
    readonly List<Mesh> windParts=new();
    readonly Transform[] pipes=new Transform[TubeCount];
    readonly Collider[] pipeContacts=new Collider[TubeCount];
    readonly Vector3[,] previous=new Vector3[2,9];
    readonly Swing[] tubes=new Swing[TubeCount];
    static float PipeAngle(int i)=>i*2*Mathf.PI/TubeCount-Mathf.PI/2+.31f;
    Transform bell,tag,tassel;
    Collider bellShell,bellPendant;
    Swing crownSwing,jadeSwing,silkSwing;
    bool touching;
    internal int strikes,notes;

    struct Swing {
        public Vector2 tilt,speed;
        public void Step(Vector2 target,float stiffness,float drag,float limit,float dt){
            speed+=(stiffness*(target-tilt)-drag*speed)*dt;
            speed=Vector2.ClampMagnitude(speed,7);
            tilt+=speed*dt;
            if(tilt.sqrMagnitude>limit*limit){
                var dir=tilt.normalized;
                tilt=dir*limit;
                speed-=1.28f*Mathf.Max(0,Vector2.Dot(speed,dir))*dir;
            }
        }
        public Quaternion Rotation(float yaw=0)=>Quaternion.Euler(-tilt.y*Mathf.Rad2Deg,yaw,tilt.x*Mathf.Rad2Deg);
    }
    internal bool IsChime(Collider c)=>c&&(c==bellShell||c==bellPendant||System.Array.IndexOf(pipeContacts,c)>=0);
    internal Vector3 BellCentre=>bell.TransformPoint(V(0,-86,0));
    internal Vector3 TagCentre=>tag.TransformPoint(V(0,-25,0));
    void StrikeChime(Vector3 push,Vector3 at,Collider c){
        int index=System.Array.IndexOf(pipeContacts,c);
        var v=bell.InverseTransformDirection(push);
        var d=new Vector2(v.x,v.z);
        if(d.sqrMagnitude<.01f)d=new Vector2(.24f,.74f);
        HitBell(index,d.normalized,c==bellPendant||(index<0&&bell.InverseTransformPoint(at).y<-.13f),1);
    }
    void HitBell(int index,Vector2 d,bool low,float strength){
        strikes++;
        if(testing)Debug.Log(System.FormattableString.Invariant($"NUDGE {elapsed:F4} {index} {d.x:F3} {d.y:F3} {strength:F3} low={low}"));
        crownSwing.speed+=d*strength*(low?2.9f:3.2f);
        jadeSwing.speed+=d*strength*(low?2.5f:-.68f);
        silkSwing.speed-=d*strength*1.38f;
        // When the canopy kicks, hanging tubes lag behind it. Compensate
        // for both the new angular velocity and translation of their hooks.
        for(int k=0;k<TubeCount;k++){
            float lever=.042f/(cordLengths[k]+PipeLength*.5f);
            tubes[k].speed-=d*strength*(low?2.9f:3.2f)*(1+lever);
        }
        if(low||index>=0)tubes[low?0:index].speed+=d*strength*5.25f;
    }
    void BuildBell(){
        strikes=notes=0;touching=false;
        crownSwing=jadeSwing=silkSwing=default;
        System.Array.Clear(previous,0,previous.Length);
        ResetPipes();
        var mount=Node(root,"Wind bell",-227,286,82);
        bell=Node(mount,"Walnut canopy");
        for(int i=0;i<TubeCount;i++){
            float a=PipeAngle(i);
            hooks[i]=new Vector2(Mathf.Cos(a),Mathf.Sin(a))*HangRadius;
            pipes[i]=Node(bell,"Brass "+i,hooks[i].x*1000,-42,hooks[i].y*1000);
            var tube=pipes[i].gameObject.AddComponent<CapsuleCollider>();
            tube.center=Vector3.down*(cordLengths[i]+.5f*PipeLength);
            tube.radius=PipeRadius;tube.height=PipeLength;tube.isTrigger=true;
            pipeContacts[i]=tube;
        }
        var dome=bell.gameObject.AddComponent<BoxCollider>();
        dome.center=V(0,-35,0);dome.size=V(47,12,47);dome.isTrigger=true;bellShell=dome;
        tag=Node(pipes[0],"Jade disc",0,-88,0);
        tassel=Node(tag,"Silk",0,-42,0);
        var stone=tag.gameObject.AddComponent<CapsuleCollider>();
        stone.center=V(0,-26,0);stone.radius=.0128f;stone.height=.044f;stone.isTrigger=true;bellPendant=stone;
        LoadMeshes("Chime",windParts);
        var gloss=PlayPaint("FFFFFF",5);
        foreach(var mesh in windParts){
            string id=mesh.name.Substring(6);
            Transform parent=id switch {
                "Crown"=>bell,"Bail"=>pipes[0],"Pendant"=>tag,"Tassel"=>tassel,
                "Hanger"=>mount,_=>pipes[id[4]-'0']
            };
            Part(mount,mesh,gloss).SetParent(parent,true);
        }
    }

    void BellStep(float dt){
        dt=Mathf.Min(.04f,dt);if(dt<=0)return;
        bool contact=false,low=false;
        float speed=-1;int pipe=-1;
        Vector2 d=Vector2.zero;
        for(int j=0;j<2;j++){
            var h=Hands[j];
            for(int i=0;i<9;i++){
                if(!h.Present){previous[j,i]=Vector3.zero;continue;}
                var p=h.Pad(i);var q=bell.InverseTransformPoint(p);
                var v=previous[j,i]==Vector3.zero?Vector3.zero:(p-previous[j,i])/dt;
                previous[j,i]=p;
                if(q.y>-.018f||q.y<-.225f||q.x*q.x+q.z*q.z>.009f)continue;
                float contactRadius=i<5?.011f:.017f;
                float best=contactRadius*contactRadius;
                int nearest=-2;
                for(int k=0;k<TubeCount;k++){
                    float gap=(pipeContacts[k].ClosestPoint(p)-p).sqrMagnitude;
                    if(gap<best){best=gap;nearest=k;}
                }
                if(nearest==-2&&(bellShell.ClosestPoint(p)-p).sqrMagnitude>best&&
                   (bellPendant.ClosestPoint(p)-p).sqrMagnitude>best&&
                   (tassel.TransformPoint(V(0,-17,0))-p).sqrMagnitude>.00036f)continue;
                contact=true;
                float s=v.magnitude;
                if(s<=speed)continue;
                speed=s;low=nearest<0&&q.y<-.13f;pipe=nearest;
                var local=bell.InverseTransformDirection(v);
                d=new Vector2(local.x,local.z);
                if(d.sqrMagnitude<.00036f)d=new Vector2(-q.x+.003f,-q.z+.007f);
                d.Normalize();
            }
        }
        if(contact&&!touching&&speed>.015f)HitBell(pipe,d,low,Mathf.Clamp(.10f+speed*1.18f,.1f,.94f));
        if(contact&&touching&&speed>.04f){
            var push=d*(Mathf.Min(speed,1)*dt);
            crownSwing.speed+=push*10;
            // A passing pad only pushes while it is catching up to the
            // brass. Do not keep accelerating a pipe already moving away.
            int driven=pipe>=0?pipe:low?0:-1;
            if(driven>=0){
                float along=Vector2.Dot(d,tubes[driven].speed)*.078f;
                float catchUp=Mathf.Clamp(speed-along,0,.60f);
                tubes[driven].speed+=d*(catchUp*dt*20);
            }
        }
        touching=contact;
        int steps=Mathf.CeilToInt(dt*120);
        float sub=dt/steps;
        for(int k=0;k<steps;k++)SwingPipes(elapsed-dt+(k+1)*sub,sub);
        float air=wind-.53f;
        bell.localRotation=crownSwing.Rotation(air*7);
        tag.localRotation=jadeSwing.Rotation(air*36+15);
        tassel.localRotation=silkSwing.Rotation();
        for(int i=0;i<TubeCount;i++)pipes[i].localRotation=PipeRotation(tubes[i].tilt);
    }
    internal Transform cord;
    Transform chain,bead;
    Renderer shade;
    PlayHand puller;
    Vector3 pullStart;
    float stretch,sway,velocity;
    internal bool lightOn;
    bool clicked;
    void BuildLamp(){
        stretch=sway=velocity=0;clicked=false;puller=null;
        var basewood=Paint("8C5036",.4f,1);var brass=Paint("CB9650",.76f);
        var t=Node(root,"Bedside",98,0,57);
        Turn(t,0,0,0,basewood,0,0,56,0,59,4,59,9,51,16,0,16);
        Disc(t,0,18,0,22,6,brass);Disc(t,0,100,0,6,158,brass);
        Turn(t,0,57,0,Paint("92B3AD",.74f),0,-36,15,-36,28,-28,32,-12,29,5,18,26,12,40,0,40);
        Ell(t,0,168,0,45,60,45,Paint("F9DFAD",0,6));
        shade=Turn(t,0,188,0,Paint("DDAC70"),78,-42,83,-42,54,42,50,42,78,-42).GetComponent<Renderer>();
        Loop(t,0,146,0,82,2,brass);Loop(t,0,230,0,54,2,brass);
        for(int i=0;i<20;i++)Rod(Node(t,"Pleat").Tilt(0,i*18),V(83,146,0),V(54,230,0),.72f,Paint("BA874A"));
        cord=Node(t,"Pull",-58,147,-37);
        chain=Node(cord,"Chain");
        Disc(chain,0,-31,0,1.3f,62,brass);
        for(int i=0;i<10;i++)Ell(chain,0,-6*i,0,3.7f,4,3.7f,brass);
        bead=Ell(cord,0,-64,0,22,29,22,Paint("B86540",.64f));
        Loop(cord,0,-53,0,6,1.4f,brass).SetParent(chain,true);
    }
    void CordStep(float dt){
        dt=Mathf.Min(dt,.04f);
        if(puller!=null&&(!puller.Squeezed||Vector3.Distance(puller.Pinch,bead.position)>.096f))puller=null;
        if(puller==null){
            clicked=false;
            foreach(var h in Hands)if(h.Present&&h.Held==null){
                if(h.Squeezed&&Vector3.Distance(h.Pinch,bead.position)<.038f){
                    puller=h;pullStart=h.Pinch;break;
                }
                Vector3 d=bead.position-h.Pad(1);
                if(d.magnitude<.023f)velocity+=Mathf.Sign(d.x)*dt*10;
            }
        }
        if(puller!=null){
            var delta=puller.Pinch-pullStart;
            stretch=Mathf.Clamp(-delta.y,0,.045f);
            sway=Mathf.Clamp(delta.x*9,-.46f,.46f);velocity=0;
            if(!clicked&&stretch>.027f){
                clicked=true;lightOn=!lightOn;
                shade.sharedMaterial=lightOn?Paint("FFDC96",0,6):Paint("DDAC70");
                DeskSound.PlayPullChainSwitch(lightOn);
                if(lightOn&&Page==3){
                    if(!bird)MakeBird();
                    Finish("灯亮了。窗边多了一位小客人");
                }
            }
        }else{
            velocity-=(sway*91+velocity*3)*dt;sway=Mathf.Clamp(sway+dt*velocity,-.52f,.52f);
            stretch=Mathf.MoveTowards(stretch,0,dt*.29f);
        }
        cord.localRotation=Quaternion.Euler(0,0,sway*Mathf.Rad2Deg);
        chain.localScale=new Vector3(1,1+stretch/.064f,1);bead.localPosition=Vector3.down*(.064f+stretch);
    }
    Transform bird,head;
    Toy marble;
    float hop;
    void MakeBird(){
        bird=Node(root,"Visitor",-81,0,43);hop=0;
        var feather=Paint("647E8C",.11f);
        Ell(bird,0,31,0,78,71,78,feather);
        Ell(bird,0,26,-12,68,56,64,Paint("F0DEBB"));
        for(int s=-1;s<=1;s+=2){
            Ell(bird,36*s,31,0,18,38,57,Paint("415466")).Tilt(26);
            Ell(bird,12*s,4,-17,17,8,21,Paint("B76C3D"));
        }
        head=Node(bird,"Head",0,59,-7);
        Ell(head,0,0,0,78,64,70,feather);
        for(int s=-1;s<=1;s+=2){
            Ell(head,13*s,-4,-20,39,39,31,Paint("F6EBD6"));
            Ell(head,14*s,-2,-35,7,9,6,Paint("36222A",.7f));
            Ell(head,14*s-1,-.5f,-38,2,2,1,Paint("FFFFFF",0,6));
        }
        Ell(head,0,-8,-36,12,8,14,Paint("DFA74B"));
        Ell(head,2,31,1,9,20,6,feather).Tilt(12,0,-28);
    }
    void BuildFriend(){
        MakeBird();
        var ball=Node(root,"Glass marble",62,21,-38);
        Ell(ball,0,0,0,41,41,41,Paint("398B96",.96f));
        Loop(ball,0,0,0,20,1,Paint("F4D399",.75f)).Tilt(30);
        ball.gameObject.AddComponent<SphereCollider>().radius=.021f;
        marble=MakeToy(ball,.043f,HoldStyle.Ball);
    }
    void FriendStep(float dt){
        if(!bird)return;
        Vector3 delta=marble.Body.position-bird.position;
        if(hop<=0&&delta.magnitude<.079f&&marble.Owner==null){
            marble.Body.linearVelocity=Vector3.ProjectOnPlane(delta,Vector3.up).normalized*.27f+Vector3.up*.33f;
            hop=.48f;DeskSound.PlayClick(.96f);
        }
    }
    void FriendFrame(float dt){
        hop-=dt;
        foreach(var h in Hands)if(h.Present&&hop<=0&&Vector3.Distance(h.Pad(1),head.position)<.052f){
            hop=.48f;DeskSound.PlayChime(1.33f);
        }
        bird.localPosition=V(-81,hop>0?17*Mathf.Sin(hop*Mathf.PI/.48f):0,43);
        head.localRotation=Quaternion.Euler(Mathf.Sin(elapsed*3)*3,Mathf.Sin(elapsed)*11,hop>0?13:0);
    }
}
}
