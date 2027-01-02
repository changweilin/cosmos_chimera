using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;

namespace Cosmimera.Creatures
{
    /// <summary>
    /// Which sub-partners serve which main: max 4 per main, a relation edge required, one creature serves at most
    /// one main, a main is never a sub, and a sub's stage never exceeds its main's. Sub-partners do not level or grow.
    /// REQ: docs/design/creatures.md#隊伍規則 (Q-C5), Q-C10 decided 2026-11-06; stage rule decided 2026-11-08 (P5-08 N3, option c).
    /// </summary>
    /// <remarks>
    /// Stores instance ids only. Species, vessel and experience live with the caller's creature collection, so an
    /// evolution (or a later vessel conversion) can never leave a stale copy here. Relation edges are per form id,
    /// hence an evolution can invalidate an existing pairing: <see cref="FindInvalidPairs"/> reports those and
    /// nothing is removed automatically (the player decides in the lobby).
    /// Invariant: every main has 0..MaxSubsPerMain subs; no sub is also a main; no sub serves two mains.
    /// Exposed lists are read-only views.
    /// Pre: construct through the public constructor; main-thread or externally synchronized (not thread-safe).
    /// Post: the invariant above holds after every public call.
    /// Side effects: only TryAssign and Unassign mutate the assignment.
    /// </remarks>
    public sealed class PartnerLoadout
    {
        /// <summary>Most mains a loadout covers (the run's carried roster; mirrors the team rule, Q-C4).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int MaxMains = 6;

        /// <summary>Most sub-partners per main (Q-C5).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int MaxSubsPerMain = 4;

        private readonly List<int> _mains;
        private readonly ReadOnlyCollection<int> _mainsView;
        private readonly Dictionary<int, List<int>> _subsByMain = new Dictionary<int, List<int>>();
        private readonly Dictionary<int, ReadOnlyCollection<int>> _subViewsByMain = new Dictionary<int, ReadOnlyCollection<int>>();
        private readonly Dictionary<int, int> _mainOfSub = new Dictionary<int, int>();

        /// <summary>Creates a loadout for the given mains, with nobody assigned.</summary>
        /// <remarks>
        /// Pre: mains != null; 1 &lt;= mains.Count &lt;= MaxMains; ids unique and &gt;= 1;
        ///      0 &lt;= unlockedSubsPerMain &lt;= MaxSubsPerMain.
        /// Post: Mains equals mains in order; every main has no subs; UnlockedSubsPerMain == unlockedSubsPerMain.
        /// Side effects: copies mains.
        /// </remarks>
        public PartnerLoadout(IReadOnlyList<int> mains, int unlockedSubsPerMain = MaxSubsPerMain)
        {
            Contract.Requires(mains != null, "mains is null");
            Contract.Requires(mains.Count >= 1 && mains.Count <= MaxMains, "mains count must be 1..6");
            Contract.Requires(unlockedSubsPerMain >= 0 && unlockedSubsPerMain <= MaxSubsPerMain,
                "unlockedSubsPerMain must be 0..4");
            UnlockedSubsPerMain = unlockedSubsPerMain;
            _mains = new List<int>(mains);
            foreach (int id in _mains)
            {
                Contract.Requires(id >= 1, "main instance ids must be >= 1");
                Contract.Requires(!_subsByMain.ContainsKey(id), "main instance ids must be unique");
                var subs = new List<int>(MaxSubsPerMain);
                _subsByMain.Add(id, subs);
                _subViewsByMain.Add(id, subs.AsReadOnly());
            }

            _mainsView = _mains.AsReadOnly();
        }

        /// <summary>Active sub-partner slot cap per main for this loadout (0..MaxSubsPerMain).</summary>
        /// <remarks>Pre: none. Post: 0..MaxSubsPerMain. Side effects: none.</remarks>
        public int UnlockedSubsPerMain { get; }

        /// <summary>The mains this loadout covers, fixed at construction.</summary>
        /// <remarks>Pre: none. Post: 1..MaxMains unique ids; read-only view. Side effects: none.</remarks>
        public IReadOnlyList<int> Mains => _mainsView;

