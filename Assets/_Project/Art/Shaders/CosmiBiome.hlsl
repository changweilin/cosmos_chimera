// P3-04: the planet's ground colour as a function of position, shared by the terrain and by everything that must
// match it (grass takes its root colour from here, so a meadow and the ground under it are one colour field).
// Declares UnityPerMaterial itself: every shader including this file has the same material layout, which keeps them
// SRP-batcher compatible and lets PlanetLook fill terrain, grass and water materials with one routine.
#ifndef COSMI_BIOME_INCLUDED
#define COSMI_BIOME_INCLUDED

#include "CosmiAtmosphere.hlsl"

CBUFFER_START(UnityPerMaterial)
    float4 _PlanetCenter;
    float _Radius;
    float _Relief;
    float4 _PoleAxis;
    half4 _DeepWater, _ShallowWater, _Shore, _Low, _Mid, _High, _Rock, _Snow, _Shadow, _Patch;
    float _FrozenGround;
    float4 _IceWeather;
    float4 _SurfaceWeather;
    float4 _DuneWeather;
    float4 _CaveGlow;
    float4 _ReefGlow;
    float4 _LabLight;
    float4 _LabyrinthLight;
    float4 _TempleLight;
    float4 _MazeExtent;
    float _MazeExotic;
    float4 _SpaceLight;
    float4 _TowerLight;
    float _IonStorm;
    float4 _RoomEast;
    float4 _RoomNorth;
    float _SaltSpray;
    float _SolarFlare;
    float _RadDust;
    float _AirborneAsh;
    float _AshCover;
    float _SnowLine;
    float _PolarLat;
    float _Bands;
    float _Foam;         // 0 = no surf line (lava, dry worlds)
    float _SeaLevel;     // altitude of the liquid surface (m, ≤ 0: the shore band above it stays dry sand)
    half4 _WaterTint;    // rgb = surface tint, a = opacity looking straight down
    float _WaterGlow;    // 0 = reflective water, 1 = self-lit (lava)
    float _MetalPlanet;
    float _OceanPlanet;
    float _RadiantPlanet;
    float _GrassHeight;  // blade height multiplier
    float4 _GrassSeason; // spring, summer, autumn, winter
    float4 _HabitatLight;
    float _GrassFade;    // distance (m) at which blades have shrunk to nothing
    float _StrokeStrength; // 0 = no brush texture (unset materials, tests): every stroke term below scales with it
    float _StrokeScale;    // tiles per metre of the fine stroke layer
    float _MoistureBias;   // P3-04 planet moisture bias (-1 arid .. +1 lush), matches WorldGen.PlanetBiome
CBUFFER_END

// Brush-stroke texture generated in code (Bootstrap/Demo/StrokeTexture; vision.md#美術投資: 允許程式生成的筆觸貼圖).
// r = soft round dabs, g = long streaks, b = fine grain; each channel averages 0.5.
TEXTURE2D(_StrokeTex);
SAMPLER(sampler_StrokeTex);

struct CosmiGround
{
    float3 up;
    float height;   // altitude above the datum radius (m)
    float slope;    // 0 = flat, 1 = vertical
    float lat;      // |sin(latitude)|
    float3 normal;  // surface normal the ground was measured with
};

CosmiGround CosmiGroundAt(float3 positionWS, float3 normalWS)
{
    CosmiGround g;
    float3 rel = positionWS - _PlanetCenter.xyz;
    float r = length(rel);
    g.up = rel / r;
    g.height = r - _Radius;
    g.slope = 1.0 - saturate(dot(normalWS, g.up));
    g.lat = abs(dot(g.up, normalize(_PoleAxis.xyz)));
    g.normal = normalWS;
    return g;
}

// Three noise scales: ~25 m meadow patches, ~3 m clumps, ~0.6 m brush marks. They jitter every biome boundary (no
// contour-line edges) and quantise into flat painterly patches, which is what reads as hand-painted rather than
// as a height-map gradient.
float3 CosmiGroundNoise(float3 positionWS)
{
    return float3(CosmiNoise(positionWS * 0.04), CosmiNoise(positionWS * 0.33 + 7.0), CosmiNoise(positionWS * 1.6 + 3.0));
}

