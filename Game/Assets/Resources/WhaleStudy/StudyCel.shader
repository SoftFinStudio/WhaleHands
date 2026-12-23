// SPDX-License-Identifier: LicenseRef-MITNC-1.0
Shader "ArPet/Whale/Study cel"
{
 Properties {
  _Mood("Expression",Float)=0
  _MainTex("Source",2D)="white"{}
  _Features("Filtered expression",2D)="black"{}
  _Kind("Surface",Float)=0
  _Silk("Silk",2D)="white"{}
  _Eyes("Eyes",2D)="white"{}
  _Flat("Flat",2D)="white"{}
 }
 SubShader {
  Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry"}
  HLSLINCLUDE
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
  #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
  TEXTURE2D(_Silk); SAMPLER(sampler_Silk);
  TEXTURE2D(_Eyes); SAMPLER(sampler_Eyes);
  TEXTURE2D(_Flat); SAMPLER(sampler_Flat);
  TEXTURE2D(_Features); SAMPLER(sampler_Features);
  #include "StudyExpression.hlsl"
  float4 _StudyLamp, _WhaleHead;
  CBUFFER_START(UnityPerMaterial)
   float4 _MainTex_TexelSize;
   float _Kind, _Mood;
  CBUFFER_END
  struct App { float4 p:POSITION; float3 n:NORMAL; float4 c:COLOR; float2 uv:TEXCOORD0; float3 orig:TEXCOORD1; };
  struct V { float4 p:SV_POSITION; float3 n:TEXCOORD0; float4 c:COLOR; float2 uv:TEXCOORD1; float3 orig:TEXCOORD2; float3 world:TEXCOORD3; };
  V mainVert(App a){
   V o;o.p=TransformObjectToHClip(a.p.xyz);o.n=TransformWorldToViewDir(TransformObjectToWorldNormal(a.n));
   o.c=a.c;o.uv=a.uv;o.orig=a.orig;o.world=TransformObjectToWorld(a.p.xyz);return o;
  }
  V outlineVert(App a){
   V o=mainVert(a);
   // Draw a subpixel-stable inverted hull. Moving the outline only
   // across the picture plane keeps it out of adjacent dress folds.
   float px=clamp(.00038*_ScaledScreenParams.y/max(.15,o.p.w),.84,2.3);
   px*=(_Kind==0?.84:1.);
   float2 outward=o.n.xy*float2(1.,_ProjectionParams.x);
   o.p.xy+=outward*(2.*px*o.p.w/_ScaledScreenParams.xy);
   // Inset ink very slightly in depth so the material wins at shallow creases.
   o.p.z+=UNITY_MATRIX_P[2][3]*(-.00012/max(.15,o.p.w));
   return o;
  }
  half4 ink(V i):SV_Target{
   float lift=saturate(dot(i.n.xy,float2(-.52,.76)));
   return half4(lerp(float3(.009,.010,.031),float3(.036,.037,.098),lift),1);
  }
  half4 shade(V i):SV_Target {
   float3 n=normalize(i.n);
   float d=dot(n,normalize(float3(-.38,.64,.72)));
   float3 c=i.c.rgb;
   if(i.uv.x>1.5)c=SAMPLE_TEXTURE2D(_Silk,sampler_Silk,float2(i.uv.x-2,1.-i.uv.y)).rgb;
   float3 shadow=c*float3(.55,.575,.715)+float3(.016,.016,.04);
   float3 med=c*float3(.775,.786,.861)+float3(.012,.012,.031);
   float feather=clamp(.58*fwidth(d),.075,.29);
   float3 color=lerp(lerp(shadow,med,smoothstep(-.265-feather,-.265+feather,d)),
                     c,smoothstep(.175-feather,.175+feather,d));
   float soft=dot(n,normalize(float3(-.48,.72,.68)));
   color*=.92+.115*soft;
   // Cool bounce below the jaw and soft window light over the left edge.
   float rim=pow(saturate(1.-abs(n.z)),2.8);
   color+=float3(.076,.096,.139)*rim*saturate(-n.x+.25*n.y);
   color+=float3(.019,.032,.05)*saturate(-n.y);
   color+=float3(.07,.094,.153)*smoothstep(.71,.99,1.-abs(n.z))*smoothstep(.12,.58,d);
   float spec=saturate(dot(n,normalize(float3(-.35,.55,1.5))));
   color+=float3(.046,.061,.091)*pow(spec,16.)+float3(.022,.036,.053)*pow(spec,56.);
   if(_Kind==0){
    // A cool partial shadow from the chin travels over the collar and
    // sleeves as she bends forward. Keep the ivory edge of the apron.
    float3 toHead=(_WhaleHead.xyz-i.world)*float3(1.,1.,1.12);
    float shade=smoothstep(.009,.037,toHead.y)*(1.-smoothstep(.032,.063,length(toHead)));
    color*=lerp(1.,float3(.73,.755,.853),shade);
    // Preserve embroidered indigo cloth while keeping the pale apron
    // from clipping to solid white in direct light.
    float ivory=smoothstep(.68,.91,min(c.r,min(c.g,c.b)));
    color=lerp(color,min(color,float3(.993,.969,.933))*(.94+.057*saturate(.5+d)),ivory);
   }
   if(_Kind==2){
    float3 p=i.orig;float ax=abs(p.x);
    // Keep the deep blue of the lower curls, catching window light on
    // the ridges. Use rest coordinates to avoid crawling as strands swing.
    float tips=1.-smoothstep(31.,92.,p.z);
    color*=lerp(float3(.98,.99,1.),float3(.87,1.05,1.13),tips);
    color+=float3(.047,.105,.16)*tips*smoothstep(.23,.88,soft);
    if(p.z>102.&&p.z<126.&&p.y< -8.){
     float dz=p.z-114.+.006*p.x*p.x-.038*p.x;
     float ed=abs(dz+.26*sin(p.x*1.23)),rx=p.x-.38*dz;
     float brush=min(min(abs(rx+2.)/3.32,abs(rx-2.75)/.65),min(abs(rx+14.25)/1.37,abs(rx-14.74)/2.18));
     float island=smoothstep(.03,.45,-dz*.15+.52+.38*cos(rx*1.2));
     color=lerp(color,float3(.45,.71,.88),(.22+.15*island)*(1.-smoothstep(.81,1.1,brush*brush+ed*ed*.36))*smoothstep(8.,18.,-p.y));
    }
    if(i.uv.y>.49){
     float edge=p.z-(85.18+.025*(ax-43.)*(ax-43.)+.35*cos(ax*1.52));
     color=lerp(color,float3(.77,.863,.956)*(.91+.12*soft),1.-smoothstep(-.25-.45*fwidth(edge),.125+.45*fwidth(edge),edge));
    }
   }
   if(_Kind==1){
    color=lerp(c,float3(.899,.669,.622),.45*(1.-smoothstep(-.29,-.19,d)));
    float fringeShade=smoothstep(89.,104.,i.orig.z)*smoothstep(7.,18.,-i.orig.y);
    color*=lerp(1.,float3(.975,.911,.891),fringeShade);
    color=StudyExpression(color,i.uv,_Mood);
   }
   float3 fromLamp=_StudyLamp.xyz-i.world;
   color+=_StudyLamp.w*exp(-dot(fromLamp,fromLamp)*37.)*float3(.12,.061,.019)*(.45+.55*saturate(d));
   return half4(SRGBToLinear(saturate(color)),1);
  }
  // Filter the two expression layers in premultiplied form. Transparent
  // atlas texels have black RGB, so filtering straight RGBA creates dark halos.
  struct BlitV { float4 p:SV_POSITION; float2 uv:TEXCOORD0; };
  BlitV copyVert(float4 p:POSITION,float2 uv:TEXCOORD0){
   BlitV o;o.p=TransformObjectToHClip(p.xyz);o.uv=uv;return o;
  }
  float4 feature(float2 uv){
   float4 a=SAMPLE_TEXTURE2D_LOD(_Flat,sampler_Flat,uv,0);
   float4 b=SAMPLE_TEXTURE2D_LOD(_Eyes,sampler_Eyes,uv,0);
   a.rgb*=a.a;b.rgb*=b.a;return lerp(a,b,.62);
  }
  float4 copyFrag(BlitV i):SV_Target{
   float2 s=.5*_MainTex_TexelSize.xy;
   return (feature(i.uv+s)+feature(i.uv-s)+feature(i.uv+s*float2(1,-1))+feature(i.uv+s*float2(-1,1)))*.25;
  }
  ENDHLSL
  Pass {
   Name "WhaleInk" Tags{"LightMode"="SRPDefaultUnlit"}
   Cull Front ZWrite On
   HLSLPROGRAM
   #pragma vertex outlineVert
   #pragma fragment ink
   ENDHLSL
  }
  Pass {
   Name "WhaleCel" Tags{"LightMode"="UniversalForward"}
   Cull Back ZWrite On
   HLSLPROGRAM
   #pragma vertex mainVert
   #pragma fragment shade
   ENDHLSL
  }
  Pass {
   Name "StudyExpressions" Tags{"LightMode"="WhaleAtlas"}
   Cull Off ZWrite Off ZTest Always
   HLSLPROGRAM
   #pragma vertex copyVert
   #pragma fragment copyFrag
   ENDHLSL
  }
 }
}
