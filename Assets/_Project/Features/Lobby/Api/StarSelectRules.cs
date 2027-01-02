using System;
using Cosmimera.Core.Contracts;
using Cosmimera.Creatures;
using Cosmimera.GameData;

namespace Cosmimera.Lobby
{
    /// <summary>Optional evolution-material offering chosen when launching a Star Rift (GD-06).</summary>
    /// <remarks>Pre: none. Post: defined enum. Side effects: none.</remarks>
    public enum StarRiftOfferingKind
    {
        /// <summary>Free base entry with standard Star Rift exclusive rewards.</summary>
        None = 0,

        /// <summary>Spend optional 1★ element material to boost wild/elite affix rate and upgrade BOSS/egg affix tier (+1★ up to 3★).</summary>
        AffixBoost = 1,

        /// <summary>Spend optional 1★ element material to direct knockout drops to that element and grant bonus Elite/BOSS drops.</summary>
        DirectedDrop = 2,
    }

    /// <summary>Immutable descriptor for an optional Star Rift evolution-material offering.</summary>
    /// <remarks>
    /// REQ: docs/design/lobby-meta.md#星海選星 (GD-06).
    /// Pre: kind and element are defined enum values.
    /// Post: <see cref="Free"/> has HasOffering == false; AffixBoost/DirectedDrop have HasOffering == true.
    /// Side effects: none.
    /// </remarks>
    public readonly struct StarRiftOffering
    {
        /// <summary>Free base entry with no material offering.</summary>
        /// <remarks>Pre: none. Post: Kind == None, HasOffering == false. Side effects: none.</remarks>
        public static readonly StarRiftOffering Free = new StarRiftOffering(StarRiftOfferingKind.None, Element.Metal);

        /// <summary>Offering kind.</summary>
        /// <remarks>Pre: none. Post: defined StarRiftOfferingKind. Side effects: none.</remarks>
        public StarRiftOfferingKind Kind { get; }

        /// <summary>Chosen element for the offering cost (and directed drop element for <see cref="StarRiftOfferingKind.DirectedDrop"/>).</summary>
        /// <remarks>Pre: none. Post: defined Element. Side effects: none.</remarks>
        public Element Element { get; }

        /// <summary>True when an optional evolution-material offering is active.</summary>
        /// <remarks>Pre: none. Post: Kind != None. Side effects: none.</remarks>
        public bool HasOffering => Kind != StarRiftOfferingKind.None;

        /// <summary>Creates a Star Rift offering descriptor.</summary>
        /// <remarks>Pre: kind and element defined. Post: properties initialized. Side effects: none.</remarks>
        public StarRiftOffering(StarRiftOfferingKind kind, Element element)
        {
            Contract.Requires(Enum.IsDefined(typeof(StarRiftOfferingKind), kind), "kind must be defined");
            Contract.Requires(Enum.IsDefined(typeof(Element), element), "element must be defined");
            Kind = kind;
            Element = element;
        }

        /// <summary>Creates an affix-boost offering spending <paramref name="element"/> 1★ material.</summary>
        /// <remarks>Pre: element defined. Post: Kind == AffixBoost. Side effects: none.</remarks>
        public static StarRiftOffering ForAffixBoost(Element element) =>
            new StarRiftOffering(StarRiftOfferingKind.AffixBoost, element);

        /// <summary>Creates a directed-drop offering spending and targeting <paramref name="element"/> 1★ material.</summary>
        /// <remarks>Pre: element defined. Post: Kind == DirectedDrop. Side effects: none.</remarks>
        public static StarRiftOffering ForDirectedDrop(Element element) =>
            new StarRiftOffering(StarRiftOfferingKind.DirectedDrop, element);
    }

    /// <summary>
    /// Progression unlock and optional offering rules for star-sea random planet selection.
    /// REQ: docs/design/lobby-meta.md#母星球 (GD-06) — base Star Rift entry is FREE; evolution materials serve as optional
    /// offerings for affix boosting or directed drops, while planet sizes unlock along the main story.
    /// </summary>
    /// <remarks>
    /// Pre: valid PlanetSize / Element / MaterialInventory values.
    /// Post: pure rule evaluation except <see cref="TryPayLaunchCost(MaterialInventory, PlanetSize, in StarRiftOffering)"/>
    ///       which atomically deducts from stock when an optional offering is selected.
    /// Side effects: none except optional offering deduction.
    /// </remarks>
    public static class StarSelectRules
    {
        /// <summary>Completed terrain trial count required to unlock Moon (Dwarf Planet, R = 640 m).</summary>
        /// <remarks>Pre: none. Post: constant 1. Side effects: none.</remarks>
        public const int MoonUnlockTrials = 1;

        /// <summary>Completed terrain trial count required to unlock Planet (R = 960 m).</summary>
        /// <remarks>Pre: none. Post: constant 3. Side effects: none.</remarks>
        public const int PlanetUnlockTrials = 3;

