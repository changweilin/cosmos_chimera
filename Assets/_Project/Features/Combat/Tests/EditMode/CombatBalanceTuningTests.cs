using System;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.GameData;
using NUnit.Framework;

namespace Cosmimera.Combat.Tests
{
    /// <summary>
    /// EditMode NUnit tests verifying SM-01 tuning_v2 <c>combat_balance</c> JSON parsing, v1 fallback,
    /// integer contract bounds, HP floor, speed-to-crit scaling, Frostbite/Burn/Turbulent overrides,
    /// and 10-element buildup and damage permille multipliers.
    /// </summary>
    public sealed class CombatBalanceTuningTests
    {
        private const string BaseBalanceSectionsJson =
            "\"model_version\": 1," +
            "\"stat_effective_cap\": 10000," +
            "\"hp\": {\"base\": 600, \"gain\": 900, \"half_stat\": 100, \"per_point\": 10}," +
            "\"shared_base_stat\": 100," +
            "\"damage\": {\"ratio_min_permille\": 250, \"ratio_max_permille\": 4000}," +
            "\"melee_volume\": {\"gain_permille\": 1000, \"half_stat\": 100}," +
            "\"ranged_distance\": {\"gain_permille\": 500, \"half_stat\": 100, \"cap_mm\": 36000, \"horizon_factor_permille\": 775, \"horizon_eye_height_mm\": 1700}," +
            "\"cd\": {\"min_permille\": 400, \"half_stat\": 100, \"floor_ms\": 250}," +
            "\"speed\": {\"base_mm_s\": 4000, \"gain_mm_s\": 2000, \"half_stat\": 100}," +
            "\"evasion\": {\"cap_permille\": 400, \"half_stat\": 150}," +
            "\"hit\": {\"floor_permille\": 50}," +
            "\"hit_volume\": {\"height_mm\": 2000, \"front_width_mm\": 1500, \"sweep_angle_deg\": 180, \"cone_angle_deg\": 60, \"line_width_mm\": 1000, \"arc_landing_radius_mm\": 2000, \"field_radius_mm\": 3000, \"target_cast_mid_mm\": 12000, \"target_cast_long_mm\": 24000}," +
            "\"team\": {\"switch_cooldown_ms\": 3000, \"moveset_switch_cooldown_ms\": 2000}," +
            "\"field\": {\"tick_ms\": 1000}," +
            "\"effects\": {\"multiplier_min_percent\": 10, \"multiplier_max_percent\": 300}," +
            "\"crit\": {\"base_rate_permille\": 50, \"base_damage_percent\": 150}," +
            "\"player\": {\"max_hp\": 1000, \"roll_duration_ms\": 600, \"roll_invulnerable_ms\": 400, \"roll_cooldown_ms\": 800, \"base_defense\": 100}," +
            "\"field_utilities\": {\"harvest_damage_permille\": 2000}," +
            "\"capture\": {\"base_percent\": 60, \"boss_percent\": 100, \"friendly_bonus_percent\": 25, \"stage_higher_bonus_percent\": 15, \"stage_lower_penalty_percent\": 25}," +
            "\"stagger\": {\"gauge_hp_permille\": 300, \"regen_delay_ms\": 3000, \"regen_permille_per_s\": 200, \"duration_ms\": 2000, \"damage_taken_bonus_percent\": 25, \"knockback_hp_permille\": 150, \"knockback_mm\": 1500}," +
            "\"block\": {\"base_permille\": 350, \"shield_permille\": 750, \"guard_attack_damage_permille\": 500, \"stance_hp_permille\": 400, \"stance_regen_delay_ms\": 2000, \"stance_regen_permille_per_s\": 250, \"guard_break_ms\": 1500, \"perfect_window_ms\": 150, \"move_speed_permille\": 500, \"reflect_percent\": 25, \"thorns_percent\": 10, \"mirror_reflect_percent\": 100, \"planted_front_half_angle_deg\": 60, \"spiked_shield_permille\": 650, \"mirror_shield_permille\": 600, \"pavise_shield_permille\": 650}," +
            "\"weapon_traits\": {\"bleed_chance_percent\": 25, \"bleed_tick_percent\": 8, \"bleed_duration_ms\": 4000, \"bleed_max_stacks\": 5, \"ailment_buildup_bonus_percent\": 50, \"buff_bonus_percent\": 30, \"block_pierce_points\": 15, \"stagger_bonus_percent\": 40, \"pull_mm\": 1500}," +
            "\"equipment\": {\"two_handed_damage_percent\": 35, \"dual_wield_speed_percent\": 25}," +
            "\"creature_roll\": {\"duration_ms\": 600, \"invulnerable_ms\": 400, \"cooldown_ms\": 800, \"perfect_dodge_ms\": 150, \"distance_height_permille\": 1500}," +
            "\"overload_gauge\": {\"max\": 1000, \"segment_cost\": 200, \"gain_on_hit\": 40, \"gain_on_damage_taken\": 25, \"gain_on_perfect_block\": 120, \"gain_on_perfect_dodge\": 100}," +
            "\"plus_move\": {\"damage_bonus_percent\": 20, \"weakness_damage_bonus_percent\": 30, \"block_pierce_min_percent\": 20, \"duration_bonus_percent\": 25, \"heal_bonus_percent\": 20, \"ailment_buildup_bonus_percent\": 30, \"range_bonus_percent\": 15}," +
            "\"encounter_stealth\": {\"suspicious_threshold\": 40, \"alert_threshold\": 100, \"vision_half_angle_deg\": 55, \"backstrike_half_angle_deg\": 60, \"fill_per_sec_front\": 80, \"fill_per_sec_side\": 45, \"decay_per_sec\": 30, \"elite_size_permille\": 1250, \"elite_backstrike_stagger_permille\": 600, \"boss_backstrike_stagger_permille\": 350, \"battle_ring_radius_mm\": 24000}," +
            "\"chemistry\": {\"conduct_radius_mm\": 8000, \"conduct_max_hops\": 3, \"conduct_falloff_percent\": 70, \"conduct_shock_buildup\": 25, \"ice_bridge_radius_mm\": 3500, \"ice_bridge_duration_ms\": 12000, \"updraft_radius_mm\": 4000, \"updraft_linger_ms\": 8000, \"wind_spread_radius_mm\": 6000, \"wind_spread_heat\": 30}," +
            "\"boss\": {\"windup_permille\": 1500, \"enrage\": [{\"hp_below_percent\": 66, \"move_speed_percent\": 15, \"cd_reduction_percent\": 15}, {\"hp_below_percent\": 33, \"move_speed_percent\": 30, \"cd_reduction_percent\": 30}]}," +
            "\"ai\": {\"keep_distance_permille\": 800, \"close_in_permille\": 500, \"hold_permille\": 900, \"follow_leash_mm\": 6000, \"territory_mm\": {\"avoidant\": 0, \"vigilant\": 4000, \"tolerant\": 8000, \"territorial\": 14000, \"aggressive\": 20000, \"dominant\": 28000}, \"body_mm\": {\"xs\": 200, \"s\": 400, \"m\": 700, \"l\": 1100, \"xl\": 1600, \"character\": 350}, \"computer_profiles\": {\"wild\": {\"reaction_delay_ms\": 0, \"block_chance_percent\": 0, \"perfect_block_chance_percent\": 0, \"dodge_chance_percent\": 0, \"perfect_dodge_chance_percent\": 0, \"weakness_weight_permille\": 0, \"stagger_focus_bonus_permille\": 0, \"moveset_switch_threshold_permille\": 0, \"overload_hp_below_percent\": 0, \"stance_safe_limit_permille\": 0}, \"general_player\": {\"reaction_delay_ms\": 260, \"block_chance_percent\": 35, \"perfect_block_chance_percent\": 10, \"dodge_chance_percent\": 25, \"perfect_dodge_chance_percent\": 10, \"weakness_weight_permille\": 500, \"stagger_focus_bonus_permille\": 250, \"moveset_switch_threshold_permille\": 350, \"overload_hp_below_percent\": 0, \"stance_safe_limit_permille\": 750}, \"story_player\": {\"reaction_delay_ms\": 160, \"block_chance_percent\": 55, \"perfect_block_chance_percent\": 30, \"dodge_chance_percent\": 45, \"perfect_dodge_chance_percent\": 30, \"weakness_weight_permille\": 850, \"stagger_focus_bonus_permille\": 600, \"moveset_switch_threshold_permille\": 200, \"overload_hp_below_percent\": 50, \"stance_safe_limit_permille\": 650}, \"boss_mythic\": {\"reaction_delay_ms\": 110, \"block_chance_percent\": 65, \"perfect_block_chance_percent\": 45, \"dodge_chance_percent\": 55, \"perfect_dodge_chance_percent\": 45, \"weakness_weight_permille\": 1000, \"stagger_focus_bonus_permille\": 850, \"moveset_switch_threshold_permille\": 150, \"overload_hp_below_percent\": 66, \"stance_safe_limit_permille\": 600}}}";

