using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using NUnit.Framework;

namespace Cosmimera.Combat.Tests
{
    // Balance values are placeholders, so these assert the formula's invariants and boundaries
    // (testing.md), plus a few hand-computed points that pin the rounding rule.
    public sealed class DamageModelTests
    {
        [TestCase(60, 100, 100, 100, 100, 60)]     // all neutral (100) -> 1x
        [TestCase(60, 150, 100, 100, 100, 120)]    // mastery 150 -> 2x
        [TestCase(60, 50, 100, 100, 100, 30)]      // mastery 50 -> 0.5x
        [TestCase(60, 0, 100, 100, 100, 15)]       // mastery 0 -> 0.25x
        [TestCase(60, 125, 100, 100, 100, 85)]     // mastery 125 -> 60 * sqrt(2) = 84.85 -> 85
        [TestCase(60, 100, 150, 100, 100, 30)]     // resist 150 -> 0.5x
        [TestCase(60, 100, 50, 100, 100, 120)]     // resist 50 -> 2x
        [TestCase(60, 100, 100, 150, 100, 120)]    // atk 150 vs def 100 -> 2x
        [TestCase(60, 100, 100, 50, 100, 30)]      // atk 50 vs def 100 -> 0.5x
        [TestCase(60, 100, 100, 100, 150, 30)]     // atk 100 vs def 150 -> 0.5x
        [TestCase(33, 100, 150, 100, 100, 17)]     // 16.5 rounds half up
        public void Hand_computed_points(int power, int mastery, int resist, int atk, int def, int expected)
        {
            Assert.AreEqual(expected, DamageModel.Compute(power, mastery, resist, atk, def));
        }

        [Test]
        public void Three_arg_overload_matches_neutral_attack_and_defence()
        {
            Assert.AreEqual(
                DamageModel.Compute(60, 125, 75, DamageModel.NeutralStat, DamageModel.NeutralStat, LevelCurve.PpmOne),
                DamageModel.Compute(60, 125, 75));
        }

        [Test]
        public void Zero_power_deals_zero()
        {
            Assert.AreEqual(0, DamageModel.Compute(0, 125, 25, 200, 50));
        }

        [Test]
        public void Non_zero_power_never_rounds_to_zero()
        {
            Assert.AreEqual(1, DamageModel.Compute(1, 0, 300, 0, 500));
            Assert.AreEqual(1, DamageModel.Compute(20, 0, 300, 0, 500));
        }

        [Test]
        public void Extreme_inputs_saturate_without_overflow()
        {
            int max = DamageModel.Compute(DamageModel.MaxPower, DamageModel.MaxMasteryPercent, -DamageModel.ResistClamp, 1000, 0);
            Assert.AreEqual(int.MaxValue, max);
        }

        [Test]
        public void Monotonic_in_every_input()
        {
            for (int resist = 25; resist <= 175; resist += 25)
            {
                for (int mastery = 0; mastery <= 125; mastery += 25)
                {
                    for (int power = 0; power <= 150; power += 15)
                    {
                        int d = DamageModel.Compute(power, mastery, resist, 100, 100);
                        Assert.GreaterOrEqual(d, 0);
                        Assert.GreaterOrEqual(DamageModel.Compute(power + 1, mastery, resist, 100, 100), d, "power");
                        Assert.GreaterOrEqual(DamageModel.Compute(power, mastery + 1, resist, 100, 100), d, "mastery");
                        Assert.LessOrEqual(DamageModel.Compute(power, mastery, resist + 1, 100, 100), d, "resist");
                        Assert.GreaterOrEqual(DamageModel.Compute(power, mastery, resist, 101, 100), d, "attack");
                        Assert.LessOrEqual(DamageModel.Compute(power, mastery, resist, 100, 101), d, "defence");
                        Assert.AreEqual(power == 0, d == 0, "zero iff power == 0");
                    }
                }
            }
        }

        [TestCase(-1, 0, 100, 100)]
        [TestCase(DamageModel.MaxPower + 1, 0, 100, 100)]
        [TestCase(10, -1, 100, 100)]
        [TestCase(10, DamageModel.MaxMasteryPercent + 1, 100, 100)]
        [TestCase(10, 100, -1, 100)]
        [TestCase(10, 100, 100, -1)]
        public void Out_of_range_inputs_violate_the_contract(int power, int mastery, int atk, int def)
        {
            Assert.Throws<ContractException>(() => DamageModel.Compute(power, mastery, 100, atk, def));
        }

        [Test]
        public void Level_100_attacker_is_unscaled_and_lower_levels_scale_down()
        {
            Assert.AreEqual(60, DamageModel.Compute(60, 100, 100, 100, 100, LevelCurve.Ppm(100)));
            Assert.AreEqual(6, DamageModel.Compute(60, 100, 100, 100, 100, LevelCurve.Ppm(1)));
        }

        [Test]
        public void Ten_level_advantage_scales_solely_by_level_curve()
        {
            const int power = 100_000;
            const int baseHp = 1_000_000_000;
            double evenRatio = DamageModel.Compute(power, 100, 100, 100, 100, LevelCurve.Ppm(20)) /
                (double)LevelCurve.Scale(baseHp, 20);
            double advRatio = DamageModel.Compute(power, 100, 100, 100, 100, LevelCurve.Ppm(30)) /
                (double)LevelCurve.Scale(baseHp, 20);
            Assert.AreEqual(System.Math.Pow(10.0, 10.0 / 99.0), advRatio / evenRatio, 1e-3);
        }

        [TestCase(1, 1)]
        [TestCase(10, 10)]
        [TestCase(37, 37)]
        [TestCase(100, 100)]
        [TestCase(60, 40)]
        [TestCase(20, 80)]
        public void Same_level_difference_gives_the_same_damage_to_hp_ratio(int attackerLevel, int targetLevel)
        {
            // Large numbers so integer rounding is far below the 0.1% tolerance.
            const int power = 100_000;
            const int baseHp = 1_000_000_000;
            int diff = attackerLevel - targetLevel;
            double Ratio(int la, int ld) =>
                DamageModel.Compute(power, 100, 100, 100, 100, LevelCurve.Ppm(la)) / (double)LevelCurve.Scale(baseHp, ld);

            int refTarget = diff >= 0 ? 1 : 1 - diff;
            int refAttacker = refTarget + diff;
            Assert.AreEqual(Ratio(refAttacker, refTarget), Ratio(attackerLevel, targetLevel),
                Ratio(refAttacker, refTarget) * 1e-3, $"diff {diff}");
        }

        [Test]
        public void Level_curve_is_strictly_increasing_between_ten_percent_and_one()
        {
            Assert.AreEqual(100_000, LevelCurve.Ppm(1));
            Assert.AreEqual(LevelCurve.PpmOne, LevelCurve.Ppm(100));
            for (int l = 2; l <= 100; l++)
            {
                Assert.Greater(LevelCurve.Ppm(l), LevelCurve.Ppm(l - 1), $"level {l}");
            }
        }
    }
}
