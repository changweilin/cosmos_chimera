using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;

namespace Cosmimera.Lobby
{
    /// <summary>Top-level quest category for list filtering and HUD styling.</summary>
    /// <remarks>Pre: none. Post: defined enum. Side effects: none.</remarks>
    public enum QuestCategoryKind
    {
        MainStory = 0,
        SideQuest = 1,
    }

    /// <summary>Kind of spherical world anchor targeted by the navigation system.</summary>
    /// <remarks>Pre: none. Post: defined enum. Side effects: none.</remarks>
    public enum QuestNavTargetKind
    {
        None = 0,
        MotherSettlement = 1,
        MotherTrialEntrance = 2,
        CradleMoonHome = 3,
        RoamingRegion = 4,
    }

    /// <summary>Detailed quest state, actionable hint list, and spherical navigation target.</summary>
    /// <remarks>
    /// REQ: docs/design/ui.md, docs/design/lobby-meta.md.
    /// Pre: constructed via <see cref="QuestNavigationRules"/>. Post: immutable record. Side effects: none.
    /// </remarks>
    public readonly struct QuestHintDetail
    {
        /// <summary>Stable snake_case quest identifier.</summary>
        /// <remarks>Pre: none. Post: non-empty string. Side effects: none.</remarks>
        public string QuestId { get; }

        /// <summary>Main story or side quest category.</summary>
        /// <remarks>Pre: none. Post: defined QuestCategoryKind. Side effects: none.</remarks>
        public QuestCategoryKind Kind { get; }

        /// <summary>Display title of the quest.</summary>
        /// <remarks>Pre: none. Post: non-empty string. Side effects: none.</remarks>
        public string Title { get; }

        /// <summary>Summary description of the quest.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string Summary { get; }

        /// <summary>True when quest prerequisites are unlocked.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool Unlocked { get; }

        /// <summary>True when the quest is completed.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool Completed { get; }

        /// <summary>Concise next-action objective displayed on the HUD card and list row.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string CurrentObjective { get; }

        /// <summary>Ordered list of hint bullets shown in the Hint Viewer.</summary>
        /// <remarks>Pre: none. Post: non-null read-only list. Side effects: none.</remarks>
        public IReadOnlyList<string> Hints { get; }

        /// <summary>Type of navigation anchor.</summary>
        /// <remarks>Pre: none. Post: defined QuestNavTargetKind. Side effects: none.</remarks>
        public QuestNavTargetKind TargetKind { get; }

        /// <summary>Celestial body hosting the target anchor.</summary>
        /// <remarks>Pre: none. Post: defined StoryPlanetId. Side effects: none.</remarks>
        public StoryPlanetId TargetPlanet { get; }

        /// <summary>Zero-based Mother Planet settlement index (0..8), or -1 if unused.</summary>
        /// <remarks>Pre: none. Post: in -1..8. Side effects: none.</remarks>
        public int TargetSettlementIndex { get; }

        /// <summary>Canonical advanced terrain id when <see cref="TargetKind"/> is MotherTrialEntrance; else empty.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string TargetTerrainId { get; }

        /// <summary>Zero-based region index when <see cref="TargetKind"/> is RoamingRegion; else -1.</summary>
        /// <remarks>Pre: none. Post: &gt;= -1. Side effects: none.</remarks>
        public int TargetRegionIndex { get; }

        /// <summary>Human-readable label describing the navigation destination.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string TargetLabel { get; }

        /// <summary>Creates a quest hint and navigation detail record.</summary>
        /// <remarks>
        /// Pre: questId and title non-empty; enums defined; targetSettlementIndex in -1..8; targetRegionIndex &gt;= -1.
        /// Post: properties assigned. Side effects: none.
        /// </remarks>
        public QuestHintDetail(
            string questId,
            QuestCategoryKind kind,
            string title,
            string summary,
            bool unlocked,
            bool completed,
            string currentObjective,
            IReadOnlyList<string> hints,
            QuestNavTargetKind targetKind,
            StoryPlanetId targetPlanet,
            int targetSettlementIndex,
            string targetTerrainId,
            int targetRegionIndex,
            string targetLabel)
        {
            Contract.Requires(!string.IsNullOrEmpty(questId), "questId must be non-empty");
            Contract.Requires(Enum.IsDefined(typeof(QuestCategoryKind), kind), "kind must be defined");
            Contract.Requires(!string.IsNullOrEmpty(title), "title must be non-empty");
            Contract.Requires(Enum.IsDefined(typeof(QuestNavTargetKind), targetKind), "targetKind must be defined");
            Contract.Requires(Enum.IsDefined(typeof(StoryPlanetId), targetPlanet), "targetPlanet must be defined");
            Contract.Requires(targetSettlementIndex >= -1 && targetSettlementIndex <= 8, "targetSettlementIndex must be in -1..8");
            Contract.Requires(targetRegionIndex >= -1, "targetRegionIndex must be >= -1");

            QuestId = questId;
            Kind = kind;
            Title = title;
            Summary = summary ?? string.Empty;
            Unlocked = unlocked;
            Completed = completed;
            CurrentObjective = currentObjective ?? string.Empty;
            Hints = hints ?? Array.Empty<string>();
            TargetKind = targetKind;
            TargetPlanet = targetPlanet;
            TargetSettlementIndex = targetSettlementIndex;
            TargetTerrainId = targetTerrainId ?? string.Empty;
            TargetRegionIndex = targetRegionIndex;
            TargetLabel = targetLabel ?? string.Empty;
        }
    }

