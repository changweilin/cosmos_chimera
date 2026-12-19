using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Lobby
{
    /// <summary>Category of a compiled story beat.</summary>
    public enum StoryBeatKind
    {
        Narration,
        Dialogue,
        Monologue,
        Action,
        Choice,
    }

    /// <summary>Character-specific line variant (stage direction + spoken text).</summary>
    /// <remarks>Pre: constructed by <see cref="StoryScriptCatalog"/>. Post: immutable non-null fields. Side effects: none.</remarks>
    public sealed class StoryVariantLine
    {
        /// <summary>Creates a variant line.</summary>
        /// <remarks>Pre: stage and text may be null (normalized to empty). Post: immutable instance. Side effects: none.</remarks>
        public StoryVariantLine(string stage, string text)
        {
            Stage = stage ?? string.Empty;
            Text = text ?? string.Empty;
        }

        /// <summary>Optional stage direction inside full-width parentheses.</summary>
        public string Stage { get; }

        /// <summary>Spoken text without outer quotation marks.</summary>
        public string Text { get; }
    }

    /// <summary>One player-selectable branch inside a <see cref="StoryBeatKind.Choice"/> beat.</summary>
    /// <remarks>Pre: label non-empty, beats non-null. Post: immutable lists. Side effects: none.</remarks>
    public sealed class StoryBeatOption
    {
        /// <summary>Creates a choice option.</summary>
        /// <remarks>Pre: label non-empty; beats non-null. Post: immutable. Side effects: none.</remarks>
        public StoryBeatOption(string label, IReadOnlyList<StoryBeatDef> beats)
        {
            Contract.Requires(!string.IsNullOrEmpty(label), "option label required");
            Contract.Requires(beats != null, "option beats required");
            Label = label;
            Beats = beats;
        }

        /// <summary>Button label shown to the player.</summary>
        public string Label { get; }

        /// <summary>Beats played immediately after this option is chosen.</summary>
        public IReadOnlyList<StoryBeatDef> Beats { get; }
    }

    /// <summary>One atomic beat inside a story scene.</summary>
    /// <remarks>Pre: constructed with non-null collections. Post: immutable. Side effects: none.</remarks>
    public sealed class StoryBeatDef
    {
        private readonly Dictionary<string, StoryVariantLine> _variants;

        /// <summary>Creates a story beat definition.</summary>
        /// <remarks>Pre: variants and options non-null. Post: immutable instance. Side effects: none.</remarks>
        public StoryBeatDef(
            StoryBeatKind kind,
            string speaker,
            string stage,
            string text,
            string variantSlot,
            Dictionary<string, StoryVariantLine> variants,
            IReadOnlyList<StoryBeatOption> options)
        {
            Contract.Requires(variants != null, "variants required");
            Contract.Requires(options != null, "options required");
            Kind = kind;
            Speaker = speaker ?? string.Empty;
            Stage = stage ?? string.Empty;
            Text = text ?? string.Empty;
            VariantSlot = variantSlot ?? string.Empty;
            _variants = variants;
            Options = options;
        }

        /// <summary>Beat type.</summary>
        public StoryBeatKind Kind { get; }

        /// <summary>Raw speaker name or placeholder token ({PROTAGONIST}/{FRIEND}/{RIVAL}/{COMPANION}).</summary>
        public string Speaker { get; }

        /// <summary>Optional stage direction.</summary>
        public string Stage { get; }

        /// <summary>Shared text (may be empty when only per-character variants exist).</summary>
        public string Text { get; }

        /// <summary>Slot selecting the active variant: protagonist, friend, rival, companion, or empty.</summary>
        public string VariantSlot { get; }

        /// <summary>Read-only view of character-id variants (ye_chengxi, luo_en, yumori_sumiha).</summary>
        public IReadOnlyDictionary<string, StoryVariantLine> Variants => _variants;

        /// <summary>Selectable options for <see cref="StoryBeatKind.Choice"/> beats.</summary>
        public IReadOnlyList<StoryBeatOption> Options { get; }

        /// <summary>Looks up the variant for <paramref name="characterId"/>, or null when absent.</summary>
        /// <remarks>Pre: characterId may be null. Post: variant or null. Side effects: none.</remarks>
        public StoryVariantLine VariantFor(string characterId)
        {
            if (string.IsNullOrEmpty(characterId))
            {
                return null;
            }

            return _variants.TryGetValue(characterId, out StoryVariantLine line) ? line : null;
        }
    }

    /// <summary>Named scene containing an ordered sequence of story beats.</summary>
    /// <remarks>Pre: title non-null; beats non-null. Post: immutable. Side effects: none.</remarks>
    public sealed class StorySceneDef
    {
        /// <summary>Creates a story scene.</summary>
        /// <remarks>Pre: beats non-null. Post: immutable. Side effects: none.</remarks>
        public StorySceneDef(string title, IReadOnlyList<StoryBeatDef> beats)
        {
            Contract.Requires(beats != null, "beats required");
            Title = title ?? string.Empty;
            Beats = beats;
        }

        /// <summary>Localized scene heading.</summary>
        public string Title { get; }

        /// <summary>Ordered beats in this scene.</summary>
        public IReadOnlyList<StoryBeatDef> Beats { get; }
    }

    /// <summary>Compiled L2 story script definition (one markdown file under docs/story/chapters/).</summary>
    /// <remarks>Pre: id non-empty; scenes non-empty. Post: immutable. Side effects: none.</remarks>
    public sealed class StoryScriptDef
    {
        /// <summary>Creates a compiled story script definition.</summary>
        /// <remarks>Pre: id, code, part, title non-empty; flag lists and scenes non-null. Post: immutable. Side effects: none.</remarks>
        public StoryScriptDef(
            string id,
            string code,
            string chapter,
            string part,
            string title,
            string sourcePath,
            int anchorSettlement,
            string legacyEventId,
            IReadOnlyList<string> requiredFlags,
            IReadOnlyList<string> completionFlags,
            IReadOnlyList<StorySceneDef> scenes)
        {
            Contract.Requires(!string.IsNullOrEmpty(id), "id required");
            Contract.Requires(requiredFlags != null, "requiredFlags required");
            Contract.Requires(completionFlags != null, "completionFlags required");
            Contract.Requires(scenes != null && scenes.Count > 0, "scenes must be non-empty");
            Id = id;
            Code = code ?? id;
            Chapter = chapter ?? string.Empty;
            Part = part ?? "part1";
            Title = title ?? id;
            SourcePath = sourcePath ?? string.Empty;
            AnchorSettlement = anchorSettlement;
            LegacyEventId = legacyEventId ?? string.Empty;
            RequiredFlags = requiredFlags;
            CompletionFlags = completionFlags;
            Scenes = scenes;
        }

        /// <summary>Unique snake_case script id (markdown filename stem).</summary>
        public string Id { get; }

        /// <summary>Short display code such as Ch.00-S01, Side-A, or Egg-01.</summary>
        public string Code { get; }

        /// <summary>Parent chapter title.</summary>
        public string Chapter { get; }

        /// <summary>Group key: part1, part2, side, or egg.</summary>
        public string Part { get; }

        /// <summary>Script display title.</summary>
        public string Title { get; }

        /// <summary>Original markdown path relative to repository root.</summary>
        public string SourcePath { get; }

        /// <summary>Mother Planet settlement anchor (0..8), or -1 for Cradle Moon / global.</summary>
        public int AnchorSettlement { get; }

        /// <summary>Optional legacy event id linking this script to an existing encounter rule.</summary>
        public string LegacyEventId { get; }

        /// <summary>Registry flag ids required before this script unlocks.</summary>
        public IReadOnlyList<string> RequiredFlags { get; }

        /// <summary>Registry flag ids written when this script completes.</summary>
        public IReadOnlyList<string> CompletionFlags { get; }

        /// <summary>Ordered scenes of this script.</summary>
        public IReadOnlyList<StorySceneDef> Scenes { get; }
    }

    /// <summary>Active three-protagonist ring assignment used to resolve story placeholders and variants.</summary>
    /// <remarks>Pre: valid ring ids or null (defaults to ye_chengxi -> luo_en -> yumori_sumiha). Post: immutable. Side effects: none.</remarks>
    public readonly struct StoryCastContext
    {
        /// <summary>Creates a cast context.</summary>
        /// <remarks>Pre: none (empty strings fall back to canonical ring). Post: all ids populated. Side effects: none.</remarks>
        public StoryCastContext(string protagonistId, string friendId, string rivalId, string companionId = null)
        {
            ProtagonistId = string.IsNullOrEmpty(protagonistId) ? "ye_chengxi" : protagonistId;
            FriendId = string.IsNullOrEmpty(friendId) ? "luo_en" : friendId;
            RivalId = string.IsNullOrEmpty(rivalId) ? "yumori_sumiha" : rivalId;
            CompanionId = string.IsNullOrEmpty(companionId) ? FriendId : companionId;
        }

        /// <summary>Ring id of the player protagonist.</summary>
        public string ProtagonistId { get; }

        /// <summary>Ring id of the assigned friend.</summary>
        public string FriendId { get; }

        /// <summary>Ring id of the assigned rival.</summary>
        public string RivalId { get; }

        /// <summary>Ring id of the active NG+ companion (defaults to Friend).</summary>
        public string CompanionId { get; }
    }

    /// <summary>Resolved display payload for one story beat under a concrete cast.</summary>
    /// <remarks>Pre: produced by <see cref="StoryScriptResolver"/>. Post: non-null strings with placeholders expanded. Side effects: none.</remarks>
    public readonly struct StoryResolvedLine
    {
        /// <summary>Creates a resolved story line.</summary>
        /// <remarks>Pre: none. Post: nulls normalized to empty strings. Side effects: none.</remarks>
        public StoryResolvedLine(StoryBeatKind kind, string speaker, string stage, string body, string speakerCharacterId)
        {
            Kind = kind;
            Speaker = speaker ?? string.Empty;
            Stage = stage ?? string.Empty;
            Body = body ?? string.Empty;
            SpeakerCharacterId = speakerCharacterId ?? string.Empty;
        }

        /// <summary>Beat type.</summary>
        public StoryBeatKind Kind { get; }

        /// <summary>Resolved speaker label.</summary>
        public string Speaker { get; }

        /// <summary>Resolved stage direction.</summary>
        public string Stage { get; }

        /// <summary>Resolved display text (shared line plus variant line when both exist).</summary>
        public string Body { get; }

        /// <summary>Ring id of the speaking protagonist/friend/rival/companion when applicable, else empty.</summary>
        public string SpeakerCharacterId { get; }
    }
}