        private const string TuningV2SectionJson =
            "\"combat_balance\": {" +
            "\"hp_base_flat\": 600," +
            "\"speed_crit_permille_per_100\": 200," +
            "\"frostbite_phase1_permille\": 750," +
            "\"frostbite_freeze_duration_ms\": 1100," +
            "\"frostbite_cd_penalty_percent\": 10," +
            "\"burn_dot_power\": 12," +
            "\"burn_attack_penalty\": 5," +
            "\"turbulent_all_resist_penalty\": 20," +
            "\"ailment_buildup_permille\": {\"metal\": 1000, \"wood\": 1000, \"water\": 1000, \"fire\": 850, \"earth\": 1000, \"ice\": 800, \"wind\": 1500, \"thunder\": 1350, \"light\": 1000, \"shadow\": 1250}," +
            "\"element_damage_permille\": {\"metal\": 910, \"wood\": 920, \"water\": 860, \"fire\": 830, \"earth\": 920, \"ice\": 720, \"wind\": 1360, \"thunder\": 1210, \"light\": 1090, \"shadow\": 1150}" +
            "}";

        private static string V1Json() => "{" + BaseBalanceSectionsJson + "}";

        private static string V2Json() => "{" + BaseBalanceSectionsJson + "," + TuningV2SectionJson + "}";

