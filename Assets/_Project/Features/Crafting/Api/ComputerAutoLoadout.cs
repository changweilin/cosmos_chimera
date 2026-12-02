using System;
using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.GameData;

namespace Cosmimera.Crafting
{
    /// <summary>Functional role of a computer unit's sub-partner slot (mirrors player vessels without referencing Creatures).</summary>
    public enum ComputerPartnerRole
    {
        /// <summary>Grants sub-partner signature move (Talisman Card equivalent).</summary>
        Move = 0,
        /// <summary>Grants sub-partner trait (Glass Bead equivalent).</summary>
        Trait = 1,
        /// <summary>First Magic Cube equivalent: unlocks Overload for Adult mains without extra stat grants.</summary>
        OverloadCube = 2,
        /// <summary>Second+ Magic Cube equivalent: grants species-derived mastery + 100% floor and top-3 resists.</summary>
        ElementCube = 3,
    }

    /// <summary>Strength-tier budget for a computer unit's auto-random loadout.</summary>
    /// <remarks>Pre: constructed by ComputerAutoLoadoutRules.ProfileFor. Post: immutable bounded counts/tiers. Side effects: none.</remarks>
    public readonly struct ComputerAutoLoadoutProfile
    {
        internal ComputerAutoLoadoutProfile(
            ComputerAiTier aiTier,
            PlanetSize size,
            bool isMythic,
            int partnerCount,
            int equipmentTier,
            int armorAccessorySlotBudget,
            int enchantTier,
            int weaponEnchantSlots,
            int armorEnchantSlots,
            int accessoryEnchantSlots,
            int mainAffixTier,
            int partnerAffixTier)
        {
            AiTier = aiTier;
            Size = size;
            IsMythic = isMythic;
            PartnerCount = partnerCount;
            EquipmentTier = equipmentTier;
            ArmorAccessorySlotBudget = armorAccessorySlotBudget;
            EnchantTier = enchantTier;
            WeaponEnchantSlots = weaponEnchantSlots;
            ArmorEnchantSlots = armorEnchantSlots;
            AccessoryEnchantSlots = accessoryEnchantSlots;
            MainAffixTier = mainAffixTier;
            PartnerAffixTier = partnerAffixTier;
        }

        /// <summary>Computer AI tier used to derive this profile.</summary>
        /// <remarks>Pre: none. Post: defined ComputerAiTier. Side effects: none.</remarks>
        public ComputerAiTier AiTier { get; }

        /// <summary>Planet size tier used to derive this profile.</summary>
        /// <remarks>Pre: none. Post: defined PlanetSize. Side effects: none.</remarks>
        public PlanetSize Size { get; }

        /// <summary>Whether mythic override was active.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool IsMythic { get; }

        /// <summary>Sub-partner count drawn from the planet pool (0..4).</summary>
        /// <remarks>Pre: none. Post: 0..4. Side effects: none.</remarks>
        public int PartnerCount { get; }

        /// <summary>Equipment star tier (0 = none, 1..3 = 1★..3★).</summary>
        /// <remarks>Pre: none. Post: 0..3. Side effects: none.</remarks>
        public int EquipmentTier { get; }

        /// <summary>Maximum non-hand equipment slots (Head/Upper/Hands/Lower/Accessory) equipped (0..5).</summary>
        /// <remarks>Pre: none. Post: 0..5. Side effects: none.</remarks>
        public int ArmorAccessorySlotBudget { get; }

        /// <summary>Equipment enchantment star tier (0 = none, 1..3 = 1★..3★).</summary>
        /// <remarks>Pre: none. Post: 0..3. Side effects: none.</remarks>
        public int EnchantTier { get; }

        /// <summary>Number of rolled weapon enchant affixes (0..4).</summary>
        /// <remarks>Pre: none. Post: 0..4. Side effects: none.</remarks>
        public int WeaponEnchantSlots { get; }

        /// <summary>Number of rolled armor/shield enchant affixes (0..10).</summary>
        /// <remarks>Pre: none. Post: 0..10. Side effects: none.</remarks>
        public int ArmorEnchantSlots { get; }

        /// <summary>Number of rolled accessory enchant slots (0..8).</summary>
        /// <remarks>Pre: none. Post: 0..8. Side effects: none.</remarks>
        public int AccessoryEnchantSlots { get; }

        /// <summary>Main creature innate affix tier (0 = none, 1..3 = 1★..3★).</summary>
        /// <remarks>Pre: none. Post: 0..3. Side effects: none.</remarks>
        public int MainAffixTier { get; }

        /// <summary>Sub-partner innate affix tier inherited at 25% (0 = none, 1..3 = 1★..3★).</summary>
        /// <remarks>Pre: none. Post: 0..3. Side effects: none.</remarks>
        public int PartnerAffixTier { get; }
    }

    /// <summary>One randomly selected sub-partner slot on a computer combatant.</summary>
    /// <remarks>Pre: species != null. Post: immutable. Side effects: none.</remarks>
    public readonly struct ComputerPartnerSlot
    {
        internal ComputerPartnerSlot(CreatureDef species, ComputerPartnerRole role, CreatureAffix affix)
        {
            Species = species;
            Role = role;
            Affix = affix;
        }

        /// <summary>Species definition from the planet pool.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public CreatureDef Species { get; }

        /// <summary>Functional role in the main unit's loadout.</summary>
        /// <remarks>Pre: none. Post: defined ComputerPartnerRole. Side effects: none.</remarks>
        public ComputerPartnerRole Role { get; }

        /// <summary>Optional innate affix rolled on this sub-partner (25% inherited), or null.</summary>
        /// <remarks>Pre: none. Post: null or validated CreatureAffix. Side effects: none.</remarks>
        public CreatureAffix Affix { get; }
    }

