// SPDX-License-Identifier: LicenseRef-MITNC-1.0
#ifndef ARPET_STUDY_HARBOUR_INCLUDED
#define ARPET_STUDY_HARBOUR_INCLUDED

// The window is a recess in the west wall. Sightlines to the distant
// headlands, lighthouse and boat have different parallaxes. Occlusion by
// curtains, joinery, pendants and the character comes from actual geometry.
float _StudySeconds;
float _StudyRecord;
float HarbourHash(float n) { return frac(sin(n*37.11+7.13)*6151.917); }
float HarbourBlob(float2 p,float2 r,float edge) {
    return 1.-smoothstep(1.-edge,1.+edge,length(p/r));
}
float LandProfile(float x,float seed){
    return .028*sin(6.*x+seed)+.017*cos(18.*x+seed*.92)+.007*sin(38.*x)+.003*cos(88.*x+seed);
}
float3 HarbourLight(float3 world) {
    float t=_StudySeconds;
    float3 ray=world-_WorldSpaceCameraPos;
    float2 slope=ray.zy/max(.09,-ray.x);
    float2 sight=clamp(slope-float2(.83,-.38),float2(-.81,-.53),float2(.8,.52));
    float2 pane=(world.zy-float2(-.223,.073))/float2(.252,.181);
    float2 far=pane+float2(.17,.236)*sight;
    float2 mid=pane+float2(.102,.142)*sight;
    float2 nearWater=pane+float2(.047,.066)*sight;
    float2 sun=float2(.326,.709);
    float3 apricot=float3(1.,.877,.699),blue=float3(.463,.749,.876);
    float3 c=lerp(apricot,blue,smoothstep(.39,.998,far.y));
    float glow=length((far-sun)*float2(1.39,1.));
    c+=float3(.171,.134,.084)*exp(-4.6*glow);
    c=lerp(c,float3(1.,.992,.903),1.-smoothstep(.072,.081,glow));
    // Slow cloud banks, with a narrow reflected edge on the light side.
    [unroll] for(int j=0;j<3;j++){
        float2 p=far-float2(frac(.745+j*.52+t*(.0036+j*.00055))*1.86-.43,.63+j*.103);
        float cloud=HarbourBlob(p,float2(.187,.020),.26);
        cloud=max(cloud,HarbourBlob(p-float2(-.026,.018),float2(.069,.043),.23));
        cloud=max(cloud,HarbourBlob(p-float2(.054,.013),float2(.074,.026),.31));
        c=lerp(c,float3(1.,.955,.866),.52*cloud);
    }
    float ridge=.498+LandProfile(far.x,3.)+.059*cos(far.x*7.5);
    c=lerp(c,float3(.663,.774,.828),1.-smoothstep(ridge-.01,ridge+.01,far.y));
    ridge=.444+LandProfile(mid.x,7.)+.075*cos(6.9*mid.x-.35);
    c=lerp(c,float3(.473,.647,.723),1.-smoothstep(ridge-.006,ridge+.006,mid.y));
    const float horizon=.409;
    float down=horizon-mid.y;
    float3 water=lerp(float3(.62,.84,.88),float3(.21,.603,.714),smoothstep(-.017,.42,down));
    float ripple=sin(199.*mid.y+4.*sin(12.*mid.x+.71*t)-t);
    water+=.037*ripple+.023*cos(168.*mid.y+2.*t+2.*cos(mid.x*24.));
    float path=exp(-abs(mid.x-sun.x-.027*ripple)*10.9);
    float2 grid=float2(15.*mid.x,97.*mid.y);
    float k=floor(grid.y);
    float white=HarbourBlob(float2(frac(grid.x+.19*t+HarbourHash(k))-.5,frac(grid.y+.079*sin(t))-.5),float2(.17,.096),.62);
    water=lerp(water,float3(1.,.944,.77),saturate(path*(.41+.22*ripple)+white*(.18+.5*path)));
    c=lerp(c,water,smoothstep(-.006,.006,down));
    // A low promontory with a red-capped beacon.
    float2 coast=mid-float2(.675,.397);
    float hill=-.069+.159*smoothstep(-.164,.074,coast.x)+.46*LandProfile(mid.x,1.4);
    float foundation=-.076+.009*sin(13.*mid.x)+.007*sin(46.*mid.x);
    float land=smoothstep(foundation-.003,foundation+.003,coast.y)*(1.-smoothstep(hill-.004,hill+.004,coast.y));
    c=lerp(c,lerp(float3(.281,.445,.543),float3(.55,.679,.581),smoothstep(-.065,.07,coast.y)),land);
    float2 tower=coast-float2(.033,.067);
    float w=.019-.048*tower.y;
    float body=(1.-smoothstep(w-.002,w+.002,abs(tower.x)))*smoothstep(-.031,-.022,tower.y)*(1.-smoothstep(.119,.124,tower.y));
    float3 chalk=lerp(float3(1.,.941,.802),float3(.704,.709,.695),smoothstep(-.003,.007,tower.x));
    float band=1.-smoothstep(.006,.009,abs(tower.y-.072));
    c=lerp(c,lerp(chalk,float3(.898,.4,.206),band),body);
    float roof=max(abs(tower.x)*1.09+tower.y-.15,.123-tower.y);
    c=lerp(c,float3(.78,.336,.216),1.-smoothstep(-.001,.002,roof));
    c+=float3(.31,.2,.071)*HarbourBlob(tower-float2(0,.109),float2(.019,.021),.74);
    // The skiff moves very slowly. Keep it inside the lower panes without
    // accumulating a floating-point drift over a long session.
    float2 boat=nearWater-float2(.357+.195*sin(t*.045),.236+.006*sin(1.74*t));
    float sail=1.-smoothstep(-.001,.003,max(max(-boat.x+.001,boat.x+boat.y*.42-.045),max(.021-boat.y,boat.y-.102)));
    sail+=1.-smoothstep(-.001,.003,max(max(boat.x+.003,-boat.x+boat.y*.41-.037),max(.02-boat.y,boat.y-.078)));
    c=lerp(c,float3(1.,.953,.825),saturate(sail));
    float hull=1.-smoothstep(-.002,.002,max(abs(boat.x)+.004-.73*boat.y-.034,abs(boat.y-.008)-.008));
    c=lerp(c,float3(.565,.282,.188),hull);
    c+=float3(.16,.13,.076)*HarbourBlob(boat+float2(.0,.012),float2(.071,.005),.76);
    float reflection=.045+.034*pow(saturate(dot(normalize(ray),float3(0,0,1))),4.);
    return SRGBToLinear(saturate(lerp(c,float3(1.,.943,.884),reflection)));
}
#endif
