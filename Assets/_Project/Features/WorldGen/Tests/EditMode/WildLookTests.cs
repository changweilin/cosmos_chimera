using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using NUnit.Framework;

namespace Cosmimera.WorldGen.Tests
{
    // REQ: docs/design/planet-world.md#自然生物 — size ±8 %, 12 % injured, bosses/elites exempt.
    public sealed class WildLookTests
    {
        private const int Samples = 20000;

        [Test]
        public void DrawLook_stays_inside_the_bounds_and_spreads_across_them()
        {
            int minSize = int.MaxValue, maxSize = int.MinValue, minShade = int.MaxValue, maxShade = int.MinValue;
            long sizeSum = 0;
            for (ulong k = 0; k < Samples; k++)
            {
                IndividualLook look = WildIndividual.DrawLook(WildIndividual.KeyFor(99, k), true);
                Assert.That(look.SizePermille, Is.InRange(IndividualLook.MinSizePermille, IndividualLook.MaxSizePermille));
                Assert.That(look.ShadePermille, Is.InRange(-IndividualLook.MaxShadePermille, IndividualLook.MaxShadePermille));
                minSize = System.Math.Min(minSize, look.SizePermille);
                maxSize = System.Math.Max(maxSize, look.SizePermille);
                minShade = System.Math.Min(minShade, look.ShadePermille);
                maxShade = System.Math.Max(maxShade, look.ShadePermille);
                sizeSum += look.SizePermille;
            }

            Assert.That(minSize, Is.EqualTo(IndividualLook.MinSizePermille), "−8 % is reached");
            Assert.That(maxSize, Is.EqualTo(IndividualLook.MaxSizePermille), "+8 % is reached");
            Assert.That(minShade, Is.LessThan(0));
            Assert.That(maxShade, Is.GreaterThan(0));
            Assert.That(sizeSum / (double)Samples, Is.EqualTo(1000.0).Within(3.0), "centred on the species size");
        }

        [Test]
        public void DrawLook_injures_about_twelve_percent_and_only_when_allowed()
        {
            int injured = 0;
            for (ulong k = 0; k < Samples; k++)
            {
                ulong key = WildIndividual.KeyFor(7, k);
                IndividualLook eligible = WildIndividual.DrawLook(key, true);
                IndividualLook exempt = WildIndividual.DrawLook(key, false);
                Assert.That(exempt.Marks, Is.EqualTo(InjuryMarks.None), "bosses/elites are never injured");
                Assert.That(exempt.SizePermille, Is.EqualTo(eligible.SizePermille), "the exemption never shifts size");
                Assert.That(exempt.ShadePermille, Is.EqualTo(eligible.ShadePermille), "the exemption never shifts shade");
                injured += eligible.Marks != InjuryMarks.None ? 1 : 0;
            }

            // 12 % of 20000 = 2400, σ ≈ 46: ±5σ.
            Assert.That(injured, Is.InRange(2170, 2630));
        }

        [Test]
        public void DrawLook_is_deterministic()
        {
            for (ulong k = 0; k < 200; k++)
            {
                ulong key = WildIndividual.KeyFor(3, k);
                Assert.That(WildIndividual.DrawLook(key, true), Is.EqualTo(WildIndividual.DrawLook(key, true)));
            }
        }

        [Test]
        public void Injured_iff_marks_and_WithLook_keeps_everything_else()
        {
            NicheDef niche = NicheFixture();
            try
            {
                CheckWithLook(new WildIndividual(niche, Habit.Tolerant, DielActivity.Cathemeral, 400, 1000, 500, 42));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(niche);
            }
        }

        private static void CheckWithLook(WildIndividual plain)
        {
            Assert.That(plain.Look, Is.EqualTo(IndividualLook.Neutral));
            Assert.That(plain.Injured, Is.False);

            WildIndividual hurt = plain.WithLook(new IndividualLook(930, -50, InjuryMarks.ChippedHorn));
            Assert.That(hurt.Injured, Is.True);
            Assert.That(hurt.Look.SizePermille, Is.EqualTo(930));
            Assert.That(hurt.Niche, Is.SameAs(plain.Niche));
            Assert.That(hurt.StreamKey, Is.EqualTo(42UL));
            Assert.That(hurt.SpeedPermilleMean, Is.EqualTo(400));
            Assert.That(plain.WithLook(new IndividualLook(1080, 120, InjuryMarks.None)).Injured, Is.False);
        }

        [Test]
        public void IndividualLook_rejects_out_of_range_values()
        {
            Assert.Throws<ContractException>(() => new IndividualLook(919, 0, InjuryMarks.None));
            Assert.Throws<ContractException>(() => new IndividualLook(1081, 0, InjuryMarks.None));
            Assert.Throws<ContractException>(() => new IndividualLook(1000, 121, InjuryMarks.None));
            Assert.Throws<ContractException>(() => new IndividualLook(1000, -121, InjuryMarks.None));
            Assert.Throws<ContractException>(() => new IndividualLook(1000, 0, (InjuryMarks)4));
            Assert.DoesNotThrow(() => new IndividualLook(920, -120, InjuryMarks.Scar | InjuryMarks.ChippedHorn));
            Assert.That(IndividualLook.IsValid(0, 0, InjuryMarks.None), Is.False, "default(IndividualLook) is not a look");
        }

        private static NicheDef NicheFixture()
        {
            NicheDef n = UnityEngine.ScriptableObject.CreateInstance<NicheDef>();
            n.SetId("niche_look_test");
            n.Set("test", new System.Collections.Generic.List<string> { "grassland" },
                new System.Collections.Generic.List<HabitWeight> { new HabitWeight(Habit.Tolerant, 1) },
                WanderMode.BoundedRandom, 6000, 0,
                new WanderDistribution(400, 0, 0, 1, 1000),
                new WanderDistribution(1000, 0, 0, 1, 60000),
                new WanderDistribution(500, 0, 0, 1, 60000));
            return n;
        }
    }
}
