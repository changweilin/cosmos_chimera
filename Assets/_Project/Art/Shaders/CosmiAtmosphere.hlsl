// P1-07 / P1-08: lighting, cloud and aerial-perspective helpers shared by every scenery shader (terrain, grass, water,
// sky, toon props), so the ground, what grows on it and the sky above it are shaded by one model and never drift apart.
// REQ: docs/design/vision.md#畫風與沉浸感 (柔和明暗、大氣散射遠景、風場). Asset-free on purpose: all patterns are hashed
// from world position, so a planet needs no texture set and looks the same on every client.
#ifndef COSMI_ATMOSPHERE_INCLUDED
#define COSMI_ATMOSPHERE_INCLUDED

// Written every frame by AtmosphereDriver. All default to 0 when nothing drives them (sandbox scenes, tests), and
// every use below is scaled by one of them, so an undriven scene falls back to plain cel shading with stock fog.
float4 _CosmiPlanet;      // xyz = planet centre, w = radius (0 = no planet: cloud and wind patterns off)
float4 _CosmiPoleAxis;    // xyz = spin axis (wind blows east around it)
float4 _CosmiSkyHorizon;  // rgb = sky colour at the horizon (== fog colour), a = haze strength
float4 _CosmiSkyZenith;   // rgb = sky colour overhead
float4 _CosmiSunColor;    // key light (may be the moon)
float4 _CosmiSunDir;      // unit vector towards the sun, zero outside a run
float4 _CosmiSunDisc;     // rgb = sun disc tint × daylight, a = daylight
float4 _CosmiSkyMotion;   // cloud phase, gust phase, cloud samples, driver active
float4 _CosmiCloud;       // x = coverage 0..1, y = shadow strength, z = drift speed, w = cloud cell size (m)
float4 _CosmiWind;        // x = strength, y = gust speed, z = gust wavelength (m), w = heading (rad from local east toward north)
float4 _CosmiPlayer;      // xyz = player feet, w = push radius (m); grass leans away inside it
float4 _CosmiSceneryWeather; // snow, wetness, windblown sand, diamond dust
float _CosmiAfterRain;
float4 _CosmiWeatherActive;  // liveRain, liveSnow, liveSand, canopyShake
float4 _CosmiSeason;         // spring, summer, autumn, winter
float _CosmiVerdant;
#define COSMI_MAX_BENDERS 8
float4 _CosmiBenders[COSMI_MAX_BENDERS];    // xyz = smoothed feet/wake world pos, w = push radius (m)
float4 _CosmiBenderVel[COSMI_MAX_BENDERS];  // xyz = smoothed horizontal motion/push vector, w = spring bend strength
float _CosmiBenderCount;
#define COSMI_MAX_SCORCH 8
float4 _CosmiScorch[COSMI_MAX_SCORCH];      // xyz = scorch center WS, w = scorch radius (m)
float _CosmiScorchCount;
float4 _CosmiFarFocus;    // xyz = centre of the near scatter field (FarScenery): far silhouettes shrink away inside it
// P1-13 wind sea (Bootstrap/Demo/SeaWaves): four Gerstner swells whose phases the CPU keeps continuous as the wind
// turns. Unset (all zero) = flat water.
float4 _CosmiWaveDir[4];  // xyz = travel direction (world, tangent at the anchor), w = wavenumber k (rad/m)
float4 _CosmiWave[4];     // x = phase at the anchor, y = amplitude (m), z = Gerstner Q
float4 _CosmiWaveAnchor;  // xyz = point the phases are measured from, w = foam drift along the wind (m)
float4 _CosmiSea;         // x = effective wind 0..1, y = gust 0..1, z = significant height (m), w = highest crest (m)
// P3-23 diving visuals (Bootstrap/Demo/UnderwaterView). Unset = no sea: no caustics, surface drawn from above.
float4 _CosmiUnderwater;  // x = camera submerged 0..1, y = camera depth (m), z = sea surface radius from the planet centre (0 = no water sea)
// Wind vortices near the camera (WorldGen.WindField: dust devils, tornadoes, eddies, cyclones), set by PlanetLook.
// Count 0 (undriven) = straight wind everywhere.
#define COSMI_MAX_VORTICES 8
float4 _CosmiVortexA[COSMI_MAX_VORTICES]; // xyz = eye direction from the planet centre (unit), w = core radius (m)
float4 _CosmiVortexB[COSMI_MAX_VORTICES]; // x = outer radius (m), y = spin × peak (−1..1), z = inflow (rad), w = kind (3 = cyclone)
float _CosmiVortexCount;
// P1-20 shading style (vision.md#美術投資 第 7 項), set by ToonStyle. All zero = the original watercolour cel, so
// undriven scenes and the before/after captures share one code path.
float4 _CosmiStyle;  // x = ramp edge width (0 = 0.14), y = shadow takes the sky hue, z = warm terminator band, w = shadow keeps saturation
float4 _CosmiStyleB; // x = two-tone sky/ground ambient, y = extra rim gain, z = outline from base colour and distance

float CosmiHash(float3 p)
{
    p = frac(p * 0.1031);
    p += dot(p, p.zyx + 31.32);
    return frac((p.x + p.y) * p.z);
}

