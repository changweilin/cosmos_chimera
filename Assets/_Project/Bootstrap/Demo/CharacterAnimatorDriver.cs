using Cosmimera.Player;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>Drives a character Animator's locomotion and combat parameters from <see cref="SphericalCharacter"/> and combat state.</summary>
    /// <remarks>
    /// Pre: <see cref="Configure"/> is called with non-null character and animator before Update runs.
    /// Post: updates Speed (tangent speed m/s), IsGrounded, and any optional combat parameters present on the AnimatorController.
    /// Side effects: mutates Animator parameters only.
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

        private SphericalCharacter _character;
        private Animator _animator;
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
            _hasVisualChild = animator.transform != character.transform;
            if (_hasVisualChild)
            {
                _baseVisualLocalRot = animator.transform.localRotation;
            }

            _wasGrounded = character.IsGrounded;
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
            }
        }

        /// <summary>Updates combat boolean states on the character animator when the controller exposes those parameters.</summary>
        /// <remarks>Pre: none. Post: optional bool parameters synced. Side effects: mutates Animator bools.</remarks>
        public void SetCombatState(bool inCombat, bool blocking, bool rolling, bool staggered, bool guardBroken)
        {
            if (_animator == null) return;
            if (_hasInCombat) _animator.SetBool(InCombatHash, inCombat);
            if (_hasBlocking) _animator.SetBool(BlockingHash, blocking);
            if (_hasRolling) _animator.SetBool(RollingHash, rolling);
            if (_hasStaggered) _animator.SetBool(StaggeredHash, staggered);
            if (_hasGuardBroken) _animator.SetBool(GuardBrokenHash, guardBroken);
        }

        /// <summary>Updates the active shared weapon animation group integer on the animator.</summary>
        /// <remarks>Pre: none. Post: optional WeaponAnimGroup int synced. Side effects: mutates Animator int.</remarks>
        public void SetWeaponAnimGroup(int weaponAnimGroup)
        {
            if (_animator != null && _hasWeaponAnimGroup) _animator.SetInteger(WeaponAnimGroupHash, weaponAnimGroup);
        }

        /// <summary>Updates the held weapon type integer that selects weapon-type clips (character-anims.json, Q-A42).</summary>
        /// <remarks>Pre: weaponType >= 0 (WeaponType + 1; 0 = unarmed or untyped). Post: optional WeaponType int synced.
        /// Side effects: mutates Animator int.</remarks>
        public void SetWeaponType(int weaponType)
        {
            if (_animator != null && _hasWeaponType) _animator.SetInteger(WeaponTypeHash, weaponType);
        }

        /// <summary>Fires the optional character attack trigger on player-cast moves.</summary>
        /// <remarks>Pre: none. Post: trigger set if present. Side effects: mutates Animator trigger.</remarks>
        public void TriggerAttack()
        {
            if (_animator != null && _hasAttackTrigger) _animator.SetTrigger(AttackTriggerHash);
        }

        /// <summary>Fires the optional sword+shield guard-attack trigger on casts fired while blocking.</summary>
        /// <remarks>Pre: none. Post: trigger set if present. Side effects: mutates Animator trigger.</remarks>
        public void TriggerBlockAttack()
        {
            if (_animator != null && _hasBlockAttackTrigger) _animator.SetTrigger(BlockAttackTriggerHash);
        }

        /// <summary>Fires the optional move-set switch trigger when changing active follower stance.</summary>
        /// <remarks>Pre: none. Post: trigger set if present. Side effects: mutates Animator trigger.</remarks>
        public void TriggerMoveSetSwitch()
        {
            if (_animator != null && _hasSwitchTrigger) _animator.SetTrigger(SwitchTriggerHash);
        }

        /// <summary>Fires the optional stand-up transition trigger when rising from crouch before an action.</summary>
        /// <remarks>Pre: none. Post: trigger set if present. Side effects: mutates Animator trigger.</remarks>
        public void TriggerStandUp()
        {
            if (_animator != null && _hasStandUpTrigger) _animator.SetTrigger(StandUpTriggerHash);
        }

        /// <summary>Fires the optional item-use trigger (played from standing posture).</summary>
        /// <remarks>Pre: none. Post: trigger set if present. Side effects: mutates Animator trigger.</remarks>
        public void TriggerUseItem()
        {
            if (_animator != null && _hasUseItemTrigger) _animator.SetTrigger(UseItemTriggerHash);
        }

        /// <summary>Fires the optional capture-vessel throw trigger (played from standing posture).</summary>
        /// <remarks>Pre: none. Post: trigger set if present. Side effects: mutates Animator trigger.</remarks>
        public void TriggerThrowCapture()
        {
            if (_animator != null && _hasThrowCaptureTrigger) _animator.SetTrigger(ThrowCaptureTriggerHash);
        }

        private void Update()
        {
            if (_character == null || _animator == null)
            {
                return;
            }

            // Project onto the local tangent plane using transform.up (planet up) rather than Vector3.up.
            Vector3 tangentVelocity = Vector3.ProjectOnPlane(_character.Velocity, transform.up);
            _animator.SetFloat(SpeedHash, tangentVelocity.magnitude);
            bool grounded = _character.IsGrounded;
            _animator.SetBool(GroundedHash, grounded);
            if (_hasCrouching) _animator.SetBool(CrouchingHash, _character.IsCrouching);
            if (_hasGliding) _animator.SetBool(GlidingHash, _character.IsGliding);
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

            if (_wasGrounded && !grounded && _character.IsCrouching && _hasCrouchJumpTrigger)
            {
                _animator.SetTrigger(CrouchJumpTriggerHash);
            }

            _wasGrounded = grounded;
        }
    }
}
