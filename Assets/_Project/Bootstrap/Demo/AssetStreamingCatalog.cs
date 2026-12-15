using System;
using System.Collections.Generic;
using Cosmimera.GameData;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Lightweight metadata record for a streamable creature GLB (P7-08).
    /// Holds NO direct Unity Object references so the full 145-line / 580-GLB catalog adds zero startup memory.
    /// </summary>
    /// <remarks>Pre: populated by AssetStreamingCatalogBuilder. Post: immutable at runtime. Side effects: none.</remarks>
    [Serializable]
    public struct CreatureStreamRecord
    {
        public string lineId;
        public CreatureStage stage;
        public string assetPath;
        public string bundleName;
        public long estimatedBytes;
        public float naturalHeightM;
        public float naturalMinY;

        /// <summary>Creates a creature streaming metadata record.</summary>
        /// <remarks>Pre: lineId, assetPath, bundleName non-empty; estimatedBytes &gt;= 0. Post: fields set. Side effects: none.</remarks>
        public CreatureStreamRecord(
            string lineId,
            CreatureStage stage,
            string assetPath,
            string bundleName,
            long estimatedBytes,
            float naturalHeightM,
            float naturalMinY)
        {
            this.lineId = lineId;
            this.stage = stage;
            this.assetPath = assetPath;
            this.bundleName = bundleName;
            this.estimatedBytes = estimatedBytes;
            this.naturalHeightM = naturalHeightM;
            this.naturalMinY = naturalMinY;
        }
    }

    /// <summary>
    /// Lightweight metadata record for a streamable move VFX FBX (P7-08).
    /// Holds NO direct Unity Object references so all 269 move VFX FBXs load strictly on demand.
    /// </summary>
    /// <remarks>Pre: populated by AssetStreamingCatalogBuilder. Post: immutable at runtime. Side effects: none.</remarks>
    [Serializable]
    public struct MoveVfxStreamRecord
    {
        public string moveId;
        public string assetPath;
        public string bundleName;
        public long estimatedBytes;
        public float durationSec;
        public float baseRangeM;
        public string archetype;
        public float scaleXS;
        public float scaleS;
        public float scaleM;
        public float scaleL;
        public float scaleXL;
        public float scalePlayer;

        /// <summary>Creates a move VFX streaming metadata record.</summary>
        /// <remarks>Pre: moveId, assetPath, bundleName non-empty; durationSec &gt; 0. Post: fields set. Side effects: none.</remarks>
        public MoveVfxStreamRecord(
            string moveId,
            string assetPath,
            string bundleName,
            long estimatedBytes,
            float durationSec,
            float baseRangeM,
            string archetype,
            float scaleXS,
            float scaleS,
            float scaleM,
            float scaleL,
            float scaleXL,
            float scalePlayer)
        {
            this.moveId = moveId;
            this.assetPath = assetPath;
            this.bundleName = bundleName;
            this.estimatedBytes = estimatedBytes;
            this.durationSec = durationSec;
            this.baseRangeM = baseRangeM;
            this.archetype = archetype;
            this.scaleXS = scaleXS;
            this.scaleS = scaleS;
            this.scaleM = scaleM;
            this.scaleL = scaleL;
            this.scaleXL = scaleXL;
            this.scalePlayer = scalePlayer;
        }
    }

    /// <summary>
    /// Reference-free full-catalog index mapping creature line+stage and move IDs to their AssetBundle names,
    /// asset paths, byte sizes, and playback metadata (P7-08).
    /// </summary>
    /// <remarks>
    /// Pre: populated by <c>AssetStreamingCatalogBuilder</c>.
    /// Post: O(1) lookup after lazy index build; holds zero hard mesh/texture/clip references.
    /// Side effects: lazily builds internal lookup dictionaries on first query.
    /// </remarks>
    public sealed class AssetStreamingCatalog : ScriptableObject
    {
        [SerializeField] private List<CreatureStreamRecord> creatures = new List<CreatureStreamRecord>();
        [SerializeField] private List<MoveVfxStreamRecord> moveVfx = new List<MoveVfxStreamRecord>();

        private Dictionary<(string, CreatureStage), int> _creatureIndex;
        private Dictionary<string, int> _moveIndex;
        private HashSet<string> _creatureLineIds;
        private HashSet<string> _moveVfxIds;

        /// <summary>All indexed creature GLB streaming records.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<CreatureStreamRecord> Creatures => creatures;

        /// <summary>All indexed move VFX streaming records.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<MoveVfxStreamRecord> MoveVfx => moveVfx;

        /// <summary>Finds the streaming record for (<paramref name="lineId"/>, <paramref name="stage"/>).</summary>
        /// <remarks>Pre: none. Post: returns true and populates <paramref name="record"/> iff indexed. Side effects: lazy index build.</remarks>
        public bool TryFindCreature(string lineId, CreatureStage stage, out CreatureStreamRecord record)
        {
            if (!string.IsNullOrEmpty(lineId))
            {
                EnsureIndices();
                if (_creatureIndex.TryGetValue((lineId, stage), out int idx))
                {
                    record = creatures[idx];
                    return true;
                }
            }

            record = default;
            return false;
        }

        /// <summary>Finds the streaming record for <paramref name="moveId"/>.</summary>
        /// <remarks>Pre: none. Post: returns true and populates <paramref name="record"/> iff indexed. Side effects: lazy index build.</remarks>
        public bool TryFindMoveVfx(string moveId, out MoveVfxStreamRecord record)
        {
            if (!string.IsNullOrEmpty(moveId))
            {
                EnsureIndices();
                if (_moveIndex.TryGetValue(moveId, out int idx))
                {
                    record = moveVfx[idx];
                    return true;
                }
            }

            record = default;
            return false;
        }

        /// <summary>Returns the set of all unique canonical creature line IDs indexed in this catalog.</summary>
        /// <remarks>Pre: none. Post: non-null set. Side effects: lazy index build.</remarks>
        public ICollection<string> GetCreatureLineIds()
        {
            EnsureIndices();
            return _creatureLineIds;
        }

        /// <summary>Returns the set of all unique move VFX IDs indexed in this catalog.</summary>
        /// <remarks>Pre: none. Post: non-null set. Side effects: lazy index build.</remarks>
        public ICollection<string> GetMoveVfxIds()
        {
            EnsureIndices();
            return _moveVfxIds;
        }

        /// <summary>Replaces the serialized records and invalidates lookup caches.</summary>
        /// <remarks>Pre: editor or test setup. Post: lookup caches rebuilt on next query. Side effects: mutates catalog lists.</remarks>
        public void SetRecords(List<CreatureStreamRecord> newCreatures, List<MoveVfxStreamRecord> newMoveVfx)
        {
            creatures = newCreatures ?? new List<CreatureStreamRecord>();
            moveVfx = newMoveVfx ?? new List<MoveVfxStreamRecord>();
            _creatureIndex = null;
            _moveIndex = null;
            _creatureLineIds = null;
            _moveVfxIds = null;
        }

        private void EnsureIndices()
        {
            if (_creatureIndex != null) return;

            _creatureIndex = new Dictionary<(string, CreatureStage), int>(creatures.Count);
            _creatureLineIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < creatures.Count; i++)
            {
                CreatureStreamRecord r = creatures[i];
                if (string.IsNullOrEmpty(r.lineId)) continue;
                _creatureIndex[(r.lineId, r.stage)] = i;
                _creatureLineIds.Add(r.lineId);
            }

            _moveIndex = new Dictionary<string, int>(moveVfx.Count, StringComparer.Ordinal);
            _moveVfxIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < moveVfx.Count; i++)
            {
                MoveVfxStreamRecord r = moveVfx[i];
                if (string.IsNullOrEmpty(r.moveId)) continue;
                _moveIndex[r.moveId] = i;
                _moveVfxIds.Add(r.moveId);
            }
        }
    }
}