// Trilinear value noise in [0, 1]. 3D rather than 2D + triplanar: a sphere has no seam-free 2D parameterisation.
float CosmiNoise(float3 p)
{
    float3 i = floor(p);
    float3 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = lerp(lerp(CosmiHash(i), CosmiHash(i + float3(1, 0, 0)), f.x),
                   lerp(CosmiHash(i + float3(0, 1, 0)), CosmiHash(i + float3(1, 1, 0)), f.x), f.y);
    float b = lerp(lerp(CosmiHash(i + float3(0, 0, 1)), CosmiHash(i + float3(1, 0, 1)), f.x),
                   lerp(CosmiHash(i + float3(0, 1, 1)), CosmiHash(i + float3(1, 1, 1)), f.x), f.y);
    return lerp(a, b, f.z);
}

float CosmiFbm2(float3 p)
{
    return CosmiNoise(p) * 0.65 + CosmiNoise(p * 2.13 + 17.0) * 0.35;
}

// Gerstner sea at p (GPU Gems 1 ch. 1): returns height above sea level; offset = full displacement (height along up
// plus the horizontal gather that sharpens crests); swell = sin of the longest swell's phase (1 at its crest).
float CosmiWaves(float3 p, float3 up, out float3 offset, out float3 normal, out float swell)
{
    float3 rel = p - _CosmiWaveAnchor.xyz;
    float3 slope = 0;
    float gather = 0;
    float h = 0;
    offset = 0;
    swell = 0;
    [unroll] for (int i = 0; i < 4; i++)
    {
        float3 d = _CosmiWaveDir[i].xyz;
        float k = _CosmiWaveDir[i].w;
        float a = _CosmiWave[i].y;
        float q = _CosmiWave[i].z;
        float s, c;
        sincos(k * dot(rel, d) + _CosmiWave[i].x, s, c);
        h += a * s;
        offset += d * (q * a * c);
        slope += d * (k * a * c);
        gather += q * k * a * s;
        if (i == 0) swell = s;
    }

    offset += up * h;
    normal = normalize(up * (1.0 - gather) - slope);
    return h;
}

// Longest swell only (sin of its phase): enough for the terrain's swash, which only needs when a wave arrives.
float CosmiSwell(float3 p)
{
    return sin(_CosmiWaveDir[0].w * dot(p - _CosmiWaveAnchor.xyz, _CosmiWaveDir[0].xyz) + _CosmiWave[0].x);
}

// Local up at a world position. Never world +Y: "up" is the planet's radial direction (CLAUDE.md#硬性規則).
float3 CosmiUp(float3 positionWS)
{
    return normalize(positionWS - _CosmiPlanet.xyz);
}

// Unit tangent the wind blows along at a point whose up is given: the rule-layer heading (weather.md#風向) measured
// from local east (PlanetFrame.East = up × pole) toward north, so it matches WorldGen.WindField.Tangent.
// Blends smoothly across the poles so blades and trees never snap 180° when crossing the spin axis.
float3 CosmiWindDir(float3 up)
{
    float3 ePole = cross(up, _CosmiPoleAxis.xyz);
    float lPole = length(ePole);
    float3 eFallback = cross(up, float3(1, 0, 0));
    float lFallback = length(eFallback);
    eFallback = lFallback > 1e-4 ? eFallback / lFallback : normalize(cross(up, float3(0, 0, 1)));
    float3 eNorm = lPole > 1e-4 ? ePole / lPole : eFallback;
    float w = smoothstep(1e-4, 0.04, lPole);
    float3 e = normalize(lerp(eFallback, eNorm, w));
    float3 n = cross(e, up);
    return e * cos(_CosmiWind.w) + n * sin(_CosmiWind.w);
}

float CosmiCrownSway(float along, float across)
{
    return sin(_Time.y * 1.15 + along * 0.18 + across * 0.11);
}

// V21: Planet-anchored gust front shared by ToonScenery and ToonGrass so canopies and meadows sway in lockstep.
float CosmiWindGust(float3 rootWS, float3 up, float3 baseWind)
{
    float3 rel = rootWS - _CosmiPlanet.xyz;
    float along = dot(rel, baseWind);
    float across = dot(rel, cross(up, baseWind));
    float wave = max(_CosmiWind.z, 1.0);
    // The gust field only varies along two axes. Match the variance of the former two averaged slices.
    float2 p = float2(along / wave - (_CosmiSkyMotion.w > 0.0 ? _CosmiSkyMotion.y : _Time.y * _CosmiWind.y), across / (wave * 1.7));
    float3 cell = float3(floor(p), 0.0);
    float2 f = smoothstep(0.0, 1.0, frac(p));
    float a = lerp(CosmiHash(cell), CosmiHash(cell + float3(1, 0, 0)), f.x);
    float b = lerp(CosmiHash(cell + float3(0, 1, 0)), CosmiHash(cell + float3(1, 1, 0)), f.x);
    float gust = 0.5 + (lerp(a, b, f.y) - 0.5) * 0.7071;
    return smoothstep(0.35, 0.80, gust);
}

