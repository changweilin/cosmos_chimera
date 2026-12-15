using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Core.Audio
{
    /// <summary>Engine-agnostic audio load type matching Unity's <c>AudioClipLoadType</c> and <c>audio-manifest.json</c>.</summary>
    /// <remarks>
    /// Pre: none.
    /// Post: enumerates the three P7-03 load types.
    /// Side effects: none.
    /// </remarks>
    public enum AudioLoadTier
    {
        /// <summary>Short high-frequency SFX decoded on load using ADPCM.</summary>
        DecompressOnLoad = 0,

        /// <summary>Medium-length loops, stingers, and ambient beds kept compressed in RAM (Vorbis).</summary>
        CompressedInMemory = 1,

        /// <summary>Long BGM tracks and extended ambient streams read from disk via ring buffer.</summary>
        Streaming = 2
    }

    /// <summary>Engine-agnostic compression format matching Unity's <c>AudioCompressionFormat</c>.</summary>
    /// <remarks>
    /// Pre: none.
    /// Post: enumerates ADPCM and Vorbis targets for P7-03.
    /// Side effects: none.
    /// </remarks>
    public enum AudioCompressionTier
    {
        /// <summary>4-bit ADPCM for low-CPU transient SFX.</summary>
        Adpcm = 0,

        /// <summary>Vorbis for music, ambience, and longer SFX.</summary>
        Vorbis = 1
    }

    /// <summary>Recommended Unity AudioImporter settings for a single audio clip.</summary>
    /// <remarks>
    /// Pre: produced by <see cref="AudioImportPolicy.ClassifyClip"/>.
    /// Post: immutable import specification aligned with <c>Data/audio/audio-manifest.json</c>.
    /// Side effects: none.
    /// </remarks>
    public readonly struct AudioImportSpec : IEquatable<AudioImportSpec>
    {
        /// <summary>Target Unity load type.</summary>
        public AudioLoadTier LoadTier { get; }

        /// <summary>Target Unity compression format.</summary>
        public AudioCompressionTier CompressionTier { get; }

        /// <summary>Vorbis quality in [0.01, 1.0] (ignored for ADPCM).</summary>
        public float VorbisQuality { get; }

        /// <summary>Whether the importer should force channels to mono (required for 3D spatialized SFX).</summary>
        public bool ForceToMono { get; }

        /// <summary>Whether audio data should load asynchronously in the background.</summary>
        public bool LoadInBackground { get; }

        /// <summary>Whether audio data should be preloaded on scene load.</summary>
        public bool PreloadAudioData { get; }

        /// <summary>Maximum sample rate override in Hz (44100 Hz cap to avoid 48 kHz RAM waste).</summary>
        public int MaxSampleRateHz { get; }

        /// <summary>Creates an immutable <see cref="AudioImportSpec"/>.</summary>
        /// <remarks>
        /// Pre: vorbisQuality in [0.01, 1.0]; maxSampleRateHz &gt; 0.
        /// Post: all properties initialized deterministically.
        /// Side effects: throws <see cref="ContractException"/> in Editor/Development on invalid arguments.
        /// </remarks>
        public AudioImportSpec(
            AudioLoadTier loadTier,
            AudioCompressionTier compressionTier,
            float vorbisQuality,
            bool forceToMono,
            bool loadInBackground,
            bool preloadAudioData,
            int maxSampleRateHz)
        {
            Contract.Requires(vorbisQuality >= 0.01f && vorbisQuality <= 1.0f, "vorbisQuality must be in [0.01, 1.0]");
            Contract.Requires(maxSampleRateHz > 0, "maxSampleRateHz must be positive");

            LoadTier = loadTier;
            CompressionTier = compressionTier;
            VorbisQuality = vorbisQuality;
            ForceToMono = forceToMono;
            LoadInBackground = loadInBackground;
            PreloadAudioData = preloadAudioData;
            MaxSampleRateHz = maxSampleRateHz;
        }

        /// <summary>Compares this spec with another for exact equality.</summary>
        /// <remarks>Pre: none. Post: true iff all fields match. Side effects: none.</remarks>
        public bool Equals(AudioImportSpec other)
        {
            return LoadTier == other.LoadTier
                && CompressionTier == other.CompressionTier
                && VorbisQuality.Equals(other.VorbisQuality)
                && ForceToMono == other.ForceToMono
                && LoadInBackground == other.LoadInBackground
                && PreloadAudioData == other.PreloadAudioData
                && MaxSampleRateHz == other.MaxSampleRateHz;
        }

        /// <summary>Compares this spec with an arbitrary object.</summary>
        /// <remarks>Pre: none. Post: true iff object is an equal AudioImportSpec. Side effects: none.</remarks>
        public override bool Equals(object obj) => obj is AudioImportSpec other && Equals(other);

        /// <summary>Computes a deterministic hash code for this spec.</summary>
        /// <remarks>Pre: none. Post: equal specs return equal hashes. Side effects: none.</remarks>
        public override int GetHashCode()
        {
            unchecked
            {
                int h = 17;
                h = (h * 31) + (int)LoadTier;
                h = (h * 31) + (int)CompressionTier;
                h = (h * 31) + VorbisQuality.GetHashCode();
                h = (h * 31) + (ForceToMono ? 1 : 0);
                h = (h * 31) + (LoadInBackground ? 1 : 0);
                h = (h * 31) + (PreloadAudioData ? 1 : 0);
                h = (h * 31) + MaxSampleRateHz;
                return h;
            }
        }
    }

    /// <summary>Clip descriptor passed to <see cref="AudioImportPolicy.EvaluateBudget"/>.</summary>
    /// <remarks>
    /// Pre: assetPath non-empty; durationSec &gt;= 0; channels &gt;= 1; sampleRateHz &gt; 0.
    /// Post: immutable descriptor for RAM budget accounting.
    /// Side effects: none.
    /// </remarks>
    public readonly struct AudioClipDescriptor
    {
        /// <summary>Project-relative asset path (forward slashes).</summary>
        public string AssetPath { get; }

        /// <summary>Clip duration in seconds.</summary>
        public float DurationSec { get; }

        /// <summary>Source channel count (1 = mono, 2 = stereo).</summary>
        public int Channels { get; }

        /// <summary>Source sample rate in Hz.</summary>
        public int SampleRateHz { get; }

        /// <summary>True when the clip is intended for continuous looping playback.</summary>
        public bool IsLooping { get; }

        /// <summary>Creates an immutable <see cref="AudioClipDescriptor"/>.</summary>
        /// <remarks>
        /// Pre: assetPath non-empty; durationSec &gt;= 0; channels &gt;= 1; sampleRateHz &gt; 0.
        /// Post: fields stored verbatim.
        /// Side effects: throws <see cref="ContractException"/> in Editor/Development on invalid arguments.
        /// </remarks>
        public AudioClipDescriptor(string assetPath, float durationSec, int channels, int sampleRateHz, bool isLooping)
        {
            Contract.Requires(!string.IsNullOrEmpty(assetPath), "assetPath must be non-empty");
            Contract.Requires(durationSec >= 0f && !float.IsNaN(durationSec), "durationSec must be non-negative");
            Contract.Requires(channels >= 1, "channels must be >= 1");
            Contract.Requires(sampleRateHz > 0, "sampleRateHz must be positive");

            AssetPath = assetPath;
            DurationSec = durationSec;
            Channels = channels;
            SampleRateHz = sampleRateHz;
            IsLooping = isLooping;
        }
    }

    /// <summary>Aggregate resident audio RAM budget report aligned with Steam Deck 64 MB policy.</summary>
    /// <remarks>
    /// Pre: produced by <see cref="AudioImportPolicy.EvaluateBudget"/>.
    /// Post: summarizes per-tier and total resident audio RAM against <see cref="AudioImportPolicy.TotalBudgetBytes"/>.
    /// Side effects: none.
    /// </remarks>
    public readonly struct AudioMemoryBudgetReport
    {
        /// <summary>Estimated resident RAM in bytes for ADPCM / DecompressOnLoad clips.</summary>
        public long AdpcmBytes { get; }

        /// <summary>Estimated resident RAM in bytes for Vorbis / CompressedInMemory clips.</summary>
        public long VorbisBytes { get; }

        /// <summary>Estimated resident RAM in bytes for Streaming headers + concurrent ring buffers.</summary>
        public long StreamingBytes { get; }

        /// <summary>Total estimated resident audio RAM in bytes.</summary>
        public long TotalBytes => AdpcmBytes + VorbisBytes + StreamingBytes;

        /// <summary>Number of clips classified into ADPCM.</summary>
        public int AdpcmClipCount { get; }

        /// <summary>Number of clips classified into CompressedInMemory Vorbis.</summary>
        public int VorbisClipCount { get; }

        /// <summary>Number of clips classified into Streaming.</summary>
        public int StreamingClipCount { get; }

        /// <summary>Percentage of the 64 MB total budget used.</summary>
        public float BudgetUsagePercent => (float)((TotalBytes * 100.0) / AudioImportPolicy.TotalBudgetBytes);

        /// <summary>True iff total and all per-tier allocations stay within their Steam Deck caps.</summary>
        public bool IsWithinBudget =>
            TotalBytes <= AudioImportPolicy.TotalBudgetBytes
            && AdpcmBytes <= AudioImportPolicy.AdpcmBudgetBytes
            && VorbisBytes <= AudioImportPolicy.VorbisBudgetBytes
            && StreamingBytes <= AudioImportPolicy.StreamingBudgetBytes;

        /// <summary>True when total usage meets or exceeds the 85% warning threshold.</summary>
        public bool IsWarning => BudgetUsagePercent >= AudioImportPolicy.WarningThresholdPercent;

        /// <summary>Creates an immutable <see cref="AudioMemoryBudgetReport"/>.</summary>
        /// <remarks>Pre: all counts and byte totals &gt;= 0. Post: fields initialized. Side effects: none.</remarks>
        public AudioMemoryBudgetReport(
            long adpcmBytes,
            long vorbisBytes,
            long streamingBytes,
            int adpcmClipCount,
            int vorbisClipCount,
            int streamingClipCount)
        {
            AdpcmBytes = adpcmBytes;
            VorbisBytes = vorbisBytes;
            StreamingBytes = streamingBytes;
            AdpcmClipCount = adpcmClipCount;
            VorbisClipCount = vorbisClipCount;
            StreamingClipCount = streamingClipCount;
        }
    }

    /// <summary>
    /// Deterministic audio compression, load-type classification, and Steam Deck 64 MB memory budget rules
    /// aligned with <c>Data/audio/audio-manifest.json</c> (P7-03).
    /// </summary>
    /// <remarks>
    /// Pre: stateless pure policy engine.
    /// Post: produces deterministic import settings and RAM estimates without UnityEngine dependencies.
    /// Side effects: none.
    /// </remarks>
    public static class AudioImportPolicy
    {
        /// <summary>Total resident audio RAM cap on Steam Deck (64.0 MB).</summary>
        public const long TotalBudgetBytes = 64L * 1024L * 1024L;

        /// <summary>ADPCM / DecompressOnLoad sub-budget (32.0 MB).</summary>
        public const long AdpcmBudgetBytes = 32L * 1024L * 1024L;

        /// <summary>Vorbis / CompressedInMemory sub-budget (24.0 MB).</summary>
        public const long VorbisBudgetBytes = 24L * 1024L * 1024L;

        /// <summary>Streaming headers + ring buffers sub-budget (8.0 MB).</summary>
        public const long StreamingBudgetBytes = 8L * 1024L * 1024L;

        /// <summary>Warning threshold percentage from <c>audio-manifest.json</c>.</summary>
        public const int WarningThresholdPercent = 85;

        /// <summary>Maximum clip duration in seconds eligible for DecompressOnLoad ADPCM.</summary>
        public const float MaxAdpcmDurationSec = 4.0f;

        /// <summary>Maximum clip duration in seconds eligible for CompressedInMemory before switching to Streaming.</summary>
        public const float MaxCompressedInMemoryDurationSec = 30.0f;

        /// <summary>Default Vorbis quality (0.7 = ~128 kbps stereo, transparent for BGM and ambience).</summary>
        public const float DefaultVorbisQuality = 0.7f;

        /// <summary>Target maximum sample rate in Hz (44.1 kHz).</summary>
        public const int DefaultSampleRateHz = 44100;

        /// <summary>Streaming header overhead per clip in bytes (8 KB).</summary>
        public const long StreamingHeaderOverheadBytes = 8L * 1024L;

        /// <summary>Streaming ring buffer size per active stream in bytes (256 KB).</summary>
        public const long StreamBufferBytesPerActiveTrack = 256L * 1024L;

        /// <summary>Maximum concurrent BGM/ambient streams (2 for crossfade).</summary>
        public const int MaxConcurrentStreams = 2;

        /// <summary>Classifies an audio clip into its canonical P7-03 <see cref="AudioImportSpec"/>.</summary>
        /// <remarks>
        /// Pre: <paramref name="assetPath"/> is non-empty; <paramref name="durationSec"/> &gt;= 0.
        /// Post: BGM and &gt;30 s clips use Streaming Vorbis; ambient loops and 4–30 s clips use CompressedInMemory Vorbis;
        ///       short SFX (&lt;= 4 s) use DecompressOnLoad ADPCM with ForceToMono=true.
        /// Side effects: throws <see cref="ContractException"/> in Editor/Development on invalid arguments.
        /// </remarks>
        public static AudioImportSpec ClassifyClip(string assetPath, float durationSec, bool isLooping = false)
        {
            Contract.Requires(!string.IsNullOrEmpty(assetPath), "assetPath must be non-empty");
            Contract.Requires(durationSec >= 0f && !float.IsNaN(durationSec), "durationSec must be non-negative");

            string normalized = assetPath.Replace('\\', '/');
            int lastSlash = normalized.LastIndexOf('/');
            string fileName = lastSlash >= 0 ? normalized.Substring(lastSlash + 1) : normalized;

            bool isBgm = normalized.IndexOf("/BGM/", StringComparison.OrdinalIgnoreCase) >= 0
                || fileName.StartsWith("bgm_", StringComparison.OrdinalIgnoreCase);

            if (isBgm || durationSec > MaxCompressedInMemoryDurationSec)
            {
                return new AudioImportSpec(
                    AudioLoadTier.Streaming,
                    AudioCompressionTier.Vorbis,
                    DefaultVorbisQuality,
                    forceToMono: false,
                    loadInBackground: true,
                    preloadAudioData: false,
                    maxSampleRateHz: DefaultSampleRateHz);
            }

            bool isAmbient = fileName.StartsWith("amb_", StringComparison.OrdinalIgnoreCase);
            if (isAmbient || isLooping || durationSec > MaxAdpcmDurationSec)
            {
                return new AudioImportSpec(
                    AudioLoadTier.CompressedInMemory,
                    AudioCompressionTier.Vorbis,
                    DefaultVorbisQuality,
                    forceToMono: !isAmbient,
                    loadInBackground: isAmbient,
                    preloadAudioData: !isAmbient,
                    maxSampleRateHz: DefaultSampleRateHz);
            }

            // Short transient SFX (elements, combat, creatures, dungeon stings, UI): ADPCM + DecompressOnLoad + Mono.
            return new AudioImportSpec(
                AudioLoadTier.DecompressOnLoad,
                AudioCompressionTier.Adpcm,
                DefaultVorbisQuality,
                forceToMono: true,
                loadInBackground: false,
                preloadAudioData: true,
                maxSampleRateHz: DefaultSampleRateHz);
        }

        /// <summary>Estimates resident RAM in bytes for a single clip under <paramref name="spec"/>.</summary>
        /// <remarks>
        /// Pre: durationSec &gt;= 0; channels &gt;= 1; sampleRateHz &gt; 0.
        /// Post: returns non-negative resident byte estimate matching <c>audio-manifest.json</c> formulas.
        /// Side effects: throws <see cref="ContractException"/> in Editor/Development on invalid arguments.
        /// </remarks>
        public static long EstimateResidentRamBytes(
            in AudioImportSpec spec,
            float durationSec,
            int channels,
            int sampleRateHz)
        {
            Contract.Requires(durationSec >= 0f && !float.IsNaN(durationSec), "durationSec must be non-negative");
            Contract.Requires(channels >= 1, "channels must be >= 1");
            Contract.Requires(sampleRateHz > 0, "sampleRateHz must be positive");

            int effectiveChannels = spec.ForceToMono ? 1 : channels;
            int effectiveRate = Math.Min(sampleRateHz, spec.MaxSampleRateHz);

            switch (spec.LoadTier)
            {
                case AudioLoadTier.Streaming:
                    // Streaming clips only keep their seek header resident when idle; ring buffers are counted once globally.
                    return StreamingHeaderOverheadBytes;

                case AudioLoadTier.CompressedInMemory:
                    // Vorbis @ ~128 kbps stereo (64 kbps mono) = 16000 bytes/sec stereo, 8000 bytes/sec mono.
                    double bytesPerSec = effectiveChannels == 1 ? 8000.0 : 16000.0;
                    return (long)Math.Ceiling(durationSec * bytesPerSec);

                case AudioLoadTier.DecompressOnLoad:
                default:
                    // Unity DecompressOnLoad decodes ADPCM into 16-bit PCM (2 bytes/sample) on load;
                    // for conservative Steam Deck RAM budgeting we count decoded PCM16 bytes when DecompressOnLoad,
                    // or 4-bit ADPCM when compressed. Here we use 16-bit PCM (2 bytes/sample) as the worst-case ceiling.
                    return (long)Math.Ceiling((double)durationSec * effectiveRate * effectiveChannels * 2.0);
            }
        }

        /// <summary>Evaluates aggregate resident audio RAM across a catalog of clips.</summary>
        /// <remarks>
        /// Pre: <paramref name="clips"/> is non-null.
        /// Post: returns an <see cref="AudioMemoryBudgetReport"/> including concurrent streaming ring buffers.
        /// Side effects: throws <see cref="ContractException"/> in Editor/Development if <paramref name="clips"/> is null.
        /// </remarks>
        public static AudioMemoryBudgetReport EvaluateBudget(IReadOnlyList<AudioClipDescriptor> clips)
        {
            Contract.Requires(clips != null, "clips must not be null");

            long adpcmBytes = 0;
            long vorbisBytes = 0;
            long streamingBytes = 0;
            int adpcmCount = 0;
            int vorbisCount = 0;
            int streamingCount = 0;

            for (int i = 0; i < clips.Count; i++)
            {
                AudioClipDescriptor c = clips[i];
                AudioImportSpec spec = ClassifyClip(c.AssetPath, c.DurationSec, c.IsLooping);
                long bytes = EstimateResidentRamBytes(spec, c.DurationSec, c.Channels, c.SampleRateHz);
                switch (spec.LoadTier)
                {
                    case AudioLoadTier.Streaming:
                        streamingBytes += bytes;
                        streamingCount++;
                        break;
                    case AudioLoadTier.CompressedInMemory:
                        vorbisBytes += bytes;
                        vorbisCount++;
                        break;
                    case AudioLoadTier.DecompressOnLoad:
                    default:
                        adpcmBytes += bytes;
                        adpcmCount++;
                        break;
                }
            }

            if (streamingCount > 0)
            {
                int activeStreams = Math.Min(streamingCount, MaxConcurrentStreams);
                streamingBytes += activeStreams * StreamBufferBytesPerActiveTrack;
            }

            return new AudioMemoryBudgetReport(
                adpcmBytes,
                vorbisBytes,
                streamingBytes,
                adpcmCount,
                vorbisCount,
                streamingCount);
        }
    }
}