    /// <summary>One catalog equipment item assigned to a computer unit's slot.</summary>
    /// <remarks>Pre: valid slot and item id. Post: immutable. Side effects: none.</remarks>
    public readonly struct ComputerEquippedSlot
    {
        internal ComputerEquippedSlot(string slot, string itemId, EquipmentKind kind)
        {
            Slot = slot;
            ItemId = itemId;
            Kind = kind;
        }

        /// <summary>Equipment slot id (see <see cref="EquipmentSlots"/>).</summary>
        /// <remarks>Pre: none. Post: valid EquipmentSlots id. Side effects: none.</remarks>
        public string Slot { get; }

        /// <summary>Catalog equipment item id.</summary>
        /// <remarks>Pre: none. Post: non-empty id. Side effects: none.</remarks>
        public string ItemId { get; }

        /// <summary>Equipment kind of this item.</summary>
        /// <remarks>Pre: none. Post: defined EquipmentKind. Side effects: none.</remarks>
        public EquipmentKind Kind { get; }
    }

    /// <summary>
    /// Complete deterministic auto-random loadout (creature, sub-partners, 7-slot gear, enchantments, and innate affixes)
    /// for one computer-controlled unit.
    /// </summary>
    /// <remarks>Pre: built by ComputerAutoLoadoutRules.Build. Post: immutable collections within EffectBook limits. Side effects: none.</remarks>
    public sealed class ComputerAutoLoadout
    {
        internal ComputerAutoLoadout(
            ComputerAutoLoadoutProfile profile,
            CreatureDef main,
            IReadOnlyList<ComputerPartnerSlot> partners,
            IReadOnlyList<MoveDef> partnerMoves,
            IReadOnlyList<TraitDef> partnerTraits,
            bool unlocksOverload,
            GripMode? grip,
            in WeaponLoadout weapons,
            IReadOnlyList<ComputerEquippedSlot> equippedSlots,
            IReadOnlyList<string> equippedItemIds,
            IReadOnlyList<EffectSpec> equipmentEffects,
            IReadOnlyList<Element> masteryFloorElements,
            CreatureAffix mainAffix,
            int equipmentEnchantCount)
        {
            Profile = profile;
            Main = main;
            Partners = partners;
            PartnerMoves = partnerMoves;
            PartnerTraits = partnerTraits;
            UnlocksOverload = unlocksOverload;
            Grip = grip;
            Weapons = weapons;
            EquippedSlots = equippedSlots;
            EquippedItemIds = equippedItemIds;
            EquipmentEffects = equipmentEffects;
            MasteryFloorElements = masteryFloorElements;
            MainAffix = mainAffix;
            EquipmentEnchantCount = equipmentEnchantCount;
        }

        /// <summary>Tier budget profile used to build this loadout.</summary>
        /// <remarks>Pre: none. Post: constructed profile. Side effects: none.</remarks>
        public ComputerAutoLoadoutProfile Profile { get; }

        /// <summary>Main creature definition.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public CreatureDef Main { get; }

        /// <summary>Selected sub-partner slots with role and optional innate affix.</summary>
        /// <remarks>Pre: none. Post: non-null, Count &lt;= Profile.PartnerCount. Side effects: none.</remarks>
        public IReadOnlyList<ComputerPartnerSlot> Partners { get; }

        /// <summary>Sub-partner signature moves granted by <see cref="ComputerPartnerRole.Move"/> partners.</summary>
        /// <remarks>Pre: none. Post: non-null, no null entries. Side effects: none.</remarks>
        public IReadOnlyList<MoveDef> PartnerMoves { get; }

        /// <summary>Sub-partner traits granted by <see cref="ComputerPartnerRole.Trait"/> partners.</summary>
        /// <remarks>Pre: none. Post: non-null, no null entries. Side effects: none.</remarks>
        public IReadOnlyList<TraitDef> PartnerTraits { get; }

        /// <summary>True when a Magic Cube sub-partner unlocked Overload eligibility.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool UnlocksOverload { get; }

        /// <summary>Selected hand grip mode when armed, or null when unarmed.</summary>
        /// <remarks>Pre: none. Post: null iff unarmed. Side effects: none.</remarks>
        public GripMode? Grip { get; }

        /// <summary>Active weapons/shield configuration.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public WeaponLoadout Weapons { get; }

        /// <summary>Concrete catalog items assigned across the 7 equipment slots.</summary>
        /// <remarks>Pre: none. Post: non-null, unique slots. Side effects: none.</remarks>
        public IReadOnlyList<ComputerEquippedSlot> EquippedSlots { get; }

        /// <summary>Equipped catalog item ids eligible for defeat drop.</summary>
        /// <remarks>Pre: none. Post: non-null, empty when unarmed/unarmored or catalog absent. Side effects: none.</remarks>
        public IReadOnlyList<string> EquippedItemIds { get; }

        /// <summary>Combined equipment, enchant, magic-cube, and innate affix effects (capped at MaxEquipmentEffects).</summary>
        /// <remarks>Pre: none. Post: non-null, Count &lt;= EffectBook.MaxEquipmentEffects. Side effects: none.</remarks>
        public IReadOnlyList<EffectSpec> EquipmentEffects { get; }

        /// <summary>Elements granted a 100% mastery floor by accessory enchants, ElementCube partners, or main innate affix.</summary>
        /// <remarks>Pre: none. Post: non-null, distinct elements. Side effects: none.</remarks>
        public IReadOnlyList<Element> MasteryFloorElements { get; }

        /// <summary>Innate affix rolled on the main creature, or null.</summary>
        /// <remarks>Pre: none. Post: null iff Profile.MainAffixTier == 0. Side effects: none.</remarks>
        public CreatureAffix MainAffix { get; }

        /// <summary>Total number of rolled equipment enchant slots applied (weapon + armor + accessory).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int EquipmentEnchantCount { get; }
    }

    /// <summary>Auto-generated multi-member computer team drawn from a planet's creature pool.</summary>
    /// <remarks>Pre: built by ComputerAutoLoadoutRules.BuildTeam. Post: immutable non-empty member list. Side effects: none.</remarks>
    public sealed class ComputerTeamAutoLoadout
    {
        internal ComputerTeamAutoLoadout(ComputerAiTier aiTier, PlanetSize size, IReadOnlyList<ComputerAutoLoadout> members)
        {
            AiTier = aiTier;
            Size = size;
            Members = members;
        }

