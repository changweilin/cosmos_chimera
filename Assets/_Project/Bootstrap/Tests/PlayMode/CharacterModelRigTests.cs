using System.Collections;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Planet;
using Cosmimera.Player;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Cosmimera.Bootstrap.Tests.PlayMode
{
    public sealed class CharacterModelRigTests
    {
        [UnityTest]
        public IEnumerator PlanetRig_keeps_camera_in_front_of_a_cliff()
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            var cliff = new GameObject("Cliff");
            PlanetRig rig = null;
            try
            {
                var config = new PlanetConfig(320f, float3.zero);
                var up = new float3(1f, 0f, 0f);
                rig = PlanetRig.Build(config, new PlanetHeight(42u, 4f, 0.02f, 3), up, mat);
                for (int i = 0; i < 5; i++) yield return null;
                Vector3 eye = rig.Character.transform.position + (Vector3)up * 1.6f;
                Vector3 arm = rig.Camera.transform.position - eye;
                Assert.That(arm.magnitude, Is.GreaterThan(3f));
                cliff.transform.SetPositionAndRotation(eye + arm * 0.6f, Quaternion.LookRotation(arm, up));
                cliff.AddComponent<BoxCollider>().size = new Vector3(8f, 8f, 0.4f);
                Physics.SyncTransforms();
                for (int i = 0; i < 3; i++) yield return null;
                float distance = Vector3.Dot(rig.Camera.transform.position - eye, arm.normalized);
                Assert.That(distance, Is.InRange(0.5f, arm.magnitude * 0.6f - 0.2f));
            }
            finally
            {
                rig?.Dispose();
                Object.Destroy(cliff);
                Object.Destroy(mat);
            }
        }

        [UnityTest]
        public IEnumerator PlanetRig_Build_with_character_prefab_attaches_driver_and_strips_visual_colliders()
        {
            var prefab = new GameObject("MockProvisionalChar");
            var modelChild = new GameObject("Model");
            modelChild.transform.SetParent(prefab.transform, false);
            modelChild.AddComponent<BoxCollider>();
            modelChild.AddComponent<Animator>();

            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            var config = new PlanetConfig(320f, float3.zero);
            var height = new PlanetHeight(42u, 4f, 0.02f, 3);
            PlanetRig rig = null;

            try
            {
                rig = PlanetRig.Build(config, height, new float3(0f, 1f, 0f), mat, null, prefab);
                yield return null; // allow Destroy on stripped visual collider to process

                Transform player = rig.Character.transform;
                Transform spawnedVisual = player.Find("MockProvisionalChar");
                Assert.That(spawnedVisual, Is.Not.Null);
                Assert.That(spawnedVisual.GetComponentsInChildren<Collider>(true), Is.Empty);
                Assert.That(player.GetComponent<CharacterAnimatorDriver>(), Is.Not.Null);
                Assert.That(player.GetComponent<CapsuleCollider>(), Is.Not.Null);
                Assert.That(Shader.GetGlobalFloat("_CosmiPoolPoseValid"), Is.Zero);
            }
            finally
            {
                rig?.Dispose();
                Object.DestroyImmediate(prefab);
                Object.DestroyImmediate(mat);
            }
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator Registered_character_prefabs_animate_humanoid_bones_across_locomotion_crouch_roll_talk_and_combat()
        {
            var table = AssetDatabase.LoadAssetAtPath<CharacterModelTable>(CharacterModelTableBuilder.TableAssetPath);
            Assert.That(table, Is.Not.Null);
            Assert.That(table.Entries.Count, Is.EqualTo(3));

            foreach (CharacterModelEntry entry in table.Entries)
            {
                GameObject instance = Object.Instantiate(entry.prefab);
                try
                {
                    Animator anim = instance.GetComponentInChildren<Animator>();
                    Assert.That(anim, Is.Not.Null, entry.id);
                    Assert.That(anim.avatar, Is.Not.Null, entry.id);
                    Assert.That(anim.avatar.isValid, Is.True, entry.id);
                    Assert.That(anim.avatar.isHuman, Is.True, entry.id);
                    anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                    Transform hips = anim.GetBoneTransform(HumanBodyBones.Hips);
                    Transform spine = anim.GetBoneTransform(HumanBodyBones.Spine);
                    Transform leftArm = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                    Transform rightArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
                    Transform leftLeg = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                    Assert.That(hips != null && spine != null && leftArm != null && rightArm != null && leftLeg != null,
                        Is.True, $"{entry.id} missing Humanoid bones");

                    Quaternion bindSpine = spine.localRotation;
                    Quaternion bindLeftArm = leftArm.localRotation;

                    anim.SetBool("IsGrounded", true);
                    anim.SetFloat("Speed", 0f);
                    StepAnimator(anim, 8);
                    Assert.That(anim.GetCurrentAnimatorStateInfo(0).IsName("Idle"), Is.True, $"{entry.id} Idle");
                    Assert.That(Quaternion.Angle(bindLeftArm, leftArm.localRotation), Is.GreaterThan(5f),
                        $"{entry.id} Idle should pose arms away from T-pose");

                    anim.SetFloat("Speed", 3.0f);
                    StepAnimator(anim, 10);
                    Assert.That(anim.GetCurrentAnimatorStateInfo(0).IsName("Walk"), Is.True, $"{entry.id} Walk");

                    anim.SetFloat("Speed", 7.0f);
                    StepAnimator(anim, 10);
                    Assert.That(anim.GetCurrentAnimatorStateInfo(0).IsName("Run"), Is.True, $"{entry.id} Run");
                    Assert.That(Quaternion.Angle(bindSpine, spine.localRotation), Is.GreaterThan(2f),
                        $"{entry.id} Run should tilt spine");

                    anim.SetFloat("Speed", 0f);
                    anim.SetBool("IsCrouching", true);
                    StepAnimator(anim, 10);
                    Assert.That(anim.GetCurrentAnimatorStateInfo(0).IsName("CrouchIdle"), Is.True, $"{entry.id} CrouchIdle");
                    Quaternion crouchLeg = leftLeg.localRotation;

                    anim.SetBool("IsCrouching", false);
                    anim.SetBool("IsGrounded", false);
                    StepAnimator(anim, 8);
                    Assert.That(anim.GetCurrentAnimatorStateInfo(0).IsName("Jump"), Is.True, $"{entry.id} Jump");

                    anim.SetBool("IsGrounded", true);
                    anim.SetBool("IsRolling", true);
                    StepAnimator(anim, 8);
                    Assert.That(anim.GetCurrentAnimatorStateInfo(0).IsName("RollDodge"), Is.True, $"{entry.id} RollDodge");

                    anim.SetBool("IsRolling", false);
                    anim.SetBool("IsTalking", true);
                    StepAnimator(anim, 12);
                    Assert.That(anim.GetCurrentAnimatorStateInfo(0).IsName("TalkIdle"), Is.True, $"{entry.id} TalkIdle");

                    anim.SetBool("IsTalking", false);
                    anim.SetBool("IsBlocking", true);
                    StepAnimator(anim, 8);
                    Assert.That(anim.GetCurrentAnimatorStateInfo(0).IsName("Block"), Is.True, $"{entry.id} Block");

                    anim.SetBool("IsBlocking", false);
                    StepAnimator(anim, 8);
                    anim.SetTrigger("Attack");
                    StepAnimator(anim, 6);
                    Assert.That(anim.GetCurrentAnimatorStateInfo(0).IsName("Attack"), Is.True, $"{entry.id} Attack");
                    Assert.That(Quaternion.Angle(crouchLeg, leftLeg.localRotation), Is.GreaterThan(2f),
                        $"{entry.id} pose should differ between crouch and standing attack");
                }
                finally
                {
                    Object.DestroyImmediate(instance);
                }

                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator PlanetRig_Build_with_real_acg_prefab_wires_spring_bones_and_humanoid_driver()
        {
            var table = AssetDatabase.LoadAssetAtPath<CharacterModelTable>(CharacterModelTableBuilder.TableAssetPath);
            Assert.That(table, Is.Not.Null);
            GameObject prefab = table.FindPrefab("chr_amemori_sumiha");
            Assert.That(prefab, Is.Not.Null);

            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            var config = new PlanetConfig(320f, float3.zero);
            var height = new PlanetHeight(42u, 4f, 0.02f, 3);
            PlanetRig rig = null;

            try
            {
                rig = PlanetRig.Build(config, height, new float3(0f, 1f, 0f), mat, null, prefab);
                yield return null;

                Transform player = rig.Character.transform;
                Assert.That(player.GetComponent<CharacterAnimatorDriver>(), Is.Not.Null);
                Assert.That(Shader.GetGlobalFloat("_CosmiPoolPoseValid"), Is.EqualTo(1f));
                Vector4[] pose = Shader.GetGlobalVectorArray("_CosmiPoolPose");
                var animator = player.GetComponentInChildren<Animator>();
                Assert.That(pose.Length, Is.EqualTo(19));
                var toe = animator.GetBoneTransform(HumanBodyBones.LeftToes);
                var finger = animator.GetBoneTransform(HumanBodyBones.RightMiddleIntermediate);
                Assert.That((Vector3)pose[17], Is.EqualTo(toe ? toe.position : (Vector3)pose[11]));
                Assert.That((Vector3)pose[16], Is.EqualTo(finger ? finger.position : (Vector3)pose[8]));
                Assert.That((Vector3)pose[5], Is.EqualTo(animator.GetBoneTransform(HumanBodyBones.LeftHand).position));
                player.GetComponent<CharacterAnimatorDriver>().enabled = false;
                Assert.That(Shader.GetGlobalFloat("_CosmiPoolPoseValid"), Is.Zero);
                SpringBones springs = player.GetComponentInChildren<SpringBones>(true);
                Assert.That(springs, Is.Not.Null);
                springs.Simulate(1f / 60f);
                Assert.That(springs.Gravity.sqrMagnitude, Is.GreaterThan(10f), "SpringBones must receive planet gravity");
            }
            finally
            {
                rig?.Dispose();
                Object.DestroyImmediate(mat);
            }
        }

        private static void StepAnimator(Animator anim, int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                anim.Update(1f / 30f);
            }
        }
#endif
    }
}