        /// <summary>The subs serving <paramref name="mainInstanceId"/>, in assignment order.</summary>
        /// <remarks>Pre: mainInstanceId is one of Mains. Post: 0..MaxSubsPerMain ids; live read-only view. Side effects: none.</remarks>
        public IReadOnlyList<int> SubsOf(int mainInstanceId)
        {
            Contract.Requires(_subViewsByMain.ContainsKey(mainInstanceId), "mainInstanceId is not one of Mains");
            return _subViewsByMain[mainInstanceId];
        }

        /// <summary>Which main a sub serves, if any.</summary>
        /// <remarks>Pre: none. Post: true iff the creature is currently someone's sub; then mainInstanceId is that main, else 0. Side effects: none.</remarks>
        public bool TryGetMainOf(int subInstanceId, out int mainInstanceId)
        {
            return _mainOfSub.TryGetValue(subInstanceId, out mainInstanceId);
        }

        /// <summary>Assigns <paramref name="sub"/> to <paramref name="main"/>.</summary>
        /// <remarks>
        /// Pre: main.InstanceId &gt;= 1 and sub.InstanceId &gt;= 1 (constructed values; main/sub carry their CURRENT
        ///      species, which the relation and stage checks use); relations != null; species != null
        ///      and knows both species once checks 1–5 pass (a missing species is data/save corruption, so it throws).
        /// Post: Ok iff all of the following hold, refusals reported in exactly this order and leaving state unchanged:
        ///       1. UnknownMain — main is one of Mains.
        ///       2. SubIsAMain — sub is not any of Mains (this includes sub == main).
        ///       3. AlreadyAssignedToThisMain / AlreadySubOfAnotherMain — sub serves nobody yet (a sub already serving
        ///          this main is reported as ...ToThisMain even when that main is full).
        ///       4. MainFull — main has fewer than UnlockedSubsPerMain subs.
        ///       5. NoRelation — relations.AreRelated(main.SpeciesId, sub.SpeciesId); only consulted if 1–4 passed.
        ///       6. SubStageAboveMain — sub's stage &lt;= main's stage (species lookup); only consulted if 1–5 passed.
        ///       On Ok the sub is appended to SubsOf(main). (GD-04 removed the innate element-vs-resist hard cap.)
        /// Side effects: mutates the assignment on Ok.
        /// </remarks>
        public PartnerResult TryAssign(in OwnedCreature main, in OwnedCreature sub, IRelationGraph relations, ISpeciesLookup species)
        {
            Contract.Requires(main.InstanceId >= 1, "main must be a constructed OwnedCreature (InstanceId >= 1)");
            Contract.Requires(sub.InstanceId >= 1, "sub must be a constructed OwnedCreature (InstanceId >= 1)");
            Contract.Requires(relations != null, "relations is null");
            Contract.Requires(species != null, "species is null");

            if (!_subsByMain.TryGetValue(main.InstanceId, out List<int> subs))
            {
                return PartnerResult.UnknownMain;
            }

            if (_subsByMain.ContainsKey(sub.InstanceId))
            {
                return PartnerResult.SubIsAMain;
            }

            if (_mainOfSub.TryGetValue(sub.InstanceId, out int currentMain))
            {
                return currentMain == main.InstanceId ? PartnerResult.AlreadyAssignedToThisMain : PartnerResult.AlreadySubOfAnotherMain;
            }

            if (subs.Count >= UnlockedSubsPerMain)
            {
                return PartnerResult.MainFull;
            }

            if (!relations.AreRelated(main.SpeciesId, sub.SpeciesId))
            {
                return PartnerResult.NoRelation;
            }

            // REQ: P5-08 N3 option c — applies to all three vessels, since damage ignores stats and a juvenile main
            // would otherwise borrow an adult's 95–120 power finisher (or trait / overload) on day one.
            bool mainKnown = species.TryGet(main.SpeciesId, out SpeciesInfo mainInfo);
            Contract.Requires(mainKnown, "main species '" + main.SpeciesId + "' is not in the species data");
            bool subKnown = species.TryGet(sub.SpeciesId, out SpeciesInfo subInfo);
            Contract.Requires(subKnown, "sub species '" + sub.SpeciesId + "' is not in the species data");
            if (subInfo.Stage > mainInfo.Stage)
            {
                return PartnerResult.SubStageAboveMain;
            }

            subs.Add(sub.InstanceId);
            _mainOfSub.Add(sub.InstanceId, main.InstanceId);
            return PartnerResult.Ok;
        }

