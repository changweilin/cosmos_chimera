// ============================================================================
// SM-07 Patch — Pure C# Black Hole 9-Battle Main Story & 3-Phase Finale Rules
// Target: Assets/_Project/Features/Lobby/Api/BlackHoleMainStoryArcRules.cs
// Zero UnityEngine dependencies; preserves RivalQuestDone & NgPlusUnlocked compatibility.
// ============================================================================
using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Lobby
{
    /// <summary>
    /// Pure rules governing the 9 core Black Hole main-story battles:
    /// - Early Chairman Probe 1 (moved between #2 and #3) as anonymous grey-robed starmap informant
    ///   using philosophical rhetoric to mask lies and recruit the player into Black Hole Party.
    /// - Chairman Probe 2 at #8 North Pole Light Temple lock (still disguised).
    /// - 3-Phase 2vs2 Singularity Palace finale (Phase 1 -> Phase 2 -> Phase 3 unmasked Chairman + Rival),
    ///   where completing Phase 3 satisfies <c>RivalQuestDone</c> and unlocks NG+ &amp; Supergiant.
    /// </summary>
    /// <remarks>Pre: valid StoryProgressSnapshot. Post: deterministic plans. Side effects: none.</remarks>
    public static class BlackHoleMainStoryArcRules
    {
        public const string EventLeader1Baiye = "bh_battle_1_baiye_cang";
        public const string EventChairmanProbe1 = "bh_battle_2_chairman_probe_1";
        public const string EventLeader2Barba = "bh_battle_3_barba_ngu";
        public const string EventLeader3Evelyn = "bh_battle_4_evelyn_kovacs";
        public const string EventLeader4Sara = "bh_battle_5_sara_moretti";
        public const string EventChairmanProbe2 = "bh_battle_6_chairman_probe_2";
        public const string EventPalacePhase1 = "bh_battle_7_palace_phase_1";
        public const string EventPalacePhase2 = "bh_battle_8_palace_phase_2";
        public const string EventPalacePhase3Finale = "bh_battle_9_palace_phase_3_finale";

        /// <summary>
        /// Evaluates the next eligible Black Hole main-story battle at <paramref name="settlementIndex"/> (0..8),
        /// or returns null when no Black Hole battle is pending at this anchor.
        /// </summary>
        /// <remarks>
        /// Pre: progress != null; 0 &lt;= settlementIndex &lt;= 8.
        /// Post: returns immutable BlackHoleEncounterPlan or null.
        /// Side effects: allocates plan when triggered.
        /// </remarks>
        public static BlackHoleEncounterPlan EvaluateCoreBattleAtSettlement(
            StoryProgressSnapshot progress,
            int settlementIndex,
            string friendDisplayName,
            string rivalDisplayName)
        {
            Contract.Requires(progress != null, "progress must be non-null");
            Contract.Requires(settlementIndex >= 0 && settlementIndex <= 8, "settlementIndex must be in 0..8");

            string friend = string.IsNullOrEmpty(friendDisplayName) ? "摯友" : friendDisplayName;
            string rival = string.IsNullOrEmpty(rivalDisplayName) ? "宿敵" : rivalDisplayName;

            // Battle 1: Baiye Cang at #2 (or #1-#2 rift cellar) after tutorial
            if (settlementIndex == 1 && progress.TutorialDone && !progress.HasEvent(EventLeader1Baiye))
            {
                return new BlackHoleEncounterPlan(
                    BlackHoleCoreBattleId.LeaderDuel1_BaiyeCang,
                    EventLeader1Baiye,
                    anchorSettlementIndex: 1,
                    isTwoVsTwoWithFriend: false,
                    isChairmanDisguisedAsInformant: false,
                    locationKey: "story.bh.loc.relay_cellar",
                    locationFallback: "靜默轉播窖前哨分窖（#1～#2 裂谷暗渠）",
                    dialogue: new[]
                    {
                        new StoryDialogueLine(StorySpeakerRole.Narrator, "白夜·蒼", "story.bh.b1.line_1",
                            "未經登錄的舊星圖與走私日誌，都在我的頻段裡響得太吵了。把東西留下，回到安靜的重力裡去。"),
                        new StoryDialogueLine(StorySpeakerRole.Friend, friend, "story.bh.b1.line_2",
                            "別讓他把邊防艦隊出幕掠奪的通聯殘片銷毀！我會守住退路，你正面突破！"),
                    },
                    choices: MainStoryRules.StandardBattleChoices);
            }

            // Battle 2 (Moved earlier): Chairman Probe 1 as Disguised Grey-Robed Informant (#2 -> #3 mountain pass)
            if (settlementIndex == 2 && progress.FoodQuestDone && !progress.HasEvent(EventChairmanProbe1))
            {
                return new BlackHoleEncounterPlan(
                    BlackHoleCoreBattleId.ChairmanProbe1_DisguisedInformant,
                    EventChairmanProbe1,
                    anchorSettlementIndex: 2,
                    isTwoVsTwoWithFriend: false,
                    isChairmanDisguisedAsInformant: true,
                    locationKey: "story.bh.loc.pass_observatory",
                    locationFallback: "#2 寒峽長屋 部落 → #3 安地斯高地古都 城市・山道觀星台",
                    dialogue: new[]
                    {
                        new StoryDialogueLine(StorySpeakerRole.Narrator, "灰袍星曆線人", "story.bh.b2.line_1",
                            "年輕的旅人，你從天幕裂縫帶回的異星微風確實迷人。但你可曾想過，為何百年前人們寧可鎖上航道，也要換一座不會下沉的島？"),
                        new StoryDialogueLine(StorySpeakerRole.Narrator, "灰袍星曆線人", "story.bh.b2.line_2",
                            "真正的自由，是免於失序與失去的恐懼。若你願意走進黑洞黨，你不必當被管束的棋子——你可以成為替這座星球擋風的守門人。讓我看看你的覺悟吧。"),
                    },
                    choices: MainStoryRules.StandardBattleChoices);
            }

            // Battle 3: Barba Ngu at #3 outskirts Thousand-Ton Press Yard
            if (settlementIndex == 2 && progress.HasEvent(EventChairmanProbe1) && !progress.HasEvent(EventLeader2Barba))
            {
                return new BlackHoleEncounterPlan(
                    BlackHoleCoreBattleId.LeaderDuel2_BarbaNgu,
                    EventLeader2Barba,
                    anchorSettlementIndex: 2,
                    isTwoVsTwoWithFriend: false,
                    isChairmanDisguisedAsInformant: false,
                    locationKey: "story.bh.loc.press_yard",
                    locationFallback: "#3 安地斯高地古都 城市外圍・千鈞壓印場",
                    dialogue: new[]
                    {
                        new StoryDialogueLine(StorySpeakerRole.Narrator, "巴爾巴·恩古", "story.bh.b3.line_1",
                            "想飛離母星的孩子，都只是心太輕了。讓我用千鈞重力方印，替你量回標準的重量！"),
                    },
                    choices: MainStoryRules.StandardBattleChoices);
            }

            // Battle 4: Evelyn Kovacs at #3 Ink-Tide Archive Vault (after 5 trials or Migratory Return prep)
            if (settlementIndex == 2 && progress.CompletedTrialsCount >= 5 && !progress.HasEvent(EventLeader3Evelyn))
            {
                return new BlackHoleEncounterPlan(
                    BlackHoleCoreBattleId.LeaderDuel3_EvelynKovacs,
                    EventLeader3Evelyn,
                    anchorSettlementIndex: 2,
                    isTwoVsTwoWithFriend: false,
                    isChairmanDisguisedAsInformant: false,
                    locationKey: "story.bh.loc.ink_vault",
                    locationFallback: "#3 安地斯高地古都 城市地底・墨潮封存庫",
                    dialogue: new[]
                    {
                        new StoryDialogueLine(StorySpeakerRole.Narrator, "伊芙琳·科瓦奇", "story.bh.b4.line_1",
                            "只要刪去『遠航』與『星帆』這些多餘的詞彙，下一代就不會為不存在的天空感到焦慮。你的舊星圖，就由水銀墨潮收回吧。"),
                    },
                    choices: MainStoryRules.StandardBattleChoices);
            }

            // Battle 5: Sara Moretti at #7 Crimson Horn Bastion
            if (settlementIndex == 6 && progress.MigratoryReturnDone && !progress.HasEvent(EventLeader4Sara))
            {
                return new BlackHoleEncounterPlan(
                    BlackHoleCoreBattleId.LeaderDuel4_SaraMoretti,
                    EventLeader4Sara,
                    anchorSettlementIndex: 6,
                    isTwoVsTwoWithFriend: false,
                    isChairmanDisguisedAsInformant: false,
                    locationKey: "story.bh.loc.crimson_bastion",
                    locationFallback: "#7 沉星雜港 城市外圍・赤焰號角堡",
                    dialogue: new[]
                    {
                        new StoryDialogueLine(StorySpeakerRole.Narrator, "薩拉·莫雷蒂", "story.bh.b5.line_1",
                            "沒有敵人，人心就會渙散！先鋒隊帶回的戰利品是為了讓母星更強——你竟然想拆掉我的警報號角塔？就拿你當叛亂樣板！"),
                    },
                    choices: MainStoryRules.StandardBattleChoices);
            }

            // Battle 6: Chairman Probe 2 (Still disguised as Grey-Robed Informant)
            // v2.2 dynamic pole-lock rule: fires at whichever pole (#8 or #9) the player reaches for the 10th (final) trial
            // (canonical default route: #9 first -> #8 last, triggering at #8 North Pole Light Temple outer lock).
            bool isAtPoleLock = settlementIndex == 7 || settlementIndex == 8;
            bool isReadyForFinalPoleLock = progress.CompletedTrialsCount >= (MainStoryRules.TotalTerrainTrials - 1);
            if (isAtPoleLock && isReadyForFinalPoleLock && progress.HasEvent(EventLeader4Sara) && !progress.HasEvent(EventChairmanProbe2))
            {
                bool isNorthPole = settlementIndex == 7;
                string locKey = isNorthPole ? "story.bh.loc.north_pole_lock" : "story.bh.loc.south_pole_lock";
                string locFallback = isNorthPole
                    ? "#8 永晝日晷 部落・北極永晝光 神廟外緣天幕主鎖"
                    : "#9 永夜巨石 部落・南極永夜影 迷宮外緣天幕主鎖";
                string line1Key = isNorthPole ? "story.bh.b6.line_1" : "story.bh.b6.south_line_1";
                string line1Fallback = isNorthPole
                    ? "你一路走到了極晝邊緣，卻依然不肯放下那張殘破的星圖。如果天幕此刻崩塌，數十萬習慣平穩重力的市民將迎來無盡失重——這就是你所謂的自由嗎？"
                    : "你一路走到了極夜深處，卻依然不肯放下那張殘破的星圖。如果天幕此刻崩塌，數十萬習慣平穩重力的市民將迎來無盡失重——這就是你所謂的自由嗎？";

                return new BlackHoleEncounterPlan(
                    BlackHoleCoreBattleId.ChairmanProbe2_DisguisedInformant,
                    EventChairmanProbe2,
                    anchorSettlementIndex: settlementIndex,
                    isTwoVsTwoWithFriend: false,
                    isChairmanDisguisedAsInformant: true,
                    locationKey: locKey,
                    locationFallback: locFallback,
                    dialogue: new[]
                    {
                        new StoryDialogueLine(StorySpeakerRole.Narrator, "灰袍星曆線人", line1Key, line1Fallback),
                        new StoryDialogueLine(StorySpeakerRole.Narrator, "灰袍星曆線人", "story.bh.b6.line_2",
                            "這是我最後一次以同路人的身分勸你：加入黑洞黨，讓我們一起把雜訊關在門外。否則，我只能將全域奇點收束回南極。"),
                    },
                    choices: MainStoryRules.StandardBattleChoices);
            }

            // Battles 7-9: Singularity Palace 3-Phase 2vs2 Finale at #9 South Pole (after all 10 trials)
            if (settlementIndex == 8 && progress.CompletedTrialsCount >= MainStoryRules.TotalTerrainTrials && !progress.RivalQuestDone)
            {
                return EvaluateSingularityPalacePhase(progress, friend, rival);
            }

            return null;
        }

        /// <summary>Evaluates which of the 3 Singularity Palace 2vs2 finale phases is currently active.</summary>
        /// <remarks>
        /// Pre: progress != null; all 10 trials completed; RivalQuestDone == false.
        /// Post: returns Phase 1, Phase 2, or Phase 3 plan deterministically. Side effects: allocates plan.
        /// </remarks>
        public static BlackHoleEncounterPlan EvaluateSingularityPalacePhase(
            StoryProgressSnapshot progress,
            string friendDisplayName,
            string rivalDisplayName)
        {
            Contract.Requires(progress != null, "progress must be non-null");
            string friend = string.IsNullOrEmpty(friendDisplayName) ? "摯友" : friendDisplayName;
            string rival = string.IsNullOrEmpty(rivalDisplayName) ? "宿敵" : rivalDisplayName;

            if (!progress.HasEvent(EventPalacePhase1))
            {
                return new BlackHoleEncounterPlan(
                    BlackHoleCoreBattleId.SingularityPalace_Phase1_OuterCurtain,
                    EventPalacePhase1,
                    anchorSettlementIndex: 8,
                    isTwoVsTwoWithFriend: true,
                    isChairmanDisguisedAsInformant: false,
                    locationKey: "story.bh.loc.palace_p1",
                    locationFallback: "奇點穹宮・階段一：外環暗幕防線（2 vs 2）",
                    dialogue: new[]
                    {
                        new StoryDialogueLine(StorySpeakerRole.Narrator, "薩拉·莫雷蒂", "story.bh.b7.line_1",
                            "別以為從地底秘道溜進來就贏了！白夜，鎖死他們的訊號，我用重火壓碎他們的陣線！"),
                        new StoryDialogueLine(StorySpeakerRole.Friend, friend, "story.bh.b7.line_2",
                            "我們一路走到這裡了——像搖籃星那次一樣，2 vs 2 並肩突破外環防線！"),
                    },
                    choices: MainStoryRules.StandardBattleChoices);
            }

            if (!progress.HasEvent(EventPalacePhase2))
            {
                return new BlackHoleEncounterPlan(
                    BlackHoleCoreBattleId.SingularityPalace_Phase2_InnerVault,
                    EventPalacePhase2,
                    anchorSettlementIndex: 8,
                    isTwoVsTwoWithFriend: true,
                    isChairmanDisguisedAsInformant: false,
                    locationKey: "story.bh.loc.palace_p2",
                    locationFallback: "奇點穹宮・階段二：內環重衡星庫（2 vs 2）",
                    dialogue: new[]
                    {
                        new StoryDialogueLine(StorySpeakerRole.Narrator, "巴爾巴·恩古", "story.bh.b8.line_1",
                            "重力鎖地，墨潮抹史！伊芙琳，讓這兩個輕狂的孩子見識什麼叫無法撼動的零度秩序！"),
                        new StoryDialogueLine(StorySpeakerRole.Friend, friend, "story.bh.b8.line_2",
                            "走廊裡封存著所有被刪去的星名——打贏這場，就能讓星帆同盟的記憶重見天日！"),
                    },
                    choices: MainStoryRules.StandardBattleChoices);
            }

            return new BlackHoleEncounterPlan(
                BlackHoleCoreBattleId.SingularityPalace_Phase3_ChessboardFinale,
                EventPalacePhase3Finale,
                anchorSettlementIndex: 8,
                isTwoVsTwoWithFriend: true,
                isChairmanDisguisedAsInformant: false,
                locationKey: "story.bh.loc.palace_p3",
                locationFallback: "奇點穹宮・最終層：奇點棋座（2 vs 2 終局決戰）",
                dialogue: new[]
                {
                    new StoryDialogueLine(StorySpeakerRole.Narrator, "赫利俄斯·諾克斯", "story.bh.b9.line_1",
                        "（摘下灰袍兜帽，懸浮黑手套托起黑王棋）又見面了，旅人。看來你終於走到棋盤中央——正如我一路對你說的，唯有停在和局的世界，才不會有人失去。"),
                    new StoryDialogueLine(StorySpeakerRole.Rival, rival, "story.bh.b9.line_2",
                        "就算要背負攔路的罵名，我也要守住母星與搖籃星的安穩！議長與我，就在這裡替你的遠航畫下句點！"),
                    new StoryDialogueLine(StorySpeakerRole.Friend, friend, "story.bh.b9.line_3",
                        $"{rival}，看看中樞裡藏著的掠奪紀錄吧！不管要打幾次，我們都要把真實的天空帶回來！"),
                },
                choices: MainStoryRules.StandardBattleChoices);
        }

        /// <summary>Returns true when Phase 3 Finale is completed, satisfying RivalQuestDone and NG+ unlock.</summary>
        /// <remarks>Pre: progress != null. Post: boolean compatibility check. Side effects: none.</remarks>
        public static bool IsSingularityFinaleCleared(StoryProgressSnapshot progress)
        {
            Contract.Requires(progress != null, "progress must be non-null");
            return progress.RivalQuestDone || progress.HasEvent(EventPalacePhase3Finale);
        }
    }
}
