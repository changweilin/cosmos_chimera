using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.WorldGen;
using NUnit.Framework;
using UnityEngine;

namespace Cosmimera.Bootstrap.Tests
{
    // REQ: docs/design/everyday-objects.md#範圍 (NPC 職業道具) — residents carry 1–2 delivered objects of their trade.
    public sealed class NpcCarryTests
    {
        private static NpcSpec Spec(NpcRole role, ulong seed, ArchEra era = ArchEra.Agrarian) =>
            new NpcSpec(NpcRace.Human, role, NpcSex.Female, 0.4f, 0.9f, 0f, 0f, ArchRegion.Verdant, era,
                ArchRegion.Lava, ArchEra.Steampunk, 0.3f, seed);

        [Test]
        public void Kit_table_loads_from_resources()
        {
            Assert.That(ObjectKitTable.Shared, Is.Not.Null);
            Assert.That(ObjectKitTable.Shared.Has(ObjectFunction.Hoe, ArchEra.Future), Is.True);
        }

        [Test]
        public void Carried_objects_come_from_the_trade_and_are_delivered()
        {
            ObjectKitTable kit = ObjectKitTable.Shared;
            var carriers = new HashSet<NpcRole>();
            foreach (NpcRole role in System.Enum.GetValues(typeof(NpcRole)))
            {
                for (ulong seed = 1; seed <= 40; seed++)
                {
                    List<ObjectFunction> carried = NpcMeshes.CarriedObjects(Spec(role, seed), kit);
                    Assert.That(carried.Count, Is.InRange(0, 2));
                    Assert.That(carried, Is.Unique);
                    foreach (ObjectFunction fn in carried)
                    {
                        Assert.That(ObjectCatalog.CarriedBy(role), Does.Contain(fn), $"{role}/{fn}");
                        Assert.That(kit.Has(fn, ArchEra.Ancient), Is.True);
                    }

                    if (carried.Count > 0) carriers.Add(role);
                }
            }

            // Every trade the pilot kits cover actually shows its kit object.
            Assert.That(carriers, Is.SupersetOf(new[]
            {
                NpcRole.Farmer, NpcRole.Miner, NpcRole.Artisan, NpcRole.Laborer, NpcRole.Guard, NpcRole.Merchant,
                NpcRole.Scholar, NpcRole.Leader, NpcRole.None,
            }));
        }

        [Test]
        public void Same_resident_carries_the_same_objects()
        {
            NpcSpec spec = Spec(NpcRole.Guard, 99, ArchEra.Future);
            Assert.That(NpcMeshes.CarriedObjects(spec, ObjectKitTable.Shared), Is.EqualTo(NpcMeshes.CarriedObjects(spec, ObjectKitTable.Shared)));
            ObjectLookSpec a = NpcMeshes.CarriedLook(spec, ObjectFunction.Communicator);
            ObjectLookSpec b = NpcMeshes.CarriedLook(spec, ObjectFunction.Communicator);
            Assert.That(a.PartVariants, Is.EqualTo(b.PartVariants));
            Assert.That(a.Age, Is.EqualTo(b.Age));
        }

        [Test]
        public void No_kit_means_nothing_carried()
        {
            Assert.That(NpcMeshes.CarriedObjects(Spec(NpcRole.Farmer, 3), null), Is.Empty);
        }

        [Test]
        public void Farmer_with_kit_hoe_stays_inside_the_envelope()
        {
            // The farmer's pool grows with every kit batch, so look for a resident who drew the hoe.
            NpcSpec spec = Spec(NpcRole.Farmer, 5);
            for (ulong seed = 5; seed < 200 && !NpcMeshes.CarriedObjects(spec, ObjectKitTable.Shared).Contains(ObjectFunction.Hoe); seed++)
            {
                spec = Spec(NpcRole.Farmer, seed);
            }

            Mesh mesh = NpcMeshes.Build(spec);
            try
            {
                Assert.That(NpcMeshes.CarriedObjects(spec, ObjectKitTable.Shared), Does.Contain(ObjectFunction.Hoe));
                Assert.That(mesh.bounds.max.y, Is.LessThanOrEqualTo(NpcMeshes.HeightM(spec) + 1.4f + 1e-3f));
                Assert.That(mesh.colors.Length, Is.EqualTo(mesh.vertexCount));
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }
    }
}
