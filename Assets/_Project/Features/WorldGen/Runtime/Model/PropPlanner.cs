using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.Planet;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>
    /// Places settlement props (P1-19e) against the front walls of inhabited buildings, by what their residents do.
    /// REQ: docs/design/everyday-objects.md#擺設點, Q-A17 (規則層佈點＋阻擋＋可破壞), Q-A18 (只擺能落地的).
    /// </summary>
    /// <remarks>
    /// Spots hug a front corner, clear of the doorway, so residents can still step out and the street stays open.
    /// Determinism: each building draws from its own Pcg32 stream keyed by its layout index, so one rejected spot never
    /// shifts another building's props. Counts and shares are 暫定.
    /// Pre: none. Post: pure. Side effects: none.
    /// </remarks>
    public static class PropPlanner
    {
        /// <summary>Footprint radius of a Floor prop (m): a barrel, crate or jar fits inside it.</summary>
        /// <remarks>Pre: none. Post: constant &gt; 0. Side effects: none.</remarks>
        public const float FloorRadiusM = 0.42f;

        /// <summary>Footprint radius of a WallLean prop (m).</summary>
        /// <remarks>Pre: none. Post: constant &gt; 0. Side effects: none.</remarks>
        public const float LeanRadiusM = 0.2f;

        /// <summary>Footprint radius of a Furniture prop (m): a stall, workbench or signboard fits inside it.</summary>
        /// <remarks>Pre: none. Post: constant &gt; FloorRadiusM. Side effects: none.</remarks>
        public const float FurnitureRadiusM = 0.9f;

        /// <summary>Footprint radius of a Post prop (m): the base of a street lamp.</summary>
        /// <remarks>Pre: none. Post: constant &gt; 0. Side effects: none.</remarks>
        public const float PostRadiusM = 0.3f;

        /// <summary>Footprint radius of a Machine prop (m): 1.6 m across (Q-A31).</summary>
        /// <remarks>Pre: none. Post: constant &gt; FloorRadiusM. Side effects: none.</remarks>
        public const float MachineRadiusM = 0.8f;

        /// <summary>Distance between street lamps along a settlement road (m), alternating sides (暫定, Q-A29).</summary>
        /// <remarks>Pre: none. Post: constant &gt; 0. Side effects: none.</remarks>
        public const float LampSpacingM = 14f;

        // Half the doorway kept free in front of the entrance (doors are about 1.2 m wide).
        private const float DoorHalfM = 0.75f;
        private const float WallGapM = 0.12f;
        private const float CornerInsetM = 0.15f;
        private const float PropGapM = 0.1f;
        private const float RoadGapM = 0.2f;
        private const float ResidentGapM = 0.25f;
        private const uint KeepPercent = 75;
        private const uint PairPercent = 40;
        private const ulong Golden = 0x9E3779B97F4A7C15UL;

        /// <summary>Plans every prop of the run.</summary>
        /// <remarks>
        /// Pre: planet valid and the one the layout was generated for; layout and populace non-null and populace
        ///      generated from layout; stocked non-null and pure (true iff the presentation can draw something at such a
        ///      spot); isStandable null (anywhere) or the populace's standability predicate.
        /// Post: props only in inhabited Land or Island settlements; wall props at non-pillar buildings, each against
        ///       its building's front wall at a corner, clear of the doorway; Post props (Street lamps) beside the roads
        ///       inside those settlements every LampSpacingM, alternating sides, facing the road; every prop clear of
        ///       every road by RoadGapM, of every building footprint, of every resident's standing spot and of each other;
        ///       Home Floor props only at buildings with residents, after their trades' corners; at most one Machine per
        ///       artisan's building, against a side wall, none where it does not fit;
        ///       only spots stocked(site, stance) allows; grouped by settlement (wall props, then lamps).
        ///       Same inputs → same props.
        /// Side effects: allocates; calls stocked and isStandable.
        /// </remarks>
        public static RunProps Generate(in PlanetConfig planet, RunLayout layout, RunPopulace populace, ulong seed,
            Func<PropSite, PropStance, bool> stocked, Func<float3, bool> isStandable)
        {
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(layout != null && populace != null && stocked != null,
                "layout, populace and stocked must not be null");
            var trades = new Dictionary<int, Trades>();
            var homes = new List<float3>[layout.Settlements.Count];
            foreach (RunResident r in populace.Residents)
            {
                trades.TryGetValue(r.Building, out Trades t);
                trades[r.Building] = t | TradeOf(r.Role);
                (homes[r.Settlement] ??= new List<float3>()).Add(r.Direction);
            }

            var clearance = new LayoutClearance(planet, layout, 0f);
            var props = new List<RunProp>();
            var requests = new List<(PropSite site, PropStance stance)>(4);
            for (int i = 0; i < layout.Buildings.Count; i++)
            {
                RunBuilding b = layout.Buildings[i];
                RunSettlement s = layout.Settlements[b.Settlement];
                if (!LayoutClearance.IsInhabited(s.Kind) || b.Kind == BuildingKind.Pillar ||
                    (s.Domain != SettlementDomain.Land && s.Domain != SettlementDomain.Island))
                {
                    continue;
                }

                trades.TryGetValue(i, out Trades t);
                requests.Clear();
                // REQ: everyday-objects.md#佈點 (Q-A29) — a stall or workbench takes one corner in place of a container.
                if (b.Kind == BuildingKind.Hall)
                {
                    int furniture = Request(requests, stocked, PropSite.Stall, PropStance.Furniture, 1);
                    Request(requests, stocked, PropSite.Stall, PropStance.Floor, 2 - furniture);
                }

                if ((t & Trades.Merchant) != 0 && Request(requests, stocked, PropSite.Stall, PropStance.Furniture, 1) == 0)
                    Request(requests, stocked, PropSite.Stall, PropStance.Floor, 1);
                if ((t & Trades.Artisan) != 0)
                {
                    Request(requests, stocked, PropSite.Workshop, PropStance.Furniture, 1);
                    Request(requests, stocked, PropSite.Workshop, PropStance.WallLean, 1);
                }

                if ((t & Trades.Street) != 0) Request(requests, stocked, PropSite.Street, PropStance.Floor, 1);
                // REQ: everyday-objects.md#佈點 (Q-A31) — every lived-in house may set a pot or an instrument at its door,
                // in whatever corner its trades left; an artisan's machine stands in the yard beside the house.
                if (trades.ContainsKey(i) && requests.Count < 2) Request(requests, stocked, PropSite.Home, PropStance.Floor, 1);
                bool machine = (t & Trades.Artisan) != 0 && stocked(PropSite.Workshop, PropStance.Machine);
                if (requests.Count == 0 && !machine)
                {
                    continue;
                }

                var rng = new Pcg32(seed ^ ((ulong)(i + 1) * Golden), 'P');
                int side = rng.NextUInt(2) == 0 ? 1 : -1;
                for (int corner = 0; corner < 2 && corner < requests.Count; corner++)
                {
                    (PropSite site, PropStance stance) = requests[corner];
                    bool keep = rng.NextUInt(100) < KeepPercent;
                    bool pair = rng.NextUInt(100) < PairPercent && stance != PropStance.Furniture;
                    if (keep)
                    {
                        Place(planet, b, i, site, stance, side, pair ? 2 : 1, clearance, isStandable, homes[b.Settlement],
                            props, ref rng);
                    }

                    side = -side;
                }

                if (machine)
                {
                    Beside(planet, b, i, clearance, isStandable, homes[b.Settlement], props, ref rng);
                }
            }

            if (!stocked(PropSite.Street, PropStance.Post))
            {
                return new RunProps(planet.Radius, props.ToArray());
            }

            var lamps = new List<RunProp>();
            Lamps(planet, layout, seed, clearance, isStandable, homes, props, lamps);
            return new RunProps(planet.Radius, Grouped(props, lamps, layout.Settlements.Count));
        }

        // REQ: everyday-objects.md#佈點 (Q-A29) — street lamps only where a road runs through a settlement; bridges skipped.
        private static void Lamps(in PlanetConfig planet, RunLayout layout, ulong seed, LayoutClearance clearance,
            Func<float3, bool> isStandable, List<float3>[] homes, List<RunProp> wallProps, List<RunProp> into)
        {
            float[] reach = SettlementReach(planet, layout);
            var placed = new List<RunProp>(wallProps);
            for (int r = 0; r < layout.Roads.Count; r++)
            {
                RunRoad road = layout.Roads[r];
                float offset = 0.5f * road.WidthM + PostRadiusM + RoadGapM + 0.05f;
                float next = 0.5f * LampSpacingM, walked = 0f;
                int k = 0;
                for (int j = 0; j + 1 < road.Points.Count; j++)
                {
                    float3 a = road.Points[j], b = road.Points[j + 1];
                    float length = math.distance(a, b) * planet.Radius;
                    while (length > 0f && next <= walked + length)
                    {
                        float3 at = math.normalize(math.lerp(a, b, (next - walked) / length));
                        next += LampSpacingM;
                        int side = (k & 1) == 0 ? 1 : -1;
                        k++;
                        if (road.Bridge[j] || road.Bridge[j + 1]) continue;
                        int s = SettlementAt(layout, reach, planet, at);
                        if (s < 0) continue;
                        float3 across = math.normalize(math.cross(at, b - a));
                        float3 d = math.normalize(at + across * (side * offset / planet.Radius));
                        if (!Fits(planet, d, PostRadiusM, true, clearance, isStandable, homes[s], placed)) continue;
                        float3 toward = -across * side;
                        float3 facing = math.normalize(toward - d * math.dot(toward, d));
                        ulong propSeed = seed ^ ((ulong)(r + 1) * Golden) ^ ((ulong)k << 40);
                        var lamp = new RunProp(s, -1, PropSite.Street, PropStance.Post, d, facing, PostRadiusM, propSeed);
                        placed.Add(lamp);
                        into.Add(lamp);
                    }

                    walked += length;
                }
            }
        }

        // How far from its centre each lamp-bearing settlement reaches (m); -1 where no lamps go.
        private static float[] SettlementReach(in PlanetConfig planet, RunLayout layout)
        {
            var reach = new float[layout.Settlements.Count];
            for (int s = 0; s < reach.Length; s++)
            {
                RunSettlement settlement = layout.Settlements[s];
                bool lit = LayoutClearance.IsInhabited(settlement.Kind) && settlement.BuildingCount > 0 &&
                           (settlement.Domain == SettlementDomain.Land || settlement.Domain == SettlementDomain.Island);
                reach[s] = -1f;
                if (!lit) continue;
                for (int i = settlement.FirstBuilding; i < settlement.FirstBuilding + settlement.BuildingCount; i++)
                {
                    RunBuilding b = layout.Buildings[i];
                    float far = math.distance(settlement.Center, b.Direction) * planet.Radius + 0.5f * math.max(b.WidthM, b.DepthM);
                    reach[s] = math.max(reach[s], far);
                }
            }

            return reach;
        }

        private static int SettlementAt(RunLayout layout, float[] reach, in PlanetConfig planet, float3 d)
        {
            for (int s = 0; s < reach.Length; s++)
            {
                if (reach[s] > 0f && math.distance(layout.Settlements[s].Center, d) * planet.Radius <= reach[s]) return s;
            }

            return -1;
        }

        // RunProps wants props grouped by settlement: each settlement's wall props (already in building order), then its lamps.
        private static RunProp[] Grouped(List<RunProp> wallProps, List<RunProp> lamps, int settlements)
        {
            var result = new List<RunProp>(wallProps.Count + lamps.Count);
            int w = 0;
            for (int s = 0; s < settlements; s++)
            {
                while (w < wallProps.Count && wallProps[w].Settlement == s) result.Add(wallProps[w++]);
                foreach (RunProp lamp in lamps)
                {
                    if (lamp.Settlement == s) result.Add(lamp);
                }
            }

            return result.ToArray();
        }

        [Flags]
        private enum Trades
        {
            None = 0,
            Merchant = 1,
            Artisan = 2,
            Street = 4,
        }

        private static Trades TradeOf(NpcRole role) => role switch
        {
            NpcRole.Merchant => Trades.Merchant,
            NpcRole.Artisan => Trades.Artisan,
            NpcRole.Laborer or NpcRole.Leader => Trades.Street,
            _ => Trades.None,
        };

        private static int Request(List<(PropSite, PropStance)> into, Func<PropSite, PropStance, bool> stocked,
            PropSite site, PropStance stance, int count)
        {
            if (count <= 0 || !stocked(site, stance))
            {
                return 0;
            }

            for (int k = 0; k < count; k++)
            {
                into.Add((site, stance));
            }

            return count;
        }

        // Items line up along the wall from the corner toward the door; the first that does not fit ends the row.
        private static void Place(in PlanetConfig planet, in RunBuilding b, int building, PropSite site, PropStance stance,
            int side, int count, LayoutClearance clearance, Func<float3, bool> isStandable, List<float3> homes,
            List<RunProp> props, ref Pcg32 rng)
        {
            float3 up = b.Direction;
            float3 across = math.normalize(math.cross(up, b.Facing));
            float halfWidth = 0.5f * b.WidthM;
            bool floor = RunProps.Blocks(stance);
            float r = stance switch
            {
                PropStance.Furniture => FurnitureRadiusM,
                PropStance.WallLean => LeanRadiusM,
                _ => FloorRadiusM,
            };
            float forward = 0.5f * b.DepthM + r + WallGapM;
            for (int k = 0; k < count; k++)
            {
                float lateral = halfWidth - r - CornerInsetM - k * (2f * r + PropGapM);
                ulong seedHi = rng.NextUInt();
                ulong propSeed = (seedHi << 32) | rng.NextUInt();
                if (lateral - r < DoorHalfM)
                {
                    return;
                }

                float3 d = math.normalize(up + (b.Facing * forward + across * (side * lateral)) / planet.Radius);
                if (!Fits(planet, d, r, floor, clearance, isStandable, homes, props))
                {
                    return;
                }

                float3 facing = math.normalize(b.Facing - d * math.dot(b.Facing, d));
                props.Add(new RunProp(b.Settlement, building, site, stance, d, facing, r, propSeed));
            }
        }

        // A machine against one side wall, a quarter of the depth toward the front so it shows from the street; the
        // other side if the first is taken. RunProps wants a building's props together, and this comes after its corners.
        private static void Beside(in PlanetConfig planet, in RunBuilding b, int building, LayoutClearance clearance,
            Func<float3, bool> isStandable, List<float3> homes, List<RunProp> props, ref Pcg32 rng)
        {
            float3 up = b.Direction;
            float3 across = math.normalize(math.cross(up, b.Facing));
            int first = rng.NextUInt(2) == 0 ? 1 : -1;
            ulong seedHi = rng.NextUInt();
            ulong propSeed = (seedHi << 32) | rng.NextUInt();
            float lateral = 0.5f * b.WidthM + MachineRadiusM + WallGapM;
            for (int k = 0; k < 2; k++)
            {
                int side = k == 0 ? first : -first;
                float3 d = math.normalize(up + (b.Facing * (0.25f * b.DepthM) + across * (side * lateral)) / planet.Radius);
                if (!Fits(planet, d, MachineRadiusM, true, clearance, isStandable, homes, props))
                {
                    continue;
                }

                float3 outward = across * side;
                float3 facing = math.normalize(outward - d * math.dot(outward, d));
                props.Add(new RunProp(b.Settlement, building, PropSite.Workshop, PropStance.Machine, d, facing, MachineRadiusM, propSeed));
                return;
            }
        }

        private static bool Fits(in PlanetConfig planet, float3 d, float r, bool floor, LayoutClearance clearance,
            Func<float3, bool> isStandable, List<float3> homes, List<RunProp> props)
        {
            if ((isStandable != null && !isStandable(d)) || clearance.IsOnRoad(d, r + RoadGapM) ||
                (floor && clearance.IsInsideBuilding(d, r)))
            {
                return false;
            }

            if (homes != null)
            {
                float keep = (r + PopulacePlanner.BodyRadiusM + ResidentGapM) / planet.Radius;
                foreach (float3 h in homes)
                {
                    if (math.distancesq(h, d) < keep * keep)
                    {
                        return false;
                    }
                }
            }

            foreach (RunProp p in props)
            {
                float keep = (r + p.RadiusM + PropGapM) / planet.Radius;
                if (math.distancesq(p.Direction, d) < keep * keep)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
