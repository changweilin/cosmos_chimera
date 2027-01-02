using System.IO;
using Cosmimera.Core.Contracts;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using NUnit.Framework;
using UnityEngine;

namespace Cosmimera.Save.Tests
{
    public sealed class LobbySaveWorldMapV31Tests
    {
        private static readonly string RepoRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        private static readonly Progression P = Progression.FromJson(File.ReadAllText(
            Path.Combine(RepoRoot, "Data", "balance.json")));

        private static CreatureStage? Stage(string id) => CreatureStage.Juvenile;

        [Test]
        public void Visited_settlements_and_map_pins_round_trip_and_respect_limits()
        {
            var save = new LobbySave();
            Assert.That(save.RecordMotherSettlementVisited(0), Is.True);
            Assert.That(save.RecordMotherSettlementVisited(1), Is.True);
            Assert.That(save.RecordMotherSettlementVisited(1), Is.False);
            Assert.That(save.HasVisitedMotherSettlement(1), Is.True);

            for (int i = 0; i < LobbySave.MaxMapPins; i++)
            {
                Assert.That(save.AddMapPin("mother_planet", $"Pin {i}", 0.2f, 0.3f, 0.9f, i % 4,
                    out LobbySave.MapPinSaveEntry created), Is.True);
                Assert.That(created.PinId, Is.GreaterThanOrEqualTo(1));
            }

            Assert.That(save.AddMapPin("mother_planet", "Overflow", 0f, 0f, 1f, 0, out _), Is.False);
            // Separate planet keeps its own quota of MaxMapPins.
            Assert.That(save.AddMapPin("cradle_planet", "Home", 0f, 1f, 0f, 0, out LobbySave.MapPinSaveEntry homePin), Is.True);

            save.SetTrackedMapPin(homePin.PinId);
            string json = save.ToJson();
            LobbySave loaded = LobbySave.FromJson(json, P, Stage);

            Assert.That(loaded.HasVisitedMotherSettlement(0), Is.True);
            Assert.That(loaded.HasVisitedMotherSettlement(1), Is.True);
            Assert.That(loaded.MapPinsSnapshot("mother_planet").Count, Is.EqualTo(LobbySave.MaxMapPins));
            Assert.That(loaded.MapPinsSnapshot("cradle_planet").Count, Is.EqualTo(1));
            Assert.That(loaded.TrackedMapPinId, Is.EqualTo(homePin.PinId));

            Assert.That(loaded.RemoveMapPin(homePin.PinId), Is.True);
            Assert.That(loaded.TrackedMapPinId, Is.EqualTo(0));
            Assert.That(loaded.ClearMapPins("mother_planet"), Is.EqualTo(LobbySave.MaxMapPins));
            Assert.That(loaded.MapPinsSnapshot().Count, Is.EqualTo(0));
        }

        [Test]
        public void Pre_v31_save_derives_visited_settlements_from_defeated_gatekeepers()
        {
            const string v30Json =
                "{\"version\":30,\"next_instance_id\":2,\"starter_line\":\"starter_sun_line\"," +
                "\"party\":[1],\"owned\":[{\"instance_id\":1,\"species_id\":\"sun_solpip_fox\",\"vessel\":0,\"exp\":100}]," +
                "\"codex\":[],\"defeated_gatekeepers\":[1,3]}";
            LobbySave loaded = LobbySave.FromJson(v30Json, P, Stage);
            Assert.That(loaded.HasVisitedMotherSettlement(1), Is.True);
            Assert.That(loaded.HasVisitedMotherSettlement(3), Is.True);
            Assert.That(loaded.MapPinsSnapshot().Count, Is.EqualTo(0));
            Assert.That(loaded.TrackedMapPinId, Is.EqualTo(0));
        }

        [Test]
        public void Invalid_preconditions_throw_contract_exception()
        {
            var save = new LobbySave();
            Assert.Throws<ContractException>(() => save.RecordMotherSettlementVisited(-1));
            Assert.Throws<ContractException>(() => save.RecordMotherSettlementVisited(9));
            Assert.Throws<ContractException>(() => save.AddMapPin("", "bad", 0f, 0f, 1f, 0, out _));
            Assert.Throws<ContractException>(() => save.AddMapPin("mother_planet", "bad", 0f, 0f, 0f, 0, out _));
            Assert.Throws<ContractException>(() => save.AddMapPin("mother_planet", "bad", 0f, 0f, 1f, 4, out _));
            Assert.Throws<ContractException>(() => save.SetTrackedMapPin(999));
        }
    }
}
