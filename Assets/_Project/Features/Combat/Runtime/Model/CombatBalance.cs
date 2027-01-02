using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using UnityEngine;

namespace Cosmimera.Combat
{
    /// <summary>
    /// Wild territory radius per habit (<c>Data/balance.json#ai.territory_mm</c>). REQ: combat.md#野生領域
    /// (D0-E2, 2026-11-10), creature-ecology.md#習性; the radii themselves are provisional (Q-C35).
    /// </summary>
    /// <remarks>Pre: build through the constructor. Post: immutable. Side effects: none.</remarks>
    public sealed class TerritoryTuning
    {
        /// <summary>Creates validated radii.</summary>
        /// <remarks>
        /// Pre: 0 &lt;= each radius &lt; Encounter.DisengageRadiusM (in mm); a radius at or beyond the disengage
        ///      distance would re-engage the moment a fight ends.
        /// Post: RadiusMm returns the matching argument. Side effects: allocates this instance.
        /// </remarks>
        public TerritoryTuning(int avoidantMm, int vigilantMm, int tolerantMm, int territorialMm, int aggressiveMm,
            int dominantMm)
        {
            const int limitMm = (int)(Encounter.DisengageRadiusM * 1000f);
            Contract.Requires(avoidantMm >= 0 && avoidantMm < limitMm, "territory_mm.avoidant must be 0..disengage");
            Contract.Requires(vigilantMm >= 0 && vigilantMm < limitMm, "territory_mm.vigilant must be 0..disengage");
            Contract.Requires(tolerantMm >= 0 && tolerantMm < limitMm, "territory_mm.tolerant must be 0..disengage");
            Contract.Requires(territorialMm >= 0 && territorialMm < limitMm, "territory_mm.territorial must be 0..disengage");
            Contract.Requires(aggressiveMm >= 0 && aggressiveMm < limitMm, "territory_mm.aggressive must be 0..disengage");
            Contract.Requires(dominantMm >= 0 && dominantMm < limitMm, "territory_mm.dominant must be 0..disengage");
            _radiusMm = new int[6];
            _radiusMm[(int)Habit.Tolerant] = tolerantMm;
            _radiusMm[(int)Habit.Avoidant] = avoidantMm;
            _radiusMm[(int)Habit.Aggressive] = aggressiveMm;
            _radiusMm[(int)Habit.Vigilant] = vigilantMm;
            _radiusMm[(int)Habit.Territorial] = territorialMm;
            _radiusMm[(int)Habit.Dominant] = dominantMm;
        }

        // Indexed by the Habit value (Tolerant 0, Avoidant 1, Aggressive 2, Vigilant 3, Territorial 4, Dominant 5).
        private readonly int[] _radiusMm;

        /// <summary>Territory radius in mm for <paramref name="habit"/>.</summary>
        /// <remarks>Pre: habit defined. Post: >= 0. Side effects: none.</remarks>
        public int RadiusMm(Habit habit)
        {
            Contract.Requires(habit >= Habit.Tolerant && habit <= Habit.Dominant, "undefined Habit");
            return _radiusMm[(int)habit];
        }
    }

    /// <summary>
    /// Body radii that keep characters and creatures from passing through each other (<c>Data/balance.json#ai.body_mm</c>).
    /// REQ: combat.md#實體碰撞 (D0-W2, 2026-11-10); the values were confirmed by the user (Q-D2, 2026-11-10).
    /// </summary>
    /// <remarks>Pre: build through the constructor. Post: immutable. Side effects: none.</remarks>
    public sealed class CollisionTuning
    {
        // Only rejects unit mix-ups (m vs mm); no creature body is anywhere near 10 m.
        private const int MaxBodyMm = 10000;

        /// <summary>Creates validated body radii.</summary>
        /// <remarks>
        /// Pre: every radius 1..10000 mm.
        /// Post: BodyMm returns the matching argument; CharacterMm == characterMm.
        /// Side effects: allocates this instance.
        /// </remarks>
        public CollisionTuning(int xsMm, int sMm, int mMm, int lMm, int xlMm, int characterMm)
        {
            Contract.Requires(xsMm >= 1 && xsMm <= MaxBodyMm, "body_mm.xs must be 1..10000");
            Contract.Requires(sMm >= 1 && sMm <= MaxBodyMm, "body_mm.s must be 1..10000");
            Contract.Requires(mMm >= 1 && mMm <= MaxBodyMm, "body_mm.m must be 1..10000");
            Contract.Requires(lMm >= 1 && lMm <= MaxBodyMm, "body_mm.l must be 1..10000");
            Contract.Requires(xlMm >= 1 && xlMm <= MaxBodyMm, "body_mm.xl must be 1..10000");
            Contract.Requires(characterMm >= 1 && characterMm <= MaxBodyMm, "body_mm.character must be 1..10000");
            _bodyMm = new int[5];
            _bodyMm[(int)CreatureSizeClass.XS] = xsMm;
            _bodyMm[(int)CreatureSizeClass.S] = sMm;
            _bodyMm[(int)CreatureSizeClass.M] = mMm;
            _bodyMm[(int)CreatureSizeClass.L] = lMm;
            _bodyMm[(int)CreatureSizeClass.XL] = xlMm;
            CharacterMm = characterMm;
        }

        // Indexed by the CreatureSizeClass value (XS == 4, see its remarks).
        private readonly int[] _bodyMm;

        /// <summary>Body radius (mm) of the player character.</summary>
        /// <remarks>Pre: none. Post: 1..10000. Side effects: none.</remarks>
        public int CharacterMm { get; }

        /// <summary>Body radius (mm) of a creature of <paramref name="sizeClass"/> (before the boss scale).</summary>
        /// <remarks>Pre: sizeClass defined. Post: 1..10000. Side effects: none.</remarks>
        public int BodyMm(CreatureSizeClass sizeClass)
        {
            Contract.Requires(sizeClass >= CreatureSizeClass.S && sizeClass <= CreatureSizeClass.XS,
                "undefined CreatureSizeClass");
            return _bodyMm[(int)sizeClass];
        }
    }

    /// <summary>
    /// Boss enrage stages (<c>Data/balance.json#boss.enrage</c>): below each HP line the boss moves faster and its
    /// cooldowns shorten. REQ: combat.md#BOSS-階段 (Q-C48 「狂暴：移速與 CD 加成」; values provisional, Q-C53).
    /// </summary>
    /// <remarks>Pre: build through the constructor. Post: immutable. Side effects: none.</remarks>
    public sealed class BossEnrageTuning
    {
        private readonly int[] _hpBelowPercent;
        private readonly int[] _moveSpeedPercent;
        private readonly int[] _cdPercent;

        /// <summary>Creates validated stages; stage k (1-based) holds while HP·100 &lt; hpBelowPercent[k-1]·MaxHp.</summary>
        /// <remarks>
        /// Pre: three non-null arrays of equal length 1..8; hpBelowPercent strictly decreasing within 1..99;
        ///      moveSpeedPercent 0..100; cdPercent -100..0 (a stage never slows the boss down).
        /// Post: StageCount == length; accessors return the arguments. Side effects: copies the arrays.
        /// </remarks>
        public BossEnrageTuning(int[] hpBelowPercent, int[] moveSpeedPercent, int[] cdPercent)
        {
            Contract.Requires(hpBelowPercent != null && moveSpeedPercent != null && cdPercent != null,
                "boss.enrage arrays must be present");
            Contract.Requires(hpBelowPercent.Length >= 1 && hpBelowPercent.Length <= 8 &&
                moveSpeedPercent.Length == hpBelowPercent.Length && cdPercent.Length == hpBelowPercent.Length,
                "boss.enrage needs 1..8 stages with matching lengths");
            for (int i = 0; i < hpBelowPercent.Length; i++)
            {
                Contract.Requires(hpBelowPercent[i] >= 1 && hpBelowPercent[i] <= 99, "enrage HP line must be 1..99");
                Contract.Requires(i == 0 || hpBelowPercent[i] < hpBelowPercent[i - 1], "enrage HP lines must decrease");
                Contract.Requires(moveSpeedPercent[i] >= 0 && moveSpeedPercent[i] <= 100, "enrage speed must be 0..100");
                Contract.Requires(cdPercent[i] >= -100 && cdPercent[i] <= 0, "enrage cd must be -100..0");
            }

            _hpBelowPercent = (int[])hpBelowPercent.Clone();
            _moveSpeedPercent = (int[])moveSpeedPercent.Clone();
            _cdPercent = (int[])cdPercent.Clone();
        }

        /// <summary>Number of stages after the opening one.</summary>
        /// <remarks>Pre: none. Post: 1..8. Side effects: none.</remarks>
        public int StageCount => _hpBelowPercent.Length;

        /// <summary>Deepest stage whose HP line lies above <paramref name="hp"/>; 0 = not enraged.</summary>
        /// <remarks>
        /// Strict like on_hp_below so exactly 66 % HP is still the opening stage.
        /// Pre: maxHp >= 1; 0 &lt;= hp &lt;= maxHp. Post: 0..StageCount. Side effects: none.
        /// </remarks>
        public int StageFor(int hp, int maxHp)
        {
            Contract.Requires(maxHp >= 1 && hp >= 0 && hp <= maxHp, "need 0 <= hp <= maxHp, maxHp >= 1");
            int stage = 0;
            for (int i = 0; i < _hpBelowPercent.Length; i++)
            {
                if ((long)hp * 100 < (long)_hpBelowPercent[i] * maxHp) stage = i + 1;
            }

            return stage;
        }

        /// <summary>Relative move-speed bonus of <paramref name="stage"/>, percent.</summary>
        /// <remarks>Pre: 1 &lt;= stage &lt;= StageCount. Post: 0..100. Side effects: none.</remarks>
        public int MoveSpeedPercent(int stage)
        {
            Contract.Requires(stage >= 1 && stage <= StageCount, "stage out of range");
            return _moveSpeedPercent[stage - 1];
        }

        /// <summary>Relative cooldown change of <paramref name="stage"/> for every element, percent.</summary>
        /// <remarks>Pre: 1 &lt;= stage &lt;= StageCount. Post: -100..0. Side effects: none.</remarks>
        public int CdPercent(int stage)
        {
            Contract.Requires(stage >= 1 && stage <= StageCount, "stage out of range");
            return _cdPercent[stage - 1];
        }
    }

    /// <summary>
    /// Stagger gauge and knockback (<c>Data/balance.json#stagger</c>). REQ: combat.md#失衡與擊退 (Q-C46; values Q-C53).
    /// </summary>
    /// <remarks>Pre: build through the constructor. Post: immutable. Side effects: none.</remarks>
    public sealed class StaggerTuning
    {
        /// <summary>Creates validated stagger tuning.</summary>
        /// <remarks>
        /// Pre: gaugeHpPermille 1..10000; regenDelayMs 0..600000; regenPermillePerS 0..1000; durationMs 1..600000;
        ///      damageTakenBonusPercent 0..1000; knockbackHpPermille 1..10000; knockbackMm 0..36000.
        /// Post: properties equal the arguments. Side effects: none.
        /// </remarks>
        public StaggerTuning(int gaugeHpPermille, int regenDelayMs, int regenPermillePerS, int durationMs,
            int damageTakenBonusPercent, int knockbackHpPermille, int knockbackMm)
        {
            Contract.Requires(gaugeHpPermille >= 1 && gaugeHpPermille <= 10000, "stagger.gauge_hp_permille must be 1..10000");
            Contract.Requires(regenDelayMs >= 0 && regenDelayMs <= 600000, "stagger.regen_delay_ms must be 0..600000");
            Contract.Requires(regenPermillePerS >= 0 && regenPermillePerS <= 1000, "stagger.regen_permille_per_s must be 0..1000");
            Contract.Requires(durationMs >= 1 && durationMs <= 600000, "stagger.duration_ms must be 1..600000");
            Contract.Requires(damageTakenBonusPercent >= 0 && damageTakenBonusPercent <= 1000,
                "stagger.damage_taken_bonus_percent must be 0..1000");
            Contract.Requires(knockbackHpPermille >= 1 && knockbackHpPermille <= 10000,
                "stagger.knockback_hp_permille must be 1..10000");
            Contract.Requires(knockbackMm >= 0 && knockbackMm <= 36000, "stagger.knockback_mm must be 0..36000");
            GaugeHpPermille = gaugeHpPermille;
            RegenDelayMs = regenDelayMs;
            RegenPermillePerS = regenPermillePerS;
            DurationMs = durationMs;
            DamageTakenBonusPercent = damageTakenBonusPercent;
            KnockbackHpPermille = knockbackHpPermille;
            KnockbackMm = knockbackMm;
        }

        /// <summary>Gauge capacity as permille of max HP.</summary>
        /// <remarks>Pre: none. Post: 1..10000. Side effects: none.</remarks>
        public int GaugeHpPermille { get; }

        /// <summary>Time after the last damage before the gauge starts draining.</summary>
        /// <remarks>Pre: none. Post: 0..600000. Side effects: none.</remarks>
        public int RegenDelayMs { get; }

        /// <summary>Gauge drained per second, as permille of its capacity.</summary>
        /// <remarks>Pre: none. Post: 0..1000. Side effects: none.</remarks>
        public int RegenPermillePerS { get; }

        /// <summary>How long a stagger lasts.</summary>
        /// <remarks>Pre: none. Post: 1..600000. Side effects: none.</remarks>
        public int DurationMs { get; }

        /// <summary>Extra damage taken while staggered, percent.</summary>
        /// <remarks>Pre: none. Post: 0..1000. Side effects: none.</remarks>
        public int DamageTakenBonusPercent { get; }

        /// <summary>One hit dealing at least this permille of max HP knocks the target back.</summary>
        /// <remarks>Pre: none. Post: 1..10000. Side effects: none.</remarks>
        public int KnockbackHpPermille { get; }

        /// <summary>Knockback distance on the ground.</summary>
        /// <remarks>Pre: none. Post: 0..36000. Side effects: none.</remarks>
        public int KnockbackMm { get; }

        /// <summary>Gauge capacity in HP for a combatant with <paramref name="maxHp"/>.</summary>
        /// <remarks>Pre: maxHp >= 1. Post: >= 1. Side effects: none.</remarks>
        public int CapacityHp(int maxHp)
        {
            Contract.Requires(maxHp >= 1, "maxHp must be >= 1");
            return (int)System.Math.Max(1L, (long)maxHp * GaugeHpPermille / 1000);
        }
    }