// Triplanar lookup of the stroke texture, as an offset from its 0.5 mean scaled by _StrokeStrength. Triplanar over
// world axes because a sphere has no seam-free 2D parameterisation. Projection weights follow local up on gentle
// ground and the real normal only on steep faces: grass shades with normal == up, so meadow and the ground under
// it sample the same strokes, while cliffs do not get a stretched top-down projection.
float3 CosmiStroke(float3 positionWS, CosmiGround g, float tilesPerMetre)
{
    if (_StrokeStrength <= 0.001)
    {
        return 0.0;
    }

    float3 axis = normalize(lerp(g.up, g.normal, smoothstep(0.1, 0.3, g.slope)));
    float3 w = axis * axis;
    w *= w;
    w /= (w.x + w.y + w.z);
    float3 p = positionWS * tilesPerMetre;
    float3 s = SAMPLE_TEXTURE2D(_StrokeTex, sampler_StrokeTex, p.zy).rgb * w.x
             + SAMPLE_TEXTURE2D(_StrokeTex, sampler_StrokeTex, p.xz).rgb * w.y
             + SAMPLE_TEXTURE2D(_StrokeTex, sampler_StrokeTex, p.xy).rgb * w.z;
    return (s - 0.5) * _StrokeStrength;
}

float3 CosmiStrokeLod(float3 positionWS, CosmiGround g, float tilesPerMetre)
{
    if (_StrokeStrength <= 0.001)
    {
        return 0.0;
    }

    float3 axis = normalize(lerp(g.up, g.normal, smoothstep(0.1, 0.3, g.slope)));
    float3 w = axis * axis;
    w *= w;
    w /= (w.x + w.y + w.z);
    float3 p = positionWS * tilesPerMetre;
    float3 s = SAMPLE_TEXTURE2D_LOD(_StrokeTex, sampler_StrokeTex, p.zy, 0).rgb * w.x
             + SAMPLE_TEXTURE2D_LOD(_StrokeTex, sampler_StrokeTex, p.xz, 0).rgb * w.y
             + SAMPLE_TEXTURE2D_LOD(_StrokeTex, sampler_StrokeTex, p.xy, 0).rgb * w.z;
    return (s - 0.5) * _StrokeStrength;
}

// Two flat tones split along the stroke's edge: reads as overlapping brush marks instead of a blurred gradient.
float CosmiDab(float v)
{
    return smoothstep(-0.03, 0.03, v) - 0.5;
}

// Surf line: 0..1 foam where the ground crosses the (slowly breathing) waterline.
float CosmiFoam(float3 positionWS, float height, float3 n)
{
    if (_Foam <= 0.001 || abs(height - _SeaLevel) > 2.5)
    {
        return 0.0;
    }

    float tide = sin(_Time.y * 0.7 + n.x * 12.0) * 0.07;
    // REQ: planet-world.md#海浪 岸邊碎浪 — each arriving swell runs up the slope and drains back: the waterline
    // climbs sharply with the crest and sinks slowly through the trough, by up to 70 % of the wave height.
    float swash = pow(saturate(CosmiSwell(positionWS) * 0.5 + 0.5), 1.6) * _CosmiSea.z * 0.7;
    float d = height - (_SeaLevel + tide + swash);
    float band = smoothstep(0.16, 0.04, abs(d - 0.03)) * step(0.35, n.z + n.y * 0.5);
    float lace = smoothstep(0.3, 0.0, abs(d + 0.22 + sin(_Time.y * 0.5 + n.y * 9.0) * 0.06)) * step(0.62, n.z);
    return saturate(band + lace * 0.6) * _Foam;
}

#include "CosmiGeology.hlsl"
#include "CosmiVegetation.hlsl"
#include "CosmiRiverbed.hlsl"
#include "CosmiLandforms.hlsl"

float CosmiMoisture(float3 up, float lat)
{
    float n = CosmiNoise(up * 2.4 + float3(19.3, 7.1, -13.7)) * 0.65
            + CosmiNoise(up * 5.3 + float3(-4.2, 23.8, 11.4)) * 0.35;
    return saturate(n * 0.72 + (1.0 - lat * 0.45) * 0.28 + _MoistureBias * 0.45);
}

