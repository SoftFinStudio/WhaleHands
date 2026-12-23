// SPDX-License-Identifier: LicenseRef-MITNC-1.0
Shader "ArPet/Whale/Study" {
 Properties {
 [HideInInspector] _WriteDepth("Write depth",Float)=1
 [HideInInspector] _Mark("Window",Float)=0
 [HideInInspector] _MarkMask("Window mask",Float)=0
 _ColorPlay("Play light",2D)="white"{} _VisPlay("Play visibility",2D)="white"{}
 _Color16("Light 16",2D)="white"{} _Vis16("Visibility 16",2D)="white"{}
 _Color33("Light 33",2D)="white"{} _Vis33("Visibility 33",2D)="white"{}
 _Color50("Light 50",2D)="white"{} _Vis50("Visibility 50",2D)="white"{} _Mode("Layer",Float)=0 }
 SubShader {
 Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
 Pass {
 Cull Off
 ZWrite [_WriteDepth]
 Stencil { Ref [_Mark] WriteMask [_MarkMask] Comp Always Pass Replace }
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
 #include "StudyHarbour.hlsl"
 #include "StudyTwilight.hlsl"
 #pragma target 3.5
 TEXTURE2D(_Color16); TEXTURE2D(_Color33); TEXTURE2D(_Color50); SAMPLER(sampler_Color33);
 TEXTURE2D(_Vis16); TEXTURE2D(_Vis33); TEXTURE2D(_Vis50); SAMPLER(sampler_Vis33);

 TEXTURE2D(_ColorPlay); TEXTURE2D(_VisPlay);
 // Reconstruct a sightline to the game camera bake. A reciprocal-depth
 // test keeps the scene volumetric as the player approaches or orbits.
 float3 playSpace(float3 q){
    const float a=radians(23.),b=radians(25.);
    float farZ=cos(a)*q.z-sin(a)*q.x;
    return float3(q.x*cos(a)+q.z*sin(a),q.y*cos(b)+farZ*sin(b),farZ*cos(b)-q.y*sin(b));
 }
 float4 playLight(float3 p){
    float3 q=playSpace(p-float3(.003,.065,-.11));
    q.z+=.57;
    const float2 plane=2.*tan(radians(23.))*float2(16./9.,1.);
    float2 uv=.5+q.xy/(plane*q.z);
    float3 c=SAMPLE_TEXTURE2D(_ColorPlay,sampler_Color33,uv).rgb;
    // Project the triangle plane onto the four nearest texels. On an oblique
    // face, depth at a texel centre differs appreciably from fragment depth.
    // Plane correction prevents stippling on the sides of books and cushions.
    float3 n=cross(ddx(q),ddy(q));
    float offset=dot(n,q);
    float2 slope=-.15*plane*n.xy/(abs(offset)<1.e-13?1.e-13:offset);
    float z=1.-.15/q.z;
    const float2 size=float2(4096.,2304.);
    float2 sub=uv*size-.5;
    float2 t=frac(sub);
    float coverage=0.;
    [unroll] for(int k=0;k<4;k++){
       float2 corner=float2(k%2,k/2);
       float2 shift=(corner-t)/size;
       float d=SAMPLE_TEXTURE2D_LOD(_VisPlay,sampler_Vis33,uv+shift,0).r;
       float2 w=1.-abs(corner-t);
       float miss=abs(d-z-dot(slope,shift))*q.z*q.z;
       coverage+=w.x*w.y*(1.-smoothstep(.000037,.000116,miss));
    }
    float edge=min(min(uv.x,uv.y),min(1.-uv.x,1.-uv.y));
    return float4(c,smoothstep(.01,.64,coverage)*smoothstep(.0001,.009,edge));
 }
 float3 projectRoom(float3 world, float degreesYaw) {
    float3 q=world-float3(0,.14,0);
    float a=radians(degreesYaw);
    float along=-sin(a)*q.x+cos(a)*q.z;
    float pitch=radians(26.);
    return .5+float3(q.x*cos(a)+q.z*sin(a),q.y*cos(pitch)+along*sin(pitch),
             along*cos(pitch)-q.y*sin(pitch))/float3(1.224,.816,1.6);
 }
 // Freestyle ink and the mip filter extend a few texels beyond a silhouette.
 // Discard that footprint when projecting onto a surface behind the silhouette.
 float edgeClear(TEXTURE2D_PARAM(mapTex,pointSampler),float3 uv){
    float nearZ=1.;
    const float2 t=float2(1./3600.,1./2400.);
    const float2 shift[12]={float2(3,0),float2(-3,0),float2(0,3),float2(0,-3),
        float2(2,2),float2(-2,2),float2(-2,-2),float2(2,-2),
        float2(1,0),float2(-1,0),float2(0,1),float2(0,-1)};
    [unroll] for(int j=0;j<12;j++){
        nearZ=min(nearZ,SAMPLE_TEXTURE2D_LOD(mapTex,pointSampler,uv.xy+t*shift[j],0).r);
    }
    return 1.-smoothstep(.002,.004,uv.z-nearZ);
 }
 float3 paint(float3 p,float3 baseColor,float3 normal){
    float4 play=playLight(p);
    float3 u=projectRoom(p,16.),v=projectRoom(p,33.),w=projectRoom(p,50.);
    float2 dx16=ddx(u.xy),dy16=ddy(u.xy),dx33=ddx(v.xy),dy33=ddy(v.xy),dx50=ddx(w.xy),dy50=ddy(w.xy);
    float3 projected=play.rgb;
    [branch] if(play.a<.999) {
        float3 depths=float3(SAMPLE_TEXTURE2D_LOD(_Vis16,sampler_Vis33,u.xy,0).r,
             SAMPLE_TEXTURE2D_LOD(_Vis33,sampler_Vis33,v.xy,0).r,
             SAMPLE_TEXTURE2D_LOD(_Vis50,sampler_Vis33,w.xy,0).r);
        float3 miss=abs(depths-float3(u.z,v.z,w.z));
        float3 ray=_WorldSpaceCameraPos-p;
        float angle=clamp(degrees(atan2(ray.x,-ray.z)),16.,50.);
        float3 delta=abs(float3(16.,33.,50.)-angle)/17.;
        float3 weights=1.-smoothstep(.07,.98,delta);
        float3 available=1.-smoothstep(.00035,.00147,miss);
        float3 pick=available*(weights+.015);
        // A perspective camera reveals previously hidden backs and sides. Never project
        // the colour of a nearer object onto those surfaces.
        [branch] if(dot(pick,1.)<.98 || min(miss.x,min(miss.y,miss.z))>.0002) {
            float3 clear=float3(edgeClear(TEXTURE2D_ARGS(_Vis16,sampler_Vis33),u),
              edgeClear(TEXTURE2D_ARGS(_Vis33,sampler_Vis33),v),
              edgeClear(TEXTURE2D_ARGS(_Vis50,sampler_Vis33),w));
            pick*=clear*.96+.04;
        }
        float3 lit=baseColor*(float3(.59,.56,.62)+float3(.53,.46,.38)*saturate(dot(normal,float3(-.64,.74,-.2))));
        float mask=smoothstep(0.,.5,dot(available,1.));
        pick/=max(.00001,dot(pick,1.));
        float3 c16=SAMPLE_TEXTURE2D_GRAD(_Color16,sampler_Color33,u.xy,dx16,dy16).rgb;
        float3 c33=SAMPLE_TEXTURE2D_GRAD(_Color33,sampler_Color33,v.xy,dx33,dy33).rgb;
        float3 c50=SAMPLE_TEXTURE2D_GRAD(_Color50,sampler_Color33,w.xy,dx50,dy50).rgb;
        float3 fallback=lerp(lit,c16*pick.x+c33*pick.y+c50*pick.z,mask);
        projected=lerp(fallback,play.rgb,play.a);
    }
    return projected;
 }
 float _Mode;
 float4 _StudyLamp;
 float _StudyTray;
 float4 _StudyToy0,_StudyToy1,_StudyToy2,_StudyToy3;
 float4 _Palm0,_Palm1,_Pinch0,_Pinch1;
 float4 _WhaleFeet,_WhaleBody,_WhaleHead,_WorkMode,_StudySoleL,_StudySoleR,_StudyHip;
 float4 _StudyTailSeat;
 struct V { float4 p:SV_POSITION;float3 world:TEXCOORD0;float2 uv:TEXCOORD1;half3 tint:TEXCOORD2;half3 normal:TEXCOORD3; };
 V vert(float4 v:POSITION,float2 uv:TEXCOORD0,half4 color:COLOR,float3 normal:NORMAL){
    V o;o.world=TransformObjectToWorld(v.xyz);o.p=TransformWorldToHClip(o.world);o.uv=uv;o.tint=color.rgb;o.normal=TransformObjectToWorldNormal(normal);return o;
 }
 float ao(float3 p,float3 center,float w,float h){
    float height=max(0.,center.y-p.y);
    float2 q=(p.xz-center.xz)/(w+height*.2);
    return exp(-dot(q,q)-height/h)*smoothstep(-.004,.001,center.y-p.y);
 }
 float contact(float3 p,float4 sole){
    float h=max(0.,sole.y-p.y);
    float2 q=(p.xz-sole.xz)/(.0107+.22*h);
    return sole.w*exp(-dot(q,q)-h*166.);
 }
 float prop(float3 p,float4 center){
    if(center.w<=0.)return 0.;
    float2 uv=(p.xz-center.xz)/float2(center.w*1.14,center.w*.86);
    return exp(-dot(uv,uv)-max(0.,center.y-p.y)*10.);
 }
 float disc(float2 p,float r){return 1.-smoothstep(r-.005,r+.005,length(p));}
 float screenRound(float2 uv,float2 halfSize,float radius){
    float2 q=abs(uv)-halfSize+radius;
    float d=length(max(q,0.))+min(max(q.x,q.y),0.)-radius;
    return 1.-smoothstep(-.008,.008,d);
 }
 float3 monitor(float2 uv){
    float t=_StudySeconds;
    float3 bg=lerp(float3(.09,.15,.32),float3(.26,.48,.75),uv.y);
    float2 p=(uv-.5)*float2(1.81,1.);
    float3 cream=float3(1,.9,.65);
    float3 aqua=float3(.56,.89,1);
    if(_WorkMode.x>2.5){
      float2 u=p-float2(.15,0);
      float ring=1.-smoothstep(.011,.025,abs(length(u)-.292));
      float mark=max(disc(u-float2(0,-.118),.032),screenRound(u-float2(0,.054),float2(.025,.09),.014));
      return lerp(bg*float3(.97,.66,.62),cream,max(ring,mark));
    }
    if(_WorkMode.x>1.5){
      bg=lerp(bg,float3(.11,.33,.42),.7);
      float2 u=p-float2(.15,0);
      float check=(1.-smoothstep(.023,.044,abs(u.y-(abs(u.x+.074)*.87-.106))))*step(-.21,u.x)*step(u.x,.217);
      float ring=1.-smoothstep(.012,.026,abs(length(u)-.32));
      float halo=saturate(1.-_WorkMode.z*.93)*.125;
      bg+=aqua*halo*exp(-6.*abs(length(u)-.32));
      return lerp(bg,aqua,max(check,ring));
    }
    if(_WorkMode.x>.5){
      bg=lerp(float3(.075,.14,.29),float3(.105,.236,.355),uv.y);
      // The computer has a small screen. Use large silhouettes for file
      // operations, and reserve a tick for a confirmed, complete result.
      for(int j=0;j<3;j++)bg+=disc(p-float2(-.75+j*.104,.36),.027)*(j==0?cream:aqua);
      float2 v=p-float2(.375,-.023);
      float pulse=frac(_WorkMode.z*.84);
      float phase=_WorkMode.y==2.?1.-pulse:pulse;
      float slide=smoothstep(.08,.84,phase);
      float glyph;
      float workTime=_WorkMode.z+.31;
      if(_WorkMode.y==1.||_WorkMode.y==2.){
        glyph=max(screenRound(v-float2(0,-.075),float2(.261,.167),.037),
                  screenRound(v-float2(-.134,.065),float2(.126,.074),.031));
        bg=lerp(bg,float3(.84,.60,.31),glyph);
        float2 sheet=v-float2(-.058*(1.-slide),.243-.346*slide);
        float k=screenRound(sheet,float2(.143,.176),.022)*smoothstep(0.,.088,phase);
        bg=lerp(bg,aqua,k);
        float bars=max(screenRound(sheet-.061*float2(0,1),float2(.087,.014),.009),
                  screenRound(sheet-float2(-.024,-.005),float2(.063,.014),.009));
        bg=lerp(bg,float3(.18,.41,.62),k*bars);
        v.x+=v.y*.114;
        bg=lerp(bg,cream,screenRound(v-float2(0,-.126),float2(.268,.132),.032));
      }else{
        glyph=screenRound(v,float2(.208,.286),.04);
        bg=lerp(bg,aqua*.91,glyph);
        for(int j=0;j<4;j++){
          float lineFill=smoothstep(-.12,.11,.07+frac(workTime*.56)-.24*j);
          float x=.112*lineFill*(j==3?.66:1.);
          float2 local=v-float2(x-.114,.148-.092*j);
          bg=lerp(bg,float3(.16,.38,.55),screenRound(local,float2(max(.001,x),.018),.009)*lineFill);
        }
      }
      for(uint i=0u;i<5u;i++){
        float2 stripUV=float2(p.x+.72-.057*(i%3u),p.y-.193+.113*i);
        float w=frac(.4+.42*i)*.31+.30;
        float limit=(.2+.8*saturate((frac(workTime*.44)*7.-i)*1.55))*w;
        bg+=step(0.,stripUV.x)*step(stripUV.x,limit)*(1.-smoothstep(.014,.027,abs(stripUV.y)))*(i%3u==0?cream*.83:aqua*.7);
      }
      return bg;
    }
    bg+=disc(p-float2(.41,.19),.154)*cream;
    for(int j=0;j<3;j++){
      float y=-.033-.12*j+.055*sin(p.x*5+j*1.9+t*.44)+.027*cos(p.x*8+j-t*.43);
      bg=lerp(bg,lerp(float3(.41,.73,.92),float3(.116,.22,.42),j*.46),1.-smoothstep(y,y+.01,p.y));
    }
    return bg;
 }
 half4 frag(V i):SV_Target{
    if(_Mode==1){
        float2 p=(i.uv-.5)*float2(1.68,1.);
        float3 b=lerp(float3(.985,.945,.854),float3(.66,.72,.852),saturate(length(p-.13)*.9+.32*p.y));
        float2 q=(p+float2(-.04,.36))/float2(.51,.086);
        b-=float3(.24,.245,.19)*exp(-dot(q,q));
        if(_StudyRail.w>.5){
           float3 dusk=lerp(float3(.976,.703,.491),float3(.376,.403,.586),saturate(.19+p.y*.91+length(p)*.56));
           dusk-=float3(.232,.181,.139)*exp(-dot(q,q));
           b=lerp(dusk,dusk*float3(.545,.618,.857),_RailStop.w*.81);
        }
        return half4(SRGBToLinear(b),1);
    }
    if(_Mode==2)return half4(SRGBToLinear(saturate(monitor(i.uv))),1);
    float3 p=i.world;
    if(_Mode==4)return half4(HarbourLight(p),1);
    if(_Mode>=7)return half4(RailLight(p,_Mode>7.5),1);
    if(_Mode==6)return half4(lerp(float3(.026,.038,.044),float3(1.,.471,.093),_StudyRecord),1);
    if(_Mode==5){
        float3 n=normalize(i.normal);
        float3 softBox=normalize(float3(-.36,.81,-.48));
        float diffuse=saturate(dot(n,softBox));
        float shine=pow(saturate(dot(n,normalize(softBox+normalize(_WorldSpaceCameraPos-p)))),18.);
        return half4(i.tint*(float3(.49,.47,.50)+diffuse*float3(.78,.71,.53))+.082*shine,1);
    }
    float3 c;
    [branch] if(_Mode==3)c=SAMPLE_TEXTURE2D(_Color33,sampler_Color33,projectRoom(p,33.).xy).rgb;
    else c=paint(p,i.tint,i.normal);
    float3 bulb=p-_StudyLamp.xyz;
    float glow=_StudyLamp.w*exp(-dot(bulb,bulb)*37.);
    c+=glow*(.36+c)*float3(1.12,.61,.19);
    float sh=ao(p,_WhaleFeet.xyz,.024,.041)*.44+ao(p,_WhaleBody.xyz,.05,.083)*.55+
           ao(p,_WhaleHead.xyz,.05,.07)*.37;
    // Contact at cushion height, independent of the sunlit carpet below.
    if(p.y>.055 && p.y<.079 && p.x<-.326)
       sh+=.65*ao(p,_StudyHip.xyz,.035,.028)+.32*ao(p,_StudyTailSeat.xyz,.029,.02)*_StudyTailSeat.w;
    sh+=.40*(_Palm0.w*ao(p,_Palm0.xyz,.031,.087)+_Palm1.w*ao(p,_Palm1.xyz,.031,.087))
        +.27*(_Pinch0.w*ao(p,_Pinch0.xyz,.017,.039)+_Pinch1.w*ao(p,_Pinch1.xyz,.017,.039));
    if(p.y<.003){
        float feet=max(contact(p,_StudySoleL),contact(p,_StudySoleR));
        float seated=ao(p,_StudyHip.xyz,.024,.010)+.81*_StudyTailSeat.w*ao(p,_StudyTailSeat.xyz,.027,.009);
        sh+=saturate(.92*feet+.78*seated)*(1.-saturate(sh));
        sh+=.49*(prop(p,_StudyToy0)+prop(p,_StudyToy1)+prop(p,_StudyToy2)+prop(p,_StudyToy3));
        float2 tray=max(abs(p.xz-float2(-.025,-.233))-float2(.104,.024),0.)/.014;
        sh+=_StudyTray*.35*exp(-dot(tray,tray));
        float3 q=_WhaleHead.xyz;q.x+=.94*q.y;q.z-=.14*q.y;
        float2 v=(p.xz-q.xz)/float2(.07,.05);
        sh+=.19*exp(-dot(v,v))*saturate(1.-q.y*3.);
    }
    if(_StudyRail.w>.5){
        float3 railCool=lerp(float3(.456,.532,.931),float3(.787,.646,.767),smoothstep(.003,.164,p.y));
        c*=lerp(float3(1,1,1),railCool,_RailStop.w);
        // Keep a warm pool around each of the four brass reading lamps.
        float3 a=p-float3(-.164,.182,.271),b=p-float3(.148,.144,.270);
        float3 d=p-float3(-.40,.174,.006),e=p-float3(-.40,.174,-.26);
        float bright=min(min(dot(a,a),dot(b,b)),min(dot(d,d),dot(e,e)));
        c+=_RailStop.w*exp(-bright*92.)*float3(.14,.064,.018)*(.67+c);
        float passingPost=frac((p.x+_StudyRail.x+.469+.385*(p.z-.18))/.58809375);
        c*=1.-.123*(1.-smoothstep(.007,.059,abs(passingPost-.5)))*saturate((.129-p.y)*13.)*(1.-.8*_RailStop.w);
    }
    return half4(c*(1.-saturate(sh)*float3(.88,.847,.72)),1);
 }
 ENDHLSL
 }
 }
}