    /// <summary>
    /// Planet-size bound on ranged distances, derived from the horizon (<c>Data/balance.json#ranged_distance</c>).
    /// REQ: docs/design/derived-stats.md#星球射程上限 (Q-D1, user 2026-11-11; k and h proposed by SOL, Q-D1-R320-sol.md).
    /// </summary>
    /// <remarks>
    /// All-integer so every peer derives the same cap from the same radius: cap = min(cap_mm, isqrt(K²(2rH + H²)) / 1000)
    /// with r = floor(R × 1000) mm. The horizon is never rounded on its own first (that loses 1 mm at R=320).
    /// Pre: constructed via public factory/constructor with valid arguments. Post: maintains instance invariants across member calls. Side effects: mutates instance state only where documented per method.
    /// </remarks>
    public sealed class HorizonRangeTuning
    {
        /// <summary>Largest eye height accepted; keeps K²·N inside Int64 up to R = 8000 m.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int MaxEyeHeightMm = 10000;

        /// <summary>Creates a validated horizon bound.</summary>
        /// <remarks>
        /// Pre: 1 &lt;= factorPermille &lt;= 1000; 1 &lt;= eyeHeightMm &lt;= MaxEyeHeightMm; capMm >= 1.
        /// Post: properties return the arguments. Side effects: allocates this instance.
        /// </remarks>
        public HorizonRangeTuning(int factorPermille, int eyeHeightMm, int capMm)
        {
            Contract.Requires(factorPermille >= 1 && factorPermille <= 1000,
                "ranged_distance.horizon_factor_permille must be 1..1000");
            Contract.Requires(eyeHeightMm >= 1 && eyeHeightMm <= MaxEyeHeightMm,
                "ranged_distance.horizon_eye_height_mm must be 1..10000");
            Contract.Requires(capMm >= 1, "cap_mm must be >= 1");
            FactorPermille = factorPermille;
            EyeHeightMm = eyeHeightMm;
            GlobalCapMm = capMm;
        }

        /// <summary>k in permille: share of the horizon a ranged move may reach.</summary>
        /// <remarks>Pre: none. Post: 1..1000. Side effects: none.</remarks>
        public int FactorPermille { get; }

        /// <summary>h: the balance reference eye height in mm (not the live camera height).</summary>
        /// <remarks>Pre: none. Post: 1..MaxEyeHeightMm. Side effects: none.</remarks>
        public int EyeHeightMm { get; }

        /// <summary>The planet-independent cap (ranged_distance.cap_mm).</summary>
        /// <remarks>Pre: none. Post: >= 1. Side effects: none.</remarks>
        public int GlobalCapMm { get; }

        /// <summary>Ranged-distance cap in mm on a planet of radius <paramref name="radiusM"/>.</summary>
        /// <remarks>
        /// Pre: 0 &lt; radiusM &lt;= 8000 (PlanetConfig's range).
        /// Post: 0 &lt;= result &lt;= GlobalCapMm; non-decreasing in radiusM; == floor(k·sqrt(2rH + H²)) when below the global cap.
        /// Side effects: none (pure).
        /// </remarks>
        public int CapMm(float radiusM)
        {
            Contract.Requires(radiusM > 0f && radiusM <= 8000f, "radius must be in (0, 8000] m");
            // double × 1000 is exact for every float radius, so floor is the only quantization.
            long r = (long)Math.Floor((double)radiusM * 1000d);
            long h = EyeHeightMm;
            long k = FactorPermille;
            long n = checked(2L * r * h + h * h);
            long t = checked(k * k * n);
            long cap = IntSqrt(t) / 1000L;
            return cap >= GlobalCapMm ? GlobalCapMm : (int)cap;
        }

        // Bisection on q with q <= t / q, so the search never forms q² and cannot overflow (SOL Q-D1 A).
        private static long IntSqrt(long t)
        {
            if (t < 2L)
            {
                return t;
            }

            long lo = 1L;
            long hi = Math.Min(t, 3037000499L) + 1L;
            while (hi - lo > 1L)
            {
                long m = lo + (hi - lo) / 2L;
                if (m <= t / m)
                {
                    lo = m;
                }
                else
                {
                    hi = m;
                }
            }

            return lo;
        }
    }

    /// <summary>Grip and soft-synergy bonuses for held weapons (<c>Data/balance.json#equipment</c>). REQ: crafting.md#穿戴與數值 (values provisional).</summary>
    /// <remarks>Pre: build through the constructor. Post: immutable. Side effects: none.</remarks>
    public sealed class GripTuning
    {
        /// <summary>Default damage resonance bonus when weapon range matches move range class, percent (GD-02).</summary>
        /// <remarks>Pre: none. Post: constant 10. Side effects: none.</remarks>
        public const int DefaultRangeSynergyDamagePercent = 10;

        /// <summary>Default damage resonance bonus when 3-star weapon polarity matches move polarity, percent (GD-02).</summary>
        /// <remarks>Pre: none. Post: constant 8. Side effects: none.</remarks>
        public const int DefaultPolaritySynergyDamagePercent = 8;

        /// <summary>Creates validated grip and weapon-synergy bonuses.</summary>
        /// <remarks>
        /// Pre: grip bonuses 0..500; synergy bonuses 0..200.
        /// Post: properties equal the arguments. Side effects: none.
        /// </remarks>
        public GripTuning(int twoHandedDamagePercent, int dualWieldSpeedPercent,
            int rangeSynergyDamagePercent = DefaultRangeSynergyDamagePercent,
            int polaritySynergyDamagePercent = DefaultPolaritySynergyDamagePercent)
        {
            Contract.Requires(twoHandedDamagePercent >= 0 && twoHandedDamagePercent <= 500, "equipment.two_handed_damage_percent must be 0..500");
            Contract.Requires(dualWieldSpeedPercent >= 0 && dualWieldSpeedPercent <= 500, "equipment.dual_wield_speed_percent must be 0..500");
            Contract.Requires(rangeSynergyDamagePercent >= 0 && rangeSynergyDamagePercent <= 200, "equipment.range_synergy_damage_percent must be 0..200");
            Contract.Requires(polaritySynergyDamagePercent >= 0 && polaritySynergyDamagePercent <= 200, "equipment.polarity_synergy_damage_percent must be 0..200");
            TwoHandedDamagePercent = twoHandedDamagePercent;
            DualWieldSpeedPercent = dualWieldSpeedPercent;
            RangeSynergyDamagePercent = rangeSynergyDamagePercent;
            PolaritySynergyDamagePercent = polaritySynergyDamagePercent;
        }

        /// <summary>Damage bonus while holding a two-handed weapon.</summary>
        /// <remarks>Pre: none. Post: 0..500. Side effects: none.</remarks>
        public int TwoHandedDamagePercent { get; }

        /// <summary>Attack-speed bonus while dual wielding.</summary>
        /// <remarks>Pre: none. Post: 0..500. Side effects: none.</remarks>
        public int DualWieldSpeedPercent { get; }

        /// <summary>Resonance damage bonus when weapon range matches the cast move's range class, percent (GD-02).</summary>
        /// <remarks>Pre: none. Post: 0..200. Side effects: none.</remarks>
        public int RangeSynergyDamagePercent { get; }

        /// <summary>Resonance damage bonus when an explicit Yin/Yang weapon matches a damaging move's polarity, percent (GD-02).</summary>
        /// <remarks>Pre: none. Post: 0..200. Side effects: none.</remarks>
        public int PolaritySynergyDamagePercent { get; }
    }

    /// <summary>
    /// Block, stance gauge and perfect block (<c>Data/balance.json#block</c>). REQ: combat.md#格擋 (Q-C56; values provisional).
    /// </summary>
    /// <remarks>Pre: build through the constructor. Post: immutable. Side effects: none.</remarks>
    public sealed class BlockTuning
    {
        /// <summary>Default sword+shield guard-attack damage multiplier, permille (half damage).</summary>
        /// <remarks>Pre: none. Post: constant 500. Side effects: none.</remarks>
        public const int DefaultGuardAttackDamagePermille = 500;

        /// <summary>Default spiked-shield return on every blocked hit, percent of the move's damage.</summary>
        /// <remarks>Pre: none. Post: constant 10. Side effects: none.</remarks>
        public const int DefaultThornsPercent = 10;

        /// <summary>Default mirror-shield return on a perfect block of a projectile, percent of the move's damage.</summary>
        /// <remarks>Pre: none. Post: constant 100. Side effects: none.</remarks>
        public const int DefaultMirrorReflectPercent = 100;

        /// <summary>Default cooldown (ms) before a non-parried press-to-parry attempt may arm another perfect window (GD-02).</summary>
        /// <remarks>Pre: none. Post: constant 450. Side effects: none.</remarks>
        public const int DefaultPerfectCooldownMs = 450;

        /// <summary>Default pavise front cone half angle, degrees.</summary>
        /// <remarks>Pre: none. Post: constant 60. Side effects: none.</remarks>
        public const int DefaultPlantedFrontHalfAngleDeg = 60;

        /// <summary>Creates validated block tuning.</summary>
        /// <remarks>
        /// Pre: basePermille 0..1000; stanceHpPermille 1..10000; stanceRegenDelayMs 0..600000; stanceRegenPermillePerS
        ///      0..1000; guardBreakMs 1..600000; perfectWindowMs 0..1000; moveSpeedPermille 0..1000; reflectPercent 0..1000;
        ///      basePermille &lt;= shieldPermille &lt;= 1000; guardAttackDamagePermille 1..1000; thornsPercent 0..1000;
        ///      mirrorReflectPercent 0..1000; plantedFrontHalfAngleDeg 1..180; spikedShieldPermille, mirrorShieldPermille
        ///      and plantedShieldPermille are -1 (= shieldPermille) or basePermille..shieldPermille.
        /// Post: properties equal the arguments (-1 replaced by shieldPermille). Side effects: none.
        /// </remarks>
        public BlockTuning(int basePermille, int stanceHpPermille, int stanceRegenDelayMs, int stanceRegenPermillePerS,
            int guardBreakMs, int perfectWindowMs, int moveSpeedPermille, int reflectPercent, int shieldPermille,
            int guardAttackDamagePermille = DefaultGuardAttackDamagePermille, int thornsPercent = DefaultThornsPercent,
            int mirrorReflectPercent = DefaultMirrorReflectPercent,
            int plantedFrontHalfAngleDeg = DefaultPlantedFrontHalfAngleDeg, int spikedShieldPermille = -1,
            int mirrorShieldPermille = -1, int plantedShieldPermille = -1,
            int perfectCooldownMs = DefaultPerfectCooldownMs)
        {
            Contract.Requires(perfectCooldownMs >= 0 && perfectCooldownMs <= 10000, "block.perfect_cooldown_ms must be 0..10000");
            PerfectCooldownMs = perfectCooldownMs;
            Contract.Requires(thornsPercent >= 0 && thornsPercent <= 1000, "block.thorns_percent must be 0..1000");
            Contract.Requires(mirrorReflectPercent >= 0 && mirrorReflectPercent <= 1000,
                "block.mirror_reflect_percent must be 0..1000");
            Contract.Requires(plantedFrontHalfAngleDeg >= 1 && plantedFrontHalfAngleDeg <= 180,
                "block.planted_front_half_angle_deg must be 1..180");
            ThornsPercent = thornsPercent;
            MirrorReflectPercent = mirrorReflectPercent;
            PlantedFrontHalfAngleDeg = plantedFrontHalfAngleDeg;
            Contract.Requires(shieldPermille >= basePermille && shieldPermille <= 1000, "block.shield_permille must be base_permille..1000");
            ShieldPermille = shieldPermille;
            SpikedShieldPermille = SpecialShieldPermille(spikedShieldPermille, basePermille, shieldPermille,
                "block.spiked_shield_permille");
            MirrorShieldPermille = SpecialShieldPermille(mirrorShieldPermille, basePermille, shieldPermille,
                "block.mirror_shield_permille");
            PlantedShieldPermille = SpecialShieldPermille(plantedShieldPermille, basePermille, shieldPermille,
                "block.pavise_shield_permille");
            Contract.Requires(guardAttackDamagePermille >= 1 && guardAttackDamagePermille <= 1000,
                "block.guard_attack_damage_permille must be 1..1000");
            GuardAttackDamagePermille = guardAttackDamagePermille;
            Contract.Requires(reflectPercent >= 0 && reflectPercent <= 1000, "block.reflect_percent must be 0..1000");
            ReflectPercent = reflectPercent;
            Contract.Requires(basePermille >= 0 && basePermille <= 1000, "block.base_permille must be 0..1000");
            Contract.Requires(stanceHpPermille >= 1 && stanceHpPermille <= 10000, "block.stance_hp_permille must be 1..10000");
            Contract.Requires(stanceRegenDelayMs >= 0 && stanceRegenDelayMs <= 600000,
                "block.stance_regen_delay_ms must be 0..600000");
            Contract.Requires(stanceRegenPermillePerS >= 0 && stanceRegenPermillePerS <= 1000,
                "block.stance_regen_permille_per_s must be 0..1000");
            Contract.Requires(guardBreakMs >= 1 && guardBreakMs <= 600000, "block.guard_break_ms must be 1..600000");
            Contract.Requires(perfectWindowMs >= 0 && perfectWindowMs <= 1000, "block.perfect_window_ms must be 0..1000");
            Contract.Requires(moveSpeedPermille >= 0 && moveSpeedPermille <= 1000, "block.move_speed_permille must be 0..1000");
            BasePermille = basePermille;
            StanceHpPermille = stanceHpPermille;
            StanceRegenDelayMs = stanceRegenDelayMs;
            StanceRegenPermillePerS = stanceRegenPermillePerS;
            GuardBreakMs = guardBreakMs;
            PerfectWindowMs = perfectWindowMs;
            MoveSpeedPermille = moveSpeedPermille;
        }

        /// <summary>Damage removed by a block without a shield, permille.</summary>
        /// <remarks>Pre: none. Post: 0..1000. Side effects: none.</remarks>
        public int BasePermille { get; }

        /// <summary>Damage removed by a block while holding a shield, permille (crafting.md#穿戴與數值).</summary>
        /// <remarks>Pre: none. Post: BasePermille..1000. Side effects: none.</remarks>
        public int ShieldPermille { get; }

        /// <summary>Spiked shield block value, permille; at most ShieldPermille because thorns are its gain (Q-A41).</summary>
        /// <remarks>Pre: none. Post: BasePermille..ShieldPermille. Side effects: none.</remarks>
        public int SpikedShieldPermille { get; }

        /// <summary>Mirror shield block value, permille; at most ShieldPermille because the projectile reflect is its gain.</summary>
        /// <remarks>Pre: none. Post: BasePermille..ShieldPermille. Side effects: none.</remarks>
        public int MirrorShieldPermille { get; }

        /// <summary>Pavise block value outside its front cone, permille; at most ShieldPermille (Q-A41).</summary>
        /// <remarks>Pre: none. Post: BasePermille..ShieldPermille. Side effects: none.</remarks>
        public int PlantedShieldPermille { get; }

