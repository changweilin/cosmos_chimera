using System;
using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.GameData;

namespace Cosmimera.Crafting
{
    /// <summary>Material tiers for D0-U4 (1★/2★/3★; docs/design/crafting.md#製造擴充).</summary>
    public enum CraftMaterialTier
    {
        Tier1 = 1,
        Tier2 = 2,
        Tier3 = 3,
    }

    /// <summary>Eight crafting life-skill categories (docs/design/crafting.md#製造擴充).</summary>
    public enum CraftSkillCategory
    {
        Smelt = 0,
        Weave = 1,
        Tailor = 2,
        Smith = 3,
        Carpentry = 4,
        Jewelcraft = 5,
        Dye = 6,
        Enchant = 7,
    }

    /// <summary>Twenty-five weapon types across melee/ranged and one-handed/two-handed (docs/design/crafting.md#武器數值模型).</summary>
    public enum WeaponType
    {
        // Melee 1H
        DaggerClaw = 0,
        SwordScimitar = 1,
        HandAxe = 2,
        Mace = 3,
        // Melee 2H
        TwinbladeStaff = 4,
        SpearHalberd = 5,
        Greatsword = 6,
        GreataxeHammer = 7,
        // Ranged 1H
        ThrowingBlade = 8,
        HandCrossbow = 9,
        WandPistol = 10,
        Javelin = 11,
        // Ranged 2H
        RepeatingCrossbow = 12,
        Longbow = 13,
        Staff = 14,
        HeavyCrossbowCannon = 15,
        // Melee 1H (added)
        FistKatar = 16,
        // REQ: crafting.md#武器數值模型 — added types reuse an existing row's multipliers and animation group.
        Flail = 17,
        SickleChain = 18,
        Scythe = 19,
        BoomerangChakram = 20,
        Sling = 21,
        Blowgun = 22,
        HarpoonGun = 23,
        WarBanner = 24,
    }

    /// <summary>Special shields that carry their own block mechanic or look (crafting.md#製造擴充, Q-A41).</summary>
    public enum ShieldType
    {
        Spiked = 0,
        Mirror = 1,
        Pavise = 2,
        // A book held in the shield slot: blocks exactly like an ordinary shield.
        Grimoire = 3,
    }

    /// <summary>Cosmetic armor variants within the same tier and slot (docs/design/crafting.md#製造擴充).</summary>
    public enum ArmorVariant
    {
        RoundShield = 0,
        KiteShield = 1,
        TowerShield = 2,
        WoodenRoundShield = 3,
        RuneShield = 4,
        RectangularWoodShield = 5,
        Chestplate = 6,
        ScaleMail = 7,
        Jacket = 8,
        Robe = 9,
        Greaves = 10,
        PlateSkirt = 11,
        Trousers = 12,
        BattleSkirt = 13,
        MetalHelm = 14,
        ClothHood = 15,
        Gauntlets = 16,
        ClothGloves = 17,
        SpikedShield = 18,
        MirrorShield = 19,
        Pavise = 20,
        Grimoire = 21,
    }

    /// <summary>Quality grade inherited from primary crafting material.</summary>
    public enum ItemQuality
    {
        Common = 0,
        Fine = 1,
        Masterwork = 2,
        Mythic = 3,
    }

    /// <summary>Weapon type base multipliers from docs/design/crafting.md#武器數值模型.</summary>
    /// <remarks>Pre: constructed by CraftingExpansionRules. Post: immutable. Side effects: none.</remarks>
    public readonly struct WeaponTypeSpec
    {
        /// <summary>Initializes a <see cref="WeaponTypeSpec"/> instance.</summary>
        /// <remarks>Pre: arguments satisfy type invariants. Post: returns an immutable value populated with the supplied arguments. Side effects: none.</remarks>
        public WeaponTypeSpec(WeaponRange range, bool isTwoHanded, int powerPermille, int speedPermille)
        {
            Range = range;
            IsTwoHanded = isTwoHanded;
            PowerPermille = powerPermille;
            SpeedPermille = speedPermille;
        }

        public WeaponRange Range { get; }
        public bool IsTwoHanded { get; }
        public int PowerPermille { get; }
        public int SpeedPermille { get; }
    }

    /// <summary>Six-stat flat bonus granted by 1★/2★/3★ crafted equipment.</summary>
    /// <remarks>Pre: all values nonnegative. Post: immutable. Side effects: none.</remarks>
    public readonly struct SixStatBonus
    {
        /// <summary>Initializes a <see cref="SixStatBonus"/> instance.</summary>
        /// <remarks>Pre: all stat bonus values are nonnegative. Post: returns an immutable value with the supplied bonuses. Side effects: none.</remarks>
        public SixStatBonus(int hp, int speed, int yangAtk, int yinAtk, int yangDef, int yinDef)
        {
            Contract.Requires(hp >= 0 && speed >= 0 && yangAtk >= 0 && yinAtk >= 0 && yangDef >= 0 && yinDef >= 0,
                "equipment six-stat bonuses must be nonnegative");
            Hp = hp;
            Speed = speed;
            YangAtk = yangAtk;
            YinAtk = yinAtk;
            YangDef = yangDef;
            YinDef = yinDef;
        }

        public int Hp { get; }
        public int Speed { get; }
        public int YangAtk { get; }
        public int YinAtk { get; }
        public int YangDef { get; }
        public int YinDef { get; }

        public int Total => Hp + Speed + YangAtk + YinAtk + YangDef + YinDef;
    }

