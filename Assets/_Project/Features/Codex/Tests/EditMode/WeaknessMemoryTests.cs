using Cosmimera.Codex;
using Cosmimera.Core.Contracts;
using NUnit.Framework;

namespace Cosmimera.Codex.Tests
{
    [TestFixture]
    public sealed class WeaknessMemoryTests
    {
        [Test]
        public void RecordElementHit_is_monotonic_and_scoped_by_species()
        {
            var mem = new WeaknessMemory();
            Assert.AreEqual(0, mem.GetHitMask("cr_a"));
            Assert.IsTrue(mem.RecordElementHit("cr_a", 3));
            Assert.IsFalse(mem.RecordElementHit("cr_a", 3));
            Assert.IsTrue(mem.RecordElementHit("cr_a", 7));
            Assert.AreEqual((ushort)((1 << 3) | (1 << 7)), mem.GetHitMask("cr_a"));
            Assert.AreEqual(0, mem.GetHitMask("cr_b"));

            mem.Clear();
            Assert.AreEqual(0, mem.GetHitMask("cr_a"));
        }

        [Test]
        public void GetRevealedMask_respects_hit_basic_codex_and_scout_potential()
        {
            var mem = new WeaknessMemory();
            var codex = new CodexProgress();

            Assert.AreEqual(0, mem.GetRevealedMask("cr_a", codex, hasScoutPotential: false));

            mem.RecordElementHit("cr_a", 2);
            Assert.AreEqual((ushort)(1 << 2), mem.GetRevealedMask("cr_a", codex, hasScoutPotential: false));
            Assert.AreEqual(WeaknessMemory.AllElementsMask, mem.GetRevealedMask("cr_a", codex, hasScoutPotential: true));

            codex.Record(CodexEvent.Encounter, "cr_a");
            Assert.AreEqual(WeaknessMemory.AllElementsMask, mem.GetRevealedMask("cr_a", codex, hasScoutPotential: false));
        }

        [Test]
        public void ExtractIntel_filters_sorts_and_caps_weaknesses_and_resistances()
        {
            // 0:120, 1:100, 2:60, 3:40, 4:80, 5:150, 6:150, 7:100, 8:100, 9:100
            var resists = new[] { 120, 100, 60, 40, 80, 150, 150, 100, 100, 100 };

            // Only elements 0, 1, 2 revealed
            ushort partial = (ushort)((1 << 0) | (1 << 1) | (1 << 2));
            WeaknessIntelSummary p = WeaknessMemory.ExtractIntel(resists, partial, maxWeak: 2, maxResist: 2);
            CollectionAssert.AreEqual(new[] { 2 }, p.WeakElementIndices);
            CollectionAssert.AreEqual(new[] { 0 }, p.ResistElementIndices);
            Assert.IsTrue(p.HasAny);

            // All revealed: weakest first (3:40, 2:60), strongest first with tie -> lower index (5:150, 6:150)
            WeaknessIntelSummary full = WeaknessMemory.ExtractIntel(resists, WeaknessMemory.AllElementsMask, maxWeak: 2, maxResist: 2);
            CollectionAssert.AreEqual(new[] { 3, 2 }, full.WeakElementIndices);
            CollectionAssert.AreEqual(new[] { 5, 6 }, full.ResistElementIndices);

            // Neutral only -> HasAny false
            var neutral = new[] { 100, 100, 100, 100, 100, 100, 100, 100, 100, 100 };
            WeaknessIntelSummary none = WeaknessMemory.ExtractIntel(neutral, WeaknessMemory.AllElementsMask);
            Assert.IsFalse(none.HasAny);
        }

        [Test]
        public void Preconditions_throw_ContractException()
        {
            var mem = new WeaknessMemory();
            Assert.Throws<ContractException>(() => mem.RecordElementHit("", 0));
            Assert.Throws<ContractException>(() => mem.RecordElementHit("cr_a", -1));
            Assert.Throws<ContractException>(() => mem.RecordElementHit("cr_a", 10));
            Assert.Throws<ContractException>(() => mem.GetHitMask("   "));
            Assert.Throws<ContractException>(() => mem.GetRevealedMask(null, null, false));
            Assert.Throws<ContractException>(() => WeaknessMemory.ExtractIntel(new int[9], WeaknessMemory.AllElementsMask));
            Assert.Throws<ContractException>(() => WeaknessMemory.ExtractIntel(new int[10], WeaknessMemory.AllElementsMask, maxWeak: -1));
            Assert.Throws<ContractException>(() => WeaknessMemory.ExtractIntel(new int[10], WeaknessMemory.AllElementsMask, maxResist: -1));
        }
    }
}
