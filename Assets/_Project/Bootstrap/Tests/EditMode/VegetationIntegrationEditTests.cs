using System;
using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class VegetationIntegrationEditTests
    {
        private static T Load<T>(string path) where T : UnityEngine.Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(a, Is.Not.Null, path);
            return a;
        }

        [Test]
        public void Weather_front_blends_once_per_tick_and_resets_on_shelter_or_clock_rewind()
        {
            var blend = new RunSession.WeatherBlend();
            var rain = new Vector4(1, 0, 0, 1);
            var wet = new Vector4(0, 1, 0, 0);
            blend.Advance(100, rain, wet, false);
            Assert.That(blend.Active, Is.EqualTo(rain));
            blend.Advance(150, Vector4.zero, Vector4.zero, false);
            float remaining = blend.Active.x;
            Assert.That(remaining, Is.GreaterThan(0f).And.LessThan(1f));
            blend.Advance(150, Vector4.zero, Vector4.zero, false);
            Assert.That(blend.Cover.y, Is.EqualTo(remaining));
            blend.Advance(200, Vector4.zero, Vector4.zero, true);
            Assert.That(blend.Active, Is.EqualTo(Vector4.zero));
            blend.Advance(0, rain, wet, false);
            Assert.That(blend.Cover, Is.EqualTo(wet));
            for (int ms = 50; ms <= 1000; ms += 50)
                blend.Advance(ms, Vector4.zero, Vector4.zero, false);
            Assert.That(blend.Active, Is.EqualTo(Vector4.zero));
            Assert.That(blend.Cover, Is.EqualTo(Vector4.zero));
        }

        [Test]
        public void Snow_front_extinction_follows_visible_snow_in_both_directions()
        {
            var blend = new RunSession.WeatherBlend();
            var snow = new Vector4(0, 0.497f, 0, 0);
            blend.Advance(0, Vector4.zero, Vector4.zero, false);
            float clear = blend.Air(default).DensityPerM;
            blend.Advance(50, snow, Vector4.zero, false);
            float entering = blend.Air(default).DensityPerM;
            blend.Advance(850, snow, Vector4.zero, false);
            float full = blend.Air(default).DensityPerM;
            Assert.That(entering, Is.GreaterThan(clear).And.LessThan(full));
            blend.Advance(900, Vector4.zero, Vector4.zero, false);
            Assert.That(blend.Air(default).DensityPerM, Is.GreaterThan(clear).And.LessThan(full));
            blend.Advance(1700, Vector4.zero, Vector4.zero, false);
            Assert.That(blend.Air(default).DensityPerM, Is.EqualTo(clear));
        }

        [Test]
        public void Slope_cover_tapers_toward_rock_but_keeps_sheltered_patches()
        {
            float min = 1f, max = 0f;
            for (int i = 0; i < 32; i++)
            {
                float3 plan = math.normalize(new float3(i - 16, 64, 0)) * 640f;
                Assert.That(GrassField.SlopeCoverScale(plan, float3.zero), Is.EqualTo(1f));
                float mid = GrassField.SlopeCoverScale(plan, new float3(0, 0, 0.22f));
                float edge = GrassField.SlopeCoverScale(plan, new float3(0, 0, -0.3f));
                Assert.That(edge, Is.GreaterThan(0f).And.LessThan(mid));
                Assert.That(mid, Is.LessThan(1f));
                Assert.That(edge, Is.EqualTo(GrassField.SlopeCoverScale(plan, new float3(0, 0, 0.3f))));
                min = math.min(min, edge);
                max = math.max(max, edge);
            }

            Assert.That(max - min, Is.GreaterThan(0.15f));
        }

        [Test]
        public void MaxOverrideRadiusM_is_finite_positive_and_proportional_for_every_shape()
        {
            const float size = 6f;
            foreach (ScatterShape shape in Enum.GetValues(typeof(ScatterShape)))
            {
                float radius = ScatterField.MaxOverrideRadiusM(shape, size);
                Assert.That(math.isfinite(radius), Is.True, $"non-finite radius for {shape}");
                Assert.That(radius, Is.GreaterThan(0f), $"non-positive radius for {shape}");
                Assert.That(radius, Is.LessThanOrEqualTo(size * 0.75f), $"oversized radius for {shape}");
            }
        }

        [Test]
        public void FloraRocks_lod0_overrides_clamp_footprint_and_strip_colliders()
        {
            var table = Load<AssetOverrideTable>("Assets/_Project/Bootstrap/Demo/AssetOverrideTable.asset");
            int checkedCount = 0;
            var host = new GameObject("V33OverrideClampHost");
            try
            {
                for (int i = 0; i < table.Entries.Count; i++)
                {
                    AssetOverrideEntry e = table.Entries[i];
                    if (e.domain != AssetDomain.FloraRocks || e.lodLevel != 0 || e.prefab == null)
                    {
                        continue;
                    }

                    ScatterShape shape = e.key switch
                    {
                        "Boulder" or "Cobbles" or "Fluted" => ScatterShape.Rock,
                        "Spire" => ScatterShape.Spire,
                        "CrystalCluster" => ScatterShape.Crystal,
                        "Shrub" or "Fern" => ScatterShape.Shrub,
                        "CaneClump" => ScatterShape.Bamboo,
                        _ => ScatterShape.Tree,
                    };
                    float targetH = shape == ScatterShape.Rock ? 3f : 6f;
                    float maxR = ScatterField.MaxOverrideRadiusM(shape, targetH);
                    GameObject inst = AssetOverrideTable.InstantiateVisual(e, host.transform, "Model", targetH, maxR);
                    try
                    {
                        Assert.That(inst.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(0),
                            $"override {e.key} retained colliders");
                        float expectedMaxRadius = e.naturalRadiusM * inst.transform.localScale.x;
                        Assert.That(expectedMaxRadius, Is.LessThanOrEqualTo(maxR + 1e-3f),
                            $"override {e.key} exceeded max radius {maxR:F2}m (actual {expectedMaxRadius:F2}m)");
                        checkedCount++;
                    }
                    finally
                    {
                        UnityEngine.Object.DestroyImmediate(inst);
                    }
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }

            Assert.That(checkedCount, Is.GreaterThan(0), "expected FloraRocks LOD0 entries in AssetOverrideTable");
        }

        [Test]
        public void Performance_budgets_scale_monotonically_across_tiers()
        {
            PerformanceBudget pc = SteamDeckCompliance.BudgetFor(PerformancePreset.Desktop60);
            PerformanceBudget deck = SteamDeckCompliance.BudgetFor(PerformancePreset.SteamDeck800p);
            PerformanceBudget low = SteamDeckCompliance.BudgetFor(PerformancePreset.LowSpec);

            Assert.That(pc.TargetFps, Is.GreaterThanOrEqualTo(deck.TargetFps));
            Assert.That(deck.TargetFps, Is.GreaterThanOrEqualTo(low.TargetFps));

            Assert.That(pc.RenderScale, Is.GreaterThanOrEqualTo(deck.RenderScale));
            Assert.That(deck.RenderScale, Is.GreaterThanOrEqualTo(low.RenderScale));

            Assert.That(pc.ShadowDistanceM, Is.GreaterThanOrEqualTo(deck.ShadowDistanceM));
            Assert.That(deck.ShadowDistanceM, Is.GreaterThanOrEqualTo(low.ShadowDistanceM));

            Assert.That(pc.MaxAdditionalLights, Is.GreaterThanOrEqualTo(deck.MaxAdditionalLights));
            Assert.That(deck.MaxAdditionalLights, Is.GreaterThanOrEqualTo(low.MaxAdditionalLights));

            Assert.That(pc.ScatterDensityScale, Is.GreaterThanOrEqualTo(deck.ScatterDensityScale));
            Assert.That(deck.ScatterDensityScale, Is.GreaterThanOrEqualTo(low.ScatterDensityScale));
        }

        [Test]
        public void Deterministic_rule_snapshots_match_for_identical_seed_and_version()
        {
            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            var wild = new List<CreatureDef>();
            PlanetTypeDef verdant = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c && !c.LineId.StartsWith("starter_")) wild.Add(c);
                else if (d is PlanetTypeDef pt && pt.Id == "verdant_planet") verdant = pt;
            }
            Assert.That(verdant, Is.Not.Null);
            Assert.That(wild.Count, Is.GreaterThan(0));

            ulong hashA = ComputeWorldSnapshotHash(verdant, wild, 20261221UL, 320f);
            ulong hashB = ComputeWorldSnapshotHash(verdant, wild, 20261221UL, 320f);
            Assert.That(hashB, Is.EqualTo(hashA), "identical seed + GeneratorVersion must yield identical rule snapshot");
        }

        internal static ulong ComputeWorldSnapshotHash(PlanetTypeDef planetType, IReadOnlyList<CreatureDef> wild, ulong seed, float radiusM)
        {
            var config = new PlanetConfig(radiusM, float3.zero);
            var vocab = new RunPlanVocabulary(new[] { "ruins", "forest" }, new[] { "affix_pack" }, new[] { "chain_a" });
            RunPlan plan = RunPlanner.Generate(config, seed, planetType, CreatureStage.Juvenile, wild, vocab, null,
                DungeonPlanner.SpawnBorderClearanceRad(config));
            RunLayout layout = SettlementPlanner.Generate(config, plan, null);
            DungeonLayout dungeon = DungeonPlanner.Generate(config, plan, layout, null);
            var scatter = new ScatterPlanner(config, seed, planetType.Id, _ => 4f, null, null);

            ulong h = 14695981039346656037UL;
            void MixLong(long v)
            {
                h = (h ^ (ulong)v) * 1099511628211UL;
            }
            void MixFloat(float v) => MixLong(BitConverter.SingleToInt32Bits(v));

            MixLong(plan.Regions.Count);
            MixLong(plan.Spawns.Count);
            MixFloat(plan.LandingDirection.x);
            MixFloat(plan.LandingDirection.y);
            MixFloat(plan.LandingDirection.z);

            MixLong(layout.Settlements.Count);
            MixLong(layout.Roads.Count);
            MixLong(layout.Buildings.Count);
            MixLong(layout.Walls.Count);
            for (int i = 0; i < layout.Buildings.Count; i++)
            {
                RunBuilding b = layout.Buildings[i];
                MixFloat(b.Direction.x);
                MixFloat(b.Direction.y);
                MixFloat(b.Direction.z);
                MixFloat(b.WidthM);
                MixFloat(b.DepthM);
            }

            MixLong(dungeon.Rooms.Count);
            MixLong(dungeon.HasLock ? 1 : 0);

            var cells = new HashSet<long>();
            scatter.CollectCells(plan.LandingDirection, 60f, cells);
            var sorted = new List<long>(cells);
            sorted.Sort();
            MixLong(sorted.Count);
            for (int i = 0; i < sorted.Count; i++)
            {
                if (scatter.TryGetItem(sorted[i], out ScatterItem item))
                {
                    MixLong(item.CellKey);
                    MixLong((long)item.Shape);
                    MixFloat(item.SizeM);
                }
            }

            return h;
        }
    }
}
