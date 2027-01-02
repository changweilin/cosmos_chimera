using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.WorldGen;

namespace Cosmimera.Lobby
{
    /// <summary>
    /// Pure rules governing Mother Planet settlement companion encounters (non-ambush 45 m preview + full heal),
    /// Cradle Moon formal friend rematch, Rival finale, and main-story track progression.
    /// REQ: docs/design/lobby-meta.md#地球大廳.
    /// </summary>
    /// <remarks>
    /// Pre: valid settlement indices and non-null <see cref="StoryProgressSnapshot"/>.
    /// Post: deterministic encounter plans and track lists with localization keys + placeholder copy.
    /// Side effects: none (pure).
    /// </remarks>
    public static class MainStoryRules
    {
        /// <summary>Distance (m) from a settlement gate/plaza where companion/outpost preview triggers.</summary>
        /// <remarks>REQ: docs/design/lobby-meta.md#地球大廳. Pre: none. Post: constant 45 m. Side effects: none.</remarks>
        public const float PreviewDistanceM = 45f;

        /// <summary>Total number of Mother Planet advanced-terrain trials required for the first-loop finale.</summary>
        /// <remarks>Pre: none. Post: constant 10. Side effects: none.</remarks>
        public const int TotalTerrainTrials = 10;

        /// <summary>Standard player choices offered by non-ambush story encounters.</summary>
        /// <remarks>Pre: none. Post: FightNow and PrepareFirst. Side effects: none.</remarks>
        public static readonly IReadOnlyList<StoryChoice> StandardBattleChoices = new[]
        {
            new StoryChoice(StoryChoiceKind.FightNow, "story.choice.fight_now", "現在應戰"),
            new StoryChoice(StoryChoiceKind.PrepareFirst, "story.choice.prepare_first", "先去整裝"),
        };

        /// <summary>
        /// Evaluates whether approaching or interacting with settlement <paramref name="settlementIndex"/> (0..8)
        /// offers a Friend welcome duel (inside plaza, free full heal) or Rival outpost test (outside gate + campfire).
        /// </summary>
        /// <remarks>
        /// REQ: docs/design/lobby-meta.md#地球大廳.
        /// Pre: 0 &lt;= settlementIndex &lt; 9; progress != null.
        /// Post: returns StoryEncounterPlan.None for #1 Town or already-defeated gatekeepers;
        ///       otherwise FriendWelcome (even #2/#4/#6/#8) or RivalOutpost (odd #3/#5/#7/#9).
        /// Side effects: allocates plan when active.
        /// </remarks>
        public static StoryEncounterPlan EvaluateSettlementEncounter(
            int settlementIndex,
            StoryProgressSnapshot progress,
            string friendName,
            string rivalName)
        {
            Contract.Requires(settlementIndex >= 0 && settlementIndex < LobbyPlanet.SettlementRoster.Count,
                "settlementIndex must be within 0..8");
            Contract.Requires(progress != null, "progress must be non-null");

            if (progress.HasDefeatedGatekeeper(settlementIndex))
            {
                return StoryEncounterPlan.None;
            }

            LobbyGatekeeper role = LobbyPlanet.GatekeeperForSettlement(settlementIndex);
            if (role == LobbyGatekeeper.None)
            {
                return StoryEncounterPlan.None;
            }

            int num = settlementIndex + 1;
            string friend = string.IsNullOrWhiteSpace(friendName) ? "好友" : friendName;
            string rival = string.IsNullOrWhiteSpace(rivalName) ? "宿敵" : rivalName;

            if (role == LobbyGatekeeper.Friend)
            {
                string prefix = $"story.settlement.{num}.friend";
                return new StoryEncounterPlan(
                    StoryEncounterKind.FriendWelcome,
                    $"settlement_{num}_friend",
                    settlementIndex,
                    isOutpostOutsideGate: false,
                    healsTeamBeforeBattle: true,
                    primaryMythic: null,
                    bossTeam: null,
                    previewKey: prefix + ".preview",
                    previewPlaceholder: $"[預告] {num} 號聚落廣場：{friend}正在迎賓地標招手切磋（戰前免費回復）",
                    dialogue: new[]
                    {
                        new StoryDialogueLine(StorySpeakerRole.Friend, friend, prefix + ".line_1",
                            $"歡迎來到 {num} 號聚落！在繼續冒險前先讓我幫全隊回復，來一場切磋吧！"),
                    },
                    choices: StandardBattleChoices);
            }

            string rPrefix = $"story.settlement.{num}.rival";
            return new StoryEncounterPlan(
                StoryEncounterKind.RivalOutpost,
                $"settlement_{num}_rival",
                settlementIndex,
                isOutpostOutsideGate: true,
                healsTeamBeforeBattle: true,
                primaryMythic: null,
                bossTeam: null,
                previewKey: rPrefix + ".preview",
                previewPlaceholder: $"[預告] {num} 號聚落城門外：{rival}於前哨營火旁等候考驗",
                dialogue: new[]
                {
                    new StoryDialogueLine(StorySpeakerRole.Rival, rival, rPrefix + ".line_1",
                        $"這裡是 {num} 號聚落前哨。先在營火整裝回復，準備好就來接受我的實力檢驗！"),
                },
                choices: StandardBattleChoices);
        }

