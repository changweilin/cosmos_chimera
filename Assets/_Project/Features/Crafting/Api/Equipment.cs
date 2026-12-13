using System;
using System.Collections.Generic;
using System.IO;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Newtonsoft.Json.Linq;

namespace Cosmimera.Crafting
{
    /// <summary>Saved equipment slot ids and the pre-D0-U3 migration (docs/design/crafting.md#穿戴與數值).</summary>
    /// <remarks>Pre: none. Post: constants. Side effects: none.</remarks>
    public static class EquipmentSlots
    {
        /// <summary>Main hand: one- or two-handed weapon.</summary>
        public const string MainHand = "main_hand";
        /// <summary>Off hand: one-handed weapon (dual wield) or shield; empty while a two-handed weapon is held.</summary>
        public const string OffHand = "off_hand";
        /// <summary>Head armor (helmet).</summary>
        public const string Head = "head";
        /// <summary>Upper-body armor.</summary>
        public const string Upper = "upper";
        /// <summary>Hand armor (gloves).</summary>
        public const string Hands = "hands";
        /// <summary>Lower-body armor.</summary>
        public const string Lower = "lower";
        /// <summary>Accessory.</summary>
        public const string Accessory = "accessory";

        /// <summary>All slots in display order.</summary>
        /// <remarks>Pre: none. Post: seven distinct ids. Side effects: none.</remarks>
        public static IReadOnlyList<string> All { get; } = Array.AsReadOnly(new[] { MainHand, OffHand, Head, Upper, Hands, Lower, Accessory });

        /// <summary>Whether <paramref name="slot"/> is a current slot id.</summary>
        /// <remarks>Pre: none. Post: true iff one of <see cref="All"/>. Side effects: none.</remarks>
        public static bool IsValid(string slot) =>
            slot == MainHand || slot == OffHand || slot == Head || slot == Upper || slot == Hands || slot == Lower || slot == Accessory;

        /// <summary>Maps a save-format ≤8 slot to its current slot (weapon → main hand, armor → upper).</summary>
        /// <remarks>
        /// REQ: crafting.md#穿戴與數值 舊存檔遷移.
        /// Pre: none. Post: a current slot id for weapon/armor/accessory; null for anything else. Side effects: none.
        /// </remarks>
        public static string MigrateLegacy(string slot)
        {
            switch (slot)
            {
                case "weapon": return MainHand;
                case "armor": return Upper;
                case "accessory": return Accessory;
                default: return null;
            }
        }
    }

    /// <summary>How a species may hold its hands (crafting.md#穿戴與數值).</summary>
    public enum GripMode
    {
        /// <summary>One two-handed weapon.</summary>
        TwoHanded,
        /// <summary>Two alternating one-handed weapons.</summary>
        DualWield,
        /// <summary>One one-handed weapon and a shield.</summary>
        OneHandShield,
    }

    /// <summary>What an equipment item is and therefore which slots accept it.</summary>
    public enum EquipmentKind
    {
        /// <summary>Main or off hand.</summary>
        OneHanded,
        /// <summary>Main hand; occupies the off hand too.</summary>
        TwoHanded,
        /// <summary>Off hand.</summary>
        Shield,
        /// <summary>Head armor (helmet).</summary>
        Head,
        /// <summary>Upper-body armor.</summary>
        Upper,
        /// <summary>Hand armor (gloves).</summary>
        Hands,
        /// <summary>Lower-body armor.</summary>
        Lower,
        /// <summary>Accessory.</summary>
        Accessory,
    }

