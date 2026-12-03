using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.Crafting;
using Cosmimera.Creatures;

namespace Cosmimera.Save
{
    /// <summary>Configuration flags for player-side auto-random loadout generation from owned stock and creatures.</summary>
    /// <remarks>Pre: TargetPartySize in 0..LobbySave.MaxParty. Post: immutable options. Side effects: none.</remarks>
    public readonly struct PlayerAutoLoadoutOptions
    {
        /// <summary>Creates player auto-loadout options.</summary>
        /// <remarks>
        /// Pre: 0 &lt;= targetPartySize &lt;= LobbySave.MaxParty (0 selects up to MaxParty from owned creatures).
        /// Post: properties equal arguments.
        /// Side effects: none.
        /// </remarks>
        public PlayerAutoLoadoutOptions(
            bool randomizeParty,
            bool randomizePartners,
            bool randomizeEquipment,
            bool preferAffixed = false,
            int targetPartySize = 0)
        {
            Contract.Requires(targetPartySize >= 0 && targetPartySize <= LobbySave.MaxParty,
                "targetPartySize must be 0..MaxParty");
            RandomizeParty = randomizeParty;
            RandomizePartners = randomizePartners;
            RandomizeEquipment = randomizeEquipment;
            PreferAffixed = preferAffixed;
            TargetPartySize = targetPartySize;
        }

        /// <summary>Whether to randomize the main party (up to 6 owned creatures).</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool RandomizeParty { get; }

        /// <summary>Whether to randomize sub-partner assignments across the party.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool RandomizePartners { get; }

        /// <summary>Whether to randomize the player's 7 equipment slots from CraftStock.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool RandomizeEquipment { get; }

        /// <summary>When true, prioritizes affixed creatures and effect-bearing equipment before general candidates.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool PreferAffixed { get; }

        /// <summary>Optional target party size (0 = automatic up to MaxParty; 1..MaxParty = explicit cap).</summary>
        /// <remarks>Pre: none. Post: 0..LobbySave.MaxParty. Side effects: none.</remarks>
        public int TargetPartySize { get; }

        /// <summary>Randomizes party, sub-partners, and 7-slot player equipment uniformly from owned stock.</summary>
        /// <remarks>Pre: none. Post: all three sections enabled. Side effects: none.</remarks>
        public static PlayerAutoLoadoutOptions Full => new PlayerAutoLoadoutOptions(true, true, true, preferAffixed: false);

        /// <summary>Randomizes party, sub-partners, and equipment while prioritizing affixed creatures and effect-bearing gear.</summary>
        /// <remarks>Pre: none. Post: all three sections enabled with PreferAffixed true. Side effects: none.</remarks>
        public static PlayerAutoLoadoutOptions FullPreferAffixed => new PlayerAutoLoadoutOptions(true, true, true, preferAffixed: true);

        /// <summary>Randomizes only the player's 7 equipment slots without modifying party or sub-partners.</summary>
        /// <remarks>Pre: none. Post: only RandomizeEquipment true. Side effects: none.</remarks>
        public static PlayerAutoLoadoutOptions EquipmentOnly => new PlayerAutoLoadoutOptions(false, false, true, preferAffixed: false);

        /// <summary>Randomizes only main party and sub-partners without modifying player equipment.</summary>
        /// <remarks>Pre: none. Post: RandomizeParty and RandomizePartners true; RandomizeEquipment false. Side effects: none.</remarks>
        public static PlayerAutoLoadoutOptions PartyAndPartnersOnly => new PlayerAutoLoadoutOptions(true, true, false, preferAffixed: false);
    }

    /// <summary>Summary of a player auto-random loadout pass applied to a <see cref="LobbySave"/>.</summary>
    /// <remarks>Pre: returned by PlayerAutoLoadoutRules.TryApply. Post: immutable counts/snapshots. Side effects: none.</remarks>
    public sealed class PlayerAutoLoadoutResult
    {
        internal PlayerAutoLoadoutResult(
            bool applied,
            ulong seed,
            IReadOnlyList<int> partyIds,
            IReadOnlyList<PartnerPair> partnerPairs,
            IReadOnlyList<EquippedItem> equippedItems,
            GripMode? activeGrip,
            int mainAffixCount,
            int partnerAffixCount,
            int equipmentEffectCount)
        {
            Applied = applied;
            Seed = seed;
            PartyIds = partyIds;
            PartnerPairs = partnerPairs;
            EquippedItems = equippedItems;
            ActiveGrip = activeGrip;
            MainAffixCount = mainAffixCount;
            PartnerAffixCount = partnerAffixCount;
            EquipmentEffectCount = equipmentEffectCount;
        }

