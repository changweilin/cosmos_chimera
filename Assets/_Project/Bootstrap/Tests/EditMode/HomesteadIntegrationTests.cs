using System.IO;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Capture;
using Cosmimera.Crafting;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.Save;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class HomesteadIntegrationTests
    {
        private string _tempDir;
        private Progression _progression;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "cosmimera_homestead_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            _progression = Progression.FromJson(File.ReadAllText(Path.Combine(Application.dataPath, "../Data/balance.json")));
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }

        [Test]
        public void Settle_creates_homestead_on_boss_capture_and_liberates_when_full()
        {
            string savePath = Path.Combine(_tempDir, "lobby.json");
            LobbySave live = DevTestSaves.All[5].Build(); // 6. ng_plus_unlocked (1 slot)
            Assert.That(live.NgPlusUnlocked, Is.True);
            Assert.That(live.UnlockedHomesteadSlotCount(), Is.EqualTo(1));

            var partyExp = new int[live.Party.Count];
            for (int i = 0; i < live.Party.Count; i++) partyExp[i] = live.Get(live.Party[i]).Exp;

            // Outcome 1: capture random planet BOSS and claim slot 1.
            var outcome1 = new RunOutcome
            {
                Victory = true,
                PlayerExp = live.PlayerExp,
                PendingHomesteadClaim = new RunOutcome.HomesteadClaimRequest(
                    999001UL, "verdant_planet", PlanetSize.Moon, CreatureStage.Adult, Element.Wood, "翠綠家園一號", 0),
            };
            outcome1.PartyExp.AddRange(partyExp);
            outcome1.Captured.Add(("cr_fire_wisp_adult", VesselKind.MagicCube, 50000, null, Habit.Tolerant, null, null, null));

            Assert.That(LobbyTransactions.Settle(live, live.Party, outcome1, _progression, savePath,
                out LobbySave after1, out _, out System.Exception err1), Is.EqualTo(CommitStatus.Committed));
            Assert.That(err1, Is.Null);
            Assert.That(after1.Homesteads.Count, Is.EqualTo(1));
            Assert.That(after1.Homesteads[0].DisplayName, Is.EqualTo("翠綠家園一號"));
            Assert.That(after1.Homesteads[0].IsGuardianPresent, Is.True);
            int firstHomesteadId = after1.Homesteads[0].HomesteadId;

            // Outcome 2: slot is full (1/1) -> liberate first homestead and claim new planet BOSS.
            var partyExp2 = new int[after1.Party.Count];
            for (int i = 0; i < after1.Party.Count; i++) partyExp2[i] = after1.Get(after1.Party[i]).Exp;

            var outcome2 = new RunOutcome
            {
                Victory = true,
                PlayerExp = after1.PlayerExp,
                PendingHomesteadClaim = new RunOutcome.HomesteadClaimRequest(
                    999002UL, "lava_planet", PlanetSize.Planet, CreatureStage.Adult, Element.Fire, "熔岩家園二號", 0,
                    liberateHomesteadId: firstHomesteadId),
            };
            outcome2.PartyExp.AddRange(partyExp2);
            outcome2.Captured.Add(("cr_earth_golem_adult", VesselKind.TalismanCard, 55000, null, Habit.Tolerant, null, null, null));

            Assert.That(LobbyTransactions.Settle(after1, after1.Party, outcome2, _progression, savePath,
                out LobbySave after2, out _, out System.Exception err2), Is.EqualTo(CommitStatus.Committed));
            Assert.That(err2, Is.Null);
            Assert.That(after2.Homesteads.Count, Is.EqualTo(1));
            Assert.That(after2.Homesteads[0].DisplayName, Is.EqualTo("熔岩家園二號"));
            Assert.That(after2.FindHomestead(firstHomesteadId), Is.Null);
            Assert.That(after2.Homesteads[0].IsGuardianPresent, Is.True);
        }

        [Test]
        public void DevTestSave_homestead_preset_and_work_tick_and_input_bindings_are_valid()
        {
            Assert.That(DevTestSaves.All.Count, Is.EqualTo(7));
            LobbySave preset = DevTestSaves.All[6].Build();
            Assert.That(preset.NgPlusUnlocked, Is.True);
            Assert.That(preset.UnlockedHomesteadSlotCount(), Is.EqualTo(3));
            Assert.That(preset.Homesteads.Count, Is.EqualTo(1));
            Assert.That(preset.Homesteads[0].IsGuardianPresent, Is.True);
            Assert.That(preset.Homesteads[0].PlacedItems.Count, Is.EqualTo(3));

            var catalog = CraftJournal.LoadCatalog();
            long eggGain = LobbyTransactions.ApplyHomesteadWorkTick(
                preset, db: null, craftCatalog: catalog, _progression, seed: 777UL, tickCounter: 1,
                applyEggProgressToCandidate: true);
            Assert.That(eggGain, Is.GreaterThan(0L));
            Assert.That(preset.Homesteads[0].PendingMaterials.Count, Is.GreaterThan(0));
            Assert.That(preset.Homesteads[0].PendingCraftItems.Count, Is.GreaterThan(0));
            Assert.That(preset.Homesteads[0].PlacedItems[1].BuildProgressPpm, Is.EqualTo(900_000));

            LobbySave roundTripped = LobbySave.FromJson(preset.ToJson(), _progression, _ => CreatureStage.Juvenile);
            Assert.That(roundTripped.Homesteads.Count, Is.EqualTo(1));

            var asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(
                "Assets/_Project/Settings/Input/InputSystem_Actions.inputactions");
            Assert.That(asset, Is.Not.Null);
            foreach (string name in new[]
                     {
                         "DemoGlobal/StarPortal",
                         "DemoGlobal/HomesteadBuild",
                         "DemoBuild/Place",
                         "DemoBuild/Demolish",
                         "DemoBuild/NextItem",
                         "DemoBuild/PrevItem",
                         "DemoBuild/RotateRight",
                         "DemoBuild/RotateLeft",
                         "DemoBuild/ToggleCategory",
                         "DemoBuild/OpenPalette",
                     })
            {
                InputAction action = asset.FindAction(name, throwIfNotFound: false);
                Assert.That(action, Is.Not.Null, name);
                Assert.That(action.GetBindingDisplayString(group: "Keyboard&Mouse"), Is.Not.Empty, name);
                Assert.That(action.GetBindingDisplayString(group: "Gamepad"), Is.Not.Empty, name);
            }
        }
    }
}
