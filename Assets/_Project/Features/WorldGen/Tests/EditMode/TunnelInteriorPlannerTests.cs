using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Planet;
using NUnit.Framework;
using Unity.Mathematics;

namespace Cosmimera.WorldGen.Tests
{
    public sealed class TunnelInteriorPlannerTests
    {
        [Test]
        public void BuildInterior_produces_connected_corridor_with_ores_and_bidirectional_exits()
        {
            var planet = new PlanetConfig(640f, float3.zero);
            TunnelConfig cfg = TunnelConfig.ForPlanet(planet);
            TunnelNetworkPlan net = TunnelConnectivityPlanner.Plan(planet, 777UL, cfg);
            Assert.That(net.Tunnels.Count, Is.GreaterThanOrEqualTo(1));

            TunnelPlan t = net.Tunnels[0];
            TunnelInteriorSpec a = TunnelInteriorPlanner.BuildInterior(t, 777UL);
            TunnelInteriorSpec b = TunnelInteriorPlanner.BuildInterior(t, 777UL);

            Assert.That(a.Corridor.Rooms.Count, Is.InRange(3, 5));
            Assert.That(a.Corridor.Rooms.Count, Is.EqualTo(b.Corridor.Rooms.Count));
            Assert.That(a.EntryRoomIndex, Is.EqualTo(0));
            Assert.That(a.ExitRoomIndex, Is.EqualTo(a.Corridor.Rooms.Count - 1));
            Assert.That(a.OreLocalOffsets.Count, Is.InRange(1, 2));
            Assert.That(a.WildLocalOffsets.Count, Is.InRange(0, 1));

            // Build RoomDungeonGeometry and PlanetWalls to verify full compatibility with P3-07 interior geometry & walls.
            RoomDungeonGeometry geom = RoomDungeonGeometry.Build(a.Corridor, planet.Radius, t.EntryPortal.UnitDirection);
            Assert.That(geom.Dungeon.Rooms.Count, Is.EqualTo(a.Corridor.Rooms.Count));
            PlanetWalls walls = geom.BuildWalls(planet);
            Assert.That(walls, Is.Not.Null);

            // Surface exit direction lies 4 m outward from the portal mouth along -InwardTangent.
            float3 exitA = TunnelInteriorPlanner.ComputeSurfaceExitDirection(t.EntryPortal, planet.Radius);
            float3 exitB = TunnelInteriorPlanner.ComputeSurfaceExitDirection(t.ExitPortal, planet.Radius);
            float distA = TunnelConnectivityPlanner.ComputeSurfaceArcMeters(t.EntryPortal.UnitDirection, exitA, planet.Radius);
            float distB = TunnelConnectivityPlanner.ComputeSurfaceArcMeters(t.ExitPortal.UnitDirection, exitB, planet.Radius);
            Assert.That(distA, Is.EqualTo(TunnelInteriorPlanner.SurfaceExitOffsetM).Within(0.05f));
            Assert.That(distB, Is.EqualTo(TunnelInteriorPlanner.SurfaceExitOffsetM).Within(0.05f));

            Assert.That(TunnelInteriorPlanner.MaxTunnelsForPlanetSize(PlanetSize.Asteroid), Is.EqualTo(0));
            Assert.That(TunnelInteriorPlanner.MaxTunnelsForPlanetSize(PlanetSize.Moon), Is.EqualTo(1));
            Assert.That(TunnelInteriorPlanner.MaxTunnelsForPlanetSize(PlanetSize.Planet), Is.EqualTo(2));
            Assert.That(TunnelInteriorPlanner.MaxTunnelsForPlanetSize(PlanetSize.Supergiant), Is.EqualTo(3));

            Assert.Throws<ContractException>(() => TunnelInteriorPlanner.ComputeSurfaceExitDirection(t.EntryPortal, 0f));
        }
    }
}
