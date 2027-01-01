// P1-07 (D0): cel-shaded character/creature material with an inverted-hull outline (vision.md 角色反向外殼描邊).
Shader "Cosmimera/ToonOutlined"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _BaseMap ("Base Map", 2D) = "white" {}
        _Shadow ("Shadow Tint", Color) = (0.55, 0.6, 0.78, 1)
        _Bands ("Light Bands", Float) = 2
        _OutlineColor ("Outline Color", Color) = (0.08, 0.06, 0.1, 1)
        _OutlineWidth ("Outline Width (m)", Float) = 0.025
        _OutlineDepthBias ("Outline Depth Bias (m)", Float) = 0
        // > 0: width grows with camera distance (m per m), capped at _OutlineWidth. 0 keeps the fixed world width.
        _OutlinePerMetre ("Outline Width per Metre of Distance", Float) = 0
        // 1: under the cel style the outline takes a darkened base colour and thins with distance (P1-20 D). Hull-only
        // materials (PlanetLook.OutlineHullMaterial) set 0: they never see the colour of what they outline.
        _OutlineFromBase ("Outline From Base Colour", Float) = 1
        // 1 multiplies albedo by the vertex colour (meshes that carry their colours per vertex).
        _VertexColor ("Use Vertex Colour", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            float4 _BaseMap_ST;
            half4 _Shadow;
            float _Bands;
            half4 _OutlineColor;
            float _OutlineWidth;
            float _OutlineDepthBias;
            float _OutlinePerMetre;
            float _VertexColor;
            float _OutlineFromBase;
        CBUFFER_END
        // Optional albedo texture (ACG character hair strands, irises); the default white leaves untextured users unchanged.
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        struct ToonAttributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; };
        ENDHLSL

        Pass
        {
            Name "ToonForward"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include "CosmiAtmosphere.hlsl"
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float fog : TEXCOORD1; float3 positionWS : TEXCOORD2; float2 uv : TEXCOORD3; half4 color : COLOR; };
            Varyings Vert(ToonAttributes i)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.fog = ComputeFogFactor(p.positionCS.z);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                // Off by default: a mesh without colours may read black here, so only opted-in materials use them.
                // Vertex colours hold the same sRGB values as the _BaseColor set beside them, but nothing converts
                // vertex data to linear: unconverted, a part reads paler and greyer than the skin it sits on.
                o.color = lerp(half4(1, 1, 1, 1), half4(SRGBToLinear(i.color.rgb), i.color.a), _VertexColor);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                // Same light, cloud shadow and haze as the ground they stand on (CosmiAtmosphere.hlsl), so props and
                // creatures sit in the scene instead of on top of it.
                half3 albedo = _BaseColor.rgb * SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * i.color.rgb;
                half3 lit = CosmiToon(albedo, n, i.positionWS, light.color, light.direction, light.shadowAttenuation,
                    _Shadow.rgb, _Bands, SampleSH(n));
                lit += CosmiPointLights(albedo, n, i.positionWS, i.positionCS);
                // Rim: a thin sky-coloured edge on the sunward side separates silhouettes from hazy backgrounds.
                float3 view = normalize(_WorldSpaceCameraPos - i.positionWS);
                float rim = smoothstep(0.62, 0.78, 1.0 - saturate(dot(n, view))) * saturate(dot(n, light.direction) + 0.3);
                lit += _CosmiSkyHorizon.rgb * (rim * 0.22 * CosmiRimGain() * _CosmiSkyHorizon.a);
                return half4(CosmiAtmosphere(lit, i.positionWS, i.fog, light.direction), 1);
            }
            ENDHLSL
        }

        Pass
        {
            // SRPDefaultUnlit is the second pass URP draws for an opaque object without a custom renderer feature.
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "CosmiAtmosphere.hlsl"
            struct OutlineVaryings { float4 positionCS : SV_POSITION; half4 color : COLOR; };
            OutlineVaryings Vert(ToonAttributes i)
            {
                OutlineVaryings o = (OutlineVaryings)0;
                if (_OutlineWidth <= 0.0)
                {
                    return o;
                }

                float3 ws = TransformObjectToWorld(i.positionOS.xyz);
                float dist = distance(ws, _WorldSpaceCameraPos);
                // A fixed world width is a heavy ring on a face in close-up yet vanishes across a plaza; growing with
                // distance holds it near one screen width until the cap.
                float width = _OutlinePerMetre > 0.0
                    ? min(_OutlineWidth, dist * _OutlinePerMetre)
                    : _OutlineWidth;
                // P1-20 D: past ~12 m a fixed-width hull falls under a pixel at 800p and flickers; thin it and let its
                // colour melt into the body's own so far creatures read as shapes, not as crawling black lines.
                float style = _CosmiStyleB.z * _OutlineFromBase;
                float far = smoothstep(12.0, 40.0, dist) * style;
                width *= 1.0 - 0.55 * far;
                ws += TransformObjectToWorldNormal(i.normalOS) * width;
                // Pushed away from the camera, hull slivers inside concave folds (a bent knee or elbow) fall behind the
                // surface and vanish, while the silhouette rim, with nothing in front of it, still draws.
                ws += GetViewForwardDir() * _OutlineDepthBias;
                o.positionCS = TransformWorldToHClip(ws);
                // Anime line art is a dark shade of the fill, not black. A coarse mip averages hair strands and irises.
                half3 base = _BaseColor.rgb * SAMPLE_TEXTURE2D_LOD(_BaseMap, sampler_BaseMap, TRANSFORM_TEX(i.uv, _BaseMap), 4).rgb;
                base *= lerp(half3(1, 1, 1), SRGBToLinear(i.color.rgb), _VertexColor);
                half3 ink = lerp(_OutlineColor.rgb, CosmiSaturate(base, 1.4) * 0.28, style);
                o.color = half4(lerp(ink, base * 0.6, far * 0.7), _OutlineColor.a);
                return o;
            }
            half4 Frag(OutlineVaryings i) : SV_Target { return i.color; }
            ENDHLSL
        }

        // Keep the forward UnityPerMaterial layout for SRP batching, including shadow draws.
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ColorMask 0
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_instancing
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }
    }
}
