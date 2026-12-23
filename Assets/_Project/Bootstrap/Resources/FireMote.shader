Shader "Cosmimera/FireMote"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            // Additive: overlapping flame tongues pile up into a white-hot core the way real fire does, and the fire
            // never darkens what is behind it.
            Blend SrcAlpha One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 position : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 position : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.position = TransformObjectToHClip(i.position.xyz);
                o.color = i.color;
                o.uv = i.uv * 2.0 - 1.0;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                // A tongue, not a disc: narrower toward the top of the (velocity-stretched) quad.
                half2 p = i.uv;
                float tip = saturate(0.5 + 0.5 * p.y);
                p.x += tip * 0.17 * sin(p.y * 4.4 - _Time.y * 10.0 + i.color.g * 5.0);
                p.x *= 1.06 + tip * tip * 1.2;
                half r = dot(p, p);
                half soft = 1.0 - smoothstep(0.13, 0.94, r);
                half edge = 1.0 - smoothstep(0.28, 0.39, r);
                return half4(i.color.rgb, i.color.a * (0.56 * soft + 0.34 * edge));
            }
            ENDHLSL
        }
    }
}