        /// <summary>AI strength tier applied to the team.</summary>
        /// <remarks>Pre: none. Post: defined ComputerAiTier. Side effects: none.</remarks>
        public ComputerAiTier AiTier { get; }

        /// <summary>Planet tier used for team scaling.</summary>
        /// <remarks>Pre: none. Post: defined PlanetSize. Side effects: none.</remarks>
        public PlanetSize Size { get; }

        /// <summary>Individual auto-random loadouts for each team member.</summary>
        /// <remarks>Pre: none. Post: non-null, non-empty. Side effects: none.</remarks>
        public IReadOnlyList<ComputerAutoLoadout> Members { get; }
    }

    /// <summary>
    /// Pure deterministic rules for the computer-side auto-random loadout system (creatures/partners from the planet
    /// pool, 7-slot equipment, enchantments, and innate affixes) scaled strictly across the 4 <see cref="ComputerAiTier"/>
    /// levels: Wild &lt; GeneralPlayer &lt; StoryPlayer &lt; BossMythic.
    /// </summary>
    /// <remarks>Pre: valid enums, non-null creature definitions and planet pool. Post: deterministic outputs. Side effects: none.</remarks>
    public static class ComputerAutoLoadoutRules
    {
        private static readonly string[] ArmorAccessorySlots =
        {
            EquipmentSlots.Head,
            EquipmentSlots.Upper,
            EquipmentSlots.Hands,
            EquipmentSlots.Lower,
            EquipmentSlots.Accessory,
        };

        /// <summary>Returns the strictly ascending strength-tier loadout budget for (<paramref name="tier"/>, <paramref name="size"/>).</summary>
        /// <remarks>
        /// Pre: tier and size are defined enums.
        /// Post: Wild always has zero gear/partners/affixes; non-Wild budgets never decrease across tiers or planet sizes;
        ///       isMythic on BossMythic uses the peak 3★ budget.
        /// Side effects: none.
        /// </remarks>
        public static ComputerAutoLoadoutProfile ProfileFor(ComputerAiTier tier, PlanetSize size, bool isMythic = false)
        {
            Contract.Requires(Enum.IsDefined(typeof(ComputerAiTier), tier), "tier must be a defined ComputerAiTier");
            Contract.Requires(Enum.IsDefined(typeof(PlanetSize), size), "size must be a defined PlanetSize");

            switch (tier)
            {
                case ComputerAiTier.Wild:
                    return new ComputerAutoLoadoutProfile(tier, size, isMythic, 0, 0, 0, 0, 0, 0, 0, 0, 0);

                case ComputerAiTier.GeneralPlayer:
                    return size switch
                    {
                        PlanetSize.Asteroid => new ComputerAutoLoadoutProfile(tier, size, isMythic, 0, 0, 0, 0, 0, 0, 0, 0, 0),
                        PlanetSize.Moon => new ComputerAutoLoadoutProfile(tier, size, isMythic, 1, 1, 3, 0, 0, 0, 0, 0, 0),
                        PlanetSize.Planet => new ComputerAutoLoadoutProfile(tier, size, isMythic, 2, 1, 4, 1, 1, 1, 1, 1, 0),
                        _ => new ComputerAutoLoadoutProfile(tier, size, isMythic, 3, 2, 5, 1, 2, 2, 2, 1, 0),
                    };

                case ComputerAiTier.StoryPlayer:
                    return size switch
                    {
                        PlanetSize.Asteroid => new ComputerAutoLoadoutProfile(tier, size, isMythic, 1, 1, 4, 0, 0, 0, 0, 1, 0),
                        PlanetSize.Moon => new ComputerAutoLoadoutProfile(tier, size, isMythic, 2, 1, 5, 1, 2, 2, 2, 1, 1),
                        PlanetSize.Planet => new ComputerAutoLoadoutProfile(tier, size, isMythic, 3, 2, 5, 2, 2, 3, 4, 2, 1),
                        _ => new ComputerAutoLoadoutProfile(tier, size, isMythic, 4, 3, 5, 2, 3, 4, 6, 2, 2),
                    };

                case ComputerAiTier.BossMythic:
                    if (isMythic)
                    {
                        return new ComputerAutoLoadoutProfile(tier, size, true, 4, 3, 5, 3, 4, 8, 8, 3, 3);
                    }
                    return size switch
                    {
                        PlanetSize.Asteroid => new ComputerAutoLoadoutProfile(tier, size, false, 1, 1, 5, 1, 2, 2, 2, 1, 1),
                        PlanetSize.Moon => new ComputerAutoLoadoutProfile(tier, size, false, 2, 2, 5, 2, 3, 4, 4, 1, 1),
                        PlanetSize.Planet => new ComputerAutoLoadoutProfile(tier, size, false, 3, 3, 5, 3, 4, 6, 6, 2, 2),
                        _ => new ComputerAutoLoadoutProfile(tier, size, false, 4, 3, 5, 3, 4, 8, 8, 3, 3),
                    };

                default:
                    throw new ArgumentOutOfRangeException(nameof(tier), tier, "undefined ComputerAiTier");
            }
        }

