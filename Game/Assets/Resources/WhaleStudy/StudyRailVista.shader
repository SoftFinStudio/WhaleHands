// SPDX-License-Identifier: LicenseRef-MITNC-1.0
Shader "ArPet/Whale/StudyRailVista" {
 Properties { [HideInInspector] _Window("Window",Float)=1 }
 SubShader {
    Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry-60" }
    Pass {
        Cull Off ZWrite On
        Stencil { Ref [_Window] ReadMask 3 Comp Equal Pass Keep }
        HLSLPROGRAM
        #pragma target 3.5
        #pragma vertex vert
        #pragma fragment frag
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
        float4 _RailStop;
        struct V {
            float4 p:SV_POSITION;
            float4 c:TEXCOORD0;
            float3 n:TEXCOORD1;
            float3 q:TEXCOORD2;
        };
        V vert(float4 p:POSITION,float3 n:NORMAL,half4 c:COLOR){
            V o;
            o.q=TransformObjectToWorld(p.xyz);
            o.p=TransformWorldToHClip(o.q);
            o.c=c;o.n=TransformObjectToWorldNormal(n);
            return o;
        }
        half4 frag(V i):SV_Target{
            float night=_RailStop.w;
            float3 normal=normalize(i.n);
            float sun=saturate(dot(normal,normalize(float3(-.64,.8,.17))));
            float3 fill=lerp(float3(.87,.765,.785),float3(.38,.432,.64),night);
            float3 c=i.c.rgb*(fill+float3(.285,.217,.167)*sun);
            float air=saturate(max(i.q.z-.32,-i.q.x-.42)*2.6);
            float3 haze=lerp(float3(.87,.542,.501),float3(.225,.252,.49),night);
            c=lerp(c,haze,air*.45);
            c=lerp(c,i.c.rgb*(1.09+.16*night),i.c.a);
            return half4(SRGBToLinear(saturate(c)),1);
        }
        ENDHLSL
    }
 }
}
