// SPDX-License-Identifier: LicenseRef-MITNC-1.0
Shader "ArPet/Greenhouse" {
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
        float4 _TripLight,_Can,_Wand,_Spills[6];float _Moisture;
        struct V {float4 clip:SV_POSITION;float3 w:TEXCOORD0;float3 n:TEXCOORD1;float4 albedo:COLOR;float kind:TEXCOORD2;float2 jacket:TEXCOORD3;};
        V vert(float3 p:POSITION,float3 n:NORMAL,float4 color:COLOR,float2 uv:TEXCOORD0,float2 jacket:TEXCOORD1){
            V o;
            if(uv.x==17){
                float t=_Time.y*.43+75*p.z;
                p+=.007*float3(cos(t),1.6*sin(t*1.31),sin(t));
            }
            if((uv.x==5&&abs(p.x)>.19)||uv.x==11)p.x+=.003*sin(_Time.y*1.64+p.z*18+p.x*11)*smoothstep(.063,.23,p.y);
            o.w=TransformObjectToWorld(p);o.clip=TransformWorldToHClip(o.w);
            o.n=TransformObjectToWorldNormal(n);o.kind=uv.x;o.jacket=jacket;
            o.albedo=float4(SRGBToLinear(color.rgb),color.a);return o;
        }
        float hash(float2 x){float3 u=frac(x.xyx*float3(.138,.117,.119));u+=dot(u,u.yzx+31);return frac((u.x+u.y)*u.z);}
        float noise(float2 p){
            float2 i=floor(p),u=frac(p);u=u*u*(3-2*u);
            return lerp(lerp(hash(i),hash(i+float2(1,0)),u.x),lerp(hash(i+float2(0,1)),hash(i+1),u.x),u.y);
        }

        float contactShade(float3 p,float4 obj){
            float2 d=(p.xz-obj.xz)/max(.001,obj.w);
            return 1-.78*exp(-dot(d,d))*(1-smoothstep(obj.w*.7,obj.w*2.6,obj.y));
        }
        float pane(float2 w,float softness){
            float upright=abs(frac(w.x/.12+.5)-.5)*.12;
            float rail=abs(frac(w.y/.22+.535)-.5)*.22;
            return smoothstep(.002,.007+softness,min(upright,rail));
        }
        float opening(float3 p,float3 d){
            float2 q=p.xy+d.xy*(.265-p.z)/max(d.z,.06);
            float fade=smoothstep(.04,.35,d.z)*smoothstep(.002,.075,q.y);
            return fade*(1-smoothstep(.26,.52,abs(q.x)))*(1-smoothstep(.65,.98,q.y))*(.04+.96*pane(q,.005));
        }
        // Rays are fixed to the skylight, projected along the sun direction.
        float haze(float3 p){
            float2 st=p.xy+float2(.605,1)*(.265-p.z)/1.23;
            float x=st.x-.605*st.y;
            float ray=exp(-68*abs(x+.056))+.45*exp(-130*abs(x+.104))+.58*exp(-42*abs(x-.046));
            return (.03+ray)*smoothstep(-.11,.25,p.z)*smoothstep(0,.24,st.y);
        }
        float caustic(float2 uv,float anisotropy){
            uv.y*=anisotropy;
            float t=atan2(uv.y,uv.x);
            float r=length(uv)+.034*sin(t*5)+.014*cos(t*9);
            return (.73+.27*cos(3*t))*(exp(-39*abs(r-.87))+.62*exp(-22*abs(r-.67))+.21*exp(-5*abs(r-.81)));
        }
        half4 frag(V i):SV_Target{
            float3 p=i.w,n=normalize(i.n),v=normalize(_WorldSpaceCameraPos.xyz-p);
            int kind=round(i.kind);
            float3 c=i.albedo.rgb;
            if(kind==17)return half4(c*(.15+2.6*haze(p)),1);
            float3 sunDir=normalize(float3(.605,1,1.23));
            float3 warm=float3(1,.77,.46);
            float3 refl=reflect(-v,n);
            float2 q=p.xz+p.y*float2(.31,.65);
            float micro=noise(q*1113);
            float ndl=dot(n,sunDir);
            float2 screen=GetNormalizedScreenSpaceUV(i.clip);
            float2 nearWin=p.xy-v.xy*(.265-p.z)/max(.15,-v.z);
            float sunHole=exp(-length((nearWin-float2(.118,.319))*float2(5.3,5.6)));
            if(kind>=10&&kind<=12){
                float shade=noise(p.xy*8)*.58+.42*noise(p.xy*29);
                float fog=1-exp(-max(0,p.z-.265)*.94);
                float3 mist=float3(.070,.087,.078)+float3(.8,.87,.64)*sunHole*.53;
                float3 leaf=c*(.24+(.16+3.4*sunHole)*(.12+abs(ndl))*smoothstep(.24,.78,shade));
                float3 garden=lerp(leaf,mist,fog);
                if(kind==12)garden=float3(.094,.121,.109)+float3(.94,1,.74)*sunHole*1.5;
                float corridor=nearWin.x-.615*nearWin.y;
                float ray=exp(-32*abs(corridor+.052))+.26*exp(-120*abs(corridor+.105))+.39*exp(-66*abs(corridor-.009));
                float glow=smoothstep(.016,.31,nearWin.y);
                garden*=float3(.78,.96,.99)*(.59+.42*smoothstep(.03,.38,nearWin.y));
                garden+=float3(.72,.66,.42)*ray*(.11+glow)*(.44+.61*shade);
                garden+=warm*1.64*exp(-length(nearWin-float2(.14,.35))*17);
                return half4(garden*_TripLight.rgb,1);
            }
            Light sun=GetMainLight(TransformWorldToShadowCoord(p));
            float ao=GetScreenSpaceAmbientOcclusion(screen).indirectAmbientOcclusion;
            float2 window=p.xy+float2(.605,1)*(.265-p.z)/1.23;
            float2 drift=float2(sin(_Time.y*.57+window.y*9),cos(_Time.y*.52+window.x*14))*.006;
            float2 b=(window+drift)*21;
            float pattern=noise(b)*.54+noise(b*2.58)*.32+noise(b*5.7)*.14;
            float canopy=smoothstep(.314,.61,pattern);
            float clearing=1-smoothstep(.128,.34,abs(window.x-.106));
            float shafts=(.062+.93*clearing)*(.085+.88*canopy);
            float direct=saturate((sun.shadowAttenuation-.135)*1.16)*shafts;
            float3 extra=0;
            float rim=pow(1-saturate(dot(n,v)),4);
            float win=opening(p,refl);
            float shine=pow(saturate(dot(n,normalize(v+sunDir))),kind==4?145:52);
            if(kind==1){
                float2 board=q+float2(0,.009*noise(q*float2(4,18))+.001*noise(q*float2(13,75)));
                float grain=noise(board*float2(8,196))*.46+noise(board*float2(32,680))*.36+noise(board*float2(12,1450))*.18;
                float pore=smoothstep(.61,.82,grain)*noise(board*float2(8,100));
                c*=.41+.75*grain+.39*noise(q*15)-.49*pore;
                c*=.78+.28*micro;
                if(abs(p.y)<.001){
                    float contact=contactShade(p,_Can)*contactShade(p,_Wand);
                    contact*=.31+.69*smoothstep(.025,.066,length(p.xz-float2(.048,.064)));
                    contact*=.64+.36*smoothstep(.023,.065,length(p.xz-float2(.166,-.042)));
                    float wet=0,ringLight=0;
                    float irregular=.83+.26*noise(q*112)+.16*noise(q*45);
                    [unroll]for(int j=0;j<6;j++){
                        float4 spill=_Spills[j];
                        if(spill.z>0){
                            float dist=length((q-spill.xy)*float2(.8,1));
                            float rad=sqrt(spill.z)*.0063*irregular;
                            float mask=(1-smoothstep(rad-.0012,rad+.0007,dist))*saturate(spill.z);
                            wet=max(wet,mask);
                            ringLight+=mask*(.5+.5*cos(805*dist-32*_Time.y))*exp(-spill.w*12);
                        }
                    }
                    extra+=warm*(.041*ringLight+.62*wet*(1-wet));
                    c*=contact*(1-.36*wet);
                    float3 sheen=warm*(.26+1.29*shine)*direct*(.21+grain-pore*.62);
                    extra+=sheen*contact+win*warm*(.027+wet*(.085+.048*ringLight))*(.07+grain);
                    float glint=caustic((q-float2(.153,-.057))/.040,.93);
                    glint+=caustic((q-_Can.xz+float2(.017,.035))/.055,.78)*(1-smoothstep(.047,.103,_Can.y));
                    float basin=distance(q,float2(.166,-.042));
                    float vessel=distance(q,_Can.xz);
                    float glassShade=1-.77*(1-smoothstep(.041,.085,basin));
                    glassShade*=1-.52*(1-smoothstep(.032,.069,vessel))*(1-smoothstep(.049,.102,_Can.y));
                    extra*=glassShade;
                    extra*=1-.47*wet;
                    direct*=glassShade;
                    extra+=warm*glint*(.063+.36*canopy)*(.71+micro*.33);
                }
            }
            if(kind==2||kind==7){
                c*=.62+.36*micro+.25*noise(q*201)+.18*noise(q*34);
                if(kind==7&&(length(p.xz-float2(.048,.064))<.049||length((p.xz+float2(.026,.021))*float2(1,2))<.075))c*=1-.55*saturate(_Moisture*2);
            }
            if(kind==3){
                float glaze=.79+.32*noise(q*158)+.11*micro;
                c*=glaze;
                extra+=warm*(win*(.098+.33*rim)+1.81*shine*(.06+direct)+.042*rim);
            }
            if(kind==4){
                float tarnish=.59+.31*noise(q*125)+.22*micro;
                float3 metal=lerp(c,float3(1,.74,.36),.19);
                float reflected=.032+.19*smoothstep(.08,.31,refl.y)+1.10*win+4.25*shine*(.09+direct);
                reflected+=.46*pow(saturate(dot(refl,normalize(float3(-1,.34,-.2)))),26);
                extra+=metal*tarnish*reflected*min(1,dot(c,float3(1.52,1.52,1.52)));
                c*=.54*tarnish;
            }
            if(kind==5||kind==6||kind==14){
                c*=.78+.22*noise(q*132)+.18*micro;
                if(kind==6)c+=float3(.029,.023,.015);
                extra+=warm*(.24*shine*direct+.052*rim);
            }
            if(kind==15||kind==16)c*=.57+.38*micro+.35*noise(q*72);
            float back=(kind==5?.72:kind==6?.89:kind==8?.48:kind==14?.65:0)*saturate(-ndl);
            float3 ambient=lerp(float3(.147,.125,.108),float3(.265,.274,.249),n.y*.5+.5);
            if(kind==6)ambient+=float3(.32,.32,.30);
            if(kind==14||kind==8||kind==15)ambient+=float3(.19,.19,.148);
            if(kind==18){
                // Fine pappus fibres scatter the backlight on both sides.
                ambient+=float3(.31,.31,.28);
                back=.74*saturate(-ndl);
                direct*=.74;
                extra+=c*(.08+.28*shafts+.095*rim);
            }
            if(kind==6||kind==5)direct=lerp(direct,shafts,.38);
            float3 diffuse=c*(ambient+float3(4.81,3.66,2.51)*(kind==6?.54:1)*direct*(saturate(ndl)+back));
            float3 lit=(diffuse+extra)*lerp(.38,1,ao)*i.albedo.a;
            lit+=warm*.143*haze(p);
            return half4(lit*_TripLight.rgb,1);
        }
        ENDHLSL
    }
    UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    UsePass "Universal Render Pipeline/Lit/DepthOnly"
    UsePass "Universal Render Pipeline/Lit/DepthNormals"
}
}
