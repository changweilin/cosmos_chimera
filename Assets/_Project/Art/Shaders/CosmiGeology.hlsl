#ifndef COSMI_GEOLOGY_INCLUDED
#define COSMI_GEOLOGY_INCLUDED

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

#endif
