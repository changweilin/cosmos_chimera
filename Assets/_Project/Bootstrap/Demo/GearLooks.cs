using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.Crafting;
using Cosmimera.WorldGen;
using Unity.Mathematics;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>What a gear item is (器物類別): the 25 weapon types of crafting.md, shields, armour and accessories.</summary>
    /// <remarks>REQ: docs/design/gear-looks.md#部件槽. Pre: none. Post: stable values (they seed the look stream); append only. Side effects: none.</remarks>
    public enum GearKind
    {
        Dagger = 0,
        Sword = 1,
        Axe = 2,
        Mace = 3,
        Twinblade = 4,
        Spear = 5,
        Greatsword = 6,
        GreataxeHammer = 7,
        ThrowingBlade = 8,
        HandCrossbow = 9,
        Wand = 10,
        Javelin = 11,
        RepeaterBow = 12,
        Longbow = 13,
        MagicStaff = 14,
        HeavyCrossbow = 15,
        Shield = 16,
        Upper = 17,
        Lower = 18,
        Headwear = 19,
        Accessory = 20,
        Gloves = 21,
        FistKatar = 22,
        Flail = 23,
        Sickle = 24,
        Scythe = 25,
        Boomerang = 26,
        Sling = 27,
        Blowgun = 28,
        HarpoonGun = 29,
        WarBanner = 30,
        // REQ: crafting.md#製造擴充 (Q-A41) — special shields; the grimoire is a book held in the shield slot.
        SpikedShield = 31,
        MirrorShield = 32,
        Pavise = 33,
        Grimoire = 34,
    }

    /// <summary>Part layout shared by placeholder meshes and the hand-made part library.</summary>
    /// <remarks>
    /// REQ: docs/design/gear-looks.md#部件槽; PA-26: Headwear &amp; Gloves are classified under Garment (防具裝備),
    /// while Ornament is dedicated to Accessory (飾品).
    /// Pre: none. Post: stable values. Side effects: none.
    /// </remarks>
    public enum GearFamily
    {
        Blade = 0,
        Blunt = 1,
        Bow = 2,
        Focus = 3,
        Thrown = 4,
        Shield = 5,
        Garment = 6,
        Ornament = 7,
    }

    /// <summary>What the item is used for (用途情境): drives silhouette sharpness and ornament density.</summary>
    /// <remarks>REQ: docs/design/gear-looks.md#功能用途情境. Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum GearContext
    {
        Combat = 0,
        Labor = 1,
        Ceremony = 2,
        Travel = 3,
        Status = 4,
    }

    /// <summary>Ten canonical elements aligned with common.schema.json#/$defs/element.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum GearElement
    {
        Metal = 0,
        Wood = 1,
        Water = 2,
        Fire = 3,
        Earth = 4,
        Ice = 5,
        Wind = 6,
        Thunder = 7,
        Light = 8,
        Shadow = 9,
    }

    /// <summary>Eight canonical crafting discipline routes aligned with common.schema.json craft_* utilities.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum GearCraftRoute
    {
        Smelt = 0,
        Smith = 1,
        Carpentry = 2,
        Weave = 3,
        Tailor = 4,
        Jewelcraft = 5,
        Dye = 6,
        Enchant = 7,
    }

    /// <summary>Eight distinct 3D accessory silhouettes (戒指、手環、項鍊、耳環、髮飾、吊飾、胸針、腳環鈴飾).</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum AccessoryForm
    {
        Ring = 0,
        Bracelet = 1,
        Necklace = 2,
        Earring = 3,
        Hairpin = 4,
        Pendant = 5,
        Brooch = 6,
        AnkletChime = 7,
    }

    /// <summary>One region × era pair an aspect of an item is drawn in.</summary>
    /// <remarks>Pre: none. Post: immutable. Side effects: none.</remarks>
    public readonly struct GearStyle : IEquatable<GearStyle>
    {
        /// <summary>Pairs a regional tradition with an era.</summary>
        /// <remarks>Pre: region and era are defined enum values. Post: properties return the arguments. Side effects: none.</remarks>
        public GearStyle(ArchRegion region, ArchEra era)
        {
            Contract.Requires(Enum.IsDefined(typeof(ArchRegion), region) && Enum.IsDefined(typeof(ArchEra), era),
                "region and era must be defined");
            Region = region;
            Era = era;
        }

        /// <summary>Regional tradition (palette, motif).</summary>
        /// <remarks>Pre: none. Post: defined enum value. Side effects: none.</remarks>
        public ArchRegion Region { get; }

        /// <summary>Era (form language, craft).</summary>
        /// <remarks>Pre: none. Post: defined enum value. Side effects: none.</remarks>
        public ArchEra Era { get; }

        /// <summary>Value equality.</summary>
        /// <remarks>Pre: none. Post: true iff both axes match. Side effects: none.</remarks>
        public bool Equals(GearStyle other) => Region == other.Region && Era == other.Era;

        /// <summary>Value equality.</summary>
        /// <remarks>Pre: none. Post: true iff obj is an equal GearStyle. Side effects: none.</remarks>
        public override bool Equals(object obj) => obj is GearStyle other && Equals(other);

        /// <summary>Hash consistent with <see cref="Equals(GearStyle)"/>.</summary>
        /// <remarks>Pre: none. Post: equal styles hash equal. Side effects: none.</remarks>
        public override int GetHashCode() => ((int)Region << 8) | (int)Era;
    }

    /// <summary>The sampled look of one gear item; meshes (placeholder now, part library later) are built from this alone.</summary>
    /// <remarks>
    /// REQ: docs/design/gear-looks.md#同類內的隨機性; PA-26 star-tier silhouettes (1★: 2, 2★: 4, 3★: 12),
    /// 10-element × 8-type accessories, and 8 crafting routes.
    /// Pre: built by <see cref="GearLooks.Sample"/>. Post: immutable; every scalar within its documented range. Side effects: none.
    /// </remarks>
    public sealed class GearLookSpec
    {
        internal GearLookSpec(GearKind kind, GearContext context, GearStyle palette, GearStyle motif, GearStyle parts,
            int[] partVariants, float length, float width, float thickness, float curvature, float motifDensity,
            float hueShift, float valueShift, float age, float damage,
            int tier = 1, GearElement element = GearElement.Metal, GearCraftRoute craftRoute = GearCraftRoute.Smith,
            AccessoryForm accessoryForm = AccessoryForm.Pendant)
        {
            Kind = kind;
            Context = context;
            Palette = palette;
            Motif = motif;
            Parts = parts;
            PartVariants = Array.AsReadOnly(partVariants);
            Length = length;
            Width = width;
            Thickness = thickness;
            Curvature = curvature;
            MotifDensity = motifDensity;
            HueShift = hueShift;
            ValueShift = valueShift;
            Age = age;
            Damage = damage;
            Tier = math.clamp(tier, 1, 3);
            Element = element;
            CraftRoute = craftRoute;
            AccessoryForm = accessoryForm;
        }

        /// <summary>Item kind.</summary>
        /// <remarks>Pre: none. Post: defined enum value. Side effects: none.</remarks>
        public GearKind Kind { get; }

        /// <summary>Use context that shaped silhouette sharpness and ornament density.</summary>
        /// <remarks>Pre: none. Post: defined enum value. Side effects: none.</remarks>
        public GearContext Context { get; }

        /// <summary>Region × era style driving palette colors.</summary>
        /// <remarks>Pre: none. Post: defined styles. Side effects: none.</remarks>
        public GearStyle Palette { get; }

        /// <summary>Region × era style driving decorative motifs.</summary>
        /// <remarks>Pre: none. Post: defined styles. Side effects: none.</remarks>
        public GearStyle Motif { get; }

        /// <summary>Region × era style driving part silhouettes.</summary>
        /// <remarks>Pre: none. Post: defined styles. Side effects: none.</remarks>
        public GearStyle Parts { get; }

        /// <summary>Base-shape index per part slot of <see cref="GearLooks.FamilyOf"/>(Kind), in [0, VariantsPerSlot).</summary>
        /// <remarks>Pre: none. Post: read-only list with length equal to SlotCount(FamilyOf(Kind)). Side effects: none.</remarks>
        public IReadOnlyList<int> PartVariants { get; }

        /// <summary>Length scale multiplier.</summary>
        /// <remarks>Pre: none. Post: in [0.7, 1.3]. Side effects: none.</remarks>
        public float Length { get; }

        /// <summary>Width scale multiplier.</summary>
        /// <remarks>Pre: none. Post: in [0.65, 1.35]. Side effects: none.</remarks>
        public float Width { get; }

        /// <summary>Thickness scale multiplier.</summary>
        /// <remarks>Pre: none. Post: in [0.58, 1.42]. Side effects: none.</remarks>
        public float Thickness { get; }

        /// <summary>Normalized silhouette curvature.</summary>
        /// <remarks>Pre: none. Post: in [0, 1]. Side effects: none.</remarks>
        public float Curvature { get; }

        /// <summary>Normalized motif and ornament density.</summary>
        /// <remarks>Pre: none. Post: in [0, 1]. Side effects: none.</remarks>
        public float MotifDensity { get; }

        /// <summary>Bounded hue offset applied to the base palette.</summary>
        /// <remarks>Pre: none. Post: in [-0.105, 0.105]. Side effects: none.</remarks>
        public float HueShift { get; }

        /// <summary>Bounded value offset applied to the base palette.</summary>
        /// <remarks>Pre: none. Post: in [-0.21, 0.21]. Side effects: none.</remarks>
        public float ValueShift { get; }

        /// <summary>Normalized wear/age level (0 = brand new).</summary>
        /// <remarks>Pre: none. Post: in [0, 1]. Side effects: none.</remarks>
        public float Age { get; }

        /// <summary>Normalized structural damage level (0 = intact).</summary>
        /// <remarks>Pre: none. Post: in [0, 1]. Side effects: none.</remarks>
        public float Damage { get; }

        /// <summary>Star tier in [1, 3]: 1★ (variants 0..1), 2★ (variants 2..5), 3★ (variants 6..17).</summary>
        /// <remarks>Pre: none. Post: in [1, 3]. Side effects: none.</remarks>
        public int Tier { get; }

        /// <summary>Elemental affinity for accessories and elemental-accented 3★ gear.</summary>
        /// <remarks>Pre: none. Post: defined enum value. Side effects: none.</remarks>
        public GearElement Element { get; }

        /// <summary>Crafting discipline route (evenly distributed across all 8 routes).</summary>
        /// <remarks>Pre: none. Post: defined enum value. Side effects: none.</remarks>
        public GearCraftRoute CraftRoute { get; }

        /// <summary>Accessory silhouette category when <see cref="Kind"/> is <see cref="GearKind.Accessory"/>.</summary>
        /// <remarks>Pre: none. Post: defined enum value. Side effects: none.</remarks>
        public AccessoryForm AccessoryForm { get; }
    }

    /// <summary>
    /// Samples gear looks from the same style axes as buildings and residents, so a settlement's swords, coats and
    /// shields read as made by the people who live there.
    /// </summary>
    /// <remarks>
    /// REQ: docs/design/gear-looks.md; PA-26 expansion. Presentation only: never hashed into RunLayout.
    /// Pre: none. Post: pure. Side effects: none.
    /// </remarks>
    public static class GearLooks
    {
        /// <summary>Bumped whenever the same inputs would sample a different look (invalidates the snapshot).</summary>
        /// <remarks>Pre: none. Post: positive integer constant. Side effects: none.</remarks>
        public const int GeneratorVersion = 5;

        /// <summary>Star-tier 1 silhouette count per builder.</summary>
        /// <remarks>Pre: none. Post: constant 2. Side effects: none.</remarks>
        public const int Tier1Variants = 2;

        /// <summary>Star-tier 2 silhouette count per builder.</summary>
        /// <remarks>Pre: none. Post: constant 4. Side effects: none.</remarks>
        public const int Tier2Variants = 4;

        /// <summary>Star-tier 3 silhouette count per builder.</summary>
        /// <remarks>Pre: none. Post: constant 12. Side effects: none.</remarks>
        public const int Tier3Variants = 12;

        /// <summary>Total silhouette variants per part slot across 1★/2★/3★ (2 + 4 + 12 = 18).</summary>
        /// <remarks>Pre: none. Post: equals Tier1Variants + Tier2Variants + Tier3Variants. Side effects: none.</remarks>
        public const int VariantsPerSlot = Tier1Variants + Tier2Variants + Tier3Variants;

        /// <summary>Number of canonical elements.</summary>
        /// <remarks>Pre: none. Post: constant 10. Side effects: none.</remarks>
        public const int ElementCount = 10;

        /// <summary>Number of canonical crafting routes.</summary>
        /// <remarks>Pre: none. Post: constant 8. Side effects: none.</remarks>
        public const int CraftRouteCount = 8;

        /// <summary>Number of canonical accessory forms.</summary>
        /// <remarks>Pre: none. Post: constant 8. Side effects: none.</remarks>
        public const int AccessoryFormCount = 8;

        private const ulong Stream = 0x6765_6172_6C6F_6F6Bul; // "gearlook"

        // REQ: gear-looks.md#同類內的隨機性 — σ per facet.
        private const float MixSigma = 0.18f;
        private const float LengthSigma = 0.08f;
        private const float WidthSigma = 0.10f;
        private const float ThicknessSigma = 0.12f;
        private const float ShapeSigma = 0.15f;
        private const float HueSigma = 0.03f;
        private const float ValueSigma = 0.06f;
        private const float AgeSigma = 0.15f;
        private const float DamageSigma = 0.12f;

        /// <summary>Returns the [start, count) variant slice for star <paramref name="tier"/> (1, 2, or 3).</summary>
        /// <remarks>Pre: tier in [1, 3]. Post: slice lies inside [0, VariantsPerSlot). Side effects: none.</remarks>
        public static (int start, int count) VariantSliceForTier(int tier)
        {
            Contract.Requires(tier >= 1 && tier <= 3, "tier must be in [1, 3]");
            return tier switch
            {
                1 => (0, Tier1Variants),
                2 => (Tier1Variants, Tier2Variants),
                _ => (Tier1Variants + Tier2Variants, Tier3Variants),
            };
        }

        /// <summary>Infers star tier (1..3) from a primary silhouette variant index in [0, VariantsPerSlot).</summary>
        /// <remarks>Pre: none (wraps modulo VariantsPerSlot). Post: returns 1, 2, or 3. Side effects: none.</remarks>
        public static int TierOfVariant(int variant)
        {
            int v = ((variant % VariantsPerSlot) + VariantsPerSlot) % VariantsPerSlot;
            if (v < Tier1Variants) return 1;
            if (v < Tier1Variants + Tier2Variants) return 2;
            return 3;
        }

        /// <summary>True when <paramref name="kind"/> is wearable armour (Headwear, Upper, Gloves, Lower).</summary>
        /// <remarks>Pre: kind must be defined. Post: true iff wearable armour. Side effects: none.</remarks>
        public static bool IsArmor(GearKind kind)
        {
            Contract.Requires(Enum.IsDefined(typeof(GearKind), kind), "kind must be defined");
            return kind == GearKind.Upper || kind == GearKind.Lower || kind == GearKind.Headwear || kind == GearKind.Gloves;
        }

        /// <summary>True when <paramref name="kind"/> is an off-hand shield or grimoire.</summary>
        /// <remarks>Pre: kind must be defined. Post: true iff FamilyOf(kind) == Shield. Side effects: none.</remarks>
        public static bool IsShield(GearKind kind) => FamilyOf(kind) == GearFamily.Shield;

        /// <summary>True when <paramref name="kind"/> is an accessory (飾品).</summary>
        /// <remarks>Pre: kind must be defined. Post: true iff kind == Accessory. Side effects: none.</remarks>
        public static bool IsAccessory(GearKind kind)
        {
            Contract.Requires(Enum.IsDefined(typeof(GearKind), kind), "kind must be defined");
            return kind == GearKind.Accessory;
        }

        /// <summary>Deterministic uniform crafting-route assignment across all 8 routes.</summary>
        /// <remarks>Pre: kind and element must be defined. Post: defined GearCraftRoute in [0, CraftRouteCount). Side effects: none.</remarks>
        public static GearCraftRoute UniformRouteFor(GearKind kind, int variantIndex, GearElement element = GearElement.Metal)
        {
            Contract.Requires(Enum.IsDefined(typeof(GearKind), kind) && Enum.IsDefined(typeof(GearElement), element),
                "kind and element must be defined");
            int idx = ((int)kind * 3 + variantIndex + (int)element) % CraftRouteCount;
            if (idx < 0) idx += CraftRouteCount;
            return (GearCraftRoute)idx;
        }

        /// <summary>Part layout of <paramref name="kind"/>. PA-26: Headwear &amp; Gloves belong to Garment (防具裝備).</summary>
        /// <remarks>Pre: kind must be defined. Post: defined GearFamily. Side effects: none.</remarks>
        public static GearFamily FamilyOf(GearKind kind)
        {
            Contract.Requires(Enum.IsDefined(typeof(GearKind), kind), "kind must be defined");
            switch (kind)
            {
                case GearKind.Dagger:
                case GearKind.Sword:
                case GearKind.Axe:
                case GearKind.Twinblade:
                case GearKind.Spear:
                case GearKind.Greatsword:
                case GearKind.FistKatar:
                case GearKind.Sickle:
                case GearKind.Scythe:
                    return GearFamily.Blade;
                case GearKind.Mace:
                case GearKind.GreataxeHammer:
                case GearKind.Flail:
                case GearKind.WarBanner:
                    return GearFamily.Blunt;
                case GearKind.HandCrossbow:
                case GearKind.RepeaterBow:
                case GearKind.Longbow:
                case GearKind.HeavyCrossbow:
                case GearKind.Blowgun:
                case GearKind.HarpoonGun:
                    return GearFamily.Bow;
                case GearKind.Wand:
                case GearKind.MagicStaff:
                    return GearFamily.Focus;
                case GearKind.ThrowingBlade:
                case GearKind.Javelin:
                case GearKind.Boomerang:
                case GearKind.Sling:
                    return GearFamily.Thrown;
                case GearKind.Shield:
                case GearKind.SpikedShield:
                case GearKind.MirrorShield:
                case GearKind.Pavise:
                case GearKind.Grimoire:
                    return GearFamily.Shield;
                case GearKind.Upper:
                case GearKind.Lower:
                case GearKind.Headwear:
                case GearKind.Gloves:
                    return GearFamily.Garment;
                default:
                    return GearFamily.Ornament;
            }
        }

        /// <summary>Number of part slots of <paramref name="family"/>.</summary>
        /// <remarks>Pre: family must be defined. Post: positive slot count in [3, 6]. Side effects: none.</remarks>
        public static int SlotCount(GearFamily family)
        {
            Contract.Requires(Enum.IsDefined(typeof(GearFamily), family), "family must be defined");
            switch (family)
            {
                case GearFamily.Blade: return 5;
                case GearFamily.Garment: return 6;
                case GearFamily.Ornament: return 4;
                case GearFamily.Thrown: return 3;
                default: return 4;
            }
        }

        /// <summary>Use context a resident's gear is drawn for.</summary>
        /// <remarks>Pre: role must be defined. Post: defined GearContext. Side effects: none.</remarks>
        public static GearContext ContextFor(NpcRole role)
        {
            Contract.Requires(Enum.IsDefined(typeof(NpcRole), role), "role must be defined");
            switch (role)
            {
                case NpcRole.Guard:
                    return GearContext.Combat;
                case NpcRole.Cleric:
                    return GearContext.Ceremony;
                case NpcRole.Merchant:
                case NpcRole.Performer:
                case NpcRole.Healer:
                    return GearContext.Travel;
                case NpcRole.Leader:
                case NpcRole.Scholar:
                    return GearContext.Status;
                default:
                    return GearContext.Labor;
            }
        }

        /// <summary>Source for gear the player crafts: pure planet style, brand new, never wearing down.</summary>
        /// <remarks>Pre: region and era defined. Post: ArchMix with zero mix weight, age, and damage. Side effects: none.</remarks>
        public static ArchMix Crafted(ArchRegion region, ArchEra era) => new ArchMix(region, era, 0f, 0f, 0f);

        // Indexed by WeaponType: crafting.md#武器數值模型 and gear-looks.md#部件槽 list the same twenty-five types.
        private static readonly GearKind[] WeaponKinds =
        {
            GearKind.Dagger, GearKind.Sword, GearKind.Axe, GearKind.Mace,
            GearKind.Twinblade, GearKind.Spear, GearKind.Greatsword, GearKind.GreataxeHammer,
            GearKind.ThrowingBlade, GearKind.HandCrossbow, GearKind.Wand, GearKind.Javelin,
            GearKind.RepeaterBow, GearKind.Longbow, GearKind.MagicStaff, GearKind.HeavyCrossbow,
            GearKind.FistKatar, GearKind.Flail, GearKind.Sickle, GearKind.Scythe,
            GearKind.Boomerang, GearKind.Sling, GearKind.Blowgun, GearKind.HarpoonGun, GearKind.WarBanner,
        };

        /// <summary>Gear kind an equipment item is drawn as.</summary>
        /// <remarks>Pre: spec non-null; if HasWeaponType then WeaponType must be defined. Post: defined GearKind matching equipment slot/type. Side effects: none.</remarks>
        public static GearKind KindFor(EquipmentSpec spec)
        {
            Contract.Requires(spec != null, "spec non-null");
            switch (spec.Kind)
            {
                case EquipmentKind.OneHanded:
                case EquipmentKind.TwoHanded:
                    if (!spec.HasWeaponType) return spec.Kind == EquipmentKind.TwoHanded ? GearKind.Greatsword : GearKind.Sword;
                    Contract.Requires(Enum.IsDefined(typeof(WeaponType), spec.WeaponType), "weapon type defined");
                    return WeaponKinds[(int)spec.WeaponType];
                case EquipmentKind.Shield:
                    if (!spec.HasShieldType) return GearKind.Shield;
                    switch (spec.ShieldType)
                    {
                        case ShieldType.Spiked: return GearKind.SpikedShield;
                        case ShieldType.Mirror: return GearKind.MirrorShield;
                        case ShieldType.Pavise: return GearKind.Pavise;
                        default: return GearKind.Grimoire;
                    }
                case EquipmentKind.Head: return GearKind.Headwear;
                case EquipmentKind.Upper: return GearKind.Upper;
                case EquipmentKind.Hands: return GearKind.Gloves;
                case EquipmentKind.Lower: return GearKind.Lower;
                default: return GearKind.Accessory;
            }
        }

        /// <summary>Look of one crafted copy: its origin planet's style, combat context, brand new.</summary>
        /// <remarks>Pre: kind defined; look.Origin.PlanetTypeId non-empty. Post: pure origin-planet style, Context == Combat, Age == 0, Damage == 0. Side effects: none.</remarks>
        public static GearLookSpec ForCopy(GearKind kind, ItemLook look)
        {
            Contract.Requires(!string.IsNullOrEmpty(look.Origin.PlanetTypeId), "look must be constructed");
            ArchPlanetStyle style = ArchitectureMeshes.PlanetStyleFor(look.Origin.PlanetTypeId, look.Origin.PlanetSeed);
            return Sample(kind, GearContext.Combat, style.Tradition, style.Era, Crafted(style.Tradition, style.Era), look.Seed);
        }

        /// <summary>Tier-, element-, and route-aware crafted copy sampler (PA-26).</summary>
        /// <remarks>Pre: kind defined; look.Origin.PlanetTypeId non-empty; tier in [1, 3]; element, route, and optional accessoryForm defined. Post: pure origin-planet style, Context == Combat, Age == 0, Damage == 0, requested tier/element/route/accessoryForm preserved. Side effects: none.</remarks>
        public static GearLookSpec ForCopy(GearKind kind, ItemLook look, int tier, GearElement element, GearCraftRoute route,
            AccessoryForm? accessoryForm = null)
        {
            Contract.Requires(!string.IsNullOrEmpty(look.Origin.PlanetTypeId), "look must be constructed");
            Contract.Requires(tier >= 1 && tier <= 3, "tier must be in [1, 3]");
            ArchPlanetStyle style = ArchitectureMeshes.PlanetStyleFor(look.Origin.PlanetTypeId, look.Origin.PlanetSeed);
            return SampleDetailed(kind, GearContext.Combat, style.Tradition, style.Era, Crafted(style.Tradition, style.Era),
                look.Seed, tier, element, route, accessoryForm);
        }

        /// <summary>Samples the look of one item (backward-compatible signature; draws across all 18 tier silhouettes).</summary>
        /// <remarks>Pre: kind, context, region, era defined. Post: deterministic GearLookSpec for the inputs and seed. Side effects: none.</remarks>
        public static GearLookSpec Sample(GearKind kind, GearContext context, ArchRegion region, ArchEra era, in ArchMix mix, ulong seed)
        {
            return SampleDetailed(kind, context, region, era, mix, seed, tier: 0, element: null, craftRoute: null, accessoryForm: null);
        }

        /// <summary>Samples the look of one item with explicit star tier (1..3), element (0..9), crafting route (0..7) and accessory form.</summary>
        /// <remarks>Pre: kind, context, region, era defined; tier in [0, 3] (0 draws across all 18 variants); optional element, craftRoute, accessoryForm defined. Post: deterministic GearLookSpec with scalars inside documented bounds and requested overrides preserved. Side effects: none.</remarks>
        public static GearLookSpec SampleDetailed(GearKind kind, GearContext context, ArchRegion region, ArchEra era,
            in ArchMix mix, ulong seed, int tier, GearElement? element = null, GearCraftRoute? craftRoute = null,
            AccessoryForm? accessoryForm = null)
        {
            Contract.Requires(Enum.IsDefined(typeof(GearContext), context), "context must be defined");
            Contract.Requires(tier >= 0 && tier <= 3, "tier must be 0 (any) or in [1, 3]");
            Contract.Requires(!element.HasValue || Enum.IsDefined(typeof(GearElement), element.Value), "element must be defined");
            Contract.Requires(!craftRoute.HasValue || Enum.IsDefined(typeof(GearCraftRoute), craftRoute.Value), "craftRoute must be defined");
            Contract.Requires(!accessoryForm.HasValue || Enum.IsDefined(typeof(AccessoryForm), accessoryForm.Value), "accessoryForm must be defined");
            GearFamily family = FamilyOf(kind);
            var primary = new GearStyle(region, era);
            var rng = new Pcg32(seed, Stream ^ (ulong)kind);

            // A pure source must stay pure: an unclamped σ draw would let crafted gear borrow a style it never had.
            float share = mix.Weight > 0f ? math.saturate(mix.Weight + MixSigma * Gauss(ref rng)) : 0f;
            GearStyle palette = Borrow(primary, mix, share, ref rng);
            GearStyle motif = Borrow(primary, mix, share, ref rng);
            GearStyle parts = Borrow(primary, mix, share, ref rng);

            int slotCount = SlotCount(family);
            var variants = new int[slotCount];
            int resolvedTier;
            if (tier >= 1 && tier <= 3)
            {
                resolvedTier = tier;
                (int start, int count) = VariantSliceForTier(resolvedTier);
                for (int i = 0; i < variants.Length; i++) variants[i] = start + rng.NextInt(0, count);
            }
            else
            {
                for (int i = 0; i < variants.Length; i++) variants[i] = rng.NextInt(0, VariantsPerSlot);
                resolvedTier = TierOfVariant(variants[0]);
            }

            GearElement resolvedElement = element ?? (GearElement)rng.NextInt(0, ElementCount);
            GearCraftRoute resolvedRoute = craftRoute ?? UniformRouteFor(kind, variants[0], resolvedElement);
            AccessoryForm resolvedAccForm = accessoryForm ?? (AccessoryForm)((variants[0] + (int)resolvedElement) % AccessoryFormCount);

            // Irwin–Hall is bounded at ±3.47σ, so these never need clamping; the documented ranges follow from it.
            float length = 1f + LengthSigma * Gauss(ref rng);
            float width = 1f + WidthSigma * Gauss(ref rng);
            float thickness = 1f + ThicknessSigma * Gauss(ref rng);
            (float curveBase, float motifBase) = ContextBase(context);
            float tierMotifLift = resolvedTier == 3 ? 0.22f : resolvedTier == 2 ? 0.10f : 0f;
            float curvature = math.saturate(curveBase + ShapeSigma * Gauss(ref rng));
            float motifDensity = math.saturate(motifBase + tierMotifLift + ShapeSigma * Gauss(ref rng));
            float hue = HueSigma * Gauss(ref rng);
            float value = ValueSigma * Gauss(ref rng);
            float age = mix.AgeMean > 0f ? math.saturate(mix.AgeMean + AgeSigma * Gauss(ref rng)) : 0f;
            float damage = mix.DamageMean > 0f ? math.saturate(mix.DamageMean + DamageSigma * Gauss(ref rng)) : 0f;

            return new GearLookSpec(kind, context, palette, motif, parts, variants, length, width, thickness,
                curvature, motifDensity, hue, value, age, damage,
                resolvedTier, resolvedElement, resolvedRoute, resolvedAccForm);
        }

        // REQ: gear-looks.md#功能用途情境 — (curvature, motif density) baselines.
        private static (float curve, float motif) ContextBase(GearContext context) => context switch
        {
            GearContext.Combat => (0.35f, 0.2f),
            GearContext.Labor => (0.2f, 0.05f),
            GearContext.Ceremony => (0.5f, 0.8f),
            GearContext.Travel => (0.3f, 0.3f),
            _ => (0.45f, 0.6f),
        };

        private static GearStyle Borrow(GearStyle primary, in ArchMix mix, float share, ref Pcg32 rng)
        {
            float coin = rng.NextFloat();
            float pick = rng.NextFloat();
            if (coin >= share) return primary;
            return pick < mix.TertiaryShare
                ? new GearStyle(mix.TertiaryRegion, mix.TertiaryEra)
                : new GearStyle(mix.SecondaryRegion, mix.SecondaryEra);
        }

        private static float Gauss(ref Pcg32 rng) =>
            (rng.NextFloat() + rng.NextFloat() + rng.NextFloat() + rng.NextFloat() - 2f) * 1.7320508f;

        /// <summary>Derives a creature block shield's visual spec from its upper/lower armour looks and element colour.</summary>
        /// <remarks>Pre: none (null upper/lower fall back to element-coloured unpatterned shield). Post: immutable BlockShieldSpec; HasPattern is true iff at least one armour piece is provided. Side effects: none.</remarks>
        public static BlockShieldSpec BlockShieldFor(GearLookSpec upper, GearLookSpec lower, UnityEngine.Color elementColor)
        {
            if (upper == null && lower == null)
            {
                return new BlockShieldSpec(false, elementColor, default, default, default, 0f, 0f, 0f, 0f, 0f);
            }

            GearLookSpec main = upper ?? lower;
            GearLookSpec border = lower ?? upper;
            float damage = upper != null && lower != null ? math.max(upper.Damage, lower.Damage) : main.Damage;
            return new BlockShieldSpec(true, elementColor, main.Palette, main.Motif, border.Motif,
                main.HueShift, main.ValueShift, main.Age, damage, main.MotifDensity);
        }
    }

    /// <summary>Visual specification of a creature's block shield VFX (P1-17d).</summary>
    /// <remarks>Pre: built by <see cref="GearLooks.BlockShieldFor"/>. Post: immutable. Side effects: none.</remarks>
    public readonly struct BlockShieldSpec
    {
        internal BlockShieldSpec(bool hasPattern, UnityEngine.Color elementColor, GearStyle palette, GearStyle motif,
            GearStyle border, float hueShift, float valueShift, float age, float damage, float motifDensity)
        {
            HasPattern = hasPattern;
            ElementColor = elementColor;
            Palette = palette;
            Motif = motif;
            Border = border;
            HueShift = hueShift;
            ValueShift = valueShift;
            Age = age;
            Damage = damage;
            MotifDensity = motifDensity;
        }

        /// <summary>True when derived from at least one equipped armour piece.</summary>
        /// <remarks>Pre: none. Post: boolean flag. Side effects: none.</remarks>
        public bool HasPattern { get; }

        /// <summary>Fallback or tint element color.</summary>
        /// <remarks>Pre: none. Post: color value. Side effects: none.</remarks>
        public UnityEngine.Color ElementColor { get; }

        /// <summary>Palette style taken from upper (or lower if upper absent).</summary>
        /// <remarks>Pre: none. Post: GearStyle value. Side effects: none.</remarks>
        public GearStyle Palette { get; }

        /// <summary>Surface motif style taken from upper (or lower if upper absent).</summary>
        /// <remarks>Pre: none. Post: GearStyle value. Side effects: none.</remarks>
        public GearStyle Motif { get; }

        /// <summary>Border motif style taken from lower (or upper if lower absent).</summary>
        /// <remarks>Pre: none. Post: GearStyle value. Side effects: none.</remarks>
        public GearStyle Border { get; }

        /// <summary>Hue offset inherited from the main armour piece.</summary>
        /// <remarks>Pre: none. Post: bounded scalar. Side effects: none.</remarks>
        public float HueShift { get; }

        /// <summary>Value offset inherited from the main armour piece.</summary>
        /// <remarks>Pre: none. Post: bounded scalar. Side effects: none.</remarks>
        public float ValueShift { get; }

        /// <summary>Age wear inherited from the main armour piece.</summary>
        /// <remarks>Pre: none. Post: in [0, 1]. Side effects: none.</remarks>
        public float Age { get; }

        /// <summary>Maximum damage across provided armour pieces.</summary>
        /// <remarks>Pre: none. Post: in [0, 1]. Side effects: none.</remarks>
        public float Damage { get; }

        /// <summary>Motif density inherited from the main armour piece.</summary>
        /// <remarks>Pre: none. Post: in [0, 1]. Side effects: none.</remarks>
        public float MotifDensity { get; }
    }
}