        /// <summary>True when the save was updated; false when nothing could be applied or an overflow prevented unequipping.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool Applied { get; }

        /// <summary>Deterministic seed used for this roll.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public ulong Seed { get; }

        /// <summary>Resulting party instance ids in order.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<int> PartyIds { get; }

        /// <summary>Resulting sub-partner pairs.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<PartnerPair> PartnerPairs { get; }

        /// <summary>Resulting equipped player entries (Owner == 0).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<EquippedItem> EquippedItems { get; }

        /// <summary>Resulting hand grip mode, or null when hands are empty.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public GripMode? ActiveGrip { get; }

        /// <summary>Count of party main creatures carrying an innate affix.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int MainAffixCount { get; }

        /// <summary>Count of assigned sub-partner creatures carrying an innate affix (25% inherited).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int PartnerAffixCount { get; }

        /// <summary>Total creature-effect entries contributed by the player's equipped gear (plus innate affixes count).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int EquipmentEffectCount { get; }
    }

    /// <summary>
    /// Pure deterministic player-side auto-random loadout rules operating strictly over owned creatures and crafting
    /// stock in <see cref="LobbySave"/> while conserving all item copies, looks, and partner/grip constraints.
    /// </summary>
    /// <remarks>Pre: non-null save, catalog, relation graph, species lookup, and valid slot cap. Post: deterministic &amp; atomic. Side effects: mutates save on Applied == true.</remarks>
    public static class PlayerAutoLoadoutRules
    {
        private static readonly string[] ArmorAccessorySlots =
        {
            EquipmentSlots.Head,
            EquipmentSlots.Upper,
            EquipmentSlots.Hands,
            EquipmentSlots.Lower,
            EquipmentSlots.Accessory,
        };

        /// <summary>
        /// Atomically randomizes the requested sections (party, sub-partners, 7-slot equipment) from what
        /// <paramref name="save"/> currently owns.
        /// </summary>
        /// <remarks>
        /// Pre: save != null; catalog != null; relations != null; species != null;
        ///      0 &lt;= unlockedSubsPerMain &lt;= PartnerLoadout.MaxSubsPerMain;
        ///      0 &lt;= options.TargetPartySize &lt;= LobbySave.MaxParty.
        /// Post: Applied == false leaves save completely untouched; Applied == true preserves all owned creatures and
        ///       total item counts (CraftStock + Equipment) and guarantees valid PartnerLoadout &amp; PlayerGrips.
        /// Side effects: mutates save on Applied == true.
        /// </remarks>
        public static PlayerAutoLoadoutResult TryApply(
            LobbySave save,
            ulong seed,
            CraftCatalog catalog,
            IRelationGraph relations,
            ISpeciesLookup species,
            int unlockedSubsPerMain,
            in PlayerAutoLoadoutOptions options) =>
            TryApply(save, seed, catalog, relations, species, unlockedSubsPerMain, options, allowedCreatureIds: null);

        /// <summary>
        /// Atomically randomizes the requested sections (party, sub-partners, 7-slot equipment) from what
        /// <paramref name="save"/> currently owns, optionally restricting party and partner candidates to
        /// <paramref name="allowedCreatureIds"/> (used when rolling a team from a Creature Box folder/filter).
        /// </summary>
        /// <remarks>
        /// Pre: save != null; catalog != null; relations != null; species != null;
        ///      0 &lt;= unlockedSubsPerMain &lt;= PartnerLoadout.MaxSubsPerMain;
        ///      0 &lt;= options.TargetPartySize &lt;= LobbySave.MaxParty.
        /// Post: Applied == false leaves save completely untouched; Applied == true preserves all owned creatures and
        ///       total item counts (CraftStock + Equipment), keeps party/partner choices inside allowedCreatureIds when
        ///       provided, and guarantees valid PartnerLoadout &amp; PlayerGrips.
        /// Side effects: mutates save on Applied == true.
        /// </remarks>
        public static PlayerAutoLoadoutResult TryApply(
            LobbySave save,
            ulong seed,
            CraftCatalog catalog,
            IRelationGraph relations,
            ISpeciesLookup species,
            int unlockedSubsPerMain,
            in PlayerAutoLoadoutOptions options,
            IReadOnlyCollection<int> allowedCreatureIds) =>
            TryApply(save, seed, catalog, relations, species, unlockedSubsPerMain, options, allowedCreatureIds, faintedCreatureIds: null);

