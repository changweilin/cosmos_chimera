using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Cosmimera.Core.Contracts;
using Cosmimera.Creatures;

namespace Cosmimera.Save
{
    /// <summary>
    /// Tracks the creatures currently carried on the player during a field run: up to 6 mains × (1 + 4 subs) = 30,
    /// scaling with unlocked sub-partner slots. Wilderness manual/random/preset loadouts may only use carried creatures.
    /// REQ: docs/design/creatures.md#隊伍規則, docs/design/lobby-meta.md.
    /// </summary>
    /// <remarks>
    /// Pre: construct via <see cref="FromLoadout"/> or <see cref="FromIds"/>; main-thread only.
    /// Post: <see cref="Ids"/> contains distinct positive instance ids up to <see cref="Capacity"/> (&lt;= <see cref="MaxCarried"/>).
    /// Side effects: instance methods mutate only this roster object.
    /// </remarks>
    public sealed class FieldCarriedRoster
    {
        /// <summary>Maximum number of mains in the party.</summary>
        /// <remarks>Pre: none. Post: constant 6. Side effects: none.</remarks>
        public const int MaxMains = LobbySave.MaxParty;

        /// <summary>Maximum number of sub-partners per main.</summary>
        /// <remarks>Pre: none. Post: constant 4. Side effects: none.</remarks>
        public const int MaxSubsPerMain = PartnerLoadout.MaxSubsPerMain;

        /// <summary>Maximum creatures carried per main slot (1 main + 4 subs = 5).</summary>
        /// <remarks>Pre: none. Post: constant 5. Side effects: none.</remarks>
        public const int MaxCarriedPerMain = 1 + MaxSubsPerMain;

        /// <summary>Absolute carried creature cap (6 × 5 = 30).</summary>
        /// <remarks>Pre: none. Post: constant 30. Side effects: none.</remarks>
        public const int MaxCarried = MaxMains * MaxCarriedPerMain;

        /// <summary>Maximum mains participating in a single battle deploy pool (slots #1..#4).</summary>
        /// <remarks>Pre: none. Post: constant 4. Side effects: none.</remarks>
        public const int MaxBattleMains = 4;

        private readonly List<int> _ids = new List<int>(MaxCarried);
        private readonly ReadOnlyCollection<int> _idsView;
        private readonly HashSet<int> _idSet = new HashSet<int>();

        private FieldCarriedRoster(int capacity)
        {
            Capacity = capacity;
            _idsView = _ids.AsReadOnly();
        }

        /// <summary>Active carried creature limit for the current progression state (6..30).</summary>
        /// <remarks>Pre: none. Post: 6..30. Side effects: none.</remarks>
        public int Capacity { get; private set; }

        /// <summary>Number of creatures currently carried on the player.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int Count => _ids.Count;

        /// <summary>Ordered read-only list of carried creature instance ids.</summary>
        /// <remarks>Pre: none. Post: distinct ids &gt;= 1. Side effects: none.</remarks>
        public IReadOnlyList<int> Ids => _idsView;

        /// <summary>Read-only membership set of carried creature instance ids.</summary>
        /// <remarks>Pre: none. Post: matches <see cref="Ids"/>. Side effects: none.</remarks>
        public IReadOnlyCollection<int> IdSet => _idSet;

        /// <summary>Computes the carried creature cap for <paramref name="unlockedSubsPerMain"/>: 6 × (1 + unlockedSubsPerMain).</summary>
        /// <remarks>
        /// Pre: 0 &lt;= unlockedSubsPerMain &lt;= MaxSubsPerMain.
        /// Post: 6..30.
        /// Side effects: none.
        /// </remarks>
        public static int CapacityFor(int unlockedSubsPerMain)
        {
            Contract.Requires(unlockedSubsPerMain >= 0 && unlockedSubsPerMain <= MaxSubsPerMain,
                "unlockedSubsPerMain must be 0..4");
            return MaxMains * (1 + unlockedSubsPerMain);
        }

