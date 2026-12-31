// P3-04: the liquid surface (sea, or molten rock on lava worlds) at altitude _SeaLevel.
// The mesh is a polar disc in (distance along the surface, bearing) that the vertex shader wraps onto the sphere
// directly under the camera. Why not a tessellated sphere: a chord of length L sags L²/8R below the true surface, so
// a whole-planet mesh fine enough to keep the shoreline put needs ~10⁵ triangles; the disc is dense only near the
// viewer, where the sag would be visible, and its surface pattern is hashed from world position, so nothing swims
// when the disc follows the camera.
Shader "Cosmimera/ToonWater"
{
    Properties
    {
        _WaterTint ("Tint (a = opacity)", Color) = (0.2, 0.55, 0.75, 0.6)
        _WaterGlow ("Self-lit (lava)", Range(0, 1)) = 0
        _SeaLevel ("Sea Level (m)", Float) = -0.12
        // Biome layout shared with ToonTerrain (CosmiBiome.hlsl). Declared here, not just in the CBUFFER: a property
        // missing from this block reads as 0 on instanced draws, which turned every blade black.
        [HideInInspector] _PlanetCenter ("Planet Center", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Radius ("Radius", Float) = 640
        [HideInInspector] _OceanPlanet ("Ocean Planet", Float) = 0
        [HideInInspector] _RadiantPlanet ("Radiant Planet", Float) = 0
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
        [HideInInspector] _MoistureBias ("Biome Moisture Bias", Range(-1, 1)) = 0
    }

    SubShader
    {
        // After the stars (Transparent-100): the sea blends over them at the horizon instead of under.
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-50" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Water"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off // also seen from below when the camera dips under the surface

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "CosmiBiome.hlsl"

            // P1-13: 1 while the camera being drawn has both the depth and the opaque texture (WaterSurface sets it per
            // camera). A shader cannot tell an unbound _CameraOpaqueTexture from a real one, and the stale copy of the
            // previous camera would refract the wrong picture, so the switch comes from the CPU.
            float _CosmiRefract;
            TEXTURE3D(_WaterNoise);
            SAMPLER(sampler_WaterNoise);

            // Hardware trilinear interpolation replaces eight lattice hashes per sample.
            float WaterNoise(float3 p)
            {
                float3 f = frac(p);
                float3 uv = (floor(p) + f * f * (3.0 - 2.0 * f) + 0.5) / 64.0;
                return SAMPLE_TEXTURE3D_LOD(_WaterNoise, sampler_WaterNoise, uv, 0).r;
            }

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; }; // uv = (distance m, bearing rad)
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float fog : TEXCOORD1;
                float3 restWS : TEXCOORD2; // undisplaced point: the wave field is evaluated here, as on the CPU
                float waveFade : TEXCOORD3;
                float marsh : TEXCOORD4;
                float4 waveNormalHeight : TEXCOORD5;
                float swell : TEXCOORD6;
                half cloudLight : TEXCOORD7;
            };

            Varyings Vert(Attributes i)
            {
                Varyings o;
                float level = _Radius + _SeaLevel;
                float3 up = normalize(_WorldSpaceCameraPos - _PlanetCenter.xyz);
                float3 helper = abs(up.y) < 0.9 ? float3(0, 1, 0) : float3(1, 0, 0);
                float3 e1 = normalize(cross(helper, up));
                float3 e2 = cross(up, e1);
                float a = min(i.uv.x / level, 3.0);
                float s, c, sb, cb;
                sincos(a, s, c);
                sincos(i.uv.y, sb, cb);
                float3 dir = up * c + (e1 * cb + e2 * sb) * s;
                o.restWS = _PlanetCenter.xyz + dir * level;
                // Resolve the broad marsh boundary once per ring vertex. Water height stays in sync with physics.
                float snowLine;
                float3 surface;
                CosmiBedrock(dir, 0.5, snowLine, surface);
                o.marsh = CosmiMarsh(surface.xy);
                o.waveNormalHeight = float4(dir, 0.0);
                o.swell = 0.0;
                // Rings coarsen with distance (WaterSurface.RingGrowth): past ~150 m a vertex is wider than a swell,
                // so displacing there would alias into jagged spikes. Lava never takes the wind sea.
                o.waveFade = (1.0 - smoothstep(60.0, 150.0, i.uv.x)) * (1.0 - _WaterGlow);
                if (o.waveFade > 0.001)
                {
                    float3 offset, n;
                    float swell;
                    float height = CosmiWaves(o.restWS, dir, offset, n, swell);
                    o.waveNormalHeight = float4(lerp(dir, n, o.waveFade), height * o.waveFade);
                    o.swell = swell;
                    o.positionWS = o.restWS + offset * o.waveFade;
                }
                else
                {
                    o.positionWS = o.restWS;
                }
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.cloudLight = CosmiCloudLight(o.positionWS);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float t = _Time.y;
                float3 p = i.restWS;
                Light light = GetMainLight();
                if (_WaterGlow >= 0.999)
                {
                    // Molten lava surface is self-lit and opaque; skip waves, ripples and depth sampling.
                    float crust = smoothstep(0.42, 0.6, CosmiFbm2(p * 0.18 + float3(0.0, t * 0.03, 0.0)));
                    half3 glow = _WaterTint.rgb * lerp(1.45, 0.42, crust);
                    return half4(CosmiAtmosphere(glow, i.positionWS, i.fog, light.direction), 1.0);
                }

                float3 up = normalize(p - _PlanetCenter.xyz);
                float3 view = normalize(_WorldSpaceCameraPos - i.positionWS);
                // Interpolate the same swell that displaced the rings. Keep fine ripples per pixel.
                float h = i.waveNormalHeight.w;
                float3 waveN = normalize(i.waveNormalHeight.xyz);
                float swell = i.swell;

                // Two drifting noise layers stand in for a ripple normal map on top of the swells.
                float3 ripple = float3(WaterNoise(p * 0.55 + float3(t * 0.31, 0, t * 0.17)),
                                       WaterNoise(p * 0.55 + float3(11.0, t * 0.23, 5.0)),
                                       WaterNoise(p * 0.55 + float3(3.0, 7.0, -t * 0.27))) - 0.5;
                float sea = _CosmiSea.x;
                float3 n = normalize(waveN + (ripple - waveN * dot(ripple, waveN)) * (0.22 + 0.25 * sea));

                float ndv = saturate(dot(n, view));
                float fresnel = pow(1.0 - ndv, 4.0);
                float ramp = CosmiRamp(saturate(dot(n, light.direction)) * i.cloudLight + 0.2, 3.0);

                half3 sky = lerp(_CosmiSkyZenith.rgb, _CosmiSkyHorizon.rgb, pow(1.0 - ndv, 2.0));
                float2 screen = GetNormalizedScreenSpaceUV(i.positionCS);
                float sceneEye = LinearEyeDepth(SampleSceneDepth(screen), _ZBufferParams);
                float surfaceEye = -TransformWorldToView(i.positionWS).z;
                float alongView = sceneEye - surfaceEye;
                float depth = alongView > 0.0 ? alongView * max(dot(view, up), 0.15) : 1e4;
                half3 tint = _WaterTint.rgb;
                // Colour the water column before adding reflected sky, glints and breaking waves.
                if (_OceanPlanet > 0.5 && _CosmiRefract > 0.5)
                {
                    float shelf = smoothstep(0.8, 6.5, depth);
                    float channel = smoothstep(4.5, 15.0, depth);
                    half3 lagoon = _ShallowWater.rgb * half3(1.12, 1.12, 0.93);
                    half3 reef = _ShallowWater.rgb * half3(0.36, 0.38, 0.76);
                    tint = lerp(lerp(lagoon, reef, shelf), _DeepWater.rgb, channel);
                }
                half3 body = tint * lerp(_Shadow.rgb * 0.7, light.color, ramp);
                // Sunlight through a thin crest glows green-blue (the bright band on the back of a wave).
                float crestLift = saturate(h / max(_CosmiSea.w, 0.05));
                body += _ShallowWater.rgb * crestLift * saturate(dot(-view, light.direction) + 0.3) * 0.35 * i.waveFade;
                half3 col = lerp(body, sky, fresnel * 0.75 * _CosmiSkyHorizon.a);

                // Flat cel wave crests, and hard-edged sun glitter along the reflection.
                float crest = WaterNoise(p * 0.35 + float3(t * 0.2, t * 0.11, 0.0));
                col += smoothstep(0.66, 0.69, crest) * 0.09 * ramp;
                float spec = pow(saturate(dot(n, normalize(light.direction + view))), 260.0);
                if (_RadiantPlanet > 0.5)
                {
                    float openWater = _CosmiRefract > 0.5 ? smoothstep(0.24, 1.65, depth) : 1.0;
                    float sparkle = smoothstep(0.18, 0.72, spec) * smoothstep(0.32, 0.63, crest);
                    half3 reflection = saturate(light.color * half3(1.0, 0.91, 0.72));
                    col = lerp(col, reflection, sparkle * openWater * ramp * i.cloudLight);
                }
                else col += step(0.45, spec) * light.color * ramp * 0.8;

                // REQ: planet-world.md#海浪 — whitecaps from effective wind 0.35 on, breaking at the crests, and from a
                // gale on, spume lanes streaked along the wind. Coordinates run along/across the wind from the CPU
                // anchor with the drift subtracted, so the foam rides downwind with the sea instead of sliding.
                float3 downwind = _CosmiWaveDir[0].xyz;
                float3 rel = p - _CosmiWaveAnchor.xyz;
                float along = dot(rel, downwind) - _CosmiWaveAnchor.w;
                float across = dot(rel, cross(up, downwind));
                bool needWhitecaps = i.waveFade > 0.001 && sea > 0.35;
                float lace = (needWhitecaps || _Foam > 0.001)
                    ? WaterNoise(float3(along * 0.18, across * 0.7, 0.3))
                    : 0.5;
                float h01 = saturate(h / max(_CosmiSea.w, 0.05) * 0.5 + 0.5);
                float caps = needWhitecaps
                    ? smoothstep(0.35, 0.6, sea) * smoothstep(0.7, 0.75, h01 + (lace - 0.5) * 0.45 + _CosmiSea.y * 0.08)
                    : 0.0;
                float lanes = (i.waveFade > 0.001 && sea > 0.55)
                    ? smoothstep(0.55, 0.9, sea) * smoothstep(0.72, 0.76, WaterNoise(float3(along * 0.05, across * 0.55, 7.0)))
                    : 0.0;
                float foam = saturate(caps + lanes * 0.55) * i.waveFade;

                // Shore: water thickness from the opaque depth (PC asset only; with no depth texture the guard below
                // reads it as open sea and the terrain's own surf band carries the shore). Waves break where the
                // depth falls under ~1.3x their height: the longest swell's crest turns to foam as it arrives.
                if (_Foam > 0.001)
                {
                    float H = max(_CosmiSea.z, 0.06);
                    float surf = (1.0 - smoothstep(0.4 * H + 0.1, 1.3 * H + 0.3, depth))
                        * smoothstep(0.35, 0.85, swell * 0.5 + 0.5 + (lace - 0.5) * 0.5);
                    float contact = 1.0 - smoothstep(0.04, 0.14 + 0.1 * H, depth + (lace - 0.5) * 0.05);
                    // Backwash breaks up under the next crest. Reuse the wind-anchored lace at the shoreline.
                    float wash = _CosmiWeatherActive.x * sea * (1.0 - smoothstep(0.2, 2.0 + H, depth));
                    col += _ShallowWater.rgb * wash * (0.32 + 0.48 * lace);
                    surf += wash * smoothstep(0.44, 0.71, lace) * 0.56;
                    foam = saturate(foam + (surf + contact) * _Foam);
                }
                foam *= 1.0 - i.marsh * 0.88;
                float shallows = i.marsh * (1.0 - smoothstep(0.22, 1.65, depth));
                col *= lerp(1.0, half3(0.38, 0.82, 0.62), i.marsh * (1.0 - fresnel));
                // Floating mats break up in rough water. Keep the moving highlights between them.
                float duckweed = shallows * (1.0 - sea) * smoothstep(0.52, 0.62, crest + (lace - 0.5) * 0.25);
                if (duckweed > 0.001)
                {
                    // Cut round leaves through the clump. The offsets keep each disc inside its cell.
                    float3 q = p * 6.5 + ripple * 1.25;
                    q += 0.68 * sin(q.yzx * 0.52 + q.zxy * 0.31);
                    float3 cell = floor(q);
                    float shade = CosmiHash(cell);
                    float3 jitter = float3(shade, CosmiHash(cell + 13), CosmiHash(cell + 31)) - 0.5;
                    float d = length(frac(q) - 0.5 + jitter * 0.32);
                    float close = 1.0 - smoothstep(14.0, 36.0, surfaceEye);
                    float leaf = (1.0 - smoothstep(0.23, 0.34, d)) * smoothstep(0.14, 0.36, shade);
                    duckweed *= lerp(0.08, leaf, close);
                    half3 fronds = lerp(half3(0.075, 0.22, 0.046), half3(0.44, 0.58, 0.12),
                        lerp(0.42, shade, close));
                    col = lerp(col, fronds * light.color * (0.42 + ramp * 0.58), duckweed);
                }
                col = lerp(col, lerp(_Shadow.rgb, half3(1, 1, 1), ramp * 0.6 + 0.4) * light.color, foam * 0.9);

                // P3-23 seen from below (planet-world.md 潛水視覺): light from above reaches the eye only through Snell's
                // window, a cone 48.6° round the normal (water n = 1.33); outside it the surface is a mirror of the dim
                // water underneath. The swell normals bend the window's edge, which is what makes it shimmer.
                if (_CosmiUnderwater.x > 0.5 && _WaterGlow < 0.5)
                {
                    float3 rayUp = -view;
                    float c = dot(rayUp, n);
                    float window = smoothstep(0.62, 0.68, c);
                    float rim = smoothstep(0.6, 0.65, c) - smoothstep(0.66, 0.75, c);
                    // The whole sky is squeezed into the window, horizon at its edge: bright, paler toward the rim.
                    // Not _CosmiSkyHorizon, which underwater holds the water colour (AtmosphereDriver.SetUnderwater).
                    half3 skyIn = lerp(half3(0.78, 0.9, 0.96), _CosmiSkyZenith.rgb * 1.5 + 0.1, saturate((c - 0.66) / 0.34))
                        * (0.15 + 0.85 * _CosmiSunColor.a);
                    float sunSpot = step(0.985, dot(rayUp, light.direction)) * _CosmiSunColor.a;
                    half3 mirror = unity_FogColor.rgb * 0.75;
                    half3 under = lerp(mirror, skyIn + light.color * sunSpot * 1.5, window) + rim * 0.35;
                    under = lerp(under, half3(0.9, 0.95, 1.0), foam * 0.5);
                    return half4(CosmiAtmosphere(under, i.positionWS, i.fog, light.direction), lerp(1.0, 0.82, window));
                }

                // Molten surface: lit from within, with slow dark crust plates.
                if (_WaterGlow > 0.001)
                {
                    float crust = smoothstep(0.42, 0.6, CosmiFbm2(p * 0.18 + float3(0.0, t * 0.03, 0.0)));
                    half3 glow = _WaterTint.rgb * lerp(1.45, 0.42, crust);
                    col = lerp(col, glow, _WaterGlow);
                }

                // Shallows let the bottom show through, so a beach shelves into the sea instead of meeting a sheet.
                float clear = lerp(0.45, 1.0, saturate(depth / 1.5));
                float alpha = lerp(_WaterTint.a * clear, 1.0, saturate(fresnel + _WaterGlow + foam));
                alpha = lerp(alpha, 1.0, shallows * 0.36 + duckweed * 0.58);
                half3 surface = CosmiAtmosphere(col, i.positionWS, i.fog, light.direction);

                // REQ: vision.md#美術投資 第 3 項 折射 — the bed seen through the swells sways with them. The opaque copy is
                // fetched at a pixel shifted by the surface's tilt, by as much as the water is deep (none at the
                // waterline, so the shore never tears), then blended exactly as the hardware blend would have. Without
                // the textures (Steam Deck asset) the plain blend below draws the same sheet unbent.
                if (_CosmiRefract > 0.5 && _WaterGlow < 0.001 && alongView > 0.0)
                {
                    float3 tiltVS = mul((float3x3)UNITY_MATRIX_V, n - up * dot(n, up));
                    // ~4x the physical shift (n = 1.33 bends a 0.2 tilt by ~0.05 rad): true to scale, the sway was
                    // lost in the caustic web at 1 m. Capped at 3 m so deep water does not smear.
                    float bendM = min(depth, 3.0);
                    float2 shift = float2(tiltVS.x * UNITY_MATRIX_P._m00, tiltVS.y * UNITY_MATRIX_P._m11)
                        * (0.5 * bendM / max(surfaceEye, 0.5));
                    float2 bent = screen + shift;
                    // Something nearer than the surface at the shifted pixel (a rock above the water, the player) must
                    // not be dragged in under the sea: keep the straight view there.
                    bent = LinearEyeDepth(SampleSceneDepth(bent), _ZBufferParams) > surfaceEye ? bent : screen;
                    return half4(lerp(SampleSceneColor(bent), surface, alpha), 1.0);
                }

                return half4(surface, alpha);
            }
            ENDHLSL
        }
    }
}
