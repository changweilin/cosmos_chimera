using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using UnityEngine;
using UnityEngine.Rendering;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Content domain of an imported GLB override under <c>Assets/_Project/Art/WorldProps/</c> (P1-16).
    /// </summary>
    /// <remarks>Pre: none. Post: stable values (serialized into AssetOverrideTable). Side effects: none.</remarks>
    public enum AssetDomain
    {
        /// <summary>Trees, shrubs, rocks, spires and understory flora.</summary>
        FloraRocks = 0,
        /// <summary>Modular dungeon wall/pillar/prop kits.</summary>
        DungeonWalls = 1,
        /// <summary>Planet wonder landmarks.</summary>
        Landmarks = 2,
        /// <summary>Equipment slot models (P1-17e).</summary>
        Gear = 3,
        /// <summary>Field crops and soil bed.</summary>
        Crops = 4,
        /// <summary>Settlement architecture buildings.</summary>
        Settlements = 5,
        /// <summary>Modular vehicles and transport mounts (AG-04).</summary>
        Vehicles = 6,
    }

    /// <summary>
    /// One registered imported GLB override entry keyed by (domain, key, regionHint, eraHint, lodLevel).
    /// </summary>
    /// <remarks>Pre: populated by AssetOverrideTableBuilder or tests. Post: immutable at runtime. Side effects: none.</remarks>
    [Serializable]
    public struct AssetOverrideEntry
    {
        public AssetDomain domain;
        public string key;
        public string regionHint;
        public string eraHint;
        public int lodLevel;
        public GameObject prefab;
        public float naturalHeightM;
        public float naturalRadiusM;
        public float naturalMinY;

        /// <summary>Creates an override entry.</summary>
        /// <remarks>
        /// Pre: key non-empty; lodLevel &gt;= 0; naturalHeightM &gt;= 0; naturalRadiusM &gt;= 0.
        /// Post: fields set; null/empty regionHint or eraHint normalized to "any".
        /// Side effects: none.
        /// </remarks>
        public AssetOverrideEntry(
            AssetDomain domain,
            string key,
            string regionHint,
            string eraHint,
            int lodLevel,
            GameObject prefab,
            float naturalHeightM,
            float naturalRadiusM,
            float naturalMinY)
        {
            Contract.Requires(!string.IsNullOrEmpty(key), "key must be non-empty");
            Contract.Requires(lodLevel >= 0, "lodLevel must be >= 0");
            Contract.Requires(naturalHeightM >= 0f && naturalRadiusM >= 0f, "natural dimensions must be >= 0");
            this.domain = domain;
            this.key = key;
            this.regionHint = string.IsNullOrEmpty(regionHint) ? AssetOverrideTable.AnyHint : regionHint;
            this.eraHint = string.IsNullOrEmpty(eraHint) ? AssetOverrideTable.AnyHint : eraHint;
            this.lodLevel = lodLevel;
            this.prefab = prefab;
            this.naturalHeightM = naturalHeightM;
            this.naturalRadiusM = naturalRadiusM;
            this.naturalMinY = naturalMinY;
        }
    }

    /// <summary>
    /// Resolves imported GLB art overrides before falling back to procedural mesh generators (P1-16, PROC-02).
    /// </summary>
    /// <remarks>
    /// Pre: implementations must be deterministic for identical inputs so all clients render the same overrides.
    /// Post: returns true and populates entry iff a matching override exists; false triggers procedural fallback.
    /// Side effects: none.
    /// </remarks>
    public interface IAssetMeshProvider
    {
        /// <summary>Resolves the highest-priority override for the given key, region, era and LOD level.</summary>
        /// <remarks>
        /// Pre: lodLevel &gt;= 0.
        /// Post: resolution order is (1) exact region+era, (2) exact region + "any" era, (3) "any" region + exact era,
        ///       (4) "any" region + "any" era. Returns false when key is null/empty or no match exists.
        /// Side effects: none.
        /// </remarks>
        bool TryResolve(AssetDomain domain, string key, string regionHint, string eraHint, int lodLevel,
            out AssetOverrideEntry entry);

        /// <summary>Deterministically resolves one override among all matching variants at the highest matching tier.</summary>
        /// <remarks>
        /// Pre: lodLevel &gt;= 0.
        /// Post: identical (domain, key, regionHint, eraHint, lodLevel, hash) always selects the same entry.
        /// Side effects: none.
        /// </remarks>
        bool TryResolveVariant(AssetDomain domain, string key, string regionHint, string eraHint, int lodLevel,
            uint hash, out AssetOverrideEntry entry);
    }

    /// <summary>
    /// ScriptableObject catalog of imported GLB overrides under <c>Assets/_Project/Art/WorldProps/</c> (P1-16).
    /// </summary>
    /// <remarks>
    /// Pre: populated by AssetOverrideTableBuilder (or SetEntries in tests).
    /// Post: implements IAssetMeshProvider with O(1) bucketed lookup and zero per-query heap allocation.
    /// Side effects: builds an internal lookup index lazily on first query.
    /// </remarks>
    public sealed class AssetOverrideTable : ScriptableObject, IAssetMeshProvider
    {
        /// <summary>Wildcard value for regionHint and eraHint.</summary>
        /// <remarks>Pre: none. Post: constant "any". Side effects: none.</remarks>
        public const string AnyHint = "any";

        [SerializeField] private List<AssetOverrideEntry> entries = new List<AssetOverrideEntry>();

        private Dictionary<(AssetDomain, string), List<int>> _index;

        /// <summary>All registered override entries.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<AssetOverrideEntry> Entries => entries;

        /// <inheritdoc />
        public bool TryResolve(AssetDomain domain, string key, string regionHint, string eraHint, int lodLevel,
            out AssetOverrideEntry entry) =>
            TryResolveVariant(domain, key, regionHint, eraHint, lodLevel, 0u, out entry);

        /// <inheritdoc />
        public bool TryResolveVariant(AssetDomain domain, string key, string regionHint, string eraHint, int lodLevel,
            uint hash, out AssetOverrideEntry entry)
        {
            Contract.Requires(lodLevel >= 0, "lodLevel must be >= 0");
            entry = default;
            if (string.IsNullOrEmpty(key) || entries == null || entries.Count == 0)
            {
                return false;
            }

            EnsureIndex();
            if (!_index.TryGetValue((domain, key.ToLowerInvariant()), out List<int> bucket) || bucket.Count == 0)
            {
                return false;
            }

            string region = NormalizeHint(regionHint);
            string era = NormalizeHint(eraHint);

            // 4-tier priority per procedural_override_contract.json:
            // Tier 0: exact region + exact era
            // Tier 1: exact region + any era
            // Tier 2: any region + exact era
            // Tier 3: any region + any era
            int bestTier = int.MaxValue;
            int matchCount = 0;

            for (int i = 0; i < bucket.Count; i++)
            {
                AssetOverrideEntry candidate = entries[bucket[i]];
                if (candidate.lodLevel != lodLevel)
                {
                    continue;
                }

                int tier = MatchTier(candidate.regionHint, candidate.eraHint, region, era);
                if (tier < 0)
                {
                    continue;
                }

                if (tier < bestTier)
                {
                    bestTier = tier;
                    matchCount = 1;
                }
                else if (tier == bestTier)
                {
                    matchCount++;
                }
            }

            if (matchCount == 0)
            {
                return false;
            }

            int pick = (int)(hash % (uint)matchCount);
            int seen = 0;
            for (int i = 0; i < bucket.Count; i++)
            {
                AssetOverrideEntry candidate = entries[bucket[i]];
                if (candidate.lodLevel != lodLevel)
                {
                    continue;
                }

                if (MatchTier(candidate.regionHint, candidate.eraHint, region, era) == bestTier)
                {
                    if (seen == pick)
                    {
                        entry = candidate;
                        return true;
                    }

                    seen++;
                }
            }

            return false;
        }

        /// <summary>
        /// Instantiates a visual-only GLB override under <paramref name="parent"/>, scaled to <paramref name="targetHeightM"/>
        /// and grounded at local Y = 0. Colliders on the imported prefab are removed so rule-layer colliders remain authoritative.
        /// </summary>
        /// <remarks>
        /// Pre: entry.prefab != null; parent != null; targetHeightM &gt; 0.
        /// Post: returns instantiated child GameObject named <paramref name="name"/> with zero colliders and probe/motion overhead disabled.
        /// Side effects: allocates a GameObject hierarchy under parent.
        /// </remarks>
        public static GameObject InstantiateVisual(in AssetOverrideEntry entry, Transform parent, string name,
            float targetHeightM, float maxFootprintRadiusM = 0f, string activeChildNode = null)
        {
            Contract.Requires(entry.prefab != null, "entry.prefab must be non-null");
            Contract.Requires(parent != null, "parent must be non-null");
            Contract.Requires(targetHeightM > 0f, "targetHeightM must be > 0");

            GameObject instance = UnityEngine.Object.Instantiate(entry.prefab, parent, false);
            instance.name = string.IsNullOrEmpty(name) ? "Model" : name;

            if (!string.IsNullOrEmpty(activeChildNode))
            {
                ActivateOnlyNamedStage(instance.transform, activeChildNode);
            }

            float scale = entry.naturalHeightM > 0.001f ? targetHeightM / entry.naturalHeightM : 1f;
            if (maxFootprintRadiusM > 0f && entry.naturalRadiusM > 0.001f)
            {
                float maxScaleByRadius = maxFootprintRadiusM / entry.naturalRadiusM;
                if (scale > maxScaleByRadius)
                {
                    scale = maxScaleByRadius;
                }
            }

            // Preserve authored root localScale (required by KHR_mesh_quantization GLBs, e.g. AG-02/AG-04).
            instance.transform.localScale = Vector3.Scale(entry.prefab.transform.localScale, Vector3.one * scale);
            instance.transform.localPosition = new Vector3(0f, -entry.naturalMinY * scale, 0f);
            instance.transform.localRotation = Quaternion.identity;

            // Rule-layer colliders on parent remain the single source of truth for blocking/destruction.
            Collider[] colliders = instance.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                if (Application.isPlaying)
                {
                    UnityEngine.Object.Destroy(colliders[i]);
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(colliders[i]);
                }
            }

            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            }

            return instance;
        }

        /// <summary>Replaces all entries and rebuilds the lookup index (editor and EditMode tests).</summary>
        /// <remarks>Pre: none. Post: Entries reflects newEntries; index invalidated. Side effects: mutates table.</remarks>
        public void SetEntries(List<AssetOverrideEntry> newEntries)
        {
            entries = newEntries ?? new List<AssetOverrideEntry>();
            _index = null;
        }

        private void EnsureIndex()
        {
            if (_index != null)
            {
                return;
            }

            _index = new Dictionary<(AssetDomain, string), List<int>>(entries.Count);
            for (int i = 0; i < entries.Count; i++)
            {
                string rawKey = entries[i].key;
                if (string.IsNullOrEmpty(rawKey))
                {
                    continue;
                }

                var bucketKey = (entries[i].domain, rawKey.ToLowerInvariant());
                if (!_index.TryGetValue(bucketKey, out List<int> list))
                {
                    list = new List<int>(2);
                    _index[bucketKey] = list;
                }

                list.Add(i);
            }
        }

        private static string NormalizeHint(string hint)
        {
            if (string.IsNullOrEmpty(hint))
            {
                return AnyHint;
            }

            int dot = hint.LastIndexOf('.');
            string clean = dot >= 0 && dot + 1 < hint.Length ? hint.Substring(dot + 1) : hint;
            return clean.Trim();
        }

        private static int MatchTier(string entryRegion, string entryEra, string queryRegion, string queryEra)
        {
            string er = NormalizeHint(entryRegion);
            string ee = NormalizeHint(entryEra);

            bool erAny = string.Equals(er, AnyHint, StringComparison.OrdinalIgnoreCase);
            bool eeAny = string.Equals(ee, AnyHint, StringComparison.OrdinalIgnoreCase);
            bool qrAny = string.Equals(queryRegion, AnyHint, StringComparison.OrdinalIgnoreCase);
            bool qeAny = string.Equals(queryEra, AnyHint, StringComparison.OrdinalIgnoreCase);

            bool regionExact = !erAny && !qrAny && MatchesHintToken(er, queryRegion);
            bool eraExact = !eeAny && !qeAny && MatchesHintToken(ee, queryEra);

            bool regionOk = regionExact || erAny;
            bool eraOk = eraExact || eeAny;
            if (!regionOk || !eraOk)
            {
                return -1;
            }

            if (regionExact && eraExact) return 0;
            if (regionExact && eeAny) return 1;
            if (erAny && eraExact) return 2;
            return 3;
        }

        // Supports slash-delimited contract hints like "Medieval/Fantasy" without heap allocations.
        private static bool MatchesHintToken(string entryHint, string queryToken)
        {
            if (string.Equals(entryHint, queryToken, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            int start = 0;
            while (start < entryHint.Length)
            {
                int slash = entryHint.IndexOf('/', start);
                int len = slash < 0 ? entryHint.Length - start : slash - start;
                if (len == queryToken.Length &&
                    string.Compare(entryHint, start, queryToken, 0, len, StringComparison.OrdinalIgnoreCase) == 0)
                {
                    return true;
                }

                if (slash < 0)
                {
                    break;
                }

                start = slash + 1;
            }

            return false;
        }

        private static void ActivateOnlyNamedStage(Transform root, string activeChildNode)
        {
            bool found = false;
            for (int i = 0; i < root.childCount; i++)
            {
                if (string.Equals(root.GetChild(i).name, activeChildNode, StringComparison.OrdinalIgnoreCase))
                {
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                return;
            }

            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                bool match = string.Equals(child.name, activeChildNode, StringComparison.OrdinalIgnoreCase);
                child.gameObject.SetActive(match);
            }
        }
    }
}
