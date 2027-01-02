using System;
using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo.UI;
using Cosmimera.Combat;
using Cosmimera.Creatures;
using Cosmimera.Crafting;
using Cosmimera.Food;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.Planet;
using Cosmimera.Save;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class RunSession
    {
        private GameHudView _hud;
        private readonly List<GameHudView.TeamMemberDisplay> _hudTeamBuffer = new List<GameHudView.TeamMemberDisplay>(6);
        private readonly List<GameHudView.KeyPromptDisplay> _hudKeyPromptBuffer = new List<GameHudView.KeyPromptDisplay>(8);
        private readonly List<GameHudView.KeyPromptDisplay> _hudTutorialKeyBuffer = new List<GameHudView.KeyPromptDisplay>(6);
        private readonly List<GameHudView.PoolHpSegmentDisplay> _hudPoolHpBuffer = new List<GameHudView.PoolHpSegmentDisplay>(4);
        private readonly List<GameHudView.StatusBadgeDisplay> _hudStatusBuffer = new List<GameHudView.StatusBadgeDisplay>(8);
        private readonly List<GameHudView.MoveSlotDisplay> _hudMoveSlotBuffer = new List<GameHudView.MoveSlotDisplay>(5);
        private readonly List<GameHudView.QuickWheelEntryDisplay> _hudQuickWheelBuffer = new List<GameHudView.QuickWheelEntryDisplay>(4);
        private readonly List<GameHudView.WorldBarDisplay> _hudWorldBarBuffer = new List<GameHudView.WorldBarDisplay>(12);
        private readonly List<GameHudView.FloatingTextDisplay> _hudFloatingTextBuffer = new List<GameHudView.FloatingTextDisplay>(16);
        private readonly List<CombatFeedback.FloatingTextSnapshot> _hudFloatingSnapshotBuffer = new List<CombatFeedback.FloatingTextSnapshot>(16);
        private static readonly string[] AilmentLabels =
        {
            "裂傷", "劇毒", "潮濕", "灼燒", "沉重", "凍傷", "亂流", "感電", "致盲", "蝕暗",
        };
        private int _lastInteractTargetHud = int.MinValue;
        private int _lastInteractChoiceHud = int.MinValue;
        private string _lastObserveTextHud;

        private InputAction _hudJumpAction;
        private InputAction _hudToggleViewAction;
        private InputAction _hudSprintAction;
        private SphericalMinimapRenderer _minimapRenderer;
        private long _hudMinimapLastRenderMs = long.MinValue;
        private readonly List<GameHudView.MinimapMarkerDisplay> _hudMinimapMarkers = new List<GameHudView.MinimapMarkerDisplay>(40);
        private readonly List<DestructibleCandidate> _hudTreasureScratch = new List<DestructibleCandidate>(24);
        private long _hudKeyPromptPulseUntilMs = -1;
        private int _hudControlsGamepad = -1;
        private int _hudKeyPromptMode = int.MinValue;
        private int _hudTutorialStageKey = int.MinValue;
        private int _hudTutorialStepKey = int.MinValue;
        private int _hudTutorialGamepad = -1;
        private int _hudPlayerGamepad = -1;
        private int _hudPlayerHp = int.MinValue;
        private int _hudPlayerMaxHp = int.MinValue;
        private long _hudPlayerRollCd = long.MinValue;
        private int _hudPlayerSelectedId = int.MinValue;
        private bool _hudDualVisible;
        private int _hudDualLeadHp = int.MinValue;
        private int _hudDualLeadMaxHp = int.MinValue;
        private int _hudDualFollowerHp = int.MinValue;
        private int _hudDualFollowerMaxHp = int.MinValue;
        private DualLeadRole _hudDualLeadRole = DualLeadRole.Primary;
        private int _hudDualReserveCount = int.MinValue;
        private int _hudStatusFoodCount = -1;
        private int _hudStatusAilmentMask = -1;
        private int _hudStatusBleed = -1;
        private WeatherKind _hudStatusWeatherKind = WeatherKind.Clear;
        private bool _hudStatusWeatherPenalty;
        private bool _hudStatusGroundSlow;
        private bool _hudLastCombatCompact;

        private bool _hudBossVisible;
        private bool _hudBossIsTrial;
        private int _hudBossId = int.MinValue;
        private int _hudBossHp = int.MinValue;
        private int _hudBossMaxHp = int.MinValue;

        private struct HudMemberKey
        {
            public int UnitId;
            public string DefId;
            public int Level;
            public int Hp;
            public int MaxHp;
            public bool Active;
            public bool IsMain;
            public bool Overloaded;
            public bool Fainted;
            public bool HasElement;
            public Element PrimaryElement;
            public string Detail;
        }

        private readonly List<HudMemberKey> _hudTeamKeys = new List<HudMemberKey>(6);
        private int _hudJournalGamepad = -1;
        private int _hudBoxState = -1;
        private int _hudPortalState = -1;
        private int _hudBuildState = -1;

        private bool _hudBuildBarInitialized;
        private bool _hudBuildBarVisible;
        private HomesteadItemKind _hudBuildBarCategory;
        private int _hudBuildBarCatalogIdx = int.MinValue;
        private ArchRegion _hudBuildBarRegion;
        private ArchEra _hudBuildBarEra;
        private float _hudBuildBarYaw = float.NaN;
        private PlacementValidationResult _hudBuildBarValid;

        private int _hudWeatherPinnedSec = int.MinValue;
        private DayPhase _hudWeatherPhase;
        private WeatherKind _hudWeatherKind;
        private WeatherKind _hudWeatherExotic;
        private WeatherKind _hudWeatherBase;
        private bool _hudWeatherOvercast;
        private string _hudWeatherStatusCached;
        private string _hudWeatherName;
        private string _hudWeatherGauge;
        private int _hudGaugeSeconds = -1;
        private float _hudMoveMult = -1f, _hudSprintMult = -1f, _hudRollMult = -1f;
        private string _hudWeatherMoveCached;

        private string _hudQuestWeatherRef;
        private string _hudQuestMoveRef;
        private bool _hudQuestBeginner;
        private BeginnerQuestStage _hudQuestBqStage;
        private BeginnerFieldStep _hudQuestBqStep;
        private int _hudQuestStepIndex = int.MinValue;
        private int _hudQuestProgress = int.MinValue;
        private bool _hudQuestComplete;
        private int _hudQuestRegion = int.MinValue;
        private int _hudQuestGamepad = -1;
        private bool _hudQuestHasTarget;
        private int _hudQuestMeters = int.MinValue;
        private bool _hudQuestHasBearing;
        private int _hudQuestBearingKind = int.MinValue;
        private int _hudQuestAngle = int.MinValue;
        private string _hudNavQuestId;
        private bool _hudNavIsMain;
        private bool _hudNavArrived;
        private string _hudNavCrossNote;
        private string _hudNavObjective;
        private string _hudNavTitle;
        private int _hudQuestArrowSector = int.MinValue;

        private int _hudPromptCaptureId = int.MinValue;
        private int _hudPromptCaptureTenths = int.MinValue;
        private int _hudPromptInteractableId = int.MinValue;
        private int _hudPromptGamepad = -1;
        private string _hudCustomPromptCached;

        private void LateUpdate() => SyncHud();

        private void SyncHud()
        {
            if (_hud == null)
            {
                _hud = new GameHudView(
                    () => OpenJournal(),
                    transform,
                    () => TryOpenCreatureBox(),
                    () => TryOpenSafeZoneStarPortal(),
                    () => ToggleHomesteadBuildMode());
                var labels = new System.Text.StringBuilder(_copy.Ui("ui.hud.command_focus"));
                labels.Append("!?0123456789% · 需擊倒後收服失衡+CRITMISSSTAGGERGRAZE反制架勢弱:O2◈菁英▼");
                labels.Append(_copy.Ui("ui.vessel." + VesselKey(_vessel)));
                labels.Append(BindingLabel(_focusAction)).Append(BindingLabel(_rollAction));
                labels.Append(BindingLabel(_supportModeAction)).Append(BindingLabel(_plusMoveAction))
                    .Append(BindingLabel(_blockAction)).Append(BindingLabel(_returnToPlayerAction))
                    .Append(BindingLabel(_combatCaptureAction));
                if (_plan != null)
                {
                    var species = new HashSet<string>();
                    foreach (var spawn in _plan.Spawns)
                        if (species.Add(spawn.CreatureId)) labels.Append(_copy.Name(spawn.CreatureId));
                }
                foreach (int id in _partyUnits)
                {
                    foreach (var move in _encounter.Units[id].Moves) labels.Append(_copy.Name(move.Id));
                }
                _hud.PrepareHudGlyphs(WeatherName(WeatherKind.Rain), WeatherName(WeatherKind.Thunderstorm), labels.ToString());
            }

            if (_rig == null || _ended || _journal != null || _creatureBox != null || _serviceOverlayOpen)
            {
                _hud.SetVisible(false);
                return;
            }

            _hud.SetVisible(true);
            if (!_started)
            {
                _hud.SetLoading(true, _copy.Ui("ui.star_select.loading"));
                return;
            }

            _hud.SetLoading(false);
            SyncQuestHud();
            SyncBossHud();
            SyncTeamHud();
            SyncPlayerHud();
            SyncCombatHud();
            SyncMinimapAndEnvHud();
            SyncQuickDockHud();
            SyncCharacterArcsHud();
            SyncControlsAndPromptsHud();
            SyncTutorialHud();
            SyncDialogueHud();
            SyncWorldOverlaysHud();
        }

        private void RefreshCachedWeatherStrings()
        {
            float3 direction = _rig.Config.ToDirection(PlayerPosition());
            int pinned = _weatherControl.PinnedRemainingMs(_weather.RegionAt(direction), _nowMs);
            int pinnedSec = pinned > 0 ? (int)Math.Ceiling(pinned / 1000d) : 0;
            DayPhase phase = _weather.PhaseAt(direction, _nowMs);
            if (_hudWeatherStatusCached == null ||
                _hudWeatherPinnedSec != pinnedSec ||
                _hudWeatherPhase != phase ||
                _hudWeatherKind != _playerWeather.Kind ||
                _hudWeatherExotic != _playerWeather.Exotic ||
                _hudWeatherBase != _playerWeatherState.BaseKind ||
                _hudWeatherOvercast != _playerWeatherState.Overcast)
            {
                _hudWeatherPinnedSec = pinnedSec;
                _hudWeatherPhase = phase;
                _hudWeatherKind = _playerWeather.Kind;
                _hudWeatherExotic = _playerWeather.Exotic;
                _hudWeatherBase = _playerWeatherState.BaseKind;
                _hudWeatherOvercast = _playerWeatherState.Overcast;
                _hudWeatherName = WeatherName(_playerWeather.Kind);
                _hudGaugeSeconds = -1;
                _hudWeatherStatusCached = WeatherStatusText();
            }

            if (_hudWeatherMoveCached == null ||
                _hudMoveMult != _playerWeather.PlayerMoveSpeedMultiplier ||
                _hudSprintMult != _playerWeather.PlayerSprintSpeedMultiplier ||
                _hudRollMult != _playerWeather.PlayerRollCooldownMultiplier)
            {
                _hudMoveMult = _playerWeather.PlayerMoveSpeedMultiplier;
                _hudSprintMult = _playerWeather.PlayerSprintSpeedMultiplier;
                _hudRollMult = _playerWeather.PlayerRollCooldownMultiplier;
                _hudWeatherMoveCached = WeatherMovementText();
            }
        }

        private void SyncQuestHud()
        {
            bool inCombat = _team != null && _team.InCombat;
            if (_hudLastCombatCompact != inCombat)
            {
                _hudLastCombatCompact = inCombat;
                _hud.SetQuestCompact(inCombat);
            }

            RefreshCachedWeatherStrings();
            bool beginner = _setup.IsBeginnerQuest && _bqTracker != null;
            bool overworldNav = !beginner && (_setup.IsLobbyPlanet || IsOverworldCradle);
            BeginnerQuestStage bqStage = beginner ? _bqTracker.Stage : BeginnerQuestStage.PlanetGen;
            BeginnerFieldStep bqStep = beginner ? _bqTracker.FieldStep : BeginnerFieldStep.AdventureControls;
            int stepIndex = _quest.StepIndex;
            int progress = _quest.Progress;
            bool complete = _quest.IsComplete;
            int usesGamepad = _inputHints.UsesGamepad ? 1 : 0;

            bool hasTarget = false;
            int metersRounded = 0;
            bool hasBearing = false;
            int bearingKind = 0;
            int angleRounded = 0;
            int arrowSector = 0;
            float angleRaw = 0f;

            QuestHintDetail navDetail = default;
            string navCrossNote = string.Empty;
            bool navArrived = false;
            string navQuestId = string.Empty;
            bool navIsMain = false;
            string navTitle = string.Empty;
            string navObjective = string.Empty;

            if (overworldNav)
            {
                ResolveActiveNavigation(out navDetail, out bool navHasTarget, out float3 navTargetDir, out navCrossNote);
                navQuestId = navDetail.QuestId ?? string.Empty;
                navIsMain = navDetail.Kind == QuestCategoryKind.MainStory;
                navTitle = navDetail.Title ?? string.Empty;
                navObjective = navDetail.CurrentObjective ?? string.Empty;
                if (navHasTarget)
                {
                    hasTarget = true;
                    float3 here = _rig.Config.ToDirection(PlayerPosition());
                    float meters = math.acos(math.clamp(math.dot(here, navTargetDir), -1f, 1f)) * _rig.Config.Radius;
                    metersRounded = (int)Math.Round(meters, MidpointRounding.AwayFromZero);
                    navArrived = metersRounded <= 25;
                    hasBearing = !navArrived && DemoNavigation.TryBearing(here, navTargetDir, _rig.CameraRig.Heading, out angleRaw);
                    if (hasBearing)
                    {
                        bearingKind = math.abs(angleRaw) < 10f ? 1 : (angleRaw < 0f ? 2 : 3);
                        angleRounded = bearingKind >= 2 ? (int)Math.Round(math.abs(angleRaw), MidpointRounding.AwayFromZero) : 0;
                        arrowSector = (int)Math.Round(angleRaw / 45f, MidpointRounding.AwayFromZero);
                    }
                }
            }
            else if (beginner && TryBeginnerTarget(out float3 beginnerTarget))
            {
                hasTarget = true;
                float3 here = _rig.Config.ToDirection(PlayerPosition());
                float meters = math.acos(math.clamp(math.dot(here, beginnerTarget), -1f, 1f)) * _rig.Config.Radius;
                metersRounded = (int)Math.Round(meters, MidpointRounding.AwayFromZero);
                hasBearing = DemoNavigation.TryBearing(here, beginnerTarget, _rig.CameraRig.Heading, out angleRaw);
                if (hasBearing)
                {
                    bearingKind = math.abs(angleRaw) < 10f ? 1 : (angleRaw < 0f ? 2 : 3);
                    angleRounded = bearingKind >= 2 ? (int)Math.Round(math.abs(angleRaw), MidpointRounding.AwayFromZero) : 0;
                    arrowSector = (int)Math.Round(angleRaw / 45f, MidpointRounding.AwayFromZero);
                }
            }
            else if (!beginner && !complete && TryQuestTarget(_quest.Current, out float3 target))
            {
                hasTarget = true;
                float3 here = _rig.Config.ToDirection(PlayerPosition());
                float meters = math.acos(math.clamp(math.dot(here, target), -1f, 1f)) * _rig.Config.Radius;
                metersRounded = (int)Math.Round(meters, MidpointRounding.AwayFromZero);
                hasBearing = DemoNavigation.TryBearing(here, target, _rig.CameraRig.Heading, out angleRaw);
                if (hasBearing)
                {
                    bearingKind = math.abs(angleRaw) < 10f ? 1 : (angleRaw < 0f ? 2 : 3);
                    angleRounded = bearingKind >= 2 ? (int)Math.Round(math.abs(angleRaw), MidpointRounding.AwayFromZero) : 0;
                    arrowSector = (int)Math.Round(angleRaw / 45f, MidpointRounding.AwayFromZero);
                }
            }

            if (ReferenceEquals(_hudQuestWeatherRef, _hudWeatherStatusCached) &&
                ReferenceEquals(_hudQuestMoveRef, _hudWeatherMoveCached) &&
                _hudQuestBeginner == beginner &&
                _hudQuestBqStage == bqStage &&
                _hudQuestBqStep == bqStep &&
                _hudQuestStepIndex == stepIndex &&
                _hudQuestProgress == progress &&
                _hudQuestComplete == complete &&
                _hudQuestRegion == _region &&
                _hudQuestGamepad == usesGamepad &&
                _hudQuestHasTarget == hasTarget &&
                _hudQuestMeters == metersRounded &&
                _hudQuestHasBearing == hasBearing &&
                _hudQuestBearingKind == bearingKind &&
                _hudQuestAngle == angleRounded &&
                _hudQuestArrowSector == arrowSector &&
                string.Equals(_hudNavQuestId, navQuestId, StringComparison.Ordinal) &&
                _hudNavIsMain == navIsMain &&
                _hudNavArrived == navArrived &&
                string.Equals(_hudNavCrossNote, navCrossNote, StringComparison.Ordinal) &&
                string.Equals(_hudNavObjective, navObjective, StringComparison.Ordinal) &&
                string.Equals(_hudNavTitle, navTitle, StringComparison.Ordinal))
            {
                return;
            }

            _hudQuestWeatherRef = _hudWeatherStatusCached;
            _hudQuestMoveRef = _hudWeatherMoveCached;
            _hudQuestBeginner = beginner;
            _hudQuestBqStage = bqStage;
            _hudQuestBqStep = bqStep;
            _hudQuestStepIndex = stepIndex;
            _hudQuestProgress = progress;
            _hudQuestComplete = complete;
            _hudQuestRegion = _region;
            _hudQuestGamepad = usesGamepad;
            _hudQuestHasTarget = hasTarget;
            _hudQuestMeters = metersRounded;
            _hudQuestHasBearing = hasBearing;
            _hudQuestBearingKind = bearingKind;
            _hudQuestAngle = angleRounded;
            _hudQuestArrowSector = arrowSector;
            _hudNavQuestId = navQuestId;
            _hudNavIsMain = navIsMain;
            _hudNavArrived = navArrived;
            _hudNavCrossNote = navCrossNote;
            _hudNavObjective = navObjective;
            _hudNavTitle = navTitle;

            string tag;
            string title;
            string objective;
            string compass = string.Empty;

            if (overworldNav)
            {
                tag = navIsMain ? _copy.Ui("ui.hud.quest_main_tag") : _copy.Ui("ui.hud.quest_side_tag");
                title = navTitle;
                objective = string.IsNullOrEmpty(navCrossNote)
                    ? navObjective
                    : $"{navObjective}\n{navCrossNote}";

                if (hasTarget)
                {
                    if (navArrived)
                    {
                        compass = "★ " + _copy.Ui("ui.quests.arrived");
                    }
                    else
                    {
                        string distStr = DemoNavigation.FormatDistance(metersRounded);
                        if (hasBearing)
                        {
                            string arrow = DemoNavigation.CompassArrow(angleRaw);
                            string bearing = bearingKind == 1 ? _copy.Ui("ui.hud.bearing_ahead")
                                : _copy.Ui(bearingKind == 2 ? "ui.hud.bearing_left" : "ui.hud.bearing_right")
                                    .Replace("{angle}", angleRounded.ToString());
                            compass = $"{arrow} {bearing} · {distStr}";
                        }
                        else
                        {
                            compass = $"{_copy.Ui("ui.hud.bearing_unavailable")} · {distStr}";
                        }
                    }
                }
                else if (!string.IsNullOrEmpty(navCrossNote))
                {
                    compass = _copy.Ui("ui.quests.cross_planet_tag");
                }
            }
            else
            {
                tag = beginner
                    ? _copy.Ui("ui.beginner_quest.planet_tag").Trim('【', '】', '[', ']')
                    : _copy.Ui("ui.hud.quest_tracker");
                title = _copy.ChainTitle(_plan.ChainId);
                if (beginner)
                {
                    objective = _bqTracker.CurrentInstruction(_setup.FriendId ?? string.Empty, _setup.RivalId ?? string.Empty);
                }
                else if (!complete)
                {
                    RunQuestStep s = _quest.Current;
                    objective = _copy.Step(StepType(s.Kind), (int)(_plan.Seed % 3))
                        .Replace("{count}", (s.Count - progress).ToString())
                        .Replace("{element}", _copy.Element(s.Element.ToString()))
                        .Replace("{poi}", _copy.Theme(_plan.Regions[s.Region].ThemeId))
                        .Replace("{boss}", _copy.Name(_plan.Spawns[_plan.Quest[_plan.Quest.Count - 1].TargetSpawn].CreatureId));
                }
                else
                {
                    objective = _copy.Ui("ui.hud.quest_complete").Replace("{capture}", BindingLabel(_captureAction));
                }

                if (hasTarget)
                {
                    string distStr = DemoNavigation.FormatDistance(metersRounded);
                    string arrow = hasBearing ? DemoNavigation.CompassArrow(angleRaw) + " " : string.Empty;
                    string bearing = !hasBearing ? _copy.Ui("ui.hud.bearing_unavailable")
                        : bearingKind == 1 ? _copy.Ui("ui.hud.bearing_ahead")
                        : _copy.Ui(bearingKind == 2 ? "ui.hud.bearing_left" : "ui.hud.bearing_right")
                            .Replace("{angle}", angleRounded.ToString());
                    compass = $"{arrow}{bearing} · {distStr}";
                }
            }

            string meta = string.Empty;
            if (_region >= 0)
            {
                RunRegion r = _plan.Regions[_region];
                meta = _copy.Theme(r.ThemeId) + (r.AffixId != null ? " · " + _copy.AffixName(r.AffixId) : string.Empty);
            }
            if (!string.IsNullOrEmpty(_hudWeatherStatusCached))
            {
                meta = string.IsNullOrEmpty(meta) ? _hudWeatherStatusCached : meta + "\n" + _hudWeatherStatusCached;
            }
            if (!string.IsNullOrEmpty(_hudWeatherMoveCached))
            {
                meta = string.IsNullOrEmpty(meta) ? _hudWeatherMoveCached : meta + " · " + _hudWeatherMoveCached;
            }

            _hud.SetQuest(tag, title, objective, compass, meta, beginner || (overworldNav && navIsMain));
        }

        private void SyncBossHud()
        {
            EncounterUnit trialBoss = TrialFinalBoss(out int _, out int _);
            if (trialBoss != null)
            {
                int hp = trialBoss.Combatant.Hp;
                int maxHp = trialBoss.Combatant.MaxHp;
                if (!_hudBossVisible || !_hudBossIsTrial || _hudBossId != trialBoss.Id ||
                    _hudBossHp != hp || _hudBossMaxHp != maxHp)
                {
                    _hudBossVisible = true;
                    _hudBossIsTrial = true;
                    _hudBossId = trialBoss.Id;
                    _hudBossHp = hp;
                    _hudBossMaxHp = maxHp;
                    string tTitle = _copy.Ui("ui.trial.boss_title").Replace("{terrain}", TrialTerrainName) + " · " + _copy.Name(trialBoss.Def.Id);
                    _hud.SetBossBar(true, tTitle, hp, maxHp);
                }
                return;
            }

            int bossId = BossUnit();
            if (bossId >= 0 && _wild.TryGetValue(bossId, out WildInfo info) && !info.Gone)
            {
                EncounterUnit boss = _encounter.Units[bossId];
                if (_region == _plan.BossRegion || boss.Engaged)
                {
                    int hp = boss.Combatant.Hp;
                    int maxHp = boss.Combatant.MaxHp;
                    if (!_hudBossVisible || _hudBossIsTrial || _hudBossId != bossId ||
                        _hudBossHp != hp || _hudBossMaxHp != maxHp)
                    {
                        _hudBossVisible = true;
                        _hudBossIsTrial = false;
                        _hudBossId = bossId;
                        _hudBossHp = hp;
                        _hudBossMaxHp = maxHp;
                        string title = _copy.Epithet(_plan.PlanetTypeId, (int)(_plan.Seed % 3)) + _copy.Name(boss.Def.Id);
                        _hud.SetBossBar(true, title, hp, maxHp);
                    }
                    return;
                }
            }

            if (_hudBossVisible)
            {
                _hudBossVisible = false;
                _hudBossId = int.MinValue;
                _hud.SetBossBar(false);
            }
        }

        private void SyncTeamHud()
        {
            int usesGamepad = _inputHints.UsesGamepad ? 1 : 0;
            if (_hudJournalGamepad != usesGamepad)
            {
                _hudJournalGamepad = usesGamepad;
                _hud.SetJournalButtonText(_copy.Ui("ui.journal.open") + " [" + BindingLabel(_journalAction) + "]");
            }

            int poolCount = _team != null ? _team.Pool.Count : 0;
            bool dirty = _hudTeamKeys.Count != poolCount;
            if (_team == null)
            {
                if (dirty)
                {
                    _hudTeamKeys.Clear();
                    _hudTeamBuffer.Clear();
                    _hud.SetTeam(_hudTeamBuffer);
                }
                return;
            }
            for (int i = 0; i < poolCount; i++)
            {
                int id = _team.Pool[i];
                EncounterUnit u = _encounter.Units[id];
                bool active = In(_team.Active, id);
                bool isMain = id == _mainId;
                bool overloaded = u.Combatant.IsOverloaded;
                bool fainted = u.Combatant.IsFainted;
                bool hasElement = u.Def != null && u.Def.Mastery.Count > 0;
                Element primaryElement = hasElement ? u.Def.Mastery[0].Element : default;
                string detail = string.Empty;
                if (fainted)
                {
                    detail = _copy.Ui("ui.hud.knocked_out");
                }
                else if (active)
                {
                    int slots = u.Combatant.Cooldowns.SlotCount;
                    bool allReady = true;
                    for (int s = 0; s < slots; s++)
                    {
                        if (!u.Combatant.Cooldowns.IsReady(s, _nowMs))
                        {
                            allReady = false;
                            break;
                        }
                    }

                    if (allReady)
                    {
                        // Avoid allocating cooldown strings every tick during exploration when every slot is ready.
                        detail = ReadySlotsDetail(slots);
                    }
                    else
                    {
                        for (int s = 0; s < slots; s++)
                        {
                            if (s > 0) detail += " ";
                            detail += u.Combatant.Cooldowns.IsReady(s, _nowMs)
                                ? $"S{s + 1}:{_copy.Ui("ui.hud.cd_ready")}"
                                : $"S{s + 1}:{(u.Combatant.Cooldowns.ReadyAtMs(s) - _nowMs) / 1000f:0.0}s";
                        }
                    }
                }

                if (!dirty)
                {
                    HudMemberKey k = _hudTeamKeys[i];
                    if (k.UnitId != id ||
                        !string.Equals(k.DefId, u.Def.Id, StringComparison.Ordinal) ||
                        k.Level != u.Level ||
                        k.Hp != u.Combatant.Hp ||
                        k.MaxHp != u.Combatant.MaxHp ||
                        k.Active != active ||
                        k.IsMain != isMain ||
                        k.Overloaded != overloaded ||
                        k.Fainted != fainted ||
                        k.HasElement != hasElement ||
                        k.PrimaryElement != primaryElement ||
                        !string.Equals(k.Detail, detail, StringComparison.Ordinal))
                    {
                        dirty = true;
                    }
                }

                var nextKey = new HudMemberKey
                {
                    UnitId = id,
                    DefId = u.Def.Id,
                    Level = u.Level,
                    Hp = u.Combatant.Hp,
                    MaxHp = u.Combatant.MaxHp,
                    Active = active,
                    IsMain = isMain,
                    Overloaded = overloaded,
                    Fainted = fainted,
                    HasElement = hasElement,
                    PrimaryElement = primaryElement,
                    Detail = detail,
                };
                if (i < _hudTeamKeys.Count) _hudTeamKeys[i] = nextKey;
                else _hudTeamKeys.Add(nextKey);
            }

            if (_hudTeamKeys.Count > poolCount)
            {
                _hudTeamKeys.RemoveRange(poolCount, _hudTeamKeys.Count - poolCount);
            }

            if (!dirty)
            {
                return;
            }

            _hudTeamBuffer.Clear();
            for (int i = 0; i < poolCount; i++)
            {
                HudMemberKey k = _hudTeamKeys[i];
                string mark = k.IsMain ? "★ " : k.Active ? "● " : "○ ";
                string overloadTag = k.Overloaded ? $" {_copy.Ui("ui.hud.overload_active")}" : string.Empty;
                _hudTeamBuffer.Add(new GameHudView.TeamMemberDisplay(
                    $"{mark}{_copy.Name(k.DefId)} LV{k.Level}{overloadTag}",
                    k.Hp,
                    k.MaxHp,
                    k.Detail,
                    k.Active,
                    k.HasElement ? k.PrimaryElement : (Element?)null));
            }

            _hud.SetTeam(_hudTeamBuffer);
        }

        private string _cachedReadyDetail4;
        private string _cachedReadyDetail3;
        private string _cachedReadyDetail2;
        private string _cachedReadyDetail1;

        private string ReadySlotsDetail(int slots)
        {
            string ready = _copy.Ui("ui.hud.cd_ready");
            string Build(int n)
            {
                string s = string.Empty;
                for (int i = 0; i < n; i++)
                {
                    if (i > 0) s += " ";
                    s += $"S{i + 1}:{ready}";
                }
                return s;
            }

            return slots switch
            {
                4 => _cachedReadyDetail4 ??= Build(4),
                3 => _cachedReadyDetail3 ??= Build(3),
                2 => _cachedReadyDetail2 ??= Build(2),
                1 => _cachedReadyDetail1 ??= Build(1),
                _ => Build(slots),
            };
        }

        private void SyncPlayerHud()
        {
            long rollCdLeft = math.max(0L, _lastRollAtMs + math.max(_balance.Player.RollDurationMs,
                (long)Math.Ceiling(_balance.Player.RollCooldownMs *
                    (100 + _foodBuffs.GetRollCooldownModPercent(_nowMs) + _geothermalRollCdPercent + _winterSnowRollCdPercent) / 100d)) - _nowMs);
            int usesGamepad = _inputHints.UsesGamepad ? 1 : 0;
            int selectedUnitId = _encounter != null ? _encounter.PlayerSelectedUnitId : CombatAi.NoTarget;

            bool poolDirty = _team != null && _team.Pool.Count != _hudPoolHpBuffer.Count;
            if (!poolDirty && _team != null)
            {
                for (int i = 0; i < _team.Pool.Count; i++)
                {
                    int id = _team.Pool[i];
                    EncounterUnit u = _encounter.Units[id];
                    GameHudView.PoolHpSegmentDisplay prev = _hudPoolHpBuffer[i];
                    if (prev.Hp != u.Combatant.Hp ||
                        prev.MaxHp != u.Combatant.MaxHp ||
                        prev.Selected != (id == selectedUnitId) ||
                        prev.Fainted != u.Combatant.IsFainted)
                    {
                        poolDirty = true;
                        break;
                    }
                }
            }

            if (poolDirty ||
                _hudPlayerHp != _vitals.Hp ||
                _hudPlayerMaxHp != _vitals.MaxHp ||
                _hudPlayerRollCd != rollCdLeft ||
                _hudPlayerGamepad != usesGamepad ||
                _hudPlayerSelectedId != selectedUnitId)
            {
                _hudPlayerHp = _vitals.Hp;
                _hudPlayerMaxHp = _vitals.MaxHp;
                _hudPlayerRollCd = rollCdLeft;
                _hudPlayerGamepad = usesGamepad;
                _hudPlayerSelectedId = selectedUnitId;
                string rollText = _copy.Ui("ui.hud.roll_prompt").Replace("{key}", BindingLabel(_rollAction)) +
                    (rollCdLeft > 0 ? $" ({rollCdLeft / 1000f:0.0}s)" : $" {_copy.Ui("ui.hud.cd_ready")}");
                string title = $"◆ {_copy.Ui("ui.hud.hp")} {_vitals.Hp}/{_vitals.MaxHp}";

                _hudPoolHpBuffer.Clear();
                if (_team != null && _team.Pool.Count > 0)
                {
                    for (int i = 0; i < _team.Pool.Count && i < 4; i++)
                    {
                        int id = _team.Pool[i];
                        EncounterUnit u = _encounter.Units[id];
                        bool hasElem = u.Def != null && u.Def.Mastery.Count > 0;
                        Element elem = hasElem ? u.Def.Mastery[0].Element : default;
                        _hudPoolHpBuffer.Add(new GameHudView.PoolHpSegmentDisplay(
                            u.Combatant.Hp,
                            u.Combatant.MaxHp,
                            id == selectedUnitId,
                            u.Combatant.IsFainted,
                            hasElem,
                            elem));
                    }
                    _hud.SetPlayerPoolHp(title, rollText, _vitals.Hp, _vitals.MaxHp, _hudPoolHpBuffer);
                }
                else
                {
                    _hud.SetPlayerStats(title, rollText, _vitals.Hp, _vitals.MaxHp);
                }
            }

            SyncDualCharacterHud();
            SyncPlayerStatusBadgesHud();
        }

        private void SyncDualCharacterHud()
        {
            bool visible = _encounter != null && _encounter.HasCharacterFollower;
            if (!visible)
            {
                if (_hudDualVisible)
                {
                    _hudDualVisible = false;
                    _hud.SetDualCharacterHp(default);
                }

                return;
            }

            int leadHp = _encounter.LeadCharacterHp;
            int leadMaxHp = _encounter.LeadCharacterMaxHp;
            int folHp = _encounter.FollowerCharacterHp;
            int folMaxHp = _encounter.FollowerCharacterMaxHp;
            DualLeadRole role = _encounter.ActiveLeadRole;
            int reserve = _encounter.DualAliveReserveCount;

            if (_hudDualVisible &&
                _hudDualLeadHp == leadHp &&
                _hudDualLeadMaxHp == leadMaxHp &&
                _hudDualFollowerHp == folHp &&
                _hudDualFollowerMaxHp == folMaxHp &&
                _hudDualLeadRole == role &&
                _hudDualReserveCount == reserve)
            {
                return;
            }

            _hudDualVisible = true;
            _hudDualLeadHp = leadHp;
            _hudDualLeadMaxHp = leadMaxHp;
            _hudDualFollowerHp = folHp;
            _hudDualFollowerMaxHp = folMaxHp;
            _hudDualLeadRole = role;
            _hudDualReserveCount = reserve;

            string primaryId = !string.IsNullOrEmpty(_setup.PlayerCharacterId) ? _setup.PlayerCharacterId : "ye_chengxi";
            string primaryName = ResolveCharacterDisplayName(primaryId);
            string followerName = ResolveCharacterDisplayName(_encounter.FollowerCharacterId);
            string leadName = role == DualLeadRole.Follower ? followerName : primaryName;
            string aiName = role == DualLeadRole.Follower ? primaryName : followerName;

            _hud.SetDualCharacterHp(new GameHudView.DualCharacterHpDisplay(
                visible: true,
                leadName: leadName,
                leadHp: leadHp,
                leadMaxHp: leadMaxHp,
                followerName: aiName,
                followerHp: folHp,
                followerMaxHp: folMaxHp,
                reserveCount: reserve));
        }

        private string ResolveCharacterDisplayName(string characterId)
        {
            if (string.IsNullOrEmpty(characterId))
            {
                return "主角";
            }

            if (_setup.CharacterModels != null &&
                _setup.CharacterModels.TryFind(characterId, out CharacterModelEntry entry) &&
                !string.IsNullOrEmpty(entry.displayName))
            {
                return entry.displayName;
            }

            return characterId;
        }

        private void SyncPlayerStatusBadgesHud()
        {
            int foodCount = _foodBuffs.CountActive(_nowMs);
            int ailmentMask = 0;
            int bleed = 0;
            Combatant playerCombatant = _encounter != null ? _encounter.PlayerCombatant : null;
            if (playerCombatant != null)
            {
                for (int a = 0; a < AilmentLabels.Length; a++)
                {
                    if (playerCombatant.Ailments.IsActive((Ailment)a, _nowMs))
                    {
                        ailmentMask |= 1 << a;
                    }
                }
                bleed = playerCombatant.Ailments.BleedStacks;
            }

            WeatherKind weatherKind = _playerWeather.Kind;
            bool weatherPenalty = weatherKind != WeatherKind.Clear &&
                (_playerWeather.PlayerMoveSpeedMultiplier < 0.99f ||
                 _playerWeather.PlayerVisibilityRadiusM < 90f);
            bool groundSlow = _playerWeather.PlayerGroundMultiplier < 0.99f;

            if (_hudStatusFoodCount == foodCount &&
                _hudStatusAilmentMask == ailmentMask &&
                _hudStatusBleed == bleed &&
                _hudStatusWeatherKind == weatherKind &&
                _hudStatusWeatherPenalty == weatherPenalty &&
                _hudStatusGroundSlow == groundSlow)
            {
                return;
            }

            _hudStatusFoodCount = foodCount;
            _hudStatusAilmentMask = ailmentMask;
            _hudStatusBleed = bleed;
            _hudStatusWeatherKind = weatherKind;
            _hudStatusWeatherPenalty = weatherPenalty;
            _hudStatusGroundSlow = groundSlow;

            _hudStatusBuffer.Clear();
            if (foodCount > 0)
            {
                _hudStatusBuffer.Add(new GameHudView.StatusBadgeDisplay($"料理增益 ×{foodCount}", GameHudView.StatusBadgeTone.Buff));
            }
            for (int a = 0; a < AilmentLabels.Length; a++)
            {
                if ((ailmentMask & (1 << a)) != 0)
                {
                    _hudStatusBuffer.Add(new GameHudView.StatusBadgeDisplay(AilmentLabels[a], GameHudView.StatusBadgeTone.Ailment));
                }
            }
            if (bleed > 0)
            {
                _hudStatusBuffer.Add(new GameHudView.StatusBadgeDisplay($"出血 ×{bleed}", GameHudView.StatusBadgeTone.Ailment));
            }
            if (weatherPenalty)
            {
                _hudStatusBuffer.Add(new GameHudView.StatusBadgeDisplay(WeatherName(weatherKind), GameHudView.StatusBadgeTone.Hazard));
            }
            if (groundSlow)
            {
                _hudStatusBuffer.Add(new GameHudView.StatusBadgeDisplay("地形減速", GameHudView.StatusBadgeTone.Hazard));
            }
            _hud.SetStatusBadges(_hudStatusBuffer);
        }

        private void SyncCombatHud()
        {
            if (!IsDirectControlling || _encounter == null || _team == null ||
                _mainId < 0 || _mainId >= _encounter.Units.Count)
            {
                _hud.SetCombatSkillBar(false, false, null, null, false, false, false, null, null, default);
                _hud.SetQuickWheel(false, null, null);
                return;
            }

            bool usesGamepad = _inputHints.UsesGamepad;
            EncounterUnit activeUnit = _encounter.Units[_mainId];
            bool overloadActive = activeUnit.Combatant.IsOverloaded;
            OverloadGauge overloadGauge = _encounter.PlayerOverloadGauge;
            bool plusArmed = overloadActive || (_plusMoveArmed && overloadGauge != null && overloadGauge.AvailableSegments > 0);
            _hudMoveSlotBuffer.Clear();
            int moveCount = math.min(5, activeUnit.Moves.Count);
            for (int s = 0; s < moveCount; s++)
            {
                CastMove move = activeUnit.Moves[s];
                _encounter.TryGetPlayerMoveCooldownRemainingMs(_mainId, s, _nowMs, out long remMs);
                string keyLabel = _castActions != null && s < _castActions.Length
                    ? BindingLabel(_castActions[s])
                    : (s + 1).ToString();
                _hudMoveSlotBuffer.Add(new GameHudView.MoveSlotDisplay(
                    keyLabel,
                    _copy.Name(move.Id),
                    move.Element,
                    remMs / 1000f,
                    move.BaseCooldownMs / 1000f,
                    remMs <= 0,
                    plusArmed && remMs <= 0));
            }

            GameHudView.FrozenPartnerDisplay frozen = default;
            if (_team.Active.Count > 1)
            {
                int otherId = _team.Active[0] == _mainId ? _team.Active[1] : _team.Active[0];
                if (otherId >= 0 && otherId < _encounter.Units.Count)
                {
                    EncounterUnit other = _encounter.Units[otherId];
                    int otherSlots = math.min(5, other.Moves.Count);
                    int coolingMask = 0;
                    for (int s = 0; s < otherSlots; s++)
                    {
                        if (_encounter.TryGetPlayerMoveCooldownRemainingMs(otherId, s, _nowMs, out long otherRemMs) && otherRemMs > 0)
                        {
                            coolingMask |= 1 << s;
                        }
                    }

                    bool hasElem = other.Def != null && other.Def.Mastery.Count > 0;
                    Element elem = hasElem ? other.Def.Mastery[0].Element : default;
                    string switchKey = usesGamepad ? "◀/▶" : BindingLabel(_switchAction);
                    float lockoutSec = _encounter.PlayerMoveSetSwitchRemainingMs(_nowMs) / 1000f;
                    frozen = new GameHudView.FrozenPartnerDisplay(
                        true,
                        other.Def != null ? _copy.Name(other.Def.Id) : string.Empty,
                        switchKey,
                        elem,
                        hasElem,
                        coolingMask,
                        otherSlots,
                        lockoutSec);
                }
            }

            string supportLabel = _encounter.SupportMode switch
            {
                SupportMode.Free => "支援:自由",
                SupportMode.Focus => "支援:集火",
                SupportMode.FreeAllOut => "支援:自由猛攻",
                SupportMode.FocusAllOut => "支援:集火猛攻",
                _ => _encounter.SupportMode.ToString(),
            };
            bool overloadUnlocked = _overloadUnlocked.Contains(_mainId);
            bool overloadVisible = overloadActive || overloadUnlocked;
            bool overloadReady = overloadUnlocked && !overloadActive;

            _hud.SetCombatSkillBar(
                true,
                usesGamepad,
                BindingLabel(_supportModeAction),
                supportLabel,
                overloadVisible,
                overloadReady,
                overloadActive,
                BindingLabel(_overloadAction),
                _hudMoveSlotBuffer,
                in frozen);
            int gaugeVal = overloadGauge != null ? overloadGauge.Current : 0;
            int segCost = overloadGauge != null ? overloadGauge.SegmentCost : 250;
            int maxSegs = overloadGauge != null && segCost > 0 ? overloadGauge.Max / segCost : 4;
            _hud.SetOverloadGauge(
                gaugeVal,
                segCost,
                maxSegs,
                plusArmed,
                overloadActive,
                BindingLabel(_plusMoveAction));

            if (_quickWheelOpen)
            {
                _hudQuickWheelBuffer.Clear();
                int reserveIdx = 0;
                foreach (int id in _team.Pool)
                {
                    if (In(_team.Active, id) || _encounter.Units[id].Combatant.IsFainted || _team.IsRetired(id))
                    {
                        continue;
                    }

                    EncounterUnit u = _encounter.Units[id];
                    bool hasElem = u.Def != null && u.Def.Mastery.Count > 0;
                    Element elem = hasElem ? u.Def.Mastery[0].Element : default;
                    _hudQuickWheelBuffer.Add(new GameHudView.QuickWheelEntryDisplay(
                        u.Def != null ? _copy.Name(u.Def.Id) : string.Empty,
                        u.Combatant.Hp,
                        u.Combatant.MaxHp,
                        hasElem,
                        elem,
                        reserveIdx == _quickWheelIndex));
                    reserveIdx++;
                }

                string hint = $"{BindingLabel(_menuUp)}/{BindingLabel(_menuDown)} 選擇 · {BindingLabel(_menuSubmit)} 替換 · {BindingLabel(_menuCancel)} 關閉";
                _hud.SetQuickWheel(true, hint, _hudQuickWheelBuffer);
            }
            else
            {
                _hud.SetQuickWheel(false, null, null);
            }
        }

        private void SyncMinimapAndEnvHud()
        {
            if (_rig == null || !_rig.Config.IsValid || _hud == null) return;
            _minimapRenderer ??= new SphericalMinimapRenderer();

            float3 playerPos = PlayerPosition();
            float3 playerUp = _rig.Config.ToDirection(playerPos);
            PlanetFrame frame = PlanetFrame.FromUp(playerUp);
            float3 camFwd = _rig.Camera != null ? (float3)_rig.Camera.transform.forward : frame.North;
            float minimapRangeM = _landmarks != null
                ? _landmarkDiscovery.MinimapRangeM(110f, playerUp, _landmarks, _rig.Config.Radius)
                : 110f;

            if (_nowMs - _hudMinimapLastRenderMs >= 100L || _hudMinimapLastRenderMs > _nowMs)
            {
                _hudMinimapLastRenderMs = _nowMs;
                _minimapRenderer.Render(playerUp, camFwd, _rig.Config.Radius, minimapRangeM, _layout, IsPlayerInSafeZone(), _clearance);
            }

            _hudMinimapMarkers.Clear();
            foreach (KeyValuePair<int, WildInfo> kv in _wild)
            {
                WildInfo w = kv.Value;
                if (w.Gone || !_views.TryGetValue(kv.Key, out ICreatureView view) || !view.Root.gameObject.activeSelf)
                {
                    continue;
                }

                EncounterUnit u = _encounter.Units[kv.Key];
                bool isBoss = RoleOf(w) == SpawnRole.Boss;
                if (!DemoNavigation.TryProjectToMinimap(
                        playerUp, _rig.Config.ToDirection(u.Position), camFwd,
                        _rig.Config.Radius, minimapRangeM,
                        out float nx, out float ny, out _, out bool clamped))
                {
                    continue;
                }

                if (clamped && !isBoss) continue;
                GameHudView.MinimapMarkerKind kind = u.Combatant.IsFainted
                    ? GameHudView.MinimapMarkerKind.KnockedOut
                    : (isBoss ? GameHudView.MinimapMarkerKind.Boss
                        : (u.Engaged || u.AlertState == AlertState.Alerted ? GameHudView.MinimapMarkerKind.WildAlert : GameHudView.MinimapMarkerKind.Wild));
                _hudMinimapMarkers.Add(new GameHudView.MinimapMarkerDisplay(nx, ny, kind));
            }

            for (int i = 0; i < _starRifts.Count; i++)
            {
                StarRiftEntry rift = _starRifts[i];
                if (rift.Cleared || math.lengthsq(rift.Direction) < 0.5f) continue;
                if (DemoNavigation.TryProjectToMinimap(
                        playerUp, rift.Direction, camFwd,
                        _rig.Config.Radius, minimapRangeM,
                        out float rnx, out float rny, out _, out bool rClamped) && !rClamped)
                {
                    _hudMinimapMarkers.Add(new GameHudView.MinimapMarkerDisplay(rnx, rny, GameHudView.MinimapMarkerKind.StarRift));
                }
            }

            if (_layout != null && _layout.Settlements != null)
            {
                for (int i = 0; i < _layout.Settlements.Count; i++)
                {
                    RunSettlement s = _layout.Settlements[i];
                    if (!LayoutClearance.IsInhabited(s.Kind)) continue;
                    if (DemoNavigation.TryProjectToMinimap(
                            playerUp, s.Center, camFwd,
                            _rig.Config.Radius, minimapRangeM,
                            out float snx, out float sny, out _, out bool sClamped) && !sClamped)
                    {
                        _hudMinimapMarkers.Add(new GameHudView.MinimapMarkerDisplay(snx, sny, GameHudView.MinimapMarkerKind.Settlement));
                    }
                }
            }

            if (_landmarks != null && _landmarks.Landmarks != null)
            {
                float radius = _rig.Config.Radius;
                for (int i = 0; i < _landmarks.Landmarks.Count; i++)
                {
                    RunLandmark l = _landmarks.Landmarks[i];
                    if (l.Kind == LandmarkKind.SpaceStation) continue;
                    bool isEntrance = LandmarkInteractionRules.TryFindEntrance(_landmarks, i, out _);
                    bool known = _landmarkDiscovery.IsDiscovered(i) ||
                                 _landmarkDiscovery.IsRevealed(l.Direction, _landmarks, radius);
                    if (!DemoNavigation.TryProjectToMinimap(
                            playerUp, l.Direction, camFwd,
                            radius, minimapRangeM,
                            out float lnx, out float lny, out _, out bool lClamped))
                    {
                        continue;
                    }

                    if (isEntrance && (known || !lClamped))
                    {
                        _hudMinimapMarkers.Add(new GameHudView.MinimapMarkerDisplay(lnx, lny, GameHudView.MinimapMarkerKind.DungeonEntrance));
                    }
                    else if (!lClamped)
                    {
                        _hudMinimapMarkers.Add(new GameHudView.MinimapMarkerDisplay(lnx, lny, GameHudView.MinimapMarkerKind.Landmark));
                    }
                }
            }

            if (_worldObjects != null && _utilities != null && _utilities.Contains(FieldUtility.SenseTreasure))
            {
                _hudTreasureScratch.Clear();
                _worldObjects.Query(playerPos, minimapRangeM, _hudTreasureScratch);
                int added = 0;
                for (int i = 0; i < _hudTreasureScratch.Count && added < 12; i++)
                {
                    DestructibleCandidate c = _hudTreasureScratch[i];
                    if (!c.Mineral) continue;
                    if (DemoNavigation.TryProjectToMinimap(
                            playerUp, _rig.Config.ToDirection(c.Center), camFwd,
                            _rig.Config.Radius, minimapRangeM,
                            out float tnx, out float tny, out _, out bool tClamped) && !tClamped)
                    {
                        _hudMinimapMarkers.Add(new GameHudView.MinimapMarkerDisplay(tnx, tny, GameHudView.MinimapMarkerKind.Treasure));
                        added++;
                    }
                }
            }

            // Tangent north cue around the disc rim.
            float3 northPointDir = math.normalizesafe(playerUp + frame.North * 0.05f, frame.North);
            bool hasNorth = DemoNavigation.TryProjectToMinimap(
                playerUp, northPointDir, camFwd,
                _rig.Config.Radius, 1f,
                out float northNx, out float northNy, out _, out _);

            bool hasQuestArrow = false;
            float questNx = 0f, questNy = 0f;
            bool questIsMain = true;
            ResolveActiveNavigation(out QuestHintDetail navDetail, out bool hasNavTarget, out float3 navTargetDir, out _);
            if (hasNavTarget)
            {
                questIsMain = navDetail.Kind == QuestCategoryKind.MainStory;
                hasQuestArrow = DemoNavigation.TryProjectToMinimap(
                    playerUp, navTargetDir, camFwd,
                    _rig.Config.Radius, minimapRangeM,
                    out questNx, out questNy, out _, out _);
            }

            _hud.SetMinimap(_minimapRenderer.Texture, northNx, northNy, hasNorth, hasQuestArrow, questNx, questNy, questIsMain, _hudMinimapMarkers);

            DayPhase phase = _weather != null ? _weather.PhaseAt(playerUp, _nowMs) : DayPhase.Day;
            string phaseText = phase switch
            {
                DayPhase.Dawn => "黎明",
                DayPhase.Day => "白晝",
                DayPhase.Dusk => "黃昏",
                _ => "星夜",
            };

            int pinMs = _weatherControl != null && _region >= 0 ? _weatherControl.PinnedRemainingMs(_region, _nowMs) : 0;
            int seconds = pinMs > 0 ? (int)Math.Ceiling(pinMs / 1000d) : 0;
            bool weatherControlled = seconds > 0;
            if (_hudGaugeSeconds != seconds)
            {
                _hudGaugeSeconds = seconds;
                _hudWeatherGauge = weatherControlled ? _hudWeatherName + " " + seconds + "s" : _hudWeatherName;
            }
            string weatherText = _hudWeatherGauge;

            bool inGrass = _worldObjects != null && _worldObjects.HasGrassCover(playerUp);
            bool crouching = _rig.Character != null && _rig.Character.IsCrouching;
            bool stealthSkill = _enabledUtilities != null && _enabledUtilities.Contains(FieldUtility.PartyStealth);
            bool fogCover = _playerWeather.Kind == WeatherKind.Fog;
            bool inCombat = _team != null && _team.InCombat;
            float speed = 0f;
            if (_rig.Character != null)
            {
                float3 vel = (float3)_rig.Character.Velocity;
                speed = math.length(vel - playerUp * math.dot(vel, playerUp));
            }
            _hudSprintAction ??= _actions?.FindAction("Player/Sprint");
            bool sprinting = _hudSprintAction != null && _hudSprintAction.IsPressed() && speed > Encounter.SlowStealthSpeedThresholdMs;
            bool concealed = !inCombat && (stealthSkill || (inGrass && crouching) || (inGrass && speed <= Encounter.SlowStealthSpeedThresholdMs));
            int stealthLevel = inCombat ? 5 : (sprinting ? 4 : (concealed ? 0 : (crouching || inGrass || fogCover ? 1 : (speed > Encounter.SlowStealthSpeedThresholdMs ? 3 : 2))));
            string stealthLabel = concealed ? "潛行隱蔽" : (inCombat ? "交戰暴露" : (stealthLevel <= 1 ? "低噪潛行" : (stealthLevel >= 4 ? "高噪奔跑" : "一般步伐")));
            _hud.SetEnvironmentGauges(phaseText, weatherText, weatherControlled, stealthLevel, concealed, stealthLabel);
        }

        private void SyncQuickDockHud()
        {
            if (_hud == null) return;
            bool inCombat = _team != null && _team.InCombat;
            if (inCombat || IsDirectControlling || _interactTarget >= 0 || _homesteadBuildMode)
            {
                _hud.SetQuickDock(false, (int)_dockTrack, null, null, null, null, null, null, false);
                return;
            }

            int captureTarget = FindCaptureTarget(CaptureReachM);
            if (captureTarget >= 0 && !_dockAutoFocusedCapture)
            {
                _dockTrack = QuickDockTrack.Vessel;
                _dockAutoFocusedCapture = true;
            }
            else if (captureTarget < 0)
            {
                _dockAutoFocusedCapture = false;
            }

            bool usesGamepad = _inputHints.UsesGamepad;
            string trackKey = usesGamepad ? "←/→" : "1/2/3";
            string cycleKeys = usesGamepad ? "L/R" : (BindingLabel(_cycleItemPrevAction) + "/" + BindingLabel(_cycleVesselAction));
            string useKey = BindingLabel(_captureAction);

            Texture2D icon = null;
            string itemName = string.Empty;
            string itemSub = string.Empty;

            if (_dockTrack == QuickDockTrack.Creature)
            {
                if (_team != null && _team.Pool.Count > 0)
                {
                    int idx = math.clamp(_dockCreatureIdx, 0, _team.Pool.Count - 1);
                    int unitId = _team.Pool[idx];
                    EncounterUnit u = _encounter.Units[unitId];
                    bool hasElem = u.Def != null && u.Def.Mastery.Count > 0;
                    icon = hasElem ? UiProceduralArt.ElementBadge(u.Def.Mastery[0].Element) : UiProceduralArt.Icon(UiIconKind.Star);
                    itemName = u.Def != null ? _copy.Name(u.Def.Id) : string.Empty;
                    if (u.Combatant.IsFainted) itemSub = "瀕死";
                    else if (In(_team.Active, unitId)) itemSub = $"出戰中 · {u.Combatant.Hp}/{u.Combatant.MaxHp}";
                    else itemSub = $"待機 · {u.Combatant.Hp}/{u.Combatant.MaxHp}";
                }
                else
                {
                    icon = UiProceduralArt.Icon(UiIconKind.Star);
                    itemName = "無出戰宙獸";
                    itemSub = "前往編組";
                }
            }
            else if (_dockTrack == QuickDockTrack.Vessel)
            {
                icon = UiProceduralArt.VesselIcon(_vessel);
                itemName = _craftedVessel != null ? _copy.Ui(_craftedVessel) : _copy.Ui("ui.vessel." + VesselKey(_vessel));
                if (captureTarget >= 0)
                {
                    itemSub = $"可收服 {EstimateCaptureChancePercent(captureTarget)}%";
                }
                else
                {
                    itemSub = _vessel switch
                    {
                        VesselKind.TalismanCard => "召喚 / 招牌",
                        VesselKind.GlassBead => "輔助強化",
                        _ => "被動光環",
                    };
                }
            }
            else
            {
                int total = CountQuickDockTools();
                if (total > 0)
                {
                    int idx = math.clamp(_dockToolIdx, 0, total - 1);
                    if (TryGetQuickDockTool(idx, out FoodItemSpec food, out FieldUtility util))
                    {
                        if (food != null)
                        {
                            icon = UiProceduralArt.Icon(UiIconKind.Book);
                            itemName = _copy.Ui(food.Id);
                            itemSub = $"持有 ×{_foodInventory.CountFood(food.Id)}";
                        }
                        else
                        {
                            icon = UiProceduralArt.Icon(UiIconKind.Compass);
                            itemName = _copy.Ui("utility." + util);
                            itemSub = _enabledUtilities.Contains(util) ? "已啟用" : "點擊切換";
                        }
                    }
                }
                else
                {
                    icon = UiProceduralArt.Icon(UiIconKind.Gear);
                    itemName = "無快捷工具";
                    itemSub = "背包尚無補給";
                }
            }

            _hud.SetQuickDock(true, (int)_dockTrack, trackKey, cycleKeys, useKey, icon, itemName, itemSub, captureTarget >= 0);
        }

        private void SyncCharacterArcsHud()
        {
            if (_hud == null || _rig == null || _rig.Camera == null)
            {
                _hud?.SetCharacterArcs(false, 0f, 0f, false, 0f, false, 0f, null, false, false, false, 0f);
                return;
            }

            long rollCdTotal = math.max(_balance.Player.RollDurationMs,
                (long)Math.Ceiling(_balance.Player.RollCooldownMs *
                    (100 + _foodBuffs.GetRollCooldownModPercent(_nowMs) + _geothermalRollCdPercent + _winterSnowRollCdPercent) / 100d));
            long rollCdLeft = math.max(0L, _lastRollAtMs + rollCdTotal - _nowMs);
            bool showRoll = rollCdLeft > 0;
            float rollFrac = rollCdTotal > 0 ? math.clamp(1f - (float)rollCdLeft / rollCdTotal, 0f, 1f) : 1f;

            bool perfectFlash = _nowMs < _perfectBlockFlashUntilMs;
            float stanceFrac = _encounter != null ? _encounter.PlayerStanceFraction : 0f;
            bool guardBroken = _encounter != null && _encounter.IsPlayerGuardBroken(_nowMs);
            bool showStance = _encounter != null && (_encounter.IsPlayerBlocking || guardBroken || perfectFlash || stanceFrac > 0.01f);
            bool stanceWarn = guardBroken || stanceFrac >= 0.75f;
            string stanceLabel = perfectFlash ? "完擋!" : (guardBroken ? "破防" : "架勢");

            long switchRem = _encounter != null ? _encounter.PlayerMoveSetSwitchRemainingMs(_nowMs) : 0L;
            bool showSwitch = switchRem > 0;
            float switchFrac = math.clamp(1f - switchRem / 2000f, 0f, 1f);

            if (!showRoll && !showStance && !showSwitch)
            {
                _hud.SetCharacterArcs(false, 0f, 0f, false, 0f, false, 0f, null, false, false, false, 0f);
                return;
            }

            float3 playerPos = PlayerPosition();
            Vector3 torso = (Vector3)playerPos + (Vector3)_rig.Config.ToDirection(playerPos) * 1.15f;
            Vector3 sp = _rig.Camera.WorldToScreenPoint(torso);
            if (sp.z <= 0f || Screen.width <= 0 || Screen.height <= 0)
            {
                _hud.SetCharacterArcs(false, 0f, 0f, false, 0f, false, 0f, null, false, false, false, 0f);
                return;
            }

            Vector2 panelSize = _hud.PanelLayoutSize();
            float left = Mathf.Clamp((sp.x / Screen.width) * panelSize.x + 36f, 24f, Mathf.Max(24f, panelSize.x - 130f));
            float top = Mathf.Clamp((1f - sp.y / Screen.height) * panelSize.y - 26f, 24f, Mathf.Max(24f, panelSize.y - 100f));
            _hud.SetCharacterArcs(true, left, top, showRoll, rollFrac, showStance, stanceFrac, stanceLabel, stanceWarn, perfectFlash, showSwitch, switchFrac);
        }

        private void SyncControlsAndPromptsHud()
        {
            int usesGamepad = _inputHints.UsesGamepad ? 1 : 0;
            if (_hudControlsGamepad != usesGamepad)
            {
                _hudControlsGamepad = usesGamepad;
                _hudJumpAction ??= _actions.FindAction("Player/Jump");
                _hudToggleViewAction ??= _actions.FindAction("Player/ToggleView");
                string help = _copy.Ui(usesGamepad != 0 ? "ui.hud.gamepad_help" : "ui.hud.exploration_help")
                    .Replace("{jump}", BindingLabel(_hudJumpAction))
                    .Replace("{roll}", BindingLabel(_rollAction))
                    .Replace("{view}", BindingLabel(_hudToggleViewAction))
                    .Replace("{interact}", BindingLabel(_interactAction))
                    .Replace("{target}", BindingLabel(_cycleTargetAction))
                    .Replace("{journal}", BindingLabel(_journalAction)).Replace("{codex}", BindingLabel(_codexAction))
                    .Replace("{capture}", BindingLabel(_captureAction)).Replace("{cycle}", BindingLabel(_cycleVesselAction))
                    .Replace("{abandon}", BindingLabel(_abandonAction));
                _hud.SetControlsHint(help);
            }

            int capture = _interactTarget < 0 ? FindCaptureTarget(CaptureReachM) : -1;
            bool inCombat = _team != null && _team.InCombat;
            bool directControl = IsDirectControlling;
            bool interactMenuOpen = _interactTarget >= 0;
            bool hasCapture = capture >= 0;
            bool hasCustomInteract = _interactTarget < 0 &&
                (HasBeginnerVillagePrompt() || HasLobbyGatekeeperPrompt() || _nearestMainWorldNpcIndex >= 0 ||
                 _nearestStarRiftIndex >= 0 || !string.IsNullOrEmpty(LandmarkInteractPromptText()));
            bool hasInteractable = _interactTarget < 0 && (_interactable >= 0 || hasCustomInteract);
            bool inSafeZone = IsPlayerInSafeZone();

            int boxState = (_setup.Services != null && !_setup.IsBeginnerQuest ? 1 : 0)
                | (inSafeZone ? 2 : 0)
                | (usesGamepad << 2);
            if (_hudBoxState != boxState)
            {
                _hudBoxState = boxState;
                bool showBox = (boxState & 1) != 0 && inSafeZone;
                string keyText = _boxAction != null ? BindingLabel(_boxAction) : "P";
                string boxLabel = _copy.Ui("ui.box.open_hud").Replace("{key}", keyText);
                _hud.SetCreatureBoxStatus(showBox, inSafeZone, boxLabel);
            }

            int portalState = (_setup.Services != null && !_setup.IsBeginnerQuest ? 1 : 0)
                | (inSafeZone ? 2 : 0)
                | (usesGamepad << 2);
            if (_hudPortalState != portalState)
            {
                _hudPortalState = portalState;
                bool showPortal = (portalState & 1) != 0 && inSafeZone;
                string portalKey = _portalAction != null ? BindingLabel(_portalAction) : "U";
                string portalLabel = _copy.Ui("ui.hud.portal_btn").Replace("{key}", portalKey);
                _hud.SetStarPortalStatus(showPortal, inSafeZone, portalLabel);
            }

            int buildState = (_setup.IsHomesteadPlanet ? 1 : 0)
                | (_homesteadBuildMode ? 2 : 0)
                | (usesGamepad << 2);
            if (_hudBuildState != buildState)
            {
                _hudBuildState = buildState;
                bool showBuild = (buildState & 1) != 0;
                string buildKey = _homesteadBuildAction != null ? BindingLabel(_homesteadBuildAction) : "N";
                string buildLabel = (_homesteadBuildMode
                    ? _copy.Ui("ui.hud.homestead_build_active")
                    : _copy.Ui("ui.hud.homestead_build_btn")).Replace("{key}", buildKey);
                _hud.SetHomesteadBuildStatus(showBuild, _homesteadBuildMode, buildLabel);
            }

            int keyMode = usesGamepad
                | (inCombat ? 2 : 0)
                | (directControl ? 4 : 0)
                | (interactMenuOpen ? 8 : 0)
                | (hasCapture ? 16 : 0)
                | (hasInteractable ? 32 : 0)
                | (inSafeZone ? 64 : 0)
                | (_homesteadBuildMode ? 128 : 0);

            if (_hudKeyPromptMode != keyMode)
            {
                _hudKeyPromptMode = keyMode;
                _hudKeyPromptPulseUntilMs = _nowMs + 2500L;
                _hudKeyPromptBuffer.Clear();
                if (interactMenuOpen)
                {
                    _hudKeyPromptBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_menuUp) + "/" + BindingLabel(_menuDown), "選擇"));
                    _hudKeyPromptBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_menuSubmit), "確認"));
                    _hudKeyPromptBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_menuCancel), _copy.Ui("ui.journal.close")));
                }
                else if (directControl)
                {
                    _hudKeyPromptBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_blockAction), "格擋"));
                    _hudKeyPromptBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_rollAction), "翻滾"));
                    _hudKeyPromptBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_cycleTargetAction), "鎖定"));
                    _hudKeyPromptBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_combatCaptureAction), "戰鬥收服"));
                }
                else if (inCombat)
                {
                    _hudKeyPromptBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_rollAction), "翻滾"));
                    _hudKeyPromptBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_cycleTargetAction), "鎖定"));
                    _hudKeyPromptBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_focusAction), _copy.Ui("ui.hud.command_focus")));
                    _hudKeyPromptBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_journalAction), _copy.Ui("ui.journal.open")));
                }
                else if (_homesteadBuildMode)
                {
                    _hudKeyPromptBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_buildPlaceAction), _copy.Ui("ui.homestead.build_prompt_place")));
                    _hudKeyPromptBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_buildDemolishAction), _copy.Ui("ui.homestead.build_prompt_demolish")));
                    _hudKeyPromptBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_buildPrevAction) + "/" + BindingLabel(_buildNextAction), _copy.Ui("ui.homestead.build_prompt_item")));
                    _hudKeyPromptBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_homesteadBuildAction), _copy.Ui("ui.homestead.build_prompt_exit")));
                }
                else
                {
                    _hudJumpAction ??= _actions.FindAction("Player/Jump");
                    if (hasCapture)
                    {
                        _hudKeyPromptBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_captureAction), "投擲收服"));
                        _hudKeyPromptBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_cycleVesselAction), "切器皿"));
                        _hudKeyPromptBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_cycleTargetAction), "鎖定"));
                        _hudKeyPromptBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_hudJumpAction), "跳躍"));
                    }
                    else
                    {
                        _hudKeyPromptBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_interactAction), hasInteractable ? "互動" : "觀察"));
                        _hudKeyPromptBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_hudJumpAction), "跳躍"));
                        _hudKeyPromptBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_rollAction), "翻滾"));
                        _hudKeyPromptBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_cycleTargetAction), "鎖定"));
                    }
                }

                _hud.SetKeyPrompts(_hudKeyPromptBuffer);
            }

            bool promptsPulsing = _nowMs < _hudKeyPromptPulseUntilMs;
            _hud.SetKeyPromptPulse(promptsPulsing);

            bool playerNeedsAttention = _vitals.Hp < _vitals.MaxHp || _hudStatusBuffer.Count > 0 ||
                _hudPlayerRollCd > 0 || (_encounter != null && _encounter.IsPlayerBlocking);
            bool partyNeedsAttention = false;
            if (_team != null && _encounter != null)
            {
                for (int i = 0; i < _team.Pool.Count; i++)
                {
                    EncounterUnit pu = _encounter.Units[_team.Pool[i]];
                    if (pu.Combatant.Hp < pu.Combatant.MaxHp || pu.Combatant.IsFainted)
                    {
                        partyNeedsAttention = true;
                        break;
                    }
                }
            }
            _hud.SetHudContextState(inCombat, inSafeZone, playerNeedsAttention, partyNeedsAttention, promptsPulsing);

            SyncHomesteadBuildBarHud(inCombat, directControl, interactMenuOpen);

            _hud.SetToast(_nowMs < _toastUntilMs ? _toast : null);

            if (interactMenuOpen)
            {
                _hud.SetInteractPrompt(null, null);
                _hudPromptCaptureId = int.MinValue;
                _hudPromptInteractableId = int.MinValue;
                if (_lastInteractTargetHud != _interactTarget ||
                    _lastInteractChoiceHud != (int)_interactChoice ||
                    _lastObserveTextHud != _observeText)
                {
                    _lastInteractTargetHud = _interactTarget;
                    _lastInteractChoiceHud = (int)_interactChoice;
                    _lastObserveTextHud = _observeText;
                    bool standoff = _encounter.IsConfrontationStandoff(_interactTarget);
                    string[] keys = { "ui.interact.observe", "ui.interact.provoke", "ui.interact.pet", "ui.interact.close" };
                    var options = new List<(string, System.Action)>(keys.Length);
                    for (int i = 0; i < keys.Length; i++)
                    {
                        string text = standoff && i == (int)InteractChoice.Pet ? "協助此方" : _copy.Ui(keys[i]);
                        string label = (int)_interactChoice == i ? "▶ " + text : text;
                        int choiceIdx = i;
                        options.Add((label, (System.Action)(() =>
                        {
                            _interactChoice = (InteractChoice)choiceIdx;
                            ChooseInteract(_interactChoice);
                        })));
                    }
                    EncounterUnit interactUnit = _encounter.Units[_interactTarget];
                    string title = _copy.Name(interactUnit.Def.Id);
                    string prompt = string.IsNullOrEmpty(_observeText)
                        ? $"發現野生的「{title}」（LV{interactUnit.Level}），請選擇互動方式："
                        : _observeText;
                    Texture2D thumb = Thumbnails().GetCreature(interactUnit.Def);
                    _hud.SetInteractMenu(true, title, options, thumb, prompt, (int)_interactChoice);
                }
                return;
            }

            _lastInteractTargetHud = int.MinValue;
            _hud.SetInteractMenu(false, null, null);

            if (hasCapture)
            {
                EncounterUnit capUnit = _encounter.Units[capture];
                WildInfo capWild = _wild[capture];
                bool knocked = capWild.KnockedOutAtMs >= 0;
                bool showLivePrompt = knocked || capUnit.IsFriendlyAfterConfrontation || capture == _lockedTarget ||
                    (_rig.Character != null && _rig.Character.IsCrouching);
                if (showLivePrompt)
                {
                    int tenths = knocked
                        ? (int)Math.Round(((KnockedOutWindowMs - (_nowMs - capWild.KnockedOutAtMs)) / 1000f) * 10f, MidpointRounding.AwayFromZero)
                        : EstimateCaptureChancePercent(capture);
                    if (_hudPromptCaptureId != capture || _hudPromptCaptureTenths != tenths || _hudPromptGamepad != usesGamepad)
                    {
                        _hudPromptCaptureId = capture;
                        _hudPromptCaptureTenths = tenths;
                        _hudPromptInteractableId = int.MinValue;
                        _hudPromptGamepad = usesGamepad;
                        string captureKey = directControl ? BindingLabel(_combatCaptureAction) : BindingLabel(_captureAction);
                        string prompt = knocked
                            ? _copy.Ui("ui.hud.capture_available")
                                .Replace("[{capture}] ", string.Empty)
                                .Replace("[{capture}]", string.Empty)
                                .Replace("{capture}", captureKey)
                                .Replace("{cycle}", BindingLabel(_cycleVesselAction))
                                .Replace("{name}", _copy.Name(capUnit.Def.Id))
                                .Replace("{seconds}", (tenths / 10f).ToString("0.0"))
                            : $"{_copy.Name(capUnit.Def.Id)} · 投擲收服 ({tenths}%)";
                        _hud.SetInteractPrompt(captureKey, prompt);
                    }
                    return;
                }
            }

            _hudPromptCaptureId = int.MinValue;
            string customPrompt = ResolveCustomInteractPrompt();
            if (!string.IsNullOrEmpty(customPrompt))
            {
                if (!string.Equals(_hudCustomPromptCached, customPrompt, StringComparison.Ordinal) ||
                    _hudPromptGamepad != usesGamepad)
                {
                    _hudCustomPromptCached = customPrompt;
                    _hudPromptInteractableId = int.MinValue;
                    _hudPromptGamepad = usesGamepad;
                    _hud.SetInteractPrompt(BindingLabel(_interactAction), customPrompt);
                }
                return;
            }
            _hudCustomPromptCached = null;

            if (_interactable >= 0)
            {
                if (_hudPromptInteractableId != _interactable || _hudPromptGamepad != usesGamepad)
                {
                    _hudPromptInteractableId = _interactable;
                    _hudPromptGamepad = usesGamepad;
                    string interactKey = BindingLabel(_interactAction);
                    string prompt = _copy.Ui("ui.hud.interact_prompt")
                        .Replace("{key} ", string.Empty)
                        .Replace("{key}", string.Empty)
                        .Replace("{target}", _copy.Name(_encounter.Units[_interactable].Def.Id));
                    _hud.SetInteractPrompt(interactKey, prompt);
                }
                return;
            }

            _hudPromptInteractableId = int.MinValue;
            _hud.SetInteractPrompt(null, null);
        }

        private void SyncHomesteadBuildBarHud(bool inCombat, bool directControl, bool interactMenuOpen)
        {
            bool show = _homesteadBuildMode && _setup != null && _setup.IsHomesteadPlanet &&
                        !inCombat && !directControl && !interactMenuOpen;
            if (!show)
            {
                if (!_hudBuildBarInitialized || _hudBuildBarVisible)
                {
                    _hudBuildBarInitialized = true;
                    _hudBuildBarVisible = false;
                    _hud.SetHomesteadBuildBar(false, null, null, null, null, false);
                }
                return;
            }

            if (_hudBuildBarInitialized &&
                _hudBuildBarVisible &&
                _hudBuildBarCategory == _buildCategory &&
                _hudBuildBarCatalogIdx == _buildCatalogIndex &&
                _hudBuildBarRegion == _buildRegion &&
                _hudBuildBarEra == _buildEra &&
                Mathf.Approximately(_hudBuildBarYaw, _buildYawDeg) &&
                _hudBuildBarValid == _lastPreviewValid)
            {
                return;
            }

            _hudBuildBarInitialized = true;
            _hudBuildBarVisible = true;
            _hudBuildBarCategory = _buildCategory;
            _hudBuildBarCatalogIdx = _buildCatalogIndex;
            _hudBuildBarRegion = _buildRegion;
            _hudBuildBarEra = _buildEra;
            _hudBuildBarYaw = _buildYawDeg;
            _hudBuildBarValid = _lastPreviewValid;

            string catTag = _copy.Ui(_buildCategory == HomesteadItemKind.Building
                ? "ui.homestead.tab_buildings"
                : "ui.homestead.tab_objects");
            string itemName = CurrentBuildDisplayLabel();
            string styleText = $"{ArchRegionLabel(_buildRegion)} · {ArchEraLabel(_buildEra)} · {_buildYawDeg:0}°";
            bool isValid = _lastPreviewValid == PlacementValidationResult.Ok;
            string statusText = isValid
                ? _copy.Ui("ui.homestead.build_hud_valid")
                : _copy.Ui("ui.homestead.build_hud_invalid");

            _hud.SetHomesteadBuildBar(true, catTag, itemName, styleText, statusText, isValid);
        }

        private string ResolveCustomInteractPrompt()
        {
            string bq = BeginnerVillagePromptText();
            if (!string.IsNullOrEmpty(bq)) return bq;

            string gk = LobbyGatekeeperPromptText();
            if (!string.IsNullOrEmpty(gk)) return gk;

            string dome = SingularityDomePromptText();
            if (!string.IsNullOrEmpty(dome)) return dome;

            string stronghold = StoryStrongholdsPromptText();
            if (!string.IsNullOrEmpty(stronghold)) return stronghold;

            string cradle = CradleLandmarkPromptText();
            if (!string.IsNullOrEmpty(cradle)) return cradle;

            if (_nearestMainWorldNpcIndex >= 0 && _nearestMainWorldNpcIndex < _mainWorldNpcs.Count)
            {
                return NpcRoleTitle(_mainWorldNpcs[_nearestMainWorldNpcIndex].Placement.Role);
            }

            if (_nearestStarRiftIndex >= 0 && _nearestStarRiftIndex < _starRifts.Count)
            {
                int stars = StarRiftRules.StarRating(_starRifts[_nearestStarRiftIndex].Size);
                return _copy.Ui("ui.star_rift.prompt").Replace("{stars}", stars.ToString());
            }

            string landmark = LandmarkInteractPromptText();
            if (!string.IsNullOrEmpty(landmark)) return landmark;

            return null;
        }

        private void SyncTutorialHud()
        {
            bool active = _setup.IsBeginnerQuest && _bqTracker != null &&
                (_bqTracker.Stage == BeginnerQuestStage.FriendWorldIntro ||
                 _bqTracker.Stage == BeginnerQuestStage.StarterSelect ||
                 _bqTracker.Stage == BeginnerQuestStage.FriendBattleTutorial ||
                 _bqTracker.Stage == BeginnerQuestStage.FriendFieldTutorial ||
                 _bqTracker.Stage == BeginnerQuestStage.BossAndRival2v2);
            if (!active)
            {
                if (_hudTutorialStageKey != -1)
                {
                    _hudTutorialStageKey = -1;
                    _hud.SetTutorial(false, null, null, null);
                }
                return;
            }

            int stageKey = (int)_bqTracker.Stage;
            int stepKey = _bqTracker.Stage == BeginnerQuestStage.FriendWorldIntro
                ? _bqTracker.VillageTourStep
                : (int)_bqTracker.FieldStep;
            int usesGamepad = _inputHints.UsesGamepad ? 1 : 0;
            if (_hudTutorialStageKey == stageKey &&
                _hudTutorialStepKey == stepKey &&
                _hudTutorialGamepad == usesGamepad)
            {
                return;
            }

            _hudTutorialStageKey = stageKey;
            _hudTutorialStepKey = stepKey;
            _hudTutorialGamepad = usesGamepad;
            _hudTutorialKeyBuffer.Clear();

            string badge;
            string title;
            if (_bqTracker.Stage == BeginnerQuestStage.FriendWorldIntro)
            {
                badge = "聚落導覽";
                title = "跟著好友了解聚落與世界觀（期間不可離開聚落）";
                _hudTutorialKeyBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_interactAction), "與好友對話"));
            }
            else if (_bqTracker.Stage == BeginnerQuestStage.StarterSelect)
            {
                badge = "選擇御三家";
                title = "在廣場走近「日／月／星」御三家並按互動鍵擇一";
                _hudTutorialKeyBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_interactAction), "查看並選擇"));
            }
            else if (_bqTracker.Stage == BeginnerQuestStage.FriendBattleTutorial)
            {
                badge = "對戰教學";
                title = "操控主控宙獸：出招、鎖定目標與格擋閃避";
                _hudTutorialKeyBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_castActions[0]), "招牌招"));
                _hudTutorialKeyBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_blockAction), "格擋"));
                _hudTutorialKeyBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_rollAction), "翻滾"));
                _hudTutorialKeyBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_cycleTargetAction), "鎖定"));
            }
            else if (_bqTracker.Stage == BeginnerQuestStage.BossAndRival2v2)
            {
                badge = "2vs2 試煉";
                title = "與好友並肩作戰，擊倒幼年 BOSS 與宿敵宙獸";
                _hudTutorialKeyBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_castActions[0]), "出招"));
                _hudTutorialKeyBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_blockAction), "格擋"));
                _hudTutorialKeyBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_switchAction), _copy.Ui("ui.hud.switch")));
            }
            else
            {
                switch (_bqTracker.FieldStep)
                {
                    case BeginnerFieldStep.HealItem:
                        badge = "教學 1/5";
                        title = "開啟冒險手冊「道具」使用治療道具";
                        _hudTutorialKeyBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_journalAction), _copy.Ui("ui.journal.open")));
                        break;
                    case BeginnerFieldStep.AdventureControls:
                        badge = "教學 2/5";
                        title = "翻滾閃避或靠近野生宙獸近身互動";
                        _hudTutorialKeyBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_rollAction), "翻滾"));
                        _hudTutorialKeyBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_interactAction), "近身互動"));
                        break;
                    case BeginnerFieldStep.GrassUpdraft:
                        badge = "教學 4/5";
                        title = "到觀測站草坡點燃乾草，靠近風向儀乘氣流升空";
                        _hudTutorialKeyBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_interactAction), "點火"));
                        break;
                    case BeginnerFieldStep.CaptureItem:
                        badge = "教學 3/5";
                        title = "擊倒遭遇的野生宙獸（非 BOSS），靠近並投擲收服器皿";
                        _hudTutorialKeyBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_captureAction), "投擲收服"));
                        _hudTutorialKeyBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_cycleVesselAction), "切換器皿"));
                        break;
                    default:
                        badge = "教學 5/5";
                        title = "依左上角羅盤前往 BOSS 巢穴";
                        _hudTutorialKeyBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_switchAction), _copy.Ui("ui.hud.switch")));
                        _hudTutorialKeyBuffer.Add(new GameHudView.KeyPromptDisplay(BindingLabel(_journalAction), _copy.Ui("ui.journal.open")));
                        break;
                }
            }

            _hud.SetTutorial(true, badge, title, _hudTutorialKeyBuffer);
        }

        private void SyncDialogueHud()
        {
            bool visible = _nowMs < _dialogueUntilMs && !string.IsNullOrEmpty(_dialogueBody);
            _hud.SetDialogue(visible, _dialogueSpeaker, _dialogueBody);
        }

        private void DisposeHud()
        {
            _minimapRenderer?.Dispose();
            _minimapRenderer = null;
            _hud?.Dispose();
            _hud = null;
        }
    }
}
