using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Unity.Mathematics;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>How an object's technology relates to the style it is drawn in (時代錯置).</summary>
    /// <remarks>REQ: docs/design/everyday-objects.md#時代錯置. Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum Anachronism
    {
        /// <summary>Form and look come from the same era.</summary>
        None = 0,

        /// <summary>Excavated relic of the lost high civilisation: its stone-and-rune craft around a mechanism beyond Future.</summary>
        Relic = 1,

        /// <summary>Foreign goods: form and look both from an unrelated era.</summary>
        Import = 2,

        /// <summary>Local craft copying newer technology: newer mechanism, local look.</summary>
        Retrofit = 3,
    }

    /// <summary>The sampled look of one everyday object; part kits are assembled from this alone.</summary>
    /// <remarks>
    /// REQ: docs/design/everyday-objects.md#抽樣.
    /// Pre: built by <see cref="ObjectLooks.Sample"/>. Post: immutable; every scalar within its documented range. Side effects: none.
    /// </remarks>
    public sealed class ObjectLookSpec
    {
        internal ObjectLookSpec(ObjectFunction function, ArchEra formEra, Anachronism anachronism, GearStyle palette,
            GearStyle motif, GearStyle parts, int[] partVariants, float size, float proportion, float roundness,
            float ornament, float hueShift, float valueShift, float age, float damage, float glow, int missingSlot)
        {
            MissingSlot = missingSlot;
            Function = function;
            FormEra = formEra;
            Anachronism = anachronism;
            Palette = palette;
            Motif = motif;
            Parts = parts;
            PartVariants = Array.AsReadOnly(partVariants);
            Size = size;
            Proportion = proportion;
            Roundness = roundness;
            Ornament = ornament;
            HueShift = hueShift;
            ValueShift = valueShift;
            Age = age;
            Damage = damage;
            Glow = glow;
        }

        /// <summary>Function slot.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public ObjectFunction Function { get; }

        /// <summary>Era whose functional equivalent is built (the mechanism: drum, telegraph, holo-terminal…).</summary>
        /// <remarks>Pre: none. Post: equals Parts.Era when Anachronism is None or Import. Side effects: none.</remarks>
        public ArchEra FormEra { get; }

        /// <summary>Anachronism kind.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public Anachronism Anachronism { get; }

        /// <summary>Style the colours and materials come from.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public GearStyle Palette { get; }

        /// <summary>Style the surface motifs come from.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public GearStyle Motif { get; }

        /// <summary>Style the part shapes (craft language) come from.</summary>
        /// <remarks>Pre: none. Post: defined; Era == Ancient when Anachronism is Relic. Side effects: none.</remarks>
        public GearStyle Parts { get; }

        /// <summary>Base-shape index per part slot of the function's family.</summary>
        /// <remarks>
        /// Pre: none. Post: Count == ObjectCatalog.SlotCount(family); each in [0, ObjectLooks.VariantsPerSlot), centred on
        /// the slot's axis value (ObjectCatalog.SlotAxis) × (VariantsPerSlot − 1).
        /// Side effects: none.
        /// </remarks>
        public IReadOnlyList<int> PartVariants { get; }

        /// <summary>Overall size multiplier.</summary>
        /// <remarks>Pre: none. Post: in [0.75, 1.25]. Side effects: none.</remarks>
        public float Size { get; }

        /// <summary>Width-to-height multiplier.</summary>
        /// <remarks>Pre: none. Post: in [0.65, 1.35]. Side effects: none.</remarks>
        public float Proportion { get; }

        /// <summary>Edge and silhouette softness: 0 boxy … 1 rounded.</summary>
        /// <remarks>Pre: none. Post: in [0, 1]. Side effects: none.</remarks>
        public float Roundness { get; }

        /// <summary>Motif and ornament amount: 0 bare … 1 dense.</summary>
        /// <remarks>Pre: none. Post: in [0, 1]. Side effects: none.</remarks>
        public float Ornament { get; }

        /// <summary>Hue offset applied to the palette (turns).</summary>
        /// <remarks>Pre: none. Post: in [-0.105, 0.105]. Side effects: none.</remarks>
        public float HueShift { get; }

        /// <summary>Value (brightness) offset applied to the palette.</summary>
        /// <remarks>Pre: none. Post: in [-0.21, 0.21]. Side effects: none.</remarks>
        public float ValueShift { get; }

        /// <summary>Wear (新舊): 0 new … 1 faded, grimy, handles polished by use.</summary>
        /// <remarks>Pre: none. Post: in [0, 1]. Side effects: none.</remarks>
        public float Age { get; }

        /// <summary>Completeness loss (完整度): 0 intact … 1 chipped, cracked, broken off, patched, rusted.</summary>
        /// <remarks>Pre: none. Post: in [0, 1]. Side effects: none.</remarks>
        public float Damage { get; }

        /// <summary>Whether the kit's broken base shape replaces every slot (Q-A43: Damage ≥ ObjectLooks.DamagedThreshold).</summary>
        /// <remarks>Pre: none. Post: Damage &gt;= ObjectLooks.DamagedThreshold. Side effects: none.</remarks>
        public bool Damaged => Damage >= ObjectLooks.DamagedThreshold;

        /// <summary>The slot broken off and not drawn at all, or −1 (Q-A43).</summary>
        /// <remarks>
        /// Pre: none. Post: −1 unless Damaged; otherwise −1 or ObjectCatalog.EndSlot(family), more often the closer
        ///      Damage is to 1. Side effects: none.
        /// </remarks>
        public int MissingSlot { get; }

        /// <summary>Emissive strength of lamps, open fires and 3C screens.</summary>
        /// <remarks>
        /// Pre: none. Post: in [0, 1]; 0 outside the Light and Device groups and the hearths (forge, kiln, still, stove),
        /// whatever the form era. Side effects: none. Contract change (Q-A28): Science, Machine and Vehicle no longer glow.
        /// </remarks>
        public float Glow { get; }
    }

    /// <summary>
    /// Samples everyday-object looks from the same style axes as buildings, residents and gear, plus a function slot
    /// that each era fills with its own equivalent and an occasional anachronism.
    /// </summary>
    /// <remarks>
    /// REQ: docs/design/everyday-objects.md. Presentation only: never hashed into RunLayout.
    /// Pre: none. Post: pure. Side effects: none.
    /// </remarks>
    public static class ObjectLooks
    {
        /// <summary>Bumped whenever the same inputs would sample a different look (invalidates the snapshot).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int GeneratorVersion = 4;

        /// <summary>Damage at and above which an object is drawn from its kit's broken base shapes (Q-A43).</summary>
        /// <remarks>Pre: none. Post: constant in (0, 1). Side effects: none.</remarks>
        public const float DamagedThreshold = 0.5f;

        /// <summary>Base shapes per part slot in every kit.</summary>
        /// <remarks>Pre: none. Post: constant &gt; 0. Side effects: none.</remarks>
        public const int VariantsPerSlot = 6;

        private const ulong Stream = 0x6576_6572_7964_6179ul; // "everyday"

        // REQ: everyday-objects.md#時代錯置 — 暫定 shares.
        private const float AnachronismShare = 0.10f;
        private const float RelicShare = 0.40f;
        private const float ImportShare = 0.30f;
        private const float RelicAgeAdd = 0.35f;
        private const float RelicDamageAdd = 0.25f;
        private const float ImportAgeAdd = 0.10f;

        // REQ: everyday-objects.md#抽樣 — σ per facet.
        private const float MixSigma = 0.18f;
        private const float SizeSigma = 0.07f;
        private const float ProportionSigma = 0.10f;
        private const float ShapeSigma = 0.15f;
        private const float HueSigma = 0.03f;
        private const float ValueSigma = 0.06f;
        private const float AgeSigma = 0.15f;
        private const float DamageSigma = 0.12f;
        private const float VariantSigma = 1f; // in variant indices: about two neighbours either side

        private static readonly ArchEra[] Inhabited =
        {
            ArchEra.Primal, ArchEra.Agrarian, ArchEra.Mercantile, ArchEra.Industrial, ArchEra.Steampunk,
            ArchEra.Future, ArchEra.Wasteland,
        };

        /// <summary>Technology rank of an era's functional equivalents (higher = more advanced mechanism).</summary>
        /// <remarks>
        /// REQ: everyday-objects.md#時代錯置. Wasteland salvages Steampunk-level tech; Ancient is the lost civilisation
        /// above Future. Pre: era defined. Post: in [0, 6]. Side effects: none.
        /// </remarks>
        public static int TechRank(ArchEra era)
        {
            Contract.Requires(Enum.IsDefined(typeof(ArchEra), era), "era must be defined");
            return era switch
            {
                ArchEra.Primal => 0,
                ArchEra.Agrarian => 1,
                ArchEra.Mercantile => 2,
                ArchEra.Industrial => 3,
                ArchEra.Steampunk => 4,
                ArchEra.Wasteland => 4,
                ArchEra.Future => 5,
                _ => 6,
            };
        }

        /// <summary>Samples the look of one object.</summary>
        /// <remarks>
        /// REQ: everyday-objects.md#五軸.
        /// Pre: function, region and era defined; mix built by its constructor, <see cref="ArchMix.Pure"/> or
        /// <see cref="ArchitectureMeshes.MixFor"/>.
        /// Post: same arguments → equal spec on every client (Pcg32 only); Anachronism None → FormEra == Parts.Era;
        /// Retrofit → TechRank(FormEra) &gt; TechRank(Parts.Era); Relic → Parts.Era == FormEra == Ancient;
        /// an Ancient source never rolls an anachronism (its native form already is the relic).
        /// Side effects: allocates the spec.
        /// </remarks>
        public static ObjectLookSpec Sample(ObjectFunction function, ArchRegion region, ArchEra era, in ArchMix mix, ulong seed)
        {
            Contract.Requires(Enum.IsDefined(typeof(ArchRegion), region), "region must be defined");
            ObjectEntry entry = ObjectCatalog.Get(function);
            var rng = new Pcg32(seed, Stream ^ (ulong)function);
            var primary = new GearStyle(region, era);

            float share = mix.Weight > 0f ? math.saturate(mix.Weight + MixSigma * Gauss(ref rng)) : 0f;
            GearStyle palette = Borrow(primary, mix, share, ref rng);
            GearStyle motif = Borrow(primary, mix, share, ref rng);
            GearStyle parts = Borrow(primary, mix, share, ref rng);
            ArchEra formEra = parts.Era;

            // Drawn unconditionally so the stream position after this block never depends on the outcome.
            float anachronismRoll = rng.NextFloat();
            float kindRoll = rng.NextFloat();
            int eraPick = rng.NextInt(0, 64);
            var kind = Anachronism.None;
            if (era != ArchEra.Ancient && anachronismRoll < AnachronismShare)
            {
                kind = kindRoll < RelicShare ? Anachronism.Relic
                    : kindRoll < RelicShare + ImportShare ? Anachronism.Import
                    : Anachronism.Retrofit;
                if (kind == Anachronism.Retrofit && !TryNewer(parts.Era, eraPick, out formEra)) kind = Anachronism.Import;

                switch (kind)
                {
                    case Anachronism.Relic:
                        // REQ: everyday-objects.md#時代錯置 — the lost civilisation's high tech in its own stone-and-rune craft.
                        parts = new GearStyle(parts.Region, ArchEra.Ancient);
                        motif = new GearStyle(motif.Region, ArchEra.Ancient);
                        formEra = ArchEra.Ancient;
                        break;
                    case Anachronism.Import:
                        ArchEra foreign = Other(era, eraPick);
                        parts = new GearStyle(parts.Region, foreign);
                        palette = new GearStyle(palette.Region, foreign);
                        formEra = foreign;
                        break;
                }
            }

            // Irwin–Hall is bounded at ±3.47σ, so these never need clamping; the documented ranges follow from it.
            float size = 1f + SizeSigma * Gauss(ref rng);
            float proportion = 1f + ProportionSigma * Gauss(ref rng);
            float roundness = math.saturate(RoundnessBase(parts.Era) + ShapeSigma * Gauss(ref rng));
            float ornament = math.saturate(OrnamentBase(entry.Group) + ShapeSigma * Gauss(ref rng));
            float hue = HueSigma * Gauss(ref rng);
            float value = ValueSigma * Gauss(ref rng);
            float ageGauss = Gauss(ref rng);
            float damageGauss = Gauss(ref rng);

            // REQ: everyday-objects.md#抽樣 (Q-A44) — the forge orders each slot's variants by its axis, so the pick
            // leans toward the matching band and neighbouring shapes still turn up.
            var variants = new int[ObjectCatalog.SlotCount(entry.Family)];
            for (int i = 0; i < variants.Length; i++)
            {
                float axis = ObjectCatalog.SlotAxis(entry.Family, i) == ObjectSlotAxis.Roundness ? roundness : ornament;
                float centre = axis * (VariantsPerSlot - 1) + VariantSigma * Gauss(ref rng);
                variants[i] = math.clamp((int)math.floor(centre + 0.5f), 0, VariantsPerSlot - 1);
            }

            float dropRoll = rng.NextFloat();

            float ageMean = mix.AgeMean + (kind == Anachronism.Relic ? RelicAgeAdd : kind == Anachronism.Import ? ImportAgeAdd : 0f);
            float damageMean = mix.DamageMean + (kind == Anachronism.Relic ? RelicDamageAdd : 0f);
            float age = ageMean > 0f ? math.saturate(ageMean + AgeSigma * ageGauss) : 0f;
            float damage = damageMean > 0f ? math.saturate(damageMean + DamageSigma * damageGauss) : 0f;
            float glow = GlowFor(function, entry.Group, damage);

            // REQ: everyday-objects.md#抽樣 (Q-A43) — past the broken threshold the end slot is lost more often the closer
            // Damage gets to 1 (never at exactly the threshold, always at 1).
            int end = ObjectCatalog.EndSlot(entry.Family);
            float lossShare = (damage - DamagedThreshold) / (1f - DamagedThreshold);
            int missing = damage >= DamagedThreshold && end >= 0 && dropRoll < lossShare ? end : -1;

            return new ObjectLookSpec(function, formEra, kind, palette, motif, parts, variants, size, proportion,
                roundness, ornament, hue, value, age, damage, glow, missing);
        }

        // Retrofit copies a strictly newer inhabited era's mechanism; the top tier has nothing newer to copy.
        private static bool TryNewer(ArchEra lookEra, int pick, out ArchEra newer)
        {
            int rank = TechRank(lookEra);
            int count = 0;
            foreach (ArchEra e in Inhabited)
            {
                if (TechRank(e) > rank) count++;
            }

            newer = lookEra;
            if (count == 0) return false;
            int k = pick % count;
            foreach (ArchEra e in Inhabited)
            {
                if (TechRank(e) <= rank) continue;
                if (k-- == 0)
                {
                    newer = e;
                    return true;
                }
            }

            return false;
        }

        private static ArchEra Other(ArchEra era, int pick)
        {
            int k = pick % (Inhabited.Length - 1);
            foreach (ArchEra e in Inhabited)
            {
                if (e == era) continue;
                if (k-- == 0) return e;
            }

            return Inhabited[0];
        }

        // REQ: everyday-objects.md#抽樣 — craft language: future and relic shells are soft, industrial ones boxy.
        private static float RoundnessBase(ArchEra era) => era switch
        {
            ArchEra.Primal => 0.55f,
            ArchEra.Agrarian => 0.45f,
            ArchEra.Mercantile => 0.4f,
            ArchEra.Industrial => 0.2f,
            ArchEra.Steampunk => 0.45f,
            ArchEra.Future => 0.75f,
            ArchEra.Wasteland => 0.25f,
            _ => 0.6f,
        };

        // REQ: everyday-objects.md#抽樣 — ornament baseline per catalogue group.
        private static float OrnamentBase(ObjectGroup group) => group switch
        {
            ObjectGroup.Ritual => 0.75f,
            ObjectGroup.Music => 0.5f,
            ObjectGroup.Record => 0.4f,
            ObjectGroup.Play => 0.4f,
            ObjectGroup.Light => 0.35f,
            ObjectGroup.Furniture => 0.3f,
            ObjectGroup.Device => 0.3f,
            ObjectGroup.Vehicle => 0.25f,
            ObjectGroup.Container => 0.2f,
            ObjectGroup.Kitchen => 0.2f,
            ObjectGroup.Machine => 0.15f,
            ObjectGroup.Science => 0.15f,
            ObjectGroup.Medical => 0.15f,
            _ => 0.1f,
        };

        // REQ: everyday-objects.md#抽樣 (Q-A28) — only what lights up by nature glows: lamps, open fires and a 3C device's
        // screen. A 3C kit draws glow parts only in eras that have a screen, so every era may light it. Machines,
        // science gear, vehicles and furniture stay dark even when Future or Ancient (their glow parts read as dark glass).
        private static float GlowFor(ObjectFunction function, ObjectGroup group, float damage)
        {
            bool lit = group == ObjectGroup.Light || group == ObjectGroup.Device || IsFire(function);
            return lit ? 1f - 0.8f * damage : 0f;
        }

        // REQ: everyday-objects.md#抽樣 — a hearth's fire is a light source in every era, unlike powered mechanisms.
        private static bool IsFire(ObjectFunction function) =>
            function == ObjectFunction.Forge || function == ObjectFunction.Kiln || function == ObjectFunction.Still
            || function == ObjectFunction.Stove;

        private static GearStyle Borrow(GearStyle primary, in ArchMix mix, float share, ref Pcg32 rng)
        {
            float coin = rng.NextFloat();
            float pick = rng.NextFloat();
            if (coin >= share) return primary;
            return pick < mix.TertiaryShare
                ? new GearStyle(mix.TertiaryRegion, mix.TertiaryEra)
                : new GearStyle(mix.SecondaryRegion, mix.SecondaryEra);
        }

        // Irwin–Hall(4) scaled to unit variance, same as ArchitectureMeshes: bounded and bit-stable across clients.
        private static float Gauss(ref Pcg32 rng) =>
            (rng.NextFloat() + rng.NextFloat() + rng.NextFloat() + rng.NextFloat() - 2f) * 1.7320508f;
    }
}
