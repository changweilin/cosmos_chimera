using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>Which UMA race a resident is assembled on.</summary>
    /// <remarks>REQ: docs/design/npc-uma-looks.md#種族覆蓋. Pre: none. Post: closed set. Side effects: none.</remarks>
    internal enum NpcUmaBase
    {
        Humanoid,
        Skeleton,

        /// <summary>機械人: its own UMA race of rigid chassis parts, like the skeleton (npc-world-races.md#uma-承載).</summary>
        Automaton,
    }

    /// <summary>How a painted iris is drawn (Cosmimera/NpcEye _PupilType).</summary>
    /// <remarks>REQ: docs/design/npc-uma-looks.md#眼睛. Pre: none. Post: closed set; values match the shader. Side effects: none.</remarks>
    internal enum NpcEyeType
    {
        Round,
        Slit,

        /// <summary>No pupil: the whole iris is a light.</summary>
        Glow,

        /// <summary>Nearly all pupil, the iris a thin rim (birds, fish).</summary>
        Bead,

        /// <summary>A dark ring around a bright core.</summary>
        Ring,
    }

    /// <summary>One resident's eyes: type, per-eye iris colour, sclera, sizes and glow.</summary>
    /// <remarks>
    /// REQ: docs/design/npc-uma-looks.md#眼睛. Pre: built by NpcMeshes.EyesOf. Post: immutable; IrisScale in [0.6, 1],
    /// PupilScale in [0.7, 1.3], Glow in [0, 1]. Side effects: none.
    /// </remarks>
    internal readonly struct NpcEyes
    {
        public NpcEyes(NpcEyeType type, Color left, Color right, Color sclera, float irisScale, float pupilScale, float glow)
        {
            Type = type;
            Left = left;
            Right = right;
            Sclera = sclera;
            IrisScale = irisScale;
            PupilScale = pupilScale;
            Glow = glow;
        }

        public NpcEyeType Type { get; }

        /// <summary>Iris colour of the left eye.</summary>
        public Color Left { get; }

        /// <summary>Iris colour of the right eye; differs from Left only for odd eyes.</summary>
        public Color Right { get; }

        public Color Sclera { get; }

        /// <summary>Iris radius as a share of the painted iris disc.</summary>
        public float IrisScale { get; }

        public float PupilScale { get; }

        public float Glow { get; }
    }

    /// <summary>One resident's beast head slot settings: shape key weights and the tones of its separate materials.</summary>
    /// <remarks>
    /// REQ: docs/design/npc-uma-looks.md#獸頭. Pre: built by NpcMeshes.BeastHeadOf. Post: immutable; Snout and Ruff in
    /// [0, 1], 0 where the race's head has no such key. Side effects: none.
    /// </remarks>
    internal readonly struct NpcBeastHead
    {
        public NpcBeastHead(float snout, float ruff, Color muzzle, Color pale)
        {
            Snout = snout;
            Ruff = ruff;
            Muzzle = muzzle;
            Pale = pale;
        }

        /// <summary>Weight of the slot's "npc_snout" key: 0 the race's shortest snout, 1 its longest.</summary>
        public float Snout { get; }

        /// <summary>Weight of the slot's "npc_ruff" key: 0 the smallest werewolf ruff, 1 the largest.</summary>
        public float Ruff { get; }

        /// <summary>Colour of the werewolf muzzle material, lighter or darker than the skin.</summary>
        public Color Muzzle { get; }

        /// <summary>Colour of the reptile jaw and the werewolf ruff, paler than the skin.</summary>
        public Color Pale { get; }
    }

    /// <summary>One resident's cut slot shape key weights: the top's hem and ease, the skirt's length and flare, and
    /// the braid band's width.</summary>
    /// <remarks>
    /// REQ: docs/design/npc-uma-looks.md#服裝 (Q-A26 = A). Pre: built by NpcMeshes.GarmentFitOf. Post: immutable; every
    /// weight in [0, 1], 0 where the worn slot has no such key (a robe's or wrap's fixed hem, no skirt). Side effects: none.
    /// </remarks>
    internal readonly struct NpcGarmentFit
    {
        public NpcGarmentFit(float hem, float ease, float fall, float flare, float border)
        {
            Hem = hem;
            Ease = ease;
            Fall = fall;
            Flare = flare;
            Border = border;
        }

        /// <summary>Weight of the top slot's "npc_hem" key: 0 the cut's shortest hem, 1 its longest.</summary>
        public float Hem { get; }

        /// <summary>Weight of the top slot's "npc_ease" key: 0 the cut's closest fit, 1 its loosest.</summary>
        public float Ease { get; }

        /// <summary>Weight of the skirt slot's "npc_fall" key: 0 the cut's shortest skirt, 1 its longest.</summary>
        public float Fall { get; }

        /// <summary>Weight of the skirt slot's "npc_flare" key: 0 the narrowest flare, 1 the widest.</summary>
        public float Flare { get; }

        /// <summary>Weight of the "npc_border" key (the top's braid band, or the robe skirt's): 0 the thinnest band, 1 the
        /// widest.</summary>
        public float Border { get; }
    }

    /// <summary>One resident's skin marks: soft layers by strength, spots by which of the painted sites show.</summary>
    /// <remarks>
    /// REQ: docs/design/npc-uma-looks.md#臉部痕跡. Pre: built by NpcMeshes.FaceMarksOf. Post: immutable; every strength in
    /// [0, 1] (0 = absent); Moles uses the low <see cref="MoleSites"/> bits, Acne the low <see cref="AcneSites"/> bits,
    /// each bit one site of the face mark map (NpcFaceMarkMaps). On a beast head slot the same channels carry the beast
    /// kinds its own maps paint (NpcFaceMarkMaps.BakeBeast): Freckles the spots or stripes, Circles the dark eye patches,
    /// Crows and Bags two old scars; Blush, Moles and Acne stay 0. Side effects: none.
    /// </remarks>
    internal readonly struct NpcFaceMarks
    {
        /// <summary>Mole sites painted on every face mark map.</summary>
        public const int MoleSites = 12;

        /// <summary>Acne sites painted on every face mark map.</summary>
        public const int AcneSites = 20;

        public NpcFaceMarks(float blush, float freckles, float bags, float circles, float crows, uint moles, uint acne)
        {
            Blush = blush;
            Freckles = freckles;
            Bags = bags;
            Circles = circles;
            Crows = crows;
            Moles = moles;
            Acne = acne;
        }

        public float Blush { get; }

        public float Freckles { get; }

        /// <summary>Crease under each eye.</summary>
        public float Bags { get; }

        /// <summary>Dark shade under each eye.</summary>
        public float Circles { get; }

        /// <summary>Crow's feet at the outer corners of the eyes.</summary>
        public float Crows { get; }

        public uint Moles { get; }

        public uint Acne { get; }

        /// <summary>Whether any mark shows.</summary>
        public bool Any => Blush > 0f || Freckles > 0f || Bags > 0f || Circles > 0f || Crows > 0f || Moles != 0u || Acne != 0u;
    }

    /// <summary>One resident's look as UMA would need it: DNA values, wardrobe slots and colours.</summary>
    /// <remarks>
    /// REQ: docs/design/npc-uma-looks.md, ADR-0015 decision 1 — the description is plain data so the gates can run in
    /// EditMode before any UMA race exists; slot ids name the parts the race must provide.
    /// Pre: built by <see cref="NpcMeshes.UmaRecipeOf"/>. Post: immutable; Dna is indexed like
    /// <see cref="NpcMeshes.UmaChannels"/>. Side effects: none.
    /// </remarks>
    internal sealed class NpcUmaRecipe
    {
        /// <summary>Wraps an assembled recipe; slot ids are null where the resident wears nothing in that place.</summary>
        /// <remarks>
        /// Pre: dna.Length == UmaChannels.Count; colours.Length == ColourNames.Length.
        /// Post: the properties return the arguments unchanged. Side effects: keeps the arrays (callers must not edit them).
        /// </remarks>
        public NpcUmaRecipe(NpcUmaBase umaBase, NpcSex sex, string headSlot, float[] dna, string hair, string beard,
            string upper, string lower, string headwear, string piece, string trim, string[] extras, NpcGarmentFit fit, bool cane,
            bool bandaged, Color[] colours, NpcEyes eyes, NpcFaceMarks marks, bool hatted, NpcBeastHead beast)
        {
            Contract.Requires(dna != null && dna.Length == NpcMeshes.UmaChannels.Count, "dna must cover every channel");
            Contract.Requires(colours != null && colours.Length == ColourNames.Length, "colours must cover every slot colour");
            Contract.Requires(extras != null, "extras must not be null (empty when none)");
            Base = umaBase;
            Sex = sex;
            HeadSlot = headSlot;
            _dna = dna;
            Hair = hair;
            Beard = beard;
            Upper = upper;
            Lower = lower;
            Headwear = headwear;
            Piece = piece;
            Trim = trim;
            _extras = extras;
            Fit = fit;
            Cane = cane;
            Bandaged = bandaged;
            _colours = colours;
            Eyes = eyes;
            Marks = marks;
            Hatted = hatted;
            Beast = beast;
        }

        /// <summary>Shape and tones of the beast head slot; default when HeadSlot is null.</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none.</remarks>
        public NpcBeastHead Beast { get; }

        /// <summary>Something sits on the scalp (era headwear or a role's hat), so the hair slot's "npc_hat" key presses the
        /// hair under it.</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none.</remarks>
        public bool Hatted { get; }

        /// <summary>Skin marks, passed to the skin shader.</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none.</remarks>
        public NpcFaceMarks Marks { get; }

        /// <summary>Eye type, colours and sizes, passed to the eye shader.</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none.</remarks>
        public NpcEyes Eyes { get; }

        /// <summary>Names of <see cref="Colour"/> indices, in order.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public static readonly string[] ColourNames = { "skin", "hair", "cloth", "cloth2", "accent", "leather", "metal", "glow", "bone", "braid" };

        private readonly float[] _dna;
        private readonly Color[] _colours;
        private readonly string[] _extras;

        /// <summary>UMA race to assemble on.</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none.</remarks>
        public NpcUmaBase Base { get; }

        /// <summary>Sex of the body mesh.</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none.</remarks>
        public NpcSex Sex { get; }

        /// <summary>Head-replacing slot of a beast race; null keeps the humanoid head.</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none.</remarks>
        public string HeadSlot { get; }

        /// <summary>Hair slot; null when bald or furred.</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none.</remarks>
        public string Hair { get; }

        /// <summary>Beard slot; null when beardless.</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none.</remarks>
        public string Beard { get; }

        /// <summary>Top slot, "top_&lt;cut&gt;_&lt;sleeve&gt;" (sleeve Bare, Short or Long); its hem and ease are
        /// <see cref="Fit"/> weights.</summary>
        /// <remarks>Pre: none. Post: as constructed, never null. Side effects: none. REQ: npc-uma-looks.md#服裝.</remarks>
        public string Upper { get; }

        /// <summary>Skirt ("skirt_&lt;cut&gt;", length and flare as <see cref="Fit"/> weights) or trousers ("legs_Tight",
        /// "legs_Loose"); null for bare legs (a primal resident not in a skirt).</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none. REQ: npc-uma-looks.md#服裝.</remarks>
        public string Lower { get; }

        /// <summary>Small slots worn with the cut, each in a wardrobe region of its own: boots ("boots_&lt;era&gt;"), puffed
        /// shoulders, wide cuffs, the wasteland right sleeve; then the race's wings, tail and cape (NpcMeshes.AppendageSlotsOf),
        /// which swing on bone chains of their own.</summary>
        /// <remarks>Pre: none. Post: as constructed, never null, in a fixed order. Side effects: none.</remarks>
        public IReadOnlyList<string> Extras => _extras;

        /// <summary>Shape key weights of the top and skirt slots.</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none.</remarks>
        public NpcGarmentFit Fit { get; }

        /// <summary>Era headwear slot; null when bareheaded.</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none.</remarks>
        public string Headwear { get; }

        /// <summary>Region signature-piece slot; null when not worn.</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none.</remarks>
        public string Piece { get; }

        /// <summary>Era trim slot ("trim_&lt;era&gt;": bone beads, buttons, a brass pauldron, a light plate, a scarf); null
        /// for an era whose dress has none (agrarian, mercantile).</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none. REQ: npc-uma-looks.md#服裝.</remarks>
        public string Trim { get; }

        /// <summary>Carries a cane (procedural, held in the hand).</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none.</remarks>
        public bool Cane { get; }

        /// <summary>Wears bandages (decal or small slot).</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none.</remarks>
        public bool Bandaged { get; }

        /// <summary>Value of DNA channel <paramref name="i"/> in the channel's own unit.</summary>
        /// <remarks>Pre: 0 ≤ i &lt; UmaChannels.Count. Post: finite. Side effects: none.</remarks>
        public float Dna(int i)
        {
            Contract.Requires(i >= 0 && i < _dna.Length, "channel index out of range");
            return _dna[i];
        }

        /// <summary>Colour <paramref name="i"/> (see <see cref="ColourNames"/>), passed to the shader rather than baked.</summary>
        /// <remarks>Pre: 0 ≤ i &lt; ColourNames.Length. Post: as drawn. Side effects: none.</remarks>
        public Color Colour(int i)
        {
            Contract.Requires(i >= 0 && i < _colours.Length, "colour index out of range");
            return _colours[i];
        }

        /// <summary>Canonical text of the recipe at save precision (DNA in permille of its range, colours in 8 bits).</summary>
        /// <remarks>
        /// REQ: characters.md#捏臉範圍 — looks are stored as integer permille sliders, so two recipes equal at that
        /// precision are the same person on screen.
        /// Pre: none. Post: equal recipes give equal keys. Side effects: allocates a string.
        /// </remarks>
        public string Key()
        {
            var sb = new StringBuilder(512);
            sb.Append(Base).Append('|').Append(Sex).Append('|').Append(HeadSlot).Append('|').Append(Hair).Append('|')
                .Append(Beard).Append('|').Append(Upper).Append('|').Append(Lower).Append('|').Append(Headwear).Append('|')
                .Append(Piece).Append('|').Append(Trim).Append('|').Append(string.Join("+", _extras)).Append('|')
                .Append((int)math.round(1000f * Fit.Hem)).Append(',').Append((int)math.round(1000f * Fit.Ease)).Append(',')
                .Append((int)math.round(1000f * Fit.Fall)).Append(',').Append((int)math.round(1000f * Fit.Flare))
                .Append(',').Append((int)math.round(1000f * Fit.Border)).Append('|')
                .Append(Cane ? 1 : 0).Append(Bandaged ? 1 : 0).Append(Hatted ? 1 : 0);
            for (int i = 0; i < _dna.Length; i++)
            {
                sb.Append(',').Append(NpcMeshes.UmaChannels[i].Permille(_dna[i]));
            }

            foreach (Color c in new[] { Eyes.Left, Eyes.Right, Eyes.Sclera }.Concat(_colours))
            {
                Color32 c32 = c;
                sb.Append('#').Append(c32.r).Append('.').Append(c32.g).Append('.').Append(c32.b);
            }

            sb.Append('|').Append(Eyes.Type).Append(',').Append((int)math.round(1000f * Eyes.IrisScale)).Append(',')
                .Append((int)math.round(1000f * Eyes.PupilScale)).Append(',').Append((int)math.round(1000f * Eyes.Glow));
            sb.Append('|').Append((int)math.round(1000f * Marks.Blush)).Append(',').Append((int)math.round(1000f * Marks.Freckles)).Append(',')
                .Append((int)math.round(1000f * Marks.Bags)).Append(',').Append((int)math.round(1000f * Marks.Circles)).Append(',')
                .Append((int)math.round(1000f * Marks.Crows)).Append(',').Append(Marks.Moles).Append(',').Append(Marks.Acne);
            sb.Append('|').Append((int)math.round(1000f * Beast.Snout)).Append(',').Append((int)math.round(1000f * Beast.Ruff));
            foreach (Color c in new[] { Beast.Muzzle, Beast.Pale })
            {
                Color32 c32 = c;
                sb.Append('#').Append(c32.r).Append('.').Append(c32.g).Append('.').Append(c32.b);
            }

            return sb.ToString();
        }
    }

    public static partial class NpcMeshes
    {
        /// <summary>Everything Build draws before it starts meshing, replayed in Build's own order.</summary>
        /// <remarks>Pre: built by <see cref="UmaSampleOf"/>. Post: plain copy. Side effects: none.</remarks>
        internal struct UmaSample
        {
            public NpcSpec Spec;
            public Traits Traits;
            public Look Look;
            public Rig Rig;
            public Face Face;
            public float Ear;
            public BeastDraws Beast;
        }

        /// <summary>A beast head's own draws on the head stream, in the units the procedural head draws them.</summary>
        /// <remarks>Pre: none. Post: plain copy; zero for races without a head slot. Side effects: none.</remarks>
        internal struct BeastDraws
        {
            /// <summary>Snout length, head radii (werewolf, lizardfolk, dragonkin).</summary>
            public float Snout;

            /// <summary>Werewolf ruff size factor.</summary>
            public float Ruff;

            /// <summary>Werewolf muzzle shade against the skin.</summary>
            public float MuzzleShade;

            /// <summary>Simian bare-face colour, which the head slot's muzzle takes; alpha 0 for every other race.</summary>
            public Color Face;
        }

        /// <summary>One DNA channel the UMA race must provide, with the range its converter has to cover.</summary>
        /// <remarks>
        /// REQ: docs/design/npc-uma-looks.md#原則 — Min/Max are the contract for the DNA converter: every value the
        /// sampling can produce lies inside, so nothing is clamped away.
        /// Pre: Min &lt; Max. Post: immutable. Side effects: none.
        /// </remarks>
        internal sealed class UmaChannel
        {
            internal UmaChannel(string name, string source, float min, float max, Func<UmaSample, float> read)
            {
                Name = name;
                Source = source;
                Min = min;
                Max = max;
                Read = read;
            }

            /// <summary>DNA name the converter binds to.</summary>
            /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
            public string Name { get; }

            /// <summary>Sample fields the channel carries, as "Struct.Field" separated by commas.</summary>
            /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
            public string Source { get; }

            /// <summary>Lowest value the converter must accept.</summary>
            /// <remarks>Pre: none. Post: constant, &lt; Max. Side effects: none.</remarks>
            public float Min { get; }

            /// <summary>Highest value the converter must accept.</summary>
            /// <remarks>Pre: none. Post: constant, &gt; Min. Side effects: none.</remarks>
            public float Max { get; }

            /// <summary>Reads the channel's value from a sample.</summary>
            /// <remarks>Pre: sample non-default. Post: pure function of the sample. Side effects: none.</remarks>
            public Func<UmaSample, float> Read { get; }

            /// <summary>The value as integer permille of the channel's range, as a slider would store it.</summary>
            /// <remarks>Pre: finite value. Post: in [0, 1000] when the value lies in [Min, Max]. Side effects: none.</remarks>
            public int Permille(float value) => (int)math.round(1000f * (value - Min) / (Max - Min));

            /// <summary>The value as a UMA DNA value: 0 at Min, 1 at Max.</summary>
            /// <remarks>Pre: finite value. Post: in [0, 1] when the value lies in [Min, Max]. Side effects: none.</remarks>
            public float Dna01(float value) => (value - Min) / (Max - Min);
        }

        private static float Over(float a, float b) => b > 0f ? a / b : 0f;

        // Body channels read the posed rig rather than the traits: the rig already folds race, blood, sex, age, muscle and
        // fat into lengths and radii, which is what UMA bones and blendshapes have to reproduce. Ratios to height keep the
        // channels independent of overall scale.
        // Ranges: where the sampling clamps (shares, fat, muscle, eye opening, limb-node factors, lean, height) the
        // clamp bounds themselves; elsewhere the span of 20 000 random residents (UmaRecipeGateTests.ProbeChannelSpans)
        // widened by a quarter on each side, floored at 0 for sizes and thicknesses. The gate test re-checks them on
        // fresh seeds.
        private static readonly UmaChannel[] Channels =
        {
            new UmaChannel("body.height", "Rig.H,Traits.HeightM", 0.5f, 2.7f, s => s.Rig.H),
            new UmaChannel("body.headRatio", "Rig.HeadR,Traits.Head,Look.Grown", 0.05315f, 0.189f, s => Over(s.Rig.HeadR, s.Rig.H)),
            new UmaChannel("body.legShare", "Rig.Hip,Traits.LegShare", 0.2638f, 0.5838f, s => Over(s.Rig.Hip.y, s.Rig.H)),
            new UmaChannel("body.shoulder", "Rig.ShoulderR,Traits.Shoulder", 0.03697f, 0.2635f, s => Over(s.Rig.ShoulderR.x, s.Rig.H)),
            new UmaChannel("body.trunkWidth", "Rig.TrunkX", 0.03401f, 0.2424f, s => Over(s.Rig.TrunkX, s.Rig.H)),
            new UmaChannel("body.trunkDepth", "Rig.TrunkZ,Traits.Bulk", 0f, 0.2118f, s => Over(s.Rig.TrunkZ, s.Rig.H)),
            new UmaChannel("body.hipWidth", "Rig.HipR", 0.0148f, 0.1692f, s => Over(s.Rig.HipR.x, s.Rig.H)),
            new UmaChannel("body.belly", "Rig.Belly,Look.Fat", 0.4443f, 1.859f, s => s.Rig.Belly),
            new UmaChannel("body.bulk", "Rig.Bulk", 0f, 2.287f, s => s.Rig.Bulk),
            new UmaChannel("body.neck", "Rig.NeckR", 0.1277f, 0.7497f, s => Over(s.Rig.NeckR, s.Rig.HeadR)),
            new UmaChannel("body.armLength", "Traits.Arm", 1f, 1.2f, s => s.Traits.Arm),
            new UmaChannel("body.armRadius", "Rig.ArmR", 0f, 0.08755f, s => Over(s.Rig.ArmR, s.Rig.H)),
            new UmaChannel("body.legRadius", "Rig.LegR", 0f, 0.125f, s => Over(s.Rig.LegR, s.Rig.H)),
            new UmaChannel("limb.thigh", "Rig.ThighR", 1.012f, 1.438f, s => Over(s.Rig.ThighR, s.Rig.LegR)),
            new UmaChannel("limb.thighMid", "Rig.ThighMidR", 0.968f, 1.375f, s => Over(s.Rig.ThighMidR, s.Rig.LegR)),
            new UmaChannel("limb.knee", "Rig.KneeRad", 0.774f, 0.9288f, s => Over(s.Rig.KneeRad, s.Rig.LegR)),
            new UmaChannel("limb.calf", "Rig.CalfR", 0.8096f, 1.058f, s => Over(s.Rig.CalfR, s.Rig.LegR)),
            new UmaChannel("limb.ankle", "Rig.AnkleRad", 0.528f, 0.648f, s => Over(s.Rig.AnkleRad, s.Rig.LegR)),
            new UmaChannel("limb.upperArm", "Rig.UpperR", 1.012f, 1.403f, s => Over(s.Rig.UpperR, s.Rig.ArmR)),
            new UmaChannel("limb.upperArmMid", "Rig.UpperMidR", 0.968f, 1.342f, s => Over(s.Rig.UpperMidR, s.Rig.ArmR)),
            new UmaChannel("limb.elbow", "Rig.ElbowRad", 0.774f, 0.9288f, s => Over(s.Rig.ElbowRad, s.Rig.ArmR)),
            new UmaChannel("limb.forearm", "Rig.ForeR", 0.836f, 1.093f, s => Over(s.Rig.ForeR, s.Rig.ArmR)),
            new UmaChannel("limb.wrist", "Rig.WristR", 0.5984f, 0.7344f, s => Over(s.Rig.WristR, s.Rig.ArmR)),
            new UmaChannel("spine.lean", "Rig.Fwd,Traits.Hunch,Look.Stoop", 0f, 0.6f, s => math.asin(math.clamp(s.Rig.Fwd.z, -1f, 1f))),
            new UmaChannel("body.muscle", "Look.Muscle", -3f, 3f, s => s.Look.Muscle),
            new UmaChannel("body.fat", "Look.Fat,Traits.Fat", 0.03f, 0.55f, s => s.Look.Fat),
            new UmaChannel("body.grown", "Look.Grown,Look.Child", 0.52f, 1f, s => s.Look.Grown),

            new UmaChannel("face.skullWidth", "Face.SkullW", 0.6519f, 1.355f, s => s.Face.SkullW),
            new UmaChannel("face.skullHeight", "Face.SkullH", 0.7954f, 1.5f, s => s.Face.SkullH),
            new UmaChannel("face.skullDepth", "Face.SkullD", 0.809f, 1.45f, s => s.Face.SkullD),
            new UmaChannel("face.cheekboneWidth", "Face.CheekW", 0.4647f, 1.577f, s => s.Face.CheekW),
            new UmaChannel("face.cheekFat", "Face.Cheek", 0f, 0.45f, s => s.Face.Cheek),
            new UmaChannel("face.length", "Face.FaceLen", 0.3419f, 1.623f, s => s.Face.FaceLen),
            new UmaChannel("face.jawWidth", "Face.JawW", 0.02898f, 2.054f, s => s.Face.JawW),
            new UmaChannel("face.jawAngle", "Face.JawAngle", 0f, 1f, s => s.Face.JawAngle),
            new UmaChannel("face.chinWidth", "Face.ChinW", -0.3668f, 2.491f, s => s.Face.ChinW),
            new UmaChannel("face.chinJut", "Face.ChinJut", -0.3348f, 0.3247f, s => s.Face.ChinJut),
            new UmaChannel("face.chinHeight", "Face.ChinH", 0.2023f, 1.851f, s => s.Face.ChinH),
            new UmaChannel("face.jowl", "Face.Jowl", 0f, 1f, s => s.Face.Jowl),
            new UmaChannel("mouth.width", "Face.LipW", 0.5144f, 1.481f, s => s.Face.LipW),
            new UmaChannel("mouth.upperLip", "Face.LipUp", 0f, 2.398f, s => s.Face.LipUp),
            new UmaChannel("mouth.lowerLip", "Face.LipLow", 0f, 2.616f, s => s.Face.LipLow),
            new UmaChannel("mouth.height", "Face.MouthY", -0.1439f, 0.1447f, s => s.Face.MouthY),
            new UmaChannel("mouth.corners", "Face.Curve", -0.1981f, 0.168f, s => s.Face.Curve),
            new UmaChannel("nose.length", "Face.NoseLen", 0.01289f, 1.867f, s => s.Face.NoseLen),
            new UmaChannel("nose.width", "Face.NoseW", 0.0325f, 2.17f, s => s.Face.NoseW),
            new UmaChannel("nose.bridge", "Face.Bridge", -1.157f, 0.8518f, s => s.Face.Bridge),
            new UmaChannel("nose.tip", "Face.Tip", -0.08f, 0.1f, s => s.Face.Tip),
            new UmaChannel("eye.size", "Face.EyeSize", 0.4654f, 1.542f, s => s.Face.EyeSize),
            new UmaChannel("eye.spread", "Face.EyeSpread", 0.721f, 1.295f, s => s.Face.EyeSpread),
            new UmaChannel("eye.tilt", "Face.EyeTilt", -0.07f, 0.09f, s => s.Face.EyeTilt),
            new UmaChannel("eye.open", "Face.EyeOpen", 0.55f, 1.4f, s => s.Face.EyeOpen),
            new UmaChannel("brow.thickness", "Face.BrowThick", 0f, 3.266f, s => s.Face.BrowThick),
            new UmaChannel("brow.arch", "Face.BrowArch", -0.2036f, 0.2373f, s => s.Face.BrowArch),
            new UmaChannel("brow.slant", "Face.BrowSlant", -0.2308f, 0.264f, s => s.Face.BrowSlant),
            new UmaChannel("brow.length", "Face.BrowLen", 0.5208f, 1.473f, s => s.Face.BrowLen),
            new UmaChannel("brow.gap", "Face.BrowGap", -0.1866f, 0.196f, s => s.Face.BrowGap),
            new UmaChannel("ear.scale", "Ear", 0.75f, 1.512f, s => s.Ear),
            // REQ: npc-uma-looks.md 第 16 項 — blood-line ear traits grow with the share, so they are weights, not slots.
            new UmaChannel("ear.elfShare", "Spec.Heritage", 0f, 1f, s => s.Spec.Heritage.ShareOf(NpcRace.Elf, s.Spec.Race)),
            new UmaChannel("ear.goblinShare", "Spec.Heritage", 0f, 1f, s => s.Spec.Heritage.ShareOf(NpcRace.Goblin, s.Spec.Race)),
            new UmaChannel("ear.wolfShare", "Spec.Heritage", 0f, 1f, s => s.Spec.Heritage.ShareOf(NpcRace.Werewolf, s.Spec.Race)),
            new UmaChannel("ear.finShare", "Spec.Heritage", 0f, 1f, s => s.Spec.Heritage.ShareOf(NpcRace.Merfolk, s.Spec.Race)),

            new UmaChannel("beard.length", "Look.BeardLength", 0f, 2.4f, s => s.Look.Beard ? s.Look.BeardLength : 0f),
            new UmaChannel("cloth.fall", "Look.Fall", 0.3f, 0.93f, s => s.Look.Fall),
            new UmaChannel("cloth.textile", "Spec.Textile01", 0f, 1f, s => s.Spec.Textile01),
        };

        /// <summary>Every DNA channel the UMA race must provide, in recipe order.</summary>
        /// <remarks>REQ: docs/design/npc-uma-looks.md#多樣性對照. Pre: none. Post: constant, names unique. Side effects: none.</remarks>
        internal static IReadOnlyList<UmaChannel> UmaChannels => Channels;

        /// <summary>Whether residents of <paramref name="race"/> grow head hair (so the race carries hair slots).</summary>
        /// <remarks>Pre: none. Post: false for furred, feathered, scaled and bone races. Side effects: none.</remarks>
        internal static bool GrowsHair(NpcRace race) => !TraitsFor(race).Furred;

        /// <summary>Whether male residents of <paramref name="race"/> can wear a beard (so its male base carries beard slots).</summary>
        /// <remarks>
        /// REQ: docs/design/npc-world-races.md — androids grow hair but no beard. Pre: none. Post: implies GrowsHair.
        /// Side effects: none.
        /// </remarks>
        internal static bool GrowsBeard(NpcRace race) => GrowsHair(race) && !Construct(race);

        private static readonly string[] HairSlots =
        {
            "hair_cropped", "hair_long", "hair_bun", "hair_tail", null, "hair_braids", "hair_crest", "hair_topknot", "hair_volume",
        };

        private static readonly string[] BeardSlots =
        {
            "beard_full", "beard_trimmed", "beard_goatee", "beard_forked", "beard_braided", "beard_moustache",
        };

        /// <summary>Replays Build's draws for <paramref name="spec"/> up to the head, without meshing.</summary>
        /// <remarks>
        /// Pre: none. Post: the same traits, look, rig, face and ear scale Build uses for this spec.
        /// Side effects: none.
        /// </remarks>
        internal static UmaSample UmaSampleOf(in NpcSpec spec) => UmaSampleOf(spec, TraitsOf(spec), null);

        /// <summary>As <see cref="UmaSampleOf(in NpcSpec)"/> but with given traits and, optionally, a given look.</summary>
        /// <remarks>
        /// Pre: none. Post: the rig and face are re-derived from what was given, through Build's own random streams.
        /// Side effects: none.
        /// </remarks>
        internal static UmaSample UmaSampleOf(in NpcSpec spec, in Traits traits, Look? look)
        {
            // Same streams and order as Build: look and rig on the main stream, face and ear on the head stream.
            var rng = new Pcg32(Salt ^ spec.Seed, ((ulong)spec.Race << 16) | ((ulong)spec.Role << 8) | (ulong)spec.Sex);
            Look drawn = Look.Draw(spec, traits, ref rng);
            Look used = look ?? drawn;
            Rig rig = Rig.Pose(spec, traits, used, ref rng);
            var hv = HeadStream(spec, used, out Face face, out float ear, out _);
            var beast = new BeastDraws();
            switch (spec.Race)
            {
                case NpcRace.Werewolf:
                    Wolf wolf = WolfDraws(ref hv);
                    beast.Snout = wolf.Snout;
                    beast.Ruff = wolf.Ruff;
                    beast.MuzzleShade = wolf.MuzzleShade;
                    break;
                case NpcRace.Lizardfolk:
                case NpcRace.Dragonkin:
                    beast.Snout = ReptileSnout(spec.Race == NpcRace.Dragonkin, ref hv);
                    break;
                case NpcRace.Simian:
                    beast.Snout = WorldSnout(spec.Race, ref hv);
                    beast.Face = SimianFace(ref hv);
                    break;
                case NpcRace.Oxhead:
                case NpcRace.Horseface:
                    beast.Snout = WorldSnout(spec.Race, ref hv);
                    break;
            }

            return new UmaSample { Spec = spec, Traits = traits, Look = used, Rig = rig, Face = face, Ear = ear, Beast = beast };
        }

        /// <summary>The UMA recipe of <paramref name="spec"/>.</summary>
        /// <remarks>
        /// REQ: ADR-0015 decision 1. Pre: none. Post: same spec, same recipe. Side effects: allocates.
        /// </remarks>
        internal static NpcUmaRecipe UmaRecipeOf(in NpcSpec spec) => UmaRecipeOf(UmaSampleOf(spec));

        /// <summary>The UMA recipe of an already drawn sample.</summary>
        /// <remarks>Pre: sample from <see cref="UmaSampleOf(in NpcSpec)"/> or a field-wise edit of one. Post: deterministic. Side effects: allocates.</remarks>
        internal static NpcUmaRecipe UmaRecipeOf(in UmaSample s)
        {
            var dna = new float[Channels.Length];
            for (int i = 0; i < Channels.Length; i++)
            {
                dna[i] = Channels[i].Read(s);
            }

            Look l = s.Look;
            NpcRace race = s.Spec.Race;
            // Fur, feathers, scales and bone grow no head hair (Traits.Furred), as in the procedural head; nor do bald zombies.
            string hair = s.Traits.Furred || ZombieBald(s.Spec) ? null : HairSlots[l.HairStyle];
            string beard = l.Beard ? BeardSlots[l.BeardStyle] : null;
            (string upper, string lower, string[] cutExtras) = CutSlotsOf(s.Spec, l);
            string[] extras = cutExtras.Concat(AppendageSlotsOf(race)).ToArray();
            string headwear = l.Hat ? "hat_" + l.HeadEra : null;
            string piece = l.Piece ? "piece_" + l.PieceRegion : null;
            string trim = TrimSlotOf(l.UpperEra);
            var colours = new[] { l.Skin, l.Hair, l.Cloth, l.Cloth2, l.Accent, l.Leather, l.Metal, l.Glow, l.Bone, HemBraidOf(s.Spec, l) };
            NpcUmaBase frame = race == NpcRace.Skeleton ? NpcUmaBase.Skeleton : race == NpcRace.Automaton ? NpcUmaBase.Automaton : NpcUmaBase.Humanoid;
            return new NpcUmaRecipe(frame, s.Spec.Sex,
                HeadSlotOf(race), dna, hair, beard, upper, lower, headwear, piece, trim, extras, GarmentFitOf(s.Spec, l), l.Cane, l.Bandaged,
                colours, EyesOf(s.Spec, l),
                FaceMarksOf(s.Spec, l), Hatted(s.Spec, l), BeastHeadOf(s));
        }

        /// <summary>The race's wings, tail and cape as wardrobe slots, each hanging from its own swing chains: what
        /// NpcMeshes.Tail, Wings and the vampire's Cape draw (forge npc_appendage.py builds them on that race's bases).</summary>
        /// <remarks>
        /// REQ: npc-uma-looks.md#翼尾披風 (row 15). Pre: none. Post: never null; "wings_&lt;Race&gt;", then "tail_&lt;Race&gt;",
        /// then "cape_Vampire", each only for a race that grows or wears it. Side effects: allocates.
        /// </remarks>
        internal static string[] AppendageSlotsOf(NpcRace race)
        {
            var slots = new List<string>(2);
            if (WingedRaces.Contains(race))
            {
                slots.Add("wings_" + race);
            }

            if (TailedRaces.Contains(race))
            {
                slots.Add("tail_" + race);
            }

            if (race == NpcRace.Vampire)
            {
                slots.Add("cape_Vampire");
            }

            return slots.ToArray();
        }

        // NpcMeshes.Wings and Tail (with WorldTail): every race they draw for. The merfolk's limb fins are not a tail and stay
        // procedural parts.
        internal static readonly NpcRace[] WingedRaces = { NpcRace.Angel, NpcRace.Avian, NpcRace.Tengu, NpcRace.Demon, NpcRace.Dragonkin };

        internal static readonly NpcRace[] TailedRaces =
        {
            NpcRace.Lizardfolk, NpcRace.Dragonkin, NpcRace.Werewolf, NpcRace.Demon, NpcRace.Avian, NpcRace.Simian, NpcRace.Oxhead,
            NpcRace.Horseface, NpcRace.Shrimpfolk,
        };

        /// <summary>The era trim slot of a worn era: what NpcMeshes.Dress adds over the cut in that era.</summary>
        /// <remarks>
        /// REQ: npc-uma-looks.md#服裝 (row 17, 時代附加 slot). Pre: none. Post: "trim_&lt;era&gt;" for primal, industrial,
        /// steampunk, future and wasteland; null for agrarian and mercantile, whose dress adds nothing over the cut.
        /// Side effects: none.
        /// </remarks>
        internal static string TrimSlotOf(ArchEra era) => era switch
        {
            ArchEra.Primal or ArchEra.Industrial or ArchEra.Steampunk or ArchEra.Future or ArchEra.Wasteland => "trim_" + era,
            _ => null,
        };

        private static readonly string[] SleeveNames = { "Bare", "Short", "Long" };

        /// <summary>Every cut slot the forge builds on each base (npc/outfit_slots.json "cuts" and npc_cut.py's small slots):
        /// what CutSlotsOf may name.</summary>
        /// <remarks>Pre: none. Post: constant, names unique. Side effects: none. REQ: npc-uma-looks.md#服裝.</remarks>
        internal static readonly IReadOnlyList<string> CutSlotNames = new[]
        {
            "top_Tunic_Bare", "top_Tunic_Short", "top_Tunic_Long", "top_Robe_Long", "top_Dress_Bare", "top_Dress_Short", "top_Dress_Long",
            "top_Coat_Bare", "top_Coat_Long", "top_Mantle_Bare", "top_Mantle_Short", "top_Mantle_Long", "top_Vest_Bare", "top_Vest_Short",
            "top_Vest_Long", "top_Wrap_Bare", "top_Wrap_Short",
            "skirt_Robe", "skirt_Dress", "skirt_Wrap", "legs_Tight", "legs_Loose",
            "boots_Agrarian", "boots_Mercantile", "boots_Industrial", "boots_Steampunk", "boots_Future", "boots_Wasteland",
            "puff_Mercantile", "cuff_Twilight", "sleeve_Wasteland",
        };

        /// <summary>The cut slots a resident wears: the top by cut and sleeve, the skirt or trousers, and the small slots
        /// that carry what NpcMeshes.Dress adds by era or region (boots, puffed shoulders, wide cuffs, the wasteland
        /// right sleeve).</summary>
        /// <remarks>
        /// REQ: npc-uma-looks.md#服裝 (Q-A26 = A); forge npc/outfit_slots.json "cuts" lists the built slots. Pre: look drawn
        /// for spec. Post: upper never null; lower null only for bare legs; extras never null, each name once, in the
        /// order boots, puff, cuff, sleeve. Side effects: allocates.
        /// </remarks>
        internal static (string upper, string lower, string[] extras) CutSlotsOf(in NpcSpec spec, in Look l)
        {
            int sleeve = UpperCutOf(spec, l).sleeve;
            string upper = "top_" + l.Cut + "_" + SleeveNames[sleeve];
            string lower = l.Skirt ? "skirt_" + l.Cut
                : l.LowerEra == ArchEra.Primal ? null
                : TrouserEaseOf(l.LowerEra) < 1.2f ? "legs_Tight" : "legs_Loose";
            var extras = new List<string>(3);
            if (BootOf(l.LowerEra) > 0f)
            {
                // Ancient feet wear the industrial pair: Dress gives every era it does not name the same 0.15 boot.
                extras.Add("boots_" + (l.LowerEra == ArchEra.Ancient ? ArchEra.Industrial : l.LowerEra));
            }

            if (l.UpperEra == ArchEra.Mercantile && sleeve >= 1)
            {
                extras.Add("puff_Mercantile");
            }

            // Dress widens the cuff of a long sleeve under a twilight piece; on one long right sleeve only (wasteland
            // over a short top) the recipe leaves it off rather than build a one-armed cuff slot.
            if (l.Piece && l.PieceRegion == ArchRegion.Twilight && sleeve == 2)
            {
                extras.Add("cuff_Twilight");
            }

            if (l.UpperEra == ArchEra.Wasteland && sleeve < 2)
            {
                extras.Add("sleeve_Wasteland");
            }

            return (upper, lower, extras.ToArray());
        }

        // Low and high ends of the cut slots' shape keys: forge npc/outfit_slots.json "cuts" (change both). The robe's top
        // stops at 0.12 over its skirt there (Dress hangs it to 0.9), so its hem has no key; nor has the wrap's.
        private static (float lo, float hi) HemRange(Cut cut) => cut switch
        {
            Cut.Dress => (0.04f, 0.2f),
            Cut.Coat => (0.72f, 0.92f),
            Cut.Vest => (0.04f, 0.12f),
            Cut.Robe or Cut.Wrap => (0f, 0f),
            _ => (0.04f, 0.92f),
        };

        private static (float lo, float hi) EaseRange(Cut cut) => cut == Cut.Coat ? (1.17f, 1.2f) : (1.07f, 1.2f);

        private static (float lo, float hi) FallRange(Cut cut) => cut switch
        {
            Cut.Dress => (0.5f, 0.92f),
            Cut.Wrap => (0.3f, 0.45f),
            _ => (0f, 0f),
        };

        private static (float lo, float hi) FlareRange(Cut cut) => cut == Cut.Dress || cut == Cut.Robe ? (1.2f, 2f) : (0f, 0f);

        private static float KeyWeight(float v, (float lo, float hi) r) => r.hi > r.lo ? math.saturate((v - r.lo) / (r.hi - r.lo)) : 0f;

        /// <summary>The cut slots' shape key weights of a resident.</summary>
        /// <remarks>
        /// REQ: npc-uma-looks.md#服裝 — hem and ease (top), length and flare (skirt) and the braid band's width are keys,
        /// not slots (Q-A26 = A).
        /// Pre: look drawn for spec. Post: every weight in [0, 1]; Fall and Flare 0 without a skirt; Border is Textile01
        /// (the band is lerp(0.07, 0.32, Textile01) of the hem's drop at both key ends, forge npc/outfit_slots.json
        /// "border"), 0 only on a robe without its skirt, the one outfit with no braid band. Side effects: none.
        /// </remarks>
        internal static NpcGarmentFit GarmentFitOf(in NpcSpec spec, in Look l)
        {
            (float hem, _, float fit) = UpperCutOf(spec, l);
            float fall = l.Skirt ? KeyWeight(l.Fall, FallRange(l.Cut)) : 0f;
            float flare = l.Skirt ? KeyWeight(SkirtFlareOf(l), FlareRange(l.Cut)) : 0f;
            // The robe's top band is plain cloth; its skirt carries the braid (npc_cut.py).
            float border = l.Cut != Cut.Robe || l.Skirt ? math.saturate(spec.Textile01) : 0f;
            return new NpcGarmentFit(KeyWeight(hem, HemRange(l.Cut)), KeyWeight(fit, EaseRange(l.Cut)), fall, flare, border);
        }

        // Snout lengths (head radii) at the head slot's "npc_snout" weight 0 and 1, and the werewolf ruff size at "npc_ruff"
        // 0 and 1: forge npc/beast_heads.json min/max, which spans the draws of WolfDraws and ReptileSnout.
        private static (float lo, float hi) SnoutRange(NpcRace race) => race switch
        {
            NpcRace.Werewolf => (0.76f, 1.0925f),
            NpcRace.Lizardfolk => (0.75f, 1.05f),
            NpcRace.Dragonkin => (0.95f, 1.25f),
            NpcRace.Simian => (SimianSnoutMin, SimianSnoutMax),
            NpcRace.Oxhead => (OxSnoutMin, OxSnoutMax),
            NpcRace.Horseface => (HorseSnoutMin, HorseSnoutMax),
            _ => (0f, 0f),
        };

        private const float RuffSmallest = 0.85f, RuffLargest = 1.25f;

        /// <summary>The beast head slot settings of a drawn sample.</summary>
        /// <remarks>
        /// REQ: docs/design/npc-uma-looks.md#獸頭 — the procedural head's own snout, ruff and muzzle draws, as key weights
        /// and tones. Pre: sample from UmaSampleOf. Post: default for a race without a head slot; weights in [0, 1].
        /// Side effects: none.
        /// </remarks>
        internal static NpcBeastHead BeastHeadOf(in UmaSample s)
        {
            if (HeadSlotOf(s.Spec.Race) == null)
                return default;
            (float lo, float hi) = SnoutRange(s.Spec.Race);
            float snout = hi > lo ? math.saturate((s.Beast.Snout - lo) / (hi - lo)) : 0f;
            float ruff = s.Spec.Race == NpcRace.Werewolf ? math.saturate((s.Beast.Ruff - RuffSmallest) / (RuffLargest - RuffSmallest)) : 0f;
            Color skin = s.Look.Skin;
            Color muzzle = s.Spec.Race == NpcRace.Werewolf ? Shade(skin, s.Beast.MuzzleShade)
                : s.Spec.Race == NpcRace.Simian ? s.Beast.Face
                : s.Spec.Race == NpcRace.Oxhead ? Shade(skin, BeastPale) : skin;
            return new NpcBeastHead(snout, ruff, muzzle, Shade(skin, BeastPale));
        }

        // Odds of each mark among those a marked face shows, in NpcFaceMarks order (blush, freckles, bags, circles, crow's
        // feet, moles, acne); FaceMarksOf leans them by age, sex and skin.
        private static readonly float[] MarkOdds = { 1f, 1f, 0.6f, 0.8f, 0.6f, 1.2f, 0.6f };

        /// <summary>The skin marks of <paramref name="spec"/>.</summary>
        /// <remarks>
        /// REQ: docs/design/npc-uma-looks.md#臉部痕跡 — about half of all faces carry one to three marks beyond their
        /// shape. Own stream, so adding marks reshuffled no earlier draw.
        /// Pre: look drawn for spec. Post: deterministic; no marks on a skeleton, or on one face in two; a beast head
        /// (HeadSlotOf) otherwise one or two beast kinds (see NpcFaceMarks), each at strength 0.45–1; any other face one to
        /// three kinds, leaned by age (bags and crow's feet past middle age, acne in youth), sex (blush) and skin (freckles
        /// on light skin), each at strength 0.45–1, 1–3 moles, 3–8 acne spots.
        /// Side effects: none.
        /// </remarks>
        internal static NpcFaceMarks FaceMarksOf(in NpcSpec spec, in Look look)
        {
            var rng = new Pcg32(Salt ^ spec.Seed, 0x4D41524Bul);
            // A machine's skin, synthetic or plated, carries no organic marks (npc-world-races.md#uma-承載).
            if (spec.Race == NpcRace.Skeleton || Construct(spec.Race) || rng.NextUInt(2) == 0)
            {
                return default;
            }

            if (HeadSlotOf(spec.Race) != null)
            {
                return BeastMarksOf(ref rng);
            }

            float age = spec.Age01, old = math.smoothstep(0.4f, 0.8f, age), young = 1f - math.smoothstep(0.2f, 0.45f, age);
            float light = math.saturate((look.Skin.r * 0.3f + look.Skin.g * 0.59f + look.Skin.b * 0.11f - 0.35f) / 0.45f);
            var odds = (float[])MarkOdds.Clone();
            odds[0] *= spec.Sex == NpcSex.Female ? 1.4f : 0.7f;
            odds[1] *= 0.25f + light;
            odds[2] *= 0.15f + 1.6f * old;
            odds[4] *= 0.1f + 1.8f * old;
            odds[6] *= 0.1f + 2f * young;
            if (look.Child)
            {
                odds[2] = odds[4] = 0f;
            }

            var strength = new float[odds.Length];
            int kinds = 1 + (int)rng.NextUInt(3);
            for (int k = 0; k < kinds; k++)
            {
                int pick = Weighted(odds, ref rng);
                strength[pick] = math.lerp(0.45f, 1f, rng.NextFloat());
                odds[pick] = 0f;
                if (odds.Sum() <= 0f)
                {
                    break;
                }
            }

            uint moles = strength[5] > 0f ? Sites(NpcFaceMarks.MoleSites, 1 + (int)rng.NextUInt(3), ref rng) : 0u;
            uint acne = strength[6] > 0f ? Sites(NpcFaceMarks.AcneSites, 3 + (int)rng.NextUInt(6), ref rng) : 0u;
            return new NpcFaceMarks(strength[0], strength[1], strength[2], strength[3], strength[4], moles, acne);
        }

        // Odds of each beast mark kind: spots or stripes, dark eye patches, an old scar.
        private static readonly float[] BeastMarkOdds = { 1f, 0.8f, 0.7f };

        // REQ: npc-uma-looks.md#臉部痕跡 — fur, feathers and scales show none of the human kinds; a marked beast face
        // carries one or two of spots or stripes, dark eye patches and an old scar (one of the two baked placements).
        private static NpcFaceMarks BeastMarksOf(ref Pcg32 rng)
        {
            var odds = (float[])BeastMarkOdds.Clone();
            var strength = new float[odds.Length];
            int kinds = 1 + (int)rng.NextUInt(2);
            for (int k = 0; k < kinds; k++)
            {
                int pick = Weighted(odds, ref rng);
                strength[pick] = math.lerp(0.45f, 1f, rng.NextFloat());
                odds[pick] = 0f;
            }

            bool leftScar = rng.NextUInt(2) == 0;
            float scarA = leftScar ? strength[2] : 0f, scarB = leftScar ? 0f : strength[2];
            return new NpcFaceMarks(0f, strength[0], scarB, strength[1], scarA, 0u, 0u);
        }

        // `count` distinct bits among the low `sites`.
        private static uint Sites(int sites, int count, ref Pcg32 rng)
        {
            uint bits = 0u;
            for (int placed = 0; placed < count;)
            {
                uint bit = 1u << (int)rng.NextUInt((uint)sites);
                if ((bits & bit) != 0u)
                {
                    continue;
                }

                bits |= bit;
                placed++;
            }

            return bits;
        }

        // REQ: npc-uma-looks.md#眼睛 — each race leans to its own pupil types; who gets which is drawn per resident.
        // Weights per type in NpcEyeType order (Round, Slit, Glow, Bead, Ring).
        private static int[] EyeTypeOdds(NpcRace race) => race switch
        {
            NpcRace.Elf => new[] { 85, 0, 0, 0, 15 },
            NpcRace.Orc => new[] { 70, 30, 0, 0, 0 },
            NpcRace.Goblin => new[] { 30, 50, 20, 0, 0 },
            NpcRace.Vampire => new[] { 30, 40, 30, 0, 0 },
            NpcRace.Demon => new[] { 20, 45, 35, 0, 0 },
            NpcRace.Angel => new[] { 40, 0, 0, 0, 60 },
            NpcRace.Zombie => new[] { 40, 0, 60, 0, 0 },
            NpcRace.Skeleton => new[] { 0, 0, 100, 0, 0 },
            NpcRace.Werewolf => new[] { 60, 0, 40, 0, 0 },
            NpcRace.Lizardfolk => new[] { 0, 85, 15, 0, 0 },
            NpcRace.Dragonkin => new[] { 0, 85, 15, 0, 0 },
            NpcRace.Avian => new[] { 20, 0, 0, 80, 0 },
            NpcRace.Merfolk => new[] { 40, 0, 0, 60, 0 },
            NpcRace.Simian => new[] { 90, 0, 0, 10, 0 },
            NpcRace.Tengu => new[] { 30, 20, 0, 50, 0 },
            NpcRace.Oxhead => new[] { 30, 0, 0, 70, 0 },
            NpcRace.Horseface => new[] { 30, 0, 0, 70, 0 },
            NpcRace.Shrimpfolk => new[] { 0, 0, 15, 85, 0 },
            NpcRace.Crabfolk => new[] { 0, 0, 15, 85, 0 },
            NpcRace.Starborn => new[] { 0, 0, 0, 80, 20 },
            NpcRace.Mantid => new[] { 0, 0, 0, 85, 15 },
            NpcRace.Android => new[] { 50, 0, 0, 0, 50 },
            NpcRace.Automaton => new[] { 0, 0, 100, 0, 0 },
            _ => new[] { 100, 0, 0, 0, 0 },
        };

        // Race mean of the iris share of the painted disc: goblins and birds are all eye, orcs and the dead squint.
        private static float IrisMean(NpcRace race) => race switch
        {
            NpcRace.Elf => 0.9f,
            NpcRace.Dwarf => 0.84f,
            NpcRace.Orc => 0.78f,
            NpcRace.Goblin => 0.98f,
            NpcRace.Angel => 0.94f,
            NpcRace.Demon => 0.9f,
            NpcRace.Zombie => 0.74f,
            NpcRace.Skeleton => 0.8f,
            NpcRace.Lizardfolk => 0.95f,
            NpcRace.Dragonkin => 0.95f,
            NpcRace.Avian => 1f,
            NpcRace.Merfolk => 0.96f,
            NpcRace.Simian => 0.88f,
            NpcRace.Tengu => 0.96f,
            NpcRace.Oxhead => 0.98f,
            NpcRace.Horseface => 0.98f,
            NpcRace.Shrimpfolk => 1f,
            NpcRace.Crabfolk => 1f,
            NpcRace.Starborn => 1f,
            NpcRace.Mantid => 1f,
            NpcRace.Android => 0.9f,
            NpcRace.Automaton => 0.8f,
            _ => 0.86f,
        };

        // Races whose eyes the procedural head draws self-lit keep a glow on every pupil type.
        private static bool LitEyes(NpcRace race) => race == NpcRace.Goblin || race == NpcRace.Werewolf || race == NpcRace.Vampire ||
                                                    race == NpcRace.Demon || race == NpcRace.Lizardfolk || race == NpcRace.Dragonkin ||
                                                    race == NpcRace.Zombie || race == NpcRace.Skeleton || race == NpcRace.Mantid ||
                                                    race == NpcRace.Android || race == NpcRace.Automaton;

        private static readonly int[] ZombieEyes = { 0xD8E890, 0xC8C8B0, 0xA8B8C8 };
        // The procedural bird head draws one dark eye; birds' own irises run from black through amber to raptor yellow.
        private static readonly int[] AvianEyes = { 0x20181A, 0x3A2A1A, 0x8A5A1A, 0xE8B03A, 0xC04020 };
        private static readonly int[] EyeSclera = { 0xEEE2CF, 0x1A1418, 0xF0E0A0, 0xC8C8A8, 0xF4D8D8 };

        /// <summary>The eyes of <paramref name="spec"/>.</summary>
        /// <remarks>
        /// REQ: docs/design/npc-uma-looks.md#眼睛. Own stream, so adding eyes reshuffled no earlier draw.
        /// Pre: look drawn for spec. Post: deterministic; type from EyeTypeOdds(race); iris from the race palette (a blood
        /// line's palette with probability equal to its share), shifted ±0.03 hue and ±12 % value; odd eyes for one mixed
        /// resident in ten; sizes and glow within the NpcEyes ranges. Side effects: none.
        /// </remarks>
        internal static NpcEyes EyesOf(in NpcSpec spec, in Look look)
        {
            var rng = new Pcg32(Salt ^ spec.Seed, 0x455945ul);
            NpcRace race = spec.Race;
            int[] odds = EyeTypeOdds(race);
            int roll = (int)rng.NextUInt(100u), type = 0;
            while (roll >= odds[type])
            {
                roll -= odds[type];
                type++;
            }

            int[] palette = race == NpcRace.Zombie ? ZombieEyes : race == NpcRace.Skeleton ? BoneGlow : race == NpcRace.Avian ? AvianEyes : EyePalette(race);
            NpcHeritage h = spec.Heritage;
            for (int i = 0; i < h.BloodLines; i++)
            {
                int[] blood = EyePalette(h.BloodRace(i));
                if (blood != null && rng.NextFloat() < h.BloodShare(i))
                {
                    palette = blood;
                }
            }

            Color left = Jitter(Pick(palette, ref rng), ref rng);
            Color right = left;
            if (h.BloodLines > 0 && rng.NextUInt(10) == 0)
            {
                int[] odd = EyePalette(h.BloodRace((int)rng.NextUInt((uint)h.BloodLines)));
                right = odd != null ? Jitter(Pick(odd, ref rng), ref rng) : right;
            }

            int sclera = race switch
            {
                NpcRace.Demon => rng.NextUInt(2) == 0 ? 1 : 0,
                NpcRace.Goblin => 2,
                NpcRace.Zombie => 3,
                NpcRace.Vampire => 4,
                NpcRace.Starborn => 1,
                _ => 0,
            };
            float iris = math.clamp(IrisMean(race) * (1f + 0.05f * Gauss(ref rng)) + (look.Child ? 0.05f : 0f), 0.6f, 1f);
            float pupil = math.clamp(1f + 0.1f * Gauss(ref rng), 0.7f, 1.3f);
            float glow = (NpcEyeType)type == NpcEyeType.Glow ? math.lerp(0.6f, 1f, rng.NextFloat()) : LitEyes(race) ? 0.3f : 0f;
            return new NpcEyes((NpcEyeType)type, left, right, Hex(EyeSclera[sclera]), iris, pupil, glow);
        }

        private static Color Jitter(Color c, ref Pcg32 rng) =>
            Retint(c, 0.03f * (2f * rng.NextFloat() - 1f), 1f, 0.12f * (2f * rng.NextFloat() - 1f));

        /// <summary>Whether a UMA race carries <paramref name="race"/>; otherwise its procedural figure is its look for good.</summary>
        /// <remarks>
        /// REQ: docs/design/npc-uma-looks.md#種族覆蓋 (Q-A23) — UMA has no fitting resources for a plated machine or bare
        /// bones, and its crab carapace lies flat off the back where the procedural one hunches the whole torso.
        /// Pre: none. Post: false for Skeleton, Automaton and Crabfolk only. Side effects: none.
        /// </remarks>
        internal static bool UmaCarries(NpcRace race) =>
            race != NpcRace.Skeleton && race != NpcRace.Automaton && race != NpcRace.Crabfolk;

        // REQ: npc-uma-looks.md#種族覆蓋 — beasts whose whole face is reshaped get a head of their own.
        internal static string HeadSlotOf(NpcRace race) => race switch
        {
            NpcRace.Avian => "head_avian",
            NpcRace.Werewolf => "head_werewolf",
            NpcRace.Lizardfolk => "head_lizardfolk",
            NpcRace.Dragonkin => "head_dragonkin",
            NpcRace.Merfolk => "head_merfolk",
            NpcRace.Simian => "head_simian",
            NpcRace.Tengu => "head_tengu",
            NpcRace.Oxhead => "head_oxhead",
            NpcRace.Horseface => "head_horseface",
            NpcRace.Shrimpfolk => "head_shrimpfolk",
            NpcRace.Crabfolk => "head_crabfolk",
            NpcRace.Mantid => "head_mantid",
            _ => null,
        };
    }
}
