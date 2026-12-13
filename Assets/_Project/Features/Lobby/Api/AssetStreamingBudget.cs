using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Lobby
{
    /// <summary>Asset category managed by the on-demand residency tracker (P7-08).</summary>
    /// <remarks>Pre: none. Post: stable enum values. Side effects: none.</remarks>
    public enum StreamAssetDomain
    {
        CreatureModel = 0,
        MoveVfx = 1,
        CharacterModel = 2,
        Bgm = 3,
        WorldProp = 4,
    }

    /// <summary>Per-preset memory and resident asset count caps (P7-08).</summary>
    /// <remarks>Pre: obtained from <see cref="AssetResidencyBudget.For"/>. Post: immutable. Side effects: none.</remarks>
    public readonly struct AssetResidencyBudget
    {
        /// <summary>Creates a validated asset residency budget.</summary>
        /// <remarks>
        /// Pre: all caps &gt; 0; softMemoryBudgetBytes &gt;= 64 * 1024 * 1024.
        /// Post: immutable budget with all caps populated.
        /// Side effects: none.
        /// </remarks>
        public AssetResidencyBudget(
            int maxCreatureModels,
            int maxMoveVfx,
            int maxCharacterModels,
            int maxBgmClips,
            int maxWorldProps,
            long softMemoryBudgetBytes)
        {
            Contract.Requires(maxCreatureModels > 0, "maxCreatureModels must be positive");
            Contract.Requires(maxMoveVfx > 0, "maxMoveVfx must be positive");
            Contract.Requires(maxCharacterModels > 0, "maxCharacterModels must be positive");
            Contract.Requires(maxBgmClips > 0, "maxBgmClips must be positive");
            Contract.Requires(maxWorldProps > 0, "maxWorldProps must be positive");
            Contract.Requires(softMemoryBudgetBytes >= 64L * 1024 * 1024, "softMemoryBudgetBytes must be >= 64 MiB");

            MaxCreatureModels = maxCreatureModels;
            MaxMoveVfx = maxMoveVfx;
            MaxCharacterModels = maxCharacterModels;
            MaxBgmClips = maxBgmClips;
            MaxWorldProps = maxWorldProps;
            SoftMemoryBudgetBytes = softMemoryBudgetBytes;
        }

        /// <summary>Maximum concurrently resident creature GLB models.</summary>
        public int MaxCreatureModels { get; }

        /// <summary>Maximum concurrently resident move VFX FBX assets.</summary>
        public int MaxMoveVfx { get; }

        /// <summary>Maximum concurrently resident 3D character models.</summary>
        public int MaxCharacterModels { get; }

        /// <summary>Maximum concurrently resident BGM clips.</summary>
        public int MaxBgmClips { get; }

        /// <summary>Maximum concurrently resident world prop override models.</summary>
        public int MaxWorldProps { get; }

        /// <summary>Soft total estimated byte cap across all domains before LRU eviction triggers.</summary>
        public long SoftMemoryBudgetBytes { get; }

        /// <summary>Returns the maximum resident item cap for <paramref name="domain"/>.</summary>
        /// <remarks>Pre: domain defined. Post: result &gt; 0. Side effects: none.</remarks>
        public int CapFor(StreamAssetDomain domain) => domain switch
        {
            StreamAssetDomain.CreatureModel => MaxCreatureModels,
            StreamAssetDomain.MoveVfx => MaxMoveVfx,
            StreamAssetDomain.CharacterModel => MaxCharacterModels,
            StreamAssetDomain.Bgm => MaxBgmClips,
            StreamAssetDomain.WorldProp => MaxWorldProps,
            _ => MaxWorldProps,
        };

        /// <summary>Returns the default residency budget tuned for <paramref name="preset"/>.</summary>
        /// <remarks>Pre: preset defined. Post: valid budget sized for target hardware RAM. Side effects: none.</remarks>
        public static AssetResidencyBudget For(PerformancePreset preset) => preset switch
        {
            // Steam Deck shares 16 GiB unified RAM between CPU and GPU; cap resident streamed assets conservatively.
            PerformancePreset.SteamDeck800p => new AssetResidencyBudget(
                maxCreatureModels: 24,
                maxMoveVfx: 32,
                maxCharacterModels: 12,
                maxBgmClips: 4,
                maxWorldProps: 48,
                softMemoryBudgetBytes: 512L * 1024 * 1024),
            PerformancePreset.LowSpec => new AssetResidencyBudget(
                maxCreatureModels: 16,
                maxMoveVfx: 24,
                maxCharacterModels: 8,
                maxBgmClips: 2,
                maxWorldProps: 32,
                softMemoryBudgetBytes: 384L * 1024 * 1024),
            _ => new AssetResidencyBudget(
                maxCreatureModels: 48,
                maxMoveVfx: 64,
                maxCharacterModels: 20,
                maxBgmClips: 8,
                maxWorldProps: 96,
                softMemoryBudgetBytes: 1024L * 1024 * 1024),
        };
    }

    /// <summary>Pure-C# LRU residency tracker for on-demand asset streaming across planets and parties (P7-08).</summary>
    /// <remarks>
    /// Pre: constructed with a valid <see cref="AssetResidencyBudget"/>.
    /// Post: tracks resident keys, ref-counts, pinned entries, and deterministic LRU eviction candidates.
    /// Side effects: mutates internal residency state only (no UnityEngine I/O).
    /// </remarks>
    public sealed class AssetResidencyTracker
    {
        private struct Entry
        {
            public StreamAssetDomain Domain;
            public string Key;
            public long EstimatedBytes;
            public int RefCount;
            public bool Pinned;
            public long LastTouchSeq;
        }

        private readonly Dictionary<(StreamAssetDomain, string), Entry> _entries =
            new Dictionary<(StreamAssetDomain, string), Entry>();
        private readonly List<(StreamAssetDomain, string)> _scratchKeys = new List<(StreamAssetDomain, string)>();
        private AssetResidencyBudget _budget;
        private long _seq;
        private long _totalBytes;

        /// <summary>Creates a residency tracker with <paramref name="budget"/>.</summary>
        /// <remarks>Pre: valid budget. Post: empty tracker. Side effects: none.</remarks>
        public AssetResidencyTracker(AssetResidencyBudget budget)
        {
            _budget = budget;
        }

        /// <summary>Active residency budget.</summary>
        public AssetResidencyBudget Budget => _budget;

        /// <summary>Total estimated resident bytes across all domains.</summary>
        public long TotalEstimatedBytes => _totalBytes;

        /// <summary>Total resident entries across all domains.</summary>
        public int TotalCount => _entries.Count;

        /// <summary>Updates the active residency budget (e.g. when hardware preset changes).</summary>
        /// <remarks>Pre: valid budget. Post: Budget == budget. Side effects: updates internal budget; caller invokes eviction.</remarks>
        public void SetBudget(AssetResidencyBudget budget)
        {
            _budget = budget;
        }

        /// <summary>Returns the number of resident entries in <paramref name="domain"/>.</summary>
        /// <remarks>Pre: none. Post: result &gt;= 0. Side effects: none.</remarks>
        public int CountInDomain(StreamAssetDomain domain)
        {
            int count = 0;
            foreach (KeyValuePair<(StreamAssetDomain, string), Entry> kv in _entries)
            {
                if (kv.Key.Item1 == domain) count++;
            }
            return count;
        }

        /// <summary>Returns true if (<paramref name="domain"/>, <paramref name="key"/>) is currently resident.</summary>
        /// <remarks>Pre: key non-empty. Post: pure lookup. Side effects: none.</remarks>
        public bool IsResident(StreamAssetDomain domain, string key)
        {
            Contract.Requires(!string.IsNullOrEmpty(key), "key must be non-empty");
            return _entries.ContainsKey((domain, key));
        }

        /// <summary>Marks an asset as acquired/resident, incrementing its reference count and updating LRU order.</summary>
        /// <remarks>
        /// Pre: key non-empty; estimatedBytes &gt;= 0.
        /// Post: <see cref="IsResident"/> is true; ref-count incremented; TotalEstimatedBytes updated on first insert.
        /// Side effects: mutates residency table.
        /// </remarks>
        public void Acquire(StreamAssetDomain domain, string key, long estimatedBytes, bool pinned = false)
        {
            Contract.Requires(!string.IsNullOrEmpty(key), "key must be non-empty");
            Contract.Requires(estimatedBytes >= 0, "estimatedBytes must be non-negative");

            var id = (domain, key);
            _seq++;
            if (_entries.TryGetValue(id, out Entry existing))
            {
                existing.RefCount++;
                existing.Pinned |= pinned;
                existing.LastTouchSeq = _seq;
                if (estimatedBytes > existing.EstimatedBytes)
                {
                    _totalBytes += estimatedBytes - existing.EstimatedBytes;
                    existing.EstimatedBytes = estimatedBytes;
                }
                _entries[id] = existing;
                return;
            }

            _entries[id] = new Entry
            {
                Domain = domain,
                Key = key,
                EstimatedBytes = estimatedBytes,
                RefCount = 1,
                Pinned = pinned,
                LastTouchSeq = _seq,
            };
            _totalBytes += estimatedBytes;
        }

        /// <summary>Decrements the reference count of a resident asset (keeps it cached until evicted).</summary>
        /// <remarks>
        /// Pre: key non-empty.
        /// Post: ref-count decremented (clamped at 0) if present.
        /// Side effects: mutates residency table.
        /// </remarks>
        public void Release(StreamAssetDomain domain, string key)
        {
            Contract.Requires(!string.IsNullOrEmpty(key), "key must be non-empty");
            var id = (domain, key);
            if (!_entries.TryGetValue(id, out Entry existing)) return;
            if (existing.RefCount > 0) existing.RefCount--;
            existing.LastTouchSeq = ++_seq;
            _entries[id] = existing;
        }

        /// <summary>Sets or clears the pinned flag on a resident asset (pinned assets are immune to eviction).</summary>
        /// <remarks>Pre: key non-empty. Post: pin flag updated if resident. Side effects: mutates residency table.</remarks>
        public void SetPinned(StreamAssetDomain domain, string key, bool pinned)
        {
            Contract.Requires(!string.IsNullOrEmpty(key), "key must be non-empty");
            var id = (domain, key);
            if (!_entries.TryGetValue(id, out Entry existing)) return;
            existing.Pinned = pinned;
            existing.LastTouchSeq = ++_seq;
            _entries[id] = existing;
        }

        /// <summary>Unpins all resident entries in <paramref name="domain"/> whose keys are not in <paramref name="keepPinned"/>.</summary>
        /// <remarks>
        /// Pre: none (null keepPinned unpins every entry in domain).
        /// Post: entries outside keepPinned have Pinned == false.
        /// Side effects: mutates residency table (reuses internal scratch list).
        /// </remarks>
        public void SyncDomainPins(StreamAssetDomain domain, ICollection<string> keepPinned)
        {
            _scratchKeys.Clear();
            foreach (KeyValuePair<(StreamAssetDomain, string), Entry> kv in _entries)
            {
                if (kv.Key.Item1 == domain) _scratchKeys.Add(kv.Key);
            }

            for (int i = 0; i < _scratchKeys.Count; i++)
            {
                (StreamAssetDomain, string) id = _scratchKeys[i];
                Entry entry = _entries[id];
                bool shouldPin = keepPinned != null && keepPinned.Contains(id.Item2);
                if (entry.Pinned != shouldPin)
                {
                    entry.Pinned = shouldPin;
                    _entries[id] = entry;
                }
            }
        }

        /// <summary>
        /// Evicts least-recently-used unpinned zero-ref entries in <paramref name="domain"/> until both the domain
        /// count cap and the global soft byte cap are satisfied (or no eligible entries remain).
        /// </summary>
        /// <remarks>
        /// Pre: outEvicted non-null.
        /// Post: evicted keys appended to <paramref name="outEvicted"/> and removed from tracker; TotalEstimatedBytes &gt;= 0.
        /// Side effects: removes evicted entries from tracker; mutates <paramref name="outEvicted"/>.
        /// </remarks>
        public int EvictOverBudget(StreamAssetDomain domain, List<string> outEvicted)
        {
            Contract.Requires(outEvicted != null, "outEvicted must not be null");
            int cap = _budget.CapFor(domain);
            int evictedCount = 0;

            while (CountInDomain(domain) > cap || _totalBytes > _budget.SoftMemoryBudgetBytes)
            {
                if (!TryFindLruEvictable(domain, out (StreamAssetDomain, string) victim))
                {
                    break;
                }

                Entry removed = _entries[victim];
                _entries.Remove(victim);
                _totalBytes -= removed.EstimatedBytes;
                if (_totalBytes < 0) _totalBytes = 0;
                outEvicted.Add(removed.Key);
                evictedCount++;
            }

            return evictedCount;
        }

        /// <summary>Evicts all unpinned zero-ref entries across every domain (used on planet transitions).</summary>
        /// <remarks>
        /// Pre: outEvicted non-null.
        /// Post: every unpinned RefCount == 0 entry removed and reported in <paramref name="outEvicted"/>.
        /// Side effects: removes entries from tracker; mutates <paramref name="outEvicted"/>.
        /// </remarks>
        public int EvictAllUnused(List<(StreamAssetDomain Domain, string Key)> outEvicted)
        {
            Contract.Requires(outEvicted != null, "outEvicted must not be null");
            _scratchKeys.Clear();
            foreach (KeyValuePair<(StreamAssetDomain, string), Entry> kv in _entries)
            {
                if (!kv.Value.Pinned && kv.Value.RefCount == 0)
                {
                    _scratchKeys.Add(kv.Key);
                }
            }

            for (int i = 0; i < _scratchKeys.Count; i++)
            {
                (StreamAssetDomain, string) id = _scratchKeys[i];
                Entry removed = _entries[id];
                _entries.Remove(id);
                _totalBytes -= removed.EstimatedBytes;
                outEvicted.Add(id);
            }

            if (_totalBytes < 0) _totalBytes = 0;
            return _scratchKeys.Count;
        }

        private bool TryFindLruEvictable(StreamAssetDomain domain, out (StreamAssetDomain, string) victim)
        {
            bool found = false;
            long oldest = long.MaxValue;
            victim = default;

            foreach (KeyValuePair<(StreamAssetDomain, string), Entry> kv in _entries)
            {
                Entry e = kv.Value;
                if (e.Domain != domain || e.Pinned || e.RefCount > 0) continue;
                if (!found || e.LastTouchSeq < oldest)
                {
                    found = true;
                    oldest = e.LastTouchSeq;
                    victim = kv.Key;
                }
            }

            return found;
        }
    }

    /// <summary>Shared policy for runtime shader warmup and build-time shader variant stripping (P7-08).</summary>
    /// <remarks>Pre: none. Post: pure static metadata and predicates. Side effects: none.</remarks>
    public static class ShaderWarmupPolicy
    {
        /// <summary>Core custom shaders pre-warmed before entering a planet run to avoid first-cast PSO hitches.</summary>
        public static readonly string[] CoreShaderNames =
        {
            "Cosmimera/ToonTerrain",
            "Cosmimera/ToonScenery",
            "Cosmimera/ToonOutlined",
            "Cosmimera/ToonWater",
            "Cosmimera/ToonRoad",
            "Cosmimera/VolumetricShafts",
            "Cosmimera/LightShaft",
            "Cosmimera/HomesteadHologram",
        };

        /// <summary>URP/Unity keywords unused by Cosmimera's procedural spherical world that are safe to strip in builds.</summary>
        private static readonly HashSet<string> StripKeywords = new HashSet<string>(StringComparer.Ordinal)
        {
            "DEBUG_DISPLAY",
            "LIGHTMAP_ON",
            "DIRLIGHTMAP_COMBINED",
            "DYNAMICLIGHTMAP_ON",
            "LIGHTMAP_SHADOW_MIXING",
            "SHADOWS_SHADOWMASK",
            "_DETAIL_MULX2",
            "_PARALLAXMAP",
            "FOG_LINEAR",
            "FOG_EXP",
            "FOG_EXP2",
        };

        /// <summary>Returns true if a shader variant carrying <paramref name="keyword"/> should be stripped in release builds.</summary>
        /// <remarks>Pre: none. Post: pure predicate; false for null/empty. Side effects: none.</remarks>
        public static bool ShouldStripKeyword(string keyword) =>
            !string.IsNullOrEmpty(keyword) && StripKeywords.Contains(keyword);
    }
}
