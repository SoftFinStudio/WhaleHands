// SPDX-License-Identifier: LicenseRef-MITNC-1.0
Shader "ArPet/Whale/StudyToy"
{
 Properties {
  _BaseColor("Paint", Color)=(1,1,1,1)
  _Kind("Material", Float)=0
  _Finish("Finish", Float)=0
 }
 SubShader {
  Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
  HLSLINCLUDE
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
  #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
  CBUFFER_START(UnityPerMaterial)
   float4 _BaseColor;
   float _Kind, _Finish;
  CBUFFER_END
  float4 _StudyLamp;
  struct A {float3 p:POSITION; float3 n:NORMAL; float4 c:COLOR; float2 uv:TEXCOORD0;};
  struct V {float4 pos:SV_POSITION; float3 n:TEXCOORD0;float3 p:TEXCOORD1;float4 c:COLOR;float finish:TEXCOORD2;float3 local:TEXCOORD3;};
  V ToyVertex(A i){
   V o;
   o.n=TransformObjectToWorldNormal(i.n);
   o.p=TransformObjectToWorld(i.p); o.local=i.p;
   o.pos=TransformWorldToHClip(o.p);
   o.c=i.c;o.finish=i.uv.x;
   return o;
  }
  V edge(A i){
   V o=ToyVertex(i);
   o.pos=TransformWorldToHClip(o.p+o.n*(_Kind==4?.000064:.000175));
   return o;
  }
  half4 ink(V i):SV_Target {return half4(.043,.026,.058,1);}
  half4 frag(V i):SV_Target {
   float3 n=normalize(i.n);
   float3 v=normalize(_WorldSpaceCameraPos.xyz-i.p);
   float3 l=normalize(float3(-.45,.76,-.35));
   float3 base=_Kind==4?i.c.rgb:_Kind==5?SRGBToLinear(i.c.rgb):_BaseColor.rgb;
   float3 c=LinearToSRGB(max(base,0.));
   if(_Kind==4) c=lerp(c,float3(.88,.84,.78),.19)*.91;
   else if(_Kind==0 || _Kind==3)c=lerp(c,float3(.91,.78,.66),.095);
   float h=saturate(dot(n,normalize(v+l)));
   float rim=1.-saturate(dot(v,n));
   float d=dot(n,l);
   float3 shade=lerp(lerp(float3(.51,.52,.67),float3(.78,.77,.85),smoothstep(-.39,-.17,d)),
                     float3(1.,.976,.94),smoothstep(.12,.37,d));
   float gloss=.21;
   if (_Kind==1 || _Kind==2) {
    float2 b=_Kind==1?i.local.xz:i.local.yx;
    float grain=sin(b.y*1630.+sin(b.x*87.+b.y*408.)*.87+8.*sin(b.x*12.));
    c*=.98+.029*grain; gloss=.037;
   }
   if (_Kind==5) {
    // Fixed room light and a narrow reflection from the window on the five tubes.
    if (i.finish<1.5){
      float3 r=reflect(-v,n);
      float a=saturate(dot(normalize(r.xz+1e-6),normalize(float2(-.48,.81))));
      c=lerp(c,float3(.98,.93,.84),.35*pow(a,17.)+.48*pow(a,84.));
      gloss=.3;
    } else if (i.finish<2.5) gloss=.08;
    c*=sqrt(saturate(i.c.a));
   }
   c=c*shade*(.97+.08*d)+float3(.028,.026,.055);
   c+=float3(.97,.88,.76)*gloss*(pow(h,42)+.7*pow(h,163));
   c+=float3(.076,.096,.149)*pow(rim,3.)*saturate(d+.28);
   c*=lerp(.8,1.,smoothstep(.001,.009,i.p.y));
   float3 lightDir=_StudyLamp.xyz-i.p;
   float glow=_StudyLamp.w/(1.+dot(lightDir,lightDir)*80.);
   c+=float3(.23,.125,.043)*glow*saturate(.34+dot(n,normalize(lightDir+1e-6)));
   if (_Kind==6) {
    float centre=1.-smoothstep(.003,.04,abs(i.local.y+.01));
    c=lerp(c,lerp(float3(1,.74,.36),float3(1,.942,.686),centre),_StudyLamp.w*.96);
   }
   if (_Kind==7) c=lerp(float3(.73,.69,.61),float3(1,.98,.81),_StudyLamp.w);
   return half4(SRGBToLinear(saturate(c)),1.);
  }
  ENDHLSL
  Pass {
   Tags {"LightMode"="SRPDefaultUnlit"}
   Cull Front ZWrite On
   HLSLPROGRAM
   #pragma vertex edge
   #pragma fragment ink
   ENDHLSL
  }
  Pass {
   Tags {"LightMode"="UniversalForward"}
   Cull Back ZWrite On
   HLSLPROGRAM
   #pragma vertex ToyVertex
   #pragma fragment frag
   ENDHLSL
  }
 }
}
