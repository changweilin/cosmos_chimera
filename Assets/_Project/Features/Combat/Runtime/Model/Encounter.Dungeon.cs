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

        private int LabyrinthDetectionMm(float3 observer, float3 player, bool slow)
        {
            if (_hazardRooms?.Dungeon.TerrainId != "labyrinth") return 0;
            int room = _hazardRooms.RoomAt(Up(player));
            if (room < 0 || _hazardRooms.RoomAt(Up(observer)) != room) return 0;
            var light = _labyrinth.EvaluateLightExposure(_labyrinthLight ? LabyrinthLightLevel.Strong : LabyrinthLightLevel.Off);
            var noise = _labyrinth.EvaluateNoiseEvent(slow ? LabyrinthNoiseKind.Silent : LabyrinthNoiseKind.Run);
            return 1000 * math.max(light.EnemyDetectionRadiusM, noise.SensingRadiusM);
        }

        private void DungeonImpact(int caster, float3 point, int damage, int maxHp, int resist, bool knockout,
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
                case "volcano":
                    if (_pulseLive && InsidePulse(point, 0f)) _lava?.TryBreakCrust(1, true);
                    else if (!boss || _pulseRoom >= 0) return;
                    if (boss && _pulseRoom < 0)
                        WarnDungeonRoom(room, dir, nowMs, QuakeSchedule.ForeshockMs, QuakeSchedule.SlotMs * 2, PlanetSize.Planet);
                    break;
                case "ice_cap":
                    if (!_pulseLive || !InsidePulse(point, 0f)) return;
                    _ice.ApplyLoad(1, 0, true);
                    break;
                case "cave":
                    if (!ImpactNearestSupport(room, dir, nowMs)) return;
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

        private bool ImpactNearestSupport(int room, float3 dir, long nowMs)
        {
            // The dressing puts a support at each wall-run endpoint. Shared corners are a single support.
            if (_mineGeometry != _hazardRooms)
            {
                _mineGeometry = _hazardRooms;
                _supports.Clear();
                var walls = _hazardRooms.WallRuns;
                var pillars = new List<CavePillarNode>();
                for (int i = 0; i < walls.Count; i++)
                {
                    for (int end = 0; end < 2; end++)
                    {
                        float2 local = end == 0 ? walls[i].From : walls[i].To;
                        if (_supports.ContainsKey(local)) continue;
                        _supports.Add(local, pillars.Count);
                        pillars.Add(new CavePillarNode(pillars.Count, -1, false));
                    }
                }
                _mine = new CaveDungeonStateMachine(pillars, Array.Empty<CaveCellConfig>());
            }
            float best = RoomDungeonGeometry.WallHalfWidthM + DungeonPulseRadius;
            int nearest = -1;
            foreach (var pair in _supports)
            {
                float distance = math.distance(dir, _hazardRooms.LocalToDirection(pair.Key)) * _planet.Radius;
                if (distance >= best) continue;
                best = distance;
                nearest = pair.Value;
            }
            if (nearest < 0) return false;
            CavePillarState state = _mine.GetPillarState(nearest);
            if (state == CavePillarState.Collapsed) return false;
            if (state == CavePillarState.Cracked)
            {
                if (_pulseRoom >= 0) return false;
                WarnDungeonRoom(room, dir, nowMs, QuakeSchedule.BombWarningMs, _balance.Stagger.DurationMs, PlanetSize.Planet);
                if (_pulseRoom != room) return false;
            }
            return _mine.ApplyPillarImpact(nearest, true);
        }

        private int _passageTo = -1;
        private Func<float3, bool> _passageBlocked;

        /// <summary>Ground radius of the warned area including the width of a moving partition.</summary>
        /// <remarks>Pre: none. Post: positive metres. Side effects: none.</remarks>
        public float DungeonWarningRadius => _passageTo < 0 || _passageTo == _pulseRoom ? DungeonPulseRadius :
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

        private int _pulseRoom = -1;
        private long _pulseStart, _pulseEnd;
        private int _pulseLead;
        private float3 _pulseDirection;
        private bool _pulseLive;
        private bool _bombImpact;
        private long _restrainedUntil;
        private LaboratoryStateMachine _line;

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
            safe = _pulseLive && (_lava?.GetZoneState(1) == VolcanoTileState.CoolingCrust ||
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
                (room == d.BossRoom && _arenaSealed) || _surface.IsBlocked(target, DungeonPulseRadius)) return;

            switch (d.TerrainId)
            {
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
                    bool bridge = (nowMs / (leadMs + (long)durationMs)) % 2 == 0;
                    var tile = bridge ? IceTileKind.SnowBridge : sea ? IceTileKind.DriftingFloe : IceTileKind.IceFissure;
                    _ice = new IceCapDungeonStateMachine(sea ? IceCapDomain.SeaIceShelf : IceCapDomain.LandIceCap,
                        new[]
                        {
                            new IceTileConfig(0, IceTileKind.ThickIce, 1, 1, 1, true),
                            new IceTileConfig(1, tile, 2, 4, 2, false)
                        });
                    Array.Clear(_onIce, 0, _onIce.Length);
                    _playerOnIce = false;
                    break;
                case "laboratory":
                    _line = new LaboratoryStateMachine(0, leadMs, durationMs, 0);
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
                    int extent = (int)(DungeonPulseRadius * 10);
                    // A countercurrent carries swimmers towards the middle of the water column.
                    int vertical = _planet.Altitude(_playerCenter) > DungeonPulseRadius ? -1000 : 1000;
                    _current = new DeepSeaDungeonStateMachine(new[]
                    {
                        new DeepSeaCurrentZone(room, -extent, extent, 0, (int)(RoomDungeonGeometry.WallHeightM * 10), -extent, extent,
                            new IntVec3(1000, vertical, 0), false, false, false, false, 1000)
                    });
                    break;
                default:
                    return;
            }

            _pulseRoom = room;
            _pulseDirection = target;
            _pulseLead = leadMs;
            _pulseStart = nowMs + leadMs;
            _pulseEnd = _pulseStart + durationMs;
        }

        private void ClearDungeonPulse()
        {
            _pulseRoom = -1;
            _passageTo = -1;
            _pulseLive = false;
            _restrainedUntil = 0;
            _line = null;
            _bombImpact = false;
            _ice = null;
            _lava = null;
            _current = null;
            DungeonVerticalFlow = 0f;
        }

        private bool InsidePulse(float3 position, float radius)
        {
            return _pulseRoom >= 0 && _hazardRooms.RoomAt(Up(position)) == _pulseRoom &&
                SurfaceDistanceM(position, _pulseDirection) <= DungeonPulseRadius + radius;
        }

        private void AffectDungeonSurface(Element element, in HitVolume volume, float3 anchor, float3 forward, long nowMs)
        {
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
            if (_pulseRoom < 0) return;
            int here = _hazardRooms.RoomAt(Up(player));
            if (nowMs >= _pulseEnd || here < 0 || (here != _pulseRoom && here != _passageTo))
            {
                ClearDungeonPulse();
                return;
            }
            if (nowMs < _pulseStart) return;
            bool first = !_pulseLive;
            if (first)
            {
                var area = new AttackArea(new VolcanicBomb(_pulseDirection, _pulseDirection, nowMs), nowMs, _pulseEnd);
                if ((_passageTo >= 0 && !PassageClear(player)) || !PartyCanEscape(area, _pulseLead))
                {
                    _pulseEnd += nowMs + _pulseLead - _pulseStart;
                    _pulseStart = nowMs + _pulseLead;
                    return;
                }
                _pulseLive = true;
            }
            if (_passageTo >= 0) return;
            if (first) _lava?.Advance(nowMs - _pulseStart + _pulseLead);
            bool grace = nowMs < _terrainGraceUntilMs;
            bool hitPlayer = !grace && _player != null && !_player.IsDowned && !_player.IsInvulnerable(nowMs) &&
                InsidePulse(player, PlayerBodyRadiusM);
            int selected = SelectedPlayerUnitId();
            string terrain = _hazardRooms.Dungeon.TerrainId;
            if (terrain == "volcano")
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
                int damage = first ? QuakeSchedule.CrackPermille : QuakeSchedule.LavaPermillePerS;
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
            bool press = _line?.EvaluatePressPhase(nowMs - _pulseStart + _pulseLead) == Wave2CyclePhase.Trigger;
            bool trap = first && (terrain == "rainforest" || terrain == "cave" || press);
            if (trap && hitPlayer)
            {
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
                if (trap && !u.IsStaggered(nowMs)) Stagger(u, NoSource, nowMs);
                if (moving) PlaceIfAllowed(u, Up(u.Position + CurrentStep(u.Position, u.BodyRadiusM, dtMs, driftDm)));
            }
            if (moving && hitPlayer) _playerPush += CurrentStep(player, PlayerBodyRadiusM, dtMs, driftDm);
            if (_ice?.GetTileState(1).Stability != IceTileStability.Broken) return;
            if (hitPlayer) _playerPush += IceRecovery(player, PlayerBodyRadiusM);
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (_onIce[i]) PlaceIfAllowed(u, Up(u.Position + IceRecovery(u.Position, u.BodyRadiusM)));
            }
        }

        private bool DodgesPulse(EncounterUnit u, long nowMs)
        {
            long elapsed = nowMs - u.RollStartedAtMs;
            return elapsed >= 0 && elapsed < _balance.CreatureRoll.InvulnerableMs;
        }

        private IntVec3 SampleFlow(float3 position)
        {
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
            float3 next = Up(position + step);
            return _hazardRooms.RoomAt(next) == _pulseRoom && !_surface.IsBlocked(next, radius) ? step : float3.zero;
        }

        private float3 IceRecovery(float3 position, float radius)
        {
            PlanetFrame frame = PlanetFrame.FromUp(_pulseDirection);
            for (int i = 0; i < 8; i++)
            {
                float angle = i * math.PI / 4f;
                float3 next = Offset(_pulseDirection, frame.East * math.cos(angle) + frame.North * math.sin(angle),
                    DungeonPulseRadius + radius + PlayerBodyRadiusM);
                if (_hazardRooms.RoomAt(next) != _pulseRoom || _surface.IsBlocked(next, radius) || ActiveDoorBlocked(next)) continue;
                return GroundPoint(next, 0f) - GroundPoint(Up(position), 0f);
            }
            return float3.zero;
        }
    }
}
