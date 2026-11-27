using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.WorldGen;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Cosmimera.EditorTools
{
    /// <summary>Renders each NPC base as the procedural resident (before) beside the same resident on its UMA race (after).</summary>
    public static class NpcUmaCapture
    {
        const int Width = 1200;
        const int Height = 900;

        /// <summary>Writes Logs/npc-uma/&lt;id&gt;.png for every built race (left the procedural mesh, right the UMA
        /// avatar), &lt;id&gt;_tpose.png (the UMA avatar alone in its T bind pose, where its clothes are fitted) and
        /// &lt;id&gt;_face.png (a close-up of that head).</summary>
        /// <remarks>
        /// Pre: tools/build-npc-races has run; a GPU is available (do not pass -nographics).
        /// Post: three PNGs per race and sex; the resident is a typical adult (age 0.4, health 0.85, mean stature and bulk).
        /// The UMA side carries that resident's DNA (shape keys and bones) and colours, wears its race's hair wardrobe
        /// slot for the resident's style, and the procedural parts UMA has no slots for yet (NpcMeshes.BuildParts), skinned to its bones and fitted in the T pose: cloth inside the
        /// skin is pushed out and body triangles under tight cloth are hidden, as UMA wardrobe does. The comparison shot
        /// then poses the skeleton like the procedural rig. Beasts wear their head slot (NpcUmaRaces.BuildHead). Logs each file.
        /// Side effects: opens a new unsaved scene; writes PNGs under Logs/npc-uma/.
        /// </remarks>
        public static void Capture()
        {
            Session((cam, rt, before, wornMats, dir) =>
            {
                foreach (NpcRace race in System.Enum.GetValues(typeof(NpcRace)))
                {
                    if (!NpcMeshes.UmaCarries(race))
                        continue;
                    foreach (NpcSex sex in new[] { NpcSex.Male, NpcSex.Female })
                    {
                        string id = "npc_" + race.ToString().ToLowerInvariant() + "_" + sex.ToString().ToLowerInvariant();
                        var data = Race(id);
                        if (data == null)
                            continue;
                        Shoot(cam, rt, before, wornMats, data, Sample(race, sex), Path.Combine(dir, id + ".png"), Path.Combine(dir, id + "_tpose.png"));
                    }
                }
            });
        }

        /// <summary>Renders a line-up of the races UMA does not carry (NpcMeshes.UmaCarries), procedural only.</summary>
        /// <remarks>
        /// REQ: docs/design/npc-uma-looks.md#種族覆蓋. Pre: a GPU is available (do not pass -nographics); UMA need not be
        /// built. Post: Logs/npc-uma/procedural_&lt;race&gt;.png (front three-quarter), _back.png and _side.png, twelve residents each, then each alone as _NN.png and _NN_back.png,
        /// males then females, varied seeds, regions, ages and health; automata show the six chassis in order for each sex. Side effects: opens a new unsaved
        /// scene; writes PNGs.
        /// </remarks>
        public static void CaptureProcedural()
        {
            Session((cam, rt, before, wornMats, dir) =>
            {
                var eras = new[] { ArchEra.Steampunk, ArchEra.Industrial, ArchEra.Future, ArchEra.Wasteland, ArchEra.Mercantile, ArchEra.Ancient };
                foreach (NpcRace race in System.Enum.GetValues(typeof(NpcRace)))
                {
                    if (NpcMeshes.UmaCarries(race))
                        continue;
                    var line = new GameObject("line");
                    for (int i = 0; i < 12; i++)
                    {
                        var sex = i < 6 ? NpcSex.Male : NpcSex.Female;
                        // Region, age and upkeep vary along the line so the regional, era and wear features all show.
                        var region = (ArchRegion)((i + i / 6) % 6);
                        float age = 0.15f + 0.07f * i, health = i % 3 == 2 ? 0.3f : 0.85f;
                        var spec = new NpcSpec(race, NpcRole.None, sex, age, health, 0f, 0f, region, eras[i % 6],
                            region, eras[i % 6], 0f, 900ul + (ulong)race * 16 + (ulong)i);
                        // Automata: step the seed until the line-up shows every chassis, in order, once per sex.
                        for (ulong next = spec.Seed; race == NpcRace.Automaton && NpcMeshes.ChassisOf(spec) != i % 6; next += 97)
                            spec = new NpcSpec(race, NpcRole.None, sex, age, health, 0f, 0f, region, eras[i % 6],
                                region, eras[i % 6], 0f, next);
                        var go = new GameObject("resident");
                        go.transform.SetParent(line.transform);
                        go.transform.SetPositionAndRotation(new Vector3(i * 0.9f, 0f, 0f), Quaternion.Euler(0f, 160f, 0f));
                        go.AddComponent<MeshFilter>().sharedMesh = NpcMeshes.Build(spec);
                        go.AddComponent<MeshRenderer>().sharedMaterials = before;
                        Debug.Log($"[NpcUmaCapture] procedural {race} {i} chassis={NpcMeshes.ChassisOf(spec)}");
                    }
                    string stem = Path.Combine(dir, "procedural_" + race.ToString().ToLowerInvariant());
                    Render(cam, rt, line, stem + ".png");
                    foreach (Transform t in line.transform)
                        t.rotation = Quaternion.Euler(0f, -20f, 0f);
                    Render(cam, rt, line, stem + "_back.png");
                    foreach (Transform t in line.transform)
                        t.rotation = Quaternion.Euler(0f, -90f, 0f);
                    Render(cam, rt, line, stem + "_side.png");
                    // One at a time, framed close, front and back: the line-up is too small to judge a detail by.
                    var all = line.GetComponentsInChildren<MeshRenderer>(true);
                    for (int i = 0; i < all.Length; i++)
                    {
                        foreach (var other in all)
                            other.gameObject.SetActive(other == all[i]);
                        all[i].transform.rotation = Quaternion.Euler(0f, 160f, 0f);
                        Render(cam, rt, all[i].gameObject, $"{stem}_{i:00}.png");
                        all[i].transform.rotation = Quaternion.Euler(0f, -20f, 0f);
                        Render(cam, rt, all[i].gameObject, $"{stem}_{i:00}_back.png");
                    }

                    foreach (var f in line.GetComponentsInChildren<MeshFilter>())
                        Object.DestroyImmediate(f.sharedMesh);
                    Object.DestroyImmediate(line);
                }
            });
        }

        /// <summary>Renders only the races that wear a head slot, as <see cref="Capture"/> does, for reviewing the beast heads.</summary>
        /// <remarks>
        /// REQ: docs/design/npc-uma-looks.md#獸頭. Pre: as <see cref="Capture"/>. Post: Logs/npc-uma/&lt;base&gt;.png,
        /// _tpose.png and _face.png for both bases of each race with a head slot. Side effects: opens a new unsaved scene;
        /// writes PNGs.
        /// </remarks>
        public static void CaptureBeasts()
        {
            Session((cam, rt, before, wornMats, dir) =>
            {
                foreach (NpcRace race in System.Enum.GetValues(typeof(NpcRace)))
                {
                    if (NpcMeshes.HeadSlotOf(race) == null)
                        continue;
                    foreach (NpcSex sex in new[] { NpcSex.Male, NpcSex.Female })
                    {
                        string id = "npc_" + race.ToString().ToLowerInvariant() + "_" + sex.ToString().ToLowerInvariant();
                        var data = Race(id);
                        if (data == null)
                            continue;
                        Shoot(cam, rt, before, wornMats, data, Sample(race, sex), Path.Combine(dir, id + ".png"), Path.Combine(dir, id + "_tpose.png"));
                    }
                }
            });
        }

        /// <summary>Renders one face per skin mark at full strength, for reviewing the mark maps.</summary>
        /// <remarks>
        /// REQ: docs/design/npc-uma-looks.md#臉部痕跡. Pre: as <see cref="Capture"/>. Post: Logs/npc-uma/marks_&lt;base&gt;_&lt;mark&gt;_face.png
        /// for a human and an orc base of each sex, one with no marks and one per mark (all spot sites on).
        /// Side effects: opens a new unsaved scene; writes PNGs.
        /// </remarks>
        public static void CaptureMarks()
        {
            const uint AllMoles = (1u << NpcFaceMarks.MoleSites) - 1u, AllAcne = (1u << NpcFaceMarks.AcneSites) - 1u;
            var kinds = new (string name, NpcFaceMarks marks)[]
            {
                ("none", default),
                ("blush", new NpcFaceMarks(1f, 0f, 0f, 0f, 0f, 0u, 0u)),
                ("freckles", new NpcFaceMarks(0f, 1f, 0f, 0f, 0f, 0u, 0u)),
                ("bags", new NpcFaceMarks(0f, 0f, 1f, 0f, 0f, 0u, 0u)),
                ("circles", new NpcFaceMarks(0f, 0f, 0f, 1f, 0f, 0u, 0u)),
                ("crows", new NpcFaceMarks(0f, 0f, 0f, 0f, 1f, 0u, 0u)),
                ("moles", new NpcFaceMarks(0f, 0f, 0f, 0f, 0f, AllMoles, 0u)),
                ("acne", new NpcFaceMarks(0f, 0f, 0f, 0f, 0f, 0u, AllAcne)),
            };
            Session((cam, rt, before, wornMats, dir) =>
            {
                foreach (var (race, sex) in new[] { (NpcRace.Human, NpcSex.Female), (NpcRace.Human, NpcSex.Male), (NpcRace.Orc, NpcSex.Male) })
                {
                    string id = "npc_" + race.ToString().ToLowerInvariant() + "_" + sex.ToString().ToLowerInvariant();
                    var data = Race(id);
                    if (data == null)
                        continue;
                    foreach (var (name, marks) in kinds)
                    {
                        string stem = Path.Combine(dir, $"marks_{id}_{name}");
                        Shoot(cam, rt, before, wornMats, data, Sample(race, sex), stem + ".png", stem + "_tpose.png", marks);
                    }
                }
            });
        }

        /// <summary>Renders one beast face per beast mark at full strength, for reviewing the head slots' mark maps.</summary>
        /// <remarks>
        /// REQ: docs/design/npc-uma-looks.md#臉部痕跡. Pre: as <see cref="Capture"/>. Post:
        /// Logs/npc-uma/beastmarks_&lt;base&gt;_&lt;mark&gt;_face.png for a werewolf, a lizardfolk and a birdfolk base, one
        /// with no marks and one per kind (spots or stripes, eye patch, claw scars, brow cut).
        /// Side effects: opens a new unsaved scene; writes PNGs.
        /// </remarks>
        public static void CaptureBeastMarks()
        {
            var kinds = new (string name, NpcFaceMarks marks)[]
            {
                ("none", default),
                ("spots", new NpcFaceMarks(0f, 1f, 0f, 0f, 0f, 0u, 0u)),
                ("patch", new NpcFaceMarks(0f, 0f, 0f, 1f, 0f, 0u, 0u)),
                ("claws", new NpcFaceMarks(0f, 0f, 0f, 0f, 1f, 0u, 0u)),
                ("cut", new NpcFaceMarks(0f, 0f, 1f, 0f, 0f, 0u, 0u)),
            };
            Session((cam, rt, before, wornMats, dir) =>
            {
                foreach (var (race, sex) in new[] { (NpcRace.Werewolf, NpcSex.Male), (NpcRace.Lizardfolk, NpcSex.Female), (NpcRace.Avian, NpcSex.Male) })
                {
                    string id = "npc_" + race.ToString().ToLowerInvariant() + "_" + sex.ToString().ToLowerInvariant();
                    var data = Race(id);
                    if (data == null)
                        continue;
                    foreach (var (name, marks) in kinds)
                    {
                        string stem = Path.Combine(dir, $"beastmarks_{id}_{name}");
                        Shoot(cam, rt, before, wornMats, data, Sample(race, sex), stem + ".png", stem + "_tpose.png", marks);
                    }
                }
            });
        }

        /// <summary>Renders the swinging hair styles leaning forward, held rigid and after the spring bones settle.</summary>
        /// <remarks>
        /// REQ: docs/design/npc-uma-looks.md#髮型 (swing chains). Pre: as <see cref="Capture"/>; Player's SpringBones compiled.
        /// Post: Logs/npc-uma/swing_&lt;base&gt;_&lt;style&gt;_{rigid,swung}.png, side view of a human female and an orc male
        /// bowed 40° with the head turned; the log names each style's chain count.
        /// Side effects: opens a new unsaved scene; writes PNGs.
        /// </remarks>
        public static void CaptureSwing()
        {
            Session((cam, rt, before, wornMats, dir) =>
            {
                foreach (var (race, sex) in new[] { (NpcRace.Human, NpcSex.Female), (NpcRace.Orc, NpcSex.Male) })
                {
                    string id = "npc_" + race.ToString().ToLowerInvariant() + "_" + sex.ToString().ToLowerInvariant();
                    var data = Race(id);
                    if (data == null)
                        continue;
                    foreach (string style in new[] { "hair_long", "hair_tail", "hair_braids" })
                    {
                        string stem = Path.Combine(dir, $"swing_{id}_{style.Substring("hair_".Length)}");
                        Shoot(cam, rt, before, wornMats, data, Sample(race, sex), stem + ".png", stem + "_tpose.png", null, style, stem);
                    }
                }
            });
        }

        /// <summary>Renders every beard style at its shortest and longest on a human and a dwarf male.</summary>
        /// <remarks>
        /// REQ: docs/design/npc-uma-looks.md#鬍鬚. Pre: as <see cref="Capture"/>. Post: Logs/npc-uma/beard_&lt;base&gt;_&lt;style&gt;_&lt;short|long&gt;_face.png
        /// (and the whole-body shots). Side effects: opens a new unsaved scene; writes PNGs.
        /// </remarks>
        public static void CaptureBeards()
        {
            Session((cam, rt, before, wornMats, dir) =>
            {
                foreach (var race in new[] { NpcRace.Human, NpcRace.Dwarf })
                {
                    string id = "npc_" + race.ToString().ToLowerInvariant() + "_male";
                    var data = Race(id);
                    if (data == null)
                        continue;
                    foreach (string style in new[] { "full", "trimmed", "goatee", "forked", "braided", "moustache" })
                        foreach (var (name, len) in new[] { ("short", NpcUmaRaces.BeardShortest), ("long", NpcUmaRaces.BeardLongest) })
                        {
                            string stem = Path.Combine(dir, $"beard_{id}_{style}_{name}");
                            Shoot(cam, rt, before, wornMats, data, Sample(race, NpcSex.Male), stem + ".png", stem + "_tpose.png", null, null, null,
                                "beard_" + style, len);
                        }
                }
            });
        }

        /// <summary>Renders every region piece and era trim slot on a few bases, each beside the procedural resident it
        /// replaces.</summary>
        /// <remarks>
        /// REQ: docs/design/npc-uma-looks.md#服裝. Pre: as <see cref="Capture"/>. Post: Logs/npc-uma/outfit_&lt;base&gt;_&lt;slot&gt;.png,
        /// _tpose.png and _face.png for human male and female, dwarf female, goblin male and werewolf male; a piece is shown
        /// in an agrarian town (no trim), a trim without a piece. Logs a slot no seed below 4000 draws. Side effects: opens a
        /// new unsaved scene; writes PNGs.
        /// </remarks>
        public static void CaptureOutfit()
        {
            Session((cam, rt, before, wornMats, dir) =>
            {
                var bases = new[] { (NpcRace.Human, NpcSex.Male), (NpcRace.Human, NpcSex.Female), (NpcRace.Dwarf, NpcSex.Female),
                    (NpcRace.Goblin, NpcSex.Male), (NpcRace.Werewolf, NpcSex.Male) };
                var regions = new[] { ArchRegion.Verdant, ArchRegion.Lava, ArchRegion.Ice, ArchRegion.Storm, ArchRegion.Crystal, ArchRegion.Twilight };
                var eras = new[] { ArchEra.Primal, ArchEra.Industrial, ArchEra.Steampunk, ArchEra.Future, ArchEra.Wasteland };
                foreach (var (race, sex) in bases)
                {
                    string id = "npc_" + race.ToString().ToLowerInvariant() + "_" + sex.ToString().ToLowerInvariant();
                    var data = Race(id);
                    if (data == null)
                        continue;
                    var wanted = regions.Select(r => ("piece_" + r, r, ArchEra.Agrarian))
                        .Concat(eras.Select(e => ("trim_" + e, ArchRegion.Verdant, e)));
                    foreach (var (slot, region, era) in wanted)
                    {
                        NpcSpec? found = null;
                        for (ulong seed = 1; seed < 4000 && found == null; seed++)
                        {
                            var spec = new NpcSpec(race, NpcRole.None, sex, 0.4f, 0.85f, 0f, 0f, region, era, region, era, 0f, seed);
                            NpcUmaRecipe r = NpcMeshes.UmaRecipeOf(spec);
                            bool piece = slot.StartsWith("piece_", System.StringComparison.Ordinal);
                            if (piece ? r.Piece == slot && r.Trim == null : r.Trim == slot && r.Piece == null)
                                found = spec;
                        }
                        if (found == null)
                        {
                            Debug.LogError($"[NpcUmaCapture] {id}: no seed draws {slot}");
                            continue;
                        }
                        string stem = Path.Combine(dir, $"outfit_{id}_{slot}");
                        Shoot(cam, rt, before, wornMats, data, found.Value, stem + ".png", stem + "_tpose.png");
                    }
                }
            });
        }

        /// <summary>Renders every cut slot (top by cut and sleeve, skirt, trousers, boots and the small sleeve slots) on a
        /// few bases, each beside the procedural resident it replaces.</summary>
        /// <remarks>
        /// REQ: docs/design/npc-uma-looks.md#服裝 (Q-A26 = A). Pre: as <see cref="Capture"/>. Post:
        /// Logs/npc-uma/cut_&lt;base&gt;_&lt;slot&gt;.png and _tpose.png for human male and female, dwarf female, goblin male
        /// and werewolf male, each slot on the first drawn resident who wears it (searched over roles None and Laborer,
        /// every region and era, seeds below 64); logs a slot none draws. Side effects: opens a new unsaved scene; writes PNGs.
        /// </remarks>
        public static void CaptureCuts()
        {
            Session((cam, rt, before, wornMats, dir) =>
            {
                var bases = new[] { (NpcRace.Human, NpcSex.Male), (NpcRace.Human, NpcSex.Female), (NpcRace.Dwarf, NpcSex.Female),
                    (NpcRace.Goblin, NpcSex.Male), (NpcRace.Werewolf, NpcSex.Male) };
                var regions = (ArchRegion[])System.Enum.GetValues(typeof(ArchRegion));
                var eras = (ArchEra[])System.Enum.GetValues(typeof(ArchEra));
                foreach (var (race, sex) in bases)
                {
                    string id = "npc_" + race.ToString().ToLowerInvariant() + "_" + sex.ToString().ToLowerInvariant();
                    var data = Race(id);
                    if (data == null)
                        continue;
                    var first = new SortedDictionary<string, NpcSpec>(System.StringComparer.Ordinal);
                    foreach (var role in new[] { NpcRole.None, NpcRole.Laborer })
                        foreach (var region in regions)
                            foreach (var era in eras)
                                for (ulong seed = 1; seed < 64; seed++)
                                {
                                    var spec = new NpcSpec(race, role, sex, 0.4f, 0.85f, 0f, 0f, region, era, region, era, 0f, seed);
                                    NpcUmaRecipe r = NpcMeshes.UmaRecipeOf(spec);
                                    foreach (string slot in new[] { r.Upper, r.Lower }.Concat(r.Extras))
                                        if (slot != null && !first.ContainsKey(slot))
                                            first[slot] = spec;
                                }
                    foreach (string slot in NpcMeshes.CutSlotNames.Where(n => !first.ContainsKey(n)))
                        Debug.LogError($"[NpcUmaCapture] {id}: no seed draws {slot}");
                    foreach (var (slot, spec) in first)
                    {
                        string stem = Path.Combine(dir, $"cut_{id}_{slot}");
                        Shoot(cam, rt, before, wornMats, data, spec, stem + ".png", stem + "_tpose.png");
                    }
                }
            });
        }

        /// <summary>Renders every race with wings, a tail or the vampire's cape (both sexes): the usual before/after pair and
        /// T pose, then the swing series (back, side, rigid bow, mid-bow, settled).</summary>
        /// <remarks>
        /// REQ: docs/design/npc-uma-looks.md#翼尾披風. Pre: as <see cref="Capture"/>; outfit slots built (forge
        /// npc_bases.py outfit, then NpcUmaRaces.BuildOutfits). Post: Logs/npc-uma/swing_&lt;base&gt;_appendage*.png
        /// and appendage_&lt;base&gt;{,_tpose,_face}.png. Side effects: writes PNGs; logs each chain count and tip lag.
        /// </remarks>
        public static void CaptureAppendages()
        {
            Session((cam, rt, before, wornMats, dir) =>
            {
                var races = NpcMeshes.WingedRaces.Concat(NpcMeshes.TailedRaces).Append(NpcRace.Vampire).Distinct();
                foreach (var race in races)
                    foreach (var sex in new[] { NpcSex.Female, NpcSex.Male })
                    {
                        string id = "npc_" + race.ToString().ToLowerInvariant() + "_" + sex.ToString().ToLowerInvariant();
                        var data = Race(id);
                        if (data == null)
                        {
                            Debug.LogError($"[NpcUmaCapture] {id}: race not built");
                            continue;
                        }
                        // Agrarian, no regional piece: a plain tunic keeps the back clear for the wings and tail.
                        var spec = new NpcSpec(race, NpcRole.None, sex, 0.4f, 0.85f, 0f, 0f, ArchRegion.Verdant, ArchEra.Agrarian,
                            ArchRegion.Verdant, ArchEra.Agrarian, 0f, 3);
                        string stem = Path.Combine(dir, $"appendage_{id}");
                        Shoot(cam, rt, before, wornMats, data, spec, stem + ".png", stem + "_tpose.png",
                            swingStem: Path.Combine(dir, $"swing_{id}_appendage"));
                    }
            });
        }

        static readonly int BeardChannel = Enumerable.Range(0, NpcMeshes.UmaChannels.Count).First(i => NpcMeshes.UmaChannels[i].Name == "beard.length");

        static RaceData Race(string id)
        {
            var data = AssetDatabase.LoadAssetAtPath<RaceData>($"{NpcUmaRaces.RacesDir}/{id}/{id}.asset");
            if (data == null)
                Debug.LogError($"[NpcUmaCapture] {id}: no race; run tools/build-npc-races");
            return data;
        }

        static NpcSpec Sample(NpcRace race, NpcSex sex) =>
            new NpcSpec(race, NpcRole.None, sex, 0.4f, 0.85f, 0f, 0f, ArchRegion.Verdant, ArchEra.Agrarian,
                ArchRegion.Verdant, ArchEra.Agrarian, 0f, 700ul + (ulong)race * 2 + (ulong)sex);

        // Scene, light, camera and materials shared by every capture; `shoot` renders into them.
        static void Session(System.Action<Camera, RenderTexture, Material[], Material[], string> shoot)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // The first render of a shader variant otherwise draws the cyan async-compile placeholder.
            ShaderUtil.allowAsyncCompilation = false;
            var sun = new GameObject("sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.2f;
            sun.color = new Color(1f, 0.96f, 0.88f);
            sun.transform.rotation = Quaternion.Euler(38f, 152f, 0f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.6f, 0.68f);
            var cam = new GameObject("cam").AddComponent<Camera>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.55f, 0.78f, 0.94f);
            var rt = new RenderTexture(Width, Height, 24);
            cam.targetTexture = rt;
            Shader scenery = Shader.Find("Cosmimera/ToonScenery");
            Material[] before =
            {
                PlanetLook.SceneryMaterial(scenery, Color.white, Color.white, 0f, 0f, 0f, 0f),
                PlanetLook.SceneryMaterial(scenery, Color.white, Color.white, 0f, 0f, 0f, 1.2f),
            };
            // The parts worn on the UMA body take its cel shading and outline: lit like scenery they read flatter and
            // greyer than the skin beside them (a goblin's nose, a vampire's fangs, a headband over the brow).
            var worn = new Material(Shader.Find("Cosmimera/ToonOutlined"));
            worn.SetFloat("_VertexColor", 1f);
            // Warm and close to the lit side: a cool tint turned white tusks and fangs lavender against the skin.
            worn.SetColor("_Shadow", new Color(1.2f, 1.12f, 1.08f, 1f));
            worn.SetFloat("_Bands", 2f);
            worn.SetFloat("_OutlineWidth", 0.0018f);
            worn.SetColor("_OutlineColor", new Color(0.16f, 0.11f, 0.12f, 1f));
            worn.SetFloat("_OutlineDepthBias", 0.006f);
            Material[] wornMats = { worn, before[1] };
            string dir = Path.Combine(Application.dataPath, "..", "Logs", "npc-uma");
            Directory.CreateDirectory(dir);

            var gen = UMAAssetIndexer.Instance.Generator;
            var settings = ScriptableObject.CreateInstance<UMARendererAsset>();
            var merge = ScriptableObject.CreateInstance<TextureMerge>();
            var combiner = gen.gameObject.AddComponent<UMADefaultMeshCombiner>();
            var (oldCombiner, oldRenderer, oldMerge) = (gen.meshCombiner, gen.defaultRendererAsset, gen.textureMerge);
            (gen.meshCombiner, gen.defaultRendererAsset, gen.textureMerge) = (combiner, settings, merge);
            try
            {
                shoot(cam, rt, before, wornMats, dir);
            }
            finally
            {
                (gen.meshCombiner, gen.defaultRendererAsset, gen.textureMerge) = (oldCombiner, oldRenderer, oldMerge);
                Object.DestroyImmediate(combiner);
                Object.DestroyImmediate(settings);
                Object.DestroyImmediate(merge);
                Object.DestroyImmediate(worn);
            }
        }

        static void Shoot(Camera cam, RenderTexture rt, Material[] beforeMats, Material[] wornMats, RaceData data, NpcSpec spec, string path, string tposePath,
            NpcFaceMarks? marks = null, string hairSlot = null, string swingStem = null, string beardSlot = null, float? beardLength = null)
        {
            // Side by side at one scale, turned a little toward the camera so both the face and the profile read.
            var turn = Quaternion.Euler(0f, 180f - 20f, 0f);
            var oldGo = new GameObject("before");
            oldGo.transform.SetPositionAndRotation(new Vector3(-0.5f, 0f, 0f), turn);
            oldGo.AddComponent<MeshFilter>().sharedMesh = NpcMeshes.Build(spec);
            oldGo.AddComponent<MeshRenderer>().sharedMaterials = beforeMats;

            var newGo = new GameObject("after");
            var uma = newGo.AddComponent<UMAData>();
            Mesh parts = null;
            try
            {
                NpcUmaRecipe recipe = NpcMeshes.UmaRecipeOf(spec);
                uma.umaRecipe = new UMAData.UMARecipe();
                uma.umaRecipe.SetRace(data);
                data.baseRaceRecipe.Load(uma.umaRecipe);
                hairSlot ??= recipe.Hair;
                if (hairSlot != null)
                {
                    string hairPath = NpcUmaRaces.HairRecipePath(data.name, hairSlot);
                    var hair = AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(hairPath)
                               ?? throw new System.InvalidOperationException($"{hairPath} missing; run tools/build-npc-races");
                    var worn = new UMAData.UMARecipe();
                    hair.Load(worn);
                    uma.umaRecipe.Merge(worn, false, true, false);
                }
                beardSlot ??= recipe.Beard;
                if (beardSlot != null)
                {
                    string beardPath = NpcUmaRaces.BeardRecipePath(data.name, beardSlot);
                    var beard = AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(beardPath)
                                ?? throw new System.InvalidOperationException($"{beardPath} missing; run tools/build-npc-races");
                    var worn = new UMAData.UMARecipe();
                    beard.Load(worn);
                    uma.umaRecipe.Merge(worn, false, true, false);
                }
                foreach (string slot in new[] { recipe.Piece, recipe.Trim, recipe.Upper, recipe.Lower }.Concat(recipe.Extras))
                {
                    if (slot == null)
                        continue;
                    string outfitPath = NpcUmaRaces.OutfitRecipePath(data.name, slot);
                    var outfit = AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(outfitPath)
                                 ?? throw new System.InvalidOperationException($"{outfitPath} missing; run tools/build-npc-races");
                    var worn = new UMAData.UMARecipe();
                    outfit.Load(worn);
                    uma.umaRecipe.Merge(worn, false, true, false);
                }
                if (recipe.HeadSlot != null)
                    WearHead(uma, data.name, recipe.HeadSlot);
                uma.umaRecipe.dnaInstanceCollection = data.DNACollection.GetDefaultDNA(data);
                var values = uma.umaRecipe.dnaInstanceCollection.ToDictionary();
                for (int i = 0; i < NpcMeshes.UmaChannels.Count; i++)
                {
                    var c = NpcMeshes.UmaChannels[i];
                    values[c.Name].Value = Mathf.Clamp01(c.Dna01(recipe.Dna(i)));
                }
                uma.blendShapeSettings.ignoreBlendShapes = false;
                uma.blendShapeSettings.loadAllFrames = true;
                uma.isMeshDirty = uma.isTextureDirty = uma.isShapeDirty = true;
                UMAAssetIndexer.Instance.Generator.GenerateSingleUMA(uma, false);
                data.DNACollection.LoadDictionary();
                for (int i = 0; i < NpcMeshes.UmaChannels.Count; i++)
                {
                    var c = NpcMeshes.UmaChannels[i];
                    data.DNACollection.dnaDictionary[c.Name].PostApply(uma, Mathf.Clamp01(c.Dna01(recipe.Dna(i))));
                }
                // A hat sits on the scalp, so the hair under it is pressed flat rather than poking through the crown.
                if (recipe.Hatted && hairSlot != null)
                    uma.SetBlendShape(NpcUmaRaces.HatKey, 1f);
                if (recipe.HeadSlot != null)
                {
                    uma.SetBlendShape(NpcUmaRaces.SnoutKey, recipe.Beast.Snout);
                    uma.SetBlendShape(NpcUmaRaces.RuffKey, recipe.Beast.Ruff);
                }
                // Cut slot keys (npc-uma-looks.md#服裝); a weight of 0 is also what a slot without that key needs.
                foreach (var (key, weight) in new[] { (NpcUmaRaces.HemKey, recipe.Fit.Hem), (NpcUmaRaces.EaseKey, recipe.Fit.Ease),
                             (NpcUmaRaces.FallKey, recipe.Fit.Fall), (NpcUmaRaces.FlareKey, recipe.Fit.Flare) })
                    if (weight > 0f)
                        uma.SetBlendShape(key, weight);
                if (beardSlot != null)
                    uma.SetBlendShape(NpcUmaRaces.BeardLengthKey,
                        Mathf.InverseLerp(NpcUmaRaces.BeardShortest, NpcUmaRaces.BeardLongest, beardLength ?? recipe.Dna(BeardChannel)));
                Colour(newGo, recipe, marks ?? recipe.Marks);
                parts = NpcMeshes.BuildParts(spec, out var rig);
                var bones = newGo.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
                var bind = newGo.GetComponentsInChildren<Transform>(true)
                    .Select(t => (t, t.localPosition, t.localRotation, t.localScale)).ToList();
                bool beast = recipe.HeadSlot != null;
                // Place the parts where the procedural rig wears them: on the skeleton posed like that rig.
                Pose(bones, rig);
                var body = Body.Sample(newGo.GetComponentsInChildren<SkinnedMeshRenderer>());
                float umaTop = body.Top;
                var segs = Retarget(parts, rig, bones, body, beast);
                var cloth = Bind(newGo, parts, segs, bones, wornMats, rig.H);
                // Fit in the bind pose, where a wardrobe slot is authored; the posed shot then only moves bones.
                foreach (var (t, pos, rot, scale) in bind)
                {
                    t.localPosition = pos;
                    t.localRotation = rot;
                    t.localScale = scale;
                }
                int hidden = Fit(newGo, cloth, segs, 0.006f * rig.H);
                foreach (var smr in newGo.GetComponentsInChildren<SkinnedMeshRenderer>())
                    smr.updateWhenOffscreen = true;

                oldGo.SetActive(false);
                newGo.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0f, 180f, 0f));
                using (Freeze(newGo))
                {
                    Render(cam, rt, newGo, tposePath);
                    // The head fills a few dozen pixels of the whole-body shot; marks, tusks and beards need a close-up.
                    RenderFace(cam, rt, bones["head"].position, body.HeadTop - body.Chin, tposePath.Replace("_tpose.png", "_face.png"));
                }
                oldGo.SetActive(true);

                Pose(bones, rig);
                // The UMA body stands in the procedural pose now, so both share one frame layout.
                newGo.transform.SetPositionAndRotation(new Vector3(0.6f, 0f, 0f), turn);
                using (Freeze(newGo))
                    Render(cam, rt, null, path);
                if (swingStem != null)
                {
                    // The sample's own cowl and cap would cover the strands under review.
                    cloth.enabled = false;
                    Swing(cam, rt, newGo, bones, swingStem);
                }
                Debug.Log($"[NpcUmaCapture] {path} before={NpcMeshes.HeightM(spec):0.00}m after={umaTop:0.00}m " +
                          $"head before={2f * rig.HeadR:0.000}..{rig.Neck.y:0.00} after={body.HeadTop - body.Chin:0.000}..{body.Chin:0.00} hidden={hidden}");
            }
            finally
            {
                Object.DestroyImmediate(oldGo.GetComponent<MeshFilter>().sharedMesh);
                Object.DestroyImmediate(oldGo);
                Object.DestroyImmediate(newGo);
                if (parts != null)
                    Object.DestroyImmediate(parts);
            }
        }

        // Bows the posed avatar and turns its head, then renders its side held rigid and after two seconds of spring
        // bones under a fixed down (the capture stage is flat; in the world the owner feeds SpringBones the PlanetFrame down).
        static void Swing(Camera cam, RenderTexture rt, GameObject avatar, Dictionary<string, Transform> bones, string stem)
        {
            var type = System.Type.GetType("Cosmimera.Player.SpringBones, Cosmimera.Player")
                       ?? throw new System.InvalidOperationException("Cosmimera.Player.SpringBones not found");
            int chains = avatar.GetComponentsInChildren<Transform>(true)
                .Count(t => t.name.StartsWith("sw_") && !t.parent.name.StartsWith("sw_"));
            var springs = avatar.AddComponent(type);
            type.GetProperty("Gravity").SetValue(springs, new Vector3(0f, -9.81f, 0f));
            SetCapsules(avatar, bones, springs, type);
            // Settle in the stance first, so only the bow and the turn move the strands.
            var simulate = type.GetMethod("Simulate");
            for (int i = 0; i < 60; i++)
                simulate.Invoke(springs, new object[] { 1f / 60f });
            avatar.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            using (Freeze(avatar))
                Render(cam, rt, avatar, stem + "_back.png");
            avatar.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0f, 90f, 0f));
            using (Freeze(avatar))
                Render(cam, rt, avatar, stem + "_side.png");
            Transform spine = bones["spine_01"], head = bones["head"];
            Quaternion spineRest = spine.localRotation, headRest = head.localRotation;
            void Bow(float k)
            {
                spine.localRotation = spineRest;
                head.localRotation = headRest;
                spine.rotation = Quaternion.AngleAxis(40f * k, avatar.transform.right) * spine.rotation;
                head.rotation = Quaternion.AngleAxis(30f * k, avatar.transform.up) * head.rotation;
            }
            var tips = avatar.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("sw_") && t.name.Contains("_end")).ToArray();
            Vector3[] Local() => tips.Select(t => head.InverseTransformPoint(t.position)).ToArray();
            Bow(1f);
            var rigid = Local();
            using (Freeze(avatar))
                Render(cam, rt, avatar, stem + "_rigid.png");
            // A bow in a sixth of a second: rendered at once the strands still trail, then again once they settle.
            Bow(0f);
            for (int i = 0; i < 30; i++)
                simulate.Invoke(springs, new object[] { 1f / 60f });
            for (int i = 1; i <= 10; i++)
            {
                Bow(i / 10f);
                simulate.Invoke(springs, new object[] { 1f / 60f });
            }
            var moving = Local();
            using (Freeze(avatar))
                Render(cam, rt, avatar, stem + "_moving.png");
            for (int i = 0; i < 120; i++)
                simulate.Invoke(springs, new object[] { 1f / 60f });
            var settled = Local();
            using (Freeze(avatar))
                Render(cam, rt, avatar, stem + "_swung.png");
            float Max(Vector3[] x, Vector3[] y) => x.Select((v, i) => Vector3.Distance(v, y[i])).DefaultIfEmpty(0f).Max();
            Debug.Log($"[NpcUmaCapture] {stem} chains={chains} solver={type.GetProperty("ChainCount").GetValue(springs)} " +
                      $"tip lag moving={Max(moving, settled) * 100f:0.0}cm settled-vs-rigid={Max(settled, rigid) * 100f:0.0}cm");
        }

        // Body capsules the strands must stay out of: each bone pair's radius is the median distance to its segment of
        // the skin it mostly moves, as AcgSpringImport measures the protagonists.
        static void SetCapsules(GameObject avatar, Dictionary<string, Transform> bones, Component springs, System.Type type)
        {
            var pairs = new[] { ("pelvis", "spine_01"), ("spine_01", "spine_03"), ("spine_03", "neck_01"), ("neck_01", "head"),
                ("upperarm_l", "lowerarm_l"), ("upperarm_r", "lowerarm_r"), ("thigh_l", "calf_l"), ("thigh_r", "calf_r") };
            var starts = new List<Transform>();
            var ends = new List<Transform>();
            var radii = new List<float>();
            foreach (var smr in avatar.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var mesh = new Mesh();
                smr.BakeMesh(mesh, true);
                var verts = mesh.vertices;
                var weights = smr.sharedMesh.boneWeights;
                foreach (var (a, b) in pairs)
                {
                    if (!bones.TryGetValue(a, out var ta) || !bones.TryGetValue(b, out var tb) || starts.Contains(ta))
                        continue;
                    int ia = System.Array.IndexOf(smr.bones, ta);
                    if (ia < 0)
                        continue;
                    Vector3 pa = ta.position, ab = tb.position - pa;
                    var d = new List<float>();
                    for (int i = 0; i < verts.Length && i < weights.Length; i++)
                    {
                        if (weights[i].boneIndex0 != ia || weights[i].weight0 < 0.6f)
                            continue;
                        Vector3 w = smr.transform.TransformPoint(verts[i]);
                        float t = Mathf.Clamp01(Vector3.Dot(w - pa, ab) / ab.sqrMagnitude);
                        d.Add(Vector3.Distance(w, pa + ab * t));
                    }
                    if (d.Count < 8)
                        continue;
                    d.Sort();
                    starts.Add(ta);
                    ends.Add(tb);
                    radii.Add(d[d.Count / 2] / Mathf.Max(1e-6f, ta.lossyScale.x));
                }
                Object.DestroyImmediate(mesh);
            }
            type.GetMethod("SetBodyCapsules").Invoke(springs, new object[] { starts.ToArray(), ends.ToArray(), radii.ToArray() });
        }

        // A manual camera render inside one editor frame reuses the frame's GPU skinning, so a pose change between two
        // shots would not show. Each shot draws baked copies of the skinned meshes instead; disposing restores them.
        sealed class Frozen : System.IDisposable
        {
            public readonly List<(SkinnedMeshRenderer skin, GameObject still)> Pairs = new List<(SkinnedMeshRenderer, GameObject)>();

            public void Dispose()
            {
                foreach (var (skin, still) in Pairs)
                {
                    Object.DestroyImmediate(still.GetComponent<MeshFilter>().sharedMesh);
                    Object.DestroyImmediate(still);
                    skin.enabled = true;
                }
            }
        }

        static Frozen Freeze(GameObject avatar)
        {
            var frozen = new Frozen();
            var block = new MaterialPropertyBlock();
            foreach (var smr in avatar.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!smr.enabled)
                    continue;
                var mesh = new Mesh();
                smr.BakeMesh(mesh, true);
                var still = new GameObject(smr.name + "-still");
                still.transform.SetParent(smr.transform, false);
                still.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = still.AddComponent<MeshRenderer>();
                mr.sharedMaterials = smr.sharedMaterials;
                for (int m = 0; m < smr.sharedMaterials.Length; m++)
                {
                    smr.GetPropertyBlock(block, m);
                    mr.SetPropertyBlock(block, m);
                }
                smr.enabled = false;
                frozen.Pairs.Add((smr, still));
            }
            return frozen;
        }

        // Frames a head of height `h` whose bone sits at `head` (facing the camera) and writes the view to `path`.
        static void RenderFace(Camera cam, RenderTexture rt, Vector3 head, float h, string path)
        {
            cam.orthographicSize = 0.85f * h;
            cam.transform.SetPositionAndRotation(new Vector3(head.x, head.y + 0.2f * h, -10f), Quaternion.identity);
            Write(cam, rt, path);
        }

        // Frames every active renderer (or only `only`'s) and writes the camera's view to `path`.
        static void Render(Camera cam, RenderTexture rt, GameObject only, string path)
        {
            var renderers = only != null ? only.GetComponentsInChildren<Renderer>() : Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            var bounds = new Bounds(Vector3.up, Vector3.zero);
            foreach (var r in renderers.Where(r => r.enabled && r.gameObject.activeInHierarchy))
                bounds.Encapsulate(r.bounds);
            float top = Mathf.Max(bounds.max.y, 0.5f);
            cam.orthographicSize = 0.54f * Mathf.Max(top, bounds.size.x * Height / Width);
            cam.transform.SetPositionAndRotation(new Vector3(bounds.center.x, top * 0.5f, -10f), Quaternion.identity);
            Write(cam, rt, path);
        }

        static void Write(Camera cam, RenderTexture rt, string path)
        {
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        // Colours go in as shader parameters (npc-uma-looks.md#原則: no atlas). Nose and lips keep the tint the bases
        // were baked with over their skin (#b88a72 and #9a5a50 over #d8b49a), so a darker skin darkens them too.
        // A beast's head slot (NpcUmaRaces.BuildHead), with what its wardrobe recipe hides: the face part slots and, by its
        // MeshHideAsset, the body's head skin. DynamicCharacterAvatar applies both itself; this tool builds UMAData directly.
        static void WearHead(UMAData uma, string id, string slot)
        {
            string path = NpcUmaRaces.HeadRecipePath(id, slot);
            var head = AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(path)
                       ?? throw new System.InvalidOperationException($"{path} missing; run tools/build-npc-races");
            var worn = new UMAData.UMARecipe();
            head.Load(worn);
            uma.umaRecipe.Merge(worn, false, true, false);
            var slots = uma.umaRecipe.slotDataList;
            for (int i = 0; i < slots.Length; i++)
                if (slots[i] != null && head.Hides.Contains(slots[i].slotName))
                    slots[i] = null;
            foreach (var hide in head.MeshHideAssets)
                uma.umaRecipe.MeshHideDictionary[hide.AssetSlotName] = new List<MeshHideAsset> { hide };
            uma.umaRecipe.UpdateMeshHideMasks();
        }

        static readonly (string material, int colour, Color tint)[] Tints =
        {
            ("skin_", 0, Color.white),
            ("nose_", 0, new Color(0.852f, 0.767f, 0.741f)),
            ("mouth_", 0, new Color(0.713f, 0.5f, 0.52f)),
            ("brow_", 1, new Color(0.8f, 0.8f, 0.8f)),
            ("lash_", 1, new Color(0.45f, 0.45f, 0.45f)),
            ("npc_hair", 1, Color.white),
        };

        static void Colour(GameObject avatar, NpcUmaRecipe recipe, NpcFaceMarks m)
        {
            var block = new MaterialPropertyBlock();
            int tinted = 0;
            foreach (var r in avatar.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    foreach (var (material, colour, tint) in Tints)
                    {
                        if (mats[i] == null || !mats[i].name.Contains(material))
                            continue;
                        Color c = recipe.Colour(colour) * tint;
                        c.a = 1f;
                        block.Clear();
                        block.SetColor("_BaseColor", c);
                        if (material == "skin_")
                        {
                            // Strengths and site bits of the marks painted in the base's maps (NpcFaceMarkMaps).
                            block.SetVector("_MarkSoft", new Vector4(m.Blush, m.Freckles, m.Bags, m.Circles));
                            block.SetFloat("_MarkLines", m.Crows);
                            block.SetFloat("_MarkMoles", m.Moles);
                            block.SetFloat("_MarkAcne", m.Acne);
                        }
                        r.SetPropertyBlock(block, i);
                        tinted++;
                    }
                }
            }
            // Outfit and appendage slots (forge npc_outfit.py, npc_appendage.py): each material by the colour of its role.
            foreach (var r in avatar.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null || !NpcUmaRaces.OutfitColour(mats[i].name, recipe, out Color c))
                        continue;
                    block.Clear();
                    block.SetColor("_BaseColor", c);
                    r.SetPropertyBlock(block, i);
                    tinted++;
                }
            }
            // A beast head's own materials (forge npc_beast_head.py): muzzle and pale parts by the recipe, the nose dark.
            foreach (var r in avatar.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null)
                        continue;
                    string name = mats[i].name;
                    Color c;
                    if (name.Contains("_muzzletip_"))
                        c = new Color(0.1f, 0.086f, 0.094f);
                    else if (name.Contains("_muzzle_"))
                        c = recipe.Beast.Muzzle;
                    else if (name.Contains("_jaw_") || name.Contains("_ruff_"))
                        c = recipe.Beast.Pale;
                    else
                        continue;
                    c.a = 1f;
                    block.Clear();
                    block.SetColor("_BaseColor", c);
                    r.SetPropertyBlock(block, i);
                    tinted++;
                }
            }
            NpcEyes eyes = recipe.Eyes;
            foreach (var r in avatar.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null)
                        continue;
                    string name = mats[i].name;
                    block.Clear();
                    if (name.Contains("_eye_"))
                    {
                        block.SetColor("_BaseColor", eyes.Left);
                        block.SetColor("_IrisRight", eyes.Right);
                        block.SetColor("_PupilColor", Color.Lerp(eyes.Left * 0.2f, new Color(0.05f, 0.03f, 0.04f), 0.6f));
                        block.SetColor("_ScleraColor", eyes.Sclera);
                        block.SetFloat("_PupilType", (float)eyes.Type);
                        block.SetFloat("_IrisScale", eyes.IrisScale);
                        block.SetFloat("_PupilScale", eyes.PupilScale);
                        block.SetFloat("_Glow", eyes.Glow);
                    }
                    else if (name.Contains("_sclerashade_"))
                        block.SetColor("_BaseColor", eyes.Sclera * 0.82f);
                    else if (name.Contains("_sclera_"))
                        block.SetColor("_BaseColor", eyes.Sclera);
                    else
                        continue;
                    r.SetPropertyBlock(block, i);
                    tinted++;
                }
            }
            if (tinted == 0)
                Debug.LogError("[NpcUmaCapture] no material took a colour: " + string.Join(", ",
                    avatar.GetComponentsInChildren<Renderer>().SelectMany(r => r.sharedMaterials).Select(m => m == null ? "null" : m.name)));
        }

        // The posed UMA body as world points: every vertex, which ones the head bone carries most, and the head's extent.
        sealed class Body
        {
            public readonly List<Vector3> Points = new List<Vector3>();
            public readonly List<bool> OnHead = new List<bool>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            public float Top, Chin = float.MaxValue, HeadTop = float.MinValue;
            public Vector3 HeadCentre;
            // Height of the drawn lips (NaN when the head has none, as a beast head slot).
            public float Mouth = float.NaN;
            // Heights of the drawn nose tip and irises (NaN as for Mouth).
            public float Nose = float.NaN, Eyes = float.NaN;

            public static Body Sample(SkinnedMeshRenderer[] renderers)
            {
                var body = new Body { Top = 0f };
                Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
                foreach (var smr in renderers)
                {
                    var mesh = new Mesh();
                    smr.BakeMesh(mesh, true);
                    var verts = mesh.vertices;
                    var norms = mesh.normals;
                    var weights = smr.sharedMesh.boneWeights;
                    int head = System.Array.FindIndex(smr.bones, b => b != null && b.name == "head");
                    bool[] hair = HairVertices(smr);
                    bool[] lips = MaterialVertices(smr, "mouth_");
                    bool[] irises = MaterialVertices(smr, "_eye_");
                    bool[] nose = MaterialVertices(smr, "nose_");
                    float lipSum = 0f, eyeSum = 0f, noseSum = 0f;
                    int lipCount = 0, eyeCount = 0, noseCount = 0;
                    for (int i = 0; i < verts.Length; i++)
                    {
                        // Hair rides the head bone but is neither head nor skin: long hair would drag the chin down to the
                        // shoulders and push collars out over itself.
                        if (hair[i])
                            continue;
                        Vector3 w = smr.transform.TransformPoint(verts[i]);
                        if (lips[i])
                        {
                            lipSum += w.y;
                            lipCount++;
                        }
                        if (irises[i])
                        {
                            eyeSum += w.y;
                            eyeCount++;
                        }
                        if (nose[i])
                        {
                            noseSum += w.y;
                            noseCount++;
                        }
                        bool onHead = head >= 0 && i < weights.Length && weights[i].boneIndex0 == head && weights[i].weight0 > 0.5f;
                        body.Top = Mathf.Max(body.Top, w.y);
                        body.Points.Add(w);
                        body.OnHead.Add(onHead);
                        body.Normals.Add(i < norms.Length ? smr.transform.TransformDirection(norms[i]).normalized : Vector3.zero);
                        if (onHead)
                        {
                            lo = Vector3.Min(lo, w);
                            hi = Vector3.Max(hi, w);
                        }
                    }
                    Object.DestroyImmediate(mesh);
                    if (lipCount > 0)
                        body.Mouth = lipSum / lipCount;
                    if (eyeCount > 0)
                        body.Eyes = eyeSum / eyeCount;
                    if (noseCount > 0)
                        body.Nose = noseSum / noseCount;
                }
                body.Chin = lo.y;
                body.HeadTop = hi.y;
                body.HeadCentre = (lo + hi) * 0.5f;
                return body;
            }
        }

        // Vertices of the hair wardrobe slot in UMA's combined mesh: the submeshes drawn with the hair material.
        static bool[] HairVertices(SkinnedMeshRenderer smr) => MaterialVertices(smr, "npc_hair");

        // Vertices of the submeshes whose material name contains `key`.
        static bool[] MaterialVertices(SkinnedMeshRenderer smr, string key)
        {
            var mesh = smr.sharedMesh;
            var found = new bool[mesh.vertexCount];
            var mats = smr.sharedMaterials;
            for (int sub = 0; sub < mesh.subMeshCount && sub < mats.Length; sub++)
            {
                if (mats[sub] == null || !mats[sub].name.Contains(key))
                    continue;
                foreach (int v in mesh.GetTriangles(sub))
                    found[v] = true;
            }
            return found;
        }

        // The procedural rig's limbs hang or hold; the UMA body arrives in its T bind pose. Each limb bone turns so the
        // segment to its child points where the rig's does (left limbs are the ones at negative x in both). Fingers curl
        // first, while the palms still face down: a flat spread hand reads thin next to a sleeve.
        static void Pose(Dictionary<string, Transform> bones, NpcMeshes.Rig rig)
        {
            foreach (var s in new[] { "_l", "_r" })
            {
                float curl = bones["hand" + s].position.x < 0f ? 1f : -1f;
                foreach (var finger in new[] { "index", "middle", "ring", "pinky" })
                {
                    for (int joint = 1; joint <= 3; joint++)
                    {
                        if (bones.TryGetValue($"{finger}_0{joint}{s}", out var bone))
                            bone.rotation = Quaternion.AngleAxis(curl * (joint == 1 ? 30f : 45f), Vector3.forward) * bone.rotation;
                    }
                }
            }
            foreach (var s in new[] { "_l", "_r" })
            {
                bool left = bones["upperarm" + s].position.x < 0f;
                Aim(bones["upperarm" + s], bones["lowerarm" + s], (Vector3)((left ? rig.ElbowL : rig.ElbowR) - (left ? rig.ShoulderL : rig.ShoulderR)));
                Aim(bones["lowerarm" + s], bones["hand" + s], (Vector3)((left ? rig.HandL : rig.HandR) - (left ? rig.ElbowL : rig.ElbowR)));
                left = bones["thigh" + s].position.x < 0f;
                Aim(bones["thigh" + s], bones["calf" + s], (Vector3)((left ? rig.KneeL : rig.KneeR) - (left ? rig.HipL : rig.HipR)));
                Aim(bones["calf" + s], bones["foot" + s], (Vector3)((left ? rig.AnkleL : rig.AnkleR) - (left ? rig.KneeL : rig.KneeR)));
            }
        }

        static void Aim(Transform bone, Transform child, Vector3 want) =>
            bone.rotation = Quaternion.FromToRotation(child.position - bone.position, want) * bone.rotation;

        // One bone segment of the procedural rig (A to B) and the same segment on the UMA skeleton, read from its bones
        // whenever asked so it follows the skeleton between the procedural pose and the bind pose.
        sealed class Segment
        {
            public readonly Vector3 A, B;
            public readonly bool Head;
            readonly System.Func<Vector3> _a2, _b2;

            // The bone that carries this segment's parts, and the one past `Switch` along it (a forearm's hand).
            public readonly string Bone, EndBone;
            public readonly float Switch;

            // -1 the left arm, 1 the right arm, 0 elsewhere: which parts may ride it (NpcMeshes.Ride* tags).
            public int ArmSide;

            // When set, parts turn from AxisFrom (procedural) to AxisTo (UMA) instead of from A→B to A2→B2.
            public Vector3? AxisFrom;
            public System.Func<Vector3> AxisTo;

            public bool Carries(int rider) => rider switch
            {
                NpcMeshes.RideBody => ArmSide == 0,
                NpcMeshes.RideArmLeft => ArmSide == -1,
                NpcMeshes.RideArmRight => ArmSide == 1,
                _ => true,
            };

            public Segment(Vector3 a, Vector3 b, System.Func<Vector3> a2, System.Func<Vector3> b2, string bone, bool head = false,
                string endBone = null, float at = 1f)
            {
                A = a;
                B = b;
                _a2 = a2;
                _b2 = b2;
                Bone = bone;
                Head = head;
                EndBone = endBone ?? bone;
                Switch = at;
            }

            public Vector3 A2 => _a2();
            public Vector3 B2 => _b2();

            public float Along(Vector3 p, bool uma)
            {
                Vector3 a = uma ? A2 : A, ab = (uma ? B2 : B) - a;
                return Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-8f));
            }

            public Vector3 At(float t, bool uma) => uma ? A2 + t * (B2 - A2) : A + t * (B - A);

            public string BoneAt(float t) => t > Switch ? EndBone : Bone;
        }

        static int Nearest(List<Segment> segs, Vector3 p, bool uma, out float along, int rider = NpcMeshes.RideFree)
        {
            int best = -1;
            float bestD = float.MaxValue;
            along = 0f;
            for (int i = 0; i < segs.Count; i++)
            {
                if (!segs[i].Carries(rider))
                    continue;
                float t = segs[i].Along(p, uma);
                float d = (p - segs[i].At(t, uma)).sqrMagnitude;
                if (d < bestD)
                    (best, bestD, along) = (i, d, t);
            }
            return best;
        }

        // How far the UMA skin reaches from each segment, binned by position along it and angle around it.
        sealed class Reach
        {
            const int Rows = 10, Sectors = 16;
            readonly float[,,] _r;
            readonly List<Segment> _segs;

            public Reach(List<Segment> segs, Body body)
            {
                _segs = segs;
                _r = new float[segs.Count, Rows, Sectors];
                foreach (var p in body.Points)
                {
                    int i = Nearest(segs, p, true, out float t);
                    var (row, sector, d) = Bin(i, p, t);
                    _r[i, row, sector] = Mathf.Max(_r[i, row, sector], d);
                }
            }

            // A limb is binned as a cylinder; the head as a ball around its middle, or hair over the crown would sit in
            // the last ring of the cylinder and be pushed straight up into a point.
            Vector3 Centre(int i, float t) => _segs[i].Head ? (_segs[i].A2 + _segs[i].B2) * 0.5f : _segs[i].At(t, true);

            (int row, int sector, float d) Bin(int i, Vector3 p, float t)
            {
                var s = _segs[i];
                if (s.Head)
                {
                    Vector3 o = p - Centre(i, t);
                    float lat = Mathf.Acos(Mathf.Clamp(o.normalized.y, -1f, 1f)) / Mathf.PI;
                    float lon = Mathf.Atan2(o.z, o.x);
                    return (Mathf.Min((int)(lat * Rows), Rows - 1),
                        Mathf.Clamp((int)((lon + Mathf.PI) / (2f * Mathf.PI) * Sectors), 0, Sectors - 1), o.magnitude);
                }
                Vector3 axis = (s.B2 - s.A2).normalized;
                Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.z) < 0.9f ? Vector3.forward : Vector3.right).normalized;
                Vector3 v = Vector3.Cross(axis, u);
                Vector3 off = p - s.At(t, true);
                float angle = Mathf.Atan2(Vector3.Dot(off, v), Vector3.Dot(off, u));
                int sector = Mathf.Clamp((int)((angle + Mathf.PI) / (2f * Mathf.PI) * Sectors), 0, Sectors - 1);
                return (Mathf.Min((int)(t * Rows), Rows - 1), sector, off.magnitude);
            }

            // Pushes p out along its offset from the segment until it clears the skin of its bin (and both neighbours
            // around, so a seam between sectors does not leave a sliver of skin showing).
            public Vector3 Clear(int i, Vector3 p, float t, float margin)
            {
                var (_, _, d) = Bin(i, p, t);
                float skin = Skin(i, p, t);
                if (skin <= 0f || d >= skin + margin || d < 1e-5f)
                    return p;
                Vector3 c = Centre(i, t);
                return c + (p - c) * ((skin + margin) / d);
            }

            float Skin(int i, Vector3 p, float t)
            {
                var (row, sector, _) = Bin(i, p, t);
                float skin = 0f;
                for (int k = -1; k <= 1; k++)
                    skin = Mathf.Max(skin, _r[i, row, (sector + k + Sectors) % Sectors]);
                return skin;
            }
        }

        // Moves every part vertex with the nearest bone segment of the procedural rig onto the same segment of the posed UMA
        // skeleton: same fraction along it, same offset from it, turned with it. The head maps chin to crown onto the UMA
        // head's own chin to crown and scales as a whole, so hair, hats and beast heads keep their size relative to the face
        // they replace. Returns the segments, which keep reading the UMA bones.
        static List<Segment> Retarget(Mesh parts, NpcMeshes.Rig rig, Dictionary<string, Transform> bones, Body body, bool beast)
        {
            System.Func<Vector3> P(string name)
            {
                var t = bones[name];
                return () => t.position;
            }

            var headBone = bones["head"];
            // The head does not move between the poses; its extent is measured once, relative to the head bone.
            Vector3 chin = headBone.InverseTransformPoint(new Vector3(body.HeadCentre.x, body.Chin, body.HeadCentre.z));
            Vector3 crown = headBone.InverseTransformPoint(new Vector3(body.HeadCentre.x, body.HeadTop, body.HeadCentre.z));
            Vector3 throat = headBone.InverseTransformPoint(new Vector3(body.HeadCentre.x, body.Chin, headBone.position.z));
            Vector3 head = (Vector3)rig.Head;
            var segs = new List<Segment>
            {
                new Segment((Vector3)rig.Hip, (Vector3)rig.Chest, P("pelvis"), P("neck_01"), "spine_01"),
                // The procedural chest point sits in front of the neck, so Chest→Neck leans far forward while the UMA neck
                // stands upright: turned by that difference, a collar behind the neck swung up over the face. The neck
                // turns by its own axis, base of the skull to the head's centre.
                new Segment((Vector3)rig.Chest, (Vector3)rig.Neck, P("neck_01"), () => headBone.TransformPoint(throat), "neck_01")
                {
                    AxisFrom = (Vector3)(rig.Head - rig.Neck),
                    AxisTo = () => headBone.position - bones["neck_01"].position,
                },
                new Segment(new Vector3(head.x, rig.Neck.y, head.z), head + Vector3.up * rig.HeadR,
                    () => headBone.TransformPoint(chin), () => headBone.TransformPoint(crown), "head", true),
            };
            Vector3 chestMid = (Vector3)rig.Chest + Vector3.down * (0.02f * rig.H);
            var armL = bones[Side("upperarm", true, bones)];
            var armR = bones[Side("upperarm", false, bones)];
            segs.Add(new Segment((Vector3)rig.HipL, (Vector3)rig.HipR, P(Side("thigh", true, bones)), P(Side("thigh", false, bones)), "pelvis"));
            foreach (bool left in new[] { true, false })
            {
                string S(string b) => Side(b, left, bones);
                var hand = bones[S("hand")];
                var middle = bones[S("middle_01")];
                var ball = bones[S("ball")];
                Vector3 ankle = (Vector3)(left ? rig.AnkleL : rig.AnkleR);
                Vector3 toe = new Vector3(ankle.x, 0f, ankle.z + 0.12f * rig.H);
                segs.Add(new Segment(chestMid, (Vector3)(left ? rig.ShoulderL : rig.ShoulderR), () => (armL.position + armR.position) * 0.5f,
                    P(S("upperarm")), S("clavicle")));
                segs.Add(new Segment((Vector3)(left ? rig.ShoulderL : rig.ShoulderR), (Vector3)(left ? rig.ElbowL : rig.ElbowR), P(S("upperarm")),
                    P(S("lowerarm")), S("upperarm")) { ArmSide = left ? -1 : 1 });
                segs.Add(new Segment((Vector3)(left ? rig.ElbowL : rig.ElbowR), (Vector3)(left ? rig.HandL : rig.HandR), P(S("lowerarm")),
                    () => (hand.position + middle.position) * 0.5f, S("lowerarm"), false, S("hand"), 0.85f) { ArmSide = left ? -1 : 1 });
                segs.Add(new Segment((Vector3)(left ? rig.HipL : rig.HipR), (Vector3)(left ? rig.KneeL : rig.KneeR), P(S("thigh")), P(S("calf")), S("thigh")));
                segs.Add(new Segment((Vector3)(left ? rig.KneeL : rig.KneeR), ankle, P(S("calf")), P(S("foot")), S("calf")));
                segs.Add(new Segment(ankle, toe, P(S("foot")), () => new Vector3(ball.position.x, 0f, ball.position.z), S("foot")));
            }

            // Fangs and tusks hang from the procedural mouth line (head centre − 0.42 head radii, NpcMeshes.Head), and
            // the UMA lips sit at their own height: mapped chin to crown alone they landed below the lips or on a cheek.
            // So the head maps in pieces between the chin, the mouth, the nose tip (−0.2, the plain nose's tipY), the eye
            // line (+0.05, the default eyeY) and the crown: mapped mouth to crown alone a goblin nose rose to between
            // the UMA eyes, over the UMA nose's own tip.
            float headLen = rig.Head.y + rig.HeadR - rig.Neck.y;
            float From(float y) => (rig.Head.y + y * rig.HeadR - rig.Neck.y) / headLen;
            float To(float drawn, float fallback) => float.IsNaN(drawn) ? fallback : (drawn - body.Chin) / (body.HeadTop - body.Chin);
            float[] knotFrom = { 0f, From(-0.42f), From(-0.2f), From(0.05f), 1f };
            float[] knotTo = { 0f, To(body.Mouth, knotFrom[1]), To(body.Nose, knotFrom[2]), To(body.Eyes, knotFrom[3]), 1f };
            // A beast head slot is the procedural beast head's layout, chin to crown; its nose and eyes are not the plain
            // face's knots.
            bool knotted = !beast;
            for (int i = 1; i < knotFrom.Length; i++)
                knotted &= knotFrom[i] > knotFrom[i - 1] && knotTo[i] > knotTo[i - 1];
            var verts = parts.vertices;
            var normals = parts.normals;
            var riders = Riders(parts);
            for (int v = 0; v < verts.Length; v++)
            {
                int best = Nearest(segs, verts[v], false, out float t, riders[v]);
                var s = segs[best];
                Vector3 from = s.B - s.A, to = s.B2 - s.A2;
                Quaternion turn = s.AxisFrom.HasValue ? Quaternion.FromToRotation(s.AxisFrom.Value, s.AxisTo()) : Quaternion.FromToRotation(from, to);
                float k = s.Head ? to.magnitude / Mathf.Max(from.magnitude, 1e-5f) : 1f;
                float along = s.Head && knotted ? Piecewise(t, knotFrom, knotTo) : t;
                verts[v] = s.A2 + along * to + turn * (verts[v] - s.At(t, false)) * k;
                if (normals.Length == verts.Length)
                    normals[v] = turn * normals[v];
            }
            parts.vertices = verts;
            if (normals.Length == verts.Length)
                parts.normals = normals;
            parts.RecalculateBounds();
            return segs;
        }

        // Maps t through the knots from[i] -> to[i] (both rising from 0 to 1), straight between them.
        static float Piecewise(float t, float[] from, float[] to)
        {
            int i = 1;
            while (i < from.Length - 1 && t > from[i])
                i++;
            return to[i - 1] + (t - from[i - 1]) * (to[i] - to[i - 1]) / (from[i] - from[i - 1]);
        }

        // The rider tag of each part vertex (NpcMeshes.BuildParts writes it to UV1.x).
        static int[] Riders(Mesh parts)
        {
            var uv = new List<Vector2>();
            parts.GetUVs(1, uv);
            var riders = new int[parts.vertexCount];
            for (int i = 0; i < riders.Length && i < uv.Count; i++)
                riders[i] = Mathf.RoundToInt(uv[i].x);
            return riders;
        }

        // Skins the placed parts to the UMA skeleton as it stands: each vertex follows the bone of its nearest segment,
        // blended with the second nearest where the two are within a few centimetres (shoulders, elbows, hips, knees), so
        // a sleeve bends with the arm instead of tearing at the joint.
        static SkinnedMeshRenderer Bind(GameObject avatar, Mesh parts, List<Segment> segs, Dictionary<string, Transform> bones,
            Material[] mats, float height)
        {
            var go = new GameObject("parts");
            go.transform.SetParent(avatar.transform, false);
            var used = new List<Transform>();
            int Index(string name)
            {
                var t = bones[name];
                int i = used.IndexOf(t);
                if (i < 0)
                {
                    used.Add(t);
                    i = used.Count - 1;
                }
                return i;
            }

            float blend = 0.03f * height;
            var verts = parts.vertices;
            var riders = Riders(parts);
            var weights = new BoneWeight[verts.Length];
            for (int v = 0; v < verts.Length; v++)
            {
                Vector3 p = go.transform.TransformPoint(verts[v]);
                int first = -1, second = -1;
                float d1 = float.MaxValue, d2 = float.MaxValue, t1 = 0f, t2 = 0f;
                for (int i = 0; i < segs.Count; i++)
                {
                    float t = segs[i].Along(p, true);
                    float d = (p - segs[i].At(t, true)).magnitude;
                    if (!segs[i].Carries(riders[v]))
                        continue;
                    if (d < d1)
                    {
                        (second, d2, t2) = (first, d1, t1);
                        (first, d1, t1) = (i, d, t);
                    }
                    else if (d < d2)
                    {
                        (second, d2, t2) = (i, d, t);
                    }
                }

                int b1 = Index(segs[first].BoneAt(t1));
                int b2 = second < 0 ? b1 : Index(segs[second].BoneAt(t2));
                float w2 = b2 == b1 ? 0f : 0.5f * Mathf.Clamp01(1f - (d2 - d1) / blend);
                weights[v] = new BoneWeight { boneIndex0 = b1, weight0 = 1f - w2, boneIndex1 = b2, weight1 = w2 };
            }

            parts.boneWeights = weights;
            parts.bindposes = used.Select(b => b.worldToLocalMatrix * go.transform.localToWorldMatrix).ToArray();
            var smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.bones = used.ToArray();
            smr.rootBone = bones["pelvis"];
            smr.sharedMesh = parts;
            smr.sharedMaterials = mats;
            smr.updateWhenOffscreen = true;
            return smr;
        }

        // Fits the skinned parts to the body in the bind pose: cloth inside the skin is pushed out past it, then every
        // body triangle whose corners all sit under tight cloth is hidden (UMA wardrobe hides the body under clothes the
        // same way; low-poly cloth spans the body's curves, so pushing cloth alone leaves skin showing between its
        // vertices). The face is never hidden. The parts are rebound in this pose. Returns the hidden triangle count.
        static int Fit(GameObject avatar, SkinnedMeshRenderer cloth, List<Segment> segs, float margin)
        {
            var bodies = avatar.GetComponentsInChildren<SkinnedMeshRenderer>().Where(r => r != cloth).ToArray();
            var body = Body.Sample(bodies);
            var reach = new Reach(segs, body);
            var mesh = cloth.sharedMesh;
            var baked = new Mesh();
            cloth.BakeMesh(baked, true);
            var verts = baked.vertices;
            Object.DestroyImmediate(baked);
            var riders = Riders(mesh);
            // The longest edge at each vertex. On the head every direction curves, so a flat face between two cleared
            // vertices still dips into the skull by about L²/8R (a headband across a wide brow showed skin in stripes);
            // limbs curve only around their axis, where long edges run straight.
            var edge = new float[verts.Length];
            var faces = mesh.triangles;
            for (int i = 0; i + 2 < faces.Length; i += 3)
            {
                for (int k = 0; k < 3; k++)
                {
                    int a = faces[i + k], b = faces[i + (k + 1) % 3];
                    float l = (verts[a] - verts[b]).magnitude;
                    edge[a] = Mathf.Max(edge[a], l);
                    edge[b] = Mathf.Max(edge[b], l);
                }
            }
            var world = verts.Select(cloth.transform.TransformPoint).ToArray();
            var rooted = Seat(world, faces, riders, body, margin);
            for (int v = 0; v < verts.Length; v++)
            {
                Vector3 p = world[v];
                int best = Nearest(segs, p, true, out float t, riders[v]);
                // A seated piece already sits on the skin; clearing by the binned radius would lift its root off again.
                if (!rooted[v])
                {
                    float sag = 0f;
                    if (segs[best].Head)
                    {
                        float r = Mathf.Max((p - (segs[best].A2 + segs[best].B2) * 0.5f).magnitude, 0.03f);
                        // Capped: a face wider than the head's radius is a brim or a veil, not a band hugging the skull.
                        sag = Mathf.Min(edge[v] * edge[v] / (8f * r), 0.25f * r);
                    }
                    p = reach.Clear(best, p, t, margin + sag);
                }
                verts[v] = cloth.transform.InverseTransformPoint(p);
            }
            mesh.vertices = verts;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh.bindposes = cloth.bones.Select(b => b.worldToLocalMatrix * cloth.transform.localToWorldMatrix).ToArray();

            var colliderGo = new GameObject("cloth-collider");
            colliderGo.transform.SetParent(cloth.transform, false);
            var collider = colliderGo.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;
            Physics.SyncTransforms();
            bool backfaces = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;
            int hidden = 0;
            try
            {
                foreach (var smr in bodies)
                {
                    var skin = new Mesh();
                    smr.BakeMesh(skin, true);
                    var points = skin.vertices;
                    Object.DestroyImmediate(skin);
                    var weights = smr.sharedMesh.boneWeights;
                    int head = System.Array.FindIndex(smr.bones, b => b != null && b.name == "head");
                    // Hair is merged into the body renderer; strands that swing ride their own bones, not the head, and
                    // hanging behind a cape they would test as covered skin and vanish.
                    bool[] hair = HairVertices(smr);
                    // Wings, tails and capes ride their own swing chains too, and reach past the arms and hands: a ray
                    // from the arm toward a wing tip crosses a held tool and would hide the membrane behind it.
                    bool[] swung = smr.bones.Select(b => b != null && b.name.StartsWith("sw_", System.StringComparison.Ordinal)).ToArray();
                    var covered = new bool[points.Length];
                    for (int i = 0; i < points.Length; i++)
                    {
                        if (hair[i] || (i < weights.Length && swung[weights[i].boneIndex0] && weights[i].weight0 > 0.5f))
                            continue;
                        if (head >= 0 && i < weights.Length && weights[i].boneIndex0 == head && weights[i].weight0 > 0.5f)
                        {
                            continue;
                        }
                        Vector3 w = smr.transform.TransformPoint(points[i]);
                        int seg = Nearest(segs, w, true, out float t);
                        Vector3 c = segs[seg].Head ? (segs[seg].A2 + segs[seg].B2) * 0.5f : segs[seg].At(t, true);
                        Vector3 outward = w - c;
                        float d = outward.magnitude;
                        // Cloth more than a few centimetres off the skin is loose (a cape, a skirt's flare): the skin
                        // under it stays, since it shows through the gaps such cloth leaves.
                        covered[i] = d > 1e-4f && Physics.Raycast(c, outward / d, out var hit, d + 4f * margin) && hit.collider == collider;
                    }

                    var shared = smr.sharedMesh;
                    for (int sub = 0; sub < shared.subMeshCount; sub++)
                    {
                        var tris = shared.GetTriangles(sub);
                        var kept = new List<int>(tris.Length);
                        for (int i = 0; i + 2 < tris.Length; i += 3)
                        {
                            if (covered[tris[i]] && covered[tris[i + 1]] && covered[tris[i + 2]])
                            {
                                hidden++;
                                continue;
                            }
                            kept.Add(tris[i]);
                            kept.Add(tris[i + 1]);
                            kept.Add(tris[i + 2]);
                        }
                        shared.SetTriangles(kept, sub);
                    }
                }
            }
            finally
            {
                Physics.queriesHitBackfaces = backfaces;
                Object.DestroyImmediate(colliderGo);
            }
            return hidden;
        }

        // The head parts are retargeted by the head's height alone, so on a UMA head narrower or shallower for its height
        // than the procedural one (a goblin's), ears, tusks and beards were left hanging beside it. Each connected piece
        // grown from the head (NpcMeshes.RideHead) moves whole until it rests on the head skin, its shape kept; a decal
        // is laid on the skin `sink` clear. Returns which vertices belong to pieces seated on the head (they skip
        // clearing).
        static bool[] Seat(Vector3[] world, int[] faces, int[] riders, Body body, float sink)
        {
            // Facet splitting gives each face its own vertices; pieces are joined through shared positions.
            var parent = Enumerable.Range(0, world.Length).ToArray();
            int Root(int x)
            {
                while (parent[x] != x)
                    x = parent[x] = parent[parent[x]];
                return x;
            }
            var weld = new Dictionary<Vector3Int, int>();
            for (int v = 0; v < world.Length; v++)
            {
                if (riders[v] != NpcMeshes.RideHead)
                    continue;
                var key = Vector3Int.RoundToInt(world[v] * 1e4f);
                if (weld.TryGetValue(key, out int other))
                    parent[Root(v)] = Root(other);
                else
                    weld[key] = v;
            }
            for (int i = 0; i + 2 < faces.Length; i += 3)
            {
                if (riders[faces[i]] != NpcMeshes.RideHead)
                    continue;
                parent[Root(faces[i + 1])] = Root(faces[i]);
                parent[Root(faces[i + 2])] = Root(faces[i]);
            }

            // Per piece: the closest pair of its vertex and a head skin vertex. Binned skin (Reach) is too coarse here: a
            // wedge of it reaches out to the cheek or jaw, and an ear root floating beside a narrow temple read as
            // buried. A piece hanging below the chin (a beard onto the chest) is anchored there too and is left to
            // clearing.
            var head = Enumerable.Range(0, body.Points.Count).Where(i => body.OnHead[i]).ToArray();
            var nearest = new int[world.Length];
            var closest = new Dictionary<int, (float d, int v)>();
            var offHead = new HashSet<int>();
            for (int v = 0; v < world.Length; v++)
            {
                if (riders[v] != NpcMeshes.RideHead)
                    continue;
                int piece = Root(v);
                // Below the chin, not by nearest segment: a goblin's ear tip stands nearer the shoulder than the head's axis.
                if (world[v].y < body.Chin)
                {
                    offHead.Add(piece);
                    continue;
                }
                float near = float.MaxValue;
                foreach (int i in head)
                {
                    float d = (world[v] - body.Points[i]).sqrMagnitude;
                    if (d < near)
                        (near, nearest[v]) = (d, i);
                }
                if (!closest.TryGetValue(piece, out var best) || near < best.d)
                    closest[piece] = (near, v);
            }

            var rooted = new bool[world.Length];
            foreach (var (piece, (_, v)) in closest)
            {
                if (offHead.Contains(piece))
                    continue;
                // A piece lying on the face (war paint, a gaping mouth, a scar) is laid on it vertex by vertex, the whole
                // margin clear so the skin cannot show through. Any other piece moves whole along the skin's normal:
                // out until half of it clears the skin (a tusk the UMA face had swallowed stands out of it again, while
                // a bulge meant to sit half sunk, a zombie's bared skull, stays so) or in until its nearest vertex
                // touches it (an ear left beside a narrow temple). Pressing buried vertices onto the skin instead
                // flattened tusks into decals; clearing the deepest vertex floated half-sunk bulges off the head.
                // Flat means shallow off the skin for its width along it: a short tusk hugging the cheek is as close as
                // paint, not as thin.
                bool flat = Flatness(world, riders, piece, Root, body.Normals[nearest[v]]) < 0.3f;
                var heights = new List<(float h, int u)>();
                for (int u = 0; u < world.Length; u++)
                {
                    if (riders[u] == NpcMeshes.RideHead && Root(u) == piece)
                        heights.Add((Vector3.Dot(world[u] - body.Points[nearest[u]], body.Normals[nearest[u]]), u));
                }
                heights.Sort((a, b) => a.h.CompareTo(b.h));
                var (median, mid) = heights[heights.Count / 2];
                Vector3 off = Vector3.zero;
                if (!flat && median < 0f)
                    off = body.Normals[nearest[mid]] * -median;
                else if (!flat && heights[0].h > 0f)
                    off = body.Points[nearest[v]] - world[v];
                for (int u = 0; u < world.Length; u++)
                {
                    if (riders[u] != NpcMeshes.RideHead || Root(u) != piece)
                        continue;
                    rooted[u] = true;
                    world[u] += off;
                    if (!flat)
                        continue;
                    Vector3 n = body.Normals[nearest[u]];
                    float h = Vector3.Dot(world[u] - body.Points[nearest[u]], n);
                    if (h < sink)
                        world[u] += n * (sink - h);
                }
            }
            return rooted;
        }

        // Depth of a piece along the skin normal `n` over its widest extent across it.
        static float Flatness(Vector3[] world, int[] riders, int piece, System.Func<int, int> root, Vector3 n)
        {
            Vector3 u = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized, w = Vector3.Cross(n, u);
            float nLo = float.MaxValue, nHi = float.MinValue, uLo = float.MaxValue, uHi = float.MinValue, wLo = float.MaxValue, wHi = float.MinValue;
            for (int v = 0; v < world.Length; v++)
            {
                if (riders[v] != NpcMeshes.RideHead || root(v) != piece)
                    continue;
                float a = Vector3.Dot(world[v], n), b = Vector3.Dot(world[v], u), c = Vector3.Dot(world[v], w);
                (nLo, nHi) = (Mathf.Min(nLo, a), Mathf.Max(nHi, a));
                (uLo, uHi) = (Mathf.Min(uLo, b), Mathf.Max(uHi, b));
                (wLo, wHi) = (Mathf.Min(wLo, c), Mathf.Max(wHi, c));
            }
            return (nHi - nLo) / Mathf.Max(Mathf.Max(uHi - uLo, wHi - wLo), 1e-5f);
        }

        // The rig's left is negative x; the base's "_l" bones may face either way, so sides are matched by position.
        static string Side(string bone, bool left, Dictionary<string, Transform> bones) =>
            (bones[bone + "_l"].position.x < 0f) == left ? bone + "_l" : bone + "_r";
    }
}
