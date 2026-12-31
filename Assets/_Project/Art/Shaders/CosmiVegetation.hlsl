#ifndef COSMI_VEGETATION_INCLUDED
#define COSMI_VEGETATION_INCLUDED

// Grass shares the broad colour masses. Litter and narrow banks stay on the ground.
half3 CosmiTurfTint(float kind, float sunlit, float heads, float tuft = 0.0)
{
    if (kind == 1)
    {
        // Group blades into metre-scale clumps even within a single broad sweep.
        float crown = smoothstep(0.42, 0.56, tuft);
        half3 green = lerp(half3(0.32, 0.62, 1.36), half3(0.81, 0.96, 0.97), crown);
        half3 straw = lerp(half3(1.03, 0.91, 0.81), half3(1.55, 1.09, 0.61), crown);
        return lerp(green, straw, heads);
    }
    if (kind == 2) return lerp(half3(0.33, 0.56, 0.94), half3(1.08, 1.01, 0.65), sunlit);
    if (kind == COSMI_RIFT) return lerp(half3(0.59, 0.68, 0.90), half3(1.38, 1.04, 0.58), sunlit);
    if (kind == COSMI_ETERNAL_DAY)
    {
        if (_RadiantPlanet > 0.5) return lerp(half3(0.39, 0.63, 0.81), half3(1.15, 0.92, 0.44), sunlit);
        return lerp(half3(0.78, 0.74, 0.64), half3(1.31, 1.07, 0.68), sunlit);
    }
    if (kind == COSMI_ETERNAL_NIGHT) return lerp(half3(0.35, 0.38, 0.89), half3(0.42, 0.94, 1.28), sunlit);
    if (kind == COSMI_ARCHIPELAGO) return lerp(half3(0.40, 0.82, 0.86), half3(1.23, 1.13, 0.61), sunlit);
    if (kind == COSMI_FJORD) return lerp(half3(0.46, 0.76, 0.89), half3(1.26, 1.10, 0.68), sunlit);
    if (kind == COSMI_RIVER_VALLEY) return lerp(half3(0.42, 0.76, 0.96), half3(1.32, 1.09, 0.66), sunlit);
    if (kind == 3) return lerp(half3(0.49, 0.63, 0.59), half3(1.15, 0.88, 0.61), sunlit);
    return 1.0;
}

// P1-12 flower meadows (vision.md#美術投資 第 1 項 花海). Globals set by GrassField: x = meadow strength 0..1 for this
// planet and season (0 = none); four bloom colours. CosmiMeadow mirrors GrassField.MeadowAt, so the flowers it plants
// stand on the patches this tints.
float4 _CosmiMeadow;
float4 _CosmiBloom[4];

float CosmiMeadow(float3 up)
{
    if (_CosmiMeadow.x <= 0.0)
    {
        return 0.0;
    }

    float3 plan = _PlanetCenter.xyz + up * _Radius;
    float n = CosmiNoise(plan * 0.012) * 0.75 + CosmiNoise(plan * 0.07 + 31.0) * 0.25;
    return smoothstep(0.5, 0.62, n) * _CosmiMeadow.x;
}

// Drifts of one colour with a few of the next mixed in, as real meadows grow: `jitter` 0..1 per flower.
half3 CosmiBloomColor(float3 up, float jitter)
{
    float3 plan = _PlanetCenter.xyz + up * _Radius;
    float pick = saturate(CosmiNoise(plan * 0.05 + 57.0) + (jitter - 0.5) * 0.35);
    return _CosmiBloom[(int)min(floor(pick * 4.0), 3.0)].rgb;
}

// Terrain only: beyond the 30 m grass ring the flowers are gone and this tint is the meadow; up close it is a faint
// dappled wash under the drawn blossoms. Not applied to grass blades, which keep the plain turf colour.
half3 CosmiMeadowTint(half3 c, float3 positionWS, CosmiGround g, float turf, float3 grain, float3 stroke)
{
    float snowSuppress = 1.0 - smoothstep(0.08, 0.32, max(_CosmiSceneryWeather.x, _IceWeather.x));
    float m = CosmiMeadow(g.up) * turf * snowSuppress;
    if (m <= 0.001)
    {
        return c;
    }

    float far = smoothstep(8.0, 32.0, distance(positionWS, _WorldSpaceCameraPos));
    // Group the distant flowers into sweeps of colour, with the turf brush breaking up their edges.
    float drift = grain.y * 0.62 + grain.z * 0.38 + stroke.r * 0.32 + stroke.g * 0.10;
    half3 bloom = CosmiBloomColor(g.up, lerp(0.5, grain.z, 0.35));
    float petals = smoothstep(0.38, 0.77, drift);
    return lerp(c, bloom, m * lerp(0.09, 0.21, far) * petals);
}

float CosmiLedgeHabitat(float kind)
{
    return kind == COSMI_DESERT || kind == COSMI_RIFT || kind == COSMI_CAVERN ||
        kind == COSMI_VOLCANO || kind == COSMI_BASALT || kind == COSMI_ICE_FIELD ||
        kind == COSMI_GLACIER ? 0.0 : 1.0;
}

float CosmiFlowerExposure(float kind, float3 up)
{
    if (kind == COSMI_CAVERN || kind == COSMI_VOLCANO || kind == COSMI_BASALT) return 0.0;
    if (kind == COSMI_ETERNAL_NIGHT) return 0.18;
    if (kind == 2 || kind == COSMI_KARST)
        return 0.08 + 0.92 * smoothstep(0.60, 0.82, CosmiNoise(up * _Radius * 0.062 + 41.0));
    return 1.0;
}

#endif