    /// <summary>One independent enchant slot persisted on an equipped item (armor 0..1, weapon 0..3, accessory 0..7).</summary>
    /// <remarks>Pre: valid slotIndex and non-null effects. Post: immutable. Side effects: none.</remarks>
    public readonly struct EquippedEnchantSlot
    {
        /// <summary>Creates one persisted enchant slot.</summary>
        /// <remarks>Pre: 0 &lt;= slotIndex &lt; CraftingExpansionRules.MaxEnchantSlots; effects non-null. Post: copies effects into an immutable list. Side effects: allocates.</remarks>
        public EquippedEnchantSlot(int slotIndex, IReadOnlyList<EffectSpec> effects, Element? floorElement = null)
        {
            Contract.Requires(slotIndex >= 0 && slotIndex < CraftingExpansionRules.MaxEnchantSlots, "slotIndex out of range");
            Contract.Requires(effects != null, "effects required");
            Contract.Requires(floorElement == null || Enum.IsDefined(typeof(Element), floorElement.Value), "invalid floorElement");
            SlotIndex = slotIndex;
            FloorElement = floorElement;
            var copy = new EffectSpec[effects.Count];
            for (int i = 0; i < effects.Count; i++) copy[i] = effects[i];
            Effects = Array.AsReadOnly(copy);
        }

        /// <summary>Zero-based enchant slot index.</summary>
        /// <remarks>Pre: none. Post: 0..MaxEnchantSlots-1. Side effects: none.</remarks>
        public int SlotIndex { get; }
        /// <summary>Affixes rolled into this slot (1 for weapon/armor/elemental accessory; 3 for resist accessory).</summary>
        /// <remarks>Pre: constructed entry. Post: immutable non-null list. Side effects: none.</remarks>
        public IReadOnlyList<EffectSpec> Effects { get; }
        /// <summary>Optional 100% elemental mastery floor granted by an accessory elemental enchant.</summary>
        /// <remarks>Pre: none. Post: null or defined Element. Side effects: none.</remarks>
        public Element? FloorElement { get; }

        /// <summary>Creates an enchant slot from persistence-safe <see cref="CreatureAffixEffect"/> entries.</summary>
        /// <remarks>Pre: valid slotIndex; effects non-null. Post: immutable slot with matching EffectSpecs. Side effects: allocates.</remarks>
        public static EquippedEnchantSlot FromAffixEffects(int slotIndex, IReadOnlyList<CreatureAffixEffect> effects, Element? floorElement = null)
        {
            Contract.Requires(effects != null, "effects required");
            var specs = new EffectSpec[effects.Count];
            for (int i = 0; i < effects.Count; i++)
            {
                CreatureAffixEffect e = effects[i];
                specs[i] = new EffectSpec(e.Type, e.AnyElement, e.Element, e.Delta, 0, 1);
            }
            return new EquippedEnchantSlot(slotIndex, specs, floorElement);
        }

        /// <summary>Exports this slot's effects as persistence-safe <see cref="CreatureAffixEffect"/> entries.</summary>
        /// <remarks>Pre: constructed slot. Post: non-null array of valid CreatureAffixEffect entries. Side effects: allocates.</remarks>
        public CreatureAffixEffect[] ToAffixEffects()
        {
            if (Effects == null || Effects.Count == 0) return Array.Empty<CreatureAffixEffect>();
            var list = new List<CreatureAffixEffect>(Effects.Count);
            for (int i = 0; i < Effects.Count; i++)
            {
                EffectSpec e = Effects[i];
                if (CreatureAffixEffect.IsValid(e.Type, e.AnyElement, e.Element, e.Delta))
                    list.Add(new CreatureAffixEffect(e.Type, e.AnyElement, e.Element, e.Delta));
            }
            return list.ToArray();
        }
    }