        /// <summary>
        /// Atomically randomizes the requested sections (party, sub-partners, 7-slot equipment) from what
        /// <paramref name="save"/> currently owns, optionally restricting party and partner candidates to
        /// <paramref name="allowedCreatureIds"/> and avoiding placing <paramref name="faintedCreatureIds"/> (0 HP)
        /// into the main party when alive candidates exist (so 0 HP creatures can be routed to sub-partner slots).
        /// </summary>
        /// <remarks>
        /// Pre: save != null; catalog != null; relations != null; species != null;
        ///      0 &lt;= unlockedSubsPerMain &lt;= PartnerLoadout.MaxSubsPerMain;
        ///      0 &lt;= options.TargetPartySize &lt;= LobbySave.MaxParty.
        /// Post: Applied == false leaves save completely untouched; Applied == true preserves all owned creatures and
        ///       total item counts (CraftStock + Equipment), keeps party/partner choices inside allowedCreatureIds when
        ///       provided, prioritizes alive creatures as mains when available, and guarantees valid PartnerLoadout &amp; PlayerGrips.
        /// Side effects: mutates save on Applied == true.
        /// </remarks>
        public static PlayerAutoLoadoutResult TryApply(
            LobbySave save,
            ulong seed,
            CraftCatalog catalog,
            IRelationGraph relations,
            ISpeciesLookup species,
            int unlockedSubsPerMain,
            in PlayerAutoLoadoutOptions options,
            IReadOnlyCollection<int> allowedCreatureIds,
            IReadOnlyCollection<int> faintedCreatureIds) =>
            TryApply(save, seed, catalog, relations, species, unlockedSubsPerMain, options, allowedCreatureIds,
                faintedCreatureIds, excludedCreatureIds: null);

