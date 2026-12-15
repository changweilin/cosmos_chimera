using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// On-demand chunked AssetBundle / Editor asset loader backed by <see cref="AssetStreamingCatalog"/>
    /// and <see cref="AssetStreamingRuntime"/> (P7-08).
    /// Loads creature GLB bundles per evolution line and move VFX bundles per move on first use,
    /// enforces LRU residency caps, and calls <see cref="AssetBundle.Unload"/> on eviction and planet transitions.
    /// </summary>
    /// <remarks>
    /// Pre: runtime non-null; catalog optional (null means all lookups return false).
    /// Post: tracks live bundle residency, cache hits, load latency, and frees all loaded bundles on Dispose.
    /// Side effects: loads/unloads Unity AssetBundles from <see cref="BundleRootDirectory"/> (or Editor AssetDatabase fallback).
    /// </remarks>
    public sealed class OnDemandAssetLoader : IDisposable
    {
        private sealed class LoadedBundle
        {
            public AssetBundle Bundle;
            public string BundleName;
        }

        private readonly AssetStreamingCatalog _catalog;
        private readonly AssetStreamingRuntime _runtime;
        private readonly string _bundleRootDirectory;
        private readonly bool _allowEditorAssetDatabaseFallback;

        private readonly Dictionary<string, LoadedBundle> _creatureBundles =
            new Dictionary<string, LoadedBundle>(StringComparer.Ordinal);
        private readonly Dictionary<(string, CreatureStage), CreatureModelEntry> _creatureEntries =
            new Dictionary<(string, CreatureStage), CreatureModelEntry>();
        private readonly Dictionary<string, LoadedBundle> _moveBundles =
            new Dictionary<string, LoadedBundle>(StringComparer.Ordinal);
        private readonly Dictionary<string, MoveVfxEntry> _moveEntries =
            new Dictionary<string, MoveVfxEntry>(StringComparer.Ordinal);

        private readonly List<string> _evictScratch = new List<string>(16);
        private readonly List<(StreamAssetDomain Domain, string Key)> _planetEvictScratch =
            new List<(StreamAssetDomain Domain, string Key)>(64);
        private readonly List<(string, CreatureStage)> _removeStageKeys = new List<(string, CreatureStage)>(8);
        private readonly Stopwatch _loadWatch = new Stopwatch();
        private bool _disposed;

        /// <summary>Creates an on-demand asset loader.</summary>
        /// <remarks>
        /// Pre: runtime non-null.
        /// Post: ready to serve creature GLB and move VFX requests on demand.
        /// Side effects: none.
        /// </remarks>
        public OnDemandAssetLoader(
            AssetStreamingCatalog catalog,
            AssetStreamingRuntime runtime,
            string bundleRootDirectory = null,
            bool allowEditorAssetDatabaseFallback = true)
        {
            Contract.Requires(runtime != null, "runtime must not be null");
            _catalog = catalog;
            _runtime = runtime;
            _bundleRootDirectory = string.IsNullOrEmpty(bundleRootDirectory)
                ? Path.Combine(Application.streamingAssetsPath, "AssetBundles")
                : bundleRootDirectory;
            _allowEditorAssetDatabaseFallback = allowEditorAssetDatabaseFallback;
        }

        /// <summary>Root directory where chunked AssetBundles are read from.</summary>
        public string BundleRootDirectory => _bundleRootDirectory;

        /// <summary>Underlying streaming runtime and LRU residency tracker.</summary>
        public AssetStreamingRuntime Runtime => _runtime;

        /// <summary>Number of cold loads performed from AssetBundle files.</summary>
        public int BundleLoadCount { get; private set; }

        /// <summary>Number of cold loads served via Editor AssetDatabase fallback.</summary>
        public int EditorFallbackLoadCount { get; private set; }

        /// <summary>Number of requests satisfied immediately from resident cache.</summary>
        public int CacheHitCount { get; private set; }

        /// <summary>Total number of entries evicted and unloaded via LRU or planet transition.</summary>
        public int TotalEvictedCount { get; private set; }

        /// <summary>Number of currently loaded native AssetBundles.</summary>
        public int LoadedBundleCount => _creatureBundles.Count + _moveBundles.Count;

        /// <summary>Peak estimated resident bytes observed across this loader's lifetime.</summary>
        public long PeakResidentBytes { get; private set; }

        /// <summary>Duration in milliseconds of the most recent cold load.</summary>
        public double LastColdLoadMs { get; private set; }

        /// <summary>Cumulative milliseconds spent in cold loads.</summary>
        public double TotalColdLoadMs { get; private set; }

        /// <summary>
        /// Acquires a creature GLB entry on demand for (<paramref name="lineId"/>, <paramref name="stage"/>),
        /// incrementing its residency ref-count. Caller must pair each true return with <see cref="ReleaseCreature"/>.
        /// </summary>
        /// <remarks>
        /// Pre: main thread; not disposed.
        /// Post: returns true and valid <paramref name="entry"/> iff catalog contains the stage and load succeeds.
        /// Side effects: may load an AssetBundle from disk, update residency tracker, and evict LRU entries over budget.
        /// </remarks>
        public bool TryAcquireCreature(string lineId, CreatureStage stage, out CreatureModelEntry entry, bool pinned = false)
        {
            entry = default;
            if (_disposed || _catalog == null || string.IsNullOrEmpty(lineId)) return false;
            if (!_catalog.TryFindCreature(lineId, stage, out CreatureStreamRecord rec)) return false;

            var cacheKey = (lineId, stage);
            if (_creatureEntries.TryGetValue(cacheKey, out CreatureModelEntry cached) && cached.modelPrefab != null)
            {
                CacheHitCount++;
                _runtime.Tracker.Acquire(StreamAssetDomain.CreatureModel, lineId, rec.estimatedBytes, pinned);
                RecordPeakBytes();
                entry = cached;
                return true;
            }

            _loadWatch.Restart();
            bool loaded = LoadCreatureFromSource(rec, out CreatureModelEntry created);
            _loadWatch.Stop();
            if (!loaded || created.modelPrefab == null) return false;

            LastColdLoadMs = _loadWatch.Elapsed.TotalMilliseconds;
            TotalColdLoadMs += LastColdLoadMs;

            _creatureEntries[cacheKey] = created;
            _runtime.Tracker.Acquire(StreamAssetDomain.CreatureModel, lineId, rec.estimatedBytes, pinned);
            RecordPeakBytes();
            TrimDomainInternal(StreamAssetDomain.CreatureModel);
            entry = created;
            return true;
        }

        /// <summary>Releases one reference to <paramref name="lineId"/> and trims over-budget LRU entries.</summary>
        /// <remarks>Pre: none. Post: ref-count decremented if resident. Side effects: may unload evicted AssetBundles.</remarks>
        public void ReleaseCreature(string lineId)
        {
            if (_disposed || string.IsNullOrEmpty(lineId)) return;
            _runtime.Tracker.Release(StreamAssetDomain.CreatureModel, lineId);
            TrimDomainInternal(StreamAssetDomain.CreatureModel);
        }

        /// <summary>
        /// Acquires a move VFX entry on demand for <paramref name="moveId"/>, incrementing its residency ref-count.
        /// </summary>
        /// <remarks>
        /// Pre: main thread; not disposed.
        /// Post: returns true and valid <paramref name="entry"/> iff indexed and load succeeds.
        /// Side effects: may load an AssetBundle from disk and evict over-budget LRU move VFX bundles.
        /// </remarks>
        public bool TryAcquireMoveVfx(string moveId, out MoveVfxEntry entry, bool pinned = false)
        {
            entry = default;
            if (_disposed || _catalog == null || string.IsNullOrEmpty(moveId)) return false;
            if (!_catalog.TryFindMoveVfx(moveId, out MoveVfxStreamRecord rec)) return false;

            if (_moveEntries.TryGetValue(moveId, out MoveVfxEntry cached) && cached.prefab != null)
            {
                CacheHitCount++;
                _runtime.Tracker.Acquire(StreamAssetDomain.MoveVfx, moveId, rec.estimatedBytes, pinned);
                RecordPeakBytes();
                entry = cached;
                return true;
            }

            _loadWatch.Restart();
            bool loaded = LoadMoveVfxFromSource(rec, out MoveVfxEntry created);
            _loadWatch.Stop();
            if (!loaded || created.prefab == null) return false;

            LastColdLoadMs = _loadWatch.Elapsed.TotalMilliseconds;
            TotalColdLoadMs += LastColdLoadMs;

            _moveEntries[moveId] = created;
            _runtime.Tracker.Acquire(StreamAssetDomain.MoveVfx, moveId, rec.estimatedBytes, pinned);
            RecordPeakBytes();
            TrimDomainInternal(StreamAssetDomain.MoveVfx);
            entry = created;
            return true;
        }

        /// <summary>Releases one reference to <paramref name="moveId"/> and trims over-budget LRU entries.</summary>
        /// <remarks>Pre: none. Post: ref-count decremented if resident. Side effects: may unload evicted AssetBundles.</remarks>
        public void ReleaseMoveVfx(string moveId)
        {
            if (_disposed || string.IsNullOrEmpty(moveId)) return;
            _runtime.Tracker.Release(StreamAssetDomain.MoveVfx, moveId);
            TrimDomainInternal(StreamAssetDomain.MoveVfx);
        }

        /// <summary>
        /// Unpins stale planet-scoped assets, evicts all zero-ref entries, unloads their native AssetBundles,
        /// and optionally triggers <see cref="Resources.UnloadUnusedAssets"/>.
        /// </summary>
        /// <remarks>
        /// Pre: main thread.
        /// Post: returns count of evicted entries &gt;= 0.
        /// Side effects: calls <see cref="AssetBundle.Unload"/> on evicted bundles and clears managed caches.
        /// </remarks>
        public int TransitionPlanetScope(
            ICollection<string> keepPinnedCreatureLines,
            ICollection<string> keepPinnedMoveIds,
            ICollection<string> keepPinnedCharacterIds,
            bool triggerUnityUnload = true)
        {
            if (_disposed) return 0;

            _runtime.Tracker.SyncDomainPins(StreamAssetDomain.CreatureModel, keepPinnedCreatureLines);
            _runtime.Tracker.SyncDomainPins(StreamAssetDomain.MoveVfx, keepPinnedMoveIds);
            _runtime.Tracker.SyncDomainPins(StreamAssetDomain.CharacterModel, keepPinnedCharacterIds);
            _runtime.Tracker.SyncDomainPins(StreamAssetDomain.Bgm, null);

            _planetEvictScratch.Clear();
            int evicted = _runtime.Tracker.EvictAllUnused(_planetEvictScratch);
            for (int i = 0; i < _planetEvictScratch.Count; i++)
            {
                UnloadDomainKey(_planetEvictScratch[i].Domain, _planetEvictScratch[i].Key);
            }

            TotalEvictedCount += evicted;
            if (evicted > 0 && triggerUnityUnload)
            {
                Resources.UnloadUnusedAssets();
            }

            return evicted;
        }

        /// <summary>Unloads all currently loaded AssetBundles and clears caches.</summary>
        /// <remarks>Pre: main thread. Post: LoadedBundleCount == 0. Side effects: calls AssetBundle.Unload(true).</remarks>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            foreach (KeyValuePair<string, LoadedBundle> kv in _creatureBundles)
            {
                if (kv.Value.Bundle != null) kv.Value.Bundle.Unload(true);
            }
            _creatureBundles.Clear();
            _creatureEntries.Clear();

            foreach (KeyValuePair<string, LoadedBundle> kv in _moveBundles)
            {
                if (kv.Value.Bundle != null) kv.Value.Bundle.Unload(true);
            }
            _moveBundles.Clear();
            _moveEntries.Clear();
        }

        private bool LoadCreatureFromSource(in CreatureStreamRecord rec, out CreatureModelEntry entry)
        {
            entry = default;
            string bundlePath = Path.Combine(_bundleRootDirectory, rec.bundleName);
            if (File.Exists(bundlePath))
            {
                if (!_creatureBundles.TryGetValue(rec.lineId, out LoadedBundle lb) || lb.Bundle == null)
                {
                    AssetBundle ab = AssetBundle.LoadFromFile(bundlePath);
                    if (ab == null) return false;
                    lb = new LoadedBundle { Bundle = ab, BundleName = rec.bundleName };
                    _creatureBundles[rec.lineId] = lb;
                    BundleLoadCount++;
                }

                GameObject prefab = lb.Bundle.LoadAsset<GameObject>(rec.assetPath);
                if (prefab == null)
                {
                    string fileName = Path.GetFileNameWithoutExtension(rec.assetPath);
                    prefab = lb.Bundle.LoadAsset<GameObject>(fileName);
                }
                if (prefab == null) return false;

                UnityEngine.Object[] subAssets = lb.Bundle.LoadAssetWithSubAssets(rec.assetPath);
                ExtractCreatureClips(subAssets,
                    out AnimationClip idle, out AnimationClip walk, out AnimationClip run,
                    out AnimationClip crouch, out AnimationClip jump, out AnimationClip attack,
                    out AnimationClip cast, out AnimationClip guard, out AnimationClip roll,
                    out AnimationClip down);

                entry = new CreatureModelEntry(
                    rec.lineId, rec.stage, prefab,
                    idle, walk, run, crouch, jump, attack, cast, guard, roll, down,
                    rec.naturalHeightM, rec.naturalMinY);
                return true;
            }

#if UNITY_EDITOR
            if (_allowEditorAssetDatabaseFallback)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(rec.assetPath);
                if (prefab == null) return false;
                EditorFallbackLoadCount++;
                UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(rec.assetPath);
                ExtractCreatureClips(subAssets,
                    out AnimationClip idle, out AnimationClip walk, out AnimationClip run,
                    out AnimationClip crouch, out AnimationClip jump, out AnimationClip attack,
                    out AnimationClip cast, out AnimationClip guard, out AnimationClip roll,
                    out AnimationClip down);

                entry = new CreatureModelEntry(
                    rec.lineId, rec.stage, prefab,
                    idle, walk, run, crouch, jump, attack, cast, guard, roll, down,
                    rec.naturalHeightM, rec.naturalMinY);
                return true;
            }
