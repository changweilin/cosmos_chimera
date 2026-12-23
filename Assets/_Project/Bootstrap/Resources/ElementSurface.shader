Shader "Cosmimera/ElementSurface"
{
    Properties
    {
        _BaseColor("Tint", Color) = (1,1,1,1)
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ _ICE _UPDRAFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../../Art/Shaders/CosmiAtmosphere.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
            CBUFFER_END
            struct Attributes { float3 position : POSITION; half4 color : COLOR; };
            struct Varyings { float4 position : SV_POSITION; float3 local : TEXCOORD0; half3 facet : COLOR; };
            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.position = TransformObjectToHClip(i.position);
                o.local = i.position;
                o.facet = i.color.rgb;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 p = i.local.xz * 2.0;
                float h = i.local.y * 0.5 + 0.5;
                half4 col = _BaseColor;
                #if defined(_UPDRAFT)
                    // A double helix with no angular seam. Fade both cylinder caps completely.
                    float2 axis = float2(cos(h * 7.0 - _Time.y * 3.0), sin(h * 7.0 - _Time.y * 3.0));
                    float ribbon = abs(dot(axis, p)) / max(length(p), 0.001);
                    float stroke = smoothstep(0.92, 0.99, ribbon);
                    float lip = smoothstep(0.975, 0.997, ribbon);
                    col.rgb = lerp(half3(0.045, 0.39, 0.43), col.rgb + 0.27, lip);
                    col.a *= (0.05 + 1.45 * stroke + 1.7 * smoothstep(0.992, 1.0, ribbon))
                        * smoothstep(0.0, 0.15, h) * (1.0 - smoothstep(0.56, 1.0, h));
                #elif defined(_ICE)
                    float frost = CosmiNoise(float3(p * 5.0, 7.0));
                    float bevel = 1.0 - smoothstep(0.01, 0.09, abs(h - 0.84));
                    float glint = 1.0 - smoothstep(0.015, 0.07, abs(frac(dot(p, float2(0.38, 0.19)) - _Time.y * 0.18) - 0.5));
                    col.rgb *= i.facet * lerp(half3(0.24, 0.61, 0.9), half3(0.88, 0.98, 1), h);
                    col.rgb += bevel * 0.34 + smoothstep(0.53, 0.57, frost) * (0.12 + glint * 0.35);
                #else
                    float r = length(p);
                    float wave = sin(p.x * 11.0 + _Time.y) * sin(p.y * 8.0 - _Time.y);
                    float shore = r + wave * 0.047;
                    float rim = smoothstep(0.85, 0.93, shore);
                    float gleam = sin(p.x * 28.0 + wave * 2.0 + _Time.y * 1.3);
                    float sheen = smoothstep(0.82, 0.98, gleam) * smoothstep(0.24, 0.74, wave);
                    float rain = saturate(_CosmiWeatherActive.x);
                    if (rain > 0.0)
                    {
                        float2 tile = float2(p.x * 0.8 - p.y * 0.6, p.x * 0.6 + p.y * 0.8) * 3.5;
                        float2 center = 0.28 + 0.44 * float2(CosmiHash(float3(floor(tile), 5.0)),
                            CosmiHash(float3(floor(tile), 9.0)));
                        float age = frac(_Time.y * 1.65 + CosmiHash(float3(floor(tile), 2.0)));
                        float ring = abs(length(frac(tile) - center) - age * 0.28);
                        sheen += rain * 1.65 * (1.0 - age) * (1.0 - smoothstep(0.01, 0.065, ring));
                    }
                    col.rgb = lerp(col.rgb, _CosmiSkyHorizon.rgb, 0.24) + 0.36 * rim + 0.52 * sheen;
                    col.a *= (0.86 + 0.42 * rim + 0.5 * sheen) * (1.0 - smoothstep(0.94, 1.0, shore));
                #endif
                return col;
            }
            ENDHLSL
        }
    }
}
