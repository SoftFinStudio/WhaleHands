// SPDX-License-Identifier: LicenseRef-MITNC-1.0
Shader "ArPet/Twilight" {
Properties {_Finish("Finish",Float)=6}
SubShader{
    Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "RenderType"="Opaque"}
    Pass{
        Cull Off
        HLSLPROGRAM
        #pragma vertex vert
        #pragma fragment frag
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
        float _Hour,_Clock;
        struct V{float4 clip:SV_POSITION;float3 w:TEXCOORD0;float3 n:TEXCOORD1;float3 col:COLOR;float kind:TEXCOORD2;};
        V vert(float3 p:POSITION,float3 n:NORMAL,float4 color:COLOR,float2 uv:TEXCOORD0){
            V o;o.w=TransformObjectToWorld(p);o.clip=TransformWorldToHClip(o.w);
            o.n=TransformObjectToWorldNormal(n);o.col=SRGBToLinear(color.rgb);o.kind=uv.x;return o;
        }
        float hash(float2 p){float3 q=frac(p.xyx*float3(.1031,.103,.0973));q+=dot(q,q.yzx+33.33);return frac((q.x+q.y)*q.z);}
        float noise(float2 p){
            float2 a=floor(p),f=frac(p);f=f*f*(3-2*f);
            return lerp(lerp(hash(a),hash(a+float2(1,0)),f.x),lerp(hash(a+float2(0,1)),hash(a+1),f.x),f.y);
        }
        float clouds(float2 q){
            return .48*noise(q)+.247*noise(q*2.18)+.157*noise(q*4.27)+.076*noise(q*9.38)+.04*noise(q*21.2);
        }
        half4 frag(V i):SV_Target {
            float3 p=i.w-_WorldSpaceCameraPos.xyz;
            float2 q=p.xy/max(.01,p.z);
            float2 sun=float2(-.226-.08*_Hour,-.061-.143*_Hour);
            float dusk=smoothstep(.28,.99,_Hour);
            float l=length(q-sun);
            float dawn=1-smoothstep(.44,.93,_Hour);
            float3 warm=float3(1,.457,.119);
            float3 col=i.col;
            int k=round(i.kind);
            if(k==10){
                float t=smoothstep(-.142,.281,q.y+.023*abs(q.x));
                float3 bottom=lerp(float3(1.56,.64,.244),float3(.475,.122,.109),dusk);
                float3 middle=lerp(float3(.69,.244,.211),float3(.099,.073,.17),dusk);
                float3 high=lerp(float3(.132,.122,.286),float3(.012,.022,.081),dusk);
                float3 sky=lerp(lerp(bottom,middle,smoothstep(0,.54,t)),high,smoothstep(.26,.96,t));
                float2 a=q*float2(3.5,15)+float2(_Clock*.005,13.346);
                a.y+=.41*noise(a*.68)+.152*sin(a.x*3.2);
                float f=clouds(a);
                float g=clouds(a*float2(1.91,4.83)+7.71);
                float density=f+g*.17;
                float shade=smoothstep(.535,.746,density)*smoothstep(-.155,.025,q.y);
                float lit=smoothstep(.501,.589,density)*(1-smoothstep(.582,.678,density));
                sky=lerp(sky,lerp(float3(.294,.109,.157),float3(.035,.025,.078),dusk)*(.8+.5*g),shade*.91);
                sky+=float3(1,.41,.15)*lit*exp(-l*2.9)*.78*(1-.73*dusk);
                sky+=warm*(2.5*exp(-l*9.2)+1.4*exp(-l*29))*dawn;
                sky+=float3(6,4.19,1.8)*(1-smoothstep(.034,.0358,l))*dawn*(1-.75*shade);
                float2 st=q*215;
                sky+=dusk*step(.995,hash(floor(st)))*(1-smoothstep(.02,.24,length(frac(st)-.5)));
                return half4(sky,1);
            }
            if(k==11){
                float2 uv=p.xz;
                float w=noise(uv*float2(7,88)+float2(.12,-.54)*_Clock);
                float v=noise(uv*float2(33,296)+float2(.17,.74)*_Clock);
                float u=noise(uv*float2(1.2,35)+float2(.15,.28)*_Clock);
                float ripples=(w-.5)*.6+(v-.5)*.17+.23*(u-.5);
                float stripe=q.x-sun.x+(w-.5)*.118;
                float distance=abs(stripe);
                float glint=smoothstep(.043,.105,ripples+.082-.58*distance);
                float brush=noise(float2(p.x+v*.22,p.z*3));
                float dx=q.x+.062*(w-.5)+.032*(u-.5);
                float bearing=(1.48-fmod(.043*_Clock,10.6))/3.23;
                float reflected=exp(-abs(dx-bearing)*37)*smoothstep(2.7,2.12,p.z);
                float ink=smoothstep(.21,.07,abs(dx-bearing))*
                    smoothstep(1.92,2.56,p.z+.13*(v-.5));
                float3 water=lerp(float3(.088,.068,.125),float3(.925,.396,.208),
                                  saturate((p.z-1.58)*.43+1.7*ripples+.13*u));
                water*=lerp(1,float3(.18,.21,.48),dusk)*(.65+.45*brush);
                water+=warm*(.77*exp(-8*distance)+glint*5.43*exp(-distance*14))*dawn;
                water*=1-.57*ink;
                water+=float3(.85,.36,.125)*glint*reflected;
                water+=float3(1,.343,.12)*glint*(.55+dusk)*exp(-abs(dx-bearing)*39);
                return half4(water,1);
            }
            if(k==16)return half4(float3(5.5,2.26,.65),1);
            if(k==15)return half4(col*(1+3*dusk),1);
            float3 c=col*(.43+.49*saturate(dot(i.n,float3(-.54,.75,.27))));
            if(k==12){
                float haze=saturate((p.z-4.67)*.31+.13);
                c=lerp(c,float3(.866,.318,.215),haze*.71);
                c+=float3(.18,.097,.091)*smoothstep(-.099,-.165,q.y);
                float trees=clouds(q*float2(207,73)+float2(8.4*p.z,2));
                c*=.72+.47*trees;
            }else if(p.z>1.96){
                c+=float3(.09,.045,.069)*saturate((p.z-1.9)*.92);
            }
            c+=float3(1,.391,.128)*exp(-l*8)*dawn*saturate((p.z-1)*.51)*.48;
            c*=lerp(1,float3(.19,.23,.48),dusk);
            return half4(c,1);
        }
        ENDHLSL
    }
}
}