        private static int[] Uniform(int value)
        {
            var table = new int[10];
            for (int i = 0; i < 10; i++) table[i] = value;
            return table;
        }

        private static CombatBalanceTuning MakeTuningV2()
        {
            var buildup = new int[10];
            buildup[(int)Element.Metal] = 1000;
            buildup[(int)Element.Wood] = 1000;
            buildup[(int)Element.Water] = 1000;
            buildup[(int)Element.Fire] = 850;
            buildup[(int)Element.Earth] = 1000;
            buildup[(int)Element.Ice] = 800;
            buildup[(int)Element.Wind] = 1500;
            buildup[(int)Element.Thunder] = 1350;
            buildup[(int)Element.Light] = 1000;
            buildup[(int)Element.Shadow] = 1250;

            var damage = new int[10];
            damage[(int)Element.Metal] = 910;
            damage[(int)Element.Wood] = 920;
            damage[(int)Element.Water] = 860;
            damage[(int)Element.Fire] = 830;
            damage[(int)Element.Earth] = 920;
            damage[(int)Element.Ice] = 720;
            damage[(int)Element.Wind] = 1360;
            damage[(int)Element.Thunder] = 1210;
            damage[(int)Element.Light] = 1090;
            damage[(int)Element.Shadow] = 1150;

            return new CombatBalanceTuning(
                hpBaseFlat: 600,
                speedCritPermillePer100: 200,
                frostbitePhase1Permille: 750,
                frostbiteFreezeDurationMs: 1100,
                frostbiteCdPenaltyPercent: 10,
                burnDotPower: 12,
                burnAttackPenalty: 5,
                turbulentAllResistPenalty: 20,
                ailmentBuildupPermille: buildup,
                elementDamagePermille: damage);
        }

        private static DerivedStats MakeStats()
        {
            return new DerivedStats(new DerivedStatsCoefficients(
                modelVersion: 1, statEffectiveCap: 10000,
                hpBase: 600, hpGain: 900, hpHalfStat: 100,
                meleeVolumeGainPermille: 1000, meleeVolumeHalfStat: 100,
                rangedGainPermille: 500, rangedHalfStat: 100, rangedCapMm: 36000,
                cdMinPermille: 400, cdHalfStat: 100, cdFloorMs: 250,
                speedBaseMmS: 4000, speedGainMmS: 2000, speedHalfStat: 100,
                evasionCapPermille: 400, evasionHalfStat: 150,
                hitFloorPermille: 50,
                hpPerPoint: 10, sharedBaseStat: 100,
                damageRatioMinPermille: 250, damageRatioMaxPermille: 4000));
        }

        private static EffectRulesConfig MakeRules() => new EffectRulesConfig(10, 300, 1000, 50, 150);

        private static Combatant MakeCombatant(int hp = 100, int speed = 100, int atkDef = 100,
            CombatBalanceTuning tuning = null, int level = 100)
        {
            var c = new Combatant(MakeStats(), MakeRules(),
                new CreatureStats(hp, speed, atkDef, atkDef, atkDef, atkDef),
                Uniform(100), Uniform(100), new EffectBook(), 2);
            c.Level = level;
            if (tuning != null)
            {
                c.ConfigureCombatBalance(tuning);
            }

            return c;
        }

        private static CastMove DamageMove(Element element, int power = 100, int accuracy = 100) =>
            new CastMove($"move_{element}", element, MoveKind.Damage, power, accuracy, 2000, false, default, 0,
                Polarity.Yang, RangeClass.Melee);

