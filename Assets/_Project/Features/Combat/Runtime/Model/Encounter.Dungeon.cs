using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;

namespace Cosmimera.Combat
{
    public sealed partial class Encounter
    {
        private readonly LabyrinthStateMachine _labyrinth = new LabyrinthStateMachine();
        private readonly Dictionary<float2, int> _supports = new Dictionary<float2, int>();
        private RoomDungeonGeometry _mineGeometry;
        private CaveDungeonStateMachine _mine;
        private bool _labyrinthLight;
        private bool _surfaceHitResolved;

        /// <summary>Supplies the active illumination utility for labyrinth detection.</summary>
        /// <remarks>Pre: none. Post: takes effect next tick. Side effects: updates light input.</remarks>
        public void SetLabyrinthLight(bool illuminated) => _labyrinthLight = illuminated;

        /// <summary>Locates the nearest audible threat for the silent footstep and vibration indicators.</summary>
        /// <remarks>Pre: none. Post: null outside the same chamber or sensing range. Side effects: none.</remarks>
        public float3? LabyrinthAmbush
        {
            get
            {
                if (_hazardRooms?.Dungeon.TerrainId != "labyrinth") return null;
                int room = _hazardRooms.RoomAt(Up(_playerCenter));
                if (room < 0) return null;
                float best = float.PositiveInfinity;
                float3? source = null;
                for (int i = 0; i < _units.Count; i++)
                {
                    EncounterUnit u = _units[i];
                    if (!u.IsActive || u.Side != EncounterSide.Wild || _hazardRooms.RoomAt(Up(u.Position)) != room) continue;
                    bool winding = u.WindupSlot != EncounterUnit.NoWindup;
                    if (!winding && !u.Engaged && !u.Provoked && !u.IsBoss && !u.IsTrialBoss) continue;
                    var noise = _labyrinth.EvaluateNoiseEvent(winding ? LabyrinthNoiseKind.HeavyAttack : LabyrinthNoiseKind.Run);
                    float distance = SurfaceDistanceM(u.Position, Up(_playerCenter));
                    if (!noise.HasDirectionalVisualCue || distance > noise.SensingRadiusM || distance >= best) continue;
                    best = distance;
                    source = u.Position;
                }
                return source;
            }
        }

        private int LabyrinthDetectionMm(float3 observer, float3 player, bool slow)
        {
            if (_hazardRooms?.Dungeon.TerrainId != "labyrinth") return 0;
            int room = _hazardRooms.RoomAt(Up(player));
            if (room < 0 || _hazardRooms.RoomAt(Up(observer)) != room) return 0;
            var light = _labyrinth.EvaluateLightExposure(_labyrinthLight ? LabyrinthLightLevel.Strong : LabyrinthLightLevel.Off);
            var noise = _labyrinth.EvaluateNoiseEvent(slow ? LabyrinthNoiseKind.Silent : LabyrinthNoiseKind.Run);
            return 1000 * math.max(light.EnemyDetectionRadiusM, noise.SensingRadiusM);
        }

        internal void DungeonImpact(int caster, float3 point, int damage, int maxHp, int resist, bool knockout,
            bool critical, long nowMs)
        {
            if (_surfaceHitResolved || _hazardRooms == null || damage <= 0 ||
                DamageModel.ClassifyImpact(damage, maxHp, resist, knockout, critical) < HitTier.Heavy) return;
            float3 dir = Up(point);
            int room = _hazardRooms.RoomAt(dir);
            if (room < 0) return;
            bool boss = caster >= 0 && caster < _units.Count && _units[caster].IsBoss;
            switch (_hazardRooms.Dungeon.TerrainId)
            {
                case "space":
                    if (room != _spaceRoom) return;
                    if (_cabin) _cabins[room].SetHullBreach(true);
                    else if (room == _hazardRooms.Dungeon.BossRoom && _supportLostAt < 0 &&
                        (boss || (caster >= 0 && caster < _units.Count && _units[caster].IsTrialBoss)))
                        _supportLostAt = nowMs;
                    else return;
                    break;
                case "volcano":
                    bool broke = _pulseLive && InsidePulse(point, 0f) && _lava?.TryBreakCrust(1, true) == true;
                    if (!boss && !broke) return;
                    if (boss) _pendingEruption = dir;
                    break;
                case "ice_cap":
                    if (!_pulseLive || !InsidePulse(point, 0f)) return;
                    _ice.ApplyLoad(1, 0, true);
                    break;
                case "rainforest":
                    if (!CutVine(room, point, false, nowMs)) return;
                    break;
                case "cave":
                    if (room == _hazardRooms.Dungeon.EntranceRoom) return;
                    if (!ExcavateVein(room, dir, nowMs) && !ImpactNearestSupport(room, dir, nowMs)) return;
                    break;
                case "labyrinth":
                    int reach = _labyrinth.EvaluateNoiseEvent(LabyrinthNoiseKind.HeavyAttack).SensingRadiusM;
                    for (int i = 0; i < _units.Count; i++)
                    {
                        EncounterUnit u = _units[i];
                        if (u.IsActive && u.Side == EncounterSide.Wild && _hazardRooms.RoomAt(Up(u.Position)) == room &&
                            SurfaceDistanceM(u.Position, dir) <= reach) u.Provoked = true;
                    }
                    break;
                case "deep_sea":
                    if (_pulseLive && InsidePulse(point, 0f) && nowMs < _pulseEnd)
                        _current.TriggerSiltCloud(room, nowMs, (int)(_pulseEnd - nowMs));
                    break;
                default:
                    return;
            }
            _surfaceHitResolved = true;
        }

        private RoomDungeonGeometry _forestGeometry;
        private RainforestDungeonStateMachine[] _crossings;

        /// <summary>Local resource shared by dressing, excavation and current warnings.</summary>
        /// <remarks>Pre: none. Post: identifies one source or an empty site. Side effects: none.</remarks>
        public enum RoomSource { None, Aquifer, Gas, Chimney }

        /// <summary>Maps room topology to its exposed resource without consuming generation RNG.</summary>
        /// <remarks>Pre: valid room in dungeon. Post: entrance always empty. Side effects: none.</remarks>
        public static RoomSource SourceFor(RoomDungeon dungeon, int room)
        {
            Contract.Requires(dungeon != null && room >= 0 && room < dungeon.Rooms.Count, "invalid source room");
            if (room == dungeon.EntranceRoom) return RoomSource.None;
            RoomShape shape = dungeon.Rooms[room].Shape;
            bool pocket = shape is RoomShape.DeadEnd or RoomShape.Corner;
            return dungeon.TerrainId switch
            {
                "cave" => pocket ? RoomSource.Gas : RoomSource.Aquifer,
                "deep_sea" when pocket => RoomSource.Chimney,
                _ => RoomSource.None
            };
        }

