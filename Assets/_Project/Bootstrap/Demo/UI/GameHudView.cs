using System;
using System.Collections.Generic;
using Cosmimera.GameData;
using UnityEngine;
using UnityEngine.UIElements;

namespace Cosmimera.Bootstrap.Demo.UI
{
    /// <summary>
    /// UI Toolkit controller for the in-game exploration &amp; combat HUD (GameHud.uxml).
    /// </summary>
    internal sealed class GameHudView : IDisposable
    {
        internal readonly struct TeamMemberDisplay
        {
            internal readonly string Name;
            internal readonly int Hp;
            internal readonly int MaxHp;
            internal readonly string Detail;
            internal readonly bool Active;
            internal readonly Element PrimaryElement;
            internal readonly bool HasElement;

            internal TeamMemberDisplay(
                string name,
                int hp,
                int maxHp,
                string detail,
                bool active,
                Element? primaryElement = null)
            {
                Name = name;
                Hp = hp;
                MaxHp = maxHp;
                Detail = detail;
                Active = active;
                HasElement = primaryElement.HasValue;
                PrimaryElement = primaryElement.GetValueOrDefault();
            }
        }

        internal readonly struct KeyPromptDisplay
        {
            internal readonly string Key;
            internal readonly string Label;

            internal KeyPromptDisplay(string key, string label)
            {
                Key = key ?? string.Empty;
                Label = label ?? string.Empty;
            }
        }

        internal readonly struct DualCharacterHpDisplay
        {
            internal readonly bool Visible;
            internal readonly string LeadName;
            internal readonly int LeadHp;
            internal readonly int LeadMaxHp;
            internal readonly string FollowerName;
            internal readonly int FollowerHp;
            internal readonly int FollowerMaxHp;
            internal readonly int ReserveCount;

            internal DualCharacterHpDisplay(
                bool visible,
                string leadName,
                int leadHp,
                int leadMaxHp,
                string followerName,
                int followerHp,
                int followerMaxHp,
                int reserveCount)
            {
                Visible = visible;
                LeadName = leadName ?? string.Empty;
                LeadHp = leadHp;
                LeadMaxHp = leadMaxHp;
                FollowerName = followerName ?? string.Empty;
                FollowerHp = followerHp;
                FollowerMaxHp = followerMaxHp;
                ReserveCount = reserveCount;
            }
        }

        internal readonly struct PoolHpSegmentDisplay
        {
            internal readonly int Hp;
            internal readonly int MaxHp;
            internal readonly bool Selected;
            internal readonly bool Fainted;
            internal readonly bool HasElement;
            internal readonly Element Element;

            internal PoolHpSegmentDisplay(int hp, int maxHp, bool selected, bool fainted, bool hasElement, Element element)
            {
                Hp = hp;
                MaxHp = maxHp;
                Selected = selected;
                Fainted = fainted;
                HasElement = hasElement;
                Element = element;
            }
        }

        internal enum StatusBadgeTone
        {
            Buff = 0,
            Ailment = 1,
            Hazard = 2,
        }

        internal readonly struct StatusBadgeDisplay
        {
            internal readonly string Label;
            internal readonly StatusBadgeTone Tone;

            internal StatusBadgeDisplay(string label, StatusBadgeTone tone)
            {
                Label = label ?? string.Empty;
                Tone = tone;
            }
        }

        internal readonly struct MoveSlotDisplay
        {
            internal readonly string Key;
            internal readonly string Name;
            internal readonly Element Element;
            internal readonly float CooldownRemainingSec;
            internal readonly float CooldownTotalSec;
            internal readonly bool Ready;
            internal readonly bool PlusArmed;

            internal MoveSlotDisplay(
                string key,
                string name,
                Element element,
                float cooldownRemainingSec,
                float cooldownTotalSec,
                bool ready,
                bool plusArmed = false)
            {
                Key = key ?? string.Empty;
                Name = name ?? string.Empty;
                Element = element;
                CooldownRemainingSec = cooldownRemainingSec;
                CooldownTotalSec = cooldownTotalSec;
                Ready = ready;
                PlusArmed = plusArmed;
            }
        }

        internal readonly struct FrozenPartnerDisplay
        {
            internal readonly bool Visible;
            internal readonly string Name;
            internal readonly string SwitchKey;
            internal readonly Element Element;
            internal readonly bool HasElement;
            internal readonly int CoolingMask;
            internal readonly int SlotCount;
            internal readonly float LockoutSec;

            internal FrozenPartnerDisplay(
                bool visible,
                string name,
                string switchKey,
                Element element,
                bool hasElement,
                int coolingMask,
                int slotCount,
                float lockoutSec)
            {
                Visible = visible;
                Name = name ?? string.Empty;
                SwitchKey = switchKey ?? string.Empty;
                Element = element;
                HasElement = hasElement;
                CoolingMask = coolingMask;
                SlotCount = slotCount;
                LockoutSec = lockoutSec;
            }
        }

        internal readonly struct QuickWheelEntryDisplay
        {
            internal readonly string Name;
            internal readonly int Hp;
            internal readonly int MaxHp;
            internal readonly bool HasElement;
            internal readonly Element Element;
            internal readonly bool Selected;

            internal QuickWheelEntryDisplay(string name, int hp, int maxHp, bool hasElement, Element element, bool selected)
            {
                Name = name ?? string.Empty;
                Hp = hp;
                MaxHp = maxHp;
                HasElement = hasElement;
                Element = element;
                Selected = selected;
            }
        }

        internal enum MinimapMarkerKind
        {
            Wild = 0,
            WildAlert = 1,
            Boss = 2,
            KnockedOut = 3,
            StarRift = 4,
            Settlement = 5,
            Treasure = 6,
            Landmark = 7,
            DungeonEntrance = 8,
        }

        internal readonly struct MinimapMarkerDisplay
        {
            internal readonly float Nx;
            internal readonly float Ny;
            internal readonly MinimapMarkerKind Kind;

            internal MinimapMarkerDisplay(float nx, float ny, MinimapMarkerKind kind)
            {
                Nx = nx;
                Ny = ny;
                Kind = kind;
            }
        }

        internal readonly struct WorldBarDisplay
        {
            internal readonly float PanelLeft;
            internal readonly float PanelTop;
            internal readonly string AlertGlyph;
            internal readonly bool AlertEngaged;
            internal readonly float AlertFrac;
            internal readonly string AffixPlate;
            internal readonly string Name;
            internal readonly bool ShowHpBar;
            internal readonly float HpFrac;
            internal readonly bool IsWild;
            internal readonly bool ShowStagger;
            internal readonly float StaggerFrac;
            internal readonly bool IsStaggered;
            internal readonly string CaptureText;
            internal readonly Color CaptureColor;
            internal readonly string IntelText;

            internal WorldBarDisplay(
                float panelLeft,
                float panelTop,
                string alertGlyph,
                bool alertEngaged,
                float alertFrac,
                string affixPlate,
                string name,
                bool showHpBar,
                float hpFrac,
                bool isWild,
                bool showStagger,
                float staggerFrac,
                bool isStaggered,
                string captureText,
                Color captureColor,
                string intelText = "")
            {
                PanelLeft = panelLeft;
                PanelTop = panelTop;
                AlertGlyph = alertGlyph ?? string.Empty;
                AlertEngaged = alertEngaged;
                AlertFrac = alertFrac;
                AffixPlate = affixPlate ?? string.Empty;
                Name = name ?? string.Empty;
                ShowHpBar = showHpBar;
                HpFrac = hpFrac;
                IsWild = isWild;
                ShowStagger = showStagger;
                StaggerFrac = staggerFrac;
                IsStaggered = isStaggered;
                CaptureText = captureText ?? string.Empty;
                CaptureColor = captureColor;
                IntelText = intelText ?? string.Empty;
            }
        }

        internal readonly struct FloatingTextDisplay
        {
            internal readonly float PanelLeft;
            internal readonly float PanelTop;
            internal readonly string Text;
            internal readonly Color Color;
            internal readonly float Alpha;
            internal readonly bool Large;

            internal FloatingTextDisplay(float panelLeft, float panelTop, string text, Color color, float alpha, bool large)
            {
                PanelLeft = panelLeft;
                PanelTop = panelTop;
                Text = text ?? string.Empty;
                Color = color;
                Alpha = alpha;
                Large = large;
            }
        }

        private sealed class WorldBarItem
        {
            internal VisualElement Root;
            internal Label AlertLabel;
            internal VisualElement AlertTrack;
            internal VisualElement AlertFill;
            internal Label AffixLabel;
            internal Label NameLabel;
            internal VisualElement HpTrack;
            internal VisualElement HpFill;
            internal Label IntelLabel;
            internal VisualElement StaggerTrack;
            internal VisualElement StaggerFill;
            internal Label StaggerLabel;
            internal Label CaptureLabel;
        }

        private readonly UIDocument _doc;
        private readonly VisualElement _hudRoot;
        private readonly VisualElement _worldBarsLayer;
        private readonly VisualElement _lockMarkerAnchor;
        private readonly Label _lockScoutLabel;
        private readonly Label _lockChevronLabel;
        private readonly VisualElement _oxygenHudAnchor;
        private readonly Label _oxygenLabel;
        private readonly VisualElement _oxygenFill;
        private readonly VisualElement _floatingTextLayer;
        private readonly VisualElement _hitVignetteOverlay;
        private readonly VisualElement _solarFlareOverlay;
        private readonly VisualElement _rightCol;
        private readonly VisualElement _minimapFrame;
        private readonly VisualElement _loadingOverlay;
        private readonly Label _loadingLabel;
        private readonly VisualElement _questCard;
        private readonly Label _questTag;
        private readonly Label _questCompass;
        private readonly Label _questCompassLabel;
        private readonly Label _questTitle;
        private readonly Label _questBody;
        private readonly Label _questMeta;
        private readonly VisualElement _playerCombatCard;
        private readonly Label _playerCombatTitle;
        private readonly Label _playerCombatDetail;
        private readonly VisualElement _playerHpSingleTrack;
        private readonly VisualElement _playerHpFill;
        private readonly VisualElement _playerHpSegmentedTrack;
        private VisualElement _dualCharContainer;
        private Label _dualLeadLabel;
        private VisualElement _dualLeadHpFill;
        private Label _dualFollowerLabel;
        private VisualElement _dualFollowerHpFill;
        private DualCharacterHpDisplay _dualCharState;
        private readonly VisualElement _statusBadgeRow;
        private readonly VisualElement _partyCompactRow;
        private readonly VisualElement _combatSkillPanel;
        private readonly Label _supportModeKey;
        private readonly Label _supportModeLabel;
        private readonly VisualElement _overloadBadge;
        private readonly Label _overloadKey;
        private readonly Label _overloadLabel;
        private readonly VisualElement _overloadGaugeRow;
        private readonly VisualElement[] _overloadSegs = new VisualElement[4];
        private readonly VisualElement[] _overloadSegFills = new VisualElement[4];
        private readonly VisualElement _plusMoveBadge;
        private readonly Label _plusMoveKey;
        private readonly Label _plusMoveLabel;
        private readonly Label _switchLockLabel;
        private readonly VisualElement _activeMovesGroup;
        private readonly VisualElement _frozenPartnerCard;
        private readonly Label _frozenSwitchKey;
        private readonly Image _frozenElemIcon;
        private readonly Label _frozenNameLabel;
        private readonly VisualElement _frozenPipsRow;
        private readonly VisualElement _quickWheelPanel;
        private readonly VisualElement _quickWheelList;
        private readonly Label _quickWheelHint;
        private readonly VisualElement _bossCard;
        private readonly Label _bossNameLabel;
        private readonly Label _bossHpLabel;
        private readonly VisualElement _bossHpFill;
        private readonly VisualElement _tutorialBanner;
        private readonly Label _tutorialStepBadge;
        private readonly Label _tutorialTitle;
        private readonly VisualElement _tutorialKeys;
        private readonly Button _portalBtn;
        private readonly Label _portalBtnLabel;
        private readonly Button _buildBtn;
        private readonly Label _buildBtnLabel;
        private readonly Button _boxBtn;
        private readonly Label _boxBtnLabel;
        private readonly Button _journalBtn;
        private readonly Label _journalBtnLabel;
        private readonly VisualElement _teamList;
        private readonly Label _toastLabel;
        private readonly VisualElement _buildHudBar;
        private readonly Label _buildCategoryBadge;
        private readonly Label _buildItemLabel;
        private readonly Label _buildStyleLabel;
        private readonly Label _buildStatusBadge;
        private readonly VisualElement _interactPrompt;
        private readonly Label _interactPromptKey;
        private readonly Label _interactPromptText;
        private readonly VisualElement _interactMenu;
        private readonly Image _interactThumb;
        private readonly Label _interactTitle;
        private readonly Label _interactDialogueBody;
        private readonly VisualElement _interactButtons;
        private readonly VisualElement _dialogueBox;
        private readonly Label _dialogueSpeaker;
        private readonly Label _dialogueBody;
        private readonly VisualElement _keyPromptsRow;
        private readonly Label _controlsText;
        private readonly VisualElement _characterArcAnchor;
        private readonly VisualElement _charRollArc;
        private readonly VisualElement _charRollFill;
        private readonly VisualElement _charStanceArc;
        private readonly Label _charStanceLabel;
        private readonly VisualElement _charStanceFill;
        private readonly VisualElement _charSwitchArc;
        private readonly VisualElement _charSwitchFill;
        private readonly VisualElement _quickDockPanel;
        private readonly Label _dockSwitchKey;
        private readonly Label _dockTabCreature;
        private readonly Label _dockTabVessel;
        private readonly Label _dockTabTool;
        private readonly Image _dockIcon;
        private readonly Label _dockItemName;
        private readonly Label _dockItemSub;
        private readonly Label _dockCycleKeys;
        private readonly Label _dockUseKey;
        private readonly VisualElement _minimapEnvRow;
        private readonly Label _phaseGauge;
        private readonly Label _weatherGauge;
        private readonly VisualElement _stealthGauge;
        private readonly Label _stealthLabel;
        private readonly VisualElement[] _stealthBars = new VisualElement[5];
        private readonly Image _minimapDiscImage;
        private readonly VisualElement _minimapMarkersLayer;
        private readonly Label _minimapNorth;
        private readonly Label _minimapQuestArrow;

