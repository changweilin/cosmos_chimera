using System.Collections;
using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;

namespace Cosmimera.Bootstrap.Tests
{
    // REQ: docs/design/everyday-objects.md#擺設點, Q-A17, Q-A18.
    public sealed class SettlementPropViewTests
    {
        private const float Radius = 640f;
        private static readonly PlanetConfig Planet = new PlanetConfig(Radius, float3.zero);
        private readonly List<GameObject> _roots = new List<GameObject>();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (GameObject root in _roots) Object.Destroy(root);
            _roots.Clear();
            yield return null;
        }

        private static (RunPlan plan, RunLayout layout, RunPopulace people, RunProps props) Make(ulong seed)
        {
            (RunPlan plan, RunLayout layout, RunPopulace people) = PopulaceViewTests.Make(seed);
            ObjectKitTable kit = ObjectKitTable.Shared;
            RunProps props = PropPlanner.Generate(Planet, layout, people, seed,
                (site, stance) => SettlementProps.Stocked(site, stance, kit), null);
            return (plan, layout, people, props);
        }

        [Test]
        public void Delivered_kits_stock_containers_and_leaning_tools_but_no_household_goods()
        {
            ObjectKitTable kit = ObjectKitTable.Shared;
            Assert.That(SettlementProps.Stocked(PropSite.Stall, PropStance.Floor, kit), Is.True);
            Assert.That(SettlementProps.Stocked(PropSite.Street, PropStance.Floor, kit), Is.True);
            Assert.That(SettlementProps.Stocked(PropSite.Workshop, PropStance.WallLean, kit), Is.True);
            Assert.That(SettlementProps.Stocked(PropSite.Stall, PropStance.Furniture, kit), Is.True, "stall, signboard");
            Assert.That(SettlementProps.Stocked(PropSite.Workshop, PropStance.Furniture, kit), Is.True, "workbench");
            Assert.That(SettlementProps.Stocked(PropSite.Street, PropStance.Post, kit), Is.True, "street lamp");
            Assert.That(SettlementProps.Stocked(PropSite.Home, PropStance.Floor, kit), Is.True, "Q-A31: pots and instruments");
            Assert.That(SettlementProps.Stocked(PropSite.Workshop, PropStance.Machine, kit), Is.True, "Q-A31: loom, forge, kiln");
            Assert.That(SettlementProps.Stocked(PropSite.Stall, PropStance.WallLean, kit), Is.False);
            Assert.That(SettlementProps.Stocked(PropSite.Stall, PropStance.Floor, null), Is.False);
        }

        [Test]
        public void Filled_spots_fit_their_footprint_and_repeat()
        {
            (RunPlan plan, RunLayout layout, _, RunProps props) = Make(11);
            List<SettlementProps.Placed> a = SettlementProps.Fill(props, layout, plan, "verdant_planet", 11, ObjectKitTable.Shared);
            List<SettlementProps.Placed> b = SettlementProps.Fill(props, layout, plan, "verdant_planet", 11, ObjectKitTable.Shared);
            Assert.That(a.Count, Is.EqualTo(props.Props.Count));
            Assert.That(a.Count, Is.GreaterThan(0));
            for (int i = 0; i < a.Count; i++)
            {
                Assert.That(b[i].Look.Function, Is.EqualTo(a[i].Look.Function));
                Assert.That(b[i].Look.PartVariants, Is.EqualTo(a[i].Look.PartVariants));
                Assert.That(a[i].HeightM, Is.GreaterThan(0f));
                Assert.That(a[i].VolumeL, Is.GreaterThan(0));
                Assert.That(new[] { "wood", "metal", "stone", "glass" }, Does.Contain(a[i].Substance));
                ObjectFamily family = ObjectCatalog.Get(a[i].Look.Function).Family;
                if (a[i].Prop.Stance == PropStance.Floor)
                {
                    // Doorsteps also take hand-held instruments (Q-A31); every other floor spot a container.
                    if (a[i].Prop.Site == PropSite.Home) Assert.That(family, Is.EqualTo(ObjectFamily.Vessel).Or.EqualTo(ObjectFamily.Device));
                    else Assert.That(family, Is.EqualTo(ObjectFamily.Vessel));
                    Assert.That(a[i].HalfExtentM, Is.LessThanOrEqualTo(a[i].Prop.RadiusM + 1e-4f));
                    Assert.That(a[i].NameKey, Does.StartWith("ui.object."));
                }
                else if (a[i].Prop.Stance == PropStance.Machine)
                {
                    Assert.That(family, Is.EqualTo(ObjectFamily.Machine));
                    Assert.That(a[i].HalfExtentM, Is.LessThanOrEqualTo(a[i].Prop.RadiusM + 1e-4f));
                }
                else if (a[i].Prop.Stance == PropStance.Furniture)
                {
                    Assert.That(family, Is.EqualTo(ObjectFamily.Furniture));
                    Assert.That(a[i].HalfExtentM, Is.LessThanOrEqualTo(a[i].Prop.RadiusM + 1e-4f));
                }
                else if (a[i].Prop.Stance == PropStance.Post)
                {
                    Assert.That(a[i].Look.Function, Is.EqualTo(ObjectFunction.Streetlamp));
                    Assert.That(a[i].HalfExtentM, Is.EqualTo(a[i].Prop.RadiusM));
                }
                else
                {
                    Assert.That(family, Is.EqualTo(ObjectFamily.Hafted));
                }
            }
        }