// V26: Maximum scorch-zone mask at a world position (0 outside all live scars, 1 inside a burnt core).
float CosmiScorchMask(float3 positionWS)
{
    if (_CosmiScorchCount < 0.5)
    {
        return 0.0;
    }

    int count = min((int)_CosmiScorchCount, COSMI_MAX_SCORCH);
    float mask = 0.0;
    [loop] for (int i = 0; i < count; i++)
    {
        float r = _CosmiScorch[i].w;
        if (r <= 0.001) continue;
        float d = distance(positionWS, _CosmiScorch[i].xyz);
        mask = max(mask, 1.0 - smoothstep(r * 0.55, r * 1.15, d));
    }
    return mask;
}

// Swirl of every vortex at `up`, a world tangent in peak units. Mirrors WorldGen.WindField.Swirl (Rankine core,
// ~1/r^0.55 outside, faded to the rim, spiralling inward), so the grass bends the way the rule layer blows.
float3 CosmiVortexFlow(float3 up)
{
    float3 sum = 0;
    int n = (int)_CosmiVortexCount;
    float rPlanetSq = _CosmiPlanet.w * _CosmiPlanet.w;
    [loop] for (int i = 0; i < COSMI_MAX_VORTICES; i++)
    {
        if (i >= n) break;
        float3 off = up - _CosmiVortexA[i].xyz;
        float outer = _CosmiVortexB[i].x;
        float rSq = dot(off, off) * rPlanetSq;
        if (rSq >= outer * outer || rSq < 1e-6) continue;
        float r = sqrt(rSq);
        float3 radial = off - up * dot(off, up);
        float3 er = radial / max(length(radial), 1e-6);
        float core = _CosmiVortexA[i].w;
        float speed = r < core ? r / core : pow(core / r, 0.55);
        speed *= 1.0 - smoothstep(0.6 * outer, outer, r);
        float peak = _CosmiVortexB[i].y;
        // cross(v, up) turns a tangent from east toward north (cross(North, East) == Up), as in WindField.
        float3 et = cross(er, up) * (peak >= 0.0 ? 1.0 : -1.0);
        float inflow = _CosmiVortexB[i].z;
        sum += (et * cos(inflow) - er * sin(inflow)) * speed * abs(peak);
    }
    return sum;
}

// Local wind direction at `up` using a precomputed prevailing direction `base`.
float3 CosmiWindAt(float3 up, float3 base, out float boost)
{
    if (_CosmiVortexCount < 0.5 || _CosmiPlanet.w <= 0.0)
    {
        boost = 0.0;
        return base;
    }

    float3 v = CosmiVortexFlow(up);
    boost = length(v);
    float3 w = base + v * 2.5;
    float l = length(w);
    return l > 1e-4 ? w / l : base;
}

// Local wind direction at `up` and how much the vortices add to its strength (`boost`, peak units ≥ 0).
float3 CosmiWindAt(float3 up, out float boost)
{
    return CosmiWindAt(up, CosmiWindDir(up), boost);
}

// Spiral cloud bands of the cyclones in view: arms wound logarithmically round a clear eye, densest at the eye wall.
// AtmosphereDriver.SetVortices packs cyclones first, so loop ends at the first non-cyclone.
float CosmiCycloneCloud(float3 up)
{
    float best = 0.0;
    int n = (int)_CosmiVortexCount;
    float rPlanetSq = _CosmiPlanet.w * _CosmiPlanet.w;
    [loop] for (int i = 0; i < COSMI_MAX_VORTICES; i++)
    {
        if (i >= n || _CosmiVortexB[i].w < 2.5) break;
        float3 c = _CosmiVortexA[i].xyz;
        float3 off = up - c;
        float outer = _CosmiVortexB[i].x;
        float rSq = dot(off, off) * rPlanetSq;
        if (rSq >= outer * outer) continue;
        float r = sqrt(rSq);
        float core = _CosmiVortexA[i].w;
        float3 e1 = cross(c, _CosmiPoleAxis.xyz);
        e1 = dot(e1, e1) > 1e-4 ? normalize(e1) : float3(1, 0, 0);
        float3 e2 = cross(e1, c);
        float spin = _CosmiVortexB[i].y >= 0.0 ? 1.0 : -1.0;
        float theta = atan2(dot(off, e2), dot(off, e1));
        // Arms trail the spin and wind outward; they rotate with time.
        float arm = cos(2.0 * (theta - spin * (2.2 * log(max(r, core) / core) - _Time.y * 0.05)));
        float arms = smoothstep(-0.1, 0.7, arm) * (1.0 - smoothstep(0.55 * outer, outer, r));
        float wall = exp(-pow((r - core * 1.3) / (core * 0.6), 2.0));
        float eye = smoothstep(core * 0.5, core * 0.95, r);
        best = max(best, saturate(max(arms * 0.85, wall)) * eye * abs(_CosmiVortexB[i].y));
    }
    return best;
}

float3 CosmiCloudDrift()
{
    return _CosmiPoleAxis.yzx * (_CosmiSkyMotion.w > 0.0 ? _CosmiSkyMotion.x : _Time.y * _CosmiCloud.z);
}

