using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>The twelve field crops (planet-world.md#作物田).</summary>
    /// <remarks>Pre: none. Post: stable values (they enter the layout hash). Side effects: none.</remarks>
    public enum CropKind
    {
        /// <summary>稻 paddy rice.</summary>
        Rice = 0,
        /// <summary>麥 wheat.</summary>
        Wheat = 1,
        /// <summary>甘蔗 sugar cane.</summary>
        SugarCane = 2,
        /// <summary>玉米 maize.</summary>
        Maize = 3,
        /// <summary>煙草 tobacco.</summary>
        Tobacco = 4,
        /// <summary>茶 tea.</summary>
        Tea = 5,
        /// <summary>可可 cacao.</summary>
        Cacao = 6,
        /// <summary>咖啡 coffee.</summary>
        Coffee = 7,
        /// <summary>樟樹 camphor.</summary>
        Camphor = 8,
        /// <summary>葡萄 grape (trellised).</summary>
        Grape = 9,
        /// <summary>蘋果 apple.</summary>
        Apple = 10,
        /// <summary>橄欖 olive.</summary>
        Olive = 11,
    }

    /// <summary>How a crop behaves in play (Q-W68).</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum CropForm
    {
        /// <summary>草原型: low and dense; does not block, hides a slow intruder like tall grass.</summary>
        Grassland = 0,
        /// <summary>樹林型: trees in rows; each blocks like a tree and bears fruit.</summary>
        Orchard = 1,
    }

    /// <summary>One rectangular crop field (P3-21).</summary>
    /// <remarks>Pre: produced by SettlementPlanner. Post: immutable. Side effects: none.</remarks>
    public readonly struct RunCropField
    {
        internal RunCropField(int settlement, CropKind kind, float3 direction, float3 facing, float sizeM)
        {
            Settlement = settlement;
            Kind = kind;
            Direction = direction;
            Facing = facing;
            SizeM = sizeM;
        }

        /// <summary>Owning settlement index in RunLayout.Settlements, or −1 for a wild terrace or orchard.</summary>
        /// <remarks>Pre: none. Post: −1 or a valid index. Side effects: none.</remarks>
        public int Settlement { get; }

        /// <summary>The crop grown here.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public CropKind Kind { get; }

        /// <summary>Field centre (unit direction).</summary>
        /// <remarks>Pre: none. Post: unit length. Side effects: none.</remarks>
        public float3 Direction { get; }

        /// <summary>Unit tangent the rows run along.</summary>
        /// <remarks>Pre: none. Post: unit length; |dot(Facing, Direction)| &lt; 1e-3. Side effects: none.</remarks>
        public float3 Facing { get; }

        /// <summary>Side of the square field (m).</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float SizeM { get; }

        /// <summary>The crop's form.</summary>
        /// <remarks>Pre: none. Post: CropFields.FormOf(Kind). Side effects: none.</remarks>
        public CropForm Form => CropFields.FormOf(Kind);
    }

    /// <summary>Crop table and the plant grid of a field (planet-world.md#作物田; sizes 暫定, Q-W69).</summary>
    /// <remarks>Pure functions; same field → same plants on every client. Side effects: none. Pre: per method. Post: deterministic output for identical inputs.</remarks>
    public static class CropFields
    {
        /// <summary>Number of crop kinds.</summary>
        /// <remarks>Pre: none. Post: 12. Side effects: none.</remarks>
        public const int KindCount = 12;

        /// <summary>Side of a grassland field (m).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const float GrasslandSizeM = 20f;

        /// <summary>Side of an orchard (m).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const float OrchardSizeM = 16f;

        /// <summary>Spacing of the plant grid: one grassland patch or one orchard tree per cell (m).</summary>
        /// <remarks>Pre: none. Post: constant; divides both field sizes. Side effects: none.</remarks>
        public const float PlantSpacingM = 4f;

        /// <summary>The form of <paramref name="kind"/> (Q-W68).</summary>
        /// <remarks>
        /// REQ: planet-world.md#作物田 — 稻、麥、甘蔗、玉米、煙草、茶 grassland; 可可、咖啡、樟樹、葡萄、蘋果、橄欖 orchard.
        /// Pre: kind defined. Post: defined form. Side effects: none.
        /// </remarks>
        public static CropForm FormOf(CropKind kind)
        {
            Contract.Requires(kind >= CropKind.Rice && kind <= CropKind.Olive, "kind must be defined");
            return kind <= CropKind.Tea ? CropForm.Grassland : CropForm.Orchard;
        }

        /// <summary>Height of a grown plant of <paramref name="kind"/> (m): a grassland patch's stalks or an orchard tree.</summary>
        /// <remarks>Pre: kind defined. Post: &gt; 0. Side effects: none.</remarks>
        public static float HeightM(CropKind kind) => kind switch
        {
            CropKind.Rice => 0.9f,
            CropKind.Wheat => 1.0f,
            CropKind.SugarCane => 3.0f,
            CropKind.Maize => 2.4f,
            CropKind.Tobacco => 1.5f,
            CropKind.Tea => 1.0f,
            CropKind.Cacao => 5.0f,
            CropKind.Coffee => 3.0f,
            CropKind.Camphor => 8.0f,
            CropKind.Grape => 2.0f,
            CropKind.Apple => 5.0f,
            CropKind.Olive => 5.0f,
            _ => throw new System.ArgumentOutOfRangeException(nameof(kind), kind, "undefined CropKind"),
        };

        /// <summary>Side of a field of <paramref name="form"/> (m).</summary>
        /// <remarks>Pre: form defined. Post: GrasslandSizeM or OrchardSizeM. Side effects: none.</remarks>
        public static float SizeOf(CropForm form) => form == CropForm.Grassland ? GrasslandSizeM : OrchardSizeM;

        /// <summary>Plants per field side.</summary>
        /// <remarks>Pre: field from a layout. Post: SizeM / PlantSpacingM rounded. Side effects: none.</remarks>
        public static int PlantsPerSide(in RunCropField field) => (int)math.round(field.SizeM / PlantSpacingM);

        /// <summary>Appends the plant centres of <paramref name="field"/> (row-major along Facing) to <paramref name="into"/>.</summary>
        /// <remarks>
        /// Pre: into non-null; radius &gt; 0 and the planet the field was planned on.
        /// Post: PlantsPerSide² unit directions on a PlantSpacingM grid centred on the field, each inside it.
        /// Side effects: appends to into.
        /// </remarks>
        public static void Plants(in RunCropField field, float radius, List<float3> into)
        {
            Contract.Requires(into != null && radius > 0f, "into required, radius > 0");
            int n = PlantsPerSide(field);
            float3 across = math.normalize(math.cross(field.Direction, field.Facing));
            float start = -0.5f * (n - 1) * PlantSpacingM;
            for (int row = 0; row < n; row++)
            {
                for (int col = 0; col < n; col++)
                {
                    float3 tangentM = field.Facing * (start + row * PlantSpacingM) + across * (start + col * PlantSpacingM);
                    into.Add(math.normalize(field.Direction + tangentM / radius));
                }
            }
        }

        /// <summary>Whether <paramref name="direction"/> lies inside <paramref name="field"/> grown by <paramref name="marginM"/>.</summary>
        /// <remarks>Pre: direction unit; radius &gt; 0; marginM ≥ 0. Post: square footprint test in the field's tangent plane. Side effects: none.</remarks>
        public static bool Contains(in RunCropField field, float3 direction, float radius, float marginM)
        {
            float3 rel = (direction - field.Direction) * radius;
            float3 across = math.cross(field.Direction, field.Facing);
            float half = 0.5f * field.SizeM + marginM;
            return math.dot(direction, field.Direction) > 0f &&
                   math.abs(math.dot(rel, field.Facing)) <= half && math.abs(math.dot(rel, across)) <= half;
        }
    }
}