    /// <summary>
    /// Pure rules for computing main-story &amp; side-quest hints, dynamic navigation targets,
    /// active quest resolution, and cross-planet travel guidance.
    /// REQ: docs/design/ui.md, docs/design/lobby-meta.md, docs/design/field-utility-side-quests.md.
    /// </summary>
    /// <remarks>
    /// Pre: non-null <see cref="StoryProgressSnapshot"/> and valid enums.
    /// Post: deterministic pure outputs with no side effects outside returned collections.
    /// Side effects: allocates returned lists/strings.
    /// </remarks>
    public static class QuestNavigationRules
    {
        private static readonly (string id, string label, string utility)[] LowerTrials =
        {
            ("laboratory", "金・機房", "immune_laboratory"),
            ("rainforest", "木・雨林", "immune_rainforest"),
            ("deep_sea", "水・深海", "immune_deep_sea"),
            ("volcano", "火・火山", "immune_volcano"),
            ("cave", "土・礦坑", "immune_cave"),
        };

        private static readonly (string id, string label, string utility)[] UpperTrials =
        {
            ("ice_cap", "冰・冰冠城堡", "immune_ice_cap"),
            ("tower", "雷・摩天高塔", "immune_tower"),
            ("space", "風・太空電梯", "immune_space"),
        };

        private static readonly (MythicBeastId beast, string label)[] BaseMythics =
        {
            (MythicBeastId.Wind, "風神獸"),
            (MythicBeastId.Forest, "林神獸"),
            (MythicBeastId.Fire, "火神獸"),
            (MythicBeastId.Mountain, "山神獸"),
            (MythicBeastId.Thunder, "雷神獸"),
            (MythicBeastId.Shadow, "陰神獸"),
        };

        /// <summary>Builds detailed hint &amp; navigation descriptors for all 10 main-story / mythic tracks.</summary>
        /// <remarks>
        /// Pre: progress != null.
        /// Post: 10 entries matching <see cref="MainStoryRules.BuildStoryTracks"/> order and ids.
        /// Side effects: allocates returned list.
        /// </remarks>
        public static List<QuestHintDetail> BuildMainQuestDetails(
            StoryProgressSnapshot progress,
            string friendName,
            string rivalName)
        {
            Contract.Requires(progress != null, "progress must be non-null");

            string friend = string.IsNullOrWhiteSpace(friendName) ? "好友" : friendName;
            string rival = string.IsNullOrWhiteSpace(rivalName) ? "宿敵" : rivalName;
            List<StoryTrackStatus> tracks = MainStoryRules.BuildStoryTracks(progress);
            var list = new List<QuestHintDetail>(tracks.Count);

            for (int i = 0; i < tracks.Count; i++)
            {
                list.Add(BuildMainDetailForTrack(tracks[i], progress, friend, rival));
            }

            return list;
        }

