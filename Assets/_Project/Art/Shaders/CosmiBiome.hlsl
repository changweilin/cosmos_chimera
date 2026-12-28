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

// P3-24(a) bedrock: each landform stamp (and the ground between stamps) may override the rock colour. Globals, not
// material properties: one planet is live at a time and terrain, grass and props must agree (PlanetLook.SetGeology).
// Unset (count 0, base alpha 0) leaves every material's own _Rock.
#define COSMI_GEO_MAX 24
float4 _CosmiGeoCenter[COSMI_GEO_MAX]; // xyz = stamp centre direction, w = 1 / tan(half angle)
float4 _CosmiGeoRight[COSMI_GEO_MAX];  // stamp +x tangent
float4 _CosmiGeoUp[COSMI_GEO_MAX];     // stamp +y tangent
half4 _CosmiGeoRock[COSMI_GEO_MAX];    // rgb = rock colour, a = 1 when the stamp's bedrock overrides _Rock
half4 _CosmiGeoBase;                   // the same for the ground between stamps
// P3-28 cold landforms: x = snow line (normalised altitude, like _SnowLine) inside the stamp; 0 = the planet's own.
float4 _CosmiGeoSnow[COSMI_GEO_MAX];
float _CosmiGeoCount;
float _CosmiGeoMinSnow;
float _CosmiGeoSurface;
float _CosmiCoastalSaltCrust; // P3-47: global outside UnityPerMaterial to preserve SRP batcher layout
#define COSMI_DESERT 6
#define COSMI_CANYON 7
#define COSMI_KARST 8
#define COSMI_GRANITE 9
#define COSMI_SLATE 10
#define COSMI_ICE_FIELD 11
#define COSMI_GLACIER 12
#define COSMI_MORAINE 13
#define COSMI_RIVER_VALLEY 14
#define COSMI_FJORD 15
#define COSMI_RIFT 16
#define COSMI_VOLCANO 17
#define COSMI_CAVERN 18
#define COSMI_BASALT 19
#define COSMI_PLATEAU 20
#define COSMI_MOUNTAIN 21
#define COSMI_ARCHIPELAGO 22
#define COSMI_ETERNAL_DAY 23
#define COSMI_ETERNAL_NIGHT 24

// Rock colour at a point. Same gnomonic square and 65 % blend start as Planet.TemplateView.TryGetStamp, so the colour
// changes where the scatter's rock species do; `jitter` (0..1 noise) breaks the edge into patches the way the
// planner's per-cell roll interleaves species. snowLine is the strongest stamp's own snow line, eased in over the
// blend band with the unjittered weight: snow creeps down toward a glacier, it does not start at a patchy edge.
half3 CosmiBedrock(float3 up, float jitter, out float snowLine, out float3 surface)
{
    surface = 0;
    half4 pick = _CosmiGeoBase;
    float best = 0.0;
    snowLine = _SnowLine;
    int count = min((int)_CosmiGeoCount, COSMI_GEO_MAX);
    for (int i = 0; i < count; i++)
    {
        float3 centre = _CosmiGeoCenter[i].xyz;
        float c = dot(up, centre);
        if (c <= 0.5)
        {
            continue;
        }
        float3 p = up / c;
        float m = max(abs(dot(p, _CosmiGeoRight[i].xyz)), abs(dot(p, _CosmiGeoUp[i].xyz))) * _CosmiGeoCenter[i].w;
        float w = 1.0 - smoothstep(0.65, 1.0, m);
        if (w > best)
        {
            best = w;
            pick = lerp(_CosmiGeoBase, _CosmiGeoRock[i], smoothstep(jitter - 0.06, jitter + 0.06, w));
            float own = _CosmiGeoSnow[i].x;
            // Metres along the same transverse-dune axis as LandformSynth, independent of mesh LOD.
            surface = float3(_CosmiGeoSnow[i].y, w, dot(p, _CosmiGeoRight[i].xyz) * _Radius);
            // Cooling fronts wrap around the vent in stamp space, including across cube faces.
            if (surface.x == COSMI_VOLCANO) surface.z = length(p - centre) * _Radius;
            snowLine = lerp(_SnowLine, own > 0.0 ? own : _SnowLine, w);
        }
    }

    return lerp(_Rock.rgb, pick.rgb, pick.a);
}

float CosmiMarsh(float2 surface)
{
    if (_CosmiGeoSurface < 0) return 0;
    return lerp(_CosmiGeoSurface == 3 ? 1.0 : 0.0, surface.x == 3 ? 1.0 : 0.0, surface.y);
}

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
    if (kind == COSMI_ETERNAL_DAY) return lerp(half3(0.78, 0.74, 0.64), half3(1.31, 1.07, 0.68), sunlit);
    if (kind == COSMI_ETERNAL_NIGHT) return lerp(half3(0.35, 0.38, 0.89), half3(0.42, 0.94, 1.28), sunlit);
    if (kind == COSMI_ARCHIPELAGO) return lerp(half3(0.40, 0.82, 0.86), half3(1.23, 1.13, 0.61), sunlit);
    if (kind == COSMI_FJORD) return lerp(half3(0.46, 0.76, 0.89), half3(1.26, 1.10, 0.68), sunlit);
    if (kind == COSMI_RIVER_VALLEY) return lerp(half3(0.42, 0.76, 0.96), half3(1.32, 1.09, 0.66), sunlit);
    if (kind == 3) return lerp(half3(0.49, 0.63, 0.59), half3(1.15, 0.88, 0.61), sunlit);
    return 1.0;
}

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
    float drift = grain.y * 0.62 + grain.z * 0.38 + stroke.g * 0.42;
    half3 bloom = CosmiBloomColor(g.up, lerp(0.5, grain.z, 0.35));
    float petals = smoothstep(0.38, 0.77, drift);
    return lerp(c, bloom, m * lerp(0.09, 0.21, far) * petals);
}

