// SPDX-License-Identifier: LicenseRef-MITNC-1.0
Shader "StarDesk/Sugar"
{
    Properties {
        _BaseColor ("Dye", Color) = (1,1,1,1)
        _Finish ("Finish", Float) = 0
        _Coat ("Candy coat", Float) = 0
        _MainTex ("Print", 2D) = "white" {}
        [HideInInspector]_BaseMap ("White", 2D) = "white" {}
        [HideInInspector]_Cutoff ("Cutoff", Range(0,1)) = .5
        [HideInInspector]_Cull ("Cull", Float) = 2
        [HideInInspector]_ZWrite ("Write", Float) = 1
        [HideInInspector]_BumpScale ("Bump", Float) = 1
    }
    SubShader {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor;
            float _Finish, _Coat;
            CBUFFER_END
            float4 _TripLight;
            float4 _TripLamp;
            struct V {float4 clip : SV_POSITION; float3 world:TEXCOORD0; float3 normal:TEXCOORD1; float2 uv:TEXCOORD2; float3 local:TEXCOORD3;};
            V vert(float3 p:POSITION, float3 n:NORMAL,float2 uv:TEXCOORD0) {
                V o; o.world=TransformObjectToWorld(p);
                o.clip=TransformWorldToHClip(o.world); o.normal=TransformObjectToWorldNormal(n); o.uv=uv; o.local=p; return o;
            }
            float hash(float2 v) {float3 q=frac(v.xyx*float3(.1031,.103,.0973));q+=dot(q,q.yzx+33.33); return frac((q.x+q.y)*q.z);}
            float noise(float2 p) {
                float2 i=floor(p),t=frac(p);t=t*t*(3.-2.*t);
                return lerp(lerp(hash(i),hash(i+float2(1,0)),t.x),lerp(hash(i+float2(0,1)),hash(i+1),t.x),t.y);
            }
            half4 frag(V i):SV_Target {
                float3 dye=_BaseColor.rgb;
                if (_Finish==5) return float4(dye*SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv).rgb,1);
                if (_Finish==6) return float4(dye,1);
                float3 N=normalize(i.normal),Vw=normalize(_WorldSpaceCameraPos.xyz-i.world);
                float2 p=i.world.xz;
                if (_Finish==1) { // maple veneer
                    float t=p.y*230+p.x*2+noise(p*float2(4,17))*3+sin(p.x*25+p.y*26)*.46;
                    float grain=noise(float2(p.x*13,t))*0.13+noise(float2(p.x*8,t*.22))*.14;
                    dye*=1.10-grain*float3(.60,1,1.35);
                }
                if (_Finish==2) { // pencil grid and soft fibres
                    float2 uv=i.local.xz/.014;
                    float2 d=abs(frac(uv+.5)-.5)/max(fwidth(uv),.001);
                    dye*=lerp(float3(.71,.85,.87),1,smoothstep(.06,1.25,min(d.x,d.y)));
                    dye*=.979+.042*hash(floor(p*5600));
                }
                if (_Finish==3) { // candy bracelets with pearl inlays
                    float2 u=i.uv;
                    float band=abs(frac(u.x*4+.5)-.5);
                    dye=lerp(dye,float3(1,.89,.68),1-smoothstep(.060,.067,band));
                    dye=lerp(dye,float3(1,.65,.25),1-smoothstep(.005,.011,abs(band-.084)));
                    float2 dots=frac(u*float2(44,9))-.5;
                    dye+=.25*(1-smoothstep(.09,.17,length(dots)))*step(.095,band);
                }
                if (_Finish==4) { // fine speaker perforations
                    float2 uv=i.local.xy*230;
                    float2 cell=frac(uv)-.5;
                    dye*=.27+.73*smoothstep(.18,.30,length(cell));
                }
                float4 sc=TransformWorldToShadowCoord(i.world);
                Light sun=GetMainLight(sc);
                float3 L=sun.direction;
                float occ=GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.clip)).indirectAmbientOcclusion;
                float shadow=lerp(.12,1,sun.shadowAttenuation);
                float dap=noise((p+i.world.y*float2(-.64,.48))*12+float2(.05*sin(_Time.y*.58),0));
                float penumbra=lerp(1,.48,smoothstep(.32,.48,abs(p.x)+p.y*.38)*smoothstep(.29,.74,dap));
                shadow*=penumbra;
                float ndl=dot(N,L);
                float3 sky=lerp(float3(.52,.32,.30),float3(.62,.69,.88),N.y*.5+.5);
                float3 light=sky*.98+float3(.72,.625,.42)*shadow*saturate(ndl*.87+.13);
                float3 col=dye*light;
                float rim=pow(1-saturate(dot(N,Vw)),3.2);
                float3 R=reflect(-Vw,N);
                float spec=pow(saturate(dot(N,normalize(L+Vw))),72)*shadow;
                float key=smoothstep(.967,.996,dot(R,normalize(float3(-.6,.7,-.4))))*.65;
                float bounce=smoothstep(.93,.997,dot(R,normalize(float3(.74,.36,-.51))));
                col+=float3(1,.89,.75)*(spec*1.25+key+bounce*.35)*(_Coat+.035);
                col+=rim*(.07+_Coat*.53)*float3(.82,.96,1);
                col+=dye*float3(.21,.125,.085)*max(0,-N.y);
                col*=lerp(float3(.23,.17,.22),1,pow(occ,1.15));
                if(_TripLight.a>.5){
                    col*=_TripLight.rgb;
                    float3 dl=_TripLamp.xyz-i.world;
                    float dist=length(dl);
                    float pool=saturate(1.-dist*1.93);
                    col+=dye*float3(1,.66,.32)*(_TripLamp.w*pool*pool*4.5)*(.4+.6*saturate(dot(N,normalize(dl))));
                }
                return half4(col,1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
