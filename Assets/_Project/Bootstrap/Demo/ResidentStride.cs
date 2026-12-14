using System;
using System.Collections.Generic;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    internal enum NpcPoseMode
    {
        Idle = 0,
        Crouch = 1,
        Talk = 2,
        Combat = 3,
        Defeated = 4,
    }

    internal enum NpcAction
    {
        None = 0,
        Jump = 1,
        Roll = 2,
        Attack = 3,
        Block = 4,
        HitReact = 5,
        TalkGesture = 6,
        Victory = 7,
        Defeat = 8,
        // PA-25 rev 7: Universal clips from chr_protagonist_yeh_chengxi
        BackpackOpen = 9,
        ItemUseSelf = 10,
        ItemUseOther = 11,
        PetCreature = 12,
        SquatToStand = 13,
        RollToIdle = 14,
        // PA-25 rev 7: Combat clips from chr_protagonist_yeh_chengxi (AmateurCombat & VillainCombat)
        CommandPoint = 15,
        CommandRecall = 16,
        FieldDeploy = 17,
        Summon = 18,
        Recall = 19,
        ThrowBead = 20,
        ThrowCard = 21,
        ThrowCube = 22,
        Knockdown = 23,
        Getup = 24,
    }

    /// <summary>
    /// PA-25 rev 6: Three dedicated motion-skeleton categories matching the three procedural NPC classes:
    /// 1) CivilianProfession (14 NpcRole work/everyday skeletons),
    /// 2) AmateurCombat (60 AmateurBattler martial combat skeleton),
    /// 3) VillainCombat (40 Black Hole Party tactical department combat skeleton).
    /// </summary>
    internal enum NpcSkeletonProfile : byte
    {
        CivilianProfession = 0,
        AmateurCombat = 1,
        VillainCombat = 2,
    }

    // The mesh moves on a 13-bone visual skeleton beneath the simulation root that owns the collision capsule.
    internal sealed class ResidentStride
    {
        internal const int LegacyBoneCount = 13;
        internal const int BoneCount = 23;

        // PA-25 rev 9: Exact 50-action official clip manifest aligned to
        // characters/_motion_sources/humanoid_motion_library/complete/ (humanoid_male_50_actions.blend & humanoid_female_50_actions.blend).
        // Universal skeleton (24 clips): idle, locomotion/traversal, everyday items, dialogue & creature petting.
        internal static readonly string[] UniversalClipManifest =
        {
            "chr_idle",
            "chr_idle_long",
            "chr_walk",
            "chr_run",
            "chr_sneak_idle",
            "chr_sneak_move",
            "chr_roll_dodge",
            "chr_jump",
            "chr_swim_idle",
            "chr_swim_move",
            "chr_glide",
            "chr_mount_idle",
            "chr_mount_run",
            "chr_item_use_self",
            "chr_item_use_other",
            "chr_backpack_open",
            "chr_handbook_open",
            "chr_talk_idle",
            "chr_talk_gesture",
            "chr_pet_xs",
            "chr_pet_s",
            "chr_pet_m",
            "chr_pet_l",
            "chr_pet_xl",
        };

        // Profession & Life skeleton (10 clips): gathering, mining, fishing, camp cooking, forging, trapping & ally revive.
        internal static readonly string[] ProfessionLifeClipManifest =
        {
            "chr_interact_pickup",
            "chr_gather_forage",
            "chr_mine_pick",
            "chr_fish_cast",
            "chr_fish_wait",
            "chr_fish_reel",
            "chr_cook_camp",
            "chr_craft_forge",
            "chr_trap_place",
            "chr_revive_ally",
        };

        // Combat skeleton (16 clips): combat defense/hit, commands/overload/summon, tactical capture throws & settlement.
        internal static readonly string[] CombatClipManifest =
        {
            "chr_block",
            "chr_hit_react",
            "chr_knockdown",
            "chr_getup",
            "chr_command_point",
            "chr_command_attack",
            "chr_command_recall",
            "chr_command_overload",
            "chr_summon",
            "chr_recall",
            "chr_field_deploy",
            "chr_throw_card",
            "chr_throw_bead",
            "chr_throw_cube",
            "chr_victory",
            "chr_defeated",
        };

        [ThreadStatic] private static List<Vector2> _scratchUv2;
        [ThreadStatic] private static List<Vector3> _scratchVertices;

        internal readonly Transform[] Bones;
        internal readonly float LegLength;
        internal float3 PreviousDirection;

        // PA-25 rev 9: 23-bone Unity Humanoid Avatar (+ 7 official Sockets = 30 transforms) aligned to
        // characters/_motion_sources/humanoid_motion_library/ (male 1.79 m & female 1.66 m 50-action libraries).
        internal readonly Avatar HumanoidAvatar;
        internal bool UseHumanoidAnimator;
        internal readonly Transform RootBone;
        internal readonly Transform CombatLeftHandSocket;
        internal readonly Transform CombatRightHandSocket;
        internal readonly Transform SocketHandRProp;
        internal readonly Transform SocketHandLProp;
        internal readonly Transform SocketHeadArmor;
        internal readonly Transform SocketHandsArmor;
        internal readonly Transform SocketBackPack;
        internal readonly Transform SocketThrow;
        internal readonly Transform SocketHeadFX;

        private readonly float3 _leftShin, _rightShin, _leftThigh, _rightThigh;
        private readonly float _strideLength, _vigor;
        private readonly NpcMeshes.ArmPose _leftPose, _rightPose;
        private readonly bool _hasCane, _isChild;
        private readonly NpcRace _race;
        private readonly NpcSex _sex;
        private readonly NpcSkeletonProfile _skeletonProfile;
        private readonly BlackHoleDept _department;
        private readonly int _primaryElement;

        private NpcRole _role;
        private NpcPoseMode _poseMode = NpcPoseMode.Idle;
        private NpcAction _action = NpcAction.None;
        private float _actionElapsed;
        private float _actionDuration;
        private float _crouchW;
        private float _talkW;
        private float _combatW;
        private float _defeatedW;
        private float _fastRun01;
        private float _phase;
        private float _amplitude;
        private float _workBlend;
        private float _idleTime;
        private Vector3 _visualLagLocal;
        private bool _resting = true;

        internal ResidentStride(Transform root, Mesh mesh, in NpcMeshes.Rig rig, in NpcSpec spec, bool hasCane)
        {
            LegLength = rig.HipL.y;
            _role = spec.Role;
            _leftPose = rig.Left;
            _rightPose = rig.Right;
            _hasCane = hasCane;
            _isChild = spec.Age01 < 0.16f;
            _race = spec.Race;
            _sex = spec.Sex;
            _department = spec.Archetype.Department;
            _primaryElement = spec.Archetype.PrimaryElement;

            _skeletonProfile = spec.Archetype.Kind switch
            {
                NpcArchetypeKind.AmateurBattler => NpcSkeletonProfile.AmateurCombat,
                NpcArchetypeKind.VillainGrunt => NpcSkeletonProfile.VillainCombat,
                _ => NpcSkeletonProfile.CivilianProfession,
            };

            // Combat skeletons (AmateurBattler & Black Hole Party VillainGrunt) default to Combat readiness in live Tick.
            // Legacy Advance() still resets _combatW = 0 so EditMode/PlayMode stride assertions remain deterministic.
            if (UsesCombatSkeleton)
            {
                _poseMode = NpcPoseMode.Combat;
            }

            float ageWear = math.lerp(1f, 0.84f, math.smoothstep(0.62f, 0.92f, spec.Age01));
            float profileSwing = ComputeProfileSwing(_skeletonProfile, _role, _department);
            float swing = math.lerp(12f, 26f, spec.Health01) * ageWear * profileSwing;
            _strideLength = math.max(0.25f, 3f * LegLength * math.sin(math.radians(swing)));
            _vigor = math.lerp(0.55f, 1f, spec.Health01) * math.lerp(1f, 0.72f, math.smoothstep(0.65f, 0.95f, spec.Age01));
            if (UsesCombatSkeleton)
            {
                _vigor = math.max(_vigor, 0.88f);
            }

            _phase = (spec.Seed & 0xffff) * (2f * math.PI / 65536f);
            _idleTime = ((spec.Seed >> 16) & 0xffff) * (12f / 65536f);

            _leftShin = rig.AnkleL - rig.KneeL;
            _rightShin = rig.AnkleR - rig.KneeR;
            _leftThigh = rig.KneeL - rig.HipL;
            _rightThigh = rig.KneeR - rig.HipR;

            // PA-25 rev 9: 23-bone Unity Humanoid hierarchy matching characters/_motion_sources/humanoid_motion_library/
            // (Root + 22 Unity HumanTrait core bones: adds UpperChest, Left/RightShoulder clavicles, Left/RightToes, Root).
            // Indices 0..6 keep the exact legacy leg contract expected by EditMode/PlayMode stride assertions.
            float3 upperChestPos = math.lerp(rig.Chest, rig.Neck, 0.52f);
            float3 clavLPos = new float3(rig.ShoulderL.x * 0.42f, math.lerp(upperChestPos.y, rig.ShoulderL.y, 0.72f), rig.ShoulderL.z);
            float3 clavRPos = new float3(rig.ShoulderR.x * 0.42f, math.lerp(upperChestPos.y, rig.ShoulderR.y, 0.72f), rig.ShoulderR.z);
            float toeZ = math.max(0.08f, rig.H * 0.068f);
            float3 toesLPos = new float3(rig.AnkleL.x, math.max(0.015f, rig.AnkleL.y * 0.35f), rig.AnkleL.z + toeZ);
            float3 toesRPos = new float3(rig.AnkleR.x, math.max(0.015f, rig.AnkleR.y * 0.35f), rig.AnkleR.z + toeZ);

            Bones = new Transform[BoneCount];
            Bones[22] = Joint(root, "Root", float3.zero);
            RootBone = Bones[22];
            Bones[0] = Joint(Bones[22], "Hips", float3.zero);
            Bones[1] = Joint(Bones[0], "LeftUpperLeg", rig.HipL);
            Bones[2] = Joint(Bones[1], "LeftLowerLeg", rig.KneeL - rig.HipL);
            Bones[3] = Joint(Bones[0], "RightUpperLeg", rig.HipR);
            Bones[4] = Joint(Bones[3], "RightLowerLeg", rig.KneeR - rig.HipR);
            Bones[5] = Joint(Bones[2], "LeftFoot", _leftShin);
            Bones[6] = Joint(Bones[4], "RightFoot", _rightShin);
            Bones[20] = Joint(Bones[5], "LeftToes", toesLPos - rig.AnkleL);
            Bones[21] = Joint(Bones[6], "RightToes", toesRPos - rig.AnkleR);
            Bones[7] = Joint(Bones[0], "Spine", rig.Waist);
            Bones[13] = Joint(Bones[7], "Chest", rig.Chest - rig.Waist);
            Bones[17] = Joint(Bones[13], "UpperChest", upperChestPos - rig.Chest);
            Bones[14] = Joint(Bones[17], "Neck", rig.Neck - upperChestPos);
            Bones[8] = Joint(Bones[14], "Head", rig.Head - rig.Neck);
            Bones[18] = Joint(Bones[17], "LeftShoulder", clavLPos - upperChestPos);
            Bones[9] = Joint(Bones[18], "LeftUpperArm", rig.ShoulderL - clavLPos);
            Bones[10] = Joint(Bones[9], "LeftLowerArm", rig.ElbowL - rig.ShoulderL);
            Bones[15] = Joint(Bones[10], "LeftHand", rig.HandL - rig.ElbowL);
            Bones[19] = Joint(Bones[17], "RightShoulder", clavRPos - upperChestPos);
            Bones[11] = Joint(Bones[19], "RightUpperArm", rig.ShoulderR - clavRPos);
            Bones[12] = Joint(Bones[11], "RightLowerArm", rig.ElbowR - rig.ShoulderR);
            Bones[16] = Joint(Bones[12], "RightHand", rig.HandR - rig.ElbowR);

            // Seven mandatory character sockets from characters/_prompts/skeleton_actions.md & rig.json.
            SocketHandRProp = Joint(Bones[16], "Socket_HandR_Prop", float3.zero);
            SocketHandLProp = Joint(Bones[15], "Socket_HandL_Prop", float3.zero);
            SocketHeadArmor = Joint(Bones[8], "Socket_Head_Armor", new float3(0f, rig.HeadR * 0.92f, 0f));
            SocketHandsArmor = Joint(Bones[16], "Socket_Hands_Armor", float3.zero);
            SocketBackPack = Joint(Bones[17], "Socket_Back_Pack", new float3(0f, -0.02f * rig.H, -math.max(0.08f, rig.TrunkZ * 0.95f)));
            SocketThrow = Joint(Bones[16], "Socket_Throw", new float3(0f, 0f, 0.04f));
            SocketHeadFX = Joint(Bones[8], "Socket_Head_FX", new float3(0f, rig.HeadR * 1.18f, 0f));

            CombatLeftHandSocket = SocketHandLProp;
            CombatRightHandSocket = SocketHandRProp;

            BuildBoneWeights(mesh, in rig);

            mesh.bindposes = new[]
            {
                Matrix4x4.identity,
                Matrix4x4.Translate(-rig.HipL),
                Matrix4x4.Translate(-rig.KneeL),
                Matrix4x4.Translate(-rig.HipR),
                Matrix4x4.Translate(-rig.KneeR),
                Matrix4x4.Translate(-rig.AnkleL),
                Matrix4x4.Translate(-rig.AnkleR),
                Matrix4x4.Translate(-rig.Waist),
                Matrix4x4.Translate(-rig.Head),
                Matrix4x4.Translate(-rig.ShoulderL),
                Matrix4x4.Translate(-rig.ElbowL),
                Matrix4x4.Translate(-rig.ShoulderR),
                Matrix4x4.Translate(-rig.ElbowR),
                Matrix4x4.Translate(-rig.Chest),
                Matrix4x4.Translate(-rig.Neck),
                Matrix4x4.Translate(-rig.HandL),
                Matrix4x4.Translate(-rig.HandR),
                Matrix4x4.Translate(-upperChestPos),
                Matrix4x4.Translate(-clavLPos),
                Matrix4x4.Translate(-clavRPos),
                Matrix4x4.Translate(-toesLPos),
                Matrix4x4.Translate(-toesRPos),
                Matrix4x4.identity,
            };

            // Build full 22-bone Unity Humanoid Avatar (+ Root) for gender-split 50-action mocap retargeting.
            HumanoidAvatar = NpcHumanoidRetargeting.BuildHumanoidAvatar(root, in rig);
        }

        internal NpcSkeletonProfile SkeletonProfile => _skeletonProfile;
        internal bool UsesCombatSkeleton => _skeletonProfile != NpcSkeletonProfile.CivilianProfession;
        internal BlackHoleDept CombatDepartment => _department;
        internal NpcSex Sex => _sex;
        internal string PreferredMotionLibraryAsset => NpcHumanoidRetargeting.MotionLibraryAssetName(_sex);
        internal NpcPoseMode PoseMode => _poseMode;
        internal NpcAction ActiveAction => _action;

        internal void SetRole(NpcRole role) => _role = role;

        internal void SetPoseMode(NpcPoseMode mode) => _poseMode = mode;

        internal bool SupportsClip(string clipName)
        {
            if (string.IsNullOrEmpty(clipName)) return false;
            // Legacy protagonist transition aliases remain accepted for backward compatibility.
            if (clipName == "Idle_Art" || clipName == "squat_to_stand" || clipName == "Roll to standing idle")
            {
                return true;
            }

            for (int i = 0; i < UniversalClipManifest.Length; i++)
            {
                if (UniversalClipManifest[i] == clipName) return true;
            }

            for (int i = 0; i < ProfessionLifeClipManifest.Length; i++)
            {
                if (ProfessionLifeClipManifest[i] == clipName) return true;
            }

            if (UsesCombatSkeleton)
            {
                for (int i = 0; i < CombatClipManifest.Length; i++)
                {
                    if (CombatClipManifest[i] == clipName) return true;
                }
            }

            return false;
        }

        internal bool TryTriggerClip(string clipName, float durationSec = 0f)
        {
            if (!SupportsClip(clipName)) return false;
            switch (clipName)
            {
                case "chr_idle":
                case "Idle_Art":
                    SetPoseMode(NpcPoseMode.Idle);
                    TriggerAction(NpcAction.None);
                    return true;
                case "chr_walk":
                case "chr_run":
                    SetPoseMode(UsesCombatSkeleton ? NpcPoseMode.Combat : NpcPoseMode.Idle);
                    TriggerAction(NpcAction.None);
                    return true;
                case "chr_sneak_idle":
                case "chr_sneak_move":
                    SetPoseMode(NpcPoseMode.Crouch);
                    TriggerAction(NpcAction.None);
                    return true;
                case "chr_talk_idle":
                    SetPoseMode(NpcPoseMode.Talk);
                    TriggerAction(NpcAction.None);
                    return true;
                case "squat_to_stand": TriggerAction(NpcAction.SquatToStand, durationSec); return true;
                case "chr_jump": TriggerAction(NpcAction.Jump, durationSec); return true;
                case "chr_roll_dodge": TriggerAction(NpcAction.Roll, durationSec); return true;
                case "Roll to standing idle": TriggerAction(NpcAction.RollToIdle, durationSec); return true;
                case "chr_talk_gesture": TriggerAction(NpcAction.TalkGesture, durationSec); return true;
                case "chr_backpack_open": TriggerAction(NpcAction.BackpackOpen, durationSec); return true;
                case "chr_item_use_self": TriggerAction(NpcAction.ItemUseSelf, durationSec); return true;
                case "chr_item_use_other": TriggerAction(NpcAction.ItemUseOther, durationSec); return true;
                case "chr_pet_xs":
                case "chr_pet_s":
                case "chr_pet_m":
                case "chr_pet_l":
                case "chr_pet_xl":
                    TriggerAction(NpcAction.PetCreature, durationSec > 0f ? durationSec : (clipName == "chr_pet_xl" ? 2.4f : 2.0f));
                    return true;
                case "chr_command_attack": TriggerAction(NpcAction.Attack, durationSec); return true;
                case "chr_command_point": TriggerAction(NpcAction.CommandPoint, durationSec); return true;
                case "chr_command_recall": TriggerAction(NpcAction.CommandRecall, durationSec); return true;
                case "chr_field_deploy": TriggerAction(NpcAction.FieldDeploy, durationSec); return true;
                case "chr_summon": TriggerAction(NpcAction.Summon, durationSec); return true;
                case "chr_recall": TriggerAction(NpcAction.Recall, durationSec); return true;
                case "chr_throw_bead": TriggerAction(NpcAction.ThrowBead, durationSec); return true;
                case "chr_throw_card": TriggerAction(NpcAction.ThrowCard, durationSec); return true;
                case "chr_throw_cube": TriggerAction(NpcAction.ThrowCube, durationSec); return true;
                case "chr_block": TriggerAction(NpcAction.Block, durationSec); return true;
                case "chr_hit_react": TriggerAction(NpcAction.HitReact, durationSec); return true;
                case "chr_knockdown": TriggerAction(NpcAction.Knockdown, durationSec); return true;
                case "chr_getup": TriggerAction(NpcAction.Getup, durationSec); return true;
                case "chr_victory": TriggerAction(NpcAction.Victory, durationSec); return true;
                case "chr_defeated":
                    SetPoseMode(NpcPoseMode.Defeated);
                    TriggerAction(NpcAction.Defeat, durationSec);
                    return true;
                default:
                    return false;
            }
        }

        internal void TriggerAction(NpcAction action, float durationSec = 0f)
        {
            if (action == NpcAction.None)
            {
                _action = NpcAction.None;
                _actionElapsed = 0f;
                _actionDuration = 0f;
                return;
            }

            _action = action;
            _actionElapsed = 0f;
            // Durations aligned to chr_protagonist_yeh_chengxi_03b_blender_animations_manifest.json (30 fps).
            float baseDur = action switch
            {
                NpcAction.Jump => 1.00f,          // chr_jump (30f)
                NpcAction.Roll => 0.67f,          // chr_roll_dodge (20f)
                NpcAction.Attack => 0.80f,        // chr_command_attack (24f)
                NpcAction.Block => 1.00f,         // chr_block (30f)
                NpcAction.HitReact => 0.50f,      // chr_hit_react (15f)
                NpcAction.TalkGesture => 1.50f,   // chr_talk_gesture (45f)
                NpcAction.Victory => 2.00f,       // chr_victory (60f)
                NpcAction.Defeat => 1.50f,        // chr_defeated (45f)
                NpcAction.BackpackOpen => 2.00f,  // chr_backpack_open (60f)
                NpcAction.ItemUseSelf => 1.33f,   // chr_item_use_self (40f)
                NpcAction.ItemUseOther => 1.33f,  // chr_item_use_other (40f)
                NpcAction.PetCreature => 2.00f,   // chr_pet_xs..xl (60-72f)
                NpcAction.SquatToStand => 0.60f,  // squat_to_stand
                NpcAction.RollToIdle => 0.60f,    // Roll to standing idle
                NpcAction.CommandPoint => 0.80f,  // chr_command_point (24f)
                NpcAction.CommandRecall => 0.80f, // chr_command_recall (24f)
                NpcAction.FieldDeploy => 1.60f,   // chr_field_deploy (48f)
                NpcAction.Summon => 1.20f,        // chr_summon (36f)
                NpcAction.Recall => 1.00f,        // chr_recall (30f)
                NpcAction.ThrowBead => 0.93f,     // chr_throw_bead (28f)
                NpcAction.ThrowCard => 0.80f,     // chr_throw_card (24f)
                NpcAction.ThrowCube => 1.07f,     // chr_throw_cube (32f)
                NpcAction.Knockdown => 1.00f,     // chr_knockdown (30f)
                NpcAction.Getup => 1.00f,         // chr_getup (30f)
                _ => 0.60f,
            };

            // Combat skeletons execute snappier strikes/blocks tuned to fighter/department weight class.
            if (durationSec <= 0f && UsesCombatSkeleton && (action == NpcAction.Attack || action == NpcAction.Block || action == NpcAction.Roll))
            {
                baseDur *= _skeletonProfile == NpcSkeletonProfile.AmateurCombat
                    ? 0.88f
                    : _department switch
                    {
                        BlackHoleDept.Scout => 0.84f,
                        BlackHoleDept.Tech => 0.94f,
                        BlackHoleDept.Vanguard => 1.04f,
                        BlackHoleDept.Enforcer => 1.08f,
                        _ => 0.95f,
                    };
            }

            _actionDuration = durationSec > 0f ? durationSec : baseDur;
        }

        // Legacy step-based interface used by unit tests; zero idle motion keeps rest pose exact.
        internal void Advance(float distance, bool visible)
        {
            _phase = (_phase + distance * (2f * math.PI / _strideLength)) % (2f * math.PI);
            _amplitude = distance > 0f ? math.min(1f, _amplitude + distance * 8f / _strideLength) : math.max(0f, _amplitude - 0.25f);
            _workBlend = 0f;
            _fastRun01 = 0f;
            _crouchW = 0f;
            _talkW = 0f;
            _combatW = 0f;
            _defeatedW = 0f;
            _action = NpcAction.None;
            _visualLagLocal = Vector3.zero;
            if (!visible || (_amplitude == 0f && _resting))
            {
                return;
            }

            Pose(_phase, _amplitude, 0f);
            _resting = _amplitude == 0f;
        }

        // Frame-rate-independent update for live views: blends smooth walking gait with profession idle/work motion and actions.
        internal void Tick(float distance, float dt, bool visible, Vector3 visualLagLocal = default)
        {
            if (dt <= 0f) return;

            _idleTime += dt;
            float speed = distance / dt;
            float targetAmp = math.smoothstep(0.025f, 0.28f, speed);
            float ampRate = 1f - math.exp(-dt * 9f);
            _amplitude = math.lerp(_amplitude, targetAmp, ampRate);
            _phase = (_phase + distance * (2f * math.PI / _strideLength)) % (2f * math.PI);
            if (_amplitude < 1e-3f && targetAmp == 0f)
            {
                _amplitude = 0f;
            }

            float targetFast = distance > 1e-4f ? math.saturate((speed - 2.6f) / 3.0f) : 0f;
            _fastRun01 = math.lerp(_fastRun01, targetFast, ampRate);
            if (_fastRun01 < 1e-3f && targetFast == 0f)
            {
                _fastRun01 = 0f;
            }

            float targetWork = _poseMode == NpcPoseMode.Idle ? (1f - _amplitude) : 0f;
            float workRate = 1f - math.exp(-dt * 5f);
            _workBlend = math.lerp(_workBlend, targetWork, workRate);

            float modeRate = 1f - math.exp(-dt * 10f);
            _crouchW = BlendMode(_crouchW, _poseMode == NpcPoseMode.Crouch ? 1f : 0f, modeRate);
            _talkW = BlendMode(_talkW, _poseMode == NpcPoseMode.Talk ? 1f : 0f, modeRate);
            _combatW = BlendMode(_combatW, _poseMode == NpcPoseMode.Combat ? 1f : 0f, modeRate);
            _defeatedW = BlendMode(_defeatedW, _poseMode == NpcPoseMode.Defeated ? 1f : 0f, modeRate);

            if (_action != NpcAction.None)
            {
                _actionElapsed += dt;
                if (_actionElapsed >= _actionDuration)
                {
                    _action = NpcAction.None;
                    _actionElapsed = 0f;
                    _actionDuration = 0f;
                }
            }

            _visualLagLocal = visualLagLocal;

            if (!visible || UseHumanoidAnimator)
            {
                return;
            }

            Pose(_phase, _amplitude, _workBlend);
            _resting = _amplitude == 0f && _workBlend == 0f && _visualLagLocal == Vector3.zero &&
                _crouchW == 0f && _talkW == 0f && _combatW == 0f && _defeatedW == 0f && _action == NpcAction.None;
        }

        private static float ComputeProfileSwing(NpcSkeletonProfile profile, NpcRole role, BlackHoleDept dept)
        {
            if (profile == NpcSkeletonProfile.AmateurCombat)
            {
                return 1.14f;
            }

            if (profile == NpcSkeletonProfile.VillainCombat)
            {
                return dept switch
                {
                    BlackHoleDept.Vanguard => 1.08f,
                    BlackHoleDept.Scout => 1.16f,
                    BlackHoleDept.Tech => 0.98f,
                    BlackHoleDept.Enforcer => 1.04f,
                    _ => 1.06f,
                };
            }

            return role switch
            {
                NpcRole.Guard => 1.06f,
                NpcRole.Performer => 1.08f,
                NpcRole.Forager => 1.06f,
                NpcRole.Merchant => 1.03f,
                NpcRole.Artisan => 0.98f,
                NpcRole.Leader => 0.97f,
                NpcRole.Farmer => 0.96f,
                NpcRole.Healer => 0.95f,
                NpcRole.Fisher => 0.94f,
                NpcRole.Scholar => 0.89f,
                NpcRole.Cleric => 0.88f,
                NpcRole.Miner => 0.88f,
                NpcRole.Laborer => 0.84f,
                _ => 1.0f,
            };
        }

        private static float BlendMode(float current, float target, float rate)
        {
            float next = math.lerp(current, target, rate);
            return next < 1e-3f && target == 0f ? 0f : next;
        }

        // PA-23: C1-smooth snappy wave shaper in [-1, 1] (zero alloc, strictly monotonic for k <= 0.5).
        private static float SnapWave(float s, float k) => s * (1f + k * (1f - s * s));

        internal void Pose(float phase, float amplitude) => Pose(phase, amplitude, 0f);

        private void Pose(float phase, float amplitude, float workBlend)
        {
            math.sincos(phase, out float reach, out float passing);
            // Shoulder accents follow each profile independently of foot contact.
            float snapK = _skeletonProfile == NpcSkeletonProfile.AmateurCombat ? 0.30f
                : _skeletonProfile == NpcSkeletonProfile.VillainCombat ? 0.28f
                : 0.24f;
            float snapReach = SnapWave(reach, snapK);
            float actionU = _action != NpcAction.None && _actionDuration > 1e-5f
                ? math.saturate(_actionElapsed / _actionDuration)
                : 0f;
            float actionEnv = _action != NpcAction.None ? math.sin(math.PI * actionU) : 0f;

            float crouchFlex = _crouchW;
            if (_combatW > 0f)
            {
                float combatKnee = _skeletonProfile switch
                {
                    NpcSkeletonProfile.AmateurCombat => 0.32f,
                    NpcSkeletonProfile.VillainCombat => _department switch
                    {
                        BlackHoleDept.Scout => 0.42f,
                        BlackHoleDept.Vanguard => 0.33f,
                        BlackHoleDept.Enforcer => 0.27f,
                        BlackHoleDept.Tech => 0.22f,
                        _ => 0.30f,
                    },
                    _ => 0.28f,
                };
                crouchFlex = math.max(crouchFlex, _combatW * combatKnee);
            }

            if (_defeatedW > 0f) crouchFlex = math.max(crouchFlex, _defeatedW * 0.42f);

            float jumpLift = 0f;
            float legTuck = 0f;
            if (_action == NpcAction.Jump)
            {
                if (actionU >= 0.16f && actionU <= 0.84f)
                {
                    float airU = (actionU - 0.16f) / 0.68f;
                    float airSin = math.sin(math.PI * airU);
                    float airGain = _skeletonProfile == NpcSkeletonProfile.AmateurCombat ? 0.56f : 0.48f;
                    jumpLift = airSin * (airGain * LegLength);
                    legTuck = airSin * 0.68f;
                }
                else
                {
                    // Snappy pre-jump anticipation crouch and cushioned landing squash.
                    float squash = actionU < 0.16f
                        ? math.sin(math.PI * (actionU / 0.16f))
                        : math.sin(math.PI * ((actionU - 0.84f) / 0.16f));
                    crouchFlex = math.max(crouchFlex, 0.46f * squash);
                }
            }
            else if (_action == NpcAction.Roll)
            {
                legTuck = actionEnv;
            }
            else if (_action == NpcAction.Attack)
            {
                // PA-23/25: Anticipation knee coil during wind-up (0..0.30) before explosive lunge.
                if (actionU < 0.30f)
                {
                    float coil = math.sin(math.PI * (actionU / 0.30f));
                    float coilDepth = _skeletonProfile == NpcSkeletonProfile.AmateurCombat ? 0.34f
                        : _skeletonProfile == NpcSkeletonProfile.VillainCombat && _department == BlackHoleDept.Enforcer ? 0.38f
                        : 0.24f;
                    crouchFlex = math.max(crouchFlex, coilDepth * coil);
                }
                else if (_skeletonProfile == NpcSkeletonProfile.AmateurCombat)
                {
                    // Athletic forward lunge spring on AmateurBattler strike release.
                    float lunge = math.sin(math.PI * math.saturate((actionU - 0.30f) / 0.50f));
                    jumpLift = math.max(jumpLift, lunge * 0.08f * LegLength);
                }
            }
            else if (_action == NpcAction.Block)
            {
                float brace = math.pow(math.max(0f, actionEnv), 0.72f);
                float blockDepth = _skeletonProfile == NpcSkeletonProfile.VillainCombat &&
                    (_department == BlackHoleDept.Vanguard || _department == BlackHoleDept.Enforcer)
                    ? 0.52f
                    : 0.42f;
                crouchFlex = math.max(crouchFlex, blockDepth * brace);
            }
            else if (_action == NpcAction.Victory)
            {
                // Joyful double-hop synced with victory fist pumps.
                float hop = math.abs(math.sin(actionU * math.PI * 2f));
                jumpLift = hop * actionEnv * (0.14f * LegLength);
            }
            else if (_action == NpcAction.Defeat || _action == NpcAction.Knockdown)
            {
                crouchFlex = math.max(crouchFlex, 0.52f * actionU);
            }
            else if (_action == NpcAction.Getup || _action == NpcAction.SquatToStand || _action == NpcAction.RollToIdle)
            {
                crouchFlex = math.max(crouchFlex, 0.52f * (1f - actionU));
            }
            else if (_action == NpcAction.FieldDeploy || _action == NpcAction.PetCreature)
            {
                crouchFlex = math.max(crouchFlex, 0.36f * actionEnv);
            }

            // Shift the pelvis over the supporting leg. Both targets stay in root space.
            float shift = math.sin(_idleTime * 1.17f) * workBlend * 0.012f;
            float sway = (passing * amplitude * 0.032f + shift) * LegLength;
            float cycle = phase / (2f * math.PI) + 0.25f;
            float clearance = LegLength * (0.12f + 0.10f * _fastRun01) * _vigor;
            float3 left = FootTarget(_leftThigh + _leftShin, math.frac(cycle), amplitude, clearance, sway);
            float3 right = FootTarget(_rightThigh + _rightShin, math.frac(cycle + 0.5f), amplitude, clearance, sway);
            float drop = math.max(RequiredDrop(left, _leftThigh, _leftShin),
                RequiredDrop(right, _rightThigh, _rightShin));
            float bounceDamp = (1f - 0.7f * _defeatedW) * (1f - 0.5f * _crouchW);
            float idleBounce = 0f;
            if (workBlend > 1e-4f)
            {
                idleBounce = (0.5f + 0.5f * math.sin(_idleTime * 2.15f)) * LegLength * 0.011f * _vigor * workBlend * bounceDamp;
            }
            else if (_combatW > 1e-4f && UsesCombatSkeleton)
            {
                float combatFreq = _skeletonProfile == NpcSkeletonProfile.AmateurCombat ? 5.6f
                    : _department == BlackHoleDept.Scout ? 5.2f
                    : _department == BlackHoleDept.Enforcer ? 3.2f
                    : 4.1f;
                float combatAmp = _skeletonProfile == NpcSkeletonProfile.AmateurCombat ? 0.022f : 0.014f;
                idleBounce = (0.5f + 0.5f * math.sin(_idleTime * combatFreq)) * LegLength * combatAmp * _vigor * _combatW * (1f - 0.7f * amplitude) * bounceDamp;
            }

            // Breathing and impact compression flex the knees instead of lifting both soles.
            drop += LegLength * (0.19f * crouchFlex + amplitude * (0.012f + 0.024f * reach * reach)) + idleBounce;
            left.y += drop + legTuck * LegLength * 0.30f;
            right.y += drop + legTuck * LegLength * 0.30f;
            float turnout = UsesCombatSkeleton ? _combatW * (1f - 0.65f * amplitude) : 0f;
            SolveLeg(1, 5, _leftThigh, _leftShin, left, -turnout);
            SolveLeg(3, 6, _rightThigh, _rightShin, right, turnout);

            // Toe clearance peaks on the recovery swing and returns to neutral before contact.
            float toeFlex = -12f * amplitude * passing * passing * _vigor;
            Bones[20].localRotation = Quaternion.Euler(passing > 0f ? toeFlex : 0f, 0f, 0f);
            Bones[21].localRotation = Quaternion.Euler(passing < 0f ? toeFlex : 0f, 0f, 0f);

            Quaternion bodyRot = Quaternion.identity;
            Vector3 bodyPos = _visualLagLocal + new Vector3(sway, jumpLift - drop, 0f);
            if (_action == NpcAction.Roll)
            {
                bodyRot = Quaternion.Euler(360f * actionU, 0f, 0f);
                Vector3 hipPivot = new Vector3(0f, math.max(0.2f, LegLength * 0.72f), 0f);
                bodyPos += hipPivot - bodyRot * hipPivot - new Vector3(0f, 0.12f * LegLength * actionEnv, 0f);
            }

            // Only the visible skeleton dips and absorbs sub-tick lag; the simulation capsule stays locked to rule truth.
            Bones[0].localPosition = bodyPos;
            Bones[0].localRotation = bodyRot;

            bool hasCustomPose = _crouchW > 1e-4f || _talkW > 1e-4f || _combatW > 1e-4f ||
                _defeatedW > 1e-4f || _action != NpcAction.None;
            if (amplitude <= 0f && workBlend <= 0f && !hasCustomPose)
            {
                for (int b = 7; b < BoneCount; b++)
                {
                    Bones[b].localRotation = Quaternion.identity;
                }

                return;
            }

            PoseUpperBody(snapReach, phase, amplitude, workBlend, actionU, actionEnv);
        }

        private float3 FootTarget(float3 rest, float cycle, float amplitude, float clearance, float sway)
        {
            // During stance the foot travels backwards exactly as fast as the root.
            // Smoothstep gives the returning foot the same velocity at both contacts.
            float swing = math.saturate(cycle * 2f);
            float forward = math.smoothstep(0f, 1f, swing) - cycle - 0.25f;
            float arc = 4f * swing * (1f - swing);
            return rest + new float3(-sway, clearance * arc * arc * amplitude, (forward * _strideLength - rest.z) * amplitude);
        }

        private static float RequiredDrop(float3 target, float3 upper, float3 lower)
        {
            float length = math.length(upper) + math.length(lower);
            return math.max(0f, -target.y - math.sqrt(math.max(0f, length * length - math.lengthsq(target.xz))));
        }

        private void SolveLeg(int thigh, int ankle, float3 upper, float3 lower, float3 target, float turnout)
        {
            // Project the generated knee offset onto the bend plane to preserve each race's rest pose.
            float distance = math.length(target);
            float3 axis = target / distance;
            float3 pole = upper - lower;
            pole.x += turnout * LegLength * 0.04f;
            float3 bend = math.normalizesafe(pole - axis * math.dot(pole, axis), new float3(0f, 0f, 1f));
            float along = (math.lengthsq(upper) - math.lengthsq(lower) + distance * distance) / (2f * distance);
            float3 knee = axis * along + bend * math.sqrt(math.max(0f, math.lengthsq(upper) - along * along));
            Quaternion hip = Quaternion.FromToRotation(upper, knee);
            Quaternion shin = Quaternion.FromToRotation(lower, target - knee);
            Bones[thigh].localRotation = hip;
            Bones[thigh + 1].localRotation = Quaternion.Inverse(hip) * shin;
            Bones[ankle].localRotation = Quaternion.Inverse(shin);
        }

        private void PoseUpperBody(float reach, float phase, float amplitude, float workBlend, float actionU, float actionEnv)
        {
            // PA-23/25: Three-category locomotion posture shaping (Civilian 14 roles vs AmateurCombat vs VillainCombat).
            float walkYaw;
            float walkRoll;
            float walkLean;
            if (_skeletonProfile == NpcSkeletonProfile.AmateurCombat)
            {
                walkYaw = 9.2f;
                walkRoll = _isChild ? 4.2f : 3.4f;
                walkLean = 5.4f + 7.2f * _fastRun01;
            }
            else if (_skeletonProfile == NpcSkeletonProfile.VillainCombat)
            {
                walkYaw = _department switch
                {
                    BlackHoleDept.Vanguard => 5.6f,
                    BlackHoleDept.Scout => 8.4f,
                    BlackHoleDept.Tech => 4.2f,
                    BlackHoleDept.Enforcer => 7.2f,
                    _ => 6.0f,
                };
                walkRoll = _department == BlackHoleDept.Enforcer ? 3.8f : 2.1f;
                walkLean = (_department switch
                {
                    BlackHoleDept.Scout => 7.2f,
                    BlackHoleDept.Vanguard => 4.4f,
                    BlackHoleDept.Tech => 2.6f,
                    BlackHoleDept.Enforcer => 3.5f,
                    _ => 4.0f,
                }) + 5.8f * _fastRun01;
            }
            else
            {
                walkYaw = _role switch
                {
                    NpcRole.Guard or NpcRole.Leader => 4.8f,
                    NpcRole.Scholar or NpcRole.Cleric => 5.2f,
                    NpcRole.Performer or NpcRole.Merchant => 9.0f,
                    _ => 7.8f,
                };
                walkRoll = _isChild ? 4.4f : _role == NpcRole.Performer ? 3.8f : _role == NpcRole.Guard ? 1.9f : 2.9f;
                walkLean = (_role switch
                {
                    NpcRole.Guard or NpcRole.Leader => 1.8f,
                    NpcRole.Laborer or NpcRole.Miner => 5.4f,
                    NpcRole.Forager => 4.6f,
                    _ => 3.4f,
                }) + 6.5f * _fastRun01;
            }

            math.sincos(phase * 2f, out float bobSin, out float bobCos);
            float armLag = math.sin(phase - 0.32f);
            float headLag = math.sin(phase - 0.24f);

            float spPitch = (walkLean + bobCos * 2.1f + bobSin * 0.7f) * amplitude;
            float spYaw = -reach * walkYaw * amplitude;
            float spRoll = reach * walkRoll * amplitude;

            // Expressive head micro-tilt & double-beat nod echoing each footstep, immediately readable at 6-12 m.
            float hdPitch = -0.65f * spPitch + math.sin(phase * 2f - 0.35f) * 0.8f * amplitude;
            float hdYaw = -0.72f * spYaw;
            float hdRoll = headLag * (_isChild ? 1.8f : 0.9f) * amplitude - 0.7f * spRoll;

            float runArmScale = 1f + 0.38f * _fastRun01;
            float swingL = ArmWalkScale(_leftPose, true) * runArmScale;
            float swingR = ArmWalkScale(_rightPose, false) * runArmScale;
            if (_skeletonProfile == NpcSkeletonProfile.AmateurCombat)
            {
                // AmateurBattlers pump elbows tighter in an athletic combat run.
                swingL *= 0.78f;
                swingR *= 0.78f;
            }
            else if (_skeletonProfile == NpcSkeletonProfile.VillainCombat && _department == BlackHoleDept.Tech)
            {
                // Tech officers steady their left wrist-console while marching.
                swingL *= 0.38f;
                swingR *= 0.85f;
            }

            // Counter-phase shoulder swing with phase-lagged elbow snap & dynamic shoulder flare.
            float shPitchL = reach * 25f * swingL * amplitude;
            float elPitchL = -math.max(0f, -armLag) * 18f * swingL * amplitude - (4f + 4f * _fastRun01) * swingL * amplitude;
            float shRollL = (-2.6f - math.max(0f, -reach) * 2.4f + bobSin * 0.8f) * amplitude * swingL;

            float shPitchR = -reach * 25f * swingR * amplitude;
            float elPitchR = -math.max(0f, armLag) * 18f * swingR * amplitude - (4f + 4f * _fastRun01) * swingR * amplitude;
            float shRollR = (2.6f + math.max(0f, reach) * 2.4f - bobSin * 0.8f) * amplitude * swingR;

            if (workBlend > 1e-4f)
            {
                ComputeIdleWork(out float wSpPitch, out float wSpYaw, out float wSpRoll,
                    out float wHdPitch, out float wHdYaw, out float wHdRoll,
                    out float wShPitchL, out float wShRollL, out float wElPitchL,
                    out float wShPitchR, out float wShRollR, out float wElPitchR);

                float w = workBlend;
                spPitch += wSpPitch * w;
                spYaw += wSpYaw * w;
                spRoll += wSpRoll * w;
                hdPitch += wHdPitch * w;
                hdYaw += wHdYaw * w;
                hdRoll += wHdRoll * w;
                shPitchL += wShPitchL * w;
                shRollL += wShRollL * w;
                elPitchL += wElPitchL * w;
                shPitchR += wShPitchR * w;
                shRollR += wShRollR * w;
                elPitchR += wElPitchR * w;
            }

            if (_crouchW > 1e-4f)
            {
                float c = _crouchW;
                spPitch += 14f * c;
                hdPitch -= 8f * c;
                shPitchL -= 12f * c;
                elPitchL -= 22f * c;
                shPitchR -= 12f * c;
                elPitchR -= 22f * c;
            }

            if (_talkW > 1e-4f)
            {
                float t = _idleTime;
                float g = math.sin(t * 2.2f);
                float nod = math.sin(t * 2.8f) * 4f;
                float k = _talkW * (1f - amplitude * 0.7f);
                spPitch += (1.5f + math.sin(t * 1.4f) * 1.8f) * k;
                spYaw += math.sin(t * 0.9f) * 4.5f * k;
                hdPitch += nod * k;
                hdYaw += math.sin(t * 1.1f) * 7f * k;
                hdRoll += math.sin(t * 1.6f) * 3.2f * k;
                shPitchL += (-10f + g * 8f) * k;
                shRollL += (-5f - math.max(0f, g) * 6f) * k;
                elPitchL += (-22f - math.max(0f, g) * 10f) * k;
                shPitchR += (-12f - g * 8f) * k;
                shRollR += (5f + math.max(0f, -g) * 6f) * k;
                elPitchR += (-24f - math.max(0f, -g) * 10f) * k;
            }

            if (_combatW > 1e-4f)
            {
                ApplyCombatStance(ref spPitch, ref spYaw, ref spRoll,
                    ref hdPitch, ref hdYaw, ref hdRoll,
                    ref shPitchL, ref shRollL, ref elPitchL,
                    ref shPitchR, ref shRollR, ref elPitchR, amplitude);
            }

            if (_defeatedW > 1e-4f)
            {
                float d = _defeatedW;
                spPitch += 16f * d;
                hdPitch += 14f * d;
                shPitchL += 8f * d;
                elPitchL -= 8f * d;
                shPitchR += 8f * d;
                elPitchR -= 8f * d;
            }

            switch (_action)
            {
                case NpcAction.TalkGesture:
                {
                    float wave = math.sin(actionU * math.PI * 2f);
                    spPitch += 4f * actionEnv;
                    spYaw += wave * 6f * actionEnv;
                    hdPitch += wave * 5f * actionEnv;
                    hdRoll += wave * 4f * actionEnv;
                    shPitchL -= (18f + wave * 10f) * actionEnv;
                    elPitchL -= (28f + wave * 12f) * actionEnv;
                    shPitchR -= (22f - wave * 10f) * actionEnv;
                    elPitchR -= (32f - wave * 12f) * actionEnv;
                    break;
                }
                case NpcAction.Attack:
                {
                    ApplyCombatAttack(actionU,
                        ref spPitch, ref spYaw, ref spRoll,
                        ref hdPitch, ref hdYaw, ref hdRoll,
                        ref shPitchL, ref shRollL, ref elPitchL,
                        ref shPitchR, ref shRollR, ref elPitchR);
                    break;
                }
                case NpcAction.Block:
                {
                    ApplyCombatBlock(actionEnv,
                        ref spPitch, ref spYaw,
                        ref hdPitch, ref hdYaw,
                        ref shPitchL, ref shRollL, ref elPitchL,
                        ref shPitchR, ref shRollR, ref elPitchR);
                    break;
                }
                case NpcAction.HitReact:
                    spPitch -= 18f * actionEnv;
                    hdPitch -= 14f * actionEnv;
                    hdRoll += 6f * actionEnv;
                    shRollL -= 12f * actionEnv;
                    shRollR += 12f * actionEnv;
                    shPitchL -= 10f * actionEnv;
                    shPitchR -= 10f * actionEnv;
                    break;
                case NpcAction.Jump:
                {
                    // Pre-jump arm wind-up back before throwing arms up in mid-air.
                    float prep = actionU < 0.16f ? math.sin(math.PI * (actionU / 0.16f)) : 0f;
                    float air = actionU >= 0.16f && actionU <= 0.84f
                        ? math.sin(math.PI * ((actionU - 0.16f) / 0.68f))
                        : 0f;
                    spPitch += 8f * prep - 5f * air;
                    hdPitch += -4f * prep - 4f * air;
                    shPitchL += 16f * prep - 24f * air;
                    shPitchR += 16f * prep - 24f * air;
                    elPitchL -= 10f * prep + 18f * air;
                    elPitchR -= 10f * prep + 18f * air;
                    break;
                }
                case NpcAction.Roll:
                    spPitch += 20f * actionEnv;
                    hdPitch += 14f * actionEnv;
                    shPitchL -= 26f * actionEnv;
                    elPitchL -= 45f * actionEnv;
                    shPitchR -= 26f * actionEnv;
                    elPitchR -= 45f * actionEnv;
                    break;
                case NpcAction.Victory:
                {
                    float pump = math.sin(actionU * math.PI * 3f);
                    if (_skeletonProfile == NpcSkeletonProfile.VillainCombat)
                    {
                        // Black Hole Party authoritarian salute: right arm raised crisp, left arm locked behind/braced.
                        spPitch -= 5.5f * actionEnv;
                        hdPitch -= 6.5f * actionEnv;
                        shPitchR -= 48f * actionEnv;
                        shRollR += 10f * actionEnv;
                        elPitchR -= 14f * actionEnv;
                        shPitchL += 10f * actionEnv;
                        elPitchL -= 20f * actionEnv;
                    }
                    else
                    {
                        spPitch -= 6.5f * actionEnv;
                        hdPitch -= 6.5f * actionEnv;
                        hdRoll += pump * 5f * actionEnv;
                        shPitchL -= (40f + pump * 9f) * actionEnv;
                        shRollL -= 18f * actionEnv;
                        elPitchL -= 18f * actionEnv;
                        shPitchR -= (40f - pump * 9f) * actionEnv;
                        shRollR += 18f * actionEnv;
                        elPitchR -= 18f * actionEnv;
                    }
                    break;
                }
                case NpcAction.Defeat:
                    spPitch += 18f * actionU;
                    hdPitch += 16f * actionU;
                    shPitchL += 10f * actionU;
                    shPitchR += 10f * actionU;
                    break;
                case NpcAction.Knockdown:
                    // chr_knockdown (30f): violent backward knock + collapse.
                    spPitch += (-20f * actionEnv + 24f * actionU);
                    hdPitch += (-12f * actionEnv + 18f * actionU);
                    shPitchL += (-18f * actionEnv + 12f * actionU);
                    shRollL -= 18f * actionEnv;
                    shPitchR += (-18f * actionEnv + 12f * actionU);
                    shRollR += 18f * actionEnv;
                    break;
                case NpcAction.Getup:
                    // chr_getup (30f): push off ground and recover into ready stance.
                    spPitch += 24f * (1f - actionU);
                    hdPitch += 10f * (1f - actionU);
                    shPitchL -= 28f * (1f - actionU);
                    elPitchL -= 30f * (1f - actionU);
                    shPitchR -= 28f * (1f - actionU);
                    elPitchR -= 30f * (1f - actionU);
                    break;
                case NpcAction.SquatToStand:
                case NpcAction.RollToIdle:
                    spPitch += 16f * (1f - actionU);
                    hdPitch -= 6f * (1f - actionU);
                    shPitchL -= 14f * (1f - actionU);
                    shPitchR -= 14f * (1f - actionU);
                    break;
                case NpcAction.CommandPoint:
                    // chr_command_point (24f): crisp forward tactical point with right arm extended.
                    spPitch += 6f * actionEnv;
                    spYaw -= 14f * actionEnv;
                    hdYaw += 14f * actionEnv;
                    shPitchR -= 52f * actionEnv;
                    elPitchR += 12f * actionEnv;
                    shPitchL -= 16f * actionEnv;
                    elPitchL -= 32f * actionEnv;
                    break;
                case NpcAction.CommandRecall:
                case NpcAction.Recall:
                    // chr_command_recall (24f) / chr_recall (30f): sweeping inward beckon + recall brace.
                    spPitch -= 5f * actionEnv;
                    spYaw += 12f * actionEnv;
                    shPitchR -= 42f * actionEnv;
                    shRollR += 16f * actionEnv;
                    elPitchR -= 54f * actionEnv;
                    shPitchL -= 20f * actionEnv;
                    elPitchL -= 34f * actionEnv;
                    break;
                case NpcAction.Summon:
                case NpcAction.FieldDeploy:
                {
                    // chr_summon (36f) / chr_field_deploy (48f): raised-arm summon arc -> decisive forward deploy.
                    float raise = actionU < 0.45f ? math.sin(math.PI * (actionU / 0.45f)) : 0f;
                    float cast = actionU >= 0.40f ? math.sin(math.PI * math.saturate((actionU - 0.40f) / 0.60f)) : 0f;
                    spPitch += (-8f * raise + 12f * cast);
                    spYaw += (10f * raise - 18f * cast);
                    hdPitch += (-8f * raise + 4f * cast);
                    shPitchR += (-54f * raise - 46f * cast);
                    elPitchR += (-20f * raise + 18f * cast);
                    shPitchL += (-24f * raise - 16f * cast);
                    elPitchL -= 34f * actionEnv;
                    break;
                }
                case NpcAction.ThrowBead:
                case NpcAction.ThrowCard:
                case NpcAction.ThrowCube:
                {
                    // chr_throw_bead (28f) / chr_throw_card (24f) / chr_throw_cube (32f): athletic wind-up -> whip release.
                    float wind = actionU < 0.34f ? math.sin(math.PI * (actionU / 0.34f)) : 0f;
                    float rel = actionU >= 0.30f ? math.sin(math.PI * math.saturate((actionU - 0.30f) / 0.70f)) : 0f;
                    float whip = math.pow(math.max(0f, rel), 0.70f);
                    float sideFlick = _action == NpcAction.ThrowCard ? 18f : 8f;
                    spPitch += (-10f * wind + 14f * whip);
                    spYaw += (20f * wind - 24f * whip);
                    hdYaw += (-12f * wind + 16f * whip);
                    shPitchR += (30f * wind - 58f * whip);
                    shRollR += (sideFlick * wind + 10f * whip);
                    elPitchR += (-36f * wind + 24f * whip);
                    shPitchL += (-18f * wind + 16f * whip);
                    elPitchL -= 28f * actionEnv;
                    break;
                }
                case NpcAction.BackpackOpen:
                    // chr_backpack_open (60f): reach behind & inspect pack contents.
                    spPitch += 8f * actionEnv;
                    spYaw += 10f * actionEnv;
                    hdPitch += 12f * actionEnv;
                    shPitchL -= 22f * actionEnv;
                    elPitchL -= 46f * actionEnv;
                    shPitchR += 18f * actionEnv;
                    elPitchR -= 42f * actionEnv;
                    break;
                case NpcAction.ItemUseSelf:
                    // chr_item_use_self (40f): bring item toward chest/mouth.
                    spPitch -= 4f * actionEnv;
                    hdPitch -= 6f * actionEnv;
                    shPitchR -= 42f * actionEnv;
                    shRollR -= 14f * actionEnv;
                    elPitchR -= 60f * actionEnv;
                    break;
                case NpcAction.ItemUseOther:
                    // chr_item_use_other (40f): extend both hands forward offering/applying item.
                    spPitch += 9f * actionEnv;
                    shPitchL -= 36f * actionEnv;
                    elPitchL -= 18f * actionEnv;
                    shPitchR -= 38f * actionEnv;
                    elPitchR -= 18f * actionEnv;
                    break;
                case NpcAction.PetCreature:
                {
                    // chr_pet_xs..xl (60-72f): gentle rhythmic petting strokes.
                    float stroke = math.sin(actionU * math.PI * 4f);
                    spPitch += 12f * actionEnv;
                    hdPitch += 10f * actionEnv;
                    shPitchR -= (32f + stroke * 10f) * actionEnv;
                    elPitchR -= (22f - stroke * 14f) * actionEnv;
                    shPitchL -= 16f * actionEnv;
                    elPitchL -= 24f * actionEnv;
                    break;
                }
            }

            bool widerClamps = _crouchW > 1e-4f || _combatW > 1e-4f || _defeatedW > 1e-4f || _action != NpcAction.None;
            float maxSpPitch = widerClamps ? 30f : 15f;
            float maxSpYaw = widerClamps ? 26f : 15f;
            float maxShPitch = widerClamps ? 60f : 36f;
            float minElPitch = widerClamps ? -68f : -46f;

            // Distribute torso rotation without changing the authored head and prop orientations.
            Quaternion torso = Quaternion.Euler(math.clamp(spPitch, -maxSpPitch, maxSpPitch), math.clamp(spYaw, -maxSpYaw, maxSpYaw), math.clamp(spRoll, -14f, 14f));
            Bones[7].localRotation = Quaternion.SlerpUnclamped(Quaternion.identity, torso, 0.65f);
            Bones[13].localRotation = Quaternion.Inverse(Bones[7].localRotation) * torso;
            Bones[8].localRotation = Quaternion.Euler(math.clamp(hdPitch, -24f, 24f), math.clamp(hdYaw, -30f, 30f), math.clamp(hdRoll, -16f, 16f));
            Bones[9].localRotation = Quaternion.Euler(math.clamp(shPitchL, -maxShPitch, maxShPitch), 0f, math.clamp(shRollL, -28f, 22f));
            Bones[10].localRotation = Quaternion.Euler(math.clamp(elPitchL, minElPitch, 25f), 0f, 0f);
            Bones[11].localRotation = Quaternion.Euler(math.clamp(shPitchR, -maxShPitch, maxShPitch), 0f, math.clamp(shRollR, -22f, 28f));
            Bones[12].localRotation = Quaternion.Euler(math.clamp(elPitchR, minElPitch, 25f), 0f, 0f);
        }

        private void ApplyCombatStance(
            ref float spPitch, ref float spYaw, ref float spRoll,
            ref float hdPitch, ref float hdYaw, ref float hdRoll,
            ref float shPitchL, ref float shRollL, ref float elPitchL,
            ref float shPitchR, ref float shRollR, ref float elPitchR,
            float amplitude)
        {
            float t = _idleTime;
            float k = _combatW;
            // Attenuate static guard yaw slightly while sprinting so upper body stays natural.
            float moveAtten = 1f - 0.35f * amplitude;

            if (_skeletonProfile == NpcSkeletonProfile.AmateurCombat)
            {
                // AmateurBattler Martial Combat Skeleton: agile rhythmic guard weave, raised lead-left fist & coiled right power hand.
                bool aggressiveElem = _primaryElement == 1 || _primaryElement == 4 || _primaryElement == 6 || _primaryElement == 0;
                float freq = aggressiveElem ? 5.2f : 4.2f;
                float bob = math.sin(t * freq) * 2.6f;
                float weave = math.sin(t * (freq * 0.5f)) * 2.8f;

                spPitch += (8.0f + bob) * k;
                spYaw -= 13.5f * k * moveAtten;
                spRoll += weave * 0.7f * k;
                hdPitch -= 5.8f * k;
                hdYaw += 13.5f * k * moveAtten;
                hdRoll += weave * k;

                // Lead left guard high; right power arm coiled back ready to launch.
                shPitchL += (-30f + bob * 1.9f) * k;
                shRollL -= 9.5f * k;
                elPitchL += (-46f - bob * 2.4f) * k;

                shPitchR += (-22f - bob * 1.8f) * k;
                shRollR += 10.5f * k;
                elPitchR += (-42f + bob * 2.1f) * k;
                return;
            }

            if (_skeletonProfile == NpcSkeletonProfile.VillainCombat)
            {
                // Black Hole Party Tactical Combat Skeleton: 4 department-distinct military combat silhouettes.
                switch (_department)
                {
                    case BlackHoleDept.Vanguard:
                    {
                        // Heavy bull-guard: left forearm braced forward like a riot shield, right arm loaded for bash.
                        float heave = math.sin(t * 3.4f) * 1.8f;
                        spPitch += (8.5f + heave) * k;
                        spYaw -= 12f * k * moveAtten;
                        hdPitch -= 5.5f * k;
                        hdYaw += 12f * k * moveAtten;
                        shPitchL += (-32f + heave) * k;
                        shRollL += 8f * k;
                        elPitchL += (-50f - heave) * k;
                        shPitchR += (-12f - heave) * k;
                        shRollR += 11f * k;
                        elPitchR += (-28f) * k;
                        return;
                    }
                    case BlackHoleDept.Scout:
                    {
                        // Low recon predator crouch: visor sweeping left-right, tight close-quarters daggers/jab guard.
                        float pulse = math.sin(t * 5.0f) * 2.0f;
                        float scan = math.sin(t * 1.7f) * 9.5f;
                        spPitch += (12.5f + pulse) * k;
                        spYaw -= 10f * k * moveAtten;
                        hdPitch -= 8.5f * k;
                        hdYaw += (10f * moveAtten + scan) * k;
                        hdRoll += math.sin(t * 2.5f) * 2.2f * k;
                        shPitchL += (-26f + pulse * 1.6f) * k;
                        shRollL -= 11f * k;
                        elPitchL += (-48f - pulse * 1.8f) * k;
                        shPitchR += (-24f - pulse * 1.6f) * k;
                        shRollR += 11f * k;
                        elPitchR += (-46f + pulse * 1.8f) * k;
                        return;
                    }
                    case BlackHoleDept.Tech:
                    {
                        // Tactical console brace: left forearm held horizontally checking astrolabe wrist-pad, right arm aimed.
                        float hum = math.sin(t * 3.0f) * 1.2f;
                        spPitch += (4.5f + hum) * k;
                        spYaw -= 6f * k * moveAtten;
                        hdPitch += (3.5f - hum) * k;
                        hdYaw += 6f * k * moveAtten;
                        shPitchL += (-28f) * k;
                        shRollL += 14f * k;
                        elPitchL += (-54f) * k;
                        shPitchR += (-24f + hum * 1.5f) * k;
                        shRollR += 6f * k;
                        elPitchR += (-22f - hum) * k;
                        return;
                    }
                    case BlackHoleDept.Enforcer:
                    {
                        // Authoritarian intimidation power stance: broad flared shoulders, heavy shock-gauntlets ready.
                        float breath = math.sin(t * 2.6f) * 2.0f;
                        spPitch += (4.0f + breath) * k;
                        spYaw -= 7f * k * moveAtten;
                        hdPitch -= 3.5f * k;
                        hdYaw += 7f * k * moveAtten;
                        shPitchL += (-18f + breath) * k;
                        shRollL -= 14f * k;
                        elPitchL += (-34f - breath) * k;
                        shPitchR += (-20f - breath) * k;
                        shRollR += 14f * k;
                        elPitchR += (-36f + breath) * k;
                        return;
                    }
                }
            }

            // Default Civilian / Guard combat stance.
            {
                float bob = math.sin(t * 4.0f) * 2.1f;
                spPitch += (6.5f + bob) * k;
                spYaw -= 9f * k;
                hdPitch -= 4.5f * k;
                hdYaw += 9f * k;
                hdRoll += math.sin(t * 2.0f) * 2.2f * k;
                shPitchL += (-22f + bob * 1.6f) * k;
                shRollL -= 7f * k;
                elPitchL += (-36f - bob * 2.2f) * k;
                shPitchR += (-18f - bob * 1.6f) * k;
                shRollR += 7f * k;
                elPitchR += (-32f + bob * 2.2f) * k;
            }
        }

        private void ApplyCombatAttack(
            float actionU,
            ref float spPitch, ref float spYaw, ref float spRoll,
            ref float hdPitch, ref float hdYaw, ref float hdRoll,
            ref float shPitchL, ref float shRollL, ref float elPitchL,
            ref float shPitchR, ref float shRollR, ref float elPitchR)
        {
            float windUp = actionU < 0.30f ? math.sin(math.PI * (actionU / 0.30f)) : 0f;
            float strike = actionU >= 0.26f ? math.sin(math.PI * math.saturate((actionU - 0.26f) / 0.74f)) : 0f;
            float snapStrike = math.pow(math.max(0f, strike), 0.72f);

            if (_skeletonProfile == NpcSkeletonProfile.AmateurCombat)
            {
                // Explosive martial cross-strike with hip-to-shoulder torque and crisp off-hand guard tuck.
                spPitch += (-8f * windUp + 15f * snapStrike);
                spYaw += (16f * windUp - 26f * snapStrike);
                spRoll += (-4f * windUp + 6f * snapStrike);
                hdYaw += (-10f * windUp + 18f * snapStrike);
                hdRoll += (-5f * windUp + 6f * snapStrike);
                shPitchR += (24f * windUp - 56f * snapStrike);
                shRollR += (12f * windUp + 4f * snapStrike);
                elPitchR += (-34f * windUp + 26f * snapStrike);
                shPitchL += (-14f * windUp + 20f * snapStrike);
                elPitchL += (-28f * windUp - 18f * snapStrike);
                return;
            }

            if (_skeletonProfile == NpcSkeletonProfile.VillainCombat)
            {
                switch (_department)
                {
                    case BlackHoleDept.Vanguard:
                        // Heavy shield-shoulder ram followed by crushing right-arm sweep.
                        spPitch += (-5f * windUp + 16f * snapStrike);
                        spYaw += (14f * windUp - 24f * snapStrike);
                        shPitchL += (-16f * windUp - 22f * snapStrike);
                        elPitchL += (-24f * windUp - 26f * snapStrike);
                        shPitchR += (22f * windUp - 52f * snapStrike);
                        elPitchR += (-28f * windUp + 20f * snapStrike);
                        return;
                    case BlackHoleDept.Scout:
                        // Rapid double-beat recon jab (left feint -> right darting thrust).
                        float jab1 = actionU < 0.45f ? math.sin(math.PI * (actionU / 0.45f)) : 0f;
                        float jab2 = actionU >= 0.40f ? math.sin(math.PI * math.saturate((actionU - 0.40f) / 0.60f)) : 0f;
                        spPitch += 11f * (jab1 * 0.5f + jab2);
                        spYaw += (14f * jab1 - 22f * jab2);
                        hdYaw += (-10f * jab1 + 16f * jab2);
                        shPitchL -= 44f * jab1;
                        elPitchL += 22f * jab1;
                        shPitchR -= 52f * jab2;
                        elPitchR += 26f * jab2;
                        return;
                    case BlackHoleDept.Tech:
                        // Left wrist-console lock + right-hand directional energy cast recoil.
                        spPitch += (4f * windUp - 7f * snapStrike);
                        spYaw += (6f * windUp - 10f * snapStrike);
                        hdPitch += (-3f * snapStrike);
                        shPitchL -= 30f * (windUp + snapStrike * 0.7f);
                        elPitchL -= 50f * (windUp + snapStrike * 0.7f);
                        shPitchR += (12f * windUp - 48f * snapStrike);
                        elPitchR += (-24f * windUp + 24f * snapStrike);
                        return;
                    case BlackHoleDept.Enforcer:
                        // Heavy two-handed shock-gauntlet overhead slam!
                        spPitch += (-14f * windUp + 22f * snapStrike);
                        hdPitch += (-8f * windUp + 10f * snapStrike);
                        shPitchL += (-46f * windUp + 32f * snapStrike);
                        shRollL -= 12f * windUp;
                        elPitchL += (-24f * windUp + 16f * snapStrike);
                        shPitchR += (-46f * windUp + 32f * snapStrike);
                        shRollR += 12f * windUp;
                        elPitchR += (-24f * windUp + 16f * snapStrike);
                        return;
                }
            }

            // Default PA-23 Clash Royale 3-beat attack.
            spPitch += (-6f * windUp + 13f * snapStrike);
            spYaw += (12f * windUp - 20f * snapStrike);
            hdYaw += (-8f * windUp + 14f * snapStrike);
            hdRoll += (-4f * windUp + 5f * snapStrike);
            shPitchR += (18f * windUp - 48f * snapStrike);
            shRollR += (10f * windUp + 6f * snapStrike);
            elPitchR += (-26f * windUp + 18f * snapStrike);
            shPitchL += (-10f * windUp + 18f * snapStrike);
            elPitchL += (-22f * windUp - 16f * snapStrike);
        }

        private void ApplyCombatBlock(
            float actionEnv,
            ref float spPitch, ref float spYaw,
            ref float hdPitch, ref float hdYaw,
            ref float shPitchL, ref float shRollL, ref float elPitchL,
            ref float shPitchR, ref float shRollR, ref float elPitchR)
        {
            float brace = math.pow(math.max(0f, actionEnv), 0.72f);
            if (_skeletonProfile == NpcSkeletonProfile.AmateurCombat)
            {
                // Tight martial forearm-bracer X-guard with tucked chin.
                spPitch += 9f * brace;
                spYaw -= 8f * brace;
                hdPitch -= 6f * brace;
                hdYaw += 8f * brace;
                shPitchL -= 38f * brace;
                shRollL += 20f * brace;
                elPitchL -= 56f * brace;
                shPitchR -= 36f * brace;
                shRollR -= 20f * brace;
                elPitchR -= 54f * brace;
                return;
            }

            if (_skeletonProfile == NpcSkeletonProfile.VillainCombat && _department == BlackHoleDept.Vanguard)
            {
                // Fortified left-arm riot shield wall with braced torso.
                spPitch += 10f * brace;
                spYaw -= 16f * brace;
                hdYaw += 14f * brace;
                shPitchL -= 42f * brace;
                shRollL += 22f * brace;
                elPitchL -= 58f * brace;
                shPitchR -= 20f * brace;
                elPitchR -= 36f * brace;
                return;
            }

            spPitch += 6f * brace;
            hdPitch -= 4f * brace;
            shPitchL -= 32f * brace;
            shRollL += 16f * brace;
            elPitchL -= 48f * brace;
            shPitchR -= 32f * brace;
            shRollR -= 16f * brace;
            elPitchR -= 48f * brace;
        }

        private float ArmWalkScale(NpcMeshes.ArmPose pose, bool isLeft)
        {
            if (isLeft && _hasCane)
            {
                return 0.3f;
            }

            return pose switch
            {
                NpcMeshes.ArmPose.Hang => 1f,
                NpcMeshes.ArmPose.Hold => 0.32f,
                NpcMeshes.ArmPose.Raise => 0.08f,
                NpcMeshes.ArmPose.Lean => 0.35f,
                NpcMeshes.ArmPose.Reach => 0.4f,
                _ => 0.5f,
            };
        }

        private void ComputeIdleWork(
            out float spPitch, out float spYaw, out float spRoll,
            out float hdPitch, out float hdYaw, out float hdRoll,
            out float shPitchL, out float shRollL, out float elPitchL,
            out float shPitchR, out float shRollR, out float elPitchR)
        {
            float t = _idleTime;
            float v = _vigor;

            // Gentle universal breathing baseline so even unassigned residents feel alive.
            float breath = math.sin(t * 1.45f) * 1.6f * v;
            spPitch = breath;
            spYaw = math.sin(t * 0.52f) * 2.5f * v;
            spRoll = math.sin(t * 0.68f) * 1.2f * v;
            hdPitch = math.sin(t * 0.9f) * 2.2f * v;
            hdYaw = math.sin(t * 0.42f) * 9f * v;
            hdRoll = math.sin(t * 0.61f) * 2.4f * v;
            shPitchL = -math.sin(t * 0.95f) * 2.5f * v;
            shRollL = -1.5f * v;
            elPitchL = -5f * v;
            shPitchR = math.sin(t * 0.95f) * 2.5f * v;
            shRollR = 1.5f * v;
            elPitchR = -5f * v;

            switch (_role)
            {
                case NpcRole.Farmer:
                {
                    // Rhythmic hoe/crop tending beat with gentle crouch-lean.
                    float hoe = math.sin(t * 2.1f);
                    float pulse = SnapWave(hoe, 0.28f);
                    spPitch += (5.5f + 5.0f * pulse) * v;
                    spYaw = -pulse * 5.5f * v;
                    hdPitch = (6f + 3.5f * pulse) * v;
                    shPitchR = (-12f + 16f * pulse) * v;
                    elPitchR = (-18f + 18f * pulse) * v;
                    shPitchL = (-10f + 12f * pulse) * v;
                    elPitchL = (-16f + 12f * pulse) * v;
                    break;
                }

                case NpcRole.Forager:
                {
                    // Alert hunter stance: slight crouch and crisp periodic horizon scan.
                    float scan = math.sin(t * 0.75f) + 0.35f * math.sin(t * 1.5f);
                    spPitch += 3.5f * v;
                    spYaw = scan * 4f * v;
                    hdPitch = -2f + math.sin(t * 1.1f) * 2.5f * v;
                    hdYaw = math.clamp(scan * 15f * v, -24f, 24f);
                    shPitchL = (-4f + math.sin(t * 1.4f) * 4f) * v;
                    elPitchL = (-12f + math.cos(t * 1.4f) * 6f) * v;
                    shPitchR = (-5f - math.sin(t * 1.4f) * 4f) * v;
                    elPitchR = (-10f + math.sin(t * 2.1f) * 5f) * v;
                    break;
                }

                case NpcRole.Fisher:
                {
                    // Calm rod-tending sway with gentle line tug.
                    float sway = math.sin(t * 0.65f);
                    float tug = math.pow(math.max(0f, math.sin(t * 1.4f)), 3f);
                    spPitch = breath + sway * 2f * v - tug * 2.5f * v;
                    spRoll = sway * 2.2f * v;
                    hdPitch = (-2f + sway * 2f - tug * 3f) * v;
                    hdYaw = math.sin(t * 0.38f) * 7f * v;
                    shPitchR = (-8f - tug * 12f + sway * 4f) * v;
                    elPitchR = (-14f - tug * 15f) * v;
                    break;
                }

                case NpcRole.Miner:
                {
                    // Heavy pickaxe wind-up and strike beat with rest between swings.
                    float cycle = PulseWave(t * 0.45f, 0.65f);
                    float wind = SnapWave(math.sin(cycle * math.PI * 2f), 0.25f);
                    spPitch += (4.5f + 6.5f * wind) * v;
                    spYaw = -wind * 7.5f * v;
                    hdPitch = (5f + 5f * wind) * v;
                    shPitchR = (-16f + 23f * wind) * v;
                    shRollR = 4.5f * v;
                    elPitchR = (-22f + 25f * wind) * v;
                    shPitchL = -6f * v;
                    elPitchL = (-10f + 5f * wind) * v;
                    break;
                }

                case NpcRole.Artisan:
                {
                    // Crisp workshop hammer double-tap: forearm strikes while left arm steadies work.
                    float beat = math.sin(t * 4.4f) * 0.7f + math.sin(t * 2.2f) * 0.3f;
                    spPitch += (3f + 2f * beat) * v;
                    spYaw = -3f * v;
                    hdPitch = (7f + 3f * beat) * v;
                    hdYaw = -4f * v;
                    shPitchR = (-8f + 9f * beat) * v;
                    elPitchR = (-18f + 18f * beat) * v;
                    shPitchL = -10f * v;
                    elPitchL = (-16f + math.sin(t * 1.1f) * 4f) * v;
                    break;
                }

                case NpcRole.Merchant:
                {
                    // Welcoming hawking gestures: alternating expressive hand waves & friendly nods.
                    float g = math.sin(t * 1.9f);
                    float nod = math.sin(t * 2.6f) * 3f;
                    spPitch += (1.5f + math.sin(t * 1.3f) * 2f) * v;
                    spYaw = math.sin(t * 0.85f) * 6f * v;
                    hdPitch = nod * v;
                    hdYaw = math.sin(t * 0.9f) * 13f * v;
                    shPitchL = (-10f + g * 10f) * v;
                    shRollL = (-6f - math.max(0f, g) * 8f) * v;
                    elPitchL = (-18f - math.max(0f, g) * 12f) * v;
                    shPitchR = (-10f - g * 10f) * v;
                    shRollR = (6f + math.max(0f, -g) * 8f) * v;
                    elPitchR = (-18f - math.max(0f, -g) * 12f) * v;
                    break;
                }

                case NpcRole.Guard:
                {
                    // Disciplined upright sentry: slow perimeter scan and minimal torso sway.
                    float lookSweep = math.sin(t * 0.42f);
                    spPitch = breath * 0.5f - 1.5f * v;
                    spYaw = lookSweep * 3f * v;
                    spRoll = 0f;
                    hdPitch = -1.5f * v;
                    hdYaw = lookSweep * 18f * v;
                    hdRoll = 0f;
                    float brace = math.pow(math.max(0f, math.sin(t * 0.6f)), 6f);
                    shPitchR = -brace * 6f * v;
                    elPitchR = -brace * 8f * v;
                    shPitchL = -4f * v;
                    elPitchL = -8f * v;
                    break;
                }

                case NpcRole.Scholar:
                {
                    // Calm book study: head tilted down scanning pages left-right with thoughtful nods.
                    float scan = math.sin(t * 1.15f);
                    float page = math.pow(math.max(0f, math.sin(t * 0.45f)), 8f);
                    spPitch = breath * 0.7f + 2f * v;
                    spYaw = math.sin(t * 0.3f) * 2f * v;
                    hdPitch = (11f + math.sin(t * 0.9f) * 2.5f) * v;
                    hdYaw = scan * 7f * v;
                    hdRoll = math.sin(t * 0.5f) * 2.5f * v;
                    shPitchR = (-6f - page * 4f) * v;
                    elPitchR = (-14f - page * 6f) * v;
                    shPitchL = (-5f - page * 12f) * v;
                    elPitchL = (-12f - page * 16f) * v;
                    break;
                }

                case NpcRole.Cleric:
                {
                    // Serene prayer/blessing: slow ceremonial lift of staff arm and reverent head bow.
                    float prayer = 0.5f - 0.5f * math.cos(t * 0.75f);
                    spPitch = breath * 0.8f + math.sin(t * 0.5f) * 2.5f * v;
                    spRoll = math.sin(t * 0.35f) * 1.8f * v;
                    hdPitch = (6f - 10f * prayer) * v;
                    hdYaw = math.sin(t * 0.32f) * 5f * v;
                    shPitchR = (-4f - 10f * prayer) * v;
                    elPitchR = (-6f - 12f * prayer) * v;
                    shPitchL = (-6f - 6f * prayer) * v;
                    elPitchL = (-14f - 8f * prayer) * v;
                    break;
                }

                case NpcRole.Healer:
                {
                    // Attentive herb triage: gentle alternating mixing motions at chest height.
                    float mix = math.sin(t * 2.1f);
                    spPitch += 2.5f * v;
                    hdPitch = (6f + math.sin(t * 1.2f) * 2.5f) * v;
                    hdRoll = math.sin(t * 0.8f) * 4.5f * v;
                    hdYaw = math.sin(t * 0.7f) * 8f * v;
                    shPitchL = (-10f + mix * 6f) * v;
                    elPitchL = (-18f + math.cos(t * 2.1f) * 9f) * v;
                    shPitchR = (-10f - mix * 6f) * v;
                    elPitchR = (-18f - math.cos(t * 2.1f) * 9f) * v;
                    break;
                }

                case NpcRole.Laborer:
                {
                    // Heavy load poise: deep breath, weight shift, free left arm occasionally wipes brow.
                    float shift = math.sin(t * 0.7f);
                    float wipe = math.pow(math.max(0f, math.sin(t * 0.38f)), 10f);
                    spPitch = breath * 1.6f + 2f * v;
                    spRoll = shift * 2.8f * v;
                    hdPitch = (-1f + math.sin(t * 0.9f) * 2.5f) * v;
                    hdYaw = math.sin(t * 0.45f) * 7f * v;
                    shPitchL = (-3f - wipe * 24f) * v;
                    elPitchL = (-5f - wipe * 32f) * v;
                    shPitchR = 0f;
                    elPitchR = 0f;
                    break;
                }

                case NpcRole.Performer:
                {
                    // Upbeat lute strumming with rhythmic torso & head sway on the beat.
                    float beat = math.sin(t * 3.1f);
                    float strum = math.sin(t * 6.8f);
                    spPitch = breath + math.abs(beat) * 2.5f * v;
                    spYaw = beat * 6f * v;
                    spRoll = beat * 4.5f * v;
                    hdPitch = (3f + math.sin(t * 6.2f) * 3f) * v;
                    hdYaw = beat * 8f * v;
                    hdRoll = -beat * 4f * v;
                    shPitchR = (-6f + strum * 5f) * v;
                    elPitchR = (-14f + strum * 14f) * v;
                    shPitchL = (-8f + beat * 3f) * v;
                    elPitchL = (-14f + beat * 4f) * v;
                    break;
                }

                case NpcRole.Leader:
                {
                    // Dignified civic inspection: slow authoritative survey and measured left-hand gesture.
                    float survey = math.sin(t * 0.45f);
                    float gesture = math.pow(math.max(0f, math.sin(t * 0.55f + 1.2f)), 4f);
                    spPitch = breath * 0.7f - 1.5f * v;
                    spYaw = survey * 5f * v;
                    hdPitch = -1.5f * v;
                    hdYaw = survey * 16f * v;
                    shPitchL = (-4f - gesture * 16f) * v;
                    shRollL = -gesture * 7f * v;
                    elPitchL = (-8f - gesture * 16f) * v;
                    shPitchR = -gesture * 4f * v;
                    elPitchR = -gesture * 5f * v;
                    break;
                }
            }

            // Safety restraints so props attached to raised shoulders or grounded canes never clip or float awkwardly.
            if (_hasCane)
            {
                shPitchL *= 0.25f;
                shRollL *= 0.25f;
                elPitchL *= 0.25f;
            }

            if (_rightPose == NpcMeshes.ArmPose.Raise)
            {
                shPitchR *= 0.12f;
                shRollR = 0f;
                elPitchR *= 0.12f;
            }
        }

        // Maps [0, 1) cycle into an active work stroke during [0, activeFraction) and a calm pause afterwards.
        private static float PulseWave(float cycles, float activeFraction)
        {
            float f = math.frac(cycles);
            return f < activeFraction ? f / activeFraction : 0f;
        }

        private void BuildBoneWeights(Mesh mesh, in NpcMeshes.Rig rig)
        {
            List<Vector2> tags = _scratchUv2 ?? (_scratchUv2 = new List<Vector2>(512));
            List<Vector3> points = _scratchVertices ?? (_scratchVertices = new List<Vector3>(512));
            tags.Clear();
            points.Clear();
            mesh.GetUVs(1, tags);
            mesh.GetVertices(points);
            var weights = new BoneWeight[points.Count];
            float h = math.max(0.4f, rig.H);
            float waistY = rig.Waist.y;
            float chestY = rig.Chest.y;
            float neckY = rig.Neck.y;
            float kneeLY = rig.KneeL.y;
            float kneeRY = rig.KneeR.y;

            float3 shL = rig.ShoulderL, elL = rig.ElbowL, hdL = rig.HandL;
            float3 shR = rig.ShoulderR, elR = rig.ElbowR, hdR = rig.HandR;

            for (int i = 0; i < weights.Length; i++)
            {
                float tag = tags[i].x;
                float clothScale = tags[i].y;
                float3 p = points[i];

                if (clothScale < 0.9f)
                {
                    float knee = tag < 0f ? kneeLY : kneeRY;
                    int thigh = tag < 0f ? 1 : 3;
                    float limb = math.abs(tag) * clothScale * (1f - math.smoothstep(0.84f * LegLength, LegLength, p.y));
                    float shin = limb * (1f - math.smoothstep(knee - 0.09f * LegLength, knee + 0.09f * LegLength, p.y));
                    float bodyAndSpine = 1f - limb;
                    float spineShare = math.smoothstep(LegLength - 0.02f * h, waistY + 0.06f * h, p.y);
                    weights[i] = limb > 0.01f
                        ? MakeWeight(0, bodyAndSpine * (1f - spineShare) + bodyAndSpine * spineShare * 0.25f,
                            thigh, limb - shin,
                            thigh + 1, shin)
                        : MakeWeight(0, 1f - spineShare, 7, spineShare);
                    continue;
                }

                if (math.abs(tag) == 2f)
                {
                    bool leftFoot = tag < 0f;
                    int footBone = leftFoot ? 5 : 6;
                    int toeBone = leftFoot ? 20 : 21;
                    float toeW = math.smoothstep(0.03f * h, 0.08f * h, p.z);
                    weights[i] = MakeWeight(footBone, 1f - toeW, toeBone, toeW, 0, 0f);
                    continue;
                }

                if (math.abs(tag) == 1f)
                {
                    float knee = tag < 0f ? kneeLY : kneeRY;
                    int thigh = tag < 0f ? 1 : 3;
                    float limb = 1f - math.smoothstep(0.84f * LegLength, LegLength, p.y);
                    float shin = limb * (1f - math.smoothstep(knee - 0.09f * LegLength, knee + 0.09f * LegLength, p.y));
                    weights[i] = MakeWeight(0, 1f - limb, thigh, limb - shin, thigh + 1, shin);
                    continue;
                }

                if (math.abs(tag) == math.abs(NpcMeshes.ZoneHandR))
                {
                    weights[i] = new BoneWeight { boneIndex0 = tag < 0f ? 15 : 16, weight0 = 1f };
                    continue;
                }

                if (math.abs(tag) == math.abs(NpcMeshes.ZoneArmR))
                {
                    bool left = tag < 0f;
                    int shBone = left ? 9 : 11;
                    int elBone = left ? 10 : 12;
                    float3 sh = left ? shL : shR;
                    float3 el = left ? elL : elR;
                    float3 hd = left ? hdL : hdR;

                    float3 uDir = el - sh;
                    float uLenSq = math.max(1e-6f, math.lengthsq(uDir));
                    float tU = math.dot(p - sh, uDir) / uLenSq;

                    float3 fDir = hd - el;
                    float fLenSq = math.max(1e-6f, math.lengthsq(fDir));
                    float tF = math.dot(p - el, fDir) / fLenSq;

                    // Vertices past the elbow onto the forearm/hand belong cleanly to the elbow joint.
                    float elbowW = tU > 0.65f ? math.smoothstep(-0.18f, 0.18f, tF) : 0f;
                    float shoulderRootW = 1f - math.smoothstep(-0.08f, 0.22f, tU);
                    float shW = (1f - shoulderRootW) * (1f - elbowW);
                    int clavBone = left ? 18 : 19;
                    weights[i] = MakeWeight(clavBone, shoulderRootW, shBone, shW, elBone, elbowW);
                    continue;
                }

                float upperChestY = math.lerp(chestY, neckY, 0.52f);
                if (tag == NpcMeshes.ZoneHead)
                {
                    float neckW = math.smoothstep(upperChestY, neckY, p.y);
                    float headW = math.smoothstep(neckY - 0.01f * h, neckY + 0.05f * h, p.y);
                    weights[i] = MakeWeight(17, 1f - neckW, 14, neckW * (1f - headW), 8, neckW * headW);
                    continue;
                }

                // ZoneSpine and ZoneDefault: smooth transition Hips(0) -> Spine(7) -> Chest(13) -> UpperChest(17).
                float spW = math.smoothstep(LegLength, waistY + 0.04f * h, p.y);
                float chW = math.smoothstep(waistY + 0.02f * h, chestY - 0.02f * h, p.y);
                float uchW = math.smoothstep(chestY, upperChestY, p.y);
                if (p.y >= chestY - 0.01f * h)
                {
                    weights[i] = MakeWeight(7, (1f - chW) * spW, 13, chW * (1f - uchW), 17, chW * uchW);
                }
                else
                {
                    weights[i] = MakeWeight(0, 1f - spW, 7, spW * (1f - chW), 13, spW * chW);
                }
            }

            mesh.boneWeights = weights;
        }

        private static BoneWeight MakeWeight(int b0, float w0, int b1 = 0, float w1 = 0f, int b2 = 0, float w2 = 0f)
        {
            w0 = math.max(0f, w0);
            w1 = math.max(0f, w1);
            w2 = math.max(0f, w2);
            float sum = w0 + w1 + w2;
            if (sum <= 1e-6f)
            {
                return new BoneWeight { boneIndex0 = b0, weight0 = 1f };
            }

            w0 /= sum;
            w1 /= sum;
            w2 /= sum;

            var w = new BoneWeight
            {
                boneIndex0 = b0,
                weight0 = w0,
                boneIndex1 = b1,
                weight1 = w1,
                boneIndex2 = b2,
                weight2 = w2,
            };

            // Unity expects decreasing weights, including for renderers limited to fewer influences.
            if (w.weight2 > w.weight1) SwapLastTwo(ref w);
            if (w.weight1 > w.weight0)
            {
                (w.weight0, w.weight1) = (w.weight1, w.weight0);
                (w.boneIndex0, w.boneIndex1) = (w.boneIndex1, w.boneIndex0);
            }
            if (w.weight2 > w.weight1) SwapLastTwo(ref w);
            return w;
        }

        private static void SwapLastTwo(ref BoneWeight weights)
        {
            (weights.weight1, weights.weight2) = (weights.weight2, weights.weight1);
            (weights.boneIndex1, weights.boneIndex2) = (weights.boneIndex2, weights.boneIndex1);
        }

        private static Transform Joint(Transform parent, string name, float3 offset)
        {
            Transform joint = new GameObject(name).transform;
            joint.SetParent(parent, false);
            joint.localPosition = offset;
            return joint;
        }
    }
}
