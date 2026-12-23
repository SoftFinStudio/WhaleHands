// SPDX-License-Identifier: LicenseRef-MITNC-1.0
#ifndef ARPET_STUDY_TWILIGHT_INCLUDED
#define ARPET_STUDY_TWILIGHT_INCLUDED
float4 _StudyRail;  // travelled distance, wheel speed, destination, train active
float4 _RailStop;   // seconds on leg, platform approach, clock, night

float RailRandom(float n){
    n=frac(n*.1031);
    n*=n+33.33;
    return frac(n*(n+n));
}
float RailNoise(float x){
    float f=frac(x);
    return lerp(RailRandom(floor(x)),RailRandom(floor(x)+1.),f*f*(3.-2.*f));
}
float RailOval(float2 q,float2 radii){
    float a=length(q/radii);
    return 1.-smoothstep(.91,1.09,a);
}
float RailRidge(float x){
    return .48*RailNoise(6.*x)+.29*RailNoise(14.*x+.25)
          +.16*RailNoise(39.*x+.14)+.07*RailNoise(104.*x+4.8);
}
// The open sea seen above the embankment. Use a common plane for the
// three main windows, so the sun stays behind one mullion during an orbit.
float3 RailLight(float3 world,bool side){
    float t=_RailStop.z;
    float night=_RailStop.w;
    float distanceRail=_StudyRail.x;
    float3 ray=world-_WorldSpaceCameraPos;
    float2 viewSlope=side?ray.zy/max(.10,-ray.x):ray.xy/max(.10,ray.z);
    float2 sight=clamp(viewSlope-(side?float2(.79,-.31):float2(-.185,-.16)),-.86,.86);
    float2 pane=side?world.zy+float2(.426,0.):world.xy;
    float2 sky=pane+sight*float2(.12,.050);
    float2 sea=pane+sight*float2(.056,.028);
    const float horizon=.163;
    float skyV=sky.y-horizon;
    float3 yellow=lerp(float3(1.,.705,.467),float3(.881,.411,.42),night);
    float3 peach=lerp(float3(.994,.572,.456),float3(.412,.366,.591),night);
    float3 cobalt=lerp(float3(.324,.384,.641),float3(.078,.129,.316),night);
    float3 c=lerp(yellow,peach,smoothstep(.0,.046,skyV));
    c=lerp(c,cobalt,smoothstep(.025,.101,skyV+night*.015));
    float2 sunAt=float2(-.042-.004*night,.202-.056*night);
    float ds=length(sky-sunAt);
    float2 moon=sky-float2(.016,.226);
    c+=float3(.223,.194,.127)*exp(-18.*ds)*(1.-night);
    c+=float3(.207,.15,.129)*exp(-36.*length(moon))*night;
    float2 stars=sky*87.;
    float starId=floor(stars.x)+127.*floor(stars.y)+221.;
    float starPhase=RailRandom(starId);
    float2 starOffset=.14+.72*float2(RailRandom(starId+376.),RailRandom(starId+195.));
    float star=1.-smoothstep(.009,.073,length(frac(stars)-starOffset));
    c+=step(.64,starPhase)*star*night*saturate((skyV-.021)*19.)*(.67+.27*sin(t*2.1+starPhase*36.));
    c=lerp(c,float3(1.,.996,.805),(1.-smoothstep(.0180,.0187,ds))*(1.-smoothstep(.34,.67,night)));
    float crescent=(1.-smoothstep(.0106,.0112,length(moon)))*
                   smoothstep(.0092,.0099,length(moon-float2(.0033,.0033)));
    c=lerp(c,float3(1.,.962,.812),crescent*smoothstep(.51,.79,night));
    // Streaks of sunset, warmed along their lower edge.
    [unroll] for(int k=0;k<4;k++){
        float run=sky.x+.004*t*(.65+k*.159)+distanceRail*.008+k*1.765;
        float ix=floor(run/.312);
        float2 q=float2(frac(run/.312)*.312-.156,skyV-.026-k*.016-.014*RailRandom(ix+k*43.+7.));
        q.x+=.042*(RailRandom(ix+32.)-.5);
        q.y+=.0017*sin(41.*q.x+k);
        float bank=max(RailOval(q,float2(.081,.0023)),
                   max(RailOval(q-float2(-.013,.0012),float2(.043,.0044)),
                       RailOval(q-float2(.038,.0031),float2(.029,.0051))));
        float3 tint=lerp(float3(1.,.804,.66),float3(.937,.585,.529),smoothstep(-.0017,.0024,q.y));
        c=lerp(c,lerp(tint,float3(.44,.399,.56),night),bank*(.64-night*.33));
    }
    // The two island chains move by different amounts. Break the crest up
    // with large and small ridges, then add sparse warm fishing lights.
    float2 coast=pane+sight*float2(.085,.035);
    [unroll] for(int j=0;j<2;j++){
        float x=coast.x+(j==0?.028:.064)*distanceRail+j*5.72;
        float ridge=RailRidge(x);
        float h=horizon-.014+ridge*(j==0?.049:.036);
        float3 rock=lerp(float3(.596,.433,.529),float3(.313,.344,.467),float(j));
        rock+=float3(.172,.09,.062)*smoothstep(h-.008,h,coast.y);
        rock*=lerp(float3(1.,1.,1.),float3(.446,.456,.667),night);
        c=lerp(c,rock,1.-smoothstep(h-.0003,h+.00054,coast.y));
        float cell=x*270.;
        float windowY=coast.y-horizon-RailRandom(floor(cell)+81.)*.0043;
        float lamps=step(.7,RailRandom(floor(cell)))*step(horizon+.003,h)*
              RailOval(float2(frac(cell)-.5,windowY),float2(.158,.00065));
        c+=lamps*float3(1.,.625,.216)*(.25+.75*night);
    }
    float depth=horizon-sea.y;
    float3 water=lerp(float3(.731,.542,.546),float3(.208,.375,.522),smoothstep(0.,.051,depth));
    water=lerp(water,water*float3(.36,.373,.594),night);
    float2 ripple=float2(sea.x+distanceRail*.095,sea.y);
    float r=sin(ripple.y*2325.+.88*sin(ripple.x*103.+t)+.85*t);
    float glint=RailNoise(110.*ripple.x+t+floor(ripple.y*348.)*6.87);
    float sheen=smoothstep(.3,.95,r)*smoothstep(.26,.869,glint);
    float fromSun=abs(sea.x-lerp(sunAt.x,.016,night)+.019*(glint-.5));
    float gold=exp(-fromSun*38.);
    water+=float3(.954,.61,.222)*(.32+sheen*.78)*gold*(1.-.46*night);
    water+=float3(.268,.207,.23)*sheen*.58;
    c=lerp(c,water,smoothstep(-.0003,.0004,depth));
    // Faint warm carriage reflection off the inner face of the glass.
    float reflection=frac((pane.x-.51*pane.y)*5.6);
    c+=float3(.057,.049,.037)*(1.-smoothstep(.014,.055,abs(reflection-.5)));
    return SRGBToLinear(saturate(c));
}
#endif