        /// <summary>Block value of a shield with <paramref name="trait"/>; None (incl. grimoire) is ShieldPermille.</summary>
        /// <remarks>Pre: trait is a defined ShieldTrait. Post: BasePermille..ShieldPermille. Side effects: none.</remarks>
        public int ShieldPermilleFor(ShieldTrait trait)
        {
            Contract.Requires(System.Enum.IsDefined(typeof(ShieldTrait), trait), "trait must be a defined ShieldTrait");
            switch (trait)
            {
                case ShieldTrait.Thorns: return SpikedShieldPermille;
                case ShieldTrait.Mirror: return MirrorShieldPermille;
                case ShieldTrait.Planted: return PlantedShieldPermille;
                default: return ShieldPermille;
            }
        }

        // REQ: combat.md#格擋 (Q-A41) — a shield with an extra mechanic never blocks more than an ordinary shield.
        private static int SpecialShieldPermille(int value, int basePermille, int shieldPermille, string key)
        {
            if (value == -1)
            {
                return shieldPermille;
            }

            Contract.Requires(value >= basePermille && value <= shieldPermille, key + " must be base_permille..shield_permille");
            return value;
        }

        /// <summary>Damage scale for sword+shield guard-attacks performed while blocking, permille (combat.md#格擋).</summary>
        /// <remarks>Pre: none. Post: 1..1000 (default 500 = half damage). Side effects: none.</remarks>
        public int GuardAttackDamagePermille { get; }

        /// <summary>Stance gauge capacity as permille of max HP.</summary>
        /// <remarks>Pre: none. Post: 1..10000. Side effects: none.</remarks>
        public int StanceHpPermille { get; }

        /// <summary>Time without blocking before the stance gauge starts recovering.</summary>
        /// <remarks>Pre: none. Post: 0..600000. Side effects: none.</remarks>
        public int StanceRegenDelayMs { get; }

        /// <summary>Stance recovered per second, permille of capacity.</summary>
        /// <remarks>Pre: none. Post: 0..1000. Side effects: none.</remarks>
        public int StanceRegenPermillePerS { get; }

        /// <summary>Stun after the stance gauge fills (no block, cast or movement).</summary>
        /// <remarks>Pre: none. Post: 1..600000. Side effects: none.</remarks>
        public int GuardBreakMs { get; }

        /// <summary>A hit landing at most this long after the block key was pressed is a perfect block.</summary>
        /// <remarks>Pre: none. Post: 0..1000. Side effects: none.</remarks>
        public int PerfectWindowMs { get; }

        /// <summary>Cooldown (ms) after pressing block before another perfect-block window can arm; reset on parry (GD-02).</summary>
        /// <remarks>Pre: none. Post: 0..10000. Side effects: none.</remarks>
        public int PerfectCooldownMs { get; }

        /// <summary>Perfect-block counter-damage, percent of the blocked move's damage against the attacker (Q-C59).</summary>
        /// <remarks>Pre: none. Post: 0..1000. Side effects: none.</remarks>
        public int ReflectPercent { get; }

        /// <summary>Spiked shield: counter-damage on every blocked hit, percent of the blocked move's damage (Q-A41).</summary>
        /// <remarks>Pre: none. Post: 0..1000. Side effects: none.</remarks>
        public int ThornsPercent { get; }

        /// <summary>Mirror shield: perfect-block counter-damage against a projectile, replacing ReflectPercent (Q-A41).</summary>
        /// <remarks>Pre: none. Post: 0..1000. Side effects: none.</remarks>
        public int MirrorReflectPercent { get; }

        /// <summary>Pavise: half angle of the front cone whose hits a planted block stops completely (Q-A41).</summary>
        /// <remarks>Pre: none. Post: 1..180. Side effects: none.</remarks>
        public int PlantedFrontHalfAngleDeg { get; }

        /// <summary>Move speed while blocking, permille of normal.</summary>
        /// <remarks>Pre: none. Post: 0..1000. Side effects: none.</remarks>
        public int MoveSpeedPermille { get; }

        /// <summary>Stance gauge capacity for a unit with <paramref name="maxHp"/>.</summary>
        /// <remarks>Pre: maxHp >= 1. Post: >= 1. Side effects: none.</remarks>
        public int CapacityHp(int maxHp)
        {
            Contract.Requires(maxHp >= 1, "maxHp must be >= 1");
            return (int)System.Math.Max(1L, (long)maxHp * StanceHpPermille / 1000);
        }
    }

    /// <summary>
    /// Numbers of the unconventional-weapon mechanics (<c>Data/balance.json#weapon_traits</c>; crafting.md#武器數值模型,
    /// Q-A42). The weapons pay for them with a lower base multiplier in their item data.
    /// </summary>
    /// <remarks>Pre: build through the constructor. Post: immutable. Side effects: none.</remarks>
    public sealed class WeaponTraitTuning
    {
        /// <summary>Creates validated weapon-trait tuning.</summary>
        /// <remarks>
        /// Pre: bleedChancePercent 0..100; bleedTickPercent 1..100; bleedDurationMs 1000..60000; bleedMaxStacks 1..20;
        ///      ailmentBuildupBonusPercent 0..1000; buffBonusPercent 0..1000; blockPiercePoints 0..100;
        ///      staggerBonusPercent 0..1000; pullMm 0..20000.
        /// Post: properties equal the arguments. Side effects: none.
        /// </remarks>
        public WeaponTraitTuning(int bleedChancePercent, int bleedTickPercent, int bleedDurationMs, int bleedMaxStacks,
            int ailmentBuildupBonusPercent, int buffBonusPercent, int blockPiercePoints, int staggerBonusPercent, int pullMm)
        {
            Contract.Requires(bleedChancePercent >= 0 && bleedChancePercent <= 100, "weapon_traits.bleed_chance_percent must be 0..100");
            Contract.Requires(bleedTickPercent >= 1 && bleedTickPercent <= 100, "weapon_traits.bleed_tick_percent must be 1..100");
            Contract.Requires(bleedDurationMs >= 1000 && bleedDurationMs <= 60000,
                "weapon_traits.bleed_duration_ms must be 1000..60000");
            Contract.Requires(bleedMaxStacks >= 1 && bleedMaxStacks <= 20, "weapon_traits.bleed_max_stacks must be 1..20");
            Contract.Requires(ailmentBuildupBonusPercent >= 0 && ailmentBuildupBonusPercent <= 1000,
                "weapon_traits.ailment_buildup_bonus_percent must be 0..1000");
            Contract.Requires(buffBonusPercent >= 0 && buffBonusPercent <= 1000, "weapon_traits.buff_bonus_percent must be 0..1000");
            Contract.Requires(blockPiercePoints >= 0 && blockPiercePoints <= 100, "weapon_traits.block_pierce_points must be 0..100");
            Contract.Requires(staggerBonusPercent >= 0 && staggerBonusPercent <= 1000,
                "weapon_traits.stagger_bonus_percent must be 0..1000");
            Contract.Requires(pullMm >= 0 && pullMm <= 20000, "weapon_traits.pull_mm must be 0..20000");
            BleedChancePercent = bleedChancePercent;
            BleedTickPercent = bleedTickPercent;
            BleedDurationMs = bleedDurationMs;
            BleedMaxStacks = bleedMaxStacks;
            AilmentBuildupBonusPercent = ailmentBuildupBonusPercent;
            BuffBonusPercent = buffBonusPercent;
            BlockPiercePoints = blockPiercePoints;
            StaggerBonusPercent = staggerBonusPercent;
            PullMm = pullMm;
        }

        /// <summary>Bleed: chance that a damaging hit adds a stack, percent.</summary>
        /// <remarks>Pre: none. Post: 0..100. Side effects: none.</remarks>
        public int BleedChancePercent { get; }

        /// <summary>Bleed: damage per stack per second, percent of the hit that added the stack.</summary>
        /// <remarks>Pre: none. Post: 1..100. Side effects: none.</remarks>
        public int BleedTickPercent { get; }

        /// <summary>Bleed: time after the latest stack until every stack ends.</summary>
        /// <remarks>Pre: none. Post: 1000..60000. Side effects: none.</remarks>
        public int BleedDurationMs { get; }

        /// <summary>Bleed: most stacks at once; a hit at the cap only refreshes the duration.</summary>
        /// <remarks>Pre: none. Post: 1..20. Side effects: none.</remarks>
        public int BleedMaxStacks { get; }

        /// <summary>Blowgun: extra ailment buildup on its casts, percent.</summary>
        /// <remarks>Pre: none. Post: 0..1000. Side effects: none.</remarks>
        public int AilmentBuildupBonusPercent { get; }

        /// <summary>War banner: extra magnitude of the timed effects its casts give, percent.</summary>
        /// <remarks>Pre: none. Post: 0..1000. Side effects: none.</remarks>
        public int BuffBonusPercent { get; }

        /// <summary>Flail: block value points removed from a blocking target.</summary>
        /// <remarks>Pre: none. Post: 0..100. Side effects: none.</remarks>
        public int BlockPiercePoints { get; }

        /// <summary>Sling: extra stagger gauge fill from its hits, percent.</summary>
        /// <remarks>Pre: none. Post: 0..1000. Side effects: none.</remarks>
        public int StaggerBonusPercent { get; }

        /// <summary>Harpoon gun: pull distance toward the caster, millimetres.</summary>
        /// <remarks>Pre: none. Post: 0..20000. Side effects: none.</remarks>
        public int PullMm { get; }
    }

    /// <summary>
    /// Player-side creature roll (<c>Data/balance.json#creature_roll</c>). REQ: combat.md#完美閃避 (Q-C55: the main
    /// creature rolls during combat; values mirror the character roll).
    /// </summary>
    /// <remarks>Pre: build through the constructor. Post: immutable. Side effects: none.</remarks>
    public sealed class CreatureRollTuning
    {
        /// <summary>Creates validated roll tuning.</summary>
        /// <remarks>
        /// Pre: durationMs 1..10000; 0 &lt;= perfectDodgeMs &lt;= invulnerableMs &lt;= durationMs; cooldownMs >= durationMs
        ///      and &lt;= 60000; distanceHeightPermille 0..10000.
        /// Post: properties equal the arguments. Side effects: none.
        /// </remarks>
        public CreatureRollTuning(int durationMs, int invulnerableMs, int cooldownMs, int perfectDodgeMs,
            int distanceHeightPermille)
        {
            Contract.Requires(distanceHeightPermille >= 0 && distanceHeightPermille <= 10000,
                "creature_roll.distance_height_permille must be 0..10000");
            DistanceHeightPermille = distanceHeightPermille;
            Contract.Requires(durationMs >= 1 && durationMs <= 10000, "creature_roll.duration_ms must be 1..10000");
            Contract.Requires(invulnerableMs >= 0 && invulnerableMs <= durationMs,
                "creature_roll.invulnerable_ms must be 0..duration_ms");
            Contract.Requires(perfectDodgeMs >= 0 && perfectDodgeMs <= invulnerableMs,
                "creature_roll.perfect_dodge_ms must be 0..invulnerable_ms");
            Contract.Requires(cooldownMs >= durationMs && cooldownMs <= 60000,
                "creature_roll.cooldown_ms must be duration_ms..60000");
            DurationMs = durationMs;
            InvulnerableMs = invulnerableMs;
            CooldownMs = cooldownMs;
            PerfectDodgeMs = perfectDodgeMs;
        }

        /// <summary>Roll length.</summary>
        /// <remarks>Pre: none. Post: 1..10000. Side effects: none.</remarks>
        public int DurationMs { get; }

        /// <summary>I-frames from the roll start, half-open [start, start + InvulnerableMs).</summary>
        /// <remarks>Pre: none. Post: 0..DurationMs. Side effects: none.</remarks>
        public int InvulnerableMs { get; }

        /// <summary>Time from one roll start to the next allowed start.</summary>
        /// <remarks>Pre: none. Post: DurationMs..60000. Side effects: none.</remarks>
        public int CooldownMs { get; }

        /// <summary>Roll distance as permille of the creature's height (2 × its collision radius; Q-C58).</summary>
        /// <remarks>Pre: none. Post: 0..10000. Side effects: none.</remarks>
        public int DistanceHeightPermille { get; }

        /// <summary>Contact within this long of the roll start is a perfect dodge (the attacker staggers).</summary>
        /// <remarks>Pre: none. Post: 0..InvulnerableMs. Side effects: none.</remarks>
        public int PerfectDodgeMs { get; }
    }

    /// <summary>
    /// Overload gauge tuning (<c>Data/balance.json#overload_gauge</c>). REQ: docs/design/combat.md#強化招式.
    /// </summary>
    /// <remarks>Pre: build through the constructor or <see cref="Default"/>. Post: immutable. Side effects: none.</remarks>
    public sealed class OverloadGaugeTuning
    {
        /// <summary>Default tuning matching <c>Data/balance.json#overload_gauge</c>.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public static readonly OverloadGaugeTuning Default = new OverloadGaugeTuning(1000, 250, 80, 50, 160, 160);

        /// <summary>Creates validated overload gauge tuning.</summary>
        /// <remarks>
        /// Pre: max 1..10000; segmentCost 1..max; gains 0..max.
        /// Post: properties equal the arguments. Side effects: none.
        /// </remarks>
        public OverloadGaugeTuning(int max, int segmentCost, int gainOnHit, int gainOnDamageTaken,
            int gainOnPerfectBlock, int gainOnPerfectDodge)
        {
            Contract.Requires(max >= 1 && max <= 10000, "overload_gauge.max must be 1..10000");
            Contract.Requires(segmentCost >= 1 && segmentCost <= max, "overload_gauge.segment_cost must be 1..max");
            Contract.Requires(gainOnHit >= 0 && gainOnHit <= max, "overload_gauge.gain_on_hit must be 0..max");
            Contract.Requires(gainOnDamageTaken >= 0 && gainOnDamageTaken <= max, "overload_gauge.gain_on_damage_taken must be 0..max");
            Contract.Requires(gainOnPerfectBlock >= 0 && gainOnPerfectBlock <= max, "overload_gauge.gain_on_perfect_block must be 0..max");
            Contract.Requires(gainOnPerfectDodge >= 0 && gainOnPerfectDodge <= max, "overload_gauge.gain_on_perfect_dodge must be 0..max");
            Max = max;
            SegmentCost = segmentCost;
            GainOnHit = gainOnHit;
            GainOnDamageTaken = gainOnDamageTaken;
            GainOnPerfectBlock = gainOnPerfectBlock;
            GainOnPerfectDodge = gainOnPerfectDodge;
        }

        /// <summary>Maximum gauge capacity.</summary>
        /// <remarks>Pre: none. Post: 1..10000. Side effects: none.</remarks>
        public int Max { get; }

        /// <summary>Cost of one Plus Move segment.</summary>
        /// <remarks>Pre: none. Post: 1..Max. Side effects: none.</remarks>
        public int SegmentCost { get; }

        /// <summary>Gauge gained when a hostile cast hits.</summary>
        /// <remarks>Pre: none. Post: 0..Max. Side effects: none.</remarks>
        public int GainOnHit { get; }