        /// <summary>
        /// Atomically randomizes the requested sections (party, sub-partners, 7-slot equipment) from what
        /// <paramref name="save"/> currently owns, optionally restricting candidates to
        /// <paramref name="allowedCreatureIds"/>, avoiding <paramref name="faintedCreatureIds"/> as mains,
        /// and excluding <paramref name="excludedCreatureIds"/> (such as creatures stationed on Homesteads).
        /// </summary>
        /// <remarks>
        /// Pre: save != null; catalog != null; relations != null; species != null;
        ///      0 &lt;= unlockedSubsPerMain &lt;= PartnerLoadout.MaxSubsPerMain;
        ///      0 &lt;= options.TargetPartySize &lt;= LobbySave.MaxParty.
        /// Post: Applied == false leaves save completely untouched; Applied == true preserves all owned creatures and
        ///       total item counts (CraftStock + Equipment), keeps party/partner choices inside allowedCreatureIds when
        ///       provided and outside excludedCreatureIds when provided, and guarantees valid PartnerLoadout &amp; PlayerGrips.
        /// Side effects: mutates save on Applied == true.
        /// </remarks>
        public static PlayerAutoLoadoutResult TryApply(
            LobbySave save,
            ulong seed,
            CraftCatalog catalog,
            IRelationGraph relations,
            ISpeciesLookup species,
            int unlockedSubsPerMain,
            in PlayerAutoLoadoutOptions options,
            IReadOnlyCollection<int> allowedCreatureIds,
            IReadOnlyCollection<int> faintedCreatureIds,
            IReadOnlyCollection<int> excludedCreatureIds)
        {
            Contract.Requires(save != null, "save is required");
            Contract.Requires(catalog != null, "catalog is required");
            Contract.Requires(relations != null, "relations is required");
            Contract.Requires(species != null, "species is required");
            Contract.Requires(unlockedSubsPerMain >= 0 && unlockedSubsPerMain <= PartnerLoadout.MaxSubsPerMain,
                "unlockedSubsPerMain must be 0..4");
            Contract.Requires(options.TargetPartySize >= 0 && options.TargetPartySize <= LobbySave.MaxParty,
                "TargetPartySize must be 0..MaxParty");

            if ((!options.RandomizeParty && !options.RandomizePartners && !options.RandomizeEquipment) ||
                (save.Owned.Count == 0 && (options.RandomizeParty || options.RandomizePartners)))
            {
                return BuildResult(save, seed, applied: false, catalog);
            }

            HashSet<int> allowedSet = null;
            if (allowedCreatureIds != null)
            {
                allowedSet = allowedCreatureIds as HashSet<int> ?? new HashSet<int>(allowedCreatureIds);
                if (allowedSet.Count == 0 && (options.RandomizeParty || options.RandomizePartners))
                {
                    return BuildResult(save, seed, applied: false, catalog);
                }
            }

            HashSet<int> faintedSet = null;
            if (faintedCreatureIds != null && faintedCreatureIds.Count > 0)
            {
                faintedSet = faintedCreatureIds as HashSet<int> ?? new HashSet<int>(faintedCreatureIds);
            }

            HashSet<int> excludedSet = null;
            if (excludedCreatureIds != null && excludedCreatureIds.Count > 0)
            {
                excludedSet = excludedCreatureIds as HashSet<int> ?? new HashSet<int>(excludedCreatureIds);
            }

            LobbySave candidate = save.Clone();
            var rng = new Pcg32(seed, 0x9E3779B97F4A7C15UL);

            if (options.RandomizeParty)
            {
                if (!RandomizeParty(candidate, options, allowedSet, faintedSet, excludedSet, ref rng))
                {
                    return BuildResult(save, seed, applied: false, catalog);
                }
            }

            if (options.RandomizePartners)
            {
                RandomizePartners(candidate, relations, species, unlockedSubsPerMain, options.PreferAffixed,
                    allowedSet, excludedSet, ref rng);
            }

            if (options.RandomizeEquipment)
            {
                if (!RandomizeEquipment(candidate, catalog, options.PreferAffixed, ref rng))
                {
                    return BuildResult(save, seed, applied: false, catalog);
                }
            }

            // Commit atomically into caller's LobbySave.
            if (candidate.Party.Count > 0)
            {
                save.SetPartners(Array.Empty<PartnerPair>());
                save.SetParty(candidate.Party);
                save.SetPartners(candidate.Partners);
            }
            save.CraftStock.CopyFrom(candidate.CraftStock);
            save.Equipment.Restore(candidate.Equipment.Snapshot());

            return BuildResult(save, seed, applied: true, catalog);
        }

