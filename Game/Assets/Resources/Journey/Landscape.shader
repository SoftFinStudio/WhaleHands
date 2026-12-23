// SPDX-License-Identifier: LicenseRef-MITNC-1.0
Shader "ArPet/Landscape" {
Properties {_Finish("Finish",Float)=6 _Page("Sky",Float)=0 _Hour("Hour",Float)=0}
SubShader {
    Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry"}
    Pass {
        Tags {"LightMode"="UniversalForward"}
        HLSLPROGRAM
        #pragma vertex vert
        #pragma fragment frag
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
        float _Page,_Hour;
        struct V{float4 clip:SV_POSITION;float3 p:TEXCOORD0;float3 n:TEXCOORD1;float3 col:COLOR;float kind:TEXCOORD2;};
        V vert(float3 p:POSITION,float3 n:NORMAL,float4 color:COLOR,float2 uv:TEXCOORD0){
            V o;
            if(uv.x==26||uv.x==11)p.xy+=.009*sin(_Time.y*1.75+p.yx*11+p.z*13);
            if(uv.x==24)p.y-=_Hour*.44;
            o.p=TransformObjectToWorld(p);o.clip=TransformWorldToHClip(o.p);
            o.n=TransformObjectToWorldNormal(n);o.col=SRGBToLinear(color.rgb);
            o.kind=uv.x;return o;
        }
        float hash(float2 p){float3 v=frac(p.xyx*float3(.179,.71,.39));v+=dot(v,v.zxy+23);return frac((v.x+v.y)*v.z);}
        float noise(float2 p){
            float2 x=floor(p),u=frac(p);u=u*u*(3-2*u);
            return lerp(lerp(hash(x),hash(x+float2(1,0)),u.x),lerp(hash(x+float2(0,1)),hash(x+1),u.x),u.y);
        }
        half4 frag(V i):SV_Target{
            int kind=round(i.kind);
            float3 p=i.p,n=normalize(i.n);
            float l=saturate(dot(n,normalize(float3(-.5,1,-.34))));
            float3 d=normalize(p-_WorldSpaceCameraPos.xyz);
            float3 c=i.col;
            if(kind==14){
                float h=smoothstep(-.22,.055,d.y);
                float2 uv=d.xy*float2(9,52)+float2(.017*_Time.y,0);
                float clouds=smoothstep(.36,.81,noise(uv)*.59+noise(uv*2.73)*.29+noise(uv*5.65)*.12);
                float3 sky=lerp(float3(1.45,1.34,.78),float3(.31,.64,.97),h)+clouds*.47;
                if(_Page==2){
                    float halo=length(d.xy-float2(-.211,-.108-_Hour*.06));
                    float3 dusk=lerp(float3(1.01,.39,.19),float3(.34,.13,.265),h);
                    sky=lerp(dusk,float3(.09,.08,.21),_Hour*.74)+float3(1.6,.51,.135)*exp(-halo*6.5)+clouds*float3(.31,.174,.115);
                }
                if(_Page==3){
                    float stars=step(.992,hash(floor(d.xy*161)))*(1-smoothstep(0,.17,length(frac(d.xy*161)-.5)));
                    sky=lerp(float3(.076,.147,.284),float3(.008,.016,.081),h)+stars+clouds*.025;
                    sky+=.25*exp(-27*distance(d.xy,float2(.19,-.095)));
                }
                return half4(sky,1);
            }
            if(_Page==2){
                if(kind==24)return half4(3,1.63,.67,1);
                if(kind==23){
                    float shimmer=noise(p.xz*float2(6,131)+.32*_Time.y);
                    return half4(lerp(c,float3(1,.41,.123),shimmer)*.97,1);
                }
                float cloud=saturate(p.z*.13);
                float3 color=c*(.71+.53*l)*(1-.48*_Hour);
                color=lerp(color,float3(.8,.37,.27),cloud*.4);
                if(kind==25)color+=c*.6;
                return half4(color,1);
            }
            if(_Page==3){
                float3 shade=c*float3(.049,.092,.19);
                if(kind==10&&c.b>c.r&&abs(n.z)>.8){
                    float lit=step(.6,hash(floor(p.xy*float2(2.8,1.1))));
                    shade+=lit*float3(1,.54,.23);
                }
                return half4(shade+.014,1);
            }
            float fill=noise(p.xy*3.7+p.z+.11*_Time.y);
            float light=(.42+.96*l+fill*.69)*lerp(.72,1.3,smoothstep(-.02,.357,p.y));
            return half4(c*light+float3(.88,.71,.34)*saturate(.036*p.z+.25*fill*fill),1);
        }
        ENDHLSL
    }
}
}