half3 CosmiBiomeColor(float3 positionWS, CosmiGround g, float river, out float grass, out float3 n, out float3 fine,
    out float flowers, out float rockFilm, out float reliefM)
{
    rockFilm = 0;
    reliefM = 0;
    n = CosmiGroundNoise(positionWS);
    // Fine marks (~0.5 m dabs) carry the close-up; broad ones (~2 m) stay readable at mid distance.
    fine = CosmiStroke(positionWS, g, _StrokeScale);
    float3 broad = CosmiStroke(positionWS + 37.0, g, _StrokeScale * 0.27);
    half3 c;
    float marsh = 0;
    float3 surface = 0;

    if (_FrozenGround > 0.5 && _WaterGlow <= 0.5)
    {
        float unusedSnowLine;
        CosmiBedrock(g.up, n.x, unusedSnowLine, surface);
        half3 snowColor = _Snow.rgb * lerp(0.95, 1.0, n.z) * (1.0 + CosmiDab(broad.r) * half3(0.07, 0.05, 0.02) * _StrokeStrength);
        // Keep the large snow shelves readable after the finer fracture lines disappear.
        float edge = g.slope + (n.x - 0.40) * 0.85 + broad.g * 0.10 + (n.y - 0.5) * 0.34;
        float exposure = smoothstep(0.015, 0.155, edge);
        float shelf = smoothstep(-0.02, 0.06, edge) * (1.0 - smoothstep(0.06, 0.15, edge));
        snowColor = lerp(snowColor, _Mid.rgb, shelf * 0.65);
        half3 ice = lerp(_ShallowWater.rgb * half3(0.48, 0.85, 0.96), _Mid.rgb, smoothstep(0.35, 0.75, n.y) * 0.56);

        // One frosted lip and a recessed blue core. Fade both as the pixel footprint overtakes the lip.
        float vein = n.y + n.x * 0.22 + fine.g * 0.035 - 0.56;
        float detail = (1.0 - smoothstep(0.008, 0.045, fwidth(vein))) * smoothstep(0.23, 0.56, n.z);
        float depth = 1.0 - smoothstep(0.004, 0.050, abs(vein));
        float lip = 1.0 - smoothstep(0.004, 0.024, abs(vein - 0.043));
        ice = lerp(ice, _DeepWater.rgb, depth * detail * 0.78);
        ice = lerp(ice, _Snow.rgb, lip * detail * smoothstep(0.36, 0.68, n.z) * 0.58);
        float grazing = 1.0 - saturate(dot(g.normal, GetWorldSpaceNormalizeViewDir(positionWS)));
        ice = lerp(ice, _Snow.rgb, grazing * grazing * 0.25);
        // Deposits outlast precipitation. Steep ice stays exposed as powder fills the hollows.
        float settle = 1.0 - smoothstep(0.05, 0.38, g.slope);
        float powder = smoothstep(0.0, 0.7, _IceWeather.x * (1.2 - n.y * 0.6)) * settle;
        exposure *= 1.0 - powder * 0.94;
        c = lerp(snowColor, ice, exposure);
        float wet = _IceWeather.y * settle * (1.0 - powder);
        c *= 1.0 - wet * (1.0 - grazing * grazing) * half3(0.40, 0.26, 0.15);
        float sandDrift = smoothstep(0.0, 0.55, _IceWeather.z * (0.5 + n.y + broad.g)) * settle;
        c = lerp(c, half3(0.66, 0.49, 0.32), sandDrift * (1.0 - powder) * 0.75);
        c = lerp(c, _Snow.rgb, _IceWeather.w * lip * detail * 0.85);
        if (_CosmiGeoSurface >= 0 && surface.x == COSMI_FJORD)
        {
            float near = 1.0 - smoothstep(40.0, 90.0, distance(positionWS, _WorldSpaceCameraPos));
            float weight = surface.y * smoothstep(_SeaLevel, _SeaLevel + 0.35, g.height);
            half3 fjord = CosmiSurfacePaint(lerp(snowColor, ice, exposure), surface.x, g, n, fine, broad,
                near, 1.0 - exposure, grazing, surface.z, river, 0.5, 0.0, rockFilm, reliefM);
            c = lerp(c, fjord, weight);
        }
        grass = 0.0;
    }
    else
    {
        float t = saturate(g.height / max(_Relief, 1e-3) + (n.x - 0.5) * 0.14 + (n.y - 0.5) * 0.05 + broad.r * 0.06);

        c = lerp(_Low.rgb, _Mid.rgb, smoothstep(0.03, 0.38, t));
        c = lerp(c, _High.rgb, smoothstep(0.4, 0.95, t));
        float moist = CosmiMoisture(g.up, g.lat);
        half3 arid = lerp(c, _High.rgb * half3(1.06, 0.98, 0.86), 0.28);
        half3 lush = lerp(c, _Mid.rgb * half3(0.92, 1.04, 0.96), 0.24);
        c = lerp(c, lerp(arid, lush, moist), (1.0 - _WaterGlow) * (1.0 - _FrozenGround) * saturate(abs(_MoistureBias) * 1.15 + 0.18));
        // Flat patches of a warmer, lighter tone: sunlit meadow against deeper green.
        float patch = n.x * 0.6 + n.y * 0.3 + n.z * 0.1;
        float stepped = (floor(patch * 4.0) + smoothstep(0.35, 0.65, frac(patch * 4.0))) * 0.25;
        c = lerp(c * 0.84, c * _Patch.rgb, stepped);
        // Meadow: broad light/dark dabs under short fine ones, both two-tone.
        c *= 1.0 + CosmiDab(broad.r) * 0.12 * _StrokeStrength + CosmiDab(fine.r + broad.r * 0.5) * 0.08 * _StrokeStrength;
        grass = 1.0;

        float sand = 1.0 - smoothstep(0.45, 1.5, g.height + (n.y - 0.5) * 0.9 + (n.z - 0.5) * 0.3 + fine.r * 0.4);
        if (sand > 0.001)
        {
            half3 shore = _Shore.rgb * lerp(0.86, 1.04, n.z);
            // Sand: thin wind streaks and grain, much lower contrast than grass so beaches stay bright and calm.
            shore *= 1.0 + CosmiDab(fine.g) * 0.07 * _StrokeStrength + fine.b * 0.08;
            shore *= lerp(0.7, 1.0, smoothstep(_SeaLevel - 0.05, _SeaLevel + 0.45, g.height)); // wet sand by the water
            c = lerp(c, shore, sand);
            grass *= 1.0 - sand;
        }

        // Bare earth where the slope is too steep for turf but not yet a rock face: without it grass butts straight
        // against cliff grey. The stroke offset makes the turf edge ragged, like grass tufts overhanging soil.
        float earth = smoothstep(0.11, 0.19, g.slope + (n.y - 0.5) * 0.08 + fine.r * 0.10) * (1.0 - sand);
        float rock = smoothstep(0.2, 0.36, g.slope + (n.y - 0.5) * 0.12 + broad.g * 0.10);
        // Scree: the band between turf and face is the rubble the cliff has shed, not bare soil.
        float scree = smoothstep(0.13, 0.22, g.slope + (n.z - 0.5) * 0.1) * (1.0 - rock) * (1.0 - sand);
        float near = 1.0 - smoothstep(40.0, 90.0, distance(positionWS, _WorldSpaceCameraPos));

        float snowLine = _SnowLine;
        half3 bedrock = _Rock.rgb;
        if (_CosmiGeoCount > 0 || earth > 0.001 || (scree * near > 0.01) || rock > 0.001)
        {
            bedrock = CosmiBedrock(g.up, n.x * 0.7 + n.y * 0.3, snowLine, surface);
        }

        if (earth > 0.001)
        {
            half3 earthColor = lerp(_High.rgb, bedrock, 0.35) * (1.0 + CosmiDab(fine.g + broad.r) * 0.12 * _StrokeStrength);
            c = lerp(c, earthColor, earth * 0.85);
            grass *= 1.0 - earth;
        }

        // Stop evaluating the 27-cell rubble field once individual stones cover only a few pixels.
        float rubbleDetail = near * (1.0 - smoothstep(0.055, 0.14, length(fwidth(positionWS))));
        [branch] if (scree * rubbleDetail > 0.01)
        {
            float sid;
            float se = CosmiPebbles(positionWS * 3.5, sid);
            reliefM = scree * rubbleDetail * smoothstep(0.0, 0.24, se) * (0.018 + 0.035 * sid);
            half3 rubble = bedrock * lerp(0.75, 1.1, sid) * lerp(0.55, 1.0, smoothstep(0.02, 0.15, se));
            c = lerp(c, rubble, scree * rubbleDetail * 0.8);
        }

        grass *= 1.0 - scree;

        float shelfPhase = g.height * 0.72 + n.y * 0.49 + n.x * 2.1;
        float shelfFw = fwidth(shelfPhase);
        // Keep ribs taller than they are wide without collapsing a vertical wall to a single sample.
        float3 wallPos = g.up * (_Radius + 0.45 * g.height);
        float rib = 0.5;
        [branch] if (g.slope > 0.045)
            rib = CosmiNoise(wallPos * 0.084 + 13.0);
        float cleft = 1.0 - smoothstep(0.26, 0.47, rib);
        float shoulder = smoothstep(0.48, 0.68, rib);
        float slip = 0.0;
        float seep = 0.0;
        float relief = 0.0;
        if (rock > 0.001)
        {
            // Strata: thin lighter/darker beds that follow altitude, bent by the large noise so they never look ruled.
            // Centre the light bed on the old plateau and soften both edges across the phase wrap.
            float bed = abs(frac(g.height * 0.17 + n.x * 1.6 + rib * 0.72 - 0.25) - 0.5);
            float tone = smoothstep(0.15, 0.35, bed);
            half3 rockColor = bedrock * lerp(1.10, 0.86, tone) * lerp(0.94, 1.05, n.z);
            // Rock: hard-edged streaks (chisel marks) over the strata, plus sparse dark cracks from the grain channel.
            rockColor *= 1.0 + CosmiDab(broad.g) * 0.20 * _StrokeStrength + CosmiDab(fine.g) * 0.10 * _StrokeStrength;
            rockColor *= 1.0 - smoothstep(0.28, 0.4, fine.b) * 0.25;
            // One joint field drives bed offsets, chipped seams and pockets that retain moisture.
            float crisp = rock * near * (1.0 - smoothstep(0.025, 0.19, shelfFw));
            [branch] if (crisp > 0.001)
            {
                float channel = CosmiNoise(wallPos * 0.31 + 5.0);
                float fault = channel * 3.4 + n.y * 0.32 + broad.g * 0.09;
                float gap = frac(fault + 0.5) - 0.5;
                slip = (fault - gap + smoothstep(-0.025, 0.025, gap) - 2.5) * 0.16 * crisp;
                float f = frac(shelfPhase + slip + fine.g * 0.035) - 0.5;
                float damage = smoothstep(0.28, 0.68, n.z + broad.r * 0.32 + cleft * 0.22);
                float joint = 1.0 - smoothstep(0.009, 0.045 + damage * 0.045, abs(gap));
                float groove = 1.0 - smoothstep(0.015, 0.075 + damage * 0.065, abs(f));
                float rim = 1.0 - smoothstep(0.012, 0.055, abs(f - 0.105));
                float wear = smoothstep(0.31, 0.64, n.y + fine.r * 0.32 - abs(gap) * 0.38);
                float runoff = 1.0 - smoothstep(0.04, 0.23, abs(gap + broad.b * 0.16));
                seep = crisp * damage * runoff * (0.48 + rim * 0.52);
                reliefM += crisp * (wear * (0.035 * rim - 0.045 * groove) - 0.075 * joint);
                relief = crisp * (wear * (rim * 0.26 - groove * 0.34)
                    - joint * (0.08 + damage * 0.38)) - seep * 0.18;
            }
            float living = (1.0 - _WaterGlow) * (1.0 - _FrozenGround);
            if (living > 0.001)
            {
                float lichen = smoothstep(0.62, 0.72, n.z + fine.r * 0.24) * living * near;
                rockColor = lerp(rockColor, rockColor * half3(1.12, 1.1, 0.72) + 0.02, lichen * 0.35);
            }

            c = lerp(c, rockColor, rock);
        }

        grass *= 1.0 - rock;

        float snowPole = smoothstep(_PolarLat - 0.02, _PolarLat + 0.02, g.lat + (n.x - 0.5) * 0.04);
        float snowAlt = 0.0;
        if (snowPole < 0.999 && g.slope < 0.55)
        {
            float snowSample = t + (n.y - 0.5) * 0.08 + fine.r * 0.05;
            snowAlt = smoothstep(snowLine - 0.04, snowLine + 0.04, snowSample);
        }
        float snow = max(snowAlt, snowPole) * (1.0 - smoothstep(0.32, 0.55, g.slope));
        if (snow > 0.001 || _FrozenGround > 0.5)
        {
            // Snow: only broad, faint, cool dabs — drifts, not texture.
            half3 snowColor = _Snow.rgb * lerp(0.95, 1.0, n.z) * (1.0 + CosmiDab(broad.r) * half3(0.07, 0.05, 0.02) * _StrokeStrength);
            c = lerp(c, snowColor, snow);
            grass *= 1.0 - snow;
            if (_FrozenGround > 0.5)
            {
                float exposure = smoothstep(0.04, 0.31, g.slope + (n.x - 0.48) * 1.1 + broad.g * 0.20);
                float seam = 1.0 - smoothstep(0.015, 0.065, abs(n.y + n.x * 0.22 - 0.56));
                half3 ice = lerp(_ShallowWater.rgb * 0.76, _Mid.rgb, n.x * 0.65 + seam * 0.3);
                float grazing = 1.0 - saturate(dot(g.normal, GetWorldSpaceNormalizeViewDir(positionWS)));
                ice = lerp(ice, _Snow.rgb, grazing * grazing * 0.25);
                c = lerp(snowColor, ice, exposure);
                grass = 0.0;
            }
        }

        if ((_WaterGlow <= 0.5 || (surface.x > 0 && surface.x < 3.5) || surface.x == COSMI_MOUNTAIN || surface.x == COSMI_PLATEAU || surface.x == COSMI_BASALT || surface.x == COSMI_CAVERN || surface.x == COSMI_VOLCANO || surface.x == COSMI_RIFT || surface.x == COSMI_ETERNAL_DAY || surface.x == COSMI_ETERNAL_NIGHT || surface.x == COSMI_ARCHIPELAGO || surface.x == COSMI_FJORD || surface.x == COSMI_RIVER_VALLEY || surface.x == COSMI_DESERT || surface.x == COSMI_CANYON || surface.x == COSMI_KARST || surface.x == COSMI_GRANITE || surface.x == COSMI_SLATE)
            && _CosmiGeoSurface >= 0 && (_CosmiGeoSurface > 0 || surface.x > 0))
        {
            marsh = CosmiMarsh(surface.xy) * (1.0 - _WaterGlow);
            float grazing = 1.0 - saturate(dot(g.normal, GetWorldSpaceNormalizeViewDir(positionWS)));
            half3 base = c, stamp = c;
            float baseFilm = 0;
            float baseM = 0, stampM = 0;
            if (surface.y < 1 && _WaterGlow <= 0.5) base = CosmiSurfacePaint(c, _CosmiGeoSurface, g, n, fine, broad, near, snow, grazing,
                dot(g.up, float3(0.8, 0, 0.6)) * _Radius, river, rib, slip, baseFilm, baseM);
            if (surface.y > 0) stamp = CosmiSurfacePaint(c, surface.x, g, n, fine, broad, near, snow, grazing, surface.z, river, rib, slip, rockFilm, stampM);
            reliefM += lerp(baseM, stampM, surface.y);
            float coast = smoothstep(_SeaLevel, _SeaLevel + 0.35, g.height + marsh * 0.27);
            rockFilm = lerp(baseFilm, rockFilm, surface.y) * coast * (1.0 - snow);
            c = lerp(c, lerp(base, stamp, surface.y), coast);
            grass *= 1.0 - lerp(_CosmiGeoSurface == COSMI_DESERT ? 1.0 : 0.0, surface.x == COSMI_DESERT ? 1.0 : 0.0, surface.y);
        }

        // Break the soil into low banks and smaller clods along their exposed edges.
        float soil = lerp(_CosmiGeoSurface < 2.5 ? 1.0 : 0.0, surface.x < 2.5 ? 1.0 : 0.0, surface.y);
        float bank = smoothstep(0.28, 0.7, n.y + broad.r * 0.09);
        float clod = smoothstep(0.26, 0.72, n.z + fine.r * 0.08);
        reliefM += soil * near * (1.0 - max(rock, scree)) * (1.0 - _WaterGlow) * (1.0 - _FrozenGround)
            * (0.065 * bank + 0.095 * bank * (1.0 - bank) * clod);
        reliefM *= (1.0 - snow) * (1.0 - sand) * smoothstep(_SeaLevel, _SeaLevel + 0.35, g.height)
            * (1.0 - smoothstep(0.02, 0.45, river));

        // Preserve the local geology palette, but group small beds into buttresses and cool gullies.
        float exposed = smoothstep(0.045, 0.24, g.slope) * (1.0 - snow) * (1.0 - sand);
        [branch] if (exposed > 0.0)
        {
            float rain = saturate(_IceWeather.y + _SurfaceWeather.x);
            float recess = cleft * (0.76 + rain * 0.24);
            c *= 1.0 + exposed * (shoulder * half3(0.24,0.18,0.10) - recess * half3(0.43,0.32,0.19));

            // Apply after the stamp palette so even opaque shale retains its fracture shadows.
            c *= 1.0 + relief * exposed;
            float fertile = lerp(CosmiLedgeHabitat(_CosmiGeoSurface), CosmiLedgeHabitat(surface.x), surface.y);
            float shelf = 1.0 - smoothstep(0.19, 0.42, g.slope + broad.r * 0.16);
            float tufts = smoothstep(0.46, 0.62, n.y * 0.53 + n.z * 0.21 + cleft * 0.26 + fine.g * 0.38);
            float pockets = seep * smoothstep(0.39, 0.65, n.y + cleft * 0.28 + fine.g * 0.46);
            float cover = fertile * max(shelf * tufts, pockets) * (1.0 - _WaterGlow) * (1.0 - _FrozenGround);
            half3 moss = lerp(_Low.rgb, _Mid.rgb, n.x) * lerp(0.52, 1.12, n.z);
            c = lerp(c, moss, cover * exposed * 0.78);
        }

        if (_WaterGlow > 0.5 && g.height > _SeaLevel)
        {
            // Cool plates interrupt the incandescent seam. Fade subpixel cores instead of widening them at distance.
            float crust = n.y * 0.70 + n.x * 0.30 + fine.g * 0.035;
            float fissure = abs(crust - 0.46);
            float width = fwidth(crust);
            float hotPatch = smoothstep(0.40, 0.64, n.x + broad.r * 0.12) * (1.0 - rock);
            float cooling = saturate(_AshCover * 1.8 + _IceWeather.y + _SurfaceWeather.x);
            float vent = smoothstep(0.24, 0.56, n.z + broad.g * 0.18) * hotPatch * (1.0 - cooling);
            float rim = 1.0 - smoothstep(0.009, 0.054, fissure);
            float core = (1.0 - smoothstep(0.002, 0.014 + width, fissure)) * (1.0 - smoothstep(0.008, 0.04, width));
            c *= 1.0 - half3(0.48, 0.39, 0.21) * rim * hotPatch;
            c = lerp(c, _DeepWater.rgb, rim * vent * 0.78);
            c = lerp(c, _ShallowWater.rgb * half3(1.25, 1.34, 1.0), core * vent);
        }
    }

    if (_CosmiGeoSurface >= 0 && (surface.x == 4 || surface.x == 5 || (surface.x >= COSMI_ICE_FIELD && surface.x <= COSMI_MORAINE)))
    {
        float detail = 1.0 - smoothstep(40.0, 90.0, distance(positionWS, _WorldSpaceCameraPos));
        float grazing = 1.0 - saturate(dot(g.normal, GetWorldSpaceNormalizeViewDir(positionWS)));
        float weight = surface.y * smoothstep(_SeaLevel, _SeaLevel + 0.35, g.height);
        c = lerp(c, CosmiPolarPaint(c, surface, g, n, fine, broad, detail, grazing), weight);
        if (surface.x == 4 || surface.x == COSMI_GLACIER || surface.x == COSMI_ICE_FIELD) grass *= 1.0 - weight;
    }

    if (g.height < _SeaLevel + 0.1)
    {
        float depth = saturate((_SeaLevel - g.height) / max(_Relief * 0.15, 0.5));
        half3 bed2 = lerp(_ShallowWater.rgb, _DeepWater.rgb, depth);
        bed2 = lerp(bed2, half3(0.038, 0.13, 0.115) * (0.64 + n.y), marsh * (1.0 - depth) * 0.78);
        // Keep the submerged shelf visible on renderers without a camera depth texture.
        if (_OceanPlanet > 0.5)
        {
            float shoal = 1.0 - smoothstep(0.04, 0.48, depth + broad.r * 0.09);
            half3 sand = lerp(_Shore.rgb * half3(0.81, 0.96, 0.76), _Low.rgb, marsh);
            bed2 = lerp(bed2, sand, shoal * (0.52 + fine.g * 0.19));
        }
        // Caustic-like light net on the shallows only; it fades with depth as it would under real water.
        float net = CosmiNoise(positionWS * 0.9 + float3(0.0, _Time.y * 0.35, 0.0));
        bed2 += smoothstep(0.52, 0.6, net) * (1.0 - depth) * 0.1 * (1.0 - _WaterGlow);
        c = lerp(c, bed2, smoothstep(_SeaLevel + 0.1, _SeaLevel - 0.5, g.height));
        grass = 0.0;
    }

    flowers = grass;
    if (_CosmiMeadow.x > 0.0)
        flowers *= lerp(CosmiFlowerExposure(_CosmiGeoSurface, g.up), CosmiFlowerExposure(surface.x, g.up), surface.y);
    // Sheltered marshes have a broken waterline instead of a continuous strip of surf.
    c = lerp(c, half3(1, 1, 1), CosmiFoam(positionWS, g.height, n) * (1.0 - marsh * 0.86));
    return c;
}

