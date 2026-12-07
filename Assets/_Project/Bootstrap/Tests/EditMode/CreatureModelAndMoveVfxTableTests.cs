using System;
using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.WorldGen;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Cosmimera.Bootstrap.Tests.EditMode
{
    public sealed class CreatureModelAndMoveVfxTableTests
    {
        private static readonly string[] ExpectedCreatureLines =
        {
            "starter_sun_line",
            "starter_moon_line",
            "starter_star_line",
            "line_fire_runepanda",
        };

        private static readonly string[] ExpectedMoveIds =
        {
            "light_wheatfield_foxfire",
            "light_nine_rose_helios",
            "shadow_boa_devour",
            "shadow_ouroboros_eclipse",
            "thunder_b612_starfall",
            "thunder_airavata_astral_storm",
        };

        private static CreatureDef MakeCreatureDef(string lineId, CreatureStage stage, CreatureSizeClass sizeClass)
        {
            var def = ScriptableObject.CreateInstance<CreatureDef>();
            var so = new SerializedObject(def);
            so.FindProperty("lineId").stringValue = lineId;
            so.FindProperty("stage").enumValueIndex = (int)stage;
            so.FindProperty("sizeClass").enumValueIndex = (int)sizeClass;
            so.ApplyModifiedPropertiesWithoutUndo();
            return def;
        }

        [Test]
        public void CreatureModelTable_TryFind_matches_line_and_stage()
        {
            var table = ScriptableObject.CreateInstance<CreatureModelTable>();
            var go = new GameObject("MockModel");
            try
            {
                table.SetEntries(new List<CreatureModelEntry>
                {
                    new CreatureModelEntry(
                        "starter_sun_line", CreatureStage.Juvenile, go,
                        null, null, null, null, null, null, null, null, null, null,
                        0.72f, 0f),
                });

                Assert.That(table.TryFind("starter_sun_line", CreatureStage.Juvenile, out CreatureModelEntry found), Is.True);
                Assert.That(found.modelPrefab, Is.SameAs(go));
                Assert.That(table.TryFind("starter_sun_line", CreatureStage.Adult, out _), Is.False);
                Assert.That(table.TryFind("starter_moon_line", CreatureStage.Juvenile, out _), Is.False);
                Assert.That(table.TryFind(null, CreatureStage.Juvenile, out _), Is.False);
                Assert.That(table.TryFind(string.Empty, CreatureStage.Juvenile, out _), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(table);
            }
        }

        [Test]
        public void MoveVfxTable_TryFind_and_CarrierScaleFor_handle_all_size_classes()
        {
            var table = ScriptableObject.CreateInstance<MoveVfxTable>();
            try
            {
                var entry = new MoveVfxEntry(
                    "light_wheatfield_foxfire", null, null, 1.8f, 14f, "ranged_fan",
                    0.8f, 0.9f, 1.0f, 1.15f, 1.35f, 0.65f);
                table.SetEntries(new List<MoveVfxEntry> { entry });

                Assert.That(table.TryFind("light_wheatfield_foxfire", out MoveVfxEntry hit), Is.True);
                Assert.That(table.TryFind("missing_move", out _), Is.False);
                Assert.That(table.TryFind(null, out _), Is.False);

                Assert.That(MoveVfxTable.CarrierScaleFor(hit, null), Is.EqualTo(0.65f).Within(1e-5f));
                Assert.That(MoveVfxTable.CarrierScaleFor(hit, CreatureSizeClass.XS), Is.EqualTo(0.8f).Within(1e-5f));
                Assert.That(MoveVfxTable.CarrierScaleFor(hit, CreatureSizeClass.S), Is.EqualTo(0.9f).Within(1e-5f));
                Assert.That(MoveVfxTable.CarrierScaleFor(hit, CreatureSizeClass.M), Is.EqualTo(1.0f).Within(1e-5f));
                Assert.That(MoveVfxTable.CarrierScaleFor(hit, CreatureSizeClass.L), Is.EqualTo(1.15f).Within(1e-5f));
                Assert.That(MoveVfxTable.CarrierScaleFor(hit, CreatureSizeClass.XL), Is.EqualTo(1.35f).Within(1e-5f));

                var zeroEntry = new MoveVfxEntry("x", null, null, 1f, 1f, "", 0f, 0f, 0f, 0f, 0f, 0f);
                Assert.That(MoveVfxTable.CarrierScaleFor(zeroEntry, null), Is.EqualTo(1f).Within(1e-5f));
                Assert.That(MoveVfxTable.CarrierScaleFor(zeroEntry, CreatureSizeClass.L), Is.EqualTo(1f).Within(1e-5f));
            }
            finally
            {
                Object.DestroyImmediate(table);
            }
        }

        [Test]
        public void GlbCreatureViewFactory_ComputeScale_scales_by_body_radius_role_and_look_and_enforces_Pre()
        {
            CreatureDef sDef = MakeCreatureDef("starter_sun_line", CreatureStage.Juvenile, CreatureSizeClass.S);
            CreatureDef lDef = MakeCreatureDef("starter_sun_line", CreatureStage.Adult, CreatureSizeClass.L);
            try
            {
                var normal = new CreatureViewRequest(sDef, true, SpawnRole.Normal, 0.4f);
                Assert.That(GlbCreatureViewFactory.ComputeScale(normal), Is.EqualTo(1.0f).Within(1e-5f));

                var elite = new CreatureViewRequest(sDef, false, SpawnRole.Elite, 0.5f);
                Assert.That(GlbCreatureViewFactory.ComputeScale(elite), Is.EqualTo(1.25f).Within(1e-5f));

                var boss = new CreatureViewRequest(lDef, false, SpawnRole.Boss, 1.65f);
                Assert.That(GlbCreatureViewFactory.ComputeScale(boss), Is.EqualTo(1.5f).Within(1e-5f));

                var look = new IndividualLook(1080, 0, InjuryMarks.None);
                var sized = new CreatureViewRequest(sDef, true, SpawnRole.Normal, 0.4f, look);
                Assert.That(GlbCreatureViewFactory.ComputeScale(sized), Is.EqualTo(1.08f).Within(1e-5f));

                Assert.Throws<ContractException>(() =>
                    GlbCreatureViewFactory.ComputeScale(new CreatureViewRequest(null, true, SpawnRole.Normal, 0.4f)));
                Assert.Throws<ContractException>(() =>
                    GlbCreatureViewFactory.ComputeScale(new CreatureViewRequest(sDef, true, SpawnRole.Normal, 0f)));
                Assert.Throws<ContractException>(() =>
                    GlbCreatureViewFactory.ComputeScale(new CreatureViewRequest(sDef, true, SpawnRole.Normal, 0.4f, default)));
            }
            finally
            {
                Object.DestroyImmediate(sDef);
                Object.DestroyImmediate(lDef);
            }
        }

        [Test]
        public void Built_CreatureModelTable_asset_contains_all_16_glb_forms_with_clips_and_grounded_bounds()
        {
            var table = AssetDatabase.LoadAssetAtPath<CreatureModelTable>(CreatureModelTableBuilder.TableAssetPath);
            Assert.That(table, Is.Not.Null);
            Assert.That(table.Entries.Count, Is.EqualTo(16));

            CreatureStage[] stages =
            {
                CreatureStage.Juvenile,
                CreatureStage.Adolescent,
                CreatureStage.Adult,
                CreatureStage.Overload,
            };

            foreach (string line in ExpectedCreatureLines)
            {
                foreach (CreatureStage stage in stages)
                {
                    Assert.That(table.TryFind(line, stage, out CreatureModelEntry entry), Is.True,
                        $"Missing {line} {stage}");
                    Assert.That(entry.modelPrefab, Is.Not.Null, $"{line} {stage} prefab");
                    Assert.That(entry.idleClip, Is.Not.Null, $"{line} {stage} idleClip");
                    Assert.That(entry.walkClip, Is.Not.Null, $"{line} {stage} walkClip");
                    Assert.That(entry.runClip, Is.Not.Null, $"{line} {stage} runClip");
                    Assert.That(entry.attackClip, Is.Not.Null, $"{line} {stage} attackClip");
                    Assert.That(entry.castClip, Is.Not.Null, $"{line} {stage} castClip");
                    Assert.That(entry.guardClip, Is.Not.Null, $"{line} {stage} guardClip");
                    Assert.That(entry.rollClip, Is.Not.Null, $"{line} {stage} rollClip");
                    Assert.That(entry.downClip, Is.Not.Null, $"{line} {stage} downClip");
                    Assert.That(entry.naturalHeightM, Is.GreaterThan(0f), $"{line} {stage} height");
                    Assert.That(Mathf.Abs(entry.naturalMinY), Is.LessThan(0.05f), $"{line} {stage} naturalMinY");
                }
            }
        }

        [Test]
        public void Built_MoveVfxTable_asset_contains_all_6_signature_moves_with_valid_meshes_and_clips()
        {
            var table = AssetDatabase.LoadAssetAtPath<MoveVfxTable>(MoveVfxTableBuilder.TableAssetPath);
            Assert.That(table, Is.Not.Null);
            Assert.That(table.Entries.Count, Is.EqualTo(6));

            foreach (string moveId in ExpectedMoveIds)
            {
                Assert.That(table.TryFind(moveId, out MoveVfxEntry entry), Is.True, $"Missing {moveId}");
                Assert.That(entry.prefab, Is.Not.Null, $"{moveId} prefab");
                Assert.That(entry.prefab.GetComponentsInChildren<MeshRenderer>(true).Length, Is.GreaterThan(0),
                    $"{moveId} should contain MeshRenderer children");
                Assert.That(entry.clip, Is.Not.Null, $"{moveId} clip");
                Assert.That(entry.clip.length, Is.GreaterThan(0.5f), $"{moveId} clip length");
                Assert.That(entry.durationSec, Is.GreaterThan(0f), $"{moveId} durationSec");
            }

            // Probe Foxfire_Orb_3 local displacement in Unity space to verify authored FBX forward axis.
            Assert.That(table.TryFind("light_wheatfield_foxfire", out MoveVfxEntry foxfire), Is.True);
            GameObject probe = Object.Instantiate(foxfire.prefab);
            try
            {
                Transform orb = probe.transform.Find("light_wheatfield_foxfire_Root/Foxfire_Orb_3")
                    ?? FindDeep(probe.transform, "Foxfire_Orb_3");
                Assert.That(orb, Is.Not.Null, "Foxfire_Orb_3 must exist in imported FBX");
                foxfire.clip.SampleAnimation(probe, 0f);
                Vector3 p0 = probe.transform.InverseTransformPoint(orb.position);
                foxfire.clip.SampleAnimation(probe, 1.0f);
                Vector3 p1 = probe.transform.InverseTransformPoint(orb.position);
                Vector3 delta = p1 - p0;
                Assert.That(delta.magnitude, Is.GreaterThan(1f), "Foxfire_Orb_3 should travel over time");
                Assert.That(delta.x, Is.LessThan(-1f), "Imported VFX FBX travels along local -X");
            }
            finally
            {
                Object.DestroyImmediate(probe);
            }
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
    }
}
