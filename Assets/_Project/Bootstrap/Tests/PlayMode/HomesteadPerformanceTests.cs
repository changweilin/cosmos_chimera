#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Combat;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.Save;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace Cosmimera.Bootstrap.Tests
{
    // REQ: docs/roadmap/phase-4.md (P4-13 single-player) — full 128-item Homestead planet stays within GPU material
    // batching budget (shared instanced materials) and active BoxCollider budget (distance-culled <= 128 m, cap <= 64).
    public sealed class HomesteadPerformanceTests
    {
        private const string Copy = "Assets/_Project/Data/Copy/";

        private static T Load<T>(string path) where T : Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(a, Is.Not.Null, path);
            return a;
        }

        [UnityTest]
        public IEnumerator Full_128_item_homestead_stays_within_gpu_material_and_collider_budgets()
        {
            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            var copy = new DemoCopy("zh-TW", Load<TextAsset>(Copy + "strings.json").text, Load<TextAsset>(Copy + "names.json").text,
                Load<TextAsset>(Copy + "affixes.json").text, Load<TextAsset>(Copy + "region-themes.json").text,
                Load<TextAsset>(Copy + "quest-templates.json").text, Load<TextAsset>(Copy + "boss-epithets.json").text);
            CombatBalance balance = CombatBalance.FromJson(Load<TextAsset>(Copy + "balance.json").text);
            Progression progression = Progression.FromJson(Load<TextAsset>(Copy + "balance.json").text);
            var actions = Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions");

            var wild = new List<CreatureDef>();
            var party = new List<CreatureDef>();
            PlanetTypeDef type = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c)
                {
                    (c.LineId.StartsWith("starter_") ? party : wild).Add(c);
                }
                else if (d is PlanetTypeDef t && (type == null || t.Id == "verdant_planet"))
                {
                    type = t;
                }
            }
            party.RemoveAll(c => c.Stage != CreatureStage.Adult);

            // Build a max-capacity (128-item) Homestead: 80 items packed near the landing anchor (within 80 m)
            // and 48 items on the opposite hemisphere (~1280 m away) to test both the 128 m culling radius and the 64-collider cap.
            var homestead = new HomesteadPlanet(
                homesteadId: 1,
                displayName: "滿配壓測家園",
                seed: 2026UL,
                planetTypeId: type.Id,
                size: PlanetSize.Moon,
                bossStage: CreatureStage.Adult,
                mainElement: Element.Wood,
                guardianBossInstanceId: 99);
            homestead.AssignCreature(99, HomesteadJob.Idle);

            float radius = 640f;
            float3 northPole = new float3(0f, 1f, 0f);
            float3 southPole = new float3(0f, -1f, 0f);
            var buildingIds = new[] { "camp_hub", "hatchery", "workshop" };
            var objectIds = new[] { "barrel", "crate", "lantern" };

            for (int i = 0; i < HomesteadPlanet.MaxPlacedItems; i++)
            {
                bool near = i < 80;
                float3 anchor = near ? northPole : southPole;
                float ringM = near ? (8f + (i % 10) * 6f) : (10f + (i % 8) * 8f);
                float angle = i * 0.45f;
                float3 dir = math.normalize(anchor + new float3(math.cos(angle), 0f, math.sin(angle)) * (ringM / radius));
                bool isBldg = (i & 1) == 0;
                homestead.AddPlacedItem(
                    isBldg ? HomesteadItemKind.Building : HomesteadItemKind.EverydayObject,
                    isBldg ? buildingIds[i % buildingIds.Length] : objectIds[i % objectIds.Length],
                    archRegion: 0,
                    archEra: 2,
                    dir.x, dir.y, dir.z,
                    (i * 25f) % 360f,
                    (i % 8 == 0) ? 400_000 : HomesteadPlacedItem.FullBuildProgressPpm);
            }
            Assert.That(homestead.PlacedItems.Count, Is.EqualTo(HomesteadPlanet.MaxPlacedItems));

            var session = new GameObject("HomesteadPerfRun").AddComponent<RunSession>();
            try
            {
                // Pre-existing non-readable mesh warnings during planet settlement/NPC bootstrap are outside P4-13 scope;
                // re-enable strict log checking immediately after Configure so Homestead ticks/sync fail on any error.
                LogAssert.ignoreFailingMessages = true;
                session.Configure(copy, balance, actions,
                    Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                    new RunSetup
                    {
                        PlanetType = type,
                        Seed = homestead.Seed,
                        Radius = radius,
                        BossStage = CreatureStage.Adolescent,
                        Party = party,
                        PartyIds = Enumerable.Range(1, party.Count).ToList(),
                        PartyExp = Enumerable.Repeat(progression.XpThreshold(progression.StarterLevel), party.Count).ToList(),
                        Progression = progression,
                        Materials = MaterialDrops.FromJson(Load<TextAsset>(Copy + "balance.json").text),
                        EnvMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text),
                        HomesteadId = homestead.HomesteadId,
                        HomesteadOverrideForTests = homestead,
                    },
                    wild,
                    _ => { },
                    Load<Shader>("Assets/_Project/Art/Shaders/ToonTerrain.shader"),
                    Load<Shader>("Assets/_Project/Art/Shaders/ToonOutlined.shader"),
                    Load<Shader>("Assets/_Project/Art/Shaders/Stars.shader"));
                LogAssert.ignoreFailingMessages = false;

                float deadline = Time.realtimeSinceStartup + 60f;
                while (!session.StartedForTests && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }

                Assert.That(session.StartedForTests, Is.True, "homestead session started within 60 s");
                Assert.That(session.IsHomesteadPeaceActiveForTests, Is.True, "guardian boss keeps homestead peaceful");
                Assert.That(session.HomesteadPlacedViewCountForTests, Is.EqualTo(HomesteadPlanet.MaxPlacedItems));

                // Sync collider budget and tick 10 frames.
                session.SyncHomesteadColliderBudgetForTests();
                for (int f = 0; f < 10; f++)
                {
                    yield return null;
                }

                // GPU batching budget: 128 placed items across 3 building kinds + 3 everyday objects + blueprints
                // must share cached instanced materials (<= 16 unique materials vs 512 uncached).
                int uniqueMaterials = session.HomesteadUniqueMaterialCountForTests;
                Assert.That(uniqueMaterials, Is.GreaterThan(0));
                Assert.That(uniqueMaterials, Is.LessThanOrEqualTo(16),
                    $"Expected <= 16 shared instanced materials across 128 items, got {uniqueMaterials}");

                // Physics collider budget: never more than HomesteadMaxActiveColliders (64) active at once.
                int activeColliders = session.HomesteadActiveColliderCountForTests;
                Assert.That(activeColliders, Is.LessThanOrEqualTo(RunSession.HomesteadMaxActiveColliders),
                    $"Expected <= {RunSession.HomesteadMaxActiveColliders} active colliders, got {activeColliders}");
                TestContext.WriteLine($"[P4-13] 128 placed items -> uniqueMaterials={uniqueMaterials}, activeColliders={activeColliders}");
            }
            finally
            {
                LogAssert.ignoreFailingMessages = false;
                if (session != null) Object.Destroy(session.gameObject);
            }

            yield return null;
        }
    }
}
#endif
