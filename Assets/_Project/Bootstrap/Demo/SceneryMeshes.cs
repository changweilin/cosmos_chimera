using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>Silhouette family of a procedural scenery mesh.</summary>
    /// <remarks>Pre: none. Post: stable values (they seed the mesh streams). Side effects: none.</remarks>
    public enum SceneryArchetype
    {
        /// <summary>Round-crowned tree: clustered foliage lobes on a flared, slightly bent trunk.</summary>
        Broadleaf = 0,

        /// <summary>Flat-topped tree: a thin layered canopy on a tall forked trunk.</summary>
        Umbrella = 1,

        /// <summary>Tiered needle tree.</summary>
        Conifer = 2,

        /// <summary>Chiselled boulder with one or two half-buried companions.</summary>
        Boulder = 3,

        /// <summary>Cluster of pointed hexagonal shafts.</summary>
        CrystalCluster = 4,

        /// <summary>Low bush (灌木): short stems under merged foliage lobes.</summary>
        Shrub = 5,

        /// <summary>Clump of thin jointed canes with drooping leaf whorls (箭竹).</summary>
        CaneClump = 6,

        /// <summary>Tussock of arching blades under plumed flower stalks (芒草).</summary>
        PlumeGrass = 7,

        /// <summary>Dead standing tree (枯木): a bare leaning trunk with broken limbs.</summary>
        Snag = 8,

        /// <summary>Fallen trunk (倒木) with one snapped limb standing up from it.</summary>
        Log = 9,

        /// <summary>Swamp tree: buttress roots, a wide low crown and hanging aerial roots (板根、氣根).</summary>
        SwampTree = 10,

        /// <summary>Ribbed columnar cactus with arms and a few flowers.</summary>
        Cactus = 11,

        /// <summary>Giant mushroom: a thick stalk under a spotted cap.</summary>
        Mushroom = 12,

        /// <summary>Tapering rock pillar with smaller ones at its foot (石筍、石林、冰柱).</summary>
        Spire = 13,

        /// <summary>Cluster of flat-topped hexagonal prisms (玄武岩柱).</summary>
        Columns = 14,

        /// <summary>Rock outcrop studded with mineral shards (礦脈、晶洞).</summary>
        Outcrop = 15,

        /// <summary>Rosette of arching fronds with leaflets (蕨類).</summary>
        Fern = 16,

        /// <summary>Stand of upright stems with strap leaves and seed heads (蘆葦).</summary>
        Reed = 17,

        /// <summary>Cushion of low leaves under small blossoms (花叢).</summary>
        FlowerPatch = 18,

        /// <summary>Slender pale tree with dark bark bands and a narrow, airy crown (樺樹).</summary>
        Birch = 19,

        /// <summary>Weeping tree: a short stout trunk under a low dome whose leaf strands hang most of the way down (柳).</summary>
        Willow = 20,

        /// <summary>Pine: a tall bare trunk carrying a few flat needle pads near the top (松).</summary>
        Pine = 21,

        /// <summary>Palm: a curved, ringed trunk under a crown of long arching fronds (棕櫚).</summary>
        Palm = 22,

        /// <summary>Granite tor: rounded cushion blocks stacked on each other (花崗岩堆).</summary>
        Tor = 23,

        /// <summary>Slate: thin plates leaning together at one dip (板岩片).</summary>
        Slabs = 24,

        /// <summary>Sandstone ledge: a flat-topped block whose soft beds have weathered back between hard ones (砂岩層).</summary>
        Ledge = 25,

        /// <summary>Pile of rounded cobbles (卵石堆、冰磧).</summary>
        Cobbles = 26,

        /// <summary>Limestone with vertical solution flutes running down from its crest (溶溝).</summary>
        Fluted = 27,

        /// <summary>Baobab: a swollen bottle trunk under short stubby limbs tipped with small leaf pads (猴麵包樹).</summary>
        Baobab = 28,

        /// <summary>Tree fern: a slender scaly trunk under a parasol of long lacy fronds (筆筒樹).</summary>
        TreeFern = 29,

        /// <summary>Krummholz: a wind-bent dwarf conifer whose needles stream to one side (高山矮曲林).</summary>
        Krummholz = 30,

        /// <summary>Cypress: a narrow flame-shaped evergreen column (柏).</summary>
        Cypress = 31,

        /// <summary>Mangrove: arching stilt roots under a dense low crown (紅樹林).</summary>
        Mangrove = 32,

        /// <summary>Succulent rosette of thick pointed leaves with a flower spike (龍舌蘭／蘆薈).</summary>
        Succulent = 33,

        /// <summary>Cushion plant: a low dome of tiny leaves dotted with flowers (高山墊狀植物、苔原苔蘚).</summary>
        Cushion = 34,
    }

    /// <summary>
    /// Asset-free meshes for scattered scenery (P3-09 presentation): trees, boulders, crystal clusters and understory plants shaped in code,
    /// so every planet draws them without an art import and every client builds the same ones.
    /// REQ: vision.md#畫風與沉浸感; planet-world.md (7. 散佈). Drawn with Cosmimera/ToonScenery, whose channel layout
    /// (colour rgb = tint, a = 1 − accent mask; UV1 = sway weight, flutter phase) these meshes fill.
    /// </summary>
    /// <remarks>
    /// Every mesh is one unit tall-ish (a tree's, cane clump's or grass tussock's top is near y = 1, a boulder or
    /// shrub is ~1 wide, a crystal's main shaft is 1 tall) with its ground contact at y = 0 and a skirt below it, so a prop scaled by ScatterItem.SizeM matches the
    /// rule layer's collider and volume and never shows a gap on a slope.
    /// Pre: main thread (creates Unity objects). Post: results depend only on (archetype, variant). Side effects: allocates.
    /// </remarks>
    public static class SceneryMeshes
    {
        private const ulong Salt = 0x5CE7E12Dul;
        private const float FacetCos = 0.65f; // PA-16-02: faces within ~49.5° share a smooth normal (soft 8-sided trunks/domes, -25-40% verts; 60°/90° edges stay crisp)

        /// <summary>Number of distinct meshes of <paramref name="archetype"/>.</summary>
        /// <remarks>Pre: defined archetype. Post: ≥ 1, constant per archetype. Side effects: none.</remarks>
        public static int VariantCount(SceneryArchetype archetype) => archetype switch
        {
            SceneryArchetype.Broadleaf => 8,
            SceneryArchetype.Umbrella => 8,
            SceneryArchetype.Conifer => 8,
            SceneryArchetype.Boulder => 8,
            SceneryArchetype.CrystalCluster => 8,
            SceneryArchetype.Shrub => 8,
            SceneryArchetype.CaneClump => 8,
            SceneryArchetype.PlumeGrass => 8,
            SceneryArchetype.Snag => 8,
            SceneryArchetype.Log => 8,
            SceneryArchetype.SwampTree => 8,
            SceneryArchetype.Cactus => 8,
            SceneryArchetype.Mushroom => 8,
            SceneryArchetype.Spire => 8,
            SceneryArchetype.Columns => 8,
            SceneryArchetype.Outcrop => 8,
            SceneryArchetype.Fern => 8,
            SceneryArchetype.Reed => 8,
            SceneryArchetype.FlowerPatch => 8,
            SceneryArchetype.Birch => 8,
            SceneryArchetype.Willow => 8,
            SceneryArchetype.Pine => 8,
            SceneryArchetype.Palm => 8,
            SceneryArchetype.Tor => 8,
            SceneryArchetype.Slabs => 8,
            SceneryArchetype.Ledge => 8,
            SceneryArchetype.Cobbles => 8,
            SceneryArchetype.Fluted => 8,
            SceneryArchetype.Baobab => 8,
            SceneryArchetype.TreeFern => 8,
            SceneryArchetype.Krummholz => 8,
            SceneryArchetype.Cypress => 8,
            SceneryArchetype.Mangrove => 8,
            SceneryArchetype.Succulent => 8,
            SceneryArchetype.Cushion => 8,
            _ => throw new ArgumentOutOfRangeException(nameof(archetype)),
        };

        /// <summary>Builds variant <paramref name="variant"/> of <paramref name="archetype"/>.</summary>
        /// <remarks>
        /// Pre: 0 ≤ variant &lt; VariantCount(archetype); main thread.
        /// Post: a new mesh with normals, colours and UV1; two sub-meshes for trees (broadleaf, umbrella, conifer, birch,
        ///       willow, pine, palm, baobab, tree fern, krummholz, cypress, mangrove), swamp trees and shrubs (0 = wood,
        ///       1 = foliage), cane clumps (0 = canes, 1 = leaves), plume grass (0 = blades and stalks, 1 = plumes),
        ///       cacti (0 = body, 1 = flowers), mushrooms (0 = stalk, 1 = cap), outcrops (0 = rock, 1 = mineral), reeds
        ///       (0 = stems and leaves, 1 = seed heads), flower patches and cushions (0 = leaves and stems, 1 = blossoms)
        ///       and succulents (0 = leaves, 1 = flower spike); one for
        ///       boulders, the other rock shapes (tor, slabs, ledge, cobbles, fluted), crystals, snags, logs, spires, columns
        ///       and ferns. Rocks, crystals, logs, cacti and mushrooms
        ///       carry no wind sway. The same arguments always give the same vertices; bounds include the wind sway.
        /// Side effects: allocates a Mesh the caller owns (and must destroy).
        /// </remarks>
        private static readonly MeshData s_buildData = new MeshData();

        public static Mesh Build(SceneryArchetype archetype, int variant) => Build(archetype, variant, false);

        internal static Mesh Build(SceneryArchetype archetype, int variant, bool includeUnderstory)
        {
            Contract.Requires(variant >= 0 && variant < VariantCount(archetype), "variant out of range");
            var rng = new Pcg32(Salt ^ ((ulong)archetype << 32), (ulong)variant);
            MeshData data = s_buildData;
            data.Clear();
            switch (archetype)
            {
                case SceneryArchetype.Broadleaf:
                    BuildBroadleaf(data, ref rng);
                    break;
                case SceneryArchetype.Umbrella:
                    BuildUmbrella(data, ref rng);
                    break;
                case SceneryArchetype.Conifer:
                    BuildConifer(data, ref rng);
                    break;
                case SceneryArchetype.Boulder:
                    BuildBoulder(data, ref rng, variant);
                    break;
                case SceneryArchetype.Shrub:
                    BuildShrub(data, ref rng);
                    break;
                case SceneryArchetype.CaneClump:
                    BuildCaneClump(data, ref rng);
                    break;
                case SceneryArchetype.PlumeGrass:
                    BuildPlumeGrass(data, ref rng);
                    break;
                case SceneryArchetype.Snag:
                    BuildSnag(data, ref rng);
                    break;
                case SceneryArchetype.Log:
                    BuildLog(data, ref rng);
                    break;
                case SceneryArchetype.SwampTree:
                    BuildSwampTree(data, ref rng);
                    break;
                case SceneryArchetype.Cactus:
                    BuildCactus(data, ref rng);
                    break;
                case SceneryArchetype.Mushroom:
                    BuildMushroom(data, ref rng);
                    break;
                case SceneryArchetype.Spire:
                    BuildSpire(data, ref rng);
                    break;
                case SceneryArchetype.Columns:
                    BuildColumns(data, ref rng);
                    break;
                case SceneryArchetype.Outcrop:
                    BuildOutcrop(data, ref rng);
                    break;
                case SceneryArchetype.Fern:
                    BuildFern(data, ref rng);
                    break;
                case SceneryArchetype.Reed:
                    BuildReed(data, ref rng);
                    break;
                case SceneryArchetype.FlowerPatch:
                    BuildFlowerPatch(data, ref rng);
                    break;
                case SceneryArchetype.Birch:
                    BuildBirch(data, ref rng);
                    break;
                case SceneryArchetype.Willow:
                    BuildWillow(data, ref rng);
                    break;
                case SceneryArchetype.Pine:
                    BuildPine(data, ref rng);
                    break;
                case SceneryArchetype.Palm:
                    BuildPalm(data, ref rng);
                    break;
                case SceneryArchetype.Tor:
                    BuildTor(data, ref rng, variant);
                    break;
                case SceneryArchetype.Slabs:
                    BuildSlabs(data, ref rng);
                    break;
                case SceneryArchetype.Ledge:
                    BuildLedge(data, ref rng);
                    break;
                case SceneryArchetype.Cobbles:
                    BuildCobbles(data, ref rng);
                    break;
                case SceneryArchetype.Fluted:
                    BuildFluted(data, ref rng);
                    break;
                case SceneryArchetype.Baobab:
                    BuildBaobab(data, ref rng);
                    break;
                case SceneryArchetype.TreeFern:
                    BuildTreeFern(data, ref rng);
                    break;
                case SceneryArchetype.Krummholz:
                    BuildKrummholz(data, ref rng);
                    break;
                case SceneryArchetype.Cypress:
                    BuildCypress(data, ref rng);
                    break;
                case SceneryArchetype.Mangrove:
                    BuildMangrove(data, ref rng);
                    break;
                case SceneryArchetype.Succulent:
                    BuildSucculent(data, ref rng);
                    break;
                case SceneryArchetype.Cushion:
                    BuildCushion(data, ref rng);
                    break;
                default:
                    BuildCrystals(data, ref rng);
                    break;
            }

            // Alternate open trunks with low fans. The parent owns removal, wind and seasonal leaf colour.
            if (includeUnderstory && archetype is (SceneryArchetype.Broadleaf or SceneryArchetype.Birch or SceneryArchetype.Umbrella))
            {
                int pattern = variant % 4;
                if (pattern != 0)
                {
                    var fans = RootFans[pattern] ??= BuildRootFans(pattern);
                    data.EmitSmooth(fans.leaves, 1, null);
                    foreach (var lobes in fans.shoots)
                        EmitCrown(data, lobes, 0.26f, 0.76f, 0.18f, ref rng, 0.37f);
                    if (pattern >= 2) data.EmitSmooth(fans.wood, 0, null);
                }
            }

            return data.ToMesh("Scenery_" + archetype + "_" + variant);
        }

        private static readonly (Part leaves, Part wood, List<Lobe>[] shoots)?[] RootFans = new (Part, Part, List<Lobe>[])?[4];

        private static (Part leaves, Part wood, List<Lobe>[] shoots) BuildRootFans(int pattern)
        {
            var leaves = new Part();
            var wood = new Part();
            var rng = new Pcg32(Salt ^ 0xF44ul, (ulong)pattern);
            for (int group = 0; group <= pattern; group++)
            {
                float turn = group * 1.24f + pattern + Signed(ref rng) * 0.38f;
                float reach = 0.09f + 0.032f * group;
                float3 foot = new float3(math.cos(turn) * reach, -0.024f, math.sin(turn) * reach);
                float scale = 0.105f + rng.NextFloat() * 0.047f;
                for (int j = 0; j < 7; j++)
                {
                    float angle = turn + (j - 3) * 0.54f + Signed(ref rng) * 0.19f;
                    float length = scale * (0.93f + Signed(ref rng) * 0.18f);
                    float lift = ((j & 1) == 0 ? 0.62f : 1.03f) + Signed(ref rng) * 0.17f;
                    CrownBlade(leaves, foot, angle, length, lift, 0.22f + rng.NextFloat() * 0.09f,
                        0.58f + 0.42f * lift, rng.NextFloat(), Signed(ref rng) * 0.8f, 0.74f);
                }
            }
            // Cache the rooted fork geometry, leaving leaf variation to the parent tree's RNG.
            var shoots = new List<Lobe>[pattern - 1];
            for (int shoot = 0; shoot < shoots.Length; shoot++)
            {
                shoots[shoot] = new List<Lobe>(2);
                float turn = pattern + shoot * GoldenAngle;
                float3 outward = new float3(math.cos(turn), 0f, math.sin(turn));
                float3 foot = outward * 0.075f - new float3(0, 0.035f, 0);
                // Reach into gaps from a grounded stem, then turn upright at the edge of the parent crown.
                float3 fork = outward * (0.32f + shoot * 0.06f) + new float3(0, 0.28f, 0);
                Twig(wood, foot, fork, 0.024f);
                for (int branch = 0; branch < 2; branch++)
                {
                    float3 tip = fork + outward * (0.17f + branch * 0.09f)
                        + Across(turn) * (branch == 0 ? -0.10f : 0.15f)
                        + new float3(0, 0.33f - branch * 0.16f - shoot * 0.07f, 0);
                    Twig(wood, fork, tip, 0.016f);
                    shoots[shoot].Add(new Lobe(tip, new float3(0.19f, 0.14f, 0.17f) * (1f - branch * 0.14f), 1));
                }
            }
            return (leaves, wood, shoots);
        }

        /// <summary>Builds a species-distinct bare winter skeleton (1 sub-mesh wood) for deciduous trees (V11).</summary>
        /// <remarks>
        /// Pre: 0 &lt;= variant &lt; VariantCount(archetype) (or clamped modulo VariantCount); main thread.
        /// Post: 1-submesh wood skeleton with distinct branching per species (Broadleaf wide-forked, Birch slender pale V-forks,
        ///       Willow overarching weeping whips, Umbrella tall flat-forked); falls back to Snag for other archetypes.
        ///       Same arguments always produce identical vertices; skirt below y = 0; roots locked (wind weight 0).
        /// Side effects: allocates a Mesh the caller owns (and must destroy).
        /// </remarks>
        public static Mesh BuildBare(SceneryArchetype archetype, int variant)
        {
            int count = VariantCount(archetype);
            Contract.Requires(variant >= 0 && variant < count, "variant out of range");
            var rng = new Pcg32(Salt ^ ((ulong)archetype << 32) ^ 0xBA2E0001ul, (ulong)variant);
            MeshData data = s_buildData;
            data.Clear();
            switch (archetype)
            {
                case SceneryArchetype.Broadleaf:
                    BuildBareBroadleaf(data, ref rng);
                    break;
                case SceneryArchetype.Birch:
                    BuildBareBirch(data, ref rng);
                    break;
                case SceneryArchetype.Willow:
                    BuildBareWillow(data, ref rng);
                    break;
                case SceneryArchetype.Umbrella:
                    BuildBareUmbrella(data, ref rng);
                    break;
                default:
                    BuildSnag(data, ref rng);
                    break;
            }

            return data.ToMesh("Scenery_Bare_" + archetype + "_" + variant);
        }

        private static readonly Part s_partA = new Part();
        private static readonly Part s_partB = new Part();
        private static readonly Part s_partC = new Part();
        private static readonly Part s_crownLeaves = new Part();
        private static readonly Part s_crownTwigs = new Part();
        private static readonly Part s_rockPart = new Part();
        private static float3[] s_rockLocal = Array.Empty<float3>();
        private static readonly List<Lobe> s_lobes = new List<Lobe>(16);
        private static float3[] s_lobeCentres = new float3[16];
        private static float3[] s_lobeInvRadii = new float3[16];
        private static readonly float3[] s_spine3 = new float3[3];
        private static readonly float3[] s_spine4 = new float3[4];
        private static readonly float3[] s_spine5 = new float3[5];
        private static readonly float3[] s_spine7 = new float3[7];
        private static readonly float3[] s_spine8 = new float3[8];
        private static readonly float3[] s_spine10 = new float3[10];
        private static readonly float3[] s_spine14 = new float3[14];
        private static readonly float3[] s_spine15 = new float3[15];
        private static readonly float3[] s_spine16 = new float3[16];
        private static readonly float3[] s_arc3 = new float3[3];
        private static readonly float3[] s_arc4 = new float3[4];
        private static readonly float3[] s_arc5 = new float3[5];
        private static readonly float3[] s_arc6 = new float3[6];
        private static readonly float3[] s_arc7 = new float3[7];
        private static readonly float3[] s_willowArch = new float3[WillowBoughSegments + 1];
        private static readonly float3[] s_willowTwig = new float3[WillowTwigSegments + 1];
        private static readonly float3[] s_ballDirs =
        {
            new float3(1f, 0f, 0f), new float3(-1f, 0f, 0f), new float3(0f, 1f, 0f),
            new float3(0f, -1f, 0f), new float3(0f, 0f, 1f), new float3(0f, 0f, -1f),
        };
        private static readonly int[] s_ballFaces = { 0, 2, 4, 4, 2, 1, 1, 2, 5, 5, 2, 0, 0, 4, 3, 4, 1, 3, 1, 5, 3, 5, 0, 3 };
        private static readonly List<int> s_colPicked = new List<int>(16);
        private static readonly List<int> s_colCandidates = new List<int>(20);

        private static readonly Finish s_foliageCelFinish = FoliageCelFinish;
        private static readonly Func<float3, int, Color> s_barkColor = BarkColor;
        private static readonly Func<float3, int, Color> s_birchBark = BirchBark;
        private static readonly Func<float3, int, Color> s_pineBark = PineBark;
        private static readonly Func<float3, int, Color> s_tint085 = static (p, _) => Tint(0.85f, 1f);
        private static readonly Func<float3, int, Color> s_tint090 = static (p, _) => Tint(0.9f, 1f);
        private static readonly Func<float3, int, Color> s_tint090_060 = static (p, _) => Tint(0.9f, 0.6f);
        private static readonly Func<float3, int, Color> s_tint070_020 = static (p, _) => Tint(0.7f, 0.2f);
        private static readonly Func<float3, int, Color> s_mangroveRootColor = static (p, _) => Tint(math.lerp(0.55f, 0.85f, math.saturate(p.y / 0.3f)), 1f);
        private static readonly Func<float3, int, Color> s_reedStemColor = static (p, _) => Tint(math.lerp(0.75f, 1f, math.saturate(p.y / 0.2f)), 1f);
        private static readonly Func<float3, int, Color> s_baobabBarkColor = static (p, k) => Tint(math.lerp(0.78f, 1.05f, math.saturate(p.y / 0.5f)) * (0.95f + 0.05f * math.sin(k * 3f)), 1f);
        private static readonly Func<float3, int, Color> s_treeFernBarkColor = static (p, k) => Tint(math.lerp(0.55f, 0.9f, math.saturate(p.y / 0.7f)) * (((int)math.floor(p.y * 18f) + k) % 2 == 0 ? 1f : 0.85f), 1f);
        private static readonly Func<float3, int, Color> s_palmBarkColor = static (p, _) => Tint(math.lerp(0.62f, 1f, math.saturate(p.y / 0.2f)) * ((((int)math.floor(p.y * 14f)) & 1) == 0 ? 1f : 0.82f), math.saturate(0.35f + p.y / 0.16f));
        private static readonly Finish s_rockFinish = static (_, n, c) =>
        {
            c.a = 1f - math.smoothstep(0.55f, 0.8f, n.y) * c.a;
            return (n, c);
        };
        private static readonly Finish s_archFinish = static (_, n, c) =>
        {
            c.a = 1f - math.smoothstep(0.55f, 0.9f, n.y);
            return (n, c);
        };

        private static void BuildBareBroadleaf(MeshData data, ref Pcg32 rng)
        {
            float3 lean = new float3(Signed(ref rng) * 0.11f, 0f, Signed(ref rng) * 0.11f);
            float trunkH = 0.48f + rng.NextFloat() * 0.18f;
            float3[] spine = TrunkSpine(lean, trunkH, ref rng);
            float3 top = spine[spine.Length - 1];
            Part wood = s_partA;
            wood.Clear();
            float girth = 0.056f + 0.012f * rng.NextFloat();
            Tube(wood, spine, 7, (i, k) => TrunkRadius(girth, i / (float)(spine.Length - 1), k), s_barkColor);
            int ring = 3 + (int)rng.NextUInt(4);
            float turn = rng.NextFloat() * math.PI * 2f;
            float gapAngle = rng.NextFloat() * math.PI * 2f;
            for (int b = 0; b < ring; b++)
            {
                float a = turn + (b + Signed(ref rng) * 0.38f) * math.PI * 2f / ring;
                if (math.cos(a - gapAngle) < -0.78f && ring > 4) a += 0.45f;
                // A low scaffold on the open side counters a steeper, shorter crown on the other.
                float spread = 0.5f + 0.5f * math.cos(a - gapAngle);
                float reach = (0.18f + rng.NextFloat() * 0.14f) * (0.85f + 0.80f * spread);
                float rise = 0.26f + rng.NextFloat() * 0.19f - 0.29f * spread;
                float3 toward = top + new float3(math.cos(a) * reach, rise, math.sin(a) * reach);
                float fork = 0.55f + rng.NextFloat() * 0.40f - 0.19f * spread;
                float3 mid = Limb(wood, spine, fork, toward, 0.026f + rng.NextFloat() * 0.010f, ref rng);
                float split = (b % 2 == 0 ? 1f : -1f) * (0.65f + rng.NextFloat() * 0.76f);
                float3 shoot = mid + new float3(math.cos(a + split) * 0.14f, 0.08f + rng.NextFloat() * 0.16f, math.sin(a + split) * 0.14f);
                Twig(wood, mid, shoot, 0.011f);
                Twig(wood, toward, toward + new float3(math.cos(a - split) * 0.11f, 0.06f + rng.NextFloat() * 0.13f, math.sin(a - split) * 0.11f), 0.008f);
                if (spread > 0.5f)
                    Twig(wood, shoot, shoot + new float3(math.cos(a) * 0.09f, 0.07f, math.sin(a) * 0.09f), 0.006f);
                if (b < 4)
                {
                    float3 outward = toward - top;
                    outward.y = 0f;
                    s_spine3[0] = SpineAt(spine, 0.28f);
                    s_spine3[1] = spine[0] + outward * 0.35f + new float3(0f, 0.08f, 0f);
                    s_spine3[2] = spine[0] + outward * 0.72f;
                    Tube(wood, s_spine3, 5, static (i, _) => 0.040f - 0.014f * i, s_barkColor);
                }
            }

            // Central leader fork reaches full broadleaf height.
            Twig(wood, top - new float3(0f, 0.04f, 0f), top + new float3(Signed(ref rng) * 0.10f, 0.36f + rng.NextFloat() * 0.14f, Signed(ref rng) * 0.10f), 0.020f);
            data.EmitSmooth(wood, 0, null);
        }

        private static void BuildBareBirch(MeshData data, ref Pcg32 rng)
        {
            float3 lean = new float3(Signed(ref rng) * 0.12f, 0f, Signed(ref rng) * 0.12f);
            float h = 0.84f + rng.NextFloat() * 0.15f;
            float3[] spine = ResampleInto(TrunkSpine(lean, h, ref rng), s_spine16);
            Part wood = s_partA;
            wood.Clear();
            float girth = 0.032f + rng.NextFloat() * 0.008f;
            Tube(wood, spine, 7, (i, k) => TrunkRadius(girth, i / (float)(spine.Length - 1), k), s_birchBark);
            float turn = rng.NextFloat() * math.PI * 2f;
            int tiers = 4 + (int)rng.NextUInt(4);
            for (int b = 0; b < tiers; b++)
            {
                float a = turn + b * GoldenAngle + Signed(ref rng) * 0.35f;
                float fork = 0.34f + b * (0.50f / tiers) + Signed(ref rng) * 0.04f;
                float3 from = SpineAt(spine, fork);
                float reach = 0.11f + rng.NextFloat() * 0.09f;
                float rise = 0.16f + rng.NextFloat() * 0.11f;
                // Acute upward-sweeping V-limbs unique to birch.
                float3 tip = from + new float3(math.cos(a) * reach, rise, math.sin(a) * reach);
                float3 joint = math.lerp(from, tip, 0.50f + rng.NextFloat() * 0.15f) + new float3(0f, 0.02f, 0f);
                s_spine3[0] = from;
                s_spine3[1] = joint;
                s_spine3[2] = tip;
                Tube(wood, s_spine3, 5, static (i, _) => i == 0 ? 0.015f : i == 1 ? 0.010f : 0.005f, s_birchBark);
                Twig(wood, joint, tip + new float3(math.cos(a + 0.7f + Signed(ref rng) * 0.5f) * 0.07f, 0.07f + rng.NextFloat() * 0.06f, math.sin(a + 0.7f + Signed(ref rng) * 0.5f) * 0.07f), 0.005f);
            }

            float3 top = spine[spine.Length - 1];
            Twig(wood, top - new float3(0f, 0.05f, 0f), top + new float3(Signed(ref rng) * 0.04f, 0.08f + rng.NextFloat() * 0.06f, Signed(ref rng) * 0.04f), 0.009f);
            data.EmitSmooth(wood, 0, null);
        }

        internal const int WillowBoughSegments = 16;
        internal const int WillowTwigSegments = 12;

        // Share the arch across LODs. The horizontal reach eases into a nearly vertical tip.
        internal static float3 WillowArch(float3 start, float3 shoulder, float rise, float t)
        {
            float angle = t * math.PI;
            float reach = 0.5f * (1f - math.cos(angle)) + 0.08f * math.sin(angle);
            float3 point = math.lerp(start, shoulder, reach);
            point.y = math.lerp(start.y, shoulder.y, t) + rise * math.sin(angle);
            return point;
        }

        private static void BuildBareWillow(MeshData data, ref Pcg32 rng)
        {
            float3 lean = new float3(Signed(ref rng) * 0.09f, 0f, Signed(ref rng) * 0.09f);
            float3[] spine = TrunkSpine(lean, 0.45f + rng.NextFloat() * 0.07f, ref rng);
            float3 top = spine[spine.Length - 1];
            var wood = s_partA;
            wood.Clear();
            float girth = 0.066f + rng.NextFloat() * 0.012f;
            Tube(wood, spine, 8, (i, k) => TrunkRadius(girth, i / (float)(spine.Length - 1), k), s_barkColor);
            int boughs = 5 + (int)rng.NextUInt(4);
            float turn = rng.NextFloat() * math.PI * 2f;
            for (int b = 0; b < boughs; b++)
            {
                float a = turn + (b + Signed(ref rng) * 0.25f) * math.PI * 2f / boughs;
                var dir = new float3(math.cos(a), 0f, math.sin(a));
                float sweepSide = math.cos(a - turn);
                float3 start = SpineAt(spine, 0.61f + rng.NextFloat() * 0.33f);
                float rise = 0.24f + rng.NextFloat() * 0.08f - 0.025f * sweepSide;
                float reach = 0.35f + rng.NextFloat() * 0.08f + 0.10f * sweepSide;
                float3 shoulder = top + dir * reach + new float3(0f, 0.04f + rng.NextFloat() * 0.07f - 0.025f * sweepSide, 0f);
                var arch = s_willowArch;
                for (int i = 0; i < arch.Length; i++)
                    arch[i] = WillowArch(start, shoulder, rise, i / (float)(arch.Length - 1));
                Tube(wood, arch, 5, static (i, _) => math.lerp(0.029f, 0.006f, i / (float)WillowBoughSegments), s_barkColor);

                // Split below the crest so the inner curtain has its own fork and doesn't trace the main limb.
                float3 lateral = Across(a) * (b % 2 == 0 ? 1f : -1f);
                float3 fork = SpineAt(arch, 0.22f + rng.NextFloat() * 0.10f);
                float3 end = fork + lateral * (0.16f + rng.NextFloat() * 0.07f) + dir * (0.11f + rng.NextFloat() * 0.06f);
                end.y = 0.25f + rng.NextFloat() * 0.14f;
                var twig = s_willowTwig;
                for (int i = 0; i < twig.Length; i++)
                    twig[i] = WillowArch(fork, end, 0.16f + rng.NextFloat() * 0.02f, i / (float)(twig.Length - 1));
                Tube(wood, twig, 4, static (i, _) => math.lerp(0.011f, 0.0014f, i / (float)WillowTwigSegments), s_barkColor);
                for (int w = 0; w < 2; w++)
                {
                    float3 root = w == 0 ? SpineAt(arch, 0.65f + rng.NextFloat() * 0.10f) : arch[arch.Length - 1];
                    float3 sweep = w == 0 ? dir * 0.04f - lateral * 0.065f : lateral * 0.022f;
                    float len = root.y - (0.13f + rng.NextFloat() * 0.20f);
                    s_spine4[0] = root;
                    s_spine4[1] = root + sweep * 0.8f - new float3(0f, len * 0.24f, 0f);
                    s_spine4[2] = root + sweep - new float3(0f, len * 0.60f, 0f);
                    s_spine4[3] = root + sweep * 0.9f - new float3(0f, len, 0f);
                    Tube(wood, s_spine4, 3, static (i, _) => 0.0055f * (1f - 0.26f * i), s_barkColor);
                }
            }

            data.EmitSmooth(wood, 0, null);
        }

        private static void BuildBareUmbrella(MeshData data, ref Pcg32 rng)
        {
            float3 lean = new float3(Signed(ref rng) * 0.14f, 0f, Signed(ref rng) * 0.14f);
            float3[] spine = TrunkSpine(lean, 0.64f + rng.NextFloat() * 0.16f, ref rng);
            float3 top = spine[spine.Length - 1];
            var wood = s_partA;
            wood.Clear();
            float girth = 0.044f + rng.NextFloat() * 0.012f;
            Tube(wood, spine, 7, (i, k) => TrunkRadius(girth, i / (float)(spine.Length - 1), k), s_barkColor);
            int ring = 4 + (int)rng.NextUInt(4);
            float turn = rng.NextFloat() * math.PI * 2f;
            for (int b = 0; b < ring; b++)
            {
                float a = turn + (b + Signed(ref rng) * 0.35f) * math.PI * 2f / ring;
                float reach = 0.22f + rng.NextFloat() * 0.14f;
                float3 toward = top + new float3(math.cos(a) * reach, 0.08f + rng.NextFloat() * 0.12f, math.sin(a) * reach);
                Limb(wood, spine, 0.48f + rng.NextFloat() * 0.32f, toward, 0.022f + rng.NextFloat() * 0.006f, ref rng);
            }

            data.EmitSmooth(wood, 0, null);
        }

        // ---- trees ---------------------------------------------------------------------------------------------

        private static void BuildBroadleaf(MeshData data, ref Pcg32 rng)
        {
            float3 lean = new float3(Signed(ref rng) * 0.12f, 0f, Signed(ref rng) * 0.12f);
            float trunkH = 0.56f + rng.NextFloat() * 0.18f;
            float3[] spine = TrunkSpine(lean, trunkH, ref rng);
            float3 top = spine[spine.Length - 1];
            float3 crownShift = new float3(Signed(ref rng) * 0.06f, 0.04f + rng.NextFloat() * 0.06f, Signed(ref rng) * 0.06f);
            float3 crownCentre = top + crownShift;

            // Vary crown style: classic round, lopsided, twin-lobed, or tall tiered.
            int style = (int)rng.NextUInt(4);
            float coreRx = (style == 3 ? 0.18f : 0.26f) + rng.NextFloat() * 0.05f;
            float coreRy = (style == 3 ? 0.29f : style == 2 ? 0.11f : 0.18f) + rng.NextFloat() * 0.05f;
            List<Lobe> lobes = s_lobes;
            lobes.Clear();
            lobes.Add(new Lobe(crownCentre, new float3(coreRx, coreRy, coreRx), 2));
            int ring = 3 + (int)rng.NextUInt(4);
            float turn = rng.NextFloat() * math.PI * 2f;
            float biasA = rng.NextFloat() * math.PI * 2f;
            for (int i = 0; i < ring; i++)
            {
                float a = turn + (i + Signed(ref rng) * 0.36f) * math.PI * 2f / ring;
                float r = 0.15f + rng.NextFloat() * 0.08f;
                float side = math.cos(a - biasA);
                float reach = 0.15f + rng.NextFloat() * 0.10f;
                float dy = -0.09f + rng.NextFloat() * 0.15f;
                if (style == 1)
                {
                    reach *= 1.13f + 0.61f * side;
                    dy -= 0.13f * side;
                }
                else if (style == 2)
                {
                    reach *= 0.72f + 0.91f * math.abs(side);
                    dy = -0.14f + 0.20f * math.abs(side);
                }
                else if (style == 3)
                {
                    reach *= 0.70f;
                    dy += i % 2 == 0 ? 0.13f : -0.11f;
                }
                lobes.Add(new Lobe(top + new float3(math.cos(a) * reach, dy, math.sin(a) * reach),
                    new float3(r, r * (0.70f + rng.NextFloat() * 0.24f), r), 2));
            }

            float apexOffX = style == 2 ? math.cos(biasA) * 0.21f : Signed(ref rng) * 0.08f;
            float apexOffZ = style == 2 ? math.sin(biasA) * 0.21f : Signed(ref rng) * 0.08f;
            lobes.Add(new Lobe(top + new float3(apexOffX, 0.18f + rng.NextFloat() * 0.10f, apexOffZ),
                new float3(0.14f + rng.NextFloat() * 0.05f, 0.12f + rng.NextFloat() * 0.04f, 0.14f + rng.NextFloat() * 0.05f), 2));
            if (style == 2)
            {
                lobes.Add(new Lobe(top + new float3(-apexOffX * 1.3f, 0.11f + rng.NextFloat() * 0.06f, -apexOffZ * 1.3f),
                    new float3(0.14f, 0.11f, 0.14f), 2));
            }

            var wood = s_partA;
            wood.Clear();
            float girth = 0.054f + rng.NextFloat() * 0.018f;
            Tube(wood, spine, 7, (i, k) => TrunkRadius(girth, i / (float)(spine.Length - 1), k), s_barkColor);
            int rootCount = math.min(ring, 5);
            for (int b = 0; b < ring; b++)
            {
                float fork = 0.36f + rng.NextFloat() * 0.44f;
                Limb(wood, spine, fork, lobes[1 + b].Centre, math.max(0.020f, girth * (0.52f - b * 0.03f)), ref rng);
                if (b < rootCount)
                {
                    float3 outward = lobes[1 + b].Centre - top;
                    outward.y = 0f;
                    // Start inside the trunk spine so buttress roots never detach at the ground flare.
                    s_spine3[0] = SpineAt(spine, 0.28f);
                    s_spine3[1] = spine[0] + outward * 0.46f + new float3(0, 0.088f, 0);
                    s_spine3[2] = spine[0] + outward * (0.95f + rng.NextFloat() * 0.25f);
                    Tube(wood, s_spine3, 5, static (i, _) => 0.042f - 0.015f * i, s_barkColor);
                }
            }

            data.EmitSmooth(wood, 0, null);
            EmitCrown(data, lobes, 0.38f, 1.04f, 0.20f, ref rng, includeCore: false);
        }

        private static void BuildUmbrella(MeshData data, ref Pcg32 rng)
        {
            int style = (int)rng.NextUInt(4);
            float3 lean = new float3(Signed(ref rng) * (style == 3 ? 0.18f : 0.11f), 0f, Signed(ref rng) * (style == 3 ? 0.18f : 0.11f));
            float trunkH = 0.64f + rng.NextFloat() * 0.18f;
            float3[] spine = TrunkSpine(lean, trunkH, ref rng);
            float3 top = spine[spine.Length - 1];
            float3 bias = new float3(Signed(ref rng) * 0.08f, 0f, Signed(ref rng) * 0.08f);
            float3 crownCentre = top + new float3(bias.x, 0.06f + rng.NextFloat() * 0.06f, bias.z);

            List<Lobe> lobes = s_lobes;
            lobes.Clear();
            lobes.Add(new Lobe(crownCentre + new float3(0f, 0.03f, 0f), new float3(0.24f + rng.NextFloat() * 0.06f, 0.08f + rng.NextFloat() * 0.04f, 0.24f + rng.NextFloat() * 0.06f), 2));
            int ring = 4 + (int)rng.NextUInt(4);
            float turn = rng.NextFloat() * math.PI * 2f;
            for (int i = 0; i < ring; i++)
            {
                float a = turn + (i + Signed(ref rng) * 0.34f) * math.PI * 2f / ring;
                float r = 0.15f + rng.NextFloat() * 0.07f;
                float reach = 0.19f + rng.NextFloat() * 0.12f;
                // Style 2: stepped double-tier parasol; style 1: wide lopsided single-tier.
                float tierY = style == 2 && (i & 1) == 0 ? 0.12f + rng.NextFloat() * 0.05f : 0.01f + rng.NextFloat() * 0.08f;
                lobes.Add(new Lobe(top + new float3(math.cos(a) * reach, tierY, math.sin(a) * reach),
                    new float3(r, r * (0.38f + rng.NextFloat() * 0.18f), r), 2));
            }

            var wood = s_partA;
            wood.Clear();
            float girth = 0.044f + rng.NextFloat() * 0.014f;
            Tube(wood, spine, 7, (i, k) => TrunkRadius(girth, i / (float)(spine.Length - 1), k), s_barkColor);

            // Style 0: dramatic twin-trunk V-fork rising into offset flat pads.
            if (style == 0)
            {
                float fa = turn + rng.NextFloat() * math.PI;
                float3 sideTip = SpineAt(spine, 0.42f) + new float3(math.cos(fa) * 0.26f, 0.36f + rng.NextFloat() * 0.08f, math.sin(fa) * 0.26f);
                Limb(wood, spine, 0.38f, sideTip, girth * 0.62f, ref rng);
                lobes.Add(new Lobe(sideTip + new float3(0f, 0.03f, 0f), new float3(0.18f, 0.08f, 0.18f), 2));
            }

            for (int b = 1; b < lobes.Count; b++)
            {
                if (style == 0 && b == lobes.Count - 1) continue;
                Limb(wood, spine, 0.46f + rng.NextFloat() * 0.34f, lobes[b].Centre, 0.022f + rng.NextFloat() * 0.010f, ref rng);
            }

            data.EmitSmooth(wood, 0, null);
            EmitCrown(data, lobes, 0.58f, 1.00f, 0.14f, ref rng, includeCore: false);
        }

        private static void BuildConifer(MeshData data, ref Pcg32 rng)
        {
            float3 lean = new float3(Signed(ref rng) * 0.06f, 0f, Signed(ref rng) * 0.06f);
            float trunkH = 0.84f + rng.NextFloat() * 0.12f;
            float3[] spine = TrunkSpine(lean, trunkH, ref rng);
            var wood = s_partA;
            wood.Clear();
            float girth = 0.044f + rng.NextFloat() * 0.012f;
            Tube(wood, spine, 6, (i, k) => TrunkRadius(girth, i / (float)(spine.Length - 1), k), s_barkColor);

            // Real radiating branch whorls + dense layered individual needle-frond blades (zero solid cone skirts).
            int whorls = 7 + (int)rng.NextUInt(3);
            var needles = s_partB;
            needles.Clear();
            float spin = rng.NextFloat() * math.PI * 2f;
            float gapAngle = rng.NextFloat() * math.PI * 2f;
            float profilePow = 0.72f + rng.NextFloat() * 0.34f;
            float baseSpread = 0.32f + rng.NextFloat() * 0.08f;
            float baseY = 0.16f + rng.NextFloat() * 0.08f;

            for (int t = 0; t < whorls; t++)
            {
                float f = t / (float)(whorls - 1);
                float yNorm = math.lerp(baseY, 0.90f, f) + Signed(ref rng) * 0.022f;
                float radius = math.lerp(baseSpread, 0.075f, math.pow(f, profilePow)) * (0.90f + rng.NextFloat() * 0.18f);
                float3 hub = SpineAt(spine, yNorm / trunkH);
                int boughs = math.max(3, (int)math.round(math.lerp(7.5f, 3.5f, f)) + (int)rng.NextUInt(2) - 1);
                float toneBase = math.lerp(0.70f, 1.04f, f);

                for (int b = 0; b < boughs; b++)
                {
                    float a = spin + t * GoldenAngle + (b + Signed(ref rng) * 0.34f) * math.PI * 2f / boughs;
                    // Asymmetric window skips an occasional lower/mid bough on fuller whorls.
                    if (t < whorls - 2 && boughs >= 6 && math.cos(a - gapAngle - f * 2.1f) < -0.82f && rng.NextFloat() < 0.5f)
                    {
                        continue;
                    }

                    float bLen = radius * (0.76f + rng.NextFloat() * 0.42f);
                    float droop = math.lerp(0.32f, -0.30f, f) + Signed(ref rng) * 0.10f;
                    var outDir = new float3(math.cos(a), 0f, math.sin(a));
                    float3 mid = hub + outDir * (bLen * 0.54f) + new float3(0f, -bLen * droop * 0.40f + 0.01f, 0f);
                    float3 tip = hub + outDir * bLen + new float3(0f, -bLen * droop + 0.025f, 0f);
                    s_spine3[0] = hub;
                    s_spine3[1] = mid;
                    s_spine3[2] = tip;
                    Tube(wood, s_spine3, 4,
                        (i, _) => math.max(0.004f, girth * math.lerp(0.42f, 0.16f, f) * (1f - 0.30f * i)), s_barkColor);

                    float phase = rng.NextFloat();
                    int pairs = t < whorls - 2 ? 4 : 3;
                    for (int p = 0; p < pairs; p++)
                    {
                        float u = math.lerp(0.18f, 0.96f, p / (float)math.max(1, pairs - 1));
                        float3 anchor = u < 0.5f ? math.lerp(hub, mid, u * 2f) : math.lerp(mid, tip, (u - 0.5f) * 2f);
                        float fanLen = math.lerp(0.13f, 0.065f, f) * (1.14f - 0.30f * u) * (0.86f + rng.NextFloat() * 0.28f);
                        float breadth = 0.25f + rng.NextFloat() * 0.09f;
                        float pitch = -0.34f + f * 0.48f + Signed(ref rng) * 0.24f;
                        float dAlpha = math.lerp(0.92f, 0.42f, math.saturate(u * 0.65f + f * 0.35f));

                        // Paired flanking needle sprays + alternating top shoot.
                        CrownBlade(needles, anchor, a + 0.72f + Signed(ref rng) * 0.22f, fanLen, pitch, breadth,
                            toneBase * (0.94f + rng.NextFloat() * 0.14f), phase, Signed(ref rng) * 0.45f, dAlpha);
                        CrownBlade(needles, anchor, a - 0.72f + Signed(ref rng) * 0.22f, fanLen, pitch, breadth,
                            toneBase * (0.94f + rng.NextFloat() * 0.14f), phase, Signed(ref rng) * 0.45f, dAlpha);
                        if ((p & 1) == 0)
                        {
                            CrownBlade(needles, anchor, a + Signed(ref rng) * 0.30f, fanLen * 0.92f, pitch + 0.30f,
                                breadth * 0.95f, toneBase * 1.04f, phase, Signed(ref rng) * 0.55f, math.max(0.40f, dAlpha - 0.12f));
                        }
                    }

                    // Terminal needle spray projecting beyond the wood bough tip.
                    CrownBlade(needles, tip, a + Signed(ref rng) * 0.20f, math.lerp(0.12f, 0.065f, f),
                        -droop * 0.5f + 0.10f, 0.28f, toneBase * 1.08f, phase, Signed(ref rng) * 0.4f, 0.42f);
                }
            }

            // Dense leader spire tuft sheathing the trunk tip so no bare stick pokes out.
            float3 top = spine[spine.Length - 1];
            for (int k = 0; k < 7; k++)
            {
                float a = spin + k * math.PI * 2f / 7f + Signed(ref rng) * 0.2f;
                float yOff = k == 0 ? 0.01f : -0.06f + (k % 3) * 0.025f;
                CrownBlade(needles, top + new float3(0f, yOff, 0f), a, k == 0 ? 0.11f : 0.095f,
                    k == 0 ? 1.35f : 0.85f + rng.NextFloat() * 0.35f, 0.29f, 1.08f, rng.NextFloat(), Signed(ref rng) * 0.4f, 0.42f);
            }

            data.EmitSmooth(wood, 0, null);
            float3 crownAxis = spine[spine.Length - 1] - spine[0];
            data.EmitSmooth(needles, 1, (p, n, c) =>
            {
                float t = math.saturate((p.y - baseY) / math.max(0.2f, trunkH - baseY));
                float3 axisPt = spine[0] + crownAxis * math.clamp(p.y / math.max(0.2f, trunkH), 0.1f, 0.95f);
                float3 radial = math.normalizesafe(new float3(p.x - axisPt.x, 0.38f + 0.32f * t, p.z - axisPt.z), new float3(0f, 1f, 0f));
                float3 blended = math.normalizesafe(math.lerp(n, radial, 0.48f), radial);
                return FoliageCelFinish(p, blended, c);
            });
        }

        // Replace closed Skirt cones with branching whorls / layered needle sprays in Conifer, Cypress and Krummholz.
        private static void BuildBirch(MeshData data, ref Pcg32 rng)
        {
            float3 lean = new float3(Signed(ref rng) * 0.13f, 0f, Signed(ref rng) * 0.13f);
            float h = 0.76f + rng.NextFloat() * 0.14f;
            // Finer rings than other trunks: the dark bands are vertex colours and need rows to sit on.
            float3[] spine = ResampleInto(TrunkSpine(lean, h, ref rng), s_spine16);
            float3 top = spine[spine.Length - 1];
            List<Lobe> lobes = s_lobes;
            lobes.Clear();
            lobes.Add(new Lobe(top + new float3(Signed(ref rng) * 0.04f, -0.02f, Signed(ref rng) * 0.04f), new float3(0.13f + rng.NextFloat() * 0.04f, 0.20f + rng.NextFloat() * 0.06f, 0.13f + rng.NextFloat() * 0.04f), 2));
            float turn = rng.NextFloat() * math.PI * 2f;
            int tiers = 3 + (int)rng.NextUInt(3);
            var forks = new float[tiers];
            for (int i = 0; i < tiers; i++)
            {
                float a = turn + i * GoldenAngle + Signed(ref rng) * 0.35f;
                forks[i] = 0.36f + i * (0.42f / tiers) + Signed(ref rng) * 0.04f;
                float r = 0.09f + rng.NextFloat() * 0.045f;
                float reach = 0.08f + rng.NextFloat() * 0.06f;
                // Sharper upward V-fork silhouette distinguishing birch from rounded broadleaf.
                lobes.Add(new Lobe(SpineAt(spine, forks[i] + 0.12f) + new float3(math.cos(a) * reach, 0.05f + rng.NextFloat() * 0.05f, math.sin(a) * reach),
                    new float3(r, r * (0.82f + rng.NextFloat() * 0.22f), r), 2));
            }

            var wood = s_partA;
            wood.Clear();
            float girth = 0.034f + rng.NextFloat() * 0.010f;
            Tube(wood, spine, 7, (i, k) => TrunkRadius(girth, i / (float)(spine.Length - 1), k), s_birchBark);
            for (int b = 0; b < tiers; b++)
            {
                Limb(wood, spine, forks[b], lobes[b + 1].Centre, 0.014f + rng.NextFloat() * 0.006f, ref rng);
            }

            data.EmitSmooth(wood, 0, null);
            EmitCrown(data, lobes, 0.34f, 1.06f, 0.22f, ref rng, includeCore: false);
        }

        // Chalk-white bark: the material colour is pale, and these tones lay the dark lenticel dashes and the
        // blackened, fissured foot over it.
        private static Color BirchBark(float3 p, int side)
        {
            float row = p.y * 19f;
            float dash = math.frac(row + math.sin(side * 2.3f) * 0.4f);
            bool mark = dash < 0.22f && ((int)math.floor(row) + side) % 3 != 0;
            float tone = (mark ? 0.32f : 1f) * math.lerp(0.38f, 1f, math.saturate((p.y - 0.02f) / 0.16f));
            return Tint(tone, math.saturate(0.35f + p.y / 0.16f));
        }

        private static float3[] ResampleInto(float3[] spine, float3[] dst)
        {
            int rings = dst.Length;
            for (int i = 0; i < rings; i++)
            {
                dst[i] = SpineAt(spine, i / (float)(rings - 1));
            }

            return dst;
        }

        private static void BuildWillow(MeshData data, ref Pcg32 rng)
        {
            float3 lean = new float3(Signed(ref rng) * 0.11f, 0f, Signed(ref rng) * 0.11f);
            float trunkH = 0.45f + rng.NextFloat() * 0.11f;
            float3[] spine = TrunkSpine(lean, trunkH, ref rng);
            float3 top = spine[spine.Length - 1];
            List<Lobe> lobes = s_lobes;
            lobes.Clear();
            lobes.Add(new Lobe(top + new float3(Signed(ref rng) * 0.04f, 0.18f + rng.NextFloat() * 0.05f, Signed(ref rng) * 0.04f), new float3(0.28f + rng.NextFloat() * 0.05f, 0.14f + rng.NextFloat() * 0.04f, 0.28f + rng.NextFloat() * 0.05f), 2));
            int ring = 5 + (int)rng.NextUInt(4);
            float turn = rng.NextFloat() * math.PI * 2f;
            for (int i = 0; i < ring; i++)
            {
                float a = turn + (i + Signed(ref rng) * 0.30f) * math.PI * 2f / ring;
                float r = 0.14f + rng.NextFloat() * 0.05f;
                float reach = 0.24f + rng.NextFloat() * 0.08f;
                lobes.Add(new Lobe(top + new float3(math.cos(a) * reach, 0.06f + rng.NextFloat() * 0.09f, math.sin(a) * reach),
                    new float3(r, r * 0.56f, r), 2));
            }

            var wood = s_partA;
            wood.Clear();
            float girth = 0.068f + rng.NextFloat() * 0.015f;
            Tube(wood, spine, 8, (i, k) => TrunkRadius(girth, i / (float)(spine.Length - 1), k), s_barkColor);
            for (int b = 1; b < lobes.Count; b++)
            {
                Limb(wood, spine, 0.70f + rng.NextFloat() * 0.18f, lobes[b].Centre, 0.028f + rng.NextFloat() * 0.008f, ref rng);
            }

            data.EmitSmooth(wood, 0, null);
            EmitCrown(data, lobes, 0.44f, 0.88f, 0.12f, ref rng, includeCore: false);

            // Strands hang from the wide overarching dome down toward y ~ 0.12..0.38; uneven lengths break uniformity.
            var strands = s_partB;
            strands.Clear();
            int count = 30 + (int)rng.NextUInt(16);
            float biasA = rng.NextFloat() * math.PI * 2f;
            float3[] hang = s_spine5;
            for (int s = 0; s < count; s++)
            {
                float a = turn + s * GoldenAngle + Signed(ref rng) * 0.16f;
                float rim = 0.20f + rng.NextFloat() * 0.20f;
                float3 root = top + new float3(math.cos(a) * rim, 0.07f + rng.NextFloat() * 0.09f, math.sin(a) * rim);
                float asym = 0.82f + 0.26f * math.sin(a - biasA);
                float length = (0.30f + rng.NextFloat() * 0.28f) * asym;
                var outward = new float3(math.cos(a), 0f, math.sin(a));
                for (int i = 0; i < hang.Length; i++)
                {
                    float t = i / (float)(hang.Length - 1);
                    float curl = (0.025f + 0.025f * rng.NextFloat()) * math.sin(a * 3f + t * 4f) * t;
                    hang[i] = root + outward * (0.06f * math.sin(t * math.PI * 0.5f))
                        + Across(a) * curl - new float3(0f, length * t, 0f);
                }

                float tone = 0.83f + rng.NextFloat() * 0.24f;
                float phase = rng.NextFloat();
                BladeWillowStrand(strands, hang, Across(a), 0.0045f, phase, tone);
                int nodes = (int)math.ceil(length / 0.055f);
                for (int j = 0; j < nodes; j++)
                {
                    float t = (j + 0.35f) / nodes;
                    float bearing = a + ((j & 1) == 0 ? 1.12f : -1.12f) + phase * 0.56f;
                    CrownBlade(strands, SpineAt(hang, t), bearing, 0.055f - 0.024f * t,
                        -1.24f - t, 0.29f, tone * (0.82f + t * 0.29f), phase);
                }
            }

            data.EmitFaceted(strands, 1, FacetCos, null);
        }

        private static void BuildPine(MeshData data, ref Pcg32 rng)
        {
            float3 lean = new float3(Signed(ref rng) * 0.16f, 0f, Signed(ref rng) * 0.16f);
            float h = 0.82f + rng.NextFloat() * 0.16f;
            float3[] spine = TrunkSpine(lean, h, ref rng);
            var wood = s_partA;
            wood.Clear();
            float girth = 0.038f + rng.NextFloat() * 0.012f;
            Tube(wood, spine, 7, (i, k) => TrunkRadius(girth, i / (float)(spine.Length - 1), k), s_pineBark);
            float3 top = spine[spine.Length - 1];
            List<Lobe> lobes = s_lobes;
            lobes.Clear();
            lobes.Add(new Lobe(top + new float3(Signed(ref rng) * 0.04f, 0.02f, Signed(ref rng) * 0.04f), new float3(0.14f + rng.NextFloat() * 0.04f, 0.06f + rng.NextFloat() * 0.02f, 0.14f + rng.NextFloat() * 0.04f), 2));
            int pads = 4 + (int)rng.NextUInt(4);
            float turn = rng.NextFloat() * math.PI * 2f;
            float windA = rng.NextFloat() * math.PI * 2f;
            for (int i = 0; i < pads; i++)
            {
                float t = 0.54f + rng.NextFloat() * 0.38f;
                float a = turn + i * GoldenAngle + Signed(ref rng) * 0.35f;
                float reach = (0.13f + rng.NextFloat() * 0.15f) * (1f + 0.22f * math.cos(a - windA));
                float3 hub = SpineAt(spine, t);
                float r = 0.13f + rng.NextFloat() * 0.09f;
                float3 centre = hub + new float3(math.cos(a) * reach, 0.03f + rng.NextFloat() * 0.06f, math.sin(a) * reach);
                s_spine3[0] = hub;
                s_spine3[1] = math.lerp(hub, centre, 0.55f) + new float3(0f, 0.03f, 0f);
                s_spine3[2] = centre - new float3(0f, 0.03f, 0f);
                Tube(wood, s_spine3, 4, static (j, _) => 0.016f * math.lerp(1f, 0.5f, j * 0.5f), s_tint085);
                lobes.Add(new Lobe(centre, new float3(r, r * (0.32f + rng.NextFloat() * 0.14f), r), 2));
            }

            data.EmitSmooth(wood, 0, null);
            EmitCrown(data, lobes, 0.50f, 1.02f, 0.14f, ref rng, 0.12f, includeCore: false);
        }

        // Grey-brown and furrowed low on the trunk, thin orange plates higher up.
        private static Color PineBark(float3 p, int side)
        {
            Color c = BarkColor(p, side);
            float upper = math.smoothstep(0.35f, 0.7f, p.y);
            c.r *= 1f + 0.35f * upper;
            c.g *= 1f + 0.05f * upper;
            c.b *= 1f - 0.15f * upper;
            return c;
        }

        private static void BuildPalm(MeshData data, ref Pcg32 rng)
        {
            float bendA = rng.NextFloat() * math.PI * 2f;
            float bend = 0.10f + rng.NextFloat() * 0.20f;
            float trunkH = 0.78f + rng.NextFloat() * 0.16f;
            var away = new float3(math.cos(bendA), 0f, math.sin(bendA));
            const int rings = 15;
            var spine = s_spine15;
            for (int i = 0; i < rings; i++)
            {
                float t = i / (float)(rings - 1);
                spine[i] = away * (bend * t * t) + new float3(0f, -0.05f + t * trunkH, 0f);
            }

            var wood = s_partA;
            wood.Clear();
            // Leaf-scar rings: every other ring of the fine spine bulges and darkens a little.
            Tube(wood, spine, 8,
                static (i, k) => 0.045f * (1f + 0.6f * math.exp(-i / (float)(rings - 1) * 10f)) *
                          math.lerp(1f, 0.72f, i / (float)(rings - 1)) * ((i & 1) == 0 ? 1.06f : 1f),
                s_palmBarkColor);
            data.EmitSmooth(wood, 0, null);

            float3 top = spine[rings - 1];
            var fronds = s_partB;
            fronds.Clear();
            int count = 7 + (int)rng.NextUInt(8);
            float turn = rng.NextFloat() * math.PI * 2f;
            for (int f = 0; f < count; f++)
            {
                float a = turn + (f + Signed(ref rng) * 0.30f) * math.PI * 2f / count;
                float length = 0.34f + rng.NextFloat() * 0.18f;
                float3[] rib = ArcInto(s_arc7, top, a, length, 0.20f + rng.NextFloat() * 0.45f, 0.80f + rng.NextFloat() * 0.45f);
                float phase = rng.NextFloat();
                float tone = 0.86f + rng.NextFloat() * 0.20f;
                BladeLinear(fronds, rib, Across(a), 0.03f, phase, tone, 0.85f, 1.05f, 0f);
                for (int j = 1; j < rib.Length - 1; j++)
                {
                    float u = j / (float)(rib.Length - 1);
                    float leaflet = 0.13f * (1f - 0.58f * u);
                    CrownBlade(fronds, rib[j], a + 1.15f + Signed(ref rng) * 0.12f, leaflet, -0.55f + Signed(ref rng) * 0.15f, 0.16f, tone, phase);
                    CrownBlade(fronds, rib[j], a - 1.15f + Signed(ref rng) * 0.12f, leaflet, -0.55f + Signed(ref rng) * 0.15f, 0.16f, tone, phase);
                }
            }

            data.EmitFaceted(fronds, 1, FacetCos, s_foliageCelFinish);
        }

        private static float3[] TrunkSpine(float3 lean, float height, ref Pcg32 rng)
        {
            const int rings = 7;
            var spine = s_spine7;
            float wobble = Signed(ref rng) * 0.025f;
            for (int i = 0; i < rings; i++)
            {
                float t = i / (float)(rings - 1);
                // Starts below the ground: the item is sunk 0.1 m, and a slope must never show under the root flare.
                spine[i] = lean * (t * t) + new float3(wobble * math.sin(t * math.PI), -0.05f + t * (height + 0.05f),
                    -wobble * math.sin(t * math.PI * 1.5f));
            }

            return spine;
        }

        private static float3 SpineAt(float3[] spine, float t)
        {
            float x = math.saturate(t) * (spine.Length - 1);
            int i = math.min((int)x, spine.Length - 2);
            return math.lerp(spine[i], spine[i + 1], x - i);
        }

        // Root flare with three buttress lobes at the ground, tapering to under half at the top.
        private static float TrunkRadius(float radius, float t, int side)
        {
            float flare = math.exp(-t * 9f);
            float lobes = 0.5f + 0.5f * math.sin(side * 2.7f + 0.6f);
            return radius * (1f + flare * (0.55f + 0.6f * lobes)) * math.lerp(1f, 0.42f, t);
        }

        private static Color BarkColor(float3 p, int side)
        {
            // Vertical furrows + secondary ridge noise, darkened at the root contact and slightly near limb-fork bands.
            float h = math.saturate(p.y);
            float furrow = 0.065f * math.sin(side * 2.1f + p.y * 4.0f) + 0.035f * math.sin(side * 5.0f - p.y * 11.0f);
            float forkBand = 1f - 0.09f * math.exp(-math.pow((h - 0.48f) * 9.5f, 2f))
                                - 0.06f * math.exp(-math.pow((h - 0.68f) * 10.5f, 2f));
            float baseShade = math.lerp(0.62f, 1.0f, math.saturate((p.y + 0.02f) / 0.22f));
            float tone = baseShade * forkBand * (1f + furrow);
            // Slight warm/cool split between ridge crests and shaded furrows so bark is never pure greyscale.
            float warm = math.saturate(0.5f + furrow * 5f);
            float r = tone * math.lerp(0.94f, 1.06f, warm);
            float g = tone * math.lerp(0.95f, 1.01f, warm);
            float b = tone * math.lerp(1.06f, 0.90f, warm);
            // Root-flare moss/ground accent creeps higher on damp buttress pockets (lower alpha = more _Accent).
            float accentFree = math.saturate(0.14f + (p.y + 0.02f) / 0.24f + 0.08f * math.sin(side * 2.7f + p.y * 6f));
            return new Color(r, g, b, accentFree);
        }

        private static float3 Limb(Part wood, float3[] spine, float t, float3 toward, float radius, ref Pcg32 rng)
        {
            float3 from = SpineAt(spine, t);
            float3 reach = toward - from;
            float3 horiz = new float3(reach.x, 0f, reach.z);
            float3 horizDir = math.normalizesafe(horiz, new float3(1f, 0f, 0f));
            float3 side = new float3(-reach.z, 0, reach.x);
            float bend = Signed(ref rng) * 0.85f;
            float droop = rng.NextFloat() * 0.06f;
            float3 collar = from + horizDir * math.min(radius * 0.85f, math.length(horiz) * 0.14f);
            float3 elbow = from + reach * (0.36f + rng.NextFloat() * 0.14f) + side * (0.28f * bend);
            elbow.y -= math.min(droop, math.length(side) * 0.24f);
            float3 fork = from + reach * (0.64f + rng.NextFloat() * 0.14f) + side * (0.12f * bend);
            // Embed limb start slightly inside the trunk spine and flare a branch collar at the exit to prevent seams.
            s_spine5[0] = from - horizDir * (radius * 0.5f) - new float3(0f, 0.015f, 0f);
            s_spine5[1] = collar;
            s_spine5[2] = elbow;
            s_spine5[3] = fork;
            s_spine5[4] = toward;
            Tube(wood, s_spine5, 5, (i, _) => i switch
            {
                0 => radius * 0.78f,
                1 => radius * 1.00f,
                2 => radius * 0.80f,
                3 => radius * 0.54f,
                _ => radius * 0.28f,
            }, (p, k) =>
            {
                Color c = BarkColor(p, k);
                // Slightly darken bark at the trunk-limb collar crease for natural knot definition.
                float seam = math.saturate(math.length(p - from) / math.max(radius * 2.4f, 0.04f));
                float knot = math.lerp(0.76f, 1.0f, seam);
                c.r *= knot;
                c.g *= knot;
                c.b *= knot;
                return c;
            });
            // Randomized 1..3 secondary forks starting slightly inside their parent segment.
            int subCount = 1 + (int)rng.NextUInt(3);
            for (int s = 0; s < subCount; s++)
            {
                float u = 0.28f + 0.52f * rng.NextFloat();
                float3 anchor = u < 0.5f ? math.lerp(elbow, collar, 0.14f) : math.lerp(fork, elbow, 0.12f);
                float sideSign = (s & 1) == 0 ? 1f : -1f;
                float3 lat = side * (sideSign * (0.24f + rng.NextFloat() * 0.24f));
                float3 lift = new float3(0f, 0.02f + rng.NextFloat() * 0.09f, 0f);
                float3 spur = anchor + reach * (0.16f + rng.NextFloat() * 0.18f) + lat + lift;
                if (s == 0)
                {
                    s_spine3[0] = anchor;
                    s_spine3[1] = math.lerp(anchor, spur, 0.55f);
                    s_spine3[2] = spur;
                    Tube(wood, s_spine3, 4, (i, _) => i == 0 ? radius * 0.58f : radius * (0.48f - (i - 1) * 0.18f), s_barkColor);
                }
                else
                {
                    Twig(wood, anchor, spur, radius * (0.28f + rng.NextFloat() * 0.10f));
                }
            }

            return fork;
        }

        // A closed tube along `spine`, ending in a point. Sway weight grows with height² so roots stay planted.
        private static void Tube(Part part, float3[] spine, int sides, Func<int, int, float> radius, Func<float3, int, Color> color,
            float sway = 1f)
        {
            int first = part.P.Count;
            float3 reference = new float3(1f, 0f, 0f);
            // Limbs can run along X; any axis not parallel to the tangent gives a stable frame. Chosen once per tube:
            // switching axis between two rings turns the frame a quarter and twists the faces between them inside out.
            float3 axis = reference;
            for (int i = 0; i < spine.Length; i++)
            {
                float3 t = math.normalize(spine[math.min(i + 1, spine.Length - 1)] - spine[math.max(i - 1, 0)]);
                if (math.abs(math.dot(t, reference)) > 0.9f)
                {
                    axis = new float3(0f, 0f, 1f);
                }
            }

            for (int i = 0; i < spine.Length; i++)
            {
                float3 tangent = math.normalize(spine[math.min(i + 1, spine.Length - 1)] - spine[math.max(i - 1, 0)]);
                float3 side = math.normalize(math.cross(tangent, axis));
                float3 forward = math.cross(side, tangent);
                for (int k = 0; k < sides; k++)
                {
                    float a = k * math.PI * 2f / sides;
                    float3 p = spine[i] + (side * math.cos(a) + forward * math.sin(a)) * radius(i, k);
                    part.Add(p, color(p, k), new float2(WoodSway(p.y, math.length(p.xz)) * sway, 0f));
                }
            }

            for (int i = 0; i < spine.Length - 1; i++)
            {
                float3 inside = (spine[i] + spine[i + 1]) * 0.5f;
                for (int k = 0; k < sides; k++)
                {
                    int a = first + i * sides + k;
                    int b = first + i * sides + (k + 1) % sides;
                    part.Tri(a, b, a + sides, inside);
                    part.Tri(b, b + sides, a + sides, inside);
                }
            }

            float3 last = spine[spine.Length - 1];
            float3 tipDir = math.normalize(last - spine[spine.Length - 2]);
            int tip = part.Add(last + tipDir * 0.02f, color(last, 0), new float2(WoodSway(last.y, math.length(last.xz)) * sway, 0f));
            int ring = first + (spine.Length - 1) * sides;
            for (int k = 0; k < sides; k++)
            {
                part.Tri(ring + k, ring + (k + 1) % sides, tip, last - tipDir * 0.05f);
            }
        }

        // V21: Strictly lock roots at y <= 0; twigs and leaves share the same base bend weight so junctions never detach.
        private static float WoodSway(float y, float radial = 0f) =>
            y <= 0f ? 0f : math.saturate(y) * math.saturate(y) + 0.28f * radial * math.saturate(y);

        private static float2 Wind(float y, float radial, float phase) =>
            new float2(y <= 0f ? 0f : math.saturate(y) * math.saturate(y) + 0.6f * radial * math.saturate(y), phase);

        // Sample the crown envelope in equal-area bands with deliberate gap windows so sky and inner branches read
        // through negative space instead of solid spherical shells.
        private static void EmitCrown(MeshData data, List<Lobe> lobes, float bottomY, float topY,
            float bump, ref Pcg32 rng, float widthRatio = 0.31f, bool includeCore = false)
        {
            _ = includeCore;
            var leaves = s_crownLeaves;
            var twigs = s_crownTwigs;
            leaves.Clear();
            twigs.Clear();
            float3 fork = lobes[0].Centre - new float3(0f, lobes[0].Radii.y * 0.56f, 0f);
            float heightSpan = math.max(topY - bottomY, 0.01f);
            for (int li = 0; li < lobes.Count; li++)
            {
                Lobe lobe = lobes[li];
                Twig(twigs, fork, lobe.Centre, lobe.Radii.x * 0.047f);
                float turn = rng.NextFloat() * math.PI * 2f;

                // Inner shaded leaf-blade tufts replace solid Blob cores so zero spherical shells exist inside any crown.
                if (lobe.Detail >= 2 && lobe.Radii.x >= 0.15f)
                {
                    int innerCount = 8 + (int)rng.NextUInt(4);
                    for (int k = 0; k < innerCount; k++)
                    {
                        float ia = turn + k * GoldenAngle + Signed(ref rng) * 0.30f;
                        float iy = Signed(ref rng) * 0.45f;
                        float ir = 0.16f + rng.NextFloat() * 0.24f;
                        float3 root = lobe.Centre + lobe.Radii * new float3(math.cos(ia) * ir, iy, math.sin(ia) * ir);
                        float iLen = lobe.Radii.x * (0.48f + rng.NextFloat() * 0.22f);
                        float iAlpha = 0.86f + rng.NextFloat() * 0.09f;
                        CrownBlade(leaves, root, ia + Signed(ref rng) * 0.4f, iLen, iy * 0.4f + Signed(ref rng) * 0.25f,
                            widthRatio * 1.18f, 0.70f + rng.NextFloat() * 0.14f, rng.NextFloat(), Signed(ref rng) * 0.85f, iAlpha);
                    }
                }

                int shoots = lobe.Detail * 8;
                int exposedBudget = lobe.Detail >= 2 ? (li == 0 ? 3 : 2) : 1;
                int exposedUsed = 0;
                float gapAngle = turn + rng.NextFloat() * math.PI * 2f;
                for (int i = 0; i < shoots; i++)
                {
                    float y = 1f - 2f * (i + 0.5f) / shoots;
                    float a = turn + GoldenAngle * i + Signed(ref rng) * 0.26f;
                    // Low-frequency angular/vertical gap mask skips ~22% of slots to break radial spokes.
                    float gapWave = math.sin(a * 2f - gapAngle) * 0.65f + math.cos(y * 3.1f + gapAngle * 0.7f) * 0.35f;
                    if (gapWave < -0.52f)
                    {
                        continue;
                    }

                    float r = math.sqrt(1f - y * y);
                    float3 shell = new float3(r * math.cos(a), y < 0f ? y * 0.62f : y, r * math.sin(a));
                    // Irregular reach (0.72..1.16) clusters shoots into organic branch-tip tufts.
                    float tuftBias = 0.94f + 0.22f * math.clamp(gapWave, -1f, 1f) + bump * 0.68f * Signed(ref rng);
                    float reachScale = math.clamp(tuftBias, 0.72f, 1.16f);
                    float3 shoot = lobe.Radii * shell * reachScale;

                    bool protrude = exposedUsed < exposedBudget && y > 0.22f && reachScale > 0.96f;
                    if (protrude)
                    {
                        exposedUsed++;
                        Twig(twigs, lobe.Centre, lobe.Centre + shoot * 1.06f, lobe.Radii.x * 0.022f);
                    }
                    else
                    {
                        Twig(twigs, lobe.Centre, lobe.Centre + shoot * 0.96f, lobe.Radii.x * 0.024f);
                    }

                    float phase = rng.NextFloat();
                    // Keep neighbouring leaves on one arch, with a lighter, narrower terminal leaf.
                    float arch = (phase - 0.5f) * 0.53f + y * 0.16f;
                    // Cluster 7 blades toward the branch tip (0.38..1.02) with varied pitch and roll.
                    for (int j = 0; j < 7; j++)
                    {
                        float jt = j / 6f;
                        float u = math.lerp(0.38f, 1.00f, jt * jt * 0.35f + jt * 0.65f) + Signed(ref rng) * 0.04f;
                        u = math.clamp(u, 0.32f, protrude ? 0.90f : 1.04f);
                        float3 root = lobe.Centre + shoot * u;
                        float bearing = a + ((j & 1) == 0 ? 1f : -1f) * (0.94f - 0.36f * u) + Signed(ref rng) * 0.28f;
                        float length = lobe.Radii.x * (0.58f - u * 0.16f + Signed(ref rng) * 0.09f);
                        float heightT = math.saturate((root.y - bottomY) / heightSpan);
                        float tone = math.lerp(0.72f, 1.06f, heightT);
                        float breadth = widthRatio * (1.44f - 0.36f * u) * ((j & 1) == 0 ? 1.06f : 0.74f);
                        float pitch = y * 0.48f - u * 0.36f + Signed(ref rng) * 0.26f;
                        pitch += arch * u + 0.18f * (1f - jt) - 0.12f * jt * jt;
                        if (j == 6)
                        {
                            bearing = a + (bearing - a) * 0.35f;
                            breadth *= 0.78f;
                            length *= 1.14f;
                            tone *= 1.04f;
                        }
                        float roll = Signed(ref rng) * 0.92f;
                        float depthAlpha = math.lerp(0.92f, 0.40f, math.saturate(u * 0.65f + heightT * 0.35f));
                        CrownBlade(leaves, root, bearing, length, pitch, breadth, tone, phase, roll, depthAlpha);
                    }
                }
            }
            data.EmitSmooth(twigs, 0, null);
            int lobeCount = lobes.Count;
            if (s_lobeCentres.Length < lobeCount)
            {
                s_lobeCentres = new float3[lobeCount];
                s_lobeInvRadii = new float3[lobeCount];
            }
            for (int li = 0; li < lobeCount; li++)
            {
                s_lobeCentres[li] = lobes[li].Centre;
                s_lobeInvRadii[li] = math.max(lobes[li].Radii, new float3(1e-3f));
            }
            // PA-01 v2 (P0): Spherical canopy normal transfer + cool/warm cel AO; softened to 0.62 so clusters keep crisp cel planes.
            data.EmitSmoothCrown(leaves, 1, lobeCount, s_lobeCentres, s_lobeInvRadii);
        }

        private static void Twig(Part wood, float3 start, float3 end, float radius)
        {
            // Narrow shoots vanish between samples when their tapered ends turn edge-on.
            float tip = math.min(radius * 0.72f, math.max(radius * 0.35f, 0.0024f));
            const int sides = 3;
            int first = wood.P.Count;
            float3 tangent = math.normalize(end - start);
            float3 axis = new float3(1f, 0f, 0f);
            if (math.abs(math.dot(tangent, axis)) > 0.9f)
            {
                axis = new float3(0f, 0f, 1f);
            }

            float3 side = math.normalize(math.cross(tangent, axis));
            float3 forward = math.cross(side, tangent);
            for (int i = 0; i < 2; i++)
            {
                float3 ringCentre = i == 0 ? start : end;
                float r = i == 0 ? radius : tip;
                for (int k = 0; k < sides; k++)
                {
                    float a = k * math.PI * 2f / sides;
                    float3 p = ringCentre + (side * math.cos(a) + forward * math.sin(a)) * r;
                    wood.Add(p, BarkColor(p, k), new float2(WoodSway(p.y, math.length(p.xz)) * 1f, 0f));
                }
            }

            float3 inside = (start + end) * 0.5f;
            for (int k = 0; k < sides; k++)
            {
                int a = first + k;
                int b = first + (k + 1) % sides;
                wood.Tri(a, b, a + sides, inside);
                wood.Tri(b, b + sides, a + sides, inside);
            }

            float3 tipDir = math.normalize(end - start);
            int tipIdx = wood.Add(end + tipDir * 0.02f, BarkColor(end, 0), new float2(WoodSway(end.y, math.length(end.xz)) * 1f, 0f));
            int ring = first + sides;
            float3 tipInside = end - tipDir * 0.05f;
            for (int k = 0; k < sides; k++)
            {
                wood.Tri(ring + k, ring + (k + 1) % sides, tipIdx, tipInside);
            }
        }

        // Rounded shoulders and tapered tips share the same silhouette in the colour and shadow passes.
        private static void CrownBlade(Part part, float3 root, float angle, float length, float droop,
            float widthRatio, float tone, float phase, float roll = 0f, float depthAlpha = -1f)
        {
            float3 axis = new float3(math.cos(angle), droop, math.sin(angle)) * length;
            float3 wideBase = Across(angle);
            if (math.abs(roll) > 1e-4f)
            {
                float3 axisDir = math.normalizesafe(axis, new float3(1f, 0f, 0f));
                quaternion qRoll = quaternion.AxisAngle(axisDir, roll);
                wideBase = math.mul(qRoll, wideBase);
            }

            float3 normal = math.normalize(math.cross(wideBase, axis));
            float curl = math.sin(angle * 3f + phase * 6.28f);
            float3 wide = wideBase * (length * widthRatio * 0.81f);
            float3 camber = normal * (length * (0.085f + 0.035f * curl)) + wide * (0.18f * curl);
            float2 wind = Wind(root.y, math.length(root.xz), phase);
            float2 tipWind = Wind(root.y + axis.y, math.length((root + axis).xz), phase);
            float stemA = depthAlpha >= 0f ? math.clamp(depthAlpha + 0.16f, 0.40f, 0.95f) : 1f;
            float midA = depthAlpha >= 0f ? math.clamp(depthAlpha + 0.04f, 0.40f, 0.95f) : 0.84f;
            float tipA = depthAlpha >= 0f ? math.clamp(depthAlpha - 0.10f, 0.40f, 0.95f) : 0.62f;
            for (int face = 0; face < 2; face++)
            {
                float3 inside = root + axis * 0.5f + normal * (face == 0 ? -length : length);
                int left = part.Add(root, Tint(tone * 0.85f, stemA), wind, new float2(0f, 1f));
                int right = left;
                // Two strips bound the parabolic outline evaluated in ToonScenery.
                for (int row = 0; row < 2; row++)
                {
                    float t = row == 0 ? 0.22f : 0.71f;
                    float3 centre = root + axis * t + camber * (4f * t * (1f - t));
                    float radius = row == 0 ? 1.12f : 1.05f;
                    // Turn the tip relative to the base without adding a third strip.
                    float twist = (t - 0.45f) * curl * 0.52f;
                    float3 span = (wide + normal * (length * widthRatio * twist)) * radius;
                    float2 sway = math.lerp(wind, tipWind, t);
                    float shade = tone * (0.92f + 0.16f * t);
                    int a = part.Add(centre - span, Tint(shade * (1f - 0.06f * curl), midA), sway, new float2(-radius, 1f + t));
                    int b = part.Add(centre + span, Tint(shade * (1f + 0.06f * curl), midA), sway, new float2(radius, 1f + t));
                    part.Tri(left, a, b, inside);
                    if (row > 0) part.Tri(left, b, right, inside);
                    left = a;
                    right = b;
                }
                int tip = part.Add(root + axis, Tint(tone * 1.05f, tipA), tipWind, new float2(0f, 2f));
                part.Tri(tip, right, left, inside);
            }
        }

        // ---- climate trees (planet-world.md#散佈 緯度×海拔) ------------------------------------------------------

        private static void BuildBaobab(MeshData data, ref Pcg32 rng)
        {
            float3 lean = new float3(Signed(ref rng) * 0.06f, 0f, Signed(ref rng) * 0.06f);
            float h = 0.56f + rng.NextFloat() * 0.14f;
            float3[] spine = ResampleInto(TrunkSpine(lean, h, ref rng), s_spine10);
            int rings = spine.Length - 1;
            float girth = 0.12f + rng.NextFloat() * 0.06f;
            var wood = s_partA;
            wood.Clear();
            // Bottle profile: widest a third of the way up, pinched under the limbs.
            Tube(wood, spine, 12, (i, k) =>
            {
                float t = i / (float)rings;
                float swell = 1f + 0.35f * math.sin(math.saturate(t * 1.4f) * math.PI) - 0.55f * t * t;
                return girth * swell * (1f + 0.05f * math.sin(k * 2.1f + i));
            }, s_baobabBarkColor);
            float3 top = spine[rings];
            List<Lobe> lobes = s_lobes;
            lobes.Clear();
            lobes.Add(new Lobe(top + new float3(Signed(ref rng) * 0.04f, 0.1f, Signed(ref rng) * 0.04f), new float3(0.12f, 0.06f, 0.12f), 1));
            int limbs = 5 + (int)rng.NextUInt(5);
            float turn = rng.NextFloat() * math.PI * 2f;
            for (int b = 0; b < limbs; b++)
            {
                float a = turn + b * math.PI * 2f / limbs + Signed(ref rng) * 0.36f;
                float reach = 0.15f + rng.NextFloat() * 0.18f;
                float3 tip = top + new float3(math.cos(a) * reach, 0.08f + rng.NextFloat() * 0.18f, math.sin(a) * reach);
                float3 knee = math.lerp(top, tip, 0.48f + rng.NextFloat() * 0.16f) + new float3(0f, -0.03f, 0f);
                s_spine3[0] = top - new float3(0f, 0.04f, 0f);
                s_spine3[1] = knee;
                s_spine3[2] = tip;
                Tube(wood, s_spine3, 6, static (i, _) => 0.042f * math.lerp(1f, 0.35f, i * 0.5f), s_tint090);
                float r = 0.10f + rng.NextFloat() * 0.06f;
                lobes.Add(new Lobe(tip + new float3(0f, 0.03f, 0f), new float3(r, r * (0.42f + rng.NextFloat() * 0.16f), r), 2));
            }

            data.EmitSmooth(wood, 0, null);
            EmitCrown(data, lobes, 0.65f, 1.00f, 0.14f, ref rng, 0.26f, includeCore: false);
        }

        private static void BuildTreeFern(MeshData data, ref Pcg32 rng)
        {
            float3 lean = new float3(Signed(ref rng) * 0.13f, 0f, Signed(ref rng) * 0.13f);
            float h = 0.64f + rng.NextFloat() * 0.18f;
            float3[] spine = ResampleInto(TrunkSpine(lean, h, ref rng), s_spine14);
            var wood = s_partA;
            wood.Clear();
            float fernGirth = 0.036f + rng.NextFloat() * 0.008f;
            Tube(wood, spine, 8, (i, k) => fernGirth * (1f + 0.5f * math.exp(-i * 0.5f)) * ((i + k) % 2 == 0 ? 1.08f : 0.96f),
                s_treeFernBarkColor);
            data.EmitSmooth(wood, 0, null);

            float3 top = spine[spine.Length - 1];
            var fronds = s_partB;
            fronds.Clear();
            int count = 9 + (int)rng.NextUInt(7);
            float turn = rng.NextFloat() * math.PI * 2f;
            for (int f = 0; f < count; f++)
            {
                float a = turn + f * GoldenAngle + Signed(ref rng) * 0.22f;
                float length = 0.34f + rng.NextFloat() * 0.20f;
                float lift = 0.38f + rng.NextFloat() * 1.15f;
                float3[] rib = ArcInto(s_arc7, top, a, length, lift, 0.9f + rng.NextFloat() * 0.65f);
                float tone = 0.84f + rng.NextFloat() * 0.22f;
                float phase = rng.NextFloat();
                BladeLinear(fronds, rib, Across(a), 0.012f, phase, tone, 0.7f, 0.7f, 0f);
                for (int j = 1; j < rib.Length - 1; j++)
                {
                    float u = j / (float)(rib.Length - 1);
                    float leaflet = 0.12f * (1f - 0.55f * u) * (0.7f + 0.3f * math.sin(u * math.PI));
                    CrownBlade(fronds, rib[j], a + 1.3f, leaflet, -0.25f, 0.2f, tone, phase);
                    CrownBlade(fronds, rib[j], a - 1.3f, leaflet, -0.25f, 0.2f, tone, phase);
                }
            }

            data.EmitFaceted(fronds, 1, FacetCos, s_foliageCelFinish);
        }

        private static void BuildKrummholz(MeshData data, ref Pcg32 rng)
        {
            // The prevailing wind of the summit, frozen into the tree: every branch streams leeward with leafy needle sprays.
            float a = rng.NextFloat() * math.PI * 2f;
            var lee = new float3(math.cos(a), 0f, math.sin(a));
            float reach = 0.30f + rng.NextFloat() * 0.18f;
            float height = 0.42f + rng.NextFloat() * 0.16f;
            s_spine4[0] = new float3(0f, -0.05f, 0f);
            s_spine4[1] = lee * (reach * 0.16f) + new float3(0f, height * 0.42f, 0f);
            s_spine4[2] = lee * (reach * 0.52f) + new float3(0f, height * 0.76f, 0f);
            s_spine4[3] = lee * reach + new float3(0f, height, 0f);
            float3[] spine = ResampleInto(s_spine4, s_spine8);
            var wood = s_partA;
            wood.Clear();
            float krummGirth = 0.044f + rng.NextFloat() * 0.012f;
            Tube(wood, spine, 7, (i, k) => TrunkRadius(krummGirth, i / (float)(spine.Length - 1), k), s_pineBark);
            var needles = s_partB;
            needles.Clear();
            int pads = 5 + (int)rng.NextUInt(4);
            for (int i = 0; i < pads; i++)
            {
                float t = 0.26f + 0.74f * i / (pads - 1f);
                float3 hub = SpineAt(spine, t);
                float3 side = Across(a) * Signed(ref rng) * 0.10f;
                float3 rim = hub + lee * (0.07f + 0.18f * rng.NextFloat()) + side + new float3(0f, 0.03f + rng.NextFloat() * 0.04f, 0f);
                s_spine3[0] = hub;
                s_spine3[1] = math.lerp(hub, rim, 0.55f);
                s_spine3[2] = rim;
                Tube(wood, s_spine3, 4, static (j, _) => 0.015f * math.lerp(1f, 0.45f, j * 0.5f), s_pineBark);
                float phase = rng.NextFloat();
                int blades = 10 + (int)rng.NextUInt(5);
                for (int k = 0; k < blades; k++)
                {
                    float u = 0.25f + 0.75f * (k / (float)(blades - 1));
                    float3 anchor = math.lerp(hub, rim, u);
                    float ba = a + Signed(ref rng) * 0.95f;
                    float len = (0.09f + rng.NextFloat() * 0.07f) * (1.1f - 0.3f * u);
                    CrownBlade(needles, anchor, ba, len, 0.08f + Signed(ref rng) * 0.28f, 0.30f,
                        0.76f + 0.26f * t, phase, Signed(ref rng) * 0.55f, math.lerp(0.88f, 0.42f, u));
                }
            }

            data.EmitSmooth(wood, 0, null);
            data.EmitSmooth(needles, 1, s_foliageCelFinish);
        }

        private static void BuildCypress(MeshData data, ref Pcg32 rng)
        {
            float3 lean = new float3(Signed(ref rng) * 0.05f, 0f, Signed(ref rng) * 0.05f);
            float trunkH = 0.84f + rng.NextFloat() * 0.11f;
            var wood = s_partA;
            wood.Clear();
            float cypressGirth = 0.036f + rng.NextFloat() * 0.010f;
            float3[] spine = TrunkSpine(lean, trunkH, ref rng);
            Tube(wood, spine, 6, (i, k) => TrunkRadius(cypressGirth, i / (float)(spine.Length - 1), k), s_barkColor);

            // Narrow flame of short upward-swept twigs and overlapping vertical needle sprays (zero solid cones).
            var needles = s_partB;
            needles.Clear();
            int tiers = 13 + (int)rng.NextUInt(4);
            float spin = rng.NextFloat() * math.PI * 2f;
            float maxR = 0.095f + rng.NextFloat() * 0.030f;
            for (int i = 0; i < tiers; i++)
            {
                float t = i / (tiers - 1f);
                float yNorm = math.lerp(0.11f, 0.91f, t);
                float r = maxR * math.sin(math.lerp(0.45f, 2.95f, t)) + 0.016f;
                float3 hub = SpineAt(spine, yNorm / trunkH);
                int sprigs = math.max(4, (int)math.round(math.lerp(7f, 4f, t)));
                float tone = math.lerp(0.74f, 1.06f, t);
                for (int k = 0; k < sprigs; k++)
                {
                    float a = spin + i * GoldenAngle + (k + Signed(ref rng) * 0.25f) * math.PI * 2f / sprigs;
                    float outR = r * (0.76f + rng.NextFloat() * 0.30f);
                    float3 tip = hub + new float3(math.cos(a) * outR, outR * 0.78f + 0.03f, math.sin(a) * outR);
                    if ((k & 1) == 0) Twig(wood, hub, tip, 0.008f);
                    float phase = rng.NextFloat();
                    CrownBlade(needles, math.lerp(hub, tip, 0.40f), a + Signed(ref rng) * 0.25f,
                        math.max(0.050f, outR * 0.68f), 1.05f + rng.NextFloat() * 0.55f, 0.34f, tone, phase,
                        Signed(ref rng) * 0.50f, math.lerp(0.90f, 0.42f, t * 0.6f + 0.4f));
                    CrownBlade(needles, tip, a + Signed(ref rng) * 0.30f,
                        math.max(0.045f, outR * 0.62f), 1.35f + Signed(ref rng) * 0.25f, 0.31f, tone * 1.05f, phase,
                        Signed(ref rng) * 0.50f, 0.42f);
                }
            }

            float3 top = spine[spine.Length - 1];
            for (int k = 0; k < 5; k++)
            {
                float a = spin + k * math.PI * 2f / 5f;
                CrownBlade(needles, top - new float3(0f, 0.03f, 0f), a, 0.095f, 1.25f, 0.30f, 1.08f, rng.NextFloat(),
                    Signed(ref rng) * 0.4f, 0.42f);
            }

            data.EmitSmooth(wood, 0, null);
            float3 axis = spine[spine.Length - 1] - spine[0];
            data.EmitSmooth(needles, 1, (p, n, c) =>
            {
                float3 axisPt = spine[0] + axis * math.saturate(p.y / math.max(0.2f, trunkH));
                float3 outward = math.normalizesafe(new float3(p.x - axisPt.x, 0.30f, p.z - axisPt.z), new float3(0f, 1f, 0f));
                return FoliageCelFinish(p, math.normalizesafe(math.lerp(n, outward, 0.48f), outward), c);
            });
        }

        private static void BuildMangrove(MeshData data, ref Pcg32 rng)
        {
            float3 lean = new float3(Signed(ref rng) * 0.09f, 0f, Signed(ref rng) * 0.09f);
            float h = 0.54f + rng.NextFloat() * 0.14f;
            float3[] spine = TrunkSpine(lean, h, ref rng);
            var wood = s_partA;
            wood.Clear();
            float mangroveGirth = 0.044f + rng.NextFloat() * 0.012f;
            Tube(wood, spine, 8, (i, k) => mangroveGirth * math.lerp(1f, 0.6f, i / (float)(spine.Length - 1)), s_barkColor);
            int roots = 6 + (int)rng.NextUInt(6);
            float turn = rng.NextFloat() * math.PI * 2f;
            for (int r = 0; r < roots; r++)
            {
                float a = turn + r * math.PI * 2f / roots + Signed(ref rng) * 0.32f;
                var dir = new float3(math.cos(a), 0f, math.sin(a));
                float3 from = SpineAt(spine, 0.22f + rng.NextFloat() * 0.28f);
                float reach = 0.20f + rng.NextFloat() * 0.18f;
                float3 foot = dir * reach + new float3(0f, -0.06f, 0f);
                float3 arch = math.lerp(from, foot, 0.5f) + dir * (0.03f + rng.NextFloat() * 0.04f) + new float3(0f, 0.06f + rng.NextFloat() * 0.05f, 0f);
                s_spine3[0] = from;
                s_spine3[1] = arch;
                s_spine3[2] = foot;
                Tube(wood, s_spine3, 5, static (i, _) => 0.018f * math.lerp(1f, 0.75f, i * 0.5f), s_mangroveRootColor, 0f);
            }

            float3 top = spine[spine.Length - 1];
            List<Lobe> lobes = s_lobes;
            lobes.Clear();
            lobes.Add(new Lobe(top + new float3(Signed(ref rng) * 0.04f, 0.08f, Signed(ref rng) * 0.04f), new float3(0.28f + rng.NextFloat() * 0.05f, 0.15f, 0.28f + rng.NextFloat() * 0.05f), 2));
            int ring = 4 + (int)rng.NextUInt(4);
            for (int i = 0; i < ring; i++)
            {
                float a = turn + (i + 0.5f + Signed(ref rng) * 0.25f) * math.PI * 2f / ring;
                float rr = 0.14f + rng.NextFloat() * 0.07f;
                float dist = 0.20f + rng.NextFloat() * 0.09f;
                lobes.Add(new Lobe(top + new float3(math.cos(a) * dist, -0.02f + rng.NextFloat() * 0.09f, math.sin(a) * dist),
                    new float3(rr, rr * 0.68f, rr), 2));
            }

            for (int b = 1; b < lobes.Count; b++)
            {
                Limb(wood, spine, 0.66f + rng.NextFloat() * 0.20f, lobes[b].Centre, 0.022f + rng.NextFloat() * 0.008f, ref rng);
            }

            data.EmitSmooth(wood, 0, null);
            EmitCrown(data, lobes, 0.44f, 0.94f, 0.15f, ref rng, includeCore: false);
        }

        // ---- climate understory ------------------------------------------------------------------------------

        private static void BuildSucculent(MeshData data, ref Pcg32 rng)
        {
            var leaves = s_partA;
            leaves.Clear();
            int count = 12 + (int)rng.NextUInt(13);
            float turn = rng.NextFloat() * math.PI * 2f;
            float spread = 0.42f + rng.NextFloat() * 0.16f;
            for (int i = 0; i < count; i++)
            {
                float u = i / (float)(count - 1);
                float a = turn + i * GoldenAngle + Signed(ref rng) * 0.14f;
                float length = math.lerp(spread, 0.22f + rng.NextFloat() * 0.08f, u);
                float lift = math.lerp(0.45f, 2.5f, u) + Signed(ref rng) * 0.20f;
                float3[] rib = ArcInto(s_arc5, new float3(0f, -0.02f, 0f), a, length, lift, math.lerp(0.5f, 0.08f, u));
                float tone = 0.84f + rng.NextFloat() * 0.22f;
                Blade(leaves, rib, Across(a), length * (0.14f + rng.NextFloat() * 0.05f), 0f, t => Tint(tone * math.lerp(0.85f, 1.08f, t), 1f - 0.7f * t * t));
            }

            data.EmitFaceted(leaves, 0, FacetCos, null);
            var spike = s_partB;
            spike.Clear();
            float h = 0.50f + rng.NextFloat() * 0.44f;
            float3 bend = new float3(Signed(ref rng) * 0.12f, 0f, Signed(ref rng) * 0.12f);
            float3 foot = new float3(Signed(ref rng) * 0.05f, 0.08f, Signed(ref rng) * 0.05f);
            s_spine3[0] = foot;
            s_spine3[1] = foot + bend * 0.45f + new float3(0f, h * 0.55f, 0f);
            s_spine3[2] = foot + bend + new float3(0f, h, 0f);
            Tube(spike, s_spine3, 5, static (i, _) => 0.018f * math.lerp(1f, 0.5f, i * 0.5f), s_tint070_020, 0.3f);
            int buds = 4 + (int)rng.NextUInt(4);
            for (int k = 0; k < buds; k++)
            {
                float3 c = SpineAt(s_spine3, math.lerp(0.52f, 0.98f, k / (float)math.max(1, buds - 1)));
                Ball(spike, c, 0.048f - 0.005f * k, Tint(1f, 0f));
            }

            data.EmitFaceted(spike, 1, FacetCos, null);
        }

        private static void BuildCushion(MeshData data, ref Pcg32 rng)
        {
            // Irregular overlapping mossy hummocks + rigid micro-leaf tufts (zero single symmetrical sphere mat).
            var mat = s_partA;
            var blooms = s_partB;
            mat.Clear();
            blooms.Clear();
            int mounds = 2 + (int)rng.NextUInt(3);
            float turn = rng.NextFloat() * math.PI * 2f;
            float wobble = rng.NextFloat() * 17f;
            Ico ico = Ico.Get(2);
            for (int m = 0; m < mounds; m++)
            {
                float ma = turn + m * GoldenAngle;
                float dist = m == 0 ? 0f : 0.14f + rng.NextFloat() * 0.16f;
                float3 centre = new float3(math.cos(ma) * dist, -0.02f, math.sin(ma) * dist);
                float rx = m == 0 ? 0.30f + rng.NextFloat() * 0.08f : 0.18f + rng.NextFloat() * 0.10f;
                float ry = m == 0 ? 0.36f + rng.NextFloat() * 0.09f : 0.20f + rng.NextFloat() * 0.12f;
                float rz = m == 0 ? 0.28f + rng.NextFloat() * 0.08f : 0.18f + rng.NextFloat() * 0.10f;
                int first = mat.P.Count;
                for (int i = 0; i < ico.Vertices.Length; i++)
                {
                    float3 v = ico.Vertices[i];
                    float lump = 1f + 0.14f * noise.snoise(v * 3.8f + wobble + m * 5.3f);
                    float3 p = centre + new float3(v.x * rx, math.max(v.y, -0.22f) * ry, v.z * rz) * lump;
                    float tone = 0.78f + 0.28f * math.saturate(v.y) + 0.08f * noise.snoise(v * 8f + wobble);
                    mat.Add(p, Tint(tone, 1f), float2.zero);
                }

                for (int t = 0; t < ico.Triangles.Length; t += 3)
                {
                    mat.Tri(first + ico.Triangles[t], first + ico.Triangles[t + 1], first + ico.Triangles[t + 2], centre - new float3(0f, 0.08f, 0f));
                }

                // Rigid radial micro-leaf tufts breaking up every hummock silhouette.
                int tufts = 7 + (int)rng.NextUInt(5);
                for (int k = 0; k < tufts; k++)
                {
                    float a = ma + k * GoldenAngle + Signed(ref rng) * 0.25f;
                    float r = math.sqrt((k + 0.5f) / tufts) * 0.85f;
                    float3 root = centre + new float3(math.cos(a) * rx * r, ry * math.sqrt(math.max(0.05f, 1f - r * r)) * 0.85f, math.sin(a) * rz * r);
                    float3[] blade = ArcInto(s_arc3, root, a, 0.09f + rng.NextFloat() * 0.06f, 0.9f + rng.NextFloat() * 0.6f, 0.5f);
                    float tone = 0.86f + rng.NextFloat() * 0.20f;
                    BladeLinear(mat, blade, Across(a), 0.018f, -1f, tone, 0.84f, 1.08f, 0f);
                }

                // Keep micro-tufts wind-rigid (Cushion contract: Sways == false).
                for (int v = first; v < mat.W.Count; v++) mat.W[v] = float2.zero;

                int dots = 5 + (int)rng.NextUInt(6);
                for (int d = 0; d < dots; d++)
                {
                    float da = d * GoldenAngle + wobble + m;
                    float dr = 0.78f * math.sqrt((d + 0.5f) / dots);
                    float y = centre.y + ry * math.sqrt(math.max(0f, 1f - dr * dr)) + 0.01f;
                    Ball(blooms, new float3(centre.x + math.cos(da) * rx * dr, y, centre.z + math.sin(da) * rz * dr),
                        0.022f + rng.NextFloat() * 0.014f, Tint(0.92f + rng.NextFloat() * 0.14f, 0f));
                }
            }

            for (int v = 0; v < mat.W.Count; v++) mat.W[v] = float2.zero;
            data.EmitFaceted(mat, 0, 0.78f, null);
            data.EmitFaceted(blooms, 1, FacetCos, null);
        }

        // A tiny faceted ball (bloom, bud): an octahedron is enough at this size.
        private static void Ball(Part part, float3 centre, float radius, Color color)
        {
            int first = part.P.Count;
            for (int i = 0; i < s_ballDirs.Length; i++)
            {
                part.Add(centre + s_ballDirs[i] * radius, color, default);
            }

            for (int f = 0; f < s_ballFaces.Length; f += 3)
            {
                part.Tri(first + s_ballFaces[f], first + s_ballFaces[f + 1], first + s_ballFaces[f + 2], centre);
            }
        }

        // ---- understory ----------------------------------------------------------------------------------------

        private const float GoldenAngle = 2.39996323f; // successive feet at this turn fill a clump without rows

        private static void BuildShrub(MeshData data, ref Pcg32 rng)
        {
            // Vary between low wide mound, tall multi-stem irregular bush, and split twin-bush (zero solid core).
            int style = (int)rng.NextUInt(3);
            float3 crownCentre = new float3(Signed(ref rng) * 0.05f, style == 1 ? 0.36f : 0.27f, Signed(ref rng) * 0.05f);
            float coreR = style == 0 ? 0.30f : style == 1 ? 0.24f : 0.26f;
            List<Lobe> lobes = s_lobes;
            lobes.Clear();
            lobes.Add(new Lobe(crownCentre, new float3(coreR, style == 1 ? 0.30f : 0.22f, coreR), 2));
            int ring = 3 + (int)rng.NextUInt(5);
            float turn = rng.NextFloat() * math.PI * 2f;
            float twinA = rng.NextFloat() * math.PI * 2f;
            for (int i = 0; i < ring; i++)
            {
                float a = turn + (i + Signed(ref rng) * 0.36f) * math.PI * 2f / ring;
                float r = 0.15f + rng.NextFloat() * 0.09f;
                float reach = (style == 0 ? 0.26f : 0.19f) + rng.NextFloat() * 0.11f;
                if (style == 2) a = twinA + ((i & 1) == 0 ? 0f : math.PI) + Signed(ref rng) * 0.55f;
                float ly = (style == 1 ? 0.18f : 0.10f) + rng.NextFloat() * 0.19f;
                lobes.Add(new Lobe(new float3(math.cos(a) * reach, ly, math.sin(a) * reach),
                    new float3(r, r * (0.72f + rng.NextFloat() * 0.30f), r), 1));
            }

            lobes.Add(new Lobe(new float3(Signed(ref rng) * 0.12f, (style == 1 ? 0.58f : 0.44f) + rng.NextFloat() * 0.08f, Signed(ref rng) * 0.12f),
                new float3(0.16f + rng.NextFloat() * 0.05f, 0.14f, 0.16f + rng.NextFloat() * 0.05f), 1));

            var wood = s_partA;
            wood.Clear();
            int stems = 3 + (int)rng.NextUInt(3);
            for (int s = 0; s < stems; s++)
            {
                float3 end = lobes[1 + (s * (lobes.Count - 1)) / stems].Centre;
                s_spine3[0] = new float3(end.x * 0.15f, -0.06f, end.z * 0.15f);
                s_spine3[1] = new float3(end.x * 0.5f, end.y * 0.45f, end.z * 0.5f);
                s_spine3[2] = end;
                Tube(wood, s_spine3, 5, static (i, k) => 0.028f * math.lerp(1f, 0.45f, i * 0.5f), s_barkColor);
            }

            data.EmitSmooth(wood, 0, null);
            EmitCrown(data, lobes, 0.02f, 0.72f, 0.22f, ref rng, includeCore: false);
        }

        private static void BuildCaneClump(MeshData data, ref Pcg32 rng)
        {
            const int nodes = 5;
            const float buried = 0.06f;
            int canes = 6 + (int)rng.NextUInt(11);
            float spreadScale = 0.72f + rng.NextFloat() * 0.50f;
            float turn = rng.NextFloat() * math.PI * 2f;
            var wood = s_partA;
            var leaves = s_partB;
            wood.Clear();
            leaves.Clear();
            float[] swell = s_caneSwell;
            float3[] spine = s_spine10;
            for (int c = 0; c < canes; c++)
            {
                float a = turn + c * GoldenAngle + Signed(ref rng) * 0.22f;
                var outward = new float3(math.cos(a), 0f, math.sin(a));
                float foot = (0.02f + 0.14f * math.sqrt((c + 0.5f) / canes)) * spreadScale;
                float height = 0.48f + rng.NextFloat() * 0.54f;
                float lean = 0.04f + foot * (0.7f + rng.NextFloat() * 0.7f) + rng.NextFloat() * 0.09f;
                float radius = 0.009f + rng.NextFloat() * 0.008f;

                for (int i = 0; i < spine.Length; i++)
                {
                    bool joint = (i & 1) == 0 && i > 0;
                    float t = i == 0 ? 0f : i == spine.Length - 1 ? 1f : ((i + 1) / 2) / (float)nodes - (joint ? 0f : 0.035f);
                    spine[i] = outward * (foot + lean * t * t) + new float3(0f, -buried + t * (height + buried), 0f);
                    swell[i] = (joint ? 1.3f : 1f) * math.lerp(1f, 0.5f, t);
                }

                Tube(wood, spine, 5, (i, k) => radius * swell[i], (p, k) =>
                {
                    float along = (p.y + buried) / (height + buried) * nodes;
                    bool joint = along > 0.5f && math.abs(along - math.round(along)) < 0.1f;
                    float tone = math.lerp(0.72f, 1f, math.saturate(p.y / 0.15f)) * (joint ? 0.66f : 1f);
                    return Tint(tone, joint ? 0.35f : 1f);
                });

                float phase = 0.1f + 0.9f * rng.NextFloat();
                int whorls = 2 + (int)rng.NextUInt(3);
                for (int w = 0; w < whorls; w++)
                {
                    float3 node = SpineAt(spine, math.lerp(0.45f, 0.94f, w / (float)math.max(1, whorls - 1)) + Signed(ref rng) * 0.04f);
                    int count = 2 + (int)rng.NextUInt(3);
                    float spin = rng.NextFloat() * math.PI * 2f;
                    for (int l = 0; l < count; l++)
                    {
                        float la = spin + l * math.PI * 2f / count + Signed(ref rng) * 0.38f;
                        float length = 0.11f + rng.NextFloat() * 0.10f;
                        float tone = 0.88f + rng.NextFloat() * 0.20f;
                        BladeLinear(leaves, ArcInto(s_arc4, node, la, length, 0.28f + rng.NextFloat() * 0.25f, 0.75f), Across(la), length * 0.13f, phase,
                            tone, 0.82f, 1.06f, 0.5f);
                    }
                }
            }

            data.EmitSmooth(wood, 0, null);
            data.EmitFaceted(leaves, 1, FacetCos, null);
        }

        private static readonly float[] s_caneSwell = new float[10];

        private static void BuildPlumeGrass(MeshData data, ref Pcg32 rng)
        {
            var blades = s_partA;
            var stalkWood = s_partB;
            var plumes = s_partC;
            blades.Clear();
            stalkWood.Clear();
            plumes.Clear();
            float turn = rng.NextFloat() * math.PI * 2f;
            float windA = rng.NextFloat() * math.PI * 2f;
            bool windswept = rng.NextFloat() < 0.45f;
            float spread = 0.75f + rng.NextFloat() * 0.55f;
            int count = 22 + (int)rng.NextUInt(16);
            float3[] spine = s_spine5;
            for (int b = 0; b < count; b++)
            {
                float a = windswept ? windA + Signed(ref rng) * 1.45f : turn + b * GoldenAngle + Signed(ref rng) * 0.28f;
                var outward = new float3(math.cos(a), 0f, math.sin(a));
                float rise = 0.34f + rng.NextFloat() * 0.38f;
                float reach = (0.16f + rng.NextFloat() * 0.28f) * spread;
                float foot = 0.015f + rng.NextFloat() * 0.065f;
                const int points = 5;
                for (int i = 0; i < points; i++)
                {
                    float s = i / (float)(points - 1);
                    float peak = 0.58f + 0.08f * math.sin(b);
                    float fall = (s - peak) / peak;
                    float yVal = math.max(-0.08f, -0.05f + (rise + 0.05f) * (1f - fall * fall));
                    spine[i] = outward * (foot + reach * (0.5f * s + 0.5f * s * s)) + new float3(0f, yVal, 0f);
                }

                float tone = 0.85f + rng.NextFloat() * 0.24f;
                BladePlumeGrass(blades, spine, Across(a), 0.026f + rng.NextFloat() * 0.018f, 0.1f + 0.9f * rng.NextFloat(), tone);
            }

            int stalks = 3 + (int)rng.NextUInt(6);
            for (int s = 0; s < stalks; s++)
            {
                float a = windswept ? windA + Signed(ref rng) * 0.75f : turn + 1.1f + s * math.PI * 2f / stalks + Signed(ref rng) * 0.55f;
                var outward = new float3(math.cos(a), 0f, math.sin(a));
                float height = 0.62f + rng.NextFloat() * 0.34f;
                float lean = (windswept ? 0.12f : 0.05f) + rng.NextFloat() * 0.16f;
                for (int i = 0; i < spine.Length; i++)
                {
                    float t = i / (float)(spine.Length - 1);
                    spine[i] = outward * (0.02f + lean * t * t) + new float3(0f, -0.05f + t * (height + 0.05f), 0f);
                }

                Tube(stalkWood, spine, 4, static (i, k) => 0.008f * math.lerp(1f, 0.6f, i / 4f), s_tint090_060);

                int racemes = 6 + (int)rng.NextUInt(5);
                float phase = 0.1f + 0.9f * rng.NextFloat();
                for (int r = 0; r < racemes; r++)
                {
                    float ra = a + (r - (racemes - 1) * 0.5f) * 0.36f + Signed(ref rng) * 0.14f;
                    float length = 0.16f + rng.NextFloat() * 0.13f;
                    BladeLinear(plumes, ArcInto(s_arc4, spine[spine.Length - 1], ra, length, 0.25f + rng.NextFloat() * 0.55f, 0.9f),
                        Across(ra), 0.024f, phase, 1f, 0.9f, 1.1f, 0.7f);
                }
            }

            data.EmitFaceted(blades, 0, FacetCos, null);
            data.EmitSmooth(stalkWood, 0, null);
            data.EmitFaceted(plumes, 1, FacetCos, null);
        }

        // Horizontal unit vector square to azimuth `a`: the width axis of a blade that grows outward along `a`.
        private static float3 Across(float a) => new float3(-math.sin(a), 0f, math.cos(a));

        // `points` along a leaf of `length` leaving `from` toward azimuth `a`: it lifts by `lift` and then falls by `droop`.
        private static float3[] ArcInto(float3[] spine, float3 from, float a, float length, float lift, float droop)
        {
            var outward = new float3(math.cos(a), 0f, math.sin(a));
            int points = spine.Length;
            for (int i = 0; i < points; i++)
            {
                float s = i / (float)(points - 1);
                spine[i] = from + outward * (length * s) + new float3(0f, length * (lift * s - droop * s * s), 0f);
            }

            return spine;
        }

        private static void BladeLinear(Part part, float3[] spine, float3 across, float halfWidth, float phase,
            float toneScale, float tone0, float tone1, float alphaDrop)
        {
            int rings = spine.Length - 1;
            int first = part.P.Count;
            for (int i = 0; i < rings; i++)
            {
                float t = i / (float)rings;
                float3 tangent = math.normalize(spine[i + 1] - spine[math.max(i - 1, 0)]);
                float3 wide = math.normalize(across - tangent * math.dot(across, tangent));
                float3 thick = math.cross(tangent, wide);
                float w = halfWidth * math.lerp(0.55f, 1f, math.saturate(t * 3f)) * (1f - 0.55f * t * t);
                Color col = Tint(toneScale * math.lerp(tone0, tone1, t), 1f - alphaDrop * t);
                for (int k = 0; k < 4; k++)
                {
                    float3 offset = k switch { 0 => wide * w, 1 => thick * (w * 0.28f), 2 => -wide * w, _ => -thick * (w * 0.28f) };
                    float3 p = spine[i] + offset;
                    part.Add(p, col, Wind(p.y, math.length(p.xz), phase));
                }
            }

            FinishBlade(part, spine, first, rings, phase, Tint(toneScale * math.lerp(tone0, tone1, 1f), 1f - alphaDrop * 1f));
        }

        private static void BladeWillowStrand(Part part, float3[] spine, float3 across, float halfWidth, float phase, float tone)
        {
            int rings = spine.Length - 1;
            int first = part.P.Count;
            for (int i = 0; i < rings; i++)
            {
                float t = i / (float)rings;
                float3 tangent = math.normalize(spine[i + 1] - spine[math.max(i - 1, 0)]);
                float3 wide = math.normalize(across - tangent * math.dot(across, tangent));
                float3 thick = math.cross(tangent, wide);
                float w = halfWidth * math.lerp(0.55f, 1f, math.saturate(t * 3f)) * (1f - 0.55f * t * t);
                Color col = Tint(tone * (0.61f + 0.23f * t), 0.94f);
                for (int k = 0; k < 4; k++)
                {
                    float3 offset = k switch { 0 => wide * w, 1 => thick * (w * 0.28f), 2 => -wide * w, _ => -thick * (w * 0.28f) };
                    float3 p = spine[i] + offset;
                    part.Add(p, col, Wind(p.y, math.length(p.xz), phase));
                }
            }

            FinishBlade(part, spine, first, rings, phase, WillowStrandTipColor(tone, 1f));
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static Color WillowStrandTipColor(float tone, float t) => Tint(tone * (0.61f + 0.23f * t), 0.94f);

        private static void BladePlumeGrass(Part part, float3[] spine, float3 across, float halfWidth, float phase, float tone)
        {
            int rings = spine.Length - 1;
            int first = part.P.Count;
            for (int i = 0; i < rings; i++)
            {
                float t = i / (float)rings;
                float3 tangent = math.normalize(spine[i + 1] - spine[math.max(i - 1, 0)]);
                float3 wide = math.normalize(across - tangent * math.dot(across, tangent));
                float3 thick = math.cross(tangent, wide);
                float w = halfWidth * math.lerp(0.55f, 1f, math.saturate(t * 3f)) * (1f - 0.55f * t * t);
                Color col = Tint(tone * math.lerp(0.74f, 1.06f, t), 1f - 0.85f * math.smoothstep(0.55f, 1f, t));
                for (int k = 0; k < 4; k++)
                {
                    float3 offset = k switch { 0 => wide * w, 1 => thick * (w * 0.28f), 2 => -wide * w, _ => -thick * (w * 0.28f) };
                    float3 p = spine[i] + offset;
                    part.Add(p, col, Wind(p.y, math.length(p.xz), phase));
                }
            }

            FinishBlade(part, spine, first, rings, phase, Tint(tone * math.lerp(0.74f, 1.06f, 1f), 1f - 0.85f * math.smoothstep(0.55f, 1f, 1f)));
        }

        private static void BladeReedLeaf(Part part, float3[] spine, float3 across, float halfWidth, float phase, float tone)
        {
            int rings = spine.Length - 1;
            int first = part.P.Count;
            for (int i = 0; i < rings; i++)
            {
                float t = i / (float)rings;
                float3 tangent = math.normalize(spine[i + 1] - spine[math.max(i - 1, 0)]);
                float3 wide = math.normalize(across - tangent * math.dot(across, tangent));
                float3 thick = math.cross(tangent, wide);
                float w = halfWidth * math.lerp(0.55f, 1f, math.saturate(t * 3f)) * (1f - 0.55f * t * t);
                Color col = Tint(tone * math.lerp(0.85f, 1.05f, t), 1f - 0.6f * math.smoothstep(0.5f, 1f, t));
                for (int k = 0; k < 4; k++)
                {
                    float3 offset = k switch { 0 => wide * w, 1 => thick * (w * 0.28f), 2 => -wide * w, _ => -thick * (w * 0.28f) };
                    float3 p = spine[i] + offset;
                    part.Add(p, col, Wind(p.y, math.length(p.xz), phase));
                }
            }

            FinishBlade(part, spine, first, rings, phase, Tint(tone * math.lerp(0.85f, 1.05f, 1f), 1f - 0.6f * math.smoothstep(0.5f, 1f, 1f)));
        }

        private static void FinishBlade(Part part, float3[] spine, int first, int rings, float phase, Color tipColor)
        {
            for (int i = 0; i < rings - 1; i++)
            {
                float3 inside = (spine[i] + spine[i + 1]) * 0.5f;
                for (int k = 0; k < 4; k++)
                {
                    int a = first + i * 4 + k;
                    int b = first + i * 4 + (k + 1) % 4;
                    part.Tri(a, b, a + 4, inside);
                    part.Tri(b, b + 4, a + 4, inside);
                }
            }

            float3 end = spine[rings];
            int tip = part.Add(end, tipColor, Wind(end.y, math.length(end.xz), phase));
            int last = first + (rings - 1) * 4;
            for (int k = 0; k < 4; k++)
            {
                part.Tri(last + k, last + (k + 1) % 4, tip, spine[rings - 1]);
            }
        }

        // A closed, flattened blade along `spine` (whose last point is the tip): a diamond cross-section `halfWidth`
        // across `across` and about a quarter of that thick. Two broad faces, yet nothing is single-sided, so the
        // scenery shader needs no cull-off variant. `across` must not be parallel to the spine. Emit it faceted: the
        // two halves of a broad face are within the crease angle and shade as one, while a smooth edge vertex would
        // average the upper and lower faces into a normal lying in the blade's plane.
        private static void Blade(Part part, float3[] spine, float3 across, float halfWidth, float phase, Func<float, Color> color)
        {
            int rings = spine.Length - 1;
            int first = part.P.Count;
            for (int i = 0; i < rings; i++)
            {
                float t = i / (float)rings;
                float3 tangent = math.normalize(spine[i + 1] - spine[math.max(i - 1, 0)]);
                float3 wide = math.normalize(across - tangent * math.dot(across, tangent));
                float3 thick = math.cross(tangent, wide);
                // Widest a third of the way up, like a leaf; the root keeps some width or its ring collapses.
                float w = halfWidth * math.lerp(0.55f, 1f, math.saturate(t * 3f)) * (1f - 0.55f * t * t);
                for (int k = 0; k < 4; k++)
                {
                    float3 offset = k switch { 0 => wide * w, 1 => thick * (w * 0.28f), 2 => -wide * w, _ => -thick * (w * 0.28f) };
                    float3 p = spine[i] + offset;
                    part.Add(p, color(t), Wind(p.y, math.length(p.xz), phase));
                }
            }

            for (int i = 0; i < rings - 1; i++)
            {
                float3 inside = (spine[i] + spine[i + 1]) * 0.5f;
                for (int k = 0; k < 4; k++)
                {
                    int a = first + i * 4 + k;
                    int b = first + i * 4 + (k + 1) % 4;
                    part.Tri(a, b, a + 4, inside);
                    part.Tri(b, b + 4, a + 4, inside);
                }
            }

            float3 end = spine[rings];
            int tip = part.Add(end, color(1f), Wind(end.y, math.length(end.xz), phase));
            int last = first + (rings - 1) * 4;
            for (int k = 0; k < 4; k++)
            {
                part.Tri(last + k, last + (k + 1) % 4, tip, spine[rings - 1]);
            }
        }

        // ---- rocks ---------------------------------------------------------------------------------------------

        internal enum Formation { Arch, Shelf, Range }
        internal const int FormationGeneratorVersion = 5;

        // Bake the same vertical wash through separate courses. Sample once per source
        // vertex, before flat shading duplicates the corners.
        private static Color WeatheredStone(float3 p, float tone)
        {
            float runoff = noise.snoise(p * new float3(0.63f, 0.094f, 0.63f));
            float stain = math.smoothstep(-0.48f, 0.44f, runoff);
            return new Color(tone * (0.69f + 0.47f * stain), tone * (0.81f + 0.21f * stain),
                tone * (0.97f - 0.11f * stain), 1f);
        }

        // Closed courses share their chipped outline from the recessed soffit to the weathered cap.
        private static void ShelfCourse(MeshData data, float3 centre, float3 radius, float dip, ref Pcg32 rng)
        {
            // Spend one vertical band on extra perimeter samples instead.
            const int sides = 19, levels = 5;
            var part = new Part();
            float turn = Signed(ref rng) * 0.24f;
            for (int i = 0; i < sides; i++)
            {
                float a = turn + (i + Signed(ref rng) * 0.15f) * (2f * math.PI / sides);
                float2 rim = new float2(math.cos(a), math.sin(a)) * radius.xz * (1f + Signed(ref rng) * 0.13f);
                float chip = Signed(ref rng) * 0.21f;
                float recess = rng.NextFloat() * 0.14f;
                // A joint cuts through successive beds, widening at the exposed lip.
                float wash = noise.snoise(new float3((centre.xz + rim) * 0.32f, centre.y * 0.07f));
                float joint = math.smoothstep(0.48f, 1f, math.cos(4f * a + wash * 1.8f + centre.y * 0.19f));
                for (int level = 0; level < levels; level++)
                {
                    float reach = level switch { 0 => 0.68f, 1 => 0.94f, 2 => 0.92f - recess, 3 => 1f, _ => 0.82f };
                    float h = level switch { 0 => -1f, 1 => -0.52f, 2 => -0.12f, 3 => 0.40f, _ => 1f };
                    float2 p = rim * (reach + Signed(ref rng) * 0.045f);
                    p *= 1f - joint * (0.12f + 0.16f * math.smoothstep(-1f, 0.4f, h));
                    float y = (h + chip + wash * 0.17f - joint * 0.26f) * radius.y + dip * p.x;
                    float tone = level == 2 ? 0.58f : 0.82f + h * 0.18f;
                    tone *= 1f - joint * 0.23f;
                    float3 point = centre + new float3(p.x, y, p.y);
                    part.Add(point, WeatheredStone(point, tone), float2.zero);
                }
            }
            // Round isolated spikes along each contour without filling the recessed strata.
            for (int j = 0; j < levels; j++)
            {
                float3 first = part.P[j], previous = part.P[(sides - 1) * levels + j];
                for (int i = 0; i < sides; i++)
                {
                    int k = i * levels + j;
                    float3 current = part.P[k], next = i + 1 == sides ? first : part.P[k + levels];
                    part.P[k] = current + (previous + next - 2f * current) * 0.18f;
                    previous = current;
                }
            }
            int bottom = part.Add(centre - new float3(0, radius.y, 0), Tint(0.58f, 1f), float2.zero);
            int top = part.Add(centre + new float3(0, radius.y, 0), Tint(0.96f, 1f), float2.zero);
            for (int i = 0; i < sides; i++)
            {
                int a = i * levels, b = (i + 1) % sides * levels;
                part.Tri(bottom, a, b, centre);
                part.Tri(top, a + levels - 1, b + levels - 1, centre);
                for (int j = 0; j < levels - 1; j++)
                {
                    part.Tri(a + j, b + j, a + j + 1, centre);
                    part.Tri(b + j, b + j + 1, a + j + 1, centre);
                }
            }
            data.EmitSmooth(part, 0, s_archFinish, weathered: true);
        }

        // A buried keel and a chipped crown straddle the actual cap triangle, even on tilted beds.
        private static void DepositChip(Part part, int cap, float along, float size)
        {
            float3 a = part.P[cap], b = part.P[cap + 15], c = part.P[cap + 12];
            float3 edge = b - a;
            float3 up = math.normalizesafe(math.cross(edge, c - a));
            if (math.abs(up.y) < 0.72f) return;
            if (up.y < 0f) up = -up;
            float3 axis = math.normalize(edge) * size;
            float3 cross = math.cross(up, axis) * 0.62f;
            float3 centre = math.lerp(math.lerp(a, b, along), c, 0.16f);
            int start = part.Add(centre - axis, Tint(0.64f, 1f), float2.zero);
            part.Add(centre + cross, Tint(0.79f, 1f), float2.zero);
            part.Add(centre + axis * 0.74f, Tint(0.86f, 1f), float2.zero);
            part.Add(centre - cross, Tint(0.71f, 1f), float2.zero);
            int peak = part.Add(centre + up * (size * 0.56f) + axis * 0.24f, Tint(1.13f, 1f), float2.zero);
            int keel = part.Add(centre - up * (size * 0.54f), Tint(0.46f, 1f), float2.zero);
            for (int i = 0; i < 4; i++)
            {
                int u = start + i, v = start + (i + 1) % 4;
                part.Tri(u, v, peak, centre);
                part.Tri(u, v, keel, centre);
            }
        }

        // Two closed wedges share an oblique fracture. Inset caps leave a light-catching bevel
        // and a dark V-shaped joint without a decal or a separate renderer.
        private static void FracturedBed(MeshData data, float3 centre, float3 radius, float yaw, float dip,
            ref Pcg32 rng)
        {
            float fault = Signed(ref rng) * 0.24f;
            float skew = Signed(ref rng) * 0.26f;
            float throwM = Signed(ref rng) * radius.y * 0.36f;
            quaternion turn = quaternion.RotateY(yaw);
            var part = s_rockPart;
            part.Clear();
            const int sides = 6;
            for (int side = -1; side <= 1; side += 2)
            {
                int start = part.P.Count;
                float mid = (fault + side) * 0.5f;
                float offset = side * throwM;
                float wear = 0.56f + rng.NextFloat() * 0.31f;
                float pitch = Signed(ref rng) * 0.24f;
                float shear = Signed(ref rng) * 0.27f;
                // A slipped half exposes its neighbour's fracture. The outer end thins
                // towards the foot while the joint retains the thickness of the parent bed.
                float slip = math.clamp(offset / radius.y, -0.31f, 0.31f);
                float coreX = (mid + slip * skew) * radius.x;
                float3 inside = centre + math.mul(turn, new float3(coreX,
                    offset + coreX * dip + pitch * slip * radius.y, slip * radius.z));
                for (int i = 0; i < sides; i++)
                {
                    float2 corner = i switch
                    {
                        0 => new float2(fault + side * 0.024f, -1f),
                        1 => new float2(side * 0.72f, -0.94f),
                        2 => new float2(side, -0.42f),
                        3 => new float2(side * 0.94f, 0.63f),
                        4 => new float2(side * 0.64f, 0.95f),
                        _ => new float2(fault + side * 0.024f, 1f),
                    };
                    float chip = Signed(ref rng) * 0.15f;
                    if (i != 0 && i != 5)
                    {
                        corner.x += Signed(ref rng) * 0.115f;
                        corner.y += Signed(ref rng) * 0.12f;
                    }
                    for (int level = 0; level < 3; level++)
                    {
                        // Scallop the exposed end and lower one shoulder along the joint.
                        float loss = math.saturate(-chip * 5f + side * pitch);
                        float extent = level == 0 ? 0.84f : level == 1 ? 1f - loss * 0.17f : wear + chip * 0.68f;
                        // Break the long edge between the fault and the outer shoulder.
                        if (i == 1 || i == 4)
                            extent *= 1f - (0.12f + loss * 0.22f) * (level == 0 ? 0.4f : 1f);
                        float2 p = math.lerp(new float2(mid, 0f), corner, extent);
                        p.y += slip + (level == 2 ? shear : 0f);
                        p.x += p.y * skew;
                        float h = level == 0 ? -1f : level == 1 ? 0.32f : 1f;
                        h *= 1f - 0.47f * math.smoothstep(0.34f, 1f, math.abs(p.x));
                        h += pitch * p.y - (level == 0 ? 0f : loss * 0.32f);
                        p *= radius.xz;
                        float y = offset + dip * p.x + radius.y * (h + chip);
                        float tone = level == 0 ? 0.43f : level == 2 ? 1.04f : i == 0 || i == 5 ? 0.54f : 0.84f;
                        float3 point = centre + math.mul(turn, new float3(p.x, y, p.y));
                        part.Add(point, WeatheredStone(point, tone), float2.zero);
                    }
                }
                // Join the two recessed shoulders directly so the cap cannot bridge the notch.
                for (int cap = start; cap <= start + 2; cap += 2)
                {
                    part.Tri(cap + 3, cap + 6, cap + 9, inside);
                    part.Tri(cap + 3, cap + 9, cap + 12, inside);
                    part.Tri(cap, cap + 3, cap + 12, inside);
                    part.Tri(cap, cap + 12, cap + 15, inside);
                }
                for (int i = 0; i < sides; i++)
                {
                    int a = start + i * 3, b = start + (i + 1) % sides * 3;
                    for (int j = 0; j < 2; j++)
                    {
                        part.Tri(a + j, b + j, a + j + 1, inside);
                        part.Tri(b + j, b + j + 1, a + j + 1, inside);
                    }
                }
                float size = math.min(radius.z * 0.18f, 0.48f);
                DepositChip(part, start + 2, 0.24f + pitch * 0.37f, size * wear);
                if (offset <= 0f) DepositChip(part, start + 2, 0.51f, size * 0.46f);
            }
            data.EmitSmooth(part, 0, s_archFinish, weathered: true);
        }

        internal static Mesh BuildFormation(Formation kind, ulong seed, Func<float, float, float> ground = null,
            float ridgeHeight = 1f)
        {
            var data = new MeshData();
            var rng = new Pcg32(seed ^ Salt, (ulong)kind);
            float lean = Signed(ref rng) * 0.16f;
            void Block(float3 centre, float3 radii, float tilt, float beds)
            {
                if (kind == Formation.Range)
                {
                    centre.y *= ridgeHeight;
                    radii.y *= ridgeHeight;
                }
                Rock(data, centre, radii, quaternion.RotateZ(tilt), 3, 6, ref rng, 0.85f, beds,
                    kind == Formation.Range ? 5 : 0, radialCuts: true);
            }

            switch (kind)
            {
                case Formation.Arch:
                    // Sweep one closed section around the void so collision has no seams across the soffit.
                    var part = new Part();
                    const int sides = 9;
                    float3 previous = default;
                    for (int k = 0; k <= 14; k++)
                    {
                        float angle = math.clamp(k - 1, 0, 12) * (math.PI / 12f);
                        float3 outward = new float3(math.cos(angle), math.sin(angle), 0f);
                        float3 centre = outward * 6f + new float3(0f, k == 0 || k == 14 ? -6f : 2f, 0f);
                        centre.x += lean * centre.y;
                        centre.z = 0.65f * math.sin(angle * 2f);
                        float width = 3.1f - 1.6f * outward.y + 0.25f * outward.x;
                        int start = k * sides;
                        for (int j = 0; j < sides; j++)
                        {
                            float a = j * (2f * math.PI / sides);
                            float3 radial = outward * math.cos(a) + new float3(0f, 0f, 1.3f * math.sin(a));
                            part.Add(centre + radial * width * (1f + 0.14f * Signed(ref rng)),
                                Tint(0.72f + 0.28f * math.saturate(radial.y + 0.35f), 1f), float2.zero);
                        }
                        for (int j = 0; j < sides; j++)
                        {
                            int u = start + j, v = start + (j + 1) % sides;
                            if (k > 0)
                            {
                                float3 inside = (previous + centre) * 0.5f;
                                part.Tri(u - sides, v - sides, u, inside);
                                part.Tri(v - sides, v, u, inside);
                            }
                            if ((k == 0 || k == 14) && j > 0 && j < sides - 1)
                                part.Tri(start, u, v, centre + new float3(0f, 1f, 0f));
                        }
                        previous = centre;
                    }
                    data.EmitFaceted(part, 0, FacetCos, s_archFinish);
                    Block(new float3(-7f, 1f, 1f), new float3(3f, 6f, 4f), -0.2f, 1.3f);
                    Block(new float3(6.7f, 3f, 0f), new float3(3.6f, 8f, 4.6f), -0.17f, 1.4f);
                    Block(new float3(4f, 8.2f, 0f), new float3(6f, 1.9f, 3.6f), -0.09f, 0.9f);
                    Block(new float3(-6f, 6.1f, -0.3f), new float3(3.8f, 1.5f, 3f), 0.21f, 0.6f);
                    FracturedBed(data, new float3(-7.5f, 3.7f, -2.4f), new float3(3.5f, 0.95f, 2.6f), 0.3f, 0.19f, ref rng);
                    FracturedBed(data, new float3(7.4f, 5.2f, -2.5f), new float3(3.9f, 1.2f, 2.7f), -0.16f, -0.2f, ref rng);
                    FracturedBed(data, new float3(5.7f, 8.6f, -2.2f), new float3(3.8f, 1.18f, 2.3f), 0.38f, -0.28f, ref rng);
                    break;
                case Formation.Shelf:
                    Block(new float3(-3f + Signed(ref rng) * 0.6f, 2f, Signed(ref rng) * 0.4f),
                        new float3(5f + Signed(ref rng) * 0.5f, 12f, 6f + Signed(ref rng) * 0.5f), lean, 2f);
                    // Split the nose across a joint. Offset the two lips in depth and keep the passage open.
                    float dip = lean * 0.5f;
                    ShelfCourse(data, new float3(-0.8f, 7.3f, 0f), new float3(8.6f, 1.7f, 5.4f), dip, ref rng);
                    ShelfCourse(data, new float3(4.6f, 8.1f, -2.1f), new float3(6.1f, 1.05f, 3.6f), dip, ref rng);
                    ShelfCourse(data, new float3(3.5f, 7.3f, -4.4f), new float3(4.7f, 0.64f, 2.7f), dip, ref rng);
                    ShelfCourse(data, new float3(3.2f, 8.9f, 2.6f), new float3(6.6f, 1.3f, 3.8f), dip, ref rng);
                    ShelfCourse(data, new float3(-2.2f, 9.8f, -0.7f), new float3(7.9f, 1.45f, 5.7f), dip, ref rng);
                    ShelfCourse(data, new float3(-3.6f, 11.7f, 0.6f), new float3(6.6f, 1.3f, 4.7f), dip, ref rng);
                    ShelfCourse(data, new float3(-2.8f, 5.7f, -3.4f), new float3(4.9f, 0.85f, 3.6f), dip, ref rng);
                    FracturedBed(data, new float3(-4.7f, 2.1f, -4.1f), new float3(4.2f, 1.32f, 2.6f), -0.28f, dip + 0.3f, ref rng);
                    FracturedBed(data, new float3(-3.3f, 4.4f, -4.7f), new float3(3.6f, 0.94f, 2.4f), 0.13f, dip + 0.21f, ref rng);
                    FracturedBed(data, new float3(4.6f, 7.35f, -5.4f), new float3(4.1f, 0.53f, 2.5f), 0.17f, dip - 0.14f, ref rng);
                    FracturedBed(data, new float3(2.6f, 9.2f, -4.3f), new float3(4.8f, 0.76f, 2.3f), -0.23f, dip - 0.09f, ref rng);
                    break;
                case Formation.Range:
                    // Offset the secondary ridge in depth and leave a saddle before the last tooth.
                    Block(new float3(-3f, 9f, 0f), new float3(8f, 24f, 7f), lean, 3f);
                    Block(new float3(-10f + Signed(ref rng) * 1.2f, 4f, 3f + Signed(ref rng) * 0.8f),
                        new float3(6f + Signed(ref rng) * 0.8f, 15f + Signed(ref rng) * 2.5f, 5f), -0.23f + Signed(ref rng) * 0.08f, 2f);
                    Block(new float3(3f + Signed(ref rng) * 1.0f, 6f, -4f + Signed(ref rng) * 0.8f),
                        new float3(5f + Signed(ref rng) * 0.7f, 18f + Signed(ref rng) * 2.8f, 5f), 0.14f + Signed(ref rng) * 0.08f, 3f);
                    Block(new float3(11f + Signed(ref rng) * 1.2f, 2f, -2f + Signed(ref rng) * 0.8f),
                        new float3(5f + Signed(ref rng) * 0.8f, 12f + Signed(ref rng) * 2.2f, 6f), lean, 2f);
                    Block(new float3(2f, 0f, 5f), new float3(9f, 9f + Signed(ref rng) * 1.5f, 5f), -0.45f + Signed(ref rng) * 0.10f, 1.5f);
                    Block(new float3(-13f + Signed(ref rng) * 0.9f, 6f, -3f),
                        new float3(3.6f, 19f + Signed(ref rng) * 2.6f, 4f), 0.11f + Signed(ref rng) * 0.08f, 2.1f);
                    // Recede behind the saddle. Vary the skyline without moving the footprint.
                    Block(new float3(9f, 7f, 7f), new float3(4f, 15f + 4f * Signed(ref rng), 4f), -0.14f + Signed(ref rng) * 0.08f, 2.3f);
                    Block(new float3(-6f, 4f, -7f), new float3(6f, 11f + Signed(ref rng) * 2.0f, 4f), 0.32f + Signed(ref rng) * 0.08f, 1.7f);
                    // Large staggered shoulders keep their silhouette at vista distance.
                    void Terrace(float x, float y, float z, float width, float depth)
                    {
                        FracturedBed(data, new float3(x, (y + Signed(ref rng)) * ridgeHeight, z),
                            new float3(width, depth * 0.67f * ridgeHeight, depth),
                            Signed(ref rng) * 0.53f, (lean - math.sign(x) * 0.31f) * ridgeHeight, ref rng);
                    }
                    Terrace(-9f, 9f, -4.4f, 7.2f, 5f);
                    Terrace(-8f, 14f, -2f, 6.6f, 4.4f);
                    Terrace(-3f, 19f, -1.3f, 5.7f, 4.6f);
                    Terrace(4f, 11f, -5.3f, 6.5f, 4.7f);
                    Terrace(10.6f, 6f, -4f, 6.1f, 4.8f);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind));
            }
            // Short, broken fans at the foot of each rib. Sample each stone on the actual slope
            // and keep the arch passage and the shelf's sheltered side open.
            void Fan(float x, float z, float spread)
            {
                float turn = -math.atan2(math.sign(z), spread);
                for (int j = 0; j < 6; j++)
                {
                    float run = j < 3 ? j : 1.75f + rng.NextFloat() * 1.96f;
                    float size = j < 3 ? 1f - j * 0.28f : 0.12f + rng.NextFloat() * 0.21f;
                    float scatter = j < 3 ? 0.68f : 1.85f;
                    float px = x + spread * run + Signed(ref rng) * scatter;
                    float pz = z + math.sign(z) * (run * 1.36f + Signed(ref rng) * scatter);
                    float y = ground?.Invoke(px, pz) ?? 0f;
                    if (j >= 3)
                    {
                        // The finer tail has lost the parent joint and lies lower against the slope.
                        Rock(data, new float3(px, y, pz), new float3(2.1f, 1.07f, 1.58f) * size,
                            quaternion.RotateY(turn + Signed(ref rng)), 0, 2, ref rng, 0.6f, 0f, 0, radialCuts: true);
                        continue;
                    }
                    FracturedBed(data, new float3(px, y, pz), new float3(2.55f, 1.46f, 1.84f) * size,
                        turn + Signed(ref rng) * 0.68f, -0.18f + Signed(ref rng) * 0.13f, ref rng);
                }
            }
            if (kind == Formation.Range)
            {
                Fan(-10f, -6f, -0.9f);
                Fan(4f, -7f, 1.3f);
                Fan(-4f, 6f, -1.1f);
                Fan(11f, 7f, 0.5f);
            }
            else
            {
                Fan(-6f, -3.5f, -0.75f);
                Fan(-5f, 4f, -0.9f);
                if (kind == Formation.Arch) Fan(7f, -3f, 0.6f);
            }
            return data.ToMesh(kind.ToString(), false);
        }

        private static void BuildBoulder(MeshData data, ref Pcg32 rng, int variant)
        {
            // Vary strongly across low flat slab, tall angular crag, erratic, twin interlocking rocks, and 3-stone cluster.
            int style = variant % 5;
            float3 radii = style switch
            {
                0 => new float3(0.52f, 0.24f, 0.44f),
                1 => new float3(0.36f, 0.50f, 0.34f),
                2 => new float3(0.46f, 0.36f, 0.30f),
                3 => new float3(0.38f, 0.42f, 0.36f),
                _ => new float3(0.48f, 0.30f, 0.40f),
            };
            radii *= new float3(0.84f + rng.NextFloat() * 0.28f, 0.84f + rng.NextFloat() * 0.30f, 0.84f + rng.NextFloat() * 0.28f);
            float3 centre = new float3(Signed(ref rng) * 0.06f, radii.y * 0.58f, Signed(ref rng) * 0.06f);
            quaternion mainQ = math.mul(quaternion.RotateY(rng.NextFloat() * 6.28f),
                quaternion.RotateZ(Signed(ref rng) * 0.22f));
            Rock(data, centre, radii, mainQ, 2, 4 + (int)rng.NextUInt(7), ref rng, 0.1f + rng.NextFloat() * 0.4f, 0f, 0);

            int companions = style == 3 ? 1 : 1 + (int)rng.NextUInt(3);
            float turn = rng.NextFloat() * math.PI * 2f;
            for (int i = 0; i < companions; i++)
            {
                float a = turn + i * (1.8f + rng.NextFloat() * 1.4f);
                float r = style == 3 ? 0.28f + rng.NextFloat() * 0.09f : 0.15f + rng.NextFloat() * 0.14f;
                float reach = radii.x * (style == 3 ? 0.58f : 0.72f) + r * 0.42f;
                Rock(data, new float3(math.cos(a) * reach, r * (0.28f + rng.NextFloat() * 0.16f), math.sin(a) * reach * 0.85f),
                    new float3(r, r * (0.60f + rng.NextFloat() * 0.42f), r * (0.76f + rng.NextFloat() * 0.32f)),
                    quaternion.RotateY(a + rng.NextFloat()), 1, 3 + (int)rng.NextUInt(4), ref rng, 0.2f, 0f, 0);
            }
        }

        private static void BuildTor(MeshData data, ref Pcg32 rng, int variant)
        {
            // Joint-bounded granite weathers into cushions: 1..3 stacked upper tiers with overhangs and fallen talus blocks.
            int stack = 1 + (variant % 3);
            bool flatTable = (variant & 4) != 0;
            float3 r = (flatTable ? new float3(0.50f, 0.16f, 0.42f) : new float3(0.44f, 0.21f, 0.38f))
                       * (0.86f + rng.NextFloat() * 0.22f);
            float cy = r.y * 0.55f;
            Rock(data, new float3(0f, cy, 0f), r, quaternion.RotateY(rng.NextFloat() * 6.28f), 2, 2 + (int)rng.NextUInt(3), ref rng, 1.2f, 0f, 0);
            float y = cy + r.y * 0.8f;
            for (int i = 0; i < stack; i++)
            {
                r *= new float3(0.68f + rng.NextFloat() * 0.18f, 0.80f + rng.NextFloat() * 0.26f, 0.68f + rng.NextFloat() * 0.18f);
                cy = y + r.y * 0.68f;
                Rock(data, new float3(Signed(ref rng) * 0.12f, cy, Signed(ref rng) * 0.12f), r,
                    quaternion.RotateY(rng.NextFloat() * 6.28f), 2, 2 + (int)rng.NextUInt(3), ref rng, 1.2f, 0f, 0);
                y = cy + r.y * 0.72f;
            }

            int fallen = (int)rng.NextUInt(3);
            for (int f = 0; f < fallen; f++)
            {
                float a = rng.NextFloat() * 6.28f;
                float fr = 0.11f + rng.NextFloat() * 0.08f;
                Rock(data, new float3(math.cos(a) * (0.40f + rng.NextFloat() * 0.16f), 0.06f, math.sin(a) * (0.38f + rng.NextFloat() * 0.14f)),
                    new float3(fr, fr * 0.72f, fr * 0.86f), quaternion.RotateY(a), 1, 3, ref rng, 0.6f, 0f, 0);
            }
        }

        private static void BuildSlabs(MeshData data, ref Pcg32 rng)
        {
            float strike = rng.NextFloat() * math.PI * 2f;
            float dip = math.radians(38f + rng.NextFloat() * 26f);
            quaternion q = math.mul(quaternion.RotateY(strike), quaternion.RotateX(-dip));
            float3 normal = math.mul(q, new float3(0f, 1f, 0f));
            int plates = 2 + (int)rng.NextUInt(5);
            for (int i = 0; i < plates; i++)
            {
                float f = i - (plates - 1) * 0.5f;
                float3 r = new float3(0.34f + rng.NextFloat() * 0.14f, 0.04f + rng.NextFloat() * 0.035f, 0.26f + rng.NextFloat() * 0.10f) *
                           (1f - 0.07f * math.abs(f));
                float3 c = normal * (f * (0.09f + rng.NextFloat() * 0.05f))
                           + new float3(Signed(ref rng) * 0.09f, 0.16f + 0.08f * rng.NextFloat(), Signed(ref rng) * 0.06f);
                Rock(data, c, r, q, 2, 4 + (int)rng.NextUInt(3), ref rng, 0f, 0f, 0);
            }
        }

        private static void BuildLedge(MeshData data, ref Pcg32 rng)
        {
            float3 radii = new float3(0.42f + rng.NextFloat() * 0.16f, 0.24f + rng.NextFloat() * 0.22f, 0.34f + rng.NextFloat() * 0.16f);
            float bedStep = 0.065f + rng.NextFloat() * 0.045f;
            Rock(data, new float3(0f, radii.y * 0.5f, 0f), radii, quaternion.RotateY(rng.NextFloat() * 6.28f), 3, 4 + (int)rng.NextUInt(3), ref rng, 1.6f, bedStep, 0);
            int chips = 1 + (int)rng.NextUInt(3);
            for (int i = 0; i < chips; i++)
            {
                float a = rng.NextFloat() * 6.28f;
                float cr = 0.12f + rng.NextFloat() * 0.12f;
                Rock(data, new float3(math.cos(a) * (0.38f + rng.NextFloat() * 0.16f), 0.05f, math.sin(a) * (0.34f + rng.NextFloat() * 0.12f)),
                    new float3(cr, cr * 0.55f, cr * 0.82f), quaternion.RotateY(a), 2, 4, ref rng, 1.6f, bedStep, 0);
            }
        }

        private static void BuildCobbles(MeshData data, ref Pcg32 rng)
        {
            float turn = rng.NextFloat() * math.PI * 2f;
            float baseScale = 0.80f + rng.NextFloat() * 0.38f;
            Rock(data, new float3(Signed(ref rng) * 0.05f, 0.12f, Signed(ref rng) * 0.05f),
                new float3(0.25f, 0.17f, 0.21f) * baseScale, quaternion.RotateY(turn), 2, 0, ref rng, 0.2f, 0f, 0);
            int count = 4 + (int)rng.NextUInt(8);
            for (int i = 0; i < count; i++)
            {
                float a = turn + i * GoldenAngle + Signed(ref rng) * 0.28f;
                float reach = 0.20f + 0.26f * math.sqrt((i + 0.5f) / count);
                float r = 0.07f + rng.NextFloat() * 0.10f;
                Rock(data, new float3(math.cos(a) * reach, r * 0.35f, math.sin(a) * reach), new float3(r, r * (0.50f + rng.NextFloat() * 0.28f), r * (0.72f + rng.NextFloat() * 0.30f)),
                    quaternion.RotateY(a), r > 0.12f ? 2 : 1, 0, ref rng, 0.2f, 0f, 0);
            }

            Rock(data, new float3(Signed(ref rng) * 0.10f, 0.30f + rng.NextFloat() * 0.08f, Signed(ref rng) * 0.10f),
                new float3(0.11f + rng.NextFloat() * 0.06f, 0.10f + rng.NextFloat() * 0.04f, 0.10f + rng.NextFloat() * 0.04f),
                quaternion.RotateY(turn + 1f), 1, 0, ref rng, 0.2f, 0f, 0);
        }

        private static void BuildFluted(MeshData data, ref Pcg32 rng)
        {
            float3 radii = new float3(0.38f + rng.NextFloat() * 0.18f, 0.32f + rng.NextFloat() * 0.18f, 0.34f + rng.NextFloat() * 0.14f);
            int flutes = 6 + (int)rng.NextUInt(9);
            Rock(data, new float3(0f, radii.y * 0.55f, 0f), radii, quaternion.RotateY(rng.NextFloat() * 6.28f), 3, 1 + (int)rng.NextUInt(3), ref rng, 0.6f, 0f, flutes);
            int extras = 1 + (int)rng.NextUInt(2);
            for (int i = 0; i < extras; i++)
            {
                float a = rng.NextFloat() * 6.28f;
                float er = 0.14f + rng.NextFloat() * 0.10f;
                Rock(data, new float3(math.cos(a) * 0.44f, 0.08f, math.sin(a) * 0.38f),
                    new float3(er, er * 0.85f, er * 0.90f), quaternion.RotateY(a), 2, 1, ref rng, 0.6f, 0f, 5 + (int)rng.NextUInt(5));
            }
        }

        private static void Rock(MeshData data, float3 centre, float3 radii, int detail, int cuts, ref Pcg32 rng,
            float upBias = 0.2f) =>
            Rock(data, centre, radii, quaternion.identity, detail, cuts, ref rng, upBias, 0f, 0);

        // A noise-displaced ellipsoid cut by random planes: the cuts are the flat chiselled faces, what is left
        // between them stays rounded, and the angle-limited normals keep the edges between the two crisp.
        // bedM > 0 steps the sides into strata of that thickness; flutes > 0 runs that many grooves down from the crest.
        // The shape is built in the rock's own axes and turned by `rotation` before it is placed.
        private static void Rock(MeshData data, float3 centre, float3 radii, quaternion rotation, int detail, int cuts,
            ref Pcg32 rng, float upBias, float bedM, int flutes, bool radialCuts = false)
        {
            Ico ico = Ico.Get(detail);
            int vertCount = ico.Vertices.Length;
            if (s_rockLocal.Length < vertCount) s_rockLocal = new float3[vertCount];
            float3[] local = s_rockLocal;
            float3 offset = new float3(rng.NextFloat(), rng.NextFloat(), rng.NextFloat()) * 53f;
            for (int i = 0; i < vertCount; i++)
            {
                float3 d = ico.Vertices[i];
                float swell = 1f + 0.2f * noise.snoise(d * 1.3f + offset) + 0.07f * noise.snoise(d * 3.4f + offset);
                if (radialCuts && flutes > 0)
                {
                    // Broad winding gullies divide the shoulders and flare into spurs at the foot.
                    float azimuth = math.atan2(d.z, d.x) * flutes + offset.x;
                    float warp = noise.snoise(d * new float3(1.8f, 0.85f, 1.8f) + offset);
                    float channel = math.smoothstep(0.08f, 1f, math.cos(azimuth + d.y * 1.8f + warp * 1.35f));
                    float exposure = math.smoothstep(-0.58f, 0.12f, d.y) * math.saturate(math.lengthsq(d.xz) * 6f);
                    swell *= 1f - 0.28f * channel * exposure;
                    d.xz *= 1.24f - 0.57f * math.smoothstep(-0.24f, 0.94f, d.y);
                }
                else if (flutes > 0)
                {
                    // Rain runs off the crest, so the grooves are deepest high on the rock and die out toward its foot.
                    float around = math.atan2(d.z, d.x);
                    float groove = math.pow(0.5f + 0.5f * math.cos(around * flutes + offset.x), 6f);
                    swell -= 0.26f * groove * math.smoothstep(-0.3f, 0.5f, d.y) * math.saturate(math.length(d.xz) * 3f);
                }

                local[i] = d * radii * swell;
                if (bedM > 0f)
                {
                    // Soft beds weather back between hard ones: the block reads as stacked strata, not a lump.
                    float bed = math.frac((local[i].y + radii.y) / bedM + offset.y * 0.01f);
                    float soft = math.smoothstep(0.5f, 0.7f, bed) * (1f - math.smoothstep(0.88f, 1f, bed));
                    local[i].x *= 1f - 0.2f * soft;
                    local[i].z *= 1f - 0.2f * soft;
                }
            }

            for (int c = 0; c < cuts; c++)
            {
                float3 dir = math.normalize(new float3(Signed(ref rng), Signed(ref rng) * 0.8f + upBias, Signed(ref rng)) + 1e-3f);
                float reach = 0f;
                for (int i = 0; i < vertCount; i++)
                {
                    reach = math.max(reach, math.dot(local[i], dir));
                }

                float keep = reach * (0.7f + rng.NextFloat() * 0.2f);
                for (int i = 0; i < vertCount; i++)
                {
                    float over = math.dot(local[i], dir) - keep;
                    if (over > 0f)
                    {
                        // On elongated formations orthogonal projection folds steep faces over adjacent beds.
                        if (radialCuts)
                        {
                            // Retain some of the original crest instead of cutting a perfectly planar summit.
                            float cut = flutes > 0 ? 0.64f : 0.88f;
                            local[i] *= 1f - cut * over / (keep + over);
                        }
                        else local[i] -= dir * over;
                    }
                }
            }

            bool turned = !rotation.Equals(quaternion.identity);
            var part = s_rockPart;
            part.Clear();
            float top = centre.y + radii.y;
            for (int i = 0; i < vertCount; i++)
            {
                float3 v = local[i];
                float3 p = centre + (turned ? math.mul(rotation, v) : v);
                // Contact darkening where the rock meets the ground, and soft strata bands up its side.
                float tone = math.lerp(0.62f, 1f, math.saturate(p.y / (top * 0.45f)));
                float bed = math.frac(p.y / top * 3.2f + noise.snoise(p * 2.3f + offset) * 0.25f);
                tone *= math.lerp(0.93f, 1.05f, math.smoothstep(0.4f, 0.6f, bed));
                // A faceted rock splits each source vertex into several corners. Sample patch noise
                // once here and carry its strength in alpha until each corner has its own normal.
                float patch = noise.snoise(p * 2.6f + offset) * 0.5f + 0.5f;
                part.Add(p, Tint(tone, math.smoothstep(0.3f, 0.5f, patch)), float2.zero);
            }

            for (int t = 0; t < ico.Triangles.Length; t += 3)
            {
                part.Tri(ico.Triangles[t], ico.Triangles[t + 1], ico.Triangles[t + 2], centre);
            }

            for (int f = 0; f < part.T.Count / 3; f++)
            {
                // Consume the same stream for later blocks even when the face tint is suppressed.
                float variation = rng.NextFloat();
                if (!radialCuts) part.FaceTone.Add(0.97f + variation * 0.06f);
            }

            if (radialCuts) data.EmitSmooth(part, 0, s_rockFinish, weathered: true);
            else data.EmitFaceted(part, 0, FacetCos, s_rockFinish);
        }

        // ---- crystals ------------------------------------------------------------------------------------------

        private static void BuildCrystals(MeshData data, ref Pcg32 rng)
        {
            float turn = rng.NextFloat() * math.PI * 2f;
            int style = (int)rng.NextUInt(4);
            // Style 0: tall central spire; 1: twin crossed main shafts; 2: wide fan spray; 3: compact druzy cluster.
            float mainH = style == 3 ? 0.62f + rng.NextFloat() * 0.18f : 0.86f + rng.NextFloat() * 0.18f;
            float mainR = 0.105f + rng.NextFloat() * 0.055f;
            Shaft(data, float3.zero, turn, math.radians(4f + rng.NextFloat() * 14f), mainR, mainH, ref rng);
            if (style == 1)
            {
                Shaft(data, new float3(math.cos(turn + 2.4f) * 0.08f, 0f, math.sin(turn + 2.4f) * 0.08f),
                    turn + 2.4f, math.radians(16f + rng.NextFloat() * 16f), mainR * 0.82f, mainH * 0.84f, ref rng);
            }

            int count = style == 3 ? 5 + (int)rng.NextUInt(4) : 2 + (int)rng.NextUInt(5);
            for (int i = 0; i < count; i++)
            {
                float a = turn + 0.7f + (i + Signed(ref rng) * 0.4f) * math.PI * 2f / count;
                float reach = 0.10f + rng.NextFloat() * 0.14f;
                float height = 0.24f + rng.NextFloat() * (style == 2 ? 0.56f : 0.40f);
                float tilt = math.radians((style == 2 ? 22f : 12f) + rng.NextFloat() * 24f);
                Shaft(data, new float3(math.cos(a) * reach, 0f, math.sin(a) * reach), a,
                    tilt, 0.042f + rng.NextFloat() * 0.052f, height, ref rng);
            }
        }

        // A hexagonal prism with an off-centre point, tilted away from the cluster along azimuth `away`.
        private static void Shaft(MeshData data, float3 foot, float away, float tilt, float radius, float height, ref Pcg32 rng,
            int subMesh = 0, float buried = 0.14f)
        {
            const int sides = 6;
            float3 outward = new float3(math.cos(away), 0f, math.sin(away));
            quaternion lean = quaternion.AxisAngle(math.normalize(math.cross(new float3(0f, 1f, 0f), outward)), tilt);
            float spin = rng.NextFloat() * math.PI;
            float shoulder = height * (0.74f + rng.NextFloat() * 0.1f);
            var part = s_partC;
            part.Clear();
            for (int ring = 0; ring < 2; ring++)
            {
                for (int k = 0; k < sides; k++)
                {
                    float a = spin + k * math.PI * 2f / sides;
                    float r = radius * (ring == 0 ? 1.05f : 0.92f);
                    // Buried foot: the shaft leans, so its low side must still reach under the ground.
                    float3 p = new float3(math.cos(a) * r, ring == 0 ? -buried : shoulder, math.sin(a) * r);
                    part.Add(foot + math.mul(lean, p), Tint(ring == 0 ? 0.6f : 1.02f, ring == 0 ? 1f : 0.55f), float2.zero);
                }
            }

            float3 point = new float3(Signed(ref rng) * radius * 0.3f, height, Signed(ref rng) * radius * 0.3f);
            int tip = part.Add(foot + math.mul(lean, point), Tint(1.18f, 0f), float2.zero);
            float3 inside = foot + math.mul(lean, new float3(0f, shoulder * 0.5f, 0f));
            for (int k = 0; k < sides; k++)
            {
                int next = (k + 1) % sides;
                float tone = 0.88f + rng.NextFloat() * 0.24f; // each facet catches the light differently
                part.Tri(k, next, sides + k, inside);
                part.FaceTone.Add(tone);
                part.Tri(next, sides + next, sides + k, inside);
                part.FaceTone.Add(tone);
                part.Tri(sides + k, sides + next, tip, inside);
                part.FaceTone.Add(tone * 1.06f);
            }

            data.EmitFaceted(part, subMesh, FacetCos, null);
        }

        // ---- deadwood, swamp and dry-land plants ---------------------------------------------------------------

        private static void BuildSnag(MeshData data, ref Pcg32 rng)
        {
            float3 lean = new float3(Signed(ref rng) * 0.20f, 0f, Signed(ref rng) * 0.20f);
            float h = 0.66f + rng.NextFloat() * 0.36f;
            float3[] spine = TrunkSpine(lean, h, ref rng);
            var wood = s_partA;
            wood.Clear();
            float snagGirth = 0.050f + rng.NextFloat() * 0.020f;
            float snagTipScale = 0.40f + rng.NextFloat() * 0.20f;
            Tube(wood, spine, 7, (i, k) => TrunkRadius(snagGirth, i / (float)(spine.Length - 1), k)
                * (i == spine.Length - 1 ? snagTipScale : 1f), BarkColor);
            int stubs = 2 + (int)rng.NextUInt(4);
            float turn = rng.NextFloat() * math.PI * 2f;
            for (int b = 0; b < stubs; b++)
            {
                float t = 0.28f + rng.NextFloat() * 0.58f;
                float a = turn + b * (1.7f + rng.NextFloat() * 1.1f);
                float reach = 0.12f + rng.NextFloat() * 0.18f;
                float3 from = SpineAt(spine, t);
                float3 elbow = from + new float3(math.cos(a) * reach * 0.55f, Signed(ref rng) * 0.04f + 0.02f, math.sin(a) * reach * 0.55f);
                float3 tip = from + new float3(math.cos(a) * reach, 0.04f + rng.NextFloat() * 0.14f, math.sin(a) * reach);
                Tube(wood, new[] { from, elbow, tip }, 4, (i, _) => i == 0 ? 0.024f : i == 1 ? 0.016f : 0.007f, BarkColor);
            }

            data.EmitSmooth(wood, 0, null);
        }

        private static void BuildLog(MeshData data, ref Pcg32 rng)
        {
            float radius = 0.085f + rng.NextFloat() * 0.035f;
            const int rings = 7;
            float bend = Signed(ref rng) * 0.09f;
            float taper = 0.60f + rng.NextFloat() * 0.28f;
            float lenHalf = 0.36f + rng.NextFloat() * 0.08f;
            var spine = new float3[rings + 1];
            spine[0] = new float3(-lenHalf, radius * 0.7f, 0f);
            for (int i = 0; i < rings; i++)
            {
                float t = i / (float)(rings - 1);
                spine[i + 1] = new float3(-lenHalf + 0.004f + (lenHalf * 2f - 0.004f) * t, radius * (0.7f - 0.15f * t), bend * math.sin(t * math.PI));
            }

            var wood = new Part();
            Tube(wood, spine, 8,
                (i, k) => i == 0 ? 0.004f : radius * math.lerp(1f, taper, (i - 1) / (float)(rings - 1)) * (1f + 0.06f * math.sin(k * 2.4f + i)),
                (p, k) => Tint(math.lerp(0.62f, 1f, math.saturate(p.y / 0.12f)) * (1f + 0.07f * math.sin(k * 2.1f + p.x * 9f)),
                    1f - 0.7f * math.saturate((p.y - 0.1f) / 0.08f)), 0f);

            int stubs = 1 + (int)rng.NextUInt(2);
            for (int s = 0; s < stubs; s++)
            {
                float sx = -0.22f + rng.NextFloat() * 0.44f;
                float sz = Signed(ref rng) * 0.18f;
                var stub = new[]
                {
                    new float3(sx, radius * 0.6f, 0f),
                    new float3(sx + Signed(ref rng) * 0.05f, 0.22f, sz * 0.45f),
                    new float3(sx + Signed(ref rng) * 0.08f, 0.36f + rng.NextFloat() * 0.14f, sz),
                };
                Tube(wood, stub, 5, (i, k) => 0.028f * math.lerp(1f, 0.45f, i * 0.5f), (p, k) => Tint(0.85f, 1f), 0f);
            }

            data.EmitSmooth(wood, 0, null);
        }

        private static void BuildSwampTree(MeshData data, ref Pcg32 rng)
        {
            float3 lean = new float3(Signed(ref rng) * 0.12f, 0f, Signed(ref rng) * 0.12f);
            float h = 0.54f + rng.NextFloat() * 0.16f;
            float3[] spine = TrunkSpine(lean, h, ref rng);
            float3 top = spine[spine.Length - 1];
            float3 crownCentre = top + new float3(Signed(ref rng) * 0.06f, 0.08f, Signed(ref rng) * 0.06f);

            var lobes = new List<Lobe> { new Lobe(crownCentre, new float3(0.28f + rng.NextFloat() * 0.05f, 0.16f, 0.28f + rng.NextFloat() * 0.05f), 2) };
            int ring = 4 + (int)rng.NextUInt(4);
            float turn = rng.NextFloat() * math.PI * 2f;
            for (int i = 0; i < ring; i++)
            {
                float a = turn + (i + Signed(ref rng) * 0.34f) * math.PI * 2f / ring;
                float r = 0.15f + rng.NextFloat() * 0.07f;
                float reach = 0.20f + rng.NextFloat() * 0.10f;
                lobes.Add(new Lobe(top + new float3(math.cos(a) * reach, 0.02f + rng.NextFloat() * 0.09f, math.sin(a) * reach),
                    new float3(r, r * 0.72f, r), 2));
            }

            var wood = new Part();
            int rings = spine.Length - 1;
            Tube(wood, spine, 10, (i, k) =>
            {
                float t = i / (float)rings;
                float fin = (k & 1) == 0 ? 1f : 0.45f;
                return 0.058f * (1f + math.exp(-t * 6f) * (0.4f + 1.7f * fin)) * math.lerp(1f, 0.5f, t);
            }, BarkColor);
            for (int b = 1; b < lobes.Count; b++)
            {
                Limb(wood, spine, 0.52f + rng.NextFloat() * 0.26f, lobes[b].Centre, 0.024f + rng.NextFloat() * 0.008f, ref rng);
            }

            var strands = new Part();
            int count = 5 + (int)rng.NextUInt(7);
            for (int v = 0; v < count; v++)
            {
                Lobe lobe = lobes[1 + v % (lobes.Count - 1)];
                float a = rng.NextFloat() * math.PI * 2f;
                float3 from = lobe.Centre + new float3(math.cos(a) * lobe.Radii.x * 0.6f, -lobe.Radii.y * 0.3f, math.sin(a) * lobe.Radii.z * 0.6f);
                float length = 0.14f + rng.NextFloat() * 0.26f;
                float drift = Signed(ref rng) * 0.04f;
                var strand = new float3[4];
                for (int i = 0; i < strand.Length; i++)
                {
                    float s = i / 3f;
                    strand[i] = from + new float3(drift * s * s, -length * s, drift * s);
                }

                float tone = 0.7f + rng.NextFloat() * 0.2f;
                Blade(strands, strand, Across(a), 0.012f, 0.1f + 0.9f * rng.NextFloat(), t => Tint(tone * math.lerp(1f, 0.8f, t), 1f));
            }

            data.EmitSmooth(wood, 0, null);
            EmitCrown(data, lobes, 0.48f, 0.96f, 0.16f, ref rng, includeCore: false);
            data.EmitFaceted(strands, 1, FacetCos, null);
        }

        private static void BuildCactus(MeshData data, ref Pcg32 rng)
        {
            var body = new Part();
            var flowers = new Part();
            float height = 0.64f + rng.NextFloat() * 0.34f;
            float girth = 0.09f + rng.NextFloat() * 0.04f;
            CactusStem(body, new float3(0f, -0.06f, 0f), float3.zero, height + 0.06f, girth);
            CactusFlower(flowers, new float3(0f, height, 0f));
            int arms = (int)rng.NextUInt(5);
            if (arms == 0)
            {
                // Occasional twin main stem instead of bare column.
                float az = rng.NextFloat() * math.PI * 2f;
                if (math.abs(math.cos(az)) > 0.85f) az += 0.6f;
                float3 off = new float3(math.cos(az) * 0.16f, -0.06f, math.sin(az) * 0.16f);
                float h2 = height * (0.62f + rng.NextFloat() * 0.25f);
                CactusStem(body, off, float3.zero, h2 + 0.06f, girth * 0.82f);
                if (rng.NextFloat() < 0.7f) CactusFlower(flowers, new float3(off.x, h2, off.z));
            }

            float turn = rng.NextFloat() * math.PI * 2f;
            for (int a = 0; a < arms; a++)
            {
                float az = turn + a * math.PI * 2f / math.max(1, arms) + Signed(ref rng) * 0.55f;
                if (math.abs(math.cos(az)) > 0.85f) az += 0.6f;

                var outward = new float3(math.cos(az), 0f, math.sin(az));
                float y = 0.20f + rng.NextFloat() * (height * 0.45f);
                float reach = 0.16f + rng.NextFloat() * 0.13f;
                float rise = 0.14f + rng.NextFloat() * 0.28f;
                CactusStem(body, new float3(0f, y, 0f), outward * reach, rise, girth * (0.52f + rng.NextFloat() * 0.14f));
                if (rng.NextFloat() < 0.7f)
                {
                    CactusFlower(flowers, new float3(0f, y + 0.1f + rise, 0f) + outward * reach);
                }
            }

            data.EmitSmooth(body, 0, null);
            data.EmitSmooth(flowers, 1, null);
        }

        // A ribbed stem with a rounded top: straight up from `from`, or first out along `run` and then up (an arm).
        private static void CactusStem(Part part, float3 from, float3 run, float rise, float radius)
        {
            bool arm = math.lengthsq(run) > 0f;
            var points = new List<float3>();
            if (arm)
            {
                points.Add(from);
                points.Add(from + run * 0.55f - new float3(0f, 0.01f, 0f));
                points.Add(from + run * 0.92f + new float3(0f, 0.035f, 0f));
            }

            const int steps = 6;
            for (int i = 0; i <= steps; i++)
            {
                points.Add(from + run + new float3(0f, (arm ? 0.1f : 0f) + rise * i / steps, 0f));
            }

            float3[] spine = points.ToArray();
            int last = spine.Length - 1;
            Tube(part, spine, 10,
                // Alternate sides pinch in to make five ribs; the last two rings round the top off.
                (i, k) => radius * (i == last ? 0.5f : i == last - 1 ? 0.86f : 1f) * ((k & 1) == 0 ? 1f : 0.76f),
                (p, k) => Tint(((k & 1) == 0 ? 1.06f : 0.78f) * math.lerp(0.7f, 1f, math.saturate(p.y / 0.15f)), (k & 1) == 0 ? 0.6f : 1f),
                0f);
        }

        private static void CactusFlower(Part part, float3 at) =>
            Blob(part, at + new float3(0f, 0.012f, 0f), new float3(0.04f, 0.022f, 0.04f), 1,
                d => Tint(math.lerp(0.9f, 1.08f, math.saturate(math.length(d.xz))), d.y > 0.6f ? 0f : 1f), -1f);

        private static void BuildMushroom(MeshData data, ref Pcg32 rng)
        {
            var stalk = new Part();
            var top = new Part();
            var gills = new Part();

            // Main mushroom with varied silhouette (flat parasol, tall bell/cone, classic dome, tilted wavy rim).
            int style = (int)rng.NextUInt(4);
            float mainH = 0.50f + rng.NextFloat() * 0.22f;
            float mainR = style == 0 ? 0.34f + rng.NextFloat() * 0.08f
                : style == 1 ? 0.21f + rng.NextFloat() * 0.07f
                : 0.26f + rng.NextFloat() * 0.09f;
            float mainCapH = style == 0 ? 0.12f + rng.NextFloat() * 0.06f
                : style == 1 ? 0.28f + rng.NextFloat() * 0.10f
                : 0.18f + rng.NextFloat() * 0.10f;
            float mainGirth = 0.062f + rng.NextFloat() * 0.026f;
            float spotThreshold = 0.20f + rng.NextFloat() * 0.28f;
            float spotFreq = 7f + rng.NextFloat() * 6f;
            AddOneMushroom(stalk, top, gills, float3.zero, mainH, mainGirth, mainR, mainCapH,
                0.04f + rng.NextFloat() * 0.08f, rng.NextFloat() * math.PI * 2f, style, spotThreshold, spotFreq, ref rng);

            // Spawn 1..3 clustered companion mushrooms around the base.
            int companions = 1 + (int)rng.NextUInt(3);
            float turn = rng.NextFloat() * math.PI * 2f;
            for (int c = 0; c < companions; c++)
            {
                float a = turn + c * (2.1f + rng.NextFloat() * 1.1f);
                float dist = 0.16f + rng.NextFloat() * 0.16f;
                float scale = 0.34f + rng.NextFloat() * 0.36f;
                float3 foot = new float3(math.cos(a) * dist, 0f, math.sin(a) * dist);
                AddOneMushroom(stalk, top, gills, foot, mainH * scale * (0.8f + rng.NextFloat() * 0.45f),
                    mainGirth * scale, mainR * scale * (0.85f + rng.NextFloat() * 0.35f),
                    mainCapH * scale * (0.85f + rng.NextFloat() * 0.4f),
                    0.06f + rng.NextFloat() * 0.09f, a + Signed(ref rng) * 0.5f, (style + c + 1) % 4,
                    spotThreshold, spotFreq, ref rng);
            }

            data.EmitSmooth(stalk, 0, null);
            data.EmitSmooth(top, 1, FoliageCelFinish);
            data.EmitSmooth(gills, 1, FoliageCelFinish);
        }

        private static void AddOneMushroom(Part stalk, Part top, Part gills, float3 basePos, float stalkTop,
            float girth, float capR, float capH, float bend, float bendTurn, int style, float spotThreshold,
            float spotFreq, ref Pcg32 rng)
        {
            var spine = new float3[6];
            for (int i = 0; i < spine.Length; i++)
            {
                float t = i / 5f;
                spine[i] = basePos + new float3(math.cos(bendTurn) * bend * t * t, -0.06f + t * (stalkTop + 0.06f), math.sin(bendTurn) * bend * t * t);
            }

            Tube(stalk, spine, 9, (i, k) => girth * (1f + 0.55f * math.exp(-i / 5f * 7f)) * math.lerp(1f, 0.78f, i / 5f),
                (p, k) => Tint(math.lerp(0.7f, 1f, math.saturate(p.y / math.max(0.05f, stalkTop * 0.35f))) * (1f + 0.05f * math.sin(k * 2.3f)), 1f), 0f);

            float3 hub = spine[spine.Length - 1];
            float3 offset = new float3(rng.NextFloat(), rng.NextFloat(), rng.NextFloat()) * 29f;
            float tiltX = Signed(ref rng) * 0.22f;
            float tiltZ = Signed(ref rng) * 0.22f;
            const int sides = 16;
            float2[] profile = style == 1
                ? new[] { new float2(1f, 0f), new float2(0.84f, 0.25f), new float2(0.62f, 0.58f), new float2(0.38f, 0.84f), new float2(0.16f, 0.96f) }
                : style == 0
                ? new[] { new float2(1f, 0.08f), new float2(0.95f, 0.35f), new float2(0.76f, 0.70f), new float2(0.46f, 0.92f), new float2(0.20f, 0.98f) }
                : new[] { new float2(1f, 0f), new float2(0.97f, 0.22f), new float2(0.8f, 0.55f), new float2(0.52f, 0.84f), new float2(0.22f, 0.97f) };
            float3 inside = hub + new float3(0f, capH * 0.3f, 0f);
            float rimY = hub.y - 0.03f;
            var rim = new int[sides];
            int[] previous = null;
            for (int r = 0; r < profile.Length; r++)
            {
                var current = new int[sides];
                for (int k = 0; k < sides; k++)
                {
                    float a = k * math.PI * 2f / sides;
                    float wave = style == 3 ? 0.14f * math.sin(a * 5f + offset.x) * (1f - profile[r].y) : 0f;
                    float wobble = 1f + 0.09f * noise.snoise(new float3(math.cos(a), math.sin(a), r * 0.7f) * 1.7f + offset) + wave;
                    float radius = capR * profile[r].x * wobble;
                    float dx = math.cos(a) * radius;
                    float dz = math.sin(a) * radius;
                    float dy = dx * tiltX + dz * tiltZ;
                    float3 p = new float3(hub.x + dx, rimY + capH * profile[r].y + dy, hub.z + dz);
                    bool spot = noise.snoise(p * spotFreq + offset) > spotThreshold;
                    current[k] = top.Add(p, Tint(math.lerp(0.82f, 1.06f, profile[r].y), spot ? 0.1f : 1f), float2.zero);
                    if (r == 0)
                    {
                        rim[k] = gills.Add(p, Tint(0.6f, 1f), float2.zero);
                    }
                }

                if (previous != null)
                {
                    for (int k = 0; k < sides; k++)
                    {
                        int next = (k + 1) % sides;
                        top.Tri(previous[k], previous[next], current[k], inside);
                        top.Tri(previous[next], current[next], current[k], inside);
                    }
                }

                previous = current;
            }

            int apex = top.Add(new float3(hub.x, rimY + capH, hub.z), Tint(1.08f, 1f), float2.zero);
            int centre = gills.Add(hub - new float3(0f, 0.01f, 0f), Tint(0.42f, 1f), float2.zero);
            for (int k = 0; k < sides; k++)
            {
                int next = (k + 1) % sides;
                top.Tri(previous[k], previous[next], apex, inside);
                gills.Tri(centre, rim[k], rim[next], inside);
            }
        }

        // ---- pillars and mineral outcrops ----------------------------------------------------------------------

        private static void BuildSpire(MeshData data, ref Pcg32 rng)
        {
            int style = (int)rng.NextUInt(5);
            float turn = rng.NextFloat() * math.PI * 2f;
            float lean = Signed(ref rng) * (style == 4 ? 0.14f : 0.07f);
            float mainH = style == 3 ? 0.36f + rng.NextFloat() * 0.10f : 0.46f + rng.NextFloat() * 0.14f;
            float mainR = style == 4 ? 0.13f + rng.NextFloat() * 0.03f
                : style == 3 ? 0.25f + rng.NextFloat() * 0.05f
                : 0.17f + rng.NextFloat() * 0.05f;
            quaternion q = math.mul(quaternion.RotateY(turn), quaternion.RotateZ(Signed(ref rng) * (style == 4 ? 0.22f : 0.10f)));
            Rock(data, new float3(lean, mainH * 0.82f, -lean), new float3(mainR, mainH, mainR * (0.75f + rng.NextFloat() * 0.35f)),
                q, 2, 4 + (int)rng.NextUInt(5), ref rng, -0.25f, 0f, 0);

            if (style == 1)
            {
                // Twin-peak split spire.
                float3 off = new float3(math.cos(turn + 1.57f) * 0.20f, mainH * 0.64f, math.sin(turn + 1.57f) * 0.20f);
                Rock(data, off, new float3(mainR * 0.82f, mainH * 0.80f, mainR * 0.78f),
                    quaternion.RotateZ(-Signed(ref rng) * 0.16f), 2, 4 + (int)rng.NextUInt(3), ref rng, -0.25f, 0f, 0);
            }
            else if (style == 2)
            {
                // 3-tooth fin ridge.
                for (int i = -1; i <= 1; i += 2)
                {
                    float h = mainH * (0.52f + rng.NextFloat() * 0.26f);
                    float3 off = new float3(math.cos(turn) * i * 0.24f, h * 0.70f, math.sin(turn) * i * 0.24f);
                    Rock(data, off, new float3(0.11f, h, 0.09f), q, 1, 3 + (int)rng.NextUInt(2), ref rng, -0.25f, 0f, 0);
                }
            }

            int companions = style == 2 ? (int)rng.NextUInt(2) : (int)rng.NextUInt(5);
            for (int i = 0; i < companions; i++)
            {
                float a = turn + i * (1.4f + rng.NextFloat() * 1.2f);
                float h = 0.14f + rng.NextFloat() * 0.22f;
                float r = 0.07f + rng.NextFloat() * 0.05f;
                Rock(data, new float3(math.cos(a) * (0.18f + rng.NextFloat() * 0.12f), h * 0.5f, math.sin(a) * (0.16f + rng.NextFloat() * 0.12f)),
                    new float3(r, h, r * 0.9f), 1, 3, ref rng, -0.25f);
            }
        }

        private static readonly int[] ColumnCells =
        {
            0, 0,
            1, 0, 0, 1, -1, 1, -1, 0, 0, -1, 1, -1,
            2, 0, 1, 1, 0, 2, -1, 2, -2, 2, -2, 1, -2, 0, -1, -1, 0, -2, 1, -2, 2, -2, 2, -1,
        };

        private static void BuildColumns(MeshData data, ref Pcg32 rng)
        {
            const int sides = 6;
            const float radius = 0.085f;
            float spacing = radius * math.sqrt(3f);
            float turn = rng.NextFloat() * math.PI * 2f;
            // Column 0 stays invariant at (0,0) with radius 0.085 and height >= 0.72 so Basalt_has_a_chipped_cap_and_exposed_bevels passes.
            int pattern = (int)rng.NextUInt(4); // 0=cluster, 1=ridge, 2=crescent, 3=scattered
            int maxExtras = 4 + (int)rng.NextUInt(8);
            List<int> picked = s_colPicked;
            picked.Clear();
            picked.Add(0);
            List<int> candidates = s_colCandidates;
            candidates.Clear();
            for (int c = 1; c < ColumnCells.Length / 2; c++)
            {
                float q = ColumnCells[c * 2];
                float r = ColumnCells[c * 2 + 1];
                bool keep = pattern switch
                {
                    1 => math.abs(r) <= 1f && (q + r) >= -2f && (q + r) <= 2f,
                    2 => q >= -1f || r >= 0f,
                    3 => rng.NextFloat() < 0.68f,
                    _ => math.abs(q) <= 1f && math.abs(r) <= 1f || rng.NextFloat() < 0.55f,
                };
                if (keep) candidates.Add(c);
            }

            // Deterministic Fisher-Yates shuffle over candidate cells.
            for (int i = candidates.Count - 1; i > 0; i--)
            {
                int j = (int)rng.NextUInt((uint)(i + 1));
                (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
            }

            for (int i = 0; i < candidates.Count && picked.Count < maxExtras + 1; i++)
            {
                picked.Add(candidates[i]);
            }

            var part = s_partA;
            part.Clear();
            for (int idx = 0; idx < picked.Count; idx++)
            {
                int c = picked[idx];
                float q = ColumnCells[c * 2];
                float r = ColumnCells[c * 2 + 1];
                var cell = new float2(q + r * 0.5f, r * 0.8660254f) * spacing;
                var foot = new float3(cell.x * math.cos(turn) - cell.y * math.sin(turn), 0f, cell.x * math.sin(turn) + cell.y * math.cos(turn));
                float height = c == 0
                    ? 0.78f + rng.NextFloat() * 0.22f
                    : math.clamp(math.lerp(0.76f, 0.22f, math.length(cell) / (spacing * 2.2f)) + Signed(ref rng) * 0.20f, 0.16f, 0.90f);
                int first = part.P.Count;
                int chip = (int)rng.NextUInt(sides);
                float tilt = Signed(ref rng) * 0.026f;
                for (int ring = 0; ring < 4; ring++)
                {
                    for (int k = 0; k < sides; k++)
                    {
                        float a = turn + math.PI / 6f + k * math.PI * 2f / sides;
                        float edge = height + tilt * math.cos(a);
                        float y = ring == 0 ? -0.12f : ring == 1 ? edge - (k == chip ? 0.058f : 0.018f) : edge;
                        float rimRadius = radius * (ring < 2 ? 0.98f : k == chip ? 0.62f : 0.88f);
                        float3 p = foot + new float3(math.cos(a) * rimRadius, y, math.sin(a) * rimRadius);
                        part.Add(p, Tint(ring == 0 ? 0.6f : 1f, ring == 3 ? 0.25f : 1f), float2.zero);
                    }
                }

                int hub = part.Add(foot + new float3(0f, height + 0.012f, 0f), Tint(1.06f, 0.25f), float2.zero);
                float3 inside = foot + new float3(0f, height * 0.5f, 0f);
                for (int k = 0; k < sides; k++)
                {
                    int next = (k + 1) % sides;
                    float tone = 0.86f + rng.NextFloat() * 0.2f;
                    part.Tri(first + k, first + next, first + sides + k, inside);
                    part.FaceTone.Add(tone);
                    part.Tri(first + next, first + sides + next, first + sides + k, inside);
                    part.FaceTone.Add(tone);
                    int rim = first + sides;
                    part.Tri(rim + k, rim + next, rim + sides + k, inside);
                    part.FaceTone.Add(tone * 1.14f);
                    part.Tri(rim + next, rim + sides + next, rim + sides + k, inside);
                    part.FaceTone.Add(tone * 1.14f);
                    part.Tri(first + 3 * sides + k, first + 3 * sides + next, hub, inside);
                    part.FaceTone.Add(1.08f);
                }
            }

            data.EmitFaceted(part, 0, FacetCos, null);
        }

        private static void BuildOutcrop(MeshData data, ref Pcg32 rng)
        {
            float3 radii = new float3(0.45f, 0.35f, 0.4f) *
                           new float3(0.84f + rng.NextFloat() * 0.28f, 0.82f + rng.NextFloat() * 0.32f, 0.84f + rng.NextFloat() * 0.28f);
            float3 centre = new float3(Signed(ref rng) * 0.05f, radii.y * 0.58f, Signed(ref rng) * 0.05f);
            Rock(data, centre, radii, 2, 5 + (int)rng.NextUInt(5), ref rng);

            int shards = 4 + (int)rng.NextUInt(9);
            float turn = rng.NextFloat() * math.PI * 2f;
            for (int s = 0; s < shards; s++)
            {
                float az = turn + s * GoldenAngle + Signed(ref rng) * 0.32f;
                float polar = math.radians(14f + rng.NextFloat() * 64f);
                var d = new float3(math.sin(polar) * math.cos(az), math.cos(polar), math.sin(polar) * math.sin(az));
                Shaft(data, centre + d * radii * 0.72f, az, polar, 0.028f + rng.NextFloat() * 0.038f, 0.11f + rng.NextFloat() * 0.15f,
                    ref rng, 1, 0.06f);
            }
        }

        // ---- ground plants -------------------------------------------------------------------------------------

        private static void BuildFern(MeshData data, ref Pcg32 rng)
        {
            var fronds = s_partA;
            fronds.Clear();
            int count = 7 + (int)rng.NextUInt(9);
            float turn = rng.NextFloat() * math.PI * 2f;
            bool vase = rng.NextFloat() < 0.4f;
            for (int f = 0; f < count; f++)
            {
                float a = turn + f * GoldenAngle + Signed(ref rng) * 0.28f;
                float length = f == 0 ? 0.54f : 0.34f + rng.NextFloat() * 0.22f;
                float lift = f == 0 ? 2.2f : (vase ? 1.85f : 1.15f) + rng.NextFloat() * 0.75f;
                float3[] rib = ArcInto(s_arc6, new float3(0f, -0.05f, 0f), a, length, lift, 1.10f + rng.NextFloat() * 0.35f);
                float tone = 0.84f + rng.NextFloat() * 0.24f;
                float phase = 0.1f + 0.9f * rng.NextFloat();
                BladeLinear(fronds, rib, Across(a), 0.02f, phase, tone, 0.78f, 0.78f, 0f);
                for (int i = 1; i <= 4; i++)
                {
                    float leaflet = length * (0.3f - 0.045f * i);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float la = a + side * 1.2f;
                        BladeLinear(fronds, ArcInto(s_arc3, rib[i], la, leaflet, 0.25f, 0.55f), Across(la), leaflet * 0.3f, phase,
                            tone, 0.9f, 1.08f, 0.6f);
                    }
                }
            }

            data.EmitFaceted(fronds, 0, FacetCos, null);
        }

        private static void BuildReed(MeshData data, ref Pcg32 rng)
        {
            var stems = s_partA;
            var leaves = s_partB;
            var heads = s_partC;
            stems.Clear();
            leaves.Clear();
            heads.Clear();
            int subTufts = 2 + (int)rng.NextUInt(2);
            var tuftOffsets = s_reedTufts;
            float turn = rng.NextFloat() * math.PI * 2f;
            for (int t = 0; t < subTufts; t++)
            {
                float ta = turn + t * math.PI * 2f / subTufts + Signed(ref rng) * 0.4f;
                float tr = t == 0 ? 0.02f : 0.08f + rng.NextFloat() * 0.09f;
                tuftOffsets[t] = new float2(math.cos(ta) * tr, math.sin(ta) * tr);
            }

            int count = 10 + (int)rng.NextUInt(10);
            float3[] spine = s_spine5;
            for (int c = 0; c < count; c++)
            {
                float2 off = tuftOffsets[c % subTufts];
                float a = turn + c * GoldenAngle;
                var outward = new float3(math.cos(a), 0f, math.sin(a));
                float jitter = 0.01f + 0.07f * rng.NextFloat();
                float height = c == 0 ? 0.96f : 0.56f + rng.NextFloat() * 0.40f;
                float lean = 0.03f + rng.NextFloat() * 0.12f;
                for (int i = 0; i < spine.Length; i++)
                {
                    float t = i / 4f;
                    spine[i] = new float3(off.x, 0f, off.y) + outward * (jitter + lean * t * t) + new float3(0f, -0.05f + t * (height + 0.05f), 0f);
                }

                Tube(stems, spine, 4, static (i, k) => 0.009f * math.lerp(1f, 0.6f, i / 4f), s_reedStemColor);
                float phase = 0.1f + 0.9f * rng.NextFloat();
                for (int l = 0; l < 2; l++)
                {
                    float la = a + 1.3f + l * 2.6f + Signed(ref rng) * 0.4f;
                    float3 node = SpineAt(spine, 0.28f + l * 0.22f + rng.NextFloat() * 0.12f);
                    float length = 0.22f + rng.NextFloat() * 0.18f;
                    float tone = 0.86f + rng.NextFloat() * 0.22f;
                    BladeReedLeaf(leaves, ArcInto(s_arc4, node, la, length, 1.5f, 0.9f), Across(la), 0.016f, phase, tone);
                }

                if ((c & 1) == 0 || rng.NextFloat() < 0.2f)
                {
                    Blob(heads, SpineAt(spine, 0.86f + rng.NextFloat() * 0.08f),
                        new float3(0.018f + rng.NextFloat() * 0.006f, 0.06f + rng.NextFloat() * 0.03f, 0.018f + rng.NextFloat() * 0.006f), 0,
                        s_reedHeadColor, phase);
                }
            }

            data.EmitSmooth(stems, 0, null);
            data.EmitFaceted(leaves, 0, FacetCos, null);
            data.EmitSmooth(heads, 1, null);
        }

        private static readonly float2[] s_reedTufts = new float2[4];
        private static readonly Func<float3, Color> s_reedHeadColor = static d => Tint(math.lerp(0.82f, 1.05f, d.y * 0.5f + 0.5f), 1f);

        private static void BuildFlowerPatch(MeshData data, ref Pcg32 rng)
        {
            var leaves = s_partA;
            var stems = s_partB;
            var blossoms = s_partC;
            leaves.Clear();
            stems.Clear();
            blossoms.Clear();
            float turn = rng.NextFloat() * math.PI * 2f;
            int layout = (int)rng.NextUInt(3); // 0=round cluster, 1=scattered, 2=crescent drift
            int tufts = 11 + (int)rng.NextUInt(10);
            for (int b = 0; b < tufts; b++)
            {
                float a = layout == 2 ? turn + Signed(ref rng) * 1.4f : turn + b * GoldenAngle;
                float foot = (layout == 1 ? 0.08f : 0.04f) + 0.32f * math.sqrt((b + 0.5f) / tufts);
                float la = a + Signed(ref rng) * 0.9f;
                float length = 0.12f + rng.NextFloat() * 0.14f;
                float tone = 0.84f + rng.NextFloat() * 0.24f;
                BladeLinear(leaves, ArcInto(s_arc4, new float3(math.cos(a) * foot, -0.05f, math.sin(a) * foot), la, length, 1.2f + rng.NextFloat() * 0.3f, 0.9f), Across(la),
                    0.032f + rng.NextFloat() * 0.01f, 0.1f + 0.9f * rng.NextFloat(), tone, 0.8f, 1.05f, 0f);
            }

            int flowers = 7 + (int)rng.NextUInt(12);
            float3[] spine = s_spine3;
            for (int f = 0; f < flowers; f++)
            {
                float a = layout == 2 ? turn + Signed(ref rng) * 1.35f : turn + 0.7f + f * GoldenAngle + Signed(ref rng) * 0.3f;
                var outward = new float3(math.cos(a), 0f, math.sin(a));
                float foot = (layout == 2 ? 0.12f : 0.03f) + 0.34f * math.sqrt((f + 0.5f) / flowers);
                float height = f == 0 ? 0.40f + rng.NextFloat() * 0.08f : 0.16f + rng.NextFloat() * 0.28f;
                float lean = rng.NextFloat() * 0.07f;
                spine[0] = outward * foot + new float3(0f, -0.05f, 0f);
                spine[1] = outward * (foot + lean * 0.4f) + new float3(0f, height * 0.5f, 0f);
                spine[2] = outward * (foot + lean) + new float3(0f, height, 0f);
                Tube(stems, spine, 4, static (i, k) => 0.006f, s_tint090);
                float size = 0.032f + rng.NextFloat() * 0.030f;
                float tone = 0.88f + rng.NextFloat() * 0.22f;
                Blob(blossoms, spine[2], new float3(size, size * 0.45f, size), 1,
                    d => Tint(tone * math.lerp(0.85f, 1.08f, math.saturate(math.length(d.xz))), d.y > 0.6f ? 0f : 1f),
                    0.1f + 0.9f * rng.NextFloat());
            }

            data.EmitFaceted(leaves, 0, FacetCos, null);
            data.EmitSmooth(stems, 0, null);
            data.EmitSmooth(blossoms, 1, null);
        }

        // A small icosphere scaled by `radii`; phase < 0 = rigid (no wind).
        private static void Blob(Part part, float3 centre, float3 radii, int detail, Func<float3, Color> color, float phase)
        {
            Ico ico = Ico.Get(detail);
            int first = part.P.Count;
            foreach (float3 d in ico.Vertices)
            {
                float3 p = centre + d * radii;
                part.Add(p, color(d), phase < 0f ? float2.zero : Wind(p.y, math.length(p.xz), phase));
            }

            for (int t = 0; t < ico.Triangles.Length; t += 3)
            {
                part.Tri(first + ico.Triangles[t], first + ico.Triangles[t + 1], first + ico.Triangles[t + 2], centre);
            }
        }

        // ---- shared --------------------------------------------------------------------------------------------

        private static float Signed(ref Pcg32 rng) => rng.NextFloat() * 2f - 1f;

        // rgb = multiplicative tone, a = 1 − accent mask (ToonScenery's vertex colour layout).
        private static Color Tint(float tone, float accentFree) => new Color(tone, tone, tone, accentFree);

        private readonly struct Lobe
        {
            public readonly float3 Centre;
            public readonly float3 Radii;
            public readonly int Detail;

            public Lobe(float3 centre, float3 radii, int detail)
            {
                Centre = centre;
                Radii = radii;
                Detail = detail;
            }
        }

        /// <summary>An indexed piece of geometry before its normals are decided.</summary>
        internal sealed class Part
        {
            public readonly List<float3> P = new List<float3>();
            public readonly List<Color> C = new List<Color>();
            public readonly List<float2> W = new List<float2>();
            public readonly List<int> T = new List<int>();
            public readonly List<float> FaceTone = new List<float>(); // per triangle; empty = 1

            private readonly List<float2> _leaf = new List<float2>();
            private bool _hasLeaf;
            internal bool HasLeaf => _hasLeaf;
            internal float2 Leaf(int index) => !_hasLeaf ? default : _leaf[index];

            public void Clear(int trimThreshold = 32768)
            {
                if (P.Capacity > trimThreshold)
                {
                    P.TrimExcess();
                    C.TrimExcess();
                    W.TrimExcess();
                }
                if (_leaf.Capacity > trimThreshold) _leaf.TrimExcess();
                if (T.Capacity > trimThreshold * 3) T.TrimExcess();
                if (FaceTone.Capacity > trimThreshold) FaceTone.TrimExcess();
                P.Clear();
                C.Clear();
                W.Clear();
                T.Clear();
                FaceTone.Clear();
                _leaf.Clear();
                _hasLeaf = false;
            }

            public int Add(float3 position, Color color, float2 wind, float2 leaf = default)
            {
                if (!_hasLeaf && leaf.y > 0f)
                {
                    _hasLeaf = true;
                    int count = P.Count;
                    if (_leaf.Capacity < count + 1) _leaf.Capacity = Math.Max(count + 1, 64);
                    for (int i = 0; i < count; i++) _leaf.Add(default);
                }
                if (_hasLeaf) _leaf.Add(leaf);
                P.Add(position);
                C.Add(color);
                W.Add(wind);
                return P.Count - 1;
            }

            // Winds the triangle so it faces away from `inside` (Unity: clockwise is front, cross(b−a, c−a) is its
            // normal), which spares every caller from tracking handedness through mirrored and rotated pieces.
            public void Tri(int a, int b, int c, float3 inside)
            {
                float3 normal = math.cross(P[b] - P[a], P[c] - P[a]);
                float3 centroid = (P[a] + P[b] + P[c]) / 3f;
                if (math.dot(normal, centroid - inside) < 0f)
                {
                    (b, c) = (c, b);
                }

                T.Add(a);
                T.Add(b);
                T.Add(c);
            }
        }

        internal delegate (float3 normal, Color color) Finish(float3 position, float3 normal, Color color);

        // PA-01 v2 (P0): Shared zero-cost cel-shading finish for conifer tiers, palm fronds, and mushroom caps.
        private static (float3, Color) FoliageCelFinish(float3 p, float3 n, Color c)
        {
            float sunUp = math.smoothstep(-0.35f, 0.85f, n.y);
            float under = 1f - sunUp;
            float ao = math.lerp(0.84f, 1.06f, sunUp);
            c.r = math.min(c.r * ao * (1f - under * 0.06f + sunUp * 0.03f), 1.25f);
            c.g = math.min(c.g * ao * (1f - under * 0.02f + sunUp * 0.015f), 1.25f);
            c.b = math.min(c.b * ao * (1f + under * 0.06f - sunUp * 0.03f), 1.25f);
            return (n, c);
        }

        internal sealed class MeshData
        {
            private readonly List<Vector3> _positions = new List<Vector3>();
            private readonly List<Vector3> _normals = new List<Vector3>();
            private readonly List<Color> _colors = new List<Color>();
            private readonly List<Vector2> _wind = new List<Vector2>();
            private readonly List<Vector2> _leaf = new List<Vector2>();
            private bool _hasLeaf;
            private readonly List<int>[] _triangles;
            private readonly int _fixedSubMeshes;

            // fixedSubMeshes 0 = scenery props: wood, plus foliage only when a tree filled it. ArchitectureMeshes passes
            // its own count so every building has the same material slots, used or not.
            public MeshData(int fixedSubMeshes = 0)
            {
                _fixedSubMeshes = fixedSubMeshes;
                _triangles = new List<int>[math.max(2, fixedSubMeshes)];
                for (int i = 0; i < _triangles.Length; i++)
                {
                    _triangles[i] = new List<int>();
                }
            }

            public void Clear()
            {
                if (_positions.Capacity > WeldScratchKeep * 4)
                {
                    _positions.TrimExcess();
                    _normals.TrimExcess();
                    _colors.TrimExcess();
                    _wind.TrimExcess();
                    _leaf.TrimExcess();
                }

                _positions.Clear();
                _normals.Clear();
                _colors.Clear();
                _wind.Clear();
                _leaf.Clear();
                _hasLeaf = false;
                for (int i = 0; i < _triangles.Length; i++)
                {
                    if (_triangles[i].Capacity > WeldScratchKeep * 8) _triangles[i].TrimExcess();
                    _triangles[i].Clear();
                }
            }

            private static float3[] s_smoothNormals = Array.Empty<float3>();

            // Shared vertices, area-weighted normals: one continuous surface.
            public void EmitSmooth(Part part, int subMesh, Finish finish, bool weathered = false)
            {
                int vertices = part.P.Count;
                float3[] normals = Scratch(ref s_smoothNormals, vertices);
                Array.Clear(normals, 0, vertices);
                List<float3> pList = part.P;
                List<Color> cList = part.C;
                List<float2> wList = part.W;
                List<int> tList = part.T;
                for (int t = 0; t < tList.Count; t += 3)
                {
                    int i0 = tList[t];
                    int i1 = tList[t + 1];
                    int i2 = tList[t + 2];
                    float3 p0 = pList[i0];
                    float3 n = math.cross(pList[i1] - p0, pList[i2] - p0);
                    // Square-root area weighting limits the pull of wide caps on narrow bevels.
                    if (weathered) n *= math.rsqrt(math.max(math.length(n), 1e-10f));
                    normals[i0] += n;
                    normals[i1] += n;
                    normals[i2] += n;
                }

                Reserve(vertices);
                if ((_hasLeaf || part.HasLeaf) && _leaf.Capacity < _positions.Count + vertices)
                    _leaf.Capacity = Math.Max(_positions.Count + vertices, _leaf.Capacity * 2);
                List<int> dstTris = _triangles[subMesh];
                if (dstTris.Capacity < dstTris.Count + tList.Count)
                    dstTris.Capacity = Math.Max(dstTris.Count + tList.Count, dstTris.Capacity * 2);

                int first = _positions.Count;
                bool partHasLeaf = part.HasLeaf;
                if (finish == null)
                {
                    for (int i = 0; i < vertices; i++)
                    {
                        float3 normal = math.normalizesafe(normals[i], new float3(0f, 1f, 0f));
                        Vector2 lf = partHasLeaf ? (Vector2)part.Leaf(i) : default;
                        PushNoFinish(pList[i], normal, cList[i], wList[i], lf);
                    }
                }
                else
                {
                    for (int i = 0; i < vertices; i++)
                    {
                        float3 normal = math.normalizesafe(normals[i], new float3(0f, 1f, 0f));
                        Vector2 lf = partHasLeaf ? (Vector2)part.Leaf(i) : default;
                        Push(pList[i], normal, cList[i], wList[i], lf, finish);
                    }
                }

                for (int t = 0; t < tList.Count; t++)
                {
                    dstTris.Add(first + tList[t]);
                }

                if (vertices > FacetScratchKeep) s_smoothNormals = Array.Empty<float3>();
            }

            // Crown emission specialized to avoid per-vertex Finish delegates and redundant per-lobe sqrt calls.
            internal void EmitSmoothCrown(Part part, int subMesh, int lobeCount, float3[] lobeCentres, float3[] lobeInvRadii)
            {
                int vertices = part.P.Count;
                float3[] normals = Scratch(ref s_smoothNormals, vertices);
                Array.Clear(normals, 0, vertices);
                List<float3> pList = part.P;
                List<Color> cList = part.C;
                List<float2> wList = part.W;
                List<int> tList = part.T;
                for (int t = 0; t < tList.Count; t += 3)
                {
                    int i0 = tList[t];
                    int i1 = tList[t + 1];
                    int i2 = tList[t + 2];
                    float3 p0 = pList[i0];
                    float3 n = math.cross(pList[i1] - p0, pList[i2] - p0);
                    normals[i0] += n;
                    normals[i1] += n;
                    normals[i2] += n;
                }

                Reserve(vertices);
                if ((_hasLeaf || part.HasLeaf) && _leaf.Capacity < _positions.Count + vertices)
                    _leaf.Capacity = Math.Max(_positions.Count + vertices, _leaf.Capacity * 2);
                List<int> dstTris = _triangles[subMesh];
                if (dstTris.Capacity < dstTris.Count + tList.Count)
                    dstTris.Capacity = Math.Max(dstTris.Count + tList.Count, dstTris.Capacity * 2);

                int first = _positions.Count;
                bool partHasLeaf = part.HasLeaf;
                // CrownBlade emits six vertices per face. The reverse face shares positions
                // and lobe distances, but still needs its own normal and light response.
                const int faceSize = 6;
                Span<float3> relative = stackalloc float3[faceSize];
                for (int i = 0; i < vertices; i++)
                {
                    float3 p = pList[i];
                    float3 n = math.normalizesafe(normals[i], new float3(0f, 1f, 0f));
                    Color c = cList[i];
                    int slot = i % faceSize;
                    if (i < faceSize || math.any(p != pList[i - faceSize]))
                    {
                        float bestNormDistSq = float.MaxValue;
                        relative[slot] = new float3(0f, 1f, 0f);
                        for (int li = 0; li < lobeCount; li++)
                        {
                            float3 rel = (p - lobeCentres[li]) / lobeInvRadii[li];
                            float dSq = math.lengthsq(rel);
                            if (dSq < bestNormDistSq)
                            {
                                bestNormDistSq = dSq;
                                relative[slot] = rel;
                            }
                        }
                    }

                    float3 bestRel = relative[slot];
                    float bestNormDist = math.length(bestRel);
                    float3 canopyOut = math.normalizesafe(bestRel, new float3(0f, 1f, 0f));
                    float3 blendedNormal = math.normalizesafe(math.lerp(n, canopyOut, 0.62f), canopyOut);
                    float rim = math.smoothstep(0.25f, 1.05f, bestNormDist);
                    float sunUp = math.smoothstep(-0.25f, 0.85f, blendedNormal.y);
                    float ao = math.lerp(0.72f, 1.07f, rim);
                    float coolW = 1f - rim;
                    float warmW = rim * sunUp;
                    c.r = math.min(c.r * ao * (1f - coolW * 0.08f + warmW * 0.04f), 1.25f);
                    c.g = math.min(c.g * ao * (1f - coolW * 0.02f + warmW * 0.02f), 1.25f);
                    c.b = math.min(c.b * ao * (1f + coolW * 0.07f - warmW * 0.04f), 1.25f);
                    c.a = math.clamp(math.min(c.a, math.lerp(0.95f, 0.40f, rim * 0.7f + sunUp * 0.3f)), 0.40f, 0.95f);
                    Vector2 lf = partHasLeaf ? (Vector2)part.Leaf(i) : default;
                    PushNoFinish(p, blendedNormal, c, wList[i], lf);
                }

                for (int t = 0; t < tList.Count; t++)
                {
                    dstTris.Add(first + tList[t]);
                }

                if (vertices > FacetScratchKeep) s_smoothNormals = Array.Empty<float3>();
            }

            // Three vertices per triangle; a corner's normal averages only the neighbouring faces within the crease
            // angle, so flat cuts shade flat and rounded stretches shade round.
            // Scratch for EmitFaceted (main thread only, as ToMesh). A List<int> of faces per vertex made a figure's
            // emission allocate ~3 MB; a flat vertex→faces table in reused arrays visits the same faces in the same
            // ascending order, so every normal sum, and the mesh, is bit-identical.
            private static float3[] s_faceNormals = Array.Empty<float3>();
            private static float3[] s_faceUnit = Array.Empty<float3>();
            private static float3[] s_faceCentroids = Array.Empty<float3>();
            private static int[] s_aroundStart = Array.Empty<int>();
            private static int[] s_aroundFaces = Array.Empty<int>();
            private const int FacetScratchKeep = 1 << 15;

            private static T[] Scratch<T>(ref T[] array, int length)
            {
                if (array.Length < length) array = new T[Math.Max(length, array.Length * 2)];
                return array;
            }

            /// <summary>Grows the vertex buffers once for <paramref name="more"/> further vertices.</summary>
            /// <remarks>
            /// Pre: more >= 0. Post: the next <paramref name="more"/> emitted vertices append without reallocating; the
            /// mesh is unchanged. Side effects: may reallocate the four vertex lists. EmitFaceted emits exactly
            /// part.T.Count vertices, so a caller emitting several parts reserves their sum to skip a mid-way doubling.
            /// </remarks>
            public void Reserve(int more)
            {
                Contract.Requires(more >= 0, "more >= 0");
                int need = _positions.Count + more;
                if (_positions.Capacity >= need)
                {
                    if (_hasLeaf && _leaf.Capacity < need) _leaf.Capacity = Math.Max(need, _leaf.Capacity * 2);
                    return;
                }
                int capacity = Math.Max(need, _positions.Capacity * 2);
                _positions.Capacity = capacity;
                _normals.Capacity = capacity;
                _colors.Capacity = capacity;
                _wind.Capacity = capacity;
                if (_hasLeaf && _leaf.Capacity < capacity) _leaf.Capacity = capacity;
            }

            public void EmitFaceted(Part part, int subMesh, float creaseCos, Finish finish)
            {
                List<float3> pList = part.P;
                List<Color> cList = part.C;
                List<float2> wList = part.W;
                List<int> tList = part.T;
                List<float> faceTone = part.FaceTone;
                int faces = tList.Count / 3;
                int vertices = pList.Count;
                float3[] faceNormals = Scratch(ref s_faceNormals, faces);
                float3[] faceUnit = Scratch(ref s_faceUnit, faces);
                float3[] faceCentroids = Scratch(ref s_faceCentroids, faces);
                int[] start = Scratch(ref s_aroundStart, vertices + 1);
                int[] aroundFaces = Scratch(ref s_aroundFaces, faces * 3);
                Array.Clear(start, 0, vertices + 1);
                for (int f = 0; f < faces; f++)
                {
                    int b = f * 3;
                    int t0 = tList[b];
                    int t1 = tList[b + 1];
                    int t2 = tList[b + 2];
                    float3 p0 = pList[t0];
                    float3 p1 = pList[t1];
                    float3 p2 = pList[t2];
                    float3 fn = math.cross(p1 - p0, p2 - p0);
                    faceNormals[f] = fn;
                    faceUnit[f] = math.normalizesafe(fn);
                    faceCentroids[f] = (p0 + p1 + p2) * (1f / 3f);
                    start[t0 + 1]++;
                    start[t1 + 1]++;
                    start[t2 + 1]++;
                }

                for (int v = 0; v < vertices; v++) start[v + 1] += start[v];
                // Fill each vertex's run front to back; start[v] advances to start[v + 1] and is rewound below.
                for (int f = 0; f < faces; f++)
                {
                    int b = f * 3;
                    aroundFaces[start[tList[b]]++] = f;
                    aroundFaces[start[tList[b + 1]]++] = f;
                    aroundFaces[start[tList[b + 2]]++] = f;
                }

                for (int v = vertices; v > 0; v--) start[v] = start[v - 1];
                start[0] = 0;

                Reserve(faces * 3);
                bool partHasLeaf = part.HasLeaf;
                if ((_hasLeaf || partHasLeaf) && _leaf.Capacity < _positions.Count + faces * 3)
                    _leaf.Capacity = Math.Max(_positions.Count + faces * 3, _leaf.Capacity * 2);
                List<int> dstTris = _triangles[subMesh];
                if (dstTris.Capacity < dstTris.Count + faces * 3)
                    dstTris.Capacity = Math.Max(dstTris.Count + faces * 3, dstTris.Capacity * 2);
                bool hasFaceTone = faceTone.Count > 0;
                for (int f = 0; f < faces; f++)
                {
                    float3 flat = math.normalizesafe(faceNormals[f], new float3(0f, 1f, 0f));
                    float3 centroid = faceCentroids[f];
                    float tone = hasFaceTone ? faceTone[f] : 1f;
                    int b = f * 3;
                    for (int k = 0; k < 3; k++)
                    {
                        int v = tList[b + k];
                        float3 sum = float3.zero;
                        float curvSum = 0f;
                        int curvCount = 0;
                        int aEnd = start[v + 1];
                        for (int a = start[v]; a < aEnd; a++)
                        {
                            int other = aroundFaces[a];
                            if (math.dot(faceUnit[other], flat) >= creaseCos)
                            {
                                sum += faceNormals[other];
                            }

                            // PA-05-01 (P1): Zero-runtime-cost convex ridge highlight (+5~8%) & concave crease AO (-10~15%).
                            if (other != f)
                            {
                                float3 delta = faceCentroids[other] - centroid;
                                float distSq = math.lengthsq(delta);
                                if (distSq > 1e-8f)
                                {
                                    curvSum += math.dot(faceUnit[other] - flat, delta * math.rsqrt(distSq));
                                    curvCount++;
                                }
                            }
                        }

                        float curvScale = 1f;
                        if (curvCount > 0)
                        {
                            float curv = math.clamp(curvSum / curvCount, -1f, 1f);
                            if (curv > 0.15f)
                            {
                                curvScale = 1f + math.smoothstep(0.15f, 0.95f, curv) * 0.07f;
                            }
                            else if (curv < -0.15f)
                            {
                                curvScale = 1f - math.smoothstep(0.15f, 0.95f, -curv) * 0.13f;
                            }
                        }

                        float scale = tone * curvScale;
                        Color c = cList[v];
                        c.r = math.min(c.r * scale, 1.29f);
                        c.g = math.min(c.g * scale, 1.29f);
                        c.b = math.min(c.b * scale, 1.29f);
                        dstTris.Add(_positions.Count);
                        float3 normal = math.normalizesafe(sum, flat);
                        Vector2 lf = partHasLeaf ? (Vector2)part.Leaf(v) : default;
                        if (finish == null) PushNoFinish(pList[v], normal, c, wList[v], lf);
                        else Push(pList[v], normal, c, wList[v], lf, finish);
                    }
                }

                // A rare huge part must not pin its scratch for the rest of the run.
                if (faces > FacetScratchKeep)
                {
                    s_faceNormals = Array.Empty<float3>();
                    s_faceUnit = Array.Empty<float3>();
                    s_faceCentroids = Array.Empty<float3>();
                    s_aroundFaces = Array.Empty<int>();
                }

                if (vertices > FacetScratchKeep) s_aroundStart = Array.Empty<int>();
            }

            private void PushNoFinish(float3 position, float3 normal, Color color, float2 wind, Vector2 leaf)
            {
                if (!_hasLeaf && leaf.y > 0f)
                {
                    _hasLeaf = true;
                    int count = _positions.Count;
                    if (_leaf.Capacity < count + 1) _leaf.Capacity = Math.Max(count + 1, _positions.Capacity);
                    for (int i = 0; i < count; i++) _leaf.Add(default);
                }
                if (_hasLeaf) _leaf.Add(leaf);
                _positions.Add(position);
                _normals.Add(normal);
                _colors.Add(color);
                _wind.Add(wind);
            }

            private void Push(float3 position, float3 normal, Color color, float2 wind, Vector2 leaf, Finish finish)
            {
                if (!_hasLeaf && leaf.y > 0f)
                {
                    _hasLeaf = true;
                    int count = _positions.Count;
                    if (_leaf.Capacity < count + 1) _leaf.Capacity = Math.Max(count + 1, _positions.Capacity);
                    for (int i = 0; i < count; i++) _leaf.Add(default);
                }
                if (_hasLeaf) _leaf.Add(leaf);
                (normal, color) = finish(position, normal, color);
                _positions.Add(position);
                _normals.Add(normal);
                _colors.Add(color);
                _wind.Add(wind);
            }

#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
            internal static bool KeepMeshReadableForTests;
#endif

            /// <summary>Vertices emitted so far; ToMesh merges identical ones in place, so read it before ToMesh.</summary>
            public int EmittedVertexCount => _positions.Count;

            public Mesh ToMesh(string name, bool makeNoLongerReadable = true)
            {
                Weld();
                var mesh = new Mesh { name = name };
                if (_positions.Count > ushort.MaxValue) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(_positions);
                mesh.SetNormals(_normals);
                mesh.SetColors(_colors);
                mesh.SetUVs(1, _wind);
                if (_hasLeaf) mesh.SetUVs(3, _leaf);
                mesh.subMeshCount = _fixedSubMeshes > 0 ? _fixedSubMeshes : _triangles[1].Count > 0 ? 2 : 1;
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    mesh.SetTriangles(_triangles[s], s, calculateBounds: false);
                }

                mesh.RecalculateBounds();
                // The vertex shader leans crowns downwind; static bounds must already contain that, or a tree at the
                // screen edge is culled while its swaying crown is still in view.
                Bounds bounds = mesh.bounds;
                bounds.Expand(0.35f);
                mesh.bounds = bounds;
                // PA-05-06 (P2): Free CPU-side mesh copies for static procedural meshes at runtime (Steam Deck shared RAM);
                // NPC meshes pass makeNoLongerReadable: false so ResidentStride can still read vertices and UV2.
                if (makeNoLongerReadable && Application.isPlaying
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
                    && !KeepMeshReadableForTests
#endif
                   )
                {
                    mesh.UploadMeshData(true);
                }

                return mesh;
            }

            // Faceted emission writes three vertices per triangle, so neighbours within a crease repeat the same vertex
            // many times over (~48 B each, CPU and GPU). Merging vertices whose every attribute is bit-identical keeps
            // each triangle's corners exactly as emitted: same picture, fewer vertices. First occurrence keeps the order
            // deterministic; UV1 is in the key, so the NPC and wall construction tags stay per vertex.
            // In place, with reusable flat int[] hash buckets: zero per-call dictionary allocations and fast Mono2x lookups.
            private static int[] s_weldBuckets = Array.Empty<int>();
            private static int[] s_weldNext = Array.Empty<int>();
            private static int[] s_weldHashes = Array.Empty<int>();
            private static int[] s_weldRemap = Array.Empty<int>();
            private const int WeldScratchKeep = 1 << 16;

            private void Weld()
            {
                int n = _positions.Count;
                if (n == 0) return;
                int bucketCount = 16;
                int target = n * 2;
                while (bucketCount < target) bucketCount <<= 1;
                if (s_weldBuckets.Length < bucketCount) s_weldBuckets = new int[bucketCount];
                if (s_weldNext.Length < n) s_weldNext = new int[Math.Max(n, s_weldNext.Length * 2)];
                if (s_weldHashes.Length < n) s_weldHashes = new int[Math.Max(n, s_weldHashes.Length * 2)];
                if (s_weldRemap.Length < n) s_weldRemap = new int[Math.Max(n, s_weldRemap.Length * 2)];
                int[] buckets = s_weldBuckets;
                int[] next = s_weldNext;
                int[] hashes = s_weldHashes;
                int[] remap = s_weldRemap;
                int mask = bucketCount - 1;
                Array.Clear(buckets, 0, bucketCount);

                bool hasLeaf = _hasLeaf;
                int count = 0;
                for (int v = 0; v < n; v++)
                {
                    Vector3 p = _positions[v];
                    Vector3 nm = _normals[v];
                    Color c = _colors[v];
                    Vector2 w = _wind[v];
                    Vector2 lf = hasLeaf ? _leaf[v] : default;
                    int p0 = math.asint(p.x), p1 = math.asint(p.y), p2 = math.asint(p.z);
                    int n0 = math.asint(nm.x), n1 = math.asint(nm.y), n2 = math.asint(nm.z);
                    int c0 = math.asint(c.r), c1 = math.asint(c.g), c2 = math.asint(c.b), c3 = math.asint(c.a);
                    int w0 = math.asint(w.x), w1 = math.asint(w.y);
                    int h;
                    unchecked
                    {
                        h = p0;
                        h = h * 31 + p1;
                        h = h * 31 + p2;
                        h = h * 31 + n0;
                        h = h * 31 + n1;
                        h = h * 31 + n2;
                        h = h * 31 + c0;
                        h = h * 31 + c1;
                        h = h * 31 + c2;
                        h = h * 31 + c3;
                        h = h * 31 + w0;
                        h = h * 31 + w1;
                        h = h * 31 + (hasLeaf ? lf.GetHashCode() : 0);
                        h ^= h >> 16;
                    }

                    int b = h & mask;
                    int kept = -1;
                    for (int cur = buckets[b] - 1; cur >= 0; cur = next[cur])
                    {
                        if (hashes[cur] != h) continue;
                        if (hasLeaf && !_leaf[cur].Equals(lf)) continue;
                        Vector3 ep = _positions[cur];
                        if (math.asint(ep.x) != p0 || math.asint(ep.y) != p1 || math.asint(ep.z) != p2) continue;
                        Vector3 en = _normals[cur];
                        if (math.asint(en.x) != n0 || math.asint(en.y) != n1 || math.asint(en.z) != n2) continue;
                        Color ec = _colors[cur];
                        if (math.asint(ec.r) != c0 || math.asint(ec.g) != c1 || math.asint(ec.b) != c2 || math.asint(ec.a) != c3) continue;
                        Vector2 ew = _wind[cur];
                        if (math.asint(ew.x) != w0 || math.asint(ew.y) != w1) continue;
                        kept = cur;
                        break;
                    }

                    if (kept < 0)
                    {
                        kept = count++;
                        hashes[kept] = h;
                        next[kept] = buckets[b] - 1;
                        buckets[b] = kept + 1;
                        if (kept != v)
                        {
                            _positions[kept] = p;
                            _normals[kept] = nm;
                            _colors[kept] = c;
                            _wind[kept] = w;
                            if (hasLeaf) _leaf[kept] = lf;
                        }
                    }

                    remap[v] = kept;
                }

                if (count < n)
                {
                    _positions.RemoveRange(count, n - count);
                    _normals.RemoveRange(count, n - count);
                    _colors.RemoveRange(count, n - count);
                    _wind.RemoveRange(count, n - count);
                    if (hasLeaf) _leaf.RemoveRange(count, n - count);
                }

                for (int s = 0; s < _triangles.Length; s++)
                {
                    List<int> list = _triangles[s];
                    for (int i = 0; i < list.Count; i++) list[i] = remap[list[i]];
                }

                if (buckets.Length > WeldScratchKeep * 2) s_weldBuckets = Array.Empty<int>();
                if (next.Length > WeldScratchKeep) s_weldNext = Array.Empty<int>();
                if (hashes.Length > WeldScratchKeep) s_weldHashes = Array.Empty<int>();
                if (remap.Length > WeldScratchKeep) s_weldRemap = Array.Empty<int>();
            }
        }

        /// <summary>Unit icosphere, subdivided; shared read-only data.</summary>
        internal sealed class Ico
        {
            private static readonly Dictionary<int, Ico> Cache = new Dictionary<int, Ico>();

            public float3[] Vertices;
            public int[] Triangles;

            public static Ico Get(int detail)
            {
                if (Cache.TryGetValue(detail, out Ico ico))
                {
                    return ico;
                }

                float g = (1f + math.sqrt(5f)) * 0.5f;
                var vertices = new List<float3>
                {
                    new float3(-1, g, 0), new float3(1, g, 0), new float3(-1, -g, 0), new float3(1, -g, 0),
                    new float3(0, -1, g), new float3(0, 1, g), new float3(0, -1, -g), new float3(0, 1, -g),
                    new float3(g, 0, -1), new float3(g, 0, 1), new float3(-g, 0, -1), new float3(-g, 0, 1),
                };
                for (int i = 0; i < vertices.Count; i++)
                {
                    vertices[i] = math.normalize(vertices[i]);
                }

                var triangles = new List<int>
                {
                    0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                    3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
                };
                for (int d = 0; d < detail; d++)
                {
                    var midpoints = new Dictionary<long, int>();
                    var next = new List<int>(triangles.Count * 4);
                    for (int t = 0; t < triangles.Count; t += 3)
                    {
                        int a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
                        int ab = Midpoint(vertices, midpoints, a, b);
                        int bc = Midpoint(vertices, midpoints, b, c);
                        int ca = Midpoint(vertices, midpoints, c, a);
                        next.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                    }

                    triangles = next;
                }

                ico = new Ico { Vertices = vertices.ToArray(), Triangles = triangles.ToArray() };
                Cache[detail] = ico;
                return ico;
            }

            private static int Midpoint(List<float3> vertices, Dictionary<long, int> midpoints, int a, int b)
            {
                long key = ((long)math.min(a, b) << 32) | (uint)math.max(a, b);
                if (!midpoints.TryGetValue(key, out int index))
                {
                    index = vertices.Count;
                    vertices.Add(math.normalize(vertices[a] + vertices[b]));
                    midpoints[key] = index;
                }

                return index;
            }
        }
    }
}
