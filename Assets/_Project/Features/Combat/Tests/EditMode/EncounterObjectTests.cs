using System.Collections.Generic;
using System.IO;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Planet;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Combat.Tests
{
    // REQ: docs/design/destructibles.md#誰能打 — move volumes hit scene objects; objects never roll on the combat stream.
    public sealed class EncounterObjectTests
    {
        private sealed class FlatSurface : IEncounterSurface
        {
            public float GroundAltitude(float3 direction) => 0f;

            public bool IsSea(float3 direction) => false;

            public bool IsBlocked(float3 direction, float clearanceM) => false;
        }

        // A building footprint: blocks bodies within FootprintM of its ground point, like LayoutClearance.
        private sealed class WallSurface : IEncounterSurface
        {
            public float3 Center;
            public float FootprintM;
            public float Radius;

            public float GroundAltitude(float3 direction) => 0f;

            public bool IsSea(float3 direction) => false;

            public bool IsBlocked(float3 direction, float clearanceM) =>
                math.distance(direction, Center) * Radius < FootprintM + clearanceM;
        }

        private sealed class ListIndex : IDestructibleIndex
        {
            public readonly List<DestructibleCandidate> Items = new List<DestructibleCandidate>();

            public float MaxHitRadiusM { get; set; } = 1f;

            public void Query(float3 worldPoint, float radiusM, List<DestructibleCandidate> into)
            {
                foreach (DestructibleCandidate c in Items)
                {
                    if (math.distance(c.Center, worldPoint) <= radiusM)
                    {
                        into.Add(c);
                    }
                }
            }
        }

        private const float R = 640f;
        private const int Dt = 50;
        private static readonly AiCommand Free = new AiCommand(AiCommandKind.Free, CombatAi.NoTarget);
        private readonly List<Object> _created = new List<Object>();
        private PlanetConfig _planet;
        private CombatBalance _balance;

        private static Substance Wood()
        {
            var resist = new int[10];
            resist[(int)Element.Fire] = -50;
            return new Substance("wood", Element.Wood, Flammability.Slow, false, Brittleness.Never, 900, 900, 1000, resist);
        }

        private static EnvMaterials Env()
        {
            Substance wood = Wood();
            var stone = new Substance("stone", Element.Earth, Flammability.None, false, Brittleness.Frozen, 900, 2500, 2000, new int[10]);
            var none = new int[10];
            Substance S(string id, Element e) => new Substance(id, e, Flammability.None, false, Brittleness.Never, 500, 900, 300, none);
            var ground = new[] { S("metal", Element.Metal), wood, S("pectin", Element.Water), S("charcoal", Element.Fire), stone,
                S("ice", Element.Ice), S("cloth", Element.Wind), S("chip", Element.Thunder), null, null };
            var buildings = new Composition[EnvMaterials.BuildingMaterialCount];
            for (int i = 0; i < buildings.Length; i++)
            {
                buildings[i] = Composition.Of(stone);
            }

            return new EnvMaterials(100, 250, 150, 5000, 200, 150, 200, new VolumeChance(1000, 0, 1000),
                new VolumeChance(0, 0, 0), 30, 500, buildings, ground, stone);
        }

        [SetUp]
        public void SetUp()
        {
            _planet = new PlanetConfig(R, float3.zero);
            _balance = CombatBalance.FromJson(File.ReadAllText(BalanceFixture.RepoPath("Data", "balance.json")));
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in _created)
            {
                Object.DestroyImmediate(o);
            }

            _created.Clear();
        }

        private CreatureDef FireBrawler() => Brawler(Element.Fire);

        private CreatureDef Brawler(Element element)
        {
            var m = ScriptableObject.CreateInstance<MoveDef>();
            _created.Add(m);
            m.SetId("move_fire_front");
            m.Set(element, MoveKind.Damage, 40, null, 0, 0, 1500, 100, RangeClass.Melee, MoveShape.Front, 2000,
                MoveMovement.None, BurstOrigin.Caster);
            var c = ScriptableObject.CreateInstance<CreatureDef>();
            _created.Add(c);
            c.SetId("brawler");
            TestWild.WithHabit(c, Habit.Dominant).Set("line_brawler", CreatureStage.Juvenile, CreatureSizeClass.M, AiStyle.Charge, null, null, 0,
                new List<EvolutionMaterial>(), new int[10], new List<ElementValue> { new ElementValue(Element.Fire, 15) },
                new CreatureStats(78, 25, 25, 25, 25, 25), m, null, "{}", false);
            return c;
        }

        private static float3 At(float alongM) => new float3(math.sin(alongM / R), math.cos(alongM / R), 0f);

        private float3 Ground(float alongM, float upM = 0.5f) => _planet.ToWorld(At(alongM), upM);

        private Encounter Fight(out float3 player)
        {
            var e = new Encounter(_planet, _balance, new FlatSurface(), 7);
            EncounterUnit wild = e.AddWildT(FireBrawler(), null, At(0f), 10);
            e.AttachPlayer(new PlayerVitals(new PlayerVitalsConfig(1_000_000, 600, 400, 800)), 100, 100);
            e.Provoke(wild.Id);
            player = _planet.ToWorld(At(3f), 0f);
            return e;
        }

        private static List<ObjectEvent> Run(Encounter e, float3 player, long untilMs)
        {
            var all = new List<ObjectEvent>();
            for (long now = Dt; now <= untilMs; now += Dt)
            {
                e.Tick(now, Dt, player, Free, CombatAi.NoTarget);
                all.AddRange(e.ObjectEvents);
            }

            return all;
        }

        [Test]
        public void A_fire_move_burns_a_small_tree_in_its_path_and_it_drops_a_fire_material()
        {
            Encounter e = Fight(out float3 player);
            var index = new ListIndex();
            index.Items.Add(new DestructibleCandidate(42, Ground(1.5f), 0.5f, Composition.Of(Wood()), 50));
            var table = new DestructibleTable(Env());
            e.AttachDestructibles(table, index, _ => false);

            List<ObjectEvent> events = Run(e, player, 6000);
            int destroyed = events.FindIndex(ev => ev.Kind == ObjectEventKind.Destroyed);
            Assert.That(destroyed, Is.GreaterThan(0), "the swing must reach the tree");
            ObjectEvent hit = events[destroyed - 1];
            Assert.That(hit.Kind, Is.EqualTo(ObjectEventKind.Hit));
            Assert.That(hit.ObjectId, Is.EqualTo(42));
            Assert.That(hit.Damage, Is.GreaterThan(0));
            ObjectEvent d = events[destroyed];
            Assert.That(d.Cause, Is.EqualTo(DestroyCause.Burnt));
            Assert.That(d.Drop.Element, Is.EqualTo(Element.Fire));
            Assert.That(d.Drop.Material, Is.True, "fixture drop chance is 100%");
            Assert.That(d.Drop.Shadow, Is.False, "daytime");
            Assert.That(events.Count, Is.EqualTo(destroyed + 1), "a destroyed object is never hit again");
            Assert.That(table.IsDestroyed(42), Is.True);
        }

        // REQ: destructibles.md#傷害 (Q-C77) — the caster's life skill on its substance: ×2 damage and the break is a harvest.
        [Test]
        public void A_caster_with_the_matching_life_skill_deals_double_and_its_break_is_a_harvest()
        {
            int FirstHit(FieldUtility[] utilities)
            {
                Encounter e = Fight(out float3 player);
                e.SetHarvestUtilities(0, utilities);
                var index = new ListIndex();
                index.Items.Add(new DestructibleCandidate(9, Ground(1.5f), 0.5f, Composition.Of(Wood()), 1_000_000));
                e.AttachDestructibles(new DestructibleTable(Env()), index, _ => false);
                return Run(e, player, 6000).Find(ev => ev.Kind == ObjectEventKind.Hit).Damage;
            }

            int plain = FirstHit(new FieldUtility[0]);
            int other = FirstHit(new[] { FieldUtility.MagnetPickupDouble });
            int skilled = FirstHit(new[] { FieldUtility.ForageBerries });
            Assert.That(plain, Is.GreaterThan(0));
            Assert.That(other, Is.EqualTo(plain), "a skill for another substance gives nothing");
            Assert.That(skilled, Is.InRange(plain * 2 - 1, plain * 2 + 1), "×2 with one rounding");

            List<ObjectEvent> Small(FieldUtility[] utilities)
            {
                Encounter e = Fight(out float3 player);
                e.SetHarvestUtilities(0, utilities);
                var index = new ListIndex();
                index.Items.Add(new DestructibleCandidate(42, Ground(1.5f), 0.5f, Composition.Of(Wood()), 50));
                e.AttachDestructibles(new DestructibleTable(Env()), index, _ => false);
                return Run(e, player, 6000);
            }

            ObjectEvent harvested = Small(new[] { FieldUtility.ForageBerries }).Find(ev => ev.Kind == ObjectEventKind.Destroyed);
            Assert.That(harvested.ObjectId, Is.EqualTo(42));
            Assert.That(harvested.Harvested, Is.True);
            Assert.That(harvested.SourceId, Is.EqualTo(0));
            Assert.That(Small(new FieldUtility[0]).Find(ev => ev.Kind == ObjectEventKind.Destroyed).Harvested, Is.False);
            Assert.Throws<ContractException>(() => Fight(out _).SetHarvestUtilities(0, null));
        }

        // REQ: planet-world.md#礦物 (Q-W66) — earth and metal moves mine every mineral without the life skill.
        [Test]
        public void An_earth_move_breaking_a_mineral_is_a_mined_harvest_and_other_elements_are_not()
        {
            ObjectEvent Break(Element element, bool mineral)
            {
                CreatureDef c = Brawler(element);
                var e = new Encounter(_planet, _balance, new FlatSurface(), 7);
                EncounterUnit wild = e.AddWildT(c, null, At(0f), 10);
                e.AttachPlayer(new PlayerVitals(new PlayerVitalsConfig(1_000_000, 600, 400, 800)), 100, 100);
                e.Provoke(wild.Id);
                var index = new ListIndex();
                index.Items.Add(new DestructibleCandidate(42, Ground(1.5f), 0.5f, Composition.Of(Wood()), 50, mineral));
                e.AttachDestructibles(new DestructibleTable(Env()), index, _ => false);
                return Run(e, _planet.ToWorld(At(3f), 0f), 6000).Find(ev => ev.Kind == ObjectEventKind.Destroyed);
            }

            ObjectEvent earth = Break(Element.Earth, true);
            Assert.That(earth.ObjectId, Is.EqualTo(42));
            Assert.That(earth.Mined && earth.Harvested, Is.True);
            Assert.That(Break(Element.Metal, true).Mined, Is.True);
            ObjectEvent fire = Break(Element.Fire, true);
            Assert.That(fire.Mined || fire.Harvested, Is.False);
            ObjectEvent plain = Break(Element.Earth, false);
            Assert.That(plain.Mined || plain.Harvested, Is.False, "an earth move does not mine a non-mineral");
            Assert.That(HarvestRules.MinesByMove(Element.Earth) && HarvestRules.MinesByMove(Element.Metal), Is.True);
            Assert.That(HarvestRules.MinesByMove(Element.Fire) || HarvestRules.MinesByMove(Element.Light), Is.False);
            Assert.Throws<ContractException>(() =>
                new DestructibleCandidate(1, Ground(1f), 0.5f, Composition.Of(Wood()), 50, false, Element.Fire));
        }

        [Test]
        public void Harvest_rules_match_the_design_table()
        {
            Assert.That(HarvestRules.Harvests(FieldUtility.MagnetPickupDouble, "metal"), Is.True);
            Assert.That(HarvestRules.Harvests(FieldUtility.DropRateUp, "stone"), Is.True);
            Assert.That(HarvestRules.Harvests(FieldUtility.DropRateUp, "crystal"), Is.True);
            Assert.That(HarvestRules.Harvests(FieldUtility.ForageBerries, "wood"), Is.True);
            Assert.That(HarvestRules.Harvests(FieldUtility.ForageBerries, "plant"), Is.True);
            Assert.That(HarvestRules.Harvests(FieldUtility.ForageBerries, "stone"), Is.False);
            Assert.That(HarvestRules.Harvests(FieldUtility.OpenObstacle, "stone"), Is.False, "only the gathering skills");
            Assert.That(HarvestRules.Harvests(FieldUtility.None, "wood"), Is.False);
            Assert.That(HarvestRules.AnyHarvests(new[] { FieldUtility.None, FieldUtility.DropRateUp }, "crystal"), Is.True);
            Assert.That(HarvestRules.AnyHarvests(new FieldUtility[0], "wood"), Is.False);
            Assert.Throws<ContractException>(() => HarvestRules.Harvests(FieldUtility.ForageBerries, null));
            Assert.Throws<ContractException>(() => HarvestRules.AnyHarvests(null, "wood"));
        }

        [Test]
        public void Apply_hit_rejects_a_harvest_multiplier_outside_its_domain()
        {
            var table = new DestructibleTable(Env());
            int i = table.Register(1, Composition.Of(Wood()), 1000, Ground(1f));
            Assert.Throws<ContractException>(() => table.ApplyHit(i, Element.Earth, 10, 0, 0, 999));
            Assert.Throws<ContractException>(() => table.ApplyHit(i, Element.Earth, 10, 0, 0, 10001));
        }

        [Test]
        public void A_big_burning_tree_burns_out_on_its_own()
        {
            Encounter e = Fight(out float3 player);
            var index = new ListIndex();
            index.Items.Add(new DestructibleCandidate(7, Ground(1.5f), 0.5f, Composition.Of(Wood()), 100_000));
            var table = new DestructibleTable(Env());
            e.AttachDestructibles(table, index, _ => true);

            // One tick of fighting ignites it; then the character leaves so nothing hits it again.
            List<ObjectEvent> events = Run(e, player, 3000);
            Assert.That(events.Exists(ev => (ev.Reactions & ObjectReaction.Ignited) != 0), Is.True);
            index.Items.Clear();
            var later = new List<ObjectEvent>();
            for (long now = 3000 + Dt; now <= 20_000; now += Dt)
            {
                e.Tick(now, Dt, player, Free, CombatAi.NoTarget);
                later.AddRange(e.ObjectEvents);
            }

            ObjectEvent burnt = later.Find(ev => ev.Kind == ObjectEventKind.Destroyed);
            Assert.That(burnt.ObjectId, Is.EqualTo(7));
            Assert.That(burnt.SourceId, Is.EqualTo(Encounter.NoSource));
            Assert.That(burnt.Cause, Is.EqualTo(DestroyCause.Burnt));
        }

        [Test]
        public void Objects_do_not_change_the_combat_roll_order()
        {
            Encounter plain = Fight(out float3 player);
            Encounter withObjects = Fight(out _);
            var index = new ListIndex();
            index.Items.Add(new DestructibleCandidate(1, Ground(1.5f), 0.5f, Composition.Of(Wood()), 100_000));
            withObjects.AttachDestructibles(new DestructibleTable(Env()), index, _ => false);
            int objectEvents = 0, scorched = 0;
            for (long now = Dt; now <= 4000; now += Dt)
            {
                withObjects.Tick(now, Dt, player, Free, CombatAi.NoTarget);
                objectEvents += withObjects.ObjectEvents.Count;
                foreach (EncounterEvent ev in withObjects.Events)
                {
                    if (ev.Kind == EncounterEventKind.Scorched && ev.TargetId == 0) scorched += ev.Amount;
                }
            }

            Assert.That(objectEvents, Is.GreaterThan(0));
            Run(plain, player, 4000);
            Assert.That(withObjects.RngForTests.NextUInt(), Is.EqualTo(plain.RngForTests.NextUInt()));
            // REQ: destructibles.md#延燒 — the only HP difference is the flames of the tree it set alight, which roll nothing.
            Assert.That(withObjects.Units[0].Combatant.Hp, Is.EqualTo(plain.Units[0].Combatant.Hp - scorched));
        }

        [Test]
        public void Attach_contract_violations_throw()
        {
            Encounter e = Fight(out float3 player);
            var table = new DestructibleTable(Env());
            var index = new ListIndex();
            Assert.Throws<ContractException>(() => e.AttachDestructibles(null, index, _ => false));
            Assert.Throws<ContractException>(() => e.AttachDestructibles(table, null, _ => false));
            Assert.Throws<ContractException>(() => e.AttachDestructibles(table, index, null));
            e.AttachDestructibles(table, index, _ => false);
            Assert.Throws<ContractException>(() => e.AttachDestructibles(table, index, _ => false));

            Encounter started = Fight(out _);
            started.Tick(Dt, Dt, player, Free, CombatAi.NoTarget);
            Assert.Throws<ContractException>(() => started.AttachDestructibles(table, index, _ => false));
            Assert.That(started.ObjectEvents.Count, Is.EqualTo(0));
        }

        private static readonly AiCommand OnObject = new AiCommand(AiCommandKind.Focus, Encounter.ObjectTargetId);

        // Main at 0 m, support at -2 m, character at -3 m; nothing wild, so only the focused object can be fought.
        private Encounter Team(IEncounterSurface surface, out float3 player, out int main, out int support)
        {
            var e = new Encounter(_planet, _balance, surface, 7);
            main = e.AddCreature(EncounterSide.Player, FireBrawler(), null, At(0f), 10).Id;
            e.Field(main, At(0f), false, 0);
            support = e.AddCreature(EncounterSide.Player, FireBrawler(), null, At(-2f), 10).Id;
            e.Field(support, At(-2f), false, 0);
            player = _planet.ToWorld(At(-3f), 0f);
            return e;
        }

        private static List<ObjectEvent> RunFocus(Encounter e, float3 player, int main, long fromMs, long untilMs)
        {
            var all = new List<ObjectEvent>();
            for (long now = fromMs; now <= untilMs; now += Dt)
            {
                e.Tick(now, Dt, player, OnObject, main);
                all.AddRange(e.ObjectEvents);
            }

            return all;
        }

        [Test]
        public void Focus_on_an_object_sends_the_main_to_hit_it_and_the_support_never_does()
        {
            Encounter e = Team(new FlatSurface(), out float3 player, out int main, out int support);
            var index = new ListIndex();
            index.Items.Add(new DestructibleCandidate(42, Ground(10f), 0.5f, Composition.Of(Wood()), 100_000));
            e.AttachDestructibles(new DestructibleTable(Env()), index, _ => false);
            e.FocusObject(index.Items[0]);
            Assert.That(e.FocusedObjectId, Is.EqualTo(42));

            List<ObjectEvent> events = RunFocus(e, player, main, Dt, 8000);
            Assert.That(events.Exists(ev => ev.Kind == ObjectEventKind.Hit && ev.ObjectId == 42 && ev.SourceId == main),
                Is.True, "the main walks 10 m and swings at the tree");
            Assert.That(events.Exists(ev => ev.SourceId == support), Is.False, "the support never takes the object");
            Assert.That(e.Units[main].TargetId, Is.EqualTo(Encounter.ObjectTargetId));
            Assert.That(e.Units[support].TargetId, Is.EqualTo(CombatAi.NoTarget));
        }

        // FENCE: check for FillObjectEnemy — reach counts from the hit sphere's surface. The footprint keeps the main 5 m
        // from the centre and the move reaches 1.5 m, so aiming at the centre would never cast.
        [Test]
        public void A_building_wider_than_the_reach_is_hit_from_its_wall()
        {
            var wall = new WallSurface { Center = At(15f), FootprintM = 5f, Radius = R };
            Encounter e = Team(wall, out float3 player, out int main, out _);
            var index = new ListIndex { MaxHitRadiusM = 6f };
            index.Items.Add(new DestructibleCandidate(BuildingId, Ground(15f, 1f), 6f, Composition.Of(Wood()), 1_000_000));
            e.AttachDestructibles(new DestructibleTable(Env()), index, _ => false);
            e.FocusObject(index.Items[0]);

            List<ObjectEvent> events = RunFocus(e, player, main, Dt, 10_000);
            Assert.That(events.Exists(ev => ev.Kind == ObjectEventKind.Hit && ev.SourceId == main), Is.True);
            Assert.That(wall.IsBlocked(_planet.ToDirection(e.Units[main].Position), 0f), Is.False, "stayed outside");
        }

        private const long BuildingId = 1L << 40;

        [Test]
        public void A_destroyed_or_cleared_object_focus_acts_as_free()
        {
            Encounter e = Team(new FlatSurface(), out float3 player, out int main, out _);
            var index = new ListIndex();
            index.Items.Add(new DestructibleCandidate(5, Ground(2f), 0.5f, Composition.Of(Wood()), 50));
            var table = new DestructibleTable(Env());
            e.AttachDestructibles(table, index, _ => false);
            e.FocusObject(index.Items[0]);

            RunFocus(e, player, main, Dt, 6000);
            Assert.That(table.IsDestroyed(5), Is.True);
            Assert.That(e.Units[main].TargetId, Is.EqualTo(CombatAi.NoTarget), "no enemy left to fight");
            Assert.That(e.FocusedObjectId, Is.EqualTo(5), "stays set until cleared");

            index.Items.Add(new DestructibleCandidate(6, Ground(2f), 0.5f, Composition.Of(Wood()), 100_000));
            e.FocusObject(index.Items[1]);
            RunFocus(e, player, main, 6000 + Dt, 6000 + 2 * Dt);
            Assert.That(e.Units[main].TargetId, Is.EqualTo(Encounter.ObjectTargetId));
            e.ClearObjectFocus();
            Assert.That(e.FocusedObjectId, Is.EqualTo(-1));
            RunFocus(e, player, main, 6000 + 3 * Dt, 6000 + 3 * Dt);
            Assert.That(e.Units[main].TargetId, Is.EqualTo(CombatAi.NoTarget));
        }

        [Test]
        public void FocusObject_before_attaching_throws()
        {
            Encounter e = Team(new FlatSurface(), out _, out _, out _);
            var c = new DestructibleCandidate(1, Ground(2f), 0.5f, Composition.Of(Wood()), 50);
            Assert.Throws<ContractException>(() => e.FocusObject(c));
            Assert.That(e.FocusedObjectId, Is.EqualTo(-1));
        }
    }
}
