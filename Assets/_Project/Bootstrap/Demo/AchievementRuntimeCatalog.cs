using System;
using System.Collections.Generic;
using Cosmimera.Codex;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.Save;
using Newtonsoft.Json.Linq;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>Localized display text for a single achievement (P7-13 / SM-16).</summary>
    /// <remarks>Pre: none. Post: immutable non-null strings. Side effects: none.</remarks>
    public readonly struct AchievementText
    {
        /// <summary>Creates a localized achievement text entry.</summary>
        /// <remarks>Pre: none (nulls normalized to empty). Post: immutable. Side effects: none.</remarks>
        public AchievementText(string name, string description, string hiddenHint)
        {
            Name = name ?? string.Empty;
            Description = description ?? string.Empty;
            HiddenHint = hiddenHint ?? string.Empty;
        }

        /// <summary>Localized display title.</summary>
        /// <remarks>Pre: initialized. Post: non-null string. Side effects: none.</remarks>
        public string Name { get; }

        /// <summary>Localized unlock description.</summary>
        /// <remarks>Pre: initialized. Post: non-null string. Side effects: none.</remarks>
        public string Description { get; }

        /// <summary>Optional hint shown while locked and hidden.</summary>
        /// <remarks>Pre: initialized. Post: non-null string. Side effects: none.</remarks>
        public string HiddenHint { get; }
    }

    /// <summary>
    /// Runtime loader and <see cref="LobbySave"/> adapter for <c>achievements.json</c> and its trilingual
    /// l10n tables, delegating evaluation to <see cref="AchievementEvaluator"/> (P7-13 / SM-16).
    /// </summary>
    /// <remarks>
    /// Pre: constructed via <see cref="FromJson"/> with schema-valid JSON.
    /// Post: immutable catalog and deterministic save-to-snapshot mapping.
    /// Side effects: none.
    /// </remarks>
    public sealed class AchievementRuntimeCatalog
    {
        private readonly List<AchievementDefinition> _definitions;
        private readonly Dictionary<string, AchievementDefinition> _byId;
        private readonly Dictionary<string, Dictionary<string, AchievementText>> _localized;

        private AchievementRuntimeCatalog(
            List<AchievementDefinition> definitions,
            Dictionary<string, Dictionary<string, AchievementText>> localized)
        {
            _definitions = definitions;
            _byId = new Dictionary<string, AchievementDefinition>(definitions.Count, StringComparer.Ordinal);
            for (int i = 0; i < definitions.Count; i++)
            {
                _byId[definitions[i].Id] = definitions[i];
            }

            _localized = localized;
        }

        /// <summary>All parsed achievement definitions ordered as loaded.</summary>
        /// <remarks>Pre: initialized. Post: non-null read-only list. Side effects: none.</remarks>
        public IReadOnlyList<AchievementDefinition> Definitions => _definitions;

        /// <summary>Parses <c>achievements.json</c> and optional trilingual localization JSON tables.</summary>
        /// <remarks>
        /// Pre: <paramref name="catalogJson"/> is non-whitespace valid JSON matching <c>achievement.schema.json</c>.
        /// Post: returns immutable catalog with all rules parsed.
        /// Side effects: none.
        /// </remarks>
        public static AchievementRuntimeCatalog FromJson(
            string catalogJson,
            string zhTwJson = null,
            string enJson = null,
            string jaJson = null)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(catalogJson), "catalogJson is required");

            JObject root = JObject.Parse(catalogJson);
            JArray arr = (JArray)root["achievements"];
            Contract.Requires(arr != null, "achievements array is missing");

            var defs = new List<AchievementDefinition>(arr.Count);
            for (int i = 0; i < arr.Count; i++)
            {
                JObject item = (JObject)arr[i];
                string id = (string)item["id"];
                string steamApiName = (string)item["steam_api_name"];
                AchievementCategory category = ParseCategory((string)item["category"]);
                AchievementTier tier = ParseTier((string)item["tier"]);
                bool hidden = (bool?)item["hidden"] ?? false;
                int displayOrder = (int?)item["display_order"] ?? (i + 1);
                string steamStatName = (string)item["steam_stat_name"] ?? string.Empty;
                AchievementRuleSpec rule = ParseRule((JObject)item["rule"]);

                defs.Add(new AchievementDefinition(id, steamApiName, category, tier, hidden, displayOrder, steamStatName, rule));
            }

            var localized = new Dictionary<string, Dictionary<string, AchievementText>>(StringComparer.Ordinal)
            {
                ["zh-TW"] = ParseLocaleTable(zhTwJson),
                ["en"] = ParseLocaleTable(enJson),
                ["ja"] = ParseLocaleTable(jaJson),
            };

            return new AchievementRuntimeCatalog(defs, localized);
        }

        /// <summary>Resolves localized display text for an achievement ID (falling back to zh-TW then ID).</summary>
        /// <remarks>Pre: <paramref name="achievementId"/> non-empty. Post: returns non-null AchievementText. Side effects: none.</remarks>
        public AchievementText GetText(string achievementId, string locale)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(achievementId), "achievementId is required");

            string normalized = string.IsNullOrWhiteSpace(locale) ? "zh-TW" : locale;
            if (_localized.TryGetValue(normalized, out Dictionary<string, AchievementText> table) &&
                table.TryGetValue(achievementId, out AchievementText entry))
            {
                return entry;
            }

            if (_localized.TryGetValue("zh-TW", out Dictionary<string, AchievementText> fallback) &&
                fallback.TryGetValue(achievementId, out AchievementText fbEntry))
            {
                return fbEntry;
            }

            return new AchievementText(achievementId, string.Empty, string.Empty);
        }

        /// <summary>Looks up an achievement definition by canonical ID.</summary>
        /// <remarks>Pre: <paramref name="achievementId"/> may be null/empty. Post: returns true iff found. Side effects: none.</remarks>
        public bool TryGetDefinition(string achievementId, out AchievementDefinition definition)
        {
            if (string.IsNullOrEmpty(achievementId))
            {
                definition = null;
                return false;
            }

            return _byId.TryGetValue(achievementId, out definition);
        }

        /// <summary>Builds a deterministic <see cref="AchievementProgressSnapshot"/> from live save state and database.</summary>
        /// <remarks>
        /// Pre: <paramref name="save"/> is non-null.
        /// Post: maps story flags, codex counts, trials, captures, homesteads, crafting, and mythic captures into canonical metric keys.
        /// Side effects: none.
        /// </remarks>
        public static AchievementProgressSnapshot BuildSnapshot(
            LobbySave save,
            GameDatabase database,
            IEnumerable<string> previouslyUnlockedIds = null)
        {
            Contract.Requires(save != null, "save is required");

            AchievementProgressSnapshot.ExtractCodexCounts(
                save.Codex,
                out int creaturesBasic,
                out int creaturesComplete,
                out int charactersComplete,
                out int skillsComplete,
                out IReadOnlyList<string> completedCodexIds);

            var distinctElements = new HashSet<Element>();
            if (database != null)
            {
                for (int i = 0; i < save.Owned.Count; i++)
                {
                    if (database.TryGet(save.Owned[i].SpeciesId, out CreatureDef def) && def.Mastery.Count > 0)
                    {
                        Element top = def.Mastery[0].Element;
                        int topVal = def.Mastery[0].Value;
                        for (int m = 1; m < def.Mastery.Count; m++)
                        {
                            if (def.Mastery[m].Value > topVal)
                            {
                                topVal = def.Mastery[m].Value;
                                top = def.Mastery[m].Element;
                            }
                        }

                        distinctElements.Add(top);
                    }
                }
            }

            int trainersDefeated = 0;
            IReadOnlyList<TrainerBattleCount> trainerCounts = save.TrainerBattlesSnapshot();
            for (int i = 0; i < trainerCounts.Count; i++)
            {
                trainersDefeated += Math.Max(0, trainerCounts[i].Count);
            }

            IReadOnlyList<string> trials = save.CompletedTrialsSnapshot();
            IReadOnlyList<string> capturedMythics = save.CapturedMythicsSnapshot();
            IReadOnlyList<string> rawStoryEvents = save.CompletedStoryEventsSnapshot();
            IReadOnlyList<string> recipes = save.DiscoveredRecipesSnapshot();
            IReadOnlyList<string> sideQuests = save.CompletedSideQuestsSnapshot();

            var storyFlags = new HashSet<string>(rawStoryEvents, StringComparer.Ordinal);
            if (save.TutorialDone)
            {
                storyFlags.Add("beginner_quest_complete");
            }

            if (storyFlags.Contains(BlackHoleMainStoryArcRules.EventLeader1Baiye))
            {
                storyFlags.Add("bh_leader_duel_1_cleared");
            }

            if (storyFlags.Contains(BlackHoleMainStoryArcRules.EventLeader2Barba))
            {
                storyFlags.Add("bh_leader_duel_2_cleared");
            }

            if (storyFlags.Contains(BlackHoleMainStoryArcRules.EventLeader3Evelyn))
            {
                storyFlags.Add("bh_leader_duel_3_cleared");
            }

            if (storyFlags.Contains(BlackHoleMainStoryArcRules.EventLeader4Sara))
            {
                storyFlags.Add("bh_leader_duel_4_cleared");
            }

            if (storyFlags.Contains(BlackHoleMainStoryArcRules.EventPalacePhase3Finale) ||
                save.RivalQuestDone || save.NgPlusUnlocked)
            {
                storyFlags.Add("bh_singularity_finale_cleared");
            }

            if (string.Equals(save.FirstLoopPolarMythic, "thunder", StringComparison.Ordinal))
            {
                storyFlags.Add("polar_mythic_thunder_awakened");
            }
            else if (string.Equals(save.FirstLoopPolarMythic, "shadow", StringComparison.Ordinal))
            {
                storyFlags.Add("polar_mythic_shadow_awakened");
            }

            if (save.NgPlusUnlocked)
            {
                storyFlags.Add("ng_plus_loop_started");
            }

            int fieldUtilitiesUnlocked = sideQuests.Count + trials.Count;
            var metrics = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                [AchievementMetricKeys.TrialsCompleted] = trials.Count,
                [AchievementMetricKeys.CodexCreaturesBasic] = creaturesBasic,
                [AchievementMetricKeys.CodexCreaturesComplete] = creaturesComplete,
                [AchievementMetricKeys.CodexCharactersComplete] = charactersComplete,
                [AchievementMetricKeys.CodexSkillsComplete] = skillsComplete,
                [AchievementMetricKeys.CreaturesCapturedTotal] = save.Owned.Count,
                [AchievementMetricKeys.DistinctElementsCaptured] = distinctElements.Count,
                [AchievementMetricKeys.TrainersDefeated] = trainersDefeated,
                [AchievementMetricKeys.HomesteadsLiberated] = save.Homesteads.Count,
                [AchievementMetricKeys.HomesteadSlotsUnlocked] = save.UnlockedHomesteadSlotCount(),
                [AchievementMetricKeys.DishesCookedTotal] = recipes.Count,
                [AchievementMetricKeys.FieldUtilitiesUnlocked] = fieldUtilitiesUnlocked,
                [AchievementMetricKeys.SettlementsVisited] = Math.Min(9, save.DefeatedGatekeepersSnapshot().Count + (save.TutorialDone ? 1 : 0)),
            };

            return new AchievementProgressSnapshot(
                Math.Max(1, save.LoadedFormatVersion),
                metrics,
                storyFlags,
                capturedMythics,
                completedCodexIds,
                previouslyUnlockedIds);
        }

        /// <summary>Evaluates all loaded achievements against the provided <see cref="LobbySave"/>.</summary>
        /// <remarks>Pre: <paramref name="save"/> non-null. Post: returns deterministic evaluation result. Side effects: none.</remarks>
        public AchievementEvaluationResult Evaluate(
            LobbySave save,
            GameDatabase database,
            IEnumerable<string> previouslyUnlockedIds = null)
        {
            AchievementProgressSnapshot snapshot = BuildSnapshot(save, database, previouslyUnlockedIds);
            return AchievementEvaluator.Evaluate(_definitions, snapshot);
        }

        private static Dictionary<string, AchievementText> ParseLocaleTable(string json)
        {
            var dict = new Dictionary<string, AchievementText>(StringComparer.Ordinal);
            if (string.IsNullOrWhiteSpace(json))
            {
                return dict;
            }

            JObject obj = JObject.Parse(json);
            foreach (JProperty prop in obj.Properties())
            {
                if (prop.Value is JObject entry)
                {
                    dict[prop.Name] = new AchievementText(
                        (string)entry["name"],
                        (string)entry["description"],
                        (string)entry["hidden_hint"]);
                }
            }

            return dict;
        }

        private static AchievementRuleSpec ParseRule(JObject ruleObj)
        {
            Contract.Requires(ruleObj != null, "rule object is missing");
            string type = (string)ruleObj["type"];
            return type switch
            {
                "metric_threshold" => AchievementRuleSpec.MetricThreshold(
                    (string)ruleObj["metric"],
                    (int)ruleObj["target_value"]),
                "story_event_all" => AchievementRuleSpec.StoryEventAll(ReadStringList(ruleObj, "required_flags")),
                "story_event_any" => AchievementRuleSpec.StoryEventAny(ReadStringList(ruleObj, "required_flags")),
                "mythic_captured_all" => AchievementRuleSpec.MythicCapturedAll(ReadStringList(ruleObj, "required_ids")),
                "mythic_captured_count" => AchievementRuleSpec.MythicCapturedCount((int)ruleObj["target_value"]),
                "codex_entries_all" => AchievementRuleSpec.CodexEntriesAll(ReadStringList(ruleObj, "required_ids")),
                "compound_all" => ParseCompoundAll(ruleObj),
                _ => throw new FormatException($"Unsupported achievement rule type: {type}"),
            };
        }

        private static AchievementRuleSpec ParseCompoundAll(JObject ruleObj)
        {
            JArray sub = (JArray)ruleObj["sub_rules"];
            Contract.Requires(sub != null && sub.Count >= 2, "compound_all requires >= 2 sub_rules");
            var list = new List<AchievementRuleSpec>(sub.Count);
            for (int i = 0; i < sub.Count; i++)
            {
                list.Add(ParseRule((JObject)sub[i]));
            }

            return AchievementRuleSpec.CompoundAll(list);
        }

        private static string[] ReadStringList(JObject obj, string key)
        {
            JArray arr = (JArray)obj[key];
            Contract.Requires(arr != null && arr.Count >= 1, $"rule list '{key}' must be non-empty");
            var result = new string[arr.Count];
            for (int i = 0; i < arr.Count; i++)
            {
                result[i] = (string)arr[i];
            }

            return result;
        }

        private static AchievementCategory ParseCategory(string raw) => raw switch
        {
            "story" => AchievementCategory.Story,
            "codex" => AchievementCategory.Codex,
            "capture" => AchievementCategory.Capture,
            "mythic" => AchievementCategory.Mythic,
            "combat" => AchievementCategory.Combat,
            "homestead" => AchievementCategory.Homestead,
            "crafting" => AchievementCategory.Crafting,
            "exploration" => AchievementCategory.Exploration,
            "multiplayer" => AchievementCategory.Multiplayer,
            "mastery" => AchievementCategory.Mastery,
            _ => throw new FormatException($"Unsupported achievement category: {raw}"),
        };

        private static AchievementTier ParseTier(string raw) => raw switch
        {
            "bronze" => AchievementTier.Bronze,
            "silver" => AchievementTier.Silver,
            "gold" => AchievementTier.Gold,
            "platinum" => AchievementTier.Platinum,
            _ => throw new FormatException($"Unsupported achievement tier: {raw}"),
        };
    }
}
