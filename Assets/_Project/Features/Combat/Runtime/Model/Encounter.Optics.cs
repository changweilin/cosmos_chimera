using Cosmimera.GameData;
using Cosmimera.WorldGen;
using Unity.Mathematics;

namespace Cosmimera.Combat
{
    public sealed partial class Encounter
    {
        private TempleRoom[] _temples;

        /// <summary>Room-local optical controls and the projected path on the spherical floor.</summary>
        /// <remarks>Pre: created by encounter. Post: persistent until dungeon exit. Side effects: none.</remarks>
        public sealed class TempleRoom
        {
            internal readonly TempleBeamStateMachine Grid = new TempleBeamStateMachine(7, 7);
            internal static readonly GridCoord Source = new GridCoord(0, 3);
            internal static readonly GridCoord Mirror = new GridCoord(3, 3);
            internal static readonly GridCoord Cover = new GridCoord(3, 2);
            internal GridCoord Pillar = new GridCoord(4, 4);
            internal readonly float3[,] Sites = new float3[7, 7];
            internal long FireAt, End, NextDamage;
            internal int Lead;
            internal TempleBeamTraceResult Path;
            internal bool Fired;
            internal bool DisplayNorth = true;

            internal TempleRoom(RoomDungeonGeometry g, int room)
            {
                float pitch = g.Dungeon.CellSizeM * 0.1f;
                Radius = pitch * 0.52f;
                for (int x = 0; x < 7; x++)
                    for (int y = 0; y < 7; y++)
                        Sites[x, y] = g.LocalToDirection(g.RoomCenterLocal(room) + new float2(x - 3, y - 3) * pitch);
                Grid.SetCell(Source, new TempleGridCell(TempleCellKind.Lens));
                Grid.SetCell(Mirror, new TempleGridCell(TempleCellKind.Mirror));
                Grid.SetCell(Pillar, new TempleGridCell(TempleCellKind.MovablePillar));
                Grid.SetCell(Cover, new TempleGridCell(TempleCellKind.SolidPillar));
                Grid.SetCell(new GridCoord(3, 6), new TempleGridCell(TempleCellKind.BossChargeReceiver));
            }

            /// <summary>Floor radius of one lit cell in metres.</summary>
            /// <remarks>Pre: none. Post: positive. Side effects: none.</remarks>
            public float Radius { get; }
            /// <summary>Charge receiver direction.</summary>
            /// <remarks>Pre: none. Post: unit vector. Side effects: none.</remarks>
            public float3 Receiver => Sites[3, 6];
            /// <summary>Source, mirror, pillar and breakable cover directions.</summary>
            /// <remarks>Pre: none. Post: absent cover is null. Side effects: none.</remarks>
            public (float3 source, float3 mirror, float3 pillar, float3? cover) Controls =>
                (Sites[0, 3], Sites[3, 3], Sites[Pillar.X, Pillar.Y], Broken ? null : Sites[3, 2]);
            /// <summary>Whether the mirror points toward the receiver.</summary>
            /// <remarks>Pre: none. Post: current orientation. Side effects: none.</remarks>
            public bool North { get; internal set; } = true;
            /// <summary>Visible mirror orientation, held until the projected path has been shown.</summary>
            /// <remarks>Pre: none. Post: switches at firing. Side effects: none.</remarks>
            public bool FacingReceiver => DisplayNorth;
            /// <summary>Current optical supply.</summary>
            /// <remarks>Pre: none. Post: false when disconnected. Side effects: none.</remarks>
            public bool Powered => Grid.HasPowerSource;
            internal bool Broken;

            internal void Project(long now)
            {
                Path = Grid.PreviewBeam(Source, CardinalDirection.East);
                Fired = false;
                FireAt = now + Lead;
                if (NextDamage == 0 || NextDamage > FireAt) NextDamage = FireAt;
            }

            /// <summary>Queries one of thirteen cross-shaped path sites for warning, contact or cooling.</summary>
            /// <remarks>Pre: none. Post: false for invalid or dark sites. Side effects: none.</remarks>
            public bool Sample(int index, long now, out float3 direction, out float progress)
            {
                direction = default;
                progress = 0;
                if (index < 0 || index >= 13 || now < 0) return false;
                var cell = index < 6 ? new GridCoord(index < 3 ? index : index + 1, 3) : new GridCoord(3, index - 6);
                direction = Sites[cell.X, cell.Y];
                if (Grid.GetResidualHeatPermille(cell, now) > 0) progress = 1;
                else if (Path != null && now < End)
                {
                    for (int i = 0; i < Path.LitTiles.Count; i++)
                        if (Path.LitTiles[i].Equals(cell))
                        {
                            progress = Fired ? 1f : math.saturate(1f - (FireAt - now) / (float)Lead);
                            return true;
                        }
                }
                return progress > 0;
            }
        }

