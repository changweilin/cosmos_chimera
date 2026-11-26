using System;
using System.Linq;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.WorldGen;
using Newtonsoft.Json.Linq;
using UMA;
using UMA.Editors.ModelToRace;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Cosmimera.EditorTools
{
    // REQ: docs/design/npc-world-races.md#uma-承載 (Q-A23 A) — the automaton is its own UMA race, built in Unity from the
    // human base's skeleton and the procedural frame, not from a MakeHuman base: a plated machine has no skin for the
    // MakeHuman keys to move. Its chassis shells, helm and fittings stay per-resident rigid parts (NpcMeshes.BuildParts).
    public static partial class NpcUmaRaces
    {
        // The automaton frame's thickness comes from the reference resident's own procedural radii (Retarget keeps each
        // vertex's offset from its bone); every other bone channel is a length, width or size of the borrowed human
        // skeleton. Each bone effect is zero at its channel's row value, so these two take the reference's values.
        static readonly string[] ChassisRadialChannels = { "body.bulk", "body.trunkWidth" };

        /// <summary>Base id of the automaton race of one sex ("npc_automaton_male").</summary>
        /// <remarks>Pre: none. Post: matches NpcUmaCapture's race lookup for NpcRace.Automaton. Side effects: none.</remarks>
        public static string ChassisId(NpcSex sex) => "npc_automaton_" + sex.ToString().ToLowerInvariant();

        /// <summary>The resident whose procedural frame becomes the automaton body slot of one sex.</summary>
        /// <remarks>
        /// Pre: none. Post: a pure adult automaton at the middle of the stature and bulk draws; same spec every call.
        /// Side effects: none.
        /// </remarks>
        public static NpcSpec ChassisReference(NpcSex sex) =>
            new NpcSpec(NpcRace.Automaton, NpcRole.None, sex, 0.4f, 0.85f, 0f, 0f, ArchRegion.Verdant, ArchEra.Agrarian,
                ArchRegion.Verdant, ArchEra.Agrarian, 0f, 0xC4A55150ul + (ulong)sex);

        static (string id, RaceData race, JObject row, JObject baked, string rig) BuildChassisRace(NpcSex sex, JObject bases)
        {
            string id = ChassisId(sex);
            string human = "npc_human_" + sex.ToString().ToLowerInvariant();
            string fbx = $"{BasesDir}/{human}.fbx";
            var humanRow = (JObject)bases[human] ?? throw new InvalidOperationException($"{id}: race_bases.json has no {human}");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(fbx) ?? throw new InvalidOperationException($"{id}: no {fbx}");
            NpcSpec spec = ChassisReference(sex);
            var source = Object.Instantiate(prefab);
            source.hideFlags = HideFlags.HideAndDontSave;
            source.name = id;
            Mesh frame = null;
            try
            {
                foreach (var t in source.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Root" && t != source.transform)
                        t.name = RigRoot;
                frame = ChassisFrame(source, spec, out int triangles);
                var plan = new ModelToRacePlan
                {
                    source = source, mode = ModelImportMode.NewRace, outputParent = RacesDir,
                    registerAssets = false, createAvatarPrefab = false,
                };
                plan.Scan();
                plan.name = id;
                plan.boneDNA = false;
                plan.blendshapeDNA = false;
                var race = ModelToRaceBuilder.Build(plan).race;
                PaintChassis(id);

                var row = (JObject)humanRow.DeepClone();
                NpcUmaRecipe reference = NpcMeshes.UmaRecipeOf(spec);
                for (int i = 0; i < NpcMeshes.UmaChannels.Count; i++)
                    if (ChassisRadialChannels.Contains(NpcMeshes.UmaChannels[i].Name))
                        ((JArray)row[NpcMeshes.UmaChannels[i].Name])[0] = reference.Dna(i);
                Debug.Log($"[NpcUmaRaces] {id} frame triangles={triangles} skeleton={human} chassis={NpcMeshes.ChassisOf(spec)}");
                // No keys: the frame is rigid, so only the bone channels move it.
                return (id, race, row, new JObject(), fbx);
            }
            finally
            {
                Object.DestroyImmediate(source);
                if (frame != null)
                    Object.DestroyImmediate(frame);
            }
        }

        // Swaps the human base's skin for the reference automaton's procedural frame (NpcMeshes.BuildBody), placed and
        // skinned on the same skeleton the way NpcUmaCapture fits parts: posed like the procedural rig, retargeted bone
        // segment by bone segment, bound, then carried back to the T bind pose with the bones. Returns the mesh to destroy.
        static Mesh ChassisFrame(GameObject source, NpcSpec spec, out int triangles)
        {
            var bones = source.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
            var human = source.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var bind = source.GetComponentsInChildren<Transform>(true).Select(t => (t, t.localPosition, t.localRotation, t.localScale)).ToList();
            var frame = NpcMeshes.BuildBody(spec, out var rig);
            frame.name = source.name + "_frame";
            NpcUmaCapture.Pose(bones, rig);
            // The human head gives the retarget its chin-to-crown, as a worn head would on a humanoid base.
            var body = NpcUmaCapture.Body.Sample(human);
            var segs = NpcUmaCapture.Retarget(frame, rig, bones, body, false);
            var shader = Shader.Find("Cosmimera/ToonOutlined") ?? throw new InvalidOperationException("Cosmimera/ToonOutlined shader not found");
            var mats = Enumerable.Range(0, frame.subMeshCount)
                .Select(i => new Material(shader) { name = i == 0 ? "skin_chassis" : "glow_chassis" }).ToArray();
            var smr = NpcUmaCapture.Bind(source, frame, segs, bones, mats, rig.H);
            smr.gameObject.name = "chassis";
            foreach (var (t, pos, rot, scale) in bind)
            {
                t.localPosition = pos;
                t.localRotation = rot;
                t.localScale = scale;
            }
            var rest = new Mesh();
            smr.BakeMesh(rest, true);
            frame.vertices = rest.vertices;
            frame.normals = rest.normals;
            Object.DestroyImmediate(rest);
            frame.RecalculateBounds();
            // UMA builds the avatar's skeleton from the slot's bone list, and Bind lists only the bones it weights: the
            // top bone (body.height scales it) and the fingers would be missing. The human skin's list is the whole rig.
            var all = human.OrderByDescending(r => r.bones.Length).First().bones;
            var remap = smr.bones.Select(b => Array.IndexOf(all, b)).ToArray();
            if (remap.Any(i => i < 0))
                throw new InvalidOperationException($"{source.name}: the frame rides a bone the human skin does not list");
            var weights = frame.boneWeights;
            for (int v = 0; v < weights.Length; v++)
            {
                var w = weights[v];
                w.boneIndex0 = remap[w.boneIndex0];
                w.boneIndex1 = remap[w.boneIndex1];
                weights[v] = w;
            }
            frame.boneWeights = weights;
            smr.bones = all;
            frame.bindposes = all.Select(b => b.worldToLocalMatrix * smr.transform.localToWorldMatrix).ToArray();
            foreach (var r in human)
                Object.DestroyImmediate(r.gameObject);
            triangles = frame.triangles.Length / 3;
            if (triangles == 0)
                throw new InvalidOperationException($"{source.name}: the procedural frame has no triangles");
            return frame;
        }

        /// <summary>Chin, crown and throat, in head bone space, of the human head the automaton frame of one sex was fitted to.</summary>
        /// <remarks>
        /// Why: the automaton body has no head of its own (helm and lights are parts), so whoever places its head parts
        /// measures this head instead, the one ChassisFrame mapped the frame's head end onto.
        /// Pre: the human base FBX of that sex is imported. Post: same values as ChassisFrame used. Side effects: none
        /// (instantiates and destroys the base).
        /// </remarks>
        internal static (Vector3 chin, Vector3 crown, Vector3 throat) ChassisHead(NpcSex sex)
        {
            string fbx = $"{BasesDir}/npc_human_{sex.ToString().ToLowerInvariant()}.fbx";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(fbx) ?? throw new InvalidOperationException($"no {fbx}");
            var go = Object.Instantiate(prefab);
            go.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                var head = go.GetComponentsInChildren<Transform>(true).First(t => t.name == "head");
                return NpcUmaCapture.HeadExtent(head, NpcUmaCapture.Body.Sample(go.GetComponentsInChildren<SkinnedMeshRenderer>(true)));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        // Cel-shaded like the other races; the plate colour is each resident's skin tone (NpcMeshes look: the frame
        // metal), set through _BaseColor, so the material stays white.
        static void PaintChassis(string id)
        {
            var shader = Shader.Find("Cosmimera/ToonOutlined") ?? throw new InvalidOperationException("Cosmimera/ToonOutlined shader not found");
            foreach (var path in AssetDatabase.FindAssets("t:Material", new[] { $"{RacesDir}/{id}" }).Select(AssetDatabase.GUIDToAssetPath))
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                bool glow = mat.name.Contains("glow_");
                mat.shader = shader;
                mat.SetColor("_BaseColor", Color.white);
                mat.SetColor("_Shadow", glow ? Color.white / 0.6f : new Color(0.78f, 0.78f, 0.86f, 1f));
                mat.SetFloat("_Bands", 2f);
                mat.SetFloat("_OutlineWidth", glow ? 0f : 0.0018f);
                mat.SetColor("_OutlineColor", new Color(0.16f, 0.11f, 0.12f, 1f));
                mat.SetFloat("_OutlineDepthBias", 0.006f);
                EditorUtility.SetDirty(mat);
            }
        }
    }
}
