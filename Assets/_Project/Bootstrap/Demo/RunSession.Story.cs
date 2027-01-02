using System;
using System.Collections.Generic;
using Cosmimera.Lobby;
using Cosmimera.Save;
using Cosmimera.WorldGen;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class RunSession
    {
        private const int DefaultMotherRegionCount = 32;
        private const int DefaultCradleRegionCount = 12;

        private int _roamingStepCounter;

        internal StoryProgressSnapshot BuildStorySnapshot()
        {
            LobbySave save = _setup.Services?.Save;
            if (save == null)
            {
                return new StoryProgressSnapshot(
                    _setup.TutorialDone,
                    false,
                    false,
                    false,
                    false,
                    false,
                    false,
                    false,
                    _setup.TrialBadges?.Count ?? 0,
                    null,
                    null,
                    null,
                    null,
                    null,
                    _setup.TrialBadges,
                    null,
                    _trackedQuestFallback);
            }

            MythicBeastId? firstPolar = null;
            if (MythicBeastIds.TryParse(save.FirstLoopPolarMythic, out MythicBeastId parsedPolar) &&
                (parsedPolar == MythicBeastId.Thunder || parsedPolar == MythicBeastId.Shadow))
            {
                firstPolar = parsedPolar;
            }

            IReadOnlyList<LobbySave.RoamingMythicSaveEntry> savedRoamers = save.RoamingMythicsSnapshot();
            var roamers = new List<RoamingMythicState>(savedRoamers.Count);
            for (int i = 0; i < savedRoamers.Count; i++)
            {
                LobbySave.RoamingMythicSaveEntry r = savedRoamers[i];
                if (MythicBeastIds.TryParse(r.Id, out MythicBeastId beast) &&
                    MythicBeastIds.TryParsePlanet(r.PlanetId, out StoryPlanetId planet))
                {
                    roamers.Add(new RoamingMythicState(beast, planet, r.RegionIndex, r.HpPermille, r.StatusAilmentId));
                }
            }

            IReadOnlyList<string> savedTrials = save.CompletedTrialsSnapshot();
            IEnumerable<string> mergedTrials = savedTrials;
            if (_outcome != null && _outcome.CompletedTrials.Count > 0)
            {
                var set = new HashSet<string>(savedTrials, StringComparer.Ordinal);
                foreach (string t in _outcome.CompletedTrials) set.Add(t);
                mergedTrials = set;
            }
            int trialCount = mergedTrials is ICollection<string> c ? c.Count : savedTrials.Count;

            return new StoryProgressSnapshot(
                save.TutorialDone,
                save.FoodQuestDone,
                save.MigratoryReturnDone,
                save.CradleFriendDuelDone,
                save.WeaponQuestDone,
                save.ArmorQuestDone,
                save.RivalQuestDone,
                save.NgPlusUnlocked,
                trialCount,
                firstPolar,
                save.DefeatedGatekeepersSnapshot(),
                save.CompletedStoryEventsSnapshot(),
                save.CapturedMythicsSnapshot(),
                roamers,
                mergedTrials,
                save.CompletedSideQuestsSnapshot(),
                save.TrackedQuestId);
        }

        private void SyncDiscoveredSettlementsFromSave()
        {
            if (!_setup.IsLobbyPlanet || _layout == null)
            {
                return;
            }

            LobbySave save = _setup.Services?.Save;
            if (save == null)
            {
                return;
            }

            IReadOnlyList<int> defeated = save.DefeatedGatekeepersSnapshot();
            for (int i = 0; i < defeated.Count; i++)
            {
                int idx = defeated[i];
                if (idx >= 0 && idx < _layout.Settlements.Count)
                {
                    _discoveredSettlements.Add(idx);
                }
            }
        }

        private string ResolveStoryText(string key, string placeholder)
        {
            if (_copy != null && !string.IsNullOrEmpty(key))
            {
                string localized = _copy.Ui(key);
                if (localized != key)
                {
                    return localized;
                }
            }

            return placeholder ?? string.Empty;
        }

        private string StoryFriendDisplayName()
        {
            string id = _setup.Services?.Save?.FriendId ?? _setup.FriendId;
            return string.IsNullOrEmpty(id) ? "好友" : BeginnerQuestRules.CharacterDisplayName(id);
        }

        private string StoryRivalDisplayName()
        {
            string id = _setup.Services?.Save?.RivalId ?? _setup.RivalId;
            return string.IsNullOrEmpty(id) ? "宿敵" : BeginnerQuestRules.CharacterDisplayName(id);
        }

        private bool TryTriggerPolarMythicPreTrial(string terrainId)
        {
            if (!_setup.IsLobbyPlanet)
            {
                return false;
            }

            int settlementIndex = LobbyPlanet.HubSettlementIndexForTerrain(terrainId);
            if (settlementIndex != 7 && settlementIndex != 8)
            {
                return false;
            }

            StoryProgressSnapshot snap = BuildStorySnapshot();
            StoryEncounterPlan plan = NgPlusMythicEventRules.EvaluatePolarMythicFullEncounter(
                snap, settlementIndex, StoryFriendDisplayName(), StoryRivalDisplayName());
            if (plan.Kind == StoryEncounterKind.None)
            {
                return false;
            }

            OpenStoryEncounterOverlay(plan);
            return true;
        }

        internal BlackHoleEncounterPlan EvaluateBlackHoleBattleAtSettlement(int settlementIndex)
        {
            if (settlementIndex < 0 || settlementIndex > 8)
            {
                return null;
            }

            return BlackHoleMainStoryArcRules.EvaluateCoreBattleAtSettlement(
                BuildStorySnapshot(), settlementIndex, StoryFriendDisplayName(), StoryRivalDisplayName());
        }

        internal void OpenBlackHoleEncounterOverlay(BlackHoleEncounterPlan plan, Action onPrepareFirst = null)
        {
            if (plan == null)
            {
                return;
            }

            string title = ResolveStoryText(plan.LocationKey, plan.LocationFallback);
            string subtitle = plan.IsTwoVsTwoWithFriend
                ? "黑洞黨主線核心戰（與摯友 2 vs 2 並肩作戰，開戰前全隊自動回復）"
                : "黑洞黨主線核心戰（開戰前全隊自動回復）";
            if (_setup.VillainPresentation != null)
            {
                var battleLeaders = new List<BlackHoleLeaderPresentationEntry>(2);
                _setup.VillainPresentation.GetLeadersForBattle(plan.BattleId, battleLeaders);
                if (battleLeaders.Count > 0)
                {
                    PrewarmBlackHoleLeaderAssets(battleLeaders);
                    if (!plan.IsChairmanDisguisedAsInformant)
                    {
                        var names = new List<string>(battleLeaders.Count);
                        for (int i = 0; i < battleLeaders.Count; i++)
                        {
                            names.Add(battleLeaders[i].displayName);
                        }

                        subtitle = $"{subtitle} · {string.Join(" & ", names)}";
                    }
                }
            }

            string fightLabel = plan.Choices.Count > 0
                ? ResolveStoryText(plan.Choices[0].TextKey, plan.Choices[0].PlaceholderLabel)
                : "現在應戰";
            string prepLabel = plan.Choices.Count > 1
                ? ResolveStoryText(plan.Choices[1].TextKey, plan.Choices[1].PlaceholderLabel)
                : "先去整裝";

            void AddBattleChoices()
            {
                _serviceOverlay.AddChoiceDialog(
                    "主線對決",
                    "開戰前會自動替全隊回復至滿血；亦可選擇先整裝整備。",
                    null,
                    (fightLabel, () =>
                    {
                        CloseServiceOverlay();
                        RestoreAllPartyVitals();
                        CompleteBlackHoleBattle(plan);
                    }, true, true),
                    (prepLabel, () =>
                    {
                        CloseServiceOverlay();
                        onPrepareFirst?.Invoke();
                        Toast("已保留整備時間，準備好隨時再上前觸發主線對決。");
                    }, true, false));
            }

            StoryScriptDef linkedScript = StoryScriptRuntime.Catalog?.FindByLegacyEvent(plan.EventId);
            if (linkedScript != null)
            {
                OpenStoryScriptOverlay(linkedScript, persistFlagsOnFinish: false, customFinishChoices: _ => AddBattleChoices());
                return;
            }

            OpenServiceOverlay();
            _serviceOverlay.Show(title, subtitle);

            for (int i = 0; i < plan.Dialogue.Count; i++)
            {
                StoryDialogueLine line = plan.Dialogue[i];
                Texture2D speakerPortrait = ResolveStorySpeakerPortrait(line.Speaker);
                _serviceOverlay.AddDialogueBox(line.Speaker, ResolveStoryText(line.TextKey, line.PlaceholderText), speakerPortrait);
            }

            AddBattleChoices();
            _serviceOverlay.AddFooterButton(_copy.Ui("ui.journal.close"), CloseServiceOverlay, false);
        }

        internal bool CompleteBlackHoleBattle(BlackHoleEncounterPlan plan)
        {
            LobbySave save = _setup.Services?.Save;
            if (save == null || plan == null)
            {
                return false;
            }

            LobbySave candidate = save.Clone();
            StoryFlagLedger.RecordEvent(candidate, plan.EventId);
            bool unlockedNgPlusNow = false;
            if (plan.BattleId == BlackHoleCoreBattleId.SingularityPalace_Phase3_ChessboardFinale)
            {
                if (!candidate.NgPlusUnlocked)
                {
                    unlockedNgPlusNow = true;
                }
                candidate.CompleteRivalQuest();
                StoryFlagLedger.RecordEvent(candidate, "rival_finale");
            }

            if (!_setup.Services.CommitSave(candidate, out _))
            {
                return false;
            }

            RebuildActiveUtilities();
            InvalidateNavigationCache();
            SyncSingularityDomeBarriers();
            SyncStoryStrongholdsVisualState();
            SyncSilentCanopyState(immediate: false);

            if (unlockedNgPlusNow)
            {
                TryShowNgPlusUnlockTransition();
            }
            else
            {
                Toast($"已突破主線戰役：{ResolveStoryText(plan.LocationKey, plan.LocationFallback)}！");
            }

            return true;
        }

        private void PrewarmBlackHoleLeaderAssets(List<BlackHoleLeaderPresentationEntry> battleLeaders)
        {
            OnDemandAssetLoader loader = _setup.StreamingLoader;
            if (loader == null || battleLeaders == null)
            {
                return;
            }

            for (int i = 0; i < battleLeaders.Count; i++)
            {
                BlackHoleLeaderPresentationEntry leader = battleLeaders[i];
                if (!string.IsNullOrEmpty(leader.symbolicLineId) &&
                    loader.TryAcquireCreature(leader.symbolicLineId, GameData.CreatureStage.Adult, out _))
                {
                    // Release immediately so the bundle stays warm in LRU cache without pinning memory permanently.
                    loader.ReleaseCreature(leader.symbolicLineId);
                }

                if (leader.pairedMoveIds == null) continue;
                for (int m = 0; m < leader.pairedMoveIds.Length; m++)
                {
                    string moveId = leader.pairedMoveIds[m];
                    if (!string.IsNullOrEmpty(moveId) && loader.TryAcquireMoveVfx(moveId, out _))
                    {
                        loader.ReleaseMoveVfx(moveId);
                    }
                }
            }
        }

        internal bool TryShowNgPlusUnlockTransition()
        {
            LobbySave save = _setup.Services?.Save;
            if (save == null)
            {
                return false;
            }

            StoryProgressSnapshot snap = BuildStorySnapshot();
            List<StoryDialogueLine> lines = NgPlusMythicEventRules.EvaluateNgPlusUnlockTransition(
                snap, StoryFriendDisplayName(), StoryRivalDisplayName());
            if (lines.Count == 0)
            {
                return false;
            }

            LobbySave candidate = save.Clone();
            StoryFlagLedger.RecordEvent(candidate, NgPlusMythicEventRules.EventNgPlusUnlockIntro);
            _setup.Services.CommitSave(candidate, out _);

            StoryScriptDef introScript = StoryScriptRuntime.Catalog?.FindByLegacyEvent(NgPlusMythicEventRules.EventNgPlusUnlockIntro);
            if (introScript != null)
            {
                OpenStoryScriptOverlay(introScript, finishButtonLabel: "踏上新星海");
                return true;
            }

            OpenServiceOverlay();
            _serviceOverlay.Show("二周目解鎖 · 靜默天幕散去", "已開放超巨星航道、另一極點神獸與星球家園系統！");
            for (int i = 0; i < lines.Count; i++)
            {
                StoryDialogueLine line = lines[i];
                _serviceOverlay.AddDialogueBox(line.Speaker, ResolveStoryText(line.TextKey, line.PlaceholderText),
                    ResolveStorySpeakerPortrait(line.Speaker));
            }
            _serviceOverlay.AddFooterButton("踏上新星海", CloseServiceOverlay, true);
            return true;
        }

        internal bool CompleteFoodQuestStory()
        {
            LobbySave save = _setup.Services?.Save;
            if (save == null) return false;
            LobbySave candidate = save.Clone();
            candidate.CompleteFoodQuest();
            StoryFlagLedger.RecordEvent(candidate, "main_food_quest");
            if (!_setup.Services.CommitSave(candidate, out _)) return false;
            RebuildActiveUtilities();
            InvalidateNavigationCache();
            Toast("完成 #2 部落食物系列主線！已解鎖矮行星、聚落間傳送（M 球面星圖）與料理採集生活技。");
            return true;
        }

        internal bool CompleteMigratoryReturnStory()
        {
            LobbySave save = _setup.Services?.Save;
            if (save == null) return false;
            LobbySave candidate = save.Clone();
            candidate.CompleteMigratoryReturn();
            StoryFlagLedger.RecordEvent(candidate, "main_migratory_return");
            if (!_setup.Services.CommitSave(candidate, out _)) return false;
            RebuildActiveUtilities();
            InvalidateNavigationCache();
            Toast("完成 #4 小鎮候鳥歸途主線！已升級為野外隨時回城＋跨天體往返搖籃星（M 球面星圖）。");
            return true;
        }

        internal bool CompleteWeaponQuestStory()
        {
            LobbySave save = _setup.Services?.Save;
            if (save == null) return false;
            LobbySave candidate = save.Clone();
            candidate.CompleteWeaponQuest();
            StoryFlagLedger.RecordEvent(candidate, "main_weapon_quest");
            if (!_setup.Services.CommitSave(candidate, out _)) return false;
            RebuildActiveUtilities();
            InvalidateNavigationCache();
            Toast("完成 #5 城邦武器製造主線！已解鎖雷煉鍛造生活技。");
            return true;
        }

        internal bool CompleteArmorQuestStory()
        {
            LobbySave save = _setup.Services?.Save;
            if (save == null) return false;
            LobbySave candidate = save.Clone();
            candidate.CompleteArmorQuest();
            StoryFlagLedger.RecordEvent(candidate, "main_armor_quest");
            if (!_setup.Services.CommitSave(candidate, out _)) return false;
            RebuildActiveUtilities();
            InvalidateNavigationCache();
            Toast("完成 #6 小鎮防具製造主線！已解鎖影織與光裁生活技。");
            return true;
        }

        internal void OpenStoryEncounterOverlay(StoryEncounterPlan plan, Action onPrepareFirst = null)
        {
            if (plan == null || plan.Kind == StoryEncounterKind.None)
            {
                return;
            }

            string fightLabel = plan.Choices.Count > 0
                ? ResolveStoryText(plan.Choices[0].TextKey, plan.Choices[0].PlaceholderLabel)
                : "現在應戰";
            string prepLabel = plan.Choices.Count > 1
                ? ResolveStoryText(plan.Choices[1].TextKey, plan.Choices[1].PlaceholderLabel)
                : "先去整裝";

            void AddEncounterChoices()
            {
                _serviceOverlay.AddChoiceDialog(
                    "劇情抉擇",
                    plan.HealsTeamBeforeBattle
                        ? "開戰前會自動替全隊回復至滿血；亦可選擇先整裝整備。"
                        : "請選擇是否立即進入劇情對戰。",
                    null,
                    (fightLabel, () =>
                    {
                        CloseServiceOverlay();
                        ExecuteStoryEncounterFight(plan);
                    }, true, true),
                    (prepLabel, () =>
                    {
                        CloseServiceOverlay();
                        onPrepareFirst?.Invoke();
                        Toast("已保留整備時間，準備好隨時再上前觸發劇情。");
                    }, true, false));
            }

            StoryScriptDef linkedScript = StoryScriptRuntime.Catalog?.FindByLegacyEvent(plan.EventId);
            if (linkedScript != null)
            {
                OpenStoryScriptOverlay(linkedScript, persistFlagsOnFinish: false, customFinishChoices: _ => AddEncounterChoices());
                return;
            }

            OpenServiceOverlay();
            string title = ResolveStoryText(plan.PreviewKey, plan.PreviewPlaceholder);
            _serviceOverlay.Show(title, "請選擇是否立即進入劇情對戰或先去整裝。");

            for (int i = 0; i < plan.Dialogue.Count; i++)
            {
                StoryDialogueLine line = plan.Dialogue[i];
                Texture2D speakerPortrait = ResolveStorySpeakerPortrait(line.Speaker);
                _serviceOverlay.AddDialogueBox(line.Speaker, ResolveStoryText(line.TextKey, line.PlaceholderText), speakerPortrait);
            }

            AddEncounterChoices();
            _serviceOverlay.AddFooterButton(_copy.Ui("ui.journal.close"), CloseServiceOverlay, false);
        }

        private Texture2D ResolveStorySpeakerPortrait(string speaker)
        {
            if (string.IsNullOrEmpty(speaker)) return null;
            foreach (string cid in BeginnerQuestRules.CharacterRing)
            {
                if (speaker.Contains(BeginnerQuestRules.CharacterDisplayName(cid), StringComparison.Ordinal))
                {
                    return Thumbnails()?.GetCharacter(cid);
                }
            }
            return null;
        }

        private void ExecuteStoryEncounterFight(StoryEncounterPlan plan)
        {
            if (plan.HealsTeamBeforeBattle)
            {
                RestoreAllPartyVitals();
            }

            switch (plan.Kind)
            {
                case StoryEncounterKind.FriendWelcome:
                case StoryEncounterKind.RivalOutpost:
                    for (int i = 0; i < _lobbyGatekeepers.Count; i++)
                    {
                        if (_lobbyGatekeepers[i].SettlementIndex == plan.SettlementIndex)
                        {
                            StartGatekeeperBattle(_lobbyGatekeepers[i]);
                            return;
                        }
                    }
                    break;
                case StoryEncounterKind.PolarMythic:
                    if (plan.PrimaryMythic.HasValue)
                    {
                        CompletePolarMythicBattle(plan.PrimaryMythic.Value);
                    }
                    break;
                case StoryEncounterKind.CradleFriendDuel:
                    CompleteCradleFriendDuel();
                    break;
                case StoryEncounterKind.RivalFinale:
                    CompleteRivalFinale();
                    break;
                case StoryEncounterKind.ArtOfWar:
                    CompleteArtOfWarCapture();
                    break;
            }
        }

        internal void CompletePolarMythicBattle(MythicBeastId polarBeast)
        {
            LobbySave save = _setup.Services?.Save;
            if (save == null)
            {
                return;
            }

            LobbySave candidate = save.Clone();
            string polarId = MythicBeastIds.ToId(polarBeast);
            if (string.IsNullOrEmpty(candidate.FirstLoopPolarMythic))
            {
                candidate.SetFirstLoopPolarMythic(polarId);
            }

            candidate.RecordMythicCaptured(polarId);
            StoryFlagLedger.RecordEvent(candidate, polarBeast == MythicBeastId.Thunder
                ? "polar_mythic_thunder"
                : "polar_mythic_shadow");

            int motherCount = _setup.IsLobbyPlanet && _plan != null ? _plan.Regions.Count : DefaultMotherRegionCount;
            int cradleCount = IsOverworldCradle && _plan != null ? _plan.Regions.Count : DefaultCradleRegionCount;
            List<RoamingMythicState> released = MythicStoryRules.CreateReleasedRoamers(
                polarBeast, _setup.Seed, motherCount, cradleCount);
            for (int i = 0; i < released.Count; i++)
            {
                RoamingMythicState r = released[i];
                string rid = MythicBeastIds.ToId(r.Beast);
                if (!candidate.HasCapturedMythic(rid))
                {
                    candidate.UpsertRoamingMythic(new LobbySave.RoamingMythicSaveEntry(
                        rid,
                        MythicBeastIds.PlanetToId(r.Planet),
                        r.RegionIndex,
                        r.HpPermille,
                        r.StatusAilmentId));
                }
            }

            SyncHomesteadStorySlots(candidate);
            _setup.Services.CommitSave(candidate, out _);
            InvalidateNavigationCache();
            IReadOnlyList<MythicBeastId> pair = MythicStoryRules.RoamingPairForPolarMythic(polarBeast);
            Toast($"收服 {MythicDisplayName(polarBeast)}！同隊的 {MythicDisplayName(pair[0])} 與 {MythicDisplayName(pair[1])} 已於母星／搖籃星展開隨機移動！");
        }

        private void SyncHomesteadStorySlots(LobbySave candidate)
        {
            if (candidate == null || !candidate.NgPlusUnlocked)
            {
                return;
            }

            var snap = new StoryProgressSnapshot(
                candidate.TutorialDone,
                candidate.FoodQuestDone,
                candidate.MigratoryReturnDone,
                candidate.CradleFriendDuelDone,
                candidate.WeaponQuestDone,
                candidate.ArmorQuestDone,
                candidate.RivalQuestDone,
                candidate.NgPlusUnlocked,
                candidate.CompletedTrialsSnapshot().Count,
                null,
                null,
                candidate.CompletedStoryEventsSnapshot(),
                candidate.CapturedMythicsSnapshot());
            int slots = NgPlusMythicEventRules.EvaluateUnlockedHomesteadSlots(snap);
            if (slots >= 2) candidate.SetHomesteadSlotUnlocked(2, true);
            if (slots >= 3) candidate.SetHomesteadSlotUnlocked(3, true);
        }

        internal void CompleteCradleFriendDuel()
        {
            LobbySave save = _setup.Services?.Save;
            if (save == null)
            {
                return;
            }

            LobbySave candidate = save.Clone();
            candidate.CompleteCradleFriendDuel();
            StoryFlagLedger.RecordEvent(candidate, "cradle_friend_duel");
            _setup.Services.CommitSave(candidate, out _);
            InvalidateNavigationCache();
            Toast("完成搖籃星好友正式對戰！");
        }

        internal void CompleteRivalFinale()
        {
            LobbySave save = _setup.Services?.Save;
            if (save == null)
            {
                return;
            }

            LobbySave candidate = save.Clone();
            candidate.CompleteRivalQuest();
            StoryFlagLedger.RecordEvent(candidate, "rival_finale");
            _setup.Services.CommitSave(candidate, out _);
            InvalidateNavigationCache();
            SyncSingularityDomeBarriers();
            SyncStoryStrongholdsVisualState();
            SyncSilentCanopyState(immediate: false);
            if (!TryShowNgPlusUnlockTransition())
            {
                Toast("宿敵終戰勝利！已解鎖二周目（另一極點神獸已開放觸發）。");
            }
        }

        internal void CompleteArtOfWarCapture()
        {
            LobbySave save = _setup.Services?.Save;
            if (save == null)
            {
                return;
            }

            LobbySave candidate = save.Clone();
            candidate.RecordMythicCaptured(MythicBeastIds.ToId(MythicBeastId.ArtOfWar));
            StoryFlagLedger.RecordEvent(candidate, "mythic_art_of_war");
            SyncHomesteadStorySlots(candidate);
            _setup.Services.CommitSave(candidate, out _);
            InvalidateNavigationCache();
            Toast("已捕捉第 7 隻神獸「孫子兵法」！");
        }

        internal List<RoamingMythicState> GetRoamingMythicsInCurrentRegion()
        {
            if ((!_setup.IsLobbyPlanet && !IsOverworldCradle) || _region < 0)
            {
                return new List<RoamingMythicState>();
            }

            StoryProgressSnapshot snap = BuildStorySnapshot();
            if (snap.RoamingMythics.Count == 0)
            {
                return new List<RoamingMythicState>();
            }

            StoryPlanetId here = IsOverworldCradle ? StoryPlanetId.CradleMoon : StoryPlanetId.MotherPlanet;
            return MythicStoryRules.FindRoamingInRegion(snap.RoamingMythics, here, _region);
        }

        internal bool TryTriggerRoamingMythicEncounter(MythicBeastId? targetBeast = null)
        {
            List<RoamingMythicState> nearby = GetRoamingMythicsInCurrentRegion();
            if (nearby.Count == 0)
            {
                return false;
            }

            RoamingMythicState chosen = nearby[0];
            if (targetBeast.HasValue)
            {
                bool matched = false;
                for (int i = 0; i < nearby.Count; i++)
                {
                    if (nearby[i].Beast == targetBeast.Value)
                    {
                        chosen = nearby[i];
                        matched = true;
                        break;
                    }
                }
                if (!matched) return false;
            }

            OpenServiceOverlay();
            string ailment = string.IsNullOrEmpty(chosen.StatusAilmentId) ? "健康" : chosen.StatusAilmentId;
            _serviceOverlay.Show(
                $"漫遊神獸遭遇：{MythicDisplayName(chosen.Beast)}",
                $"目前 HP：{chosen.HpPermille / 10f:0.0}% · 狀態：{ailment}（金銀制：逃逸後保留殘血與異常）");
            _serviceOverlay.AddDialogueBox(
                MythicDisplayName(chosen.Beast),
                $"（{MythicDisplayName(chosen.Beast)} 察覺到旅人的氣息，在原地短暫駐足，隨時可能化作流光跨區遠去！）");
            MythicBeastId beast = chosen.Beast;
            int currentHp = chosen.HpPermille;
            _serviceOverlay.AddChoiceDialog(
                "漫遊神獸對峙",
                "可趁隙壓低體力與施加異常，或把握機會投擲器皿收服。",
                null,
                ("全力收服", () =>
                {
                    CloseServiceOverlay();
                    ResolveRoamingMythicEncounter(beast, 1, chosen.StatusAilmentId, captured: true);
                }, true, true),
                ("交手削血（神獸逃逸跨區）", () =>
                {
                    CloseServiceOverlay();
                    int nextHp = Math.Max(1, currentHp - 350);
                    ResolveRoamingMythicEncounter(beast, nextHp, "paralyze", captured: false);
                }, true, false));
            _serviceOverlay.AddFooterButton(_copy.Ui("ui.journal.close"), CloseServiceOverlay, false);
            return true;
        }

        internal bool ResolveRoamingMythicEncounter(
            MythicBeastId beast,
            int remainingHpPermille,
            string statusAilmentId,
            bool captured)
        {
            LobbySave save = _setup.Services?.Save;
            if (save == null)
            {
                return false;
            }

            StoryProgressSnapshot snap = BuildStorySnapshot();
            RoamingMythicState? existing = null;
            for (int i = 0; i < snap.RoamingMythics.Count; i++)
            {
                if (snap.RoamingMythics[i].Beast == beast)
                {
                    existing = snap.RoamingMythics[i];
                    break;
                }
            }

            if (!existing.HasValue)
            {
                return false;
            }

            LobbySave candidate = save.Clone();
            string beastId = MythicBeastIds.ToId(beast);
            if (captured)
            {
                candidate.RecordMythicCaptured(beastId);
                candidate.RemoveRoamingMythic(beastId);
                SyncHomesteadStorySlots(candidate);
                if (!_setup.Services.CommitSave(candidate, out _))
                {
                    return false;
                }

                InvalidateNavigationCache();
                if (MythicStoryRules.CanTriggerArtOfWar(BuildStorySnapshot()))
                {
                    Toast($"成功收服漫遊神獸【{MythicDisplayName(beast)}】！六神獸齊聚，第 7 隻神獸「孫子兵法」已現身！");
                }
                else
                {
                    Toast($"成功收服漫遊神獸【{MythicDisplayName(beast)}】！");
                }
                return true;
            }

            int clampedHp = Math.Max(1, Math.Min(1000, remainingHpPermille));
            int motherCount = _setup.IsLobbyPlanet && _plan != null ? _plan.Regions.Count : DefaultMotherRegionCount;
            int cradleCount = IsOverworldCradle && _plan != null ? _plan.Regions.Count : DefaultCradleRegionCount;
            _roamingStepCounter++;
            RoamingMythicState fled = MythicStoryRules.ApplyFleeOutcome(
                existing.Value, clampedHp, statusAilmentId, _setup.Seed, _roamingStepCounter, motherCount, cradleCount);

            candidate.UpsertRoamingMythic(new LobbySave.RoamingMythicSaveEntry(
                beastId,
                MythicBeastIds.PlanetToId(fled.Planet),
                fled.RegionIndex,
                fled.HpPermille,
                fled.StatusAilmentId));
            if (!_setup.Services.CommitSave(candidate, out _))
            {
                return false;
            }

            InvalidateNavigationCache();
            string nextPlanet = fled.Planet == StoryPlanetId.CradleMoon ? "搖籃星" : "母星球";
            Toast($"【{MythicDisplayName(beast)}】逃往 {nextPlanet} 區域 #{fled.RegionIndex + 1}（殘血 {fled.HpPermille / 10f:0.0}%）！");
            return true;
        }

        internal void StepRoamingMythics()
        {
            LobbySave save = _setup.Services?.Save;
            if (save == null)
            {
                return;
            }

            IReadOnlyList<LobbySave.RoamingMythicSaveEntry> current = save.RoamingMythicsSnapshot();
            if (current.Count == 0)
            {
                return;
            }

            StoryProgressSnapshot snap = BuildStorySnapshot();
            if (snap.RoamingMythics.Count == 0)
            {
                return;
            }

            int motherCount = _setup.IsLobbyPlanet && _plan != null ? _plan.Regions.Count : DefaultMotherRegionCount;
            int cradleCount = IsOverworldCradle && _plan != null ? _plan.Regions.Count : DefaultCradleRegionCount;
            _roamingStepCounter++;

            List<RoamingMythicState> moved = MythicStoryRules.AdvanceRoaming(
                snap.RoamingMythics, _setup.Seed, _roamingStepCounter, motherCount, cradleCount);

            LobbySave candidate = save.Clone();
            for (int i = 0; i < moved.Count; i++)
            {
                RoamingMythicState r = moved[i];
                candidate.UpsertRoamingMythic(new LobbySave.RoamingMythicSaveEntry(
                    MythicBeastIds.ToId(r.Beast),
                    MythicBeastIds.PlanetToId(r.Planet),
                    r.RegionIndex,
                    r.HpPermille,
                    r.StatusAilmentId));
            }
            _setup.Services.CommitSave(candidate, out _);
            InvalidateNavigationCache();

            if ((_setup.IsLobbyPlanet || IsOverworldCradle) && _region >= 0)
            {
                StoryPlanetId here = IsOverworldCradle ? StoryPlanetId.CradleMoon : StoryPlanetId.MotherPlanet;
                List<RoamingMythicState> nearby = MythicStoryRules.FindRoamingInRegion(moved, here, _region);
                if (nearby.Count > 0)
                {
                    Toast($"感應到漫遊神獸【{MythicDisplayName(nearby[0].Beast)}】正在目前區域出沒！");
                }
            }
        }

        private static string MythicDisplayName(MythicBeastId beast) => beast switch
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
