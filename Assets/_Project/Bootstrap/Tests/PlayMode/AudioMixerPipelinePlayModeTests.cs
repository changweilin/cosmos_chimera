using System.Collections;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Core.Audio;
using Cosmimera.Lobby;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;

namespace Cosmimera.Bootstrap.Tests.PlayMode
{
    public sealed class AudioMixerPipelinePlayModeTests
    {
        private GameObject _host;
        private AudioMixerPipeline _pipeline;
        private AudioClip _testClip;

        [SetUp]
        public void SetUp()
        {
            _host = new GameObject("AudioMixerPipelineTestHost");
            _pipeline = _host.AddComponent<AudioMixerPipeline>();
            _pipeline.Initialize(sfxTable: null, bgmPlayer: null, mixer: null);
            _testClip = AudioClip.Create("TestBeep", 2048, 1, 22050, false);
        }

        [TearDown]
        public void TearDown()
        {
            if (_testClip != null)
            {
                Object.Destroy(_testClip);
            }
            if (_host != null)
            {
                Object.Destroy(_host);
            }
        }

        [UnityTest]
        public IEnumerator StateTransitions_ApplyDeterministicBusDuckingAndLowPass()
        {
            var settings = new UserSettings();
            settings.SetVolumes(1f, 1f, 1f, 1f);
            _pipeline.ApplyUserSettings(settings);

            // Dialogue ducks BGM (-9 dB) and SFX (-12 dB) while keeping UI/Voice at 0 dB.
            _pipeline.ApplyRoutingState(new AudioRoutingContext(AudioGameState.Dialogue, "bgm_town"), immediate: true);
            Assert.Less(_pipeline.GetEffectiveBusGain(AudioBus.Bgm), 0.4f);
            Assert.Less(_pipeline.GetEffectiveBusGain(AudioBus.Sfx), 0.3f);
            Assert.AreEqual(1f, _pipeline.GetEffectiveBusGain(AudioBus.Ui), 0.01f);
            Assert.AreEqual(AudioRoutingRules.OpenLowPassCutoffHz, _pipeline.CurrentLowPassCutoffHz, 1f);

            // Underwater engages 800 Hz low-pass filter.
            _pipeline.ApplyRoutingState(new AudioRoutingContext(AudioGameState.Underwater, "bgm_deep_sea"), immediate: true);
            Assert.AreEqual(AudioRoutingRules.UnderwaterLowPassCutoffHz, _pipeline.CurrentLowPassCutoffHz, 1f);

            // Paused engages 1600 Hz low-pass and keeps UI at unity.
            _pipeline.ApplyRoutingState(new AudioRoutingContext(AudioGameState.Paused, "bgm_town"), immediate: true);
            Assert.AreEqual(AudioRoutingRules.PausedLowPassCutoffHz, _pipeline.CurrentLowPassCutoffHz, 1f);
            Assert.AreEqual(1f, _pipeline.GetEffectiveBusGain(AudioBus.Ui), 0.01f);

            yield return null;
        }

        [UnityTest]
        public IEnumerator SpatialPool_AppliesSphericalAttenuationAndTangentPanning()
        {
            const float radiusM = 640f;
            var listenerGo = new GameObject("Listener");
            listenerGo.transform.position = new Vector3(0f, radiusM, 0f);
            listenerGo.transform.rotation = Quaternion.LookRotation(Vector3.forward, Vector3.up);
            _pipeline.SetSpatialContext(listenerGo.transform, radiusM);
            _pipeline.ApplyRoutingState(new AudioRoutingContext(AudioGameState.NormalCombat, "bgm_grassland"), immediate: true);

            // Near source to the right (+X) -> audible, panned right.
            bool playedNear = _pipeline.PlaySpatialClip(_testClip, new float3(8f, radiusM, 0f), 1f, SphericalAudioConfig.DefaultSfx, 0f);
            Assert.IsTrue(playedNear);
            Assert.Greater(_pipeline.LastSpatialSample.Gain, 0.5f);
            Assert.Greater(_pipeline.LastSpatialSample.PanStereo, 0.9f);
            Assert.AreEqual(1, _pipeline.SpatialPlayCount);

            // Antipode source (opposite side of planet) -> inaudible, skipped.
            bool playedFar = _pipeline.PlaySpatialClip(_testClip, new float3(0f, -radiusM, 0f), 1f, SphericalAudioConfig.DefaultSfx, 0f);
            Assert.IsFalse(playedFar);
            Assert.AreEqual(0f, _pipeline.LastSpatialSample.Gain);
            Assert.AreEqual(1, _pipeline.SpatialPlayCount);

            Object.Destroy(listenerGo);
            yield return null;
        }
    }
}
