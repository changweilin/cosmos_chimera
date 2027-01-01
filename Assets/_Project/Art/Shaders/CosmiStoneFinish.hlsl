#ifndef COSMI_STONEFINISH_INCLUDED
#define COSMI_STONEFINISH_INCLUDED

// Large overhangs use the two existing brush octaves as grain and weathering.
// Anchor beds in local metres so the seams continue around chipped corners.
float ShelfFinish(inout half3 color, float3 p, float patch, float grain, float shelf, float concavity)
{
    float runoff = patch + (grain - 0.5) * 0.16;
    float phase = p.y * 2.7 + p.x * 0.19 - p.z * 0.12 + runoff * 0.78;
    float detail = 1.0 - smoothstep(0.055, 0.34, fwidth(phase));
    float seam = frac(phase) - 0.5;
    float split = 1.0 - smoothstep(0.015, 0.105, abs(seam));
    float lip = 1.0 - smoothstep(0.02, 0.09, abs(seam - 0.135));
    float wall = (1.0 - shelf) * smoothstep(0.35, 0.63, patch + (grain - 0.5) * 0.22);
    float pores = 1.0 - smoothstep(0.09, 0.27, grain);
    float stain = (1.0 - shelf) * (1.0 - smoothstep(0.22, 0.50, runoff));
    float recess = detail * (wall * split + pores * 0.32 + stain * 0.48);
    half3 fleck = half3(0.17, 0.13, 0.08) * smoothstep(0.72, 0.88, grain);
    color *= 1.0 + detail * (fleck + wall * lip * 0.18) - recess * half3(0.45, 0.41, 0.32);
    // The mesh bakes its darkest vertices into the recessed band under each lip.
    color *= 1.0 - smoothstep(0.08, 0.26, concavity) * half3(0.23, 0.18, 0.10);
    return recess;
}

float ShelfContact(float3 positionWS, float patch)
{
    float fade = smoothstep(0.0, max(1.0, _GrassFade * 0.3), _GrassFade - CosmiGrassRange(positionWS));
    if (fade <= 0.0) return 0.0;
    float3 local = TransformWorldToObject(positionWS);
    float contact = 0.0;
    [unroll] for (int k = 0; k < 4; k++)
    {
        float3 delta = (local - _ShelfRoots[k].xyz) * float3(0.85, 2.4, 1.15);
        contact = max(contact, _ShelfRoots[k].w * saturate(1.0 - dot(delta, delta)));
    }
    return contact * contact * fade * (0.74 + 0.26 * patch);
}

// ScatterField.StoneFinish. Return recesses for the rain film, before snow and sand cover them.
float WeatherStone(inout half3 color, float3 p, float patch, float shelf)
{
    float3 frequency = float3(6, 1, 6); // limestone runoff
    if (_StoneFinish == 2) frequency = float3(4, 0.65, 4); // basalt joints
    if (_StoneFinish == 3) frequency = 15; // granite grains
    if (_StoneFinish == 4) frequency = float3(1.4, 12, 2); // slate cleavage
    if (_StoneFinish == 5) frequency = float3(0.7, 4, 0.7); // sandstone beds
    if (_StoneFinish == 6) frequency = float3(2, 3, 2); // marble veins
    if (_StoneFinish == 7) frequency = 8; // reef cavities
    if (_StoneFinish == 8) frequency = float3(0.75, 17, 5); // glacial scratches

    if (_StoneFinish == 4) p.y += p.x * 0.42 - p.z * 0.28;
    float3 q = p * frequency;
    float detail = 1.0 - smoothstep(0.14, 0.55, length(fwidth(q)));
    float grain = CosmiNoise(q + patch * 0.65);
    float seam = 1.0 - smoothstep(0.015, 0.072, abs(grain - 0.48));
    float pit = 1.0 - smoothstep(0.24, 0.39, grain);
    float recess = pit;
    half3 tint = 1.0;
    if (_StoneFinish <= 2)
    {
        float flank = 1.0 - shelf;
        recess = (_StoneFinish == 1 ? pit : seam) * flank;
        tint += (_StoneFinish == 1 ? half3(0.14,0.12,0.06) : half3(0.04,0.09,0.18))
            * smoothstep(0.55,0.72,grain) * flank;
    }
    else if (_StoneFinish == 3)
    {
        tint += half3(0.46,0.32,0.24) * smoothstep(0.61,0.73,grain);
    }
    else if (_StoneFinish <= 5)
    {
        float phase = q.y + grain * 0.38 + patch * 0.55;
        if (_StoneFinish == 4) phase += 0.25 * sin(q.y * 2.5);
        float bed = abs(frac(phase) - 0.5);
        recess = 1.0 - smoothstep(0.025,0.12,bed);
        tint += (_StoneFinish == 4 ? half3(0.10,0.19,0.25) : half3(0.25,0.08,-0.06))
            * smoothstep(0.16,0.34,bed);
    }
    else if (_StoneFinish == 6)
    {
        recess = 0;
        tint -= half3(0.38,0.30,0.23) * seam * smoothstep(0.28,0.64,patch);
    }
    else if (_StoneFinish == 7)
    {
        tint += half3(0.05,0.28,0.19) * smoothstep(0.49,0.68,grain);
    }
    else
    {
        recess = seam * shelf;
        tint += 0.22 * smoothstep(0.55,0.64,grain) * shelf;
    }
    color *= lerp(1.0, tint * (1.0 - 0.36 * recess), detail);
    return recess * detail;
}

#endif
