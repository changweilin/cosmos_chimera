using Cosmimera.Bootstrap.Demo;
using Cosmimera.Core.Contracts;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class DemoRunInputTests
    {
        [Test]
        public void Missing_run_actions_fail_before_configuration_and_shared_actions_stay_disabled()
        {
            Assert.Throws<ContractException>(() => RunSession.RequireRunMap(null));
            var empty = ScriptableObject.CreateInstance<InputActionAsset>();
            try
            {
                Assert.Throws<ContractException>(() => RunSession.RequireRunMap(empty));
                empty.AddActionMap("DemoRun").AddAction("SelectFirst", InputActionType.Button);
                Assert.Throws<ContractException>(() => RunSession.RequireRunMap(empty));
            }
            finally
            {
                Object.DestroyImmediate(empty);
            }

            var asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(
                "Assets/_Project/Settings/Input/InputSystem_Actions.inputactions");
            InputActionMap sharedMap = asset.FindActionMap("DemoRun");
            bool wasEnabled = sharedMap.enabled;
            try
            {
                sharedMap.Disable();
                InputActionMap map = RunSession.RequireRunMap(asset);
                Assert.That(map.enabled, Is.False, "validation does not enable the shared asset");
                Assert.That(map.actions.Count, Is.EqualTo(18));
                Assert.That(map.FindAction("SelectThird"), Is.Not.Null, "GD-03 keyboard quick-dock track 3");
                Assert.That(map.FindAction("CycleTarget"), Is.Not.Null, "D0-W4 target cycling");
                Assert.That(map.FindAction("Interact"), Is.Not.Null, "D0-W3 close interaction");
                Assert.That(map.FindAction("Roll"), Is.Not.Null, "Q-C33 player roll");
                Assert.That(map.FindAction("Overload"), Is.Not.Null, "Q-C12 combat overload");
                Assert.That(map.FindAction("QuickSummon"), Is.Not.Null, "Stage 1 exploration follower toggle");
                Assert.That(map.FindAction("QuickUse"), Is.Not.Null, "Stage 1 exploration quick consume");
                Assert.That(map.FindAction("CycleItemPrev"), Is.Not.Null, "Stage 1 reverse item cycle");
            }
            finally
            {
                if (wasEnabled)
                {
                    sharedMap.Enable();
                }
            }
        }

        [Test]
        public void Player_crouch_supports_pc_and_gamepad_without_conflicting_with_capture_interact_or_cast()
        {
            var asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(
                "Assets/_Project/Settings/Input/InputSystem_Actions.inputactions");
            InputAction crouch = asset.FindAction("Player/Crouch", throwIfNotFound: false);
            Assert.That(crouch, Is.Not.Null);

            bool hasKeyboardLeftCtrl = false;
            bool hasKeyboardC = false;
            bool hasGamepadRightStick = false;
            for (int i = 0; i < crouch.bindings.Count; i++)
            {
                InputBinding b = crouch.bindings[i];
                if (b.effectivePath == "<Keyboard>/leftCtrl" && b.groups.Contains("Keyboard&Mouse"))
                    hasKeyboardLeftCtrl = true;
                if (b.effectivePath == "<Keyboard>/c" && b.groups.Contains("Keyboard&Mouse"))
                    hasKeyboardC = true;
                if (b.effectivePath == "<Gamepad>/rightStickPress" && b.groups.Contains("Gamepad"))
                    hasGamepadRightStick = true;
            }

            Assert.That(hasKeyboardLeftCtrl, Is.True, "Player/Crouch must bind Left Ctrl for Keyboard&Mouse");
            Assert.That(hasKeyboardC, Is.True, "Player/Crouch must bind C for Keyboard&Mouse");
            Assert.That(hasGamepadRightStick, Is.True, "Player/Crouch must bind R3 for Gamepad");

            string[] conflictingActions = { "DemoRun/Capture", "DemoRun/Interact", "DemoCombat/Cast1", "DemoCombat/Block", "DemoCombat/QuickWheel", "DemoCombat/PlusMove", "DemoCombat/CombatCapture" };
            foreach (string actionPath in conflictingActions)
            {
                InputAction other = asset.FindAction(actionPath, throwIfNotFound: true);
                for (int i = 0; i < other.bindings.Count; i++)
                {
                    Assert.That(other.bindings[i].effectivePath, Is.Not.EqualTo("<Keyboard>/leftCtrl"),
                        $"{actionPath} collides with Player/Crouch Left Ctrl");
                    Assert.That(other.bindings[i].effectivePath, Is.Not.EqualTo("<Keyboard>/c"),
                        $"{actionPath} collides with Player/Crouch C");
                    Assert.That(other.bindings[i].effectivePath, Is.Not.EqualTo("<Gamepad>/rightStickPress"),
                        $"{actionPath} collides with Player/Crouch R3");
                }
            }

            Assert.That(HasBinding(asset.FindAction("Player/Jump", true), "<Keyboard>/space", "Keyboard&Mouse"), Is.True);
            Assert.That(HasBinding(asset.FindAction("DemoRun/Roll", true), "<Keyboard>/leftShift", "Keyboard&Mouse"), Is.True);
            Assert.That(HasBinding(asset.FindAction("DemoRun/Roll", true), "<Gamepad>/buttonWest", "Gamepad"), Is.True);
            Assert.That(HasBinding(asset.FindAction("DemoCombat/Cast2", true), "<Keyboard>/1", "Keyboard&Mouse"), Is.True);
            Assert.That(HasBinding(asset.FindAction("DemoCombat/Cast3", true), "<Keyboard>/2", "Keyboard&Mouse"), Is.True);
            Assert.That(HasBinding(asset.FindAction("DemoCombat/Cast4", true), "<Keyboard>/3", "Keyboard&Mouse"), Is.True);
            Assert.That(HasBinding(asset.FindAction("DemoCombat/Cast5", true), "<Keyboard>/4", "Keyboard&Mouse"), Is.True);
            InputAction plusMove = asset.FindAction("DemoCombat/PlusMove", throwIfNotFound: false);
            Assert.That(plusMove, Is.Not.Null);
            Assert.That(HasBinding(plusMove, "<Keyboard>/leftAlt", "Keyboard&Mouse"), Is.True);
            Assert.That(HasBinding(plusMove, "<Gamepad>/rightShoulder", "Gamepad"), Is.True);
            InputAction combatCapture = asset.FindAction("DemoCombat/CombatCapture", throwIfNotFound: false);
            Assert.That(combatCapture, Is.Not.Null);
            Assert.That(HasBinding(combatCapture, "<Keyboard>/g", "Keyboard&Mouse"), Is.True);
            Assert.That(HasBinding(combatCapture, "<Gamepad>/rightTrigger", "Gamepad"), Is.True);
            InputAction mapAction = asset.FindAction("DemoGlobal/Map", throwIfNotFound: false);
            Assert.That(mapAction, Is.Not.Null);
            Assert.That(HasBinding(mapAction, "<Keyboard>/m", "Keyboard&Mouse"), Is.True);
            Assert.That(HasBinding(mapAction, "<Gamepad>/select", "Gamepad"), Is.True);

            // GD-03: keyboard 3 selects quick-dock track 3; safe-zone chords avoid dpad/left & dpad/right.
            InputAction selectThird = asset.FindAction("DemoRun/SelectThird", throwIfNotFound: false);
            Assert.That(selectThird, Is.Not.Null);
            Assert.That(HasBinding(selectThird, "<Keyboard>/3", "Keyboard&Mouse"), Is.True);

            InputAction creatureBox = asset.FindAction("DemoGlobal/CreatureBox", throwIfNotFound: true);
            Assert.That(HasBinding(creatureBox, "<Gamepad>/select", "Gamepad"), Is.True);
            Assert.That(HasBinding(creatureBox, "<Gamepad>/dpad/left", "Gamepad"), Is.False);

            InputAction starPortal = asset.FindAction("DemoGlobal/StarPortal", throwIfNotFound: true);
            Assert.That(HasBinding(starPortal, "<Gamepad>/leftTrigger", "Gamepad"), Is.True);
            Assert.That(HasBinding(starPortal, "<Gamepad>/dpad/right", "Gamepad"), Is.False);
        }

        private static bool HasBinding(InputAction action, string path, string group)
        {
            for (int i = 0; i < action.bindings.Count; i++)
            {
                InputBinding b = action.bindings[i];
                if (b.effectivePath == path && b.groups.Contains(group))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
