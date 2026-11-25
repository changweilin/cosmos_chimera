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
        /// Post: props only in inhabited Land or Island settlements, at non-pillar buildings, each against its
        ///       building's front wall at a corner, clear of the doorway, of every road by RoadGapM, of every building
        ///       footprint, of every resident's standing spot and of each other; only spots stocked(site, stance) allows.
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
                if (b.Kind == BuildingKind.Hall) Request(requests, stocked, PropSite.Stall, PropStance.Floor, 2);
                if ((t & Trades.Merchant) != 0) Request(requests, stocked, PropSite.Stall, PropStance.Floor, 1);
                if ((t & Trades.Artisan) != 0) Request(requests, stocked, PropSite.Workshop, PropStance.WallLean, 1);
                if ((t & Trades.Street) != 0) Request(requests, stocked, PropSite.Street, PropStance.Floor, 1);
                if (requests.Count == 0)
                {
                    continue;
                }

                var rng = new Pcg32(seed ^ ((ulong)(i + 1) * Golden), 'P');
                int side = rng.NextUInt(2) == 0 ? 1 : -1;
                for (int corner = 0; corner < 2 && corner < requests.Count; corner++)
                {
                    (PropSite site, PropStance stance) = requests[corner];
                    bool keep = rng.NextUInt(100) < KeepPercent;
                    bool pair = rng.NextUInt(100) < PairPercent;
                    if (keep)
                    {
                        Place(planet, b, i, site, stance, side, pair ? 2 : 1, clearance, isStandable, homes[b.Settlement],
                            props, ref rng);
                    }

                    side = -side;
                }
            }

            return new RunProps(planet.Radius, props.ToArray());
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

        private static void Request(List<(PropSite, PropStance)> into, Func<PropSite, PropStance, bool> stocked,
            PropSite site, PropStance stance, int count)
        {
            if (!stocked(site, stance))
            {
                return;
            }

            for (int k = 0; k < count; k++)
            {
                into.Add((site, stance));
            }
        }

        // Items line up along the wall from the corner toward the door; the first that does not fit ends the row.
        private static void Place(in PlanetConfig planet, in RunBuilding b, int building, PropSite site, PropStance stance,
            int side, int count, LayoutClearance clearance, Func<float3, bool> isStandable, List<float3> homes,
            List<RunProp> props, ref Pcg32 rng)
        {
            float3 up = b.Direction;
            float3 across = math.normalize(math.cross(up, b.Facing));
            float halfWidth = 0.5f * b.WidthM;
            bool floor = stance == PropStance.Floor;
            float r = floor ? FloorRadiusM : LeanRadiusM;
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
