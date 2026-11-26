using Cosmimera.Core.Contracts;
using NUnit.Framework;

namespace Cosmimera.Player.Tests
{
    public sealed class CrouchPostureTests
    {
        [Test]
        public void TryToggle_and_SetCrouching_respect_canCrouch_and_CancelIfCannotCrouch()
        {
            var posture = new CrouchPosture();
            Assert.That(posture.IsCrouching, Is.False);

            Assert.That(posture.TryToggle(canCrouch: true), Is.True);
            Assert.That(posture.IsCrouching, Is.True);

            Assert.That(posture.TryToggle(canCrouch: true), Is.False);
            Assert.That(posture.IsCrouching, Is.False);

            Assert.That(posture.TryToggle(canCrouch: false), Is.False);
            Assert.That(posture.IsCrouching, Is.False);

            posture.SetCrouching(true, canCrouch: true);
            Assert.That(posture.IsCrouching, Is.True);

            posture.CancelIfCannotCrouch(canCrouch: false);
            Assert.That(posture.IsCrouching, Is.False);
        }

        [Test]
        public void Speed_multiplier_scales_walk_speed_when_crouched_and_rejects_invalid_scale()
        {
            Assert.That(CrouchPosture.ResolveSpeedMultiplier(isCrouching: false), Is.EqualTo(1f));
            Assert.That(
                CrouchPosture.ResolveSpeedMultiplier(isCrouching: true),
                Is.EqualTo(CrouchPosture.DefaultSpeedMultiplier));
            Assert.That(CrouchPosture.ResolveSpeedMultiplier(isCrouching: true, 0.7f), Is.EqualTo(0.7f));

            Assert.Throws<ContractException>(() => CrouchPosture.ResolveSpeedMultiplier(true, 0f));
            Assert.Throws<ContractException>(() => CrouchPosture.ResolveSpeedMultiplier(true, -0.5f));
            Assert.Throws<ContractException>(() => CrouchPosture.ResolveSpeedMultiplier(true, 1.5f));
            Assert.Throws<ContractException>(() => CrouchPosture.ResolveSpeedMultiplier(true, float.NaN));
        }

        [Test]
        public void RequiresStandUp_distinguishes_crouch_compatible_from_stand_first_actions()
        {
            Assert.That(CrouchPosture.RequiresStandUp(PostureActionKind.Move), Is.False);
            Assert.That(CrouchPosture.RequiresStandUp(PostureActionKind.Roll), Is.False);
            Assert.That(CrouchPosture.RequiresStandUp(PostureActionKind.Jump), Is.False);
            Assert.That(CrouchPosture.RequiresStandUp(PostureActionKind.Block), Is.False);

            Assert.That(CrouchPosture.RequiresStandUp(PostureActionKind.Attack), Is.True);
            Assert.That(CrouchPosture.RequiresStandUp(PostureActionKind.UseItem), Is.True);
            Assert.That(CrouchPosture.RequiresStandUp(PostureActionKind.Throw), Is.True);
            Assert.That(CrouchPosture.RequiresStandUp(PostureActionKind.Capture), Is.True);
        }

        [Test]
        public void ResolveActionClipId_returns_crouch_clips_only_for_move_roll_jump_block()
        {
            Assert.That(CrouchPosture.ResolveActionClipId(PostureActionKind.Move, true), Is.EqualTo("crouch_move"));
            Assert.That(CrouchPosture.ResolveActionClipId(PostureActionKind.Roll, true), Is.EqualTo("crouch_roll"));
            Assert.That(CrouchPosture.ResolveActionClipId(PostureActionKind.Jump, true), Is.EqualTo("crouch_jump"));
            Assert.That(CrouchPosture.ResolveActionClipId(PostureActionKind.Block, true), Is.EqualTo("crouch_block"));

            Assert.That(CrouchPosture.ResolveActionClipId(PostureActionKind.Move, false), Is.EqualTo("walk"));
            Assert.That(CrouchPosture.ResolveActionClipId(PostureActionKind.Roll, false), Is.EqualTo("roll_dodge"));
            Assert.That(CrouchPosture.ResolveActionClipId(PostureActionKind.Jump, false), Is.EqualTo("jump"));
            Assert.That(CrouchPosture.ResolveActionClipId(PostureActionKind.Block, false), Is.EqualTo("block"));

            Assert.That(CrouchPosture.ResolveActionClipId(PostureActionKind.Attack, true), Is.EqualTo("atk_melee_front"));
            Assert.That(CrouchPosture.ResolveActionClipId(PostureActionKind.UseItem, true), Is.EqualTo("item_use_self"));
            Assert.That(CrouchPosture.ResolveActionClipId(PostureActionKind.Throw, true), Is.EqualTo("throw_card"));
            Assert.That(CrouchPosture.ResolveActionClipId(PostureActionKind.Capture, true), Is.EqualTo("throw_card"));
        }

        [Test]
        public void OnActionRequested_stays_crouched_for_move_roll_jump_block_and_stands_up_for_attack_item_throw_capture()
        {
            var posture = new CrouchPosture();
            posture.SetCrouching(true, canCrouch: true);

            foreach (PostureActionKind stayAction in new[]
            {
                PostureActionKind.Move,
                PostureActionKind.Roll,
                PostureActionKind.Jump,
                PostureActionKind.Block,
            })
            {
                Assert.That(posture.OnActionRequested(stayAction, 100L), Is.False);
                Assert.That(posture.IsCrouching, Is.True);
                Assert.That(posture.IsStandingUpForAction, Is.False);
            }

            foreach (PostureActionKind standAction in new[]
            {
                PostureActionKind.Attack,
                PostureActionKind.UseItem,
                PostureActionKind.Throw,
                PostureActionKind.Capture,
            })
            {
                posture.SetCrouching(true, canCrouch: true);
                Assert.That(posture.OnActionRequested(standAction, 1000L, 120L), Is.True);
                Assert.That(posture.IsCrouching, Is.False);
                Assert.That(posture.IsStandingUpForAction, Is.True);
                Assert.That(posture.PendingAction, Is.EqualTo(standAction));
                Assert.That(posture.StandUpReadyAtMs, Is.EqualTo(1120L));

                Assert.That(posture.TickStandUp(1119L, out _), Is.False);
                Assert.That(posture.IsStandingUpForAction, Is.True);

                Assert.That(posture.TickStandUp(1120L, out PostureActionKind readyAction), Is.True);
                Assert.That(readyAction, Is.EqualTo(standAction));
                Assert.That(posture.IsStandingUpForAction, Is.False);
            }
        }

        [Test]
        public void Invalid_timestamps_and_durations_throw_ContractException()
        {
            var posture = new CrouchPosture();
            Assert.Throws<ContractException>(() => posture.OnActionRequested(PostureActionKind.Attack, -1L));
            Assert.Throws<ContractException>(() => posture.OnActionRequested(PostureActionKind.Attack, 0L, 0L));
            Assert.Throws<ContractException>(() => posture.TickStandUp(-1L, out _));
        }
    }
}
