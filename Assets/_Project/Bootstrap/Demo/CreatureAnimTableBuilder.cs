#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Builds <see cref="CreatureAnimTable"/> at <c>Assets/_Project/Bootstrap/Demo/CreatureAnimTable.asset</c>
    /// from <c>Data/_catalog/p5_13_catalog_131_anim_alignment.json</c> and
    /// <c>Data/creature-grip-anims/creature-grip-anims.json</c> (P5-13).
    /// </summary>
    /// <remarks>
    /// Pre: editor only; source JSON files present under project root <c>Data/</c>.
    /// Post: <see cref="TableAssetPath"/> created or updated and saved to disk.
    /// Side effects: reads JSON from <c>Data/</c> and writes Unity asset via AssetDatabase.
    /// </remarks>
    public static class CreatureAnimTableBuilder
    {
        public const string TableAssetPath = "Assets/_Project/Bootstrap/Demo/CreatureAnimTable.asset";
        public const string AlignmentJsonRelativePath = "Data/_catalog/p5_13_catalog_131_anim_alignment.json";
        public const string GripAnimsJsonRelativePath = "Data/creature-grip-anims/creature-grip-anims.json";

        /// <summary>Builds and saves <see cref="TableAssetPath"/>.</summary>
        /// <remarks>Pre: editor only. Post: non-null table saved to disk. Side effects: saves AssetDatabase.</remarks>
        [MenuItem("COSMIMERA/Build Creature Anim Table")]
        public static CreatureAnimTable Build()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string alignmentPath = Path.Combine(projectRoot, AlignmentJsonRelativePath);
            string gripAnimsPath = Path.Combine(projectRoot, GripAnimsJsonRelativePath);

            var gripModes = new List<CreatureGripModeSpec>(4);
            if (File.Exists(gripAnimsPath))
            {
                JArray gripArr = JArray.Parse(File.ReadAllText(gripAnimsPath));
                for (int i = 0; i < gripArr.Count; i++)
                {
                    if (!(gripArr[i] is JObject obj)) continue;
                    gripModes.Add(ParseGripMode(obj));
                }
            }

            string schemaVersion = string.Empty;
            string animSpecRef = string.Empty;
            var lines = new List<CreatureAnimLineEntry>(140);
            if (File.Exists(alignmentPath))
            {
                JObject root = JObject.Parse(File.ReadAllText(alignmentPath));
                schemaVersion = root.Value<string>("schema_version") ?? string.Empty;
                animSpecRef = root.Value<string>("anim_spec_ref") ?? string.Empty;

                if (root["lines"] is JArray linesArr)
                {
                    for (int i = 0; i < linesArr.Count; i++)
                    {
                        if (!(linesArr[i] is JObject lineObj)) continue;
                        lines.Add(ParseLine(lineObj));
                    }
                }
            }

            var table = AssetDatabase.LoadAssetAtPath<CreatureAnimTable>(TableAssetPath);
            if (table == null)
            {
                table = ScriptableObject.CreateInstance<CreatureAnimTable>();
                table.SetData(schemaVersion, animSpecRef, gripModes, lines);
                AssetDatabase.CreateAsset(table, TableAssetPath);
            }
            else
            {
                table.SetData(schemaVersion, animSpecRef, gripModes, lines);
                EditorUtility.SetDirty(table);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[CreatureAnimTableBuilder] Updated {TableAssetPath}: {lines.Count} lines ({table.TotalFormCount} forms), {gripModes.Count} grip modes.");
            return table;
        }

        /// <summary>Batchmode entry: <c>-executeMethod Cosmimera.Bootstrap.Demo.CreatureAnimTableBuilder.BuildBatch</c>.</summary>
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

        private static CreatureGripModeSpec ParseGripMode(JObject obj)
        {
            var clipSpecs = new List<CreatureGripClipSpec>();
            if (obj["clips"] is JArray clipsArr)
            {
                for (int i = 0; i < clipsArr.Count; i++)
                {
                    if (!(clipsArr[i] is JObject c)) continue;
                    string[] sockets = Array.Empty<string>();
                    if (c["active_sockets"] is JArray sockArr && sockArr.Count > 0)
                    {
                        sockets = new string[sockArr.Count];
                        for (int s = 0; s < sockArr.Count; s++)
                        {
                            sockets[s] = sockArr[s]?.Value<string>() ?? string.Empty;
                        }
                    }

                    clipSpecs.Add(new CreatureGripClipSpec(
                        c.Value<string>("action_id") ?? string.Empty,
                        c.Value<string>("category") ?? string.Empty,
                        c.Value<int?>("frames") ?? 0,
                        c.Value<int?>("duration_ms") ?? 0,
                        c.Value<bool?>("loop") ?? false,
                        c.Value<bool?>("unused") ?? false,
                        sockets));
                }
            }

            return new CreatureGripModeSpec(
                obj.Value<string>("id") ?? string.Empty,
                obj.Value<string>("grip_mode") ?? string.Empty,
                obj.Value<string>("rig_type") ?? "unity_generic",
                obj.Value<int?>("max_bones") ?? 120,
                obj.Value<int?>("fps") ?? 30,
                obj.Value<string>("egg_alignment_socket") ?? "Socket_EggCore",
                clipSpecs.ToArray());
        }

        private static CreatureAnimLineEntry ParseLine(JObject obj)
        {
            string folderId = obj.Value<string>("folder_id") ?? string.Empty;
            string canonicalLineId = obj.Value<string>("canonical_line_id") ?? folderId;
            string gameDataLineId = !string.IsNullOrEmpty(folderId)
                ? AssetBundlePartitioner.CanonicalCreatureLineId(folderId)
                : canonicalLineId;

            string eggSocket = "Socket_EggCore";
            string socketR = "Socket_Weapon_R";
            string socketL = "Socket_Weapon_L";
            var stages = new List<CreatureAnimStageEntry>(4);

            if (obj["forms"] is JArray formsArr)
            {
                for (int i = 0; i < formsArr.Count; i++)
                {
                    if (!(formsArr[i] is JObject f)) continue;
                    if (!TryParseStage(f.Value<string>("stage"), out CreatureStage stage)) continue;

                    if (i == 0)
                    {
                        string egg = f.Value<string>("egg_alignment_socket");
                        if (!string.IsNullOrEmpty(egg)) eggSocket = egg;

                        if (f["sockets"] is JArray sockArr)
                        {
                            for (int s = 0; s < sockArr.Count; s++)
                            {
                                string sName = sockArr[s]?["name"]?.Value<string>();
                                if (string.IsNullOrEmpty(sName)) continue;
                                if (sName.EndsWith("_R", StringComparison.Ordinal)) socketR = sName;
                                else if (sName.EndsWith("_L", StringComparison.Ordinal)) socketL = sName;
                            }
                        }
                    }

                    stages.Add(new CreatureAnimStageEntry(
                        stage,
                        f.Value<string>("creature_id") ?? string.Empty,
                        f.Value<string>("glb_filename") ?? string.Empty,
                        f.Value<string>("clip_prefix") ?? string.Empty,
                        f.Value<string>("grip_anim_id") ?? string.Empty,
                        f.Value<string>("grip_mode") ?? string.Empty,
                        f.Value<int?>("required_clip_count") ?? 0));
                }
            }

            return new CreatureAnimLineEntry(
                folderId,
                canonicalLineId,
                gameDataLineId,
                obj.Value<string>("element") ?? string.Empty,
                obj.Value<string>("body_plan") ?? string.Empty,
                obj.Value<string>("default_grip_anim_id") ?? string.Empty,
                obj.Value<string>("default_grip_mode") ?? string.Empty,
                obj.Value<string>("rig_type") ?? "unity_generic",
                obj.Value<int?>("max_bones") ?? 120,
                obj.Value<int?>("fps") ?? 30,
                eggSocket,
                socketR,
                socketL,
                stages.ToArray());
        }

        private static bool TryParseStage(string raw, out CreatureStage stage)
        {
            switch ((raw ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "juvenile": stage = CreatureStage.Juvenile; return true;
                case "adolescent": stage = CreatureStage.Adolescent; return true;
                case "adult": stage = CreatureStage.Adult; return true;
                case "overload": stage = CreatureStage.Overload; return true;
                default: stage = default; return false;
            }
        }
    }
}
#endif