    /// <summary>One persistent equipment slot; owner zero is the player, other owners are owned-creature instance ids.</summary>
    /// <remarks>Pre: valid owner, slot and item. Post: immutable. Side effects: none.</remarks>
    public readonly struct EquippedItem
    {
        /// <summary>Default maximum durability when an equipment item is newly equipped or migrated from save v1–v28.</summary>
        /// <remarks>Pre: none. Post: constant 100. Side effects: none.</remarks>
        public const int DefaultMaxDurability = 100;

        private static readonly IReadOnlyList<EquippedEnchantSlot> EmptyEnchants = Array.AsReadOnly(Array.Empty<EquippedEnchantSlot>());

        /// <summary>Creates a saved equipment assignment.</summary>
        /// <remarks>Pre: owner nonnegative; EquipmentSlots.IsValid(slot); item valid id. Post: arguments retained, full durability, no enchants. Side effects: none.</remarks>
        public EquippedItem(int owner, string slot, string item)
            : this(owner, slot, item, ItemLook.Default(item, 0), DefaultMaxDurability, DefaultMaxDurability, null)
        {
        }

        /// <summary>Creates a saved equipment assignment for one concrete copy.</summary>
        /// <remarks>
        /// REQ: docs/design/gear-looks.md#外觀與數值.
        /// Pre: as the three-argument constructor; look constructed. Post: arguments retained, full durability, no enchants. Side effects: none.
        /// </remarks>
        public EquippedItem(int owner, string slot, string item, ItemLook look)
            : this(owner, slot, item, look, DefaultMaxDurability, DefaultMaxDurability, null)
        {
        }

        /// <summary>Creates a saved equipment assignment with explicit durability and independent enchant slots (D0-U4).</summary>
        /// <remarks>
        /// REQ: docs/design/crafting.md#製造擴充.
        /// Pre: owner nonnegative; EquipmentSlots.IsValid(slot); item valid id; look constructed; maxDurability >= 1; 0 &lt;= durability &lt;= maxDurability.
        /// Post: immutable assignment with sorted unique enchant slots. Side effects: allocates if enchants non-empty.
        /// </remarks>
        public EquippedItem(int owner, string slot, string item, ItemLook look, int durability, int maxDurability,
            IReadOnlyList<EquippedEnchantSlot> enchants = null)
        {
            Contract.Requires(owner >= 0 && EquipmentSlots.IsValid(slot) && CraftInventory.ValidId(item), "invalid equipment assignment");
            Contract.Requires(CraftInventory.ValidId(look.Origin.PlanetTypeId), "look must be constructed");
            Contract.Requires(maxDurability >= 1, "maxDurability must be >= 1");
            Contract.Requires(durability >= 0 && durability <= maxDurability, "durability out of range");
            Owner = owner;
            Slot = slot;
            Item = item;
            Look = look;
            Durability = durability;
            MaxDurability = maxDurability;
            if (enchants == null || enchants.Count == 0)
            {
                Enchants = EmptyEnchants;
            }
            else
            {
                var list = new List<EquippedEnchantSlot>(enchants.Count);
                var seen = new HashSet<int>();
                for (int i = 0; i < enchants.Count; i++)
                {
                    Contract.Requires(seen.Add(enchants[i].SlotIndex), "duplicate enchant slot index");
                    list.Add(enchants[i]);
                }
                list.Sort((a, b) => a.SlotIndex.CompareTo(b.SlotIndex));
                Enchants = list.AsReadOnly();
            }
        }
        /// <summary>Player zero or owned-creature instance id.</summary>
        /// <remarks>Pre: none. Post: nonnegative. Side effects: none.</remarks>
        public int Owner { get; }
        /// <summary>Equipment slot id.</summary>
        /// <remarks>Pre: constructed entry. Post: EquipmentSlots.IsValid. Side effects: none.</remarks>
        public string Slot { get; }
        /// <summary>Equipped item, reserved outside the material bag.</summary>
        /// <remarks>Pre: constructed entry. Post: valid id. Side effects: none.</remarks>
        public string Item { get; }
        /// <summary>Look of the equipped copy (ItemLook.Default(Item, 0) for assignments saved before looks existed).</summary>
        /// <remarks>Pre: constructed entry. Post: constructed look. Side effects: none.</remarks>
        public ItemLook Look { get; }
        /// <summary>Current durability (0..MaxDurability); 0 means broken (slot kept, bonuses disabled until repaired).</summary>
        /// <remarks>Pre: constructed entry. Post: 0..MaxDurability. Side effects: none.</remarks>
        public int Durability { get; }
        /// <summary>Maximum durability (&gt;= 1).</summary>
        /// <remarks>Pre: constructed entry. Post: &gt;= 1. Side effects: none.</remarks>
        public int MaxDurability { get; }
        /// <summary>Whether durability has reached zero (bonuses disabled until repaired).</summary>
        /// <remarks>Pre: constructed entry. Post: true iff Durability == 0 and MaxDurability &gt; 0. Side effects: none.</remarks>
        public bool IsBroken => MaxDurability > 0 && Durability <= 0;
        /// <summary>Independent enchant slots stored on this equipped copy.</summary>
        /// <remarks>Pre: constructed entry. Post: non-null immutable list sorted by SlotIndex. Side effects: none.</remarks>
        public IReadOnlyList<EquippedEnchantSlot> Enchants { get; }

        /// <summary>Returns a copy with durability set to <paramref name="durability"/> clamped to 0..MaxDurability.</summary>
        /// <remarks>Pre: constructed entry. Post: Durability clamped to 0..MaxDurability. Side effects: none.</remarks>
        public EquippedItem WithDurability(int durability)
        {
            int max = MaxDurability > 0 ? MaxDurability : DefaultMaxDurability;
            int clamped = durability < 0 ? 0 : (durability > max ? max : durability);
            return new EquippedItem(Owner, Slot, Item, Look, clamped, max, Enchants);
        }

        /// <summary>Returns a copy with only enchant slot <paramref name="slotIndex"/> overwritten.</summary>
        /// <remarks>Pre: constructed entry; 0 &lt;= slotIndex &lt; MaxEnchantSlots; effects non-null. Post: other enchant slots untouched. Side effects: allocates.</remarks>
        public EquippedItem WithEnchant(int slotIndex, IReadOnlyList<EffectSpec> effects, Element? floorElement = null)
        {
            Contract.Requires(slotIndex >= 0 && slotIndex < CraftingExpansionRules.MaxEnchantSlots, "slotIndex out of range");
            Contract.Requires(effects != null, "effects required");
            var next = new List<EquippedEnchantSlot>((Enchants?.Count ?? 0) + 1);
            if (Enchants != null)
            {
                for (int i = 0; i < Enchants.Count; i++)
                {
                    if (Enchants[i].SlotIndex != slotIndex) next.Add(Enchants[i]);
                }
            }
            if (effects.Count > 0 || floorElement.HasValue)
            {
                next.Add(new EquippedEnchantSlot(slotIndex, effects, floorElement));
            }
            int max = MaxDurability > 0 ? MaxDurability : DefaultMaxDurability;
            return new EquippedItem(Owner, Slot, Item, Look, Durability, max, next);
        }
    }