// Cloud density 0..1 above the surface point in direction `up`. One field feeds both the sky's clouds and the
// shadows they drop, so a shadow on the ground always has a cloud above it.
float CosmiCloudDensity(float3 up)
{
    float cell = max(_CosmiCloud.w, 1.0);
    float3 p = up * (_CosmiPlanet.w / cell) + CosmiCloudDrift();
    float edge = 1.0 - _CosmiCloud.x;
    // The fine octave adds [0, 0.35]. Once opaque, neither it nor a cyclone can increase density.
    float n = CosmiNoise(p) * 0.65;
    UNITY_BRANCH if (n < edge + 0.08)
        n += CosmiNoise(p * 2.13 + 17.0) * 0.35;
    float d = smoothstep(edge - 0.08, edge + 0.08, n);
    return (_CosmiVortexCount > 0.5 && _CosmiVortexB[0].w >= 2.5)
        ? max(d, CosmiCycloneCloud(up) * smoothstep(0.3, 0.6, n + 0.25))
        : d;
}

// Intersect the same spherical cloud base from the eye, a puddle or a sunlit slope.
float3 CosmiCloudHit(float3 origin, float3 ray)
{
    float3 radial = origin - _CosmiPlanet.xyz;
    float shell = _CosmiPlanet.w + max(_CosmiCloud.w, 1.0) * 0.6;
    float along = dot(radial, ray);
    float gap = max(0.0, shell * shell - dot(radial, radial));
    return origin + ray * (sqrt(along * along + gap) - along);
}

// Sunlight left after drifting cloud shadow, 1 = clear. 1 everywhere when no planet is driven.
float CosmiCloudLight(float3 positionWS)
{
    if (_CosmiPlanet.w <= 0.0 || _CosmiCloud.y <= 0.0)
    {
        return 1.0;
    }

    float3 sun = _CosmiSunDir.xyz;
    float3 hit = CosmiCloudHit(positionWS, sun);
    float belowDeck = saturate((_CosmiPlanet.w + max(_CosmiCloud.w, 1.0) * 0.6
                              - length(positionWS - _CosmiPlanet.xyz)) * 0.25);
    return 1.0 - CosmiCloudDensity(CosmiUp(hit)) * _CosmiCloud.y * belowDeck;
}

// Local forest-floor tangent map shared by terrain, grass, scenery props, and volumetric mist.
// R = contact occlusion (roots/rocks), G = canopy drip-line mask.
TEXTURE2D(_CosmiForestFloor);
SAMPLER(sampler_CosmiForestFloor);
float4 _CosmiFloorOrigin; // xyz = tangent map centre, w = 1 + season, 0 when disabled
float4 _CosmiFloorEast, _CosmiFloorNorth, _CosmiFloorFocus;

float CosmiLitterFade(float distanceM)
{
    return 1.0 - smoothstep(10.0, 18.0, distanceM);
}

half2 CosmiFloorMask(float3 ws)
{
    float3 delta = ws - _CosmiFloorOrigin.xyz;
    float3 offset = ws - _CosmiFloorFocus.xyz;
    float d2 = dot(offset, offset);
    if (_CosmiFloorOrigin.w < 0.5 || d2 >= 576.0) return 0;
    float2 uv = float2(dot(delta, _CosmiFloorEast.xyz), dot(delta, _CosmiFloorNorth.xyz)) + 0.5;
    return SAMPLE_TEXTURE2D_LOD(_CosmiForestFloor, sampler_CosmiForestFloor, uv, 0).rg
        * (1.0 - smoothstep(256.0, 576.0, d2));
}

// V16: Fuse contact occlusion with URP main-light shadows so roots/rocks stay grounded without shadow-bias leaks
// or double-crushing already shadowed litter/moss to black.
half3 CosmiFloorShadowBlend(half3 albedo, half2 floorMask, inout float shadowAtten)
{
    if (floorMask.x <= 0.001 && floorMask.y <= 0.001) return albedo;
    float lit = shadowAtten;
    // Seal direct-light bias leaks tight against roots/rocks without crushing ambient detail.
    shadowAtten *= 1.0 - floorMask.x * 0.56;
    half contactAo = 1.0 - floorMask.x * lerp(0.22, 0.36, lit);
    half canopy = smoothstep(0.04, 0.85, floorMask.y);
    half3 canopyTint = lerp(half3(1.0, 1.0, 1.0), half3(0.63, 0.78, 0.94), canopy * lerp(0.48, 0.88, lit));
    return albedo * contactAo * canopyTint;
}

