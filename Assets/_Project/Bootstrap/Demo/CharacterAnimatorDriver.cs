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
        private static readonly int InCombatHash = Animator.StringToHash("InCombat");
        private static readonly int BlockingHash = Animator.StringToHash("IsBlocking");
        private static readonly int RollingHash = Animator.StringToHash("IsRolling");
        private static readonly int StaggeredHash = Animator.StringToHash("IsStaggered");
        private static readonly int GuardBrokenHash = Animator.StringToHash("IsGuardBroken");
        private static readonly int AttackTriggerHash = Animator.StringToHash("Attack");
        private static readonly int SwitchTriggerHash = Animator.StringToHash("MoveSetSwitch");

        private SphericalCharacter _character;
        private Animator _animator;
        private bool _hasInCombat;
        private bool _hasBlocking;
        private bool _hasRolling;
        private bool _hasStaggered;
        private bool _hasGuardBroken;
        private bool _hasAttackTrigger;
        private bool _hasSwitchTrigger;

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
            _hasInCombat = false;
            _hasBlocking = false;
            _hasRolling = false;
            _hasStaggered = false;
            _hasGuardBroken = false;
            _hasAttackTrigger = false;
            _hasSwitchTrigger = false;
            AnimatorControllerParameter[] parameters = animator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                int hash = parameters[i].nameHash;
                if (hash == InCombatHash) _hasInCombat = true;
                else if (hash == BlockingHash) _hasBlocking = true;
                else if (hash == RollingHash) _hasRolling = true;
                else if (hash == StaggeredHash) _hasStaggered = true;
                else if (hash == GuardBrokenHash) _hasGuardBroken = true;
                else if (hash == AttackTriggerHash) _hasAttackTrigger = true;
                else if (hash == SwitchTriggerHash) _hasSwitchTrigger = true;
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

        /// <summary>Fires the optional character attack trigger on player-cast moves.</summary>
        /// <remarks>Pre: none. Post: trigger set if present. Side effects: mutates Animator trigger.</remarks>
        public void TriggerAttack()
        {
            if (_animator != null && _hasAttackTrigger) _animator.SetTrigger(AttackTriggerHash);
        }

        /// <summary>Fires the optional move-set switch trigger when changing active follower stance.</summary>
        /// <remarks>Pre: none. Post: trigger set if present. Side effects: mutates Animator trigger.</remarks>
        public void TriggerMoveSetSwitch()
        {
            if (_animator != null && _hasSwitchTrigger) _animator.SetTrigger(SwitchTriggerHash);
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
            _animator.SetBool(GroundedHash, _character.IsGrounded);
        }
    }
}
