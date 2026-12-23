// SPDX-License-Identifier: LicenseRef-MITNC-1.0
Shader "ArPet/Whale/Cel"
{
 Properties {
  _Mood("Expression",Float)=0
  _Kind("Surface",Float)=0
  _Silk("Silk",2D)="white"{}
  _Eyes("Eyes",2D)="white"{}
  _Flat("Flat",2D)="white"{}
 }
 SubShader {
  Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry"}
  HLSLINCLUDE
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
  #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
  TEXTURE2D(_Silk); SAMPLER(sampler_Silk);
  TEXTURE2D(_Eyes); SAMPLER(sampler_Eyes);
  TEXTURE2D(_Flat); SAMPLER(sampler_Flat);
  CBUFFER_START(UnityPerMaterial)
   float _Kind, _Mood;
  CBUFFER_END
  struct App { float4 p:POSITION; float3 n:NORMAL; float4 c:COLOR; float2 uv:TEXCOORD0; float3 orig:TEXCOORD1; };
  struct V { float4 p:SV_POSITION; float3 n:TEXCOORD0; float4 c:COLOR; float2 uv:TEXCOORD1; float3 orig:TEXCOORD2; };
  V mainVert(App a){
   V o;o.p=TransformObjectToHClip(a.p.xyz);o.n=TransformWorldToViewDir(TransformObjectToWorldNormal(a.n));
   o.c=a.c;o.uv=a.uv;o.orig=a.orig;return o;
  }
  V outlineVert(App a){
   V o=mainVert(a);
   float3 world=TransformObjectToWorld(a.p.xyz);
   o.p=TransformWorldToHClip(world+TransformObjectToWorldNormal(a.n)*.00033);
   return o;
  }
  half4 ink(V i):SV_Target{return half4(.008,.009,.028,1);}
  half4 shade(V i):SV_Target {
   float3 n=normalize(i.n);
   float d=dot(n,normalize(float3(-.38,.64,.72)));
   float3 c=i.c.rgb;
   if(i.uv.x>1.5)c=SAMPLE_TEXTURE2D(_Silk,sampler_Silk,float2(i.uv.x-2,1.-i.uv.y)).rgb;
   float3 shadow=c*float3(.55,.575,.715)+float3(.016,.016,.04);
   float3 med=c*float3(.775,.786,.861)+float3(.012,.012,.031);
   float3 color=lerp(lerp(shadow,med,smoothstep(-.34,-.19,d)),c,smoothstep(.10,.25,d));
   float soft=dot(n,normalize(float3(-.48,.72,.68)));
   color*=.902+.126*soft;
   color+=float3(.07,.094,.153)*smoothstep(.71,.99,1.-abs(n.z))*smoothstep(.12,.58,d);
   float spec=saturate(dot(n,normalize(float3(-.35,.55,1.5))));
   color+=float3(.051,.068,.094)*pow(spec,16.)+float3(.016,.023,.035)*pow(spec,56.);
   if(_Kind==2){
    float3 p=i.orig;float ax=abs(p.x);
    if(p.z>102.&&p.z<126.&&p.y< -8.){
     float dz=p.z-114.+.006*p.x*p.x-.038*p.x;
     float ed=abs(dz+.26*sin(p.x*1.23)),rx=p.x-.38*dz;
     float brush=min(min(abs(rx+2.)/3.32,abs(rx-2.75)/.65),min(abs(rx+14.25)/1.37,abs(rx-14.74)/2.18));
     float island=smoothstep(.03,.45,-dz*.15+.52+.38*cos(rx*1.2));
     color=lerp(color,float3(.45,.71,.88),(.22+.15*island)*(1.-smoothstep(.81,1.1,brush*brush+ed*ed*.36))*smoothstep(8.,18.,-p.y));
    }
    if(i.uv.y>.49){
     float edge=p.z-(85.18+.025*(ax-43.)*(ax-43.)+.35*cos(ax*1.52));
     color=lerp(color,float3(.77,.863,.956)*(.91+.12*soft),1.-smoothstep(-.25,.125,edge));
    }
   }
   if(_Kind==1){
    float2 uv=(clamp(i.uv,.002,.998)+float2(fmod(_Mood,3.),floor(_Mood/3.)))/float2(3.,4.);
    uv.y=1.-uv.y;
    float4 decal=lerp(SAMPLE_TEXTURE2D(_Flat,sampler_Flat,uv),SAMPLE_TEXTURE2D(_Eyes,sampler_Eyes,uv),.62);
    color=lerp(c,float3(.899,.669,.622),.45*(1.-smoothstep(-.29,-.19,d)));
    color=lerp(color,decal.rgb,decal.a);
   }
   return half4(SRGBToLinear(saturate(color)),1);
  }
  ENDHLSL
  Pass {
   Name "WhaleInk" Tags{"LightMode"="SRPDefaultUnlit"}
   Cull Front ZWrite On
   HLSLPROGRAM
   #pragma vertex outlineVert
   #pragma fragment ink
   ENDHLSL
  }
  Pass {
   Name "WhaleCel" Tags{"LightMode"="UniversalForward"}
   Cull Back ZWrite On
   HLSLPROGRAM
   #pragma vertex mainVert
   #pragma fragment shade
   ENDHLSL
  }
 }
}
