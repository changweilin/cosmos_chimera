using System;
using Cosmimera.WorldGen;
using Unity.Mathematics;

namespace Cosmimera.Combat
{
    public sealed partial class Encounter
    {
        private SpaceEnvironmentStateMachine[] _cabins;
        private float3[] _momentum = Array.Empty<float3>();
        private int _spaceRoom = -1;
        private bool _cabin;
        private bool _drifting;
        private long _supportLostAt = -1;

        private void ResetChambers(RoomDungeonGeometry geometry)
        {
            _temples = geometry?.Dungeon.TerrainId == "temple" ? new TempleRoom[geometry.Dungeon.Rooms.Count] : null;
            Optics = null;
            _cabins = geometry?.Dungeon.TerrainId == "space" ? new SpaceEnvironmentStateMachine[geometry.Dungeon.Rooms.Count] : null;
            _spaceRoom = -1;
            _supportLostAt = -1;
            _drifting = _cabin = false;
            Array.Clear(_momentum, 0, _momentum.Length);
        }

        /// <summary>Sets occupied chamber and support mode, returning the local pressure before movement.</summary>
        /// <remarks>Pre: none. Post: null outside rotating cabins. Side effects: opens damaged hulls and clears attached velocities.</remarks>
        public SpaceEnvironmentSnapshot? SetSpaceRoom(int room, bool cabin, bool drift, bool breach)
        {
            if (_cabins == null) return null;
            if (room < 0 || room >= _cabins.Length) room = -1;
            if (_spaceRoom != room || !drift) Array.Clear(_momentum, 0, _momentum.Length);
            _spaceRoom = room;
            _drifting = room >= 0 && drift && !cabin;
            _cabin = room >= 0 && cabin;
            if (!_cabin) return null;
            var air = _cabins[room] ??= new SpaceEnvironmentStateMachine();
            if (breach) air.SetHullBreach(true);
            return air.GetSnapshot();
        }

        /// <summary>Time of the arena control strike, or negative while intact.</summary>
        /// <remarks>Pre: none. Post: reset on dungeon exit. Side effects: none.</remarks>
        public long SupportLostAt => _supportLostAt;

        private bool ImpartMomentum(EncounterUnit target, float3 velocity)
        {
            if (!_drifting || target.Side != EncounterSide.Wild || _hazardRooms.RoomAt(Up(target.Position)) != _spaceRoom)
                return false;
            if (_momentum.Length < _units.Count) Array.Resize(ref _momentum, _units.Count);
            _momentum[target.Id] += velocity;
            return true;
        }

        private void StepSpace(float3 player, int dtMs)
        {
            float thrust = 0f;
            for (int i = 0; i < _cabins.Length; i++)
            {
                if (_cabins[i] == null) continue;
                var air = _cabins[i].StepPressureLoss(dtMs);
                if (i == _spaceRoom) thrust = air.OutwardThrustPermille * 0.001f;
            }
            if (_spaceRoom < 0 || (!_drifting && thrust <= 0f)) return;
            float3 leak = RoomFeatureCenter(_hazardRooms, _spaceRoom);
            float seconds = dtMs * 0.001f;
            float3 Pull(float3 point)
            {
                float3 up = Up(point);
                float3 delta = (leak - up) * _planet.Radius;
                return delta * math.min(1f, thrust * _escapeSpeedMps * seconds / math.max(0.001f, math.length(delta)));
            }
            if (thrust > 0f)
            {
                float3 push = Pull(player);
                float3 next = Up(player + push);
                if (_hazardRooms.RoomAt(next) == _spaceRoom && !_surface.IsBlocked(next, PlayerBodyRadiusM))
                    _playerPush += push;
            }
            foreach (var u in _units)
            {
                if (u.Side != EncounterSide.Wild) continue;
                bool moving = u.Id < _momentum.Length && math.lengthsq(_momentum[u.Id]) > 0f;
                if (!u.IsActive || _hazardRooms.RoomAt(Up(u.Position)) != _spaceRoom)
                {
                    if (moving) _momentum[u.Id] = default;
                    continue;
                }
                if (!moving && thrust <= 0f) continue;
                float3 up = Up(u.Position);
                float3 step = Pull(u.Position);
                if (moving)
                {
                    float3 velocity = _momentum[u.Id];
                    velocity -= up * math.dot(velocity, up);
                    _momentum[u.Id] = velocity * math.min(1f, _escapeSpeedMps / math.max(0.001f, math.length(velocity)));
                    step += _momentum[u.Id] * seconds;
                }
                float3 next = Up(u.Position + step);
                if (_hazardRooms.RoomAt(next) == _spaceRoom && !_surface.IsBlocked(next, u.BodyRadiusM))
                    PlaceIfAllowed(u, next);
                else if (moving) _momentum[u.Id] = default;
            }
        }
    }
}