        [Test]
        public void FromJson_ParsesAllTuningV2CombatBalanceParameters()
        {
            CombatBalance balance = CombatBalance.FromJson(V2Json());
            CombatBalanceTuning t = balance.Tuning;

            Assert.That(t.HpBaseFlat, Is.EqualTo(600));
            Assert.That(t.SpeedCritPermillePer100, Is.EqualTo(200));
            Assert.That(t.FrostbitePhase1Permille, Is.EqualTo(750));
            Assert.That(t.FrostbiteFreezeDurationMs, Is.EqualTo(1100));
            Assert.That(t.FrostbiteCdPenaltyPercent, Is.EqualTo(10));
            Assert.That(t.BurnDotPower, Is.EqualTo(12));
            Assert.That(t.BurnAttackPenalty, Is.EqualTo(5));
            Assert.That(t.TurbulentAllResistPenalty, Is.EqualTo(20));

            Assert.That(t.AilmentBuildupPermille(Element.Metal), Is.EqualTo(1000));
            Assert.That(t.AilmentBuildupPermille(Element.Wood), Is.EqualTo(1000));
            Assert.That(t.AilmentBuildupPermille(Element.Water), Is.EqualTo(1000));
            Assert.That(t.AilmentBuildupPermille(Element.Fire), Is.EqualTo(850));
            Assert.That(t.AilmentBuildupPermille(Element.Earth), Is.EqualTo(1000));
            Assert.That(t.AilmentBuildupPermille(Element.Ice), Is.EqualTo(800));
            Assert.That(t.AilmentBuildupPermille(Element.Wind), Is.EqualTo(1500));
            Assert.That(t.AilmentBuildupPermille(Element.Thunder), Is.EqualTo(1350));
            Assert.That(t.AilmentBuildupPermille(Element.Light), Is.EqualTo(1000));
            Assert.That(t.AilmentBuildupPermille(Element.Shadow), Is.EqualTo(1250));
            Assert.That(t.AilmentBuildupPermille(Ailment.Frostbite), Is.EqualTo(800));
            Assert.That(t.AilmentBuildupPermille(Ailment.Turbulent), Is.EqualTo(1500));

            Assert.That(t.ElementDamagePermille(Element.Metal), Is.EqualTo(910));
            Assert.That(t.ElementDamagePermille(Element.Wood), Is.EqualTo(920));
            Assert.That(t.ElementDamagePermille(Element.Water), Is.EqualTo(860));
            Assert.That(t.ElementDamagePermille(Element.Fire), Is.EqualTo(830));
            Assert.That(t.ElementDamagePermille(Element.Earth), Is.EqualTo(920));
            Assert.That(t.ElementDamagePermille(Element.Ice), Is.EqualTo(720));
            Assert.That(t.ElementDamagePermille(Element.Wind), Is.EqualTo(1360));
            Assert.That(t.ElementDamagePermille(Element.Thunder), Is.EqualTo(1210));
            Assert.That(t.ElementDamagePermille(Element.Light), Is.EqualTo(1090));
            Assert.That(t.ElementDamagePermille(Element.Shadow), Is.EqualTo(1150));
        }

        [Test]
        public void FromJson_WhenCombatBalanceAbsent_FallsBackToV1Defaults()
        {
            CombatBalance balance = CombatBalance.FromJson(V1Json());
            CombatBalanceTuning t = balance.Tuning;

            Assert.That(t.HpBaseFlat, Is.EqualTo(0));
            Assert.That(t.SpeedCritPermillePer100, Is.EqualTo(0));
            Assert.That(t.FrostbitePhase1Permille, Is.EqualTo(500));
            Assert.That(t.FrostbiteFreezeDurationMs, Is.EqualTo(1800));
            Assert.That(t.FrostbiteCdPenaltyPercent, Is.EqualTo(20));
            Assert.That(t.BurnDotPower, Is.EqualTo(18));
            Assert.That(t.BurnAttackPenalty, Is.EqualTo(10));
            Assert.That(t.TurbulentAllResistPenalty, Is.EqualTo(0));

            for (int i = 0; i < CombatBalanceTuning.ElementCount; i++)
            {
                var elem = (Element)i;
                Assert.That(t.AilmentBuildupPermille(elem), Is.EqualTo(1000));
                Assert.That(t.ElementDamagePermille(elem), Is.EqualTo(1000));
            }
        }

        [Test]
        public void FromJson_PartialCombatBalance_PreservesExplicitZeroAndDefaultsOmittedFields()
        {
            string partialJson = "{" + BaseBalanceSectionsJson +
                ",\"combat_balance\": {\"hp_base_flat\": 0, \"burn_attack_penalty\": 0, \"element_damage_permille\": {\"ice\": 720}}}";
            CombatBalanceTuning t = CombatBalance.FromJson(partialJson).Tuning;

            Assert.That(t.HpBaseFlat, Is.EqualTo(0));
            Assert.That(t.BurnAttackPenalty, Is.EqualTo(0));
            Assert.That(t.FrostbitePhase1Permille, Is.EqualTo(CombatBalanceTuning.DefaultFrostbitePhase1Permille));
            Assert.That(t.BurnDotPower, Is.EqualTo(CombatBalanceTuning.DefaultBurnDotPower));
            Assert.That(t.ElementDamagePermille(Element.Ice), Is.EqualTo(720));
            Assert.That(t.ElementDamagePermille(Element.Fire), Is.EqualTo(1000));
            Assert.That(t.AilmentBuildupPermille(Element.Wind), Is.EqualTo(1000));
        }

