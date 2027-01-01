#ifndef COSMI_CANOPY_INCLUDED
#define COSMI_CANOPY_INCLUDED

float2 LeafCoordinates(Attributes i)
{
#if defined(_COSMI_LEAF_CLIP)
    // Unity may bind UV0 to missing channels on primitives. Only crown materials carry the profile.
    return _Translucency > 0.001 && _FarFade.y < 0.5 && i.leaf.y >= 1.0 ? i.leaf : 0.0;
#else
    return 0.0;
#endif
}

// Each shoot shares one phase. Pin the stem and let the tip droop past the arch.
float CosmiLeafArch(Attributes i)
{
    float2 leaf = LeafCoordinates(i);
    float t = saturate(leaf.y - 1.0);
    float phase = i.wind.y - 0.5;
    // Branches lift together, then individual tips turn down towards the crown edge.
    // Roll opposite edges about the midrib without displacing the petiole.
    float roll = leaf.x * (0.014 + 0.038 * phase) * (1.0 - t);
    return t * (0.074 * phase + 0.032 + roll - t * (0.049 + 0.016 * abs(phase)));
}

float LeafMargin(float2 leaf)
{
    float t = leaf.y - 1.0;
    float width = 4.0 * t * (1.0 - t) * (1.17 - 0.38 * t);
    width *= 1.0 - 0.28 * leaf.x * (t - 0.35);
    return leaf.y < 0.5 ? 1.0 : width - abs(leaf.x);
}

// Reserve pink for flowering clusters. Blending it into every blade turns the crown brown.
half3 CosmiLeafPaint(half3 leaf, half3 accent, float mask, float patch)
{
    float bloom = smoothstep(0.56, 0.68, patch);
    half3 shoots = leaf * half3(1.34, 1.27, 0.78);
    half3 tip = lerp(shoots, accent, bloom);
    half3 shade = lerp(half3(0.46, 0.69, 0.95), 1.0, smoothstep(0.31, 0.53, patch));
    return lerp(leaf, tip, mask) * shade;
}

#endif
