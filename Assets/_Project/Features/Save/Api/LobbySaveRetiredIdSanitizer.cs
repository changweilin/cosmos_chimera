using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Cosmimera.Codex;
using Cosmimera.Core.Contracts;
using Cosmimera.Creatures;
using Cosmimera.GameData;

namespace Cosmimera.Save
{
    /// <summary>Summary of retired-ID cleanups applied to a loaded <see cref="LobbySave"/>.</summary>
    /// <remarks>
    /// REQ: P4-06 (存檔遷移容錯與退役 ID 清理).
    /// Pre: constructed by <see cref="LobbySaveRetiredIdSanitizer"/>.
    /// Post: immutable report; <see cref="HasChanges"/> is true iff at least one retired ID was removed or remapped.
    /// Side effects: none.
    /// </remarks>
    public sealed class RetiredIdSanitizeReport
    {
        /// <summary>True when a retired <c>starter_line</c> was remapped or cleared.</summary>
        public bool StarterLineSanitized { get; }

        /// <summary>Number of owned creatures whose retired <c>species_id</c> was remapped.</summary>
        public int RemappedSpeciesCount { get; }

        /// <summary>Number of retired <see cref="CodexRecord"/> entries purged from <see cref="LobbySave.Codex"/>.</summary>
        public int RemovedCodexCount { get; }

        /// <summary>Distinct retired IDs encountered and sanitized during cleanup.</summary>
        public IReadOnlyList<string> SanitizedIds { get; }

        /// <summary>True if any field or record was modified.</summary>
        public bool HasChanges => StarterLineSanitized || RemappedSpeciesCount > 0 || RemovedCodexCount > 0;

        /// <summary>Creates a sanitization report.</summary>
        /// <remarks>Pre: counts non-negative; sanitizedIds may be null. Post: immutable report with non-null SanitizedIds. Side effects: none.</remarks>
        public RetiredIdSanitizeReport(
            bool starterLineSanitized,
            int remappedSpeciesCount,
            int removedCodexCount,
            IReadOnlyList<string> sanitizedIds)
        {
            StarterLineSanitized = starterLineSanitized;
            RemappedSpeciesCount = remappedSpeciesCount;
            RemovedCodexCount = removedCodexCount;
            SanitizedIds = sanitizedIds ?? Array.Empty<string>();
        }
    }

    /// <summary>
    /// Additive, schema-preserving sanitizer that cleans retired IDs (listed in <c>Data/retired-ids.txt</c>)
    /// out of legacy or imported <see cref="LobbySave"/> payloads without altering <see cref="LobbySave.FormatVersion"/>.
    /// </summary>
    /// <remarks>
    /// REQ: P4-06 (存檔遷移容錯與退役 ID 清理).
    /// Pre: pure C# / UnityEngine.JsonUtility compatible; zero schema changes.
    /// Post: sanitized saves remain valid v27 saves that round-trip cleanly via <see cref="LobbySave.ToJson"/>.
    /// Side effects: mutates the passed <see cref="LobbySave"/> instance when called directly.
    /// </remarks>
    public static class LobbySaveRetiredIdSanitizer
    {
        private static readonly Regex StarterLineRegex = new Regex(
            "\"starter_line\"\\s*:\\s*\"([^\"]*)\"",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>
        /// Canonical starter-line replacements documented in <c>Data/retired-ids.txt</c>.
        /// </summary>
        public static IReadOnlyDictionary<string, string> DefaultStarterLineReplacements { get; } =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                // 2026-12-07 (Drive starter redesign): replaced by line_fire_runepanda.
                { "line_fire_runefox", "line_fire_runepanda" },
            };

        /// <summary>
        /// Complete built-in retired-ID set mirrored from <c>Data/retired-ids.txt</c> so runtime loads
        /// automatically purge retired move/trait/line entries even when the text file is outside the player build.
        /// </summary>
        /// <remarks>Pre: none. Post: non-empty read-only list of retired snake_case ids. Side effects: none.</remarks>
        public static IReadOnlyList<string> CanonicalRetiredIds { get; } = new[]
        {
            "thunder_chain_needle",
            "wood_vine_grapple",
            "trait_light_blinding_arrival",
            "water_aqua_cutter",
            "wind_air_slash",
            "light_aureole_halo",
            "line_fire_runefox",
            "earth_overload_yoke_colossus",
            "line_wood_rafflesia_walker",
        };

        /// <summary>
        /// Parses <c>Data/retired-ids.txt</c> text (one ID per line; <c>#</c> starts a comment).
        /// </summary>
        /// <remarks>Pre: content may be null or empty. Post: returns ordinal HashSet of trimmed non-empty retired IDs. Side effects: none.</remarks>
        public static HashSet<string> ParseRetiredIds(string content)
        {
            var result = new HashSet<string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(content))
            {
                return result;
            }

            string[] lines = content.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                int hash = line.IndexOf('#');
                if (hash >= 0)
                {
                    line = line.Substring(0, hash);
                }

                string trimmed = line.Trim();
                if (trimmed.Length > 0)
                {
                    result.Add(trimmed);
                }
            }

