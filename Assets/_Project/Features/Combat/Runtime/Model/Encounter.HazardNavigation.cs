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
        private RoomDungeonGeometry _hazardRooms;
        private bool _arenaSealed;
        private float _escapeSpeedMps = 5f;
        private readonly List<AttackArea> _resolvedBossAttacks = new List<AttackArea>(4);
        private readonly List<AttackArea> _otherAttacks = new List<AttackArea>(16);
        private readonly List<HazardAttackWindow> _windows = new List<HazardAttackWindow>(16);
        private readonly float3[] _refuges = new float3[17];
        private AttackArea _proposedClosure;
        private readonly Func<float3, bool> _proposedDoorBlocked;

        /// <summary>Supplies current dungeon locks and walking capacity before the next simulation tick.</summary>
        /// <remarks>Pre: finite nonnegative speed. Post: null geometry disables dungeon routing.
        /// Side effects: replaces navigation inputs.</remarks>
        public void SetHazardNavigation(RoomDungeonGeometry geometry, bool arenaSealed, float walkSpeedMps, PlanetSize size = PlanetSize.Planet)
        {
            Contract.Requires(math.isfinite(walkSpeedMps) && walkSpeedMps >= 0f, "invalid walking speed");
            if (_hazardRooms != geometry)
            {
                ClearDungeonPulse();
                _pendingEruption = null;
                PrepareMine(geometry);
                ResetChambers(geometry);
                _labSupply.SetPower(true);
            }
            _dungeonSize = size;
            _hazardRooms = geometry;
            _arenaSealed = arenaSealed;
            _escapeSpeedMps = walkSpeedMps;
        }

        /// <summary>Reports doors occupied by live hostile fields or lava for follower and recovery paths.</summary>
        /// <remarks>Pre: unit direction. Post: true while occupied. Side effects: none.</remarks>
        public Func<float3, bool> HazardBlocksDoor { get; }

        private readonly struct AttackArea
        {
            internal readonly HitVolume Volume;
            internal readonly float3 Anchor, Forward;
            internal readonly long Start, End;
            internal readonly Quake Rift;
            internal readonly bool Bomb;
            internal readonly float RadiusM;

            internal AttackArea(HitVolume volume, float3 anchor, float3 forward, long start, long end) : this()
            {
                Volume = volume;
                Anchor = anchor;
                Forward = forward;
                Start = start;
                End = end;
            }

            internal AttackArea(Quake quake, long start) : this()
            {
                Rift = quake;
                Start = start;
                End = quake.CoolEndMs;
            }

            internal AttackArea(VolcanicBomb bomb, long start, long? end = null, float radiusM = QuakeSchedule.BombRadiusM) : this()
            {
                Bomb = true;
                RadiusM = radiusM;
                Anchor = bomb.Direction;
                Start = start;
                End = end ?? start + 1;
            }
        }

        private bool Covers(in AttackArea area, float3 point, float radius)
        {
            if (area.Rift != null)
                return NearestCrack(area.Rift, Up(point), QuakeSchedule.LavaHalfWidthM + radius, out _);
            if (area.Bomb)
                return SurfaceDistanceM(point, area.Anchor) <= area.RadiusM + radius;
            return MoveGeometry.Overlaps(area.Volume, _planet, area.Anchor, area.Forward, point, radius);
        }

        private bool ActiveDoorBlocked(float3 direction)
        {
            if (OreGate is float3 ore && math.distance(direction, ore) * _planet.Radius <=
                _hazardRooms.Dungeon.Style.DoorInnerM + RoomDungeonGeometry.DoorRampM) return true;
            if (ClosedPassage.HasValue && math.distance(direction, _pulseDirection) * _planet.Radius <= DungeonWarningRadius)
                return true;
            for (int i = 0; i < _fields.Count; i++)
            {
                PlacedField f = _fields[i];
                if (f.Side == EncounterSide.Wild && f.Timeline.PlacedMs + f.Timeline.LifetimeMs > _lastTickMs &&
                    MoveGeometry.Overlaps(f.Volume, _planet, f.Anchor, f.Forward,
                        GroundPoint(direction, PlayerBodyRadiusM), PlayerBodyRadiusM)) return true;
            }
            for (int i = 0; i < _quakes.Count; i++)
            {
                Quake q = _quakes[i];
                if (q.CrackMs <= _lastTickMs && _lastTickMs < q.CoolEndMs &&
                    NearestCrack(q, direction, QuakeSchedule.LavaHalfWidthM + PlayerBodyRadiusM, out _)) return true;
            }
            return false;
        }

        private bool ProposedDoorBlocked(float3 direction) => ActiveDoorBlocked(direction) ||
            Covers(_proposedClosure, GroundPoint(direction, PlayerBodyRadiusM), PlayerBodyRadiusM);

        private bool IsDungeonAttack(EncounterUnit u, int slot) =>
            _hazardRooms != null && u.Side == EncounterSide.Wild &&
            (u.IsBoss || SourceUnitOf(u).MoveDefs[slot].Shape == MoveShape.Field) &&
            _hazardRooms.RoomAt(Up(u.Position)) >= 0;

        private AttackArea PreviewAttack(EncounterUnit u, long nowMs)
        {
            int slot = u.WindupSlot;
            HitVolume volume = CastVolume(u, slot, u.WindupContext);
            int target = u.WindupTargetId;
            if (!IsValidEnemy(u, target)) target = CombatAi.NoTarget;
            // A preview must not consume the combat stream, even when projectile drift is enabled.
            var rng = _rng;
            AimCast(u, slot, target, volume, WeatherAt(Up(u.Position), nowMs), ref rng,
                out float3 anchor, out float3 forward);
            MoveDef move = SourceUnitOf(u).MoveDefs[slot];
            long start = math.max(nowMs, u.WindupEndsAtMs);
            int duration = move.Shape == MoveShape.Field ? FieldLifetime(move, u.WindupContext) : 1;
            return new AttackArea(volume, anchor, forward, start, start + duration);
        }

        /// <summary>Gets the ground warning for a pending field with its current aim and range modifiers.</summary>
        /// <remarks>Pre: valid unit id. Post: false for non-field or idle units. Side effects: none.</remarks>
        public bool TryFieldWarning(int unitId, out float3 anchor, out float radius)
        {
            Contract.Requires(unitId >= 0 && unitId < _units.Count, "invalid unit");
            EncounterUnit u = _units[unitId];
            anchor = default;
            radius = 0f;
            if (u.WindupSlot == EncounterUnit.NoWindup ||
                SourceUnitOf(u).MoveDefs[u.WindupSlot].Shape != MoveShape.Field) return false;
            AttackArea area = PreviewAttack(u, _lastTickMs);
            anchor = area.Anchor;
            radius = area.Volume.ReachMm * 0.001f;
            return true;
        }

        private bool CanResolveDungeonAttack(EncounterUnit u, long nowMs)
        {
            AttackArea area = PreviewAttack(u, nowMs);
            if (area.Volume.Kind == HitVolumeKind.Caster || area.Volume.Kind == HitVolumeKind.Ally) return true;
            return PartyCanEscape(area, u.WindupDurationMs, u);
        }

        // REQ: terrain-challenges.md — separate actors can use different refuges. No attack may rely
        // on a route available only to another member on the opposite side of a seal.
        private bool PartyCanEscape(in AttackArea candidate, int leadMs, EncounterUnit caster = null)
        {
            _proposedClosure = candidate;
            CollectAttacks(candidate, caster);
            if (_pulseRoom >= 0 && _grid?.IsNodeGrounded(MetalNode) != true && _pulseStart < candidate.End && _pulseEnd > candidate.Start &&
                !(candidate.Bomb && math.all(candidate.Anchor == _pulseDirection) && candidate.Start == _pulseStart))
                _otherAttacks.Add(PulseArea());
            if (_player != null && !_player.IsDowned &&
                !CanEscape(_playerCenter, PlayerBodyRadiusM,
                    _playerCombatant != null && _playerCombatant.Ailments.IsFrozen(candidate.Start) ? 0f : _escapeSpeedMps,
                    leadMs)) return false;
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (!u.IsActive || u.Side != EncounterSide.Player) continue;
                float speed = u.Combatant.Ailments.IsFrozen(candidate.Start) ? 0f :
                    GroundSpeedMps(u, Up(u.Position), candidate.Start, 1000);
                if (!CanEscape(u.Position, u.BodyRadiusM, speed, leadMs)) return false;
            }
            return true;
        }

        private void CollectAttacks(in AttackArea candidate, EncounterUnit caster)
        {
            _otherAttacks.Clear();
            _otherAttacks.AddRange(_resolvedBossAttacks);
            for (int i = 0; i < _fields.Count; i++)
            {
                PlacedField f = _fields[i];
                long end = f.Timeline.PlacedMs + f.Timeline.LifetimeMs;
                if (f.Side == EncounterSide.Wild && end > candidate.Start)
                    _otherAttacks.Add(new AttackArea(f.Volume, f.Anchor, f.Forward, f.Timeline.PlacedMs, end));
            }
            for (int i = 0; i < _quakes.Count; i++)
            {
                Quake q = _quakes[i];
                if (q != candidate.Rift && q.CrackMs <= candidate.Start && q.CoolEndMs > candidate.Start)
                    _otherAttacks.Add(new AttackArea(q, q.CrackMs));
            }
            for (int i = 0; i < _pendingBombs.Count; i++)
            {
                VolcanicBomb bomb = _pendingBombs[i];
                if (bomb.LandsAtMs >= candidate.End || (candidate.Bomb && math.all(bomb.Direction == candidate.Anchor))) continue;
                _otherAttacks.Add(new AttackArea(bomb, math.max(candidate.Start, bomb.LandsAtMs)));
            }
            for (int i = 0; i < _landedBombs.Count; i++)
                _otherAttacks.Add(new AttackArea(_landedBombs[i], candidate.Start));
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (u != caster && u.IsActive && u.Side == EncounterSide.Wild && u.IsBoss &&
                    u.WindupSlot != EncounterUnit.NoWindup && u.WindupEndsAtMs < candidate.End)
                    _otherAttacks.Add(PreviewAttack(u, candidate.Start));
            }
        }

        private ulong Coverage(in AttackArea area, int count, float radius)
        {
            ulong mask = 0;
            for (int i = 0; i < count; i++)
                if (Covers(area, _refuges[i], radius)) mask |= 1UL << i;
            return mask;
        }

        private bool CanEscape(float3 position, float radius, float speed, int leadMs)
        {
            float3 up = Up(position);
            int room = _hazardRooms?.RoomAt(up) ?? -1;
            if (room >= 0)
            {
                RoomDungeon d = _hazardRooms.Dungeon;
                int goal = _arenaSealed ? d.GuardRoom : d.BossRoom;
                if (!_hazardRooms.TryRoute(room, d.EntranceRoom, _arenaSealed, null, out _, doorBlocked: _proposedDoorBlocked) ||
                    !_hazardRooms.TryRoute(room, goal, _arenaSealed, null, out _, doorBlocked: _proposedDoorBlocked))
                    return false;
            }

            // A distant attack cannot remove this actor's current refuge. Door checks still apply.
            if (!Covers(_proposedClosure, position, radius))
            {
                bool threatened = false;
                for (int i = 0; i < _otherAttacks.Count; i++)
                {
                    if (!Covers(_otherAttacks[i], position, radius)) continue;
                    threatened = true;
                    break;
                }
                if (!threatened) return true;
            }

            int count = SampleRefuges(position, radius, math.min(speed * (leadMs * 0.001f), math.PI * _planet.Radius), room);
            ulong covered = Coverage(_proposedClosure, count, radius);
            if (covered == 0) return true;
            _windows.Clear();
            for (int i = 0; i < _otherAttacks.Count; i++)
            {
                AttackArea a = _otherAttacks[i];
                ulong mask = Coverage(a, count, radius);
                if (mask != 0) _windows.Add(new HazardAttackWindow("active", a.Rift == null && !a.Bomb ?
                    HazardWindowSource.BossAttack : HazardWindowSource.TerrainHazard, a.Start, a.Start, a.End, mask));
            }
            var attack = new HazardAttackWindow("candidate", HazardWindowSource.TerrainHazard,
                _proposedClosure.Start - leadMs, _proposedClosure.Start, _proposedClosure.End, covered);
            ulong zones = (1UL << count) - 1;
            return HazardCycleReachabilityRules.EvaluateCombinedReachability(zones, 0, _windows, attack,
                int.MaxValue, leadMs, zones).IsSolvable;
        }

        private int SampleRefuges(float3 position, float radius, float budget, int room)
        {
            float3 up = Up(position);
            // Check swept ground paths, not just endpoints across a thin wall or height discontinuity.
            _refuges[0] = position;
            int count = 1;

            PlanetFrame frame = PlanetFrame.FromUp(up);
            for (int i = 0; i < 8 && budget > 0f; i++)
            {
                float angle = i * (math.PI / 4f);
                float3 tangent = frame.North * math.cos(angle) + frame.East * math.sin(angle);
                float previous = _surface.GroundAltitude(up);
                float travelled = 0f;
                int start = count;
                while (travelled < budget)
                {
                    float next = math.min(budget, travelled + PlayerBodyRadiusM);
                    if (next <= travelled) break;
                    float3 dir = Offset(up, tangent, next);
                    float height = _surface.GroundAltitude(dir);
                    if (math.abs(height - previous) > PlayerBodyRadiusM || _surface.IsBlocked(dir, radius)) break;
                    if (room >= 0)
                    {
                        int nextRoom = _hazardRooms.RoomAt(dir);
                        if (nextRoom < 0 || (nextRoom != room && (_arenaSealed &&
                            nextRoom == _hazardRooms.Dungeon.BossRoom || ActiveDoorBlocked(dir)))) break;
                    }
                    previous = height;
                    travelled = next;
                    int index = travelled > budget * 0.5f && count > start ? start + 1 : start;
                    _refuges[index] = _planet.ToWorld(dir, height + radius);
                    count = index + 1;
                }
            }

            return count;
        }
    }
}