        /// <summary>Gauge gained when taking hostile damage.</summary>
        /// <remarks>Pre: none. Post: 0..Max. Side effects: none.</remarks>
        public int GainOnDamageTaken { get; }

        /// <summary>Gauge gained on a perfect block.</summary>
        /// <remarks>Pre: none. Post: 0..Max. Side effects: none.</remarks>
        public int GainOnPerfectBlock { get; }

        /// <summary>Gauge gained on a perfect dodge.</summary>
        /// <remarks>Pre: none. Post: 0..Max. Side effects: none.</remarks>
        public int GainOnPerfectDodge { get; }
    }

    /// <summary>
    /// Plus Move upgrade multipliers (<c>Data/balance.json#plus_move</c>). REQ: docs/design/combat.md#強化招式.
    /// </summary>
    /// <remarks>Pre: build through the constructor or <see cref="Default"/>. Post: immutable. Side effects: none.</remarks>
    public sealed class PlusMoveTuning
    {
        /// <summary>Default tuning matching <c>Data/balance.json#plus_move</c>.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public static readonly PlusMoveTuning Default = new PlusMoveTuning(20, 30, 25, 35, 30, 30, 20);

        /// <summary>Creates validated Plus Move tuning.</summary>
        /// <remarks>
        /// Pre: damageBonusPercent 0..200; weaknessDamageBonusPercent 0..300; blockPierceMinPercent 0..100;
        ///      durationBonusPercent 0..200; healBonusPercent 0..200; ailmentBuildupBonusPercent 0..200; rangeBonusPercent 0..200.
        /// Post: properties equal the arguments. Side effects: none.
        /// </remarks>
        public PlusMoveTuning(int damageBonusPercent, int weaknessDamageBonusPercent, int blockPierceMinPercent,
            int durationBonusPercent, int healBonusPercent, int ailmentBuildupBonusPercent, int rangeBonusPercent)
        {
            Contract.Requires(damageBonusPercent >= 0 && damageBonusPercent <= 200, "plus_move.damage_bonus_percent must be 0..200");
            Contract.Requires(weaknessDamageBonusPercent >= 0 && weaknessDamageBonusPercent <= 300,
                "plus_move.weakness_damage_bonus_percent must be 0..300");
            Contract.Requires(blockPierceMinPercent >= 0 && blockPierceMinPercent <= 100,
                "plus_move.block_pierce_min_percent must be 0..100");
            Contract.Requires(durationBonusPercent >= 0 && durationBonusPercent <= 200,
                "plus_move.duration_bonus_percent must be 0..200");
            Contract.Requires(healBonusPercent >= 0 && healBonusPercent <= 200, "plus_move.heal_bonus_percent must be 0..200");
            Contract.Requires(ailmentBuildupBonusPercent >= 0 && ailmentBuildupBonusPercent <= 200,
                "plus_move.ailment_buildup_bonus_percent must be 0..200");
            Contract.Requires(rangeBonusPercent >= 0 && rangeBonusPercent <= 200, "plus_move.range_bonus_percent must be 0..200");
            DamageBonusPercent = damageBonusPercent;
            WeaknessDamageBonusPercent = weaknessDamageBonusPercent;
            BlockPierceMinPercent = blockPierceMinPercent;
            DurationBonusPercent = durationBonusPercent;
            HealBonusPercent = healBonusPercent;
            AilmentBuildupBonusPercent = ailmentBuildupBonusPercent;
            RangeBonusPercent = rangeBonusPercent;
        }

        /// <summary>Bonus percent to normal Plus Move damage.</summary>
        /// <remarks>Pre: none. Post: 0..200. Side effects: none.</remarks>
        public int DamageBonusPercent { get; }

        /// <summary>Bonus percent when hitting an elemental weakness (resist &lt; 100).</summary>
        /// <remarks>Pre: none. Post: 0..300. Side effects: none.</remarks>
        public int WeaknessDamageBonusPercent { get; }

        /// <summary>Minimum percent of pre-block damage preserved through a normal block.</summary>
        /// <remarks>Pre: none. Post: 0..100. Side effects: none.</remarks>
        public int BlockPierceMinPercent { get; }

        /// <summary>Bonus percent to timed effects and field lifetime.</summary>
        /// <remarks>Pre: none. Post: 0..200. Side effects: none.</remarks>
        public int DurationBonusPercent { get; }

        /// <summary>Bonus percent to instant healing.</summary>
        /// <remarks>Pre: none. Post: 0..200. Side effects: none.</remarks>
        public int HealBonusPercent { get; }

        /// <summary>Bonus percent to ailment buildup.</summary>
        /// <remarks>Pre: none. Post: 0..200. Side effects: none.</remarks>
        public int AilmentBuildupBonusPercent { get; }

        /// <summary>Bonus percent to AoE radius/width and cast range.</summary>
        /// <remarks>Pre: none. Post: 0..200. Side effects: none.</remarks>
        public int RangeBonusPercent { get; }
    }

    /// <summary>
    /// Three-stage alert, backstrike, elite scaling, and trainer battle ring tuning (<c>Data/balance.json#encounter_stealth</c>).
    /// REQ: docs/design/combat.md#野生領域, docs/design/trainer-battles.md#生成與遭遇.
    /// </summary>
    /// <remarks>Pre: build through the constructor or <see cref="Default"/>. Post: immutable. Side effects: none.</remarks>
    public sealed class StealthEncounterTuning
    {
        /// <summary>Default tuning matching <c>Data/balance.json#encounter_stealth</c>.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public static readonly StealthEncounterTuning Default =
            new StealthEncounterTuning(400, 1000, 65, 60, 900, 450, 300, 1250, 500, 500, 28000);

        /// <summary>Creates validated stealth encounter tuning.</summary>
        /// <remarks>
        /// Pre: 1 &lt;= suspiciousThreshold &lt; alertThreshold &lt;= 10000; angles in 1..180; rates &gt;= 0;
        ///      eliteSizePermille 1000..3000; stagger permilles 0..1000; battleRingRadiusMm 1000..100000.
        /// Post: properties equal the arguments. Side effects: none.
        /// </remarks>
        public StealthEncounterTuning(int suspiciousThreshold, int alertThreshold, int visionHalfAngleDeg,
            int backstrikeHalfAngleDeg, int fillPerSecFront, int fillPerSecSide, int decayPerSec,
            int eliteSizePermille, int eliteBackstrikeStaggerPermille, int bossBackstrikeStaggerPermille,
            int battleRingRadiusMm)
        {
            Contract.Requires(suspiciousThreshold >= 1 && suspiciousThreshold < alertThreshold && alertThreshold <= 10000,
                "encounter_stealth thresholds must satisfy 1 <= suspicious < alert <= 10000");
            Contract.Requires(visionHalfAngleDeg >= 1 && visionHalfAngleDeg <= 180, "vision_half_angle_deg must be 1..180");
            Contract.Requires(backstrikeHalfAngleDeg >= 1 && backstrikeHalfAngleDeg <= 180,
                "backstrike_half_angle_deg must be 1..180");
            Contract.Requires(fillPerSecFront >= 0 && fillPerSecSide >= 0 && decayPerSec >= 0,
                "alert gauge rates must be >= 0");
            Contract.Requires(eliteSizePermille >= 1000 && eliteSizePermille <= 3000,
                "elite_size_permille must be 1000..3000");
            Contract.Requires(eliteBackstrikeStaggerPermille >= 0 && eliteBackstrikeStaggerPermille <= 1000 &&
                bossBackstrikeStaggerPermille >= 0 && bossBackstrikeStaggerPermille <= 1000,
                "backstrike stagger permilles must be 0..1000");
            Contract.Requires(battleRingRadiusMm >= 1000 && battleRingRadiusMm <= 100000,
                "battle_ring_radius_mm must be 1000..100000");
            SuspiciousThreshold = suspiciousThreshold;
            AlertThreshold = alertThreshold;
            VisionHalfAngleDeg = visionHalfAngleDeg;
            BackstrikeHalfAngleDeg = backstrikeHalfAngleDeg;
            FillPerSecFront = fillPerSecFront;
            FillPerSecSide = fillPerSecSide;
            DecayPerSec = decayPerSec;
            EliteSizePermille = eliteSizePermille;
            EliteBackstrikeStaggerPermille = eliteBackstrikeStaggerPermille;
            BossBackstrikeStaggerPermille = bossBackstrikeStaggerPermille;
            BattleRingRadiusMm = battleRingRadiusMm;
        }

        /// <summary>Alert gauge value where Unaware transitions to Suspicious (?).</summary>
        /// <remarks>Pre: none. Post: 1..AlertThreshold-1. Side effects: none.</remarks>
        public int SuspiciousThreshold { get; }

        /// <summary>Alert gauge value where Suspicious transitions to Alerted (!).</summary>
        /// <remarks>Pre: none. Post: &gt; SuspiciousThreshold. Side effects: none.</remarks>
        public int AlertThreshold { get; }

        /// <summary>Vision cone half-angle in degrees.</summary>
        /// <remarks>Pre: none. Post: 1..180. Side effects: none.</remarks>
        public int VisionHalfAngleDeg { get; }

        /// <summary>Backstrike rear cone half-angle in degrees.</summary>
        /// <remarks>Pre: none. Post: 1..180. Side effects: none.</remarks>
        public int BackstrikeHalfAngleDeg { get; }

        /// <summary>Alert gauge fill rate per second when inside front vision cone.</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int FillPerSecFront { get; }

        /// <summary>Alert gauge fill rate per second when outside front vision cone.</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int FillPerSecSide { get; }

        /// <summary>Alert gauge decay rate per second when out of detection range.</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int DecayPerSec { get; }

        /// <summary>Body and collision scale factor for Elite creatures, in permille (1250 = 1.25x).</summary>
        /// <remarks>Pre: none. Post: 1000..3000. Side effects: none.</remarks>
        public int EliteSizePermille { get; }

        /// <summary>Stagger duration permille applied on an Elite backstrike (500 = 50%).</summary>
        /// <remarks>Pre: none. Post: 0..1000. Side effects: none.</remarks>
        public int EliteBackstrikeStaggerPermille { get; }

        /// <summary>Stagger gauge buildup permille applied on a BOSS backstrike (500 = 50%).</summary>
        /// <remarks>Pre: none. Post: 0..1000. Side effects: none.</remarks>
        public int BossBackstrikeStaggerPermille { get; }

        /// <summary>Trainer battle ring radius in mm.</summary>
        /// <remarks>Pre: none. Post: 1000..100000. Side effects: none.</remarks>
        public int BattleRingRadiusMm { get; }

        /// <summary>Trainer battle ring radius in metres.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float BattleRingRadiusM => BattleRingRadiusMm * 0.001f;
    }

    /// <summary>
    /// BotW advanced chemistry engine constants (<c>Data/balance.json#chemistry</c>).
    /// REQ: docs/design/destructibles.md#進階元素環境互動.
    /// </summary>
    /// <remarks>Pre: build through the constructor or <see cref="Default"/>. Post: immutable. Side effects: none.</remarks>
    public sealed class ChemistryTuning
    {
        /// <summary>Default tuning matching <c>Data/balance.json#chemistry</c>.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public static readonly ChemistryTuning Default =
            new ChemistryTuning(6000, 4, 20, 45, 2500, 20000, 4000, 2000, 6000, 600);

        /// <summary>Creates validated chemistry tuning.</summary>
        /// <remarks>
        /// Pre: radii 500..36000 mm; conductMaxHops 1..16; falloffPercent 0..90; conductShockBuildup 0..200;
        ///      iceBridgeDurationMs 1000..600000; updraftLingerMs 0..60000; windSpreadHeat 0..2000.
        /// Post: properties equal the arguments. Side effects: none.
        /// </remarks>
        public ChemistryTuning(int conductRadiusMm, int conductMaxHops, int conductFalloffPercent, int conductShockBuildup,
            int iceBridgeRadiusMm, int iceBridgeDurationMs, int updraftRadiusMm, int updraftLingerMs,
            int windSpreadRadiusMm, int windSpreadHeat)
        {
            Contract.Requires(conductRadiusMm >= 500 && conductRadiusMm <= 36000, "chemistry.conduct_radius_mm must be 500..36000");
            Contract.Requires(conductMaxHops >= 1 && conductMaxHops <= 16, "chemistry.conduct_max_hops must be 1..16");
            Contract.Requires(conductFalloffPercent >= 0 && conductFalloffPercent <= 90,
                "chemistry.conduct_falloff_percent must be 0..90");
            Contract.Requires(conductShockBuildup >= 0 && conductShockBuildup <= 200,
                "chemistry.conduct_shock_buildup must be 0..200");
            Contract.Requires(iceBridgeRadiusMm >= 500 && iceBridgeRadiusMm <= 36000,
                "chemistry.ice_bridge_radius_mm must be 500..36000");
            Contract.Requires(iceBridgeDurationMs >= 1000 && iceBridgeDurationMs <= 600000,
                "chemistry.ice_bridge_duration_ms must be 1000..600000");
            Contract.Requires(updraftRadiusMm >= 500 && updraftRadiusMm <= 36000,
                "chemistry.updraft_radius_mm must be 500..36000");
            Contract.Requires(updraftLingerMs >= 0 && updraftLingerMs <= 60000,
                "chemistry.updraft_linger_ms must be 0..60000");
            Contract.Requires(windSpreadRadiusMm >= 500 && windSpreadRadiusMm <= 36000,
                "chemistry.wind_spread_radius_mm must be 500..36000");
            Contract.Requires(windSpreadHeat >= 0 && windSpreadHeat <= 2000, "chemistry.wind_spread_heat must be 0..2000");
            ConductRadiusMm = conductRadiusMm;
            ConductMaxHops = conductMaxHops;
            ConductFalloffPercent = conductFalloffPercent;
            ConductShockBuildup = conductShockBuildup;
            IceBridgeRadiusMm = iceBridgeRadiusMm;
            IceBridgeDurationMs = iceBridgeDurationMs;
            UpdraftRadiusMm = updraftRadiusMm;
            UpdraftLingerMs = updraftLingerMs;
            WindSpreadRadiusMm = windSpreadRadiusMm;
            WindSpreadHeat = windSpreadHeat;
        }

        /// <summary>Maximum distance (mm) per lightning conduction hop.</summary>
        /// <remarks>Pre: none. Post: 500..36000. Side effects: none.</remarks>
        public int ConductRadiusMm { get; }

        /// <summary>Maximum BFS conduction hops.</summary>
        /// <remarks>Pre: none. Post: 1..16. Side effects: none.</remarks>
        public int ConductMaxHops { get; }

        /// <summary>Damage reduction percent per hop.</summary>
        /// <remarks>Pre: none. Post: 0..90. Side effects: none.</remarks>
        public int ConductFalloffPercent { get; }

