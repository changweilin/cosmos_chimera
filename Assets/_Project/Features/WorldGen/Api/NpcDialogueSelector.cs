// ============================================================================
// SM-09 Patch — Pure C# Conditional NPC Dialogue Selector (Deterministic Pcg32)
// Target: Assets/_Project/Features/WorldGen/Api/NpcDialogueSelector.cs
// Zero UnityEngine dependencies; deterministic across clients for identical seed & context.
// ============================================================================
using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.WorldGen
{
    /// <summary>Context used to filter and select conditional NPC dialogue lines.</summary>
    /// <remarks>Pre: non-null strings where applicable. Post: immutable query struct. Side effects: none.</remarks>
    public readonly struct NpcDialogueContext
    {
        public string NpcGroup { get; }
        public string RaceId { get; }
        public string ProfessionId { get; }
        public string TimeOfDay { get; }
        public string WeatherId { get; }
        public string StoryPhase { get; }
        public int AffinityTier { get; }

        /// <summary>Creates an immutable NPC dialogue query context.</summary>
        /// <remarks>Pre: string parameters may be null or empty. Post: all string properties normalized to non-null. Side effects: none.</remarks>
        public NpcDialogueContext(
            string npcGroup,
            string raceId = "",
            string professionId = "",
            string timeOfDay = "day",
            string weatherId = "clear",
            string storyPhase = "early",
            int affinityTier = 0)
        {
            NpcGroup = npcGroup ?? string.Empty;
            RaceId = raceId ?? string.Empty;
            ProfessionId = professionId ?? string.Empty;
            TimeOfDay = timeOfDay ?? string.Empty;
            WeatherId = weatherId ?? string.Empty;
            StoryPhase = storyPhase ?? string.Empty;
            AffinityTier = affinityTier;
        }
    }

    /// <summary>Single conditional dialogue entry in the trilingual NPC corpus.</summary>
    /// <remarks>Pre: id and textKey non-empty. Post: immutable entry. Side effects: none.</remarks>
    public sealed class NpcDialogueEntry
    {
        public string Id { get; }
        public string NpcGroup { get; }
        public string RaceId { get; }
        public string ProfessionId { get; }
        public string TimeOfDay { get; }
        public string WeatherId { get; }
        public string StoryPhase { get; }
        public int MinAffinity { get; }
        public string TextKey { get; }

        /// <summary>Creates an immutable conditional NPC dialogue entry.</summary>
        /// <remarks>Pre: id and textKey non-empty. Post: immutable entry initialized with non-null filter strings. Side effects: none.</remarks>
        public NpcDialogueEntry(
            string id,
            string npcGroup,
            string textKey,
            string raceId = "",
            string professionId = "",
            string timeOfDay = "",
            string weatherId = "",
            string storyPhase = "",
            int minAffinity = 0)
        {
            Contract.Requires(!string.IsNullOrEmpty(id), "id required");
            Contract.Requires(!string.IsNullOrEmpty(textKey), "textKey required");
            Id = id;
            NpcGroup = npcGroup ?? string.Empty;
            TextKey = textKey;
            RaceId = raceId ?? string.Empty;
            ProfessionId = professionId ?? string.Empty;
            TimeOfDay = timeOfDay ?? string.Empty;
            WeatherId = weatherId ?? string.Empty;
            StoryPhase = storyPhase ?? string.Empty;
            MinAffinity = minAffinity;
        }
    }

    /// <summary>
    /// Deterministic Pcg32 conditional NPC dialogue selector with non-repeating rotation
    /// and safe fallback when no conditional line matches.
    /// </summary>
    /// <remarks>Pre: valid corpus and seed. Post: deterministic selection with zero UnityEngine dependency. Side effects: updates recent history set when provided.</remarks>
    public static class NpcDialogueSelector
    {
        public const string DefaultFallbackKey = "npc.dialogue.fallback.greeting";

        /// <summary>Selects a deterministic dialogue TextKey matching <paramref name="context"/> without repeating recent entries.</summary>
        /// <remarks>
        /// Pre: corpus may be empty (returns DefaultFallbackKey); recentIds optional.
        /// Post: returns matched TextKey or DefaultFallbackKey; appends chosen Id to recentIds when provided.
        /// Side effects: mutates recentIds queue if non-null.
        /// </remarks>
        public static string SelectTextKey(
            IReadOnlyList<NpcDialogueEntry> corpus,
            in NpcDialogueContext context,
            uint seed,
            int turnIndex,
            List<string> recentIds = null)
        {
            NpcDialogueEntry chosen = SelectDeterministic(corpus, context, seed, turnIndex, recentIds);
            return chosen != null ? chosen.TextKey : DefaultFallbackKey;
        }

        /// <summary>Selects the best-matching dialogue entry deterministically using Pcg32.</summary>
        /// <remarks>
        /// Pre: corpus may be empty (returns null); recentIds optional.
        /// Post: returns highest-specificity matching entry or null if none match; updates recentIds when provided.
        /// Side effects: mutates recentIds queue if non-null.
        /// </remarks>
        public static NpcDialogueEntry SelectDeterministic(
            IReadOnlyList<NpcDialogueEntry> corpus,
            in NpcDialogueContext context,
            uint seed,
            int turnIndex = 0,
            List<string> recentIds = null)
        {
            if (corpus == null || corpus.Count == 0)
                return null;

            var matched = new List<NpcDialogueEntry>();
            int bestScore = -1;

            for (int i = 0; i < corpus.Count; i++)
            {
                NpcDialogueEntry e = corpus[i];
                if (!Matches(e, context, out int specificity))
                    continue;
                if (specificity > bestScore)
                {
                    bestScore = specificity;
                    matched.Clear();
                    matched.Add(e);
                }
                else if (specificity == bestScore)
                {
                    matched.Add(e);
                }
            }

            if (matched.Count == 0)
                return null;

            var pool = matched;
            if (recentIds != null && recentIds.Count > 0 && matched.Count > 1)
            {
                var fresh = new List<NpcDialogueEntry>(matched.Count);
                for (int i = 0; i < matched.Count; i++)
                {
                    if (!recentIds.Contains(matched[i].Id))
                        fresh.Add(matched[i]);
                }
                if (fresh.Count > 0)
                    pool = fresh;
                else
                    recentIds.Clear();
            }

            uint pick = Pcg32Next(seed, (uint)Math.Max(0, turnIndex)) % (uint)pool.Count;
            NpcDialogueEntry chosen = pool[(int)pick];
            if (recentIds != null)
            {
                recentIds.Add(chosen.Id);
                if (recentIds.Count > 8)
                    recentIds.RemoveAt(0);
            }
            return chosen;
        }

        private static bool Matches(NpcDialogueEntry e, in NpcDialogueContext ctx, out int specificity)
        {
            specificity = 0;
            if (!string.IsNullOrEmpty(e.NpcGroup) && !string.Equals(e.NpcGroup, ctx.NpcGroup, StringComparison.Ordinal))
                return false;
            if (!string.IsNullOrEmpty(e.NpcGroup)) specificity += 4;

            if (!string.IsNullOrEmpty(e.RaceId))
            {
                if (!string.Equals(e.RaceId, ctx.RaceId, StringComparison.Ordinal)) return false;
                specificity += 2;
            }
            if (!string.IsNullOrEmpty(e.ProfessionId))
            {
                if (!string.Equals(e.ProfessionId, ctx.ProfessionId, StringComparison.Ordinal)) return false;
                specificity += 2;
            }
            if (!string.IsNullOrEmpty(e.TimeOfDay))
            {
                if (!string.Equals(e.TimeOfDay, ctx.TimeOfDay, StringComparison.Ordinal)) return false;
                specificity += 1;
            }
            if (!string.IsNullOrEmpty(e.WeatherId))
            {
                if (!string.Equals(e.WeatherId, ctx.WeatherId, StringComparison.Ordinal)) return false;
                specificity += 1;
            }
            if (!string.IsNullOrEmpty(e.StoryPhase))
            {
                if (!string.Equals(e.StoryPhase, ctx.StoryPhase, StringComparison.Ordinal)) return false;
                specificity += 2;
            }
            if (ctx.AffinityTier < e.MinAffinity)
                return false;
            return true;
        }

        /// <summary>Minimal pure Pcg32 step (XSH-RR) guaranteeing cross-platform bit-identical output.</summary>
        /// <remarks>Pre: none. Post: deterministic uint32. Side effects: none.</remarks>
        public static uint Pcg32Next(uint seed, uint step)
        {
            ulong state = ((ulong)seed << 32) ^ (0x9E3779B97F4A7C15UL * (step + 1UL));
            state = state * 6364136223846793005UL + 1442695040888963407UL;
            uint xorshifted = (uint)(((state >> 18) ^ state) >> 27);
            int rot = (int)(state >> 59);
            return (xorshifted >> rot) | (xorshifted << ((-rot) & 31));
        }

        /// <summary>
        /// Deterministically selects a 2vs2 AI Follower recruitment or co-op bark for a character whose codex is unlocked.
        /// </summary>
        /// <remarks>
        /// Pre: friendCodexUnlocked must be true and characterId must be non-empty.
        /// Post: returns matching entry or null if 2vs2 is locked or no candidates match.
        /// Side effects: none.
        /// </remarks>
        public static NpcDialogueEntry SelectFollowerCoopLine(
            IReadOnlyList<NpcDialogueEntry> corpus,
            string characterId,
            bool friendCodexUnlocked,
            string battleCategoryOrLoadoutTag,
            uint seed)
        {
            if (!friendCodexUnlocked || corpus == null || string.IsNullOrWhiteSpace(characterId))
                return null;

            var ctx = new NpcDialogueContext(
                npcGroup: "follower_2v2",
                raceId: characterId,
                professionId: battleCategoryOrLoadoutTag ?? string.Empty,
                timeOfDay: "any",
                weatherId: "any",
                storyPhase: "post_friend_codex",
                affinityTier: 1);

            return SelectDeterministic(corpus, ctx, seed);
        }
    }
}
