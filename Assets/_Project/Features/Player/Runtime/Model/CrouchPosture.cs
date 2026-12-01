using Cosmimera.Core.Contracts;
using Unity.Mathematics;

namespace Cosmimera.Player
{
    /// <summary>Player actions classified by whether they stay crouched or force standing up first.</summary>
    /// <remarks>
    /// REQ: docs/design/characters.md#動作清單, docs/design/art-asset-pipeline.md#動作.
    /// Pre: enum values cover grounded posture-sensitive actions.
    /// Post: Move, Roll, Jump, Block stay crouched; Attack, UseItem, Throw, Capture stand up before execution.
    /// Side effects: none.
    /// </remarks>
    public enum PostureActionKind
    {
        Move = 0,
        Roll = 1,
        Jump = 2,
        Block = 3,
        Attack = 4,
        UseItem = 5,
        Throw = 6,
        Capture = 7,
    }

    /// <summary>Pure C# state machine for ground crouch posture, speed scaling, and stand-up-before-action transitions.</summary>
    /// <remarks>
    /// Pre: timestamps passed to <see cref="OnActionRequested"/> and <see cref="TickStandUp"/> are non-negative ms.
    /// Post: crouch posture stays active for Move/Roll/Jump/Block and automatically clears before Attack/UseItem/Throw/Capture.
    /// Side effects: mutates value-type state fields only.
    /// </remarks>
    public struct CrouchPosture
    {
        /// <summary>Default grounded walk speed scale while crouched.</summary>
        /// <remarks>Pre: none. Post: in (0, 1]. Side effects: none.</remarks>
        public const float DefaultSpeedMultiplier = 0.55f;

        /// <summary>Default capsule collider height scale while crouched.</summary>
        /// <remarks>Pre: none. Post: in (0, 1]. Side effects: none.</remarks>
        public const float DefaultCapsuleHeightScale = 0.65f;

        /// <summary>Default stand-up transition window (ms) before executing Attack/Throw/Capture from crouch.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public const long DefaultStandUpTransitionMs = 120L;

        /// <summary>True while the character is currently crouched on the ground.</summary>
        /// <remarks>Pre: none. Post: false when airborne/waterborne or standing up for an action. Side effects: none.</remarks>
        public bool IsCrouching { get; private set; }

        /// <summary>True during the brief stand-up transition waiting to trigger <see cref="PendingAction"/>.</summary>
        /// <remarks>Pre: none. Post: cleared once <see cref="TickStandUp"/> reaches <see cref="StandUpReadyAtMs"/>. Side effects: none.</remarks>
        public bool IsStandingUpForAction { get; private set; }

        /// <summary>Action queued to execute once the stand-up transition completes.</summary>
        /// <remarks>Pre: none. Post: meaningful when <see cref="IsStandingUpForAction"/> is true. Side effects: none.</remarks>
        public PostureActionKind PendingAction { get; private set; }

        /// <summary>Timestamp (ms) when <see cref="PendingAction"/> becomes ready to execute.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long StandUpReadyAtMs { get; private set; }

        /// <summary>True when <paramref name="action"/> must stand up first rather than playing from crouch.</summary>
        /// <remarks>
        /// Pre: <paramref name="action"/> is a defined <see cref="PostureActionKind"/>.
        /// Post: returns true iff action is Attack, UseItem, Throw, or Capture.
        /// Side effects: none.
        /// </remarks>
        public static bool RequiresStandUp(PostureActionKind action) =>
            action == PostureActionKind.Attack ||
            action == PostureActionKind.UseItem ||
            action == PostureActionKind.Throw ||
            action == PostureActionKind.Capture;

        /// <summary>Toggles crouch posture when grounded and permitted; cancels crouch if disallowed.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: if <paramref name="canCrouch"/> is false, <see cref="IsCrouching"/> is false; otherwise toggles state and cancels any pending stand-up.
        /// Side effects: mutates posture state.
        /// </remarks>
        public bool TryToggle(bool canCrouch)
        {
            if (!canCrouch)
            {
                IsCrouching = false;
                IsStandingUpForAction = false;
                return false;
            }

            IsCrouching = !IsCrouching;
            IsStandingUpForAction = false;
            return IsCrouching;
        }

        /// <summary>Explicitly sets crouch posture, forcing stand when <paramref name="canCrouch"/> is false.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: <see cref="IsCrouching"/> equals <paramref name="crouching"/> &amp;&amp; <paramref name="canCrouch"/>; pending stand-up cleared.
        /// Side effects: mutates posture state.
        /// </remarks>
        public void SetCrouching(bool crouching, bool canCrouch)
        {
            IsCrouching = crouching && canCrouch;
            IsStandingUpForAction = false;
        }