    /// <summary>Equipment bonuses supplied by crafting data.</summary>
    /// <remarks>
    /// Pre: parsed through CraftCatalog. Post: immutable; player modifiers bounded and creature effects non-instant;
    /// weapons carry a profile and no player modifiers (the player only takes defensive and elemental effects).
    /// Side effects: none.
    /// </remarks>
    public sealed class EquipmentSpec
    {
        internal EquipmentSpec(JToken json)
        {
            Kind = ParseKind((string)json["kind"]);
            Target = (string)json["target"];
            if (Target != "player" && Target != "creature" && Target != "both")
                throw new InvalidDataException("Invalid equipment target");
            PlayerHpPercent = ReadDelta(json["player"], "max_hp_percent", 0, 100);
            PlayerSpeedPercent = ReadDelta(json["player"], "move_speed_percent", -50, 100);
            PlayerRollPercent = ReadDelta(json["player"], "roll_cooldown_percent", -50, 100);
            PlayerYinDefence = ReadOptional(json["player"], "yin_defense", 0, MaxPlayerDefence);
            PlayerYangDefence = ReadOptional(json["player"], "yang_defense", 0, MaxPlayerDefence);
            IsWeapon = Kind == EquipmentKind.OneHanded || Kind == EquipmentKind.TwoHanded;
            if (IsWeapon != (json["weapon"] != null)) throw new InvalidDataException("Weapon data must match a weapon kind");
            // Optional: an ordinary shield omits shield_type (crafting.md#製造擴充, Q-A41).
            string shieldTypeId = (string)json["shield_type"];
            if (shieldTypeId != null)
            {
                if (Kind != EquipmentKind.Shield) throw new InvalidDataException("Only a shield takes shield_type");
                HasShieldType = true;
                ShieldType = ParseShieldType(shieldTypeId);
            }
            if (IsWeapon)
            {
                JToken w = json["weapon"];
                WeaponRange range = w["range"] == null ? WeaponRange.Melee : ParseWeaponRange((string)w["range"]);
                WeaponPolarity polarity = w["polarity"] == null ? WeaponPolarity.Balanced : ParseWeaponPolarity((string)w["polarity"]);
                // Optional: drafts before the weapon-type table carry only range/polarity; looks then use the kind's generic shape.
                string typeId = (string)w["weapon_type"];
                if (typeId != null)
                {
                    WeaponType type = ParseWeaponType(typeId);
                    WeaponTypeSpec typeSpec = CraftingExpansionRules.GetWeaponTypeSpec(type);
                    if (typeSpec.IsTwoHanded != (Kind == EquipmentKind.TwoHanded))
                        throw new InvalidDataException("Weapon type hands must match the weapon kind: " + typeId);
                    if (typeSpec.Range != range) throw new InvalidDataException("Weapon type range must match the weapon range: " + typeId);
                    HasWeaponType = true;
                    WeaponType = type;
                }

                WeaponAnimGroup animGroup = HasWeaponType
                    ? CraftingExpansionRules.AnimGroupFor(WeaponType)
                    : CraftingExpansionRules.FallbackAnimGroup(Kind, range);
                Weapon = new WeaponProfile(ParseElement((string)w["element"]), ReadDelta(w, "element_mastery", 0, 100),
                    ReadDelta(w, "power_permille", 1, DamageModel.MaxWeaponPermille), ReadDelta(w, "speed_permille", 100, 10000),
                    range, polarity, default, animGroup,
                    HasWeaponType ? CraftingExpansionRules.WeaponTraitFor(WeaponType) : WeaponTrait.None);
            }
            if (!(json["creature_effects"] is JArray effects) || effects.Count > EffectBook.MaxEquipmentEffects)
                throw new InvalidDataException($"Equipment requires at most {EffectBook.MaxEquipmentEffects} effects");
            var list = new List<EffectSpec>();
            foreach (JToken effect in effects)
            {
                if (!(effect is JObject) || (effect["max_stacks"] != null && (int)effect["max_stacks"] != 1))
                    throw new InvalidDataException("Equipment modifiers do not stack");
                EffectType type;
                switch ((string)effect["type"])
                {
                    case "mastery_mod": type = EffectType.MasteryMod; break;
                    case "resist_mod": type = EffectType.ResistMod; break;
                    case "cd_mod_percent": type = EffectType.CdModPercent; break;
                    case "evasion_mod_percent": type = EffectType.EvasionModPercent; break;
                    case "move_speed_mod_percent": type = EffectType.MoveSpeedModPercent; break;
                    case "range_mod_percent": type = EffectType.RangeModPercent; break;
                    case "accuracy_mod": type = EffectType.AccuracyMod; break;
                    case "crit_rate_mod": type = EffectType.CritRateMod; break;
                    case "crit_damage_mod": type = EffectType.CritDamageMod; break;
                    case "stagger_capacity_mod_percent": type = EffectType.StaggerCapacityModPercent; break;
                    case "block_reduction_mod": type = EffectType.BlockReductionMod; break;
                    default: throw new InvalidDataException("Equipment effect must be a continuous modifier");
                }
                int delta = ReadDelta(effect["params"], "delta", -100, 100);
                string elementId = (string)effect["params"]?["element"];
                Element element = default;
                bool any = elementId == "any";
                if (type == EffectType.MasteryMod || type == EffectType.ResistMod || type == EffectType.CdModPercent)
                {
                    if (any && type != EffectType.CdModPercent) throw new InvalidDataException("Only cooldown accepts any element");
                    if (!any) element = ParseElement(elementId);
                }
                list.Add(new EffectSpec(type, any, element, delta, 0, 1));
            }
            CreatureEffects = list.AsReadOnly();
        }

