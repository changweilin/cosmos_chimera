using Cosmimera.Bootstrap.Demo;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Tests
{
    // REQ: planet-tech.md#地平線; SOL Q-D1-R3: a fixed 40 m fog start lay past R=320's 33 m horizon.
    public sealed class AtmosphereFogTests
    {
        private const float Eye = 1.7f;

        private static PlanetConfig Planet(float radius) => new PlanetConfig(radius, float3.zero);

        [TestCase(640f)]
        [TestCase(960f)]
        [TestCase(1280f)]
        public void Planets_from_640_keep_the_tuned_40_m(float radius)
        {
            Assert.That(AtmosphereDriver.FogStartDistance(Planet(radius), Eye), Is.EqualTo(AtmosphereDriver.FogStartM));
        }

        [Test]
        public void An_asteroid_starts_fog_inside_its_horizon()
        {
            PlanetConfig asteroid = Planet(320f);
            float horizon = asteroid.HorizonDistance(Eye);
            float start = AtmosphereDriver.FogStartDistance(asteroid, Eye);

            Assert.That(horizon, Is.LessThan(AtmosphereDriver.FogStartM), "the case the old fixed 40 m got wrong");
            Assert.That(start, Is.EqualTo(AtmosphereDriver.FogStartHorizonFraction * horizon).Within(1e-4f));
            Assert.That(start, Is.LessThan(horizon));
        }

        [Test]
        public void Fog_start_never_shrinks_as_the_planet_grows()
        {
            float previous = 0f;
            for (float radius = 1f; radius <= 8000f; radius *= 1.25f)
            {
                float start = AtmosphereDriver.FogStartDistance(Planet(radius), Eye);
                Assert.That(start, Is.GreaterThanOrEqualTo(previous), $"R={radius}");
                Assert.That(start, Is.LessThanOrEqualTo(AtmosphereDriver.FogStartM), $"R={radius}");
                previous = start;
            }
        }

        [Test]
        public void Rain_memory_builds_only_in_rain_and_dries_independently_of_frame_rate()
        {
            Assert.That(AtmosphereDriver.RainMemory(0f, 0f, 10f), Is.Zero);
            float wet = AtmosphereDriver.RainMemory(0f, 1f, 3f);
            Assert.That(wet, Is.InRange(0.9f, 1f));
            Assert.That(AtmosphereDriver.RainMemory(wet, 0f, 0f), Is.EqualTo(wet));
            float drying = AtmosphereDriver.RainMemory(wet, 0f, 10f);
            Assert.That(drying, Is.GreaterThan(0f).And.LessThan(wet));
            float split = AtmosphereDriver.RainMemory(wet, 0f, 5f);
            Assert.That(AtmosphereDriver.RainMemory(split, 0f, 5f), Is.EqualTo(drying).Within(1e-5f));
            Assert.That(AtmosphereDriver.RainMemory(wet, 0f, 300f), Is.LessThan(0.001f));
        }

        [Test]
        public void Weather_visibility_caps_restore_the_clear_range_and_validate_the_lifecycle_and_radius()
        {
            float oldStart = RenderSettings.fogStartDistance, oldEnd = RenderSettings.fogEndDistance;
            bool oldFog = RenderSettings.fog;
            FogMode oldMode = RenderSettings.fogMode;
            var root = new GameObject("weather-visibility");
            try
            {
                AtmosphereDriver driver = root.AddComponent<AtmosphereDriver>();
                Assert.Throws<ContractException>(() => driver.SetVisibilityRadius(18f));
                driver.Configure(root.AddComponent<Camera>(), root.AddComponent<Light>(), Planet(640f), new float3(0, 1, 0),
                    PlanetLook.Sky("verdant_planet"), 600f, Eye);
                float clearStart = RenderSettings.fogStartDistance, clearEnd = RenderSettings.fogEndDistance;
                driver.SetVisibilityRadius(18f);
                Assert.That(RenderSettings.fogEndDistance, Is.EqualTo(18f));
                Assert.That(RenderSettings.fogStartDistance / RenderSettings.fogEndDistance,
                    Is.EqualTo(clearStart / clearEnd).Within(1e-6f));
                driver.SetVisibilityRadius(45f);
                Assert.That(RenderSettings.fogEndDistance, Is.EqualTo(45f), "caps do not compound");
                driver.SetVisibilityRadius(1000f);
                Assert.That(RenderSettings.fogStartDistance, Is.EqualTo(clearStart));
                Assert.That(RenderSettings.fogEndDistance, Is.EqualTo(clearEnd));
                foreach (float invalid in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
                    Assert.Throws<ContractException>(() => driver.SetVisibilityRadius(invalid));
            }
            finally
            {
                if (root != null) Object.DestroyImmediate(root);
                RenderSettings.fogStartDistance = oldStart;
                RenderSettings.fogEndDistance = oldEnd;
                RenderSettings.fog = oldFog;
                RenderSettings.fogMode = oldMode;
            }
        }

        [Test]
        public void A_negative_eye_height_is_rejected()
        {
            Assert.Throws<ContractException>(() => AtmosphereDriver.FogStartDistance(Planet(320f), -1f));
        }

        [Test]
        public void Toon_terrain_and_outlined_materials_enforce_shader_passes_and_contracts()
        {
            Shader terrainShader = LoadShader("Assets/_Project/Art/Shaders/ToonTerrain.shader", "Cosmimera/ToonTerrain");
            Shader outlinedShader = LoadShader("Assets/_Project/Art/Shaders/ToonOutlined.shader", "Cosmimera/ToonOutlined");
            Assert.That(terrainShader, Is.Not.Null);
            Assert.That(outlinedShader, Is.Not.Null);

            Material verdant = null, ice = null, creature = null, npc = null, npcBody = null, hullBase = null, hullFixed = null;
            try
            {
                PlanetConfig config = Planet(640f);
                verdant = PlanetLook.TerrainMaterial(terrainShader, "verdant_planet", config, 30f);
                ice = PlanetLook.TerrainMaterial(terrainShader, "ice_crystal_planet", config, 30f);
                Assert.That(verdant.shader.name, Is.EqualTo("Cosmimera/ToonTerrain"));
                Assert.That(verdant.FindPass("Outline"), Is.EqualTo(-1), "terrain must not draw an outline pass");
                Assert.That(verdant.GetFloat("_Radius"), Is.EqualTo(640f));
                Assert.That(verdant.GetFloat("_Relief"), Is.EqualTo(30f));
                Assert.That(verdant.GetFloat("_Bands"), Is.EqualTo(3f));
                Assert.That(verdant.GetTexture("_StrokeTex"), Is.Not.Null);
                Assert.That(verdant.GetFloat("_FrozenGround"), Is.EqualTo(0f));
                Assert.That(ice.GetFloat("_FrozenGround"), Is.EqualTo(1f));

                creature = PlanetLook.CreatureMaterial(outlinedShader, Color.white, 0.03f);
                Assert.That(creature.shader.name, Is.EqualTo("Cosmimera/ToonOutlined"));
                Assert.That(creature.FindPass("ToonForward"), Is.GreaterThanOrEqualTo(0));
                Assert.That(creature.FindPass("Outline"), Is.GreaterThanOrEqualTo(0));
                Assert.That(creature.GetFloat("_OutlineWidth"), Is.EqualTo(0.03f));
                Assert.That(creature.GetFloat("_OutlineFromBase"), Is.EqualTo(1f));

                npc = PlanetLook.NpcMaterial(outlinedShader, Color.white);
                Assert.That(npc.GetFloat("_VertexColor"), Is.EqualTo(1f));
                Assert.That(npc.GetFloat("_Bands"), Is.EqualTo(2f));
                Assert.That(npc.GetFloat("_OutlineFromBase"), Is.EqualTo(1f));
                Assert.That(npc.GetFloat("_OutlineWidth"), Is.EqualTo(NpcMeshes.OutlineWidthM));

                npcBody = PlanetLook.NpcBodyMaterial(outlinedShader);
                Assert.That(npcBody.GetShaderPassEnabled("SRPDefaultUnlit"), Is.False);
                Assert.That(npcBody.GetFloat("_OutlineWidth"), Is.EqualTo(0f));

                hullBase = PlanetLook.OutlineHullMaterial(outlinedShader, Color.black, 0.02f, 0.005f, 0.002f, fromVertexColor: true);
                Assert.That(hullBase.GetShaderPassEnabled("UniversalForward"), Is.False);
                Assert.That(hullBase.GetShaderPassEnabled("ShadowCaster"), Is.False);
                Assert.That(hullBase.GetFloat("_OutlineFromBase"), Is.EqualTo(1f));
                Assert.That(hullBase.GetFloat("_VertexColor"), Is.EqualTo(1f));

                hullFixed = PlanetLook.OutlineHullMaterial(outlinedShader, Color.black, 0.02f, 0.005f, 0f, fromVertexColor: false);
                Assert.That(hullFixed.GetShaderPassEnabled("UniversalForward"), Is.False);
                Assert.That(hullFixed.GetShaderPassEnabled("ShadowCaster"), Is.False);
                Assert.That(hullFixed.GetFloat("_OutlineFromBase"), Is.EqualTo(0f));

                Assert.Throws<ContractException>(() => PlanetLook.TerrainMaterial(null, "verdant_planet", config, 30f));
                Assert.Throws<ContractException>(() => PlanetLook.TerrainMaterial(terrainShader, "verdant_planet", config, 0f));
                Assert.Throws<ContractException>(() => PlanetLook.CreatureMaterial(null, Color.white, 0.02f));
                Assert.Throws<ContractException>(() => PlanetLook.NpcBodyMaterial(terrainShader));
                Assert.Throws<ContractException>(() => PlanetLook.OutlineHullMaterial(terrainShader, Color.black, 0.02f, 0f));
                Assert.Throws<ContractException>(() => PlanetLook.OutlineHullMaterial(outlinedShader, Color.black, 0f, 0f));
            }
            finally
            {
                foreach (Material m in new[] { verdant, ice, creature, npc, npcBody, hullBase, hullFixed })
                {
                    if (m != null) Object.DestroyImmediate(m);
                }
            }
        }

        [Test]
        public void Sky_dome_palette_transitions_smoothly_across_day_night_and_enhances_chroma()
        {
            foreach (bool rising in new[] { false, true })
            {
                SkyGradientPalette prev = SkyDome.EvaluatePalette(-1f, rising);
                AssertPaletteUnit(prev);
                // SmoothStep(-0.22, 0, e) peaks at dt/de = 1.5/0.22; over de = 0.005 max channel step is ~0.031.
                for (float e = -0.995f; e <= 1.0001f; e += 0.005f)
                {
                    SkyGradientPalette cur = SkyDome.EvaluatePalette(e, rising);
                    AssertPaletteUnit(cur);
                    Assert.That(MaxChannelDelta(prev.Zenith, cur.Zenith), Is.LessThan(0.035f), $"zenith jump at e={e:F3} rising={rising}");
                    Assert.That(MaxChannelDelta(prev.MidSky, cur.MidSky), Is.LessThan(0.035f), $"mid jump at e={e:F3} rising={rising}");
                    Assert.That(MaxChannelDelta(prev.Horizon, cur.Horizon), Is.LessThan(0.035f), $"horizon jump at e={e:F3} rising={rising}");
                    Assert.That(MaxChannelDelta(prev.SunGlow, cur.SunGlow), Is.LessThan(0.035f), $"sun jump at e={e:F3} rising={rising}");
                    prev = cur;
                }
            }

            // Midnight and noon turnarounds must match regardless of rising direction.
            foreach (float e in new[] { -1f, -0.5f, -0.22f, 0.28f, 0.6f, 1f })
            {
                SkyGradientPalette a = SkyDome.EvaluatePalette(e, isRising: true);
                SkyGradientPalette b = SkyDome.EvaluatePalette(e, isRising: false);
                Assert.That(MaxChannelDelta(a.Zenith, b.Zenith), Is.LessThan(1e-5f), $"e={e}");
                Assert.That(MaxChannelDelta(a.MidSky, b.MidSky), Is.LessThan(1e-5f), $"e={e}");
                Assert.That(MaxChannelDelta(a.Horizon, b.Horizon), Is.LessThan(1e-5f), $"e={e}");
                Assert.That(MaxChannelDelta(a.SunGlow, b.SunGlow), Is.LessThan(1e-5f), $"e={e}");
            }

            // Continuity across horizon crossing (e = 0).
            SkyGradientPalette justBelow = SkyDome.EvaluatePalette(-0.001f, isRising: true);
            SkyGradientPalette justAbove = SkyDome.EvaluatePalette(0.001f, isRising: true);
            Assert.That(MaxChannelDelta(justBelow.Horizon, justAbove.Horizon), Is.LessThan(0.01f));

            var src = new Color(0.4f, 0.55f, 0.7f, 0.65f);
            Color boosted = SkyDome.EnhanceStylizedChroma(src, src, 0f, 1.25f);
            Assert.That(boosted.a, Is.EqualTo(src.a));
            AssertColorUnit(boosted);
            Color.RGBToHSV(src, out _, out float sBefore, out _);
            Color.RGBToHSV(boosted, out _, out float sAfter, out _);
            Assert.That(sAfter, Is.GreaterThan(sBefore));
        }

        [Test]
        public void Six_core_and_all_ten_planet_types_have_distinct_biome_palettes_materials_and_surface_paints()
        {
            Shader terrainShader = LoadShader("Assets/_Project/Art/Shaders/ToonTerrain.shader", "Cosmimera/ToonTerrain");
            Shader grassShader = LoadShader("Assets/_Project/Art/Shaders/ToonGrass.shader", "Cosmimera/ToonGrass");
            Shader waterShader = LoadShader("Assets/_Project/Art/Shaders/ToonWater.shader", "Cosmimera/ToonWater");
            Assert.That(terrainShader, Is.Not.Null);
            Assert.That(grassShader, Is.Not.Null);
            Assert.That(waterShader, Is.Not.Null);

            PlanetConfig config = Planet(640f);
            var ids = PlanetBiome.AllPlanetTypeIds;
            var features = new System.Collections.Generic.Dictionary<string, float[]>();
            var created = new System.Collections.Generic.List<Material>();

            try
            {
                foreach (string id in ids)
                {
                    Material terrain = PlanetLook.TerrainMaterial(terrainShader, id, config, 30f);
                    Material grass = PlanetLook.GrassMaterial(grassShader, id, config, 30f, 30f);
                    Material water = PlanetLook.WaterMaterial(waterShader, id, config, 30f);
                    created.Add(terrain);
                    created.Add(grass);
                    created.Add(water);

                    float expectedBias = PlanetLook.MoistureBias(id);
                    Assert.That(terrain.GetFloat("_MetalPlanet"), Is.EqualTo(id == "metal_planet" ? 1f : 0f), id);
                    Assert.That(terrain.GetFloat("_OceanPlanet"), Is.EqualTo(id == "ocean_planet" ? 1f : 0f), id);
                    Assert.That(terrain.GetFloat("_RadiantPlanet"), Is.EqualTo(id == "radiant_planet" ? 1f : 0f), id);
                    Assert.That(grass.GetFloat("_RadiantPlanet"), Is.EqualTo(id == "radiant_planet" ? 1f : 0f), id);
                    Assert.That(water.GetFloat("_OceanPlanet"), Is.EqualTo(id == "ocean_planet" ? 1f : 0f), id);
                    Assert.That(water.GetFloat("_RadiantPlanet"), Is.EqualTo(id == "radiant_planet" ? 1f : 0f), id);
                    Assert.That(expectedBias, Is.EqualTo(PlanetBiome.ClimateFor(id).MoistureBias));
                    Assert.That(terrain.GetFloat("_MoistureBias"), Is.EqualTo(expectedBias).Within(1e-5f), id);
                    Assert.That(grass.GetFloat("_MoistureBias"), Is.EqualTo(expectedBias).Within(1e-5f), id);
                    Assert.That(water.GetFloat("_MoistureBias"), Is.EqualTo(expectedBias).Within(1e-5f), id);

                    Color low = terrain.GetColor("_Low");
                    Color mid = terrain.GetColor("_Mid");
                    Color rock = terrain.GetColor("_Rock");
                    Color deep = water.GetColor("_DeepWater");
                    Color shallow = water.GetColor("_ShallowWater");
                    Color snow = PlanetLook.SnowColor(id);
                    (Color day, Color dusk, _) = PlanetLook.Sky(id);
                    (float grassDensity, _, _, float cloudCover, _) = PlanetLook.Scenery(id);
                    float glow = water.GetFloat("_WaterGlow");
                    float frozen = terrain.GetFloat("_FrozenGround");

                    features[id] = new[]
                    {
                        low.r, low.g, low.b,
                        mid.r, mid.g, mid.b,
                        rock.r, rock.g, rock.b,
                        deep.r, deep.g, deep.b,
                        shallow.r, shallow.g, shallow.b,
                        day.r, day.g, day.b,
                        dusk.r, dusk.g, dusk.b,
                        snow.r, snow.g, snow.b,
                        glow, frozen, grassDensity, cloudCover, expectedBias,
                    };
                }

                // 6 core planet types: 15 pairs must be strongly distinct.
                var core = PlanetBiome.CorePlanetTypeIds;
                for (int i = 0; i < core.Count; i++)
                {
                    for (int j = i + 1; j < core.Count; j++)
                    {
                        float d = VecDist(features[core[i]], features[core[j]]);
                        Assert.That(d, Is.GreaterThan(0.40f), $"core pair {core[i]} vs {core[j]} too close ({d:F3})");
                    }
                }

                // All 10 planet types: 45 pairs must be distinct.
                for (int i = 0; i < ids.Count; i++)
                {
                    for (int j = i + 1; j < ids.Count; j++)
                    {
                        float d = VecDist(features[ids[i]], features[ids[j]]);
                        Assert.That(d, Is.GreaterThan(0.20f), $"pair {ids[i]} vs {ids[j]} too close ({d:F3})");
                    }
                }

                // Verify PaintFor resolves every planet type's base surface terrain profile to a non-zero SurfacePaint.
                foreach (string id in ids)
                {
                    PlanetLook.SetGeology(id, default, System.Array.Empty<Geology>(), Geology.Native,
                        System.Array.Empty<string>());
                    Assert.That(Shader.GetGlobalFloat("_CosmiGeoSurface"), Is.GreaterThan(0f), id);
                }

                PlanetLook.ClearGeology();
                Assert.That(Shader.GetGlobalFloat("_CosmiGeoSurface"), Is.Zero);
            }
            finally
            {
                PlanetLook.ClearGeology();
                foreach (Material m in created)
                {
                    if (m != null) Object.DestroyImmediate(m);
                }
            }
        }

        private static float VecDist(float[] a, float[] b)
        {
            float sum = 0f;
            for (int i = 0; i < a.Length; i++)
            {
                float d = a[i] - b[i];
                sum += d * d;
            }

            return Mathf.Sqrt(sum);
        }

        private static Shader LoadShader(string path, string shaderName)
        {
#if UNITY_EDITOR
            Shader loaded = UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>(path);
            if (loaded != null) return loaded;
#endif
            return Shader.Find(shaderName);
        }

        private static void AssertPaletteUnit(in SkyGradientPalette p)
        {
            AssertColorUnit(p.Zenith);
            AssertColorUnit(p.MidSky);
            AssertColorUnit(p.Horizon);
            AssertColorUnit(p.SunGlow);
        }

        private static void AssertColorUnit(Color c)
        {
            for (int i = 0; i < 4; i++)
            {
                Assert.That(float.IsFinite(c[i]), Is.True);
                Assert.That(c[i], Is.InRange(0f, 1f));
            }
        }

        private static float MaxChannelDelta(Color a, Color b) =>
            Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Max(Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b)));
    }
}
