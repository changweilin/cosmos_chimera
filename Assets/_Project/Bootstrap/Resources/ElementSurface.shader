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
                    // Alternating tapered strokes and a thin wake share a seamless angular frame.
                    float phase = h * (8.5 - 2.0 * h) - _Time.y * 3.0;
                    float2 axis = float2(cos(phase), sin(phase));
                    float2 radial = p / max(length(p), 0.001);
                    float side = dot(axis, radial);
                    float sweep = dot(float2(-axis.y, axis.x), radial) * sign(side);
                    float lift = smoothstep(-0.8, 0.75, sin(h * 10.0 - _Time.y * 4.2) * side);
                    float width = 0.07 + 0.26 * lift;
                    float stroke = 1.0 - smoothstep(width * 0.4, width, abs(sweep));
                    float lip = 1.0 - smoothstep(0.015, 0.095, abs(sweep + width * 0.46));
                    float wake = 1.0 - smoothstep(0.01, 0.055, abs(sweep - width - 0.09));
                    col.rgb = lerp(half3(0.07, 0.57, 0.53), col.rgb + 0.42, lip + wake);
                    col.a *= (1.2 * stroke + 2.5 * lip + 1.6 * wake) * (0.15 + 0.85 * lift)
                        * smoothstep(0.0, 0.15, h) * (1.0 - smoothstep(0.62, 1.0, h));
                    // Entrained spray climbs faster than the main spiral.
                    float spray = saturate(_CosmiWeatherActive.x + _CosmiWeatherActive.y);
                    if (spray > 0.0)
                    {
                        float mist = CosmiNoise(float3(radial * 5.0, h * 12.0 - _Time.y * 6.0));
                        float plume = smoothstep(0.47, 0.82, mist) * (1.0 - smoothstep(0.12, 0.65, abs(sweep)));
                        col.rgb = lerp(col.rgb, half3(0.76, 0.93, 1.0), spray * plume);
                        col.a += spray * plume * 0.38 * smoothstep(0.0, 0.09, h) * (1.0 - smoothstep(0.38, 0.92, h));
                    }
                #elif defined(_ICE)
                    float frost = CosmiNoise(float3(p * 5.0, 7.0));
                    float bevel = 1.0 - smoothstep(0.01, 0.09, abs(h - 0.84));
                    float glint = 1.0 - smoothstep(0.015, 0.07, abs(frac(dot(p, float2(0.38, 0.19)) - _Time.y * 0.18) - 0.5));
                    // Fractures follow three crystal axes. Fade unresolved lines at distance.
                    float2 q = p * 1.65 + (frost - 0.5) * float2(0.17, -0.11);
                    float3 plane = float3(q.x, q.y * 0.866 + q.x * 0.5, q.y * 0.866 - q.x * 0.5);
                    float3 seam = abs(frac(plane + float3(0.18, 0.37, 0.13)) - 0.5);
                    float aa = max(0.009, max(length(ddx(q)), length(ddy(q))));
                    float crack = (1.0 - smoothstep(0.0, aa, min(seam.x, min(seam.y, seam.z))))
                        * saturate(0.038 / aa) * smoothstep(0.32, 0.62, frost) * smoothstep(0.9, 1.0, h);
                    float facet = smoothstep(0.41, 0.53, frost + 0.12 * (seam.x - seam.z));
                    col.rgb *= i.facet * lerp(half3(0.09, 0.31, 0.62), half3(0.65, 0.91, 1), h * (0.48 + 0.52 * facet));
                    col.rgb += bevel * 0.46 + crack * half3(0.68, 0.94, 1.0) + facet * glint * 0.28;
                    col.rgb = lerp(col.rgb, _CosmiSkyHorizon.rgb, 0.22 * h * saturate(_CosmiWeatherActive.x));
                    // Snow gathers on the flat crown, leaving the blue bevel readable.
                    float snow = saturate(_CosmiWeatherActive.y);
                    float powder = smoothstep(0.93, 1.0, h) * snow * smoothstep(0.58, 0.75, frost + snow * 0.35);
                    col.rgb = lerp(col.rgb, half3(0.94, 0.98, 1.0) + 0.12 * glint, powder);
                #else
                    float r = length(p);
                    float wave = sin(p.x * 11.0 + _Time.y) * sin(p.y * 8.0 - _Time.y);
                    float shore = r + wave * 0.015 + 0.16 * CosmiNoise(float3(p * 4.0, 3.7));
                    float rim = smoothstep(0.85, 0.93, shore);
                    float gleam = sin(p.x * 28.0 + wave * 2.0 + _Time.y * 1.3);
                    float sheen = smoothstep(0.82, 0.98, gleam) * smoothstep(0.24, 0.74, wave);
                    float rain = saturate(_CosmiWeatherActive.x);
                    if (rain > 0.0)
                    {
                        float2 tile = float2(p.x * 0.8 - p.y * 0.6, p.x * 0.6 + p.y * 0.8) * 3.5;
                        float2 center = 0.28 + 0.44 * float2(CosmiHash(float3(floor(tile), 5.0)),
                            CosmiHash(float3(floor(tile), 9.0)));
                        float age = frac(_Time.y * (1.1 + center.x) + CosmiHash(float3(floor(tile), 2.0)));
                        float ring = length(frac(tile) - center) - age * 0.28;
                        float width = clamp(length(fwidth(tile)) * 0.45, 0.022, 0.07);
                        float ripple = 1.0 - smoothstep(0.0, width, abs(ring));
                        float trough = 1.0 - smoothstep(0.0, width, abs(ring + 0.045));
                        sheen += rain * (1.0 - age) * (1.75 * ripple - 0.29 * trough);
                    }
                    float3 up = TransformObjectToWorldDir(float3(0, 1, 0));
                    float3 view = GetWorldSpaceNormalizeViewDir(TransformObjectToWorld(i.local));
                    float grazing = 1.0 - saturate(dot(view, up));
                    float reflection = grazing * grazing * (0.68 + 0.13 * wave);
                    half3 sky = lerp(_CosmiSkyZenith.rgb, _CosmiSkyHorizon.rgb, grazing);
                    sky *= lerp(half3(1, 1, 1), half3(0.65, 0.81, 1.0), _CosmiWeatherActive.y);
                    if (_CosmiPlanet.w > 0.0 && _CosmiCloud.x > 0.0)
                    {
                        float3 ray = reflect(-view, up);
                        float deck = max(_CosmiCloud.w, 1.0) * 0.6;
                        float3 hit = TransformObjectToWorld(i.local) + ray * (deck / (1.06 - grazing + wave * 0.035));
                        float cover = CosmiCloudDensity(CosmiUp(hit));
                        sky = lerp(sky, _CosmiSkyHorizon.rgb * half3(0.34, 0.48, 0.69), cover * rain);
                        sky += _CosmiSunColor.rgb * cover * (1.0 - rain) * 0.25;
                    }
                    col.rgb = max(0.0, lerp(col.rgb, sky, 0.16 + reflection) + 0.24 * rim + 0.52 * sheen);
                    col.a *= (0.86 + 0.42 * rim + 0.5 * sheen) * (1.0 - smoothstep(0.94, 1.0, shore));
                #endif
                return col;
            }
            ENDHLSL
        }
    }
}
