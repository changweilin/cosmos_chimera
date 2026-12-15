using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Codex
{
    /// <summary>Slot kind occupied by a creature's field utility skill under the strict 1-active + 1-passive rule.</summary>
    /// <remarks>Pre: none. Post: stable enum values. Side effects: none.</remarks>
    public enum FieldUtilitySlotKind
    {
        /// <summary>No field utility occupies this slot.</summary>
        None = 0,

        /// <summary>Field utility occupies the signature active move slot (fu_move_*).</summary>
        ActiveMove = 1,

        /// <summary>Field utility occupies the passive trait slot (fu_trait_*).</summary>
        PassiveTrait = 2,
    }

    /// <summary>Narrative origin of the quest that unlocks a field utility's out-of-combat effect.</summary>
    /// <remarks>Pre: none. Post: stable enum values. Side effects: none.</remarks>
    public enum FieldUtilityQuestSource
    {
        /// <summary>Unlocked through one of the 20 main-story progression milestones.</summary>
        MainStory = 0,

        /// <summary>Unlocked through one of the 60 dedicated field-utility side quests.</summary>
        SideQuest = 1,

        /// <summary>Unlocked through a terrain immunity trial boss encounter.</summary>
        TerrainTrial = 2,
    }

    /// <summary>Roster placement and capture vessel category determining whether a creature's field utility is active.</summary>
    /// <remarks>Pre: none. Post: stable enum values. Side effects: none.</remarks>
    public enum FieldUtilityPartnerVesselKind
    {
        /// <summary>Main roster slot: both active-move and passive-trait field utilities activate when unlocked.</summary>
        MainSlot = 0,

        /// <summary>Talisman card partner: only unlocked ActiveMove (fu_move_*) field utilities activate.</summary>
        TalismanCard = 1,

        /// <summary>Glass bead partner: only unlocked PassiveTrait (fu_trait_*) field utilities activate.</summary>
        GlassBead = 2,

        /// <summary>Rubik's cube partner: grants overload or elemental bonuses only; never activates field utilities.</summary>
        RubiksCube = 3,
    }

    /// <summary>Outcome of evaluating whether a creature's field utility is active outside combat.</summary>
    /// <remarks>Pre: none. Post: stable enum values. Side effects: none.</remarks>
    public enum FieldUtilityActivationStatus
    {
        /// <summary>Utility is unlocked and valid for the slot/vessel; both combat and out-of-combat effects work.</summary>
        ActiveFieldAndCombat = 0,

        /// <summary>Quest is not completed yet; skill still functions normally in combat but out-of-combat effect is locked.</summary>
        CombatOnlyLocked = 1,

        /// <summary>Partner vessel category does not match the utility's slot kind (e.g. TalismanCard with PassiveTrait).</summary>
        InactiveVesselMismatch = 2,

        /// <summary>Creature violates the strict 1-active + 1-passive rule (both slots contain field utilities or wrong prefix).</summary>
        InactiveInvalidSlotCombination = 3,

        /// <summary>Utility violates the creatures.md rule that field utilities cannot be 3-star (only 1 or 2 stars allowed).</summary>
        InactiveInvalidStarTier = 4,

        /// <summary>Utility identifier is not registered in the quest unlock catalog.</summary>
        UnknownUtility = 5,
    }

    /// <summary>Bitmask flags enumerating every unmet prerequisite when checking field-utility quest eligibility.</summary>
    /// <remarks>Pre: none. Post: stable bitmask values. Side effects: none.</remarks>
    [Flags]
    public enum FieldUtilityQuestBlockReason
    {
        /// <summary>All quest prerequisites are satisfied.</summary>
        None = 0,

        /// <summary>Quest has already been completed.</summary>
        AlreadyCompleted = 1 << 0,

        /// <summary>Main story chapter is below the required threshold.</summary>
        MainStoryChapterTooLow = 1 << 1,

        /// <summary>Planet danger tier is below the required threshold.</summary>
        PlanetTierTooLow = 1 << 2,

        /// <summary>One or more prerequisite quests have not been completed.</summary>
        MissingPrerequisiteQuest = 1 << 3,

        /// <summary>Required trainer profession battle count has not been reached.</summary>
        InsufficientTrainerBattles = 1 << 4,

        /// <summary>Required life-skill activity milestone count has not been reached.</summary>
        InsufficientActivityMilestones = 1 << 5,
    }

    /// <summary>Immutable pure-data specification for a single field-utility unlock quest (P4-11).</summary>
    /// <remarks>
    /// Pre: utilityId and questId are non-empty; starTier is 1 or 2 (field utilities have no 3-star tier per creatures.md).
    /// Post: all properties are immutable and normalized.
    /// Side effects: none.
    /// </remarks>
    public sealed class FieldUtilityQuestUnlockSpec
    {
        /// <summary>Maximum allowed star tier for any field utility skill per creatures.md.</summary>
        /// <remarks>Pre: none. Post: constant 2. Side effects: none.</remarks>
        public const int MaxFieldUtilityStarTier = 2;

        private readonly string[] _prerequisiteQuestIds;

        /// <summary>Creates an immutable field-utility quest unlock specification.</summary>
        /// <remarks>
        /// Pre: utilityId and questId are non-empty; slotKind is ActiveMove or PassiveTrait; starTier is 1..2;
        ///      requiredMainStoryChapter, minPlanetTier, requiredTrainerBattles, and minActivityMilestones are &gt;= 0.
        /// Post: instance is immutable; prerequisite list is copied and deduplicated.
        /// Side effects: none.
        /// </remarks>
        public FieldUtilityQuestUnlockSpec(
            string utilityId,
            string questId,
            FieldUtilityQuestLine questLine,
            FieldUtilityQuestSource source,
            FieldUtilitySlotKind slotKind,
            int starTier,
            IReadOnlyList<string> prerequisiteQuestIds = null,
            int requiredMainStoryChapter = 0,
            int minPlanetTier = 0,
            string requiredTrainerProfessionId = null,
            int requiredTrainerBattles = 0,
            int minActivityMilestones = 0)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(utilityId), "utilityId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(questId), "questId is required");
            Contract.Requires(Enum.IsDefined(typeof(FieldUtilityQuestLine), questLine), "questLine must be defined");
            Contract.Requires(Enum.IsDefined(typeof(FieldUtilityQuestSource), source), "source must be defined");
            Contract.Requires(slotKind == FieldUtilitySlotKind.ActiveMove || slotKind == FieldUtilitySlotKind.PassiveTrait,
                "slotKind must be ActiveMove or PassiveTrait");
            Contract.Requires(starTier >= 1 && starTier <= MaxFieldUtilityStarTier,
                "field utility starTier must be 1 or 2 (no 3-star field utilities per creatures.md)");
            Contract.Requires(requiredMainStoryChapter >= 0, "requiredMainStoryChapter must be >= 0");
            Contract.Requires(minPlanetTier >= 0, "minPlanetTier must be >= 0");
            Contract.Requires(requiredTrainerBattles >= 0, "requiredTrainerBattles must be >= 0");
            Contract.Requires(minActivityMilestones >= 0, "minActivityMilestones must be >= 0");

            UtilityId = utilityId.Trim();
            QuestId = questId.Trim();
            QuestLine = questLine;
            Source = source;
            SlotKind = slotKind;
            StarTier = starTier;
            RequiredMainStoryChapter = requiredMainStoryChapter;
            MinPlanetTier = minPlanetTier;
            RequiredTrainerProfessionId = string.IsNullOrWhiteSpace(requiredTrainerProfessionId)
                ? null
                : requiredTrainerProfessionId.Trim();
            RequiredTrainerBattles = RequiredTrainerProfessionId == null ? 0 : requiredTrainerBattles;
            MinActivityMilestones = minActivityMilestones;
            ExpectedSkillId = (slotKind == FieldUtilitySlotKind.ActiveMove ? "fu_move_" : "fu_trait_") + UtilityId;
            CodexSkillId = "fu_" + UtilityId;

            if (prerequisiteQuestIds == null || prerequisiteQuestIds.Count == 0)
            {
                _prerequisiteQuestIds = Array.Empty<string>();
            }
            else
            {
                var dedup = new List<string>(prerequisiteQuestIds.Count);
                var seen = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < prerequisiteQuestIds.Count; i++)
                {
                    string raw = prerequisiteQuestIds[i];
                    Contract.Requires(!string.IsNullOrWhiteSpace(raw), "prerequisite quest id must be non-empty");
                    string trimmed = raw.Trim();
                    Contract.Requires(!string.Equals(trimmed, QuestId, StringComparison.Ordinal),
                        "quest cannot require itself as a prerequisite");
                    if (seen.Add(trimmed))
                    {
                        dedup.Add(trimmed);
                    }
                }

                dedup.Sort(StringComparer.Ordinal);
                _prerequisiteQuestIds = dedup.ToArray();
            }
        }

        /// <summary>Canonical snake_case field utility identifier (e.g. open_obstacle, dive).</summary>
        /// <remarks>Pre: none. Post: non-empty trimmed string. Side effects: none.</remarks>
        public string UtilityId { get; }

        /// <summary>Quest identifier whose completion unlocks this field utility.</summary>
        /// <remarks>Pre: none. Post: non-empty trimmed string. Side effects: none.</remarks>
        public string QuestId { get; }

        /// <summary>Quest line grouping for Codex progress tracking.</summary>
        /// <remarks>Pre: none. Post: defined enum value. Side effects: none.</remarks>
        public FieldUtilityQuestLine QuestLine { get; }

        /// <summary>Whether the unlock originates from main story, side quest, or terrain trial.</summary>
        /// <remarks>Pre: none. Post: defined enum value. Side effects: none.</remarks>
        public FieldUtilityQuestSource Source { get; }

        /// <summary>Whether the utility occupies ActiveMove or PassiveTrait.</summary>
        /// <remarks>Pre: none. Post: ActiveMove or PassiveTrait. Side effects: none.</remarks>
        public FieldUtilitySlotKind SlotKind { get; }

        /// <summary>Fixed star tier (1 or 2; 3-star is forbidden for field utilities).</summary>
        /// <remarks>Pre: none. Post: 1 or 2. Side effects: none.</remarks>
        public int StarTier { get; }

        /// <summary>Minimum main-story chapter required before the quest becomes eligible.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int RequiredMainStoryChapter { get; }

        /// <summary>Minimum planet danger tier required (0 = juvenile, 1 = adolescent, 2 = adult).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int MinPlanetTier { get; }

        /// <summary>Optional trainer profession id required before the quest unlocks, or null.</summary>
        /// <remarks>Pre: none. Post: null or non-empty. Side effects: none.</remarks>
        public string RequiredTrainerProfessionId { get; }

        /// <summary>Minimum cumulative battles against <see cref="RequiredTrainerProfessionId"/>.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int RequiredTrainerBattles { get; }

        /// <summary>Minimum cumulative life-skill activity milestones required.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int MinActivityMilestones { get; }

        /// <summary>Expected canonical skill id (fu_move_&lt;utility&gt; or fu_trait_&lt;utility&gt;).</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public string ExpectedSkillId { get; }

        /// <summary>Codex skill identifier recorded under SkillAcquired upon unlock.</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public string CodexSkillId { get; }

        /// <summary>Sorted deduplicated list of prerequisite quest ids.</summary>
        /// <remarks>Pre: none. Post: non-null read-only list. Side effects: none.</remarks>
        public IReadOnlyList<string> PrerequisiteQuestIds => _prerequisiteQuestIds;
    }

    /// <summary>Read-only player progression snapshot used as input to quest eligibility evaluation.</summary>
    /// <remarks>Pre: all counts &gt;= 0. Post: immutable view. Side effects: none.</remarks>
    public sealed class FieldUtilityPlayerProgressContext
    {
        private readonly HashSet<string> _completedQuestIds;
        private readonly Dictionary<string, int> _trainerBattlesByProfession;

        /// <summary>Creates a player progression context for evaluating field-utility quest eligibility.</summary>
        /// <remarks>
        /// Pre: mainStoryChapter, currentPlanetTier, and totalActivityMilestones are &gt;= 0.
        /// Post: defensive copies of quest and trainer battle collections are stored.
        /// Side effects: none.
        /// </remarks>
        public FieldUtilityPlayerProgressContext(
            int mainStoryChapter,
            int currentPlanetTier,
            int totalActivityMilestones,
            IEnumerable<string> completedQuestIds = null,
            IReadOnlyDictionary<string, int> trainerBattlesByProfession = null)
        {
            Contract.Requires(mainStoryChapter >= 0, "mainStoryChapter must be >= 0");
            Contract.Requires(currentPlanetTier >= 0, "currentPlanetTier must be >= 0");
            Contract.Requires(totalActivityMilestones >= 0, "totalActivityMilestones must be >= 0");

            MainStoryChapter = mainStoryChapter;
            CurrentPlanetTier = currentPlanetTier;
            TotalActivityMilestones = totalActivityMilestones;
            _completedQuestIds = new HashSet<string>(StringComparer.Ordinal);

            if (completedQuestIds != null)
            {
                foreach (string qid in completedQuestIds)
                {
                    if (!string.IsNullOrWhiteSpace(qid))
                    {
                        _completedQuestIds.Add(qid.Trim());
                    }
                }
            }

            _trainerBattlesByProfession = new Dictionary<string, int>(StringComparer.Ordinal);
            if (trainerBattlesByProfession != null)
            {
                foreach (KeyValuePair<string, int> kv in trainerBattlesByProfession)
                {
                    if (!string.IsNullOrWhiteSpace(kv.Key) && kv.Value > 0)
                    {
                        _trainerBattlesByProfession[kv.Key.Trim()] = kv.Value;
                    }
                }
            }
        }

        /// <summary>Current main story chapter reached by the player.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int MainStoryChapter { get; }

        /// <summary>Current planet danger tier being explored.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int CurrentPlanetTier { get; }

        /// <summary>Total cumulative life-skill activity milestones completed.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int TotalActivityMilestones { get; }

        /// <summary>Checks whether a quest id is recorded as completed.</summary>
        /// <remarks>Pre: none. Post: returns true iff questId is non-empty and in completed set. Side effects: none.</remarks>
        public bool HasCompletedQuest(string questId)
        {
            return !string.IsNullOrWhiteSpace(questId) && _completedQuestIds.Contains(questId.Trim());
        }

        /// <summary>Gets cumulative trainer battle count for a profession id.</summary>
        /// <remarks>Pre: none. Post: returns &gt;= 0. Side effects: none.</remarks>
        public int GetTrainerBattles(string professionId)
        {
            if (string.IsNullOrWhiteSpace(professionId))
            {
                return 0;
            }

            return _trainerBattlesByProfession.TryGetValue(professionId.Trim(), out int count) ? count : 0;
        }
    }

    /// <summary>Structured result of evaluating whether a player is eligible to accept or complete a field-utility quest.</summary>
    /// <remarks>Pre: constructed by <see cref="FieldUtilityQuestUnlockEvaluator"/>. Post: immutable. Side effects: none.</remarks>
    public sealed class FieldUtilityQuestEligibilityResult
    {
        /// <summary>Creates an eligibility evaluation result.</summary>
        /// <remarks>
        /// Pre: questId and utilityId non-empty.
        /// Post: IsEligible == (BlockReasons == FieldUtilityQuestBlockReason.None).
        /// Side effects: none.
        /// </remarks>
        public FieldUtilityQuestEligibilityResult(
            string questId,
            string utilityId,
            FieldUtilityQuestBlockReason blockReasons,
            IReadOnlyList<string> missingPrerequisiteQuestIds)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(questId), "questId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(utilityId), "utilityId is required");

            QuestId = questId;
            UtilityId = utilityId;
            BlockReasons = blockReasons;
            MissingPrerequisiteQuestIds = missingPrerequisiteQuestIds ?? Array.Empty<string>();
        }

        /// <summary>Evaluated quest identifier.</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public string QuestId { get; }

        /// <summary>Associated field utility identifier.</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public string UtilityId { get; }

        /// <summary>Bitmask of unmet prerequisites.</summary>
        /// <remarks>Pre: none. Post: None iff eligible. Side effects: none.</remarks>
        public FieldUtilityQuestBlockReason BlockReasons { get; }

        /// <summary>Sorted list of missing prerequisite quest identifiers.</summary>
        /// <remarks>Pre: none. Post: non-null list. Side effects: none.</remarks>
        public IReadOnlyList<string> MissingPrerequisiteQuestIds { get; }

        /// <summary>True when all prerequisites are satisfied and the quest is not yet completed.</summary>
        /// <remarks>Pre: none. Post: matches BlockReasons == None. Side effects: none.</remarks>
        public bool IsEligible => BlockReasons == FieldUtilityQuestBlockReason.None;
    }

    /// <summary>Result of validating a creature's field-utility activation outside combat.</summary>
    /// <remarks>Pre: constructed by <see cref="FieldUtilityQuestUnlockEvaluator"/>. Post: immutable. Side effects: none.</remarks>
    public readonly struct FieldUtilityActivationResult
    {
        /// <summary>Creates a field-utility activation check result.</summary>
        /// <remarks>
        /// Pre: status is defined; effectiveStarTier &gt;= 0.
        /// Post: IsFieldEffectActive == (status == ActiveFieldAndCombat).
        /// Side effects: none.
        /// </remarks>
        public FieldUtilityActivationResult(
            string utilityId,
            FieldUtilityActivationStatus status,
            int effectiveStarTier,
            bool combatSkillUsable)
        {
            Contract.Requires(Enum.IsDefined(typeof(FieldUtilityActivationStatus), status), "status must be defined");
            Contract.Requires(effectiveStarTier >= 0, "effectiveStarTier must be >= 0");

            UtilityId = utilityId ?? string.Empty;
            Status = status;
            EffectiveStarTier = effectiveStarTier;
            CombatSkillUsable = combatSkillUsable;
        }

        /// <summary>Resolved utility identifier, or empty if unknown/invalid.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string UtilityId { get; }

        /// <summary>Activation status classification.</summary>
        /// <remarks>Pre: none. Post: defined enum value. Side effects: none.</remarks>
        public FieldUtilityActivationStatus Status { get; }

        /// <summary>Star tier preserved for field utility (unaffected by partner 1-star combat downgrade).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int EffectiveStarTier { get; }

        /// <summary>Whether the underlying active move or passive trait still functions in combat.</summary>
        /// <remarks>Pre: none. Post: true when combat skill remains usable. Side effects: none.</remarks>
        public bool CombatSkillUsable { get; }

        /// <summary>True iff the out-of-combat field utility effect is active.</summary>
        /// <remarks>Pre: none. Post: matches Status == ActiveFieldAndCombat. Side effects: none.</remarks>
        public bool IsFieldEffectActive => Status == FieldUtilityActivationStatus.ActiveFieldAndCombat;
    }

    /// <summary>
    /// Pure C# rules engine for P4-11 field-utility quest prerequisites, DAG validation,
    /// strict 1-active + 1-passive slot verification, and partner vessel activation rules.
    /// </summary>
    /// <remarks>
    /// Pre: constructed with a non-empty acyclic list of unique <see cref="FieldUtilityQuestUnlockSpec"/> entries.
    /// Post: immutable after construction; all queries are deterministic and side-effect free.
    /// Side effects: none.
    /// </remarks>
    public sealed class FieldUtilityQuestUnlockEvaluator
    {
        private readonly Dictionary<string, FieldUtilityQuestUnlockSpec> _byQuestId;
        private readonly Dictionary<string, FieldUtilityQuestUnlockSpec> _byUtilityId;
        private readonly List<FieldUtilityQuestUnlockSpec> _orderedSpecs;

        /// <summary>Constructs an evaluator and validates uniqueness and acyclicity of the quest dependency graph.</summary>
        /// <remarks>
        /// Pre: specs is non-null and non-empty; every questId and utilityId is unique; prerequisite graph is a DAG.
        /// Post: evaluator is ready for deterministic queries.
        /// Side effects: none.
        /// </remarks>
        public FieldUtilityQuestUnlockEvaluator(IReadOnlyList<FieldUtilityQuestUnlockSpec> specs)
        {
            Contract.Requires(specs != null && specs.Count > 0, "specs must be non-null and non-empty");

            _byQuestId = new Dictionary<string, FieldUtilityQuestUnlockSpec>(specs.Count, StringComparer.Ordinal);
            _byUtilityId = new Dictionary<string, FieldUtilityQuestUnlockSpec>(specs.Count, StringComparer.Ordinal);
            _orderedSpecs = new List<FieldUtilityQuestUnlockSpec>(specs.Count);

            for (int i = 0; i < specs.Count; i++)
            {
                FieldUtilityQuestUnlockSpec spec = specs[i];
                Contract.Requires(spec != null, "spec entry cannot be null");
                Contract.Requires(!_byQuestId.ContainsKey(spec.QuestId), "duplicate questId: " + spec.QuestId);
                Contract.Requires(!_byUtilityId.ContainsKey(spec.UtilityId), "duplicate utilityId: " + spec.UtilityId);

                _byQuestId.Add(spec.QuestId, spec);
                _byUtilityId.Add(spec.UtilityId, spec);
                _orderedSpecs.Add(spec);
            }

            _orderedSpecs.Sort((a, b) => string.CompareOrdinal(a.QuestId, b.QuestId));
            ValidateAcyclicGraph();
        }

        /// <summary>Total number of registered field-utility unlock quest specifications.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public int SpecCount => _orderedSpecs.Count;

        /// <summary>Looks up a specification by quest identifier.</summary>
        /// <remarks>Pre: questId non-empty. Post: returns true and populates spec iff found. Side effects: none.</remarks>
        public bool TryGetByQuestId(string questId, out FieldUtilityQuestUnlockSpec spec)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(questId), "questId is required");
            return _byQuestId.TryGetValue(questId.Trim(), out spec);
        }

        /// <summary>Looks up a specification by utility identifier.</summary>
        /// <remarks>Pre: utilityId non-empty. Post: returns true and populates spec iff found. Side effects: none.</remarks>
        public bool TryGetByUtilityId(string utilityId, out FieldUtilityQuestUnlockSpec spec)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(utilityId), "utilityId is required");
            return _byUtilityId.TryGetValue(utilityId.Trim(), out spec);
        }

        /// <summary>Evaluates whether the player is currently eligible to unlock a specific quest.</summary>
        /// <remarks>
        /// Pre: questId is registered; progress is non-null.
        /// Post: returns structured result with exact block reasons and missing prerequisite quest ids.
        /// Side effects: none.
        /// </remarks>
        public FieldUtilityQuestEligibilityResult EvaluateQuestEligibility(
            string questId,
            FieldUtilityPlayerProgressContext progress)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(questId), "questId is required");
            Contract.Requires(progress != null, "progress is required");

            bool found = _byQuestId.TryGetValue(questId.Trim(), out FieldUtilityQuestUnlockSpec spec);
            Contract.Requires(found, "unknown questId: " + questId);

            FieldUtilityQuestBlockReason reasons = FieldUtilityQuestBlockReason.None;
            List<string> missingPrereqs = null;

            if (progress.HasCompletedQuest(spec.QuestId))
            {
                reasons |= FieldUtilityQuestBlockReason.AlreadyCompleted;
            }

            if (progress.MainStoryChapter < spec.RequiredMainStoryChapter)
            {
                reasons |= FieldUtilityQuestBlockReason.MainStoryChapterTooLow;
            }

            if (progress.CurrentPlanetTier < spec.MinPlanetTier)
            {
                reasons |= FieldUtilityQuestBlockReason.PlanetTierTooLow;
            }

            if (progress.TotalActivityMilestones < spec.MinActivityMilestones)
            {
                reasons |= FieldUtilityQuestBlockReason.InsufficientActivityMilestones;
            }

            if (spec.RequiredTrainerProfessionId != null &&
                progress.GetTrainerBattles(spec.RequiredTrainerProfessionId) < spec.RequiredTrainerBattles)
            {
                reasons |= FieldUtilityQuestBlockReason.InsufficientTrainerBattles;
            }

            for (int i = 0; i < spec.PrerequisiteQuestIds.Count; i++)
            {
                string prereq = spec.PrerequisiteQuestIds[i];
                if (!progress.HasCompletedQuest(prereq))
                {
                    reasons |= FieldUtilityQuestBlockReason.MissingPrerequisiteQuest;
                    if (missingPrereqs == null)
                    {
                        missingPrereqs = new List<string>();
                    }

                    missingPrereqs.Add(prereq);
                }
            }

            return new FieldUtilityQuestEligibilityResult(
                spec.QuestId,
                spec.UtilityId,
                reasons,
                missingPrereqs != null ? (IReadOnlyList<string>)missingPrereqs : Array.Empty<string>());
        }

        /// <summary>Returns all quests currently eligible to be accepted/completed, sorted by quest id.</summary>
        /// <remarks>
        /// Pre: progress is non-null.
        /// Post: returned list contains only quests with IsEligible == true, sorted ordinally.
        /// Side effects: none.
        /// </remarks>
        public IReadOnlyList<FieldUtilityQuestUnlockSpec> GetUnlockableNextQuests(
            FieldUtilityPlayerProgressContext progress)
        {
            Contract.Requires(progress != null, "progress is required");

            var eligible = new List<FieldUtilityQuestUnlockSpec>();
            for (int i = 0; i < _orderedSpecs.Count; i++)
            {
                FieldUtilityQuestUnlockSpec spec = _orderedSpecs[i];
                if (EvaluateQuestEligibility(spec.QuestId, progress).IsEligible)
                {
                    eligible.Add(spec);
                }
            }

            return eligible;
        }

        /// <summary>
        /// Evaluates whether a creature's equipped signature move and trait activate an out-of-combat field utility,
        /// enforcing creatures.md rules (strict 1-active + 1-passive, max 1 field utility, star tier 1..2,
        /// quest completion requirement, and partner vessel matching without star downgrade).
        /// </summary>
        /// <remarks>
        /// Pre: signatureMoveId and traitId are non-empty; vesselKind is defined; progress is non-null; skillStarTier &gt;= 1.
        /// Post: returns deterministic <see cref="FieldUtilityActivationResult"/>; locked utilities keep CombatSkillUsable == true.
        /// Side effects: none.
        /// </remarks>
        public FieldUtilityActivationResult EvaluateFieldActivation(
            string signatureMoveId,
            string traitId,
            int skillStarTier,
            FieldUtilityPartnerVesselKind vesselKind,
            FieldUtilityPlayerProgressContext progress)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(signatureMoveId), "signatureMoveId is required");
            Contract.Requires(!string.IsNullOrWhiteSpace(traitId), "traitId is required");
            Contract.Requires(skillStarTier >= 1, "skillStarTier must be >= 1");
            Contract.Requires(Enum.IsDefined(typeof(FieldUtilityPartnerVesselKind), vesselKind), "vesselKind must be defined");
            Contract.Requires(progress != null, "progress is required");

            string moveTrimmed = signatureMoveId.Trim();
            string traitTrimmed = traitId.Trim();

            bool moveIsFuMove = moveTrimmed.StartsWith("fu_move_", StringComparison.Ordinal);
            bool moveIsFuTrait = moveTrimmed.StartsWith("fu_trait_", StringComparison.Ordinal);
            bool traitIsFuTrait = traitTrimmed.StartsWith("fu_trait_", StringComparison.Ordinal);
            bool traitIsFuMove = traitTrimmed.StartsWith("fu_move_", StringComparison.Ordinal);

            // Reject misplaced prefixes (e.g. fu_trait_ in active slot or fu_move_ in passive slot) or dual field utilities.
            if (moveIsFuTrait || traitIsFuMove || (moveIsFuMove && traitIsFuTrait))
            {
                return new FieldUtilityActivationResult(
                    string.Empty,
                    FieldUtilityActivationStatus.InactiveInvalidSlotCombination,
                    0,
                    false);
            }

            if (!moveIsFuMove && !traitIsFuTrait)
            {
                return new FieldUtilityActivationResult(
                    string.Empty,
                    FieldUtilityActivationStatus.UnknownUtility,
                    0,
                    true);
            }

            FieldUtilitySlotKind detectedSlot = moveIsFuMove
                ? FieldUtilitySlotKind.ActiveMove
                : FieldUtilitySlotKind.PassiveTrait;
            string utilityId = moveIsFuMove
                ? moveTrimmed.Substring("fu_move_".Length)
                : traitTrimmed.Substring("fu_trait_".Length);

            if (skillStarTier > FieldUtilityQuestUnlockSpec.MaxFieldUtilityStarTier)
            {
                return new FieldUtilityActivationResult(
                    utilityId,
                    FieldUtilityActivationStatus.InactiveInvalidStarTier,
                    0,
                    false);
            }

            if (!_byUtilityId.TryGetValue(utilityId, out FieldUtilityQuestUnlockSpec spec))
            {
                return new FieldUtilityActivationResult(
                    utilityId,
                    FieldUtilityActivationStatus.UnknownUtility,
                    0,
                    true);
            }

            if (spec.SlotKind != detectedSlot)
            {
                return new FieldUtilityActivationResult(
                    utilityId,
                    FieldUtilityActivationStatus.InactiveInvalidSlotCombination,
                    0,
                    false);
            }

            // Before quest completion: out-of-combat effect is locked, but combat move/trait works normally.
            if (!progress.HasCompletedQuest(spec.QuestId))
            {
                return new FieldUtilityActivationResult(
                    utilityId,
                    FieldUtilityActivationStatus.CombatOnlyLocked,
                    spec.StarTier,
                    true);
            }

            // Partner vessel matching rule (creatures.md): MainSlot=all, TalismanCard=ActiveMove, GlassBead=PassiveTrait, RubiksCube=none.
            bool vesselAllowed = vesselKind == FieldUtilityPartnerVesselKind.MainSlot
                || (vesselKind == FieldUtilityPartnerVesselKind.TalismanCard && spec.SlotKind == FieldUtilitySlotKind.ActiveMove)
                || (vesselKind == FieldUtilityPartnerVesselKind.GlassBead && spec.SlotKind == FieldUtilitySlotKind.PassiveTrait);

            if (!vesselAllowed)
            {
                return new FieldUtilityActivationResult(
                    utilityId,
                    FieldUtilityActivationStatus.InactiveVesselMismatch,
                    spec.StarTier,
                    true);
            }

            // Field utilities are unaffected by partner 1-star combat downgrade (creatures.md).
            return new FieldUtilityActivationResult(
                utilityId,
                FieldUtilityActivationStatus.ActiveFieldAndCombat,
                spec.StarTier,
                true);
        }

        /// <summary>Computes integer completion permille (0..1000) for a given quest line.</summary>
        /// <remarks>
        /// Pre: questLine is defined; progress is non-null.
        /// Post: returns integer in 0..1000 (0 when line has no registered specs).
        /// Side effects: none.
        /// </remarks>
        public int ComputeLineCompletionPermille(
            FieldUtilityQuestLine questLine,
            FieldUtilityPlayerProgressContext progress)
        {
            Contract.Requires(Enum.IsDefined(typeof(FieldUtilityQuestLine), questLine), "questLine must be defined");
            Contract.Requires(progress != null, "progress is required");

            int total = 0;
            int completed = 0;
            for (int i = 0; i < _orderedSpecs.Count; i++)
            {
                FieldUtilityQuestUnlockSpec spec = _orderedSpecs[i];
                if (spec.QuestLine != questLine)
                {
                    continue;
                }

                total++;
                if (progress.HasCompletedQuest(spec.QuestId))
                {
                    completed++;
                }
            }

            if (total == 0)
            {
                return 0;
            }

            return (completed * 1000) / total;
        }

        /// <summary>Creates a canonical representative catalog aligned with field-utility-side-quests.md.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns a valid acyclic evaluator containing canonical 1-star and 2-star move/trait quests.
        /// Side effects: none.
        /// </remarks>
        public static FieldUtilityQuestUnlockEvaluator CreateCanonicalSampleCatalog()
        {
            var specs = new List<FieldUtilityQuestUnlockSpec>
            {
                new FieldUtilityQuestUnlockSpec(
                    "swim", "sq_fu_swim", FieldUtilityQuestLine.ExplorationAndTraversal,
                    FieldUtilityQuestSource.SideQuest, FieldUtilitySlotKind.ActiveMove, 1,
                    requiredMainStoryChapter: 1, minPlanetTier: 0),
                new FieldUtilityQuestUnlockSpec(
                    "dive", "sq_fu_dive", FieldUtilityQuestLine.ExplorationAndTraversal,
                    FieldUtilityQuestSource.SideQuest, FieldUtilitySlotKind.ActiveMove, 2,
                    prerequisiteQuestIds: new[] { "sq_fu_swim" },
                    requiredMainStoryChapter: 2, minPlanetTier: 1),
                new FieldUtilityQuestUnlockSpec(
                    "open_obstacle", "sq_fu_open_obstacle", FieldUtilityQuestLine.ExplorationAndTraversal,
                    FieldUtilityQuestSource.SideQuest, FieldUtilitySlotKind.ActiveMove, 2,
                    requiredMainStoryChapter: 1, minPlanetTier: 0),
                new FieldUtilityQuestUnlockSpec(
                    "catch_rate_up", "sq_fu_catch_rate_up", FieldUtilityQuestLine.CombatAndCaptureSupport,
                    FieldUtilityQuestSource.SideQuest, FieldUtilitySlotKind.PassiveTrait, 1,
                    requiredMainStoryChapter: 1, minPlanetTier: 0),
                new FieldUtilityQuestUnlockSpec(
                    "weather_control", "sq_fu_weather_control", FieldUtilityQuestLine.CombatAndCaptureSupport,
                    FieldUtilityQuestSource.SideQuest, FieldUtilitySlotKind.ActiveMove, 2,
                    prerequisiteQuestIds: new[] { "sq_fu_catch_rate_up" },
                    requiredMainStoryChapter: 2, minPlanetTier: 1),
                new FieldUtilityQuestUnlockSpec(
                    "harvest_crops", "sq_fu_harvest_crops", FieldUtilityQuestLine.GatheringAndSupply,
                    FieldUtilityQuestSource.SideQuest, FieldUtilitySlotKind.ActiveMove, 1,
                    requiredMainStoryChapter: 1, minPlanetTier: 0, minActivityMilestones: 3),
                new FieldUtilityQuestUnlockSpec(
                    "craft_tailor_shadow", "sq_fu_craft_tailor_shadow", FieldUtilityQuestLine.CraftingAndCooking,
                    FieldUtilityQuestSource.SideQuest, FieldUtilitySlotKind.ActiveMove, 1,
                    requiredMainStoryChapter: 2, minPlanetTier: 1, minActivityMilestones: 5),
                new FieldUtilityQuestUnlockSpec(
                    "craft_enchant_fire", "sq_fu_craft_enchant_fire", FieldUtilityQuestLine.CraftingAndCooking,
                    FieldUtilityQuestSource.SideQuest, FieldUtilitySlotKind.ActiveMove, 1,
                    requiredMainStoryChapter: 2, minPlanetTier: 1, minActivityMilestones: 5),
                new FieldUtilityQuestUnlockSpec(
                    "immune_volcano", "trial_immune_volcano", FieldUtilityQuestLine.TerrainImmunityTrial,
                    FieldUtilityQuestSource.TerrainTrial, FieldUtilitySlotKind.PassiveTrait, 2,
                    prerequisiteQuestIds: new[] { "sq_fu_open_obstacle" },
                    requiredMainStoryChapter: 3, minPlanetTier: 2,
                    requiredTrainerProfessionId: "trial_volcano_warden", requiredTrainerBattles: 1),
            };

            return new FieldUtilityQuestUnlockEvaluator(specs);
        }

        private void ValidateAcyclicGraph()
        {
            // 0 = unvisited, 1 = visiting, 2 = visited
            var state = new Dictionary<string, int>(_byQuestId.Count, StringComparer.Ordinal);
            for (int i = 0; i < _orderedSpecs.Count; i++)
            {
                string qid = _orderedSpecs[i].QuestId;
                if (!state.ContainsKey(qid))
                {
                    VisitDfs(qid, state);
                }
            }
        }

        private void VisitDfs(string questId, Dictionary<string, int> state)
        {
            state[questId] = 1;
            FieldUtilityQuestUnlockSpec spec = _byQuestId[questId];
            for (int i = 0; i < spec.PrerequisiteQuestIds.Count; i++)
            {
                string prereq = spec.PrerequisiteQuestIds[i];
                if (!_byQuestId.TryGetValue(prereq, out _))
                {
                    // External prerequisite quest id (e.g. main story chapter quest) is permitted and non-cyclic.
                    continue;
                }

                if (state.TryGetValue(prereq, out int prereqState))
                {
                    Contract.Requires(prereqState != 1, "cyclic prerequisite detected involving quest: " + prereq);
                    continue;
                }

                VisitDfs(prereq, state);
            }

            state[questId] = 2;
        }
    }
}
