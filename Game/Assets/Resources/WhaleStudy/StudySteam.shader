// SPDX-License-Identifier: LicenseRef-MITNC-1.0
Shader "ArPet/Whale/StudySteam"
{
    Properties {
        _Portion ("Remaining",Range(0,1))=1
        _Seconds ("Seconds",Float)=0
    }
    SubShader {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass {
            Name "Steam"
            Tags {"LightMode"="UniversalForward"}
            Cull Off ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex SteamVertex
            #pragma fragment SteamFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Portion,_Seconds;
            CBUFFER_END
            struct V {float4 clip:SV_POSITION;float4 data:TEXCOORD0;};
            V SteamVertex(float3 p:POSITION,float4 data:TEXCOORD0){
                V o;
                float left=3*_Portion;
                float t=saturate(left);
                float rise=.017+.012*saturate(left-1)+.015*saturate(left-2);
                p.y=lerp(.002,rise,t)-.006*length(p.xz)/.023;
                p.xz*=.37+.63*sqrt(_Portion);
                p.xz-=float2(.010,.006)*(1-smoothstep(1.,2.42,left));
                float3 world=TransformObjectToWorld(p);
                float scale=length(TransformObjectToWorldDir(float3(0,1,0),false));
                float3 towards=normalize(_WorldSpaceCameraPos.xyz-world);
                float3 across=normalize(cross(float3(0,1,0),towards)+float3(.00001,0,0));
                float3 up=normalize(float3(0,1,0)+float3(-.11,.0,.036));
                world+=scale*(across*(.021*data.x)+up*(.071*data.w*data.y));
                o.clip=TransformWorldToHClip(world);
                o.data=data;
                return o;
            }
            half4 SteamFragment(V i):SV_Target{
                float x=i.data.x,y=i.data.y;
                float phase=i.data.z;
                float t=_Seconds*(.74+.27*i.data.w);
                // Two soft, drifting filaments. Advection moves the warm curls
                // upwards with no spawning edge or loop reset.
                float drift=(.11+.24*y)*sin(7.6*y-2.2*t+phase)+.12*sin(12.2*y-3.2*t+phase*1.68);
                float wave=sin(6.3*y-1.9*t+phase*.79);
                float width=.093+.18*y+.034*wave;
                float d=(x-drift)/width;
                float curl=(x-drift-.16*cos(y*11-t*2+phase))/(.23+.21*y);
                float haze=.77*exp2(-d*d)+.35*exp2(-curl*curl);
                float a=haze*smoothstep(.005,.16,y)*(1-smoothstep(.29,.985,y));
                a*=.62+.24*wave+.14*sin(y*13.2-3.8*t+phase);
                a*=.141*(.34+.66*_Portion)*smoothstep(.003,.14,_Portion);
                a*=1-smoothstep(.78,1,abs(x));
                return half4(.99,.949,.873,a);
            }
            ENDHLSL
        }
    }
}
