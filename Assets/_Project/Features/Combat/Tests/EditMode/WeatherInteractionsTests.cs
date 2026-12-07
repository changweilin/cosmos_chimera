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
    public sealed class WeatherInteractionsTests
    {
        private sealed class LandSurface : IEncounterSurface
        {
            public float GroundAltitude(float3 direction) => 0f;
            public bool IsSea(float3 direction) => false;
            public bool IsBlocked(float3 direction, float clearanceM) => false;
        }

        private const float R = 640f;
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
            foreach (Object o in _created)
            {
                Object.DestroyImmediate(o);
            }

            _created.Clear();
        }

        private MoveDef MakeMove(string id, Element elem, MoveKind kind, int power, MoveShape shape, int rangeMm)
        {
            var m = ScriptableObject.CreateInstance<MoveDef>();
            _created.Add(m);
            m.SetId(id);
            m.Set(elem, kind, power, null, 0, 0, 1000, 100,
                shape == MoveShape.Burst ? RangeClass.Mid : RangeClass.Melee,
                shape, rangeMm, MoveMovement.None,
                shape == MoveShape.Burst ? BurstOrigin.Target : default);
            return m;
        }

        private CreatureDef MakeCreature(string id, Element elem, MoveDef move, Habit habit = Habit.Tolerant)
        {
            var c = ScriptableObject.CreateInstance<CreatureDef>();
            _created.Add(c);
            c.SetId(id);
            int[] res = new int[10];

            TestWild.WithHabit(c, habit).Set("line_" + id, CreatureStage.Adult, CreatureSizeClass.M, AiStyle.Hold,
                null, null, 0, new List<EvolutionMaterial>(), res,
                new List<ElementValue> { new ElementValue(elem, 100) },
                new CreatureStats(400, 100, 100, 100, 100, 100), move, null, "{}", false);
            return c;
        }

        private static float3 AtMeters(float meters)
        {
            float a = meters / R;
            return math.normalize(new float3(math.sin(a), math.cos(a), 0f));
        }

        private static WeatherState StateFor(WeatherKind kind, int rain = 0, int snow = 0, int thunder = 0, int clouds = 0)
        {
            int[] v = new int[WeatherField.AttrCount];
            v[(int)WeatherAttr.Clouds] = math.max(clouds, (rain > 0 || snow > 0 || thunder > 0) ? 950 : 0);
            v[(int)WeatherAttr.Rain] = rain;
            v[(int)WeatherAttr.Snow] = snow;
            v[(int)WeatherAttr.Thunder] = thunder;
            if ((int)kind >= (int)WeatherProfiles.FirstExotic && (int)kind < v.Length)
            {
                v[(int)kind] = 900;
            }

            return WeatherDynamics.Resolve(v);
        }

        [Test]
        public void WeatherAilmentModifiers_scales_buildup_and_duration_per_spec()
        {
            WeatherProfile rain = WeatherProfiles.For(WeatherKind.Rain);
            WeatherProfile blizzard = WeatherProfiles.For(WeatherKind.Blizzard);
            WeatherProfile diamond = WeatherProfiles.For(WeatherKind.DiamondDust);
            WeatherProfile heat = WeatherProfiles.For(WeatherKind.Heatwave);
            WeatherProfile fog = WeatherProfiles.For(WeatherKind.Fog);
            WeatherProfile miasma = WeatherProfiles.For(WeatherKind.Miasma);

            Assert.That(WeatherAilmentModifiers.Resolve(Ailment.Soaked, in rain), Is.EqualTo((1250, 1000)));
            Assert.That(WeatherAilmentModifiers.Resolve(Ailment.Burn, in rain), Is.EqualTo((1000, 750)));
            Assert.That(WeatherAilmentModifiers.Resolve(Ailment.Frostbite, in blizzard), Is.EqualTo((1300, 1000)));
            Assert.That(WeatherAilmentModifiers.Resolve(Ailment.Frostbite, in diamond), Is.EqualTo((1300, 1000)));
            Assert.That(WeatherAilmentModifiers.Resolve(Ailment.Burn, in heat), Is.EqualTo((1000, 1250)));
            Assert.That(WeatherAilmentModifiers.Resolve(Ailment.Frostbite, in heat), Is.EqualTo((750, 1000)));
            Assert.That(WeatherAilmentModifiers.Resolve(Ailment.Eclipse, in fog), Is.EqualTo((1000, 1250)));
            Assert.That(WeatherAilmentModifiers.Resolve(Ailment.Eclipse, in miasma), Is.EqualTo((1000, 1250)));
            Assert.That(WeatherAilmentModifiers.Resolve(Ailment.Eclipse, WeatherProfiles.Clear, isNight: true), Is.EqualTo((1000, 1250)));

            Assert.Throws<ContractException>(() => WeatherAilmentModifiers.Resolve((Ailment)99, WeatherProfiles.Clear));
        }

        [Test]
        public void RadDust_ticks_nonMetal_every_3s_halved_in_rain_and_skips_Metal_and_settlements()
        {
            MoveDef m = MakeMove("m", Element.Fire, MoveKind.Damage, 20, MoveShape.Front, 2000);
            var eDry = new Encounter(_planet, _balance, new LandSurface(), 61UL);
            eDry.SetWeather(WeatherProfiles.For(WeatherKind.RadDust));
            eDry.SetWeatherInteractionContext((_, _) => StateFor(WeatherKind.RadDust));

            EncounterUnit wildWood = eDry.AddWildT(MakeCreature("ww", Element.Wood, m), null, AtMeters(10f), 20);
            EncounterUnit wildMetal = eDry.AddWildT(MakeCreature("wm", Element.Metal, m), null, AtMeters(12f), 20);
            EncounterUnit wildSafe = eDry.AddWildT(MakeCreature("ws", Element.Wood, m), null, AtMeters(20f), 20);
            eDry.SetSettlementCheck((dir, _) => math.distance(dir, AtMeters(20f)) < 1e-4f);

            int hpWoodBefore = wildWood.Combatant.Hp;
            int hpMetalBefore = wildMetal.Combatant.Hp;
            int hpSafeBefore = wildSafe.Combatant.Hp;
            for (int t = 1000; t <= 3000; t += 1000)
            {
                eDry.Tick(t, 1000, _planet.ToWorld(AtMeters(100f), 0f), Free, CombatAi.NoTarget);
            }

            Assert.That(wildWood.Combatant.Hp, Is.LessThan(hpWoodBefore));
            Assert.That(wildMetal.Combatant.Hp, Is.EqualTo(hpMetalBefore), "Metal units are immune to RadDust");
            Assert.That(wildSafe.Combatant.Hp, Is.EqualTo(hpSafeBefore), "Safe settlement blocks RadDust");

            // Rain halves RadDust damage.
            var eRain = new Encounter(_planet, _balance, new LandSurface(), 61UL);
            eRain.SetWeather(WeatherProfiles.For(WeatherKind.RadDust));
            eRain.SetWeatherInteractionContext((_, _) => StateFor(WeatherKind.RadDust, rain: 800));
            EncounterUnit wetWood = eRain.AddWildT(MakeCreature("wrw", Element.Wood, m), null, AtMeters(10f), 20);
            int hpRainBefore = wetWood.Combatant.Hp;
            for (int t = 1000; t <= 3000; t += 1000)
            {
                eRain.Tick(t, 1000, _planet.ToWorld(AtMeters(100f), 0f), Free, CombatAi.NoTarget);
            }
            int dryDmg = hpWoodBefore - wildWood.Combatant.Hp;
            int rainDmg = hpRainBefore - wetWood.Combatant.Hp;
            Assert.That(rainDmg, Is.LessThan(dryDmg));
        }

        [Test]
        public void SporeHaze_Fire_cast_triggers_blast_and_SaltSpray_amplifies_Metal_damage()
        {
            MoveDef fireMove = MakeMove("fr_sp", Element.Fire, MoveKind.Damage, 25, MoveShape.Front, 1200);
            MoveDef neutralMove = MakeMove("nu_ss", Element.Water, MoveKind.Damage, 40, MoveShape.Front, 4000);

            var eSpore = new Encounter(_planet, _balance, new LandSurface(), 62UL);
            eSpore.SetWeather(WeatherProfiles.For(WeatherKind.SporeHaze));
            EncounterUnit caster = eSpore.AddCreature(EncounterSide.Player, MakeCreature("cf", Element.Fire, fireMove), null, AtMeters(0f), 20);
            eSpore.Field(caster.Id, AtMeters(0f), false, 0);
            caster.Forward = new float3(1f, 0f, 0f);
            // Put wild unit outside 1.2 m direct Front reach yet inside 3.0 m SporeHaze explosion radius.
            EncounterUnit sporeWild = eSpore.AddWildT(MakeCreature("sw", Element.Wood, fireMove), null, AtMeters(2.6f), 20);
            int hpBeforeSpore = sporeWild.Combatant.Hp;
            Assert.That(eSpore.TryDirectCast(caster.Id, 0, CombatAi.NoTarget, 100), Is.True);
            Assert.That(sporeWild.Combatant.Hp, Is.LessThan(hpBeforeSpore));

            // SaltSpray adds +10% damage to Metal targets vs Clear.
            var eClear = new Encounter(_planet, _balance, new LandSurface(), 63UL);
            var eSalt = new Encounter(_planet, _balance, new LandSurface(), 63UL);
            eSalt.SetWeather(WeatherProfiles.For(WeatherKind.SaltSpray));

            EncounterUnit cClear = eClear.AddCreature(EncounterSide.Player, MakeCreature("c1", Element.Water, neutralMove), null, AtMeters(0f), 20);
            EncounterUnit cSalt = eSalt.AddCreature(EncounterSide.Player, MakeCreature("c2", Element.Water, neutralMove), null, AtMeters(0f), 20);
            eClear.Field(cClear.Id, AtMeters(0f), false, 0);
            eSalt.Field(cSalt.Id, AtMeters(0f), false, 0);
            cClear.Forward = cSalt.Forward = new float3(1f, 0f, 0f);
            cClear.Combatant.Book.Apply("acc", 0, new EffectSpec(EffectType.AccuracyMod, false, default, 100, 0, 1), 10000, 0);
            cSalt.Combatant.Book.Apply("acc", 0, new EffectSpec(EffectType.AccuracyMod, false, default, 100, 0, 1), 10000, 0);

            EncounterUnit wClear = eClear.AddWildT(MakeCreature("m1", Element.Metal, neutralMove), null, AtMeters(1.8f), 20);
            EncounterUnit wSalt = eSalt.AddWildT(MakeCreature("m2", Element.Metal, neutralMove), null, AtMeters(1.8f), 20);
            int beforeClear = wClear.Combatant.Hp;
            int beforeSalt = wSalt.Combatant.Hp;
            eClear.TryDirectCast(cClear.Id, 0, CombatAi.NoTarget, 100);
            eSalt.TryDirectCast(cSalt.Id, 0, CombatAi.NoTarget, 100);

            Assert.That(beforeSalt - wSalt.Combatant.Hp, Is.GreaterThan(beforeClear - wClear.Combatant.Hp),
                "SaltSpray must boost damage taken by Metal targets");
        }

        [Test]
        public void CrystalDust_extends_Light_range_and_IonStorm_expands_Shock_conduction()
        {
            MoveDef lightMove = MakeMove("lt_cd", Element.Light, MoveKind.Damage, 35, MoveShape.Front, 3000);
            var eClear = new Encounter(_planet, _balance, new LandSurface(), 64UL);
            var eCrystal = new Encounter(_planet, _balance, new LandSurface(), 64UL);
            eCrystal.SetWeather(WeatherProfiles.For(WeatherKind.CrystalDust));

            EncounterUnit uC = eClear.AddCreature(EncounterSide.Player, MakeCreature("ulc", Element.Light, lightMove), null, AtMeters(0f), 20);
            EncounterUnit uK = eCrystal.AddCreature(EncounterSide.Player, MakeCreature("ulk", Element.Light, lightMove), null, AtMeters(0f), 20);
            eClear.Field(uC.Id, AtMeters(0f), false, 0);
            eCrystal.Field(uK.Id, AtMeters(0f), false, 0);
            uC.Forward = uK.Forward = new float3(1f, 0f, 0f);
            uC.Combatant.Book.Apply("acc", 0, new EffectSpec(EffectType.AccuracyMod, false, default, 100, 0, 1), 10000, 0);
            uK.Combatant.Book.Apply("acc", 0, new EffectSpec(EffectType.AccuracyMod, false, default, 100, 0, 1), 10000, 0);

            // Base Front range 3000 mm -> extended +15% under CrystalDust to 3450 mm. Target at 4.0 m hits with body radius overlap under boost.
            EncounterUnit wC = eClear.AddWildT(MakeCreature("wc", Element.Earth, lightMove), null, AtMeters(4.15f), 20);
            EncounterUnit wK = eCrystal.AddWildT(MakeCreature("wk", Element.Earth, lightMove), null, AtMeters(4.15f), 20);
            int hc0 = wC.Combatant.Hp;
            int hk0 = wK.Combatant.Hp;
            eClear.TryDirectCast(uC.Id, 0, CombatAi.NoTarget, 100);
            eCrystal.TryDirectCast(uK.Id, 0, CombatAi.NoTarget, 100);
            Assert.That(wC.Combatant.Hp, Is.EqualTo(hc0));
            Assert.That(wK.Combatant.Hp, Is.LessThan(hk0), "CrystalDust extends Light move range by +15%");

            // IonStorm expands Shock/Thunder conduction hop radius by +2 m (5 m -> 7 m).
            MoveDef thMove = MakeMove("th_is", Element.Thunder, MoveKind.Damage, 35, MoveShape.Front, 2500);
            var eIon = new Encounter(_planet, _balance, new LandSurface(), 65UL);
            eIon.SetWeather(WeatherProfiles.For(WeatherKind.IonStorm));
            EncounterUnit uTh = eIon.AddCreature(EncounterSide.Player, MakeCreature("uth", Element.Thunder, thMove), null, AtMeters(0f), 20);
            eIon.Field(uTh.Id, AtMeters(0f), false, 0);
            uTh.Forward = new float3(1f, 0f, 0f);
            uTh.Combatant.Book.Apply("acc", 0, new EffectSpec(EffectType.AccuracyMod, false, default, 100, 0, 1), 10000, 0);

            EncounterUnit conductorFoe = eIon.AddWildT(MakeCreature("cw_is", Element.Water, thMove), null, AtMeters(1.2f), 20);
            conductorFoe.Combatant.Ailments.ApplyBuildup(Ailment.Soaked, 200, 100, 0, false, false, 1000, 1000,
                100, 100, LevelCurve.PpmOne, conductorFoe.Combatant.MaxHp, 0);
            EncounterUnit farWetFoe = eIon.AddWildT(MakeCreature("fw", Element.Water, thMove), null, AtMeters(7.5f), 20);
            farWetFoe.Combatant.Ailments.ApplyBuildup(Ailment.Soaked, 200, 100, 0, false, false, 1000, 1000,
                100, 100, LevelCurve.PpmOne, farWetFoe.Combatant.MaxHp, 0);
            int beforeIon = farWetFoe.Combatant.Hp;
            eIon.TryDirectCast(uTh.Id, 0, CombatAi.NoTarget, 100);
            Assert.That(farWetFoe.Combatant.Hp, Is.LessThan(beforeIon), "IonStorm conducts across 7 m to soaked unit");
        }

        [Test]
        public void Tornado_SolarFlare_and_Miasma_apply_unique_weather_rules()
        {
            MoveDef m = MakeMove("m_tsm", Element.Shadow, MoveKind.Damage, 20, MoveShape.Front, 2000);

            // Tornado: updraft + core Turbulent + player tornado launch.
            var eTor = new Encounter(_planet, _balance, new LandSurface(), 66UL);
            eTor.AttachPlayer(new PlayerVitals(_balance.Player), 100, 100);
            eTor.SetWeather(WeatherProfiles.For(WeatherKind.Tornado));
            float3 eye = AtMeters(0f);
            eTor.SetWeatherInteractionContext(
                (_, _) => StateFor(WeatherKind.Tornado),
                vorticesAt: (_, _, list) => list.Add(new WindVortex(VortexKind.Tornado, eye, 4f, 16f, 1, 900, 150)));
            EncounterUnit coreWild = eTor.AddWildT(MakeCreature("cw", Element.Wood, m), null, AtMeters(2.0f), 20);
            eTor.Tick(100, 100, _planet.ToWorld(AtMeters(1.5f), 0f), Free, CombatAi.NoTarget);
            Assert.That(eTor.SampleUpdraftPermille(_planet.ToWorld(AtMeters(9.0f), 0f), 100), Is.EqualTo(1000));
            Assert.That(coreWild.Combatant.Ailments.IsActive(Ailment.Turbulent, 100) ||
                coreWild.Combatant.Ailments.Gauge(Ailment.Turbulent) > 0, Is.True);
            Assert.That(eTor.ConsumePlayerTornadoLaunch(out _, out float upSpeed), Is.True);
            Assert.That(upSpeed, Is.GreaterThan(0f));

            // SolarFlare: 20 s flash pulse + sun-facing Dazzle.
            var eSolar = new Encounter(_planet, _balance, new LandSurface(), 67UL);
            eSolar.SetWeather(WeatherProfiles.For(WeatherKind.SolarFlare));
            eSolar.SetWeatherInteractionContext(
                (_, _) => StateFor(WeatherKind.SolarFlare),
                sunDirAt: (_, _) => new float3(1f, 0f, 0f));
            EncounterUnit facingSun = eSolar.AddWildT(MakeCreature("fs", Element.Shadow, m), null, AtMeters(0f), 20);
            facingSun.Forward = new float3(1f, 0f, 0f);
            eSolar.Tick(20100, 100, _planet.ToWorld(AtMeters(30f), 0f), Free, CombatAi.NoTarget);
            Assert.That(eSolar.IsSolarFlareFlashing, Is.True);
            Assert.That(facingSun.Combatant.Ailments.IsActive(Ailment.Dazzle, 20100), Is.True);

            // Miasma: Shadow stealth conceals slow Shadow ally, does not conceal non-Shadow ally.
            var eMiasma = new Encounter(_planet, _balance, new LandSurface(), 68UL);
            eMiasma.SetWeather(WeatherProfiles.For(WeatherKind.Miasma));
            eMiasma.SetWeatherInteractionContext((_, _) => StateFor(WeatherKind.Miasma));
            EncounterUnit guardWild = eMiasma.AddWildT(MakeCreature("gw", Element.Earth, m, Habit.Dominant), null, AtMeters(0f), 20);
            EncounterUnit shadowAlly = eMiasma.AddCreature(EncounterSide.Player, MakeCreature("sa", Element.Shadow, m), null, AtMeters(16f), 20);
            shadowAlly.Fielded = true;
            shadowAlly.LastMoveSpeedMs = 1.0f;
            eMiasma.Tick(5000, 50, _planet.ToWorld(AtMeters(100f), 0f), Free, shadowAlly.Id);
            Assert.That(guardWild.Engaged, Is.False, "Miasma gives slow Shadow unit stealth outside half detection radius");
            Assert.That(guardWild.Combatant.Ailments.IsActive(Ailment.Toxin, 5000) ||
                guardWild.Combatant.Ailments.Gauge(Ailment.Toxin) > 0, Is.True);
        }

        [Test]
        public void WeatherInteractions_preserve_combat_RNG_determinism()
        {
            MoveDef waterMove = MakeMove("det_w", Element.Water, MoveKind.Damage, 40, MoveShape.Front, 3000);
            CreatureDef aDef = MakeCreature("a", Element.Water, waterMove);
            CreatureDef bDef = MakeCreature("b", Element.Fire, waterMove);

            var e1 = new Encounter(_planet, _balance, new LandSurface(), 99UL);
            var e2 = new Encounter(_planet, _balance, new LandSurface(), 99UL);
            e2.SetWeatherInteractionContext((_, _) => default);

            EncounterUnit u1 = e1.AddCreature(EncounterSide.Player, aDef, null, AtMeters(0f), 20);
            EncounterUnit u2 = e2.AddCreature(EncounterSide.Player, aDef, null, AtMeters(0f), 20);
            e1.Field(u1.Id, AtMeters(0f), false, 0);
            e2.Field(u2.Id, AtMeters(0f), false, 0);
            u1.Forward = u2.Forward = new float3(1f, 0f, 0f);

            EncounterUnit w1 = e1.AddWildT(bDef, null, AtMeters(1.5f), 20);
            EncounterUnit w2 = e2.AddWildT(bDef, null, AtMeters(1.5f), 20);

            for (int t = 1000; t <= 4000; t += 1000)
            {
                e1.Tick(t, 1000, _planet.ToWorld(AtMeters(0f), 0f), Free, CombatAi.NoTarget);
                e2.Tick(t, 1000, _planet.ToWorld(AtMeters(0f), 0f), Free, CombatAi.NoTarget);
                e1.TryDirectCast(u1.Id, 0, CombatAi.NoTarget, t);
                e2.TryDirectCast(u2.Id, 0, CombatAi.NoTarget, t);
            }

            Assert.That(w2.Combatant.Hp, Is.EqualTo(w1.Combatant.Hp));
        }
    }
}
