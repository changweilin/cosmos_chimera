using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// The brush-stroke texture the ground shaders paint with, generated in code.
    /// REQ: docs/design/vision.md#美術投資 (貼圖政策：允許程式生成的筆觸貼圖；地形材質混合).
    /// </summary>
    /// <remarks>
    /// Three independent tileable layers, one per channel, each built by painting opaque elliptical marks over one
    /// another (later marks cover earlier ones, like paint), so the result has flat tones and edges instead of the
    /// blur a sum of blobs gives:
    /// R = short dabs at any angle (turf, snow drifts) · G = long streaks along +u (rock chisel marks, sand wind lines) ·
    /// B = fine grain (cracks, speckle). Every channel is recentred to a mean of 0.5 so a stroke never changes a
    /// material's average colour (CosmiBiome.hlsl reads each as an offset from 0.5).
    /// Presentation only: fixed seed, same pixels on every client, nothing in the rule layer reads it.
    /// </remarks>
    public static class StrokeTexture
    {
        /// <summary>Edge length (px) of <see cref="Shared"/>.</summary>
        /// <remarks>Pre: none. Post: constant power of two. Side effects: none.</remarks>
        public const int Size = 256;

        // PA-16-06: Zero-VRAM reuse constants for architectural wood/stone and gear metal brushwork (G-channel streaks + R-channel dabs).
        public const float ArchStrokeStrength = 0.06f;
        public const float GearStrokeStrength = 0.05f;
        public const float ArchStrokeScale = 0.65f;
        public const float GearStrokeScale = 1.40f;
        public static readonly Vector4 WoodMetalChannelWeights = new Vector4(0.25f, 0.75f, 0f, 0f);

        private static readonly int StrokeTexId = Shader.PropertyToID("_StrokeTex");
        private static readonly int StrokeStrengthId = Shader.PropertyToID("_StrokeStrength");
        private static readonly int StrokeScaleId = Shader.PropertyToID("_StrokeScale");
        private static readonly int StrokeWeightsId = Shader.PropertyToID("_StrokeChannelWeights");

        private static Texture2D _shared;

        /// <summary>
        /// Binds the already-resident 256² <see cref="Shared"/> stroke texture (G-channel long streaks + R-channel short dabs)
        /// onto an architectural or gear material at low weight (0.04-0.08) with zero extra VRAM or render passes.
        /// </summary>
        public static void BindSharedStroke(Material material, float strength = ArchStrokeStrength,
            float scale = ArchStrokeScale, Vector4? channelWeights = null)
        {
            if (material == null || strength <= 0f) return;
            float clampedStrength = math.clamp(strength, 0f, 0.12f);
            if (material.HasProperty(StrokeTexId)) material.SetTexture(StrokeTexId, Shared);
            if (material.HasProperty(StrokeStrengthId)) material.SetFloat(StrokeStrengthId, clampedStrength);
            if (material.HasProperty(StrokeScaleId)) material.SetFloat(StrokeScaleId, math.max(0.05f, scale));
            if (material.HasProperty(StrokeWeightsId)) material.SetVector(StrokeWeightsId, channelWeights ?? WoodMetalChannelWeights);
        }

        /// <summary>The stroke texture every ground material samples.</summary>
        /// <remarks>
        /// Pre: main thread. Post: Size × Size, linear RGBA32, repeating, mip-mapped; the same instance on every call
        ///      while it is alive. Side effects: creates the texture on first use (kept for the process lifetime:
        ///      one 256² texture shared by all runs).
        /// </remarks>
        public static Texture2D Shared
        {
            get
            {
                if (_shared == null)
                {
                    _shared = new Texture2D(Size, Size, TextureFormat.RGBA32, true, true)
                    {
                        name = "CosmiStroke",
                        wrapMode = TextureWrapMode.Repeat,
                        filterMode = FilterMode.Trilinear,
                        anisoLevel = 4,
                        hideFlags = HideFlags.HideAndDontSave,
                    };
                    _shared.SetPixels32(BuildPixels(Size));
                    _shared.Apply(true, true);
                }

                return _shared;
            }
        }

        /// <summary>Paints the stroke layers.</summary>
        /// <remarks>
        /// Pre: size is a power of two in [32, 1024].
        /// Post: size² pixels, row-major; tileable in both axes; each of r, g, b, a averages 127.5 ± 2;
        ///       the same pixels for the same size on every call (fixed seed).
        /// Side effects: allocates the array.
        /// </remarks>
        public static Color32[] BuildPixels(int size)
        {
            Contract.Requires(size >= 32 && size <= 1024 && (size & (size - 1)) == 0, "size must be a power of two in [32, 1024]");
            float unit = size / 256f; // mark sizes are authored for 256 px
            // PA-01 v2 (P0): R2 low-discrepancy stratified placement + 2D flow-field bristles + pigment edge bloom + A-channel tooth (+0% VRAM).
            float[] dabs = Paint(size, 0xD4B5ul, 520, 10f * unit, 24f * unit, 0.28f, 0.5f, 0.34f, useFlowField: true, bristle: 0.28f, edgeBloom: 0.14f);
            float[] streaks = Paint(size, 0x57E4ul, 520, 24f * unit, 60f * unit, 0.06f, 0.12f, 0.18f, useFlowField: false, bristle: 0.36f, edgeBloom: 0.08f);
            float[] grain = Paint(size, 0x6A17ul, 1500, 2f * unit, 5f * unit, 0.5f, 0.9f, math.PI, useFlowField: false, bristle: 0.0f, edgeBloom: 0.0f);
            float[] canvas = Paint(size, 0x9C31ul, 320, 14f * unit, 32f * unit, 0.45f, 0.78f, 0.42f, useFlowField: true, bristle: 0.18f, edgeBloom: 0.16f);
            var pixels = new Color32[size * size];
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = new Color32(ToByte(dabs[i]), ToByte(streaks[i]), ToByte(grain[i]), ToByte(canvas[i]));
            }

            return pixels;
        }

        private static byte ToByte(float v) => (byte)math.clamp((int)math.round(v * 255f), 0, 255);

        // Marks are ellipses with semi-major axis in [minLen, maxLen] px, aspect (minor/major) in [minAspect, maxAspect]
        // and a major axis within ±maxAngle of +u.
        private static float[] Paint(int size, ulong stream, int marks, float minLen, float maxLen, float minAspect,
            float maxAspect, float maxAngle, bool useFlowField = false, float bristle = 0f, float edgeBloom = 0f)
        {
            var rng = new Pcg32(0xC05311E2A57201ul, stream);
            var layer = new float[size * size];
            for (int i = 0; i < layer.Length; i++)
            {
                layer[i] = 0.5f;
            }

            // R2 quasi-random offsets guarantee uniform tileable coverage for any mark count (no bare edge strip).
            const float R2X = 0.754877666f;
            const float R2Y = 0.569840291f;
            float seedX = rng.NextFloat();
            float seedY = rng.NextFloat();
            float jitterScale = 0.35f / math.max(1f, math.sqrt(marks));
            for (int m = 0; m < marks; m++)
            {
                float u0 = math.frac(seedX + (m + 1) * R2X + (rng.NextFloat() - 0.5f) * jitterScale);
                float v0 = math.frac(seedY + (m + 1) * R2Y + (rng.NextFloat() - 0.5f) * jitterScale);
                float cx = u0 * size;
                float cy = v0 * size;
                float major = math.lerp(minLen, maxLen, rng.NextFloat());
                float minor = major * math.lerp(minAspect, maxAspect, rng.NextFloat());
                float baseAngle = 0f;
                if (useFlowField)
                {
                    float u = u0 * math.PI * 2f;
                    float v = v0 * math.PI * 2f;
                    baseAngle = 0.55f * math.sin(u + math.cos(v)) + 0.35f * math.cos(v * 2f - u);
                }

                float angle = baseAngle + (rng.NextFloat() * 2f - 1f) * maxAngle;
                float tone = rng.NextFloat();
                float bristlePhase = rng.NextFloat() * math.PI * 2f;
                math.sincos(angle, out float sin, out float cos);
                int reach = (int)math.ceil(major) + 1;
                for (int dy = -reach; dy <= reach; dy++)
                {
                    for (int dx = -reach; dx <= reach; dx++)
                    {
                        float along = (dx * cos + dy * sin) / major;
                        float across = (dy * cos - dx * sin) / minor;
                        float taper = 1f - 0.24f * math.saturate(along);
                        float invTaper = across / math.max(0.25f, taper);
                        float d = along * along + invTaper * invTaper;
                        if (d >= 1f)
                        {
                            continue;
                        }

                        float cover = math.saturate((1f - d) * 4f);
                        float localTone = tone;
                        if (bristle > 0f)
                        {
                            float stripe = math.sin(across * 14f + bristlePhase) * 0.5f + 0.5f;
                            float pressure = math.saturate(1f - math.abs(along) * 0.65f);
                            localTone = math.saturate(tone + (stripe - 0.5f) * bristle * pressure);
                            cover *= math.lerp(1f, 0.55f + 0.45f * stripe, bristle * (1f - pressure * 0.5f));
                        }

                        // Watercolor pigment pooling along the outer rim of the stroke.
                        if (edgeBloom > 0f && d > 0.68f)
                        {
                            float rimPool = math.smoothstep(0.68f, 0.94f, d) * (1f - math.smoothstep(0.94f, 1f, d));
                            localTone = math.saturate(localTone - rimPool * edgeBloom);
                        }

                        int x = ((int)math.floor(cx) + dx) & (size - 1);
                        int y = ((int)math.floor(cy) + dy) & (size - 1);
                        int index = y * size + x;
                        layer[index] = math.lerp(layer[index], localTone, cover);
                    }
                }
            }

            double sum = 0d;
            foreach (float v in layer)
            {
                sum += v;
            }

            float shift = 0.5f - (float)(sum / layer.Length);
            for (int i = 0; i < layer.Length; i++)
            {
                layer[i] = math.saturate(layer[i] + shift);
            }

            return layer;
        }
    }
}
