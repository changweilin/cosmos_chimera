Shader "Cosmimera/HomesteadHologram"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.28, 0.82, 0.98, 0.42)
        _RimPower ("Rim Power", Range(0.5, 6.0)) = 2.0
        _ScanFreq ("Scanline Freq", Float) = 18.0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _RimPower;
                float _ScanFreq;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 viewDirWS : TEXCOORD1;
                float localY : TEXCOORD2;
            };

            Varyings Vert(Attributes i)
            {
                Varyings o;
                float3 worldPos = TransformObjectToWorld(i.positionOS.xyz);
                o.positionHCS = TransformWorldToHClip(worldPos);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.viewDirWS = GetWorldSpaceViewDir(worldPos);
                o.localY = i.positionOS.y;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half3 n = normalize(i.normalWS + half3(0.0, 1e-5, 0.0));
                half3 v = normalize(i.viewDirWS + half3(0.0, 0.0, 1e-5));
                half ndotv = saturate(abs(dot(n, v)));
                half rim = pow(1.0 - ndotv, _RimPower);
                half scan = 0.82 + 0.18 * sin(i.localY * _ScanFreq - _Time.y * 4.5);
                half alpha = saturate(_BaseColor.a * (0.45 + 0.85 * rim) * scan);
                half3 rgb = _BaseColor.rgb * (0.85 + 0.55 * rim);
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