        /// <summary>Local centre of an optional room feature, inset from walls and the spawn point.</summary>
        /// <remarks>Pre: valid room in geometry. Post: unit direction. Side effects: none.</remarks>
        public static float3 RoomFeatureCenter(RoomDungeonGeometry geometry, int room)
        {
            Contract.Requires(geometry != null && room >= 0 && room < geometry.Dungeon.Rooms.Count, "invalid feature room");
            float inset = geometry.Dungeon.CellSizeM * 0.22f;
            float2 offset = new float2(0, inset);
            if (geometry.Dungeon.TerrainId != "rainforest")
            {
                // Face away from the canonical north door and rotate with the module.
                offset = new float2(-inset, -inset);
                for (int i = 0; i < geometry.Dungeon.Rooms[room].Rotation; i++)
                    offset = new float2(offset.y, -offset.x);
            }
            return geometry.LocalToDirection(geometry.RoomCenterLocal(room) + offset);
        }

        /// <summary>True after the optional central span has been severed.</summary>
        /// <remarks>Pre: none. Post: false outside initialized forest rooms. Side effects: none.</remarks>
        public bool VineCut(int room) => _hazardRooms != null && _hazardRooms == _forestGeometry &&
            room >= 0 && room < _crossings.Length && _crossings[room]?.GetBridgeState(0) == VineBridgeState.Cut;

        private bool CutVine(int room, float3 point, bool fire, long nowMs)
        {
            if (room < 0 || room == _hazardRooms.Dungeon.EntranceRoom || VineCut(room)) return false;
            float3 center = RoomFeatureCenter(_hazardRooms, room);
            if (SurfaceDistanceM(point, center) > DungeonPulseRadius) return false;
            if (_forestGeometry != _hazardRooms)
            {
                _forestGeometry = _hazardRooms;
                _crossings = new RainforestDungeonStateMachine[_hazardRooms.Dungeon.Rooms.Count];
            }
            // Both banks descend to the same open floor. Cutting the span never removes a ramp.
            bool rain = IsRainAt(center, nowMs);
            var bridge = _crossings[room] ??= new RainforestDungeonStateMachine(0, new[] { 0, 1, 2 },
                new[] { 1, 2 }, new[]
                {
                    new RainforestBridgeEdge(0, 1, 2, RainforestLayer.Trunk, true),
                    new RainforestBridgeEdge(1, 0, 1, RainforestLayer.RootSystem, false),
                    new RainforestBridgeEdge(2, 0, 2, RainforestLayer.RootSystem, false)
                }, rain, 0);
            bridge.SetRainState(rain, rain ? (int)(PlayerBodyRadiusM * 10) : 0);
            if (fire && !bridge.TryIgniteBridge(0)) return false;
            return bridge.TryCutBridge(0);
        }

        private EncounterUnit _perchedBoss;
        private float3 _leapFrom;

        private void StepCanopy(long nowMs)
        {
            if (_passageTo >= 0 || _pulseLive || _hazardRooms.Dungeon.TerrainId != "rainforest") return;
            if (VineCut(_pulseRoom))
            {
                LandFromCanopy(nowMs, true);
                return;
            }
            float3 canopy = RoomFeatureCenter(_hazardRooms, _pulseRoom);
            if (_perchedBoss == null)
            {
                for (int i = 0; i < _units.Count; i++)
                {
                    EncounterUnit u = _units[i];
                    if (!u.IsActive || !u.IsBoss || u.IsStaggered(nowMs) || _hazardRooms.RoomAt(Up(u.Position)) != _pulseRoom ||
                        _surface.IsBlocked(canopy, u.BodyRadiusM)) continue;
                    _perchedBoss = u;
                    _leapFrom = Up(u.Position);
                    break;
                }
            }
            if (_perchedBoss == null) return;
            float t = math.saturate(1f - (_pulseStart - nowMs) / (float)_pulseLead);
            float3 dir = math.normalize(math.lerp(_leapFrom, canopy, math.saturate(t * 2f)));
            _perchedBoss.Position = GroundPoint(dir, _perchedBoss.BodyRadiusM + DungeonPulseRadius * math.sin(math.PI * t) * 2f);
        }

        private void LandFromCanopy(long nowMs, bool vulnerable)
        {
            EncounterUnit boss = _perchedBoss;
            _perchedBoss = null;
            if (boss == null || !boss.IsActive) return;
            Place(boss, _leapFrom);
            if (vulnerable && !boss.IsStaggered(nowMs)) Stagger(boss, NoSource, nowMs);
        }

        private float3? _oreGate;
        private int _gateSupport = -1;
        private bool _gasBlast;
        private int _fallingSupport = -1;

        /// <summary>Optional mine passage blocked by a destructible support until the rockfall.</summary>
        /// <remarks>Pre: none. Post: null if there is no loop or it was opened. Side effects: none.</remarks>
        public float3? OreGate => _hazardRooms == _mineGeometry && _oreGate.HasValue &&
            !_mine.IsShortcutUnlocked(_gateSupport) ? _oreGate : null;

        private void PrepareMine(RoomDungeonGeometry g)
        {
            if (g?.Dungeon.TerrainId != "cave" || _mineGeometry == g) return;
            _mineGeometry = g;
            _supports.Clear();
            _oreGate = null;
            _gateSupport = -1;
            var d = g.Dungeon;
            var pillars = new List<CavePillarNode>();
            // Reserve only a loop edge. The spanning route remains open even with the boss door locked.
            for (int room = 0; room < d.Rooms.Count && !_oreGate.HasValue; room++)
            {
                if (room == d.EntranceRoom || room == d.GuardRoom || room == d.BossRoom) continue;
                for (int side = RoomDungeon.North; side <= RoomDungeon.East; side <<= 1)
                {
                    int other = d.Neighbour(room, side);
                    if (other < 0 || other == d.EntranceRoom || other == d.GuardRoom || other == d.BossRoom) continue;
                    float2 mid = (g.RoomCenterLocal(room) + g.RoomCenterLocal(other)) * 0.5f;
                    float3 gate = g.LocalToDirection(mid);
                    if (!g.TryRoute(room, other, true, null, out _, doorBlocked:
                        dir => math.distance(gate, dir) * g.Radius <= d.Style.DoorInnerM + RoomDungeonGeometry.DoorRampM)) continue;
                    _oreGate = gate;
                    _gateSupport = pillars.Count;
                    _supports.Add(mid, _gateSupport);
                    pillars.Add(new CavePillarNode(_gateSupport, _gateSupport, false));
                    break;
                }
            }
            foreach (var wall in g.WallRuns)
            {
                for (int end = 0; end < 2; end++)
                {
                    float2 local = end == 0 ? wall.From : wall.To;
                    if (_supports.ContainsKey(local)) continue;
                    _supports.Add(local, pillars.Count);
                    pillars.Add(new CavePillarNode(pillars.Count, -1, false));
                }
            }
            var cells = new CaveCellConfig[d.Rooms.Count];
            for (int room = 0; room < cells.Length; room++)
            {
                RoomSource source = SourceFor(d, room);
                // Only the recessed pocket floods. The through floor and entrance stay dry.
                bool ventilated = d.Rooms[room].Shape != RoomShape.DeadEnd;
                cells[room] = new CaveCellConfig(room, source == RoomSource.Aquifer ? -1 : 0,
                    source == RoomSource.Gas, ventilated, 1000);
            }
            _mine = new CaveDungeonStateMachine(pillars, cells);
        }

