using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Codex
{
    /// <summary>Stable achievement grouping categories aligned with achievement.schema.json (P7-13 / SM-16).</summary>
    /// <remarks>Pre: none. Post: values remain stable for persistence and Steam mapping. Side effects: none.</remarks>
    public enum AchievementCategory
    {
        Story = 0,
        Codex = 1,
        Capture = 2,
        Mythic = 3,
        Combat = 4,
        Homestead = 5,
        Crafting = 6,
        Exploration = 7,
        Multiplayer = 8,
        Mastery = 9,
    }

    /// <summary>Achievement rarity and milestone tier.</summary>
    /// <remarks>Pre: none. Post: ordered from bronze to platinum. Side effects: none.</remarks>
    public enum AchievementTier
    {
        Bronze = 0,
        Silver = 1,
        Gold = 2,
        Platinum = 3,
    }

    /// <summary>Supported deterministic achievement rule kinds decoupled from platform SDKs.</summary>
    /// <remarks>Pre: none. Post: matches Data/schemas/achievement.schema.json ruleType enum. Side effects: none.</remarks>
    public enum AchievementRuleType
    {
        MetricThreshold = 0,
        StoryEventAll = 1,
        StoryEventAny = 2,
        MythicCapturedAll = 3,
        MythicCapturedCount = 4,
        CodexEntriesAll = 5,
        CompoundAll = 6,
    }

    /// <summary>Evaluation state for a single achievement against a player snapshot.</summary>
    /// <remarks>Pre: none. Post: monotonic progression from Locked to Unlocked. Side effects: none.</remarks>
    public enum AchievementStatus
    {
        Locked = 0,
        InProgress = 1,
        Unlocked = 2,
    }

    /// <summary>Canonical metric key constants referenced by achievements.json and snapshot builders.</summary>
    /// <remarks>Pre: none. Post: immutable snake_case keys. Side effects: none.</remarks>
    public static class AchievementMetricKeys
    {
        public const string TrialsCompleted = "trials_completed";
        public const string CodexCreaturesBasic = "codex_creatures_basic";
        public const string CodexCreaturesComplete = "codex_creatures_complete";
        public const string CodexCharactersComplete = "codex_characters_complete";
        public const string CodexSkillsComplete = "codex_skills_complete";
        public const string CreaturesCapturedTotal = "creatures_captured_total";
        public const string EggsHatchedTotal = "eggs_hatched_total";
        public const string DistinctElementsCaptured = "distinct_elements_captured";
        public const string BattlesWon = "battles_won";
        public const string TrainersDefeated = "trainers_defeated";
        public const string BossWinsWithoutFaint = "boss_wins_without_faint";
        public const string HomesteadsLiberated = "homesteads_liberated";
        public const string HomesteadSlotsUnlocked = "homestead_slots_unlocked";
        public const string HomesteadProductionClaims = "homestead_production_claims";
        public const string ItemsCraftedTotal = "items_crafted_total";
        public const string DishesCookedTotal = "dishes_cooked_total";
        public const string FieldUtilitiesUnlocked = "field_utilities_unlocked";
        public const string SettlementsVisited = "settlements_visited";
        public const string CoopOrArenaWins = "coop_or_arena_wins";
    }

    /// <summary>Immutable specification of a single achievement unlock condition or compound rule.</summary>
    /// <remarks>Pre: constructed via static factory methods with validated parameters. Post: immutable. Side effects: none.</remarks>
    public sealed class AchievementRuleSpec
    {
        private readonly string[] _requiredTokens;
        private readonly AchievementRuleSpec[] _subRules;

        private AchievementRuleSpec(
            AchievementRuleType ruleType,
            string metricKey,
            int targetValue,
            string[] requiredTokens,
            AchievementRuleSpec[] subRules)
        {
            RuleType = ruleType;
            MetricKey = metricKey ?? string.Empty;
            TargetValue = targetValue;
            _requiredTokens = requiredTokens ?? Array.Empty<string>();
            _subRules = subRules ?? Array.Empty<AchievementRuleSpec>();
        }

        /// <summary>Type of evaluation rule.</summary>
        /// <remarks>Pre: initialized. Post: defined AchievementRuleType. Side effects: none.</remarks>
        public AchievementRuleType RuleType { get; }

        /// <summary>Metric key checked for MetricThreshold rules; empty for other rule types.</summary>
        /// <remarks>Pre: initialized. Post: non-null string. Side effects: none.</remarks>
        public string MetricKey { get; }

        /// <summary>Positive integer threshold for threshold or count rules.</summary>
        /// <remarks>Pre: initialized. Post: positive integer for threshold/count rules, else 0. Side effects: none.</remarks>
        public int TargetValue { get; }

        /// <summary>Required story flags, mythic IDs, or codex entry keys.</summary>
        /// <remarks>Pre: initialized. Post: non-null read-only list. Side effects: none.</remarks>
        public IReadOnlyList<string> RequiredTokens => _requiredTokens;

        /// <summary>Child rules for CompoundAll specifications.</summary>
        /// <remarks>Pre: initialized. Post: non-null read-only list. Side effects: none.</remarks>
        public IReadOnlyList<AchievementRuleSpec> SubRules => _subRules;

        /// <summary>Creates a numeric metric threshold rule (metric &gt;= targetValue).</summary>
        /// <remarks>Pre: metricKey is non-whitespace; targetValue &gt;= 1. Post: returns immutable MetricThreshold rule. Side effects: none.</remarks>
        public static AchievementRuleSpec MetricThreshold(string metricKey, int targetValue)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(metricKey), "metricKey is required");
            Contract.Requires(targetValue >= 1, "targetValue must be >= 1");
            return new AchievementRuleSpec(AchievementRuleType.MetricThreshold, metricKey.Trim(), targetValue, null, null);
        }

        /// <summary>Creates a rule requiring every specified story event flag to be completed.</summary>
        /// <remarks>Pre: requiredFlags is non-null with at least 1 non-whitespace flag. Post: returns immutable StoryEventAll rule. Side effects: none.</remarks>
        public static AchievementRuleSpec StoryEventAll(IReadOnlyList<string> requiredFlags)
        {
            return new AchievementRuleSpec(AchievementRuleType.StoryEventAll, string.Empty, 0, CopyValidatedTokens(requiredFlags, "requiredFlags"), null);
        }

        /// <summary>Creates a rule requiring at least one of the specified story event flags to be completed.</summary>
        /// <remarks>Pre: requiredFlags is non-null with at least 1 non-whitespace flag. Post: returns immutable StoryEventAny rule. Side effects: none.</remarks>
        public static AchievementRuleSpec StoryEventAny(IReadOnlyList<string> requiredFlags)
        {
            return new AchievementRuleSpec(AchievementRuleType.StoryEventAny, string.Empty, 0, CopyValidatedTokens(requiredFlags, "requiredFlags"), null);
        }

        /// <summary>Creates a rule requiring every specified mythic beast ID to be captured.</summary>
        /// <remarks>Pre: requiredMythicIds is non-null with at least 1 non-whitespace ID. Post: returns immutable MythicCapturedAll rule. Side effects: none.</remarks>
        public static AchievementRuleSpec MythicCapturedAll(IReadOnlyList<string> requiredMythicIds)
        {
            return new AchievementRuleSpec(AchievementRuleType.MythicCapturedAll, string.Empty, 0, CopyValidatedTokens(requiredMythicIds, "requiredMythicIds"), null);
        }

        /// <summary>Creates a rule requiring at least targetCount distinct mythic beasts to be captured.</summary>
        /// <remarks>Pre: targetCount &gt;= 1. Post: returns immutable MythicCapturedCount rule. Side effects: none.</remarks>
        public static AchievementRuleSpec MythicCapturedCount(int targetCount)
        {
            Contract.Requires(targetCount >= 1, "targetCount must be >= 1");
            return new AchievementRuleSpec(AchievementRuleType.MythicCapturedCount, string.Empty, targetCount, null, null);
        }

        /// <summary>Creates a rule requiring every specified codex entry ID to reach Complete level.</summary>
        /// <remarks>Pre: requiredCodexIds is non-null with at least 1 non-whitespace ID. Post: returns immutable CodexEntriesAll rule. Side effects: none.</remarks>
        public static AchievementRuleSpec CodexEntriesAll(IReadOnlyList<string> requiredCodexIds)
        {
            return new AchievementRuleSpec(AchievementRuleType.CodexEntriesAll, string.Empty, 0, CopyValidatedTokens(requiredCodexIds, "requiredCodexIds"), null);
        }

        /// <summary>Creates a compound rule requiring all child sub-rules to be satisfied.</summary>
        /// <remarks>Pre: subRules is non-null with at least 2 non-null rules. Post: returns immutable CompoundAll rule. Side effects: none.</remarks>
        public static AchievementRuleSpec CompoundAll(IReadOnlyList<AchievementRuleSpec> subRules)
        {
            Contract.Requires(subRules != null && subRules.Count >= 2, "CompoundAll requires at least 2 sub-rules");
            var copy = new AchievementRuleSpec[subRules.Count];
            for (int i = 0; i < subRules.Count; i++)
            {
                Contract.Requires(subRules[i] != null, "sub-rule must not be null");
                copy[i] = subRules[i];
            }
            return new AchievementRuleSpec(AchievementRuleType.CompoundAll, string.Empty, 0, null, copy);
        }

        private static string[] CopyValidatedTokens(IReadOnlyList<string> source, string paramName)
        {
            Contract.Requires(source != null && source.Count >= 1, paramName + " must contain at least 1 entry");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var list = new List<string>(source.Count);
            for (int i = 0; i < source.Count; i++)
            {
                string raw = source[i];
                Contract.Requires(!string.IsNullOrWhiteSpace(raw), paramName + " entries must be non-empty");
                string trimmed = raw.Trim();
                if (seen.Add(trimmed))
                {
                    list.Add(trimmed);
                }
            }
            return list.ToArray();
        }
    }

    /// <summary>Immutable definition of one platform-decoupled achievement.</summary>
    /// <remarks>Pre: validated constructor arguments. Post: immutable record. Side effects: none.</remarks>
    public sealed class AchievementDefinition
    {
        /// <summary>Creates a new achievement definition.</summary>
        /// <remarks>Pre: id and steamApiName non-whitespace; category and tier defined; displayOrder &gt;= 1; rule non-null. Post: immutable definition initialized. Side effects: none.</remarks>
        public AchievementDefinition(
            string id,
            string steamApiName,
            AchievementCategory category,
            AchievementTier tier,
            bool isHidden,
            int displayOrder,
            string steamStatName,
            AchievementRuleSpec rule)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(id), "id is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(steamApiName), "steamApiName is required");
            Contract.Requires(Enum.IsDefined(typeof(AchievementCategory), category), "category must be defined");
            Contract.Requires(Enum.IsDefined(typeof(AchievementTier), tier), "tier must be defined");
            Contract.Requires(displayOrder >= 1, "displayOrder must be >= 1");
            Contract.Requires(rule != null, "rule is required");

            Id = id.Trim();
            SteamApiName = steamApiName.Trim();
            Category = category;
            Tier = tier;
            IsHidden = isHidden;
            DisplayOrder = displayOrder;
            SteamStatName = string.IsNullOrWhiteSpace(steamStatName) ? string.Empty : steamStatName.Trim();
            Rule = rule;
        }

        /// <summary>Canonical snake_case achievement identifier.</summary>
        /// <remarks>Pre: initialized. Post: non-empty string. Side effects: none.</remarks>
        public string Id { get; }

        /// <summary>Platform-facing Steamworks API name (e.g., ACH_STORY_FIRST_STEPS).</summary>
        /// <remarks>Pre: initialized. Post: non-empty string. Side effects: none.</remarks>
        public string SteamApiName { get; }

        /// <summary>Grouping category.</summary>
        /// <remarks>Pre: initialized. Post: defined AchievementCategory. Side effects: none.</remarks>
        public AchievementCategory Category { get; }

        /// <summary>Rarity tier.</summary>
        /// <remarks>Pre: initialized. Post: defined AchievementTier. Side effects: none.</remarks>
        public AchievementTier Tier { get; }

        /// <summary>True when details remain hidden until unlocked.</summary>
        /// <remarks>Pre: initialized. Post: boolean value. Side effects: none.</remarks>
        public bool IsHidden { get; }

        /// <summary>Deterministic UI display sort order (1-based).</summary>
        /// <remarks>Pre: initialized. Post: &gt;= 1. Side effects: none.</remarks>
        public int DisplayOrder { get; }

        /// <summary>Optional Steamworks stat name for progress sync, or empty string.</summary>
        /// <remarks>Pre: initialized. Post: non-null string. Side effects: none.</remarks>
        public string SteamStatName { get; }

        /// <summary>Deterministic unlock condition rule.</summary>
        /// <remarks>Pre: initialized. Post: non-null AchievementRuleSpec. Side effects: none.</remarks>
        public AchievementRuleSpec Rule { get; }
    }

    /// <summary>Pure immutable gameplay state snapshot aggregated from LobbySave, Codex, and Story layers.</summary>
    /// <remarks>Pre: metric counts must be non-negative. Post: defensively copied immutable snapshot. Side effects: none.</remarks>
    public sealed class AchievementProgressSnapshot
    {
        private readonly Dictionary<string, int> _metrics;
        private readonly HashSet<string> _completedStoryEvents;
        private readonly HashSet<string> _capturedMythicIds;
        private readonly HashSet<string> _completedCodexIds;
        private readonly HashSet<string> _previouslyUnlockedIds;

        /// <summary>Creates an immutable player progress snapshot for deterministic achievement evaluation.</summary>
        /// <remarks>Pre: saveFormatVersion &gt;= 1; any provided metric values &gt;= 0. Post: all collections defensively copied. Side effects: none.</remarks>
        public AchievementProgressSnapshot(
            int saveFormatVersion,
            IReadOnlyDictionary<string, int> metrics = null,
            IEnumerable<string> completedStoryEvents = null,
            IEnumerable<string> capturedMythicIds = null,
            IEnumerable<string> completedCodexIds = null,
            IEnumerable<string> previouslyUnlockedIds = null)
        {
            Contract.Requires(saveFormatVersion >= 1, "saveFormatVersion must be >= 1");

            SaveFormatVersion = saveFormatVersion;
            _metrics = new Dictionary<string, int>(StringComparer.Ordinal);
            if (metrics != null)
            {
                foreach (var kv in metrics)
                {
                    Contract.Requires(!string.IsNullOrWhiteSpace(kv.Key), "metric key must be non-empty");
                    Contract.Requires(kv.Value >= 0, "metric value must be >= 0");
                    _metrics[kv.Key.Trim()] = kv.Value;
                }
            }

            _completedStoryEvents = CopySet(completedStoryEvents);
            _capturedMythicIds = CopySet(capturedMythicIds);
            _completedCodexIds = CopySet(completedCodexIds);
            _previouslyUnlockedIds = CopySet(previouslyUnlockedIds);
        }

        /// <summary>Save schema format version that produced this snapshot.</summary>
        /// <remarks>Pre: initialized. Post: &gt;= 1. Side effects: none.</remarks>
        public int SaveFormatVersion { get; }

        /// <summary>Number of distinct captured mythic beasts in this snapshot.</summary>
        /// <remarks>Pre: initialized. Post: &gt;= 0. Side effects: none.</remarks>
        public int CapturedMythicCount => _capturedMythicIds.Count;

        /// <summary>Reads a non-negative metric value by key, returning 0 when absent.</summary>
        /// <remarks>Pre: metricKey is non-whitespace. Post: returns &gt;= 0. Side effects: none.</remarks>
        public int GetMetric(string metricKey)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(metricKey), "metricKey is required");
            return _metrics.TryGetValue(metricKey.Trim(), out int value) ? value : 0;
        }

        /// <summary>Checks whether a story event flag is completed.</summary>
        /// <remarks>Pre: eventId is non-whitespace. Post: returns true iff present. Side effects: none.</remarks>
        public bool HasStoryEvent(string eventId)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(eventId), "eventId is required");
            return _completedStoryEvents.Contains(eventId.Trim());
        }

        /// <summary>Checks whether a mythic beast ID has been captured.</summary>
        /// <remarks>Pre: mythicId is non-whitespace. Post: returns true iff present. Side effects: none.</remarks>
        public bool HasCapturedMythic(string mythicId)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(mythicId), "mythicId is required");
            return _capturedMythicIds.Contains(mythicId.Trim());
        }

        /// <summary>Checks whether a codex entry ID has reached Complete level.</summary>
        /// <remarks>Pre: codexId is non-whitespace. Post: returns true iff present. Side effects: none.</remarks>
        public bool HasCompletedCodexEntry(string codexId)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(codexId), "codexId is required");
            return _completedCodexIds.Contains(codexId.Trim());
        }

        /// <summary>Checks whether an achievement ID was already unlocked in a prior evaluation.</summary>
        /// <remarks>Pre: achievementId is non-whitespace. Post: returns true iff previously unlocked. Side effects: none.</remarks>
        public bool WasPreviouslyUnlocked(string achievementId)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(achievementId), "achievementId is required");
            return _previouslyUnlockedIds.Contains(achievementId.Trim());
        }

        /// <summary>Helper that derives creature/character/skill Codex metric counts from a <see cref="CodexProgress"/> instance.</summary>
        /// <remarks>Pre: codex is non-null. Post: populates Basic/Complete creature, character, and skill metric keys plus completed entry IDs. Side effects: none.</remarks>
        public static void ExtractCodexCounts(
            CodexProgress codex,
            out int creaturesBasic,
            out int creaturesComplete,
            out int charactersComplete,
            out int skillsComplete,
            out IReadOnlyList<string> completedIds)
        {
            Contract.Requires(codex != null, "codex is required");
            var snapshot = codex.Snapshot();
            creaturesBasic = 0;
            creaturesComplete = 0;
            charactersComplete = 0;
            skillsComplete = 0;
            var ids = new List<string>();

            for (int i = 0; i < snapshot.Count; i++)
            {
                CodexRecord rec = snapshot[i];
                if (rec.Kind == CodexKind.Creature)
                {
                    if (rec.Level == CodexLevel.Basic || rec.Level == CodexLevel.Complete)
                    {
                        creaturesBasic++;
                    }
                    if (rec.Level == CodexLevel.Complete)
                    {
                        creaturesComplete++;
                        ids.Add(rec.Id);
                    }
                }
                else if (rec.Kind == CodexKind.Character && rec.Level == CodexLevel.Complete)
                {
                    charactersComplete++;
                    ids.Add(rec.Id);
                }
                else if (rec.Kind == CodexKind.Skill && rec.Level == CodexLevel.Complete)
                {
                    skillsComplete++;
                    ids.Add(rec.Id);
                }
            }

            ids.Sort(StringComparer.Ordinal);
            completedIds = ids;
        }

        private static HashSet<string> CopySet(IEnumerable<string> items)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (items == null)
            {
                return set;
            }
            foreach (string item in items)
            {
                if (!string.IsNullOrWhiteSpace(item))
                {
                    set.Add(item.Trim());
                }
            }
            return set;
        }
    }

    /// <summary>Deterministic evaluation outcome for a single achievement.</summary>
    /// <remarks>Pre: constructed by AchievementEvaluator. Post: immutable value with progressPermille in 0..1000. Side effects: none.</remarks>
    public readonly struct AchievementEvaluationEntry
    {
        /// <summary>Creates a single evaluation entry.</summary>
        /// <remarks>Pre: id and steamApiName non-empty; targetValue &gt;= 1; currentValue &gt;= 0; progressPermille in 0..1000. Post: fields preserved. Side effects: none.</remarks>
        public AchievementEvaluationEntry(
            string id,
            string steamApiName,
            AchievementStatus status,
            int currentValue,
            int targetValue,
            int progressPermille,
            bool newlyUnlocked)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(id), "id is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(steamApiName), "steamApiName is required");
            Contract.Requires(Enum.IsDefined(typeof(AchievementStatus), status), "status must be defined");
            Contract.Requires(currentValue >= 0, "currentValue must be >= 0");
            Contract.Requires(targetValue >= 1, "targetValue must be >= 1");
            Contract.Requires(progressPermille >= 0 && progressPermille <= 1000, "progressPermille must be in 0..1000");

            Id = id;
            SteamApiName = steamApiName;
            Status = status;
            CurrentValue = currentValue;
            TargetValue = targetValue;
            ProgressPermille = progressPermille;
            NewlyUnlocked = newlyUnlocked;
        }

        /// <summary>Achievement identifier.</summary>
        /// <remarks>Pre: initialized. Post: non-empty string. Side effects: none.</remarks>
        public string Id { get; }

        /// <summary>Mapped Steamworks API identifier.</summary>
        /// <remarks>Pre: initialized. Post: non-empty string. Side effects: none.</remarks>
        public string SteamApiName { get; }

        /// <summary>Current unlock status.</summary>
        /// <remarks>Pre: initialized. Post: defined AchievementStatus. Side effects: none.</remarks>
        public AchievementStatus Status { get; }

        /// <summary>Clamped current progress count (0..TargetValue).</summary>
        /// <remarks>Pre: initialized. Post: 0 &lt;= CurrentValue &lt;= TargetValue. Side effects: none.</remarks>
        public int CurrentValue { get; }

        /// <summary>Target progress count (&gt;= 1).</summary>
        /// <remarks>Pre: initialized. Post: &gt;= 1. Side effects: none.</remarks>
        public int TargetValue { get; }

        /// <summary>Integer progress permille (0..1000) for deterministic UI and Steam sync.</summary>
        /// <remarks>Pre: initialized. Post: 0..1000; equals 1000 iff Unlocked. Side effects: none.</remarks>
        public int ProgressPermille { get; }

        /// <summary>True when unlocked in this evaluation and not present in previouslyUnlockedIds.</summary>
        /// <remarks>Pre: initialized. Post: implies Status == Unlocked. Side effects: none.</remarks>
        public bool NewlyUnlocked { get; }
    }

    /// <summary>Immutable deterministic evaluation result across an entire achievement catalog.</summary>
    /// <remarks>Pre: constructed by AchievementEvaluator.Evaluate. Post: all lists deterministically ordered by DisplayOrder then Id. Side effects: none.</remarks>
    public sealed class AchievementEvaluationResult
    {
        /// <summary>Creates an evaluation result.</summary>
        /// <remarks>Pre: all lists non-null. Post: immutable summary with integer completion permille. Side effects: none.</remarks>
        public AchievementEvaluationResult(
            IReadOnlyList<AchievementEvaluationEntry> allEntries,
            IReadOnlyList<AchievementEvaluationEntry> unlockedEntries,
            IReadOnlyList<AchievementEvaluationEntry> newlyUnlockedEntries,
            IReadOnlyList<AchievementEvaluationEntry> inProgressEntries,
            IReadOnlyList<AchievementEvaluationEntry> lockedEntries)
        {
            Contract.Requires(allEntries != null, "allEntries is required");
            Contract.Requires(unlockedEntries != null, "unlockedEntries is required");
            Contract.Requires(newlyUnlockedEntries != null, "newlyUnlockedEntries is required");
            Contract.Requires(inProgressEntries != null, "inProgressEntries is required");
            Contract.Requires(lockedEntries != null, "lockedEntries is required");

            AllEntries = allEntries;
            UnlockedEntries = unlockedEntries;
            NewlyUnlockedEntries = newlyUnlockedEntries;
            InProgressEntries = inProgressEntries;
            LockedEntries = lockedEntries;
            TotalCount = allEntries.Count;
            UnlockedCount = unlockedEntries.Count;
            CompletionPermille = TotalCount == 0 ? 0 : (int)((UnlockedCount * 1000L) / TotalCount);
        }

        /// <summary>All evaluated achievements in deterministic display order.</summary>
        /// <remarks>Pre: initialized. Post: non-null list. Side effects: none.</remarks>
        public IReadOnlyList<AchievementEvaluationEntry> AllEntries { get; }

        /// <summary>All currently unlocked achievements (including previously unlocked).</summary>
        /// <remarks>Pre: initialized. Post: non-null list. Side effects: none.</remarks>
        public IReadOnlyList<AchievementEvaluationEntry> UnlockedEntries { get; }

        /// <summary>Achievements unlocked in this evaluation that were not previously unlocked.</summary>
        /// <remarks>Pre: initialized. Post: non-null list. Side effects: none.</remarks>
        public IReadOnlyList<AchievementEvaluationEntry> NewlyUnlockedEntries { get; }

        /// <summary>Achievements with partial progress (&gt; 0 and &lt; target).</summary>
        /// <remarks>Pre: initialized. Post: non-null list. Side effects: none.</remarks>
        public IReadOnlyList<AchievementEvaluationEntry> InProgressEntries { get; }

        /// <summary>Achievements with zero progress and not yet unlocked.</summary>
        /// <remarks>Pre: initialized. Post: non-null list. Side effects: none.</remarks>
        public IReadOnlyList<AchievementEvaluationEntry> LockedEntries { get; }

        /// <summary>Total number of evaluated achievements.</summary>
        /// <remarks>Pre: initialized. Post: &gt;= 0. Side effects: none.</remarks>
        public int TotalCount { get; }

        /// <summary>Number of unlocked achievements.</summary>
        /// <remarks>Pre: initialized. Post: 0 &lt;= UnlockedCount &lt;= TotalCount. Side effects: none.</remarks>
        public int UnlockedCount { get; }

        /// <summary>Overall completion ratio in integer permille (0..1000).</summary>
        /// <remarks>Pre: initialized. Post: 0..1000. Side effects: none.</remarks>
        public int CompletionPermille { get; }
    }

    /// <summary>Pure .NET deterministic achievement evaluator decoupled from UnityEngine and Steamworks.</summary>
    /// <remarks>Pre: definitions and snapshot are non-null and contain no duplicate IDs. Post: deterministic, side-effect-free evaluation. Side effects: none.</remarks>
    public static class AchievementEvaluator
    {
        /// <summary>Evaluates all achievement definitions deterministically against the given player snapshot.</summary>
        /// <remarks>Pre: definitions and snapshot are non-null; definition IDs are unique. Post: returns ordered Unlocked, NewlyUnlocked, InProgress, and Locked lists; previously unlocked achievements never regress. Side effects: none.</remarks>
        public static AchievementEvaluationResult Evaluate(
            IReadOnlyList<AchievementDefinition> definitions,
            AchievementProgressSnapshot snapshot)
        {
            Contract.Requires(definitions != null, "definitions is required");
            Contract.Requires(snapshot != null, "snapshot is required");

            var ordered = new List<AchievementDefinition>(definitions.Count);
            var seenIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < definitions.Count; i++)
            {
                AchievementDefinition def = definitions[i];
                Contract.Requires(def != null, "definition must not be null");
                Contract.Requires(seenIds.Add(def.Id), "duplicate achievement definition id: " + def.Id);
                ordered.Add(def);
            }

            ordered.Sort((a, b) =>
            {
                int orderCmp = a.DisplayOrder.CompareTo(b.DisplayOrder);
                return orderCmp != 0 ? orderCmp : string.CompareOrdinal(a.Id, b.Id);
            });

            var allEntries = new List<AchievementEvaluationEntry>(ordered.Count);
            var unlockedEntries = new List<AchievementEvaluationEntry>();
            var newlyUnlockedEntries = new List<AchievementEvaluationEntry>();
            var inProgressEntries = new List<AchievementEvaluationEntry>();
            var lockedEntries = new List<AchievementEvaluationEntry>();

            for (int i = 0; i < ordered.Count; i++)
            {
                AchievementEvaluationEntry entry = EvaluateSingle(ordered[i], snapshot);
                allEntries.Add(entry);
                if (entry.Status == AchievementStatus.Unlocked)
                {
                    unlockedEntries.Add(entry);
                    if (entry.NewlyUnlocked)
                    {
                        newlyUnlockedEntries.Add(entry);
                    }
                }
                else if (entry.Status == AchievementStatus.InProgress)
                {
                    inProgressEntries.Add(entry);
                }
                else
                {
                    lockedEntries.Add(entry);
                }
            }

            return new AchievementEvaluationResult(
                allEntries,
                unlockedEntries,
                newlyUnlockedEntries,
                inProgressEntries,
                lockedEntries);
        }

        /// <summary>Evaluates a single achievement definition against a player snapshot.</summary>
        /// <remarks>Pre: definition and snapshot are non-null. Post: returns monotonic entry with ProgressPermille in 0..1000. Side effects: none.</remarks>
        public static AchievementEvaluationEntry EvaluateSingle(
            AchievementDefinition definition,
            AchievementProgressSnapshot snapshot)
        {
            Contract.Requires(definition != null, "definition is required");
            Contract.Requires(snapshot != null, "snapshot is required");

            EvaluateRule(definition.Rule, snapshot, out int current, out int target, out bool satisfied);

            bool wasUnlocked = snapshot.WasPreviouslyUnlocked(definition.Id);
            if (wasUnlocked || satisfied)
            {
                return new AchievementEvaluationEntry(
                    definition.Id,
                    definition.SteamApiName,
                    AchievementStatus.Unlocked,
                    target,
                    target,
                    1000,
                    !wasUnlocked);
            }

            int clampedCurrent = current < 0 ? 0 : (current >= target ? target - 1 : current);
            int permille = (int)((clampedCurrent * 1000L) / target);
            if (permille >= 1000)
            {
                permille = 999;
            }

            AchievementStatus status = clampedCurrent > 0
                ? AchievementStatus.InProgress
                : AchievementStatus.Locked;

            return new AchievementEvaluationEntry(
                definition.Id,
                definition.SteamApiName,
                status,
                clampedCurrent,
                target,
                permille,
                false);
        }

        private static void EvaluateRule(
            AchievementRuleSpec rule,
            AchievementProgressSnapshot snapshot,
            out int current,
            out int target,
            out bool satisfied)
        {
            switch (rule.RuleType)
            {
                case AchievementRuleType.MetricThreshold:
                {
                    target = rule.TargetValue;
                    int metric = snapshot.GetMetric(rule.MetricKey);
                    current = metric >= target ? target : metric;
                    satisfied = metric >= target;
                    return;
                }
                case AchievementRuleType.StoryEventAll:
                {
                    IReadOnlyList<string> flags = rule.RequiredTokens;
                    target = flags.Count;
                    int matched = 0;
                    for (int i = 0; i < flags.Count; i++)
                    {
                        if (snapshot.HasStoryEvent(flags[i]))
                        {
                            matched++;
                        }
                    }
                    current = matched;
                    satisfied = matched == target;
                    return;
                }
                case AchievementRuleType.StoryEventAny:
                {
                    IReadOnlyList<string> flags = rule.RequiredTokens;
                    target = 1;
                    bool any = false;
                    for (int i = 0; i < flags.Count; i++)
                    {
                        if (snapshot.HasStoryEvent(flags[i]))
                        {
                            any = true;
                            break;
                        }
                    }
                    current = any ? 1 : 0;
                    satisfied = any;
                    return;
                }
                case AchievementRuleType.MythicCapturedAll:
                {
                    IReadOnlyList<string> ids = rule.RequiredTokens;
                    target = ids.Count;
                    int matched = 0;
                    for (int i = 0; i < ids.Count; i++)
                    {
                        if (snapshot.HasCapturedMythic(ids[i]))
                        {
                            matched++;
                        }
                    }
                    current = matched;
                    satisfied = matched == target;
                    return;
                }
                case AchievementRuleType.MythicCapturedCount:
                {
                    target = rule.TargetValue;
                    int count = snapshot.CapturedMythicCount;
                    current = count >= target ? target : count;
                    satisfied = count >= target;
                    return;
                }
                case AchievementRuleType.CodexEntriesAll:
                {
                    IReadOnlyList<string> ids = rule.RequiredTokens;
                    target = ids.Count;
                    int matched = 0;
                    for (int i = 0; i < ids.Count; i++)
                    {
                        if (snapshot.HasCompletedCodexEntry(ids[i]))
                        {
                            matched++;
                        }
                    }
                    current = matched;
                    satisfied = matched == target;
                    return;
                }
                case AchievementRuleType.CompoundAll:
                {
                    IReadOnlyList<AchievementRuleSpec> subRules = rule.SubRules;
                    target = subRules.Count;
                    int passed = 0;
                    for (int i = 0; i < subRules.Count; i++)
                    {
                        EvaluateRule(subRules[i], snapshot, out _, out _, out bool subOk);
                        if (subOk)
                        {
                            passed++;
                        }
                    }
                    current = passed;
                    satisfied = passed == target;
                    return;
                }
                default:
                    throw new ArgumentOutOfRangeException(nameof(rule), rule.RuleType, "unsupported AchievementRuleType");
            }
        }
    }
}