        /// <summary>Creates a carried roster snapshot from <paramref name="save"/>'s current party and assigned sub-partners.</summary>
        /// <remarks>
        /// Pre: save != null; 0 &lt;= unlockedSubsPerMain &lt;= MaxSubsPerMain.
        /// Post: contains every distinct id from save.Party and save.Partners; Capacity == clamp(max(CapacityFor, Count), MaxMains, MaxCarried).
        /// Side effects: allocates roster instance.
        /// </remarks>
        public static FieldCarriedRoster FromLoadout(LobbySave save, int unlockedSubsPerMain)
        {
            Contract.Requires(save != null, "save is required");
            Contract.Requires(unlockedSubsPerMain >= 0 && unlockedSubsPerMain <= MaxSubsPerMain,
                "unlockedSubsPerMain must be 0..4");

            var roster = new FieldCarriedRoster(CapacityFor(unlockedSubsPerMain));
            roster.SyncFromSafeZoneLoadout(save, unlockedSubsPerMain);
            return roster;
        }

        /// <summary>Creates a carried roster snapshot from raw party and sub-partner lists.</summary>
        /// <remarks>
        /// Pre: 0 &lt;= unlockedSubsPerMain &lt;= MaxSubsPerMain.
        /// Post: contains distinct positive ids from partyIds and partnerPairs; Capacity &lt;= MaxCarried.
        /// Side effects: allocates roster instance.
        /// </remarks>
        public static FieldCarriedRoster FromIds(
            IReadOnlyList<int> partyIds,
            IReadOnlyList<PartnerPair> partnerPairs,
            int unlockedSubsPerMain)
        {
            Contract.Requires(unlockedSubsPerMain >= 0 && unlockedSubsPerMain <= MaxSubsPerMain,
                "unlockedSubsPerMain must be 0..4");

            var roster = new FieldCarriedRoster(CapacityFor(unlockedSubsPerMain));
            if (partyIds != null)
            {
                for (int i = 0; i < partyIds.Count; i++)
                {
                    roster.AddDistinct(partyIds[i]);
                }
            }

            if (partnerPairs != null)
            {
                for (int i = 0; i < partnerPairs.Count; i++)
                {
                    roster.AddDistinct(partnerPairs[i].SubInstanceId);
                }
            }

            roster.Capacity = Math.Min(MaxCarried, Math.Max(CapacityFor(unlockedSubsPerMain), roster._ids.Count));
            return roster;
        }

        /// <summary>Replaces the carried roster from a safe-zone Creature Box or Journal commit.</summary>
        /// <remarks>
        /// Pre: save != null; 0 &lt;= unlockedSubsPerMain &lt;= MaxSubsPerMain.
        /// Post: Ids equals distinct save.Party followed by save.Partners subs; Capacity updated accordingly.
        /// Side effects: mutates this roster.
        /// </remarks>
        public void SyncFromSafeZoneLoadout(LobbySave save, int unlockedSubsPerMain)
        {
            Contract.Requires(save != null, "save is required");
            Contract.Requires(unlockedSubsPerMain >= 0 && unlockedSubsPerMain <= MaxSubsPerMain,
                "unlockedSubsPerMain must be 0..4");

            _ids.Clear();
            _idSet.Clear();
            for (int i = 0; i < save.Party.Count; i++)
            {
                AddDistinct(save.Party[i]);
            }

            for (int i = 0; i < save.Partners.Count; i++)
            {
                AddDistinct(save.Partners[i].SubInstanceId);
            }

            Capacity = Math.Min(MaxCarried, Math.Max(CapacityFor(unlockedSubsPerMain), _ids.Count));
        }

        /// <summary>True when <paramref name="instanceId"/> is currently carried on the player.</summary>
        /// <remarks>Pre: none. Post: membership result. Side effects: none.</remarks>
        public bool Contains(int instanceId) => _idSet.Contains(instanceId);

