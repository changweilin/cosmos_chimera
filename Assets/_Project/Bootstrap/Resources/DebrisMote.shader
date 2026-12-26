// Opaque URP vertex-color shader for 3D particle debris (wind twigs/planks/shingles/leaves/rocks) and magma globs.
// Avoids Cosmimera/ToonScenery's planetary AlphaToMask / accent-alpha channel expectations on ParticleSystem meshes.
Shader "Cosmimera/DebrisMote"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _Emissive ("Emissive", Range(0, 3)) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _Emissive;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                half4 color : COLOR;
                float fog : TEXCOORD1;
            };

            Varyings Vert(Attributes i)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(ws);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.color = i.color;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                Light light = GetMainLight();
                float3 n = normalize(i.normalWS);
                float ndl = dot(n, light.direction) * 0.5 + 0.5;
                // Clean 2-step cel shading keeps small tumbling debris readable in daylight and shadow.
                half band = lerp(0.55h, 1.05h, smoothstep(0.42, 0.54, ndl));
                half3 albedo = _BaseColor.rgb * i.color.rgb;
                half3 col = albedo * (light.color * band + unity_AmbientSky.rgb * 0.45h) + albedo * _Emissive;
                col = MixFog(col, i.fog);
                return half4(col, 1.0h);
            }
            ENDHLSL
        }
    }
}
