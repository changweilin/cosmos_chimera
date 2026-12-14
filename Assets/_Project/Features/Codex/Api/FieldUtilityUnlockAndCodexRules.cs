using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Codex
{
    /// <summary>Quest line grouping for field utility (life skill) unlock side quests (P4-11).</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum FieldUtilityQuestLine
    {
        /// <summary>Exploration and terrain traversal utilities (e.g., open_obstacle, dive, swim, fly).</summary>
        ExplorationAndTraversal = 0,

        /// <summary>Combat and capture assistance utilities (e.g., catch_rate_up, weather_control).</summary>
        CombatAndCaptureSupport = 1,

        /// <summary>Gathering and ecological supply utilities (e.g., cast_net, harvest_crops).</summary>
        GatheringAndSupply = 2,

        /// <summary>Crafting, forging, and cooking progression utilities.</summary>
        CraftingAndCooking = 3,

        /// <summary>Advanced terrain immunity trial utilities (e.g., immune_laboratory, immune_volcano).</summary>
        TerrainImmunityTrial = 4,
    }

    /// <summary>Reason why a field utility unlock attempt succeeded or was refused.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum FieldUtilityUnlockFailure
    {
        /// <summary>All unlock conditions are satisfied.</summary>
        None = 0,

        /// <summary>This field utility is already unlocked.</summary>
        AlreadyUnlocked = 1,

        /// <summary>A required prerequisite field utility has not been unlocked yet.</summary>
        MissingPrerequisiteUtility = 2,

        /// <summary>The associated unlock quest has not been completed yet.</summary>
        QuestNotCompleted = 3,

        /// <summary>Player has not reached the required forging/crafting count.</summary>
        InsufficientCraftingMilestones = 4,

        /// <summary>Player has not reached the required cooked-dish count.</summary>
        InsufficientCookingMilestones = 5,

        /// <summary>Player has not reached the required gathered-resource count.</summary>
        InsufficientGatheringMilestones = 6,

        /// <summary>Current planet danger tier is below the rule minimum.</summary>
        InsufficientPlanetTier = 7,
    }

    /// <summary>Life-skill production/gathering activity categories tracked for Codex milestones.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum LifeSkillActivityKind
    {
        /// <summary>Cooking dishes (Features/Food).</summary>
        Cooking = 0,

        /// <summary>Forging or crafting equipment and items (Features/Crafting).</summary>
        Forging = 1,

        /// <summary>Gathering ingredients, crops, seafood, or minerals.</summary>
        Gathering = 2,
    }

    /// <summary>Pure data rule defining how one field utility quest unlocks and wires into Codex.</summary>
    /// <remarks>Pre: utilityId and questId non-empty. Post: immutable. Side effects: none.</remarks>
    public readonly struct FieldUtilityUnlockRule
    {
        /// <summary>Creates a field utility unlock rule.</summary>
        /// <remarks>
        /// Pre: utilityId and questId non-empty; questLine defined; all minimums &gt;= 0.
        /// Post: CodexSkillId defaults to "fu_" + utilityId when omitted.
        /// Side effects: none.
        /// </remarks>
        public FieldUtilityUnlockRule(
            string utilityId,
            string questId,
            FieldUtilityQuestLine questLine,
            string requiredPrerequisiteUtilityId = null,
            int minPlanetTier = 0,
            int minCookedDishes = 0,
            int minForgedItems = 0,
            int minGatheredResources = 0,
            string codexSkillId = null)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(utilityId), "utilityId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(questId), "questId is required");
            Contract.Requires(Enum.IsDefined(typeof(FieldUtilityQuestLine), questLine), "questLine must be defined");
            Contract.Requires(minPlanetTier >= 0, "minPlanetTier must be >= 0");
            Contract.Requires(minCookedDishes >= 0, "minCookedDishes must be >= 0");
            Contract.Requires(minForgedItems >= 0, "minForgedItems must be >= 0");
            Contract.Requires(minGatheredResources >= 0, "minGatheredResources must be >= 0");

            UtilityId = utilityId;
            QuestId = questId;
            QuestLine = questLine;
            RequiredPrerequisiteUtilityId = string.IsNullOrWhiteSpace(requiredPrerequisiteUtilityId) ? null : requiredPrerequisiteUtilityId;
            MinPlanetTier = minPlanetTier;
            MinCookedDishes = minCookedDishes;
            MinForgedItems = minForgedItems;
            MinGatheredResources = minGatheredResources;
            CodexSkillId = string.IsNullOrWhiteSpace(codexSkillId) ? "fu_" + utilityId : codexSkillId;
        }

        /// <summary>Canonical snake_case field utility id from Data/field-utilities/field-utilities.json.</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public string UtilityId { get; }

        /// <summary>Quest id that must be completed to unlock this utility.</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public string QuestId { get; }

        /// <summary>Quest line category.</summary>
        /// <remarks>Pre: none. Post: defined value. Side effects: none.</remarks>
        public FieldUtilityQuestLine QuestLine { get; }

        /// <summary>Optional prerequisite utility id that must already be unlocked, or null.</summary>
        /// <remarks>Pre: none. Post: null or non-empty. Side effects: none.</remarks>
        public string RequiredPrerequisiteUtilityId { get; }

        /// <summary>Minimum planet danger tier required (0 = juvenile/landing, 1 = adolescent, 2 = adult).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int MinPlanetTier { get; }

        /// <summary>Minimum cumulative dishes cooked before unlock.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int MinCookedDishes { get; }

        /// <summary>Minimum cumulative items forged/crafted before unlock.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int MinForgedItems { get; }

        /// <summary>Minimum cumulative resources gathered before unlock.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int MinGatheredResources { get; }

        /// <summary>Codex skill entry id recorded under <see cref="CodexEvent.SkillAcquired"/> upon unlock.</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public string CodexSkillId { get; }
    }

    /// <summary>Result of evaluating whether a field utility rule can currently be unlocked.</summary>
    /// <remarks>Pre: produced by <see cref="FieldUtilityUnlockTracker.EvaluateUnlock"/>. Post: immutable. Side effects: none.</remarks>
    public readonly struct FieldUtilityUnlockEvaluation
    {
        /// <summary>Creates an unlock evaluation result.</summary>
        /// <remarks>
        /// Pre: utilityId non-empty; failureReason defined.
        /// Post: CanUnlock == (failureReason == FieldUtilityUnlockFailure.None).
        /// Side effects: none.
        /// </remarks>
        public FieldUtilityUnlockEvaluation(string utilityId, FieldUtilityUnlockFailure failureReason)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(utilityId), "utilityId is required");
            Contract.Requires(Enum.IsDefined(typeof(FieldUtilityUnlockFailure), failureReason), "failureReason must be defined");

            UtilityId = utilityId;
            FailureReason = failureReason;
        }

        /// <summary>Target utility id evaluated.</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public string UtilityId { get; }

        /// <summary>First unsatisfied condition, or <see cref="FieldUtilityUnlockFailure.None"/> when eligible.</summary>
        /// <remarks>Pre: none. Post: defined value. Side effects: none.</remarks>
        public FieldUtilityUnlockFailure FailureReason { get; }

        /// <summary>True iff all unlock requirements are met.</summary>
        /// <remarks>Pre: none. Post: == (FailureReason == None). Side effects: none.</remarks>
        public bool CanUnlock => FailureReason == FieldUtilityUnlockFailure.None;
    }

    /// <summary>Aggregated life-skill milestone and Codex skill progress statistics (P4-11).</summary>
    /// <remarks>Pre: produced by <see cref="FieldUtilityUnlockTracker.ComputeCodexStatistics"/>. Post: immutable. Side effects: none.</remarks>
    public readonly struct CodexLifeSkillStatistics
    {
        /// <summary>Creates a Codex life-skill statistics snapshot.</summary>
        /// <remarks>
        /// Pre: all counts &gt;= 0; milestone tiers in 0..4.
        /// Post: properties equal arguments.
        /// Side effects: none.
        /// </remarks>
        public CodexLifeSkillStatistics(
            int unlockedFieldUtilitiesCount,
            int totalCookedDishes,
            int uniqueRecipesCookedCount,
            int totalForgedItems,
            int uniqueBlueprintsForgedCount,
            int totalGatheredResources,
            int uniqueGatherablesCollectedCount,
            int cookingMilestoneTier,
            int forgingMilestoneTier,
            int gatheringMilestoneTier,
            int codexSkillsBasicCount,
            int codexSkillsCompleteCount)
        {
            Contract.Requires(
                unlockedFieldUtilitiesCount >= 0 && totalCookedDishes >= 0 && uniqueRecipesCookedCount >= 0 &&
                totalForgedItems >= 0 && uniqueBlueprintsForgedCount >= 0 && totalGatheredResources >= 0 &&
                uniqueGatherablesCollectedCount >= 0 && codexSkillsBasicCount >= 0 && codexSkillsCompleteCount >= 0,
                "statistics counts must be >= 0");
            Contract.Requires(
                cookingMilestoneTier >= 0 && cookingMilestoneTier <= 4 &&
                forgingMilestoneTier >= 0 && forgingMilestoneTier <= 4 &&
                gatheringMilestoneTier >= 0 && gatheringMilestoneTier <= 4,
                "milestone tiers must be in 0..4");

            UnlockedFieldUtilitiesCount = unlockedFieldUtilitiesCount;
            TotalCookedDishes = totalCookedDishes;
            UniqueRecipesCookedCount = uniqueRecipesCookedCount;
            TotalForgedItems = totalForgedItems;
            UniqueBlueprintsForgedCount = uniqueBlueprintsForgedCount;
            TotalGatheredResources = totalGatheredResources;
            UniqueGatherablesCollectedCount = uniqueGatherablesCollectedCount;
            CookingMilestoneTier = cookingMilestoneTier;
            ForgingMilestoneTier = forgingMilestoneTier;
            GatheringMilestoneTier = gatheringMilestoneTier;
            CodexSkillsBasicCount = codexSkillsBasicCount;
            CodexSkillsCompleteCount = codexSkillsCompleteCount;
        }

        /// <summary>Number of distinct field utilities unlocked.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int UnlockedFieldUtilitiesCount { get; }

        /// <summary>Total dishes cooked across runs.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int TotalCookedDishes { get; }

        /// <summary>Distinct recipe IDs cooked.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int UniqueRecipesCookedCount { get; }

        /// <summary>Total items forged or crafted across runs.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int TotalForgedItems { get; }

        /// <summary>Distinct blueprint IDs forged or crafted.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int UniqueBlueprintsForgedCount { get; }

        /// <summary>Total resources gathered across runs.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int TotalGatheredResources { get; }

        /// <summary>Distinct gatherable IDs collected.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int UniqueGatherablesCollectedCount { get; }

        /// <summary>Cooking milestone tier (0..4).</summary>
        /// <remarks>Pre: none. Post: in 0..4. Side effects: none.</remarks>
        public int CookingMilestoneTier { get; }

        /// <summary>Forging milestone tier (0..4).</summary>
        /// <remarks>Pre: none. Post: in 0..4. Side effects: none.</remarks>
        public int ForgingMilestoneTier { get; }

        /// <summary>Gathering milestone tier (0..4).</summary>
        /// <remarks>Pre: none. Post: in 0..4. Side effects: none.</remarks>
        public int GatheringMilestoneTier { get; }

        /// <summary>Number of <see cref="CodexKind.Skill"/> entries at <see cref="CodexLevel.Basic"/> in CodexProgress.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int CodexSkillsBasicCount { get; }

        /// <summary>Number of <see cref="CodexKind.Skill"/> entries at <see cref="CodexLevel.Complete"/> in CodexProgress.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int CodexSkillsCompleteCount { get; }
    }

    /// <summary>
    /// Pure C# field utility quest unlock evaluator and Codex life-skill statistics wiring (P4-11).
    /// </summary>
    /// <remarks>
    /// Pre: single-threaded use. Post: monotonic progression (unlocked utilities and milestones never regress);
    ///      zero engine dependency.
    /// Side effects: mutates in-memory tracker state and optionally records <see cref="CodexEvent.SkillAcquired"/>
    ///               into a supplied <see cref="CodexProgress"/> instance.
    /// </remarks>
    public sealed class FieldUtilityUnlockTracker
    {
        /// <summary>Version of the unlock and milestone rule set.</summary>
        /// <remarks>Pre: none. Post: constant &gt;= 1. Side effects: none.</remarks>
        public const int RulesVersion = 1;

        private readonly HashSet<string> _unlockedUtilities = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _completedQuests = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _uniqueCookedRecipes = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _uniqueForgedBlueprints = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _uniqueGatherables = new HashSet<string>(StringComparer.Ordinal);

        private int _totalCookedDishes;
        private int _totalForgedItems;
        private int _totalGatheredResources;

        /// <summary>Marks a field utility unlock quest as completed idempotently.</summary>
        /// <remarks>
        /// Pre: questId non-empty.
        /// Post: questId is recorded as completed; returns true iff this call newly added it.
        /// Side effects: updates completed quest set.
        /// </remarks>
        public bool MarkQuestCompleted(string questId)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(questId), "questId is required");
            return _completedQuests.Add(questId);
        }

        /// <summary>Returns whether <paramref name="utilityId"/> has already been unlocked.</summary>
        /// <remarks>
        /// Pre: utilityId non-empty.
        /// Post: true iff unlocked.
        /// Side effects: none.
        /// </remarks>
        public bool IsUtilityUnlocked(string utilityId)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(utilityId), "utilityId is required");
            return _unlockedUtilities.Contains(utilityId);
        }

        /// <summary>Records a cooking, forging, or gathering completion for milestone and Codex statistics.</summary>
        /// <remarks>
        /// Pre: kind defined; itemId non-empty; count &gt;= 1.
        /// Post: cumulative total and unique item set updated monotonically; returns new cumulative total for <paramref name="kind"/>.
        /// Side effects: updates in-memory activity counters and unique ID sets.
        /// </remarks>
        public int RecordActivity(LifeSkillActivityKind kind, string itemId, int count = 1)
        {
            Contract.Requires(Enum.IsDefined(typeof(LifeSkillActivityKind), kind), "kind must be defined");
            Contract.Requires(!string.IsNullOrWhiteSpace(itemId), "itemId is required");
            Contract.Requires(count >= 1, "count must be >= 1");

            switch (kind)
            {
                case LifeSkillActivityKind.Cooking:
                    _uniqueCookedRecipes.Add(itemId);
                    _totalCookedDishes = checked(_totalCookedDishes + count);
                    return _totalCookedDishes;
                case LifeSkillActivityKind.Forging:
                    _uniqueForgedBlueprints.Add(itemId);
                    _totalForgedItems = checked(_totalForgedItems + count);
                    return _totalForgedItems;
                default:
                    _uniqueGatherables.Add(itemId);
                    _totalGatheredResources = checked(_totalGatheredResources + count);
                    return _totalGatheredResources;
            }
        }

        /// <summary>Evaluates whether <paramref name="rule"/> is eligible to unlock at <paramref name="currentPlanetTier"/>.</summary>
        /// <remarks>
        /// Pre: currentPlanetTier &gt;= 0.
        /// Post: returns a deterministic <see cref="FieldUtilityUnlockEvaluation"/> without mutating state.
        /// Side effects: none.
        /// </remarks>
        public FieldUtilityUnlockEvaluation EvaluateUnlock(in FieldUtilityUnlockRule rule, int currentPlanetTier)
        {
            Contract.Requires(currentPlanetTier >= 0, "currentPlanetTier must be >= 0");

            if (_unlockedUtilities.Contains(rule.UtilityId))
            {
                return new FieldUtilityUnlockEvaluation(rule.UtilityId, FieldUtilityUnlockFailure.AlreadyUnlocked);
            }

            if (rule.RequiredPrerequisiteUtilityId != null && !_unlockedUtilities.Contains(rule.RequiredPrerequisiteUtilityId))
            {
                return new FieldUtilityUnlockEvaluation(rule.UtilityId, FieldUtilityUnlockFailure.MissingPrerequisiteUtility);
            }

            if (!_completedQuests.Contains(rule.QuestId))
            {
                return new FieldUtilityUnlockEvaluation(rule.UtilityId, FieldUtilityUnlockFailure.QuestNotCompleted);
            }

            if (currentPlanetTier < rule.MinPlanetTier)
            {
                return new FieldUtilityUnlockEvaluation(rule.UtilityId, FieldUtilityUnlockFailure.InsufficientPlanetTier);
            }

            if (_totalCookedDishes < rule.MinCookedDishes)
            {
                return new FieldUtilityUnlockEvaluation(rule.UtilityId, FieldUtilityUnlockFailure.InsufficientCookingMilestones);
            }

            if (_totalForgedItems < rule.MinForgedItems)
            {
                return new FieldUtilityUnlockEvaluation(rule.UtilityId, FieldUtilityUnlockFailure.InsufficientCraftingMilestones);
            }

            if (_totalGatheredResources < rule.MinGatheredResources)
            {
                return new FieldUtilityUnlockEvaluation(rule.UtilityId, FieldUtilityUnlockFailure.InsufficientGatheringMilestones);
            }

            return new FieldUtilityUnlockEvaluation(rule.UtilityId, FieldUtilityUnlockFailure.None);
        }

        /// <summary>Attempts to unlock the utility in <paramref name="rule"/> and sync its acquisition into <paramref name="codex"/>.</summary>
        /// <remarks>
        /// Pre: currentPlanetTier &gt;= 0; codex may be null.
        /// Post: returns true iff unlocked; when true, <see cref="IsUtilityUnlocked"/> becomes true and
        ///       <paramref name="codex"/> (if non-null) records <see cref="CodexEvent.SkillAcquired"/> for <c>rule.CodexSkillId</c>.
        /// Side effects: mutates this tracker and <paramref name="codex"/> only when eligible.
        /// </remarks>
        public bool TryUnlockAndSyncCodex(
            in FieldUtilityUnlockRule rule,
            int currentPlanetTier,
            CodexProgress codex,
            out FieldUtilityUnlockEvaluation evaluation)
        {
            evaluation = EvaluateUnlock(rule, currentPlanetTier);
            if (!evaluation.CanUnlock)
            {
                return false;
            }

            _unlockedUtilities.Add(rule.UtilityId);
            if (codex != null)
            {
                codex.Record(CodexEvent.SkillAcquired, rule.CodexSkillId);
            }

            Contract.Ensures(_unlockedUtilities.Contains(rule.UtilityId), "utility must be unlocked after success");
            return true;
        }

        /// <summary>Computes aggregated life-skill milestones and Codex skill statistics.</summary>
        /// <remarks>
        /// Pre: codex may be null (in which case Codex skill counts report 0).
        /// Post: returned struct reflects current tracker counts, milestone tiers (0..4), and Codex skill snapshot.
        /// Side effects: none (read-only snapshot).
        /// </remarks>
        public CodexLifeSkillStatistics ComputeCodexStatistics(CodexProgress codex = null)
        {
            int basicSkills = 0;
            int completeSkills = 0;

            if (codex != null)
            {
                IReadOnlyList<CodexRecord> snapshot = codex.Snapshot();
                for (int i = 0; i < snapshot.Count; i++)
                {
                    if (snapshot[i].Kind != CodexKind.Skill)
                    {
                        continue;
                    }

                    if (snapshot[i].Level == CodexLevel.Complete)
                    {
                        completeSkills++;
                    }
                    else if (snapshot[i].Level == CodexLevel.Basic)
                    {
                        basicSkills++;
                    }
                }
            }

            return new CodexLifeSkillStatistics(
                _unlockedUtilities.Count,
                _totalCookedDishes,
                _uniqueCookedRecipes.Count,
                _totalForgedItems,
                _uniqueForgedBlueprints.Count,
                _totalGatheredResources,
                _uniqueGatherables.Count,
                ComputeMilestoneTier(_totalCookedDishes),
                ComputeMilestoneTier(_totalForgedItems),
                ComputeMilestoneTier(_totalGatheredResources),
                basicSkills,
                completeSkills);
        }

        /// <summary>Returns all unlocked field utility IDs in deterministic ordinal order.</summary>
        /// <remarks>Pre: none. Post: sorted ascending by StringComparer.Ordinal. Side effects: allocates.</remarks>
        public IReadOnlyList<string> GetUnlockedUtilitiesSorted()
        {
            var list = new List<string>(_unlockedUtilities);
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        /// <summary>Maps a cumulative life-skill activity count to its Codex milestone tier (0..4).</summary>
        /// <remarks>
        /// Pre: totalCount &gt;= 0.
        /// Post: 0 (&lt;1), 1 (1..4), 2 (5..14), 3 (15..29), 4 (&gt;=30).
        /// Side effects: none.
        /// </remarks>
        public static int ComputeMilestoneTier(int totalCount)
        {
            Contract.Requires(totalCount >= 0, "totalCount must be >= 0");
            if (totalCount >= 30) return 4;
            if (totalCount >= 15) return 3;
            if (totalCount >= 5) return 2;
            if (totalCount >= 1) return 1;
            return 0;
        }

        /// <summary>Returns representative canonical field utility unlock rules grounded in field-utilities.json.</summary>
        /// <remarks>Pre: none. Post: non-empty deterministic rule list. Side effects: allocates.</remarks>
        public static IReadOnlyList<FieldUtilityUnlockRule> BuildDefaultCatalogRules()
        {
            return new[]
            {
                new FieldUtilityUnlockRule("open_obstacle", "quest_open_obstacle", FieldUtilityQuestLine.ExplorationAndTraversal, null, 0, 0, 1, 0, "fu_move_open_obstacle"),
                new FieldUtilityUnlockRule("swim", "quest_swim", FieldUtilityQuestLine.ExplorationAndTraversal, null, 0, 0, 0, 2, "fu_move_swim"),
                new FieldUtilityUnlockRule("dive", "quest_dive", FieldUtilityQuestLine.ExplorationAndTraversal, "swim", 1, 0, 0, 5, "fu_move_dive"),
                new FieldUtilityUnlockRule("fly", "quest_fly", FieldUtilityQuestLine.ExplorationAndTraversal, "open_obstacle", 1, 2, 2, 0, "fu_move_fly"),
                new FieldUtilityUnlockRule("catch_rate_up", "quest_catch_rate_up", FieldUtilityQuestLine.CombatAndCaptureSupport, null, 0, 0, 1, 0, "fu_trait_catch_rate_up"),
                new FieldUtilityUnlockRule("weather_control", "quest_weather_control", FieldUtilityQuestLine.CombatAndCaptureSupport, null, 1, 3, 0, 3, "fu_move_weather_control"),
                new FieldUtilityUnlockRule("cast_net", "quest_cast_net", FieldUtilityQuestLine.GatheringAndSupply, null, 0, 1, 0, 3, "fu_move_cast_net"),
                new FieldUtilityUnlockRule("harvest_crops", "quest_harvest_crops", FieldUtilityQuestLine.GatheringAndSupply, null, 0, 2, 0, 5, "fu_move_harvest_crops"),
                new FieldUtilityUnlockRule("immune_laboratory", "quest_trial_laboratory", FieldUtilityQuestLine.TerrainImmunityTrial, null, 1, 0, 3, 0, "fu_trait_immune_laboratory"),
                new FieldUtilityUnlockRule("immune_volcano", "quest_trial_volcano", FieldUtilityQuestLine.TerrainImmunityTrial, null, 2, 3, 3, 5, "fu_trait_immune_volcano"),
            };
        }
    }
}
