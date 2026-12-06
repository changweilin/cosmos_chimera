using System.Collections.Generic;
using System.IO;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Combat.Tests
{
    public sealed class BotwChemistryTests
    {
        private sealed class SeaAtNorthSurface : IEncounterSurface
        {
            public float GroundAltitude(float3 direction) => 0f;
            public bool IsSea(float3 direction) => direction.x > 0.005f;
            public bool IsBlocked(float3 direction, float clearanceM) => false;
        }

        private sealed class ListIndex : IDestructibleIndex
        {
            private readonly List<DestructibleCandidate> _items = new List<DestructibleCandidate>();
            public void Add(DestructibleCandidate c) => _items.Add(c);
            public float MaxHitRadiusM => 2f;

            public void Query(float3 center, float radiusM, List<DestructibleCandidate> results)
            {
                foreach (DestructibleCandidate c in _items)
                {
                    if (math.distance(center, c.Center) <= radiusM + c.HitRadiusM)
                    {
                        results.Add(c);
                    }
                }
            }
        }

        private const float R = 640f;
        private readonly List<Object> _created = new List<Object>();
        private PlanetConfig _planet;
        private CombatBalance _balance;
        private EnvMaterials _env;
        private static readonly AiCommand Free = new AiCommand(AiCommandKind.Free, CombatAi.NoTarget);

        private static readonly int[] None = new int[10];
        private static readonly Substance Plant = new Substance("plant", Element.Wood, Flammability.Fast, false, Brittleness.Never, 500, 400, 300, None);
        private static readonly Substance Metal = new Substance("metal", Element.Metal, Flammability.None, true, Brittleness.Never, 900, 7800, 1000, None);
        private static readonly Substance Stone = new Substance("stone", Element.Earth, Flammability.None, false, Brittleness.Frozen, 900, 2500, 2000, None);

        [SetUp]
        public void SetUp()
        {
            _planet = new PlanetConfig(R, float3.zero);
            _balance = CombatBalance.FromJson(File.ReadAllText(BalanceFixture.RepoPath("Data", "balance.json")));
            var ground = new Substance[10];
            for (int i = 0; i < 8; i++)
            {
                ground[i] = new Substance($"g_{i}", (Element)i, Flammability.None, false, Brittleness.Never, 900, 2000, 1000, None);
            }
            var buildings = new Composition[EnvMaterials.BuildingMaterialCount];
            for (int i = 0; i < buildings.Length; i++) buildings[i] = Composition.Of(Stone);
            _env = new EnvMaterials(100, 250, 150, 5000, 200, 150, 200, new VolumeChance(1000, 0, 1000),
                new VolumeChance(0, 0, 0), 30, 500, buildings, ground, Stone);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in _created) Object.DestroyImmediate(o);
            _created.Clear();
        }

        private MoveDef MakeMove(string id, Element elem, MoveKind kind, int power, MoveShape shape, int rangeMm,
            EffectDef effect = null, int durationMs = 0)
        {
            var m = ScriptableObject.CreateInstance<MoveDef>();
            _created.Add(m);
            m.SetId(id);
            m.Set(elem, kind, power, effect, durationMs, 0, 1000, 100,
                shape == MoveShape.Burst ? RangeClass.Mid : RangeClass.Melee,
                shape, rangeMm, MoveMovement.None,
                shape == MoveShape.Burst ? BurstOrigin.Target : default);
            return m;
        }

        private CreatureDef MakeCreature(string id, MoveDef move)
        {
            var c = ScriptableObject.CreateInstance<CreatureDef>();
            _created.Add(c);
            c.SetId(id);
            int[] res = new int[10];
            for (int i = 0; i < 10; i++) res[i] = 100;
            TestWild.WithHabit(c, Habit.Tolerant).Set("line_" + id, CreatureStage.Adult, CreatureSizeClass.M, AiStyle.Hold, null, null, 0,
                new List<EvolutionMaterial>(), res, new List<ElementValue> { new ElementValue(Element.Fire, 100) },
                new CreatureStats(100, 100, 100, 100, 100, 100), move, null, "{}", false);
            return c;
        }

        private static float3 AtMeters(float meters)
        {
            float a = meters / R;
            return math.normalize(new float3(math.sin(a), math.cos(a), 0f));
        }

        [Test]
        public void Ice_move_freezes_sea_for_walkability_and_fire_melts_it()
        {
            MoveDef iceMove = MakeMove("ice_b", Element.Ice, MoveKind.Damage, 20, MoveShape.Burst, 3000);
            MoveDef fireMove = MakeMove("fire_b", Element.Fire, MoveKind.Damage, 20, MoveShape.Burst, 3000);
            CreatureDef dIce = MakeCreature("ci", iceMove);
            CreatureDef dFire = MakeCreature("cf", fireMove);

            var surface = new SeaAtNorthSurface();
            var e = new Encounter(_planet, _balance, surface, 41UL);
            var vitals = new PlayerVitals(_balance.Player);
            e.AttachPlayer(vitals, 100, 100);

            float3 landDir = AtMeters(0f);
            // Mid target-burst cast distance is RangedDistanceMm(12000, atk=100) = 15000 mm = 15 m.
            float3 seaDir = AtMeters(15f);
            Assert.That(surface.IsSea(seaDir), Is.True);
            Assert.That(e.IsEffectiveSea(seaDir, 0), Is.True);

            EncounterUnit uIce = e.AddCreature(EncounterSide.Player, dIce, null, landDir, 20);
            EncounterUnit uFire = e.AddCreature(EncounterSide.Player, dFire, null, landDir, 20);
            e.Field(uIce.Id, landDir, false, 0);
            e.Field(uFire.Id, landDir, false, 0);
            e.SetPlayerMasterMode(true);

            // Aim ice burst onto the sea point.
            float3 aimForward = math.normalize(seaDir - landDir);
            Assert.That(e.TryPlayerCast(0, CombatAi.NoTarget, _planet.ToWorld(landDir, 0f), aimForward, 100), Is.True);
            Assert.That(e.ActiveIceBridges.Count, Is.EqualTo(1));
            Assert.That(e.IsEffectiveSea(seaDir, 100), Is.False, "frozen sea must count as walkable");

            // Switch to fire creature and aim fire burst at the frozen sea point to melt it.
            uFire.Forward = aimForward;
            Assert.That(e.TryDirectCast(uFire.Id, 0, CombatAi.NoTarget, 200), Is.True);
            Assert.That(e.ActiveIceBridges.Count, Is.EqualTo(0), "fire burst must melt overlapping ice bridge");
            Assert.That(e.IsEffectiveSea(seaDir, 200), Is.True);
        }

        [Test]
        public void Grass_fire_emits_updraft_and_lingers_after_extinguish()
        {
            var e = new Encounter(_planet, _balance, new SeaAtNorthSurface(), 42UL);
            var table = new DestructibleTable(_env);
            var idx = new ListIndex();
            float3 grassDir = AtMeters(0f);
            float3 grassCenter = _planet.ToWorld(grassDir, 0f);
            Composition plantComp = Composition.Of(Plant);
            var cand = new DestructibleCandidate(1001L, grassCenter, 1f, plantComp, 200);
            idx.Add(cand);
            e.AttachDestructibles(table, idx, _ => false);

            int slot = table.Register(cand.Id, cand.Composition, cand.VolumeL, cand.Center);
            table.Ignite(slot, 100);
            e.Tick(100, 100, grassCenter, Free, CombatAi.NoTarget);

            Assert.That(e.SampleUpdraftPermille(grassCenter, 100), Is.EqualTo(1000));

            // Extinguish and advance past linger window (2000 ms).
            table.Extinguish(slot);
            e.Tick(1000, 900, grassCenter, Free, CombatAi.NoTarget);
            Assert.That(e.SampleUpdraftPermille(grassCenter, 1000), Is.EqualTo(1000), "updraft lingers after extinguish");

            e.Tick(2500, 1000, grassCenter, Free, CombatAi.NoTarget);
            Assert.That(e.SampleUpdraftPermille(grassCenter, 2500), Is.EqualTo(0), "updraft expires after linger");
        }

        [Test]
        public void Thunder_conducts_through_metal_objects_to_soaked_units()
        {
            MoveDef thunderMove = MakeMove("th", Element.Thunder, MoveKind.Damage, 40, MoveShape.Front, 4000);
            CreatureDef casterDef = MakeCreature("ct", thunderMove);
            CreatureDef wetFoeDef = MakeCreature("wf", thunderMove);

            var e = new Encounter(_planet, _balance, new SeaAtNorthSurface(), 43UL);
            var table = new DestructibleTable(_env);
            var idx = new ListIndex();
            Composition metalComp = Composition.Of(Metal);
            // Metal conductor chain at 1.5 m and 5.5 m from caster.
            idx.Add(new DestructibleCandidate(2001L, _planet.ToWorld(AtMeters(1.5f), 0f), 1f, metalComp, 500));
            idx.Add(new DestructibleCandidate(2002L, _planet.ToWorld(AtMeters(5.5f), 0f), 1f, metalComp, 500));
            e.AttachDestructibles(table, idx, _ => false);

            EncounterUnit caster = e.AddCreature(EncounterSide.Player, casterDef, null, AtMeters(0f), 30);
            e.Field(caster.Id, AtMeters(0f), false, 0);
            EncounterUnit wetFoe = e.AddWildT(wetFoeDef, null, AtMeters(8.5f), 30);
            // Soak the far foe so conduction jumps from metal2 (5.5 m) to wetFoe (8.5 m).
            wetFoe.Combatant.Ailments.ApplyBuildup(Ailment.Soaked, 200, 100, 0, false, false, 1000, 1000,
                100, 100, LevelCurve.PpmOne, wetFoe.Combatant.MaxHp, 0);
            Assert.That(wetFoe.Combatant.Ailments.IsActive(Ailment.Soaked, 0), Is.True);

            // Rotate caster toward AtMeters(1.5f) (+X direction from north pole (0,1,0)).
            caster.Forward = new float3(1f, 0f, 0f);
            int hpBefore = wetFoe.Combatant.Hp;
            Assert.That(e.TryDirectCast(caster.Id, 0, CombatAi.NoTarget, 100), Is.True);

            bool sawConducted = false;
            foreach (EncounterEvent ev in e.Events)
            {
                if (ev.Kind == EncounterEventKind.ElementConducted && ev.TargetId == wetFoe.Id)
                {
                    sawConducted = true;
                }
            }
            Assert.That(sawConducted, Is.True);
            Assert.That(wetFoe.Combatant.Hp, Is.LessThan(hpBefore));
        }

        [Test]
        public void Wind_move_pushes_fire_heat_downwind_and_spreads_ailments()
        {
            MoveDef windMove = MakeMove("wnd", Element.Wind, MoveKind.Damage, 10, MoveShape.Front, 6000);
            CreatureDef d = MakeCreature("cw", windMove);

            var e = new Encounter(_planet, _balance, new SeaAtNorthSurface(), 44UL);
            var table = new DestructibleTable(_env);
            var idx = new ListIndex();
            Composition plantComp = Composition.Of(Plant);
            var burningObj = new DestructibleCandidate(3001L, _planet.ToWorld(AtMeters(1.5f), 0f), 1f, plantComp, 200);
            var dryObj = new DestructibleCandidate(3002L, _planet.ToWorld(AtMeters(5.0f), 0f), 1f, plantComp, 200);
            idx.Add(burningObj);
            idx.Add(dryObj);
            e.AttachDestructibles(table, idx, _ => false);

            int s1 = table.Register(burningObj.Id, burningObj.Composition, burningObj.VolumeL, burningObj.Center);
            table.Ignite(s1, 0);

            EncounterUnit caster = e.AddCreature(EncounterSide.Player, d, null, AtMeters(0f), 20);
            caster.Combatant.Book.Apply("acc", 0, new EffectSpec(EffectType.AccuracyMod, false, default, 100, 0, 1), 10000, 0);
            e.Field(caster.Id, AtMeters(0f), false, 0);
            caster.Forward = new float3(1f, 0f, 0f);

            EncounterUnit burningFoe = e.AddWildT(d, null, AtMeters(2.0f), 20);
            EncounterUnit cleanFoe = e.AddWildT(d, null, AtMeters(5.0f), 20);
            burningFoe.Combatant.Ailments.ApplyBuildup(Ailment.Burn, 200, 100, 0, false, false, 1000, 1000,
                100, 100, LevelCurve.PpmOne, burningFoe.Combatant.MaxHp, 0);

            Assert.That(e.TryDirectCast(caster.Id, 0, CombatAi.NoTarget, 100), Is.True);
            Assert.That(e.HeatOf(dryObj.Id), Is.EqualTo(_balance.Chemistry.WindSpreadHeat));
            Assert.That(cleanFoe.Combatant.Ailments.Gauge(Ailment.Burn), Is.GreaterThan(0));
        }

        [Test]
        public void ChemistryEngine_enforces_contracts()
        {
            var chem = new ChemistryEngine();
            Assert.Throws<ContractException>(() => chem.TryFreezeWater(_planet, float3.zero, 2f, 100));
            Assert.Throws<ContractException>(() => chem.TryFreezeWater(_planet, AtMeters(0f), 0f, 100));
            Assert.Throws<ContractException>(() => chem.PruneExpired(-1));
        }
    }
}
