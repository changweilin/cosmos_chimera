using Cosmimera.Lobby;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class CreatureBoxSafeZoneTests
    {
        [Test]
        public void SafeZone_gate_allows_only_inhabited_settlement_outside_combat_dungeon_and_tutorial()
        {
            Assert.That(
                CreatureBoxSafeZoneRules.EvaluateAccess(
                    inInhabitedSettlement: true,
                    inCombat: false,
                    inTrainerBattle: false,
                    inIndoorDungeon: false,
                    isBeginnerQuest: false),
                Is.EqualTo(CreatureBoxAccessRefusal.None));

            Assert.That(
                CreatureBoxSafeZoneRules.EvaluateAccess(
                    inInhabitedSettlement: false,
                    inCombat: false,
                    inTrainerBattle: false,
                    inIndoorDungeon: false,
                    isBeginnerQuest: false),
                Is.EqualTo(CreatureBoxAccessRefusal.OutsideSafeZone));

            Assert.That(
                CreatureBoxSafeZoneRules.EvaluateAccess(
                    inInhabitedSettlement: true,
                    inCombat: true,
                    inTrainerBattle: false,
                    inIndoorDungeon: false,
                    isBeginnerQuest: false),
                Is.EqualTo(CreatureBoxAccessRefusal.InCombat));

            Assert.That(
                CreatureBoxSafeZoneRules.EvaluateAccess(
                    inInhabitedSettlement: true,
                    inCombat: false,
                    inTrainerBattle: true,
                    inIndoorDungeon: false,
                    isBeginnerQuest: false),
                Is.EqualTo(CreatureBoxAccessRefusal.InTrainerBattle));

            Assert.That(
                CreatureBoxSafeZoneRules.EvaluateAccess(
                    inInhabitedSettlement: true,
                    inCombat: false,
                    inTrainerBattle: false,
                    inIndoorDungeon: true,
                    isBeginnerQuest: false),
                Is.EqualTo(CreatureBoxAccessRefusal.InDungeon));

            Assert.That(
                CreatureBoxSafeZoneRules.EvaluateAccess(
                    inInhabitedSettlement: true,
                    inCombat: false,
                    inTrainerBattle: false,
                    inIndoorDungeon: false,
                    isBeginnerQuest: true),
                Is.EqualTo(CreatureBoxAccessRefusal.BeginnerQuestLocked));
        }

        [Test]
        public void CreatureBox_uxml_and_input_binding_load_cleanly()
        {
            VisualTreeAsset tree = Resources.Load<VisualTreeAsset>("UI/CreatureBox");
            Assert.That(tree, Is.Not.Null, "Resources/UI/CreatureBox.uxml must load cleanly");

            VisualTreeAsset hud = Resources.Load<VisualTreeAsset>("UI/GameHud");
            Assert.That(hud, Is.Not.Null, "Resources/UI/GameHud.uxml must load cleanly");

            var asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(
                "Assets/_Project/Settings/Input/InputSystem_Actions.inputactions");
            Assert.That(asset, Is.Not.Null);
            InputAction boxAction = asset.FindAction("DemoGlobal/CreatureBox", throwIfNotFound: false);
            Assert.That(boxAction, Is.Not.Null);
            Assert.That(boxAction.GetBindingDisplayString(group: "Keyboard&Mouse"), Is.Not.Empty);
            Assert.That(boxAction.GetBindingDisplayString(group: "Gamepad"), Is.Not.Empty);

            bool hasP = false;
            for (int i = 0; i < boxAction.bindings.Count; i++)
            {
                if (boxAction.bindings[i].effectivePath == "<Keyboard>/p")
                {
                    hasP = true;
                }
            }
            Assert.That(hasP, Is.True, "DemoGlobal/CreatureBox should bind <Keyboard>/p");
        }
    }
}