        /// <summary>Adds a newly received creature (such as the beginner starter) if capacity permits.</summary>
        /// <remarks>
        /// Pre: instanceId &gt;= 1.
        /// Post: returns true iff instanceId is now in Ids (either already present or appended under Capacity).
        /// Side effects: appends to Ids/IdSet when not present and Count &lt; Capacity.
        /// </remarks>
        public bool TryInclude(int instanceId)
        {
            Contract.Requires(instanceId >= 1, "instanceId must be >= 1");
            if (_idSet.Contains(instanceId))
            {
                return true;
            }

            if (_ids.Count >= Capacity)
            {
                return false;
            }

            _ids.Add(instanceId);
            _idSet.Add(instanceId);
            return true;
        }

        /// <summary>True iff every main and sub-partner in the candidate loadout belongs to this carried roster.</summary>
        /// <remarks>
        /// Pre: party != null; partners != null.
        /// Post: true iff all referenced ids are carried.
        /// Side effects: none.
        /// </remarks>
        public bool IsLoadoutWithinCarried(IReadOnlyList<int> party, IReadOnlyList<PartnerPair> partners)
        {
            Contract.Requires(party != null, "party is required");
            Contract.Requires(partners != null, "partners is required");

            for (int i = 0; i < party.Count; i++)
            {
                if (!_idSet.Contains(party[i])) return false;
            }

            for (int i = 0; i < partners.Count; i++)
            {
                if (!_idSet.Contains(partners[i].MainInstanceId) || !_idSet.Contains(partners[i].SubInstanceId))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>True iff every main and sub-partner stored in <paramref name="preset"/> is currently carried.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: false if preset == null or any preset creature is not in Ids; true otherwise.
        /// Side effects: none.
        /// </remarks>
        public bool IsPresetWithinCarried(LoadoutPreset preset)
        {
            if (preset == null)
            {
                return false;
            }

            return IsLoadoutWithinCarried(preset.Party, preset.Partners);
        }

        private void AddDistinct(int instanceId)
        {
            if (instanceId >= 1 && _idSet.Add(instanceId))
            {
                _ids.Add(instanceId);
            }
        }
    }

    /// <summary>Result of a non-combat party or sub-partner reconfiguration rule check.</summary>
    public enum FieldLoadoutOpResult
    {
        /// <summary>Accepted and committed to the candidate save.</summary>
        Ok = 0,
        /// <summary>Cannot edit party or sub-partners during active combat.</summary>
        InCombat = 1,
        /// <summary>In the wilderness, only carried creatures may be used (box creatures require a safe zone).</summary>
        NotCarried = 2,
        /// <summary>Referenced main is not currently in the main party.</summary>
        NotInParty = 3,
        /// <summary>Main party is already at the 6-creature cap.</summary>
        PartyFull = 4,
        /// <summary>At least one main must remain in the party.</summary>
        LastMain = 5,
        /// <summary>At least one alive main must remain in the 4-slot battle pool (#1..#4).</summary>
        NoAliveBattleMain = 6,
        /// <summary>Cannot assign a creature as its own sub-partner or promote an already-active main.</summary>
        SameCreature = 7,
        /// <summary>Target main has no remaining unlocked sub-partner slots.</summary>
        PartnerFull = 8,
        /// <summary>Target main and sub-partner share no relation edge.</summary>
        NoRelation = 9,
        /// <summary>Sub-partner evolution stage exceeds target main's stage.</summary>
        SubStageAboveMain = 10,
        /// <summary>Species definition was not found in lookup.</summary>
        UnknownSpecies = 11,
        /// <summary>Legacy/unused after GD-04 removed the innate element-vs-resist hard restriction (kept for enum stability).</summary>
        SubElementExceedsMainResist = 12,
    }

    /// <summary>
    /// Pure non-combat loadout rules for reassigning 0 HP creatures to sub-partners, enforcing the 4-main battle
    /// pool liveness invariant, and restricting wilderness edits strictly to carried creatures.
    /// REQ: docs/design/creatures.md#隊伍規則, docs/design/combat.md#召喚與輪替.
    /// </summary>
    /// <remarks>
    /// Pre: non-null save and lookup arguments; caller persists or refreshes runtime after <see cref="FieldLoadoutOpResult.Ok"/>.
    /// Post: any non-Ok refusal leaves <paramref name="save"/> completely unchanged.
    /// Side effects: mutates <paramref name="save"/> only on <see cref="FieldLoadoutOpResult.Ok"/>.
    /// </remarks>
    public static class FieldLoadoutRules
    {
        /// <summary>True when at least one creature in battle slots #1..#4 is alive (not in <paramref name="faintedIds"/>).</summary>
        /// <remarks>
        /// Pre: party != null.
        /// Post: false if party is empty or all of party[0..min(Count,4)-1] are in faintedIds; true otherwise.
        /// Side effects: none.
        /// </remarks>
        public static bool HasAliveBattleMain(IReadOnlyList<int> party, IReadOnlyCollection<int> faintedIds)
        {
            Contract.Requires(party != null, "party is required");
            if (party.Count == 0)
            {
                return false;
            }

            if (faintedIds == null || faintedIds.Count == 0)
            {
                return true;
            }

            HashSet<int> fainted = AsSet(faintedIds);
            int poolCount = Math.Min(party.Count, FieldCarriedRoster.MaxBattleMains);
            for (int i = 0; i < poolCount; i++)
            {
                if (!fainted.Contains(party[i]))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>True when at least one creature in <paramref name="candidateIds"/> is alive.</summary>
        /// <remarks>
        /// Pre: candidateIds != null.
        /// Post: true iff an id in candidateIds is not present in faintedIds.
        /// Side effects: none.
        /// </remarks>
        public static bool HasAnyAlive(IReadOnlyCollection<int> candidateIds, IReadOnlyCollection<int> faintedIds)
        {
            Contract.Requires(candidateIds != null, "candidateIds is required");
            if (candidateIds.Count == 0)
            {
                return false;
            }

            if (faintedIds == null || faintedIds.Count == 0)
            {
                return true;
            }

            HashSet<int> fainted = AsSet(faintedIds);
            foreach (int id in candidateIds)
            {
                if (!fainted.Contains(id))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Moves a party main (typically at 0 HP / fainted) directly into a sub-partner slot of another main outside combat.
        /// </summary>
        /// <remarks>
        /// Pre: save != null; relations != null; species != null; 0 &lt;= unlockedSubsPerMain &lt;= 4.
        /// Post: Ok iff not in combat, both in Party (and carriedIds if provided), Party retains >= 1 main and an alive
        ///       battle main if one previously existed, and PartnerLoadout accepts the pairing; any prior subs of the
        ///       demoted main are released (staying in carriedIds). Refusals leave save untouched.
        /// Side effects: mutates save.Party and save.Partners on Ok.
        /// </remarks>
        public static FieldLoadoutOpResult TryDemoteMainToPartner(
            LobbySave save,
            int mainToDemoteId,
            int targetMainId,
            IRelationGraph relations,
            ISpeciesLookup species,
            int unlockedSubsPerMain,
            bool inCombat,
            IReadOnlyCollection<int> carriedIds,
            IReadOnlyCollection<int> faintedIds)
        {
            Contract.Requires(save != null, "save is required");
            Contract.Requires(relations != null, "relations is required");
            Contract.Requires(species != null, "species is required");
            Contract.Requires(unlockedSubsPerMain >= 0 && unlockedSubsPerMain <= FieldCarriedRoster.MaxSubsPerMain,
                "unlockedSubsPerMain must be 0..4");

            if (inCombat) return FieldLoadoutOpResult.InCombat;
            if (mainToDemoteId == targetMainId) return FieldLoadoutOpResult.SameCreature;
            if (!Contains(save.Party, mainToDemoteId) || !Contains(save.Party, targetMainId))
            {
                return FieldLoadoutOpResult.NotInParty;
            }

            if (carriedIds != null)
            {
                HashSet<int> carried = AsSet(carriedIds);
                if (!carried.Contains(mainToDemoteId) || !carried.Contains(targetMainId))
                {
                    return FieldLoadoutOpResult.NotCarried;
                }
            }

            if (save.Party.Count <= 1) return FieldLoadoutOpResult.LastMain;

            var nextParty = new List<int>(save.Party.Count - 1);
            for (int i = 0; i < save.Party.Count; i++)
            {
                if (save.Party[i] != mainToDemoteId)
                {
                    nextParty.Add(save.Party[i]);
                }
            }

            if (faintedIds != null && HasAliveBattleMain(save.Party, faintedIds) && !HasAliveBattleMain(nextParty, faintedIds))
            {
                return FieldLoadoutOpResult.NoAliveBattleMain;
            }

            if (!TryGetOwned(save, targetMainId, out OwnedCreature targetMain) ||
                !TryGetOwned(save, mainToDemoteId, out OwnedCreature demoted))
            {
                return FieldLoadoutOpResult.NotCarried;
            }

            if (!species.TryGet(targetMain.SpeciesId, out _) || !species.TryGet(demoted.SpeciesId, out _))
            {
                return FieldLoadoutOpResult.UnknownSpecies;
            }

            var nextPairs = new List<PartnerPair>(save.Partners.Count + 1);
            var loadout = new PartnerLoadout(nextParty, unlockedSubsPerMain);
            for (int i = 0; i < save.Partners.Count; i++)
            {
                PartnerPair pair = save.Partners[i];
                if (pair.MainInstanceId == mainToDemoteId) continue;
                if (!TryGetOwned(save, pair.MainInstanceId, out OwnedCreature m) ||
                    !TryGetOwned(save, pair.SubInstanceId, out OwnedCreature s))
                {
                    continue;
                }

                if (!species.TryGet(m.SpeciesId, out _) || !species.TryGet(s.SpeciesId, out _)) continue;
                if (loadout.TryAssign(m, s, relations, species) == PartnerResult.Ok)
                {
                    nextPairs.Add(pair);
                }
            }

            PartnerResult assign = loadout.TryAssign(targetMain, demoted, relations, species);
            if (assign != PartnerResult.Ok)
            {
                return MapPartnerResult(assign);
            }

            nextPairs.Add(new PartnerPair(targetMainId, mainToDemoteId));
            save.SetPartners(Array.Empty<PartnerPair>());
            save.SetParty(nextParty);
            save.SetPartners(nextPairs);
            return FieldLoadoutOpResult.Ok;
        }

        /// <summary>Promotes a carried non-party creature (including an assigned sub-partner) into the main party outside combat.</summary>
        /// <remarks>
        /// Pre: save != null.
        /// Post: Ok iff not in combat, owned (and in carriedIds if provided), not already in Party, and Party.Count &lt; MaxParty;
        ///       if creatureId was serving as a sub-partner, that pairing is removed first. Refusals leave save untouched.
        /// Side effects: mutates save.Partners and save.Party on Ok.
        /// </remarks>
        public static FieldLoadoutOpResult TryPromoteCarriedToParty(
            LobbySave save,
            int creatureId,
            bool inCombat,
            IReadOnlyCollection<int> carriedIds)
        {
            Contract.Requires(save != null, "save is required");
            if (inCombat) return FieldLoadoutOpResult.InCombat;
            if (Contains(save.Party, creatureId)) return FieldLoadoutOpResult.SameCreature;

            if (carriedIds != null)
            {
                HashSet<int> carried = AsSet(carriedIds);
                if (!carried.Contains(creatureId)) return FieldLoadoutOpResult.NotCarried;
            }

            if (!TryGetOwned(save, creatureId, out _)) return FieldLoadoutOpResult.NotCarried;
            if (save.Party.Count >= LobbySave.MaxParty) return FieldLoadoutOpResult.PartyFull;

            var nextPairs = new List<PartnerPair>(save.Partners.Count);
            bool removedPartner = false;
            for (int i = 0; i < save.Partners.Count; i++)
            {
                if (save.Partners[i].SubInstanceId == creatureId)
                {
                    removedPartner = true;
                    continue;
                }
                nextPairs.Add(save.Partners[i]);
            }

            var nextParty = new List<int>(save.Party.Count + 1);
            nextParty.AddRange(save.Party);
            nextParty.Add(creatureId);

            if (removedPartner)
            {
                save.SetPartners(nextPairs);
            }
            save.SetParty(nextParty);
            return FieldLoadoutOpResult.Ok;
        }

        /// <summary>Removes <paramref name="mainId"/> from the main party outside combat while preserving battle pool liveness.</summary>
        /// <remarks>
        /// Pre: save != null.
        /// Post: Ok iff not in combat, mainId in Party, Party.Count &gt; 1, and removing it does not wipe out alive battle mains.
        /// Side effects: mutates save.Party (and releases mainId's sub-partners) on Ok.
        /// </remarks>
        public static FieldLoadoutOpResult TryRemoveFromParty(
            LobbySave save,
            int mainId,
            bool inCombat,
            IReadOnlyCollection<int> faintedIds)
        {
            Contract.Requires(save != null, "save is required");
            if (inCombat) return FieldLoadoutOpResult.InCombat;
            if (!Contains(save.Party, mainId)) return FieldLoadoutOpResult.NotInParty;
            if (save.Party.Count <= 1) return FieldLoadoutOpResult.LastMain;

            var nextParty = new List<int>(save.Party.Count - 1);
            for (int i = 0; i < save.Party.Count; i++)
            {
                if (save.Party[i] != mainId) nextParty.Add(save.Party[i]);
            }

            if (faintedIds != null && HasAliveBattleMain(save.Party, faintedIds) && !HasAliveBattleMain(nextParty, faintedIds))
            {
                return FieldLoadoutOpResult.NoAliveBattleMain;
            }

            save.SetParty(nextParty);
            return FieldLoadoutOpResult.Ok;
        }

        /// <summary>Swaps two party positions outside combat while guarding against leaving all 4 battle slots fainted.</summary>
        /// <remarks>
        /// Pre: save != null; 0 &lt;= fromIndex &lt; save.Party.Count; 0 &lt;= toIndex &lt; save.Party.Count.
        /// Post: Ok iff not in combat and swap preserves an alive battle main when one existed.
        /// Side effects: mutates save.Party on Ok.
        /// </remarks>
        public static FieldLoadoutOpResult TryReorderParty(
            LobbySave save,
            int fromIndex,
            int toIndex,
            bool inCombat,
            IReadOnlyCollection<int> faintedIds)
        {
            Contract.Requires(save != null, "save is required");
            Contract.Requires(fromIndex >= 0 && fromIndex < save.Party.Count, "fromIndex out of range");
            Contract.Requires(toIndex >= 0 && toIndex < save.Party.Count, "toIndex out of range");

            if (inCombat) return FieldLoadoutOpResult.InCombat;
            if (fromIndex == toIndex) return FieldLoadoutOpResult.Ok;

            var nextParty = new List<int>(save.Party);
            (nextParty[fromIndex], nextParty[toIndex]) = (nextParty[toIndex], nextParty[fromIndex]);

            if (faintedIds != null && HasAliveBattleMain(save.Party, faintedIds) && !HasAliveBattleMain(nextParty, faintedIds))
            {
                return FieldLoadoutOpResult.NoAliveBattleMain;
            }

            save.SetParty(nextParty);
            return FieldLoadoutOpResult.Ok;
        }

        /// <summary>Equips a carried non-party creature (including 0 HP) as a sub-partner of <paramref name="mainId"/> outside combat.</summary>
        /// <remarks>
        /// Pre: save != null; relations != null; species != null; 0 &lt;= unlockedSubsPerMain &lt;= 4.
        /// Post: Ok iff not in combat, mainId in Party, subId not in Party, both owned (and carried if carriedIds != null),
        ///       and PartnerLoadout validates relation, stage, element-vs-resist, and slot limit. Reassigns subId from another main if needed.
        /// Side effects: mutates save.Partners on Ok.
        /// </remarks>
        public static FieldLoadoutOpResult TryEquipPartner(
            LobbySave save,
            int mainId,
            int subId,
            IRelationGraph relations,
            ISpeciesLookup species,
            int unlockedSubsPerMain,
            bool inCombat,
            IReadOnlyCollection<int> carriedIds)
        {
            Contract.Requires(save != null, "save is required");
            Contract.Requires(relations != null, "relations is required");
            Contract.Requires(species != null, "species is required");
            Contract.Requires(unlockedSubsPerMain >= 0 && unlockedSubsPerMain <= FieldCarriedRoster.MaxSubsPerMain,
                "unlockedSubsPerMain must be 0..4");

            if (inCombat) return FieldLoadoutOpResult.InCombat;
            if (mainId == subId || Contains(save.Party, subId)) return FieldLoadoutOpResult.SameCreature;
            if (!Contains(save.Party, mainId)) return FieldLoadoutOpResult.NotInParty;

            if (carriedIds != null)
            {
                HashSet<int> carried = AsSet(carriedIds);
                if (!carried.Contains(mainId) || !carried.Contains(subId))
                {
                    return FieldLoadoutOpResult.NotCarried;
                }
            }

            if (!TryGetOwned(save, mainId, out OwnedCreature main) ||
                !TryGetOwned(save, subId, out OwnedCreature sub))
            {
                return FieldLoadoutOpResult.NotCarried;
            }

            if (!species.TryGet(main.SpeciesId, out _) || !species.TryGet(sub.SpeciesId, out _))
            {
                return FieldLoadoutOpResult.UnknownSpecies;
            }

            var nextPairs = new List<PartnerPair>(save.Partners.Count + 1);
            var loadout = new PartnerLoadout(save.Party, unlockedSubsPerMain);
            for (int i = 0; i < save.Partners.Count; i++)
            {
                PartnerPair pair = save.Partners[i];
                if (pair.SubInstanceId == subId) continue;
                if (!TryGetOwned(save, pair.MainInstanceId, out OwnedCreature m) ||
                    !TryGetOwned(save, pair.SubInstanceId, out OwnedCreature s))
                {
                    continue;
                }

                if (!species.TryGet(m.SpeciesId, out _) || !species.TryGet(s.SpeciesId, out _)) continue;
                if (loadout.TryAssign(m, s, relations, species) == PartnerResult.Ok)
                {
                    nextPairs.Add(pair);
                }
            }

            PartnerResult assign = loadout.TryAssign(main, sub, relations, species);
            if (assign != PartnerResult.Ok)
            {
                return MapPartnerResult(assign);
            }

            nextPairs.Add(new PartnerPair(mainId, subId));
            save.SetPartners(nextPairs);
            return FieldLoadoutOpResult.Ok;
        }

        private static FieldLoadoutOpResult MapPartnerResult(PartnerResult result) => result switch
        {
            PartnerResult.UnknownMain => FieldLoadoutOpResult.NotInParty,
            PartnerResult.SubIsAMain => FieldLoadoutOpResult.SameCreature,
            PartnerResult.MainFull => FieldLoadoutOpResult.PartnerFull,
            PartnerResult.NoRelation => FieldLoadoutOpResult.NoRelation,
            PartnerResult.SubStageAboveMain => FieldLoadoutOpResult.SubStageAboveMain,
            PartnerResult.SubElementExceedsMainResist => FieldLoadoutOpResult.SubElementExceedsMainResist,
            _ => FieldLoadoutOpResult.PartnerFull,
        };

        private static bool Contains(IReadOnlyList<int> list, int id)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == id) return true;
            }
            return false;
        }

        private static bool TryGetOwned(LobbySave save, int id, out OwnedCreature creature)
        {
            for (int i = 0; i < save.Owned.Count; i++)
            {
                if (save.Owned[i].InstanceId == id)
                {
                    creature = save.Owned[i];
                    return true;
                }
            }

            creature = default;
            return false;
        }

        private static HashSet<int> AsSet(IReadOnlyCollection<int> ids) =>
            ids as HashSet<int> ?? new HashSet<int>(ids);
    }
}