        /// <summary>Shock ailment buildup applied to conducted soaked/wet targets.</summary>
        /// <remarks>Pre: none. Post: 0..200. Side effects: none.</remarks>
        public int ConductShockBuildup { get; }

        /// <summary>Radius (mm) of a temporary ice bridge formed on sea water.</summary>
        /// <remarks>Pre: none. Post: 500..36000. Side effects: none.</remarks>
        public int IceBridgeRadiusMm { get; }

        /// <summary>Duration (ms) of a temporary ice bridge.</summary>
        /// <remarks>Pre: none. Post: 1000..600000. Side effects: none.</remarks>
        public int IceBridgeDurationMs { get; }

        /// <summary>Radius (mm) of grass-fire thermal updrafts.</summary>
        /// <remarks>Pre: none. Post: 500..36000. Side effects: none.</remarks>
        public int UpdraftRadiusMm { get; }

        /// <summary>Linger duration (ms) of an updraft after its fire goes out.</summary>
        /// <remarks>Pre: none. Post: 0..60000. Side effects: none.</remarks>
        public int UpdraftLingerMs { get; }

        /// <summary>Radius (mm) of downwind wind-dispersion effects.</summary>
        /// <remarks>Pre: none. Post: 500..36000. Side effects: none.</remarks>
        public int WindSpreadRadiusMm { get; }

        /// <summary>Heat permille pushed downwind to flammables on wind contact.</summary>
        /// <remarks>Pre: none. Post: 0..2000. Side effects: none.</remarks>
        public int WindSpreadHeat { get; }
    }

    /// <summary>
    /// Integer combat balance tuning overrides parsed from <c>Data/balance.json#combat_balance</c> (SM-01 tuning_v2).
    /// When the <c>combat_balance</c> section is omitted from <c>balance.json</c>, <see cref="Default"/> preserves
    /// all v1 baseline values bit-for-bit.
    /// </summary>
    /// <remarks>
    /// Pre: build through the constructor or <see cref="Default"/>.
    /// Post: immutable; all scalar knobs and 10-element permille tables are validated inside integer safety bounds.
    /// Side effects: none after construction.
    /// </remarks>
    public sealed class CombatBalanceTuning
    {
        /// <summary>Number of elemental entries in buildup and damage multiplier tables.</summary>
        /// <remarks>Pre: none. Post: constant 10. Side effects: none.</remarks>
        public const int ElementCount = 10;

        /// <summary>v1 default flat HP bonus added at LV100 (0 = disabled).</summary>
        /// <remarks>Pre: none. Post: constant 0. Side effects: none.</remarks>
        public const int DefaultHpBaseFlat = 0;

        /// <summary>Upper representability bound for <see cref="HpBaseFlat"/>.</summary>
        /// <remarks>Pre: none. Post: constant 100000. Side effects: none.</remarks>
        public const int MaxHpBaseFlat = 100_000;

        /// <summary>v1 default speed-to-crit conversion rate (permille per 100 Speed above 100; 0 = disabled).</summary>
        /// <remarks>Pre: none. Post: constant 0. Side effects: none.</remarks>
        public const int DefaultSpeedCritPermillePer100 = 0;

        /// <summary>Upper bound for <see cref="SpeedCritPermillePer100"/>.</summary>
        /// <remarks>Pre: none. Post: constant 1000. Side effects: none.</remarks>
        public const int MaxSpeedCritPermillePer100 = 1000;

        /// <summary>v1 default Frostbite phase-1 activation threshold, permille of trigger threshold (50%).</summary>
        /// <remarks>Pre: none. Post: constant 500. Side effects: none.</remarks>
        public const int DefaultFrostbitePhase1Permille = 500;

        /// <summary>v1 default non-BOSS Frostbite full-freeze duration, ms.</summary>
        /// <remarks>Pre: none. Post: constant 1800. Side effects: none.</remarks>
        public const int DefaultFrostbiteFreezeDurationMs = 1800;

        /// <summary>Upper bound for <see cref="FrostbiteFreezeDurationMs"/>, ms.</summary>
        /// <remarks>Pre: none. Post: constant 60000. Side effects: none.</remarks>
        public const int MaxFrostbiteFreezeDurationMs = 60_000;

        /// <summary>v1 default non-BOSS Frostbite phase-1 cooldown penalty, percent.</summary>
        /// <remarks>Pre: none. Post: constant 20. Side effects: none.</remarks>
        public const int DefaultFrostbiteCdPenaltyPercent = 20;

        /// <summary>v1 default Burn DoT move power per tick.</summary>
        /// <remarks>Pre: none. Post: constant 18. Side effects: none.</remarks>
        public const int DefaultBurnDotPower = 18;

        /// <summary>v1 default Burn active attack penalty.</summary>
        /// <remarks>Pre: none. Post: constant 10. Side effects: none.</remarks>
        public const int DefaultBurnAttackPenalty = 10;

        /// <summary>v1 default Turbulent all-resist penalty (0 = disabled).</summary>
        /// <remarks>Pre: none. Post: constant 0. Side effects: none.</remarks>
        public const int DefaultTurbulentAllResistPenalty = 0;

        /// <summary>v1 default Elite MaxHP multiplier (1 = disabled).</summary>
        /// <remarks>Pre: none. Post: constant 1. Side effects: none.</remarks>
        public const int DefaultEliteHpMultiplier = 1;

        /// <summary>Upper bound for <see cref="EliteHpMultiplier"/>.</summary>
        /// <remarks>Pre: none. Post: constant 20. Side effects: none.</remarks>
        public const int MaxEliteHpMultiplier = 20;

        /// <summary>v1 default BOSS MaxHP multiplier (matches <see cref="Encounter.BossHpMultiplier"/>).</summary>
        /// <remarks>Pre: none. Post: constant 3. Side effects: none.</remarks>
        public const int DefaultBossHpMultiplier = Encounter.BossHpMultiplier;

        /// <summary>Upper bound for <see cref="BossHpMultiplier"/>.</summary>
        /// <remarks>Pre: none. Post: constant 50. Side effects: none.</remarks>
        public const int MaxBossHpMultiplier = 50;

        /// <summary>Neutral elemental multiplier in permille (1.0x).</summary>
        /// <remarks>Pre: none. Post: constant 1000. Side effects: none.</remarks>
        public const int DefaultElementPermille = 1000;

        /// <summary>Upper bound for elemental buildup and damage multipliers, permille (10x).</summary>
        /// <remarks>Pre: none. Post: constant 10000. Side effects: none.</remarks>
        public const int MaxElementPermille = 10_000;

        /// <summary>v1 baseline combat balance tuning used when <c>combat_balance</c> is absent from <c>balance.json</c>.</summary>
        /// <remarks>Pre: none. Post: non-null singleton with all v1 defaults. Side effects: none.</remarks>
        public static CombatBalanceTuning Default { get; } = new CombatBalanceTuning(
            DefaultHpBaseFlat,
            DefaultSpeedCritPermillePer100,
            DefaultFrostbitePhase1Permille,
            DefaultFrostbiteFreezeDurationMs,
            DefaultFrostbiteCdPenaltyPercent,
            DefaultBurnDotPower,
            DefaultBurnAttackPenalty,
            DefaultTurbulentAllResistPenalty);

        private readonly int[] _ailmentBuildupPermille;
        private readonly int[] _elementDamagePermille;

        /// <summary>Creates a validated combat balance tuning configuration.</summary>
        /// <remarks>
        /// Pre: hpBaseFlat in 0..MaxHpBaseFlat; speedCritPermillePer100 in 0..MaxSpeedCritPermillePer100;
        ///      frostbitePhase1Permille in 1..1000; frostbiteFreezeDurationMs in 1..MaxFrostbiteFreezeDurationMs;
        ///      frostbiteCdPenaltyPercent in 0..100; burnDotPower in 1..DamageModel.MaxPower;
        ///      burnAttackPenalty in 0..100; turbulentAllResistPenalty in 0..100;
        ///      optional ailmentBuildupPermille and elementDamagePermille are null (all 1000) or length 10 with entries in 1..MaxElementPermille;
        ///      eliteHpMultiplier in 1..MaxEliteHpMultiplier; bossHpMultiplier in 1..MaxBossHpMultiplier.
        /// Post: properties and element lookups return the validated values; tables are defensively copied.
        /// Side effects: allocates this instance and two 10-element arrays.
        /// </remarks>
        public CombatBalanceTuning(
            int hpBaseFlat,
            int speedCritPermillePer100,
            int frostbitePhase1Permille,
            int frostbiteFreezeDurationMs,
            int frostbiteCdPenaltyPercent,
            int burnDotPower,
            int burnAttackPenalty,
            int turbulentAllResistPenalty,
            IReadOnlyList<int> ailmentBuildupPermille = null,
            IReadOnlyList<int> elementDamagePermille = null,
            int eliteHpMultiplier = DefaultEliteHpMultiplier,
            int bossHpMultiplier = DefaultBossHpMultiplier)
        {
            Contract.Requires(hpBaseFlat >= 0 && hpBaseFlat <= MaxHpBaseFlat,
                "combat_balance.hp_base_flat must be 0..100000");
            Contract.Requires(speedCritPermillePer100 >= 0 && speedCritPermillePer100 <= MaxSpeedCritPermillePer100,
                "combat_balance.speed_crit_permille_per_100 must be 0..1000");
            Contract.Requires(frostbitePhase1Permille >= 1 && frostbitePhase1Permille <= DerivedStats.Permille,
                "combat_balance.frostbite_phase1_permille must be 1..1000");
            Contract.Requires(frostbiteFreezeDurationMs >= 1 && frostbiteFreezeDurationMs <= MaxFrostbiteFreezeDurationMs,
                "combat_balance.frostbite_freeze_duration_ms must be 1..60000");
            Contract.Requires(frostbiteCdPenaltyPercent >= 0 && frostbiteCdPenaltyPercent <= 100,
                "combat_balance.frostbite_cd_penalty_percent must be 0..100");
            Contract.Requires(burnDotPower >= 1 && burnDotPower <= DamageModel.MaxPower,
                "combat_balance.burn_dot_power must be 1..MaxPower");
            Contract.Requires(burnAttackPenalty >= 0 && burnAttackPenalty <= 100,
                "combat_balance.burn_attack_penalty must be 0..100");
            Contract.Requires(turbulentAllResistPenalty >= 0 && turbulentAllResistPenalty <= 100,
                "combat_balance.turbulent_all_resist_penalty must be 0..100");
            Contract.Requires(eliteHpMultiplier >= 1 && eliteHpMultiplier <= MaxEliteHpMultiplier,
                "combat_balance.elite_hp_multiplier must be 1..20");
            Contract.Requires(bossHpMultiplier >= 1 && bossHpMultiplier <= MaxBossHpMultiplier,
                "combat_balance.boss_hp_multiplier must be 1..50");

            HpBaseFlat = hpBaseFlat;
            SpeedCritPermillePer100 = speedCritPermillePer100;
            FrostbitePhase1Permille = frostbitePhase1Permille;
            FrostbiteFreezeDurationMs = frostbiteFreezeDurationMs;
            FrostbiteCdPenaltyPercent = frostbiteCdPenaltyPercent;
            BurnDotPower = burnDotPower;
            BurnAttackPenalty = burnAttackPenalty;
            TurbulentAllResistPenalty = turbulentAllResistPenalty;
            EliteHpMultiplier = eliteHpMultiplier;
            BossHpMultiplier = bossHpMultiplier;
            _ailmentBuildupPermille = CopyElementTable(ailmentBuildupPermille, "combat_balance.ailment_buildup_permille");
            _elementDamagePermille = CopyElementTable(elementDamagePermille, "combat_balance.element_damage_permille");
        }

        /// <summary>Flat HP bonus added at LV100 (scaled by LevelCurve.Ppm at lower levels).</summary>
        /// <remarks>Pre: none. Post: 0..MaxHpBaseFlat. Side effects: none.</remarks>
        public int HpBaseFlat { get; }

        /// <summary>MaxHP multiplier applied to wild Elite spawns.</summary>
        /// <remarks>Pre: none. Post: 1..MaxEliteHpMultiplier. Side effects: none.</remarks>
        public int EliteHpMultiplier { get; }

        /// <summary>MaxHP multiplier applied to planet/dungeon BOSS spawns (and BOSS % DoT normalization).</summary>
        /// <remarks>Pre: none. Post: 1..MaxBossHpMultiplier. Side effects: none.</remarks>
        public int BossHpMultiplier { get; }

        /// <summary>Crit rate bonus in permille per 100 Speed points above neutral (100).</summary>
        /// <remarks>Pre: none. Post: 0..MaxSpeedCritPermillePer100. Side effects: none.</remarks>
        public int SpeedCritPermillePer100 { get; }

        /// <summary>Frostbite phase-1 activation threshold as permille of the trigger threshold.</summary>
        /// <remarks>Pre: none. Post: 1..1000. Side effects: none.</remarks>
        public int FrostbitePhase1Permille { get; }

        /// <summary>Non-BOSS Frostbite full-freeze duration, ms.</summary>
        /// <remarks>Pre: none. Post: 1..MaxFrostbiteFreezeDurationMs. Side effects: none.</remarks>
        public int FrostbiteFreezeDurationMs { get; }

        /// <summary>Non-BOSS Frostbite phase-1 cooldown penalty, percent.</summary>
        /// <remarks>Pre: none. Post: 0..100. Side effects: none.</remarks>
        public int FrostbiteCdPenaltyPercent { get; }

        /// <summary>Burn DoT move power per tick.</summary>
        /// <remarks>Pre: none. Post: 1..DamageModel.MaxPower. Side effects: none.</remarks>
        public int BurnDotPower { get; }

        /// <summary>Attack stat penalty while Burn is active.</summary>
        /// <remarks>Pre: none. Post: 0..100. Side effects: none.</remarks>
        public int BurnAttackPenalty { get; }

        /// <summary>All-element resist penalty while Turbulent is active.</summary>
        /// <remarks>Pre: none. Post: 0..100. Side effects: none.</remarks>
        public int TurbulentAllResistPenalty { get; }

        /// <summary>Ailment buildup multiplier in permille for <paramref name="element"/>.</summary>
        /// <remarks>Pre: element defined (Metal..Shadow). Post: 1..MaxElementPermille. Side effects: none.</remarks>
        public int AilmentBuildupPermille(Element element)
        {
            Contract.Requires(element >= Element.Metal && element <= Element.Shadow, "undefined Element");
            return _ailmentBuildupPermille[(int)element];
        }

        /// <summary>Ailment buildup multiplier in permille for <paramref name="ailment"/>.</summary>
        /// <remarks>Pre: ailment defined (Sunder..Eclipse). Post: 1..MaxElementPermille. Side effects: none.</remarks>
        public int AilmentBuildupPermille(Ailment ailment)
        {
            Contract.Requires(ailment >= Ailment.Sunder && ailment <= Ailment.Eclipse, "undefined Ailment");
            return _ailmentBuildupPermille[(int)AilmentTuning.ElementOf(ailment)];
        }

