using System;
using System.Collections.Generic;
using System.Text;
using Cosmimera.Codex;
using Cosmimera.Crafting;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.Save;
using Cosmimera.WorldGen;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class DemoGame
    {
        private CraftCatalog _craftCatalog;
        private int _equipmentOwner;
        private bool _showLockedCrafts;
        private PaperdollPreview _paperdollPreview;

        private CraftCatalog CraftCatalog => _craftCatalog ??= CraftJournal.LoadCatalog();

        private Action _onEquipmentChanged;
        private Action<LobbySave> _syncBagIntoCandidate;
        private FieldLoadoutUiContext _fieldLoadoutContext;
        private ulong _enchantCounter;

        private LobbySave CloneForEquipmentEdit()
        {
            LobbySave candidate = _save.Clone();
            _syncBagIntoCandidate?.Invoke(candidate);
            return candidate;
        }

        private static uint DeterministicSlotHash(string slot)
        {
            uint hash = 2166136261u;
            if (slot == null) return hash;
            for (int i = 0; i < slot.Length; i++)
            {
                hash ^= slot[i];
                hash *= 16777619u;
            }
            return hash;
        }

        internal void DrawEquipmentInMenu(
            AdventurePanel ui,
            Action onEquipmentChanged,
            FieldLoadoutUiContext context = null,
            Action<LobbySave> syncBagIntoCandidate = null)
        {
            _onEquipmentChanged = onEquipmentChanged;
            Action<LobbySave> previousSync = _syncBagIntoCandidate;
            _syncBagIntoCandidate = syncBagIntoCandidate;
            FieldLoadoutUiContext previousContext = _fieldLoadoutContext;
            _fieldLoadoutContext = context;
            try
            {
                DrawEquipment(ui);
            }
            finally
            {
                _fieldLoadoutContext = previousContext;
                _syncBagIntoCandidate = previousSync;
                _onEquipmentChanged = null;
            }
        }

        private void DrawEquipment(AdventurePanel ui)
        {
            _equipmentOwner = 0;

            ui.Heading(_copy.Ui("ui.paperdoll.title"));
            ui.Label(_copy.Ui("ui.craft.gear_preview"));

            DrawWearerSelector(ui);
            DrawAutoLoadoutBar(ui, includePartyOptions: true);
            DrawPresetBar(ui);

            IReadOnlyCollection<GripMode> grips = WearerGrips(_equipmentOwner);
            if (_equipmentOwner != 0)
            {
                var names = new List<string>();
                foreach (GripMode mode in grips) names.Add(_copy.Ui("ui.craft.grip." + mode));
                ui.Label(_copy.Ui("ui.craft.grips").Replace("{grips}", string.Join(" / ", names)));
            }

            UpdatePaperdollPreview(EquippedGear(_equipmentOwner));

            ui.Heading(_copy.Ui("ui.paperdoll.preview"));
            DrawPaperdollViewport(ui);
            DrawPaperdollSlot(ui, EquipmentSlots.MainHand);
            DrawPaperdollSlot(ui, EquipmentSlots.OffHand);
            DrawPaperdollSlot(ui, EquipmentSlots.Head);
            DrawPaperdollSlot(ui, EquipmentSlots.Upper);
            DrawPaperdollSlot(ui, EquipmentSlots.Hands);
            DrawPaperdollSlot(ui, EquipmentSlots.Lower);
            DrawPaperdollSlot(ui, EquipmentSlots.Accessory);
            DrawWearerBonusSummary(ui, grips);

            ui.Heading(_copy.Ui("ui.paperdoll.available_gear"));
            bool anyAvailable = false;
            foreach (CraftItem item in CraftCatalog.Items)
            {
                if (item.Equipment == null || !item.Equipment.Allows(_equipmentOwner) || _save.CraftStock.Count(item.Id) == 0)
                {
                    continue;
                }

                anyAvailable = true;
                int copy = _copyPick.TryGetValue(item.Id, out int existingCopy)
                    ? Mathf.Clamp(existingCopy, 0, Math.Max(0, _save.CraftStock.Count(item.Id) - 1))
                    : 0;
                ItemLook look = _save.CraftStock.LookOf(item.Id, copy);
                Texture2D gearThumb = LiveThumbnails.GetCraftItem(item, look);
                ui.BeginVisualCard(gearThumb,
                    "[" + _copy.Ui("ui.craft.kind." + item.Equipment.Kind) + "] " + _copy.Ui(item.Id) + " ×" + _save.CraftStock.Count(item.Id));
                CraftJournal.DrawGearStats(ui, _copy, item);
                copy = DrawCopyPicker(ui, item.Id);
                ui.BeginRow();
                foreach (string slot in EquipmentSlots.All)
                {
                    if (!item.Equipment.Fits(slot) || !ui.Button(_copy.Ui("ui.craft.equip_to").Replace("{slot}", _copy.Ui("ui.craft.slot." + slot))))
                    {
                        continue;
                    }

                    var candidate = CloneForEquipmentEdit();
                    bool equipped = candidate.Equipment.TryEquip(_equipmentOwner, item.Id, slot, grips, CraftCatalog, candidate.CraftStock, copy);
                    if (equipped && candidate.PendingEnchantOffer.HasValue &&
                        candidate.PendingEnchantOffer.Value.Owner == _equipmentOwner &&
                        candidate.PendingEnchantOffer.Value.EquipmentSlot == slot)
                    {
                        candidate.ClearPendingEnchantOffer();
                    }
                    if (equipped && CommitLobby(candidate))
                    {
                        ui.Message = string.Empty;
                        _onEquipmentChanged?.Invoke();
                    }
                    else
                    {
                        ui.Message = equipped ? _partyMsg : _copy.Ui("ui.craft.equip_failed");
                    }
                    ui.EndRow();
                    ui.EndCard();
                    GUIUtility.ExitGUI();
                }
                ui.EndRow();
                ui.EndCard();
            }

            if (!anyAvailable)
            {
                ui.Label(_copy.Ui("ui.paperdoll.none_available"));
            }

            if (_equipmentOwner == 0)
            {
                DrawFashionAndDyeSection(ui);
                DrawNgPlusCosmeticsSection(ui);
            }
        }

        private void DrawFashionAndDyeSection(AdventurePanel ui)
        {
            ui.Heading(_copy.Ui("ui.craft.fashion_title"));
            string curUpper = string.IsNullOrEmpty(_save.ActiveUpperFashionId)
                ? _copy.Ui("ui.paperdoll.empty_slot")
                : _copy.Ui(_save.ActiveUpperFashionId) + (string.IsNullOrEmpty(_save.ActiveUpperDyeId) ? "" : " [" + _copy.Ui(_save.ActiveUpperDyeId) + "]");
            string curLower = string.IsNullOrEmpty(_save.ActiveLowerFashionId)
                ? _copy.Ui("ui.paperdoll.empty_slot")
                : _copy.Ui(_save.ActiveLowerFashionId) + (string.IsNullOrEmpty(_save.ActiveLowerDyeId) ? "" : " [" + _copy.Ui(_save.ActiveLowerDyeId) + "]");
            ui.Label(_copy.Ui("ui.craft.slot.upper") + "：" + curUpper + "  |  " + _copy.Ui("ui.craft.slot.lower") + "：" + curLower);

            bool hasAnyFashion = false;
            foreach (CraftItem item in CraftCatalog.Items)
            {
                if (item.Category != "fashion" || _save.CraftStock.Count(item.Id) <= 0) continue;
                hasAnyFashion = true;
                bool isLower = item.Id.Contains("trousers") || item.Id.Contains("skirt");
                ui.BeginRow();
                ui.Label(_copy.Ui(item.Id) + " ×" + _save.CraftStock.Count(item.Id));
                if (ui.Button(isLower ? _copy.Ui("ui.craft.slot.lower") : _copy.Ui("ui.craft.slot.upper")))
                {
                    LobbySave candidate = CloneForEquipmentEdit();
                    if (isLower)
                        candidate.SetFashionOverlay(candidate.ActiveUpperFashionId, candidate.ActiveUpperDyeId, item.Id, candidate.ActiveLowerDyeId);
                    else
                        candidate.SetFashionOverlay(item.Id, candidate.ActiveUpperDyeId, candidate.ActiveLowerFashionId, candidate.ActiveLowerDyeId);
                    if (CommitLobby(candidate)) _onEquipmentChanged?.Invoke();
                    ui.EndRow();
                    GUIUtility.ExitGUI();
                }
                ui.EndRow();
            }

            if (!string.IsNullOrEmpty(_save.ActiveUpperFashionId) || !string.IsNullOrEmpty(_save.ActiveLowerFashionId))
            {
                ui.BeginRow();
                if (!string.IsNullOrEmpty(_save.ActiveUpperFashionId) && ui.Button(_copy.Ui("ui.craft.fashion_clear") + "(" + _copy.Ui("ui.craft.slot.upper") + ")"))
                {
                    LobbySave candidate = CloneForEquipmentEdit();
                    candidate.SetFashionOverlay(string.Empty, string.Empty, candidate.ActiveLowerFashionId, candidate.ActiveLowerDyeId);
                    if (CommitLobby(candidate)) _onEquipmentChanged?.Invoke();
                    ui.EndRow();
                    GUIUtility.ExitGUI();
                }
                if (!string.IsNullOrEmpty(_save.ActiveLowerFashionId) && ui.Button(_copy.Ui("ui.craft.fashion_clear") + "(" + _copy.Ui("ui.craft.slot.lower") + ")"))
                {
                    LobbySave candidate = CloneForEquipmentEdit();
                    candidate.SetFashionOverlay(candidate.ActiveUpperFashionId, candidate.ActiveUpperDyeId, string.Empty, string.Empty);
                    if (CommitLobby(candidate)) _onEquipmentChanged?.Invoke();
                    ui.EndRow();
                    GUIUtility.ExitGUI();
                }
                ui.EndRow();

                foreach (CraftItem dye in CraftCatalog.Items)
                {
                    if (!dye.Id.StartsWith("craft_dye", StringComparison.Ordinal) || _save.CraftStock.Count(dye.Id) <= 0) continue;
                    ui.BeginRow();
                    ui.Label(_copy.Ui(dye.Id) + " ×" + _save.CraftStock.Count(dye.Id));
                    if (!string.IsNullOrEmpty(_save.ActiveUpperFashionId) && ui.Button(_copy.Ui("ui.craft.slot.upper")))
                    {
                        LobbySave candidate = CloneForEquipmentEdit();
                        if (candidate.CraftStock.TryExchange(new[] { new CraftStack(dye.Id, 1) }, Array.Empty<CraftStack>()))
                        {
                            candidate.SetFashionOverlay(candidate.ActiveUpperFashionId, dye.Id, candidate.ActiveLowerFashionId, candidate.ActiveLowerDyeId);
                            if (CommitLobby(candidate)) _onEquipmentChanged?.Invoke();
                        }
                        ui.EndRow();
                        GUIUtility.ExitGUI();
                    }
                    if (!string.IsNullOrEmpty(_save.ActiveLowerFashionId) && ui.Button(_copy.Ui("ui.craft.slot.lower")))
                    {
                        LobbySave candidate = CloneForEquipmentEdit();
                        if (candidate.CraftStock.TryExchange(new[] { new CraftStack(dye.Id, 1) }, Array.Empty<CraftStack>()))
                        {
                            candidate.SetFashionOverlay(candidate.ActiveUpperFashionId, candidate.ActiveUpperDyeId, candidate.ActiveLowerFashionId, dye.Id);
                            if (CommitLobby(candidate)) _onEquipmentChanged?.Invoke();
                        }
                        ui.EndRow();
                        GUIUtility.ExitGUI();
                    }
                    ui.EndRow();
                }
            }
            else if (!hasAnyFashion)
            {
                ui.Label(_copy.Ui("ui.paperdoll.none_available"));
            }
        }

        private void DrawNgPlusCosmeticsSection(AdventurePanel ui)
        {
            if (!_save.NgPlusUnlocked)
            {
                return;
            }

            ui.Heading("二周目純外觀更換與我的最愛");
            string activeChar = string.IsNullOrEmpty(_save.CosmeticCharacterId) ? _save.CharacterId : _save.CosmeticCharacterId;
            string activeOutfit = string.IsNullOrEmpty(_save.CosmeticOutfitCharacterId) ? activeChar : _save.CosmeticOutfitCharacterId;
            string activeAcc = string.IsNullOrEmpty(_save.CosmeticAccessoryCharacterId) ? activeChar : _save.CosmeticAccessoryCharacterId;

            ui.DialogBox("二周目外觀切換",
                $"目前角色外觀：{BeginnerQuestRules.CharacterDisplayName(activeChar)} · 服裝：{BeginnerQuestRules.CharacterDisplayName(activeOutfit)} · 飾品：{BeginnerQuestRules.CharacterDisplayName(activeAcc)}",
                LiveThumbnails.GetCharacter(activeChar));

            foreach (string cid in BeginnerQuestRules.CharacterRing)
            {
                bool obtained = string.Equals(cid, _save.CharacterId, StringComparison.Ordinal) ||
                    _save.Codex.Get(CodexKind.Character, cid) != CodexLevel.Unknown;
                if (!obtained) continue;

                string label = (string.Equals(cid, activeChar, StringComparison.Ordinal) ? "● " : "") +
                    BeginnerQuestRules.CharacterDisplayName(cid);
                ui.BeginVisualCard(LiveThumbnails.GetCharacter(cid), BeginnerQuestRules.CharacterDisplayName(cid));
                ui.BeginRow();
                if (ui.Button("角色：" + label))
                {
                    LobbySave candidate = _save.Clone();
                    candidate.SetCosmeticAppearance(cid, activeOutfit, activeAcc);
                    if (CommitLobby(candidate)) SyncSelectedCharacterModel(cid);
                    ui.EndRow();
                    ui.EndCard();
                    GUIUtility.ExitGUI();
                }
                if (ui.Button("服裝：" + BeginnerQuestRules.CharacterDisplayName(cid)))
                {
                    LobbySave candidate = _save.Clone();
                    candidate.SetCosmeticAppearance(activeChar, cid, activeAcc);
                    CommitLobby(candidate);
                    ui.EndRow();
                    ui.EndCard();
                    GUIUtility.ExitGUI();
                }
                if (ui.Button("飾品：" + BeginnerQuestRules.CharacterDisplayName(cid)))
                {
                    LobbySave candidate = _save.Clone();
                    candidate.SetCosmeticAppearance(activeChar, activeOutfit, cid);
                    CommitLobby(candidate);
                    ui.EndRow();
                    ui.EndCard();
                    GUIUtility.ExitGUI();
                }
                ui.EndRow();
                ui.EndCard();
            }

            ui.BeginRow();
            if (ui.Button("儲存至純外觀我的最愛", _save.CosmeticFavorites.Count < LobbySave.MaxCosmeticFavorites))
            {
                LobbySave candidate = _save.Clone();
                string presetName = $"最愛 {_save.CosmeticFavorites.Count + 1}";
                candidate.SaveCosmeticFavorite(new LobbySave.CosmeticFavoritePreset(
                    presetName, activeChar, activeOutfit, activeAcc));
                CommitLobby(candidate);
                ui.EndRow();
                GUIUtility.ExitGUI();
            }

            for (int i = 0; i < _save.CosmeticFavorites.Count; i++)
            {
                LobbySave.CosmeticFavoritePreset fav = _save.CosmeticFavorites[i];
                if (ui.Button($"套用：{fav.Name}"))
                {
                    LobbySave candidate = _save.Clone();
                    candidate.SetCosmeticAppearance(fav.CharacterId, fav.OutfitCharacterId, fav.AccessoryCharacterId);
                    if (CommitLobby(candidate) && !string.IsNullOrEmpty(fav.CharacterId))
                    {
                        SyncSelectedCharacterModel(fav.CharacterId);
                    }
                    ui.EndRow();
                    GUIUtility.ExitGUI();
                }
                if (ui.Button($"×{i + 1}"))
                {
                    LobbySave candidate = _save.Clone();
                    candidate.RemoveCosmeticFavorite(i);
                    CommitLobby(candidate);
                    ui.EndRow();
                    GUIUtility.ExitGUI();
                }
            }
            ui.EndRow();
        }

        // Shop & material selling live on Main World Merchant NPCs (RunSession.MainWorldNpcs.cs).

        // REQ: gear-looks.md#外觀與數值 — with several copies of one item, the player flips through them and picks one.
        private readonly Dictionary<string, int> _copyPick = new Dictionary<string, int>(StringComparer.Ordinal);

        private int DrawCopyPicker(AdventurePanel ui, string id)
        {
            int total = _save.CraftStock.Count(id);
            _copyPick.TryGetValue(id, out int pick);
            pick = Mathf.Clamp(pick, 0, total - 1);
            ItemLook look = _save.CraftStock.LookOf(id, pick);
            string origin = look.Origin.PlanetTypeId == GearOrigin.CradlePlanetTypeId
                ? string.Empty : " · " + _copy.Ui("ui.paperdoll.copy_origin").Replace("{planet}", _copy.Planet(look.Origin.PlanetTypeId));
            string label = _copy.Ui("ui.paperdoll.copy_pick").Replace("{n}", (pick + 1).ToString())
                .Replace("{total}", total.ToString()) + origin;
            if (total <= 1)
            {
                ui.Label(label);
            }
            else
            {
                ui.BeginRow();
                if (ui.Button("◀")) pick = (pick + total - 1) % total;
                ui.Label(label);
                if (ui.Button("▶")) pick = (pick + 1) % total;
                ui.EndRow();
            }
            _copyPick[id] = pick;
            return pick;
        }

        private int _presetEditSlot = -1;
        private string _presetEditText = string.Empty;
        private ulong _autoLoadoutRollCounter;

        internal void DrawAutoLoadoutBar(AdventurePanel ui, bool includePartyOptions, Action onApplied = null)
        {
            ui.Heading(_copy.Ui("ui.autoloadout.title"));
            ui.BeginRow();
            if (includePartyOptions && ui.Button(_copy.Ui("ui.autoloadout.full")))
            {
                TryApplyPlayerAutoLoadout(ui, PlayerAutoLoadoutOptions.Full, onApplied);
                ui.EndRow();
                GUIUtility.ExitGUI();
            }

            if (includePartyOptions && ui.Button(_copy.Ui("ui.autoloadout.prefer_affix")))
            {
                TryApplyPlayerAutoLoadout(ui, PlayerAutoLoadoutOptions.FullPreferAffixed, onApplied);
                ui.EndRow();
                GUIUtility.ExitGUI();
            }

            if (ui.Button(_copy.Ui("ui.autoloadout.gear_only")))
            {
                TryApplyPlayerAutoLoadout(ui, PlayerAutoLoadoutOptions.EquipmentOnly, onApplied);
                ui.EndRow();
                GUIUtility.ExitGUI();
            }

            if (includePartyOptions && ui.Button(_copy.Ui("ui.autoloadout.party_only")))
            {
                TryApplyPlayerAutoLoadout(ui, PlayerAutoLoadoutOptions.PartyAndPartnersOnly, onApplied);
                ui.EndRow();
                GUIUtility.ExitGUI();
            }
            ui.EndRow();
        }

        private ulong NextAutoLoadoutSeed()
        {
            _autoLoadoutRollCounter++;
            ulong seed = (_save != null ? _save.LastPlanet.PlanetSeed : 0UL)
                ^ ((ulong)(_save?.Owned.Count ?? 0) << 32)
                ^ ((ulong)(_save?.Gold ?? 0) << 16)
                ^ (_autoLoadoutRollCounter * 0x9E3779B97F4A7C15UL);
            return seed == 0UL ? 0xD1B54A32D192ED03UL : seed;
        }

        private void TryApplyPlayerAutoLoadout(AdventurePanel ui, in PlayerAutoLoadoutOptions options, Action onApplied)
        {
            if (_save == null || _database == null)
            {
                ui.Message = _copy.Ui("ui.autoloadout.failed");
                return;
            }

            bool wilderness = _fieldLoadoutContext != null &&
                !_fieldLoadoutContext.InSafeZone &&
                _fieldLoadoutContext.CarriedRoster != null;
            IReadOnlyCollection<int> allowedIds = wilderness ? _fieldLoadoutContext.CarriedRoster.IdSet : null;
            IReadOnlyCollection<int> faintedIds = _fieldLoadoutContext?.FaintedSaveIds;

            var candidate = CloneForEquipmentEdit();
            var graph = new GameDatabaseRelationGraph(_database);
            var species = new GameDatabaseSpeciesLookup(_database);
            PlayerAutoLoadoutResult result = PlayerAutoLoadoutRules.TryApply(
                candidate,
                NextAutoLoadoutSeed(),
                CraftCatalog,
                graph,
                species,
                UnlockedPartnerSlots(),
                options,
                allowedIds,
                faintedIds);

            if (!result.Applied)
            {
                ui.Message = _copy.Ui("ui.autoloadout.failed");
                return;
            }

            candidate.ClearPendingEnchantOffer();
            if (!CommitLobby(candidate))
            {
                ui.Message = _partyMsg;
                return;
            }

            SyncRunPartyIdsFromSave();
            if (_save.Party.Count > 0)
            {
                _partnerMain = _save.Party[0];
            }

            int affixes = result.MainAffixCount + result.PartnerAffixCount;
            ui.Message = _copy.Ui("ui.autoloadout.applied")
                .Replace("{party}", result.PartyIds.Count.ToString())
                .Replace("{partners}", result.PartnerPairs.Count.ToString())
                .Replace("{gear}", result.EquippedItems.Count.ToString())
                .Replace("{affixes}", affixes.ToString())
                .Replace("{effects}", result.EquipmentEffectCount.ToString());
            onApplied?.Invoke();
            _onEquipmentChanged?.Invoke();
        }

        private void DrawPresetBar(AdventurePanel ui)
        {
            ui.Heading(_copy.Ui("ui.preset.title"));
            for (int slot = 0; slot < LobbySave.MaxPresets; slot++)
            {
                LoadoutPreset preset = _save.GetPreset(slot);
                if (preset == null && _presetEditSlot == slot) _presetEditSlot = -1;
                ui.BeginRow();
                if (_presetEditSlot == slot)
                {
                    _presetEditText = ui.TextField("preset_rename_" + slot, _presetEditText);
                    if (_presetEditText.Length > LoadoutPreset.MaxNameLength)
                    {
                        _presetEditText = _presetEditText.Substring(0, LoadoutPreset.MaxNameLength);
                    }
                    bool valid = !string.IsNullOrWhiteSpace(_presetEditText);
                    if (ui.Button(_copy.Ui("ui.preset.rename_ok"), valid))
                    {
                        var candidate = _save.Clone();
                        candidate.RenamePreset(slot, _presetEditText.Trim());
                        ui.Message = CommitLobby(candidate) ? string.Empty : _partyMsg;
                        _presetEditSlot = -1;
                        ui.EndRow();
                        GUIUtility.ExitGUI();
                    }

                    if (ui.Button(_copy.Ui("ui.preset.rename_cancel")))
                    {
                        _presetEditSlot = -1;
                        ui.EndRow();
                        GUIUtility.ExitGUI();
                    }

                    ui.EndRow();
                    continue;
                }

                ui.Label((slot + 1) + ". " + (preset != null ? preset.Name : _copy.Ui("ui.preset.empty")));
                if (preset != null && ui.Button(_copy.Ui("ui.preset.rename")))
                {
                    _presetEditSlot = slot;
                    _presetEditText = preset.Name;
                    ui.EndRow();
                    GUIUtility.ExitGUI();
                }

                if (ui.Button(_copy.Ui("ui.preset.save")))
                {
                    var candidate = _save.Clone();
                    candidate.SavePreset(slot, preset != null ? preset.Name
                        : _copy.Ui("ui.preset.default_name").Replace("{n}", (slot + 1).ToString()));
                    if (CommitLobby(candidate)) ui.Message = string.Empty; else ui.Message = _partyMsg;
                    ui.EndRow();
                    GUIUtility.ExitGUI();
                }

                bool wilderness = _fieldLoadoutContext != null &&
                    !_fieldLoadoutContext.InSafeZone &&
                    _fieldLoadoutContext.CarriedRoster != null;
                bool presetAllowed = !wilderness || _fieldLoadoutContext.CarriedRoster.IsPresetWithinCarried(preset);
                if (preset != null && ui.Button(_copy.Ui("ui.preset.apply"), presetAllowed))
                {
                    var candidate = CloneForEquipmentEdit();
                    IReadOnlyCollection<int> allowedIds = wilderness ? _fieldLoadoutContext.CarriedRoster.IdSet : null;
                    PresetApplyResult result = candidate.TryApplyPreset(slot, CraftCatalog, allowedIds);
                    if (result.Applied) candidate.ClearPendingEnchantOffer();
                    if (!result.Applied) ui.Message = _copy.Ui(wilderness ? "ui.field.preset_box_only" : "ui.preset.failed");
                    else if (!CommitLobby(candidate)) ui.Message = _partyMsg;
                    else
                    {
                        SyncRunPartyIdsFromSave();
                        ui.Message = (result.MissingCreatures + result.MissingItems == 0) ? string.Empty
                            : _copy.Ui("ui.preset.applied").Replace("{creatures}", result.MissingCreatures.ToString())
                                .Replace("{items}", result.MissingItems.ToString());
                        _onEquipmentChanged?.Invoke();
                    }
                    ui.EndRow();
                    GUIUtility.ExitGUI();
                }

                if (wilderness && preset != null && !presetAllowed)
                {
                    ui.Label(_copy.Ui("ui.field.preset_box_only"));
                }

                if (preset != null && ui.Button(_copy.Ui("ui.preset.clear")))
                {
                    var candidate = _save.Clone();
                    candidate.ClearPreset(slot);
                    if (CommitLobby(candidate)) ui.Message = string.Empty; else ui.Message = _partyMsg;
                    ui.EndRow();
                    GUIUtility.ExitGUI();
                }

                ui.EndRow();
            }
        }

        private void DrawWearerSelector(AdventurePanel ui)
        {
            string playerName = _characterModels != null && _selectedCharacterIndex < _characterModels.Entries.Count
                ? _characterModels.Entries[_selectedCharacterIndex].displayName
                : _copy.Ui("ui.craft.player");

            ui.BeginRow();
            ui.Button("● " + _copy.Ui("ui.craft.player") + " (" + playerName + ")");
            if (ui.Button(_copy.Ui("ui.paperdoll.manage_partners")))
            {
                ui.SetPage(AdventurePanel.Page.Partners);
                ui.EndRow();
                GUIUtility.ExitGUI();
            }
            ui.EndRow();
        }

        private void DrawPaperdollViewport(AdventurePanel ui)
        {
            if (_paperdollPreview?.Texture != null)
            {
                ui.Image(_paperdollPreview.Texture, 192f, 264f);
            }

            ui.BeginRow();
            if (ui.Button(_copy.Ui("ui.paperdoll.rotate_left")))
            {
                _paperdollPreview?.Rotate(-30f);
                ui.EndRow();
                GUIUtility.ExitGUI();
            }
            if (ui.Button(_copy.Ui("ui.paperdoll.rotate_right")))
            {
                _paperdollPreview?.Rotate(30f);
                ui.EndRow();
                GUIUtility.ExitGUI();
            }
            ui.EndRow();
        }

        private void DrawPaperdollSlot(AdventurePanel ui, string slot)
        {
            string equippedId = FindEquippedItem(_equipmentOwner, slot);
            if (!string.IsNullOrEmpty(equippedId))
            {
                bool hasItem = CraftCatalog.TryGetItem(equippedId, out CraftItem item);
                bool hasEntry = _save.Equipment.TryGetEntry(_equipmentOwner, slot, out EquippedItem eqEntry);
                ItemLook? look = hasEntry ? eqEntry.Look : (ItemLook?)null;
                Texture2D eqThumb = hasItem ? LiveThumbnails.GetCraftItem(item, look) : null;
                ui.BeginVisualCard(eqThumb, _copy.Ui("ui.craft.slot." + slot) + "：" + _copy.Ui(equippedId));
                if (hasItem) CraftJournal.DrawGearStats(ui, _copy, item);

                int enchantSlotToRoll = -1;
                int enchantChoiceToCommit = int.MinValue;
                IReadOnlyCollection<FieldUtility> activeUtilities = CollectActiveLobbyUtilities();
                EnchantOffer? pendingOffer = _save.PendingEnchantOffer;
                bool hasPendingForSlot = pendingOffer.HasValue &&
                    pendingOffer.Value.Owner == _equipmentOwner &&
                    pendingOffer.Value.EquipmentSlot == slot;

                if (hasEntry && hasItem && item.Equipment != null)
                {
                    int slotCount = CraftingExpansionRules.EnchantSlotCountFor(item.Equipment.Kind);
                    bool canEnchant = CraftingExpansionRules.SatisfiesSkill(activeUtilities, FieldUtility.CraftEnchantLight);
                    (string primaryMedium, string fallbackMedium) = CraftingExpansionRules.EnchantMediumIdsFor(item.Equipment.Kind, item.Tier);
                    bool hasMedium = _save.CraftStock.Count(primaryMedium) > 0 ||
                        (fallbackMedium != null && _save.CraftStock.Count(fallbackMedium) > 0);
                    ui.Label(_copy.Ui("ui.craft.enchant_section") + $" ({eqEntry.Enchants.Count}/{slotCount})");
                    for (int s = 0; s < slotCount; s++)
                    {
                        string existingText = _copy.Ui("ui.craft.enchant_empty");
                        for (int eIdx = 0; eIdx < eqEntry.Enchants.Count; eIdx++)
                        {
                            if (eqEntry.Enchants[eIdx].SlotIndex != s) continue;
                            existingText = FormatEnchantEffects(eqEntry.Enchants[eIdx].Effects, eqEntry.Enchants[eIdx].FloorElement);
                            break;
                        }
                        ui.BeginRow();
                        ui.Label($"#{s + 1}: {existingText}");
                        if (ui.Button(_copy.Ui("ui.craft.enchant_slot").Replace("{n}", (s + 1).ToString()),
                            canEnchant && hasMedium && !pendingOffer.HasValue))
                        {
                            enchantSlotToRoll = s;
                        }
                        ui.EndRow();
                    }

                    if (hasPendingForSlot)
                    {
                        EnchantOffer offer = pendingOffer.Value;
                        ui.Label(_copy.Ui("ui.craft.enchant_pick_title"));
                        string currentSummary = offer.HasExisting
                            ? FormatEnchantEffects(offer.Existing.Effects, offer.Existing.FloorElement)
                            : _copy.Ui("ui.craft.enchant_empty");
                        ui.Label(_copy.Ui("ui.craft.enchant_current").Replace("{affix}", currentSummary));
                        for (int c = 0; c < offer.Candidates.Count; c++)
                        {
                            string desc = FormatEnchantEffects(offer.Candidates[c].Effects, offer.Candidates[c].FloorElement);
                            string label = _copy.Ui("ui.craft.enchant_choice").Replace("{n}", (c + 1).ToString()) + "：" + desc;
                            if (ui.Button(label))
                            {
                                enchantChoiceToCommit = c;
                            }
                        }
                        if (ui.Button(_copy.Ui("ui.craft.enchant_keep")))
                        {
                            enchantChoiceToCommit = CraftingExpansionRules.KeepOriginalChoice;
                        }
                    }
                }

                bool uneq = ui.Button(_copy.Ui("ui.craft.unequip") + " (" + _copy.Ui("ui.craft.slot." + slot) + ")");
                ui.EndCard();

                if (enchantChoiceToCommit != int.MinValue && hasPendingForSlot)
                {
                    EnchantOffer offer = pendingOffer.Value;
                    if (enchantChoiceToCommit == CraftingExpansionRules.KeepOriginalChoice)
                    {
                        var candidate = CloneForEquipmentEdit();
                        candidate.ClearPendingEnchantOffer();
                        if (CommitLobby(candidate))
                        {
                            ui.Message = _copy.Ui("ui.craft.enchant_kept").Replace("{n}", (offer.EnchantSlotIndex + 1).ToString());
                        }
                        else
                        {
                            ui.Message = _partyMsg;
                        }
                    }
                    else
                    {
                        var candidate = CloneForEquipmentEdit();
                        bool applied = CraftingExpansionRules.TryCommitEnchantChoice(candidate.Equipment, offer, enchantChoiceToCommit);
                        if (applied) candidate.ClearPendingEnchantOffer();
                        if (applied && CommitLobby(candidate))
                        {
                            ui.Message = _copy.Ui("ui.craft.enchant_ok").Replace("{n}", (offer.EnchantSlotIndex + 1).ToString());
                            _onEquipmentChanged?.Invoke();
                        }
                        else
                        {
                            ui.Message = applied ? _partyMsg : _copy.Ui("ui.craft.enchant_failed");
                        }
                    }
                    GUIUtility.ExitGUI();
                }
                if (enchantSlotToRoll >= 0)
                {
                    var candidate = CloneForEquipmentEdit();
                    Element primaryEl = PrimaryPartyElement();
                    ulong seed = _save.LastPlanet.PlanetSeed ^ ((ulong)DeterministicSlotHash(slot) << 16) ^ (ulong)(++_enchantCounter);
                    bool ok = CraftingExpansionRules.TryBeginEnchantChoices(candidate.Equipment, _equipmentOwner, slot,
                        enchantSlotToRoll, candidate.CraftStock, CraftCatalog, activeUtilities, seed, primaryEl,
                        out EnchantOffer offer);
                    if (ok) candidate.SetPendingEnchantOffer(offer);
                    if (ok && CommitLobby(candidate))
                    {
                        ui.Message = _copy.Ui("ui.craft.enchant_pick_title");
                        _onEquipmentChanged?.Invoke();
                    }
                    else
                    {
                        ui.Message = ok ? _partyMsg : _copy.Ui("ui.craft.enchant_failed");
                    }
                    GUIUtility.ExitGUI();
                }
                if (uneq)
                {
                    var candidate = CloneForEquipmentEdit();
                    bool unequipped = candidate.Equipment.TryUnequip(_equipmentOwner, slot, candidate.CraftStock);
                    if (unequipped && candidate.PendingEnchantOffer.HasValue &&
                        candidate.PendingEnchantOffer.Value.Owner == _equipmentOwner &&
                        candidate.PendingEnchantOffer.Value.EquipmentSlot == slot)
                    {
                        candidate.ClearPendingEnchantOffer();
                    }
                    if (unequipped && CommitLobby(candidate))
                    {
                        ui.Message = string.Empty;
                        _onEquipmentChanged?.Invoke();
                    }
                    else
                    {
                        ui.Message = unequipped ? _partyMsg : _copy.Ui("ui.craft.equip_failed");
                    }
                    GUIUtility.ExitGUI();
                }
            }
            else
            {
                ui.Label(_copy.Ui("ui.craft.slot." + slot) + "：" + _copy.Ui("ui.paperdoll.empty_slot"));
            }
        }

        private string FormatEnchantEffects(IReadOnlyList<Combat.EffectSpec> effects, Element? floorElement)
        {
            if (effects == null || effects.Count == 0)
            {
                return _copy.Ui("ui.craft.enchant_empty");
            }
            var parts = new List<string>(effects.Count);
            for (int i = 0; i < effects.Count; i++)
            {
                Combat.EffectSpec ef = effects[i];
                bool scoped = ef.Type == EffectType.MasteryMod
                    || ef.Type == EffectType.ResistMod
                    || ef.Type == EffectType.CdModPercent;
                string el = !scoped ? string.Empty
                    : (ef.AnyElement ? _copy.Ui("ui.craft.any_element") : _copy.Element(ef.Element.ToString()));
                parts.Add((string.IsNullOrEmpty(el) ? string.Empty : el + " ") + _copy.Ui("ui.craft.effect." + ef.Type) + " " + ef.Delta.ToString("+0;-0;0"));
            }
            string joined = string.Join(", ", parts);
            return floorElement.HasValue ? joined + "・保底100%" : joined;
        }

        private IReadOnlyCollection<FieldUtility> CollectActiveLobbyUtilities()
        {
            var mains = new List<OwnedCreature>(_save.Party.Count);
            var subs = new List<OwnedCreature>(_save.Partners.Count);
            foreach (int id in _save.Party) mains.Add(_save.Get(id));
            if (TryBuildPartners(out PartnerLoadout _))
                foreach (PartnerPair pair in _save.Partners) subs.Add(_save.Get(pair.SubInstanceId));
            HashSet<FieldUtility> raw = FieldUtilityRules.CollectTeamUtilities(mains, subs, new GameDatabaseSpeciesLookup(_database));
            StoryProgressSnapshot lobbySnap = BuildLobbyStorySnapshot();
            bool hasHomestead = _save.Homesteads.Count > 0;
            HashSet<FieldUtility> unlocked = FieldUtilityUnlockRules.FilterUnlocked(raw, lobbySnap, hasHomestead);
            unlocked.UnionWith(FieldUtilityUnlockRules.CollectSettlementCraftUtilities(lobbySnap, hasHomestead));
            return unlocked;
        }

        private Element PrimaryPartyElement()
        {
            if (_save.Party.Count > 0)
            {
                OwnedCreature lead = _save.Get(_save.Party[0]);
                if (_database != null && _database.TryGet(lead.SpeciesId, out CreatureDef def) && def.Mastery.Count > 0)
                {
                    return def.Mastery[0].Element;
                }
            }
            return Element.Metal;
        }

        private void DrawWearerBonusSummary(AdventurePanel ui, IReadOnlyCollection<GripMode> grips)
        {
            EquipmentModifiers mods = EquipmentRules.Collect(_equipmentOwner, _save.Equipment.Snapshot(), CraftCatalog, grips,
                _combatBalance.Grips);
            if (!mods.HandsValid)
            {
                ui.Label(_copy.Ui("ui.craft.hands_invalid"));
            }

            if (_equipmentOwner == 0)
            {
                ui.Label(_copy.Ui("ui.craft.player_stats")
                    .Replace("{hp}", mods.PlayerHpPercent.ToString("+0;-0;0"))
                    .Replace("{speed}", mods.PlayerSpeedPercent.ToString("+0;-0;0"))
                    .Replace("{roll}", mods.PlayerRollPercent.ToString("+0;-0;0")));
            }

            if (mods.CreatureEffects.Count == 0 && _equipmentOwner != 0)
            {
                ui.Label(_copy.Ui("ui.paperdoll.empty_slot"));
            }
            else
            {
                foreach (Combat.EffectSpec effect in mods.CreatureEffects)
                {
                    bool scoped = effect.Type == EffectType.MasteryMod
                        || effect.Type == EffectType.ResistMod
                        || effect.Type == EffectType.CdModPercent;
                    ui.Label(_copy.Ui("ui.craft.effect")
                        .Replace("{effect}", _copy.Ui("ui.craft.effect." + effect.Type))
                        .Replace("{delta}", effect.Delta.ToString("+0;-0;0"))
                        .Replace("{element}", !scoped ? "" : effect.AnyElement ? _copy.Ui("ui.craft.any_element") : _copy.Element(effect.Element.ToString())));
                }
            }
        }

        private IReadOnlyCollection<GripMode> WearerGrips(int owner) =>
            owner == 0 ? EquipmentRules.PlayerGrips : CraftCatalog.GripsOf(_save.Get(owner).SpeciesId);

        private string FindEquippedItem(int owner, string slot)
        {
            foreach (EquippedItem entry in _save.Equipment.Snapshot())
            {
                if (entry.Owner == owner && entry.Slot == slot)
                {
                    return entry.Item;
                }
            }
            return string.Empty;
        }

        private static readonly string[] PaperdollSlots =
        {
            EquipmentSlots.MainHand, EquipmentSlots.OffHand, EquipmentSlots.Head, EquipmentSlots.Upper,
            EquipmentSlots.Hands, EquipmentSlots.Lower, EquipmentSlots.Accessory,
        };

        private readonly StringBuilder _gearKeyBuilder = new StringBuilder();
        private string _previewGearKey;
        private List<PaperdollGear> _previewGear = new List<PaperdollGear>();

        // REQ: gear-looks.md#外觀與數值 — each worn copy is drawn from its own look tag. Sampling runs only when the
        // worn set changes, not on every OnGUI pass.
        private IReadOnlyList<PaperdollGear> EquippedGear(int owner)
        {
            _gearKeyBuilder.Clear().Append(owner);
            foreach (string slot in PaperdollSlots)
            {
                if (!_save.Equipment.TryGetEntry(owner, slot, out EquippedItem entry)) continue;
                _gearKeyBuilder.Append('|').Append(slot).Append(':').Append(entry.Item).Append(':').Append(entry.Look.Origin.PlanetTypeId)
                    .Append(':').Append(entry.Look.Origin.PlanetSeed).Append(':').Append(entry.Look.Seed);
            }
            string key = _gearKeyBuilder.ToString();
            if (key == _previewGearKey) return _previewGear;

            _previewGearKey = key;
            _previewGear = new List<PaperdollGear>();
            foreach (string slot in PaperdollSlots)
            {
                if (!_save.Equipment.TryGetEntry(owner, slot, out EquippedItem entry)) continue;
                // An item dropped from the catalog has no kind to draw; the slot UI still lists it by id.
                if (!CraftCatalog.TryGetItem(entry.Item, out CraftItem item) || item.Equipment == null) continue;
                GearLookSpec spec = GearLooks.ForCopy(GearLooks.KindFor(item.Equipment), entry.Look);
                _previewGear.Add(new PaperdollGear(slot, slot + ":" + entry.Item + ":" + entry.Look.Origin.PlanetTypeId + ":" +
                    entry.Look.Origin.PlanetSeed + ":" + entry.Look.Seed, spec));
            }
            return _previewGear;
        }

        private void UpdatePaperdollPreview(IReadOnlyList<PaperdollGear> gear)
        {
            _paperdollPreview ??= new PaperdollPreview(_toonShader, _sceneryShader, _creatureModels, _assetOverrides);
            if (_equipmentOwner == 0)
            {
                CharacterModelEntry? entry = _characterModels != null && _selectedCharacterIndex >= 0
                    && _selectedCharacterIndex < _characterModels.Entries.Count
                    ? _characterModels.Entries[_selectedCharacterIndex]
                    : (CharacterModelEntry?)null;
                _paperdollPreview.SetPlayerTarget(
                    entry?.prefab,
                    entry?.animatorController,
                    entry?.id ?? "capsule",
                    gear);
            }
            else
            {
                OwnedCreature owned = _save.Get(_equipmentOwner);
                _database.TryGet(owned.SpeciesId, out CreatureDef def);
                _paperdollPreview.SetCreatureTarget(def, _equipmentOwner, gear);
            }

            _paperdollPreview.SyncPose();
        }
    }
}
