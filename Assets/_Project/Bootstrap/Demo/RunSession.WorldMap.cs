using System;
using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo.UI;
using Cosmimera.Lobby;
using Cosmimera.Save;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class RunSession
    {
        private WorldMapView _worldMap;
        private SphericalWorldMapRenderer _worldMapRenderer;
        private readonly HashSet<int> _visitedMotherSettlements = new HashSet<int>();
        private readonly List<WorldMapPin> _sessionMapPins = new List<WorldMapPin>();
        private readonly List<WorldMapPin> _worldMapPinsScratch = new List<WorldMapPin>(LobbySave.MaxMapPins);
        private readonly List<float3> _worldMapDungeonDirsScratch = new List<float3>(12);
        private int _nextSessionMapPinId = 1;
        private int _sessionTrackedPinId;
        private int _selectedMapSettlementIndex = -1;
        private WorldMapPinKind _selectedPinKind = WorldMapPinKind.Landmark;
        private string _worldMapFeedback = string.Empty;

        internal bool IsWorldMapOpenForTests => _worldMap != null;

        internal FastTravelTier CurrentFastTravelTierForTests => CurrentFastTravelTier();

        internal bool OpenWorldMapForTests()
        {
            OpenWorldMap();
            return _worldMap != null;
        }

        internal void CloseWorldMapForTests() => CloseWorldMap();

        internal bool PlaceMapPinAtPlayerForTests(string label, WorldMapPinKind kind, out WorldMapPin pin)
        {
            float3 dir = _rig != null ? _rig.Config.ToDirection(PlayerPosition()) : new float3(0f, 0f, 1f);
            return TryAddMapPin(dir, label, kind, out pin, out _);
        }

        internal bool TryFastTravelToSettlementForTests(int settlementIndex, out string message) =>
            TryFastTravelToSettlement(settlementIndex, out message);

        private string CurrentMapPlanetId()
        {
            if (_setup != null && _setup.IsLobbyPlanet) return LobbyPlanet.PlanetTypeId;
            if (IsOverworldCradle) return "cradle_planet";
            return _setup?.PlanetType?.Id ?? "random_planet";
        }

        private bool IsPersistentMapPinPlanet => _setup != null && (_setup.IsLobbyPlanet || IsOverworldCradle);

        private void SyncVisitedMotherSettlementsFromSave()
        {
            _visitedMotherSettlements.Clear();
            if (_setup == null || !_setup.IsLobbyPlanet)
            {
                return;
            }

            // Settlement #1 (landing town) is always visited on Mother Planet.
            _visitedMotherSettlements.Add(0);
            LobbySave save = _setup.Services?.Save;
            if (save == null)
            {
                return;
            }

            IReadOnlyList<int> savedVisited = save.VisitedMotherSettlementsSnapshot();
            for (int i = 0; i < savedVisited.Count; i++)
            {
                _visitedMotherSettlements.Add(savedVisited[i]);
            }

            IReadOnlyList<int> defeated = save.DefeatedGatekeepersSnapshot();
            for (int i = 0; i < defeated.Count; i++)
            {
                _visitedMotherSettlements.Add(defeated[i]);
            }
        }

        private bool HasReachedMotherSettlement2()
        {
            if (_visitedMotherSettlements.Contains(1))
            {
                return true;
            }

            LobbySave save = _setup?.Services?.Save;
            return save != null && (save.HasVisitedMotherSettlement(1) || save.HasDefeatedGatekeeper(1));
        }

        private FastTravelTier CurrentFastTravelTier() =>
            FastTravelRules.UnlockedTier(BuildStorySnapshot(), _utilityModifiers, HasReachedMotherSettlement2());

        private bool IsSettlementFastTravelTargetKnown(int settlementIndex)
        {
            if (_discoveredSettlements.Contains(settlementIndex))
            {
                return true;
            }

            return _setup != null && _setup.IsLobbyPlanet && _visitedMotherSettlements.Contains(settlementIndex);
        }

        private bool ReadWorldMapInput()
        {
            if (_worldMap != null)
            {
                if ((_menuCancel != null && _menuCancel.WasPressedThisFrame()) ||
                    (_mapAction != null && PressedWithoutCommand(_mapAction)))
                {
                    CloseWorldMap();
                }
                else
                {
                    _worldMap.ReadInput(_menuInput);
                }
                return true;
            }

            if (!_homesteadBuildMode && _journal == null && _creatureBox == null && _interactTarget < 0 &&
                _mapAction != null && PressedWithoutCommand(_mapAction))
            {
                OpenWorldMap();
                return true;
            }

            return false;
        }

        internal void OpenWorldMap()
        {
            if (_worldMap != null || _serviceOverlayOpen || !_started || _ended || _interactTarget >= 0)
            {
                return;
            }

            if (_journal != null)
            {
                CloseJournal();
            }

            if (_creatureBox != null)
            {
                CloseCreatureBox();
            }

            _previousTimeScale = Time.timeScale;
            _previousPlayerInput = _rig != null && _rig.Input != null && _rig.Input.enabled;
            _previousCursorLock = Cursor.lockState;
            _previousCursorVisible = Cursor.visible;
            if (_rig?.Input != null)
            {
                _rig.Input.enabled = false;
            }
            _rig?.Character?.SetInput(Vector2.zero, _rig.Character.Facing, false, false);
            _rollRequested = false;
            _overloadRequested = false;
            _abandonArmedUntilMs = -1;
            _runInput?.Disable();
            _menuInput?.Enable();
            Time.timeScale = 0;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            _worldMapFeedback = string.Empty;
            _worldMap = new WorldMapView(transform);
            _worldMap.ConfigureCallbacks(
                RenderWorldMapGlobe,
                OnWorldMapGlobeClicked,
                CenterWorldMapOnPlayer,
                () =>
                {
                    CloseWorldMap();
                    OpenJournal(AdventurePanel.Page.Quests);
                },
                CloseWorldMap);
            float3 playerDir = _rig != null ? _rig.Config.ToDirection(PlayerPosition()) : new float3(0f, 0f, 1f);
            _worldMap.SetViewDirection(playerDir);
            _worldMap.Show();
            RebuildWorldMapUi();
        }

        internal void CloseWorldMap()
        {
            if (_worldMap == null)
            {
                return;
            }

            _worldMap.Dispose();
            _worldMap = null;
            Time.timeScale = _previousTimeScale;
            Cursor.lockState = _previousCursorLock;
            Cursor.visible = _previousCursorVisible;
            _menuInput?.Disable();
            if (_rig?.Input != null)
            {
                _rig.Input.enabled = _previousPlayerInput;
            }
            if (isActiveAndEnabled && !_ended)
            {
                _runInput?.Enable();
            }
        }

        private void DisposeWorldMap()
        {
            if (_worldMap != null)
            {
                _worldMap.Dispose();
                _worldMap = null;
            }

            _worldMapRenderer?.Dispose();
            _worldMapRenderer = null;
        }

        private void CenterWorldMapOnPlayer()
        {
            if (_worldMap == null || _rig == null)
            {
                return;
            }

            _worldMap.SetViewDirection(_rig.Config.ToDirection(PlayerPosition()));
            RenderWorldMapGlobe();
        }

        private void OnWorldMapGlobeClicked(float3 worldDir)
        {
            if (_layout != null && _layout.Settlements != null)
            {
                float snapDot = math.cos(0.11f);
                int bestIdx = -1;
                float bestDot = snapDot;
                for (int i = 0; i < _layout.Settlements.Count; i++)
                {
                    if (!LayoutClearance.IsInhabited(_layout.Settlements[i].Kind)) continue;
                    float d = math.dot(worldDir, _layout.Settlements[i].Center);
                    if (d >= bestDot)
                    {
                        bestDot = d;
                        bestIdx = i;
                    }
                }

                if (bestIdx >= 0)
                {
                    _selectedMapSettlementIndex = bestIdx;
                    _worldMapFeedback = $"{_copy.Ui("ui.world_map.selected_settlement")}：{SettlementDisplayName(_layout.Settlements[bestIdx])}";
                    RebuildWorldMapUi();
                    return;
                }
            }

            CollectCurrentMapPins(_worldMapPinsScratch, out _);
            int hitPin = WorldMapProjection.FindNearestPin(_worldMapPinsScratch, worldDir, 0.11f);
            if (hitPin >= 0)
            {
                WorldMapPin existing = _worldMapPinsScratch[hitPin];
                SetTrackedMapPin(existing.PinId);
                _worldMapFeedback = $"{_copy.Ui("ui.world_map.pin_tracking")}：{existing.Label}";
                RebuildWorldMapUi();
                return;
            }

            string defaultLabel = $"{PinKindLabel(_selectedPinKind)} #{_worldMapPinsScratch.Count + 1}";
            if (TryAddMapPin(worldDir, defaultLabel, _selectedPinKind, out WorldMapPin created, out string err))
            {
                SetTrackedMapPin(created.PinId);
                _worldMapFeedback = $"{_copy.Ui("ui.world_map.pin_placed")}：{created.Label}";
            }
            else
            {
                _worldMapFeedback = err;
            }

            RebuildWorldMapUi();
        }

        private void RebuildWorldMapUi()
        {
            if (_worldMap == null)
            {
                return;
            }

            FastTravelTier tier = CurrentFastTravelTier();
            string tierText = tier switch
            {
                FastTravelTier.WildernessAndCrossPlanet => _copy.Ui("ui.world_map.tier_wild"),
                FastTravelTier.SettlementToSettlement => _copy.Ui("ui.world_map.tier_settlement"),
                _ => _copy.Ui("ui.world_map.tier_locked"),
            };
            string tierClass = tier switch
            {
                FastTravelTier.WildernessAndCrossPlanet => "badge-ok",
                FastTravelTier.SettlementToSettlement => "badge-info",
                _ => "badge-warn",
            };

            string planetTitle = _setup != null && _setup.IsLobbyPlanet
                ? "母星球 · 球面星圖"
                : IsOverworldCradle
                    ? _copy.Planet("cradle_planet") + " · 球面星圖"
                    : (_setup?.PlanetType != null ? _copy.Planet(_setup.PlanetType.Id) : "隨機星球") + " · 球面星圖";

            _worldMap.SetHeader(
                planetTitle,
                tierText,
                tierClass,
                string.IsNullOrEmpty(_worldMapFeedback) ? _copy.Ui("ui.world_map.subtitle_default") : _worldMapFeedback,
                _copy.Ui("ui.world_map.legend"),
                _copy.Ui("ui.world_map.hint"),
                _copy.Ui("ui.world_map.open_quests"),
                _copy.Ui("ui.world_map.close"));

            _worldMap.BeginSideContent();

            // Cross-planet quick travel section (Mother Planet <-> Cradle Moon).
            bool onCradle = IsOverworldCradle;
            if (_setup != null && (_setup.IsLobbyPlanet || onCradle))
            {
                _worldMap.AddSectionTitle(_copy.Ui("ui.world_map.section_cross_planet"));
                bool targetCradle = !onCradle;
                FastTravelRefusal crossRefusal = FastTravelRules.CanTravelCrossPlanet(
                    tier,
                    _setup.TutorialDone || _setup.IsLobbyPlanet || onCradle,
                    _team != null && _team.InCombat,
                    _encounter != null && (_encounter.HasActiveTrainerBattle || _activeEncounterTrainerId >= 0),
                    IsInsideAnyInterior,
                    _setup.IsBeginnerQuest,
                    alreadyOnTargetPlanet: false);
                string targetPlanetName = targetCradle ? _copy.Planet("cradle_planet") : "母星球";
                string crossBody = crossRefusal == FastTravelRefusal.None
                    ? _copy.Ui("ui.world_map.cross_ready").Replace("{planet}", targetPlanetName)
                    : FastTravelRefusalText(crossRefusal);
                _worldMap.AddCard(
                    targetPlanetName,
                    crossBody,
                    selected: false,
                    (_copy.Ui("ui.world_map.travel_now"), () =>
                    {
                        if (TryFastTravelCrossPlanet(targetCradle, out string msg))
                        {
                            CloseWorldMap();
                            Toast(msg);
                        }
                        else
                        {
                            _worldMapFeedback = msg;
                            RebuildWorldMapUi();
                        }
                    }, crossRefusal == FastTravelRefusal.None, true));
            }

            // Settlements fast-travel section.
            _worldMap.AddSectionTitle(_copy.Ui("ui.world_map.section_settlements"));
            if (_layout != null && _layout.Settlements != null)
            {
                bool inSafeZone = IsPlayerInInhabitedSettlement();
                bool inCombat = _team != null && _team.InCombat;
                bool inTrainer = _encounter != null && (_encounter.HasActiveTrainerBattle || _activeEncounterTrainerId >= 0);
                bool inIndoor = IsInsideAnyInterior;
                for (int i = 0; i < _layout.Settlements.Count; i++)
                {
                    RunSettlement s = _layout.Settlements[i];
                    if (!LayoutClearance.IsInhabited(s.Kind)) continue;
                    string sName = SettlementDisplayName(s);
                    bool known = IsSettlementFastTravelTargetKnown(i);
                    FastTravelRefusal refusal = FastTravelRules.CanTeleportToSettlement(
                        tier, inSafeZone, inCombat, inTrainer, inIndoor,
                        _setup != null && _setup.IsBeginnerQuest,
                        s.Domain, known, _utilityModifiers.CanDive);
                    string sBody = known
                        ? (refusal == FastTravelRefusal.None ? _copy.Ui("ui.world_map.settlement_ready") : FastTravelRefusalText(refusal))
                        : _copy.Ui("ui.world_map.settlement_undiscovered");
                    int capturedIdx = i;
                    float3 capturedCenter = s.Center;
                    _worldMap.AddCard(
                        sName,
                        sBody,
                        selected: i == _selectedMapSettlementIndex,
                        (_copy.Ui("ui.world_map.focus_globe"), () =>
                        {
                            _selectedMapSettlementIndex = capturedIdx;
                            _worldMap?.SetViewDirection(capturedCenter);
                            RenderWorldMapGlobe();
                        }, true, false),
                        (_copy.Ui("ui.world_map.teleport_btn"), () =>
                        {
                            if (TryFastTravelToSettlement(capturedIdx, out string msg))
                            {
                                CloseWorldMap();
                                Toast(msg);
                            }
                            else
                            {
                                _worldMapFeedback = msg;
                                RebuildWorldMapUi();
                            }
                        }, refusal == FastTravelRefusal.None, true));
                }
            }

            // Custom pins section.
            CollectCurrentMapPins(_worldMapPinsScratch, out int trackedPinId);
            _worldMap.AddSectionTitle($"{_copy.Ui("ui.world_map.section_pins")}（{_worldMapPinsScratch.Count}/{LobbySave.MaxMapPins}）");
            string kindLabel = PinKindLabel(_selectedPinKind);
            _worldMap.AddCard(
                _copy.Ui("ui.world_map.pin_tools_title"),
                _copy.Ui("ui.world_map.pin_tools_body").Replace("{kind}", kindLabel),
                selected: false,
                ($"{_copy.Ui("ui.world_map.pin_cycle_kind")}：{kindLabel}", () =>
                {
                    _selectedPinKind = (WorldMapPinKind)(((int)_selectedPinKind + 1) % 4);
                    RebuildWorldMapUi();
                }, true, false),
                (_copy.Ui("ui.world_map.pin_drop_here"), () =>
                {
                    float3 here = _rig != null ? _rig.Config.ToDirection(PlayerPosition()) : new float3(0f, 0f, 1f);
                    string label = $"{PinKindLabel(_selectedPinKind)} #{_worldMapPinsScratch.Count + 1}";
                    if (TryAddMapPin(here, label, _selectedPinKind, out WorldMapPin created, out string err))
                    {
                        SetTrackedMapPin(created.PinId);
                        _worldMapFeedback = $"{_copy.Ui("ui.world_map.pin_placed")}：{created.Label}";
                    }
                    else
                    {
                        _worldMapFeedback = err;
                    }
                    RebuildWorldMapUi();
                }, _worldMapPinsScratch.Count < LobbySave.MaxMapPins, true),
                (_copy.Ui("ui.world_map.pin_clear_track"), () =>
                {
                    SetTrackedMapPin(0);
                    _worldMapFeedback = _copy.Ui("ui.world_map.pin_track_cleared");
                    RebuildWorldMapUi();
                }, trackedPinId > 0, false));

            for (int i = 0; i < _worldMapPinsScratch.Count; i++)
            {
                WorldMapPin pin = _worldMapPinsScratch[i];
                bool isTracked = pin.PinId == trackedPinId;
                int distM = _rig != null
                    ? Mathf.RoundToInt(math.acos(math.clamp(math.dot(_rig.Config.ToDirection(PlayerPosition()), pin.Direction), -1f, 1f)) * _rig.Config.Radius)
                    : 0;
                WorldMapPin capturedPin = pin;
                _worldMap.AddCard(
                    isTracked ? $"★ {pin.Label}" : pin.Label,
                    $"{PinKindLabel(pin.Kind)} · {DemoNavigation.FormatDistance(distM)}",
                    selected: isTracked,
                    (_copy.Ui("ui.world_map.focus_globe"), () =>
                    {
                        _worldMap?.SetViewDirection(capturedPin.Direction);
                        RenderWorldMapGlobe();
                    }, true, false),
                    (isTracked ? _copy.Ui("ui.world_map.pin_untrack") : _copy.Ui("ui.world_map.pin_track"), () =>
                    {
                        SetTrackedMapPin(isTracked ? 0 : capturedPin.PinId);
                        RebuildWorldMapUi();
                    }, true, !isTracked),
                    (_copy.Ui("ui.world_map.pin_remove"), () =>
                    {
                        RemoveMapPin(capturedPin.PinId);
                        RebuildWorldMapUi();
                    }, true, false));
            }

            _worldMap.FinalizeSideContent();
            RenderWorldMapGlobe();
        }

        private void RenderWorldMapGlobe()
        {
            if (_worldMap == null || _rig == null)
            {
                return;
            }

            _worldMapRenderer ??= new SphericalWorldMapRenderer();
            _worldMapRenderer.EnsureAtlasBaked(
                d => _rig.IsSea(d),
                d => _surface != null ? _surface.GroundAltitude(d) : 0f,
                _rig.Config.Radius);

            float3 playerDir = _rig.Config.ToDirection(PlayerPosition());
            float3 playerFacing = _rig.Character != null ? (float3)_rig.Character.Facing : float3.zero;
            _worldMapDungeonDirsScratch.Clear();
            if (_landmarks != null && _landmarks.Entrances != null && _landmarks.Landmarks != null)
            {
                for (int i = 0; i < _landmarks.Entrances.Count; i++)
                {
                    int li = _landmarks.Entrances[i].LandmarkIndex;
                    if (li >= 0 && li < _landmarks.Landmarks.Count)
                    {
                        _worldMapDungeonDirsScratch.Add(_landmarks.Landmarks[li].Direction);
                    }
                }
            }

            bool hasQuestTarget = false;
            float3 questDir = float3.zero;
            bool questIsMain = true;
            if ((_setup.IsLobbyPlanet || IsOverworldCradle) && !_setup.IsBeginnerQuest)
            {
                ResolveActiveNavigation(out QuestHintDetail detail, out hasQuestTarget, out questDir, out _);
                questIsMain = detail.Kind == QuestCategoryKind.MainStory;
            }

            CollectCurrentMapPins(_worldMapPinsScratch, out int trackedPinId);
            _worldMapRenderer.Render(
                _worldMap.ViewDirection,
                playerDir,
                playerFacing,
                _layout,
                IsSettlementFastTravelTargetKnown,
                _selectedMapSettlementIndex,
                _setup.IsLobbyPlanet ? _starRifts : null,
                _worldMapDungeonDirsScratch,
                hasQuestTarget,
                questDir,
                questIsMain,
                _worldMapPinsScratch,
                trackedPinId);
            _worldMap.SetGlobeTexture(_worldMapRenderer.Texture);
        }

        private void CollectCurrentMapPins(List<WorldMapPin> outList, out int trackedPinId)
        {
            outList.Clear();
            LobbySave save = _setup?.Services?.Save;
            if (IsPersistentMapPinPlanet && save != null)
            {
                IReadOnlyList<LobbySave.MapPinSaveEntry> saved = save.MapPinsSnapshot(CurrentMapPlanetId());
                for (int i = 0; i < saved.Count; i++)
                {
                    LobbySave.MapPinSaveEntry e = saved[i];
                    outList.Add(new WorldMapPin(e.PinId, e.Label, new float3(e.DirX, e.DirY, e.DirZ), (WorldMapPinKind)e.Kind));
                }
                trackedPinId = save.TrackedMapPinId;
                return;
            }

            for (int i = 0; i < _sessionMapPins.Count; i++)
            {
                outList.Add(_sessionMapPins[i]);
            }
            trackedPinId = _sessionTrackedPinId;
        }

        internal bool TryGetTrackedMapPin(out WorldMapPin pin)
        {
            CollectCurrentMapPins(_worldMapPinsScratch, out int trackedId);
            if (trackedId <= 0)
            {
                pin = default;
                return false;
            }

            for (int i = 0; i < _worldMapPinsScratch.Count; i++)
            {
                if (_worldMapPinsScratch[i].PinId == trackedId)
                {
                    pin = _worldMapPinsScratch[i];
                    return true;
                }
            }

            pin = default;
            return false;
        }

        private bool TryAddMapPin(float3 direction, string label, WorldMapPinKind kind, out WorldMapPin created, out string error)
        {
            error = string.Empty;
            LobbySave save = _setup?.Services?.Save;
            if (IsPersistentMapPinPlanet && save != null)
            {
                LobbySave candidate = save.Clone();
                if (!candidate.AddMapPin(CurrentMapPlanetId(), label, direction.x, direction.y, direction.z, (int)kind,
                        out LobbySave.MapPinSaveEntry entry))
                {
                    created = default;
                    error = _copy.Ui("ui.world_map.pin_limit_reached");
                    return false;
                }

                if (!_setup.Services.CommitSave(candidate, out string commitErr))
                {
                    created = default;
                    error = commitErr;
                    return false;
                }

                created = new WorldMapPin(entry.PinId, entry.Label, new float3(entry.DirX, entry.DirY, entry.DirZ),
                    (WorldMapPinKind)entry.Kind);
                InvalidateNavigationCache();
                return true;
            }

            if (_sessionMapPins.Count >= LobbySave.MaxMapPins)
            {
                created = default;
                error = _copy.Ui("ui.world_map.pin_limit_reached");
                return false;
            }

            created = new WorldMapPin(_nextSessionMapPinId++, label, direction, kind);
            _sessionMapPins.Add(created);
            InvalidateNavigationCache();
            return true;
        }

        private void RemoveMapPin(int pinId)
        {
            LobbySave save = _setup?.Services?.Save;
            if (IsPersistentMapPinPlanet && save != null)
            {
                LobbySave candidate = save.Clone();
                if (candidate.RemoveMapPin(pinId))
                {
                    _setup.Services.CommitSave(candidate, out _);
                    InvalidateNavigationCache();
                }
                return;
            }

            for (int i = 0; i < _sessionMapPins.Count; i++)
            {
                if (_sessionMapPins[i].PinId != pinId) continue;
                _sessionMapPins.RemoveAt(i);
                if (_sessionTrackedPinId == pinId) _sessionTrackedPinId = 0;
                InvalidateNavigationCache();
                return;
            }
        }

        private void SetTrackedMapPin(int pinId)
        {
            LobbySave save = _setup?.Services?.Save;
            if (IsPersistentMapPinPlanet && save != null)
            {
                LobbySave candidate = save.Clone();
                candidate.SetTrackedMapPin(pinId);
                _setup.Services.CommitSave(candidate, out _);
                InvalidateNavigationCache();
                return;
            }

            _sessionTrackedPinId = pinId;
            InvalidateNavigationCache();
        }

        private bool TryFastTravelToSettlement(int settlementIndex, out string message)
        {
            if (_layout == null || settlementIndex < 0 || settlementIndex >= _layout.Settlements.Count)
            {
                message = _copy.Ui("ui.skills.unavailable");
                return false;
            }

            RunSettlement target = _layout.Settlements[settlementIndex];
            string targetName = SettlementDisplayName(target);
            FastTravelRefusal refusal = FastTravelRules.CanTeleportToSettlement(
                CurrentFastTravelTier(),
                IsPlayerInInhabitedSettlement(),
                _team != null && _team.InCombat,
                _encounter != null && (_encounter.HasActiveTrainerBattle || _activeEncounterTrainerId >= 0),
                IsInsideAnyInterior,
                _setup != null && _setup.IsBeginnerQuest,
                target.Domain,
                IsSettlementFastTravelTargetKnown(settlementIndex),
                _utilityModifiers.CanDive);
            if (refusal != FastTravelRefusal.None)
            {
                message = refusal == FastTravelRefusal.RequiresDive
                    ? _copy.Ui("ui.skills.return_needs_dive").Replace("{target}", targetName)
                    : FastTravelRefusalText(refusal);
                return false;
            }

            RelocatePlayerAndParty(target.Center, SettlementAltitudeAt(target) + 1f);
            message = _copy.Ui("ui.skills.returned").Replace("{target}", targetName);
            return true;
        }

        private bool TryFastTravelCrossPlanet(bool toCradleMoon, out string message)
        {
            bool onCradle = IsOverworldCradle;
            FastTravelRefusal refusal = FastTravelRules.CanTravelCrossPlanet(
                CurrentFastTravelTier(),
                _setup != null && (_setup.TutorialDone || _setup.IsLobbyPlanet || onCradle),
                _team != null && _team.InCombat,
                _encounter != null && (_encounter.HasActiveTrainerBattle || _activeEncounterTrainerId >= 0),
                IsInsideAnyInterior,
                _setup != null && _setup.IsBeginnerQuest,
                alreadyOnTargetPlanet: toCradleMoon ? onCradle : (_setup != null && _setup.IsLobbyPlanet));
            if (refusal != FastTravelRefusal.None)
            {
                message = FastTravelRefusalText(refusal);
                return false;
            }

            if (toCradleMoon)
            {
                _outcome.TravelToCradleMoon = true;
                message = _copy.Ui("ui.skills.returned").Replace("{target}", _copy.Planet("cradle_planet"));
            }
            else
            {
                _outcome.TravelToLobbyPlanet = true;
                message = _copy.Ui("ui.skills.returned").Replace("{target}", "母星球");
            }

            CloseWorldMap();
            End(true, false);
            return true;
        }

        private string FastTravelRefusalText(FastTravelRefusal refusal) => refusal switch
        {
            FastTravelRefusal.Locked => _copy.Ui("ui.world_map.refusal_locked"),
            FastTravelRefusal.RequiresSettlement => _copy.Ui("ui.world_map.refusal_requires_settlement"),
            FastTravelRefusal.InCombat => _copy.Ui("ui.world_map.refusal_in_combat"),
            FastTravelRefusal.InTrainerBattle => _copy.Ui("ui.world_map.refusal_in_combat"),
            FastTravelRefusal.InIndoorDungeon => _copy.Ui("ui.world_map.refusal_indoor"),
            FastTravelRefusal.BeginnerQuestLocked => _copy.Ui("ui.world_map.refusal_locked"),
            FastTravelRefusal.TargetNotDiscovered => _copy.Ui("ui.world_map.settlement_undiscovered"),
            FastTravelRefusal.RequiresDive => _copy.Ui("ui.world_map.refusal_requires_dive"),
            _ => _copy.Ui("ui.skills.unavailable"),
        };

        private string PinKindLabel(WorldMapPinKind kind) => kind switch
        {
            WorldMapPinKind.Landmark => _copy.Ui("ui.world_map.pin_kind_landmark"),
            WorldMapPinKind.Resource => _copy.Ui("ui.world_map.pin_kind_resource"),
            WorldMapPinKind.Danger => _copy.Ui("ui.world_map.pin_kind_danger"),
            _ => _copy.Ui("ui.world_map.pin_kind_custom"),
        };
    }
}
