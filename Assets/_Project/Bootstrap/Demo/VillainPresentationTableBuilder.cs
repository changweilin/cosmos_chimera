#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Cosmimera.GameData;
using Cosmimera.WorldGen;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Builds <see cref="VillainPresentationTable"/> at <c>Assets/_Project/Bootstrap/Demo/VillainPresentationTable.asset</c>
    /// by indexing Black Hole Party leaders, 19 villain creature lines, 22 villain move VFX, 40 Black Hole grunts,
    /// and 60 amateur battlers against <see cref="CharacterModelTable"/>, <see cref="AssetStreamingCatalog"/>,
    /// and <see cref="CreatureAnimTable"/> (P5-12).
    /// </summary>
    /// <remarks>
    /// Pre: editor only.
    /// Post: <see cref="TableAssetPath"/> created/updated and saved.
    /// Side effects: reads catalog JSON files and writes Unity asset via AssetDatabase.
    /// </remarks>
    public static class VillainPresentationTableBuilder
    {
        public const string TableAssetPath = "Assets/_Project/Bootstrap/Demo/VillainPresentationTable.asset";
        public const string LeadersJsonRelativePath = "Data/_incoming/p5-13-black-hole-19lines/p5-13-black-hole--leaders-symbolic_audited.json";
        public const string VillainCreaturesJsonRelativePath = "Data/_catalog/creatures/p5_12_blackhole_19lines--creatures.json";
        public const string VillainMovesJsonRelativePath = "Data/_catalog/moves/p5_12_blackhole_19lines--moves.json";

        /// <summary>Builds and saves <see cref="TableAssetPath"/>.</summary>
        /// <remarks>Pre: editor only. Post: non-null table saved to disk. Side effects: saves AssetDatabase.</remarks>
        [MenuItem("COSMIMERA/Build Villain & Trainer Presentation Table")]
        public static VillainPresentationTable Build()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var charTable = AssetDatabase.LoadAssetAtPath<CharacterModelTable>(CharacterModelTableBuilder.TableAssetPath);
            var streamCatalog = AssetDatabase.LoadAssetAtPath<AssetStreamingCatalog>(AssetStreamingCatalogBuilder.CatalogAssetPath);
            var animTable = AssetDatabase.LoadAssetAtPath<CreatureAnimTable>(CreatureAnimTableBuilder.TableAssetPath);

            var leaders = BuildLeaders(Path.Combine(projectRoot, LeadersJsonRelativePath), charTable, streamCatalog, animTable);
            var villainLines = BuildVillainLines(Path.Combine(projectRoot, VillainCreaturesJsonRelativePath), streamCatalog, animTable);
            var villainMoves = BuildVillainMoves(Path.Combine(projectRoot, VillainMovesJsonRelativePath), streamCatalog);
            var trainerArchetypes = BuildTrainerArchetypes();

            var table = AssetDatabase.LoadAssetAtPath<VillainPresentationTable>(TableAssetPath);
            if (table == null)
            {
                table = ScriptableObject.CreateInstance<VillainPresentationTable>();
                table.SetData(leaders, villainLines, villainMoves, trainerArchetypes);
                AssetDatabase.CreateAsset(table, TableAssetPath);
            }
            else
            {
                table.SetData(leaders, villainLines, villainMoves, trainerArchetypes);
                EditorUtility.SetDirty(table);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[VillainPresentationTableBuilder] Updated {TableAssetPath}: {leaders.Count} leaders, {villainLines.Count} villain lines, {villainMoves.Count} villain moves, {trainerArchetypes.Count} procedural trainers.");
            return table;
        }

        /// <summary>Batchmode entry: <c>-executeMethod Cosmimera.Bootstrap.Demo.VillainPresentationTableBuilder.BuildBatch</c>.</summary>
        /// <remarks>Pre: batchmode. Post: exits 0 on success, 1 on error. Side effects: saves asset and exits Editor.</remarks>
        public static void BuildBatch()
        {
            try
            {
                Build();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        private static List<BlackHoleLeaderPresentationEntry> BuildLeaders(
            string jsonPath,
            CharacterModelTable charTable,
            AssetStreamingCatalog streamCatalog,
            CreatureAnimTable animTable)
        {
            var list = new List<BlackHoleLeaderPresentationEntry>(5);
            if (!File.Exists(jsonPath))
            {
                return list;
            }

            JObject root = JObject.Parse(File.ReadAllText(jsonPath));
            if (!(root["leader_symbolic_lines"] is JArray arr))
            {
                return list;
            }

            for (int i = 0; i < arr.Count; i++)
            {
                if (!(arr[i] is JObject obj)) continue;
                string charId = obj.Value<string>("character_id") ?? string.Empty;
                string name = obj.Value<string>("character_name") ?? charId;
                string role = obj.Value<string>("character_role") ?? string.Empty;
                string lineId = obj.Value<string>("symbolic_line_id") ?? string.Empty;
                string primaryOverride = obj.Value<string>("primary_element");
                string element = !string.IsNullOrWhiteSpace(primaryOverride)
                    ? primaryOverride
                    : (obj.Value<string>("element") ?? string.Empty);
                string secondary = obj.Value<string>("secondary_element") ?? string.Empty;

                var pairedMoves = new List<string>(2);
                if (obj["paired_moves"] is JArray movesArr)
                {
                    for (int m = 0; m < movesArr.Count; m++)
                    {
                        string mv = movesArr[m]?.Value<string>();
                        if (!string.IsNullOrEmpty(mv)) pairedMoves.Add(mv);
                    }
                }

                var stageIds = new List<string>(4);
                if (animTable != null &&
                    animTable.TryFindStage(lineId, CreatureStage.Juvenile, out CreatureAnimStageEntry st0) &&
                    !string.IsNullOrEmpty(st0.creatureId) &&
                    animTable.TryFindStage(lineId, CreatureStage.Adolescent, out CreatureAnimStageEntry st1) &&
                    !string.IsNullOrEmpty(st1.creatureId) &&
                    animTable.TryFindStage(lineId, CreatureStage.Adult, out CreatureAnimStageEntry st2) &&
                    !string.IsNullOrEmpty(st2.creatureId) &&
                    animTable.TryFindStage(lineId, CreatureStage.Overload, out CreatureAnimStageEntry st3) &&
                    !string.IsNullOrEmpty(st3.creatureId))
                {
                    stageIds.Add(st0.creatureId);
                    stageIds.Add(st1.creatureId);
                    stageIds.Add(st2.creatureId);
                    stageIds.Add(st3.creatureId);
                }
                else if (obj["stages"] is JObject stagesObj)
                {
                    AddStageId(stagesObj, "juvenile", stageIds);
                    AddStageId(stagesObj, "adolescent", stageIds);
                    AddStageId(stagesObj, "adult", stageIds);
                    AddStageId(stagesObj, "overload", stageIds);
                }

                bool hasCharModel = charTable != null && charTable.FindPrefab(charId) != null;
                bool hasGlb = HasAllFourStages(streamCatalog, lineId);
                bool hasAllVfx = pairedMoves.Count > 0 && streamCatalog != null;
                if (hasAllVfx)
                {
                    for (int m = 0; m < pairedMoves.Count; m++)
                    {
                        if (!streamCatalog.TryFindMoveVfx(pairedMoves[m], out _))
                        {
                            hasAllVfx = false;
                            break;
                        }
                    }
                }

                list.Add(new BlackHoleLeaderPresentationEntry(
                    charId,
                    name,
                    role,
                    DepartmentFromCharacterId(charId),
                    lineId,
                    element,
                    secondary,
                    pairedMoves.ToArray(),
                    stageIds.ToArray(),
                    hasCharModel,
                    hasGlb,
                    hasAllVfx));
            }

            return list;
        }

        private static List<VillainCreatureLinePresentationEntry> BuildVillainLines(
            string jsonPath,
            AssetStreamingCatalog streamCatalog,
            CreatureAnimTable animTable)
        {
            var list = new List<VillainCreatureLinePresentationEntry>(19);
            if (!File.Exists(jsonPath))
            {
                return list;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            JToken token = JToken.Parse(File.ReadAllText(jsonPath));
            JArray arr = token as JArray ?? token["creatures"] as JArray;
            if (arr == null)
            {
                return list;
            }

            for (int i = 0; i < arr.Count; i++)
            {
                if (!(arr[i] is JObject obj)) continue;
                string lineId = obj.Value<string>("line_id") ?? string.Empty;
                if (string.IsNullOrEmpty(lineId) || !seen.Add(lineId)) continue;

                string element = ExtractPrimaryElement(obj);
                bool hasGlb = HasAllFourStages(streamCatalog, lineId);
                CreatureAnimLineEntry animEntry = default;
                bool hasAnim = animTable != null && animTable.TryFindLine(lineId, out animEntry);
                string gripMode = hasAnim ? animEntry.defaultGripMode : string.Empty;

                list.Add(new VillainCreatureLinePresentationEntry(
                    lineId,
                    element,
                    gripMode,
                    hasGlb,
                    hasAnim));
            }

            list.Sort((a, b) => string.Compare(a.lineId, b.lineId, StringComparison.Ordinal));
            return list;
        }

        private static List<VillainMovePresentationEntry> BuildVillainMoves(
            string jsonPath,
            AssetStreamingCatalog streamCatalog)
        {
            var list = new List<VillainMovePresentationEntry>(22);
            if (!File.Exists(jsonPath))
            {
                return list;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            JToken token = JToken.Parse(File.ReadAllText(jsonPath));
            JArray arr = token as JArray ?? token["moves"] as JArray;
            if (arr == null)
            {
                return list;
            }

            for (int i = 0; i < arr.Count; i++)
            {
                if (!(arr[i] is JObject obj)) continue;
                string moveId = obj.Value<string>("id") ?? string.Empty;
                if (string.IsNullOrEmpty(moveId) || !seen.Add(moveId)) continue;

                string element = obj.Value<string>("element") ?? string.Empty;
                bool hasVfx = streamCatalog != null && streamCatalog.TryFindMoveVfx(moveId, out _);
                list.Add(new VillainMovePresentationEntry(moveId, element, hasVfx));
            }

            list.Sort((a, b) => string.Compare(a.moveId, b.moveId, StringComparison.Ordinal));
            return list;
        }

        private static List<TrainerArchetypePresentationEntry> BuildTrainerArchetypes()
        {
            IReadOnlyList<TrainerProfessionSpec> all = TrainerPlanner.AllProfessions;
            var list = new List<TrainerArchetypePresentationEntry>(100);

            for (int i = 0; i < all.Count; i++)
            {
                TrainerProfessionSpec prof = all[i];
                if (prof.Origin != TrainerOriginKind.AmateurBattler &&
                    prof.Origin != TrainerOriginKind.VillainGrunt)
                {
                    continue;
                }

                NpcArchetypeKind kind = prof.Origin == TrainerOriginKind.AmateurBattler
                    ? NpcArchetypeKind.AmateurBattler
                    : NpcArchetypeKind.VillainGrunt;
                BlackHoleDept dept = kind == NpcArchetypeKind.VillainGrunt
                    ? DepartmentFromCharacterId(prof.Id)
                    : BlackHoleDept.None;
                int primary = prof.ElementBias != null && prof.ElementBias.Count > 0 ? (int)prof.ElementBias[0] : -1;
                int secondary = prof.ElementBias != null && prof.ElementBias.Count > 1 ? (int)prof.ElementBias[1] : -1;
                NpcSex sex = prof.FixedSex ?? NpcSex.Male;

                list.Add(new TrainerArchetypePresentationEntry(
                    prof.Id, kind, dept, primary, secondary, sex));
            }

            return list;
        }

        private static BlackHoleDept DepartmentFromCharacterId(string characterId)
        {
            if (string.IsNullOrEmpty(characterId)) return BlackHoleDept.None;
            if (characterId.IndexOf("scout", StringComparison.OrdinalIgnoreCase) >= 0) return BlackHoleDept.Scout;
            if (characterId.IndexOf("tech", StringComparison.OrdinalIgnoreCase) >= 0) return BlackHoleDept.Tech;
            if (characterId.IndexOf("enforcer", StringComparison.OrdinalIgnoreCase) >= 0) return BlackHoleDept.Enforcer;
            if (characterId.IndexOf("vanguard", StringComparison.OrdinalIgnoreCase) >= 0) return BlackHoleDept.Vanguard;
            // Chairman wears Enforcer-tier high collar & full cape regalia until dedicated model lands.
            if (characterId.IndexOf("chairman", StringComparison.OrdinalIgnoreCase) >= 0) return BlackHoleDept.Enforcer;
            return BlackHoleDept.None;
        }

        private static bool HasAllFourStages(AssetStreamingCatalog streamCatalog, string lineId) =>
            streamCatalog != null &&
            streamCatalog.TryFindCreature(lineId, CreatureStage.Juvenile, out _) &&
            streamCatalog.TryFindCreature(lineId, CreatureStage.Adolescent, out _) &&
            streamCatalog.TryFindCreature(lineId, CreatureStage.Adult, out _) &&
            streamCatalog.TryFindCreature(lineId, CreatureStage.Overload, out _);

        private static void AddStageId(JObject stagesObj, string key, List<string> output)
        {
            string id = stagesObj.Value<string>(key);
            if (!string.IsNullOrEmpty(id))
            {
                output.Add(id);
            }
        }

        private static string ExtractPrimaryElement(JObject obj)
        {
            string direct = obj.Value<string>("element");
            if (!string.IsNullOrEmpty(direct)) return direct;

            if (obj["mastery"] is JObject mastery)
            {
                string bestKey = string.Empty;
                int bestVal = -1;
                foreach (JProperty prop in mastery.Properties())
                {
                    int val = prop.Value.Type == JTokenType.Integer ? prop.Value.Value<int>() : 0;
                    if (val > bestVal)
                    {
                        bestVal = val;
                        bestKey = prop.Name;
                    }
                }

                return bestKey;
            }

            return string.Empty;
        }
    }
}
#endif