        /// <summary>Evaluates whether the formal Cradle Moon friend rematch (Step 4.5) is ready after Migratory Return.</summary>
        /// <remarks>
        /// REQ: docs/design/lobby-meta.md#地球大廳.
        /// Pre: progress != null.
        /// Post: CradleFriendDuel plan iff MigratoryReturnDone &amp;&amp; !CradleFriendDuelDone; else None.
        /// Side effects: allocates plan when active.
        /// </remarks>
        public static StoryEncounterPlan EvaluateCradleFriendDuel(
            StoryProgressSnapshot progress,
            string friendName)
        {
            Contract.Requires(progress != null, "progress must be non-null");
            if (!progress.MigratoryReturnDone || progress.CradleFriendDuelDone)
            {
                return StoryEncounterPlan.None;
            }

            string friend = string.IsNullOrWhiteSpace(friendName) ? "好友" : friendName;
            return new StoryEncounterPlan(
                StoryEncounterKind.CradleFriendDuel,
                "cradle_friend_duel",
                -1,
                isOutpostOutsideGate: false,
                healsTeamBeforeBattle: true,
                primaryMythic: null,
                bossTeam: null,
                previewKey: "story.cradle_duel.preview",
                previewPlaceholder: $"[預告] 搖籃星故鄉：{friend}正等待與你進行正式對戰",
                dialogue: new[]
                {
                    new StoryDialogueLine(StorySpeakerRole.Friend, friend, "story.cradle_duel.line_1",
                        "你習得「候鳥歸途」回來了！來一場不留遺憾的正式對戰吧！"),
                },
                choices: StandardBattleChoices);
        }

        /// <summary>Evaluates whether the first-loop Rival finale (completing NG+ unlock) is ready after all 10 trials.</summary>
        /// <remarks>
        /// REQ: docs/design/lobby-meta.md#地球大廳.
        /// Pre: progress != null.
        /// Post: RivalFinale plan iff CompletedTrialsCount &gt;= 10 &amp;&amp; !RivalQuestDone; else None.
        /// Side effects: allocates plan when active.
        /// </remarks>
        public static StoryEncounterPlan EvaluateRivalFinale(
            StoryProgressSnapshot progress,
            string rivalName)
        {
            Contract.Requires(progress != null, "progress must be non-null");
            if (progress.CompletedTrialsCount < TotalTerrainTrials || progress.RivalQuestDone)
            {
                return StoryEncounterPlan.None;
            }

            string rival = string.IsNullOrWhiteSpace(rivalName) ? "宿敵" : rivalName;
            return new StoryEncounterPlan(
                StoryEncounterKind.RivalFinale,
                "rival_finale",
                8,
                isOutpostOutsideGate: false,
                healsTeamBeforeBattle: true,
                primaryMythic: null,
                bossTeam: null,
                previewKey: "story.rival_finale.preview",
                previewPlaceholder: $"[預告] 兩極光／影關主已破：{rival}在極地部落等候最終決戰",
                dialogue: new[]
                {
                    new StoryDialogueLine(StorySpeakerRole.Rival, rival, "story.rival_finale.line_1",
                        "十座地形試煉都通過了嗎……這就是我們一周目的最終決戰！"),
                },
                choices: StandardBattleChoices);
        }