        /// <summary>Clears crouch state if ground crouching is no longer permitted (e.g. swimming or flying).</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: if <paramref name="canCrouch"/> is false, <see cref="IsCrouching"/> is false.
        /// Side effects: mutates <see cref="IsCrouching"/> when disallowed.
        /// </remarks>
        public void CancelIfCannotCrouch(bool canCrouch)
        {
            if (!canCrouch)
            {
                IsCrouching = false;
            }
        }

        /// <summary>
        /// Evaluates an action request. If crouched and <paramref name="action"/> requires standing, exits crouch and queues stand-up completion.
        /// </summary>
        /// <remarks>
        /// Pre: <paramref name="nowMs"/> &gt;= 0; <paramref name="standUpDurationMs"/> &gt; 0.
        /// Post: returns true iff crouched and <see cref="RequiresStandUp"/>; when true, <see cref="IsCrouching"/> becomes false and
        ///       <see cref="IsStandingUpForAction"/> becomes true until <paramref name="nowMs"/> + <paramref name="standUpDurationMs"/>.
        /// Side effects: mutates posture and pending stand-up state.
        /// </remarks>
        public bool OnActionRequested(
            PostureActionKind action,
            long nowMs,
            long standUpDurationMs = DefaultStandUpTransitionMs)
        {
            Contract.Requires(nowMs >= 0L, "nowMs must be >= 0");
            Contract.Requires(standUpDurationMs > 0L, "standUpDurationMs must be > 0");

            if (!IsCrouching || !RequiresStandUp(action))
            {
                return false;
            }

            IsCrouching = false;
            IsStandingUpForAction = true;
            PendingAction = action;
            StandUpReadyAtMs = nowMs + standUpDurationMs;
            return true;
        }

        /// <summary>Advances the stand-up transition and outputs <paramref name="readyAction"/> when ready.</summary>
        /// <remarks>
        /// Pre: <paramref name="nowMs"/> &gt;= 0.
        /// Post: returns true and clears <see cref="IsStandingUpForAction"/> once <paramref name="nowMs"/> &gt;= <see cref="StandUpReadyAtMs"/>.
        /// Side effects: clears pending stand-up flag on completion.
        /// </remarks>
        public bool TickStandUp(long nowMs, out PostureActionKind readyAction)
        {
            Contract.Requires(nowMs >= 0L, "nowMs must be >= 0");

            if (IsStandingUpForAction && nowMs >= StandUpReadyAtMs)
            {
                IsStandingUpForAction = false;
                readyAction = PendingAction;
                return true;
            }

            readyAction = default;
            return false;
        }

        /// <summary>Returns the speed multiplier for the given posture.</summary>
        /// <remarks>
        /// Pre: <paramref name="crouchSpeedScale"/> is finite and in (0, 1].
        /// Post: returns <paramref name="crouchSpeedScale"/> when crouched, else 1.
        /// Side effects: none.
        /// </remarks>
        public static float ResolveSpeedMultiplier(bool isCrouching, float crouchSpeedScale = DefaultSpeedMultiplier)
        {
            Contract.Requires(
                math.isfinite(crouchSpeedScale) && crouchSpeedScale > 0f && crouchSpeedScale <= 1f,
                "crouchSpeedScale must be in (0, 1]");
            return isCrouching ? crouchSpeedScale : 1f;
        }

        /// <summary>Resolves the canonical animation clip ID for <paramref name="action"/> given posture.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns crouch_* clip IDs for Move/Roll/Jump/Block when crouched; standing clip IDs for all other cases.
        /// Side effects: none.
        /// </remarks>
        public static string ResolveActionClipId(PostureActionKind action, bool isCrouching)
        {
            if (isCrouching)
            {
                switch (action)
                {
                    case PostureActionKind.Move: return "crouch_move";
                    case PostureActionKind.Roll: return "crouch_roll";
                    case PostureActionKind.Jump: return "crouch_jump";
                    case PostureActionKind.Block: return "crouch_block";
                }
            }

            switch (action)
            {
                case PostureActionKind.Move: return "walk";
                case PostureActionKind.Roll: return "roll_dodge";
                case PostureActionKind.Jump: return "jump";
                case PostureActionKind.Block: return "block";
                case PostureActionKind.Attack: return "atk_melee_front";
                case PostureActionKind.UseItem: return "item_use_self";
                case PostureActionKind.Throw:
                case PostureActionKind.Capture: return "throw_card";
                default: return "idle";
            }
        }
    }
}
