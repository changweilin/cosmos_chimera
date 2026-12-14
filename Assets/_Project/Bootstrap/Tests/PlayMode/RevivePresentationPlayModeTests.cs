#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Cosmimera.Bootstrap.Demo;
using Cosmimera.Combat;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.WorldGen;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class RevivePresentationPlayModeTests
    {
        private const string Copy = "Assets/_Project/Data/Copy/";

        private static T Load<T>(string path) where T : Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(a, Is.Not.Null, path);
            return a;
        }

        [UnityTest]
        public IEnumerator Consumable_campfire_and_healer_npc_revive_fainted_party_units()
        {
            LogAssert.ignoreFailingMessages = true;
            RunSession session = null;
            try
            {
                var db = Load<GameDatabase>("Assets/_Project/Data/GameDatabase.asset");
                var copy = new DemoCopy("zh-TW", Load<TextAsset>(Copy + "strings.json").text, Load<TextAsset>(Copy + "names.json").text,
                    Load<TextAsset>(Copy + "affixes.json").text, Load<TextAsset>(Copy + "region-themes.json").text,
                    Load<TextAsset>(Copy + "quest-templates.json").text, Load<TextAsset>(Copy + "boss-epithets.json").text);
                CombatBalance balance = CombatBalance.FromJson(Load<TextAsset>(Copy + "balance.json").text);
                Progression progression = Progression.FromJson(Load<TextAsset>(Copy + "balance.json").text);
                var actions = Load<InputActionAsset>("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions");
                var wild = new List<CreatureDef>();
                var party = new List<CreatureDef>();
                PlanetTypeDef type = null;
                foreach (GameDef d in db.All)
                {
                    if (d is CreatureDef c)
                    {
                        (c.LineId.StartsWith("starter_") ? party : wild).Add(c);
                    }
                    else if (d is PlanetTypeDef t && (type == null || t.Id == "verdant_planet"))
                    {
                        type = t;
                    }
                }

                party.RemoveAll(c => c.Stage != CreatureStage.Adult);
                session = new GameObject("ReviveTestRun").AddComponent<RunSession>();
                session.Configure(copy, balance, actions,
                    Load<Material>("Assets/_Project/Bootstrap/SandboxTerrain.mat"),
                    new RunSetup
                    {
                        PlanetType = type, Seed = 2026, Radius = 640f, BossStage = CreatureStage.Adolescent, Party = party,
                        PartyIds = Enumerable.Range(1, party.Count).ToList(),
                        PartyExp = Enumerable.Repeat(progression.XpThreshold(progression.StarterLevel), party.Count).ToList(),
                        Progression = progression, Materials = MaterialDrops.FromJson(Load<TextAsset>(Copy + "balance.json").text),
                        EnvMaterials = EnvMaterials.FromJson(Load<TextAsset>(Copy + "env-materials.json").text),
                    }, wild, _ => { }, Load<Shader>("Assets/_Project/Art/Shaders/ToonTerrain.shader"),
                    Load<Shader>("Assets/_Project/Art/Shaders/ToonOutlined.shader"), Load<Shader>("Assets/_Project/Art/Shaders/Stars.shader"));

                float deadline = Time.realtimeSinceStartup + 60f;
                while (!session.StartedForTests && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }

                Assert.That(session.StartedForTests, Is.True);
                int unitId = session.ActivePartyUnitForTests;
                Assert.That(unitId, Is.GreaterThanOrEqualTo(0));
                Assert.That(session.ReviveSalveCountForTests, Is.EqualTo(2));

                // 1. NotFainted when alive.
                Assert.That(session.TryUseReviveConsumableForTests(unitId, out _), Is.EqualTo(ReviveResult.NotFainted));

                // 2. Faint the unit and revive via ConsumableItem (Moon tier = 30% HP out of combat).
                session.FaintUnitForTests(unitId);
                Assert.That(session.UnitForTests(unitId).IsFainted, Is.True);
                Assert.That(session.TryUseReviveConsumableForTests(unitId, out string msg), Is.EqualTo(ReviveResult.Ok), msg);
                Assert.That(session.ReviveSalveCountForTests, Is.EqualTo(1));
                RunSession.UnitSnapshot afterItem = session.UnitForTests(unitId);
                Assert.That(afterItem.IsFainted, Is.False);
                Assert.That(afterItem.Hp, Is.EqualTo(ReviveRules.ComputeReviveHp(afterItem.MaxHp, PlanetSize.Moon, false)));

                // 3. Faint again while standing at the landing campfire and revive via CampfireOrSpring interact.
                session.FaintUnitForTests(unitId);
                Assert.That(session.UnitForTests(unitId).IsFainted, Is.True);
                Assert.That(session.TryFieldReviveInteractForTests(out ReviveSource src, out int count), Is.True);
                Assert.That(src, Is.EqualTo(ReviveSource.CampfireOrSpring));
                Assert.That(count, Is.EqualTo(1));
                Assert.That(session.UnitForTests(unitId).IsFainted, Is.False);

                // 4. Move to a settlement Healer NPC (if present) and verify NpcHeal revive.
                RunPopulace populace = session.PopulaceForTests;
                if (populace != null && populace.Residents != null)
                {
                    for (int i = 0; i < populace.Residents.Count; i++)
                    {
                        if (populace.Residents[i].Role != NpcRole.Healer) continue;
                        session.FaintUnitForTests(unitId);
                        session.TeleportPlayerForTests(populace.Residents[i].Direction);
                        Assert.That(session.TryFieldReviveInteractForTests(out ReviveSource npcSrc, out int npcCount), Is.True);
                        Assert.That(npcSrc, Is.EqualTo(ReviveSource.NpcHeal));
                        Assert.That(npcCount, Is.EqualTo(1));
                        Assert.That(session.UnitForTests(unitId).IsFainted, Is.False);
                        break;
                    }
                }
            }
            finally
            {
                if (session != null) Object.DestroyImmediate(session.gameObject);
                LogAssert.ignoreFailingMessages = false;
            }

            yield return null;
        }
    }
}
#endif