        /// <summary>
        /// Deterministically builds an auto-random loadout for <paramref name="main"/> using sub-partners from
        /// <paramref name="planetPool"/> and scaling equipment/affixes according to <paramref name="tier"/> and <paramref name="size"/>.
        /// </summary>
        /// <remarks>
        /// Pre: main != null; planetPool != null; tier and size are defined enums.
        /// Post: Partners drawn strictly from planetPool with stage &lt;= main.Stage, innate mastery &lt; 2x main innate resist,
        ///       and distinct ids from main; EquipmentEffects.Count &lt;= EffectBook.MaxEquipmentEffects; identical inputs yield identical output.
        /// Side effects: allocates result collections.
        /// </remarks>
        public static ComputerAutoLoadout Build(
            ulong seed,
            CreatureDef main,
            ComputerAiTier tier,
            PlanetSize size,
            IReadOnlyList<CreatureDef> planetPool,
            CraftCatalog catalog = null,
            Func<string, string, bool> areRelated = null,
            bool isMythic = false,
            GripTuning gripTuning = null)
        {
            Contract.Requires(main != null, "main creature is required");
            Contract.Requires(planetPool != null, "planetPool is required");
            Contract.Requires(Enum.IsDefined(typeof(ComputerAiTier), tier), "tier must be a defined ComputerAiTier");
            Contract.Requires(Enum.IsDefined(typeof(PlanetSize), size), "size must be a defined PlanetSize");

            bool effectiveMythic = isMythic || main.IsMythic;
            ComputerAutoLoadoutProfile profile = ProfileFor(tier, size, effectiveMythic);
            var rng = new Pcg32(seed, 0xA0761D6478BD642FUL);

            var partnerSlots = new List<ComputerPartnerSlot>(profile.PartnerCount);
            var partnerMoves = new List<MoveDef>(profile.PartnerCount);
            var partnerTraits = new List<TraitDef>(profile.PartnerCount);
            var equipEffects = new List<EffectSpec>(32);
            var floorElements = new List<Element>(8);
            bool unlocksOverload = false;

            if (profile.PartnerCount > 0)
            {
                List<CreatureDef> pickedSubs = SelectPartners(main, planetPool, profile.PartnerCount, areRelated, ref rng);
                bool canOverload = main.Stage == CreatureStage.Adult && pickedSubs.Count >= 2 &&
                    (tier >= ComputerAiTier.StoryPlayer || pickedSubs.Count >= 3);
                bool canElementCube = tier == ComputerAiTier.BossMythic && main.Stage == CreatureStage.Adult &&
                    pickedSubs.Count >= 4 && (size == PlanetSize.Supergiant || effectiveMythic);

                int overloadIndex = canOverload ? pickedSubs.Count - 1 : -1;
                int elementCubeIndex = canElementCube ? pickedSubs.Count - 2 : -1;
                int parity = (int)rng.NextUInt(2);

                for (int i = 0; i < pickedSubs.Count; i++)
                {
                    CreatureDef sub = pickedSubs[i];
                    ComputerPartnerRole role;
                    if (i == overloadIndex && sub.Mastery != null && sub.Mastery.Count > 0)
                    {
                        role = ComputerPartnerRole.OverloadCube;
                        unlocksOverload = true;
                    }
                    else if (i == elementCubeIndex && sub.Mastery != null && sub.Mastery.Count > 0)
                    {
                        role = ComputerPartnerRole.ElementCube;
                        Element strongest = PrimaryElement(sub);
                        var resists = new int[10];
                        for (int e = 0; e < 10; e++) resists[e] = sub.GetResist((Element)e);
                        IReadOnlyList<EffectSpec> cubeEffects = CraftingExpansionRules.CubePartnerEffects(strongest, resists);
                        AppendEffectsCapped(equipEffects, cubeEffects);
                        AddDistinctElement(floorElements, strongest);
                    }
                    else if (((i + parity) & 1) == 0 && sub.SignatureMove != null)
                    {
                        role = ComputerPartnerRole.Move;
                        partnerMoves.Add(sub.SignatureMove);
                    }
                    else if (sub.Trait != null)
                    {
                        role = ComputerPartnerRole.Trait;
                        partnerTraits.Add(sub.Trait);
                    }
                    else if (sub.SignatureMove != null)
                    {
                        role = ComputerPartnerRole.Move;
                        partnerMoves.Add(sub.SignatureMove);
                    }
                    else
                    {
                        role = ComputerPartnerRole.Trait;
                    }

                    CreatureAffix subAffix = null;
                    if (profile.PartnerAffixTier >= 1)
                    {
                        ulong subSeed = seed ^ ((ulong)(i + 1) * 0x9E3779B97F4A7C15UL) ^ 0x517CC1B727220A95UL;
                        subAffix = CreatureAffixRules.RollForSpecies(sub, profile.PartnerAffixTier, subSeed);
                        CreatureAffixRules.CollectPartnerEffects(subAffix, equipEffects);
                    }

                    partnerSlots.Add(new ComputerPartnerSlot(sub, role, subAffix));
                }
            }

            GripMode? chosenGrip = null;
            WeaponLoadout weapons = default;
            var equippedSlots = new List<ComputerEquippedSlot>(7);
            var equippedItemIds = new List<string>(7);
            int totalEnchants = 0;

            if (profile.EquipmentTier >= 1)
            {
                int twoHandBonus = gripTuning?.TwoHandedDamagePercent ?? 35;
                int dualSpeedBonus = gripTuning?.DualWieldSpeedPercent ?? 25;
                Element mainEl = PrimaryElement(main);
                WeaponRange preferredRange = main.SignatureMove != null && main.SignatureMove.RangeClass != RangeClass.Melee
                    ? WeaponRange.Ranged
                    : WeaponRange.Melee;
                WeaponPolarity preferredPolarity = main.SignatureMove != null && main.SignatureMove.Polarity == Polarity.Yin
                    ? WeaponPolarity.Yin
                    : WeaponPolarity.Yang;

                if (catalog != null)
                {
                    BuildCatalogEquipment(
                        catalog,
                        profile,
                        mainEl,
                        preferredRange,
                        preferredPolarity,
                        twoHandBonus,
                        dualSpeedBonus,
                        ref rng,
                        out chosenGrip,
                        out weapons,
                        equippedSlots,
                        equippedItemIds,
                        equipEffects);
                }
                else
                {
                    BuildSyntheticEquipment(
                        profile,
                        mainEl,
                        preferredRange,
                        preferredPolarity,
                        twoHandBonus,
                        dualSpeedBonus,
                        ref rng,
                        out chosenGrip,
                        out weapons);
                }

                // Base tier defense and mobility scaling so higher AI/planet tiers reliably separate from unequipped Wilds.
                if (equipEffects.Count < EffectBook.MaxEquipmentEffects)
                {
                    equipEffects.Add(new EffectSpec(EffectType.ResistMod, false, mainEl, profile.EquipmentTier * 5, 0, 1));
                }
                if (equipEffects.Count < EffectBook.MaxEquipmentEffects)
                {
                    equipEffects.Add(new EffectSpec(EffectType.MoveSpeedModPercent, false, default, profile.EquipmentTier * 5, 0, 1));
                }

                if (profile.EnchantTier >= 1)
                {
                    var enchantTier = (CraftMaterialTier)profile.EnchantTier;
                    bool isTwoHanded = chosenGrip == GripMode.TwoHanded;
                    for (int ws = 0; ws < profile.WeaponEnchantSlots && equipEffects.Count < EffectBook.MaxEquipmentEffects; ws++)
                    {
                        equipEffects.Add(CraftingExpansionRules.RollWeaponEnchant(
                            seed ^ 0x1111UL,
                            enchantTier,
                            mainEl,
                            isTwoHanded,
                            ws % CraftingExpansionRules.WeaponEnchantSlotCount));
                        totalEnchants++;
                    }

                    for (int a = 0; a < profile.ArmorEnchantSlots && equipEffects.Count < EffectBook.MaxEquipmentEffects; a++)
                    {
                        ulong armorSeed = seed ^ 0x2222UL ^ ((ulong)(a / CraftingExpansionRules.ArmorEnchantSlotCount) * 0xBF58476D1CE4E5B9UL);
                        equipEffects.Add(CraftingExpansionRules.RollArmorEnchant(
                            armorSeed,
                            enchantTier,
                            a % CraftingExpansionRules.ArmorEnchantSlotCount));
                        totalEnchants++;
                    }

                    for (int acc = 0; acc < profile.AccessoryEnchantSlots; acc++)
                    {
                        int accSlot = acc % CraftingExpansionRules.AccessoryEnchantSlotCount;
                        AccessoryEnchantResult res = CraftingExpansionRules.RollAccessoryEnchant(
                            seed ^ (0x3333UL + (ulong)acc * 0x11UL),
                            accSlot,
                            mainEl,
                            enchantTier,
                            forceElemental: (acc & 1) == 0);
                        AppendEffectsCapped(equipEffects, res.Effects);
                        if (res.ElementFloor100.HasValue)
                        {
                            AddDistinctElement(floorElements, res.ElementFloor100.Value);
                        }
                        totalEnchants++;
                    }
                }
            }

            CreatureAffix mainAffix = null;
            if (profile.MainAffixTier >= 1)
            {
                mainAffix = CreatureAffixRules.RollForSpecies(main, profile.MainAffixTier, seed ^ 0x4444UL);
                CreatureAffixRules.CollectMainEffects(mainAffix, equipEffects, floorElements);
            }

            return new ComputerAutoLoadout(
                profile,
                main,
                partnerSlots.AsReadOnly(),
                partnerMoves.AsReadOnly(),
                partnerTraits.AsReadOnly(),
                unlocksOverload,
                chosenGrip,
                weapons,
                equippedSlots.AsReadOnly(),
                equippedItemIds.AsReadOnly(),
                equipEffects.AsReadOnly(),
                floorElements.AsReadOnly(),
                mainAffix,
                totalEnchants);
        }

