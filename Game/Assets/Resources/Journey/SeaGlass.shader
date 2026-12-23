// SPDX-License-Identifier: LicenseRef-MITNC-1.0
Shader "ArPet/SeaGlass"{
Properties{_Finish("Finish",Float)=6}
SubShader{
    Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent"}
    Pass{
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite On
        Cull Back
        HLSLPROGRAM
        #pragma vertex vert
        #pragma fragment frag
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
        float _Clock,_Spread;
        struct V{float4 clip:SV_POSITION;float3 w:TEXCOORD0;float3 n:TEXCOORD1;float3 p:TEXCOORD2;};
        V vert(float3 p:POSITION,float3 n:NORMAL){
            V o;o.p=p;o.w=TransformObjectToWorld(p);o.clip=TransformWorldToHClip(o.w);o.n=TransformObjectToWorldNormal(n);return o;
        }
        float hash(float2 p){float3 q=frac(p.xyx*float3(.1031,.103,.0973));q+=dot(q,q.yzx+33.33);return frac((q.x+q.y)*q.z);}
        half4 frag(V i):SV_Target{
            float3 n=normalize(i.n),v=normalize(_WorldSpaceCameraPos.xyz-i.w);
            float3 r=reflect(-v,n);
            float nv=saturate(dot(n,v)),fres=pow(1-nv,3);
            float2 screen=GetNormalizedScreenSpaceUV(i.clip);
            float2 offset=float2(n.x,n.y-.31)*float2(-.024,.04);
            float3 refraction=SampleSceneColor(saturate(screen+offset));
            float3 c=refraction*lerp(float3(.14,.51,.37),float3(.04,.37,.35),nv);
            c+=lerp(float3(.033,.312,.276),float3(.005,.066,.079),nv)*(.84-.41*n.y);
            c+=float3(.042,.63,.364)*pow(saturate(-n.y+.1),2);
            float2 pane=r.xy/max(.01,r.z);
            float band=(1-smoothstep(.39,.57,abs(pane.x)))*(1-smoothstep(.26,.35,abs(pane.y)));
            float shine=(1-smoothstep(.053,.123,length((pane-float2(-.22,-.06))*float2(.73,1.6))));
            c+=float3(1,.719,.445)*(band*.84+shine*4.55);
            c+=float3(1,.865,.64)*smoothstep(.88,.988,r.y)*(.115+.34*fres);
            c+=float3(.83,.948,.95)*fres*.59;
            c+=float3(.47,.77,.84)*smoothstep(.981,.999,dot(r,normalize(float3(.78,-.29,-.73))))*_Spread;
            c+=float3(.58,.84,.93)*smoothstep(.973,.995,dot(r,normalize(float3(.61,.71,-.174))));
            // Small internal air inclusions have parallax relative to the skin.
            for(int j=0;j<2;j++){
                float2 a=(i.p.xy+i.p.z*float2(.37,-.33)-n.xy*.0032)*float2(143,132)*(1+j*.83);
                a.y-=.074*_Clock;
                float2 cell=floor(a);float2 d=frac(a)-.5+(float2(hash(cell),hash(cell+17))-.5)*.56;
                float size=.038+.093*hash(cell+11);
                float bead=1-smoothstep(.016,.041,abs(length(d)-size));
                c+=bead*step(.705,hash(cell+73))*float3(.55,.86,.79)*(.45+.41*sin(d.y*29));
            }
            return half4(c,.934);
        }
        ENDHLSL
    }
}
}
