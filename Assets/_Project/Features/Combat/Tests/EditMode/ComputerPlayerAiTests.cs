using System.Collections.Generic;
using System.IO;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.GameData;
using Cosmimera.Planet;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Combat.Tests
{
    public sealed class ComputerPlayerAiTests
    {
        private sealed class FlatSurface : IEncounterSurface
        {
            public float GroundAltitude(float3 direction) => 0f;
            public bool IsSea(float3 direction) => false;
            public bool IsBlocked(float3 direction, float clearanceM) => false;
        }

        private const float R = 640f;
        private const int Dt = 50;
        private readonly List<Object> _created = new List<Object>();
        private PlanetConfig _planet;
        private CombatBalance _balance;
        private static readonly AiCommand Free = new AiCommand(AiCommandKind.Free, CombatAi.NoTarget);

        [SetUp]
        public void SetUp()
        {
            _planet = new PlanetConfig(R, float3.zero);
            _balance = CombatBalance.FromJson(File.ReadAllText(BalanceFixture.RepoPath("Data", "balance.json")));
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in _created) Object.DestroyImmediate(o);
            _created.Clear();
        }

        private float3 Feet => _planet.ToWorld(AtMeters(-30f), 0f);

        private static float3 AtMeters(float meters)
        {
            float angle = meters / R;
            return math.normalize(new float3(math.sin(angle), math.cos(angle), 0f));
        }

        private MoveDef Move(string id, Element elem, int power, int cooldownMs, int windupMs, int rangeMm = 4000,
            MoveShape shape = MoveShape.Front)
        {
            var m = ScriptableObject.CreateInstance<MoveDef>();
            _created.Add(m);
            m.SetId(id);
            m.Set(elem, MoveKind.Damage, power, null, 0, 0, cooldownMs, 100, RangeClass.Melee, shape, rangeMm,
                MoveMovement.None, BurstOrigin.Caster);
            m.SetWindup(windupMs);
            return m;
        }

        private CreatureDef Creature(string id, MoveDef move, int[] resist = null,
            CreatureStage stage = CreatureStage.Juvenile, int hp = 200, int agi = 25, bool mythic = false)
        {
            var c = ScriptableObject.CreateInstance<CreatureDef>();
            _created.Add(c);
            c.SetId(id);
            TestWild.WithHabit(c, Habit.Tolerant).Set("line_" + id, stage, CreatureSizeClass.M, AiStyle.Hold, null, null, 0,
                new List<EvolutionMaterial>(), resist ?? new int[10],
                new List<ElementValue> { new ElementValue(move.Element, 15) },
                new CreatureStats(hp, agi, 25, 25, 25, 25), move, null, "{}", false);
            c.SetMythic(mythic);
            return c;
        }

        private static int[] ResistWith(Element elem, int value)
        {
            var r = new int[10];
            for (int i = 0; i < 10; i++) r[i] = DamageModel.NeutralStat;
            r[(int)elem] = value;
            return r;
        }

        private CombatBalance WithProfiles(ComputerAiProfile wild, ComputerAiProfile general,
            ComputerAiProfile story, ComputerAiProfile boss)
        {
            string json = File.ReadAllText(BalanceFixture.RepoPath("Data", "balance.json"));
            var root = Newtonsoft.Json.Linq.JObject.Parse(json);
            Newtonsoft.Json.Linq.JToken cp = root["ai"]["computer_profiles"];
            WriteProfile(cp["wild"], wild);
            WriteProfile(cp["general_player"], general);
            WriteProfile(cp["story_player"], story);
            WriteProfile(cp["boss_mythic"], boss);
            return CombatBalance.FromJson(root.ToString(Newtonsoft.Json.Formatting.None));
        }

        private static void WriteProfile(Newtonsoft.Json.Linq.JToken dst, in ComputerAiProfile p)
        {
            dst["reaction_delay_ms"] = p.ReactionDelayMs;
            dst["block_chance_percent"] = p.BlockChancePercent;
            dst["perfect_block_chance_percent"] = p.PerfectBlockChancePercent;
            dst["dodge_chance_percent"] = p.DodgeChancePercent;
            dst["perfect_dodge_chance_percent"] = p.PerfectDodgeChancePercent;
            dst["weakness_weight_permille"] = p.WeaknessWeightPermille;
            dst["stagger_focus_bonus_permille"] = p.StaggerFocusBonusPermille;
            dst["moveset_switch_threshold_permille"] = p.MoveSetSwitchThresholdPermille;
            dst["overload_hp_below_percent"] = p.OverloadHpBelowPercent;
            dst["stance_safe_limit_permille"] = p.StanceSafeLimitPermille;
        }

        private static bool HasEvent(Encounter e, EncounterEventKind kind, int sourceId = -1, int targetId = -1)
        {
            foreach (EncounterEvent ev in e.Events)
            {
                if (ev.Kind == kind &&
                    (sourceId == -1 || ev.SourceId == sourceId) &&
                    (targetId == -1 || ev.TargetId == targetId))
                {
                    return true;
                }
            }

            return false;
        }

        [Test]
        public void Profile_and_tuning_enforce_contracts()
        {
            Assert.Throws<ContractException>(() => new ComputerAiProfile(-1, 0, 0, 0, 0, 0, 0, 0, 0, 0));
            Assert.Throws<ContractException>(() => new ComputerAiProfile(2001, 0, 0, 0, 0, 0, 0, 0, 0, 0));
            Assert.Throws<ContractException>(() => new ComputerAiProfile(0, 101, 0, 0, 0, 0, 0, 0, 0, 0));
            Assert.Throws<ContractException>(() => new ComputerAiProfile(0, 0, 0, 0, 0, 1001, 0, 0, 0, 0));
            Assert.Throws<ContractException>(() => new ComputerAiProfile(0, 0, 0, 0, 0, 0, 0, 0, 101, 0));
            Assert.Throws<ContractException>(() => new ComputerAiProfile(0, 0, 0, 0, 0, 0, 0, 0, 0, 1001));

            ComputerAiProfile p = _balance.ComputerAi.StoryPlayer;
            Assert.Throws<ContractException>(() => p.ApplyPersonality((ComputerAiPersonality)99));
            Assert.Throws<ContractException>(() => _balance.ComputerAi.BaseProfile((ComputerAiTier)99));
            Assert.Throws<ContractException>(() => _balance.ComputerAi.Resolve((ComputerAiTier)99, ComputerAiPersonality.Standard));

            var enc = new Encounter(_planet, _balance, new FlatSurface(), 1UL);
            int tid = enc.RegisterTrainer();
            EncounterUnit u = enc.AddWildT(Creature("w", Move("m", Element.Fire, 20, 1000, 0)), null, AtMeters(0f), 10);
            Assert.Throws<ContractException>(() => enc.SetUnitAiProfile(-1, ComputerAiTier.Wild));
            Assert.Throws<ContractException>(() => enc.SetUnitAiProfile(u.Id, (ComputerAiTier)99));
            Assert.Throws<ContractException>(() => enc.SetUnitAiProfile(u.Id, ComputerAiTier.Wild, (ComputerAiPersonality)99));
            Assert.Throws<ContractException>(() => enc.SetTrainerAiProfile(-1, ComputerAiTier.GeneralPlayer));
            Assert.Throws<ContractException>(() => enc.SetTrainerAiProfile(tid, (ComputerAiTier)99));
            Assert.Throws<ContractException>(() => enc.SetTrainerAiProfile(tid, ComputerAiTier.GeneralPlayer, (ComputerAiPersonality)99));
        }

        [Test]
        public void Balance_profiles_follow_strict_tier_ordering_Wild_lt_General_lt_Story_lt_BossMythic()
        {
            ComputerAiTuning t = _balance.ComputerAi;
            Assert.That(t.Wild.CanDefend, Is.False);
            Assert.That(t.Wild.WeaknessWeightPermille, Is.Zero);

            Assert.That(t.GeneralPlayer.CanDefend, Is.True);
            Assert.That(t.GeneralPlayer.ReactionDelayMs, Is.GreaterThan(t.StoryPlayer.ReactionDelayMs));
            Assert.That(t.StoryPlayer.ReactionDelayMs, Is.GreaterThan(t.BossMythic.ReactionDelayMs));

            Assert.That(t.GeneralPlayer.BlockChancePercent, Is.LessThan(t.StoryPlayer.BlockChancePercent));
            Assert.That(t.StoryPlayer.BlockChancePercent, Is.LessThan(t.BossMythic.BlockChancePercent));

            Assert.That(t.GeneralPlayer.PerfectBlockChancePercent, Is.LessThan(t.StoryPlayer.PerfectBlockChancePercent));
            Assert.That(t.StoryPlayer.PerfectBlockChancePercent, Is.LessThan(t.BossMythic.PerfectBlockChancePercent));

            Assert.That(t.GeneralPlayer.DodgeChancePercent, Is.LessThan(t.StoryPlayer.DodgeChancePercent));
            Assert.That(t.StoryPlayer.DodgeChancePercent, Is.LessThan(t.BossMythic.DodgeChancePercent));

            Assert.That(t.GeneralPlayer.WeaknessWeightPermille, Is.LessThan(t.StoryPlayer.WeaknessWeightPermille));
            Assert.That(t.StoryPlayer.WeaknessWeightPermille, Is.LessThanOrEqualTo(t.BossMythic.WeaknessWeightPermille));

            Assert.That(t.GeneralPlayer.StaggerFocusBonusPermille, Is.LessThan(t.StoryPlayer.StaggerFocusBonusPermille));
            Assert.That(t.StoryPlayer.StaggerFocusBonusPermille, Is.LessThan(t.BossMythic.StaggerFocusBonusPermille));
        }

        [Test]
        public void Personalities_adjust_tier_capabilities_as_specified()
        {
            ComputerAiProfile story = _balance.ComputerAi.StoryPlayer;
            ComputerAiProfile tutorial = story.ApplyPersonality(ComputerAiPersonality.Tutorial);
            Assert.That(tutorial.ReactionDelayMs, Is.GreaterThan(story.ReactionDelayMs));
            Assert.That(tutorial.BlockChancePercent, Is.LessThan(story.BlockChancePercent));
            Assert.That(tutorial.PerfectBlockChancePercent, Is.Zero);
            Assert.That(tutorial.PerfectDodgeChancePercent, Is.Zero);
            Assert.That(tutorial.OverloadHpBelowPercent, Is.Zero);

            ComputerAiProfile aggressive = story.ApplyPersonality(ComputerAiPersonality.Aggressive);
            Assert.That(aggressive.ReactionDelayMs, Is.LessThanOrEqualTo(story.ReactionDelayMs));
            Assert.That(aggressive.DodgeChancePercent, Is.GreaterThanOrEqualTo(story.DodgeChancePercent));
            Assert.That(aggressive.StaggerFocusBonusPermille, Is.GreaterThanOrEqualTo(story.StaggerFocusBonusPermille));

            ComputerAiProfile defensive = story.ApplyPersonality(ComputerAiPersonality.Defensive);
            Assert.That(defensive.BlockChancePercent, Is.GreaterThanOrEqualTo(story.BlockChancePercent));
            Assert.That(defensive.PerfectBlockChancePercent, Is.GreaterThanOrEqualTo(story.PerfectBlockChancePercent));

            ComputerAiProfile mythic = _balance.ComputerAi.BossMythic.ApplyPersonality(ComputerAiPersonality.Mythic);
            Assert.That(mythic.ReactionDelayMs, Is.LessThanOrEqualTo(_balance.ComputerAi.BossMythic.ReactionDelayMs));
            Assert.That(mythic.PerfectBlockChancePercent, Is.GreaterThan(_balance.ComputerAi.BossMythic.PerfectBlockChancePercent));
            Assert.That(mythic.PerfectDodgeChancePercent, Is.Zero, "GD-02: AI never gets random perfect dodge");
            Assert.That(mythic.WeaknessWeightPermille, Is.EqualTo(1000));
        }

        [Test]
        public void EvaluateDefense_respects_reaction_delay_stance_limit_and_counter_stance()
        {
            var blockProfile = new ComputerAiProfile(150, 100, 100, 0, 0, 0, 0, 0, 0, 700);
            var threat = new ComputerAiThreat(0, 1000, 1600, float3.zero, 42L);
            long key = 0;
            ComputerAiDefensePlan plan = ComputerAiDefensePlan.Uncommitted;
            var rng = new Pcg32(99UL, 1UL);
            Pcg32 rngBefore = rng;

            var safeState = new ComputerAiUnitState(100, 100, 0, 100, false, false, true, false, false,
                canCounterStance: true, isInCounterStance: false);
            // Before reaction delay: no action, RNG untouched.
            ComputerAiDefenseAction early = ComputerPlayerAi.EvaluateDefense(in blockProfile, in safeState, in threat,
                1100, 180, 150, 400, ref key, ref plan, ref rng);
            Assert.That(early, Is.EqualTo(ComputerAiDefenseAction.None));
            Assert.That(key, Is.Zero);
            Assert.That(rng, Is.EqualTo(rngBefore));

            // After reaction delay: commits CounterStance and immediately telegraphs it.
            ComputerAiDefenseAction enter = ComputerPlayerAi.EvaluateDefense(in blockProfile, in safeState, in threat,
                1150, 180, 150, 400, ref key, ref plan, ref rng);
            Assert.That(enter, Is.EqualTo(ComputerAiDefenseAction.EnterCounterStance));

            // While already in counter-stance: holds visible guard posture.
            var holdingCounter = new ComputerAiUnitState(100, 100, 0, 100, false, false, true, true, false,
                canCounterStance: false, isInCounterStance: true);
            ComputerAiDefenseAction hold = ComputerPlayerAi.EvaluateDefense(in blockProfile, in holdingCounter, in threat,
                1500, 180, 150, 400, ref key, ref plan, ref rng);
            Assert.That(hold, Is.EqualTo(ComputerAiDefenseAction.HoldBlock));

            // Near stance limit (750 >= 700): refuses to block.
            var highStance = new ComputerAiUnitState(100, 100, 75, 100, false, false, true, false, false,
                canCounterStance: true, isInCounterStance: false);
            long key2 = 0;
            ComputerAiDefensePlan plan2 = ComputerAiDefensePlan.Uncommitted;
            ComputerAiDefenseAction unsafeGuard = ComputerPlayerAi.EvaluateDefense(in blockProfile, in highStance, in threat,
                1200, 180, 150, 400, ref key2, ref plan2, ref rng);
            Assert.That(unsafeGuard, Is.EqualTo(ComputerAiDefenseAction.None));

            // Dodge roll always commits Dodge (never PerfectDodge) and triggers inside i-frame window.
            var dodgeProfile = new ComputerAiProfile(100, 0, 0, 100, 100, 0, 0, 0, 0, 0);
            long key3 = 0;
            ComputerAiDefensePlan plan3 = ComputerAiDefensePlan.Uncommitted;
            Assert.That(ComputerPlayerAi.EvaluateDefense(in dodgeProfile, in safeState, in threat,
                1150, 180, 150, 400, ref key3, ref plan3, ref rng), Is.EqualTo(ComputerAiDefenseAction.None));
            Assert.That(plan3, Is.EqualTo(ComputerAiDefensePlan.Dodge));
            Assert.That(ComputerPlayerAi.EvaluateDefense(in dodgeProfile, in safeState, in threat,
                1300, 180, 150, 400, ref key3, ref plan3, ref rng), Is.EqualTo(ComputerAiDefenseAction.DodgeRoll));
        }

        [Test]
        public void Wild_never_blocks_or_rolls_while_higher_tiers_telegraph_counter_stance_and_reflect()
        {
            var sureBlock = new ComputerAiProfile(50, 100, 100, 0, 0, 0, 0, 0, 0, 1000);
            CombatBalance bal = WithProfiles(_balance.ComputerAi.Wild, sureBlock, sureBlock, sureBlock);

            var encWild = new Encounter(_planet, bal, new FlatSurface(), 7UL);
            EncounterUnit p1 = encWild.AddCreature(EncounterSide.Player,
                Creature("p1", Move("atk1", Element.Fire, 40, 2000, 500)), null, AtMeters(0f), 20);
            EncounterUnit wild = encWild.AddWildT(
                Creature("w1", Move("idle", Element.Fire, 1, 600000, 0, 100)), null, AtMeters(1.5f), 20);
            encWild.Field(p1.Id, AtMeters(0f), false, 0);

            bool wildBlocked = false;
            for (long t = Dt; t <= 1000; t += Dt)
            {
                encWild.Tick(t, Dt, Feet, Free, p1.Id);
                if (HasEvent(encWild, EncounterEventKind.Blocked, -1, wild.Id) || wild.IsBlocking) wildBlocked = true;
            }

            Assert.That(wildBlocked, Is.False);

            var encStory = new Encounter(_planet, bal, new FlatSurface(), 7UL);
            EncounterUnit p2 = encStory.AddCreature(EncounterSide.Player,
                Creature("p2", Move("atk2", Element.Fire, 40, 2000, 500)), null, AtMeters(0f), 20);
            int tid = encStory.RegisterTrainer();
            EncounterUnit storyUnit = encStory.AddTrainerCreature(
                Creature("s1", Move("idle2", Element.Fire, 1, 600000, 0, 100)), null, AtMeters(1.5f), 20, tid, 0);
            encStory.SetUnitAiProfile(storyUnit.Id, ComputerAiTier.StoryPlayer);
            encStory.Field(p2.Id, AtMeters(0f), false, 0);
            Assert.That(encStory.StartTrainerBattle(tid), Is.True);

            bool sawCounterStance = false;
            bool storyPerfectBlocked = false;
            bool storyReflected = false;
            for (long t = Dt; t <= 1000; t += Dt)
            {
                encStory.Tick(t, Dt, Feet, Free, p2.Id);
                if (HasEvent(encStory, EncounterEventKind.CounterStance, storyUnit.Id, storyUnit.Id)) sawCounterStance = true;
                if (HasEvent(encStory, EncounterEventKind.PerfectBlock, p2.Id, storyUnit.Id)) storyPerfectBlocked = true;
                if (HasEvent(encStory, EncounterEventKind.Reflected, storyUnit.Id, p2.Id)) storyReflected = true;
            }

            Assert.That(sawCounterStance, Is.True, "GD-02: AI must telegraph counter-stance before impact");
            Assert.That(storyPerfectBlocked, Is.True);
            Assert.That(storyReflected, Is.True);
        }

        [Test]
        public void Plus_move_and_flail_shatter_ai_counter_stance_into_guard_break()
        {
            var sureCounter = new ComputerAiProfile(50, 100, 100, 0, 0, 0, 0, 0, 0, 1000);
            CombatBalance bal = WithProfiles(_balance.ComputerAi.Wild, sureCounter, sureCounter, sureCounter);

            var enc = new Encounter(_planet, bal, new FlatSurface(), 17UL);
            EncounterUnit p = enc.AddCreature(EncounterSide.Player,
                Creature("p_flail", Move("swing", Element.Fire, 40, 2000, 500)), null, AtMeters(0f), 20);
            var flail = new WeaponProfile(Element.Fire, 0, 1000, 1000, WeaponRange.Melee, WeaponPolarity.Balanced,
                default, WeaponAnimGroup.Sword1H, WeaponTrait.BlockPierce);
            p.Combatant.SetWeapons(new WeaponLoadout(1, flail, default, 0, 0, false));
            int tid = enc.RegisterTrainer();
            EncounterUnit ai = enc.AddTrainerCreature(
                Creature("ai_cs", Move("idle", Element.Fire, 1, 600000, 0, 100), hp: 200), null, AtMeters(1.5f), 20, tid, 0);
            enc.SetUnitAiProfile(ai.Id, ComputerAiTier.StoryPlayer);
            enc.Field(p.Id, AtMeters(0f), false, 0);
            Assert.That(enc.StartTrainerBattle(tid), Is.True);

            bool sawCounterStance = false;
            bool sawGuardBreak = false;
            bool sawReflected = false;
            for (long t = Dt; t <= 1200; t += Dt)
            {
                enc.Tick(t, Dt, Feet, Free, p.Id);
                if (HasEvent(enc, EncounterEventKind.CounterStance, ai.Id, ai.Id)) sawCounterStance = true;
                if (HasEvent(enc, EncounterEventKind.GuardBroken, p.Id, ai.Id)) sawGuardBreak = true;
                if (HasEvent(enc, EncounterEventKind.Reflected, ai.Id, p.Id)) sawReflected = true;
            }

            Assert.That(sawCounterStance, Is.True);
            Assert.That(sawGuardBreak, Is.True, "GD-02: BlockPierce flail must shatter AI counter-stance");
            Assert.That(sawReflected, Is.False, "shattered counter-stance must not reflect");
        }

        [Test]
        public void Ai_dodge_roll_never_triggers_perfect_dodge_or_staggers_player()
        {
            var sureDodge = new ComputerAiProfile(50, 0, 0, 100, 100, 0, 0, 0, 0, 0);
            CombatBalance bal = WithProfiles(_balance.ComputerAi.Wild, sureDodge, sureDodge, sureDodge);

            var enc = new Encounter(_planet, bal, new FlatSurface(), 11UL);
            EncounterUnit p = enc.AddCreature(EncounterSide.Player,
                Creature("p", Move("slam", Element.Fire, 30, 500, 500)), null, AtMeters(0f), 20);
            int tid = enc.RegisterTrainer();
            EncounterUnit ai = enc.AddTrainerCreature(
                Creature("ai", Move("idle", Element.Fire, 1, 600000, 0, 100)), null, AtMeters(1.5f), 20, tid, 0);
            enc.SetUnitAiProfile(ai.Id, ComputerAiTier.GeneralPlayer);
            enc.Field(p.Id, AtMeters(0f), false, 0);
            Assert.That(enc.StartTrainerBattle(tid), Is.True);

            bool sawPerfectDodge = false;
            bool playerStaggered = false;
            long firstRollAt = long.MinValue;
            long secondRollAt = long.MinValue;
            for (long t = Dt; t <= 2500; t += Dt)
            {
                enc.Tick(t, Dt, Feet, Free, p.Id);
                if (ai.RollStartedAtMs > 0 && firstRollAt < 0) firstRollAt = ai.RollStartedAtMs;
                else if (ai.RollStartedAtMs > firstRollAt && secondRollAt < 0) secondRollAt = ai.RollStartedAtMs;

                if (HasEvent(enc, EncounterEventKind.PerfectDodge, p.Id, ai.Id)) sawPerfectDodge = true;
                if (HasEvent(enc, EncounterEventKind.Staggered, ai.Id, p.Id)) playerStaggered = true;
            }

            Assert.That(sawPerfectDodge, Is.False, "GD-02: AI dodge rolls never trigger PerfectDodge");
            Assert.That(playerStaggered, Is.False, "GD-02: AI dodge rolls never stagger the player");
            Assert.That(firstRollAt, Is.GreaterThan(0));
            if (secondRollAt > 0)
            {
                Assert.That(secondRollAt - firstRollAt, Is.GreaterThanOrEqualTo(bal.CreatureRoll.CooldownMs));
            }
        }

        [Test]
        public void Ai_guard_breaks_when_stance_fills()
        {
            var holdBlock = new ComputerAiProfile(50, 100, 0, 0, 0, 0, 0, 0, 0, 1000);
            CombatBalance bal = WithProfiles(_balance.ComputerAi.Wild, holdBlock, holdBlock, holdBlock);

            var enc = new Encounter(_planet, bal, new FlatSurface(), 13UL);
            EncounterUnit p = enc.AddCreature(EncounterSide.Player,
                Creature("p", Move("heavy", Element.Fire, 300, 500, 400)), null, AtMeters(0f), 30);
            int tid = enc.RegisterTrainer();
            EncounterUnit ai = enc.AddTrainerCreature(
                Creature("ai", Move("idle", Element.Fire, 1, 600000, 0, 100), hp: 50), null, AtMeters(1.5f), 5, tid, 0);
            enc.SetUnitAiProfile(ai.Id, ComputerAiTier.GeneralPlayer);
            enc.Field(p.Id, AtMeters(0f), false, 0);
            Assert.That(enc.StartTrainerBattle(tid), Is.True);

            bool guardBroken = false;
            for (long t = Dt; t <= 3000; t += Dt)
            {
                enc.Tick(t, Dt, Feet, Free, p.Id);
                if (HasEvent(enc, EncounterEventKind.GuardBroken, p.Id, ai.Id))
                {
                    guardBroken = true;
                    break;
                }
            }

            Assert.That(guardBroken, Is.True);
        }

        [Test]
        public void Story_and_boss_pick_super_effective_move_while_wild_picks_raw_power()
        {
            MoveDef fire60 = Move("fire60", Element.Fire, 60, 2000, 0, 4000);
            MoveDef water40 = Move("water40", Element.Water, 40, 2000, 0, 4000);
            // Target resists Fire (150 -> 0.5x = 30) and is weak to Water (50 -> 2x = 80).
            int[] targetResist = ResistWith(Element.Fire, 150);
            targetResist[(int)Element.Water] = 50;

            var wildEnc = new Encounter(_planet, _balance, new FlatSurface(), 21UL);
            EncounterUnit p1 = wildEnc.AddCreature(EncounterSide.Player,
                Creature("p1", Move("idle", Element.Wood, 1, 600000, 0, 100), targetResist), null, AtMeters(0f), 20);
            EncounterUnit w = wildEnc.AddWildT(Creature("w", fire60), water40, AtMeters(1.5f), 20);
            wildEnc.Field(p1.Id, AtMeters(0f), false, 0);

            int wildSlot = -1;
            for (long t = Dt; t <= 300; t += Dt)
            {
                wildEnc.Tick(t, Dt, Feet, Free, p1.Id);
                foreach (EncounterEvent ev in wildEnc.Events)
                {
                    if (ev.Kind == EncounterEventKind.Cast && ev.SourceId == w.Id)
                    {
                        wildSlot = ev.Slot;
                        break;
                    }
                }

                if (wildSlot >= 0) break;
            }

            Assert.That(wildSlot, Is.EqualTo(0), "Wild ignores elemental resist and picks raw power 60");

            var storyEnc = new Encounter(_planet, _balance, new FlatSurface(), 21UL);
            EncounterUnit p2 = storyEnc.AddCreature(EncounterSide.Player,
                Creature("p2", Move("idle2", Element.Wood, 1, 600000, 0, 100), targetResist), null, AtMeters(0f), 20);
            int tid = storyEnc.RegisterTrainer();
            EncounterUnit s = storyEnc.AddTrainerCreature(Creature("s", fire60), water40, AtMeters(1.5f), 20, tid, 0);
            storyEnc.SetUnitAiProfile(s.Id, ComputerAiTier.StoryPlayer);
            storyEnc.Field(p2.Id, AtMeters(0f), false, 0);
            Assert.That(storyEnc.StartTrainerBattle(tid), Is.True);

            int storySlot = -1;
            for (long t = Dt; t <= 300; t += Dt)
            {
                storyEnc.Tick(t, Dt, Feet, Free, p2.Id);
                foreach (EncounterEvent ev in storyEnc.Events)
                {
                    if (ev.Kind == EncounterEventKind.Cast && ev.SourceId == s.Id)
                    {
                        storySlot = ev.Slot;
                        break;
                    }
                }

                if (storySlot >= 0) break;
            }

            Assert.That(storySlot, Is.EqualTo(1), "StoryPlayer evaluates weakness and picks Water 40 (effective 80)");
        }

        [Test]
        public void Story_and_boss_prioritize_low_hp_target_over_slightly_closer_healthy_target()
        {
            var enc = new Encounter(_planet, _balance, new FlatSurface(), 31UL);
            EncounterUnit healthyNear = enc.AddCreature(EncounterSide.Player,
                Creature("near", Move("idle1", Element.Wood, 1, 600000, 0, 100), hp: 200), null, AtMeters(0f), 20);
            EncounterUnit hurtFar = enc.AddCreature(EncounterSide.Player,
                Creature("hurt", Move("idle2", Element.Wood, 1, 600000, 0, 100), hp: 200), null, AtMeters(0.5f), 20);
            int tid = enc.RegisterTrainer();
            EncounterUnit boss = enc.AddTrainerCreature(
                Creature("b", Move("hit", Element.Fire, 30, 1000, 0, 4000)), null, AtMeters(3.0f), 20, tid, 0);
            enc.SetUnitAiProfile(boss.Id, ComputerAiTier.BossMythic);

            enc.Field(healthyNear.Id, AtMeters(3.0f - 1.5f), false, 0);
            enc.Field(hurtFar.Id, AtMeters(3.0f - 2.0f), false, 0);
            hurtFar.Combatant.StartInjured(200);
            Assert.That(enc.StartTrainerBattle(tid), Is.True);

            enc.Tick(Dt, Dt, Feet, Free, healthyNear.Id);
            Assert.That(boss.TargetId, Is.EqualTo(hurtFar.Id));
        }

        [Test]
        public void Master_switches_moveset_for_elemental_advantage_after_lockout()
        {
            MoveDef fire50 = Move("fire50", Element.Fire, 50, 2000, 0, 4000);
            MoveDef water50 = Move("water50", Element.Water, 50, 2000, 0, 4000);
            // Target resists Fire (175) and is weak to Water (25).
            int[] resist = ResistWith(Element.Fire, 175);
            resist[(int)Element.Water] = 25;

            var enc = new Encounter(_planet, _balance, new FlatSurface(), 41UL);
            EncounterUnit player = enc.AddCreature(EncounterSide.Player,
                Creature("p", Move("idle", Element.Wood, 1, 600000, 0, 100), resist), null, AtMeters(0f), 20);
            int tid = enc.RegisterTrainer();
            EncounterUnit master = enc.AddTrainerMaster(tid, Creature("m", fire50), AtMeters(1.5f), 20);
            EncounterUnit fireFollower = enc.AddTrainerCreature(Creature("f_fire", fire50), null, AtMeters(1.5f), 20, tid, 0);
            EncounterUnit waterFollower = enc.AddTrainerCreature(Creature("f_water", water50), null, AtMeters(1.5f), 20, tid, 1);
            enc.SetTrainerAiProfile(tid, ComputerAiTier.StoryPlayer);

            enc.Field(player.Id, AtMeters(0f), false, 0);
            Assert.That(enc.StartTrainerBattle(tid), Is.True);

            // Initially forced to first follower (fireFollower), then switches to waterFollower once TargetId is set.
            bool switchedToWater = false;
            for (long t = Dt; t <= 2500; t += Dt)
            {
                enc.Tick(t, Dt, Feet, Free, player.Id);
                if (HasEvent(enc, EncounterEventKind.MoveSetSwitched, master.Id, waterFollower.Id))
                {
                    switchedToWater = true;
                    break;
                }
            }

            Assert.That(fireFollower.IsActive, Is.True);
            Assert.That(switchedToWater, Is.True);
        }

        [Test]
        public void Story_and_boss_trigger_overload_autonomously_while_tutorial_and_wild_do_not()
        {
            CreatureDef AdultWithOverload(string id)
            {
                MoveDef m = Move(id + "_m", Element.Fire, 30, 1000, 0, 4000);
                CreatureDef baseDef = Creature(id, m, null, CreatureStage.Adult, hp: 200);
                CreatureDef ovDef = Creature(id + "_ov", m, null, CreatureStage.Overload, hp: 260);
                baseDef.SetOverloadLinks(null, ovDef);
                ovDef.SetOverloadLinks(baseDef, null);
                return baseDef;
            }

            // StoryPlayer triggers Overload when below 50% HP.
            var storyEnc = new Encounter(_planet, _balance, new FlatSurface(), 51UL);
            EncounterUnit p1 = storyEnc.AddCreature(EncounterSide.Player,
                Creature("p1", Move("idle1", Element.Wood, 1, 600000, 0, 100)), null, AtMeters(0f), 20);
            int tid1 = storyEnc.RegisterTrainer();
            EncounterUnit storyUnit = storyEnc.AddTrainerCreature(AdultWithOverload("story"), null, AtMeters(1.5f), 20, tid1, 0);
            storyEnc.SetUnitAiProfile(storyUnit.Id, ComputerAiTier.StoryPlayer);
            storyUnit.Combatant.StartInjured(400);
            storyEnc.Field(p1.Id, AtMeters(0f), false, 0);
            Assert.That(storyEnc.StartTrainerBattle(tid1), Is.True);
            storyEnc.Tick(Dt, Dt, Feet, Free, p1.Id);
            Assert.That(storyUnit.Combatant.IsOverloaded, Is.True);

            // Tutorial personality does not trigger Overload even at 40% HP.
            var tutEnc = new Encounter(_planet, _balance, new FlatSurface(), 51UL);
            EncounterUnit p2 = tutEnc.AddCreature(EncounterSide.Player,
                Creature("p2", Move("idle2", Element.Wood, 1, 600000, 0, 100)), null, AtMeters(0f), 20);
            int tid2 = tutEnc.RegisterTrainer();
            EncounterUnit tutUnit = tutEnc.AddTrainerCreature(AdultWithOverload("tut"), null, AtMeters(1.5f), 20, tid2, 0);
            tutEnc.SetUnitAiProfile(tutUnit.Id, ComputerAiTier.StoryPlayer, ComputerAiPersonality.Tutorial);
            tutUnit.Combatant.StartInjured(400);
            tutEnc.Field(p2.Id, AtMeters(0f), false, 0);
            Assert.That(tutEnc.StartTrainerBattle(tid2), Is.True);
            tutEnc.Tick(Dt, Dt, Feet, Free, p2.Id);
            Assert.That(tutUnit.Combatant.IsOverloaded, Is.False);

            // Wild does not trigger Overload.
            var wildEnc = new Encounter(_planet, _balance, new FlatSurface(), 51UL);
            EncounterUnit p3 = wildEnc.AddCreature(EncounterSide.Player,
                Creature("p3", Move("idle3", Element.Wood, 1, 600000, 0, 100)), null, AtMeters(0f), 20);
            EncounterUnit wildUnit = wildEnc.AddWildT(AdultWithOverload("wild"), null, AtMeters(1.5f), 20);
            wildUnit.Combatant.StartInjured(400);
            wildEnc.Field(p3.Id, AtMeters(0f), false, 0);
            wildEnc.Tick(Dt, Dt, Feet, Free, p3.Id);
            Assert.That(wildUnit.Combatant.IsOverloaded, Is.False);
        }

        [Test]
        public void Boss_defaults_to_BossMythic_and_mythic_species_gets_Mythic_personality()
        {
            var enc = new Encounter(_planet, _balance, new FlatSurface(), 61UL);
            CreatureDef regularBoss = Creature("reg_boss", Move("m1", Element.Fire, 30, 1000, 0));
            CreatureDef mythicBoss = Creature("myth_boss", Move("m2", Element.Fire, 30, 1000, 0), mythic: true);

            EncounterUnit b1 = enc.AddBossT(regularBoss, null, AtMeters(0f), 20);
            EncounterUnit b2 = enc.AddBossT(mythicBoss, null, AtMeters(10f), 20);

            Assert.That(b1.AiTier, Is.EqualTo(ComputerAiTier.BossMythic));
            Assert.That(b1.AiPersonality, Is.EqualTo(ComputerAiPersonality.Standard));
            Assert.That(b2.AiTier, Is.EqualTo(ComputerAiTier.BossMythic));
            Assert.That(b2.AiPersonality, Is.EqualTo(ComputerAiPersonality.Mythic));
        }

        [Test]
        public void Identical_seeds_produce_identical_computer_ai_outcomes()
        {
            (int pHp, int aiHp, int blockedCount) RunOnce(ulong seed)
            {
                var enc = new Encounter(_planet, _balance, new FlatSurface(), seed);
                EncounterUnit p = enc.AddCreature(EncounterSide.Player,
                    Creature("p", Move("p_atk", Element.Fire, 35, 1000, 400)), null, AtMeters(0f), 20);
                int tid = enc.RegisterTrainer();
                EncounterUnit ai = enc.AddTrainerCreature(
                    Creature("ai", Move("ai_atk", Element.Water, 35, 1000, 400)), null, AtMeters(1.5f), 20, tid, 0);
                enc.SetUnitAiProfile(ai.Id, ComputerAiTier.StoryPlayer);
                enc.Field(p.Id, AtMeters(0f), false, 0);
                Assert.That(enc.StartTrainerBattle(tid), Is.True);

                int blocks = 0;
                for (long t = Dt; t <= 4000; t += Dt)
                {
                    enc.Tick(t, Dt, Feet, Free, p.Id);
                    foreach (EncounterEvent ev in enc.Events)
                    {
                        if (ev.Kind == EncounterEventKind.Blocked) blocks++;
                    }
                }

                return (p.Combatant.Hp, ai.Combatant.Hp, blocks);
            }

            Assert.That(RunOnce(777UL), Is.EqualTo(RunOnce(777UL)));
        }
    }
}