        private struct TeamCardState
        {
            internal bool Initialized;
            internal string Name;
            internal int Hp;
            internal int MaxHp;
            internal string Detail;
            internal bool Active;
            internal bool HasElement;
            internal Element PrimaryElement;
        }

        private readonly List<(VisualElement card, Image elemIcon, Label pip, Label name, VisualElement hpFill, VisualElement benchDot)> _teamCards
            = new List<(VisualElement, Image, Label, Label, VisualElement, VisualElement)>();
        private readonly List<TeamCardState> _teamStates = new List<TeamCardState>(6);

        private readonly List<(VisualElement seg, VisualElement fill)> _poolHpSegments
            = new List<(VisualElement, VisualElement)>(4);
        private readonly List<PoolHpSegmentDisplay> _poolHpStates = new List<PoolHpSegmentDisplay>(4);

        private readonly List<Label> _statusBadgeLabels = new List<Label>(8);
        private readonly List<StatusBadgeDisplay> _statusBadgeStates = new List<StatusBadgeDisplay>(8);

        private readonly List<(VisualElement card, VisualElement curtain, Label key, Label cd, Label name)> _moveSlotItems
            = new List<(VisualElement, VisualElement, Label, Label, Label)>(5);
        private readonly List<MoveSlotDisplay> _moveSlotStates = new List<MoveSlotDisplay>(5);

        private readonly List<VisualElement> _frozenPipItems = new List<VisualElement>(5);
        private readonly List<(VisualElement row, Image elem, Label name, Label hp)> _quickWheelItems
            = new List<(VisualElement, Image, Label, Label)>(4);
        private readonly List<QuickWheelEntryDisplay> _quickWheelStates = new List<QuickWheelEntryDisplay>(4);
        private readonly List<VisualElement> _minimapMarkerDots = new List<VisualElement>(32);
        private readonly List<WorldBarItem> _worldBarPool = new List<WorldBarItem>(12);
        private readonly List<Label> _floatingTextPool = new List<Label>(16);

        private int _worldBarActiveCount;
        private int _floatingTextActiveCount;
        private bool _lockMarkerVisible;
        private bool _oxygenVisible;
        private bool _oxygenLow;
        private bool _oxygenFlash;
        private int _oxygenPct = -1;
        private float _lastHitVignetteAlpha = -1f;
        private Texture2D _lastHitVignetteTex;
        private float _lastSolarFlareAlpha = -1f;

        private bool _proHudMode;
        private bool _hudContextInitialized;
        private bool _hudInCombat;
        private bool _hudInSafeZone;
        private bool _hudPlayerAttention;
        private bool _hudPartyAttention;
        private bool _hudPromptsPulsing;
        private string _envPhaseText;
        private string _envWeatherText;
        private bool _envWeatherControlled;
        private int _envStealthLevel = -1;
        private bool _envStealthConcealed;
        private string _envStealthLabel;
        private bool _dockInitialized;
        private bool _dockVisible;
        private int _dockTrackIndex = -1;
        private string _dockSwitchKeyText;
        private string _dockCycleKeysText;
        private string _dockUseKeyText;
        private string _dockItemNameText;
        private string _dockItemSubText;
        private Texture2D _dockIconTex;
        private bool _dockCaptureHighlight;
        private bool _keyPulseActive;

        private bool _combatBarInitialized;
        private bool _combatBarVisible;
        private bool _combatGamepadLayout;
        private string _combatSupportKey;
        private string _combatSupportLabel;
        private bool _combatOverloadVisible;
        private bool _combatOverloadReady;
        private bool _combatOverloadActive;
        private string _combatOverloadKey;
        private bool _gaugeInitialized;
        private int _gaugeValue = -1;
        private int _gaugeSegCost = -1;
        private int _gaugeMaxSegs = -1;
        private bool _gaugePlusArmed;
        private bool _gaugeOverloaded;
        private string _gaugePlusKey;
        private FrozenPartnerDisplay _frozenPartnerState;
        private bool _quickWheelInitialized;
        private bool _quickWheelVisible;
        private string _quickWheelHintText;
        private bool _questCompact;

        private readonly List<(VisualElement pill, Label key, Label label)> _keyPromptItems
            = new List<(VisualElement, Label, Label)>();
        private readonly List<KeyPromptDisplay> _keyPromptStates = new List<KeyPromptDisplay>(8);

        private readonly List<(VisualElement pill, Label key, Label label)> _tutorialKeyItems
            = new List<(VisualElement, Label, Label)>();
        private readonly List<KeyPromptDisplay> _tutorialKeyStates = new List<KeyPromptDisplay>(6);

        private bool _questInitialized;
        private bool _questIsMain;
        private string _questTagText;
        private string _questTitleText;
        private string _questBodyText;
        private string _questCompassText;
        private string _questMetaText;

        private bool _bossInitialized;
        private bool _bossVisible;
        private string _bossTitle;
        private int _bossHp = int.MinValue;
        private int _bossMaxHp = int.MinValue;

        private bool _tutorialInitialized;
        private bool _tutorialVisible;
        private string _tutorialBadgeText;
        private string _tutorialTitleText;

        private bool _dialogueInitialized;
        private bool _dialogueVisible;
        private string _dialogueSpeakerText;
        private string _dialogueBodyText;

        private bool _buildBarInitialized;
        private bool _buildBarVisible;
        private string _buildBarCategory;
        private string _buildBarItem;
        private string _buildBarStyle;
        private string _buildBarStatus;
        private bool _buildBarValid;
        private int _pointerOverInteractiveCount;

        internal bool IsPointerOverInteractiveButton => _pointerOverInteractiveCount > 0;

        internal GameHudView(
            Action onOpenJournal,
            Transform parent = null,
            Action onOpenCreatureBox = null,
            Action onOpenStarPortal = null,
            Action onToggleHomesteadBuild = null)
        {
            _doc = UitkRuntimeHost.CreateDocument("GameHudUI", "UI/GameHud", 50, parent);
            VisualElement root = _doc.rootVisualElement;
            _hudRoot = root.Q<VisualElement>("hudRoot");
            _worldBarsLayer = root.Q<VisualElement>("worldBarsLayer");
            _lockMarkerAnchor = root.Q<VisualElement>("lockMarkerAnchor");
            _lockScoutLabel = root.Q<Label>("lockScoutLabel");
            _lockChevronLabel = root.Q<Label>("lockChevronLabel");
            _oxygenHudAnchor = root.Q<VisualElement>("oxygenHudAnchor");
            _oxygenLabel = root.Q<Label>("oxygenLabel");
            _oxygenFill = root.Q<VisualElement>("oxygenFill");
            _floatingTextLayer = root.Q<VisualElement>("floatingTextLayer");
            _hitVignetteOverlay = root.Q<VisualElement>("hitVignetteOverlay");
            _solarFlareOverlay = root.Q<VisualElement>("solarFlareOverlay");
            _rightCol = root.Q<VisualElement>("rightCol");
            _minimapFrame = root.Q<VisualElement>("minimapFrame");
            _loadingOverlay = root.Q<VisualElement>("loadingOverlay");
            _loadingLabel = root.Q<Label>("loadingLabel");
            _questCard = root.Q<VisualElement>("questCard");
            _questTag = root.Q<Label>("questTag");
            _questCompass = root.Q<Label>("questCompass");
            _questTitle = root.Q<Label>("questTitle");
            _questBody = root.Q<Label>("questBody");
            _questMeta = root.Q<Label>("questMeta");
            _playerCombatCard = root.Q<VisualElement>("playerCombatCard");
            _playerCombatTitle = root.Q<Label>("playerCombatTitle");
            _playerCombatDetail = root.Q<Label>("playerCombatDetail");
            _playerHpSingleTrack = root.Q<VisualElement>("playerHpSingleTrack");
            _playerHpFill = root.Q<VisualElement>("playerHpFill");
            _playerHpSegmentedTrack = root.Q<VisualElement>("playerHpSegmentedTrack");
            _statusBadgeRow = root.Q<VisualElement>("statusBadgeRow");
            _partyCompactRow = root.Q<VisualElement>("partyCompactRow");
            _combatSkillPanel = root.Q<VisualElement>("combatSkillPanel");
            _supportModeKey = root.Q<Label>("supportModeKey");
            _supportModeLabel = root.Q<Label>("supportModeLabel");
            _overloadBadge = root.Q<VisualElement>("overloadBadge");
            _overloadKey = root.Q<Label>("overloadKey");
            _overloadLabel = root.Q<Label>("overloadLabel");
            _overloadGaugeRow = root.Q<VisualElement>("overloadGaugeRow");
            for (int i = 0; i < 4; i++)
            {
                _overloadSegs[i] = root.Q<VisualElement>("overloadSeg" + i);
                _overloadSegFills[i] = root.Q<VisualElement>("overloadSegFill" + i);
            }
            _plusMoveBadge = root.Q<VisualElement>("plusMoveBadge");
            _plusMoveKey = root.Q<Label>("plusMoveKey");
            _plusMoveLabel = root.Q<Label>("plusMoveLabel");
            _switchLockLabel = root.Q<Label>("switchLockLabel");
            _activeMovesGroup = root.Q<VisualElement>("activeMovesGroup");
            _frozenPartnerCard = root.Q<VisualElement>("frozenPartnerCard");
            _frozenSwitchKey = root.Q<Label>("frozenSwitchKey");
            _frozenElemIcon = root.Q<Image>("frozenElemIcon");
            _frozenNameLabel = root.Q<Label>("frozenNameLabel");
            _frozenPipsRow = root.Q<VisualElement>("frozenPipsRow");
            _quickWheelPanel = root.Q<VisualElement>("quickWheelPanel");
            _quickWheelList = root.Q<VisualElement>("quickWheelList");
            _quickWheelHint = root.Q<Label>("quickWheelHint");
            _bossCard = root.Q<VisualElement>("bossCard");
            _bossNameLabel = root.Q<Label>("bossNameLabel");
            _bossHpLabel = root.Q<Label>("bossHpLabel");
            _bossHpFill = root.Q<VisualElement>("bossHpFill");
            _tutorialBanner = root.Q<VisualElement>("tutorialBanner");
            _tutorialStepBadge = root.Q<Label>("tutorialStepBadge");
            _tutorialTitle = root.Q<Label>("tutorialTitle");
            _tutorialKeys = root.Q<VisualElement>("tutorialKeys");
            _portalBtn = root.Q<Button>("portalBtn");
            _buildBtn = root.Q<Button>("buildBtn");
            _boxBtn = root.Q<Button>("boxBtn");
            _journalBtn = root.Q<Button>("journalBtn");
            _teamList = root.Q<VisualElement>("teamList");
            _toastLabel = root.Q<Label>("toastLabel");
            _buildHudBar = root.Q<VisualElement>("buildHudBar");
            _buildCategoryBadge = root.Q<Label>("buildCategoryBadge");
            _buildItemLabel = root.Q<Label>("buildItemLabel");
            _buildStyleLabel = root.Q<Label>("buildStyleLabel");
            _buildStatusBadge = root.Q<Label>("buildStatusBadge");
            _interactPrompt = root.Q<VisualElement>("interactPrompt");
            _interactPromptKey = root.Q<Label>("interactPromptKey");
            _interactPromptText = root.Q<Label>("interactPromptText");
            _interactMenu = root.Q<VisualElement>("interactMenu");
            _interactThumb = root.Q<Image>("interactThumb");
            _interactTitle = root.Q<Label>("interactTitle");
            _interactDialogueBody = root.Q<Label>("interactDialogueBody");
            _interactButtons = root.Q<VisualElement>("interactButtons");
            _dialogueBox = root.Q<VisualElement>("dialogueBox");
            _dialogueSpeaker = root.Q<Label>("dialogueSpeaker");
            _dialogueBody = root.Q<Label>("dialogueBody");
            _keyPromptsRow = root.Q<VisualElement>("keyPromptsRow");
            _controlsText = root.Q<Label>("controlsText");
            _characterArcAnchor = root.Q<VisualElement>("characterArcAnchor");
            _charRollArc = root.Q<VisualElement>("charRollArc");
            _charRollFill = root.Q<VisualElement>("charRollFill");
            _charStanceArc = root.Q<VisualElement>("charStanceArc");
            _charStanceLabel = root.Q<Label>("charStanceLabel");
            _charStanceFill = root.Q<VisualElement>("charStanceFill");
            _charSwitchArc = root.Q<VisualElement>("charSwitchArc");
            _charSwitchFill = root.Q<VisualElement>("charSwitchFill");
            _quickDockPanel = root.Q<VisualElement>("quickDockPanel");
            _dockSwitchKey = root.Q<Label>("dockSwitchKey");
            _dockTabCreature = root.Q<Label>("dockTabCreature");
            _dockTabVessel = root.Q<Label>("dockTabVessel");
            _dockTabTool = root.Q<Label>("dockTabTool");
            _dockIcon = root.Q<Image>("dockIcon");
            _dockItemName = root.Q<Label>("dockItemName");
            _dockItemSub = root.Q<Label>("dockItemSub");
            _dockCycleKeys = root.Q<Label>("dockCycleKeys");
            _dockUseKey = root.Q<Label>("dockUseKey");
            _minimapEnvRow = root.Q<VisualElement>("minimapEnvRow");
            _phaseGauge = root.Q<Label>("phaseGauge");
            _weatherGauge = root.Q<Label>("weatherGauge");
            _stealthGauge = root.Q<VisualElement>("stealthGauge");
            _stealthLabel = root.Q<Label>("stealthLabel");
            for (int i = 0; i < 5; i++) _stealthBars[i] = root.Q<VisualElement>("stealthBar" + i);
            _minimapDiscImage = root.Q<Image>("minimapDiscImage");
            _minimapMarkersLayer = root.Q<VisualElement>("minimapMarkersLayer");
            _minimapNorth = root.Q<Label>("minimapNorth");
            _minimapQuestArrow = root.Q<Label>("minimapQuestArrow");

            _buildBtnLabel = AttachIconAndLabel(_buildBtn, UiIconKind.Build);
            _portalBtnLabel = AttachIconAndLabel(_portalBtn, UiIconKind.Portal);
            _boxBtnLabel = AttachIconAndLabel(_boxBtn, UiIconKind.Box);
            _journalBtnLabel = AttachIconAndLabel(_journalBtn, UiIconKind.Book);
            _questCompassLabel = AttachCompassIconAndLabel(_questCompass);
            UiProceduralArt.ApplySoftBannerSurface(_toastLabel);
            UiProceduralArt.ApplySoftBannerSurface(_tutorialBanner);
            UiProceduralArt.ApplyNineSliceFrame(_bossCard, washi: false);
            UiProceduralArt.ApplyNineSliceFrame(_interactMenu, washi: false);
            UiProceduralArt.ApplyNineSliceFrame(_dialogueBox, washi: true);
            UiProceduralArt.ApplyBarSheen(_bossHpFill);
            UiProceduralArt.ApplyBarSheen(_playerHpFill);

            if (_portalBtn != null)
            {
                _portalBtn.clicked += () => onOpenStarPortal?.Invoke();
                TrackInteractiveHover(_portalBtn);
            }
            if (_buildBtn != null)
            {
                _buildBtn.clicked += () => onToggleHomesteadBuild?.Invoke();
                TrackInteractiveHover(_buildBtn);
            }
            if (_boxBtn != null)
            {
                _boxBtn.clicked += () => onOpenCreatureBox?.Invoke();
                TrackInteractiveHover(_boxBtn);
            }
            if (_journalBtn != null)
            {
                _journalBtn.clicked += () => onOpenJournal?.Invoke();
                TrackInteractiveHover(_journalBtn);
            }
            TrackInteractiveHover(_interactMenu);
            PrewarmCombatElements();
        }

