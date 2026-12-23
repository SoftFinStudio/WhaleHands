// SPDX-License-Identifier: LicenseRef-MITNC-1.0
Shader "WhaleHands/Playground"
{
    Properties { _Color("Base", Color) = (1,1,1,1) }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        Pass
        {
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Surface
            {
                float4 position : SV_POSITION;
                float3 normal : TEXCOORD0;
                float3 world : TEXCOORD1;
            };
            float4 _Color;
            Surface vert(appdata_base input)
            {
                Surface o;
                o.position = UnityObjectToClipPos(input.vertex);
                o.normal = UnityObjectToWorldNormal(input.normal);
                o.world = mul(unity_ObjectToWorld, input.vertex).xyz;
                return o;
            }
            fixed4 frag(Surface i) : SV_Target
            {
                float3 n = normalize(i.normal);
                float3 view = normalize(_WorldSpaceCameraPos.xyz - i.world);
                n *= dot(n, view) < 0 ? -1 : 1;
                float3 key = normalize(float3(-.47, .91, -.53));
                float diffuse = saturate(dot(key, n) * .65 + .35);
                float shine = pow(saturate(dot(n, normalize(key + view))), 38);
                float rim = pow(1.0 - saturate(dot(view, n)), 3);
                float3 c = _Color.rgb * (.52 + .51 * diffuse) + .17 * shine + .075 * rim;
                return fixed4(c, 1);
            }
            ENDCG
        }
    }
}