        /// <summary>Builds the detailed hint &amp; navigation descriptor for one side quest.</summary>
        /// <remarks>
        /// Pre: progress != null; maxUnlockedSize defined.
        /// Post: QuestHintDetail with Kind == SideQuest and TargetSettlementIndex == spec.PreferredSettlementIndex.
        /// Side effects: allocates hint list.
        /// </remarks>
        public static QuestHintDetail BuildSideQuestDetail(
            in SideQuestSpec spec,
            StoryProgressSnapshot progress,
            PlanetSize maxUnlockedSize)
        {
            Contract.Requires(progress != null, "progress must be non-null");
            Contract.Requires(Enum.IsDefined(typeof(PlanetSize), maxUnlockedSize), "maxUnlockedSize must be defined");

            bool completed = progress.HasCompletedSideQuest(spec.Id);
            bool unlocked = completed || (progress.TutorialDone && (int)maxUnlockedSize >= (int)spec.RequiredMinSize);
            int hubNum = spec.PreferredSettlementIndex + 1;
            string kindLabel = spec.IsMove ? "生活主動技（符籙卡片）" : "生活被動技（琉璃珠）";
            string minSizeLabel = PlanetSizeLabel(spec.RequiredMinSize);

            string objective = completed
                ? $"已完成：{spec.Title}（已解鎖 {spec.Utility} 角色任務線）"
                : !unlocked
                    ? $"未解鎖：需完成新手任務並解鎖 {minSizeLabel}"
                    : $"前往 {hubNum} 號聚落周邊尋找「{spec.GiverName}」推進「{spec.Title}」";

            var hints = new List<string>(4)
            {
                $"委託角色：{spec.GiverName}（{spec.GiverOrigin} · ID `{spec.GiverCharacterId}`）",
                $"能力與星等：{kindLabel} · {spec.StarRating}★ · 契合屬性「{spec.AlignedElements}」",
                $"推薦宙獸系列：{spec.CreatureLineId}（可透過母星球或星隙收服／孵蛋取得並設為主力或對應器皿副手）",
                unlocked
                    ? $"導航指引：已定位至母星球 {hubNum} 號聚落周邊，到達後探索區域並完成對應能力試煉。"
                    : $"前置條件：需先達成「{minSizeLabel}」星等解鎖門檻後開放。",
            };

            QuestNavTargetKind targetKind = unlocked && !completed
                ? QuestNavTargetKind.MotherSettlement
                : QuestNavTargetKind.None;

            return new QuestHintDetail(
                spec.Id,
                QuestCategoryKind.SideQuest,
                $"[{SideQuestCatalog.CategoryDisplayName(spec.Category)}] {spec.Title}",
                spec.Summary,
                unlocked,
                completed,
                objective,
                hints,
                targetKind,
                StoryPlanetId.MotherPlanet,
                targetKind == QuestNavTargetKind.MotherSettlement ? spec.PreferredSettlementIndex : -1,
                string.Empty,
                -1,
                targetKind == QuestNavTargetKind.MotherSettlement ? $"母星球 {hubNum} 號聚落周邊" : "無需導航");
        }

        /// <summary>Looks up a main-story or side quest by <paramref name="questId"/> and evaluates its live detail.</summary>
        /// <remarks>
        /// Pre: progress != null; maxUnlockedSize defined.
        /// Post: returns true and populates detail iff questId matches a main track or side quest.
        /// Side effects: allocates when matched.
        /// </remarks>
        public static bool FindQuestDetail(
            string questId,
            StoryProgressSnapshot progress,
            PlanetSize maxUnlockedSize,
            string friendName,
            string rivalName,
            out QuestHintDetail detail)
        {
            Contract.Requires(progress != null, "progress must be non-null");
            Contract.Requires(Enum.IsDefined(typeof(PlanetSize), maxUnlockedSize), "maxUnlockedSize must be defined");

            if (string.IsNullOrEmpty(questId))
            {
                detail = default;
                return false;
            }

            if (SideQuestCatalog.TryGet(questId, out SideQuestSpec sideSpec))
            {
                detail = BuildSideQuestDetail(sideSpec, progress, maxUnlockedSize);
                return true;
            }

            List<QuestHintDetail> mains = BuildMainQuestDetails(progress, friendName, rivalName);
            for (int i = 0; i < mains.Count; i++)
            {
                if (string.Equals(mains[i].QuestId, questId, StringComparison.Ordinal))
                {
                    detail = mains[i];
                    return true;
                }
            }

            detail = default;
            return false;
        }

