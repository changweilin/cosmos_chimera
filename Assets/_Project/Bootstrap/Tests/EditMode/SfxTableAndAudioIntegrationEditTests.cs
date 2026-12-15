using System;
using System.Collections.Generic;
using System.IO;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Core.Audio;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class SfxTableAndAudioIntegrationEditTests
    {
        [Test]
        public void SfxTableAsset_ExistsAndContainsAll10ElementsWindupAndImpact()
        {
            var table = AssetDatabase.LoadAssetAtPath<SfxTable>(SfxTableBuilder.TableAssetPath);
            Assert.IsNotNull(table, $"Expected {SfxTableBuilder.TableAssetPath} to exist; run SfxTableBuilder.Build().");
            Assert.GreaterOrEqual(table.Entries.Count, 83, "Expected all 83 SFX and ambient clips registered.");

            var seenClips = new HashSet<AudioClip>();
            foreach (AudioElement elem in Enum.GetValues(typeof(AudioElement)))
            {
                AudioClip windup = table.FindElement(elem, "windup");
                AudioClip impact = table.FindElement(elem, "impact");
                Assert.IsNotNull(windup, $"Missing windup SFX for element {elem}");
                Assert.IsNotNull(impact, $"Missing impact SFX for element {elem}");
                Assert.IsTrue(seenClips.Add(windup), $"Duplicate windup clip assigned for {elem}");
                Assert.IsTrue(seenClips.Add(impact), $"Duplicate impact clip assigned for {elem}");
            }
        }

        [Test]
        public void BgmTableAsset_ContainsAll25CanonicalTracks()
        {
            var table = AssetDatabase.LoadAssetAtPath<BgmTable>(BgmTableBuilder.TableAssetPath);
            Assert.IsNotNull(table, $"Expected {BgmTableBuilder.TableAssetPath} to exist.");
            Assert.AreEqual(25, table.Entries.Count);
        }

        [Test]
        public void AllAudioClips_ConformToImportPolicy_AndMeetSteamDeckMemoryBudget()
        {
            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { AudioImportOptimizer.AudioRootDirectory });
            Assert.GreaterOrEqual(guids.Length, 108, "Expected 25 BGM + 83 SFX/Ambient audio clips.");

            var descriptors = new List<AudioClipDescriptor>(guids.Length);
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                Assert.IsNotNull(importer, $"Missing AudioImporter for {path}");
                Assert.IsNotNull(clip, $"Missing AudioClip for {path}");

                string fileName = Path.GetFileName(path);
                bool isLooping = fileName.StartsWith("amb_", StringComparison.OrdinalIgnoreCase)
                    || fileName.StartsWith("bgm_", StringComparison.OrdinalIgnoreCase);

                AudioImportSpec spec = AudioImportPolicy.ClassifyClip(path, clip.length, isLooping);
                descriptors.Add(new AudioClipDescriptor(path, clip.length, Mathf.Max(1, clip.channels), Mathf.Max(8000, clip.frequency), isLooping));

                AudioClipLoadType expectedLoad = spec.LoadTier switch
                {
                    AudioLoadTier.Streaming => AudioClipLoadType.Streaming,
                    AudioLoadTier.CompressedInMemory => AudioClipLoadType.CompressedInMemory,
                    _ => AudioClipLoadType.DecompressOnLoad,
                };
                AudioCompressionFormat expectedFmt = spec.CompressionTier == AudioCompressionTier.Adpcm
                    ? AudioCompressionFormat.ADPCM
                    : AudioCompressionFormat.Vorbis;

                Assert.AreEqual(expectedLoad, importer.defaultSampleSettings.loadType, $"LoadType mismatch on {path}");
                Assert.AreEqual(expectedFmt, importer.defaultSampleSettings.compressionFormat, $"CompressionFormat mismatch on {path}");
                Assert.AreEqual(spec.ForceToMono, importer.forceToMono, $"ForceToMono mismatch on {path}");
            }

            AudioMemoryBudgetReport report = AudioImportPolicy.EvaluateBudget(descriptors);
            Assert.IsTrue(report.IsWithinBudget, $"Audio RAM exceeded 64 MB budget: {report.TotalBytes / (1024f * 1024f):F2} MB");
        }
    }
}