// P1-18 cliff faces: the terrain mesh is a smooth ramp at ~1 m spacing, so faces get their planes from the
// lighting normal. Stepped noise keyed to the map position turns each patch of a face a fixed amount about local up
// (and tips some toward the sky), so a cliff shades as a few flat, hard-edged planes. Colour still uses the true
// normal; only lighting sees this one. Fades out with distance before the facets alias.
float3 CosmiCliffNormal(float3 positionWS, float3 n, float3 up)
{
    float w = smoothstep(0.22, 0.4, 1.0 - saturate(dot(n, up)));
    w *= 1.0 - smoothstep(60.0, 140.0, distance(positionWS, _WorldSpaceCameraPos));
    if (w <= 0.0)
    {
        return n;
    }

    float3 plan = _PlanetCenter.xyz + up * _Radius;
    float turn = (floor(CosmiNoise(plan * 0.115) * 6.0) - 2.5) * 0.19;
    float tilt = (floor(CosmiNoise(positionWS * 0.14 + 21.0) * 4.0) - 1.5) * 0.14;
    float s = sin(turn), c = cos(turn);
    float3 r = n * c + cross(up, n) * s + up * dot(up, n) * (1.0 - c);
    r = normalize(r + up * tilt);
    return normalize(lerp(n, r, w));
}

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

    float wet = smoothstep(0.04, 0.3, r);
    half3 loam = lerp(_Rock.rgb, _Shore.rgb, 0.22 + n.y * 0.21);
    c = lerp(c, lerp(c, loam, wet * 0.66) * half3(0.49, 0.56, 0.62), wet);

    float onBed = smoothstep(0.28, 0.42, r);
    if (onBed <= 0.001)
    {
        return c;
    }

    float bar = smoothstep(0.52, 0.66, n.x * 0.65 + CosmiNoise(positionWS * 0.11 + 5.0) * 0.35);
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
    if (_WaterGlow > 0.5)
    {
        float lava = smoothstep(0.7, 0.82, r) * (1.0 - bar * 0.7);
        return lerp(c, _ShallowWater.rgb * (0.5 + bed * 0.75), lava);
    }
    float water = smoothstep(0.59, 0.76, waterEdge);
    if (water > 0.001)
    {
        float pool = smoothstep(0.72, 0.98, waterEdge + (n.x - 0.5) * 0.12);
        half3 shallows = _ShallowWater.rgb * (half3(0.93, 1.12, 0.94) + bed * 0.48);
        half3 stream = lerp(shallows, lerp(_ShallowWater.rgb, _DeepWater.rgb, 0.48), pool);
        // Trace broken bands along the bank. Keep the travelling glints finer than the still shoal.
        float ripple = CosmiNoise(positionWS * 0.87 + float3(_Time.y * 0.48, _Time.y * 0.19, -_Time.y * 0.37));
        float lip = 1.0 - smoothstep(0.012, 0.056, abs(waterEdge - 0.73 + (ripple - 0.5) * 0.11));
        float glint = smoothstep(0.61, 0.78, ripple + fine.g * 0.23) * smoothstep(0.43, 0.72, n.z);
        float light = lip * 0.24 + glint * (0.09 + detail * 0.20);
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

// Keep the stamp's silhouettes at distance. Only the broken edges need sub-metre strokes.
// kind follows PlanetLook.SurfacePaint. The meadow and forest inherit the seasonal turf palette.
half3 CosmiSurfacePaint(half3 c, float kind, CosmiGround g, float3 n, float3 fine, float3 broad,
    float near, float snow, float grazing, float along, float river)
{
    if (kind < 0.5 || (kind >= COSMI_ICE_FIELD && kind <= COSMI_MORAINE)) return c;
    float settle = 1.0 - smoothstep(0.08, 0.38, g.slope);
    float fleck = (n.z - 0.5 + fine.g * 0.45) * near;
    float patch = n.x * 0.58 + n.y * 0.42 + broad.r * 0.09;
    float sunlit = smoothstep(0.48, 0.58, patch + fleck * 0.12);
    float fringe = smoothstep(0.16, 0.38, fleck) * smoothstep(0.42, 0.60, n.y);
    float turf = settle * (1.0 - snow) * smoothstep(0.45, 1.55, g.height);
    float damp = 0.0;
    float shelter = 1.0;
    half3 paint = c;
    if (kind < 1.5)
    {
        // Wide sweeps of seed heads with a broken, pale leading edge.
        float sweep = patch + broad.g * 0.12 + fleck * 0.09 - 0.54;
        float heads = smoothstep(-0.04, 0.03, sweep);
        float rim = near * smoothstep(-0.01, 0.012, sweep) * (1.0 - smoothstep(0.012, 0.053, sweep));
        float tips = saturate(0.48 + fine.r + fleck);
        // Beyond the blade ring group tufts into broad drifts. Keep the physical
        // shelter mask below independent of the camera's distance.
        float driftHeads = smoothstep(0.43, 0.66, lerp(n.x, n.y, 0.14));
        float tuft = lerp(0.49, n.y + broad.b * 0.15, 0.24 + 0.76 * near);
        paint *= CosmiTurfTint(1, sunlit, lerp(driftHeads, heads, near), tuft);
        float glint = smoothstep(0.48, 0.76, tips) * rim;
        paint += half3(0.75, 0.46, 0.16) * (glint * 0.56 + fringe * heads * 0.32);
        shelter = lerp(1.25, 0.70, heads);
    }
    else if (kind < 2.5)
    {
        // Pools of cool moss interrupted by warm leaf litter.
        float moss = smoothstep(0.39, 0.51, patch + broad.b * 0.12 + fleck * 0.15);
        float leaves = near * smoothstep(0.31, 0.46, fine.r + fleck * 0.64) * (1.0 - sunlit * 0.75);
        half3 mulch = _Rock.rgb * half3(0.52, 0.32, 0.24);
        paint *= CosmiTurfTint(2, sunlit, 0);
        paint = lerp(mulch, paint, 0.29 + moss * 0.71);
        paint = lerp(paint, half3(0.55, 0.24, 0.054), leaves * 0.57);
        paint += half3(0.30, 0.55, 0.12) * _SurfaceWeather.z * (fringe + moss * 0.11);
        damp = 1.0 - moss;
        shelter = 0.84 + damp * 0.65;
    }
    else if (kind < 3.5)
    {
        // Damp peat reaches above the waterline in tongues, leaving raised moss islands.
        turf = settle * (1.0 - snow);
        float island = patch + fleck * 0.08 + min(g.height - _SeaLevel, 1.0) * 0.09;
        damp = (1.0 - smoothstep(0.48, 0.57, island)) * settle;
        half3 peat = _Rock.rgb * half3(0.46, 0.37, 0.32);
        half3 moss = lerp(_Low.rgb, _Mid.rgb, sunlit) * half3(1.15, 0.88, 0.61);
        paint = lerp(lerp(c, moss, 0.79), peat, damp);
        float bank = near * smoothstep(0.50, 0.54, island) * (1.0 - smoothstep(0.54, 0.57, island));
        paint += _ShallowWater.rgb * damp * (0.08 + 0.32 * grazing);
        paint += half3(0.32, 0.39, 0.11) * bank * saturate(0.49 + fine.g);
        shelter = 0.70 + damp * 0.76;
        paint += _Shore.rgb * fringe * (1.0 - damp) * 0.26;
        paint += fringe * (half3(0.40, 0.55, 0.09) * _SurfaceWeather.z +
            half3(0.35, 0.11, 0.44) * _SurfaceWeather.w);
    }
    else if (kind == COSMI_RIVER_VALLEY)
    {
        // Follow the channel rather than sea level: the valley floor rises upstream.
        float wash = river + (patch - 0.5) * 0.32 + fleck * 0.055;
        float bank = smoothstep(0.025, 0.17, wash);
        float lip = near * (1.0 - smoothstep(0.005, 0.041, abs(wash - 0.083)));
        float silt = smoothstep(0.36, 0.58, n.y + broad.g * 0.17 + fleck * 0.15);
        damp = smoothstep(0.09, 0.28, wash) * settle;
        half3 gravel = lerp(_Rock.rgb * half3(0.51, 0.58, 0.67), _Shore.rgb * half3(1.08, 0.86, 0.64), silt);
        paint *= CosmiTurfTint(kind, sunlit, 0);
        paint = lerp(paint, gravel, bank);
        paint += _Shore.rgb * (lip * saturate(0.46 + fine.r) * 0.61 + fringe * bank * 0.42);
        paint += _ShallowWater.rgb * damp * grazing * grazing * 0.32;
        shelter = lerp(1.27, 0.48, damp);
    }
    else if (kind == COSMI_CAVERN)
    {
        // Mineral curtains follow seepage down the towers, then spread along the stream bank.
        float wall = smoothstep(0.018, 0.14, g.slope);
        float seep = abs(n.y + broad.g * 0.1 - 0.48);
        float groove = 1.0 - smoothstep(0.012, 0.085, seep);
        float wash = river + (patch - 0.5) * 0.28 + fleck * 0.07;
        float bank = smoothstep(0.018, 0.19, wash);
        float edge = lerp(abs(wash - 0.09), abs(seep - 0.065), wall);
        float width = fwidth(edge);
        float rim = near * (1.0 - smoothstep(0.023, 0.11, width))
            * (1.0 - smoothstep(0.006, 0.03 + width, edge)) * saturate(0.56 + fine.r + fleck);
        float rain = saturate(_IceWeather.y + _SurfaceWeather.x);
        damp = saturate(bank + groove * (0.36 + wall * 0.64));
        half3 limestone = lerp(half3(0.085, 0.11, 0.18), half3(0.63, 0.51, 0.34), sunlit);
        half3 moss = lerp(_Low.rgb, _Mid.rgb, sunlit) * half3(0.69, 0.91, 0.67);
        paint = lerp(moss, limestone, saturate(wall + bank + smoothstep(0.45, 0.66, n.x) * 0.74));
        paint = lerp(paint, c, 0.29) * (1.0 - damp * (0.33 + rain * 0.25));
        paint += half3(0.79, 0.63, 0.37) * rim + _ShallowWater.rgb * damp * grazing * grazing * (0.14 + rain * 0.38);
        paint += half3(0.54, 0.83, 0.13) * _RadDust * (rim + fringe * damp + groove * 0.13) * (1.0 - rain * 0.5);
        shelter = 0.78 + groove * 0.73 - bank * 0.41 - _DuneWeather.x * (1.0 - groove) * 0.29;
        turf = 1.0 - snow * settle;
    }
    else if (kind == COSMI_MOUNTAIN)
    {
        // Fold the strata along the range axis. Narrow gullies collect snow below the exposed ribs.
        float face = smoothstep(0.018, 0.155, g.slope + (patch - 0.5) * 0.12);
        float fold = along * 0.105 + n.x * 1.4 + broad.g * 0.13;
        float rib = abs(frac(fold) - 0.5);
        float phase = g.height * 0.31 + rib * 1.65 + n.y * 0.63 + broad.r * 0.09;
        float edge = frac(phase + 0.5) - 0.5;
        float stroke = near * (1.0 - smoothstep(0.065, 0.32, fwidth(phase)));
        float crack = stroke * (1.0 - smoothstep(0.015, 0.115, abs(edge)));
        float lip = stroke * (1.0 - smoothstep(0.02, 0.105, abs(edge - 0.13))) * saturate(0.48 + fine.r + fleck);
        float chine = smoothstep(0.12, 0.39, rib + fleck * 0.08);
        float wind = saturate(_DuneWeather.x * 0.62 + _DuneWeather.y * 0.32 + _DuneWeather.z);
        float rain = saturate(_IceWeather.y + _SurfaceWeather.x);
        half3 meadow = c * lerp(half3(0.57, 0.81, 0.86), half3(1.42, 1.19, 0.68), sunlit);
        half3 crag = lerp(half3(0.067, 0.091, 0.158), half3(0.45, 0.36, 0.29), chine * 0.68 + sunlit * 0.32);
        damp = saturate((1.0 - chine) * 0.56 + crack * 0.74);
        paint = lerp(meadow, lerp(crag, c, 0.19), face) * (1.0 - crack * face * 0.42 - damp * rain * 0.31);
        paint += half3(0.59, 0.43, 0.24) * (lip * face * (0.5 + wind * 0.36) + fringe * (1.0 - face) * 0.58);
        paint += _Snow.rgb * rain * grazing * grazing * (lip + damp * 0.22);
        paint += half3(0.38, 0.58, 0.13) * _RadDust * (fringe + crack * 0.36) * (1.0 - rain * 0.72);
        shelter = 0.86 + damp * 1.04 - wind * chine * 0.61;
        turf = 1.0 - snow * settle;
    }
    else if (kind == COSMI_PLATEAU)
    {
        // The wind combs the cap across the stamp. Exposed beds follow altitude down the scarp.
        float wall = smoothstep(0.009, 0.09, g.slope + broad.g * 0.009);
        float ribbon = along * 0.22 + n.x * 1.7 + n.y * 0.42 + broad.g * 0.12;
        float bed = g.height * 0.29 + n.x * 1.24 + n.y * 0.51 + broad.r * 0.07;
        float2 phase = float2(ribbon, bed);
        float2 detail = float2(1.0 - wall, wall) * near * (1.0 - smoothstep(0.06, 0.28, fwidth(phase)));
        detail.y *= smoothstep(0.26, 0.57, patch + broad.g * 0.16);
        float2 crest = frac(phase + 0.5) - 0.5;
        float seam = dot(detail, 1.0 - smoothstep(0.01, 0.12, abs(crest)));
        float rim = dot(detail, 1.0 - smoothstep(0.02, 0.10, abs(crest - 0.13))) * saturate(0.55 + fine.r + fleck);
        float heath = smoothstep(0.41, 0.63, patch + 0.08 * fleck);
        float scour = saturate(_DuneWeather.x * 0.46 + _DuneWeather.y * 0.52 + _DuneWeather.z);
        float rain = saturate(_IceWeather.y + _SurfaceWeather.x);
        half3 cap = c * lerp(half3(0.62, 0.81, 0.91), half3(1.38, 1.13, 0.68), heath);
        half3 rock = lerp(half3(0.086, 0.083, 0.14), half3(0.47, 0.24, 0.112), sunlit);
        damp = saturate(seam + (1.0 - heath) * 0.52);
        paint = lerp(cap, lerp(rock, c, 0.22), wall);
        paint *= 1.0 - seam * lerp(0.16, 0.44, wall) - rain * damp * 0.28;
        paint += half3(0.55, 0.38, 0.14) * (rim * (0.38 + scour * 0.34) + fringe * heath * 0.52);
        paint += _Snow.rgb * rain * grazing * grazing * (rim + damp * 0.22);
        paint += half3(0.37, 0.62, 0.09) * _RadDust * (fringe + seam * 0.35) * (1.0 - rain * 0.65);
        shelter = 0.92 + damp * 0.91 - scour * heath * 0.55;
        turf = 1.0 - snow * settle;
    }
    else if (kind == COSMI_BASALT)
    {
        // The joint continues down the riser. Only the horizontal cap weathers to iron ochre.
        float wall = smoothstep(0.012, 0.115, g.slope);
        float joint = 0.0, rim = 0.0, column = 0.5;
        // Project onto the reference sphere so each column keeps its outline across height steps.
        [branch] if (near > 0.0)
        {
            float gap = CosmiPebbles(g.up * (_Radius * 0.43), column);
            float width = fwidth(gap);
            float detail = near * (1.0 - smoothstep(0.05, 0.21, width));
            joint = detail * (1.0 - smoothstep(0.005, 0.051 + width, gap)) * saturate(0.72 + broad.g);
            rim = detail * (1.0 - smoothstep(0.004, 0.032 + width, abs(gap - 0.072)))
                * saturate(0.14 + fine.r + fleck + broad.g);
        }
        float oxide = smoothstep(0.46, 0.68, patch + fleck * 0.17 + (column - 0.5) * near * 0.17);
        half3 cap = lerp(half3(0.068, 0.098, 0.15), half3(0.32, 0.15, 0.064), oxide);
        half3 face = lerp(half3(0.038, 0.043, 0.088), half3(0.16, 0.19, 0.26), sunlit);
        float rain = saturate(_IceWeather.y + _SurfaceWeather.x);
        damp = saturate(joint + (1.0 - oxide) * settle * 0.48);
        paint = lerp(lerp(cap, face, wall), c, 0.13 + settle * 0.14);
        paint *= 1.0 - joint * 0.56 - damp * rain * 0.23;
        paint += lerp(half3(0.57, 0.36, 0.17), half3(0.23, 0.32, 0.44), wall) * rim;
        paint += _Snow.rgb * rain * grazing * grazing * (rim + damp * 0.23);
        paint += half3(0.42, 0.69, 0.12) * _RadDust * (rim + joint * 0.31 + fringe) * (1.0 - rain * 0.6);
        shelter = 0.84 + joint * 0.94 - _DuneWeather.x * (1.0 - joint) * 0.38;
        turf = 1.0 - snow * settle;
    }
    else if (kind == COSMI_VOLCANO)
    {
        float flow = along * 0.19 + g.height * 0.12 + n.x * 1.42 + broad.g * 0.15;
        float width = fwidth(flow);
        float edge = frac(flow) - 0.5;
        float detail = near * (1.0 - smoothstep(0.06, 0.24, width));
        float channel = 1.0 - smoothstep(0.018, 0.12, abs(n.y + broad.b * 0.08 - 0.48));
        float fold = detail * (1.0 - smoothstep(0.02, 0.12 + width, abs(edge)));
        float lip = detail * (1.0 - smoothstep(0.012, 0.068 + width, abs(edge - 0.104)));
        float scoria = smoothstep(0.39, 0.63, patch + fleck * 0.17 - channel * 0.13);
        half3 basalt = lerp(half3(0.054, 0.058, 0.105), half3(0.41, 0.115, 0.054), scoria);
        float rain = saturate(_IceWeather.y + _SurfaceWeather.x);
        damp = saturate(channel + fold);
        float sulfur = saturate(0.36 + broad.r + fine.g * 0.63 + fleck);
        paint = lerp(basalt, c, 0.32 + settle * 0.16) * (1.0 - damp * (0.35 + rain * 0.26));
        paint += half3(0.81, 0.55, 0.13) * sulfur * (lip + fringe * channel);
        paint += _Snow.rgb * rain * grazing * grazing * (lip + channel * 0.24) * 0.52;
        shelter = 0.78 + damp * 0.94 - _DuneWeather.x * (1.0 - damp) * 0.37;
        turf = 1.0 - snow * settle;
    }
    else if (kind == COSMI_RIFT)
    {
        // Break the dipping beds where vertical joints cross the scarp.
        float wall = smoothstep(0.013, 0.105, g.slope);
        float joint = abs(n.y + broad.g * 0.08 - 0.48);
        float fault = 1.0 - smoothstep(0.008, 0.065, joint);
        float bed = (g.height - along * 0.085) * 0.39 + n.x * 0.63 + broad.b * 0.07
            + smoothstep(0.46, 0.50, n.y + broad.g * 0.08) * 0.34;
        float width = fwidth(bed);
        float edge = frac(bed) - 0.5;
        float detail = near * (1.0 - smoothstep(0.045, 0.22, width)) * saturate(0.72 + fine.g);
        float seam = detail * (1.0 - smoothstep(0.018, 0.09 + width, abs(edge)));
        float lip = detail * (1.0 - smoothstep(0.009, 0.046 + width, abs(edge - 0.083)));
        float oxide = smoothstep(0.38, 0.64, patch + edge * detail * 0.14 - fault * 0.19);
        half3 rock = lerp(half3(0.070, 0.063, 0.115), half3(0.52, 0.18, 0.075), oxide);
        rock = lerp(rock, c, 0.38) * (1.0 - seam * 0.53 - fault * 0.36);
        rock += half3(0.57, 0.32, 0.13) * lip * (1.0 - fault);
        float scree = smoothstep(0.51, 0.63, patch + fleck * 0.19 + fault * 0.09);
        half3 floorTint = c * CosmiTurfTint(kind, sunlit, 0);
        floorTint = lerp(floorTint, lerp(rock, _Shore.rgb, 0.43), scree * 0.69);
        paint = lerp(floorTint, rock, wall);
        damp = saturate(fault + seam + scree * 0.28);
        float rain = saturate(_IceWeather.y + _SurfaceWeather.x);
        paint *= 1.0 - rain * damp * 0.38;
        paint += _Snow.rgb * rain * grazing * grazing * (lip + fringe * scree) * 0.48;
        shelter = 0.68 + damp * 0.92 - _DuneWeather.x * (1.0 - damp) * 0.26;
        turf = 1.0 - snow * settle;
    }
    else if (kind == COSMI_ETERNAL_DAY || kind == COSMI_ETERNAL_NIGHT)
    {
        // The stamp's cross-shore axis bends the glacial grooves around the headlands.
        bool day = kind == COSMI_ETERNAL_DAY;
        float height = g.height - _SeaLevel + (patch - 0.5) * 1.4 + fleck * 0.24;
        float beach = 1.0 - smoothstep(1.4, 4.8, height);
        damp = 1.0 - smoothstep(0.62, 1.65 + 0.46 * _DuneWeather.x, height);
        float band = along * (day ? 0.079 : 0.123) + g.height * 0.16 + n.x * 2.15 + n.y * 0.32 + broad.b * 0.14;
        float cut = abs(frac(band) - 0.5) + fleck * 0.14;
        float exposed = smoothstep(0.37, 0.64, n.x * 0.55 + n.y * 0.45 + broad.g * 0.16);
        float groove = (1.0 - smoothstep(0.035, 0.16, cut)) * exposed * (0.25 + near * 0.75);
        float rim = near * (1.0 - smoothstep(0.01, 0.064, abs(cut - 0.16))) * exposed;
        float rock = smoothstep(0.04, 0.26, g.slope + groove * 0.11 + (n.x - 0.5) * 0.42);
        half3 stone = _Rock.rgb * (day ? lerp(half3(0.54, 0.52, 0.64), half3(1.36, 0.93, 0.57), sunlit)
                                       : lerp(half3(0.29, 0.25, 0.54), half3(0.52, 0.81, 0.96), sunlit));
        half3 sand = _Shore.rgb * (day ? half3(1.14, 0.91, 0.64) : half3(0.39, 0.55, 0.79));
        half3 heath = c * CosmiTurfTint(kind, sunlit, 0);
        paint = lerp(lerp(heath, sand, beach), stone, rock) * (1.0 - groove * 0.34 - damp * 0.29);
        half3 edge = day ? half3(1.0, 0.68, 0.25) : half3(0.18, 0.79, 0.93);
        paint += edge * ((rim + fringe) * (0.14 + 0.22 * rock) + damp * grazing * grazing * 0.31);
        if (day)
        {
            paint += edge * _SolarFlare * (sunlit * 0.11 + rim * 0.64 + fringe * 0.38);
            // P3-47: Evaporative polygonal salt crust and bright brine rims on dry eternal_day shores.
            if (_CosmiCoastalSaltCrust > 0.001)
            {
                float saltMask = saturate(_CosmiCoastalSaltCrust) * beach * settle;
                float saltId;
                float saltGap = CosmiPebbles(g.up * (_Radius * 1.15), saltId);
                float saltRidge = 1.0 - smoothstep(0.015, 0.09, saltGap);
                half3 saltCol = lerp(half3(0.95, 0.92, 0.86), half3(0.84, 0.93, 0.94), saltRidge * 0.35);
                paint = lerp(paint, saltCol, saltMask * (0.45 + 0.35 * saltRidge));
            }
        }
        else paint += half3(0.37, 0.07, 0.53) * _SurfaceWeather.w * (groove + damp * 0.45);
        paint += half3(0.35, 0.59, 0.12) * _RadDust * (fringe + groove * 0.32) * (1.0 - _IceWeather.y);
        turf = 1.0 - snow * settle;
        shelter = (0.76 + groove * 0.84) * (1.0 - damp * 0.62);
    }
    else if (kind == COSMI_ARCHIPELAGO)
    {
        // The high-water mark follows the beach, while spray can climb above it.
        float height = g.height - _SeaLevel + (patch - 0.5) * 1.6 + fleck * 0.28;
        float spray = _SaltSpray * (1.0 - _WaterGlow);
        float reach = 0.95 + spray * (1.8 + _DuneWeather.x * 2.6);
        damp = 1.0 - smoothstep(reach - 0.58, reach + 0.62, height);
        float beach = 1.0 - smoothstep(1.75, 4.6, height);
        float ledge = n.y + broad.g * 0.17 + fleck * 0.23 + g.slope * 1.65 - 0.61;
        float reef = smoothstep(-0.055, 0.062, ledge);
        float rim = near * (1.0 - smoothstep(0.015, 0.068, abs(ledge - 0.063)));
        half3 rock = _Rock.rgb * lerp(half3(0.28, 0.48, 0.56), half3(0.83, 0.77, 0.61), sunlit);
        half3 sand = _Shore.rgb * lerp(half3(0.86, 0.69, 0.56), half3(1.18, 1.09, 0.91), sunlit);
        half3 canopy = c * CosmiTurfTint(kind, sunlit, 0);
        paint = lerp(lerp(canopy, sand, beach), rock, reef * max(beach, smoothstep(0.03, 0.19, g.slope)));
        paint *= 1.0 - damp * half3(0.58, 0.32, 0.23);
        paint += _ShallowWater.rgb * damp * (0.14 + grazing * grazing * 0.62);
        float wrack = near * (1.0 - smoothstep(0.04, 0.22, abs(height - 1.23))) * saturate(0.52 + fine.r);
        paint += _Shore.rgb * beach * (rim * 0.38 + fringe * 0.25);
        paint += _Snow.rgb * (1.0 - _WaterGlow) * (wrack * 0.47 + spray * damp * (rim + fringe) * 0.72);
        turf = 1.0 - snow * settle;
        float rain = saturate(_IceWeather.y + _SurfaceWeather.x);
        paint += half3(0.40, 0.65, 0.10) * _RadDust * (fringe + rim * beach) * (1.0 - rain * 0.75);
        shelter = lerp(1.32, 0.48, reef) * (1.0 - damp * 0.58);
    }
    else if (kind == COSMI_FJORD)
    {
        // Glacial polish follows the waterline. Wind carries spray higher up the rock.
        float shore = g.height - _SeaLevel + (patch - 0.5) * 1.65 + fleck * 0.24;
        float spray = _SaltSpray * (1.0 - _WaterGlow);
        float reach = 1.15 + spray * (2.4 + 2.2 * _DuneWeather.x);
        damp = 1.0 - smoothstep(reach - 0.6, reach + 0.4, shore);
        float wall = max(smoothstep(0.035, 0.23, g.slope), 1.0 - smoothstep(1.2, 3.8, shore));
        float band = g.height * 0.31 + n.x * 1.35 + broad.g * 0.09 + along * 0.047;
        float span = fwidth(band);
        float edge = frac(band) - 0.5;
        float marks = near * (1.0 - smoothstep(0.08, 0.34, span)) * smoothstep(0.39, 0.63, n.y + fleck * 0.32);
        float lip = marks * (1.0 - smoothstep(0.012, 0.068 + span, abs(edge - 0.068)));
        float groove = marks * (1.0 - smoothstep(0.021, 0.12 + span, abs(edge + 0.044)));
        half3 stone = lerp(c, _Rock.rgb, 0.21) * lerp(half3(0.46, 0.71, 0.86), half3(1.10, 1.06, 0.94), sunlit);
        stone *= 1.0 - groove * 0.48;
        stone += lerp(_Shore.rgb, _Snow.rgb, 0.68) * lip * 0.26;
        half3 upland = _FrozenGround > 0.5
            ? lerp(half3(0.54, 0.82, 1.02), half3(0.94, 1.03, 1.09), sunlit)
            : CosmiTurfTint(kind, sunlit, 0);
        paint = lerp(c * upland, stone, wall);
        paint *= 1.0 - damp * half3(0.58, 0.36, 0.22);
        paint += _ShallowWater.rgb * damp * (0.16 + grazing * grazing * 0.56);
        float salt = near * (1.0 - smoothstep(0.035, 0.24, abs(shore - reach))) * saturate(0.56 + fine.r);
        paint += _Snow.rgb * (1.0 - _WaterGlow) * (salt * 0.52 + spray * (fringe + lip) * 0.66);
        turf = 1.0 - snow * settle;
        shelter = lerp(1.28, 0.32, damp);
    }
    else if (kind == COSMI_SLATE)
    {
        // Beds rise along the cuesta's local u axis. Keep broad planes after the thin cleavage edges fade.
        float wall = smoothstep(0.04, 0.27, g.slope);
        float bed = (g.height - along * 0.24) * 0.43 + n.x * 0.74 + broad.g * 0.045;
        float width = fwidth(bed);
        float edge = frac(bed) - 0.5;
        float split = near * (1.0 - smoothstep(0.05, 0.21, width))
            * smoothstep(0.36, 0.59, n.y + fleck * 0.39 + broad.r * 0.13);
        float cleft = split * (1.0 - smoothstep(0.012, 0.067 + width, abs(edge)));
        float rim = split * (1.0 - smoothstep(0.008, 0.032 + width, abs(edge - 0.069)));
        rim *= 0.42 + wall * 0.45 + CosmiDab(fine.g) * 0.13;
        float oxide = smoothstep(0.53, 0.67, patch + broad.b * 0.09 - wall * 0.09);
        half3 shale = lerp(half3(0.065, 0.085, 0.16), half3(0.25, 0.39, 0.44),
            smoothstep(0.27, 0.60, patch - wall * 0.12));
        half3 rust = lerp(half3(0.55, 0.28, 0.16), _Low.rgb, settle * 0.48);
        paint = lerp(c, lerp(shale, rust, oxide), 0.67 + wall * 0.17);
        paint *= 1.0 + CosmiDab(broad.g) * 0.12 + CosmiDab(fine.r) * near * 0.09;
        damp = saturate(cleft + (1.0 - sunlit) * settle * 0.64);
        float wetSlate = saturate(_IceWeather.y + _SurfaceWeather.x);
        paint *= 1.0 + fleck * 0.26 - cleft * 0.48 - damp * wetSlate * 0.30;
        paint += half3(0.22, 0.26, 0.28) * rim * (0.64 + grazing * wetSlate);
        paint += half3(0.12, 0.41, 0.58) * _DuneWeather.w * (rim + fringe * 0.52) * (0.3 + grazing);
        float scour = saturate(_DuneWeather.x * 0.32 + _DuneWeather.y) * (1.0 - wetSlate);
        paint = lerp(paint, _Shore.rgb, scour * settle * (cleft * 0.42 + oxide * 0.20));
        shelter = 0.60 + damp * 0.91;
        float ash = smoothstep(0.0, 0.78, _AshCover * settle * shelter);
        paint = lerp(paint, lerp(half3(0.35, 0.32, 0.33), half3(0.13, 0.11, 0.12), wetSlate),
            ash * (0.72 + fleck * 0.18));
        turf = 1.0 - snow;
    }
    else if (kind == COSMI_GRANITE)
    {
        // Broken exfoliation sheets wrap the dome. Filter the paired shadow and lip together at distance.
        float wall = smoothstep(0.035, 0.30, g.slope);
        float shell = g.height * 0.16 + n.x * 2.4 + n.y * 0.48 + broad.g * 0.06;
        float width = fwidth(shell);
        float edge = frac(shell) - 0.5;
        float detail = near * (1.0 - smoothstep(0.045, 0.23, width))
            * smoothstep(0.32, 0.59, n.y + fleck * 0.24);
        float seam = detail * (1.0 - smoothstep(0.018, 0.095 + width, abs(edge)));
        float lip = detail * (1.0 - smoothstep(0.012, 0.066 + width, abs(edge - 0.10)));
        float wetRock = saturate(_IceWeather.y + _SurfaceWeather.x);
        float pocket = 1.0 - smoothstep(0.35, 0.56, patch + fleck * 0.13);
        float feldspar = smoothstep(0.38, 0.62, patch + broad.g * 0.08 - wall * 0.08);
        half3 stone = lerp(half3(0.13, 0.18, 0.26), half3(0.72, 0.43, 0.34), feldspar);
        paint = lerp(c, stone, 0.61 + wall * 0.16);
        paint *= 1.0 + fleck * 0.28 - seam * (0.43 + wetRock * 0.32) - pocket * wetRock * 0.22;
        // Quartz catches grazing light along broken sheet edges, especially after rain.
        float quartz = smoothstep(0.55, 0.69, n.x + broad.r * 0.10) * (1.0 - wall * 0.48);
        float glint = quartz * grazing * grazing * (0.32 + wetRock);
        paint += half3(0.25, 0.21, 0.18) * (lip + fringe * 0.42);
        paint += half3(0.29, 0.36, 0.42) * (quartz * lip + glint * fringe);
        paint += half3(0.08, 0.36, 0.48) * _DuneWeather.w * (lip + fringe * 0.55) * (0.32 + grazing);
        float scour = saturate(_DuneWeather.x * 0.35 + _DuneWeather.y) * (1.0 - wetRock);
        paint = lerp(paint, _Shore.rgb, scour * settle * (pocket * 0.34 + seam * 0.32));
        shelter = 0.52 + pocket * 0.92 + seam * 0.48;
        damp = saturate(pocket + seam);
        float ash = smoothstep(0.0, 0.78, _AshCover * settle * shelter);
        paint = lerp(paint, lerp(half3(0.35, 0.32, 0.33), half3(0.13, 0.11, 0.12), wetRock),
            ash * (0.72 + fleck * 0.18));
        turf = 1.0 - snow;
    }
    else if (kind == COSMI_KARST)
    {
        // Project down the local vertical so runoff follows the limestone towers across LOD seams.
        float wall = smoothstep(0.025, 0.23, g.slope);
        float flow = along * 0.58 + n.x * 2.1 + n.y * 0.32 + broad.g * 0.06;
        float width = fwidth(flow);
        float cut = frac(flow) - 0.5;
        float detail = near * (1.0 - smoothstep(0.06, 0.32, width));
        float groove = (1.0 - smoothstep(0.02, 0.16 + width, abs(cut))) * detail;
        float rim = (1.0 - smoothstep(0.01, 0.065 + width, abs(cut - 0.15))) * detail
            * smoothstep(0.39, 0.61, patch + fleck * 0.36);
        float basin = 1.0 - smoothstep(0.34, 0.58, patch + fleck * 0.16);
        float wet = saturate(_IceWeather.y + _SurfaceWeather.x);
        float runoff = wet * groove;
        // Dissolution undercuts the beds. Break the calcite lip where runoff cuts through it.
        float bed = g.height * 0.23 + patch * 0.72 + broad.g * 0.055;
        float footprint = fwidth(bed);
        float ledge = frac(bed) - 0.5;
        float exposure = wall * (1.0 - smoothstep(0.08, 0.35, footprint))
            * smoothstep(0.32, 0.55, n.y + fleck * 0.24);
        float recess = exposure * (1.0 - smoothstep(0.03, 0.16 + footprint, abs(ledge)));
        float calcite = exposure * (1.0 - groove) * (1.0 - smoothstep(0.01, 0.06 + footprint, abs(ledge - 0.13)));
        half3 chalk = lerp(half3(0.23, 0.34, 0.39), half3(0.87, 0.81, 0.65), sunlit);
        half3 face = lerp(c, chalk, 0.52) * (1.0 - groove * 0.38 - runoff * 0.31);
        face *= 1.0 - recess * (0.33 + wet * 0.16);
        face += half3(0.34, 0.32, 0.25) * (rim + calcite);
        face += half3(0.23, 0.37, 0.41) * wet * grazing * (calcite + rim);
        half3 floorTint = lerp(_Mid.rgb * half3(0.48, 0.72, 0.69), chalk, 0.28 + sunlit * 0.48);
        paint = lerp(lerp(c, floorTint, 0.68), face, wall) * (0.91 + 0.16 * n.y + 0.08 * CosmiDab(broad.r));
        paint += half3(0.16, 0.54, 0.67) * _DuneWeather.w * (0.35 + 0.65 * grazing)
            * (rim * wall + fringe * fringe * 0.58);
        shelter = 0.54 + basin * 0.92 + groove * 0.38;
        damp = saturate(basin + runoff);
        float scour = saturate(_DuneWeather.x * 0.32 + _DuneWeather.y) * (1.0 - wet);
        paint = lerp(paint, _Shore.rgb, scour * settle * (fringe * 0.52 + basin * 0.21));
        float ash = smoothstep(0.0, 0.78, _AshCover * settle * shelter);
        paint = lerp(paint, lerp(half3(0.35, 0.32, 0.33), half3(0.13, 0.11, 0.12), wet),
            ash * (0.72 + fleck * 0.18));
        turf = 1.0 - snow;
    }
    else if (kind == COSMI_CANYON)
    {
        // Follow radial elevation across chunk seams. Keep broad beds when the thin calcite rims become subpixel.
        float wall = smoothstep(0.035, 0.24, g.slope);
        float bed = g.height * 0.36 + n.x * 1.28 + n.y * 0.14 + broad.g * 0.04;
        float width = fwidth(bed);
        float cut = frac(bed) - 0.5;
        float seam = (1.0 - smoothstep(0.008, 0.052 + width, abs(cut))) * near
            * (1.0 - smoothstep(0.04, 0.24, width)) * smoothstep(0.42, 0.63, patch + fleck * 0.32);
        float oxide = smoothstep(0.12, 0.29, abs(cut + 0.06)) * (1.0 - smoothstep(0.18, 0.52, width));
        half3 clay = lerp(_High.rgb, _Shore.rgb, 0.48);
        half3 strata = lerp(clay * half3(0.43, 0.29, 0.53), clay * half3(1.05, 0.56, 0.42), oxide);
        half3 shelf = lerp(_Mid.rgb * half3(0.74, 0.64, 0.85), clay * half3(1.16, 0.91, 0.72), sunlit);
        paint = lerp(shelf, strata, wall);
        // Retain the vertical joints and rain stains of the underlying cliff.
        paint = lerp(paint, c, 0.28 + wall * 0.21) * (0.89 + 0.22 * n.y + 0.09 * CosmiDab(broad.r));
        // Fractures split the caprock into uneven blocks. Let water darken the joint below each lip.
        float joint = along * 0.31 + n.x * 1.64 + n.y * 0.27 + broad.r * 0.05;
        float span = fwidth(joint);
        float split = (1.0 - smoothstep(0.014, 0.085 + span, abs(frac(joint) - 0.5)))
            * (1.0 - smoothstep(0.06, 0.29, span)) * smoothstep(0.31, 0.57, patch + fleck * 0.28);
        float wet = saturate(_IceWeather.y + _SurfaceWeather.x);
        float lip = wall * (1.0 - split) * (1.0 - smoothstep(0.05, 0.26, width))
            * smoothstep(0.32, 0.55, n.y + fleck * 0.36);
        float shadow = lip * (1.0 - smoothstep(0.032, 0.15 + width, abs(cut - 0.09)));
        float rim = lip * (1.0 - smoothstep(0.01, 0.055 + width, abs(cut - 0.23)));
        paint *= 1.0 - (shadow * 0.43 + split * wall * 0.34) * (1.0 + wet * 0.42);
        paint += half3(0.41, 0.23, 0.11) * rim + _Shore.rgb * seam * wall * 0.45;
        paint += half3(0.21, 0.33, 0.39) * wet * grazing * (rim + seam * wall);
        float dust = _DuneWeather.w * (0.32 + 0.68 * grazing);
        paint += half3(0.14, 0.49, 0.68) * dust * (seam * wall + fringe * fringe * 0.47);
        shelter = lerp(1.38, 0.52, sunlit) + split * 0.36;
        damp = saturate(1.0 - sunlit + split * wall);
        float scour = saturate(_DuneWeather.x * 0.38 + _DuneWeather.y) * (1.0 - wet);
        paint = lerp(paint, _Shore.rgb, scour * settle * (fringe * 0.46 + sunlit * 0.17));
        float ash = smoothstep(0.0, 0.76, _AshCover * settle * shelter);
        paint = lerp(paint, lerp(half3(0.33, 0.29, 0.31), half3(0.12, 0.09, 0.12), wet),
            ash * (0.74 + fleck * 0.16));
        turf = 1.0 - snow;
    }
    else if (kind == COSMI_DESERT)
    {
        // Keep the broad slip face readable after the camera loses individual ripples.
        float bank = n.x + broad.r * 0.11 + (n.y - 0.5) * 0.4;
        float pan = (1.0 - smoothstep(0.01, 0.08, g.slope)) * (1.0 - smoothstep(0.22, 0.42, bank));
        float face = smoothstep(0.35, 0.59, bank);
        float crest = bank - 0.49 + fine.r * 0.018;
        float rim = (1.0 - smoothstep(0.006, 0.036 + fwidth(crest), abs(crest))) * sunlit * near;
        half3 sand = lerp(half3(0.78, 0.39, 0.135), _Shore.rgb, 0.38);
        half3 hollow = lerp(half3(0.26, 0.105, 0.105), _Mid.rgb, 0.26);
        paint = lerp(hollow, sand, 0.16 + 0.84 * face);
        paint = lerp(paint, _Low.rgb, 0.10 + 0.24 * pan);
        paint = lerp(paint, c, 0.12);
        paint *= 1.0 + (n.y - 0.5) * 0.28 + CosmiDab(broad.g) * 0.09;
        paint += half3(0.24, 0.15, 0.055) * rim;
        // Only the tangent component separates opposing slopes on a spherical horizon.
        float exposure = dot(g.normal - g.up * dot(g.normal, g.up), GetMainLight().direction);
        // A broken amber shoulder separates the sun-facing slope from the cool slip face.
        float turn = exposure + (n.y - 0.5) * 0.055 + broad.g * 0.012;
        float shade = smoothstep(0.008, 0.13, -turn);
        paint *= lerp(1.0, half3(0.62, 0.55, 0.94), shade);
        paint += half3(0.025, 0.018, 0.052) * shade * (1.0 - face);
        float shoulder = smoothstep(0.025, 0.085, turn) * (1.0 - smoothstep(0.09, 0.20, turn));
        paint += half3(0.14, 0.066, 0.012) * shoulder * face;
        paint += half3(0.17, 0.085, 0.023) * smoothstep(0.025, 0.24, exposure) * (0.45 + face);
        // Local phase slips split a ripple into two, without moving the underlying dune.
        float fork = smoothstep(0.33, 0.68, n.y + broad.g * 0.26);
        float phase = along * 1.65 + n.x * 5.0 + n.y * 0.88 + fine.g * 0.14 + fork;
        float width = fwidth(phase);
        float detail = (1.0 - smoothstep(0.07, 0.30, width)) * near * (1.0 - pan * 0.76)
            * smoothstep(0.22, 0.64, n.y + broad.g * 0.28);
        float ridge = frac(phase) - 0.5;
        float lip = 1.0 - smoothstep(0.018, 0.094 + width, abs(ridge));
        float lee = 1.0 - smoothstep(0.03, 0.21 + width, abs(frac(phase + 0.15) - 0.5));
        float dry = 1.0 - saturate(_IceWeather.y + _SurfaceWeather.x);
        float scour = saturate(dot(_DuneWeather.xyz, float3(0.55, 0.68, 1.0)) + _CosmiSea.y * 0.32) * dry;
        shelter = lerp(1.1, 0.37, face) + (n.y - 0.5) * 0.24;
        paint *= 1.0 + detail * (lip * (0.23 + scour * 0.23) - lee * 0.19 + fleck * 0.11);
        paint += _Snow.rgb * fringe * (0.08 + scour * 0.25) * dry;
        paint = lerp(paint, _Shore.rgb, smoothstep(0.46, 0.63, n.y + fleck * 0.24) * scour * 0.32);
        // Wind lifts sand from dry crests. Keep the ripple bed stationary underneath.
        float trail = along * 0.47 + n.y * 2.3 + n.x - _Time.y * 0.64;
        float veil = 1.0 - smoothstep(0.01, 0.17, abs(frac(trail) - 0.5));
        veil *= near * face * scour * (1.0 - smoothstep(0.08, 0.36, fwidth(trail)));
        paint += half3(0.24, 0.165, 0.075) * veil * saturate(fine.r + n.y + _DuneWeather.z * 0.5);
        // The wet front retreats inside the pale mineral margin as standing water drains.
        float basin = bank + g.slope * 2.6 + fleck * 0.045;
        float edgeWidth = max(0.008, fwidth(basin));
        float salt = 1.0 - smoothstep(0.006, 0.021 + edgeWidth, abs(basin - 0.34));
        salt *= near * dry * (1.0 - smoothstep(0.03, 0.09, edgeWidth)) * smoothstep(0.32, 0.6, n.y);
        paint = lerp(paint, half3(1.0, 0.81, 0.53), salt * (0.31 + _SurfaceWeather.y * 0.19));
        // Only exposed salt pans need the cellular pattern. Fade before the seams become subpixel.
        float crust = (1.0 - smoothstep(0.24, 0.36, basin)) * (1.0 - smoothstep(0.018, 0.055, edgeWidth));
        float3 saltPos = g.up * (_Radius * 1.35);
        float footprint = length(fwidth(saltPos));
        crust *= dry * near * (1.0 - smoothstep(0.04, 0.15, footprint));
        UNITY_BRANCH if (crust > 0.001)
        {
            float crystal;
            float gap = CosmiPebbles(saltPos, crystal);
            float seam = 1.0 - smoothstep(0.006, 0.026 + footprint, gap);
            float bevel = 1.0 - smoothstep(0.02, 0.085 + footprint, gap);
            half3 plate = lerp(paint, half3(0.94, 0.76, 0.54), 0.18 + crystal * 0.22);
            paint = lerp(paint, plate * (1.0 + bevel * 0.22 - seam * 0.53), crust);
        }
        float waterline = basin - 0.19 - _IceWeather.y * 0.15;
        float pool = 1.0 - smoothstep(-edgeWidth, edgeWidth, waterline);
        damp = saturate(pan + detail * lee * 0.68);
        paint *= 1.0 - (1.0 - dry) * damp * 0.38;
        paint = lerp(paint, _ShallowWater.rgb, pool * saturate(_IceWeather.y * 3.0) * (0.29 + grazing * 0.52));
        float glint = 1.0 - smoothstep(0.002, 0.012 + edgeWidth, abs(waterline));
        paint += half3(0.38, 0.53, 0.58) * glint * saturate(_IceWeather.y * 4.0)
            * near * (1.0 - smoothstep(0.02, 0.06, edgeWidth)) * smoothstep(0.36, 0.64, n.y + fleck);
        paint += half3(0.36, 0.62, 0.10) * _RadDust * (fringe + rim * 0.6) * dry;
        shelter *= (1.0 - scour * face * 0.48) * (1.0 + detail * (lee * 0.34 - lip * 0.28));
        turf = settle * (1.0 - snow);
    }
    else
    {
        float cut = patch + g.slope * 0.48 + fleck * 0.055;
        float lip = 1.0 - smoothstep(0.008, 0.042, abs(cut - 0.58));
        float hollow = smoothstep(0.49, 0.59, cut);
        turf = 1.0;
        if (kind < 4.5)
        {
            // Narrow rims separate scoops of blue ice from the white bowl.
            paint = lerp(c, c * half3(0.34, 0.63, 0.91), hollow * snow);
            paint = lerp(paint, _Snow.rgb, lip * snow * 0.65);
        }
        else
        {
            half3 heath = c * lerp(half3(0.64, 0.81, 0.88), half3(1.35, 0.94, 0.61), sunlit);
            paint = lerp(heath, c * lerp(1.0, half3(0.63, 0.81, 1.0), hollow), snow);
            paint = lerp(paint, _Snow.rgb, lip * settle * 0.35);
        }
        paint += _Snow.rgb * _IceWeather.w * fringe * 0.44;
    }
    if (kind == COSMI_VOLCANO || kind == COSMI_BASALT)
    {
        float cinder = settle * smoothstep(0.60, 0.78, patch + 0.19 * damp + 0.13 * fleck);
        paint = lerp(paint, half3(0.16, 0.13, 0.15) * (1.0 + fine.g * 0.42), cinder * 0.64);
    }
    if (kind < 3.5 || kind == COSMI_ETERNAL_DAY || kind == COSMI_ETERNAL_NIGHT || kind == COSMI_RIVER_VALLEY || kind == COSMI_ARCHIPELAGO || kind == COSMI_FJORD || kind == COSMI_RIFT || kind == COSMI_VOLCANO || kind == COSMI_CAVERN || kind == COSMI_BASALT || kind == COSMI_MOUNTAIN || kind == COSMI_DESERT || kind == COSMI_PLATEAU)
    {
        float ash = smoothstep(0.0, 0.82, _AshCover * shelter * settle);
        paint = lerp(paint, half3(0.24, 0.21, 0.22) * (1.0 + fleck * 0.45), ash);
    }
    // Carry foliage masses beyond the blade ring using the existing 25 m and 3 m fields.
    // Forest margins fill in sooner than open meadow, with broken straw-lit shoulders.
    if (kind < 2.5)
    {
        float stand = 0.62 * n.x + 0.38 * n.y + 0.09 * broad.b;
        float edge = lerp(0.38, 0.51, step(1.5, kind)) - stand;
        float thicket = smoothstep(-0.05, 0.045, edge);
        float tips = (1.0 - smoothstep(0.0, 0.055, abs(edge + 0.024))) * smoothstep(0.44, 0.63, n.z);
        paint *= lerp(half3(1, 1, 1), half3(0.49, 0.67, 0.83), thicket);
        paint += paint * half3(0.52, 0.32, 0.05) * tips;
    }
    c = lerp(c, paint, turf);
    float wet = saturate(_IceWeather.y + _SurfaceWeather.x * 0.54) * (0.45 + settle * 0.55);
    c *= 1.0 - wet * half3(0.46, 0.37, 0.26);
    c += _ShallowWater.rgb * wet * grazing * grazing * (0.18 + damp * 0.24);
    c = lerp(c, _Shore.rgb, _SurfaceWeather.y * settle * (1.0 - snow) * sunlit * 0.18);
    // Outward normals point down the slope. Loose deposits collect on the downwind face.
    float lee = smoothstep(-0.28, 0.28, dot(g.normal, CosmiWindDir(g.up)));
    float drift = settle * (1.35 - patch + fleck * 0.16) * shelter * lerp(0.52, 1.48, lee);
    if (kind == COSMI_MOUNTAIN || kind == COSMI_FJORD || kind == 5)
    {
        float cold = smoothstep(_SnowLine - 0.24, _SnowLine, g.height / max(_Relief, 0.01));
        float remnant = smoothstep(0.55, 0.83, (1.0 - patch) * lee + fleck * 0.17);
        c = lerp(c, _Snow.rgb, remnant * settle * cold * (1.0 - snow));
        c = lerp(c, half3(0.46, 0.52, 0.18), fringe * (1.0 - snow) * (1.0 - lee) * 0.52);
    }
    c = lerp(c, _Shore.rgb, smoothstep(0.0, 0.62, _IceWeather.z * drift) * 0.84);
    return lerp(c, _Snow.rgb * lerp(half3(0.71, 0.85, 1.0), 1.0, sunlit),
        smoothstep(0.0, 0.54, _IceWeather.x * drift));
}

// The frozen planet and high-latitude stamps share the same relief cues. Keep the
// large masses independent of camera distance, filtering only the narrow brush edges.
half3 CosmiPolarPaint(half3 c, float3 surface, CosmiGround g, float3 n, float3 fine, float3 broad, float detail, float grazing)
{
    float kind = surface.x;
    float flatness = 1.0 - smoothstep(0.07, 0.43, g.slope);
    float bank = n.x * 0.58 + n.y * 0.42 + broad.g * 0.075;
    float grain = (n.z - 0.5 + fine.r * 0.35) * detail;
    float wind = surface.z * 0.19 + n.x * 2.6 + n.y * 0.78 + broad.g * 0.04;
    float filterWidth = fwidth(wind);
    float ridgeOffset = frac(wind) - 0.5;
    float broken = detail * (1.0 - smoothstep(0.035, 0.19, filterWidth)) * smoothstep(0.32, 0.62, n.z);
    float lip = (1.0 - smoothstep(0.012, 0.07, abs(ridgeOffset - 0.072))) * broken;
    float groove = (1.0 - smoothstep(0.012, 0.10, abs(ridgeOffset))) * broken;
    half3 powder = _Snow.rgb * lerp(half3(0.37, 0.55, 0.82), half3(0.84, 0.87, 0.92),
        smoothstep(0.36, 0.57, bank + grain * 0.08));
    half3 blue = lerp(half3(0.028, 0.15, 0.36), half3(0.14, 0.49, 0.68), smoothstep(0.34, 0.64, n.y));
    blue = lerp(blue, powder, grazing * grazing * 0.36);
    half3 paint;
    if (kind == COSMI_MORAINE || kind == 5)
    {
        // Wind-scoured till on ridge tops, warm heath on tundra, snow in the lee.
        float till = smoothstep(0.41, 0.57, n.y + grain * 0.48 + broad.r * 0.14);
        half3 rock = lerp(half3(0.09, 0.12, 0.18), half3(0.46, 0.35, 0.26), till);
        half3 heath = lerp(half3(0.10, 0.19, 0.17), half3(0.52, 0.23, 0.10), till);
        float drift = bank + grain * 0.13 + (flatness - 0.6) * 0.22;
        float snow = smoothstep(0.43, 0.55, drift + 0.19 * dot(g.normal, CosmiWindDir(g.up))) * flatness;
        paint = lerp(kind == COSMI_MORAINE ? rock : heath, powder, snow);
        paint *= 1.0 - 0.27 * (1.0 - smoothstep(0.0, 0.045, abs(drift - 0.43)));
        paint = lerp(c, paint, kind == COSMI_MORAINE ? 0.78 : 0.51);
    }
    else
    {
        float cut = bank + g.slope * 0.48 + grain * 0.045;
        float threshold = kind == COSMI_ICE_FIELD ? 0.62 : (kind == COSMI_GLACIER ? 0.46 : 0.55);
        float exposed = smoothstep(threshold - 0.075, threshold + 0.035, cut);
        float rim = 1.0 - smoothstep(0.004, 0.032, abs(cut - threshold + 0.064));
        paint = lerp(powder, blue, exposed);
        paint *= 1.0 - groove * (kind == COSMI_GLACIER ? 0.72 : 0.32);
        paint = lerp(paint, _Snow.rgb, saturate(rim * 0.54 + lip * 0.62));
        paint = lerp(c, paint, kind == 4 ? 0.64 : 0.86);
    }
    float wet = saturate(_IceWeather.y + _SurfaceWeather.x * 0.48);
    paint *= 1.0 - wet * half3(0.36, 0.22, 0.14) * (1.0 - grazing * grazing);
    paint += _Snow.rgb * _IceWeather.w * (lip + smoothstep(0.32, 0.53, grain)) * 0.48;
    float cover = flatness * (1.45 - bank + grain * 0.15);
    paint = lerp(paint, half3(0.58, 0.39, 0.22), smoothstep(0.0, 0.58, _IceWeather.z * cover));
    paint = lerp(paint, half3(0.15, 0.14, 0.17), smoothstep(0.0, 0.78, _AshCover * cover));
    return lerp(paint, powder, smoothstep(0.0, 0.60, _IceWeather.x * cover));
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

float CosmiMoisture(float3 up, float lat)
{
    float n = CosmiNoise(up * 2.4 + float3(19.3, 7.1, -13.7)) * 0.65
            + CosmiNoise(up * 5.3 + float3(-4.2, 23.8, 11.4)) * 0.35;
    return saturate(n * 0.72 + (1.0 - lat * 0.45) * 0.28 + _MoistureBias * 0.45);
}

half3 CosmiBiomeColor(float3 positionWS, CosmiGround g, float river, out float grass, out float3 n, out float3 fine,
    out float flowers)
{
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
                near, 1.0 - exposure, grazing, surface.z, river);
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
            half3 rubble = bedrock * lerp(0.75, 1.1, sid) * lerp(0.55, 1.0, smoothstep(0.02, 0.15, se));
            c = lerp(c, rubble, scree * rubbleDetail * 0.8);
        }

        grass *= 1.0 - scree;

        float shelfPhase = g.height * 0.72 + n.y * 0.49 + n.x * 2.1;
        float shelfFw = fwidth(shelfPhase);
        float3 plan = g.up * _Radius;
        float rib = 0.5;
        [branch] if (g.slope > 0.045)
            rib = CosmiNoise(plan * 0.084 + 13.0);
        float cleft = 1.0 - smoothstep(0.26, 0.47, rib);
        float shoulder = smoothstep(0.48, 0.68, rib);
        if (rock > 0.001)
        {
            // Strata: thin lighter/darker beds that follow altitude, bent by the large noise so they never look ruled.
            float bed = frac(g.height * 0.17 + n.x * 1.6 + rib * 0.72);
            half3 rockColor = bedrock * lerp(0.86, 1.10, smoothstep(0.36, 0.62, bed)) * lerp(0.94, 1.05, n.z);
            // Rock: hard-edged streaks (chisel marks) over the strata, plus sparse dark cracks from the grain channel.
            rockColor *= 1.0 + CosmiDab(broad.g) * 0.20 * _StrokeStrength + CosmiDab(fine.g) * 0.10 * _StrokeStrength;
            rockColor *= 1.0 - smoothstep(0.28, 0.4, fine.b) * 0.25;
            // Broken ledges cast narrow bands over their foot; fine strata disappear before they alias at distance.
            float crisp = near * (1.0 - smoothstep(0.03, 0.35, shelfFw)) * smoothstep(0.26, 0.55, rib);
            float shelf = smoothstep(0.70, 0.91, frac(shelfPhase)) * crisp;
            rockColor *= 1.0 - shelf * 0.13;

            float living = (1.0 - _WaterGlow) * (1.0 - _FrozenGround);
            [branch] if (crisp > 0.001)
            {
                // A radial position dotted with its tangent vanishes. Project onto the datum sphere
                // instead, so a joint runs through several beds without changing at a chunk boundary.
                float channel = CosmiNoise(plan * 0.31 + 5.0);
                float jointPhase = channel * 2.3 + n.y * 0.19;
                float jointGap = abs(frac(jointPhase + 0.5) - 0.5);
                float joint = (1.0 - smoothstep(0.02, 0.075, jointGap)) * smoothstep(0.36, 0.58, n.y) * crisp;
                rockColor *= 1.0 - joint * 0.5;
                float below = smoothstep(0.05, 0.7, frac(shelfPhase));
                float stain = smoothstep(0.56, 0.76, channel) * below * crisp;
                rockColor *= 1.0 - stain * 0.3;
                float f = frac(shelfPhase);
                float lip = smoothstep(0.88, 0.92, f) * (1.0 - smoothstep(0.96, 0.995, f)) * crisp;
                lip *= smoothstep(0.42, 0.58, n.z + broad.g * 0.3);
                rockColor = lerp(rockColor * (1.0 + lip * 0.18), _Low.rgb * 0.9, lip * 0.45 * living);
            }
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
            if (surface.y < 1 && _WaterGlow <= 0.5) base = CosmiSurfacePaint(c, _CosmiGeoSurface, g, n, fine, broad, near, snow, grazing,
                dot(g.up, float3(0.8, 0, 0.6)) * _Radius, river);
            if (surface.y > 0) stamp = CosmiSurfacePaint(c, surface.x, g, n, fine, broad, near, snow, grazing, surface.z, river);
            float coast = smoothstep(_SeaLevel, _SeaLevel + 0.35, g.height + marsh * 0.27);
            c = lerp(c, lerp(base, stamp, surface.y), coast);
            grass *= 1.0 - lerp(_CosmiGeoSurface == COSMI_DESERT ? 1.0 : 0.0, surface.x == COSMI_DESERT ? 1.0 : 0.0, surface.y);
        }

        // Preserve the local geology palette, but group small beds into buttresses and cool gullies.
        float exposed = smoothstep(0.045, 0.24, g.slope) * (1.0 - snow) * (1.0 - sand);
        [branch] if (exposed > 0.0)
        {
            float rain = saturate(_IceWeather.y + _SurfaceWeather.x);
            float recess = cleft * (0.76 + rain * 0.24);
            c *= 1.0 + exposed * (shoulder * half3(0.24,0.18,0.10) - recess * half3(0.43,0.32,0.19));

            float fertile = lerp(CosmiLedgeHabitat(_CosmiGeoSurface), CosmiLedgeHabitat(surface.x), surface.y);
            float shelf = 1.0 - smoothstep(0.19, 0.42, g.slope + broad.r * 0.16);
            float tufts = smoothstep(0.46, 0.62, n.y * 0.53 + n.z * 0.21 + cleft * 0.26 + fine.g * 0.38);
            float cover = fertile * shelf * tufts * (1.0 - _WaterGlow) * (1.0 - _FrozenGround);
            half3 moss = lerp(_Low.rgb, _Mid.rgb, n.x) * lerp(0.52, 1.12, n.z);
            c = lerp(c, moss, cover * exposed * 0.78);
        }

        if (_WaterGlow > 0.5 && g.height > _SeaLevel)
        {
            // Pale deposits pick out the edge of cooling basalt, with a narrow iron-red seam inside it.
            float crust = n.y * 0.70 + n.x * 0.30 + fine.g * 0.035;
            float fissure = abs(crust - 0.46);
            float hotPatch = smoothstep(0.45, 0.64, n.x) * (1.0 - rock);
            float rim = (1.0 - smoothstep(0.012, 0.043, fissure)) * hotPatch;
            float core = (1.0 - smoothstep(0.002, 0.014 + fwidth(crust), fissure)) * hotPatch;
            c = lerp(c, _Snow.rgb * 0.7, rim * 0.45);
            c = lerp(c, _ShallowWater.rgb, core * 0.68);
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
    float flowers;
    return CosmiBiomeColor(positionWS, g, 0, grass, n, fine, flowers);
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