        internal int KeyPromptCountForTests => _keyPromptStates.Count;
        internal bool RightColFadedForTests => _rightCol != null &&
            (_rightCol.ClassListContains("hud-fade-quiet") || _rightCol.ClassListContains("hud-fade-combat-dim"));
        internal bool PlayerCardQuietForTests => _playerCombatCard != null &&
            _playerCombatCard.ClassListContains("hud-fade-quiet");
        internal bool MinimapEnvVisibleForTests => _minimapEnvRow != null && !_minimapEnvRow.ClassListContains("hidden");
        internal int WorldBarActiveCountForTests => _worldBarActiveCount;
        internal int FloatingTextActiveCountForTests => _floatingTextActiveCount;
        internal bool OxygenVisibleForTests => _oxygenVisible;
        internal bool LockMarkerVisibleForTests => _lockMarkerVisible;

        private void PrewarmCombatElements()
        {
            if (_worldBarsLayer != null)
            {
                while (_worldBarPool.Count < 12)
                {
                    WorldBarItem item = CreateWorldBarItem();
                    SetShown(item.Root, false);
                    _worldBarsLayer.Add(item.Root);
                    _worldBarPool.Add(item);
                }
            }

            if (_floatingTextLayer != null)
            {
                while (_floatingTextPool.Count < 16)
                {
                    var lbl = new Label { pickingMode = PickingMode.Ignore };
                    lbl.AddToClassList("hud-floating-text");
                    SetShown(lbl, false);
                    _floatingTextLayer.Add(lbl);
                    _floatingTextPool.Add(lbl);
                }
            }

            if (_activeMovesGroup != null)
            {
                while (_moveSlotItems.Count < 5)
                {
                    var item = CreateMoveSlotItem(gamepadLayout: false);
                    SetShown(item.card, false);
                    _activeMovesGroup.Add(item.card);
                    _moveSlotItems.Add(item);
                    _moveSlotStates.Add(default);
                }
            }

            if (_frozenPipsRow != null)
            {
                while (_frozenPipItems.Count < 5)
                {
                    var pip = new VisualElement { pickingMode = PickingMode.Ignore };
                    pip.AddToClassList("hud-frozen-pip");
                    SetShown(pip, false);
                    _frozenPipsRow.Add(pip);
                    _frozenPipItems.Add(pip);
                }
            }

            if (_keyPromptsRow != null)
            {
                while (_keyPromptItems.Count < 6)
                {
                    var pill = CreateKeyPillItem();
                    SetShown(pill.pill, false);
                    _keyPromptsRow.Add(pill.pill);
                    _keyPromptItems.Add(pill);
                }
            }
        }

        private static WorldBarItem CreateWorldBarItem()
        {
            var root = new VisualElement { pickingMode = PickingMode.Ignore };
            root.AddToClassList("hud-world-bar");

            var alertLbl = new Label { pickingMode = PickingMode.Ignore };
            alertLbl.AddToClassList("hud-world-alert");
            var alertTrack = new VisualElement { pickingMode = PickingMode.Ignore };
            alertTrack.AddToClassList("hud-world-alert-track");
            var alertFill = new VisualElement { pickingMode = PickingMode.Ignore };
            alertFill.AddToClassList("hud-world-alert-fill");
            alertTrack.Add(alertFill);

            var affixLbl = new Label { pickingMode = PickingMode.Ignore };
            affixLbl.AddToClassList("hud-world-affix");
            var nameLbl = new Label { pickingMode = PickingMode.Ignore };
            nameLbl.AddToClassList("hud-world-name");

            var hpTrack = new VisualElement { pickingMode = PickingMode.Ignore };
            hpTrack.AddToClassList("hud-world-hp-track");
            var hpFill = new VisualElement { pickingMode = PickingMode.Ignore };
            hpFill.AddToClassList("hud-world-hp-fill");
            UiProceduralArt.ApplyBarSheen(hpFill);
            hpTrack.Add(hpFill);

            var intelLbl = new Label { pickingMode = PickingMode.Ignore };
            intelLbl.AddToClassList("hud-world-intel");

            var staggerTrack = new VisualElement { pickingMode = PickingMode.Ignore };
            staggerTrack.AddToClassList("hud-world-stagger-track");
            var staggerFill = new VisualElement { pickingMode = PickingMode.Ignore };
            staggerFill.AddToClassList("hud-world-stagger-fill");
            staggerTrack.Add(staggerFill);
            var staggerLbl = new Label("失衡 +25%") { pickingMode = PickingMode.Ignore };
            staggerLbl.AddToClassList("hud-world-stagger-label");

            var captureLbl = new Label { pickingMode = PickingMode.Ignore };
            captureLbl.AddToClassList("hud-world-capture");

            root.Add(alertLbl);
            root.Add(alertTrack);
            root.Add(affixLbl);
            root.Add(nameLbl);
            root.Add(hpTrack);
            root.Add(intelLbl);
            root.Add(staggerTrack);
            root.Add(staggerLbl);
            root.Add(captureLbl);

            return new WorldBarItem
            {
                Root = root,
                AlertLabel = alertLbl,
                AlertTrack = alertTrack,
                AlertFill = alertFill,
                AffixLabel = affixLbl,
                NameLabel = nameLbl,
                HpTrack = hpTrack,
                HpFill = hpFill,
                IntelLabel = intelLbl,
                StaggerTrack = staggerTrack,
                StaggerFill = staggerFill,
                StaggerLabel = staggerLbl,
                CaptureLabel = captureLbl,
            };
        }

        private static (VisualElement card, VisualElement curtain, Label key, Label cd, Label name) CreateMoveSlotItem(bool gamepadLayout)
        {
            var card = new VisualElement { pickingMode = PickingMode.Ignore };
            card.AddToClassList("hud-move-slot");
            if (gamepadLayout) card.AddToClassList("hud-move-slot-pad");

            var curtain = new VisualElement { pickingMode = PickingMode.Ignore };
            curtain.AddToClassList("hud-move-slot-curtain");
            curtain.AddToClassList("hidden");

            var topRow = new VisualElement { pickingMode = PickingMode.Ignore };
            topRow.AddToClassList("hud-move-slot-top");
            var keyLbl = new Label { pickingMode = PickingMode.Ignore };
            keyLbl.AddToClassList("hud-move-key");
            var cdLbl = new Label { pickingMode = PickingMode.Ignore };
            cdLbl.AddToClassList("hud-move-cd");
            topRow.Add(keyLbl);
            topRow.Add(cdLbl);

            var nameLbl = new Label { pickingMode = PickingMode.Ignore };
            nameLbl.AddToClassList("hud-move-name");

            card.Add(curtain);
            card.Add(topRow);
            card.Add(nameLbl);
            return (card, curtain, keyLbl, cdLbl, nameLbl);
        }

        private static (VisualElement pill, Label key, Label label) CreateKeyPillItem()
        {
            var pill = new VisualElement { pickingMode = PickingMode.Ignore };
            pill.AddToClassList("key-pill");
            var keyLbl = new Label { pickingMode = PickingMode.Ignore };
            keyLbl.AddToClassList("key-glyph");
            var actionLbl = new Label { pickingMode = PickingMode.Ignore };
            actionLbl.AddToClassList("key-label");
            pill.Add(keyLbl);
            pill.Add(actionLbl);
            return (pill, keyLbl, actionLbl);
        }

        private void TrackInteractiveHover(VisualElement element)
        {
            if (element == null) return;
            element.RegisterCallback<PointerEnterEvent>(_ => _pointerOverInteractiveCount++);
            element.RegisterCallback<PointerLeaveEvent>(_ => _pointerOverInteractiveCount = Math.Max(0, _pointerOverInteractiveCount - 1));
        }

        internal void SetVisible(bool visible)
        {
            SetShown(_hudRoot, visible);
        }

        internal void SetLoading(bool loading, string text = null)
        {
            SetShown(_loadingOverlay, loading);
            if (!string.IsNullOrEmpty(text))
            {
                SetText(_loadingLabel, text);
            }
        }

        internal void SetQuest(string title, string body)
        {
            SetQuest(null, title, body, null, null, false);
        }

        /// <summary>Updates the top-left PLA-style quest tracker card only when content changes.</summary>
        internal void SetQuest(string tag, string title, string objective, string compass, string meta, bool isMainStory)
        {
            string safeTag = tag ?? string.Empty;
            string safeTitle = title ?? string.Empty;
            string safeBody = objective ?? string.Empty;
            string safeCompass = compass ?? string.Empty;
            string safeMeta = meta ?? string.Empty;

            if (_questInitialized &&
                _questIsMain == isMainStory &&
                string.Equals(_questTagText, safeTag, StringComparison.Ordinal) &&
                string.Equals(_questTitleText, safeTitle, StringComparison.Ordinal) &&
                string.Equals(_questBodyText, safeBody, StringComparison.Ordinal) &&
                string.Equals(_questCompassText, safeCompass, StringComparison.Ordinal) &&
                string.Equals(_questMetaText, safeMeta, StringComparison.Ordinal))
            {
                return;
            }

            _questInitialized = true;
            _questIsMain = isMainStory;
            _questTagText = safeTag;
            _questTitleText = safeTitle;
            _questBodyText = safeBody;
            _questCompassText = safeCompass;
            _questMetaText = safeMeta;

            if (_questCard != null)
            {
                if (isMainStory) _questCard.AddToClassList("hud-quest-card-main");
                else _questCard.RemoveFromClassList("hud-quest-card-main");
            }

            SetText(_questTag, safeTag);
            SetShown(_questTag, safeTag.Length > 0);
            SetText(_questCompassLabel ?? _questCompass, safeCompass);
            SetShown(_questCompass, safeCompass.Length > 0);
            SetText(_questTitle, safeTitle);
            SetText(_questBody, safeBody);
            SetText(_questMeta, safeMeta);
            SetShown(_questMeta, safeMeta.Length > 0);
        }

        internal void SetQuestCompact(bool compact)
        {
            if (_questCard == null || _questCompact == compact) return;
            _questCompact = compact;
            if (compact) _questCard.AddToClassList("hud-quest-compact");
            else _questCard.RemoveFromClassList("hud-quest-compact");
        }

        internal void SetPlayerStats(string title, string detail, int hp = -1, int maxHp = -1)
        {
            bool show = !string.IsNullOrEmpty(title);
            SetShown(_playerCombatCard, show);
            if (!show) return;

            SetText(_playerCombatTitle, title);
            SetText(_playerCombatDetail, detail ?? string.Empty);
            SetShown(_playerHpSegmentedTrack, false);

            if (_playerHpFill != null)
            {
                bool showBar = maxHp > 0 && hp >= 0;
                SetShown(_playerHpSingleTrack ?? _playerHpFill.parent, showBar);
                if (showBar)
                {
                    float pct = Mathf.Clamp01((float)hp / maxHp) * 100f;
                    _playerHpFill.style.width = Length.Percent(pct);
                    ApplyHpColorClass(_playerHpFill, hp, maxHp);
                }
            }
        }

