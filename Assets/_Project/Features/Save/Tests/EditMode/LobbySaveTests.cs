using System.IO;
using Cosmimera.Core.Contracts;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using NUnit.Framework;
using UnityEngine;

namespace Cosmimera.Save.Tests
{
    public sealed class LobbySaveTests
    {
        private static readonly Progression P = Progression.FromJson(File.ReadAllText(
            Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), "Data", "balance.json")));

        private static CreatureStage? Stage(string speciesId) =>
            speciesId.EndsWith("_2") ? CreatureStage.Adult : speciesId.EndsWith("_1") ? CreatureStage.Adolescent
            : speciesId == "unknown" ? (CreatureStage?)null : CreatureStage.Juvenile;

        private static LobbySave Parse(string json) => LobbySave.FromJson(json, P, Stage);

        [Test]
        public void Round_trips_through_json()
        {
            var s = new LobbySave();
            s.ChooseStarter("line_sun", "sun_0", P.XpThreshold(10));
            s.Add("wood_fern_chick", VesselKind.GlassBead, 1234);
            LobbySave r = Parse(s.ToJson());
            Assert.That(r.StarterLine, Is.EqualTo("line_sun"));
            Assert.That(r.Owned.Count, Is.EqualTo(2));
            Assert.That(r.Owned[1].Vessel, Is.EqualTo(VesselKind.GlassBead));
            Assert.That(r.Owned[0].Exp, Is.EqualTo(P.XpThreshold(10)));
            Assert.That(r.Owned[1].Exp, Is.EqualTo(1234));
            Assert.That(r.LoadedFormatVersion, Is.EqualTo(LobbySave.FormatVersion));
            CollectionAssert.AreEqual(s.Party, r.Party);
            Assert.That(r.Add("x", VesselKind.MagicCube, 0).InstanceId, Is.EqualTo(3), "next id survives the round trip");
        }

        [Test]
        public void Party_fills_to_six_then_captures_go_to_storage()
        {
            var s = new LobbySave();
            for (int i = 0; i < 8; i++)
            {
                s.Add("c" + i, VesselKind.TalismanCard, 0);
            }

            Assert.That(s.Party.Count, Is.EqualTo(6));
            Assert.That(s.Owned.Count, Is.EqualTo(8));
        }

        [Test]
        public void Starter_can_only_be_chosen_once()
        {
            var s = new LobbySave();
            s.ChooseStarter("line_sun", "sun_0", 0);
            Assert.Throws<ContractException>(() => s.ChooseStarter("line_moon", "moon_0", 0));
        }

        [Test]
        public void Newer_format_is_refused()
        {
            string json = new LobbySave().ToJson().Replace("\"version\": " + LobbySave.FormatVersion, "\"version\": 99");
            Assert.Throws<InvalidDataException>(() => Parse(json), "must hold in Release too (SOL D0 H2)");
        }

        [Test]
        public void Party_entry_must_be_owned()
        {
            var s = new LobbySave();
            s.Add("a", VesselKind.TalismanCard, 0);
            Assert.Throws<ContractException>(() => s.SetParty(new[] { 1, 2 }));
        }

        [Test]
        public void Setting_the_party_to_itself_keeps_it()
        {
            // SOL D0 H1: Party is the live list; SetParty(Party) used to clear its own input.
            var s = new LobbySave();
            s.ChooseStarter("line_sun", "sun_0", 0);
            s.Add("b", VesselKind.GlassBead, 0);
            s.SetParty(s.Party);
            Assert.That(s.Party.Count, Is.EqualTo(2));
            Assert.That(Parse(s.ToJson()).Party.Count, Is.EqualTo(2));
        }

        [Test]
        public void Corrupt_entries_are_refused()
        {
            Assert.Throws<InvalidDataException>(() => Parse("{}"));
            Assert.Throws<InvalidDataException>(() => Parse(
                "{\"version\":2,\"next_instance_id\":1,\"owned\":[{\"instance_id\":5,\"species_id\":\"a\",\"vessel\":0,\"exp\":0}]}"),
                "an owned id at or above next_instance_id would be handed out twice");
            Assert.Throws<InvalidDataException>(() => Parse(
                "{\"version\":2,\"next_instance_id\":2,\"owned\":[{\"instance_id\":1,\"species_id\":\"a\",\"vessel\":7,\"exp\":0}]}"),
                "undefined vessel");
            Assert.Throws<InvalidDataException>(() => Parse(
                "{\"version\":2,\"next_instance_id\":2,\"owned\":[{\"instance_id\":1,\"species_id\":\"a\",\"vessel\":0,\"exp\":-1}]}"),
                "negative exp");
        }

        // SOL P2-12 R3: the party is the XP settlement roster; a duplicate or oversized party would be paid twice.
        [Test]
        public void Invalid_parties_are_refused()
        {
            const string one = "\"owned\":[{\"instance_id\":1,\"species_id\":\"a\",\"vessel\":0,\"exp\":0}]";
            Assert.Throws<InvalidDataException>(() => Parse("{\"version\":2,\"next_instance_id\":2,\"party\":[1,1]," + one + "}"),
                "duplicate");
            Assert.Throws<InvalidDataException>(() => Parse(
                "{\"version\":2,\"next_instance_id\":2,\"party\":[1,1,1,1,1,1,1]," + one + "}"), "over 6");
            Assert.Throws<InvalidDataException>(() => Parse("{\"version\":2,\"next_instance_id\":2," + one + "}"),
                "owned without a party");
            var seven = new LobbySave();
            for (int i = 0; i < 7; i++)
            {
                seven.Add("a", VesselKind.TalismanCard, 0);
            }

            Assert.That(Parse(seven.ToJson()).Party.Count, Is.EqualTo(LobbySave.MaxParty), "a legal full party round-trips");
        }

        // SOL P2-12 R4: the cursor is validated even with no creatures, and exhaustion never writes an unreadable save.
        [Test]
        public void Instance_id_cursor_is_validated_and_exhaustion_leaves_the_save_unchanged()
        {
            Assert.Throws<InvalidDataException>(() => Parse("{\"version\":2}"), "missing cursor");
            Assert.Throws<InvalidDataException>(() => Parse("{\"version\":2,\"next_instance_id\":0}"));
            Assert.That(Parse(new LobbySave().ToJson()).Owned.Count, Is.EqualTo(0), "a new empty save round-trips");

            LobbySave full = Parse("{\"version\":2,\"next_instance_id\":2147483647}");
            string before = full.ToJson();
            Assert.Throws<System.InvalidOperationException>(() => full.Add("a", VesselKind.TalismanCard, 0));
            Assert.That(full.ToJson(), Is.EqualTo(before));
            Assert.That(Parse(before).Owned.Count, Is.EqualTo(0));
        }

        // REQ: level-progression.md#獎勵量 option A — old evolution XP is not cumulative level XP; restart at T(floor).
        [Test]
        public void Format_1_migrates_to_the_stage_floor_and_ignores_old_exp()
        {
            LobbySave r = Parse("{\"version\":1,\"next_instance_id\":4,\"party\":[1,2,3],\"owned\":[" +
                "{\"instance_id\":1,\"species_id\":\"a_0\",\"vessel\":0,\"exp\":999}," +
                "{\"instance_id\":2,\"species_id\":\"a_1\",\"vessel\":0,\"exp\":0}," +
                "{\"instance_id\":3,\"species_id\":\"a_2\",\"vessel\":1,\"exp\":5}]}");
            Assert.That(r.LoadedFormatVersion, Is.EqualTo(1));
            Assert.That(r.Owned[0].Exp, Is.EqualTo(P.XpThreshold(10)));
            Assert.That(r.Owned[1].Exp, Is.EqualTo(P.XpThreshold(20)));
            Assert.That(r.Owned[2].Exp, Is.EqualTo(P.XpThreshold(35)));
            Assert.That(r.Owned[2].Vessel, Is.EqualTo(VesselKind.GlassBead));
            Assert.That(r.ToJson(), Does.Contain("\"version\": " + LobbySave.FormatVersion));
        }

        [Test]
        public void Format_1_with_an_unknown_species_is_refused()
        {
            Assert.Throws<InvalidDataException>(() => Parse(
                "{\"version\":1,\"next_instance_id\":2,\"owned\":[{\"instance_id\":1,\"species_id\":\"unknown\",\"vessel\":0,\"exp\":0}]}"));
        }

        [Test]
        public void Exp_above_the_cap_is_clipped_on_load()
        {
            LobbySave r = Parse("{\"version\":2,\"next_instance_id\":2,\"party\":[1],\"owned\":[{\"instance_id\":1,\"species_id\":\"a\",\"vessel\":0,\"exp\":2147483647}]}");
            Assert.That(r.Owned[0].Exp, Is.EqualTo(P.MaxExp));
        }

        [Test]
        public void SetExp_replaces_only_exp()
        {
            var s = new LobbySave();
            s.Add("a", VesselKind.GlassBead, 10);
            s.SetExp(1, 500);
            Assert.That(s.Get(1).Exp, Is.EqualTo(500));
            Assert.That(s.Get(1).Vessel, Is.EqualTo(VesselKind.GlassBead));
            Assert.Throws<ContractException>(() => s.SetExp(2, 0));
            Assert.Throws<ContractException>(() => s.SetExp(1, -1));
        }

        [Test]
        public void Write_then_load_from_disk()
        {
            string path = Path.Combine(Path.GetTempPath(), "cosmimera-save-test", "lobby.json");
            var s = new LobbySave();
            s.ChooseStarter("line_star", "star_0", 0);
            s.Write(path);
            s.Add("b", VesselKind.GlassBead, 0);
            s.Write(path);
            LobbySave r = LobbySave.Load(path, P, Stage);
            Assert.That(r.Owned.Count, Is.EqualTo(2));
            File.Delete(path);
            Assert.That(LobbySave.Load(path, P, Stage).Owned.Count, Is.EqualTo(0), "missing file = new save");
        }

        [Test]
        public void Loading_a_format_1_file_keeps_a_backup_once()
        {
            string dir = Path.Combine(Path.GetTempPath(), "cosmimera-save-test-v1");
            string path = Path.Combine(dir, "lobby.json");
            string backup = path + ".v1.bak";
            Directory.CreateDirectory(dir);
            File.Delete(backup);
            const string v1 = "{\"version\":1,\"next_instance_id\":2,\"party\":[1],\"owned\":[{\"instance_id\":1,\"species_id\":\"a_0\",\"vessel\":0,\"exp\":7}]}";
            File.WriteAllText(path, v1);
            LobbySave r = LobbySave.Load(path, P, Stage);
            Assert.That(File.ReadAllText(backup), Is.EqualTo(v1));
            r.Write(path);
            File.WriteAllText(path, v1.Replace("\"exp\":7", "\"exp\":8"));
            LobbySave.Load(path, P, Stage);
            Assert.That(File.ReadAllText(backup), Is.EqualTo(v1), "an existing backup is never overwritten");
            File.Delete(backup);
            File.Delete(path);
        }

        [Test]
        public void SetVessel_changes_functional_vessel_only_and_round_trips_while_v7_defaults_visual_vessel()
        {
            var s = new LobbySave();
            s.Add("a", VesselKind.TalismanCard, 42);
            s.SetVessel(1, VesselKind.MagicCube);
            Assert.That(s.Get(1).Vessel, Is.EqualTo(VesselKind.MagicCube));
            Assert.That(s.Get(1).VisualVessel, Is.EqualTo(VesselKind.TalismanCard));

            LobbySave roundTrip = Parse(s.ToJson());
            Assert.That(roundTrip.Get(1).Vessel, Is.EqualTo(VesselKind.MagicCube));
            Assert.That(roundTrip.Get(1).VisualVessel, Is.EqualTo(VesselKind.TalismanCard));

            Assert.Throws<ContractException>(() => s.SetVessel(2, VesselKind.GlassBead));
            Assert.Throws<ContractException>(() => s.SetVessel(1, (VesselKind)9));

            const string v7 = "{\"version\":7,\"next_instance_id\":2,\"party\":[1],\"owned\":[{\"instance_id\":1,\"species_id\":\"a\",\"vessel\":1,\"exp\":10}]}";
            LobbySave migrated = Parse(v7);
            Assert.That(migrated.Get(1).Vessel, Is.EqualTo(VesselKind.GlassBead));
            Assert.That(migrated.Get(1).VisualVessel, Is.EqualTo(VesselKind.GlassBead));

            string badVisual = "{\"version\":" + LobbySave.FormatVersion + ",\"next_instance_id\":2,\"party\":[1],\"owned\":[{\"instance_id\":1,\"species_id\":\"a\",\"vessel\":1,\"visual_vessel\":9,\"exp\":10}]}";
            Assert.Throws<InvalidDataException>(() => Parse(badVisual));
        }

        [Test]
        public void Ecology_round_trips_in_v11_and_migrates_from_v10()
        {
            var s = new LobbySave();
            s.Add("a", VesselKind.TalismanCard, 42, "niche_patrol_hunter", Habit.Territorial);
            Assert.That(s.Get(1).HasEcology, Is.True);
            Assert.That(s.Get(1).NicheId, Is.EqualTo("niche_patrol_hunter"));
            Assert.That(s.Get(1).Habit, Is.EqualTo(Habit.Territorial));

            LobbySave roundTrip = Parse(s.ToJson());
            Assert.That(roundTrip.Get(1).NicheId, Is.EqualTo("niche_patrol_hunter"));
            Assert.That(roundTrip.Get(1).Habit, Is.EqualTo(Habit.Territorial));

            const string v10 = "{\"version\":10,\"next_instance_id\":2,\"party\":[1],\"owned\":[{\"instance_id\":1,\"species_id\":\"a\",\"vessel\":1,\"visual_vessel\":1,\"exp\":10}],\"codex\":[]}";
            LobbySave legacy = Parse(v10);
            Assert.That(legacy.Get(1).HasEcology, Is.False);
            Assert.That(legacy.Get(1).NicheId, Is.EqualTo(""));
            Assert.That(legacy.Get(1).Habit, Is.EqualTo(Habit.Tolerant));

            legacy.SetEcology(1, "niche_edge_browser", Habit.Avoidant);
            Assert.That(legacy.Get(1).NicheId, Is.EqualTo("niche_edge_browser"));
            Assert.That(legacy.Get(1).Habit, Is.EqualTo(Habit.Avoidant));

            string badHabit = "{\"version\":" + LobbySave.FormatVersion + ",\"next_instance_id\":2,\"party\":[1],\"owned\":[{\"instance_id\":1,\"species_id\":\"a\",\"vessel\":1,\"visual_vessel\":1,\"exp\":10,\"niche_id\":\"niche_x\",\"habit\":99}]}";
            Assert.Throws<InvalidDataException>(() => Parse(badHabit));
        }

        // REQ: creature-ecology.md#晝夜活動性 — a capture keeps its diel activity; format 19 stores it.
        [Test]
        public void Diel_round_trips_and_older_formats_load_it_as_not_drawn()
        {
            var s = new LobbySave();
            s.Add("a", VesselKind.TalismanCard, 42, "niche_patrol_hunter", Habit.Territorial, DielActivity.Diurnal);
            s.Add("b", VesselKind.TalismanCard, 42, "niche_patrol_hunter", Habit.Territorial);
            LobbySave roundTrip = Parse(s.ToJson());
            Assert.That(roundTrip.Get(1).Diel, Is.EqualTo(DielActivity.Diurnal), "Diurnal is 0: must not read as unset");
            Assert.That(roundTrip.Get(2).Diel, Is.Null);

            s.SetExp(1, 50);
            s.SetVessel(1, VesselKind.MagicCube);
            s.SetVisualVessel(1, VesselKind.GlassBead);
            s.SetSpecies(1, "a_1");
            Assert.That(s.Get(1).Diel, Is.EqualTo(DielActivity.Diurnal), "kept by every non-ecology change");
            s.SetSpecies(1, "a_2", "niche_edge_browser", Habit.Avoidant, DielActivity.Nocturnal);
            Assert.That(s.Get(1).Diel, Is.EqualTo(DielActivity.Nocturnal));

            const string v18 = "{\"version\":18,\"next_instance_id\":2,\"party\":[1],\"owned\":[{\"instance_id\":1,\"species_id\":\"a\",\"vessel\":1,\"visual_vessel\":1,\"exp\":10,\"niche_id\":\"niche_x\",\"habit\":1,\"diel\":2}],\"codex\":[]}";
            LobbySave legacy = Parse(v18);
            Assert.That(legacy.Get(1).Diel, Is.Null, "formats before 19 never carry a diel");
            Assert.That(legacy.Get(1).NicheId, Is.EqualTo("niche_x"));

            string badDiel = "{\"version\":" + LobbySave.FormatVersion + ",\"next_instance_id\":2,\"party\":[1],\"owned\":[{\"instance_id\":1,\"species_id\":\"a\",\"vessel\":1,\"visual_vessel\":1,\"exp\":10,\"niche_id\":\"niche_x\",\"habit\":1,\"diel\":9}]}";
            Assert.Throws<InvalidDataException>(() => Parse(badDiel));
        }

        // REQ: planet-world.md#自然生物 — a capture heals but keeps its look; format 22 stores the cosmetic traits only.
        [Test]
        public void Individual_look_round_trips_survives_evolution_and_older_formats_load_it_as_not_drawn()
        {
            var scarred = new IndividualLook(925, -110, InjuryMarks.Scar | InjuryMarks.ChippedHorn);
            var s = new LobbySave();
            s.Add("a", VesselKind.TalismanCard, 42, "niche_patrol_hunter", Habit.Territorial, DielActivity.Diurnal, scarred);
            s.Add("b", VesselKind.TalismanCard, 42, "niche_patrol_hunter", Habit.Territorial);
            string json = s.ToJson();
            LobbySave roundTrip = Parse(json);
            Assert.That(roundTrip.Get(1).Look, Is.EqualTo(scarred));
            Assert.That(roundTrip.Get(2).Look, Is.Null);

            s.SetExp(1, 50);
            s.SetVessel(1, VesselKind.MagicCube);
            s.SetVisualVessel(1, VesselKind.GlassBead);
            s.SetSpecies(1, "a_1");
            s.SetEcology(1, "niche_edge_browser", Habit.Avoidant, DielActivity.Nocturnal);
            s.SetSpecies(1, "a_2", "niche_edge_browser", Habit.Avoidant, DielActivity.Nocturnal);
            Assert.That(s.Get(1).Look, Is.EqualTo(scarred), "kept through every change, evolution included");
            Assert.That(Parse(s.ToJson()).Get(1).Look, Is.EqualTo(scarred));

            s.SetLook(2, IndividualLook.Neutral);
            Assert.That(s.Get(2).Look, Is.EqualTo(IndividualLook.Neutral));
            Assert.That(s.Get(2).NicheId, Is.EqualTo("niche_patrol_hunter"));

            const string v21 = "{\"version\":21,\"next_instance_id\":2,\"party\":[1],\"owned\":[{\"instance_id\":1,\"species_id\":\"a\",\"vessel\":1,\"visual_vessel\":1,\"exp\":10,\"niche_id\":\"niche_x\",\"habit\":1,\"diel\":2,\"look_size\":1000,\"look_shade\":0,\"look_marks\":1}],\"codex\":[]}";
            LobbySave legacy = Parse(v21);
            Assert.That(legacy.Get(1).Look, Is.Null, "formats before 22 never carry a look");
            Assert.That(legacy.Get(1).Diel, Is.EqualTo(DielActivity.Nocturnal));

            string badLook = "{\"version\":" + LobbySave.FormatVersion + ",\"next_instance_id\":2,\"party\":[1],\"owned\":[{\"instance_id\":1,\"species_id\":\"a\",\"vessel\":1,\"visual_vessel\":1,\"exp\":10,\"niche_id\":\"niche_x\",\"habit\":1,\"look_size\":1200,\"look_shade\":0,\"look_marks\":0}]}";
            Assert.Throws<InvalidDataException>(() => Parse(badLook));
            string badMarks = badLook.Replace("1200", "1000").Replace("\"look_marks\":0", "\"look_marks\":8");
            Assert.Throws<InvalidDataException>(() => Parse(badMarks));
        }
    }
}
