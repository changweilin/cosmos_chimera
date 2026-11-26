using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.WorldGen;
using NUnit.Framework;
using UnityEngine;

namespace Cosmimera.Bootstrap.Tests
{
    // REQ: docs/design/npc-world-races.md — the peoples of other cultures' tales, the sci-fi peoples and the robots.
    public sealed class NpcWorldRacesTests
    {
        private static readonly NpcRace[] WorldRaces =
        {
            NpcRace.Simian, NpcRace.Tengu, NpcRace.Oxhead, NpcRace.Horseface, NpcRace.Shrimpfolk, NpcRace.Crabfolk,
            NpcRace.Starborn, NpcRace.Mantid, NpcRace.Android, NpcRace.Automaton,
        };

        private readonly List<Mesh> _meshes = new List<Mesh>();

        [TearDown]
        public void TearDown()
        {
            foreach (Mesh m in _meshes)
            {
                Object.DestroyImmediate(m);
            }

            _meshes.Clear();
        }

        private static NpcSpec Spec(NpcRace race, ArchEra era = ArchEra.Agrarian, NpcSex sex = NpcSex.Male, ulong seed = 11) =>
            new NpcSpec(race, NpcRole.None, sex, 0.4f, 0.8f, 0f, 0f, ArchRegion.Verdant, era, ArchRegion.Crystal, ArchEra.Steampunk, 0f, seed);

        private Mesh Build(in NpcSpec spec)
        {
            Mesh mesh = NpcMeshes.Build(spec);
            _meshes.Add(mesh);
            return mesh;
        }

        [Test]
        public void Every_world_race_has_a_head_that_varies_within_the_race()
        {
            foreach (NpcRace race in WorldRaces)
            {
                var heads = new HashSet<(int, int)>();
                for (ulong seed = 1; seed <= 12; seed++)
                {
                    Mesh mesh = Build(Spec(race, seed: seed));
                    Assert.That(mesh.vertexCount, Is.InRange(301, 29999));
                    heads.Add((mesh.vertexCount, Mathf.RoundToInt(mesh.bounds.max.y * 100f)));
                }

                Assert.That(heads.Count, Is.GreaterThanOrEqualTo(5), $"{race} heads should not come from a single mould");
            }
        }

        [Test]
        public void Signature_silhouettes_hold()
        {
            float Behind(NpcRace race) => -Build(Spec(race)).bounds.min.z;
            float Width(NpcRace race) => Build(Spec(race)).bounds.size.x;
            float human = Behind(NpcRace.Human), humanWidth = Width(NpcRace.Human);
            Assert.That(Behind(NpcRace.Simian), Is.GreaterThan(human + 0.1f), "the simian tail");
            Assert.That(Behind(NpcRace.Shrimpfolk), Is.GreaterThan(human + 0.1f), "the shrimp tail fan");
            Assert.That(Behind(NpcRace.Tengu), Is.GreaterThan(human + 0.1f), "the tengu's folded wings");
            Assert.That(Width(NpcRace.Crabfolk), Is.GreaterThan(humanWidth), "the crab's carapace and pincers");
            Assert.That(NpcMeshes.HeightM(Spec(NpcRace.Oxhead)), Is.GreaterThan(NpcMeshes.HeightM(Spec(NpcRace.Human))));
            Assert.That(NpcMeshes.HeightM(Spec(NpcRace.Shrimpfolk)), Is.LessThan(NpcMeshes.HeightM(Spec(NpcRace.Human))));
        }

        [Test]
        public void Machines_neither_carry_nor_give_blood()
        {
            for (ulong seed = 1; seed <= 3000; seed++)
            {
                Assert.That(NpcMeshes.HeritageFor(NpcRace.Android, ArchRegion.Verdant, ArchEra.Future, seed).BloodLines, Is.Zero);
                Assert.That(NpcMeshes.HeritageFor(NpcRace.Automaton, ArchRegion.Verdant, ArchEra.Future, seed).BloodLines, Is.Zero);
                NpcHeritage h = NpcMeshes.HeritageFor(NpcRace.Human, ArchRegion.Verdant, ArchEra.Future, seed);
                for (int i = 0; i < h.BloodLines; i++)
                {
                    Assert.That(h.BloodRace(i), Is.Not.EqualTo(NpcRace.Android).And.Not.EqualTo(NpcRace.Automaton));
                }
            }
        }

