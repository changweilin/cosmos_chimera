using System;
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


            public string NameKey => NameKeyOf(Look.Function);
        }


        // A full container is not a solid block: about this share of its bounding box is wall, lid and contents that break.
        private const float FillShare = 0.6f;


        // Leaning tools tilt their head back onto the wall behind them.
        internal const float LeanTiltDeg = 12f;


        // PA-24: Clash Royale / Supercell miniature diorama footprint budgets (strictly <= 1.0 of rule-layer RadiusM)
        // that guarantee anti-overlap breathing clearance and Big/Medium/Small tabletop cluster cadence.
        private const float DioramaFurnitureShare = 0.94f;
        private const float DioramaMachineShare = 0.92f;
        private const float DioramaStallFloorShare = 0.88f;
        private const float DioramaHomeFloorShare = 0.86f;
        private const float DioramaWorkshopFloorShare = 0.84f;
        private const float DioramaStreetFloorShare = 0.82f;
        private const float DioramaMinFloorShare = 0.64f;
        private const float DioramaHeroTier = 1.00f;
        private const float DioramaCompanionTier = 0.89f;
        private const float DioramaAccentTier = 0.78f;


        // PA-24: Thread-local scratch collections eliminate per-prop pool allocations and track deterministic
        // cluster composition state within Fill() with zero load-time GC.
        [ThreadStatic] private static List<ObjectFunction> s_poolScratch;
        [ThreadStatic] private static Dictionary<long, ObjectFunction> s_lastFnByCluster;
        [ThreadStatic] private static Dictionary<long, int> s_siteClusterCount;


        /// <summary>Whether the delivered kits can fill a spot of this kind.</summary>
        /// <remarks>Pre: none. Post: false when kit is null. Side effects: may build the kit index.</remarks>
        public static bool Stocked(PropSite site, PropStance stance, ObjectKitTable kit)
        {
            if (kit == null)
            {
                return false;
            }


            List<ObjectFunction> scratch = s_poolScratch ??= new List<ObjectFunction>(16);
            FillPool(site, stance, kit, scratch);
            return scratch.Count > 0;
        }


        /// <summary>Fills every spot of <paramref name="props"/>, in Props order.</summary>
        /// <remarks>
        /// Pre: props planned with Stocked(·, ·, kit) as its stock predicate, from layout and plan; kit non-null when any prop exists.
        /// Post: one entry per prop; Floor entries fit inside the spot (HalfExtentM ≤ RadiusM); same inputs → same entries.
        /// Side effects: allocates.
        /// </remarks>
        public static List<Placed> Fill(RunProps props, RunLayout layout, RunPlan plan, string planetTypeId, ulong seed,
            ObjectKitTable kit,
            Func<int, (ArchPlanetStyle style, ArchMix mix)?> settlementStyleOverride = null)
        {
            Contract.Requires(props != null && layout != null, "props and layout required");
            var result = new List<Placed>(props.Props.Count);
            if (props.Props.Count == 0)
            {
                return result;
            }


            Contract.Requires(kit != null, "props exist only when kits are delivered");
            List<ObjectFunction> pool = s_poolScratch ??= new List<ObjectFunction>(16);
            Dictionary<long, ObjectFunction> lastByCluster = s_lastFnByCluster ??= new Dictionary<long, ObjectFunction>(64);
            Dictionary<long, int> siteCounts = s_siteClusterCount ??= new Dictionary<long, int>(64);
            lastByCluster.Clear();
            siteCounts.Clear();


            ArchPlanetStyle style = ArchitectureMeshes.PlanetStyleFor(planetTypeId, seed);
            foreach (RunProp p in props.Props)
            {
                RunSettlement s = layout.Settlements[p.Settlement];
                string theme = plan != null && s.Region < plan.Regions.Count ? plan.Regions[s.Region].ThemeId : null;
                (ArchPlanetStyle style, ArchMix mix)? over = settlementStyleOverride?.Invoke(s.Index);
                ArchPlanetStyle settlementStyle = over?.style ?? style;
                ArchMix mix = over?.mix ?? ArchitectureMeshes.MixFor(settlementStyle, s.Kind, theme, seed, s.Index);
                ArchEra era = ArchitectureMeshes.SettlementEra(settlementStyle, s.Kind);
                FillPool(p.Site, p.Stance, kit, pool);
                Contract.Requires(pool.Count > 0, "spot " + p.Site + "/" + p.Stance + " is not stocked");


                long clusterKey = ((long)p.Settlement << 16) | ((long)(int)p.Site << 8) | (long)(int)p.Stance;
                long siteKey = ((long)p.Settlement << 8) | (long)(int)p.Site;
                bool hasPrev = lastByCluster.TryGetValue(clusterKey, out ObjectFunction prevFn);
                siteCounts.TryGetValue(siteKey, out int clusterIndex);
                siteCounts[siteKey] = clusterIndex + 1;


                var rng = new Pcg32(p.Seed, 'F');
                ObjectFunction fn = PickHeroicFunction(pool, p.Site, p.Stance, hasPrev, prevFn, ref rng);
                lastByCluster[clusterKey] = fn;
                ObjectLookSpec look = ObjectLooks.Sample(fn, settlementStyle.Tradition, era, mix, p.Seed);


                bool fitInside = p.Stance == PropStance.Floor || p.Stance == PropStance.Furniture || p.Stance == PropStance.Machine;
                float fitRadiusM = fitInside ? DioramaFitRadiusM(p.RadiusM, p.Site, p.Stance, clusterIndex, ref rng) : p.RadiusM;
                Fit(look, kit, fitRadiusM, fitInside, out float scale, out float half, out float height, out int volume);
                if (p.Stance == PropStance.Post)
                {
                    // A lamp's arm and head reach past its base; only the post blocks (the rule-layer footprint).
                    half = p.RadiusM;
                    volume = math.max(1, (int)math.round(4f * half * half * height * 1000f * FillShare));
                }


                result.Add(new Placed(p, look, scale, half, height, SubstanceOf(fn, look.Parts.Era), volume));
            }


            return result;
        }


        // PA-24: Weighted deterministic selection that favors chunky Supercell focal silhouettes per site
        // while damping back-to-back duplicate props inside the same settlement cluster.
        private static ObjectFunction PickHeroicFunction(List<ObjectFunction> pool, PropSite site, PropStance stance,
            bool hasPrev, ObjectFunction prevFn, ref Pcg32 rng)
        {
            if (pool.Count == 1)
            {
                return pool[0];
            }


            int totalWeight = 0;
            for (int i = 0; i < pool.Count; i++)
            {
                int w = HeroicWeight(pool[i], site, stance);
                if (hasPrev && pool[i] == prevFn)
                {
                    w = math.max(1, w / 2);
                }


                totalWeight += w;
            }


            int pick = rng.NextInt(0, totalWeight);
            int acc = 0;
            for (int i = 0; i < pool.Count; i++)
            {
                int w = HeroicWeight(pool[i], site, stance);
                if (hasPrev && pool[i] == prevFn)
                {
                    w = math.max(1, w / 2);
                }


                acc += w;
                if (pick < acc)
                {
                    return pool[i];
                }
            }


            return pool[pool.Count - 1];
        }


        private static int HeroicWeight(ObjectFunction fn, PropSite site, PropStance stance)
        {
            if (stance == PropStance.Post || stance == PropStance.Furniture || stance == PropStance.Machine)
            {
                return 3;
            }


            return site switch
            {
                PropSite.Stall => fn switch
                {
                    ObjectFunction.Pot or ObjectFunction.Jar or ObjectFunction.Bell => 4,
                    ObjectFunction.AlchemySet => 3,
                    ObjectFunction.Teaset or ObjectFunction.Tableware => 2,
                    _ => 2,
                },
                PropSite.Workshop => fn switch
                {
                    ObjectFunction.Hammer or ObjectFunction.Pickaxe or ObjectFunction.Mortar or ObjectFunction.AlchemySet => 4,
                    ObjectFunction.Bell or ObjectFunction.Hoe => 3,
                    _ => 2,
                },
                PropSite.Home => fn switch
                {
                    ObjectFunction.Pot or ObjectFunction.Teaset or ObjectFunction.Jar => 4,
                    ObjectFunction.Bell or ObjectFunction.Tableware => 3,
                    _ => 2,
                },
                _ => fn switch
                {
                    ObjectFunction.Bell or ObjectFunction.Pot or ObjectFunction.Jar or ObjectFunction.Hammer => 4,
                    ObjectFunction.Pickaxe or ObjectFunction.Hoe => 3,
                    _ => 2,
                },
            };
        }


        // PA-24: Computes an anti-overlap diorama footprint radius (strictly <= rule-layer radiusM) that preserves
        // uniform scaling and establishes a Supercell Big/Medium/Small rhythm across plaza and street-corner clusters.
        private static float DioramaFitRadiusM(float radiusM, PropSite site, PropStance stance, int clusterIndex, ref Pcg32 rng)
        {
            if (stance == PropStance.Furniture)
            {
                return radiusM * DioramaFurnitureShare;
            }


            if (stance == PropStance.Machine)
            {
                return radiusM * DioramaMachineShare;
            }


            float siteShare = site switch
            {
                PropSite.Stall => DioramaStallFloorShare,
                PropSite.Home => DioramaHomeFloorShare,
                PropSite.Workshop => DioramaWorkshopFloorShare,
                _ => DioramaStreetFloorShare,
            };


            // Deterministic 3-beat diorama triad (Hero -> Companion -> Accent) offset by seed for natural tabletop grouping.
            int beat = (clusterIndex + rng.NextInt(0, 3)) % 3;
            float rhythmMul = beat switch
            {
                0 => DioramaHeroTier,
                1 => DioramaCompanionTier,
                _ => DioramaAccentTier,
            };


            float share = math.clamp(siteShare * rhythmMul, DioramaMinFloorShare, DioramaFurnitureShare);
            return radiusM * share;
        }


        /// <summary>Drawn fit of a kit object in a footprint: mesh scale, collider half size, height and breakable volume.</summary>
        /// <remarks>
        /// Pre: look and kit non-null; radiusM &gt; 0. Post: scale in (0, 1] when fitInside (half ≤ radiusM), else 1;
        /// height ≥ 0.05; volume ≥ 1. Side effects: assembles the mesh data once (allocates).
        /// </remarks>
        // PA-08-02: Thread-local scratch buffers eliminate 4xN temporary List allocations during settlement prop fitting.
        [ThreadStatic] private static List<Vector3> s_fitPos;
        [ThreadStatic] private static List<Color> s_fitCol;
        [ThreadStatic] private static List<int> s_fitTriA;
        [ThreadStatic] private static List<int> s_fitTriB;


        internal static void Fit(ObjectLookSpec look, ObjectKitTable kit, float radiusM, bool fitInside, out float scale,
            out float half, out float height, out int volume)
        {
            Contract.Requires(look != null && kit != null && radiusM > 0f, "look, kit and a positive radius required");
            var pos = s_fitPos ??= new List<Vector3>(128);
            var col = s_fitCol ??= new List<Color>(128);
            var triA = s_fitTriA ??= new List<int>(256);
            var triB = s_fitTriB ??= new List<int>(64);
            pos.Clear();
            col.Clear();
            triA.Clear();
            triB.Clear();
            ObjectMeshes.Assemble(look, kit, pos, null, col, triA, triB);
            half = 0f;
            height = 0f;
            for (int i = 0; i < pos.Count; i++)
            {
                Vector3 v = pos[i];
                half = math.max(half, math.max(math.abs(v.x), math.abs(v.z)));
                height = math.max(height, v.y);
            }


            scale = fitInside && half > 0f ? math.min(1f, radiusM / half) : 1f;
            half *= scale;
            height = math.max(height * scale, 0.05f);
            volume = math.max(1, (int)math.round(4f * half * half * height * 1000f * FillShare));
        }


        // Floor spots take containers, wall spots long hafted tools, furniture corners the site's furniture (stall,
        // signboard, workbench), road posts the street lamp alone (Q-A18, Q-A29); a home's doorstep its pots and
        // instruments, a workshop yard its machines (Q-A31).
        private static void FillPool(PropSite site, PropStance stance, ObjectKitTable kit, List<ObjectFunction> target)
        {
            target.Clear();
            if (stance == PropStance.Post)
            {
                if (kit.HasEveryEra(ObjectFunction.Streetlamp))
                {
                    target.Add(ObjectFunction.Streetlamp);
                }


                return;
            }


            if (site == PropSite.Home && stance == PropStance.Floor)
            {
                // Hand-held devices (lute, drum, music box) stand on the doorstep like the pots; flutes and horns lean nowhere.
                AppendPool(ObjectSite.Home, ObjectFamily.Vessel, kit, target);
                AppendPool(ObjectSite.Home, ObjectFamily.Device, kit, target);
                return;
            }


            ObjectFamily family = stance switch
            {
                PropStance.Floor => ObjectFamily.Vessel,
                PropStance.Furniture => ObjectFamily.Furniture,
                PropStance.Machine => ObjectFamily.Machine,
                _ => ObjectFamily.Hafted,
            };
            AppendPool(SiteOf(site), family, kit, target);
        }


        private static void AppendPool(ObjectSite site, ObjectFamily family, ObjectKitTable kit, List<ObjectFunction> target)
        {
            foreach (ObjectFunction fn in ObjectCatalog.StockFor(site))
            {
                if (ObjectCatalog.Get(fn).Family == family && kit.HasEveryEra(fn))
                {
                    target.Add(fn);
                }
            }
        }


        /// <summary>The site's stock of one family that the kits deliver in every era, in catalog order.</summary>
        /// <remarks>Pre: kit non-null. Post: a new list, possibly empty. Side effects: may build the kit index.</remarks>
        internal static List<ObjectFunction> Pool(ObjectSite site, ObjectFamily family, ObjectKitTable kit)
        {
            Contract.Requires(kit != null, "kit required");
            var pool = new List<ObjectFunction>();
            AppendPool(site, family, kit, pool);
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
        internal static string SubstanceOf(ObjectFunction fn, ArchEra craft)
        {
            bool machineAge = craft == ArchEra.Industrial || craft == ArchEra.Steampunk || craft == ArchEra.Future ||
                              craft == ArchEra.Wasteland;
            if (craft == ArchEra.Ancient) return "stone";
            return fn switch
            {
                ObjectFunction.Jar => machineAge ? "glass" : "stone",
                ObjectFunction.Pot or ObjectFunction.Mortar or ObjectFunction.Teaset or ObjectFunction.Tableware =>
                    machineAge ? "metal" : "stone",
                ObjectFunction.AlchemySet => machineAge ? "glass" : "stone",
                ObjectFunction.Bell => "metal",
                ObjectFunction.Hammer or ObjectFunction.Hoe or ObjectFunction.Pickaxe => "metal",
                _ => machineAge ? "metal" : "wood",
            };
        }


        // ui.object.<function in snake case>: every container kit delivered later needs its strings.json row.
        internal static string NameKeyOf(ObjectFunction fn) => "ui.object." + NameOf(fn);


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