#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Cosmimera.Core.Audio;
using UnityEditor;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Applies deterministic P7-03 <see cref="AudioImportPolicy"/> compression, load type, mono forcing, and sample-rate
    /// optimization across all clips under <c>Assets/_Project/Audio</c>, then rebuilds <see cref="BgmTable"/> and <see cref="SfxTable"/>.
    /// </summary>
    /// <remarks>
    /// Pre: executed in Unity Editor (menu or batchmode <c>-executeMethod Cosmimera.Bootstrap.Demo.AudioImportOptimizer.OptimizeAll</c>).
    /// Post: every AudioClip importer under <c>Assets/_Project/Audio</c> matches <see cref="AudioImportPolicy.ClassifyClip"/>;
    ///       estimated resident RAM is logged against the 64 MB Steam Deck budget.
    /// Side effects: modifies AudioImporter settings via <c>SaveAndReimport()</c> and updates BgmTable/SfxTable assets.
    /// </remarks>
    public static class AudioImportOptimizer
    {
        /// <summary>Root directory containing all project BGM and SFX audio assets.</summary>
        public const string AudioRootDirectory = "Assets/_Project/Audio";

        /// <summary>Optimizes all AudioClip importers under <see cref="AudioRootDirectory"/> and rebuilds audio tables.</summary>
        /// <remarks>
        /// Pre: Unity Editor context.
        /// Post: all clips conform to <see cref="AudioImportPolicy"/> and tables are saved.
        /// Side effects: reimports modified audio assets and saves AssetDatabase.
        /// </remarks>
        [MenuItem("COSMIMERA/Optimize Audio Imports (P7-03)")]
        public static void OptimizeAll()
        {
            if (!Directory.Exists(AudioRootDirectory))
            {
                Debug.LogWarning($"[AudioImportOptimizer] Directory not found: {AudioRootDirectory}");
                return;
            }

            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { AudioRootDirectory });
            var descriptors = new List<AudioClipDescriptor>(guids.Length);
            int reimportedCount = 0;

            AssetDatabase.StartAssetEditing();
            try
            {
                for (int i = 0; i < guids.Length; i++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                    if (!(AssetImporter.GetAtPath(path) is AudioImporter importer))
                    {
                        continue;
                    }

                    var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                    float durationSec = clip != null ? clip.length : 1f;
                    int channels = clip != null ? Mathf.Max(1, clip.channels) : 1;
                    int sampleRate = clip != null ? Mathf.Max(8000, clip.frequency) : AudioImportPolicy.DefaultSampleRateHz;
                    string fileName = Path.GetFileName(path);
                    bool isLooping = fileName.StartsWith("amb_", StringComparison.OrdinalIgnoreCase)
                        || fileName.StartsWith("bgm_", StringComparison.OrdinalIgnoreCase);

                    AudioImportSpec spec = AudioImportPolicy.ClassifyClip(path, durationSec, isLooping);
                    descriptors.Add(new AudioClipDescriptor(path, durationSec, channels, sampleRate, isLooping));

                    if (ApplySpec(importer, spec))
                    {
                        importer.SaveAndReimport();
                        reimportedCount++;
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            BgmTableBuilder.Build();
            SfxTableBuilder.Build();

            AudioMemoryBudgetReport report = AudioImportPolicy.EvaluateBudget(descriptors);
            Debug.Log(
                $"[AudioImportOptimizer] Processed {descriptors.Count} clips ({reimportedCount} reimported). " +
                $"ADPCM={report.AdpcmClipCount} ({report.AdpcmBytes / (1024f * 1024f):F2} MB), " +
                $"Vorbis={report.VorbisClipCount} ({report.VorbisBytes / (1024f * 1024f):F2} MB), " +
                $"Streaming={report.StreamingClipCount} ({report.StreamingBytes / (1024f * 1024f):F2} MB), " +
                $"Total={report.TotalBytes / (1024f * 1024f):F2} MB / 64.00 MB ({report.BudgetUsagePercent:F1}%), " +
                $"WithinBudget={report.IsWithinBudget}");
        }

        private static bool ApplySpec(AudioImporter importer, in AudioImportSpec spec)
        {
            AudioClipLoadType targetLoadType = spec.LoadTier switch
            {
                AudioLoadTier.Streaming => AudioClipLoadType.Streaming,
                AudioLoadTier.CompressedInMemory => AudioClipLoadType.CompressedInMemory,
                _ => AudioClipLoadType.DecompressOnLoad,
            };

            AudioCompressionFormat targetFormat = spec.CompressionTier == AudioCompressionTier.Adpcm
                ? AudioCompressionFormat.ADPCM
                : AudioCompressionFormat.Vorbis;

            AudioImporterSampleSettings current = importer.defaultSampleSettings;
            bool changed = false;

            if (current.loadType != targetLoadType)
            {
                current.loadType = targetLoadType;
                changed = true;
            }

            if (current.compressionFormat != targetFormat)
            {
                current.compressionFormat = targetFormat;
                changed = true;
            }

            if (targetFormat == AudioCompressionFormat.Vorbis && Mathf.Abs(current.quality - spec.VorbisQuality) > 0.01f)
            {
                current.quality = spec.VorbisQuality;
                changed = true;
            }

            if (current.sampleRateSetting != AudioSampleRateSetting.OverrideSampleRate
                || current.sampleRateOverride != (uint)spec.MaxSampleRateHz)
            {
                current.sampleRateSetting = AudioSampleRateSetting.OverrideSampleRate;
                current.sampleRateOverride = (uint)spec.MaxSampleRateHz;
                changed = true;
            }

            if (current.preloadAudioData != spec.PreloadAudioData)
            {
                current.preloadAudioData = spec.PreloadAudioData;
                changed = true;
            }

            if (importer.forceToMono != spec.ForceToMono)
            {
                importer.forceToMono = spec.ForceToMono;
                changed = true;
            }

            if (importer.loadInBackground != spec.LoadInBackground)
            {
                importer.loadInBackground = spec.LoadInBackground;
                changed = true;
            }

            if (changed)
            {
                importer.defaultSampleSettings = current;
            }

            return changed;
        }
    }
}
#endif