        /// <summary>
        /// Resolves the currently tracked quest for HUD &amp; spherical beacon navigation:
        /// uses <see cref="StoryProgressSnapshot.TrackedQuestId"/> when valid, else auto-picks the next active main track.
        /// </summary>
        /// <remarks>
        /// Pre: progress != null; maxUnlockedSize defined.
        /// Post: non-default QuestHintDetail.
        /// Side effects: allocates evaluated details.
        /// </remarks>
        public static QuestHintDetail ResolveTrackedQuest(
            StoryProgressSnapshot progress,
            PlanetSize maxUnlockedSize,
            string friendName,
            string rivalName)
        {
            Contract.Requires(progress != null, "progress must be non-null");
            Contract.Requires(Enum.IsDefined(typeof(PlanetSize), maxUnlockedSize), "maxUnlockedSize must be defined");

            if (!string.IsNullOrEmpty(progress.TrackedQuestId) &&
                FindQuestDetail(progress.TrackedQuestId, progress, maxUnlockedSize, friendName, rivalName, out QuestHintDetail pinned))
            {
                return pinned;
            }

            List<QuestHintDetail> mains = BuildMainQuestDetails(progress, friendName, rivalName);
            for (int i = 0; i < mains.Count; i++)
            {
                if (mains[i].Unlocked && !mains[i].Completed)
                {
                    return mains[i];
                }
            }

            for (int i = 0; i < mains.Count; i++)
            {
                if (!mains[i].Completed)
                {
                    return mains[i];
                }
            }

            return mains[mains.Count - 1];
        }

        /// <summary>
        /// Returns a cross-planet travel instruction when the navigation target resides on another celestial body;
        /// returns empty string when on the same body or when no target applies.
        /// </summary>
        /// <remarks>
        /// Pre: currentPlanet defined.
        /// Post: empty string if on same body or TargetKind == None; non-empty travel instruction otherwise.
        /// Side effects: none.
        /// </remarks>
        public static string ResolveCrossPlanetNote(in QuestHintDetail detail, StoryPlanetId currentPlanet)
        {
            Contract.Requires(Enum.IsDefined(typeof(StoryPlanetId), currentPlanet), "currentPlanet must be defined");
            if (detail.TargetKind == QuestNavTargetKind.None || detail.TargetPlanet == currentPlanet)
            {
                return string.Empty;
            }

            return detail.TargetPlanet == StoryPlanetId.CradleMoon
                ? "目標位於「搖籃星」：請在冒險手冊「生活技能」施放「候鳥歸途」前往故鄉。"
                : "目標位於「母星球」：請在冒險手冊「生活技能」施放「候鳥歸途」返回主世界。";
        }

