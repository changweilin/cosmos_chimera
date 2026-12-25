using System;
using Cosmimera.Core.Contracts;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>Shading style presets (P1-20). The game ships <see cref="Cel"/>; the others exist for the same-scene comparison captures.</summary>
    public enum ShadingStyle
    {
        /// <summary>The original soft cel with flat grey-blue shadows (all style parameters zero).</summary>
        Watercolor,
        /// <summary>Japanese cel: crisp terminator, sky-hued saturated shadows, warm terminator band.</summary>
        Cel,
        /// <summary>Picture-book: wide soft ramp, low contrast, warm fill.</summary>
        Storybook,
        /// <summary>PA-16-05 ClashSculpt: warm Supercell clay-sculpt ramp, soft 0.16 edge, 0.75 terminator band &amp; 0.85 rim (0 extra pass).</summary>
        ClashSculpt,
    }

    /// <summary>
    /// Publishes the shading style the scenery shaders read (`_CosmiStyle`, `_CosmiStyleB` in CosmiAtmosphere.hlsl).
    /// REQ: docs/design/vision.md#美術投資 第 7 項 — same GPU cost for every style: parameters only, no pass, no texture.
    /// </summary>
    /// <remarks>Side effects: <see cref="Apply"/> writes two shader globals.</remarks>
    public static class ToonStyle
    {
        private static readonly int StyleId = Shader.PropertyToID("_CosmiStyle");
        private static readonly int StyleBId = Shader.PropertyToID("_CosmiStyleB");

        /// <summary>The style last applied; <see cref="ShadingStyle.Cel"/> before any call.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public static ShadingStyle Current { get; private set; } = ShadingStyle.Cel;

        /// <summary>Shader parameters for a style: (edge width, sky-hued shadow, terminator band, shadow saturation) and (two-tone ambient, extra rim, outline from base colour and distance, 0).</summary>
        /// <remarks>
        /// Pre: style is a defined <see cref="ShadingStyle"/>.
        /// Post: Watercolor returns two zero vectors (the shader's legacy path); every component is in [0, 1].
        /// Side effects: none (pure).
        /// </remarks>
        public static (Vector4 a, Vector4 b) Params(ShadingStyle style)
        {
            Contract.Requires(Enum.IsDefined(typeof(ShadingStyle), style), "unknown shading style");
            switch (style)
            {
                // A 0.04 edge is still wider than a pixel at 800p on a 30 m slope, so the crisp line does not crawl.
                case ShadingStyle.Cel: return (new Vector4(0.04f, 1f, 1f, 1f), new Vector4(0.45f, 0.6f, 1f, 0f));
                case ShadingStyle.Storybook: return (new Vector4(0.6f, 0.5f, 0f, 0.3f), new Vector4(1f, 0f, 0.5f, 0f));
                // PA-16-05: ClashSculpt soft sculpted clay light (edge 0.16, terminator 0.75, extra rim 0.85, base-tinted outline 1.0).
                case ShadingStyle.ClashSculpt: return (new Vector4(0.16f, 1f, 0.75f, 0.92f), new Vector4(0.55f, 0.85f, 1f, 0f));
                default: return (Vector4.zero, Vector4.zero);
            }
        }

        /// <summary>Makes every scenery, creature, grass and road shader draw in <paramref name="style"/>.</summary>
        /// <remarks>
        /// Pre: style is a defined <see cref="ShadingStyle"/>.
        /// Post: <see cref="Current"/> == style.
        /// Side effects: sets the `_CosmiStyle` / `_CosmiStyleB` shader globals.
        /// </remarks>
        public static void Apply(ShadingStyle style)
        {
            (Vector4 a, Vector4 b) = Params(style);
            Current = style;
            Shader.SetGlobalVector(StyleId, a);
            Shader.SetGlobalVector(StyleBId, b);
        }
    }

    /// <summary>Camera anti-aliasing per quality level (P1-20 C).</summary>
    public static class CameraAntialiasing
    {
        /// <summary>Post-process AA for a quality level name (ProjectSettings/QualitySettings, ProjectBaseline).</summary>
        /// <remarks>
        /// Pre: none. Post: "PC" → None (it already has MSAA 4); anything else (SteamDeck, unknown) → FXAA, the
        /// cheapest URP AA (one full-screen pass, ~0.3–0.6 ms at 800p on the Deck; vision.md#美術投資 第 7 項).
        /// Side effects: none (pure).
        /// </remarks>
        public static AntialiasingMode For(string qualityName) =>
            UsesFxaa(qualityName) ? AntialiasingMode.FastApproximateAntialiasing : AntialiasingMode.None;

        /// <summary>Whether a quality level gets FXAA (see <see cref="For"/>).</summary>
        /// <remarks>Pre: none. Post: false only for "PC". Side effects: none (pure).</remarks>
        public static bool UsesFxaa(string qualityName) => qualityName != "PC";
    }

    /// <summary>Colour-grading targets for one frame, in URP Volume units.</summary>
    public struct GradeTargets
    {
        /// <summary>ColorAdjustments.saturation, -100..100.</summary>
        public float Saturation;
        /// <summary>ColorAdjustments.contrast, -100..100.</summary>
        public float Contrast;
        /// <summary>ColorAdjustments.postExposure, EV.</summary>
        public float PostExposure;
        /// <summary>WhiteBalance.temperature, -100..100 (positive = warmer).</summary>
        public float Temperature;
        /// <summary>SplitToning shadows tint (grey = none).</summary>
        public Color SplitShadows;
        /// <summary>SplitToning highlights tint (grey = none).</summary>
        public Color SplitHighlights;
        /// <summary>SplitToning balance, -100..100 (warm golden hour vs cool night).</summary>
        public float SplitBalance;
    }

    /// <summary>
    /// Colour grade from planet palette × time of day × weather (P1-20 A). REQ: docs/design/vision.md#美術投資 第 7 項.
    /// Drives URP's own per-frame LUT bake, so it adds no pass and no texture.
    /// </summary>
    public static class CelGrade
    {
        private static readonly Color Grey = new Color(0.5f, 0.5f, 0.5f, 1f);

        /// <summary>Grade for a style at the given sun elevation and storm darkness, tinted by the planet's dusk and night sky.</summary>
        /// <remarks>
        /// Pre: style is a defined <see cref="ShadingStyle"/>; sinElevation in [-1, 1]; storm in [0, 1].
        /// Post: Watercolor returns the neutral grade (all zero, grey tints); every scalar stays within its URP range;
        /// for Cel and Storybook a storm never raises saturation and dusk is warmer than night.
        /// Side effects: none (pure).
        /// </remarks>
        public static GradeTargets Evaluate(ShadingStyle style, float sinElevation, float storm, Color dusk, Color night)
        {
            Contract.Requires(Enum.IsDefined(typeof(ShadingStyle), style), "unknown shading style");
            Contract.Requires(sinElevation >= -1f && sinElevation <= 1f, "sinElevation out of range");
            Contract.Requires(storm >= 0f && storm <= 1f, "storm out of range");
            var g = new GradeTargets { SplitShadows = Grey, SplitHighlights = Grey };
            if (style == ShadingStyle.Watercolor)
            {
                return g;
            }

            // Same thresholds as AtmosphereDriver's sky blend (dusk band 0.15 ± 0.3), so the grade turns with the sky.
            float nightW = math.saturate((0.05f - sinElevation) / 0.2f);
            float goldenW = math.saturate(1f - math.abs(sinElevation - 0.12f) / 0.22f) * (1f - nightW);
            bool cel = style == ShadingStyle.Cel;
            bool clash = style == ShadingStyle.ClashSculpt;
            g.Saturation = (clash ? 15f : cel ? 12f : 4f) + 8f * goldenW - 22f * nightW - 32f * storm;
            g.Contrast = (clash ? 12f : cel ? 10f : -10f) - 10f * storm;
            g.PostExposure = (cel || clash) ? 0.04f : 0.1f;
            g.Temperature = (clash ? 4f : cel ? 0f : 6f) + 18f * goldenW - 14f * nightW;
            g.SplitHighlights = Color.Lerp(Grey, Hue(dusk), (clash ? 0.42f : 0.38f) * goldenW);
            g.SplitShadows = Color.Lerp(Grey, Hue(night), (clash ? 0.22f : cel ? 0.26f : 0.12f) + 0.28f * nightW);
            g.SplitBalance = math.clamp(24f * goldenW - 26f * nightW, -100f, 100f);
            g.Saturation = math.clamp(g.Saturation, -100f, 100f);
            g.Contrast = math.clamp(g.Contrast, -100f, 100f);
            g.Temperature = math.clamp(g.Temperature, -100f, 100f);
            return g;
        }

        // PA-01 v2 (P2): Cap normalized saturation at 0.72 so dark night skies never produce neon split-toning shadows.
        private static Color Hue(Color c)
        {
            float m = math.max(1e-3f, math.max(c.r, math.max(c.g, c.b)));
            Color norm = new Color(c.r / m, c.g / m, c.b / m, 1f);
            Color.RGBToHSV(norm, out float h, out float s, out float v);
            Color o = Color.HSVToRGB(h, math.min(s, 0.72f), v);
            o.a = 1f;
            return o;
        }
    }

    /// <summary>A global Volume whose colour grade AtmosphereDriver rewrites each frame (P1-20 A).</summary>
    /// <remarks>
    /// Owns a runtime VolumeProfile; the scene's authored profile (bloom, vignette, tonemapping) is untouched.
    /// Side effects: creates a GameObject under <c>parent</c>; <see cref="Dispose"/> destroys it and the profile.
    /// </remarks>
    internal sealed class GradeVolume : IDisposable
    {
        private readonly GameObject _go;
        private readonly VolumeProfile _profile;
        private readonly ColorAdjustments _adjust;
        private readonly WhiteBalance _white;
        private readonly SplitToning _split;

        /// <summary>Creates the grade volume under <paramref name="parent"/>, neutral until <see cref="Apply"/>.</summary>
        /// <remarks>Pre: parent non-null. Post: a global Volume (priority 10) is active. Side effects: allocates a GameObject and a VolumeProfile.</remarks>
        public GradeVolume(Transform parent)
        {
            Contract.Requires(parent != null, "parent required");
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _adjust = _profile.Add<ColorAdjustments>(true);
            _white = _profile.Add<WhiteBalance>(true);
            _split = _profile.Add<SplitToning>(true);
            _go = new GameObject("GradeVolume");
            _go.transform.SetParent(parent, false);
            Volume v = _go.AddComponent<Volume>();
            v.isGlobal = true;
            v.priority = 10f; // above the authored profile, which leaves these three components unset
            v.sharedProfile = _profile;
        }

        /// <summary>Sets this frame's grade.</summary>
        /// <remarks>Pre: not disposed. Post: the Volume carries <paramref name="g"/>. Side effects: writes Volume parameters (no allocation).</remarks>
        public void Apply(in GradeTargets g)
        {
            _adjust.saturation.value = g.Saturation;
            _adjust.contrast.value = g.Contrast;
            _adjust.postExposure.value = g.PostExposure;
            _white.temperature.value = g.Temperature;
            _split.shadows.value = g.SplitShadows;
            _split.highlights.value = g.SplitHighlights;
            _split.balance.value = g.SplitBalance;
        }

        /// <summary>Removes the grade volume.</summary>
        /// <remarks>Pre: none. Post: the GameObject and profile are destroyed. Side effects: Object.Destroy.</remarks>
        public void Dispose()
        {
            if (_go != null) UnityEngine.Object.Destroy(_go);
            foreach (VolumeComponent c in _profile.components) UnityEngine.Object.Destroy(c);
            UnityEngine.Object.Destroy(_profile);
        }
    }
}