        /// <summary>
        /// Assigns <paramref name="sub"/> to <paramref name="main"/> and explicitly refuses a duplicate passive trait
        /// when another <see cref="VesselKind.GlassBead"/> sub on the same main already provides the same trait id (D0-U1-O1).
        /// </summary>
        /// <remarks>
        /// Pre: same as <see cref="TryAssign(in OwnedCreature, in OwnedCreature, IRelationGraph, ISpeciesLookup)"/>, plus
        ///      <paramref name="existingSubOf"/> != null and returns the matching <see cref="OwnedCreature"/> for every sub
        ///      currently assigned to <paramref name="main"/>.
        /// Post: checks 1–6 match the 4-argument <see cref="TryAssign(in OwnedCreature, in OwnedCreature, IRelationGraph, ISpeciesLookup)"/>;
        ///       check 7 returns <see cref="PartnerResult.DuplicateSubTrait"/> without mutating state when
        ///       <paramref name="sub"/> uses <see cref="VesselKind.GlassBead"/> and another <see cref="VesselKind.GlassBead"/>
        ///       sub already on <paramref name="main"/> provides the same <see cref="SpeciesInfo.TraitId"/> (Ordinal).
        ///       Returns <see cref="PartnerResult.Ok"/> and appends the sub otherwise.
        /// Side effects: mutates the assignment on Ok only.
        /// </remarks>
        public PartnerResult TryAssign(
            in OwnedCreature main,
            in OwnedCreature sub,
            IRelationGraph relations,
            ISpeciesLookup species,
            Func<int, OwnedCreature> existingSubOf)
        {
            Contract.Requires(main.InstanceId >= 1, "main must be a constructed OwnedCreature (InstanceId >= 1)");
            Contract.Requires(sub.InstanceId >= 1, "sub must be a constructed OwnedCreature (InstanceId >= 1)");
            Contract.Requires(relations != null, "relations is null");
            Contract.Requires(species != null, "species is null");
            Contract.Requires(existingSubOf != null, "existingSubOf is null");

            if (!_subsByMain.TryGetValue(main.InstanceId, out List<int> subs))
            {
                return PartnerResult.UnknownMain;
            }

            if (_subsByMain.ContainsKey(sub.InstanceId))
            {
                return PartnerResult.SubIsAMain;
            }

            if (_mainOfSub.TryGetValue(sub.InstanceId, out int currentMain))
            {
                return currentMain == main.InstanceId ? PartnerResult.AlreadyAssignedToThisMain : PartnerResult.AlreadySubOfAnotherMain;
            }

            if (subs.Count >= UnlockedSubsPerMain)
            {
                return PartnerResult.MainFull;
            }

            if (!relations.AreRelated(main.SpeciesId, sub.SpeciesId))
            {
                return PartnerResult.NoRelation;
            }

            bool mainKnown = species.TryGet(main.SpeciesId, out SpeciesInfo mainInfo);
            Contract.Requires(mainKnown, "main species '" + main.SpeciesId + "' is not in the species data");
            bool subKnown = species.TryGet(sub.SpeciesId, out SpeciesInfo subInfo);
            Contract.Requires(subKnown, "sub species '" + sub.SpeciesId + "' is not in the species data");
            if (subInfo.Stage > mainInfo.Stage)
            {
                return PartnerResult.SubStageAboveMain;
            }

            if (sub.Vessel == VesselKind.GlassBead)
            {
                for (int i = 0; i < subs.Count; i++)
                {
                    int existingId = subs[i];
                    OwnedCreature existing = existingSubOf(existingId);
                    Contract.Requires(existing.InstanceId == existingId,
                        "existingSubOf returned the wrong individual for sub " + existingId);
                    if (existing.Vessel != VesselKind.GlassBead)
                    {
                        continue;
                    }

                    bool existingKnown = species.TryGet(existing.SpeciesId, out SpeciesInfo existingInfo);
                    Contract.Requires(existingKnown, "sub species '" + existing.SpeciesId + "' is not in the species data");
                    if (string.Equals(existingInfo.TraitId, subInfo.TraitId, StringComparison.Ordinal))
                    {
                        return PartnerResult.DuplicateSubTrait;
                    }
                }
            }

            subs.Add(sub.InstanceId);
            _mainOfSub.Add(sub.InstanceId, main.InstanceId);
            return PartnerResult.Ok;
        }