        private static bool RandomizeParty(
            LobbySave candidate,
            in PlayerAutoLoadoutOptions options,
            HashSet<int> allowedSet,
            HashSet<int> faintedSet,
            HashSet<int> excludedSet,
            ref Pcg32 rng)
        {
            var aliveAffixed = new List<OwnedCreature>(candidate.Owned.Count);
            var aliveRegular = new List<OwnedCreature>(candidate.Owned.Count);
            var faintedAffixed = new List<OwnedCreature>();
            var faintedRegular = new List<OwnedCreature>();
            for (int i = 0; i < candidate.Owned.Count; i++)
            {
                OwnedCreature o = candidate.Owned[i];
                if (allowedSet != null && !allowedSet.Contains(o.InstanceId))
                {
                    continue;
                }
                if (excludedSet != null && excludedSet.Contains(o.InstanceId))
                {
                    continue;
                }

                bool fainted = faintedSet != null && faintedSet.Contains(o.InstanceId);
                if (fainted)
                {
                    if (options.PreferAffixed && o.HasAffix) faintedAffixed.Add(o);
                    else faintedRegular.Add(o);
                }
                else
                {
                    if (options.PreferAffixed && o.HasAffix) aliveAffixed.Add(o);
                    else aliveRegular.Add(o);
                }
            }

            int aliveCount = aliveAffixed.Count + aliveRegular.Count;
            int totalCount = aliveCount + faintedAffixed.Count + faintedRegular.Count;
            if (totalCount == 0) return false;

            // Prioritize alive creatures for mains so 0 HP creatures remain in reserve for sub-partner assignment.
            List<OwnedCreature> primaryAffixed = aliveCount > 0 ? aliveAffixed : faintedAffixed;
            List<OwnedCreature> primaryRegular = aliveCount > 0 ? aliveRegular : faintedRegular;
            int poolCount = primaryAffixed.Count + primaryRegular.Count;

            int maxAllowed = Math.Min(poolCount, LobbySave.MaxParty);
            int targetCount = options.TargetPartySize > 0
                ? Math.Min(options.TargetPartySize, maxAllowed)
                : maxAllowed;

            primaryAffixed.Sort((a, b) => a.InstanceId.CompareTo(b.InstanceId));
            primaryRegular.Sort((a, b) => a.InstanceId.CompareTo(b.InstanceId));
            Shuffle(primaryAffixed, ref rng);
            Shuffle(primaryRegular, ref rng);

            var newParty = new List<int>(targetCount);
            for (int i = 0; i < primaryAffixed.Count && newParty.Count < targetCount; i++) newParty.Add(primaryAffixed[i].InstanceId);
            for (int i = 0; i < primaryRegular.Count && newParty.Count < targetCount; i++) newParty.Add(primaryRegular[i].InstanceId);

            var priorPartners = new List<PartnerPair>(candidate.Partners);
            candidate.SetPartners(Array.Empty<PartnerPair>());
            candidate.SetParty(newParty);

            if (!options.RandomizePartners && priorPartners.Count > 0)
            {
                var partySet = new HashSet<int>(newParty);
                var kept = new List<PartnerPair>();
                foreach (PartnerPair p in priorPartners)
                {
                    if (partySet.Contains(p.MainInstanceId) && !partySet.Contains(p.SubInstanceId))
                    {
                        kept.Add(p);
                    }
                }
                candidate.SetPartners(kept);
            }

            return true;
        }

        private static void RandomizePartners(
            LobbySave candidate,
            IRelationGraph relations,
            ISpeciesLookup species,
            int unlockedSubsPerMain,
            bool preferAffixed,
            HashSet<int> allowedSet,
            HashSet<int> excludedSet,
            ref Pcg32 rng)
        {
            if (candidate.Party.Count == 0) return;

            candidate.SetPartners(Array.Empty<PartnerPair>());
            if (unlockedSubsPerMain == 0) return;

            var loadout = new PartnerLoadout(candidate.Party, unlockedSubsPerMain);
            var partySet = new HashSet<int>(candidate.Party);
            var reserve = new List<OwnedCreature>(candidate.Owned.Count);
            for (int i = 0; i < candidate.Owned.Count; i++)
            {
                OwnedCreature o = candidate.Owned[i];
                if (!partySet.Contains(o.InstanceId) &&
                    (allowedSet == null || allowedSet.Contains(o.InstanceId)) &&
                    (excludedSet == null || !excludedSet.Contains(o.InstanceId)))
                {
                    reserve.Add(o);
                }
            }
            reserve.Sort((a, b) => a.InstanceId.CompareTo(b.InstanceId));

            var usedSubs = new HashSet<int>();
            var pairs = new List<PartnerPair>();
            var mainOrder = new List<int>(candidate.Party);

            for (int round = 0; round < unlockedSubsPerMain; round++)
            {
                Shuffle(mainOrder, ref rng);
                for (int m = 0; m < mainOrder.Count; m++)
                {
                    int mainId = mainOrder[m];
                    OwnedCreature main = candidate.Get(mainId);
                    if (!species.TryGet(main.SpeciesId, out _)) continue;

                    var affixedCandidates = new List<OwnedCreature>();
                    var generalCandidates = new List<OwnedCreature>();
                    for (int r = 0; r < reserve.Count; r++)
                    {
                        OwnedCreature sub = reserve[r];
                        if (usedSubs.Contains(sub.InstanceId)) continue;
                        if (!species.TryGet(sub.SpeciesId, out SpeciesInfo subInfo)) continue;
                        if (!species.TryGet(main.SpeciesId, out SpeciesInfo mainInfo)) continue;
                        if (subInfo.Stage > mainInfo.Stage) continue;
                        if (!PartnerLoadout.MeetsElementResistRule(mainInfo, subInfo)) continue;
                        if (!relations.AreRelated(main.SpeciesId, sub.SpeciesId)) continue;

                        if (preferAffixed && sub.HasAffix) affixedCandidates.Add(sub);
                        else generalCandidates.Add(sub);
                    }

                    List<OwnedCreature> pool = affixedCandidates.Count > 0 ? affixedCandidates : generalCandidates;
                    if (pool.Count == 0) continue;

                    OwnedCreature chosen = pool[(int)rng.NextUInt((uint)pool.Count)];
                    if (loadout.TryAssign(main, chosen, relations, species) == PartnerResult.Ok)
                    {
                        usedSubs.Add(chosen.InstanceId);
                        pairs.Add(new PartnerPair(mainId, chosen.InstanceId));
                    }
                }
            }

            candidate.SetPartners(pairs);
        }