        /// <summary>Updates the top-left BotW-style segmented shared-pool HP bar using pooled segments.</summary>
        internal void SetPlayerPoolHp(
            string title,
            string detail,
            int totalHp,
            int totalMaxHp,
            IReadOnlyList<PoolHpSegmentDisplay> segments)
        {
            if (segments == null || segments.Count == 0)
            {
                SetPlayerStats(title, detail, totalHp, totalMaxHp);
                return;
            }

            bool show = !string.IsNullOrEmpty(title);
            SetShown(_playerCombatCard, show);
            if (!show) return;

            SetText(_playerCombatTitle, title);
            SetText(_playerCombatDetail, detail ?? string.Empty);
            SetShown(_playerHpSingleTrack, false);
            SetShown(_playerHpSegmentedTrack, true);

            if (_playerHpSegmentedTrack == null) return;
            int count = segments.Count;
            while (_poolHpSegments.Count < count)
            {
                var seg = new VisualElement { pickingMode = PickingMode.Ignore };
                seg.AddToClassList("hud-hp-seg");
                var fill = new VisualElement { pickingMode = PickingMode.Ignore };
                fill.AddToClassList("hud-hp-seg-fill");
                UiProceduralArt.ApplyBarSheen(fill);
                seg.Add(fill);
                _playerHpSegmentedTrack.Add(seg);
                _poolHpSegments.Add((seg, fill));
                _poolHpStates.Add(default);
            }

            long totalWeight = 0;
            for (int i = 0; i < count; i++)
            {
                totalWeight += Math.Max(1, segments[i].MaxHp);
            }

            for (int i = 0; i < _poolHpSegments.Count; i++)
            {
                bool visible = i < count;
                SetShown(_poolHpSegments[i].seg, visible);
                if (!visible) continue;

                PoolHpSegmentDisplay next = segments[i];
                PoolHpSegmentDisplay prev = _poolHpStates[i];
                if (prev.Hp == next.Hp &&
                    prev.MaxHp == next.MaxHp &&
                    prev.Selected == next.Selected &&
                    prev.Fainted == next.Fainted &&
                    prev.HasElement == next.HasElement &&
                    prev.Element == next.Element &&
                    _poolHpSegments[i].seg.style.flexGrow.value > 0f)
                {
                    continue;
                }

                float weight = Math.Max(1, next.MaxHp) / (float)Math.Max(1L, totalWeight);
                _poolHpSegments[i].seg.style.flexGrow = weight;
                _poolHpSegments[i].seg.style.marginRight = i == count - 1 ? 0f : 3f;

                if (next.Selected) _poolHpSegments[i].seg.AddToClassList("hud-hp-seg-selected");
                else _poolHpSegments[i].seg.RemoveFromClassList("hud-hp-seg-selected");

                if (next.Fainted) _poolHpSegments[i].seg.AddToClassList("hud-hp-seg-fainted");
                else _poolHpSegments[i].seg.RemoveFromClassList("hud-hp-seg-fainted");

                float fracPct = next.MaxHp > 0 ? Mathf.Clamp01((float)next.Hp / next.MaxHp) * 100f : 0f;
                _poolHpSegments[i].fill.style.width = Length.Percent(fracPct);
                ApplyHpColorClass(_poolHpSegments[i].fill, next.Hp, next.MaxHp);
                _poolHpStates[i] = next;
            }
        }

        internal bool DualCharacterHpVisibleForTests => _dualCharState.Visible;
        internal string DualLeadHpTextForTests => _dualLeadLabel != null ? _dualLeadLabel.text : string.Empty;
        internal string DualFollowerHpTextForTests => _dualFollowerLabel != null ? _dualFollowerLabel.text : string.Empty;

        /// <summary>Updates the independent dual-character HP bars for 2 vs 2 follower mode (P2-24).</summary>
        internal void SetDualCharacterHp(in DualCharacterHpDisplay display)
        {
            if (!display.Visible)
            {
                if (_dualCharContainer != null)
                {
                    SetShown(_dualCharContainer, false);
                }

                _dualCharState = default;
                return;
            }

            if (_playerCombatCard == null)
            {
                return;
            }

            if (_dualCharContainer == null)
            {
                BuildDualCharacterHpRows();
            }

            SetShown(_dualCharContainer, true);
            if (_dualCharState.Visible &&
                _dualCharState.LeadHp == display.LeadHp &&
                _dualCharState.LeadMaxHp == display.LeadMaxHp &&
                _dualCharState.FollowerHp == display.FollowerHp &&
                _dualCharState.FollowerMaxHp == display.FollowerMaxHp &&
                _dualCharState.ReserveCount == display.ReserveCount &&
                string.Equals(_dualCharState.LeadName, display.LeadName, StringComparison.Ordinal) &&
                string.Equals(_dualCharState.FollowerName, display.FollowerName, StringComparison.Ordinal))
            {
                return;
            }

            _dualCharState = display;
            string reserveSuffix = display.ReserveCount > 0 ? $" · 後備 {display.ReserveCount}" : string.Empty;
            SetText(_dualLeadLabel, $"★ {display.LeadName} {display.LeadHp}/{display.LeadMaxHp}{reserveSuffix}");
            float leadPct = display.LeadMaxHp > 0 ? Mathf.Clamp01((float)display.LeadHp / display.LeadMaxHp) * 100f : 0f;
            _dualLeadHpFill.style.width = Length.Percent(leadPct);
            ApplyHpColorClass(_dualLeadHpFill, display.LeadHp, display.LeadMaxHp);

            SetText(_dualFollowerLabel, $"● {display.FollowerName} [AI] {display.FollowerHp}/{display.FollowerMaxHp}");
            float folPct = display.FollowerMaxHp > 0 ? Mathf.Clamp01((float)display.FollowerHp / display.FollowerMaxHp) * 100f : 0f;
            _dualFollowerHpFill.style.width = Length.Percent(folPct);
            ApplyHpColorClass(_dualFollowerHpFill, display.FollowerHp, display.FollowerMaxHp);
        }

        private void BuildDualCharacterHpRows()
        {
            _dualCharContainer = new VisualElement { name = "dualCharacterHpBox", pickingMode = PickingMode.Ignore };
            _dualCharContainer.style.flexDirection = FlexDirection.Column;
            _dualCharContainer.style.marginTop = 4f;
            _dualCharContainer.style.marginBottom = 2f;

            CreateDualHpRow("dualLeadHpRow", out _dualLeadLabel, out _dualLeadHpFill, new Color(1f, 0.94f, 0.72f, 1f));
            CreateDualHpRow("dualFollowerHpRow", out _dualFollowerLabel, out _dualFollowerHpFill, new Color(0.76f, 0.90f, 1f, 1f));

            int insertIdx = _statusBadgeRow != null ? _playerCombatCard.IndexOf(_statusBadgeRow) : -1;
            if (insertIdx >= 0)
            {
                _playerCombatCard.Insert(insertIdx, _dualCharContainer);
            }
            else
            {
                _playerCombatCard.Add(_dualCharContainer);
            }
        }

        private void CreateDualHpRow(string rowName, out Label label, out VisualElement fill, Color textColor)
        {
            var row = new VisualElement { name = rowName, pickingMode = PickingMode.Ignore };
            row.style.flexDirection = FlexDirection.Column;
            row.style.marginBottom = 3f;

            label = new Label { pickingMode = PickingMode.Ignore };
            label.style.fontSize = 11f;
            label.style.color = textColor;
            label.style.marginBottom = 2f;
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            row.Add(label);

            var track = new VisualElement { pickingMode = PickingMode.Ignore };
            track.style.height = 6f;
            track.style.backgroundColor = new Color(0.08f, 0.11f, 0.16f, 0.85f);
            track.style.borderTopLeftRadius = 3f;
            track.style.borderTopRightRadius = 3f;
            track.style.borderBottomLeftRadius = 3f;
            track.style.borderBottomRightRadius = 3f;
            track.style.overflow = Overflow.Hidden;

            fill = new VisualElement { pickingMode = PickingMode.Ignore };
            fill.style.height = Length.Percent(100f);
            fill.style.width = Length.Percent(100f);
            UiProceduralArt.ApplyBarSheen(fill);
            track.Add(fill);
            row.Add(track);

            _dualCharContainer.Add(row);
        }

        // Measurement alone misses TextCore's glyph pair table, built on first repaint.
        // Use the panel's resolved font (regular & bold), without changing layout or showing sample text.
        internal void PrepareHudGlyphs(string rain, string storm, string combat)
        {
            if (_hudRoot == null) return;
            for (int e = (int)Element.Metal; e <= (int)Element.Shadow; e++)
            {
                UiProceduralArt.ElementBadge((Element)e);
            }

            string text = rain + storm + combat + "支援:自由集火猛攻超載中強化招戰鬥格擋回角色翻滾投擲收服切器皿可%Plus+裂傷劇毒潮濕灼燒沉重凍傷亂流感電致盲蝕暗出血料理增益ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz地形減速潛行隱蔽交戰暴露低噪高奔跑一般步伐0123456789.s";
            var glyphs = new Label(text)
            {
                pickingMode = PickingMode.Ignore,
                style = { position = Position.Absolute, color = Color.clear },
            };
            glyphs.RegisterCallback<GeometryChangedEvent>(_ => glyphs.schedule.Execute(glyphs.RemoveFromHierarchy));
            _hudRoot.Add(glyphs);

            var boldGlyphs = new Label(text)
            {
                pickingMode = PickingMode.Ignore,
                style =
                {
                    position = Position.Absolute,
                    color = Color.clear,
                    unityFontStyleAndWeight = FontStyle.Bold,
                },
            };
            boldGlyphs.RegisterCallback<GeometryChangedEvent>(_ => boldGlyphs.schedule.Execute(boldGlyphs.RemoveFromHierarchy));
            _hudRoot.Add(boldGlyphs);

            // Prime _combatSkillPanel and all prewarmed combat child widgets for one layout/repaint pass
            // behind _loadingOverlay at opacity 0. Never touch focus or clobber live combat state.
            if (_combatSkillPanel != null && _combatSkillPanel.ClassListContains("hidden"))
            {
                bool hadQuestCompact = _questCard != null && _questCard.ClassListContains("hud-quest-compact");
                if (_questCard != null && !hadQuestCompact) _questCard.AddToClassList("hud-quest-compact");

                _combatSkillPanel.style.opacity = 0f;
                _combatSkillPanel.RemoveFromClassList("hidden");

                for (int i = 0; i < _moveSlotItems.Count; i++)
                {
                    var item = _moveSlotItems[i];
                    SetShown(item.card, true);
                    SetShown(item.curtain, true);
                    item.curtain.style.height = Length.Percent(50f);
                    SetText(item.key, "1");
                    SetText(item.cd, "1.0s");
                    SetText(item.name, "強化招");
                }
                SetShown(_frozenPartnerCard, true);
                SetText(_frozenSwitchKey, "Tab");
                SetText(_frozenNameLabel, "支援");
                SetShown(_frozenElemIcon, true);
                if (_frozenElemIcon != null) _frozenElemIcon.image = UiProceduralArt.ElementBadge(Element.Fire);
                for (int i = 0; i < _frozenPipItems.Count; i++) SetShown(_frozenPipItems[i], true);
                SetShown(_overloadGaugeRow, true);
                for (int i = 0; i < _overloadSegs.Length; i++) SetShown(_overloadSegs[i], true);
                SetShown(_plusMoveBadge, true);
                SetText(_plusMoveKey, "R");
                SetText(_plusMoveLabel, "Plus+");
                SetShown(_overloadBadge, true);
                SetText(_overloadKey, "V");
                SetText(_overloadLabel, "超載");
                for (int i = 0; i < _keyPromptItems.Count; i++)
                {
                    var p = _keyPromptItems[i];
                    SetShown(p.pill, true);
                    SetShown(p.key, true);
                    SetText(p.key, "Q");
                    SetText(p.label, "格擋");
                }

                EventCallback<GeometryChangedEvent> restore = null;
                restore = _ =>
                {
                    _combatSkillPanel.UnregisterCallback(restore);
                    _combatSkillPanel.schedule.Execute(() =>
                    {
                        _combatSkillPanel.style.opacity = StyleKeyword.Null;
                        if (_questCard != null && !_questCompact) _questCard.RemoveFromClassList("hud-quest-compact");
                        if (!_combatBarVisible)
                        {
                            _combatSkillPanel.AddToClassList("hidden");
                            for (int i = 0; i < _moveSlotItems.Count; i++)
                            {
                                var item = _moveSlotItems[i];
                                SetShown(item.card, false);
                                SetShown(item.curtain, false);
                                SetText(item.key, string.Empty);
                                SetText(item.cd, string.Empty);
                                SetText(item.name, string.Empty);
                                _moveSlotStates[i] = default;
                            }
                            SetShown(_frozenPartnerCard, false);
                            for (int i = 0; i < _frozenPipItems.Count; i++) SetShown(_frozenPipItems[i], false);
                            SetShown(_overloadGaugeRow, false);
                            SetShown(_overloadBadge, false);
                            _combatBarInitialized = false;
                            _gaugeInitialized = false;
                            _frozenPartnerState = default;
                            _combatSupportKey = null;
                            _combatSupportLabel = null;
                            _combatOverloadKey = null;
                        }
                        if (_keyPromptStates.Count == 0)
                        {
                            for (int i = 0; i < _keyPromptItems.Count; i++)
                            {
                                var p = _keyPromptItems[i];
                                SetShown(p.pill, false);
                                SetText(p.key, string.Empty);
                                SetText(p.label, string.Empty);
                            }
                        }
                    });
                };
                _combatSkillPanel.RegisterCallback(restore);
            }

            // Initialise focus styling after layout. Never take focus from an open menu.
            glyphs.schedule.Execute(() =>
            {
                if (_journalBtn == null || _hudRoot.panel?.focusController.focusedElement != null) return;
                _journalBtn.Focus();
                _journalBtn.schedule.Execute(_journalBtn.Blur);
            });
        }

