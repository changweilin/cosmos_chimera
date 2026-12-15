// ============================================================================
// SM-07 Patch — Pure C# Extension for StoryTypes & Black Hole 9-Battle Arc
// Target: Assets/_Project/Features/Lobby/Api/StoryTypes.cs (additive types)
// Zero UnityEngine dependencies; preserves all existing enum numeric values.
// ============================================================================
using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Lobby
{
    /// <summary>Extended speaker roles aligned with COSMOS_CHIMERA_WORLDVIEW_AND_STORY_v2_UNIFIED.md.</summary>
    /// <remarks>Pre: none. Post: defined enum. Side effects: none.</remarks>
    public enum ExtendedStorySpeakerRole
    {
        Narrator = 0,
        Friend = 1,
        Rival = 2,
        Mythic = 3,
        /// <summary>Chairman Helios Nox disguised as the anonymous grey-robed starmap informant before the finale.</summary>
        ChairmanDisguisedInformant = 4,
        /// <summary>Chairman Helios Nox after dropping his disguise at the Singularity Chessboard.</summary>
        ChairmanTrueIdentity = 5,
        BlackHoleLeader = 6,
        TrialMaster = 7,
    }

    /// <summary>Canonical identifiers for the 9 core Black Hole main-story battles.</summary>
    /// <remarks>
    /// REQ: COSMOS_CHIMERA_WORLDVIEW_AND_STORY_v2_UNIFIED.md#五.
    /// Pre: none. Post: ordered enum 1..9 with Chairman Probe 1 moved to early game (#2 -> #3). Side effects: none.
    /// </remarks>
    public enum BlackHoleCoreBattleId
    {
        /// <summary>Battle 1 (Early #1-#2): Leader Duel 1 — Baiye Cang at Silent Relay Cellar outpost.</summary>
        LeaderDuel1_BaiyeCang = 1,
        /// <summary>Battle 2 (Early #2 -> #3, moved earlier): Chairman Probe 1 — Disguised Grey-Robed Informant.</summary>
        ChairmanProbe1_DisguisedInformant = 2,
        /// <summary>Battle 3 (Early #3): Leader Duel 2 — Barba Ngu at Thousand-Ton Press Yard.</summary>
        LeaderDuel2_BarbaNgu = 3,
        /// <summary>Battle 4 (Mid #3-#4): Leader Duel 3 — Evelyn Kovacs at Ink-Tide Archive Vault.</summary>
        LeaderDuel3_EvelynKovacs = 4,
        /// <summary>Battle 5 (Late #7): Leader Duel 4 — Sara Moretti at Crimson Horn Bastion.</summary>
        LeaderDuel4_SaraMoretti = 5,
        /// <summary>Battle 6 (Late #8): Chairman Probe 2 — Disguised Informant at North Pole Light Temple lock.</summary>
        ChairmanProbe2_DisguisedInformant = 6,
        /// <summary>Battle 7 (Finale Phase 1, 2v2): Baiye Cang + Sara Moretti at Outer Curtain Defense.</summary>
        SingularityPalace_Phase1_OuterCurtain = 7,
        /// <summary>Battle 8 (Finale Phase 2, 2v2): Barba Ngu + Evelyn Kovacs at Inner Gravity Archive.</summary>
        SingularityPalace_Phase2_InnerVault = 8,
        /// <summary>Battle 9 (Finale Phase 3, 2v2): Chairman Helios Nox (Unmasked) + Rival at Singularity Chessboard.</summary>
        SingularityPalace_Phase3_ChessboardFinale = 9,
    }

    /// <summary>Canonical naming registry for Mother Planet settlements, trial masters, and advanced terrains.</summary>
    /// <remarks>
    /// Naming contracts:
    /// - Settlements: #{index} {ProperName} {Type}
    /// - Trial Masters: {Name} {terrain}試煉主
    /// - Advanced Terrains: {LandmarkName} {terrain}
    /// Pre: valid indices. Post: immutable strings. Side effects: none.
    /// </remarks>
    public static class UnifiedWorldNaming
    {
        public static readonly IReadOnlyList<string> SettlementDisplayNames = new[]
        {
            "#1 潮見宿場 小鎮",
            "#2 寒峽長屋 部落",
            "#3 安地斯高地古都 城市",
            "#4 候風帆台 小鎮",
            "#5 鐵爐高牆 城邦",
            "#6 織花彩庭 小鎮",
            "#7 沉星雜港 城市",
            "#8 永晝日晷 部落",
            "#9 永夜巨石 部落",
        };

        public static readonly IReadOnlyDictionary<string, string> TrialMasterDisplayNames =
            new Dictionary<string, string>
            {
                ["laboratory"] = "卡辛·拉西德 機房試煉主",
                ["rainforest"] = "黎翠雲 雨林試煉主",
                ["deep_sea"] = "塔拉妮·凱奧 深海試煉主",
                ["volcano"] = "卡爾杜·貝爾 火山試煉主",
                ["cave"] = "維拉吉·辛哈 礦坑試煉主",
                ["space"] = "席艾拉·塔斯曼 太空設施試煉主",
                ["ice_cap"] = "阿斯翠·恩德比 冰棚試煉主",
                ["tower"] = "達維特·提格雷 高塔試煉主",
                ["temple"] = "阿爾俊·洛塔爾 神廟試煉主",
                ["labyrinth"] = "納迪亞·卡莉 迷宮試煉主",
            };

        public static readonly IReadOnlyDictionary<string, string> TerrainDisplayNames =
            new Dictionary<string, string>
            {
                ["laboratory"] = "星盤 機房",
                ["rainforest"] = "古樹 雨林",
                ["deep_sea"] = "發光珊瑚 深海",
                ["volcano"] = "地熱鍛造谷 火山",
                ["cave"] = "古星碑 礦坑",
                ["space"] = "太空電梯 太空設施",
                ["ice_cap"] = "冰冠城堡 冰棚",
                ["tower"] = "方尖碑 高塔",
                ["temple"] = "北極永晝光 神廟",
                ["labyrinth"] = "南極永夜影 迷宮",
            };

        /// <summary>Returns the canonical settlement display name for 0-based index 0..8.</summary>
        /// <remarks>Pre: 0 &lt;= settlementIndex &lt; 9. Post: non-empty canonical name. Side effects: none.</remarks>
        public static string SettlementName(int settlementIndex)
        {
            Contract.Requires(settlementIndex >= 0 && settlementIndex < SettlementDisplayNames.Count,
                "settlementIndex must be in 0..8");
            return SettlementDisplayNames[settlementIndex];
        }

        /// <summary>Returns the canonical trial master display name for terrainId.</summary>
        /// <remarks>Pre: terrainId non-empty. Post: canonical name or fallback. Side effects: none.</remarks>
        public static string TrialMasterName(string terrainId)
        {
            Contract.Requires(!string.IsNullOrEmpty(terrainId), "terrainId must be non-empty");
            return TrialMasterDisplayNames.TryGetValue(terrainId, out string name) ? name : terrainId + " 試煉主";
        }

        /// <summary>Returns the canonical advanced terrain display name for terrainId.</summary>
        /// <remarks>Pre: terrainId non-empty. Post: canonical name or fallback. Side effects: none.</remarks>
        public static string TerrainName(string terrainId)
        {
            Contract.Requires(!string.IsNullOrEmpty(terrainId), "terrainId must be non-empty");
            return TerrainDisplayNames.TryGetValue(terrainId, out string name) ? name : terrainId;
        }
    }

    /// <summary>Immutable plan for one of the 9 Black Hole main-story battles.</summary>
    /// <remarks>Pre: valid battle id. Post: pure data plan. Side effects: none.</remarks>
    public sealed class BlackHoleEncounterPlan
    {
        public BlackHoleCoreBattleId BattleId { get; }
        public string EventId { get; }
        public int AnchorSettlementIndex { get; }
        public bool IsTwoVsTwoWithFriend { get; }
        public bool IsChairmanDisguisedAsInformant { get; }
        public string LocationKey { get; }
        public string LocationFallback { get; }
        public IReadOnlyList<StoryDialogueLine> Dialogue { get; }
        public IReadOnlyList<StoryChoice> Choices { get; }

        /// <summary>Creates an immutable Black Hole core encounter plan.</summary>
        /// <remarks>
        /// Pre: battleId defined; eventId non-empty; anchorSettlementIndex in 0..8.
        /// Post: all properties initialized with non-null strings and lists.
        /// Side effects: none.
        /// </remarks>
        public BlackHoleEncounterPlan(
            BlackHoleCoreBattleId battleId,
            string eventId,
            int anchorSettlementIndex,
            bool isTwoVsTwoWithFriend,
            bool isChairmanDisguisedAsInformant,
            string locationKey,
            string locationFallback,
            IReadOnlyList<StoryDialogueLine> dialogue,
            IReadOnlyList<StoryChoice> choices)
        {
            Contract.Requires(Enum.IsDefined(typeof(BlackHoleCoreBattleId), battleId), "battleId must be defined");
            Contract.Requires(!string.IsNullOrEmpty(eventId), "eventId must be non-empty");
            Contract.Requires(anchorSettlementIndex >= 0 && anchorSettlementIndex <= 8, "anchorSettlementIndex in 0..8");
            BattleId = battleId;
            EventId = eventId;
            AnchorSettlementIndex = anchorSettlementIndex;
            IsTwoVsTwoWithFriend = isTwoVsTwoWithFriend;
            IsChairmanDisguisedAsInformant = isChairmanDisguisedAsInformant;
            LocationKey = locationKey ?? string.Empty;
            LocationFallback = locationFallback ?? string.Empty;
            Dialogue = dialogue ?? Array.Empty<StoryDialogueLine>();
            Choices = choices ?? Array.Empty<StoryChoice>();
        }
    }
}
