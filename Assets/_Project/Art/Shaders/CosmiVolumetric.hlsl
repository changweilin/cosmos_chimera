// P1-14 volumetric fog (vision.md#美術投資 第 4 項): a medium whose density falls off with altitude above the planet,
// so valleys fill and ridges stand clear of it. Included by CosmiAtmosphere.hlsl (needs _CosmiPlanet, _CosmiSunColor)
// and by the light-shaft pass (Bootstrap/Resources/VolumetricShafts.shader), so the fog the scenery fades into and
// the fog the shafts light up are the same medium.
#ifndef COSMI_VOLUMETRIC_INCLUDED
#define COSMI_VOLUMETRIC_INCLUDED

// Written by VolumetricAtmosphere (via AtmosphereDriver). All zero when undriven: no height fog, no shafts.
float4 _CosmiVolFog;    // x = extinction at altitude 0 (1/m), y = scale height (m), z = analytic sun-glow weight
                        // (1 while the shaft pass is off, 0 while it draws the sun's in-scatter), w = phase anisotropy g
float4 _CosmiVolTint;   // rgb = lit colour of the medium (already scaled by the sky's brightness), a = its weight over the fog colour
float4 _CosmiVolShaft;  // x = shaft strength, y = march distance (m), z = steps, w = toon bands (0 = soft)

// Henyey–Greenstein, scaled ×4π so an isotropic medium gives 1: the strengths stay readable as "times the ambient".
float CosmiPhase(float cosTheta, float g)
{
    float g2 = g * g;
    return (1.0 - g2) / pow(max(1.0 + g2 - 2.0 * g * cosTheta, 1e-4), 1.5);
}

float CosmiVolAltitude(float3 p)
{
    return length(p - _CosmiPlanet.xyz) - _CosmiPlanet.w;
}

// Optical depth of one straight piece whose altitude runs linearly from h0 to h1, without the σ0 factor:
// ∫ exp(−h(t)/H) dt in closed form. Below sea level the medium does not thicken further (clamped at 0).
float CosmiVolSegment(float h0, float h1, float len, float scaleH)
{
    float a = max(h0, 0.0);
    float b = max(h1, 0.0);
    float ea = exp(-a / scaleH);
    float eb = exp(-b / scaleH);
    float d = b - a;
    return abs(d) < 1e-3 ? len * 0.5 * (ea + eb) : len * scaleH * (ea - eb) / d;
}

// Optical depth from a to b. Split at the midpoint: on a sphere a long chord sags toward the ground between its
// ends, which a single linear-altitude piece would miss (at 150 m on R=320 the middle sits ~9 m lower).
float CosmiVolOpticalDepth(float3 a, float3 b)
{
    float3 m = (a + b) * 0.5;
    float halfLen = length(b - a) * 0.5;
    float scaleH = max(_CosmiVolFog.y, 0.5);
    float hm = CosmiVolAltitude(m);
    return _CosmiVolFog.x * (CosmiVolSegment(CosmiVolAltitude(a), hm, halfLen, scaleH)
        + CosmiVolSegment(hm, CosmiVolAltitude(b), halfLen, scaleH));
}

// Extinction (1/m) at a point: what the shaft pass integrates step by step.
float CosmiVolDensity(float3 p)
{
    return _CosmiVolFog.x * exp(-max(CosmiVolAltitude(p), 0.0) / max(_CosmiVolFog.y, 0.5));
}

// Height fog over a lit surface colour. `fogColor` is the aerial-perspective colour toward this pixel; the medium
// takes its own tint over it (sand, ash, spores) and, while the shaft pass is off, an unshadowed forward glow
// toward the sun stands in for the shafts (the Deck "Off" tier still reads dawn mist as backlit).
half3 CosmiVolFogApply(half3 color, float3 positionWS, float3 viewDir, half3 fogColor, float3 sunDir)
{
    if (_CosmiVolFog.x <= 0.0 || _CosmiPlanet.w <= 0.0)
    {
        return color;
    }

    float dist = length(positionWS - _WorldSpaceCameraPos);
    float heavy = saturate((_CosmiVolFog.x - 0.004) / 0.025);
    // V18: Near-field clarity ramp keeps foreground trunks and characters crisp against mid/far misty layers.
    float nearFade = smoothstep(lerp(4.0, 1.5, heavy), lerp(20.0, 9.0, heavy), dist);
    float transmittance = exp(-CosmiVolOpticalDepth(_WorldSpaceCameraPos, positionWS) * nearFade);
    half3 medium = lerp(fogColor, _CosmiVolTint.rgb, _CosmiVolTint.a);
    // Gate analytic sun-glow by daylight so night shadows stay clean and deep.
    float glow = CosmiPhase(dot(viewDir, sunDir), _CosmiVolFog.w) * 0.12;
    medium += _CosmiSunColor.rgb * (glow / (1.0 + heavy * glow * 6.0) * _CosmiVolFog.z * saturate(_CosmiSunColor.a));
    return lerp(medium, color, transmittance);
}

#endif
