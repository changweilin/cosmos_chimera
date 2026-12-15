using System;
using System.Collections.Generic;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>One registered character model entry (provisional or final).</summary>
    /// <remarks>Pre: serialized in editor. Post: immutable at runtime. Side effects: none.</remarks>
    [Serializable]
    public struct CharacterModelEntry
    {
        public string id;
        public string displayName;
        public GameObject prefab;
        public RuntimeAnimatorController animatorController;
        public bool isProvisional;
        public string sourceTaskId;

        /// <summary>Creates a character model entry.</summary>
        /// <remarks>Pre: id non-empty. Post: fields set. Side effects: none.</remarks>
        public CharacterModelEntry(string id, string displayName, GameObject prefab,
            RuntimeAnimatorController animatorController, bool isProvisional, string sourceTaskId)
        {
            this.id = id;
            this.displayName = displayName;
            this.prefab = prefab;
            this.animatorController = animatorController;
            this.isProvisional = isProvisional;
            this.sourceTaskId = sourceTaskId;
        }
    }

    /// <summary>Catalog of playable character model prefabs (including provisional forge assets).</summary>
    /// <remarks>Pre: populated by CharacterModelTableBuilder. Post: queries by character id. Side effects: none.</remarks>
    public sealed class CharacterModelTable : ScriptableObject
    {
        [SerializeField] private List<CharacterModelEntry> entries = new List<CharacterModelEntry>();

        /// <summary>All registered character model entries.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<CharacterModelEntry> Entries => entries;

        /// <summary>Maps gameplay/beginner-quest character ids and asset ids to the canonical model asset id.</summary>
        /// <remarks>Pre: none. Post: returns canonical asset id or original input when unmapped. Side effects: none.</remarks>
        public static string CanonicalAssetId(string id) => id switch
        {
            "ye_chengxi" or "chr_yeh_chengxi" => "chr_yeh_chengxi",
            "luo_en" or "chr_roen" => "chr_roen",
            "yumori_sumiha" or "chr_amemori_sumiha" => "chr_amemori_sumiha",
            "helios_knox" or "chairman_nihilus" or "chr_blackhole_chairman_nihilus" => "chr_blackhole_chairman_nihilus",
            "sara_moretti" or "zara_moretti" or "chr_blackhole_leader_vanguard" => "chr_blackhole_leader_vanguard",
            "barba_ngu" or "chr_blackhole_leader_enforcer" => "chr_blackhole_leader_enforcer",
            "evelyn_kovacs" or "chr_blackhole_leader_tech" => "chr_blackhole_leader_tech",
            "baiye_cang" or "byakuya_ao" or "chr_blackhole_leader_scout" => "chr_blackhole_leader_scout",
            _ => id,
        };

        /// <summary>Finds the entry registered under <paramref name="id"/> (or its canonical asset alias).</summary>
        /// <remarks>Pre: none. Post: returns true and sets entry iff found. Side effects: none.</remarks>
        public bool TryFind(string id, out CharacterModelEntry entry)
        {
            if (!string.IsNullOrEmpty(id))
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    if (string.Equals(entries[i].id, id, StringComparison.Ordinal))
                    {
                        entry = entries[i];
                        return true;
                    }
                }

                string canonical = CanonicalAssetId(id);
                if (!string.Equals(canonical, id, StringComparison.Ordinal))
                {
                    for (int i = 0; i < entries.Count; i++)
                    {
                        if (string.Equals(entries[i].id, canonical, StringComparison.Ordinal))
                        {
                            entry = entries[i];
                            return true;
                        }
                    }
                }
            }

            entry = default;
            return false;
        }

        /// <summary>Finds the prefab registered under <paramref name="id"/>, or null if absent.</summary>
        /// <remarks>Pre: none. Post: prefab if found, else null. Side effects: none.</remarks>
        public GameObject FindPrefab(string id) => TryFind(id, out CharacterModelEntry entry) ? entry.prefab : null;

#if UNITY_EDITOR
        /// <summary>Editor assignment of character model entries.</summary>
        /// <remarks>Pre: editor only. Post: internal list replaced. Side effects: none.</remarks>
        public void SetEntries(List<CharacterModelEntry> newEntries)
        {
            entries = newEntries ?? new List<CharacterModelEntry>();
        }
#endif
    }
}
