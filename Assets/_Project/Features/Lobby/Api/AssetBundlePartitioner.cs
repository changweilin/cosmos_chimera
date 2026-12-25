using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Lobby
{
    /// <summary>
    /// Pure-C# deterministic AssetBundle naming and folder-to-ID canonicalization rules for full-catalog
    /// on-demand streaming (P7-08).
    /// </summary>
    /// <remarks>
    /// Pre: non-empty keys where required by method contracts.
    /// Post: produces lowercase forward-slash bundle names compatible with Unity AssetBundle build maps.
    /// Side effects: none (pure).
    /// </remarks>
    public static class AssetBundlePartitioner
    {
        private const string FirstBatchPrefix = "ch_1st_batch_";
        private const string ChLinePrefix = "ch_line_";
        private const string FieldUtilityPrefix = "fu_move_";

        /// <summary>
        /// Maps an art directory name under <c>Art/Creatures/</c> to the canonical <c>CreatureDef.LineId</c>.
        /// </summary>
        /// <remarks>
        /// Pre: folderName non-empty.
        /// Post: <c>ch_1st_batch_*</c> maps to <c>cr_*</c>, <c>ch_line_*</c> maps to <c>line_*</c>, others unchanged.
        /// Side effects: none (pure).
        /// </remarks>
        public static string CanonicalCreatureLineId(string folderName)
        {
            Contract.Requires(!string.IsNullOrEmpty(folderName), "folderName must be non-empty");
            if (folderName.StartsWith(FirstBatchPrefix, StringComparison.Ordinal))
            {
                return "cr_" + folderName.Substring(FirstBatchPrefix.Length);
            }

            if (folderName.StartsWith(ChLinePrefix, StringComparison.Ordinal))
            {
                return "line_" + folderName.Substring(ChLinePrefix.Length);
            }

            return folderName;
        }

        /// <summary>
        /// Parses the 0-based evolution stage index (0=Juvenile..3=Overload) from a flat GLB filename ending in
        /// <c>form1..4.glb</c> or <c>form1..4_style&lt;digits&gt;.glb</c>.
        /// </summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns true and stageIndex in [0, 3] iff filename ends with <c>form[1-4].glb</c> or
        /// <c>form[1-4]_style&lt;digits&gt;.glb</c> (case-insensitive).
        /// Side effects: none (pure).
        /// </remarks>
        public static bool TryParseStageFromGlbFileName(string fileName, out int stageIndex)
        {
            stageIndex = -1;
            if (string.IsNullOrEmpty(fileName)) return false;

            string lower = fileName.ToLowerInvariant();
            if (!lower.EndsWith(".glb", StringComparison.Ordinal)) return false;
            int prefixLen = lower.Length - 4;

            int styleIdx = lower.LastIndexOf("_style", prefixLen - 1, prefixLen, StringComparison.Ordinal);
            if (styleIdx > 0)
            {
                int digitStart = styleIdx + 6;
                bool hasDigits = digitStart < prefixLen;
                for (int i = digitStart; i < prefixLen; i++)
                {
                    if (lower[i] < '0' || lower[i] > '9')
                    {
                        hasDigits = false;
                        break;
                    }
                }

                if (hasDigits)
                {
                    prefixLen = styleIdx;
                }
            }

            if (prefixLen < 5) return false;
            if (lower[prefixLen - 5] != 'f' || lower[prefixLen - 4] != 'o' ||
                lower[prefixLen - 3] != 'r' || lower[prefixLen - 2] != 'm')
            {
                return false;
            }

            char digit = lower[prefixLen - 1];
            if (digit < '1' || digit > '4') return false;
            stageIndex = digit - '1';
            return true;
        }

        /// <summary>Returns the AssetBundle name for a creature evolution line (1 bundle per line, 4 stages).</summary>
        /// <remarks>Pre: canonicalLineId non-empty. Post: lowercase bundle path under <c>creatures/</c>. Side effects: none.</remarks>
        public static string BundleNameForCreatureLine(string canonicalLineId)
        {
            Contract.Requires(!string.IsNullOrEmpty(canonicalLineId), "canonicalLineId must be non-empty");
            return "creatures/" + SanitizeSegment(canonicalLineId) + ".bundle";
        }

        /// <summary>Returns the AssetBundle name for a move VFX asset (1 bundle per move for fine-grained LRU eviction).</summary>
        /// <remarks>Pre: moveId non-empty. Post: lowercase bundle path under <c>vfx/</c>. Side effects: none.</remarks>
        public static string BundleNameForMoveVfx(string moveId)
        {
            Contract.Requires(!string.IsNullOrEmpty(moveId), "moveId must be non-empty");
            return "vfx/" + SanitizeSegment(moveId) + ".bundle";
        }

        /// <summary>Returns the AssetBundle name for (<paramref name="domain"/>, <paramref name="key"/>).</summary>
        /// <remarks>Pre: key non-empty. Post: lowercase bundle path. Side effects: none.</remarks>
        public static string BundleNameFor(StreamAssetDomain domain, string key)
        {
            Contract.Requires(!string.IsNullOrEmpty(key), "key must be non-empty");
            return domain switch
            {
                StreamAssetDomain.CreatureModel => BundleNameForCreatureLine(key),
                StreamAssetDomain.MoveVfx => BundleNameForMoveVfx(key),
                StreamAssetDomain.CharacterModel => "characters/" + SanitizeSegment(key) + ".bundle",
                StreamAssetDomain.Bgm => "audio/" + SanitizeSegment(key) + ".bundle",
                _ => "props/" + SanitizeSegment(key) + ".bundle",
            };
        }

        /// <summary>Returns true if <paramref name="moveId"/> is a field-utility move that intentionally uses procedural VFX.</summary>
        /// <remarks>Pre: none. Post: pure predicate. Side effects: none.</remarks>
        public static bool IsFieldUtilityMoveId(string moveId) =>
            !string.IsNullOrEmpty(moveId) && moveId.StartsWith(FieldUtilityPrefix, StringComparison.Ordinal);

        private static string SanitizeSegment(string raw)
        {
            string lower = raw.Trim().ToLowerInvariant();
            char[] buf = new char[lower.Length];
            for (int i = 0; i < lower.Length; i++)
            {
                char c = lower[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-';
                buf[i] = ok ? c : '_';
            }

            return new string(buf);
        }
    }

    /// <summary>Summary of the P7-09 provisional asset retirement gate check.</summary>
    /// <remarks>Pre: produced by <see cref="ProvisionalGateEvaluator.Evaluate"/>. Post: immutable snapshot. Side effects: none.</remarks>
    public readonly struct ProvisionalGateReport
    {
        /// <summary>Creates an immutable provisional gate report.</summary>
        /// <remarks>Pre: lists non-null. Post: Passed iff all violation lists are empty. Side effects: none.</remarks>
        public ProvisionalGateReport(
            IReadOnlyList<string> provisionalCharacters,
            IReadOnlyList<string> missingCreatureLines,
            IReadOnlyList<string> missingCombatMoves,
            int totalIndexedCreatureLines,
            int totalIndexedMoveVfx)
        {
            Contract.Requires(provisionalCharacters != null, "provisionalCharacters non-null");
            Contract.Requires(missingCreatureLines != null, "missingCreatureLines non-null");
            Contract.Requires(missingCombatMoves != null, "missingCombatMoves non-null");

            ProvisionalCharacters = provisionalCharacters;
            MissingCreatureLines = missingCreatureLines;
            MissingCombatMoves = missingCombatMoves;
            TotalIndexedCreatureLines = totalIndexedCreatureLines;
            TotalIndexedMoveVfx = totalIndexedMoveVfx;
        }

        /// <summary>Character IDs still flagged as provisional.</summary>
        public IReadOnlyList<string> ProvisionalCharacters { get; }

        /// <summary>Active GameDatabase creature line IDs lacking a 3D GLB model.</summary>
        public IReadOnlyList<string> MissingCreatureLines { get; }

        /// <summary>Active combat MoveDef IDs (excluding field utilities) lacking a 3D VFX asset.</summary>
        public IReadOnlyList<string> MissingCombatMoves { get; }

        /// <summary>Total unique creature evolution lines indexed for streaming.</summary>
        public int TotalIndexedCreatureLines { get; }

        /// <summary>Total unique move VFX assets indexed for streaming.</summary>
        public int TotalIndexedMoveVfx { get; }

        /// <summary>True iff no provisional characters, no missing creature GLBs, and no missing combat move VFX remain.</summary>
        public bool Passed =>
            ProvisionalCharacters.Count == 0 &&
            MissingCreatureLines.Count == 0 &&
            MissingCombatMoves.Count == 0;
    }

    /// <summary>Pure-C# evaluator for the P7-09 provisional asset retirement gate.</summary>
    /// <remarks>Pre: non-null collections. Post: deterministic sorted violation report. Side effects: none.</remarks>
    public static class ProvisionalGateEvaluator
    {
        /// <summary>Evaluates provisional retirement readiness across characters, creature GLBs, and combat move VFX.</summary>
        /// <remarks>
        /// Pre: all collection arguments non-null.
        /// Post: returned report lists sorted violations; Passed == true iff all three categories are clean.
        /// Side effects: none (pure).
        /// </remarks>
        public static ProvisionalGateReport Evaluate(
            IEnumerable<(string CharacterId, bool IsProvisional)> characters,
            IEnumerable<string> requiredCreatureLines,
            ICollection<string> indexedCreatureLines,
            IEnumerable<string> requiredMoveIds,
            ICollection<string> indexedMoveVfxIds)
        {
            Contract.Requires(characters != null, "characters required");
            Contract.Requires(requiredCreatureLines != null, "requiredCreatureLines required");
            Contract.Requires(indexedCreatureLines != null, "indexedCreatureLines required");
            Contract.Requires(requiredMoveIds != null, "requiredMoveIds required");
            Contract.Requires(indexedMoveVfxIds != null, "indexedMoveVfxIds required");

            var provisionalChars = new List<string>();
            foreach ((string charId, bool isProvisional) in characters)
            {
                if (isProvisional && !string.IsNullOrEmpty(charId))
                {
                    provisionalChars.Add(charId);
                }
            }

            var missingLines = new List<string>();
            var seenLines = new HashSet<string>(StringComparer.Ordinal);
            foreach (string lineId in requiredCreatureLines)
            {
                if (string.IsNullOrEmpty(lineId) || !seenLines.Add(lineId)) continue;
                if (!indexedCreatureLines.Contains(lineId))
                {
                    missingLines.Add(lineId);
                }
            }

            var missingMoves = new List<string>();
            var seenMoves = new HashSet<string>(StringComparer.Ordinal);
            foreach (string moveId in requiredMoveIds)
            {
                if (string.IsNullOrEmpty(moveId) || !seenMoves.Add(moveId)) continue;
                if (AssetBundlePartitioner.IsFieldUtilityMoveId(moveId)) continue;
                if (!indexedMoveVfxIds.Contains(moveId))
                {
                    missingMoves.Add(moveId);
                }
            }

            provisionalChars.Sort(StringComparer.Ordinal);
            missingLines.Sort(StringComparer.Ordinal);
            missingMoves.Sort(StringComparer.Ordinal);

            return new ProvisionalGateReport(
                provisionalChars,
                missingLines,
                missingMoves,
                indexedCreatureLines.Count,
                indexedMoveVfxIds.Count);
        }
    }
}
