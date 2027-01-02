using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.WorldGen;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Cosmimera.Creatures.Tests
{
    // Golden vectors come from the Python reference (tools/balance/generate_level_rewards.py, SOL 2026-11-09), so the
    // C# port and the approved option-A model must agree on every integer.
    public sealed class ProgressionTests
    {
        private static readonly Progression P = Make.Progression;

        private static JObject Golden() => JObject.Parse(File.ReadAllText(Path.Combine(
            Path.GetFullPath(Path.Combine(Application.dataPath, "..")), "tools", "balance", "golden_level_rewards.json")));

        private static string BalanceJson() => File.ReadAllText(Path.Combine(
            Path.GetFullPath(Path.Combine(Application.dataPath, "..")), "Data", "balance.json"));

        private static SpawnRole Role(string r) => r == "elite" ? SpawnRole.Elite : r == "boss" ? SpawnRole.Boss : SpawnRole.Normal;

        private static XpSource Source(string s) => s switch
        {
            "wild" => XpSource.Wild,
            "capture" => XpSource.Capture,
            "quest_step" => XpSource.QuestStep,
            "quest_chain" => XpSource.QuestChain,
            "boss" => XpSource.Boss,
            "trainer" => XpSource.Trainer,
            _ => throw new System.ArgumentException(s),
        };

        [Test]
        public void Thresholds_and_costs_match_the_reference()
        {
            JToken t = Golden()["thresholds"];
            for (int level = 1; level <= 100; level++)
            {
                Assert.AreEqual((int)t["T"][level], P.XpThreshold(level), $"T({level})");
            }

            for (int level = 1; level < 100; level++)
            {
                Assert.AreEqual((int)t["C"][level], P.XpToNext(level), $"C({level})");
            }

            Assert.AreEqual(248528, P.MaxExp, "level-progression.md table");
            Assert.AreEqual(1106, P.XpThreshold(10));
        }

        [Test]
        public void LevelOf_matches_the_reference()
        {
            foreach (JToken c in Golden()["level_of_xp"])
            {
                Assert.AreEqual((int)c["level"], P.LevelOf((int)c["xp"]), $"xp {c["xp"]}");
            }
        }

        [Test]
        public void Scaled_stats_match_the_reference()
        {
            foreach (JToken c in Golden()["scaled_stat"])
            {
                int b = (int)c["base"];
                CreatureStats s = new CreatureStats(b, b, b, b, b, b).AtLevel((int)c["level"]);
                Assert.AreEqual((int)c["value"], s.Speed, $"base {b} level {c["level"]}");
                Assert.AreEqual(b, s.YangDef);
            }
        }

        [Test]
        public void Scaled_hp_follows_the_exponential_level_curve()
        {
            foreach (JToken c in Golden()["scaled_hp"])
            {
                int b = (int)c["base"];
                CreatureStats s = new CreatureStats(b, b, b, b, b, b).AtLevel((int)c["level"]);
                Assert.AreEqual((int)c["value"], s.Hp, $"base {b} level {c["level"]}");
            }

            JArray ppm = (JArray)Golden()["level_scale_ppm"];
            for (int level = 1; level <= 100; level++)
            {
                Assert.AreEqual((int)ppm[level], LevelCurve.Ppm(level), $"level {level}");
            }
        }

        [Test]
        public void Wild_levels_match_the_reference()
        {
            foreach (JToken c in Golden()["wild_level"])
            {
                Assert.AreEqual((int)c["level"], P.WildLevel((int)c["difficulty"], (int)c["tier"], Role((string)c["role"])),
                    c.ToString());
            }
        }

        [Test]
        public void Source_xp_matches_the_reference()
        {
            foreach (JToken c in Golden()["source_xp"])
            {
                XpSource source = Source((string)c["source"]);
                bool elite = source == XpSource.Wild && (string)c["role"] == "elite";
                Assert.AreEqual((int)c["xp"], P.SourceXp(source, (int)c["level"], elite), c.ToString());
            }
        }

        [Test]
        public void Migration_matches_the_reference()
        {
            foreach (JToken c in Golden()["migrate"])
            {
                int expected = (int)c["xp"];
                if ((bool)c["already_cumulative"])
                {
                    // A format-2 save only clips (LobbySave.FromJson); there is nothing else to port.
                    Assert.AreEqual(expected, System.Math.Min((int)c["old_xp"], P.MaxExp));
                }
                else
                {
                    Assert.AreEqual(expected, P.MigrationExp((CreatureStage)(int)c["stage"]), c.ToString());
                }
            }
        }

        [Test]
        public void Settlements_match_the_reference()
        {
            foreach (JToken c in Golden()["settle"])
            {
                JToken input = c["inputs"];
                JToken output = c["outputs"];
                var recipients = new List<XpRecipient>();
                var mains = (JArray)input["mains"];
                foreach (JToken m in mains)
                {
                    recipients.Add(new XpRecipient((int)m["id"], (int)m["xp"], (bool)m["dead"], (bool)m["appeared"], -1));
                }

                for (int i = 0; i < mains.Count; i++)
                {
                    JToken group = input["sidekicks"]?[((int)mains[i]["id"]).ToString()];
                    foreach (JToken s in group ?? new JArray())
                    {
                        recipients.Add(new XpRecipient((int)s["id"], (int)s["xp"], (bool)s["dead"], false, i));
                    }
                }

                XpSettlement r = P.Settle((int)input["E"], recipients);
                string name = (string)c["name"];
                for (int i = 0; i < recipients.Count; i++)
                {
                    string id = recipients[i].InstanceId.ToString();
                    Assert.AreEqual((int)output["paid"][id], r.Paid[i], $"{name} paid {id}");
                    string bucket = recipients[i].Owner == -1 ? "main_assigned" : "sidekick_assigned";
                    Assert.AreEqual((int)output[bucket][id], r.Assigned[i], $"{name} {bucket} {id}");
                }

                AssertFraction((string)output["main_loss"], 2 * r.MainLoss, name + " main_loss");
                AssertFraction((string)output["sidekick_loss"], r.SidekickEntitlementHalves - 2 * r.SidekickPaid,
                    name + " sidekick_loss");
            }
        }

        // expected is "n/d"; actual is the loss counted in half points.
        private static void AssertFraction(string expected, long actualHalves, string message)
        {
            string[] parts = expected.Split('/');
            long n = long.Parse(parts[0]);
            long d = long.Parse(parts[1]);
            Assert.AreEqual(2 * n, actualHalves * d, message + " = " + expected);
        }

        [Test]
        public void Party_order_does_not_change_who_gets_the_remainder()
        {
            var a = new[] { new XpRecipient(5, 0, false, true, -1), new XpRecipient(2, 0, false, true, -1), new XpRecipient(9, 0, false, true, -1) };
            XpSettlement ra = P.Settle(10, a);
            XpSettlement rb = P.Settle(10, a.Reverse().ToArray());
            Assert.AreEqual(new[] { 3, 4, 3 }, ra.Paid.ToArray(), "id 2 has the smallest id and gets the extra point");
            Assert.AreEqual(new[] { 3, 4, 3 }, rb.Paid.ToArray());
        }

        [Test]
        public void Level_queries_reject_out_of_range_input()
        {
            Assert.Throws<ContractException>(() => P.XpThreshold(0));
            Assert.Throws<ContractException>(() => P.XpThreshold(101));
            Assert.Throws<ContractException>(() => P.XpToNext(100));
            Assert.Throws<ContractException>(() => P.LevelOf(-1));
            Assert.AreEqual(100, P.LevelOf(int.MaxValue));
            Assert.Throws<ContractException>(() => P.WildLevel(0, 0, SpawnRole.Normal));
            Assert.Throws<ContractException>(() => P.WildLevel(11, 0, SpawnRole.Normal));
            Assert.Throws<ContractException>(() => P.WildLevel(1, 3, SpawnRole.Normal));
            Assert.Throws<ContractException>(() => P.WildLevel(1, 0, (SpawnRole)9));
            Assert.Throws<ContractException>(() => P.SourceXp(XpSource.Wild, 0, false));
            Assert.Throws<ContractException>(() => P.SourceXp(XpSource.Boss, 10, true), "only a wild defeat is elite");
            Assert.Throws<ContractException>(() => P.SourceXp((XpSource)9, 10, false));
            Assert.Throws<ContractException>(() => P.MigrationExp((CreatureStage)9));
            Assert.Throws<ContractException>(() => new CreatureStats(61, 1, 1, 1, 1, 1).AtLevel(0));
            Assert.Throws<ContractException>(() => new CreatureStats(61, 1, 1, 1, 1, 1).AtLevel(101));
        }

        [Test]
        public void Settle_rejects_malformed_recipient_lists()
        {
            var main = new XpRecipient(1, 0, false, true, -1);
            Assert.Throws<ContractException>(() => P.Settle(-1, new[] { main }));
            Assert.Throws<ContractException>(() => P.Settle(1, null));
            Assert.Throws<ContractException>(() => P.Settle(1, new XpRecipient[0]), "no main");
            Assert.Throws<ContractException>(() => P.Settle(1, Enumerable.Range(1, 7).Select(i => new XpRecipient(i, 0, false, true, -1)).ToArray()));
            Assert.Throws<ContractException>(() => P.Settle(1, new[] { main, new XpRecipient(1, 0, false, false, 0) }), "duplicate id");
            Assert.Throws<ContractException>(() => P.Settle(1, new[] { new XpRecipient(0, 0, false, true, -1) }));
            Assert.Throws<ContractException>(() => P.Settle(1, new[] { new XpRecipient(1, -1, false, true, -1) }));
            Assert.Throws<ContractException>(() => P.Settle(1, new[] { main, new XpRecipient(2, 0, false, false, 1) }), "owner must be a main");
            Assert.Throws<ContractException>(() => P.Settle(1, new[] { new XpRecipient(2, 0, false, false, 0), main }), "mains first");
        }

        // SOL core-contracts CC-01: the Settle assertions above would still pass if only Settle validated.
        [Test]
        public void XpRecipient_rejects_bad_id_or_exp_at_construction()
        {
            Assert.Throws<ContractException>(() => new XpRecipient(0, 0, false, true, -1));
            Assert.Throws<ContractException>(() => new XpRecipient(1, -1, false, true, -1));
            Assert.DoesNotThrow(() => new XpRecipient(1, 0, false, true, -1));
        }

        [Test]
        public void Settlement_lists_cannot_be_cast_back_and_mutated()
        {
            XpSettlement s = P.Settle(10, new[] { new XpRecipient(1, 0, false, true, -1) });
            Assert.IsNotInstanceOf<int[]>(s.Paid);
            Assert.IsNotInstanceOf<int[]>(s.Assigned);
            Assert.Throws<System.NotSupportedException>(() => ((IList<int>)s.Paid)[0] = 99);
        }

        [Test]
        public void FromJson_rejects_missing_or_unsupported_sections()
        {
            Assert.Throws<InvalidDataException>(() => Progression.FromJson(""));
            Assert.Throws<InvalidDataException>(() => Progression.FromJson("{}"));
            string json = System.Text.RegularExpressions.Regex.Replace(BalanceJson(), @"\s+", " ");
            Assert.Throws<InvalidDataException>(() => Progression.FromJson(json.Replace("\"sidekick_share_divisor\": 2", "\"sidekick_share_divisor\": 3")));
            Assert.Throws<InvalidDataException>(() => Progression.FromJson(json.Replace("\"xp_growth_numerator\": 105", "\"xp_growth_numerator\": 100")));
            Assert.Throws<InvalidDataException>(() => Progression.FromJson(json.Replace("\"starter_level\": 10", "\"starter_level\": 0")));
            Assert.AreEqual(10, Progression.FromJson(json).StarterLevel);
            // SOL P2-12 R5: the Python envelope (elite 1..100) and no config whose source reward overflows Int32.
            Assert.Throws<InvalidDataException>(() => Progression.FromJson(json.Replace("\"elite_multiplier\": 2", "\"elite_multiplier\": 101")));
            Assert.Throws<InvalidDataException>(() => Progression.FromJson(json.Replace("\"wild\": 80, \"capture\"", "\"wild\": 2147483647, \"capture\"")));
            Assert.Throws<InvalidDataException>(() => Progression.FromJson(json.Replace("\"boss\": 640", "\"boss\": 2147483647")));
            // GD-07: the boss level range must be ordered and inside 1..level_max.
            Assert.Throws<InvalidDataException>(() => Progression.FromJson(json.Replace("\"boss_level_min\": 12", "\"boss_level_min\": 0")));
            Assert.Throws<InvalidDataException>(() => Progression.FromJson(json.Replace("\"boss_level_min\": 12", "\"boss_level_min\": 76")));
            Assert.Throws<InvalidDataException>(() => Progression.FromJson(json.Replace("\"boss_level_max\": 75", "\"boss_level_max\": 101")));
        }

        // The bands live in the schema, CreatureDef and balance.json; tools/tests checks schema == balance.json.
        [Test]
        public void CreatureDef_bands_match_balance_json()
        {
            JToken bands = JObject.Parse(BalanceJson())["progression"]["evolution_level_bands"];
            Assert.AreEqual((int)bands["juvenile"][0], CreatureDef.EvolutionLevelMin[0]);
            Assert.AreEqual((int)bands["juvenile"][1], CreatureDef.EvolutionLevelMax[0]);
            Assert.AreEqual((int)bands["adolescent"][0], CreatureDef.EvolutionLevelMin[1]);
            Assert.AreEqual((int)bands["adolescent"][1], CreatureDef.EvolutionLevelMax[1]);
        }

        // REQ: level-progression.md#玩家等級 (2026-11-10): player curve = creature curve ×6, starting at LV1.
        [Test]
        public void Player_curve_is_six_times_the_creature_curve()
        {
            for (int level = 1; level <= P.MaxLevel; level++)
            {
                Assert.AreEqual(6 * P.XpThreshold(level), P.PlayerXpThreshold(level), $"level {level}");
            }

            Assert.AreEqual(6 * P.MaxExp, P.PlayerMaxExp);
            Assert.AreEqual(1, P.PlayerLevelOf(0));
        }

        [Test]
        public void PlayerLevelOf_switches_exactly_at_each_threshold()
        {
            for (int level = 2; level <= P.MaxLevel; level++)
            {
                int t = P.PlayerXpThreshold(level);
                Assert.AreEqual(level - 1, P.PlayerLevelOf(t - 1), $"just below LV{level}");
                Assert.AreEqual(level, P.PlayerLevelOf(t), $"at LV{level}");
            }

            Assert.AreEqual(P.MaxLevel, P.PlayerLevelOf(int.MaxValue));
            Assert.Throws<ContractException>(() => P.PlayerLevelOf(-1));
            Assert.Throws<ContractException>(() => P.PlayerXpThreshold(0));
            Assert.Throws<ContractException>(() => P.PlayerXpThreshold(P.MaxLevel + 1));
        }

        // REQ: planet-world.md#boss-尺寸 (2026-11-10): adolescent bosses unlock at player LV20, adult at LV35.
        [TestCase(1, CreatureStage.Juvenile)]
        [TestCase(19, CreatureStage.Juvenile)]
        [TestCase(20, CreatureStage.Adolescent)]
        [TestCase(34, CreatureStage.Adolescent)]
        [TestCase(35, CreatureStage.Adult)]
        [TestCase(100, CreatureStage.Adult)]
        public void MaxBossStage_unlocks_by_player_level(int level, CreatureStage expected)
        {
            Assert.AreEqual(expected, P.MaxBossStage(level));
        }

        [Test]
        public void Boss_stage_unlock_levels_and_contracts()
        {
            Assert.AreEqual(1, P.BossStageUnlockLevel(CreatureStage.Juvenile));
            Assert.AreEqual(20, P.BossStageUnlockLevel(CreatureStage.Adolescent));
            Assert.AreEqual(35, P.BossStageUnlockLevel(CreatureStage.Adult));
            Assert.Throws<ContractException>(() => P.MaxBossStage(0));
            Assert.Throws<ContractException>(() => P.MaxBossStage(P.MaxLevel + 1));
            Assert.Throws<ContractException>(() => P.BossStageUnlockLevel((CreatureStage)3));
        }

        [Test]
        public void Player_section_is_validated()
        {
            string json = System.Text.RegularExpressions.Regex.Replace(BalanceJson(), @"\s+", " ");
            const string section = "\"player\": { \"xp_multiplier\": 6, \"boss_stage_unlock_levels\": [ 1, 20, 35 ] }";
            StringAssert.Contains(section, json);
            // JsonUtility ignores unknown keys, so a renamed section reads as a missing one.
            Assert.Throws<InvalidDataException>(() => Progression.FromJson(json.Replace("\"player\":", "\"player_renamed\":")));
            Assert.Throws<InvalidDataException>(() => Progression.FromJson(json.Replace("\"xp_multiplier\": 6", "\"xp_multiplier\": 0")));
            Assert.Throws<InvalidDataException>(() => Progression.FromJson(json.Replace("\"xp_multiplier\": 6", "\"xp_multiplier\": 9000")));
            Assert.Throws<InvalidDataException>(() => Progression.FromJson(json.Replace("[ 1, 20, 35 ]", "[ 2, 20, 35 ]")));
            Assert.Throws<InvalidDataException>(() => Progression.FromJson(json.Replace("[ 1, 20, 35 ]", "[ 1, 35, 20 ]")));
            Assert.Throws<InvalidDataException>(() => Progression.FromJson(json.Replace("[ 1, 20, 35 ]", "[ 1, 20 ]")));
            Assert.Throws<InvalidDataException>(() => Progression.FromJson(json.Replace("[ 1, 20, 35 ]", "[ 1, 20, 101 ]")));
        }
    }
}
