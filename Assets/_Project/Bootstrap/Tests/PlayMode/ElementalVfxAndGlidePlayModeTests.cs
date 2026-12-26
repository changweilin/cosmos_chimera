#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Combat;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.Player;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class ElementalVfxAndGlidePlayModeTests
    {
        private GameObject _root;
        private PlanetConfig _planet;

        [SetUp]
        public void SetUp()
        {
            _planet = new PlanetConfig(640f, float3.zero);
            _root = new GameObject("ElementalVfxTestRoot");
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null)
            {
                Object.Destroy(_root);
            }
        }

        private static void CapturePoolMotion(Camera camera, float3 feet, PlanetFrame frame)
        {
            var table = AssetDatabase.LoadAssetAtPath<CharacterModelTable>(CharacterModelTableBuilder.TableAssetPath);
            var body = new GameObject("Pool pose");
            try
            {
                body.transform.SetPositionAndRotation(feet, Quaternion.LookRotation(frame.North, frame.Up));
                var model = Object.Instantiate(table.FindPrefab("chr_amemori_sumiha"), body.transform, false);
                foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>()) renderer.enabled = false;
                var animator = model.GetComponentInChildren<Animator>();
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var motor = body.AddComponent<SphericalCharacter>();
                motor.enabled = false;
                body.AddComponent<CharacterAnimatorDriver>().Configure(motor, animator);
                animator.SetBool("IsGrounded", true);
                animator.SetFloat("Speed", 6f);
                Vector3 previous = default;
                for (int i = 0; i < 2; i++)
                {
                    for (int j = 0; j < (i == 0 ? 12 : 6); j++) animator.Update(1f / 30f);
                    body.SendMessage("LateUpdate");
                    Assert.That(Shader.GetGlobalFloat("_CosmiPoolPoseValid"), Is.EqualTo(1f));
                    Vector3 hand = Shader.GetGlobalVectorArray("_CosmiPoolPose")[5];
                    if (i > 0) Assert.That(Vector3.Distance(hand, previous), Is.GreaterThan(0.01f));
                    previous = hand;
                    ScatterFieldTests.Shoot(camera, $"Logs/front-pools-stride-{i}.png");
                }
            }
            finally
            {
                Object.DestroyImmediate(body);
            }
        }

        [Test]
        public void Snow_drifts_downwind_without_tilting_the_emission_plane()
        {
            var frame = PlanetFrame.FromUp(new float3(1f, 0f, 0f));
            var view = new LocalWeatherView(_root.transform);
            try
            {
                var snow = _root.transform.Find("Local weather/Snow").GetComponent<ParticleSystem>();
                var vec = new int[WeatherField.AttrCount];
                vec[(int)WeatherAttr.Clouds] = vec[(int)WeatherAttr.Snow] = 950;
                foreach (int wind in new[] { 850, 0 })
                {
                    vec[(int)WeatherAttr.Wind] = wind;
                    view.Apply(_planet.ToWorld(frame.Up, 0f), frame, WeatherDynamics.Resolve(vec),
                        false, frame.North, 0.8f, false, false);
                    Assert.That(snow.isEmitting, Is.True);
                    Assert.That(Vector3.Dot(snow.transform.forward, -frame.Up), Is.GreaterThan(0.999f));
                    var velocity = snow.velocityOverLifetime;
                    Assert.That(velocity.enabled, Is.True);
                    Assert.That(velocity.space, Is.EqualTo(ParticleSystemSimulationSpace.Local));
                    float drift = Vector3.Dot(snow.transform.right, frame.North) * velocity.x.constant;
                    if (wind == 0) Assert.That(drift, Is.Zero);
                    else Assert.That(drift, Is.Positive);
                }
            }
            finally
            {
                view.Dispose();
            }
        }

        [UnityTest]
        public IEnumerator Capture_element_surfaces_in_weather_when_requested()
        {
            if (System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") != "elements")
                Assert.Ignore("Set COSMIMERA_CAPTURE=elements with graphics enabled.");

            var frame = PlanetFrame.FromUp(new float3(1f, 0f, 0f));
            float3 origin = _planet.ToWorld(frame.Up, PlanetLook.SeaLevelM);
            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.transform.SetParent(_root.transform, false);
            camera.transform.position = origin + frame.Up * 4f - new float3(0f, 0f, 12f);
            camera.transform.LookAt(origin + frame.Up * 1.9f, frame.Up);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.transform.SetParent(_root.transform, false);
            sun.type = LightType.Directional;
            var atmosphere = _root.AddComponent<AtmosphereDriver>();
            atmosphere.Configure(camera, sun, _planet, PlanetFrame.NorthPole, PlanetLook.Sky("verdant_planet"), 360f, 4f);
            atmosphere.SolarTimeForTests = 77000L;
            atmosphere.VolumetricTier = VolumetricTier.Pc;
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.SetParent(_root.transform, false);
            ground.transform.SetPositionAndRotation(origin - frame.Up * 0.26f, quaternion.LookRotationSafe(frame.North, frame.Up));
            ground.transform.localScale = Vector3.one * 30f;
            var groundMat = PlanetLook.SceneryMaterial(Shader.Find("Cosmimera/ToonScenery"),
                new Color(0.26f, 0.46f, 0.38f), Color.white, 0f, 0f, 0f, 0f);
            ground.GetComponent<Renderer>().sharedMaterial = groundMat;
            _root.AddComponent<SkyDome>().Configure(_planet, Shader.Find("Cosmimera/ToonSky"));

            var chem = new ChemistryEngine();
            chem.TryFreezeWater(in _planet, math.normalize(origin + frame.North * 5f), 2.3f, 8000L);
            chem.RefreshUpdraft(1L, frame.Up, 3f, 8000L);
            chem.TrySpawnPuddle(in _planet, math.normalize(origin - frame.North * 5f), 2.3f, 8000L);
            var view = new ChemistryView(_root.transform);
            var weather = new LocalWeatherView(_root.transform);
            var previous = Shader.GetGlobalVector("_CosmiWeatherActive");
            try
            {
                foreach (long time in new[] { 0L, 500L })
                    view.Sync(chem.ActiveIceBridges, chem.ActiveUpdrafts, chem.ActiveWaterPuddles,
                        chem.ActiveSteamClouds, chem.ActiveConductionArcs, chem.ActiveRefractionBeams,
                        chem.ActiveReactionBursts, default, _planet, _ => PlanetLook.SeaLevelM, frame.North, false, time, 0.05f);

                foreach (var kind in new[] { WeatherAttr.Clouds, WeatherAttr.Rain, WeatherAttr.Snow })
                {
                    int[] vec = new int[WeatherField.AttrCount];
                    vec[(int)kind] = 950;
                    vec[(int)WeatherAttr.Clouds] = kind == WeatherAttr.Clouds ? 460 : 915;
                    var state = WeatherDynamics.Resolve(vec);
                    atmosphere.SetWeather(vec[(int)WeatherAttr.Clouds] / 1000f, 0.3f);
                    atmosphere.SetStorm(state.RainPermille / 1000f, 0f);
                    Shader.SetGlobalVector("_CosmiWeatherActive", new Vector4(state.RainPermille, state.SnowPermille, 0, 0) / 1000f);
                    weather.Apply(origin, frame, state, false, frame.North, 0.3f, false, false);
                    if (kind == WeatherAttr.Rain)
                    {
                        float before = Shader.GetGlobalVector("_CosmiCloud").x;
                        yield return new WaitForSeconds(0.2f);
                        float during = Shader.GetGlobalVector("_CosmiCloud").x;
                        Assert.That(during, Is.GreaterThan(before).And.LessThan(0.915f));
                        ScatterFieldTests.Shoot(camera, "Logs/front-arriving.png");
                    }
                    yield return new WaitForSeconds(2.5f);
                    if (kind != WeatherAttr.Clouds)
                    {
                        var layer = _root.transform.Find("Local weather/" + kind).GetComponent<ParticleSystem>();
                        Debug.Log($"Layer {kind}: {layer.particleCount} {layer.GetComponent<Renderer>().bounds} {layer.isPlaying}");
                        Assert.That(layer.particleCount, Is.GreaterThan(0));
                    }
                    ScatterFieldTests.Shoot(camera, $"Logs/elements-{kind}.png");
                    if (kind == WeatherAttr.Snow) continue;
                    camera.transform.LookAt(origin + frame.Up * 9f, frame.Up);
                    ScatterFieldTests.Shoot(camera, $"Logs/front-{kind}.png");
                    if (kind == WeatherAttr.Rain)
                    {
                        Assert.That(Shader.GetGlobalFloat("_CosmiAfterRain"), Is.Zero);
                        var wetGround = PlanetLook.TerrainMaterial(Shader.Find("Cosmimera/ToonTerrain"),
                            "verdant_planet", _planet, 30f);
                        Vector4 deposits = Shader.GetGlobalVector("_CosmiSceneryWeather");
                        Vector3 eye = camera.transform.position;
                        Vector3 floor = ground.transform.position;
                        try
                        {
                            ground.GetComponent<Renderer>().sharedMaterial = wetGround;
                            weather.Apply(origin, frame, default, false, frame.North, 0f, false, false);
                            Shader.SetGlobalVector("_CosmiWeatherActive", Vector4.zero);
                            Shader.SetGlobalVector("_CosmiSceneryWeather", new Vector4(0f, 1f, 0f, 0f));
                            atmosphere.SetWeather(0.42f, 0.5f);
                            atmosphere.SetStorm(0f, 0f);
                            // Look away from the chemistry props so their particles cannot mask the reflections.
                            float3 clearing = origin + frame.Up * 3f + new float3(0f, 0f, -34f);
                            ground.transform.position = clearing;
                            camera.transform.position = clearing + frame.Up * 2f + new float3(0f, 0f, 12f);
                            camera.transform.LookAt(clearing + frame.Up * 3.5f, frame.Up);
                            yield return new WaitForSeconds(1.8f);
                            Assert.That(Shader.GetGlobalFloat("_CosmiAfterRain"), Is.InRange(0.5f, 1f));
                            ScatterFieldTests.Shoot(camera, "Logs/front-clearing.png");
                            camera.transform.LookAt(clearing - frame.Up * 1.5f, frame.Up);
                            ScatterFieldTests.Shoot(camera, "Logs/front-pools.png");
                            // Isolate the two reflection inputs at fixed camera/time without
                            // casting geometry shadows onto the same pixels.
                            var forest = new ForestFloor(Season.Summer);
                            Vector4 previousPlayer = Shader.GetGlobalVector("_CosmiPlayer");
                            Vector4 previousWind = Shader.GetGlobalVector("_CosmiWind");
                            try
                            {
                                camera.transform.position = clearing + frame.Up * 2.8f + new float3(0f, 0f, 6.5f);
                                camera.transform.LookAt(clearing + new float3(0f, 0f, 1.2f), frame.Up);
                                Shader.SetGlobalVector("_CosmiPlayer", Vector4.zero);
                                ScatterFieldTests.Shoot(camera, "Logs/front-pools-sky.png");
                                float3 feet = clearing + new float3(0f, 0f, 2.8f);
                                Shader.SetGlobalVector("_CosmiPlayer", new Vector4(feet.x, feet.y, feet.z, 0.9f));
                                ScatterFieldTests.Shoot(camera, "Logs/front-pools-player.png");
                                CapturePoolMotion(camera, feet, frame);
                                forest.Add(1, clearing + new float3(0f, 1.8f, 1.3f), ScatterShape.Tree, 4f, false);
                                forest.Refresh(clearing, in _planet);
                                Shader.SetGlobalVector("_CosmiWind", Vector4.zero);
                                ScatterFieldTests.Shoot(camera, "Logs/front-pools-forest.png");
                                Shader.SetGlobalVector("_CosmiWind", new Vector4(1f, 0.33f, 9f, 1.57f));
                                ScatterFieldTests.Shoot(camera, "Logs/front-pools-gust.png");
                            }
                            finally
                            {
                                forest.Release();
                                Shader.SetGlobalVector("_CosmiWind", previousWind);
                                Shader.SetGlobalVector("_CosmiPlayer", previousPlayer);
                                camera.transform.position = clearing + frame.Up * 2f + new float3(0f, 0f, 12f);
                                camera.transform.LookAt(clearing - frame.Up * 1.5f, frame.Up);
                            }
                            Shader.SetGlobalVector("_CosmiSceneryWeather", Vector4.zero);
                            ScatterFieldTests.Shoot(camera, "Logs/front-dry.png");
                        }
                        finally
                        {
                            camera.transform.position = eye;
                            ground.transform.position = floor;
                            ground.GetComponent<Renderer>().sharedMaterial = groundMat;
                            Shader.SetGlobalVector("_CosmiSceneryWeather", deposits);
                            Object.Destroy(wetGround);
                        }
                    }
                    if (kind == WeatherAttr.Clouds)
                    {
                        float phase = Shader.GetGlobalVector("_CosmiSkyMotion").x;
                        atmosphere.SetWeather(0.46f, 3f);
                        yield return null;
                        float delta = Shader.GetGlobalVector("_CosmiSkyMotion").x - phase;
                        Assert.That(delta, Is.InRange(0f, 0.042f * Time.maximumDeltaTime + 0.0001f));
                        atmosphere.SolarTimeForTests = 36000L;
                        foreach (var tier in new[] { VolumetricTier.Pc, VolumetricTier.Deck, VolumetricTier.Off })
                        {
                            atmosphere.VolumetricTier = tier;
                            yield return null;
                            Assert.That(Shader.GetGlobalVector("_CosmiSkyMotion").z,
                                Is.EqualTo(tier == VolumetricTier.Pc ? 6f : tier == VolumetricTier.Deck ? 3f : 0f));
                            ScatterFieldTests.Shoot(camera, $"Logs/front-day-{tier}.png");
                        }
                        atmosphere.VolumetricTier = VolumetricTier.Pc;
                        atmosphere.SolarTimeForTests = 77000L;
                    }
                    camera.transform.LookAt(origin + frame.Up * 1.9f, frame.Up);
                }

                weather.Apply(origin, frame, default, false, frame.North, 0f, false, false);
                Shader.SetGlobalVector("_CosmiWeatherActive", Vector4.zero);
                chem.PruneExpired(8000L);
                chem.AddSteamCloud(frame.Up, 2.2f, 12000L);
                for (int tick = 0; tick <= 65; tick++)
                {
                    long time = 8000L + tick * 100L;
                    chem.PruneExpired(time);
                    view.Sync(chem.ActiveIceBridges, chem.ActiveUpdrafts, chem.ActiveWaterPuddles,
                        chem.ActiveSteamClouds, chem.ActiveConductionArcs, chem.ActiveRefractionBeams,
                        chem.ActiveReactionBursts, default, _planet, _ => PlanetLook.SeaLevelM, frame.North, false, time, 0.1f);
                    yield return new WaitForSeconds(0.1f);
                    var steam = _root.transform.Find("ChemistryViews/SteamCloud_0").GetComponent<ParticleSystem>();
                    if (tick == 20) Assert.That(steam.particleCount, Is.GreaterThan(0));
                    if (tick == 40) Assert.That(steam.isEmitting, Is.False);
                    if (tick == 65) Assert.That(steam.gameObject.activeSelf, Is.False);
                    if (tick == 20 || tick == 35 || tick == 40 || tick == 65)
                        ScatterFieldTests.Shoot(camera, $"Logs/front-steam-{tick}.png");
                }
            }
            finally
            {
                Shader.SetGlobalVector("_CosmiWeatherActive", previous);
                Object.Destroy(groundMat);
                weather.Dispose();
                view.Dispose();
            }
        }

        [UnityTest]
        public IEnumerator Presentation_views_render_all_10_elements_ailments_exotic_weathers_and_dispose_cleanly()
        {
            var chemistryView = new ChemistryView(_root.transform);
            var objectReactionView = new ObjectReactionView(_root.transform);
            var ailmentVfxView = new AilmentVfxView(_root.transform);
            var gliderView = new GliderView(_root.transform);
            var weatherView = new LocalWeatherView(_root.transform);
            var feedback = new CombatFeedback(_root);

            float3 north = new float3(0f, 1f, 0f);
            float3 east = new float3(1f, 0f, 0f);
            float3 worldOrigin = _planet.ToWorld(north, 0f);
            float3 worldEast = _planet.ToWorld(math.normalize(north + east * 0.01f), 0f);

            var chem = new ChemistryEngine();
            chem.TryFreezeWater(in _planet, north, 3f, 8000L);
            chem.RefreshUpdraft(1L, north, 3.5f, 8000L);
            chem.TrySpawnPuddle(in _planet, north, 3f, 8000L);
            chem.AddSteamCloud(north, 3.5f, 8000L);
            chem.RecordConductionArc(worldOrigin, worldEast, 1, 100L);
            chem.RecordRefractionBeam(worldOrigin, worldEast, Element.Light, 100L);
            chem.RecordBurst(worldOrigin, Element.Fire, AilmentReactionKind.MeltBurst, 3f, 100L);
            chem.RecordBurst(worldEast, Element.Shadow, AilmentReactionKind.LightShadowClash, 3f, 100L);
            BattleRing battleRing = default;

            chemistryView.Sync(chem.ActiveIceBridges, chem.ActiveUpdrafts, chem.ActiveWaterPuddles,
                chem.ActiveSteamClouds, chem.ActiveConductionArcs, chem.ActiveRefractionBeams,
                chem.ActiveReactionBursts, in battleRing, in _planet,
                _ => 0f, east, solarFlareFlashing: true, nowMs: 100L, dt: 0.05f);

            objectReactionView.Emit(101L,
                ObjectReaction.Froze | ObjectReaction.Conducted | ObjectReaction.Refracted | ObjectReaction.Overgrown | ObjectReaction.ShadowDimmed,
                worldOrigin, 1.2f, in _planet, 4000, 100L);
            objectReactionView.Update(in _planet, 150L, 0.05f);

            // Bind flying creature carrier when GameDatabase has a Fly species, verify unfold & wing hierarchy + fold.
            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
            CreatureDef flyDef = db != null ? db.All.OfType<CreatureDef>().FirstOrDefault(c => c.FieldUtility == FieldUtility.Fly) : null;
            if (flyDef != null)
            {
                gliderView.SetCarrier(flyDef, new PlaceholderCreatureViewFactory(null));
            }

            // Glider unfold + banking + fold cycle.
            for (int i = 0; i < 12; i++)
            {
                gliderView.Sync(gliding: true, bankAngleDeg: 18f, inUpdraft: true, windSpeed01: 0.8f, dt: 0.05f);
            }
            Transform pivot = _root.transform.Find("GliderPivot");
            Assert.That(pivot, Is.Not.Null);
            Assert.That(pivot.gameObject.activeSelf, Is.True);
            Assert.That(pivot.Find("GliderCarrier/Wing_L"), Is.Not.Null);
            Assert.That(pivot.Find("GliderCarrier/Wing_R"), Is.Not.Null);

            for (int i = 0; i < 20; i++)
            {
                gliderView.Sync(gliding: false, bankAngleDeg: 0f, inUpdraft: false, windSpeed01: 0f, dt: 0.05f);
            }
            Assert.That(pivot.gameObject.activeSelf, Is.False);

            // CombatFeedback ailment trigger & reaction feedback.
            foreach (Ailment ailment in System.Enum.GetValues(typeof(Ailment)))
            {
                feedback.ShowAilmentTriggered(worldOrigin, north, 0.8f, ailment, ailment == Ailment.Frostbite);
            }
            foreach (AilmentReactionKind reaction in System.Enum.GetValues(typeof(AilmentReactionKind)))
            {
                if (reaction != AilmentReactionKind.None)
                {
                    feedback.ShowAilmentReaction(worldOrigin, east, north, 0.8f, reaction, 42);
                }
            }
            feedback.Update(0.05f, System.Array.Empty<ActiveFieldSnapshot>(), _planet);

            // Weather layers across MudRain + exotic phenomena.
            int[] vec = new int[WeatherField.AttrCount];
            vec[(int)WeatherAttr.Clouds] = 950;
            vec[(int)WeatherAttr.Rain] = 800;
            vec[(int)WeatherKind.VolcanicAsh] = 750;
            WeatherState mudState = WeatherDynamics.Resolve(vec);
            weatherView.Apply((Vector3)worldOrigin, PlanetFrame.FromUp(north), in mudState, volcanic: true, east,
                gust: 0.9f, foliage: true, settlement: true);

            var rain = _root.transform.Find("Local weather/Rain").GetComponent<ParticleSystem>();
            Assert.That(rain.isEmitting, Is.True);
            // A cold shader import can consume a full frame before particle simulation advances.
            float deadline = Time.realtimeSinceStartup + 2f;
            while (rain.particleCount == 0 && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(rain.particleCount, Is.GreaterThan(0), "World-space precipitation must start away from the planet center.");

            WeatherKind[] exotics =
            {
                WeatherKind.RadDust, WeatherKind.SporeHaze, WeatherKind.SaltSpray,
                WeatherKind.CrystalDust, WeatherKind.DiamondDust, WeatherKind.Miasma, WeatherKind.IonStorm
            };
            foreach (WeatherKind ex in exotics)
            {
                System.Array.Clear(vec, 0, vec.Length);
                vec[(int)ex] = 900;
                WeatherState exState = WeatherDynamics.Resolve(vec);
                weatherView.Apply((Vector3)worldOrigin, PlanetFrame.FromUp(north), in exState, volcanic: false, east,
                    gust: 0.5f, foliage: false, settlement: false);
            }

            ailmentVfxView.Sync(System.Array.Empty<EncounterUnit>(), in _planet, 150L, 0.05f);
            yield return null;

            // Verify ChemistryView created active children cleanly.
            Assert.That(_root.transform.Find("ChemistryViews/IceBridge_0").gameObject.activeSelf, Is.True);
            Assert.That(_root.transform.Find("ChemistryViews/UpdraftZone_0").gameObject.activeSelf, Is.True);
            Assert.That(_root.transform.Find("ChemistryViews/WaterPuddle_0").gameObject.activeSelf, Is.True);
            Assert.That(_root.transform.Find("ChemistryViews/SteamCloud_0").gameObject.activeSelf, Is.True);

            foreach (string effect in new[] { "IceBridge", "UpdraftZone", "WaterPuddle" })
            {
                var mat = _root.transform.Find("ChemistryViews/" + effect + "_0").GetComponent<Renderer>().sharedMaterial;
                Assert.That(mat.shader.name, Is.EqualTo("Cosmimera/ElementSurface"));
                Assert.That(mat.IsKeywordEnabled("_ICE"), Is.EqualTo(effect == "IceBridge"));
                Assert.That(mat.IsKeywordEnabled("_UPDRAFT"), Is.EqualTo(effect == "UpdraftZone"));
            }

            chemistryView.Dispose();
            objectReactionView.Dispose();
            ailmentVfxView.Dispose();
            gliderView.Dispose();
            weatherView.Dispose();
            feedback.Dispose();
        }

        [UnityTest]
        public IEnumerator SphericalCharacter_glides_in_updraft_and_wind_then_cancels_on_landing()
        {
            var height = PlanetHeight.ForPlanet(_planet, 42UL);
            var planetGo = new GameObject("Planet");
            planetGo.transform.SetParent(_root.transform, false);
            var terrain = planetGo.AddComponent<PlanetTerrain>();

            var body = new GameObject("Character");
            body.transform.SetParent(_root.transform, false);
            var capsule = body.AddComponent<CapsuleCollider>();
            capsule.height = 1.8f;
            capsule.radius = 0.35f;
            capsule.center = new Vector3(0f, 0.9f, 0f);
            body.AddComponent<Rigidbody>();
            var character = body.AddComponent<SphericalCharacter>();

            float3 startDir = math.normalize(new float3(0f, 1f, 0f));
            float groundY = height.Sample(startDir);
            Vector3 spawnPos = (Vector3)_planet.ToWorld(startDir, groundY + 0.25f);
            body.transform.SetPositionAndRotation(spawnPos, quaternion.LookRotationSafe(new float3(0f, 0f, 1f), startDir));
            terrain.Configure(_planet, height, body.transform, null);

            float deadline = Time.realtimeSinceStartup + 30f;
            while (!terrain.IsSettled && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            Assert.IsTrue(terrain.IsSettled, "terrain must settle");
            yield return new WaitForFixedUpdate();

            groundY = height.Sample(startDir);
            body.transform.position = (Vector3)_planet.ToWorld(startDir, groundY + 0.25f);
            character.Configure(_planet);
            for (int i = 0; i < 6; i++)
            {
                yield return new WaitForFixedUpdate();
            }

            // Launch upward WITHOUT Fly life skill -> TryToggleGlide must fail even in an updraft.
            character.Launch(Vector3.zero, 6.5f);
            yield return new WaitForFixedUpdate();
            character.SetAirflow(new Vector3(9f, 0f, 0f), 6f);
            Assert.That(character.CanGlide, Is.False);
            Assert.That(character.TryToggleGlide(), Is.False);
            Assert.That(character.IsGliding, Is.False);

            // Grant Fly life skill -> TryToggleGlide succeeds, climbs in updraft, and drifts downwind.
            character.SetTraversalEnvelope(new TraversalEnvelope(false, 0f, 0f, false, false, 0f, 1f, 1f, 0f, false, canGlide: true));
            Assert.That(character.CanGlide, Is.True);
            Assert.That(character.TryToggleGlide(), Is.True);
            Assert.That(character.IsGliding, Is.True);

            float startAlt = _planet.Altitude(character.transform.position);
            float startX = character.transform.position.x;
            for (int i = 0; i < 25; i++)
            {
                yield return new WaitForFixedUpdate();
            }
            Assert.That(_planet.Altitude(character.transform.position), Is.GreaterThan(startAlt + 0.5f),
                "glider must climb in updraft");
            Assert.That(character.transform.position.x, Is.GreaterThan(startX + 1.0f),
                "glider must drift downwind");

            // Drop updraft and wait for landing -> IsGliding auto-cancels.
            character.SetAirflow(Vector3.zero, 0f);
            float landDeadline = Time.realtimeSinceStartup + 15f;
            while (!character.IsGrounded && Time.realtimeSinceStartup < landDeadline)
            {
                yield return new WaitForFixedUpdate();
            }
            Assert.IsTrue(character.IsGrounded, "character should touch down");
            Assert.IsFalse(character.IsGliding, "landing must cancel glide");

            // Revoking CanGlide mid-glide cancels immediately (wait a few steps to clear MinGlideClearanceM).
            character.Launch(Vector3.zero, 8.0f);
            for (int i = 0; i < 8; i++)
            {
                yield return new WaitForFixedUpdate();
            }
            Assert.That(character.TryToggleGlide(), Is.True);
            Assert.That(character.IsGliding, Is.True);
            character.SetTraversalEnvelope(TraversalEnvelope.Default);
            Assert.That(character.IsGliding, Is.False);
        }
    }
}
#endif