        /// <summary>Releases a sub-partner so it can serve any main again.</summary>
        /// <remarks>
        /// Pre: subInstanceId &gt;= 1.
        /// Post: Ok iff the creature is currently someone's sub; then it is removed from that main (the other subs keep
        ///       their order). Otherwise NotAssigned and state unchanged.
        /// Side effects: mutates the assignment on Ok.
        /// </remarks>
        public PartnerResult Unassign(int subInstanceId)
        {
            Contract.Requires(subInstanceId >= 1, "subInstanceId must be >= 1");
            if (!_mainOfSub.TryGetValue(subInstanceId, out int main))
            {
                return PartnerResult.NotAssigned;
            }

            _subsByMain[main].Remove(subInstanceId);
            _mainOfSub.Remove(subInstanceId);
            return PartnerResult.Ok;
        }

        /// <summary>Lists assignments whose two forms no longer have a relation edge (typically after an evolution).</summary>
        /// <remarks>
        /// The stage rule is not re-checked: mains only evolve upward and subs never grow (Q-C10), so a pair accepted
        /// by TryAssign cannot later violate sub stage &lt;= main stage.
        /// Pre: relations != null; currentSpeciesOf != null and returns a non-empty species id for every assigned sub and
        ///      for every main that has subs (the caller owns the creature collection; release a sub via Unassign first).
        /// Post: one entry per assignment with !relations.AreRelated(currentSpeciesOf(main), currentSpeciesOf(sub)),
        ///       ordered by Mains order then assignment order; empty when all pairs are still valid.
        /// Side effects: none — assignments are NOT removed; the player decides.
        /// </remarks>
        public IReadOnlyList<PartnerPair> FindInvalidPairs(IRelationGraph relations, Func<int, string> currentSpeciesOf)
        {
            Contract.Requires(relations != null, "relations is null");
            Contract.Requires(currentSpeciesOf != null, "currentSpeciesOf is null");

            var invalid = new List<PartnerPair>();
            foreach (int main in _mains)
            {
                List<int> subs = _subsByMain[main];
                if (subs.Count == 0)
                {
                    continue;
                }

                string mainSpecies = currentSpeciesOf(main);
                Contract.Requires(!string.IsNullOrEmpty(mainSpecies), "currentSpeciesOf returned no species for main " + main);
                foreach (int sub in subs)
                {
                    string subSpecies = currentSpeciesOf(sub);
                    Contract.Requires(!string.IsNullOrEmpty(subSpecies), "currentSpeciesOf returned no species for sub " + sub);
                    if (!relations.AreRelated(mainSpecies, subSpecies))
                    {
                        invalid.Add(new PartnerPair(main, sub));
                    }
                }
            }

            return invalid.AsReadOnly();
        }