        private static bool RandomizeEquipment(
            LobbySave candidate,
            CraftCatalog catalog,
            bool preferAffixed,
            ref Pcg32 rng)
        {
            foreach (EquippedItem entry in candidate.Equipment.Snapshot())
            {
                if (entry.Owner == 0 && !candidate.Equipment.TryUnequip(0, entry.Slot, candidate.CraftStock))
                {
                    return false;
                }
            }

            var oneHandIds = new List<string>();
            var twoHandIds = new List<string>();
            var shieldIds = new List<string>();
            var slotItems = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (string slot in ArmorAccessorySlots) slotItems[slot] = new List<string>();

            long totalOneHandCopies = 0;
            foreach (CraftStack stack in candidate.CraftStock.Snapshot())
            {
                if (stack.Quantity <= 0 || !catalog.TryGetItem(stack.Id, out CraftItem item) ||
                    item.Equipment == null || !item.Equipment.Allows(0))
                {
                    continue;
                }

                switch (item.Equipment.Kind)
                {
                    case EquipmentKind.OneHanded:
                        oneHandIds.Add(stack.Id);
                        totalOneHandCopies += stack.Quantity;
                        break;
                    case EquipmentKind.TwoHanded:
                        twoHandIds.Add(stack.Id);
                        break;
                    case EquipmentKind.Shield:
                        shieldIds.Add(stack.Id);
                        break;
                    case EquipmentKind.Head:
                        slotItems[EquipmentSlots.Head].Add(stack.Id);
                        break;
                    case EquipmentKind.Upper:
                        slotItems[EquipmentSlots.Upper].Add(stack.Id);
                        break;
                    case EquipmentKind.Hands:
                        slotItems[EquipmentSlots.Hands].Add(stack.Id);
                        break;
                    case EquipmentKind.Lower:
                        slotItems[EquipmentSlots.Lower].Add(stack.Id);
                        break;
                    case EquipmentKind.Accessory:
                        slotItems[EquipmentSlots.Accessory].Add(stack.Id);
                        break;
                }
            }

            // Pick a valid hand grip from currently owned weapons/shields without expanding large stack counts.
            var fullGrips = new List<GripMode>(3);
            if (twoHandIds.Count > 0) fullGrips.Add(GripMode.TwoHanded);
            if (totalOneHandCopies >= 2) fullGrips.Add(GripMode.DualWield);
            if (oneHandIds.Count > 0 && shieldIds.Count > 0) fullGrips.Add(GripMode.OneHandShield);

            if (fullGrips.Count > 0)
            {
                GripMode chosenGrip = fullGrips[(int)rng.NextUInt((uint)fullGrips.Count)];
                if (chosenGrip == GripMode.TwoHanded)
                {
                    EquipRandomFromIds(candidate, EquipmentSlots.MainHand, twoHandIds, catalog, preferAffixed, ref rng);
                }
                else if (chosenGrip == GripMode.DualWield)
                {
                    EquipRandomFromIds(candidate, EquipmentSlots.MainHand, oneHandIds, catalog, preferAffixed, ref rng);
                    EquipRandomFromIds(candidate, EquipmentSlots.OffHand, oneHandIds, catalog, preferAffixed, ref rng);
                }
                else
                {
                    EquipRandomFromIds(candidate, EquipmentSlots.MainHand, oneHandIds, catalog, preferAffixed, ref rng);
                    EquipRandomFromIds(candidate, EquipmentSlots.OffHand, shieldIds, catalog, preferAffixed, ref rng);
                }
            }
            else if (oneHandIds.Count > 0)
            {
                EquipRandomFromIds(candidate, EquipmentSlots.MainHand, oneHandIds, catalog, preferAffixed, ref rng);
            }
            else if (shieldIds.Count > 0)
            {
                EquipRandomFromIds(candidate, EquipmentSlots.OffHand, shieldIds, catalog, preferAffixed, ref rng);
            }

            foreach (string slot in ArmorAccessorySlots)
            {
                List<string> candidates = slotItems[slot];
                if (candidates.Count > 0)
                {
                    EquipRandomFromIds(candidate, slot, candidates, catalog, preferAffixed, ref rng);
                }
            }

            return true;
        }

