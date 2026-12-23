// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
namespace ArPet {
internal sealed partial class Journey {
    // Dimensions in metres, matched to wind.py. Slopes describe the X and Z
    // displacement of a centreline per metre of vertical drop from the hook.
    const float PipeRadius=.00458f,PipeLength=.072f,HangRadius=.015f;
    static readonly float[] cordLengths={.014f,.022f,.011f,.019f,.027f};
    readonly Vector2[] hooks=new Vector2[TubeCount];
    readonly float[] cooldowns=new float[TubeCount*TubeCount];
    int touchingPairs;
    internal int lastPair {get;private set;}
    internal float lastGain {get;private set;}
    internal float lastSpacing {get;private set;}

    void ResetPipes(){
        System.Array.Clear(tubes,0,tubes.Length);
        System.Array.Clear(cooldowns,0,cooldowns.Length);
        touchingPairs=0;
        lastPair=-1;lastGain=lastSpacing=0;
    }
    static float Vertical(Vector2 slope)=>1/Mathf.Sqrt(1+slope.sqrMagnitude);
    // Closest separation over the shared height of two finite brass tubes.
    // Excluding the suspension threads keeps a crossing above the lip silent.
    void ResolvePair(int i,int j,float dt){
        ref var a=ref tubes[i];ref var b=ref tubes[j];
        int key=i*TubeCount+j,mask=1<<key;
        cooldowns[key]-=dt;
        float av=Vertical(a.tilt),bv=Vertical(b.tilt);
        float lo=Mathf.Max(cordLengths[i]*av,cordLengths[j]*bv);
        float hi=Mathf.Min((cordLengths[i]+PipeLength)*av,(cordLengths[j]+PipeLength)*bv);
        var start=hooks[j]-hooks[i];var slope=b.tilt-a.tilt;
        float depth=Mathf.Clamp(-Vector2.Dot(start,slope)/Mathf.Max(1e-8f,slope.sqrMagnitude),lo,hi);
        var delta=start+depth*slope;
        float dist=delta.magnitude;
        if(dist>2*PipeRadius+.0007f)touchingPairs&=~mask;
        if(dist>2*PipeRadius)return;
        var n=dist>.000001f?delta/dist:start.normalized;
        var separate=n*((2*PipeRadius-dist)*.5f/depth);
        a.tilt-=separate;b.tilt+=separate;
        float closing=Vector2.Dot(a.speed-b.speed,n);
        bool first=(touchingPairs&mask)==0;
        touchingPairs|=mask;
        if(closing<=0)return;
        // Equal and opposite impulses. Keep solving resting contacts even
        // when the pair cannot start a new sound.
        var impulse=n*(closing*.79f);
        a.speed-=impulse;b.speed+=impulse;
        float speed=depth*closing;
        if(!first||cooldowns[key]>0||speed<.021f)return;
        cooldowns[key]=.165f;
        notes++;
        lastPair=key;lastSpacing=dist;
        lastGain=Mathf.Clamp(.008f+.57f*speed,.021f,.235f);
        if(testing)Debug.Log(System.FormattableString.Invariant(
            $"PAIR {elapsed:F4} {i} {j} {lastGain:F4} {dist*1000:F3} {speed:F4}"));
        RingPair(i,j,lastGain);
    }

    static float Breeze(float time)=>.32f*Mathf.Sin(time*1.55f)+.15f*Mathf.Sin(time*3.4f);
    void SwingPipes(float time,float dt){
        var gust=new Vector2(Breeze(time),.21f*Mathf.Sin(time*2.44f));
        crownSwing.Step(gust*.103f,52,2.3f,.51f,dt);
        jadeSwing.Step(gust*.30f-tubes[0].tilt-tubes[0].speed*.038f,168,4.35f,.68f,dt);
        silkSwing.Step(gust*.67f-jadeSwing.speed*.083f,211,5.9f,.84f,dt);
        for(int i=0;i<TubeCount;i++){
            // The exposed side catches more air. Wind and user input both
            // move the pipes, neither path plays an audio clip directly.
            float exposure=Vector2.Dot(gust,hooks[i])/HangRadius;
            var target=gust*(.12f-.52f*exposure)-crownSwing.speed*.024f;
            tubes[i].Step(target,9.81f/(cordLengths[i]+.5f*PipeLength),3.25f,.43f,dt);
        }
        for(int i=0;i<TubeCount;i++)
            for(int j=i+1;j<TubeCount;j++)ResolvePair(i,j,dt);
    }
    static Quaternion PipeRotation(Vector2 slope)=>
        Quaternion.FromToRotation(Vector3.down,new Vector3(slope.x,-1,slope.y));
}
}
