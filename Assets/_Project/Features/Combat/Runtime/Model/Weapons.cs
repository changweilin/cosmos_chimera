using Cosmimera.Core.Contracts;
using Cosmimera.GameData;

namespace Cosmimera.Combat
{
    /// <summary>Engagement distance band of a weapon (docs/design/crafting.md#武器數值模型).</summary>
    public enum WeaponRange
    {
        Melee = 0,
        Ranged = 1,
    }

    /// <summary>Yin/Yang polarity of a weapon; 1★/2★ weapons are Balanced and match both.</summary>
    public enum WeaponPolarity
    {
        Balanced = 0,
        Yin = 1,
        Yang = 2,
    }

    /// <summary>
    /// Animation weapon group shared across similar weapon types and unarmed combat
    /// (Data/character-anims/character-anims.json#weapon_anim_groups).
    /// </summary>
    public enum WeaponAnimGroup
    {
        UnarmedFist = 0,
        Sword1H = 1,
        Sword2H = 2,
        Axe1H = 3,
        AxeHammer2H = 4,
        DaggerWand1H = 5,
        Staff2H = 6,
        Spear2H = 7,
        BowShieldOffhand = 8,
        StaffCannon2H = 9,
    }

    /// <summary>Per-hand offensive affixes that only apply when the weapon matches the cast move's distance and polarity.</summary>
    /// <remarks>Pre: constructed with bounded deltas. Post: immutable. Side effects: none.</remarks>
    public readonly struct WeaponAffixes
    {
        /// <summary>Initializes a <see cref="WeaponAffixes"/> instance.</summary>
        /// <remarks>Pre: arguments satisfy type invariants. Post: returns an immutable value populated with the supplied arguments. Side effects: none.</remarks>
        public WeaponAffixes(int accuracyDelta, int critRateDelta, int critDamageDelta, int cdPercentDelta)
        {
            AccuracyDelta = accuracyDelta;
            CritRateDelta = critRateDelta;
            CritDamageDelta = critDamageDelta;
            CdPercentDelta = cdPercentDelta;
        }

        public int AccuracyDelta { get; }
        public int CritRateDelta { get; }
        public int CritDamageDelta { get; }
        public int CdPercentDelta { get; }
    }

    /// <summary>
    /// Extra on-hit mechanic of an unconventional weapon, paid for with a lower base multiplier
    /// (crafting.md#武器數值模型, Q-A42). Numbers: Data/balance.json#weapon_traits.
    /// </summary>
    public enum WeaponTrait
    {
        /// <summary>No extra mechanic.</summary>
        None = 0,
        /// <summary>Sickle / scythe: a damaging hit may add a stacking bleed.</summary>
        Bleed = 1,
        /// <summary>Blowgun: ailment buildup of its casts is raised.</summary>
        AilmentBoost = 2,
        /// <summary>War banner: timed effects its casts give the caster or allies are stronger.</summary>
        BuffBoost = 3,
        /// <summary>Flail: lowers the block value of a blocking target.</summary>
        BlockPierce = 4,
        /// <summary>Sling: hits fill the target's stagger gauge faster.</summary>
        StaggerBoost = 5,
        /// <summary>Harpoon gun: a damaging hit pulls a non-boss target toward the caster instead of knocking it back.</summary>
        Pull = 6,
    }