        private static EquipmentKind ParseKind(string id)
        {
            switch (id)
            {
                case "one_handed": return EquipmentKind.OneHanded;
                case "two_handed": return EquipmentKind.TwoHanded;
                case "shield": return EquipmentKind.Shield;
                case "head": return EquipmentKind.Head;
                case "upper": return EquipmentKind.Upper;
                case "hands": return EquipmentKind.Hands;
                case "lower": return EquipmentKind.Lower;
                case "accessory": return EquipmentKind.Accessory;
                default: throw new InvalidDataException("Invalid equipment kind: " + id);
            }
        }

        private static Element ParseElement(string id)
        {
            if (id == null || !Enum.TryParse(id, true, out Element element) || id != element.ToString().ToLowerInvariant() ||
                !Enum.IsDefined(typeof(Element), element)) throw new InvalidDataException("Invalid equipment element");
            return element;
        }

        private static WeaponRange ParseWeaponRange(string id) => id switch
        {
            "melee" => WeaponRange.Melee,
            "ranged" => WeaponRange.Ranged,
            _ => throw new InvalidDataException("Invalid weapon range: " + id),
        };

        // REQ: crafting.md#武器數值模型 — ids as in Data/creature-grip-anims (weapon_types).
        private static WeaponType ParseWeaponType(string id) => id switch
        {
            "dagger_claw" => WeaponType.DaggerClaw,
            "sword_1h" => WeaponType.SwordScimitar,
            "axe_1h" => WeaponType.HandAxe,
            "mace_1h" => WeaponType.Mace,
            "twinblade_staff" => WeaponType.TwinbladeStaff,
            "spear_halberd" => WeaponType.SpearHalberd,
            "greatsword" => WeaponType.Greatsword,
            "greataxe_hammer" => WeaponType.GreataxeHammer,
            "thrown_shuriken" => WeaponType.ThrowingBlade,
            "hand_crossbow" => WeaponType.HandCrossbow,
            "wand_gun" => WeaponType.WandPistol,
            "javelin" => WeaponType.Javelin,
            "repeater_bow" => WeaponType.RepeatingCrossbow,
            "longbow" => WeaponType.Longbow,
            "magic_staff" => WeaponType.Staff,
            "heavy_crossbow_cannon" => WeaponType.HeavyCrossbowCannon,
            "fist_katar" => WeaponType.FistKatar,
            "flail" => WeaponType.Flail,
            "sickle_chain" => WeaponType.SickleChain,
            "scythe" => WeaponType.Scythe,
            "boomerang_chakram" => WeaponType.BoomerangChakram,
            "sling" => WeaponType.Sling,
            "blowgun" => WeaponType.Blowgun,
            "harpoon_gun" => WeaponType.HarpoonGun,
            "war_banner" => WeaponType.WarBanner,
            _ => throw new InvalidDataException("Invalid weapon type: " + id),
        };

        private static ShieldType ParseShieldType(string id) => id switch
        {
            "spiked" => ShieldType.Spiked,
            "mirror" => ShieldType.Mirror,
            "pavise" => ShieldType.Pavise,
            "grimoire" => ShieldType.Grimoire,
            _ => throw new InvalidDataException("Invalid shield type: " + id),
        };

        private static WeaponPolarity ParseWeaponPolarity(string id) => id switch
        {
            "balanced" => WeaponPolarity.Balanced,
            "yin" => WeaponPolarity.Yin,
            "yang" => WeaponPolarity.Yang,
            _ => throw new InvalidDataException("Invalid weapon polarity: " + id),
        };

        // Defence keys came after the first item drafts; absent means the item adds no defence.
        private static int ReadOptional(JToken value, string name, int min, int max)
        {
            return value?[name] == null ? 0 : ReadDelta(value, name, min, max);
        }

        private static int ReadDelta(JToken value, string name, int min, int max)
        {
            JToken field = value?[name];
            if (field?.Type != JTokenType.Integer || (long)field < min || (long)field > max)
                throw new InvalidDataException("Equipment modifier out of range: " + name);
            return (int)field;
        }