        /// <summary>Elemental move damage power multiplier in permille for <paramref name="element"/>.</summary>
        /// <remarks>Pre: element defined (Metal..Shadow). Post: 1..MaxElementPermille. Side effects: none.</remarks>
        public int ElementDamagePermille(Element element)
        {
            Contract.Requires(element >= Element.Metal && element <= Element.Shadow, "undefined Element");
            return _elementDamagePermille[(int)element];
        }

        /// <summary>Computes the speed-to-crit bonus in permille for a combatant with <paramref name="speed"/>.</summary>
        /// <remarks>
        /// Pre: speed >= 0.
        /// Post: 0 when SpeedCritPermillePer100 == 0 or speed &lt;= DamageModel.NeutralStat;
        ///       otherwise floor((speed - 100) * SpeedCritPermillePer100 / 100) clamped to 0..1000.
        /// Side effects: none (pure).
        /// </remarks>
        public int SpeedCritBonusPermille(int speed)
        {
            Contract.Requires(speed >= 0, "speed must be nonnegative");
            if (SpeedCritPermillePer100 == 0 || speed <= DamageModel.NeutralStat)
            {
                return 0;
            }

            long bonus = ((long)(speed - DamageModel.NeutralStat) * SpeedCritPermillePer100) / 100L;
            return bonus > DerivedStats.Permille ? DerivedStats.Permille : (int)bonus;
        }

        private static int[] CopyElementTable(IReadOnlyList<int> source, string name)
        {
            var table = new int[ElementCount];
            if (source == null)
            {
                for (int i = 0; i < ElementCount; i++)
                {
                    table[i] = DefaultElementPermille;
                }

                return table;
            }

            Contract.Requires(source.Count == ElementCount, name + " must have 10 element entries");
            for (int i = 0; i < ElementCount; i++)
            {
                int v = source[i];
                Contract.Requires(v >= 1 && v <= MaxElementPermille, name + " entries must be 1..10000");
                table[i] = v;
            }

            return table;
        }
    }

    /// <summary>
    /// Co-op dynamic scaling, cross-player synergy overload gain, and interruptible ally rescue tuning
    /// (<c>Data/balance.json#coop</c>). REQ: docs/design/multiplayer.md (GD-10).
    /// </summary>
    /// <remarks>Pre: build through constructor or <see cref="Default"/>. Post: immutable. Side effects: none.</remarks>
    public sealed class CoopTuning
    {
        /// <summary>Number of supported co-op party sizes (1..4 players).</summary>
        /// <remarks>Pre: none. Post: constant 4. Side effects: none.</remarks>
        public const int PartySizeCount = 4;

        /// <summary>Default tuning matching <c>Data/balance.json#coop</c>.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public static readonly CoopTuning Default = new CoopTuning(
            new[] { 1000, 1600, 2100, 2600 },
            new[] { 1000, 1600, 2100, 2600 },
            crossPlayerOverloadGain: 120,
            rescueChannelTicks: 3,
            rescueChannelMs: 3000,
            rescueInterruptDamageHpPermille: 50,
            rescueReviveHpPermille: 500,
            rescueInteractionRangeMm: 3500);

        private readonly int[] _bossHpPermille;
        private readonly int[] _bossStaggerPermille;

        /// <summary>Creates validated co-op scaling and synergy tuning.</summary>
        /// <remarks>
        /// Pre: bossHpPermille and bossStaggerPermille non-null length 4 with index 0 == 1000 and monotonic non-decreasing values in 1000..10000;
        ///      crossPlayerOverloadGain in 0..10000; rescueChannelTicks in 0..60; rescueChannelMs in 500..30000;
        ///      rescueInterruptDamageHpPermille in 1..1000; rescueReviveHpPermille in 100..1000; rescueInteractionRangeMm in 500..10000.
        /// Post: properties equal defensive copies/arguments.
        /// Side effects: allocates copied scaling arrays.
        /// </remarks>
        public CoopTuning(
            int[] bossHpPermille,
            int[] bossStaggerPermille,
            int crossPlayerOverloadGain,
            int rescueChannelTicks,
            int rescueChannelMs,
            int rescueInterruptDamageHpPermille,
            int rescueReviveHpPermille,
            int rescueInteractionRangeMm)
        {
            _bossHpPermille = ValidateScalingTable(bossHpPermille, "coop.boss_hp_permille");
            _bossStaggerPermille = ValidateScalingTable(bossStaggerPermille, "coop.boss_stagger_permille");
            Contract.Requires(crossPlayerOverloadGain >= 0 && crossPlayerOverloadGain <= 10000,
                "coop.cross_player_overload_gain must be 0..10000");
            Contract.Requires(rescueChannelTicks >= 0 && rescueChannelTicks <= 60,
                "coop.rescue_channel_ticks must be 0..60");
            Contract.Requires(rescueChannelMs >= 500 && rescueChannelMs <= 30000,
                "coop.rescue_channel_ms must be 500..30000");
            Contract.Requires(rescueInterruptDamageHpPermille >= 1 && rescueInterruptDamageHpPermille <= 1000,
                "coop.rescue_interrupt_damage_hp_permille must be 1..1000");
            Contract.Requires(rescueReviveHpPermille >= 100 && rescueReviveHpPermille <= 1000,
                "coop.rescue_revive_hp_permille must be 100..1000");
            Contract.Requires(rescueInteractionRangeMm >= 500 && rescueInteractionRangeMm <= 10000,
                "coop.rescue_interaction_range_mm must be 500..10000");

            CrossPlayerOverloadGain = crossPlayerOverloadGain;
            RescueChannelTicks = rescueChannelTicks;
            RescueChannelMs = rescueChannelMs;
            RescueInterruptDamageHpPermille = rescueInterruptDamageHpPermille;
            RescueReviveHpPermille = rescueReviveHpPermille;
            RescueInteractionRangeMm = rescueInteractionRangeMm;
        }

        /// <summary>Overload gauge awarded to both participants on a cross-player elemental reaction.</summary>
        /// <remarks>Pre: none. Post: 0..10000. Side effects: none.</remarks>
        public int CrossPlayerOverloadGain { get; }

        /// <summary>Authoritative turn/tick duration of a co-op ally rescue channel (0 = instant legacy revive).</summary>
        /// <remarks>Pre: none. Post: 0..60. Side effects: none.</remarks>
        public int RescueChannelTicks { get; }

        /// <summary>Real-time duration of an ally rescue channel in milliseconds.</summary>
        /// <remarks>Pre: none. Post: 500..30000. Side effects: none.</remarks>
        public int RescueChannelMs { get; }

        /// <summary>Single-hit damage threshold (permille of rescuer MaxHp) that interrupts rescue channeling.</summary>
        /// <remarks>Pre: none. Post: 1..1000. Side effects: none.</remarks>
        public int RescueInterruptDamageHpPermille { get; }

        /// <summary>HP restored to the revived ally upon rescue completion, permille of target MaxHp.</summary>
        /// <remarks>Pre: none. Post: 100..1000. Side effects: none.</remarks>
        public int RescueReviveHpPermille { get; }

        /// <summary>Maximum distance between rescuer and downed ally to start/maintain rescue, in mm.</summary>
        /// <remarks>Pre: none. Post: 500..10000. Side effects: none.</remarks>
        public int RescueInteractionRangeMm { get; }

        /// <summary>Returns boss MaxHP scaling multiplier (permille) for <paramref name="playerCount"/> players.</summary>
        /// <remarks>Pre: playerCount in 1..4. Post: 1000..10000. Side effects: none.</remarks>
        public int BossHpPermille(int playerCount)
        {
            Contract.Requires(playerCount >= 1 && playerCount <= PartySizeCount, "playerCount must be 1..4");
            return _bossHpPermille[playerCount - 1];
        }

        /// <summary>Returns boss stagger capacity scaling multiplier (permille) for <paramref name="playerCount"/> players.</summary>
        /// <remarks>Pre: playerCount in 1..4. Post: 1000..10000. Side effects: none.</remarks>
        public int BossStaggerPermille(int playerCount)
        {
            Contract.Requires(playerCount >= 1 && playerCount <= PartySizeCount, "playerCount must be 1..4");
            return _bossStaggerPermille[playerCount - 1];
        }

        /// <summary>Scales a solo boss MaxHP by the multiplier for <paramref name="playerCount"/> players.</summary>
        /// <remarks>Pre: baseBossMaxHp &gt;= 1; playerCount in 1..4. Post: result clamped to [1, int.MaxValue]. Side effects: none.</remarks>
        public int ScaleBossHp(int baseBossMaxHp, int playerCount)
        {
            Contract.Requires(baseBossMaxHp >= 1, "baseBossMaxHp must be >= 1");
            return ScalePermilleRounded(baseBossMaxHp, BossHpPermille(playerCount));
        }

        /// <summary>Scales a solo boss stagger capacity by the multiplier for <paramref name="playerCount"/> players.</summary>
        /// <remarks>Pre: baseStaggerCapacity &gt;= 1; playerCount in 1..4. Post: result clamped to [1, int.MaxValue]. Side effects: none.</remarks>
        public int ScaleBossStaggerCapacity(int baseStaggerCapacity, int playerCount)
        {
            Contract.Requires(baseStaggerCapacity >= 1, "baseStaggerCapacity must be >= 1");
            return ScalePermilleRounded(baseStaggerCapacity, BossStaggerPermille(playerCount));
        }

        private static int ScalePermilleRounded(int value, int permille)
        {
            long scaled = ((long)value * permille + 500L) / 1000L;
            if (scaled < 1L)
            {
                return 1;
            }

            return scaled > int.MaxValue ? int.MaxValue : (int)scaled;
        }