        private bool ExcavateVein(int room, float3 dir, long nowMs)
        {
            float3 site = RoomFeatureCenter(_hazardRooms, room);
            if (math.distance(dir, site) * _planet.Radius > DungeonPulseRadius) return false;
            if (SourceFor(_hazardRooms.Dungeon, room) == RoomSource.Gas)
                return _mine.AccumulateGas(room, 1000);
            if (!_mine.TryExcavateAndSeep(room, true)) return false;
            _chemistry.TrySpawnPuddle(_planet, site, DungeonPulseRadius, nowMs + 15000);
            return true;
        }

        private bool ImpactNearestSupport(int room, float3 dir, long nowMs)
        {
            float best = RoomDungeonGeometry.WallHalfWidthM + DungeonPulseRadius;
            int nearest = -1;
            foreach (var pair in _supports)
            {
                float distance = math.distance(dir, _hazardRooms.LocalToDirection(pair.Key)) * _planet.Radius;
                if (distance >= best) continue;
                best = distance;
                nearest = pair.Value;
            }
            if (OreGate.HasValue && math.distance(dir, OreGate.Value) * _planet.Radius <=
                _hazardRooms.Dungeon.Style.DoorInnerM + RoomDungeonGeometry.DoorRampM + DungeonPulseRadius)
                nearest = _gateSupport;
            if (nearest < 0) return false;
            CavePillarState state = _mine.GetPillarState(nearest);
            if (state == CavePillarState.Collapsed) return false;
            if (state == CavePillarState.Cracked)
            {
                if (_pulseRoom >= 0) return false;
                float3 site = dir;
                if (_surface.IsBlocked(site, DungeonPulseRadius))
                {
                    float3 toward = _hazardRooms.RoomCenter(room);
                    site = Offset(dir, Tangent(dir, toward), DungeonPulseRadius);
                    if (_hazardRooms.RoomAt(site) != room) return false;
                }
                WarnDungeonRoom(room, site, nowMs, QuakeSchedule.BombWarningMs, _balance.Stagger.DurationMs, _dungeonSize);
                if (_pulseRoom != room) return false;
                _fallingSupport = nearest;
                return true;
            }
            return _mine.ApplyPillarImpact(nearest, true);
        }

        private int _passageTo = -1;
        private Func<float3, bool> _passageBlocked;

        /// <summary>Ground radius of the warned area including the width of a moving partition.</summary>
        /// <remarks>Pre: none. Post: positive metres. Side effects: none.</remarks>
        public float DungeonWarningRadius =>
            (_grid != null && !_grid.IsNodeGrounded(MetalNode) && !_grid.IsNodeHazardous(PoolNode)) ||
            (_line != null && !_liquid.IsElectrified) ? DungeonPulseRadius * 0.5f :
            _passageTo < 0 || _passageTo == _pulseRoom ? DungeonPulseRadius :
            _hazardRooms.Dungeon.Style.DoorInnerM + RoomDungeonGeometry.DoorRampM;

        /// <summary>Location of a temporarily closed passage for physics and follower collision.</summary>
        /// <remarks>Pre: none. Post: null during warning or while open. Side effects: none.</remarks>
        public float3? ClosedPassage => _pulseLive && _passageTo >= 0 ? _pulseDirection : null;

        private bool PassageBlocked(float3 dir) =>
            math.distance(dir, _pulseDirection) * _planet.Radius <= DungeonWarningRadius || ActiveDoorBlocked(dir);

        private bool SelectBypass(int room, long nowMs)
        {
            RoomDungeon d = _hazardRooms.Dungeon;
            if (room == d.GuardRoom || room == d.BossRoom) return false;
            // Labyrinth has zero loop doors. Move a partition within the chamber and leave the door axes open.
            if (d.TerrainId == "labyrinth")
            {
                float sign = _labyrinth.EvaluateWallShift(nowMs).ActiveConfigIndex == 0 ? -1f : 1f;
                float2 center = _hazardRooms.RoomCenterLocal(room);
                float2 shift = new float2(sign, -sign) * (DungeonPulseRadius * 0.5f);
                _pulseDirection = _hazardRooms.LocalToDirection(center + shift);
                if (_surface.IsBlocked(_pulseDirection, DungeonPulseRadius)) return false;
                _passageTo = room;
                return true;
            }
            _passageBlocked ??= PassageBlocked;
            int start = (int)((nowMs / QuakeSchedule.SlotMs) % 4);
            for (int i = 0; i < 4; i++)
            {
                int side = 1 << ((i + start) % 4);
                int next = d.Neighbour(room, side);
                if (next < 0 || next == d.EntranceRoom || next == d.GuardRoom || next == d.BossRoom) continue;
                // Only ordinary, single-cell neighbours. Never use the centre of a multi-cell arena as a door.
                float2 middle = (_hazardRooms.RoomCenterLocal(room) + _hazardRooms.RoomCenterLocal(next)) * 0.5f;
                _pulseDirection = _hazardRooms.LocalToDirection(middle);
                _passageTo = next;
                if (_hazardRooms.TryRoute(room, next, _arenaSealed, null, out _, doorBlocked: _passageBlocked)) return true;
                _passageTo = -1;
            }
            return false;
        }

        private bool PassageClear(float3 player)
        {
            if (SurfaceDistanceM(player, _pulseDirection) <= DungeonWarningRadius + PlayerBodyRadiusM) return false;
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (u.IsActive && SurfaceDistanceM(u.Position, _pulseDirection) <= DungeonWarningRadius + u.BodyRadiusM)
                    return false;
            }
            if (_pulseRoom != _passageTo)
                return _hazardRooms.TryRoute(_pulseRoom, _passageTo, _arenaSealed, null, out _, doorBlocked: _passageBlocked);

            // A clear annulus keeps all incoming corridors connected even in a tree layout.
            PlanetFrame frame = PlanetFrame.FromUp(_pulseDirection);
            float radius = DungeonWarningRadius + PlayerBodyRadiusM * 1.5f;
            for (int i = 0; i < 32; i++)
            {
                float angle = i * (math.PI / 16f);
                float3 dir = Offset(_pulseDirection, frame.East * math.cos(angle) + frame.North * math.sin(angle), radius);
                if (_hazardRooms.RoomAt(dir) != _pulseRoom || _surface.IsBlocked(dir, PlayerBodyRadiusM) ||
                    ActiveDoorBlocked(dir)) return false;
            }
            return true;
        }

        private float3? _pendingEruption;
        private PlanetSize _dungeonSize;
        private int _pulseRoom = -1;

