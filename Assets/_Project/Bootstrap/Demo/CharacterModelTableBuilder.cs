#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Builds provisional character AnimatorControllers, prefabs, and <see cref="CharacterModelTable"/>
    /// from <c>Assets/_Project/Art/Characters/</c>.
    /// </summary>
    public static class CharacterModelTableBuilder
    {
        public const string CharactersDirectory = "Assets/_Project/Art/Characters";
        public const string TableAssetPath = "Assets/_Project/Art/Characters/CharacterModelTable.asset";

        private static readonly HashSet<string> LoopingClipNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "chr_idle",
            "chr_walk",
            "chr_run",
            "chr_sneak_idle",
            "chr_sneak_move",
            "chr_talk_idle",
        };

        /// <summary>Rebuilds all provisional character controllers, prefabs, and the CharacterModelTable asset.</summary>
        /// <remarks>Pre: editor only. Post: CharacterModelTable.asset updated. Side effects: writes assets and reimports looping clips if needed.</remarks>
        [MenuItem("COSMIMERA/Build Provisional Character Assets")]
        public static void Build()
        {
            if (!Directory.Exists(CharactersDirectory))
            {
                Debug.LogWarning($"[CharacterModelTableBuilder] Directory not found: {CharactersDirectory}");
                return;
            }

            AssetDatabase.Refresh();

            var entries = new List<CharacterModelEntry>();
            string[] charDirs = Directory.GetDirectories(CharactersDirectory);
            Array.Sort(charDirs, StringComparer.Ordinal);

            foreach (string dir in charDirs)
            {
                string charId = Path.GetFileName(dir);
                if (string.IsNullOrEmpty(charId) || charId.StartsWith(".", StringComparison.Ordinal))
                {
                    continue;
                }

                string assetDir = dir.Replace('\\', '/');
                string glbPath = $"{assetDir}/Model/{charId}.glb";
                string acgPath = $"{assetDir}/ACG/{charId}_acg.fbx";
                string fbxPath = $"{assetDir}/Model/{charId}.fbx";
                string modelPath = File.Exists(glbPath) ? glbPath
                    : File.Exists(acgPath) ? acgPath
                    : fbxPath;
                if (modelPath.EndsWith(".glb", StringComparison.OrdinalIgnoreCase))
                {
                    EnsureGltfMecanim(modelPath);
                }

                GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
                if (modelAsset == null && modelPath != fbxPath)
                {
                    modelPath = fbxPath;
                    modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
                }

                if (modelAsset == null)
                {
                    continue;
                }

                ReadMetadata(assetDir, charId, out string displayName, out string sourceTaskId, out bool flipForward);
                EnsureHumanAnimationImports(assetDir, charId);

                AnimatorController controller = BuildController(assetDir, charId, modelPath);
                GameObject prefab = BuildPrefab(assetDir, charId, modelAsset, controller, flipForward);

                bool usesFinalAcg = string.Equals(modelPath, acgPath, StringComparison.OrdinalIgnoreCase);
                entries.Add(new CharacterModelEntry(
                    charId,
                    displayName,
                    prefab,
                    controller,
                    isProvisional: !usesFinalAcg,
                    sourceTaskId));
            }

            var table = AssetDatabase.LoadAssetAtPath<CharacterModelTable>(TableAssetPath);
            if (table == null)
            {
                table = ScriptableObject.CreateInstance<CharacterModelTable>();
                table.SetEntries(entries);
                AssetDatabase.CreateAsset(table, TableAssetPath);
            }
            else
            {
                table.SetEntries(entries);
                EditorUtility.SetDirty(table);
            }

            AssetDatabase.SaveAssets();
            int provisionalCount = entries.FindAll(e => e.isProvisional).Count;
            Debug.Log($"[CharacterModelTableBuilder] Updated {TableAssetPath} with {entries.Count} characters ({provisionalCount} provisional).");
        }

        private static void ReadMetadata(string assetDir, string charId,
            out string displayName, out string sourceTaskId, out bool flipForward)
        {
            displayName = charId;
            sourceTaskId = string.Empty;
            flipForward = false;

            string rigSpecPath = $"{assetDir}/Model/rig_spec.json";
            if (File.Exists(rigSpecPath))
            {
                JObject rig = JObject.Parse(File.ReadAllText(rigSpecPath));
                string zh = rig.Value<string>("character_name_zh");
                if (!string.IsNullOrEmpty(zh))
                {
                    displayName = zh;
                }

                string forward = rig["coordinate_system"]?.Value<string>("forward_axis");
                flipForward = string.Equals(forward, "-Z", StringComparison.OrdinalIgnoreCase);
            }

            string manifestPath = $"{assetDir}/manifest.json";
            if (File.Exists(manifestPath))
            {
                JObject manifest = JObject.Parse(File.ReadAllText(manifestPath));
                sourceTaskId = manifest.Value<string>("task_id") ?? string.Empty;
            }
        }

        private static void EnsureHumanAnimationImports(string assetDir, string charId)
        {
            string modelFbxPath = $"{assetDir}/Model/{charId}.fbx";
            if (File.Exists(modelFbxPath) && AssetImporter.GetAtPath(modelFbxPath) is ModelImporter modelImporter)
            {
                if (modelImporter.animationType != ModelImporterAnimationType.Human ||
                    modelImporter.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
                {
                    modelImporter.animationType = ModelImporterAnimationType.Human;
                    modelImporter.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                    modelImporter.SaveAndReimport();
                }
            }

            Avatar sourceAvatar = AssetDatabase.LoadAssetAtPath<Avatar>(modelFbxPath);
            if (sourceAvatar != null && (!sourceAvatar.isValid || !sourceAvatar.isHuman))
            {
                sourceAvatar = null;
            }

            string animDir = $"{assetDir}/Anim";
            if (!Directory.Exists(animDir))
            {
                return;
            }

            string[] fbxFiles = Directory.GetFiles(animDir, "*.fbx", SearchOption.TopDirectoryOnly);
            Array.Sort(fbxFiles, StringComparer.Ordinal);
            foreach (string rawPath in fbxFiles)
            {
                string fbxPath = rawPath.Replace('\\', '/');
                string clipName = Path.GetFileNameWithoutExtension(fbxPath);
                bool isLooping = LoopingClipNames.Contains(clipName);
                var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
                if (importer == null)
                {
                    continue;
                }

                bool importerChanged = false;
                ModelImporterAvatarSetup targetSetup = sourceAvatar != null
                    ? ModelImporterAvatarSetup.CopyFromOther
                    : ModelImporterAvatarSetup.CreateFromThisModel;
                if (importer.animationType != ModelImporterAnimationType.Human)
                {
                    importer.animationType = ModelImporterAnimationType.Human;
                    importerChanged = true;
                }

                if (importer.avatarSetup != targetSetup)
                {
                    importer.avatarSetup = targetSetup;
                    importerChanged = true;
                }

                Avatar targetAvatar = sourceAvatar != null ? sourceAvatar : null;
                if (importer.sourceAvatar != targetAvatar)
                {
                    importer.sourceAvatar = targetAvatar;
                    importerChanged = true;
                }

                if (!importer.importAnimation)
                {
                    importer.importAnimation = true;
                    importerChanged = true;
                }

                if (importer.materialImportMode != ModelImporterMaterialImportMode.None)
                {
                    importer.materialImportMode = ModelImporterMaterialImportMode.None;
                    importerChanged = true;
                }

                if (importerChanged)
                {
                    importer.SaveAndReimport();
                }

                ModelImporterClipAnimation[] clips = importer.clipAnimations;
                if (clips == null || clips.Length == 0)
                {
                    clips = importer.defaultClipAnimations;
                }

                bool clipChanged = clips != null && clips.Length > 0 && importer.clipAnimations.Length == 0;
                if (clips != null)
                {
                    for (int i = 0; i < clips.Length; i++)
                    {
                        if (i == 0 && !string.Equals(clips[i].name, clipName, StringComparison.Ordinal))
                        {
                            clips[i].name = clipName;
                            clipChanged = true;
                        }
                        if (clips[i].loopTime != isLooping)
                        {
                            clips[i].loopTime = isLooping;
                            clipChanged = true;
                        }
                        if (!clips[i].lockRootRotation) { clips[i].lockRootRotation = true; clipChanged = true; }
                        if (!clips[i].lockRootHeightY) { clips[i].lockRootHeightY = true; clipChanged = true; }
                        if (!clips[i].lockRootPositionXZ) { clips[i].lockRootPositionXZ = true; clipChanged = true; }
                        if (!clips[i].keepOriginalOrientation) { clips[i].keepOriginalOrientation = true; clipChanged = true; }
                        if (!clips[i].keepOriginalPositionY) { clips[i].keepOriginalPositionY = true; clipChanged = true; }
                        if (!clips[i].keepOriginalPositionXZ) { clips[i].keepOriginalPositionXZ = true; clipChanged = true; }
                    }
                }

                if (clipChanged)
                {
                    importer.clipAnimations = clips;
                    importer.SaveAndReimport();
                }

                AnimationClip loaded = LoadClip(fbxPath);
                if ((loaded == null || !loaded.isHumanMotion) && targetSetup == ModelImporterAvatarSetup.CopyFromOther)
                {
                    importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                    importer.sourceAvatar = null;
                    importer.SaveAndReimport();
                    loaded = LoadClip(fbxPath);
                }

                if (loaded == null || !loaded.isHumanMotion)
                {
                    Debug.LogError($"[CharacterModelTableBuilder] Clip '{fbxPath}' failed Humanoid import (isHumanMotion={loaded != null && loaded.isHumanMotion}).");
                }
            }
        }

        private static void EnsureGltfMecanim(string glbPath)
        {
            AssetImporter importer = AssetImporter.GetAtPath(glbPath);
            if (importer == null)
            {
                return;
            }

            // glTFast defaults to Legacy Animation; AnimatorController requires Mecanim (non-legacy) clips.
            var so = new SerializedObject(importer);
            SerializedProperty animProp = so.FindProperty("importSettings.animationMethod");
            if (animProp == null || animProp.propertyType != SerializedPropertyType.Enum)
            {
                return;
            }

            int mecanimIndex = Array.IndexOf(animProp.enumNames, "Mecanim");
            if (mecanimIndex >= 0 && animProp.enumValueIndex != mecanimIndex)
            {
                animProp.enumValueIndex = mecanimIndex;
                so.ApplyModifiedPropertiesWithoutUndo();
                importer.SaveAndReimport();
            }
        }

        private static AnimatorController BuildController(string assetDir, string charId, string modelPath)
        {
            string controllerPath = $"{assetDir}/Anim/{charId}.controller";
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (controller == null)
            {
                controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            }
            else
            {
                // Clear existing parameters and base layer states so rebuilds stay idempotent.
                while (controller.parameters.Length > 0)
                {
                    controller.RemoveParameter(0);
                }

                AnimatorStateMachine sm = controller.layers[0].stateMachine;
                foreach (ChildAnimatorState child in sm.states)
                {
                    sm.RemoveState(child.state);
                }

                foreach (AnimatorStateTransition t in sm.anyStateTransitions)
                {
                    sm.RemoveAnyStateTransition(t);
                }
            }

            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("IsGrounded", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsCrouching", AnimatorControllerParameterType.Bool);
            controller.AddParameter("InCombat", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsBlocking", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsRolling", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsStaggered", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsGuardBroken", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsGliding", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsTalking", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsBackpackOpen", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsDowned", AnimatorControllerParameterType.Bool);

            controller.AddParameter("WeaponAnimGroup", AnimatorControllerParameterType.Int);
            controller.AddParameter("WeaponType", AnimatorControllerParameterType.Int);
            controller.AddParameter("VesselKind", AnimatorControllerParameterType.Int);
            controller.AddParameter("PetSize", AnimatorControllerParameterType.Int);

            controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("BlockAttack", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("MoveSetSwitch", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("StandUp", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("CrouchJump", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("UseItem", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("UseItemOther", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("ThrowCapture", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("TalkGesture", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("HitReact", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Summon", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Recall", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("CommandPoint", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("CommandAttack", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("CommandRecall", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("FieldDeploy", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Pet", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Victory", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Defeated", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("GetUp", AnimatorControllerParameterType.Trigger);

            AnimatorStateMachine rootSm = controller.layers[0].stateMachine;

            AnimationClip idleClip = LoadCharacterClip(assetDir, modelPath, "chr_idle", null);
            AnimationClip walkClip = LoadCharacterClip(assetDir, modelPath, "chr_walk", idleClip);
            AnimationClip runClip = LoadCharacterClip(assetDir, modelPath, "chr_run", walkClip);
            AnimationClip sneakIdleClip = LoadCharacterClip(assetDir, modelPath, "chr_sneak_idle", idleClip);
            AnimationClip sneakMoveClip = LoadCharacterClip(assetDir, modelPath, "chr_sneak_move", sneakIdleClip);
            AnimationClip jumpClip = LoadCharacterClip(assetDir, modelPath, "chr_jump", idleClip);
            AnimationClip crouchJumpClip = LoadCharacterClip(assetDir, modelPath, "chr_crouch_jump", jumpClip);
            AnimationClip rollClip = LoadCharacterClip(assetDir, modelPath, "chr_roll_dodge", idleClip);
            AnimationClip blockClip = LoadCharacterClip(assetDir, modelPath, "chr_block", idleClip);
            AnimationClip hitReactClip = LoadCharacterClip(assetDir, modelPath, "chr_hit_react", idleClip);
            AnimationClip knockdownClip = LoadCharacterClip(assetDir, modelPath, "chr_knockdown", hitReactClip);
            AnimationClip getupClip = LoadCharacterClip(assetDir, modelPath, "chr_getup", idleClip);
            AnimationClip talkIdleClip = LoadCharacterClip(assetDir, modelPath, "chr_talk_idle", idleClip);
            AnimationClip talkGestureClip = LoadCharacterClip(assetDir, modelPath, "chr_talk_gesture", talkIdleClip);
            AnimationClip backpackClip = LoadCharacterClip(assetDir, modelPath, "chr_backpack_open", idleClip);
            AnimationClip cmdAttackClip = LoadCharacterClip(assetDir, modelPath, "chr_command_attack", idleClip);
            AnimationClip cmdPointClip = LoadCharacterClip(assetDir, modelPath, "chr_command_point", cmdAttackClip);
            AnimationClip cmdRecallClip = LoadCharacterClip(assetDir, modelPath, "chr_command_recall", cmdPointClip);
            AnimationClip atkClip = LoadCharacterClip(assetDir, modelPath, "chr_atk_melee_front", cmdAttackClip);
            AnimationClip blockAtkClip = LoadCharacterClip(assetDir, modelPath, "chr_block_attack", cmdAttackClip);
            AnimationClip switchClip = LoadCharacterClip(assetDir, modelPath, "chr_moveset_switch", cmdPointClip);
            AnimationClip summonClip = LoadCharacterClip(assetDir, modelPath, "chr_summon", cmdPointClip);
            AnimationClip recallClip = LoadCharacterClip(assetDir, modelPath, "chr_recall", cmdRecallClip);
            AnimationClip deployClip = LoadCharacterClip(assetDir, modelPath, "chr_field_deploy", cmdPointClip);
            AnimationClip itemSelfClip = LoadCharacterClip(assetDir, modelPath, "chr_item_use_self", idleClip);
            AnimationClip itemOtherClip = LoadCharacterClip(assetDir, modelPath, "chr_item_use_other", itemSelfClip);
            AnimationClip throwCardClip = LoadCharacterClip(assetDir, modelPath, "chr_throw_card", cmdAttackClip);
            AnimationClip throwBeadClip = LoadCharacterClip(assetDir, modelPath, "chr_throw_bead", throwCardClip);
            AnimationClip throwCubeClip = LoadCharacterClip(assetDir, modelPath, "chr_throw_cube", throwCardClip);
            AnimationClip petXsClip = LoadCharacterClip(assetDir, modelPath, "chr_pet_xs", talkGestureClip);
            AnimationClip petSClip = LoadCharacterClip(assetDir, modelPath, "chr_pet_s", petXsClip);
            AnimationClip petMClip = LoadCharacterClip(assetDir, modelPath, "chr_pet_m", petXsClip);
            AnimationClip petLClip = LoadCharacterClip(assetDir, modelPath, "chr_pet_l", petXsClip);
            AnimationClip petXlClip = LoadCharacterClip(assetDir, modelPath, "chr_pet_xl", petXsClip);
            AnimationClip victoryClip = LoadCharacterClip(assetDir, modelPath, "chr_victory", idleClip);
            AnimationClip defeatedClip = LoadCharacterClip(assetDir, modelPath, "chr_defeated", knockdownClip);

            AnimatorState idle = AddState(rootSm, "Idle", idleClip);
            rootSm.defaultState = idle;
            AnimatorState walk = AddState(rootSm, "Walk", walkClip);
            AnimatorState run = AddState(rootSm, "Run", runClip);
            AnimatorState crouchIdle = AddState(rootSm, "CrouchIdle", sneakIdleClip);
            AnimatorState crouchMove = AddState(rootSm, "CrouchMove", sneakMoveClip);
            AnimatorState jump = AddState(rootSm, "Jump", jumpClip);
            AnimatorState crouchJump = AddState(rootSm, "CrouchJump", crouchJumpClip);
            AnimatorState rollDodge = AddState(rootSm, "RollDodge", rollClip);
            AnimatorState block = AddState(rootSm, "Block", blockClip);
            AnimatorState guardBroken = AddState(rootSm, "GuardBroken", hitReactClip);
            AnimatorState knockdown = AddState(rootSm, "Knockdown", knockdownClip);
            AnimatorState getUp = AddState(rootSm, "GetUp", getupClip);
            AnimatorState talkIdle = AddState(rootSm, "TalkIdle", talkIdleClip);
            AnimatorState talkGesture = AddState(rootSm, "TalkGesture", talkGestureClip);
            AnimatorState backpackOpen = AddState(rootSm, "BackpackOpen", backpackClip);

            AnimatorState attack = AddState(rootSm, "Attack", atkClip);
            AnimatorState blockAttack = AddState(rootSm, "BlockAttack", blockAtkClip);
            AnimatorState moveSetSwitch = AddState(rootSm, "MoveSetSwitch", switchClip);
            AnimatorState standUp = AddState(rootSm, "StandUp", getupClip, 2.5f);
            AnimatorState hitReact = AddState(rootSm, "HitReact", hitReactClip);
            AnimatorState summon = AddState(rootSm, "Summon", summonClip);
            AnimatorState recall = AddState(rootSm, "Recall", recallClip);
            AnimatorState commandPoint = AddState(rootSm, "CommandPoint", cmdPointClip);
            AnimatorState commandAttack = AddState(rootSm, "CommandAttack", cmdAttackClip);
            AnimatorState commandRecall = AddState(rootSm, "CommandRecall", cmdRecallClip);
            AnimatorState fieldDeploy = AddState(rootSm, "FieldDeploy", deployClip);
            AnimatorState useItemSelf = AddState(rootSm, "UseItemSelf", itemSelfClip);
            AnimatorState useItemOther = AddState(rootSm, "UseItemOther", itemOtherClip);
            AnimatorState throwCard = AddState(rootSm, "ThrowCard", throwCardClip);
            AnimatorState throwBead = AddState(rootSm, "ThrowBead", throwBeadClip);
            AnimatorState throwCube = AddState(rootSm, "ThrowCube", throwCubeClip);
            AnimatorState petXs = AddState(rootSm, "PetXS", petXsClip);
            AnimatorState petS = AddState(rootSm, "PetS", petSClip);
            AnimatorState petM = AddState(rootSm, "PetM", petMClip);
            AnimatorState petL = AddState(rootSm, "PetL", petLClip);
            AnimatorState petXl = AddState(rootSm, "PetXL", petXlClip);
            AnimatorState victory = AddState(rootSm, "Victory", victoryClip);
            AnimatorState defeated = AddState(rootSm, "Defeated", defeatedClip);

            // Crouch / Sneak locomotion (prioritized ahead of standing speed transitions)
            AddBoolTransition(idle, crouchIdle, true, "IsCrouching", 0.1f);
            AddBoolTransition(walk, crouchIdle, true, "IsCrouching", 0.1f);
            AddBoolTransition(run, crouchIdle, true, "IsCrouching", 0.1f);
            AddConditionTransition(crouchIdle, crouchMove, AnimatorConditionMode.Greater, 0.15f, "Speed", 0.1f);
            AddConditionTransition(crouchMove, crouchIdle, AnimatorConditionMode.Less, 0.08f, "Speed", 0.1f);
            AddBoolTransition(crouchIdle, idle, false, "IsCrouching", 0.1f);
            AddBoolTransition(crouchMove, idle, false, "IsCrouching", 0.1f);

            // Standing locomotion (check full stop before walk deceleration on Run)
            AddConditionTransition(idle, walk, AnimatorConditionMode.Greater, 0.2f, "Speed", 0.1f);
            AddConditionTransition(walk, idle, AnimatorConditionMode.Less, 0.1f, "Speed", 0.1f);
            AddConditionTransition(walk, run, AnimatorConditionMode.Greater, 5.5f, "Speed", 0.12f);
            AddConditionTransition(run, idle, AnimatorConditionMode.Less, 0.1f, "Speed", 0.12f);
            AddConditionTransition(run, walk, AnimatorConditionMode.Less, 5.0f, "Speed", 0.12f);

            // Jump & CrouchJump
            AnimatorStateTransition toJump = rootSm.AddAnyStateTransition(jump);
            toJump.hasExitTime = false;
            toJump.duration = 0.08f;
            toJump.canTransitionToSelf = false;
            toJump.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");
            toJump.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsRolling");
            toJump.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDowned");
            AddBoolTransition(jump, idle, true, "IsGrounded", 0.1f);

            AnimatorStateTransition toCrouchJump = rootSm.AddAnyStateTransition(crouchJump);
            toCrouchJump.hasExitTime = false;
            toCrouchJump.duration = 0.08f;
            toCrouchJump.canTransitionToSelf = false;
            toCrouchJump.AddCondition(AnimatorConditionMode.If, 0f, "CrouchJump");
            AddBoolTransition(crouchJump, idle, true, "IsGrounded", 0.1f);

            // Roll Dodge
            AnimatorStateTransition toRoll = rootSm.AddAnyStateTransition(rollDodge);
            toRoll.hasExitTime = false;
            toRoll.duration = 0.06f;
            toRoll.canTransitionToSelf = false;
            toRoll.AddCondition(AnimatorConditionMode.If, 0f, "IsRolling");
            toRoll.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDowned");

            AnimatorStateTransition rollToCrouch = rollDodge.AddTransition(crouchIdle);
            rollToCrouch.hasExitTime = false;
            rollToCrouch.duration = 0.08f;
            rollToCrouch.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsRolling");
            rollToCrouch.AddCondition(AnimatorConditionMode.If, 0f, "IsCrouching");

            AnimatorStateTransition rollToIdle = rollDodge.AddTransition(idle);
            rollToIdle.hasExitTime = false;
            rollToIdle.duration = 0.08f;
            rollToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsRolling");
            rollToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsCrouching");

            // Block
            AnimatorStateTransition toBlock = rootSm.AddAnyStateTransition(block);
            toBlock.hasExitTime = false;
            toBlock.duration = 0.08f;
            toBlock.canTransitionToSelf = false;
            toBlock.AddCondition(AnimatorConditionMode.If, 0f, "IsBlocking");
            toBlock.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsRolling");
            toBlock.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDowned");

            AnimatorStateTransition blockToCrouch = block.AddTransition(crouchIdle);
            blockToCrouch.hasExitTime = false;
            blockToCrouch.duration = 0.08f;
            blockToCrouch.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsBlocking");
            blockToCrouch.AddCondition(AnimatorConditionMode.If, 0f, "IsCrouching");

            AnimatorStateTransition blockToIdle = block.AddTransition(idle);
            blockToIdle.hasExitTime = false;
            blockToIdle.duration = 0.08f;
            blockToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsBlocking");
            blockToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsCrouching");

            // GuardBroken
            AnimatorStateTransition toGuardBroken = rootSm.AddAnyStateTransition(guardBroken);
            toGuardBroken.hasExitTime = false;
            toGuardBroken.duration = 0.08f;
            toGuardBroken.canTransitionToSelf = false;
            toGuardBroken.AddCondition(AnimatorConditionMode.If, 0f, "IsGuardBroken");
            toGuardBroken.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDowned");
            AddBoolTransition(guardBroken, idle, false, "IsGuardBroken", 0.1f);

            // Knockdown & GetUp
            AnimatorStateTransition toKnockdown = rootSm.AddAnyStateTransition(knockdown);
            toKnockdown.hasExitTime = false;
            toKnockdown.duration = 0.08f;
            toKnockdown.canTransitionToSelf = false;
            toKnockdown.AddCondition(AnimatorConditionMode.If, 0f, "IsDowned");
            AddBoolTransition(knockdown, getUp, false, "IsDowned", 0.1f);
            AddExitTransition(getUp, idle, 0.85f, 0.12f);

            AnimatorStateTransition toGetUp = rootSm.AddAnyStateTransition(getUp);
            toGetUp.hasExitTime = false;
            toGetUp.duration = 0.08f;
            toGetUp.canTransitionToSelf = false;
            toGetUp.AddCondition(AnimatorConditionMode.If, 0f, "GetUp");
            toGetUp.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDowned");

            // Dialogue & Backpack
            foreach (AnimatorState src in new[] { idle, walk, crouchIdle })
            {
                AnimatorStateTransition toTalk = src.AddTransition(talkIdle);
                toTalk.hasExitTime = false;
                toTalk.duration = 0.12f;
                toTalk.AddCondition(AnimatorConditionMode.If, 0f, "IsTalking");
                toTalk.AddCondition(AnimatorConditionMode.IfNot, 0f, "InCombat");
                toTalk.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsRolling");
                toTalk.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDowned");

                AnimatorStateTransition toBag = src.AddTransition(backpackOpen);
                toBag.hasExitTime = false;
                toBag.duration = 0.1f;
                toBag.AddCondition(AnimatorConditionMode.If, 0f, "IsBackpackOpen");
                toBag.AddCondition(AnimatorConditionMode.IfNot, 0f, "InCombat");
            }

            AddBoolTransition(talkIdle, idle, false, "IsTalking", 0.12f);
            AddBoolTransition(talkIdle, idle, true, "InCombat", 0.08f);
            AddConditionTransition(talkIdle, idle, AnimatorConditionMode.Greater, 0.25f, "Speed", 0.1f);

            AnimatorStateTransition toTalkGesture = rootSm.AddAnyStateTransition(talkGesture);
            toTalkGesture.hasExitTime = false;
            toTalkGesture.duration = 0.08f;
            toTalkGesture.canTransitionToSelf = false;
            toTalkGesture.AddCondition(AnimatorConditionMode.If, 0f, "TalkGesture");
            toTalkGesture.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDowned");
            toTalkGesture.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsRolling");
            AnimatorStateTransition gestureToTalk = AddExitTransition(talkGesture, talkIdle, 0.88f, 0.1f);
            gestureToTalk.AddCondition(AnimatorConditionMode.If, 0f, "IsTalking");
            AnimatorStateTransition gestureToIdle = AddExitTransition(talkGesture, idle, 0.88f, 0.1f);
            gestureToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsTalking");

            AddBoolTransition(backpackOpen, idle, false, "IsBackpackOpen", 0.1f);
            AddBoolTransition(backpackOpen, idle, true, "InCombat", 0.08f);

            // One-Shot Trigger Actions
            AddAnyTriggerAction(rootSm, attack, idle, "Attack");
            AddAnyTriggerAction(rootSm, blockAttack, idle, "BlockAttack");
            AddAnyTriggerAction(rootSm, moveSetSwitch, idle, "MoveSetSwitch");
            AddAnyTriggerAction(rootSm, standUp, idle, "StandUp");
            AddAnyTriggerAction(rootSm, hitReact, idle, "HitReact");
            AddAnyTriggerAction(rootSm, summon, idle, "Summon");
            AddAnyTriggerAction(rootSm, recall, idle, "Recall");
            AddAnyTriggerAction(rootSm, commandPoint, idle, "CommandPoint");
            AddAnyTriggerAction(rootSm, commandAttack, idle, "CommandAttack");
            AddAnyTriggerAction(rootSm, commandRecall, idle, "CommandRecall");
            AddAnyTriggerAction(rootSm, fieldDeploy, idle, "FieldDeploy");
            AddAnyTriggerAction(rootSm, useItemSelf, idle, "UseItem");
            AddAnyTriggerAction(rootSm, useItemOther, idle, "UseItemOther");

            AddAnyTriggerIntAction(rootSm, throwCard, idle, "ThrowCapture", "VesselKind", 0);
            AddAnyTriggerIntAction(rootSm, throwBead, idle, "ThrowCapture", "VesselKind", 1);
            AddAnyTriggerIntAction(rootSm, throwCube, idle, "ThrowCapture", "VesselKind", 2);

            AddAnyTriggerIntAction(rootSm, petXs, idle, "Pet", "PetSize", 0);
            AddAnyTriggerIntAction(rootSm, petS, idle, "Pet", "PetSize", 1);
            AddAnyTriggerIntAction(rootSm, petM, idle, "Pet", "PetSize", 2);
            AddAnyTriggerIntAction(rootSm, petL, idle, "Pet", "PetSize", 3);
            AddAnyTriggerIntAction(rootSm, petXl, idle, "Pet", "PetSize", 4);

            AddAnyTriggerAction(rootSm, victory, idle, "Victory", gateOnPosture: false);
            AddAnyTriggerAction(rootSm, defeated, idle, "Defeated", gateOnPosture: false);

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static AnimatorState AddState(AnimatorStateMachine sm, string name, AnimationClip motion, float speed = 1f)
        {
            AnimatorState state = sm.AddState(name);
            state.motion = motion;
            state.speed = speed;
            return state;
        }

        private static AnimatorStateTransition AddExitTransition(AnimatorState from, AnimatorState to, float exitTime, float duration)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.hasExitTime = true;
            t.exitTime = exitTime;
            t.duration = duration;
            return t;
        }

        private static void AddBoolTransition(AnimatorState from, AnimatorState to, bool value, string param, float duration)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.hasExitTime = false;
            t.duration = duration;
            t.AddCondition(value ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0f, param);
        }

        private static void AddAnyTriggerAction(AnimatorStateMachine rootSm, AnimatorState state, AnimatorState returnTo,
            string trigger, bool gateOnPosture = true)
        {
            AnimatorStateTransition t = rootSm.AddAnyStateTransition(state);
            t.hasExitTime = false;
            t.duration = 0.06f;
            t.canTransitionToSelf = false;
            t.AddCondition(AnimatorConditionMode.If, 0f, trigger);
            if (gateOnPosture)
            {
                t.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDowned");
                t.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsRolling");
            }
            AddExitTransition(state, returnTo, 0.88f, 0.1f);
        }

        private static void AddAnyTriggerIntAction(AnimatorStateMachine rootSm, AnimatorState state, AnimatorState returnTo,
            string trigger, string intParam, int intValue)
        {
            AnimatorStateTransition t = rootSm.AddAnyStateTransition(state);
            t.hasExitTime = false;
            t.duration = 0.06f;
            t.canTransitionToSelf = false;
            t.AddCondition(AnimatorConditionMode.If, 0f, trigger);
            t.AddCondition(AnimatorConditionMode.Equals, intValue, intParam);
            t.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDowned");
            t.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsRolling");
            AddExitTransition(state, returnTo, 0.88f, 0.1f);
        }

        private static AnimationClip LoadCharacterClip(string assetDir, string modelPath, string clipName, AnimationClip fallback) =>
            LoadClipByName(modelPath, clipName) ?? LoadClip($"{assetDir}/Anim/{clipName}.fbx") ?? fallback;

        private static void AddConditionTransition(AnimatorState from, AnimatorState to,
            AnimatorConditionMode mode, float threshold, string param, float duration)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.hasExitTime = false;
            t.duration = duration;
            t.AddCondition(mode, threshold, param);
        }

        private static AnimationClip LoadClipByName(string assetPath, string clipName)
        {
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is AnimationClip clip &&
                    string.Equals(clip.name, clipName, StringComparison.Ordinal) &&
                    !clip.legacy)
                {
                    return clip;
                }
            }

            return null;
        }

        private static AnimationClip LoadClip(string fbxPath)
        {
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is AnimationClip clip && !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                {
                    return clip;
                }
            }

            return null;
        }

        private static GameObject BuildPrefab(string assetDir, string charId, GameObject modelAsset,
            AnimatorController controller, bool flipForward)
        {
            string prefabPath = $"{assetDir}/{charId}_Provisional.prefab";
            var root = new GameObject($"{charId}_Provisional");
            try
            {
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset);
                visual.name = "Model";
                visual.transform.SetParent(root.transform, false);
                visual.transform.localPosition = Vector3.zero;
                visual.transform.localRotation = flipForward ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;

                foreach (Collider col in visual.GetComponentsInChildren<Collider>(true))
                {
                    UnityEngine.Object.DestroyImmediate(col);
                }

                // Put Animator on the visual (where the skeleton hierarchy lives) so Generic clips bind to bone paths.
                Animator animator = visual.GetComponent<Animator>();
                if (animator == null)
                {
                    animator = visual.AddComponent<Animator>();
                }

                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;

                return PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
    }
}
#endif