        /// <summary>Updates the horizontal food-buff / ailment / terrain-hazard badge strip under the HP bar.</summary>
        internal void SetStatusBadges(IReadOnlyList<StatusBadgeDisplay> badges)
        {
            if (_statusBadgeRow == null) return;
            int count = badges != null ? badges.Count : 0;
            SetShown(_statusBadgeRow, count > 0);

            bool same = _statusBadgeStates.Count == count;
            if (same)
            {
                for (int i = 0; i < count; i++)
                {
                    if (_statusBadgeStates[i].Tone != badges[i].Tone ||
                        !string.Equals(_statusBadgeStates[i].Label, badges[i].Label, StringComparison.Ordinal))
                    {
                        same = false;
                        break;
                    }
                }
            }

            if (same) return;

            _statusBadgeStates.Clear();
            for (int i = 0; i < count; i++) _statusBadgeStates.Add(badges[i]);

            while (_statusBadgeLabels.Count < count)
            {
                var lbl = new Label { pickingMode = PickingMode.Ignore };
                lbl.AddToClassList("hud-status-pill");
                _statusBadgeRow.Add(lbl);
                _statusBadgeLabels.Add(lbl);
            }

            for (int i = 0; i < _statusBadgeLabels.Count; i++)
            {
                bool show = i < count;
                SetShown(_statusBadgeLabels[i], show);
                if (!show) continue;
                StatusBadgeDisplay entry = badges[i];
                Label lbl = _statusBadgeLabels[i];
                SetText(lbl, entry.Label);
                lbl.RemoveFromClassList("hud-status-buff");
                lbl.RemoveFromClassList("hud-status-ailment");
                lbl.RemoveFromClassList("hud-status-hazard");
                lbl.AddToClassList(entry.Tone == StatusBadgeTone.Buff ? "hud-status-buff"
                    : entry.Tone == StatusBadgeTone.Ailment ? "hud-status-ailment" : "hud-status-hazard");
            }
        }

        internal void SetBossBar(bool visible, string title = null, int hp = 0, int maxHp = 1)
        {
            if (!_bossInitialized || _bossVisible != visible)
            {
                SetShown(_bossCard, visible);
                _bossVisible = visible;
                _bossInitialized = true;
            }

            if (!visible) return;
            string safeTitle = title ?? string.Empty;
            if (!string.Equals(_bossTitle, safeTitle, StringComparison.Ordinal))
            {
                _bossTitle = safeTitle;
                SetText(_bossNameLabel, safeTitle);
            }

            if (_bossHp != hp || _bossMaxHp != maxHp)
            {
                _bossHp = hp;
                _bossMaxHp = maxHp;
                SetText(_bossHpLabel, $"{hp} / {maxHp}");
                float pct = maxHp > 0 ? Mathf.Clamp01((float)hp / maxHp) * 100f : 0f;
                _bossHpFill.style.width = Length.Percent(pct);
            }
        }

        internal void SetJournalButtonText(string text)
        {
            SetText(_journalBtnLabel, text);
        }

        internal void SetCreatureBoxStatus(bool visible, bool enabled, string text)
        {
            if (_boxBtn == null) return;
            SetShown(_boxBtn, visible);
            if (!visible) return;
            _boxBtn.SetEnabled(enabled);
            if (enabled) _boxBtn.RemoveFromClassList("hud-box-btn-disabled");
            else _boxBtn.AddToClassList("hud-box-btn-disabled");
            SetText(_boxBtnLabel, text);
        }

        internal void SetStarPortalStatus(bool visible, bool enabled, string text)
        {
            if (_portalBtn == null) return;
            SetShown(_portalBtn, visible);
            if (!visible) return;
            _portalBtn.SetEnabled(enabled);
            if (enabled) _portalBtn.RemoveFromClassList("hud-box-btn-disabled");
            else _portalBtn.AddToClassList("hud-box-btn-disabled");
            SetText(_portalBtnLabel, text);
        }

        internal void SetHomesteadBuildStatus(bool visible, bool active, string text)
        {
            if (_buildBtn == null) return;
            SetShown(_buildBtn, visible);
            if (!visible) return;
            if (active) _buildBtn.AddToClassList("hud-build-btn-active");
            else _buildBtn.RemoveFromClassList("hud-build-btn-active");
            SetText(_buildBtnLabel, text);
        }

