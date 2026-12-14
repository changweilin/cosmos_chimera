using System;
using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Tests
{
    // REQ: characters.md#路人-npc — residents are built in code, identically on every client, inside the envelope
    // their collider and the camera budget assume.
    public sealed class NpcMeshesTests
    {
        private static readonly ArchEra[] Eras =
        {
            ArchEra.Primal, ArchEra.Agrarian, ArchEra.Mercantile, ArchEra.Industrial, ArchEra.Steampunk, ArchEra.Future,
            ArchEra.Wasteland, ArchEra.Ancient,
        };

        private readonly List<Mesh> _meshes = new List<Mesh>();

        private static NpcSpec Spec(NpcRace race, NpcRole role, ArchEra era, ArchRegion region = ArchRegion.Verdant,
            NpcSex sex = NpcSex.Male, float age = 0.4f, float health = 0.8f, float stature = 0f, float bulk = 0f,
            float borrow = 0f, ulong seed = 11) =>
            new NpcSpec(race, role, sex, age, health, stature, bulk, region, era, (ArchRegion)(((int)region + 2) % 6),
                ArchEra.Steampunk, borrow, seed);

        private Mesh Build(in NpcSpec spec)
        {
            Mesh mesh = NpcMeshes.Build(spec);
            _meshes.Add(mesh);
            return mesh;
        }

        private Mesh BuildHouse(in ArchSpec spec)
        {
            Mesh mesh = ArchitectureMeshes.Build(spec);
            _meshes.Add(mesh);
            return mesh;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Mesh m in _meshes)
            {
                UnityEngine.Object.DestroyImmediate(m);
            }

            _meshes.Clear();
        }

        private static IEnumerable<TestCaseData> RaceByEra()
        {
            foreach (NpcRace race in Enum.GetValues(typeof(NpcRace)))
            {
                foreach (ArchEra era in Eras)
                {
                    yield return new TestCaseData(race, era).SetName($"{race}_{era}");
                }
            }
        }

        private static void AssertContracts(Mesh mesh, in NpcSpec spec)
        {
            Assert.That(mesh.subMeshCount, Is.EqualTo(NpcMeshes.SubMeshCount));
            Assert.That(mesh.vertexCount, Is.GreaterThan(300));
            Assert.That(mesh.vertexCount, Is.LessThan(45000), "a crowd of these must stay cheap");
            Assert.That(mesh.normals.Length, Is.EqualTo(mesh.vertexCount));
            Assert.That(mesh.colors.Length, Is.EqualTo(mesh.vertexCount));
            float top = NpcMeshes.HeightM(spec) + 1.4f;
            foreach (Vector3 p in mesh.vertices)
            {
                Assert.That(float.IsFinite(p.x) && float.IsFinite(p.y) && float.IsFinite(p.z), Is.True);
                Assert.That(p.y, Is.InRange(-1e-4f, top + 1e-3f));
                Assert.That(new Vector2(p.x, p.z).magnitude, Is.LessThanOrEqualTo(NpcMeshes.MaxReachM + 1e-3f));
            }

            foreach (Vector3 n in mesh.normals)
            {
                Assert.That(n.magnitude, Is.EqualTo(1f).Within(1e-2f));
            }
        }

        [TestCase(NpcRace.Human)]
        [TestCase(NpcRace.Dwarf)]
        [TestCase(NpcRace.Goblin)]
        public void Both_boot_soles_have_a_flat_contact_patch(NpcRace race)
        {
            NpcSpec spec = Spec(race, NpcRole.Farmer, ArchEra.Mercantile);
            Vector3[] vertices = Build(spec).vertices;
            foreach (int side in new[] { -1, 1 })
            {
                float heel = float.MaxValue, toe = float.MinValue;
                foreach (Vector3 p in vertices)
                {
                    if (p.y > 1e-5f || p.x * side <= 0f) continue;
                    heel = math.min(heel, p.z);
                    toe = math.max(toe, p.z);
                }

                Assert.That(toe - heel, Is.GreaterThan(0.06f * NpcMeshes.HeightM(spec)));
            }
        }

        [TestCase(NpcRace.Human, 0.4f, 0.95f)]
        [TestCase(NpcRace.Merfolk, 0.1f, 0.7f)]
        [TestCase(NpcRace.Dragonkin, 0.9f, 0.2f)]
        public void Stride_plants_one_sole_and_returns_to_rest(NpcRace race, float age, float health)
        {
            var root = new GameObject("Stride");
            try
            {
                NpcSpec spec = Spec(race, NpcRole.Guard, ArchEra.Future, age: age, health: health);
                Mesh mesh = NpcMeshes.Build(spec, root.transform, out ResidentStride gait);
                _meshes.Add(mesh);
                Transform left = gait.Bones[5], right = gait.Bones[6];
                Vector3 restL = left.position, restR = right.position;
                bool lifts = false;
                for (int i = 0; i < 24; i++)
                {
                    gait.Advance(0.04f, true);
                    float riseL = left.position.y - restL.y, riseR = right.position.y - restR.y;
                    Assert.That(math.min(riseL, riseR), Is.EqualTo(0f).Within(0.04f));
                    Assert.That(Quaternion.Angle(left.rotation, Quaternion.identity), Is.LessThan(0.1f));
                    lifts |= math.max(riseL, riseR) > 0.001f;
                }

                Assert.That(lifts, Is.True);
                for (int i = 0; i < 5; i++) gait.Advance(0f, true);
                Assert.That(Vector3.Distance(left.position, restL), Is.LessThan(1e-5f));
                Assert.That(Vector3.Distance(right.position, restR), Is.LessThan(1e-5f));
                Assert.That(root.transform.position, Is.EqualTo(Vector3.zero));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [TestCase(NpcRace.Human, 0.55f, 30)]
        [TestCase(NpcRace.Goblin, 1.25f, 60)]
        [TestCase(NpcRace.Zombie, 2.8f, 120)]
        public void Walking_keeps_support_foot_stationary_and_settles_both_feet(NpcRace race, float speed, int fps)
        {
            var root = new GameObject("FootPlant");
            try
            {
                var spec = Spec(race, NpcRole.Guard, ArchEra.Future, age: 0.35f, health: 0.9f);
                _meshes.Add(NpcMeshes.Build(spec, root.transform, out ResidentStride gait));
                Transform left = gait.Bones[5], right = gait.Bones[6];
                Vector3 restL = left.position, restR = right.position;
                float step = speed / fps;
                int planted = 0;
                float peakToe = 0f;
                for (int i = 0; i < fps * 4; i++)
                {
                    Vector3 prevL = left.position, prevR = right.position;
                    root.transform.position += Vector3.forward * step;
                    gait.Tick(step, 1f / fps, true);
                    if (i < fps) continue;

                    float riseL = left.position.y - restL.y, riseR = right.position.y - restR.y;
                    float rise = math.min(riseL, riseR);
                    Transform supportToe = gait.Bones[riseL < riseR ? 20 : 21];
                    Assert.That(Quaternion.Angle(supportToe.rotation, Quaternion.identity), Is.LessThan(0.1f));
                    peakToe = math.max(peakToe, Quaternion.Angle(gait.Bones[20].localRotation, Quaternion.identity));
                    Assert.That(rise, Is.EqualTo(0f).Within(0.0002f));
                    if (math.min(Vector3.Distance(prevL, left.position), Vector3.Distance(prevR, right.position)) < 0.0003f)
                        planted++;
                }

                Assert.That(peakToe, Is.GreaterThan(1f));
                Assert.That(planted, Is.GreaterThan(0.85f * fps * 3));
                for (int i = 0; i < fps; i++) gait.Tick(0f, 1f / fps, true);
                Assert.That(Vector3.Distance(left.position - root.transform.position, restL), Is.LessThan(0.0002f));
                Assert.That(Vector3.Distance(right.position - root.transform.position, restR), Is.LessThan(0.0002f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void Skeleton_has_upper_body_bones_with_valid_normalized_weights_for_every_role()
        {
            NpcRole[] roles =
            {
                NpcRole.Farmer, NpcRole.Artisan, NpcRole.Guard, NpcRole.Scholar,
                NpcRole.Laborer, NpcRole.Performer, NpcRole.Cleric, NpcRole.Merchant,
            };
            NpcRace[] races =
            {
                NpcRace.Human, NpcRace.Skeleton, NpcRace.Crabfolk, NpcRace.Automaton, NpcRace.Dragonkin,
            };

            for (int r = 0; r < roles.Length; r++)
            {
                NpcRace race = races[r % races.Length];
                var root = new GameObject($"Rig_{roles[r]}");
                try
                {
                    NpcSpec spec = Spec(race, roles[r], ArchEra.Future, age: 0.45f, health: 0.9f);
                    Mesh mesh = NpcMeshes.Build(spec, root.transform, out ResidentStride gait);
                    _meshes.Add(mesh);

                    Assert.That(gait.Bones.Length, Is.EqualTo(ResidentStride.BoneCount));
                    BoneWeight[] weights = mesh.boneWeights;
                    Assert.That(weights.Length, Is.EqualTo(mesh.vertexCount));

                    float[] boneTotals = new float[ResidentStride.BoneCount];
                    for (int i = 0; i < weights.Length; i++)
                    {
                        BoneWeight bw = weights[i];
                        Assert.That(bw.boneIndex0, Is.InRange(0, ResidentStride.BoneCount - 1));
                        Assert.That(bw.boneIndex1, Is.InRange(0, ResidentStride.BoneCount - 1));
                        Assert.That(bw.boneIndex2, Is.InRange(0, ResidentStride.BoneCount - 1));
                        Assert.That(bw.boneIndex3, Is.InRange(0, ResidentStride.BoneCount - 1));
                        Assert.That(bw.weight0, Is.GreaterThanOrEqualTo(0f));
                        Assert.That(bw.weight1, Is.GreaterThanOrEqualTo(0f));
                        Assert.That(bw.weight2, Is.GreaterThanOrEqualTo(0f));
                        Assert.That(bw.weight3, Is.GreaterThanOrEqualTo(0f));
                        Assert.That(bw.weight0, Is.GreaterThanOrEqualTo(bw.weight1));
                        Assert.That(bw.weight1, Is.GreaterThanOrEqualTo(bw.weight2));
                        Assert.That(bw.weight2, Is.GreaterThanOrEqualTo(bw.weight3));
                        float sum = bw.weight0 + bw.weight1 + bw.weight2 + bw.weight3;
                        Assert.That(sum, Is.EqualTo(1f).Within(1e-4f));

                        boneTotals[bw.boneIndex0] += bw.weight0;
                        boneTotals[bw.boneIndex1] += bw.weight1;
                        boneTotals[bw.boneIndex2] += bw.weight2;
                        boneTotals[bw.boneIndex3] += bw.weight3;
                    }

                    Assert.That(boneTotals[7], Is.GreaterThan(0f), $"Spine unweighted for {roles[r]}");
                    Assert.That(boneTotals[8], Is.GreaterThan(0f), $"Head unweighted for {roles[r]}");
                    Assert.That(boneTotals[9] + boneTotals[10], Is.GreaterThan(0f), $"Left arm unweighted for {roles[r]}");
                    Assert.That(boneTotals[11] + boneTotals[12], Is.GreaterThan(0f), $"Right arm unweighted for {roles[r]}");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(root);
                }
            }
        }

        [Test]
        public void Walk_and_idle_articulate_upper_body_and_differ_by_profession()
        {
            static (float spineAngle, float headAngle, float shoulderLAngle, float shoulderRAngle, float elbowRAngle)
                SampleUpperMotion(NpcRole role, float distancePerTick, int ticks, float age = 0.35f, float health = 0.9f)
            {
                var root = new GameObject($"Motion_{role}");
                try
                {
                    NpcSpec spec = Spec(NpcRace.Human, role, ArchEra.Future, age: age, health: health);
                    Mesh mesh = NpcMeshes.Build(spec, root.transform, out ResidentStride gait);
                    Transform ankleL = gait.Bones[5], ankleR = gait.Bones[6];
                    Vector3 restL = ankleL.position, restR = ankleR.position;

                    float maxSpine = 0f, maxHead = 0f, maxShoL = 0f, maxShoR = 0f, maxElbR = 0f;
                    for (int i = 0; i < ticks; i++)
                    {
                        gait.Tick(distancePerTick, 1f / 60f, true);
                        float riseL = ankleL.position.y - restL.y;
                        float riseR = ankleR.position.y - restR.y;
                        if (distancePerTick > 0f)
                        {
                            Assert.That(math.min(riseL, riseR), Is.EqualTo(0f).Within(0.04f));
                        }
                        else if (i > 12)
                        {
                            Assert.That(Vector3.Distance(ankleL.position, restL), Is.LessThan(0.01f));
                            Assert.That(Vector3.Distance(ankleR.position, restR), Is.LessThan(0.01f));
                        }

                        maxSpine = math.max(maxSpine, Quaternion.Angle(Quaternion.identity, gait.Bones[7].localRotation));
                        maxHead = math.max(maxHead, Quaternion.Angle(Quaternion.identity, gait.Bones[8].localRotation));
                        maxShoL = math.max(maxShoL, Quaternion.Angle(Quaternion.identity, gait.Bones[9].localRotation));
                        maxShoR = math.max(maxShoR, Quaternion.Angle(Quaternion.identity, gait.Bones[11].localRotation));
                        maxElbR = math.max(maxElbR, Quaternion.Angle(Quaternion.identity, gait.Bones[12].localRotation));
                    }

                    UnityEngine.Object.DestroyImmediate(mesh);
                    return (maxSpine, maxHead, maxShoL, maxShoR, maxElbR);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(root);
                }
            }

            // Walking articulates spine, head, and shoulders smoothly while planting one foot.
            var guardWalk = SampleUpperMotion(NpcRole.Guard, 0.045f, 45);
            Assert.That(guardWalk.spineAngle, Is.GreaterThan(0.5f));
            Assert.That(guardWalk.headAngle, Is.GreaterThan(0.3f));
            Assert.That(guardWalk.shoulderLAngle, Is.GreaterThan(1.0f));
            Assert.That(guardWalk.shoulderRAngle, Is.GreaterThan(1.0f));

            // Idle work animations are distinct per profession and keep feet planted.
            var artisanIdle = SampleUpperMotion(NpcRole.Artisan, 0f, 120);
            var guardIdle = SampleUpperMotion(NpcRole.Guard, 0f, 120);
            var scholarIdle = SampleUpperMotion(NpcRole.Scholar, 0f, 120);
            var performerIdle = SampleUpperMotion(NpcRole.Performer, 0f, 120);
            var laborerIdle = SampleUpperMotion(NpcRole.Laborer, 0f, 120);

            Assert.That(artisanIdle.elbowRAngle, Is.GreaterThan(guardIdle.elbowRAngle + 2.0f));
            Assert.That(scholarIdle.headAngle, Is.GreaterThan(guardIdle.headAngle));
            Assert.That(performerIdle.spineAngle, Is.GreaterThan(guardIdle.spineAngle + 0.5f));
            Assert.That(laborerIdle.shoulderRAngle, Is.LessThan(artisanIdle.shoulderRAngle));

            // Cane-bearing elder restrains left arm motion compared to a healthy peer of the same role.
            var scholarWalk = SampleUpperMotion(NpcRole.Scholar, 0.045f, 45);
            var elderWalk = SampleUpperMotion(NpcRole.Scholar, 0.03f, 45, age: 0.92f, health: 0.5f);
            Assert.That(elderWalk.shoulderLAngle, Is.LessThan(scholarWalk.shoulderLAngle * 0.5f));
        }

        [TestCaseSource(nameof(RaceByEra))]
        public void Every_race_in_every_era_keeps_the_mesh_contracts(NpcRace race, ArchEra era)
        {
            foreach (ArchRegion region in new[] { ArchRegion.Verdant, ArchRegion.Ice, ArchRegion.Twilight })
            {
                NpcSpec spec = Spec(race, (NpcRole)(((int)race + (int)era) % PopulacePlanner.RoleCount), era, region,
                    (NpcSex)((int)era & 1), seed: (ulong)((int)race * 17 + (int)era));
                AssertContracts(Build(spec), spec);
            }
        }

        [Test]
        public void The_outline_hull_repeats_the_body_and_leaves_the_rest_alone()
        {
            Mesh mesh = Build(Spec(NpcRace.Human, NpcRole.Guard, ArchEra.Agrarian));
            int[] body = mesh.GetTriangles(NpcMeshes.BodySubMesh);
            int[] glow = mesh.GetTriangles(NpcMeshes.GlowSubMesh);
            int vertices = mesh.vertexCount;

            NpcMeshes.AddOutlineHull(mesh);

            Assert.That(mesh.subMeshCount, Is.EqualTo(NpcMeshes.OutlineSubMesh + 1));
            Assert.That(mesh.vertexCount, Is.EqualTo(vertices));
            Assert.That(mesh.GetTriangles(NpcMeshes.BodySubMesh), Is.EqualTo(body));
            Assert.That(mesh.GetTriangles(NpcMeshes.GlowSubMesh), Is.EqualTo(glow));
            Assert.That(mesh.GetTriangles(NpcMeshes.OutlineSubMesh), Is.EqualTo(body));
            Assert.Throws<ContractException>(() => NpcMeshes.AddOutlineHull(mesh), "a second hull");
            Assert.Throws<ContractException>(() => NpcMeshes.AddOutlineHull(null));
        }

        [Test]
        public void The_outline_hull_material_draws_only_the_hull()
        {
            Shader toon = Shader.Find("Cosmimera/ToonOutlined");
            Assert.That(toon, Is.Not.Null);
            Assert.That(NpcMeshes.OutlineWidthM, Is.InRange(0.001f, 0.01f));
            Assert.That(NpcMeshes.OutlinePerMetre, Is.InRange(0.0001f, 0.001f));

            Material m = PlanetLook.OutlineHullMaterial(toon, NpcMeshes.OutlineColor, NpcMeshes.OutlineWidthM,
                NpcMeshes.OutlineDepthBiasM, NpcMeshes.OutlinePerMetre);
            Material vc = PlanetLook.OutlineHullMaterial(toon, NpcMeshes.OutlineColor, NpcMeshes.OutlineWidthM,
                NpcMeshes.OutlineDepthBiasM, NpcMeshes.OutlinePerMetre, fromVertexColor: true);
            Material npc = PlanetLook.NpcMaterial(toon, Color.white);
            Material body = PlanetLook.NpcBodyMaterial(toon);
            try
            {
                Assert.That(m.GetShaderPassEnabled("UniversalForward"), Is.False);
                Assert.That(m.GetShaderPassEnabled("ShadowCaster"), Is.False);
                Assert.That(m.GetShaderPassEnabled("SRPDefaultUnlit"), Is.True);
                Assert.That(m.GetFloat("_OutlineWidth"), Is.EqualTo(NpcMeshes.OutlineWidthM));
                Assert.That(m.GetFloat("_OutlineDepthBias"), Is.EqualTo(NpcMeshes.OutlineDepthBiasM));
                Assert.That(m.GetFloat("_OutlinePerMetre"), Is.EqualTo(NpcMeshes.OutlinePerMetre));
                Assert.That(m.GetFloat("_OutlineFromBase"), Is.Zero);

                Assert.That(vc.GetShaderPassEnabled("UniversalForward"), Is.False);
                Assert.That(vc.GetShaderPassEnabled("ShadowCaster"), Is.False);
                Assert.That(vc.GetShaderPassEnabled("SRPDefaultUnlit"), Is.True);
                Assert.That(vc.GetFloat("_VertexColor"), Is.EqualTo(1f));
                Assert.That(vc.GetFloat("_OutlineFromBase"), Is.EqualTo(1f));

                Assert.That(npc.GetFloat("_VertexColor"), Is.EqualTo(1f));
                Assert.That(npc.GetFloat("_OutlineWidth"), Is.EqualTo(NpcMeshes.OutlineWidthM));
                Assert.That(npc.GetFloat("_OutlineDepthBias"), Is.EqualTo(NpcMeshes.OutlineDepthBiasM));
                Assert.That(npc.GetFloat("_OutlinePerMetre"), Is.EqualTo(NpcMeshes.OutlinePerMetre));
                Assert.That(npc.GetFloat("_OutlineFromBase"), Is.EqualTo(1f));

                Assert.That(body.GetShaderPassEnabled("UniversalForward"), Is.True);
                Assert.That(body.GetShaderPassEnabled("ShadowCaster"), Is.True);
                Assert.That(body.GetShaderPassEnabled("SRPDefaultUnlit"), Is.False);
                Assert.That(body.GetFloat("_VertexColor"), Is.EqualTo(1f));
                Assert.That(body.GetFloat("_OutlineWidth"), Is.Zero);

                Assert.Throws<ContractException>(() => PlanetLook.OutlineHullMaterial(toon, Color.black, 0.02f, 0f, -1f));
                Assert.Throws<ContractException>(() => PlanetLook.OutlineHullMaterial(toon, Color.black, 0f, 0f));
                Shader scenery = Shader.Find("Cosmimera/ToonScenery");
                Assert.Throws<ContractException>(() => PlanetLook.OutlineHullMaterial(scenery, Color.black, 0.02f, 0f));
                Assert.Throws<ContractException>(() => PlanetLook.NpcMaterial(null, Color.white));
                Assert.Throws<ContractException>(() => PlanetLook.NpcBodyMaterial(scenery));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(m);
                UnityEngine.Object.DestroyImmediate(vc);
                UnityEngine.Object.DestroyImmediate(npc);
                UnityEngine.Object.DestroyImmediate(body);
            }
        }

        [Test]
        public void Every_role_region_and_extreme_keeps_the_mesh_contracts()
        {
            foreach (NpcRole role in Enum.GetValues(typeof(NpcRole)))
            {
                foreach (ArchRegion region in Enum.GetValues(typeof(ArchRegion)))
                {
                    NpcSpec spec = Spec(NpcRace.Human, role, Eras[((int)role + (int)region) % 7], region, (NpcSex)((int)role & 1),
                        borrow: 0.6f, seed: (ulong)((int)role * 7 + (int)region));
                    AssertContracts(Build(spec), spec);
                }
            }

            foreach (NpcRace race in new[] { NpcRace.Dragonkin, NpcRace.Goblin, NpcRace.Angel, NpcRace.Skeleton })
            {
                // Tallest and widest, smallest child, oldest and sickest: the corners of the bounded draws.
                NpcSpec giant = Spec(race, NpcRole.Guard, ArchEra.Future, stature: 3.46f, bulk: 3.46f, borrow: 1f);
                NpcSpec child = Spec(race, NpcRole.None, ArchEra.Primal, age: 0.04f, stature: -3.46f, bulk: -3.46f);
                NpcSpec frail = Spec(race, NpcRole.Cleric, ArchEra.Wasteland, age: 0.98f, health: 0.05f);
                AssertContracts(Build(giant), giant);
                AssertContracts(Build(child), child);
                AssertContracts(Build(frail), frail);
            }
        }

        // Skeleton, crabfolk and automaton draw region trappings of their own instead of the regional garment; each
        // region's set (seven in ten draw one) must stay inside the envelope, smallest child to tallest giant.
        [Test]
        public void Region_trappings_of_bone_shell_and_machine_races_keep_the_mesh_contracts()
        {
            foreach (NpcRace race in new[] { NpcRace.Skeleton, NpcRace.Crabfolk, NpcRace.Automaton })
            {
                foreach (ArchRegion region in Enum.GetValues(typeof(ArchRegion)))
                {
                    for (ulong seed = 0; seed < 6; seed++)
                    {
                        float corner = seed == 0 ? 3.46f : seed == 1 ? -3.46f : 0f;
                        NpcSpec spec = Spec(race, NpcRole.None, Eras[(int)(seed + (ulong)region) % Eras.Length], region, (NpcSex)(seed & 1),
                            stature: corner, bulk: corner, seed: 700 + seed * 31 + (ulong)region);
                        AssertContracts(Build(spec), spec);
                    }
                }
            }
        }

        [Test]
        public void The_same_spec_builds_the_same_mesh_and_a_new_seed_a_different_one()
        {
            NpcSpec spec = Spec(NpcRace.Elf, NpcRole.Scholar, ArchEra.Mercantile, borrow: 0.5f);
            Mesh a = Build(spec), b = Build(spec);
            Assert.That(b.vertices, Is.EqualTo(a.vertices));
            Assert.That(b.colors, Is.EqualTo(a.colors));
            Mesh c = Build(Spec(NpcRace.Elf, NpcRole.Scholar, ArchEra.Mercantile, borrow: 0.5f, seed: 12));
            Assert.That(c.vertices, Is.Not.EqualTo(a.vertices));
        }

        [Test]
        public void Races_differ_in_height_and_silhouette()
        {
            float Height(NpcRace race) => NpcMeshes.HeightM(Spec(race, NpcRole.None, ArchEra.Agrarian));
            Assert.That(Height(NpcRace.Dwarf), Is.LessThan(Height(NpcRace.Human)));
            Assert.That(Height(NpcRace.Goblin), Is.LessThan(Height(NpcRace.Dwarf)));
            Assert.That(Height(NpcRace.Dragonkin), Is.GreaterThan(Height(NpcRace.Human)));

            // Wings and tails reach behind the body: the mesh bounds are how a silhouette is told apart from afar.
            float Behind(NpcRace race) => -Build(Spec(race, NpcRole.None, ArchEra.Agrarian)).bounds.min.z;
            Assert.That(Behind(NpcRace.Lizardfolk), Is.GreaterThan(Behind(NpcRace.Human) + 0.3f));
            Assert.That(Behind(NpcRace.Angel), Is.GreaterThan(Behind(NpcRace.Human) + 0.15f));
            float Width(NpcRace race) => Build(Spec(race, NpcRole.None, ArchEra.Agrarian)).bounds.size.x;
            Assert.That(Width(NpcRace.Demon), Is.GreaterThan(Width(NpcRace.Human) + 0.3f));
        }

        [Test]
        public void Heads_vary_within_a_race_while_its_silhouette_holds()
        {
            NpcRace[] featured =
            {
                NpcRace.Elf, NpcRace.Dwarf, NpcRace.Goblin, NpcRace.Orc, NpcRace.Avian, NpcRace.Merfolk, NpcRace.Lizardfolk,
                NpcRace.Dragonkin, NpcRace.Zombie, NpcRace.Skeleton, NpcRace.Werewolf, NpcRace.Demon,
            };
            float humanBehind = -Build(Spec(NpcRace.Human, NpcRole.None, ArchEra.Agrarian)).bounds.min.z;
            float humanWidth = Build(Spec(NpcRace.Human, NpcRole.None, ArchEra.Agrarian)).bounds.size.x;
            foreach (NpcRace race in featured)
            {
                var heads = new HashSet<(int, int)>();
                for (ulong seed = 1; seed <= 12; seed++)
                {
                    NpcSpec spec = Spec(race, NpcRole.None, ArchEra.Agrarian, seed: seed);
                    Mesh mesh = Build(spec);
                    AssertContracts(mesh, spec);
                    // Top of the head region, to the centimetre: horns, crests, ears and hair all change it.
                    heads.Add((mesh.vertexCount, Mathf.RoundToInt(mesh.bounds.max.y * 100f)));
                    if (race == NpcRace.Lizardfolk)
                    {
                        Assert.That(-mesh.bounds.min.z, Is.GreaterThan(humanBehind + 0.3f), "every lizardfolk keeps its tail");
                    }

                    if (race == NpcRace.Demon)
                    {
                        Assert.That(mesh.bounds.size.x, Is.GreaterThan(humanWidth + 0.3f), "every demon keeps its wings");
                    }
                }

                Assert.That(heads.Count, Is.GreaterThanOrEqualTo(5), $"{race} heads should not come from a single mould");
            }
        }

        [Test]
        public void Faces_and_builds_spread_around_the_race_mean_at_equal_height_and_weight()
        {
            // Same race, sex, age, height and weight: only the person's seed differs, so every difference below comes from
            // the per-person normal draws of face shape and muscle/fat split.
            var faces = new HashSet<int>();
            var depths = new List<float>();
            for (ulong seed = 1; seed <= 16; seed++)
            {
                NpcSpec spec = Spec(NpcRace.Human, NpcRole.None, ArchEra.Agrarian, seed: seed);
                Mesh mesh = Build(spec);
                AssertContracts(mesh, spec);
                float neck = NpcMeshes.HeightM(spec) * 0.82f;
                Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
                foreach (Vector3 v in mesh.vertices)
                {
                    if (v.y > neck && v.z > 0f)
                    {
                        lo = Vector3.Min(lo, v);
                        hi = Vector3.Max(hi, v);
                    }
                }

                // Front half of the head to the millimetre: chin, nose, cheeks and brows all move it.
                faces.Add(Mathf.RoundToInt((hi.z - lo.z) * 1000f) * 1000 + Mathf.RoundToInt((neck - lo.y) * 1000f));
                depths.Add(mesh.bounds.size.z);
            }

            Assert.That(faces.Count, Is.GreaterThanOrEqualTo(12), "faces of one people should not repeat");
            depths.Sort();
            Assert.That(depths[depths.Count - 1] - depths[0], Is.GreaterThan(0.02f), "equal weight still splits into different builds");
        }

        [Test]
        public void Age_health_and_build_show_in_the_figure()
        {
            NpcSpec adult = Spec(NpcRace.Human, NpcRole.None, ArchEra.Agrarian);
            Assert.That(NpcMeshes.HeightM(Spec(NpcRace.Human, NpcRole.None, ArchEra.Agrarian, age: 0.06f)),
                Is.LessThan(NpcMeshes.HeightM(adult) * 0.75f));
            Assert.That(NpcMeshes.HeightM(Spec(NpcRace.Human, NpcRole.None, ArchEra.Agrarian, age: 0.95f)),
                Is.LessThan(NpcMeshes.HeightM(adult)));
            Assert.That(NpcMeshes.HeightM(Spec(NpcRace.Human, NpcRole.None, ArchEra.Agrarian, stature: 2f)),
                Is.GreaterThan(NpcMeshes.HeightM(adult)));

            // Ill health stoops: the crown comes down though the legs keep their length.
            Mesh hale = Build(adult), ill = Build(Spec(NpcRace.Human, NpcRole.None, ArchEra.Agrarian, health: 0.1f));
            Assert.That(ill.bounds.max.y, Is.LessThan(hale.bounds.max.y));
            Mesh stout = Build(Spec(NpcRace.Human, NpcRole.None, ArchEra.Future, bulk: 3f));
            Mesh slight = Build(Spec(NpcRace.Human, NpcRole.None, ArchEra.Future, bulk: -3f));
            Assert.That(stout.bounds.size.x, Is.GreaterThan(slight.bounds.size.x));
        }

        [Test]
        public void Glowing_parts_appear_where_the_look_calls_for_them()
        {
            Assert.That(Build(Spec(NpcRace.Angel, NpcRole.None, ArchEra.Agrarian)).GetTriangles(NpcMeshes.GlowSubMesh).Length,
                Is.GreaterThan(0), "halo");
            Assert.That(Build(Spec(NpcRace.Human, NpcRole.Miner, ArchEra.Agrarian)).GetTriangles(NpcMeshes.GlowSubMesh).Length,
                Is.GreaterThan(0), "helmet lamp");
            Assert.That(Build(Spec(NpcRace.Human, NpcRole.None, ArchEra.Future)).GetTriangles(NpcMeshes.GlowSubMesh).Length,
                Is.Zero, "future clothes do not glow");
        }

        [Test]
        public void A_residents_spec_follows_its_settlements_mix()
        {
            ArchMix pure = ArchMix.Pure(ArchRegion.Ice, ArchEra.Agrarian);
            ArchMix mixed = new ArchMix(ArchRegion.Lava, ArchEra.Industrial, 0.4f, 0.4f, 0.1f)
                .WithTertiary(ArchRegion.Storm, ArchEra.Future, 0.3f);
            int third = 0, total = 0;
            float shareSum = 0f;
            foreach (RunResident r in SampleResidents())
            {
                NpcSpec plain = NpcMeshes.SpecFor(r, ArchRegion.Ice, ArchEra.Agrarian, pure);
                Assert.That(plain.BorrowShare, Is.Zero);
                Assert.That((plain.Race, plain.Role, plain.Sex, plain.Seed), Is.EqualTo((r.Race, r.Role, r.Sex, r.Seed)));
                Assert.That(plain.Age01, Is.EqualTo(r.AgePermille / 1000f));
                NpcSpec spec = NpcMeshes.SpecFor(r, ArchRegion.Ice, ArchEra.Agrarian, mixed);
                Assert.That(spec.BorrowShare, Is.InRange(0f, 1f));
                bool isThird = spec.BorrowRegion == ArchRegion.Storm;
                Assert.That(spec.BorrowEra, Is.EqualTo(isThird ? ArchEra.Future : ArchEra.Industrial));
                Assert.That(isThird || spec.BorrowRegion == ArchRegion.Lava, Is.True);
                third += isThird ? 1 : 0;
                total++;
                shareSum += spec.BorrowShare;
            }

            Assert.That(total, Is.GreaterThan(100));
            Assert.That(third, Is.InRange(total * 15 / 100, total * 45 / 100), "about the tertiary share borrows from the third style");
            Assert.That(shareSum / total, Is.EqualTo(0.4f).Within(0.08f), "shares centre on the settlement's weight");
        }

        [Test]
        public void A_settlement_shares_one_culture_and_another_settlement_has_its_own()
        {
            ArchMix mixed = new ArchMix(ArchRegion.Lava, ArchEra.Industrial, 0.4f, 0.4f, 0.1f);
            var byHome = new Dictionary<int, ulong>();
            foreach (RunResident r in SampleResidents())
            {
                ulong culture = NpcMeshes.SpecFor(r, ArchRegion.Ice, ArchEra.Agrarian, mixed).CultureSeed;
                Assert.That(culture, Is.Not.Zero);
                if (byHome.TryGetValue(r.Settlement, out ulong seen))
                {
                    Assert.That(culture, Is.EqualTo(seen), "neighbours share their town's culture");
                }
                else
                {
                    byHome[r.Settlement] = culture;
                }
            }

            Assert.That(new HashSet<ulong>(byHome.Values).Count, Is.EqualTo(byHome.Count), "no two towns share a culture");
        }

        [Test]
        public void A_culture_changes_the_crowd_but_keeps_the_mesh_contracts()
        {
            // One person, many towns: the same seed must still dress differently under different cultures.
            var colours = new HashSet<Color32>();
            var sizes = new HashSet<int>();
            for (ulong culture = 1; culture <= 24; culture++)
            {
                NpcSpec baseSpec = Spec(NpcRace.Human, NpcRole.None, ArchEra.Agrarian);
                var spec = new NpcSpec(baseSpec.Race, baseSpec.Role, baseSpec.Sex, baseSpec.Age01, baseSpec.Health01, baseSpec.StatureZ,
                    baseSpec.BulkZ, baseSpec.Region, baseSpec.Era, baseSpec.BorrowRegion, baseSpec.BorrowEra, baseSpec.BorrowShare,
                    baseSpec.Seed, 0.5f, culture);
                Mesh mesh = Build(spec);
                AssertContracts(mesh, spec);
                Color mean = Color.clear;
                foreach (Color c in mesh.colors)
                {
                    mean += c / mesh.vertexCount;
                }

                colours.Add(mean);
                sizes.Add(mesh.vertexCount);
            }

            Assert.That(colours.Count, Is.GreaterThan(8), "dye shifts reach the cloth");
            Assert.That(sizes.Count, Is.GreaterThan(1), "favoured cuts and hairstyles change the silhouette");
        }

        [Test]
        public void Builds_vary_in_proportion_not_only_in_size()
        {
            // Same height: a heavy and a lean frame of one stature differ in width far more than ±1 σ of girth alone would.
            NpcSpec lean = Spec(NpcRace.Human, NpcRole.Scholar, ArchEra.Agrarian, bulk: -1.5f);
            NpcSpec heavy = Spec(NpcRace.Human, NpcRole.Scholar, ArchEra.Agrarian, bulk: 1.5f);
            Assert.That(NpcMeshes.HeightM(heavy), Is.EqualTo(NpcMeshes.HeightM(lean)));
            Assert.That(Build(heavy).bounds.size.z, Is.GreaterThan(Build(lean).bounds.size.z * 1.05f));
        }

        private static NpcSpec WithHeritage(in NpcSpec s, NpcHeritage heritage, ulong seed) =>
            new NpcSpec(s.Race, s.Role, s.Sex, s.Age01, s.Health01, s.StatureZ, s.BulkZ, s.Region, s.Era, s.BorrowRegion, s.BorrowEra,
                s.BorrowShare, seed, s.Textile01, s.CultureSeed, heritage);

        [Test]
        public void Heritage_grows_rarer_with_every_added_line_and_keeps_its_invariants()
        {
            const int N = 6000;
            var blood = new int[NpcHeritage.MaxLines + 1];
            var culture = new int[NpcHeritage.MaxLines + 1];
            for (ulong seed = 0; seed < N; seed++)
            {
                NpcHeritage h = NpcMeshes.HeritageFor(NpcRace.Human, ArchRegion.Verdant, ArchEra.Agrarian, seed);
                blood[h.BloodLines]++;
                culture[h.CultureLines]++;
                Assert.That(h.BloodShareTotal, Is.LessThanOrEqualTo(NpcHeritage.MaxBloodShare + 1e-5f));
                Assert.That(h.CultureShareTotal, Is.LessThanOrEqualTo(NpcHeritage.MaxCultureShare + 1e-5f));
                var races = new HashSet<NpcRace>();
                for (int i = 0; i < h.BloodLines; i++)
                {
                    Assert.That(h.BloodShare(i), Is.GreaterThanOrEqualTo(1f / 16f - 1e-5f));
                    Assert.That(i == 0 || h.BloodShare(i) <= h.BloodShare(i - 1), Is.True, "strongest line first");
                    Assert.That(h.BloodRace(i), Is.Not.EqualTo(NpcRace.Human).And.Not.EqualTo(NpcRace.Zombie).And.Not.EqualTo(NpcRace.Skeleton)
                        .And.Not.EqualTo(NpcRace.Android).And.Not.EqualTo(NpcRace.Automaton), "machines give no blood");
                    Assert.That(races.Add(h.BloodRace(i)), Is.True, "each blood line once");
                }

                for (int i = 0; i < h.CultureLines; i++)
                {
                    Assert.That(h.CultureEra(i), Is.Not.EqualTo(ArchEra.Ancient));
                    Assert.That((h.CultureRegion(i), h.CultureEra(i)), Is.Not.EqualTo((ArchRegion.Verdant, ArchEra.Agrarian)));
                }

                Assert.That(NpcMeshes.HeritageFor(NpcRace.Skeleton, ArchRegion.Verdant, ArchEra.Agrarian, seed).BloodLines, Is.Zero,
                    "the undead carry no blood");
            }

            Assert.That((N - blood[0]) / (float)N, Is.EqualTo(NpcMeshes.MixedBloodOdds).Within(0.02f));
            Assert.That((N - culture[0]) / (float)N, Is.EqualTo(NpcMeshes.FamilyCultureOdds).Within(0.02f));
            for (int k = 1; k < NpcHeritage.MaxLines; k++)
            {
                Assert.That(blood[k + 1], Is.LessThan(blood[k]), $"{k + 1} blood lines rarer than {k}");
                Assert.That(culture[k + 1], Is.LessThan(culture[k]), $"{k + 1} family cultures rarer than {k}");
            }

            Assert.That(blood[NpcHeritage.MaxLines] + culture[NpcHeritage.MaxLines], Is.GreaterThan(0), "the rarest mixes still occur");
            Assert.That(NpcMeshes.HeritageFor(NpcRace.Elf, ArchRegion.Ice, ArchEra.Future, 7),
                Is.EqualTo(NpcMeshes.HeritageFor(NpcRace.Elf, ArchRegion.Ice, ArchEra.Future, 7)), "reproducible");
        }

        [Test, Timeout(900000)]
        public void Mixed_blood_blends_the_frame_and_keeps_the_mesh_contracts_for_every_pair()
        {
            NpcSpec human = Spec(NpcRace.Human, NpcRole.None, ArchEra.Agrarian);
            NpcSpec halfDwarf = WithHeritage(human, NpcHeritage.Pure.WithBlood(NpcRace.Dwarf, 0.5f), human.Seed);
            NpcSpec halfElf = WithHeritage(human, NpcHeritage.Pure.WithBlood(NpcRace.Elf, 0.5f), human.Seed);
            float pure = NpcMeshes.HeightM(human);
            Assert.That(NpcMeshes.HeightM(halfDwarf), Is.InRange(NpcMeshes.HeightM(Spec(NpcRace.Dwarf, NpcRole.None, ArchEra.Agrarian)), pure));
            Assert.That(NpcMeshes.HeightM(halfElf), Is.GreaterThan(pure));
            Assert.That(Build(halfElf).bounds, Is.Not.EqualTo(Build(human).bounds), "the elf line shows");

            foreach (NpcRace own in Enum.GetValues(typeof(NpcRace)))
            {
                if (own == NpcRace.Zombie || own == NpcRace.Skeleton)
                {
                    continue;
                }

                foreach (NpcRace other in Enum.GetValues(typeof(NpcRace)))
                {
                    if (other == own || other == NpcRace.Zombie || other == NpcRace.Skeleton)
                    {
                        continue;
                    }

                    NpcSpec spec = WithHeritage(Spec(own, NpcRole.None, ArchEra.Mercantile, sex: (NpcSex)((int)other & 1)),
                        NpcHeritage.Pure.WithBlood(other, 0.5f), (ulong)((int)own * 31 + (int)other));
                    AssertContracts(Build(spec), spec);
                }
            }

            NpcSpec three = WithHeritage(human, NpcHeritage.Pure.WithBlood(NpcRace.Orc, 0.25f).WithBlood(NpcRace.Avian, 0.15f)
                .WithBlood(NpcRace.Angel, 0.1f).WithCulture(ArchRegion.Lava, ArchEra.Future, 0.3f), 99);
            AssertContracts(Build(three), three);
        }

        [Test]
        public void A_family_culture_dresses_some_garments_in_its_own_era()
        {
            // Read the garment eras, not the glow submesh: future clothes no longer glow (user, 2026-11-27), and what
            // still glows (a crystal brow gem, a visor hat, a carried toy) is not the garment.
            int family = 0;
            const int Count = 40;
            for (ulong seed = 1; seed <= Count; seed++)
            {
                NpcSpec plain = Spec(NpcRace.Human, NpcRole.None, ArchEra.Primal, seed: seed);
                var (upper, lower, head) = NpcMeshes.GarmentErasOf(plain);
                Assert.That(upper != ArchEra.Future && lower != ArchEra.Future && head != ArchEra.Future, Is.True,
                    $"seed {seed}: a primal village makes no future garment on its own");

                // Upper, lower and head each take the family era with p = share: at 0.3 about two thirds show one.
                NpcSpec withFamily = WithHeritage(plain, NpcHeritage.Pure.WithCulture(ArchRegion.Crystal, ArchEra.Future, 0.3f), seed);
                (upper, lower, head) = NpcMeshes.GarmentErasOf(withFamily);
                family += upper == ArchEra.Future || lower == ArchEra.Future || head == ArchEra.Future ? 1 : 0;
            }

            Assert.That(family, Is.InRange(Count / 5, Count - 1), "some garments, not the whole wardrobe");
        }

        [Test]
        public void All_six_face_shapes_occur_and_lean_with_sex_fat_and_race()
        {
            int Count(NpcRace race, NpcSex sex, float bulk, NpcMeshes.FaceShape shape)
            {
                int n = 0;
                for (ulong seed = 0; seed < 400; seed++)
                {
                    n += NpcMeshes.ShapeOf(Spec(race, NpcRole.None, ArchEra.Agrarian, sex: sex, bulk: bulk, seed: seed)) == shape ? 1 : 0;
                }

                return n;
            }

            foreach (NpcMeshes.FaceShape shape in Enum.GetValues(typeof(NpcMeshes.FaceShape)))
            {
                Assert.That(Count(NpcRace.Human, NpcSex.Female, 0f, shape) + Count(NpcRace.Human, NpcSex.Male, 0f, shape), Is.GreaterThan(10),
                    $"{shape} faces occur");
            }

            Assert.That(Count(NpcRace.Human, NpcSex.Male, 0f, NpcMeshes.FaceShape.Oval),
                Is.GreaterThan(Count(NpcRace.Human, NpcSex.Male, 0f, NpcMeshes.FaceShape.Triangle)));
            Assert.That(Count(NpcRace.Human, NpcSex.Male, 0f, NpcMeshes.FaceShape.Square),
                Is.GreaterThan(Count(NpcRace.Human, NpcSex.Female, 0f, NpcMeshes.FaceShape.Square)));
            Assert.That(Count(NpcRace.Human, NpcSex.Male, 3f, NpcMeshes.FaceShape.Round),
                Is.GreaterThan(Count(NpcRace.Human, NpcSex.Male, -3f, NpcMeshes.FaceShape.Round)));
            Assert.That(Count(NpcRace.Orc, NpcSex.Male, 0f, NpcMeshes.FaceShape.Square),
                Is.GreaterThan(Count(NpcRace.Elf, NpcSex.Male, 0f, NpcMeshes.FaceShape.Square)));
        }

        [Test]
        public void Face_shapes_are_the_heads_own_outline()
        {
            // Mean half widths (temple, cheekbone, jaw, chin) and chin-to-crown height per shape over many people: each
            // shape must hold its defining proportion on average while individuals still vary around it.
            var sum = new Dictionary<NpcMeshes.FaceShape, (int n, float temple, float cheek, float jaw, float chin, float height)>();
            for (ulong seed = 0; seed < 1500; seed++)
            {
                var head = NpcMeshes.HeadOf(Spec(NpcRace.Human, NpcRole.None, ArchEra.Agrarian, sex: (NpcSex)(seed & 1), seed: seed));
                Assert.That(head.temple > 0f && head.cheek > 0f && head.jaw > 0f && head.chin > 0f, Is.True);
                sum.TryGetValue(head.shape, out var s);
                sum[head.shape] = (s.n + 1, s.temple + head.temple, s.cheek + head.cheek, s.jaw + head.jaw, s.chin + head.chin, s.height + head.height);
            }

            (float temple, float cheek, float jaw, float chin, float height) Mean(NpcMeshes.FaceShape shape)
            {
                var s = sum[shape];
                return (s.temple / s.n, s.cheek / s.n, s.jaw / s.n, s.chin / s.n, s.height / s.n);
            }

            var oval = Mean(NpcMeshes.FaceShape.Oval);
            var round = Mean(NpcMeshes.FaceShape.Round);
            var longFace = Mean(NpcMeshes.FaceShape.Long);
            var square = Mean(NpcMeshes.FaceShape.Square);
            var triangle = Mean(NpcMeshes.FaceShape.Triangle);
            var heart = Mean(NpcMeshes.FaceShape.InvertedTriangle);
            Assert.That(longFace.height, Is.GreaterThan(oval.height * 1.08f), "long: taller face");
            Assert.That(round.height, Is.LessThan(oval.height * 0.95f), "round: shorter face");
            Assert.That(round.jaw / round.height, Is.GreaterThan(longFace.jaw / longFace.height * 1.2f), "round: wide for its length");
            Assert.That(square.jaw / square.cheek, Is.GreaterThan(oval.jaw / oval.cheek * 1.12f), "square: the jaw keeps the cheek's width");
            Assert.That(square.chin, Is.GreaterThan(oval.chin * 1.25f), "square: broad chin");
            Assert.That(triangle.jaw, Is.GreaterThan(triangle.temple), "triangle: jaw wider than the brow");
            Assert.That(heart.temple, Is.GreaterThan(heart.jaw * 1.3f), "inverted triangle: brow far wider than the jaw");
            Assert.That(heart.chin, Is.LessThan(oval.chin * 0.75f), "inverted triangle: pointed chin");
        }

        // Fixed height bands also pick up pale hat brims and miss the eyes of stockier builds.
        private static bool InEyeSocket(Vector3 vertex, (float3 centre, float radius) socket)
        {
            float3 offset = new float3(math.abs(vertex.x), vertex.y, vertex.z) - socket.centre;
            return math.abs(offset.x) <= 0.22f * socket.radius && math.abs(offset.y) <= 0.16f * socket.radius &&
                   math.abs(offset.z) <= 0.18f * socket.radius;
        }

        [Test]
        public void Eyes_sit_in_the_face_instead_of_standing_out_of_it()
        {
            // Whites and iris are told apart by hue ratio: facet shading scales a vertex colour, never its ratios.
            static Color ShadedRgb(int rgb, float y, float standH, float ellipScale = 0.93f)
            {
                float invH = 1f / math.max(0.5f, standH);
                float t = math.saturate(y * invH);
                float val = math.lerp(0.90f, 1.06f, t);
                float coolMix = (1f - t) * (1f - t) * 0.13f;
                float warmMix = t * t * 0.09f;
                float r0 = (((rgb >> 16) & 0xFF) / 255f) * ellipScale;
                float g0 = (((rgb >> 8) & 0xFF) / 255f) * ellipScale;
                float b0 = ((rgb & 0xFF) / 255f) * ellipScale;
                return new Color(
                    math.saturate(math.lerp(math.lerp(r0 * val, 0.14f, coolMix), 1.00f, warmMix)),
                    math.saturate(math.lerp(math.lerp(g0 * val, 0.17f, coolMix), 0.96f, warmMix)),
                    math.saturate(math.lerp(math.lerp(b0 * val, 0.28f, coolMix), 0.86f, warmMix)), 1f);
            }

            static bool Like(Color c, int rgb, float y, float standH)
            {
                Color s = ShadedRgb(rgb, y, standH);
                return c.r > 1e-3f && math.abs(c.g / c.r - s.g / s.r) < 0.015f && math.abs(c.b / c.r - s.b / s.r) < 0.015f;
            }

            int[] iris = { 0x2A1A12, 0x3E2616, 0x5A4022, 0x3A5A7A, 0x3E6A44, 0x5A6066 };
            for (ulong seed = 1; seed <= 8; seed++)
            {
                NpcSpec spec = Spec(NpcRace.Human, NpcRole.None, ArchEra.Agrarian, seed: seed);
                Mesh mesh = Build(spec);
                var socket = NpcMeshes.EyeSocketOf(spec);
                float h = NpcMeshes.HeightM(spec), whiteLo = float.MaxValue, whiteHi = float.MinValue, irisHi = float.MinValue;
                Vector3[] v = mesh.vertices;
                Color[] c = mesh.colors;
                for (int i = 0; i < v.Length; i++)
                {
                    if (!InEyeSocket(v[i], socket))
                    {
                        continue;
                    }

                    if (Like(c[i], 0xF8F4EC, v[i].y, h))
                    {
                        whiteLo = math.min(whiteLo, v[i].z);
                        whiteHi = math.max(whiteHi, v[i].z);
                    }
                    else if (Array.Exists(iris, t => Like(c[i], t, v[i].y, h)))
                    {
                        irisHi = math.max(irisHi, v[i].z);
                    }
                }

                Assert.That(whiteHi, Is.GreaterThan(whiteLo), "whites found");
                Assert.That(irisHi, Is.GreaterThan(float.MinValue), "iris found");
                Assert.That(irisHi - whiteHi, Is.InRange(-0.003f, 0.010f), $"the iris is painted on the eye, not a bead in front of it (seed={seed}, whiteHi={whiteHi:F4}, irisHi={irisHi:F4})");
                Assert.That(whiteHi - whiteLo, Is.LessThan(0.014f * h), "whites are shallow lenses, not marbles");
            }
        }

        [Test]
        public void Plain_faces_include_layered_eye_pupils_and_catchlights_without_glow()
        {
            static bool MatchRgb(Color c, int rgb, float y, float standH, float tol = 0.05f)
            {
                float invH = 1f / math.max(0.5f, standH);
                float t = math.saturate(y * invH);
                float val = math.lerp(0.90f, 1.06f, t);
                float coolMix = (1f - t) * (1f - t) * 0.13f;
                float warmMix = t * t * 0.09f;
                float r0 = (((rgb >> 16) & 0xFF) / 255f) * 0.93f;
                float g0 = (((rgb >> 8) & 0xFF) / 255f) * 0.93f;
                float b0 = ((rgb & 0xFF) / 255f) * 0.93f;
                float r = math.saturate(math.lerp(math.lerp(r0 * val, 0.14f, coolMix), 1.00f, warmMix));
                float g = math.saturate(math.lerp(math.lerp(g0 * val, 0.17f, coolMix), 0.96f, warmMix));
                float b = math.saturate(math.lerp(math.lerp(b0 * val, 0.28f, coolMix), 0.86f, warmMix));
                return math.abs(c.r - r) < tol && math.abs(c.g - g) < tol && math.abs(c.b - b) < tol;
            }

            NpcSpec futureHuman = Spec(NpcRace.Human, NpcRole.None, ArchEra.Future);
            Assert.That(Build(futureHuman).GetTriangles(NpcMeshes.GlowSubMesh).Length, Is.Zero);
            foreach (NpcSpec spec in new[]
            {
                futureHuman,
                Spec(NpcRace.Human, NpcRole.None, ArchEra.Agrarian, sex: NpcSex.Female, seed: 21),
                Spec(NpcRace.Elf, NpcRole.None, ArchEra.Agrarian, sex: NpcSex.Female, seed: 21),
                Spec(NpcRace.Dwarf, NpcRole.None, ArchEra.Agrarian, sex: NpcSex.Female, seed: 21),
                Spec(NpcRace.Angel, NpcRole.None, ArchEra.Agrarian, sex: NpcSex.Female, seed: 21),
            })
            {
                Mesh mesh = Build(spec);
                AssertContracts(mesh, spec);
                if (spec.Race == NpcRace.Human && spec.Seed == 11)
                {
                    Assert.That(mesh.GetTriangles(NpcMeshes.GlowSubMesh).Length, Is.Zero);
                }

                float h = NpcMeshes.HeightM(spec);
                Vector3[] verts = mesh.vertices;
                Color[] cols = mesh.colors;
                float whiteHi = float.MinValue, pupilHi = float.MinValue, catchHi = float.MinValue;
                var socket = NpcMeshes.EyeSocketOf(spec);
                for (int i = 0; i < verts.Length; i++)
                {
                    if (!InEyeSocket(verts[i], socket))
                    {
                        continue;
                    }

                    if (MatchRgb(cols[i], 0xF8F4EC, verts[i].y, h, 0.005f) && cols[i].r >= cols[i].b) whiteHi = math.max(whiteHi, verts[i].z);
                    if (MatchRgb(cols[i], 0x161218, verts[i].y, h, 0.03f)) pupilHi = math.max(pupilHi, verts[i].z);
                    if (MatchRgb(cols[i], 0xFFFFFF, verts[i].y, h, 0.085f) && math.abs(cols[i].r - cols[i].b) < 0.018f) catchHi = math.max(catchHi, verts[i].z);
                }

                Assert.That(pupilHi, Is.GreaterThan(float.MinValue), $"{spec.Race} eye pupil missing");
                Assert.That(catchHi, Is.GreaterThan(float.MinValue), $"{spec.Race} eye catchlight missing");
                Assert.That(math.abs(pupilHi - whiteHi), Is.LessThan(0.01f), $"{spec.Race} pupil floats (whiteHi={whiteHi:F4}, pupilHi={pupilHi:F4})");
                Assert.That(math.abs(catchHi - whiteHi), Is.LessThan(0.01f), $"{spec.Race} catchlight floats (whiteHi={whiteHi:F4}, catchHi={catchHi:F4})");
            }
        }

        [Test]
        public void Weight_and_fat_reshape_the_limbs_not_only_the_waist()
        {
            // Two people of one height: the heavier one's upper arms and thighs widen the figure more than its joints do.
            NpcSpec lean = Spec(NpcRace.Human, NpcRole.Scholar, ArchEra.Primal, sex: NpcSex.Female, bulk: -2.5f, seed: 5);
            NpcSpec heavy = Spec(NpcRace.Human, NpcRole.Scholar, ArchEra.Primal, sex: NpcSex.Female, bulk: 2.5f, seed: 5);
            Mesh a = Build(lean), b = Build(heavy);
            AssertContracts(a, lean);
            AssertContracts(b, heavy);
            Assert.That(b.bounds.size.x, Is.GreaterThan(a.bounds.size.x * 1.08f));
            Assert.That(b.bounds.size.z, Is.GreaterThan(a.bounds.size.z * 1.05f));
        }

        [Test]
        public void Heritage_contract_violations_throw()
        {
            Assert.Throws<ContractException>(() => NpcHeritage.Pure.WithBlood(NpcRace.Elf, 0.6f));
            Assert.Throws<ContractException>(() => NpcHeritage.Pure.WithBlood(NpcRace.Elf, 0.2f).WithBlood(NpcRace.Elf, 0.1f));
            Assert.Throws<ContractException>(() => NpcHeritage.Pure.WithBlood(NpcRace.Elf, 0f));
            Assert.Throws<ContractException>(() => NpcHeritage.Pure.WithCulture(ArchRegion.Ice, ArchEra.Future, 0.7f));
            Assert.Throws<ContractException>(() => NpcHeritage.Pure.WithBlood(NpcRace.Elf, 0.1f).WithBlood(NpcRace.Orc, 0.1f)
                .WithBlood(NpcRace.Dwarf, 0.1f).WithBlood(NpcRace.Angel, 0.1f));
            Assert.Throws<ContractException>(() => NpcHeritage.Pure.BloodRace(0));
            NpcSpec human = Spec(NpcRace.Human, NpcRole.None, ArchEra.Agrarian);
            Assert.Throws<ContractException>(() => WithHeritage(human, NpcHeritage.Pure.WithBlood(NpcRace.Human, 0.2f), 1));
            Assert.Throws<ContractException>(() => NpcMeshes.HeritageFor((NpcRace)99, ArchRegion.Ice, ArchEra.Future, 1));
        }

        // Residents can only be made by the planner; the shipped database gives it a real planet type and wild pool.
        private static List<RunResident> SampleResidents()
        {
            var db = UnityEditor.AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            Assert.That(db, Is.Not.Null);
            var wild = new List<CreatureDef>();
            PlanetTypeDef type = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c && !c.LineId.StartsWith("starter_"))
                {
                    wild.Add(c);
                }
                else if (d is PlanetTypeDef t && (type == null || t.Id == "verdant_planet"))
                {
                    type = t;
                }
            }

            var vocab = new RunPlanVocabulary(new[] { "ruins", "forest" }, new[] { "affix_pack" }, new[] { "chain_a" });
            var all = new List<RunResident>();
            var planet = new PlanetConfig(640f, float3.zero);
            for (ulong seed = 0; seed < 6; seed++)
            {
                RunPlan plan = RunPlanner.Generate(planet, seed, type, CreatureStage.Adult, wild, vocab, null);
                RunLayout layout = SettlementPlanner.Generate(planet, plan, null);
                all.AddRange(PopulacePlanner.Generate(planet, plan, layout, default, null).Residents);
            }

            return all;
        }

        [Test]
        public void Eras_temper_age_and_health()
        {
            Assert.That(NpcMeshes.TemperFor(ArchEra.Wasteland).HealthShiftPermille,
                Is.LessThan(NpcMeshes.TemperFor(ArchEra.Future).HealthShiftPermille));
            Assert.That(NpcMeshes.TemperFor(ArchEra.Agrarian).AgeShiftPermille, Is.Zero);
            Assert.That(NpcMeshes.TemperFor(ArchEra.Ancient).HealthShiftPermille, Is.Zero);
            for (int i = 0; i < WorldEras.Count; i++)
            {
                var era = (WorldEra)i;
                PopulaceTemper look = NpcMeshes.TemperFor(ArchitectureMeshes.EraLook(era)), t = NpcMeshes.TemperFor(era);
                Assert.That((t.AgeShiftPermille, t.HealthShiftPermille, t.TechTier, t.Era),
                    Is.EqualTo((look.AgeShiftPermille, look.HealthShiftPermille, look.TechTier, (WorldEra?)era)), era.ToString());
            }
        }

        [Test]
        public void Contract_violations_throw()
        {
            Assert.Throws<ContractException>(() => Spec((NpcRace)99, NpcRole.None, ArchEra.Agrarian));
            Assert.Throws<ContractException>(() => Spec(NpcRace.Human, (NpcRole)99, ArchEra.Agrarian));
            Assert.Throws<ContractException>(() => Spec(NpcRace.Human, NpcRole.None, (ArchEra)42));
            Assert.Throws<ContractException>(() => Spec(NpcRace.Human, NpcRole.None, ArchEra.Agrarian, age: 1.1f));
            Assert.Throws<ContractException>(() => Spec(NpcRace.Human, NpcRole.None, ArchEra.Agrarian, health: -0.1f));
            Assert.Throws<ContractException>(() => Spec(NpcRace.Human, NpcRole.None, ArchEra.Agrarian, stature: 4f));
            Assert.Throws<ContractException>(() => Spec(NpcRace.Human, NpcRole.None, ArchEra.Agrarian, borrow: 1.5f));
            ArchMix pure = ArchMix.Pure(ArchRegion.Ice, ArchEra.Agrarian);
            Assert.Throws<ContractException>(() => pure.WithTertiary(ArchRegion.Lava, ArchEra.Future, 0.6f));
            Assert.Throws<ContractException>(() => pure.WithTertiary((ArchRegion)99, ArchEra.Future, 0.2f));
        }

        [Test]
        public void A_settlements_third_style_is_new_to_it_and_changes_only_some_buildings()
        {
            for (ulong seed = 0; seed < 40; seed++)
            {
                ArchPlanetStyle planet = ArchitectureMeshes.PlanetStyleFor("storm_planet", seed);
                ArchMix mix = ArchitectureMeshes.MixFor(planet, SettlementKind.City, "coast", seed, (int)(seed % 5));
                Assert.That(mix.TertiaryShare, Is.InRange(0.18f, 0.43f));
                Assert.That(mix.TertiaryRegion, Is.Not.EqualTo(planet.Region));
                Assert.That(mix.TertiaryRegion, Is.Not.EqualTo(mix.SecondaryRegion));
                Assert.That(mix.TertiaryEra, Is.Not.EqualTo(planet.Era));
                Assert.That(mix.TertiaryEra, Is.Not.EqualTo(mix.SecondaryEra));
                Assert.That(mix.TertiaryEra, Is.Not.EqualTo(ArchEra.Ancient));
            }

            var two = new ArchMix(ArchRegion.Lava, ArchEra.Industrial, 0.6f, 0.3f, 0.05f);
            ArchMix three = two.WithTertiary(ArchRegion.Twilight, ArchEra.Future, 0.5f);
            Assert.That((three.SecondaryRegion, three.SecondaryEra, three.Weight, three.AgeMean),
                Is.EqualTo((two.SecondaryRegion, two.SecondaryEra, two.Weight, two.AgeMean)));
            Assert.That(two.TertiaryShare, Is.Zero);
            int changed = 0;
            const int Count = 40;
            for (ulong seed = 0; seed < Count; seed++)
            {
                Mesh a = BuildHouse(new ArchSpec(BuildingKind.House, ArchRegion.Verdant, ArchEra.Agrarian, 8f, 7f, 2, 0.2f, seed, two));
                Mesh b = BuildHouse(new ArchSpec(BuildingKind.House, ArchRegion.Verdant, ArchEra.Agrarian, 8f, 7f, 2, 0.2f, seed, three));
                changed += a.vertexCount != b.vertexCount || a.bounds != b.bounds ? 1 : 0;
            }

            Assert.That(changed, Is.InRange(Count / 5, Count * 4 / 5), "about half the street borrows from the third style");
        }

        [Test]
        public void SpecForTrainer_builds_deterministic_valid_meshes_across_all_professions()
        {
            var (p, pl, ly, pool) = MakeTrainerPlanet(987);
            RunTrainers trainers = TrainerPlanner.Generate(p, pl, ly, pool, _ => "forest", null, 12, 24);
            Assert.That(trainers.Trainers.Count, Is.GreaterThan(0));
            foreach (RunTrainer t in trainers.Trainers)
            {
                NpcSpec a = NpcMeshes.SpecForTrainer(t, ArchRegion.Verdant, ArchEra.Agrarian, 987);
                NpcSpec b = NpcMeshes.SpecForTrainer(t, ArchRegion.Verdant, ArchEra.Agrarian, 987);
                Assert.That((a.Race, a.Role, a.Sex, a.Seed), Is.EqualTo((b.Race, b.Role, b.Sex, b.Seed)));
                Assert.That(a.Role, Is.EqualTo(t.PropRole));
                Mesh mesh = NpcMeshes.Build(a);
                try
                {
                    Assert.That(mesh.vertexCount, Is.GreaterThan(0));
                    Assert.That(NpcMeshes.HeightM(a), Is.GreaterThan(0.5f));
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(mesh);
                }
            }

            Assert.Throws<ContractException>(() =>
                NpcMeshes.SpecForTrainer(null, ArchRegion.Verdant, ArchEra.Agrarian, 1));
        }

        [Test]
        public void ResidentStride_supports_crouch_talk_combat_jump_roll_and_action_poses()
        {
            var root = new GameObject("StrideActions");
            try
            {
                NpcSpec spec = Spec(NpcRace.Human, NpcRole.Guard, ArchEra.Future, age: 0.35f, health: 0.95f);
                Mesh mesh = NpcMeshes.Build(spec, root.transform, out ResidentStride stride);
                _meshes.Add(mesh);

                for (int i = 0; i < 30; i++) stride.Tick(0f, 1f / 60f, true);
                float idleBodyY = stride.Bones[0].localPosition.y;

                stride.SetPoseMode(NpcPoseMode.Crouch);
                for (int i = 0; i < 30; i++) stride.Tick(0f, 1f / 60f, true);
                Assert.That(stride.Bones[0].localPosition.y, Is.LessThan(idleBodyY - 0.05f), "Crouch lowers hip");
                Assert.That(Quaternion.Angle(Quaternion.identity, stride.Bones[2].localRotation), Is.GreaterThan(20f),
                    "Crouch bends knees");

                stride.SetPoseMode(NpcPoseMode.Talk);
                stride.TriggerAction(NpcAction.TalkGesture, 0.8f);
                float talkArmDelta = 0f;
                for (int i = 0; i < 20; i++)
                {
                    stride.Tick(0f, 1f / 60f, true);
                    talkArmDelta = math.max(talkArmDelta, Quaternion.Angle(Quaternion.identity, stride.Bones[11].localRotation));
                }
                Assert.That(talkArmDelta, Is.GreaterThan(8f), "TalkGesture articulates arms");

                stride.SetPoseMode(NpcPoseMode.Combat);
                stride.TriggerAction(NpcAction.Attack, 0.6f);
                float attackArmDelta = 0f;
                for (int i = 0; i < 18; i++)
                {
                    stride.Tick(0f, 1f / 60f, true);
                    attackArmDelta = math.max(attackArmDelta, Quaternion.Angle(Quaternion.identity, stride.Bones[11].localRotation));
                }
                Assert.That(attackArmDelta, Is.GreaterThan(25f), "Attack thrusts right arm");

                stride.TriggerAction(NpcAction.Block, 0.6f);
                for (int i = 0; i < 15; i++) stride.Tick(0f, 1f / 60f, true);
                Assert.That(Quaternion.Angle(Quaternion.identity, stride.Bones[10].localRotation), Is.GreaterThan(25f),
                    "Block bends guard elbows");

                stride.TriggerAction(NpcAction.HitReact, 0.4f);
                for (int i = 0; i < 12; i++) stride.Tick(0f, 1f / 60f, true);
                Assert.That(Quaternion.Angle(Quaternion.identity, stride.Bones[7].localRotation), Is.GreaterThan(5f),
                    "HitReact recoils spine");

                stride.TriggerAction(NpcAction.Jump, 0.65f);
                float peakY = float.MinValue;
                for (int i = 0; i < 40; i++)
                {
                    stride.Tick(0f, 1f / 60f, true);
                    peakY = math.max(peakY, stride.Bones[0].localPosition.y);
                }
                Assert.That(peakY, Is.GreaterThan(idleBodyY + 0.1f), "Jump lifts body above ground");

                stride.TriggerAction(NpcAction.Roll, 0.55f);
                float maxRollAngle = 0f;
                for (int i = 0; i < 25; i++)
                {
                    stride.Tick(0f, 1f / 60f, true);
                    maxRollAngle = math.max(maxRollAngle, Quaternion.Angle(Quaternion.identity, stride.Bones[0].localRotation));
                }
                Assert.That(maxRollAngle, Is.GreaterThan(45f), "Roll tumbles Body skeleton");

                stride.TriggerAction(NpcAction.Victory, 0.8f);
                for (int i = 0; i < 20; i++) stride.Tick(0f, 1f / 60f, true);
                Assert.That(Quaternion.Angle(Quaternion.identity, stride.Bones[9].localRotation), Is.GreaterThan(20f),
                    "Victory raises arms");

                stride.SetPoseMode(NpcPoseMode.Defeated);
                stride.TriggerAction(NpcAction.Defeat, 0.8f);
                for (int i = 0; i < 30; i++) stride.Tick(0f, 1f / 60f, true);
                Assert.That(Quaternion.Angle(Quaternion.identity, stride.Bones[7].localRotation), Is.GreaterThan(10f),
                    "Defeat slumps spine");

                stride.SetPoseMode(NpcPoseMode.Idle);
                for (int i = 0; i < 60; i++) stride.Tick(0f, 1f / 60f, true);
                Assert.That(Quaternion.Angle(Quaternion.identity, stride.Bones[0].localRotation), Is.LessThan(0.01f),
                    "Idle clears Body roll rotation");
                for (int b = 0; b < ResidentStride.BoneCount; b++)
                {
                    Vector3 p = stride.Bones[b].localPosition;
                    Assert.That(float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsNaN(p.z), Is.False);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static (PlanetConfig planet, RunPlan plan, RunLayout layout, List<CreatureDef> pool) MakeTrainerPlanet(ulong seed)
        {
            var db = UnityEditor.AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            Assert.That(db, Is.Not.Null);
            var pool = new List<CreatureDef>();
            PlanetTypeDef type = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c && !c.LineId.StartsWith("starter_"))
                {
                    pool.Add(c);
                }
                else if (d is PlanetTypeDef t && (type == null || t.Id == "verdant_planet"))
                {
                    type = t;
                }
            }

            Assert.That(pool.Count, Is.GreaterThan(0));
            Assert.That(type, Is.Not.Null);
            var planet = new PlanetConfig(640f, float3.zero);
            var vocab = new RunPlanVocabulary(
                new[] { "forest", "grassland", "river_valley", "plateau" },
                new[] { "affix_a", "affix_b", "affix_c", "affix_d" },
                new[] { "chain_a" });
            RunPlan plan = RunPlanner.Generate(planet, seed, type, CreatureStage.Adult, pool, vocab, null);
            RunLayout layout = SettlementPlanner.Generate(planet, plan, null);
            return (planet, plan, layout, pool);
        }
    }
}
