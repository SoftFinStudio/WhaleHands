// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using static ArPet.DeskArt;
namespace ArPet {
public sealed partial class StarDesk {
    internal Toy[] toys=new Toy[7];
    internal readonly PlayHand[] Players=new PlayHand[2];
    internal bool DebugHands;
    Transform key,plunger;
    readonly float[] cheers=new float[3];
    readonly Transform[,] glints=new Transform[3,7];
    float keyDepth,keyAway;
    int keyUses;
    internal int KeyUses=>keyUses;
    bool requestReset,latched;
    internal int Score{get;private set;}
    internal Vector3 Post(int i)=>pegs[i];
    internal void SetUpPlay(){
        dim=Paint("459996",.1f);bright=Paint("FFD451",0,6);
        Time.fixedDeltaTime=1f/120;Time.maximumDeltaTime=.075f;
        Physics.IgnoreLayerCollision(28,28);
        Physics.defaultContactOffset=.0008f;
        Physics.bounceThreshold=.29f;
        if(Trip!=null){
            for(int i=0;i<2;i++)Players[i]=new PlayHand(this,i==0?"Left":"Right");
            Trip.Begin();
            return;
        }
        foreach(var c in GetComponentsInChildren<Collider>())c.contactOffset=.0008f;
        for(int i=0;i<3;i++){
            var toy=toys[i]=loops[i].gameObject.AddComponent<Toy>();
            toy.Init(true,.055f);
            for(int j=0;j<7;j++){
                var star=glints[i,j]=Star(transform,0,0,0,j%2==0?5:3,Paint(j%2==0?"FFBC27":"FFFFCE",0,6));
                star.gameObject.SetActive(false);
            }
        }
        for(int i=0;i<2;i++)Players[i]=new PlayHand(this,i==0?"Left":"Right");
        key=Node(transform,"Return",-205,0,96);
        Slab(key,0,3,0,61,6,57,13,Paint("758ADB",.51f),2);
        plunger=Node(key,"Key");
        Slab(plunger,0,12,0,52,19,48,11,Paint("B9B0FF",.56f),6);
        Loop(plunger,0,21.4f,0,10,1.4f,Paint(Paper));
        Slab(plunger,-9,22,8,7,2,3,1,Paint(Paper)).Tilt(0,40);
        Slab(plunger,-6,22,11,3,2,7,1,Paint(Paper)).Tilt(0,40);
        var bumper=key.gameObject.AddComponent<BoxCollider>();bumper.center=V(0,9,0);bumper.size=V(55,18,49);
        var ball=Node(transform,"Bouncing bead",-205,22,12);
        Ell(ball,0,0,0,42,42,42,Paint("838AFF",.79f));
        Loop(ball,0,0,0,20.4f,1.4f,Paint("FFEDB9",.66f)).Tilt(19,0,24);
        Star(ball,0,8,-19,8,Paint(Cream,.5f)).Tilt(20,0,-12);
        ball.gameObject.AddComponent<SphereCollider>().radius=.021f;
        toys[3]=ball.gameObject.AddComponent<Toy>();toys[3].Init(false,.034f,HoldStyle.Ball);
        var block=Node(transform,"Squeeze eraser",226,20,-84).Tilt(0,18);
        var sponge=Node(block,"Marshmallow");
        Slab(sponge,0,0,0,41,38,39,10,Paint("FFAC94",.05f),8);
        Star(sponge,0,18,0,11,Paint(Cream)).Tilt(90);
        foreach(int j in new[]{-1,1})Ell(sponge,j*7,1,-19.4f,3,5,1,Paint(Ink));
        Ell(sponge,0,-2,-19.6f,5,2,1,Paint(Ink));Solid(block,39,37,37);
        toys[4]=block.gameObject.AddComponent<Toy>();toys[4].Init(false,.043f,HoldStyle.Block);toys[4].SoftShell=sponge;
        var cube=Node(transform,"Letter block",-203,18,-107).Tilt(0,-10);
        Slab(cube,0,0,0,36,35,36,5,Paint("F5AB5B",.35f),4);
        Panel(cube,0,0,-17,29,28,2.2f,4,Paint(Cream));Star(cube,0,0,-18,11,Paint(Pink)).Tilt(0,0,10);
        Disc(cube,0,17.7f,0,10,1,Paint(Cream));Disc(cube,0,18.4f,0,6,1,Paint(Mint));
        Solid(cube,36,35,36);toys[5]=cube.gameObject.AddComponent<Toy>();toys[5].Init(false,.064f,HoldStyle.Block);
        toys[6]=AddMug(transform);
    }
    internal bool KeyContact(Vector3 p,bool wasDown){
        if(Trip!=null)return false;
        Vector3 d=p-key.position;
        if(Mathf.Abs(d.x)>.027f||Mathf.Abs(d.z)>.025f||d.y>.038f)return false;
        keyDepth=Mathf.Max(keyDepth,Mathf.Clamp01((.028f-d.y)/.012f));
        if(!wasDown&&!latched&&d.y<.0165f){requestReset=true;latched=true;keyUses++;}
        return d.y<.0165f;
    }
    internal Pickup FindSite(Vector3 p,bool wrap=false){
        Pickup result=new Pickup{Point=p,Touch=p,Distance=float.PositiveInfinity,Wrap=wrap};
        float best=float.PositiveInfinity;
        foreach(Toy t in toys){
            if(t.Owner!=null||(t.Body.position-p).sqrMagnitude>.158f*.158f)continue;
            if(Trip!=null&&!Trip.Pickable(t))continue;
            bool prop=Trip!=null&&Trip.IsDeskProp(t);
            if(!prop&&(t.Body.position-p).sqrMagnitude>.12f*.12f)continue;
            Vector3 local=t.transform.InverseTransformPoint(p);
            for(int i=0;i<t.Cols.Length;i++){
                var c=t.Cols[i];
                Vector3 q=c.ClosestPoint(p);
                float gap=Vector3.Distance(p,q);
                var style=t.Styles[i];
                float radius=prop?(wrap?.018f:.012f):(wrap?.029f:.025f);
                if(style==HoldStyle.Handle)radius=.027f;
                if(Trip!=null&&Trip.IsDandelion(t))radius=c is SphereCollider?.006f:.015f;
                if(style==HoldStyle.Mitten)radius=.036f;
                if(Trip!=null&&Trip.IsCoil(t)){
                    if(!Trip.CoilTouch(t,p,wrap,out q,out gap))continue;
                }
                if(gap>=radius)continue;
                float cost=gap+(prop?.006f:0);
                if(t.Mug){
                    // Let the foot win only in the low band, and the handle
                    // only on its protruding side, never through the wall.
                    if(style==HoldStyle.Handle){
                        if(local.x<.034f||local.y<.005f)continue;
                        if(local.x>.039f)cost-=.011f;
                    }else if(style==HoldStyle.Base){
                        if(local.y>.013f)continue;
                        cost-=.006f;
                    }else if(local.y<.010f)cost+=.006f;
                }
                if(cost>=best)continue;
                best=cost;
                result.Toy=t;result.Touch=q;result.Style=style;result.Distance=gap;
            }
        }
        return result;
    }
    internal Toy Nearest(Vector3 p,out Vector3 best){
        var hit=FindSite(p);best=hit.Touch;return hit.Toy;
    }
    internal void ResetDesk(){
        if(Trip!=null){Trip.Reset();return;}
        foreach(var hand in Players)hand.Reset();
        foreach(Toy t in toys)t.HomeNow();
        for(int i=0;i<3;i++){cheers[i]=0;LightUp(i,false);}
        Score=0;requestReset=false;
    }
    Material dim,bright;
    void LightUp(int i,bool on){
        bulbs[i].GetComponent<Renderer>().sharedMaterial=on?bright:dim;
    }
    int Encircled(Toy toy){
        var body=toy.Body;
        if(toy.Owner!=null||body.linearVelocity.sqrMagnitude>.045f||body.angularVelocity.sqrMagnitude>10)return -1;
        Vector3 n=body.rotation*Vector3.up;
        if(Mathf.Abs(n.y)<.78f)return -1;
        // Intersect a vertical post with the ring plane. Check the actual
        // opening at that height, so brushing a cap or the outside cannot score.
        for(int i=0;i<3;i++){
            var v=body.position-pegs[i];
            float height=Vector3.Dot(v,n)/n.y;
            if(height<.001f||height>(i==1?.072f:.055f))continue;
            if((v-height*Vector3.up).magnitude<.026f)return i;
        }
        return -1;
    }
    internal void Tick(float dt){
        if(Trip!=null){Trip.Fixed(dt);return;}
        if(requestReset){ResetDesk();DeskSound.PlayClick(.76f);}
        foreach(var h in Players)h.Step(dt);
        Score=0;
        for(int i=0;i<toys.Length;i++){
            var t=toys[i];var p=t.Body.position-transform.position;
            // Objects can cross the notebook edge while following an arc.
            // Bring them back on landing, or after a short fail-safe timeout.
            if(t.AirTime>0)t.AirTime-=dt;
            bool flying=t.AirTime>0&&t.Body.position.y>t.Home.y+.012f;
            if(t.Owner==null&&!flying&&(p.y<-.07f||Mathf.Abs(p.x)>.334f||p.z<-.217f||p.z>.233f)){
                t.HomeNow();if(t.Ring)LightUp(i,false);
            }
            if(!t.Ring)continue;
            int candidate=Encircled(t);
            if(t.Candidate!=candidate){t.Candidate=candidate;t.Dwell=0;}
            t.Dwell+=dt;
            if(candidate!=t.Seated&&(t.Dwell>.145f||t.Owner!=null)){
                t.Seated=candidate;
                LightUp(i,candidate>=0);
                if(candidate>=0){
                    cheers[candidate]=.64f;DeskSound.PlayChime(1+i*.17f);
                }
            }
            if(t.Owner!=null&&bulbs[i].GetComponent<Renderer>().sharedMaterial!=dim)LightUp(i,false);
            if(t.Seated>=0)Score++;
        }
    }
    void FixedUpdate(){if(Trip!=null||key!=null)Tick(Time.fixedDeltaTime);}
    void OnDestroy(){Trip?.Dispose();}
    void LateUpdate(){
        if(Trip!=null){Trip.Frame(Time.deltaTime);return;}
        if(key==null)return;
        Breeze();
        float dt=Time.deltaTime;
        plunger.localPosition=Vector3.Lerp(plunger.localPosition,V(0,-9*keyDepth,0),1-Mathf.Exp(-dt*32));
        keyAway=keyDepth<.08f?keyAway+dt:0;
        if(keyAway>.16f)latched=false;
        keyDepth=0;
        for(int i=0;i<3;i++){
            cheers[i]=Mathf.Max(0,cheers[i]-dt);
            float u=1-cheers[i]/.64f;
            float bounce=Mathf.Sin(u*Mathf.PI*4)*(1-u);
            caps[i].localRotation=Quaternion.Euler(19-bounce*21,10*(i-1),bounce*14);
            for(int j=0;j<7;j++){
                var g=glints[i,j];bool lit=cheers[i]>0;
                if(g.gameObject.activeSelf!=lit)g.gameObject.SetActive(lit);
                if(!lit)continue;
                float a=j*6.2832f/7;
                g.position=pegs[i]+V(65*Mathf.Sin(a)*u,73+(i==1?19:0)+u*150-u*u*96,60*Mathf.Cos(a)*u);
                g.localScale=Vector3.one*Mathf.Sin(u*Mathf.PI);
                g.rotation=Quaternion.Euler(22,0,240*u+a*43);
            }
        }
    }
}
}
