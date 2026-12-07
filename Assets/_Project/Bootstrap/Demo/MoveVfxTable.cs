using System;
using System.Collections.Generic;
using Cosmimera.GameData;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>One registered 3D move VFX FBX entry keyed by move id.</summary>
    /// <remarks>Pre: serialized in editor. Post: immutable at runtime. Side effects: none.</remarks>
    [Serializable]
    public struct MoveVfxEntry
    {
        public string moveId;
        public GameObject prefab;
        public AnimationClip clip;
        public float durationSec;
        public float baseRangeM;
        public string archetype;
        public float scaleXS;
        public float scaleS;
        public float scaleM;
        public float scaleL;
        public float scaleXL;
        public float scalePlayer;

        /// <summary>Creates a move VFX entry.</summary>
        /// <remarks>Pre: moveId non-empty; durationSec &gt; 0. Post: fields set. Side effects: none.</remarks>
        public MoveVfxEntry(
            string moveId,
            GameObject prefab,
            AnimationClip clip,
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
            this.prefab = prefab;
            this.clip = clip;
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

    /// <summary>Catalog of imported move VFX FBX assets and carrier scale metadata.</summary>
    /// <remarks>Pre: populated by MoveVfxTableBuilder. Post: queries by move id. Side effects: none.</remarks>
    public sealed class MoveVfxTable : ScriptableObject
    {
        [SerializeField] private List<MoveVfxEntry> entries = new List<MoveVfxEntry>();

        /// <summary>All registered move VFX entries.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<MoveVfxEntry> Entries => entries;

        /// <summary>Finds the entry registered for <paramref name="moveId"/>.</summary>
        /// <remarks>Pre: none. Post: returns true and sets entry iff found. Side effects: none.</remarks>
        public bool TryFind(string moveId, out MoveVfxEntry entry)
        {
            if (!string.IsNullOrEmpty(moveId))
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    if (string.Equals(entries[i].moveId, moveId, StringComparison.Ordinal))
                    {
                        entry = entries[i];
                        return true;
                    }
                }
            }

            entry = default;
            return false;
        }

        /// <summary>Returns the uniform scale multiplier for <paramref name="sizeClass"/> (null = player character).</summary>
        /// <remarks>Pre: none. Post: result &gt; 0 (falls back to 1f when configured &lt;= 0). Side effects: none (pure).</remarks>
        public static float CarrierScaleFor(in MoveVfxEntry entry, CreatureSizeClass? sizeClass)
        {
            float raw = sizeClass switch
            {
                null => entry.scalePlayer,
                CreatureSizeClass.XS => entry.scaleXS,
                CreatureSizeClass.S => entry.scaleS,
                CreatureSizeClass.M => entry.scaleM,
                CreatureSizeClass.L => entry.scaleL,
                CreatureSizeClass.XL => entry.scaleXL,
                _ => entry.scaleM,
            };

            return raw > 0f ? raw : 1f;
        }

#if UNITY_EDITOR
        /// <summary>Editor assignment of move VFX entries.</summary>
        /// <remarks>Pre: editor only. Post: internal list replaced. Side effects: none.</remarks>
        public void SetEntries(List<MoveVfxEntry> newEntries)
        {
            entries = newEntries ?? new List<MoveVfxEntry>();
        }
#endif
    }
}
