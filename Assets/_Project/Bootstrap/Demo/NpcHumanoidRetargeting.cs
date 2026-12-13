using System;
using System.Collections.Generic;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// PA-25 rev 9: Builds a complete 22-bone Unity Humanoid Avatar (+ Root + 7 official equipment/FX sockets = 30 transforms)
    /// aligned 1-to-1 with <c>characters/_motion_sources/humanoid_motion_library/</c>
    /// (<c>humanoid_male_t_pose.blend</c> 1.79 m &amp; <c>humanoid_female_t_pose.blend</c> 1.66 m,
    /// and <c>complete/humanoid_male_50_actions.blend</c> / <c>complete/humanoid_female_50_actions.blend</c>)
    /// as well as <c>characters/chr_protagonist_yeh_chengxi.glb</c>.
    /// </summary>
    internal static class NpcHumanoidRetargeting
    {
        internal const float FemaleReferenceHeightM = 1.66f;
        internal const float MaleReferenceHeightM = 1.79f;
        internal const string MaleLibraryAssetName = "humanoid_male_50_actions";
        internal const string FemaleLibraryAssetName = "humanoid_female_50_actions";

        /// <summary>
        /// Complete 22 Unity <see cref="HumanTrait.BoneName"/> core bones matching
        /// <c>characters/_motion_sources/humanoid_motion_library</c> (15 mandatory + 7 optional core joints:
        /// Chest, UpperChest, Neck, LeftShoulder, RightShoulder, LeftToes, RightToes).
        /// Paired with the parent <c>Root</c> transform (23 skeleton bones total) for true Root Motion.
        /// </summary>
        internal static readonly string[] HumanoidBoneNames =
        {
            "Hips",
            "LeftUpperLeg",
            "LeftLowerLeg",
            "RightUpperLeg",
            "RightLowerLeg",
            "LeftFoot",
            "RightFoot",
            "Spine",
            "Head",
            "LeftUpperArm",
            "LeftLowerArm",
            "RightUpperArm",
            "RightLowerArm",
            "Chest",
            "Neck",
            "LeftHand",
            "RightHand",
            "UpperChest",
            "LeftShoulder",
            "RightShoulder",
            "LeftToes",
            "RightToes",
        };

        /// <summary>
        /// Seven mandatory character equipment &amp; FX sockets from <c>characters/_prompts/skeleton_actions.md</c>.
        /// </summary>
        internal static readonly string[] OfficialSocketNames =
        {
            "Socket_HandR_Prop",
            "Socket_HandL_Prop",
            "Socket_Head_Armor",
            "Socket_Hands_Armor",
            "Socket_Back_Pack",
            "Socket_Throw",
            "Socket_Head_FX",
        };

        internal static string MotionLibraryAssetName(NpcSex sex) =>
            sex == NpcSex.Female ? FemaleLibraryAssetName : MaleLibraryAssetName;

        internal static float ReferenceHeightMetres(NpcSex sex) =>
            sex == NpcSex.Female ? FemaleReferenceHeightM : MaleReferenceHeightM;

        /// <summary>
        /// Builds a valid Unity Humanoid <see cref="Avatar"/> for <paramref name="root"/> using a clean T-pose
        /// <see cref="HumanDescription"/> matching the official male (1.79 m) or female (1.66 m)
        /// <c>humanoid_motion_library</c> rig hierarchy (<c>Root → Hips → ... → UpperChest/Shoulders/Toes</c>).
        /// </summary>
        internal static Avatar BuildHumanoidAvatar(Transform root, in NpcMeshes.Rig rig)
        {
            if (root == null)
            {
                return null;
            }

            float hipY = math.max(0.2f, rig.Hip.y);
            float hipHalfX = math.max(0.05f, math.abs(rig.HipL.x));
            float thighLen = math.max(0.10f, math.length(rig.KneeL - rig.HipL));
            float shinLen = math.max(0.10f, math.length(rig.AnkleL - rig.KneeL));
            float toeZ = math.max(0.08f, rig.H * 0.068f);

            float spineLen = math.max(0.06f, math.length(rig.Waist - rig.Hip));
            float chestFullLen = math.max(0.08f, math.length(rig.Chest - rig.Waist));
            float chestLen = chestFullLen * 0.54f;
            float upperChestLen = chestFullLen * 0.46f;
            float neckLen = math.max(0.03f, math.length(rig.Neck - rig.Chest));
            float headLen = math.max(0.05f, math.length(rig.Head - rig.Neck));

            float shoulderFullX = math.max(0.08f, math.abs(rig.ShoulderL.x));
            float clavicleX = shoulderFullX * 0.42f;
            float upperArmOffsetX = shoulderFullX - clavicleX;
            float upperArmLen = math.max(0.08f, math.length(rig.ElbowL - rig.ShoulderL));
            float foreArmLen = math.max(0.08f, math.length(rig.HandL - rig.ElbowL));

            var skeleton = new List<SkeletonBone>(24)
            {
                MakeSkeletonBone(root.name, Vector3.zero),
                MakeSkeletonBone("Root", Vector3.zero),
                MakeSkeletonBone("Hips", new Vector3(0f, hipY, 0f)),
                MakeSkeletonBone("LeftUpperLeg", new Vector3(-hipHalfX, 0f, 0f)),
                MakeSkeletonBone("LeftLowerLeg", new Vector3(0f, -thighLen, 0f)),
                MakeSkeletonBone("LeftFoot", new Vector3(0f, -shinLen, 0f)),
                MakeSkeletonBone("LeftToes", new Vector3(0f, -0.02f, toeZ)),
                MakeSkeletonBone("RightUpperLeg", new Vector3(hipHalfX, 0f, 0f)),
                MakeSkeletonBone("RightLowerLeg", new Vector3(0f, -thighLen, 0f)),
                MakeSkeletonBone("RightFoot", new Vector3(0f, -shinLen, 0f)),
                MakeSkeletonBone("RightToes", new Vector3(0f, -0.02f, toeZ)),
                MakeSkeletonBone("Spine", new Vector3(0f, spineLen, 0f)),
                MakeSkeletonBone("Chest", new Vector3(0f, chestLen, 0f)),
                MakeSkeletonBone("UpperChest", new Vector3(0f, upperChestLen, 0f)),
                MakeSkeletonBone("Neck", new Vector3(0f, neckLen, 0f)),
                MakeSkeletonBone("Head", new Vector3(0f, headLen, 0f)),
                // Strict T-pose clavicles & horizontal arms along -X (Left) and +X (Right)
                MakeSkeletonBone("LeftShoulder", new Vector3(-clavicleX, 0f, 0f)),
                MakeSkeletonBone("LeftUpperArm", new Vector3(-upperArmOffsetX, 0f, 0f)),
                MakeSkeletonBone("LeftLowerArm", new Vector3(-upperArmLen, 0f, 0f)),
                MakeSkeletonBone("LeftHand", new Vector3(-foreArmLen, 0f, 0f)),
                MakeSkeletonBone("RightShoulder", new Vector3(clavicleX, 0f, 0f)),
                MakeSkeletonBone("RightUpperArm", new Vector3(upperArmOffsetX, 0f, 0f)),
                MakeSkeletonBone("RightLowerArm", new Vector3(upperArmLen, 0f, 0f)),
                MakeSkeletonBone("RightHand", new Vector3(foreArmLen, 0f, 0f)),
            };

            var human = new HumanBone[HumanoidBoneNames.Length];
            for (int i = 0; i < HumanoidBoneNames.Length; i++)
            {
                string boneName = HumanoidBoneNames[i];
                human[i] = new HumanBone
                {
                    boneName = boneName,
                    humanName = boneName,
                    limit = new HumanLimit { useDefaultValues = true },
                };
            }

            var desc = new HumanDescription
            {
                human = human,
                skeleton = skeleton.ToArray(),
                upperArmTwist = 0.5f,
                lowerArmTwist = 0.5f,
                upperLegTwist = 0.5f,
                lowerLegTwist = 0.5f,
                armStretch = 0.05f,
                legStretch = 0.05f,
                feetSpacing = 0f,
                hasTranslationDoF = false,
            };

            Avatar avatar = AvatarBuilder.BuildHumanAvatar(root.gameObject, desc);
            if (avatar != null)
            {
                avatar.name = $"NpcHumanoid23Avatar_{root.name}";
            }

            return avatar;
        }

        /// <summary>
        /// Selects the gender-matched 50-action library (<c>humanoid_male_50_actions</c> vs
        /// <c>humanoid_female_50_actions</c>), falling back cleanly if only one dictionary is provided.
        /// </summary>
        internal static IReadOnlyDictionary<string, AnimationClip> SelectGenderedClipLibrary(
            NpcSex sex,
            IReadOnlyDictionary<string, AnimationClip> maleClips,
            IReadOnlyDictionary<string, AnimationClip> femaleClips)
        {
            if (sex == NpcSex.Female)
            {
                return femaleClips ?? maleClips;
            }

            return maleClips ?? femaleClips;
        }

        /// <summary>
        /// Attaches (or reuses) a Unity <see cref="Animator"/> on <paramref name="root"/>, binds the built
        /// 22-bone Humanoid <see cref="Avatar"/>, and assigns a gender-matched <see cref="RuntimeAnimatorController"/>
        /// sourced from <c>humanoid_male_50_actions.blend</c> or <c>humanoid_female_50_actions.blend</c>.
        /// </summary>
        internal static Animator AttachGenderedRetargetingAnimator(
            Transform root,
            ResidentStride stride,
            RuntimeAnimatorController maleController,
            RuntimeAnimatorController femaleController,
            bool applyRootMotion = false)
        {
            if (stride == null)
            {
                return null;
            }

            RuntimeAnimatorController chosen = stride.Sex == NpcSex.Female
                ? (femaleController != null ? femaleController : maleController)
                : (maleController != null ? maleController : femaleController);
            return AttachProtagonistRetargetingAnimator(root, stride, chosen, applyRootMotion);
        }

        /// <summary>
        /// Backward-compatible single-controller attachment helper for <see cref="ResidentStride"/>.
        /// </summary>
        internal static Animator AttachProtagonistRetargetingAnimator(
            Transform root,
            ResidentStride stride,
            RuntimeAnimatorController controller = null,
            bool applyRootMotion = false)
        {
            if (root == null || stride == null || stride.HumanoidAvatar == null || !stride.HumanoidAvatar.isValid)
            {
                return null;
            }

            Animator animator = root.GetComponent<Animator>();
            if (animator == null)
            {
                animator = root.gameObject.AddComponent<Animator>();
            }

            animator.avatar = stride.HumanoidAvatar;
            animator.applyRootMotion = applyRootMotion;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            if (controller != null)
            {
                animator.runtimeAnimatorController = controller;
                stride.UseHumanoidAnimator = true;
            }

            return animator;
        }

        /// <summary>
        /// Filters a 50-action <c>humanoid_motion_library</c> clip dictionary by <see cref="NpcSkeletonProfile"/>:
        /// <list type="bullet">
        /// <item><c>CivilianProfession</c>: 24 Universal + 10 Profession/Life = 34 clips.</item>
        /// <item><c>AmateurCombat</c> / <c>VillainCombat</c>: 24 Universal + 16 Combat (+ optional 10 Life) = 40–50 clips.</item>
        /// </list>
        /// </summary>
        internal static Dictionary<string, AnimationClip> FilterClipsForProfile(
            IReadOnlyDictionary<string, AnimationClip> libraryClips,
            NpcSkeletonProfile profile,
            bool includeLifeActionsForCombat = false)
        {
            var result = new Dictionary<string, AnimationClip>(50, StringComparer.Ordinal);
            if (libraryClips == null)
            {
                return result;
            }

            AddMatching(libraryClips, ResidentStride.UniversalClipManifest, result);
            if (profile == NpcSkeletonProfile.CivilianProfession || includeLifeActionsForCombat)
            {
                AddMatching(libraryClips, ResidentStride.ProfessionLifeClipManifest, result);
            }

            if (profile != NpcSkeletonProfile.CivilianProfession)
            {
                AddMatching(libraryClips, ResidentStride.CombatClipManifest, result);
            }

            return result;
        }

        /// <summary>
        /// Backward-compatible alias for rev 8 callers.
        /// </summary>
        internal static Dictionary<string, AnimationClip> FilterProtagonistClipsForProfile(
            IReadOnlyDictionary<string, AnimationClip> protagonistClips,
            NpcSkeletonProfile profile) =>
            FilterClipsForProfile(protagonistClips, profile, includeLifeActionsForCombat: false);

        private static void AddMatching(
            IReadOnlyDictionary<string, AnimationClip> source,
            string[] names,
            Dictionary<string, AnimationClip> destination)
        {
            for (int i = 0; i < names.Length; i++)
            {
                string name = names[i];
                if (source.TryGetValue(name, out AnimationClip clip) && clip != null)
                {
                    destination[name] = clip;
                }
            }
        }

        private static SkeletonBone MakeSkeletonBone(string name, Vector3 position)
        {
            return new SkeletonBone
            {
                name = name,
                position = position,
                rotation = Quaternion.identity,
                scale = Vector3.one,
            };
        }
    }
}
