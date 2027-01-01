using System.Collections.Generic;
using System.IO;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Combat.Tests
{
    // REQ: docs/design/combat.md#前搖 (Q-C45, Q-C52) and #失衡與擊退 (Q-C46, Q-C52; values Q-C53).
    public sealed class WindupStaggerTests
    {
        private sealed class FlatSurface : IEncounterSurface
        {
            public float GroundAltitude(float3 direction) => 0f;

            internal bool Sea;
            public bool IsSea(float3 direction) => Sea;

            public bool IsBlocked(float3 direction, float clearanceM) => false;
        }

        private const float R = 640f;
        private const int Dt = 50;
        private readonly List<Object> _created = new List<Object>();
        private PlanetConfig _planet;
        private CombatBalance _balance;
        private static readonly AiCommand Free = new AiCommand(AiCommandKind.Free, CombatAi.NoTarget);

        [SetUp]
        public void SetUp()
        {
            _planet = new PlanetConfig(R, float3.zero);
            _balance = CombatBalance.FromJson(File.ReadAllText(BalanceFixture.RepoPath("Data", "balance.json")));
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in _created) Object.DestroyImmediate(o);
            _created.Clear();
        }

        private MoveDef Move(string id, int power, int cooldownMs, int windupMs)
        {
            var m = ScriptableObject.CreateInstance<MoveDef>();
            _created.Add(m);
            m.SetId(id);
            m.Set(Element.Fire, MoveKind.Damage, power, null, 0, 0, cooldownMs, 100, RangeClass.Melee, MoveShape.Front, 4000,
                MoveMovement.None, BurstOrigin.Caster);
            m.SetWindup(windupMs);
            return m;
        }

        private CreatureDef Creature(string id, MoveDef move, Habit habit = Habit.Tolerant)
        {
            var c = ScriptableObject.CreateInstance<CreatureDef>();
            _created.Add(c);
            c.SetId(id);
            TestWild.WithHabit(c, habit).Set("line_" + id, CreatureStage.Juvenile, CreatureSizeClass.M, AiStyle.Charge, null, null, 0,
                new List<EvolutionMaterial>(), new int[10], new List<ElementValue> { new ElementValue(Element.Fire, 15) },
                new CreatureStats(78, 25, 25, 25, 25, 25), move, null, "{}", false);
            return c;
        }

        private static float3 AtMeters(float meters)
        {
            float a = meters / R;
            return math.normalize(new float3(math.sin(a), math.cos(a), 0f));
        }

        private float ArcM(float3 a, float3 b)
        {
            float3 da = _planet.ToDirection(a);
            float3 db = _planet.ToDirection(b);
            return math.acos(math.clamp(math.dot(da, db), -1f, 1f)) * R;
        }

        private static bool Has(Encounter e, EncounterEventKind kind, int source, int target = int.MinValue)
        {
            foreach (EncounterEvent ev in e.Events)
            {
                if (ev.Kind == kind && ev.SourceId == source && (target == int.MinValue || ev.TargetId == target)) return true;
            }

            return false;
        }

        private static int DamageFrom(Encounter e, int source, int target)
        {
            foreach (EncounterEvent ev in e.Events)
            {
                if (ev.Kind == EncounterEventKind.Hit && ev.SourceId == source && ev.TargetId == target) return ev.Amount;
            }

            return -1;
        }

        [Test]
        public void A_cast_resolves_only_after_its_windup()
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 3);
            EncounterUnit mine = e.AddCreature(EncounterSide.Player, Creature("m", Move("slow", 5, 5000, 300)), null, AtMeters(0f), 30);
            EncounterUnit wild = e.AddWildT(Creature("w", Move("nip", 1, 5000, 0)), null, AtMeters(1.5f), 30);
            e.Field(mine.Id, AtMeters(0f), false, 0);
            float3 feet = _planet.ToWorld(AtMeters(0f), 0f);

            long castAt = -1;
            for (long t = Dt; t <= 3000; t += Dt)
            {
                e.Tick(t, Dt, feet, Free, mine.Id);
                bool resolved = Has(e, EncounterEventKind.Hit, mine.Id, wild.Id) ||
                    Has(e, EncounterEventKind.Graze, mine.Id, wild.Id) ||
                    Has(e, EncounterEventKind.Miss, mine.Id, wild.Id);
                if (castAt < 0 && Has(e, EncounterEventKind.Cast, mine.Id))
                {
                    castAt = t;
                    Assert.That(resolved, Is.False, "nothing lands in the cast tick");
                    Assert.That(mine.WindupSlot, Is.EqualTo(0));
                    Assert.That(mine.WindupEndsAtMs, Is.EqualTo(t + 300));
                    continue;
                }

                if (castAt < 0) continue;
                if (t < castAt + 300)
                {
                    Assert.That(resolved, Is.False, "still winding up at " + t);
                    Assert.That(Has(e, EncounterEventKind.Cast, mine.Id), Is.False, "no second cast during a windup");
                    continue;
                }

                Assert.That(resolved, Is.True, "resolves on the first tick at or after the windup end");
                Assert.That(mine.WindupSlot, Is.EqualTo(EncounterUnit.NoWindup));
                return;
            }

            Assert.Fail("mine never cast");
        }

        [TestCase("volcano")]
        [TestCase("ice_cap")]
        [TestCase("rainforest")]
        [TestCase("cave")]
        [TestCase("tower")]
        [TestCase("laboratory")]
        [TestCase("deep_sea")]
        public void Dungeon_warning_precedes_contact_and_clears_on_exit(string terrain)
        {
            var dungeon = RoomDungeonPlanner.Generate(42, terrain, PlanetSize.Supergiant,
                new[] { "elite_swift", "elite_shielded", "elite_frenzy", "elite_aura" });
            var geometry = RoomDungeonGeometry.Build(dungeon, R, AtMeters(0));
            float3 arena = geometry.RoomCenter(dungeon.BossRoom);
            float3 feet = _planet.ToWorld(arena, 0);
            var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
            var mine = e.AddCreature(EncounterSide.Player, Creature("m", Move("tap", 1, 5000, 0)), null, arena, 30);
            e.Field(mine.Id, arena, false, 0);
            e.SetHazardNavigation(geometry, false, 5f);
            int room = dungeon.BossRoom;
            void Warn(int id, float3 dir, long t, int lead, int duration) =>
                e.WarnDungeonRoom(id, dir, t, lead, duration, PlanetSize.Planet);
            Assert.Throws<ContractException>(() => Warn(-1, arena, 0, 1, 1));
            Assert.Throws<ContractException>(() => Warn(room, float3.zero, 0, 1, 1));
            Assert.Throws<ContractException>(() => Warn(room, arena, -1, 1, 1));
            Assert.Throws<ContractException>(() => Warn(room, arena, 0, 0, 1));
            Assert.Throws<ContractException>(() => Warn(room, arena, 0, 1, 0));
            Warn(room, arena, 0, 1500, 2000);
            int hp = mine.Combatant.Hp;
            e.Tick(750, Dt, feet, Free, mine.Id);
            Assert.That(e.TryDungeonPulse(out float3 center, out float progress, out _), Is.True);
            Assert.That(math.distance(center, feet), Is.LessThan(0.01f));
            Assert.That(progress, Is.EqualTo(0.5f));
            if (terrain == "deep_sea")
            {
                Assert.That(e.DungeonDepthCue, Is.EqualTo(1));
                Assert.That(e.DungeonVerticalFlow, Is.Zero);
            }
            Assert.That(mine.Combatant.Hp, Is.EqualTo(hp));
            e.Tick(1500, Dt, feet, Free, mine.Id);
            Assert.That(e.TryDungeonPulse(out _, out progress, out _), Is.True);
            Assert.That(progress, Is.EqualTo(1));
            if (terrain is "volcano" or "tower") Assert.That(mine.Combatant.Hp, Is.LessThan(hp));
            if (terrain is "rainforest" or "cave" or "laboratory") Assert.That(mine.IsStaggered(1500), Is.True);
            e.SetHazardNavigation(null, false, 5f);
            Assert.That(e.TryDungeonPulse(out _, out _, out _), Is.False);
        }

        [Test]
        public void Tower_reroute_invalidates_old_discharge_and_overloads_only_after_full_lead()
        {
            var d = RoomDungeonPlanner.Generate(42, "tower", PlanetSize.Planet, new[] { "elite_swift" });
            var g = RoomDungeonGeometry.Build(d, R, AtMeters(0));
            float3 arena = g.RoomCenter(d.BossRoom);
            float3 feet = _planet.ToWorld(arena, 0);
            var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
            var boss = e.AddBossT(Creature("b", Move("slam", 1, 5000, 0)), null, arena, 30);
            Assert.Throws<ContractException>(() => e.SwitchDungeonPower(-1));
            Assert.False(e.SwitchDungeonPower(0));
            e.SetHazardNavigation(g, false, 5f);
            e.WarnDungeonRoom(d.BossRoom, arena, 0, 1500, 2000, PlanetSize.Planet);
            Assert.False(e.TowerWarning.AllowsSkyLightning);
            float wet = e.DungeonWarningRadius;
            Assert.True(e.SwitchDungeonPower(500));
            Assert.True(e.TryDungeonPulse(out _, out _, out bool safe) && safe);
            Assert.True(e.SwitchDungeonPower(750));
            Assert.Less(e.DungeonWarningRadius, wet);
            Assert.True(e.SwitchDungeonPower(1000));
            Assert.True(e.TowerWarning.IsBossShieldOverloaded);
            int hp = boss.Combatant.Hp;
            e.Tick(1500, Dt, feet, Free, -1);
            Assert.AreEqual(hp, boss.Combatant.Hp);
            Assert.False(boss.IsGuardBroken(1500));
            e.Tick(2500, Dt, feet, Free, -1);
            Assert.True(boss.IsGuardBroken(2500));
            Assert.False(e.SwitchDungeonPower(2500));
            e.SetHazardNavigation(null, false, 5f);
            Assert.IsNull(e.TowerWarning);
        }

        [Test]
        public void Lab_breaker_stops_the_entire_line_until_a_fresh_cycle()
        {
            var d = RoomDungeonPlanner.Generate(42, "laboratory", PlanetSize.Moon, new[] { "elite_swift" });
            var g = RoomDungeonGeometry.Build(d, R, AtMeters(0));
            float3 arena = g.RoomCenter(d.BossRoom);
            float3 feet = _planet.ToWorld(arena, 0);
            var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
            e.AttachPlayer(new PlayerVitals(new PlayerVitalsConfig(1000, 600, 400, 800)), 100, 100);
            e.SetHazardNavigation(g, false, 5f);
            void Warn(long now) => e.WarnDungeonRoom(d.BossRoom, arena, now, 1500, 2000, PlanetSize.Moon);
            Warn(0);
            e.Tick(1500, Dt, feet, Free, -1);
            Assert.True(e.IsDungeonRestrained);
            Assert.Positive(math.length(e.PlayerPush));
            float3 cover = e.LaboratoryCover.Value;
            e.Tick(1550, Dt, feet, Free, -1);
            Assert.Positive(math.distance(cover, e.LaboratoryCover.Value));
            Assert.True(e.SwitchDungeonPower(1550));
            Assert.True(e.LaboratoryOffline);
            Assert.True(e.ManualLabExit);
            Assert.IsNull(e.LaboratoryCover);
            Assert.False(e.IsDungeonRestrained);
            Warn(2000);
            Assert.False(e.TryDungeonPulse(out _, out _, out _));
            Assert.True(e.SwitchDungeonPower(2050));
            Assert.False(e.ManualLabExit);
            Warn(2100);
            Assert.True(e.TryDungeonPulse(out _, out _, out _));
        }

        [Test]
        public void Silent_labyrinth_cue_tracks_the_boss_and_stops_across_rooms()
        {
            var d = RoomDungeonPlanner.GenerateSurfaceMaze(42, "labyrinth", PlanetSize.Supergiant,
                new[] { "elite_swift" }, 20f);
            var g = RoomDungeonGeometry.Build(d, R, AtMeters(0), 20f);
            var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
            float3 arena = g.RoomCenter(d.BossRoom);
            var boss = e.AddBossT(Creature("b", Move("slam", 1, 5000, 0)), null, arena, 30);
            e.SetHazardNavigation(g, false, 5f);
            e.Tick(50, Dt, _planet.ToWorld(arena, 0), Free, -1);
            Assert.AreEqual(boss.Position, e.LabyrinthAmbush);
            e.Tick(100, Dt, _planet.ToWorld(g.RoomCenter(d.EntranceRoom), 0), Free, -1);
            Assert.IsNull(e.LabyrinthAmbush);
        }

        [TestCase(true, IceTileKind.DriftingFloe)]
        [TestCase(false, IceTileKind.IceFissure)]
        public void Ice_uses_local_sea_or_land_at_the_warned_tile(bool seaShelf, IceTileKind kind)
        {
            var d = RoomDungeonPlanner.Generate(42, "ice_cap", PlanetSize.Supergiant,
                new[] { "elite_swift", "elite_shielded", "elite_frenzy", "elite_aura" });
            var g = RoomDungeonGeometry.Build(d, R, AtMeters(0));
            var e = new Encounter(_planet, _balance, new FlatSurface { Sea = seaShelf }, 5);
            float3 arena = g.RoomCenter(d.BossRoom);
            e.SetHazardNavigation(g, false, 5f);
            e.WarnDungeonRoom(d.BossRoom, arena, 3500, 1500, 2000, PlanetSize.Planet);
            e.Tick(5000, Dt, _planet.ToWorld(arena, 0), Free, -1);
            Assert.That(e.DungeonIce?.Kind, Is.EqualTo(kind));
            Assert.That(e.DungeonRefuge.HasValue, Is.True);
            var destination = e.DungeonRefuge.Value;
            Assert.That(g.RoomAt(_planet.ToDirection(destination)), Is.EqualTo(d.BossRoom));
            Assert.That(math.distance(destination, _planet.ToWorld(arena, 0)), Is.GreaterThan(Encounter.DungeonPulseRadius));
            e.SetHazardNavigation(null, false, 5f);
            Assert.That(e.DungeonRefuge, Is.Null);
        }

        [TestCase("cave")]
        [TestCase("deep_sea")]
        public void Sources_follow_rotated_rooms_and_keep_the_entrance_clear(string terrain)
        {
            Assert.Throws<ContractException>(() => Encounter.SourceFor(null, 0));
            var seen = new System.Collections.Generic.HashSet<RoomShape>();
            for (ulong seed = 1; seed <= 8; seed++)
            {
                var d = RoomDungeonPlanner.Generate(seed, terrain, PlanetSize.Supergiant,
                    new[] { "elite_swift", "elite_shielded", "elite_frenzy", "elite_aura" });
                var g = RoomDungeonGeometry.Build(d, R, AtMeters(0));
                Assert.Throws<ContractException>(() => Encounter.SourceFor(d, -1));
                Assert.Throws<ContractException>(() => Encounter.SourceFor(d, d.Rooms.Count));
                Assert.AreEqual(Encounter.RoomSource.None, Encounter.SourceFor(d, d.EntranceRoom));
                for (int room = 0; room < d.Rooms.Count; room++)
                {
                    var source = Encounter.SourceFor(d, room);
                    if (source == Encounter.RoomSource.None) continue;
                    float3 site = Encounter.RoomFeatureCenter(g, room);
                    Assert.AreEqual(room, g.RoomAt(site));
                    if (!seen.Add(d.Rooms[room].Shape)) continue;
                    var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
                    e.SetHazardNavigation(g, false, 5f);
                    if (source == Encounter.RoomSource.Chimney)
                    {
                        e.AttachPlayer(new PlayerVitals(new PlayerVitalsConfig(1000, 600, 400, 800)), 100, 100);
                        float3 above = _planet.ToWorld(site, 4f);
                        e.Tick(100, Dt, above, Free, -1);
                        e.WarnDungeonRoom(room, site, 100, 1500, 2000, PlanetSize.Planet);
                        Assert.AreEqual(1, e.DungeonDepthCue);
                        e.Tick(1600, Dt, above, Free, -1);
                        Assert.Positive(e.DungeonVerticalFlow);
                        Assert.Positive(math.length(e.PlayerPush));
                        e.DungeonImpact(-1, _planet.ToWorld(site, 0), 1000, 1000, 100, false, true, 1650);
                        Assert.IsTrue(e.InDungeonSilt);
                        e.Tick(1700, Dt, _planet.ToWorld(g.RoomCenter(room), 0), Free, -1);
                        Assert.IsFalse(e.InDungeonSilt);
                        Assert.Zero(e.DungeonVerticalFlow);
                        continue;
                    }
                    e.DungeonImpact(-1, _planet.ToWorld(site, 0), 1000, 1000, 100, false, true, 0);
                    Assert.AreEqual(source == Encounter.RoomSource.Aquifer ? 1 : 0, e.ActiveWaterPuddles.Count);
                    if (source != Encounter.RoomSource.Gas) continue;
                    var fire = Move("burn", 1, 5000, 0);
                    fire.Set(Element.Fire, MoveKind.Damage, 1, null, 0, 0, 5000, 100, RangeClass.Melee,
                        MoveShape.Burst, 4000, MoveMovement.None, BurstOrigin.Caster);
                    var caster = e.AddCreature(EncounterSide.Player, Creature("caster", fire), null, site, 30);
                    e.Field(caster.Id, site, false, 0);
                    Assert.IsTrue(e.TryDirectCast(caster.Id, 0, CombatAi.NoTarget, 0));
                    Assert.AreEqual(d.Rooms[room].Shape == RoomShape.Corner, e.TryDungeonPulse(out _, out _, out _));
                }
            }
            Assert.IsTrue(seen.Contains(RoomShape.Corner));
            Assert.IsTrue(seen.Contains(RoomShape.DeadEnd));
            Assert.AreEqual(terrain == "cave", seen.Contains(RoomShape.Straight));
        }

        [Test]
        public void Sea_currents_leave_the_arena_threshold_calm()
        {
            var d = RoomDungeonPlanner.Generate(42, "deep_sea", PlanetSize.Supergiant,
                new[] { "elite_swift", "elite_shielded", "elite_frenzy", "elite_aura" });
            var g = RoomDungeonGeometry.Build(d, R, AtMeters(0));
            var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
            e.SetHazardNavigation(g, false, 5f);
            float3 dir = math.normalize(math.lerp(g.ArenaGate, g.RoomCenter(d.BossRoom), 0.02f));
            Assert.That(g.RoomAt(dir), Is.EqualTo(d.BossRoom));
            e.WarnDungeonRoom(d.BossRoom, dir, 0, 1500, 2000, PlanetSize.Planet);
            Assert.That(e.DungeonDepthCue, Is.Zero);
            Assert.IsFalse(e.TryDungeonPulse(out _, out _, out _));
        }

        [Test]
        public void Mine_only_barricades_a_loop_while_guard_and_return_remain_reachable()
        {
            int loops = 0;
            for (ulong seed = 1; seed <= 24; seed++)
            {
                var d = RoomDungeonPlanner.Generate(seed, "cave", PlanetSize.Supergiant,
                    new[] { "elite_swift", "elite_shielded", "elite_frenzy", "elite_aura" });
                var g = RoomDungeonGeometry.Build(d, R, AtMeters(0));
                var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
                e.SetHazardNavigation(g, true, 5f);
                if (e.OreGate is not float3 gate) continue;
                loops++;
                Assert.IsTrue(e.HazardBlocksDoor(gate));
                for (int room = 0; room < d.Rooms.Count; room++)
                {
                    if (room == d.BossRoom) continue;
                    Assert.IsTrue(g.TryRoute(room, d.GuardRoom, true, null, out _, doorBlocked: e.HazardBlocksDoor));
                    Assert.IsTrue(g.TryRoute(room, d.EntranceRoom, true, null, out _, doorBlocked: e.HazardBlocksDoor));
                }
                e.SetHazardNavigation(null, false, 5f);
                Assert.IsNull(e.OreGate);
            }
            Assert.Positive(loops);
        }

        [Test]
        public void Mine_support_opens_only_after_two_heavy_hits_and_a_complete_warning()
        {
            for (ulong seed = 1; seed <= 24; seed++)
            {
                var d = RoomDungeonPlanner.Generate(seed, "cave", PlanetSize.Supergiant,
                    new[] { "elite_swift", "elite_shielded", "elite_frenzy", "elite_aura" });
                var g = RoomDungeonGeometry.Build(d, R, AtMeters(0));
                var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
                e.SetHazardNavigation(g, true, 5f);
                if (e.OreGate is not float3 gate) continue;
                int room = g.RoomAt(gate);
                float3 site = math.normalize(math.lerp(gate, g.RoomCenter(room), 0.45f));
                float3 east = PlanetFrame.FromUp(site).East;
                for (int n = 0; n < 2; n++)
                {
                    var caster = e.AddCreature(EncounterSide.Player, Creature("m" + n, Move("slam", 300, 5000, 0)), null,
                        math.normalize(site - east / R), 30);
                    e.Field(caster.Id, math.normalize(site - east / R), false, 0);
                    caster.Combatant.Book.Apply("acc", 0, new EffectSpec(EffectType.AccuracyMod, false, default, 100, 0, 1), 10000, 0);
                    float3 casterUp = _planet.ToDirection(caster.Position);
                    caster.Forward = math.normalize(east - casterUp * math.dot(east, casterUp));
                    var target = e.AddWildT(Creature("t" + n, Move("tap", 1, 5000, 0)), null, site, 1);
                    Assert.IsTrue(e.TryDirectCast(caster.Id, 0, target.Id, 0));
                    Assert.IsTrue(Has(e, EncounterEventKind.Hit, caster.Id, target.Id));
                    Assert.AreEqual(n == 1, e.TryDungeonPulse(out _, out _, out _));
                    Assert.IsTrue(e.OreGate.HasValue);
                }
                float3 feet = _planet.ToWorld(g.RoomCenter(room), 0);
                e.Tick(QuakeSchedule.BombWarningMs - 1, Dt, feet, Free, CombatAi.NoTarget);
                Assert.IsTrue(e.OreGate.HasValue);
                e.Tick(QuakeSchedule.BombWarningMs, Dt, feet, Free, CombatAi.NoTarget);
                Assert.IsNull(e.OreGate);
                Assert.IsFalse(e.HazardBlocksDoor(gate));
                return;
            }
            Assert.Fail("No loop generated");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Rainforest_only_dry_spans_burn_without_an_active_room_warning(bool wet)
        {
            var d = RoomDungeonPlanner.GenerateSurfaceMaze(42, "rainforest", PlanetSize.Supergiant,
                new[] { "elite_swift", "elite_shielded", "elite_frenzy", "elite_aura" }, 20f);
            var g = RoomDungeonGeometry.Build(d, R, AtMeters(0), 20f);
            var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
            e.SetHazardNavigation(g, false, 5f);
            Assert.Throws<ContractException>(() => Encounter.RoomFeatureCenter(null, 0));
            Assert.Throws<ContractException>(() => Encounter.RoomFeatureCenter(g, -1));
            float3 center = Encounter.RoomFeatureCenter(g, d.BossRoom);
            Assert.AreEqual(d.BossRoom, g.RoomAt(center));
            if (wet) e.SetWeather(WeatherProfiles.For(WeatherKind.Rain));
            var fire = Move("burn", 1, 5000, 0);
            fire.Set(Element.Fire, MoveKind.Damage, 1, null, 0, 0, 5000, 100, RangeClass.Melee,
                MoveShape.Burst, 4000, MoveMovement.None, BurstOrigin.Caster);
            var caster = e.AddCreature(EncounterSide.Player, Creature("caster", fire), null, center, 30);
            e.Field(caster.Id, center, false, 0);
            Assert.IsFalse(e.VineCut(d.BossRoom));
            Assert.IsTrue(e.TryDirectCast(caster.Id, 0, CombatAi.NoTarget, 0));
            Assert.AreEqual(!wet, e.VineCut(d.BossRoom));
            Assert.IsFalse(e.VineCut(d.EntranceRoom));
            e.SetHazardNavigation(null, false, 5f);
            Assert.IsFalse(e.VineCut(d.BossRoom));
        }

        [Test]
        public void Labyrinth_rewarns_when_occupied_and_never_closes_the_only_route()
        {
            for (ulong seed = 1; seed <= 12; seed++)
            {
                var d = RoomDungeonPlanner.GenerateSurfaceMaze(seed, "labyrinth", PlanetSize.Supergiant,
                    new[] { "elite_swift", "elite_shielded", "elite_frenzy", "elite_aura" }, 20f);
                var g = RoomDungeonGeometry.Build(d, R, AtMeters(0), 20f);
                var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
                e.SetHazardNavigation(g, true, 5f);
                for (int r = 0; r < d.Rooms.Count; r++)
                {
                    if (r == d.BossRoom || r == d.GuardRoom || r == d.EntranceRoom) continue;
                    float3 center = g.RoomCenter(r);
                    e.WarnDungeonRoom(r, center, 0, 1500, 2000, PlanetSize.Supergiant);
                    if (!e.TryDungeonPulse(out float3 gate, out _, out _)) continue;
                    Assert.That(e.ClosedPassage, Is.Null);
                    e.Tick(1500, Dt, gate, Free, CombatAi.NoTarget);
                    Assert.That(e.ClosedPassage, Is.Null, "do not close on the player's body");
                    float3 free = g.LocalToDirection(g.RoomCenterLocal(r) + new float2(4, 4));
                    float3 feet = _planet.ToWorld(free, 0f);
                    e.Tick(3000, Dt, feet, Free, CombatAi.NoTarget);
                    Assert.That(e.ClosedPassage.HasValue, Is.True);
                    Assert.That(e.HazardBlocksDoor(_planet.ToDirection(gate)), Is.True);
                    Assert.That(g.TryRoute(d.EntranceRoom, d.GuardRoom, true, null, out _, doorBlocked: e.HazardBlocksDoor), Is.True);
                    e.Tick(5000, Dt, feet, Free, CombatAi.NoTarget);
                    Assert.That(e.ClosedPassage, Is.Null);
                    return;
                }
            }
            Assert.Fail("No chamber available for a safe shift.");
        }

        [Test]
        public void Severing_the_canopy_returns_the_boss_to_a_ground_counter_window()
        {
            var d = RoomDungeonPlanner.GenerateSurfaceMaze(42, "rainforest", PlanetSize.Supergiant,
                new[] { "elite_swift", "elite_shielded", "elite_frenzy", "elite_aura" }, 20f);
            var g = RoomDungeonGeometry.Build(d, R, AtMeters(0), 20f);
            var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
            e.SetHazardNavigation(g, false, 5f);
            float3 arena = g.RoomCenter(d.BossRoom);
            float3 feet = _planet.ToWorld(arena, 0);
            var boss = e.AddBossT(Creature("b", Move("slam", 100, 60000, 0)), null, arena, 30);
            e.WarnDungeonRoom(d.BossRoom, arena, 0, 1500, 2000, PlanetSize.Planet);
            e.Tick(750, Dt, feet, Free, CombatAi.NoTarget);
            Assert.Greater(_planet.Altitude(boss.Position), Encounter.DungeonPulseRadius);
            e.DungeonImpact(-1, boss.Position, 1000, 1000, 100, false, true, 750);
            e.Tick(800, Dt, feet, Free, CombatAi.NoTarget);
            Assert.IsTrue(e.VineCut(d.BossRoom));
            Assert.IsTrue(boss.IsStaggered(800));
            Assert.AreEqual(boss.BodyRadiusM, _planet.Altitude(boss.Position), 0.01f);
            Assert.IsTrue(g.TryRoute(d.BossRoom, d.EntranceRoom, false, null, out _, doorBlocked: e.HazardBlocksDoor));
        }

        [Test]
        public void Crater_boss_landing_a_heavy_windup_telegraphs_an_eruption_at_the_hit()
        {
            var d = RoomDungeonPlanner.GenerateSurfaceMaze(42, "volcano", PlanetSize.Planet,
                new[] { "elite_swift", "elite_shielded", "elite_frenzy", "elite_aura" }, 20f);
            var g = RoomDungeonGeometry.Build(d, R, AtMeters(0), 20f);
            float3 arena = g.RoomCenter(d.BossRoom);
            var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
            var ally = e.AddCreature(EncounterSide.Player, Creature("a", Move("tap", 1, 5000, 0)), null, arena, 30);
            var boss = e.AddBossT(Creature("b", Move("slam", 400, 5000, 1600), Habit.Aggressive),
                null, math.normalize(arena + PlanetFrame.FromUp(arena).East * (2f / R)), 30);
            e.Field(ally.Id, arena, false, 0);
            boss.Combatant.Book.Apply("acc", 0, new EffectSpec(EffectType.AccuracyMod, false, default, 100, 0, 1), 10000, 0);
            e.SetHazardNavigation(g, false, 5f);
            for (long t = Dt; t <= 5000; t += Dt)
            {
                e.Tick(t, Dt, _planet.ToWorld(arena, 0f), Free, ally.Id);
                if (!Has(e, EncounterEventKind.Hit, boss.Id, ally.Id)) continue;
                Assert.GreaterOrEqual(DamageFrom(e, boss.Id, ally.Id) * 1000, ally.Combatant.MaxHp * DamageModel.HeavyImpactPermille);
                Assert.IsTrue(e.TryDungeonPulse(out float3 impact, out float progress, out _));
                Assert.AreEqual(0f, progress);
                Assert.Less(math.distance(impact, ally.Position), Encounter.DungeonPulseRadius);
                return;
            }
            Assert.Fail($"Boss did not connect. Engaged={boss.Engaged}, windup={boss.WindupSlot}, distance={math.distance(boss.Position, ally.Position)}");
        }

        [Test]
        public void Temple_preview_is_cold_and_unplugging_leaves_only_residual_heat()
        {
            var d = RoomDungeonPlanner.Generate(42, "temple", PlanetSize.Supergiant, new[] { "elite_swift" });
            var g = RoomDungeonGeometry.Build(d, R, AtMeters(0));
            var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
            e.SetHazardNavigation(g, false, 5f);
            float3 center = g.RoomCenter(d.BossRoom);
            float3 feet = _planet.ToWorld(center, 0);
            var vitals = new PlayerVitals(new PlayerVitalsConfig(1000, 600, 400, 800));
            e.AttachPlayer(vitals, 100, 100);
            int healthy = vitals.Hp;
            e.WarnDungeonRoom(d.BossRoom, center, 0, 1500, 2000, PlanetSize.Supergiant);
            e.Tick(500, Dt, feet, Free, CombatAi.NoTarget);
            Assert.AreEqual(healthy, vitals.Hp);
            var t = e.Optics;
            Assert.True(t.Sample(12, 500, out _, out float warning));
            Assert.Less(warning, 1f);
            e.TempleControl(_planet.ToWorld(t.Controls.pillar, 0), 500, true);
            Assert.False(t.Sample(12, 500, out _, out _));
            e.TempleControl(_planet.ToWorld(t.Controls.pillar, 0), 500, true);
            e.Tick(2000, Dt, feet, Free, CombatAi.NoTarget);
            Assert.Less(vitals.Hp, healthy);
            int burned = vitals.Hp;
            e.TempleControl(_planet.ToWorld(t.Controls.source, 0), 2000, true);
            e.Tick(3000, Dt, feet, Free, CombatAi.NoTarget);
            Assert.Less(vitals.Hp, burned);
            Assert.False(t.Powered);
            Assert.True(t.Sample(12, 2000, out _, out float heat));
            Assert.AreEqual(1f, heat);
            Assert.False(t.Sample(12, 5000, out _, out _));
            e.TempleControl(_planet.ToWorld(t.Controls.source, 0), 5000, true);
            e.WarnDungeonRoom(d.BossRoom, center, 5000, 1500, 2000, PlanetSize.Supergiant);
            e.TempleControl(feet, 5100, true);
            Assert.True(t.FacingReceiver);
            Assert.False(t.Sample(12, 5100, out _, out _));
            Assert.False(t.Sample(6, 5100, out _, out _));
            var burst = new HitVolume(HitVolumeKind.Circle, HitVolumeAnchor.AimPoint, 1000, 0, 0, 2000, 0, 0);
            e.AffectDungeonSurface(Element.Fire, burst, _planet.ToWorld(t.Controls.cover.Value, 0),
                PlanetFrame.FromUp(center).East, 5200);
            Assert.IsNull(t.Controls.cover);
            Assert.True(t.Sample(6, 5200, out _, out float preview));
            Assert.AreEqual(0f, preview);
            e.Tick(6700, Dt, feet, Free, CombatAi.NoTarget);
            Assert.False(t.FacingReceiver);
            Assert.True(t.Sample(6, 6700, out _, out float reflected));
            Assert.AreEqual(1f, reflected);
            e.SetHazardNavigation(null, false, 5f);
            Assert.IsNull(e.Optics);
        }

        [Test]
        public void Space_pressure_keeps_decaying_offscreen_and_support_cancels_knockback()
        {
            var d = RoomDungeonPlanner.Generate(42, "space", PlanetSize.Supergiant, new[] { "elite_swift" });
            var g = RoomDungeonGeometry.Build(d, R, AtMeters(0));
            var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
            e.SetHazardNavigation(g, false, 5f);
            int room = d.GuardRoom;
            float3 center = g.RoomCenter(room);
            float3 feet = _planet.ToWorld(center, 0);
            Assert.IsNull(e.SetSpaceRoom(-1, false, false, false));
            Assert.AreEqual(0, e.SetSpaceRoom(room, true, false, false).Value.OutwardThrustPermille);
            e.DungeonImpact(-1, feet, 150, 1000, 100, false, false, 0);
            e.Tick(Dt, Dt, feet, Free, CombatAi.NoTarget);
            Assert.Positive(math.length(e.PlayerPush));
            e.SetSpaceRoom(-1, false, false, false);
            for (int i = 2; i <= 101; i++) e.Tick(i * Dt, Dt, feet, Free, CombatAi.NoTarget);
            Assert.True(e.SetSpaceRoom(room, true, false, false).Value.IsVacuum);
            e.Tick(102 * Dt, Dt, feet, Free, CombatAi.NoTarget);
            Assert.AreEqual(0f, math.length(e.PlayerPush));
            var wild = e.AddWildT(Creature("w", Move("nip", 1, 5000, 0)), null, center, 30);
            float3 east = PlanetFrame.FromUp(center).East;
            e.SetSpaceRoom(room, false, true, false);
            float3 start = wild.Position;
            e.Knockback(wild, feet - east, east, wild.Combatant.MaxHp);
            Assert.AreEqual(start, wild.Position);
            float3 away = feet - east * 6f;
            e.Tick(103 * Dt, Dt, away, Free, CombatAi.NoTarget);
            Assert.Positive(math.dot(wild.Position - start, east));
            float3 moved = wild.Position;
            e.Tick(104 * Dt, Dt, away, Free, CombatAi.NoTarget);
            Assert.Positive(math.dot(wild.Position - moved, east));
            e.SetSpaceRoom(room, false, false, false);
            moved = wild.Position;
            e.Tick(105 * Dt, Dt, away, Free, CombatAi.NoTarget);
            Assert.Less(math.distance(moved, wild.Position), 0.001f);
        }

        [Test]
        public void Arena_control_damage_only_lasts_until_dungeon_exit()
        {
            var d = RoomDungeonPlanner.Generate(42, "space", PlanetSize.Supergiant, new[] { "elite_swift" });
            var g = RoomDungeonGeometry.Build(d, R, AtMeters(0));
            var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
            e.SetHazardNavigation(g, false, 5f);
            float3 arena = g.RoomCenter(d.BossRoom);
            var boss = e.AddBossT(Creature("b", Move("slam", 100, 60000, 0)), null, arena, 30);
            e.SetSpaceRoom(d.BossRoom, false, false, false);
            e.DungeonImpact(boss.Id, _planet.ToWorld(arena, 0), 150, 1000, 100, false, false, Dt);
            Assert.AreEqual(Dt, e.SupportLostAt);
            e.SetHazardNavigation(null, false, 5f);
            Assert.Negative(e.SupportLostAt);
        }

        [Test]
        public void Crater_boss_heavy_hit_during_a_pulse_gets_a_new_full_warning()
        {
            var d = RoomDungeonPlanner.GenerateSurfaceMaze(42, "volcano", PlanetSize.Planet,
                new[] { "elite_swift", "elite_shielded", "elite_frenzy", "elite_aura" }, 20f);
            var g = RoomDungeonGeometry.Build(d, R, AtMeters(0), 20f);
            float3 arena = g.RoomCenter(d.BossRoom);
            float3 feet = _planet.ToWorld(arena, 0);
            var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
            e.SetHazardNavigation(g, false, 5f);
            e.WarnDungeonRoom(d.BossRoom, arena, 0, 1500, 2000, PlanetSize.Planet);
            e.Tick(1500, Dt, feet, Free, CombatAi.NoTarget);
            var boss = e.AddBossT(Creature("b", Move("slam", 100, 60000, 0)), null,
                math.normalize(arena + PlanetFrame.FromUp(arena).East * (2f / R)), 30);
            // Supply a resolved heavy hit. Wild targeting and accuracy are independent of eruption scheduling.
            e.DungeonImpact(boss.Id, feet, 150, 1000, 100, false, false, 1550);
            e.Tick(1550, Dt, feet, Free, CombatAi.NoTarget);
            Assert.IsTrue(e.TryDungeonPulse(out _, out float active, out _));
            Assert.AreEqual(1f, active);
            e.Tick(3500, Dt, feet, Free, CombatAi.NoTarget);
            Assert.IsTrue(e.TryDungeonPulse(out _, out float progress, out _));
            Assert.AreEqual(0f, progress);
            e.Tick(3500 + QuakeSchedule.ForeshockMs / 2, Dt, feet, Free, CombatAi.NoTarget);
            Assert.IsTrue(e.TryDungeonPulse(out _, out progress, out _));
            Assert.AreEqual(0.5f, progress);
        }

        [Test]
        public void Ice_fissure_returns_player_to_the_previewed_stable_footing()
        {
            var d = RoomDungeonPlanner.GenerateSurfaceMaze(42, "ice_cap", PlanetSize.Supergiant,
                new[] { "elite_swift", "elite_shielded", "elite_frenzy", "elite_aura" }, 20f);
            var g = RoomDungeonGeometry.Build(d, R, AtMeters(0), 20f);
            var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
            e.AttachPlayer(new PlayerVitals(new PlayerVitalsConfig(1000, 600, 400, 800)), 100, 100);
            e.SetHazardNavigation(g, false, 5f);
            float3 arena = g.RoomCenter(d.BossRoom);
            float3 feet = _planet.ToWorld(arena, 0f);
            e.WarnDungeonRoom(d.BossRoom, arena, 3500, 1500, 2000, PlanetSize.Planet);
            e.Tick(4500, Dt, feet, Free, CombatAi.NoTarget);
            Assert.IsTrue(e.DungeonRefuge.HasValue);
            float3 target = e.DungeonRefuge.Value;
            Assert.AreEqual(float3.zero, e.PlayerPush);
            e.Tick(5000, Dt, feet, Free, CombatAi.NoTarget);
            Assert.Less(math.distance(feet + e.PlayerPush, target), 0.01f);
            e.Tick(5050, Dt, target, Free, CombatAi.NoTarget);
            Assert.AreEqual(float3.zero, e.PlayerPush);
        }

        [TestCase(PlanetSize.Moon)]
        [TestCase(PlanetSize.Planet)]
        [TestCase(PlanetSize.Supergiant)]
        public void Volcano_adds_coolable_lava_then_telegraphed_bombs(PlanetSize size)
        {
            var d = RoomDungeonPlanner.GenerateSurfaceMaze(42, "volcano", size,
                new[] { "elite_swift", "elite_shielded", "elite_frenzy", "elite_aura" }, 20f);
            var g = RoomDungeonGeometry.Build(d, R, AtMeters(0), 20f);
            float3 arena = g.SpawnPoint(d.BossRoom, 0);
            var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
            e.SetHazardNavigation(g, false, 5f, size);
            e.WarnDungeonRoom(d.BossRoom, arena, 0, 1500, 2000, size);
            Assert.That(e.CraterBomb.HasValue, Is.EqualTo(size == PlanetSize.Supergiant));
            e.Tick(1500, Dt, _planet.ToWorld(arena, 0), Free, CombatAi.NoTarget);
            Assert.That(e.TryDungeonPulse(out _, out _, out bool safe) && !safe, Is.True);
            Assert.That(e.DungeonRefuge.HasValue, Is.True);
            var water = Move("water", 1, 5000, 0);
            water.Set(Element.Water, MoveKind.Damage, 1, null, 0, 0, 5000, 100, RangeClass.Melee,
                MoveShape.Burst, 4000, MoveMovement.None, BurstOrigin.Caster);
            var caster = e.AddCreature(EncounterSide.Player, Creature("water", water), null, arena, 30);
            e.Field(caster.Id, arena, false, 1500);
            Assert.That(e.TryDirectCast(caster.Id, 0, CombatAi.NoTarget, 1500), Is.True);
            if (size == PlanetSize.Moon)
            {
                Assert.That(e.TryDungeonPulse(out _, out _, out safe) && !safe, Is.True);
                Assert.That(e.ActiveSteamCloudCount, Is.Zero);
                return;
            }
            Assert.That(e.TryDungeonPulse(out _, out _, out safe) && safe, Is.True);
            Assert.That(e.ActiveSteamCloudCount, Is.Positive);
            var heavy = e.AddCreature(EncounterSide.Player, Creature("heavy", Move("slam", 100, 5000, 0)), null, arena, 30);
            e.Field(heavy.Id, arena, false, 1550);
            heavy.Combatant.Book.Apply("acc", 0, new EffectSpec(EffectType.AccuracyMod, false, default, 100, 0, 1), 10000, 1550);
            heavy.Forward = PlanetFrame.FromUp(arena).East;
            var target = e.AddWildT(Creature("target", Move("tap", 1, 5000, 0)), null, math.normalize(arena + heavy.Forward / R), 30);
            Assert.That(e.TryDirectCast(heavy.Id, 0, target.Id, 1550), Is.True);
            Assert.That(Has(e, EncounterEventKind.Hit, heavy.Id, target.Id), Is.True);
            Assert.That(e.TryDungeonPulse(out _, out _, out safe) && !safe, Is.True);
        }

        [Test]
        public void Ice_load_counts_entry_once_even_when_the_player_stands_still()
        {
            var d = RoomDungeonPlanner.GenerateSurfaceMaze(42, "ice_cap", PlanetSize.Planet,
                new[] { "elite_swift", "elite_shielded", "elite_frenzy", "elite_aura" }, 20f);
            var g = RoomDungeonGeometry.Build(d, R, AtMeters(0), 20f);
            var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
            e.AttachPlayer(new PlayerVitals(new PlayerVitalsConfig(1000, 600, 400, 800)), 100, 100);
            e.SetHazardNavigation(g, false, 5f);
            float3 arena = g.RoomCenter(d.BossRoom);
            float3 feet = _planet.ToWorld(arena, 0f);
            e.WarnDungeonRoom(d.BossRoom, arena, 0, 1500, 2000, PlanetSize.Planet);
            e.Tick(1500, Dt, feet, Free, CombatAi.NoTarget);
            int load = e.DungeonIce.Value.AccumulatedLoadUnits;
            Assert.That(load, Is.Positive);
            for (int t = 1500 + Dt; t < 3500; t += Dt)
                e.Tick(t, Dt, feet, Free, CombatAi.NoTarget);
            Assert.That(e.DungeonIce.Value.AccumulatedLoadUnits, Is.EqualTo(load));
            Assert.That(e.DungeonIce.Value.StepCount, Is.EqualTo(1));
            Assert.That(e.DungeonIce.Value.Stability, Is.EqualTo(IceTileStability.Stable));
        }

        [Test]
        public void One_heavy_cast_hitting_two_targets_cracks_ice_only_once()
        {
            var d = RoomDungeonPlanner.Generate(42, "ice_cap", PlanetSize.Supergiant,
                new[] { "elite_swift", "elite_shielded", "elite_frenzy", "elite_aura" });
            var g = RoomDungeonGeometry.Build(d, R, AtMeters(0));
            float3 arena = g.RoomCenter(d.BossRoom);
            var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
            e.SetHazardNavigation(g, false, 5f);
            e.WarnDungeonRoom(d.BossRoom, arena, 0, 1500, 2000, PlanetSize.Planet);
            e.Tick(1500, Dt, _planet.ToWorld(arena, 0), Free, CombatAi.NoTarget);
            Assert.That(e.DungeonIce.Value.Stability, Is.EqualTo(IceTileStability.Stable));

            var slam = Move("impact", 100, 5000, 0);
            slam.Set(Element.Earth, MoveKind.Damage, 100, null, 0, 0, 5000, 100, RangeClass.Melee,
                MoveShape.Burst, 4000, MoveMovement.None, BurstOrigin.Caster);
            var caster = e.AddCreature(EncounterSide.Player, Creature("m", slam), null, arena, 30);
            e.Field(caster.Id, arena, false, 1500);
            caster.Combatant.Book.Apply("acc", 0, new EffectSpec(EffectType.AccuracyMod, false, default, 100, 0, 1), 10000, 1500);
            float3 step = PlanetFrame.FromUp(arena).East / R;
            var a = e.AddWildT(Creature("a", Move("tap", 1, 5000, 0)), null, math.normalize(arena + step), 30);
            var b = e.AddWildT(Creature("b", Move("tap", 1, 5000, 0)), null, math.normalize(arena - step), 30);
            Assert.That(e.TryDirectCast(caster.Id, 0, a.Id, 1550), Is.True);
            Assert.That(Has(e, EncounterEventKind.Hit, caster.Id, a.Id), Is.True);
            Assert.That(Has(e, EncounterEventKind.Hit, caster.Id, b.Id), Is.True);
            Assert.That(e.DungeonIce.Value.Stability, Is.EqualTo(IceTileStability.Cracked));
            Assert.That(e.DungeonIce.Value.StepCount, Is.EqualTo(1));
        }

        [Test]
        public void TryGetActiveDungeonWarning_and_ApplyAuthoritativeDamage_enforce_contracts_and_bounds()
        {
            var d = RoomDungeonPlanner.Generate(42, "deep_sea", PlanetSize.Planet,
                new[] { "elite_swift", "elite_shielded", "elite_frenzy", "elite_aura" });
            var g = RoomDungeonGeometry.Build(d, R, AtMeters(0));
            var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
            Assert.That(e.TryGetActiveDungeonWarning(out _), Is.False);

            e.SetHazardNavigation(g, false, 5f);
            float3 arena = g.RoomCenter(d.BossRoom);
            e.WarnDungeonRoom(d.BossRoom, arena, 100, 1500, 2000, PlanetSize.Planet);
            Assert.That(e.TryGetActiveDungeonWarning(out Encounter.DungeonWarningSnapshot w), Is.True);
            Assert.That(w.Room, Is.EqualTo(d.BossRoom));
            Assert.That(math.distance(w.Direction, arena), Is.LessThan(0.0001f));
            Assert.That(w.RadiusM, Is.EqualTo(e.DungeonWarningRadius));
            Assert.That(w.LeadMs, Is.EqualTo(1500));
            Assert.That(w.StartMs, Is.EqualTo(1600));
            Assert.That(w.EndMs, Is.EqualTo(3600));
            Assert.That(w.IsSafe, Is.False);
            Assert.That(w.DepthCueSign, Is.InRange(-1, 1));

            EncounterUnit boss = e.AddBossT(Creature("b", Move("tap", 1, 5000, 0)), null, arena, 30);
            int maxHp = boss.Combatant.MaxHp;
            Assert.Throws<ContractException>(() => boss.Combatant.ApplyAuthoritativeDamage(-1, 100));
            Assert.That(boss.Combatant.ApplyAuthoritativeDamage(0, 100), Is.EqualTo(0));
            Assert.That(boss.Combatant.ApplyAuthoritativeDamage(25, 100), Is.EqualTo(25));
            Assert.That(boss.Combatant.Hp, Is.EqualTo(maxHp - 25));
            Assert.That(boss.Combatant.ApplyAuthoritativeDamage(maxHp * 2, 100), Is.EqualTo(maxHp - 25));
            Assert.That(boss.Combatant.IsFainted, Is.True);
            Assert.Throws<ContractException>(() => boss.Combatant.ApplyAuthoritativeDamage(1, 100));
        }

        [Test]
        public void Boss_rechecks_a_live_hostile_field_and_resolves_after_expiry()
        {
            var dungeon = RoomDungeonPlanner.Generate(42, "volcano", PlanetSize.Supergiant,
                new[] { "elite_swift", "elite_shielded", "elite_frenzy", "elite_aura" });
            var geometry = RoomDungeonGeometry.Build(dungeon, R, AtMeters(0));
            float3 arena = geometry.RoomCenter(dungeon.BossRoom);
            float3 feet = _planet.ToWorld(arena, 0f);
            float3 offset = PlanetFrame.FromUp(arena).East * (2f / R);
            var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
            MoveDef field = Move("fire_field", 1, 60000, 0);
            field.Set(Element.Fire, MoveKind.Damage, 1, null, 0, 3500, 60000, 100, RangeClass.Mid,
                MoveShape.Field, 12000, MoveMovement.None, BurstOrigin.Caster);
            EncounterUnit mine = e.AddCreature(EncounterSide.Player, Creature("m", Move("tap", 1, 5000, 0)), null, arena, 30);
            e.Field(mine.Id, arena, false, 0);
            e.AddWildT(Creature("caster", field, Habit.Aggressive), null, math.normalize(arena - offset), 30);
            e.Tick(Dt, Dt, feet, Free, mine.Id);
            Assert.That(e.ActiveFieldCount, Is.EqualTo(1));
            EncounterUnit boss = e.AddBossT(Creature("b", Move("slam", 1, 5000, 400), Habit.Aggressive),
                null, math.normalize(arena + offset), 30);
            e.SetHazardNavigation(geometry, false, 5f);
            e.Tick(2 * Dt, Dt, feet, Free, mine.Id);
            Assert.That(boss.WindupSlot, Is.Not.EqualTo(EncounterUnit.NoWindup));
            long first = boss.WindupEndsAtMs;
            e.Tick(first, Dt, feet, Free, mine.Id);
            Assert.That(boss.WindupStartedAtMs, Is.EqualTo(first), "the field covers the escape route");
            Assert.That(Has(e, EncounterEventKind.Hit, boss.Id), Is.False);
            for (int retry = 0; retry < 10 && boss.WindupSlot != EncounterUnit.NoWindup; retry++)
                e.Tick(boss.WindupEndsAtMs, Dt, feet, Free, mine.Id);
            Assert.That(e.ActiveFieldCount, Is.Zero);
            Assert.That(boss.WindupSlot, Is.EqualTo(EncounterUnit.NoWindup));
            Assert.That(Has(e, EncounterEventKind.Hit, boss.Id) || Has(e, EncounterEventKind.Miss, boss.Id), Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Separated_party_defers_boss_until_a_full_new_warning_after_unlock(bool field)
        {
            var dungeon = RoomDungeonPlanner.Generate(42, "volcano", PlanetSize.Supergiant,
                new[] { "elite_swift", "elite_shielded", "elite_frenzy", "elite_aura" });
            var geometry = RoomDungeonGeometry.Build(dungeon, R, AtMeters(0));
            var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
            float3 arena = geometry.RoomCenter(dungeon.BossRoom);
            float3 guard = geometry.RoomCenter(dungeon.GuardRoom);
            float3 feet = _planet.ToWorld(guard, 0f);
            MoveDef move = Move("slam", 1, 5000, 1600);
            if (field)
            {
                move.Set(Element.Fire, MoveKind.Damage, 1, null, 0, 3500, 60000, 100, RangeClass.Mid,
                    MoveShape.Field, 12000, MoveMovement.None, BurstOrigin.Caster);
                move.SetWindup(1600);
            }
            EncounterUnit mine = e.AddCreature(EncounterSide.Player, Creature("m", Move("tap", 1, 5000, 0)), null, arena, 30);
            EncounterUnit boss = e.AddBossT(Creature("b", move, Habit.Aggressive), null,
                math.normalize(arena + PlanetFrame.FromUp(arena).East * (2f / R)), 30);
            e.Field(mine.Id, arena, false, 0);
            e.SetHazardNavigation(geometry, false, 5f);
            for (long t = Dt; t <= 3000; t += Dt)
            {
                e.Tick(t, Dt, _planet.ToWorld(arena, 0f), Free, mine.Id);
                if (boss.WindupSlot == EncounterUnit.NoWindup) continue;
                Assert.Throws<ContractException>(() => e.TryFieldWarning(-1, out _, out _));
                Assert.Throws<ContractException>(() => e.TryFieldWarning(e.Units.Count, out _, out _));
                Assert.That(e.TryFieldWarning(boss.Id, out float3 anchor, out float radius), Is.EqualTo(field));
                if (field)
                {
                    Assert.That(geometry.RoomAt(_planet.ToDirection(anchor)), Is.EqualTo(dungeon.BossRoom));
                    Assert.That(radius, Is.Positive);
                }
                long first = boss.WindupEndsAtMs;
                long lead = first - boss.WindupStartedAtMs;
                e.SetHazardNavigation(geometry, true, 5f);
                e.Tick(first, Dt, feet, Free, mine.Id);
                Assert.That(boss.WindupStartedAtMs, Is.EqualTo(first));
                Assert.That(boss.WindupEndsAtMs, Is.EqualTo(first + lead));
                Assert.That(Has(e, EncounterEventKind.Cast, boss.Id), Is.True);
                Assert.That(Has(e, EncounterEventKind.Hit, boss.Id), Is.False);
                Assert.That(e.ActiveFieldCount, Is.Zero);
                e.SetHazardNavigation(geometry, false, 5f);
                e.Tick(first + lead - 1, Dt, _planet.ToWorld(arena, 0f), Free, mine.Id);
                Assert.That(boss.WindupSlot, Is.Not.EqualTo(EncounterUnit.NoWindup));
                e.Tick(first + lead, Dt, _planet.ToWorld(arena, 0f), Free, mine.Id);
                Assert.That(boss.WindupSlot, Is.EqualTo(EncounterUnit.NoWindup));
                Assert.That(e.ActiveFieldCount, Is.EqualTo(field ? 1 : 0));
                Assert.That(e.TryFieldWarning(boss.Id, out _, out _), Is.False);
                if (field)
                {
                    Assert.That(e.HazardBlocksDoor(arena), Is.True);
                    e.Tick(first + lead + move.FieldDurationMs, Dt, feet, Free, mine.Id);
                    Assert.That(e.HazardBlocksDoor(arena), Is.False);
                }
                return;
            }
            Assert.Fail("boss never cast");
        }

        [Test]
        public void A_boss_windup_is_scaled_by_boss_windup_permille()
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 5);
            EncounterUnit mine = e.AddCreature(EncounterSide.Player, Creature("m", Move("tap", 1, 5000, 0)), null, AtMeters(0f), 30);
            EncounterUnit boss = e.AddBossT(Creature("b", Move("slam", 1, 5000, 400), Habit.Aggressive), null, AtMeters(2f), 30);
            e.Field(mine.Id, AtMeters(0f), false, 0);
            float3 feet = _planet.ToWorld(AtMeters(0f), 0f);
            for (long t = Dt; t <= 3000; t += Dt)
            {
                e.Tick(t, Dt, feet, Free, mine.Id);
                if (Has(e, EncounterEventKind.Cast, boss.Id))
                {
                    Assert.That(boss.WindupEndsAtMs - t, Is.EqualTo(400L * _balance.BossWindupPermille / 1000));
                    return;
                }
            }

            Assert.Fail("boss never cast");
        }

        [Test]
        public void Recalling_a_unit_mid_windup_cancels_it_and_refunds_the_cooldown()
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 3);
            EncounterUnit mine = e.AddCreature(EncounterSide.Player, Creature("m", Move("slow", 5, 5000, 1000)), null, AtMeters(0f), 30);
            e.AddWildT(Creature("w", Move("nip", 1, 5000, 0)), null, AtMeters(1.5f), 30);
            e.Field(mine.Id, AtMeters(0f), false, 0);
            float3 feet = _planet.ToWorld(AtMeters(0f), 0f);
            long t = Dt;
            for (; t <= 3000 && mine.WindupSlot == EncounterUnit.NoWindup; t += Dt)
            {
                e.Tick(t, Dt, feet, Free, mine.Id);
            }

            Assert.That(mine.WindupSlot, Is.EqualTo(0), "mine must be winding up");
            // Z-A post-cast cooldown starts when windup resolves, not when windup begins.
            Assert.That(mine.Combatant.Cooldowns.IsReady(0, t), Is.True);
            e.Unfield(mine.Id);
            e.Tick(t, Dt, feet, Free, CombatAi.NoTarget);
            Assert.That(Has(e, EncounterEventKind.Interrupted, mine.Id), Is.True);
            Assert.That(mine.WindupSlot, Is.EqualTo(EncounterUnit.NoWindup));
            Assert.That(mine.Combatant.Cooldowns.IsReady(0, t), Is.True, "Z-A / Q-C52: an interrupted windup leaves cooldown ready");
        }

        [Test]
        public void A_full_gauge_staggers_interrupts_blocks_casts_raises_damage_and_knocks_back()
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 11);
            // The wild winds up long enough that mine's first hit lands mid-windup.
            EncounterUnit wild = e.AddWildT(Creature("w", Move("charge", 1, 100, 2000)), null, AtMeters(1.5f), 30);
            int maxHp = wild.Combatant.MaxHp;
            // ~40 % of max HP per hit (mastery 15 %, resist 0, scaled for level 30): above the 30 % gauge and the 15 % knockback line.
            int power = (int)((long)maxHp * 40 * LevelCurve.PpmOne / (123 * LevelCurve.Ppm(30)));
            EncounterUnit mine = e.AddCreature(EncounterSide.Player, Creature("m", Move("smash", power, 1000, 300)), null, AtMeters(0f), 30);
            e.Field(mine.Id, AtMeters(0f), false, 0);
            float3 feet = _planet.ToWorld(AtMeters(0f), 0f);

            int firstDamage = -1;
            long staggerEnds = -1;
            float gapBefore = ArcM(mine.Position, wild.Position);
            for (long t = Dt; t <= 6000; t += Dt)
            {
                gapBefore = firstDamage < 0 ? ArcM(mine.Position, wild.Position) : gapBefore;
                e.Tick(t, Dt, feet, Free, mine.Id);
                int damage = DamageFrom(e, mine.Id, wild.Id);
                if (firstDamage < 0)
                {
                    if (damage < 0) continue;
                    firstDamage = damage;
                    Assert.That(Has(e, EncounterEventKind.Staggered, mine.Id, wild.Id), Is.True);
                    Assert.That(wild.IsStaggered(t), Is.True);
                    staggerEnds = wild.StaggeredUntilMs;
                    Assert.That(staggerEnds, Is.EqualTo(t + _balance.Stagger.DurationMs));
                    Assert.That(Has(e, EncounterEventKind.Interrupted, wild.Id), Is.True, "stagger cancels the windup");
                    Assert.That(wild.WindupSlot, Is.EqualTo(EncounterUnit.NoWindup));
                    Assert.That(wild.Combatant.Cooldowns.IsReady(0, t), Is.True, "and refunds its cooldown");
                    Assert.That(ArcM(mine.Position, wild.Position) - gapBefore, Is.GreaterThan(1.0f), "heavy hit knocks back");
                    continue;
                }

                if (t < staggerEnds)
                {
                    Assert.That(Has(e, EncounterEventKind.Cast, wild.Id), Is.False, "a staggered unit cannot cast");
                    if (damage >= 0)
                    {
                        int expected = (firstDamage * (100 + _balance.Stagger.DamageTakenBonusPercent) + 50) / 100;
                        Assert.That(damage, Is.EqualTo(System.Math.Min(expected, damage + wild.Combatant.Hp)),
                            "staggered targets take the bonus");
                        Assert.That(Has(e, EncounterEventKind.Staggered, mine.Id, wild.Id), Is.False, "no chained stagger");
                        return;
                    }
                }
            }

            Assert.Fail("expected a first hit and a second hit inside the stagger window");
        }

        [Test]
        public void The_gauge_drains_after_the_regen_delay()
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 2);
            EncounterUnit wild = e.AddWildT(Creature("w", Move("nip", 1, 5000, 0), Habit.Avoidant),
                null, AtMeters(1.5f), 30);
            wild.StaggerGaugeMilli = 1000L * _balance.Stagger.CapacityHp(wild.Combatant.MaxHp) / 2;
            wild.LastDamagedMs = 0;
            long half = wild.StaggerGaugeMilli;
            float3 feet = _planet.ToWorld(AtMeters(300f), 0f);
            long t = Dt;
            for (; t < _balance.Stagger.RegenDelayMs; t += Dt) e.Tick(t, Dt, feet, Free, CombatAi.NoTarget);
            Assert.That(wild.StaggerGaugeMilli, Is.EqualTo(half), "no drain before the delay");
            for (; t <= _balance.Stagger.RegenDelayMs + 10000; t += Dt) e.Tick(t, Dt, feet, Free, CombatAi.NoTarget);
            Assert.That(wild.StaggerGaugeMilli, Is.EqualTo(0));
        }

        [Test]
        public void Bosses_are_not_knocked_back()
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 9);
            EncounterUnit boss = e.AddBossT(Creature("b", Move("nip", 1, 5000, 0), Habit.Avoidant), null, AtMeters(1.5f), 1);
            int power = boss.Combatant.MaxHp * 20 / 115;
            EncounterUnit mine = e.AddCreature(EncounterSide.Player, Creature("m", Move("smash", power, 1000, 0)), null, AtMeters(0f), 30);
            e.Field(mine.Id, AtMeters(0f), false, 0);
            e.Provoke(boss.Id);
            float3 feet = _planet.ToWorld(AtMeters(0f), 0f);
            for (long t = Dt; t <= 3000; t += Dt)
            {
                float3 before = boss.Position;
                e.Tick(t, Dt, feet, new AiCommand(AiCommandKind.Focus, boss.Id), mine.Id);
                if (DamageFrom(e, mine.Id, boss.Id) > 0)
                {
                    Assert.That(ArcM(before, boss.Position), Is.LessThan(0.5f), "a boss holds its ground");
                    return;
                }
            }

            Assert.Fail("mine never hit the boss");
        }

        [Test]
        public void Refund_and_bonus_contracts()
        {
            var cds = new MoveCooldowns(2);
            cds.Start(0, 100, 1000);
            cds.Refund(0, 200);
            Assert.That(cds.IsReady(0, 200), Is.True);
            cds.Refund(1, 300);
            Assert.That(cds.ReadyAtMs(1), Is.EqualTo(0), "a ready slot is unchanged");
            Assert.Throws<ContractException>(() => cds.Refund(2, 300));
            Assert.Throws<ContractException>(() => cds.Refund(0, 100), "time may not go back");

            var e = new Encounter(_planet, _balance, new FlatSurface(), 1);
            EncounterUnit a = e.AddCreature(EncounterSide.Player, Creature("a", Move("tap", 10, 1000, 0)), null, AtMeters(0f), 30);
            EncounterUnit b = e.AddWildT(Creature("b", Move("nip", 1, 1000, 0)), null, AtMeters(1f), 30);
            Assert.That(a.Combatant.BeginCast(0, a.Moves[0], 10, out CastContext ctx), Is.EqualTo(CastResult.Accepted));
            var rng = new Pcg32(1, 'C');
            Assert.Throws<ContractException>(() => b.Combatant.ReceiveHostile(ctx, true, ref rng, 10, -1));
            Assert.Throws<ContractException>(() => b.Combatant.ReceiveHostile(ctx, true, ref rng, 10, 1001));

            Assert.Throws<ContractException>(() => new StaggerTuning(0, 0, 0, 1, 0, 1, 0));
            Assert.Throws<ContractException>(() => new StaggerTuning(300, 0, 0, 0, 0, 1, 0));
            Assert.Throws<ContractException>(() => new StaggerTuning(300, 0, 0, 1, 0, 1, 36001));
            Assert.That(new StaggerTuning(300, 0, 0, 1, 0, 1, 0).CapacityHp(1), Is.EqualTo(1));
            Assert.Throws<ContractException>(() => ((MoveDef)_created[0]).SetWindup(MoveDef.MaxWindupMs + 1));
        }
    }
}