        [Test]
        public void Contracts_RejectOutOfRangeIntegerBoundsAndInvalidArguments()
        {
            Assert.Throws<ContractException>(() => new CombatBalanceTuning(-1, 0, 500, 1800, 20, 18, 10, 0));
            Assert.Throws<ContractException>(() => new CombatBalanceTuning(CombatBalanceTuning.MaxHpBaseFlat + 1, 0, 500, 1800, 20, 18, 10, 0));
            Assert.Throws<ContractException>(() => new CombatBalanceTuning(0, -1, 500, 1800, 20, 18, 10, 0));
            Assert.Throws<ContractException>(() => new CombatBalanceTuning(0, 1001, 500, 1800, 20, 18, 10, 0));
            Assert.Throws<ContractException>(() => new CombatBalanceTuning(0, 0, 0, 1800, 20, 18, 10, 0));
            Assert.Throws<ContractException>(() => new CombatBalanceTuning(0, 0, 1001, 1800, 20, 18, 10, 0));
            Assert.Throws<ContractException>(() => new CombatBalanceTuning(0, 0, 500, 0, 20, 18, 10, 0));
            Assert.Throws<ContractException>(() => new CombatBalanceTuning(0, 0, 500, CombatBalanceTuning.MaxFrostbiteFreezeDurationMs + 1, 20, 18, 10, 0));
            Assert.Throws<ContractException>(() => new CombatBalanceTuning(0, 0, 500, 1800, -1, 18, 10, 0));
            Assert.Throws<ContractException>(() => new CombatBalanceTuning(0, 0, 500, 1800, 101, 18, 10, 0));
            Assert.Throws<ContractException>(() => new CombatBalanceTuning(0, 0, 500, 1800, 20, 0, 10, 0));
            Assert.Throws<ContractException>(() => new CombatBalanceTuning(0, 0, 500, 1800, 20, 18, -1, 0));
            Assert.Throws<ContractException>(() => new CombatBalanceTuning(0, 0, 500, 1800, 20, 18, 101, 0));
            Assert.Throws<ContractException>(() => new CombatBalanceTuning(0, 0, 500, 1800, 20, 18, 10, -1));
            Assert.Throws<ContractException>(() => new CombatBalanceTuning(0, 0, 500, 1800, 20, 18, 10, 101));

            Assert.Throws<ContractException>(() => new CombatBalanceTuning(0, 0, 500, 1800, 20, 18, 10, 0, new int[9]));
            int[] zeroTable = Uniform(1000);
            zeroTable[0] = 0;
            Assert.Throws<ContractException>(() => new CombatBalanceTuning(0, 0, 500, 1800, 20, 18, 10, 0, zeroTable));
            int[] overTable = Uniform(1000);
            overTable[0] = CombatBalanceTuning.MaxElementPermille + 1;
            Assert.Throws<ContractException>(() => new CombatBalanceTuning(0, 0, 500, 1800, 20, 18, 10, 0, null, overTable));

            Assert.Throws<ContractException>(() => CombatBalanceTuning.Default.AilmentBuildupPermille((Element)99));
            Assert.Throws<ContractException>(() => CombatBalanceTuning.Default.AilmentBuildupPermille((Ailment)99));
            Assert.Throws<ContractException>(() => CombatBalanceTuning.Default.ElementDamagePermille((Element)99));
            Assert.Throws<ContractException>(() => CombatBalanceTuning.Default.SpeedCritBonusPermille(-1));
            Assert.Throws<ContractException>(() => new AilmentBook().ConfigureCombatBalance(null));
            Assert.Throws<ContractException>(() => MakeCombatant().ConfigureCombatBalance(null));
            Assert.Throws<ContractException>(() => MakeStats().MaxHpFromPoints(100, -1));
            Assert.Throws<ContractException>(() => MakeStats().MaxHpFromPoints(100, 600, 0));
            Assert.Throws<ContractException>(() => DamageModel.ScalePowerByPermille(50, 0));
            Assert.Throws<ContractException>(() => DamageModel.ScalePowerByPermille(50, DamageModel.MaxWeaponPermille + 1));
        }

        [Test]
        public void HpBaseFlat_AddsLevelScaledFloorToMaxHp_AndKeepsV1ParityAtZero()
        {
            DerivedStats stats = MakeStats();
            Assert.That(stats.MaxHpFromPoints(100, 0), Is.EqualTo(stats.MaxHpFromPoints(100)));
            Assert.That(stats.MaxHpFromPoints(100, 600, LevelCurve.PpmOne), Is.EqualTo(1600));

            int lv50Ppm = LevelCurve.Ppm(50);
            int expectedFlatLv50 = (int)(((long)600 * lv50Ppm + LevelCurve.PpmOne / 2) / LevelCurve.PpmOne);
            Assert.That(stats.MaxHpFromPoints(100, 600, lv50Ppm), Is.EqualTo(1000 + expectedFlatLv50));

            Combatant v1 = MakeCombatant(hp: 100, level: 100);
            Assert.That(v1.MaxHp, Is.EqualTo(1000));

            Combatant v2 = MakeCombatant(hp: 100, level: 100, tuning: MakeTuningV2());
            Assert.That(v2.MaxHp, Is.EqualTo(1600));
            Assert.That(v2.Hp, Is.EqualTo(1600));

            Combatant v2Lv50 = MakeCombatant(hp: 100, level: 50, tuning: MakeTuningV2());
            Assert.That(v2Lv50.MaxHp, Is.EqualTo(1000 + expectedFlatLv50));
        }

