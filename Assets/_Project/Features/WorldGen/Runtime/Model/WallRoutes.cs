using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>
    /// Leads a walker through a settlement's gate when its straight way crosses the wall ring.
    /// REQ: docs/design/settlement-structures.md#城牆 (宙獸移動要認得城門).
    /// </summary>
    /// <remarks>
    /// Steering is straight great-circle movement with sliding (tech-debt D0-E3); a ring is the one obstacle a slide
    /// cannot get round, so a follower outside would trail along it forever. Ruins are left out: their gaps are the way
    /// in. Broken segments are not tracked; the gates stay open whatever else falls.
    /// Pre: built from the layout of the run. Post: Via is pure for a given layout. Side effects: none.
    /// </remarks>
    public sealed class WallRoutes
    {
        /// <summary>How far before and past a gate the walker is aimed (m): the way through runs square to the wall.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const float ApproachM = 3f;

        private readonly float _radius;
        private readonly List<Ring> _rings = new List<Ring>();

        private sealed class Ring
        {
            public float3 Center;
            public float3 E1;
            public float3 E2;
            public float RadiusM;
            public readonly List<float3> Gates = new List<float3>();
        }

        /// <summary>Indexes the walled settlements of <paramref name="layout"/>.</summary>
        /// <remarks>
        /// Pre: planet valid and the one the layout was generated for; layout non-null.
        /// Post: one ring per walled settlement that is not a ruin and has at least one gate. Side effects: allocates.
        /// </remarks>
        public WallRoutes(in PlanetConfig planet, RunLayout layout)
        {
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(layout != null, "layout must not be null");
            _radius = planet.Radius;
            var bySettlement = new Dictionary<int, Ring>();
            foreach (RunWall w in layout.Walls)
            {
                if (w.Kind == WallKind.Ruin)
                {
                    continue;
                }

                if (!bySettlement.TryGetValue(w.Settlement, out Ring ring))
                {
                    float3 c = layout.Settlements[w.Settlement].Center;
                    float3 e1 = math.normalize(math.cross(c, math.abs(c.y) < 0.9f ? new float3(0f, 1f, 0f) : new float3(1f, 0f, 0f)));
                    ring = new Ring { Center = c, E1 = e1, E2 = math.cross(c, e1) };
                    bySettlement.Add(w.Settlement, ring);
                    _rings.Add(ring);
                }

                ring.RadiusM = math.max(ring.RadiusM, Arc(ring.Center, w.A));
            }

            foreach (RunGate g in layout.Gates)
            {
                if (bySettlement.TryGetValue(g.Settlement, out Ring ring))
                {
                    ring.Gates.Add(g.Direction);
                }
            }

            _rings.RemoveAll(r => r.Gates.Count == 0);
        }

        /// <summary>Where a walker at <paramref name="from"/> heading for <paramref name="to"/> should aim next.</summary>
        /// <remarks>
        /// Pre: from and to finite and non-zero (normalized internally).
        /// Post: normalized <paramref name="to"/> unless a ring is in the way. In a gate's passage (within ApproachM + 0.5 m
        ///       of it and ApproachM of the wall line) the aim is ApproachM + 1 m past the gate on to's side; with one end
        ///       inside and the other outside, ApproachM before the gate that keeps the way shortest, on from's side;
        ///       outside a ring whose straight line to the aim would cut across it, a point straight out to ApproachM + 1 m
        ///       beyond the wall when closer than ApproachM, else one swung at most half a radian round the ring toward the aim. Deterministic.
        /// Side effects: none.
        /// </remarks>
        public float3 Via(float3 from, float3 to)
        {
            Contract.Requires(math.all(math.isfinite(from)) && math.lengthsq(from) > 0f, "from must be finite and non-zero");
            Contract.Requires(math.all(math.isfinite(to)) && math.lengthsq(to) > 0f, "to must be finite and non-zero");
            from = math.normalize(from);
            to = math.normalize(to);
            foreach (Ring ring in _rings)
            {
                float df = Arc(ring.Center, from), dt = Arc(ring.Center, to);
                bool fromIn = df < ring.RadiusM, toIn = dt < ring.RadiusM;
                if (fromIn && toIn)
                {
                    continue;
                }

                // In a gate's passage: keep going through until clear of the wall band, whichever side counts now.
                if (math.abs(df - ring.RadiusM) < ApproachM)
                {
                    float3 nearest = Nearest(ring, from);
                    if (Arc(from, nearest) <= ApproachM + 0.5f)
                    {
                        // A metre past the band, so arriving at the aim also leaves the passage.
                        return math.normalize(nearest + Inward(ring, nearest) * ((toIn ? 1f : -1f) * (ApproachM + 1f) / _radius));
                    }
                }

                float3 aim = to;
                if (fromIn != toIn)
                {
                    float3 gate = ring.Gates[0];
                    float best = float.MaxValue;
                    foreach (float3 g in ring.Gates)
                    {
                        float cost = Arc(from, g) + Arc(g, to);
                        if (cost < best)
                        {
                            best = cost;
                            gate = g;
                        }
                    }

                    aim = math.normalize(gate + Inward(ring, gate) * ((fromIn ? 1f : -1f) * ApproachM / _radius));
                    if (fromIn)
                    {
                        // Inside a ring every straight line stays inside: head for the gate.
                        return aim;
                    }
                }

                if (ChordM(ring.Center, from, aim) < ring.RadiusM + ApproachM * 0.5f)
                {
                    // The aim is round the far side: a straight line would cut across the ring, so walk round it.
                    float at = Angle(ring, from), goal = Angle(ring, aim);
                    if (df < ring.RadiusM + ApproachM)
                    {
                        // Too close to swing round: any chord from here dips into the wall. Step straight out first.
                        return OnRing(ring, at, ring.RadiusM + ApproachM + 1f);
                    }

                    float turn = math.atan2(math.sin(goal - at), math.cos(goal - at));
                    float swing = math.sign(turn) * math.min(math.abs(turn), MaxSwingRad);
                    return OnRing(ring, at + swing, math.max(df, ring.RadiusM + ApproachM));
                }

                if (fromIn != toIn)
                {
                    return aim;
                }
            }

            return to;
        }

        private float3 Nearest(Ring ring, float3 p)
        {
            float3 best = ring.Gates[0];
            foreach (float3 g in ring.Gates)
            {
                if (Arc(p, g) < Arc(p, best)) best = g;
            }

            return best;
        }

        // Toward the centre along the great circle through the point.
        private static float3 Inward(Ring ring, float3 p) => math.normalize(ring.Center - p * math.dot(ring.Center, p));

        // A swing of half a radian on a circle keeps the chord's middle at cos(0.25) ≈ 97 % of the circle's radius: outside
        // the wall even on the smallest ring, with the approach margin.
        private const float MaxSwingRad = 0.5f;

        private static float Angle(Ring ring, float3 p) => math.atan2(math.dot(p, ring.E2), math.dot(p, ring.E1));

        private float3 OnRing(Ring ring, float angle, float distM)
        {
            float phi = distM / _radius;
            return math.normalize(ring.Center * math.cos(phi) +
                                  (ring.E1 * math.cos(angle) + ring.E2 * math.sin(angle)) * math.sin(phi));
        }

        // Closest approach (m) of the straight piece a–b to point c, measured on the chords: plenty for metre-scale rings.
        private float ChordM(float3 c, float3 a, float3 b)
        {
            float3 ab = b - a;
            float t = math.saturate(math.dot(c - a, ab) / math.max(math.lengthsq(ab), 1e-12f));
            return math.distance(c, a + ab * t) * _radius;
        }

        private float Arc(float3 a, float3 b) => _radius * math.atan2(math.length(math.cross(a, b)), math.dot(a, b));
    }
}
