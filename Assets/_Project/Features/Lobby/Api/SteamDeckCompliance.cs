using System;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Lobby
{
    /// <summary>Hardware performance preset (P7-01, P7-07).</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum PerformancePreset
    {
        Desktop60 = 0,
        SteamDeck800p = 1,
        LowSpec = 2,
    }

    /// <summary>Concrete GPU/CPU budget values for a <see cref="PerformancePreset"/> (P7-01, P7-07).</summary>
    /// <remarks>Pre: obtained from <see cref="SteamDeckCompliance.BudgetFor"/>. Post: immutable. Side effects: none.</remarks>
    public readonly struct PerformanceBudget
    {
        /// <summary>Creates a validated performance budget.</summary>
        /// <remarks>Pre: positive limits; renderScale in (0.5, 1.0]; minFontPx >= 12. Post: immutable. Side effects: none.</remarks>
        public PerformanceBudget(int targetFps, float renderScale, float shadowDistanceM, int maxAdditionalLights,
            float scatterDensityScale, float grassDrawDistanceM, int minFontPx)
        {
            Contract.Requires(targetFps >= 30 && targetFps <= 240, "targetFps must be 30..240");
            Contract.Requires(renderScale >= 0.5f && renderScale <= 1f, "renderScale must be 0.5..1.0");
            Contract.Requires(shadowDistanceM >= 15f && shadowDistanceM <= 200f, "shadowDistanceM out of range");
            Contract.Requires(maxAdditionalLights >= 1 && maxAdditionalLights <= 8, "maxAdditionalLights must be 1..8");
            Contract.Requires(scatterDensityScale >= 0.25f && scatterDensityScale <= 1f, "scatterDensityScale out of range");
            Contract.Requires(grassDrawDistanceM >= 20f && grassDrawDistanceM <= 200f, "grassDrawDistanceM out of range");
            Contract.Requires(minFontPx >= 12 && minFontPx <= 32, "minFontPx out of range");
            TargetFps = targetFps;
            RenderScale = renderScale;
            ShadowDistanceM = shadowDistanceM;
            MaxAdditionalLights = maxAdditionalLights;
            ScatterDensityScale = scatterDensityScale;
            GrassDrawDistanceM = grassDrawDistanceM;
            MinFontPx = minFontPx;
        }

        /// <summary>Target frame rate (60 PC, 40 Steam Deck 800p, 30 LowSpec).</summary>
        public int TargetFps { get; }

        /// <summary>URP render scale multiplier.</summary>
        public float RenderScale { get; }

        /// <summary>Directional shadow distance in metres.</summary>
        public float ShadowDistanceM { get; }

        /// <summary>Per-object additional point lights cap (Forward renderer).</summary>
        public int MaxAdditionalLights { get; }

        /// <summary>Scatter foliage density scale.</summary>
        public float ScatterDensityScale { get; }

        /// <summary>Grass sea maximum draw distance in metres.</summary>
        public float GrassDrawDistanceM { get; }

        /// <summary>Minimum legible UI font size in pixels at 800p (Valve Verified >= 12 px; target >= 14 px).</summary>
        public int MinFontPx { get; }
    }

    /// <summary>Accessibility and display settings (P2-13, P7-07).</summary>
    /// <remarks>Pre: constructed via constructor. Post: clamped safe ranges. Side effects: none.</remarks>
    public readonly struct AccessibilitySettings
    {
        /// <summary>Default accessibility settings.</summary>
        /// <remarks>Pre: none. Post: ShakeIntensity=1, HitFlashEnabled=true, UiTextScalePercent=100. Side effects: none.</remarks>
        public static AccessibilitySettings Default => new AccessibilitySettings(1f, true, 100);

        /// <summary>Creates clamped accessibility settings.</summary>
        /// <remarks>Pre: none. Post: ShakeIntensity in [0,1]; UiTextScalePercent in [100,135]. Side effects: none.</remarks>
        public AccessibilitySettings(float shakeIntensity, bool hitFlashEnabled, int uiTextScalePercent)
        {
            ShakeIntensity = shakeIntensity < 0f ? 0f : shakeIntensity > 1f ? 1f : shakeIntensity;
            HitFlashEnabled = hitFlashEnabled;
            UiTextScalePercent = uiTextScalePercent < 100 ? 100 : uiTextScalePercent > 135 ? 135 : uiTextScalePercent;
        }

        /// <summary>Camera shake intensity multiplier [0, 1].</summary>
        public float ShakeIntensity { get; }

        /// <summary>Whether combat hit-flash highlights are enabled.</summary>
        public bool HitFlashEnabled { get; }

        /// <summary>UI text scale percentage [100, 135].</summary>
        public int UiTextScalePercent { get; }
    }

    /// <summary>Result of evaluating the Valve Steam Deck Verified checklist (P7-07).</summary>
    /// <remarks>Pre: built by <see cref="SteamDeckCompliance.Evaluate"/>. Post: Passed iff all checks pass. Side effects: none.</remarks>
    public readonly struct DeckVerificationReport
    {
        /// <summary>Creates a verification report.</summary>
        /// <remarks>Pre: none. Post: Passed == all five boolean checks. Side effects: none.</remarks>
        public DeckVerificationReport(bool supports1280x800, bool legibleFontSize, bool fullGamepadSupport,
            bool defaultPresetWithinBudget, bool protonPathSafe)
        {
            Supports1280x800 = supports1280x800;
            LegibleFontSize = legibleFontSize;
            FullGamepadSupport = fullGamepadSupport;
            DefaultPresetWithinBudget = defaultPresetWithinBudget;
            ProtonPathSafe = protonPathSafe;
        }

        /// <summary>Supports native 1280×800 (16:10) display without clipping.</summary>
        public bool Supports1280x800 { get; }

        /// <summary>All UI text meets &gt;= 14 px legible floor at 800p.</summary>
        public bool LegibleFontSize { get; }

        /// <summary>Full gamepad navigation and glyphs with zero mouse-only blockers.</summary>
        public bool FullGamepadSupport { get; }

        /// <summary>Default Deck preset targets 30–40 fps with &lt;= 4 additional lights.</summary>
        public bool DefaultPresetWithinBudget { get; }

        /// <summary>Save/data paths avoid Windows-only drive assumptions (Proton compatible).</summary>
        public bool ProtonPathSafe { get; }

        /// <summary>True iff every Valve Deck Verified criterion passed.</summary>
        public bool Passed => Supports1280x800 && LegibleFontSize && FullGamepadSupport &&
                              DefaultPresetWithinBudget && ProtonPathSafe;
    }

    /// <summary>Pure-C# Steam Deck detection, performance preset budgets, and Valve Verified checklist evaluator (P7-01, P7-07).</summary>
    /// <remarks>Pre: none. Post: pure. Side effects: none.</remarks>
    public static class SteamDeckCompliance
    {
        /// <summary>Valve Steam Deck native width (16:10).</summary>
        public const int DeckNativeWidth = 1280;

        /// <summary>Valve Steam Deck native height (16:10).</summary>
        public const int DeckNativeHeight = 800;

        /// <summary>Minimum legible font size in pixels at 800p for Verified status.</summary>
        public const int VerifiedMinFontPx = 14;

        /// <summary>Detects whether the current host environment is a Steam Deck (SteamOS / Proton <c>SteamDeck=1</c>).</summary>
        /// <remarks>Pre: none. Post: pure. Side effects: none.</remarks>
        public static bool IsSteamDeckEnvironment(string steamDeckEnvVar, string operatingSystem, int screenWidth, int screenHeight)
        {
            if (string.Equals(steamDeckEnvVar, "1", StringComparison.Ordinal))
            {
                return true;
            }

            if (!string.IsNullOrEmpty(operatingSystem) &&
                operatingSystem.IndexOf("SteamOS", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            return screenWidth == DeckNativeWidth && screenHeight == DeckNativeHeight &&
                   !string.IsNullOrEmpty(operatingSystem) &&
                   operatingSystem.IndexOf("Linux", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Selects the default <see cref="PerformancePreset"/> for the detected hardware.</summary>
        /// <remarks>Pre: none. Post: SteamDeck800p on Deck, Desktop60 otherwise. Side effects: none.</remarks>
        public static PerformancePreset DefaultPresetFor(bool isSteamDeck) =>
            isSteamDeck ? PerformancePreset.SteamDeck800p : PerformancePreset.Desktop60;

        /// <summary>Returns the concrete GPU/CPU budget for <paramref name="preset"/>.</summary>
        /// <remarks>Pre: preset defined. Post: valid PerformanceBudget. Side effects: none.</remarks>
        public static PerformanceBudget BudgetFor(PerformancePreset preset)
        {
            switch (preset)
            {
                case PerformancePreset.SteamDeck800p:
                    return new PerformanceBudget(
                        targetFps: 40,
                        renderScale: 0.90f,
                        shadowDistanceM: 45f,
                        maxAdditionalLights: 4,
                        scatterDensityScale: 0.75f,
                        grassDrawDistanceM: 55f,
                        minFontPx: VerifiedMinFontPx);
                case PerformancePreset.LowSpec:
                    return new PerformanceBudget(
                        targetFps: 30,
                        renderScale: 0.80f,
                        shadowDistanceM: 32f,
                        maxAdditionalLights: 2,
                        scatterDensityScale: 0.55f,
                        grassDrawDistanceM: 40f,
                        minFontPx: VerifiedMinFontPx);
                default:
                    return new PerformanceBudget(
                        targetFps: 60,
                        renderScale: 1.0f,
                        shadowDistanceM: 80f,
                        maxAdditionalLights: 4,
                        scatterDensityScale: 1.0f,
                        grassDrawDistanceM: 85f,
                        minFontPx: VerifiedMinFontPx);
            }
        }

        /// <summary>Evaluates Steam Deck Verified compliance against runtime parameters (P7-07).</summary>
        /// <remarks>Pre: screenWidth &gt; 0; screenHeight &gt; 0; minUiFontPx &gt; 0. Post: deterministic report. Side effects: none.</remarks>
        public static DeckVerificationReport Evaluate(
            int screenWidth,
            int screenHeight,
            int minUiFontPx,
            bool hasFullGamepadBindings,
            PerformancePreset defaultDeckPreset,
            string savePath)
        {
            Contract.Requires(screenWidth > 0 && screenHeight > 0, "screen dimensions must be positive");
            Contract.Requires(minUiFontPx > 0, "minUiFontPx must be positive");

            bool supports800p = screenWidth >= DeckNativeWidth && screenHeight >= DeckNativeHeight;
            bool legible = minUiFontPx >= VerifiedMinFontPx;
            PerformanceBudget deckBudget = BudgetFor(defaultDeckPreset);
            bool budgetOk = deckBudget.TargetFps >= 30 && deckBudget.TargetFps <= 60 && deckBudget.MaxAdditionalLights <= 4;
            bool protonSafe = !string.IsNullOrEmpty(savePath) &&
                              savePath.IndexOf("C:\\Program Files", StringComparison.OrdinalIgnoreCase) < 0;

            return new DeckVerificationReport(supports800p, legible, hasFullGamepadBindings, budgetOk, protonSafe);
        }
    }
}