        [UnityTest]
        public IEnumerator View_stands_each_prop_on_the_ground_with_a_collider_only_on_floor_props()
        {
            (RunPlan plan, RunLayout layout, _, RunProps props) = Make(11);
            List<SettlementProps.Placed> placed = SettlementProps.Fill(props, layout, plan, "verdant_planet", 11,
                ObjectKitTable.Shared);
            var root = new GameObject("props-test");
            _roots.Add(root);
            SettlementPropView view = root.AddComponent<SettlementPropView>();
            view.Configure(Planet, placed, _ => 0f, ObjectKitTable.Shared, Shader.Find("Cosmimera/ToonScenery"));
            yield return null;
            Assert.That(view.Roots.Count, Is.EqualTo(placed.Count));
            for (int i = 0; i < placed.Count; i++)
            {
                GameObject go = view.Root(i);
                float altitude = math.length((float3)go.transform.position) - Radius;
                Assert.That(altitude, Is.InRange(-0.05f, 0f));
                Assert.That(math.dot(math.normalize((float3)go.transform.position), placed[i].Prop.Direction), Is.GreaterThan(0.99999f));
                Assert.That(go.GetComponentInChildren<MeshRenderer>(), Is.Not.Null);
                var box = go.GetComponent<BoxCollider>();
                Assert.That(box != null, Is.EqualTo(RunProps.Blocks(placed[i].Prop.Stance)));
                if (box != null)
                {
                    Assert.That(box.size.x, Is.LessThanOrEqualTo(2f * placed[i].Prop.RadiusM + 1e-3f));
                }
            }

            Assert.That(view.Root(-1), Is.Null);
            Assert.That(view.Root(placed.Count), Is.Null);
        }

        [UnityTest]
        public IEnumerator Capture_settlement_props_when_requested()
        {
            if (System.Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") != "1")
            {
                Assert.Ignore("visual proof only: set COSMIMERA_CAPTURE=1 and run without -nographics");
            }

            (RunPlan plan, RunLayout layout, RunPopulace people, RunProps props) = Make(11);
            Assert.That(props.Props.Count, Is.GreaterThan(0));
            var sun = new GameObject("sun").AddComponent<Light>();
            _roots.Add(sun.gameObject);
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.intensity = 1.2f;
            sun.color = new Color(1f, 0.96f, 0.88f);
            RenderSettings.ambientLight = new Color(0.55f, 0.78f, 0.94f) * 0.6f;
            var camera = new GameObject("camera").AddComponent<Camera>();
            _roots.Add(camera.gameObject);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.43f, 0.69f, 0.29f);
            camera.fieldOfView = 45f;
            string dir = System.IO.Path.Combine(Application.dataPath, "..", "Logs");
            // The building with the most props: a hall's stall, or a workshop with its tool.
            var counts = new Dictionary<int, int>();
            int best = -1;
            foreach (RunProp p in props.Props)
            {
                if (p.Building < 0) continue; // road lamps
                if (best < 0) best = p.Building;
                counts.TryGetValue(p.Building, out int n);
                counts[p.Building] = n + 1;
                if (counts[p.Building] > counts[best]) best = p.Building;
            }

            RunBuilding b = layout.Buildings[best];
            var done = new HashSet<ArchEra>();
            for (ulong seed = 0; seed < 400 && done.Count < 8; seed++)
            {
                ArchEra era = ArchitectureMeshes.PlanetStyleFor("verdant_planet", seed).Era;
                if (!done.Add(era)) continue;
                var stage = new GameObject("props-" + era);
                _roots.Add(stage);
                stage.AddComponent<SettlementView>().Configure(Planet, layout, _ => 0f, Shader.Find("Cosmimera/ToonOutlined"),
                    Shader.Find("Cosmimera/ToonScenery"), "verdant_planet", seed, plan);
                var propRoot = new GameObject("props");
                propRoot.transform.SetParent(stage.transform, false);
                propRoot.AddComponent<SettlementPropView>().Configure(Planet,
                    SettlementProps.Fill(props, layout, plan, "verdant_planet", seed, ObjectKitTable.Shared), _ => 0f,
                    ObjectKitTable.Shared, Shader.Find("Cosmimera/ToonScenery"));
                float3 up = b.Direction;
                float3 front = Planet.ToWorld(up, 0f) + b.Facing * (0.5f * b.DepthM);
                camera.transform.position = front + b.Facing * 5.5f + up * 2.2f;
                camera.transform.LookAt(front + up * 0.7f, up);
                sun.transform.rotation = Quaternion.LookRotation(-(Vector3)(up * 0.8f + b.Facing * 0.5f), up);
                yield return null;
                ScatterFieldTests.Shoot(camera, System.IO.Path.Combine(dir, "settlement-props-" + era + ".png"));
                Object.Destroy(stage);
                yield return null;
            }
        }
    }
}
