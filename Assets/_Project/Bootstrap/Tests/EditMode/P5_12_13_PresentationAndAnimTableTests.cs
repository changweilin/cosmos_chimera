using System;
using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.WorldGen;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Cosmimera.Bootstrap.Tests.EditMode
{
    public sealed class P5_12_13_PresentationAndAnimTableTests
    {
        private static CreatureDef MakeCreatureDef(string lineId, CreatureStage stage, CreatureSizeClass sizeClass)
        {
            var def = ScriptableObject.CreateInstance<CreatureDef>();
            var so = new SerializedObject(def);
            so.FindProperty("id").stringValue = $"{lineId}_{stage.ToString().ToLowerInvariant()}";
            so.FindProperty("lineId").stringValue = lineId;
            so.FindProperty("stage").enumValueIndex = (int)stage;
            so.FindProperty("sizeClass").enumValueIndex = (int)sizeClass;
            so.ApplyModifiedPropertiesWithoutUndo();
            return def;
        }

        [Test]
        public void Built_CreatureAnimTable_indexes_all_131_lines_524_forms_and_3_grip_modes()
        {
            var table = AssetDatabase.LoadAssetAtPath<CreatureAnimTable>(CreatureAnimTableBuilder.TableAssetPath);
            Assert.That(table, Is.Not.Null, "CreatureAnimTable.asset must be built");
            Assert.That(table.Lines.Count, Is.EqualTo(131));
            Assert.That(table.TotalFormCount, Is.EqualTo(524));
            Assert.That(table.GripModes.Count, Is.EqualTo(3));

            Assert.That(table.TryFindGripMode("grip_anim_two_handed", out CreatureGripModeSpec twoHand), Is.True);
            Assert.That(twoHand.clips.Length, Is.EqualTo(28));
            Assert.That(table.TryFindGripMode("dual_wield", out CreatureGripModeSpec dual), Is.True);
            Assert.That(dual.clips.Length, Is.EqualTo(40));
            Assert.That(table.TryFindGripMode("one_hand_shield", out CreatureGripModeSpec shield), Is.True);
            Assert.That(shield.clips.Length, Is.EqualTo(28));

            string[] probeLines =
            {
                "cr_aqua_slime",
                "ch_1st_batch_aqua_slime",
                "line_fire_blazelion",
                "line_metal_anvil_rhino",
                "line_shadow_needlebat",
                "line_shadow_obsidian_king",
                "starter_sun_line",
            };
            foreach (string line in probeLines)
            {
                Assert.That(table.TryFindLine(line, out CreatureAnimLineEntry entry), Is.True, $"Missing {line}");
                Assert.That(entry.defaultGripMode, Is.Not.Empty, $"{line} grip mode");
                Assert.That(entry.eggAlignmentSocket, Is.EqualTo("Socket_EggCore"), $"{line} egg socket");
                Assert.That(entry.stages.Length, Is.EqualTo(4), $"{line} stage count");
                Assert.That(table.TryFindStage(line, CreatureStage.Overload, out CreatureAnimStageEntry ov), Is.True);
                Assert.That(ov.clipPrefix, Is.EqualTo("cr_overload_"));
            }

            Assert.That(CreatureAnimTable.ResolveClipSlotKey("Idle"), Is.EqualTo("idle"));
            Assert.That(CreatureAnimTable.ResolveClipSlotKey("cr_juvenile_idle"), Is.EqualTo("idle"));
            Assert.That(CreatureAnimTable.ResolveClipSlotKey("cr_adult_attack_light"), Is.EqualTo("attack"));
            Assert.That(CreatureAnimTable.ResolveClipSlotKey("cr_overload_follow_dash"), Is.EqualTo("run"));
            Assert.That(CreatureAnimTable.ResolveClipSlotKey("cr_adult_ranged_cast"), Is.EqualTo("cast"));
            Assert.That(CreatureAnimTable.ResolveClipSlotKey("unknown_clip_xyz"), Is.Empty);

            var scratch = ScriptableObject.CreateInstance<CreatureAnimTable>();
            try
            {
                Assert.Throws<ContractException>(() =>
                    scratch.SetData("2.0", "spec", null, new List<CreatureAnimLineEntry>()));
                Assert.Throws<ContractException>(() =>
                    scratch.SetData("2.0", "spec", new List<CreatureGripModeSpec>(), null));
            }
            finally
            {
                Object.DestroyImmediate(scratch);
            }
        }

        [Test]
        public void Built_VillainPresentationTable_indexes_5_leaders_19_lines_22_moves_and_100_trainers()
        {
            var table = AssetDatabase.LoadAssetAtPath<VillainPresentationTable>(
                VillainPresentationTableBuilder.TableAssetPath);
            Assert.That(table, Is.Not.Null, "VillainPresentationTable.asset must be built");
            Assert.That(table.Leaders.Count, Is.EqualTo(5));
            Assert.That(table.VillainLines.Count, Is.EqualTo(19));
            Assert.That(table.VillainMoves.Count, Is.EqualTo(22));
            Assert.That(table.TrainerArchetypes.Count, Is.EqualTo(100));

            var animTable = AssetDatabase.LoadAssetAtPath<CreatureAnimTable>(CreatureAnimTableBuilder.TableAssetPath);
            Assert.That(animTable, Is.Not.Null, "CreatureAnimTable.asset must be built");

            for (int i = 0; i < table.Leaders.Count; i++)
            {
                BlackHoleLeaderPresentationEntry leader = table.Leaders[i];
                Assert.That(leader.hasSymbolicGlb, Is.True, $"{leader.characterId} symbolic GLB missing");
                Assert.That(leader.hasAllPairedMoveVfx, Is.True, $"{leader.characterId} paired move VFX missing");
                Assert.That(leader.pairedMoveIds.Length, Is.EqualTo(2), $"{leader.characterId} paired moves");
                Assert.That(leader.stageCreatureIds.Length, Is.EqualTo(4), $"{leader.characterId} stage creatures");
                Assert.That(leader.primaryElement, Is.Not.Empty, $"{leader.characterId} primaryElement missing");
                Assert.That(leader.secondaryElement, Is.Not.Empty, $"{leader.characterId} secondaryElement missing");
                Assert.That(leader.primaryElement, Is.Not.EqualTo(leader.secondaryElement),
                    $"{leader.characterId} primary and secondary elements must be distinct");

                for (int s = 0; s < 4; s++)
                {
                    Assert.That(animTable.TryFindStage(leader.symbolicLineId, (CreatureStage)s, out CreatureAnimStageEntry st),
                        Is.True, $"{leader.characterId} missing anim stage {(CreatureStage)s} for {leader.symbolicLineId}");
                    Assert.That(leader.stageCreatureIds[s], Is.EqualTo(st.creatureId),
                        $"{leader.characterId} stage {(CreatureStage)s} mismatch vs CreatureAnimTable");
                }
            }

            Assert.That(table.TryFindLeader("evelyn_kovacs", out BlackHoleLeaderPresentationEntry tech), Is.True);
            Assert.That(tech.symbolicLineId, Is.EqualTo("line_water_abyssal_kraken"));
            Assert.That(tech.primaryElement, Is.EqualTo("water"));
            Assert.That(tech.secondaryElement, Is.EqualTo("thunder"));
            Assert.That(tech.stageCreatureIds, Is.EqualTo(new[]
            {
                "water_abyssal_tentacle",
                "water_tidal_kraken",
                "water_abyssal_kraken",
                "water_overload_kraken_lord",
            }));

            var battleLeaders = new List<BlackHoleLeaderPresentationEntry>(2);
            table.GetLeadersForBattle(BlackHoleCoreBattleId.SingularityPalace_Phase1_OuterCurtain, battleLeaders);
            Assert.That(battleLeaders.Count, Is.EqualTo(2), "Phase 1 must pair Scout + Vanguard leaders");

            battleLeaders.Clear();
            table.GetLeadersForBattle(BlackHoleCoreBattleId.SingularityPalace_Phase2_InnerVault, battleLeaders);
            Assert.That(battleLeaders.Count, Is.EqualTo(2), "Phase 2 must pair Enforcer + Tech leaders");

            Assert.That(table.TryFindPrimaryLeaderForBattle(
                BlackHoleCoreBattleId.SingularityPalace_Phase3_ChessboardFinale,
                out BlackHoleLeaderPresentationEntry chairman), Is.True);
            Assert.That(chairman.characterId, Is.EqualTo("chr_blackhole_chairman_nihilus"));
            Assert.That(chairman.symbolicLineId, Is.EqualTo("line_shadow_obsidian_king"));

            for (int i = 0; i < table.VillainLines.Count; i++)
            {
                VillainCreatureLinePresentationEntry vl = table.VillainLines[i];
                Assert.That(vl.hasGlbInStreamingCatalog, Is.True, $"{vl.lineId} GLB missing");
                Assert.That(vl.hasAnimAlignment, Is.True, $"{vl.lineId} anim alignment missing");
                Assert.That(vl.gripMode, Is.Not.Empty, $"{vl.lineId} grip mode missing");
            }

            for (int i = 0; i < table.VillainMoves.Count; i++)
            {
                VillainMovePresentationEntry vm = table.VillainMoves[i];
                Assert.That(vm.hasVfxInStreamingCatalog, Is.True, $"{vm.moveId} VFX FBX missing");
            }

            int amateurCount = 0;
            int gruntCount = 0;
            for (int i = 0; i < table.TrainerArchetypes.Count; i++)
            {
                TrainerArchetypePresentationEntry tr = table.TrainerArchetypes[i];
                if (tr.archetypeKind == NpcArchetypeKind.AmateurBattler) amateurCount++;
                else if (tr.archetypeKind == NpcArchetypeKind.VillainGrunt) gruntCount++;

                TrainerProfessionSpec prof = TrainerPlanner.ProfessionSpecFor(tr.professionId);
                Assert.That(prof.Id, Is.EqualTo(tr.professionId), $"TrainerPlanner missing {tr.professionId}");
            }

            Assert.That(amateurCount, Is.EqualTo(60));
            Assert.That(gruntCount, Is.EqualTo(40));

            Assert.Throws<ContractException>(() =>
                table.GetLeadersForBattle(BlackHoleCoreBattleId.LeaderDuel1_BaiyeCang, null));
        }

        [Test]
        public void All_131_CreatureAnimTable_lines_have_4_stages_in_AssetStreamingCatalog()
        {
            var animTable = AssetDatabase.LoadAssetAtPath<CreatureAnimTable>(CreatureAnimTableBuilder.TableAssetPath);
            var streamCatalog = AssetDatabase.LoadAssetAtPath<AssetStreamingCatalog>(
                AssetStreamingCatalogBuilder.CatalogAssetPath);
            Assert.That(animTable, Is.Not.Null, "CreatureAnimTable.asset must be built");
            Assert.That(streamCatalog, Is.Not.Null, "AssetStreamingCatalog.asset must be built");
            Assert.That(animTable.Lines.Count, Is.EqualTo(131));

            for (int i = 0; i < animTable.Lines.Count; i++)
            {
                CreatureAnimLineEntry line = animTable.Lines[i];
                for (int s = 0; s < 4; s++)
                {
                    var stage = (CreatureStage)s;
                    Assert.That(streamCatalog.TryFindCreature(line.gameDataLineId, stage, out CreatureStreamRecord rec),
                        Is.True, $"AssetStreamingCatalog missing {line.gameDataLineId} stage {stage}");
                    Assert.That(System.IO.File.Exists(rec.assetPath),
                        Is.True, $"Missing GLB on disk for {line.gameDataLineId} stage {stage}: {rec.assetPath}");
                }
            }
        }

        [Test]
        public void BlackHoleLeader_canonical_aliases_and_procedural_regalia_are_deterministic()
        {
            Assert.That(CharacterModelTable.CanonicalAssetId("helios_knox"), Is.EqualTo("chr_blackhole_chairman_nihilus"));
            Assert.That(CharacterModelTable.CanonicalAssetId("baiye_cang"), Is.EqualTo("chr_blackhole_leader_scout"));
            Assert.That(CharacterModelTable.CanonicalAssetId("sara_moretti"), Is.EqualTo("chr_blackhole_leader_vanguard"));
            Assert.That(CharacterModelTable.CanonicalAssetId("barba_ngu"), Is.EqualTo("chr_blackhole_leader_enforcer"));
            Assert.That(CharacterModelTable.CanonicalAssetId("evelyn_kovacs"), Is.EqualTo("chr_blackhole_leader_tech"));

            NpcSpec a = NpcMeshes.SpecForBlackHoleLeader("baiye_cang");
            NpcSpec b = NpcMeshes.SpecForBlackHoleLeader("chr_blackhole_leader_scout");
            Assert.That(a.Race, Is.EqualTo(NpcRace.Human));
            Assert.That(a.Role, Is.EqualTo(NpcRole.Leader));
            Assert.That(a.Archetype.Kind, Is.EqualTo(NpcArchetypeKind.VillainGrunt));
            Assert.That(a.Archetype.Department, Is.EqualTo(BlackHoleDept.Scout));
            Assert.That(a.Seed, Is.EqualTo(b.Seed));

            Assert.Throws<ContractException>(() => NpcMeshes.SpecForBlackHoleLeader(string.Empty));

            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var owned = new List<Object>();
            StoryCharacterView.Result built = StoryCharacterView.Build(
                "chr_blackhole_chairman_nihilus", "ChairmanTest", null, shader, owned);
            try
            {
                Assert.That(built.Root, Is.Not.Null);
                Assert.That(built.Root.transform.Find("StoryCursor"), Is.Not.Null);
                Assert.That(built.Stride, Is.Not.Null);
            }
            finally
            {
                Object.DestroyImmediate(built.Root);
                for (int i = 0; i < owned.Count; i++)
                {
                    if (owned[i] != null) Object.DestroyImmediate(owned[i]);
                }
            }
        }

        [Test]
        public void GlbCreatureViewFactory_resolves_130_line_and_blackhole_glbs_with_sockets_and_grip_mode()
        {
            var streamCatalog = AssetDatabase.LoadAssetAtPath<AssetStreamingCatalog>(
                AssetStreamingCatalogBuilder.CatalogAssetPath);
            var animTable = AssetDatabase.LoadAssetAtPath<CreatureAnimTable>(
                CreatureAnimTableBuilder.TableAssetPath);
            Assert.That(streamCatalog, Is.Not.Null);
            Assert.That(animTable, Is.Not.Null);

            var runtime = new AssetStreamingRuntime(PerformancePreset.SteamDeck800p);
            using var loader = new OnDemandAssetLoader(streamCatalog, runtime, allowEditorAssetDatabaseFallback: true);
            var factory = new GlbCreatureViewFactory(
                table: null,
                fallback: new PlaceholderCreatureViewFactory(null),
                toonShader: null,
                streamingLoader: loader,
                animTable: animTable);

            string[] lines =
            {
                "line_shadow_obsidian_king",
                "line_metal_anvil_rhino",
                "line_shadow_needlebat",
            };

            foreach (string lineId in lines)
            {
                CreatureDef def = MakeCreatureDef(lineId, CreatureStage.Juvenile, CreatureSizeClass.M);
                ICreatureView view = null;
                try
                {
                    view = factory.Create(new CreatureViewRequest(def, false, SpawnRole.Normal, 0.7f));
                    Assert.That(view, Is.InstanceOf<ICreatureSocketView>(), $"{lineId} must instantiate GLB view");
                    var socketView = (ICreatureSocketView)view;
                    Assert.That(socketView.GripMode, Is.Not.Empty, $"{lineId} grip mode");
                    Assert.That(socketView.BodyPlan, Is.Not.Empty, $"{lineId} body plan");
                    Assert.That(socketView.TryGetSocket("Socket_EggCore", out Transform eggSocket), Is.True,
                        $"{lineId} missing Socket_EggCore");
                    Assert.That(eggSocket, Is.Not.Null);
                    Assert.That(socketView.TryGetSocket("Socket_Mouth", out Transform mouthSocket), Is.True,
                        $"{lineId} missing Socket_Mouth");
                    Assert.That(mouthSocket, Is.Not.Null);
                }
                finally
                {
                    view?.Dispose();
                    Object.DestroyImmediate(def);
                }
            }
        }
    }
}
