using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>
    /// Answers "is this ground free of roads and buildings?" for a <see cref="RunLayout"/>, so scatter and other
    /// decoration keep off paved and built ground.
    /// REQ: docs/design/planet-world.md#道路與建築 (P3-11: 散佈避開道路／建築).
    /// </summary>
    /// <remarks>
    /// Pure function of (planet radius, layout, margin): every client gets the same answer for the same direction, so
    /// scatter stays reproducible in co-op. Distances are straight-line in metres to straight road segments: a ≤ 8 m
    /// segment sags ≤ 3 cm below the sphere at R ≥ 320 m, which moves a lateral distance of ≥ 1 m by under a millimetre.
    /// Pre: constructed via public factory/constructor with valid arguments. Post: maintains instance invariants across member calls. Side effects: mutates instance state only where documented per method.
    /// </remarks>
    public sealed class LayoutClearance
    {
        private readonly struct Segment
        {
            public readonly float3 A;
            public readonly float3 B;
            public readonly float HalfWidthM;

            public Segment(float3 a, float3 b, float halfWidthM)
            {
                A = a;
                B = b;
                HalfWidthM = halfWidthM;
            }
        }

        private readonly struct Footprint
        {
            public readonly float3 Center;
            public readonly float3 Facing;
            public readonly float3 Across;
            public readonly float HalfWidthM;
            public readonly float HalfDepthM;

            public Footprint(float3 center, float3 facing, float3 across, float halfWidthM, float halfDepthM)
            {
                Center = center;
                Facing = facing;
                Across = across;
                HalfWidthM = halfWidthM;
                HalfDepthM = halfDepthM;
            }
        }

        // Per-road bounding cap (centre direction + chord radius in metres) for an early reject: a query only walks the
        // segments of roads that can reach it.
        private readonly float3[] _roadCenters;
        private readonly float[] _roadReachM;
        private readonly int[] _roadFirst;
        private readonly (int start, int end, float3 center, float reachM)[] _roadGroups;
        private readonly Segment[] _segments;
        private readonly Footprint[] _buildings;
        private readonly int[] _buildingSettlement;
        private readonly bool[] _buildingOnSurface;
        private readonly float3[] _settlementCenters;
        private readonly float[] _settlementRadiiM;
        private readonly float[] _settlementBuildingReachM;
        private readonly int[] _settlementBuildingStart;
        private readonly int[] _settlementBuildingIndices;
        private readonly int[] _orphanBuildingIndices;
        private readonly bool[] _settlementIsSurface;
        private readonly float _radius;
        private readonly float _marginM;

        // Wall segments are grouped by settlement in RunLayout order; one bounding cap per walled settlement.
        private readonly Segment[] _walls;
        private readonly int[] _wallFirst;
        private readonly float3[] _wallCenters;
        private readonly float[] _wallReachM;
        private bool[] _removed;
        private readonly RunCropField[] _cropFields;

        /// <summary>Extra clearance beyond <see cref="SettlementPlanner.WallClearM"/> so the settlement apron encloses its wall ring (m).</summary>
        /// <remarks>Pre: none. Post: constant &gt; 0. Side effects: none.</remarks>
        public const float SettlementApronExtraM = 0.5f;

        /// <summary>Clearance ring added around the farthest building corner of an inhabited settlement (m), linked to <see cref="SettlementPlanner.WallClearM"/>.</summary>
        /// <remarks>Pre: none. Post: constant equals SettlementPlanner.WallClearM + SettlementApronExtraM (&gt; WallClearM). Side effects: none.</remarks>
        public const float SettlementApronM = SettlementPlanner.WallClearM + SettlementApronExtraM;

        /// <summary>Minimum bounding radius of a non-empty inhabited settlement (m).</summary>
        /// <remarks>Pre: none. Post: constant &gt; 0. Side effects: none.</remarks>
        public const float MinSettlementRadiusM = 12f;

        /// <summary>True when <paramref name="kind"/> is an inhabited settlement (城內); false for Ruins and Lair.</summary>
        /// <remarks>Pre: none. Post: true iff kind is Tribe, Town, City, CityState or Village. Side effects: none.</remarks>
        public static bool IsInhabited(SettlementKind kind) =>
            kind != SettlementKind.Ruins && kind != SettlementKind.Lair;

        /// <summary>Indexes <paramref name="layout"/> on <paramref name="planet"/> with a clearance of <paramref name="marginM"/>.</summary>
        /// <remarks>
        /// Pre: planet valid and the one the layout was generated for; layout non-null; marginM finite and ≥ 0.
        /// Post: IsClear answers for this layout and margin. Side effects: allocates.
        /// </remarks>
        public LayoutClearance(in PlanetConfig planet, RunLayout layout, float marginM)
        {
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(layout != null, "layout must not be null");
            Contract.Requires(math.isfinite(marginM) && marginM >= 0f, "marginM must be finite and >= 0");
            _radius = planet.Radius;
            _marginM = marginM;

            int roads = layout.Roads.Count;
            _roadCenters = new float3[roads];
            _roadReachM = new float[roads];
            _roadFirst = new int[roads + 1];
            var segments = new List<Segment>();
            var groups = new List<(int, int, float3, float)>();
            for (int r = 0; r < roads; r++)
            {
                RunRoad road = layout.Roads[r];
                _roadFirst[r] = groups.Count;
                int firstSegment = segments.Count;
                float3 sum = float3.zero;
                foreach (float3 p in road.Points)
                {
                    sum += p;
                }

                float3 center = math.normalize(sum);
                float reach = 0f;
                for (int i = 0; i < road.Points.Count; i++)
                {
                    reach = math.max(reach, math.distance(center, road.Points[i]) * _radius);
                    if (i + 1 < road.Points.Count)
                    {
                        segments.Add(new Segment(road.Points[i], road.Points[i + 1], road.WidthM * 0.5f));
                    }
                }

                _roadCenters[r] = center;
                _roadReachM[r] = reach + road.WidthM * 0.5f;
                // A whole road can span a hemisphere. Reject short runs of segments before
                // doing the exact chord test for every grass root inside that large cap.
                const int groupSize = 12;
                for (int start = firstSegment; start < segments.Count; start += groupSize)
                {
                    int end = math.min(start + groupSize, segments.Count);
                    float3 mid = segments[(start + end) / 2].A;
                    float radiusSq = math.distancesq(mid, segments[start].A);
                    for (int s = start; s < end; s++)
                        radiusSq = math.max(radiusSq, math.distancesq(mid, segments[s].B));
                    // A ball enclosing the endpoints contains their chords. Pad for float rounding.
                    float bound = (math.sqrt(radiusSq) + 16f * math.EPSILON) * _radius + road.WidthM * 0.5f;
                    groups.Add((start, end, mid, bound));
                }
            }

            _roadFirst[roads] = groups.Count;
            _roadGroups = groups.ToArray();
            _segments = segments.ToArray();

            _buildings = new Footprint[layout.Buildings.Count];
            _buildingSettlement = new int[layout.Buildings.Count];
            _buildingOnSurface = new bool[layout.Buildings.Count];
            for (int i = 0; i < _buildings.Length; i++)
            {
                RunBuilding b = layout.Buildings[i];
                float3 across = math.normalize(math.cross(b.Direction, b.Facing));
                _buildings[i] = new Footprint(b.Direction, b.Facing, across, b.WidthM * 0.5f, b.DepthM * 0.5f);
                _buildingSettlement[i] = b.Settlement;
                SettlementDomain dom = b.Settlement >= 0 && b.Settlement < layout.Settlements.Count
                    ? layout.Settlements[b.Settlement].Domain
                    : SettlementDomain.Land;
                _buildingOnSurface[i] = dom == SettlementDomain.Land || dom == SettlementDomain.Island;
            }

            _settlementCenters = new float3[layout.Settlements.Count];
            _settlementRadiiM = new float[layout.Settlements.Count];
            _settlementBuildingReachM = new float[layout.Settlements.Count];
            _settlementBuildingStart = new int[layout.Settlements.Count + 1];
            _settlementIsSurface = new bool[layout.Settlements.Count];
            var counts = new int[layout.Settlements.Count];
            int orphanCount = 0;
            for (int i = 0; i < _buildings.Length; i++)
            {
                int sIdx = _buildingSettlement[i];
                if (sIdx >= 0 && sIdx < layout.Settlements.Count)
                {
                    counts[sIdx]++;
                    float halfDiagM = math.sqrt(_buildings[i].HalfWidthM * _buildings[i].HalfWidthM +
                                                _buildings[i].HalfDepthM * _buildings[i].HalfDepthM);
                    float dM = math.distance(layout.Settlements[sIdx].Center, _buildings[i].Center) * _radius +
                               1.42f * halfDiagM + 0.01f;
                    if (dM > _settlementBuildingReachM[sIdx])
                    {
                        _settlementBuildingReachM[sIdx] = dM;
                    }
                }
                else
                {
                    orphanCount++;
                }
            }

            int totalOwned = 0;
            for (int s = 0; s < layout.Settlements.Count; s++)
            {
                _settlementBuildingStart[s] = totalOwned;
                totalOwned += counts[s];
                counts[s] = _settlementBuildingStart[s];
            }

            _settlementBuildingStart[layout.Settlements.Count] = totalOwned;
            _settlementBuildingIndices = new int[totalOwned];
            _orphanBuildingIndices = new int[orphanCount];
            int orphanCursor = 0;
            for (int i = 0; i < _buildings.Length; i++)
            {
                int sIdx = _buildingSettlement[i];
                if (sIdx >= 0 && sIdx < layout.Settlements.Count)
                {
                    _settlementBuildingIndices[counts[sIdx]++] = i;
                }
                else
                {
                    _orphanBuildingIndices[orphanCursor++] = i;
                }
            }

            for (int s = 0; s < layout.Settlements.Count; s++)
            {
                RunSettlement settlement = layout.Settlements[s];
                _settlementCenters[s] = settlement.Center;
                _settlementIsSurface[s] = settlement.Domain == SettlementDomain.Land || settlement.Domain == SettlementDomain.Island;
                if (!IsInhabited(settlement.Kind) || settlement.BuildingCount <= 0)
                {
                    continue;
                }

                float reachM = MinSettlementRadiusM;
                int end = settlement.FirstBuilding + settlement.BuildingCount;
                for (int b = settlement.FirstBuilding; b < end && b < layout.Buildings.Count; b++)
                {
                    RunBuilding building = layout.Buildings[b];
                    float distM = math.distance(settlement.Center, building.Direction) * _radius;
                    float halfDiagM = 0.5f * math.sqrt(building.WidthM * building.WidthM + building.DepthM * building.DepthM);
                    reachM = math.max(reachM, distM + halfDiagM + SettlementApronM);
                }

                _settlementRadiiM[s] = reachM;
            }

            _walls = new Segment[layout.Walls.Count];
            var firsts = new List<int>();
            var centers = new List<float3>();
            var reaches = new List<float>();
            for (int i = 0; i < _walls.Length; i++)
            {
                RunWall w = layout.Walls[i];
                _walls[i] = new Segment(w.A, w.B, 0.5f * w.ThicknessM);
                if (i == 0 || layout.Walls[i - 1].Settlement != w.Settlement)
                {
                    firsts.Add(i);
                    centers.Add(layout.Settlements[w.Settlement].Center);
                    reaches.Add(0f);
                }

                int c = centers.Count - 1;
                reaches[c] = math.max(reaches[c], math.distance(centers[c], w.B) * _radius + w.ThicknessM);
            }

            firsts.Add(_walls.Length);
            _wallFirst = firsts.ToArray();
            _wallCenters = centers.ToArray();
            _wallReachM = reaches.ToArray();
            _cropFields = new RunCropField[layout.CropFields.Count];
            for (int i = 0; i < _cropFields.Length; i++)
            {
                _cropFields[i] = layout.CropFields[i];
            }
        }

        /// <summary>True when <paramref name="direction"/> is farther than the margin from every road and building.</summary>
        /// <remarks>
        /// Pre: direction finite and non-zero (normalized internally).
        /// Post: false iff the point lies within (half road width + margin) of a road's centre line, inside a building
        ///       footprint grown by the margin on every side, or within (half wall thickness + margin) of a wall segment
        ///       (settlement-structures.md#城牆), or inside a crop field grown by the margin (planet-world.md#作物田).
        ///       Bridge vertices count as road (the deck still needs room).
        /// Side effects: none.
        /// </remarks>
        public bool IsClear(float3 direction)
        {
            Contract.Requires(math.all(math.isfinite(direction)) && math.lengthsq(direction) > 0f,
                "direction must be finite and non-zero");
            float3 p = math.normalize(direction);
            if (InsideBuilding(p, _marginM, false, surfaceOnly: true, filterSettlement: -1))
            {
                return false;
            }

            return !OnRoad(p, _marginM) && !OnWall(p, _marginM) && !OnCropField(p, _marginM);
        }

        /// <summary>True when <paramref name="direction"/> lies inside a crop field grown by <paramref name="marginM"/>.</summary>
        /// <remarks>
        /// Pre: direction finite and non-zero (normalized internally); marginM finite and ≥ 0.
        /// Post: independent of the constructor margin. Side effects: none.
        /// </remarks>
        public bool IsOnCropField(float3 direction, float marginM)
        {
            Contract.Requires(math.all(math.isfinite(direction)) && math.lengthsq(direction) > 0f,
                "direction must be finite and non-zero");
            Contract.Requires(math.isfinite(marginM) && marginM >= 0f, "marginM must be finite and >= 0");
            return OnCropField(math.normalize(direction), marginM);
        }

        /// <summary>True when the great-circle segment from <paramref name="from"/> to <paramref name="to"/> intersects any crop field grown by <paramref name="marginM"/>.</summary>
        /// <remarks>
        /// REQ: planet-world.md#作物田 (P3-21-O2): lets region walls and movement segments detect crop-field crossings deterministically.
        /// Pre: from and to finite and non-zero (normalized internally); marginM finite and &gt;= 0; stepM finite and &gt; 0.
        /// Post: true iff either endpoint or any sample along the great-circle arc every stepM metres lies inside a crop field grown by marginM; independent of constructor margin.
        /// Side effects: none.
        /// </remarks>
        public bool IsSegmentOnCropField(float3 from, float3 to, float marginM, float stepM = 1f)
        {
            Contract.Requires(math.all(math.isfinite(from)) && math.lengthsq(from) > 0f,
                "from must be finite and non-zero");
            Contract.Requires(math.all(math.isfinite(to)) && math.lengthsq(to) > 0f,
                "to must be finite and non-zero");
            Contract.Requires(math.isfinite(marginM) && marginM >= 0f, "marginM must be finite and >= 0");
            Contract.Requires(math.isfinite(stepM) && stepM > 0f, "stepM must be finite and > 0");
            if (_cropFields.Length == 0)
            {
                return false;
            }

            float3 a = math.normalize(from);
            float3 b = math.normalize(to);
            if (OnCropField(a, marginM) || OnCropField(b, marginM))
            {
                return true;
            }

            float angle = math.acos(math.clamp(math.dot(a, b), -1f, 1f));
            float arcM = angle * _radius;
            int steps = (int)math.ceil(arcM / stepM);
            if (steps <= 1)
            {
                return false;
            }

            for (int i = 1; i < steps; i++)
            {
                float t = (float)i / steps;
                float3 mid = math.lerp(a, b, t);
                if (math.lengthsq(mid) > 1e-12f && OnCropField(math.normalize(mid), marginM))
                {
                    return true;
                }
            }

            return false;
        }

        private bool OnCropField(float3 p, float marginM)
        {
            foreach (RunCropField f in _cropFields)
            {
                if (CropFields.Contains(f, p, _radius, marginM))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>True when <paramref name="direction"/> lies within (half wall thickness + <paramref name="marginM"/>) of a wall segment.</summary>
        /// <remarks>
        /// Pre: direction finite and non-zero (normalized internally); marginM finite and &gt;= 0.
        /// Post: independent of the constructor margin, roads, buildings, and crop fields.
        /// Side effects: none.
        /// </remarks>
        public bool IsOnWall(float3 direction, float marginM)
        {
            Contract.Requires(math.all(math.isfinite(direction)) && math.lengthsq(direction) > 0f,
                "direction must be finite and non-zero");
            Contract.Requires(math.isfinite(marginM) && marginM >= 0f, "marginM must be finite and >= 0");
            return OnWall(math.normalize(direction), marginM);
        }

        private bool OnWall(float3 p, float marginM)
        {
            for (int c = 0; c < _wallCenters.Length; c++)
            {
                if (math.distance(p, _wallCenters[c]) * _radius > _wallReachM[c] + marginM)
                {
                    continue;
                }

                for (int i = _wallFirst[c]; i < _wallFirst[c + 1]; i++)
                {
                    Segment w = _walls[i];
                    if (DistanceToSegment(p, w.A, w.B) * _radius <= w.HalfWidthM + marginM)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>True when <paramref name="direction"/> lies within (half road width + <paramref name="marginM"/>) of a road's centre line.</summary>
        /// <remarks>
        /// Pre: direction finite and non-zero (normalized internally); marginM finite and ≥ 0.
        /// Post: independent of the constructor margin and of buildings; bridge vertices count as road. Side effects: none.
        /// </remarks>
        public bool IsOnRoad(float3 direction, float marginM)
        {
            Contract.Requires(math.all(math.isfinite(direction)) && math.lengthsq(direction) > 0f,
                "direction must be finite and non-zero");
            Contract.Requires(math.isfinite(marginM) && marginM >= 0f, "marginM must be finite and >= 0");
            return OnRoad(math.normalize(direction), marginM);
        }

        private bool OnRoad(float3 p, float marginM)
        {
            for (int r = 0; r < _roadCenters.Length; r++)
            {
                if (math.distance(p, _roadCenters[r]) * _radius > _roadReachM[r] + marginM)
                {
                    continue;
                }

                for (int g = _roadFirst[r]; g < _roadFirst[r + 1]; g++)
                {
                    var group = _roadGroups[g];
                    if (math.distance(p, group.center) * _radius > group.reachM + marginM) continue;
                    for (int s = group.start; s < group.end; s++)
                    {
                        Segment seg = _segments[s];
                        if (DistanceToSegment(p, seg.A, seg.B) * _radius <= seg.HalfWidthM + marginM)
                            return true;
                    }
                }
            }

            return false;
        }

        /// <summary>True when <paramref name="direction"/> lies inside a surface building footprint grown by <paramref name="marginM"/>.</summary>
        /// <remarks>
        /// REQ: planet-world.md#道路與建築 (建築與角色、宙獸碰撞): a body of radius marginM centred here would overlap a wall.
        /// Pre: direction finite and non-zero (normalized internally); marginM finite and ≥ 0.
        /// Post: independent of the constructor margin and of roads; ignores airborne SkyIsland and underwater DeepSea settlements.
        /// Side effects: none.
        /// </remarks>
        public bool IsInsideBuilding(float3 direction, float marginM)
        {
            Contract.Requires(math.all(math.isfinite(direction)) && math.lengthsq(direction) > 0f,
                "direction must be finite and non-zero");
            Contract.Requires(math.isfinite(marginM) && marginM >= 0f, "marginM must be finite and >= 0");
            return InsideBuilding(math.normalize(direction), marginM, true, surfaceOnly: true, filterSettlement: -1);
        }

        /// <summary>True when <paramref name="direction"/> lies inside any building footprint belonging to <paramref name="settlementIndex"/>.</summary>
        /// <remarks>
        /// Pre: 0 &lt;= settlementIndex &lt; layout.Settlements.Count; direction finite and non-zero; marginM finite and &gt;= 0.
        /// Post: true iff direction overlaps an unremoved building owned by <paramref name="settlementIndex"/> (works across all domains).
        /// Side effects: none.
        /// </remarks>
        public bool IsInsideSettlementBuildings(int settlementIndex, float3 direction, float marginM)
        {
            Contract.Requires(settlementIndex >= 0 && settlementIndex < _settlementRadiiM.Length, "settlementIndex out of range");
            Contract.Requires(math.all(math.isfinite(direction)) && math.lengthsq(direction) > 0f,
                "direction must be finite and non-zero");
            Contract.Requires(math.isfinite(marginM) && marginM >= 0f, "marginM must be finite and >= 0");
            return InsideBuilding(math.normalize(direction), marginM, true, surfaceOnly: false, filterSettlement: settlementIndex);
        }

        /// <summary>Bounding radius (m) of settlement <paramref name="settlementIndex"/>, or 0 if uninhabited or empty.</summary>
        /// <remarks>
        /// Pre: 0 &lt;= settlementIndex &lt; layout.Settlements.Count.
        /// Post: 0 for Ruins, Lair or empty settlements; &gt;= MinSettlementRadiusM for inhabited settlements with buildings.
        /// Side effects: none.
        /// </remarks>
        public float SettlementRadiusM(int settlementIndex)
        {
            Contract.Requires(settlementIndex >= 0 && settlementIndex < _settlementRadiiM.Length, "settlementIndex out of range");
            return _settlementRadiiM[settlementIndex];
        }

        /// <summary>True when a body of radius <paramref name="marginM"/> at <paramref name="direction"/> overlaps any inhabited settlement.</summary>
        /// <remarks>
        /// REQ: docs/design/planet-world.md#道路與建築, docs/design/creature-ecology.md, docs/design/trainer-battles.md —
        /// wild creatures and trainers never spawn in or enter inhabited settlements.
        /// Pre: direction finite and non-zero (normalized internally); marginM finite and &gt;= 0.
        /// Post: true iff for some inhabited non-empty settlement s, distance(p, s.Center) * R &lt;= SettlementRadiusM(s) + marginM.
        /// Side effects: none.
        /// </remarks>
        public bool IsInsideSettlement(float3 direction, float marginM = 0f)
        {
            Contract.Requires(math.all(math.isfinite(direction)) && math.lengthsq(direction) > 0f,
                "direction must be finite and non-zero");
            Contract.Requires(math.isfinite(marginM) && marginM >= 0f, "marginM must be finite and >= 0");
            float3 p = math.normalize(direction);
            for (int s = 0; s < _settlementCenters.Length; s++)
            {
                float r = _settlementRadiiM[s];
                if (!_settlementIsSurface[s] || r <= 0f)
                {
                    continue;
                }

                if (math.dot(p, _settlementCenters[s]) > 0f &&
                    math.distance(p, _settlementCenters[s]) * _radius <= r + marginM)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>True when a body of radius <paramref name="bodyRadiusM"/> at <paramref name="direction"/> stays wholly inside settlement <paramref name="settlementIndex"/>.</summary>
        /// <remarks>
        /// REQ: docs/design/characters.md#路人-npc — settlement NPCs never wander outside their town.
        /// Pre: 0 &lt;= settlementIndex &lt; layout.Settlements.Count; direction finite and non-zero; bodyRadiusM finite and &gt;= 0.
        /// Post: true iff SettlementRadiusM(settlementIndex) &gt; 0 and distance(p, center) * R + bodyRadiusM &lt;= SettlementRadiusM(settlementIndex).
        /// Side effects: none.
        /// </remarks>
        public bool IsContainedInSettlement(int settlementIndex, float3 direction, float bodyRadiusM = 0f)
        {
            Contract.Requires(settlementIndex >= 0 && settlementIndex < _settlementRadiiM.Length, "settlementIndex out of range");
            Contract.Requires(math.all(math.isfinite(direction)) && math.lengthsq(direction) > 0f,
                "direction must be finite and non-zero");
            Contract.Requires(math.isfinite(bodyRadiusM) && bodyRadiusM >= 0f, "bodyRadiusM must be finite and >= 0");
            float r = _settlementRadiiM[settlementIndex];
            if (r <= 0f)
            {
                return false;
            }

            float3 p = math.normalize(direction);
            float3 center = _settlementCenters[settlementIndex];
            return math.dot(p, center) > 0f && math.distance(p, center) * _radius + bodyRadiusM <= r;
        }

        /// <summary>Stops building <paramref name="index"/> from blocking bodies (it was destroyed).</summary>
        /// <remarks>
        /// REQ: docs/design/destructibles.md#碰撞 — a destroyed building's footprint no longer blocks.
        /// Pre: 0 &lt;= index &lt; layout.Buildings.Count.
        /// Post: IsInsideBuilding ignores that footprint; IsClear is unchanged, because scatter placement reads it and
        ///       must not depend on what was destroyed (same seed → same scatter whenever a cell streams in).
        /// Side effects: mutates this index (idempotent).
        /// </remarks>
        public void RemoveBuilding(int index)
        {
            Contract.Requires(index >= 0 && index < _buildings.Length, "index out of range");
            _removed ??= new bool[_buildings.Length];
            _removed[index] = true;
        }

        private bool InsideBuilding(float3 p, float marginM, bool skipRemoved, bool surfaceOnly, int filterSettlement)
        {
            if (_buildings.Length == 0)
            {
                return false;
            }

            float marginChord = 2.01f * marginM;
            float invRadius = 1f / _radius;
            if (filterSettlement >= 0)
            {
                float reach = (_settlementBuildingReachM[filterSettlement] + marginChord) * invRadius;
                if (math.distancesq(p, _settlementCenters[filterSettlement]) > reach * reach)
                {
                    return false;
                }

                int start = _settlementBuildingStart[filterSettlement];
                int end = _settlementBuildingStart[filterSettlement + 1];
                for (int k = start; k < end; k++)
                {
                    if (HitsBuilding(_settlementBuildingIndices[k], p, marginM, skipRemoved, surfaceOnly))
                    {
                        return true;
                    }
                }

                return false;
            }

            for (int s = 0; s < _settlementCenters.Length; s++)
            {
                if (surfaceOnly && !_settlementIsSurface[s])
                {
                    continue;
                }

                int start = _settlementBuildingStart[s];
                int end = _settlementBuildingStart[s + 1];
                if (start == end)
                {
                    continue;
                }

                // Bounding chord cap around all buildings in s: avoids scanning distant towns across the globe.
                float reach = (_settlementBuildingReachM[s] + marginChord) * invRadius;
                if (math.distancesq(p, _settlementCenters[s]) > reach * reach)
                {
                    continue;
                }

                for (int k = start; k < end; k++)
                {
                    if (HitsBuilding(_settlementBuildingIndices[k], p, marginM, skipRemoved, surfaceOnly))
                    {
                        return true;
                    }
                }
            }

            for (int k = 0; k < _orphanBuildingIndices.Length; k++)
            {
                if (HitsBuilding(_orphanBuildingIndices[k], p, marginM, skipRemoved, surfaceOnly))
                {
                    return true;
                }
            }

            return false;
        }

        private bool HitsBuilding(int i, float3 p, float marginM, bool skipRemoved, bool surfaceOnly)
        {
            if (skipRemoved && _removed != null && _removed[i])
            {
                return false;
            }

            if (surfaceOnly && !_buildingOnSurface[i])
            {
                return false;
            }

            Footprint f = _buildings[i];
            float3 d = (p - f.Center) * _radius;
            // The tangent-plane test alone also accepts the antipode (p − c is radial there, with zero tangent
            // components), so the hemisphere check is required.
            return math.abs(math.dot(d, f.Facing)) <= f.HalfDepthM + marginM &&
                   math.abs(math.dot(d, f.Across)) <= f.HalfWidthM + marginM &&
                   math.dot(p, f.Center) > 0f;
        }

        private static float DistanceToSegment(float3 p, float3 a, float3 b)
        {
            float3 ab = b - a;
            float len2 = math.lengthsq(ab);
            float t = len2 > 0f ? math.saturate(math.dot(p - a, ab) / len2) : 0f;
            return math.distance(p, a + ab * t);
        }
    }
}
