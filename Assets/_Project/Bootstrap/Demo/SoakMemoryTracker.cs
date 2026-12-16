using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Cosmimera.Core.Contracts;
using Newtonsoft.Json;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>Single post-cycle memory and engine-resource snapshot captured during a soak test (P7-12).</summary>
    /// <remarks>
    /// Pre: all byte counts, object counts, cycle index, and elapsed seconds are non-negative.
    /// Post: immutable snapshot ready for trend regression and serialization.
    /// Side effects: none.
    /// </remarks>
    public readonly struct SoakSample
    {
        /// <summary>Zero-based soak cycle index.</summary>
        public int CycleIndex { get; }

        /// <summary>Elapsed wall-clock seconds since soak test start.</summary>
        public double ElapsedSeconds { get; }

        /// <summary>Total Unity-allocated memory in bytes (<c>Profiler.GetTotalAllocatedMemoryLong()</c>).</summary>
        public long TotalAllocatedBytes { get; }

        /// <summary>Total Unity-reserved memory in bytes (<c>Profiler.GetTotalReservedMemoryLong()</c>).</summary>
        public long TotalReservedBytes { get; }

        /// <summary>Managed GC heap size in bytes (<c>GC.GetTotalMemory(true)</c>).</summary>
        public long GcHeapBytes { get; }

        /// <summary>Live <c>Mesh</c> object count after cycle teardown.</summary>
        public int MeshCount { get; }

        /// <summary>Live <c>Texture</c> object count after cycle teardown.</summary>
        public int TextureCount { get; }

        /// <summary>Live <c>Material</c> object count after cycle teardown.</summary>
        public int MaterialCount { get; }

        /// <summary>Number of undisposed <c>PlayableGraph</c> instances detected in this cycle.</summary>
        public int LeakedPlayableGraphs { get; }

        /// <summary>Number of Unity <c>NativeArray</c>/<c>NativeContainer</c> leak log lines observed in this cycle.</summary>
        public int NativeLeakLogCount { get; }

        /// <summary>Planet type identifier exercised in this cycle.</summary>
        public string PlanetTypeId { get; }

        /// <summary>Planet seed exercised in this cycle.</summary>
        public ulong PlanetSeed { get; }

        /// <summary>Creates a validated soak sample snapshot.</summary>
        /// <remarks>
        /// Pre: numeric metrics &gt;= 0; <paramref name="elapsedSeconds"/> is finite and &gt;= 0.
        /// Post: all properties initialized to the provided values (null <paramref name="planetTypeId"/> normalized to empty string).
        /// Side effects: none.
        /// </remarks>
        public SoakSample(
            int cycleIndex,
            double elapsedSeconds,
            long totalAllocatedBytes,
            long totalReservedBytes,
            long gcHeapBytes,
            int meshCount,
            int textureCount,
            int materialCount,
            int leakedPlayableGraphs,
            int nativeLeakLogCount,
            string planetTypeId,
            ulong planetSeed)
        {
            Contract.Requires(cycleIndex >= 0, "cycleIndex >= 0");
            Contract.Requires(!double.IsNaN(elapsedSeconds) && !double.IsInfinity(elapsedSeconds) && elapsedSeconds >= 0.0,
                "elapsedSeconds must be finite and >= 0");
            Contract.Requires(totalAllocatedBytes >= 0, "totalAllocatedBytes >= 0");
            Contract.Requires(totalReservedBytes >= 0, "totalReservedBytes >= 0");
            Contract.Requires(gcHeapBytes >= 0, "gcHeapBytes >= 0");
            Contract.Requires(meshCount >= 0, "meshCount >= 0");
            Contract.Requires(textureCount >= 0, "textureCount >= 0");
            Contract.Requires(materialCount >= 0, "materialCount >= 0");
            Contract.Requires(leakedPlayableGraphs >= 0, "leakedPlayableGraphs >= 0");
            Contract.Requires(nativeLeakLogCount >= 0, "nativeLeakLogCount >= 0");

            CycleIndex = cycleIndex;
            ElapsedSeconds = elapsedSeconds;
            TotalAllocatedBytes = totalAllocatedBytes;
            TotalReservedBytes = totalReservedBytes;
            GcHeapBytes = gcHeapBytes;
            MeshCount = meshCount;
            TextureCount = textureCount;
            MaterialCount = materialCount;
            LeakedPlayableGraphs = leakedPlayableGraphs;
            NativeLeakLogCount = nativeLeakLogCount;
            PlanetTypeId = planetTypeId ?? string.Empty;
            PlanetSeed = planetSeed;
        }
    }

    /// <summary>Leak-detection thresholds evaluated over post-warmup soak samples (P7-12).</summary>
    /// <remarks>
    /// Pre: warmupCycles &gt;= 0; all numeric budgets &gt; 0 (except object growth slopes which must be &gt;= 0).
    /// Post: immutable threshold specification.
    /// Side effects: none.
    /// </remarks>
    public readonly struct SoakThresholds
    {
        /// <summary>Leading cycles excluded from slope regression to absorb JIT and shader/cache warmup.</summary>
        public int WarmupCycles { get; }

        /// <summary>Maximum allowed allocated-memory growth rate in MB/hour (applied when evaluation span &gt;= 60 s).</summary>
        public double MaxAllocatedSlopeMbPerHour { get; }

        /// <summary>Maximum allowed allocated-memory growth per cycle in MB.</summary>
        public double MaxAllocatedSlopeMbPerCycle { get; }

        /// <summary>Maximum allowed peak-to-baseline allocated-memory ratio.</summary>
        public double MaxPeakToBaselineRatio { get; }

        /// <summary>Maximum allowed net <c>Mesh</c> object growth per cycle.</summary>
        public double MaxMeshGrowthPerCycle { get; }

        /// <summary>Maximum allowed net <c>Texture</c> object growth per cycle.</summary>
        public double MaxTextureGrowthPerCycle { get; }

        /// <summary>Whether any leaked <c>PlayableGraph</c> fails the soak test.</summary>
        public bool RequireZeroPlayableGraphLeaks { get; }

        /// <summary>Whether any Unity <c>NativeArray</c> leak log fails the soak test.</summary>
        public bool RequireZeroNativeLeaks { get; }

        /// <summary>Creates a validated threshold set.</summary>
        /// <remarks>
        /// Pre: warmupCycles &gt;= 0; slope/ratio budgets positive; mesh/texture growth budgets &gt;= 0.
        /// Post: all threshold properties initialized.
        /// Side effects: none.
        /// </remarks>
        public SoakThresholds(
            int warmupCycles,
            double maxAllocatedSlopeMbPerHour,
            double maxAllocatedSlopeMbPerCycle,
            double maxPeakToBaselineRatio,
            double maxMeshGrowthPerCycle,
            double maxTextureGrowthPerCycle,
            bool requireZeroPlayableGraphLeaks = true,
            bool requireZeroNativeLeaks = true)
        {
            Contract.Requires(warmupCycles >= 0, "warmupCycles >= 0");
            Contract.Requires(maxAllocatedSlopeMbPerHour > 0.0, "maxAllocatedSlopeMbPerHour > 0");
            Contract.Requires(maxAllocatedSlopeMbPerCycle > 0.0, "maxAllocatedSlopeMbPerCycle > 0");
            Contract.Requires(maxPeakToBaselineRatio >= 1.0, "maxPeakToBaselineRatio >= 1.0");
            Contract.Requires(maxMeshGrowthPerCycle >= 0.0, "maxMeshGrowthPerCycle >= 0");
            Contract.Requires(maxTextureGrowthPerCycle >= 0.0, "maxTextureGrowthPerCycle >= 0");

            WarmupCycles = warmupCycles;
            MaxAllocatedSlopeMbPerHour = maxAllocatedSlopeMbPerHour;
            MaxAllocatedSlopeMbPerCycle = maxAllocatedSlopeMbPerCycle;
            MaxPeakToBaselineRatio = maxPeakToBaselineRatio;
            MaxMeshGrowthPerCycle = maxMeshGrowthPerCycle;
            MaxTextureGrowthPerCycle = maxTextureGrowthPerCycle;
            RequireZeroPlayableGraphLeaks = requireZeroPlayableGraphLeaks;
            RequireZeroNativeLeaks = requireZeroNativeLeaks;
        }

        /// <summary>Default thresholds for full 2–4 hour cross-planet/dungeon/combat soak runs.</summary>
        /// <remarks>Pre: none. Post: returns strict long-soak budgets. Side effects: none.</remarks>
        public static SoakThresholds LongSoakDefault => new SoakThresholds(
            warmupCycles: 2,
            maxAllocatedSlopeMbPerHour: 24.0,
            maxAllocatedSlopeMbPerCycle: 4.0,
            maxPeakToBaselineRatio: 1.60,
            maxMeshGrowthPerCycle: 2.0,
            maxTextureGrowthPerCycle: 2.0,
            requireZeroPlayableGraphLeaks: true,
            requireZeroNativeLeaks: true);

        /// <summary>Default thresholds for fast 3-cycle PlayMode CI smoke runs.</summary>
        /// <remarks>Pre: none. Post: returns smoke-test budgets tolerating 1 warmup cycle. Side effects: none.</remarks>
        public static SoakThresholds ShortSmokeDefault => new SoakThresholds(
            warmupCycles: 1,
            maxAllocatedSlopeMbPerHour: 64.0,
            maxAllocatedSlopeMbPerCycle: 16.0,
            maxPeakToBaselineRatio: 2.00,
            maxMeshGrowthPerCycle: 4.0,
            maxTextureGrowthPerCycle: 4.0,
            requireZeroPlayableGraphLeaks: true,
            requireZeroNativeLeaks: true);
    }

    /// <summary>Evaluation summary produced by <see cref="SoakMemoryTracker.Evaluate"/>.</summary>
    /// <remarks>
    /// Pre: constructed by <see cref="SoakMemoryTracker.Evaluate"/>.
    /// Post: <see cref="Passed"/> is true iff <see cref="FailureReasons"/> is empty.
    /// Side effects: none.
    /// </remarks>
    public sealed class SoakVerdict
    {
        /// <summary>Whether all soak leak and stability thresholds passed.</summary>
        public bool Passed { get; }

        /// <summary>Total recorded samples including warmup.</summary>
        public int SampleCount { get; }

        /// <summary>Number of post-warmup samples used for regression.</summary>
        public int EvaluatedSampleCount { get; }

        /// <summary>Total elapsed seconds across all recorded samples.</summary>
        public double TotalElapsedSeconds { get; }

        /// <summary>Baseline allocated bytes (first post-warmup sample).</summary>
        public long BaselineAllocatedBytes { get; }

        /// <summary>Final allocated bytes (last recorded sample).</summary>
        public long FinalAllocatedBytes { get; }

        /// <summary>Peak allocated bytes across post-warmup samples.</summary>
        public long PeakAllocatedBytes { get; }

        /// <summary>Peak allocated bytes divided by baseline allocated bytes (&gt;= 1.0 when baseline &gt; 0).</summary>
        public double PeakToBaselineRatio { get; }

        /// <summary>Ordinary least-squares allocated memory slope in MB/hour over post-warmup samples.</summary>
        public double AllocatedSlopeMbPerHour { get; }

        /// <summary>Ordinary least-squares allocated memory slope in MB/cycle over post-warmup samples.</summary>
        public double AllocatedSlopeMbPerCycle { get; }

        /// <summary>Ordinary least-squares live <c>Mesh</c> count slope per cycle.</summary>
        public double MeshSlopePerCycle { get; }

        /// <summary>Ordinary least-squares live <c>Texture</c> count slope per cycle.</summary>
        public double TextureSlopePerCycle { get; }

        /// <summary>Ordinary least-squares live <c>Material</c> count slope per cycle.</summary>
        public double MaterialSlopePerCycle { get; }

        /// <summary>Total leaked <c>PlayableGraph</c> instances across all samples.</summary>
        public int TotalLeakedPlayableGraphs { get; }

        /// <summary>Total Unity <c>NativeArray</c> leak log lines across all samples.</summary>
        public int TotalNativeLeakLogs { get; }

        /// <summary>Human-readable failure diagnostics (empty when <see cref="Passed"/> is true).</summary>
        public IReadOnlyList<string> FailureReasons { get; }

        /// <summary>Initializes an immutable soak verdict.</summary>
        /// <remarks>Pre: <paramref name="failureReasons"/> non-null. Post: <see cref="Passed"/> == (failureReasons.Count == 0). Side effects: none.</remarks>
        public SoakVerdict(
            int sampleCount,
            int evaluatedSampleCount,
            double totalElapsedSeconds,
            long baselineAllocatedBytes,
            long finalAllocatedBytes,
            long peakAllocatedBytes,
            double peakToBaselineRatio,
            double allocatedSlopeMbPerHour,
            double allocatedSlopeMbPerCycle,
            double meshSlopePerCycle,
            double textureSlopePerCycle,
            double materialSlopePerCycle,
            int totalLeakedPlayableGraphs,
            int totalNativeLeakLogs,
            IReadOnlyList<string> failureReasons)
        {
            Contract.Requires(failureReasons != null, "failureReasons != null");

            SampleCount = sampleCount;
            EvaluatedSampleCount = evaluatedSampleCount;
            TotalElapsedSeconds = totalElapsedSeconds;
            BaselineAllocatedBytes = baselineAllocatedBytes;
            FinalAllocatedBytes = finalAllocatedBytes;
            PeakAllocatedBytes = peakAllocatedBytes;
            PeakToBaselineRatio = peakToBaselineRatio;
            AllocatedSlopeMbPerHour = allocatedSlopeMbPerHour;
            AllocatedSlopeMbPerCycle = allocatedSlopeMbPerCycle;
            MeshSlopePerCycle = meshSlopePerCycle;
            TextureSlopePerCycle = textureSlopePerCycle;
            MaterialSlopePerCycle = materialSlopePerCycle;
            TotalLeakedPlayableGraphs = totalLeakedPlayableGraphs;
            TotalNativeLeakLogs = totalNativeLeakLogs;
            FailureReasons = failureReasons;
            Passed = failureReasons.Count == 0;
        }
    }

    /// <summary>
    /// Pure C# soak-test telemetry aggregator and leak detector (P7-12).
    /// Evaluates post-warmup memory slope, dynamic Mesh/Texture retention, PlayableGraph disposal, and NativeArray leak logs.
    /// </summary>
    /// <remarks>
    /// Pre: call <see cref="Record"/> at least twice beyond <see cref="SoakThresholds.WarmupCycles"/> before <see cref="Evaluate"/>.
    /// Post: produces deterministic <see cref="SoakVerdict"/>, JSON report, and CSV time series.
    /// Side effects: stores samples in an internal list.
    /// </remarks>
    public sealed class SoakMemoryTracker
    {
        private const double BytesPerMb = 1024.0 * 1024.0;
        private const double MinSecondsForHourlySlope = 60.0;

        private readonly List<SoakSample> _samples = new List<SoakSample>();

        /// <summary>Read-only view of all recorded soak samples in insertion order.</summary>
        public IReadOnlyList<SoakSample> Samples => _samples;

        /// <summary>Appends a post-cycle snapshot to the tracker.</summary>
        /// <remarks>
        /// Pre: if prior samples exist, <paramref name="sample"/>.ElapsedSeconds &gt;= previous ElapsedSeconds.
        /// Post: <see cref="Samples"/>.Count increases by 1.
        /// Side effects: appends to internal sample buffer.
        /// </remarks>
        public void Record(in SoakSample sample)
        {
            if (_samples.Count > 0)
            {
                SoakSample prev = _samples[_samples.Count - 1];
                Contract.Requires(sample.ElapsedSeconds >= prev.ElapsedSeconds,
                    "sample.ElapsedSeconds must be monotonically non-decreasing");
            }

            _samples.Add(sample);
        }

        /// <summary>Evaluates recorded samples against <paramref name="thresholds"/>.</summary>
        /// <remarks>
        /// Pre: <see cref="Samples"/>.Count &gt;= <paramref name="thresholds"/>.WarmupCycles + 2.
        /// Post: returns non-null <see cref="SoakVerdict"/> with OLS slopes and any threshold violations.
        /// Side effects: none.
        /// </remarks>
        public SoakVerdict Evaluate(in SoakThresholds thresholds)
        {
            int start = thresholds.WarmupCycles;
            Contract.Requires(_samples.Count >= start + 2,
                "Need at least WarmupCycles + 2 samples to evaluate soak trend");

            int evalCount = _samples.Count - start;
            long baselineAlloc = _samples[start].TotalAllocatedBytes;
            long finalAlloc = _samples[_samples.Count - 1].TotalAllocatedBytes;
            long peakAlloc = baselineAlloc;

            int totalLeakedGraphs = 0;
            int totalNativeLeaks = 0;
            for (int i = 0; i < _samples.Count; i++)
            {
                totalLeakedGraphs += _samples[i].LeakedPlayableGraphs;
                totalNativeLeaks += _samples[i].NativeLeakLogCount;
            }

            for (int i = start; i < _samples.Count; i++)
            {
                if (_samples[i].TotalAllocatedBytes > peakAlloc)
                {
                    peakAlloc = _samples[i].TotalAllocatedBytes;
                }
            }

            double peakRatio = baselineAlloc > 0 ? (double)peakAlloc / baselineAlloc : 1.0;
            double totalElapsed = _samples[_samples.Count - 1].ElapsedSeconds - _samples[0].ElapsedSeconds;
            double evalElapsed = _samples[_samples.Count - 1].ElapsedSeconds - _samples[start].ElapsedSeconds;

            double allocSlopeMbPerCycle = ComputeSlope(start, s => s.CycleIndex, s => s.TotalAllocatedBytes / BytesPerMb);
            double allocSlopeMbPerHour = evalElapsed >= MinSecondsForHourlySlope
                ? ComputeSlope(start, s => s.ElapsedSeconds / 3600.0, s => s.TotalAllocatedBytes / BytesPerMb)
                : 0.0;
            double meshSlopePerCycle = ComputeSlope(start, s => s.CycleIndex, s => s.MeshCount);
            double textureSlopePerCycle = ComputeSlope(start, s => s.CycleIndex, s => s.TextureCount);
            double materialSlopePerCycle = ComputeSlope(start, s => s.CycleIndex, s => s.MaterialCount);

            var failures = new List<string>();
            if (evalElapsed >= MinSecondsForHourlySlope && allocSlopeMbPerHour > thresholds.MaxAllocatedSlopeMbPerHour)
            {
                failures.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "Allocated memory slope {0:F2} MB/hr exceeds limit {1:F2} MB/hr",
                    allocSlopeMbPerHour,
                    thresholds.MaxAllocatedSlopeMbPerHour));
            }

            if (allocSlopeMbPerCycle > thresholds.MaxAllocatedSlopeMbPerCycle)
            {
                failures.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "Allocated memory slope {0:F2} MB/cycle exceeds limit {1:F2} MB/cycle",
                    allocSlopeMbPerCycle,
                    thresholds.MaxAllocatedSlopeMbPerCycle));
            }

            if (peakRatio > thresholds.MaxPeakToBaselineRatio)
            {
                failures.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "Peak/baseline allocated memory ratio {0:F2}x exceeds limit {1:F2}x",
                    peakRatio,
                    thresholds.MaxPeakToBaselineRatio));
            }

            if (meshSlopePerCycle > thresholds.MaxMeshGrowthPerCycle)
            {
                failures.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "Live Mesh count slope {0:F2}/cycle exceeds limit {1:F2}/cycle",
                    meshSlopePerCycle,
                    thresholds.MaxMeshGrowthPerCycle));
            }

            if (textureSlopePerCycle > thresholds.MaxTextureGrowthPerCycle)
            {
                failures.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "Live Texture count slope {0:F2}/cycle exceeds limit {1:F2}/cycle",
                    textureSlopePerCycle,
                    thresholds.MaxTextureGrowthPerCycle));
            }

            if (thresholds.RequireZeroPlayableGraphLeaks && totalLeakedGraphs > 0)
            {
                failures.Add($"Detected {totalLeakedGraphs} undisposed PlayableGraph instance(s)");
            }

            if (thresholds.RequireZeroNativeLeaks && totalNativeLeaks > 0)
            {
                failures.Add($"Detected {totalNativeLeaks} NativeArray/NativeContainer leak log(s)");
            }

            return new SoakVerdict(
                sampleCount: _samples.Count,
                evaluatedSampleCount: evalCount,
                totalElapsedSeconds: totalElapsed,
                baselineAllocatedBytes: baselineAlloc,
                finalAllocatedBytes: finalAlloc,
                peakAllocatedBytes: peakAlloc,
                peakToBaselineRatio: peakRatio,
                allocatedSlopeMbPerHour: allocSlopeMbPerHour,
                allocatedSlopeMbPerCycle: allocSlopeMbPerCycle,
                meshSlopePerCycle: meshSlopePerCycle,
                textureSlopePerCycle: textureSlopePerCycle,
                materialSlopePerCycle: materialSlopePerCycle,
                totalLeakedPlayableGraphs: totalLeakedGraphs,
                totalNativeLeakLogs: totalNativeLeaks,
                failureReasons: failures);
        }

        /// <summary>Serializes the verdict and all samples to indented JSON.</summary>
        /// <remarks>Pre: <paramref name="verdict"/> non-null. Post: valid JSON object string. Side effects: none.</remarks>
        public string ToJsonReport(SoakVerdict verdict)
        {
            Contract.Requires(verdict != null, "verdict != null");
            var payload = new
            {
                schema_version = 1,
                verdict = new
                {
                    passed = verdict.Passed,
                    sample_count = verdict.SampleCount,
                    evaluated_sample_count = verdict.EvaluatedSampleCount,
                    total_elapsed_seconds = verdict.TotalElapsedSeconds,
                    baseline_allocated_bytes = verdict.BaselineAllocatedBytes,
                    final_allocated_bytes = verdict.FinalAllocatedBytes,
                    peak_allocated_bytes = verdict.PeakAllocatedBytes,
                    peak_to_baseline_ratio = verdict.PeakToBaselineRatio,
                    allocated_slope_mb_per_hour = verdict.AllocatedSlopeMbPerHour,
                    allocated_slope_mb_per_cycle = verdict.AllocatedSlopeMbPerCycle,
                    mesh_slope_per_cycle = verdict.MeshSlopePerCycle,
                    texture_slope_per_cycle = verdict.TextureSlopePerCycle,
                    material_slope_per_cycle = verdict.MaterialSlopePerCycle,
                    total_leaked_playable_graphs = verdict.TotalLeakedPlayableGraphs,
                    total_native_leak_logs = verdict.TotalNativeLeakLogs,
                    failure_reasons = verdict.FailureReasons,
                },
                samples = _samples,
            };

            return JsonConvert.SerializeObject(payload, Formatting.Indented);
        }

        /// <summary>Exports all recorded samples as RFC-4180 CSV with invariant number formatting.</summary>
        /// <remarks>Pre: none. Post: header row plus one row per sample. Side effects: none.</remarks>
        public string ToCsv()
        {
            var sb = new StringBuilder();
            sb.AppendLine("cycle,elapsed_sec,total_alloc_bytes,total_reserved_bytes,gc_heap_bytes,mesh_count,texture_count,material_count,leaked_playable_graphs,native_leak_logs,planet_type,planet_seed");
            for (int i = 0; i < _samples.Count; i++)
            {
                SoakSample s = _samples[i];
                sb.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "{0},{1:F2},{2},{3},{4},{5},{6},{7},{8},{9},{10},{11}\n",
                    s.CycleIndex,
                    s.ElapsedSeconds,
                    s.TotalAllocatedBytes,
                    s.TotalReservedBytes,
                    s.GcHeapBytes,
                    s.MeshCount,
                    s.TextureCount,
                    s.MaterialCount,
                    s.LeakedPlayableGraphs,
                    s.NativeLeakLogCount,
                    s.PlanetTypeId,
                    s.PlanetSeed);
            }

            return sb.ToString();
        }

        /// <summary>Returns true if <paramref name="logMessage"/> indicates a Unity NativeCollection/NativeArray leak.</summary>
        /// <remarks>Pre: none (null/empty returns false). Post: pure classification. Side effects: none.</remarks>
        public static bool IsNativeLeakLog(string logMessage)
        {
            if (string.IsNullOrEmpty(logMessage))
            {
                return false;
            }

            return logMessage.IndexOf("A Native Collection has not been disposed", StringComparison.OrdinalIgnoreCase) >= 0
                   || logMessage.IndexOf("NativeArray", StringComparison.OrdinalIgnoreCase) >= 0
                   && logMessage.IndexOf("leak", StringComparison.OrdinalIgnoreCase) >= 0
                   || logMessage.IndexOf("NativeLeakDetection", StringComparison.OrdinalIgnoreCase) >= 0
                   && logMessage.IndexOf("leaked", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private double ComputeSlope(int startIndex, Func<SoakSample, double> xSelector, Func<SoakSample, double> ySelector)
        {
            int n = _samples.Count - startIndex;
            if (n < 2)
            {
                return 0.0;
            }

            double sumX = 0.0;
            double sumY = 0.0;
            for (int i = startIndex; i < _samples.Count; i++)
            {
                sumX += xSelector(_samples[i]);
                sumY += ySelector(_samples[i]);
            }

            double meanX = sumX / n;
            double meanY = sumY / n;

            double num = 0.0;
            double den = 0.0;
            for (int i = startIndex; i < _samples.Count; i++)
            {
                double dx = xSelector(_samples[i]) - meanX;
                double dy = ySelector(_samples[i]) - meanY;
                num += dx * dy;
                den += dx * dx;
            }

            return den > 1e-12 ? num / den : 0.0;
        }
    }
}
