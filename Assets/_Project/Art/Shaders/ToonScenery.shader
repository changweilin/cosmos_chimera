// P1-07 / P3-09: cel-shaded scenery props (trees, rocks, crystals) built by SceneryMeshes.
// REQ: docs/design/vision.md#畫風與沉浸感 — 風場驅動樹; 描邊只用於角色與宙獸, so there is no outline pass here.
// Asset-free like the rest of the scenery: shape detail comes from the mesh, colour detail from vertex colours
// (rgb = baked tint: contact darkening, height gradient, facets; a = 1 − accent mask) and wind weights from UV1
// (x = sway weight, y = flutter phase in (0, 1], 0 = rigid wood). A mesh with neither channel (debris cubes that inherit this material) reads
// as colour 1, accent 0, weight 0: plain _BaseColor, no sway.
Shader "Cosmimera/ToonScenery"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _Accent ("Accent Color (a = strength)", Color) = (1, 1, 1, 0)
        _Shadow ("Shadow Tint", Color) = (0.55, 0.6, 0.78, 1)
        _Bands ("Light Bands", Float) = 3
        _Sway ("Wind Sway (m per m of height)", Float) = 0
        _Translucency ("Backlight Through Leaves", Range(0, 1)) = 0
        _Glow ("Self Glow", Range(0, 2)) = 0
        _FarFade ("Far Layer (m: audit start, haze start, out from, out to; y = 0 off)", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "CosmiAtmosphere.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _Accent;
            half4 _Shadow;
            float _Bands;
            float _Sway;
            float _Translucency;
            float _Glow;
            float4 _FarFade;
        CBUFFER_END

        TEXTURE2D(_CosmiFarMask);
        SAMPLER(sampler_CosmiFarMask);

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            half4 color : COLOR;
            float2 wind : TEXCOORD1;
            float3 anchor : TEXCOORD2; // far layer only: the item's ground point, in object space
        };

        // World position after wind. Shared by the lit and shadow passes so a swaying crown and its shadow move as one.
        float3 SceneryWorld(Attributes i)
        {
            float3 ws = TransformObjectToWorld(i.positionOS.xyz);
            // A loaded near model owns the entire silhouette regardless of distance or camera angle.
            if (_FarFade.y > 0.0)
            {
                float3 anchor = TransformObjectToWorld(i.anchor);
                float d = distance(anchor, _CosmiFarFocus.xyz);
                if (_CosmiFarFocus.w > 0.5 && SAMPLE_TEXTURE2D_LOD(_CosmiFarMask, sampler_CosmiFarMask, i.wind, 0).r > 0.5) return anchor;
                float fade = 1.0 - smoothstep(_FarFade.z, _FarFade.w, d);
                float3 axisUp = SafeNormalize(anchor - _CosmiPlanet.xyz);
                float3 offset = ws - anchor;
                float3 vertical = axisUp * dot(offset, axisUp);
                if (fade <= 0.0) return anchor;
                return anchor + vertical + (offset - vertical) * fade;
            }

            float weight = i.wind.x * _Sway * _CosmiWind.x;
            if (weight <= 0.0)
            {
                return ws;
            }

            // The prop's own +Y is the planet's up where it stands (ScatterField), so no world axis is assumed.
            float3 axis = mul((float3x3)UNITY_MATRIX_M, float3(0, 1, 0));
            float scale = length(axis);
            float3 up = axis / max(scale, 1e-4);
            float3 root = TransformObjectToWorld(float3(0, 0, 0));
            float3 baseWind = CosmiWindDir(up);
            float vortexBoost;
            float3 wind = CosmiWindAt(up, baseWind, vortexBoost);

            // The same gust field as ToonGrass: a front that flattens the meadow reaches the tree above it together.
            float along = dot(root, baseWind);
            float across = dot(root, cross(up, baseWind));
            float wave = max(_CosmiWind.z, 1.0);
            float gust = CosmiNoise(float3(along / wave - _Time.y * _CosmiWind.y, across / (wave * 1.7), 0.5));
            gust = smoothstep(0.35, 0.8, gust);
            float sway = sin(_Time.y * 1.3 + along * 0.21 + across * 0.13);
            float lean = (0.25 + sway * 0.35 + gust * 0.9 + vortexBoost * 1.4 / max(_CosmiWind.x, 0.3)) * weight * scale;

            // Leaves shiver faster than the crown leans; the phase varies between blades.
            // Phase 0 marks wood (trunk, limbs): it leans with the crown but must not swell along its normals.
            float flutter = sin(_Time.y * 4.3 + i.wind.y * 6.2832 + along * 1.7) * (0.25 + gust * 0.75) * weight * scale * 0.22
                * step(1e-4, i.wind.y);
            // Both sides of a folded leaf must move together despite opposite lighting normals.
            ws += wind * lean + up * flutter - up * (lean * lean / max(scale, 1e-4) * 0.5);
            return ws;
        }
        ENDHLSL

        Pass
        {
            Name "SceneryForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 normalAndY : TEXCOORD0; // xyz = world normal, w = object-space Y (contact AO anchor)
                float3 positionWS : TEXCOORD1;
                float4 paint : TEXCOORD2; // xyz = object-space position in metres (pattern anchor), w = fog factor
                half4 color : COLOR;
            };

            Varyings Vert(Attributes i)
            {
                Varyings o;
                float3 ws = SceneryWorld(i);
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                o.normalAndY = float4(TransformObjectToWorldNormal(i.normalOS), i.positionOS.y);
                // Anchored to the object, not the world: brush patches must not swim across a swaying crown or a
                // tumbling boulder.
                float scale = length(mul((float3x3)UNITY_MATRIX_M, float3(0, 1, 0)));
                o.paint = float4(i.positionOS.xyz * scale + TransformObjectToWorld(float3(0, 0, 0)) * 0.37,
                    ComputeFogFactor(o.positionCS.z));
                o.color = i.color;
                // Merged tiles span several depth bands. Use each tree's anchor, not the tile
                // pivot, to narrow the value range toward the outer edge of the visible forest.
                if (_FarFade.y > 0.0)
                {
                    float range = distance(TransformObjectToWorld(i.anchor), _WorldSpaceCameraPos);
                    float depth = smoothstep(_FarFade.y, _FarFade.w, range) * _CosmiSkyHorizon.a;
                    o.color.rgb = lerp(o.color.rgb, _CosmiSkyHorizon.rgb, depth * 0.16);
                }
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalAndY.xyz);
                float3 view = normalize(_WorldSpaceCameraPos - i.positionWS);
                half accentMask = saturate(1.0 - i.color.a);

                half3 albedo = _BaseColor.rgb;
                albedo = lerp(albedo, _Accent.rgb, accentMask * _Accent.a);
                albedo *= i.color.rgb;
                // Two flat brush tones (the terrain's own painterly patches, CosmiBiome.hlsl) instead of a gradient.
                float patch = CosmiNoise(i.paint.xyz * 1.9) * 0.7 + CosmiNoise(i.paint.xyz * 6.1 + 5.0) * 0.3;
                albedo *= lerp(0.93, 1.06, smoothstep(0.42, 0.58, patch));

                // V09: Vertical object-space bark grain so trunk striations never swim during rotation or wind sway.
                if (_FarFade.y < 0.5 && _Translucency < 0.01 && _Sway > 0.001 && _Glow < 0.01)
                {
                    float grain = CosmiNoise(float3(i.paint.x * 5.2, i.paint.y * 0.95, i.paint.z * 5.2));
                    albedo *= lerp(0.90, 1.08, smoothstep(0.32, 0.68, grain));
                }

                // Use the planet normal even on merged far meshes. Break the snowline at brush
                // boundaries so snow rests on crown lobes and ledges, leaving bark and walls exposed.
                float4 weather = _CosmiSceneryWeather;
                float3 up = SafeNormalize(i.positionWS - _CosmiPlanet.xyz);
                float shelf = saturate(dot(n, up) + (patch - 0.5) * 0.68);
                float snow = smoothstep(0.12, 0.72, weather.x * shelf);
                float wet = weather.y * (1.0 - snow);
                albedo *= 1.0 - wet * (0.31 - 0.14 * shelf);
                albedo = lerp(albedo, half3(0.68, 0.44, 0.21), weather.z * shelf * (1.0 - wet) * 0.76);
                albedo = lerp(albedo, half3(0.74, 0.86, 0.98) * (0.86 + 0.24 * patch), snow);

                // V16: Subtle ground-contact AO at non-far bark/rock bases so roots fuse with terrain contact shadows.
                float contactFade = 0.0;
                if (_FarFade.y < 0.5 && _Translucency < 0.01 && i.normalAndY.w < 0.28)
                {
                    contactFade = (1.0 - smoothstep(0.0, 0.28, max(i.normalAndY.w, 0.0))) * CosmiFloorMask(i.positionWS).x;
                    albedo *= 1.0 - contactFade * 0.28;
                }

                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float cloudLight = CosmiCloudLight(i.positionWS);
                half3 lit = CosmiToonLit(albedo, n, i.positionWS, light.color, light.direction, light.shadowAttenuation,
                    cloudLight, _Shadow.rgb, _Bands, SampleSH(n));

                float fresnel = 1.0 - saturate(dot(n, view));

                // V15: Foliage-only translucency & cool-interior/warm-rim split (bark and rocks stay 0% translucent).
                if (_Translucency > 0.001)
                {
                    float leafEdge = saturate(accentMask * 1.65);
                    float canopyCore = saturate(1.0 - leafEdge * 0.9);
                    float nDotL = dot(n, light.direction);
                    float backFace = saturate(0.55 - nDotL);
                    float viewBack = pow(saturate(dot(view, -light.direction)), 2.6);
                    float underside = backFace * viewBack * (0.45 + 0.55 * leafEdge) * (1.0 - canopyCore * 0.45);
                    float edgeRim = fresnel * viewBack * (0.25 + 0.75 * leafEdge) * 0.45;
                    float daylight = saturate((dot(up, light.direction) + 0.05) / 0.25);
                    half3 transTint = lerp(half3(0.68, 0.80, 1.0), half3(1.08, 1.12, 0.60), daylight);
                    float transMask = lerp(0.24, 1.0, light.shadowAttenuation) * cloudLight * (1.0 - snow * 0.75);
                    float softHeadroom = saturate(1.08 - max(max(lit.r, lit.g), lit.b) * 0.72);
                    lit += albedo * light.color * transTint * ((underside + edgeRim) * _Translucency * transMask * softHeadroom);
                    // Cool interior depth vs gentle warm sunlit outer tips for readable clusters in every lighting angle.
                    half3 tempShift = lerp(half3(0.95, 0.99, 1.05), half3(1.04, 1.02, 0.95), leafEdge * saturate(nDotL + 0.35));
                    lit = lerp(lit, lit * tempShift, 0.55 * (1.0 - snow));
                }

                float glint = smoothstep(0.93, 0.995, dot(n, SafeNormalize(view + light.direction)));
                float sparkle = weather.w * smoothstep(0.69, 0.81, patch) * shelf;
                lit += light.color * light.shadowAttenuation * cloudLight *
                    (wet * (glint * 0.43 + fresnel * fresnel * shelf * 0.11) + sparkle * half3(0.48, 0.72, 1.0));
                float rim = smoothstep(0.62, 0.78, fresnel) * saturate(dot(n, light.direction) + 0.3);
                lit += _CosmiSkyHorizon.rgb * (rim * 0.18 * CosmiRimGain() * _CosmiSkyHorizon.a);

                lit += CosmiPointLights(albedo, n, i.positionWS, i.positionCS);
                // Crystals carry their own light, so they stay readable at night and inside cloud shadow.
                if (_Glow > 0.001)
                {
                    lit += albedo * (_Glow * (0.3 + fresnel * fresnel * 0.9));
                }

                return half4(CosmiAtmosphere(lit, i.positionWS, i.paint.w, light.direction), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            // Set by URP's shadow pass; its stock ShadowCasterPass.hlsl declares the same two names.
            float3 _LightDirection;
            float3 _LightPosition;

            float4 Vert(Attributes i) : SV_POSITION
            {
                float3 ws = SceneryWorld(i);
                float3 n = TransformObjectToWorldNormal(i.normalOS);
            #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                float3 lightDir = normalize(_LightPosition - ws);
            #else
                float3 lightDir = _LightDirection;
            #endif
                float4 cs = TransformWorldToHClip(ApplyShadowBias(ws, n, lightDir));
            #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
            #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                return cs;
            }

            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
