using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using NUnit.Framework;
using Unity.Mathematics;

namespace Cosmimera.WorldGen.Tests
{
    // REQ: docs/design/planet-world.md#作物田 (P3-21, Q-W68/Q-W69).
    public sealed class CropFieldsTests
    {
        private const float Radius = 640f;

        private static RunCropField Field(CropKind kind)
        {
            float3 up = math.normalize(new float3(0.2f, 1f, 0.1f));
            float3 facing = math.normalize(math.cross(up, new float3(1f, 0f, 0f)));
            return new RunCropField(-1, kind, up, facing, CropFields.SizeOf(CropFields.FormOf(kind)));
        }

        [Test]
        public void Forms_follow_the_design_table()
        {
            foreach (CropKind k in new[] { CropKind.Rice, CropKind.Wheat, CropKind.SugarCane, CropKind.Maize, CropKind.Tobacco, CropKind.Tea })
                Assert.That(CropFields.FormOf(k), Is.EqualTo(CropForm.Grassland), k.ToString());
            foreach (CropKind k in new[] { CropKind.Cacao, CropKind.Coffee, CropKind.Camphor, CropKind.Grape, CropKind.Apple, CropKind.Olive })
                Assert.That(CropFields.FormOf(k), Is.EqualTo(CropForm.Orchard), k.ToString());
            Assert.Throws<ContractException>(() => CropFields.FormOf((CropKind)12));
            for (int k = 0; k < CropFields.KindCount; k++) Assert.That(CropFields.HeightM((CropKind)k), Is.GreaterThan(0f));
        }

        [Test]
        public void Plants_fill_the_field_on_the_grid_and_stay_inside_it()
        {
            foreach (CropKind kind in new[] { CropKind.Wheat, CropKind.Apple })
            {
                RunCropField f = Field(kind);
                var plants = new List<float3>();
                CropFields.Plants(f, Radius, plants);
                int side = CropFields.PlantsPerSide(f);
                Assert.That(side, Is.EqualTo(kind == CropKind.Wheat ? 5 : 4));
                Assert.That(plants.Count, Is.EqualTo(side * side));
                foreach (float3 p in plants)
                {
                    Assert.That(math.length(p), Is.EqualTo(1f).Within(1e-5f));
                    Assert.That(CropFields.Contains(f, p, Radius, 0f), Is.True);
                }

                Assert.That(math.distance(plants[0], plants[1]) * Radius, Is.EqualTo(CropFields.PlantSpacingM).Within(0.01f));
            }

            Assert.Throws<ContractException>(() => CropFields.Plants(Field(CropKind.Rice), Radius, null));
            Assert.Throws<ContractException>(() => CropFields.Plants(Field(CropKind.Rice), 0f, new List<float3>()));
        }

        [Test]
        public void Contains_is_the_square_footprint_grown_by_the_margin()
        {
            RunCropField f = Field(CropKind.Rice);
            float3 across = math.normalize(math.cross(f.Direction, f.Facing));
            float3 Edge(float m) => math.normalize(f.Direction + across * (m / Radius));
            Assert.That(CropFields.Contains(f, Edge(9.9f), Radius, 0f), Is.True);
            Assert.That(CropFields.Contains(f, Edge(10.2f), Radius, 0f), Is.False);
            Assert.That(CropFields.Contains(f, Edge(10.2f), Radius, 0.5f), Is.True);
            Assert.That(CropFields.Contains(f, -f.Direction, Radius, 100f), Is.False, "the far side of the planet");
        }
    }
}