        [Test]
        public void SpeedCritFeedback_GrantsCritBonusAboveNeutralSpeed_AndZeroInV1()
        {
            CombatBalanceTuning v2 = MakeTuningV2();
            Assert.That(CombatBalanceTuning.Default.SpeedCritBonusPermille(200), Is.EqualTo(0));
            Assert.That(v2.SpeedCritBonusPermille(80), Is.EqualTo(0));
            Assert.That(v2.SpeedCritBonusPermille(100), Is.EqualTo(0));
            Assert.That(v2.SpeedCritBonusPermille(150), Is.EqualTo(100));
            Assert.That(v2.SpeedCritBonusPermille(200), Is.EqualTo(200));
            Assert.That(v2.SpeedCritBonusPermille(1000), Is.EqualTo(DerivedStats.Permille));

            Combatant fastV1 = MakeCombatant(speed: 150);
            Assert.That(fastV1.BeginCast(0, DamageMove(Element.Wind), 0, out CastContext ctxV1), Is.EqualTo(CastResult.Accepted));
            Assert.That(ctxV1.CritRatePermille, Is.EqualTo(50));

            Combatant fastV2 = MakeCombatant(speed: 150, tuning: v2);
            Assert.That(fastV2.BeginCast(0, DamageMove(Element.Wind), 0, out CastContext ctxV2), Is.EqualTo(CastResult.Accepted));
            Assert.That(ctxV2.CritRatePermille, Is.EqualTo(150));
        }

        [Test]
        public void FrostbiteTuning_AdjustsPhase1Threshold_FreezeDuration_AndCdPenalty()
        {
            CombatBalanceTuning v2 = MakeTuningV2();

            // Phase 1 threshold: 500‰ (v1) triggers at 50 gauge; 750‰ (v2) requires 75 gauge.
            // Note: Ice ailment_buildup_permille is 800 in v2, so base 63 -> 50 gauge, base 94 -> 75 gauge.
            var v1Book = new AilmentBook();
            AilmentActionResult v1At50 = v1Book.ApplyBuildup(Ailment.Frostbite, 50, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, 1000, 100);
            Assert.That(v1At50.Triggered, Is.True);
            Assert.That(v1Book.IsActive(Ailment.Frostbite, 200), Is.True);
            Assert.That(v1Book.IsFrozen(200), Is.False);

            var v1Totals = new ModifierTotals();
            v1Book.CollectModifiers(v1Totals, 200);
            Assert.That(v1Totals.CdPercent(Element.Fire), Is.EqualTo(20));

            var v2Book = new AilmentBook(isBoss: false, tuning: v2);
            // base 63 * 800 / 1000 = 50 gauge (< 75% threshold -> no phase 1).
            AilmentActionResult v2At50 = v2Book.ApplyBuildup(Ailment.Frostbite, 63, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, 1000, 100);
            Assert.That(v2Book.Gauge(Ailment.Frostbite), Is.EqualTo(50));
            Assert.That(v2At50.Triggered, Is.False);
            Assert.That(v2Book.IsActive(Ailment.Frostbite, 200), Is.False);

            // Add base 32 * 800 / 1000 = 26 -> 76 gauge (>= 75% threshold -> phase 1 active with +10% CD penalty).
            AilmentActionResult v2At76 = v2Book.ApplyBuildup(Ailment.Frostbite, 32, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, 1000, 200);
            Assert.That(v2At76.Triggered, Is.True);
            Assert.That(v2Book.IsActive(Ailment.Frostbite, 300), Is.True);
            Assert.That(v2Book.IsFrozen(300), Is.False);

            var v2Totals = new ModifierTotals();
            v2Book.CollectModifiers(v2Totals, 300);
            Assert.That(v2Totals.CdPercent(Element.Fire), Is.EqualTo(10));

            // Full freeze duration: 1100 ms in v2 (vs 1800 ms in v1).
            v2Book.ApplyBuildup(Ailment.Frostbite, 50, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, 1000, 1000);
            Assert.That(v2Book.IsFrozen(2099), Is.True);
            Assert.That(v2Book.IsFrozen(2100), Is.False);

            // BOSS retains 3000 ms non-freeze downgrade and +40% CD penalty even under v2.
            var bossBook = new AilmentBook(isBoss: true, tuning: v2);
            bossBook.ApplyBuildup(Ailment.Frostbite, 250, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, 3000, 1000);
            Assert.That(bossBook.IsFrozen(1500), Is.False);
            Assert.That(bossBook.IsActive(Ailment.Frostbite, 3999), Is.True);
            var bossTotals = new ModifierTotals();
            bossBook.CollectModifiers(bossTotals, 1500);
            Assert.That(bossTotals.CdPercent(Element.Fire), Is.EqualTo(40));
        }

