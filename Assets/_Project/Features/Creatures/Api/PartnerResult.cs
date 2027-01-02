namespace Cosmimera.Creatures
{
    /// <summary>Why a sub-partner command was accepted or refused; refusals are player-facing reasons for the lobby UI.</summary>
    /// <remarks>
    /// Player input can legally ask for any of these, so they are results, not contract violations.
    /// Pre: none. Post: stable values (UI strings key off them; never renumber). Side effects: none.
    /// </remarks>
    public enum PartnerResult
    {
        /// <summary>Accepted and applied.</summary>
        Ok = 0,

        /// <summary>The main is not one of this loadout's mains.</summary>
        UnknownMain = 1,

        /// <summary>The would-be sub is a main (a creature cannot be both; Q-C10).</summary>
        SubIsAMain = 2,

        /// <summary>The sub already serves a different main (one creature, one main at a time; Q-C10).</summary>
        AlreadySubOfAnotherMain = 3,

        /// <summary>The sub already serves this main.</summary>
        AlreadyAssignedToThisMain = 4,

        /// <summary>The main already has the maximum number of sub-partners.</summary>
        MainFull = 5,

        /// <summary>The relation table has no edge between the two forms.</summary>
        NoRelation = 6,

        /// <summary>(Unassign) the creature is not a sub-partner of anyone.</summary>
        NotAssigned = 7,

        /// <summary>The sub is at a later evolution stage than the main (sub stage must be &lt;= main stage, for every vessel kind).</summary>
        SubStageAboveMain = 8,

        /// <summary>Legacy/unused after GD-04 removed the innate element-vs-resist hard restriction (kept for enum stability).</summary>
        SubElementExceedsMainResist = 9,

        /// <summary>Another GlassBead sub-partner on the same main already provides the same passive trait id (D0-U1-O1).</summary>
        DuplicateSubTrait = 10,
    }

    /// <summary>Explicit report of a duplicate passive trait provided by two GlassBead sub-partners on the same main (D0-U1-O1).</summary>
    /// <remarks>Pre: construct through the public constructor. Post: immutable; PrimarySubInstanceId != DuplicateSubInstanceId. Side effects: none.</remarks>
    public readonly struct DuplicateTraitConflict
    {
        /// <summary>Creates a duplicate-trait conflict record.</summary>
        /// <remarks>
        /// Pre: mainInstanceId &gt;= 1; traitId non-empty; primarySubInstanceId &gt;= 1; duplicateSubInstanceId &gt;= 1 and != primarySubInstanceId.
        /// Post: properties equal the arguments.
        /// Side effects: none.
        /// </remarks>
        public DuplicateTraitConflict(int mainInstanceId, string traitId, int primarySubInstanceId, int duplicateSubInstanceId)
        {
            Cosmimera.Core.Contracts.Contract.Requires(mainInstanceId >= 1, "mainInstanceId must be >= 1");
            Cosmimera.Core.Contracts.Contract.Requires(!string.IsNullOrEmpty(traitId), "traitId must be non-empty");
            Cosmimera.Core.Contracts.Contract.Requires(primarySubInstanceId >= 1, "primarySubInstanceId must be >= 1");
            Cosmimera.Core.Contracts.Contract.Requires(duplicateSubInstanceId >= 1 && duplicateSubInstanceId != primarySubInstanceId,
                "duplicateSubInstanceId must be >= 1 and distinct from primarySubInstanceId");
            MainInstanceId = mainInstanceId;
            TraitId = traitId;
            PrimarySubInstanceId = primarySubInstanceId;
            DuplicateSubInstanceId = duplicateSubInstanceId;
        }

        /// <summary>Instance id of the main whose subs share the passive trait.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public int MainInstanceId { get; }

        /// <summary>The conflicting passive trait id.</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public string TraitId { get; }

        /// <summary>First assigned GlassBead sub-partner providing <see cref="TraitId"/> (kept active).</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public int PrimarySubInstanceId { get; }

        /// <summary>Later assigned GlassBead sub-partner whose duplicate <see cref="TraitId"/> is suppressed.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1 and != PrimarySubInstanceId. Side effects: none.</remarks>
        public int DuplicateSubInstanceId { get; }
    }

    /// <summary>One main/sub assignment, identified by instance ids.</summary>
    /// <remarks>Pre: none. Post: immutable; both ids &gt;= 1 when produced by <see cref="PartnerLoadout"/>. Side effects: none.</remarks>
    public readonly struct PartnerPair
    {
        /// <summary>Creates a pair.</summary>
        /// <remarks>Pre: none. Post: properties equal the arguments. Side effects: none.</remarks>
        public PartnerPair(int mainInstanceId, int subInstanceId)
        {
            MainInstanceId = mainInstanceId;
            SubInstanceId = subInstanceId;
        }

        /// <summary>Instance id of the main.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public int MainInstanceId { get; }

        /// <summary>Instance id of the sub-partner.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public int SubInstanceId { get; }
    }

    /// <summary>Pre-evolution warning describing an active partner pairing invalidated by evolving a main or sub-partner (GD-04).</summary>
    /// <remarks>Pre: construct through the public constructor. Post: immutable; at least one of BreaksStageLimit or BreaksRelation is true. Side effects: none.</remarks>
    public readonly struct EvolutionPartnerWarning
    {
        /// <summary>Creates a pre-evolution partner warning.</summary>
        /// <remarks>
        /// Pre: mainInstanceId &gt;= 1; subInstanceId &gt;= 1 and != mainInstanceId; breaksStageLimit || breaksRelation.
        /// Post: properties equal the arguments.
        /// Side effects: none.
        /// </remarks>
        public EvolutionPartnerWarning(
            int mainInstanceId,
            int subInstanceId,
            bool breaksStageLimit,
            bool breaksRelation,
            bool isEvolvingSub)
        {
            Cosmimera.Core.Contracts.Contract.Requires(mainInstanceId >= 1, "mainInstanceId must be >= 1");
            Cosmimera.Core.Contracts.Contract.Requires(subInstanceId >= 1 && subInstanceId != mainInstanceId,
                "subInstanceId must be >= 1 and distinct from mainInstanceId");
            Cosmimera.Core.Contracts.Contract.Requires(breaksStageLimit || breaksRelation,
                "warning must indicate at least one violated rule (stage or relation)");
            MainInstanceId = mainInstanceId;
            SubInstanceId = subInstanceId;
            BreaksStageLimit = breaksStageLimit;
            BreaksRelation = breaksRelation;
            IsEvolvingSub = isEvolvingSub;
        }

        /// <summary>Instance id of the main creature in the affected pair.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public int MainInstanceId { get; }

        /// <summary>Instance id of the sub-partner creature in the affected pair.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1 and != MainInstanceId. Side effects: none.</remarks>
        public int SubInstanceId { get; }

        /// <summary>True when evolving causes the sub-partner's stage to exceed the main's stage.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool BreaksStageLimit { get; }

        /// <summary>True when evolving removes the relation edge between the main and sub-partner forms.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool BreaksRelation { get; }

        /// <summary>True when the evolving creature is the sub-partner; false when it is the main.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool IsEvolvingSub { get; }
    }
}