    /// <summary>One held weapon's base numbers (docs/design/crafting.md#武器數值模型).</summary>
    /// <remarks>Pre: built through the constructor. Post: immutable. Side effects: none.</remarks>
    public readonly struct WeaponProfile
    {
        /// <summary>Creates a melee balanced weapon profile (backward-compatible overload).</summary>
        /// <remarks>
        /// Pre: element defined; 0 &lt;= elementMastery &lt;= DamageModel.MaxMasteryPercent;
        ///      1 &lt;= powerPermille &lt;= DamageModel.MaxWeaponPermille; 100 &lt;= speedPermille &lt;= 10000.
        /// Post: properties equal the arguments; Range == Melee, Polarity == Balanced, AnimGroup == Sword1H. Side effects: none.
        /// </remarks>
        public WeaponProfile(Element element, int elementMastery, int powerPermille, int speedPermille)
            : this(element, elementMastery, powerPermille, speedPermille, WeaponRange.Melee, WeaponPolarity.Balanced, default, WeaponAnimGroup.Sword1H)
        {
        }

        /// <summary>Creates a weapon profile with explicit range band, polarity, optional offensive affixes, animation group
        /// and weapon trait.</summary>
        /// <remarks>
        /// Pre: element, range, polarity, animGroup, trait defined; 0 &lt;= elementMastery &lt;= DamageModel.MaxMasteryPercent;
        ///      1 &lt;= powerPermille &lt;= DamageModel.MaxWeaponPermille; 100 &lt;= speedPermille &lt;= 10000.
        /// Post: properties equal the arguments. Side effects: none.
        /// </remarks>
        public WeaponProfile(Element element, int elementMastery, int powerPermille, int speedPermille,
            WeaponRange range, WeaponPolarity polarity, in WeaponAffixes affixes = default,
            WeaponAnimGroup animGroup = WeaponAnimGroup.Sword1H, WeaponTrait trait = WeaponTrait.None)
        {
            Contract.Requires(System.Enum.IsDefined(typeof(WeaponTrait), trait), "weapon trait must be defined");
            Trait = trait;
            Contract.Requires(System.Enum.IsDefined(typeof(Element), element), "weapon element must be defined");
            Contract.Requires(System.Enum.IsDefined(typeof(WeaponRange), range), "weapon range must be defined");
            Contract.Requires(System.Enum.IsDefined(typeof(WeaponPolarity), polarity), "weapon polarity must be defined");
            Contract.Requires(System.Enum.IsDefined(typeof(WeaponAnimGroup), animGroup), "weapon animGroup must be defined");
            Contract.Requires(elementMastery >= 0 && elementMastery <= DamageModel.MaxMasteryPercent, "elementMastery out of range");
            Contract.Requires(powerPermille >= 1 && powerPermille <= DamageModel.MaxWeaponPermille, "powerPermille out of range");
            Contract.Requires(speedPermille >= 100 && speedPermille <= 10000, "speedPermille must be 100..10000");
            Element = element;
            ElementMastery = elementMastery;
            PowerPermille = powerPermille;
            SpeedPermille = speedPermille;
            Range = range;
            Polarity = polarity;
            Affixes = affixes;
            AnimGroup = animGroup;
        }

        /// <summary>Weapon element; its mastery bonus applies only to moves of this element.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public Element Element { get; }

        /// <summary>Mastery added to a cast of <see cref="Element"/> while this weapon is the active hand.</summary>
        /// <remarks>Pre: none. Post: 0..MaxMasteryPercent. Side effects: none.</remarks>
        public int ElementMastery { get; }

        /// <summary>Base attack multiplier on move power, permille (1000 = ×1).</summary>
        /// <remarks>Pre: none. Post: 1..MaxWeaponPermille. Side effects: none.</remarks>
        public int PowerPermille { get; }

        /// <summary>Base attack speed, permille; every cooldown is divided by it.</summary>
        /// <remarks>Pre: none. Post: 100..10000. Side effects: none.</remarks>
        public int SpeedPermille { get; }

        /// <summary>Melee or ranged engagement band.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public WeaponRange Range { get; }

        /// <summary>Yin, Yang, or Balanced (1★/2★ weapons match both).</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public WeaponPolarity Polarity { get; }

        /// <summary>Per-hand offensive affixes applied only when the weapon matches the move.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public WeaponAffixes Affixes { get; }

        /// <summary>Extra on-hit mechanic; applies only on casts where this hand matches the move (like the multipliers).</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public WeaponTrait Trait { get; }

        /// <summary>Shared character animation group for this weapon (defaults to <see cref="WeaponAnimGroup.Sword1H"/>).</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public WeaponAnimGroup AnimGroup { get; }

        /// <summary>Returns true iff this weapon's range band matches <paramref name="rangeClass"/>.</summary>
        /// <remarks>
        /// REQ: docs/design/crafting.md#武器數值模型 (GD-02 soft synergy).
        /// Pre: rangeClass defined. Post: true iff Melee weapon with Melee move, or Ranged weapon with Mid/Long move.
        /// Side effects: none.
        /// </remarks>
        public bool MatchesRange(RangeClass rangeClass) =>
            (Range == WeaponRange.Melee) == (rangeClass == RangeClass.Melee);

        /// <summary>Returns true iff this weapon carries an explicit Yin/Yang polarity matching <paramref name="polarity"/>.</summary>
        /// <remarks>
        /// REQ: docs/design/crafting.md#武器數值模型 (GD-02 soft synergy: only explicit 3-star polarity weapons grant the polarity resonance bonus).
        /// Pre: polarity defined. Post: true iff (Yin, Yin) or (Yang, Yang); false for Balanced.
        /// Side effects: none.
        /// </remarks>
        public bool MatchesExplicitPolarity(Polarity polarity) =>
            (Polarity == WeaponPolarity.Yin && polarity == GameData.Polarity.Yin) ||
            (Polarity == WeaponPolarity.Yang && polarity == GameData.Polarity.Yang);

        /// <summary>
        /// Returns true iff this weapon matches <paramref name="rangeClass"/> and (when <paramref name="dealsDamage"/>)
        /// <paramref name="polarity"/>.
        /// </summary>
        /// <remarks>
        /// REQ: docs/design/crafting.md#武器數值模型 — pure effect moves check distance only.
        /// Pre: rangeClass and polarity defined.
        /// Post: true iff distance matches and (not dealsDamage or Balanced or polarity matches).
        /// Side effects: none.
        /// </remarks>
        public bool MatchesMove(RangeClass rangeClass, bool dealsDamage, Polarity polarity)
        {
            if (!MatchesRange(rangeClass)) return false;
            if (!dealsDamage || Polarity == WeaponPolarity.Balanced) return true;
            return MatchesExplicitPolarity(polarity);
        }
    }

