using System;
using Cosmimera.GameData;
using NUnit.Framework;

namespace Cosmimera.WorldGen.Tests
{
    // REQ: docs/design/creature-ecology.md#晝夜活動性.
    public sealed class WildPresenceTests
    {
        [TestCase(DielActivity.Diurnal, DayPhase.Day, true)]
        [TestCase(DielActivity.Diurnal, DayPhase.Dawn, false)]
        [TestCase(DielActivity.Diurnal, DayPhase.Night, false)]
        [TestCase(DielActivity.Nocturnal, DayPhase.Night, true)]
        [TestCase(DielActivity.Nocturnal, DayPhase.Dusk, false)]
        [TestCase(DielActivity.Nocturnal, DayPhase.Day, false)]
        [TestCase(DielActivity.Crepuscular, DayPhase.Dawn, true)]
        [TestCase(DielActivity.Crepuscular, DayPhase.Dusk, true)]
        [TestCase(DielActivity.Crepuscular, DayPhase.Day, false)]
        [TestCase(DielActivity.Crepuscular, DayPhase.Night, false)]
        public void IsActive_follows_the_phase_table(DielActivity diel, DayPhase phase, bool active)
            => Assert.That(WildPresence.IsActive(diel, phase), Is.EqualTo(active));

        [Test]
        public void Cathemeral_is_active_in_every_phase()
        {
            foreach (DayPhase p in Enum.GetValues(typeof(DayPhase)))
            {
                Assert.That(WildPresence.IsActive(DielActivity.Cathemeral, p), Is.True, p.ToString());
            }
        }

        [Test]
        public void Outside_its_phase_a_normal_wild_hides_and_returns_when_the_phase_starts()
        {
            Assert.That(WildPresence.Decide(SpawnRole.Normal, DielActivity.Nocturnal, DayPhase.Day, false, false, false),
                Is.EqualTo(WildPresenceChange.Hide));
            Assert.That(WildPresence.Decide(SpawnRole.Normal, DielActivity.Nocturnal, DayPhase.Dusk, true, false, false),
                Is.EqualTo(WildPresenceChange.None), "stays hidden until its own phase");
            Assert.That(WildPresence.Decide(SpawnRole.Normal, DielActivity.Nocturnal, DayPhase.Night, true, false, false),
                Is.EqualTo(WildPresenceChange.Return));
            Assert.That(WildPresence.Decide(SpawnRole.Normal, DielActivity.Nocturnal, DayPhase.Night, false, false, false),
                Is.EqualTo(WildPresenceChange.None));
        }

        [TestCase(SpawnRole.Boss)]
        [TestCase(SpawnRole.Elite)]
        public void Boss_and_elite_are_always_present(SpawnRole role)
        {
            foreach (DayPhase p in Enum.GetValues(typeof(DayPhase)))
            {
                Assert.That(WildPresence.Decide(role, DielActivity.Nocturnal, p, false, false, false),
                    Is.EqualTo(WildPresenceChange.None), p.ToString());
            }
        }

        [Test]
        public void A_fighting_individual_leaves_only_after_the_fight()
        {
            Assert.That(WildPresence.Decide(SpawnRole.Normal, DielActivity.Diurnal, DayPhase.Night, false, true, false),
                Is.EqualTo(WildPresenceChange.None));
            Assert.That(WildPresence.Decide(SpawnRole.Normal, DielActivity.Diurnal, DayPhase.Night, false, false, false),
                Is.EqualTo(WildPresenceChange.Hide));
        }

        [Test]
        public void A_knocked_out_individual_stays_for_capture()
        {
            Assert.That(WildPresence.Decide(SpawnRole.Normal, DielActivity.Diurnal, DayPhase.Night, false, false, true),
                Is.EqualTo(WildPresenceChange.None));
        }

        [Test]
        public void Undefined_diel_is_rejected()
            => Assert.Throws<ArgumentOutOfRangeException>(() => WildPresence.IsActive((DielActivity)99, DayPhase.Day));
    }
}