        /// <summary>
        /// Builds a complete computer team (<paramref name="teamSize"/> members) drawn from <paramref name="planetPool"/>,
        /// giving each member its own auto-random sub-partners, equipment, enchantments, and innate affixes.
        /// </summary>
        /// <remarks>
        /// Pre: 1 &lt;= teamSize &lt;= 6; planetPool != null &amp;&amp; planetPool.Count &gt; 0; tier, size, maxStage defined.
        /// Post: Members.Count == teamSize; every member's Main and Partners come from planetPool (or fixedMains when supplied).
        /// Side effects: allocates result collections.
        /// </remarks>
        public static ComputerTeamAutoLoadout BuildTeam(
            ulong seed,
            ComputerAiTier tier,
            PlanetSize size,
            int teamSize,
            IReadOnlyList<CreatureDef> planetPool,
            CraftCatalog catalog = null,
            Func<string, string, bool> areRelated = null,
            IReadOnlyList<CreatureDef> fixedMains = null,
            IReadOnlyCollection<Element> preferredElements = null,
            CreatureStage maxStage = CreatureStage.Overload,
            GripTuning gripTuning = null)
        {
            Contract.Requires(teamSize >= 1 && teamSize <= 6, "teamSize must be 1..6");
            Contract.Requires(planetPool != null && planetPool.Count > 0, "planetPool must be non-empty");
            Contract.Requires(Enum.IsDefined(typeof(ComputerAiTier), tier), "tier must be a defined ComputerAiTier");
            Contract.Requires(Enum.IsDefined(typeof(PlanetSize), size), "size must be a defined PlanetSize");
            Contract.Requires(Enum.IsDefined(typeof(CreatureStage), maxStage), "maxStage must be a defined CreatureStage");

            var rng = new Pcg32(seed, 0xD1B54A32D192ED03UL);
            var mains = new List<CreatureDef>(teamSize);
            var usedMainIds = new HashSet<string>(StringComparer.Ordinal);

            if (fixedMains != null)
            {
                for (int i = 0; i < fixedMains.Count && mains.Count < teamSize; i++)
                {
                    if (fixedMains[i] != null)
                    {
                        mains.Add(fixedMains[i]);
                        usedMainIds.Add(fixedMains[i].Id);
                    }
                }
            }

            if (mains.Count < teamSize)
            {
                var preferredBucket = new List<CreatureDef>();
                var stageBucket = new List<CreatureDef>();
                var allBucket = new List<CreatureDef>();
                var seen = new HashSet<string>(StringComparer.Ordinal);

                for (int i = 0; i < planetPool.Count; i++)
                {
                    CreatureDef c = planetPool[i];
                    if (c == null || !seen.Add(c.Id)) continue;
                    allBucket.Add(c);
                    if (c.Stage <= maxStage)
                    {
                        if (preferredElements != null && preferredElements.Count > 0 && HasAnyElement(c, preferredElements))
                        {
                            preferredBucket.Add(c);
                        }
                        else
                        {
                            stageBucket.Add(c);
                        }
                    }
                }

                PickDistinctMains(preferredBucket, teamSize, mains, usedMainIds, ref rng);
                PickDistinctMains(stageBucket, teamSize, mains, usedMainIds, ref rng);
                PickDistinctMains(allBucket, teamSize, mains, usedMainIds, ref rng);

                // Allow repeats only when the planet pool has fewer unique species than teamSize.
                if (mains.Count < teamSize && allBucket.Count > 0)
                {
                    allBucket.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
                    while (mains.Count < teamSize)
                    {
                        mains.Add(allBucket[(int)rng.NextUInt((uint)allBucket.Count)]);
                    }
                }
            }

            var subPool = new List<CreatureDef>(planetPool.Count);
            for (int i = 0; i < planetPool.Count; i++)
            {
                CreatureDef c = planetPool[i];
                if (c != null && !usedMainIds.Contains(c.Id))
                {
                    subPool.Add(c);
                }
            }
            IReadOnlyList<CreatureDef> partnerSource = subPool.Count > 0 ? subPool : planetPool;

            var members = new List<ComputerAutoLoadout>(mains.Count);
            for (int i = 0; i < mains.Count; i++)
            {
                ulong memberSeed = seed ^ ((ulong)(i + 1) * 0x9E3779B97F4A7C15UL);
                members.Add(Build(memberSeed, mains[i], tier, size, partnerSource, catalog, areRelated,
                    mains[i].IsMythic, gripTuning));
            }

            return new ComputerTeamAutoLoadout(tier, size, members.AsReadOnly());
        }