        /// <summary>Completed terrain trial count required to unlock Supergiant (R = 1280 m).</summary>
        /// <remarks>Pre: none. Post: constant 6. Side effects: none.</remarks>
        public const int SupergiantUnlockTrials = 6;

        /// <summary>Largest random planet size currently unlocked by main-story progression.</summary>
        /// <remarks>
        /// Pre: completedTrials &gt;= 0.
        /// Post: Asteroid initially (or when tutorialDone is false); Moon at &gt;= 1 trial; Planet at &gt;= 3 trials;
        ///       Supergiant at &gt;= 6 trials.
        /// Side effects: none.
        /// </remarks>
        public static PlanetSize MaxUnlockedSize(bool tutorialDone, int completedTrials)
        {
            Contract.Requires(completedTrials >= 0, "completedTrials must be >= 0");
            if (!tutorialDone || completedTrials < MoonUnlockTrials)
            {
                return PlanetSize.Asteroid;
            }

            if (completedTrials < PlanetUnlockTrials)
            {
                return PlanetSize.Moon;
            }

            if (completedTrials < SupergiantUnlockTrials)
            {
                return PlanetSize.Planet;
            }

            return PlanetSize.Supergiant;
        }

        /// <summary>
        /// Largest random planet size unlocked along the full main-story milestones:
        /// Town #2 food quest → Moon, City #3 five trials + Town #4 migratory return → Planet,
        /// Tribe #8 ten trials + rival finale → Supergiant.
        /// </summary>
        /// <remarks>
        /// REQ: docs/design/lobby-meta.md#地球大廳.
        /// Pre: completedTrials &gt;= 0.
        /// Post: Asteroid initially; Moon at foodQuestDone; Planet at foodQuestDone &amp;&amp; completedTrials &gt;= 5 &amp;&amp; migratoryReturnDone;
        ///       Supergiant when all above plus completedTrials &gt;= 10 &amp;&amp; rivalQuestDone hold.
        /// Side effects: none.
        /// </remarks>
        public static PlanetSize MaxUnlockedSize(
            bool tutorialDone,
            bool foodQuestDone,
            int completedTrials,
            bool migratoryReturnDone,
            bool rivalQuestDone)
        {
            Contract.Requires(completedTrials >= 0, "completedTrials must be >= 0");
            if (!tutorialDone || !foodQuestDone)
            {
                return PlanetSize.Asteroid;
            }

            if (completedTrials < 5 || !migratoryReturnDone)
            {
                return PlanetSize.Moon;
            }

            if (completedTrials < 10 || !rivalQuestDone)
            {
                return PlanetSize.Planet;
            }

            return PlanetSize.Supergiant;
        }

        /// <summary>Highest boss stage corresponding to <paramref name="maxUnlockedSize"/> for star-card drawing.</summary>
        /// <remarks>
        /// Pre: maxUnlockedSize is a defined PlanetSize.
        /// Post: Asteroid → Juvenile, Moon → Adolescent, Planet/Supergiant → Adult (Overload boss awaits P2-05).
        /// Side effects: none.
        /// </remarks>
        public static CreatureStage MaxBossStageForSize(PlanetSize maxUnlockedSize)
        {
            switch (maxUnlockedSize)
            {
                case PlanetSize.Asteroid:
                    return CreatureStage.Juvenile;
                case PlanetSize.Moon:
                    return CreatureStage.Adolescent;
                case PlanetSize.Planet:
                case PlanetSize.Supergiant:
                    return CreatureStage.Adult;
                default:
                    throw new ArgumentOutOfRangeException(nameof(maxUnlockedSize), maxUnlockedSize, "undefined PlanetSize");
            }
        }

        /// <summary>Number of sub-partner slots unlocked per main creature at the current progression milestone.</summary>
        /// <remarks>
        /// REQ: 副手欄位分別在進入母星 / 解鎖矮行星 / 解鎖行星 / 解鎖超巨星時解鎖 (1 / 2 / 3 / 4).
        /// Pre: maxUnlockedSize is a defined PlanetSize.
        /// Post: 0 when tutorialDone is false (before entering Mother Planet); 1 at Asteroid (Mother Planet),
        ///       2 at Moon (dwarf planet), 3 at Planet, 4 at Supergiant.
        /// Side effects: none.
        /// </remarks>
        public static int UnlockedPartnerSlots(bool tutorialDone, PlanetSize maxUnlockedSize)
        {
            Contract.Requires(Enum.IsDefined(typeof(PlanetSize), maxUnlockedSize), "maxUnlockedSize must be a defined PlanetSize");
            if (!tutorialDone)
            {
                return 0;
            }

            switch (maxUnlockedSize)
            {
                case PlanetSize.Asteroid:
                    return 1;
                case PlanetSize.Moon:
                    return 2;
                case PlanetSize.Planet:
                    return 3;
                case PlanetSize.Supergiant:
                    return 4;
                default:
                    throw new ArgumentOutOfRangeException(nameof(maxUnlockedSize), maxUnlockedSize, "undefined PlanetSize");
            }
        }

