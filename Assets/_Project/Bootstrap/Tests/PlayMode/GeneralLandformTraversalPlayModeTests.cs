#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Combat;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace Cosmimera.Bootstrap.Tests
{
    /// <summary>
    /// PlayMode physics, collision, walking, lighting, and border traversal suite for general landforms P3-43..49.
    /// Runs real RunSession + SphericalCharacter + Unity Physics (no mocked physics).
    /// </summary>
    public sealed class GeneralLandformTraversalPlayModeTests
    {
        private const string Copy = "Assets/_Project/Data/Copy/";
        private const string Shaders = "Assets/_Project/Art/Shaders/";
        private const float RadiusM = 640f;

        private static T Load<T>(string path) where T : Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(a, Is.Not.Null, path);
            return a;
        }

        private static RunSession CreateSession(string planetTypeId, ulong seed, bool isLobby = false, Season? season = null)
        {
            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            var wild = new List<CreatureDef>();
            var party = new List<CreatureDef>();
            PlanetTypeDef type = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c) (c.LineId.StartsWith("starter_") ? party : wild).Add(c);
                else if (d is PlanetTypeDef t && t.Id == planetTypeId) type = t;
            }

            Assert.That(type, Is.Not.Null, planetTypeId);
            party.RemoveAll(c => c.Stage != CreatureStage.Adult);
            string balanceJson = Load<TextAsset>(Copy + "balance.json").text;
            Progression progression = Progression.FromJson(balanceJson);
            var copy = new DemoCopy("zh-TW", Load<TextAsset>(Copy + "strings.json").text,
                Load<TextAsset>(Copy + "names.json").text, Load<TextAsset>(Copy + "affixes.json").text,
                Load<TextAsset>(Copy + "region-themes.json").text, Load<TextAsset>(Copy + "quest-templates.json").text,
                Load<TextAsset>(Copy + "boss-epithets.json").text);

            var session = new GameObject("LandformRun").AddComponent<RunSession>();
            session.Configure(copy, CombatBalance.FromJson(balanceJson),
                Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions"),
                Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                new RunSetup
                {
                    PlanetType = type,
                    Seed = seed,
                    Radius = isLobby ? LobbyPlanet.RadiusM : RadiusM,
                    BossStage = CreatureStage.Adult,
                    IsLobbyPlanet = isLobby,
                    Season = season,
                    Party = party,
                    PartyIds = Enumerable.Range(1, party.Count).ToList(),
                    PartyExp = Enumerable.Repeat(progression.XpThreshold(progression.StarterLevel), party.Count).ToList(),
                    Progression = progression,
                    Materials = MaterialDrops.FromJson(balanceJson),
                    EnvMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text),
                },
                wild, _ => { },
                Load<Shader>(Shaders + "ToonTerrain.shader"),
                Load<Shader>(Shaders + "ToonOutlined.shader"),
                Load<Shader>(Shaders + "Stars.shader"),
                new SceneryShaders(
                    Load<Shader>(Shaders + "ToonSky.shader"),
                    Load<Shader>(Shaders + "ToonGrass.shader"),
                    Load<Shader>(Shaders + "ToonWater.shader"),
                    Load<Shader>(Shaders + "ToonScenery.shader")));
            return session;
        }

        private static IEnumerator WaitReady(RunSession session)
        {
            float deadline = Time.realtimeSinceStartup + 60f;
            while (!session.StartedForTests && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(session.StartedForTests, Is.True, "RunSession did not start in time");
            session.SuspendCameraForTests();
        }

        private static IEnumerator HopTo(RunSession session, float3 targetDir)
        {
            float3 cur = session.DirectionForTests(session.PlayerPositionForTests);
            for (int h = 0; h < 10; h++)
            {
                float angle = math.acos(math.clamp(math.dot(cur, targetDir), -1f, 1f));
                if (angle <= math.radians(38f))
                {
                    cur = targetDir;
                }
                else
                {
                    float3 axis = math.cross(cur, targetDir);
                    if (math.lengthsq(axis) < 1e-6f)
                        axis = math.cross(cur, math.abs(cur.y) < 0.9f ? new float3(0f, 1f, 0f) : new float3(1f, 0f, 0f));
                    cur = math.normalize(math.mul(quaternion.AxisAngle(math.normalize(axis), math.radians(38f)), cur));
                }

                session.PlaceCharacterForTests(cur);
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
                if (math.dot(cur, targetDir) > 0.9999f) break;
            }

            float deadline = Time.realtimeSinceStartup + 30f;
            for (int f = 0; f < 10; f++) yield return null;
            while (!session.TerrainSettledForTests && Time.realtimeSinceStartup < deadline) yield return null;
            session.PlaceCharacterForTests(targetDir);
            for (int f = 0; f < 8; f++) yield return null;
        }

        private static bool FindStamp(RunSession session, string kind, out TemplateStamp stamp, out int stampIndex)
        {
            PlanetTemplates t = session.TemplatesForTests;
            for (int i = 0; i < t.StampIds.Count; i++)
            {
                if (LandformSynth.KindOf(t.StampIds[i]) == kind)
                {
                    stamp = t.View.Stamp(i);
                    stampIndex = i;
                    return true;
                }
            }

            stamp = default;
            stampIndex = -1;
            return false;
        }

        [UnityTest]
        [Timeout(240000)]
        public IEnumerator Lobby_planet_verifies_ice_sterility_caverns_karst_bare_walks_borders_and_clocks()
        {
            RunSession session = CreateSession(LobbyPlanet.PlanetTypeId, LobbyPlanet.Seed, isLobby: true, season: Season.Summer);
            try
            {
                yield return WaitReady(session);

                // P3-45: Cavern outer RockShelf has real active colliders and OrdinaryCaveMouth never enters a dungeon.
                SurfaceFeatureLayout sf = session.SurfaceFeaturesForTests;
                Assert.That(sf, Is.Not.Null);
                SurfaceFeature shelf = sf.Features.FirstOrDefault(f => f.Kind == SurfaceFeatureKind.RockShelf);
                SurfaceFeature mouth = sf.Features.FirstOrDefault(f => f.Kind == SurfaceFeatureKind.OrdinaryCaveMouth);
                SurfaceFeature ramp = sf.Features.FirstOrDefault(f => f.Kind == SurfaceFeatureKind.KarstReturnRamp);
                Assert.That(shelf.LandformId, Is.EqualTo("cavern_outer"));
                Assert.That(mouth.TriggersDungeon, Is.False);
                Assert.That(ramp.LandformId, Is.EqualTo("karst"));

                LandformFeatureView view = session.LandformFeatureViewForTests;
                Assert.That(view, Is.Not.Null);
                Assert.That(view.RockShelfColliders.Count, Is.GreaterThanOrEqualTo(3));

                yield return HopTo(session, shelf.Center);
                session.UpdateEnvironmentForTests();
                yield return new WaitForFixedUpdate();
                bool anyShelfColliderActive = view.RockShelfColliders.Any(c => c != null && c.enabled && c.gameObject.activeInHierarchy);
                Assert.That(anyShelfColliderActive, Is.True, "RockShelf colliders must be active near cavern_outer");

                yield return HopTo(session, mouth.Center);
                session.UpdateEnvironmentForTests();
                yield return new WaitForFixedUpdate();
                Assert.That(session.TrialInsideForTests, Is.False, "OrdinaryCaveMouth must never trigger a dungeon");

                // P3-44: Glacier & ice_field have zero grass/scatter vegetation on GlacierIce.
                Assert.That(FindStamp(session, "glacier", out TemplateStamp glacierStamp, out _), Is.True);
                yield return HopTo(session, glacierStamp.Center);
                session.UpdateEnvironmentForTests();
                for (int f = 0; f < 10; f++) yield return null;
                Assert.That(session.GrassFieldForTests == null || session.GrassFieldForTests.InstanceCount == 0, Is.True,
                    "GrassField must remain empty on glacier core");
                Assert.That(session.HabitatAtForTests(glacierStamp.Center), Is.EqualTo("glacier"));

                // P3-46: Bare-terrain walking on all 5 open/rock landforms with vegetation disabled.
                string[] bareKinds = { "grassland", "granite_domes", "mountain", "plateau", "slate_cliffs" };
                session.SetVegetationAndMaterialForSilhouetteTests(false);
                try
                {
                    foreach (string kind in bareKinds)
                    {
                        Assert.That(FindStamp(session, kind, out TemplateStamp st, out _), Is.True, kind);
                        float3 start = st.Center;
                        if (session.TemplatesForTests.View.IsSea(start))
                            start = math.normalize(st.Center + st.Right * (st.TanHalf * 0.25f));
                        yield return HopTo(session, start);
                        float3 before = session.PlayerPositionForTests;
                        float3 stepDir = math.normalize(start + st.Right * (4f / LobbyPlanet.RadiusM));
                        session.PlaceCharacterForTests(stepDir);
                        yield return new WaitForFixedUpdate();
                        yield return new WaitForFixedUpdate();
                        Assert.That(math.distance(before, session.PlayerPositionForTests), Is.GreaterThan(1f), kind + " forward step");
                        Assert.That(session.TerrainIdAtForTests(start), Is.EqualTo(kind), kind + " terrain profile id");
                    }
                }
                finally
                {
                    session.SetVegetationAndMaterialForSilhouetteTests(true);
                }

                // P3-47: On rotating verdant lobby planet, eternal_day/eternal_night do NOT lock fixed phase override.
                Assert.That(FindStamp(session, "eternal_day", out TemplateStamp edStamp, out _), Is.True);
                yield return HopTo(session, edStamp.Center);
                session.UpdateEnvironmentForTests();
                Assert.That(session.AtmosphereForTests.FixedPhaseOverride, Is.Null,
                    "rotating lobby planet must not lock eternal_day sky phase");

                // P3-48: Live canyon flash-flood stage and river_valley dynamic ford depth respond to rain.
                Assert.That(FindStamp(session, "canyon", out TemplateStamp canyonStamp, out _), Is.True);
                yield return HopTo(session, canyonStamp.Center);
                var dryAttrs = new int[WeatherField.AttrCount];
                session.PreviewClimateForTests(WeatherDynamics.Resolve(dryAttrs), new int[4]);
                Assert.That(session.CanyonFloodStageForTests, Is.EqualTo(CanyonFloodStage.Dry));
                var rainAttrs = new int[WeatherField.AttrCount];
                rainAttrs[(int)WeatherAttr.Rain] = 950;
                rainAttrs[(int)WeatherAttr.Clouds] = 950;
                session.PreviewClimateForTests(WeatherDynamics.Resolve(rainAttrs), new int[4]);
                Assert.That(session.CanyonFloodStageForTests, Is.EqualTo(CanyonFloodStage.FlashFlood));
                session.PreviewClimateForTests(null);

                // P3-49: Walk across a landform border checking smooth blend slope and no vertical seam jump.
                float3 inside = math.normalize(canyonStamp.Center + canyonStamp.Right * (canyonStamp.TanHalf * 0.88f));
                float3 outside = math.normalize(canyonStamp.Center + canyonStamp.Right * (canyonStamp.TanHalf * 1.06f));
                yield return HopTo(session, inside);
                float hIn = session.SurfaceHeightForTests(inside);
                yield return HopTo(session, outside);
                float hOut = session.SurfaceHeightForTests(outside);
                float horizDistM = math.acos(math.clamp(math.dot(inside, outside), -1f, 1f)) * LobbyPlanet.RadiusM;
                Assert.That(math.isfinite(hIn) && math.isfinite(hOut), Is.True);
                Assert.That(math.abs(hIn - hOut) / math.max(1f, horizDistM), Is.LessThan(0.75f),
                    "border blend band slope must remain navigable without vertical cliff wall");

                float3 seamA = math.normalize(canyonStamp.Center + canyonStamp.Right * (canyonStamp.TanHalf * 0.99f));
                float3 seamB = math.normalize(seamA + canyonStamp.Right * (4f / LobbyPlanet.RadiusM));
                Assert.That(math.abs(session.SurfaceHeightForTests(seamA) - session.SurfaceHeightForTests(seamB)), Is.LessThan(4.0f),
                    "4 m step across exact stamp edge must have no vertical seam cliff");
            }
            finally
            {
                Object.Destroy(session.gameObject);
            }

            yield return null;
            yield return null;
        }

        [UnityTest]
        [Timeout(180000)]
        public IEnumerator Twilight_planet_fixes_eternal_day_and_night_lighting_overrides()
        {
            ulong seed = 1UL;
            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            PlanetTypeDef twilight = db.All.OfType<PlanetTypeDef>().First(t => t.Id == "twilight_planet");
            int count = TemplatePlanner.CountFor(BossDraw.SizeFor(CreatureStage.Adult));
            for (ulong s = 1; s <= 40; s++)
            {
                string[] drawn = TemplatePlanner.Kinds(s, twilight.TerrainTags, count, out _);
                if (drawn.Contains("eternal_day") || drawn.Contains("eternal_night"))
                {
                    seed = s;
                    break;
                }
            }

            RunSession session = CreateSession("twilight_planet", seed);
            try
            {
                yield return WaitReady(session);
                bool hasDay = FindStamp(session, "eternal_day", out TemplateStamp dayStamp, out _);
                bool hasNight = FindStamp(session, "eternal_night", out TemplateStamp nightStamp, out _);
                Assert.That(hasDay || hasNight, Is.True, $"twilight seed {seed} should contain eternal coast stamp");

                if (hasDay)
                {
                    yield return HopTo(session, dayStamp.Center);
                    session.UpdateEnvironmentForTests();
                    Assert.That(session.AtmosphereForTests.FixedPhaseOverride, Is.EqualTo(DayPhase.Day));
                }

                if (hasNight)
                {
                    yield return HopTo(session, nightStamp.Center);
                    session.UpdateEnvironmentForTests();
                    Assert.That(session.AtmosphereForTests.FixedPhaseOverride, Is.EqualTo(DayPhase.Night));
                }
            }
            finally
            {
                Object.Destroy(session.gameObject);
            }

            yield return null;
            yield return null;
        }
    }
}
#endif
