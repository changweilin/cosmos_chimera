using Cosmimera.Player;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>Drives a character Animator's locomotion and combat parameters from <see cref="SphericalCharacter"/> and combat state.</summary>
    /// <remarks>
    /// Pre: <see cref="Configure"/> is called with non-null character and animator before Update runs.
    /// Post: updates Speed (tangent speed m/s), IsGrounded, and any optional combat parameters present on the AnimatorController.
    /// Side effects: updates Animator parameters and the local player reflection pose.
    /// </remarks>
    public sealed class CharacterAnimatorDriver : MonoBehaviour
    {
        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int GroundedHash = Animator.StringToHash("IsGrounded");
        private static readonly int CrouchingHash = Animator.StringToHash("IsCrouching");
        private static readonly int InCombatHash = Animator.StringToHash("InCombat");
        private static readonly int BlockingHash = Animator.StringToHash("IsBlocking");
        private static readonly int RollingHash = Animator.StringToHash("IsRolling");
        private static readonly int StaggeredHash = Animator.StringToHash("IsStaggered");
        private static readonly int GuardBrokenHash = Animator.StringToHash("IsGuardBroken");
        private static readonly int WeaponAnimGroupHash = Animator.StringToHash("WeaponAnimGroup");
        private static readonly int WeaponTypeHash = Animator.StringToHash("WeaponType");
        private static readonly int AttackTriggerHash = Animator.StringToHash("Attack");
        private static readonly int BlockAttackTriggerHash = Animator.StringToHash("BlockAttack");
        private static readonly int SwitchTriggerHash = Animator.StringToHash("MoveSetSwitch");
        private static readonly int StandUpTriggerHash = Animator.StringToHash("StandUp");
        private static readonly int CrouchJumpTriggerHash = Animator.StringToHash("CrouchJump");
        private static readonly int UseItemTriggerHash = Animator.StringToHash("UseItem");
        private static readonly int ThrowCaptureTriggerHash = Animator.StringToHash("ThrowCapture");
        private static readonly int GlidingHash = Animator.StringToHash("IsGliding");
        private static readonly int TalkingHash = Animator.StringToHash("IsTalking");
        private static readonly int BackpackOpenHash = Animator.StringToHash("IsBackpackOpen");
        private static readonly int DownedHash = Animator.StringToHash("IsDowned");
        private static readonly int VesselKindHash = Animator.StringToHash("VesselKind");
        private static readonly int PetSizeHash = Animator.StringToHash("PetSize");
        private static readonly int UseItemOtherTriggerHash = Animator.StringToHash("UseItemOther");
        private static readonly int TalkGestureTriggerHash = Animator.StringToHash("TalkGesture");
        private static readonly int HitReactTriggerHash = Animator.StringToHash("HitReact");
        private static readonly int SummonTriggerHash = Animator.StringToHash("Summon");
        private static readonly int RecallTriggerHash = Animator.StringToHash("Recall");
        private static readonly int CommandPointTriggerHash = Animator.StringToHash("CommandPoint");
        private static readonly int CommandAttackTriggerHash = Animator.StringToHash("CommandAttack");
        private static readonly int CommandRecallTriggerHash = Animator.StringToHash("CommandRecall");
        private static readonly int FieldDeployTriggerHash = Animator.StringToHash("FieldDeploy");
        private static readonly int PetTriggerHash = Animator.StringToHash("Pet");
        private static readonly int VictoryTriggerHash = Animator.StringToHash("Victory");
        private static readonly int DefeatedTriggerHash = Animator.StringToHash("Defeated");
        private static readonly int GetUpTriggerHash = Animator.StringToHash("GetUp");

        private SphericalCharacter _character;
        private Animator _animator;
        private static readonly int PoseId = Shader.PropertyToID("_CosmiPoolPose");
        private static readonly int PoseValidId = Shader.PropertyToID("_CosmiPoolPoseValid");
        private static readonly HumanBodyBones[] PoolBones =
        {
            HumanBodyBones.Hips, HumanBodyBones.Chest, HumanBodyBones.Head,
            HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
            HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
            HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
            HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot,
            HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.RightMiddleIntermediate,
            HumanBodyBones.LeftToes, HumanBodyBones.RightToes,
        };
        private Transform[] _joints;
        private float _glideReach;
        private readonly Vector4[] _pose = new Vector4[PoolBones.Length];

        private void BindPoolPose(Animator animator)
        {
            _joints = null;
            Shader.SetGlobalFloat(PoseValidId, 0f);
            if (!animator.avatar || !animator.avatar.isValid || !animator.isHuman) return;
            var joints = new Transform[PoolBones.Length];
            for (int i = 0; i < joints.Length; i++)
            {
                joints[i] = animator.GetBoneTransform(PoolBones[i]);
                // Optional digits collapse to their wrist/ankle on simpler humanoid avatars.
                if (!joints[i] && i >= 15) joints[i] = joints[5 + (i - 15) * 3];
                if (!joints[i]) return;
            }
            _joints = joints;
        }

        // Sample after Mecanim. Non-humanoid or incomplete rigs retain the analytic silhouette.
        private void LateUpdate()
        {
            if (_joints == null) return;
            for (int i = 0; i < _joints.Length; i++)
            {
                if (!_joints[i])
                {
                    _joints = null;
                    Shader.SetGlobalFloat(PoseValidId, 0f);
                    return;
                }
            }

            // The airborne clip ends after one second. Reach for the carrier while airborne,
            // preserving Mecanim's hand twist and blending back to the landing pose.
            _glideReach = Mathf.MoveTowards(_glideReach, _character.IsGliding ? 1f : 0f, Time.deltaTime * 6f);
            if (_glideReach > 0f)
            {
                float lift = 0.08f * Mathf.Sin(Time.time * 4.2f);
                ReachForGlider(3, -1f, lift);
                ReachForGlider(6, 1f, lift);
            }
            for (int i = 0; i < _joints.Length; i++)
            {
                _pose[i] = _joints[i].position;
            }
            Shader.SetGlobalVectorArray(PoseId, _pose);
            Shader.SetGlobalFloat(PoseValidId, 1f);
        }

        private void ReachForGlider(int shoulder, float side, float lift)
        {
            Quaternion bank = Quaternion.AngleAxis(-_character.GlideBankAngleDeg, transform.forward);
            Vector3 outward = transform.right * side;
            Vector3 upper = bank * (transform.up + outward * (0.42f + lift) + transform.forward * 0.24f);
            Vector3 lower = bank * (transform.up - outward * 0.12f - transform.forward * (0.18f + lift));
            AimBone(shoulder, upper);
            AimBone(shoulder + 1, lower);
        }

        private void AimBone(int index, Vector3 direction)
        {
            Transform joint = _joints[index];
            Vector3 axis = _joints[index + 1].position - joint.position;
            Quaternion turn = Quaternion.FromToRotation(axis, direction);
            joint.rotation = Quaternion.Slerp(Quaternion.identity, turn, _glideReach) * joint.rotation;
        }

        private void OnDisable()
        {
            _glideReach = 0f;
            Shader.SetGlobalFloat(PoseValidId, 0f);
        }
        private Quaternion _baseVisualLocalRot;
        private bool _hasVisualChild;
        private bool _hasGliding;
        private bool _hasCrouching;
        private bool _hasInCombat;
        private bool _hasBlocking;
        private bool _hasRolling;
        private bool _hasStaggered;
        private bool _hasGuardBroken;
        private bool _hasWeaponAnimGroup;
        private bool _hasWeaponType;
        private bool _hasAttackTrigger;
        private bool _hasBlockAttackTrigger;
        private bool _hasSwitchTrigger;
        private bool _hasStandUpTrigger;
        private bool _hasCrouchJumpTrigger;
        private bool _hasUseItemTrigger;
        private bool _hasThrowCaptureTrigger;
        private bool _hasTalking;
        private bool _hasBackpackOpen;
        private bool _hasDowned;
        private bool _hasVesselKind;
        private bool _hasPetSize;
        private bool _hasUseItemOtherTrigger;
        private bool _hasTalkGestureTrigger;
        private bool _hasHitReactTrigger;
        private bool _hasSummonTrigger;
        private bool _hasRecallTrigger;
        private bool _hasCommandPointTrigger;
        private bool _hasCommandAttackTrigger;
        private bool _hasCommandRecallTrigger;
        private bool _hasFieldDeployTrigger;
        private bool _hasPetTrigger;
        private bool _hasVictoryTrigger;
        private bool _hasDefeatedTrigger;
        private bool _hasGetUpTrigger;
        private bool _combatRolling;
        private bool _wasGrounded;

        /// <summary>Binds the driver to <paramref name="character"/> and <paramref name="animator"/>.</summary>
        /// <remarks>
        /// Pre: character != null; animator != null.
        /// Post: driver is ready to update animator parameters on each Update.
        /// Side effects: stores references and caches available optional animator parameters.
        /// </remarks>
        public void Configure(SphericalCharacter character, Animator animator)
        {
            Core.Contracts.Contract.Requires(character != null && animator != null,
                "character and animator are required");
            _character = character;
            _animator = animator;
            BindPoolPose(animator);
            _hasCrouching = false;
            _hasInCombat = false;
            _hasBlocking = false;
            _hasRolling = false;
            _hasStaggered = false;
            _hasGuardBroken = false;
            _hasWeaponAnimGroup = false;
            _hasWeaponType = false;
            _hasAttackTrigger = false;
            _hasBlockAttackTrigger = false;
            _hasSwitchTrigger = false;
            _hasStandUpTrigger = false;
            _hasCrouchJumpTrigger = false;
            _hasUseItemTrigger = false;
            _hasThrowCaptureTrigger = false;
            _hasGliding = false;
            _hasTalking = false;
            _hasBackpackOpen = false;
            _hasDowned = false;
            _hasVesselKind = false;
            _hasPetSize = false;
            _hasUseItemOtherTrigger = false;
            _hasTalkGestureTrigger = false;
            _hasHitReactTrigger = false;
            _hasSummonTrigger = false;
            _hasRecallTrigger = false;
            _hasCommandPointTrigger = false;
            _hasCommandAttackTrigger = false;
            _hasCommandRecallTrigger = false;
            _hasFieldDeployTrigger = false;
            _hasPetTrigger = false;
            _hasVictoryTrigger = false;
            _hasDefeatedTrigger = false;
            _hasGetUpTrigger = false;
            _combatRolling = false;
            _hasVisualChild = animator.transform != character.transform;
            if (_hasVisualChild)
            {
                _baseVisualLocalRot = animator.transform.localRotation;
            }

            _wasGrounded = character.IsGrounded;
            if (animator.runtimeAnimatorController == null)
            {
                return;
            }

            AnimatorControllerParameter[] parameters = animator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                int hash = parameters[i].nameHash;
                if (hash == CrouchingHash) _hasCrouching = true;
                else if (hash == InCombatHash) _hasInCombat = true;
                else if (hash == BlockingHash) _hasBlocking = true;
                else if (hash == RollingHash) _hasRolling = true;
                else if (hash == StaggeredHash) _hasStaggered = true;
                else if (hash == GuardBrokenHash) _hasGuardBroken = true;
                else if (hash == WeaponAnimGroupHash) _hasWeaponAnimGroup = true;
                else if (hash == WeaponTypeHash) _hasWeaponType = true;
                else if (hash == AttackTriggerHash) _hasAttackTrigger = true;
                else if (hash == BlockAttackTriggerHash) _hasBlockAttackTrigger = true;
                else if (hash == SwitchTriggerHash) _hasSwitchTrigger = true;
                else if (hash == StandUpTriggerHash) _hasStandUpTrigger = true;
                else if (hash == CrouchJumpTriggerHash) _hasCrouchJumpTrigger = true;
                else if (hash == UseItemTriggerHash) _hasUseItemTrigger = true;
                else if (hash == ThrowCaptureTriggerHash) _hasThrowCaptureTrigger = true;
                else if (hash == GlidingHash) _hasGliding = true;
                else if (hash == TalkingHash) _hasTalking = true;
                else if (hash == BackpackOpenHash) _hasBackpackOpen = true;
                else if (hash == DownedHash) _hasDowned = true;
                else if (hash == VesselKindHash) _hasVesselKind = true;
                else if (hash == PetSizeHash) _hasPetSize = true;
                else if (hash == UseItemOtherTriggerHash) _hasUseItemOtherTrigger = true;
                else if (hash == TalkGestureTriggerHash) _hasTalkGestureTrigger = true;
                else if (hash == HitReactTriggerHash) _hasHitReactTrigger = true;
                else if (hash == SummonTriggerHash) _hasSummonTrigger = true;
                else if (hash == RecallTriggerHash) _hasRecallTrigger = true;
                else if (hash == CommandPointTriggerHash) _hasCommandPointTrigger = true;
                else if (hash == CommandAttackTriggerHash) _hasCommandAttackTrigger = true;
                else if (hash == CommandRecallTriggerHash) _hasCommandRecallTrigger = true;
                else if (hash == FieldDeployTriggerHash) _hasFieldDeployTrigger = true;
                else if (hash == PetTriggerHash) _hasPetTrigger = true;
                else if (hash == VictoryTriggerHash) _hasVictoryTrigger = true;
                else if (hash == DefeatedTriggerHash) _hasDefeatedTrigger = true;
                else if (hash == GetUpTriggerHash) _hasGetUpTrigger = true;
            }
        }

        private bool IsReady => _animator != null && _animator.runtimeAnimatorController != null;

        /// <summary>Updates combat boolean states on the character animator when the controller exposes those parameters.</summary>
        /// <remarks>Pre: none. Post: optional bool parameters synced. Side effects: mutates Animator bools.</remarks>
        public void SetCombatState(bool inCombat, bool blocking, bool rolling, bool staggered, bool guardBroken)
        {
            _combatRolling = rolling;
            if (!IsReady) return;
            if (_hasInCombat) _animator.SetBool(InCombatHash, inCombat);
            if (_hasBlocking) _animator.SetBool(BlockingHash, blocking);
            if (_hasRolling) _animator.SetBool(RollingHash, rolling || (_character != null && _character.IsRolling));
            if (_hasStaggered) _animator.SetBool(StaggeredHash, staggered);
            if (_hasGuardBroken) _animator.SetBool(GuardBrokenHash, guardBroken);
        }

        /// <summary>Updates the active shared weapon animation group integer on the animator.</summary>
        /// <remarks>Pre: none. Post: optional WeaponAnimGroup int synced. Side effects: mutates Animator int.</remarks>
        public void SetWeaponAnimGroup(int weaponAnimGroup)
        {
            if (IsReady && _hasWeaponAnimGroup) _animator.SetInteger(WeaponAnimGroupHash, weaponAnimGroup);
        }

        /// <summary>Updates the held weapon type integer that selects weapon-type clips (character-anims.json, Q-A42).</summary>
        /// <remarks>Pre: weaponType >= 0 (WeaponType + 1; 0 = unarmed or untyped). Post: optional WeaponType int synced.
        /// Side effects: mutates Animator int.</remarks>
        public void SetWeaponType(int weaponType)
        {
            if (IsReady && _hasWeaponType) _animator.SetInteger(WeaponTypeHash, weaponType);
        }

        /// <summary>Fires the optional character attack trigger on player-cast moves.</summary>
        /// <remarks>Pre: none. Post: trigger set if present. Side effects: mutates Animator trigger.</remarks>
        public void TriggerAttack()
        {
            if (IsReady && _hasAttackTrigger) _animator.SetTrigger(AttackTriggerHash);
        }

        /// <summary>Fires the optional sword+shield guard-attack trigger on casts fired while blocking.</summary>
        /// <remarks>Pre: none. Post: trigger set if present. Side effects: mutates Animator trigger.</remarks>
        public void TriggerBlockAttack()
        {
            if (IsReady && _hasBlockAttackTrigger) _animator.SetTrigger(BlockAttackTriggerHash);
        }

        /// <summary>Fires the optional move-set switch trigger when changing active follower stance.</summary>
        /// <remarks>Pre: none. Post: trigger set if present. Side effects: mutates Animator trigger.</remarks>
        public void TriggerMoveSetSwitch()
        {
            if (IsReady && _hasSwitchTrigger) _animator.SetTrigger(SwitchTriggerHash);
        }

        /// <summary>Fires the optional stand-up transition trigger when rising from crouch before an action.</summary>
        /// <remarks>Pre: none. Post: trigger set if present. Side effects: mutates Animator trigger.</remarks>
        public void TriggerStandUp()
        {
            if (IsReady && _hasStandUpTrigger) _animator.SetTrigger(StandUpTriggerHash);
        }

        /// <summary>Fires the optional item-use trigger (played from standing posture).</summary>
        /// <remarks>Pre: none. Post: trigger set if present. Side effects: mutates Animator trigger.</remarks>
        public void TriggerUseItem()
        {
            if (IsReady && _hasUseItemTrigger) _animator.SetTrigger(UseItemTriggerHash);
        }

        /// <summary>Fires the optional capture-vessel throw trigger (played from standing posture).</summary>
        /// <remarks>Pre: none. Post: trigger set if present. Side effects: mutates Animator trigger.</remarks>
        public void TriggerThrowCapture()
        {
            if (IsReady && _hasThrowCaptureTrigger) _animator.SetTrigger(ThrowCaptureTriggerHash);
        }

        /// <summary>Updates whether the character is in a dialogue idle stance.</summary>
        /// <remarks>Pre: none. Post: IsTalking bool synced if present. Side effects: mutates Animator bool.</remarks>
        public void SetTalking(bool talking)
        {
            if (IsReady && _hasTalking) _animator.SetBool(TalkingHash, talking);
        }

        /// <summary>Fires a conversational gesture trigger while talking.</summary>
        /// <remarks>Pre: none. Post: TalkGesture trigger set if present. Side effects: mutates Animator trigger.</remarks>
        public void TriggerTalkGesture()
        {
            if (IsReady && _hasTalkGestureTrigger) _animator.SetTrigger(TalkGestureTriggerHash);
        }

        /// <summary>Updates whether the backpack/journal menu pose is active.</summary>
        /// <remarks>Pre: none. Post: IsBackpackOpen bool synced if present. Side effects: mutates Animator bool.</remarks>
        public void SetBackpackOpen(bool open)
        {
            if (IsReady && _hasBackpackOpen) _animator.SetBool(BackpackOpenHash, open);
        }

        /// <summary>Updates whether the character is knocked down.</summary>
        /// <remarks>Pre: none. Post: IsDowned bool synced if present. Side effects: mutates Animator bool.</remarks>
        public void SetDowned(bool downed)
        {
            if (IsReady && _hasDowned) _animator.SetBool(DownedHash, downed);
        }

        /// <summary>Switches Animator update mode between scaled and unscaled time for paused overlays.</summary>
        /// <remarks>Pre: none. Post: Animator.updateMode updated if Animator is non-null. Side effects: mutates Animator updateMode.</remarks>
        public void SetUnscaledAnimation(bool unscaled)
        {
            if (_animator != null)
            {
                _animator.updateMode = unscaled ? AnimatorUpdateMode.UnscaledTime : AnimatorUpdateMode.Normal;
            }
        }

        /// <summary>Sets the capture-vessel variant index (0=TalismanCard, 1=GlassBead, 2=MagicCube).</summary>
        /// <remarks>Pre: vesselKind &gt;= 0. Post: VesselKind int synced if present. Side effects: mutates Animator int.</remarks>
        public void SetVesselKind(int vesselKind)
        {
            if (IsReady && _hasVesselKind) _animator.SetInteger(VesselKindHash, vesselKind);
        }

        /// <summary>Fires the item-use trigger targeting an ally or creature.</summary>
        /// <remarks>Pre: none. Post: UseItemOther trigger set if present. Side effects: mutates Animator trigger.</remarks>
        public void TriggerUseItemOther()
        {
            if (IsReady && _hasUseItemOtherTrigger) _animator.SetTrigger(UseItemOtherTriggerHash);
        }

        /// <summary>Fires the hit-reaction flinch trigger.</summary>
        /// <remarks>Pre: none. Post: HitReact trigger set if present. Side effects: mutates Animator trigger.</remarks>
        public void TriggerHitReact()
        {
            if (IsReady && _hasHitReactTrigger) _animator.SetTrigger(HitReactTriggerHash);
        }

        /// <summary>Fires the creature summon gesture trigger.</summary>
        /// <remarks>Pre: none. Post: Summon trigger set if present. Side effects: mutates Animator trigger.</remarks>
        public void TriggerSummon()
        {
            if (IsReady && _hasSummonTrigger) _animator.SetTrigger(SummonTriggerHash);
        }

        /// <summary>Fires the creature recall gesture trigger.</summary>
        /// <remarks>Pre: none. Post: Recall trigger set if present. Side effects: mutates Animator trigger.</remarks>
        public void TriggerRecall()
        {
            if (IsReady && _hasRecallTrigger) _animator.SetTrigger(RecallTriggerHash);
        }

        /// <summary>Fires the directional command-point gesture trigger.</summary>
        /// <remarks>Pre: none. Post: CommandPoint trigger set if present. Side effects: mutates Animator trigger.</remarks>
        public void TriggerCommandPoint()
        {
            if (IsReady && _hasCommandPointTrigger) _animator.SetTrigger(CommandPointTriggerHash);
        }

        /// <summary>Fires the aggressive attack-order gesture trigger.</summary>
        /// <remarks>Pre: none. Post: CommandAttack trigger set if present. Side effects: mutates Animator trigger.</remarks>
        public void TriggerCommandAttack()
        {
            if (IsReady && _hasCommandAttackTrigger) _animator.SetTrigger(CommandAttackTriggerHash);
        }

        /// <summary>Fires the retreat/recall-command gesture trigger.</summary>
        /// <remarks>Pre: none. Post: CommandRecall trigger set if present. Side effects: mutates Animator trigger.</remarks>
        public void TriggerCommandRecall()
        {
            if (IsReady && _hasCommandRecallTrigger) _animator.SetTrigger(CommandRecallTriggerHash);
        }

        /// <summary>Fires the field deployment gesture trigger (traps, campfires).</summary>
        /// <remarks>Pre: none. Post: FieldDeploy trigger set if present. Side effects: mutates Animator trigger.</remarks>
        public void TriggerFieldDeploy()
        {
            if (IsReady && _hasFieldDeployTrigger) _animator.SetTrigger(FieldDeployTriggerHash);
        }

        /// <summary>Fires the creature petting trigger selected by <paramref name="sizeClass"/> (0=XS..4=XL).</summary>
        /// <remarks>Pre: sizeClass in [0, 4]. Post: PetSize int and Pet trigger set if present. Side effects: mutates Animator parameters.</remarks>
        public void TriggerPet(int sizeClass)
        {
            if (!IsReady) return;
            if (_hasPetSize) _animator.SetInteger(PetSizeHash, Mathf.Clamp(sizeClass, 0, 4));
            if (_hasPetTrigger) _animator.SetTrigger(PetTriggerHash);
        }

        /// <summary>Fires the victory celebration trigger.</summary>
        /// <remarks>Pre: none. Post: Victory trigger set if present. Side effects: mutates Animator trigger.</remarks>
        public void TriggerVictory()
        {
            if (IsReady && _hasVictoryTrigger) _animator.SetTrigger(VictoryTriggerHash);
        }

        /// <summary>Fires the defeat pose trigger.</summary>
        /// <remarks>Pre: none. Post: Defeated trigger set if present. Side effects: mutates Animator trigger.</remarks>
        public void TriggerDefeated()
        {
            if (IsReady && _hasDefeatedTrigger) _animator.SetTrigger(DefeatedTriggerHash);
        }

        /// <summary>Fires the get-up recovery trigger.</summary>
        /// <remarks>Pre: none. Post: GetUp trigger set if present. Side effects: mutates Animator trigger.</remarks>
        public void TriggerGetUp()
        {
            if (IsReady && _hasGetUpTrigger) _animator.SetTrigger(GetUpTriggerHash);
        }

        private void Update()
        {
            if (_character == null || _animator == null)
            {
                return;
            }

            if (_animator.runtimeAnimatorController != null)
            {
                // Project onto the local tangent plane using transform.up (planet up) rather than Vector3.up.
                Vector3 tangentVelocity = Vector3.ProjectOnPlane(_character.Velocity, transform.up);
                _animator.SetFloat(SpeedHash, tangentVelocity.magnitude);
                bool grounded = _character.IsGrounded;
                _animator.SetBool(GroundedHash, grounded);
                if (_hasCrouching) _animator.SetBool(CrouchingHash, _character.IsCrouching);
                if (_hasRolling) _animator.SetBool(RollingHash, _character.IsRolling || _combatRolling);
                if (_hasGliding) _animator.SetBool(GlidingHash, _character.IsGliding);

                if (_wasGrounded && !grounded && _character.IsCrouching && _hasCrouchJumpTrigger)
                {
                    _animator.SetTrigger(CrouchJumpTriggerHash);
                }

                _wasGrounded = grounded;
            }
            else
            {
                _wasGrounded = _character.IsGrounded;
            }

            if (_hasVisualChild)
            {
                if (_character.IsGliding)
                {
                    Quaternion tilt = Quaternion.Euler(14f, 0f, -_character.GlideBankAngleDeg * 0.65f);
                    _animator.transform.localRotation = Quaternion.Slerp(_animator.transform.localRotation,
                        _baseVisualLocalRot * tilt, Mathf.Clamp01(Time.deltaTime * 10f));
                }
                else
                {
                    _animator.transform.localRotation = Quaternion.Slerp(_animator.transform.localRotation,
                        _baseVisualLocalRot, Mathf.Clamp01(Time.deltaTime * 12f));
                }
            }
        }
    }
}
