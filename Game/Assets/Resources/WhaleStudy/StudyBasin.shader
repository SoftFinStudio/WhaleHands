// SPDX-License-Identifier: LicenseRef-MITNC-1.0
Shader "ArPet/Whale/StudyBasin"
{
    Properties {
        _Rice ("Rice",Float)=0
        _Portion ("Remaining",Range(0,1))=1
    }
    SubShader {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float _Rice,_Portion;
        CBUFFER_END
        float4 _StudyLamp,_StudyRail,_RailStop;
        struct A {
            float3 p:POSITION;
            float3 n:NORMAL;
            float4 data:TEXCOORD0;
        };
        struct V {
            float4 clip:SV_POSITION;
            float3 p:TEXCOORD0;
            float3 n:TEXCOORD1;
            float4 data:TEXCOORD2;
            float3 local:TEXCOORD3;
        };
        float3 Shape(A a){
            float3 p=a.p;
            if(_Rice>1.5){
                // Start along the edge next to her mouth. Peel the upper
                // spoonful away in front of the next one, retaining its height
                // and distinctive edges until the cut actually reaches it.
                float taken=saturate((_Rice-1)-3*_Portion);
                if(_Rice<2.5){
                    // The last spoonful slides into the near lip as she
                    // tips up the basin. The centre of the curve follows
                    // the steel so there is no detached ball over the floor.
                    float3 bend=float3(-.002,.00655,.032);
                    float3 end=float3(0,.0314,.0465);
                    float u=saturate(taken+.055*taken*(1-taken)*sin(223*p.x+162*p.z));
                    p=lerp(lerp(p,bend,u),lerp(bend,end,u),u);
                }else{
                    float phase=.28-4.7*p.z+2.9*p.x*(_Rice==3?1:-1)
                                +.053*sin(p.x*178+p.z*101);
                    float lift=smoothstep(clamp(phase,0.,.67),clamp(phase+.39,.34,1.),taken);
                    p.y=lerp(p.y,.00207,lift);
                    p.xz*=1-lift*.64;
                    p.z+=lift*.0116;
                }
            }
            return p;
        }
        V BasinVertex(A a){
            V o;
            o.local=Shape(a);
            o.p=TransformObjectToWorld(o.local);
            o.n=TransformObjectToWorldNormal(a.n);
            o.clip=TransformWorldToHClip(o.p);
            o.data=a.data;
            return o;
        }
        ENDHLSL

        Pass {
            Name "Polished steel and rice"
            Tags { "LightMode"="UniversalForward" }
            Cull Back ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex BasinVertex
            #pragma fragment BasinFragment

            float Bell(float x){return exp2(-x*x);}
            float Hash(float x){
                x=frac(x*.1031);
                x*=x+33.33;
                return frac(x*(x+x));
            }
            float Brushing(float x){
                float t=frac(x);
                return lerp(Hash(floor(x)),Hash(floor(x)+1),t)-.5;
            }
            // A broad vertical reflection, softened by the brushed surface.
            float Card(float3 r,float3 d,float w,float h){
                float3 x=normalize(float3(d.z,0,-d.x));
                float3 y=cross(d,x);
                float u=dot(r,x)/w,v=dot(r,y)/h;
                return exp2(-u*u-v*v*v*v)*smoothstep(.05,.46,dot(d,r));
            }
            float3 Room(float3 ray,float3 pos){
                // The front of the diorama is open. The steel receives a cool
                // overhead fill, floor bounce and warm strips from the joinery.
                float train=saturate(_StudyRail.w);
                float late=train*saturate(_RailStop.w);
                float floorY=ray.y+.075*ray.x-.046*ray.z;
                float3 col=lerp(float3(.42,.439,.475),float3(.73,.773,.813),smoothstep(-.45,.73,ray.y));
                col+=float3(.20,.142,.083)*Bell((floorY+.53)*5.8);
                col-=float3(.237,.25,.27)*Bell((floorY+.057)*8.5);
                col+=float3(.142,.149,.168)*Bell((floorY-.124)*10.);
                col-=float3(.146,.16,.165)*Bell((ray.x-.55*ray.y+.13)*5.3)*saturate(-ray.z+.31);
                col+=float3(.37,.4,.447)*Card(ray,normalize(float3(-.45,-.68,-.51)),.206,.72);
                col+=float3(.35,.322,.25)*Card(ray,normalize(float3(.76,-.54,-.28)),.155,.76);
                col+=float3(.25,.245,.244)*Card(ray,normalize(float3(-.89,.19,.25)),.32,.97);
                col+=float3(.18,.151,.117)*Card(ray,normalize(float3(.58,.53,-.53)),.28,.38);
                // Project a soft image of the casement onto the actual reflection
                // ray. Translating the bowl changes the parallax of the crossbars.
                float2 hit=pos.xy+ray.xy*((.349-pos.z)/max(.075,ray.z));
                float2 uv=(hit-float2(-.089,.272))/float2(.222,.186);
                float spread=.17+min(.37,length(fwidth(uv))*.55);
                float2 opening=1-smoothstep(1-spread,1+spread,abs(uv));
                float edge=opening.x*opening.y*smoothstep(.12,.48,ray.z);
                float panes=smoothstep(.015,.16,abs(uv.x))*smoothstep(.01,.15,abs(uv.y+.395));
                float3 sun=lerp(float3(1.05,1.10,1.14),float3(1.21,.871,.655),train);
                sun=lerp(sun,float3(.52,.583,.83),late);
                col=lerp(col,sun,edge*(.39+.61*panes));
                col=lerp(col,col*float3(.67,.73,.81),late*.52);
                return col;
            }
            float3 Steel(V i,float3 n,float3 view){
                float3 local=i.local*1000;
                float radius=length(local.xz);
                float3 axis=TransformObjectToWorldDir(float3(0,1,0));
                float3 tangent=TransformObjectToWorldDir(float3(-local.z,0,local.x)+float3(.0001,0,0));
                float3 r=reflect(-view,n);
                float3 col=Room(r,i.p);
                float inside=i.data.z;
                float base=1-smoothstep(29.,39.,radius);
                float y=saturate(local.y/31.);
                float path=i.data.x;
                float dx=fwidth(path);
                // Fine circular tooling fades below a pixel instead of shimmering.
                float fine=Brushing(path*7.71)*(1-smoothstep(.056,.24,dx));
                float broad=Brushing(path*2.42)*(1-smoothstep(.21,.66,dx));
                float stroke=(.076*fine+.048*broad);
                float flatness=abs(dot(n,axis));
                float radial=smoothstep(.32,4.,radius);
                float3 key=normalize(float3(-.48,.86,.51));
                float3 halfway=normalize(view+key);
                float sweep=dot(tangent,halfway);
                float fan=Bell(6.8*sweep)+.34*Bell(18.*sweep);
                float sheen=Bell(11*dot(tangent,normalize(view+float3(.58,.56,-.59))));
                col+=radial*flatness*(.154*fan+.077*sheen-.053);
                col-=base*(1-inside)*(.098+.088*Bell(4.8*(abs(sweep)-.44)));
                // Cavity bounce and the darker reflection of the inside wall.
                float bowl=inside*(1-smoothstep(24.,30.,local.y));
                col*=1-bowl*(.13+.165*Bell((radius-33.)*.31));
                col+=float3(.062,.067,.081)*base*inside;
                col+=float3(.062,.049,.035)*inside*(1-y)*saturate(_Portion*3);
                // Broad soft contact where the last spoonful rests inside.
                float bowlShadow=1-smoothstep(14.,35.,length(local.xz+float2(9,5)));
                col*=1-bowlShadow*inside*(1-y)*.31*saturate(_Portion*4);
                float facing=saturate(dot(n,view));
                col+=.125*pow(1-facing,3);
                col+=stroke;
                col*=i.data.y;
                float3 toLamp=_StudyLamp.xyz-i.p;
                float light=_StudyLamp.w/(1+dot(toLamp,toLamp)*25);
                col+=light*float3(.98,.655,.31)*(.082+.82*pow(saturate(dot(r,normalize(toLamp+1.e-6))),48));
                // The underside of the foot rests in a tight contact shadow.
                col*=lerp(.58,1,smoothstep(-.001,.004,i.p.y));
                // Keep the brightest reflection silver even when the underside
                // faces the casement. Preserve the small pressed concentric rings.
                float3 bright=max(0,col-.734);
                return min(col,.734)+.292*(1-exp(-3.37*bright));
            }
            float3 Rice(V i,float3 n,float3 view){
                float3 key=normalize(float3(-.48,.80,.36));
                float ndl=dot(n,key);
                float facing=saturate(dot(n,view));
                float size=length(fwidth(i.local))*1000;
                float detail=1-smoothstep(.285,1.1,size);
                float pile=step(1.5,_Rice);
                // Transmitted sky through the top millimetre and the clump.
                // Slightly cool between grains, warm over the white cores.
                float surface=lerp(lerp(.65,.32,i.data.x),i.data.x,pile);
                float centre=lerp(.445,i.data.y,pile);
                float tint=lerp(i.data.y,i.data.z,pile);
                float window=lerp(.78,i.data.a,pile);
                float edge=saturate((.784-surface)*1.99);
                float fill=saturate((.66-centre)*2.85);
                float seam=saturate((surface-.53)*2.3);
                float warm=saturate(.50*tint+.25*window+.20*fill);
                float3 colour=lerp(float3(.782,.817,.888),float3(1.,.951,.841),warm*.691);
                // Use the self-occlusion of the near starch and the wider
                // spoonful separately. Preserve variation where many tips
                // catch the same patch of light from the casement.
                float tuck=saturate((surface-.363)*2.20);
                float body=saturate((.56-centre)*4.03);
                float milk=smoothstep(.09,.65,tint)*(1-.70*smoothstep(.67,.988,tint));
                float moisture=smoothstep(.11,.94,tint);
                // Stuck to the cooked surface, so small changes in roughness
                // follow the grain rather than drifting with the camera.
                float fleck=Brushing(dot(i.local,float3(-1440.,992.,750.))+2.5*tint);
                float flake=Brushing(dot(i.local,float3(832.,1044.,-1372.))+fleck*2.27+4.25*tint);
                flake=(flake+.63*fleck)*(1-smoothstep(.142,.377,size));
                float gloss=saturate(moisture*.69+window*.36+.22*flake*detail);
                colour*=.811+.102*edge+.089*fill+.041*window;
                colour-=float3(.046,.032,.020)*seam;
                colour+=float3(.113,.106,.095)*(ndl*.59+.07);
                colour+=float3(.029,.027,.031)*pow(1-facing,2)*edge;
                colour+=milk*(.043-.046*facing);
                colour+=.029*flake;
                colour+=.061*(tint-.49);
                float3 halfDir=normalize(view+key);
                float nh=saturate(dot(n,halfDir));
                float wet=gloss*gloss;
                float flash=pow(nh,56+148*wet);
                float film=pow(nh,13+28*gloss);
                // A few small damp highlights. Turn the rest into a soft
                // response on the sides without broad white plastic lobes.
                float sheen=window*detail*(.019*(1-.65*gloss)*film+.108*wet*flash);
                colour+=.042*body-.009-.043*tuck;
                colour*=float3(1.008,1.002,.993);
                float wall=saturate((length(i.local.xz)-.023)*44);
                float depth=saturate((.031-i.local.y)*37)*pile;
                colour*=1-depth*(.044+.137*wall);
                float3 toLamp=_StudyLamp.xyz-i.p;
                colour+=_StudyLamp.w/(1+dot(toLamp,toLamp)*25)*float3(.034,.024,.012)*(.55+.45*ndl);
                float3 highlights=max(0,colour-.925);
                colour=min(colour,.925)+.067*(1-exp(-15.8*highlights));
                colour+=sheen*saturate(1.84-1.00*colour);
                colour*=lerp(1,float3(.88,.841,.818),saturate(_StudyRail.w*_RailStop.w));
                return colour;
            }
            half4 BasinFragment(V i):SV_Target {
                float3 n=normalize(i.n);
                float3 v=normalize(_WorldSpaceCameraPos.xyz-i.p);
                float3 c;
                [branch] if(_Rice>.5)c=Rice(i,n,v);
                else c=Steel(i,n,v);
                return half4(SRGBToLinear(saturate(c)),1);
            }
            ENDHLSL
        }
        Pass {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            Cull Back ZWrite On ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowVertex
            #pragma fragment Depth
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection,_LightPosition;
            float4 ShadowVertex(A a):SV_POSITION{
                float3 p=TransformObjectToWorld(Shape(a));
                float3 n=TransformObjectToWorldNormal(a.n);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 light=normalize(_LightPosition-p);
                #else
                float3 light=_LightDirection;
                #endif
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(p,n,light)));
            }
            half4 Depth():SV_Target{return 0;}
            ENDHLSL
        }
    }
}