        private static void PickDistinctMains(
            List<CreatureDef> bucket,
            int targetCount,
            List<CreatureDef> mains,
            HashSet<string> usedMainIds,
            ref Pcg32 rng)
        {
            if (bucket.Count == 0 || mains.Count >= targetCount) return;
            bucket.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            while (bucket.Count > 0 && mains.Count < targetCount)
            {
                int idx = (int)rng.NextUInt((uint)bucket.Count);
                CreatureDef pick = bucket[idx];
                bucket.RemoveAt(idx);
                if (usedMainIds.Add(pick.Id))
                {
                    mains.Add(pick);
                }
            }
        }

        private static bool HasAnyElement(CreatureDef def, IReadOnlyCollection<Element> preferred)
        {
            if (def.Mastery == null) return false;
            for (int i = 0; i < def.Mastery.Count; i++)
            {
                if (def.Mastery[i].Value <= 0) continue;
                foreach (Element el in preferred)
                {
                    if (def.Mastery[i].Element == el) return true;
                }
            }
            return false;
        }

        internal static bool MeetsElementResistRule(CreatureDef main, CreatureDef sub)
        {
            // REQ: docs/design/creatures.md#隊伍規則 — sub innate mastery < 2x main innate resist for all 10 elements.
            IReadOnlyList<ElementValue> subMastery = sub.Mastery;
            for (int e = (int)Element.Metal; e <= (int)Element.Shadow; e++)
            {
                var el = (Element)e;
                int mastery = 0;
                if (subMastery != null)
                {
                    for (int i = 0; i < subMastery.Count; i++)
                    {
                        if (subMastery[i].Element == el)
                        {
                            mastery = subMastery[i].Value;
                            break;
                        }
                    }
                }

                if ((long)mastery >= (long)main.GetResist(el) * 2L)
                {
                    return false;
                }
            }

            return true;
        }

        private static List<CreatureDef> SelectPartners(
            CreatureDef main,
            IReadOnlyList<CreatureDef> pool,
            int targetCount,
            Func<string, string, bool> areRelated,
            ref Pcg32 rng)
        {
            var related = new List<CreatureDef>();
            var sameElement = new List<CreatureDef>();
            var fallback = new List<CreatureDef>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            Element mainEl = PrimaryElement(main);

            for (int i = 0; i < pool.Count; i++)
            {
                CreatureDef c = pool[i];
                if (c == null || c.Id == main.Id || c.Stage > main.Stage || !MeetsElementResistRule(main, c) || !seen.Add(c.Id)) continue;
                if (areRelated != null && areRelated(main.Id, c.Id)) related.Add(c);
                else if (PrimaryElement(c) == mainEl) sameElement.Add(c);
                else fallback.Add(c);
            }

            var selected = new List<CreatureDef>(targetCount);
            PickFromBucket(related, targetCount, selected, ref rng);
            PickFromBucket(sameElement, targetCount, selected, ref rng);
            PickFromBucket(fallback, targetCount, selected, ref rng);
            return selected;
        }

        private static void PickFromBucket(List<CreatureDef> bucket, int targetCount, List<CreatureDef> selected, ref Pcg32 rng)
        {
            if (bucket.Count == 0 || selected.Count >= targetCount) return;
            bucket.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            while (bucket.Count > 0 && selected.Count < targetCount)
            {
                int idx = (int)rng.NextUInt((uint)bucket.Count);
                selected.Add(bucket[idx]);
                bucket.RemoveAt(idx);
            }
        }

