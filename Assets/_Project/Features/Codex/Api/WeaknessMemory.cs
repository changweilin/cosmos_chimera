using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Codex
{
    /// <summary>Revealed elemental weaknesses and resistances extracted from a unit's 10-element resist table (GD-04).</summary>
    /// <remarks>
    /// Pre: constructed via <see cref="WeaknessMemory.ExtractIntel"/>.
    /// Post: immutable; element indices are in 0..9 matching <c>Element</c>.
    /// Side effects: none.
    /// </remarks>
    public readonly struct WeaknessIntelSummary
    {
        private static readonly int[] EmptyIndices = Array.Empty<int>();

        /// <summary>Creates a summary of revealed weak and resistant element indices.</summary>
        /// <remarks>
        /// Pre: none (null arrays normalize to empty).
        /// Post: <see cref="HasAny"/> is true iff at least one weak or resistant element is present.
        /// Side effects: none.
        /// </remarks>
        public WeaknessIntelSummary(IReadOnlyList<int> weakElementIndices, IReadOnlyList<int> resistElementIndices)
        {
            WeakElementIndices = weakElementIndices ?? EmptyIndices;
            ResistElementIndices = resistElementIndices ?? EmptyIndices;
        }

        /// <summary>Revealed element indices with resist &lt; 100 (sorted weakest first, ties by lower index).</summary>
        /// <remarks>Pre: none. Post: non-null read-only list. Side effects: none.</remarks>
        public IReadOnlyList<int> WeakElementIndices { get; }

        /// <summary>Revealed element indices with resist &gt; 100 (sorted strongest first, ties by lower index).</summary>
        /// <remarks>Pre: none. Post: non-null read-only list. Side effects: none.</remarks>
        public IReadOnlyList<int> ResistElementIndices { get; }

        /// <summary>True when at least one weakness or resistance is revealed.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool HasAny => WeakElementIndices.Count > 0 || ResistElementIndices.Count > 0;
    }

    /// <summary>
    /// Tracks which elemental affinities have been revealed per species through combat hits,
    /// <see cref="CodexLevel.Basic"/> Codex entries, or <c>scout_potential</c> (GD-04).
    /// REQ: docs/design/field-utilities.md.
    /// </summary>
    /// <remarks>
    /// Pure C# with no UnityEngine or GameData dependency (uses integer element indices 0..9).
    /// Pre: single-threaded use.
    /// Post: hit bitmasks grow monotonically until <see cref="Clear"/> is called.
    /// Side effects: in-memory dictionary updates on <see cref="RecordElementHit"/> and <see cref="Clear"/>.
    /// </remarks>
    public sealed class WeaknessMemory
    {
        /// <summary>Total number of elemental affinities.</summary>
        /// <remarks>Pre: none. Post: constant 10. Side effects: none.</remarks>
        public const int ElementCount = 10;

        /// <summary>Neutral resistance value matching <c>DamageModel.NeutralStat</c> (100 = 1x damage).</summary>
        /// <remarks>Pre: none. Post: constant 100. Side effects: none.</remarks>
        public const int NeutralResist = 100;

        /// <summary>Bitmask covering all 10 elements (bits 0..9).</summary>
        /// <remarks>Pre: none. Post: constant 0x3FF. Side effects: none.</remarks>
        public const ushort AllElementsMask = 0x3FF;

        private readonly Dictionary<string, ushort> _hitMasksBySpecies =
            new Dictionary<string, ushort>(StringComparer.Ordinal);

        /// <summary>Records that <paramref name="speciesId"/> was hit by an attack of <paramref name="elementIndex"/>.</summary>
        /// <remarks>
        /// Pre: <paramref name="speciesId"/> non-empty/non-whitespace; 0 &lt;= <paramref name="elementIndex"/> &lt; <see cref="ElementCount"/>.
        /// Post: bit <c>(1 &lt;&lt; elementIndex)</c> is set in <see cref="GetHitMask"/>; returns true iff newly revealed.
        /// Side effects: updates internal hit-mask map.
        /// </remarks>
        public bool RecordElementHit(string speciesId, int elementIndex)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(speciesId), "speciesId is required");
            Contract.Requires(elementIndex >= 0 && elementIndex < ElementCount, "elementIndex must be in 0..9");

            ushort bit = (ushort)(1 << elementIndex);
            _hitMasksBySpecies.TryGetValue(speciesId, out ushort existing);
            ushort updated = (ushort)(existing | bit);
            if (updated == existing)
            {
                return false;
            }

            _hitMasksBySpecies[speciesId] = updated;
            return true;
        }

        /// <summary>Returns the hit-probed element bitmask for <paramref name="speciesId"/> (0 if never hit).</summary>
        /// <remarks>
        /// Pre: <paramref name="speciesId"/> non-empty/non-whitespace.
        /// Post: mask within 0..<see cref="AllElementsMask"/>.
        /// Side effects: none.
        /// </remarks>
        public ushort GetHitMask(string speciesId)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(speciesId), "speciesId is required");
            return _hitMasksBySpecies.TryGetValue(speciesId, out ushort mask) ? mask : (ushort)0;
        }

        /// <summary>
        /// Computes the full revealed element bitmask for <paramref name="speciesId"/>:
        /// <c>scout_potential</c> and <see cref="CodexLevel.Basic"/>+ reveal all 10 elements;
        /// otherwise only hit-probed elements are revealed.
        /// </summary>
        /// <remarks>
        /// Pre: <paramref name="speciesId"/> non-empty/non-whitespace; <paramref name="codex"/> may be null.
        /// Post: returns <see cref="AllElementsMask"/> when scouted or Basic+ in codex; else <see cref="GetHitMask"/>.
        /// Side effects: none.
        /// </remarks>
        public ushort GetRevealedMask(string speciesId, CodexProgress codex, bool hasScoutPotential)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(speciesId), "speciesId is required");

            if (hasScoutPotential)
            {
                return AllElementsMask;
            }

            if (codex != null && codex.Get(CodexKind.Creature, speciesId) >= CodexLevel.Basic)
            {
                return AllElementsMask;
            }

            return GetHitMask(speciesId);
        }

        /// <summary>Extracts top revealed weaknesses (&lt; 100) and resistances (&gt; 100) from a 10-element resist table.</summary>
        /// <remarks>
        /// Pre: <paramref name="resistByElement"/> non-null with Count == <see cref="ElementCount"/>; maxWeak &gt;= 0; maxResist &gt;= 0.
        /// Post: WeakElementIndices sorted ascending by (resist, index) and capped at maxWeak;
        ///       ResistElementIndices sorted descending by resist then ascending index and capped at maxResist;
        ///       neutral (== 100) and unrevealed elements are excluded.
        /// Side effects: allocates small result arrays when matching entries exist.
        /// </remarks>
        public static WeaknessIntelSummary ExtractIntel(
            IReadOnlyList<int> resistByElement,
            ushort revealedMask,
            int maxWeak = 2,
            int maxResist = 2)
        {
            Contract.Requires(resistByElement != null && resistByElement.Count == ElementCount,
                "resistByElement must contain exactly 10 entries");
            Contract.Requires(maxWeak >= 0, "maxWeak must be >= 0");
            Contract.Requires(maxResist >= 0, "maxResist must be >= 0");

            List<int> weak = null;
            List<int> resist = null;

            for (int e = 0; e < ElementCount; e++)
            {
                if ((revealedMask & (1 << e)) == 0)
                {
                    continue;
                }

                int value = resistByElement[e];
                if (value < NeutralResist && maxWeak > 0)
                {
                    weak ??= new List<int>(4);
                    weak.Add(e);
                }
                else if (value > NeutralResist && maxResist > 0)
                {
                    resist ??= new List<int>(4);
                    resist.Add(e);
                }
            }

            int[] weakOut = Array.Empty<int>();
            if (weak != null && weak.Count > 0)
            {
                weak.Sort((a, b) =>
                {
                    int cmp = resistByElement[a].CompareTo(resistByElement[b]);
                    return cmp != 0 ? cmp : a.CompareTo(b);
                });
                int take = Math.Min(weak.Count, maxWeak);
                weakOut = new int[take];
                for (int i = 0; i < take; i++) weakOut[i] = weak[i];
            }

            int[] resistOut = Array.Empty<int>();
            if (resist != null && resist.Count > 0)
            {
                resist.Sort((a, b) =>
                {
                    int cmp = resistByElement[b].CompareTo(resistByElement[a]);
                    return cmp != 0 ? cmp : a.CompareTo(b);
                });
                int take = Math.Min(resist.Count, maxResist);
                resistOut = new int[take];
                for (int i = 0; i < take; i++) resistOut[i] = resist[i];
            }

            return new WeaknessIntelSummary(weakOut, resistOut);
        }

        /// <summary>Clears all recorded hit masks.</summary>
        /// <remarks>Pre: none. Post: all species hit masks are 0. Side effects: clears internal dictionary.</remarks>
        public void Clear()
        {
            _hitMasksBySpecies.Clear();
        }
    }
}