// V17: Planet-anchored, wind-synced dappled sunlight through tree canopies.
// Gated on active floor map, canopy mask, sun elevation, and clear clouds so treeless/overcast/night/indoor stay clean.
float CosmiCanopyDapple(float3 positionWS, float3 up, float3 sunDir, half2 floorMask, float cloudLight, float shadowAtten)
{
    if (_CosmiFloorOrigin.w < 0.5 || floorMask.y < 0.08 || _CosmiSunDisc.a < 0.05 || shadowAtten <= 0.0) return 0.0;
    float sunGate = smoothstep(0.08, 0.28, dot(up, sunDir));
    float cloudGate = smoothstep(0.52, 0.88, cloudLight);
    if (sunGate * cloudGate <= 0.001) return 0.0;

    // Project along sunDir onto a virtual canopy plane anchored to the planet centre (zero camera dependence).
    float3 rel = positionWS - _CosmiPlanet.xyz;
    float3 proj = rel + sunDir * (4.5 / max(dot(up, sunDir), 0.25));
    float3 windDir = CosmiWindDir(up);
    // Inverse displacement makes openings follow the crown, with no scrolling in still air.
    float sway = CosmiCrownSway(dot(rel, windDir), dot(rel, cross(up, windDir)));
    float3 q = proj - windDir * (sway * 0.38 * _CosmiWind.x);

    float n1 = CosmiNoise(q * 0.95);
    float n2 = CosmiNoise(q * 2.15 + float3(11.3, 4.7, -8.1));
    // Broad openings carry smaller, sharper pools of direct sun. Keep the penumbra cool.
    float opening = smoothstep(0.29, 0.70, n1);
    float spots = opening * smoothstep(0.34, 0.64, n2 + (opening - 0.5) * 0.30);
    float canopyGate = smoothstep(0.10, 0.45, floorMask.y) * (1.0 - floorMask.x * 0.75);
    // Narrow the pools of light under the summer canopy, keeping grass and soil in sync.
    float density = _CosmiVerdant * dot(_CosmiSeason, float4(0.54, 1.0, 0.42, 0.0));
    spots += density * (smoothstep(0.28, 0.78, spots) * 1.14 - spots - 0.13 * (1.0 - opening));
    return (spots - 0.24 * (1.0 - opening)) * canopyGate * sunGate * cloudGate * shadowAtten;
}

half3 CosmiCanopyLight(half3 lit, half3 albedo, half3 lightColor, float dapple)
{
    half3 shade = lit * half3(1.0, 0.80, 0.42) * min(dapple, 0.0);
    half headroom = saturate(1.15 - max(lit.r, max(lit.g, lit.b)));
    half3 sun = albedo * lightColor * half3(1.18, 1.04, 0.65) * (max(dapple, 0.0) * headroom);
    return lit + shade + sun;
}

// Cel ramp with a soft edge: `bands` flat steps (vision.md: 2–3 階柔和明暗) joined by a narrow smoothstep instead
// of a hard floor(), which aliased into crawling stair-steps on low-poly terrain.
float CosmiRamp(float light, float bands)
{
    float edge = _CosmiStyle.x > 0.0 ? _CosmiStyle.x : 0.14;
    float y = saturate(light) * bands + 0.5;
    return saturate((floor(y) + smoothstep(1.0 - edge, 1.0, frac(y))) / bands);
}

half3 CosmiSaturate(half3 c, float k)
{
    half l = dot(c, half3(0.299, 0.587, 0.114));
    return max(l + (c - l) * k, 0.0);
}

// P1-20 cel model shared by every lit scenery shader (and the grass, which has no normal of its own: pass up as n).
// Cost is a handful of ALU on top of the original ramp; no texture, no pass. With _CosmiStyle zero it reduces to the
// original `albedo * lerp(shade, light, ramp) + albedo * ambient * 0.25`.
half3 CosmiCel(half3 albedo, float3 normalWS, float3 up, float lambert, float cloudLight, float bands, half3 shadowTint, half3 lightColor,
    half3 ambient)
{
    // Quantise the face, then attenuate direct sun continuously across the cloud penumbra.
    float ramp = CosmiRamp(lambert, bands) * cloudLight;
    half3 shade = lerp(shadowTint * 0.6, shadowTint * 0.8 + _CosmiSkyZenith.rgb * 0.08, _CosmiSkyHorizon.a);
    // Anime shadows are a colour, not a darker grey: take the sky's hue at the shade's own brightness.
    half3 sky = _CosmiSkyZenith.rgb + 1e-3;
    half3 skyHue = sky / max(max(sky.r, sky.g), sky.b);
    shade = lerp(shade, dot(shade, half3(0.333, 0.333, 0.334)) * skyHue * 1.15, _CosmiStyle.y * _CosmiSkyHorizon.a);
    half3 shadowAlbedo = CosmiSaturate(albedo, 1.0 + 0.35 * _CosmiStyle.w);
    half3 c = lerp(shadowAlbedo * shade, albedo * lightColor, ramp) + albedo * ambient * 0.25;
    // Warm, saturated line where the first band turns off (the 'skin terminator' of cel painting); daylight only.
    float t = saturate(1.0 - abs(lambert * bands - 0.5) * 4.0) * cloudLight;
    c += CosmiSaturate(albedo, 1.6) * lightColor * half3(1.0, 0.55, 0.35) * (t * 0.22 * _CosmiStyle.z * _CosmiSunColor.a);
    // Two-tone fill: sky colour from above, a warm ground bounce from below, instead of one flat ambient.
    float h = dot(normalWS, up) * 0.5 + 0.5;
    half3 hemi = lerp(_CosmiSkyHorizon.rgb * half3(0.75, 0.62, 0.5), _CosmiSkyZenith.rgb, h);
    // A low sun leaves the zenith dark. Carry a little horizon colour onto upward-facing planes.
    hemi += _CosmiSkyHorizon.rgb * (0.38 * h * h * (1.0 - saturate(_CosmiSunDisc.a * 1.4)));
    c += albedo * hemi * (0.18 * _CosmiStyleB.x * _CosmiSkyHorizon.a);
    return c;
}

