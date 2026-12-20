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
            Assert.That(catalog.Creatures.Count, Is.EqualTo(576), "144 unique evolution lines x 4 stages");
            Assert.That(catalog.GetCreatureLineIds().Count, Is.EqualTo(144));
            Assert.That(catalog.MoveVfx.Count, Is.EqualTo(269), "269 move VFX FBXs");

            Assert.That(catalog.TryFindCreature("cr_aqua_slime", CreatureStage.Juvenile, out CreatureStreamRecord slime), Is.True);
            Assert.That(slime.bundleName, Is.EqualTo("creatures/cr_aqua_slime.bundle"));
            Assert.That(slime.estimatedBytes, Is.GreaterThan(0));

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

            // FENCE: docs/tech-debt.md#P7-09-VFX-1 · 32 promoted catalog moves (30 p5_10_trial_boss_v2 signature
            // moves + 2 p5_12_blackhole_missing moves) await Forge VFX FBX delivery · remove entries as VFX land.
            var unexpectedMissingMoves = new List<string>();
            for (int i = 0; i < report.MissingCombatMoves.Count; i++)
            {
                string moveId = report.MissingCombatMoves[i];
                if (!PendingForgeVfxMoves.Contains(moveId))
                {
                    unexpectedMissingMoves.Add(moveId);
                }
            }

            Assert.That(unexpectedMissingMoves, Is.Empty,
                "GameData combat moves missing VFX: " + string.Join(", ", unexpectedMissingMoves));
            Assert.That(report.MissingCombatMoves.Count, Is.LessThanOrEqualTo(PendingForgeVfxMoves.Count));
        }

        private static readonly HashSet<string> PendingForgeVfxMoves = new HashSet<string>(StringComparer.Ordinal)
        {
            // p5_12_blackhole_missing--moves.json (2)
            "earth_tunnel_collapse",
            "wind_razor_broadcast",
            // p5_10_trial_boss_v2--moves.json (10 terrains x 3 stages = 30)
            "earth_trial_cave_strike", "earth_trial_cave_surge", "earth_trial_cave_cataclysm",
            "fire_trial_volcano_strike", "fire_trial_volcano_surge", "fire_trial_volcano_cataclysm",
            "ice_trial_ice_cap_strike", "ice_trial_ice_cap_surge", "ice_trial_ice_cap_cataclysm",
            "light_trial_temple_strike", "light_trial_temple_surge", "light_trial_temple_cataclysm",
            "metal_trial_laboratory_strike", "metal_trial_laboratory_surge", "metal_trial_laboratory_cataclysm",
            "shadow_trial_labyrinth_strike", "shadow_trial_labyrinth_surge", "shadow_trial_labyrinth_cataclysm",
            "thunder_trial_tower_strike", "thunder_trial_tower_surge", "thunder_trial_tower_cataclysm",
            "water_trial_deep_sea_strike", "water_trial_deep_sea_surge", "water_trial_deep_sea_cataclysm",
            "wind_trial_space_strike", "wind_trial_space_surge", "wind_trial_space_cataclysm",
            "wood_trial_rainforest_strike", "wood_trial_rainforest_surge", "wood_trial_rainforest_cataclysm",
        };
    }
}
