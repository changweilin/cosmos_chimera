using System;
using System.Collections.Generic;
using Cosmimera.Core;
using Cosmimera.Creatures;
using Cosmimera.Codex;
using Cosmimera.Food;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.Save;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class DemoGame
    {
        private AdventurePanel _journal;
        private CodexPanel _codex;
        private QuestJournalView _questJournal;
        private SystemSettingsPanel _systemSettingsPanel;
        private int _partnerMain;

        /// <summary>Persists the first successful conversation with a named encyclopedia character.</summary>
        /// <remarks>Pre: characterId is a mapped character; game initialized. Post: basic knowledge survives restart. Side effects: transactional save I/O; throws on write failure.</remarks>
        public void RecordCharacterDialogue(string characterId) => RecordCharacterKnowledge(characterId, CodexEvent.Dialogue);

        /// <summary>Persists completion of a named character's quest.</summary>
        /// <remarks>Pre: characterId mapped; quest successfully completed. Post: full knowledge survives restart. Side effects: transactional save I/O; throws on write failure.</remarks>
        public void RecordCharacterQuest(string characterId) => RecordCharacterKnowledge(characterId, CodexEvent.CharacterQuest);

        private void RecordCharacterKnowledge(string characterId, CodexEvent trigger)
        {
            Core.Contracts.Contract.Requires(!string.IsNullOrEmpty(characterId) &&
                new EncyclopediaCatalog().Find(CodexKind.Character, characterId) != null, "character must exist in the encyclopedia");
            var candidate = _save.Clone();
            if (!candidate.Codex.Record(trigger, characterId)) return;
            candidate.Write(_savePath);
            _save = candidate;
        }

        private void OpenJournal() => OpenJournalAt(AdventurePanel.Page.Partners);

        private void OpenJournalAt(AdventurePanel.Page initialPage)
        {
            foreach (OwnedCreature creature in _save.Owned)
                if (_database.TryGet(creature.SpeciesId, out CreatureDef definition))
                    EncyclopediaCatalog.RecordOwned(_save.Codex, definition);
            _journal = new AdventurePanel(_copy, initialPage);
            _codex = new CodexPanel(_database, _copy, IsOwnedSpecies, _portraits, _save.Codex,
                FoodCatalog.CreateDefault(), _save.IsRecipeDiscovered, LiveThumbnails);
            _partnerMain = _save.Party.Count > 0 ? _save.Party[0] : 0;
        }

        private void CloseJournal()
        {
            _systemSettingsPanel?.Dispose();
            _paperdollPreview?.Dispose();
            _paperdollPreview = null;
            _pendingEnchantOffer = null;
            _journal?.Dispose();
            _journal = null;
            if (_screen == Screen.Results)
            {
                ShowResultsOverlay();
            }
        }

        private bool IsOwnedSpecies(string species)
        {
            foreach (OwnedCreature creature in _save.Owned)
                if (creature.SpeciesId == species) return true;
            return false;
        }

        private bool IsSub(int id)
        {
            foreach (PartnerPair pair in _save.Partners)
                if (pair.SubInstanceId == id) return true;
            return false;
        }

        private int UnlockedPartnerSlots()
        {
            int trials = _save.CompletedTrialsSnapshot().Count;
            PlanetSize byTrials = StarSelectRules.MaxUnlockedSize(_save.TutorialDone, trials);
            PlanetSize byStory = StarSelectRules.MaxUnlockedSize(
                _save.TutorialDone, _save.FoodQuestDone, trials, _save.MigratoryReturnDone, _save.RivalQuestDone);
            PlanetSize maxUnlocked = (int)byStory > (int)byTrials ? byStory : byTrials;
            return StarSelectRules.UnlockedPartnerSlots(_save.TutorialDone, maxUnlocked);
        }

        private bool TryBuildPartners(out PartnerLoadout loadout)
        {
            loadout = new PartnerLoadout(_save.Party, UnlockedPartnerSlots());
            var graph = new GameDatabaseRelationGraph(_database);
            var species = new GameDatabaseSpeciesLookup(_database);
            bool valid = true;
            foreach (int id in _save.Party)
                if (!_database.TryGet(_save.Get(id).SpeciesId, out CreatureDef _)) valid = false;
            foreach (PartnerPair pair in _save.Partners)
            {
                OwnedCreature main = _save.Get(pair.MainInstanceId);
                OwnedCreature sub = _save.Get(pair.SubInstanceId);
                if (!_database.TryGet(main.SpeciesId, out CreatureDef _) || !_database.TryGet(sub.SpeciesId, out CreatureDef _))
                { valid = false; continue; }
                valid &= loadout.TryAssign(main, sub, graph, species) == PartnerResult.Ok;
            }
            return valid;
        }

        private void DrawJournal(AdventurePanel ui)
        {
            switch (ui.Current)
            {
                case AdventurePanel.Page.Partners:
                    DrawPartnersInMenu(ui, allowEdit: true, onPartyChanged: null);
                    break;
                case AdventurePanel.Page.Codex: _codex.Draw(ui); break;
                case AdventurePanel.Page.Quests:
                    DrawQuestsInMenu(ui);
                    break;
                case AdventurePanel.Page.Items:
                    ui.Heading(_copy.Ui("ui.journal.tab.Items"));
                    DrawMaterialsInMenu(ui);
                    DrawFoodPantryAndBento(ui);
                    CraftJournal.DrawStock(ui, _copy, _save.CraftStock, CraftCatalog, LiveThumbnails);
                    DrawEquipment(ui);
                    ui.Label(_copy.Ui("ui.journal.run_items"));
                    break;
                case AdventurePanel.Page.Skills:
                    ui.Heading(_copy.Ui("ui.journal.tab.Skills"));
                    var mains = new List<OwnedCreature>();
                    var subs = new List<OwnedCreature>();
                    foreach (int id in _save.Party) mains.Add(_save.Get(id));
                    if (TryBuildPartners(out PartnerLoadout _))
                        foreach (PartnerPair pair in _save.Partners) subs.Add(_save.Get(pair.SubInstanceId));
                    var rawUtilities = FieldUtilityRules.CollectTeamUtilities(mains, subs, new GameDatabaseSpeciesLookup(_database));
                    StoryProgressSnapshot lobbySnap = BuildLobbyStorySnapshot();
                    bool hasHomestead = _save.Homesteads.Count > 0;
                    foreach (FieldUtility utility in rawUtilities)
                    {
                        if (FieldUtilityUnlockRules.IsUnlocked(utility, lobbySnap, hasHomestead))
                        {
                            string tag = FieldUtilityUnlockRules.IsEnhanced(utility, lobbySnap) ? "[強化] " : string.Empty;
                            ui.Label(tag + _copy.Ui("utility." + utility) + " · " + _copy.Ui("utility.desc." + utility));
                        }
                        else
                        {
                            ui.Label($"[未解鎖] {_copy.Ui("utility." + utility)} · {FieldUtilityUnlockRules.UnlockRequirementLabel(utility)}");
                        }
                    }
                    ui.Label("配方製作請前往主世界各聚落尋找「工匠師傅」NPC。");
                    ui.Label(_copy.Ui("ui.journal.run_skills"));
                    break;
                case AdventurePanel.Page.System:
                    DrawSystemMenuPage(ui);
                    break;
            }
        }

        private void DrawFoodPantryAndBento(AdventurePanel ui)
        {
            IReadOnlyList<FoodStack> pantry = _save.FoodPantrySnapshot();
            ui.Heading($"食材倉庫（常駐：{pantry.Count} 項）");
            if (pantry.Count == 0)
            {
                ui.Label("· " + _copy.Ui("ui.journal.empty"));
            }
            else
            {
                for (int i = 0; i < pantry.Count; i++)
                {
                    ui.Label($"· {_copy.Ui(pantry[i].Id)} ×{pantry[i].Quantity}");
                }
            }

            IReadOnlyList<FoodStack> bento = _save.BentoBoxSnapshot();
            int total = _save.BentoBoxTotalCount();
            ui.Heading($"出戰便當（{total}/{FoodPantryRules.MaxBentoCarryCount} 份）");
            if (bento.Count == 0)
            {
                ui.Label("· " + _copy.Ui("ui.journal.empty"));
                return;
            }

            for (int i = 0; i < bento.Count; i++)
            {
                FoodStack stack = bento[i];
                ui.BeginRow();
                ui.Label($"{_copy.Ui(stack.Id)} ×{stack.Quantity}");
                if (ui.Button("取出 1 份"))
                {
                    LobbySave candidate = _save.Clone();
                    if (candidate.TryRemoveFromBentoBox(stack.Id, 1))
                    {
                        CommitLobby(candidate);
                    }
                    ui.EndRow();
                    GUIUtility.ExitGUI();
                }
                ui.EndRow();
            }
        }

        private void DrawMaterialsInMenu(AdventurePanel ui)
        {
            ui.Label(_copy.Ui("ui.lobby.materials"));
            IReadOnlyList<MaterialStack> stock = _save.Materials.Snapshot();
            if (stock.Count == 0)
            {
                ui.Label("· " + _copy.Ui("ui.lobby.materials_empty"));
                return;
            }

            foreach (MaterialStack m in stock)
            {
                ui.BeginVisualCard(LiveThumbnails.GetElementalMaterial(m.Key), _copy.Material(m.Key) + " ×" + m.Qty);
                ui.EndCard();
            }
        }

        private StoryProgressSnapshot BuildLobbyStorySnapshot()
        {
            IReadOnlyList<string> completedTrials = _save.CompletedTrialsSnapshot();
            MythicBeastId? firstPolar = null;
            if (MythicBeastIds.TryParse(_save.FirstLoopPolarMythic, out MythicBeastId parsedPolar) &&
                (parsedPolar == MythicBeastId.Thunder || parsedPolar == MythicBeastId.Shadow))
            {
                firstPolar = parsedPolar;
            }

            IReadOnlyList<LobbySave.RoamingMythicSaveEntry> savedRoamers = _save.RoamingMythicsSnapshot();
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

            return new StoryProgressSnapshot(
                _save.TutorialDone,
                _save.FoodQuestDone,
                _save.MigratoryReturnDone,
                _save.CradleFriendDuelDone,
                _save.WeaponQuestDone,
                _save.ArmorQuestDone,
                _save.RivalQuestDone,
                _save.NgPlusUnlocked,
                completedTrials.Count,
                firstPolar,
                _save.DefeatedGatekeepersSnapshot(),
                _save.CompletedStoryEventsSnapshot(),
                _save.CapturedMythicsSnapshot(),
                roamers,
                completedTrials,
                _save.CompletedSideQuestsSnapshot(),
                _save.TrackedQuestId);
        }

        private void DrawQuestsInMenu(AdventurePanel ui)
        {
            _questJournal ??= new QuestJournalView();
            StoryProgressSnapshot snapshot = BuildLobbyStorySnapshot();
            PlanetSize byTrials = StarSelectRules.MaxUnlockedSize(_save.TutorialDone, snapshot.CompletedTrialsCount);
            PlanetSize byStory = StarSelectRules.MaxUnlockedSize(
                _save.TutorialDone, _save.FoodQuestDone, snapshot.CompletedTrialsCount, _save.MigratoryReturnDone, _save.RivalQuestDone);
            PlanetSize maxUnlocked = (int)byStory > (int)byTrials ? byStory : byTrials;

            string friendName = string.IsNullOrEmpty(_save.FriendId) ? "好友" : BeginnerQuestRules.CharacterDisplayName(_save.FriendId);
            string rivalName = string.IsNullOrEmpty(_save.RivalId) ? "宿敵" : BeginnerQuestRules.CharacterDisplayName(_save.RivalId);

            _questJournal.Draw(
                ui,
                _copy,
                snapshot,
                maxUnlocked,
                friendName,
                rivalName,
                string.Empty,
                questId =>
                {
                    LobbySave candidate = _save.Clone();
                    candidate.SetTrackedQuest(questId);
                    if (CommitLobby(candidate))
                    {
                        ui.Message = string.IsNullOrEmpty(questId) ? "已恢復自動主線導航" : "已更新導航目標！";
                    }
                    else
                    {
                        ui.Message = _copy.Ui("ui.results.save_failed");
                    }
                });
        }

        private void DrawSystemMenuPage(AdventurePanel ui)
        {
            _systemSettingsPanel ??= new SystemSettingsPanel();
            _systemSettingsPanel.Draw(
                ui,
                _copy,
                _settings,
                _actions,
                SaveAndApplySettings,
                onCycleLanguage: () =>
                {
                    CycleLanguage();
                    GUIUtility.ExitGUI();
                },
                onOpenSaveSlots: () =>
                {
                    CloseJournal();
                    OpenSaveSlotsOverlay();
                    GUIUtility.ExitGUI();
                },
                onOpenTitle: () =>
                {
                    CloseJournal();
                    OpenTitleOverlay();
                    GUIUtility.ExitGUI();
                },
                onOpenDevSaves: () =>
                {
                    CloseJournal();
                    OpenDevTestSavesOverlay();
                    GUIUtility.ExitGUI();
                },
                onQuit: () =>
                {
                    Application.Quit();
                    GUIUtility.ExitGUI();
                },
                onOpenAchievements: () =>
                {
                    CloseJournal();
                    OpenAchievementsOverlay();
                    GUIUtility.ExitGUI();
                },
                onExportDiagnostics: () =>
                {
                    bool ok = ExportDiagnosticBundle(out string path, out _);
                    ui.Message = ok ? $"已匯出診斷報告（已脫敏）：{path}" : "診斷報告匯出失敗。";
                    GUIUtility.ExitGUI();
                },
                onOpenCredits: () =>
                {
                    CloseJournal();
                    OpenCreditsAndLicensesOverlay();
                    GUIUtility.ExitGUI();
                });
        }

        internal void DrawPartnersInMenu(
            AdventurePanel ui,
            bool allowEdit,
            Action onPartyChanged,
            FieldLoadoutUiContext context = null)
        {
            FieldLoadoutUiContext previousContext = _fieldLoadoutContext;
            _fieldLoadoutContext = context;
            try
            {
                DrawPartnersInMenuCore(ui, allowEdit, onPartyChanged, context);
            }
            finally
            {
                _fieldLoadoutContext = previousContext;
            }
        }

        private string FormatLiveHpSuffix(int saveId, FieldLoadoutUiContext context)
        {
            if (context?.GetLiveHp == null) return string.Empty;
            (int hp, int maxHp, bool hasLiveHp) = context.GetLiveHp(saveId);
            if (!hasLiveHp || maxHp <= 0) return string.Empty;
            if (hp <= 0)
            {
                return $" · HP 0/{maxHp} [{_copy.Ui("ui.field.fainted_tag")}]";
            }
            return $" · HP {hp}/{maxHp}";
        }

        private void ApplyFieldLoadoutOp(
            AdventurePanel ui,
            LobbySave candidate,
            FieldLoadoutOpResult op,
            Action onPartyChanged)
        {
            if (op != FieldLoadoutOpResult.Ok)
            {
                ui.Message = _copy.Ui("ui.field.refusal." + op);
                return;
            }

            if (CommitLobby(candidate))
            {
                ui.Message = string.Empty;
                SyncRunPartyIdsFromSave();
                onPartyChanged?.Invoke();
            }
            else
            {
                ui.Message = _partyMsg;
            }
        }

        private void DrawPartnersInMenuCore(
            AdventurePanel ui,
            bool allowEdit,
            Action onPartyChanged,
            FieldLoadoutUiContext context)
        {
            bool wilderness = context != null && !context.InSafeZone && context.CarriedRoster != null;
            bool inCombat = context != null && context.InCombat;
            IReadOnlyCollection<int> carriedIds = wilderness ? context.CarriedRoster.IdSet : null;
            IReadOnlyCollection<int> faintedIds = context?.FaintedSaveIds;
            int unlockedSubs = UnlockedPartnerSlots();
            int carriedCount = context?.CarriedRoster != null
                ? context.CarriedRoster.Count
                : FieldCarriedRoster.FromLoadout(_save, unlockedSubs).Count;
            int carriedCap = context?.CarriedRoster != null
                ? context.CarriedRoster.Capacity
                : FieldCarriedRoster.CapacityFor(unlockedSubs);

            ui.Heading(PlayerLevelLabel());
            ui.Heading($"{_copy.Ui("ui.lobby.team")} ({_save.Party.Count}/{LobbySave.MaxParty})");
            ui.Label(_copy.Ui("ui.field.carried_summary")
                .Replace("{carried}", carriedCount.ToString())
                .Replace("{cap}", carriedCap.ToString())
                .Replace("{party}", _save.Party.Count.ToString())
                .Replace("{max_party}", LobbySave.MaxParty.ToString())
                .Replace("{battle}", FieldCarriedRoster.MaxBattleMains.ToString())
                .Replace("{subs}", unlockedSubs.ToString()));

            if (!allowEdit)
            {
                ui.Label(_copy.Ui("ui.partner.lobby_only"));
            }
            else
            {
                ui.Label(wilderness ? _copy.Ui("ui.field.wilderness_only_hint") : _copy.Ui("ui.lobby.party_hint"));
                DrawAutoLoadoutBar(ui, includePartyOptions: true, onApplied: onPartyChanged);
            }

            DrawCharacterFollowerSection(ui, allowEdit && !inCombat, onPartyChanged);

            if (_save.Party.Count > 0 && !ContainsParty(_partnerMain))
            {
                _partnerMain = _save.Party[0];
            }

            var graph = new GameDatabaseRelationGraph(_database);
            var species = new GameDatabaseSpeciesLookup(_database);
            var party = new List<int>(_save.Party);
            for (int i = 0; i < party.Count; i++)
            {
                OwnedCreature o = _save.Get(party[i]);
                string slotTag = i < FieldCarriedRoster.MaxBattleMains
                    ? _copy.Ui("ui.field.slot_battle").Replace("{n}", (i + 1).ToString())
                    : _copy.Ui("ui.field.slot_bench").Replace("{n}", (i + 1).ToString());
                string hpSuffix = FormatLiveHpSuffix(o.InstanceId, context);

                Texture2D partyThumb = _database.TryGet(o.SpeciesId, out CreatureDef partyDef)
                    ? LiveThumbnails.GetCreature(partyDef) : null;
                ui.BeginVisualCard(partyThumb, (party[i] == _partnerMain ? "★ " : "· ") + slotTag + " " + PartyLabel(o) + hpSuffix);
                ui.BeginRow();
                if (ui.Button("設為副手配置主力"))
                {
                    _partnerMain = party[i];
                    ui.EndRow();
                    ui.EndCard();
                    GUIUtility.ExitGUI();
                }

                if (allowEdit)
                {
                    if (ui.Button(_copy.Ui("ui.lobby.move_up"), i > 0))
                    {
                        LobbySave candidate = _save.Clone();
                        FieldLoadoutOpResult op = FieldLoadoutRules.TryReorderParty(
                            candidate, i, i - 1, inCombat, faintedIds);
                        ApplyFieldLoadoutOp(ui, candidate, op, onPartyChanged);
                        ui.EndRow();
                        ui.EndCard();
                        GUIUtility.ExitGUI();
                    }

                    if (ui.Button(_copy.Ui("ui.field.move_down"), i + 1 < party.Count))
                    {
                        LobbySave candidate = _save.Clone();
                        FieldLoadoutOpResult op = FieldLoadoutRules.TryReorderParty(
                            candidate, i, i + 1, inCombat, faintedIds);
                        ApplyFieldLoadoutOp(ui, candidate, op, onPartyChanged);
                        ui.EndRow();
                        ui.EndCard();
                        GUIUtility.ExitGUI();
                    }

                    if (party.Count > 1 && party[i] != _partnerMain && unlockedSubs > 0 &&
                        ui.Button(_copy.Ui("ui.field.demote_to_partner")))
                    {
                        LobbySave candidate = _save.Clone();
                        FieldLoadoutOpResult op = FieldLoadoutRules.TryDemoteMainToPartner(
                            candidate, party[i], _partnerMain, graph, species,
                            unlockedSubs, inCombat, carriedIds, faintedIds);
                        ApplyFieldLoadoutOp(ui, candidate, op, onPartyChanged);
                        ui.EndRow();
                        ui.EndCard();
                        GUIUtility.ExitGUI();
                    }

                    if (HasEvolveButton(o))
                    {
                        DrawEvolutionWarningsInMenu(ui, o, graph, species);
                        if (ui.Button(_copy.Ui("ui.lobby.evolve")))
                        {
                            TryEvolveInMenu(ui, o, onPartyChanged);
                            ui.EndRow();
                            ui.EndCard();
                            GUIUtility.ExitGUI();
                        }
                    }

                    if (ui.Button(_copy.Ui("ui.lobby.remove_from_party"), party.Count > 1))
                    {
                        LobbySave candidate = _save.Clone();
                        FieldLoadoutOpResult op = FieldLoadoutRules.TryRemoveFromParty(
                            candidate, party[i], inCombat, faintedIds);
                        ApplyFieldLoadoutOp(ui, candidate, op, onPartyChanged);
                        ui.EndRow();
                        ui.EndCard();
                        GUIUtility.ExitGUI();
                    }
                }
                ui.EndRow();
                ui.EndCard();
            }

            ui.Heading(_copy.Ui("ui.lobby.reserve"));
            var reserveCandidates = new List<OwnedCreature>();
            if (wilderness)
            {
                foreach (int id in context.CarriedRoster.Ids)
                {
                    if (party.Contains(id)) continue;
                    int idx = FindOwnedIndex(_save, id);
                    if (idx >= 0) reserveCandidates.Add(_save.Owned[idx]);
                }
            }
            else
            {
                foreach (OwnedCreature o in _save.Owned)
                {
                    if (!party.Contains(o.InstanceId)) reserveCandidates.Add(o);
                }
            }

            foreach (OwnedCreature o in reserveCandidates)
            {
                string hpSuffix = FormatLiveHpSuffix(o.InstanceId, context);
                string subTag = IsSub(o.InstanceId) ? $" [{_copy.Ui("ui.field.partner_tag")}]" : string.Empty;
                Texture2D resThumb = _database.TryGet(o.SpeciesId, out CreatureDef resDef)
                    ? LiveThumbnails.GetCreature(resDef) : null;
                ui.BeginVisualCard(resThumb, PartyLabel(o) + hpSuffix + subTag);
                ui.BeginRow();
                if (allowEdit)
                {
                    if (HasEvolveButton(o))
                    {
                        DrawEvolutionWarningsInMenu(ui, o, graph, species);
                        if (ui.Button(_copy.Ui("ui.lobby.evolve")))
                        {
                            TryEvolveInMenu(ui, o, onPartyChanged);
                            ui.EndRow();
                            ui.EndCard();
                            GUIUtility.ExitGUI();
                        }
                    }

                    bool canAdd = party.Count < LobbySave.MaxParty && (wilderness || !IsSub(o.InstanceId));
                    if (ui.Button(_copy.Ui("ui.lobby.add_to_party"), canAdd))
                    {
                        LobbySave candidate = _save.Clone();
                        FieldLoadoutOpResult op = FieldLoadoutRules.TryPromoteCarriedToParty(
                            candidate, o.InstanceId, inCombat, carriedIds);
                        ApplyFieldLoadoutOp(ui, candidate, op, onPartyChanged);
                        ui.EndRow();
                        ui.EndCard();
                        GUIUtility.ExitGUI();
                    }
                }
                ui.EndRow();
                ui.EndCard();
            }

            if (_save.Party.Count == 0)
            {
                return;
            }

            ui.Heading(_copy.Ui("ui.journal.tab.Partners") + " · " + PartyLabel(_save.Get(_partnerMain)));
            ui.Label(_copy.Ui("ui.partner.hint"));
            bool valid = TryBuildPartners(out PartnerLoadout loadout);
            if (!valid) ui.Label(_copy.Ui("ui.partner.repair"));
            int count = 0;
            foreach (PartnerPair pair in _save.Partners)
            {
                if (pair.MainInstanceId != _partnerMain) continue;
                count++;
                OwnedCreature sub = _save.Get(pair.SubInstanceId);
                ui.Label(PartyLabel(sub) + FormatLiveHpSuffix(sub.InstanceId, context) + " · " + ProvisionLabel(sub));
                if (allowEdit && ui.Button(_copy.Ui("ui.partner.remove") + " #" + sub.InstanceId))
                {
                    var pairs = new List<PartnerPair>(_save.Partners);
                    pairs.RemoveAll(p => p.SubInstanceId == sub.InstanceId);
                    var candidate = _save.Clone();
                    candidate.SetPartners(pairs);
                    bool ok = CommitLobby(candidate);
                    ui.Message = ok ? string.Empty : _partyMsg;
                    if (ok) onPartyChanged?.Invoke();
                    GUIUtility.ExitGUI();
                }
            }
            ui.Label($"{count}/{loadout.UnlockedSubsPerMain}");
            if (!allowEdit)
            {
                return;
            }

            OwnedCreature main = _save.Get(_partnerMain);
            var partnerPool = new List<OwnedCreature>();
            if (wilderness)
            {
                foreach (int id in context.CarriedRoster.Ids)
                {
                    if (ContainsParty(id)) continue;
                    int idx = FindOwnedIndex(_save, id);
                    if (idx >= 0) partnerPool.Add(_save.Owned[idx]);
                }
            }
            else
            {
                foreach (OwnedCreature sub in _save.Owned)
                {
                    if (!ContainsParty(sub.InstanceId)) partnerPool.Add(sub);
                }
            }

            foreach (OwnedCreature sub in partnerPool)
            {
                bool known = _database.TryGet(sub.SpeciesId, out CreatureDef subDef);
                PartnerResult result = PartnerResult.NoRelation;
                if (valid && known)
                {
                    result = loadout.TryAssign(main, sub, graph, species);
                    if (result == PartnerResult.Ok) loadout.Unassign(sub.InstanceId);
                }
                Texture2D subThumb = known ? LiveThumbnails.GetCreature(subDef) : null;
                ui.BeginVisualCard(subThumb,
                    PartyLabel(sub) + FormatLiveHpSuffix(sub.InstanceId, context),
                    ProvisionLabel(sub) + (result != PartnerResult.Ok ? " · " + _copy.Ui("ui.partner.reason." + result) : ""));
                bool eqSub = ui.Button(_copy.Ui("ui.partner.equip") + " #" + sub.InstanceId, valid && known && result == PartnerResult.Ok);
                ui.EndCard();
                if (eqSub)
                {
                    LobbySave candidate = _save.Clone();
                    FieldLoadoutOpResult op = FieldLoadoutRules.TryEquipPartner(
                        candidate, _partnerMain, sub.InstanceId, graph, species,
                        unlockedSubs, inCombat, carriedIds);
                    ApplyFieldLoadoutOp(ui, candidate, op, onPartyChanged);
                    GUIUtility.ExitGUI();
                }
            }
        }

        private static int FindOwnedIndex(LobbySave save, int instanceId)
        {
            for (int i = 0; i < save.Owned.Count; i++)
            {
                if (save.Owned[i].InstanceId == instanceId) return i;
            }
            return -1;
        }

        private void DrawEvolutionWarningsInMenu(AdventurePanel ui, OwnedCreature o,
            IRelationGraph graph, ISpeciesLookup species)
        {
            if (!_database.TryGet(o.SpeciesId, out CreatureDef def) || def.EvolvesTo == null) return;
            if (!species.TryGet(def.EvolvesTo.Id, out _)) return;
            if (!TryBuildPartners(out PartnerLoadout curLoadout)) return;

            IReadOnlyList<EvolutionPartnerWarning> warnings = curLoadout.PreviewEvolutionImpact(
                o.InstanceId, def.EvolvesTo.Id, graph, species, id => _save.Get(id).SpeciesId);
            for (int wi = 0; wi < warnings.Count; wi++)
            {
                EvolutionPartnerWarning w = warnings[wi];
                int peerId = w.IsEvolvingSub ? w.MainInstanceId : w.SubInstanceId;
                string peerName = _copy.Name(_save.Get(peerId).SpeciesId);
                if (w.BreaksStageLimit && w.BreaksRelation)
                {
                    ui.Label(w.IsEvolvingSub
                        ? $"⚠ 進化後將超過主力「{peerName}」階段並失去關係連線（將失效）"
                        : $"⚠ 進化後副手「{peerName}」將超過階段並失去關係連線（將失效）");
                }
                else if (w.BreaksStageLimit)
                {
                    ui.Label($"⚠ 進化後將超過主力「{peerName}」階段（將失效）");
                }
                else
                {
                    ui.Label($"⚠ 進化後與「{peerName}」失去關係連線（將失效）");
                }
            }
        }

        private void TryEvolveInMenu(AdventurePanel ui, OwnedCreature o, Action onPartyChanged)
        {
            if (!HasEvolveButton(o)) return;
            _database.TryGet(o.SpeciesId, out CreatureDef def);
            EvolutionRequirement req = EvolutionRequirement.FromDef(def);
            _database.TryGet(req.NextSpeciesId, out CreatureDef nextDef);
            CommitStatus status = LobbyTransactions.Evolve(_save, o.InstanceId, req, _progression, _savePath,
                out LobbySave next, out EvolutionResult r, out System.Exception error, nextDef);
            if (status == CommitStatus.Committed)
            {
                _save = next;
                SyncRunPartyIdsFromSave();
                ui.Message = _copy.Ui("ui.lobby.evolve_success").Replace("{from}", _copy.Name(o.SpeciesId))
                    .Replace("{to}", _copy.Name(r.Creature.SpeciesId));
                onPartyChanged?.Invoke();
            }
            else if (status == CommitStatus.Refused)
            {
                ui.Message = DescribeRefusal(req, r.Check);
            }
            else
            {
                Debug.LogException(error);
                ui.Message = _copy.Ui("ui.lobby.save_failed");
            }
        }

        private bool ContainsParty(int id)
        {
            foreach (int member in _save.Party) if (member == id) return true;
            return false;
        }

        private string ProvisionLabel(OwnedCreature sub)
        {
            if (!_database.TryGet(sub.SpeciesId, out CreatureDef def)) return _copy.Ui("ui.partner.unknown");
            string provision = sub.Vessel == VesselKind.TalismanCard ? _copy.Name(def.SignatureMove.Id)
                : sub.Vessel == VesselKind.GlassBead ? _copy.Name(def.Trait.Id) : _copy.Ui("ui.partner.overload");
            return _copy.Ui("ui.vessel." + VesselKey(sub.Vessel)) + " → " + provision;
        }

        private void DrawCharacterFollowerSection(AdventurePanel ui, bool canEdit, Action onPartyChanged)
        {
            ui.Heading("角色追隨者（2 vs 2 雙打）");
            if (!_save.IsDoubleBattleUnlocked)
            {
                ui.Label("尚未解鎖：取得摯友角色圖鑑（完整）後解鎖 2 vs 2 雙打與角色追隨者系統。");
                return;
            }

            CharacterFollowerConfig active = _save.ActiveFollower;
            string modeLabel = active.LoadoutMode == FollowerLoadoutMode.Native
                ? "原生宙獸＋武器裝備（等級隨隊伍縮放）"
                : "玩家自組宙獸＋武器裝備";
            ui.Label(active.HasFollower
                ? $"目前追隨者：{active.CharacterId}｜配隊：{modeLabel}（佔 4 組合中 1 額度）"
                : "目前追隨者：無（單打 1 vs 1 模式）");

            if (!canEdit)
            {
                return;
            }

            if (active.HasFollower)
            {
                ui.BeginRow();
                FollowerLoadoutMode altMode = active.LoadoutMode == FollowerLoadoutMode.Native
                    ? FollowerLoadoutMode.Custom
                    : FollowerLoadoutMode.Native;
                string toggleLabel = altMode == FollowerLoadoutMode.Native ? "切換為原生組合" : "切換為玩家自組";
                if (ui.Button(toggleLabel))
                {
                    if (_save.TrySetCharacterFollower(active.CharacterId, altMode))
                    {
                        _save.Write(_savePath);
                        onPartyChanged?.Invoke();
                    }
                    ui.EndRow();
                    GUIUtility.ExitGUI();
                }

                if (ui.Button("解除追隨者（切回單打）"))
                {
                    _save.ClearCharacterFollower();
                    _save.Write(_savePath);
                    onPartyChanged?.Invoke();
                    ui.EndRow();
                    GUIUtility.ExitGUI();
                }
                ui.EndRow();
            }

            IReadOnlyList<string> eligible = _save.GetEligibleFollowerCharacterIds();
            if (eligible.Count == 0)
            {
                ui.Label("尚無可編入之完整圖鑑角色。");
                return;
            }

            ui.BeginRow();
            for (int i = 0; i < eligible.Count; i++)
            {
                string cid = eligible[i];
                bool isCurrent = string.Equals(active.CharacterId, cid, StringComparison.Ordinal);
                string btnText = isCurrent ? $"★ {cid}" : $"編入 {cid}";
                if (ui.Button(btnText))
                {
                    if (_save.TrySetCharacterFollower(cid, active.HasFollower ? active.LoadoutMode : FollowerLoadoutMode.Native))
                    {
                        _save.Write(_savePath);
                        onPartyChanged?.Invoke();
                    }
                    ui.EndRow();
                    GUIUtility.ExitGUI();
                }
            }
            ui.EndRow();
        }
    }
}
