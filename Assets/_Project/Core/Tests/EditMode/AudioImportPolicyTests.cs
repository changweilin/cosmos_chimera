using System.Collections.Generic;
using Cosmimera.Core.Audio;
using Cosmimera.Core.Contracts;
using NUnit.Framework;

namespace Cosmimera.Core.Tests
{
    public sealed class AudioImportPolicyTests
    {
        [Test]
        public void ClassifyClip_BgmTrack_UsesStreamingVorbisStereo()
        {
            AudioImportSpec spec = AudioImportPolicy.ClassifyClip("Assets/_Project/Audio/BGM/bgm_forest.mp3", 120f, isLooping: true);
            Assert.AreEqual(AudioLoadTier.Streaming, spec.LoadTier);
            Assert.AreEqual(AudioCompressionTier.Vorbis, spec.CompressionTier);
            Assert.IsFalse(spec.ForceToMono);
            Assert.IsTrue(spec.LoadInBackground);
            Assert.IsFalse(spec.PreloadAudioData);
        }

        [Test]
        public void ClassifyClip_AmbientLoop_UsesCompressedInMemoryVorbis()
        {
            AudioImportSpec spec = AudioImportPolicy.ClassifyClip("Assets/_Project/Audio/SFX/weather/amb_weather_gale.wav", 6.0f, isLooping: true);
            Assert.AreEqual(AudioLoadTier.CompressedInMemory, spec.LoadTier);
            Assert.AreEqual(AudioCompressionTier.Vorbis, spec.CompressionTier);
            Assert.IsFalse(spec.ForceToMono);
            Assert.IsTrue(spec.LoadInBackground);
        }

        [Test]
        public void ClassifyClip_ShortElementSfx_UsesDecompressOnLoadAdpcmMono()
        {
            AudioImportSpec spec = AudioImportPolicy.ClassifyClip("Assets/_Project/Audio/SFX/elements/sfx_el_fire_impact.wav", 0.5f, isLooping: false);
            Assert.AreEqual(AudioLoadTier.DecompressOnLoad, spec.LoadTier);
            Assert.AreEqual(AudioCompressionTier.Adpcm, spec.CompressionTier);
            Assert.IsTrue(spec.ForceToMono);
            Assert.IsFalse(spec.LoadInBackground);
            Assert.IsTrue(spec.PreloadAudioData);
        }

        [Test]
        public void EvaluateBudget_TypicalCatalog_StaysWellWithin64MbSteamDeckCap()
        {
            var clips = new List<AudioClipDescriptor>();
            for (int i = 0; i < 25; i++)
            {
                clips.Add(new AudioClipDescriptor($"Assets/_Project/Audio/BGM/bgm_{i}.mp3", 120f, 2, 44100, true));
            }
            for (int i = 0; i < 6; i++)
            {
                clips.Add(new AudioClipDescriptor($"Assets/_Project/Audio/SFX/weather/amb_{i}.wav", 6f, 1, 48000, true));
            }
            for (int i = 0; i < 77; i++)
            {
                clips.Add(new AudioClipDescriptor($"Assets/_Project/Audio/SFX/elements/sfx_{i}.wav", 0.6f, 1, 48000, false));
            }

            AudioMemoryBudgetReport report = AudioImportPolicy.EvaluateBudget(clips);
            Assert.AreEqual(25, report.StreamingClipCount);
            Assert.AreEqual(6, report.VorbisClipCount);
            Assert.AreEqual(77, report.AdpcmClipCount);
            Assert.IsTrue(report.IsWithinBudget);
            Assert.IsFalse(report.IsWarning);
            Assert.Less(report.TotalBytes, AudioImportPolicy.TotalBudgetBytes);
        }

        [Test]
        public void InvalidInputs_ThrowContractException()
        {
            Assert.Throws<ContractException>(() => AudioImportPolicy.ClassifyClip("", 1f));
            Assert.Throws<ContractException>(() => AudioImportPolicy.ClassifyClip("sfx_test.wav", -0.5f));
            Assert.Throws<ContractException>(() => AudioImportPolicy.EvaluateBudget(null));
        }
    }
}
