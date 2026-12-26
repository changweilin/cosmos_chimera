// P3-35 / P3-38: translucent helical wind-stream ribbons for tornadoes, dust devils, and ground eddies.
// uv.x = distance along the spiral ribbon (0..1, bottom to top), uv.y = across ribbon width (0..1).
// Vertex color rgb carries the wind tint (cool cyan-white air / warm sandy dust); vertex alpha fades both ends.
Shader "Cosmimera/WindVortex"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.88, 0.96, 1.0, 0.85)
        _HighlightColor ("Highlight Color", Color) = (1.0, 1.0, 1.0, 1.0)
        _ScrollSpeed ("Scroll Speed", Float) = 1.6
        _StreakFreq ("Streak Frequency", Float) = 6.0
        _Opacity ("Opacity", Range(0, 1)) = 0.72
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _HighlightColor;
                float _ScrollSpeed;
                float _StreakFreq;
                float _Opacity;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float fog : TEXCOORD1;
            };

            float Hash12(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            float Noise2(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(
                    lerp(Hash12(i), Hash12(i + float2(1.0, 0.0)), f.x),
                    lerp(Hash12(i + float2(0.0, 1.0)), Hash12(i + float2(1.0, 1.0)), f.x),
                    f.y);
            }

            Varyings Vert(Attributes i)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(ws);
                o.color = i.color;
                o.uv = i.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                // Soft cross-ribbon profile so every helical strip reads as an airy wind current, never a hard tape.
                float across = abs(i.uv.y - 0.5) * 2.0;
                float edgeSoft = 1.0 - smoothstep(0.18, 1.0, across);

                // Layered flowing streaks scrolling upward along the spiral.
                float t = _Time.y * _ScrollSpeed;
                float flowA = sin((i.uv.x * _StreakFreq - t) * 6.2831853 + i.uv.y * 2.2) * 0.5 + 0.5;
                float flowB = Noise2(float2(i.uv.x * (_StreakFreq * 1.4) - t * 1.5, i.uv.y * 4.5));
                float streak = smoothstep(0.20, 0.85, flowA * 0.55 + flowB * 0.60);
                float coreLine = 1.0 - smoothstep(0.0, 0.36, across);

                half3 col = lerp(_BaseColor.rgb, _HighlightColor.rgb, saturate(streak * 0.65 + coreLine * 0.45)) * i.color.rgb;
                float alpha = edgeSoft * (0.28 + 0.72 * streak) * i.color.a * _Opacity * _BaseColor.a;
                col = MixFog(col, i.fog);
                return half4(col, saturate(alpha));
            }
            ENDHLSL
        }
    }
}
