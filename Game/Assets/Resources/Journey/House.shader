// SPDX-License-Identifier: LicenseRef-MITNC-1.0
Shader "ArPet/House" {
Properties {
    _Finish ("Finish", Float)=0
    _ReaderPrint("Yuwen cover",2D)="white"{}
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
        TEXTURE2D(_ReaderPrint); SAMPLER(sampler_ReaderPrint);
        float4 _TripLight,_Props[9],_PinkEnd,_BlueEnd;
        struct V {float4 clip:SV_POSITION;float3 w:TEXCOORD0;float3 n:TEXCOORD1;float4 albedo:COLOR;float kind:TEXCOORD2;float2 jacket:TEXCOORD3;};
        V vert(float3 p:POSITION,float3 n:NORMAL,float4 color:COLOR,float2 uv:TEXCOORD0,float2 jacket:TEXCOORD1){
            V o;
            if(uv.x==11)p.xy+=.009*sin(_Time.y*2+p.yx*9+p.z*11);
            o.w=TransformObjectToWorld(p);o.clip=TransformWorldToHClip(o.w);
            o.n=TransformObjectToWorldNormal(n);o.kind=uv.x;o.jacket=jacket;
            o.albedo=float4(SRGBToLinear(color.rgb),color.a);return o;
        }
        float hash(float2 x){float3 u=frac(x.xyx*float3(.138,.117,.119));u+=dot(u,u.yzx+31);return frac((u.x+u.y)*u.z);}
        float noise(float2 p){
            float2 i=floor(p),u=frac(p);u=u*u*(3-2*u);
            return lerp(lerp(hash(i),hash(i+float2(1,0)),u.x),lerp(hash(i+float2(0,1)),hash(i+1),u.x),u.y);
        }
        #include "WindowLight.hlsl"
        half4 frag(V i):SV_Target{
            float3 p=i.w,n=normalize(i.n),v=normalize(_WorldSpaceCameraPos.xyz-p);
            int kind=round(i.kind);
            float3 c=i.albedo.rgb;
            if(kind==7)c=SAMPLE_TEXTURE2D(_ReaderPrint,sampler_ReaderPrint,i.jacket).rgb;
            float3 sunDir=normalize(float3(-.47,1,1.18));
            float lambert=saturate(dot(n,sunDir));
            if(kind>=10){
                if(kind==12){
                    float2 tile=frac(p.xy*float2(12,23));
                    c*=.84+.16*smoothstep(.02,.125,min(tile.x,tile.y));
                }
                float leaf=kind==11;
                float wash=kind==14?1.13:.41+lambert*.69+leaf*noise(p.xy*4.2)*.48;
                float3 day=c*wash+float3(.092,.117,.147)*saturate(.41*p.z);
                day=lerp(day,dot(day,float3(.272,.624,.104)).xxx,.32);
                return half4(day*_TripLight.rgb*1.03,1);
            }
            float2 uv=p.xz+p.y*float2(.14,1);
            if(kind==2){
                float2 wall=p.xy+p.z*.24;
                float brush=noise(wall*float2(172,14));
                float plaster=noise(wall*78)+noise(wall*236)*.7+noise(wall*487)*.35;
                c*=.70+.20*noise(wall*9)+.145*plaster+.08*brush;
                float spot=noise(wall*38)*.28+noise(wall*211)*.24+noise(wall*92)*.64;
                c*=1-.4*smoothstep(.827,.99,spot);
                float fissure=abs(noise(wall*16+.06*noise(wall*151))-.52);
                c*=1-.39*(1-smoothstep(0,.016,fissure))*smoothstep(.69,.92,noise(wall*11));
            }
            if(kind==1||kind==5){
                float2 wood=uv;
                if(kind==1&&abs(n.z)>.4)wood=p.yx;
                float cathedral=noise(wood*float2(3,8))-.5;
                float bend=.019*cathedral+.0041*noise(wood*float2(4,44));
                wood.y+=bend+.00041*noise(wood*float2(33,92));
                float2 fibre=wood*float2(5.8,110);
                float tone=.42*noise(fibre)+.36*noise(fibre*float2(3.2,3.62))+.22*noise(fibre*float2(13,11));
                float ring=sin(wood.y*412+23*cathedral+noise(wood*float2(12,23))*.54);
                float ray=smoothstep(.69,.91,noise(wood*float2(72,1180)+tone*.88));
                float stain=noise(wood*float2(8,26));
                c*=.64+.42*tone+.21*stain+.20*cathedral-.13*ray;
                c=lerp(c,c*float3(.78,.61,.45),.47*smoothstep(.43,.88,noise(fibre*float2(.69,.59))));
                c*=.92+.077*ring+.1*noise(wood*float2(4,324));
            }
            if(kind==6||kind==9)c*=.91+.11*noise((p.xy+p.z*.53)*520);
            Light sun=GetMainLight(TransformWorldToShadowCoord(p));
            float ao=GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.clip)).indirectAmbientOcclusion;
            float2 q=p.xz*17;
            float patch=SunPatch(p);
            float direct=(.016+2.58*patch)*sun.shadowAttenuation;
            float3 toWindow=float3(-.088,.188,.325)-p;
            float win=exp(-4.85*length(float2(max(0,abs(p.x+.088)-.204),p.z-.356)));
            float diff=.27+.73*saturate(dot(normalize(toWindow),n));
            float3 fill=lerp(float3(.059,.041,.037),float3(.115,.108,.104),.5*n.y+.5);
            fill+=win*diff*float3(.52,.436,.35);
            float bounce=exp(-6.6*length(float2(p.x-.002,p.z-.11)));
            fill+=bounce*float3(.16,.079,.038)*(.56+.44*n.y);
            if(kind==2){
                float hot=exp(-7*length((p.xy-float2(.19,.228))*float2(1,.83)));
                float foot=exp(-9*length(p.xy-float2(-.141,.009)));
                fill=float3(.081,.078,.086)+hot*float3(.61,.512,.47)+foot*float3(.54,.233,.079);
                fill*=.68+.32*smoothstep(-.01,.096,p.y);
            }
            if(kind==6||kind==9)fill+=float3(.021,.023,.031);
            if((kind==6||kind==9)&&p.z>.281&&p.y>.179)
                fill+=float3(.049,.042,.034);
            if(kind==7){
                // Pale coated paper also catches the light bouncing off the desk.
                float bounce = saturate(1.04 - .61*i.jacket.x - .32*i.jacket.y);
                fill+=float3(.105,.101,.096) + bounce*float3(.112,.097,.082);
                // Matte stock on the horizontal workbook takes less glare.
                direct*=1-.57*saturate(n.y);
            }
            float3 spec=0;
            float shade=1;
            if(kind==5){
                [unroll]for(int k=0;k<9;k++){
                    float4 prop=_Props[k];
                    float d=distance(p.xz,prop.xz);
                    if(prop.w>0){
                        float h=max(0,prop.y-min(prop.w,.031));
                        shade*=1-.78*(1-smoothstep(.21*prop.w,prop.w*1.35+.3*h,d))*(1-smoothstep(.003,.066,h));
                    }
                }
                float2 lengthwise=_BlueEnd.xz-_PinkEnd.xz;
                float t=saturate(dot(p.xz-_PinkEnd.xz,lengthwise)/max(.00001,dot(lengthwise,lengthwise)));
                float3 endPoint=lerp(_PinkEnd.xyz,_BlueEnd.xyz,t);
                float coilDistance=distance(endPoint.xz,p.xz);
                shade*=1-.88*exp(-coilDistance*coilDistance*2450)*(1-smoothstep(.032,.064,endPoint.y));
                float2 outside=abs(p.xz-float2(0,.053))-float2(.247,.077);
                c*=.45+.55*smoothstep(0,.02,length(max(0,outside)));
                float varnish=.69+.12*noise(p.xz*float2(47,179))+.17*noise(q);
                float2 pane=p.xz+v.xz*((.352-p.z)/min(-.04,v.z));
                float window=1-smoothstep(.19,.26,abs(pane.x+.09));
                float height=-v.y*(.352-p.z)/min(-.04,v.z);
                float reflected=window*(1-smoothstep(.34,.51,height))*smoothstep(.011,.145,height);
                spec+=float3(.44,.388,.374)*direct*varnish;
                spec+=float3(.021,.018,.020)*reflected*(.37+.63*varnish);
                float zone=length((p.xz-float2(-.301,-.06))*float2(1,1.06));
                float trace=(1-smoothstep(.0003,.0014,abs(zone-.036)))*smoothstep(.35,.61,noise(q*6.3));
                c*=1-.145*trace;
                float dings=noise(p.xz*float2(154,820));
                float lines=noise(float2(p.x*13,(p.z+p.x*.132)*1199));
                c*=1-.16*smoothstep(.855,.98,dings)*smoothstep(.57,.88,noise(q*2.4));
                spec+=float3(.014,.010,.007)*smoothstep(.89,.98,lines)*smoothstep(.38,.69,noise(q*4.1));

            }
            if(kind==3||kind==4||kind==5){
                float3 reflection=reflect(-v,n);
                float sheen=smoothstep(.83,.99,dot(reflection,normalize(float3(-.16,.48,.84))));
                spec+=WindowReflection(reflection)*(kind==5?.012:.116);
                spec+=float3(.83,.72,.56)*(sheen*.052+direct*pow(saturate(dot(n,normalize(v+sunDir))),56)*.95);
            }
            float3 color=c*(fill+float3(1.79,1.48,1.26)*direct*lambert)+spec;
            return half4(color*shade*lerp(.31,1,ao)*i.albedo.a*_TripLight.rgb,1);
        }
        ENDHLSL
    }
    UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    UsePass "Universal Render Pipeline/Lit/DepthOnly"
    UsePass "Universal Render Pipeline/Lit/DepthNormals"
}
}
