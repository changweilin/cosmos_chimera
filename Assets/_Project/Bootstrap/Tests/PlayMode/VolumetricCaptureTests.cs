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
    // P1-14 visual proof (vision.md#美術投資 第 4 項): height fog and light shafts on real planets, at each time of day,
    // in several weathers and at each quality tier (Logs/volfog-<planet>-<shot>.png). Weather shots force the fog
    // medium only: rain streaks, storm dimming and the rule-layer visibility of that weather are not forced, the
    // linear fog is set by hand to roughly that weather's view range.
    public sealed class VolumetricCaptureTests
    {
        private const string Copy = "Assets/_Project/Data/Copy/";
        private const string Shaders = "Assets/_Project/Art/Shaders/";
        private const float RadiusM = 640f;
        private const CreatureStage Stage = CreatureStage.Adult;

        private enum Sun { Dawn, Day, Dusk, Night }

        private static T Load<T>(string path) where T : Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(a, Is.Not.Null, path);
            return a;
        }

        [UnityTest]
        [Timeout(2400000)]
        public IEnumerator Capture_fog_and_shafts_when_requested()
        {
            if (System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") != "1")
            {
                Assert.Ignore("visual proof only: set COSMIMERA_CAPTURE=1 and run without -nographics");
            }

            var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            var wild = new List<CreatureDef>();
            var party = new List<CreatureDef>();
            var types = new Dictionary<string, PlanetTypeDef>();
            foreach (GameDef d in db.All)
            {
                if (d is CreatureDef c) (c.LineId.StartsWith("starter_") ? party : wild).Add(c);
                else if (d is PlanetTypeDef t) types[t.Id] = t;
            }

            party.RemoveAll(c => c.Stage != CreatureStage.Adult);
            string balanceJson = Load<TextAsset>(Copy + "balance.json").text;
            Progression progression = Progression.FromJson(balanceJson);
            var copy = new DemoCopy("zh-TW", Load<TextAsset>(Copy + "strings.json").text, Load<TextAsset>(Copy + "names.json").text,
                Load<TextAsset>(Copy + "affixes.json").text, Load<TextAsset>(Copy + "region-themes.json").text,
                Load<TextAsset>(Copy + "quest-templates.json").text, Load<TextAsset>(Copy + "boss-epithets.json").text);
            var config = new PlanetConfig(RadiusM, float3.zero);
            string envDir = System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE_DIR");
            string logs = string.IsNullOrWhiteSpace(envDir)
                ? System.IO.Path.Combine(Application.dataPath, "..", "Logs")
                : System.IO.Path.IsPathRooted(envDir) ? envDir : System.IO.Path.Combine(Application.dataPath, "..", envDir);
            System.IO.Directory.CreateDirectory(logs);

            foreach (string typeId in new[] { "verdant_planet", "mineral_planet", "ice_crystal_planet" })
            {
                PlanetTypeDef type = types[typeId];
                // The verdant shots stand in a forest (trunks and crowns cut the shafts); the others where they land.
                ulong seed = 1;
                float3 forest = default;
                if (typeId == "verdant_planet")
                {
                    seed = 0;
                    for (ulong s = 1; s <= 80 && seed == 0; s++)
                    {
                        using PlanetTemplates t = TemplatePlanner.Build(config, s, type.TerrainTags, BossDraw.SizeFor(Stage));
                        for (int i = 0; i < t.StampIds.Count; i++)
                        {
                            TemplateStamp stamp = t.View.Stamp(i);
                            if (LandformSynth.KindOf(t.StampIds[i]) == "forest" && math.abs(stamp.Center.y) < 0.5f &&
                                !t.View.IsSea(stamp.Center))
                            {
                                seed = s;
                                forest = stamp.Center;
                                break;
                            }
                        }
                    }

                    Assert.That(seed, Is.Not.EqualTo(0UL), "no temperate forest stamp in 80 seeds");
                }

                var session = new GameObject("Run").AddComponent<RunSession>();
                session.Configure(copy, CombatBalance.FromJson(balanceJson),
                    Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions"),
                    Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                    new RunSetup
                    {
                        PlanetType = type, Seed = seed, Season = Season.Summer, Radius = RadiusM, BossStage = Stage, Party = party,
                        PartyIds = Enumerable.Range(1, party.Count).ToList(),
                        PartyExp = Enumerable.Repeat(progression.XpThreshold(progression.StarterLevel), party.Count).ToList(),
                        Progression = progression, Materials = MaterialDrops.FromJson(balanceJson),
                        EnvMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text),
                    }, wild, _ => { }, Load<Shader>(Shaders + "ToonTerrain.shader"), Load<Shader>(Shaders + "ToonOutlined.shader"),
                    Load<Shader>(Shaders + "Stars.shader"),
                    new SceneryShaders(Load<Shader>(Shaders + "ToonSky.shader"), Load<Shader>(Shaders + "ToonGrass.shader"),
                        Load<Shader>(Shaders + "ToonWater.shader"), Load<Shader>(Shaders + "ToonScenery.shader")));

                float deadline = Time.realtimeSinceStartup + 60f;
                while (!session.StartedForTests && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(session.StartedForTests, Is.True);
                session.SuspendCameraForTests();
                if (typeId == "verdant_planet") yield return Travel(session, forest);
                // The suspended rig still has a CinemachineBrain that pulls the camera back to the landing site every
                // frame, where the atmosphere would then measure its sun; the shots place the camera themselves.
                foreach (Behaviour b in Object.FindObjectsByType<Behaviour>(FindObjectsSortMode.None))
                {
                    if (b.GetType().Name == "CinemachineBrain") b.enabled = false;
                }

                yield return Settle(session);

                AtmosphereDriver atmosphere = session.AtmosphereForTests;
                atmosphere.VolumetricTier = VolumetricTier.Pc;
                string name = "volfog-" + typeId.Replace("_planet", "");
                if (typeId == "verdant_planet")
                {
                    foreach (Sun sun in new[] { Sun.Dawn, Sun.Day, Sun.Dusk, Sun.Night })
                    {
                        yield return SetSun(session, sun);
                        yield return Shoot(session, logs, name + "-" + sun.ToString().ToLowerInvariant());
                    }

                    // Q-V17: the mother planet's moon (the cradle star) and, from the cradle star, the mother planet.
                    atmosphere.SetSkyBody(SkyBody.CradleMoon, default);
                    float3 moon = default;
                    yield return MoonNight(session, SkyBody.CradleMoon, default, d => moon = d);
                    yield return ShootSky(session, logs, name + "-moon-cradle", moon);
                    float3 here = session.DirectionForTests(session.PlayerPositionForTests);
                    float3 east = math.normalize(math.cross(new float3(0f, 1f, 0f), here));
                    float3 mother = math.normalize(here * math.sin(math.radians(11f)) + east * math.cos(math.radians(11f)));
                    atmosphere.SetSkyBody(SkyBody.MotherPlanet, mother);
                    yield return MoonNight(session, SkyBody.MotherPlanet, mother, _ => { });
                    yield return ShootSky(session, logs, name + "-moon-mother", mother);
                    // Q-A39: a star-sea planet's two rocky moons (the first seed that rolls two), shot from the key moon.
                    MoonOrbit[] rocky = null;
                    for (ulong moonSeed = 1; rocky == null; moonSeed++)
                    {
                        MoonOrbit[] m = SkyMoon.RockyMoons(moonSeed);
                        if (m.Length == 2) rocky = m;
                    }

                    atmosphere.SetRockyMoons(rocky);
                    float3 key = default;
                    yield return MoonNight(session, SkyBody.RockyMoon, d => SkyMoon.Direction(rocky[0], d),
                        rocky[0].MonthDays, d => key = d);
                    yield return ShootSky(session, logs, name + "-moon-rocky", key);
                    float3 other = SkyMoon.Direction(rocky[1], session.NowMsForTests / (double)SolarClock.DayLengthMs);
                    if (math.dot(session.DirectionForTests(session.PlayerPositionForTests), other) > 0.05f)
                        yield return ShootSky(session, logs, name + "-moon-rocky-second", other);
                    atmosphere.SetSkyBody(SkyBody.None, default);

                    // Quality tiers and the toon-banded option, all at dawn where the shafts are longest.
                    yield return SetSun(session, Sun.Dawn);
                    atmosphere.VolumetricTier = VolumetricTier.Deck;
                    yield return Frames(4);
                    yield return Shoot(session, logs, name + "-dawn-tier-deck");
                    atmosphere.VolumetricTier = VolumetricTier.Off;
                    yield return Frames(4);
                    yield return Shoot(session, logs, name + "-dawn-tier-off");
                    atmosphere.VolumetricTier = VolumetricTier.Pc;
                    atmosphere.ShaftBands = 3f;
                    yield return Frames(4);
                    yield return Shoot(session, logs, name + "-dawn-banded");
                    atmosphere.ShaftBands = 0f;

                    yield return Weather(session, FogMedium.FromStrengths(0.7f, 0f, 0f, 0f, 0f, WeatherKind.Clear, 0f), Sun.Dawn);
                    yield return Shoot(session, logs, name + "-fog-dawn", 15f, 110f);
                    yield return Weather(session, FogMedium.FromStrengths(0.7f, 0f, 0f, 0f, 0f, WeatherKind.Clear, 0f), Sun.Day);
                    yield return Shoot(session, logs, name + "-fog-day", 15f, 110f);
                    yield return Weather(session, FogMedium.FromStrengths(0f, 0.9f, 0f, 0f, 0f, WeatherKind.Clear, 0f), Sun.Day);
                    yield return Shoot(session, logs, name + "-rain-day", 25f, 160f);
                    yield return Weather(session, FogMedium.FromStrengths(0f, 0f, 0f, 0f, 0f, WeatherKind.SporeHaze, 0.8f), Sun.Day);
                    yield return Shoot(session, logs, name + "-spores-day", 15f, 90f);
                }
                else if (typeId == "mineral_planet")
                {
                    yield return SetSun(session, Sun.Day);
                    yield return Shoot(session, logs, name + "-day");
                    yield return SetSun(session, Sun.Dusk);
                    yield return Shoot(session, logs, name + "-dusk");
                    yield return Weather(session, FogMedium.FromStrengths(0f, 0f, 0f, 0.8f, 0f, WeatherKind.Clear, 0f), Sun.Day);
                    yield return Shoot(session, logs, name + "-sand-day", 15f, 90f);
                    yield return Weather(session, FogMedium.FromStrengths(0f, 0f, 0f, 0f, 0.8f, WeatherKind.Clear, 0f), Sun.Dusk);
                    yield return Shoot(session, logs, name + "-ash-dusk", 15f, 100f);
                }
                else
                {
                    yield return SetSun(session, Sun.Dawn);
                    yield return Shoot(session, logs, name + "-dawn");
                    yield return Weather(session, FogMedium.FromStrengths(0f, 0f, 0f, 0f, 0f, WeatherKind.DiamondDust, 0.8f), Sun.Dawn);
                    yield return Shoot(session, logs, name + "-diamond-dust-dawn", 20f, 140f);
                    yield return Weather(session, FogMedium.FromStrengths(0f, 0f, 0.8f, 0f, 0f, WeatherKind.Clear, 0f), Sun.Day);
                    yield return Shoot(session, logs, name + "-snow-day", 20f, 120f);
                }

                session.FogMediumForTests = null;
                Object.Destroy(session.gameObject);
                yield return null;
                yield return null;
            }
        }

        private static IEnumerator Travel(RunSession session, float3 dir)
        {
            // 40° at a time about the great-circle axis: the motor's contract allows less than 90° per physics step.
            float3 cur = session.DirectionForTests(session.PlayerPositionForTests);
            for (int h = 0; h < 8 && math.dot(cur, dir) < 0.9999f; h++)
            {
                float angle = math.acos(math.clamp(math.dot(cur, dir), -1f, 1f));
                if (angle <= math.radians(40f))
                {
                    cur = dir;
                }
                else
                {
                    float3 axis = math.cross(cur, dir);
                    if (math.lengthsq(axis) < 1e-6f)
                    {
                        axis = math.cross(cur, math.abs(cur.y) < 0.9f ? new float3(0f, 1f, 0f) : new float3(1f, 0f, 0f));
                    }

                    cur = math.normalize(math.mul(quaternion.AxisAngle(math.normalize(axis), math.radians(40f)), cur));
                }

                session.PlaceCharacterForTests(cur);
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
            }
        }

        private static IEnumerator Settle(RunSession session)
        {
            yield return Frames(20);
            float deadline = Time.realtimeSinceStartup + 30f;
            while (!session.TerrainSettledForTests && Time.realtimeSinceStartup < deadline) yield return null;
            yield return Frames(60);
        }

        private static IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++) yield return null;
        }

        // AtmosphereDriver's sun: angle = 2π · simMs / day, toward (cos, 0, sin). Find the angle for the wanted sun at
        // the player and advance the clock to it (forward only).
        private static IEnumerator SetSun(RunSession session, Sun sun)
        {
            float3 up = session.DirectionForTests(session.PlayerPositionForTests);
            float target = math.sin(math.radians(10f));
            float best = 0f, bestScore = float.MaxValue;
            for (int i = 0; i < 1440; i++)
            {
                float a = i * (2f * math.PI / 1440f);
                float e = up.x * math.cos(a) + up.z * math.sin(a);
                float rising = -up.x * math.sin(a) + up.z * math.cos(a);
                float score = sun switch
                {
                    Sun.Day => -e,
                    Sun.Night => e,
                    Sun.Dawn => rising > 0f ? math.abs(e - target) : float.MaxValue,
                    _ => rising < 0f ? math.abs(e - target) : float.MaxValue,
                };
                if (score < bestScore)
                {
                    bestScore = score;
                    best = a;
                }
            }

            double day = SolarClock.DayLengthMs;
            double now = session.NowMsForTests % day;
            double want = best / (2.0 * math.PI) * day;
            long delta = (long)((want - now + day) % day);
            session.AdvanceNowMsForTests(delta);
            // The run ticks on real time (50 ms steps): batchmode frames are faster than that, so wait for a few
            // ticks to carry the new clock and the forced medium into the atmosphere.
            yield return new WaitForSeconds(0.4f);
            yield return Frames(5);
        }

        // Forward to the first night (sun ≥ 20° down) with the body 8–12° up and at least three-quarters lit.
        private static IEnumerator MoonNight(RunSession session, SkyBody body, float3 fixedDir, System.Action<float3> found) =>
            MoonNight(session, body, d => SkyMoon.Direction(body, d, fixedDir), SkyMoon.MonthDays, found);

        private static IEnumerator MoonNight(RunSession session, SkyBody body, System.Func<double, float3> toward,
            float monthDays, System.Action<float3> found)
        {
            float3 up = session.DirectionForTests(session.PlayerPositionForTests);
            long now = session.NowMsForTests, step = 2000;
            for (long t = now + step; t < now + (long)(2.0 * monthDays * SolarClock.DayLengthMs); t += step)
            {
                double days = t / (double)SolarClock.DayLengthMs;
                float a = (float)((days - math.floor(days)) * 2.0 * math.PI);
                var toSun = new float3(math.cos(a), 0f, math.sin(a));
                float3 m = toward(days);
                float me = math.dot(up, m);
                if (math.dot(up, toSun) < -0.34f && me > 0.14f && me < 0.21f && SkyMoon.LitFraction(m, toSun) > 0.75f)
                {
                    session.AdvanceNowMsForTests(t - now);
                    found(m);
                    yield return new WaitForSeconds(0.4f);
                    yield return Frames(5);
                    Debug.Log($"VOLFOG-MOON {body} elev={math.degrees(math.asin(me)):F0} lit={SkyMoon.LitFraction(m, toSun):F2} light={session.AtmosphereForTests.MoonLight:F2}");
                    yield break;
                }
            }

            Assert.Fail($"no moonlit night for {body} in two months");
        }

        private static IEnumerator ShootSky(RunSession session, string logs, string name, float3 toward)
        {
            string path = System.IO.Path.Combine(logs, name + ".png");
            session.CaptureSkyForTests(path, toward, 12f);
            yield return Frames(3);
            session.CaptureSkyForTests(path, toward, 12f);
        }

        private static IEnumerator Weather(RunSession session, FogMedium medium, Sun sun)
        {
            session.FogMediumForTests = medium;
            yield return SetSun(session, sun);
        }

        // Camera behind and above the player looking toward the sun, so trees and ridges stand against the backlit air.
        private static IEnumerator Shoot(RunSession session, string logs, string name, float fogStartM = -1f, float fogEndM = -1f,
            float3 look = default)
        {
            if (fogEndM > 0f)
            {
                RenderSettings.fogStartDistance = fogStartM;
                RenderSettings.fogEndDistance = fogEndM;
            }

            float3 up = session.DirectionForTests(session.PlayerPositionForTests);
            float angle = (float)(session.NowMsForTests % SolarClock.DayLengthMs / (double)SolarClock.DayLengthMs * 2.0 * math.PI);
            var toSun = new float3(math.cos(angle), 0f, math.sin(angle));
            foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l.type == LightType.Directional)
                {
                    Debug.Log($"VOLFOG-SUN {l.name} e={math.dot(up, -(float3)l.transform.forward):F2} now={session.NowMsForTests}");
                }
            }
            float3 flat = toSun - math.dot(toSun, up) * up;
            if (math.lengthsq(flat) < 1e-4f) flat = math.cross(up, new float3(0f, 1f, 0f));
            // Slightly off the sun's bearing: straight into it the disc fills the middle of the frame.
            float3 east = math.normalize(math.cross(up, math.normalize(flat)));
            float3 toward = math.normalize(math.normalize(flat) + 0.35f * east);
            if (math.lengthsq(look) > 0f) toward = look;
            // Twice: the atmosphere colours the sky and fog from where the camera stood at the last LateUpdate, so the
            // first render after a move carries the previous spot's sky.
            string path = System.IO.Path.Combine(logs, name + ".png");
            session.CaptureGroundForTests(path, toward, 14f, 5f);
            yield return Frames(3);
            session.CaptureGroundForTests(path, toward, 14f, 5f);
            Debug.Log($"VOLFOG {name}: sunElevDeg={math.degrees(math.asin(math.clamp(math.dot(up, toSun), -1f, 1f))):F0} tier={session.AtmosphereForTests.VolumetricTier} shafts={session.AtmosphereForTests.DrawingShafts}");
        }
    }
}
#endif
