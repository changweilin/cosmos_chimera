using System.Collections.Generic;
using System.IO;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Capture;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.Save;
using NUnit.Framework;
using UnityEngine;

namespace Cosmimera.Bootstrap.Tests
{
    // P4-05: a run's egg progress reaches the hatchery only through the same all-or-nothing settlement as XP.
    public sealed class LobbyTransactionsEggTests
    {
        private static readonly Progression P = Progression.FromJson(File.ReadAllText(
            Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), "Data", "balance.json")));

        private static readonly EggCatalog Catalog = EggCatalog.FromJson(
            "[{\"id\":\"egg_a\",\"outcomes\":[{\"species\":\"hatchling\",\"weight\":1}]}]");

        private string _dir;
        private string _path;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "cosmimera-eggtx-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _path = Path.Combine(_dir, "lobby.json");
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        private static LobbySave WithEggs(params IncubatingEgg[] eggs)
        {
            var s = new LobbySave();
            s.ChooseStarter("line", "a", P.XpThreshold(20));
            s.SetEggs(eggs);
            return s;
        }

        private static RunOutcome Outcome(LobbySave live, long ppm)
        {
            var o = new RunOutcome { EggProgressPpm = ppm, PlayerExp = live.PlayerExp };
            o.PartyExp.Add(live.Get(1).Exp);
            return o;
        }

        [Test]
        public void Progress_is_banked_into_incubating_eggs_and_persisted()
        {
            LobbySave live = WithEggs(new IncubatingEgg("egg_a", "hatchling", 0, 100_000));
            Assert.That(LobbyTransactions.Settle(live, live.Party, Outcome(live, 250_000), P, _path,
                out LobbySave next, out _, out _), Is.EqualTo(CommitStatus.Committed));
            Assert.That(next.Eggs[0].ProgressPpm, Is.EqualTo(350_000));
            Assert.That(live.Eggs[0].ProgressPpm, Is.EqualTo(100_000), "the live save is never mutated");
            Assert.That(LobbySave.Load(_path, P, _ => CreatureStage.Juvenile).Eggs[0].ProgressPpm, Is.EqualTo(350_000));
        }

        [Test]
        public void Ready_egg_hatches_into_an_owned_creature_with_the_inherited_vessel()
        {
            LobbySave live = WithEggs(new IncubatingEgg("egg_a", "hatchling", (int)VesselKind.GlassBead, 900_000), new IncubatingEgg("egg_a", "hatchling", 0));
            var hatch = new HatchSettlement { Catalog = Catalog, Seed = 5 };
            Assert.That(LobbyTransactions.Settle(live, live.Party, Outcome(live, 100_000), P, _path,
                out LobbySave next, out _, out _, hatch), Is.EqualTo(CommitStatus.Committed));
            Assert.That(next.Eggs.Count, Is.EqualTo(1));
            Assert.That(next.Eggs[0].ProgressPpm, Is.EqualTo(100_000));
            Assert.That(next.Owned.Count, Is.EqualTo(2));
            Assert.That(next.Owned[1].SpeciesId, Is.EqualTo("hatchling"));
            Assert.That(next.Owned[1].Vessel, Is.EqualTo(VesselKind.GlassBead));
            Assert.That(next.Owned[1].Exp, Is.Zero);
            Assert.That(hatch.Hatched, Is.EqualTo(new List<(string, string)> { ("egg_a", "hatchling") }));
        }

        [Test]
        public void Without_a_hatch_context_a_ready_egg_waits()
        {
            LobbySave live = WithEggs(new IncubatingEgg("egg_a", "hatchling", 0, 900_000));
            LobbyTransactions.Settle(live, live.Party, Outcome(live, 500_000), P, _path, out LobbySave next, out _, out _);
            Assert.That(next.Eggs[0].IsReady, Is.True);
            Assert.That(next.Owned.Count, Is.EqualTo(1));
        }

        [Test]
        public void Legacy_egg_draws_its_species_from_the_catalog_then_hatches()
        {
            LobbySave live = WithEggs(new IncubatingEgg("egg_a", null, 0, 900_000));
            var hatch = new HatchSettlement { Catalog = Catalog, Seed = 2 };
            LobbyTransactions.Settle(live, live.Party, Outcome(live, 500_000), P, _path, out LobbySave next, out _, out _, hatch);
            Assert.That(next.Eggs, Is.Empty);
            Assert.That(next.Owned[1].SpeciesId, Is.EqualTo("hatchling"));
        }

        [Test]
        public void Legacy_egg_with_a_retired_id_stays_incubating()
        {
            LobbySave live = WithEggs(new IncubatingEgg("egg_retired", null, 0, 900_000));
            var hatch = new HatchSettlement { Catalog = Catalog, Seed = 1 };
            LobbyTransactions.Settle(live, live.Party, Outcome(live, 500_000), P, _path, out LobbySave next, out _, out _, hatch);
            Assert.That(next.Eggs.Count, Is.EqualTo(1));
            Assert.That(next.Owned.Count, Is.EqualTo(1));
            Assert.That(hatch.Hatched, Is.Empty);
        }

        [Test]
        public void Failed_write_changes_nothing_so_the_hatch_can_be_retried()
        {
            LobbySave live = WithEggs(new IncubatingEgg("egg_a", "hatchling", 0, 900_000));
            Directory.CreateDirectory(_path + ".tmp");
            var hatch = new HatchSettlement { Catalog = Catalog, Seed = 1 };
            Assert.That(LobbyTransactions.Settle(live, live.Party, Outcome(live, 500_000), P, _path,
                out LobbySave same, out _, out _, hatch), Is.EqualTo(CommitStatus.WriteFailed));
            Assert.That(same, Is.SameAs(live));
            Assert.That(live.Eggs[0].ProgressPpm, Is.EqualTo(900_000));
            Assert.That(hatch.Hatched, Is.Empty);
        }

        [Test]
        public void Hatching_rolls_deterministic_affix_from_egg_tier_and_forces_tier3_for_mythic()
        {
            var regular = ScriptableObject.CreateInstance<CreatureDef>();
            var mythic = ScriptableObject.CreateInstance<CreatureDef>();
            try
            {
                string resistJson = "[100,100,100,100,100,100,100,100,100,100]";
                JsonUtility.FromJsonOverwrite(
                    "{\"id\":\"hatchling\",\"lineId\":\"line_reg\",\"stage\":0,\"affixCategory\":2," +
                    "\"mastery\":[{\"element\":1,\"value\":125}],\"resist\":" + resistJson + "," +
                    "\"stats\":{\"hp\":160,\"speed\":60,\"yinAtk\":50,\"yangAtk\":50,\"yinDef\":100,\"yangDef\":100}}",
                    regular);
                JsonUtility.FromJsonOverwrite(
                    "{\"id\":\"hatchling_myth\",\"lineId\":\"line_myth\",\"stage\":0,\"mythic\":true,\"affixCategory\":1," +
                    "\"mastery\":[{\"element\":3,\"value\":125}],\"resist\":" + resistJson + "," +
                    "\"stats\":{\"hp\":80,\"speed\":120,\"yinAtk\":120,\"yangAtk\":120,\"yinDef\":80,\"yangDef\":80}}",
                    mythic);

                var dualCatalog = EggCatalog.FromJson(
                    "[{\"id\":\"egg_reg\",\"outcomes\":[{\"species\":\"hatchling\",\"weight\":1}]}," +
                    "{\"id\":\"egg_myth\",\"outcomes\":[{\"species\":\"hatchling_myth\",\"weight\":1}]}]");

                LobbySave live = WithEggs(
                    new IncubatingEgg("egg_reg", "hatchling", (int)VesselKind.TalismanCard, 900_000, affixTier: 2),
                    new IncubatingEgg("egg_myth", "hatchling_myth", (int)VesselKind.MagicCube, 900_000, affixTier: 1));
                var hatch = new HatchSettlement
                {
                    Catalog = dualCatalog,
                    Seed = 42UL,
                    ResolveSpecies = id => id == "hatchling" ? regular : id == "hatchling_myth" ? mythic : null,
                };
                Assert.That(LobbyTransactions.Settle(live, live.Party, Outcome(live, 100_000), P, _path,
                    out LobbySave next, out _, out _, hatch), Is.EqualTo(CommitStatus.Committed));
                Assert.That(next.Owned.Count, Is.EqualTo(3));

                OwnedCreature regOwned = next.Owned[1];
                Assert.That(regOwned.HasAffix, Is.True);
                Assert.That(regOwned.Affix.Category, Is.EqualTo(CreatureAffixCategory.Armor));
                Assert.That(regOwned.Affix.Tier, Is.EqualTo(2));

                OwnedCreature mythOwned = next.Owned[2];
                Assert.That(mythOwned.HasAffix, Is.True);
                Assert.That(mythOwned.Affix.Category, Is.EqualTo(CreatureAffixCategory.Weapon));
                Assert.That(mythOwned.Affix.Tier, Is.EqualTo(3), "mythic hatchling always gets 3★ affix");

                LobbySave reloaded = LobbySave.Load(_path, P, _ => CreatureStage.Juvenile);
                Assert.That(reloaded.Owned[1].Affix, Is.EqualTo(regOwned.Affix));
                Assert.That(reloaded.Owned[2].Affix, Is.EqualTo(mythOwned.Affix));
            }
            finally
            {
                Object.DestroyImmediate(regular);
                Object.DestroyImmediate(mythic);
            }
        }
    }
}