            return result;
        }

        /// <summary>
        /// Remaps or clears a retired <c>starter_line</c> directly in JSON before <see cref="LobbySave.FromJson"/>
        /// without modifying <see cref="LobbySave"/> schema or setters.
        /// </summary>
        /// <remarks>Pre: json and retiredIds may be null/empty; lineReplacements optional. Post: returns updated JSON and sets sanitizedStarterId if replaced. Side effects: none.</remarks>
        public static string SanitizeStarterLineInJson(
            string json,
            ISet<string> retiredIds,
            out string sanitizedStarterId,
            IReadOnlyDictionary<string, string> lineReplacements = null)
        {
            sanitizedStarterId = null;
            if (string.IsNullOrEmpty(json) || retiredIds == null || retiredIds.Count == 0)
            {
                return json;
            }

            IReadOnlyDictionary<string, string> replacements = lineReplacements ?? DefaultStarterLineReplacements;
            string matchedRetired = null;
            string updated = StarterLineRegex.Replace(json, m =>
            {
                string current = m.Groups[1].Value;
                if (string.IsNullOrEmpty(current) || !retiredIds.Contains(current))
                {
                    return m.Value;
                }

                matchedRetired = current;
                string next = replacements != null && replacements.TryGetValue(current, out string mapped)
                    ? (mapped ?? string.Empty)
                    : string.Empty;
                return "\"starter_line\": \"" + next + "\"";
            }, 1);

            sanitizedStarterId = matchedRetired;
            return updated;
        }

        /// <summary>
        /// Removes any <see cref="CodexRecord"/> whose <see cref="CodexRecord.Id"/> is in <paramref name="retiredIds"/>.
        /// </summary>
        /// <remarks>Pre: save != null; retiredIds and touchedIds may be null. Post: returns count of removed codex entries (&gt;= 0). Side effects: restores filtered codex on save and appends touchedIds when provided.</remarks>
        public static int SanitizeCodex(LobbySave save, ISet<string> retiredIds, ISet<string> touchedIds = null)
        {
            Contract.Requires(save != null, "save is required");
            if (retiredIds == null || retiredIds.Count == 0)
            {
                return 0;
            }

            IReadOnlyList<CodexRecord> current = save.Codex.Snapshot();
            var kept = new List<CodexRecord>(current.Count);
            int removed = 0;

            for (int i = 0; i < current.Count; i++)
            {
                CodexRecord rec = current[i];
                if (retiredIds.Contains(rec.Id))
                {
                    removed++;
                    touchedIds?.Add(rec.Id);
                    continue;
                }

                kept.Add(rec);
            }

            if (removed > 0)
            {
                save.Codex.Restore(kept);
            }

            return removed;
        }

        /// <summary>
        /// Remaps any owned creature with a retired <c>species_id</c> when a replacement mapping is provided,
        /// preserving instance ID, XP, vessel, ecology, diel, look, and affix.
        /// </summary>
        /// <remarks>Pre: save != null; retiredIds, speciesReplacements, and touchedIds may be null. Post: returns count of remapped owned creatures (&gt;= 0). Side effects: mutates matching owned creatures in save via SetSpecies and appends touchedIds when provided.</remarks>
        public static int SanitizeOwnedSpecies(
            LobbySave save,
            ISet<string> retiredIds,
            IReadOnlyDictionary<string, string> speciesReplacements,
            ISet<string> touchedIds = null)
        {
            Contract.Requires(save != null, "save is required");
            if (retiredIds == null || retiredIds.Count == 0 ||
                speciesReplacements == null || speciesReplacements.Count == 0)
            {
                return 0;
            }

            int remapped = 0;
            IReadOnlyList<OwnedCreature> owned = save.Owned;
            for (int i = 0; i < owned.Count; i++)
            {
                OwnedCreature c = owned[i];
                if (retiredIds.Contains(c.SpeciesId) &&
                    speciesReplacements.TryGetValue(c.SpeciesId, out string replacement) &&
                    !string.IsNullOrWhiteSpace(replacement))
                {
                    touchedIds?.Add(c.SpeciesId);
                    save.SetSpecies(c.InstanceId, replacement);
                    remapped++;
                }
            }

            return remapped;
        }

        /// <summary>
        /// Loads a <see cref="LobbySave"/> from JSON and sanitizes retired IDs in a single non-corrupting pass.
        /// </summary>
        /// <remarks>Pre: valid json, progression, and stageOf per LobbySave.FromJson; retiredIds optional. Post: returns sanitized LobbySave and populated non-null report. Side effects: none.</remarks>
        public static LobbySave LoadAndSanitize(
            string json,
            Progression progression,
            Func<string, CreatureStage?> stageOf,
            ISet<string> retiredIds,
            out RetiredIdSanitizeReport report,
            IReadOnlyDictionary<string, string> lineReplacements = null,
            IReadOnlyDictionary<string, string> speciesReplacements = null)
        {
            var touched = new HashSet<string>(StringComparer.Ordinal);
            string preSanitizedJson = SanitizeStarterLineInJson(
                json, retiredIds, out string sanitizedStarter, lineReplacements);
            bool starterSanitized = !string.IsNullOrEmpty(sanitizedStarter);
            if (starterSanitized)
            {
                touched.Add(sanitizedStarter);
            }

            LobbySave save = LobbySave.FromJson(preSanitizedJson, progression, stageOf);
            int remappedSpecies = SanitizeOwnedSpecies(save, retiredIds, speciesReplacements, touched);
            int removedCodex = SanitizeCodex(save, retiredIds, touched);

            // Clear stale tracked_quest_id when it points to a retired ID or already-completed side quest.
            if (!string.IsNullOrEmpty(save.TrackedQuestId) &&
                ((retiredIds != null && retiredIds.Contains(save.TrackedQuestId)) ||
                 save.HasCompletedSideQuest(save.TrackedQuestId)))
            {
                touched.Add(save.TrackedQuestId);
                save.SetTrackedQuest(string.Empty);
            }

            var sortedTouched = new List<string>(touched);
            sortedTouched.Sort(StringComparer.Ordinal);
            report = new RetiredIdSanitizeReport(starterSanitized, remappedSpecies, removedCodex, sortedTouched);
            return save;
        }
    }
}
