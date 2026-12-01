using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using NUnit.Framework;

namespace Cosmimera.WorldGen.Tests
{
    // REQ: docs/design/planet-world.md#礦物 (P3-27, Q-W64) — one gem per geode, weighted by the planet's elements.
    public sealed class MineralGemsTests
    {
        private static PlanetElements Planet(ulong seed) => PlanetElementDraw.Draw(seed, PlanetSize.Planet, new[] { Element.Fire });

        [Test]
        public void Same_seed_and_object_always_give_the_same_gem()
        {
            PlanetElements e = Planet(11);
            for (long id = 0; id < 200; id++)
            {
                Assert.That(MineralGems.ElementFor(11, id, e), Is.EqualTo(MineralGems.ElementFor(11, id, e)));
            }
        }

        [Test]
        public void Gems_come_only_from_the_planet_elements_and_every_element_appears()
        {
            PlanetElements e = Planet(23);
            var seen = new HashSet<Element>();
            for (long id = 0; id < 4000; id++)
            {
                Element gem = MineralGems.ElementFor(23, id, e);
                Assert.That(e.Elements, Does.Contain(gem));
                seen.Add(gem);
            }

            Assert.That(seen.Count, Is.EqualTo(e.Elements.Count), "every share >= 1 % shows up over 4000 geodes");
        }

        [Test]
        public void A_bigger_share_gives_more_geodes()
        {
            PlanetElements e = Planet(37);
            int top = 0, bottom = 0;
            for (int i = 1; i < e.Shares.Count; i++)
            {
                if (e.Percents[i] > e.Percents[top]) top = i;
                if (e.Percents[i] < e.Percents[bottom]) bottom = i;
            }

            Assume.That(e.Percents[top], Is.GreaterThan(e.Percents[bottom] * 2), "needs uneven shares");
            int topCount = 0, bottomCount = 0;
            for (long id = 0; id < 4000; id++)
            {
                Element gem = MineralGems.ElementFor(37, id, e);
                if (gem == e.Elements[top]) topCount++;
                if (gem == e.Elements[bottom]) bottomCount++;
            }

            Assert.That(topCount, Is.GreaterThan(bottomCount));
        }

        [Test]
        public void Planet_elements_are_required()
        {
            Assert.Throws<ContractException>(() => MineralGems.ElementFor(1, 1, null));
        }
    }
}
