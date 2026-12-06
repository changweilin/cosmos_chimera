using Cosmimera.Core.Contracts;
using NUnit.Framework;

namespace Cosmimera.Player.Tests
{
    public sealed class SprintRollDisambiguatorTests
    {
        [Test]
        public void Short_tap_emits_roll_once_on_release_and_never_enters_sprint()
        {
            var disambiguator = new SprintRollDisambiguator();

            Assert.That(disambiguator.Step(true, 0.016f), Is.False);
            Assert.That(disambiguator.IsHeld, Is.True);
            Assert.That(disambiguator.IsSprinting, Is.False);

            Assert.That(disambiguator.Step(true, 0.08f), Is.False);
            Assert.That(disambiguator.IsSprinting, Is.False);

            Assert.That(disambiguator.Step(false, 0.016f), Is.True);
            Assert.That(disambiguator.IsHeld, Is.False);
            Assert.That(disambiguator.IsSprinting, Is.False);

            // Subsequent released frames do not re-emit roll.
            Assert.That(disambiguator.Step(false, 0.016f), Is.False);
        }

        [Test]
        public void Hold_past_threshold_enters_sprint_and_suppresses_roll_on_release()
        {
            var disambiguator = new SprintRollDisambiguator();

            Assert.That(disambiguator.Step(true, 0.016f), Is.False);
            Assert.That(disambiguator.Step(true, 0.10f), Is.False);
            Assert.That(disambiguator.IsSprinting, Is.False);

            Assert.That(disambiguator.Step(true, 0.10f), Is.False);
            Assert.That(disambiguator.IsSprinting, Is.True);

            Assert.That(disambiguator.Step(false, 0.016f), Is.False);
            Assert.That(disambiguator.IsHeld, Is.False);
            Assert.That(disambiguator.IsSprinting, Is.False);
        }

        [Test]
        public void Reset_mid_hold_clears_state_so_release_emits_no_roll()
        {
            var disambiguator = new SprintRollDisambiguator();

            Assert.That(disambiguator.Step(true, 0.016f), Is.False);
            Assert.That(disambiguator.Step(true, 0.05f), Is.False);
            disambiguator.Reset();

            Assert.That(disambiguator.IsHeld, Is.False);
            Assert.That(disambiguator.IsSprinting, Is.False);
            Assert.That(disambiguator.HeldSeconds, Is.Zero);
            Assert.That(disambiguator.Step(false, 0.016f), Is.False);
        }

        [Test]
        public void StepHoldOnce_fires_hold_once_at_threshold_and_tap_only_on_short_release()
        {
            var disambiguator = new SprintRollDisambiguator();

            // Short tap path
            Assert.That(disambiguator.StepHoldOnce(true, 0.016f, 0.35f, out bool hold), Is.False);
            Assert.That(hold, Is.False);
            Assert.That(disambiguator.StepHoldOnce(true, 0.10f, 0.35f, out hold), Is.False);
            Assert.That(hold, Is.False);
            Assert.That(disambiguator.StepHoldOnce(false, 0.016f, 0.35f, out hold), Is.True);
            Assert.That(hold, Is.False);

            // Long hold path
            Assert.That(disambiguator.StepHoldOnce(true, 0.016f, 0.35f, out hold), Is.False);
            Assert.That(hold, Is.False);
            Assert.That(disambiguator.StepHoldOnce(true, 0.20f, 0.35f, out hold), Is.False);
            Assert.That(hold, Is.False);
            Assert.That(disambiguator.StepHoldOnce(true, 0.20f, 0.35f, out hold), Is.False);
            Assert.That(hold, Is.True);

            // Staying held does not re-fire holdTriggered; release does not emit tap.
            Assert.That(disambiguator.StepHoldOnce(true, 0.10f, 0.35f, out hold), Is.False);
            Assert.That(hold, Is.False);
            Assert.That(disambiguator.StepHoldOnce(false, 0.016f, 0.35f, out hold), Is.False);
            Assert.That(hold, Is.False);
        }

        [Test]
        public void Invalid_arguments_violate_contracts()
        {
            var disambiguator = new SprintRollDisambiguator();
            Assert.Throws<ContractException>(() => disambiguator.Step(true, -0.01f));
            Assert.Throws<ContractException>(() => disambiguator.Step(true, float.NaN));
            Assert.Throws<ContractException>(() => disambiguator.Step(true, 0.016f, 0f));
            Assert.Throws<ContractException>(() => disambiguator.StepHoldOnce(true, -0.1f, 0.35f, out _));
            Assert.Throws<ContractException>(() => disambiguator.StepHoldOnce(true, 0.016f, -0.1f, out _));
        }
    }
}
