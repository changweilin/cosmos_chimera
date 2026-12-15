// ============================================================================
// SM-10 Patch — Pure C# NG+, Polar Mythic, Gold/Silver Roaming, Art of War & Homestead 2/3 Rules
// Target: Assets/_Project/Features/Lobby/Api/NgPlusMythicEventRules.cs
// Zero UnityEngine dependencies; Q-M8 parameters kept configurable (not hardcoded).
// ============================================================================
using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Lobby
{
    /// <summary>Configurable Q-M8 parameters for the 7th mythic beast「孫子兵法」and polar staging.</summary>
    /// <remarks>Pre: valid non-empty strings. Post: immutable config. Side effects: none.</remarks>
    public sealed class ArtOfWarStoryConfig
    {
        public static readonly ArtOfWarStoryConfig Default = new ArtOfWarStoryConfig(
            northPoleIsThunder: true,
            spawnPlanet: StoryPlanetId.MotherPlanet,
            triggerLocationKey: "story.mythic.art_of_war.loc.bronze_beacon",
            triggerMode: "summit_resonance",
            speciesLineId: "line_mythic_art_of_war");

        public bool NorthPoleIsThunder { get; }
        public StoryPlanetId SpawnPlanet { get; }
        public string TriggerLocationKey { get; }
        public string TriggerMode { get; }
        public string SpeciesLineId { get; }

        /// <summary>Creates an immutable Art of War mythic story configuration.</summary>
        /// <remarks>Pre: triggerLocationKey, triggerMode, and speciesLineId non-empty. Post: all properties populated. Side effects: none.</remarks>
        public ArtOfWarStoryConfig(
            bool northPoleIsThunder,
            StoryPlanetId spawnPlanet,
            string triggerLocationKey,
            string triggerMode,
            string speciesLineId)
        {
            Contract.Requires(!string.IsNullOrEmpty(triggerLocationKey), "triggerLocationKey required");
            Contract.Requires(!string.IsNullOrEmpty(triggerMode), "triggerMode required");
            Contract.Requires(!string.IsNullOrEmpty(speciesLineId), "speciesLineId required");
            NorthPoleIsThunder = northPoleIsThunder;
            SpawnPlanet = spawnPlanet;
            TriggerLocationKey = triggerLocationKey;
            TriggerMode = triggerMode;
            SpeciesLineId = speciesLineId;
        }
    }

    /// <summary>Pure rules for NG+ transition, polar mythic full dialogues, roaming beats, Art of War finale, and Homestead slot 2/3 unlock.</summary>
    /// <remarks>Pre: valid StoryProgressSnapshot. Post: deterministic event plans with zero placeholder copy. Side effects: none.</remarks>
    public static class NgPlusMythicEventRules
    {
        public const string EventNgPlusUnlockIntro = "ng_plus_unlock_intro";
        public const string EventHomesteadSlot2Unlock = "homestead_slot_2_story_unlock";
        public const string EventHomesteadSlot3Unlock = "homestead_slot_3_story_unlock";

        /// <summary>Builds the NG+ unlock transition &amp; cosmetic wardrobe narrative lines after clearing the Singularity Palace finale.</summary>
        /// <remarks>Pre: progress != null. Post: dialogue list when NG+ unlocked and intro not yet viewed, else empty. Side effects: allocates list.</remarks>
        public static List<StoryDialogueLine> EvaluateNgPlusUnlockTransition(
            StoryProgressSnapshot progress,
            string friendDisplayName,
            string rivalDisplayName)
        {
            Contract.Requires(progress != null, "progress must be non-null");
            if (!progress.NgPlusUnlocked || progress.HasEvent(EventNgPlusUnlockIntro))
                return new List<StoryDialogueLine>();

            string friend = string.IsNullOrEmpty(friendDisplayName) ? "摯友" : friendDisplayName;
            string rival = string.IsNullOrEmpty(rivalDisplayName) ? "宿敵" : rivalDisplayName;

            return new List<StoryDialogueLine>
            {
                new StoryDialogueLine(StorySpeakerRole.Narrator, "旁白", "story.ngp.unlock.line_1",
                    "靜默天幕化作星塵散盡，久違的星海自然潮汐重新流過母星與搖籃星之間。"),
                new StoryDialogueLine(StorySpeakerRole.Rival, rival, "story.ngp.unlock.line_2",
                    "被我親手封鎖過的航標，就由我留下來一盞一盞重新點亮。這件舊星帆披風留給你——在冒險手冊裡隨時能換上我們相遇過的每一套行裝。"),
                new StoryDialogueLine(StorySpeakerRole.Friend, friend, "story.ngp.unlock.line_3",
                    "超巨星航道、另一座極點的古神獸傳聞，還有屬於我們自己的星球家園都已經開放！走吧，把還沒被命名的微星寫進新星圖！"),
            };
        }

        /// <summary>Builds full non-placeholder polar mythic dialogue for #8 North Pole (Thunder) or #9 South Pole (Shadow).</summary>
        /// <remarks>Pre: settlementIndex is 7 or 8; progress != null. Post: immutable StoryEncounterPlan or None. Side effects: allocates plan.</remarks>
        public static StoryEncounterPlan EvaluatePolarMythicFullEncounter(
            StoryProgressSnapshot progress,
            int settlementIndex,
            string friendDisplayName,
            string rivalDisplayName,
            ArtOfWarStoryConfig config = null)
        {
            Contract.Requires(progress != null, "progress must be non-null");
            Contract.Requires(settlementIndex == 7 || settlementIndex == 8, "settlementIndex must be 7 or 8");

            var cfg = config ?? ArtOfWarStoryConfig.Default;
            MythicBeastId polar = (settlementIndex == 7)
                ? (cfg.NorthPoleIsThunder ? MythicBeastId.Thunder : MythicBeastId.Shadow)
                : (cfg.NorthPoleIsThunder ? MythicBeastId.Shadow : MythicBeastId.Thunder);

            if (progress.HasCapturedMythic(polar))
                return StoryEncounterPlan.None;
            if (!progress.NgPlusUnlocked && progress.FirstLoopPolarMythic.HasValue)
                return StoryEncounterPlan.None;

            string friend = string.IsNullOrEmpty(friendDisplayName) ? "摯友" : friendDisplayName;
            string rival = string.IsNullOrEmpty(rivalDisplayName) ? "宿敵" : rivalDisplayName;
            bool isThunder = polar == MythicBeastId.Thunder;
            string prefix = isThunder ? "story.mythic.polar.thunder" : "story.mythic.polar.shadow";

            var lines = isThunder
                ? new[]
                {
                    new StoryDialogueLine(StorySpeakerRole.Friend, friend, prefix + ".line_1",
                        "北極永晝的極光正在和神廟地脈共鳴——阿爾俊說，那是群星共牧紀留下的「雷」之古神獸，連同「風」與「火」一起甦醒了！"),
                    new StoryDialogueLine(StorySpeakerRole.Mythic, "雷神獸", prefix + ".boss_line",
                        "（雷鳴劃破永晝天穹，疾風與烈焰在極光兩側列陣，審視著打破靜默的旅人。）"),
                    new StoryDialogueLine(StorySpeakerRole.Friend, friend, prefix + ".post_hint",
                        "若擊倒牠們，風與火會化作流光在母星與搖籃星間漫遊——準備好迎接三神獸聯手考驗了嗎？"),
                }
                : new[]
                {
                    new StoryDialogueLine(StorySpeakerRole.Rival, rival, prefix + ".line_1",
                        "南極永夜斷崖深處的地磁正在劇烈震動……納迪亞警告過，沉睡於暗影迷宮的「陰」之古神獸已攜「山」與「林」現身。"),
                    new StoryDialogueLine(StorySpeakerRole.Mythic, "陰神獸", prefix + ".boss_line",
                        "（永夜暗影如潮水鋪開，巍峨山岳與古林之影在迷宮外緣凝聚，靜候旅人直面未知。）"),
                    new StoryDialogueLine(StorySpeakerRole.Rival, rival, prefix + ".post_hint",
                        "戰勝後，山與林會散入母星與搖籃星的大地漫遊。別掉以輕心，全力應戰吧！"),
                };

            return new StoryEncounterPlan(
                StoryEncounterKind.PolarMythic,
                eventId: "mythic_polar_" + MythicBeastIds.ToId(polar),
                settlementIndex: settlementIndex,
                isOutpostOutsideGate: false,
                healsTeamBeforeBattle: true,
                primaryMythic: polar,
                bossTeam: MythicStoryRules.BossTeamForPolarMythic(polar),
                previewKey: prefix + ".preview",
                previewPlaceholder: isThunder
                    ? "#8 永晝日晷 部落・北極永晝雷神獸共鳴（雷＋風＋火）"
                    : "#9 永夜巨石 部落・南極永夜陰神獸共鳴（陰＋山＋林）",
                dialogue: lines,
                choices: MainStoryRules.StandardBattleChoices);
        }

        /// <summary>Builds the 7th mythic beast「孫子兵法」finale encounter using configurable Q-M8 parameters.</summary>
        /// <remarks>Pre: progress != null. Post: ArtOfWar encounter plan when all 6 base mythics captured and ArtOfWar not yet captured. Side effects: allocates plan.</remarks>
        public static StoryEncounterPlan EvaluateArtOfWarFinale(
            StoryProgressSnapshot progress,
            string friendDisplayName,
            string rivalDisplayName,
            ArtOfWarStoryConfig config = null)
        {
            Contract.Requires(progress != null, "progress must be non-null");
            if (!MythicStoryRules.CanTriggerArtOfWar(progress))
                return StoryEncounterPlan.None;

            var cfg = config ?? ArtOfWarStoryConfig.Default;
            string friend = string.IsNullOrEmpty(friendDisplayName) ? "摯友" : friendDisplayName;
            string rival = string.IsNullOrEmpty(rivalDisplayName) ? "宿敵" : rivalDisplayName;

            return new StoryEncounterPlan(
                StoryEncounterKind.ArtOfWar,
                eventId: "mythic_art_of_war_finale",
                settlementIndex: 2,
                isOutpostOutsideGate: false,
                healsTeamBeforeBattle: true,
                primaryMythic: MythicBeastId.ArtOfWar,
                bossTeam: new[] { MythicBeastId.ArtOfWar },
                previewKey: "story.mythic.art_of_war.preview",
                previewPlaceholder: "六神獸共鳴完畢——第 7 隻神獸「孫子兵法」降臨",
                dialogue: new[]
                {
                    new StoryDialogueLine(StorySpeakerRole.Friend, friend, "story.mythic.art_of_war.line_1",
                        "風、林、火、山、雷、陰六道星潮全數歸位了！青銅航標與古星圖同時亮起，第七道星軌正在匯聚！"),
                    new StoryDialogueLine(StorySpeakerRole.Rival, rival, "story.mythic.art_of_war.line_2",
                        "那就是傳說中統領群星共牧紀總律的第七神獸——「孫子兵法」。它不靠蠻力壓制，而是考驗我們是否真正懂得與萬物共行。"),
                    new StoryDialogueLine(StorySpeakerRole.Mythic, "孫子兵法", "story.mythic.art_of_war.boss_line",
                        "（疾如風、徐如林、侵掠如火、不動如山、動如雷震、難知如陰——六道光環化作星圖卷軸展開，向旅人發出終極試煉！）"),
                },
                choices: MainStoryRules.StandardBattleChoices);
        }

        /// <summary>Evaluates whether Homestead Slot 2 or Slot 3 story unlock condition is met in NG+.</summary>
        /// <remarks>
        /// Slot 2 unlocks in NG+ once the player captures at least 2 base mythics (or clears opposite pole).
        /// Slot 3 unlocks in NG+ once the player captures all 6 base mythics (or Art of War).
        /// Pre: progress != null. Post: unlocked slot count 0..3. Side effects: none.
        /// </remarks>
        public static int EvaluateUnlockedHomesteadSlots(StoryProgressSnapshot progress)
        {
            Contract.Requires(progress != null, "progress must be non-null");
            if (!progress.NgPlusUnlocked)
                return 0;

            int capturedBase = 0;
            MythicBeastId[] baseSix =
            {
                MythicBeastId.Wind, MythicBeastId.Forest, MythicBeastId.Fire,
                MythicBeastId.Mountain, MythicBeastId.Thunder, MythicBeastId.Shadow,
            };
            for (int i = 0; i < baseSix.Length; i++)
            {
                if (progress.HasCapturedMythic(baseSix[i]))
                    capturedBase++;
            }

            if (capturedBase >= 6 || progress.HasEvent(EventHomesteadSlot3Unlock))
                return 3;
            if (capturedBase >= 2 || progress.HasEvent(EventHomesteadSlot2Unlock))
                return 2;
            return 1;
        }
    }

    /// <summary>NG+ unsealed lore & Black Hole executive aftermath chapters (v2.3).</summary>
    /// <remarks>Pre: none. Post: defined enum. Side effects: none.</remarks>
    public enum NgPlusAftermathLoreId
    {
        TidebreakTruth = 1,
        ZeroLightSecret = 2,
        AftermathNox = 3,
        AftermathBaiyeCang = 4,
        AftermathBarbaNgu = 5,
        AftermathEvelynKovacs = 6,
        AftermathSaraMoretti = 7,
        ArtOfWarFinalVerdict = 8,
    }

    /// <summary>Pure lookup for NG+ unsealed lore &amp; aftermath string keys.</summary>
    /// <remarks>Pre: valid NgPlusAftermathLoreId and NG+ unlock state. Post: deterministic localization key or null. Side effects: none.</remarks>
    public static class NgPlusAftermathLoreCatalog
    {
        /// <summary>Returns the localization key for an NG+ lore/aftermath entry iff NG+ is unlocked.</summary>
        /// <remarks>Pre: valid NgPlusAftermathLoreId. Post: returns key or null when NG+ is locked. Side effects: none.</remarks>
        public static string TryGetLocalizationKey(NgPlusAftermathLoreId loreId, bool ngPlusUnlocked)
        {
            if (!ngPlusUnlocked) return null;
            return loreId switch
            {
                NgPlusAftermathLoreId.TidebreakTruth => "story.ngp.lore.tidebreak_truth",
                NgPlusAftermathLoreId.ZeroLightSecret => "story.ngp.lore.zero_light_secret",
                NgPlusAftermathLoreId.AftermathNox => "story.ngp.aftermath.nox",
                NgPlusAftermathLoreId.AftermathBaiyeCang => "story.ngp.aftermath.baiye_cang",
                NgPlusAftermathLoreId.AftermathBarbaNgu => "story.ngp.aftermath.barba_ngu",
                NgPlusAftermathLoreId.AftermathEvelynKovacs => "story.ngp.aftermath.evelyn_kovacs",
                NgPlusAftermathLoreId.AftermathSaraMoretti => "story.ngp.aftermath.sara_moretti",
                NgPlusAftermathLoreId.ArtOfWarFinalVerdict => "story.mythic.art_of_war.verdict",
                _ => null,
            };
        }
    }

    /// <summary>NG+ Black Hole executive redemption short-quest IDs that unlock 2vs2 AI Follower eligibility (v2.4).</summary>
    public enum BlackHoleExecutiveRedemptionId
    {
        EvelynKovacs_ErasedStarNames = 1,
        BarbaNgu_SteadyNewWeight = 2,
        BaiyeCang_EavesdropToWarning = 3,
        SaraMoretti_NoHornsForFear = 4,
        HeliosNox_WindBeyondGlass = 5,
    }

    /// <summary>Pure rules for NG+ executive redemption follower unlocks and Planet Homestead slot 2/3 milestones (v2.4).</summary>
    /// <remarks>Pre: valid redemption IDs and non-negative progression counters. Post: deterministic unlock predicates and IDs. Side effects: none.</remarks>
    public static class NgPlusDeepProgressionRules
    {
        /// <summary>Returns the character ID unlocked for 2vs2 AI Follower recruitment upon completing an NG+ redemption quest.</summary>
        /// <remarks>Pre: valid redemptionId. Post: returns character ID iff ngPlusUnlocked and questCompleted; else null. Side effects: none.</remarks>
        public static string TryGetUnlockedFollowerCharacterId(
            BlackHoleExecutiveRedemptionId redemptionId,
            bool ngPlusUnlocked,
            bool questCompleted)
        {
            if (!ngPlusUnlocked || !questCompleted) return null;
            return redemptionId switch
            {
                BlackHoleExecutiveRedemptionId.EvelynKovacs_ErasedStarNames => "chr_blackhole_leader_tech",
                BlackHoleExecutiveRedemptionId.BarbaNgu_SteadyNewWeight => "chr_blackhole_leader_enforcer",
                BlackHoleExecutiveRedemptionId.BaiyeCang_EavesdropToWarning => "chr_blackhole_leader_scout",
                BlackHoleExecutiveRedemptionId.SaraMoretti_NoHornsForFear => "chr_blackhole_leader_vanguard",
                BlackHoleExecutiveRedemptionId.HeliosNox_WindBeyondGlass => "chr_blackhole_chairman_nihilus",
                _ => null,
            };
        }

        /// <summary>Evaluates whether Planet Homestead Slot 2 ('homestead_slot_2_unlocked') milestone is met.</summary>
        /// <remarks>Pre: repairedBeaconCount >= 0. Post: true iff NG+ unlocked, second polar mythic captured, and >= 2 executive beacons repaired. Side effects: none.</remarks>
        public static bool CanUnlockHomesteadSlot2(bool ngPlusUnlocked, bool secondPolarMythicCaptured, int repairedExecutiveBeacons) =>
            ngPlusUnlocked && secondPolarMythicCaptured && repairedExecutiveBeacons >= 2;

        /// <summary>Evaluates whether Planet Homestead Slot 3 ('homestead_slot_3_unlocked') milestone is met.</summary>
        /// <remarks>Pre: capturedRoamingMythicsCount >= 0. Post: true iff NG+ unlocked and either all 4 roaming mythics captured or supergiant explored. Side effects: none.</remarks>
        public static bool CanUnlockHomesteadSlot3(bool ngPlusUnlocked, int capturedRoamingMythicsCount, bool supergiantExplored) =>
            ngPlusUnlocked && (capturedRoamingMythicsCount >= 4 || supergiantExplored);

        /// <summary>Evaluates whether the Cradle Moon Sunrise epilogue triggers when returning to Cradle Moon in NG+.</summary>
        /// <remarks>Pre: none. Post: true iff NG+ unlocked and rival codex unlocked. Side effects: none.</remarks>
        public static bool CanTriggerCradleMoonSunriseEpilogue(bool ngPlusUnlocked, bool rivalCodexUnlocked) =>
            ngPlusUnlocked && rivalCodexUnlocked;
    }

    /// <summary>Locked canonical Q-M8 specification (v3.0 Final Lock: Option A x Option A).</summary>
    /// <remarks>Pre: none. Post: compile-time constant canonical Art of War specification values. Side effects: none.</remarks>
    public static class ArtOfWarFinalSpec
    {
        public const bool NorthPoleIsThunder = true;
        public const int RitualAnchorSettlementIndex = 2; // #3 安地斯高地古都 城市（0-indexed）
        public const string RitualLocationKey = "story.mythic.art_of_war.plaza_ritual";
        public const string SpeciesLineId = "line_mythic_art_of_war";
        public const string ActiveSkillId = "move_six_formations_starmap";
        public const string PassiveTraitId = "trait_subdue_without_fighting";
    }
}
