#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Cosmimera.Bootstrap.Tests.PlayMode
{
    public sealed class GlbCreatureAndMoveVfxTests
    {
        private static readonly string[] ExpectedMoveIds =
        {
            "light_wheatfield_foxfire",
            "light_nine_rose_helios",
            "shadow_boa_devour",
            "shadow_ouroboros_eclipse",
            "thunder_b612_starfall",
            "thunder_airavata_astral_storm",
        };

        private static Shader Toon() =>
            AssetDatabase.LoadAssetAtPath<Shader>("Assets/_Project/Art/Shaders/ToonOutlined.shader");

        private static CreatureModelTable LoadCreatureTable() =>
            AssetDatabase.LoadAssetAtPath<CreatureModelTable>(CreatureModelTableBuilder.TableAssetPath);

        private static MoveVfxTable LoadVfxTable() =>
            AssetDatabase.LoadAssetAtPath<MoveVfxTable>(MoveVfxTableBuilder.TableAssetPath);

        private static CreatureDef MakeCreatureDef(string id, string lineId, CreatureStage stage, CreatureSizeClass sizeClass)
        {
            var def = ScriptableObject.CreateInstance<CreatureDef>();
            var so = new SerializedObject(def);
            so.FindProperty("id").stringValue = id;
            so.FindProperty("lineId").stringValue = lineId;
            so.FindProperty("stage").enumValueIndex = (int)stage;
            so.FindProperty("sizeClass").enumValueIndex = (int)sizeClass;
            SerializedProperty mastery = so.FindProperty("mastery");
            mastery.arraySize = 1;
            mastery.GetArrayElementAtIndex(0).FindPropertyRelative("element").enumValueIndex = (int)Element.Light;
            mastery.GetArrayElementAtIndex(0).FindPropertyRelative("value").intValue = 100;
            so.ApplyModifiedPropertiesWithoutUndo();
            return def;
        }

        private static MoveDef MakeMoveDef(string id, Element element, MoveShape shape)
        {
            var move = ScriptableObject.CreateInstance<MoveDef>();
            var so = new SerializedObject(move);
            so.FindProperty("id").stringValue = id;
            so.FindProperty("element").enumValueIndex = (int)element;
            so.FindProperty("shape").enumValueIndex = (int)shape;
            so.FindProperty("baseRangeMm").intValue = 4000;
            so.ApplyModifiedPropertiesWithoutUndo();
            return move;
        }

        [UnityTest]
        public IEnumerator GlbCreatureViewFactory_loads_all_16_glb_creatures_animates_faints_and_disposes()
        {
            CreatureModelTable table = LoadCreatureTable();
            Assert.That(table, Is.Not.Null);
            Assert.That(table.Entries.Count, Is.EqualTo(16));

            Shader toon = Toon();
            var fallback = new ProceduralCreatureViewFactory(toon);
            var factory = new GlbCreatureViewFactory(table, fallback, toon);

            foreach (CreatureModelEntry entry in table.Entries)
            {
                CreatureSizeClass size = entry.stage switch
                {
                    CreatureStage.Juvenile => CreatureSizeClass.S,
                    CreatureStage.Adolescent => CreatureSizeClass.M,
                    CreatureStage.Adult => CreatureSizeClass.L,
                    _ => CreatureSizeClass.XL,
                };
                float radiusM = size switch
                {
                    CreatureSizeClass.S => 0.4f,
                    CreatureSizeClass.M => 0.7f,
                    CreatureSizeClass.L => 1.1f,
                    _ => 1.6f,
                };

                CreatureDef def = MakeCreatureDef($"{entry.lineId}_{entry.stage}", entry.lineId, entry.stage, size);
                ICreatureView view = factory.Create(new CreatureViewRequest(def, true, SpawnRole.Normal, radiusM));
                GameObject root = view.Root.gameObject;
                yield return null;

                Assert.That(root.transform.localScale, Is.EqualTo(Vector3.one), $"{entry.lineId} {entry.stage} root scale");
                Assert.That(root.GetComponentsInChildren<Collider>(true), Is.Empty, $"{entry.lineId} {entry.stage} colliders");
                Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
                Assert.That(renderers.Length, Is.GreaterThan(0), $"{entry.lineId} {entry.stage} renderers");
                Assert.That(view is IAnimatedCreatureView, Is.True, $"{entry.lineId} {entry.stage} animated");

                var animView = (IAnimatedCreatureView)view;
                Animator animator = root.GetComponentInChildren<Animator>(true);
                Assert.That(animator, Is.Not.Null, $"{entry.lineId} {entry.stage} animator");

                SkinnedMeshRenderer smr = root.GetComponentInChildren<SkinnedMeshRenderer>(true);
                Assert.That(smr, Is.Not.Null, $"{entry.lineId} {entry.stage} SkinnedMeshRenderer");
                Transform[] bones = smr.bones;
                Assert.That(bones, Is.Not.Null.And.Not.Empty, $"{entry.lineId} {entry.stage} bones");
                var baseRots = new Quaternion[bones.Length];
                var basePoss = new Vector3[bones.Length];
                for (int b = 0; b < bones.Length; b++)
                {
                    baseRots[b] = bones[b] != null ? bones[b].localRotation : Quaternion.identity;
                    basePoss[b] = bones[b] != null ? bones[b].localPosition : Vector3.zero;
                }

                animView.SyncMotion(6.5f, isBlocking: false, isFainted: false, dt: 0.2f);
                for (int f = 0; f < 4; f++) yield return null;
                animView.TriggerAttack(isRangedOrCast: false);
                for (int f = 0; f < 4; f++) yield return null;

                bool poseChanged = false;
                for (int b = 0; b < bones.Length; b++)
                {
                    if (bones[b] == null) continue;
                    if (Quaternion.Angle(baseRots[b], bones[b].localRotation) > 0.1f ||
                        Vector3.Distance(basePoss[b], bones[b].localPosition) > 0.001f)
                    {
                        poseChanged = true;
                        break;
                    }
                }
                Assert.That(poseChanged, Is.True, $"{entry.lineId} {entry.stage} skeleton should animate");

                Material sampleMat = renderers[0].sharedMaterial;
                view.ShowFainted();
                view.ShowFainted();
                foreach (Renderer r in renderers)
                {
                    foreach (Material m in r.sharedMaterials)
                    {
                        if (m == null) continue;
                        if (m.HasProperty("emissiveFactor"))
                        {
                            Assert.That(m.GetColor("emissiveFactor"), Is.EqualTo(Color.black));
                        }

                        if (m.HasProperty("_EmissionColor"))
                        {
                            Assert.That(m.GetColor("_EmissionColor"), Is.EqualTo(Color.black));
                        }
                    }
                }

                view.Dispose();
                view.Dispose();
                Object.Destroy(def);
                yield return null;

                Assert.That(root == null, Is.True, $"{entry.lineId} {entry.stage} root destroyed");
                Assert.That(sampleMat == null, Is.True, $"{entry.lineId} {entry.stage} material destroyed");
            }
        }

        [UnityTest]
        public IEnumerator GlbCreatureViewFactory_falls_back_for_unmodeled_species_and_rejects_Pre_without_leaks()
        {
            CreatureModelTable table = LoadCreatureTable();
            Shader toon = Toon();
            var fallback = new ProceduralCreatureViewFactory(toon);
            var factory = new GlbCreatureViewFactory(table, fallback, toon);

            CreatureDef unmodeled = MakeCreatureDef("sun_mirror_chick", "line_light_mirraheron", CreatureStage.Juvenile, CreatureSizeClass.S);
            int beforeRoots = UnityEngine.SceneManagement.SceneManager.GetActiveScene().rootCount;
            Assert.Throws<ContractException>(() =>
                factory.Create(new CreatureViewRequest(null, true, SpawnRole.Normal, 0.4f)));
            Assert.Throws<ContractException>(() =>
                factory.Create(new CreatureViewRequest(unmodeled, true, SpawnRole.Normal, 0f)));
            Assert.That(UnityEngine.SceneManagement.SceneManager.GetActiveScene().rootCount, Is.EqualTo(beforeRoots));

            ICreatureView view = factory.Create(new CreatureViewRequest(unmodeled, false, SpawnRole.Normal, 0.4f));
            Assert.That(view is IAnimatedCreatureView, Is.False, "unmodeled line should fall back to procedural view");
            MeshFilter fallbackMf = view.Root.GetComponent<MeshFilter>();
            Mesh fallbackMesh = fallbackMf != null ? fallbackMf.sharedMesh : null;
            Assert.That(fallbackMesh, Is.Not.Null);
            Assert.That(fallbackMesh.name, Is.EqualTo("ProcCreature_" + unmodeled.Id));
            Assert.That(view.Root.GetComponent<MeshRenderer>(), Is.Not.Null);
            yield return null;

            view.Dispose();
            Object.Destroy(unmodeled);
            yield return null;
        }

        [UnityTest]
        public IEnumerator MoveVfx_via_CombatFeedback_plays_all_6_fbx_aligns_forward_scales_and_cleans_up()
        {
            MoveVfxTable vfxTable = LoadVfxTable();
            Assert.That(vfxTable, Is.Not.Null);
            Assert.That(vfxTable.Entries.Count, Is.EqualTo(6));

            var host = new GameObject("CombatFeedbackHost");
            var feedback = new CombatFeedback(host, vfxTable);
            var emptyFields = new List<ActiveFieldSnapshot>();
            var planet = new PlanetConfig(320f, float3.zero);
            var createdMoves = new List<MoveDef>();

            try
            {
                for (int i = 0; i < ExpectedMoveIds.Length; i++)
                {
                    string moveId = ExpectedMoveIds[i];
                    MoveDef move = MakeMoveDef(moveId, Element.Light, MoveShape.Front);
                    createdMoves.Add(move);

                    feedback.ShowCast(
                        float3.zero,
                        new float3(0f, 0f, 1f),
                        new float3(0f, 1f, 0f),
                        move,
                        Color.yellow,
                        CreatureSizeClass.L,
                        isPlusMove: true);

                    Assert.That(feedback.ActiveMoveVfxCount, Is.EqualTo(i + 1), $"{moveId} active count");
                }

                yield return null;

                Transform vfxRoot = host.transform.Find("MoveVfxRoot");
                Assert.That(vfxRoot, Is.Not.Null);
                Assert.That(vfxRoot.GetComponentsInChildren<Collider>(true), Is.Empty, "VFX must have no colliders");
                Assert.That(vfxRoot.GetComponentsInChildren<Camera>(true), Is.Empty, "VFX must have no cameras");
                Assert.That(vfxRoot.GetComponentsInChildren<Light>(true), Is.Empty, "VFX must have no lights");
                Assert.That(vfxRoot.GetComponentsInChildren<MeshRenderer>(true).Length, Is.GreaterThanOrEqualTo(6));

                // Verify Plus Move + L carrier scale (1.15 * 1.2 = 1.38) and +Z forward alignment on Foxfire_Orb_3.
                Transform foxfireGo = vfxRoot.Find("MoveVfx_light_wheatfield_foxfire");
                Assert.That(foxfireGo, Is.Not.Null);
                Assert.That(foxfireGo.localScale.x, Is.EqualTo(1.15f * 1.2f).Within(1e-4f));

                Transform orb = FindDeep(foxfireGo, "Foxfire_Orb_3");
                Assert.That(orb, Is.Not.Null);
                Vector3 posAt0 = orb.position;

                feedback.Update(0.9f, emptyFields, planet);
                Vector3 posAt09 = orb.position;
                Vector3 worldDelta = posAt09 - posAt0;
                Assert.That(worldDelta.z, Is.GreaterThan(1f),
                    $"light_wheatfield_foxfire should advance along caster forward (+Z), got {worldDelta}");

                // Advance past durationSec (1.8s) to confirm pooled deactivation.
                feedback.Update(1.1f, emptyFields, planet);
                Assert.That(feedback.ActiveMoveVfxCount, Is.EqualTo(0), "expired VFX slots should deactivate");

                // Unregistered move falls back to primitive pulse without increasing ActiveMoveVfxCount.
                MoveDef nonFbxMove = MakeMoveDef("wood_basic_slash", Element.Wood, MoveShape.Front);
                createdMoves.Add(nonFbxMove);
                feedback.ShowCast(float3.zero, new float3(0f, 0f, 1f), new float3(0f, 1f, 0f),
                    nonFbxMove, Color.green, CreatureSizeClass.M, isPlusMove: false);
                Assert.That(feedback.ActiveMoveVfxCount, Is.EqualTo(0));
                Assert.That(host.transform.Find("CombatPulseVfx"), Is.Not.Null);
            }
            finally
            {
                feedback.Dispose();
                for (int i = 0; i < createdMoves.Count; i++)
                {
                    Object.Destroy(createdMoves[i]);
                }

                Object.Destroy(host);
            }

            yield return null;
            Assert.That(feedback.ActiveMoveVfxCount, Is.EqualTo(0));
        }

        private static Transform FindDeep(Transform parent, string name)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform c = parent.GetChild(i);
                if (c.name == name) return c;
                Transform found = FindDeep(c, name);
                if (found != null) return found;
            }

            return null;
        }

        [UnityTest]
        public IEnumerator Capture_glb_creatures_lineup_when_requested()
        {
            if (Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") != "1")
            {
                Assert.Ignore("visual proof only: set COSMIMERA_CAPTURE=1 and run without -nographics");
            }

            ShaderUtil.allowAsyncCompilation = false;
            CreatureModelTable table = LoadCreatureTable();
            Assert.That(table, Is.Not.Null);
            Shader toon = Toon();
            var fallback = new ProceduralCreatureViewFactory(toon);
            var factory = new GlbCreatureViewFactory(table, fallback, toon);

            string[] lines =
            {
                "starter_sun_line",
                "starter_moon_line",
                "starter_star_line",
                "line_fire_runepanda",
            };
            CreatureStage[] stages =
            {
                CreatureStage.Juvenile,
                CreatureStage.Adolescent,
                CreatureStage.Adult,
                CreatureStage.Overload,
            };

            var stage = new GameObject("glb-capture-stage");
            var ownedMats = new List<Material>();
            var createdDefs = new List<CreatureDef>();
            var activeViews = new List<ICreatureView>();
            string dir = Path.Combine(Application.dataPath, "..", "Logs");
            Directory.CreateDirectory(dir);

            try
            {
                GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                ground.name = "Ground";
                Object.Destroy(ground.GetComponent<Collider>());
                ground.transform.SetParent(stage.transform, false);
                ground.transform.localPosition = Vector3.zero;
                ground.transform.localScale = new Vector3(10f, 1f, 10f);
                var groundMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"))
                {
                    color = new Color(0.42f, 0.45f, 0.50f),
                };
                ownedMats.Add(groundMat);
                ground.GetComponent<Renderer>().sharedMaterial = groundMat;

                Light sun = new GameObject("Sun").AddComponent<Light>();
                sun.transform.SetParent(stage.transform, false);
                sun.type = LightType.Directional;
                sun.intensity = 1.2f;
                sun.color = new Color(1f, 0.97f, 0.92f);
                sun.transform.rotation = Quaternion.Euler(35f, -35f, 0f);
                RenderSettings.ambientLight = new Color(0.55f, 0.65f, 0.78f);

                Camera cam = new GameObject("Camera").AddComponent<Camera>();
                cam.transform.SetParent(stage.transform, false);
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.22f, 0.28f, 0.36f);
                cam.fieldOfView = 32f;
                cam.aspect = 16f / 9f;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 200f;

                foreach (string line in lines)
                {
                    activeViews.Clear();
                    for (int s = 0; s < stages.Length; s++)
                    {
                        CreatureStage st = stages[s];
                        CreatureSizeClass size = st switch
                        {
                            CreatureStage.Juvenile => CreatureSizeClass.S,
                            CreatureStage.Adolescent => CreatureSizeClass.M,
                            CreatureStage.Adult => CreatureSizeClass.L,
                            _ => CreatureSizeClass.XL,
                        };
                        float radiusM = size switch
                        {
                            CreatureSizeClass.S => 0.4f,
                            CreatureSizeClass.M => 0.7f,
                            CreatureSizeClass.L => 1.1f,
                            _ => 1.6f,
                        };

                        CreatureDef def = MakeCreatureDef($"{line}_{st}", line, st, size);
                        createdDefs.Add(def);
                        ICreatureView view = factory.Create(new CreatureViewRequest(def, true, SpawnRole.Normal, radiusM));
                        view.Root.SetParent(stage.transform, false);
                        view.Root.localRotation = Quaternion.Euler(0f, -25f, 0f);
                        activeViews.Add(view);
                    }

                    yield return null;

                    float cursorX = 0f;
                    var viewBounds = new Bounds[activeViews.Count];
                    for (int i = 0; i < activeViews.Count; i++)
                    {
                        viewBounds[i] = MeasureRendererBounds(activeViews[i].Root.gameObject);
                        float width = Mathf.Max(0.6f, viewBounds[i].size.x);
                        float cx = cursorX + width * 0.5f;
                        activeViews[i].Root.position = new Vector3(cx - (viewBounds[i].center.x - activeViews[i].Root.position.x), 0f, 0f);
                        cursorX += width + 0.8f;
                    }

                    yield return null;

                    Bounds combined = MeasureRendererBounds(activeViews[0].Root.gameObject);
                    for (int i = 1; i < activeViews.Count; i++)
                    {
                        combined.Encapsulate(MeasureRendererBounds(activeViews[i].Root.gameObject));
                    }

                    float halfFovRad = cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
                    float distV = (combined.size.y * 0.5f) / Mathf.Tan(halfFovRad);
                    float distH = (combined.size.x * 0.5f) / (cam.aspect * Mathf.Tan(halfFovRad));
                    float dist = Mathf.Max(distV, distH) * 1.25f + combined.extents.z;

                    Vector3 lookTarget = new Vector3(combined.center.x, combined.center.y, combined.center.z);
                    cam.transform.position = new Vector3(combined.center.x, combined.center.y + combined.size.y * 0.15f, combined.center.z + dist);
                    cam.transform.LookAt(lookTarget);

                    ScatterFieldTests.Shoot(cam, Path.Combine(dir, $"glb-lineup-{line}.png"));

                    for (int i = 0; i < activeViews.Count; i++)
                    {
                        activeViews[i].Dispose();
                    }

                    activeViews.Clear();
                    yield return null;
                }
            }
            finally
            {
                for (int i = 0; i < activeViews.Count; i++) activeViews[i]?.Dispose();
                for (int i = 0; i < createdDefs.Count; i++) Object.Destroy(createdDefs[i]);
                for (int i = 0; i < ownedMats.Count; i++) Object.Destroy(ownedMats[i]);
                Object.Destroy(stage);
            }
        }

        [UnityTest]
        public IEnumerator Capture_move_vfx_lineup_when_requested()
        {
            if (Environment.GetEnvironmentVariable("COSMIMERA_CAPTURE") != "1")
            {
                Assert.Ignore("visual proof only: set COSMIMERA_CAPTURE=1 and run without -nographics");
            }

            ShaderUtil.allowAsyncCompilation = false;
            MoveVfxTable vfxTable = LoadVfxTable();
            Assert.That(vfxTable, Is.Not.Null);

            var stage = new GameObject("vfx-capture-stage");
            var feedback = new CombatFeedback(stage, vfxTable);
            var ownedMats = new List<Material>();
            var createdMoves = new List<MoveDef>();
            var emptyFields = new List<ActiveFieldSnapshot>();
            var planet = new PlanetConfig(320f, float3.zero);
            string dir = Path.Combine(Application.dataPath, "..", "Logs");
            Directory.CreateDirectory(dir);

            try
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? lit;

                GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                ground.name = "Ground";
                Object.Destroy(ground.GetComponent<Collider>());
                ground.transform.SetParent(stage.transform, false);
                ground.transform.localScale = new Vector3(10f, 1f, 10f);
                var groundMat = new Material(lit) { color = new Color(0.14f, 0.16f, 0.20f) };
                ownedMats.Add(groundMat);
                ground.GetComponent<Renderer>().sharedMaterial = groundMat;

                GameObject guide = GameObject.CreatePrimitive(PrimitiveType.Cube);
                guide.name = "ForwardGuidePlusZ";
                Object.Destroy(guide.GetComponent<Collider>());
                guide.transform.SetParent(stage.transform, false);
                guide.transform.localPosition = new Vector3(0f, 0.02f, 3f);
                guide.transform.localScale = new Vector3(0.12f, 0.02f, 6f);
                var guideMat = new Material(unlit) { color = new Color(0.18f, 0.85f, 0.95f) };
                ownedMats.Add(guideMat);
                guide.GetComponent<Renderer>().sharedMaterial = guideMat;

                GameObject caster = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                caster.name = "CasterMarker";
                Object.Destroy(caster.GetComponent<Collider>());
                caster.transform.SetParent(stage.transform, false);
                caster.transform.localPosition = new Vector3(0f, 0.5f, 0f);
                caster.transform.localScale = Vector3.one * 0.6f;
                var casterMat = new Material(lit) { color = new Color(0.85f, 0.85f, 0.9f) };
                ownedMats.Add(casterMat);
                caster.GetComponent<Renderer>().sharedMaterial = casterMat;

                Light sun = new GameObject("Sun").AddComponent<Light>();
                sun.transform.SetParent(stage.transform, false);
                sun.type = LightType.Directional;
                sun.intensity = 1.1f;
                sun.transform.rotation = Quaternion.Euler(40f, -30f, 0f);
                RenderSettings.ambientLight = new Color(0.35f, 0.38f, 0.45f);

                Camera cam = new GameObject("Camera").AddComponent<Camera>();
                cam.transform.SetParent(stage.transform, false);
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.08f, 0.10f, 0.16f);
                cam.fieldOfView = 38f;
                cam.aspect = 16f / 9f;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 120f;

                foreach (string moveId in ExpectedMoveIds)
                {
                    bool directional = moveId == "light_wheatfield_foxfire" ||
                        moveId == "shadow_boa_devour" ||
                        moveId == "thunder_b612_starfall";
                    MoveDef move = MakeMoveDef(moveId, Element.Light, directional ? MoveShape.Front : MoveShape.Burst);
                    createdMoves.Add(move);

                    feedback.ShowCast(float3.zero, new float3(0f, 0f, 1f), new float3(0f, 1f, 0f),
                        move, Color.white, CreatureSizeClass.M, isPlusMove: false);
                    feedback.Update(0.75f, emptyFields, planet);
                    yield return null;

                    if (directional)
                    {
                        cam.transform.position = new Vector3(5.5f, 4.2f, 5.5f);
                        cam.transform.LookAt(new Vector3(0f, 1.2f, 1.2f));
                    }
                    else
                    {
                        cam.transform.position = new Vector3(4.5f, 3.6f, 4.5f);
                        cam.transform.LookAt(new Vector3(0f, 1.2f, 0f));
                    }

                    ScatterFieldTests.Shoot(cam, Path.Combine(dir, $"vfx-peak-{moveId}.png"));
                    feedback.Update(1.5f, emptyFields, planet);
                    yield return null;
                }
            }
            finally
            {
                feedback.Dispose();
                for (int i = 0; i < createdMoves.Count; i++) Object.Destroy(createdMoves[i]);
                for (int i = 0; i < ownedMats.Count; i++) Object.Destroy(ownedMats[i]);
                Object.Destroy(stage);
            }
        }

        private static Bounds MeasureRendererBounds(GameObject root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            bool hasBounds = false;
            Bounds combined = default;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (!renderers[i].enabled) continue;
                if (!hasBounds)
                {
                    combined = renderers[i].bounds;
                    hasBounds = true;
                }
                else
                {
                    combined.Encapsulate(renderers[i].bounds);
                }
            }

            return hasBounds ? combined : new Bounds(root.transform.position, Vector3.one);
        }
    }
}
#endif