        private static void BuildCatalogEquipment(
            CraftCatalog catalog,
            in ComputerAutoLoadoutProfile profile,
            Element mainEl,
            WeaponRange preferredRange,
            WeaponPolarity preferredPolarity,
            int twoHandBonus,
            int dualSpeedBonus,
            ref Pcg32 rng,
            out GripMode? chosenGrip,
            out WeaponLoadout weapons,
            List<ComputerEquippedSlot> equippedSlots,
            List<string> equippedItemIds,
            List<EffectSpec> equipEffects)
        {
            var oneHanded = new List<CraftItem>();
            var twoHanded = new List<CraftItem>();
            var shields = new List<CraftItem>();
            var bySlot = new Dictionary<string, List<CraftItem>>(StringComparer.Ordinal);
            foreach (string slot in ArmorAccessorySlots) bySlot[slot] = new List<CraftItem>();

            foreach (CraftItem item in catalog.Items)
            {
                if (item.Equipment == null) continue;
                switch (item.Equipment.Kind)
                {
                    case EquipmentKind.OneHanded: oneHanded.Add(item); break;
                    case EquipmentKind.TwoHanded: twoHanded.Add(item); break;
                    case EquipmentKind.Shield: shields.Add(item); break;
                    case EquipmentKind.Head: bySlot[EquipmentSlots.Head].Add(item); break;
                    case EquipmentKind.Upper: bySlot[EquipmentSlots.Upper].Add(item); break;
                    case EquipmentKind.Hands: bySlot[EquipmentSlots.Hands].Add(item); break;
                    case EquipmentKind.Lower: bySlot[EquipmentSlots.Lower].Add(item); break;
                    case EquipmentKind.Accessory: bySlot[EquipmentSlots.Accessory].Add(item); break;
                }
            }

            oneHanded.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            twoHanded.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            shields.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            foreach (string slot in ArmorAccessorySlots)
            {
                bySlot[slot].Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            }

            var availableGrips = new List<GripMode>(3);
            if (twoHanded.Count > 0) availableGrips.Add(GripMode.TwoHanded);
            if (oneHanded.Count > 0) availableGrips.Add(GripMode.DualWield);
            if (oneHanded.Count > 0 && shields.Count > 0) availableGrips.Add(GripMode.OneHandShield);

            chosenGrip = null;
            weapons = default;

            if (availableGrips.Count > 0)
            {
                GripMode grip = availableGrips[(int)rng.NextUInt((uint)availableGrips.Count)];
                chosenGrip = grip;
                if (grip == GripMode.TwoHanded)
                {
                    CraftItem w2 = PickPreferredWeapon(twoHanded, preferredRange, ref rng);
                    equippedSlots.Add(new ComputerEquippedSlot(EquipmentSlots.MainHand, w2.Id, w2.Equipment.Kind));
                    equippedItemIds.Add(w2.Id);
                    AppendEffectsCapped(equipEffects, w2.Equipment.CreatureEffects);
                    WeaponProfile wp = ScaleWeaponProfile(w2.Equipment.Weapon, profile.EquipmentTier, mainEl, preferredPolarity);
                    weapons = new WeaponLoadout(1, wp, default, twoHandBonus, 0, false, false, ShieldTrait.None);
                }
                else if (grip == GripMode.DualWield)
                {
                    CraftItem wMain = PickPreferredWeapon(oneHanded, preferredRange, ref rng);
                    CraftItem wOff = PickPreferredWeapon(oneHanded, preferredRange, ref rng);
                    equippedSlots.Add(new ComputerEquippedSlot(EquipmentSlots.MainHand, wMain.Id, wMain.Equipment.Kind));
                    equippedSlots.Add(new ComputerEquippedSlot(EquipmentSlots.OffHand, wOff.Id, wOff.Equipment.Kind));
                    equippedItemIds.Add(wMain.Id);
                    equippedItemIds.Add(wOff.Id);
                    AppendEffectsCapped(equipEffects, wMain.Equipment.CreatureEffects);
                    AppendEffectsCapped(equipEffects, wOff.Equipment.CreatureEffects);
                    WeaponProfile p1 = ScaleWeaponProfile(wMain.Equipment.Weapon, profile.EquipmentTier, mainEl, preferredPolarity);
                    WeaponProfile p2 = ScaleWeaponProfile(wOff.Equipment.Weapon, profile.EquipmentTier, mainEl, preferredPolarity);
                    weapons = new WeaponLoadout(2, p1, p2, 0, dualSpeedBonus, false, false, ShieldTrait.None);
                }
                else
                {
                    CraftItem wMain = PickPreferredWeapon(oneHanded, preferredRange, ref rng);
                    CraftItem sh = shields[(int)rng.NextUInt((uint)shields.Count)];
                    equippedSlots.Add(new ComputerEquippedSlot(EquipmentSlots.MainHand, wMain.Id, wMain.Equipment.Kind));
                    equippedSlots.Add(new ComputerEquippedSlot(EquipmentSlots.OffHand, sh.Id, sh.Equipment.Kind));
                    equippedItemIds.Add(wMain.Id);
                    equippedItemIds.Add(sh.Id);
                    AppendEffectsCapped(equipEffects, wMain.Equipment.CreatureEffects);
                    AppendEffectsCapped(equipEffects, sh.Equipment.CreatureEffects);
                    WeaponProfile p1 = ScaleWeaponProfile(wMain.Equipment.Weapon, profile.EquipmentTier, mainEl, preferredPolarity);
                    ShieldTrait sTrait = sh.Equipment.HasShieldType
                        ? CraftingExpansionRules.ShieldTraitFor(sh.Equipment.ShieldType)
                        : ShieldTrait.None;
                    bool guardAttack = CraftingExpansionRules.SupportsGuardAttack(true, wMain.Equipment, sh.Equipment);
                    weapons = new WeaponLoadout(1, p1, default, 0, 0, true, guardAttack, sTrait);
                }
            }
            else if (shields.Count > 0)
            {
                chosenGrip = GripMode.OneHandShield;
                CraftItem sh = shields[(int)rng.NextUInt((uint)shields.Count)];
                equippedSlots.Add(new ComputerEquippedSlot(EquipmentSlots.OffHand, sh.Id, sh.Equipment.Kind));
                equippedItemIds.Add(sh.Id);
                AppendEffectsCapped(equipEffects, sh.Equipment.CreatureEffects);
                ShieldTrait sTrait = sh.Equipment.HasShieldType
                    ? CraftingExpansionRules.ShieldTraitFor(sh.Equipment.ShieldType)
                    : ShieldTrait.None;
                weapons = new WeaponLoadout(0, default, default, 0, 0, true, false, sTrait);
            }
            else
            {
                BuildSyntheticEquipment(profile, mainEl, preferredRange, preferredPolarity, twoHandBonus, dualSpeedBonus,
                    ref rng, out chosenGrip, out weapons);
            }

            if (profile.ArmorAccessorySlotBudget > 0)
            {
                var slotOrder = new List<string>(ArmorAccessorySlots);
                Shuffle(slotOrder, ref rng);
                int equippedCount = 0;
                for (int i = 0; i < slotOrder.Count && equippedCount < profile.ArmorAccessorySlotBudget; i++)
                {
                    string slot = slotOrder[i];
                    List<CraftItem> candidates = bySlot[slot];
                    if (candidates.Count == 0) continue;
                    CraftItem pick = candidates[(int)rng.NextUInt((uint)candidates.Count)];
                    equippedSlots.Add(new ComputerEquippedSlot(slot, pick.Id, pick.Equipment.Kind));
                    equippedItemIds.Add(pick.Id);
                    AppendEffectsCapped(equipEffects, pick.Equipment.CreatureEffects);
                    equippedCount++;
                }
            }
        }