        [Test]
        public void BurnTuning_ReducesDotPowerAndAttackPenalty()
        {
            CombatBalanceTuning v2 = MakeTuningV2();

            var v1Book = new AilmentBook();
            v1Book.ApplyBuildup(Ailment.Burn, 100, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, 1000, 0);
            AilmentStepResult v1Step = v1Book.Step(1000, 1000, 100, 100, 100, 100, 100);
            Assert.That(v1Step.BurnDamage, Is.EqualTo(18));

            var v2Book = new AilmentBook(isBoss: false, tuning: v2);
            // Fire buildup_permille = 850, so base 120 -> 102 >= 100 triggers Burn.
            v2Book.ApplyBuildup(Ailment.Burn, 120, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, 1000, 0);
            AilmentStepResult v2Step = v2Book.Step(1000, 1000, 100, 100, 100, 100, 100);
            Assert.That(v2Step.BurnDamage, Is.EqualTo(12));

            // Attack penalty during Burn: -5 in v2 vs -10 in v1.
            Combatant cV1 = MakeCombatant(atkDef: 100);
            cV1.Ailments.ApplyBuildup(Ailment.Burn, 100, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, 1000, 0);
            cV1.BeginCast(0, DamageMove(Element.Fire), 100, out CastContext burnV1);
            Assert.That(burnV1.Attack, Is.EqualTo(90));

            Combatant cV2 = MakeCombatant(atkDef: 100, tuning: v2);
            cV2.Ailments.ApplyBuildup(Ailment.Burn, 120, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, 1000, 0);
            cV2.BeginCast(0, DamageMove(Element.Fire), 100, out CastContext burnV2);
            Assert.That(burnV2.Attack, Is.EqualTo(95));
        }

        [Test]
        public void TurbulentTuning_AppliesAllResistPenaltyInV2_AndNoneInV1()
        {
            var v1Book = new AilmentBook();
            v1Book.ApplyBuildup(Ailment.Turbulent, 100, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, 1000, 0);
            var v1Totals = new ModifierTotals();
            v1Book.CollectModifiers(v1Totals, 100);
            Assert.That(v1Totals.ResistDelta(Element.Fire), Is.EqualTo(0));
            Assert.That(v1Totals.ResistDelta(Element.Wind), Is.EqualTo(0));

            var v2Book = new AilmentBook(isBoss: false, tuning: MakeTuningV2());
            // Wind buildup_permille = 1500, so base 67 -> 101 >= 100 triggers Turbulent.
            AilmentActionResult res = v2Book.ApplyBuildup(Ailment.Turbulent, 67, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, 1000, 0);
            Assert.That(res.Triggered, Is.True);
            var v2Totals = new ModifierTotals();
            v2Book.CollectModifiers(v2Totals, 100);
            for (int i = 0; i < CombatBalanceTuning.ElementCount; i++)
            {
                Assert.That(v2Totals.ResistDelta((Element)i), Is.EqualTo(-20));
            }
        }

        [Test]
        public void TenElementMultipliers_ScaleAilmentBuildupAndMoveDamagePower()
        {
            CombatBalanceTuning v2 = MakeTuningV2();

            // Buildup scaling across representative boosted/nerfed/neutral elements.
            var book = new AilmentBook(isBoss: false, tuning: v2);
            book.ApplyBuildup(Ailment.Turbulent, 40, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, 1000, 100);
            Assert.That(book.Gauge(Ailment.Turbulent), Is.EqualTo(60)); // 40 * 1500 / 1000
            book.ApplyBuildup(Ailment.Shock, 40, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, 1000, 100);
            Assert.That(book.Gauge(Ailment.Shock), Is.EqualTo(54)); // 40 * 1350 / 1000
            book.ApplyBuildup(Ailment.Eclipse, 40, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, 1000, 100);
            Assert.That(book.Gauge(Ailment.Eclipse), Is.EqualTo(50)); // 40 * 1250 / 1000
            book.ApplyBuildup(Ailment.Burn, 40, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, 1000, 100);
            Assert.That(book.Gauge(Ailment.Burn), Is.EqualTo(34)); // 40 * 850 / 1000
            book.ApplyBuildup(Ailment.Frostbite, 40, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, 1000, 100);
            Assert.That(book.Gauge(Ailment.Frostbite), Is.EqualTo(32)); // 40 * 800 / 1000
            book.ApplyBuildup(Ailment.Sunder, 40, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, 1000, 100);
            Assert.That(book.Gauge(Ailment.Sunder), Is.EqualTo(40)); // 40 * 1000 / 1000

            // Damage power scaling via DamageModel.ScalePowerByPermille and Combatant.BeginCast.
            Assert.That(DamageModel.ScalePowerByPermille(0, 1360), Is.EqualTo(0));
            Assert.That(DamageModel.ScalePowerByPermille(100, 720), Is.EqualTo(72));
            Assert.That(DamageModel.ScalePowerByPermille(100, 1360), Is.EqualTo(136));
            Assert.That(DamageModel.ScalePowerByPermille(100, 1000), Is.EqualTo(100));

            Combatant attackerV2 = MakeCombatant(tuning: v2);
            attackerV2.BeginCast(0, DamageMove(Element.Ice, power: 100), 0, out CastContext iceCtx);
            Assert.That(iceCtx.ElementDamagePermille, Is.EqualTo(720));
            Assert.That(iceCtx.EffectivePower, Is.EqualTo(72));

            attackerV2.BeginCast(1, DamageMove(Element.Wind, power: 100), 0, out CastContext windCtx);
            Assert.That(windCtx.ElementDamagePermille, Is.EqualTo(1360));
            Assert.That(windCtx.EffectivePower, Is.EqualTo(136));

            // End-to-end ReceiveHostile reflects scaled EffectivePower (non-crit via 0% crit rate).
            var noCritBook = new EffectBook("nocrit", new TriggerSpec(TriggerType.Always, false, default, 0, 0),
                new[] { new EffectSpec(EffectType.CritRateMod, false, default, -100, 0, 1) });
            var caster = new Combatant(MakeStats(), MakeRules(), new CreatureStats(100, 100, 100, 100, 100, 100),
                Uniform(100), Uniform(100), noCritBook, 2);
            caster.ConfigureCombatBalance(v2);
            caster.BeginCast(0, DamageMove(Element.Wind, power: 100), 0, out CastContext hostWindCtx);
            caster.BeginCast(1, DamageMove(Element.Ice, power: 100), 0, out CastContext hostIceCtx);

            var rng = new Pcg32(42UL, 7UL);
            HitReport windHit = default;
            for (int i = 0; i < 16 && windHit.Outcome != HitOutcome.Hit; i++)
            {
                windHit = MakeCombatant(hp: 200).ReceiveHostile(hostWindCtx, true, ref rng, 0);
            }

            HitReport iceHit = default;
            for (int i = 0; i < 16 && iceHit.Outcome != HitOutcome.Hit; i++)
            {
                iceHit = MakeCombatant(hp: 200).ReceiveHostile(hostIceCtx, true, ref rng, 0);
            }

            Assert.That(windHit.Outcome, Is.EqualTo(HitOutcome.Hit));
            Assert.That(iceHit.Outcome, Is.EqualTo(HitOutcome.Hit));
            Assert.That(windHit.Damage, Is.EqualTo(136));
            Assert.That(iceHit.Damage, Is.EqualTo(72));
        }