        private static void EquipRandomFromIds(
            LobbySave candidate,
            string slot,
            List<string> candidateIds,
            CraftCatalog catalog,
            bool preferAffixed,
            ref Pcg32 rng)
        {
            var preferred = new List<string>(candidateIds.Count);
            var available = new List<string>(candidateIds.Count);
            for (int i = 0; i < candidateIds.Count; i++)
            {
                string id = candidateIds[i];
                if (candidate.CraftStock.Count(id) <= 0) continue;
                available.Add(id);
                if (preferAffixed && catalog.TryGetItem(id, out CraftItem item) && item.Equipment != null &&
                    (item.Equipment.CreatureEffectCount > 0 || item.Equipment.HasShieldType))
                {
                    preferred.Add(id);
                }
            }

            List<string> pool = preferred.Count > 0 ? preferred : available;
            if (pool.Count == 0) return;

            string chosenId = pool[(int)rng.NextUInt((uint)pool.Count)];
            int held = candidate.CraftStock.Count(chosenId);
            if (held <= 0) return;
            int copy = (int)rng.NextUInt((uint)held);
            candidate.Equipment.TryEquip(0, chosenId, slot, EquipmentRules.PlayerGrips, catalog, candidate.CraftStock, copy);
        }

        private static PlayerAutoLoadoutResult BuildResult(LobbySave save, ulong seed, bool applied, CraftCatalog catalog)
        {
            var partyIds = new List<int>(save.Party);
            var pairs = new List<PartnerPair>(save.Partners);

            int mainAffixes = 0;
            for (int i = 0; i < partyIds.Count; i++)
            {
                if (save.Get(partyIds[i]).HasAffix) mainAffixes++;
            }

            int partnerAffixes = 0;
            for (int i = 0; i < pairs.Count; i++)
            {
                if (save.Get(pairs[i].SubInstanceId).HasAffix) partnerAffixes++;
            }

            var playerGear = new List<EquippedItem>();
            EquipmentKind? mainKind = null;
            EquipmentKind? offKind = null;
            int equipEffects = 0;

            foreach (EquippedItem entry in save.Equipment.Snapshot())
            {
                if (entry.Owner != 0) continue;
                playerGear.Add(entry);
                if (!catalog.TryGetItem(entry.Item, out CraftItem item) || item.Equipment == null) continue;
                if (!item.Equipment.Fits(entry.Slot) || !item.Equipment.Allows(0)) continue;
                if (entry.Slot == EquipmentSlots.MainHand) mainKind = item.Equipment.Kind;
                else if (entry.Slot == EquipmentSlots.OffHand) offKind = item.Equipment.Kind;
                equipEffects += item.Equipment.CreatureEffectCount;
            }

            GripMode? activeGrip = null;
            GripMode[] required = EquipmentRules.RequiredGrips(mainKind, offKind);
            if (required != null && required.Length > 0)
            {
                activeGrip = required[0];
            }

            return new PlayerAutoLoadoutResult(
                applied,
                seed,
                partyIds.AsReadOnly(),
                pairs.AsReadOnly(),
                playerGear.AsReadOnly(),
                activeGrip,
                mainAffixes,
                partnerAffixes,
                equipEffects);
        }

        private static void Shuffle<T>(List<T> list, ref Pcg32 rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = (int)rng.NextUInt((uint)(i + 1));
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }
}