        private static void BuildSyntheticEquipment(
            in ComputerAutoLoadoutProfile profile,
            Element mainEl,
            WeaponRange preferredRange,
            WeaponPolarity preferredPolarity,
            int twoHandBonus,
            int dualSpeedBonus,
            ref Pcg32 rng,
            out GripMode? chosenGrip,
            out WeaponLoadout weapons)
        {
            var grip = (GripMode)rng.NextUInt(3);
            chosenGrip = grip;
            int powerPermille = profile.EquipmentTier == 1 ? 1000 : profile.EquipmentTier == 2 ? 1150 : 1300;
            int speedPermille = profile.EquipmentTier == 1 ? 1000 : profile.EquipmentTier == 2 ? 1050 : 1100;
            int mastery = profile.EquipmentTier * 15;
            WeaponPolarity pol = profile.EquipmentTier < 3 ? WeaponPolarity.Balanced : preferredPolarity;

            if (grip == GripMode.TwoHanded)
            {
                WeaponAnimGroup anim = preferredRange == WeaponRange.Ranged ? WeaponAnimGroup.BowShieldOffhand : WeaponAnimGroup.Sword2H;
                var wp = new WeaponProfile(mainEl, mastery, powerPermille, speedPermille, preferredRange, pol, default, anim);
                weapons = new WeaponLoadout(1, wp, default, twoHandBonus, 0, false);
            }
            else if (grip == GripMode.DualWield)
            {
                WeaponAnimGroup anim = preferredRange == WeaponRange.Ranged ? WeaponAnimGroup.DaggerWand1H : WeaponAnimGroup.Sword1H;
                var p1 = new WeaponProfile(mainEl, mastery, powerPermille, speedPermille, preferredRange, pol, default, anim);
                var p2 = new WeaponProfile(mainEl, mastery, powerPermille, speedPermille, preferredRange, pol, default, anim);
                weapons = new WeaponLoadout(2, p1, p2, 0, dualSpeedBonus, false);
            }
            else
            {
                WeaponAnimGroup anim = preferredRange == WeaponRange.Ranged ? WeaponAnimGroup.DaggerWand1H : WeaponAnimGroup.Sword1H;
                var wp = new WeaponProfile(mainEl, mastery, powerPermille, speedPermille, preferredRange, pol, default, anim);
                weapons = new WeaponLoadout(1, wp, default, 0, 0, true);
            }
        }

        private static CraftItem PickPreferredWeapon(List<CraftItem> weapons, WeaponRange preferredRange, ref Pcg32 rng)
        {
            var matched = new List<CraftItem>(weapons.Count);
            for (int i = 0; i < weapons.Count; i++)
            {
                if (weapons[i].Equipment.Weapon.Range == preferredRange)
                {
                    matched.Add(weapons[i]);
                }
            }
            List<CraftItem> pool = matched.Count > 0 ? matched : weapons;
            return pool[(int)rng.NextUInt((uint)pool.Count)];
        }

        private static WeaponProfile ScaleWeaponProfile(
            in WeaponProfile raw,
            int equipTier,
            Element mainEl,
            WeaponPolarity preferredPolarity)
        {
            int powerScale = equipTier == 1 ? 100 : equipTier == 2 ? 110 : 120;
            int speedScale = equipTier == 1 ? 100 : equipTier == 2 ? 105 : 110;
            int scaledPower = (int)Math.Min(DamageModel.MaxWeaponPermille, ((long)raw.PowerPermille * powerScale + 50) / 100);
            int scaledSpeed = (int)Math.Min(10000L, Math.Max(100L, ((long)raw.SpeedPermille * speedScale + 50) / 100));
            int mastery = Math.Max(raw.ElementMastery, equipTier * 15);
            WeaponPolarity pol = equipTier < 3 ? WeaponPolarity.Balanced : preferredPolarity;
            return new WeaponProfile(mainEl, mastery, scaledPower, scaledSpeed, raw.Range, pol, raw.Affixes, raw.AnimGroup, raw.Trait);
        }

        private static void Shuffle<T>(List<T> list, ref Pcg32 rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = (int)rng.NextUInt((uint)(i + 1));
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        private static void AppendEffectsCapped(List<EffectSpec> target, IReadOnlyList<EffectSpec> source)
        {
            if (source == null) return;
            for (int i = 0; i < source.Count && target.Count < EffectBook.MaxEquipmentEffects; i++)
            {
                target.Add(source[i]);
            }
        }

        private static void AddDistinctElement(List<Element> target, Element element)
        {
            if (!target.Contains(element))
            {
                target.Add(element);
            }
        }

        private static Element PrimaryElement(CreatureDef def)
        {
            if (def.Mastery == null || def.Mastery.Count == 0) return Element.Metal;
            ElementValue best = def.Mastery[0];
            for (int i = 1; i < def.Mastery.Count; i++)
            {
                if (def.Mastery[i].Value > best.Value) best = def.Mastery[i];
            }
            return best.Element;
        }
    }
}