    /// <summary>Block mechanic a special shield adds on top of block.shield_permille (combat.md#格擋, Q-A41).</summary>
    public enum ShieldTrait
    {
        /// <summary>Ordinary shield (or grimoire): block value only.</summary>
        None = 0,
        /// <summary>Spiked shield: every blocked hit returns block.thorns_percent of the move's damage.</summary>
        Thorns = 1,
        /// <summary>Mirror shield: a perfect block of a projectile returns block.mirror_reflect_percent instead of reflect_percent.</summary>
        Mirror = 2,
        /// <summary>Pavise: while blocking the holder cannot move and hits from the front cone are fully blocked.</summary>
        Planted = 3,
    }

    /// <summary>Weapons a combatant swings, with grip bonuses folded in; default is unarmed (no change to casts).</summary>
    /// <remarks>
    /// REQ: docs/design/crafting.md#穿戴與數值 — two-handed +35% damage, dual wield alternates hands with +25% speed,
    /// a shield raises the block value. Grip bonuses arrive as data (Data/balance.json#equipment).
    /// Pre: built through the constructor or default. Post: immutable. Side effects: none.
    /// </remarks>
    public readonly struct WeaponLoadout
    {
        /// <summary>Default resonance bonus when weapon range matches move range class, percent (GD-02).</summary>
        /// <remarks>Pre: none. Post: constant 10. Side effects: none.</remarks>
        public const int DefaultRangeSynergyDamagePercent = 10;

        /// <summary>Default resonance bonus when explicit 3-star weapon polarity matches move polarity, percent (GD-02).</summary>
        /// <remarks>Pre: none. Post: constant 8. Side effects: none.</remarks>
        public const int DefaultPolaritySynergyDamagePercent = 8;

        /// <summary>Creates a loadout of zero, one or two alternating hands.</summary>
        /// <remarks>
        /// Pre: handCount 0..2; second hand only when handCount == 2; 0 &lt;= powerBonusPercent &lt;= 500;
        ///      0 &lt;= speedBonusPercent &lt;= 500.
        /// Post: properties equal the arguments; CanAttackWhileBlocking inferred for Sword1H single-hand + shield. Side effects: none.
        /// </remarks>
        public WeaponLoadout(int handCount, in WeaponProfile first, in WeaponProfile second, int powerBonusPercent,
            int speedBonusPercent, bool hasShield)
            : this(handCount, first, second, powerBonusPercent, speedBonusPercent, hasShield,
                hasShield && handCount == 1 && first.AnimGroup == WeaponAnimGroup.Sword1H, ShieldTrait.None,
                DefaultRangeSynergyDamagePercent, DefaultPolaritySynergyDamagePercent)
        {
        }

        /// <summary>Creates a loadout of zero, one or two alternating hands with explicit guard-attack capability.</summary>
        /// <remarks>
        /// Pre: handCount 0..2; 0 &lt;= powerBonusPercent &lt;= 500; 0 &lt;= speedBonusPercent &lt;= 500;
        ///      canAttackWhileBlocking requires hasShield &amp;&amp; handCount == 1.
        /// Post: properties equal the arguments. Side effects: none.
        /// </remarks>
        public WeaponLoadout(int handCount, in WeaponProfile first, in WeaponProfile second, int powerBonusPercent,
            int speedBonusPercent, bool hasShield, bool canAttackWhileBlocking)
            : this(handCount, first, second, powerBonusPercent, speedBonusPercent, hasShield, canAttackWhileBlocking,
                ShieldTrait.None, DefaultRangeSynergyDamagePercent, DefaultPolaritySynergyDamagePercent)
        {
        }

        /// <summary>Creates a loadout whose shield carries a block mechanic.</summary>
        /// <remarks>
        /// Pre: as the guard-attack constructor; shieldTrait defined; shieldTrait != None requires hasShield.
        /// Post: properties equal the arguments. Side effects: none.
        /// </remarks>
        public WeaponLoadout(int handCount, in WeaponProfile first, in WeaponProfile second, int powerBonusPercent,
            int speedBonusPercent, bool hasShield, bool canAttackWhileBlocking, ShieldTrait shieldTrait)
            : this(handCount, first, second, powerBonusPercent, speedBonusPercent, hasShield, canAttackWhileBlocking,
                shieldTrait, DefaultRangeSynergyDamagePercent, DefaultPolaritySynergyDamagePercent)
        {
        }

        /// <summary>Creates a loadout whose shield carries a block mechanic and explicit soft-synergy bonuses (GD-02).</summary>
        /// <remarks>
        /// Pre: as the shield-trait constructor; rangeSynergyDamagePercent and polaritySynergyDamagePercent in 0..200.
        /// Post: properties equal the arguments. Side effects: none.
        /// </remarks>
        public WeaponLoadout(int handCount, in WeaponProfile first, in WeaponProfile second, int powerBonusPercent,
            int speedBonusPercent, bool hasShield, bool canAttackWhileBlocking, ShieldTrait shieldTrait,
            int rangeSynergyDamagePercent, int polaritySynergyDamagePercent)
        {
            Contract.Requires(shieldTrait >= ShieldTrait.None && shieldTrait <= ShieldTrait.Planted, "undefined ShieldTrait");
            Contract.Requires(shieldTrait == ShieldTrait.None || hasShield, "a shield trait requires a shield");
            Contract.Requires(rangeSynergyDamagePercent >= 0 && rangeSynergyDamagePercent <= 200,
                "rangeSynergyDamagePercent must be 0..200");
            Contract.Requires(polaritySynergyDamagePercent >= 0 && polaritySynergyDamagePercent <= 200,
                "polaritySynergyDamagePercent must be 0..200");
            ShieldTrait = shieldTrait;
            Contract.Requires(handCount >= 0 && handCount <= 2, "handCount must be 0..2");
            Contract.Requires(powerBonusPercent >= 0 && powerBonusPercent <= 500, "powerBonusPercent must be 0..500");
            Contract.Requires(speedBonusPercent >= 0 && speedBonusPercent <= 500, "speedBonusPercent must be 0..500");
            Contract.Requires(!canAttackWhileBlocking || (hasShield && handCount == 1),
                "guard-attack requires a shield and one-handed weapon");
            HandCount = handCount;
            First = first;
            Second = second;
            PowerBonusPercent = powerBonusPercent;
            SpeedBonusPercent = speedBonusPercent;
            HasShield = hasShield;
            CanAttackWhileBlocking = canAttackWhileBlocking;
            RangeSynergyDamagePercent = rangeSynergyDamagePercent;
            PolaritySynergyDamagePercent = polaritySynergyDamagePercent;
        }

        /// <summary>Resonance damage bonus when weapon range matches the cast move's range class, percent (GD-02).</summary>
        /// <remarks>Pre: none. Post: 0..200. Side effects: none.</remarks>
        public int RangeSynergyDamagePercent { get; }

        /// <summary>Resonance damage bonus when explicit Yin/Yang weapon polarity matches a damaging move, percent (GD-02).</summary>
        /// <remarks>Pre: none. Post: 0..200. Side effects: none.</remarks>
        public int PolaritySynergyDamagePercent { get; }

        /// <summary>Number of weapons; two means casts alternate first/second.</summary>
        /// <remarks>Pre: none. Post: 0..2. Side effects: none.</remarks>
        public int HandCount { get; }

        /// <summary>First (main-hand) weapon; meaningless when HandCount == 0.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public WeaponProfile First { get; }

        /// <summary>Second (off-hand) weapon; meaningless unless HandCount == 2.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public WeaponProfile Second { get; }

        /// <summary>Grip damage bonus applied on top of the weapon multiplier (two-handed).</summary>
        /// <remarks>Pre: none. Post: 0..500. Side effects: none.</remarks>
        public int PowerBonusPercent { get; }

        /// <summary>Grip attack-speed bonus applied on top of the weapon speed (dual wield).</summary>
        /// <remarks>Pre: none. Post: 0..500. Side effects: none.</remarks>
        public int SpeedBonusPercent { get; }

        /// <summary>Whether a shield is held, raising block to block.shield_permille.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool HasShield { get; }

        /// <summary>Block mechanic of the held shield.</summary>
        /// <remarks>Pre: none. Post: None unless HasShield. Side effects: none.</remarks>
        public ShieldTrait ShieldTrait { get; }

        /// <summary>True when a one-handed sword is paired with a shield so attacks can be cast during block (at reduced damage).</summary>
        /// <remarks>Pre: none. Post: implies HasShield &amp;&amp; HandCount == 1. Side effects: none.</remarks>
        public bool CanAttackWhileBlocking { get; }

        /// <summary>Primary idle/locomotion weapon animation group for this loadout (UnarmedFist when unarmed or shield-only).</summary>
        /// <remarks>Pre: none. Post: defined WeaponAnimGroup. Side effects: none.</remarks>
        public WeaponAnimGroup PrimaryAnimGroup => HandCount == 0 ? WeaponAnimGroup.UnarmedFist : First.AnimGroup;

        /// <summary>Animation group for the <paramref name="castIndex"/>-th cast (alternates hands when dual-wielding).</summary>
        /// <remarks>Pre: castIndex >= 0. Post: UnarmedFist when HandCount == 0, else the swinging hand's AnimGroup. Side effects: none.</remarks>
        public WeaponAnimGroup AnimGroupForCast(long castIndex)
        {
            Contract.Requires(castIndex >= 0, "castIndex must be >= 0");
            return HandCount == 0 ? WeaponAnimGroup.UnarmedFist : Hand(castIndex).AnimGroup;
        }

        /// <summary>Hand used by the <paramref name="castIndex"/>-th accepted cast.</summary>
        /// <remarks>Pre: HandCount >= 1; castIndex >= 0. Post: First for even indexes or one hand; Second otherwise. Side effects: none.</remarks>
        public WeaponProfile Hand(long castIndex)
        {
            Contract.Requires(HandCount >= 1 && castIndex >= 0, "needs a weapon and a nonnegative cast index");
            return HandCount == 2 && (castIndex & 1) == 1 ? Second : First;
        }

        /// <summary>Power multiplier of <paramref name="hand"/> with the grip bonus, permille.</summary>
        /// <remarks>Pre: hand constructed. Post: 1..DamageModel.MaxWeaponPermille. Side effects: none.</remarks>
        public int PowerPermille(in WeaponProfile hand)
        {
            long p = ((long)hand.PowerPermille * (100 + PowerBonusPercent) + 50) / 100;
            return p < 1 ? 1 : p > DamageModel.MaxWeaponPermille ? DamageModel.MaxWeaponPermille : (int)p;
        }

        /// <summary>Power multiplier of <paramref name="hand"/> with grip bonus and soft-synergy resonance, permille (GD-02).</summary>
        /// <remarks>
        /// Pre: hand constructed; rangeClass and polarity defined.
        /// Post: 1..DamageModel.MaxWeaponPermille; multiplies <see cref="PowerPermille(in WeaponProfile)"/> by
        ///       (100 + rangeBonus + polarityBonus) / 100 rounded half up.
        /// Side effects: none.
        /// </remarks>
        public int PowerPermille(in WeaponProfile hand, RangeClass rangeClass, bool dealsDamage, Polarity polarity)
        {
            int baseWithGrip = PowerPermille(hand);
            int synergyPercent = 0;
            if (hand.MatchesRange(rangeClass))
            {
                synergyPercent += RangeSynergyDamagePercent;
            }

            if (dealsDamage && hand.MatchesExplicitPolarity(polarity))
            {
                synergyPercent += PolaritySynergyDamagePercent;
            }

            if (synergyPercent == 0)
            {
                return baseWithGrip;
            }

            long p = ((long)baseWithGrip * (100 + synergyPercent) + 50L) / 100L;
            return p < 1 ? 1 : p > DamageModel.MaxWeaponPermille ? DamageModel.MaxWeaponPermille : (int)p;
        }

        /// <summary>Attack speed of <paramref name="hand"/> with the grip bonus, permille.</summary>
        /// <remarks>Pre: hand constructed. Post: >= 100. Side effects: none.</remarks>
        public int SpeedPermille(in WeaponProfile hand)
        {
            long s = ((long)hand.SpeedPermille * (100 + SpeedBonusPercent) + 50) / 100;
            return s > int.MaxValue ? int.MaxValue : (int)s;
        }
    }
}