// Rim gain for the sky-coloured silhouette edge the props and creatures draw themselves.
float CosmiRimGain() { return 1.0 + _CosmiStyleB.y; }

// Caustics: sunlight focused by the swells into a crawling net of bright lines on anything under the sea (planet-
// world.md 潛水視覺). Two drifting noise fields crossing each other: their level set is a thin, cell-like web, and
// the hard smoothstep keeps it cel-shaded. Fades with depth as the focus spreads, and only on faces open to the sky.
float CosmiCaustics(float3 positionWS, float3 normalWS)
{
    if (_CosmiUnderwater.z <= 0.0)
    {
        return 0.0;
    }

    float3 rel = positionWS - _CosmiPlanet.xyz;
    float r = length(rel);
    float altitude = r - _CosmiUnderwater.z;
    if (altitude > 0.05)
    {
        return 0.0;
    }

    float3 up = rel / max(r, 1e-4);
    float t = _Time.y;
    // P1-13: the web rides the wind sea. It drifts down the longest swell by the CPU's foam drift (continuous through
    // a wind shift, so it never jumps), and a rough sea scatters the focus into wider, fainter lines. With no sea
    // driven (direction and wind 0) this is the P3-23 web unchanged.
    float rough = saturate(_CosmiSea.x);
    float3 q = positionWS * 0.7 - _CosmiWaveDir[0].xyz * (_CosmiWaveAnchor.w * 0.7);
    float a = CosmiNoise(q + float3(t * 0.35, 0.0, t * 0.27));
    float b = CosmiNoise(q * 1.31 + float3(5.0, -t * 0.3, t * 0.21));
    float web = smoothstep(0.88 - 0.08 * rough, 0.94, 1.0 - abs(a - b) * 3.0) * (1.0 - 0.45 * rough);
    float reach = exp(min(altitude, 0.0) * 0.09) * smoothstep(0.05, -0.15, altitude);
    return web * reach * saturate(dot(normalWS, up) + 0.2) * _CosmiSunColor.a;
}

// Diffuse cel lighting using a caller-supplied cloudLight factor (avoids recomputing CosmiCloudLight elsewhere).
half3 CosmiToonLit(half3 albedo, float3 normalWS, float3 positionWS, half3 lightColor, float3 lightDir, float shadow,
    float cloudLight, half3 shadowTint, float bands, half3 ambient)
{
    // Keep moving shadow-map penumbrae out of the cel thresholds, like cloud shadows.
    float lambert = saturate(dot(normalWS, lightDir));
    float3 up = _CosmiPlanet.w > 0.0 ? CosmiUp(positionWS) : normalWS;
    return CosmiCel(albedo, normalWS, up, lambert, cloudLight * shadow, bands, shadowTint, lightColor, ambient)
        + lightColor * (CosmiCaustics(positionWS, normalWS) * 0.55 * shadow * cloudLight); // focused sun only: none under cloud shadow
}

// Diffuse cel lighting. `shadowTint` is the colour of unlit surfaces; it is pulled toward the zenith colour so
// shadows pick up the sky (the cool-shadow / warm-light split that makes outdoor toon scenes read as sunlit).
half3 CosmiToon(half3 albedo, float3 normalWS, float3 positionWS, half3 lightColor, float3 lightDir, float shadow,
    half3 shadowTint, float bands, half3 ambient)
{
    return CosmiToonLit(albedo, normalWS, positionWS, lightColor, lightDir, shadow,
        CosmiCloudLight(positionWS), shadowTint, bands, ambient);
}

#if defined(UNIVERSAL_LIGHTING_INCLUDED)
// Point lights (interior dungeon lamps, combat-feel.md#地城氛圍) in two hard bands, so a lamp reads as a cel-shaded pool
// instead of a smooth gradient. Foliage wraps local light around thin blades. The caller's pass
// must declare `_ADDITIONAL_LIGHTS` and `_CLUSTER_LIGHT_LOOP` (Forward / Forward+); without them this returns 0.
half3 CosmiPointLights(half3 albedo, float3 normalWS, float3 positionWS, float4 positionCS, half foliage = 0)
{
    half3 sum = 0;
#if defined(_ADDITIONAL_LIGHTS)
    // LIGHT_LOOP_BEGIN reads a local named `inputData` in Forward+.
    InputData inputData = (InputData)0;
    inputData.positionWS = positionWS;
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(positionCS);
    uint lightCount = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(lightCount)
        Light lamp = GetAdditionalLight(lightIndex, positionWS);
        // Facing matters: a pool that ignored the normal read as a glowing bubble hanging round the lamp.
        half reach = lamp.distanceAttenuation * saturate(dot(normalWS, lamp.direction));
        half band = step(0.03, reach) * 0.35 + step(0.18, reach) * 0.45;
        half wrap = 0.48 + 0.52 * saturate(dot(normalWS, lamp.direction));
        half soft = smoothstep(0.0, 0.26, lamp.distanceAttenuation) * wrap;
        sum += albedo * lamp.color * lerp(band, soft, foliage);
    LIGHT_LOOP_END
#endif
    return sum;
}
#endif