#endif
            return false;
        }

        private bool LoadMoveVfxFromSource(in MoveVfxStreamRecord rec, out MoveVfxEntry entry)
        {
            entry = default;
            string bundlePath = Path.Combine(_bundleRootDirectory, rec.bundleName);
            if (File.Exists(bundlePath))
            {
                if (!_moveBundles.TryGetValue(rec.moveId, out LoadedBundle lb) || lb.Bundle == null)
                {
                    AssetBundle ab = AssetBundle.LoadFromFile(bundlePath);
                    if (ab == null) return false;
                    lb = new LoadedBundle { Bundle = ab, BundleName = rec.bundleName };
                    _moveBundles[rec.moveId] = lb;
                    BundleLoadCount++;
                }

                GameObject prefab = lb.Bundle.LoadAsset<GameObject>(rec.assetPath);
                if (prefab == null)
                {
                    string fileName = Path.GetFileNameWithoutExtension(rec.assetPath);
                    prefab = lb.Bundle.LoadAsset<GameObject>(fileName);
                }
                if (prefab == null) return false;

                AnimationClip clip = FindFirstClip(lb.Bundle.LoadAssetWithSubAssets(rec.assetPath));
                entry = new MoveVfxEntry(
                    rec.moveId, prefab, clip, rec.durationSec, rec.baseRangeM, rec.archetype,
                    rec.scaleXS, rec.scaleS, rec.scaleM, rec.scaleL, rec.scaleXL, rec.scalePlayer);
                return true;
            }

#if UNITY_EDITOR
            if (_allowEditorAssetDatabaseFallback)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(rec.assetPath);
                if (prefab == null) return false;
                EditorFallbackLoadCount++;
                AnimationClip clip = FindFirstClip(AssetDatabase.LoadAllAssetsAtPath(rec.assetPath));
                entry = new MoveVfxEntry(
                    rec.moveId, prefab, clip, rec.durationSec, rec.baseRangeM, rec.archetype,
                    rec.scaleXS, rec.scaleS, rec.scaleM, rec.scaleL, rec.scaleXL, rec.scalePlayer);
                return true;
            }
