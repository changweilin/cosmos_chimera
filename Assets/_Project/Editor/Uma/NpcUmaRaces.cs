using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.WorldGen;
using Newtonsoft.Json.Linq;
using UMA;
using UMA.CharacterSystem;
using UMA.Editors.ModelToRace;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Cosmimera.EditorTools
{
    /// <summary>Builds the NPC UMA races from the per-race base FBX (ADR-0015, docs/design/npc-uma-looks.md#種族基底).</summary>
    public static class NpcUmaRaces
    {
        /// <summary>Folder holding the race tables, the base FBX and the generated races.</summary>
        public const string Root = "Assets/_Project/Art/Characters/_UMA/Npc";

        /// <summary>Folder of the generated races, one subfolder per base id.</summary>
        public const string RacesDir = Root + "/Races";

        const string BasesDir = Root + "/Bases";

        /// <summary>Folder of the hair FBX (forge npc_bases.py hair): one per base whose race grows hair.</summary>
        public const string HairDir = Root + "/Hair";

        /// <summary>Folder of the beard FBX (forge npc_bases.py beard): one per male base whose race grows hair.</summary>
        public const string BeardDir = Root + "/Beard";

        /// <summary>Folder of the beast head FBX (forge npc_bases.py head): one per base of a race with a head slot.</summary>
        public const string HeadDir = Root + "/Head";

        /// <summary>Folder of the region piece and era trim FBX (forge npc_bases.py outfit): one per base.</summary>
        public const string OutfitDir = Root + "/Outfit";

        // UMA reserves "Root" for the avatar container it creates above "Global"; the MPFB game_engine rig names its
        // top bone Root as well, so the import renames it. Nothing in the bases is weighted to it.
        /// <summary>Name the bases' top bone takes inside UMA.</summary>
        public const string RigRoot = "Rig_Root";

        static string[] BasePaths() =>
            Directory.Exists(BasesDir)
                ? Directory.GetFiles(BasesDir, "*.fbx").Select(p => p.Replace('\\', '/')).OrderBy(p => p).ToArray()
                : new string[0];

        /// <summary>Sets every base FBX to a readable Humanoid model built from its own bind pose, and every hair, beard,
        /// beast head and outfit FBX to a readable model with its shape keys.</summary>
        /// <remarks>
        /// Pre: base FBX files sit in _UMA/Npc/Bases (forge npc_bases.py bake), hair FBX in _UMA/Npc/Hair (npc_bases.py hair),
        /// beard FBX in _UMA/Npc/Beard (npc_bases.py beard), beast head FBX in _UMA/Npc/Head (npc_bases.py head), outfit
        /// FBX in _UMA/Npc/Outfit (npc_bases.py outfit).
        /// Post: each base imports with AnimationType.Human, CreateFromThisModel, Read/Write and shape keys on, no
        /// animation; logs avatar validity. Each hair, beard, head and outfit FBX imports Generic, Read/Write and shape keys
        /// on, no animation.
        /// Side effects: rewrites the FBX .meta files and reimports them.
        /// </remarks>
        public static void Configure()
        {
            foreach (var path in BasePaths())
            {
                if (AssetImporter.GetAtPath(path) is not ModelImporter mi)
                {
                    Debug.LogError($"[NpcUmaRaces] not a model: {path}");
                    continue;
                }
                mi.animationType = ModelImporterAnimationType.Human;
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                mi.importAnimation = false;
                // UMA's slot builder copies vertices and shape keys off the mesh.
                mi.isReadable = true;
                mi.importBlendShapes = true;
                mi.SaveAndReimport();
                var avatar = AssetDatabase.LoadAssetAtPath<Avatar>(path);
                Debug.Log($"[NpcUmaRaces] {Path.GetFileNameWithoutExtension(path)} avatar valid={avatar != null && avatar.isValid} human={avatar != null && avatar.isHuman}");
            }
            foreach (var path in WornPaths(HairDir).Concat(WornPaths(BeardDir)).Concat(WornPaths(HeadDir)).Concat(WornPaths(OutfitDir)))
            {
                if (AssetImporter.GetAtPath(path) is not ModelImporter mi)
                {
                    Debug.LogError($"[NpcUmaRaces] not a model: {path}");
                    continue;
                }
                // Wardrobe slots need no avatar: UMA binds them to the race's bones by name.
                mi.animationType = ModelImporterAnimationType.Generic;
                mi.importAnimation = false;
                mi.isReadable = true;
                mi.importBlendShapes = true;
                mi.SaveAndReimport();
            }
        }

        static string[] WornPaths(string dir) =>
            Directory.Exists(dir)
                ? Directory.GetFiles(dir, "*.fbx").Select(p => p.Replace('\\', '/')).OrderBy(p => p).ToArray()
                : new string[0];

        /// <summary>Rebuilds one UMA race per base FBX, with one DNA per channel of NpcMeshes.UmaChannels.</summary>
        /// <remarks>
        /// Pre: Configure() has run; race_bases.json and race_keys.json are current (UmaRaceBaseTests pass).
        /// Post: Races/&lt;id&gt;/ holds race &lt;id&gt; (body slots carrying every baked key, TPose, base recipe) and
        /// &lt;id&gt;_DNA, whose DNA default to the race mean and drive each "&lt;channel&gt;+"/"-" key at weight
        /// (value − mean) / per; a race that grows hair also holds one hair wardrobe recipe per style (HairRecipePath),
        /// and its male base one beard wardrobe recipe per style (BeardRecipePath); a race with a head slot holds that
        /// head's wardrobe recipe (HeadRecipePath), which hides the base's face parts and, by a MeshHideAsset, its head skin;
        /// every race holds one wardrobe recipe per region piece, era trim and cut slot (OutfitRecipePath), in the wardrobe
        /// regions of OutfitRegions it gains.
        /// The UMA Global Library is rebuilt. Logs every channel that drives nothing.
        /// Side effects: deletes and recreates Races/ (asset GUIDs change); rewrites the UMA asset index.
        /// Throws when a base fails UMA's import checks, a race that grows hair has no hair FBX (or, male, no beard FBX), or a
        /// race with a head slot has no head FBX.
        /// </remarks>
        public static void Build()
        {
            var bases = Load("race_bases.json");
            var keys = Load("race_keys.json");
            if (AssetDatabase.IsValidFolder(RacesDir))
                AssetDatabase.DeleteAsset(RacesDir);
            AssetDatabase.CreateFolder(Root, "Races");
            var built = new List<(string id, RaceData race)>();
            foreach (var path in BasePaths())
            {
                string id = Path.GetFileNameWithoutExtension(path);
                // The forge still bakes a base for every humanoid race; those left procedural build no race.
                if (!NpcMeshes.UmaCarries((NpcRace)Enum.Parse(typeof(NpcRace), id.Split('_')[1], true)))
                    continue;
                if (bases[id] == null || keys[id] == null)
                    throw new InvalidOperationException($"{id}: missing from race_bases.json or race_keys.json");
                built.Add((id, BuildRace(path, id)));
            }
            AssetDatabase.SaveAssets();
            // The base recipe names its slots; they resolve only once the library indexes them, and AddDna re-saves it.
            UmaLibrary.Rebuild();
            foreach (var (id, race) in built)
            {
                var unused = AddDna(race, id, (JObject)bases[id], (JObject)keys[id], $"{BasesDir}/{id}.fbx");
                Debug.Log($"[NpcUmaRaces] {id} slots={((UMATextRecipe)race.baseRaceRecipe).PackedLoad().slotsV3.Count(s => !string.IsNullOrEmpty(s.id))} " +
                          $"dna={NpcMeshes.UmaChannels.Count} inert={string.Join(",", unused)}");
            }
            var gradient = HairGradient();
            foreach (var (id, race) in built)
            {
                BuildWorn(id, race, gradient, HairDir, "Hair", "hair_", "npc_bases.py hair");
                var raceEnum = (NpcRace)Enum.Parse(typeof(NpcRace), id.Split('_')[1], true);
                if (id.EndsWith("_male", StringComparison.Ordinal) && NpcMeshes.GrowsBeard(raceEnum))
                    BuildWorn(id, race, gradient, BeardDir, "Beard", "beard_", "npc_bases.py beard");
                BuildHead(id, race);
                BuildOutfit(id, race);
            }
            AssetDatabase.SaveAssets();
            UmaLibrary.Rebuild();
        }

        /// <summary>Shape key on every hair slot (forge npc_hair.py) that presses the hair over the hat line onto the scalp.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none. REQ: npc-uma-looks.md#髮型.</remarks>
        public const string HatKey = "npc_hat";

        /// <summary>Shape key on every beard slot (forge npc_beard.py): 0 draws the shortest beard Look.BeardLength allows,
        /// 1 the longest, linearly between.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none. REQ: npc-uma-looks.md#鬍鬚.</remarks>
        public const string BeardLengthKey = "npc_beard_length";

        /// <summary>Beard lengths (Look.BeardLength, head radii below the chin) at BeardLengthKey 0 and 1; forge
        /// npc/beard_styles.json min_length and max_length.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const float BeardShortest = 0.5f, BeardLongest = 2.4f;

        /// <summary>Shape keys on every beast head slot (forge npc_beast_head.py): "npc_snout" 0 draws the race's shortest
        /// snout and 1 its longest; "npc_ruff" the werewolf's smallest and largest ruff. Weights: NpcUmaRecipe.Beast.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none. REQ: npc-uma-looks.md#獸頭.</remarks>
        public const string SnoutKey = "npc_snout", RuffKey = "npc_ruff";

        /// <summary>A body triangle with any corner weighted past this to the head bone hides under a beast head slot (forge
        /// npc_beast_head.py HIDE_WEIGHT, whose neck stump covers the cut).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const float HeadHideWeight = 0.5f;

        /// <summary>Where the beast head wardrobe recipe of one base lives once Build has run.</summary>
        /// <remarks>
        /// Pre: id is a base id of a race with a head slot ("npc_werewolf_male"); slot is NpcUmaRecipe.HeadSlot ("head_werewolf").
        /// Post: the asset path. Side effects: none.
        /// </remarks>
        public static string HeadRecipePath(string id, string slot)
        {
            string style = slot.Substring("head_".Length);
            return $"{RacesDir}/{id}/Face/{style}/{id}/{id}_{style}_Wardrobe.asset";
        }

        /// <summary>Where the beard wardrobe recipe of one style on one male base lives once Build has run.</summary>
        /// <remarks>
        /// Pre: id is a male base id ("npc_dwarf_male"); slot is a beard slot of NpcUmaRecipe.Beard ("beard_full").
        /// Post: the asset path (it exists only for male bases of races that grow hair, after Build). Side effects: none.
        /// </remarks>
        public static string BeardRecipePath(string id, string slot)
        {
            string style = slot.Substring("beard_".Length);
            return $"{RacesDir}/{id}/Beard/{style}/{id}/{id}_{style}_Wardrobe.asset";
        }

        /// <summary>Where the hair wardrobe recipe of one style on one base lives once Build has run.</summary>
        /// <remarks>
        /// Pre: id is a base id ("npc_human_male"); slot is a hair slot of NpcUmaRecipe.Hair ("hair_long").
        /// Post: the asset path (it exists only for races that grow hair, after Build). Side effects: none.
        /// </remarks>
        public static string HairRecipePath(string id, string slot)
        {
            string style = slot.Substring("hair_".Length);
            return $"{RacesDir}/{id}/Hair/{style}/{id}/{id}_{style}_Wardrobe.asset";
        }

        /// <summary>Outfit slot name prefixes (forge npc_outfit.py, npc_cut.py) and the wardrobe region each is worn in;
        /// skirts and trousers share "Bottom", so one replaces the other.</summary>
        /// <remarks>Pre: none. Post: constant; every prefix ends in '_'. Side effects: none. REQ: npc-uma-looks.md#服裝.</remarks>
        public static readonly (string prefix, string region)[] OutfitRegions =
        {
            ("piece_", "Piece"), ("trim_", "Trim"), ("top_", "Top"), ("skirt_", "Bottom"), ("legs_", "Bottom"), ("boots_", "Boots"),
            ("puff_", "Puff"), ("cuff_", "Cuff"), ("sleeve_", "Sleeve"),
        };

        /// <summary>Slot name prefixes of the race's own swinging slots (forge npc_appendage.py) and their wardrobe regions;
        /// an outfit FBX carries them only on the bases of races that have them.</summary>
        /// <remarks>Pre: none. Post: constant; every prefix ends in '_'. Side effects: none. REQ: npc-uma-looks.md#翼尾披風.</remarks>
        public static readonly (string prefix, string region)[] AppendageRegions =
        {
            ("wings_", "Wings"), ("tail_", "Tail"), ("cape_", "Cape"),
        };

        /// <summary>Shape keys on the cut slots (forge npc_cut.py KEYS): the top's hem and ease, the skirt's length and
        /// flare, the braid band's width; weights NpcUmaRecipe.Fit.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none. REQ: npc-uma-looks.md#服裝.</remarks>
        public const string HemKey = "npc_hem", EaseKey = "npc_ease", FallKey = "npc_fall", FlareKey = "npc_flare",
            BorderKey = "npc_border";

        /// <summary>Where the wardrobe recipe of one outfit slot on one base lives once Build has run.</summary>
        /// <remarks>
        /// Pre: id is a base id of a race UMA carries ("npc_human_female"); slot starts with an OutfitRegions or
        /// AppendageRegions prefix (NpcUmaRecipe.Piece, Trim, Upper, Lower or one of Extras: "piece_Ice", "top_Coat_Long",
        /// "legs_Tight", "wings_Angel"). Post: the asset path. Side effects: none.
        /// </remarks>
        public static string OutfitRecipePath(string id, string slot)
        {
            var (prefix, region) = OutfitRegions.Concat(AppendageRegions)
                .FirstOrDefault(r => slot.StartsWith(r.prefix, StringComparison.Ordinal));
            if (prefix == null)
                throw new ArgumentException($"{slot}: not an outfit slot", nameof(slot));
            string style = WornStyle(prefix, region, slot);
            return $"{RacesDir}/{id}/{region}/{style}/{id}/{id}_{style}_Wardrobe.asset";
        }

        // UMA indexes wardrobe recipes by asset name ("<base>_<style>_Wardrobe"), so wings_Demon and tail_Demon on one base
        // would share a name and one would shadow the other; appendage styles carry their region.
        static string WornStyle(string prefix, string region, string slot)
        {
            string style = slot.Substring(prefix.Length);
            return AppendageRegions.Any(r => r.prefix == prefix) ? region + style : style;
        }

        /// <summary>The colour an outfit slot material takes (forge npc_outfit.py OUTFIT_ROLES and npc_appendage.py roles,
        /// material "npc_wear_&lt;role&gt;") for one resident; fur and dark keep the tone PaintOutfit gives them.</summary>
        /// <remarks>
        /// Pre: material and recipe are not null. Post: true with the colour (alpha 1) when the material is a tinted
        /// role; false otherwise. Side effects: none. Contract change (2026-11-27): replaces OutfitTint(material, out colour
        /// index, out scale), which could not express the feather tips' blend of skin toward hair.
        /// </remarks>
        internal static bool OutfitColour(string material, NpcUmaRecipe recipe, out Color colour)
        {
            colour = Color.white;
            int at = material.IndexOf("npc_wear_", StringComparison.Ordinal);
            if (at < 0)
                return false;
            string role = new string(material.Substring(at + "npc_wear_".Length).TakeWhile(char.IsLetterOrDigit).ToArray());
            if (AppendageTone(role, recipe, out colour))
                return true;
            if (!OutfitTint(role, out int index, out float scale))
                return false;
            colour = recipe.Colour(index) * scale;
            colour.a = 1f;
            return true;
        }

        // npc_appendage.py roles: a name and an optional percentage on it ("body62" = skin x 0.62). NpcMeshes.Wings and Tail
        // tint by the skin (plumage, scales, membrane), feather tips toward the hair, and fix the angel's whites, the
        // claws and the vampire's cape.
        static bool AppendageTone(string role, NpcUmaRecipe recipe, out Color colour)
        {
            string name = new string(role.TakeWhile(char.IsLetter).ToArray());
            string digits = role.Substring(name.Length);
            colour = Color.white;
            // Outfit roles such as "accent2dark" also reach here; only a pure percent suffix names an appendage tone.
            int percent = 100;
            if (digits.Length > 0 && !int.TryParse(digits, out percent))
                return false;
            float scale = percent / 100f;
            Color skin = recipe.Colour(0), hair = recipe.Colour(1);
            Color? tone = name switch
            {
                "body" => skin,
                "mane" => hair,
                "plume" => Color.Lerp(skin, hair, 0.55f),
                "angel" => new Color32(0xF6, 0xF2, 0xE8, 0xFF),
                "angeltip" => new Color32(0xFF, 0xFD, 0xF6, 0xFF),
                "angelcovert" => new Color32(0xED, 0xE6, 0xD8, 0xFF),
                "claw" => new Color32(0x2A, 0x22, 0x24, 0xFF),
                "vampire" => new Color32(0x1E, 0x18, 0x20, 0xFF),
                "vampirelining" => new Color32(0x7A, 0x1E, 0x28, 0xFF),
                _ => null,
            };
            colour = (tone ?? Color.white) * scale;
            colour.a = 1f;
            return tone != null;
        }

        static bool OutfitTint(string role, out int colour, out float scale)
        {
            (colour, scale) = (-1, 1f);
            // NpcMeshes.Signature shades the cape lining and the hood below the accent and lightens the ice gloves'
            // leather by 1.25; Dress shades the cloth below the hip (0.88), the vest fronts (0.8), the future boots (0.9)
            // and the coat's open front (0.6), and blends the hem braid toward the accent.
            (colour, scale) = role switch
            {
                "cloth" => (2, 1f),
                "clothlow" => (2, 0.88f),
                "clothdark" => (2, 0.8f),
                "cloth2" => (3, 1f),
                "cloth2shade" => (3, 0.9f),
                "cloth2dark" => (3, 0.6f),
                "braid" => (9, 1f),
                "accent" => (4, 1f),
                "accentdark" => (4, 0.75f),
                "leather" => (5, 1f),
                "leatherlight" => (5, 1.25f),
                "metal" => (6, 1f),
                "glow" => (7, 1f),
                "bone" => (8, 1f),
                _ => (-1, 1f),
            };
            return colour >= 0;
        }

        /// <summary>Rebuilds only the outfit wardrobe recipes (pieces, trims, cut slots) of races Build already made, from
        /// the current outfit FBX: a re-bake of npc_bases.py outfit without the ~90 min full Build.</summary>
        /// <remarks>
        /// Pre: Build has run since the bases last changed; Configure has run since the outfit FBX changed. Environment
        /// COSMIMERA_NPC_ONLY, when set, is a comma-separated list of base ids to rebuild (default: every built race).
        /// Post: each chosen race's OutfitRegions folders hold the FBX's slots; the UMA Global Library is rebuilt.
        /// Side effects: deletes and recreates those folders (asset GUIDs change); rewrites the UMA asset index.
        /// </remarks>
        public static void BuildOutfits()
        {
            string only = Environment.GetEnvironmentVariable("COSMIMERA_NPC_ONLY");
            var wanted = string.IsNullOrWhiteSpace(only) ? null : new HashSet<string>(only.Split(',').Select(x => x.Trim()));
            int done = 0;
            foreach (string folder in AssetDatabase.GetSubFolders(RacesDir))
            {
                string id = Path.GetFileName(folder);
                if (wanted != null && !wanted.Contains(id))
                    continue;
                var race = AssetDatabase.LoadAssetAtPath<RaceData>($"{folder}/{id}.asset");
                if (race == null)
                    continue;
                foreach (string region in OutfitRegions.Concat(AppendageRegions).Select(r => r.region).Distinct())
                    if (AssetDatabase.IsValidFolder($"{folder}/{region}"))
                        AssetDatabase.DeleteAsset($"{folder}/{region}");
                BuildOutfit(id, race);
                done++;
            }
            if (done == 0)
                throw new InvalidOperationException($"no built race matches COSMIMERA_NPC_ONLY={only}; run Build first");
            AssetDatabase.SaveAssets();
            UmaLibrary.Rebuild();
        }

        // REQ: npc-uma-looks.md#服裝 (row 17) — the region pieces, era trims and cut slots of every race, built from that
        // base's own outfit FBX (forge npc_outfit.py, npc_cut.py) so each sits on that race's and sex's body; their keys
        // share the body keys' names, so the race DNA reshapes them with the body. Regions of their own (OutfitRegions), so
        // a resident wears a top, a skirt or trousers, boots, a piece and a trim at once.
        static void BuildOutfit(string id, RaceData race)
        {
            string fbx = $"{OutfitDir}/{id}.fbx";
            if (!File.Exists(fbx))
                throw new InvalidOperationException($"{id}: no {fbx}; run forge npc_bases.py outfit, then Configure");
            foreach (string region in OutfitRegions.Concat(AppendageRegions).Select(r => r.region).Distinct())
                if (!race.wardrobeSlots.Contains(region))
                    race.wardrobeSlots.Add(region);
            EditorUtility.SetDirty(race);
            var source = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(fbx));
            source.hideFlags = HideFlags.HideAndDontSave;
            source.name = id;
            byte[] restPose = race.TPose.serializedChunk;
            try
            {
                // The storm cape and the wings, tails and capes swing on "sw_" chains (forge npc_appendage.py).
                LendSwingBones(race.TPose, source);
                foreach (var t in source.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Root" && t != source.transform)
                        t.name = RigRoot;
                var names = source.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(r => r.name).ToList();
                var raceEnum = (NpcRace)Enum.Parse(typeof(NpcRace), id.Split('_')[1], true);
                var missing = NpcMeshes.AppendageSlotsOf(raceEnum).Except(names).ToList();
                if (missing.Count > 0)
                    throw new InvalidOperationException($"{id}: {fbx} lacks {string.Join(",", missing)}; re-run forge npc_bases.py outfit");
                foreach (var (prefix, region) in OutfitRegions.Concat(AppendageRegions))
                {
                    var slots = names.Where(n => n.StartsWith(prefix, StringComparison.Ordinal)).ToList();
                    if (slots.Count == 0 && OutfitRegions.Any(r => r.prefix == prefix))
                        throw new InvalidOperationException($"{id}: {fbx} has no {prefix}* mesh; re-run forge npc_bases.py outfit");
                    if (slots.Count == 0)
                        continue;
                    if (!AssetDatabase.IsValidFolder($"{RacesDir}/{id}/{region}"))
                        AssetDatabase.CreateFolder($"{RacesDir}/{id}", region);
                    foreach (string slot in slots)
                        BuildWornStyle(id, race, source, region, prefix, WornStyle(prefix, region, slot), PaintOutfit, slot);
                }
            }
            finally
            {
                race.TPose.serializedChunk = restPose;
                // DeSerialize reads the chunk only while boneInfo is null.
                race.TPose.boneInfo = null;
                race.TPose.DeSerialize();
                Object.DestroyImmediate(source);
            }
        }

        // Toon and outlined like the body; light parts glow as the procedural glow mesh does (ToonScenery, no outline).
        // Tinted roles stay white and take the resident's colour per renderer (OutfitColour); fixed tones are set here.
        static void PaintOutfit(Material mat)
        {
            if (mat.name.Contains("npc_wear_glow"))
            {
                mat.shader = Shader.Find("Cosmimera/ToonScenery") ?? throw new InvalidOperationException("Cosmimera/ToonScenery shader not found");
                mat.SetColor("_BaseColor", Color.white);
                mat.SetFloat("_Glow", 1.2f);
                return;
            }
            mat.shader = Shader.Find("Cosmimera/ToonOutlined") ?? throw new InvalidOperationException("Cosmimera/ToonOutlined shader not found");
            // NpcMeshes.Signature: the ice fur collar EFEBE2; NpcMeshes.Dress: the wasteland shoulder pad 3A3632.
            mat.SetColor("_BaseColor", mat.name.Contains("npc_wear_fur") ? new Color32(0xEF, 0xEB, 0xE2, 0xFF)
                : mat.name.Contains("npc_wear_dark") ? new Color32(0x3A, 0x36, 0x32, 0xFF) : Color.white);
            mat.SetColor("_Shadow", new Color(0.78f, 0.74f, 0.86f, 1f));
            mat.SetFloat("_Bands", 2f);
            mat.SetFloat("_OutlineWidth", 0.0018f);
            mat.SetColor("_OutlineColor", new Color(0.16f, 0.11f, 0.12f, 1f));
            mat.SetFloat("_OutlineDepthBias", 0.006f);
        }

        // The strands' UV0.x runs root to tip (forge npc_hair.py); a grey ramp under the per-resident _BaseColor darkens
        // the roots and lifts the tips, the protagonists' hair gradient without baking a colour.
        static Texture2D HairGradient()
        {
            const int W = 64;
            var tex = new Texture2D(W, 4, TextureFormat.RGBA32, false, false) { name = "npc_hair_gradient", wrapMode = TextureWrapMode.Clamp };
            for (int x = 0; x < W; x++)
            {
                float u = x / (W - 1f);
                float v = u < 0.55f ? Mathf.Lerp(0.62f, 0.84f, u / 0.55f) : Mathf.Lerp(0.84f, 1f, (u - 0.55f) / 0.45f);
                for (int y = 0; y < 4; y++)
                    tex.SetPixel(x, y, new Color(v, v, v, 1f));
            }
            tex.Apply();
            AssetDatabase.CreateAsset(tex, $"{RacesDir}/npc_hair_gradient.asset");
            return tex;
        }

        // REQ: npc-uma-looks.md#多樣性對照 rows 10 and 11 — one wardrobe recipe per hair (beard) style on each base whose
        // race grows hair (each such male base), built from that base's own FBX so it sits on that race's skull and jaw;
        // its shape keys share the body keys' names, so the race DNA reshapes it with the head. Beards follow the hair:
        // fur, feathers, scales and bone grow neither.
        static void BuildWorn(string id, RaceData race, Texture2D gradient, string dir, string region, string prefix, string forge)
        {
            var raceEnum = (NpcRace)Enum.Parse(typeof(NpcRace), id.Split('_')[1], true);
            string fbx = $"{dir}/{id}.fbx";
            bool present = File.Exists(fbx);
            if (!NpcMeshes.GrowsHair(raceEnum))
            {
                if (present)
                    Debug.LogWarning($"[NpcUmaRaces] {id}: race grows no hair; ignoring {fbx}");
                return;
            }
            if (!present)
                throw new InvalidOperationException($"{id}: no {fbx}; run forge {forge}, then Configure");
            var source = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(fbx));
            source.hideFlags = HideFlags.HideAndDontSave;
            source.name = id;
            byte[] restPose = race.TPose.serializedChunk;
            try
            {
                LendSwingBones(race.TPose, source);
                foreach (var t in source.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Root" && t != source.transform)
                        t.name = RigRoot;
                AssetDatabase.CreateFolder($"{RacesDir}/{id}", region);
                var styles = source.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(r => r.name)
                    .Where(n => n.StartsWith(prefix, StringComparison.Ordinal)).ToList();
                // One build per style: a build stages the bones of every part it includes, and each slot would carry
                // (and every resident simulate) the swing chains of all the styles.
                foreach (string style in styles)
                    BuildWornStyle(id, race, source, region, prefix, style.Substring(prefix.Length), mat => PaintHair(mat, gradient));
            }
            finally
            {
                race.TPose.serializedChunk = restPose;
                // DeSerialize reads the chunk only while boneInfo is null.
                race.TPose.boneInfo = null;
                race.TPose.DeSerialize();
                Object.DestroyImmediate(source);
            }
        }

        static ModelToRaceResult BuildWornStyle(string id, RaceData race, GameObject source, string region, string prefix, string style,
            Action<Material> paint, string mesh = null)
        {
            mesh ??= prefix + style;
            AssetDatabase.CreateFolder($"{RacesDir}/{id}/{region}", style);
            var plan = new ModelToRacePlan
            {
                source = source, mode = ModelImportMode.ClothingForExistingRace, targetRace = race,
                outputParent = $"{RacesDir}/{id}/{region}/{style}", registerAssets = false, createAvatarPrefab = false,
            };
            var renderer = source.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == mesh);
            Mesh trimmed = OwnSwingBonesOnly(renderer);
            plan.Scan();
            plan.name = id;
            plan.boneDNA = false;
            plan.blendshapeDNA = false;
            foreach (var part in plan.parts)
            {
                if (part.renderer.name != mesh)
                {
                    part.role = ModelPartRole.Skip;
                    continue;
                }
                // One part per material (a head slot has skin, muzzle, eyes...), one outfit: one wardrobe recipe.
                part.name = part.sourceSubmesh > 0 ? $"{style}_{part.sourceSubmesh}" : style;
                part.outfit = style;
                part.region = region;
                part.equip = false;
            }
            plan.RefreshDNA();
            foreach (var s in plan.shapes)
                s.include = true;
            var result = ModelToRaceBuilder.Build(plan);
            foreach (var path in AssetDatabase.FindAssets("t:Material", new[] { result.folder }).Select(AssetDatabase.GUIDToAssetPath))
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                paint(mat);
                EditorUtility.SetDirty(mat);
            }
            Object.DestroyImmediate(trimmed);
            Debug.Log($"[NpcUmaRaces] {id} {region.ToLowerInvariant()}={string.Join(",", result.wardrobe.Select(w => w.DisplayValue))} shapes={plan.shapes.Count} " +
                      $"swing={renderer.bones.Count(b => b.name.StartsWith("sw_", StringComparison.Ordinal))}");
            return result;
        }

        static void PaintHair(Material mat, Texture2D gradient)
        {
            mat.shader = Shader.Find("Cosmimera/ToonOutlined") ?? throw new InvalidOperationException("Cosmimera/ToonOutlined shader not found");
            mat.SetTexture("_BaseMap", gradient);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetColor("_Shadow", new Color(0.78f, 0.74f, 0.86f, 1f));
            mat.SetFloat("_Bands", 2f);
            mat.SetFloat("_OutlineWidth", 0.0016f);
            mat.SetColor("_OutlineColor", new Color(0.16f, 0.11f, 0.12f, 1f));
            mat.SetFloat("_OutlineDepthBias", 0.006f);
        }

        // REQ: npc-uma-looks.md#獸頭 — a race whose whole face is reshaped wears a head of its own, built from its base's
        // FBX (forge npc_beast_head.py) so it sits on that base's neck; its keys share the body keys' names, so the race DNA
        // reshapes it with the body. Worn, it hides the base's face parts and head skin.
        static void BuildHead(string id, RaceData race)
        {
            var raceEnum = (NpcRace)Enum.Parse(typeof(NpcRace), id.Split('_')[1], true);
            string slot = NpcMeshes.HeadSlotOf(raceEnum);
            string fbx = $"{HeadDir}/{id}.fbx";
            bool present = File.Exists(fbx);
            if (slot == null)
            {
                if (present)
                    Debug.LogWarning($"[NpcUmaRaces] {id}: race has no head slot; ignoring {fbx}");
                return;
            }
            if (!present)
                throw new InvalidOperationException($"{id}: no {fbx}; run forge npc_bases.py head, then Configure");
            var source = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(fbx));
            source.hideFlags = HideFlags.HideAndDontSave;
            source.name = id;
            try
            {
                foreach (var t in source.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Root" && t != source.transform)
                        t.name = RigRoot;
                AssetDatabase.CreateFolder($"{RacesDir}/{id}", "Face");
                var result = BuildWornStyle(id, race, source, "Face", "head_", slot.Substring("head_".Length), mat => PaintHead(id, mat));
                HideFace(id, race, result.wardrobe.Single(), $"{RacesDir}/{id}/Face");
                var skin = AssetDatabase.FindAssets("t:Material", new[] { result.folder }).Select(AssetDatabase.GUIDToAssetPath)
                    .Where(p => Path.GetFileName(p).Contains("_skin_")).Select(AssetDatabase.LoadAssetAtPath<Material>).Single();
                NpcFaceMarkMaps.BakeBeast(id, raceEnum, fbx, skin, result.folder);
            }
            finally
            {
                Object.DestroyImmediate(source);
            }
        }

        // The head's eyes are the base's own eyeballs and its skin is the base's skin: each material takes the race
        // material of its kind (eye shader, sclera, toon skin), so a resident's eye and skin parameters tint both alike.
        // The base's face mark maps are painted on its human face UV and stay off.
        static void PaintHead(string id, Material mat)
        {
            string own = $"{RacesDir}/{id}";
            var race = AssetDatabase.FindAssets("t:Material", new[] { own }).Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => Path.GetDirectoryName(p).Replace('\\', '/') == own).ToList();
            string name = mat.name;
            string kind = name.Contains("_eye_") || name.StartsWith("eye_", StringComparison.Ordinal) ? "_eye_"
                : name.Contains("sclerashade_") ? "_sclerashade_"
                : name.Contains("sclera_") ? "_sclera_"
                : "_skin_";
            string from = race.SingleOrDefault(p => Path.GetFileName(p).Contains(kind))
                          ?? throw new InvalidOperationException($"{id}: no race material {kind} for head material {name}");
            var src = AssetDatabase.LoadAssetAtPath<Material>(from);
            mat.shader = src.shader;
            mat.CopyPropertiesFromMaterial(src);
            mat.shaderKeywords = src.shaderKeywords.Where(k => k != "_FACE_MARKS").ToArray();
            if (mat.HasProperty("_MarkMap"))
            {
                // The [Toggle(_FACE_MARKS)] float turns the keyword back on when the material validates.
                mat.SetFloat("_FaceMarks", 0f);
                mat.SetTexture("_MarkMap", null);
                mat.SetTexture("_SpotMap", null);
            }
        }

        // Hides the base's face parts (brows, lashes, mouth, nose, whites, irises: slots of their own) and, through a
        // MeshHideAsset on the body skin, every triangle with a corner weighted past HeadHideWeight to the head bone.
        static void HideFace(string id, RaceData race, UMAWardrobeRecipe recipe, string folder)
        {
            var slots = ((UMATextRecipe)race.baseRaceRecipe).PackedLoad().slotsV3.Where(x => !string.IsNullOrEmpty(x.id)).Select(x => x.id).ToList();
            string[] face = { "_brow_", "_lash_", "_mouth_", "_nose_", "_iris_", "_sclera_" };
            recipe.Hides = slots.Where(x => face.Any(x.Contains)).ToList();
            var skin = slots.Where(x => !face.Any(x.Contains)).Select(x => UMAAssetIndexer.Instance.GetAsset<SlotDataAsset>(x))
                .Where(x => x != null).OrderByDescending(x => x.meshData.vertexCount).FirstOrDefault()
                ?? throw new InvalidOperationException($"{id}: no body skin slot");
            var md = skin.meshData;
            int headHash = UMAUtils.StringToHash("head");
            var onHead = new bool[md.vertexCount];
            for (int v = 0, at = 0; v < md.vertexCount; at += md.ManagedBonesPerVertex[v], v++)
                for (int j = 0; j < md.ManagedBonesPerVertex[v]; j++)
                {
                    var w = md.ManagedBoneWeights[at + j];
                    if (md.boneNameHashes[w.boneIndex] == headHash && w.weight > HeadHideWeight)
                        onHead[v] = true;
                }
            var hide = ScriptableObject.CreateInstance<MeshHideAsset>();
            hide.asset = skin;
            hide.Initialize();
            int hidden = 0;
            for (int sm = 0; sm < md.subMeshCount; sm++)
            {
                int[] tris = md.submeshes[sm].getManagedTriangles(0);
                for (int t = 0; t + 2 < tris.Length; t += 3)
                {
                    if (!onHead[tris[t]] && !onHead[tris[t + 1]] && !onHead[tris[t + 2]])
                        continue;
                    hide.triangleFlags[sm][t / 3] = true;
                    hidden++;
                }
            }
            if (hidden == 0)
                throw new InvalidOperationException($"{id}: no head triangles found on {skin.slotName}");
            hide.UpdateEditorHashAndUVMaskFromFlags(skin);
            AssetDatabase.CreateAsset(hide, $"{folder}/{id}_head_hide.asset");
            recipe.MeshHideAssets.Add(hide);
            EditorUtility.SetDirty(recipe);
            Debug.Log($"[NpcUmaRaces] {id} head hides={string.Join(",", recipe.Hides)} skin={skin.slotName} hidden={hidden}");
        }

        // The hair FBX lists every bone of the rig on every style's mesh, the other styles' swing chains included.
        // Drops the swing bones of chains this style does not weight (keeping each used chain's zero-weight end bone,
        // the solver's tip), remapping weights and bind poses onto a copy of the mesh. Returns the copy to destroy.
        static Mesh OwnSwingBonesOnly(SkinnedMeshRenderer renderer)
        {
            static string Chain(string bone) => bone.Substring(0, bone.LastIndexOf('_'));
            var mesh = Object.Instantiate(renderer.sharedMesh);
            var bones = renderer.bones;
            var weights = mesh.boneWeights;
            var chains = new HashSet<string>();
            foreach (var w in weights)
                foreach (var (i, wt) in new[] { (w.boneIndex0, w.weight0), (w.boneIndex1, w.weight1), (w.boneIndex2, w.weight2), (w.boneIndex3, w.weight3) })
                    if (wt > 0f && bones[i].name.StartsWith("sw_", StringComparison.Ordinal))
                        chains.Add(Chain(bones[i].name));
            var keep = Enumerable.Range(0, bones.Length)
                .Where(i => !bones[i].name.StartsWith("sw_", StringComparison.Ordinal) || chains.Contains(Chain(bones[i].name))).ToList();
            var remap = new int[bones.Length];
            for (int k = 0; k < keep.Count; k++)
                remap[keep[k]] = k;
            for (int v = 0; v < weights.Length; v++)
            {
                var w = weights[v];
                w.boneIndex0 = remap[w.boneIndex0];
                w.boneIndex1 = remap[w.boneIndex1];
                w.boneIndex2 = remap[w.boneIndex2];
                w.boneIndex3 = remap[w.boneIndex3];
                weights[v] = w;
            }
            var bind = mesh.bindposes;
            mesh.boneWeights = weights;
            mesh.bindposes = keep.Select(i => bind[i]).ToArray();
            renderer.sharedMesh = mesh;
            renderer.bones = keep.Select(i => bones[i]).ToArray();
            return mesh;
        }

        // FENCE: UMA's ModelToRace clothing mode refuses any bone missing from the race's T pose, though its builder keeps
        // the slot's extra bones and UMA adds a slot's own bones to the skeleton it generates (as for capes). The long
        // strands' swing chains (forge acg_swing.hair, "sw_hair_*") are such bones, so they are lent to the in-memory
        // T pose for the build at their FBX rest transforms; the caller restores the serialized pose afterwards, so the
        // race asset and its humanoid avatar never carry them. · Still needed while ModelToRacePlan.Validate rejects
        // "Target rig has no bone 'sw_hair_…'" with this call removed. · ADR-0015, npc-uma-looks.md#髮型.
        static void LendSwingBones(UmaTPose pose, GameObject source)
        {
            pose.DeSerialize();
            var lent = new List<SkeletonBone>(pose.boneInfo);
            foreach (var t in source.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("sw_", StringComparison.Ordinal))
                    lent.Add(new SkeletonBone { name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale });
            pose.boneInfo = lent.ToArray();
            pose.Serialize();
        }

        static JObject Load(string file) =>
            (JObject)JObject.Parse(File.ReadAllText(Path.Combine(Root, file)))["bases"];

        // REQ: npc-uma-looks.md#眼睛 — the baked iris texture is one painted brown eye for every base; the eye shader
        // draws each resident's type, size and colours from parameters instead.
        static void UseEyeShader(string id)
        {
            var shader = Shader.Find("Cosmimera/NpcEye") ?? throw new InvalidOperationException("Cosmimera/NpcEye shader not found");
            var eyes = AssetDatabase.FindAssets("t:Material", new[] { $"{RacesDir}/{id}" })
                .Select(AssetDatabase.GUIDToAssetPath).Where(p => Path.GetFileName(p).Contains("_eye_")).ToList();
            if (eyes.Count != 1)
                throw new InvalidOperationException($"{id}: expected one eye material, found {eyes.Count}");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(eyes[0]);
            mat.shader = shader;
            EditorUtility.SetDirty(mat);
        }

        // Face decals are flat strips on the skin: an inverted hull around them would draw black rims.
        static readonly string[] NoOutline = { "sclera", "brow", "lash", "mouth", "nose" };

        // The wizard's materials are URP Lit, which renders the skin darker and flatter than the cel-shaded scene. The
        // base's cel table (forge race.py, <id>_materials.json) carries the authored base, shade and band count; the
        // conversion is the hero importer's (AcgCharacterImport.RemapToonMaterials), which lives in another assembly.
        static void UseToonMaterials(string id)
        {
            var shader = Shader.Find("Cosmimera/ToonOutlined") ?? throw new InvalidOperationException("Cosmimera/ToonOutlined shader not found");
            var table = (JArray)JObject.Parse(File.ReadAllText($"{BasesDir}/{id}_materials.json"))["materials"];
            foreach (var path in AssetDatabase.FindAssets("t:Material", new[] { $"{RacesDir}/{id}" }).Select(AssetDatabase.GUIDToAssetPath))
            {
                string file = Path.GetFileNameWithoutExtension(path);
                var row = table.OfType<JObject>().Where(r => file.EndsWith("_" + (string)r["name"], StringComparison.Ordinal))
                    .OrderByDescending(r => ((string)r["name"]).Length).FirstOrDefault();
                if (row == null)
                    throw new InvalidOperationException($"{id}: {file} has no row in {id}_materials.json");
                string name = (string)row["name"];
                if (name.StartsWith("eye_", StringComparison.Ordinal))
                    continue;
                if (!ColorUtility.TryParseHtmlString((string)row["base"], out var lit))
                    throw new InvalidOperationException($"{id}/{name}: bad colour {row["base"]}");
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                mat.shader = shader;
                mat.SetColor("_BaseColor", lit);
                // CosmiToon darkens the unlit side to albedo × _Shadow × 0.6.
                var tint = Color.white / 0.6f;
                if (row["shade"]?.Type == JTokenType.String && ColorUtility.TryParseHtmlString((string)row["shade"], out var shade))
                    tint = new Color(ShadeRatio(shade.r, lit.r), ShadeRatio(shade.g, lit.g), ShadeRatio(shade.b, lit.b), 1f);
                mat.SetColor("_Shadow", tint);
                mat.SetFloat("_Bands", Mathf.Max(2, (int?)row["bands"] ?? 2));
                bool bare = NoOutline.Any(k => name.StartsWith(k, StringComparison.Ordinal));
                mat.SetFloat("_OutlineWidth", bare ? 0f : name.StartsWith("skin_", StringComparison.Ordinal) ? 0.0012f : 0.0018f);
                mat.SetColor("_OutlineColor", new Color(0.16f, 0.11f, 0.12f, 1f));
                mat.SetFloat("_OutlineDepthBias", 0.006f);
                EditorUtility.SetDirty(mat);
            }
        }

        static float ShadeRatio(float shade, float lit) => Mathf.Clamp(shade / Mathf.Max(lit, 0.02f) / 0.6f, 0f, 1.7f);

        static RaceData BuildRace(string fbxPath, string id)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            var source = Object.Instantiate(prefab);
            source.hideFlags = HideFlags.HideAndDontSave;
            source.name = id;
            try
            {
                foreach (var t in source.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Root" && t != source.transform)
                        t.name = RigRoot;
                var plan = new ModelToRacePlan
                {
                    source = source, mode = ModelImportMode.NewRace, outputParent = RacesDir,
                    registerAssets = false, createAvatarPrefab = false,
                };
                plan.Scan();
                plan.name = id;
                // Our DNA replaces the wizard's generic per-bone and per-shape sliders (AddDna); the shapes still ride along.
                plan.boneDNA = false;
                plan.blendshapeDNA = false;
                foreach (var s in plan.shapes)
                    s.include = true;
                var race = ModelToRaceBuilder.Build(plan).race;
                UseEyeShader(id);
                UseToonMaterials(id);
                var skin = AssetDatabase.FindAssets("t:Material", new[] { $"{RacesDir}/{id}" }).Select(AssetDatabase.GUIDToAssetPath)
                    .Where(p => Path.GetFileName(p).Contains("_skin_")).ToList();
                if (skin.Count != 1)
                    throw new InvalidOperationException($"{id}: expected one skin material, found {skin.Count}");
                NpcFaceMarkMaps.Bake(id, fbxPath, AssetDatabase.LoadAssetAtPath<Material>(skin[0]));
                return race;
            }
            finally
            {
                Object.DestroyImmediate(source);
            }
        }

        // Returns the channels that got no effect: slot and shader channels, bone channels another channel carries, and
        // keys the bake lacks.
        static List<string> AddDna(RaceData race, string id, JObject row, JObject baked, string fbxPath)
        {
            var rig = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath));
            rig.hideFlags = HideFlags.HideAndDontSave;
            var bones = rig.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
            float heightM = (float)((JArray)row["body.height"])[0];
            var group = ScriptableObject.CreateInstance<DNAGroup>();
            group.name = id + "_DNA";
            group.DNAArea = "NPC";
            AssetDatabase.CreateAsset(group, $"{RacesDir}/{id}/{group.name}.asset");
            var inert = new List<string>();
            foreach (var c in NpcMeshes.UmaChannels)
            {
                var dna = ScriptableObject.CreateInstance<DNA>();
                dna.name = c.Name;
                dna.displayName = c.Name;
                float mean = (float)((JArray)row[c.Name])[0];
                dna.defaultValue = Mathf.Clamp01(c.Dna01(mean));
                dna.description = $"{c.Source}; 0..1 spans {c.Min}..{c.Max}; race mean {mean}";
                try
                {
                    dna.effects.AddRange(NpcUmaDna.BoneEffects(c, mean, heightM, bones));
                }
                catch (KeyNotFoundException e)
                {
                    throw new InvalidOperationException($"{id}: {c.Name} needs a bone the base lacks", e);
                }

                var k = (JObject)baked[c.Name];
                foreach (bool plus in new[] { true, false })
                {
                    var side = (JObject)k?[plus ? "plus" : "minus"];
                    var perToken = side?["per"];
                    if (perToken == null || perToken.Type == JTokenType.Null || (float)perToken <= 0f)
                        continue;
                    var effect = NpcUmaDna.KeyEffect(c, mean, (float)perToken, plus);
                    if (effect != null)
                        dna.effects.Add(effect);
                }
                if (dna.effects.Count == 0)
                    inert.Add(c.Name);
                AssetDatabase.AddObjectToAsset(dna, group);
                group.dnaList.Add(dna);
            }
            Object.DestroyImmediate(rig);
            EditorUtility.SetDirty(group);
            race.DNACollection.DNAGroups.Add(group);
            race.DNACollection.Reset();
            EditorUtility.SetDirty(race);
            // The wizard saved the base recipe before this DNA existed; re-save it so new avatars start at the race mean.
            var recipe = new UMAData.UMARecipe();
            recipe.SetRace(race);
            race.baseRaceRecipe.Load(recipe);
            if (recipe.slotDataList.Length == 0 || recipe.slotDataList.Any(x => x == null))
                throw new InvalidOperationException($"{id}: base recipe slots do not resolve; is {Root} in the UMA library's folders?");
            recipe.dnaInstanceCollection = race.DNACollection.GetDefaultDNA(race);
            ((UMATextRecipe)race.baseRaceRecipe).Save(recipe);
            EditorUtility.SetDirty(race.baseRaceRecipe);
            return inert;
        }
    }

    /// <summary>How an NPC DNA value maps to the baked keys of one race base (docs/design/npc-uma-looks.md#種族基底).</summary>
    public static class NpcUmaDna
    {
        static readonly string[] Sides = { "_l", "_r" };

        /// <summary>Bone effects of one bone channel on a race base; empty for every other channel.</summary>
        /// <remarks>
        /// REQ: docs/design/npc-uma-looks.md#骨骼通道. Every effect is zero at the race mean (the base already stands
        /// there) and follows the procedural rig's ratio for any other value: lengths and widths move child joints
        /// (translation, so the skin between joints stretches instead of shearing), thickness and size scale bones.
        /// Pre: bones maps the base's bone names to an instance of the base FBX at the origin; heightM is the race mean
        /// height. Post: each effect maps DNA 0..1 through its curve to the amount. Side effects: allocates.
        /// Throws KeyNotFoundException when a needed bone is missing.
        /// </remarks>
        internal static List<DNAEffect> BoneEffects(NpcMeshes.UmaChannel c, float mean, float heightM, IReadOnlyDictionary<string, Transform> bones)
        {
            var effects = new List<DNAEffect>();
            Func<float, float> ratio = v => v / mean - 1f;
            switch (c.Name)
            {
                // The rig's top bone sits on the ground, so scaling it keeps the feet there.
                case "body.height":
                    effects.Add(Scale(NpcUmaRaces.RigRoot, Vector3.one, c, ratio));
                    break;
                case "body.headRatio":
                    effects.Add(Scale(bones["head"].name, Vector3.one, c, ratio));
                    break;
                case "body.legShare":
                    foreach (var s in Sides)
                    {
                        effects.Add(Lengthen(bones["calf" + s], c, ratio));
                        effects.Add(Lengthen(bones["foot" + s], c, ratio));
                    }
                    break;
                case "body.armLength":
                    foreach (var s in Sides)
                    {
                        effects.Add(Lengthen(bones["lowerarm" + s], c, ratio));
                        effects.Add(Lengthen(bones["hand" + s], c, ratio));
                    }
                    break;
                case "body.hipWidth":
                    foreach (var s in Sides)
                    {
                        var thigh = bones["thigh" + s];
                        var outward = new Vector3(Mathf.Sign(thigh.position.x) * heightM, 0f, 0f);
                        effects.Add(Translate(thigh, thigh.parent.InverseTransformVector(outward), c, v => v - mean));
                    }
                    break;
                // Shoulder width rides on the chest: the rig sets the trunk to 0.92 of the shoulder span, so widening the
                // chest carries the clavicles out with it. The bones above take the inverse back, or the neck, head and
                // arms would widen too.
                case "body.trunkWidth":
                {
                    var chest = bones["spine_01"];
                    effects.Add(Scale(chest.name, Axis(chest, Vector3.right), c, ratio));
                    foreach (var child in Above(chest))
                        effects.Add(Scale(child.name, Axis(child, Vector3.right), c, v => mean / v - 1f));
                    break;
                }
                // Rig.Bulk is the build left after muscle and fat, which have keys of their own; limb radii scale with it.
                case "body.bulk":
                    foreach (var s in Sides)
                    {
                        foreach (var limb in new[] { bones["thigh" + s], bones["upperarm" + s] })
                        {
                            Vector3 along = Axis(limb, limb.GetChild(0).position - limb.position);
                            effects.Add(Scale(limb.name, Vector3.one - along, c, ratio));
                        }
                    }
                    break;
                case "spine.lean":
                {
                    var spine = bones["spine_01"];
                    effects.Add(new DNAEffect_BoneRotate
                    {
                        BoneName = spine.name, EffectName = c.Name, RotationAxis = Quaternion.Inverse(spine.rotation) * Vector3.right,
                        RotationAngle = Mathf.Rad2Deg, curve = Curve(c, v => v - mean), minMapping = 0f, maxMapping = 1f,
                    });
                    break;
                }
            }
            return effects;
        }

        // The bones resting on the top of the spine chain (neck, clavicles).
        static IEnumerable<Transform> Above(Transform spine)
        {
            var t = spine;
            while (t.Cast<Transform>().Any(x => x.name.StartsWith("spine", StringComparison.Ordinal)))
                t = t.Cast<Transform>().First(x => x.name.StartsWith("spine", StringComparison.Ordinal));
            return t.Cast<Transform>().Where(x => x != spine).ToList();
        }

        // The local axis of `bone` closest to a world direction.
        static Vector3 Axis(Transform bone, Vector3 world)
        {
            Vector3 l = bone.InverseTransformDirection(world);
            Vector3 a = new Vector3(Mathf.Abs(l.x), Mathf.Abs(l.y), Mathf.Abs(l.z));
            return a.x >= a.y && a.x >= a.z ? Vector3.right : a.y >= a.z ? Vector3.up : Vector3.forward;
        }

        static DNAEffect_BoneScale Scale(string bone, Vector3 axes, NpcMeshes.UmaChannel c, Func<float, float> amount) =>
            new DNAEffect_BoneScale { BoneName = bone, EffectName = c.Name, ScaleFactor = axes, curve = Curve(c, amount), minMapping = 0f, maxMapping = 1f };

        // Moves a joint along its own offset from the parent: offset × (1 + amount).
        static DNAEffect_BoneTranslate Lengthen(Transform joint, NpcMeshes.UmaChannel c, Func<float, float> amount) =>
            Translate(joint, joint.localPosition, c, amount);

        static DNAEffect_BoneTranslate Translate(Transform joint, Vector3 perUnit, NpcMeshes.UmaChannel c, Func<float, float> amount) =>
            new DNAEffect_BoneTranslate { BoneName = joint.name, EffectName = c.Name, Translation = perUnit, curve = Curve(c, amount), minMapping = 0f, maxMapping = 1f };

        // Samples amount(value) over the channel's DNA range; 16 linear segments keep 1/x within 0.2 % of exact.
        static AnimationCurve Curve(NpcMeshes.UmaChannel c, Func<float, float> amount)
        {
            const int N = 16;
            var keys = new Keyframe[N + 1];
            for (int i = 0; i <= N; i++)
            {
                float x = i / (float)N;
                keys[i] = new Keyframe(x, amount(c.Min + x * (c.Max - c.Min)));
            }
            for (int i = 0; i <= N; i++)
            {
                int a = Mathf.Max(0, i - 1), b = Mathf.Min(N, i + 1);
                float slope = (keys[b].value - keys[a].value) / (keys[b].time - keys[a].time);
                keys[i].inTangent = keys[i].outTangent = slope;
            }
            return new AnimationCurve(keys);
        }

        /// <summary>Effect driving key "&lt;channel&gt;+" (or "-") at weight (value − mean) / per on its side of the mean.</summary>
        /// <remarks>
        /// Why a curve: UMA maps a DNA value through one curve per effect, so a two-segment linear curve with its knee
        /// at the race mean gives zero on the far side and the exact linear weight on the near side.
        /// Pre: per &gt; 0. Post: null when the mean sits at that side's end of the range (the key can never show);
        /// otherwise the curve evaluates to the weight (0..1 = 0..100 %) for any DNA value.
        /// Side effects: allocates.
        /// </remarks>
        internal static DNAEffect_BlendShape KeyEffect(NpcMeshes.UmaChannel c, float mean, float per, bool plus)
        {
            float d0 = Mathf.Clamp01(c.Dna01(mean));
            var curve = new AnimationCurve();
            if (plus)
            {
                if (d0 >= 1f)
                    return null;
                float end = (c.Max - mean) / per;
                float slope = end / (1f - d0);
                if (d0 > 0f)
                {
                    curve.AddKey(new Keyframe(0f, 0f, 0f, 0f));
                    curve.AddKey(new Keyframe(d0, 0f, 0f, slope));
                }
                else
                {
                    curve.AddKey(new Keyframe(0f, 0f, slope, slope));
                }
                curve.AddKey(new Keyframe(1f, end, slope, slope));
            }
            else
            {
                if (d0 <= 0f)
                    return null;
                float start = (mean - c.Min) / per;
                float slope = -start / d0;
                curve.AddKey(new Keyframe(0f, start, slope, slope));
                if (d0 < 1f)
                {
                    curve.AddKey(new Keyframe(d0, 0f, slope, 0f));
                    curve.AddKey(new Keyframe(1f, 0f, 0f, 0f));
                }
                else
                {
                    curve.AddKey(new Keyframe(1f, 0f, slope, slope));
                }
            }
            return new DNAEffect_BlendShape
            {
                BlendShapeName = c.Name + (plus ? "+" : "-"),
                EffectName = c.Name + (plus ? "+" : "-"),
                curve = curve,
                minMapping = 0f,
                maxMapping = 1f,
            };
        }
    }
}