        private static QuestHintDetail BuildMainDetailForTrack(
            StoryTrackStatus track,
            StoryProgressSnapshot progress,
            string friend,
            string rival)
        {
            switch (track.Id)
            {
                case "story_food_line":
                {
                    bool visitedTown2 = progress.HasDefeatedGatekeeper(1);
                    string obj = track.Completed
                        ? "已完成食物路線並解鎖矮行星與 1★ 裝備商店"
                        : visitedTown2
                            ? "於 2 號部落完成急凍保鮮（冰）→ 生火烹飪清蒸鱸魚（火）"
                            : $"沿河口釣取生鱸魚（水），前往 2 號部落廣場與{friend}切磋（免費回復）";
                    var hints = new[]
                    {
                        "階段 1（採集・水）：在 1 號小鎮河口使用「釣魚」取得生鱸魚。",
                        $"階段 2（迎賓）：進入 2 號部落廣場可見{friend}招手迎賓並立即開放聚落間傳送（按 M 開啟球面星圖）；戰前免費回復全隊。",
                        "階段 3（加工→成品）：以冰屬性「急凍保鮮」＋火屬性「生火烹飪」完成清蒸鱸魚，解鎖矮行星 (640 m) 與 1★ 商店。",
                    };
                    return MakeMain(track, obj, hints,
                        track.Completed ? QuestNavTargetKind.None : QuestNavTargetKind.MotherSettlement,
                        StoryPlanetId.MotherPlanet, 1, string.Empty, -1,
                        "母星球 2 號部落（峽灣碼頭）");
                }
                case "story_trials_lower":
                {
                    bool gateDone = progress.HasDefeatedGatekeeper(2);
                    string nextId = FirstUncompletedTrialId(progress, LowerTrials, out string nextLabel);
                    bool useTrial = gateDone && !string.IsNullOrEmpty(nextId);
                    string obj = track.Completed
                        ? "已完成金／木／水／火／土五座基礎進階地形試煉"
                        : !gateDone
                            ? $"前往 3 號城市城門外前哨，完成{rival}的五關主資格檢驗"
                            : $"前往下一座未完成試煉：{nextLabel}（進度 {Math.Min(progress.CompletedTrialsCount, 5)}/5）";
                    var hints = BuildTrialChecklistHints(progress, LowerTrials,
                        $"入城門前需於城外前哨營火與{rival}對戰（可先整備，戰前回復滿血）。",
                        "進入進階地形前建議攜帶對應「immune_*」生活被動技（琉璃珠副手），減免極端環境懲罰。");
                    return MakeMain(track, obj, hints,
                        track.Completed ? QuestNavTargetKind.None
                            : useTrial ? QuestNavTargetKind.MotherTrialEntrance : QuestNavTargetKind.MotherSettlement,
                        StoryPlanetId.MotherPlanet,
                        useTrial ? -1 : 2,
                        useTrial ? nextId : string.Empty,
                        -1,
                        useTrial ? $"3 號城市周邊・{nextLabel}地城入口" : "母星球 3 號城市（城門外前哨）");
                }
                case "story_migratory_return":
                {
                    bool needDuel = progress.MigratoryReturnDone && !progress.CradleFriendDuelDone;
                    string obj = track.Completed
                        ? "已習得「候鳥歸途」並完成搖籃星好友正式對戰（解鎖好友圖鑑）"
                        : needDuel
                            ? $"施放「候鳥歸途」返回搖籃星，與{friend}進行正式對戰"
                            : $"前往 4 號小鎮觀風台與{friend}切磋，完成「候鳥歸途」主線";
                    var hints = new[]
                    {
                        $"聚落節點：4 號小鎮廣場由{friend}免費回復並迎賓切磋，勝利後開放聚落服務。",
                        "習得「候鳥歸途」（風屬性生活技）：可於手冊「生活技能」自由傳送至已抵達城鎮與「搖籃星」。",
                        $"返鄉事件：傳送回搖籃星故鄉與{friend}正式對戰即可將其角色圖鑑解鎖至完整。",
                    };
                    QuestNavTargetKind tKind = track.Completed ? QuestNavTargetKind.None
                        : needDuel ? QuestNavTargetKind.CradleMoonHome : QuestNavTargetKind.MotherSettlement;
                    return MakeMain(track, obj, hints, tKind,
                        needDuel ? StoryPlanetId.CradleMoon : StoryPlanetId.MotherPlanet,
                        needDuel ? -1 : 3, string.Empty, -1,
                        needDuel ? "搖籃星故鄉聚落" : "母星球 4 號小鎮（觀風台）");
                }
                case "story_weapon_line":
                {
                    bool gateDone = progress.HasDefeatedGatekeeper(4);
                    string obj = track.Completed
                        ? "已完成無屬性武器鍛造主線"
                        : !gateDone
                            ? $"前往 5 號城邦城門外前哨，接受{rival}「以戰驗器」考驗"
                            : "於 5 號城邦完成「土採礦 → 雷高壓熔煉 → 金鍛造無屬性武器」";
                    var hints = new[]
                    {
                        $"城門外前哨：{rival}駐守 5 號城邦營火外（可先整備再應戰，不攔阻已通關區域）。",
                        "路線配方：土「掉落率提升」採集原礦與煤 → 雷「高壓電弧熔煉」產出礦錠 → 金「鍛造」打造單／雙手無屬性武器。",
                        "無屬性武器可由全屬性宙獸通用，不消耗額外屬性專精欄位。",
                    };
                    return MakeMain(track, obj, hints,
                        track.Completed ? QuestNavTargetKind.None : QuestNavTargetKind.MotherSettlement,
                        StoryPlanetId.MotherPlanet, 4, string.Empty, -1,
                        "母星球 5 號城邦（鑄造前哨／工坊）");
                }
                case "story_armor_line":
                {
                    bool gateDone = progress.HasDefeatedGatekeeper(5);
                    string obj = track.Completed
                        ? "已完成無屬性防具裁縫主線"
                        : !gateDone
                            ? $"前往 6 號小鎮織坊廣場與{friend}迎賓切磋（免費回復）"
                            : "於 6 號小鎮完成「木採麻棉 → 影紡織 → 光裁縫無屬性防具」";
                    var hints = new[]
                    {
                        $"城內迎賓：{friend}在 6 號小鎮織坊廣場等候（不攔門，交談可免費回滿後切磋）。",
                        "路線配方：木「採集」取得麻纖維與棉花 → 影「紡織加工」製成布料 → 光「裁縫」打造上身戰衣或下身護腿。",
                    };
                    return MakeMain(track, obj, hints,
                        track.Completed ? QuestNavTargetKind.None : QuestNavTargetKind.MotherSettlement,
                        StoryPlanetId.MotherPlanet, 5, string.Empty, -1,
                        "母星球 6 號小鎮（織坊廣場）");
                }
                case "story_trials_upper":
                {
                    bool gateDone = progress.HasDefeatedGatekeeper(6);
                    string nextId = FirstUncompletedTrialId(progress, UpperTrials, out string nextLabel);
                    bool useTrial = gateDone && !string.IsNullOrEmpty(nextId);
                    string obj = track.Completed
                        ? "已完成風／冰／雷三座高階地形試煉"
                        : !gateDone
                            ? $"前往 7 號星際城市城門外前哨，完成{rival}的高階檢驗"
                            : $"前往下一座未完成高階試煉：{nextLabel}";
                    var hints = BuildTrialChecklistHints(progress, UpperTrials,
                        $"7 號城市為赤道星際自由港，{rival}在城外營火考驗後開放高階樞紐。",
                        "風（太空電梯）、冰（冰冠城堡）、雷（摩天高塔）順序可自由選擇。");
                    return MakeMain(track, obj, hints,
                        track.Completed ? QuestNavTargetKind.None
                            : useTrial ? QuestNavTargetKind.MotherTrialEntrance : QuestNavTargetKind.MotherSettlement,
                        StoryPlanetId.MotherPlanet,
                        useTrial ? -1 : 6,
                        useTrial ? nextId : string.Empty,
                        -1,
                        useTrial ? $"7 號城市周邊・{nextLabel}地城入口" : "母星球 7 號城市（星際港前哨）");
                }
                case "story_polar_mythics":
                {
                    bool hasThunder = progress.HasCapturedMythic(MythicBeastId.Thunder);
                    bool hasShadow = progress.HasCapturedMythic(MythicBeastId.Shadow);
                    int targetSettlement = !hasThunder ? 7 : 8;
                    string targetTerrain = !hasThunder ? "temple" : "labyrinth";
                    bool gateDone = progress.HasDefeatedGatekeeper(targetSettlement);
                    bool useTrial = gateDone && !track.Completed;
                    string obj = track.Completed
                        ? (hasThunder && hasShadow ? "已收服北極雷神獸與南極陰神獸" : "已完成一周目極點神獸劇情（另一極點將於二周目解鎖）")
                        : !progress.NgPlusUnlocked && progress.FirstLoopPolarMythic.HasValue
                            ? "一周目已收服首個極點神獸，請完成 10 座試煉與宿敵終戰解鎖二周目"
                            : !hasThunder
                                ? "前往北極永晝 8 號部落「光之神廟」觸發雷神獸（＋風、火）極點劇情"
                                : "前往南極永夜 9 號部落「影之迷宮」觸發陰神獸（＋山、林）極點劇情";
                    var hints = new[]
                    {
                        "北極永晝（8 號部落・光神廟）＝雷神獸攜風、火登場；南極永夜（9 號部落・影迷宮）＝陰神獸攜山、林登場。",
                        "一周目先抵達哪個極點就先觸發並收服該極點神獸（100% 收納神獸蛋）；另一極點神獸於二周目開放。",
                        $"目前進度：雷神獸 {(hasThunder ? "[已收服]" : "[未收服]")} · 陰神獸 {(hasShadow ? "[已收服]" : "[未收服]")}。",
                    };
                    QuestNavTargetKind tKind = track.Completed ? QuestNavTargetKind.None
                        : useTrial ? QuestNavTargetKind.MotherTrialEntrance : QuestNavTargetKind.MotherSettlement;
                    return MakeMain(track, obj, hints, tKind, StoryPlanetId.MotherPlanet,
                        useTrial ? -1 : targetSettlement,
                        useTrial ? targetTerrain : string.Empty,
                        -1,
                        useTrial ? (targetTerrain == "temple" ? "北極光神廟入口" : "南極影迷宮入口")
                            : (targetSettlement == 7 ? "母星球 8 號部落（北極永晝）" : "母星球 9 號部落（南極永夜）"));
                }
                case "story_rival_finale":
                {
                    bool needLight = !progress.HasTrialBadge("temple");
                    string remTerrain = needLight ? "temple" : "labyrinth";
                    bool needMoreTrials = progress.CompletedTrialsCount < MainStoryRules.TotalTerrainTrials;
                    string obj = track.Completed
                        ? "已完成宿敵終戰並解鎖二周目與超巨星"
                        : needMoreTrials
                            ? $"先完成剩餘兩極光／影地形試煉（目前 {progress.CompletedTrialsCount}/10）"
                            : $"前往 9 號部落與{rival}進行一周目最終決戰";
                    var hints = new[]
                    {
                        $"條件：完成全 10 座進階地形試煉（當前 {progress.CompletedTrialsCount}/10）後於極地部落觸發{rival}終戰。",
                        "終戰勝利獎勵：解鎖宿敵角色圖鑑、星海超巨星 (1280 m)、二周目服飾外觀與另一極點神獸。",
                    };
                    QuestNavTargetKind tKind = track.Completed ? QuestNavTargetKind.None
                        : needMoreTrials ? QuestNavTargetKind.MotherTrialEntrance : QuestNavTargetKind.MotherSettlement;
                    return MakeMain(track, obj, hints, tKind, StoryPlanetId.MotherPlanet,
                        needMoreTrials ? -1 : 8,
                        needMoreTrials ? remTerrain : string.Empty,
                        -1,
                        needMoreTrials ? (needLight ? "北極光神廟入口" : "南極影迷宮入口") : "母星球 9 號部落（極地終戰）");
                }
                case "story_roaming_mythics":
                {
                    if (progress.RoamingMythics.Count > 0)
                    {
                        RoamingMythicState lead = progress.RoamingMythics[0];
                        string leadPlanet = lead.Planet == StoryPlanetId.CradleMoon ? "搖籃星" : "母星球";
                        var hints = new List<string>(progress.RoamingMythics.Count + 2)
                        {
                            "金銀制漫遊規則：每次跨區移動或於治療師休息後會重新遷移；遭遇時會保留損血與異常狀態。",
                        };
                        for (int i = 0; i < progress.RoamingMythics.Count; i++)
                        {
                            RoamingMythicState r = progress.RoamingMythics[i];
                            string pName = r.Planet == StoryPlanetId.CradleMoon ? "搖籃星" : "母星球";
                            string ail = string.IsNullOrEmpty(r.StatusAilmentId) ? "健康" : r.StatusAilmentId;
                            hints.Add($"・{MythicName(r.Beast)}：目前位於「{pName}」區域 #{r.RegionIndex + 1} · HP {r.HpPermille / 10f:0.0}%（{ail}）");
                        }
                        return MakeMain(track,
                            $"追蹤 {MythicName(lead.Beast)}：{leadPlanet} 區域 #{lead.RegionIndex + 1}（共 {progress.RoamingMythics.Count} 隻漫遊中）",
                            hints,
                            QuestNavTargetKind.RoamingRegion,
                            lead.Planet, -1, string.Empty, lead.RegionIndex,
                            $"{leadPlanet} 區域 #{lead.RegionIndex + 1}");
                    }

                    string noRoamObj = track.Completed
                        ? "已收服全部漫遊神獸"
                        : "先於北極或南極挑戰極點神獸以釋放同隊漫遊神獸";
                    return MakeMain(track, noRoamObj,
                        new[]
                        {
                            "戰勝北極雷神獸後將釋放「風、火」漫遊；戰勝南極陰神獸後將釋放「山、林」漫遊。",
                            "可透過聚落「冒險引導員」或本任務頁追蹤每隻神獸目前的星球與區域編號。",
                        },
                        track.Completed ? QuestNavTargetKind.None : QuestNavTargetKind.MotherSettlement,
                        StoryPlanetId.MotherPlanet, 7, string.Empty, -1,
                        "母星球 8 號／9 號極點部落");
                }
                default: // story_art_of_war
                {
                    bool ready = MythicStoryRules.CanTriggerArtOfWar(progress);
                    var checklist = new List<string>(6);
                    for (int i = 0; i < BaseMythics.Length; i++)
                    {
                        bool got = progress.HasCapturedMythic(BaseMythics[i].beast);
                        checklist.Add($"{BaseMythics[i].label}：{(got ? "[已收服]" : "[未收服]")}");
                    }

                    string obj = track.Completed
                        ? "已收服第 7 隻神獸「孫子兵法」"
                        : ready
                            ? "六神獸共鳴就緒！前往聚落尋找「冒險引導員」觸發「孫子兵法」劇情"
                            : "集齊風、林、火、山、雷、陰六隻神獸後解鎖";
                    var hints = new[]
                    {
                        "前置進度：" + string.Join(" ｜ ", checklist),
                        ready
                            ? "於任一聚落廣場與「冒險引導員」對話即可開啟「孫子兵法」捕捉劇情（戰前全隊回復）。"
                            : "需先在兩周目收服雷神獸與陰神獸並追捕全部漫遊神獸。",
                    };
                    return MakeMain(track, obj, hints,
                        ready ? QuestNavTargetKind.MotherSettlement : QuestNavTargetKind.None,
                        StoryPlanetId.MotherPlanet, ready ? 0 : -1, string.Empty, -1,
                        ready ? "母星球聚落「冒險引導員」" : "需先集齊六神獸");
                }
            }
        }

