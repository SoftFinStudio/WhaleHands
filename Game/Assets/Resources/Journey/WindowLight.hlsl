// SPDX-License-Identifier: LicenseRef-MITNC-1.0
// Project the actual opening and crossbars onto every receiver. A defocused
// tree canopy and drifting voile partially occlude the left casement.
float SunPatch(float3 w){
    float dy=(.349-w.z)/1.18;
    float2 uv=float2(w.x-.47*dy,w.y+dy);
    float2 wind=float2(.012*sin(_Time.y*.85+uv.y*12),.007*cos(_Time.y+uv.x*24));
    float2 p=(uv+wind)*float2(15,18);
    float cloud=.63*noise(p)+.29*noise(p*2.7)+.08*noise(p*6.6);
    float light=smoothstep(.395,.577,cloud);
    float2 edge=float2(.222,.186)-abs(uv-float2(-.089,.272));
    float frame=smoothstep(-.007,.011,min(edge.x,edge.y));
    float bar=smoothstep(.012,.026,abs(uv.x+.0875));
    float rail=smoothstep(.003,.012,abs(uv.y-.198));
    float grill=1-.38*(1-smoothstep(0,.143,abs(frac((uv.x+.185)/.049)-.5)));
    float right=smoothstep(-.083,-.048,uv.x);
    float lace=lerp(.06,.57,smoothstep(-.28,-.12,uv.x+wind.x));
    float hole=smoothstep(-.052,.029,uv.x+.017*sin(uv.y*25+_Time.y));
    float diffusion=lerp(.083+.17*light,1,hole);
    float canopy=lerp(.09,.96,light);
    float glass=lerp(lerp(.08,lace,light),lerp(.17+.94*canopy,.55+.51*canopy,diffusion),right);
    float front=1-smoothstep(.324,.418,uv.y);
    return frame*glass*front*(.08+.92*bar)*lerp(rail,.95,right)*grill;
}
float WindowReflection(float3 r){
    float2 pane=r.xy/max(.01,r.z)-float2(-.32,.59);
    float spec=(1-smoothstep(.39,.49,abs(pane.x)))*(1-smoothstep(.31,.41,abs(pane.y)));
    return spec*smoothstep(.011,.049,abs(pane.x))*smoothstep(.01,.04,abs(pane.y));
}
