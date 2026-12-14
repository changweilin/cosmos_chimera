using System;
using Cosmimera.Net.Api;
using NUnit.Framework;

namespace Cosmimera.Net.Tests
{
    /// <summary>EditMode unit tests for P6-07 integer permille cooldown arithmetic and authoritative stealth speed checks (D0-U1-O2, P3-12-O2).</summary>
    /// <remarks>Pre: none. Post: verifies exact permille scaling, rounding, clamping, composition, and stealth speed thresholds. Side effects: none.</remarks>
    [TestFixture]
    public sealed class AuthoritativeCooldownPermilleTests
    {
        /// <summary>Verifies that 1000 permille preserves base ticks identically across representative durations.</summary>
        /// <remarks>Pre: none. Post: 1000 permille == 1.0x exact identity. Side effects: none.</remarks>
        [Test]
        public void ComputeEffectiveCooldownTicks_BasePermille_ReturnsExactBaseTicks()
        {
            Assert.That(AuthoritativeCooldownPermille.ComputeEffectiveCooldownTicks(0, 1000), Is.EqualTo(0));
            Assert.That(AuthoritativeCooldownPermille.ComputeEffectiveCooldownTicks(1, 1000), Is.EqualTo(1));
            Assert.That(AuthoritativeCooldownPermille.ComputeEffectiveCooldownTicks(30, 1000), Is.EqualTo(30));
            Assert.That(AuthoritativeCooldownPermille.ComputeEffectiveCooldownTicks(120, 1000), Is.EqualTo(120));
        }

        /// <summary>Verifies exact integer half-up rounding and minimum 1-tick floor without floating-point drift.</summary>
        /// <remarks>Pre: none. Post: integer results match exact rational half-up arithmetic. Side effects: none.</remarks>
        [Test]
        public void ComputeEffectiveCooldownTicks_FractionalPermille_UsesExactHalfUpIntegerRounding()
        {
            // 60 * 750 / 1000 = 45.0 -> 45
            Assert.That(AuthoritativeCooldownPermille.ComputeEffectiveCooldownTicks(60, 750), Is.EqualTo(45));
            // 60 * 1250 / 1000 = 75.0 -> 75
            Assert.That(AuthoritativeCooldownPermille.ComputeEffectiveCooldownTicks(60, 1250), Is.EqualTo(75));
            // 15 * 333 / 1000 = 4.995 -> half-up = (4995 + 500) / 1000 = 5
            Assert.That(AuthoritativeCooldownPermille.ComputeEffectiveCooldownTicks(15, 333), Is.EqualTo(5));
            // 1 * 500 / 1000 = 0.5 -> half-up = (500 + 500) / 1000 = 1
            Assert.That(AuthoritativeCooldownPermille.ComputeEffectiveCooldownTicks(1, 500), Is.EqualTo(1));
            // 1 * 100 / 1000 = 0.1 -> clamped to minimum 1 tick for positive base cooldown
            Assert.That(AuthoritativeCooldownPermille.ComputeEffectiveCooldownTicks(1, 100), Is.EqualTo(1));
            // 10 * 10000 / 1000 = 100
            Assert.That(AuthoritativeCooldownPermille.ComputeEffectiveCooldownTicks(10, 10000), Is.EqualTo(100));
        }

        /// <summary>Verifies 64-bit intermediate multiplication prevents 32-bit overflow on large cooldown ticks.</summary>
        /// <remarks>Pre: none. Post: large base ticks scale accurately without signed int overflow. Side effects: none.</remarks>
        [Test]
        public void ComputeEffectiveCooldownTicks_LargeBaseTicks_DoesNotOverflowInt32()
        {
            // 1,000,000 * 5000 = 5,000,000,000 (> int.MaxValue), / 1000 = 5,000,000
            int result = AuthoritativeCooldownPermille.ComputeEffectiveCooldownTicks(1000000, 5000);
            Assert.That(result, Is.EqualTo(5000000));
        }

