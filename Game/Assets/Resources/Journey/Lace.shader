// SPDX-License-Identifier: LicenseRef-MITNC-1.0
Shader "ArPet/Lace" {
Properties {_Finish("Finish",Float)=6}
SubShader {
    Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+10"}
    Pass {
        Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
        HLSLPROGRAM
        #pragma vertex vert
        #pragma fragment frag
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        float4 _TripLight;
        struct V{float4 clip:SV_POSITION;float2 uv:TEXCOORD0;float3 n:TEXCOORD1;float3 w:TEXCOORD2;};
        V vert(float3 p:POSITION,float3 n:NORMAL,float2 uv:TEXCOORD0){
            V o;o.w=TransformObjectToWorld(p);o.clip=TransformWorldToHClip(o.w);
            o.uv=uv;o.n=TransformObjectToWorldNormal(n);return o;
        }
        float thread(float x,float width){
            float aa=max(.001,fwidth(x)*.68);
            return 1-smoothstep(width-aa,width+aa,abs(x));
        }
        float rnd(float2 p){
            float3 x=frac(p.xyx*float3(.128,.117,.138));
            x+=dot(x,x.yzx+31);return frac((x.x+x.y)*x.z);
        }
        float leaf(float2 q,float angle){
            float c=cos(angle),s=sin(angle);
            float2 v=float2(c*q.x+s*q.y,c*q.y-s*q.x);
            float body=abs(v.y)+.052*pow(abs(v.x)*8.3,1.58);
            return (1-smoothstep(.034,.064,body))*(.78+.22*sin((abs(v.y)*.67-v.x)*168));
        }
        float spray(float2 q){
            float r=length(q),a=atan2(q.y,q.x);
            float lobes=cos(5*a+.9*r);
            float redge=.134+.039*lobes;
            float outer=thread(r-redge,.022)+thread(r-.64*redge,.016);
            return saturate(outer*.78+thread(r-.038,.031)+.27*step(r,redge));
        }
        half4 frag(V i):SV_Target{
            float2 uv=i.uv;
            float2 cell=uv*float2(4.1,4.68);
            cell+=.062*sin(cell.yx*5.64)+.023*cos(cell*7.2)+.007*cos(cell.yx*47);
            float row=floor(cell.y);
            cell.x+=row*.5;
            float2 q=frac(cell)-.5;
            float r=length(q),a=atan2(q.y,q.x);
            float selvedge=thread(min(uv.x,1-uv.x)-.007,.006);
            float vine=thread(r-.438-.026*sin(4*a),.012)+.55*thread(r-.404-.019*sin(4*a),.007);
            float2 branch=float2(frac(a*1.27324+.5)-.5,r-.363);
            float foliage=leaf(branch*float2(.59,1),-.34)+leaf(float2(branch.x*.60,branch.y+.09),.42);
            float centre=spray(q+.028*float2(sin(3*a)*r,cos(4*a)*r));
            float outer=spray((abs(q)-.5)*.91);
            float rim=thread(uv.y-.008,.004)+thread(uv.y-.016,.002)+thread(uv.y-.062,.003);
            float cord=thread(uv.y-.039+.014*sin(uv.x*151),.006)+thread(uv.y-.039-.014*sin(uv.x*151),.004);
            float lobes=thread(frac(uv.x*24)-.5,.05)*step(uv.y,.06);
            float grain=rnd(floor(uv*float2(590,479)));
            float2 warp=frac(float2(uv.x+uv.y,uv.x-uv.y)*117)-.5;
            float fine=thread(warp.x,.055)+thread(warp.y,.064);
            float lace=saturate(vine*.78+centre*.9+foliage*.75+outer*.84+rim+cord*.75+lobes*.41+selvedge);
            float3 n=normalize(i.n);
            float translucency=abs(dot(n,normalize(_WorldSpaceCameraPos.xyz-i.w)));
            float light=saturate(dot(n,normalize(float3(-.83,.12,-.49))));
            float edge=smoothstep(-.11,.055,i.w.x);
            float pleat=lerp(.09,.52,light)*(.83+.17*sin(uv.x*97+uv.y*6));
            float3 col=(pleat+.147*edge+.096*grain)*float3(1.0,.928,.81);
            float open=1-.24*smoothstep(.61,.88,uv.x);
            float alpha=.036+.102*fine+.10*(1-translucency)+lace*(.39+.48*grain)*open;
            return half4(col*_TripLight.rgb,saturate(alpha));
        }
        ENDHLSL
    }
}
}
