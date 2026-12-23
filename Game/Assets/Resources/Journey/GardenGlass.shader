// SPDX-License-Identifier: LicenseRef-MITNC-1.0
Shader "ArPet/GardenGlass" {
Properties {
    _Finish ("Finish",Float)=6
    _Mode ("Water, glass, bubble, stream or film",Float)=0
    _Side ("Cull",Float)=2
}
SubShader{
    Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent"}
    Pass {
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull [_Side]
        HLSLPROGRAM
        #pragma vertex vert
        #pragma fragment frag
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
        float _Mode,_Surge;
        float4 _Wake,_PreviousWake,_Level;
        struct V {float4 clip:SV_POSITION;float3 w:TEXCOORD0;float3 n:TEXCOORD1;float2 local:TEXCOORD2;};
        // Two independent damped packets. Return height and radial derivative.
        float3 pulse(float2 p,float4 src){
            float2 d=p-src.xz;
            float r=max(.00001,length(d)),age=src.w;
            float x=r-age*.189;
            float envelope=.00092*exp(-abs(x)*64-age*1.65)*saturate(age*24)*saturate(2.0-age);
            float wave=sin(445*x);
            return envelope*float3(wave,d/r*(445*cos(445*x)-64*sign(x)*wave));
        }
        V vert(float3 p:POSITION,float3 n:NORMAL){
            V o;o.w=TransformObjectToWorld(p);o.local=p.xz;
            if(_Mode<.5){
                float3 wave=pulse(o.w.xz,_Wake)+pulse(o.w.xz,_PreviousWake);
                float r=length(p.xz);
                o.w.y+=wave.x*(1-smoothstep(.059,.064,r))+.00068*smoothstep(.061,.064,r);
            }
            o.clip=TransformWorldToHClip(o.w);
            o.n=TransformObjectToWorldNormal(n);return o;
        }
        float hash(float2 x){float3 u=frac(x.xyx*float3(.138,.117,.119));u+=dot(u,u.yzx+31);return frac((u.x+u.y)*u.z);}
        float reflection(float3 p,float3 d){
            float2 q=p.xy+d.xy*(.265-p.z)/max(.045,d.z);
            float frame=abs(frac(q.x/.12+.5)-.5)*.12;
            float rail=abs(frac(q.y/.22+.535)-.5)*.22;
            float fade=smoothstep(.015,.24,d.z)*smoothstep(.0,.03,q.y)*(1-smoothstep(.31,.51,abs(q.x)))*(1-smoothstep(.47,.71,q.y));
            return fade*(.055+.945*smoothstep(.002,.007,min(frame,rail)))*(.61+2*exp(-length(q-float2(.12,.32))*8));
        }
        half4 frag(V i):SV_Target{
            float3 p=i.w,n=normalize(i.n),v=normalize(_WorldSpaceCameraPos.xyz-p);
            float rim=pow(1-saturate(abs(dot(n,v))),2);
            float glint=pow(saturate(dot(n,normalize(float3(-.48,.67,-.61)))),54);
            float2 screen=GetNormalizedScreenSpaceUV(i.clip);
            float3 sun=normalize(float3(.605,1,1.23));
            float3 warm=float3(1,.86,.61);
            int mode=round(_Mode);
            if(mode==0||mode==10){
                float r=length(i.local);
                float3 wave=mode==0?pulse(p.xz,_Wake)+pulse(p.xz,_PreviousWake):float3(0,0,0);
                float lip=smoothstep(mode==0?.0606:.0496,mode==0?.06365:.052,r);
                float2 slope=wave.yz+lip*i.local/max(.001,r)*.39;
                slope+=sin(p.zx*227+_Time.y*float2(2,3.4))*(mode==0?.003:.005+_Surge*.24);
                n=normalize(n-float3(slope.x,0,slope.y));
                float3 d=reflect(-v,n);
                float light=reflection(p,d);
                float flash=pow(saturate(dot(d,sun)),525);
                float fres=.022+.98*pow(1-saturate(dot(v,n)),5);
                float3 through=SampleSceneColor(saturate(screen+float2(0,.009)+slope*.045));
                float3 tint=mode==10?float3(.27,.54,.26):float3(.67,.81,.78);
                float3 deep=through*tint+float3(.011,.019,.017);
                deep*=mode==10?.58:.87;
                return half4(lerp(deep,warm*(light*.82+.039),fres)+warm*(flash*.18+lip*.38+.53*length(wave.yz)),.84);
            }
            if(mode==1||mode==8){
                float2 cell=p.xy*float2(113,87);
                float2 k=floor(cell);
                float w=hash(k);
                float2 uv=frac(cell)-.5+.58*(float2(hash(k+1),hash(k+2))-.5);
                float drop=(1-smoothstep(.016,.063,length(uv)))*step(.84,w);
                float bloom=exp(-length(p.xy-float2(.12,.31))*9);
                return half4(warm*(.25+bloom+drop*1.9),(mode==8?.17:.023)+.063*bloom+.43*drop);
            }
            if(mode==3||mode==5||mode==6||mode==7||mode==9){
                if(mode==7){
                    clip(_Level.w-dot(p,_Level.xyz));
                    clip(TransformWorldToObject(p).y-.005);
                }
                bool stream=mode==3,body=mode==7||mode==9,olive=mode==6||mode==7;
                if(stream)n=normalize(n+.074*sin(p.y*466+_Time.y*33+float3(0,3,1)));
                float3 d=reflect(-v,n);
                float flash=pow(saturate(dot(d,sun)),317);
                float light=reflection(p,d)+.71*reflection(p,float3(-d.x,d.y,-d.z));
                float2 offset=float2(n.x,-n.y)*float2(.011,.018)*(stream?.51:body?1.46:.77);
                float3 through=SampleSceneColor(saturate(screen+offset));
                float3 tint=olive?float3(.29,.60,.24):float3(.84,.94,.93);
                float3 deep=through*tint+float3(.006,.014,.012);
                if(body)deep=deep*.66+float3(.008,.018,.016);
                float shine=light*(.038+.45*rim)+1.22*flash+.016*max(0,d.y);
                shine+=pow(saturate(dot(d,normalize(float3(-1,.31,-.19)))),48);
                if(stream){
                    float jitter=.78+.22*cos(p.y*512+_Time.y*37);
                    float stripe=pow(saturate(dot(d,normalize(float3(.92,.08,-.36)))),9);
                    shine+=jitter*(.86*rim+.72*stripe+.092+.23*max(0,d.y));
                    deep=deep*.58+float3(.04,.075,.083);
                }else{
                    shine+=.051*rim+.42*pow(rim,4);
                    if(mode==7)shine+=.63*exp(-abs(_Level.w-dot(p,_Level.xyz))*1300);
                }
                float alpha=(stream?.81:body?.72:.22)+.38*rim+.32*shine;
                return half4(deep*(1-.57*rim)+warm*shine+rim*float3(.071,.081,.065),saturate(alpha));
            }
            float3 ref=reflect(-v,n);
            float2 pane=ref.xy/max(.12,abs(ref.z));
            float2 uv=pane*.5+float2(.5,.46);
            float aperture=(1-smoothstep(.47,.51,abs(uv.x-.5)))*(1-smoothstep(.28,.34,abs(uv.y-.5)));
            float win=aperture*smoothstep(.026,.051,abs(frac(uv.x*4)-.5))*smoothstep(.01,.04,abs(uv.y-.5));
            float mu=abs(dot(n,v));
            float phase=2.8+.43*sin(n.x*3.8+p.y*19+_Time.y*.71)+.26*sin(4*n.z+_Time.y)+1.38*n.y;
            float optical=phase*sqrt(.435+.565*mu*mu);
            float3 rainbow=.5+.5*cos(optical*float3(6.9,8.25,9.3));
            float3 pigment=lerp(float3(.54,.67,.73),rainbow,.78);
            float shine=win*lerp(.17,1.35,step(0.,ref.z));
            float arc=pow(saturate(1-abs(n.y+.77)*9),3)*smoothstep(-.9,.03,n.x);
            float3 result=pigment*(.94+rim*.8)+glint*2.3+shine+arc*.39;
            // A slight falloff at grazing incidence keeps the rim legible even
            // over the sunlit casement behind a detached bubble.
            result=lerp(result,pigment*.46,rim*rim*.8);
            float thin=_Mode>3.5?.115:.105;
            return half4(result,saturate(thin+.67*rim+.17*arc+glint*.86+shine*.31));
        }
        ENDHLSL
    }
}
}
