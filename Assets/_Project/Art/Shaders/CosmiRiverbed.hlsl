#ifndef COSMI_RIVERBED_INCLUDED
#define COSMI_RIVERBED_INCLUDED

// Cellular pebbles: distance to the nearest stone's edge (0 in the gaps between stones) and that stone's id 0..1.
float CosmiPebbles(float3 p, out float id)
{
    float3 cell = floor(p);
    float3 f = frac(p);
    float d1 = 8.0, d2 = 8.0;
    id = 0.0;
    for (int z = -1; z <= 1; z++)
    for (int y = -1; y <= 1; y++)
    for (int x = -1; x <= 1; x++)
    {
        float3 o = float3(x, y, z);
        float3 c = cell + o;
        float3 h = float3(CosmiHash(c), CosmiHash(c + 17.0), CosmiHash(c + 43.0));
        float3 r = o + h - f;
        float d = dot(r, r);
        if (d < d1)
        {
            d2 = d1;
            d1 = d;
            id = h.x;
        }
        else if (d < d2)
        {
            d2 = d;
        }
    }

    return sqrt(d2) - sqrt(d1);
}

// P1-18 riverbed (planet-world.md#河床): paints the channel the landform stamps carve. `river` is the stamp river
// mask (TemplateView.RiverCoverage), filtered before chunk sampling. From the bank inward: damp, darker soil;
// a bed of rounded pebbles with pale sand bars where the low noise swells; and a thin sheet of moving water along
// the centre. Painted, not simulated: the channel holds no water volume, so walking it is unchanged.
half3 CosmiRiverbed(half3 c, float3 positionWS, CosmiGround g, float river, float3 n, float3 fine)
{
    // Where the river meets the sea, the sea's own colouring takes over.
    river *= smoothstep(_SeaLevel - 0.2, _SeaLevel + 0.3, g.height);
    if (river <= 0.002)
    {
        return c;
    }

    // Jittered so the stream, the sand and the wet line wander instead of following the mask's grid.
    float detail = 1.0 - smoothstep(30.0, 85.0, distance(positionWS, _WorldSpaceCameraPos));
    float r = saturate(smoothstep(0.08, 0.84, river) + (n.y - 0.5) * 0.16 + fine.r * 0.10 * detail);

    // Grass tongues interrupt the wet margin without displacing the channel or lava.
    float turf = _WaterGlow > 0.5 ? 0.0 : smoothstep(0.34, 0.65, n.z + fine.g * detail * 0.26)
        * (1.0 - smoothstep(0.24, 0.46, r));
    float wet = smoothstep(0.04, 0.3, r) * (1.0 - 0.86 * turf);
    half3 loam = lerp(_Rock.rgb, _Shore.rgb, 0.22 + n.y * 0.21);
    c = lerp(c, lerp(c, loam, wet * 0.66) * half3(0.49, 0.56, 0.62), wet);

    float onBed = smoothstep(0.28, 0.42, r) * (1.0 - turf);
    if (onBed <= 0.001)
    {
        return c;
    }

    float deposit = n.x * 0.65 + CosmiNoise(positionWS * 0.11 + 5.0) * 0.35;
    float bar = smoothstep(0.52, 0.66, deposit);
    if (_WaterGlow <= 0.5)
    {
        // Break long pale banks into gravel spits. Keep the channel centre continuous.
        float spit = smoothstep(0.35, 0.65, n.y + fine.g * detail * 0.18);
        bar = smoothstep(0.54, 0.69, deposit + (spit - 0.5) * 0.13);
        onBed *= smoothstep(0.28, 0.51, r + (spit - 0.5) * 0.19);
    }
    half3 pebble = loam * 0.78;
    if (bar < 0.999 && detail > 0.001)
    {
        // Two stone sizes: large cobbles with gravel between them, so the bed does not read as crazy paving.
        float id;
        float edge = CosmiPebbles(positionWS * 2.0, id);
        bool gravel = edge < 0.1;
        float e = edge;
        float stone = id;
        if (gravel)
        {
            float idSmall;
            e = CosmiPebbles(positionWS * 5.3 + 11.0, idSmall);
            stone = idSmall;
        }
        half3 cobble = lerp(_Rock.rgb, _Shore.rgb, stone * 0.7) * lerp(0.78, 1.12, frac(stone * 7.31));
        // Domed: each stone darkens toward its rim and its crown catches the light.
        pebble = lerp(pebble, cobble * lerp(0.45, 1.12, smoothstep(0.0, gravel ? 0.25 : 0.4, e)), detail);
    }
    half3 sand = bar > 0.001 ? _Shore.rgb * (1.0 + CosmiDab(fine.g) * 0.08 * _StrokeStrength) * 0.92 : 0;
    half3 bed = lerp(pebble, sand, bar);
    c = lerp(c, bed * lerp(1.0, 0.72, smoothstep(0.5, 0.75, r)), onBed); // wet stones darken toward the water

    // Sand bars pinch the shallows but never tint the entire channel like a dirt road.
    float waterEdge = r - bar * 0.095 + (n.z - 0.5) * 0.065;
    if (_CosmiVerdant > 0.5)
    {
        float moss = smoothstep(0.34, 0.66, n.z + 0.21 * fine.g * detail)
            * (1.0 - smoothstep(0.38, 0.61, waterEdge)) * onBed;
        c = lerp(c, _Low.rgb * (0.48 + 0.62 * n.y), moss * 0.78);
    }
    if (_WaterGlow > 0.5)
    {
        float lava = smoothstep(0.7, 0.82, r) * (1.0 - bar * 0.7);
        return lerp(c, _ShallowWater.rgb * (0.5 + bed * 0.75), lava);
    }
    float water = smoothstep(0.59, 0.76, waterEdge);
    if (_RadiantPlanet > 0.5)
    {
        // Anchor the wet seam to the same edge as the water, including exposed sand bars.
        float seam = 1.0 - smoothstep(0.025, 0.105, abs(waterEdge - 0.595));
        c *= lerp(1.0, half3(0.36, 0.48, 0.57), seam);
    }
    if (water > 0.001)
    {
        float pool = smoothstep(0.72, 0.98, waterEdge + (n.x - 0.5) * 0.12);
        half3 shallows = _ShallowWater.rgb * (half3(0.78, 1.35, 0.98) + bed * 0.56);
        float depth = smoothstep(0.32, 0.69, n.x * 0.72 + n.y * 0.28);
        half3 stream = lerp(shallows, lerp(_ShallowWater.rgb, _DeepWater.rgb, 0.26 + depth * 0.58), pool);
        // Trace broken bands along the bank. Keep the travelling glints finer than the still shoal.
        float ripple = CosmiNoise(positionWS * 0.87 + float3(_Time.y * 0.48, _Time.y * 0.19, -_Time.y * 0.37));
        if (_RadiantPlanet > 0.5)
        {
            float sun = smoothstep(0.05, 0.65, dot(g.up, _CosmiSunDir.xyz));
            float channel = smoothstep(0.08, 0.86, pool);
            half3 jade = shallows * half3(0.78, 1.15, 0.89);
            stream = lerp(jade, lerp(_ShallowWater.rgb, _DeepWater.rgb, 0.45 + depth * 0.48), channel);
            // Short gold strokes inside the channel, a separate broken line over submerged stones.
            float rim = 1.0 - smoothstep(0.012, 0.045, abs(waterEdge - 0.744 + (ripple - 0.5) * 0.07));
            float streak = 1.0 - smoothstep(0.006, 0.043, abs(ripple - 0.57 + fine.g * 0.14));
            float glitter = streak * smoothstep(0.48, 0.72, n.z) * channel * detail;
            stream += half3(0.32, 0.68, 0.58) * rim * smoothstep(0.34, 0.64, n.y);
            stream = lerp(stream, half3(1.0, 0.91, 0.58), glitter * sun * 0.72);
            return lerp(c, stream, water);
        }
        float lip = 1.0 - smoothstep(0.012, 0.056, abs(waterEdge - 0.73 + (ripple - 0.5) * 0.11));
        float glint = smoothstep(0.61, 0.78, ripple + fine.g * 0.23) * smoothstep(0.43, 0.72, n.z);
        // Clip the noise contours into short crests over the shallows.
        float riffle = (1.0 - smoothstep(0.012, 0.063, abs(ripple - 0.58)))
            * smoothstep(0.39, 0.65, n.z) * (1.0 - pool * 0.76);
        float light = lip * 0.35 + glint * (0.09 + detail * 0.20)
            + riffle * detail * (1.0 - depth) * 0.21;
        if (_CosmiVerdant > 0.5)
        {
            // Keep a translucent jade shelf inside the gravel line. Rain breaks the broad highlights.
            float rain = _CosmiWeatherActive.x;
            float shelf = 1.0 - smoothstep(0.76, 0.97, waterEdge + (n.y - 0.5) * 0.16);
            stream = lerp(stream * half3(0.68, 1.13, 0.91), shallows * half3(0.72, 1.34, 0.86), shelf * 0.76);
            float foam = 1.0 - smoothstep(0.015, 0.069, abs(ripple - 0.48 + fine.g * 0.24));
            light = lip * 0.52 + riffle * detail * 0.39 + glint * 0.08
                + rain * detail * foam * (0.24 + 0.68 * shelf);
            stream += rain * half3(0.07, 0.20, 0.21) * (0.36 + shelf);
        }
        stream += half3(0.78, 1.0, 0.96) * light * smoothstep(0.36, 0.67, n.y);
        return lerp(c, stream, water);
    }
    return c;
}

half3 CosmiRiverbed(half3 c, float3 positionWS, CosmiGround g, float river)
{
    river *= smoothstep(_SeaLevel - 0.2, _SeaLevel + 0.3, g.height);
    if (river <= 0.002)
    {
        return c;
    }

    float3 n = CosmiGroundNoise(positionWS);
    float3 fine = CosmiStroke(positionWS, g, _StrokeScale);
    return CosmiRiverbed(c, positionWS, g, river, n, fine);
}

#endif
