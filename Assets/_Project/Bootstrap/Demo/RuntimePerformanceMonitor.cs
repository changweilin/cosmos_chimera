using System;
using Cosmimera.Lobby;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Zero-allocation rolling frame-time and GC monitor plus hardware preset applier (P7-01, P7-07).
    /// Applies Steam Deck 800p budgets automatically when SteamOS / <c>SteamDeck=1</c> is detected.
    /// </summary>
    /// <remarks>
    /// Pre: attached to a scene GameObject.
    /// Post: records frame durations into a fixed ring buffer (no Update allocations) and applies URP/FPS budgets.
    /// Side effects: updates <see cref="Application.targetFrameRate"/> and active <see cref="UniversalRenderPipelineAsset"/> settings when <see cref="ApplyPreset"/> is called.
    /// </remarks>
    public sealed class RuntimePerformanceMonitor : MonoBehaviour
    {
        private const int WindowSize = 120;

        private readonly float[] _frameMs = new float[WindowSize];
        private readonly float[] _scratch = new float[WindowSize];
        private int _cursor;
        private int _count;
        private int _gen0Start;
        private int _gen0DeltaTotal;
        private PerformancePreset _activePreset;
        private PerformanceBudget _activeBudget;

        /// <summary>Currently active performance preset.</summary>
        public PerformancePreset ActivePreset => _activePreset;

        /// <summary>Currently active GPU/CPU budget.</summary>
        public PerformanceBudget ActiveBudget => _activeBudget;

        /// <summary>Number of frame samples recorded (up to 120).</summary>
        public int SampleCount => _count;

        /// <summary>Total Gen-0 GC collections observed since <see cref="ResetCounters"/>.</summary>
        public int Gen0Collections => _gen0DeltaTotal;

        /// <summary>Average FPS over the current rolling window (0 when no samples).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public float AverageFps
        {
            get
            {
                if (_count == 0) return 0f;
                float sum = 0f;
                for (int i = 0; i < _count; i++) sum += _frameMs[i];
                float avgMs = sum / _count;
                return avgMs > 0.001f ? 1000f / avgMs : 0f;
            }
        }

        /// <summary>95th-percentile frame time in milliseconds (0 when no samples).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0; allocation-free. Side effects: sorts internal scratch buffer.</remarks>
        public float P95FrameMs
        {
            get
            {
                if (_count == 0) return 0f;
                Array.Copy(_frameMs, _scratch, _count);
                Array.Sort(_scratch, 0, _count);
                int idx = math.clamp((int)math.ceil(_count * 0.95f) - 1, 0, _count - 1);
                return _scratch[idx];
            }
        }

        private void Awake()
        {
            bool isDeck = SteamDeckCompliance.IsSteamDeckEnvironment(
                Environment.GetEnvironmentVariable("SteamDeck"),
                SystemInfo.operatingSystem,
                Screen.width,
                Screen.height);
            ApplyPreset(SteamDeckCompliance.DefaultPresetFor(isDeck));
            ResetCounters();
        }

        /// <summary>Applies <paramref name="preset"/> to Application frame rate and URP pipeline asset.</summary>
        /// <remarks>
        /// Pre: preset defined.
        /// Post: <see cref="ActivePreset"/> == preset; <see cref="ActiveBudget"/> matches <see cref="SteamDeckCompliance.BudgetFor"/>.
        /// Side effects: updates Application.targetFrameRate and URP renderScale/shadowDistance if URP asset is active.
        /// </remarks>
        public void ApplyPreset(PerformancePreset preset)
        {
            _activePreset = preset;
            _activeBudget = SteamDeckCompliance.BudgetFor(preset);
            Application.targetFrameRate = _activeBudget.TargetFps;
            string targetQuality = preset == PerformancePreset.Desktop60 ? "PC" : "SteamDeck";
            string[] names = QualitySettings.names;
            for (int i = 0; i < names.Length; i++)
            {
                if (string.Equals(names[i], targetQuality, StringComparison.Ordinal))
                {
                    if (QualitySettings.GetQualityLevel() != i)
                    {
                        QualitySettings.SetQualityLevel(i, applyExpensiveChanges: true);
                    }
                    break;
                }
            }

            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                urp.renderScale = _activeBudget.RenderScale;
                urp.shadowDistance = _activeBudget.ShadowDistanceM;
                urp.maxAdditionalLightsCount = _activeBudget.MaxAdditionalLights;
            }
        }

        /// <summary>Clears rolling frame samples and resets the GC collection baseline.</summary>
        /// <remarks>Pre: none. Post: SampleCount == 0; Gen0Collections == 0. Side effects: mutates monitor state.</remarks>
        public void ResetCounters()
        {
            _cursor = 0;
            _count = 0;
            _gen0Start = GC.CollectionCount(0);
            _gen0DeltaTotal = 0;
        }

        private void Update()
        {
            float ms = math.clamp(Time.unscaledDeltaTime * 1000f, 0.1f, 500f);
            _frameMs[_cursor] = ms;
            _cursor = (_cursor + 1) % WindowSize;
            if (_count < WindowSize) _count++;
            _gen0DeltaTotal = math.max(0, GC.CollectionCount(0) - _gen0Start);
        }
    }
}
