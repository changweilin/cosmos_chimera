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
        [HideInInspector] _PackedCrown ("Blade profile in UV0", Float) = 0
        [HideInInspector] _ModularPart ("Imported scenery part", Float) = 0
        [HideInInspector] _ModularBlend ("Harmonize modular vertex hue", Range(0, 1)) = 0
        [HideInInspector] _AlphaToMask ("Alpha To Mask", Float) = 0
        [HideInInspector] _SceneryCull ("Cull", Float) = 2
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _Accent ("Accent Color (a = strength)", Color) = (1, 1, 1, 0)
        _Shadow ("Shadow Tint", Color) = (0.55, 0.6, 0.78, 1)
        _Bands ("Light Bands", Float) = 3
        _Sway ("Wind Sway (m per m of height)", Float) = 0
        _Translucency ("Backlight Through Leaves", Range(0, 1)) = 0
        _Glow ("Self Glow", Range(0, 2)) = 0
        _SurfaceKind ("Surface Kind (0=organic, 1=crystal, 2=metal)", Float) = 0
        _StoneFinish ("Stone Finish", Float) = 0
        [HideInInspector] _GrassFade ("Shelf plant fade", Float) = 0
        _FarFade ("Far Layer (m: audit start, haze start, out from, out to; y = 0 off)", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Cull [_SceneryCull]
        HLSLINCLUDE
        #define _ALPHATEST_ON 1
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "CosmiAtmosphere.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _Accent;
            half4 _Shadow;
            float _Bands;
            float _ModularPart;
            float _ModularBlend;
            float _AlphaToMask;
            float _PackedCrown;
            float _Sway;
            float _Translucency;
            float _Glow;
            float _SurfaceKind;
            float _StoneFinish;
            float _GrassFade;
            float4x4 _ShelfRoots;
            float4 _FarFade;
        CBUFFER_END

        TEXTURE2D(_CosmiFarMask);
        SAMPLER(sampler_CosmiFarMask);

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            half4 color : COLOR;
            float2 profile : TEXCOORD0;
            float2 wind : TEXCOORD1;
            float3 anchor : TEXCOORD2; // far layer only: the item's ground point, in object space
            float2 leaf : TEXCOORD3; // lateral offset, 1 + distance along blade. Zero outside crown blades.
        };

        // glTFast inverts V on all UV sets. AG-01 encodes phase and blade distance there.
        void DecodeModular(inout Attributes i)
        {
            if (_ModularPart < 0.5) return;
            bool evergreen = _ModularPart == 5;
            bool crown = _ModularPart == 2 || evergreen;
            if (_ModularPart == 4) i.wind = 0;
            else if (!crown && _PackedCrown > 0.5) i.wind = i.profile;
            i.wind.y = 1.0 - i.wind.y;
            if (crown && _PackedCrown > 0.5) i.leaf = i.profile;
            i.leaf = crown ? float2(i.leaf.x, 1.0 - i.leaf.y) : 0;
            if (_ModularPart == 3)
            {
                // Leave soil, trellises, grain and fruit at their authored hues.
                half green = saturate((i.color.g - max(i.color.r, i.color.b)) * 6.0) * step(0.001, i.wind.x);
                i.color.rgb *= 1.0 + green * (_CosmiSeason.x * half3(0.35, 0.20, -0.06)
                    + _CosmiSeason.z * half3(0.94, -0.17, -0.46) + _CosmiSeason.w * half3(-0.14, -0.28, 0.06));
            }
            if (_ModularBlend > 0.001)
            {
                half luma = dot(i.color.rgb, half3(0.299, 0.587, 0.114));
                if (_ModularPart == 4)
                {
                    half chroma = max(max(i.color.r, i.color.g), i.color.b) - min(min(i.color.r, i.color.g), i.color.b);
                    half3 neutral = saturate(luma * 2.05);
                    i.color.rgb = lerp(i.color.rgb, neutral * lerp(1.0, 0.88, saturate(chroma * 2.5)), _ModularBlend * 0.90);
                }
                else if (_ModularPart == 1)
                {
                    half3 neutral = saturate(luma * 1.95);
                    i.color.rgb = lerp(i.color.rgb, neutral, _ModularBlend * 0.82);
                }
                else if (crown)
                {
                    half3 neutral = saturate(luma * 1.45 + 0.12);
                    i.color.rgb = lerp(i.color.rgb, neutral, _ModularBlend * 0.62);
                }
            }
            if (crown)
            {
                float tip = saturate(i.leaf.y - 1.0);
                i.color.a = 1.0 - 0.55 * tip;
                i.color.rgb *= 1.0 + _CosmiSeason.z * (evergreen ? half3(0.16, -0.04, -0.14) : half3(1.05, -0.36, -0.59))
                    + _CosmiSeason.w * half3(-0.23, -0.17, 0.07);
            }
        }

        #include "CosmiCanopy.hlsl"

        // World position after wind. Shared by the lit and shadow passes so a swaying crown and its shadow move as one.
        float3 SceneryWorld(Attributes i)
        {
            float3 position = i.positionOS.xyz;
            position.y += CosmiLeafArch(i);
            float3 ws = TransformObjectToWorld(position);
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
                // Retire the crown with the trunk before it becomes a full-height subpixel line.
                return anchor + vertical * saturate(fade * 2.0) + (offset - vertical) * fade;
            }

            // V21: Keep roots strictly locked so trunks/shadows never drift from contact points.
            if (i.positionOS.y <= 0.01)
            {
                return ws;
            }

            float flex = i.wind.x * _Sway;
            float weight = flex * _CosmiWind.x;
            bool windActive = flex > 0.0 && (_CosmiWind.x > 0.0 || _CosmiVortexCount > 0.5);
            float snowLoad = _Sway > 0.001 ? _CosmiSceneryWeather.x : 0.0;
            bool checkBounce = _Sway >= 0.09 && _CosmiBenderCount > 0.5;
            UNITY_BRANCH if (!windActive && snowLoad <= 0.01 && !checkBounce)
            {
                return ws;
            }

            // The prop's own +Y is the planet's up where it stands (ScatterField), so no world axis is assumed.
            float3 axis = mul((float3x3)UNITY_MATRIX_M, float3(0, 1, 0));
            float scale = length(axis);
            float3 up = axis / max(scale, 1e-4);
            float3 root = TransformObjectToWorld(float3(0, 0, 0));

            if (windActive)
            {
                float3 baseWind = CosmiWindDir(up);
                float vortexBoost;
                float3 wind = CosmiWindAt(up, baseWind, vortexBoost);

                // Shared planet-anchored gust field with ToonGrass so canopies and meadows ride the same fronts.
                float3 rel = root - _CosmiPlanet.xyz;
                float along = dot(rel, baseWind);
                float across = dot(rel, cross(up, baseWind));
                float gust = CosmiWindGust(root, up, baseWind);
                float hNorm = saturate(i.positionOS.y);
                float h2 = hNorm * hNorm;
                float tipFrac = saturate(i.wind.x - h2);

                // V21: Layered sway — slow trunk bend + medium branch whip + fast leaf flutter riding on one base curve.
                float trunkSway = CosmiCrownSway(along, across);
                float branchWhip = sin(_Time.y * 2.35 + along * 0.42 + i.wind.x * 1.8) * tipFrac * 0.45;
                float lean = ((0.25 + trunkSway * 0.35 + branchWhip + gust * 0.9) * weight + vortexBoost * 1.4 * flex) * scale;

                // Phase 0 marks wood (trunk, limbs): it bends with the crown base without high-frequency leaf flutter.
                float flutter = sin(_Time.y * 4.6 + i.wind.y * 6.2832 + along * 1.7) * (0.25 + gust * 0.75) * max(weight, vortexBoost * flex) * scale * 0.20
                    * step(1e-4, i.wind.y);
                ws += wind * lean + up * flutter - up * (lean * lean / max(scale, 1e-4) * 0.5);
            }

            // V24: Snow load droops branches gently downward; gusts/shake release part of the weight.
            if (snowLoad > 0.01)
            {
                ws -= up * (snowLoad * i.wind.x * scale * 0.13 * (1.0 - _CosmiWeatherActive.w * 0.35));
            }

            // V23: Flexible understory/shrubs part and spring back around nearby characters/creatures.
            // Rigid vertices cannot receive any of the accumulated displacement.
            if (checkBounce && i.wind.x != 0.0)
            {
                int bCount = min((int)_CosmiBenderCount, COSMI_MAX_BENDERS);
                float3 bounce = 0.0;
                [loop] for (int bi = 0; bi < bCount; bi++)
                {
                    float r = _CosmiBenders[bi].w;
                    float3 away = ws - _CosmiBenders[bi].xyz;
                    float height = dot(away, up);
                    away -= up * height;
                    float d = length(away);
                    if (d < r * 1.6 && r > 0.001)
                    {
                        float push = (1.0 - smoothstep(0.15 * r, r * 1.6, d)) * _CosmiBenderVel[bi].w
                            * (1.0 - smoothstep(r, 2.0 * r, abs(height)));
                        float3 dir = d > 1e-4 ? away / d : normalize(_CosmiBenderVel[bi].xyz + up * 1e-4);
                        bounce += dir * push * 0.35;
                    }
                }
                ws += bounce * (i.wind.x * scale * rsqrt(max(1.0, dot(bounce, bounce) * 4.0)));
            }
            return ws;
        }
        ENDHLSL

        Pass
        {
            Name "SceneryForward"
            Tags { "LightMode" = "UniversalForward" }
            AlphaToMask [_AlphaToMask]

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma shader_feature_local _COSMI_LEAF_CLIP

            #include "CosmiStoneFinish.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 normalAndY : TEXCOORD0; // xyz = world normal, w = object-space Y (contact AO anchor)
                float3 positionWS : TEXCOORD1;
                float4 paint : TEXCOORD2; // xyz = object-space position in metres (pattern anchor), w = fog factor
                float2 leaf : TEXCOORD3;
                half4 shAndCloud : TEXCOORD4; // rgb = SH ambient, w = CosmiCloudLight
                half4 color : COLOR;
            };

            Varyings Vert(Attributes i)
            {
                Varyings o;
                DecodeModular(i);
                o.leaf = LeafCoordinates(i);
                float3 ws = SceneryWorld(i);
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                float scale = length(mul((float3x3)UNITY_MATRIX_M, float3(0, 1, 0)));
                float3 worldNormal = TransformObjectToWorldNormal(i.normalOS);
                float contactY = _ModularPart > 0.5 ? i.positionOS.y * scale : i.positionOS.y;
                o.normalAndY = float4(worldNormal, contactY);
                o.shAndCloud = half4(SampleSH(worldNormal), CosmiCloudLight(ws));
                // Anchored to the object, not the world: brush patches must not swim across a swaying crown or a
                // tumbling boulder.
                o.paint = float4(i.positionOS.xyz * scale + TransformObjectToWorld(float3(0, 0, 0)) * 0.37,
                    ComputeFogFactor(o.positionCS.z));
                o.color = i.color;
                // V20: Avoid double-fogging far silhouettes into _CosmiSkyHorizon (CosmiAtmosphere handles fog once).
                // Apply only a gentle daylight-scaled value compression toward the horizon.
                if (_FarFade.y > 0.0)
                {
                    float3 anchor = TransformObjectToWorld(i.anchor);
                    float range = distance(anchor, _WorldSpaceCameraPos);
                    // Share a cool understory across neighbouring silhouettes. Keep exposed tips clear.
                    float height = dot(ws - anchor, SafeNormalize(anchor - _CosmiPlanet.xyz));
                    o.normalAndY.w = height;
                    float grove = CosmiNoise(anchor * 0.055);
                    float shelter = 1.0 - smoothstep(0.6, 2.5 + grove * 5.0, height);
                    // Neighbouring crowns share a flush of new growth, but not the shaded trunks.
                    float flush = (grove - 0.5) * (1.0 - shelter) * (1.0 - saturate(i.color.a));
                    o.color.rgb *= 1.0 + half3(0.68, 0.24, -0.26) * flush * (_CosmiSeason.x + _CosmiSeason.y);
                    float daylight = _CosmiSkyHorizon.a * saturate(_CosmiSunDisc.a) * (1.0 - _CosmiSeason.w * 0.65);
                    o.color.rgb *= lerp(half3(1, 1, 1), half3(0.38, 0.54, 0.72),
                        daylight * (shelter * 0.78 + grove * 0.22));
                    float depth = smoothstep(_FarFade.y, _FarFade.w, range) * _CosmiSkyHorizon.a * saturate(_CosmiSunDisc.a);
                    o.color.rgb = lerp(o.color.rgb, _CosmiSkyHorizon.rgb, depth * 0.06);
                }
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
            #if defined(_COSMI_LEAF_CLIP)
                float margin = LeafMargin(i.leaf);
                half coverage = AlphaClip(0.5 + margin, 0.5);
                float veinPixel = max(fwidth(i.leaf.x), 0.001);
                float vein = (1.0 - smoothstep(0.0, 0.045 + veinPixel, abs(i.leaf.x)))
                           * saturate(1.0 - veinPixel * 5.0) * step(0.5, i.leaf.y);
            #else
                float margin = 1.0;
                half coverage = 1.0;
                float veinPixel = 0.0;
                float vein = 0.0;
            #endif
                float3 n = normalize(i.normalAndY.xyz);
                float3 view = normalize(_WorldSpaceCameraPos - i.positionWS);
                half accentMask = _FarFade.y > 0.0 ? 0.0 : saturate(1.0 - i.color.a);

                float patch = 0.5;
                float finePatch = 0.5;
                UNITY_BRANCH if (_FarFade.y < 0.5)
                {
                    float3 frequency = _StoneFinish == 9 ? float3(5.4, 16.0, 8.5) : float3(6.1, 6.1, 6.1);
                    finePatch = CosmiNoise(i.paint.xyz * frequency + 5.0);
                    patch = CosmiNoise(i.paint.xyz * 1.9) * 0.7 + finePatch * 0.3;
                }

                half3 albedo = lerp(_BaseColor.rgb, _Accent.rgb, accentMask * _Accent.a);
                if (_CosmiSeason.x > 0.5 && i.leaf.y >= 1.0)
                    albedo = CosmiLeafPaint(_BaseColor.rgb, _Accent.rgb, accentMask * _Accent.a, patch);
                albedo *= i.color.rgb;
            #if defined(_COSMI_LEAF_CLIP)
                // Soften the central vein below pixel size to avoid flicker in distant crowns.
                albedo *= 1.0 + half3(0.21, 0.15, 0.045) * vein;
                // Sweep paired secondary veins toward the tip. Fade the pitch before it aliases in motion.
                float branch = (i.leaf.y - 1.0 - abs(i.leaf.x) * 0.19) * 5.0;
                float pitch = fwidth(branch);
                float blade = step(0.5, i.leaf.y) * (1.0 - smoothstep(0.12, 0.38, pitch));
                float ribs = 1.0 - smoothstep(0.025, 0.075 + pitch, abs(frac(branch + 0.5) - 0.5));
                albedo *= 1.0 + blade * half3(0.16, 0.12, 0.035) * ribs * (1.0 - vein);
            #endif
                // Two flat brush tones (the terrain's own painterly patches, CosmiBiome.hlsl) instead of a gradient.
                // Far tiles use the baked crown mask to keep the trunks and rock edges intact.
                if (_FarFade.y >= 0.5)
                {
                    // Metre-scale clumps break up broad highlights. Fade before they alias during a pan.
                    float footprint = length(fwidth(i.paint.xyz));
                    float detail = 1.0 - smoothstep(0.32, 0.92, footprint);
                    float mass = CosmiNoise(i.paint.xyz * 0.92);
                    float clump = smoothstep(0.35, 0.62, mass);
                    albedo *= 1.0 - 0.42 * detail * smoothstep(1.5, 3.5, i.normalAndY.w) * (1.0 - clump);
                    // Keep the gaps fixed on the tree as the eye moves. Close them below pixel resolution.
                    UNITY_BRANCH if (i.color.a < 0.5)
                    {
                        // Flatten clusters along local height so the canopy reads as sprays of leaves.
                        float leaves = CosmiNoise(i.paint.xyz * 1.72 + 5.0 + CosmiUp(i.positionWS) * (i.normalAndY.w * 1.1));
                        float cluster = 0.46 * mass + 0.54 * leaves;
                        float resolved = 1.0 - smoothstep(0.16, 0.54, footprint);
                        float edge = 1.0 - smoothstep(0.12, 0.57, abs(dot(n, view)));
                        coverage *= AlphaClip(cluster + 0.5 - 0.45 * edge * resolved, 0.5);
                        float lightPatch = smoothstep(0.39, 0.61, cluster);
                        albedo *= lerp(1.0, lerp(half3(0.49, 0.64, 0.78), half3(1.35, 1.22, 1.02), lightPatch), resolved);
                    }
                }
                albedo *= lerp(0.93, 1.06, smoothstep(0.42, 0.58, patch));

                // V09: Vertical object-space bark grain so trunk striations never swim during rotation or wind sway.
                if (_FarFade.y < 0.5 && _Translucency < 0.01 && _Sway > 0.001 && _Glow < 0.01)
                {
                    float grain = CosmiNoise(float3(i.paint.x * 5.2, i.paint.y * 0.95, i.paint.z * 5.2));
                    float3 fibre = i.paint.xyz * float3(19.0, 2.4, 19.0) + grain * 1.6;
                    float detail = 1.0 - smoothstep(0.25, 0.85, length(fwidth(fibre)));
                    float fissure = 1.0 - smoothstep(0.025, 0.10, abs(CosmiNoise(fibre) - 0.42));
                    albedo *= lerp(0.88, 1.10, smoothstep(0.32, 0.68, grain)) * (1.0 - 0.23 * fissure * detail);
                }

                // V16: Subtle ground-contact AO at non-far bark/rock bases so roots fuse with terrain contact shadows.
                float contactFade = 0.0;
                float contactLimit = _ModularPart > 0.5 ? 0.55 : 0.28;
                if (_FarFade.y < 0.5 && _Translucency < 0.01 && i.normalAndY.w < contactLimit)
                {
                    contactFade = (1.0 - smoothstep(0.0, contactLimit, max(i.normalAndY.w, 0.0))) * CosmiFloorMask(i.positionWS).x;
                    albedo *= 1.0 - contactFade * (_ModularPart > 0.5 ? 0.32 : 0.28);
                }

                // V19 & V24: Differentiate organic/stone, crystal, and metal surfaces under dry, rain, post-rain, snow, and sand.
                float4 weather = _CosmiSceneryWeather;
                float liveRain = _CosmiWeatherActive.x;
                float3 up = SafeNormalize(i.positionWS - _CosmiPlanet.xyz);
                float shelf = saturate(dot(n, up) + (patch - 0.5) * 0.68);
                float wet = 0.0;
                float snow = 0.0;
                if (_SurfaceKind < 0.5)
                {
                    float concavity = saturate(1.0 - dot(i.color.rgb, half3(0.33, 0.34, 0.33)) * 1.12) * 0.70 + contactFade * 0.50;
                    float convexity = saturate(dot(n, up) * 0.78 + (patch - 0.36) * 0.55) * (1.0 - concavity * 0.55);
                    // A continuous film during rain breaks into pockets below exposed ridges.
                    float rainMask = lerp(0.78, 1.0, saturate(concavity + shelf * 0.35));
                    float pocket = concavity * 0.85 + accentMask * 0.32 + (1.0 - patch) * 0.42;
                    UNITY_BRANCH if (_StoneFinish == 9)
                        pocket += ShelfFinish(albedo, i.paint.xyz, patch, finePatch, shelf, concavity) * 0.52;
                    else if (_StoneFinish > 0 && _FarFade.y < 0.5)
                        pocket += WeatherStone(albedo, i.paint.xyz, patch, shelf) * 0.52;
                    // Use the existing object-space noise on each projection. The radial shelf
                    // mask follows the planet, even when the rock is turned onto another face.
                    UNITY_BRANCH if (_ModularPart == 4 && (_CosmiVerdant > 0.5 || _Accent.a > 0.01))
                    {
                        float growth = patch * 0.57 + finePatch * 0.27 + shelf * 0.26 + pocket * 0.13;
                        if (_CosmiVerdant > 0.5 && _ModularBlend < 0.5)
                        {
                            float cover = smoothstep(0.64, 0.79, growth) * smoothstep(0.18, 0.73, shelf);
                            half3 moss = lerp(half3(0.052, 0.107, 0.049), half3(0.31, 0.42, 0.105), finePatch);
                            moss *= 1.0 + _CosmiSeason.x * half3(0.12, 0.24, -0.05)
                                + _CosmiSeason.z * half3(0.55, -0.12, -0.28) - _CosmiSeason.w * 0.19;
                            albedo = lerp(albedo, moss, cover * 0.82);
                        }
                        else
                        {
                            float cover = smoothstep(0.60, 0.78, growth) * smoothstep(0.18, 0.73, shelf);
                            half3 coatBase = _CosmiVerdant > 0.5
                                ? lerp(half3(0.052, 0.107, 0.049), half3(0.31, 0.42, 0.105), finePatch)
                                : _Accent.rgb * lerp(0.80, 1.15, finePatch);
                            if (_CosmiVerdant > 0.5)
                            {
                                coatBase *= 1.0 + _CosmiSeason.x * half3(0.12, 0.24, -0.05)
                                    + _CosmiSeason.z * half3(0.55, -0.12, -0.28) - _CosmiSeason.w * 0.19;
                            }
                            albedo = lerp(albedo, coatBase, cover * (_CosmiVerdant > 0.5 ? 0.80 : 0.65 * _Accent.a));
                        }
                    }
                    float postRainMask = rainMask * smoothstep(0.14, 0.48, pocket) * (1.0 - convexity * 0.8);
                    float wetMask = lerp(postRainMask, rainMask, smoothstep(0.02, 0.16, liveRain));
                    wet = weather.y * wetMask;
                    snow = smoothstep(0.14, 0.72, weather.x * convexity);
                    wet *= 1.0 - snow;

                    albedo *= 1.0 - wet * (0.36 - 0.14 * shelf);
                    if (weather.z > 0.0)
                    {
                        float windward = saturate(dot(n, -CosmiWindDir(up)));
                        float sandMask = saturate(shelf * 0.75 + windward * 0.45) * weather.z * (1.0 - wet) * (1.0 - snow);
                        albedo = lerp(albedo, half3(0.68, 0.44, 0.21), sandMask * 0.76);
                    }
                    albedo = lerp(albedo, half3(0.74, 0.86, 0.98) * (0.86 + 0.24 * patch), snow);

                    // V25: Subtle muted autumn berry/fruit leaf flecks (flat, non-glowing so never confused with pickups).
                    if (_Translucency > 0.01 && _CosmiSeason.z > 0.5 && _FarFade.y < 0.5)
                    {
                        float fleck = smoothstep(0.78, 0.86, CosmiNoise(i.paint.xyz * 9.5 + 3.1)) * accentMask * (1.0 - snow);
                        albedo = lerp(albedo, half3(0.72, 0.24, 0.14), fleck * 0.55);
                    }
                }
                else if (_SurfaceKind < 1.5)
                {
                    // Crystal: stays bright and faceted in rain, light snow dusting on flat ledges only.
                    snow = smoothstep(0.28, 0.80, weather.x * shelf * 0.45);
                    wet = weather.y * (1.0 - snow) * 0.08;
                    albedo *= 1.0 - wet;
                    albedo = lerp(albedo, half3(0.78, 0.90, 0.99), snow * 0.65);
                }
                else
                {
                    // Metal / metallic ore: resists soggy darkening and green moss; boosts specular sheen when wet.
                    snow = smoothstep(0.22, 0.78, weather.x * shelf * 0.65);
                    wet = weather.y * (1.0 - snow) * 0.14;
                    albedo = _BaseColor.rgb * i.color.rgb * (1.0 - wet * 0.25);
                    albedo = lerp(albedo, half3(0.76, 0.86, 0.96), snow * 0.55);
                }

                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                UNITY_BRANCH if (_GrassFade > 0.0 && _StoneFinish == 9)
                {
                    float contact = ShelfContact(i.positionWS, patch) * shelf;
                    UNITY_BRANCH if (contact > 0.0)
                    {
                        // Break up the soil margin under actual colonies with the existing stroke fields.
                        float cover = smoothstep(0.04, 0.43, contact + (patch - 0.5) * 0.27)
                            * saturate(contact * 9.0) * (1.0 - snow);
                        half3 moss = lerp(half3(0.048, 0.081, 0.036), half3(0.25, 0.32, 0.084),
                            smoothstep(0.32, 0.68, finePatch + patch * 0.17));
                        albedo = lerp(albedo, moss * (1.0 - wet * 0.31), cover * 0.72);
                        float shadow = light.shadowAttenuation;
                        albedo = CosmiFloorShadowBlend(albedo, half2(contact, contact * 0.48), shadow);
                        light.shadowAttenuation = lerp(light.shadowAttenuation, shadow, 0.28);
                    }
                }
                float cloudLight = i.shAndCloud.w;
                half3 lit = _FarFade.y >= 0.5
                    ? CosmiCel(albedo, n, up, saturate(dot(n, light.direction)), cloudLight * light.shadowAttenuation,
                        _Bands, _Shadow.rgb, light.color, i.shAndCloud.rgb)
                    : CosmiToonLit(albedo, n, i.positionWS, light.color, light.direction, light.shadowAttenuation,
                        cloudLight, _Shadow.rgb, _Bands, i.shAndCloud.rgb);

                float fresnel = 1.0 - saturate(dot(n, view));

                // V15: Foliage-only translucency & cool-interior/warm-rim split (bark and rocks stay 0% translucent).
                if (_Translucency > 0.001)
                {
                    // Follow the clipped blade silhouette. Fade fine rims before they become subpixel.
                    float edge = (1.0 - smoothstep(0.0, 0.28, margin)) * saturate(1.0 - veinPixel * 4.0);
                    float leafEdge = max(edge, saturate(accentMask * 1.65));
                    float canopyCore = saturate(1.0 - leafEdge * 0.9);
                    float nDotL = dot(n, light.direction);
                    float backFace = saturate(0.55 - nDotL);
                    float viewBack = pow(saturate(dot(view, -light.direction)), 2.6);
                    float underside = backFace * viewBack * (0.45 + 0.55 * leafEdge) * (1.0 - canopyCore * 0.45);
                    float edgeRim = fresnel * viewBack * (0.25 + 0.75 * leafEdge) * 0.45;
                    float daylight = smoothstep(0.05, 0.65, _CosmiSunDisc.a);
                    half3 transTint = lerp(half3(0.68, 0.80, 1.0), half3(1.08, 1.12, 0.60), daylight);
                    float transMask = lerp(0.24, 1.0, light.shadowAttenuation) * cloudLight * (1.0 - snow * 0.75)
                        * (1.0 + edge * 0.55 - vein * 0.25);
                    float softHeadroom = saturate(1.08 - max(max(lit.r, lit.g), lit.b) * 0.72);
                    lit += albedo * light.color * transTint * ((underside + edgeRim) * _Translucency * transMask * softHeadroom);
                    // Cool interior depth vs gentle warm sunlit outer tips for readable clusters in every lighting angle.
                    half3 tempShift = lerp(half3(0.95, 0.99, 1.05), half3(1.04, 1.02, 0.95), leafEdge * saturate(nDotL + 0.35));
                    lit = lerp(lit, lit * tempShift, 0.55 * (1.0 - snow));
                    if (_CosmiVerdant > 0.5)
                    {
                        // Light breaks across clusters, not individual subpixel veins.
                        float spray = smoothstep(0.32, 0.68, patch + 0.26 * (leafEdge - 0.5));
                        float exposed = saturate(nDotL + 0.28) * light.shadowAttenuation * cloudLight;
                        half3 tips = half3(1.0, 1.0, 1.0)
                            + _CosmiSeason.x * half3(0.55, 0.28, -0.08)
                            + _CosmiSeason.y * half3(-0.16, 0.12, 0.19)
                            + _CosmiSeason.z * half3(0.46, -0.18, -0.34);
                        float leaf = daylight * (1.0 - snow) * (1.0 - _CosmiSeason.w);
                        lit *= lerp(1.0, lerp(half3(0.61, 0.86, 1.12), tips, spray * exposed), leaf);
                        lit += _CosmiSkyHorizon.rgb * (liveRain * fresnel * fresnel * spray * 0.16 * (1.0 - snow));
                    }
                }

                float nDotH = saturate(dot(n, SafeNormalize(view + light.direction)));
                float glint = smoothstep(0.93, 0.995, nDotH);
                float sparkle = weather.w * smoothstep(0.69, 0.81, patch) * shelf;
                if (_SurfaceKind >= 1.5)
                {
                    float metalSpec = pow(nDotH, 24.0) * (0.75 + weather.y * 0.35);
                    lit += albedo * light.color * light.shadowAttenuation * cloudLight * (metalSpec + fresnel * fresnel * 0.35);
                }
                else if (_SurfaceKind >= 0.5)
                {
                    float facetSpec = pow(nDotH, 48.0);
                    lit += light.color * light.shadowAttenuation * cloudLight * (facetSpec * 0.90 + sparkle * half3(0.48, 0.72, 1.0));
                }
                else
                {
                    lit += light.color * light.shadowAttenuation * cloudLight *
                        (wet * (glint * 0.48 + fresnel * fresnel * shelf * 0.16) + sparkle * half3(0.48, 0.72, 1.0));
                }
                float rim = smoothstep(0.62, 0.78, fresnel) * saturate(dot(n, light.direction) + 0.3);
                // A broad, unbroken sky reflection reads as a white facet on weathered lips.
                if (_StoneFinish == 9) rim *= (0.12 + 0.23 * patch) * light.shadowAttenuation;
                // Broad proxy faces would otherwise turn the sky rim into a white cap.
                if (_FarFade.y > 0.0 && i.color.a < 0.5) rim *= 0.22;
                if (_Translucency > 0.001 && _FarFade.y < 0.5) rim *= 0.45;
                lit += _CosmiSkyHorizon.rgb * (rim * 0.18 * CosmiRimGain() * _CosmiSkyHorizon.a);

                if (_FarFade.y < 0.5)
                {
                    lit += CosmiPointLights(albedo, n, i.positionWS, i.positionCS, saturate(_Translucency * 3.0));
                }
                // Crystals carry their own light, so they stay readable at night and inside cloud shadow.
                if (_Glow > 0.001)
                {
                    lit += albedo * (_Glow * (0.3 + fresnel * fresnel * 0.9));
                }

                return half4(CosmiAtmosphere(lit, i.positionWS, i.paint.w, light.direction), IsAlphaToMaskAvailable() ? coverage : 1);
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
            #pragma shader_feature_local _COSMI_LEAF_CLIP

            // Set by URP's shadow pass; its stock ShadowCasterPass.hlsl declares the same two names.
            float3 _LightDirection;
            float3 _LightPosition;

            struct ShadowVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 leaf : TEXCOORD0;
            };

            ShadowVaryings Vert(Attributes i)
            {
                ShadowVaryings o;
                DecodeModular(i);
                o.leaf = LeafCoordinates(i);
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
                o.positionCS = cs;
                return o;
            }

            half4 Frag(ShadowVaryings i) : SV_Target
            {
            #if defined(_COSMI_LEAF_CLIP)
                clip(LeafMargin(i.leaf));
            #endif
                return 0;
            }
            ENDHLSL
        }
    }
}
