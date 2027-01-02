using System;
using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.Codex;
using Cosmimera.Core.Random;
using Cosmimera.Creatures;
using Cosmimera.Crafting;
using Cosmimera.Food;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.Player;
using Cosmimera.Save;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class RunSession
    {
        private AdventurePanel _journal;
        private CodexPanel _codex;
        private QuestJournalView _questJournal;
        private SystemSettingsPanel _systemSettingsPanel;
        private float _lastUnstuckSec = -100f;
        private readonly HashSet<int> _codexEncountered = new HashSet<int>();
        private InputAction _journalAction;
        private InputAction _codexAction;
        private InputAction _mapAction;
        private InputAction _portalAction;
        private InputAction _homesteadBuildAction;
        private InputActionMap _globalInput;
        private InputAction _commandModifierAction;
        private InputHints _inputHints;
        private float _previousTimeScale;
        private bool _previousPlayerInput;
        private CursorLockMode _previousCursorLock;
        private bool _previousCursorVisible;
        private FoodCatalog _foodCatalog;
        private readonly FoodInventory _foodInventory = new FoodInventory();
        private readonly ActiveFoodBuffs _foodBuffs = new ActiveFoodBuffs();
        private readonly GearMaintenanceTracker _gearMaintenance = new GearMaintenanceTracker();
        private readonly TrapManager _traps = new TrapManager();
        private readonly List<GatheredStack> _gathered = new List<GatheredStack>();
        private readonly List<Combatant> _foodTargets = new List<Combatant>(6);
        private readonly Dictionary<string, Queue<(CookingQuality Quality, bool FreshField)>> _foodQualities =
            new Dictionary<string, Queue<(CookingQuality Quality, bool FreshField)>>();
        private readonly HashSet<FieldUtility> _utilities = new HashSet<FieldUtility>();
        private readonly HashSet<FieldUtility> _enhancedUtilities = new HashSet<FieldUtility>();
        private readonly HashSet<FieldUtility> _lockedUtilities = new HashSet<FieldUtility>();
        private readonly HashSet<FieldUtility> _enabledUtilities = new HashSet<FieldUtility>();

        internal bool HasActiveUtilityForTests(FieldUtility utility) => _utilities.Contains(utility);
        internal bool HasEnhancedUtilityForTests(FieldUtility utility) => _enhancedUtilities.Contains(utility);
        internal bool HasLockedUtilityForTests(FieldUtility utility) => _lockedUtilities.Contains(utility);

        private bool IsFieldUtilityUnlockedForRun(FieldUtility utility)
        {
            if (utility == FieldUtility.None) return false;
            // Standalone unit/PlayMode fixtures without a LobbySave keep direct utility testing;
            // save-backed sessions enforce P4-11 / GD-04 unlock gating (trials + settlement/homestead crafting).
            if (_setup.Services?.Save == null) return true;
            bool hasHomestead = _setup.Services.Save.Homesteads.Count > 0;
            return FieldUtilityUnlockRules.IsUnlocked(utility, BuildStorySnapshot(), hasHomestead);
        }

        internal void RebuildActiveUtilities()
        {
            var raw = new HashSet<FieldUtility>();
            foreach (CreatureDef creature in _setup.Party)
            {
                if (creature.FieldUtility != FieldUtility.None) raw.Add(creature.FieldUtility);
            }

            if (_setup.Partners != null && _setup.Database != null)
            {
                var mains = new List<OwnedCreature>();
                var subs = new List<OwnedCreature>();
                foreach (int main in _setup.Partners.Mains)
                {
                    mains.Add(OwnedAtDeparture(main));
                    foreach (int sub in _setup.Partners.SubsOf(main))
                    {
                        subs.Add(OwnedAtDeparture(sub));
                    }
                }
                raw.UnionWith(FieldUtilityRules.CollectTeamUtilities(mains, subs,
                    new GameDatabaseSpeciesLookup(_setup.Database)));
            }

            _utilities.Clear();
            _enhancedUtilities.Clear();
            _lockedUtilities.Clear();
            foreach (FieldUtility u in raw)
            {
                if (IsFieldUtilityUnlockedForRun(u))
                {
                    _utilities.Add(u);
                }
                else
                {
                    _lockedUtilities.Add(u);
                }
            }

            if (_setup.Services?.Save != null)
            {
                _enhancedUtilities.UnionWith(FieldUtilityUnlockRules.FilterEnhanced(_utilities, BuildStorySnapshot()));
            }

            SyncEnabledUtilitiesWithRoster();
            ApplyUtilities();
        }
        private readonly HashSet<Element> _partyElements = new HashSet<Element>();
        private readonly HashSet<int> _overloadUnlocked = new HashSet<int>();
        private TeamUtilityModifiers _utilityModifiers;
        private Pcg32 _foodRng;
        private bool _showLockedGathering;
        private readonly List<string> _pot = new List<string>(PotCookingRules.MaxPotSize);
        private CookingMethod _potMethod = CookingMethod.Grill;
        private FieldCarriedRoster _carriedRoster;
        private readonly Dictionary<int, int> _carriedHpBySaveId = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _carriedMaxHpBySaveId = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _carriedExpBySaveId = new Dictionary<int, int>();
        private bool _campfireReviveUsed;
        private readonly HashSet<int> _stolenWildUnits = new HashSet<int>();
        private readonly List<DestructibleCandidate> _obstacleScratch = new List<DestructibleCandidate>(16);
        private bool _hasCampBeacon;
        private float3 _campBeaconDir;
        private float _campBeaconAltM;

        private EncounterUnit AddEquippedPartyCreature(int slot)
        {
            var moves = new List<MoveDef>();
            var traits = new List<TraitDef>();
            var partnerFieldMoves = new List<MoveDef>();
            var partnerFieldTraits = new List<TraitDef>();
            MoveDef mainFieldMove = null;
            TraitDef mainFieldTrait = null;
            CreatureDef mainDef = _setup.Party[slot];
            if (_setup.Database != null && mainDef.FieldUtility != FieldUtility.None)
            {
                if (FieldUtilityRules.GetKind(mainDef.FieldUtility) == FieldUtilityKind.Move
                    && _setup.Database.TryGetFieldUtilityMove(mainDef.FieldUtility, out MoveDef fuMove))
                {
                    mainFieldMove = fuMove;
                }
                else if (FieldUtilityRules.GetKind(mainDef.FieldUtility) == FieldUtilityKind.Trait
                    && _setup.Database.TryGetFieldUtilityTrait(mainDef.FieldUtility, out TraitDef fuTrait))
                {
                    mainFieldTrait = fuTrait;
                }
            }

            bool overload = false;
            if (_setup.Partners != null)
            {
                Core.Contracts.Contract.Requires(_setup.Database != null && _setup.Owned != null,
                    "equipped runs need database and owned individuals");
                foreach (int subId in _setup.Partners.SubsOf(_setup.PartyIds[slot]))
                {
                    OwnedCreature sub = OwnedAtDeparture(subId);
                    CreatureDef def = RequireCreature(sub.SpeciesId);
                    if (sub.Vessel == VesselKind.TalismanCard)
                    {
                        moves.Add(def.SignatureMove);
                        if (def.FieldUtility != FieldUtility.None
                            && FieldUtilityRules.GetKind(def.FieldUtility) == FieldUtilityKind.Move
                            && _setup.Database.TryGetFieldUtilityMove(def.FieldUtility, out MoveDef subFuMove))
                        {
                            partnerFieldMoves.Add(subFuMove);
                        }
                    }
                    else if (sub.Vessel == VesselKind.GlassBead)
                    {
                        traits.Add(def.Trait);
                        if (def.FieldUtility != FieldUtility.None
                            && FieldUtilityRules.GetKind(def.FieldUtility) == FieldUtilityKind.Trait
                            && _setup.Database.TryGetFieldUtilityTrait(def.FieldUtility, out TraitDef subFuTrait))
                        {
                            partnerFieldTraits.Add(subFuTrait);
                        }
                    }
                    else overload = true;
                }
            }
            EncounterUnit unit = _encounter.AddEquippedCreature(mainDef, moves, traits, StartAnchorDirection(),
                _progression.LevelOf(_partyExp[slot]), mainFieldMove, partnerFieldMoves, mainFieldTrait, partnerFieldTraits);
            _encounter.SetHarvestUtilities(unit.Id, HarvestUtilitiesOf(slot));
            var combinedEffects = new List<EffectSpec>();
            var cubeFloors = new List<Element>();
            if (_setup.Owned != null && _setup.PartyIds != null && slot < _setup.PartyIds.Count)
            {
                OwnedCreature mainOwned = OwnedAtDeparture(_setup.PartyIds[slot]);
                CreatureAffixRules.CollectMainEffects(mainOwned.Affix, combinedEffects, cubeFloors);
            }

            if (_setup.Partners != null)
            {
                int cubeIndex = 0;
                foreach (int subId in _setup.Partners.SubsOf(_setup.PartyIds[slot]))
                {
                    OwnedCreature sub = OwnedAtDeparture(subId);
                    CreatureAffixRules.CollectPartnerEffects(sub.Affix, combinedEffects);
                    if (sub.Vessel != VesselKind.MagicCube) continue;
                    // REQ: crafting.md#魔術方塊副手 — 1st cube unlocks overload only; 2nd+ grants full-strength accessory-style effects.
                    if (!CraftingExpansionRules.CubeGrantsPartnerEffects(cubeIndex++)) continue;
                    CreatureDef cubeDef = RequireCreature(sub.SpeciesId);
                    Core.Contracts.Contract.Requires(cubeDef.Mastery.Count > 0, "cube sub species has no mastery element");
                    ElementValue strongest = cubeDef.Mastery[0];
                    foreach (ElementValue m in cubeDef.Mastery) if (m.Value > strongest.Value) strongest = m;
                    var resists = new int[10];
                    for (int e = 0; e < 10; e++) resists[e] = cubeDef.GetResist((Element)e);
                    IReadOnlyList<EffectSpec> grant = CraftingExpansionRules.CubePartnerEffects(strongest.Element, resists);
                    if (combinedEffects.Count + grant.Count > EffectBook.MaxEquipmentEffects) continue;
                    combinedEffects.AddRange(grant);
                    if (!cubeFloors.Contains(strongest.Element)) cubeFloors.Add(strongest.Element);
                }
            }
            unit.Combatant.Book.SetEquipmentEffects(combinedEffects);
            foreach (Element floorElement in cubeFloors) unit.Combatant.SetElementMasteryFloor(floorElement, true);
            if (_setup.PartyIds != null && slot < _setup.PartyIds.Count)
            {
                _unitSaveIds[unit.Id] = _setup.PartyIds[slot];
            }
            if (overload) _overloadUnlocked.Add(unit.Id);
            return unit;
        }

        private OwnedCreature OwnedAtDeparture(int id)
        {
            foreach (OwnedCreature creature in _setup.Owned) if (creature.InstanceId == id) return creature;
            throw new InvalidOperationException("Departure loadout refers to an unowned creature: " + id);
        }

        private CreatureDef RequireCreature(string id)
        {
            if (_setup.Database.TryGet(id, out CreatureDef def)) return def;
            throw new InvalidOperationException("Departure species is missing: " + id);
        }

        private void ConfigureJournal()
        {
            if (_setup.Codex != null) _outcome.Codex.Merge(_setup.Codex);
            if (_setup.DiscoveredRecipes != null) _outcome.DiscoveredRecipes.UnionWith(_setup.DiscoveredRecipes);
            foreach (CreatureDef creature in _setup.Party) EncyclopediaCatalog.RecordOwned(_outcome.Codex, creature);
            if (_setup.Database != null && _setup.Owned != null)
                foreach (OwnedCreature creature in _setup.Owned)
                    if (_setup.Database.TryGet(creature.SpeciesId, out CreatureDef definition))
                        EncyclopediaCatalog.RecordOwned(_outcome.Codex, definition);
            _globalInput = _actions.FindActionMap("DemoGlobal", true).Clone();
            _journalAction = _globalInput.FindAction("Journal", true);
            _codexAction = _globalInput.FindAction("Codex", true);
            _mapAction = _globalInput.FindAction("Map", throwIfNotFound: false);
            _boxAction = _globalInput.FindAction("CreatureBox", throwIfNotFound: false);
            _portalAction = _globalInput.FindAction("StarPortal", throwIfNotFound: false);
            _homesteadBuildAction = _globalInput.FindAction("HomesteadBuild", throwIfNotFound: false);
            _commandModifierAction = _actions.FindAction("Player/CommandModifier", true);
            ConfigureHomesteadBuildInput();
            _inputHints = _buildInput != null
                ? new InputHints(_actions.FindActionMap("Player", true), _runInput, _combatInput, _menuInput, _globalInput, _buildInput)
                : new InputHints(_actions.FindActionMap("Player", true), _runInput, _combatInput, _menuInput, _globalInput);
            if (isActiveAndEnabled) _globalInput.Enable();
            _foodCatalog = FoodCatalog.CreateDefault();
            if (_setup.FoodPantry != null)
            {
                for (int i = 0; i < _setup.FoodPantry.Count; i++)
                {
                    FoodStack s = _setup.FoodPantry[i];
                    _foodInventory.AddIngredient(s.Id, s.Quantity);
                }
            }
            if (_setup.BentoBox != null)
            {
                for (int i = 0; i < _setup.BentoBox.Count; i++)
                {
                    FoodStack s = _setup.BentoBox[i];
                    if (!_foodCatalog.TryGetFood(s.Id, out _) && PotCookingRules.TryParseFreeDish(s.Id, out FoodItemSpec parsed))
                    {
                        _foodCatalog.RegisterFood(parsed);
                    }
                    _foodInventory.AddFood(s.Id, s.Quantity);
                }
            }
            _foodRng = new Pcg32(_setup.Seed, 'F');
            foreach (CreatureDef creature in _setup.Party)
            {
                foreach (ElementValue mastery in creature.Mastery) _partyElements.Add(mastery.Element);
            }
            if (_setup.Partners != null)
            {
                foreach (int main in _setup.Partners.Mains)
                {
                    foreach (int sub in _setup.Partners.SubsOf(main))
                    {
                        OwnedCreature creature = OwnedAtDeparture(sub);
                        _outcome.PartnerExp.Add(sub, creature.Exp);
                    }
                }
            }
            RebuildActiveUtilities();
            InitializeCarriedRoster();
            if (_setup.Database != null) _codex = new CodexPanel(_setup.Database, _copy, OwnsSpecies, _setup.Portraits, _outcome.Codex,
                _foodCatalog, _outcome.DiscoveredRecipes.Contains, Thumbnails());
        }

        private void InitializeCarriedRoster()
        {
            if (_setup.Services?.Save != null)
            {
                _carriedRoster = FieldCarriedRoster.FromLoadout(
                    _setup.Services.Save,
                    _setup.Services.UnlockedPartnerSlots());
                return;
            }

            if (_setup.PartyIds != null && _setup.PartyIds.Count > 0)
            {
                var pairs = new List<PartnerPair>();
                int unlocked = _setup.Partners?.UnlockedSubsPerMain ?? PartnerLoadout.MaxSubsPerMain;
                if (_setup.Partners != null)
                {
                    foreach (int mainId in _setup.Partners.Mains)
                    {
                        foreach (int subId in _setup.Partners.SubsOf(mainId))
                        {
                            pairs.Add(new PartnerPair(mainId, subId));
                        }
                    }
                }
                _carriedRoster = FieldCarriedRoster.FromIds(_setup.PartyIds, pairs, unlocked);
                return;
            }

            _carriedRoster = FieldCarriedRoster.FromIds(Array.Empty<int>(), Array.Empty<PartnerPair>(), 0);
        }

        private bool OwnsSpecies(string species)
        {
            if (_setup.Owned != null)
                foreach (OwnedCreature creature in _setup.Owned) if (creature.SpeciesId == species) return true;
            foreach (var capture in _outcome.Captured) if (capture.speciesId == species) return true;
            return false;
        }

        private bool ReadJournalInput()
        {
            if (_serviceOverlayOpen)
            {
                if (_menuCancel != null && _menuCancel.WasPressedThisFrame() && !(_serviceOverlay?.EditingText ?? false))
                {
                    CloseServiceOverlay();
                }
                else
                {
                    _serviceOverlay?.ReadInput(_menuInput);
                }
                return true;
            }

            if (ReadCreatureBoxInput())
            {
                return true;
            }

            if (ReadStarPortalInput())
            {
                return true;
            }

            if (ReadWorldMapInput())
            {
                return true;
            }

            if (_journal != null)
            {
                // Start / Select / I / K close the open journal (when not typing in search).
                if (_menuCancel.WasPressedThisFrame() ||
                    (!_journal.EditingText &&
                        (PressedWithoutCommand(_journalAction) ||
                         (_codexAction.WasPressedThisFrame() && _codexAction.activeControl?.device is Keyboard)))) CloseJournal();
                else
                {
                    _journal.ReadInput(_menuInput);
                    _journal?.Draw(DrawJournal, CloseJournal);
                }
                return true;
            }
            if (_interactTarget < 0 && _journalAction != null)
            {
                if (PressedWithoutCommand(_journalAction)) { OpenJournal(); return true; }
                if (_codexAction.WasPressedThisFrame() && (_team == null || !_team.InCombat)) { OpenJournal(AdventurePanel.Page.Codex); return true; }
            }
            return false;
        }

        private void OpenJournal(AdventurePanel.Page page = AdventurePanel.Page.Partners)
        {
            if (_serviceOverlayOpen || _journal != null || !_started || _ended || _interactTarget >= 0) return;
            _journal = new AdventurePanel(_copy, page);
            _characterAnimDriver?.SetUnscaledAnimation(true);
            _characterAnimDriver?.SetBackpackOpen(true);
            _previousTimeScale = Time.timeScale;
            _previousPlayerInput = _rig.Input.enabled;
            _previousCursorLock = Cursor.lockState;
            _previousCursorVisible = Cursor.visible;
            _rig.Input.enabled = false;
            _rig.Character.SetInput(Vector2.zero, _rig.Character.Facing, false, false);
            _rollRequested = false;
            _overloadRequested = false;
            _abandonArmedUntilMs = -1;
            _runInput.Disable();
            _menuInput.Enable();
            Time.timeScale = 0;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            _journal.Draw(DrawJournal, CloseJournal);
        }

        private void CloseJournal()
        {
            if (_journal == null) return;
            _systemSettingsPanel?.Dispose();
            _journal.Dispose();
            _journal = null;
            _characterAnimDriver?.SetBackpackOpen(false);
            _characterAnimDriver?.SetUnscaledAnimation(false);
            Time.timeScale = _previousTimeScale;
            Cursor.lockState = _previousCursorLock;
            Cursor.visible = _previousCursorVisible;
            _menuInput?.Disable();
            if (_rig?.Input != null) _rig.Input.enabled = _previousPlayerInput;
            if (isActiveAndEnabled && !_ended) _runInput?.Enable();
        }

        private void DrawJournal(AdventurePanel ui)
        {
            switch (ui.Current)
            {
                case AdventurePanel.Page.Partners:
                    if (_setup.Services != null)
                    {
                        bool inSafeZone = IsPlayerInSafeZone();
                        ui.Heading(_copy.Ui("ui.box.title"));
                        ui.Label(inSafeZone
                            ? _copy.Ui("ui.box.safe_zone_badge") + " · " + CurrentSafeZoneSettlementName()
                            : _copy.Ui("ui.box.safe_zone_only"));
                        if (ui.Button(_copy.Ui("ui.box.open_btn"), inSafeZone))
                        {
                            TryOpenCreatureBox();
                            return;
                        }

                        bool allowEdit = (_team == null || !_team.InCombat) && !_setup.IsBeginnerQuest;
                        _setup.Services.DrawPartnersTab(
                            ui,
                            allowEdit,
                            () => RefreshLiveLoadoutFromSave(fromSafeZone: inSafeZone),
                            BuildFieldLoadoutUiContext(inSafeZone));
                    }
                    else
                    {
                        ui.Heading(_copy.Ui("ui.journal.tab.Partners"));
                        ui.Label(_copy.Ui("ui.partner.lobby_only"));
                        for (int i = 0; i < _partyUnits.Count; i++)
                        {
                            EncounterUnit unit = _encounter.Units[_partyUnits[i]];
                            ui.Heading(_copy.Name(unit.Def.Id));
                            if (_setup.Partners == null) continue;
                            foreach (int subId in _setup.Partners.SubsOf(_setup.PartyIds[i]))
                            {
                                OwnedCreature sub = OwnedAtDeparture(subId);
                                CreatureDef def = RequireCreature(sub.SpeciesId);
                                ui.Label(_copy.Name(sub.SpeciesId) + " · " + _copy.Ui("ui.vessel." + VesselKey(sub.Vessel)) + " → " +
                                    (sub.Vessel == VesselKind.TalismanCard ? _copy.Name(def.SignatureMove.Id)
                                    : sub.Vessel == VesselKind.GlassBead ? _copy.Name(def.Trait.Id) : _copy.Ui("ui.partner.overload")));
                            }
                        }
                    }
                    break;
                case AdventurePanel.Page.Items:
                    DrawItems(ui);
                    if (_setup.Services != null && !_setup.IsBeginnerQuest && (_team == null || !_team.InCombat))
                    {
                        bool inSafeZone = IsPlayerInSafeZone();
                        _setup.Services.DrawEquipmentTab(
                            ui,
                            () => RefreshLiveLoadoutFromSave(fromSafeZone: inSafeZone),
                            BuildFieldLoadoutUiContext(inSafeZone),
                            candidate => candidate.CraftStock.CopyFrom(_craftInventory));
                    }
                    break;
                case AdventurePanel.Page.Skills: DrawSkills(ui); break;
                case AdventurePanel.Page.Codex:
                    if (_codex != null) _codex.Draw(ui);
                    else ui.Label(_copy.Ui("ui.journal.empty"));
                    break;
                case AdventurePanel.Page.Quests:
                    DrawQuestsTab(ui);
                    break;
                case AdventurePanel.Page.System:
                    DrawSystemTab(ui);
                    break;
            }
        }

        private void DrawQuestsTab(AdventurePanel ui)
        {
            _questJournal ??= new QuestJournalView();
            StoryProgressSnapshot snapshot = BuildStorySnapshot();
            PlanetSize maxUnlocked = ResolveUnlockedPlanetSize(_setup.Services?.Save);
            string navSummary = FormatActiveNavigationSummaryForJournal();
            _questJournal.Draw(
                ui,
                _copy,
                snapshot,
                maxUnlocked,
                StoryFriendDisplayName(),
                StoryRivalDisplayName(),
                navSummary,
                questId =>
                {
                    if (SetTrackedQuestFromUi(questId, out string error))
                    {
                        ui.Message = string.IsNullOrEmpty(questId)
                            ? _copy.Ui("ui.quests.nav_restored")
                            : _copy.Ui("ui.quests.nav_updated");
                    }
                    else if (!string.IsNullOrEmpty(error))
                    {
                        ui.Message = error;
                    }
                });
        }

        internal void ApplyPerformancePreset(PerformancePreset preset)
        {
            _grassField?.ApplyPerformancePreset(preset);
            if (_atmosphere != null)
            {
                _atmosphere.VolumetricTier = preset switch
                {
                    PerformancePreset.Desktop60 => VolumetricTier.Pc,
                    PerformancePreset.SteamDeck800p => VolumetricTier.Deck,
                    _ => VolumetricTier.Off,
                };
            }

            if (_rig?.Camera != null)
            {
                var camData = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(_rig.Camera);
                if (camData != null)
                {
                    camData.antialiasing = CameraAntialiasing.For(preset == PerformancePreset.Desktop60 ? "PC" : "SteamDeck");
                }
            }

            if (_weatherView != null)
            {
                _weatherView.AmbientParticleScale = preset switch
                {
                    PerformancePreset.Desktop60 => 1f,
                    PerformancePreset.SteamDeck800p => 0.55f,
                    _ => 0.25f,
                };
            }

            _landmarkLodQualityScale = preset switch
            {
                PerformancePreset.Desktop60 => 1f,
                PerformancePreset.SteamDeck800p => 0.75f,
                _ => 0.55f,
            };
        }

        internal void ApplyUserSettings(UserSettings settings)
        {
            if (settings == null) return;
            SystemSettingsApplier.ApplyCamera(settings, _rig?.CameraRig, _rig?.Camera);
            SystemSettingsApplier.ApplyAccessibility(settings, _hitFeel, _feedback);
            SystemSettingsApplier.ApplyAudioBuses(settings, BgmPlayer.Instance, _feedback, _dungeonAudio);
            ApplyPerformancePreset(settings.PerformancePreset);
            _proHudMode = settings.ProHudEnabled;
            _hud?.SetProHud(_proHudMode);
            if (_inputHints != null)
            {
                _inputHints.GlyphStyle = settings.GlyphStyle;
                _inputHints.InvalidateCache();
            }
            _hudControlsGamepad = -1;
            _hudJournalGamepad = -1;
            _hudKeyPromptMode = int.MinValue;
        }

        internal bool TryEmergencyUnstuck(out string feedback)
        {
            if (_rig == null || _rig.Character == null)
            {
                feedback = "角色尚未生成，無法執行脫困。";
                return false;
            }

            Rigidbody body = _rig.Character.GetComponent<Rigidbody>();
            if (body == null)
            {
                feedback = "找不到角色物理剛體，無法執行脫困。";
                return false;
            }

            bool inLockedDuel = _encounter != null &&
                (_encounter.HasActiveTrainerBattle || HasActiveBeginnerTrainerBattle || _activeEncounterTrainerId >= 0);

            var anchors = new List<float3>(12);
            if (_hasCampBeacon && math.lengthsq(_campBeaconDir) > 1e-6f)
            {
                anchors.Add(math.normalize(_campBeaconDir));
            }
            if (_layout?.Settlements != null)
            {
                for (int i = 0; i < _layout.Settlements.Count; i++)
                {
                    float3 c = _layout.Settlements[i].Center;
                    if (math.lengthsq(c) > 1e-6f) anchors.Add(math.normalize(c));
                }
            }
            anchors.Add(StartAnchorDirection());

            float now = Time.unscaledTime;
            bool ok = SystemSettingsApplier.TryExecuteUnstuck(
                body,
                anchors,
                _rig.Config.Radius,
                _groundAltitudeAt,
                now,
                ref _lastUnstuckSec,
                inLockedDuel);

            if (ok)
            {
                feedback = "已傳送至最近的安全地標！";
                return true;
            }

            if (inLockedDuel)
            {
                feedback = "訓練家／BOSS 對戰鎖定中，無法使用緊急脫困。";
                return false;
            }

            float waitSec = Mathf.Max(1f, Mathf.Ceil(SphericalUnstuckRules.CooldownSeconds - (now - _lastUnstuckSec)));
            feedback = $"緊急脫困冷卻中，請於 {waitSec:0} 秒後再試。";
            return false;
        }

        private void DrawSystemTab(AdventurePanel ui)
        {
            _systemSettingsPanel ??= new SystemSettingsPanel();
            UserSettings settings = _setup.Services?.Settings;
            bool canManualSave = _setup.Services != null && _setup.IsLobbyPlanet && (_team == null || !_team.InCombat);
            bool canReturnMain = !_setup.IsLobbyPlanet && !_setup.IsBeginnerQuest;

            _systemSettingsPanel.Draw(
                ui,
                _copy,
                settings,
                _setup.Services?.InputActions ?? _actions,
                saveAndApply: () =>
                {
                    if (_setup.Services != null)
                    {
                        _setup.Services.SaveAndApplySettings();
                    }
                    else if (settings != null)
                    {
                        ApplyUserSettings(settings);
                    }
                },
                onCycleLanguage: _setup.Services == null ? null : () =>
                {
                    _copy = _setup.Services.CycleLanguage();
                    _hudControlsGamepad = -1;
                    _hudJournalGamepad = -1;
                    _hudBoxState = -1;
                    _hudPortalState = -1;
                    _hudBuildState = -1;
                    _hudBuildBarInitialized = false;
                    _hudKeyPromptMode = int.MinValue;
                    _hudTutorialGamepad = -1;
                    _cachedReadyDetail1 = _cachedReadyDetail2 = _cachedReadyDetail3 = _cachedReadyDetail4 = null;
                    CloseJournal();
                    OpenJournal(AdventurePanel.Page.System);
                },
                onOpenSaveSlots: _setup.Services == null ? null : () =>
                {
                    CloseJournal();
                    _setup.Services.OpenSaveSlots();
                },
                onOpenTitle: _setup.Services == null ? null : () =>
                {
                    CloseJournal();
                    _setup.Services.OpenTitleScreen();
                },
                onOpenDevSaves: _setup.Services == null ? null : () =>
                {
                    CloseJournal();
                    _setup.Services.OpenDevTestSaves();
                },
                onQuit: () =>
                {
                    if (_setup.Services != null) _setup.Services.QuitGame();
                    else Application.Quit();
                },
                showManualSave: canManualSave,
                onManualSave: () =>
                {
                    LobbySave candidate = _setup.Services.Save.Clone();
                    candidate.CraftStock.CopyFrom(_craftInventory);
                    candidate.ReplaceFoodPantry(_foodInventory.SnapshotIngredients());
                    candidate.ReplaceBentoBox(FoodPantryRules.TrimToBentoCap(_foodInventory.SnapshotFoods(), _foodCatalog));
                    bool ok = _setup.Services.CommitSave(candidate, out string err) &&
                              TryEmitCheckpoint(SaveCheckpointKind.OverworldAuto);
                    ui.Message = ok ? "進度已儲存至主世界！" : (string.IsNullOrEmpty(err) ? "存檔失敗" : err);
                },
                showReturnToMainWorld: canReturnMain,
                onReturnToMainWorld: () =>
                {
                    CloseJournal();
                    _outcome.TravelToLobbyPlanet = true;
                    End(true, false);
                },
                showUnstuck: true,
                onUnstuck: () =>
                {
                    TryEmergencyUnstuck(out string msg);
                    return msg;
                },
                onOpenAchievements: _setup.Services == null ? null : () =>
                {
                    CloseJournal();
                    _setup.Services.OpenAchievements();
                },
                onExportDiagnostics: _setup.Services == null ? null : () =>
                {
                    bool ok = _setup.Services.ExportDiagnosticBundle(out string path);
                    ui.Message = ok ? $"已匯出診斷報告（已脫敏）：{path}" : "診斷報告匯出失敗。";
                },
                onOpenCredits: _setup.Services == null ? null : () =>
                {
                    CloseJournal();
                    _setup.Services.OpenCreditsAndLicenses();
                });
        }

        private void DrawItems(AdventurePanel ui)
        {
            ui.Heading(_copy.Ui("ui.journal.tab.Items"));
            DrawReviveConsumables(ui);
            DrawCraftedItems(ui);
            ui.Label(_copy.Ui("ui.items.run_stock"));
            foreach (VesselKind vessel in Enum.GetValues(typeof(VesselKind)))
            {
                Texture2D vThumb = Thumbnails().GetVessel(vessel);
                ui.BeginVisualCard(vThumb, (_vessel == vessel ? "● " : "") + _copy.Ui("ui.vessel." + VesselKey(vessel)));
                bool picked = ui.Button(_vessel == vessel ? "已選擇此器皿" : "切換使用");
                ui.EndCard();
                if (!picked) continue;
                _vessel = vessel;
                _craftedVessel = null;
                GUIUtility.ExitGUI();
            }
            bool canCapture = FindCaptureTarget(CaptureReachM) >= 0;
            if (!canCapture) ui.Label(_copy.Ui("ui.items.no_capture_target"));
            if (ui.Button(_copy.Ui("ui.items.capture"), canCapture))
            { TryCapture(); ui.Message = _toast; GUIUtility.ExitGUI(); }
            foreach (MaterialStack stack in _outcome.Materials)
            {
                Texture2D mThumb = Thumbnails().GetElementalMaterial(stack.Key);
                ui.BeginVisualCard(mThumb, _copy.Material(stack.Key) + " ×" + stack.Qty);
                ui.EndCard();
            }
            ui.Label($"成品便當：{_foodInventory.TotalFoodCount()}/{FoodPantryRules.MaxBentoCarryCount} 份（跨場保留上限 {FoodPantryRules.MaxBentoCarryCount} 份；野外現做享品質與 +{FoodPantryRules.FieldFreshHealBonusPercent}% 回復加成）");
            bool anyFood = false;
            foreach (IngredientSpec ingredient in _foodCatalog.Ingredients)
            {
                int count = _foodInventory.CountIngredient(ingredient.Id);
                if (count == 0) continue;
                anyFood = true;
                Texture2D iThumb = Thumbnails().GetIngredient(ingredient);
                ui.BeginVisualCard(iThumb, _copy.Ui(ingredient.Id) + $" ×{count}", $"生食回復 HP +{ingredient.RawHealPercent}%");
                bool ate = ui.Button(_copy.Ui("ui.items.eat"), ingredient.IsEdibleRaw);
                ui.EndCard();
                if (ate)
                {
                    EatIngredient(ingredient);
                    GUIUtility.ExitGUI();
                }
            }
            foreach (FoodItemSpec food in _foodCatalog.Foods)
            {
                int count = _foodInventory.CountFood(food.Id);
                if (count == 0) continue;
                anyFood = true;
                Texture2D fThumb = Thumbnails().GetFood(food);
                ui.BeginVisualCard(fThumb, FoodName(food) + $" ×{count}", FoodDescription(food));
                bool ate = ui.Button(_copy.Ui("ui.items.eat"));
                ui.EndCard();
                if (ate)
                { EatFood(food); GUIUtility.ExitGUI(); }
            }
            if (!anyFood) ui.Label(_copy.Ui("ui.items.empty_food"));
        }

        private string FoodDescription(FoodItemSpec food) => _copy.Ui("food.target." + food.Target) + " · " +
            _copy.Ui("ui.items.heal") + $" {food.Effect.CreatureHealPercent}% / {food.Effect.PlayerHealPercent}% · " +
            _copy.Ui("ui.items.revive") + $" {food.Effect.RevivePercent}% · {food.Effect.DurationMs / 1000}s";

        private void EatIngredient(IngredientSpec ingredient)
        {
            Combatant main = _mainId >= 0 ? _encounter.Units[_mainId].Combatant : null;
            ConsumeRefusalReason reason = FoodConsumptionRules.TryEatRawIngredient(ingredient.Id, _foodCatalog,
                _foodInventory, _vitals, main, _nowMs, out ConsumeOutcome outcome);
            if (reason == ConsumeRefusalReason.None)
            {
                if (_rig != null && _rig.Character != null &&
                    _rig.Character.PrepareActionFromCrouch(PostureActionKind.UseItem, _nowMs))
                {
                    _characterAnimDriver?.TriggerStandUp();
                }
                _characterAnimDriver?.TriggerUseItem();
                CaptureLivePartyHpSnapshot();
                NotifyBeginnerHealUsed();
            }
            ConsumptionMessage(reason, outcome);
        }

        private void EatFood(FoodItemSpec food)
        {
            if (TryEatFoodQuick(food, out ConsumeRefusalReason reason, out ConsumeOutcome outcome, out string noTargetKey))
            {
                ConsumptionMessage(reason, outcome);
                return;
            }

            if (noTargetKey != null)
            {
                _journal.Message = _copy.Ui(noTargetKey);
                return;
            }

            ConsumptionMessage(reason, outcome);
        }

        private bool TryEatFoodQuick(FoodItemSpec food, out ConsumeRefusalReason reason, out ConsumeOutcome outcome, out string noTargetKey)
        {
            reason = ConsumeRefusalReason.None;
            outcome = default;
            noTargetKey = null;

            _foodTargets.Clear();
            if (food.Target == FoodTarget.ActiveCreatures && _team != null)
                foreach (int id in _team.Active) _foodTargets.Add(_encounter.Units[id].Combatant);
            else if (food.Target != FoodTarget.Player)
                foreach (int id in _partyUnits) _foodTargets.Add(_encounter.Units[id].Combatant);

            PlayerVitals player = food.Target == FoodTarget.Player || food.Target == FoodTarget.PlayerAndParty ? _vitals : null;
            if (player == null && _foodTargets.Count == 0)
            {
                noTargetKey = "consume.NoEligibleTarget";
                return false;
            }

            _foodQualities.TryGetValue(food.Id, out Queue<(CookingQuality Quality, bool FreshField)> qualities);
            (CookingQuality quality, bool freshField) = qualities != null && qualities.Count > 0
                ? qualities.Peek()
                : (CookingQuality.Normal, false);
            var before = new HashSet<int>();
            foreach (int id in _partyUnits) if (_encounter.Units[id].Combatant.IsFainted) before.Add(id);
            reason = FoodConsumptionRules.TryEatFood(food.Id, _foodCatalog, _foodInventory,
                player, _foodTargets, _foodBuffs, _nowMs, out outcome, quality, freshField);
            if (reason != ConsumeRefusalReason.None)
            {
                return false;
            }

            if (qualities != null && qualities.Count > 0) qualities.Dequeue();
            foreach (int id in before)
                if (!_encounter.Units[id].Combatant.IsFainted) _team.TryClearRetired(id);
            if (_rig != null && _rig.Character != null &&
                _rig.Character.PrepareActionFromCrouch(PostureActionKind.UseItem, _nowMs))
            {
                _characterAnimDriver?.TriggerStandUp();
            }
            if (food.Target == FoodTarget.Player)
            {
                _characterAnimDriver?.TriggerUseItem();
            }
            else
            {
                _characterAnimDriver?.TriggerUseItemOther();
            }
            CaptureLivePartyHpSnapshot();
            NotifyBeginnerHealUsed();
            return true;
        }

        private void TriggerExplorationQuickUse()
        {
            if (_foodCatalog == null)
            {
                Toast("無可用快捷補給");
                return;
            }

            foreach (FoodItemSpec food in _foodCatalog.Foods)
            {
                if (_foodInventory.CountFood(food.Id) <= 0)
                {
                    continue;
                }

                if (TryEatFoodQuick(food, out ConsumeRefusalReason reason, out ConsumeOutcome outcome, out _))
                {
                    Toast(_copy.Ui("ui.items.consumed")
                        .Replace("{player}", outcome.PlayerHpRestored.ToString())
                        .Replace("{creature}", outcome.CreatureHpRestored.ToString())
                        .Replace("{revived}", outcome.CreaturesRevived.ToString()));
                    return;
                }

                if (reason != ConsumeRefusalReason.None)
                {
                    Toast(_copy.Ui("consume." + reason));
                    return;
                }
            }

            Toast("無可用快捷補給");
        }

        private void ConsumptionMessage(ConsumeRefusalReason reason, ConsumeOutcome outcome)
        {
            _journal.Message = reason == ConsumeRefusalReason.None
                ? _copy.Ui("ui.items.consumed").Replace("{player}", outcome.PlayerHpRestored.ToString())
                    .Replace("{creature}", outcome.CreatureHpRestored.ToString()).Replace("{revived}", outcome.CreaturesRevived.ToString())
                : _copy.Ui("consume." + reason);
        }

        private GatheringContext GatheringEnvironment()
        {
            float3 direction = _rig.Config.ToDirection(PlayerPosition());
            bool sea = _rig.IsSea(direction);
            bool nearWater = sea;
            var frame = Planet.PlanetFrame.FromUp(direction);
            // Use rendered sea samples at interaction reach, rather than granting fishing anywhere on a wet planet.
            foreach (float3 tangent in new[] { frame.North, -frame.North, frame.East, -frame.East })
                nearWater |= _rig.IsSea(math.normalize(direction + tangent * Encounter.InteractRadiusM / _rig.Config.Radius));
            bool foliage = _worldObjects != null && _worldObjects.HasFoliage(direction, Encounter.InteractRadiusM);
            // REQ: planet-world.md#作物田 — farmland is an intact crop field within reach, never settlement proximity alone.
            bool farmland = _worldObjects != null && _worldObjects.NearestCropField(direction, Encounter.InteractRadiusM) >= 0;
            return new GatheringContext(_utilityModifiers, !sea, true, nearWater, foliage, farmland,
                _foodBuffs.GetDropRateBonusPercent(_nowMs));
        }

        private string WeatherName(WeatherKind kind) => _copy.Ui("ui.weather." + kind.ToString().ToLowerInvariant());

        private string WeatherStatusText()
        {
            float3 direction = _rig.Config.ToDirection(PlayerPosition());
            int pinned = _weatherControl.PinnedRemainingMs(_weather.RegionAt(direction), _nowMs);
            string weather = _playerWeather.Kind == WeatherKind.Clear && _playerWeatherState.Overcast
                ? _copy.Ui("ui.weather.overcast") : WeatherName(_playerWeather.Kind);
            if (_playerWeather.Exotic != WeatherKind.Clear && _playerWeatherState.BaseKind != WeatherKind.Clear)
                weather += " + " + WeatherName(_playerWeatherState.BaseKind);
            string source = pinned > 0
                ? _copy.Ui("ui.weather.controlled").Replace("{seconds}",
                    Math.Ceiling(pinned / 1000d).ToString(System.Globalization.CultureInfo.InvariantCulture))
                : _copy.Ui("ui.weather.natural");
            string status = _copy.Ui("ui.weather.status").Replace("{weather}", weather)
                .Replace("{phase}", _copy.Ui("ui.phase." + _weather.PhaseAt(direction, _nowMs).ToString().ToLowerInvariant()))
                .Replace("{source}", source);
            if (_planetSeason.HasValue)
            {
                string seasonLabel = _copy.Ui("ui.season." + _planetSeason.Value.ToString().ToLowerInvariant());
                return seasonLabel + " · " + status;
            }

            return status;
        }

        private string WeatherGroundText()
        {
            float ground = _playerWeather.PlayerGroundMultiplier;
            int percent = (int)Math.Round((1f - ground) / 0.125f * 100f);
            return _copy.Ui("ui.weather.ground").Replace("{percent}", percent.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Replace("{mult}", ground.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
        }

        private string WeatherMovementText() => _copy.Ui("ui.weather.movement")
            .Replace("{move}", _playerWeather.PlayerMoveSpeedMultiplier.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture))
            .Replace("{sprint}", _playerWeather.PlayerSprintSpeedMultiplier.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture))
            .Replace("{roll}", _playerWeather.PlayerRollCooldownMultiplier.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));

        private void DrawWeatherDetails(AdventurePanel ui)
        {
            ui.Heading(_copy.Ui("ui.weather.title"));
            ui.Label(WeatherStatusText());
            ui.Label(WeatherMovementText());
            if (_playerWeather.PlayerGroundMultiplier < 1f) ui.Label(WeatherGroundText());
            ui.Label(_copy.Ui("ui.weather.visibility").Replace("{meters}", RenderSettings.fogEndDistance.ToString("0")));
            ui.Label(_copy.Ui("ui.weather.creatures")
                .Replace("{base}", _playerWeather.CreatureMoveSpeedMultiplier.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture))
                .Replace("{adapted}", _playerWeather.AdaptedCreatureMoveSpeedMultiplier.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)));
            ui.Label(_copy.Ui("ui.weather.territory")
                .Replace("{radius}", (_playerWeather.TerritoryRadiusPermille / 1000f).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture))
                .Replace("{drift}", _playerWeather.ProjectileDriftDegrees.ToString("0", System.Globalization.CultureInfo.InvariantCulture)));
            if (_playerWeather.StealthEnabled)
                ui.Label(_copy.Ui("ui.weather.stealth").Replace("{speed}", Encounter.SlowStealthSpeedThresholdMs.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)));
            bool hasElementEffects = false;
            for (int i = (int)Element.Metal; i <= (int)Element.Shadow; i++)
            {
                Element element = (Element)i;
                int power = _playerWeather.PowerDeltaPercent(element), cooldown = _playerWeather.CdDeltaPercent(element);
                if (power == 0 && cooldown == 0) continue;
                hasElementEffects = true;
                ui.Label(_copy.Ui("ui.weather.element").Replace("{element}", _copy.Element(element.ToString()))
                    .Replace("{power}", power.ToString("+0;-0;0", System.Globalization.CultureInfo.InvariantCulture))
                    .Replace("{cooldown}", cooldown.ToString("+0;-0;0", System.Globalization.CultureInfo.InvariantCulture)));
            }
            if (!hasElementEffects) ui.Label(_copy.Ui("ui.weather.no_element_effects"));
            if (!_utilityModifiers.CanWeatherControl)
            {
                ui.Label(_copy.Ui("ui.weather.missing_skill"));
                return;
            }
            ui.Heading(_copy.Ui("ui.weather.control"));
            ui.DialogBox(_copy.Ui("ui.weather.control"), "請選擇欲切換的環境天氣，或驅散當前異常天氣異象。");
            int remaining = _weatherControl.CooldownRemainingMs(_nowMs);
            ui.Label(remaining == 0 ? _copy.Ui("ui.hud.cd_ready") : _copy.Ui("ui.weather.cooldown")
                .Replace("{seconds}", Math.Ceiling(remaining / 1000d).ToString(System.Globalization.CultureInfo.InvariantCulture)));
            float3 here = _rig.Config.ToDirection(PlayerPosition());
            foreach (WeatherProfile weather in WeatherProfiles.All)
            {
                if (!_weather.CanSummon(here, weather.Kind)) continue;
                if (!ui.Button(WeatherName(weather.Kind), remaining == 0)) continue;
                ShowControlResult(ui, TryControlWeather(weather.Kind), WeatherName(weather.Kind), "ui.weather.applied");
            }

            if (ui.Button(_copy.Ui("ui.weather.dispel"), remaining == 0))
                ShowControlResult(ui, TryDispelExotics(), "", "ui.weather.dispelled");
        }

        private void ShowControlResult(AdventurePanel ui, WeatherControlResult result, string weatherName, string appliedKey)
        {
            string key = result switch
            {
                WeatherControlResult.Applied => appliedKey,
                WeatherControlResult.MissingSkill => "ui.weather.missing_skill",
                WeatherControlResult.NotHere => "ui.weather.not_here",
                _ => "ui.weather.on_cooldown",
            };
            ui.Message = _copy.Ui(key).Replace("{weather}", weatherName);
            GUIUtility.ExitGUI();
        }

        private void DrawSkills(AdventurePanel ui)
        {
            ui.Heading(_copy.Ui("ui.journal.tab.Skills"));
            ui.Label(_copy.Ui("ui.skills.pause_hint"));
            DrawWeatherDetails(ui);
            if (ui.Button(_copy.Ui(_showLockedGathering ? "ui.skills.hide_locked" : "ui.skills.show_locked")))
            { _showLockedGathering = !_showLockedGathering; GUIUtility.ExitGUI(); }
            DrawFieldGathering(ui);
            ui.Label("配方製作請於主世界聚落尋找「工匠師傅」NPC。");
            GatheringContext environment = GatheringEnvironment();
            foreach (FoodAcquisitionMethod method in Enum.GetValues(typeof(FoodAcquisitionMethod)))
            {
                if (DrawFieldHarvest(ui, method, environment)) continue;
                GatheringRefusalReason refusal = FoodGatheringRules.CanGather(method, environment);
                if (refusal == GatheringRefusalReason.MissingSkill && !_showLockedGathering) continue;
                ui.Label(_copy.Ui("gather." + method) + " · " + _copy.Ui("gather.reason." + refusal));
                if (ui.Button(_copy.Ui("ui.skills.use"), refusal == GatheringRefusalReason.None))
                {
                    if (method == FoodAcquisitionMethod.SetTrap)
                    {
                        refusal = _traps.TryPlaceTrap(environment, _nowMs, out TrapState _);
                        if (refusal == GatheringRefusalReason.None)
                        {
                            _characterAnimDriver?.TriggerFieldDeploy();
                        }
                        ui.Message = _copy.Ui(refusal == GatheringRefusalReason.None ? "ui.skills.trap_placed" : "gather.reason." + refusal);
                    }
                    else
                    {
                        refusal = FoodGatheringRules.TryGather(method, environment, _foodCatalog, _foodInventory, ref _foodRng, _gathered,
                            _seasonEcology?.Season?.ToString().ToLowerInvariant());
                        ui.Message = refusal == GatheringRefusalReason.None ? GatheredMessage() : _copy.Ui("gather.reason." + refusal);
                    }
                    GUIUtility.ExitGUI();
                }
            }
            foreach (TrapState trap in _traps.ActiveTraps)
                ui.Label(_copy.Ui("gather.SetTrap") + $" #{trap.Id} · {Math.Max(0, trap.ReadyAtMs - _nowMs) / 1000f:0.0}s");
            bool ready = false;
            foreach (TrapState trap in _traps.ActiveTraps) ready |= trap.IsReady(_nowMs);
            if (ui.Button(_copy.Ui("ui.skills.collect_traps"), ready))
            {
                ui.Message = TryCollectTrapMaterials() ? GatheredMessage() : _copy.Ui("craft.result.CapacityExceeded");
                GUIUtility.ExitGUI();
            }
            if (_utilities.Count > 0)
            {
                ui.DialogBox("野外技能與傳送", "選擇要切換、施放或傳送的夥伴野外能力。");
            }
            else if (_lockedUtilities.Count > 0)
            {
                ui.DialogBox("野外技能（尚未解鎖）", "以下地形免疫或製造類別須完成試煉／聚落或家園解鎖。");
            }
            foreach (FieldUtility locked in _lockedUtilities)
            {
                ui.Label($"[未解鎖] {_copy.Ui("utility." + locked)} · {FieldUtilityUnlockRules.UnlockRequirementLabel(locked)}");
            }
            foreach (FieldUtility utility in _utilities)
            {
                bool enhanced = _enhancedUtilities.Contains(utility);
                string tag = enhanced ? "[強化] " : string.Empty;
                ui.Label(tag + _copy.Ui("utility." + utility) + " · " + _copy.Ui("utility.desc." + utility));
                if (!enhanced)
                {
                    string enhHint = FieldUtilityUnlockRules.EnhancementRewardLabel(utility);
                    if (!string.IsNullOrEmpty(enhHint))
                    {
                        ui.Label("  ↳ " + enhHint);
                    }
                }
                bool toggle = utility == FieldUtility.Mount || utility == FieldUtility.Fly || utility == FieldUtility.Levitate ||
                              utility == FieldUtility.Swim || utility == FieldUtility.Dive || utility == FieldUtility.PartyStealth ||
                              utility == FieldUtility.CliffClimb || utility == FieldUtility.IceStride;
                if (toggle && ui.Button(_copy.Ui(_enabledUtilities.Contains(utility) ? "ui.skills.stop" : "ui.skills.use")))
                {
                    if (!_enabledUtilities.Remove(utility)) _enabledUtilities.Add(utility);
                    ApplyUtilities();
                    GUIUtility.ExitGUI();
                }
                else if (utility == FieldUtility.RepairWeapon || utility == FieldUtility.RepairArmor)
                {
                    bool isWeapon = utility == FieldUtility.RepairWeapon;
                    long remainingMs = isWeapon
                        ? _gearMaintenance.WeaponCooldownRemainingMs(_nowMs)
                        : _gearMaintenance.ArmorCooldownRemainingMs(_nowMs);
                    string cdText = remainingMs == 0
                        ? _copy.Ui("ui.hud.cd_ready")
                        : _copy.Ui("ui.weather.cooldown")
                            .Replace("{seconds}", Math.Ceiling(remainingMs / 1000d)
                                .ToString(System.Globalization.CultureInfo.InvariantCulture));
                    ui.Label(cdText);
                    bool inCombat = _team != null && _team.InCombat;
                    if (ui.Button(_copy.Ui("ui.skills.use"), remainingMs == 0 && !inCombat))
                    {
                        _foodTargets.Clear();
                        if (_encounter != null)
                        {
                            if (_encounter.PlayerCombatant != null && !_encounter.PlayerCombatant.IsFainted)
                                _foodTargets.Add(_encounter.PlayerCombatant);
                            foreach (int id in _partyUnits)
                            {
                                Combatant unitCombatant = _encounter.Units[id].Combatant;
                                if (!unitCombatant.IsFainted) _foodTargets.Add(unitCombatant);
                            }
                        }
                        bool applied = isWeapon
                            ? _gearMaintenance.TryApplyWeaponMaintenance(_utilityModifiers.CanRepairWeapon, _foodTargets, _nowMs, inCombat)
                            : _gearMaintenance.TryApplyArmorMaintenance(_utilityModifiers.CanRepairArmor, _foodTargets, _nowMs, inCombat);
                        ui.Message = applied
                            ? (isWeapon ? "武器開鋒整備已生效（暴擊率 +10%、冷卻 -10%，300 秒）"
                                        : "盾甲加固已生效（格擋減免 +10%、失衡槽容量 +20%，300 秒）")
                            : "無法施放整備增益（戰鬥中、冷卻中或無存活目標）";
                        GUIUtility.ExitGUI();
                    }
                }
                else if (utility == FieldUtility.ReturnVillage)
                {
                    if (_layout != null)
                    {
                        for (int sIdx = 0; sIdx < _layout.Settlements.Count; sIdx++)
                        {
                            if (!IsSettlementFastTravelTargetKnown(sIdx)) continue;
                            RunSettlement target = _layout.Settlements[sIdx];
                            string targetName = SettlementDisplayName(target);
                            if (ui.Button(_copy.Ui("utility.ReturnVillage") + " · " + targetName))
                            {
                                ui.Message = TryReturnToSettlement(sIdx, targetName);
                                GUIUtility.ExitGUI();
                            }
                        }
                    }

                    bool onCradle = IsOverworldCradle;
                    if (FastTravelRules.CanTravelCrossPlanet(
                            CurrentFastTravelTier(),
                            _setup.TutorialDone || _setup.IsLobbyPlanet || onCradle,
                            _team != null && _team.InCombat,
                            _encounter != null && (_encounter.HasActiveTrainerBattle || _activeEncounterTrainerId >= 0),
                            _trial != null && _trial.Inside,
                            _setup.IsBeginnerQuest,
                            alreadyOnTargetPlanet: false) == FastTravelRefusal.None)
                    {
                        if (!onCradle)
                        {
                            if (ui.Button(_copy.Ui("utility.ReturnVillage") + " · " + _copy.Planet("cradle_planet")))
                            {
                                CloseJournal();
                                _outcome.TravelToCradleMoon = true;
                                End(true, false);
                                GUIUtility.ExitGUI();
                            }
                        }
                        else if (!_setup.IsBeginnerQuest)
                        {
                            if (ui.Button(_copy.Ui("utility.ReturnVillage") + " · 主星球"))
                            {
                                CloseJournal();
                                _outcome.TravelToLobbyPlanet = true;
                                End(true, false);
                                GUIUtility.ExitGUI();
                            }
                        }
                    }
                }
                else if (utility == FieldUtility.QuickEscape && ui.Button(_copy.Ui("ui.skills.use"), CanQuickEscape()))
                {
                    QuickEscape();
                    GUIUtility.ExitGUI();
                }
                else if (utility == FieldUtility.CampfireRevive)
                {
                    int faintedId = FindFirstFaintedPartyUnit();
                    bool canRevive = !_campfireReviveUsed && (_team == null || !_team.InCombat) && faintedId >= 0;
                    if (ui.Button(_copy.Ui("ui.skills.use"), canRevive))
                    {
                        PlanetSize tier = CurrentPlanetSize();
                        if (_encounter.TryRevive(faintedId, ReviveSource.CampfireOrSpring, tier, inCombat: false, _nowMs) == ReviveResult.Ok)
                        {
                            EncounterUnit fu = _encounter.Units[faintedId];
                            _team?.TryClearRetired(faintedId);
                            CaptureLivePartyHpSnapshot();
                            _campfireReviveUsed = true;
                            _characterAnimDriver?.TriggerFieldDeploy();
                            int pct = ReviveRules.RecoveryPercent(tier, inCombat: false);
                            ui.Message = $"營火復甦：{_copy.Name(fu.Def.Id)} 已回復 {pct}% HP！";
                        }
                        GUIUtility.ExitGUI();
                    }
                }
                else if (utility == FieldUtility.OpenObstacle)
                {
                    bool hasObstacle = TryFindNearestObstacle(out DestructibleCandidate obstacle);
                    bool canBreak = hasObstacle && (_team == null || !_team.InCombat);
                    if (ui.Button(_copy.Ui("ui.skills.use"), canBreak))
                    {
                        int sourceId = _mainId >= 0 ? _mainId : Encounter.NoSource;
                        if (_encounter.TryBreakObstacle(obstacle, sourceId, _nowMs))
                        {
                            ApplyObjectEvents();
                            ui.Message = "已破除前方障礙物！";
                        }
                        else
                        {
                            ui.Message = _copy.Ui("ui.skills.unavailable");
                        }
                        GUIUtility.ExitGUI();
                    }
                }
                else if (utility == FieldUtility.StealItem)
                {
                    int targetId = FindNearestStealableWild();
                    if (ui.Button(_copy.Ui("ui.skills.use"), targetId >= 0))
                    {
                        _stolenWildUnits.Add(targetId);
                        EncounterUnit wu = _encounter.Units[targetId];
                        Element el = wu.Def.Mastery.Count > 0 ? wu.Def.Mastery[0].Element : Element.Shadow;
                        var drop = new MaterialStack(new MaterialKey(el, 1), 1);
                        _outcome.Materials.Add(drop);
                        ui.Message = $"竊取成功：獲得 {_copy.Material(drop.Key)} ×1！";
                        GUIUtility.ExitGUI();
                    }
                }
                else if (utility == FieldUtility.CampBeacon)
                {
                    float3 hereDir = _rig != null ? _rig.Config.ToDirection(PlayerPosition()) : float3.zero;
                    bool canSet = (_team == null || !_team.InCombat) && !TrialInside && _rig != null && !_rig.IsSea(hereDir);
                    if (ui.Button("設置臨時信標", canSet))
                    {
                        _campBeaconDir = hereDir;
                        _campBeaconAltM = _surface != null ? _surface.GroundAltitude(hereDir) : _rig.Config.Altitude(PlayerPosition());
                        _hasCampBeacon = true;
                        ui.Message = "已設置野外臨時返回信標！";
                        GUIUtility.ExitGUI();
                    }
                    if (_hasCampBeacon && ui.Button("返回臨時信標", _team == null || !_team.InCombat))
                    {
                        RelocatePlayerAndParty(_campBeaconDir, _campBeaconAltM + 1f);
                        ui.Message = "已返回臨時信標！";
                        GUIUtility.ExitGUI();
                    }
                }
            }
            FastTravelTier ftTier = CurrentFastTravelTier();
            if (ftTier > FastTravelTier.Locked)
            {
                string ftTitle = ftTier == FastTravelTier.WildernessAndCrossPlanet
                    ? _copy.Ui("ui.world_map.tier_wild")
                    : _copy.Ui("ui.world_map.tier_settlement");
                ui.Heading(ftTitle);
                if (ui.Button(_copy.Ui("ui.world_map.open_map_btn")))
                {
                    CloseJournal();
                    OpenWorldMap();
                    GUIUtility.ExitGUI();
                }

                if (_layout != null)
                {
                    for (int sIdx = 0; sIdx < _layout.Settlements.Count; sIdx++)
                    {
                        if (!IsSettlementFastTravelTargetKnown(sIdx)) continue;
                        RunSettlement target = _layout.Settlements[sIdx];
                        if (!LayoutClearance.IsInhabited(target.Kind)) continue;
                        string targetName = SettlementDisplayName(target);
                        if (ui.Button(_copy.Ui("ui.world_map.teleport_btn") + " · " + targetName))
                        {
                            ui.Message = TryReturnToSettlement(sIdx, targetName);
                            GUIUtility.ExitGUI();
                        }
                    }
                }

                if (ftTier == FastTravelTier.WildernessAndCrossPlanet)
                {
                    bool onCradle = IsOverworldCradle;
                    if (!onCradle && ui.Button(_copy.Ui("ui.world_map.travel_now") + " · " + _copy.Planet("cradle_planet")))
                    {
                        CloseJournal();
                        _outcome.TravelToCradleMoon = true;
                        End(true, false);
                        GUIUtility.ExitGUI();
                    }
                    else if (onCradle && !_setup.IsBeginnerQuest && ui.Button(_copy.Ui("ui.world_map.travel_now") + " · 主星球"))
                    {
                        CloseJournal();
                        _outcome.TravelToLobbyPlanet = true;
                        End(true, false);
                        GUIUtility.ExitGUI();
                    }
                }
            }

            CookingStationKind station = CookingStation();
            var cooking = new CookingContext(station, _utilityModifiers, _partyElements);
            if (station == CookingStationKind.Kitchen) ui.Label(_copy.Ui("ui.skills.kitchen"));
            DrawProcessing(ui, cooking);
            DrawPot(ui, cooking);
            ui.Heading(_copy.Ui("ui.skills.recipes"));
            foreach (RecipeSpec recipe in _foodCatalog.Recipes)
            {
                // REQ: docs/design/cuisine.md#6 — undiscovered recipes show only their method and one ingredient category.
                if (!_outcome.DiscoveredRecipes.Contains(recipe.Id))
                {
                    ui.Label(RecipeHintText(recipe));
                    continue;
                }
                CookRefusalReason reason = CookingRules.CanCook(recipe, _foodCatalog, _foodInventory, cooking);
                Texture2D dishThumb = _foodCatalog.TryGetFood(recipe.OutputFoodId, out FoodItemSpec outFood)
                    ? Thumbnails().GetFood(outFood) : null;
                ui.BeginVisualCard(dishThumb,
                    _copy.Ui(recipe.OutputFoodId) + " · " + _copy.Ui("dish.method." + recipe.Method),
                    _copy.Ui("cook." + reason));
                foreach (RecipeIngredientRequirement requirement in recipe.Requirements)
                    ui.Label("· " + (requirement.IsCategoryMatch ? _copy.Ui("ingredient.category." + requirement.Category)
                        : _copy.Ui(requirement.IngredientId)) + " ×" + requirement.Quantity);
                ui.BeginRow();
                bool filled = ui.Button(_copy.Ui("ui.skills.recipe_fill"));
                bool cooked = !filled && ui.Button(_copy.Ui("ui.skills.cook"), reason == CookRefusalReason.None);
                ui.EndRow();
                ui.EndCard();
                if (filled)
                {
                    if (_foodInventory.TryPlanRecipePot(recipe, _foodCatalog, _pot)) _potMethod = recipe.Method;
                    else ui.Message = _copy.Ui("cook." + CookRefusalReason.MissingIngredients);
                    GUIUtility.ExitGUI();
                }
                if (cooked)
                {
                    reason = CookingRules.TryCook(recipe, _foodCatalog, _foodInventory, cooking, out CookOutcome outcome);
                    if (reason == CookRefusalReason.None)
                    {
                        EnqueueQuality(outcome.Food.Id, outcome.QuantityProduced, outcome.Quality,
                            cooking.Station == CookingStationKind.Field);
                        ui.Message = _copy.Ui(outcome.Food.Id) + " ×" + outcome.QuantityProduced + " · " + _copy.Ui("quality." + outcome.Quality);
                    }
                    else ui.Message = _copy.Ui("cook." + reason);
                    GUIUtility.ExitGUI();
                }
            }
        }

        private string RecipeHintText(RecipeSpec recipe) => _copy.Ui("ui.skills.recipe_unknown")
            .Replace("{method}", _copy.Ui("dish.method." + recipe.Method))
            .Replace("{category}", _copy.Ui("ingredient.category." + CookingRules.RecipeHintCategory(recipe, _foodCatalog)));

        private void EnqueueQuality(string foodId, int quantity, CookingQuality quality, bool freshField)
        {
            if (!_foodQualities.TryGetValue(foodId, out Queue<(CookingQuality Quality, bool FreshField)> qualities))
            {
                qualities = new Queue<(CookingQuality Quality, bool FreshField)>();
                _foodQualities.Add(foodId, qualities);
            }
            for (int i = 0; i < quantity; i++) qualities.Enqueue((quality, freshField));
        }

        // REQ: docs/design/cuisine.md#1 — a discovered inhabited settlement doubles as a kitchen that unlocks every method and process.
        private CookingStationKind CookingStation()
        {
            if (_layout == null) return CookingStationKind.Field;
            float3 player = PlayerPosition();
            foreach (int index in _discoveredSettlements)
                if (IsWithinSettlement(_layout.Settlements[index], player)) return CookingStationKind.Kitchen;
            return CookingStationKind.Field;
        }

        private void DrawProcessing(AdventurePanel ui, CookingContext cooking)
        {
            ui.Heading(_copy.Ui("ui.skills.processing"));
            bool any = false;
            foreach (ProcessSpec process in _foodCatalog.Processes)
            {
                int held = _foodInventory.CountIngredient(process.InputIngredientId);
                ProcessRefusalReason reason = ProcessingRules.CanProcess(process, _foodInventory, cooking);
                if ((held == 0 || reason == ProcessRefusalReason.MissingSkill) && !_showLockedGathering) continue;
                any = true;
                Texture2D outThumb = _foodCatalog.TryGetIngredient(process.OutputIngredientId, out IngredientSpec outSpec)
                    ? Thumbnails().GetIngredient(outSpec) : null;
                ui.BeginVisualCard(outThumb,
                    _copy.Ui("process.kind." + process.Kind) + " · " + _copy.Ui(process.InputIngredientId) + $" ×{held} → " + _copy.Ui(process.OutputIngredientId),
                    _copy.Ui("process.reason." + reason));
                bool processed = ui.Button(_copy.Ui("ui.skills.process"), reason == ProcessRefusalReason.None);
                ui.EndCard();
                if (!processed) continue;
                reason = ProcessingRules.TryProcess(process, _foodInventory, cooking);
                ui.Message = reason == ProcessRefusalReason.None
                    ? _copy.Ui(process.OutputIngredientId) + " ×1"
                    : _copy.Ui("process.reason." + reason);
                GUIUtility.ExitGUI();
            }
            if (!any) ui.Label(_copy.Ui("ui.skills.processing_empty"));
        }

        private void DrawPot(AdventurePanel ui, CookingContext cooking)
        {
            ui.Heading(_copy.Ui("ui.skills.pot"));
            ui.DialogBox(_copy.Ui("ui.skills.pot"), "選擇烹飪方式並投入最多 4 份食材，下方將即時預覽料理成果！");
            foreach (CookingMethod method in Enum.GetValues(typeof(CookingMethod)))
            {
                bool unlocked = CookingRules.HasSkillForMethod(method, cooking);
                if (!unlocked && !_showLockedGathering) continue;
                if (!ui.Button((_potMethod == method ? "● " : "") + _copy.Ui("dish.method." + method), unlocked)) continue;
                _potMethod = method;
                GUIUtility.ExitGUI();
            }
            // Units can leave the bag elsewhere (eaten raw, processed); the pot only lists what is still held.
            for (int i = _pot.Count - 1; i >= 0; i--)
                if (CountInPot(_pot[i]) > _foodInventory.CountIngredient(_pot[i])) _pot.RemoveAt(i);
            var contents = new List<string>(_pot.Count);
            foreach (string id in _pot) contents.Add(_copy.Ui(id));
            ui.Label(_pot.Count == 0 ? _copy.Ui("ui.skills.pot_empty") : string.Join(" + ", contents));
            foreach (IngredientSpec ingredient in _foodCatalog.Ingredients)
            {
                int spare = _foodInventory.CountIngredient(ingredient.Id) - CountInPot(ingredient.Id);
                if (spare <= 0) continue;
                Texture2D ingThumb = Thumbnails().GetIngredient(ingredient);
                ui.BeginVisualCard(ingThumb, _copy.Ui(ingredient.Id) + $" ×{spare}");
                bool added = ui.Button("+ 加入鍋中", _pot.Count < PotCookingRules.MaxPotSize);
                ui.EndCard();
                if (!added) continue;
                _pot.Add(ingredient.Id);
                GUIUtility.ExitGUI();
            }
            if (_pot.Count == 0) return;
            if (ui.Button(_copy.Ui("ui.skills.pot_clear"))) { _pot.Clear(); GUIUtility.ExitGUI(); }
            PotResolution preview = PotCookingRules.Resolve(_potMethod, _pot, _foodCatalog, cooking);
            Texture2D potPreviewThumb = preview.Food != null ? Thumbnails().GetFood(preview.Food) : null;
            ui.BeginVisualCard(potPreviewThumb,
                preview.Food != null ? FoodName(preview.Food) : _copy.Ui("ui.skills.pot"),
                PotPreviewText(preview),
                accent: true);
            bool cookPot = ui.Button(_copy.Ui("ui.skills.cook"), preview.Refusal == CookRefusalReason.None);
            ui.EndCard();
            if (!cookPot) return;
            PotResolution cooked = PotCookingRules.TryCook(_potMethod, _pot, _foodCatalog, _foodInventory, cooking);
            if (cooked.Refusal == CookRefusalReason.None)
            {
                EnqueueQuality(cooked.Food.Id, cooked.Quantity, cooked.Quality,
                    cooking.Station == CookingStationKind.Field);
                _pot.Clear();
                ui.Message = FoodName(cooked.Food) + " ×" + cooked.Quantity + " · " + _copy.Ui("quality." + cooked.Quality);
                // Only a free-form pot can discover a recipe: the recipe list shows undiscovered ones as hints without buttons.
                if (cooked.Kind == PotDishKind.Signature && _outcome.DiscoveredRecipes.Add(cooked.Recipe.Id))
                    ui.Message += " · " + _copy.Ui("ui.skills.recipe_new");
            }
            else ui.Message = _copy.Ui("cook." + cooked.Refusal);
            GUIUtility.ExitGUI();
        }

        private int CountInPot(string ingredientId)
        {
            int count = 0;
            foreach (string id in _pot) if (id == ingredientId) count++;
            return count;
        }

        private string PotPreviewText(PotResolution preview)
        {
            if (preview.Refusal != CookRefusalReason.None) return _copy.Ui("cook." + preview.Refusal);
            string key = preview.Kind == PotDishKind.Signature ? "ui.skills.pot_signature"
                : preview.Kind == PotDishKind.Free ? "ui.skills.pot_free" : "ui.skills.pot_dubious";
            return _copy.Ui(key).Replace("{dish}", FoodName(preview.Food)) + " · " + _copy.Ui("quality." + preview.Quality) +
                   " · " + FoodDescription(preview.Food);
        }

        private string FoodName(FoodItemSpec food)
        {
            if (!food.FreeDish.HasValue) return _copy.Ui(food.Id);
            FreeDishDescriptor dish = food.FreeDish.Value;
            string family = dish.Family == FoodEffectFamily.None ? ""
                : _copy.Ui("dish.family." + dish.Family).Replace("{element}", _copy.Element(dish.FamilyElement.ToString()));
            string name = _copy.Ui("dish.free_name").Replace("{family}", family)
                .Replace("{method}", _copy.Ui("dish.method." + dish.Method)).Replace("{theme}", _copy.Ui("dish.theme." + dish.Theme));
            while (name.Contains("  ")) name = name.Replace("  ", " ");
            name = name.Trim();
            return dish.Level > 0 ? name + " Lv" + dish.Level : name;
        }

        private static bool IsGatheringOrCooking(FieldUtility utility) => utility == FieldUtility.Fishing ||
            utility == FieldUtility.CookFire || utility == FieldUtility.HuntGround || utility == FieldUtility.HuntSky ||
            utility == FieldUtility.SetTrap || utility == FieldUtility.CastNet || utility == FieldUtility.HarvestCrops ||
            utility == FieldUtility.ChillBrew;

        private bool CanQuickEscape()
        {
            if (!_utilityModifiers.CanQuickEscape && !_utilities.Contains(FieldUtility.QuickEscape)) return false;
            bool engaged = false;
            foreach (EncounterUnit unit in _encounter.Units)
            {
                if (unit.Side != EncounterSide.Wild || !unit.IsActive || !unit.Engaged) continue;
                if (unit.IsBoss) return false;
                engaged = true;
            }
            return engaged;
        }

        // REQ: planet-world.md / P3-41 (Data/l10n/p3_41_settlement_terrain_l10n_draft.json) — Mother Planet #1..#9 keys.
        private static readonly string[] MotherSettlementNameKeys =
        {
            "world.settlement.01_tidewatch.name",
            "world.settlement.02_frostfjord.name",
            "world.settlement.03_andes_highland.name",
            "world.settlement.04_windward_terrace.name",
            "world.settlement.05_ironhearth_rampart.name",
            "world.settlement.06_bloomweave_court.name",
            "world.settlement.07_sunkenstar_port.name",
            "world.settlement.08_everday_sundial.name",
            "world.settlement.09_evernight_monolith.name",
        };

        private string SettlementDisplayName(RunSettlement settlement)
        {
            if (_setup?.PlanetType != null
                && string.Equals(_setup.PlanetType.Id, "cradle_planet", StringComparison.Ordinal)
                && settlement.Index == 0)
            {
                return _copy.Ui("world.settlement.00_cradle.name");
            }

            if (_setup != null && _setup.IsLobbyPlanet
                && settlement.Index >= 0 && settlement.Index < MotherSettlementNameKeys.Length)
            {
                return _copy.Ui(MotherSettlementNameKeys[settlement.Index]);
            }

            if (settlement.Index == 0) return _copy.Ui("ui.skills.return_start");
            return settlement.Kind switch
            {
                SettlementKind.SkyTribe => _copy.Ui("ui.skills.return_sky"),
                SettlementKind.DeepSeaCity => _copy.Ui("ui.skills.return_deep_sea"),
                SettlementKind.IslandSettlement => _copy.Ui("ui.skills.return_island"),
                _ => _copy.Ui("ui.skills.return_village").Replace("{index}", settlement.Index.ToString()),
            };
        }

        private string TryReturnToSettlement(int settlementIndex, string targetName)
        {
            if (TryFastTravelToSettlement(settlementIndex, out string msg))
            {
                return msg;
            }

            return string.IsNullOrEmpty(msg) ? _copy.Ui("ui.skills.unavailable") : msg;
        }

        private void RelocatePlayerAndParty(float3 destination, float altitudeM)
        {
            _encounter.ForceDisengageAllWild();
            _encounter.RelocateParty(destination);
            Vector3 position = _rig.Config.ToWorld(destination, altitudeM);
            _rig.Character.Teleport(position);
            _rig.CameraRig.ResetOrbit();
            _command = new AiCommand(AiCommandKind.Follow, CombatAi.NoTarget);
            _lockedTarget = -1;
            _lockedObjectId = -1;
            _encounter.ClearObjectFocus();
            UpdateEnvironment(position);
        }

        private void QuickEscape()
        {
            if (!CanQuickEscape()) { _journal.Message = _copy.Ui("ui.skills.no_battle"); return; }
            float3 origin = _rig.Config.ToDirection(PlayerPosition());
            var frame = Planet.PlanetFrame.FromUp(origin);
            float angle = 2f * Encounter.DisengageRadiusM / _rig.Config.Radius;
            for (int i = 0; i < 8; i++)
            {
                float bearing = i * math.PI / 4;
                float3 tangent = frame.North * math.cos(bearing) + frame.East * math.sin(bearing);
                float3 destination = math.normalize(origin * math.cos(angle) + tangent * math.sin(angle));
                float clearance = _balance.Collision.CharacterMm * 0.001f;
                foreach (int id in _team.Active) clearance = math.max(clearance, _encounter.Units[id].CollisionRadiusM);
                if (_rig.IsSea(destination) || _surface.IsBlocked(destination, clearance)) continue;
                bool safe = true;
                foreach (EncounterUnit unit in _encounter.Units)
                {
                    if (unit.Side == EncounterSide.Wild && unit.IsActive &&
                        math.distance(_rig.Config.ToDirection(unit.Position), destination) * _rig.Config.Radius < Encounter.DisengageRadiusM)
                    { safe = false; break; }
                }
                if (!safe) continue;
                RelocatePlayerAndParty(destination, _rig.SurfaceHeight(destination) + 1f);
                _journal.Message = _copy.Ui("ui.skills.escaped");
                return;
            }
            _journal.Message = _copy.Ui("ui.skills.no_safe_ground");
        }

        private string GatheredMessage()
        {
            string message = _copy.Ui("ui.skills.gathered");
            foreach (GatheredStack stack in _gathered) message += " " + _copy.Ui(stack.Ingredient.Id) + " ×" + stack.Quantity;
            return message;
        }

        private static bool IsManualToggleUtility(FieldUtility utility) =>
            utility == FieldUtility.Mount || utility == FieldUtility.Fly ||
            utility == FieldUtility.Levitate || utility == FieldUtility.PartyStealth;

        private void SyncEnabledUtilitiesWithRoster()
        {
            _enabledUtilities.IntersectWith(_utilities);
            foreach (FieldUtility u in _utilities)
            {
                if (!IsManualToggleUtility(u))
                {
                    _enabledUtilities.Add(u);
                }
            }
        }

        private int FindFirstFaintedPartyUnit()
        {
            if (_encounter == null || _partyUnits == null) return -1;
            for (int i = 0; i < _partyUnits.Count; i++)
            {
                int uid = _partyUnits[i];
                if (uid >= 0 && uid < _encounter.Units.Count && _encounter.Units[uid].Combatant.IsFainted)
                {
                    return uid;
                }
            }

            return -1;
        }

        private bool TryFindNearestObstacle(out DestructibleCandidate nearest)
        {
            nearest = default;
            if (_worldObjects == null || _rig == null) return false;
            float3 player = PlayerPosition();
            _obstacleScratch.Clear();
            _worldObjects.Query(player, Encounter.InteractRadiusM * 1.5f, _obstacleScratch);
            float bestDistSq = float.MaxValue;
            bool found = false;
            for (int i = 0; i < _obstacleScratch.Count; i++)
            {
                DestructibleCandidate c = _obstacleScratch[i];
                if (WorldObjects.IsBuilding(c.Id) || (_objectTable != null && _objectTable.IsDestroyed(c.Id))) continue;
                float dSq = math.distancesq(player, c.Center);
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    nearest = c;
                    found = true;
                }
            }

            return found;
        }

        private int FindNearestStealableWild()
        {
            if (_encounter == null || _rig == null) return -1;
            float3 player = PlayerPosition();
            float bestDistSq = CaptureReachM * CaptureReachM;
            int bestId = -1;
            foreach (EncounterUnit u in _encounter.Units)
            {
                if (u.Side != EncounterSide.Wild || !u.IsActive || _stolenWildUnits.Contains(u.Id)) continue;
                float dSq = math.distancesq(player, u.Position);
                if (dSq <= bestDistSq)
                {
                    bestDistSq = dSq;
                    bestId = u.Id;
                }
            }

            return bestId;
        }

        private void ApplyUtilities()
        {
            _utilityModifiers = FieldUtilityRules.ComputeTeamModifiers(_enabledUtilities, _enhancedUtilities);
            _encounter.SetExplorationUtilityModifiers(_utilityModifiers.WildDetectionPermille, _utilityModifiers.PreventsWildEscape);
            SyncGliderCarrier();
            if (_rig != null && _rig.Config.IsValid)
            {
                RefreshAdvancedTerrainHazard(_rig.Config.ToDirection(PlayerPosition()));
            }
            ApplyPlayerEnvironment();
            if (_trial != null)
            {
                SyncTrialSeals();
            }
        }

        private void SyncGliderCarrier() => _gliderView?.SetCarrier(ResolveFlyProviderCreature(), _viewFactory);

        private CreatureDef ResolveFlyProviderCreature()
        {
            if (_setup?.Party != null)
            {
                foreach (CreatureDef creature in _setup.Party)
                {
                    if (creature != null && creature.FieldUtility == FieldUtility.Fly)
                    {
                        return creature;
                    }
                }
            }

            if (_setup?.Partners != null && _setup.Database != null && _setup.Owned != null)
            {
                foreach (int main in _setup.Partners.Mains)
                {
                    foreach (int subId in _setup.Partners.SubsOf(main))
                    {
                        OwnedCreature sub = OwnedAtDeparture(subId);
                        CreatureDef def = RequireCreature(sub.SpeciesId);
                        if (def != null && def.FieldUtility == FieldUtility.Fly)
                        {
                            return def;
                        }
                    }
                }
            }

            return null;
        }

        private void CaptureLivePartyHpSnapshot()
        {
            if (_encounter == null || _partyUnits == null)
            {
                return;
            }

            for (int i = 0; i < _partyUnits.Count; i++)
            {
                int uid = _partyUnits[i];
                if (uid < 0 || uid >= _encounter.Units.Count) continue;
                if (!_unitSaveIds.TryGetValue(uid, out int saveId)) continue;
                Combatant c = _encounter.Units[uid].Combatant;
                _carriedHpBySaveId[saveId] = c.Hp;
                _carriedMaxHpBySaveId[saveId] = c.MaxHp;
            }
        }

        private HashSet<int> CollectFaintedSaveIds()
        {
            CaptureLivePartyHpSnapshot();
            var fainted = new HashSet<int>();
            foreach (KeyValuePair<int, int> kv in _carriedHpBySaveId)
            {
                if (kv.Value <= 0)
                {
                    fainted.Add(kv.Key);
                }
            }
            return fainted;
        }

        private (int hp, int maxHp, bool hasLiveHp) ResolveLiveHpForSaveId(int saveId)
        {
            if (_encounter != null)
            {
                for (int i = 0; i < _partyUnits.Count; i++)
                {
                    int uid = _partyUnits[i];
                    if (uid >= 0 && uid < _encounter.Units.Count &&
                        _unitSaveIds.TryGetValue(uid, out int mapped) && mapped == saveId)
                    {
                        Combatant c = _encounter.Units[uid].Combatant;
                        return (c.Hp, c.MaxHp, true);
                    }
                }
            }

            if (_carriedHpBySaveId.TryGetValue(saveId, out int hp))
            {
                int maxHp = _carriedMaxHpBySaveId.TryGetValue(saveId, out int max) && max > 0 ? max : 1;
                return (hp, maxHp, true);
            }

            return (0, 0, false);
        }

        private FieldLoadoutUiContext BuildFieldLoadoutUiContext(bool inSafeZone) =>
            new FieldLoadoutUiContext(
                inSafeZone,
                _team != null && _team.InCombat,
                _carriedRoster,
                CollectFaintedSaveIds(),
                ResolveLiveHpForSaveId);

        private void RefreshLiveLoadoutFromSave() => RefreshLiveLoadoutFromSave(fromSafeZone: false);

        private void RefreshLiveLoadoutFromSave(bool fromSafeZone)
        {
            if (_setup.Services == null || (_team != null && _team.InCombat) || _setup.IsBeginnerQuest)
            {
                return;
            }

            LobbySave save = _setup.Services.Save;
            if (save == null) return;

            CaptureLivePartyHpSnapshot();

            // Preserve earned run XP across arbitrary main <-> sub-partner swaps without polluting _outcome.PartnerExp.
            foreach (KeyValuePair<int, int> kv in _outcome.PartnerExp)
            {
                if (!_carriedExpBySaveId.TryGetValue(kv.Key, out int existing) || kv.Value > existing)
                {
                    _carriedExpBySaveId[kv.Key] = kv.Value;
                }
            }
            if (_setup.PartyIds != null && _partyExp != null)
            {
                int n = Math.Min(_setup.PartyIds.Count, _partyExp.Length);
                for (int i = 0; i < n; i++)
                {
                    int saveId = _setup.PartyIds[i];
                    int xp = _partyExp[i];
                    if (!_carriedExpBySaveId.TryGetValue(saveId, out int existing) || xp > existing)
                    {
                        _carriedExpBySaveId[saveId] = xp;
                    }
                }
            }

            _craftInventory.CopyFrom(save.CraftStock);
            _runEquipment.Restore(save.Equipment.Snapshot());
            _setup.Equipment = _runEquipment.Snapshot();
            _setup.Owned = new List<OwnedCreature>(save.Owned);
            _playerEquipment = EquipmentRules.Collect(0, _setup.Equipment ?? Array.Empty<EquippedItem>(), _craftCatalog,
                EquipmentRules.PlayerGrips, _balance.Grips);
            _playerWeaponTypeParam = MainHandWeaponTypeParam(_setup.Equipment);
            _encounter.SetPlayerEquipment(_playerEquipment.CreatureEffects, _playerEquipment.Weapons, _playerEquipment.PlayerHpPercent);

            for (int i = 0; i < _partyUnits.Count; i++)
            {
                int uid = _partyUnits[i];
                if (_lockedTarget == uid) _lockedTarget = -1;
                if (_mainId == uid) _mainId = CombatAi.NoTarget;
                _unitSaveIds.Remove(uid);
                _encounter.Remove(uid);
                if (_views.TryGetValue(uid, out ICreatureView view))
                {
                    view.Dispose();
                    _views.Remove(uid);
                    _viewDefs.Remove(uid);
                    _viewRoles.Remove(uid);
                }
                if (_blockShields.TryGetValue(uid, out GameObject shield))
                {
                    if (shield != null) Destroy(shield);
                    _blockShields.Remove(uid);
                }
            }
            _partyUnits.Clear();
            _overloadUnlocked.Clear();
            _utilities.Clear();
            _partyElements.Clear();

            var newParty = new List<CreatureDef>(save.Party.Count);
            var newPartyIds = new List<int>(save.Party.Count);
            var newPartyExp = new List<int>(save.Party.Count);
            foreach (int id in save.Party)
            {
                OwnedCreature owned = save.Get(id);
                if (_setup.Database != null && _setup.Database.TryGet(owned.SpeciesId, out CreatureDef def))
                {
                    newParty.Add(def);
                    newPartyIds.Add(id);
                    newPartyExp.Add(_carriedExpBySaveId.TryGetValue(id, out int xp) && xp > owned.Exp ? xp : owned.Exp);
                }
            }

            if (newParty.Count == 0) return;

            _setup.Party = newParty;
            _setup.PartyIds = newPartyIds;
            _setup.PartyExp = newPartyExp;
            _partyExp = newPartyExp.ToArray();

            int unlockedSubs = StarSelectRules.UnlockedPartnerSlots(save.TutorialDone, ResolveUnlockedPlanetSize(save));
            if (fromSafeZone)
            {
                if (_carriedRoster == null) _carriedRoster = FieldCarriedRoster.FromLoadout(save, unlockedSubs);
                else _carriedRoster.SyncFromSafeZoneLoadout(save, unlockedSubs);
            }

            var loadout = new PartnerLoadout(newPartyIds, unlockedSubs);
            if (_setup.Database != null)
            {
                var graph = new GameDatabaseRelationGraph(_setup.Database);
                var species = new GameDatabaseSpeciesLookup(_setup.Database);
                foreach (PartnerPair pair in save.Partners)
                {
                    loadout.TryAssign(save.Get(pair.MainInstanceId), save.Get(pair.SubInstanceId), graph, species);
                }
            }
            _setup.Partners = loadout;

            var roster = new List<int>(newParty.Count);
            for (int i = 0; i < newParty.Count; i++)
            {
                EncounterUnit u = AddEquippedPartyCreature(i);
                roster.Add(u.Id);
                _partyUnits.Add(u.Id);
                CreateView(u, SpawnRole.Normal);
            }

            _team = new TeamState(roster, _balance.SwitchCooldownMs);
            _team.SetPool(roster.GetRange(0, math.min(roster.Count, TeamState.MaxPool)));
            _encounter.SetPlayerHpPool(_team.Pool);
            ConfigureCharacterFollowerFormation();

            // Restore persistent run HP (including 0 HP fainted state) AFTER SetPlayerHpPool applies gear HP bonuses.
            for (int i = 0; i < _partyUnits.Count; i++)
            {
                int unitId = _partyUnits[i];
                int saveId = newPartyIds[i];
                Combatant combatant = _encounter.Units[unitId].Combatant;
                if (_carriedHpBySaveId.TryGetValue(saveId, out int savedHp))
                {
                    int clamped = math.clamp(savedHp, 0, combatant.MaxHp);
                    _encounter.RestoreUnitHp(unitId, clamped);
                }
                _carriedMaxHpBySaveId[saveId] = combatant.MaxHp;
            }

            foreach (CreatureDef creature in _setup.Party)
            {
                foreach (ElementValue mastery in creature.Mastery) _partyElements.Add(mastery.Element);
            }
            // Rebuild _outcome.PartnerExp strictly for active sub-partners so LobbyTransactions.Settle preconditions hold.
            _outcome.PartnerExp.Clear();
            foreach (int main in loadout.Mains)
            {
                foreach (int sub in loadout.SubsOf(main))
                {
                    OwnedCreature sc = OwnedAtDeparture(sub);
                    int subExp = _carriedExpBySaveId.TryGetValue(sub, out int prevSubExp) && prevSubExp > sc.Exp
                        ? prevSubExp
                        : sc.Exp;
                    _outcome.PartnerExp[sub] = subExp;
                }
            }
            RebuildActiveUtilities();
            SummonOpening();
            if (_setup.IsHomesteadPlanet)
            {
                SyncHomesteadGuardianPeace();
                RebuildHomesteadStationedViews();
            }
        }
    }
}
