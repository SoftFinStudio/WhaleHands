// SPDX-License-Identifier: LicenseRef-MITNC-1.0
Shader "ArPet/Condensation" {
Properties {_Finish ("Finish",Float)=6 _Mist("Breath",2D)="black"{}}
SubShader {
    Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent-20" "RenderType"="Transparent"}
    Pass{
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        HLSLPROGRAM
        #pragma vertex vert
        #pragma fragment frag
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
        TEXTURE2D(_Mist);
        SAMPLER(sampler_Mist);
        float _Dusk;
        struct V{float4 clip:SV_POSITION;float2 uv:TEXCOORD0;};
        V vert(float3 p:POSITION,float2 uv:TEXCOORD0){
            V o;o.clip=TransformObjectToHClip(p);o.uv=uv;return o;
        }
        float hash(float2 p){float3 q=frac(p.xyx*float3(.1031,.103,.0973));q+=dot(q,q.yzx+33.33);return frac((q.x+q.y)*q.z);}
        float sampleFog(float2 p){return SAMPLE_TEXTURE2D(_Mist,sampler_Mist,p).r;}
        half4 frag(V i):SV_Target{
            float2 uv=i.uv;
            float2 xy=(uv-.5)*float2(.8,.38);
            float2 screen=GetNormalizedScreenSpaceUV(i.clip);
            float edge=smoothstep(.319,.391,abs(xy.x))+smoothstep(.137,.201,abs(xy.y));
            float2 q=xy*float2(246,202);
            float2 cell=floor(q);
            float r=hash(cell);
            float2 delta=frac(q)-.5+.69*(float2(hash(cell+17),hash(cell+39))-.5);
            float d=length(delta);
            float beads=(1-smoothstep(.036,.129,d))*smoothstep(.71,.94,r);
            float fog=sampleFog(uv);
            float wrinkles=hash(floor(xy*2246));
            // Interior reflections are only strong near the gasket.
            float glow=.58*exp(-65*abs(xy.y-.123))+.32*exp(-180*abs(xy.y-.114));
            float lamp=glow*smoothstep(.09,.26,abs(xy.x))*(1-smoothstep(.27,.32,abs(xy.x)));
            float3 tint=float3(.64,.455,.39)+float3(1,.57,.23)*lamp;
            float film=.012+.059*edge+lamp*(.22+.58*_Dusk);
            [branch]if(fog<.006)return half4(tint,film);
            float2 stepUV=float2(.003,.006);
            float2 slope=float2(sampleFog(uv+float2(stepUV.x,0))-sampleFog(uv-float2(stepUV.x,0)),
                                sampleFog(uv+float2(0,stepUV.y))-sampleFog(uv-float2(0,stepUV.y)));
            float rim=saturate(length(slope)*1.24);
            float2 refraction=(.004*slope+.054*beads*delta)*float2(1,-1);
            float2 at=screen+refraction;
            float3 blur=SampleSceneColor(at)*.14;
            float2 radius=float2(.015,.026)*fog*(1-beads);
            // A frosted halo around a warmer, translucent core.
            [unroll]for(int s=0;s<12;s++){
                float t=s*2.399963;
                float2 dir=float2(cos(t),sin(t))*sqrt((s+.5)/12.);
                blur+=SampleSceneColor(at+radius*dir)*(.86/12);
            }
            float3 mist=lerp(float3(.65,.571,.54),float3(.289,.257,.34),_Dusk);
            float scatter=saturate(fog*.874+.14*(wrinkles-.5)-.51*beads-.19*rim);
            float3 c=lerp(blur,mist,scatter);
            c+=.112*rim+.48*beads*saturate(.25+dot(delta,float2(-7,7)));
            return half4(c,saturate(film+fog*1.65));
        }
        ENDHLSL
    }
}
}
