// SPDX-License-Identifier: LicenseRef-MITNC-1.0
Shader "ArPet/Playroom" {
    Properties {
        _BaseColor("Lacquer",Color)=(1,1,1,1)
        _Kind("Kind",Float)=0
        _Finish("Finish",Float)=0
        [HideInInspector]_BaseMap ("White", 2D) = "white" {}
        [HideInInspector]_Cutoff ("Cutoff", Range(0,1)) = .5
        [HideInInspector]_Cull ("Cull", Float) = 2
        [HideInInspector]_ZWrite ("Write", Float) = 1
        [HideInInspector]_BumpScale ("Bump", Float) = 1
    }
    SubShader {
        Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry"}
        Pass {
            Tags {"LightMode"="UniversalForward"}
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor;
            float _Kind,_Finish;
            CBUFFER_END
            float4 _TripLight;
            struct V {float4 clip:SV_POSITION;float3 world:TEXCOORD0;float3 n:TEXCOORD1;float3 local:TEXCOORD2;float4 color:COLOR;float finish:TEXCOORD4;};
            V vert(float3 p:POSITION,float3 n:NORMAL,float4 color:COLOR,float2 uv:TEXCOORD0){
                V o;o.world=TransformObjectToWorld(p);o.clip=TransformWorldToHClip(o.world);
                o.n=TransformObjectToWorldNormal(n);o.local=p;o.color=color;o.finish=uv.x;return o;
            }
            float hash(float2 x){float3 u=frac(x.xyx*float3(.138,.117,.119));u+=dot(u,u.yzx+31);return frac((u.x+u.y)*u.z);}
            float noise(float2 p){
                float2 i=floor(p),u=frac(p);u=u*u*(3-2*u);
                return lerp(lerp(hash(i),hash(i+float2(1,0)),u.x),lerp(hash(i+float2(0,1)),hash(i+1),u.x),u.y);
            }
            #include "WindowLight.hlsl"
            half4 frag(V i):SV_Target {
                float3 baseCol=_Kind==4?i.color.rgb:_BaseColor.rgb;
                if(_Kind==5)baseCol=SRGBToLinear(i.color.rgb);
                float3 n=normalize(i.n),v=normalize(_WorldSpaceCameraPos.xyz-i.world);
                float2 p=i.local.xz+i.local.y*.47;
                if(_Kind==2)p=i.local.yx;
                float f=noise(p*float2(27,79));
                float2 g=p*float2(48,550)+f*float2(.2,2.82);
                float grain=noise(g)+noise(g*float2(2.1,2.8))*.5;
                if(_Kind==1||_Kind==2){
                    baseCol*=.90+.22*(grain-.65)+.15*(f-.5);
                    baseCol*=1-.23*smoothstep(.83,.98,noise(g*.22));
                }
                if(_Kind==3){
                    float edge=saturate(1-abs(abs(n.y)-.65)*3.8);
                    float worn=smoothstep(.74,.92,noise(p*547)+.15*noise(p*201))*edge;
                    baseCol=lerp(baseCol,float3(.61,.38,.18),worn*.89);
                    baseCol*=1+.13*(grain-.68);
                }
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
                float filigree=noise(i.world.xz*114);
                float a=sun.shadowAttenuation*(.048+1.77*SunPatch(i.world));
                float occlusion=GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.clip)).indirectAmbientOcclusion;
                float shine=_Kind==1||_Kind==2?.055:_Kind==3?.19:.41;
                float3 k=normalize(float3(-.074,.231,.317)-i.world);
                float window=saturate(dot(n,k));
                float3 light=lerp(float3(.082,.052,.041),float3(.193,.186,.193),n.y*.5+.5);
                light+=window*float3(.18,.16,.145);
                if(_Kind==3)light+=float3(.23,.23,.25);
                float3 col=baseCol*(light+float3(1.65,1.42,1.33)*a*saturate(dot(n,sun.direction)+.1));
                float rim=1-saturate(dot(n,v));
                float3 r=reflect(-v,n);
                float spec=pow(saturate(dot(n,normalize(v+sun.direction))),78)*a;
                float sky=smoothstep(.89,.97,dot(r,normalize(float3(-.15,.6,.77))));
                float low=1-smoothstep(.001,.013,i.world.y);
                col*=1-low*.33;
                if(_Kind==1){
                    float seat=length(float2(abs(i.world.x)-.165,i.world.z-.053));
                    seat=min(seat,length(i.world.xz-float2(0,.053)));
                    col*=lerp(.45,1,smoothstep(.005,.016,seat));
                    col+=float3(.16,.144,.129)*a*a*(.5+.5*filigree);
                }
                col+=shine*(.42*WindowReflection(r)*float3(1,.91,.79)+.086*pow(rim,3));
                col+=shine*.47*(float3(1,.86,.58)*spec+float3(.64,.61,.54)*sky*.35+rim*rim*.26);
                if(_Kind==5){
                    // Narrow highlights from the casement and the sunlit desk.
                    float3 metal=baseCol;
                    float pane=WindowReflection(r);
                    float u=dot(r,normalize(float3(-.5,.09,.86)));
                    float streak=.52*pow(abs(u),12)+.76*pow(saturate(u),105);
                    float3 bounce=lerp(float3(.54,.27,.115),float3(.68,.8,.92),smoothstep(-.34,.48,r.y));
                    if(i.finish<1.5){
                        float brushed=.94+.08*noise(i.local.xy*float2(182,7900));
                        col=metal*brushed*(.20+.25*window+1.18*bounce*(.36+.74*streak)+.58*pane);
                        col+=float3(1,.87,.55)*(.59*pane+.32*streak+.28*pow(rim,4)+spec*.53);
                    }else if(i.finish<2.5){
                        float woodGrain=noise(float2(i.local.y*1720,i.local.x*114)+f*1.9);
                        col=baseCol*(.38+.33*window+.16*woodGrain)+.09*streak+.13*pane;
                    }else if(i.finish<3.5){
                        float cloud=noise(i.local.xy*408+noise(i.local.zy*130)*2);
                        col=baseCol*(.63+.37*window+.67*cloud+.44*rim)+.47*pane+.12*streak;
                    }else col=baseCol*(.48+.55*window+.22*rim+.11*f);
                    return half4(col*i.color.a*lerp(.54,1,occlusion)*_TripLight.rgb,1);
                }
                return half4(col*lerp(.22,1,occlusion)*_TripLight.rgb,1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
