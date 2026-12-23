Shader "Cosmimera/WeatherMote"
{
    Properties { [PerRendererData] _Precipitation("Precipitation", Float) = 0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Precipitation;
            CBUFFER_END
            struct Attributes { float4 position : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 position : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.position = TransformObjectToHClip(i.position.xyz);
                o.color = i.color;
                if (_Precipitation > 0.5)
                    o.color.a *= smoothstep(0.35, 1.65, o.position.w);
                o.uv = i.uv * 2.0 - 1.0;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half radius = dot(i.uv, i.uv);
                if (_Precipitation < -0.5)
                {
                    // Rolling steam edges break up the circular billboard as it expands.
                    float2 p = i.uv;
                    float curl = sin(p.x * 7.0 + _Time.y * 1.8) * cos(p.y * 9.0 - _Time.y);
                    radius *= 1.28 + 0.26 * curl + 0.15 * sin(p.y * 15.0 + p.x * 5.0 + _Time.y);
                    i.color.rgb *= 0.91 + 0.11 * p.y + 0.06 * curl;
                }
                else if (_Precipitation > 1.5)
                {
                    // Three intersecting axes, softened to a round flake below a few pixels.
                    float2 q = abs(i.uv);
                    float spoke = min(q.y, abs(dot(q, float2(0.866, -0.5))));
                    float detail = 1.0 - smoothstep(0.14, 0.42, fwidth(i.uv.x));
                    float crystal = 1.0 - smoothstep(0.065, 0.19, spoke);
                    i.color.a *= lerp(1.0, 0.32 + 0.68 * crystal, detail);
                    i.color.rgb += 0.32 * (1.0 - smoothstep(0.0, 0.22, radius));
                }
                else if (_Precipitation > 0.5)
                {
                    float core = 1.0 - smoothstep(0.0, 0.32, radius);
                    i.color.rgb += 0.38 * core;
                    i.color.a *= 0.52 + 0.48 * core;
                }
                return half4(i.color.rgb, i.color.a * (1.0 - smoothstep(0.2, 1.0, radius)));
            }
            ENDHLSL
        }
    }
}