        /// <summary>Item kind.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public EquipmentKind Kind { get; }
        /// <summary>Eligible wearer category.</summary>
        /// <remarks>Pre: none. Post: player/creature/both; never player for weapons. Side effects: none.</remarks>
        public string Target { get; }
        /// <summary>Whether this is a one- or two-handed weapon.</summary>
        /// <remarks>Pre: none. Post: true iff Kind is OneHanded or TwoHanded. Side effects: none.</remarks>
        public bool IsWeapon { get; }
        /// <summary>Weapon base numbers; meaningless unless IsWeapon.</summary>
        /// <remarks>Pre: none. Post: constructed iff IsWeapon. Side effects: none.</remarks>
        public WeaponProfile Weapon { get; }
        /// <summary>Whether the data names a weapon type (crafting.md#武器數值模型).</summary>
        /// <remarks>Pre: none. Post: false for non-weapons; false for weapons whose data omits weapon_type. Side effects: none.</remarks>
        public bool HasWeaponType { get; }
        /// <summary>Named weapon type; meaningless unless HasWeaponType.</summary>
        /// <remarks>Pre: none. Post: when HasWeaponType, its hands match Kind and its range matches Weapon.Range. Side effects: none.</remarks>
        public WeaponType WeaponType { get; }
        /// <summary>Whether the data names a special shield type (crafting.md#製造擴充).</summary>
        /// <remarks>Pre: none. Post: false unless Kind is Shield and the data carries shield_type. Side effects: none.</remarks>
        public bool HasShieldType { get; }
        /// <summary>Special shield type; meaningless unless HasShieldType.</summary>
        /// <remarks>Pre: none. Post: defined when HasShieldType. Side effects: none.</remarks>
        public ShieldType ShieldType { get; }
        /// <summary>Player maximum HP bonus in percent.</summary>
        /// <remarks>Pre: none. Post: 0..100; 0 for weapons. Side effects: none.</remarks>
        public int PlayerHpPercent { get; }
        /// <summary>Player movement bonus in percent.</summary>
        /// <remarks>Pre: none. Post: -50..100; 0 for weapons. Side effects: none.</remarks>
        public int PlayerSpeedPercent { get; }
        /// <summary>Player roll cooldown modifier in percent.</summary>
        /// <remarks>Pre: none. Post: -50..100; 0 for weapons. Side effects: none.</remarks>
        public int PlayerRollPercent { get; }
        /// <summary>Upper bound of one item's player defence points (data contract, not a balance target).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int MaxPlayerDefence = 1000;
        /// <summary>Player yin defence points added on top of the level base (combat.md#玩家角色的守).</summary>
        /// <remarks>Pre: none. Post: 0..MaxPlayerDefence; 0 for weapons. Side effects: none.</remarks>
        public int PlayerYinDefence { get; }
        /// <summary>Player yang defence points added on top of the level base (combat.md#玩家角色的守).</summary>
        /// <remarks>Pre: none. Post: 0..MaxPlayerDefence; 0 for weapons. Side effects: none.</remarks>
        public int PlayerYangDefence { get; }
        /// <summary>Permanent creature modifiers, applied independently of partner traits.</summary>
        /// <remarks>Pre: none. Post: immutable non-instant effects. Side effects: none.</remarks>
        public IReadOnlyList<EffectSpec> CreatureEffects { get; }
        /// <summary>Number of permanent creature modifier entries on this item.</summary>
        /// <remarks>Pre: none. Post: nonnegative. Side effects: none.</remarks>
        public int CreatureEffectCount => CreatureEffects.Count;

        /// <summary>Whether an owner category may wear this item (player-only equipment: owner == 0).</summary>
        /// <remarks>Pre: owner nonnegative. Post: true iff owner == 0. Side effects: none.</remarks>
        public bool Allows(int owner)
        {
            Contract.Requires(owner >= 0, "owner nonnegative");
            return owner == 0;
        }

        /// <summary>Whether <paramref name="slot"/> accepts this kind.</summary>
        /// <remarks>Pre: none. Post: main hand ← one/two-handed; off hand ← one-handed/shield; head/upper/hands/lower/accessory ← same name. Side effects: none.</remarks>
        public bool Fits(string slot)
        {
            switch (Kind)
            {
                case EquipmentKind.OneHanded: return slot == EquipmentSlots.MainHand || slot == EquipmentSlots.OffHand;
                case EquipmentKind.TwoHanded: return slot == EquipmentSlots.MainHand;
                case EquipmentKind.Shield: return slot == EquipmentSlots.OffHand;
                case EquipmentKind.Head: return slot == EquipmentSlots.Head;
                case EquipmentKind.Upper: return slot == EquipmentSlots.Upper;
                case EquipmentKind.Hands: return slot == EquipmentSlots.Hands;
                case EquipmentKind.Lower: return slot == EquipmentSlots.Lower;
                default: return slot == EquipmentSlots.Accessory;
            }
        }
    }

