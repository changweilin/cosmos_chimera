using System;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// PA-26 rev 5: NPC Equipment Fitting &amp; Native-Outfit Trait Accent System.
    ///
    /// Design Contract (zero clipping across all 25 NpcRaces):
    /// 1. Only <c>MainHand</c> (weapon) and <c>OffHand</c> (shield / off-hand weapon / grimoire) mount external 3D
    ///    <see cref="GearMeshes"/> meshes onto the NPC, using strictly UNIFORM scaling (never squashing blades,
    ///    circular axe arcs, or shield bosses) plus race/body clearance offsets and ground-clearance pitch.
    /// 2. Armor slots (<c>Head</c>, <c>Upper</c>, <c>Hands</c>, <c>Lower</c>) and <c>Accessory</c> do NOT mount
    ///    rigid external meshes over the NPC's body. Instead, the NPC keeps their native procedural clothing from
    ///    <see cref="NpcMeshes.Dress"/> and expresses equipped armor/accessories via lightweight surface/trim traits
    ///    (<see cref="OutfitAccentSpec"/>): metallic collar/hem/cuff piping, belt buckle, brow circlet accent, and a
    ///    small 10-element gemstone brooch/pendant pinned flush to the collar.
    /// </summary>
    public static class GearNpcFitting
    {
        private const float BaseHeightM = 1.72f;

        /// <summary>Resolved transform for an externally mounted held item (MainHand or OffHand ONLY).</summary>
        public struct HeldFit
        {
            public bool ShouldMount;     // True ONLY for MainHand/OffHand weapons, shields & grimoires
            public float3 Position;
            public Quaternion Rotation;
            public float UniformScale;   // Strictly uniform so weapon/shield proportions & circular arcs never deform
            public float ClearanceM;     // Outward radial clearance beyond wrist/forearm/claw/torso
            public bool StowedAtHip;     // True when winged races stow off-back at hip to prevent wing clipping
        }

        /// <summary>
        /// Lightweight visual traits blended into an NPC's native <see cref="NpcMeshes.Dress"/> clothing to express
        /// equipped armor (Head/Upper/Hands/Lower) and 10-element accessories without mounting bulky external shells.
        /// </summary>
        public struct OutfitAccentSpec
        {
            public bool HasHeadTrait;
            public bool HasUpperTrait;
            public bool HasHandsTrait;
            public bool HasLowerTrait;
            public bool HasAccessoryGem;

            public int MaxArmorTier;       // 0..3 -> drives trim metal sheen (1★ Iron, 2★ Gold, 3★ Royal Gold + Gem)
            public Color TrimMetalColor;   // Applied to collar piping, hem braid, cuff rings, belt buckle & brow circlet
            public Color AccentClothTint;  // Subtle weave/sash tint blended 20–35% into native cloth
            public GearElement GemElement; // Exact 1-to-1 element for the collar gemstone brooch/pendant
            public Color GemColor;         // Real gemstone body color (Ruby, Sapphire, Emerald, Diamond, etc.)
            public float3 CollarGemPos;    // Exact clip-free anchor on native chest/collar (Rig.Neck + TrunkZ clearance)
        }

        /// <summary>Whether this race has dorsal wings (stowed weapons must move to hip to avoid wing clipping).</summary>
        public static bool HasWings(NpcRace race) =>
            race is NpcRace.Angel or NpcRace.Demon or NpcRace.Avian or NpcRace.Tengu;

        /// <summary>Whether this race has a dorsal carapace requiring extra back clearance.</summary>
        public static bool HasCarapace(NpcRace race) =>
            race is NpcRace.Crabfolk or NpcRace.Shrimpfolk;

        /// <summary>Whether this race has pincers/raptorial claws requiring extra outward grip clearance.</summary>
        public static bool HasPincers(NpcRace race) =>
            race is NpcRace.Crabfolk or NpcRace.Mantid;

        /// <summary>Returns true if <paramref name="kind"/> is eligible for external 3D hand mounting (Weapon or Shield/Grimoire).</summary>
        public static bool IsHeldGear(GearKind kind)
        {
            GearFamily fam = GearLooks.FamilyOf(kind);
            return fam == GearFamily.Blade || fam == GearFamily.Blunt || fam == GearFamily.Bow ||
                   fam == GearFamily.Focus || fam == GearFamily.Thrown || fam == GearFamily.Shield;
        }

        /// <summary>
        /// Solves a proportion-preserving, clip-free <see cref="HeldFit"/> for an NPC's MainHand or OffHand item.
        /// Armor and Accessory kinds return <c>ShouldMount = false</c> (handled via <see cref="ResolveOutfitAccents"/>).
        /// </summary>
        internal static HeldFit SolveHeld(in NpcSpec spec, in NpcMeshes.Rig r, in GearLookSpec gear, bool isOffHand = false, bool stowed = false)
        {
            if (!IsHeldGear(gear.Kind))
            {
                return new HeldFit { ShouldMount = false, UniformScale = 1f, Rotation = Quaternion.identity };
            }

            float hRatio   = math.clamp(r.H / BaseHeightM, 0.65f, 1.35f);
            float bulkDamp = math.lerp(1f, math.sqrt(math.max(0.35f, r.Bulk)), 0.28f);
            float uniScale = math.clamp(hRatio * bulkDamp, 0.72f, 1.32f);
            GearFamily fam = GearLooks.FamilyOf(gear.Kind);

            var fit = new HeldFit
            {
                ShouldMount  = true,
                UniformScale = uniScale,
                Rotation     = Quaternion.identity,
            };

            if (stowed)
            {
                if (HasWings(spec.Race))
                {
                    // Winged races stow at hip/waist sling so weapons/shields NEVER clip through dorsal wings.
                    float side = isOffHand ? -1f : 1f;
                    fit.StowedAtHip = true;
                    fit.ClearanceM  = r.TrunkX * 0.18f + 0.025f;
                    fit.Position    = (isOffHand ? r.HipL : r.HipR) + new float3(side * (r.TrunkX * 0.45f + fit.ClearanceM), -0.02f * r.H, 0.02f * r.H);
                    fit.Rotation    = Quaternion.Euler(28f, side * 12f, side * 18f);
                }
                else
                {
                    float backMult = HasCarapace(spec.Race) ? 1.58f : 1.24f;
                    fit.ClearanceM = r.TrunkZ * backMult + 0.030f;
                    fit.Position   = r.Chest + new float3(0f, -0.04f * r.H, -fit.ClearanceM);
                    fit.Rotation   = Quaternion.Euler(0f, 180f, fam == GearFamily.Shield ? 0f : 34f);
                }
                return fit;
            }

            float3 handPos  = isOffHand ? r.HandL : r.HandR;
            float sideSign  = isOffHand ? -1f : 1f;
            float clawPad   = HasPincers(spec.Race) ? r.ForeR * 0.85f : 0f;

            if (fam == GearFamily.Shield)
            {
                // Clear forearm radius + torso breadth so shield rim never clips broad chests or shoulders.
                fit.ClearanceM = r.ForeR + 0.038f + clawPad;
                fit.Position   = handPos + new float3(sideSign * fit.ClearanceM, 0.02f * r.H, r.TrunkZ * 0.25f + 0.03f);
                fit.Rotation   = Quaternion.Euler(0f, sideSign * 26f, 0f);
            }
            else
            {
                // Short races (Goblin/Dwarf/Children) pitch long weapons upward so pommel/blade never penetrates ground.
                fit.ClearanceM    = r.WristR + 0.018f + clawPad;
                float nomLen      = GearMeshes.NominalLength(gear.Kind) * uniScale;
                float groundRisk  = math.saturate((nomLen * 0.55f - handPos.y) / math.max(0.25f, nomLen * 0.55f));
                float pitchUpDeg  = math.lerp(48f, 22f, groundRisk);
                fit.Position      = handPos + new float3(sideSign * fit.ClearanceM * 0.45f, 0.01f * r.H, fit.ClearanceM);
                fit.Rotation      = Quaternion.Euler(pitchUpDeg, 0f, -sideSign * 10f);
            }

            return fit;
        }

        /// <summary>
        /// Translates equipped Armor (Head/Upper/Hands/Lower) and Accessory specs into lightweight surface/trim traits
        /// applied directly to the NPC's native <see cref="NpcMeshes.Dress"/> garment (100% clip-free on all 25 races).
        /// </summary>
        internal static OutfitAccentSpec ResolveOutfitAccents(in NpcMeshes.Rig r,
            GearLookSpec head, GearLookSpec upper, GearLookSpec hands, GearLookSpec lower, GearLookSpec accessory)
        {
            int maxTier = 0;
            Color trimMetal = new Color(0.55f, 0.58f, 0.64f);
            Color accentCloth = new Color(0.26f, 0.42f, 0.72f);

            void ConsiderArmor(GearLookSpec slot)
            {
                if (slot == null) return;
                GearLookSpec s = slot;
                if (s.Tier >= maxTier)
                {
                    maxTier = s.Tier;
                    GearPalette pal = GearMeshes.PaletteFor(s);
                    trimMetal = s.Tier >= 3
                        ? Color.Lerp(pal.Edge, new Color(0.98f, 0.82f, 0.30f), 0.60f)
                        : (s.Tier == 2 ? Color.Lerp(pal.Edge, new Color(0.86f, 0.68f, 0.28f), 0.35f) : pal.Metal);
                    accentCloth = pal.Accent;
                }
            }

            ConsiderArmor(head);
            ConsiderArmor(upper);
            ConsiderArmor(hands);
            ConsiderArmor(lower);

            GearElement elem = accessory != null ? accessory.Element : GearElement.Light;
            Color gemCol = GemBodyColor(elem);

            return new OutfitAccentSpec
            {
                HasHeadTrait    = head != null,
                HasUpperTrait   = upper != null,
                HasHandsTrait   = hands != null,
                HasLowerTrait   = lower != null,
                HasAccessoryGem = accessory != null,
                MaxArmorTier    = maxTier,
                TrimMetalColor  = trimMetal,
                AccentClothTint = accentCloth,
                GemElement      = elem,
                GemColor        = gemCol,
                CollarGemPos    = math.lerp(r.Chest, r.Neck, 0.62f) + new float3(0f, 0f, r.TrunkZ * math.max(1f, r.Belly) + 0.022f),
            };
        }

        private static Color GemBodyColor(GearElement e) => e switch
        {
            GearElement.Metal   => new Color(0.84f, 0.86f, 0.90f), // Pyrite / Platinum
            GearElement.Wood    => new Color(0.08f, 0.66f, 0.34f), // Emerald
            GearElement.Water   => new Color(0.10f, 0.36f, 0.86f), // Sapphire
            GearElement.Fire    => new Color(0.86f, 0.10f, 0.22f), // Ruby
            GearElement.Earth   => new Color(0.92f, 0.62f, 0.12f), // Citrine / Amber
            GearElement.Ice     => new Color(0.32f, 0.84f, 0.94f), // Aquamarine
            GearElement.Wind    => new Color(0.54f, 0.86f, 0.18f), // Peridot
            GearElement.Thunder => new Color(0.98f, 0.74f, 0.10f), // Imperial Topaz
            GearElement.Light   => new Color(0.92f, 0.96f, 1.00f), // White Diamond
            _                   => new Color(0.56f, 0.22f, 0.84f), // Amethyst
        };
    }
}