        internal void SetTeam(IReadOnlyList<TeamMemberDisplay> members)
        {
            int count = members != null ? members.Count : 0;
            while (_teamCards.Count < count)
            {
                var card = new VisualElement { pickingMode = PickingMode.Ignore };
                card.AddToClassList("hud-party-badge");

                var topRow = new VisualElement { pickingMode = PickingMode.Ignore };
                topRow.AddToClassList("hud-party-badge-top");
                var elemIcon = new Image { scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
                elemIcon.AddToClassList("ui-icon");
                elemIcon.style.width = 16f;
                elemIcon.style.height = 16f;
                elemIcon.AddToClassList("hidden");
                var pipLbl = new Label { pickingMode = PickingMode.Ignore };
                pipLbl.AddToClassList("hud-party-pip");
                topRow.Add(elemIcon);
                topRow.Add(pipLbl);

                var nameLbl = new Label { pickingMode = PickingMode.Ignore };
                nameLbl.AddToClassList("hud-party-name");

                var track = new VisualElement { pickingMode = PickingMode.Ignore };
                track.AddToClassList("hud-party-track");
                var fill = new VisualElement { pickingMode = PickingMode.Ignore };
                fill.AddToClassList("bar-fill-hp");
                UiProceduralArt.ApplyBarSheen(fill);
                track.Add(fill);

                card.Add(topRow);
                card.Add(nameLbl);
                card.Add(track);

                var benchDot = new VisualElement { pickingMode = PickingMode.Ignore };
                benchDot.AddToClassList("hud-bench-dot");
                benchDot.AddToClassList("hidden");

                _teamList.Add(card);
                _teamList.Add(benchDot);
                _teamCards.Add((card, elemIcon, pipLbl, nameLbl, fill, benchDot));
                _teamStates.Add(default);
            }

            for (int i = 0; i < _teamCards.Count; i++)
            {
                bool show = i < count;
                bool isBench = i >= 4;
                SetShown(_teamCards[i].card, show && !isBench);
                SetShown(_teamCards[i].benchDot, show && isBench);
                if (!show) continue;

                TeamMemberDisplay m = members[i];
                TeamCardState prev = _teamStates[i];
                string rawName = m.Name ?? string.Empty;
                bool isMain = rawName.StartsWith("★", StringComparison.Ordinal);
                bool fainted = m.Hp <= 0;

                if (isBench)
                {
                    if (!prev.Initialized || (prev.Hp <= 0) != fainted)
                    {
                        if (fainted) _teamCards[i].benchDot.AddToClassList("hud-bench-dot-fainted");
                        else _teamCards[i].benchDot.RemoveFromClassList("hud-bench-dot-fainted");
                    }
                    prev.Hp = m.Hp;
                    prev.MaxHp = m.MaxHp;
                    prev.Initialized = true;
                    _teamStates[i] = prev;
                    continue;
                }

                if (!prev.Initialized || prev.HasElement != m.HasElement || prev.PrimaryElement != m.PrimaryElement)
                {
                    SetShown(_teamCards[i].elemIcon, m.HasElement);
                    if (m.HasElement)
                    {
                        _teamCards[i].elemIcon.image = UiProceduralArt.ElementBadge(m.PrimaryElement);
                    }
                    prev.HasElement = m.HasElement;
                    prev.PrimaryElement = m.PrimaryElement;
                }

                if (!prev.Initialized || !string.Equals(prev.Name, rawName, StringComparison.Ordinal))
                {
                    string pip = fainted ? "✕" : isMain ? "★" : m.Active ? "●" : "○";
                    SetText(_teamCards[i].pip, pip);
                    string shortName = StripLeadingSymbol(rawName);
                    int lvIdx = shortName.IndexOf(" LV", StringComparison.Ordinal);
                    if (lvIdx > 0) shortName = shortName.Substring(0, lvIdx);
                    SetText(_teamCards[i].name, shortName);
                    prev.Name = rawName;
                }

                if (!prev.Initialized || prev.Hp != m.Hp || prev.MaxHp != m.MaxHp)
                {
                    float pct = m.MaxHp > 0 ? Mathf.Clamp01((float)m.Hp / m.MaxHp) * 100f : 0f;
                    _teamCards[i].hpFill.style.width = Length.Percent(pct);
                    ApplyHpColorClass(_teamCards[i].hpFill, m.Hp, m.MaxHp);
                    prev.Hp = m.Hp;
                    prev.MaxHp = m.MaxHp;
                }

                if (!prev.Initialized || prev.Active != m.Active || prev.Hp <= 0 != fainted || !string.Equals(prev.Detail, m.Detail, StringComparison.Ordinal))
                {
                    _teamCards[i].card.RemoveFromClassList("hud-party-badge-main");
                    _teamCards[i].card.RemoveFromClassList("hud-party-badge-active");
                    _teamCards[i].card.RemoveFromClassList("hud-party-badge-fainted");
                    if (fainted) _teamCards[i].card.AddToClassList("hud-party-badge-fainted");
                    else if (isMain) _teamCards[i].card.AddToClassList("hud-party-badge-main");
                    else if (m.Active) _teamCards[i].card.AddToClassList("hud-party-badge-active");
                    prev.Active = m.Active;
                    prev.Detail = m.Detail;
                }

                prev.Initialized = true;
                _teamStates[i] = prev;
            }
        }

        /// <summary>Updates the bottom-left combat 5-move skill bar and second-active frozen cooldown preview.</summary>
        internal void SetCombatSkillBar(
            bool visible,
            bool gamepadLayout,
            string supportKey,
            string supportLabel,
            bool overloadVisible,
            bool overloadReady,
            bool overloadActive,
            string overloadKey,
            IReadOnlyList<MoveSlotDisplay> moves,
            in FrozenPartnerDisplay frozenPartner)
        {
            if (!_combatBarInitialized || _combatBarVisible != visible)
            {
                _combatBarInitialized = true;
                _combatBarVisible = visible;
                SetShown(_combatSkillPanel, visible);
                SetShown(_partyCompactRow, !visible);
            }

            if (!visible) return;

            if (_combatGamepadLayout != gamepadLayout)
            {
                _combatGamepadLayout = gamepadLayout;
                for (int i = 0; i < _moveSlotItems.Count; i++)
                {
                    if (gamepadLayout) _moveSlotItems[i].card.AddToClassList("hud-move-slot-pad");
                    else _moveSlotItems[i].card.RemoveFromClassList("hud-move-slot-pad");
                }
            }

            string sKey = supportKey ?? string.Empty;
            string sLbl = supportLabel ?? string.Empty;
            if (!string.Equals(_combatSupportKey, sKey, StringComparison.Ordinal) ||
                !string.Equals(_combatSupportLabel, sLbl, StringComparison.Ordinal))
            {
                _combatSupportKey = sKey;
                _combatSupportLabel = sLbl;
                SetText(_supportModeKey, sKey);
                SetShown(_supportModeKey, sKey.Length > 0);
                SetText(_supportModeLabel, sLbl);
            }

            string oKey = overloadKey ?? string.Empty;
            if (_combatOverloadVisible != overloadVisible ||
                _combatOverloadReady != overloadReady ||
                _combatOverloadActive != overloadActive ||
                !string.Equals(_combatOverloadKey, oKey, StringComparison.Ordinal))
            {
                _combatOverloadVisible = overloadVisible;
                _combatOverloadReady = overloadReady;
                _combatOverloadActive = overloadActive;
                _combatOverloadKey = oKey;
                SetShown(_overloadBadge, overloadVisible);
                if (overloadVisible && _overloadBadge != null)
                {
                    SetText(_overloadKey, oKey);
                    SetShown(_overloadKey, oKey.Length > 0);
                    _overloadBadge.RemoveFromClassList("hud-overload-ready");
                    _overloadBadge.RemoveFromClassList("hud-overload-active");
                    if (overloadActive) _overloadBadge.AddToClassList("hud-overload-active");
                    else if (overloadReady) _overloadBadge.AddToClassList("hud-overload-ready");
                    SetText(_overloadLabel, overloadActive ? "超載中" : "超載");
                }
            }

            SyncCombatMoves(moves, gamepadLayout);
            SyncFrozenPartner(frozenPartner);
        }

        /// <summary>Updates the Z-A segmented overload gauge and Plus Move modifier indicator inside the combat bar.</summary>
        internal void SetOverloadGauge(int value, int segmentCost, int maxSegments, bool plusArmed, bool overloaded, string plusKey)
        {
            string safeKey = plusKey ?? string.Empty;
            if (_gaugeInitialized &&
                _gaugeValue == value &&
                _gaugeSegCost == segmentCost &&
                _gaugeMaxSegs == maxSegments &&
                _gaugePlusArmed == plusArmed &&
                _gaugeOverloaded == overloaded &&
                string.Equals(_gaugePlusKey, safeKey, StringComparison.Ordinal))
            {
                return;
            }

            _gaugeInitialized = true;
            _gaugeValue = value;
            _gaugeSegCost = segmentCost;
            _gaugeMaxSegs = maxSegments;
            _gaugePlusArmed = plusArmed;
            _gaugeOverloaded = overloaded;
            _gaugePlusKey = safeKey;

            bool showSegs = segmentCost > 0 && maxSegments > 0;
            SetShown(_overloadGaugeRow, showSegs);
            if (showSegs)
            {
                for (int i = 0; i < _overloadSegs.Length; i++)
                {
                    bool vis = i < maxSegments;
                    SetShown(_overloadSegs[i], vis);
                    if (!vis || _overloadSegFills[i] == null) continue;
                    int segFill = Math.Clamp(value - i * segmentCost, 0, segmentCost);
                    float pct = (segFill / (float)segmentCost) * 100f;
                    _overloadSegFills[i].style.width = Length.Percent(pct);
                    bool full = segFill >= segmentCost;
                    if (_overloadSegs[i] != null)
                    {
                        if (full) _overloadSegs[i].AddToClassList("hud-overload-seg-full");
                        else _overloadSegs[i].RemoveFromClassList("hud-overload-seg-full");
                    }
                }
            }

            if (_plusMoveBadge != null)
            {
                SetText(_plusMoveKey, safeKey);
                SetShown(_plusMoveKey, safeKey.Length > 0);
                if (plusArmed || overloaded) _plusMoveBadge.AddToClassList("hud-plus-armed");
                else _plusMoveBadge.RemoveFromClassList("hud-plus-armed");
                SetText(_plusMoveLabel, overloaded ? "Plus+ ∞" : (plusArmed ? "Plus+ 就緒" : "Plus+"));
            }
        }

        private void SyncCombatMoves(IReadOnlyList<MoveSlotDisplay> moves, bool gamepadLayout)
        {
            if (_activeMovesGroup == null) return;
            int count = moves != null ? Math.Min(5, moves.Count) : 0;
            while (_moveSlotItems.Count < count)
            {
                var item = CreateMoveSlotItem(gamepadLayout);
                _activeMovesGroup.Add(item.card);
                _moveSlotItems.Add(item);
                _moveSlotStates.Add(default);
            }

            for (int i = 0; i < _moveSlotItems.Count; i++)
            {
                bool show = i < count;
                SetShown(_moveSlotItems[i].card, show);
                if (!show) continue;

                MoveSlotDisplay next = moves[i];
                MoveSlotDisplay prev = _moveSlotStates[i];
                int nextTenths = next.Ready ? 0 : Math.Max(1, Mathf.CeilToInt(next.CooldownRemainingSec * 10f));
                int prevTenths = prev.Ready ? 0 : Math.Max(1, Mathf.CeilToInt(prev.CooldownRemainingSec * 10f));

                if (string.Equals(prev.Key, next.Key, StringComparison.Ordinal) &&
                    string.Equals(prev.Name, next.Name, StringComparison.Ordinal) &&
                    prev.Element == next.Element &&
                    prev.Ready == next.Ready &&
                    prev.PlusArmed == next.PlusArmed &&
                    prevTenths == nextTenths &&
                    Mathf.Approximately(prev.CooldownTotalSec, next.CooldownTotalSec) &&
                    _moveSlotItems[i].name.text.Length > 0)
                {
                    continue;
                }

                _moveSlotStates[i] = next;
                _moveSlotItems[i].card.style.borderTopColor = UiProceduralArt.ElementAccentColor(next.Element);
                SetText(_moveSlotItems[i].key, next.Key);
                SetText(_moveSlotItems[i].name, next.Name);
                if (next.Ready)
                {
                    _moveSlotItems[i].card.RemoveFromClassList("hud-move-slot-cooling");
                    if (next.PlusArmed) _moveSlotItems[i].card.AddToClassList("hud-move-slot-plus");
                    else _moveSlotItems[i].card.RemoveFromClassList("hud-move-slot-plus");
                    SetShown(_moveSlotItems[i].curtain, false);
                    SetText(_moveSlotItems[i].cd, string.Empty);
                }
                else
                {
                    _moveSlotItems[i].card.RemoveFromClassList("hud-move-slot-plus");
                    _moveSlotItems[i].card.AddToClassList("hud-move-slot-cooling");
                    float frac = next.CooldownTotalSec > 0.01f
                        ? Mathf.Clamp01(next.CooldownRemainingSec / next.CooldownTotalSec)
                        : 1f;
                    _moveSlotItems[i].curtain.style.height = Length.Percent(frac * 100f);
                    SetShown(_moveSlotItems[i].curtain, true);
                    SetText(_moveSlotItems[i].cd, $"{nextTenths / 10f:0.0}s");
                }
            }
        }

        private void SyncFrozenPartner(in FrozenPartnerDisplay next)
        {
            if (_frozenPartnerCard == null) return;
            int nextLockTenths = next.LockoutSec > 0.01f ? Mathf.CeilToInt(next.LockoutSec * 10f) : 0;
            int prevLockTenths = _frozenPartnerState.LockoutSec > 0.01f ? Mathf.CeilToInt(_frozenPartnerState.LockoutSec * 10f) : 0;
            bool lockChanged = nextLockTenths != prevLockTenths;

            if (lockChanged)
            {
                SetShown(_switchLockLabel, nextLockTenths > 0);
                if (nextLockTenths > 0) SetText(_switchLockLabel, $"切組 {nextLockTenths / 10f:0.0}s");
            }

            if (_frozenPartnerState.Visible == next.Visible &&
                string.Equals(_frozenPartnerState.Name, next.Name, StringComparison.Ordinal) &&
                string.Equals(_frozenPartnerState.SwitchKey, next.SwitchKey, StringComparison.Ordinal) &&
                _frozenPartnerState.HasElement == next.HasElement &&
                _frozenPartnerState.Element == next.Element &&
                _frozenPartnerState.CoolingMask == next.CoolingMask &&
                _frozenPartnerState.SlotCount == next.SlotCount &&
                !lockChanged)
            {
                return;
            }

            _frozenPartnerState = next;
            SetShown(_frozenPartnerCard, next.Visible);
            if (!next.Visible) return;

            SetText(_frozenSwitchKey, next.SwitchKey);
            SetShown(_frozenSwitchKey, next.SwitchKey.Length > 0);
            SetText(_frozenNameLabel, next.Name);
            SetShown(_frozenElemIcon, next.HasElement);
            if (next.HasElement && _frozenElemIcon != null)
            {
                _frozenElemIcon.image = UiProceduralArt.ElementBadge(next.Element);
            }

            if (_frozenPipsRow == null) return;
            int slots = Math.Clamp(next.SlotCount, 0, 5);
            while (_frozenPipItems.Count < slots)
            {
                var pip = new VisualElement { pickingMode = PickingMode.Ignore };
                pip.AddToClassList("hud-frozen-pip");
                _frozenPipsRow.Add(pip);
                _frozenPipItems.Add(pip);
            }

            for (int i = 0; i < _frozenPipItems.Count; i++)
            {
                bool show = i < slots;
                SetShown(_frozenPipItems[i], show);
                if (!show) continue;
                bool cooling = (next.CoolingMask & (1 << i)) != 0;
                if (cooling) _frozenPipItems[i].AddToClassList("hud-frozen-pip-cooling");
                else _frozenPipItems[i].RemoveFromClassList("hud-frozen-pip-cooling");
            }
        }

        /// <summary>Updates the non-pausing combat reserve switch wheel above the skill bar.</summary>
        internal void SetQuickWheel(bool visible, string hint, IReadOnlyList<QuickWheelEntryDisplay> entries)
        {
            if (_quickWheelPanel == null) return;
            string safeHint = hint ?? string.Empty;
            if (!_quickWheelInitialized || _quickWheelVisible != visible)
            {
                _quickWheelInitialized = true;
                _quickWheelVisible = visible;
                SetShown(_quickWheelPanel, visible);
            }

            if (!visible) return;

            if (!string.Equals(_quickWheelHintText, safeHint, StringComparison.Ordinal))
            {
                _quickWheelHintText = safeHint;
                SetText(_quickWheelHint, safeHint);
                SetShown(_quickWheelHint, safeHint.Length > 0);
            }

            int count = entries != null ? entries.Count : 0;
            bool same = _quickWheelStates.Count == count;
            if (same)
            {
                for (int i = 0; i < count; i++)
                {
                    QuickWheelEntryDisplay a = _quickWheelStates[i];
                    QuickWheelEntryDisplay b = entries[i];
                    if (a.Selected != b.Selected || a.Hp != b.Hp || a.MaxHp != b.MaxHp ||
                        a.HasElement != b.HasElement || a.Element != b.Element ||
                        !string.Equals(a.Name, b.Name, StringComparison.Ordinal))
                    {
                        same = false;
                        break;
                    }
                }
            }

            if (same) return;
            _quickWheelStates.Clear();
            for (int i = 0; i < count; i++) _quickWheelStates.Add(entries[i]);

            while (_quickWheelItems.Count < count)
            {
                var row = new VisualElement { pickingMode = PickingMode.Ignore };
                row.AddToClassList("hud-quick-wheel-item");
                var left = new VisualElement { pickingMode = PickingMode.Ignore };
                left.style.flexDirection = FlexDirection.Row;
                left.style.alignItems = Align.Center;
                var elem = new Image { scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
                elem.style.width = 14f;
                elem.style.height = 14f;
                elem.style.marginRight = 5f;
                var name = new Label { pickingMode = PickingMode.Ignore };
                name.AddToClassList("hud-quick-wheel-name");
                left.Add(elem);
                left.Add(name);
                var hp = new Label { pickingMode = PickingMode.Ignore };
                hp.AddToClassList("hud-quick-wheel-hp");
                row.Add(left);
                row.Add(hp);
                _quickWheelList.Add(row);
                _quickWheelItems.Add((row, elem, name, hp));
            }

            for (int i = 0; i < _quickWheelItems.Count; i++)
            {
                bool show = i < count;
                SetShown(_quickWheelItems[i].row, show);
                if (!show) continue;
                QuickWheelEntryDisplay entry = entries[i];
                if (entry.Selected) _quickWheelItems[i].row.AddToClassList("hud-quick-wheel-item-selected");
                else _quickWheelItems[i].row.RemoveFromClassList("hud-quick-wheel-item-selected");
                SetShown(_quickWheelItems[i].elem, entry.HasElement);
                if (entry.HasElement) _quickWheelItems[i].elem.image = UiProceduralArt.ElementBadge(entry.Element);
                SetText(_quickWheelItems[i].name, entry.Selected ? "▶ " + entry.Name : entry.Name);
                SetText(_quickWheelItems[i].hp, $"{entry.Hp}/{entry.MaxHp}");
            }
        }

        private static string StripLeadingSymbol(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length < 2) return s;
            char c = s[0];
            if ((c == '★' || c == '●' || c == '○') && s[1] == ' ') return s.Substring(2);
            return s;
        }

        /// <summary>Updates the bottom BotW-style contextual key prompt bar using pooled elements.</summary>
        internal void SetKeyPrompts(IReadOnlyList<KeyPromptDisplay> prompts)
        {
            SyncKeyPillList(_keyPromptsRow, _keyPromptItems, _keyPromptStates, prompts);
        }

        /// <summary>Updates the non-blocking top-center BotW tutorial banner.</summary>
        internal void SetTutorial(bool visible, string badge, string title, IReadOnlyList<KeyPromptDisplay> keys)
        {
            string safeBadge = badge ?? string.Empty;
            string safeTitle = title ?? string.Empty;

            if (!_tutorialInitialized || _tutorialVisible != visible)
            {
                SetShown(_tutorialBanner, visible);
                _tutorialVisible = visible;
                _tutorialInitialized = true;
            }

            if (!visible) return;

            if (!string.Equals(_tutorialBadgeText, safeBadge, StringComparison.Ordinal))
            {
                _tutorialBadgeText = safeBadge;
                SetText(_tutorialStepBadge, safeBadge);
                SetShown(_tutorialStepBadge, safeBadge.Length > 0);
            }

            if (!string.Equals(_tutorialTitleText, safeTitle, StringComparison.Ordinal))
            {
                _tutorialTitleText = safeTitle;
                SetText(_tutorialTitle, safeTitle);
            }

            SyncKeyPillList(_tutorialKeys, _tutorialKeyItems, _tutorialKeyStates, keys);
        }

        /// <summary>Updates the bottom-center PLA-style character dialogue box.</summary>
        internal void SetDialogue(bool visible, string speaker, string body)
        {
            string safeSpeaker = speaker ?? string.Empty;
            string safeBody = body ?? string.Empty;

            if (_dialogueInitialized &&
                _dialogueVisible == visible &&
                string.Equals(_dialogueSpeakerText, safeSpeaker, StringComparison.Ordinal) &&
                string.Equals(_dialogueBodyText, safeBody, StringComparison.Ordinal))
            {
                return;
            }

            _dialogueInitialized = true;
            _dialogueVisible = visible;
            _dialogueSpeakerText = safeSpeaker;
            _dialogueBodyText = safeBody;

            SetShown(_dialogueBox, visible);
            if (!visible) return;

            SetText(_dialogueSpeaker, safeSpeaker);
            SetShown(_dialogueSpeaker, safeSpeaker.Length > 0);
            SetText(_dialogueBody, safeBody);
        }

        internal void SetControlsHint(string text)
        {
            SetText(_controlsText, text ?? string.Empty);
        }

        internal void SetToast(string text)
        {
            bool show = !string.IsNullOrEmpty(text);
            SetShown(_toastLabel, show);
            if (show) SetText(_toastLabel, text);
        }

        internal void SetProHud(bool enabled)
        {
            if (_proHudMode == enabled) return;
            _proHudMode = enabled;
            SetShown(_minimapEnvRow, !enabled && !_hudInCombat);
            SetShown(_keyPromptsRow, !enabled);
        }

        internal void SetHudContextState(
            bool inCombat,
            bool inSafeZone,
            bool playerNeedsAttention,
            bool partyNeedsAttention,
            bool promptsPulsing)
        {
            if (_hudContextInitialized &&
                _hudInCombat == inCombat &&
                _hudInSafeZone == inSafeZone &&
                _hudPlayerAttention == playerNeedsAttention &&
                _hudPartyAttention == partyNeedsAttention &&
                _hudPromptsPulsing == promptsPulsing)
            {
                return;
            }

            _hudContextInitialized = true;
            _hudInCombat = inCombat;
            _hudInSafeZone = inSafeZone;
            _hudPlayerAttention = playerNeedsAttention;
            _hudPartyAttention = partyNeedsAttention;
            _hudPromptsPulsing = promptsPulsing;

            if (_rightCol != null)
            {
                SetClass(_rightCol, "hud-fade-combat-dim", inCombat);
                SetClass(_rightCol, "hud-fade-quiet", !inCombat && !inSafeZone);
            }

            SetClass(_playerCombatCard, "hud-fade-quiet", !inCombat && !playerNeedsAttention);
            SetClass(_partyCompactRow, "hud-fade-quiet", !inCombat && !partyNeedsAttention);
            SetShown(_minimapEnvRow, !_proHudMode && !inCombat);
            SetClass(_minimapFrame, "hud-minimap-combat-dim", inCombat);
            SetClass(_keyPromptsRow, "hud-keybar-idle", !promptsPulsing);
        }

        internal void SetWorldBars(IReadOnlyList<WorldBarDisplay> bars)
        {
            if (_worldBarsLayer == null) return;
            int count = bars != null ? bars.Count : 0;
            _worldBarActiveCount = count;

            while (_worldBarPool.Count < count)
            {
                WorldBarItem created = CreateWorldBarItem();
                _worldBarsLayer.Add(created.Root);
                _worldBarPool.Add(created);
            }

            for (int i = 0; i < _worldBarPool.Count; i++)
            {
                WorldBarItem item = _worldBarPool[i];
                bool show = i < count;
                SetShown(item.Root, show);
                if (!show) continue;

                WorldBarDisplay d = bars[i];
                item.Root.style.left = d.PanelLeft - 110f;
                item.Root.style.top = d.PanelTop;

                bool showAlert = d.AlertGlyph.Length > 0;
                SetShown(item.AlertLabel, showAlert);
                if (showAlert)
                {
                    SetText(item.AlertLabel, d.AlertGlyph);
                    SetClass(item.AlertLabel, "hud-world-alert-engaged", d.AlertEngaged);
                }

                bool showAlertBar = showAlert && d.AlertFrac >= 0f;
                SetShown(item.AlertTrack, showAlertBar);
                if (showAlertBar)
                {
                    item.AlertFill.style.width = Length.Percent(Mathf.Clamp01(d.AlertFrac) * 100f);
                    item.AlertFill.style.backgroundColor = d.AlertEngaged
                        ? new Color(1f, 0.32f, 0.28f)
                        : new Color(1f, 0.84f, 0.24f);
                }

                bool showAffix = d.AffixPlate.Length > 0;
                SetShown(item.AffixLabel, showAffix);
                if (showAffix) SetText(item.AffixLabel, d.AffixPlate);

                bool showName = d.Name.Length > 0;
                SetShown(item.NameLabel, showName);
                if (showName) SetText(item.NameLabel, d.Name);

                SetShown(item.HpTrack, d.ShowHpBar);
                if (d.ShowHpBar)
                {
                    float frac = Mathf.Clamp01(d.HpFrac);
                    item.HpFill.style.width = Length.Percent(frac * 100f);
                    SetClass(item.HpFill, "hud-world-hp-wild", d.IsWild);
                    if (!d.IsWild)
                    {
                        ApplyHpColorClass(item.HpFill, Mathf.RoundToInt(frac * 100f), 100);
                    }
                    else
                    {
                        SetClass(item.HpFill, "bar-fill-hp-mid", false);
                        SetClass(item.HpFill, "bar-fill-hp-low", false);
                    }
                }

                bool showIntel = d.IntelText.Length > 0;
                SetShown(item.IntelLabel, showIntel);
                if (showIntel) SetText(item.IntelLabel, d.IntelText);

                SetShown(item.StaggerTrack, d.ShowStagger);
                if (d.ShowStagger)
                {
                    item.StaggerFill.style.width = Length.Percent(Mathf.Clamp01(d.IsStaggered ? 1f : d.StaggerFrac) * 100f);
                    SetClass(item.StaggerFill, "hud-world-stagger-full", d.IsStaggered);
                }
                SetShown(item.StaggerLabel, d.ShowStagger && d.IsStaggered);

                bool showCapture = d.CaptureText.Length > 0;
                SetShown(item.CaptureLabel, showCapture);
                if (showCapture)
                {
                    SetText(item.CaptureLabel, d.CaptureText);
                    item.CaptureLabel.style.color = d.CaptureColor;
                }
            }
        }

        internal void SetLockMarker(bool visible, float panelLeft, float panelTop, string scoutLine)
        {
            if (_lockMarkerAnchor == null) return;
            _lockMarkerVisible = visible;
            SetShown(_lockMarkerAnchor, visible);
            if (!visible) return;

            _lockMarkerAnchor.style.left = panelLeft - 110f;
            _lockMarkerAnchor.style.top = panelTop;
            string safeScout = scoutLine ?? string.Empty;
            SetShown(_lockScoutLabel, safeScout.Length > 0);
            if (safeScout.Length > 0) SetText(_lockScoutLabel, safeScout);
        }

        internal void SetOxygenHud(
            bool visible,
            float panelLeft,
            float panelTop,
            float ratio01,
            int percent,
            bool lowWarning,
            bool flashPhase)
        {
            if (_oxygenHudAnchor == null) return;
            _oxygenVisible = visible;
            SetShown(_oxygenHudAnchor, visible);
            if (!visible) return;

            _oxygenHudAnchor.style.left = panelLeft;
            _oxygenHudAnchor.style.top = panelTop;
            if (_oxygenPct != percent)
            {
                _oxygenPct = percent;
                SetText(_oxygenLabel, "O2 " + percent + "%");
            }
            if (_oxygenFill != null)
            {
                _oxygenFill.style.width = Length.Percent(Mathf.Clamp01(ratio01) * 100f);
                if (_oxygenLow != lowWarning || _oxygenFlash != flashPhase)
                {
                    _oxygenLow = lowWarning;
                    _oxygenFlash = flashPhase;
                    SetClass(_oxygenFill, "hud-oxygen-fill-low", lowWarning && !flashPhase);
                    SetClass(_oxygenFill, "hud-oxygen-fill-flash", lowWarning && flashPhase);
                }
            }
        }

        internal void SetFloatingTexts(IReadOnlyList<FloatingTextDisplay> texts)
        {
            if (_floatingTextLayer == null) return;
            int count = texts != null ? texts.Count : 0;
            _floatingTextActiveCount = count;

            while (_floatingTextPool.Count < count)
            {
                var created = new Label { pickingMode = PickingMode.Ignore };
                created.AddToClassList("hud-floating-text");
                _floatingTextLayer.Add(created);
                _floatingTextPool.Add(created);
            }

            for (int i = 0; i < _floatingTextPool.Count; i++)
            {
                Label lbl = _floatingTextPool[i];
                bool show = i < count;
                SetShown(lbl, show);
                if (!show) continue;

                FloatingTextDisplay d = texts[i];
                SetClass(lbl, "hud-floating-text-large", d.Large);
                float halfW = d.Large ? 110f : 80f;
                float halfH = d.Large ? 15f : 12f;
                lbl.style.left = d.PanelLeft - halfW;
                lbl.style.top = d.PanelTop - halfH;
                SetText(lbl, d.Text);
                lbl.style.color = new Color(d.Color.r, d.Color.g, d.Color.b, d.Color.a * d.Alpha);
            }
        }

        internal void SetScreenOverlays(float hitVignetteAlpha, Texture2D hitVignetteTex, float solarFlareAlpha)
        {
            if (_hitVignetteOverlay != null)
            {
                bool showVignette = hitVignetteAlpha > 0.005f && hitVignetteTex != null;
                SetShown(_hitVignetteOverlay, showVignette);
                if (showVignette)
                {
                    if (!ReferenceEquals(_lastHitVignetteTex, hitVignetteTex))
                    {
                        _lastHitVignetteTex = hitVignetteTex;
                        _hitVignetteOverlay.style.backgroundImage = new StyleBackground(hitVignetteTex);
                    }
                    if (!Mathf.Approximately(_lastHitVignetteAlpha, hitVignetteAlpha))
                    {
                        _lastHitVignetteAlpha = hitVignetteAlpha;
                        _hitVignetteOverlay.style.unityBackgroundImageTintColor = new Color(0.9f, 0.08f, 0.05f, hitVignetteAlpha);
                    }
                }
            }

            if (_solarFlareOverlay != null)
            {
                bool showFlare = solarFlareAlpha > 0.01f;
                SetShown(_solarFlareOverlay, showFlare);
                if (showFlare && !Mathf.Approximately(_lastSolarFlareAlpha, solarFlareAlpha))
                {
                    _lastSolarFlareAlpha = solarFlareAlpha;
                    _solarFlareOverlay.style.opacity = solarFlareAlpha;
                }
            }
        }

        private static void SetClass(VisualElement el, string className, bool enabled)
        {
            if (el == null) return;
            if (enabled) el.AddToClassList(className);
            else el.RemoveFromClassList(className);
        }

        internal void SetKeyPromptPulse(bool pulse)
        {
            if (_keyPromptsRow == null || _keyPulseActive == pulse) return;
            _keyPulseActive = pulse;
            if (pulse) _keyPromptsRow.AddToClassList("hud-keybar-pulse");
            else _keyPromptsRow.RemoveFromClassList("hud-keybar-pulse");
        }

        internal void SetMinimap(
            Texture2D discTexture,
            float northNx,
            float northNy,
            bool hasNorth,
            bool hasQuestArrow,
            float questNx,
            float questNy,
            bool questIsMain,
            IReadOnlyList<MinimapMarkerDisplay> markers)
        {
            if (_minimapDiscImage != null && !ReferenceEquals(_minimapDiscImage.image, discTexture))
            {
                _minimapDiscImage.image = discTexture;
            }

            const float centerPx = 62f;
            const float rimRadius = 53f;
            const float plotRadius = 56f;

            if (_minimapNorth != null)
            {
                SetShown(_minimapNorth, hasNorth);
                if (hasNorth)
                {
                    float len = Mathf.Max(0.001f, Mathf.Sqrt(northNx * northNx + northNy * northNy));
                    _minimapNorth.style.left = centerPx + (northNx / len) * rimRadius - 8f;
                    _minimapNorth.style.top = centerPx - (northNy / len) * rimRadius - 8f;
                }
            }

            if (_minimapQuestArrow != null)
            {
                SetShown(_minimapQuestArrow, hasQuestArrow);
                if (hasQuestArrow)
                {
                    if (questIsMain) _minimapQuestArrow.RemoveFromClassList("hud-minimap-quest-side");
                    else _minimapQuestArrow.AddToClassList("hud-minimap-quest-side");
                    float len = Mathf.Max(0.001f, Mathf.Sqrt(questNx * questNx + questNy * questNy));
                    float scale = Mathf.Min(1f, len) * rimRadius;
                    _minimapQuestArrow.style.left = centerPx + (questNx / len) * scale - 7f;
                    _minimapQuestArrow.style.top = centerPx - (questNy / len) * scale - 7f;
                }
            }

            if (_minimapMarkersLayer == null) return;
            int count = markers != null ? markers.Count : 0;
            while (_minimapMarkerDots.Count < count)
            {
                var dot = new VisualElement { pickingMode = PickingMode.Ignore };
                dot.AddToClassList("hud-minimap-dot");
                _minimapMarkersLayer.Insert(0, dot);
                _minimapMarkerDots.Add(dot);
            }

            for (int i = 0; i < _minimapMarkerDots.Count; i++)
            {
                bool show = i < count;
                VisualElement dot = _minimapMarkerDots[i];
                SetShown(dot, show);
                if (!show) continue;
                MinimapMarkerDisplay m = markers[i];
                dot.RemoveFromClassList("hud-minimap-dot-wild");
                dot.RemoveFromClassList("hud-minimap-dot-alert");
                dot.RemoveFromClassList("hud-minimap-dot-boss");
                dot.RemoveFromClassList("hud-minimap-dot-ko");
                dot.RemoveFromClassList("hud-minimap-dot-rift");
                dot.RemoveFromClassList("hud-minimap-dot-settlement");
                dot.RemoveFromClassList("hud-minimap-dot-treasure");
                dot.RemoveFromClassList("hud-minimap-dot-landmark");
                dot.RemoveFromClassList("hud-minimap-dot-dungeon");
                string cls = m.Kind switch
                {
                    MinimapMarkerKind.WildAlert => "hud-minimap-dot-alert",
                    MinimapMarkerKind.Boss => "hud-minimap-dot-boss",
                    MinimapMarkerKind.KnockedOut => "hud-minimap-dot-ko",
                    MinimapMarkerKind.StarRift => "hud-minimap-dot-rift",
                    MinimapMarkerKind.Settlement => "hud-minimap-dot-settlement",
                    MinimapMarkerKind.Treasure => "hud-minimap-dot-treasure",
                    MinimapMarkerKind.Landmark => "hud-minimap-dot-landmark",
                    MinimapMarkerKind.DungeonEntrance => "hud-minimap-dot-dungeon",
                    _ => "hud-minimap-dot-wild",
                };
                dot.AddToClassList(cls);
                float half = m.Kind == MinimapMarkerKind.Boss ? 4.5f
                    : (m.Kind == MinimapMarkerKind.KnockedOut || m.Kind == MinimapMarkerKind.DungeonEntrance || m.Kind == MinimapMarkerKind.Landmark ? 4f : 3f);
                dot.style.left = centerPx + Mathf.Clamp(m.Nx, -1f, 1f) * plotRadius - half;
                dot.style.top = centerPx - Mathf.Clamp(m.Ny, -1f, 1f) * plotRadius - half;
            }
        }

        internal void SetEnvironmentGauges(
            string phaseText,
            string weatherText,
            bool weatherControlled,
            int stealthLevel0To5,
            bool isConcealed,
            string stealthLabel)
        {
            if (_minimapEnvRow == null) return;
            SetShown(_minimapEnvRow, !_proHudMode && !_hudInCombat);

            string safePhase = phaseText ?? string.Empty;
            if (!string.Equals(_envPhaseText, safePhase, StringComparison.Ordinal))
            {
                _envPhaseText = safePhase;
                SetText(_phaseGauge, safePhase);
                SetShown(_phaseGauge, safePhase.Length > 0);
            }

            string safeWeather = weatherText ?? string.Empty;
            if (!string.Equals(_envWeatherText, safeWeather, StringComparison.Ordinal) || _envWeatherControlled != weatherControlled)
            {
                _envWeatherText = safeWeather;
                _envWeatherControlled = weatherControlled;
                SetText(_weatherGauge, safeWeather);
                SetShown(_weatherGauge, safeWeather.Length > 0);
                if (_weatherGauge != null)
                {
                    if (weatherControlled) _weatherGauge.AddToClassList("hud-env-pill-controlled");
                    else _weatherGauge.RemoveFromClassList("hud-env-pill-controlled");
                }
            }

            int clampedLevel = Mathf.Clamp(stealthLevel0To5, 0, 5);
            string safeStealth = stealthLabel ?? string.Empty;
            if (_envStealthLevel != clampedLevel || _envStealthConcealed != isConcealed ||
                !string.Equals(_envStealthLabel, safeStealth, StringComparison.Ordinal))
            {
                _envStealthLevel = clampedLevel;
                _envStealthConcealed = isConcealed;
                _envStealthLabel = safeStealth;
                SetText(_stealthLabel, safeStealth);
                if (_stealthGauge != null)
                {
                    if (isConcealed) _stealthGauge.AddToClassList("hud-stealth-concealed");
                    else _stealthGauge.RemoveFromClassList("hud-stealth-concealed");
                }

                for (int i = 0; i < 5; i++)
                {
                    VisualElement bar = _stealthBars[i];
                    if (bar == null) continue;
                    bar.style.height = 4f + i * 1.6f;
                    bar.RemoveFromClassList("hud-stealth-bar-on");
                    bar.RemoveFromClassList("hud-stealth-bar-quiet");
                    bar.RemoveFromClassList("hud-stealth-bar-loud");
                    if (i < clampedLevel)
                    {
                        bar.AddToClassList(isConcealed ? "hud-stealth-bar-quiet"
                            : clampedLevel >= 4 ? "hud-stealth-bar-loud" : "hud-stealth-bar-on");
                    }
                }
            }
        }

        internal void SetQuickDock(
            bool visible,
            int activeTrackIndex,
            string trackSwitchKey,
            string cycleKeys,
            string useKey,
            Texture2D icon,
            string itemName,
            string itemSub,
            bool highlightCapture)
        {
            if (_quickDockPanel == null) return;
            if (!_dockInitialized || _dockVisible != visible)
            {
                _dockInitialized = true;
                _dockVisible = visible;
                SetShown(_quickDockPanel, visible);
            }

            if (!visible) return;

            string safeSwitch = trackSwitchKey ?? string.Empty;
            string safeCycle = cycleKeys ?? string.Empty;
            string safeUse = useKey ?? string.Empty;
            string safeName = itemName ?? string.Empty;
            string safeSub = itemSub ?? string.Empty;

            if (_dockTrackIndex == activeTrackIndex &&
                _dockCaptureHighlight == highlightCapture &&
                ReferenceEquals(_dockIconTex, icon) &&
                string.Equals(_dockSwitchKeyText, safeSwitch, StringComparison.Ordinal) &&
                string.Equals(_dockCycleKeysText, safeCycle, StringComparison.Ordinal) &&
                string.Equals(_dockUseKeyText, safeUse, StringComparison.Ordinal) &&
                string.Equals(_dockItemNameText, safeName, StringComparison.Ordinal) &&
                string.Equals(_dockItemSubText, safeSub, StringComparison.Ordinal))
            {
                return;
            }

            _dockTrackIndex = activeTrackIndex;
            _dockCaptureHighlight = highlightCapture;
            _dockIconTex = icon;
            _dockSwitchKeyText = safeSwitch;
            _dockCycleKeysText = safeCycle;
            _dockUseKeyText = safeUse;
            _dockItemNameText = safeName;
            _dockItemSubText = safeSub;

            if (highlightCapture) _quickDockPanel.AddToClassList("hud-quick-dock-capture");
            else _quickDockPanel.RemoveFromClassList("hud-quick-dock-capture");

            SetTabActive(_dockTabCreature, activeTrackIndex == 0);
            SetTabActive(_dockTabVessel, activeTrackIndex == 1);
            SetTabActive(_dockTabTool, activeTrackIndex == 2);

            SetText(_dockSwitchKey, safeSwitch);
            SetText(_dockCycleKeys, safeCycle);
            SetText(_dockUseKey, safeUse);
            SetText(_dockItemName, safeName);
            SetText(_dockItemSub, safeSub);
            if (_dockIcon != null)
            {
                SetShown(_dockIcon, icon != null);
                _dockIcon.image = icon;
            }
        }

        internal void SetCharacterArcs(
            bool visible,
            float panelLeft,
            float panelTop,
            bool showRoll,
            float rollFraction,
            bool showStance,
            float stanceFraction,
            string stanceLabel,
            bool stanceWarning,
            bool stancePerfectFlash,
            bool showSwitch,
            float switchFraction)
        {
            if (_characterArcAnchor == null) return;
            bool any = visible && (showRoll || showStance || showSwitch);
            SetShown(_characterArcAnchor, any);
            if (!any) return;

            _characterArcAnchor.style.left = panelLeft;
            _characterArcAnchor.style.top = panelTop;

            SetShown(_charRollArc, showRoll);
            if (showRoll && _charRollFill != null)
            {
                _charRollFill.style.width = Length.Percent(Mathf.Clamp01(rollFraction) * 100f);
            }

            SetShown(_charStanceArc, showStance);
            if (showStance)
            {
                SetText(_charStanceLabel, stanceLabel ?? "盾");
                if (_charStanceFill != null)
                {
                    _charStanceFill.style.width = Length.Percent(Mathf.Clamp01(stanceFraction) * 100f);
                    if (stancePerfectFlash) _charStanceFill.AddToClassList("hud-char-arc-fill-stance-perfect");
                    else _charStanceFill.RemoveFromClassList("hud-char-arc-fill-stance-perfect");
                    if (stanceWarning) _charStanceFill.AddToClassList("hud-char-arc-fill-stance-warn");
                    else _charStanceFill.RemoveFromClassList("hud-char-arc-fill-stance-warn");
                }
            }

            SetShown(_charSwitchArc, showSwitch);
            if (showSwitch && _charSwitchFill != null)
            {
                _charSwitchFill.style.width = Length.Percent(Mathf.Clamp01(switchFraction) * 100f);
            }
        }

        internal Vector2 PanelLayoutSize()
        {
            if (_doc == null || _doc.rootVisualElement == null) return new Vector2(1280f, 720f);
            float w = _doc.rootVisualElement.layout.width;
            float h = _doc.rootVisualElement.layout.height;
            return w > 1f && h > 1f ? new Vector2(w, h) : new Vector2(1280f, 720f);
        }

        private static void SetTabActive(Label tab, bool active)
        {
            if (tab == null) return;
            if (active) tab.AddToClassList("hud-dock-tab-active");
            else tab.RemoveFromClassList("hud-dock-tab-active");
        }

        /// <summary>Updates the non-blocking Homestead Sandbox Build status bar only when state changes.</summary>
        internal void SetHomesteadBuildBar(
            bool visible,
            string categoryTag,
            string itemName,
            string styleText,
            string statusText,
            bool isValid)
        {
            if (_buildHudBar == null) return;
            string safeCat = categoryTag ?? string.Empty;
            string safeItem = itemName ?? string.Empty;
            string safeStyle = styleText ?? string.Empty;
            string safeStatus = statusText ?? string.Empty;

            if (_buildBarInitialized &&
                _buildBarVisible == visible &&
                _buildBarValid == isValid &&
                string.Equals(_buildBarCategory, safeCat, StringComparison.Ordinal) &&
                string.Equals(_buildBarItem, safeItem, StringComparison.Ordinal) &&
                string.Equals(_buildBarStyle, safeStyle, StringComparison.Ordinal) &&
                string.Equals(_buildBarStatus, safeStatus, StringComparison.Ordinal))
            {
                return;
            }

            _buildBarInitialized = true;
            _buildBarVisible = visible;
            _buildBarValid = isValid;
            _buildBarCategory = safeCat;
            _buildBarItem = safeItem;
            _buildBarStyle = safeStyle;
            _buildBarStatus = safeStatus;

            SetShown(_buildHudBar, visible);
            if (!visible) return;

            SetText(_buildCategoryBadge, safeCat);
            SetText(_buildItemLabel, safeItem);
            SetText(_buildStyleLabel, safeStyle);
            SetText(_buildStatusBadge, safeStatus);
            if (_buildStatusBadge != null)
            {
                if (isValid)
                {
                    _buildStatusBadge.AddToClassList("badge-ok");
                    _buildStatusBadge.RemoveFromClassList("badge-err");
                }
                else
                {
                    _buildStatusBadge.AddToClassList("badge-err");
                    _buildStatusBadge.RemoveFromClassList("badge-ok");
                }
            }
        }

        private static Label AttachIconAndLabel(Button btn, UiIconKind iconKind)
        {
            if (btn == null) return null;
            string initial = btn.text ?? string.Empty;
            btn.text = string.Empty;
            btn.Add(UiProceduralArt.CreateIcon(UiProceduralArt.Icon(iconKind), 14f));
            var lbl = new Label(initial) { pickingMode = PickingMode.Ignore };
            lbl.AddToClassList("hud-btn-label");
            btn.Add(lbl);
            return lbl;
        }

        private static Label AttachCompassIconAndLabel(Label compass)
        {
            if (compass == null) return null;
            string initial = compass.text ?? string.Empty;
            compass.text = string.Empty;
            compass.Add(UiProceduralArt.CreateIcon(UiProceduralArt.Icon(UiIconKind.Compass), 13f));
            var lbl = new Label(initial) { pickingMode = PickingMode.Ignore };
            lbl.AddToClassList("hud-compass-label");
            compass.Add(lbl);
            return lbl;
        }

        private static void ApplyHpColorClass(VisualElement fill, int hp, int maxHp)
        {
            if (fill == null || maxHp <= 0) return;
            float frac = (float)hp / maxHp;
            bool low = frac <= 0.20f;
            bool mid = !low && frac <= 0.50f;
            bool hasMid = fill.ClassListContains("bar-fill-hp-mid");
            bool hasLow = fill.ClassListContains("bar-fill-hp-low");
            if (mid != hasMid)
            {
                if (mid) fill.AddToClassList("bar-fill-hp-mid");
                else fill.RemoveFromClassList("bar-fill-hp-mid");
            }
            if (low != hasLow)
            {
                if (low) fill.AddToClassList("bar-fill-hp-low");
                else fill.RemoveFromClassList("bar-fill-hp-low");
            }
        }

        internal void SetInteractPrompt(string text)
        {
            SetInteractPrompt(null, text);
        }

        /// <summary>Shows a compact two-part interaction bubble (key glyph + action text).</summary>
        internal void SetInteractPrompt(string key, string text)
        {
            bool show = !string.IsNullOrEmpty(text);
            SetShown(_interactPrompt, show);
            if (!show) return;

            if (_interactPromptText != null)
            {
                bool hasKey = !string.IsNullOrEmpty(key);
                SetShown(_interactPromptKey, hasKey);
                if (hasKey) SetText(_interactPromptKey, key);
                SetText(_interactPromptText, text);
            }
            else if (_interactPrompt is Label fallbackLabel)
            {
                SetText(fallbackLabel, string.IsNullOrEmpty(key) ? text : $"[{key}] {text}");
            }
        }

        internal void SetInteractMenu(bool visible, string title, IReadOnlyList<(string label, Action onClick)> options,
            Texture portrait = null, string promptText = null, int selectedIndex = -1)
        {
            SetShown(_interactMenu, visible);
            if (!visible) return;
            _interactTitle.text = title ?? string.Empty;
            if (_interactThumb != null)
            {
                _interactThumb.image = portrait;
                SetShown(_interactThumb, portrait != null);
            }
            if (_interactDialogueBody != null)
            {
                string safePrompt = promptText ?? string.Empty;
                _interactDialogueBody.text = safePrompt;
                SetShown(_interactDialogueBody, safePrompt.Length > 0);
            }
            _interactButtons.Clear();
            if (options == null) return;
            for (int i = 0; i < options.Count; i++)
            {
                Action cb = options[i].onClick;
                var btn = new Button(() => cb?.Invoke()) { text = options[i].label };
                btn.AddToClassList("btn");
                btn.AddToClassList("btn-primary");
                if (i == selectedIndex)
                {
                    btn.AddToClassList("btn-focused");
                }
                _interactButtons.Add(btn);
            }
        }

        private static void SyncKeyPillList(
            VisualElement container,
            List<(VisualElement pill, Label key, Label label)> items,
            List<KeyPromptDisplay> states,
            IReadOnlyList<KeyPromptDisplay> next)
        {
            if (container == null) return;
            int count = next != null ? next.Count : 0;
            bool same = states.Count == count;
            if (same)
            {
                for (int i = 0; i < count; i++)
                {
                    if (!string.Equals(states[i].Key, next[i].Key, StringComparison.Ordinal) ||
                        !string.Equals(states[i].Label, next[i].Label, StringComparison.Ordinal))
                    {
                        same = false;
                        break;
                    }
                }
            }

            if (same) return;

            states.Clear();
            for (int i = 0; i < count; i++)
            {
                states.Add(next[i]);
            }

            while (items.Count < count)
            {
                var pill = CreateKeyPillItem();
                container.Add(pill.pill);
                items.Add(pill);
            }

            for (int i = 0; i < items.Count; i++)
            {
                bool show = i < count;
                SetShown(items[i].pill, show);
                if (!show) continue;
                KeyPromptDisplay entry = next[i];
                SetShown(items[i].key, entry.Key.Length > 0);
                SetText(items[i].key, entry.Key);
                SetText(items[i].label, entry.Label);
            }
        }

        private static void SetText(Label el, string text)
        {
            if (el == null) return;
            string value = text ?? string.Empty;
            if (!string.Equals(el.text, value, StringComparison.Ordinal))
            {
                el.text = value;
            }
        }

        private static void SetShown(VisualElement el, bool shown)
        {
            if (el == null) return;
            bool hidden = el.ClassListContains("hidden");
            if (shown)
            {
                if (hidden) el.RemoveFromClassList("hidden");
            }
            else if (!hidden)
            {
                el.AddToClassList("hidden");
            }
        }

        public void Dispose()
        {
            UitkRuntimeHost.DestroyDocument(_doc);
        }
    }
}
