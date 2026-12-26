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
    public sealed class ElementalInteractionMatrixTests
    {
        private sealed class LandSurface : IEncounterSurface
        {
            public float GroundAltitude(float3 direction) => 0f;
            public bool IsSea(float3 direction) => false;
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

        private static readonly int[] ZeroResist = new int[10];
        private static readonly Substance Plant = new Substance("plant", Element.Wood, Flammability.Fast, false, Brittleness.Never, 500, 400, 300, ZeroResist);
        private static readonly Substance Metal = new Substance("metal", Element.Metal, Flammability.None, true, Brittleness.Never, 900, 7800, 1000, ZeroResist);
        private static readonly Substance Stone = new Substance("stone", Element.Earth, Flammability.None, false, Brittleness.Frozen, 900, 2500, 2000, ZeroResist);
        private static readonly Substance Crystal = new Substance("crystal", Element.Earth, Flammability.None, false, Brittleness.Always, 800, 2600, 1500, ZeroResist);
        private static readonly Substance Bulb = new Substance("bulb", Element.Light, Flammability.None, false, Brittleness.Always, 600, 1200, 800, ZeroResist);
        private static readonly Substance IceSub = new Substance("ice", Element.Ice, Flammability.None, false, Brittleness.Always, 700, 917, 1000, ZeroResist);

        [SetUp]
        public void SetUp()
        {
            _planet = new PlanetConfig(R, float3.zero);
            _balance = CombatBalance.FromJson(File.ReadAllText(BalanceFixture.RepoPath("Data", "balance.json")));
            var ground = new Substance[10];
            for (int i = 0; i < 8; i++)
            {
                ground[i] = new Substance($"g_{i}", (Element)i, Flammability.None, false, Brittleness.Never, 900, 2000, 1000, ZeroResist);
            }

            var buildings = new Composition[EnvMaterials.BuildingMaterialCount];
            for (int i = 0; i < buildings.Length; i++)
            {
                buildings[i] = Composition.Of(Stone);
            }

            _env = new EnvMaterials(100, 250, 150, 5000, 200, 150, 200, new VolumeChance(1000, 0, 1000),
                new VolumeChance(0, 0, 0), 30, 500, buildings, ground, IceSub);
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

            TestWild.WithHabit(c, Habit.Tolerant).Set("line_" + id, CreatureStage.Adult, CreatureSizeClass.M, AiStyle.Hold,
                null, null, 0, new List<EvolutionMaterial>(), res,
                new List<ElementValue> { new ElementValue(move.Element, 100) },
                new CreatureStats(200, 100, 100, 100, 100, 100), move, null, "{}", false);
            return c;
        }

        private static float3 AtMeters(float meters)
        {
            float a = meters / R;
            return math.normalize(new float3(math.sin(a), math.cos(a), 0f));
        }

        private static float3 TangentToward(in PlanetConfig planet, float3 fromPos, float3 targetPos)
        {
            float3 up = planet.ToDirection(fromPos);
            float3 d = targetPos - fromPos;
            d -= up * math.dot(d, up);
            return math.normalize(d);
        }

        [Test]
        public void DestructibleTable_Water_wets_extinguishes_and_primes_Ice_Thunder_Wood()
        {
            var table = new DestructibleTable(_env);
            int stoneIdx = table.Register(1L, Composition.Of(Stone), 5000, float3.zero);
            int plantIdx = table.Register(2L, Composition.Of(Plant), 5000, float3.zero);

            Assert.That(table.ApplyHit(stoneIdx, Element.Thunder, 20, 100, 100).Reactions, Is.EqualTo(ObjectReaction.None));

            table.Ignite(plantIdx, 100);
            Assert.That(table.IsBurning(plantIdx), Is.True);
            ObjectHitResult extHit = table.ApplyHit(plantIdx, Element.Water, 10, 100, 200);
            Assert.That((extHit.Reactions & ObjectReaction.Extinguished) != 0, Is.True);
            Assert.That((extHit.Reactions & ObjectReaction.Wetted) != 0, Is.True);
            Assert.That(table.IsBurning(plantIdx), Is.False);
            Assert.That(table.IsWet(plantIdx, 200), Is.True);

            ObjectHitResult wetStone = table.ApplyHit(stoneIdx, Element.Water, 10, 100, 300);
            Assert.That((wetStone.Reactions & ObjectReaction.Wetted) != 0, Is.True);
            Assert.That(table.IsWet(stoneIdx, 300), Is.True);

            ObjectHitResult condHit = table.ApplyHit(stoneIdx, Element.Thunder, 20, 100, 350);
            Assert.That((condHit.Reactions & ObjectReaction.Conducted) != 0, Is.True);

            ObjectHitResult woodHit = table.ApplyHit(stoneIdx, Element.Wood, 20, 100, 360);
            Assert.That((woodHit.Reactions & ObjectReaction.Overgrown) != 0, Is.True);

            ObjectHitResult freezeHit = table.ApplyHit(stoneIdx, Element.Ice, 10, 100, 400);
            Assert.That((freezeHit.Reactions & ObjectReaction.Froze) != 0, Is.True);
            // Wet freeze extends FreezeMs (5000) to 7500 ms -> frozen at 7800 ms, thawed at 7900 ms.
            Assert.That(table.IsFrozen(stoneIdx, 400 + 7400), Is.True);
            Assert.That(table.IsFrozen(stoneIdx, 400 + 7500), Is.False);
        }

        [Test]
        public void DestructibleTable_Light_refracts_on_crystal_and_Shadow_dims_bulb()
        {
            var table = new DestructibleTable(_env);
            int crystalIdx = table.Register(10L, Composition.Of(Crystal), 5000, float3.zero);
            int metalIdx = table.Register(11L, Composition.Of(Metal), 5000, float3.zero);
            int bulbIdx = table.Register(12L, Composition.Of(Bulb), 5000, float3.zero);
            int plantIdx = table.Register(13L, Composition.Of(Plant), 5000, float3.zero);

            ObjectHitResult lightCrystal = table.ApplyHit(crystalIdx, Element.Light, 20, 100, 100);
            Assert.That((lightCrystal.Reactions & ObjectReaction.Refracted) != 0, Is.True);

            ObjectHitResult lightMetal = table.ApplyHit(metalIdx, Element.Light, 20, 100, 100);
            Assert.That((lightMetal.Reactions & ObjectReaction.Refracted) == 0, Is.True);

            ObjectHitResult shadowBulb = table.ApplyHit(bulbIdx, Element.Shadow, 40, 100, 100);
            ObjectHitResult shadowPlant = table.ApplyHit(plantIdx, Element.Shadow, 40, 100, 100);
            Assert.That((shadowBulb.Reactions & ObjectReaction.ShadowDimmed) != 0, Is.True);
            Assert.That(shadowBulb.Damage, Is.GreaterThan(shadowPlant.Damage), "ShadowDimmed deals 1.5x damage");
        }

        [Test]
        public void Water_puddle_freezes_or_evaporates_into_steam_which_Wind_disperses()
        {
            MoveDef waterMove = MakeMove("wat_b", Element.Water, MoveKind.Damage, 20, MoveShape.Burst, 3000);
            MoveDef iceMove = MakeMove("ice_b", Element.Ice, MoveKind.Damage, 20, MoveShape.Burst, 3000);
            MoveDef fireMove = MakeMove("fir_b", Element.Fire, MoveKind.Damage, 20, MoveShape.Burst, 3000);
            MoveDef windMove = MakeMove("wnd_b", Element.Wind, MoveKind.Damage, 20, MoveShape.Burst, 6000);

            var e = new Encounter(_planet, _balance, new LandSurface(), 51UL);
            e.AttachPlayer(new PlayerVitals(_balance.Player), 100, 100);
            e.SetPlayerMasterMode(true);

            float3 origin = AtMeters(0f);
            float3 targetDir = AtMeters(15f);
            float3 aimFwd = math.normalize(targetDir - origin);

            EncounterUnit uWat = e.AddCreature(EncounterSide.Player, MakeCreature("uw", waterMove), null, origin, 20);
            EncounterUnit uIce = e.AddCreature(EncounterSide.Player, MakeCreature("ui", iceMove), null, origin, 20);
            EncounterUnit uFir = e.AddCreature(EncounterSide.Player, MakeCreature("uf", fireMove), null, origin, 20);
            EncounterUnit uWnd = e.AddCreature(EncounterSide.Player, MakeCreature("ud", windMove), null, origin, 20);
            e.Field(uWat.Id, origin, false, 0);
            e.Field(uIce.Id, origin, false, 0);
            e.Field(uFir.Id, origin, false, 0);
            e.Field(uWnd.Id, origin, false, 0);
            uWat.Forward = uIce.Forward = uFir.Forward = uWnd.Forward = aimFwd;

            // Water spawns puddle -> Ice freezes puddle into IceBridge even on land.
            Assert.That(e.TryDirectCast(uWat.Id, 0, CombatAi.NoTarget, 100), Is.True);
            Assert.That(e.ActiveWaterPuddles.Count, Is.EqualTo(1));
            Assert.That(e.TryDirectCast(uIce.Id, 0, CombatAi.NoTarget, 150), Is.True);
            Assert.That(e.ActiveIceBridges.Count, Is.EqualTo(1));

            // Spawn second puddle at same time/spot after clearing cooldown via next second, then evaporate with Fire.
            Assert.That(e.TryDirectCast(uWat.Id, 0, CombatAi.NoTarget, 1500), Is.True);
            Assert.That(e.TryDirectCast(uFir.Id, 0, CombatAi.NoTarget, 1600), Is.True);
            Assert.That(e.ActiveWaterPuddles.Count, Is.EqualTo(0));
            Assert.That(e.ActiveSteamCloudCount, Is.GreaterThanOrEqualTo(1));

            // Wind disperses steam cloud.
            Assert.That(e.TryDirectCast(uWnd.Id, 0, CombatAi.NoTarget, 1700), Is.True);
            Assert.That(e.ActiveSteamCloudCount, Is.EqualTo(0));
        }

        [Test]
        public void Earth_consumes_water_and_only_ice_hardens_mud()
        {
            var e = new Encounter(_planet, _balance, new LandSurface(), 51UL);
            e.AttachPlayer(new PlayerVitals(_balance.Player), 100, 100);
            e.SetPlayerMasterMode(true);
            float3 origin = AtMeters(0f);
            long now = 100;
            void Cast(Element element)
            {
                MoveDef move = MakeMove("mud_" + element, element, MoveKind.Damage, 20, MoveShape.Burst, 3000);
                EncounterUnit u = e.AddCreature(EncounterSide.Player, MakeCreature("u" + element, move), null, origin, 20);
                e.Field(u.Id, origin, false, now);
                u.Forward = new float3(1f, 0f, 0f);
                Assert.IsTrue(e.TryDirectCast(u.Id, 0, CombatAi.NoTarget, ++now));
            }

            Cast(Element.Water);
            WaterPuddle p = e.ActiveWaterPuddles[0];
            Cast(Element.Earth);
            Assert.IsEmpty(e.ActiveWaterPuddles);
            Assert.AreEqual(1, e.ActiveMud.Count);
            Cast(Element.Fire);
            Assert.Less(e.MudSpeedScale(p.CenterDirection, now), 1f);
            Assert.AreEqual(1f, e.MudSpeedScale(-p.CenterDirection, now));
            Assert.AreEqual(1f, e.MudSpeedScale(p.CenterDirection, p.ExpiresAtMs));
            Cast(Element.Ice);
            Assert.IsTrue(e.ActiveMud[0].Frozen);
            Assert.IsEmpty(e.ActiveIceBridges);
            Assert.AreEqual(1f, e.MudSpeedScale(p.CenterDirection, now));
            Assert.Throws<ContractException>(() => e.MudSpeedScale(float3.zero, now));
            Assert.Throws<ContractException>(() => e.MudSpeedScale(p.CenterDirection, -1));
            e.Tick(e.ActiveMud[0].ExpiresAtMs, 100, _planet.ToWorld(AtMeters(0f), 0f), Free, CombatAi.NoTarget);
            Assert.IsEmpty(e.ActiveMud);
        }

        [Test]
        public void Thunder_conducts_through_water_puddle_emitting_ConductionArc()
        {
            MoveDef waterMove = MakeMove("wat_f", Element.Water, MoveKind.Damage, 20, MoveShape.Front, 3000);
            MoveDef thunderMove = MakeMove("th_f", Element.Thunder, MoveKind.Damage, 40, MoveShape.Front, 4000);

            var e = new Encounter(_planet, _balance, new LandSurface(), 52UL);
            EncounterUnit caster = e.AddCreature(EncounterSide.Player, MakeCreature("cw", waterMove), null, AtMeters(0f), 20);
            EncounterUnit thUnit = e.AddCreature(EncounterSide.Player, MakeCreature("ct", thunderMove), null, AtMeters(0f), 20);
            e.Field(caster.Id, AtMeters(0f), false, 0);
            e.Field(thUnit.Id, AtMeters(0f), false, 0);
            caster.Forward = new float3(1f, 0f, 0f);
            thUnit.Forward = new float3(1f, 0f, 0f);

            EncounterUnit foe = e.AddWildT(MakeCreature("foe", thunderMove), null, AtMeters(5.0f), 20);
            foe.Combatant.Ailments.ApplyBuildup(Ailment.Soaked, 200, 100, 0, false, false, 1000, 1000,
                100, 100, LevelCurve.PpmOne, foe.Combatant.MaxHp, 0);

            Assert.That(e.TryDirectCast(caster.Id, 0, CombatAi.NoTarget, 100), Is.True);
            Assert.That(e.ActiveWaterPuddles.Count, Is.EqualTo(1));

            int hpBefore = foe.Combatant.Hp;
            Assert.That(e.TryDirectCast(thUnit.Id, 0, CombatAi.NoTarget, 150), Is.True);
            Assert.That(e.ActiveConductionArcs.Count, Is.GreaterThan(0));
            Assert.That(foe.Combatant.Hp, Is.LessThan(hpBefore));
        }

        [Test]
        public void Light_refracts_Crystal_and_Shadow_pulses_Bulb_and_Wood_overgrows_Wet_and_Metal_shatters()
        {
            MoveDef lightMove = MakeMove("lt", Element.Light, MoveKind.Damage, 35, MoveShape.Front, 4000);
            MoveDef shadowMove = MakeMove("sh", Element.Shadow, MoveKind.Damage, 35, MoveShape.Front, 4000);
            MoveDef waterMove = MakeMove("wt", Element.Water, MoveKind.Damage, 10, MoveShape.Front, 4000);
            MoveDef woodMove = MakeMove("wd", Element.Wood, MoveKind.Damage, 25, MoveShape.Front, 4000);
            MoveDef metalMove = MakeMove("ea", Element.Metal, MoveKind.Damage, 35, MoveShape.Front, 4000);

            var e = new Encounter(_planet, _balance, new LandSurface(), 53UL);
            var table = new DestructibleTable(_env);
            var idx = new ListIndex();
            var crystalCand = new DestructibleCandidate(4001L, _planet.ToWorld(AtMeters(2.2f), 0f), 1.0f, Composition.Of(Crystal), 5000);
            var bulbCand = new DestructibleCandidate(4002L, _planet.ToWorld(AtMeters(2.2f), 0f), 1.0f, Composition.Of(Bulb), 5000);
            var stoneCand = new DestructibleCandidate(4003L, _planet.ToWorld(AtMeters(2.2f), 0f), 1.0f, Composition.Of(Stone), 5000);
            idx.Add(crystalCand);
            idx.Add(bulbCand);
            idx.Add(stoneCand);
            e.AttachDestructibles(table, idx, _ => false);

            EncounterUnit uLight = e.AddCreature(EncounterSide.Player, MakeCreature("ul", lightMove), null, AtMeters(0f), 20);
            EncounterUnit uShadow = e.AddCreature(EncounterSide.Player, MakeCreature("us", shadowMove), null, AtMeters(0f), 20);
            EncounterUnit uWater = e.AddCreature(EncounterSide.Player, MakeCreature("uw", waterMove), null, AtMeters(0f), 20);
            EncounterUnit uWood = e.AddCreature(EncounterSide.Player, MakeCreature("uwd", woodMove), null, AtMeters(0f), 20);
            EncounterUnit uMetal = e.AddCreature(EncounterSide.Player, MakeCreature("uea", metalMove), null, AtMeters(0f), 20);
            e.Field(uLight.Id, AtMeters(0f), false, 0);
            float3 plusX = new float3(1f, 0f, 0f);
            uLight.Forward = plusX;

            MoveDef dummyWildMove = MakeMove("dummy_w", Element.Earth, MoveKind.Damage, 5, MoveShape.Front, 500);
            EncounterUnit wild = e.AddWildT(MakeCreature("w", dummyWildMove), null, AtMeters(5.5f), 20);
            EncounterUnit nearWild = e.AddWildT(MakeCreature("wn", dummyWildMove), null, AtMeters(3.2f), 20);
            int hpBeforeLight = wild.Combatant.Hp;
            int hpNearBeforeLight = nearWild.Combatant.Hp;
            Assert.That(e.TryDirectCast(uLight.Id, 0, CombatAi.NoTarget, 100), Is.True);
            Assert.That(e.ActiveRefractionBeams.Count, Is.GreaterThan(0));
            Assert.That(wild.Combatant.Hp < hpBeforeLight || nearWild.Combatant.Hp < hpNearBeforeLight, Is.True);

            // Next tick clears transient beams (uLight is on CD; remaining casters field after Tick so AI doesn't consume their CD).
            e.Tick(200, 100, _planet.ToWorld(AtMeters(0f), 0f), Free, CombatAi.NoTarget);
            Assert.That(e.ActiveRefractionBeams.Count, Is.EqualTo(0));

            e.Field(uShadow.Id, AtMeters(0f), false, 200);
            e.Field(uWater.Id, AtMeters(0f), false, 200);
            e.Field(uWood.Id, AtMeters(0f), false, 200);
            e.Field(uMetal.Id, AtMeters(0f), false, 200);
            uShadow.Forward = TangentToward(in _planet, uShadow.Position, bulbCand.Center);
            Assert.That(e.TryDirectCast(uShadow.Id, 0, CombatAi.NoTarget, 200), Is.True);
            bool hasShadowBurst = false;
            for (int i = 0; i < e.ActiveReactionBursts.Count; i++)
            {
                if (e.ActiveReactionBursts[i].Element == Element.Shadow) hasShadowBurst = true;
            }
            Assert.That(hasShadowBurst, Is.True);

            // Wet Stone -> Wood Overgrown emits Wood burst; soaked wild hit by Wood takes Toxin buildup.
            uWood.Combatant.Book.Apply("acc_w", 0, new EffectSpec(EffectType.AccuracyMod, false, default, 100, 0, 1), 10000, 200);
            nearWild.Combatant.Ailments.ApplyBuildup(Ailment.Soaked, 200, 100, 0, false, false, 1000, 1000,
                100, 100, LevelCurve.PpmOne, nearWild.Combatant.MaxHp, 200);
            uWater.Forward = TangentToward(in _planet, uWater.Position, stoneCand.Center);
            uWood.Forward = TangentToward(in _planet, uWood.Position, stoneCand.Center);
            Assert.That(e.TryDirectCast(uWater.Id, 0, CombatAi.NoTarget, 300), Is.True);
            Assert.That(e.TryDirectCast(uWood.Id, 0, CombatAi.NoTarget, 350), Is.True);
            bool hasWoodBurst = false;
            for (int i = 0; i < e.ActiveReactionBursts.Count; i++)
            {
                if (e.ActiveReactionBursts[i].Element == Element.Wood) hasWoodBurst = true;
            }
            Assert.That(hasWoodBurst, Is.True);
            Assert.That(nearWild.Combatant.Ailments.Gauge(Ailment.Toxin) > 0 || nearWild.Combatant.Ailments.IsActive(Ailment.Toxin, 350), Is.True);

            // Freeze stone object via Ice hit and Shatter with Metal.
            int sIdx = table.IndexOf(stoneCand.Id);
            table.ApplyHit(sIdx, Element.Ice, 10, 100, 400);
            Assert.That(table.IsFrozen(sIdx, 400), Is.True);
            uMetal.Forward = TangentToward(in _planet, uMetal.Position, stoneCand.Center);
            Assert.That(e.TryDirectCast(uMetal.Id, 0, CombatAi.NoTarget, 450), Is.True);
            bool hasShatterBurst = false;
            for (int i = 0; i < e.ActiveReactionBursts.Count; i++)
            {
                if (e.ActiveReactionBursts[i].Reaction == AilmentReactionKind.Shatter) hasShatterBurst = true;
            }
            Assert.That(hasShatterBurst, Is.True);
        }

        [Test]
        public void Encounter_emits_AilmentTriggered_and_AilmentReaction_events()
        {
            var frostEffect = new EffectDef(EffectType.ApplyAilment, false, default, 0, 0, 1, false, Ailment.Frostbite, 200);

            MoveDef iceMove = MakeMove("frost_h", Element.Ice, MoveKind.Both, 25, MoveShape.Front, 4000, frostEffect, 5000);
            MoveDef metalMove = MakeMove("shat_h", Element.Metal, MoveKind.Damage, 35, MoveShape.Front, 4000);

            var e = new Encounter(_planet, _balance, new LandSurface(), 54UL);
            EncounterUnit uIce = e.AddCreature(EncounterSide.Player, MakeCreature("uice", iceMove), null, AtMeters(0f), 30);
            EncounterUnit uMetal = e.AddCreature(EncounterSide.Player, MakeCreature("uear", metalMove), null, AtMeters(0f), 30);
            e.Field(uIce.Id, AtMeters(0f), false, 0);
            e.Field(uMetal.Id, AtMeters(0f), false, 0);
            uIce.Forward = uMetal.Forward = new float3(1f, 0f, 0f);

            EncounterUnit wild = e.AddWildT(MakeCreature("wtgt", metalMove), null, AtMeters(2.0f), 30);
            // Guarantee hit accuracy in test.
            uIce.Combatant.Book.Apply("acc", 0, new EffectSpec(EffectType.AccuracyMod, false, default, 100, 0, 1), 10000, 0);
            uMetal.Combatant.Book.Apply("acc", 0, new EffectSpec(EffectType.AccuracyMod, false, default, 100, 0, 1), 10000, 0);

            // Soak first so Frostbite becomes Freeze immediately, then Ice hit emits AilmentTriggered.
            wild.Combatant.Ailments.ApplyBuildup(Ailment.Soaked, 200, 100, 0, false, false, 1000, 1000,
                100, 100, LevelCurve.PpmOne, wild.Combatant.MaxHp, 0);
            Assert.That(e.TryDirectCast(uIce.Id, 0, CombatAi.NoTarget, 100), Is.True);

            bool sawTrigger = false;
            foreach (EncounterEvent ev in e.Events)
            {
                if (ev.Kind == EncounterEventKind.AilmentTriggered && ev.TargetId == wild.Id &&
                    ev.Slot == (int)Ailment.Frostbite)
                {
                    sawTrigger = true;
                }
            }
            Assert.That(sawTrigger, Is.True);

            MoveDef earth = MakeMove("earth_h", Element.Earth, MoveKind.Damage, 5, MoveShape.Front, 4000);
            EncounterUnit uEarth = e.AddCreature(EncounterSide.Player, MakeCreature("ue", earth), null, AtMeters(0f), 30);
            e.Field(uEarth.Id, AtMeters(0f), false, 150);
            uEarth.Forward = uMetal.Forward;
            uEarth.Combatant.Book.Apply("acc", 0, new EffectSpec(EffectType.AccuracyMod, false, default, 100, 0, 1), 10000, 150);
            Assert.IsTrue(e.TryDirectCast(uEarth.Id, 0, CombatAi.NoTarget, 150));
            Assert.IsTrue(wild.Combatant.Ailments.IsFrozen(150));
            // The fixture has zero Earth resistance, so this hit crosses the threshold and resets the gauge.
            Assert.IsTrue(wild.Combatant.Ailments.IsActive(Ailment.Weighted, 150));

            // Metal follow-up triggers Shatter reaction event.
            Assert.That(e.TryDirectCast(uMetal.Id, 0, CombatAi.NoTarget, 200), Is.True);
            bool sawReaction = false;
            foreach (EncounterEvent ev in e.Events)
            {
                if (ev.Kind == EncounterEventKind.AilmentReaction && ev.TargetId == wild.Id &&
                    ev.Slot == (int)AilmentReactionKind.Shatter && ev.Amount > 0)
                {
                    sawReaction = true;
                }
            }
            Assert.That(sawReaction, Is.True);
        }

        [Test]
        public void ChemistryEngine_enforces_contracts()
        {
            var chem = new ChemistryEngine();
            Assert.Throws<ContractException>(() => chem.TrySpawnPuddle(_planet, float3.zero, 2f, 100));
            Assert.Throws<ContractException>(() => chem.TrySpawnPuddle(_planet, AtMeters(0f), 0f, 100));
            Assert.Throws<ContractException>(() => chem.RecordConductionArc(float3.zero, new float3(1f, 0f, 0f), 0, 100));
            Assert.Throws<ContractException>(() => chem.RecordBurst(float3.zero, Element.Fire, AilmentReactionKind.Shatter, 0f, 100));
        }
    }
}
