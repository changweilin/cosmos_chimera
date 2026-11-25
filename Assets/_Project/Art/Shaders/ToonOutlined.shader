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
        // 1 multiplies albedo by the vertex colour: procedural parts worn on a UMA body carry their colours per vertex.
        _VertexColor ("Use Vertex Colour", Float) = 0
        // NPC skin marks (npc-uma-looks.md#臉部痕跡): two maps baked per base in its face UV (NpcFaceMarkMaps), strengths
        // and site bits set per resident. Off by keyword, so every other toon material skips the samples.
        [Toggle(_FACE_MARKS)] _FaceMarks ("Face Marks", Float) = 0
        [NoScaleOffset] _MarkMap ("Marks (blush, circles, bags, crow's feet)", 2D) = "black" {}
        [NoScaleOffset] _SpotMap ("Spots (freckles, site id, site cover)", 2D) = "black" {}
        _MarkSoft ("Blush, Freckles, Bags, Circles", Vector) = (0, 0, 0, 0)
        _MarkLines ("Crow's Feet", Float) = 0
        _MarkMoles ("Mole Sites (bits)", Float) = 0
        _MarkAcne ("Acne Sites (bits)", Float) = 0
        // A beast head's dark eye patch rides the circles channel, much darker than a human's under-eye shade.
        _MarkCircleTint ("Circles Tint", Color) = (0.8, 0.74, 0.84, 1)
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
            float _VertexColor;
            half4 _MarkSoft;
            float _MarkLines;
            float _MarkMoles;
            float _MarkAcne;
            half4 _MarkCircleTint;
        CBUFFER_END
        // Optional albedo texture (ACG character hair strands, irises); the default white leaves untextured users unchanged.
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; };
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
            #pragma shader_feature_local_fragment _FACE_MARKS
            #include "CosmiAtmosphere.hlsl"
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float fog : TEXCOORD1; float3 positionWS : TEXCOORD2; float2 uv : TEXCOORD3; half4 color : COLOR; };
            Varyings Vert(Attributes i)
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
            #if defined(_FACE_MARKS)
            TEXTURE2D(_MarkMap); TEXTURE2D(_SpotMap); SAMPLER(sampler_linear_clamp);

            // Bit `id` of a site mask held in a float (exact below 2^24, and there are at most 20 sites).
            float SiteOn(float mask, float id) { return fmod(floor(mask * exp2(-id) + 1e-3), 2.0); }

            // Marks multiply the albedo, so they darken or redden whatever skin tone they sit on.
            half3 FaceMarks(half3 albedo, float2 uv)
            {
                half4 m = SAMPLE_TEXTURE2D(_MarkMap, sampler_linear_clamp, uv);
                half4 p = SAMPLE_TEXTURE2D(_SpotMap, sampler_linear_clamp, uv);
                albedo *= lerp(half3(1, 1, 1), half3(1.0, 0.7, 0.72), m.r * _MarkSoft.x);
                albedo *= lerp(half3(1, 1, 1), half3(0.62, 0.46, 0.38), p.r * _MarkSoft.y);
                albedo *= lerp(half3(1, 1, 1), half3(0.78, 0.7, 0.72), m.b * _MarkSoft.z);
                albedo *= lerp(half3(1, 1, 1), _MarkCircleTint.rgb, m.g * _MarkSoft.w);
                albedo *= lerp(half3(1, 1, 1), half3(0.6, 0.5, 0.5), m.a * _MarkLines);
                // Site ids are stored nearest-site everywhere, so filtering never mixes two ids where a spot shows.
                float id = round(p.g * 31.0);
                float mole = id < 12.0 ? SiteOn(_MarkMoles, id) : 0.0;
                float acne = id >= 12.0 ? SiteOn(_MarkAcne, id - 12.0) : 0.0;
                albedo = lerp(albedo, albedo * half3(0.36, 0.25, 0.22), p.b * mole);
                albedo = lerp(albedo, albedo * half3(0.95, 0.48, 0.44), p.b * acne);
                return albedo;
            }
            #endif

            half4 Frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                // Same light, cloud shadow and haze as the ground they stand on (CosmiAtmosphere.hlsl), so props and
                // creatures sit in the scene instead of on top of it.
                half3 albedo = _BaseColor.rgb * SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * i.color.rgb;
                #if defined(_FACE_MARKS)
                albedo = FaceMarks(albedo, i.uv);
                #endif
                half3 lit = CosmiToon(albedo, n, i.positionWS, light.color, light.direction, light.shadowAttenuation,
                    _Shadow.rgb, _Bands, SampleSH(n));
                lit += CosmiPointLights(albedo, n, i.positionWS, i.positionCS);
                // Rim: a thin sky-coloured edge on the sunward side separates silhouettes from hazy backgrounds.
                float3 view = normalize(_WorldSpaceCameraPos - i.positionWS);
                float rim = smoothstep(0.62, 0.78, 1.0 - saturate(dot(n, view))) * saturate(dot(n, light.direction) + 0.3);
                lit += _CosmiSkyHorizon.rgb * (rim * 0.22 * _CosmiSkyHorizon.a);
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
            float4 Vert(Attributes i) : SV_POSITION
            {
                if (_OutlineWidth <= 0.0)
                {
                    return float4(0, 0, 0, 0);
                }

                float3 ws = TransformObjectToWorld(i.positionOS.xyz);
                ws += TransformObjectToWorldNormal(i.normalOS) * _OutlineWidth;
                // Pushed away from the camera, hull slivers inside concave folds (a bent knee or elbow) fall behind the
                // surface and vanish, while the silhouette rim, with nothing in front of it, still draws.
                ws += GetViewForwardDir() * _OutlineDepthBias;
                return TransformWorldToHClip(ws);
            }
            half4 Frag() : SV_Target { return _OutlineColor; }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }
}