        /// <summary>
        /// Lists assignments that no longer satisfy the relation or stage rules
        /// (typically after a main or sub evolves).
        /// </summary>
        /// <remarks>
        /// Pre: relations != null; species != null; currentSpeciesOf != null and returns a non-empty species id known
        ///      to <paramref name="species"/> for every assigned sub and every main that has subs.
        /// Post: one entry per assignment where !relations.AreRelated or subInfo.Stage &gt; mainInfo.Stage,
        ///       ordered by Mains order then assignment order; empty when valid.
        ///       (GD-04 removed the innate element-vs-resist hard cap.)
        /// Side effects: none — assignments are NOT removed; the player decides.
        /// </remarks>
        public IReadOnlyList<PartnerPair> FindInvalidPairs(
            IRelationGraph relations,
            ISpeciesLookup species,
            Func<int, string> currentSpeciesOf)
        {
            Contract.Requires(relations != null, "relations is null");
            Contract.Requires(species != null, "species is null");
            Contract.Requires(currentSpeciesOf != null, "currentSpeciesOf is null");

            var invalid = new List<PartnerPair>();
            foreach (int main in _mains)
            {
                List<int> subs = _subsByMain[main];
                if (subs.Count == 0)
                {
                    continue;
                }

                string mainSpecies = currentSpeciesOf(main);
                Contract.Requires(!string.IsNullOrEmpty(mainSpecies), "currentSpeciesOf returned no species for main " + main);
                bool mainKnown = species.TryGet(mainSpecies, out SpeciesInfo mainInfo);
                Contract.Requires(mainKnown, "main species '" + mainSpecies + "' is not in the species data");

                foreach (int sub in subs)
                {
                    string subSpecies = currentSpeciesOf(sub);
                    Contract.Requires(!string.IsNullOrEmpty(subSpecies), "currentSpeciesOf returned no species for sub " + sub);
                    bool subKnown = species.TryGet(subSpecies, out SpeciesInfo subInfo);
                    Contract.Requires(subKnown, "sub species '" + subSpecies + "' is not in the species data");

                    if (!relations.AreRelated(mainSpecies, subSpecies)
                        || subInfo.Stage > mainInfo.Stage)
                    {
                        invalid.Add(new PartnerPair(main, sub));
                    }
                }
            }

            return invalid.AsReadOnly();
        }

        /// <summary>
        /// Previews whether evolving <paramref name="evolvingInstanceId"/> into <paramref name="nextSpeciesId"/>
        /// would break any active partner stage or relation rule (GD-04).
        /// </summary>
        /// <remarks>
        /// Pre: evolvingInstanceId &gt;= 1; nextSpeciesId non-empty and known to <paramref name="species"/>;
        ///      relations, species, and currentSpeciesOf non-null; currentSpeciesOf returns a valid known species id
        ///      for every partner peer checked.
        /// Post: returns one <see cref="EvolutionPartnerWarning"/> per affected active pairing (empty if evolution
        ///       keeps all active pairings valid or if the creature is not currently part of any pairing).
        /// Side effects: none.
        /// </remarks>
        public IReadOnlyList<EvolutionPartnerWarning> PreviewEvolutionImpact(
            int evolvingInstanceId,
            string nextSpeciesId,
            IRelationGraph relations,
            ISpeciesLookup species,
            Func<int, string> currentSpeciesOf)
        {
            Contract.Requires(evolvingInstanceId >= 1, "evolvingInstanceId must be >= 1");
            Contract.Requires(!string.IsNullOrEmpty(nextSpeciesId), "nextSpeciesId must be non-empty");
            Contract.Requires(relations != null, "relations is null");
            Contract.Requires(species != null, "species is null");
            Contract.Requires(currentSpeciesOf != null, "currentSpeciesOf is null");
            bool nextKnown = species.TryGet(nextSpeciesId, out SpeciesInfo nextInfo);
            Contract.Requires(nextKnown, "next species '" + nextSpeciesId + "' is not in the species data");

            var warnings = new List<EvolutionPartnerWarning>();
            if (TryGetMainOf(evolvingInstanceId, out int mainId))
            {
                string mainSpecies = currentSpeciesOf(mainId);
                Contract.Requires(!string.IsNullOrEmpty(mainSpecies), "currentSpeciesOf returned no species for main " + mainId);
                bool mainKnown = species.TryGet(mainSpecies, out SpeciesInfo mainInfo);
                Contract.Requires(mainKnown, "main species '" + mainSpecies + "' is not in the species data");

                bool breaksStage = nextInfo.Stage > mainInfo.Stage;
                bool breaksRel = !relations.AreRelated(mainSpecies, nextSpeciesId);
                if (breaksStage || breaksRel)
                {
                    warnings.Add(new EvolutionPartnerWarning(mainId, evolvingInstanceId, breaksStage, breaksRel, isEvolvingSub: true));
                }
            }
            else if (_subsByMain.TryGetValue(evolvingInstanceId, out List<int> subs) && subs.Count > 0)
            {
                foreach (int subId in subs)
                {
                    string subSpecies = currentSpeciesOf(subId);
                    Contract.Requires(!string.IsNullOrEmpty(subSpecies), "currentSpeciesOf returned no species for sub " + subId);
                    bool subKnown = species.TryGet(subSpecies, out SpeciesInfo subInfo);
                    Contract.Requires(subKnown, "sub species '" + subSpecies + "' is not in the species data");

                    bool breaksStage = subInfo.Stage > nextInfo.Stage;
                    bool breaksRel = !relations.AreRelated(nextSpeciesId, subSpecies);
                    if (breaksStage || breaksRel)
                    {
                        warnings.Add(new EvolutionPartnerWarning(evolvingInstanceId, subId, breaksStage, breaksRel, isEvolvingSub: false));
                    }
                }
            }

            return warnings.AsReadOnly();
        }