        [Test]
        public void ShippedBalanceJson_HasZeroHiddenElementMultipliers()
        {
            string json = System.IO.File.ReadAllText(BalanceFixture.RepoPath("Data", "balance.json"));
            CombatBalanceTuning t = CombatBalance.FromJson(json).Tuning;

            Assert.That(t.HpBaseFlat, Is.EqualTo(2400));
            Assert.That(t.EliteHpMultiplier, Is.EqualTo(4));
            Assert.That(t.BossHpMultiplier, Is.EqualTo(14));

            for (int i = 0; i < CombatBalanceTuning.ElementCount; i++)
            {
                var elem = (Element)i;
                Assert.That(t.ElementDamagePermille(elem), Is.EqualTo(1000), $"element_damage_permille.{elem}");
                Assert.That(t.AilmentBuildupPermille(elem), Is.EqualTo(1000), $"ailment_buildup_permille.{elem}");
            }
        }

        [Test]
        public void EliteAndBossHpMultipliers_DefaultToV1AndNormalizeBossToxin()
        {
            CombatBalanceTuning v1 = CombatBalance.FromJson(V1Json()).Tuning;
            Assert.That(v1.EliteHpMultiplier, Is.EqualTo(CombatBalanceTuning.DefaultEliteHpMultiplier));
            Assert.That(v1.BossHpMultiplier, Is.EqualTo(CombatBalanceTuning.DefaultBossHpMultiplier));

            Assert.Throws<ContractException>(() => new CombatBalanceTuning(0, 0, 500, 1800, 20, 18, 10, 0, null, null, 0, 3));
            Assert.Throws<ContractException>(() => new CombatBalanceTuning(0, 0, 500, 1800, 20, 18, 10, 0, null, null, 21, 3));
            Assert.Throws<ContractException>(() => new CombatBalanceTuning(0, 0, 500, 1800, 20, 18, 10, 0, null, null, 1, 0));
            Assert.Throws<ContractException>(() => new CombatBalanceTuning(0, 0, 500, 1800, 20, 18, 10, 0, null, null, 1, 51));

            var scaled = new CombatBalanceTuning(0, 0, 500, 1800, 20, 18, 10, 0, null, null, 4, 14);
            var bossBook = new AilmentBook(isBoss: true, tuning: scaled);
            // 14000 / 14 = 1000 equivalent HP -> 2.5% = 25 toxin damage per tick (not inflated by 14x HP).
            bossBook.ApplyBuildup(Ailment.Toxin, 200, 100, 0, false, false, 1000, 1000, 100, 100, LevelCurve.PpmOne, 14000, 0);
            AilmentStepResult step = bossBook.Step(1000, 14000, 100, 100, 100, 100, 100);
            Assert.That(step.ToxinDamage, Is.EqualTo(25));
        }
    }
}