#endif
            return false;
        }

        private void TrimDomainInternal(StreamAssetDomain domain)
        {
            _evictScratch.Clear();
            int evicted = _runtime.Tracker.EvictOverBudget(domain, _evictScratch);
            for (int i = 0; i < _evictScratch.Count; i++)
            {
                UnloadDomainKey(domain, _evictScratch[i]);
            }

            TotalEvictedCount += evicted;
        }

        private void UnloadDomainKey(StreamAssetDomain domain, string key)
        {
            if (domain == StreamAssetDomain.CreatureModel)
            {
                _removeStageKeys.Clear();
                foreach (KeyValuePair<(string, CreatureStage), CreatureModelEntry> kv in _creatureEntries)
                {
                    if (string.Equals(kv.Key.Item1, key, StringComparison.Ordinal))
                    {
                        _removeStageKeys.Add(kv.Key);
                    }
                }
                for (int i = 0; i < _removeStageKeys.Count; i++)
                {
                    _creatureEntries.Remove(_removeStageKeys[i]);
                }

                if (_creatureBundles.TryGetValue(key, out LoadedBundle lb))
                {
                    if (lb.Bundle != null) lb.Bundle.Unload(true);
                    _creatureBundles.Remove(key);
                }
            }
            else if (domain == StreamAssetDomain.MoveVfx)
            {
                _moveEntries.Remove(key);
                if (_moveBundles.TryGetValue(key, out LoadedBundle lb))
                {
                    if (lb.Bundle != null) lb.Bundle.Unload(true);
                    _moveBundles.Remove(key);
                }
            }
        }

        private void RecordPeakBytes()
        {
            long current = _runtime.Tracker.TotalEstimatedBytes;
            if (current > PeakResidentBytes) PeakResidentBytes = current;
        }

        private static void ExtractCreatureClips(
            UnityEngine.Object[] assets,
            out AnimationClip idle, out AnimationClip walk, out AnimationClip run,
            out AnimationClip crouch, out AnimationClip jump, out AnimationClip attack,
            out AnimationClip cast, out AnimationClip guard, out AnimationClip roll,
            out AnimationClip down)
        {
            idle = walk = run = crouch = jump = attack = cast = guard = roll = down = null;
            if (assets == null) return;
            for (int i = 0; i < assets.Length; i++)
            {
                if (!(assets[i] is AnimationClip clip) || clip.legacy ||
                    clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                {
                    continue;
                }

                string key = CreatureAnimTable.ResolveClipSlotKey(clip.name);
                switch (key)
                {
                    case "idle": idle ??= clip; break;
                    case "walk": walk ??= clip; break;
                    case "run": run ??= clip; break;
                    case "crouch": crouch ??= clip; break;
                    case "jump": jump ??= clip; break;
                    case "attack": attack ??= clip; break;
                    case "cast": cast ??= clip; break;
                    case "guard": guard ??= clip; break;
                    case "roll": roll ??= clip; break;
                    case "down": down ??= clip; break;
                }
            }
        }

        private static AnimationClip FindFirstClip(UnityEngine.Object[] assets)
        {
            if (assets == null) return null;
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is AnimationClip clip && !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                {
                    return clip;
                }
            }

            return null;
        }
    }
}