        /// <summary>What each of a main's subs provides, in assignment order.</summary>
        /// <remarks>
        /// Pre: mainInstanceId is one of Mains; mainSpeciesId non-empty (the main's current form); creatureOf != null and
        ///      returns, for every sub of this main, the individual whose InstanceId equals the requested id; species != null;
        ///      the other <see cref="Provision.Resolve"/> preconditions hold for each sub.
        /// Post: one Provision per sub (SubsOf(main).Count entries): a talisman_card sub gives a move, a glass_bead
        ///       sub its trait, a magic_cube sub an Overload unlock. Several magic_cube subs yield several Overload
        ///       entries; "overload unlocked" means at least one (the overload rules themselves are Q-C12).
        /// Side effects: none.
        /// </remarks>
        public IReadOnlyList<Provision> ResolveProvisions(int mainInstanceId, string mainSpeciesId, Func<int, OwnedCreature> creatureOf, ISpeciesLookup species)
        {
            Contract.Requires(_subsByMain.ContainsKey(mainInstanceId), "mainInstanceId is not one of Mains");
            Contract.Requires(!string.IsNullOrEmpty(mainSpeciesId), "mainSpeciesId must be non-empty");
            Contract.Requires(creatureOf != null, "creatureOf is null");
            // Checked here, not only inside Provision.Resolve: a main with no subs would otherwise skip the Pre.
            Contract.Requires(species != null, "species is null");

            List<int> subs = _subsByMain[mainInstanceId];
            var provisions = new List<Provision>(subs.Count);
            foreach (int subId in subs)
            {
                OwnedCreature sub = creatureOf(subId);
                Contract.Requires(sub.InstanceId == subId, "creatureOf returned the wrong individual for sub " + subId);
                provisions.Add(Provision.Resolve(sub, mainSpeciesId, species));
            }

            return provisions.AsReadOnly();
        }