        private static QuestHintDetail MakeMain(
            StoryTrackStatus track,
            string objective,
            IReadOnlyList<string> hints,
            QuestNavTargetKind targetKind,
            StoryPlanetId targetPlanet,
            int settlementIndex,
            string terrainId,
            int regionIndex,
            string targetLabel)
        {
            return new QuestHintDetail(
                track.Id,
                QuestCategoryKind.MainStory,
                track.PlaceholderTitle,
                track.PlaceholderSummary,
                track.Unlocked,
                track.Completed,
                objective,
                hints,
                targetKind,
                targetPlanet,
                settlementIndex,
                terrainId,
                regionIndex,
                targetLabel);
        }

        private static string FirstUncompletedTrialId(
            StoryProgressSnapshot progress,
            (string id, string label, string utility)[] trials,
            out string label)
        {
            for (int i = 0; i < trials.Length; i++)
            {
                if (!progress.HasTrialBadge(trials[i].id))
                {
                    label = trials[i].label;
                    return trials[i].id;
                }
            }

            label = string.Empty;
            return string.Empty;
        }

        private static IReadOnlyList<string> BuildTrialChecklistHints(
            StoryProgressSnapshot progress,
            (string id, string label, string utility)[] trials,
            string gateHint,
            string utilityHint)
        {
            var list = new List<string>(trials.Length + 2) { gateHint };
            for (int i = 0; i < trials.Length; i++)
            {
                bool done = progress.HasTrialBadge(trials[i].id);
                list.Add($"・{trials[i].label}（建議 `{trials[i].utility}`）：{(done ? "[已完成]" : "[未完成]")}");
            }
            list.Add(utilityHint);
            return list;
        }

        private static string PlanetSizeLabel(PlanetSize size) => size switch
        {
            PlanetSize.Asteroid => "小行星 (320 m)",
            PlanetSize.Moon => "矮行星 (640 m)",
            PlanetSize.Planet => "行星 (960 m)",
            PlanetSize.Supergiant => "超巨星 (1280 m)",
            _ => size.ToString(),
        };

        private static string MythicName(MythicBeastId beast) => beast switch
        {
            MythicBeastId.Wind => "風神獸",
            MythicBeastId.Forest => "林神獸",
            MythicBeastId.Fire => "火神獸",
            MythicBeastId.Mountain => "山神獸",
            MythicBeastId.Thunder => "雷神獸",
            MythicBeastId.Shadow => "陰神獸",
            MythicBeastId.ArtOfWar => "孫子兵法",
            _ => beast.ToString(),
        };
    }
}
