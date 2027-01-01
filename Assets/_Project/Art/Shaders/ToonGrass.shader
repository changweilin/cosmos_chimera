// P1-09: GPU-instanced grass clumps bent by the wind field. REQ: docs/design/vision.md (風場驅動草、GPU instancing).
// Each instance is one clump whose local +Y is the planet's up at its root (set by GrassField); the blade colour at
// the root is the terrain's own biome colour (CosmiBiome.hlsl), so grass grows out of the ground instead of sitting
// on it, and lightens toward the tip.
Shader "Cosmimera/ToonGrass"
{
    Properties
    {
        _GrassHeight ("Blade Height Scale", Float) = 1
        [HideInInspector] _RadiantPlanet ("Radiant Planet", Float) = 0
        [HideInInspector] _HabitatLight ("Habitat Light", Color) = (0,0,0,0)
        [HideInInspector] _GrassSeason ("Season", Vector) = (0, 1, 0, 0)
        _GrassFade ("Fade Distance (m)", Float) = 32
        // Biome layout shared with ToonTerrain (CosmiBiome.hlsl). Declared here, not just in the CBUFFER: a property
        // missing from this block reads as 0 on instanced draws, which turned every blade black.
        [HideInInspector] _PlanetCenter ("Planet Center", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Radius ("Radius", Float) = 640
        [HideInInspector] _Relief ("Relief (m)", Float) = 30
        [HideInInspector] _PoleAxis ("Pole Axis", Vector) = (0, 1, 0, 0)
        [HideInInspector] _DeepWater ("Deep Water", Color) = (0.08, 0.22, 0.45, 1)
        [HideInInspector] _ShallowWater ("Shallow Water", Color) = (0.2, 0.55, 0.75, 1)
        [HideInInspector] _Shore ("Shore", Color) = (0.86, 0.8, 0.6, 1)
        [HideInInspector] _Low ("Low", Color) = (0.35, 0.62, 0.28, 1)
        [HideInInspector] _Mid ("Mid", Color) = (0.27, 0.48, 0.22, 1)
        [HideInInspector] _High ("High", Color) = (0.55, 0.5, 0.42, 1)
        [HideInInspector] _Rock ("Rock", Color) = (0.45, 0.42, 0.4, 1)
        [HideInInspector] _Snow ("Snow", Color) = (0.94, 0.96, 1, 1)
        [HideInInspector] _Patch ("Sunlit Patch Tint", Color) = (1.1, 1.06, 0.84, 1)
        [HideInInspector] _SnowLine ("Snow Line", Float) = 0.8
        [HideInInspector] _PolarLat ("Polar Latitude (sin)", Float) = 0.85
        [HideInInspector] _Bands ("Light Bands", Float) = 3
        [HideInInspector] _Shadow ("Shadow Tint", Color) = (0.55, 0.6, 0.78, 1)
        [HideInInspector] _Foam ("Surf Foam", Range(0, 1)) = 0
        [HideInInspector] _SeaLevel ("Sea Level (m)", Float) = -0.12
        [HideInInspector] [NoScaleOffset] _StrokeTex ("Stroke Texture", 2D) = "gray" {}
        [HideInInspector] _StrokeStrength ("Stroke Strength", Float) = 0
        [HideInInspector] _StrokeScale ("Stroke Tiles per Metre", Float) = 0.16
        [HideInInspector] _MoistureBias ("Biome Moisture Bias", Range(-1, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+10" }

        Pass
        {
            Name "GrassForward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            // Only object-to-world is used. Even sheared clumps derive their normal from the radial up.
            #pragma instancing_options assumeuniformscaling
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_vertex _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "CosmiBiome.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0; // x = per-blade random, y = 0 at the root … 1 at the tip
                float2 bloom : TEXCOORD1; // x = negative groundcover ID or blade / blossom / ear, y = heart or ridge
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                nointerpolation half rootShadow : TEXCOORD1;
                float4 upAndCloud : TEXCOORD2; // xyz = up, w = cloudLight
                half3 albedo : TEXCOORD3;
                half3 sh : TEXCOORD4;
                float2 fogAndTip : TEXCOORD5; // x = fog factor, y = exposed blade height for translucency
                half3 floorMask : TEXCOORD6;  // contact, canopy drip-line, luminous tip
            };

            Varyings Vert(Attributes i)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(i);
                float3 root = TransformObjectToWorld(float3(0, 0, 0));

                // Shrink toward the streaming edge so clumps grow in rather than pop; early-out past fade edge.
                float dist = CosmiGrassRange(root);
                float fade = smoothstep(0.0, max(_GrassFade * 0.3, 1.0), _GrassFade - dist);
                float size = fade * _GrassHeight;
                if (size <= 0.001)
                {
                    return o;
                }

                // Clip-space frustum reject before wind, noise, triplanar, bedrock and SH evaluation;
                // generous world-space padding keeps off-screen edges from clipping leaning or wide clumps.
                float4 rootCS = TransformWorldToHClip(root);
                float pad = 2.5 * max(_GrassHeight, 1.0);
                float padX = pad * abs(UNITY_MATRIX_P._m00);
                float padY = pad * abs(UNITY_MATRIX_P._m11);
                bool behind = unity_OrthoParams.w < 0.5 && rootCS.w < -pad;
                float wBound = abs(rootCS.w) + (unity_OrthoParams.w < 0.5 ? pad : 0.0);
                if (behind || abs(rootCS.x) > wBound + padX || abs(rootCS.y) > wBound + padY)
                {
                    return o;
                }

                float3 radial = root - _PlanetCenter.xyz;
                float altitude = length(radial) - _Radius;
                float3 up = normalize(radial);
                float bank = 1.0 - smoothstep(1.2, 4.5, altitude);
                float upland = smoothstep(0.32, 0.72, altitude / max(_Relief, 0.01));
                float4 weather = _CosmiSceneryWeather;
                half2 floorMask = CosmiFloorMask(root);
                float farSmooth = smoothstep(10.0, max(_GrassFade, 14.0), dist);
                float scorch = CosmiScorchMask(root);
                bool isTwig = i.bloom.x < -6.5 && i.bloom.x > -7.5;
                bool isMoss = i.bloom.x < -7.5 && i.bloom.x > -8.5;
                bool debris = abs(i.bloom.x + 11.0) < 0.5;
                bool shard = abs(i.bloom.x + 10.0) < 0.5;
                bool isRigid = isTwig || isMoss || debris;
                bool isShadeBush = i.bloom.x < -5.5 && i.bloom.x > -6.5;

                // V14: Gate 3D micro-litter twigs to canopy floor & rock/root moss tufts to contact mask, matching terrain fade.
                if (isTwig || debris)
                {
                    float litterFade = CosmiLitterFade(dist) * (debris ? 1.0 : smoothstep(0.10, 0.35, floorMask.y)) * (1.0 - scorch);
                    size *= litterFade * (1.0 - weather.x * 0.65);
                    if (size <= 0.001) return o;
                }
                else if (isMoss)
                {
                    float mossFade = CosmiLitterFade(dist) * smoothstep(0.16, 0.50, floorMask.x) * (1.0 - scorch);
                    size *= mossFade;
                    if (size <= 0.001) return o;
                }
                else
                {
                    // Rescale the entire stem and head together. Shore reeds stand above the sward,
                    // alpine grass hugs the slope, winter keeps remnant seed stalks standing, and snow weighs tall stems.
                    bool earOrStem = i.bloom.x > 1.5 || i.bloom.x == 0.25;
                    float winterScale = earOrStem ? 0.04 : -0.21;
                    size *= (1.0 + bank * 0.32 - upland * 0.29 + _GrassSeason.y * 0.09 + _GrassSeason.w * winterScale)
                        * (1.0 - weather.x * 0.28 - weather.y * 0.06);
                    if (i.bloom.x > 0.5 && i.bloom.x < 1.5)
                    {
                        size *= 1.0 - smoothstep(0.08, 0.32, weather.x);
                    }
                    // Open space around trunks and favour ferns & shade bushes over sun-loving grass under the crown.
                    float shadeLove = (1.0 - step(0.5, abs(i.bloom.x + 2.0))) + (isShadeBush ? 1.0 : 0.0);
                    float clearing = smoothstep(0.06, 0.72, floorMask.x + floorMask.y * (0.19 + 0.08 * _GrassSeason.z));
                    size *= (1.0 - clearing) * (1.0 + floorMask.y * (saturate(shadeLove) * 0.54 - 0.39));
                    // Keep the contact centre clear. Crystalline leaves stand taller on the outcrop's outer edge.
                    if (shard) size *= 0.68 + 0.68 * smoothstep(0.01, 0.22, floorMask.x);
                    // V26: Suppress foliage cleanly inside scorched burn zones.
                    size *= 1.0 - smoothstep(0.15, 0.75, scorch);
                    if (size <= 0.001) return o;
                }

                float h = isRigid ? 0.0 : i.uv.y;
                float3 local = i.positionOS.xyz;
                // Flattened petals still cover pixels from above. Taper the footprint at the outer edge.
                local.xz *= saturate(fade * 2.0);
                local.y *= size;
                float3 ws = TransformObjectToWorld(local);

                float gust = 0.0;
                if (!isRigid)
                {
                    // Wind: a slow sway every blade has, plus shared gust fronts travelling downwind across the field.
                    // Leeward shelter under trunks/rocks/canopies keeps understory calmer than open meadows.
                    float3 baseWind = CosmiWindDir(up);
                    float vortexBoost;
                    float3 wind = CosmiWindAt(up, baseWind, vortexBoost);
                    float shelter = 1.0 - saturate(floorMask.x * 0.65 + floorMask.y * 0.35);
                    float windAmp = max(_CosmiWind.x, 0.0) * shelter;
                    float bend = 0.0;
                    if (windAmp > 0.001 || vortexBoost > 0.001)
                    {
                        float3 rel = root - _PlanetCenter.xyz;
                        float along = dot(rel, baseWind);
                        gust = CosmiWindGust(root, up, baseWind);
                        float sway = sin(_Time.y * 2.1 + along * 0.9 + i.uv.x * 6.28) * 0.5 + 0.5;
                        // Equal displacement at coincident stem, calyx and head vertices.
                        bend = ((0.03 + sway * (0.04 * (1.0 - farSmooth * 0.5)) + gust * 0.20) * windAmp
                            + vortexBoost * (0.28 + 0.10 * sway) * shelter);
                    }

                    // V23: Multi-actor parting + trailing velocity wake + damped spring rebound (fallback to _CosmiPlayer).
                    float3 pushVec = 0.0;
                    float totalPush = 0.0;
                    if (_CosmiBenderCount > 0.5)
                    {
                        int bCount = min((int)_CosmiBenderCount, COSMI_MAX_BENDERS);
                        [loop] for (int bi = 0; bi < bCount; bi++)
                        {
                            float r = max(_CosmiBenders[bi].w, 1e-3);
                            float3 away = root - _CosmiBenders[bi].xyz;
                            // Horizontal reach r and vertical reach 2r bound the entire wake.
                            if (dot(away, away) >= 5.0 * r * r) continue;
                            float height = dot(away, up);
                            away -= up * height;
                            float d2 = dot(away, away);
                            if (d2 >= r * r) continue;
                            float d = sqrt(d2);
                            float p = saturate(1.0 - d / r) * saturate(_CosmiBenderVel[bi].w)
                                * (1.0 - smoothstep(r, 2.0 * r, abs(height)));
                            float3 dir = d > 1e-4 ? away / d : wind;
                            pushVec += dir * p * 0.42 + _CosmiBenderVel[bi].xyz * p * 0.18;
                            totalPush += p;
                        }
                    }
                    else
                    {
                        float3 away = root - _CosmiPlayer.xyz;
                        away -= up * dot(away, up);
                        float push = saturate(1.0 - length(away) / max(_CosmiPlayer.w, 1e-3));
                        pushVec = normalize(away + wind * 1e-3) * push * 0.4;
                        totalPush = push;
                    }
                    pushVec /= max(1.0, totalPush);
                    totalPush = saturate(totalPush);

                    float3 lean = wind * bend + pushVec;
                    float h2 = h * h * size;
                    ws += lean * h2 - up * (dot(lean, lean) * h2 * 0.45 + totalPush * h2 * 0.25);
                }

                half3 albedo;
                if (debris)
                {
                    half3 bark = lerp(half3(0.21, 0.12, 0.064), half3(0.54, 0.41, 0.26), bank);
                    albedo = lerp(bark, _Rock.rgb, step(0.9, i.uv.x)) * (0.42 + i.bloom.y);
                }
                else if (isTwig)
                {
                    half3 twigCol = lerp(half3(0.28, 0.18, 0.10), half3(0.58, 0.34, 0.11), i.uv.x);
                    twigCol = lerp(twigCol, half3(0.68, 0.22, 0.06), _GrassSeason.z * i.uv.x);
                    albedo = twigCol * (0.72 + 0.38 * i.bloom.y);
                }
                else if (isMoss)
                {
                    half3 mossCol = lerp(_Low.rgb, _Mid.rgb, 0.55) * half3(0.70, 1.05, 0.72);
                    albedo = mossCol * (0.68 + 0.42 * i.bloom.y);
                }
                else if (i.bloom.x < -0.5)
                {
                    // Preserve the planet palette under the local species tint, including on twilight worlds.
                    half3 tint = half3(0.71, 1.02, 0.74);
                    if (shard) tint = half3(0.69, 0.94, 1.29);
                    else if (abs(i.bloom.x + 9.0) < 0.5) tint = half3(1.24, 0.82, 0.48);
                    else if (isShadeBush) tint = half3(0.50, 0.84, 0.68);
                    else if (i.bloom.x < -4.5) tint = half3(1.54, 0.93, 0.49);
                    else if (i.bloom.x < -3.5) tint = half3(0.84, 0.98, 1.54);
                    else if (i.bloom.x < -2.5) tint = half3(0.64, 1.12, 1.18);
                    else if (i.bloom.x < -1.5) tint = half3(0.57, 0.91, 0.79);
                    half3 leaf = lerp(_Low.rgb, _Mid.rgb, saturate(0.24 + upland * 0.62 + i.uv.x * 0.2)) * tint;
                    leaf = lerp(leaf, half3(0.48, 0.21, 0.046), _GrassSeason.z * (0.17 + 0.36 * i.uv.x));
                    albedo = leaf * (0.52 + 0.62 * i.bloom.y) + half3(0.026, 0.044, 0.02) * i.bloom.y;
                    if (shard) albedo = lerp(albedo, _HabitatLight.rgb, step(0.001, _HabitatLight.a) * h * 0.52);
                    if (abs(i.bloom.x + 3.0) < 0.5) albedo = lerp(albedo, half3(0.43, 0.19, 0.055), smoothstep(0.80, 1.0, h));
                }
                else if (i.bloom.x > 1.5)
                {
                    half3 seed = lerp(_Mid.rgb, half3(0.91, 0.59, 0.17),
                        dot(_GrassSeason, float4(0.15, 0.44, 0.86, 0.38)));
                    seed = lerp(seed, half3(0.45, 0.21, 0.09), bank * 0.7);
                    // V25: Winter remnant seed heads turn pale frosted straw.
                    seed = lerp(seed, half3(0.80, 0.74, 0.60), _GrassSeason.w * 0.55);
                    albedo = lerp(seed, _Snow.rgb, 0.36 * i.bloom.y + 0.26 * _GrassSeason.w);
                }
                else if (i.bloom.x > 0.5)
                {
                    if (i.bloom.y < -0.1)
                    {
                        // V12: Green sepal calyx seamlessly joined to the flower stem.
                        albedo = lerp(_Mid.rgb, _Low.rgb, 0.45) * half3(0.84, 1.04, 0.76);
                    }
                    else
                    {
                        half3 petal = CosmiBloomColor(up, i.uv.x) * lerp(0.92, 1.08, frac(i.uv.x * 7.3));
                        albedo = lerp(petal * (0.91 - i.bloom.y * 0.58), half3(0.94, 0.43, 0.04), i.bloom.y * i.bloom.y);
                    }
                }
                else
                {
                    CosmiGround g = CosmiGroundAt(root, up);
                    half3 ground = CosmiBiomeColorVertex(root, g);
                    half3 tipColor = ground * half3(1.16, 1.2, 0.9) + half3(0.012, 0.024, 0.0);
                    tipColor *= lerp(half3(0.81, 1.08, 1.19), half3(1.24, 1.02, 0.79), i.uv.x);
                    tipColor = lerp(tipColor, half3(0.14, 0.43, 0.32), bank * 0.38);
                    tipColor = lerp(tipColor, half3(0.76, 0.38, 0.09), upland * 0.22 + _GrassSeason.z * i.uv.x * 0.48);
                    tipColor += half3(0.026, 0.045, 0.018) * _GrassSeason.x * i.uv.x;
                    albedo = lerp(ground * half3(0.68, 0.77, 0.92), tipColor, h);
                    // Let subpixel tips pick up the meadow colour without flattening the near blades.
                    albedo = lerp(albedo, ground, farSmooth * 0.64);
                    // V12: Attenuate midrib vein contrast smoothly in the outer ring to eliminate shimmer.
                    albedo *= 1.0 + i.bloom.y * 0.15 * (1.0 - farSmooth * 0.85);
                    albedo += gust * _CosmiWind.x * h * 0.07 * (1.0 - farSmooth * 0.6); // gust fronts flash the pale underside
                }

                // V26: Char surviving rim blades around burn scars toward dark ash.
                albedo = lerp(albedo, half3(0.12, 0.09, 0.07), scorch * 0.85);

                float exposed = h * (0.52 + 0.48 * i.uv.x);
                float snowCover = smoothstep(0.08, 0.65, weather.x * exposed);
                albedo *= lerp(half3(1.04, 1.01, 0.95), half3(0.71, 0.91, 1.09), floorMask.y);
                albedo *= 1.0 - weather.y * 0.24;
                albedo += weather.y * gust * exposed * exposed * half3(0.17, 0.23, 0.29) * (1.0 - farSmooth);
                albedo = lerp(albedo, _Shore.rgb, weather.z * (1.0 - weather.y) * (0.68 - 0.38 * h));
                albedo = lerp(albedo, _Snow.rgb, snowCover);
                albedo += weather.w * step(0.89, i.uv.x) * h * half3(0.32, 0.56, 0.72) * (1.0 - farSmooth);
                // V15: Subtle cool-root / warm-tip value split for readable swards across overcast & backlit angles.
                albedo *= lerp(half3(0.95, 0.99, 1.04), half3(1.04, 1.02, 0.95), h * (1.0 - snowCover));
                o.positionWS = ws;
                // Every vertex in a clump shares the same root and radial up. Keep the
                // full URP filter at blade height without repeating it per covered pixel.
                o.rootShadow = GetMainLight(TransformWorldToShadowCoord(root + up * 0.25)).shadowAttenuation;
                o.positionCS = TransformWorldToHClip(ws);
                o.upAndCloud = float4(up, CosmiCloudLight(root));
                o.albedo = albedo;
                o.sh = SampleSH(up);
                o.fogAndTip = float2(ComputeFogFactor(o.positionCS.z), h * (1.0 - snowCover));
                o.floorMask = half3(floorMask, shard ? h * h * (1.0 - snowCover) * (1.0 - farSmooth) : 0.0);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 up = i.upAndCloud.xyz;
                Light light = GetMainLight();
                float shadowAtten = i.rootShadow;
                // V16: Share terrain's shadow-aware contact fusion so grass bases and forest floor never double-crush.
                half3 albedo = CosmiFloorShadowBlend(i.albedo, i.floorMask.xy, shadowAtten);
                float lambert = saturate(dot(up, light.direction));
                half3 lit = CosmiCel(albedo, up, up, lambert, i.upAndCloud.w * shadowAtten, _Bands, _Shadow.rgb, light.color, i.sh);

                // V15: Backlit blade translucency (warm in daylight, cool in moonlight, zero under snow).
                if (i.fogAndTip.y > 0.01)
                {
                    float3 view = normalize(_WorldSpaceCameraPos - i.positionWS);
                    float viewBack = pow(saturate(dot(view, -light.direction)), 2.8);
                    float daylight = smoothstep(0.05, 0.65, _CosmiSunDisc.a);
                    half3 transTint = lerp(half3(0.70, 0.82, 1.0), half3(1.10, 1.12, 0.62), daylight);
                    float transMask = lerp(0.22, 1.0, shadowAtten) * i.upAndCloud.w;
                    float softHeadroom = saturate(1.06 - max(max(lit.r, lit.g), lit.b) * 0.72);
                    lit += albedo * light.color * transTint * (viewBack * i.fogAndTip.y * 0.48 * transMask * softHeadroom);
                }

                // V17: Wind-synced canopy dappled light on grass & ferns under trees.
                if (i.floorMask.y > 0.08)
                {
                    float dapple = CosmiCanopyDapple(i.positionWS, up, light.direction, i.floorMask.xy, i.upAndCloud.w, i.rootShadow);
                    lit = CosmiCanopyLight(lit, albedo, light.color, dapple);
                }

                lit += CosmiPointLights(albedo, up, i.positionWS, i.positionCS, 1.0);
                lit += _HabitatLight.rgb * (_HabitatLight.a * i.floorMask.z * (1.0 - saturate(_CosmiSunDisc.a)));
                return half4(CosmiAtmosphere(lit, i.positionWS, i.fogAndTip.x, light.direction), 1);
            }
            ENDHLSL
        }
    }
}
