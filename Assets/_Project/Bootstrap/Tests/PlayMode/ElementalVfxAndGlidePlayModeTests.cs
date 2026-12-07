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
