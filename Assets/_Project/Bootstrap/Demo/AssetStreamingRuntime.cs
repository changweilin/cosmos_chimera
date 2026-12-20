using System;
using System.Collections.Generic;
using System.Diagnostics;
using Cosmimera.Core.Contracts;
using Cosmimera.Lobby;
using UnityEngine;
using UnityEngine.Rendering;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Progressive runtime shader warmup and on-demand asset residency coordinator (P7-08).
    /// Prevents first-cast PSO hitches and releases unused planet-scoped assets on transitions.
    /// </summary>
    /// <remarks>
    /// Pre: created in Bootstrap composition root; shader variant collection optional.
    /// Post: tracks warmup completion and resident asset eviction without per-frame Update allocations.
    /// Side effects: warms GPU shaders and may trigger <see cref="Resources.UnloadUnusedAssets"/> on planet transitions.
    /// </remarks>
    public sealed class AssetStreamingRuntime
    {
        private readonly AssetResidencyTracker _tracker;
        private readonly List<(StreamAssetDomain Domain, string Key)> _evictionBuffer =
            new List<(StreamAssetDomain Domain, string Key)>(64);
        private readonly List<string> _domainEvictionBuffer = new List<string>(32);
        private readonly Stopwatch _warmupWatch = new Stopwatch();
        private readonly ShaderVariantCollection _variantCollection;
        private int _warmedCoreIndex;
        private int _warmedShaderCount;
        private int _warmupSteps;
        private double _warmupElapsedMs;
        private double _maxWarmupStepMs;
        private bool _warmupComplete;

        /// <summary>Creates a streaming runtime bound to <paramref name="preset"/> and an optional variant collection.</summary>
        /// <remarks>Pre: preset defined. Post: WarmupComplete == false until stepped. Side effects: none.</remarks>
        public AssetStreamingRuntime(PerformancePreset preset, ShaderVariantCollection variantCollection = null)
        {
            _tracker = new AssetResidencyTracker(AssetResidencyBudget.For(preset));
            _variantCollection = variantCollection;
        }

        /// <summary>Underlying pure-C# LRU residency tracker.</summary>
        public AssetResidencyTracker Tracker => _tracker;

        /// <summary>True once all configured core shaders / variant collections have completed warmup.</summary>
        public bool WarmupComplete => _warmupComplete;

        /// <summary>Number of core shaders successfully resolved during warmup.</summary>
        public int WarmedShaderCount => _warmedShaderCount;

        /// <summary>Total number of <see cref="StepShaderWarmup"/> calls executed until completion.</summary>
        public int WarmupSteps => _warmupSteps;

        /// <summary>Cumulative wall-clock milliseconds spent in <see cref="StepShaderWarmup"/>.</summary>
        public double WarmupElapsedMs => _warmupElapsedMs;

        /// <summary>Longest single-frame <see cref="StepShaderWarmup"/> call in milliseconds.</summary>
        public double MaxWarmupStepMs => _maxWarmupStepMs;

        /// <summary>Warmup completion fraction in [0, 1].</summary>
        public float WarmupProgress01
        {
            get
            {
                if (_warmupComplete) return 1f;
                int total = ShaderWarmupPolicy.CoreShaderNames.Length;
                if (total <= 0) return 1f;
                return Mathf.Clamp01((float)_warmedCoreIndex / total);
            }
        }

        /// <summary>Updates the residency budget when the user switches performance preset.</summary>
        /// <remarks>Pre: preset defined. Post: tracker budget updated. Side effects: mutates tracker budget.</remarks>
        public void ApplyPreset(PerformancePreset preset)
        {
            _tracker.SetBudget(AssetResidencyBudget.For(preset));
        }

        /// <summary>
        /// Advances shader warmup within a strict per-frame time budget (<paramref name="maxMilliseconds"/>).
        /// </summary>
        /// <remarks>
        /// Pre: maxMilliseconds &gt; 0.
        /// Post: returns true once warmup is complete; allocates zero managed memory per call.
        /// Side effects: compiles/warms GPU shader variants.
        /// </remarks>
        public bool StepShaderWarmup(float maxMilliseconds = 4f)
        {
            Contract.Requires(maxMilliseconds > 0f, "maxMilliseconds must be positive");
            if (_warmupComplete) return true;

            _warmupSteps++;
            _warmupWatch.Restart();
            // FENCE: Unity's Null graphics device (-nographics / dedicated server) treats WarmUpProgressively as a no-op and never flips isWarmedUp to true · verify by running AssetStreamingBenchmarkTests with -nographics · P7-08
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null &&
                _variantCollection != null && !_variantCollection.isWarmedUp)
            {
                // Warm 1 variant per frame: complex URP toon shaders can stall a frame if batched 4-at-a-time.
                _variantCollection.WarmUpProgressively(1);
                if (!_variantCollection.isWarmedUp)
                {
                    RecordWarmupStepTime();
                    return false;
                }
            }

            string[] names = ShaderWarmupPolicy.CoreShaderNames;
            while (_warmedCoreIndex < names.Length)
            {
                // Resolving core shaders ensures Unity loads their shader blobs before first draw.
                if (Shader.Find(names[_warmedCoreIndex]) != null)
                {
                    _warmedShaderCount++;
                }
                _warmedCoreIndex++;
                if (_warmupWatch.Elapsed.TotalMilliseconds >= maxMilliseconds)
                {
                    RecordWarmupStepTime();
                    return false;
                }
            }

            RecordWarmupStepTime();
            _warmupComplete = true;
            return true;
        }

        private void RecordWarmupStepTime()
        {
            _warmupWatch.Stop();
            double ms = _warmupWatch.Elapsed.TotalMilliseconds;
            _warmupElapsedMs += ms;
            if (ms > _maxWarmupStepMs) _maxWarmupStepMs = ms;
        }

        /// <summary>
        /// Unpins stale planet-scoped assets, evicts all unreferenced entries, and triggers Unity unused-asset unload
        /// when at least one asset was evicted.
        /// </summary>
        /// <remarks>
        /// Pre: none (null sets unpin all entries in their domain).
        /// Post: returns total evicted count &gt;= 0.
        /// Side effects: mutates tracker; may invoke <see cref="Resources.UnloadUnusedAssets"/>.
        /// </remarks>
        public int TransitionPlanetScope(
            ICollection<string> keepPinnedCreatureLines,
            ICollection<string> keepPinnedMoveIds,
            ICollection<string> keepPinnedCharacterIds,
            bool triggerUnityUnload = true)
        {
            _tracker.SyncDomainPins(StreamAssetDomain.CreatureModel, keepPinnedCreatureLines);
            _tracker.SyncDomainPins(StreamAssetDomain.MoveVfx, keepPinnedMoveIds);
            _tracker.SyncDomainPins(StreamAssetDomain.CharacterModel, keepPinnedCharacterIds);
            _tracker.SyncDomainPins(StreamAssetDomain.Bgm, null);

            _evictionBuffer.Clear();
            int evicted = _tracker.EvictAllUnused(_evictionBuffer);
            if (evicted > 0 && triggerUnityUnload)
            {
                Resources.UnloadUnusedAssets();
            }
            return evicted;
        }

        /// <summary>Enforces the LRU cap for <paramref name="domain"/> and returns the number of evicted entries.</summary>
        /// <remarks>Pre: domain defined. Post: result &gt;= 0. Side effects: mutates tracker.</remarks>
        public int TrimDomain(StreamAssetDomain domain)
        {
            _domainEvictionBuffer.Clear();
            return _tracker.EvictOverBudget(domain, _domainEvictionBuffer);
        }
    }
}