    /// <summary>Reproducible affix rolled from item quality or enchanting.</summary>
    /// <remarks>Pre: constructed with valid parameters per constructor contract. Post: represents a valid value; immutable after construction where readonly. Side effects: none.</remarks>
    public readonly struct CraftAffix
    {
        /// <summary>Initializes a <see cref="CraftAffix"/> instance.</summary>
        /// <remarks>Pre: arguments satisfy type invariants. Post: returns an immutable value populated with the supplied arguments. Side effects: none.</remarks>
        public CraftAffix(string statId, int bonusPercent)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(statId), "statId required");
            StatId = statId;
            BonusPercent = bonusPercent;
        }

        public string StatId { get; }
        public int BonusPercent { get; }
    }

    /// <summary>Result of rolling one accessory enchant slot (1 elemental + 100% floor, or 3 distinct resistances).</summary>
    /// <remarks>Pre: constructed by CraftingExpansionRules. Post: immutable. Side effects: none.</remarks>
    public readonly struct AccessoryEnchantResult
    {
        internal AccessoryEnchantResult(bool isElemental, Element? elementFloor100, EffectSpec[] effects)
        {
            IsElemental = isElemental;
            ElementFloor100 = elementFloor100;
            Effects = Array.AsReadOnly(effects);
        }

        public bool IsElemental { get; }
        public Element? ElementFloor100 { get; }
        public IReadOnlyList<EffectSpec> Effects { get; }
    }

    /// <summary>Per-item mutable instance state for independent enchant slots (2/4/8) and dyed fashion overlay.</summary>
    /// <remarks>Pre: valid item id and enchant slot count. Post: bounded state. Side effects: mutates instance.</remarks>
    public sealed class EquipmentInstance
    {
        private readonly List<EffectSpec>[] _slots;
        private readonly Element?[] _floorElements;

        /// <summary>Creates an equipment instance with the default maximum enchant slot count (<see cref="CraftingExpansionRules.MaxEnchantSlots"/>).</summary>
        /// <remarks>Pre: valid itemId; maxDurability >= 1 (kept for caller compatibility). Post: EnchantSlotCount == MaxEnchantSlots. Side effects: allocates slot storage.</remarks>
        public EquipmentInstance(string itemId, int maxDurability)
            : this(itemId, maxDurability, CraftingExpansionRules.MaxEnchantSlots)
        {
        }

        /// <summary>Creates an equipment instance sized for <paramref name="kind"/> (armor 2, weapon 4, accessory 8).</summary>
        /// <remarks>Pre: valid itemId; maxDurability >= 1 (kept for caller compatibility); kind defined. Post: EnchantSlotCount == EnchantSlotCountFor(kind). Side effects: allocates slot storage.</remarks>
        public EquipmentInstance(string itemId, int maxDurability, EquipmentKind kind)
            : this(itemId, maxDurability, CraftingExpansionRules.EnchantSlotCountFor(kind))
        {
        }

        /// <summary>Creates an equipment instance with <paramref name="enchantSlotCount"/> independent enchant slots.</summary>
        /// <remarks>Pre: valid itemId; maxDurability >= 1 (kept for caller compatibility); 1 &lt;= enchantSlotCount &lt;= MaxEnchantSlots. Post: slots initialized empty. Side effects: allocates slot storage.</remarks>
        public EquipmentInstance(string itemId, int maxDurability, int enchantSlotCount)
        {
            Contract.Requires(CraftInventory.ValidId(itemId), "valid itemId required");
            Contract.Requires(maxDurability >= 1, "maxDurability must be >= 1");
            Contract.Requires(enchantSlotCount >= 1 && enchantSlotCount <= CraftingExpansionRules.MaxEnchantSlots,
                "enchantSlotCount must be 1..MaxEnchantSlots");
            ItemId = itemId;
            EnchantSlotCount = enchantSlotCount;
            _slots = new List<EffectSpec>[enchantSlotCount];
            _floorElements = new Element?[enchantSlotCount];
            for (int i = 0; i < enchantSlotCount; i++)
            {
                _slots[i] = new List<EffectSpec>(3);
            }
        }

        public string ItemId { get; }
        /// <summary>Number of independent enchant slots on this equipment instance.</summary>
        /// <remarks>Pre: none. Post: 1..MaxEnchantSlots. Side effects: none.</remarks>
        public int EnchantSlotCount { get; }
        public Element? FloorElement0 => _floorElements[0];
        public Element? FloorElement1 => EnchantSlotCount > 1 ? _floorElements[1] : null;
        public string FashionItemId { get; private set; }
        public string DyeColorId { get; private set; }
        public IReadOnlyList<EffectSpec> EnchantSlot0 => _slots[0];
        public IReadOnlyList<EffectSpec> EnchantSlot1 => EnchantSlotCount > 1 ? _slots[1] : Array.Empty<EffectSpec>();

        /// <summary>Returns the affixes currently stored in independent enchant slot <paramref name="slotIndex"/>.</summary>
        /// <remarks>Pre: 0 &lt;= slotIndex &lt; EnchantSlotCount. Post: non-null read-only list. Side effects: none.</remarks>
        public IReadOnlyList<EffectSpec> GetEnchantSlot(int slotIndex)
        {
            Contract.Requires(slotIndex >= 0 && slotIndex < EnchantSlotCount, "slotIndex out of range");
            return _slots[slotIndex];
        }

        /// <summary>Returns the optional 100% mastery floor element stored in enchant slot <paramref name="slotIndex"/>.</summary>
        /// <remarks>Pre: 0 &lt;= slotIndex &lt; EnchantSlotCount. Post: nullable Element. Side effects: none.</remarks>
        public Element? GetFloorElement(int slotIndex)
        {
            Contract.Requires(slotIndex >= 0 && slotIndex < EnchantSlotCount, "slotIndex out of range");
            return _floorElements[slotIndex];
        }

        /// <summary>Collects all non-empty affixes across every enchant slot on this item.</summary>
        /// <remarks>Pre: none. Post: list of all enchanted EffectSpecs in slot order. Side effects: allocates result list.</remarks>
        public List<EffectSpec> CollectAllEnchantEffects()
        {
            var all = new List<EffectSpec>(EnchantSlotCount * 2);
            for (int i = 0; i < _slots.Length; i++)
            {
                all.AddRange(_slots[i]);
            }
            return all;
        }

        /// <summary>Overwrites only enchant slot <paramref name="slotIndex"/> (leaving all other slots untouched).</summary>
        /// <remarks>Pre: 0 &lt;= slotIndex &lt; EnchantSlotCount; effects non-null. Post: slot holds a copy of effects. Side effects: mutates slot.</remarks>
        public void ApplyEnchant(int slotIndex, IReadOnlyList<EffectSpec> effects, Element? floorElement = null)
        {
            Contract.Requires(slotIndex >= 0 && slotIndex < EnchantSlotCount, "slotIndex out of range");
            Contract.Requires(effects != null, "effects required");
            List<EffectSpec> target = _slots[slotIndex];
            target.Clear();
            target.AddRange(effects);
            _floorElements[slotIndex] = floorElement;
        }

        /// <summary>Applies or clears a cosmetic fashion overlay on this armor piece.</summary>
        /// <remarks>Pre: fashionItemId null or valid id. Post: FashionItemId updated; DyeColorId cleared if unequipped. Side effects: mutates fashion.</remarks>
        public void SetFashion(string fashionItemId)
        {
            Contract.Requires(fashionItemId == null || CraftInventory.ValidId(fashionItemId), "invalid fashionItemId");
            FashionItemId = fashionItemId;
            if (fashionItemId == null) DyeColorId = null;
        }

        /// <summary>Dyes the equipped fashion item.</summary>
        /// <remarks>Pre: FashionItemId != null; dyeColorId valid id. Post: DyeColorId set. Side effects: mutates dye.</remarks>
        public void ApplyDye(string dyeColorId)
        {
            Contract.Requires(FashionItemId != null, "fashion item must be equipped before dyeing");
            Contract.Requires(CraftInventory.ValidId(dyeColorId), "invalid dyeColorId");
            DyeColorId = dyeColorId;
        }
    }

    /// <summary>One selectable affix option returned by controllable 3-choice enchanting (GD-05).</summary>
    /// <remarks>Pre: effects non-null; floorElement null or defined Element. Post: immutable copy of effects. Side effects: allocates read-only wrapper.</remarks>
    public readonly struct EnchantCandidate
    {
        /// <summary>Creates an enchant candidate.</summary>
        /// <remarks>Pre: effects != null; floorElement null or defined Element. Post: immutable copy stored. Side effects: allocates array copy.</remarks>
        public EnchantCandidate(IReadOnlyList<EffectSpec> effects, Element? floorElement = null)
        {
            Contract.Requires(effects != null, "effects required");
            Contract.Requires(floorElement == null || Enum.IsDefined(typeof(Element), floorElement.Value), "invalid floorElement");
            var copy = new EffectSpec[effects.Count];
            for (int i = 0; i < effects.Count; i++) copy[i] = effects[i];
            Effects = Array.AsReadOnly(copy);
            FloorElement = floorElement;
        }

        /// <summary>Affix effects granted by this option.</summary>
        /// <remarks>Pre: none. Post: non-null immutable list. Side effects: none.</remarks>
        public IReadOnlyList<EffectSpec> Effects { get; }

        /// <summary>Optional 100% elemental mastery floor granted by this option.</summary>
        /// <remarks>Pre: none. Post: null or defined Element. Side effects: none.</remarks>
        public Element? FloorElement { get; }

        /// <summary>Converts this candidate's effects into save-friendly <see cref="CreatureAffixEffect"/> entries.</summary>
        /// <remarks>Pre: none. Post: non-null array (length matches Effects). Side effects: allocates array.</remarks>
        public CreatureAffixEffect[] ToAffixEffects()
            => new EquippedEnchantSlot(0, Effects, FloorElement).ToAffixEffects();

        /// <summary>Reconstructs an <see cref="EnchantCandidate"/> from persisted <see cref="CreatureAffixEffect"/> entries.</summary>
        /// <remarks>Pre: effects != null; floorElement null or defined Element. Post: immutable candidate. Side effects: allocates copy.</remarks>
        public static EnchantCandidate FromAffixEffects(IReadOnlyList<CreatureAffixEffect> effects, Element? floorElement = null)
        {
            EquippedEnchantSlot slot = EquippedEnchantSlot.FromAffixEffects(0, effects, floorElement);
            return new EnchantCandidate(slot.Effects, slot.FloorElement);
        }

        /// <summary>Number of effect entries on this candidate (zero-dependency accessor for Save validation).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int EffectCount => Effects == null ? 0 : Effects.Count;
    }

    /// <summary>Pending 3-choice enchant offer whose medium has already been consumed (GD-05).</summary>
    /// <remarks>Pre: valid owner, equipment slot, enchant slot index, and exactly 3 candidates. Post: immutable. Side effects: allocates read-only copy.</remarks>
    public readonly struct EnchantOffer
    {
        /// <summary>Creates a pending 3-choice enchant offer.</summary>
        /// <remarks>
        /// Pre: owner &gt;= 0; EquipmentSlots.IsValid(equipmentSlot); 0 &lt;= enchantSlotIndex &lt; MaxEnchantSlots;
        ///      candidates != null &amp;&amp; candidates.Count == EnchantChoiceCount; itemId null or non-empty valid id.
        /// Post: immutable offer containing defensive candidate copy and optional existing affix snapshot.
        /// Side effects: allocates array copy.
        /// </remarks>
        public EnchantOffer(int owner, string equipmentSlot, int enchantSlotIndex,
            IReadOnlyList<EnchantCandidate> candidates, bool hasExisting, EnchantCandidate existing,
            string itemId = null)
        {
            Contract.Requires(owner >= 0, "owner must be nonnegative");
            Contract.Requires(EquipmentSlots.IsValid(equipmentSlot), "invalid equipmentSlot");
            Contract.Requires(enchantSlotIndex >= 0 && enchantSlotIndex < CraftingExpansionRules.MaxEnchantSlots, "enchantSlotIndex out of range");
            Contract.Requires(candidates != null && candidates.Count == CraftingExpansionRules.EnchantChoiceCount,
                "offer must have exactly EnchantChoiceCount candidates");
            Contract.Requires(itemId == null || CraftInventory.ValidId(itemId), "invalid itemId");
            Owner = owner;
            EquipmentSlot = equipmentSlot;
            EnchantSlotIndex = enchantSlotIndex;
            ItemId = itemId;
            var copy = new EnchantCandidate[candidates.Count];
            for (int i = 0; i < candidates.Count; i++) copy[i] = candidates[i];
            Candidates = Array.AsReadOnly(copy);
            HasExisting = hasExisting;
            Existing = existing;
        }

        /// <summary>Equipped item id that this offer was rolled for (null only for legacy callers).</summary>
        /// <remarks>Pre: none. Post: null or valid item id. Side effects: none.</remarks>
        public string ItemId { get; }

        /// <summary>Equipment owner id (0 = player).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int Owner { get; }

        /// <summary>Equipment slot id being enchanted.</summary>
        /// <remarks>Pre: none. Post: EquipmentSlots.IsValid. Side effects: none.</remarks>
        public string EquipmentSlot { get; }

        /// <summary>Independent enchant slot index targeted by this offer.</summary>
        /// <remarks>Pre: none. Post: 0..MaxEnchantSlots-1. Side effects: none.</remarks>
        public int EnchantSlotIndex { get; }

        /// <summary>Three selectable affix candidates.</summary>
        /// <remarks>Pre: none. Post: immutable list of length EnchantChoiceCount. Side effects: none.</remarks>
        public IReadOnlyList<EnchantCandidate> Candidates { get; }

        /// <summary>True when the targeted slot already held an affix before this offer.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool HasExisting { get; }

        /// <summary>Snapshot of the existing affix when <see cref="HasExisting"/> is true.</summary>
        /// <remarks>Pre: none. Post: valid iff HasExisting. Side effects: none.</remarks>
        public EnchantCandidate Existing { get; }
    }

    /// <summary>Pure D0-U4 rules for crafting life-skills, material tiers, weapon types, enchanting, and repair.</summary>
    /// <remarks>Pre: per method. Post: deterministic results per method contract. Side effects: none.</remarks>
    public static class CraftingExpansionRules
    {
        /// <summary>Unified raw-to-processed conversion ratio (5 raw -> 1 processed; GD-05).</summary>
        public const int ProcessingInputRatio = 5;

        /// <summary>Base six-stat multiplier for player-only armor (head/upper/hands/lower/shield; 1× = 15/30/45 per piece).</summary>
        public const int ArmorBaseStatMultiplier = 1;

        /// <summary>Base six-stat multiplier for player-only weapons (1× = 15/30/45 for 1H, ×2 for 2H).</summary>
        public const int WeaponBaseStatMultiplier = 1;

        /// <summary>Independent enchant slot count for armor (including shield, head, upper, hands, lower).</summary>
        public const int ArmorEnchantSlotCount = 2;

        /// <summary>Independent enchant slot count for weapons (1H and 2H; 2H affixes keep 2× per-affix magnitude).</summary>
        public const int WeaponEnchantSlotCount = 4;

        /// <summary>Independent enchant slot count for accessories (4× of 2 slots).</summary>
        public const int AccessoryEnchantSlotCount = 8;

        /// <summary>Number of selectable affix candidates offered per enchant roll (GD-05).</summary>
        public const int EnchantChoiceCount = 3;

        /// <summary>Sentinel choice index to keep the existing affix unchanged when resolving an enchant offer.</summary>
        public const int KeepOriginalChoice = -1;

        /// <summary>Largest independent enchant slot count on any equipment piece.</summary>
        public const int MaxEnchantSlots = AccessoryEnchantSlotCount;

        /// <summary>Returns the independent enchant slot count for <paramref name="kind"/>.</summary>
        /// <remarks>Pre: kind defined. Post: 2 for armor/shield, 4 for weapon, 8 for accessory. Side effects: none.</remarks>
        public static int EnchantSlotCountFor(EquipmentKind kind)
        {
            Contract.Requires(Enum.IsDefined(typeof(EquipmentKind), kind), "invalid EquipmentKind");
            return kind switch
            {
                EquipmentKind.OneHanded => WeaponEnchantSlotCount,
                EquipmentKind.TwoHanded => WeaponEnchantSlotCount,
                EquipmentKind.Accessory => AccessoryEnchantSlotCount,
                _ => ArmorEnchantSlotCount,
            };
        }

        private static readonly string[] AffixPool = { "str", "agi", "int", "spi", "vit", "crit_percent" };

        /// <summary>Maps a crafting category to its interim FieldUtility before P5 species roll out.</summary>
        /// <remarks>Pre: category defined. Post: valid FieldUtility. Side effects: none.</remarks>
        public static FieldUtility FallbackUtility(CraftSkillCategory category) => category switch
        {
            CraftSkillCategory.Smelt => FieldUtility.CookFire,
            CraftSkillCategory.Weave => FieldUtility.ForageBerries,
            CraftSkillCategory.Tailor => FieldUtility.ForageBerries,
            CraftSkillCategory.Carpentry => FieldUtility.ForageBerries,
            CraftSkillCategory.Dye => FieldUtility.ForageBerries,
            CraftSkillCategory.Smith => FieldUtility.MagnetPickupDouble,
            CraftSkillCategory.Jewelcraft => FieldUtility.ScoutPotential,
            CraftSkillCategory.Enchant => FieldUtility.ScoutPotential,
            _ => FieldUtility.CookFire,
        };

        /// <summary>Extracts the crafting category of a <c>craft_*</c> FieldUtility.</summary>
        /// <remarks>Pre: none. Post: true iff utility is one of the 24 craft_* skills. Side effects: none.</remarks>
        public static bool TryGetCategory(FieldUtility utility, out CraftSkillCategory category)
        {
            switch (utility)
            {
                case FieldUtility.CraftSmeltFire:
                case FieldUtility.CraftSmeltMetal:
                case FieldUtility.CraftSmeltThunder:
                    category = CraftSkillCategory.Smelt; return true;
                case FieldUtility.CraftWeaveWood:
                case FieldUtility.CraftWeaveWind:
                case FieldUtility.CraftWeaveShadow:
                    category = CraftSkillCategory.Weave; return true;
                case FieldUtility.CraftTailorWood:
                case FieldUtility.CraftTailorShadow:
                case FieldUtility.CraftTailorLight:
                    category = CraftSkillCategory.Tailor; return true;
                case FieldUtility.CraftSmithMetal:
                case FieldUtility.CraftSmithFire:
                case FieldUtility.CraftSmithEarth:
                    category = CraftSkillCategory.Smith; return true;
                case FieldUtility.CraftCarpentryWood:
                case FieldUtility.CraftCarpentryEarth:
                case FieldUtility.CraftCarpentryWind:
                    category = CraftSkillCategory.Carpentry; return true;
                case FieldUtility.CraftJewelcraftLight:
                case FieldUtility.CraftJewelcraftEarth:
                case FieldUtility.CraftJewelcraftIce:
                    category = CraftSkillCategory.Jewelcraft; return true;
                case FieldUtility.CraftDyeWood:
                case FieldUtility.CraftDyeWater:
                case FieldUtility.CraftDyeLight:
                    category = CraftSkillCategory.Dye; return true;
                case FieldUtility.CraftEnchantLight:
                case FieldUtility.CraftEnchantFire:
                case FieldUtility.CraftEnchantShadow:
                    category = CraftSkillCategory.Enchant; return true;
                default:
                    category = default; return false;
            }
        }

        /// <summary>
        /// Checks whether <paramref name="utilities"/> satisfies <paramref name="required"/>, allowing any
        /// same-category <c>craft_*</c> skill, its P5-interim fallback, or GatherEssence fallbacks.
        /// </summary>
        /// <remarks>Pre: utilities non-null. Post: bool. Side effects: none.</remarks>
        public static bool SatisfiesSkill(IReadOnlyCollection<FieldUtility> utilities, FieldUtility required)
        {
            Contract.Requires(utilities != null, "utilities required");
            if (required == FieldUtility.GatherEssence)
            {
                foreach (FieldUtility u in utilities)
                    if (u == FieldUtility.GatherEssence || u == FieldUtility.DropRateUp || u == FieldUtility.ScoutPotential)
                        return true;
                return false;
            }

            if (TryGetCategory(required, out CraftSkillCategory requiredCategory))
            {
                FieldUtility fallback = FallbackUtility(requiredCategory);
                foreach (FieldUtility u in utilities)
                {
                    if (u == fallback) return true;
                    if (TryGetCategory(u, out CraftSkillCategory heldCategory) && heldCategory == requiredCategory)
                        return true;
                }
                return false;
            }

            foreach (FieldUtility u in utilities)
                if (u == required) return true;
            return false;
        }

        /// <summary>Deterministically rolls the material tier yielded by a gathering node (flattened GD-05 economy).</summary>
        /// <remarks>
        /// REQ: docs/design/crafting.md#製造擴充 — T1: 100% T1; T2: 50% T1 / 50% T2; T3: 20% T1 / 50% T2 / 30% T3.
        /// Pre: nodeTier defined. Post: 1..nodeTier. Side effects: none.
        /// </remarks>
        public static CraftMaterialTier RollNodeMaterialTier(CraftMaterialTier nodeTier, ulong seed, long nodeId, int rollIndex = 0)
        {
            Contract.Requires(Enum.IsDefined(typeof(CraftMaterialTier), nodeTier), "invalid nodeTier");
            if (nodeTier == CraftMaterialTier.Tier1) return CraftMaterialTier.Tier1;
            var rng = new Pcg32(seed ^ (ulong)nodeId ^ ((ulong)(uint)rollIndex * 0x9E3779B97F4A7C15UL), 0);
            if (nodeTier == CraftMaterialTier.Tier2)
                return rng.NextUInt(100) < 50 ? CraftMaterialTier.Tier1 : CraftMaterialTier.Tier2;

            uint roll = rng.NextUInt(10);
            if (roll < 2) return CraftMaterialTier.Tier1;
            return roll < 7 ? CraftMaterialTier.Tier2 : CraftMaterialTier.Tier3;
        }

        /// <summary>Returns processed material counts (T1, T2, T3) required to craft an equipment item.</summary>
        /// <remarks>Pre: tier defined. Post: (4,0,0), (4,4,0), or (0,6,4), doubled when isTwoHanded. Side effects: none.</remarks>
        public static (int Tier1, int Tier2, int Tier3) GetEquipmentRecipeCosts(CraftMaterialTier tier, bool isTwoHanded)
        {
            Contract.Requires(Enum.IsDefined(typeof(CraftMaterialTier), tier), "invalid tier");
            int mult = isTwoHanded ? 2 : 1;
            return tier switch
            {
                CraftMaterialTier.Tier1 => (4 * mult, 0, 0),
                CraftMaterialTier.Tier2 => (4 * mult, 4 * mult, 0),
                CraftMaterialTier.Tier3 => (0, 6 * mult, 4 * mult),
                _ => (4 * mult, 0, 0),
            };
        }

        /// <summary>Returns the base power/speed multipliers and hand/range flags for a <see cref="WeaponType"/>.</summary>
        /// <remarks>Pre: type defined. Post: valid WeaponTypeSpec. Side effects: none.</remarks>
        public static WeaponTypeSpec GetWeaponTypeSpec(WeaponType type)
        {
            Contract.Requires(Enum.IsDefined(typeof(WeaponType), type), "undefined weaponType");
            return type switch
            {
                WeaponType.DaggerClaw => new WeaponTypeSpec(WeaponRange.Melee, false, 820, 1200),
                WeaponType.SwordScimitar => new WeaponTypeSpec(WeaponRange.Melee, false, 1000, 1000),
                WeaponType.HandAxe => new WeaponTypeSpec(WeaponRange.Melee, false, 1130, 900),
                WeaponType.Mace => new WeaponTypeSpec(WeaponRange.Melee, false, 1300, 800),
                WeaponType.TwinbladeStaff => new WeaponTypeSpec(WeaponRange.Melee, true, 860, 1150),
                WeaponType.SpearHalberd => new WeaponTypeSpec(WeaponRange.Melee, true, 1000, 1000),
                WeaponType.Greatsword => new WeaponTypeSpec(WeaponRange.Melee, true, 1200, 850),
                WeaponType.GreataxeHammer => new WeaponTypeSpec(WeaponRange.Melee, true, 1400, 750),
                WeaponType.ThrowingBlade => new WeaponTypeSpec(WeaponRange.Ranged, false, 790, 1250),
                WeaponType.HandCrossbow => new WeaponTypeSpec(WeaponRange.Ranged, false, 1000, 1000),
                WeaponType.WandPistol => new WeaponTypeSpec(WeaponRange.Ranged, false, 1130, 900),
                WeaponType.Javelin => new WeaponTypeSpec(WeaponRange.Ranged, false, 1260, 820),
                WeaponType.RepeatingCrossbow => new WeaponTypeSpec(WeaponRange.Ranged, true, 860, 1150),
                WeaponType.Longbow => new WeaponTypeSpec(WeaponRange.Ranged, true, 1000, 1000),
                WeaponType.Staff => new WeaponTypeSpec(WeaponRange.Ranged, true, 1200, 850),
                WeaponType.HeavyCrossbowCannon => new WeaponTypeSpec(WeaponRange.Ranged, true, 1400, 750),
                WeaponType.FistKatar => new WeaponTypeSpec(WeaponRange.Melee, false, 780, 1260),
                WeaponType.Flail => new WeaponTypeSpec(WeaponRange.Melee, false, 1235, 800),
                WeaponType.SickleChain => new WeaponTypeSpec(WeaponRange.Melee, false, 1062, 900),
                WeaponType.Scythe => new WeaponTypeSpec(WeaponRange.Melee, true, 1116, 850),
                WeaponType.WarBanner => new WeaponTypeSpec(WeaponRange.Melee, true, 900, 1000),
                WeaponType.BoomerangChakram => new WeaponTypeSpec(WeaponRange.Ranged, false, 1260, 820),
                WeaponType.Sling => new WeaponTypeSpec(WeaponRange.Ranged, false, 950, 1000),
                WeaponType.Blowgun => new WeaponTypeSpec(WeaponRange.Ranged, false, 695, 1250),
                WeaponType.HarpoonGun => new WeaponTypeSpec(WeaponRange.Ranged, true, 1288, 750),
                _ => new WeaponTypeSpec(WeaponRange.Melee, false, 1000, 1000),
            };
        }

        /// <summary>Returns the shared animation group for <paramref name="type"/> (character-anims.json#weapon_anim_groups).</summary>
        /// <remarks>Pre: type defined. Post: defined WeaponAnimGroup. Side effects: none.</remarks>
        public static WeaponAnimGroup AnimGroupFor(WeaponType type)
        {
            Contract.Requires(Enum.IsDefined(typeof(WeaponType), type), "undefined weaponType");
            return type switch
            {
                WeaponType.FistKatar => WeaponAnimGroup.UnarmedFist,
                WeaponType.SwordScimitar => WeaponAnimGroup.Sword1H,
                WeaponType.Greatsword => WeaponAnimGroup.Sword2H,
                WeaponType.HandAxe => WeaponAnimGroup.Axe1H,
                WeaponType.Mace => WeaponAnimGroup.Axe1H,
                WeaponType.GreataxeHammer => WeaponAnimGroup.AxeHammer2H,
                WeaponType.DaggerClaw => WeaponAnimGroup.DaggerWand1H,
                WeaponType.ThrowingBlade => WeaponAnimGroup.DaggerWand1H,
                WeaponType.WandPistol => WeaponAnimGroup.DaggerWand1H,
                WeaponType.Staff => WeaponAnimGroup.Staff2H,
                WeaponType.TwinbladeStaff => WeaponAnimGroup.Spear2H,
                WeaponType.SpearHalberd => WeaponAnimGroup.Spear2H,
                WeaponType.Javelin => WeaponAnimGroup.Spear2H,
                WeaponType.HandCrossbow => WeaponAnimGroup.BowShieldOffhand,
                WeaponType.RepeatingCrossbow => WeaponAnimGroup.BowShieldOffhand,
                WeaponType.Longbow => WeaponAnimGroup.BowShieldOffhand,
                WeaponType.HeavyCrossbowCannon => WeaponAnimGroup.StaffCannon2H,
                WeaponType.Flail => WeaponAnimGroup.Axe1H,
                WeaponType.SickleChain => WeaponAnimGroup.Axe1H,
                WeaponType.Scythe => WeaponAnimGroup.Sword2H,
                WeaponType.WarBanner => WeaponAnimGroup.Spear2H,
                WeaponType.BoomerangChakram => WeaponAnimGroup.DaggerWand1H,
                WeaponType.Sling => WeaponAnimGroup.DaggerWand1H,
                WeaponType.Blowgun => WeaponAnimGroup.DaggerWand1H,
                WeaponType.HarpoonGun => WeaponAnimGroup.BowShieldOffhand,
                _ => WeaponAnimGroup.Sword1H,
            };
        }

        /// <summary>Fallback animation group for an untyped weapon based on hand count and range band.</summary>
        /// <remarks>Pre: kind and range defined. Post: defined WeaponAnimGroup (1H melee -> Sword1H). Side effects: none.</remarks>
        public static WeaponAnimGroup FallbackAnimGroup(EquipmentKind kind, WeaponRange range)
        {
            if (kind == EquipmentKind.TwoHanded)
            {
                return range == WeaponRange.Ranged ? WeaponAnimGroup.BowShieldOffhand : WeaponAnimGroup.Sword2H;
            }

            return range == WeaponRange.Ranged ? WeaponAnimGroup.DaggerWand1H : WeaponAnimGroup.Sword1H;
        }

        /// <summary>Extra on-hit mechanic of <paramref name="type"/> (crafting.md#武器數值模型, Q-A42).</summary>
        /// <remarks>
        /// Pre: type defined. Post: sickle / scythe → Bleed, blowgun → AilmentBoost, war banner → BuffBoost, flail →
        ///      BlockPierce, sling → StaggerBoost, harpoon gun → Pull; every other type (boomerang included) → None.
        /// Side effects: none.
        /// </remarks>
        public static WeaponTrait WeaponTraitFor(WeaponType type)
        {
            Contract.Requires(Enum.IsDefined(typeof(WeaponType), type), "undefined weaponType");
            return type switch
            {
                WeaponType.SickleChain => WeaponTrait.Bleed,
                WeaponType.Scythe => WeaponTrait.Bleed,
                WeaponType.Blowgun => WeaponTrait.AilmentBoost,
                WeaponType.WarBanner => WeaponTrait.BuffBoost,
                WeaponType.Flail => WeaponTrait.BlockPierce,
                WeaponType.Sling => WeaponTrait.StaggerBoost,
                WeaponType.HarpoonGun => WeaponTrait.Pull,
                _ => WeaponTrait.None,
            };
        }

        /// <summary>Block mechanic a special shield brings into combat (combat.md#格擋, Q-A41).</summary>
        /// <remarks>Pre: type defined. Post: Spiked → Thorns, Mirror → Mirror, Pavise → Planted, Grimoire → None. Side effects: none.</remarks>
        public static ShieldTrait ShieldTraitFor(ShieldType type)
        {
            switch (type)
            {
                case ShieldType.Spiked: return ShieldTrait.Thorns;
                case ShieldType.Mirror: return ShieldTrait.Mirror;
                case ShieldType.Pavise: return ShieldTrait.Planted;
                case ShieldType.Grimoire: return ShieldTrait.None;
                default:
                    Contract.Requires(false, "undefined ShieldType");
                    return ShieldTrait.None;
            }
        }

        /// <summary>True iff wielding a shield together with a single one-handed sword-group weapon.</summary>
        /// <remarks>Pre: none. Post: false unless shield + single 1H Sword1H weapon. Side effects: none.</remarks>
        public static bool SupportsGuardAttack(bool hasShield, EquipmentSpec main, EquipmentSpec off)
        {
            if (!hasShield)
            {
                return false;
            }

            bool mainWeapon = main != null && main.IsWeapon;
            bool offWeapon = off != null && off.IsWeapon;
            if (mainWeapon == offWeapon)
            {
                return false;
            }

            EquipmentSpec hand = mainWeapon ? main : off;
            return hand.Kind == EquipmentKind.OneHanded && hand.Weapon.AnimGroup == WeaponAnimGroup.Sword1H;
        }

        /// <summary>Computes the six-stat budget for a player-only crafted weapon (1× baseline: 15/30/45 for 1H, ×2 for 2H).</summary>
        /// <remarks>Pre: tier and polarity defined. Post: Total == 15 * tier * (isTwoHanded ? 2 : 1). Side effects: none.</remarks>
        public static SixStatBonus ComputeWeaponSixStats(CraftMaterialTier tier, bool isTwoHanded, WeaponPolarity polarity)
        {
            Contract.Requires(Enum.IsDefined(typeof(CraftMaterialTier), tier), "invalid tier");
            Contract.Requires(Enum.IsDefined(typeof(WeaponPolarity), polarity), "invalid polarity");
            int budget = 15 * WeaponBaseStatMultiplier * (int)tier * (isTwoHanded ? 2 : 1);
            if (polarity == WeaponPolarity.Balanced)
            {
                int third = budget / 3;
                return new SixStatBonus(0, third, third, budget - 2 * third, 0, 0);
            }

            int speed = budget / 5;
            int primary = budget * 3 / 5;
            int secondary = budget - speed - primary;
            return polarity == WeaponPolarity.Yang
                ? new SixStatBonus(0, speed, primary, secondary, 0, 0)
                : new SixStatBonus(0, speed, secondary, primary, 0, 0);
        }

        /// <summary>Computes the six-stat budget for a player-only crafted armor piece (1× baseline: 15/30/45 across HP/YangDef/YinDef).</summary>
        /// <remarks>Pre: tier and polarity defined. Post: Total == 15 * tier. Side effects: none.</remarks>
        public static SixStatBonus ComputeArmorSixStats(CraftMaterialTier tier, WeaponPolarity polarity)
        {
            Contract.Requires(Enum.IsDefined(typeof(CraftMaterialTier), tier), "invalid tier");
            Contract.Requires(Enum.IsDefined(typeof(WeaponPolarity), polarity), "invalid polarity");
            int budget = 15 * ArmorBaseStatMultiplier * (int)tier;
            if (polarity == WeaponPolarity.Balanced)
            {
                int third = budget / 3;
                return new SixStatBonus(third, 0, 0, 0, third, budget - 2 * third);
            }

            int hp = budget / 5;
            int primary = budget * 3 / 5;
            int secondary = budget - hp - primary;
            return polarity == WeaponPolarity.Yang
                ? new SixStatBonus(hp, 0, 0, 0, primary, secondary)
                : new SixStatBonus(hp, 0, 0, 0, secondary, primary);
        }

        /// <summary>Deterministically rolls 1 offensive enchant affix for one independent weapon enchant slot (0..3).</summary>
        /// <remarks>Pre: tier and weaponElement defined; 0 &lt;= slotIndex &lt; WeaponEnchantSlotCount. Post: 1 offensive EffectSpec (×2 if two-handed). Side effects: none.</remarks>
        public static EffectSpec RollWeaponEnchant(ulong seed, CraftMaterialTier tier, Element weaponElement, bool isTwoHanded,
            int slotIndex = 0)
        {
            Contract.Requires(Enum.IsDefined(typeof(CraftMaterialTier), tier), "invalid tier");
            Contract.Requires(Enum.IsDefined(typeof(Element), weaponElement), "invalid element");
            Contract.Requires(slotIndex >= 0 && slotIndex < WeaponEnchantSlotCount, "slotIndex must be 0..3");
            var rng = new Pcg32(seed ^ ((ulong)tier * 0x517CC1B727220A95UL) ^ ((ulong)slotIndex * 0x9E3779B97F4A7C15UL), 0);
            int tierBase = tier switch { CraftMaterialTier.Tier1 => 3, CraftMaterialTier.Tier2 => 6, _ => 10 };
            int mult = isTwoHanded ? 2 : 1;
            int pick = (int)rng.NextUInt(5);
            return pick switch
            {
                0 => new EffectSpec(EffectType.AccuracyMod, false, default, tierBase * mult, 0, 1),
                1 => new EffectSpec(EffectType.CritRateMod, false, default, tierBase * mult, 0, 1),
                2 => new EffectSpec(EffectType.CritDamageMod, false, default, tierBase * 2 * mult, 0, 1),
                3 => new EffectSpec(EffectType.MasteryMod, false, weaponElement, tierBase * 2 * mult, 0, 1),
                _ => new EffectSpec(EffectType.CdModPercent, true, weaponElement, -tierBase * mult, 0, 1),
            };
        }

        /// <summary>Deterministically rolls 1 defensive enchant affix for one independent armor or shield enchant slot (0..1).</summary>
        /// <remarks>Pre: tier defined; 0 &lt;= slotIndex &lt; ArmorEnchantSlotCount. Post: 1 defensive EffectSpec. Side effects: none.</remarks>
        public static EffectSpec RollArmorEnchant(ulong seed, CraftMaterialTier tier, int slotIndex = 0)
        {
            Contract.Requires(Enum.IsDefined(typeof(CraftMaterialTier), tier), "invalid tier");
            Contract.Requires(slotIndex >= 0 && slotIndex < ArmorEnchantSlotCount, "slotIndex must be 0..1");
            var rng = new Pcg32(seed ^ ((ulong)tier * 0x94D049BB133111EBUL) ^ ((ulong)slotIndex * 0x9E3779B97F4A7C15UL), 0);
            int tierBase = tier switch { CraftMaterialTier.Tier1 => 4, CraftMaterialTier.Tier2 => 8, _ => 12 };
            int pick = (int)rng.NextUInt(4);
            return pick switch
            {
                0 => new EffectSpec(EffectType.StaggerCapacityModPercent, false, default, tierBase * 2, 0, 1),
                1 => new EffectSpec(EffectType.BlockReductionMod, false, default, tierBase, 0, 1),
                2 => new EffectSpec(EffectType.EvasionModPercent, false, default, tierBase, 0, 1),
                _ => new EffectSpec(EffectType.MoveSpeedModPercent, false, default, tierBase, 0, 1),
            };
        }

        /// <summary>
        /// Deterministically rolls 1 accessory enchant slot (0..7) at 3★ strength: either 1 elemental mastery + 100% floor,
        /// or 3 distinct resistance affixes (primary + 2 unique others).
        /// </summary>
        /// <remarks>Pre: 0 &lt;= slotIndex &lt; AccessoryEnchantSlotCount; primaryElement defined. Post: valid AccessoryEnchantResult. Side effects: allocates.</remarks>
        public static AccessoryEnchantResult RollAccessoryEnchant(ulong seed, int slotIndex, Element primaryElement,
            bool? forceElemental = null)
            => RollAccessoryEnchant(seed, slotIndex, primaryElement, CraftMaterialTier.Tier3, forceElemental);

        /// <summary>
        /// Deterministically rolls 1 accessory enchant slot (0..7) scaled to <paramref name="tier"/>: either 1 elemental
        /// mastery + 100% floor, or 3 distinct resistance affixes (primary + 2 unique others).
        /// </summary>
        /// <remarks>Pre: 0 &lt;= slotIndex &lt; AccessoryEnchantSlotCount; primaryElement and tier defined. Post: valid AccessoryEnchantResult. Side effects: allocates.</remarks>
        public static AccessoryEnchantResult RollAccessoryEnchant(ulong seed, int slotIndex, Element primaryElement,
            CraftMaterialTier tier, bool? forceElemental = null)
        {
            Contract.Requires(slotIndex >= 0 && slotIndex < AccessoryEnchantSlotCount, "slotIndex must be 0..7");
            Contract.Requires(Enum.IsDefined(typeof(Element), primaryElement), "invalid element");
            Contract.Requires(Enum.IsDefined(typeof(CraftMaterialTier), tier), "invalid tier");
            var rng = new Pcg32(seed ^ ((ulong)(slotIndex + 1) * 0xBF58476D1CE4E5B9UL), 0);
            bool elemental = forceElemental ?? (rng.NextUInt(2) == 0);
            if (elemental)
            {
                int mastery = AccessoryElementMasteryFor(tier);
                return new AccessoryEnchantResult(true, primaryElement, new[]
                {
                    new EffectSpec(EffectType.MasteryMod, false, primaryElement, mastery, 0, 1),
                });
            }

            int resist = AccessoryResistFor(tier);
            int secondIdx = (int)rng.NextUInt(9);
            if (secondIdx >= (int)primaryElement) secondIdx++;
            int thirdIdx = (int)rng.NextUInt(8);
            int a = Math.Min((int)primaryElement, secondIdx);
            int b = Math.Max((int)primaryElement, secondIdx);
            if (thirdIdx >= a) thirdIdx++;
            if (thirdIdx >= b) thirdIdx++;
            return new AccessoryEnchantResult(false, null, new[]
            {
                new EffectSpec(EffectType.ResistMod, false, primaryElement, resist, 0, 1),
                new EffectSpec(EffectType.ResistMod, false, (Element)secondIdx, resist, 0, 1),
                new EffectSpec(EffectType.ResistMod, false, (Element)thirdIdx, resist, 0, 1),
            });
        }

        /// <summary>Mastery points of one accessory elemental enchant slot for <paramref name="tier"/> (1★=4, 2★=8, 3★=12).</summary>
        /// <remarks>Pre: tier defined. Post: 4, 8, or 12. Side effects: none.</remarks>
        public static int AccessoryElementMasteryFor(CraftMaterialTier tier)
        {
            Contract.Requires(Enum.IsDefined(typeof(CraftMaterialTier), tier), "invalid tier");
            return tier switch
            {
                CraftMaterialTier.Tier1 => 4,
                CraftMaterialTier.Tier2 => 8,
                _ => AccessoryElementMastery,
            };
        }

        /// <summary>Resist points per resistance of one accessory resist enchant slot for <paramref name="tier"/> (1★=3, 2★=5, 3★=8).</summary>
        /// <remarks>Pre: tier defined. Post: 3, 5, or 8. Side effects: none.</remarks>
        public static int AccessoryResistFor(CraftMaterialTier tier)
        {
            Contract.Requires(Enum.IsDefined(typeof(CraftMaterialTier), tier), "invalid tier");
            return tier switch
            {
                CraftMaterialTier.Tier1 => 3,
                CraftMaterialTier.Tier2 => 5,
                _ => AccessoryResist,
            };
        }

        /// <summary>Mastery points of one accessory elemental enchant slot (also the magic-cube sub's element grant).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int AccessoryElementMastery = 12;

        /// <summary>Resist points per resistance of one accessory resist enchant slot (also the magic-cube sub's grant).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int AccessoryResist = 8;

        /// <summary>
        /// Returns whether the <paramref name="cubeIndex"/>-th (0-based) magic-cube sub-partner grants
        /// <see cref="CubePartnerEffects"/>. The 1st magic-cube sub (index 0) unlocks overload only; the 2nd and
        /// subsequent magic-cube subs (index &gt;= 1) grant full-strength species-derived effects.
        /// REQ: docs/design/crafting.md#魔術方塊副手.
        /// </summary>
        /// <remarks>Pre: cubeIndex &gt;= 0. Post: true iff cubeIndex &gt;= 1. Side effects: none.</remarks>
        public static bool CubeGrantsPartnerEffects(int cubeIndex)
        {
            Contract.Requires(cubeIndex >= 0, "cubeIndex must be >= 0");
            return cubeIndex >= 1;
        }

        /// <summary>
        /// Effects a 2nd+ magic-cube sub-partner gives its main: the same two slots as an enchanted accessory, derived
        /// from the sub species instead of rolled — slot 1 = its strongest mastery element (+ 100% floor), slot 2 =
        /// its three strongest resistances. REQ: docs/design/crafting.md#魔術方塊副手.
        /// </summary>
        /// <remarks>
        /// Pre: masteryElement defined (the sub's highest-mastery element; caller resolves ties); resistByElement has
        ///      10 entries indexed by Element.
        /// Post: 4 effects (1 MasteryMod on masteryElement, 3 ResistMod on distinct elements) at full strength (no 25%
        ///       partner share); resists ranked by value, ties to the lower Element index. The caller also sets the
        ///       100% mastery floor on masteryElement.
        /// Side effects: none.
        /// </remarks>
        public static IReadOnlyList<EffectSpec> CubePartnerEffects(Element masteryElement, IReadOnlyList<int> resistByElement)
        {
            Contract.Requires(Enum.IsDefined(typeof(Element), masteryElement), "invalid element");
            Contract.Requires(resistByElement != null && resistByElement.Count == 10, "need 10 resist entries");
            var best = new EffectSpec(EffectType.MasteryMod, false, masteryElement, AccessoryElementMastery, 0, 1);
            var picked = new List<Element>(3);
            while (picked.Count < 3)
            {
                Element top = default;
                int topValue = int.MinValue;
                for (int e = (int)Element.Metal; e <= (int)Element.Shadow; e++)
                {
                    if (picked.Contains((Element)e)) continue;
                    int value = resistByElement[e];
                    if (value > topValue) { top = (Element)e; topValue = value; }
                }

                picked.Add(top);
            }

            var effects = new List<EffectSpec>(4)
            {
                best,
            };
            foreach (Element e in picked)
            {
                effects.Add(new EffectSpec(EffectType.ResistMod, false, e, AccessoryResist, 0, 1));
            }

            return effects.AsReadOnly();
        }

        /// <summary>Number of random affixes rolled for <paramref name="quality"/>.</summary>
        /// <remarks>Pre: none. Post: 0..3. Side effects: none.</remarks>
        public static int AffixCountFor(ItemQuality quality) => quality switch
        {
            ItemQuality.Common => 0,
            ItemQuality.Fine => 1,
            ItemQuality.Masterwork => 2,
            ItemQuality.Mythic => 3,
            _ => 0,
        };

        /// <summary>Deterministically rolls affixes for an item from <paramref name="seed"/> and <paramref name="quality"/>.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returned list length == AffixCountFor(quality), reproducible for identical (seed, quality).
        /// Side effects: allocates result list.
        /// </remarks>
        public static List<CraftAffix> RollAffixes(ulong seed, ItemQuality quality)
        {
            int count = AffixCountFor(quality);
            var result = new List<CraftAffix>(count);
            var rng = new Pcg32(seed ^ ((ulong)quality + 0x9E3779B97F4A7C15UL), 0);
            for (int i = 0; i < count; i++)
            {
                string stat = AffixPool[(int)rng.NextUInt((uint)AffixPool.Length)];
                int bonus = 2 + (int)rng.NextUInt(5) + (int)quality * 2;
                result.Add(new CraftAffix(stat, bonus));
            }

            return result;
        }

        /// <summary>Returns the primary and legacy-fallback enchant medium item ids for <paramref name="kind"/> and <paramref name="tier"/>.</summary>
        /// <remarks>
        /// REQ: docs/design/crafting.md#製造擴充 — weapons use edge sigils, armor uses ward sigils, accessories use magic stone;
        /// legacy shared craft_sigil_stone_t1..t3 stays accepted as fallback.
        /// Pre: kind and tier defined. Post: primary non-empty; fallback non-empty for non-accessory, null for accessory. Side effects: none.
        /// </remarks>
        public static (string Primary, string LegacyFallback) EnchantMediumIdsFor(EquipmentKind kind, CraftMaterialTier tier)
        {
            Contract.Requires(Enum.IsDefined(typeof(EquipmentKind), kind), "invalid EquipmentKind");
            Contract.Requires(Enum.IsDefined(typeof(CraftMaterialTier), tier), "invalid tier");
            if (kind == EquipmentKind.Accessory) return ("craft_magic_stone", null);
            int t = (int)tier;
            bool isWeapon = kind == EquipmentKind.OneHanded || kind == EquipmentKind.TwoHanded;
            return (isWeapon ? $"craft_edge_sigil_t{t}" : $"craft_ward_sigil_t{t}", $"craft_sigil_stone_t{t}");
        }

        /// <summary>Deterministically rolls 3 distinct enchant affix candidates for an equipment slot (GD-05).</summary>
        /// <remarks>
        /// REQ: docs/design/crafting.md#製造擴充.
        /// Pre: spec != null; tier and primaryElement defined; 0 &lt;= slotIndex &lt; EnchantSlotCountFor(spec.Kind).
        /// Post: returns an array of exactly EnchantChoiceCount (3) distinct candidates reproducible for identical inputs.
        /// Side effects: allocates result array.
        /// </remarks>
        public static EnchantCandidate[] RollEnchantChoices(ulong seed, EquipmentSpec spec, CraftMaterialTier tier,
            int slotIndex, Element primaryElement)
        {
            Contract.Requires(spec != null, "spec required");
            Contract.Requires(Enum.IsDefined(typeof(CraftMaterialTier), tier), "invalid tier");
            Contract.Requires(slotIndex >= 0 && slotIndex < EnchantSlotCountFor(spec.Kind), "slotIndex out of range");
            Contract.Requires(Enum.IsDefined(typeof(Element), primaryElement), "invalid primaryElement");

            var results = new EnchantCandidate[EnchantChoiceCount];
            if (spec.IsWeapon)
            {
                var rng = new Pcg32(seed ^ ((ulong)tier * 0x517CC1B727220A95UL) ^ ((ulong)(slotIndex + 1) * 0x9E3779B97F4A7C15UL), 1);
                int[] pool = { 0, 1, 2, 3, 4 };
                for (int i = 0; i < EnchantChoiceCount; i++)
                {
                    int j = i + (int)rng.NextUInt((uint)(pool.Length - i));
                    (pool[i], pool[j]) = (pool[j], pool[i]);
                    results[i] = new EnchantCandidate(new[]
                    {
                        BuildWeaponEnchantEffect(pool[i], tier, spec.Weapon.Element, spec.Kind == EquipmentKind.TwoHanded),
                    });
                }
                return results;
            }

            if (spec.Kind == EquipmentKind.Accessory)
            {
                var rng = new Pcg32(seed ^ ((ulong)(slotIndex + 1) * 0xBF58476D1CE4E5B9UL), 1);
                int mastery = AccessoryElementMasteryFor(tier);
                int resist = AccessoryResistFor(tier);

                var elemCandidate = new EnchantCandidate(
                    new[] { new EffectSpec(EffectType.MasteryMod, false, primaryElement, mastery, 0, 1) },
                    primaryElement);

                (Element s1, Element t1) = PickTwoOtherElements(primaryElement, ref rng);
                (Element s2, Element t2) = PickTwoOtherElements(primaryElement, ref rng);
                for (int guard = 0; guard < 16 && SameUnorderedPair(s1, t1, s2, t2); guard++)
                {
                    (s2, t2) = PickTwoOtherElements(primaryElement, ref rng);
                }
                if (SameUnorderedPair(s1, t1, s2, t2))
                {
                    // Deterministic fallback guaranteeing a distinct unordered pair.
                    int alt = ((int)s1 + 1) % 10;
                    if (alt == (int)primaryElement) alt = (alt + 1) % 10;
                    int alt2 = ((int)t1 + 2) % 10;
                    while (alt2 == (int)primaryElement || alt2 == alt) alt2 = (alt2 + 1) % 10;
                    s2 = (Element)alt;
                    t2 = (Element)alt2;
                }

                results[0] = elemCandidate;
                results[1] = new EnchantCandidate(new[]
                {
                    new EffectSpec(EffectType.ResistMod, false, primaryElement, resist, 0, 1),
                    new EffectSpec(EffectType.ResistMod, false, s1, resist, 0, 1),
                    new EffectSpec(EffectType.ResistMod, false, t1, resist, 0, 1),
                });
                results[2] = new EnchantCandidate(new[]
                {
                    new EffectSpec(EffectType.ResistMod, false, primaryElement, resist, 0, 1),
                    new EffectSpec(EffectType.ResistMod, false, s2, resist, 0, 1),
                    new EffectSpec(EffectType.ResistMod, false, t2, resist, 0, 1),
                });
                for (int i = results.Length - 1; i > 0; i--)
                {
                    int j = (int)rng.NextUInt((uint)(i + 1));
                    (results[i], results[j]) = (results[j], results[i]);
                }
                return results;
            }

            {
                var rng = new Pcg32(seed ^ ((ulong)tier * 0x94D049BB133111EBUL) ^ ((ulong)(slotIndex + 1) * 0x9E3779B97F4A7C15UL), 1);
                int[] pool = { 0, 1, 2, 3 };
                for (int i = 0; i < EnchantChoiceCount; i++)
                {
                    int j = i + (int)rng.NextUInt((uint)(pool.Length - i));
                    (pool[i], pool[j]) = (pool[j], pool[i]);
                    results[i] = new EnchantCandidate(new[] { BuildArmorEnchantEffect(pool[i], tier) });
                }
                return results;
            }
        }

        private static EffectSpec BuildWeaponEnchantEffect(int pick, CraftMaterialTier tier, Element weaponElement, bool isTwoHanded)
        {
            int tierBase = tier switch { CraftMaterialTier.Tier1 => 3, CraftMaterialTier.Tier2 => 6, _ => 10 };
            int mult = isTwoHanded ? 2 : 1;
            return pick switch
            {
                0 => new EffectSpec(EffectType.AccuracyMod, false, default, tierBase * mult, 0, 1),
                1 => new EffectSpec(EffectType.CritRateMod, false, default, tierBase * mult, 0, 1),
                2 => new EffectSpec(EffectType.CritDamageMod, false, default, tierBase * 2 * mult, 0, 1),
                3 => new EffectSpec(EffectType.MasteryMod, false, weaponElement, tierBase * 2 * mult, 0, 1),
                _ => new EffectSpec(EffectType.CdModPercent, true, weaponElement, -tierBase * mult, 0, 1),
            };
        }

        private static EffectSpec BuildArmorEnchantEffect(int pick, CraftMaterialTier tier)
        {
            int tierBase = tier switch { CraftMaterialTier.Tier1 => 4, CraftMaterialTier.Tier2 => 8, _ => 12 };
            return pick switch
            {
                0 => new EffectSpec(EffectType.StaggerCapacityModPercent, false, default, tierBase * 2, 0, 1),
                1 => new EffectSpec(EffectType.BlockReductionMod, false, default, tierBase, 0, 1),
                2 => new EffectSpec(EffectType.EvasionModPercent, false, default, tierBase, 0, 1),
                _ => new EffectSpec(EffectType.MoveSpeedModPercent, false, default, tierBase, 0, 1),
            };
        }

        private static (Element Second, Element Third) PickTwoOtherElements(Element primary, ref Pcg32 rng)
        {
            int secondIdx = (int)rng.NextUInt(9);
            if (secondIdx >= (int)primary) secondIdx++;
            int thirdIdx = (int)rng.NextUInt(8);
            int a = Math.Min((int)primary, secondIdx);
            int b = Math.Max((int)primary, secondIdx);
            if (thirdIdx >= a) thirdIdx++;
            if (thirdIdx >= b) thirdIdx++;
            return ((Element)secondIdx, (Element)thirdIdx);
        }

        private static bool SameUnorderedPair(Element a1, Element b1, Element a2, Element b2) =>
            (a1 == a2 && b1 == b2) || (a1 == b2 && b1 == a2);

        /// <summary>
        /// Atomically consumes one matching enchant medium from <paramref name="stock"/> and opens a 3-choice
        /// <see cref="EnchantOffer"/> for slot <paramref name="slotIndex"/> on (<paramref name="owner"/>, <paramref name="slot"/>).
        /// </summary>
        /// <remarks>
        /// REQ: docs/design/crafting.md#製造擴充 (GD-05).
        /// Pre: loadout, stock, catalog, utilities non-null; owner &gt;= 0; EquipmentSlots.IsValid(slot); slotIndex &gt;= 0; primaryElement defined.
        /// Post: true iff skill qualified, slotIndex valid, and 1 medium consumed; false sets offer = default and leaves stock and loadout unchanged.
        /// Side effects: consumes 1 enchant medium from stock on true; does not mutate loadout.
        /// </remarks>
        public static bool TryBeginEnchantChoices(EquipmentLoadout loadout, int owner, string slot, int slotIndex,
            CraftInventory stock, CraftCatalog catalog, IReadOnlyCollection<FieldUtility> utilities,
            ulong seed, Element primaryElement, out EnchantOffer offer)
        {
            Contract.Requires(loadout != null && stock != null && catalog != null && utilities != null, "valid arguments required");
            Contract.Requires(owner >= 0 && EquipmentSlots.IsValid(slot) && slotIndex >= 0, "valid owner, slot and slotIndex required");
            Contract.Requires(Enum.IsDefined(typeof(Element), primaryElement), "invalid primaryElement");

            offer = default;
            if (!SatisfiesSkill(utilities, FieldUtility.CraftEnchantLight)) return false;
            if (!loadout.TryGetEntry(owner, slot, out EquippedItem entry)) return false;
            if (!catalog.TryGetItem(entry.Item, out CraftItem item) || item.Equipment == null) return false;
            EquipmentSpec spec = item.Equipment;
            int maxSlots = EnchantSlotCountFor(spec.Kind);
            if (slotIndex >= maxSlots) return false;

            (string primaryMedium, string fallbackMedium) = EnchantMediumIdsFor(spec.Kind, item.Tier);
            string mediumToConsume = stock.Count(primaryMedium) > 0
                ? primaryMedium
                : (fallbackMedium != null && stock.Count(fallbackMedium) > 0 ? fallbackMedium : null);
            if (mediumToConsume == null) return false;

            EnchantCandidate[] candidates = RollEnchantChoices(seed, spec, item.Tier, slotIndex, primaryElement);
            bool hasExisting = false;
            EnchantCandidate existing = default;
            if (entry.Enchants != null)
            {
                for (int i = 0; i < entry.Enchants.Count; i++)
                {
                    if (entry.Enchants[i].SlotIndex != slotIndex) continue;
                    hasExisting = true;
                    existing = new EnchantCandidate(entry.Enchants[i].Effects, entry.Enchants[i].FloorElement);
                    break;
                }
            }

            if (!stock.TryExchange(new[] { new CraftStack(mediumToConsume, 1) }, Array.Empty<CraftStack>()))
                return false;

            offer = new EnchantOffer(owner, slot, slotIndex, candidates, hasExisting, existing, entry.Item);
            return true;
        }

        /// <summary>Resolves a pending <see cref="EnchantOffer"/> by applying one candidate or keeping the original affix.</summary>
        /// <remarks>
        /// REQ: docs/design/crafting.md#製造擴充 (GD-05).
        /// Pre: loadout != null; offer.Candidates != null &amp;&amp; offer.Candidates.Count &gt; 0;
        ///      KeepOriginalChoice &lt;= choiceIndex &lt; offer.Candidates.Count.
        /// Post: choiceIndex == KeepOriginalChoice returns true without mutating loadout; otherwise returns false if the
        ///       equipped item changed from offer.ItemId, or overwrites only offer.EnchantSlotIndex.
        /// Side effects: mutates loadout when applying a candidate.
        /// </remarks>
        public static bool TryCommitEnchantChoice(EquipmentLoadout loadout, in EnchantOffer offer, int choiceIndex)
        {
            Contract.Requires(loadout != null, "loadout required");
            Contract.Requires(offer.Candidates != null && offer.Candidates.Count > 0, "offer must have candidates");
            Contract.Requires(choiceIndex >= KeepOriginalChoice && choiceIndex < offer.Candidates.Count, "choiceIndex out of range");

            if (choiceIndex == KeepOriginalChoice)
            {
                return true;
            }

            if (!string.IsNullOrEmpty(offer.ItemId))
            {
                if (!loadout.TryGetEntry(offer.Owner, offer.EquipmentSlot, out EquippedItem current) ||
                    !string.Equals(current.Item, offer.ItemId, StringComparison.Ordinal))
                {
                    return false;
                }
            }

            EnchantCandidate chosen = offer.Candidates[choiceIndex];
            return loadout.TryEnchantSlot(offer.Owner, offer.EquipmentSlot, offer.EnchantSlotIndex,
                chosen.Effects, chosen.FloorElement);
        }

        /// <summary>
        /// Atomically consumes one matching enchant medium from <paramref name="stock"/> and overwrites independent enchant slot
        /// <paramref name="slotIndex"/> on the item equipped in (<paramref name="owner"/>, <paramref name="slot"/>).
        /// </summary>
        /// <remarks>
        /// REQ: docs/design/crafting.md#製造擴充.
        /// Pre: loadout, stock, catalog, utilities non-null; owner &gt;= 0; EquipmentSlots.IsValid(slot); slotIndex &gt;= 0; primaryElement defined.
        /// Post: true iff skill qualified, slotIndex valid for item kind, and 1 medium consumed; false leaves stock and loadout unchanged.
        /// Side effects: mutates stock and loadout on success.
        /// </remarks>
        public static bool TryEnchantEquippedSlot(EquipmentLoadout loadout, int owner, string slot, int slotIndex,
            CraftInventory stock, CraftCatalog catalog, IReadOnlyCollection<FieldUtility> utilities,
            ulong seed, Element primaryElement)
        {
            Contract.Requires(loadout != null && stock != null && catalog != null && utilities != null, "valid arguments required");
            Contract.Requires(owner >= 0 && EquipmentSlots.IsValid(slot) && slotIndex >= 0, "valid owner, slot and slotIndex required");
            Contract.Requires(Enum.IsDefined(typeof(Element), primaryElement), "invalid primaryElement");
            if (!SatisfiesSkill(utilities, FieldUtility.CraftEnchantLight)) return false;
            if (!loadout.TryGetEntry(owner, slot, out EquippedItem entry)) return false;
            if (!catalog.TryGetItem(entry.Item, out CraftItem item) || item.Equipment == null) return false;
            EquipmentSpec spec = item.Equipment;
            int maxSlots = EnchantSlotCountFor(spec.Kind);
            if (slotIndex >= maxSlots) return false;

            (string primaryMedium, string fallbackMedium) = EnchantMediumIdsFor(spec.Kind, item.Tier);
            string mediumToConsume = stock.Count(primaryMedium) > 0
                ? primaryMedium
                : (fallbackMedium != null && stock.Count(fallbackMedium) > 0 ? fallbackMedium : null);
            if (mediumToConsume == null) return false;

            IReadOnlyList<EffectSpec> rolled;
            Element? floor = null;
            if (spec.IsWeapon)
            {
                rolled = new[] { RollWeaponEnchant(seed, item.Tier, spec.Weapon.Element, spec.Kind == EquipmentKind.TwoHanded, slotIndex) };
            }
            else if (spec.Kind == EquipmentKind.Accessory)
            {
                AccessoryEnchantResult acc = RollAccessoryEnchant(seed, slotIndex, primaryElement, item.Tier);
                rolled = acc.Effects;
                floor = acc.ElementFloor100;
            }
            else
            {
                rolled = new[] { RollArmorEnchant(seed, item.Tier, slotIndex) };
            }

            if (!stock.TryExchange(new[] { new CraftStack(mediumToConsume, 1) }, Array.Empty<CraftStack>()))
                return false;
            return loadout.TryEnchantSlot(owner, slot, slotIndex, rolled, floor);
        }
    }
}
