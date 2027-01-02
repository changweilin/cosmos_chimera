using System;
using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo.UI;
using Cosmimera.Crafting;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.Save;
using Cosmimera.WorldGen;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class DemoGame
    {
        private string _bqCharacterId = string.Empty;
        private string _bqFriendId = string.Empty;
        private string _bqRivalId = string.Empty;
        private string _bqPlayerStarterLine = string.Empty;
        private string _bqPlayerStarterId = string.Empty;
        private string _bqRivalStarterId = string.Empty;
        private string _bqFriendStarterId = string.Empty;
        private bool _activeRunIsBeginnerQuest;
        private ModelShowcaseStage _characterShowcase;
        private int _bqFocusedCharacterIndex;

        /// <summary>
        /// Opens the UI Toolkit Character Select screen directly for a new save (no standalone lobby screen).
        /// REQ: docs/design/beginner-quest.md#流程.
        /// </summary>
        private void EnterCharacterSelect()
        {
            _bqCharacterId = string.Empty;
            _bqFriendId = string.Empty;
            _bqRivalId = string.Empty;
            _bqPlayerStarterLine = string.Empty;
            _bqPlayerStarterId = string.Empty;
            _bqRivalStarterId = string.Empty;
            _bqFriendStarterId = string.Empty;
            _bqFocusedCharacterIndex = 0;
            _screen = Screen.CharacterSelect;
            EnsureCharacterShowcase();
            ShowCharacterSelectOverlay();
        }

        private void EnsureCharacterShowcase()
        {
            if (_characterShowcase == null)
            {
                _characterShowcase = new ModelShowcaseStage(_toonShader, _sceneryShader, _creatureModels);
                _characterShowcase.SetupCharacters(_characterModels, BeginnerQuestRules.CharacterRing);
            }
            _characterShowcase.SelectIndex(_bqFocusedCharacterIndex);
        }

        private void DisposeCharacterShowcase()
        {
            _characterShowcase?.Dispose();
            _characterShowcase = null;
        }

        private void ShowCharacterSelectOverlay()
        {
            EnsureCharacterShowcase();
            _overlay ??= new GameOverlayView(transform);
            _overlay.Show(
                _copy.Ui("ui.char_select.title"),
                _copy.Ui("ui.char_select.subtitle") + "（點擊上方 3D 模型或名牌切換主角，確定後進入搖籃星）",
                _copy.Ui("ui.lobby.language") + ": " + _language,
                () =>
                {
                    CycleLanguage();
                    ShowCharacterSelectOverlay();
                });

            string[] ring = BeginnerQuestRules.CharacterRing;
            var slots = new GameOverlayView.ShowcaseSlotLabel[ring.Length];
            for (int i = 0; i < ring.Length; i++)
            {
                string cid = ring[i];
                string display = BeginnerQuestRules.CharacterDisplayName(cid);
                string vessel = _copy.Ui("ui.vessel." + VesselKey(BeginnerQuestRules.SignatureVessel(cid)));
                slots[i] = new GameOverlayView.ShowcaseSlotLabel(display, vessel);
            }

            _bqFocusedCharacterIndex = Mathf.Clamp(_bqFocusedCharacterIndex, 0, ring.Length - 1);
            string focusedId = ring[_bqFocusedCharacterIndex];
            string focusedName = BeginnerQuestRules.CharacterDisplayName(focusedId);
            VesselKind focusedVessel = BeginnerQuestRules.SignatureVessel(focusedId);
            string focusedVesselLabel = _copy.Ui("ui.vessel." + VesselKey(focusedVessel));
            string vesselRole = focusedVessel switch
            {
                VesselKind.TalismanCard => "副手提供主動技與場地生活技",
                VesselKind.GlassBead => "副手提供被動特性與常駐生活技",
                _ => "副手解鎖超載與抗性／全屬性支援",
            };
            (string friendId, string rivalId) = BeginnerQuestRules.AssignCompanions(focusedId);
            string friendName = BeginnerQuestRules.CharacterDisplayName(friendId);
            string rivalName = BeginnerQuestRules.CharacterDisplayName(rivalId);
            Texture2D focusedPortrait = LiveThumbnails.GetCharacter(focusedId);

            string dialogueBody =
                $"慣用收服器皿：【{focusedVesselLabel}】（{vesselRole}）。\n" +
                $"同行好友：{friendName} · 對手宿敵：{rivalName}。\n" +
                $"是否選擇「{focusedName}」作為主角降落搖籃星聚落？";

            _overlay.AddShowcaseStage(
                _characterShowcase,
                slots,
                _bqFocusedCharacterIndex,
                hit =>
                {
                    _bqFocusedCharacterIndex = Mathf.Clamp(hit, 0, ring.Length - 1);
                    ShowCharacterSelectOverlay();
                },
                focusedName,
                dialogueBody,
                focusedPortrait,
                ($"確定選擇「{focusedName}」出發", () => ConfirmCharacterAndEnterVillage(focusedId), true, true),
                ("看下一位主角", () =>
                {
                    _bqFocusedCharacterIndex = (_bqFocusedCharacterIndex + 1) % ring.Length;
                    _characterShowcase?.SelectIndex(_bqFocusedCharacterIndex);
                    ShowCharacterSelectOverlay();
                }, true, false));

            _overlay.AddFooterButton("開發者測試存檔 (Dev F9)", () =>
            {
                DisposeCharacterShowcase();
                OpenDevTestSavesOverlay();
            }, primary: false);
            _overlay.AddFooterButton(_copy.Ui("ui.lobby.quit"), Application.Quit, primary: false);
        }

        private void ConfirmCharacterAndEnterVillage(string characterId)
        {
            _bqCharacterId = characterId;
            SyncSelectedCharacterModel(characterId);
            (_bqFriendId, _bqRivalId) = BeginnerQuestRules.AssignCompanions(characterId);
            DisposeCharacterShowcase();
            _overlay?.Hide();
            LaunchBeginnerQuestVillage();
        }

        private void LaunchBeginnerQuestVillage()
        {
            PlanetTypeDef bType = ResolveCradlePlanetType();
            ulong randomSeed = (ulong)Environment.TickCount ^ ((ulong)_menuRng.NextUInt() << 16);
            if (randomSeed == 0)
            {
                randomSeed = BeginnerQuestSeed;
            }

            _runPartyIds.Clear();
            _activeRunIsBeginnerQuest = true;
            _activeRiftIndex = -1;
            _menuInput.Disable();
            _overlay?.Hide();
            _save.SetLastPlanet(new GearOrigin(bType.Id, randomSeed));

            var setup = new RunSetup
            {
                PlanetType = bType,
                Seed = randomSeed,
                Radius = RadiusFor(PlanetSize.Asteroid),
                BossStage = CreatureStage.Juvenile,
                Party = new List<CreatureDef>(),
                PlayerExp = _save.PlayerExp,
                Codex = _save.Codex,
                DiscoveredRecipes = _save.DiscoveredRecipesSnapshot(),
                PartyIds = new List<int>(),
                PartyExp = new List<int>(),
                Progression = _progression,
                Materials = _materialDrops,
                EnvMaterials = _env,
                WeatherControlCooldownMs = _weatherControlCooldownMs,
                CharacterModelPrefab = SelectedCharacterPrefab(),
                CharacterModels = _characterModels,
                Portraits = _portraits,
                VolumeProfile = _volumeProfile,
                Database = _database,
                Owned = new List<OwnedCreature>(_save.Owned),
                Partners = null,
                CraftStock = _save.CraftStock.Snapshot(),
                CraftLooks = _save.CraftStock.LookSnapshot(),
                FoodPantry = _save.FoodPantrySnapshot(),
                BentoBox = _save.BentoBoxSnapshot(),
                Equipment = _save.Equipment.Snapshot(),
                TrialBadges = _save.CompletedTrialsSnapshot(),
                IsBeginnerQuest = true,
                InitialBeginnerStage = BeginnerQuestStage.FriendWorldIntro,
                StarterChoices = new List<CreatureDef>(_starters),
                Services = Services,
                PlayerCharacterId = _bqCharacterId,
                FriendId = _bqFriendId,
                RivalId = _bqRivalId,
                PlayerStarterVessel = BeginnerQuestRules.SignatureVessel(_bqCharacterId),
            };

            StartRunSession(setup);
        }

        internal bool RecordStarterChoiceFromServices(
            string characterId,
            CreatureDef starter,
            out CreatureDef friendStarter,
            out CreatureDef rivalStarter,
            out int starterInstanceId)
        {
            _bqCharacterId = characterId;
            if (string.IsNullOrEmpty(_bqFriendId) || string.IsNullOrEmpty(_bqRivalId))
            {
                (_bqFriendId, _bqRivalId) = BeginnerQuestRules.AssignCompanions(characterId);
            }

            _bqPlayerStarterLine = starter.LineId;
            _bqPlayerStarterId = starter.Id;
            (string rivalLine, string friendLine) = BeginnerQuestRules.AssignStarterLines(starter.LineId);
            rivalStarter = FindStarterByLine(rivalLine) ?? starter;
            friendStarter = FindStarterByLine(friendLine) ?? starter;
            _bqRivalStarterId = rivalStarter.Id;
            _bqFriendStarterId = friendStarter.Id;

            int starterExp = _progression.XpThreshold(_progression.StarterLevel);
            LobbySave candidate = _save.Clone();
            if (candidate.StarterLine == null)
            {
                if (starter.Niches.Count > 0)
                {
                    WildIndividual ind = WildIndividual.Draw(starter, null, WildIndividual.KeyFor(0x53545254UL, 1UL));
                    candidate.ChooseStarter(starter.LineId, starter.Id, starterExp, ind.Niche.Id, ind.Habit, ind.Diel);
                }
                else
                {
                    candidate.ChooseStarter(starter.LineId, starter.Id, starterExp);
                }
            }
            candidate.BeginTutorial(_bqCharacterId, _bqFriendId, _bqRivalId, _bqRivalStarterId, _bqFriendStarterId);
            if (!CommitLobby(candidate))
            {
                // Keep in-memory state consistent even if disk write fails in a read-only harness.
                _save = candidate;
            }

            SyncRunPartyIdsFromSave();
            starterInstanceId = _save.Party.Count > 0 ? _save.Party[0] : 1;
            return true;
        }

        private void SyncSelectedCharacterModel(string characterId)
        {
            if (_characterModels == null || _characterModels.Entries.Count == 0)
            {
                return;
            }

            string targetName = BeginnerQuestRules.CharacterDisplayName(characterId);
            for (int i = 0; i < _characterModels.Entries.Count; i++)
            {
                CharacterModelEntry entry = _characterModels.Entries[i];
                if (string.Equals(entry.id, characterId, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(entry.displayName, targetName, StringComparison.Ordinal))
                {
                    _selectedCharacterIndex = i;
                    return;
                }
            }
        }

        private CreatureDef FindStarterByLine(string lineId)
        {
            foreach (CreatureDef s in _starters)
            {
                if (s.LineId == lineId)
                {
                    return s;
                }
            }

            return null;
        }
    }
}
