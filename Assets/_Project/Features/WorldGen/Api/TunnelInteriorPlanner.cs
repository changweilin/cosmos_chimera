using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.GameData;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>
    /// Deterministic interior layout of a subterranean tunnel (P3-16): 3–5 cell single-line or gently bent corridor
    /// reusing <see cref="RoomDungeon"/> (cell width 18 m, no boss/guard lock), with 1–2 ore vein spots and 0–1 wild pack spot.
    /// </summary>
    /// <remarks>Pre: built by <see cref="TunnelInteriorPlanner"/>. Post: immutable. Side effects: none.</remarks>
    public sealed class TunnelInteriorSpec
    {
        internal TunnelInteriorSpec(
            int tunnelId,
            RoomDungeon corridor,
            int entryRoomIndex,
            int exitRoomIndex,
            float2[] oreLocalOffsets,
            float2[] wildLocalOffsets)
        {
            TunnelId = tunnelId;
            Corridor = corridor;
            EntryRoomIndex = entryRoomIndex;
            ExitRoomIndex = exitRoomIndex;
            OreLocalOffsets = Array.AsReadOnly(oreLocalOffsets);
            WildLocalOffsets = Array.AsReadOnly(wildLocalOffsets);
        }

        /// <summary>Owning tunnel ID matching <see cref="TunnelPlan.TunnelId"/>.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int TunnelId { get; }

        /// <summary>Corridor room-grid compatible with <see cref="RoomDungeonGeometry.Build"/> (18 m cells, cave mood).</summary>
        /// <remarks>Pre: none. Post: non-null; 3..5 rooms; entry and exit connected without dead ends. Side effects: none.</remarks>
        public RoomDungeon Corridor { get; }

        /// <summary>Room index corresponding to <see cref="TunnelPlan.EntryPortal"/> (portal A).</summary>
        /// <remarks>Pre: none. Post: == 0. Side effects: none.</remarks>
        public int EntryRoomIndex { get; }

        /// <summary>Room index corresponding to <see cref="TunnelPlan.ExitPortal"/> (portal B).</summary>
        /// <remarks>Pre: none. Post: == Corridor.Rooms.Count - 1. Side effects: none.</remarks>
        public int ExitRoomIndex { get; }

        /// <summary>Local room-plane positions (meters) of 1–2 destructible ore veins inside the corridor.</summary>
        /// <remarks>Pre: none. Post: Count in 1..2. Side effects: none.</remarks>
        public IReadOnlyList<float2> OreLocalOffsets { get; }

        /// <summary>Local room-plane positions (meters) of 0–1 cave wild creature pack spawns inside the corridor.</summary>
        /// <remarks>Pre: none. Post: Count in 0..1. Side effects: none.</remarks>
        public IReadOnlyList<float2> WildLocalOffsets { get; }
    }

    /// <summary>
    /// Pure C# rules for subterranean tunnel interior corridors, portal exits, and planet-size caps (P3-16).
    /// REQ: docs/design/settlement-structures.md#隧道.
    /// </summary>
    /// <remarks>Pre: none. Post: deterministic, zero UnityEngine dependency. Side effects: none.</remarks>
    public static class TunnelInteriorPlanner
    {
        /// <summary>Surface exit clearance outside a tunnel mouth (meters; settlement-structures.md#隧道).</summary>
        /// <remarks>Pre: none. Post: constant == 4f. Side effects: none.</remarks>
        public const float SurfaceExitOffsetM = 4f;

        /// <summary>Dedicated PCG32 stream ID ("TINT") for tunnel interior layouts.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const ulong StreamId = 0x54494E54UL;

        /// <summary>Maximum tunnel count allowed for a planet of <paramref name="size"/> (settlement-structures.md#隧道).</summary>
        /// <remarks>
        /// Pre: size defined.
        /// Post: Asteroid -&gt; 0, Moon -&gt; 1, Planet -&gt; 2, Supergiant -&gt; 3.
        /// Side effects: none.
        /// </remarks>
        public static int MaxTunnelsForPlanetSize(PlanetSize size) => size switch
        {
            PlanetSize.Asteroid => 0,
            PlanetSize.Moon => 1,
            PlanetSize.Planet => 2,
            PlanetSize.Supergiant => 3,
            _ => 1,
        };

        /// <summary>Whether <paramref name="terrainId"/> is a preferred mountain/canyon landform for tunnel mouths.</summary>
        /// <remarks>Pre: terrainId may be null. Post: pure. Side effects: none.</remarks>
        public static bool IsPreferredTunnelTerrain(string terrainId) =>
            terrainId is "mountain" or "granite_domes" or "slate_cliffs" or "canyon" or "rift_valley";

        /// <summary>Computes the surface unit direction <paramref name="offsetM"/> outside <paramref name="portal"/>.</summary>
        /// <remarks>
        /// Pre: planetRadius &gt; 0; offsetM &gt;= 0.
        /// Post: unit direction moved along -portal.InwardTangent (outward from the tunnel mouth).
        /// Side effects: none.
        /// </remarks>
        public static float3 ComputeSurfaceExitDirection(in TunnelPortal portal, float planetRadius, float offsetM = SurfaceExitOffsetM)
        {
            Contract.Requires(planetRadius > 0f && math.isfinite(planetRadius), "planetRadius must be finite and > 0");
            Contract.Requires(offsetM >= 0f && math.isfinite(offsetM), "offsetM must be finite and >= 0");
            float3 outward = -portal.InwardTangent;
            float angle = offsetM / planetRadius;
            return math.normalize(portal.UnitDirection * math.cos(angle) + outward * math.sin(angle));
        }

        /// <summary>Builds a 3–5 cell single-line or gently bent interior corridor for <paramref name="tunnel"/>.</summary>
        /// <remarks>
        /// Pre: tunnel.IsConnected; seed any value.
        /// Post: corridor has 3..5 rooms connected A..B with zero dead ends, 1..2 ore spots, 0..1 wild pack spot.
        /// Side effects: allocates TunnelInteriorSpec.
        /// </remarks>
        public static TunnelInteriorSpec BuildInterior(in TunnelPlan tunnel, ulong seed)
        {
            Contract.Requires(tunnel.IsConnected, "tunnel must be connected");

            var rng = new Pcg32(seed ^ unchecked((ulong)(tunnel.TunnelId + 1) * 0x9E3779B97F4A7C15UL), StreamId);
            int cellCount = 3 + (int)rng.NextUInt(3); // 3..5 cells
            bool bent = cellCount >= 4 && rng.NextUInt(2) == 1;
            int bendAt = bent ? cellCount / 2 : -1;

            // Lay out cells from (0,0) moving East (+x), optionally turning North (+y) at bendAt for a gentle bend.
            var coords = new int2[cellCount];
            int cx = 0;
            int cy = 0;
            int maxX = 0;
            int maxY = 0;
            for (int i = 0; i < cellCount; i++)
            {
                coords[i] = new int2(cx, cy);
                if (cx > maxX) maxX = cx;
                if (cy > maxY) maxY = cy;
                if (bent && i >= bendAt)
                {
                    cy++;
                }
                else
                {
                    cx++;
                }
            }

            int width = maxX + 1;
            int height = maxY + 1;
            var cellToRoom = new int[width * height];
            for (int i = 0; i < cellToRoom.Length; i++) cellToRoom[i] = -1;

            var rooms = new DungeonRoom[cellCount];
            for (int i = 0; i < cellCount; i++)
            {
                int doors = 0;
                if (i > 0) doors |= DirectionBit(coords[i], coords[i - 1]);
                if (i + 1 < cellCount) doors |= DirectionBit(coords[i], coords[i + 1]);

                RoomShape shape = ClassifyShape(doors, out int rot);
                DungeonRoomRole role = i == 0 ? DungeonRoomRole.Entrance : DungeonRoomRole.Normal;
                string moduleId = $"cave_tunnel_{i}";
                rooms[i] = new DungeonRoom(coords[i].x, coords[i].y, role, doors, shape, rot, moduleId, Array.Empty<string>());
                cellToRoom[coords[i].y * width + coords[i].x] = i;
            }

            // Reuse the indoor room-dungeon grid style so RoomDungeonGeometry.BuildWalls satisfies ring/corridor contracts.
            RoomGridStyle style = AdvancedTerrains.IndoorGridStyle;

            // Entrance = 0 (Portal A); guard = cellCount - 2 and boss = cellCount - 1 are distinct adjacent rooms
            // so RoomDungeonGeometry builds a valid non-degenerate wall/gate ring (no boss or lock is spawned).
            var corridor = new RoomDungeon("cave", width, height, rooms, cellToRoom, 0, cellCount - 2, cellCount - 1, style);

            // Compute room-center offsets in RoomDungeonGeometry's local plane (centered on entrance cell (0,0)).
            float cellM = style.CellSizeM;
            int oreCount = 1 + (int)rng.NextUInt(2); // 1..2 ore veins
            var ores = new float2[oreCount];
            for (int o = 0; o < oreCount; o++)
            {
                int roomIdx = math.clamp(1 + o, 1, cellCount - 2);
                float2 center = new float2(coords[roomIdx].x * cellM, coords[roomIdx].y * cellM);
                float side = (o % 2 == 0 ? 1f : -1f) * (cellM * 0.22f);
                ores[o] = center + new float2(0f, side);
            }

            // 0..1 wild cave creature pack placed in the middle room.
            bool hasWild = rng.NextUInt(100) < 65;
            float2[] wilds;
            if (hasWild)
            {
                int midRoom = cellCount / 2;
                wilds = new[] { new float2(coords[midRoom].x * cellM, coords[midRoom].y * cellM) };
            }
            else
            {
                wilds = Array.Empty<float2>();
            }

            return new TunnelInteriorSpec(tunnel.TunnelId, corridor, 0, cellCount - 1, ores, wilds);
        }

        private static int DirectionBit(int2 from, int2 to)
        {
            int dx = to.x - from.x;
            int dy = to.y - from.y;
            if (dy > 0) return RoomDungeon.North;
            if (dx > 0) return RoomDungeon.East;
            if (dy < 0) return RoomDungeon.South;
            return RoomDungeon.West;
        }

        private static RoomShape ClassifyShape(int doors, out int rotation)
        {
            if (doors == RoomDungeon.North) { rotation = 0; return RoomShape.DeadEnd; }
            if (doors == RoomDungeon.East) { rotation = 1; return RoomShape.DeadEnd; }
            if (doors == RoomDungeon.South) { rotation = 2; return RoomShape.DeadEnd; }
            if (doors == RoomDungeon.West) { rotation = 3; return RoomShape.DeadEnd; }

            if (doors == (RoomDungeon.North | RoomDungeon.South)) { rotation = 0; return RoomShape.Straight; }
            if (doors == (RoomDungeon.East | RoomDungeon.West)) { rotation = 1; return RoomShape.Straight; }

            if (doors == (RoomDungeon.North | RoomDungeon.East)) { rotation = 0; return RoomShape.Corner; }
            if (doors == (RoomDungeon.East | RoomDungeon.South)) { rotation = 1; return RoomShape.Corner; }
            if (doors == (RoomDungeon.South | RoomDungeon.West)) { rotation = 2; return RoomShape.Corner; }
            if (doors == (RoomDungeon.West | RoomDungeon.North)) { rotation = 3; return RoomShape.Corner; }

            rotation = 0;
            return RoomShape.Cross;
        }
    }
}
