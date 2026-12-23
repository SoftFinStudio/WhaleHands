// SPDX-License-Identifier: LicenseRef-MITNC-1.0
Shader "ArPet/RailCabin" {
Properties {
    _Finish ("Finish", Float)=0
    [HideInInspector]_BaseMap ("White", 2D)="white"{}
    [HideInInspector]_BaseColor("Base",Color)=(1,1,1,1)
    [HideInInspector]_Cutoff("Cutoff",Range(0,1))=.5
    [HideInInspector]_Cull("Cull", Float)=2
    [HideInInspector]_ZWrite("Write", Float)=1
    [HideInInspector]_BumpScale ("Bump", Float)=1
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
        float _Hour,_Clock;
        float4 _Jelly;
        struct V{float4 clip:SV_POSITION;float3 w:TEXCOORD0;float3 n:TEXCOORD1;float4 col:COLOR;float kind:TEXCOORD2;float3 p:TEXCOORD3;};
        V vert(float3 p:POSITION,float3 n:NORMAL,float4 color:COLOR,float2 uv:TEXCOORD0){
            V o;o.p=p;o.w=TransformObjectToWorld(p);o.clip=TransformWorldToHClip(o.w);
            o.n=TransformObjectToWorldNormal(n);o.col=float4(SRGBToLinear(color.rgb),color.a);o.kind=uv.x;return o;
        }
        float hash(float2 p){float3 q=frac(p.xyx*float3(.1031,.103,.0973));q+=dot(q,q.yzx+33.33);return frac((q.x+q.y)*q.z);}
        float noise(float2 p){
            float2 a=floor(p),f=frac(p);f=f*f*(3-2*f);
            return lerp(lerp(hash(a),hash(a+float2(1,0)),f.x),lerp(hash(a+float2(0,1)),hash(a+1),f.x),f.y);
        }
        half4 frag(V i):SV_Target{
            float3 n=normalize(i.n),v=normalize(_WorldSpaceCameraPos.xyz-i.w);
            float3 c=i.col.rgb,p=i.p;
            int k=round(i.kind);
            float3 l=normalize(float3(-.48,.51,1)),h=normalize(l+v);
            float nl=saturate(dot(n,l)),fres=pow(1-saturate(dot(n,v)),4);
            float3 r=reflect(-v,n);
            float2 glass=p.xy+float2(-.48,.51)*(.145-p.z);
            float shafts=smoothstep(.029,.058,glass.y)*(1-smoothstep(.299,.383,abs(glass.x)));
            float moving=abs(frac((glass.x-.13*glass.y+_Clock*.476)/1.609)-.5);
            shafts*=.53+.47*smoothstep(.001,.027,moving);
            float dusk=smoothstep(.1,.98,_Hour);
            Light sun=GetMainLight(TransformWorldToShadowCoord(i.w));
            float shadow=saturate((sun.shadowAttenuation-.06)*1.1);
            float ao=GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.clip)).indirectAmbientOcclusion;
            float beam=shafts*(.125+.875*shadow)*(1-.975*dusk);
            float3 amber=float3(1,.535,.244),spark=0;
            float gloss=0,contact=0;
            if(k==5){
                float2 x=p.xz*float2(4,91);
                x.y+=noise(x*float2(.7,.13))*2.5+noise(x*.051)*3.4;
                x.y+=.44*sin(x.x*6+x.y*.58)+noise(p.xz*float2(26,119))*.31;
                float a=noise(x)+.54*noise(x*3.5)+.21*noise(x*13);
                c*=.533+.36*a+.198*noise(x*float2(9,53));
                c*=.905+.174*noise(p.xz*1492)-.115*pow(abs(sin(x.y*4.84)),13);
                c*=.8+.26*noise(p.xz*float2(1.5,26));
                float2 d=p.xz-_Jelly.xz;
                float s=dot(d,d)/.0011;
                float grounded=1-smoothstep(.026,.084,_Jelly.y);
                contact=(.72*exp(-s*.72)+.28*exp(-s*1.5))*grounded;
                float2 foot=d-float2(.021,-.029);
                contact+=.51*exp(-dot(foot,foot)/.00143)*grounded;
                c*=1-.63*exp(-s)*grounded;
                float shine=abs(r.x+.29+.065*(a-.9));
                float pane=smoothstep(.08,.25,r.y)*smoothstep(.68,.95,r.z);
                spark+=float3(.72,.37,.22)*(.054+.15*noise(x*1.4))*pane*shafts*(1-dusk);
                spark+=amber*.38*exp(-shine*10)*(.23+.74*noise(x*2))*beam;
                spark+=float3(.03,.195,.132)*exp(-1.62*s)*beam*grounded;
                gloss=.16;
            }
            if(k==4){
                float2 uv=p.xy*float2(550,360);
                float warp=noise(uv*float2(.63,.33));
                c*=.83+.245*warp+.118*sin(uv.y*4.8);
                c*=1-.33*step(.68,sin((p.x+p.y)*263)*sin((p.x-p.y)*263));
                spark+=c*amber*(.095+.67*pow(saturate((p.z-.016)*16),2))*(1-.73*dusk);
            }
            if(k==1){gloss=.94;c*=.8+.29*noise((p.xz+p.y)*float2(94,374));}
            if(k==3||k==8)gloss=.79;
            if(k==6||k==2||k==0)c*=.88+.16*noise((p.xz+p.y)*617);
            if(k==7){
                float pit=noise((p.xz+p.y)*912);
                c*=.7+.45*pit;gloss=.065+.185*pit;
                spark+=amber*c*.61*pow(1-saturate(dot(v,n)),2)*beam;
            }
            if(gloss>0){
                float2 facing=r.xy/max(.1,r.z);
                float strip=1-smoothstep(.03,.21,abs(facing.x+.27));
                float window=(1-smoothstep(.45,.62,abs(facing.x)))*(1-smoothstep(.19,.35,abs(facing.y-.065)))*step(.2,r.z);
                spark+=gloss*float3(1,.76,.46)*(pow(saturate(dot(n,h)),62)*beam*2.7+(.38+strip)*window*(1-.94*dusk));
                spark+=gloss*(.18+.25*dusk)*float3(1,.61,.31)*smoothstep(.83,.97,r.y);
                spark+=gloss*.094*fres;
            }
            float3 indirect=lerp(float3(.22,.191,.215),float3(.149,.137,.186),dusk)*(.79+.45*saturate(n.y));
            indirect+=float3(1,.469,.187)*(.08+.64*dusk)*saturate(dot(n,normalize(float3(.46,.76,-.54))));
            float3 result=c*(indirect+amber*beam*(3.14*nl+.13));
            result=(result+spark)*lerp(.34,1,ao)*i.col.a;
            return half4(result*(1-min(contact,.884)),1);
        }
        ENDHLSL
    }
    UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    UsePass "Universal Render Pipeline/Lit/DepthOnly"
    UsePass "Universal Render Pipeline/Lit/DepthNormals"
}
}
