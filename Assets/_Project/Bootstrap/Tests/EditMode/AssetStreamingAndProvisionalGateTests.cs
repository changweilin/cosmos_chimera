using System;
using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Cosmimera.Bootstrap.Tests.EditMode
{
    public sealed class AssetStreamingAndProvisionalGateTests
    {
        [Test]
        public void Built_AssetStreamingCatalog_indexes_full_glb_and_vfx_catalog_without_hard_refs()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<AssetStreamingCatalog>(
                AssetStreamingCatalogBuilder.CatalogAssetPath);
            Assert.That(catalog, Is.Not.Null, "AssetStreamingCatalog.asset must be built");
            Assert.That(catalog.Creatures.Count, Is.EqualTo(600), "150 unique evolution lines x 4 stages");
            Assert.That(catalog.GetCreatureLineIds().Count, Is.EqualTo(150));
            Assert.That(catalog.MoveVfx.Count, Is.EqualTo(361), "361 move VFX FBXs");

            Assert.That(catalog.TryFindCreature("cr_aqua_slime", CreatureStage.Juvenile, out CreatureStreamRecord slime), Is.True);
            Assert.That(slime.bundleName, Is.EqualTo("creatures/cr_aqua_slime.bundle"));
            Assert.That(slime.assetPath, Does.Contain("/style05/"), "style05/ GLB should take priority over base GLB");
            Assert.That(slime.estimatedBytes, Is.GreaterThan(0));

            Assert.That(catalog.TryFindCreature("starter_sun_line", CreatureStage.Adult, out CreatureStreamRecord sun), Is.True);
            Assert.That(sun.assetPath, Does.Contain("/style05/"), "nested starter line should also prefer style05/ GLB");

            Assert.That(catalog.TryFindCreature("line_fire_blazelion", CreatureStage.Overload, out CreatureStreamRecord lion), Is.True);
            Assert.That(lion.bundleName, Is.EqualTo("creatures/line_fire_blazelion.bundle"));

            Assert.That(catalog.TryFindMoveVfx("earth_boulder_roll", out MoveVfxStreamRecord move), Is.True);
            Assert.That(move.bundleName, Is.EqualTo("vfx/earth_boulder_roll.bundle"));
            Assert.That(move.durationSec, Is.GreaterThan(0f));
        }

        [Test]
        public void Core_shader_variant_collection_and_policy_resolve_all_custom_shaders()
        {
            for (int i = 0; i < ShaderWarmupPolicy.CoreShaderNames.Length; i++)
            {
                string name = ShaderWarmupPolicy.CoreShaderNames[i];
                Assert.That(Shader.Find(name), Is.Not.Null, $"Core shader '{name}' failed to resolve via Shader.Find");
            }

            var svc = AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>(
                "Assets/_Project/Bootstrap/Demo/CosmimeraCoreShaders.shadervariants");
            Assert.That(svc, Is.Not.Null, "CosmimeraCoreShaders.shadervariants must be built");
            Assert.That(svc.shaderCount, Is.EqualTo(ShaderWarmupPolicy.CoreShaderNames.Length));
        }

        [Test]
        public void Provisional_asset_retirement_gate_passes_for_all_characters_creatures_and_combat_moves()
        {
            var charTable = AssetDatabase.LoadAssetAtPath<CharacterModelTable>(
                CharacterModelTableBuilder.TableAssetPath);
            Assert.That(charTable, Is.Not.Null);
            Assert.That(charTable.Entries.Count, Is.EqualTo(3));

            var charStates = new List<(string, bool)>(charTable.Entries.Count);
            for (int i = 0; i < charTable.Entries.Count; i++)
            {
                charStates.Add((charTable.Entries[i].id, charTable.Entries[i].isProvisional));
            }

            var catalog = AssetDatabase.LoadAssetAtPath<AssetStreamingCatalog>(
                AssetStreamingCatalogBuilder.CatalogAssetPath);
            Assert.That(catalog, Is.Not.Null);

            var requiredLines = new HashSet<string>(StringComparer.Ordinal);
            foreach (string guid in AssetDatabase.FindAssets("t:CreatureDef", new[] { "Assets/_Project/Data" }))
            {
                var def = AssetDatabase.LoadAssetAtPath<CreatureDef>(AssetDatabase.GUIDToAssetPath(guid));
                if (def != null && !string.IsNullOrEmpty(def.LineId))
                {
                    requiredLines.Add(def.LineId);
                }
            }

            var requiredMoves = new HashSet<string>(StringComparer.Ordinal);
            foreach (string guid in AssetDatabase.FindAssets("t:MoveDef", new[] { "Assets/_Project/Data" }))
            {
                var def = AssetDatabase.LoadAssetAtPath<MoveDef>(AssetDatabase.GUIDToAssetPath(guid));
                if (def != null && !string.IsNullOrEmpty(def.Id))
                {
                    requiredMoves.Add(def.Id);
                }
            }

            Assert.That(requiredLines.Count, Is.GreaterThanOrEqualTo(39));
            Assert.That(requiredMoves.Count, Is.GreaterThanOrEqualTo(236));

            ProvisionalGateReport report = ProvisionalGateEvaluator.Evaluate(
                charStates,
                requiredLines,
                catalog.GetCreatureLineIds(),
                requiredMoves,
                catalog.GetMoveVfxIds());

            Assert.That(report.ProvisionalCharacters, Is.Empty,
                "Provisional characters remaining: " + string.Join(", ", report.ProvisionalCharacters));
            Assert.That(report.MissingCreatureLines, Is.Empty,
                "GameData creature lines missing GLB: " + string.Join(", ", report.MissingCreatureLines));

            Assert.That(report.MissingCombatMoves, Is.Empty,
                "GameData combat moves missing VFX: " + string.Join(", ", report.MissingCombatMoves));
        }
    }
}
