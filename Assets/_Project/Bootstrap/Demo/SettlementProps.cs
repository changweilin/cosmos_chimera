using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>What stands at each settlement prop spot (P1-19e): the object, its look, its drawn fit and its destructible body.</summary>
    /// <remarks>
    /// REQ: docs/design/everyday-objects.md#擺設點, Q-A17, Q-A18. The spots come from the rule layer (PropPlanner); this
    /// only fills them from the delivered kits, so every peer with the same build fills them alike.
    /// Pre: none. Post: pure. Side effects: none beyond allocation.
    /// </remarks>
    internal static class SettlementProps
    {
        /// <summary>One filled spot.</summary>
        internal readonly struct Placed
        {
            public Placed(RunProp prop, ObjectLookSpec look, float scale, float halfExtentM, float heightM, string substance,
                int volumeL)
            {
                Prop = prop;
                Look = look;
                Scale = scale;
                HalfExtentM = halfExtentM;
                HeightM = heightM;
                Substance = substance;
                VolumeL = volumeL;
            }

            public RunProp Prop { get; }
            public ObjectLookSpec Look { get; }

            /// <summary>Uniform scale that fits the kit object inside the spot's footprint (never above life size).</summary>
            public float Scale { get; }

            /// <summary>Largest |x| or |z| of the drawn object after Scale (m): the collider's half size.</summary>
            public float HalfExtentM { get; }

            public float HeightM { get; }

            /// <summary>env-materials substance id (destructibles.md#物質).</summary>
            public string Substance { get; }

            public int VolumeL { get; }

            public string NameKey => "ui.object." + NameOf(Look.Function);
        }

        // A full container is not a solid block: about this share of its bounding box is wall, lid and contents that break.
        private const float FillShare = 0.6f;

        // Leaning tools tilt their head back onto the wall behind them.
        internal const float LeanTiltDeg = 12f;

        /// <summary>Whether the delivered kits can fill a spot of this kind.</summary>
        /// <remarks>Pre: none. Post: false when kit is null. Side effects: may build the kit index.</remarks>
        public static bool Stocked(PropSite site, PropStance stance, ObjectKitTable kit) =>
            kit != null && Pool(site, stance, kit).Count > 0;

        /// <summary>Fills every spot of <paramref name="props"/>, in Props order.</summary>
        /// <remarks>
        /// Pre: props planned with Stocked(·, ·, kit) as its stock predicate, from layout and plan; kit non-null when any prop exists.
        /// Post: one entry per prop; Floor entries fit inside the spot (HalfExtentM ≤ RadiusM); same inputs → same entries.
        /// Side effects: allocates.
        /// </remarks>
        public static List<Placed> Fill(RunProps props, RunLayout layout, RunPlan plan, string planetTypeId, ulong seed,
            ObjectKitTable kit)
        {
            Contract.Requires(props != null && layout != null, "props and layout required");
            var result = new List<Placed>(props.Props.Count);
            if (props.Props.Count == 0)
            {
                return result;
            }

            Contract.Requires(kit != null, "props exist only when kits are delivered");
            ArchPlanetStyle style = ArchitectureMeshes.PlanetStyleFor(planetTypeId, seed);
            var pos = new List<Vector3>();
            var col = new List<Color>();
            var body = new List<int>();
            var glow = new List<int>();
            foreach (RunProp p in props.Props)
            {
                RunSettlement s = layout.Settlements[p.Settlement];
                string theme = plan != null && s.Region < plan.Regions.Count ? plan.Regions[s.Region].ThemeId : null;
                ArchMix mix = ArchitectureMeshes.MixFor(style, s.Kind, theme, seed, s.Index);
                ArchEra era = ArchitectureMeshes.SettlementEra(style, s.Kind);
                List<ObjectFunction> pool = Pool(p.Site, p.Stance, kit);
                Contract.Requires(pool.Count > 0, "spot " + p.Site + "/" + p.Stance + " is not stocked");
                var rng = new Pcg32(p.Seed, 'F');
                ObjectFunction fn = pool[rng.NextInt(0, pool.Count)];
                ObjectLookSpec look = ObjectLooks.Sample(fn, style.Region, era, mix, p.Seed);

                pos.Clear();
                col.Clear();
                body.Clear();
                glow.Clear();
                ObjectMeshes.Assemble(look, kit, pos, null, col, body, glow);
                float half = 0f, height = 0f;
                foreach (Vector3 v in pos)
                {
                    half = math.max(half, math.max(math.abs(v.x), math.abs(v.z)));
                    height = math.max(height, v.y);
                }

                float scale = p.Stance == PropStance.Floor && half > 0f ? math.min(1f, p.RadiusM / half) : 1f;
                half *= scale;
                height = math.max(height * scale, 0.05f);
                float volume = 4f * half * half * height * 1000f * FillShare;
                result.Add(new Placed(p, look, scale, half, height, SubstanceOf(fn, look.Parts.Era),
                    math.max(1, (int)math.round(volume))));
            }

            return result;
        }

        // Floor spots take containers; wall spots take long hafted tools (Q-A18: only what stands without furniture).
        private static List<ObjectFunction> Pool(PropSite site, PropStance stance, ObjectKitTable kit)
        {
            ObjectFamily family = stance == PropStance.Floor ? ObjectFamily.Vessel : ObjectFamily.Hafted;
            var pool = new List<ObjectFunction>();
            foreach (ObjectFunction fn in ObjectCatalog.StockFor(SiteOf(site)))
            {
                if (ObjectCatalog.Get(fn).Family == family && kit.HasEveryEra(fn)) pool.Add(fn);
            }

            return pool;
        }

        private static ObjectSite SiteOf(PropSite site) => site switch
        {
            PropSite.Stall => ObjectSite.Stall,
            PropSite.Workshop => ObjectSite.Workshop,
            PropSite.Home => ObjectSite.Home,
            _ => ObjectSite.Street,
        };

        // 暫定: what each era's craft builds a container from (destructibles.md#物質); fired clay breaks like stone.
        private static string SubstanceOf(ObjectFunction fn, ArchEra craft)
        {
            bool machineAge = craft == ArchEra.Industrial || craft == ArchEra.Steampunk || craft == ArchEra.Future ||
                              craft == ArchEra.Wasteland;
            if (craft == ArchEra.Ancient) return "stone";
            return fn switch
            {
                ObjectFunction.Jar => machineAge ? "glass" : "stone",
                ObjectFunction.Hammer or ObjectFunction.Hoe or ObjectFunction.Pickaxe => "metal",
                _ => machineAge ? "metal" : "wood",
            };
        }

        // ui.object.<function in snake case>: every container kit delivered later needs its strings.json row.
        private static string NameOf(ObjectFunction fn)
        {
            string name = fn.ToString();
            var sb = new System.Text.StringBuilder(name.Length + 4);
            for (int i = 0; i < name.Length; i++)
            {
                if (char.IsUpper(name[i]) && i > 0) sb.Append('_');
                sb.Append(char.ToLowerInvariant(name[i]));
            }

            return sb.ToString();
        }
    }
}
