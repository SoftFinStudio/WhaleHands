// SPDX-License-Identifier: LicenseRef-MITNC-1.0
#ifndef WHALE_STUDY_EXPRESSION
#define WHALE_STUDY_EXPRESSION
// Native coordinates of the first 512 x 360 panel of Whale-Expressions.svg.
// The original two eyes, their shading, spacing and reflections are sampled
// directly. The animated lids and mouth are drawn at the current pixel scale.
float4 _WhaleLids;   // lid coverage L/R, brow lift L/R
float4 _WhaleLips;   // half width, opening, curvature, offset
float4 _WhaleTint;   // flush, cheek fullness, tears, dazed
float4 _WhaleDetail; // brow cant, wavering lip, local time, use new face
float fishSoft(float d,float feather){
    return 1.-smoothstep(-feather,feather,d);
}
float fishRound(float2 p,float2 r,float aa){
    return fishSoft((length(p/max(r,.1))-1.)*min(r.x,r.y),aa);
}
float fishStroke(float2 p,float2 a,float2 b,float thickness,float aa){
    float2 v=b-a;
    p-=a+v*saturate(dot(p-a,v)/max(.0001,dot(v,v)));
    return fishSoft(length(p)-thickness,aa);
}
float3 StudyExpression(float3 skin,float2 coord,float oldMood){
    bool classic=_WhaleDetail.w<.5;
    float layer=classic?oldMood:0.;
    float2 p=coord*float2(512.,360.)+float2(-256.,360.);
    float x=abs(p.x);
    float side=p.x>=0.?1.:-1.;
    float aa=clamp(.55*length(fwidth(p)),.65,18.);
    float lid=classic?0.:(side>0.?_WhaleLids.y:_WhaleLids.x);
    float raise=classic?0.:(side>0.?_WhaleLids.w:_WhaleLids.z);
    float brow=(1.-smoothstep(455.,474.,p.y))*smoothstep(411.,433.,p.y);
    float2 faceUV=coord;
    faceUV.y+=brow*(raise+(classic?0.:_WhaleDetail.x*clamp((112.-x)/32.,-1.,1.)))/360.;
    float2 uv=(clamp(faceUV,.002,.998)+float2(fmod(layer,3.),floor(layer/3.)))/float2(3.,4.);
    uv.y=1.-uv.y;
    float4 ink=SAMPLE_TEXTURE2D(_Features,sampler_Features,uv);
    if(classic)return skin*(1.-ink.a)+ink.rgb;
    float cheek=_WhaleTint.y, rose=_WhaleTint.x;
    float cheeks=fishRound(float2(x,p.y)-float2(166.,623.),float2(74.,37.),aa+20.);
    float fullness=cheek*smoothstep(-10.,65.,p.x)*fishRound(p-float2(134.,638.),float2(61.,54.),aa+30.);
    skin=lerp(skin,float3(1.,.59,.56),.21*rose*cheeks);
    skin=lerp(skin,float3(1.,.917,.856),.47*fullness);
    // Blink from the upper eyelid. Never scale the iris vertically or sweep
    // in a different expression by blending complete face tiles.
    float k=clamp(x,52.,206.)-118.;
    float top=490.+.2*k+.00068*k*k;
    float down=566.-.00157*k*k+.027*k;
    float y=lerp(top,down,lid);
    float cutoff=1.-smoothstep(y-6.-aa,y+4.+aa,p.y);
    float erase=max(cutoff,smoothstep(.68,.971,lid));
    float region=smoothstep(460.,476.,p.y)*(1.-smoothstep(602.,613.,p.y));
    float swipe=smoothstep(0.,.064,lid);
    ink*=1.-erase*region*swipe;
    float3 c=skin*(1.-ink.a)+ink.rgb;
    float glint=fishRound(float2(x-109.,p.y-y-7.),float2(23.,14.),aa);
    c=lerp(c,float3(.66,.67,.719),.70*glint*smoothstep(.18,.38,lid)*(1.-smoothstep(.49,.71,lid)));
    float2 d=float2(max(0.,abs(x-128.)-76.+lid*6.),p.y-y);
    float pen=lerp(10.4,7.6,saturate((x-107.)/102.));
    float stroke=fishSoft(length(d)-pen,aa);
    c=lerp(c,float3(.11,.102,.196),stroke*swipe);
    // In a daze the old star rig still moves. A small inner spiral sits
    // inside the familiar eye, preserving the heavy upper contour.
    float daze=_WhaleTint.w;
    if(daze>.001){
        float2 q=float2((x-123.)*side,p.y-546.);
        float theta=atan2(q.y,q.x+.0001)+.82*sin(_WhaleDetail.z*6.);
        float radius=length(q);
        float coil=abs(frac(radius/22.-theta/6.2831853+.22)-.5)*22.;
        float small=fishSoft(coil-3.24,aa)*fishSoft(radius-37.,aa);
        c=lerp(c,float3(.66,.811,.884),.76*daze*small*(1.-swipe*cutoff));
    }
    float wet=_WhaleTint.z;
    if(wet>.001){
        float2 q=float2(x-150.,p.y-594.);
        float slide=(24.+2.*sin(4.*_WhaleDetail.z))*smoothstep(.28,.98,wet);
        float pool=fishRound(q+float2(5.,0.),float2(23.,7.5),aa);
        float trail=fishStroke(q,float2(-2.,-1.),float2(1.,slide),6.1,aa);
        q.y-=slide;
        float droplet=max(fishRound(q,float2(13.,15.),aa),fishRound(q+float2(1.,8.),float2(10.,11.),aa));
        float glass=max(max(.85*pool,droplet),.74*trail)*wet;
        float3 icy=lerp(float3(.572,.704,.838),float3(.81,.916,.967),saturate((q.y+14.)/27.));
        c=lerp(c,icy,.93*glass);
        c=lerp(c,float3(.993,.983,.967),wet*fishRound(q+float2(4.,4.),float2(4.7,4.3),aa));
    }
    // A small brush line can round into a syllable, curl in a smile, or
    // move to the full cheek. The neutral face is deliberately mouthless.
    float w=_WhaleLips.x,h=_WhaleLips.y;
    if(w>.001){
        float2 q=p-float2(_WhaleLips.w,638.+2.5*cheek);
        float u=clamp(q.x/max(w,.1),-1.,1.);
        float bow=_WhaleLips.z*(.38-u*u);
        bow+=_WhaleDetail.y*sin(u*5.3+_WhaleDetail.z*9.);
        float2 edge=float2(q.x-u*w,q.y-bow);
        float lipStroke=fishSoft(length(edge)-2.62,aa);
        float2 ellipse=float2(q.x,q.y-bow*.32);
        float oval=fishRound(ellipse,float2(w,h)+1.7,aa);
        float plump=smoothstep(1.,5.5,h);
        float form=lerp(lipStroke,oval,plump)*smoothstep(.1,4.,w);
        float3 outline=lerp(float3(.52,.292,.279),float3(.607,.318,.312),plump);
        c=lerp(c,outline,form);
        float3 blush=lerp(float3(.836,.476,.451),float3(.962,.671,.616),saturate(q.y*.036+.56));
        c=lerp(c,blush,fishRound(ellipse,max(float2(.25,.25),float2(w,h)-1.93),aa)*plump);
        if(cheek>.001){
            float dy=clamp(q.y,-17.,17.);
            float cut=length(float2(q.x-w-1.-dy*dy*.022,q.y-dy));
            c=lerp(c,outline,fishSoft(cut-2.58,aa)*cheek);
        }
    }
    return c;
}
#endif