        // The automaton UMA body slot is BuildBody and its shells ride as BuildParts: together they must be the whole
        // procedural resident, each triangle in exactly one.
        [TestCase(NpcRace.Automaton, 3ul)]
        [TestCase(NpcRace.Automaton, 17ul)]
        [TestCase(NpcRace.Human, 5ul)]
        public void Body_and_parts_partition_the_resident(NpcRace race, ulong seed)
        {
            NpcSpec spec = Spec(race, ArchEra.Industrial, seed: seed);
            Mesh whole = NpcMeshes.Build(spec);
            Mesh body = NpcMeshes.BuildBody(spec, out _);
            Mesh parts = NpcMeshes.BuildParts(spec, out _);
            _meshes.Add(whole);
            _meshes.Add(body);
            _meshes.Add(parts);
            Assert.That(body.triangles.Length, Is.GreaterThan(0), "body");
            Assert.That(parts.triangles.Length, Is.GreaterThan(0), "parts");
            Assert.That(body.triangles.Length + parts.triangles.Length, Is.EqualTo(whole.triangles.Length));
        }

        [Test]
        public void An_automaton_chassis_follows_the_era_and_every_chassis_occurs()
        {
            var seen = new HashSet<int>();
            int steamBrass = 0;
            const int N = 600;
            for (ulong seed = 1; seed <= N; seed++)
            {
                int c = NpcMeshes.ChassisOf(Spec(NpcRace.Automaton, ArchEra.Agrarian, seed: seed));
                Assert.That(c, Is.InRange(0, 3));
                Assert.That(NpcMeshes.ChassisOf(Spec(NpcRace.Automaton, ArchEra.Agrarian, seed: seed)), Is.EqualTo(c), "deterministic");
                seen.Add(c);
                steamBrass += NpcMeshes.ChassisOf(Spec(NpcRace.Automaton, ArchEra.Steampunk, seed: seed)) == 0 ? 1 : 0;
            }

            Assert.That(seen.Count, Is.EqualTo(4));
            // Favoured ×3 among four: 3/6 = 50 %, against 25 % without a favourite.
            Assert.That(steamBrass / (float)N, Is.EqualTo(0.5f).Within(0.07f));
        }

        [Test]
        public void Uma_recipes_carry_each_world_race_on_its_own_base_and_head()
        {
            for (ulong seed = 1; seed <= 20; seed++)
            {
                foreach (NpcRace race in WorldRaces)
                {
                    NpcUmaRecipe r = NpcMeshes.UmaRecipeOf(Spec(race, seed: seed, sex: (NpcSex)(seed & 1)));
                    Assert.That(r.Base, Is.EqualTo(race == NpcRace.Automaton ? NpcUmaBase.Automaton : NpcUmaBase.Humanoid), $"{race}");
                    bool headed = race != NpcRace.Starborn && race != NpcRace.Android && race != NpcRace.Automaton;
                    Assert.That(r.HeadSlot, headed ? Is.EqualTo("head_" + race.ToString().ToLowerInvariant()) : Is.Null, $"{race}");
                    if (race == NpcRace.Android)
                    {
                        Assert.That(NpcMeshes.GrowsHair(race), Is.True);
                    }
                    else
                    {
                        Assert.That(r.Hair, Is.Null, $"{race} grows no head hair");
                    }

                    Assert.That(r.Beast.Snout, Is.InRange(0f, 1f));
                }
            }
        }

        [Test]
        public void Muzzled_heads_span_their_whole_snout_key()
        {
            foreach (NpcRace race in new[] { NpcRace.Simian, NpcRace.Oxhead, NpcRace.Horseface })
            {
                float lo = 1f, hi = 0f;
                for (ulong seed = 1; seed <= 200; seed++)
                {
                    float w = NpcMeshes.UmaRecipeOf(Spec(race, seed: seed)).Beast.Snout;
                    lo = Mathf.Min(lo, w);
                    hi = Mathf.Max(hi, w);
                }

                Assert.That(lo, Is.LessThan(0.05f), $"{race}");
                Assert.That(hi, Is.GreaterThan(0.95f), $"{race}");
            }
        }
    }
}
