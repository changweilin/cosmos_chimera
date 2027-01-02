using System;
using System.Collections.Generic;
using System.IO;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Codex;
using Cosmimera.Core.Contracts;
using Cosmimera.Creatures;
using Cosmimera.Crafting;
using Cosmimera.Food;
using Cosmimera.GameData;
using Cosmimera.Save;
using Cosmimera.WorldGen;
using NUnit.Framework;
using UnityEngine;

namespace Cosmimera.Bootstrap.Tests
{
    // SOL P2-05 W-01/W-02: a lobby change reaches memory only after it reached disk; a failed bank is retryable.
    public sealed class LobbyTransactionsTests
    {
        private static readonly Progression P = Progression.FromJson(File.ReadAllText(
            Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), "Data", "balance.json")));

        private static readonly MaterialKey Light1 = new MaterialKey(Element.Light, 1);

        private static EvolutionRequirement Req() =>
            new EvolutionRequirement(20, new List<MaterialStack> { new MaterialStack(Light1, 3) }, "a_1");

        private string _dir;
        private string _path;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "cosmimera-lobbytx-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _path = Path.Combine(_dir, "lobby.json");
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        private static LobbySave Ready(int lightQty = 3)
        {
            var s = new LobbySave();
            s.ChooseStarter("line", "a", P.XpThreshold(20));
            s.AddMaterials(new[] { new MaterialStack(Light1, lightQty) });
            return s;
        }

        private LobbySave Reload() => LobbySave.Load(_path, P, _ => CreatureStage.Juvenile);

        [Test]
        public void Crafting_settlement_replaces_departure_stock_and_failed_write_is_retryable()
        {
            LobbySave live = Ready();
            live.CraftStock.TryExchange(Array.Empty<CraftStack>(), new[] { new CraftStack("raw_hemp", 8) });
            live.Equipment.Restore(new[] { new EquippedItem(0, "upper", "retired_guard") });
            live.Write(_path);
            RunOutcome outcome = Outcome(live.Get(1).Exp);
            outcome.CraftStock = new[] { new CraftStack("raw_hemp", 2), new CraftStack("craft_linen", 3) };
            using (LockSave())
            {
                Assert.That(LobbyTransactions.Settle(live, live.Party, outcome, P, _path, out LobbySave unchanged, out _, out _),
                    Is.EqualTo(CommitStatus.WriteFailed));
                Assert.That(unchanged, Is.SameAs(live));
                Assert.That(live.CraftStock.Count("raw_hemp"), Is.EqualTo(8));
                Assert.That(Reload().CraftStock.Count("raw_hemp"), Is.EqualTo(8));
            }
            Assert.That(LobbyTransactions.Settle(live, live.Party, outcome, P, _path, out LobbySave next, out _, out _),
                Is.EqualTo(CommitStatus.Committed));
            Assert.That(next.CraftStock.Count("raw_hemp"), Is.EqualTo(2), "final stock replaces departure items rather than adding them twice");
            Assert.That(next.CraftStock.Count("craft_linen"), Is.EqualTo(3));
            Assert.That(next.Equipment.Snapshot()[0].Item, Is.EqualTo("retired_guard"));
            Assert.That(Reload().ToJson(), Is.EqualTo(next.ToJson()));
        }

        [Test]
        public void Food_pantry_and_bento_settle_atomically_and_persist_on_abandon()
        {
            LobbySave live = Ready();
            live.ReplaceFoodPantry(new[] { new FoodStack("ing_boar_flank", 2) });
            live.TryAddToBentoBox("food_charred_boar_skewer", 2);
            live.Write(_path);

            RunOutcome outcome = Outcome(live.Get(1).Exp);
            outcome.Abandoned = true;
            outcome.FoodPantry = new[] { new FoodStack("ing_boar_flank", 5), new FoodStack("ing_wild_berry", 3) };
            outcome.BentoBox = new[] { new FoodStack("food_charred_boar_skewer", 4), new FoodStack("food_aged_beast_ragout", 2) };

            using (LockSave())
            {
                Assert.That(LobbyTransactions.Settle(live, live.Party, outcome, P, _path, out LobbySave unchanged, out _, out _),
                    Is.EqualTo(CommitStatus.WriteFailed));
                Assert.That(unchanged, Is.SameAs(live));
                Assert.That(live.FoodPantryCount("ing_boar_flank"), Is.EqualTo(2));
                Assert.That(live.BentoBoxTotalCount(), Is.EqualTo(2));
            }

            Assert.That(LobbyTransactions.Settle(live, live.Party, outcome, P, _path, out LobbySave next, out _, out _),
                Is.EqualTo(CommitStatus.Committed));
            Assert.That(next.FoodPantryCount("ing_boar_flank"), Is.EqualTo(5));
            Assert.That(next.FoodPantryCount("ing_wild_berry"), Is.EqualTo(3));
            Assert.That(next.BentoBoxTotalCount(), Is.EqualTo(6));
            Assert.That(Reload().ToJson(), Is.EqualTo(next.ToJson()));

            outcome.BentoBox = new[] { new FoodStack("food_charred_boar_skewer", 7) };
            Assert.Throws<ContractException>(() => LobbyTransactions.Settle(next, next.Party, outcome, P, _path,
                out _, out _, out _));
        }

        [Test]
        public void Sub_partner_xp_is_banked_atomically_with_the_run()
        {
            LobbySave live = Ready();
            live.Add("sub", VesselKind.GlassBead, 0);
            live.SetParty(new[] { 1 });
            live.SetPartners(new[] { new PartnerPair(1, 2) });
            live.Write(_path);
            var outcome = new RunOutcome();
            outcome.PartyExp.Add(live.Get(1).Exp);
            outcome.PartnerExp.Add(2, 123);
            using (LockSave())
            {
                Assert.That(LobbyTransactions.Settle(live, live.Party, outcome, P, _path,
                    out LobbySave unchanged, out _, out _), Is.EqualTo(CommitStatus.WriteFailed));
                Assert.That(unchanged, Is.SameAs(live));
                Assert.That(live.Get(2).Exp, Is.Zero);
            }
            Assert.That(LobbyTransactions.Settle(live, live.Party, outcome, P, _path,
                out LobbySave next, out _, out _), Is.EqualTo(CommitStatus.Committed));
            Assert.That(next.Get(2).Exp, Is.EqualTo(123));
            Assert.That(Reload().Get(2).Exp, Is.EqualTo(123));
            Assert.That(live.Get(2).Exp, Is.Zero);
            outcome.PartnerExp[2] = -1;
            Assert.Throws<ContractException>(() => LobbyTransactions.Settle(live, live.Party, outcome, P, _path,
                out _, out _, out _));
        }

        // A directory squatting on the .tmp path makes LobbySave.Write throw before the final file is touched, on every OS
        // and even as root (CI runs Linux containers as root). The earlier FileShare lock only failed File.Replace on
        // Windows: Linux lets a file be replaced while it is open, so CI saw Committed.
        private IDisposable LockSave()
        {
            string tmp = _path + ".tmp";
            Directory.CreateDirectory(tmp);
            return new Blocker(tmp);
        }

        private sealed class Blocker : IDisposable
        {
            private readonly string _tmp;

            public Blocker(string tmp) => _tmp = tmp;

            public void Dispose()
            {
                if (Directory.Exists(_tmp)) Directory.Delete(_tmp, true);
            }
        }

        [Test]
        public void Evolve_commits_to_disk_then_memory()
        {
            LobbySave live = Ready();
            live.Write(_path);
            CommitStatus st = LobbyTransactions.Evolve(live, 1, Req(), P, _path, out LobbySave next, out EvolutionResult r,
                out Exception error);
            Assert.That(st, Is.EqualTo(CommitStatus.Committed));
            Assert.IsNull(error);
            Assert.IsTrue(r.Succeeded);
            Assert.That(next.Get(1).SpeciesId, Is.EqualTo("a_1"));
            Assert.That(next.Materials.Count(Light1), Is.EqualTo(0));
            Assert.That(live.Get(1).SpeciesId, Is.EqualTo("a"), "the live save is never mutated");
            Assert.That(live.Materials.Count(Light1), Is.EqualTo(3));
            Assert.That(Reload().ToJson(), Is.EqualTo(next.ToJson()));
        }

        [Test]
        public void Evolve_refusal_writes_nothing()
        {
            LobbySave live = Ready(lightQty: 2);
            CommitStatus st = LobbyTransactions.Evolve(live, 1, Req(), P, _path, out LobbySave next, out EvolutionResult r, out _);
            Assert.That(st, Is.EqualTo(CommitStatus.Refused));
            Assert.That(next, Is.SameAs(live));
            Assert.That(r.Check.Shortfalls.Count, Is.EqualTo(1));
            Assert.That(live.Materials.Count(Light1), Is.EqualTo(2));
            Assert.IsFalse(File.Exists(_path));
        }

        [Test]
        public void Evolve_write_failure_keeps_memory_and_disk_unchanged()
        {
            LobbySave live = Ready();
            live.Write(_path);
            string before = File.ReadAllText(_path);
            CommitStatus st;
            LobbySave next;
            Exception error;
            using (LockSave())
            {
                st = LobbyTransactions.Evolve(live, 1, Req(), P, _path, out next, out _, out error);
            }

            Assert.That(st, Is.EqualTo(CommitStatus.WriteFailed));
            Assert.That(error, Is.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
            Assert.That(next, Is.SameAs(live));
            Assert.That(live.Get(1).SpeciesId, Is.EqualTo("a"));
            Assert.That(live.Materials.Count(Light1), Is.EqualTo(3), "materials are not consumed by an unsaved evolution");
            Assert.That(File.ReadAllText(_path), Is.EqualTo(before));
        }

        private static RunOutcome Outcome(int partyExp, params MaterialStack[] materials)
        {
            var o = new RunOutcome();
            o.PartyExp.Add(partyExp);
            o.Captured.Add(("b", VesselKind.GlassBead, 50, null, Habit.Tolerant, null, null, null));
            o.Materials.AddRange(materials);
            return o;
        }

        [Test]
        public void Settle_banks_xp_captures_and_materials()
        {
            LobbySave live = Ready();
            CommitStatus st = LobbyTransactions.Settle(live, new[] { 1 }, Outcome(P.XpThreshold(21), new MaterialStack(Light1, 2)),
                P, _path, out LobbySave next, out _, out Exception error);
            Assert.That(st, Is.EqualTo(CommitStatus.Committed));
            Assert.IsNull(error);
            Assert.That(next.Get(1).Exp, Is.EqualTo(P.XpThreshold(21)));
            Assert.That(next.Get(2).SpeciesId, Is.EqualTo("b"));
            Assert.That(next.Get(2).Exp, Is.EqualTo(50), "a capture keeps its own XP, not the run's reward");
            Assert.That(next.Materials.Count(Light1), Is.EqualTo(5));
            Assert.That(live.Owned.Count, Is.EqualTo(1), "the live save is never mutated");
            Assert.That(Reload().ToJson(), Is.EqualTo(next.ToJson()));
        }

        // REQ: level-progression.md#玩家等級 (D0-B2): the run's cumulative player XP is banked with the creatures'.
        [Test]
        public void Settle_banks_player_exp()
        {
            LobbySave live = Ready();
            live.SetPlayerExp(100, P);
            RunOutcome outcome = Outcome(P.XpThreshold(21));
            outcome.PlayerExp = 700;
            CommitStatus st = LobbyTransactions.Settle(live, new[] { 1 }, outcome, P, _path, out LobbySave next, out _, out _);
            Assert.That(st, Is.EqualTo(CommitStatus.Committed));
            Assert.That(next.PlayerExp, Is.EqualTo(700));
            Assert.That(live.PlayerExp, Is.EqualTo(100), "the live save is never mutated");
            Assert.That(Reload().PlayerExp, Is.EqualTo(700));

            outcome.PlayerExp = 99;
            Assert.Throws<ContractException>(() =>
                LobbyTransactions.Settle(live, new[] { 1 }, outcome, P, _path, out _, out _, out _), "a run never lowers player XP");

            outcome.PlayerExp = P.PlayerMaxExp + 1;
            Assert.Throws<ContractException>(() =>
                LobbyTransactions.Settle(live, new[] { 1 }, outcome, P, _path, out _, out _, out _), "above the player cap");
            Assert.Throws<ContractException>(() =>
                LobbyTransactions.Settle(live, new[] { 1 }, Outcome(P.XpThreshold(21)), null, _path, out _, out _, out _));
        }

        [Test]
        public void Settle_write_failure_is_retryable_without_double_banking()
        {
            LobbySave live = Ready();
            live.Write(_path);
            RunOutcome outcome = Outcome(P.XpThreshold(21), new MaterialStack(Light1, 2));
            CommitStatus st;
            LobbySave next;
            using (LockSave())
            {
                st = LobbyTransactions.Settle(live, new[] { 1 }, outcome, P, _path, out next, out _, out _);
            }

            Assert.That(st, Is.EqualTo(CommitStatus.WriteFailed));
            Assert.That(next, Is.SameAs(live));
            Assert.That(live.Owned.Count, Is.EqualTo(1));
            Assert.That(Reload().Materials.Count(Light1), Is.EqualTo(3));

            st = LobbyTransactions.Settle(live, new[] { 1 }, outcome, P, _path, out next, out _, out _);
            Assert.That(st, Is.EqualTo(CommitStatus.Committed));
            Assert.That(next.Owned.Count, Is.EqualTo(2), "one capture, not two");
            Assert.That(next.Materials.Count(Light1), Is.EqualTo(5), "materials banked once");
        }

        [Test]
        public void Settle_stock_full_names_the_key_and_changes_nothing()
        {
            LobbySave live = Ready(lightQty: int.MaxValue);
            live.Write(_path);
            string before = File.ReadAllText(_path);
            CommitStatus st = LobbyTransactions.Settle(live, new[] { 1 },
                Outcome(P.XpThreshold(21), new MaterialStack(new MaterialKey(Element.Fire, 1), 1), new MaterialStack(Light1, 1)),
                P, _path, out LobbySave next, out MaterialKey overflow, out _);
            Assert.That(st, Is.EqualTo(CommitStatus.StockFull));
            Assert.That(overflow, Is.EqualTo(Light1));
            Assert.That(next, Is.SameAs(live));
            Assert.That(live.Get(1).Exp, Is.EqualTo(P.XpThreshold(20)), "no XP applied either");
            Assert.That(live.Owned.Count, Is.EqualTo(1));
            Assert.That(File.ReadAllText(_path), Is.EqualTo(before));
        }

        [Test]
        public void Preconditions()
        {
            LobbySave live = Ready();
            Assert.Throws<ContractException>(() => LobbyTransactions.TryWrite(null, _path, out _));
            Assert.Throws<ContractException>(() => LobbyTransactions.TryWrite(live, "", out _));
            Assert.Throws<ContractException>(() =>
                LobbyTransactions.Evolve(null, 1, Req(), P, _path, out _, out _, out _));
            Assert.Throws<ContractException>(() =>
                LobbyTransactions.Settle(live, new[] { 1 }, new RunOutcome(), P, _path, out _, out _, out _), "PartyExp count");
            Assert.Throws<ContractException>(() =>
                LobbyTransactions.Settle(live, null, Outcome(0), P, _path, out _, out _, out _));
            // R2-04: a data refusal (Refused / StockFull) must not mask a caller bug.
            Assert.Throws<ContractException>(() =>
                LobbyTransactions.Evolve(Ready(lightQty: 1), 1, Req(), P, "", out _, out _, out _), "refused with empty path");
            LobbySave full = Ready(lightQty: int.MaxValue);
            Assert.Throws<ContractException>(() => LobbyTransactions.Settle(full, new[] { 99 },
                Outcome(0, new MaterialStack(Light1, 1)), P, _path, out _, out _, out _), "stock full with unowned party id");
            Assert.Throws<ContractException>(() => LobbyTransactions.Settle(full, new[] { 1 },
                Outcome(0, new MaterialStack(Light1, 1)), P, "", out _, out _, out _), "stock full with empty path");
        }

        [Test]
        public void Settle_preserves_ecology_Evolve_redraws_and_MigrateEcology_runs_once()
        {
            NicheDef MakeNiche(string id, string habitat, Habit habit, DielActivity diel)
            {
                var n = ScriptableObject.CreateInstance<NicheDef>();
                JsonUtility.FromJsonOverwrite("{\"id\":\"" + id + "\",\"nameZh\":\"" + id + "\",\"habitatKinds\":[\"" +
                    habitat + "\"],\"habits\":[{\"habit\":" + (int)habit + ",\"weight\":1}],\"diels\":[{\"activity\":" + (int)diel + ",\"weight\":1}],\"mode\":0,\"radiusMm\":8000," +
                    "\"speedPermille\":{\"mean\":300,\"individualSd\":0,\"actionSd\":0,\"min\":100,\"max\":500}," +
                    "\"moveMs\":{\"mean\":2000,\"individualSd\":0,\"actionSd\":0,\"min\":500,\"max\":5000}," +
                    "\"pauseMs\":{\"mean\":2000,\"individualSd\":0,\"actionSd\":0,\"min\":500,\"max\":5000}}", n);
                return n;
            }

            CreatureDef MakeForm(string id, int stage, NicheDef niche)
            {
                var c = ScriptableObject.CreateInstance<CreatureDef>();
                JsonUtility.FromJsonOverwrite("{\"id\":\"" + id + "\",\"lineId\":\"line\",\"stage\":" + stage +
                    ",\"mastery\":[{\"element\":7,\"value\":15}]}", c);
                using (var so = new UnityEditor.SerializedObject(c))
                {
                    UnityEditor.SerializedProperty niches = so.FindProperty("niches");
                    niches.arraySize = 1;
                    UnityEditor.SerializedProperty entry = niches.GetArrayElementAtIndex(0);
                    entry.FindPropertyRelative("niche").objectReferenceValue = niche;
                    entry.FindPropertyRelative("weight").intValue = 1;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
                return c;
            }

            NicheDef nicheA = MakeNiche("niche_a", "forest", Habit.Vigilant, DielActivity.Cathemeral);
            NicheDef nicheB = MakeNiche("niche_b", "volcano", Habit.Aggressive, DielActivity.Nocturnal);
            CreatureDef defA = MakeForm("a", 0, nicheA);
            CreatureDef defB = MakeForm("a_1", 1, nicheB);

            try
            {
                LobbySave live = Ready();
                Assert.That(live.Get(1).HasEcology, Is.False);

                // Legacy migration draws once and writes to disk; second call is a no-op.
                Assert.That(LobbyTransactions.MigrateEcology(live, id => id == "a" ? defA : null, _path,
                    out LobbySave migrated, out _), Is.EqualTo(CommitStatus.Committed));
                Assert.That(migrated.Get(1).NicheId, Is.EqualTo("niche_a"));
                Assert.That(migrated.Get(1).Habit, Is.EqualTo(Habit.Vigilant));
                Assert.That(migrated.Get(1).Diel, Is.EqualTo(DielActivity.Cathemeral));
                string written = File.ReadAllText(_path);
                Assert.That(LobbyTransactions.MigrateEcology(migrated, id => id == "a" ? defA : null, _path,
                    out LobbySave noop, out _), Is.EqualTo(CommitStatus.Committed));
                Assert.That(noop, Is.SameAs(migrated));
                Assert.That(File.ReadAllText(_path), Is.EqualTo(written));

                // Capture keeps its drawn niche, habit and diel through settlement.
                RunOutcome outcome = Outcome(migrated.Get(1).Exp);
                outcome.Captured.Add(("a", VesselKind.MagicCube, 0, "niche_b", Habit.Aggressive, DielActivity.Nocturnal, null, null));
                Assert.That(LobbyTransactions.Settle(migrated, new[] { 1 }, outcome, P, _path, out LobbySave settled,
                    out _, out _), Is.EqualTo(CommitStatus.Committed));
                Assert.That(settled.Get(3).NicheId, Is.EqualTo("niche_b"));
                Assert.That(settled.Get(3).Habit, Is.EqualTo(Habit.Aggressive));
                Assert.That(settled.Get(3).Diel, Is.EqualTo(DielActivity.Nocturnal));

                // Evolution redraws niche and habit from the evolved form without habitat filtering.
                Assert.That(LobbyTransactions.Evolve(settled, 1, Req(), P, _path, out LobbySave evolved,
                    out EvolutionResult evoResult, out _, defB), Is.EqualTo(CommitStatus.Committed));
                Assert.That(evoResult.Succeeded, Is.True);
                Assert.That(evolved.Get(1).NicheId, Is.EqualTo("niche_b"));
                Assert.That(evolved.Get(1).Habit, Is.EqualTo(Habit.Aggressive));
                Assert.That(evolved.Get(1).Diel, Is.EqualTo(DielActivity.Nocturnal), "evolution redraws the diel too");

                // Formats 11-18 kept niche and habit but no diel: the migration draws only the diel, from the kept niche.
                LobbySave legacy = Ready();
                legacy.SetEcology(1, "niche_a", Habit.Territorial);
                Assert.That(legacy.Get(1).Diel, Is.Null);
                Assert.That(LobbyTransactions.MigrateEcology(legacy, id => id == "a" ? defA : null, _path,
                    out LobbySave dielOnly, out _), Is.EqualTo(CommitStatus.Committed));
                Assert.That((dielOnly.Get(1).NicheId, dielOnly.Get(1).Habit, dielOnly.Get(1).Diel),
                    Is.EqualTo(("niche_a", Habit.Territorial, (DielActivity?)DielActivity.Cathemeral)));

                // A kept niche the form no longer offers has nothing to draw from: nothing is rewritten.
                LobbySave drifted = Ready();
                drifted.SetEcology(1, "niche_retired", Habit.Territorial);
                drifted.SetLook(1, IndividualLook.Neutral);
                Assert.That(LobbyTransactions.MigrateEcology(drifted, id => id == "a" ? defA : null, _path,
                    out LobbySave untouched, out _), Is.EqualTo(CommitStatus.Committed));
                Assert.That(untouched, Is.SameAs(drifted));
                Assert.That(untouched.Get(1).Diel, Is.Null);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(nicheA);
                UnityEngine.Object.DestroyImmediate(nicheB);
                UnityEngine.Object.DestroyImmediate(defA);
                UnityEngine.Object.DestroyImmediate(defB);
            }
        }

        // REQ: planet-world.md#自然生物, creature-ecology.md — legacy individuals get a look once, by stable instance id;
        // a capture keeps its scars (healed: no HP is stored) through settlement and evolution.
        [Test]
        public void MigrateEcology_draws_a_missing_look_once_by_instance_id_and_captures_keep_their_scars()
        {
            LobbySave live = Ready();
            Assert.That(live.Get(1).Look, Is.Null);
            Assert.That(LobbyTransactions.MigrateEcology(live, id => null, _path, out LobbySave migrated, out _),
                Is.EqualTo(CommitStatus.Committed));
            IndividualLook drawn = migrated.Get(1).Look.Value;
            Assert.That(drawn, Is.EqualTo(WildIndividual.DrawLook(WildIndividual.KeyFor(0x4D494752UL, 1UL), false)),
                "keyed by the stable instance id, independent of species data");
            Assert.That(drawn.Marks, Is.EqualTo(InjuryMarks.None), "a legacy creature was never caught injured");
            Assert.That(live.Get(1).Look, Is.Null, "the live save is not mutated");
            string written = File.ReadAllText(_path);
            Assert.That(LobbyTransactions.MigrateEcology(migrated, id => null, _path, out LobbySave noop, out _),
                Is.EqualTo(CommitStatus.Committed));
            Assert.That(noop, Is.SameAs(migrated), "drawn once, never redrawn on later loads");
            Assert.That(File.ReadAllText(_path), Is.EqualTo(written));

            var scarred = new IndividualLook(1040, 30, InjuryMarks.Scar);
            RunOutcome outcome = Outcome(migrated.Get(1).Exp);
            outcome.Captured.Add(("a", VesselKind.MagicCube, 0, null, Habit.Tolerant, null, scarred, null));
            Assert.That(LobbyTransactions.Settle(migrated, new[] { 1 }, outcome, P, _path, out LobbySave settled,
                out _, out _), Is.EqualTo(CommitStatus.Committed));
            Assert.That(settled.Get(3).Look, Is.EqualTo(scarred));
            Assert.That(LobbyTransactions.MigrateEcology(settled, id => null, _path, out LobbySave again, out _),
                Is.EqualTo(CommitStatus.Committed));
            Assert.That(again.Get(3).Look, Is.EqualTo(scarred), "a captured look is never replaced by the migration");
        }

        [Test]
        public void Settle_accumulates_trainer_battles_and_trials_unless_abandoned()
        {
            LobbySave live = Ready();

            RunOutcome abandoned = Outcome(live.Get(1).Exp);
            abandoned.Abandoned = true;
            abandoned.RecordTrainerBattle("trv_hiker");
            abandoned.CompletedTrials.Add("verdant_trial");
            Assert.That(LobbyTransactions.Settle(live, new[] { 1 }, abandoned, P, _path, out LobbySave afterAbandon,
                out _, out _), Is.EqualTo(CommitStatus.Committed));
            Assert.That(afterAbandon.TrainerBattleCountOf("trv_hiker"), Is.Zero);
            Assert.That(afterAbandon.HasTrialBadge("verdant_trial"), Is.False);
            Assert.That(afterAbandon.Codex.Get(CodexKind.Character, "trv_hiker"), Is.EqualTo(CodexLevel.Unknown));

            RunOutcome completed = Outcome(live.Get(1).Exp);
            completed.Abandoned = false;
            completed.Victory = false;
            completed.RecordTrainerBattle("trv_hiker");
            for (int i = 0; i < 10; i++)
            {
                completed.RecordTrainerBattle("trv_ranger");
            }
            completed.CompletedTrials.Add("verdant_trial");

            Assert.That(LobbyTransactions.Settle(afterAbandon, new[] { 1 }, completed, P, _path, out LobbySave afterClear,
                out _, out _), Is.EqualTo(CommitStatus.Committed));
            Assert.That(afterClear.TrainerBattleCountOf("trv_hiker"), Is.EqualTo(1));
            Assert.That(afterClear.TrainerBattleCountOf("trv_ranger"), Is.EqualTo(10));
            Assert.That(afterClear.Codex.Get(CodexKind.Character, "trv_hiker"), Is.EqualTo(CodexLevel.Basic));
            Assert.That(afterClear.Codex.Get(CodexKind.Character, "trv_ranger"), Is.EqualTo(CodexLevel.Complete));
            Assert.That(afterClear.HasTrialBadge("verdant_trial"), Is.True);
            Assert.That(Reload().ToJson(), Is.EqualTo(afterClear.ToJson()));
        }

        [Test]
        public void Settle_keeps_discovered_recipes_even_when_abandoned()
        {
            // REQ: docs/design/cuisine.md#6 — recipe discovery is knowledge, banked like the codex.
            LobbySave live = Ready();
            RunOutcome abandoned = Outcome(live.Get(1).Exp);
            abandoned.Abandoned = true;
            abandoned.DiscoveredRecipes.Add("recipe_food_steamed_sea_bass");
            Assert.That(LobbyTransactions.Settle(live, new[] { 1 }, abandoned, P, _path, out LobbySave after,
                out _, out _), Is.EqualTo(CommitStatus.Committed));
            Assert.That(after.IsRecipeDiscovered("recipe_food_steamed_sea_bass"), Is.True);
            Assert.That(live.IsRecipeDiscovered("recipe_food_steamed_sea_bass"), Is.False);
            Assert.That(Reload().ToJson(), Is.EqualTo(after.ToJson()));
        }

        [Test]
        public void Settle_persists_captured_affix_and_Evolve_keeps_it()
        {
            LobbySave live = Ready();
            var bossAffix = new CreatureAffix(CreatureAffixCategory.Weapon, 2, null,
                new[] { new CreatureAffixEffect(EffectType.AccuracyMod, false, default, 6) });
            RunOutcome outcome = Outcome(live.Get(1).Exp);
            outcome.Captured.Add(("boss_0", VesselKind.TalismanCard, P.XpThreshold(25), "niche_a", Habit.Dominant, null, null, bossAffix));

            Assert.That(LobbyTransactions.Settle(live, new[] { 1 }, outcome, P, _path, out LobbySave settled,
                out _, out _), Is.EqualTo(CommitStatus.Committed));
            OwnedCreature captured = settled.Get(3);
            Assert.That(captured.Affix, Is.EqualTo(bossAffix));
            Assert.That(Reload().Get(3).Affix, Is.EqualTo(bossAffix));

            Assert.That(LobbyTransactions.Evolve(settled, 3, Req(), P, _path, out LobbySave evolved,
                out EvolutionResult evo, out _), Is.EqualTo(CommitStatus.Committed));
            Assert.That(evo.Succeeded, Is.True);
            Assert.That(evolved.Get(3).SpeciesId, Is.EqualTo("a_1"));
            Assert.That(evolved.Get(3).Affix, Is.EqualTo(bossAffix));
        }
    }
}
