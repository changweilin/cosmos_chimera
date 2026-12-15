using System;
using System.Collections.Generic;
using Cosmimera.Core.Audio;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>One registered SFX or ambient audio clip entry.</summary>
    /// <remarks>Pre: serialized in editor by SfxTableBuilder. Post: immutable at runtime. Side effects: none.</remarks>
    [Serializable]
    public struct SfxEntry
    {
        /// <summary>Canonical clip identifier (filename without extension, e.g. <c>sfx_el_fire_impact</c>).</summary>
        public string id;

        /// <summary>Referenced AudioClip asset.</summary>
        public AudioClip clip;

        /// <summary>Creates a new <see cref="SfxEntry"/>.</summary>
        /// <remarks>Pre: none. Post: fields initialized. Side effects: none.</remarks>
        public SfxEntry(string id, AudioClip clip)
        {
            this.id = id;
            this.clip = clip;
        }
    }

    /// <summary>
    /// Runtime catalog of all SFX and ambient AudioClips (elements, combat, creatures, dungeon, UI, weather; P7-03).
    /// Replaces Editor-only AssetDatabase lookups so player builds have full elemental and ambient audio coverage.
    /// </summary>
    /// <remarks>
    /// Pre: populated by <see cref="SfxTableBuilder"/>.
    /// Post: O(1) lookup by clip ID with lazy lookup map caching and zero per-call allocation.
    /// Side effects: builds an internal Dictionary once on first lookup.
    /// </remarks>
    public sealed class SfxTable : ScriptableObject
    {
        [SerializeField] private List<SfxEntry> entries = new List<SfxEntry>();

        [NonSerialized] private Dictionary<string, AudioClip> _lookup;

        /// <summary>All registered SFX/ambient clip entries.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<SfxEntry> Entries => entries;

        /// <summary>Finds the AudioClip registered under <paramref name="id"/>.</summary>
        /// <remarks>Pre: none. Post: returns clip if found, else null. Side effects: initializes lookup cache once.</remarks>
        public AudioClip Find(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            EnsureLookup();
            return _lookup.TryGetValue(id, out AudioClip clip) ? clip : null;
        }

        /// <summary>Resolves the canonical elemental SFX clip (<c>sfx_el_&lt;element&gt;_&lt;phase&gt;</c>).</summary>
        /// <remarks>
        /// Pre: <paramref name="phase"/> is <c>"windup"</c> or <c>"impact"</c>.
        /// Post: returns the element-specific AudioClip if registered, else null.
        /// Side effects: initializes lookup cache once.
        /// </remarks>
        public AudioClip FindElement(AudioElement element, string phase)
        {
            string id = ElementClipId(element, phase);
            return Find(id);
        }

        /// <summary>Builds the clip ID matching <c>Assets/_Project/Audio/SFX/elements/sfx_el_&lt;element&gt;_&lt;phase&gt;.wav</c>.</summary>
        /// <remarks>Pre: none. Post: returns canonical lowercase clip ID. Side effects: none.</remarks>
        public static string ElementClipId(AudioElement element, string phase)
        {
            string key = element switch
            {
                AudioElement.Metal => "metal",
                AudioElement.Wood => "wood",
                AudioElement.Water => "water",
                AudioElement.Fire => "fire",
                AudioElement.Earth => "earth",
                AudioElement.Ice => "ice",
                AudioElement.Wind => "wind",
                AudioElement.Thunder => "thunder",
                AudioElement.Light => "light",
                AudioElement.Shadow => "shadow",
                _ => "wood",
            };
            return "sfx_el_" + key + "_" + phase;
        }

        private void EnsureLookup()
        {
            if (_lookup != null)
            {
                return;
            }

            _lookup = new Dictionary<string, AudioClip>(entries.Count, StringComparer.Ordinal);
            for (int i = 0; i < entries.Count; i++)
            {
                SfxEntry e = entries[i];
                if (!string.IsNullOrEmpty(e.id) && e.clip != null)
                {
                    _lookup[e.id] = e.clip;
                }
            }
        }

        private void OnEnable()
        {
            _lookup = null;
        }

#if UNITY_EDITOR
        /// <summary>Editor assignment of SFX entries.</summary>
        /// <remarks>Pre: editor only. Post: internal list replaced and lookup invalidated. Side effects: mutates serialized entries.</remarks>
        public void SetEntries(List<SfxEntry> newEntries)
        {
            entries = newEntries ?? new List<SfxEntry>();
            _lookup = null;
        }
#endif
    }
}