// Grass streams around the player. A trailing camera can still see roots leaving that disc.
float CosmiGrassRange(float3 root)
{
    float3 eye = root - _WorldSpaceCameraPos;
    float3 focus = root - _CosmiPlayer.xyz;
    return sqrt(max(dot(eye, eye), _CosmiPlayer.w > 0.0 ? dot(focus, focus) : 0.0));
}

// Fog colour seen along `viewDir` (camera → point): the horizon colour, warmed toward the sun. The sky dome uses
// the same function at the horizon, so distant terrain dissolves into the sky with no seam.
half3 CosmiFogColor(float3 viewDir, half3 fogColor, float3 sunDir)
{
    float daylight = saturate(_CosmiSunDisc.a * 1.4);
    float toSun = pow(saturate(dot(viewDir, sunDir)), 6.0);
    // Keep sky chromaticity deep at night instead of lightening fog toward neutral grey.
    half3 baseFog = lerp(CosmiSaturate(fogColor, 1.15), fogColor, daylight);
    return lerp(baseFog, baseFog * 0.6 + _CosmiSunColor.rgb * 0.5, toSun * 0.3 * _CosmiSkyHorizon.a * daylight);
}

#include "CosmiVolumetric.hlsl"

// Share shafts and drifting snow banks across sky and scenery, outside the combat space.
half3 CosmiPrecipitation(half3 color, float3 ray, float dist)
{
    float rain = smoothstep(0.24, 0.92, _CosmiWeatherActive.x);
    float snow = smoothstep(0.08, 0.95, _CosmiWeatherActive.y);
    if (rain + snow <= 0.0 || _CosmiPlanet.w <= 0.0 || _CosmiUnderwater.x > 0.0 || dist <= 16.0)
        return color;

    float3 up = CosmiUp(_WorldSpaceCameraPos);
    float elevation = dot(ray, up);
    float cell = max(32.0, _CosmiCloud.w);
    UNITY_BRANCH if (snow > 0.0 && elevation < 0.72)
    {
        // Compress vertically so wind carries long, low folds across the skyline.
        float3 bank = (_WorldSpaceCameraPos - _CosmiPlanet.xyz) / cell + ray;
        bank += up * (elevation * 2.4 + _Time.y * 0.035) + CosmiCloudDrift();
        bank -= CosmiWindDir(up) * (0.18 * sin(_Time.y * 0.45 + elevation * 6.0) * saturate(_CosmiWind.x));
        float folds = CosmiNoise(bank * 3.2);
        float wisp = CosmiNoise(bank * 8.0 + up * (folds + _Time.y * 0.13));
        float depth = smoothstep(16.0, cell * 0.85, dist) * (1.0 - smoothstep(0.06, 0.72, abs(elevation)));
        half3 ice = lerp(_CosmiSkyZenith.rgb, _CosmiSkyHorizon.rgb, 0.46) * half3(0.72, 0.89, 1.12);
        color = lerp(color, ice + _CosmiSunDisc.rgb * (0.09 * wisp),
            snow * depth * (0.26 + 0.48 * smoothstep(0.29, 0.76, folds * 0.7 + wisp * 0.3)));
    }
    float veil = 0.0;
    UNITY_BRANCH if (rain > 0.0 && dist > 24.0)
    {
        // Above the curtain or outside the shaft the veil is exactly zero.
        UNITY_BRANCH if (elevation < 0.61)
        {
            float height = elevation * cell;
            float3 sampleWS = _WorldSpaceCameraPos + (ray - elevation * up) * cell;
            // Trace the streak back upwind to its parent cloud.
            float3 wind = CosmiWindDir(up);
            sampleWS -= wind * (cell * 0.6 - height) * saturate(_CosmiWind.x * 0.36);
            float3 p = CosmiUp(sampleWS) * (_CosmiPlanet.w / cell) + CosmiCloudDrift();
            float bank = CosmiNoise(p * 3.6);
            float shaft = smoothstep(0.36, 0.64, bank);
            UNITY_BRANCH if (shaft > 0.0)
            {
                float threads = CosmiNoise(p * 41.0 + up * (height * 0.05 + _Time.y * 1.2));
                // Low scud breaks up the foot of each shaft without moving its cloud anchor.
                float scud = CosmiNoise(p * 9.0 + up * (elevation * 7.0 + _Time.y * 0.21) + bank);
                float curtain = smoothstep(0.26, 0.68, scud * 0.62 + bank * 0.38);
                // Leave gaps between squalls and preserve the ridge behind the densest streaks.
                veil = rain * shaft * (0.10 + 0.36 * curtain + 0.22 * threads) * smoothstep(24.0, cell, dist)
                    * (1.0 - smoothstep(0.16 + 0.18 * scud, 0.61, elevation));
            }
        }
    }
    return lerp(color, _CosmiSkyHorizon.rgb * half3(0.31, 0.43, 0.63), veil);
}