        /// <summary>Verifies permille clamping and multiplicative modifier composition bounds.</summary>
        /// <remarks>Pre: none. Post: outputs remain inside [MinMultiplierPermille, MaxMultiplierPermille]. Side effects: none.</remarks>
        [Test]
        public void ClampAndComposeMultipliersPermille_EnforcesAuthoritativeBounds()
        {
            Assert.That(
                AuthoritativeCooldownPermille.ClampMultiplierPermille(0),
                Is.EqualTo(AuthoritativeCooldownPermille.MinMultiplierPermille));
            Assert.That(
                AuthoritativeCooldownPermille.ClampMultiplierPermille(50000),
                Is.EqualTo(AuthoritativeCooldownPermille.MaxMultiplierPermille));
            Assert.That(
                AuthoritativeCooldownPermille.ClampMultiplierPermille(850),
                Is.EqualTo(850));

            // 800 * 750 / 1000 = 600
            Assert.That(AuthoritativeCooldownPermille.ComposeMultipliersPermille(800, 750), Is.EqualTo(600));
            // 5000 * 5000 / 1000 = 25000 -> clamped to 10000
            Assert.That(
                AuthoritativeCooldownPermille.ComposeMultipliersPermille(5000, 5000),
                Is.EqualTo(AuthoritativeCooldownPermille.MaxMultiplierPermille));
            // 200 * 200 / 1000 = 40 -> clamped to 100
            Assert.That(
                AuthoritativeCooldownPermille.ComposeMultipliersPermille(200, 200),
                Is.EqualTo(AuthoritativeCooldownPermille.MinMultiplierPermille));
        }

        /// <summary>Verifies tick advancement clamps cleanly at zero without underflow.</summary>
        /// <remarks>Pre: none. Post: remaining ticks never drop below 0. Side effects: none.</remarks>
        [Test]
        public void AdvanceCooldownTicks_ClampsAtZero()
        {
            Assert.That(AuthoritativeCooldownPermille.AdvanceCooldownTicks(20, 5), Is.EqualTo(15));
            Assert.That(AuthoritativeCooldownPermille.AdvanceCooldownTicks(20, 20), Is.EqualTo(0));
            Assert.That(AuthoritativeCooldownPermille.AdvanceCooldownTicks(20, 50), Is.EqualTo(0));
            Assert.That(AuthoritativeCooldownPermille.AdvanceCooldownTicks(0, 10), Is.EqualTo(0));
        }

        /// <summary>Verifies integer authoritative stealth concealment evaluation at, below, and above threshold (P3-12-O2).</summary>
        /// <remarks>Pre: none. Post: concealed iff speed &lt;= threshold. Side effects: none.</remarks>
        [Test]
        public void IsStealthConcealed_IntegerMillimetresPerSecond_EvaluatesDeterministically()
        {
            const int threshold = AuthoritativeCooldownPermille.DefaultStealthSpeedThresholdMmPerSec;
            Assert.That(AuthoritativeCooldownPermille.IsStealthConcealed(0, threshold), Is.True);
            Assert.That(AuthoritativeCooldownPermille.IsStealthConcealed(threshold - 1, threshold), Is.True);
            Assert.That(AuthoritativeCooldownPermille.IsStealthConcealed(threshold, threshold), Is.True);
            Assert.That(AuthoritativeCooldownPermille.IsStealthConcealed(threshold + 1, threshold), Is.False);

            var crouchedPeer = new ReconnectPeerAuthoritativeState(
                peerId: 2,
                rollCooldownRemainingTicks: 15,
                rollCooldownMultiplierPermille: 850,
                stealthSpeedMmPerSec: 1800,
                stealthSpeedThresholdMmPerSec: threshold);
            Assert.That(crouchedPeer.IsStealthConcealed, Is.True);

            var sprintingPeer = new ReconnectPeerAuthoritativeState(
                peerId: 2,
                rollCooldownRemainingTicks: 15,
                rollCooldownMultiplierPermille: 850,
                stealthSpeedMmPerSec: 5200,
                stealthSpeedThresholdMmPerSec: threshold);
            Assert.That(sprintingPeer.IsStealthConcealed, Is.False);
        }
    }
}