    /// <summary>Persistent equipment; equipped copies are held outside crafting stock so recipes cannot consume them.</summary>
    /// <remarks>Pre: single-threaded lobby access; caller validates creature ownership. Post: one item per owner/slot, at most five per owner. Side effects: instance and bag mutation.</remarks>
    public sealed class EquipmentLoadout
    {
        private readonly List<EquippedItem> _entries = new List<EquippedItem>();
        /// <summary>Copies assignments in owner and slot order.</summary>
        /// <remarks>Pre: none. Post: immutable independent snapshot. Side effects: allocates.</remarks>
        public IReadOnlyList<EquippedItem> Snapshot()
        {
            var result = new List<EquippedItem>(_entries);
            result.Sort((a, b) => a.Owner != b.Owner ? a.Owner.CompareTo(b.Owner) : string.CompareOrdinal(a.Slot, b.Slot));
            return result.AsReadOnly();
        }
        /// <summary>Restores saved assignments without consulting current content, retaining retired item ids.</summary>
        /// <remarks>Pre: entries non-null, valid constructed entries with unique owner/slot. Post: copies assignments or fails before mutation. Side effects: replaces assignments.</remarks>
        public void Restore(IReadOnlyList<EquippedItem> entries)
        {
            Contract.Requires(entries != null, "entries required");
            var copy = new List<EquippedItem>();
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (EquippedItem entry in entries)
            {
                Contract.Requires(entry.Owner >= 0 && EquipmentSlots.IsValid(entry.Slot) && CraftInventory.ValidId(entry.Item), "invalid entry");
                Contract.Requires(keys.Add(entry.Owner + ":" + entry.Slot), "duplicate equipment slot");
                copy.Add(entry);
            }
            _entries.Clear(); _entries.AddRange(copy);
        }

        /// <summary>Item in an owner's slot, or null.</summary>
        /// <remarks>Pre: owner nonnegative; slot valid. Post: null iff empty. Side effects: none.</remarks>
        public string ItemIn(int owner, string slot)
        {
            Contract.Requires(owner >= 0 && EquipmentSlots.IsValid(slot), "valid owner and slot required");
            int index = _entries.FindIndex(e => e.Owner == owner && e.Slot == slot);
            return index < 0 ? null : _entries[index].Item;
        }

        /// <summary>Equips one bag item into <paramref name="slot"/>, returning every displaced item to the bag atomically.</summary>
        /// <remarks>
        /// REQ: crafting.md#穿戴與數值 — a two-handed weapon occupies both hands; the resulting hands must match one of
        /// <paramref name="grips"/> (pass <see cref="EquipmentRules.PlayerGrips"/> for the player).
        /// REQ: gear-looks.md#外觀與數值 — the player picks which copy (and so which look) to wear.
        /// Pre: owner nonnegative; id, slot, grips, catalog and inventory non-null; copy is -1 (newest copy) or a valid copy index.
        /// Post: false leaves bag and equipment unchanged (unknown/unfit item, wrong wearer, grip not allowed, full bag, no copy);
        ///       true moves the chosen copy (with its look) out of the bag and puts the displaced copies (the slot's item; both
        ///       hands for a two-handed weapon; the two-handed weapon when filling the off hand) back with their looks.
        /// Side effects: mutates both on success.
        /// </remarks>
        public bool TryEquip(int owner, string id, string slot, IReadOnlyCollection<GripMode> grips, CraftCatalog catalog,
            CraftInventory inventory, int copy = -1)
        {
            Contract.Requires(owner >= 0 && id != null && slot != null && grips != null && catalog != null && inventory != null,
                "valid arguments required");
            if (!catalog.TryGetItem(id, out CraftItem item) || item.Equipment == null || !item.Equipment.Allows(owner) ||
                !item.Equipment.Fits(slot)) return false;
            int held = inventory.Count(id);
            Contract.Requires(copy >= -1 && copy < Math.Max(held, 1), "copy index out of range");
            if (held == 0) return false;
            // The newest copy is O(1) to take; picking an old untagged copy pins the untagged copies above it.
            if (copy < 0) copy = held - 1;
            var displaced = new List<string>();
            string main = ItemIn(owner, EquipmentSlots.MainHand), off = ItemIn(owner, EquipmentSlots.OffHand);
            string newMain = main, newOff = off;
            // Holds the slots whose copies go back to the bag, so each returns with its own look.
            if (slot == EquipmentSlots.MainHand)
            {
                if (main != null) displaced.Add(EquipmentSlots.MainHand);
                newMain = id;
                if (item.Equipment.Kind == EquipmentKind.TwoHanded && off != null) { displaced.Add(EquipmentSlots.OffHand); newOff = null; }
            }
            else if (slot == EquipmentSlots.OffHand)
            {
                if (off != null) displaced.Add(EquipmentSlots.OffHand);
                newOff = id;
                if (main != null && KindOf(main, catalog) == EquipmentKind.TwoHanded) { displaced.Add(EquipmentSlots.MainHand); newMain = null; }
            }
            else
            {
                if (ItemIn(owner, slot) != null) displaced.Add(slot);
            }
            if (EquipmentRules.RequiredGrips(KindOf(newMain, catalog), KindOf(newOff, catalog)) is GripMode[] required &&
                !AnyAllowed(required, grips)) return false;
            var puts = new List<ItemCopy>(displaced.Count);
            foreach (string slotOf in displaced) puts.Add(new ItemCopy(EntryIn(owner, slotOf).Item, EntryIn(owner, slotOf).Look));
            if (!inventory.TryMoveCopies(id, copy, puts, out ItemLook look)) return false;
            _entries.RemoveAll(e => e.Owner == owner && (e.Slot == slot ||
                (e.Slot == EquipmentSlots.MainHand && newMain == null) || (e.Slot == EquipmentSlots.OffHand && newOff == null)));
            _entries.Add(new EquippedItem(owner, slot, id, look));
            return true;
        }

