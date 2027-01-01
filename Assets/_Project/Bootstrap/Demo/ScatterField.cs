using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// D0 scatter (P3-09, P3-25): draws the trees, rocks, mineral veins, spires and understory plants <see cref="ScatterPlanner"/> places around the player,
    /// as procedural meshes (<see cref="SceneryMeshes"/>) shaded by Cosmimera/ToonScenery.
    /// REQ: planet-world.md (7. 散佈); destructibles.md (placement lives in the rule layer, items block and can break).
    /// </summary>
    /// <remarks>
    /// Pre: Configure once. Post: the set of live objects depends only on (seed, planet type, player position), so a
    /// cell always yields the same item whenever it streams in; items never float (altitude comes from the same
    /// ground function the terrain mesh uses) and never stand in water or on steep slopes.
    /// Why streaming and not baking the whole planet: R=640 m is ~5 Mm² of surface; only the horizon (~47 m) is visible.
    /// The trunk, rock body, crystal shaft, shrub core or cane clump keeps its primitive collider (destructibles.md#碰撞:
    /// trees, shrubs and rocks block the character) on a "Block" child; the drawn "Model" child has none, and neither
    /// does grass, fern, reed or a flower patch (草不擋). Destroyed items (isDestroyed) are never drawn.
    /// REQ: Q-W15 — the landform decides the species; the planet type only recolours it (Theme).
    /// Side effects: creates/destroys GameObjects under this component; owns its materials and meshes.
    /// </remarks>
    [DefaultExecutionOrder(9)] // RunSession marks simulation frames before streaming.
    public sealed class ScatterField : MonoBehaviour
    {
        public readonly struct Palette
        {
            public readonly Color Color;  // crown, rock body, crystal, leaves or grass blades
            public readonly Color Accent; // trunk, shrub stems or canes
            public readonly Color Top;    // what settles on upward faces: sunlit leaves, moss, snow, ash; crystal tips; grass plumes
            public readonly float Glow;   // self-lit crystals
            public readonly float Sway;   // metres of lean per metre of height for parts that ride on a plant (Role.Bloom)
            public readonly float SurfaceKind; // 0 = organic/stone, 1 = crystal, 2 = metal

            public Palette(Color color, Color accent, Color top, float glow = 0f, float sway = 0f, float surfaceKind = 0f)
            {
                Sway = sway;
                Color = color;
                Accent = accent;
                Top = top;
                Glow = glow;
                SurfaceKind = surfaceKind;
            }
        }

        private enum Role
        {
            Bark = 0,
            Leaf = 1,
            Rock = 2,
            Crystal = 3,
            Cane = 4,
            Blade = 5,
            Plume = 6,

            /// <summary>Fleshy or woody surface that never sways: cactus, mushroom stalk, fallen log.</summary>
            Still = 7,

            /// <summary>Small bright parts that ride on a plant: blossoms, seed heads, mushroom caps.</summary>
            Bloom = 8,

            /// <summary>Metallic ores and alloys: resist soggy dirt darkening and reflect base-tinted highlights.</summary>
            Metal = 9,
        }

        /// <summary>Distance (m) from the focus within which every item is a full object with its collider.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const float RadiusM = 90f;

        // Rocks smaller than this are not worth a silhouette past RadiusM: under fog they are a few pixels.
        private const float FarMinRockM = 1.5f;
        private const float RefreshMoveM = 6f;
        private const float RefreshSeconds = 0.5f;
        private const int BuildCellsPerFrame = 24;
        private const double DrainBudgetMs = 1.5;
        private readonly System.Diagnostics.Stopwatch _drainWatch = new System.Diagnostics.Stopwatch();
        private bool _staleDestroyedThisFrame;
        internal int MeshBuildFrame { get; private set; } = -1;
#if COSMI_PERF
        internal readonly List<(int frame, SceneryArchetype shape, int variant, double ms)> MeshTimings = new(256);
#endif
        internal int DeferBuildFrame { get; set; } = -1;
        // Metres of lean per metre of height in a full gust: a 6 m tree's crown travels ~0.4 m.
        private const float TreeSway = 0.06f;
        // Thin stems travel further than a trunk: a 2 m tussock's plumes swing ~0.3 m.
        private const float CaneSway = 0.1f;
        private const float GrassSway = 0.16f;
        private static readonly ProfilerMarker DrainPendingMarker = new ProfilerMarker("ScatterField.DrainPending");
        private static readonly ProfilerMarker BuildCellMarker = new ProfilerMarker("ScatterField.BuildCell");
        private static readonly ProfilerMarker MeshForMarker = new ProfilerMarker("ScatterField.MeshFor");
        private static readonly ProfilerMarker LateUpdateMarker = new ProfilerMarker("ScatterField.LateUpdate");

        // REQ: planet-world.md#散佈 (Q-W15) — what a planet type contributes: colours only. Species, sizes and
        // substances come from the rule layer (ScatterBiomes).
        private readonly struct Theme
        {
            public readonly Color Leaf, LeafTop, Bark;
            public readonly Color Rock, RockTop;
            public readonly Color Crystal, CrystalTop;
            public readonly float CrystalGlow;
            public readonly Color Shrub, ShrubTop;
            public readonly Color Grass, Plume;
            public readonly Color Cane, CaneLeaf;
            public readonly Color Cap, Bloom;
            // Evergreen foliage (conifer needles, cactus flesh): the planet's leaf colour in every season.
            public readonly Color Needle, NeedleTop;
            // Winter: deciduous crowns are down (planet-world.md#季節 冬：落葉枯枝).
            public readonly bool Bare;

            public Theme(int leaf, int leafTop, int bark, int rock, int rockTop, int crystal, int crystalTop, float crystalGlow,
                int shrub, int shrubTop, int grass, int plume, int cane, int caneLeaf, int cap, int bloom)
            {
                Leaf = C(leaf);
                LeafTop = C(leafTop);
                Bark = C(bark);
                Rock = C(rock);
                RockTop = C(rockTop);
                Crystal = C(crystal);
                CrystalTop = C(crystalTop);
                CrystalGlow = crystalGlow;
                Shrub = C(shrub);
                ShrubTop = C(shrubTop);
                Grass = C(grass);
                Plume = C(plume);
                Cane = C(cane);
                CaneLeaf = C(caneLeaf);
                Cap = C(cap);
                Bloom = C(bloom);
                Needle = Leaf;
                NeedleTop = LeafTop;
                Bare = false;
            }

            private Theme(in Theme b, Color leaf, Color leafTop, Color needleTop, Color shrub, Color shrubTop, Color grass,
                Color plume, Color caneLeaf, Color rockTop, bool bare)
            {
                this = b;
                Leaf = leaf;
                LeafTop = leafTop;
                NeedleTop = needleTop;
                Shrub = shrub;
                ShrubTop = shrubTop;
                Grass = grass;
                Plume = plume;
                CaneLeaf = caneLeaf;
                RockTop = rockTop;
                Bare = bare;
            }

            // REQ: planet-world.md#季節 (Q-W16; 配色暫定). Summer is the look the themes were authored in. Every shift is
            // a blend toward a seasonal tone, so a planet keeps its own hue (twilight stays violet, only warmer in
            // autumn). `snow` is what settles on upward faces in winter: the planet type's own snow colour.
            public Theme In(Season season, Color snow)
            {
                switch (season)
                {
                    case Season.Spring:
                        return new Theme(this, Mix(Leaf, 0x8CCB52, 0.4f), Mix(LeafTop, 0xF48FB8, 0.8f), Mix(LeafTop, 0xA8D878, 0.3f),
                            Mix(Shrub, 0x86C24E, 0.4f), Mix(ShrubTop, 0xFFE9A0, 0.6f), Mix(Grass, 0x9CCB5A, 0.4f), Plume,
                            Mix(CaneLeaf, 0x9CCB5A, 0.3f), RockTop, false);
                    case Season.Autumn:
                        return new Theme(this, Mix(Leaf, 0xC2502A, 0.75f), Mix(LeafTop, 0xF2B030, 0.8f), NeedleTop,
                            Mix(Shrub, 0xB8642A, 0.65f), Mix(ShrubTop, 0xE8C040, 0.7f), Mix(Grass, 0xC8A858, 0.6f),
                            Mix(Plume, 0xF4E8C8, 0.5f), Mix(CaneLeaf, 0xC8B050, 0.35f), RockTop, false);
                    case Season.Winter:
                        return new Theme(this, Mix(Leaf, 0x7A705A, 0.6f), snow, snow, Mix(Shrub, 0x6A5A48, 0.7f), snow,
                            Mix(Grass, 0xB8A888, 0.7f), Mix(Plume, 0xEDE6D8, 0.6f), Mix(CaneLeaf, 0x9A9A6A, 0.4f), snow, true);
                    default:
                        return this;
                }
            }
        }

        private static readonly Dictionary<string, Theme> Themes = new Dictionary<string, Theme>
        {
            ["verdant_planet"] = new Theme(0x3F7F36, 0x9CBF4A, 0x6B4A2B, 0x6E6A62, 0x5E8A3A, 0x7FD8D0, 0xE8FFF8, 0.2f,
                0x4C8A3A, 0xA8C858, 0x7FA04A, 0xEFE6CF, 0x9DB45A, 0x6FA03C, 0xC8402A, 0xF06A9A),
            ["lava_planet"] = new Theme(0x5A4A3A, 0x8A6A4A, 0x2E2422, 0x2E2422, 0x5A4640, 0xFF8A1E, 0xFFE08A, 0.9f,
                0x5A4A3A, 0x8A6A4A, 0x8A7A4A, 0xF0D8B0, 0x6A5A3A, 0x7A6A40, 0xE0702A, 0xFF9A3A),
            ["ice_crystal_planet"] = new Theme(0x5F7F78, 0xE8F4F8, 0x4A4038, 0xDCEBF2, 0xFFFFFF, 0x9FD8F0, 0xF2FBFF, 0.2f,
                0x5F7F78, 0xE8F4F8, 0x9AB0A8, 0xF4FAFC, 0x7A9088, 0x8FA89C, 0x8FB8D8, 0xE8F0FF),
            ["storm_planet"] = new Theme(0x5E7050, 0x8A9A6A, 0x4A4038, 0x5C5A60, 0x7A8A5A, 0x8AA0FF, 0xE0E8FF, 0.4f,
                0x55684A, 0x8A9A6A, 0x8A9460, 0xE6E0D0, 0x8C9460, 0x66784A, 0x9A8A5A, 0xF0E080),
            ["mineral_planet"] = new Theme(0x8A8048, 0xC8B070, 0x6A4A34, 0x8C4E36, 0xC89868, 0xE0B060, 0xFFF0C0, 0.3f,
                0x8A8048, 0xC8B070, 0xB09A5A, 0xF4E4C0, 0xA08A50, 0x8A8048, 0xD0A040, 0xF0C060),
            ["twilight_planet"] = new Theme(0x8A6AC8, 0xD0A8F0, 0x3E3050, 0x5A5070, 0x8A78C0, 0xE070B0, 0xFFD0F0, 0.6f,
                0x7A5AB8, 0xC8A0E8, 0x9A7AC8, 0xFFE0F8, 0x8A78C0, 0x6A58B0, 0xC060E0, 0xFFB0F0),
            ["ocean_planet"] = new Theme(0x2E7A3A, 0x6ABF4A, 0x6B5A40, 0x5A6660, 0x6A9A6A, 0x6FE0D8, 0xE8FFF8, 0.3f,
                0x2E8A40, 0x8AC85A, 0x6AA848, 0xEFE6CF, 0x8AB05A, 0x4A9A3A, 0xE0503A, 0xE8403A),
            ["gale_planet"] = new Theme(0x7A8A3A, 0xC8B058, 0x5A3A28, 0x6A4A38, 0xB07A4A, 0xE0A050, 0xFFF0C0, 0.3f,
                0x8A7A3A, 0xC8A850, 0xC8A050, 0xF0E0B0, 0xA88A48, 0x8A7A3A, 0xD07030, 0xF0C030),
            ["radiant_planet"] = new Theme(0x5A9038, 0xC8C840, 0x6A4A30, 0x9A7A5A, 0xC8A870, 0xF8D070, 0xFFF8E0, 0.7f,
                0x5A9A3A, 0xE0C050, 0x8AB840, 0xFFF4E0, 0x9AB050, 0x6A9A3A, 0xF0A020, 0xF07A1A),
            ["metal_planet"] = new Theme(0x4A6A5A, 0x7A9A8A, 0x3A3A3C, 0x4A5054, 0x7A8A84, 0x9AB8D0, 0xE8F4FF, 0.6f,
                0x4A5A50, 0x7A8A80, 0x6A7468, 0xD0D8D8, 0x6A7A70, 0x5A6A60, 0x7A8A9A, 0xB0C8D8),
        };

        // How one species is drawn: which mesh family, and the material of each of its (one or two) sub-meshes.
        private readonly struct Look
        {
            public readonly SceneryArchetype Archetype;
            public readonly Role RoleA, RoleB;
            public readonly Palette A, B;
            public readonly Palette[] VariantsB; // per-item choice for sub-mesh 1 (gem and blossom colours); null = B
            public readonly Look[] Forms; // per-item choice of the whole look (see Form); null = this look
            public readonly bool Bare;    // V11: species-distinct winter bare skeleton (1 submesh wood)

            public Look(SceneryArchetype archetype, Role roleA, Palette a, Role roleB = Role.Leaf, Palette b = default,
                Palette[] variantsB = null, bool bare = false)
            {
                Archetype = archetype;
                RoleA = roleA;
                A = a;
                RoleB = roleB;
                B = b;
                VariantsB = variantsB;
                Forms = null;
                Bare = bare;
            }

            private Look(Look first, Look[] forms)
            {
                Archetype = first.Archetype;
                RoleA = first.RoleA;
                A = first.A;
                RoleB = first.RoleB;
                B = first.B;
                VariantsB = first.VariantsB;
                Forms = forms;
                Bare = first.Bare;
            }

            // A form listed twice is drawn twice as often.
            public static Look OneOf(params Look[] forms) => new Look(forms[0], forms);
        }

        // P1-18: presentation-only variety inside one rule-layer species (birch among broadleaves, tors among granite).
        // The cell hash picks the form, so every client draws the same one, and the collider, size and burn rules
        // stay the species' own.
        private static Look Form(Look look, uint hash) =>
            look.Forms == null ? look : look.Forms[(int)((hash >> 12) % (uint)look.Forms.Length)];

        private static Palette P(Color color, Color top, float glow = 0f, float sway = 0f, float surfaceKind = 0f) =>
            new Palette(color, color, top, glow, sway, surfaceKind);

        private static Color Mix(Color a, int rgb, float t) => Color.Lerp(a, C(rgb), t);

        // A named stone keeps most of its own colour on every planet: marble must still read as marble on a lava world.
        private static Look Stone(Theme theme, int rgb, SceneryArchetype archetype = SceneryArchetype.Boulder) =>
            new Look(archetype, Role.Rock, P(Mix(theme.Rock, rgb, PlanetLook.StoneOwnColour), theme.RockTop));

        // One stone colour, several of its weathering shapes.
        private static Look Stones(Theme theme, int rgb, params SceneryArchetype[] shapes)
        {
            var forms = new Look[shapes.Length];
            for (int i = 0; i < shapes.Length; i++) forms[i] = Stone(theme, rgb, shapes[i]);
            return Look.OneOf(forms);
        }

        private static Look Ore(Theme theme, int host, int ore, int oreTop, float glow, bool metallic = false) =>
            new Look(SceneryArchetype.Outcrop, Role.Rock, P(Mix(theme.Rock, host, 0.5f), theme.RockTop),
                metallic ? Role.Metal : Role.Crystal, P(C(ore), C(oreTop), glow, 0f, metallic ? 2f : 1f));

        private static Look BareTree(Theme theme, SceneryArchetype archetype, Color bark) =>
            new Look(archetype, Role.Bark, P(bark, theme.RockTop), bare: true);

        private static Look Tree(Theme theme, SceneryArchetype archetype, Color leaf, Color top)
        {
            Color rootAccent = theme.Bare
                ? theme.RockTop
                : Color.Lerp(Tone(theme.Bark, 0.72f), Tone(theme.Leaf, 0.78f), 0.50f);
            return new Look(archetype, Role.Bark, P(theme.Bark, rootAccent), Role.Leaf, P(leaf, top));
        }

        // Species ids are ScatterBiomes' catalog. An unknown id (a species added there but not here) fails loudly.
        private static Look LookFor(string speciesId, Theme theme, string planetTypeId)
        {
            switch (speciesId)
            {
                case "broadleaf":
                    if (theme.Bare)
                    {
                        // V11: Keep the exact same 6-slot cadence as summer so every dormant tree matches its summer species.
                        if (planetTypeId == "twilight_planet") return BareTree(theme, SceneryArchetype.Umbrella, theme.Bark);
                        Look bareBroad = BareTree(theme, SceneryArchetype.Broadleaf, theme.Bark);
                        Look bareBirch = BareTree(theme, SceneryArchetype.Birch, Mix(theme.Bark, 0xE8E4DA, 0.8f));
                        Look bareWillow = BareTree(theme, SceneryArchetype.Willow, theme.Bark);
                        return Look.OneOf(bareBroad, bareBroad, bareBroad, bareBirch, bareBirch, bareWillow);
                    }

                    // The twilight planet keeps its flat-topped silhouette: its trees are part of the planet's look.
                    if (planetTypeId == "twilight_planet") return Tree(theme, SceneryArchetype.Umbrella, theme.Leaf, theme.LeafTop);
                    Look broad = Tree(theme, SceneryArchetype.Broadleaf, theme.Leaf, theme.LeafTop);
                    Look birch = new Look(SceneryArchetype.Birch, Role.Bark, P(Mix(theme.Bark, 0xE8E4DA, 0.8f), theme.Bark),
                        Role.Leaf, P(Mix(theme.Leaf, 0x8FBF4A, 0.3f), Mix(theme.LeafTop, 0xD8E070, 0.3f)));
                    Look willow = Tree(theme, SceneryArchetype.Willow, Mix(theme.Leaf, 0x8AAA50, 0.35f), Mix(theme.LeafTop, 0xC8D890, 0.3f));
                    return Look.OneOf(broad, broad, broad, birch, birch, willow);
                case "conifer":
                {
                    Color needle = Mix(theme.Needle, 0x1F4A3A, 0.45f);
                    Color needleTop = theme.Bare ? theme.NeedleTop : Mix(theme.NeedleTop, 0x6FA07A, 0.4f);
                    Look pine = new Look(SceneryArchetype.Pine, Role.Bark, P(Mix(theme.Bark, 0x7A4A30, 0.35f), theme.Bark),
                        Role.Leaf, P(Mix(needle, 0x3A5A3A, 0.2f), needleTop));
                    Look spruce = Tree(theme, SceneryArchetype.Conifer, needle, needleTop);
                    return Look.OneOf(spruce, spruce, pine);
                }
                case "umbrella":
                {
                    Look umbrella = Tree(theme, SceneryArchetype.Umbrella, Mix(theme.Leaf, 0x7A9A3A, 0.35f), theme.LeafTop);
                    Look palm = new Look(SceneryArchetype.Palm, Role.Bark, P(Mix(theme.Bark, 0x8A7A60, 0.4f), theme.Bark),
                        Role.Leaf, P(Mix(theme.Leaf, 0x5A9A3A, 0.3f), Mix(theme.LeafTop, 0xC8C070, 0.3f)));
                    return Look.OneOf(umbrella, umbrella, palm);
                }
                case "swamp_tree":
                    return new Look(SceneryArchetype.SwampTree, Role.Bark, P(Tone(theme.Bark, 0.8f), theme.Bark),
                        Role.Leaf, P(Mix(theme.Leaf, 0x4A6A3A, 0.4f), Mix(theme.LeafTop, 0x9AB070, 0.4f)));
                case "snag":
                    if (planetTypeId == "lava_planet")
                        return new Look(SceneryArchetype.Snag, Role.Bark, P(C(0x211D24), C(0x6D5953)));
                    return new Look(SceneryArchetype.Snag, Role.Bark, P(Mix(theme.Bark, 0x9A9488, 0.5f), theme.Bark));
                case "log":
                    return new Look(SceneryArchetype.Log, Role.Still, P(Tone(theme.Bark, 0.9f), theme.RockTop));
                case "cactus":
                    return new Look(SceneryArchetype.Cactus, Role.Still, P(Mix(theme.Needle, 0x4F8A4A, 0.5f), Mix(theme.NeedleTop, 0xA8C878, 0.5f)),
                        Role.Bloom, P(theme.Bloom, C(0xFFE070)));
                case "giant_mushroom":
                    return new Look(SceneryArchetype.Mushroom, Role.Still, P(Mix(theme.Bark, 0xE8DCC0, 0.85f), C(0xE8DCC0)),
                        Role.Bloom, P(theme.Cap, C(0xF8F0E0), math.min(0.065f, theme.CrystalGlow * 0.2f)));
                case "granite":
                    return Stones(theme, PlanetLook.StoneRgb("granite"), SceneryArchetype.Boulder, SceneryArchetype.Boulder,
                        SceneryArchetype.Tor);
                case "granite_tor":
                    return Stone(theme, PlanetLook.StoneRgb("granite"), SceneryArchetype.Tor);
                case "limestone":
                    return Stones(theme, PlanetLook.StoneRgb("limestone"), SceneryArchetype.Fluted, SceneryArchetype.Fluted,
                        SceneryArchetype.Boulder);
                case "marble":
                    return Stone(theme, 0xF0EEE8);
                case "slate":
                    return Stones(theme, PlanetLook.StoneRgb("slate"), SceneryArchetype.Slabs, SceneryArchetype.Slabs,
                        SceneryArchetype.Boulder);
                case "sandstone":
                    return Stones(theme, 0xC8926A, SceneryArchetype.Ledge, SceneryArchetype.Ledge, SceneryArchetype.Boulder);
                case "basalt":
                    return Stone(theme, PlanetLook.StoneRgb("basalt"));
                case "reef_rock":
                    return new Look(SceneryArchetype.Boulder, Role.Rock, P(Mix(theme.Rock, 0x6A6258, 0.65f), C(0x5A8A70)));
                case "moraine":
                    return Stones(theme, 0x8A8C90, SceneryArchetype.Cobbles, SceneryArchetype.Cobbles, SceneryArchetype.Boulder);
                case "basalt_column":
                    return Stone(theme, 0x34343A, SceneryArchetype.Columns);
                case "stone_spire":
                    return Stone(theme, 0xCFC8B0, SceneryArchetype.Spire);
                case "ice_spire":
                    return new Look(SceneryArchetype.Spire, Role.Crystal, P(C(0x9FD8F0), C(0xF2FBFF), 0.15f));
                case "crystal":
                    return new Look(SceneryArchetype.CrystalCluster, Role.Crystal, P(theme.Crystal, theme.CrystalTop, theme.CrystalGlow));
                case "ore_gold":
                    return Ore(theme, 0xB8A890, 0xFFC830, 0xFFF2A0, 0.15f, metallic: true);
                case "ore_silver":
                    return Ore(theme, 0x70747C, 0xDCE4EC, 0xFFFFFF, 0.1f, metallic: true);
                case "ore_copper":
                    // Top = verdigris on the weathered faces.
                    return Ore(theme, 0x8A6A5A, 0xC8703A, 0x4FB09A, 0f, metallic: true);
                case "ore_iron":
                    return Ore(theme, 0x6A4A44, 0x8A3A2A, 0xC86A3A, 0f, metallic: true);
                case "coal_seam":
                    return Ore(theme, 0x4A4640, 0x1C1C20, 0x3A3A44, 0f);
                case "oil_shale":
                    return Ore(theme, 0x5A4A38, 0x141008, 0x5A4A20, 0f);
                case "gem_geode":
                    return new Look(SceneryArchetype.Outcrop, Role.Rock, P(Mix(theme.Rock, 0x5A5560, 0.5f), theme.RockTop),
                        Role.Crystal, default, new[]
                        {
                            // REQ: planet-world.md#礦物 (Q-W64) — one gem per element, indexed by Element.
                            P(C(0xFFB030), C(0xFFF0B0), 0.5f), // metal: topaz
                            P(C(0x30C070), C(0xB0FFD0), 0.5f), // wood: emerald
                            P(C(0x3060E0), C(0xB0D0FF), 0.5f), // water: sapphire
                            P(C(0xE0304A), C(0xFFB0C0), 0.5f), // fire: ruby
                            P(C(0xB07830), C(0xF0C880), 0.5f), // earth: tiger's eye
                            P(C(0x60D0E0), C(0xD0F8FF), 0.5f), // ice: aquamarine
                            P(C(0x30B0A8), C(0xB0F0E8), 0.5f), // wind: turquoise
                            P(C(0xA050E0), C(0xE8C0FF), 0.5f), // thunder: amethyst
                            P(C(0xE8F0FF), C(0xFFFFFF), 0.5f), // light: diamond
                            P(C(0x2A2030), C(0x6A5A80), 0.2f), // shadow: obsidian
                        });
                case "shrub":
                    return new Look(SceneryArchetype.Shrub, Role.Bark, P(theme.Bark, theme.Bark), Role.Leaf, P(theme.Shrub, theme.ShrubTop));
                case "dwarf_shrub":
                    return new Look(SceneryArchetype.Shrub, Role.Bark, P(theme.Bark, theme.Bark),
                        Role.Leaf, P(Mix(theme.Shrub, 0x6A5A4A, 0.25f), Mix(theme.ShrubTop, 0xC87AA0, 0.3f)));
                case "bamboo":
                    return new Look(SceneryArchetype.CaneClump, Role.Cane, P(theme.Cane, theme.Cane),
                        Role.Leaf, P(theme.CaneLeaf, Color.Lerp(theme.CaneLeaf, theme.Cane, 0.5f)));
                case "tall_grass":
                    return new Look(SceneryArchetype.PlumeGrass, Role.Blade, P(theme.Grass, theme.Plume), Role.Plume, P(theme.Plume, theme.Plume));
                case "fern":
                    return new Look(SceneryArchetype.Fern, Role.Blade, P(Color.Lerp(theme.Shrub, theme.Leaf, 0.5f), theme.LeafTop));
                case "reed":
                    return new Look(SceneryArchetype.Reed, Role.Blade, P(Mix(theme.Grass, 0x6A9A5A, 0.3f), theme.Plume),
                        Role.Bloom, P(C(0x6A4A2A), C(0x9A7A4A), 0f, GrassSway));
                case "flowers":
                    return new Look(SceneryArchetype.FlowerPatch, Role.Blade, P(theme.Shrub, theme.ShrubTop), Role.Bloom, default, new[]
                    {
                        P(theme.Bloom, C(0xFFE070), 0f, GrassSway),
                        P(C(0xF8F4E8), C(0xFFD040), 0f, GrassSway),
                        P(C(0xF0C830), C(0xC87020), 0f, GrassSway),
                        P(Color.Lerp(theme.Bloom, C(0x7060E0), 0.6f), C(0xFFF0A0), 0f, GrassSway),
                    });
                // REQ: planet-world.md#散佈 緯度×海拔 (v7) — climate trees and cold / dry understory.
                case "baobab":
                    return new Look(SceneryArchetype.Baobab, Role.Bark, P(Mix(theme.Bark, 0xA89078, 0.55f), theme.Bark),
                        Role.Leaf, P(Mix(theme.Leaf, 0x6A9A3A, 0.35f), Mix(theme.LeafTop, 0xC8C870, 0.3f)));
                case "tree_fern":
                    return new Look(SceneryArchetype.TreeFern, Role.Bark, P(Mix(theme.Bark, 0x3A2A20, 0.4f), theme.Bark),
                        Role.Leaf, P(Mix(theme.Leaf, 0x3F8A3A, 0.35f), Mix(theme.LeafTop, 0xA8D870, 0.35f)));
                case "krummholz":
                {
                    Color needle = Mix(theme.Needle, 0x2A4A38, 0.5f);
                    return new Look(SceneryArchetype.Krummholz, Role.Bark, P(Mix(theme.Bark, 0x6A5A50, 0.4f), theme.RockTop),
                        Role.Leaf, P(needle, theme.Bare ? theme.NeedleTop : Mix(theme.NeedleTop, 0x7A9A70, 0.4f)));
                }
                case "cypress":
                    return new Look(SceneryArchetype.Cypress, Role.Bark, P(theme.Bark, theme.Bark),
                        Role.Leaf, P(Mix(theme.Needle, 0x284A30, 0.55f), Mix(theme.NeedleTop, 0x5A8A50, 0.45f)));
                case "mangrove":
                    return new Look(SceneryArchetype.Mangrove, Role.Bark, P(Mix(theme.Bark, 0x5A4A3A, 0.4f), theme.Bark),
                        Role.Leaf, P(Mix(theme.Leaf, 0x2F6A3A, 0.4f), Mix(theme.LeafTop, 0x8AB060, 0.35f)));
                case "succulent":
                    return new Look(SceneryArchetype.Succulent, Role.Still,
                        P(Mix(theme.Needle, 0x6A9A8A, 0.5f), Mix(theme.NeedleTop, 0xC8B070, 0.4f)),
                        Role.Bloom, P(C(0xF0A020), C(0xFFE070), 0f, GrassSway));
                case "cushion_moss":
                    return new Look(SceneryArchetype.Cushion, Role.Still, P(Mix(theme.Shrub, 0x5A8A3A, 0.4f), theme.ShrubTop),
                        Role.Bloom, default, new[]
                        {
                            P(C(0xF4F0F8), C(0xFFFFFF)),
                            P(C(0xE070B0), C(0xFFB0D8)),
                            P(C(0xF0D040), C(0xFFF0A0)),
                        });
                case "cotton_grass":
                    return new Look(SceneryArchetype.PlumeGrass, Role.Blade, P(Mix(theme.Grass, 0x8A9A5A, 0.35f), C(0xF8F8F2)),
                        Role.Plume, P(C(0xFAFAF4), C(0xFFFFFF)));
                case "heather":
                    return new Look(SceneryArchetype.FlowerPatch, Role.Blade, P(Mix(theme.Shrub, 0x5A5A3A, 0.4f), theme.ShrubTop),
                        Role.Bloom, default, new[]
                        {
                            P(C(0xB060C0), C(0xE0A0E8), 0f, GrassSway),
                            P(C(0xD080B0), C(0xF8C8E0), 0f, GrassSway),
                        });
                default:
                    throw new ArgumentOutOfRangeException(nameof(speciesId), speciesId, "scatter species has no look");
            }
        }

        private PlanetConfig _config;
        private ScatterPlanner _planner;
        private ForestFloor _floor;
        private Look[] _looks;
        private int _cellsPerFace;
        private Func<long, bool> _isDestroyed;
        private Func<long, Element> _gemElementOf;
        private int _geodeKind = -1;
        private Func<float3> _focus;
        private Shader _shader;
        private Shader _sceneryShader;
        private readonly ModularScenery _modular = new();
        private IAssetMeshProvider _assetOverrides;
        private string _regionHint = AssetOverrideTable.AnyHint;
        private readonly Dictionary<long, List<GameObject>> _live = new Dictionary<long, List<GameObject>>();
        private static readonly List<GameObject> EmptyCell = new List<GameObject>(0);
        private readonly HashSet<long> _wanted = new HashSet<long>();
        private readonly HashSet<long> _warmScratch = new HashSet<long>();
        private readonly HashSet<int> _seenArchetypeKeys = new HashSet<int>();
        private readonly List<long> _stale = new List<long>();
        private readonly Queue<long> _pending = new Queue<long>();
        private readonly Queue<long> _warmCanopy = new Queue<long>();
        private readonly Queue<(SceneryArchetype archetype, int variant, bool bare)> _warmVariants =
            new Queue<(SceneryArchetype, int, bool)>();
        // Items handed to ObjectPhysics (woken rigidbodies) or explicitly removed: never rebuilt as ghosts.
        private readonly HashSet<long> _detached = new HashSet<long>();
        private readonly HashSet<long> _removed = new HashSet<long>();
        private readonly Dictionary<(Color, Color, Role, StoneFinish), Material> _materials = new();
        private readonly Dictionary<int, Mesh> _meshes = new Dictionary<int, Mesh>();
        private SceneryMeshBank _bank;
        private static readonly int SeasonId = Shader.PropertyToID("_CosmiSeason");
        private static readonly int VerdantId = Shader.PropertyToID("_CosmiVerdant");
        private bool _ownsSeasonGlobal;
        private bool _springLeaves;
        private bool _linearColors;
        private float3 _lastFocus;
        private float _nextRefresh;
        private bool _configured;
        private bool _initialized;

        /// <summary>Number of live scattered objects (roots), for tests and diagnostics.</summary>
        /// <remarks>Pre: none. Post: ≥ 0. Side effects: none.</remarks>
        public int LiveCount
        {
            get
            {
                int n = 0;
                foreach (List<GameObject> l in _live.Values)
                {
                    n += l.Count;
                }

                return n;
            }
        }

        /// <summary>Starts scattering around <paramref name="focus"/>.</summary>
        /// <remarks>
        /// Pre: groundAltitude, focus and shader non-null; isSea may be null (no sea mask on pure-noise planets);
        ///      isClear may be null (no roads or buildings to avoid) and must be deterministic; sceneryShader as in the
        ///      other overload.
        /// Post: Update streams cells in and out; no item stands where isClear is false. Side effects: none until Update.
        /// </remarks>
        public void Configure(in PlanetConfig config, ulong seed, string planetTypeId, Func<float3, float> groundAltitude,
            Func<float3, bool> isSea, Func<float3> focus, Shader shader, Func<float3, bool> isClear = null,
            Shader sceneryShader = null, Season season = Season.Summer)
        {
            Contract.Requires(groundAltitude != null && focus != null && shader != null,
                "groundAltitude, focus and shader are required");
            Configure(config, new ScatterPlanner(config, seed, planetTypeId, groundAltitude, isSea, isClear), planetTypeId,
                focus, shader, null, sceneryShader, season);
        }

        /// <summary>Starts drawing <paramref name="planner"/>'s items around <paramref name="focus"/>.</summary>
        /// <remarks>
        /// Pre: config is the planner's planet; planner, focus and shader non-null; planetTypeId is the one the planner was
        ///      built with; isDestroyed may be null (nothing destroyed) and, once true for a key, stays true;
        ///      sceneryShader is Cosmimera/ToonScenery, or null to draw the same meshes with shader (flat colour, no
        ///      wind: the optional-layer convention of SceneryShaders); season defined (Summer = the authored look).
        /// Post: Update streams cells in and out; destroyed items are never drawn; foliage, grass and what settles on
        ///       upward faces are coloured for season, and in winter broadleaf trees are drawn bare (appearance only:
        ///       colliders and rule-layer items are the same in every season).
        ///       A gem geode takes the colour of gemElementOf(its key) when gemElementOf is given (Q-W64), else a
        ///       per-key pick.
        /// Side effects: none until Update.
        /// </remarks>
        public void Configure(in PlanetConfig config, ScatterPlanner planner, string planetTypeId, Func<float3> focus,
            Shader shader, Func<long, bool> isDestroyed, Shader sceneryShader = null, Season season = Season.Summer,
            Func<long, Element> gemElementOf = null, IAssetMeshProvider assetOverrides = null)
        {
            Contract.Requires(planner != null && focus != null && shader != null, "planner, focus and shader are required");
            Contract.Requires(season >= Season.Spring && season <= Season.Winter, "season must be defined");
            _config = config;
            foreach (var root in gameObject.scene.GetRootGameObjects())
                if (root.TryGetComponent(out _bank)) break;
            _planner = planner;
            _floor?.Release();
            _floor = new ForestFloor(season);
            _removed.Clear();
            _assetOverrides = assetOverrides;
            _regionHint = ArchitectureMeshes.PlanetStyleFor(planetTypeId, 0).Tradition.ToString();
            Theme theme = planetTypeId != null && Themes.TryGetValue(planetTypeId, out Theme t) ? t : Themes["verdant_planet"];
            // V25: Seasonless worlds (lava, ice crystal, metal) preserve their authored palette regardless of season argument.
            bool hasSeasons = Seasons.ForPlanet(0, planetTypeId).HasValue;
            Shader.SetGlobalFloat(VerdantId, planetTypeId == "verdant_planet" ? 1f : 0f);
            _springLeaves = hasSeasons && season == Season.Spring;
            _linearColors = QualitySettings.activeColorSpace == ColorSpace.Linear;
            if (hasSeasons)
            {
                theme = theme.In(season, PlanetLook.SnowColor(planetTypeId));
                Shader.SetGlobalVector(SeasonId, new Vector4(
                    season == Season.Spring ? 1f : 0f,
                    season == Season.Summer ? 1f : 0f,
                    season == Season.Autumn ? 1f : 0f,
                    season == Season.Winter ? 1f : 0f));
                _ownsSeasonGlobal = true;
            }
            else
            {
                Shader.SetGlobalVector(SeasonId, Vector4.zero);
                _ownsSeasonGlobal = false;
            }
            _looks = new Look[planner.Kinds.Count];
            _geodeKind = -1;
            for (int k = 0; k < _looks.Length; k++)
            {
                _looks[k] = LookFor(planner.Kinds[k].Id, theme, planetTypeId);
                if (planner.Kinds[k].Id == MineralGems.GeodeKind) _geodeKind = k;
            }

            _gemElementOf = gemElementOf;

            _cellsPerFace = planner.CellsPerFace;
            _isDestroyed = isDestroyed;
            _focus = focus;
            _shader = shader;
            _sceneryShader = sceneryShader;
            _configured = true;
            _initialized = false;
            _pending.Clear();
            _warmCanopy.Clear();
            _seenArchetypeKeys.Clear();
            _warmVariants.Clear();
            _lastFocus = new float3(float.NaN);
            _nextRefresh = 0f;
        }

        /// <summary>Removes the drawn item of cell <paramref name="key"/> (it was destroyed); it never streams back.</summary>
        /// <remarks>
        /// Pre: Configure called with an isDestroyed that now returns true for key.
        /// Post: no GameObject for key. Side effects: destroys GameObjects.
        /// </remarks>
        public void Remove(long key)
        {
            _removed.Add(key);
            _floor?.Remove(key);
            ItemGone?.Invoke(key);
            if (!_live.TryGetValue(key, out List<GameObject> objects) || objects.Count == 0)
            {
                return;
            }

            foreach (GameObject go in objects)
            {
                Destroy(go);
            }

            objects.Clear();
        }

        /// <summary>Hands the drawn item of cell <paramref name="key"/> to the caller; the cell never draws it again.</summary>
        /// <remarks>
        /// REQ: ADR-0009 §3 — a woken object becomes a rigidbody that may roll out of its cell, so streaming must neither
        /// destroy it with the cell nor rebuild a second copy at home. Pre: Configure called.
        /// Post: returns the item's root (null when the cell is not drawn or holds nothing); key is never built again;
        ///       the caller owns the root. Side effects: stops tracking it.
        /// </remarks>
        public GameObject Detach(long key)
        {
            _detached.Add(key);
            _floor?.Remove(key);
            ItemGone?.Invoke(key);
            if (!_live.TryGetValue(key, out List<GameObject> objects) || objects.Count == 0)
            {
                return null;
            }

            GameObject root = objects[0];
            objects.Clear();
            return root;
        }

        /// <summary>Raised with a cell key when its item stops being drawn at home (destroyed or handed to physics).</summary>
        /// <remarks>Pre: none. Post: raised once per <see cref="Remove"/> / <see cref="Detach"/> call. Side effects: none.</remarks>
        internal event Action<long> ItemGone;
        internal event Action<long, bool> NearVisibilityChanged;
        internal bool HasNearModel(long key) => _live.TryGetValue(key, out var objects) && objects.Count != 0;

        /// <summary>The far-layer silhouette of canopy cell <paramref name="key"/>'s item (P1-15), if it has one.</summary>
        /// <remarks>
        /// Pre: Configure called; key is a canopy cell key of the planner.
        /// Post: false when the cell is empty, its item was destroyed or detached, or the item is too small to show in
        ///       the distance; otherwise shape is not None and the colours are the ones the near object is drawn with
        ///       (body = crown / rock / cap, accent = trunk or stalk, top = what settles on upward faces).
        /// Side effects: caches the cell in the planner.
        /// </remarks>
        internal float CanopyDensityAt(float3 worldPos) => _floor != null ? _floor.SampleCanopyAt(worldPos) : 0f;

        internal bool TryGetFarItem(long key, out ScatterItem item, out FarShape shape, out Color body, out Color accent,
            out Color top)
        {
            shape = FarShape.None;
            body = accent = top = default;
            if (_detached.Contains(key) || _removed.Contains(key) || !_planner.TryGetItem(key, out item) ||
                (_isDestroyed != null && _isDestroyed(key)))
            {
                item = default;
                return false;
            }

            uint hash = Hash(item.CellKey);
            Look look = Form(_looks[item.KindIndex], hash);
            if (look.Bare)
            {
                shape = look.Archetype switch
                {
                    SceneryArchetype.Birch => FarShape.BareBirch,
                    SceneryArchetype.Willow => FarShape.BareWillow,
                    SceneryArchetype.Broadleaf or SceneryArchetype.Umbrella => FarShape.BareBroadleaf,
                    _ => FarShape.Snag,
                };
                body = look.A.Color;
                top = look.A.Top;
                accent = look.A.Color;
                return true;
            }

            shape = look.Archetype switch
            {
                SceneryArchetype.Broadleaf => FarShape.Broadleaf,
                SceneryArchetype.Willow => FarShape.Willow,
                SceneryArchetype.Birch => FarShape.Birch,
                SceneryArchetype.SwampTree or SceneryArchetype.Mangrove => FarShape.Broadleaf,
                SceneryArchetype.Conifer => FarShape.Conifer,
                SceneryArchetype.Cypress => FarShape.Cypress,
                SceneryArchetype.Palm or SceneryArchetype.TreeFern => FarShape.Palm,
                SceneryArchetype.Umbrella or SceneryArchetype.Pine or SceneryArchetype.Baobab => FarShape.Umbrella,
                SceneryArchetype.Snag => FarShape.Snag,
                SceneryArchetype.Mushroom => FarShape.Mushroom,
                SceneryArchetype.Cactus => FarShape.Column,
                SceneryArchetype.Columns => FarShape.Column,
                SceneryArchetype.Spire => FarShape.Spire,
                SceneryArchetype.CrystalCluster => FarShape.Crystal,
                SceneryArchetype.Boulder or SceneryArchetype.Tor or SceneryArchetype.Slabs or SceneryArchetype.Ledge or
                    SceneryArchetype.Cobbles or SceneryArchetype.Fluted => item.SizeM >= FarMinRockM ? FarShape.Boulder : FarShape.None,
                _ => FarShape.None,
            };
            if (shape == FarShape.None)
            {
                return false;
            }

            // Two-part looks (trunk + crown, stalk + cap) carry the body in part B, exactly as Build picks it.
            bool twoPart = shape is FarShape.Broadleaf or FarShape.Conifer or FarShape.Umbrella or FarShape.Mushroom
                or FarShape.Cypress or FarShape.Birch or FarShape.Palm or FarShape.Willow;
            if (twoPart)
            {
                Palette second = look.VariantsB != null ? look.VariantsB[(int)((hash >> 4) % (uint)look.VariantsB.Length)] : look.B;
                if (item.Shape == ScatterShape.Tree && look.RoleB == Role.Leaf) second = Ailing(second, item.Health);
                body = second.Color;
                top = second.Top;
                if (look.RoleB == Role.Leaf)
                    FarLeafColors(ref body, ref top, _springLeaves, _linearColors);
                accent = item.Shape == ScatterShape.Tree && look.RoleA == Role.Bark && item.Health > 0
                    ? AgedBark(look.A, item.Age).Color : look.A.Color;
            }
            else
            {
                body = look.A.Color;
                top = look.A.Top;
                accent = look.A.Color;
            }

            return true;
        }

        // Material Color properties decode sRGB on upload, but the distant mesh carries raw vertex colors.
        internal static void FarLeafColors(ref Color body, ref Color top, bool spring, bool linear)
        {
            if (linear)
            {
                body = body.linear;
                top = top.linear;
            }

            // Average the sparse bloom patches in CosmiLeafPaint below leaf resolution.
            if (spring)
            {
                Color shoots = body * new Color(1.34f, 1.27f, 0.78f);
                top = Color.Lerp(shoots, top, 0.18f);
            }
        }

        /// <summary>Spawns the item of one cell, or none.</summary>
        /// <remarks>
        /// Pre: Configure called; key encodes (face, j, i). Post: ≤ 1 item rooted at the ground of that cell.
        /// Side effects: creates GameObjects.
        /// </remarks>
        private void BuildCell(long key)
        {
            using var _ = BuildCellMarker.Auto();
            if (_detached.Contains(key) || _removed.Contains(key) || !_planner.TryGetItem(key, out ScatterItem item) ||
                (_isDestroyed != null && _isDestroyed(key)))
            {
                // Share an immutable empty list so empty cells avoid heap allocations while preserving _live's test contract.
                _live[key] = EmptyCell;
                return;
            }

            var objects = new List<GameObject>(1);
            _live[key] = objects;

            float3 world = _config.ToWorld(item.Direction, item.AltitudeM - 0.1f); // sink slightly so slopes never expose the base
            PlanetFrame frame = PlanetFrame.FromUp(item.Direction);
            var root = new GameObject("Scatter_" + item.Shape);
            root.transform.SetParent(transform, false);
            root.transform.position = new Vector3(world.x, world.y, world.z);
            // Local Y is already the planet's up here (LookRotation above), so Vector3.up is only the local yaw axis.
            root.transform.rotation = Quaternion.LookRotation((Vector3)frame.North, (Vector3)frame.Up) *
                                      Quaternion.AngleAxis(item.YawDeg, Vector3.up);
            Build(root.transform, item, _looks[item.KindIndex]);
            Look form = Form(_looks[item.KindIndex], Hash(item.CellKey));
            bool bare = form.Bare || form.Archetype == SceneryArchetype.Snag;
            _floor.Add(key, world, item.Shape, item.SizeM, bare);
            objects.Add(root);
            NearVisibilityChanged?.Invoke(key, true);
        }

        /// <summary>Maximum horizontal footprint radius (m) allowed for an imported GLB override matching <paramref name="shape"/>.</summary>
        /// <remarks>Pre: size &gt; 0. Post: finite positive bound proportional to procedural silhouettes. Side effects: none.</remarks>
        internal static float MaxOverrideRadiusM(ScatterShape shape, float size) => shape switch
        {
            ScatterShape.Tree => size * 0.62f,
            ScatterShape.Rock or ScatterShape.OreVein => size * 0.60f,
            ScatterShape.Shrub or ScatterShape.Bamboo => size * 0.65f,
            ScatterShape.Spire or ScatterShape.Crystal => size * 0.45f,
            _ => size * 0.70f,
        };

        private void Build(Transform parent, in ScatterItem item, Look look)
        {
            float size = item.SizeM;
            // Presentation-only variety from the cell key: which mesh, and a little girth. The rule layer's size, yaw
            // and collider are untouched, so the same item blocks the same way whatever it looks like.
            uint hash = Hash(item.CellKey);
            look = Form(look, hash);
            // Colliders keep the primitive shapes ScatterItem.BlockRadiusM / VolumeL were derived from.
            switch (item.Shape)
            {
                case ScatterShape.Tree:
                    Capsule(parent, size * 0.25f, size * 0.06f, size * 0.5f, 1);
                    break;
                case ScatterShape.Rock:
                    Sphere(parent, size * 0.25f, size * 0.5f);
                    break;
                case ScatterShape.Shrub:
                    Sphere(parent, size * 0.3f, size * 0.3f);
                    break;
                case ScatterShape.Bamboo:
                    Capsule(parent, size * 0.45f, size * 0.18f, size * 0.9f, 1);
                    break;
                case ScatterShape.Log:
                    // Lying along local X, like the mesh.
                    Capsule(parent, size * 0.08f, size * 0.1f, size * 0.8f, 0);
                    break;
                case ScatterShape.Cactus:
                    Capsule(parent, size * 0.5f, size * 0.12f, size, 1);
                    break;
                case ScatterShape.Mushroom:
                    Capsule(parent, size * 0.35f, size * 0.08f, size * 0.7f, 1);
                    break;
                case ScatterShape.Spire:
                    Capsule(parent, size * 0.5f, size * 0.2f, size, 1);
                    break;
                case ScatterShape.OreVein:
                    Sphere(parent, size * 0.2f, size * 0.4f);
                    break;
                case ScatterShape.Crystal:
                {
                    BoxCollider shaft = Block<BoxCollider>(parent, new Vector3(0f, size * 0.5f, 0f), Quaternion.Euler(0f, 45f, 8f));
                    shaft.size = new Vector3(size * 0.28f, size, size * 0.28f);
                    break;
                }

                // REQ: destructibles.md#碰撞 — grass, ferns, reeds and flowers never block (ScatterItem.Blocks).
            }

            // Compute species/biome/age/health palettes before override branches so modular & legacy GLBs harmonize.
            Palette firstPalette = item.Shape == ScatterShape.Tree && look.RoleA == Role.Bark && item.Health > 0
                ? AgedBark(look.A, item.Age)
                : look.A;
            Palette secondPalette = look.VariantsB == null ? look.B
                : item.KindIndex == _geodeKind && _gemElementOf != null ? look.VariantsB[(int)_gemElementOf(item.CellKey)]
                : look.VariantsB[(int)((hash >> 4) % (uint)look.VariantsB.Length)];
            if (item.Shape == ScatterShape.Tree && look.RoleB == Role.Leaf) secondPalette = Ailing(secondPalette, item.Health);

            // Mix imported GLBs 50/50 with the 8 varied procedural variants so consecutive items never stamp one GLB.
            StoneFinish finish = look.RoleA == Role.Rock ? FinishFor(_planner.Kinds[item.KindIndex].Id) : StoneFinish.None;
            bool useImported = (hash & 0x80000000u) == 0 && !(item.Shape == ScatterShape.Tree && look.Bare);
            if (useImported && _assetOverrides != null)
            {
                string modularKey = FloraRocksModularKit.NormalizeFloraRockKey(look.Archetype.ToString());
                var modularPalette = new FloraRocksTintPalette(Color.white, Color.white, Color.white, Color.black, 0f);
                GameObject modGo = null;
                GameObject modLod1 = null;
                bool assembled = false;
                if (item.Shape == ScatterShape.Tree)
                {
                    assembled = FloraRocksModularKit.TryAssembleTree(
                        _assetOverrides, modularKey, _regionHint, AssetOverrideTable.AnyHint,
                        modularPalette, parent, out modGo, out modLod1);
                }
                else if (item.Shape == ScatterShape.Rock || item.Shape == ScatterShape.Spire ||
                         item.Shape == ScatterShape.OreVein || item.Shape == ScatterShape.Crystal)
                {
                    assembled = FloraRocksModularKit.TryAssembleRockOrLandform(
                        _assetOverrides, modularKey, _regionHint, AssetOverrideTable.AnyHint,
                        modularPalette, parent, out modGo, out modLod1);
                }
                if (assembled && modGo != null)
                {
                    if (modLod1 != null) StripChildColliders(modLod1);
                    StripChildColliders(modGo);
                    float visualHeight = item.Shape == ScatterShape.Tree
                        ? VisualTreeScale(item).y
                        : size * (0.90f + (((hash >> 16) & 0xFFu) / 255f) * 0.22f);
                    float sinkM = item.Shape == ScatterShape.Tree ? 0.06f : math.min(0.16f, visualHeight * 0.10f);
                    NormalizeModularScatterTransform(modGo, visualHeight, MaxOverrideRadiusM(item.Shape, size), sinkM);
                    ApplyDeterministicTilt(parent, modGo.transform, item.Shape);
                    _modular.Bind(modGo, modLod1, _sceneryShader, (int)finish,
                        firstPalette.Color, firstPalette.Top,
                        secondPalette.Color, secondPalette.Top,
                        harmonize: 1f);
                    return;
                }
            }
            if (useImported && _assetOverrides != null &&
                _assetOverrides.TryResolveVariant(AssetDomain.FloraRocks, look.Archetype.ToString(), _regionHint,
                    AssetOverrideTable.AnyHint, 0, hash, out AssetOverrideEntry ov) &&
                ov.prefab != null)
            {
                float visualHeight = item.Shape == ScatterShape.Tree
                    ? VisualTreeScale(item).y
                    : size * (0.90f + (((hash >> 16) & 0xFFu) / 255f) * 0.22f);
                GameObject model = AssetOverrideTable.InstantiateVisual(ov, parent, "Model", visualHeight,
                    MaxOverrideRadiusM(item.Shape, size));
                ApplyDeterministicTilt(parent, model.transform, item.Shape);
                GameObject farModel = null;
                if (_assetOverrides.TryResolveVariant(AssetDomain.FloraRocks, look.Archetype.ToString(), _regionHint,
                        AssetOverrideTable.AnyHint, 1, hash, out AssetOverrideEntry ovFar) &&
                    ovFar.prefab != null)
                {
                    farModel = AssetOverrideTable.InstantiateVisual(ovFar, parent, "Model_LOD1", visualHeight,
                        MaxOverrideRadiusM(item.Shape, size));
                    farModel.transform.localRotation = model.transform.localRotation;
                }
                if (_sceneryShader != null)
                {
                    bool isFoliage = item.Shape is ScatterShape.Tree or ScatterShape.Bamboo
                        or ScatterShape.Fern or ScatterShape.Flowers or ScatterShape.TallGrass or ScatterShape.Reed;
                    Color tintSource = isFoliage && look.RoleB == Role.Leaf ? secondPalette.Color : firstPalette.Color;
                    float blend = isFoliage ? 0.38f : 0.45f;
                    Color legacyTint = Color.Lerp(Color.white, tintSource, blend);
                    float sway = item.Shape switch
                    {
                        ScatterShape.Tree => TreeSway,
                        ScatterShape.Bamboo => CaneSway,
                        ScatterShape.Fern or ScatterShape.Flowers or ScatterShape.TallGrass or ScatterShape.Reed => GrassSway,
                        _ => 0f,
                    };
                    float translucency = item.Shape is ScatterShape.Tree or ScatterShape.Fern or ScatterShape.Flowers or ScatterShape.TallGrass or ScatterShape.Reed
                        ? 0.45f : item.Shape == ScatterShape.Bamboo ? 0.25f : 0f;
                    float surfaceKind = item.Shape == ScatterShape.Crystal ? 1f
                        : item.Shape == ScatterShape.Spire && look.RoleA == Role.Crystal ? 1f : firstPalette.SurfaceKind;
                    bool castShadows = item.Shape is not (ScatterShape.Flowers or ScatterShape.TallGrass or ScatterShape.Fern or ScatterShape.Reed);
                    _modular.BindLegacy(model, farModel, _sceneryShader, legacyTint, firstPalette.Top,
                        sway, translucency, firstPalette.Glow, surfaceKind, (int)finish, castShadows);
                }
                else if (farModel != null)
                {
                    Destroy(farModel);
                }
                return;
            }

            Mesh mesh = MeshFor(look.Archetype, hash, look.Bare, item.Direction);
            // Keep living trees' girth/height aligned with FarScenery; give rocks/flora/mushrooms subtle aspect variety.
            Vector3 scale;
            if (item.Shape == ScatterShape.Tree)
            {
                scale = VisualTreeScale(item);
            }
            else
            {
                float sx = 0.90f + (((hash >> 8) & 0xFFu) / 255f) * 0.20f;
                float sy = 0.90f + (((hash >> 16) & 0xFFu) / 255f) * 0.22f;
                float sz = 0.90f + (((hash >> 24) & 0xFFu) / 255f) * 0.20f;
                scale = new Vector3(size * sx, size * sy, size * sz);
            }
            Material first = MaterialFor(firstPalette.Color, look.RoleA, firstPalette, finish);
            if (mesh.subMeshCount < 2)
            {
                Model(parent, mesh, scale, item.Shape, first);
                return;
            }

            Model(parent, mesh, scale, item.Shape, first, MaterialFor(secondPalette.Color, look.RoleB, secondPalette));
        }

        private static void StripChildColliders(GameObject target)
        {
            Collider[] cols = target.GetComponentsInChildren<Collider>(true);
            for (int c = 0; c < cols.Length; c++)
            {
                if (Application.isPlaying) Destroy(cols[c]);
                else DestroyImmediate(cols[c]);
            }
        }

        private static void NormalizeModularScatterTransform(GameObject modGo, float targetHeightM, float maxRadiusM, float slopeSinkM = 0f)
        {
            if (modGo == null || targetHeightM <= 0.001f)
            {
                return;
            }

            Transform root = modGo.transform;
            bool hasBounds = false;
            Bounds combined = default;
            MeshFilter[] mfs = modGo.GetComponentsInChildren<MeshFilter>(true);
            for (int m = 0; m < mfs.Length; m++)
            {
                Mesh mesh = mfs[m].sharedMesh;
                if (mesh == null) continue;
                Matrix4x4 mat = root.worldToLocalMatrix * mfs[m].transform.localToWorldMatrix;
                Bounds lb = mesh.bounds;
                Vector3 c = lb.center;
                Vector3 e = lb.extents;
                for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 pt = mat.MultiplyPoint3x4(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                    if (!hasBounds)
                    {
                        combined = new Bounds(pt, Vector3.zero);
                        hasBounds = true;
                    }
                    else
                    {
                        combined.Encapsulate(pt);
                    }
                }
            }

            if (!hasBounds || combined.size.y <= 0.001f)
            {
                return;
            }

            float scale = targetHeightM / combined.size.y;
            float rx = Mathf.Max(Mathf.Abs(combined.min.x), Mathf.Abs(combined.max.x));
            float rz = Mathf.Max(Mathf.Abs(combined.min.z), Mathf.Abs(combined.max.z));
            float rad = Mathf.Sqrt(rx * rx + rz * rz);
            if (maxRadiusM > 0.001f && rad > 0.001f && scale > maxRadiusM / rad)
            {
                scale = maxRadiusM / rad;
            }

            root.localScale *= scale;
            root.localPosition = new Vector3(0f, -combined.min.y * scale - slopeSinkM, 0f);
        }

        // REQ: docs/design/planet-world.md#自然生物 — tree age shifts bark tone and root moss (sapling lighter/cleaner,
        // ancient darker/mossy) in three discrete steps so materials stay cached per colour.
        internal static Palette AgedBark(Palette bark, int age)
        {
            if (age < 350)
            {
                Color young = C(0x9C8462);
                Color youngTop = Color.Lerp(bark.Top, young, 0.55f);
                return new Palette(Color.Lerp(bark.Color, young, 0.22f), bark.Accent, youngTop,
                    bark.Glow, bark.Sway);
            }
            if (age >= 700)
            {
                Color weathered = C(0x433B34);
                bool paleBirch = bark.Color.r > 0.65f && bark.Color.g > 0.65f && bark.Color.b > 0.60f;
                Color oldTop = paleBirch ? Color.Lerp(bark.Top, weathered, 0.45f) : Color.Lerp(bark.Top, C(0x3E5A2C), 0.55f);
                return new Palette(Color.Lerp(bark.Color, weathered, 0.24f), bark.Accent, oldTop,
                    bark.Glow, bark.Sway);
            }
            return bark;
        }

        // REQ: docs/design/planet-world.md#自然生物 — saplings are slender, ancient trees fuller, ailing trees sparser.
        internal static float TreeVisualGirthFactor(int age, int health)
        {
            float ageFactor = age < 350 ? 0.90f : age >= 700 ? 1.08f : 1.00f;
            float healthFactor = health < 520 ? 0.86f : health < 600 ? 0.92f : 1.00f;
            return ageFactor * healthFactor;
        }

        // REQ: docs/design/planet-world.md#自然生物 — weaker trees yellow. Three steps, not a ramp: materials are cached
        // per colour, and a continuous fade would create one material per tree.
        internal static Palette Ailing(Palette leaf, int health)
        {
            float fade = health >= 700 ? 0f : health >= 600 ? 0.18f : health >= 520 ? 0.34f : 0.5f;
            if (fade == 0f) return leaf;
            Color dry = C(0xB39A52);
            return new Palette(Color.Lerp(leaf.Color, dry, fade), leaf.Accent, Color.Lerp(leaf.Top, dry, fade * 0.8f),
                leaf.Glow, leaf.Sway);
        }

        private static void Capsule(Transform parent, float centreY, float radius, float height, int direction)
        {
            CapsuleCollider capsule = Block<CapsuleCollider>(parent, new Vector3(0f, centreY, 0f), Quaternion.identity);
            capsule.radius = radius;
            capsule.height = height;
            capsule.direction = direction;
        }

        private static void Sphere(Transform parent, float centreY, float radius)
        {
            SphereCollider sphere = Block<SphereCollider>(parent, new Vector3(0f, centreY, 0f), Quaternion.identity);
            sphere.radius = radius;
        }

        // The one collider of an item (destructibles.md#碰撞: only the trunk / body / shaft blocks).
        private static T Block<T>(Transform parent, Vector3 localPos, Quaternion rotation) where T : Collider
        {
            var go = new GameObject("Block");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = rotation;
            return go.AddComponent<T>();
        }

        private static void Model(Transform parent, Mesh mesh, Vector3 scale, ScatterShape shape, params Material[] materials)
        {
            var go = new GameObject("Model");
            go.transform.SetParent(parent, false);
            ApplyDeterministicTilt(parent, go.transform, shape);
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            // Match GrassField's shadow budget for small ground cover.
            if (shape is ScatterShape.Flowers or ScatterShape.TallGrass or ScatterShape.Fern or ScatterShape.Reed)
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private static void ApplyDeterministicTilt(Transform parent, Transform modelTransform, ScatterShape shape)
        {
            // PA-01 v2 (P2): Cross-platform deterministic Wang-hash visual-only tilt from quantized position; colliders untouched.
            int3 q = (int3)math.round((float3)parent.position * 100f);
            uint h = (uint)(q.x * 73856093 ^ q.y * 19349663 ^ q.z * 83492791);
            h = (h ^ 61u) ^ (h >> 16);
            h += h << 3;
            h ^= h >> 4;
            h *= 0x27d4eb2du;
            h ^= h >> 15;
            float rangeDeg = shape is ScatterShape.Rock or ScatterShape.Mushroom or ScatterShape.Crystal
                or ScatterShape.Spire or ScatterShape.Shrub or ScatterShape.OreVein ? 14f : 8f;
            float tiltX = (((h & 0xFFu) / 255f) - 0.5f) * rangeDeg;
            float tiltZ = ((((h >> 8) & 0xFFu) / 255f) - 0.5f) * rangeDeg;
            modelTransform.localRotation = Quaternion.Euler(tiltX, 0f, tiltZ);
        }

        private static int MeshId(SceneryArchetype archetype, int variant, bool bare) =>
            (int)archetype * 32 + variant + (bare ? 2048 : 0);

        private Mesh MeshFor(SceneryArchetype archetype, uint hash, bool bare, float3 direction)
        {
            int variant = (int)(hash % (uint)SceneryMeshes.VariantCount(archetype));
            if (!bare && archetype is (SceneryArchetype.Broadleaf or SceneryArchetype.Birch or SceneryArchetype.Umbrella))
            {
                // Variants 0 and 4 leave the forest floor open. Thin the fringe without adding mesh variants.
                float density = GroveDensity(direction);
                float roll = (hash >> 24) / 255f;
                // Let side shoots spread into half-open gaps, with occasional clear trunks in the interior.
                if (roll > 0.16f + 0.71f * density)
                    variant &= ~3;
                else if (roll < 0.74f * math.sqrt(density))
                    variant |= 2;
            }
            return MeshForVariant(archetype, variant, bare);
        }

        private Mesh MeshForVariant(SceneryArchetype archetype, int variant, bool bare)
        {
            using var _ = MeshForMarker.Auto();
            if (!bare && _bank)
            {
                Mesh baked = _bank.Lookup(archetype, variant);
                if (baked) return baked;
            }
            int id = MeshId(archetype, variant, bare);
            if (!_meshes.TryGetValue(id, out Mesh mesh))
            {
#if COSMI_PERF
                double start = Time.realtimeSinceStartupAsDouble;
#endif
                mesh = bare ? SceneryMeshes.BuildBare(archetype, variant) : SceneryMeshes.Build(archetype, variant, includeUnderstory: true);
                _meshes[id] = mesh;
#if COSMI_PERF
                MeshTimings.Add((Time.frameCount, archetype, variant, (Time.realtimeSinceStartupAsDouble - start) * 1000));
                bool skipWarm = System.Environment.GetEnvironmentVariable("COSMI_COLD") == "1";
#else
                bool skipWarm = false;
#endif
                if (!skipWarm)
                {
                    int archKey = (int)archetype * 2 + (bare ? 1 : 0);
                    if (_seenArchetypeKeys.Add(archKey))
                    {
                        int count = SceneryMeshes.VariantCount(archetype);
                        for (int v = 0; v < count; v++)
                        {
                            if (v != variant && !_meshes.ContainsKey(MeshId(archetype, v, bare)))
                            {
                                _warmVariants.Enqueue((archetype, v, bare));
                            }
                        }
                    }
                }
            }

            return mesh;
        }

        // Match _StoneFinish in ToonScenery. Several lithologies share the same boulder mesh.
        private enum StoneFinish { None, Limestone, Basalt, Granite, Slate, Sandstone, Marble, Reef, Moraine }

        private static StoneFinish FinishFor(string species) => species switch
        {
            "limestone" or "stone_spire" => StoneFinish.Limestone,
            "basalt" or "basalt_column" => StoneFinish.Basalt,
            "granite" or "granite_tor" => StoneFinish.Granite,
            "slate" => StoneFinish.Slate,
            "sandstone" => StoneFinish.Sandstone,
            "marble" => StoneFinish.Marble,
            "reef_rock" => StoneFinish.Reef,
            "moraine" => StoneFinish.Moraine,
            _ => StoneFinish.None,
        };

        private Material MaterialFor(Color color, Role role, Palette kind, StoneFinish finish = StoneFinish.None)
        {
            var key = (color, kind.Top, role, finish);
            if (!_materials.TryGetValue(key, out Material m))
            {
                if (_sceneryShader == null)
                {
                    // Hairline only: vision.md keeps outlines for characters and creatures; scenery stays soft.
                    m = PlanetLook.CreatureMaterial(_shader, color, 0.012f);
                }
                else
                {
                    m = role switch
                    {
                        // Bark's accent is the root-flare moss/ground tone on living trees and dark lenticel dashes on birch.
                        Role.Bark => PlanetLook.SceneryMaterial(_sceneryShader, color, kind.Top, 0.85f, TreeSway, 0f, 0f, 0f),
                        Role.Leaf => PlanetLook.SceneryMaterial(_sceneryShader, color, kind.Top, 0.85f, TreeSway, 0.55f, 0f, 0f),
                        Role.Rock => PlanetLook.SceneryMaterial(_sceneryShader, color, kind.Top, 0.8f, 0f, 0f, 0f, 0f),
                        Role.Cane => PlanetLook.SceneryMaterial(_sceneryShader, color, Tone(color, 0.6f), 0.7f, CaneSway, 0.2f, 0f, 0f),
                        // Accent = the dry tone the blade tips fade to.
                        Role.Blade => PlanetLook.SceneryMaterial(_sceneryShader, color, Color.Lerp(color, kind.Top, 0.6f), 0.8f, GrassSway, 0.6f, 0f, 0f),
                        Role.Plume => PlanetLook.SceneryMaterial(_sceneryShader, color, Color.white, 0.5f, GrassSway, 0.8f, 0f, 0f),
                        Role.Still => PlanetLook.SceneryMaterial(_sceneryShader, color, kind.Top, 0.8f, 0f, 0.15f, 0f, 0f),
                        Role.Bloom => PlanetLook.SceneryMaterial(_sceneryShader, color, kind.Top, 0.9f, kind.Sway, 0.5f, kind.Glow, 0f),
                        Role.Metal => PlanetLook.SceneryMaterial(_sceneryShader, color, kind.Top, 0.4f, 0f, 0f, kind.Glow, 2f),
                        _ => PlanetLook.SceneryMaterial(_sceneryShader, color, kind.Top, 0.7f, 0f, 0f, kind.Glow, 1f),
                    };
                }

                if (_sceneryShader != null)
                {
                    if (role == Role.Leaf)
                    {
                        m.EnableKeyword("_COSMI_LEAF_CLIP");
                        m.SetFloat("_AlphaToMask", 1f);
                    }
                    else
                    {
                        m.DisableKeyword("_COSMI_LEAF_CLIP");
                        m.SetFloat("_AlphaToMask", 0f);
                    }
                }
                if (finish != StoneFinish.None && _sceneryShader != null)
                    m.SetFloat("_StoneFinish", (float)finish);

                // PA-05-06 (P2): Guarantee GPU Instancing across all cached scatter materials.
                m.enableInstancing = true;
                _materials[key] = m;
            }

            return m;
        }

        internal static float GroveDensity(float3 direction) => ScatterBiomes.GroveDensity(direction);

        // Let the grove read as a mass across both LODs, with occasional standards above its edge.
        internal static float2 GroveProfile(float density, float roll)
        {
            float core = math.smoothstep(0.28f, 0.92f, density);
            float leader = math.smoothstep(0.78f, 0.96f, roll);
            float width = math.lerp(0.87f, 2.04f, core) * (1f - 0.09f * leader);
            float height = math.lerp(0.83f, 1.09f, core) + leader * math.lerp(0.26f, 0.12f, core);
            return new float2(width, height);
        }

        internal static Vector3 VisualTreeScale(in ScatterItem item)
        {
            uint hash = Hash(item.CellKey);
            float girth = 0.9f + ((hash >> 8) & 0xFF) / 255f * 0.24f;
            float height = item.SizeM;
            if (item.Health > 0)
            {
                float density = GroveDensity(item.Direction);
                float2 profile = GroveProfile(density, ((hash >> 16) & 0xFF) / 255f);
                girth += (girth - 1.02f) * density * 0.72f;
                girth *= TreeVisualGirthFactor(item.Age, item.Health) * profile.x;
                height *= profile.y;
            }
            // Dense-stand widening compounds with age and girth. Taper the extremes
            // without flattening all mature crowns to the same width in either LOD.
            float width = item.SizeM * girth;
            float knee = height * 1.25f;
            if (width > knee)
            {
                float excess = width - knee;
                float range = height * 0.28f;
                width = knee + range * excess / (range + excess);
            }
            return new Vector3(width, height, width);
        }

        // SplitMix64 finaliser: neighbouring cell keys must not pick neighbouring variants.
        private static uint Hash(long key)
        {
            ulong z = (ulong)key + 0x9E3779B97F4A7C15ul;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9ul;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBul;
            return (uint)((z ^ (z >> 31)) >> 16);
        }

        private void CollectCells(float3 up) => _planner.CollectCells(up, RadiusM, _wanted);

        private void Update()
        {
            if (!_configured)
            {
                return;
            }

            float3 focus = _focus();
            if (!_initialized)
            {
                _lastFocus = focus;
                _nextRefresh = Time.time + RefreshSeconds;
                Refresh(focus);
                QueueLandingCanopy(focus);
                return;
            }

            _staleDestroyedThisFrame = false;
            float travel = math.distance(focus, _lastFocus);
            // Collecting the entire 90 m disc also costs CPU. Defer normal frontier
            // crossings with the build, but never keep stale colliders after a teleport.
            if (DeferBuildFrame == Time.frameCount && travel < 2f * RefreshMoveM) return;
            bool moved = !math.isfinite(travel) || travel > RefreshMoveM;
            if (moved)
            {
                _warmCanopy.Clear();
                _lastFocus = focus;
                BeginRefresh(focus);
                if (travel > RadiusM) QueueLandingCanopy(focus);
            }

            if (DeferBuildFrame != Time.frameCount) DrainPending();
        }

        private void LateUpdate()
        {
            using var _ = LateUpdateMarker.Auto();
            if (_configured && MeshBuildFrame != Time.frameCount) _floor.Refresh(_focus(), _config);
        }

        private void OnDisable() => _floor?.Release();

        // Only after landing or teleporting (after Refresh/BeginRefresh has populated _wanted with the
        // live 90 m disc). Enqueues only outer-ring canopy keys so live cells are never scanned twice.
        private void QueueLandingCanopy(float3 focus)
        {
#if COSMI_PERF
            if (System.Environment.GetEnvironmentVariable("COSMI_COLD") == "1") return;
#endif
            _planner.CollectCells(_config.ToDirection(focus), RadiusM + 4f * RefreshMoveM, _warmScratch);
            foreach (long key in _warmScratch)
                if (!_wanted.Contains(key) && !_planner.IsUnderstoryKey(key)) _warmCanopy.Enqueue(key);
        }

        private void BeginRefresh(float3 focus)
        {
            float3 up = _config.ToDirection(focus);
            CollectCells(up);

            _stale.Clear();
            foreach (long key in _live.Keys)
            {
                if (!_wanted.Contains(key))
                {
                    _stale.Add(key);
                }
            }

            foreach (long key in _stale)
            {
                foreach (GameObject go in _live[key])
                {
                    Destroy(go);
                }

                if (_live[key].Count != 0)
                {
                    _staleDestroyedThisFrame = true;
                    NearVisibilityChanged?.Invoke(key, false);
                }
                _live.Remove(key);
                _floor.Remove(key);
            }

            _pending.Clear();
            foreach (long key in _wanted)
            {
                if (!_live.ContainsKey(key))
                {
                    _pending.Enqueue(key);
                }
            }
        }

        private const int WarmScanPerFrame = 96;

        private void DrainPending()
        {
            using var _ = DrainPendingMarker.Auto();
            if (_staleDestroyedThisFrame || (_pending.Count == 0 && _warmCanopy.Count == 0 && _warmVariants.Count == 0))
            {
                return;
            }

            int built = 0;
            int meshesBefore = _meshes.Count;
            _drainWatch.Restart();
            while (built < BuildCellsPerFrame && _pending.Count > 0)
            {
                long key = _pending.Dequeue();
                if (!_wanted.Contains(key) || _live.ContainsKey(key)) continue;
                BuildCell(key);
                built++;
                // Cap cold-start mesh synthesis to at most one new procedural mesh per frame to avoid multi-mesh hitches.
                if (_meshes.Count > meshesBefore)
                {
                    MeshBuildFrame = Time.frameCount;
                    return;
                }

                if (_drainWatch.Elapsed.TotalMilliseconds >= DrainBudgetMs)
                {
                    return;
                }
            }

            if (_pending.Count > 0 || _floor.NeedsRebuild)
            {
                return;
            }

            int warmScanned = 0;
            while (_warmCanopy.Count > 0 && warmScanned < WarmScanPerFrame)
            {
                long key = _warmCanopy.Dequeue();
                warmScanned++;
                if (!_wanted.Contains(key) && _planner.TryGetItem(key, out ScatterItem item) &&
                    !_removed.Contains(key) && !_detached.Contains(key) &&
                    (_isDestroyed == null || !_isDestroyed(key)))
                {
                    uint hash = Hash(key);
                    Look look = Form(_looks[item.KindIndex], hash);
                    MeshFor(look.Archetype, hash, look.Bare, item.Direction);
                    if (_meshes.Count > meshesBefore)
                    {
                        MeshBuildFrame = Time.frameCount;
                        return;
                    }
                }

                if (_drainWatch.Elapsed.TotalMilliseconds >= DrainBudgetMs)
                {
                    return;
                }
            }

            if (_warmCanopy.Count > 0)
            {
                return;
            }

            while (_warmVariants.Count > 0)
            {
                var (archetype, variant, bare) = _warmVariants.Dequeue();
                if (_meshes.ContainsKey(MeshId(archetype, variant, bare))) continue;
                MeshForVariant(archetype, variant, bare);
                if (_meshes.Count > meshesBefore)
                {
                    MeshBuildFrame = Time.frameCount;
                    return;
                }

                if (_drainWatch.Elapsed.TotalMilliseconds >= DrainBudgetMs)
                {
                    return;
                }
            }
        }

        private void Refresh(float3 focus)
        {
            _initialized = true;
            BeginRefresh(focus);
            while (_pending.Count > 0)
            {
                long key = _pending.Dequeue();
                if (!_wanted.Contains(key) || _live.ContainsKey(key))
                {
                    continue;
                }

                BuildCell(key);
            }
        }

        private void OnDestroy()
        {
            _modular.Release();
            _floor?.Release();
            if (_ownsSeasonGlobal)
            {
                Shader.SetGlobalFloat(VerdantId, 0f);
                Shader.SetGlobalVector(SeasonId, Vector4.zero);
                _ownsSeasonGlobal = false;
            }
            foreach (Material m in _materials.Values)
            {
                if (m != null)
                {
                    Destroy(m);
                }
            }

            foreach (Mesh mesh in _meshes.Values)
            {
                if (mesh != null)
                {
                    Destroy(mesh);
                }
            }
        }

#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
        internal int ForestFloorStandCountForTests => _floor?.StandCount ?? 0;
        internal int ForestFloorUploadCountForTests => _floor?.UploadCount ?? 0;
        internal int PendingCellCountForTests => _pending.Count;
        internal ScatterPlanner PlannerForTests => _planner;
        internal float3 LastFocusForTests => _lastFocus;

        internal void CopyLiveItemsForTests(List<(long key, float3 pos, ScatterShape shape, float size)> dst,
            bool useModelScale = false)
        {
            dst.Clear();
            foreach (var pair in _live)
            {
                if (pair.Value.Count == 0) continue;
                if (_planner.TryGetItem(pair.Key, out ScatterItem item))
                {
                    float3 world = _config.ToWorld(item.Direction, item.AltitudeM - 0.1f);
                    float size = useModelScale && item.Shape == ScatterShape.Tree
                        ? pair.Value[0].transform.Find("Model").localScale.y : item.SizeM;
                    dst.Add((pair.Key, world, item.Shape, size));
                }
            }
        }
#endif

        private static Color Tone(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, 1f);

        private static Color C(int rgb) =>
            new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f);
    }
}
