#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Combat;
using Cosmimera.Core.Random;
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
    /// One terrain trial end to end on the real rig: talk to the master at the planet's dungeon entrance, walk into the
    /// indoor room dungeon, knock out the guard elite, reach the arena, beat master + dungeon boss, capture it, leave.
    /// REQ: docs/design/trainer-battles.md#地形試煉, planet-world.md#進階地形地城, ADR-0011.
    /// </summary>
    public sealed class RunSessionTrialTests
    {
        private const string Copy = "Assets/_Project/Data/Copy/";
        private readonly List<GameObject> _live = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _live)
            {
                if (go != null)
                {
                    Object.Destroy(go);
                }
            }

            _live.Clear();
        }

        private static T Load<T>(string path) where T : Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(a, Is.Not.Null, path);
            return a;
        }

        [UnityTest]
        public IEnumerator Deep_sea_interior_across_seasons()
        {
            if (System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") != "deep_sea")
                Assert.Ignore("Opt-in deep sea captures");
            foreach (Season season in System.Enum.GetValues(typeof(Season)))
            {
                yield return RunRoom("ocean_planet", season, "deep_sea");
            }

            yield return RunRoom("ice_crystal_planet", null, "deep_sea");
        }

        [UnityTest]
        public IEnumerator A_room_dungeon_trial_runs_from_the_master_to_the_captured_boss_and_back() => RunRoom("mineral_planet");

        [UnityTest]
        public IEnumerator Laboratory_breaker_darkens_lamps_without_locking_the_exit()
        {
            yield return RunRoom("mineral_planet", Season.Spring, "laboratory", checkBreaker: true);
        }

        [UnityTest]
        public IEnumerator Laboratory_interior_across_seasons()
        {
            if (System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") != "laboratory")
                Assert.Ignore("Opt-in laboratory captures");
            foreach (Season season in System.Enum.GetValues(typeof(Season)))
            {
                yield return RunRoom("mineral_planet", season, "laboratory");
            }

            yield return RunRoom("metal_planet", null, "laboratory");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator Temple_interior_across_seasons()
        {
            if (System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") != "temple")
                Assert.Ignore("Opt-in temple captures");
            foreach (Season season in System.Enum.GetValues(typeof(Season)))
            {
                yield return RunRoom(LobbyPlanet.PlanetTypeId, season, "temple");
            }
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator Labyrinth_interior_across_seasons()
        {
            if (System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") != "labyrinth")
                Assert.Ignore("Opt-in labyrinth captures");
            foreach (Season season in System.Enum.GetValues(typeof(Season)))
            {
                yield return RunRoom(LobbyPlanet.PlanetTypeId, season, "labyrinth");
                TearDown();
                yield return null;
            }
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator Space_interior_across_seasons()
        {
            if (System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") != "space")
                Assert.Ignore("Opt-in space captures");
            foreach (Season season in System.Enum.GetValues(typeof(Season)))
            {
                yield return RunRoom("mineral_planet", season, "space");
            }

            yield return RunRoom("metal_planet", null, "space");
            yield return RunRoom("lava_planet", null, "space");
        }

        [UnityTest]
        public IEnumerator Temple_room_controls_change_the_optical_path()
        {
            yield return RunRoom(LobbyPlanet.PlanetTypeId, Season.Spring, "temple", checkBreaker: true);
        }

        [UnityTest]
        public IEnumerator Space_guard_room_recovers_drift()
        {
            yield return RunRoom("mineral_planet", Season.Spring, "space", checkBreaker: true);
        }

        [UnityTest]
        public IEnumerator Tower_room_clock_arms_the_interactive_circuit()
        {
            yield return RunRoom("mineral_planet", Season.Spring, "tower", checkBreaker: true);
        }

        [UnityTest]
        public IEnumerator Tower_interior_across_seasons()
        {
            if (System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") != "tower")
                Assert.Ignore("Opt-in tower captures");
            foreach (Season season in System.Enum.GetValues(typeof(Season)))
            {
                yield return RunRoom("mineral_planet", season, "tower");
            }

            yield return RunRoom("metal_planet", null, "tower");
        }

        [UnityTest]
        public IEnumerator Cave_interior_across_seasons()
        {
            if (System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") != "cave")
                Assert.Ignore("Opt-in cave captures");
            foreach (Season season in System.Enum.GetValues(typeof(Season)))
            {
                yield return RunRoom("mineral_planet", season, "cave");
            }

            yield return RunRoom("metal_planet", null, "cave");
        }

        private static IEnumerator CaptureInterior(RunSession s, PlanetFrame frame, string label, bool space)
        {
            var vector = new int[WeatherField.AttrCount];
            var cover = new int[4];
            var kinds = space
                ? new[] { WeatherKind.Tornado, WeatherKind.IonStorm, WeatherKind.SolarFlare, WeatherKind.RadDust, WeatherKind.VolcanicAsh }
                : new[] { WeatherKind.RadDust, WeatherKind.CrystalDust };
            foreach (var kind in kinds)
            {
                for (int input = 0; input <= 1000; input++)
                {
                    vector[(int)kind] = input;
                    var state = WeatherDynamics.Resolve(vector);
                    s.PreviewClimateForTests(state, cover);
                    if (input is 0 or 850 or 875 or 1000) yield return null;
                    float strength = state.ExoticStrengthPermille * 0.001f;
                    if (space)
                    {
                        Assert.That(s.AshCoverForTests, Is.Zero);
                        Assert.That(s.AirborneAshForTests, Is.EqualTo(state.Exotic == WeatherKind.VolcanicAsh ? strength : 0f).Within(0.0001f));
                        Assert.That(s.RadDustForTests, Is.EqualTo(state.Exotic == WeatherKind.RadDust ? strength : 0f).Within(0.0001f));
                        Assert.That(s.DuneWeatherForTests.z, Is.EqualTo(state.Exotic == WeatherKind.Tornado ? strength : 0f).Within(0.0001f));
                        Assert.That(s.IonStormForTests, Is.EqualTo(state.Exotic == WeatherKind.IonStorm ? strength : 0f).Within(0.0001f));
                        Assert.That(s.SolarFlareForTests, Is.EqualTo(state.Exotic == WeatherKind.SolarFlare ? strength : 0f).Within(0.0001f));
                    }
                    else
                    {
                        Assert.That(s.RadDustForTests, Is.EqualTo(state.Exotic == WeatherKind.RadDust ? strength : 0f).Within(0.0001f));
                        Assert.That(s.DuneWeatherForTests.w, Is.EqualTo(state.Exotic == WeatherKind.CrystalDust ? strength : 0f).Within(0.0001f));
                    }

                    if (input is 0 or 850 or 875 or 1000)
                    {
                        string path = $"Logs/{label}-{kind}-{input}";
                        s.CaptureEntranceForTests(path + ".png", frame.East + frame.North, 3.4f, 1.95f);
                        s.CaptureEntranceForTests(path + "-wide.png", frame.East - frame.North, 5.7f, 3.4f);
                    }
                }

                vector[(int)kind] = 0;
            }
        }

        [UnityTest]
        public IEnumerator Mine_sources_match_the_live_rooms() => RunRoom("mineral_planet", null, "cave", true);

        [UnityTest]
        public IEnumerator Trench_sources_match_the_live_rooms() => RunRoom("ocean_planet", null, "deep_sea", true);

        private IEnumerator RunRoom(string planet, Season? season = null, string terrain = null, bool checkSources = false, bool checkBreaker = false)
        {
            const string Shaders = "Assets/_Project/Art/Shaders/";
            bool capture = terrain != null;
            bool lab = terrain == "laboratory";
            bool cave = terrain == "cave";
            bool tower = terrain == "tower";
            bool labyrinth = terrain == "labyrinth";
            bool polar = labyrinth || terrain == "temple";
            bool space = terrain == "space";
            WeatherKind anomaly = labyrinth ? WeatherKind.Miasma : polar ? WeatherKind.SolarFlare : tower ? WeatherKind.IonStorm : lab ? WeatherKind.RadDust : WeatherKind.SaltSpray;
            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            var copy = new DemoCopy("zh-TW", Load<TextAsset>(Copy + "strings.json").text, Load<TextAsset>(Copy + "names.json").text,
                Load<TextAsset>(Copy + "affixes.json").text, Load<TextAsset>(Copy + "region-themes.json").text,
                Load<TextAsset>(Copy + "quest-templates.json").text, Load<TextAsset>(Copy + "boss-epithets.json").text);
            string balanceJson = Load<TextAsset>(Copy + "balance.json").text;
            CombatBalance balance = CombatBalance.FromJson(balanceJson);
            Progression progression = Progression.FromJson(balanceJson);
            var wild = new List<CreatureDef>();
            var party = new List<CreatureDef>();
            PlanetTypeDef type = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c)
                {
                    (c.LineId.StartsWith("starter_") ? party : wild).Add(c);
                }
                else if (d is PlanetTypeDef t && t.Id == planet)
                {
                    type = t;
                }
            }

            Assert.That(type, Is.Not.Null, planet);
            party.RemoveAll(c => c.Stage != CreatureStage.Adult);
            CreatureStage stage = polar || tower || space ? CreatureStage.Adult : CreatureStage.Adolescent;
            float radius = DemoGame.RadiusFor(BossDraw.SizeFor(stage));

            RunSession s = null;
            ulong seedLimit = polar ? LobbyPlanet.Seed + 1 : space ? 1024UL : capture ? 128UL : 17UL;
            for (ulong seed = polar ? LobbyPlanet.Seed : 11; seed < seedLimit && s == null; seed++)
            {
                if (capture && !polar)
                {
                    PlanetSize size = BossDraw.SizeFor(stage);
                    var elements = PlanetElementDraw.Draw(seed, size, type.ElementBias);
                    if (!DungeonEntrance.TryDraw(seed, size, elements, out var entrance) || entrance.Id != terrain) continue;
                }

                var session = new GameObject("RunTrial").AddComponent<RunSession>();
                _live.Add(session.gameObject);
                session.Configure(copy, balance, Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions"),
                    Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                    new RunSetup
                    {
                        PlanetType = type, Seed = seed, Radius = polar ? LobbyPlanet.RadiusM : radius,
                        IsLobbyPlanet = polar, BossStage = stage, Party = party, Landforms = polar,
                        Season = season, AssetOverrides = capture ? Load<AssetOverrideTable>("Assets/_Project/Bootstrap/Demo/AssetOverrideTable.asset") : null,
                        PartyIds = Enumerable.Range(1, party.Count).ToList(),
                        PartyExp = Enumerable.Repeat(progression.XpThreshold(60), party.Count).ToList(),
                        Progression = progression, Materials = MaterialDrops.FromJson(balanceJson),
                    }, wild, o => { }, Load<Shader>("Assets/_Project/Art/Shaders/ToonTerrain.shader"),
                    Load<Shader>("Assets/_Project/Art/Shaders/ToonOutlined.shader"),
                    capture ? Load<Shader>(Shaders + "Stars.shader") : null,
                    capture ? new SceneryShaders(Load<Shader>(Shaders + "ToonSky.shader"), Load<Shader>(Shaders + "ToonGrass.shader"),
                        Load<Shader>(Shaders + "ToonWater.shader"), Load<Shader>(Shaders + "ToonScenery.shader")) : null);
                if (session.HasTrialForTests && (!capture || polar || session.TrialTerrainForTests == terrain))
                {
                    s = session;
                    if (capture) Debug.Log($"{terrain} {planet} seed={seed} season={season}");
                }
                else
                {
                    Object.Destroy(session.gameObject);
                    yield return null;
                }
            }

            Assert.That(s, Is.Not.Null, planet);
            Assert.That(AdvancedTerrains.TryGet(s.TrialTerrainForTests, out AdvancedTerrainSpec spec) &&
                        spec.Form == AdvancedDungeonForm.Rooms, Is.True);
            yield return WaitUntil(() => s.StartedForTests, 60f, "landing");
            s.SuspendCameraForTests();

            if (polar)
            {
                s.PlaceOnCurrentGroundForTests(s.PolarMasterForTests(terrain));
                yield return WaitUntil(() => s.TrialTerrainForTests == terrain, 10f, "polar master");
            }

            // --- Talk: the master leads the party indoors -------------------------------------------------------
            Assert.That(s.TrialStepForTests, Is.EqualTo(TrialStep.NotStarted));
            s.PlaceOnCurrentGroundForTests(s.TrialMasterDirectionForTests);
            yield return null;
            yield return WaitUntil(() => !s.InCombatForTests, 30f, "quiet at the entrance");
            if (polar)
            {
                s.EnterPolarTrialForCapture();
            }
            else
            {
                Assert.That(s.InteractTrialForTests(), Is.True);
                Assert.That(s.TrialStepForTests, Is.EqualTo(TrialStep.Guided));
            }
            Assert.That(s.TrialInsideForTests, Is.True);
            Assert.That(s.SurfaceTerrainActiveForTests, Is.False, "the surface is not drawn indoors");
            yield return WaitUntil(() => !s.TrialTransitPendingForTests, 60f, "indoor floor colliders");
            RoomDungeonGeometry g = s.TrialGeometryForTests;
            Assert.That(g.RoomAt(s.DirectionForTests(s.PlayerPositionForTests)), Is.EqualTo(g.Dungeon.EntranceRoom));
            Assert.That(s.TrialInteriorUnitsForTests.Count, Is.GreaterThan(0));
            // REQ: combat-feel.md#地城氛圍 — the indoor look fades in, one lamp per room (four round the arena).
            yield return WaitUntil(() => s.DungeonMoodWeightForTests >= 1f, 5f, "dungeon mood faded in");
            if (checkBreaker && terrain == "temple")
            {
                int room = Enumerable.Range(0, g.Dungeon.Rooms.Count)
                    .First(i => g.Dungeon.Rooms[i].Role == DungeonRoomRole.Normal);
                s.PlaceOnCurrentGroundForTests(g.RoomCenter(room));
                yield return WaitUntil(() => s.LandmarkPromptForTests == "轉鏡・阻斷充能", 10f, "mirror");
                Assert.True(s.InteractTrialForTests());
                Assert.AreEqual("轉鏡・朝向受光器", s.LandmarkPromptForTests);
                yield break;
            }
            if (checkBreaker && space)
            {
                var route = SpaceRoute.Build(g.Dungeon);
                int cabin = System.Array.IndexOf(route, SpaceStage.RotatingCabin);
                s.PlaceOnCurrentGroundForTests(g.RoomCenter(cabin));
                yield return WaitUntil(() => s.CabinVacuumForTests, 35f, "cabin pressure equalized");
                int room = g.Dungeon.GuardRoom;
                s.PlaceOnCurrentGroundForTests(g.SpawnPoint(room, 2));
                yield return WaitUntil(() => s.LandmarkPromptForTests == "抓附回收索・返回固定點", 10f, "tether");
                Assert.False(s.CabinVacuumForTests);
                float3 anchor = s.RecoveryAnchorForTests.Value;
                s.OrbitalBodyForTests.linearVelocity = PlanetFrame.FromUp(anchor).East * 4f;
                Assert.True(s.InteractTrialForTests());
                Assert.AreEqual(Vector3.zero, s.OrbitalBodyForTests.linearVelocity);
                Assert.Less(math.distance(anchor, s.DirectionForTests(s.PlayerPositionForTests)), 0.00001f);
                Assert.AreEqual(room, g.RoomAt(s.DirectionForTests(s.PlayerPositionForTests)));
                yield break;
            }
            if (checkBreaker && tower)
            {
                int room = Enumerable.Range(0, g.Dungeon.Rooms.Count)
                    .First(i => g.Dungeon.Rooms[i].Role == DungeonRoomRole.Normal);
                s.PlaceOnCurrentGroundForTests(g.RoomCenter(room));
                yield return WaitUntil(() => s.LandmarkPromptForTests == "接地分流", 30f, "tower warning");
                Assert.True(s.InteractTrialForTests());
                StringAssert.Contains("隔離積水", s.LandmarkPromptForTests);
                Assert.True(s.InteractTrialForTests());
                StringAssert.Contains("引雷", s.LandmarkPromptForTests);
                Assert.True(s.InteractTrialForTests());
                Assert.AreEqual("接地分流", s.LandmarkPromptForTests);
                yield break;
            }
            if (checkBreaker)
            {
                s.PlaceOnCurrentGroundForTests(g.RoomCenter(g.Dungeon.EntranceRoom));
                yield return null;
                Assert.Positive(s.DungeonLampsForTests.lit);
                Assert.True(s.InteractTrialForTests());
                yield return null;
                Assert.Zero(s.DungeonLampsForTests.lit);
                Assert.AreEqual(Vector4.zero, s.LabLightForTests);
                s.PlaceOnCurrentGroundForTests(g.Exit);
                yield return null;
                Assert.True(s.InteractTrialForTests());
                Assert.False(s.TrialInsideForTests);
                yield break;
            }
            if (checkSources)
            {
                var sites = s.TrialDressingForTests.GetComponentsInChildren<MeshFilter>()
                    .Where(m => m.name is "Aquifer_0" or "Gas_0" or "Chimney_0").ToList();
                Assert.IsNotEmpty(sites);
                for (int room = 0; room < g.Dungeon.Rooms.Count; room++)
                {
                    var source = Encounter.SourceFor(g.Dungeon, room);
                    if (source == Encounter.RoomSource.None) continue;
                    var dir = Encounter.RoomFeatureCenter(g, room);
                    var site = sites.Single(m => math.distance(s.DirectionForTests(m.transform.position), dir) < 0.0001f);
                    Assert.AreEqual(source + "_0", site.name);
                    Assert.IsTrue(site.GetComponent<MeshRenderer>().enabled);
                    Assert.Positive(site.sharedMesh.GetIndexCount(DungeonDressing.GlowSub));
                    sites.Remove(site);
                }
                Assert.IsEmpty(sites);
                yield break;
            }
            if (capture)
            {
                Assert.That(s.PlanetSeason, Is.EqualTo(season));
                Vector4 light = terrain switch
                {
                    "labyrinth" => s.LabyrinthLightForTests,
                    "temple" => s.TempleLightForTests,
                    "space" => s.SpaceLightForTests,
                    "cave" => s.CaveGlowForTests,
                    "tower" => s.TowerLightForTests,
                    "laboratory" => s.LabLightForTests,
                    _ => s.ReefGlowForTests,
                };
                Assert.That(light.w, Is.EqualTo(polar || lab || tower || space ? g.Dungeon.CellSizeM : 1f));
                string label = (lab ? "lab" : terrain == "deep_sea" ? "deep" : terrain) + "-" + (season?.ToString() ?? "fixed");
                if (space && planet == "lava_planet") label = "space-lava";
                var frame = PlanetFrame.FromUp(g.Anchor);
                if (polar && season == Season.Spring)
                {
                    s.PreviewClimateForTests(WeatherDynamics.Resolve(new int[WeatherField.AttrCount]), new int[4]);
                    if (labyrinth) s.LabyrinthLightForTests = Vector4.zero;
                    else s.SetTempleForCapture(Vector4.zero);
                    s.CaptureEntranceForTests($"Logs/{terrain}-before.png", frame.East + frame.North, 3.4f, 1.95f);
                    s.CaptureEntranceForTests($"Logs/{terrain}-before-wide.png", frame.East - frame.North, 5.7f, 3.4f);
                    if (labyrinth) s.LabyrinthLightForTests = light;
                    else s.SetTempleForCapture(light);
                }
                if (cave || space)
                {
                    yield return CaptureInterior(s, frame, label, space);
                }
                else
                {
                    var vector = new int[WeatherField.AttrCount];
                    // Include both sides of the exotic activation threshold and a visible half-strength frame.
                    var cover = new int[4];
                    bool exhaustive = polar || tower;
                    var inputs = exhaustive ? Enumerable.Range(0, 1001) : new[] { 0, 125, 250, 375, 500, 625, 750, 800, 849, 850, 875, 900, 925, 950, 975, 999, 1000 };
                    foreach (int input in inputs)
                    {
                        vector[(int)anomaly] = input;
                        var state = WeatherDynamics.Resolve(vector);
                        s.PreviewClimateForTests(state, cover);
                        if (!exhaustive || input is 0 or 850 or 875 or 1000) yield return null;
                        float actual = labyrinth ? s.MazeExoticForTests : polar ? s.SolarFlareForTests : tower ? s.IonStormForTests :
                            lab ? s.RadDustForTests : s.SaltSprayForTests;
                        Assert.That(actual, Is.EqualTo(state.Exotic == anomaly
                            ? state.ExoticStrengthPermille * 0.001f : 0f).Within(0.001f));
                        if (input is 0 or 875 or 1000 || (exhaustive && input == 850))
                        {
                            s.CaptureEntranceForTests($"Logs/{label}-{input}.png", frame.East + frame.North, 3.4f, 1.95f);
                            s.CaptureEntranceForTests($"Logs/{label}-{input}-wide.png", frame.East - frame.North, 5.7f, 3.4f);
                        }
                    }
                }

                if (labyrinth)
                {
                    yield return LandformCaptureTests.CaptureMatrix(s, frame.East, $"Logs/{label}", anomaly, true,
                        WeatherKind.RadDust, compactMaze: true);
                    // Exercise the bounded surface shader on the same grid. Ordinary runs cannot draw Supergiant yet.
                    var grid = g.Dungeon;
                    s.MazeExtentForTests = new Vector4(grid.Width, grid.Height, 0f, 0f) * (grid.CellSizeM * 0.5f);
                    var clear = WeatherDynamics.Resolve(new int[WeatherField.AttrCount]);
                    for (int i = 0; i < 4; i++)
                    {
                        var deposits = new int[4];
                        foreach (int amount in new[] { 0, 200, 500, 800, 500, 200, 0 })
                        {
                            deposits[i] = amount;
                            s.PreviewClimateForTests(clear, deposits);
                            var ice = s.IceWeatherForTests;
                            float actual = i switch { 0 => ice.y, 1 => ice.x, 2 => ice.z, _ => s.AshCoverForTests };
                            Assert.That(actual, Is.EqualTo(amount * 0.001f).Within(0.004f));
                            if (amount == 800)
                                s.CaptureEntranceForTests($"Logs/{label}-cover-{i}.png", frame.East + frame.North, 3.4f, 1.95f);
                        }
                    }
                    s.MazeExtentForTests = Vector4.zero;
                }

                if (polar || space)
                {
                    // A regional pin is discarded if the live weather sampler still uses the outdoor biome.
                    Assert.That(s.PinRoomWeatherForTests(polar ? anomaly : WeatherKind.IonStorm), Is.EqualTo(WeatherControlResult.Applied));
                }

                s.PreviewClimateForTests(null);
                if (labyrinth) Assert.That(s.MazeExoticForTests, Is.EqualTo(1f).Within(0.001f));
                else if (polar) Assert.That(s.SolarFlareForTests, Is.EqualTo(1f).Within(0.001f));
                if (space) Assert.That(s.IonStormForTests, Is.EqualTo(1f).Within(0.001f));
                s.PlaceOnCurrentGroundForTests(g.Exit);
                yield return null;
                Assert.That(s.InteractTrialForTests(), Is.True);
                Assert.That(s.TrialInsideForTests, Is.False);
                Assert.That(s.CaveGlowForTests, Is.EqualTo(Vector4.zero));
                Assert.That(s.ReefGlowForTests, Is.EqualTo(Vector4.zero));
                Assert.That(s.LabLightForTests, Is.EqualTo(Vector4.zero));
                Assert.That(s.LabyrinthLightForTests, Is.EqualTo(Vector4.zero));
                Assert.That(s.TempleLightForTests, Is.EqualTo(Vector4.zero));
                Assert.That(s.SpaceLightForTests, Is.EqualTo(Vector4.zero));
                Assert.That(s.TowerLightForTests, Is.EqualTo(Vector4.zero));
                yield return WaitUntil(() => !s.TrialTransitPendingForTests, 30f, "surface colliders");
                yield return WaitUntil(() => s.DungeonMoodWeightForTests <= 0f, 5f, "surface lighting");
                s.CaptureGroundForTests($"Logs/{label}-exit.png", frame.East, 8f, 4f);
                Object.Destroy(s.gameObject);
                yield return null;
                yield break;
            }

            (int lamps, int lit) = s.DungeonLampsForTests;
            Assert.That(s.DungeonDressingMeshesForTests, Is.GreaterThan(0), "wall panels and ceiling");
            // REQ: planet-world.md#地城文化 — every planned wall-foot prop is drawn with a collider on first entry.
            (int indoorProps, int indoorDrawn) = s.DungeonPropsForTests;
            Assert.That(indoorProps, Is.GreaterThan(0), "wall-foot props planned");
            Assert.That(indoorDrawn, Is.EqualTo(indoorProps), "every prop drawn with a collider");
            Assert.That(lamps, Is.EqualTo(g.Dungeon.Rooms.Count + 3));
            Assert.That(lit, Is.InRange(1, 4), "only the nearest lamps light up");

            // --- Step 1: the guard elite unseals the arena -----------------------------------------------------
            foreach (int id in s.TrialInteriorUnitsForTests)
            {
                Kill(s, balance, id);
            }

            yield return WaitUntil(() => s.TrialStepForTests == TrialStep.GuardDefeated, 10f, "guard knock-out noticed");

            // --- Step 2: the arena starts the final battle -----------------------------------------------------
            yield return WaitUntil(() => !s.InCombatForTests, 60f, "battle with the dungeon wilds over");
            s.PlaceOnCurrentGroundForTests(g.RoomCenter(g.Dungeon.BossRoom));
            yield return WaitUntil(() => s.TrialStepForTests == TrialStep.FinalBattle, 20f, "arena reached");
            Assert.That(s.TrialFinalUnitsForTests.Count, Is.EqualTo(1 + spec.TrialTeamSize), "boss + master team");
            // REQ: combat-feel.md#BOSS-戰加強 — the trainer-owned dungeon boss gets the top bar, the master's bench below it.
            int barBoss = s.TrialBarBossForTests(out int bench, out int benchAlive);
            Assert.That(barBoss, Is.GreaterThanOrEqualTo(0));
            Assert.That(s.UnitForTests(barBoss).IsTrialBoss, Is.True);
            Assert.That(bench, Is.EqualTo(spec.TrialTeamSize));
            Assert.That(benchAlive, Is.EqualTo(spec.TrialTeamSize));

            float deadline = Time.realtimeSinceStartup + 90f;
            while (s.TrialStepForTests == TrialStep.FinalBattle && Time.realtimeSinceStartup < deadline)
            {
                foreach (int id in s.TrialFinalUnitsForTests)
                {
                    if (s.UnitForTests(id).Fielded && !s.UnitForTests(id).IsFainted)
                    {
                        Kill(s, balance, id);
                    }
                }

                yield return null;
            }

            Assert.That(s.TrialStepForTests, Is.EqualTo(TrialStep.Won));
            Assert.That(s.OutcomeForTests.CompletedTrials, Does.Contain(spec.Id), "first win earns the badge");
            Assert.That(s.OutcomeForTests.Captured.Any(c => c.speciesId.Length > 0 &&
                                                           db.All.OfType<CreatureDef>().First(d => d.Id == c.speciesId)
                                                               .FieldUtility == spec.Immunity),
                Is.True, "the dungeon boss is captured");

            // --- Leave through the exit pad -------------------------------------------------------------------
            yield return WaitUntil(() => !s.InCombatForTests, 30f, "trial battle over");
            s.PlaceOnCurrentGroundForTests(g.Exit);
            yield return null;
            Assert.That(s.InteractTrialForTests(), Is.True);
            Assert.That(s.TrialInsideForTests, Is.False);
            Assert.That(s.SurfaceTerrainActiveForTests, Is.True);
            yield return WaitUntil(() => !s.TrialTransitPendingForTests, 30f, "surface colliders");
            yield return WaitUntil(() => s.DungeonMoodWeightForTests <= 0f, 5f, "dungeon mood faded out");
        }

        // REQ: planet-world.md#進階地形地城 (Q-W45) — the same trial on the planet surface: the maze stands around the
        // entrance wonder, its outer door opens when the master is talked to, the final battle is fought round the wonder.
        [UnityTest]
        public IEnumerator A_volcano_crater_trial_runs_round_the_wonder_without_leaving_the_planet()
            => RunSurfaceTrial("lava_planet", CreatureStage.Adolescent, "volcano");

        [UnityTest]
        [Timeout(1800000)]
        public IEnumerator Ice_cap_follows_surface_weather()
            => RunMazeWeather("ice_cap", "ice_crystal_planet");

        [UnityTest]
        [Timeout(1800000)]
        public IEnumerator Rainforest_follows_surface_weather()
            => RunMazeWeather("rainforest", "verdant_planet");

        [UnityTest]
        [Timeout(1800000)]
        public IEnumerator Crater_follows_surface_weather()
            => RunMazeWeather("volcano", "lava_planet");

        private IEnumerator RunMazeWeather(string terrain, string defaultPlanet)
        {
            if (System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") != terrain)
            {
                yield return RunSurfaceTrial(defaultPlanet, CreatureStage.Adult, terrain, painted: true);
                yield break;
            }

            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            foreach (var type in db.All.OfType<PlanetTypeDef>().OrderByDescending(t => t.Id == "ice_crystal_planet"))
            foreach (Season? season in Seasons.ForPlanet(0, type.Id).HasValue
                ? System.Enum.GetValues(typeof(Season)).Cast<Season?>() : new Season?[] { null })
            {
                yield return RunSurfaceTrial(type.Id, CreatureStage.Adult, terrain, season, true, painted: true);
                TearDown();
                yield return null;
            }
        }

        private IEnumerator RunSurfaceTrial(string planet, CreatureStage stage, string terrain, Season? season = null,
            bool capture = false, bool painted = false)
        {
            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            var copy = new DemoCopy("zh-TW", Load<TextAsset>(Copy + "strings.json").text, Load<TextAsset>(Copy + "names.json").text,
                Load<TextAsset>(Copy + "affixes.json").text, Load<TextAsset>(Copy + "region-themes.json").text,
                Load<TextAsset>(Copy + "quest-templates.json").text, Load<TextAsset>(Copy + "boss-epithets.json").text);
            string balanceJson = Load<TextAsset>(Copy + "balance.json").text;
            CombatBalance balance = CombatBalance.FromJson(balanceJson);
            Progression progression = Progression.FromJson(balanceJson);
            var wild = new List<CreatureDef>();
            var party = new List<CreatureDef>();
            PlanetTypeDef type = null;
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c)
                {
                    (c.LineId.StartsWith("starter_") ? party : wild).Add(c);
                }
                else if (d is PlanetTypeDef t && t.Id == planet)
                {
                    type = t;
                }
            }

            party.RemoveAll(c => c.Stage != CreatureStage.Adult);
            float radius = DemoGame.RadiusFor(BossDraw.SizeFor(stage));
            RunSession s = null;
            const string Shaders = "Assets/_Project/Art/Shaders/";
            bool rainforest = terrain == "rainforest";
            bool crater = terrain == "volcano";
            float3 room = default;
            for (ulong seed = 11; seed < (painted ? 4096UL : 41UL) && s == null; seed++)
            {
                PlanetSize size = BossDraw.SizeFor(stage);
                var elements = PlanetElementDraw.Draw(seed, size, type.ElementBias);
                if (!DungeonEntrance.TryDraw(seed, size, elements, out var entrance) || entrance.Id != terrain) continue;
                var session = new GameObject("RunMaze").AddComponent<RunSession>();
                session.DryMazeFixtureForTests = painted;
                Debug.Log($"Configuring {terrain} {planet} {season} seed {seed}");
                _live.Add(session.gameObject);
                session.Configure(copy, balance, Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions"),
                    Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                    new RunSetup
                    {
                        PlanetType = type, Seed = seed, Radius = radius, BossStage = stage, Party = party, Landforms = false,
                        Season = season,
                        PartyIds = Enumerable.Range(1, party.Count).ToList(),
                        PartyExp = Enumerable.Repeat(progression.XpThreshold(60), party.Count).ToList(),
                        Progression = progression, Materials = MaterialDrops.FromJson(balanceJson),
                        EnvMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text),
                    }, wild, o => { }, Load<Shader>("Assets/_Project/Art/Shaders/ToonTerrain.shader"),
                    Load<Shader>(Shaders + "ToonOutlined.shader"),
                    capture ? Load<Shader>(Shaders + "Stars.shader") : null,
                    capture ? new SceneryShaders(Load<Shader>(Shaders + "ToonSky.shader"), Load<Shader>(Shaders + "ToonGrass.shader"),
                        Load<Shader>(Shaders + "ToonWater.shader"), Load<Shader>(Shaders + "ToonScenery.shader")) : null);
                if (session.HasTrialForTests && session.TrialIsMazeForTests && session.TrialTerrainForTests == terrain)
                {
                    if (painted)
                    {
                        var geometry = session.TrialGeometryForTests;
                        // The water renderer can occlude low rooms even on the template-free test planet.
                        float highest = 4f;
                        // The crater's only non-boss room is the crystal-covered gate.
                        int points = crater ? 16 : geometry.Dungeon.Rooms.Count;
                        for (int i = 0; i < points; i++)
                        {
                            if (!crater && i == geometry.Dungeon.BossRoom) continue;
                            float angle = 2f * math.PI * i / points;
                            float3 center = crater
                                ? geometry.LocalToDirection(new float2(math.cos(angle), math.sin(angle)) * (geometry.ArenaRadiusM * 0.70f))
                                : geometry.RoomCenter(i);
                            float altitude = session.SurfaceHeightForTests(center);
                            if (altitude <= highest) continue;
                            highest = altitude;
                            room = center;
                        }
                    }
                    if (!painted || math.lengthsq(room) > 0f)
                    {
                        season ??= Seasons.ForPlanet(seed, planet);
                        s = session;
                        break;
                    }
                }
                Object.Destroy(session.gameObject);
                yield return null;
            }

            Assert.That(s, Is.Not.Null, terrain);
            if (painted)
            {
                yield return WaitUntil(() => s.StartedForTests, 60f, "landing");
                s.SuspendCameraForTests();
                var maze = s.TrialGeometryForTests;
                if (rainforest)
                {
                    var pieces = s.TrialDressingForTests.GetComponentsInChildren<MeshCollider>();
                    int count = maze.Dungeon.Rooms.Count - 1;
                    var roots = pieces.Where(m => m.name == "ButtressRoad_0").ToArray();
                    Assert.AreEqual(count, roots.Length);
                    Assert.AreEqual(count, pieces.Count(m => m.name == "VineSpan_0"));
                    foreach (var root in roots)
                    {
                        float3 up = s.DirectionForTests(root.transform.position);
                        int id = maze.RoomAt(up);
                        Assert.AreNotEqual(maze.Dungeon.EntranceRoom, id);
                        Assert.Less(math.distance(up, Encounter.RoomFeatureCenter(maze, id)), 0.0001f);
                        Assert.Greater(root.sharedMesh.bounds.max.y, 2 * Encounter.DungeonPulseRadius);
                        Assert.IsTrue(root.GetComponent<MeshRenderer>().enabled);
                    }
                }
                var extent = s.MazeExtentForTests;
                Assert.That(extent.x, Is.EqualTo(crater ? maze.ArenaRadiusM : maze.Dungeon.Width * maze.Dungeon.CellSizeM * 0.5f));
                Assert.That(extent.y, Is.EqualTo(crater ? 0f : maze.Dungeon.Height * maze.Dungeon.CellSizeM * 0.5f));
                Debug.Log($"{terrain} maze ready {planet} {season}");
                s.PlaceOnCurrentGroundForTests(room);
                float3 toward = crater ? math.normalize(math.cross(room, maze.Anchor)) : PlanetFrame.FromUp(room).East;
                if (capture)
                {
                    s.FreezeMazeForCapture();
                    long noon = (long)(math.atan2(room.z, room.x) / (2 * math.PI) * SolarClock.DayLengthMs);
                    long delta = (noon - s.NowMsForTests) % SolarClock.DayLengthMs;
                    s.AdvanceNowMsForTests(delta < 0 ? delta + SolarClock.DayLengthMs : delta);
                    s.AimGroundForTests(toward, 6f, 4f);
                    s.SyncSkyForTests();
                }
                yield return null;
                var vector = new int[WeatherField.AttrCount];
                Assert.That(s.PlanetSeason, Is.EqualTo(season));
                int seasonCode = 1 + (int)(season ?? Season.Summer);
                Assert.That(extent.w, Is.EqualTo(crater ? -seasonCode : rainforest ? seasonCode : 0));
                var exotic = crater ? WeatherKind.VolcanicAsh : rainforest ? WeatherKind.SporeHaze : WeatherKind.DiamondDust;
                bool native = !rainforest || planet == "verdant_planet";
                float Strength() => rainforest || crater ? s.MazeExoticForTests : s.IceWeatherForTests.w;
                string prefix = crater ? "crater" : rainforest ? "rainforest" : "cap";
                string path = $"Logs/{prefix}-{planet}-{season?.ToString() ?? "fixed"}";
                foreach (int level in new[] { 0, 850, 1000 })
                {
                    if (!native && level != 0) continue;
                    vector[(int)exotic] = level;
                    var state = WeatherDynamics.Resolve(vector);
                    s.PreviewClimateForTests(state);
                    Assert.That(Strength(), Is.EqualTo(state.ExoticStrengthPermille * 0.001f).Within(0.001f));
                    if (!capture) continue;
                    if (level == 0)
                    {
                        s.MazeExtentForTests = Vector4.zero;
                        s.CaptureGroundForTests(path + "-before.png", toward, 6f, 4f);
                        s.MazeExtentForTests = extent;
                    }
                    s.CaptureGroundForTests($"{path}-{level}.png", toward, 6f, 4f);
                }
                s.PreviewClimateForTests(null);
                if (capture)
                {
                    yield return LandformCaptureTests.CaptureMatrix(s, toward, path, native ? exotic : WeatherKind.RadDust, true,
                        native ? WeatherKind.RadDust : planet == "lava_planet" ? WeatherKind.VolcanicAsh : WeatherKind.Clear,
                        !crater && native && planet == "lava_planet" ? WeatherKind.VolcanicAsh : WeatherKind.Clear, compactMaze: crater);
                    var clear = WeatherDynamics.Resolve(new int[WeatherField.AttrCount]);
                    for (int i = 0; i < 4; i++)
                    {
                        var cover = new int[4];
                        foreach (int amount in new[] { 0, 200, 500, 800, 500, 200, 0 })
                        {
                            cover[i] = amount;
                            s.PreviewClimateForTests(clear, cover);
                            float actual = i switch
                            {
                                0 => s.IceWeatherForTests.y,
                                1 => s.IceWeatherForTests.x,
                                2 => s.IceWeatherForTests.z,
                                _ => s.AshCoverForTests,
                            };
                            Assert.That(actual, Is.EqualTo(amount * 0.001f).Within(0.004f));
                            if (amount == 800)
                                s.CaptureGroundForTests($"{path}-cover-{i}.png", toward, 6f, 4f);
                        }
                    }
                }
                if (!native) yield break;
                Assert.That(s.PinRoomWeatherForTests(exotic), Is.EqualTo(WeatherControlResult.Applied));
                s.PreviewClimateForTests(null);
                Assert.That(Strength(), Is.EqualTo(1f).Within(0.001f));
                yield break;
            }
            Assert.That(s.MazeExtentForTests.x, Is.EqualTo(s.TrialGeometryForTests.ArenaRadiusM));
            Assert.That(s.TrialTerrainForTests, Is.EqualTo("volcano"));
            Assert.That(s.TrialGeometryForTests.Dungeon.IsCrater, Is.True, "the volcano is a crater, not a maze");
            yield return WaitUntil(() => s.StartedForTests, 60f, "landing");
            s.SuspendCameraForTests();
            RoomDungeonGeometry g = s.TrialGeometryForTests;
            float3 wonder = g.RoomCenter(g.Dungeon.BossRoom);
            Assert.That(s.SurfaceOffWallsForTests(wonder), Is.False, "the maze area is cleared of scatter and residents");
            Assert.That(g.Contains(s.DirectionForTests(s.PlayerPositionForTests)), Is.False, "landed outside the maze");
            // REQ: planet-world.md#進階地形地城 牆與頂的美術 — the maze walls are dressed from the start; no lamps outdoors.
            Assert.That(s.DungeonDressingMeshesForTests, Is.GreaterThan(0), "maze wall panels");
            Assert.That(s.DungeonLampsForTests.lamps, Is.EqualTo(0), "no lamps under the open sky");
            Assert.That(s.DungeonMoodWeightForTests, Is.EqualTo(0f), "no maze haze outside the maze");
            // REQ: planet-world.md#地城文化 (牆腳物件可破壞) — maze props are drawn, block creatures, and stop once destroyed.
            (int props, int drawn) = s.DungeonPropsForTests;
            Assert.That(props, Is.GreaterThan(0), "wall-foot props planned");
            Assert.That(drawn, Is.EqualTo(props), "every prop drawn with a collider");
            float3 prop = s.DungeonPropDirectionForTests(0);
            Assert.That(s.SurfaceBlockedForTests(prop, 0.2f), Is.True, "an intact prop blocks creatures");
            s.DestroyObjectForTests(WorldObjects.DungeonPropIdBase);
            Assert.That(s.SurfaceBlockedForTests(prop, 0.2f), Is.False, "a destroyed prop no longer blocks");

            // --- The outer door opens only once the master has spoken -------------------------------------------
            Assert.That(s.SurfaceBlockedForTests(g.OuterGate, 0.5f), Is.True, "outer door sealed before the talk");
            s.PlaceOnCurrentGroundForTests(s.TrialMasterDirectionForTests);
            yield return null;
            yield return WaitUntil(() => !s.InCombatForTests, 30f, "quiet at the door");
            Assert.That(s.InteractTrialForTests(), Is.True);
            Assert.That(s.TrialStepForTests, Is.EqualTo(TrialStep.Guided));
            Assert.That(s.TrialInsideForTests, Is.False, "no scene swap for a surface maze");
            Assert.That(s.SurfaceTerrainActiveForTests, Is.True);
            // REQ: planet-world.md#進階地形地城 (Q-W53 ④A) — one opening; the guard waits just inside it, nothing else is sealed.
            Assert.That(s.SurfaceBlockedForTests(g.OuterGate, 0.5f), Is.False, "the opening is open");

            // --- Guard elite, then the arena round the wonder ------------------------------------------------
            foreach (int id in s.TrialInteriorUnitsForTests)
            {
                Kill(s, balance, id);
            }

            yield return WaitUntil(() => s.TrialStepForTests == TrialStep.GuardDefeated, 10f, "guard knock-out noticed");
            Assert.That(s.SurfaceBlockedForTests(g.ArenaGate, 0.5f), Is.False, "arena unsealed");
            yield return WaitUntil(() => !s.InCombatForTests, 60f, "battle with the maze wilds over");
            s.PlaceOnCurrentGroundForTests(g.SpawnPoint(g.Dungeon.BossRoom, 4));
            yield return WaitUntil(() => s.TrialStepForTests == TrialStep.FinalBattle, 20f, "arena reached");
            yield return WaitUntil(() => s.DungeonMoodWeightForTests >= 1f, 5f, "maze haze faded in inside the maze");
            foreach (int id in s.TrialFinalUnitsForTests)
            {
                Assert.That(math.distance(s.DirectionForTests(s.UnitForTests(id).Position), wonder) * radius,
                    Is.GreaterThan(5f), "nobody spawns inside the wonder");
            }

            float deadline = Time.realtimeSinceStartup + 90f;
            while (s.TrialStepForTests == TrialStep.FinalBattle && Time.realtimeSinceStartup < deadline)
            {
                foreach (int id in s.TrialFinalUnitsForTests)
                {
                    if (s.UnitForTests(id).Fielded && !s.UnitForTests(id).IsFainted)
                    {
                        Kill(s, balance, id);
                    }
                }

                yield return null;
            }

            Assert.That(s.TrialStepForTests, Is.EqualTo(TrialStep.Won));
            Assert.That(s.OutcomeForTests.CompletedTrials, Does.Contain("volcano"));
            Assert.That(s.OutcomeForTests.Captured.Any(c =>
                    db.All.OfType<CreatureDef>().First(d => d.Id == c.speciesId).FieldUtility == FieldUtility.ImmuneVolcano),
                Is.True, "the maze boss is captured");
        }

        private static IEnumerator WaitUntil(System.Func<bool> condition, float seconds, string what)
        {
            float deadline = Time.realtimeSinceStartup + seconds;
            while (!condition() && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(condition(), Is.True, what + " within " + seconds + " s");
        }

        // Same overwhelming hit as RunSessionProgressionTests.Kill: max power in each element until the unit faints.
        private static void Kill(RunSession s, CombatBalance balance, int unitId)
        {
            long now = s.NowMsForTests;
            var mastery = new int[10];
            for (int i = 0; i < mastery.Length; i++)
            {
                mastery[i] = DamageModel.MaxMasteryPercent;
            }

            Pcg32 rng = new Pcg32(99UL, 'T');
            for (int e = 0; e < 10 && !s.UnitForTests(unitId).IsFainted; e++)
            {
                var attacker = new Combatant(balance.Stats, balance.Effects, new CreatureStats(0, 0, 10000, 10000, 0, 0),
                    mastery, new int[10], new EffectBook(), 1);
                var move = new CastMove("test_nuke", (Element)e, MoveKind.Damage, DamageModel.MaxPower, 100, 0, false, default, 0);
                Assert.That(attacker.BeginCast(0, move, now, out CastContext cast), Is.EqualTo(CastResult.Accepted));
                for (int hit = 0; hit < 64 && !s.UnitForTests(unitId).IsFainted; hit++)
                {
                    s.ReceiveHostileForTests(unitId, cast, ref rng);
                }
            }

            Assert.That(s.UnitForTests(unitId).IsFainted, Is.True, "unit " + unitId + " taken to 0 HP");
        }
    }
}
#endif
