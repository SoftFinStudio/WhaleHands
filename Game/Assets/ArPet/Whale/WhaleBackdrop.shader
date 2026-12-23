// SPDX-License-Identifier: LicenseRef-MITNC-1.0
Shader "ArPet/Whale/Backdrop" {
 SubShader {
  Tags{"RenderPipeline"="UniversalPipeline" "Queue"="Background"}
  Pass {
   ZWrite Off Cull Off
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
   float4 _ShoeL,_ShoeR,_CurlL,_CurlR,_Hip,_Skull;
   struct V{float4 position:SV_POSITION;float2 screen:TEXCOORD0;};
   V vert(float4 p:POSITION){V v;v.position=TransformObjectToHClip(p.xyz);v.screen=TransformWorldToView(TransformObjectToWorld(p.xyz)).xy;return v;}
   float shade(float2 uv,float4 mark,float2 size,float decay){
    float2 delta=(uv-mark.xy)/(size+max(0.,mark.z)*float2(.19,.12));
    return exp(-dot(delta,delta)-decay*max(0.,mark.z));
   }
   half4 frag(V i):SV_Target{
    float2 uv=i.screen;
    float3 c=lerp(float3(.82,.872,.966),float3(.987,.992,1),smoothstep(-.18,.09,-uv.y));
    c+=float3(.021,.008,0)*max(0.,.8-abs(uv.x+.18)*3.);
    float sh=shade(uv,_ShoeL,float2(.011,.003),115)*.42+shade(uv,_ShoeR,float2(.011,.003),115)*.42;
    sh+=shade(uv,_Hip,float2(.047,.009),21)*.29+shade(uv,_Skull,float2(.053,.013),36)*.28;
    sh+=shade(uv,_CurlL,float2(.026,.006),60)*.24+shade(uv,_CurlR,float2(.026,.006),60)*.24;
    return half4(SRGBToLinear(saturate(c-sh*float3(.72,.65,.47))),1);
   }
   ENDHLSL
  }
 }
}
