using Cosmimera.Bootstrap.Demo;
using Cosmimera.Core.Contracts;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class SoakMemoryTrackerTests
    {
        private const long Mb = 1024L * 1024L;

        [Test]
        public void Flat_memory_and_resource_curve_passes_long_soak_thresholds()
        {
            var tracker = new SoakMemoryTracker();
            for (int i = 0; i < 10; i++)
            {
                // 20 minutes per cycle -> 3 hours total; tiny +/- 2 MB oscillation around 256 MB.
                long jitter = (i % 2 == 0 ? 1 : -1) * 2 * Mb;
                tracker.Record(new SoakSample(
                    cycleIndex: i,
                    elapsedSeconds: i * 1200.0,
                    totalAllocatedBytes: 256 * Mb + jitter,
                    totalReservedBytes: 512 * Mb,
                    gcHeapBytes: 64 * Mb,
                    meshCount: 120 + (i % 2),
                    textureCount: 80,
                    materialCount: 45,
                    leakedPlayableGraphs: 0,
                    nativeLeakLogCount: 0,
                    planetTypeId: "verdant_planet",
                    planetSeed: (ulong)(2026 + i)));
            }

            SoakVerdict verdict = tracker.Evaluate(SoakThresholds.LongSoakDefault);
            Assert.That(verdict.Passed, Is.True, string.Join("; ", verdict.FailureReasons));
            Assert.That(verdict.SampleCount, Is.EqualTo(10));
            Assert.That(verdict.EvaluatedSampleCount, Is.EqualTo(8));
            Assert.That(verdict.TotalLeakedPlayableGraphs, Is.EqualTo(0));
            Assert.That(verdict.TotalNativeLeakLogs, Is.EqualTo(0));

            string json = tracker.ToJsonReport(verdict);
            JObject parsed = JObject.Parse(json);
            Assert.That(parsed["verdict"]["passed"].Value<bool>(), Is.True);
            Assert.That(((JArray)parsed["samples"]).Count, Is.EqualTo(10));

            string csv = tracker.ToCsv();
            Assert.That(csv, Does.StartWith("cycle,elapsed_sec,"));
            Assert.That(csv.Split('\n').Length, Is.GreaterThanOrEqualTo(11));
        }

        [Test]
        public void Sustained_memory_leak_fails_hourly_and_cycle_slope_thresholds()
        {
            var tracker = new SoakMemoryTracker();
            for (int i = 0; i < 8; i++)
            {
                // +20 MB every 10 minutes = +120 MB/hr leak.
                tracker.Record(new SoakSample(
                    cycleIndex: i,
                    elapsedSeconds: i * 600.0,
                    totalAllocatedBytes: (200 + i * 20) * Mb,
                    totalReservedBytes: 600 * Mb,
                    gcHeapBytes: 80 * Mb,
                    meshCount: 100,
                    textureCount: 60,
                    materialCount: 30,
                    leakedPlayableGraphs: 0,
                    nativeLeakLogCount: 0,
                    planetTypeId: "volcanic_planet",
                    planetSeed: (ulong)(100 + i)));
            }

            SoakVerdict verdict = tracker.Evaluate(SoakThresholds.LongSoakDefault);
            Assert.That(verdict.Passed, Is.False);
            Assert.That(verdict.AllocatedSlopeMbPerHour, Is.GreaterThan(100.0));
            Assert.That(verdict.FailureReasons, Has.Some.Contains("MB/hr"));
            Assert.That(verdict.FailureReasons, Has.Some.Contains("MB/cycle"));
        }

        [Test]
        public void Dynamic_mesh_and_texture_leaks_are_flagged()
        {
            var tracker = new SoakMemoryTracker();
            for (int i = 0; i < 6; i++)
            {
                tracker.Record(new SoakSample(
                    cycleIndex: i,
                    elapsedSeconds: i * 30.0,
                    totalAllocatedBytes: 150 * Mb,
                    totalReservedBytes: 300 * Mb,
                    gcHeapBytes: 40 * Mb,
                    meshCount: 100 + i * 10,
                    textureCount: 50 + i * 8,
                    materialCount: 25,
                    leakedPlayableGraphs: 0,
                    nativeLeakLogCount: 0,
                    planetTypeId: "ocean_planet",
                    planetSeed: (ulong)(500 + i)));
            }

            SoakVerdict verdict = tracker.Evaluate(SoakThresholds.ShortSmokeDefault);
            Assert.That(verdict.Passed, Is.False);
            Assert.That(verdict.MeshSlopePerCycle, Is.GreaterThan(9.0));
            Assert.That(verdict.TextureSlopePerCycle, Is.GreaterThan(7.0));
            Assert.That(verdict.FailureReasons, Has.Some.Contains("Mesh"));
            Assert.That(verdict.FailureReasons, Has.Some.Contains("Texture"));
        }

        [Test]
        public void NativeArray_and_PlayableGraph_leaks_fail_immediately()
        {
            var tracker = new SoakMemoryTracker();
            for (int i = 0; i < 4; i++)
            {
                tracker.Record(new SoakSample(
                    cycleIndex: i,
                    elapsedSeconds: i * 15.0,
                    totalAllocatedBytes: 128 * Mb,
                    totalReservedBytes: 256 * Mb,
                    gcHeapBytes: 32 * Mb,
                    meshCount: 50,
                    textureCount: 40,
                    materialCount: 20,
                    leakedPlayableGraphs: i == 2 ? 1 : 0,
                    nativeLeakLogCount: i == 3 ? 2 : 0,
                    planetTypeId: "desert_planet",
                    planetSeed: (ulong)(900 + i)));
            }

            SoakVerdict verdict = tracker.Evaluate(SoakThresholds.ShortSmokeDefault);
            Assert.That(verdict.Passed, Is.False);
            Assert.That(verdict.TotalLeakedPlayableGraphs, Is.EqualTo(1));
            Assert.That(verdict.TotalNativeLeakLogs, Is.EqualTo(2));
            Assert.That(verdict.FailureReasons, Has.Some.Contains("PlayableGraph"));
            Assert.That(verdict.FailureReasons, Has.Some.Contains("NativeArray"));
        }

        [Test]
        public void NativeLeakLog_classifier_matches_unity_leak_messages_only()
        {
            Assert.That(SoakMemoryTracker.IsNativeLeakLog(
                "A Native Collection has not been disposed, resulting in a memory leak."), Is.True);
            Assert.That(SoakMemoryTracker.IsNativeLeakLog(
                "NativeArray leaked 4096 bytes in allocator Persistent"), Is.True);
            Assert.That(SoakMemoryTracker.IsNativeLeakLog(
                "Normal gameplay log message about planet landing"), Is.False);
            Assert.That(SoakMemoryTracker.IsNativeLeakLog(null), Is.False);
        }

        [Test]
        public void Contract_preconditions_reject_invalid_samples_and_insufficient_history()
        {
            Assert.Throws<ContractException>(() => new SoakSample(
                -1, 0.0, 0, 0, 0, 0, 0, 0, 0, 0, "verdant", 1));
            Assert.Throws<ContractException>(() => new SoakSample(
                0, -1.0, 0, 0, 0, 0, 0, 0, 0, 0, "verdant", 1));
            Assert.Throws<ContractException>(() => new SoakThresholds(
                -1, 10.0, 5.0, 1.5, 1.0, 1.0));

            var tracker = new SoakMemoryTracker();
            tracker.Record(new SoakSample(0, 10.0, 10 * Mb, 20 * Mb, 5 * Mb, 10, 10, 10, 0, 0, "verdant", 1));
            Assert.Throws<ContractException>(() =>
                tracker.Record(new SoakSample(1, 5.0, 10 * Mb, 20 * Mb, 5 * Mb, 10, 10, 10, 0, 0, "verdant", 2)));
            Assert.Throws<ContractException>(() => tracker.Evaluate(SoakThresholds.ShortSmokeDefault));
        }
    }
}