// Aerial perspective, the height fog (P1-14) and then the scene's linear fog. The exponential term tints with a near
// clarity ramp so foreground characters and markers stay crisp, and attenuates wash at night to avoid muddy grey silhouettes.
half3 CosmiAtmosphere(half3 color, float3 positionWS, float fogFactor, float3 sunDir)
{
    float3 toPoint = positionWS - _WorldSpaceCameraPos;
    float dist = length(toPoint);
    float3 viewDir = toPoint / max(dist, 1e-4);
    half3 fogColor = CosmiFogColor(viewDir, unity_FogColor.rgb, sunDir);
    // Dense, untinted mist takes cool skylight, including on the unlit coast.
    float mistWeight = smoothstep(0.012, 0.045, _CosmiVolFog.x) * (1.0 - _CosmiVolTint.a);
    fogColor = lerp(fogColor, _CosmiSkyHorizon.rgb * half3(0.52, 0.63, 0.86), mistWeight * 0.68);
    float nearClear = smoothstep(6.0, 28.0, dist);
    float dayVis = lerp(0.32, 1.0, saturate(_CosmiSunDisc.a * 1.4));
    float haze = (1.0 - exp(-dist * 0.0028)) * 0.28 * _CosmiSkyHorizon.a * nearClear * dayVis;
    // Separate low valleys sooner than summits. Squared radial distances avoid a second length
    // and keep terrain, tree silhouettes and water on the same curve across the near/far swap.
    float3 radial = positionWS - _CosmiPlanet.xyz;
    float radius = _CosmiPlanet.w;
    float lowland = 1.0 - smoothstep(0.0, 64.0 * radius + 1024.0, dot(radial, radial) - radius * radius);
    // Hold contrast on the middle slope. A shallow, sun-facing pearl bank separates
    // the river bed from the cooler air above it, then dissolves into horizon fog.
    float basin = lowland * lowland;
    float bank = smoothstep(66.0, 154.0, dist) * basin * basin;
    float farAir = smoothstep(148.0, 276.0, dist);
    float visibility = step(1.0, radius) * (1.0 - _CosmiUnderwater.x) * dayVis * _CosmiSkyHorizon.a;
    // Dry winter air opens up the ridge above the mist. Keep weather extinction,
    // night and submerged views independent of the seasonal palette.
    float clearDay = saturate(_CosmiSunDisc.a) * visibility
                   * (1.0 - saturate(_CosmiVolTint.a + dot(_CosmiWeatherActive.xyz, float3(1, 1, 1))));
    float winter = _CosmiSeason.w * clearDay;
    float depth = (0.24 * bank + farAir * (0.15 + 0.12 * basin)) * visibility;
    depth *= 1.0 - winter * (0.72 - 0.50 * basin);
    // Hold the middle treeline in front of the last ridge. Retain the valley bank
    // and the winter ramp, which already clears the middle distance.
    float middle = smoothstep(38.0, 94.0, dist) * (1.0 - farAir) * (1.0 - _CosmiSeason.w);
    depth *= 1.0 - 0.58 * middle * (1.0 - 0.65 * basin);
    float sunward = saturate(0.5 + 0.5 * dot(viewDir, sunDir));
    half3 mist = lerp(fogColor, _CosmiSunColor.rgb, 0.48 * bank * sunward * saturate(_CosmiSunDisc.a));
    color = lerp(color, mist, depth);
    UNITY_BRANCH if (_CosmiAfterRain > 0.01 && lowland > 0.0 && dist > 6.0 && _CosmiUnderwater.x <= 0.0)
    {
        float3 wind = CosmiCloudDrift() * 1.8;
        float bank = CosmiNoise(radial * 0.075 + wind);
        float height = (dot(radial, radial) - radius * radius) / max(2.0 * radius, 1.0);
        float veil = 1.0 - smoothstep(1.0, 10.0, height - bank * 7.0);
        float vapor = veil * smoothstep(0.22, 0.76, bank) * nearClear * _CosmiAfterRain;
        haze += (1.0 - haze) * vapor * 0.42 * dayVis;
    }
    color = lerp(color, fogColor, haze);
    color = CosmiVolFogApply(color, positionWS, viewDir, fogColor, sunDir);
#if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)
    float transmission = ComputeFogIntensity(fogFactor);
#if defined(FOG_LINEAR)
    // Bow the middle of the linear ramp without moving either visibility limit.
    transmission += transmission * (1.0 - transmission) * winter * (0.88 - 0.48 * basin);
    // Open a clear sightline to the wooded shoulder while leaving low river mist and the last ridge intact.
    float shoulder = middle * (1.0 - 0.54 * basin);
    transmission += transmission * (1.0 - transmission) * shoulder * clearDay * 0.98;
    transmission += transmission * (1.0 - transmission) * mistWeight * 0.82;
    // In dense weather cool the nearest fog bank, grading back to the sky over the next ridge.
    // Keep the visibility cutoff intact, including for objects fully lost in dust.
    float bankShade = smoothstep(0.008, 0.024, _CosmiVolFog.x) * (1.0 - _CosmiUnderwater.x)
                    * (1.0 - smoothstep(12.0, 86.0, dist));
    fogColor *= 1.0 - half3(0.25, 0.19, 0.11) * bankShade;
#endif
    color = lerp(fogColor, color, transmission);
#endif
    return CosmiPrecipitation(color, viewDir, dist);
}

#endif