        /// <summary>Optical state in the occupied chamber.</summary>
        /// <remarks>Pre: none. Post: null outside temple combat rooms. Side effects: none.</remarks>
        public TempleRoom Optics { get; private set; }

        private TempleRoom TempleAt(int room) =>
            _temples[room] ??= new TempleRoom(_hazardRooms, room);

        /// <summary>Finds or operates the closest reachable optical control.</summary>
        /// <remarks>Pre: none. Post: null outside reach. Side effects: use changes the path and restarts its warning.</remarks>
        public string TempleControl(float3 feet, long now, bool use)
        {
            var t = Optics;
            if (t == null || now < 0 || !math.all(math.isfinite(feet)) || math.lengthsq(feet - _planet.Center) < 1f) return null;
            var c = t.Controls;
            float mirror = SurfaceDistanceM(feet, c.mirror);
            float source = SurfaceDistanceM(feet, c.source);
            float pillar = SurfaceDistanceM(feet, c.pillar);
            float nearest = math.min(mirror, math.min(source, pillar));
            if (nearest > t.Radius * 1.5f) return null;
            string prompt;
            if (nearest == source)
            {
                prompt = t.Powered ? "切斷集光能源" : "恢復集光能源";
                if (use) t.Grid.SetPowerSource(!t.Powered);
            }
            else if (nearest == mirror)
            {
                prompt = t.North ? "轉鏡・阻斷充能" : "轉鏡・朝向受光器";
                if (use)
                {
                    t.North = t.Grid.TurnMirror(TempleRoom.Mirror) == MirrorOrientation.Slash;
                    if (now >= t.End || !t.Powered) t.DisplayNorth = t.North;
                }
            }
            else
            {
                prompt = t.Pillar.X == 4 ? "移柱遮光" : "移開石柱";
                var next = new GridCoord(7 - t.Pillar.X, 4);
                if (use && t.Grid.TryMovePillar(t.Pillar, next)) t.Pillar = next;
            }
            if (use && now < t.End) t.Project(now);
            return prompt;
        }

        private void StepTemple(float3 player, long now)
        {
            int room = _hazardRooms.RoomAt(Up(player));
            Optics = room < 0 || room == _hazardRooms.Dungeon.EntranceRoom ? null : TempleAt(room);
            var t = Optics;
            if (t == null) return;
            if (now >= t.End)
            {
                t.Path = null;
                t.DisplayNorth = t.North;
            }
            if (t.Path != null && !t.Fired && now >= t.FireAt)
            {
                t.Fired = true;
                t.DisplayNorth = t.North;
                t.NextDamage = now;
                t.Path = t.Grid.TraceBeam(TempleRoom.Source, CardinalDirection.East, now);
                if (t.Path.ReachedBossReceiver)
                    foreach (var u in _units)
                        if (u.IsActive && (u.IsBoss || u.IsTrialBoss) && _hazardRooms.RoomAt(Up(u.Position)) == room)
                            u.Combatant.HealByPercent(1, now);
            }
            if (now < t.NextDamage) return;
            t.NextDamage = now + 1000;
            bool Hot(float3 point, float radius)
            {
                for (int i = 0; i < 13; i++)
                    if (t.Sample(i, now, out var dir, out float progress) && progress >= 1 &&
                        SurfaceDistanceM(point, dir) <= t.Radius + radius) return true;
                return false;
            }
            bool grace = now < _terrainGraceUntilMs;
            bool hit = !grace && _player != null && !_player.IsDowned && !_player.IsInvulnerable(now) && Hot(player, PlayerBodyRadiusM);
            if (hit) ScorchPlayer(QuakeSchedule.LavaPermillePerS, now);
            int selected = SelectedPlayerUnitId();
            foreach (var u in _units)
            {
                if (!u.IsActive || (grace && u.Side == EncounterSide.Player) || (hit && u.Id == selected) ||
                    DodgesPulse(u, now) || !Hot(u.Position, u.BodyRadiusM)) continue;
                int dealt = u.Combatant.ReceiveEnvironmentDamage(Element.Light, QuakeSchedule.LavaPermillePerS, now);
                ScorchEvents(u, dealt, now);
            }
        }
    }
}