        /// <summary>Equipped entry (item and look) in an owner's slot.</summary>
        /// <remarks>Pre: owner nonnegative; slot valid. Post: false iff the slot is empty. Side effects: none.</remarks>
        public bool TryGetEntry(int owner, string slot, out EquippedItem entry)
        {
            Contract.Requires(owner >= 0 && EquipmentSlots.IsValid(slot), "valid owner and slot required");
            int index = _entries.FindIndex(e => e.Owner == owner && e.Slot == slot);
            entry = index < 0 ? default : _entries[index];
            return index >= 0;
        }

        /// <summary>Returns one equipped copy (with its look) to stock, refusing full stacks without removing equipment.</summary>
        /// <remarks>Pre: owner nonnegative; slot valid; inventory non-null. Post: success removes exactly one assignment and adds its copy as the newest. Side effects: mutates both on success.</remarks>
        public bool TryUnequip(int owner, string slot, CraftInventory inventory)
        {
            Contract.Requires(owner >= 0 && EquipmentSlots.IsValid(slot) && inventory != null, "valid arguments required");
            int index = _entries.FindIndex(e => e.Owner == owner && e.Slot == slot);
            if (index < 0) return false;
            EquippedItem e0 = _entries[index];
            if (!inventory.TryMoveCopies(null, 0, new[] { new ItemCopy(e0.Item, e0.Look) }, out _)) return false;
            _entries.RemoveAt(index); return true;
        }

        /// <summary>Reduces durability of the item equipped in (<paramref name="owner"/>, <paramref name="slot"/>) by <paramref name="amount"/>.</summary>
        /// <remarks>Pre: owner nonnegative; slot valid; amount >= 0. Post: true iff an entry existed and its durability decreased; clamped at 0. Side effects: mutates entry.</remarks>
        public bool DegradeSlot(int owner, string slot, int amount)
        {
            Contract.Requires(owner >= 0 && EquipmentSlots.IsValid(slot) && amount >= 0, "valid arguments required");
            if (amount == 0) return false;
            int index = _entries.FindIndex(e => e.Owner == owner && e.Slot == slot);
            if (index < 0) return false;
            EquippedItem current = _entries[index];
            if (current.Durability <= 0) return false;
            _entries[index] = current.WithDurability(current.Durability - amount);
            return true;
        }

        /// <summary>Restores the item equipped in (<paramref name="owner"/>, <paramref name="slot"/>) to full durability.</summary>
        /// <remarks>Pre: owner nonnegative; slot valid. Post: true iff an entry existed. Side effects: mutates entry.</remarks>
        public bool RepairSlot(int owner, string slot)
        {
            Contract.Requires(owner >= 0 && EquipmentSlots.IsValid(slot), "valid arguments required");
            int index = _entries.FindIndex(e => e.Owner == owner && e.Slot == slot);
            if (index < 0) return false;
            EquippedItem current = _entries[index];
            _entries[index] = current.WithDurability(current.MaxDurability);
            return true;
        }

        /// <summary>Overwrites one independent enchant slot on the item equipped in (<paramref name="owner"/>, <paramref name="slot"/>).</summary>
        /// <remarks>Pre: owner nonnegative; slot valid; 0 &lt;= slotIndex &lt; MaxEnchantSlots; effects non-null. Post: true iff an entry existed; other enchant slots untouched. Side effects: mutates entry.</remarks>
        public bool TryEnchantSlot(int owner, string slot, int slotIndex, IReadOnlyList<EffectSpec> effects, Element? floorElement = null)
        {
            Contract.Requires(owner >= 0 && EquipmentSlots.IsValid(slot), "valid owner and slot required");
            Contract.Requires(slotIndex >= 0 && slotIndex < CraftingExpansionRules.MaxEnchantSlots, "slotIndex out of range");
            Contract.Requires(effects != null, "effects required");
            int index = _entries.FindIndex(e => e.Owner == owner && e.Slot == slot);
            if (index < 0) return false;
            _entries[index] = _entries[index].WithEnchant(slotIndex, effects, floorElement);
            return true;
        }

        private EquippedItem EntryIn(int owner, string slot) => _entries.Find(e => e.Owner == owner && e.Slot == slot);

        // Retired ids have no kind; they hold their slot but never constrain the grip.
        private static EquipmentKind? KindOf(string id, CraftCatalog catalog) =>
            id != null && catalog.TryGetItem(id, out CraftItem item) && item.Equipment != null ? item.Equipment.Kind : (EquipmentKind?)null;

        private static bool AnyAllowed(GripMode[] required, IReadOnlyCollection<GripMode> grips)
        {
            foreach (GripMode mode in required) foreach (GripMode g in grips) if (g == mode) return true;
            return false;
        }
    }
}