        /// <summary>Builds the ordered list of main-story and mythic tracks for Quest Guide UI.</summary>
        /// <remarks>
        /// REQ: docs/design/lobby-meta.md#地球大廳, docs/design/lobby-meta.md#神獸劇情.
        /// Pre: progress != null.
        /// Post: non-empty ordered list reflecting current unlock and completion flags.
        /// Side effects: allocates returned list.
        /// </remarks>
        public static List<StoryTrackStatus> BuildStoryTracks(StoryProgressSnapshot progress)
        {
            Contract.Requires(progress != null, "progress must be non-null");

            bool lowerFiveDone = progress.CompletedTrialsCount >= 5;
            bool upperThreeDone = progress.CompletedTrialsCount >= 8;
            bool allTenDone = progress.CompletedTrialsCount >= TotalTerrainTrials;
            bool allSixMythics = MythicStoryRules.HasAllSixBaseMythics(progress);
            bool artOfWarCaptured = progress.HasCapturedMythic(MythicBeastId.ArtOfWar);
            bool firstPolarDone = progress.FirstLoopPolarMythic.HasValue;
            bool bothPolesDone = progress.HasCapturedMythic(MythicBeastId.Thunder) &&
                                 progress.HasCapturedMythic(MythicBeastId.Shadow);

            return new List<StoryTrackStatus>
            {
                new StoryTrackStatus(
                    "story_food_line",
                    "story.track.food.title",
                    "主線 1：1 號小鎮 → 2 號部落「食物製作路線」",
                    "story.track.food.summary",
                    "沿河口與峽灣完成釣魚 → 冷凍 → 清蒸鱸魚，解鎖矮行星。",
                    progress.TutorialDone,
                    progress.FoodQuestDone),
                new StoryTrackStatus(
                    "story_trials_lower",
                    "story.track.trials_lower.title",
                    "主線 2：3 號城市「金木水火土五關主」",
                    "story.track.trials_lower.summary",
                    $"入 3 號城市前迎戰宿敵，挑戰五座基礎進階地形試煉（總試煉進度 {Math.Min(progress.CompletedTrialsCount, 5)}/5）。",
                    progress.FoodQuestDone,
                    lowerFiveDone),
                new StoryTrackStatus(
                    "story_migratory_return",
                    "story.track.migratory.title",
                    "主線 3：4 號小鎮「候鳥歸途」→ 返鄉搖籃星對戰",
                    "story.track.migratory.summary",
                    "「候鳥歸途」升級為野外隨時回城＋跨天體往返搖籃星，解鎖行星並返鄉與好友正式切磋解鎖好友圖鑑。",
                    progress.FoodQuestDone,
                    progress.MigratoryReturnDone && progress.CradleFriendDuelDone),
                new StoryTrackStatus(
                    "story_weapon_line",
                    "story.track.weapon.title",
                    "主線 4A：5 號城邦「武器製作路線」",
                    "story.track.weapon.summary",
                    "入 5 號城邦前迎戰宿敵，完成採礦 → 電弧熔煉 → 鍛造無屬性武器。",
                    progress.MigratoryReturnDone,
                    progress.WeaponQuestDone),
                new StoryTrackStatus(
                    "story_armor_line",
                    "story.track.armor.title",
                    "主線 4B：6 號小鎮「防具製作路線」",
                    "story.track.armor.summary",
                    "入 6 號小鎮前切磋好友，完成採集麻棉 → 紡織 → 裁縫無屬性防具。",
                    progress.MigratoryReturnDone,
                    progress.ArmorQuestDone),
                new StoryTrackStatus(
                    "story_trials_upper",
                    "story.track.trials_upper.title",
                    "主線 4C：7 號城市「風冰雷三關主」",
                    "story.track.trials_upper.summary",
                    $"入 7 號城市前迎戰宿敵，挑戰太空電梯、冰冠城堡與摩天高塔（總試煉進度 {progress.CompletedTrialsCount}/10）。",
                    progress.MigratoryReturnDone,
                    upperThreeDone),
                new StoryTrackStatus(
                    "story_polar_mythics",
                    "story.track.polar_mythics.title",
                    "主線 5A：8 號北極永晝（光／雷）＆ 9 號南極永夜（影／陰）",
                    "story.track.polar_mythics.summary",
                    "兩極關主前觸發好友／宿敵與雷／陰神獸劇情：一周目先抵極點抓一隻，另一極點二周目解鎖。",
                    progress.MigratoryReturnDone,
                    bothPolesDone || (!progress.NgPlusUnlocked && firstPolarDone)),
                new StoryTrackStatus(
                    "story_rival_finale",
                    "story.track.finale.title",
                    "主線 5B：宿敵終戰（解鎖二周目與超巨星）",
                    "story.track.finale.summary",
                    "完成光／影雙極共 10 座試煉後迎戰宿敵終戰，解鎖超巨星、宿敵圖鑑與二周目。",
                    allTenDone,
                    progress.RivalQuestDone),
                new StoryTrackStatus(
                    "story_roaming_mythics",
                    "story.track.roaming.title",
                    "神獸漫遊：風火／山林追尋（金銀制）",
                    "story.track.roaming.summary",
                    $"戰勝雷（＋風火）或陰（＋山林）後，同隊神獸於母星／搖籃星跨區移動（活躍中 {progress.RoamingMythics.Count} 隻）。",
                    firstPolarDone,
                    allSixMythics),
                new StoryTrackStatus(
                    "story_art_of_war",
                    "story.track.art_of_war.title",
                    "終極神獸：第 7 隻神獸「孫子兵法」",
                    "story.track.art_of_war.summary",
                    "集齊風、林、火、山、雷、陰六神獸後現身可供捕捉（細節與台詞待補）。",
                    allSixMythics,
                    artOfWarCaptured),
            };
        }
    }
}