half3 CosmiBiomeColor(float3 positionWS, CosmiGround g, out float grass)
{
    float3 n, fine;
    float flowers, rockFilm, reliefM;
    return CosmiBiomeColor(positionWS, g, 0, grass, n, fine, flowers, rockFilm, reliefM);
}

// Vertex-shader variant of CosmiBiomeColor for ToonGrass (g.normal == g.up, g.slope == 0, height >= MinAltitudeM; no fwidth).
half3 CosmiBiomeColorVertex(float3 positionWS, CosmiGround g)
{
    float3 n = CosmiGroundNoise(positionWS);
    float3 fine = CosmiStrokeLod(positionWS, g, _StrokeScale);
    float3 broad = CosmiStrokeLod(positionWS + 37.0, g, _StrokeScale * 0.27);
    float t = saturate(g.height / max(_Relief, 1e-3) + (n.x - 0.5) * 0.14 + (n.y - 0.5) * 0.05 + broad.r * 0.06);

    half3 c = lerp(_Low.rgb, _Mid.rgb, smoothstep(0.03, 0.38, t));
    c = lerp(c, _High.rgb, smoothstep(0.4, 0.95, t));
    float moist = CosmiMoisture(g.up, g.lat);
    half3 arid = lerp(c, _High.rgb * half3(1.06, 0.98, 0.86), 0.28);
    half3 lush = lerp(c, _Mid.rgb * half3(0.92, 1.04, 0.96), 0.24);
    c = lerp(c, lerp(arid, lush, moist), (1.0 - _WaterGlow) * (1.0 - _FrozenGround) * saturate(abs(_MoistureBias) * 1.15 + 0.18));
    float patch = n.x * 0.6 + n.y * 0.3 + n.z * 0.1;
    float stepped = (floor(patch * 4.0) + smoothstep(0.35, 0.65, frac(patch * 4.0))) * 0.25;
    c = lerp(c * 0.84, c * _Patch.rgb, stepped);
    c *= 1.0 + CosmiDab(broad.r) * 0.12 * _StrokeStrength + CosmiDab(fine.r + broad.r * 0.5) * 0.08 * _StrokeStrength;

    float sand = 1.0 - smoothstep(0.45, 1.5, g.height + (n.y - 0.5) * 0.9 + (n.z - 0.5) * 0.3 + fine.r * 0.4);
    if (sand > 0.001)
    {
        half3 shore = _Shore.rgb * lerp(0.86, 1.04, n.z);
        shore *= 1.0 + CosmiDab(fine.g) * 0.07 * _StrokeStrength + fine.b * 0.08;
        shore *= lerp(0.7, 1.0, smoothstep(_SeaLevel - 0.05, _SeaLevel + 0.45, g.height));
        c = lerp(c, shore, sand);
    }

    float snowPole = smoothstep(_PolarLat - 0.02, _PolarLat + 0.02, g.lat + (n.x - 0.5) * 0.04);
    float snowAlt = 0.0;
    if (snowPole < 0.999)
    {
        float snowSample = t + (n.y - 0.5) * 0.08 + fine.r * 0.05;
        float snowLine = _SnowLine;
        float3 surface = 0;
        if (_CosmiGeoCount > 0.5 && (_CosmiGeoMinSnow <= 0.0 || snowSample > min(_SnowLine, _CosmiGeoMinSnow) - 0.04))
            CosmiBedrock(g.up, n.x, snowLine, surface);
        if (_CosmiGeoSurface >= 0 && (_CosmiGeoSurface > 0 || surface.x > 0))
        {
            float field = n.x * 0.58 + n.y * 0.42 + broad.r * 0.09;
            float sunlit = smoothstep(0.48, 0.58, field);
            float heads = smoothstep(0.50, 0.57, field + broad.g * 0.12);
            float tuft = n.y + broad.b * 0.15;
            half3 tint = lerp(CosmiTurfTint(_CosmiGeoSurface, sunlit, heads, tuft),
                CosmiTurfTint(surface.x, sunlit, heads, tuft), surface.y);
            c *= lerp(1.0, tint, 1.0 - sand);
        }
        snowAlt = smoothstep(snowLine - 0.04, snowLine + 0.04, snowSample);
    }
    float snow = max(snowAlt, snowPole);
    if (snow > 0.001 || _FrozenGround > 0.5)
    {
        half3 snowColor = _Snow.rgb * lerp(0.95, 1.0, n.z) * (1.0 + CosmiDab(broad.r) * half3(0.07, 0.05, 0.02) * _StrokeStrength);
        c = lerp(c, snowColor, snow);
        if (_FrozenGround > 0.5)
        {
            float exposure = smoothstep(0.04, 0.31, (n.x - 0.48) * 1.1 + broad.g * 0.20);
            float seam = 1.0 - smoothstep(0.015, 0.065, abs(n.y + n.x * 0.22 - 0.56));
            half3 ice = lerp(_ShallowWater.rgb * 0.76, _Mid.rgb, n.x * 0.65 + seam * 0.3);
            float grazing = 1.0 - saturate(dot(g.normal, GetWorldSpaceNormalizeViewDir(positionWS)));
            ice = lerp(ice, _Snow.rgb, grazing * grazing * 0.25);
            c = lerp(snowColor, ice, exposure);
        }
    }

    return c;
}

#endif