        /// <summary>
        /// Lists all duplicate passive traits among <see cref="VesselKind.GlassBead"/> sub-partners serving
        /// <paramref name="mainInstanceId"/> in deterministic assignment order (D0-U1-O1).
        /// </summary>
        /// <remarks>
        /// Pre: mainInstanceId is one of Mains; creatureOf != null and returns the matching individual for every sub of
        ///      this main; species != null and knows every GlassBead sub's species.
        /// Post: empty when all GlassBead subs on mainInstanceId have distinct TraitIds; otherwise one
        ///       <see cref="DuplicateTraitConflict"/> per duplicate sub referencing the first assigned sub that owns the trait.
        /// Side effects: none.
        /// </remarks>
        public IReadOnlyList<DuplicateTraitConflict> FindDuplicateTraitConflicts(
            int mainInstanceId,
            Func<int, OwnedCreature> creatureOf,
            ISpeciesLookup species)
        {
            Contract.Requires(_subsByMain.ContainsKey(mainInstanceId), "mainInstanceId is not one of Mains");
            Contract.Requires(creatureOf != null, "creatureOf is null");
            Contract.Requires(species != null, "species is null");

            List<int> subs = _subsByMain[mainInstanceId];
            var firstByTrait = new Dictionary<string, int>(StringComparer.Ordinal);
            var conflicts = new List<DuplicateTraitConflict>();
            foreach (int subId in subs)
            {
                OwnedCreature sub = creatureOf(subId);
                Contract.Requires(sub.InstanceId == subId, "creatureOf returned the wrong individual for sub " + subId);
                if (sub.Vessel != VesselKind.GlassBead)
                {
                    continue;
                }

                bool known = species.TryGet(sub.SpeciesId, out SpeciesInfo info);
                Contract.Requires(known, "sub species '" + sub.SpeciesId + "' is not in the species data");
                if (firstByTrait.TryGetValue(info.TraitId, out int primarySubId))
                {
                    conflicts.Add(new DuplicateTraitConflict(mainInstanceId, info.TraitId, primarySubId, subId));
                }
                else
                {
                    firstByTrait.Add(info.TraitId, subId);
                }
            }

            return conflicts.AsReadOnly();
        }

        /// <summary>
        /// Resolves active provisions for <paramref name="mainInstanceId"/> while deduplicating duplicate
        /// <see cref="ProvisionKind.Trait"/> passives and explicitly reporting every conflict (D0-U1-O1).
        /// </summary>
        /// <remarks>
        /// Pre: same as <see cref="ResolveProvisions(int, string, Func{int, OwnedCreature}, ISpeciesLookup)"/>.
        /// Post: returned list preserves assignment order with at most one <see cref="ProvisionKind.Trait"/> per TraitId
        ///       (first assigned sub wins); every suppressed duplicate trait is reported in
        ///       <paramref name="duplicateTraitConflicts"/> (never silently ignored).
        /// Side effects: none.
        /// </remarks>
        public IReadOnlyList<Provision> ResolveProvisions(
            int mainInstanceId,
            string mainSpeciesId,
            Func<int, OwnedCreature> creatureOf,
            ISpeciesLookup species,
            out IReadOnlyList<DuplicateTraitConflict> duplicateTraitConflicts)
        {
            Contract.Requires(_subsByMain.ContainsKey(mainInstanceId), "mainInstanceId is not one of Mains");
            Contract.Requires(!string.IsNullOrEmpty(mainSpeciesId), "mainSpeciesId must be non-empty");
            Contract.Requires(creatureOf != null, "creatureOf is null");
            Contract.Requires(species != null, "species is null");

            List<int> subs = _subsByMain[mainInstanceId];
            var active = new List<Provision>(subs.Count);
            var firstByTrait = new Dictionary<string, int>(StringComparer.Ordinal);
            var conflicts = new List<DuplicateTraitConflict>();
            foreach (int subId in subs)
            {
                OwnedCreature sub = creatureOf(subId);
                Contract.Requires(sub.InstanceId == subId, "creatureOf returned the wrong individual for sub " + subId);
                Provision resolved = Provision.Resolve(sub, mainSpeciesId, species);
                if (resolved.Kind == ProvisionKind.Trait)
                {
                    if (firstByTrait.TryGetValue(resolved.Id, out int primarySubId))
                    {
                        conflicts.Add(new DuplicateTraitConflict(mainInstanceId, resolved.Id, primarySubId, subId));
                        continue;
                    }

                    firstByTrait.Add(resolved.Id, subId);
                }

                active.Add(resolved);
            }

            duplicateTraitConflicts = conflicts.AsReadOnly();
            return active.AsReadOnly();
        }
    }
}
