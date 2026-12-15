using System;
using Cosmimera.Core.Audio;
using Cosmimera.Core.Contracts;
using NUnit.Framework;

namespace Cosmimera.Core.Tests
{
    public sealed class SphericalAudioAttenuationTests
    {
        private const float RadiusM = 640f;

        [Test]
        public void ComputeSurfaceDistanceM_QuarterCircumference_MatchesGreatCircleArc()
        {
            float dist = SphericalAudioAttenuation.ComputeSurfaceDistanceM(
                0f, RadiusM, 0f,
                RadiusM, 0f, 0f,
                RadiusM);

            float expectedArc = (float)(Math.PI * 0.5 * RadiusM);
            Assert.AreEqual(expectedArc, dist, 0.05f);
            // Great-circle arc must strictly exceed Euclidean chord (R * sqrt(2)).
            float chord = (float)(Math.Sqrt(2.0) * RadiusM);
            Assert.Greater(dist, chord);
        }

        [Test]
        public void ComputeSurfaceDistanceM_InvalidRadius_ThrowsContractException()
        {
            Assert.Throws<ContractException>(() =>
                SphericalAudioAttenuation.ComputeSurfaceDistanceM(0f, 10f, 0f, 0f, 10f, 0f, 0f));
            Assert.Throws<ContractException>(() =>
                SphericalAudioAttenuation.ComputeSurfaceDistanceM(0f, 10f, 0f, 0f, 10f, 0f, -100f));
        }

        [Test]
        public void Evaluate_WithinMinDistance_ReturnsUnityGainAndOpenLowPass()
        {
            var cfg = SphericalAudioConfig.DefaultSfx;
            SphericalSpatialSample sample = SphericalAudioAttenuation.Evaluate(
                0f, RadiusM, 0f,
                0f, 0f, 1f,
                0f, RadiusM, 1.5f,
                RadiusM,
                in cfg);

            Assert.AreEqual(1f, sample.Gain, 0.001f);
            Assert.AreEqual(AudioRoutingRules.OpenLowPassCutoffHz, sample.LowPassCutoffHz);
            Assert.IsTrue(sample.IsAudible);
        }

        [Test]
        public void Evaluate_BeyondMaxDistance_ReturnsZeroGainAndInaudible()
        {
            var cfg = SphericalAudioConfig.DefaultSfx;
            // Opposite hemisphere (antipode) is pi*R >> MaxDistanceM.
            SphericalSpatialSample sample = SphericalAudioAttenuation.Evaluate(
                0f, RadiusM, 0f,
                0f, 0f, 1f,
                0f, -RadiusM, 0f,
                RadiusM,
                in cfg);

            Assert.AreEqual(0f, sample.Gain);
            Assert.IsFalse(sample.IsAudible);
            Assert.AreEqual(cfg.OccludedLowPassHz, sample.LowPassCutoffHz);
        }

        [Test]
        public void Evaluate_MonotonicDistanceRolloff_AndHorizonOcclusionLowPass()
        {
            var cfg = SphericalAudioConfig.DefaultSfx;
            float prevGain = 1.01f;
            int prevCutoff = AudioRoutingRules.OpenLowPassCutoffHz + 1;

            float[] arcOffsetsM = { 2f, 10f, 20f, 30f, 40f, 46f };
            for (int i = 0; i < arcOffsetsM.Length; i++)
            {
                float theta = arcOffsetsM[i] / RadiusM;
                float sy = RadiusM * (float)Math.Cos(theta);
                float sz = RadiusM * (float)Math.Sin(theta);
                SphericalSpatialSample s = SphericalAudioAttenuation.Evaluate(
                    0f, RadiusM, 0f,
                    0f, 0f, 1f,
                    0f, sy, sz,
                    RadiusM,
                    in cfg);

                Assert.LessOrEqual(s.Gain, prevGain + 1e-4f, $"Gain must decrease monotonically at {arcOffsetsM[i]} m");
                Assert.LessOrEqual(s.LowPassCutoffHz, prevCutoff, $"LowPass must drop past horizon at {arcOffsetsM[i]} m");
                prevGain = s.Gain;
                prevCutoff = s.LowPassCutoffHz;
            }

            // At 40 m (> MinAudibleHorizonM 24 m), horizon occlusion must have lowered the cutoff below 22 kHz.
            Assert.Less(prevCutoff, AudioRoutingRules.OpenLowPassCutoffHz);
        }

        [Test]
        public void Evaluate_TangentPlaneStereoPan_WorksOnEquatorAndPoles()
        {
            var cfg = SphericalAudioConfig.DefaultSfx;

            // Listener on equator (+X, local up = +X), facing +Z; in Unity left-handed coords right = cross(+X, +Z) = -Y.
            SphericalSpatialSample rightSample = SphericalAudioAttenuation.Evaluate(
                RadiusM, 0f, 0f,
                0f, 0f, 1f,
                RadiusM, -10f, 0f,
                RadiusM,
                in cfg);
            Assert.Greater(rightSample.PanStereo, 0.9f, "Source on listener's local right should pan right (+1)");

            SphericalSpatialSample leftSample = SphericalAudioAttenuation.Evaluate(
                RadiusM, 0f, 0f,
                0f, 0f, 1f,
                RadiusM, 10f, 0f,
                RadiusM,
                in cfg);
            Assert.Less(leftSample.PanStereo, -0.9f, "Source on listener's local left should pan left (-1)");

            // Listener at south pole (0, -R, 0), facing +Z; local up = -Y, right = cross(-Y, +Z) = -X.
            SphericalSpatialSample poleRight = SphericalAudioAttenuation.Evaluate(
                0f, -RadiusM, 0f,
                0f, 0f, 1f,
                -10f, -RadiusM, 0f,
                RadiusM,
                in cfg);
            Assert.Greater(poleRight.PanStereo, 0.9f, "Tangent pan must work at south pole without Vector3.up singularity");
        }

        [Test]
        public void Config_InvalidParameters_ThrowContractException()
        {
            Assert.Throws<ContractException>(() => new SphericalAudioConfig(0f, 40f, 1f, 0.5f, 20f, 1200));
            Assert.Throws<ContractException>(() => new SphericalAudioConfig(20f, 10f, 1f, 0.5f, 20f, 1200));
            Assert.Throws<ContractException>(() => new SphericalAudioConfig(3f, 40f, 0f, 0.5f, 20f, 1200));
            Assert.Throws<ContractException>(() => new SphericalAudioConfig(3f, 40f, 1f, 1.5f, 20f, 1200));
        }
    }
}