        /// <summary>Reachable footing outside a crater or ice hazard, in world coordinates.</summary>
        /// <remarks>Pre: none. Post: absent if no safe path is known. Side effects: none.</remarks>
        public float3? DungeonRefuge { get; private set; }

        private AttackArea PulseArea() =>
            new AttackArea(new VolcanicBomb(_pulseDirection, _pulseDirection, _pulseStart), _pulseStart, _pulseEnd,
                _grid != null || _line != null ? DungeonWarningRadius : DungeonPulseRadius);
        private long _pulseStart, _pulseEnd;
        private int _pulseLead;
        private float3 _pulseDirection;
        private bool _pulseLive;
        private bool _bombImpact;
        private long _restrainedUntil;
        private LaboratoryStateMachine _line;
        private readonly LaboratoryStateMachine _labSupply = new LaboratoryStateMachine();
        private bool _pressCaughtPlayer;
        private bool[] _pressCaught = Array.Empty<bool>();
        private LabLiquidTileResult _liquid;

        /// <summary>Position of the iron cover pulled clear by the powered crane.</summary>
        /// <remarks>Pre: none. Post: null outside a line cycle. Side effects: none.</remarks>
        public float3? LaboratoryCover { get; private set; }

        private void MoveIronCover(float3 player, int dtMs)
        {
            float3 center = _hazardRooms.RoomCenter(_pulseRoom);
            float3 start = LaboratoryCover ?? math.normalize(center + RoomFeatureCenter(_hazardRooms, _pulseRoom));
            float3 dir = start;
            if (_pulseLive)
            {
                float3 away = math.normalizesafe(start - center);
                float step = _line.EvaluateMagneticPullMmPerSec(true) * dtMs * 0.000001f;
                dir = math.normalize(start + away * (step / _planet.Radius));
            }
            // Keep the whole cover inside the cell, clear of wall thickness and door axes.
            const float clearance = LaboratoryCoverRadius;
            float limit = _hazardRooms.Dungeon.CellSizeM * 0.5f - RoomDungeonGeometry.WallHalfWidthM - clearance;
            if (math.distance(center, dir) * _planet.Radius > limit) return;
            if (!LaboratoryCover.HasValue && _surface.IsBlocked(dir, clearance)) return;
            if (_hazardRooms.RoomAt(dir) != _pulseRoom || NearFlowExit(_pulseRoom, dir, clearance) ||
                math.distance(dir, _pulseDirection) * _planet.Radius <= DungeonPulseRadius + clearance ||
                SurfaceDistanceM(player, dir) <= clearance + PlayerBodyRadiusM) return;
            for (int i = 0; i < _units.Count; i++)
                if (_units[i].IsActive && SurfaceDistanceM(_units[i].Position, dir) <= clearance + _units[i].BodyRadiusM) return;
            LaboratoryCover = dir;
        }

        /// <summary>Collision and display radius of the lab's movable cover.</summary>
        /// <remarks>Pre: none. Post: metres. Side effects: none.</remarks>
        public const float LaboratoryCoverRadius = DungeonPulseRadius * 0.5f;

        private TowerCircuitStateMachine _circuit;
        private TowerCircuitSnapshot _grid;
        private const int MetalNode = 1, PoolNode = 2, GroundNode = 3, RelayNode = 4;

        /// <summary>Current tower warning, including the shield relay and grounded nodes.</summary>
        /// <remarks>Pre: none. Post: null outside a tower cycle. Side effects: none.</remarks>
        public TowerCircuitSnapshot TowerWarning => _grid;

        /// <summary>Whether the lab has switched to the manual exit.</summary>
        /// <remarks>Pre: none. Post: resets on exit. Side effects: none.</remarks>
        public bool LaboratoryOffline => !_labSupply.LightsOn;

        /// <summary>Whether the manual release replaces the powered lab door.</summary>
        /// <remarks>Pre: none. Post: false when the motor is powered. Side effects: none.</remarks>
        public bool ManualLabExit => !_labSupply.ElectricDoorsPowered && _labSupply.EmergencyManualExitOpen;

        /// <summary>Whether the pool is connected to the active tower discharge.</summary>
        /// <remarks>Pre: none. Post: false when isolated, grounded or outside the tower. Side effects: none.</remarks>
        public bool TowerPoolLive => _grid?.IsNodeHazardous(PoolNode) == true;

        /// <summary>Operates the lab breaker or reroutes a pending tower discharge.</summary>
        /// <remarks>Pre: nonnegative time. Post: false outside supported rooms or after discharge.
        /// Side effects: stops the line or restarts the full warning on circuit change.</remarks>
        public bool SwitchDungeonPower(long nowMs)
        {
            Contract.Requires(nowMs >= 0, "invalid switch time");
            if (_hazardRooms?.Dungeon.TerrainId == "laboratory")
            {
                if (_labSupply.PowerOn)
                {
                    _labSupply.SetPower(false);
                    ClearDungeonPulse();
                }
                else _labSupply.Restart(nowMs);
                return true;
            }
            if (_grid == null || _pulseLive || nowMs >= _pulseStart || nowMs < _pulseStart - _pulseLead) return false;
            if (_grid.IsNodeGrounded(MetalNode))
            {
                _circuit.SetNodeClosed(GroundNode, false);
                _grid = _circuit.SetNodeClosed(PoolNode, false);
            }
            else if (!_grid.IsNodeHazardous(PoolNode))
            {
                _circuit.SetNodeClosed(PoolNode, true);
                _grid = _circuit.SetNodeClosed(RelayNode, true);
            }
            else
            {
                _circuit.SetNodeClosed(RelayNode, false);
                _grid = _circuit.SetNodeClosed(GroundNode, true);
            }
            _pulseEnd += nowMs + _pulseLead - _pulseStart;
            _pulseStart = nowMs + _pulseLead;
            return true;
        }

        private void StartCircuit()
        {
            _circuit = new TowerCircuitStateMachine(new[]
            {
                new TowerCircuitNode(0, TowerNodeKind.PowerSource),
                new TowerCircuitNode(MetalNode, TowerNodeKind.Conductor),
                new TowerCircuitNode(PoolNode, TowerNodeKind.WaterPool),
                new TowerCircuitNode(GroundNode, TowerNodeKind.GroundSwitch, false),
                new TowerCircuitNode(RelayNode, TowerNodeKind.BossShieldRelay, false)
            }, new[]
            {
                new TowerCircuitEdge(0, MetalNode), new TowerCircuitEdge(MetalNode, PoolNode),
                new TowerCircuitEdge(MetalNode, GroundNode), new TowerCircuitEdge(PoolNode, RelayNode)
            });
            _grid = _circuit.Recompute();
        }

