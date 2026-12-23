// SPDX-License-Identifier: LicenseRef-MITNC-1.0
Shader "ArPet/Journey/Veil" {
 Properties {
    _BaseColor ("Tint",Color)=(1,1,1,1)
    _MainTex ("Texture",2D)="white"{}
    _Finish ("Finish",Float)=6
    _Edge ("Iridescence",Float)=0
 }
 SubShader {
    Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
    Pass {
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        HLSLPROGRAM
        #pragma vertex vert
        #pragma fragment frag
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_MainTex);SAMPLER(sampler_MainTex);
        CBUFFER_START(UnityPerMaterial)
        float4 _BaseColor;float _Finish,_Edge;
        CBUFFER_END
        struct V {float4 clip:SV_POSITION;float2 uv:TEXCOORD0;float3 world:TEXCOORD1;float3 normal:TEXCOORD2;};
        V vert(float3 p:POSITION,float2 uv:TEXCOORD0,float3 n:NORMAL){
            V o;o.world=TransformObjectToWorld(p);o.clip=TransformWorldToHClip(o.world);
            o.uv=uv;o.normal=TransformObjectToWorldNormal(n);return o;
        }
        half4 frag(V i):SV_Target{
            float4 col=_BaseColor*SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv);
            float3 n=normalize(i.normal);
            float rim=1-abs(dot(n,normalize(_WorldSpaceCameraPos.xyz-i.world)));
            float sheen=pow(saturate(dot(n,normalize(float3(-.55,.75,-.5)))),58);
            col.a=saturate(col.a+_Edge*(rim*rim+sheen));
            col.rgb+=_Edge*((.5+.5*sin(n.y*9+float3(0,2,4)))*rim+sheen);
            return col;
        }
        ENDHLSL
    }
 }
}
