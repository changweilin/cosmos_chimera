using System.Collections.Generic;
using System.Linq;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Core.Contracts;
using Cosmimera.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Cosmimera.Bootstrap.Tests.EditMode
{
    public sealed class CharacterModelTableTests
    {
        [Test]
        public void TryFind_returns_registered_entry_and_rejects_missing_or_empty()
        {
            var table = ScriptableObject.CreateInstance<CharacterModelTable>();
            var dummyPrefab = new GameObject("DummyChar");
            try
            {
                table.SetEntries(new List<CharacterModelEntry>
                {
                    new CharacterModelEntry("chr_amemori_sumiha", "雨森澄羽", dummyPrefab, null, true, "task-1"),
                });

                Assert.That(table.TryFind("chr_amemori_sumiha", out CharacterModelEntry found), Is.True);
                Assert.That(found.displayName, Is.EqualTo("雨森澄羽"));
                Assert.That(found.isProvisional, Is.True);
                Assert.That(table.FindPrefab("chr_amemori_sumiha"), Is.SameAs(dummyPrefab));

                Assert.That(table.TryFind("chr_missing", out _), Is.False);
                Assert.That(table.FindPrefab("chr_missing"), Is.Null);
                Assert.That(table.TryFind(string.Empty, out _), Is.False);
                Assert.That(table.TryFind(null, out _), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(dummyPrefab);
                Object.DestroyImmediate(table);
            }
        }

        [Test]
        public void CharacterAnimatorDriver_Configure_enforces_non_null_contracts()
        {
            var go = new GameObject("DriverTest");
            var body = go.AddComponent<Rigidbody>();
            var col = go.AddComponent<CapsuleCollider>();
            var character = go.AddComponent<SphericalCharacter>();
            var animator = go.AddComponent<Animator>();
            var driver = go.AddComponent<CharacterAnimatorDriver>();

            try
            {
                Assert.Throws<ContractException>(() => driver.Configure(null, animator));
                Assert.Throws<ContractException>(() => driver.Configure(character, null));
                Assert.DoesNotThrow(() => driver.Configure(character, animator));
                Assert.DoesNotThrow(() => driver.SetWeaponAnimGroup(1));
                Assert.DoesNotThrow(() => driver.SetWeaponType(2));
                Assert.DoesNotThrow(() => driver.TriggerBlockAttack());
                Assert.DoesNotThrow(() => driver.SetTalking(true));
                Assert.DoesNotThrow(() => driver.TriggerTalkGesture());
                Assert.DoesNotThrow(() => driver.SetBackpackOpen(true));
                Assert.DoesNotThrow(() => driver.SetDowned(false));
                Assert.DoesNotThrow(() => driver.SetUnscaledAnimation(true));
                Assert.DoesNotThrow(() => driver.SetUnscaledAnimation(false));
                Assert.DoesNotThrow(() => driver.SetVesselKind(1));
                Assert.DoesNotThrow(() => driver.TriggerUseItemOther());
                Assert.DoesNotThrow(() => driver.TriggerHitReact());
                Assert.DoesNotThrow(() => driver.TriggerSummon());
                Assert.DoesNotThrow(() => driver.TriggerRecall());
                Assert.DoesNotThrow(() => driver.TriggerCommandPoint());
                Assert.DoesNotThrow(() => driver.TriggerCommandAttack());
                Assert.DoesNotThrow(() => driver.TriggerCommandRecall());
                Assert.DoesNotThrow(() => driver.TriggerFieldDeploy());
                Assert.DoesNotThrow(() => driver.TriggerPet(2));
                Assert.DoesNotThrow(() => driver.TriggerVictory());
                Assert.DoesNotThrow(() => driver.TriggerDefeated());
                Assert.DoesNotThrow(() => driver.TriggerGetUp());
                // Keep unused locals referenced cleanly.
                Assert.That(body != null && col != null, Is.True);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Registered_provisional_prefabs_have_renderer_and_animator()
        {
            var table = AssetDatabase.LoadAssetAtPath<CharacterModelTable>(
                CharacterModelTableBuilder.TableAssetPath);
            Assert.That(table, Is.Not.Null);
            Assert.That(table.Entries, Is.Not.Empty);

            foreach (CharacterModelEntry entry in table.Entries)
            {
                Assert.That(entry.prefab, Is.Not.Null, $"Prefab missing for {entry.id}");
                Assert.That(entry.prefab.GetComponentsInChildren<Renderer>(true), Is.Not.Empty,
                    $"No Renderer found on {entry.id} prefab");
                Animator animator = entry.prefab.GetComponentInChildren<Animator>(true);
                Assert.That(animator, Is.Not.Null, $"No Animator found on {entry.id} prefab");
                Assert.That(animator.runtimeAnimatorController, Is.Not.Null,
                    $"No RuntimeAnimatorController assigned on {entry.id} prefab");
            }
        }

        [Test]
        public void Registered_character_controllers_wire_all_humanoid_action_states_and_parameters()
        {
            var table = AssetDatabase.LoadAssetAtPath<CharacterModelTable>(
                CharacterModelTableBuilder.TableAssetPath);
            Assert.That(table, Is.Not.Null);
            Assert.That(table.Entries.Count, Is.EqualTo(3));

            string[] requiredParameters =
            {
                "Speed", "IsGrounded", "IsCrouching", "InCombat", "IsBlocking", "IsRolling",
                "IsStaggered", "IsGuardBroken", "IsGliding", "IsTalking", "IsBackpackOpen", "IsDowned",
                "WeaponAnimGroup", "WeaponType", "VesselKind", "PetSize",
                "Attack", "BlockAttack", "MoveSetSwitch", "StandUp", "CrouchJump",
                "UseItem", "UseItemOther", "ThrowCapture", "TalkGesture", "HitReact",
                "Summon", "Recall", "CommandPoint", "CommandAttack", "CommandRecall",
                "FieldDeploy", "Pet", "Victory", "Defeated", "GetUp",
            };

            string[] requiredStates =
            {
                "Idle", "Walk", "Run", "CrouchIdle", "CrouchMove", "Jump", "CrouchJump",
                "RollDodge", "Block", "GuardBroken", "Knockdown", "GetUp",
                "TalkIdle", "TalkGesture", "BackpackOpen",
                "Attack", "BlockAttack", "MoveSetSwitch", "StandUp", "HitReact",
                "Summon", "Recall", "CommandPoint", "CommandAttack", "CommandRecall",
                "FieldDeploy", "UseItemSelf", "UseItemOther",
                "ThrowCard", "ThrowBead", "ThrowCube",
                "PetXS", "PetS", "PetM", "PetL", "PetXL",
                "Victory", "Defeated",
            };

            foreach (CharacterModelEntry entry in table.Entries)
            {
                var controller = entry.animatorController as AnimatorController;
                Assert.That(controller, Is.Not.Null, $"Expected AnimatorController for {entry.id}");

                var paramNames = new HashSet<string>(controller.parameters.Select(p => p.name));
                foreach (string p in requiredParameters)
                {
                    Assert.That(paramNames.Contains(p), Is.True, $"{entry.id} missing parameter {p}");
                }

                AnimatorStateMachine sm = controller.layers[0].stateMachine;
                var statesByName = new Dictionary<string, AnimatorState>();
                foreach (ChildAnimatorState child in sm.states)
                {
                    statesByName[child.state.name] = child.state;
                }

                foreach (string stateName in requiredStates)
                {
                    Assert.That(statesByName.TryGetValue(stateName, out AnimatorState state), Is.True,
                        $"{entry.id} missing state {stateName}");
                    var clip = state.motion as AnimationClip;
                    Assert.That(clip, Is.Not.Null, $"{entry.id} state {stateName} has null clip");
                    Assert.That(clip.legacy, Is.False, $"{entry.id} state {stateName} clip '{clip.name}' must not be legacy");
                    Assert.That(clip.isHumanMotion, Is.True,
                        $"{entry.id} state {stateName} clip '{clip.name}' must be Humanoid motion");
                }
            }
        }
    }
}
