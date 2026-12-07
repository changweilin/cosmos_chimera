using System;
using System.Collections.Generic;
using Cosmimera.GameData;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>One registered 3D creature GLB entry keyed by evolution line and stage.</summary>
    /// <remarks>Pre: serialized in editor. Post: immutable at runtime. Side effects: none.</remarks>
    [Serializable]
    public struct CreatureModelEntry
    {
        public string lineId;
        public CreatureStage stage;
        public GameObject modelPrefab;
        public AnimationClip idleClip;
        public AnimationClip walkClip;
        public AnimationClip runClip;
        public AnimationClip crouchClip;
        public AnimationClip jumpClip;
        public AnimationClip attackClip;
        public AnimationClip castClip;
        public AnimationClip guardClip;
        public AnimationClip rollClip;
        public AnimationClip downClip;
        public float naturalHeightM;
        public float naturalMinY;

        /// <summary>Creates a creature 3D model entry.</summary>
        /// <remarks>Pre: lineId non-empty; naturalHeightM &gt;= 0. Post: fields set. Side effects: none.</remarks>
        public CreatureModelEntry(
            string lineId,
            CreatureStage stage,
            GameObject modelPrefab,
            AnimationClip idleClip,
            AnimationClip walkClip,
            AnimationClip runClip,
            AnimationClip crouchClip,
            AnimationClip jumpClip,
            AnimationClip attackClip,
            AnimationClip castClip,
            AnimationClip guardClip,
            AnimationClip rollClip,
            AnimationClip downClip,
            float naturalHeightM,
            float naturalMinY)
        {
            this.lineId = lineId;
            this.stage = stage;
            this.modelPrefab = modelPrefab;
            this.idleClip = idleClip;
            this.walkClip = walkClip;
            this.runClip = runClip;
            this.crouchClip = crouchClip;
            this.jumpClip = jumpClip;
            this.attackClip = attackClip;
            this.castClip = castClip;
            this.guardClip = guardClip;
            this.rollClip = rollClip;
            this.downClip = downClip;
            this.naturalHeightM = naturalHeightM;
            this.naturalMinY = naturalMinY;
        }
    }

    /// <summary>Catalog of imported creature GLB assets for runtime view instantiation.</summary>
    /// <remarks>Pre: populated by CreatureModelTableBuilder. Post: queries by line id and stage. Side effects: none.</remarks>
    public sealed class CreatureModelTable : ScriptableObject
    {
        [SerializeField] private List<CreatureModelEntry> entries = new List<CreatureModelEntry>();

        /// <summary>All registered creature 3D model entries.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<CreatureModelEntry> Entries => entries;

        /// <summary>Finds the entry registered for <paramref name="lineId"/> at <paramref name="stage"/>.</summary>
        /// <remarks>Pre: none. Post: returns true and sets entry iff found. Side effects: none.</remarks>
        public bool TryFind(string lineId, CreatureStage stage, out CreatureModelEntry entry)
        {
            if (!string.IsNullOrEmpty(lineId))
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    if (entries[i].lineId == lineId && entries[i].stage == stage)
                    {
                        entry = entries[i];
                        return true;
                    }
                }
            }

            entry = default;
            return false;
        }

#if UNITY_EDITOR
        /// <summary>Editor assignment of creature 3D model entries.</summary>
        /// <remarks>Pre: editor only. Post: internal list replaced. Side effects: none.</remarks>
        public void SetEntries(List<CreatureModelEntry> newEntries)
        {
            entries = newEntries ?? new List<CreatureModelEntry>();
        }
#endif
    }
}