        private static int[] ValidateScalingTable(int[] source, string key)
        {
            Contract.Requires(source != null && source.Length == PartySizeCount, key + " must have 4 entries (1..4P)");
            Contract.Requires(source[0] == DerivedStats.Permille, key + "[0] (1P) must be 1000");
            for (int i = 0; i < PartySizeCount; i++)
            {
                Contract.Requires(source[i] >= DerivedStats.Permille && source[i] <= 10000,
                    key + " entries must be 1000..10000");
                Contract.Requires(i == 0 || source[i] >= source[i - 1],
                    key + " must be monotonically non-decreasing");
            }

            return (int[])source.Clone();
        }
    }

    /// <summary>All combat tunables parsed from <c>Data/balance.json</c> (the single source; the importer copies the text).</summary>
    /// <remarks>
    /// Pre: build through <see cref="FromJson"/>. Post: every member non-null and validated by its own constructor.
    /// Side effects: none after construction.
    /// </remarks>
    public sealed class CombatBalance
    {
        private CombatBalance(DerivedStats stats, HitVolumeDefaults hit, EffectRulesConfig effects, AiTuning ai,
            ComputerAiTuning computerAi,
            int switchCooldownMs, int moveSetSwitchCooldownMs, PlayerVitalsConfig player, int captureBasePercent, int captureBossPercent,
            int captureFriendlyBonusPercent, int captureStageHigherBonusPercent, int captureStageLowerPenaltyPercent,
            TerritoryTuning territory, CollisionTuning collision, HorizonRangeTuning horizon,
            BossEnrageTuning enrage, int bossWindupPermille, StaggerTuning stagger, BlockTuning block,
            CreatureRollTuning creatureRoll, GripTuning grips, int playerBaseDefence, int harvestDamagePermille,
            WeaponTraitTuning weaponTraits, OverloadGaugeTuning overloadGauge, PlusMoveTuning plusMove,
            StealthEncounterTuning stealthEncounter, ChemistryTuning chemistry, CombatBalanceTuning tuning,
            CoopTuning coop = null)
        {
            OverloadGauge = overloadGauge;
            PlusMove = plusMove;
            StealthEncounter = stealthEncounter;
            Chemistry = chemistry;
            Tuning = tuning;
            Coop = coop ?? CoopTuning.Default;
            WeaponTraits = weaponTraits;
            PlayerBaseDefence = playerBaseDefence;
            HarvestDamagePermille = harvestDamagePermille;
            Block = block;
            Grips = grips;
            CreatureRoll = creatureRoll;
            Enrage = enrage;
            BossWindupPermille = bossWindupPermille;
            Stagger = stagger;
            Horizon = horizon;
            Collision = collision;
            Territory = territory;
            Stats = stats;
            Hit = hit;
            Effects = effects;
            Ai = ai;
            ComputerAi = computerAi;
            SwitchCooldownMs = switchCooldownMs;
            MoveSetSwitchCooldownMs = moveSetSwitchCooldownMs;
            Player = player;
            CaptureBasePercent = captureBasePercent;
            CaptureBossPercent = captureBossPercent;
            CaptureFriendlyBonusPercent = captureFriendlyBonusPercent;
            CaptureStageHigherBonusPercent = captureStageHigherBonusPercent;
            CaptureStageLowerPenaltyPercent = captureStageLowerPenaltyPercent;
        }

        /// <summary>LV100 basis of the player character's yin and yang defence (player.base_defense; combat.md#玩家角色的守).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int PlayerBaseDefence { get; }

        /// <summary>Object damage multiplier for a caster whose life skill matches the object's substance (destructibles.md#傷害).</summary>
        /// <remarks>Pre: none. Post: 1000..10000 (field_utilities.harvest_damage_permille). Side effects: none.</remarks>
        public int HarvestDamagePermille { get; }

        /// <summary>Boss windup scale in permille (boss.windup_permille; combat.md#前搖).</summary>
        /// <remarks>Pre: none. Post: 1..10000. Side effects: none.</remarks>
        public int BossWindupPermille { get; }

        /// <summary>Stagger gauge and knockback.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public StaggerTuning Stagger { get; }

        /// <summary>Unconventional-weapon mechanics (weapon_traits).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public WeaponTraitTuning WeaponTraits { get; }

        /// <summary>Block, stance gauge and perfect block.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public BlockTuning Block { get; }

        /// <summary>Grip bonuses for held weapons (Data/balance.json#equipment).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public GripTuning Grips { get; }

        /// <summary>Player-side creature roll and perfect dodge.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public CreatureRollTuning CreatureRoll { get; }

        /// <summary>Boss enrage stages (Q-C48).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public BossEnrageTuning Enrage { get; }

        /// <summary>Wild territory radii by habit.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public TerritoryTuning Territory { get; }

        /// <summary>Body radii for character/creature separation.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public CollisionTuning Collision { get; }

        /// <summary>Planet-size bound on ranged distances.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public HorizonRangeTuning Horizon { get; }

        /// <summary>Derived-stat model.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public DerivedStats Stats { get; }

        /// <summary>Global hit-volume dimensions.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public HitVolumeDefaults Hit { get; }

        /// <summary>Effect multiplier clamps and field tick.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public EffectRulesConfig Effects { get; }

        /// <summary>AI stand-off ratios and leash.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public AiTuning Ai { get; }

        /// <summary>4-tier computer player operation AI tuning (<c>ai.computer_profiles</c>).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public ComputerAiTuning ComputerAi { get; }

        /// <summary>Switch cooldown in ms (team.switch_cooldown_ms).</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int SwitchCooldownMs { get; }

        /// <summary>Move-set switch lockout in ms (team.moveset_switch_cooldown_ms, default 2000).</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int MoveSetSwitchCooldownMs { get; }

        /// <summary>Player-character HP and roll timings.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public PlayerVitalsConfig Player { get; }

        /// <summary>Capture chance for a knocked-out wild creature, percent (capture.base_percent).</summary>
        /// <remarks>Pre: none. Post: 0..100. Side effects: none.</remarks>
        public int CaptureBasePercent { get; }

        /// <summary>Capture chance for a knocked-out boss, percent (capture.boss_percent).</summary>
        /// <remarks>Pre: none. Post: 0..100. Side effects: none.</remarks>
        public int CaptureBossPercent { get; }

        /// <summary>Capture chance bonus for a friendly wild ally after winning a confrontation (capture.friendly_bonus_percent).</summary>
        /// <remarks>Pre: none. Post: 0..100. Side effects: none.</remarks>
        public int CaptureFriendlyBonusPercent { get; }

        /// <summary>Capture chance bonus per tier above target stage (capture.stage_higher_bonus_percent; CE-O3).</summary>
        /// <remarks>Pre: none. Post: 0..100. Side effects: none.</remarks>
        public int CaptureStageHigherBonusPercent { get; }

        /// <summary>Capture chance penalty per tier below target stage (capture.stage_lower_penalty_percent; CE-O3).</summary>
        /// <remarks>Pre: none. Post: 0..100. Side effects: none.</remarks>
        public int CaptureStageLowerPenaltyPercent { get; }

        /// <summary>Overload gauge capacity and gain rules (Z-A mode).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public OverloadGaugeTuning OverloadGauge { get; }

        /// <summary>Plus Move damage, block-pierce, duration, heal, ailment, and range bonuses (Z-A mode).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public PlusMoveTuning PlusMove { get; }

        /// <summary>Three-stage alert, backstrike, Elite scale, and trainer battle ring tuning (PLA mode).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public StealthEncounterTuning StealthEncounter { get; }

        /// <summary>BotW elemental chemistry engine tuning.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public ChemistryTuning Chemistry { get; }

        /// <summary>Integer combat balance tuning overrides (<c>Data/balance.json#combat_balance</c>; defaults to v1 when absent).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public CombatBalanceTuning Tuning { get; }

        /// <summary>Co-op dynamic scaling, synergy overload gain, and interruptible rescue tuning (<c>Data/balance.json#coop</c>).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public CoopTuning Coop { get; }

        /// <summary>Parses balance.json text.</summary>
        /// <remarks>
        /// Pre: json is the content of Data/balance.json (all sections present; values within each config's Pre).
        /// Post: a validated balance; missing sections fail with ContractException rather than defaulting to 0.
        /// Side effects: allocates.
        /// </remarks>
        public static CombatBalance FromJson(string json)
        {
            Contract.Requires(!string.IsNullOrEmpty(json), "balance json must not be empty");
            Dto d = JsonUtility.FromJson<Dto>(json);
            Contract.Requires(d != null && d.hp != null && d.melee_volume != null && d.ranged_distance != null &&
                d.cd != null && d.speed != null && d.evasion != null && d.hit != null && d.hit_volume != null &&
                d.team != null && d.field != null && d.effects != null && d.crit != null && d.damage != null && d.player != null && d.ai != null && d.ai.territory_mm != null &&
                d.ai.body_mm != null &&
                d.capture != null, "balance json is missing a section");
            Contract.Requires(d.capture.base_percent >= 0 && d.capture.base_percent <= 100 &&
                d.capture.boss_percent >= 0 && d.capture.boss_percent <= 100 &&
                d.capture.friendly_bonus_percent >= 0 && d.capture.friendly_bonus_percent <= 100 &&
                d.capture.stage_higher_bonus_percent >= 0 && d.capture.stage_higher_bonus_percent <= 100 &&
                d.capture.stage_lower_penalty_percent >= 0 && d.capture.stage_lower_penalty_percent <= 100, "capture percents must be 0..100");

            var coefficients = new DerivedStatsCoefficients(d.model_version, d.stat_effective_cap,
                d.hp.@base, d.hp.gain, d.hp.half_stat,
                d.melee_volume.gain_permille, d.melee_volume.half_stat,
                d.ranged_distance.gain_permille, d.ranged_distance.half_stat, d.ranged_distance.cap_mm,
                d.cd.min_permille, d.cd.half_stat, d.cd.floor_ms,
                d.speed.base_mm_s, d.speed.gain_mm_s, d.speed.half_stat,
                d.evasion.cap_permille, d.evasion.half_stat, d.hit.floor_permille,
                d.hp.per_point, d.shared_base_stat, d.damage.ratio_min_permille, d.damage.ratio_max_permille,
                d.hit.graze_damage_permille == -1 ? DerivedStatsCoefficients.DefaultGrazeDamagePermille : d.hit.graze_damage_permille);
            HitVolumeDto h = d.hit_volume;
            var hit = new HitVolumeDefaults(h.height_mm, h.front_width_mm, h.sweep_angle_deg, h.cone_angle_deg,
                h.line_width_mm, h.arc_landing_radius_mm, h.field_radius_mm, h.target_cast_mid_mm, h.target_cast_long_mm);
            var effects = new EffectRulesConfig(d.effects.multiplier_min_percent, d.effects.multiplier_max_percent,
                d.field.tick_ms, d.crit.base_rate_permille, d.crit.base_damage_percent);
            var ai = new AiTuning(d.ai.keep_distance_permille, d.ai.close_in_permille, d.ai.hold_permille,
                d.ai.follow_leash_mm);
            Contract.Requires(d.field_utilities != null, "balance json is missing field_utilities");
            Contract.Requires(d.field_utilities.harvest_damage_permille >= 1000 && d.field_utilities.harvest_damage_permille <= 10000,
                "field_utilities.harvest_damage_permille must be 1000..10000");
            // An absent key parses as 0, which would put every hit on the player at the ratio cap.
            Contract.Requires(d.player.base_defense >= 1, "player.base_defense must be >= 1");
            var player = new PlayerVitalsConfig(d.player.max_hp, d.player.roll_duration_ms, d.player.roll_invulnerable_ms,
                d.player.roll_cooldown_ms);
            Contract.Requires(d.team.switch_cooldown_ms >= 0, "switch cooldown must be >= 0");
            Contract.Requires(d.team.moveset_switch_cooldown_ms >= 0, "moveset switch cooldown must be >= 0");
            var territory = new TerritoryTuning(
                d.ai.territory_mm.avoidant,
                d.ai.territory_mm.vigilant,
                d.ai.territory_mm.tolerant,
                d.ai.territory_mm.territorial,
                d.ai.territory_mm.aggressive,
                d.ai.territory_mm.dominant);
            // An absent body_mm key parses as 0 and is rejected by CollisionTuning.
            BodyDto b = d.ai.body_mm;
            var collision = new CollisionTuning(b.xs, b.s, b.m, b.l, b.xl, b.character);
            // Absent horizon keys parse as 0 and are rejected by HorizonRangeTuning.
            var horizon = new HorizonRangeTuning(d.ranged_distance.horizon_factor_permille,
                d.ranged_distance.horizon_eye_height_mm, d.ranged_distance.cap_mm);
            Contract.Requires(d.boss != null && d.boss.enrage != null, "balance json is missing boss.enrage");
            int stages = d.boss.enrage.Length;
            var hpBelow = new int[stages];
            var speed = new int[stages];
            var cd = new int[stages];
            for (int i = 0; i < stages; i++)
            {
                hpBelow[i] = d.boss.enrage[i].hp_below_percent;
                speed[i] = d.boss.enrage[i].move_speed_percent;
                cd[i] = -d.boss.enrage[i].cd_reduction_percent;
            }

            var enrage = new BossEnrageTuning(hpBelow, speed, cd);
            Contract.Requires(d.boss.windup_permille >= 1 && d.boss.windup_permille <= 10000,
                "boss.windup_permille must be 1..10000");
            Contract.Requires(d.stagger != null, "balance json is missing stagger");
            StaggerDto st = d.stagger;
            var stagger = new StaggerTuning(st.gauge_hp_permille, st.regen_delay_ms, st.regen_permille_per_s, st.duration_ms,
                st.damage_taken_bonus_percent, st.knockback_hp_permille, st.knockback_mm);
            Contract.Requires(d.block != null, "balance json is missing block");
            BlockDto bk = d.block;
            int guardAttackDmg = bk.guard_attack_damage_permille == 0
                ? BlockTuning.DefaultGuardAttackDamagePermille
                : bk.guard_attack_damage_permille;
            int perfectCooldown = bk.perfect_cooldown_ms > 0 ? bk.perfect_cooldown_ms : BlockTuning.DefaultPerfectCooldownMs;
            var block = new BlockTuning(bk.base_permille, bk.stance_hp_permille, bk.stance_regen_delay_ms,
                bk.stance_regen_permille_per_s, bk.guard_break_ms, bk.perfect_window_ms, bk.move_speed_permille,
                bk.reflect_percent, bk.shield_permille, guardAttackDmg, bk.thorns_percent, bk.mirror_reflect_percent,
                bk.planted_front_half_angle_deg, OrShield(bk.spiked_shield_permille), OrShield(bk.mirror_shield_permille),
                OrShield(bk.pavise_shield_permille), perfectCooldown);
            Contract.Requires(d.creature_roll != null, "balance json is missing creature_roll");
            CreatureRollDto cr = d.creature_roll;
            var creatureRoll = new CreatureRollTuning(cr.duration_ms, cr.invulnerable_ms, cr.cooldown_ms, cr.perfect_dodge_ms,
                cr.distance_height_permille);
            ComputerAiTuning computerAi = RequireComputerAi(d.ai.computer_profiles);
            OverloadGaugeTuning overloadGauge = d.overload_gauge != null
                ? new OverloadGaugeTuning(d.overload_gauge.max, d.overload_gauge.segment_cost, d.overload_gauge.gain_on_hit,
                    d.overload_gauge.gain_on_damage_taken, d.overload_gauge.gain_on_perfect_block, d.overload_gauge.gain_on_perfect_dodge)
                : OverloadGaugeTuning.Default;
            PlusMoveTuning plusMove = d.plus_move != null
                ? new PlusMoveTuning(d.plus_move.damage_bonus_percent, d.plus_move.weakness_damage_bonus_percent,
                    d.plus_move.block_pierce_min_percent, d.plus_move.duration_bonus_percent, d.plus_move.heal_bonus_percent,
                    d.plus_move.ailment_buildup_bonus_percent, d.plus_move.range_bonus_percent)
                : PlusMoveTuning.Default;
            StealthEncounterTuning stealthEncounter = d.encounter_stealth != null
                ? new StealthEncounterTuning(d.encounter_stealth.suspicious_threshold, d.encounter_stealth.alert_threshold,
                    d.encounter_stealth.vision_half_angle_deg, d.encounter_stealth.backstrike_half_angle_deg,
                    d.encounter_stealth.fill_per_sec_front, d.encounter_stealth.fill_per_sec_side, d.encounter_stealth.decay_per_sec,
                    d.encounter_stealth.elite_size_permille, d.encounter_stealth.elite_backstrike_stagger_permille,
                    d.encounter_stealth.boss_backstrike_stagger_permille, d.encounter_stealth.battle_ring_radius_mm)
                : StealthEncounterTuning.Default;
            ChemistryTuning chemistry = d.chemistry != null
                ? new ChemistryTuning(d.chemistry.conduct_radius_mm, d.chemistry.conduct_max_hops,
                    d.chemistry.conduct_falloff_percent, d.chemistry.conduct_shock_buildup, d.chemistry.ice_bridge_radius_mm,
                    d.chemistry.ice_bridge_duration_ms, d.chemistry.updraft_radius_mm, d.chemistry.updraft_linger_ms,
                    d.chemistry.wind_spread_radius_mm, d.chemistry.wind_spread_heat)
                : ChemistryTuning.Default;
            CombatBalanceTuning combatTuning = ParseCombatBalance(d.combat_balance);
            CoopTuning coopTuning = ParseCoopTuning(d.coop);
            return new CombatBalance(new DerivedStats(coefficients), hit, effects, ai, computerAi, d.team.switch_cooldown_ms,
                d.team.moveset_switch_cooldown_ms, player,
                d.capture.base_percent, d.capture.boss_percent, d.capture.friendly_bonus_percent,
                d.capture.stage_higher_bonus_percent, d.capture.stage_lower_penalty_percent, territory, collision, horizon, enrage,
                d.boss.windup_permille, stagger, block, creatureRoll,
                RequireGrips(d.equipment), d.player.base_defense, d.field_utilities.harvest_damage_permille,
                RequireWeaponTraits(d.weapon_traits), overloadGauge, plusMove, stealthEncounter, chemistry, combatTuning,
                coopTuning);
        }

        private static ComputerAiTuning RequireComputerAi(ComputerProfilesDto c)
        {
            Contract.Requires(c != null && c.wild != null && c.general_player != null &&
                c.story_player != null && c.boss_mythic != null,
                "balance json is missing ai.computer_profiles");
            return new ComputerAiTuning(
                ToProfile(c.wild),
                ToProfile(c.general_player),
                ToProfile(c.story_player),
                ToProfile(c.boss_mythic));
        }

        private static ComputerAiProfile ToProfile(ComputerProfileDto p)
        {
            return new ComputerAiProfile(
                p.reaction_delay_ms,
                p.block_chance_percent,
                p.perfect_block_chance_percent,
                p.dodge_chance_percent,
                p.perfect_dodge_chance_percent,
                p.weakness_weight_permille,
                p.stagger_focus_bonus_permille,
                p.moveset_switch_threshold_permille,
                p.overload_hp_below_percent,
                p.stance_safe_limit_permille);
        }

        private static WeaponTraitTuning RequireWeaponTraits(WeaponTraitsDto w)
        {
            Contract.Requires(w != null, "balance json is missing weapon_traits");
            return new WeaponTraitTuning(w.bleed_chance_percent, w.bleed_tick_percent, w.bleed_duration_ms, w.bleed_max_stacks,
                w.ailment_buildup_bonus_percent, w.buff_bonus_percent, w.block_pierce_points, w.stagger_bonus_percent, w.pull_mm);
        }

        private static CoopTuning ParseCoopTuning(CoopDto c)
        {
            if (c == null)
            {
                return CoopTuning.Default;
            }

            // JsonUtility instantiates nested [Serializable] DTOs even when omitted from JSON (int[] defaults to empty, not null).
            bool hasAnyField = (c.boss_hp_permille != null && c.boss_hp_permille.Length > 0)
                || (c.boss_stagger_permille != null && c.boss_stagger_permille.Length > 0)
                || c.cross_player_overload_gain != int.MinValue
                || c.rescue_channel_ticks != int.MinValue
                || c.rescue_channel_ms != int.MinValue
                || c.rescue_interrupt_damage_hp_permille != int.MinValue
                || c.rescue_revive_hp_permille != int.MinValue
                || c.rescue_interaction_range_mm != int.MinValue;
            if (!hasAnyField)
            {
                return CoopTuning.Default;
            }

            return new CoopTuning(
                c.boss_hp_permille,
                c.boss_stagger_permille,
                c.cross_player_overload_gain,
                c.rescue_channel_ticks,
                c.rescue_channel_ms,
                c.rescue_interrupt_damage_hp_permille,
                c.rescue_revive_hp_permille,
                c.rescue_interaction_range_mm);
        }

        private static CombatBalanceTuning ParseCombatBalance(CombatBalanceDto cb)
        {
            if (cb == null)
            {
                return CombatBalanceTuning.Default;
            }

            return new CombatBalanceTuning(
                ResolveOrDefault(cb.hp_base_flat, CombatBalanceTuning.DefaultHpBaseFlat),
                ResolveOrDefault(cb.speed_crit_permille_per_100, CombatBalanceTuning.DefaultSpeedCritPermillePer100),
                ResolveOrDefault(cb.frostbite_phase1_permille, CombatBalanceTuning.DefaultFrostbitePhase1Permille),
                ResolveOrDefault(cb.frostbite_freeze_duration_ms, CombatBalanceTuning.DefaultFrostbiteFreezeDurationMs),
                ResolveOrDefault(cb.frostbite_cd_penalty_percent, CombatBalanceTuning.DefaultFrostbiteCdPenaltyPercent),
                ResolveOrDefault(cb.burn_dot_power, CombatBalanceTuning.DefaultBurnDotPower),
                ResolveOrDefault(cb.burn_attack_penalty, CombatBalanceTuning.DefaultBurnAttackPenalty),
                ResolveOrDefault(cb.turbulent_all_resist_penalty, CombatBalanceTuning.DefaultTurbulentAllResistPenalty),
                ParseElementPermille(cb.ailment_buildup_permille),
                ParseElementPermille(cb.element_damage_permille),
                ResolveOrDefault(cb.elite_hp_multiplier, CombatBalanceTuning.DefaultEliteHpMultiplier),
                ResolveOrDefault(cb.boss_hp_multiplier, CombatBalanceTuning.DefaultBossHpMultiplier));
        }

        private static int ResolveOrDefault(int raw, int fallback) => raw == int.MinValue ? fallback : raw;

        private static int[] ParseElementPermille(ElementPermilleDto dto)
        {
            if (dto == null)
            {
                return null;
            }

            var table = new int[CombatBalanceTuning.ElementCount];
            table[(int)Element.Metal] = ResolveOrDefault(dto.metal, CombatBalanceTuning.DefaultElementPermille);
            table[(int)Element.Wood] = ResolveOrDefault(dto.wood, CombatBalanceTuning.DefaultElementPermille);
            table[(int)Element.Water] = ResolveOrDefault(dto.water, CombatBalanceTuning.DefaultElementPermille);
            table[(int)Element.Fire] = ResolveOrDefault(dto.fire, CombatBalanceTuning.DefaultElementPermille);
            table[(int)Element.Earth] = ResolveOrDefault(dto.earth, CombatBalanceTuning.DefaultElementPermille);
            table[(int)Element.Ice] = ResolveOrDefault(dto.ice, CombatBalanceTuning.DefaultElementPermille);
            table[(int)Element.Wind] = ResolveOrDefault(dto.wind, CombatBalanceTuning.DefaultElementPermille);
            table[(int)Element.Thunder] = ResolveOrDefault(dto.thunder, CombatBalanceTuning.DefaultElementPermille);
            table[(int)Element.Light] = ResolveOrDefault(dto.light, CombatBalanceTuning.DefaultElementPermille);
            table[(int)Element.Shadow] = ResolveOrDefault(dto.shadow, CombatBalanceTuning.DefaultElementPermille);
            return table;
        }

        // Field names mirror balance.json keys because JsonUtility maps by name.
#pragma warning disable 0649, IDE1006
        [Serializable] private sealed class Dto
        {
            public FieldUtilitiesDto field_utilities;
            public int model_version;
            public int stat_effective_cap;
            public HpDto hp;
            public GainDto melee_volume;
            public RangedDto ranged_distance;
            public CdDto cd;
            public SpeedDto speed;
            public EvasionDto evasion;
            public HitDto hit;
            public HitVolumeDto hit_volume;
            public TeamDto team;
            public FieldDto field;
            public EffectsDto effects;
            public CritDto crit;
            public int shared_base_stat;
            public DamageDto damage;
            public PlayerDto player;
            public AiDto ai;
            public CaptureDto capture;
            public BossDto boss;
            public StaggerDto stagger;
            public BlockDto block;
            public WeaponTraitsDto weapon_traits;
            public CreatureRollDto creature_roll;
            public EquipmentDto equipment;
            public OverloadGaugeDto overload_gauge;
            public PlusMoveDto plus_move;
            public StealthEncounterDto encounter_stealth;
            public ChemistryDto chemistry;
            public CombatBalanceDto combat_balance;
            public CoopDto coop;
        }

        [Serializable] private sealed class CoopDto
        {
            public int[] boss_hp_permille;
            public int[] boss_stagger_permille;
            public int cross_player_overload_gain = int.MinValue;
            public int rescue_channel_ticks = int.MinValue;
            public int rescue_channel_ms = int.MinValue;
            public int rescue_interrupt_damage_hp_permille = int.MinValue;
            public int rescue_revive_hp_permille = int.MinValue;
            public int rescue_interaction_range_mm = int.MinValue;
        }

        [Serializable] private sealed class OverloadGaugeDto
        {
            public int max;
            public int segment_cost;
            public int gain_on_hit;
            public int gain_on_damage_taken;
            public int gain_on_perfect_block;
            public int gain_on_perfect_dodge;
        }

        [Serializable] private sealed class PlusMoveDto
        {
            public int damage_bonus_percent;
            public int weakness_damage_bonus_percent;
            public int block_pierce_min_percent;
            public int duration_bonus_percent;
            public int heal_bonus_percent;
            public int ailment_buildup_bonus_percent;
            public int range_bonus_percent;
        }

        [Serializable] private sealed class StealthEncounterDto
        {
            public int suspicious_threshold;
            public int alert_threshold;
            public int vision_half_angle_deg;
            public int backstrike_half_angle_deg;
            public int fill_per_sec_front;
            public int fill_per_sec_side;
            public int decay_per_sec;
            public int elite_size_permille;
            public int elite_backstrike_stagger_permille;
            public int boss_backstrike_stagger_permille;
            public int battle_ring_radius_mm;
        }

        [Serializable] private sealed class ChemistryDto
        {
            public int conduct_radius_mm;
            public int conduct_max_hops;
            public int conduct_falloff_percent;
            public int conduct_shock_buildup;
            public int ice_bridge_radius_mm;
            public int ice_bridge_duration_ms;
            public int updraft_radius_mm;
            public int updraft_linger_ms;
            public int wind_spread_radius_mm;
            public int wind_spread_heat;
        }

        [Serializable] private sealed class HpDto { public int @base; public int gain; public int half_stat; public int per_point; }
        [Serializable] private sealed class DamageDto { public int ratio_min_permille; public int ratio_max_permille; }
        [Serializable] private sealed class GainDto { public int gain_permille; public int half_stat; }
        [Serializable] private sealed class RangedDto
        {
            public int gain_permille;
            public int half_stat;
            public int cap_mm;
            public int horizon_factor_permille;
            public int horizon_eye_height_mm;
        }
        [Serializable] private sealed class CdDto { public int min_permille; public int half_stat; public int floor_ms; }
        [Serializable] private sealed class SpeedDto { public int base_mm_s; public int gain_mm_s; public int half_stat; }
        [Serializable] private sealed class EvasionDto { public int cap_permille; public int half_stat; }
        [Serializable] private sealed class HitDto { public int floor_permille; public int graze_damage_permille = -1; }
        [Serializable] private sealed class TeamDto { public int switch_cooldown_ms; public int moveset_switch_cooldown_ms = 2000; }
        [Serializable] private sealed class FieldDto { public int tick_ms; }
        [Serializable] private sealed class EffectsDto { public int multiplier_min_percent; public int multiplier_max_percent; }
        [Serializable] private sealed class CritDto { public int base_rate_permille; public int base_damage_percent; }
        [Serializable] private sealed class CaptureDto { public int base_percent; public int boss_percent; public int friendly_bonus_percent; public int stage_higher_bonus_percent = -1; public int stage_lower_penalty_percent = -1; }

        [Serializable] private sealed class HitVolumeDto
        {
            public int height_mm;
            public int front_width_mm;
            public int sweep_angle_deg;
            public int cone_angle_deg;
            public int line_width_mm;
            public int arc_landing_radius_mm;
            public int field_radius_mm;
            public int target_cast_mid_mm;
            public int target_cast_long_mm;
        }

        [Serializable] private sealed class FieldUtilitiesDto
        {
            public int harvest_damage_permille;
        }

        [Serializable] private sealed class PlayerDto
        {
            public int max_hp;
            public int roll_duration_ms;
            public int roll_invulnerable_ms;
            public int roll_cooldown_ms;
            public int base_defense;
        }

        [Serializable] private sealed class AiDto
        {
            public int keep_distance_permille;
            public int close_in_permille;
            public int hold_permille;
            public int follow_leash_mm;
            public TerritoryDto territory_mm;
            public BodyDto body_mm;
            public ComputerProfilesDto computer_profiles;
        }

        [Serializable] private sealed class ComputerProfilesDto
        {
            public ComputerProfileDto wild;
            public ComputerProfileDto general_player;
            public ComputerProfileDto story_player;
            public ComputerProfileDto boss_mythic;
        }

        [Serializable] private sealed class ComputerProfileDto
        {
            public int reaction_delay_ms;
            public int block_chance_percent;
            public int perfect_block_chance_percent;
            public int dodge_chance_percent;
            public int perfect_dodge_chance_percent;
            public int weakness_weight_permille;
            public int stagger_focus_bonus_permille;
            public int moveset_switch_threshold_permille;
            public int overload_hp_below_percent;
            public int stance_safe_limit_permille;
        }

        [Serializable] private sealed class BodyDto
        {
            public int xs;
            public int s;
            public int m;
            public int l;
            public int xl;
            public int character;
        }

        [Serializable] private sealed class BossDto { public int windup_permille; public EnrageDto[] enrage; }

        [Serializable] private sealed class StaggerDto
        {
            public int gauge_hp_permille;
            public int regen_delay_ms;
            public int regen_permille_per_s;
            public int duration_ms;
            public int damage_taken_bonus_percent;
            public int knockback_hp_permille;
            public int knockback_mm;
        }

        // An absent key deserializes to 0; it means "same as shield_permille", not "blocks nothing".
        private static int OrShield(int value) => value == 0 ? -1 : value;

        private static GripTuning RequireGrips(EquipmentDto e)
        {
            Contract.Requires(e != null, "balance json is missing equipment");
            return new GripTuning(
                e.two_handed_damage_percent,
                e.dual_wield_speed_percent,
                e.range_synergy_damage_percent == -1 ? GripTuning.DefaultRangeSynergyDamagePercent : e.range_synergy_damage_percent,
                e.polarity_synergy_damage_percent == -1 ? GripTuning.DefaultPolaritySynergyDamagePercent : e.polarity_synergy_damage_percent);
        }

        [Serializable] private sealed class EquipmentDto
        {
            public int two_handed_damage_percent;
            public int dual_wield_speed_percent;
            public int range_synergy_damage_percent = -1;
            public int polarity_synergy_damage_percent = -1;
        }

        [Serializable] private sealed class WeaponTraitsDto
        {
            public int bleed_chance_percent;
            public int bleed_tick_percent;
            public int bleed_duration_ms;
            public int bleed_max_stacks;
            public int ailment_buildup_bonus_percent;
            public int buff_bonus_percent;
            public int block_pierce_points;
            public int stagger_bonus_percent;
            public int pull_mm;
        }

        [Serializable] private sealed class BlockDto
        {
            public int base_permille;
            public int stance_hp_permille;
            public int stance_regen_delay_ms;
            public int stance_regen_permille_per_s;
            public int guard_break_ms;
            public int perfect_window_ms;
            public int perfect_cooldown_ms;
            public int move_speed_permille;
            public int reflect_percent;
            public int shield_permille;
            public int guard_attack_damage_permille;
            public int thorns_percent;
            public int mirror_reflect_percent;
            public int planted_front_half_angle_deg;
            public int spiked_shield_permille;
            public int mirror_shield_permille;
            public int pavise_shield_permille;
        }

        [Serializable] private sealed class CreatureRollDto
        {
            public int duration_ms;
            public int invulnerable_ms;
            public int cooldown_ms;
            public int perfect_dodge_ms;
            public int distance_height_permille;
        }

        [Serializable] private sealed class EnrageDto
        {
            public int hp_below_percent;
            public int move_speed_percent;
            public int cd_reduction_percent;
        }

        [Serializable] private sealed class TerritoryDto
        {
            public int avoidant;
            public int vigilant;
            public int tolerant;
            public int territorial;
            public int aggressive;
            public int dominant;
        }

        [Serializable] private sealed class CombatBalanceDto
        {
            public int hp_base_flat = int.MinValue;
            public int speed_crit_permille_per_100 = int.MinValue;
            public int frostbite_phase1_permille = int.MinValue;
            public int frostbite_freeze_duration_ms = int.MinValue;
            public int frostbite_cd_penalty_percent = int.MinValue;
            public int burn_dot_power = int.MinValue;
            public int burn_attack_penalty = int.MinValue;
            public int turbulent_all_resist_penalty = int.MinValue;
            public int elite_hp_multiplier = int.MinValue;
            public int boss_hp_multiplier = int.MinValue;
            public ElementPermilleDto ailment_buildup_permille;
            public ElementPermilleDto element_damage_permille;
        }

        [Serializable] private sealed class ElementPermilleDto
        {
            public int metal = int.MinValue;
            public int wood = int.MinValue;
            public int water = int.MinValue;
            public int fire = int.MinValue;
            public int earth = int.MinValue;
            public int ice = int.MinValue;
            public int wind = int.MinValue;
            public int thunder = int.MinValue;
            public int light = int.MinValue;
            public int shadow = int.MinValue;
        }
#pragma warning restore 0649, IDE1006
    }
}