        /// <summary>Elemental material stack for an optional Star Rift offering (1/2/4/6 tier-1 material by planet size).</summary>
        /// <remarks>
        /// Pre: size and element are defined enum values.
        /// Post: tier-1 material of element; Qty is 1 (Asteroid), 2 (Moon), 4 (Planet), or 6 (Supergiant).
        /// Side effects: none.
        /// </remarks>
        public static MaterialStack OfferingCost(PlanetSize size, Element element)
        {
            Contract.Requires(Enum.IsDefined(typeof(Element), element), "element must be a defined Element");
            int qty;
            switch (size)
            {
                case PlanetSize.Asteroid:
                    qty = 1;
                    break;
                case PlanetSize.Moon:
                    qty = 2;
                    break;
                case PlanetSize.Planet:
                    qty = 4;
                    break;
                case PlanetSize.Supergiant:
                    qty = 6;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(size), size, "undefined PlanetSize");
            }

            return new MaterialStack(new MaterialKey(element, 1), qty);
        }

        /// <summary>Legacy alias returning the optional offering cost for <paramref name="size"/> and <paramref name="mainElement"/>; base rift entry itself is FREE (GD-06).</summary>
        /// <remarks>
        /// Pre: size and mainElement are defined enum values.
        /// Post: identical to <see cref="OfferingCost"/>.
        /// Side effects: none.
        /// </remarks>
        public static MaterialStack LaunchCost(PlanetSize size, Element mainElement) => OfferingCost(size, mainElement);

        /// <summary>True because base Star Rift entry is FREE (GD-06); validates arguments.</summary>
        /// <remarks>
        /// Pre: stock != null; size and mainElement defined.
        /// Post: always returns true after validating preconditions.
        /// Side effects: none.
        /// </remarks>
        public static bool CanLaunch(MaterialInventory stock, PlanetSize size, Element mainElement)
        {
            Contract.Requires(stock != null, "stock must not be null");
            Contract.Requires(Enum.IsDefined(typeof(PlanetSize), size), "size must be a defined PlanetSize");
            Contract.Requires(Enum.IsDefined(typeof(Element), mainElement), "mainElement must be a defined Element");
            return true;
        }

        /// <summary>True when <paramref name="offering"/> is free or <paramref name="stock"/> covers its optional material cost.</summary>
        /// <remarks>
        /// Pre: stock != null; size, offering.Kind, and offering.Element defined.
        /// Post: true iff !offering.HasOffering or stock holds OfferingCost(size, offering.Element).
        /// Side effects: none.
        /// </remarks>
        public static bool CanLaunch(MaterialInventory stock, PlanetSize size, in StarRiftOffering offering)
        {
            Contract.Requires(stock != null, "stock must not be null");
            Contract.Requires(Enum.IsDefined(typeof(PlanetSize), size), "size must be a defined PlanetSize");
            Contract.Requires(Enum.IsDefined(typeof(StarRiftOfferingKind), offering.Kind), "offering.Kind must be defined");
            if (!offering.HasOffering)
            {
                return true;
            }

            MaterialStack cost = OfferingCost(size, offering.Element);
            return stock.Count(cost.Key) >= cost.Qty;
        }

        /// <summary>Free base Star Rift entry (GD-06): validates preconditions and succeeds without consuming materials.</summary>
        /// <remarks>
        /// Pre: stock != null; size and mainElement defined.
        /// Post: returns true leaving stock untouched.
        /// Side effects: none.
        /// </remarks>
        public static bool TryPayLaunchCost(MaterialInventory stock, PlanetSize size, Element mainElement)
        {
            Contract.Requires(stock != null, "stock must not be null");
            Contract.Requires(Enum.IsDefined(typeof(PlanetSize), size), "size must be a defined PlanetSize");
            Contract.Requires(Enum.IsDefined(typeof(Element), mainElement), "mainElement must be a defined Element");
            return true;
        }

        /// <summary>Atomically consumes the optional offering cost from <paramref name="stock"/>, or succeeds free when <see cref="StarRiftOffering.Free"/>.</summary>
        /// <remarks>
        /// Pre: stock != null; size, offering.Kind, and offering.Element defined.
        /// Post: returns true without mutation if !offering.HasOffering; otherwise returns true and deducts OfferingCost iff affordable.
        /// Side effects: mutates stock iff offering.HasOffering and affordable.
        /// </remarks>
        public static bool TryPayLaunchCost(MaterialInventory stock, PlanetSize size, in StarRiftOffering offering)
        {
            Contract.Requires(stock != null, "stock must not be null");
            Contract.Requires(Enum.IsDefined(typeof(PlanetSize), size), "size must be a defined PlanetSize");
            Contract.Requires(Enum.IsDefined(typeof(StarRiftOfferingKind), offering.Kind), "offering.Kind must be defined");
            if (!offering.HasOffering)
            {
                return true;
            }

            MaterialStack cost = OfferingCost(size, offering.Element);
            return stock.TryConsume(new[] { cost });
        }
    }
}
