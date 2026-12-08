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
            StoryEncounterPlan plan = MythicStoryRules.EvaluatePolarMythicTrigger(
                settlementIndex, snap, StoryFriendDisplayName(), StoryRivalDisplayName());
            if (plan.Kind == StoryEncounterKind.None)
            {
                return false;
            }

            OpenStoryEncounterOverlay(plan);
            return true;
        }

        internal void OpenStoryEncounterOverlay(StoryEncounterPlan plan, Action onPrepareFirst = null)
        {
            if (plan == null || plan.Kind == StoryEncounterKind.None)
            {
                return;
            }

            OpenServiceOverlay();
            string title = ResolveStoryText(plan.PreviewKey, plan.PreviewPlaceholder);
            _serviceOverlay.Show(title, "劇情台詞與世界觀細部文案待補（目前顯示佔位文案）");

            for (int i = 0; i < plan.Dialogue.Count; i++)
            {
                StoryDialogueLine line = plan.Dialogue[i];
                Texture2D speakerPortrait = ResolveStorySpeakerPortrait(line.Speaker);
                _serviceOverlay.AddDialogueBox(line.Speaker, ResolveStoryText(line.TextKey, line.PlaceholderText), speakerPortrait);
            }

            string fightLabel = plan.Choices.Count > 0
                ? ResolveStoryText(plan.Choices[0].TextKey, plan.Choices[0].PlaceholderLabel)
                : "現在應戰";
            string prepLabel = plan.Choices.Count > 1
                ? ResolveStoryText(plan.Choices[1].TextKey, plan.Choices[1].PlaceholderLabel)
                : "先去整裝";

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
            _serviceOverlay.AddFooterButton(_copy.Ui("ui.journal.close"), CloseServiceOverlay, false);
        }

        private Texture2D ResolveStorySpeakerPortrait(string speaker)
        {
            if (string.IsNullOrEmpty(speaker)) return null;
            foreach (string cid in BeginnerQuestRules.CharacterRing)
            {
                if (speaker.Contains(BeginnerQuestRules.CharacterDisplayName(cid), StringComparison.Ordinal))
                {
                    return Thumbnails().GetCharacter(cid);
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
            candidate.RecordStoryEvent(polarBeast == MythicBeastId.Thunder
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

            _setup.Services.CommitSave(candidate, out _);
            InvalidateNavigationCache();
            IReadOnlyList<MythicBeastId> pair = MythicStoryRules.RoamingPairForPolarMythic(polarBeast);
            Toast($"收服 {MythicDisplayName(polarBeast)}！同隊的 {MythicDisplayName(pair[0])} 與 {MythicDisplayName(pair[1])} 已於母星／搖籃星展開隨機移動！");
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
            candidate.RecordStoryEvent("cradle_friend_duel");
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
            candidate.RecordStoryEvent("rival_finale");
            _setup.Services.CommitSave(candidate, out _);
            InvalidateNavigationCache();
            Toast("宿敵終戰勝利！已解鎖二周目（另一極點神獸已開放觸發）。");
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
            candidate.RecordStoryEvent("mythic_art_of_war");
            _setup.Services.CommitSave(candidate, out _);
            InvalidateNavigationCache();
            Toast("已捕捉第 7 隻神獸「孫子兵法」！");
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
