#ifndef COSMI_LANDFORMS_INCLUDED
#define COSMI_LANDFORMS_INCLUDED

// Keep the stamp's silhouettes at distance. Only the broken edges need sub-metre strokes.
// kind follows PlanetLook.SurfacePaint. The meadow and forest inherit the seasonal turf palette.
half3 CosmiSurfacePaint(half3 c, float kind, CosmiGround g, float3 n, float3 fine, float3 broad,
    float near, float snow, float grazing, float along, float river, float rib, float slip, out float rockFilm, out float reliefM)
{
    rockFilm = 0;
    reliefM = 0;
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
        // Hold the cool hollows together beyond the grass ring, even as fine marks disappear.
        float clearing = n.x * 0.73 + n.y * 0.27;
        float moss = smoothstep(0.35, 0.51, lerp(clearing, patch, near) + broad.b * 0.08 + fleck * 0.09);
        float leaves = near * smoothstep(0.31, 0.46, fine.r + fleck * 0.64) * (1.0 - sunlit * 0.75);
        half3 mulch = _Rock.rgb * half3(0.52, 0.32, 0.24);
        float opening = smoothstep(0.43, 0.62, clearing + broad.g * 0.055);
        paint *= CosmiTurfTint(2, lerp(opening, sunlit, near), 0);
        paint = lerp(mulch, paint, 0.53 + moss * 0.47);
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
        if (_OceanPlanet > 0.5)
        {
            // A dark peat cut below a broken, sunlit sedge lip. Follow the bank, not the waves.
            float margin = g.height - _SeaLevel + broad.g * 0.21 + fleck * 0.12;
            float cut = 1.0 - smoothstep(0.12, 0.62, margin);
            float sedge = (1.0 - smoothstep(0.06, 0.31, abs(margin - 0.52))) * settle;
            paint = lerp(paint, peat * half3(0.54, 0.78, 0.89), cut * 0.86);
            paint += half3(0.34, 0.39, 0.08) * sedge * saturate(sunlit + fine.g);
        }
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
        reliefM = face * (0.056 * lip - 0.09 * crack);
        float wind = saturate(_DuneWeather.x * 0.62 + _DuneWeather.y * 0.32 + _DuneWeather.z);
        float rain = saturate(_IceWeather.y + _SurfaceWeather.x);
        half3 meadow = c * lerp(half3(0.57, 0.81, 0.86), half3(1.42, 1.19, 0.68), sunlit);
        half3 crag = lerp(half3(0.067, 0.091, 0.158), half3(0.45, 0.36, 0.29), chine * 0.68 + sunlit * 0.32);
        damp = saturate((1.0 - chine) * 0.56 + crack * 0.74);
        paint = lerp(meadow, lerp(crag, c, 0.19), face) * (1.0 - crack * face * 0.42 - damp * rain * 0.31);
        paint += half3(0.59, 0.43, 0.24) * (lip * face * (0.5 + wind * 0.36) + fringe * (1.0 - face) * 0.58);
        if (_MetalPlanet > 0.5)
        {
            // Keep broad buttresses beyond the range of the filtered strata.
            float spur = smoothstep(0.26, 0.72, n.x + chine * 0.25 - 0.13);
            float ridge = smoothstep(0.14, 0.84, g.height / max(_Relief, 0.01));
            half3 planes = lerp(half3(0.38, 0.57, 0.86), half3(1.34, 1.12, 0.84), spur);
            paint *= lerp(half3(1, 1, 1), planes, 0.46 + face * 0.54);
            paint += half3(0.055, 0.104, 0.16) * ((1.0 - near) * (1.0 - ridge) + ridge * spur * 0.38);
            rockFilm = rain * face * near * (1.0 - crack) * saturate(0.18 + chine * 0.53 + lip * 0.44 + fleck * 0.38);
        }
        else paint += _Snow.rgb * rain * grazing * grazing * (lip + damp * 0.22);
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
        // Broad capstone breaks survive the distance fade of individual beds.
        float ledge = smoothstep(0.29, 0.63, wall) * (1.0 - wall) * heath;
        float runoff = wall * smoothstep(0.49, 0.66, n.y + broad.b * 0.18);
        damp = saturate(seam + (1.0 - heath) * 0.52 + runoff);
        paint = lerp(cap, lerp(rock, c, 0.22), wall);
        paint = lerp(paint, _Rock.rgb * half3(0.38, 0.55, 0.81), runoff * rain * 0.68);
        paint += half3(0.52, 0.41, 0.21) * ledge;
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
        reliefM = 0.024 * rim - 0.075 * joint;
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
        // Sulfur collects on broken ledges, leaving the cooled faces in shadow.
        float ledge = smoothstep(0.35, 0.61, n.z + broad.b * 0.17);
        paint *= 1.0 - half3(0.38, 0.27, 0.09) * (1.0 - scoria) * (1.0 - ledge);
        paint += half3(0.81, 0.55, 0.13) * sulfur * (lip * ledge + fringe * channel) * (1.0 - rain * 0.56);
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
        // Pick out tilted strata with a broken grazing edge. Sheltered cuts stay cool.
        float facing = dot(g.normal - g.up, _CosmiSunDir.xyz);
        float lip = smoothstep(-0.14, 0.12, facing + fleck * 0.09);
        float shelf = saturate(rock + beach * 0.55) * (1.0 - groove);
        paint *= lerp(half3(0.60, 0.71, 0.94), half3(1.12, 1.06, 1.0), lip);
        paint += edge * (shelf * grazing * grazing * (0.07 + 0.24 * lip) * (0.45 + exposed));
        paint += edge * ((rim + fringe) * (0.14 + 0.22 * rock) + damp * grazing * grazing * 0.31);
        if (day)
        {
            if (_RadiantPlanet > 0.5)
            {
                // Separate cool cuts from sun-facing ochre shelves before the salt crust settles.
                float ledge = smoothstep(0.09, 0.32, cut + broad.g * 0.08);
                float light = lerp(0.28, 1.0, lip) * lerp(ledge, 1.0, sunlit * 0.48);
                paint *= lerp(half3(0.42, 0.62, 0.82), half3(1.05, 0.94, 0.73), light);
                paint += edge * rim * lip * 0.31;
            }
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
        float crust = spray * damp * (rim + fringe);
        if (_OceanPlanet > 0.5)
        {
            // Leave a cool wet strip between the surf and the deposit at the high tide mark.
            float wet = 1.0 - smoothstep(0.35, 1.42, height);
            paint *= 1.0 - wet * half3(0.56, 0.48, 0.36);
            float lip = 1.0 - smoothstep(0.06, 0.33, abs(height - 1.42));
            crust = crust * 0.26 + spray * lip * saturate(0.48 + broad.g + fleck) * 0.42;
        }
        paint += _Snow.rgb * (1.0 - _WaterGlow) * (wrack * 0.47 + crust * 0.72);
        turf = 1.0 - snow * settle;
        float rain = saturate(_IceWeather.y + _SurfaceWeather.x);
        // Pooled water in reef cuts stays dark below the broken, pale spray line.
        float wash = rain * beach * (1.0 - damp);
        paint *= 1.0 - wash * reef * half3(0.48, 0.31, 0.16);
        paint += _Shore.rgb * wash * (0.36 * (1.0 - reef) + rim * 0.72);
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
        float bed = (g.height - along * 0.24) * 0.43 + n.x * 0.74 + broad.g * 0.045
            + wall * ((rib - 0.5) * 0.78 + (n.y - 0.5) * 0.18);
        // Filter the continuous bedding before offsetting the blocks across each fault.
        float width = fwidth(bed);
        float edge = frac(bed + slip * 0.60) - 0.5;
        float split = near * (1.0 - smoothstep(0.05, 0.21, width))
            * smoothstep(0.36, 0.59, n.y + fleck * 0.39 + broad.r * 0.13);
        float cleft = split * (1.0 - smoothstep(0.012, 0.067 + width, abs(edge)));
        float rim = split * (1.0 - smoothstep(0.008, 0.032 + width, abs(edge - 0.069)));
        rim *= 0.42 + wall * 0.45 + CosmiDab(fine.g) * 0.13;
        float oxide = smoothstep(0.53, 0.67, patch + broad.b * 0.09 - wall * 0.09);
        reliefM = 0.032 * rim - 0.064 * cleft;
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
        reliefM = 0.085 * lip - 0.12 * seam;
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
        if (_MetalPlanet > 0.5)
        {
            // Offset cross joints break up the long exfoliation bands on the dome.
            float joint = along * 0.145 + n.x * 1.65 + n.y * 0.26 + g.height * 0.045;
            float span = fwidth(joint);
            float cut = near * (1.0 - smoothstep(0.035, 0.18, span)) * smoothstep(0.26, 0.65, n.x);
            cut *= 1.0 - smoothstep(0.006, 0.042 + span, abs(frac(joint) - 0.5));
            float crown = smoothstep(0.16, 0.89, 1.0 - wall + (n.x - 0.5) * 0.58);
            paint *= lerp(half3(0.48, 0.68, 0.89), half3(1.24, 1.14, 1.02), crown) * (1.0 - cut * 0.62);
            paint += half3(0.32, 0.25, 0.19) * (fringe * feldspar * near);
            rockFilm = wetRock * near * (1.0 - max(seam, cut)) * saturate(0.18 + quartz * 0.38 + lip * 0.46 + fleck * 0.54);
            reliefM -= 0.065 * cut;
        }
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
        // Trace the margins of the existing buttresses. A repeated stamp-space phase makes parallel rails.
        float wall = smoothstep(0.025, 0.23, g.slope);
        float cut = rib - 0.43 + (n.y - 0.5) * 0.17 + broad.g * 0.045;
        float width = fwidth(cut);
        float detail = near * (1.0 - smoothstep(0.02, 0.09, width))
            * smoothstep(0.24, 0.56, patch + fleck * 0.23);
        float groove = (1.0 - smoothstep(0.005, 0.043 + width, abs(cut))) * detail;
        float rim = (1.0 - smoothstep(0.003, 0.022 + width, abs(cut - 0.048))) * detail
            * smoothstep(0.39, 0.61, n.y + fleck * 0.36);
        float basin = 1.0 - smoothstep(0.34, 0.58, patch + fleck * 0.16);
        float wet = saturate(_IceWeather.y + _SurfaceWeather.x);
        float runoff = wet * groove;
        // Dissolution undercuts the beds. Break the calcite lip where runoff cuts through it.
        float bed = g.height * 0.23 + patch * 0.72 + broad.g * 0.055 + (rib - 0.5) * 0.63;
        float footprint = fwidth(bed);
        float ledge = frac(bed) - 0.5;
        float exposure = wall * (1.0 - smoothstep(0.08, 0.35, footprint))
            * smoothstep(0.32, 0.55, n.y + fleck * 0.24);
        float recess = exposure * (1.0 - smoothstep(0.03, 0.16 + footprint, abs(ledge)));
        float calcite = exposure * (1.0 - groove) * (1.0 - smoothstep(0.01, 0.06 + footprint, abs(ledge - 0.13)));
        reliefM = 0.048 * rim - 0.105 * groove + 0.07 * calcite - 0.12 * recess;
        half3 chalk = lerp(half3(0.23, 0.34, 0.39), half3(0.87, 0.81, 0.65), sunlit);
        half3 face = lerp(c, chalk, 0.52) * (1.0 - groove * 0.38 - runoff * 0.31);
        float cap = smoothstep(-0.09, 0.13, ledge) * (1.0 - smoothstep(0.22, 0.50, ledge));
        face *= 1.0 + exposure * cap * half3(0.19, 0.12, 0.045) - recess * (0.38 + wet * 0.16);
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
        reliefM = 0.085 * rim - 0.12 * shadow - 0.075 * seam - 0.095 * split;
        paint *= 1.0 - (shadow * 0.43 + split * wall * 0.34) * (1.0 + wet * 0.42);
        paint += half3(0.41, 0.23, 0.11) * rim + _Shore.rgb * seam * wall * 0.45;
        paint += half3(0.21, 0.33, 0.39) * wet * grazing * (rim + seam * wall);
        // Keep a cool lower wall below the warm caprock as the fine beds fade at distance.
        float basin = 1.0 - smoothstep(1.2, 15.0, g.height + n.x * 2.4);
        float recess = saturate(basin * 0.72 + (1.0 - oxide) * 0.24 + split * 0.38);
        paint *= lerp(half3(1.13, 1.01, 0.87), half3(0.38, 0.48, 0.76), recess * wall);
        paint += half3(0.026, 0.073, 0.13) * basin * wall * (1.0 - shadow);
        float dust = _DuneWeather.w * (0.32 + 0.68 * grazing);
        paint += half3(0.16, 0.65, 0.84) * dust * (rim + split * wall * seam) * (0.24 + fringe);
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
    float windSlope = dot(g.normal, CosmiWindDir(g.up));
    float lee = smoothstep(-0.28, 0.28, windSlope);
    float drift = settle * (1.35 - patch + fleck * 0.16) * shelter * lerp(0.52, 1.48, lee);
    if (kind == COSMI_MOUNTAIN || kind == COSMI_FJORD || kind == 5)
    {
        float cold = smoothstep(_SnowLine - 0.24, _SnowLine, g.height / max(_Relief, 0.01));
        float remnant = smoothstep(0.55, 0.83, (1.0 - patch) * lee + fleck * 0.17);
        c = lerp(c, _Snow.rgb, remnant * settle * cold * (1.0 - snow));
        c = lerp(c, half3(0.46, 0.52, 0.18), fringe * (1.0 - snow) * (1.0 - lee) * 0.52);
    }
    float sandCover = _IceWeather.z * drift;
    if (kind == COSMI_DESERT || kind == COSMI_PLATEAU)
    {
        float dry = (1.0 - saturate(_IceWeather.y + _SurfaceWeather.x)) * (1.0 - snow);
        float lift = saturate(dot(_DuneWeather.xyz, float3(0.55, 0.68, 1.0)) + _CosmiSea.y * 0.32) * dry;
        float windward = smoothstep(0.015, 0.17, -windSlope);
        float pocket = smoothstep(0.01, 0.16, windSlope + (patch - 0.5) * 0.085);
        // Scour exposes rust-coloured grains. A scalloped toe of sand settles just past the crest.
        c *= 1.0 - half3(0.28, 0.43, 0.48) * (lift * windward * (0.68 + n.y * 0.54));
        sandCover *= lerp(1.0, 0.78 + pocket * 1.12 - windward * 0.60, dry);
        float toe = 1.0 - smoothstep(0.018, 0.105, abs(sandCover - 0.36));
        c += half3(0.19, 0.115, 0.045) * (toe * pocket * dry * (0.52 + fleck));

        // SeaWaves already integrates the prevailing wind and compensates for anchor motion.
        // Project only the flying grains onto that axis. The ripple bed stays stamp-locked.
        float3 delta = g.up * _Radius + _PlanetCenter.xyz - _CosmiWaveAnchor.xyz;
        float travel = dot(delta, _CosmiWaveDir[0].xyz) - _CosmiWaveAnchor.w;
        float trail = travel * 0.25 + n.y * 0.48 + broad.g * 0.18;
        float footprint = fwidth(trail);
        float strand = abs(frac(trail) - 0.5);
        float veil = 1.0 - smoothstep(0.025, 0.22, strand);
        float thread = 1.0 - smoothstep(0.008, 0.044 + footprint, strand);
        float erosion = smoothstep(0.22, 0.68, patch + fleck * 0.25);
        float stream = lift * near * erosion * (1.0 - smoothstep(0.06, 0.22, footprint));
        stream *= (1.0 - pocket * 0.78) * step(0.001, _CosmiWaveDir[0].w);
        c += half3(0.43, 0.265, 0.10) * (stream * (veil + thread * 0.58));
    }
    c = lerp(c, _Shore.rgb, smoothstep(0.0, 0.62, sandCover) * 0.84);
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
        if (kind == COSMI_GLACIER)
        {
            // Offset the translucent wall from the shaded cut. Both disappear under fresh deposits below.
            float fracture = n.y - 0.52 + (n.x - 0.5) * 0.34 + broad.b * 0.08 + grain * 0.028;
            float span = smoothstep(0.29, 0.57, n.x + g.slope) * (1.0 - smoothstep(0.018, 0.069, fwidth(fracture)));
            float throat = 1.0 - smoothstep(0.006, 0.041, abs(fracture));
            float wall = 1.0 - smoothstep(0.008, 0.052, abs(fracture - 0.047));
            paint = lerp(paint, half3(0.012, 0.075, 0.21), throat * span * 0.90);
            paint = lerp(paint, half3(0.24, 0.88, 0.98), wall * span * 0.67);
            lip *= 0.42 + 0.58 * exposed;
        }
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

#endif