        private void Discharge(bool hitPlayer, int selected, bool grace, long nowMs)
        {
            if (_grid != null && !_circuit.CanDischarge(_grid, MetalNode)) return;
            if (hitPlayer)
            {
                int resist = selected >= 0 ? _units[selected].Combatant.EffectiveResistPercent(Element.Thunder, nowMs) :
                    _playerCombatant?.EffectiveResistPercent(Element.Thunder, nowMs) ?? 0;
                ShockPlayer(nowMs, resist);
            }
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (!u.IsActive || _hazardRooms.RoomAt(Up(u.Position)) != _pulseRoom) continue;
                if (_grid?.IsBossShieldOverloaded == true && u.Side == EncounterSide.Wild && (u.IsBoss || u.IsTrialBoss))
                    AddStance(u, NoSource, _balance.Block.CapacityHp(u.Combatant.MaxHp), nowMs);
                if ((hitPlayer && i == selected) || (grace && u.Side == EncounterSide.Player) ||
                    DodgesPulse(u, nowMs) || !InsidePulse(u.Position, u.BodyRadiusM)) continue;
                ShockUnit(u, nowMs);
            }
        }

        /// <summary>Whether the player is temporarily pinned by the room mechanism.</summary>
        /// <remarks>Pre: none. Post: false after release or exit. Side effects: none.</remarks>
        public bool IsDungeonRestrained => _restrainedUntil > 0 && _lastTickMs < _restrainedUntil;

        private VolcanoDungeonStateMachine _lava;
        private IceCapDungeonStateMachine _ice;
        private DeepSeaDungeonStateMachine _current;
        private bool[] _onIce = Array.Empty<bool>();
        private bool _playerOnIce;

        /// <summary>Vertical direction indicated before and during a deep sea current.</summary>
        /// <remarks>Pre: none. Post: zero outside the current cycle. Side effects: none.</remarks>
        public int DungeonDepthCue => _current?.SampleCurrentField(IntVec3.Zero).DepthCueSign ?? 0;

        /// <summary>Radial current applied to the swimmer in metres per second.</summary>
        /// <remarks>Pre: none. Post: zero outside live flow or during grace. Side effects: none.</remarks>
        public float DungeonVerticalFlow { get; private set; }

        /// <summary>Whether the current player is inside disturbed seabed sediment.</summary>
        /// <remarks>Pre: none. Post: false outside the silt zone or after expiry. Side effects: none.</remarks>
        public bool InDungeonSilt => _pulseLive && _current != null &&
            _current.IsSiltCloudActive(_pulseRoom, _lastTickMs) && InsidePulse(_playerCenter, 0f);

        /// <summary>Current load-bearing surface under the ice warning, including cracks and repairs.</summary>
        /// <remarks>Pre: none. Post: null before activation and outside the ice room. Side effects: none.</remarks>
        public IceTileState? DungeonIce => _pulseLive ? _ice?.GetTileState(1) : null;

        /// <summary>Returns the airborne crater bomb until it lands or the player leaves.</summary>
        /// <remarks>Pre: none. Post: null unless a bomb is being telegraphed. Side effects: none.</remarks>
        public VolcanicBomb? CraterBomb => _bombImpact && !_pulseLive
            ? new VolcanicBomb(_hazardRooms.RoomCenter(_pulseRoom), _pulseDirection, _pulseStart) : null;

        /// <summary>Ground footprint of the current room warning, in metres.</summary>
        /// <remarks>Pre: none. Post: matches the escape check. Side effects: none.</remarks>
        public const float DungeonPulseRadius = QuakeSchedule.BombRadiusM;

        /// <summary>Snapshot of an active dungeon hazard warning for authoritative replication (P3-63).</summary>
        /// <remarks>Pre: populated by <see cref="TryGetActiveDungeonWarning"/>. Post: immutable value. Side effects: none.</remarks>
        public readonly struct DungeonWarningSnapshot
        {
            /// <summary>Creates a dungeon warning snapshot.</summary>
            /// <remarks>
            /// Pre: room &gt;= 0; direction unit; radiusM &gt; 0; leadMs &gt; 0; startMs &gt;= 0; endMs &gt;= startMs; depthCueSign in -1..1.
            /// Post: fields copied immutably.
            /// Side effects: none.
            /// </remarks>
            public DungeonWarningSnapshot(
                int room,
                float3 direction,
                float radiusM,
                int leadMs,
                long startMs,
                long endMs,
                bool isSafe,
                int depthCueSign,
                float3? refugeDirection)
            {
                Room = room;
                Direction = direction;
                RadiusM = radiusM;
                LeadMs = leadMs;
                StartMs = startMs;
                EndMs = endMs;
                IsSafe = isSafe;
                DepthCueSign = depthCueSign;
                RefugeDirection = refugeDirection;
            }

            /// <summary>Zero-based room index containing the active warning.</summary>
            /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
            public int Room { get; }

            /// <summary>Unit-sphere direction of the warning center.</summary>
            /// <remarks>Pre: none. Post: unit vector. Side effects: none.</remarks>
            public float3 Direction { get; }

            /// <summary>Ground footprint radius in meters.</summary>
            /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
            public float RadiusM { get; }

            /// <summary>Telegraph lead duration in milliseconds.</summary>
            /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
            public int LeadMs { get; }

            /// <summary>Simulation timestamp when the warning triggers (ms).</summary>
            /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
            public long StartMs { get; }

            /// <summary>Simulation timestamp when the hazard ends (ms).</summary>
            /// <remarks>Pre: none. Post: &gt;= StartMs. Side effects: none.</remarks>
            public long EndMs { get; }

            /// <summary>True when the warned area is currently neutralized/safe.</summary>
            /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
            public bool IsSafe { get; }

            /// <summary>Vertical depth cue sign (-1 down, 0 none, +1 up).</summary>
            /// <remarks>Pre: none. Post: in -1..1. Side effects: none.</remarks>
            public int DepthCueSign { get; }

            /// <summary>Optional unit-sphere direction to the nearest reachable safe refuge.</summary>
            /// <remarks>Pre: none. Post: null when unavailable. Side effects: none.</remarks>
            public float3? RefugeDirection { get; }
        }

        /// <summary>Provides the current active dungeon warning snapshot for multiplayer replication (P3-63).</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns false when no room warning is active; otherwise populates warning with exact timing, safe flag, depth cue, and refuge.
        /// Side effects: none.
        /// </remarks>
        public bool TryGetActiveDungeonWarning(out DungeonWarningSnapshot warning)
        {
            warning = default;
            if (_pulseRoom < 0)
            {
                return false;
            }

            bool safe = _grid?.IsNodeGrounded(MetalNode) == true || _pulseLive &&
                (_lava?.GetZoneState(1) == VolcanoTileState.CoolingCrust ||
                 _ice?.GetTileState(1).IsPatchedByIce == true);
            float3? refugeDir = DungeonRefuge.HasValue ? Up(DungeonRefuge.Value) : (float3?)null;
            warning = new DungeonWarningSnapshot(
                _pulseRoom,
                _pulseDirection,
                DungeonWarningRadius,
                _pulseLead,
                _pulseStart,
                _pulseEnd,
                safe,
                DungeonDepthCue,
                refugeDir);
            return true;
        }

        /// <summary>Provides the current warning or active surface to the pooled ground indicator.</summary>
        /// <remarks>Pre: none. Post: false outside the cycle, otherwise progress in [0,1]. Side effects: none.</remarks>
        public bool TryDungeonPulse(out float3 center, out float progress, out bool safe)
        {
            center = default;
            progress = 0;
            safe = false;
            if (_pulseRoom < 0) return false;
            center = GroundPoint(_pulseDirection, 0f);
            progress = math.saturate(1f - (_pulseStart - _lastTickMs) / (float)_pulseLead);
            safe = _grid?.IsNodeGrounded(MetalNode) == true || _pulseLive && (_lava?.GetZoneState(1) == VolcanoTileState.CoolingCrust ||
                _ice?.GetTileState(1).IsPatchedByIce == true);
            return true;
        }

        /// <summary>Starts a full warning at the current target when the authority enters a new telegraph phase.</summary>
        /// <remarks>Pre: registered room, unit target in room, positive durations and nonnegative time.
        /// Post: ignores overlapping cycles and protected entrances. Side effects: arms one room hazard.</remarks>
        public void WarnDungeonRoom(int room, float3 target, long nowMs, int leadMs, int durationMs, PlanetSize size)
        {
            Contract.Requires(_hazardRooms != null && room >= 0 && room < _hazardRooms.Dungeon.Rooms.Count, "invalid room");
            Contract.Requires(math.abs(math.lengthsq(target) - 1f) < 0.001f && _hazardRooms.RoomAt(target) == room, "invalid target");
            Contract.Requires(nowMs >= 0 && leadMs > 0 && durationMs > 0, "invalid warning time");
            RoomDungeon d = _hazardRooms.Dungeon;
            if (_pulseRoom >= 0 || (room == d.EntranceRoom && !d.IsCrater) ||
                (room == d.BossRoom && _arenaSealed) ||
                (d.TerrainId != "temple" && _surface.IsBlocked(target, DungeonPulseRadius))) return;

            switch (d.TerrainId)
            {
                case "temple":
                    var optics = TempleAt(room);
                    optics.Lead = leadMs;
                    optics.End = nowMs + leadMs + durationMs;
                    optics.Project(nowMs);
                    return;
                case "volcano":
                    if (size >= PlanetSize.Planet)
                    {
                        var spec = new HazardCycleSpec("lava", "volcano", "rim", HazardEventChannel.DirectHit,
                            0, 0, leadMs, durationMs, 0, 0, QuakeSchedule.LavaPermillePerS, 0, 2, true);
                        _lava = new VolcanoDungeonStateMachine(_quakeSeed, spec, new[]
                        {
                            new VolcanoZoneNode(0, true, 2), new VolcanoZoneNode(1, false, 1)
                        });
                    }
                    if (size == PlanetSize.Supergiant && leadMs == QuakeSchedule.BombWarningMs)
                    {
                        _bombImpact = true;
                    }
                    break;
                case "ice_cap":
                    bool sea = _surface.IsSea(target);
                    long cycle = nowMs / (leadMs + (long)durationMs);
                    var tile = cycle % 2 != 0 ? (sea ? IceTileKind.DriftingFloe : IceTileKind.IceFissure) :
                        cycle % 4 == 0 ? IceTileKind.SnowBridge : IceTileKind.ThinIce;
                    _ice = new IceCapDungeonStateMachine(sea ? IceCapDomain.SeaIceShelf : IceCapDomain.LandIceCap,
                        new[]
                        {
                            new IceTileConfig(0, IceTileKind.ThickIce, 1, 1, 1, true),
                            new IceTileConfig(1, tile, 2, 4, 2, false)
                        });
                    Array.Clear(_onIce, 0, _onIce.Length);
                    _playerOnIce = false;
                    break;
                case "tower":
                    StartCircuit();
                    break;
                case "laboratory":
                    if (!_labSupply.PowerOn) return;
                    _pressCaughtPlayer = false;
                    Array.Clear(_pressCaught, 0, _pressCaught.Length);
                    _line = new LaboratoryStateMachine(0, leadMs, durationMs, 0);
                    // Dead ends have an isolated coolant tray. Through-lines share a conductive return.
                    _liquid = _line.EvaluateLiquidTile(isCoolant: true,
                        isConductive: d.Rooms[room].Shape != RoomShape.DeadEnd, adjacentToEnergizedGrid: true);
                    break;
                case "cave":
                    break;
                case "labyrinth":
                    if (!SelectBypass(room, nowMs)) return;
                    target = _pulseDirection;
                    break;
                case "rainforest":
                    if (IsRainAt(target, nowMs) && SelectBypass(room, nowMs)) target = _pulseDirection;
                    break;
                case "deep_sea":
                    if (NearFlowExit(room, target, DungeonPulseRadius)) return;
                    float3 vent = RoomFeatureCenter(_hazardRooms, room);
                    bool heated = SourceFor(d, room) == RoomSource.Chimney &&
                        math.distance(target, vent) * _planet.Radius <= DungeonPulseRadius;
                    if (heated)
                    {
                        if (NearFlowExit(room, vent, DungeonPulseRadius) || _surface.IsBlocked(vent, DungeonPulseRadius)) return;
                        target = vent;
                    }
                    int extent = (int)(DungeonPulseRadius * 10);
                    // A countercurrent carries swimmers towards the middle of the water column.
                    int vertical = _planet.Altitude(_playerCenter) > DungeonPulseRadius ? -1000 : 1000;
                    _current = new DeepSeaDungeonStateMachine(new[]
                    {
                        new DeepSeaCurrentZone(room, -extent, extent, 0, (int)(RoomDungeonGeometry.WallHeightM * 10), -extent, extent,
                            new IntVec3(1000, heated ? 1000 : vertical, 0), heated, heated, false, false, 1000)
                    });
                    break;
                default:
                    return;
            }

            _dungeonSize = size;
            _pulseRoom = room;
            _pulseDirection = target;
            _pulseLead = leadMs;
            _pulseStart = nowMs + leadMs;
            _pulseEnd = _pulseStart + durationMs;
        }

        private void ClearDungeonPulse()
        {
            LandFromCanopy(_lastTickMs, false);
            DungeonRefuge = null;
            _gasBlast = false;
            _fallingSupport = -1;
            _pulseRoom = -1;
            _passageTo = -1;
            _pulseLive = false;
            _restrainedUntil = 0;
            _line = null;
            LaboratoryCover = null;
            _grid = null;
            _circuit = null;
            _bombImpact = false;
            _ice = null;
            _lava = null;
            _current = null;
            DungeonVerticalFlow = 0f;
        }

        private bool InsidePulse(float3 position, float radius)
        {
            return _pulseRoom >= 0 && _hazardRooms.RoomAt(Up(position)) == _pulseRoom &&
                SurfaceDistanceM(position, _pulseDirection) <= DungeonWarningRadius + radius;
        }

        internal void AffectDungeonSurface(Element element, in HitVolume volume, float3 anchor, float3 forward, long nowMs)
        {
            if (volume.Kind == HitVolumeKind.Caster || volume.Kind == HitVolumeKind.Ally) return;
            if (Optics?.Controls.cover is float3 cover &&
                MoveGeometry.Overlaps(volume, _planet, anchor, forward, GroundPoint(cover, Optics.Radius), Optics.Radius))
            {
                Optics.Broken = true;
                Optics.Grid.SetCell(TempleRoom.Cover, default);
                if (nowMs < Optics.End) Optics.Project(nowMs);
            }
            if (element == Element.Fire && _pulseRoom < 0 && _hazardRooms?.Dungeon.TerrainId == "cave")
            {
                int room = _hazardRooms.RoomAt(Up(anchor));
                if (room < 0 || SourceFor(_hazardRooms.Dungeon, room) != RoomSource.Gas) return;
                float3 site = RoomFeatureCenter(_hazardRooms, room);
                if (!MoveGeometry.Overlaps(volume, _planet, anchor, forward, GroundPoint(site, 0f), DungeonPulseRadius)) return;
                if (_arenaSealed && room == _hazardRooms.Dungeon.BossRoom || _surface.IsBlocked(site, DungeonPulseRadius)) return;
                if (!_mine.TryIgniteGas(room)) return;
                WarnDungeonRoom(room, site, nowMs, QuakeSchedule.BombWarningMs, _balance.Stagger.DurationMs, _dungeonSize);
                _gasBlast = true;
                return;
            }
            if (element == Element.Fire && _hazardRooms?.Dungeon.TerrainId == "rainforest")
            {
                int room = _hazardRooms.RoomAt(Up(anchor));
                if (room >= 0)
                {
                    var vine = GroundPoint(RoomFeatureCenter(_hazardRooms, room), DungeonPulseRadius * 0.5f);
                    if (MoveGeometry.Overlaps(volume, _planet, anchor, forward, vine, DungeonPulseRadius * 0.5f)) CutVine(room, vine, true, nowMs);
                }
            }
            if (!_pulseLive || nowMs >= _pulseEnd ||
                !MoveGeometry.Overlaps(volume, _planet, anchor, forward, GroundPoint(_pulseDirection, 0f), DungeonPulseRadius)) return;
            if (element == Element.Fire) _ice?.ApplyFireToBridge(1);
            if (element == Element.Ice) _ice?.ApplyIcePatch(1);
            if (element == Element.Water || element == Element.Ice)
            {
                if (_lava?.TryCoolLavaToCrust(1, nowMs - _pulseStart + _pulseLead, (int)(_pulseEnd - nowMs)) == true)
                    RegisterSteamCloud(GroundPoint(_pulseDirection, 0f), nowMs);
            }
            if (element == Element.Earth) _current?.TriggerSiltCloud(_pulseRoom, nowMs, (int)(_pulseEnd - nowMs));
        }

        private void StepDungeonPulse(long previousMs, long nowMs, int dtMs, float3 player)
        {
            if (_pulseRoom < 0 && !_pendingEruption.HasValue) return;
            int here = _hazardRooms.RoomAt(Up(player));
            if (nowMs >= _pulseEnd || here < 0 || (here != _pulseRoom && here != _passageTo))
                ClearDungeonPulse();
            if (_pendingEruption.HasValue && (here < 0 || here != _hazardRooms.RoomAt(_pendingEruption.Value)))
                _pendingEruption = null;
            if (_pulseRoom < 0 && _pendingEruption.HasValue)
            {
                float3 target = _pendingEruption.Value;
                _pendingEruption = null;
                WarnDungeonRoom(here, target, nowMs, QuakeSchedule.ForeshockMs, QuakeSchedule.SlotMs * 2, _dungeonSize);
            }
            if (_pulseRoom < 0) return;

            if (_ice != null || _hazardRooms.Dungeon.IsCrater)
            {
                CollectAttacks(PulseArea(), null);
                DungeonRefuge = FindFooting(player, PlayerBodyRadiusM);
            }
            if (_line != null) MoveIronCover(player, dtMs);
            if (_grid?.IsNodeGrounded(MetalNode) == true)
            {
                _pulseLive = nowMs >= _pulseStart;
                return;
            }
            if (nowMs < _pulseStart)
            {
                StepCanopy(nowMs);
                return;
            }
            bool first = !_pulseLive;
            LandFromCanopy(nowMs, true);
            if (first)
            {
                var area = PulseArea();
                if ((_passageTo >= 0 && !PassageClear(player)) || !PartyCanEscape(area, _pulseLead))
                {
                    _pulseEnd += nowMs + _pulseLead - _pulseStart;
                    _pulseStart = nowMs + _pulseLead;
                    return;
                }
                _pulseLive = true;
                if (_fallingSupport >= 0) _mine.ApplyPillarImpact(_fallingSupport, true);
            }
            if (_passageTo >= 0) return;
            if (first) _lava?.Advance(nowMs - _pulseStart + _pulseLead);
            bool grace = nowMs < _terrainGraceUntilMs;
            bool hitPlayer = !grace && _player != null && !_player.IsDowned && !_player.IsInvulnerable(nowMs) &&
                InsidePulse(player, PlayerBodyRadiusM);
            int selected = SelectedPlayerUnitId();
            string terrain = _hazardRooms.Dungeon.TerrainId;
            if (terrain == "volcano" || _gasBlast)
            {
                bool burn = _lava?.GetZoneState(1) == VolcanoTileState.ActiveLava &&
                    (nowMs - _pulseStart) / QuakeSchedule.SlotMs > (previousMs - _pulseStart) / QuakeSchedule.SlotMs;
                if (!first && !burn) return;
                if (first && _bombImpact)
                {
                    var bomb = new VolcanicBomb(_hazardRooms.RoomCenter(_pulseRoom), _pulseDirection, nowMs);
                    LandBomb(bomb, nowMs, true);
                    _landedBombs.Add(bomb);
                    return;
                }
                int damage = _gasBlast ? GeothermalRules.GasBlastDamagePermille : first ? QuakeSchedule.CrackPermille : QuakeSchedule.LavaPermillePerS;
                if (hitPlayer) ScorchPlayer(damage, nowMs);
                for (int i = 0; i < _units.Count; i++)
                {
                    EncounterUnit u = _units[i];
                    if (!u.IsActive || DodgesPulse(u, nowMs) || (grace && u.Side == EncounterSide.Player) || (hitPlayer && i == selected) ||
                        !InsidePulse(u.Position, u.BodyRadiusM)) continue;
                    int dealt = u.Combatant.ReceiveEnvironmentDamage(Element.Fire, damage, nowMs);
                    ScorchEvents(u, dealt, nowMs);
                }
                return;
            }
            if (first && (_grid != null || _line != null && _liquid.IsElectrified))
                Discharge(hitPlayer, selected, grace, nowMs);
            if (_grid != null) return;
            if (_line != null && _player?.IsDowned == true) hitPlayer = false;
            bool press = _line?.EvaluatePressPhase(nowMs - _pulseStart + _pulseLead) == Wave2CyclePhase.Trigger;
            bool trap = first && (terrain == "rainforest" || terrain == "cave");
            bool crushedPlayer = press && !_pressCaughtPlayer &&
                SurfaceDistanceM(player, _pulseDirection) <= DungeonPulseRadius * 0.5f + PlayerBodyRadiusM;
            if (press && _pressCaught.Length < _units.Count) Array.Resize(ref _pressCaught, _units.Count);
            // Root nets can be crossed from above along the buttress road.
            if (terrain == "rainforest" && _planet.Altitude(player) - _surface.GroundAltitude(Up(player)) > PlayerBodyRadiusM)
                hitPlayer = false;
            if ((trap || crushedPlayer) && hitPlayer)
            {
                _pressCaughtPlayer = crushedPlayer;
                _restrainedUntil = Math.Min(_pulseEnd, nowMs + _balance.Stagger.DurationMs);
            }
            if (_current != null)
                DungeonVerticalFlow = hitPlayer ? SampleFlow(player).Y * 0.001f : 0f;
            int driftDm = 0;
            if (_ice != null)
            {
                if (_ice.GetTileState(1).Kind == IceTileKind.DriftingFloe)
                {
                    driftDm = (int)((nowMs - _pulseStart) / 100) - _ice.GetFloeDriftOffsetDm(1);
                    _ice.TryDriftFloe(1, driftDm);
                }
                if (_onIce.Length < _units.Count) Array.Resize(ref _onIce, _units.Count);
                if (hitPlayer && !_playerOnIce) _ice.ApplyLoad(1, 1, false);
                _playerOnIce = hitPlayer;
            }
            bool moving = _current != null || press || driftDm > 0;
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                bool inside = u.IsActive && !DodgesPulse(u, nowMs) && !(grace && u.Side == EncounterSide.Player) && InsidePulse(u.Position, u.BodyRadiusM);
                if (_ice != null)
                {
                    if (inside && !_onIce[i]) _ice.ApplyLoad(1, math.max(1, (int)math.ceil(u.BodyRadiusM / PlayerBodyRadiusM)), false);
                    _onIce[i] = inside;
                }
                if (!inside) continue;
                bool crushed = press && !_pressCaught[i] &&
                    SurfaceDistanceM(u.Position, _pulseDirection) <= DungeonPulseRadius * 0.5f + u.BodyRadiusM;
                if (crushed) _pressCaught[i] = true;
                if ((trap || crushed) && !u.IsStaggered(nowMs)) Stagger(u, NoSource, nowMs);
                if (moving) PlaceIfAllowed(u, Up(u.Position + CurrentStep(u.Position, u.BodyRadiusM, dtMs, driftDm)));
            }
            if (moving && hitPlayer) _playerPush += CurrentStep(player, PlayerBodyRadiusM, dtMs, driftDm);
            if (_ice?.GetTileState(1).Stability != IceTileStability.Broken) return;
            if (hitPlayer && DungeonRefuge.HasValue)
                _playerPush = DungeonRefuge.Value - GroundPoint(Up(player), 0f);
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (!_onIce[i]) continue;
                float3? landing = FindFooting(u.Position, u.BodyRadiusM);
                if (landing.HasValue) PlaceIfAllowed(u, Up(landing.Value));
            }
        }

        private bool DodgesPulse(EncounterUnit u, long nowMs)
        {
            long elapsed = nowMs - u.RollStartedAtMs;
            return elapsed >= 0 && elapsed < _balance.CreatureRoll.InvulnerableMs;
        }

        // Use the same door centre as routing, including the multi-cell boss gate.
        private bool NearFlowExit(int room, float3 dir, float margin)
        {
            RoomDungeon d = _hazardRooms.Dungeon;
            for (int side = RoomDungeon.North; side <= RoomDungeon.West; side <<= 1)
            {
                int next = d.Neighbour(room, side);
                if (next < 0) continue;
                float3 door = room == d.BossRoom || next == d.BossRoom ? _hazardRooms.ArenaGate :
                    _hazardRooms.LocalToDirection((_hazardRooms.RoomCenterLocal(room) + _hazardRooms.RoomCenterLocal(next)) * 0.5f);
                if (math.distance(dir, door) * _planet.Radius <= d.Style.DoorInnerM + margin) return true;
            }
            return false;
        }

        private IntVec3 SampleFlow(float3 position)
        {
            if (NearFlowExit(_pulseRoom, Up(position), 0f)) return IntVec3.Zero;
            PlanetFrame frame = PlanetFrame.FromUp(_pulseDirection);
            float3 delta = (Up(position) - _pulseDirection) * (_planet.Radius * 10f);
            var local = new IntVec3((int)math.round(math.dot(delta, frame.East)),
                (int)math.round(_planet.Altitude(position) * 10f), (int)math.round(math.dot(delta, frame.North)));
            return _current.SampleCurrentField(local).NetVelocityMmPerSec;
        }

        private float3 CurrentStep(float3 position, float radius, int dtMs, int driftDm)
        {
            PlanetFrame frame = PlanetFrame.FromUp(_pulseDirection);
            int speed = _line != null ? _line.ActiveConveyorSpeedDmPerSec * 100 :
                _current != null ? SampleFlow(position).X : 0;
            float3 step = frame.East * (speed * dtMs * 0.000001f + driftDm * 0.1f);
            if (_line != null && _liquid.IsSlippery)
            {
                // Slick coolant carries riders across the belt towards its press axis.
                float cross = math.dot(position - GroundPoint(_pulseDirection, 0f), frame.North);
                step -= frame.North * math.clamp(cross, -math.length(step), math.length(step));
            }
            float3 next = Up(position + step);
            return _hazardRooms.RoomAt(next) == _pulseRoom && !_surface.IsBlocked(next, radius) ? step : float3.zero;
        }

        private float3? FindFooting(float3 position, float radius)
        {
            if (!InsidePulse(position, radius)) return null;
            float budget = math.max(DungeonPulseRadius + radius * 2f, _escapeSpeedMps * _pulseLead * 0.001f);
            int count = SampleRefuges(position, radius, budget, _pulseRoom);
            float best = float.PositiveInfinity;
            float3? result = null;
            for (int i = 1; i < count; i++)
            {
                float3 point = _refuges[i];
                float3 dir = Up(point);
                if (_hazardRooms.RoomAt(dir) != _pulseRoom || InsidePulse(point, radius) || ActiveDoorBlocked(dir)) continue;
                bool threatened = false;
                for (int j = 0; j < _otherAttacks.Count; j++)
                {
                    if (_otherAttacks[j].End <= _lastTickMs || !Covers(_otherAttacks[j], point, radius)) continue;
                    threatened = true;
                    break;
                }
                float distance = math.distancesq(position, point);
                if (threatened || distance >= best) continue;
                best = distance;
                result = GroundPoint(dir, 0f);
            }
            return result;
        }
    }
}
