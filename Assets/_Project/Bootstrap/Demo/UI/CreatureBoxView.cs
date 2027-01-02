using System;
using System.Collections.Generic;
using System.Text;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.Crafting;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.Save;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Cosmimera.Bootstrap.Demo.UI
{
    /// <summary>
    /// OS-file-explorer style Creature Box window (宙獸盒子):
    /// nested directories, Icon/List view toggle, multi-criteria sorting/filtering/search,
    /// and manual or random party/partner/equipment loadout configuration (Safe Zone only).
    /// </summary>
    internal sealed class CreatureBoxView : IDisposable
    {
        private enum ViewMode { Icons, List }
        private enum InspectorTab { Creature, Gear, Presets }

        private static readonly BoxSortKey[] SortKeys =
        {
            BoxSortKey.AcquisitionOrder,
            BoxSortKey.Name,
            BoxSortKey.Level,
            BoxSortKey.Stage,
            BoxSortKey.StatTotal,
            BoxSortKey.PrimaryElement,
            BoxSortKey.Vessel,
            BoxSortKey.PartyStatus,
            BoxSortKey.AffixTier,
        };

        private static readonly Element[] AllElements =
        {
            Element.Metal, Element.Wood, Element.Water, Element.Fire, Element.Earth,
            Element.Ice, Element.Wind, Element.Thunder, Element.Light, Element.Shadow,
        };

        private static readonly CreatureStage[] FilterStages =
        {
            CreatureStage.Juvenile, CreatureStage.Adolescent, CreatureStage.Adult, CreatureStage.Overload,
        };

        private static readonly VesselKind[] AllVessels =
        {
            VesselKind.TalismanCard, VesselKind.GlassBead, VesselKind.MagicCube,
        };

        private readonly MainWorldServices _services;
        private readonly DemoCopy _copy;
        private readonly string _safeZoneName;
        private readonly Func<LobbySave, (bool ok, string error)> _commitAndRefresh;
        private readonly Action _onSyncLiveAfterEvolve;
        private readonly Action _onClose;

        private readonly UIDocument _doc;
        private readonly Label _titleLabel;
        private readonly Label _safeZoneBadge;
        private readonly Label _countBadge;
        private readonly Button _viewIconsBtn;
        private readonly Button _viewListBtn;
        private readonly Button _closeBtn;

        private readonly Button _randFullBtn;
        private readonly Button _randAffixBtn;
        private readonly Button _randPartyBtn;
        private readonly Button _randScopedBtn;
        private readonly Button _randGearBtn;

        private readonly Button _upFolderBtn;
        private readonly VisualElement _breadcrumbs;
        private readonly TextField _folderNameField;
        private readonly Button _newFolderBtn;
        private readonly Button _renameFolderBtn;
        private readonly Button _deleteFolderBtn;
        private readonly TextField _searchField;
        private readonly Button _clearSearchBtn;
        private readonly VisualElement _filterBar;
        private readonly Label _messageBanner;

        private readonly ScrollView _sidebarScroll;
        private readonly VisualElement _batchBar;
        private readonly ScrollView _contentScroll;
        private readonly ScrollView _inspectorScroll;
        private readonly Label _footerLabel;

        private ViewMode _viewMode = ViewMode.Icons;
        private InspectorTab _inspectorTab = InspectorTab.Creature;
        private BoxSmartFolder _smartFolder = BoxSmartFolder.All;
        private int _currentFolderId = BoxFolder.RootId;
        private bool _includeSubfolders;
        private bool _searchEntireBox = true;
        private Element? _elementFilter;
        private CreatureStage? _stageFilter;
        private VesselKind? _vesselFilter;
        private BoxRoleFilter _roleFilter = BoxRoleFilter.All;
        private BoxAffixFilter _affixFilter = BoxAffixFilter.All;
        private BoxSortKey _sortKey = BoxSortKey.AcquisitionOrder;
        private bool _descending;
        private string _keyword = string.Empty;
        private string _folderNameInput = string.Empty;
        private string _equipSlotFilter = string.Empty;

        private int _selectedCreatureId;
        private int _focusedMainId;
        private readonly HashSet<int> _checkedIds = new HashSet<int>();
        private readonly Dictionary<string, int> _copyPick = new Dictionary<string, int>(StringComparer.Ordinal);
        private int _presetRenameSlot = -1;
        private string _presetRenameText = string.Empty;
        private string _message = string.Empty;
        private ulong _rollCounter;
        private int _editingFocusCount;

        private readonly Dictionary<string, CreatureBoxSpeciesMeta> _speciesMetaCache =
            new Dictionary<string, CreatureBoxSpeciesMeta>(StringComparer.Ordinal);
        private List<CreatureBoxItem> _allItems = new List<CreatureBoxItem>();
        private List<CreatureBoxItem> _visibleItems = new List<CreatureBoxItem>();

        private static readonly string[] NavigationActions = { "Up", "Down", "Left", "Right" };
        private readonly MenuFocus _focus = new MenuFocus();
        private readonly List<(VisualElement el, Action onSubmit, ScrollView scroll)> _focusTargets =
            new List<(VisualElement, Action, ScrollView)>();
        private bool _scrollToFocus;

        internal bool EditingText => _editingFocusCount > 0;

        internal CreatureBoxView(
            MainWorldServices services,
            DemoCopy copy,
            string safeZoneName,
            Func<LobbySave, (bool ok, string error)> commitAndRefresh,
            Action onSyncLiveAfterEvolve,
            Action onClose,
            Transform parent = null)
        {
            Contract.Requires(services != null, "services is required");
            Contract.Requires(copy != null, "copy is required");
            Contract.Requires(commitAndRefresh != null, "commitAndRefresh is required");

            _services = services;
            _copy = copy;
            _safeZoneName = safeZoneName ?? string.Empty;
            _commitAndRefresh = commitAndRefresh;
            _onSyncLiveAfterEvolve = onSyncLiveAfterEvolve;
            _onClose = onClose;

            _doc = UitkRuntimeHost.CreateDocument("CreatureBoxUI", "UI/CreatureBox", 210, parent);
            VisualElement root = _doc.rootVisualElement;
            UiProceduralArt.ApplyWashiSurface(root.Q<VisualElement>("shell"));

            _titleLabel = root.Q<Label>("titleLabel");
            _safeZoneBadge = root.Q<Label>("safeZoneBadge");
            _countBadge = root.Q<Label>("countBadge");
            _viewIconsBtn = root.Q<Button>("viewIconsBtn");
            _viewListBtn = root.Q<Button>("viewListBtn");
            _closeBtn = root.Q<Button>("closeBtn");

            _randFullBtn = root.Q<Button>("randFullBtn");
            _randAffixBtn = root.Q<Button>("randAffixBtn");
            _randPartyBtn = root.Q<Button>("randPartyBtn");
            _randScopedBtn = root.Q<Button>("randScopedBtn");
            _randGearBtn = root.Q<Button>("randGearBtn");

            _upFolderBtn = root.Q<Button>("upFolderBtn");
            _breadcrumbs = root.Q<VisualElement>("breadcrumbs");
            _folderNameField = root.Q<TextField>("folderNameField");
            _newFolderBtn = root.Q<Button>("newFolderBtn");
            _renameFolderBtn = root.Q<Button>("renameFolderBtn");
            _deleteFolderBtn = root.Q<Button>("deleteFolderBtn");
            _searchField = root.Q<TextField>("searchField");
            _clearSearchBtn = root.Q<Button>("clearSearchBtn");
            _filterBar = root.Q<VisualElement>("filterBar");
            _messageBanner = root.Q<Label>("messageBanner");

            _sidebarScroll = root.Q<ScrollView>("sidebarScroll");
            _batchBar = root.Q<VisualElement>("batchBar");
            _contentScroll = root.Q<ScrollView>("contentScroll");
            _inspectorScroll = root.Q<ScrollView>("inspectorScroll");
            _footerLabel = root.Q<Label>("footerLabel");

            BindStaticControls();
            RefreshAll();
        }

        private void BindStaticControls()
        {
            _viewIconsBtn.clicked += () => { _viewMode = ViewMode.Icons; RefreshAll(); };
            _viewListBtn.clicked += () => { _viewMode = ViewMode.List; RefreshAll(); };
            _closeBtn.clicked += () => _onClose?.Invoke();

            _randFullBtn.clicked += () => ApplyAutoLoadout(PlayerAutoLoadoutOptions.Full, scopedToView: false);
            _randAffixBtn.clicked += () => ApplyAutoLoadout(PlayerAutoLoadoutOptions.FullPreferAffixed, scopedToView: false);
            _randPartyBtn.clicked += () => ApplyAutoLoadout(PlayerAutoLoadoutOptions.PartyAndPartnersOnly, scopedToView: false);
            _randScopedBtn.clicked += () => ApplyAutoLoadout(PlayerAutoLoadoutOptions.PartyAndPartnersOnly, scopedToView: true);
            _randGearBtn.clicked += () => ApplyAutoLoadout(PlayerAutoLoadoutOptions.EquipmentOnly, scopedToView: false);

            _upFolderBtn.clicked += GoUpFolder;
            _newFolderBtn.clicked += CreateFolder;
            _renameFolderBtn.clicked += RenameCurrentFolder;
            _deleteFolderBtn.clicked += DeleteCurrentFolder;
            _clearSearchBtn.clicked += () =>
            {
                _keyword = string.Empty;
                _searchField.SetValueWithoutNotify(string.Empty);
                RefreshQueryAndViews();
            };

            RegisterEditableField(_folderNameField, val => _folderNameInput = val ?? string.Empty);
            RegisterEditableField(_searchField, val =>
            {
                _keyword = val ?? string.Empty;
                RefreshQueryAndViews();
            });

            _titleLabel.text = _copy.Ui("ui.box.title");
            _closeBtn.text = _copy.Ui("ui.journal.close");
            _viewIconsBtn.text = _copy.Ui("ui.box.view.icons");
            _viewListBtn.text = _copy.Ui("ui.box.view.list");
            _randFullBtn.text = _copy.Ui("ui.box.random.full");
            _randAffixBtn.text = _copy.Ui("ui.box.random.prefer_affix");
            _randPartyBtn.text = _copy.Ui("ui.box.random.party_only");
            _randScopedBtn.text = _copy.Ui("ui.box.random.folder_party");
            _randGearBtn.text = _copy.Ui("ui.box.random.gear_only");
            _upFolderBtn.text = _copy.Ui("ui.box.folder.up");
            _newFolderBtn.text = _copy.Ui("ui.box.folder.new");
            _renameFolderBtn.text = _copy.Ui("ui.box.folder.rename");
            _deleteFolderBtn.text = _copy.Ui("ui.box.folder.delete");
            _footerLabel.text = _copy.Ui("ui.box.footer");
            _safeZoneBadge.text = string.IsNullOrEmpty(_safeZoneName)
                ? _copy.Ui("ui.box.safe_zone_badge")
                : _copy.Ui("ui.box.safe_zone_badge") + " · " + _safeZoneName;
        }

        private void RegisterEditableField(TextField tf, Action<string> onChanged)
        {
            tf.RegisterValueChangedCallback(evt => onChanged?.Invoke(evt.newValue));
            tf.RegisterCallback<FocusInEvent>(_ => _editingFocusCount++);
            tf.RegisterCallback<FocusOutEvent>(_ => _editingFocusCount = Math.Max(0, _editingFocusCount - 1));
        }

        internal void RefreshAll()
        {
            LobbySave save = _services.Save;
            if (save == null) return;

            if (_currentFolderId != BoxFolder.RootId && !save.CreatureBox.HasFolder(_currentFolderId))
            {
                _currentFolderId = BoxFolder.RootId;
            }

            if (_focusedMainId <= 0 || !ContainsId(save.Party, _focusedMainId))
            {
                _focusedMainId = save.Party.Count > 0 ? save.Party[0] : 0;
            }

            _allItems = CreatureBoxQuery.BuildItems(save, _services.Progression, ResolveSpeciesMeta,
                _copy.Ui("ui.box.folder.root"), VesselLabel);
            PruneSelections(save);
            RefreshQueryAndViews();
        }

        internal void ReadInput(InputActionMap menuInput)
        {
            if (menuInput == null || _focusTargets.Count == 0)
            {
                return;
            }

            if (EditingText)
            {
                bool padNavigation = false;
                for (int i = 0; i < NavigationActions.Length; i++)
                {
                    InputAction action = menuInput.FindAction(NavigationActions[i]);
                    padNavigation |= action != null && action.WasPressedThisFrame() && action.activeControl?.device is Gamepad;
                }
                if (!padNavigation)
                {
                    if (menuInput.FindAction("Submit")?.WasPressedThisFrame() == true)
                    {
                        _folderNameField?.Blur();
                        _searchField?.Blur();
                        _editingFocusCount = 0;
                    }
                    return;
                }
            }

            bool prev = menuInput.FindAction("Up")?.WasPressedThisFrame() == true ||
                        menuInput.FindAction("Left")?.WasPressedThisFrame() == true;
            bool next = menuInput.FindAction("Down")?.WasPressedThisFrame() == true ||
                        menuInput.FindAction("Right")?.WasPressedThisFrame() == true;

            if (prev)
            {
                _focus.Move(-1);
                _scrollToFocus = true;
                UpdateFocusHighlight();
            }
            else if (next)
            {
                _focus.Move(1);
                _scrollToFocus = true;
                UpdateFocusHighlight();
            }

            if (menuInput.FindAction("Submit")?.WasPressedThisFrame() == true)
            {
                int idx = _focus.Index;
                if (idx >= 0 && idx < _focusTargets.Count)
                {
                    _focusTargets[idx].onSubmit?.Invoke();
                }
            }
        }

        private void RegisterFocusTarget(VisualElement el, Action onSubmit, ScrollView scroll = null)
        {
            if (el == null || onSubmit == null) return;
            _focusTargets.Add((el, onSubmit, scroll));
        }

        private void UpdateFocusHighlight()
        {
            for (int i = 0; i < _focusTargets.Count; i++)
            {
                VisualElement el = _focusTargets[i].el;
                if (i == _focus.Index)
                {
                    el.AddToClassList("btn-focused");
                    if (_scrollToFocus && _focusTargets[i].scroll != null)
                    {
                        _focusTargets[i].scroll.ScrollTo(el);
                    }
                }
                else
                {
                    el.RemoveFromClassList("btn-focused");
                }
            }
            _scrollToFocus = false;
        }

        private void RefreshQueryAndViews()
        {
            LobbySave save = _services.Save;
            if (save == null) return;

            var filter = new CreatureBoxFilter(
                _smartFolder,
                _currentFolderId,
                _includeSubfolders,
                _searchEntireBox,
                _elementFilter,
                _stageFilter,
                _vesselFilter,
                _roleFilter,
                _affixFilter,
                _keyword,
                _sortKey,
                _descending);

            _visibleItems = CreatureBoxQuery.Execute(_allItems, save.CreatureBox, filter);

            if (_selectedCreatureId <= 0 || !ContainsOwned(save, _selectedCreatureId))
            {
                _selectedCreatureId = _visibleItems.Count > 0
                    ? _visibleItems[0].Creature.InstanceId
                    : (save.Party.Count > 0 ? save.Party[0] : 0);
            }

            _focusTargets.Clear();
            RegisterFocusTarget(_viewIconsBtn, () => { _viewMode = ViewMode.Icons; RefreshAll(); });
            RegisterFocusTarget(_viewListBtn, () => { _viewMode = ViewMode.List; RefreshAll(); });
            RegisterFocusTarget(_closeBtn, () => _onClose?.Invoke());
            RegisterFocusTarget(_randFullBtn, () => ApplyAutoLoadout(PlayerAutoLoadoutOptions.Full, false));
            RegisterFocusTarget(_randAffixBtn, () => ApplyAutoLoadout(PlayerAutoLoadoutOptions.FullPreferAffixed, false));
            RegisterFocusTarget(_randPartyBtn, () => ApplyAutoLoadout(PlayerAutoLoadoutOptions.PartyAndPartnersOnly, false));
            if (_visibleItems.Count > 0)
            {
                RegisterFocusTarget(_randScopedBtn, () => ApplyAutoLoadout(PlayerAutoLoadoutOptions.PartyAndPartnersOnly, true));
            }
            RegisterFocusTarget(_randGearBtn, () => ApplyAutoLoadout(PlayerAutoLoadoutOptions.EquipmentOnly, false));

            UpdateHeaderAndToolbar(save);
            RebuildFilterBar();
            RebuildSidebar(save);
            RebuildBatchBar(save);
            RebuildContentPane(save);
            RebuildInspector(save);

            _focus.SetCount(_focusTargets.Count);
            UpdateFocusHighlight();
        }

        private void UpdateHeaderAndToolbar(LobbySave save)
        {
            _countBadge.text = $"{_visibleItems.Count} / {save.Owned.Count}";
            SetActiveClass(_viewIconsBtn, "box-view-btn-active", _viewMode == ViewMode.Icons);
            SetActiveClass(_viewListBtn, "box-view-btn-active", _viewMode == ViewMode.List);
            _randScopedBtn.SetEnabled(_visibleItems.Count > 0);

            bool inCustomFolder = _smartFolder == BoxSmartFolder.None && _currentFolderId != BoxFolder.RootId;
            _upFolderBtn.SetEnabled(_smartFolder == BoxSmartFolder.None && _currentFolderId != BoxFolder.RootId);
            _renameFolderBtn.SetEnabled(inCustomFolder);
            _deleteFolderBtn.SetEnabled(inCustomFolder);

            if (string.IsNullOrEmpty(_message))
            {
                _messageBanner.AddToClassList("hidden");
            }
            else
            {
                _messageBanner.text = _message;
                _messageBanner.RemoveFromClassList("hidden");
            }

            _breadcrumbs.Clear();
            if (_smartFolder != BoxSmartFolder.None)
            {
                var lbl = new Label(SmartFolderTitle(_smartFolder));
                lbl.AddToClassList("box-crumb-btn");
                _breadcrumbs.Add(lbl);
            }
            else
            {
                var rootBtn = new Button(() => SelectFolder(BoxFolder.RootId)) { text = _copy.Ui("ui.box.folder.root") };
                rootBtn.AddToClassList("box-crumb-btn");
                _breadcrumbs.Add(rootBtn);

                IReadOnlyList<BoxFolder> path = save.CreatureBox.PathTo(_currentFolderId);
                for (int i = 0; i < path.Count; i++)
                {
                    var sep = new Label(">");
                    sep.AddToClassList("box-crumb-sep");
                    _breadcrumbs.Add(sep);

                    int targetId = path[i].Id;
                    var crumb = new Button(() => SelectFolder(targetId)) { text = path[i].Name };
                    crumb.AddToClassList("box-crumb-btn");
                    _breadcrumbs.Add(crumb);
                }
            }
        }

        private void RebuildFilterBar()
        {
            _filterBar.Clear();

            Action cycleSort = () =>
            {
                int idx = Array.IndexOf(SortKeys, _sortKey);
                _sortKey = SortKeys[(idx + 1) % SortKeys.Length];
                RefreshQueryAndViews();
            };
            var sortBtn = new Button(cycleSort)
            { text = _copy.Ui("ui.box.sort_prefix") + _copy.Ui("ui.box.sort." + _sortKey) };
            sortBtn.AddToClassList("btn");
            sortBtn.AddToClassList("box-tool-btn");
            _filterBar.Add(sortBtn);
            RegisterFocusTarget(sortBtn, cycleSort);

            Action toggleDir = () =>
            {
                _descending = !_descending;
                RefreshQueryAndViews();
            };
            var dirBtn = new Button(toggleDir)
            { text = _copy.Ui(_descending ? "ui.box.sort.desc" : "ui.box.sort.asc") };
            dirBtn.AddToClassList("btn");
            dirBtn.AddToClassList("box-tool-btn");
            _filterBar.Add(dirBtn);
            RegisterFocusTarget(dirBtn, toggleDir);

            Action toggleScope = () =>
            {
                if (_smartFolder == BoxSmartFolder.None)
                {
                    _includeSubfolders = !_includeSubfolders;
                }
                else
                {
                    _searchEntireBox = !_searchEntireBox;
                }
                RefreshQueryAndViews();
            };
            var scopeBtn = new Button(toggleScope)
            {
                text = _smartFolder == BoxSmartFolder.None
                    ? _copy.Ui(_includeSubfolders ? "ui.box.filter.scope_subtree" : "ui.box.filter.scope_direct")
                    : _copy.Ui("ui.box.filter.scope_global")
            };
            scopeBtn.AddToClassList("btn");
            scopeBtn.AddToClassList("box-tool-btn");
            SetActiveClass(scopeBtn, "box-chip-active", _includeSubfolders);
            _filterBar.Add(scopeBtn);
            RegisterFocusTarget(scopeBtn, toggleScope);

            Action toggleGlobal = () =>
            {
                _searchEntireBox = !_searchEntireBox;
                RefreshQueryAndViews();
            };
            var globalSearchBtn = new Button(toggleGlobal)
            { text = _copy.Ui("ui.box.filter.scope_global") + (_searchEntireBox ? " ✓" : "") };
            globalSearchBtn.AddToClassList("btn");
            globalSearchBtn.AddToClassList("box-tool-btn");
            SetActiveClass(globalSearchBtn, "box-chip-active", _searchEntireBox);
            _filterBar.Add(globalSearchBtn);
            RegisterFocusTarget(globalSearchBtn, toggleGlobal);

            Action cycleRole = () =>
            {
                _roleFilter = (BoxRoleFilter)(((int)_roleFilter + 1) % 4);
                RefreshQueryAndViews();
            };
            var roleBtn = new Button(cycleRole)
            { text = _copy.Ui("ui.box.filter.role_" + _roleFilter) };
            roleBtn.AddToClassList("btn");
            roleBtn.AddToClassList("box-tool-btn");
            SetActiveClass(roleBtn, "box-chip-active", _roleFilter != BoxRoleFilter.All);
            _filterBar.Add(roleBtn);
            RegisterFocusTarget(roleBtn, cycleRole);

            Action cycleAffix = () =>
            {
                _affixFilter = (BoxAffixFilter)(((int)_affixFilter + 1) % 3);
                RefreshQueryAndViews();
            };
            var affixBtn = new Button(cycleAffix)
            { text = _copy.Ui("ui.box.filter.affix_" + _affixFilter) };
            affixBtn.AddToClassList("btn");
            affixBtn.AddToClassList("box-tool-btn");
            SetActiveClass(affixBtn, "box-chip-active", _affixFilter != BoxAffixFilter.All);
            _filterBar.Add(affixBtn);
            RegisterFocusTarget(affixBtn, cycleAffix);

            Action cycleStage = () =>
            {
                if (!_stageFilter.HasValue) _stageFilter = FilterStages[0];
                else
                {
                    int idx = Array.IndexOf(FilterStages, _stageFilter.Value);
                    _stageFilter = idx + 1 < FilterStages.Length ? FilterStages[idx + 1] : (CreatureStage?)null;
                }
                RefreshQueryAndViews();
            };
            var stageBtn = new Button(cycleStage)
            {
                text = _copy.Ui("ui.box.stage_prefix") +
                    (_stageFilter.HasValue ? StageLabel(_stageFilter.Value) : _copy.Ui("ui.box.all_option"))
            };
            stageBtn.AddToClassList("btn");
            stageBtn.AddToClassList("box-tool-btn");
            SetActiveClass(stageBtn, "box-chip-active", _stageFilter.HasValue);
            _filterBar.Add(stageBtn);
            RegisterFocusTarget(stageBtn, cycleStage);

            Action cycleVessel = () =>
            {
                if (!_vesselFilter.HasValue) _vesselFilter = AllVessels[0];
                else
                {
                    int idx = Array.IndexOf(AllVessels, _vesselFilter.Value);
                    _vesselFilter = idx + 1 < AllVessels.Length ? AllVessels[idx + 1] : (VesselKind?)null;
                }
                RefreshQueryAndViews();
            };
            var vesselBtn = new Button(cycleVessel)
            {
                text = _copy.Ui("ui.box.vessel_prefix") +
                    (_vesselFilter.HasValue ? VesselLabel(_vesselFilter.Value) : _copy.Ui("ui.box.all_option"))
            };
            vesselBtn.AddToClassList("btn");
            vesselBtn.AddToClassList("box-tool-btn");
            SetActiveClass(vesselBtn, "box-chip-active", _vesselFilter.HasValue);
            _filterBar.Add(vesselBtn);
            RegisterFocusTarget(vesselBtn, cycleVessel);

            Action cycleElement = () =>
            {
                if (!_elementFilter.HasValue) _elementFilter = AllElements[0];
                else
                {
                    int idx = Array.IndexOf(AllElements, _elementFilter.Value);
                    _elementFilter = idx + 1 < AllElements.Length ? AllElements[idx + 1] : (Element?)null;
                }
                RefreshQueryAndViews();
            };
            var elemBtn = new Button(cycleElement)
            {
                text = _copy.Ui("ui.box.elem_prefix") +
                    (_elementFilter.HasValue ? _copy.Element(_elementFilter.Value.ToString()) : _copy.Ui("ui.box.all_option"))
            };
            elemBtn.AddToClassList("btn");
            elemBtn.AddToClassList("box-tool-btn");
            SetActiveClass(elemBtn, "box-chip-active", _elementFilter.HasValue);
            _filterBar.Add(elemBtn);
            RegisterFocusTarget(elemBtn, cycleElement);

            Action resetFilters = () =>
            {
                _elementFilter = null;
                _stageFilter = null;
                _vesselFilter = null;
                _roleFilter = BoxRoleFilter.All;
                _affixFilter = BoxAffixFilter.All;
                _keyword = string.Empty;
                _searchField.SetValueWithoutNotify(string.Empty);
                RefreshQueryAndViews();
            };
            var resetBtn = new Button(resetFilters)
            { text = _copy.Ui("ui.box.filter.reset") };
            resetBtn.AddToClassList("btn");
            resetBtn.AddToClassList("box-tool-btn");
            _filterBar.Add(resetBtn);
            RegisterFocusTarget(resetBtn, resetFilters);
        }

        private void RebuildSidebar(LobbySave save)
        {
            _sidebarScroll.Clear();

            var quickHead = new Label(_copy.Ui("ui.box.folder.quick_access"));
            quickHead.AddToClassList("box-sidebar-heading");
            _sidebarScroll.Add(quickHead);

            int affixCount = 0;
            int rootCount = 0;
            for (int i = 0; i < save.Owned.Count; i++)
            {
                if (save.Owned[i].HasAffix) affixCount++;
                if (save.CreatureBox.FolderOf(save.Owned[i].InstanceId) == BoxFolder.RootId) rootCount++;
            }

            AddSmartFolderButton(BoxSmartFolder.All, $"{_copy.Ui("ui.box.folder.all")} ({save.Owned.Count})");
            AddSmartFolderButton(BoxSmartFolder.Party, $"{_copy.Ui("ui.box.folder.party")} ({save.Party.Count}/{LobbySave.MaxParty})");
            AddSmartFolderButton(BoxSmartFolder.Partners, $"{_copy.Ui("ui.box.folder.partners")} ({save.Partners.Count})");
            AddSmartFolderButton(BoxSmartFolder.Affixed, $"{_copy.Ui("ui.box.folder.affixed")} ({affixCount})", UiIconKind.Star);
            AddSmartFolderButton(BoxSmartFolder.Uncategorized, $"{_copy.Ui("ui.box.folder.uncategorized")} ({rootCount})");

            var dirHead = new Label(_copy.Ui("ui.box.folder.my_dirs"));
            dirHead.AddToClassList("box-sidebar-heading");
            _sidebarScroll.Add(dirHead);

            bool rootActive = _smartFolder == BoxSmartFolder.None && _currentFolderId == BoxFolder.RootId;
            Action selectRoot = () => SelectFolder(BoxFolder.RootId);
            var rootBtn = new Button(selectRoot);
            rootBtn.AddToClassList("box-tree-btn");
            SetButtonIconAndLabel(
                rootBtn,
                $"{_copy.Ui("ui.box.folder.root")} ({save.Owned.Count})",
                rootActive ? UiIconKind.FolderOpen : UiIconKind.Folder,
                15f);
            SetActiveClass(rootBtn, "box-tree-btn-active", rootActive);
            _sidebarScroll.Add(rootBtn);
            RegisterFocusTarget(rootBtn, selectRoot, _sidebarScroll);

            AppendFolderTreeButtons(save, BoxFolder.RootId, depth: 1);
        }

        private void AddSmartFolderButton(BoxSmartFolder folder, string label, UiIconKind? icon = null)
        {
            Action onClick = () =>
            {
                _smartFolder = folder;
                RefreshQueryAndViews();
            };
            var btn = new Button(onClick);
            btn.AddToClassList("box-tree-btn");
            SetButtonIconAndLabel(btn, label, icon, 14f);
            SetActiveClass(btn, "box-tree-btn-active", _smartFolder == folder);
            _sidebarScroll.Add(btn);
            RegisterFocusTarget(btn, onClick, _sidebarScroll);
        }

        private void AppendFolderTreeButtons(LobbySave save, int parentId, int depth)
        {
            IReadOnlyList<BoxFolder> children = save.CreatureBox.ChildrenOf(parentId);
            for (int i = 0; i < children.Count; i++)
            {
                BoxFolder folder = children[i];
                int count = save.CreatureBox.CountInFolder(folder.Id, save.Owned, includeSubfolders: true);
                bool isActive = _smartFolder == BoxSmartFolder.None && _currentFolderId == folder.Id;
                Action onClick = () => SelectFolder(folder.Id);
                var btn = new Button(onClick);
                btn.AddToClassList("box-tree-btn");
                btn.style.paddingLeft = 8 + depth * 12;
                SetButtonIconAndLabel(
                    btn,
                    $"{folder.Name} ({count})",
                    isActive ? UiIconKind.FolderOpen : UiIconKind.Folder,
                    15f);
                SetActiveClass(btn, "box-tree-btn-active", isActive);
                _sidebarScroll.Add(btn);
                RegisterFocusTarget(btn, onClick, _sidebarScroll);

                AppendFolderTreeButtons(save, folder.Id, depth + 1);
            }
        }

        private static void SetButtonIconAndLabel(Button btn, string text, UiIconKind? icon = null, float iconSize = 15f)
        {
            btn.text = string.Empty;
            if (icon.HasValue)
            {
                btn.Add(UiProceduralArt.CreateIcon(UiProceduralArt.Icon(icon.Value), iconSize));
            }
            var lbl = new Label(text ?? string.Empty) { pickingMode = PickingMode.Ignore };
            lbl.AddToClassList("box-tree-label");
            btn.Add(lbl);
        }

        private void RebuildBatchBar(LobbySave save)
        {
            _batchBar.Clear();
            if (_checkedIds.Count == 0)
            {
                _batchBar.AddToClassList("hidden");
                return;
            }

            _batchBar.RemoveFromClassList("hidden");
            var countLbl = new Label(_copy.Ui("ui.box.batch_count").Replace("{count}", _checkedIds.Count.ToString()));
            countLbl.AddToClassList("body-text");
            countLbl.style.marginRight = 8f;
            _batchBar.Add(countLbl);

            if (_smartFolder == BoxSmartFolder.None)
            {
                string destPath = save.CreatureBox.FormatPath(_currentFolderId, _copy.Ui("ui.box.folder.root"));
                var moveBtn = new Button(MoveCheckedToCurrentFolder)
                { text = $"{_copy.Ui("ui.box.folder.move_here")} ({destPath})" };
                moveBtn.AddToClassList("btn");
                moveBtn.AddToClassList("btn-primary");
                moveBtn.AddToClassList("box-tool-btn");
                _batchBar.Add(moveBtn);
                RegisterFocusTarget(moveBtn, MoveCheckedToCurrentFolder);
            }

            var fillPartyBtn = new Button(FillPartyFromChecked) { text = _copy.Ui("ui.box.fill_party") };
            fillPartyBtn.AddToClassList("btn");
            fillPartyBtn.AddToClassList("btn-accent");
            fillPartyBtn.AddToClassList("box-tool-btn");
            _batchBar.Add(fillPartyBtn);
            RegisterFocusTarget(fillPartyBtn, FillPartyFromChecked);

            Action selectAllVisible = () =>
            {
                for (int i = 0; i < _visibleItems.Count; i++)
                {
                    _checkedIds.Add(_visibleItems[i].Creature.InstanceId);
                }
                RefreshQueryAndViews();
            };
            var selectVisibleBtn = new Button(selectAllVisible) { text = _copy.Ui("ui.box.select_page") };
            selectVisibleBtn.AddToClassList("btn");
            selectVisibleBtn.AddToClassList("box-tool-btn");
            _batchBar.Add(selectVisibleBtn);
            RegisterFocusTarget(selectVisibleBtn, selectAllVisible);

            Action clearChecked = () =>
            {
                _checkedIds.Clear();
                RefreshQueryAndViews();
            };
            var clearBtn = new Button(clearChecked) { text = _copy.Ui("ui.box.clear_selection") };
            clearBtn.AddToClassList("btn");
            clearBtn.AddToClassList("box-tool-btn");
            _batchBar.Add(clearBtn);
            RegisterFocusTarget(clearBtn, clearChecked);
        }

        private void RebuildContentPane(LobbySave save)
        {
            _contentScroll.Clear();

            IReadOnlyList<BoxFolder> subfolders = _smartFolder == BoxSmartFolder.None
                ? save.CreatureBox.ChildrenOf(_currentFolderId)
                : Array.Empty<BoxFolder>();

            if (_viewMode == ViewMode.Icons)
            {
                var grid = new VisualElement();
                grid.AddToClassList("box-icon-grid");

                for (int i = 0; i < subfolders.Count; i++)
                {
                    BoxFolder f = subfolders[i];
                    int count = save.CreatureBox.CountInFolder(f.Id, save.Owned, includeSubfolders: true);
                    Action onOpen = () => SelectFolder(f.Id);
                    var tile = new Button(onOpen);
                    tile.AddToClassList("box-folder-tile");
                    Image folderIcon = UiProceduralArt.CreateIcon(UiProceduralArt.Icon(UiIconKind.Folder), 28f);
                    folderIcon.style.marginRight = 0f;
                    var nameLbl = new Label($"{f.Name}\n({count})");
                    nameLbl.AddToClassList("box-folder-tile-name");
                    tile.Add(folderIcon);
                    tile.Add(nameLbl);
                    grid.Add(tile);
                    RegisterFocusTarget(tile, onOpen, _contentScroll);
                }

                for (int i = 0; i < _visibleItems.Count; i++)
                {
                    grid.Add(BuildCreatureIconTile(_visibleItems[i]));
                }

                _contentScroll.Add(grid);
            }
            else
            {
                if (subfolders.Count > 0)
                {
                    for (int i = 0; i < subfolders.Count; i++)
                    {
                        BoxFolder f = subfolders[i];
                        int count = save.CreatureBox.CountInFolder(f.Id, save.Owned, includeSubfolders: true);
                        Action onOpen = () => SelectFolder(f.Id);
                        var folderRow = new Button(onOpen);
                        folderRow.AddToClassList("box-list-row");
                        folderRow.AddToClassList("body-text");
                        SetButtonIconAndLabel(folderRow, $"{f.Name}   ({count})", UiIconKind.Folder, 16f);
                        _contentScroll.Add(folderRow);
                        RegisterFocusTarget(folderRow, onOpen, _contentScroll);
                    }
                }

                var header = new VisualElement();
                header.AddToClassList("box-list-header");
                AddHeaderCell(header, "✓", "box-col-check");
                AddHeaderCell(header, _copy.Ui("ui.box.col_name"), "box-col-name");
                AddHeaderCell(header, _copy.Ui("ui.box.col_folder"), "box-col-folder");
                AddHeaderCell(header, _copy.Ui("ui.box.col_role"), "box-col-role");
                AddHeaderCell(header, _copy.Ui("ui.box.col_lv"), "box-col-lv");
                AddHeaderCell(header, _copy.Ui("ui.box.col_elem"), "box-col-elem");
                AddHeaderCell(header, _copy.Ui("ui.box.col_vessel"), "box-col-vessel");
                AddHeaderCell(header, _copy.Ui("ui.box.col_stats"), "box-col-stats");
                _contentScroll.Add(header);

                for (int i = 0; i < _visibleItems.Count; i++)
                {
                    _contentScroll.Add(BuildCreatureListRow(_visibleItems[i]));
                }
            }

            if (subfolders.Count == 0 && _visibleItems.Count == 0)
            {
                var emptyLbl = new Label(_copy.Ui("ui.journal.empty"));
                emptyLbl.AddToClassList("muted-text");
                _contentScroll.Add(emptyLbl);
            }
        }

        private VisualElement BuildCreatureIconTile(in CreatureBoxItem item)
        {
            int id = item.Creature.InstanceId;
            var tile = new VisualElement();
            tile.AddToClassList("box-creature-tile");
            if (item.Creature.HasAffix) tile.AddToClassList("box-item-affixed");
            if (id == _selectedCreatureId) tile.AddToClassList("box-item-selected");
            if (item.PartySlot >= 0) tile.AddToClassList("box-item-party");
            else if (item.AssignedMainId > 0) tile.AddToClassList("box-item-sub");

            var top = new VisualElement();
            top.AddToClassList("box-tile-top");

            bool isChecked = _checkedIds.Contains(id);
            var chkBtn = new Button(() => ToggleChecked(id)) { text = isChecked ? "✓" : " " };
            chkBtn.AddToClassList("btn");
            chkBtn.AddToClassList("box-check-btn");
            if (isChecked) chkBtn.AddToClassList("box-check-on");
            top.Add(chkBtn);

            string roleTag = item.PartySlot >= 0
                ? _copy.Ui("ui.box.role_main").Replace("{slot}", (item.PartySlot + 1).ToString())
                : item.AssignedMainId > 0
                    ? _copy.Ui("ui.box.role_sub").Replace("{id}", item.AssignedMainId.ToString())
                    : $"#{id}";
            var roleLbl = new Label(roleTag);
            roleLbl.AddToClassList("box-tile-meta");
            top.Add(roleLbl);
            tile.Add(top);

            var thumb = new VisualElement();
            thumb.AddToClassList("box-tile-thumb");
            thumb.style.borderTopColor = UiProceduralArt.ElementAccentColor(item.PrimaryElement);
            Texture2D portrait = _services.Portraits?.FindCreature(item.LineId, item.Stage);
            if (portrait == null && _services.Database != null &&
                _services.Database.TryGet(item.Creature.SpeciesId, out CreatureDef tileDef))
            {
                portrait = _services.Thumbnails?.GetCreature(tileDef);
            }
            if (portrait != null)
            {
                var img = new Image { image = portrait, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
                img.style.width = 52f;
                img.style.height = 52f;
                thumb.Add(img);
            }
            else
            {
                string elemChar = _copy.Element(item.PrimaryElement.ToString());
                var emblem = new Label(elemChar.Length > 0 ? elemChar.Substring(0, 1) : "?");
                emblem.AddToClassList("box-tile-emblem");
                thumb.Add(emblem);
            }
            tile.Add(thumb);

            var badgeRow = new VisualElement();
            badgeRow.AddToClassList("box-tile-badges");
            badgeRow.Add(UiProceduralArt.CreateIcon(UiProceduralArt.ElementBadge(item.PrimaryElement), 16f));
            badgeRow.Add(UiProceduralArt.CreateIcon(UiProceduralArt.VesselIcon(item.Creature.Vessel), 15f));
            if (item.Creature.HasAffix)
            {
                badgeRow.Add(UiProceduralArt.CreateIcon(UiProceduralArt.Icon(UiIconKind.Star), 14f));
                var starLbl = new Label(item.Creature.Affix.Tier.ToString());
                starLbl.AddToClassList("box-tile-meta");
                badgeRow.Add(starLbl);
            }
            tile.Add(badgeRow);

            var nameLbl = new Label(item.DisplayName);
            nameLbl.AddToClassList("box-tile-name");
            tile.Add(nameLbl);

            var metaLbl = new Label($"LV{item.Level} · {_copy.Element(item.PrimaryElement.ToString())}");
            metaLbl.AddToClassList("box-tile-meta");
            tile.Add(metaLbl);

            Action onSelect = () =>
            {
                _selectedCreatureId = id;
                RefreshQueryAndViews();
            };
            tile.RegisterCallback<ClickEvent>(_ => onSelect());
            RegisterFocusTarget(tile, onSelect, _contentScroll);

            return tile;
        }

        private VisualElement BuildCreatureListRow(in CreatureBoxItem item)
        {
            int id = item.Creature.InstanceId;
            var row = new VisualElement();
            row.AddToClassList("box-list-row");
            if (item.Creature.HasAffix) row.AddToClassList("box-item-affixed");
            if (id == _selectedCreatureId) row.AddToClassList("box-item-selected");
            if (item.PartySlot >= 0) row.AddToClassList("box-item-party");
            else if (item.AssignedMainId > 0) row.AddToClassList("box-item-sub");

            bool isChecked = _checkedIds.Contains(id);
            var chkWrap = new VisualElement();
            chkWrap.AddToClassList("box-col-check");
            var chkBtn = new Button(() => ToggleChecked(id)) { text = isChecked ? "✓" : " " };
            chkBtn.AddToClassList("btn");
            chkBtn.AddToClassList("box-check-btn");
            if (isChecked) chkBtn.AddToClassList("box-check-on");
            chkWrap.Add(chkBtn);
            row.Add(chkWrap);

            var nameCell = new VisualElement();
            nameCell.AddToClassList("box-col-name");
            if (item.Creature.HasAffix)
            {
                nameCell.Add(UiProceduralArt.CreateIcon(UiProceduralArt.Icon(UiIconKind.Star), 14f));
            }
            var nameLbl = new Label(item.Creature.HasAffix
                ? $"{item.DisplayName} ★{item.Creature.Affix.Tier} (#{id})"
                : $"{item.DisplayName} (#{id})");
            nameLbl.AddToClassList("body-text");
            nameCell.Add(nameLbl);
            row.Add(nameCell);

            AddRowCell(row, item.FolderPath, "box-col-folder");
            string roleText = item.PartySlot >= 0
                ? _copy.Ui("ui.box.role_main").Replace("{slot}", (item.PartySlot + 1).ToString())
                : item.AssignedMainId > 0
                    ? _copy.Ui("ui.box.role_sub").Replace("{id}", item.AssignedMainId.ToString())
                    : _copy.Ui("ui.box.role_idle");
            AddRowCell(row, roleText, "box-col-role");
            AddRowCell(row, "LV" + item.Level, "box-col-lv");

            var elemCell = new VisualElement();
            elemCell.AddToClassList("box-col-elem");
            elemCell.Add(UiProceduralArt.CreateIcon(UiProceduralArt.ElementBadge(item.PrimaryElement), 15f));
            elemCell.Add(new Label(_copy.Element(item.PrimaryElement.ToString())));
            row.Add(elemCell);

            var vesselCell = new VisualElement();
            vesselCell.AddToClassList("box-col-vessel");
            vesselCell.Add(UiProceduralArt.CreateIcon(UiProceduralArt.VesselIcon(item.Creature.Vessel), 15f));
            vesselCell.Add(new Label(ShortVesselLabel(item.Creature.Vessel)));
            row.Add(vesselCell);

            AddRowCell(row, item.StatTotal.ToString(), "box-col-stats");

            Action onSelect = () =>
            {
                _selectedCreatureId = id;
                RefreshQueryAndViews();
            };
            row.RegisterCallback<ClickEvent>(_ => onSelect());
            RegisterFocusTarget(row, onSelect, _contentScroll);

            return row;
        }

        private static void AddHeaderCell(VisualElement parent, string text, string cls)
        {
            var lbl = new Label(text);
            lbl.AddToClassList(cls);
            parent.Add(lbl);
        }

        private static void AddRowCell(VisualElement parent, string text, string cls)
        {
            var lbl = new Label(text);
            lbl.AddToClassList(cls);
            parent.Add(lbl);
        }

        private void RebuildInspector(LobbySave save)
        {
            _inspectorScroll.Clear();

            // Persistent 6-slot active party bar (slots #1-#4 battle pool, #5-#6 bench; carried cap 6*(1+unlocked))
            int unlockedSubs = _services.UnlockedPartnerSlots();
            int carriedCap = FieldCarriedRoster.CapacityFor(unlockedSubs);
            int carriedCount = FieldCarriedRoster.FromLoadout(save, unlockedSubs).Count;
            var partyHead = new Label(_copy.Ui("ui.box.carried_count")
                .Replace("{team}", _copy.Ui("ui.lobby.team"))
                .Replace("{party}", save.Party.Count.ToString())
                .Replace("{maxParty}", LobbySave.MaxParty.ToString())
                .Replace("{carried}", carriedCount.ToString())
                .Replace("{cap}", carriedCap.ToString()));
            partyHead.AddToClassList("heading-lg");
            _inspectorScroll.Add(partyHead);

            var partyGrid = new VisualElement();
            partyGrid.AddToClassList("box-party-grid");
            for (int i = 0; i < save.Party.Count; i++)
            {
                int slotIdx = i;
                int memberId = save.Party[i];
                OwnedCreature member = save.Get(memberId);
                int subCount = CountSubsForMain(save, memberId);
                int lv = _services.Progression.LevelOf(member.Exp);

                var slotCard = new VisualElement();
                slotCard.AddToClassList("box-party-slot");
                if (memberId == _focusedMainId) slotCard.AddToClassList("box-party-slot-active");

                string slotTag = i < FieldCarriedRoster.MaxBattleMains
                    ? _copy.Ui("ui.field.slot_battle").Replace("{n}", (i + 1).ToString())
                    : _copy.Ui("ui.field.slot_bench").Replace("{n}", (i + 1).ToString());
                var title = new Label($"{slotTag} {_copy.Name(member.SpeciesId)} LV{lv} ({subCount})");
                title.AddToClassList("body-text");
                slotCard.Add(title);

                var actions = new VisualElement();
                actions.AddToClassList("box-toolbar-row");

                Action onFocusMain = () =>
                {
                    _focusedMainId = memberId;
                    _selectedCreatureId = memberId;
                    RefreshQueryAndViews();
                };
                var focusBtn = new Button(onFocusMain) { text = _copy.Ui("ui.box.select_btn") };
                focusBtn.AddToClassList("btn");
                focusBtn.AddToClassList("box-mini-btn");
                actions.Add(focusBtn);
                RegisterFocusTarget(focusBtn, onFocusMain, _inspectorScroll);

                Action onMoveLeft = () => MovePartySlot(slotIdx, -1);
                var upBtn = new Button(onMoveLeft) { text = "◀" };
                upBtn.AddToClassList("btn");
                upBtn.AddToClassList("box-mini-btn");
                upBtn.SetEnabled(slotIdx > 0);
                actions.Add(upBtn);
                if (slotIdx > 0) RegisterFocusTarget(upBtn, onMoveLeft, _inspectorScroll);

                Action onMoveRight = () => MovePartySlot(slotIdx, 1);
                var downBtn = new Button(onMoveRight) { text = "▶" };
                downBtn.AddToClassList("btn");
                downBtn.AddToClassList("box-mini-btn");
                downBtn.SetEnabled(slotIdx + 1 < save.Party.Count);
                actions.Add(downBtn);
                if (slotIdx + 1 < save.Party.Count) RegisterFocusTarget(downBtn, onMoveRight, _inspectorScroll);

                Action onRemove = () => RemoveFromParty(memberId);
                var remBtn = new Button(onRemove) { text = "×" };
                remBtn.AddToClassList("btn");
                remBtn.AddToClassList("btn-danger");
                remBtn.AddToClassList("box-mini-btn");
                remBtn.SetEnabled(save.Party.Count > 1);
                actions.Add(remBtn);
                if (save.Party.Count > 1) RegisterFocusTarget(remBtn, onRemove, _inspectorScroll);

                slotCard.Add(actions);
                partyGrid.Add(slotCard);
            }
            _inspectorScroll.Add(partyGrid);

            // Inspector sub-tabs
            var tabRow = new VisualElement();
            tabRow.AddToClassList("box-inspector-tabs");
            AddInspectorTabButton(tabRow, InspectorTab.Creature, _copy.Ui("ui.box.inspector.tab_creature"));
            AddInspectorTabButton(tabRow, InspectorTab.Gear, _copy.Ui("ui.box.inspector.tab_gear"));
            AddInspectorTabButton(tabRow, InspectorTab.Presets, _copy.Ui("ui.box.inspector.tab_presets"));
            _inspectorScroll.Add(tabRow);

            switch (_inspectorTab)
            {
                case InspectorTab.Creature:
                    BuildCreatureInspectorTab(save);
                    break;
                case InspectorTab.Gear:
                    BuildGearInspectorTab(save);
                    break;
                case InspectorTab.Presets:
                    BuildPresetsInspectorTab(save);
                    break;
            }
        }

        private void AddInspectorTabButton(VisualElement row, InspectorTab tab, string label)
        {
            Action onClick = () =>
            {
                _inspectorTab = tab;
                RefreshQueryAndViews();
            };
            var btn = new Button(onClick) { text = label };
            btn.AddToClassList("btn");
            btn.AddToClassList("box-tool-btn");
            SetActiveClass(btn, "box-chip-active", _inspectorTab == tab);
            row.Add(btn);
            RegisterFocusTarget(btn, onClick, _inspectorScroll);
        }

        private void BuildCreatureInspectorTab(LobbySave save)
        {
            // Focused main's assigned sub-partners
            if (_focusedMainId > 0 && ContainsId(save.Party, _focusedMainId))
            {
                OwnedCreature main = save.Get(_focusedMainId);
                int unlockedSubs = _services.UnlockedPartnerSlots();
                int subCount = CountSubsForMain(save, _focusedMainId);
                var subHead = new Label(_copy.Ui("ui.box.main_subs_heading")
                    .Replace("{name}", _copy.Name(main.SpeciesId))
                    .Replace("{count}", subCount.ToString())
                    .Replace("{max}", unlockedSubs.ToString()));
                subHead.AddToClassList("heading-lg");
                _inspectorScroll.Add(subHead);

                for (int i = 0; i < save.Partners.Count; i++)
                {
                    PartnerPair pair = save.Partners[i];
                    if (pair.MainInstanceId != _focusedMainId) continue;
                    OwnedCreature sub = save.Get(pair.SubInstanceId);
                    var subCard = new VisualElement();
                    subCard.AddToClassList("card");
                    var lbl = new Label($"#{sub.InstanceId} {_copy.Name(sub.SpeciesId)} LV{_services.Progression.LevelOf(sub.Exp)} · {ProvisionSummary(sub)}");
                    lbl.AddToClassList("body-text");
                    subCard.Add(lbl);
                    Action onUnassign = () => UnassignSub(sub.InstanceId);
                    var unassignBtn = new Button(onUnassign) { text = _copy.Ui("ui.partner.remove") };
                    unassignBtn.AddToClassList("btn");
                    unassignBtn.AddToClassList("box-mini-btn");
                    subCard.Add(unassignBtn);
                    RegisterFocusTarget(unassignBtn, onUnassign, _inspectorScroll);
                    _inspectorScroll.Add(subCard);
                }
            }

            if (_selectedCreatureId <= 0 || !ContainsOwned(save, _selectedCreatureId))
            {
                return;
            }

            OwnedCreature sel = save.Get(_selectedCreatureId);
            int selLv = _services.Progression.LevelOf(sel.Exp);
            _services.Database.TryGet(sel.SpeciesId, out CreatureDef def);

            var card = new VisualElement();
            card.AddToClassList("card-accent");

            var hdr = new VisualElement();
            hdr.AddToClassList("box-detail-header");
            var portraitBox = new VisualElement();
            portraitBox.AddToClassList("box-detail-portrait");
            if (def != null && def.Mastery.Count > 0)
            {
                portraitBox.style.borderTopColor = UiProceduralArt.ElementAccentColor(def.Mastery[0].Element);
            }
            Texture2D tex = def != null ? _services.Thumbnails?.GetCreature(def) : null;
            if (tex != null)
            {
                var img = new Image { image = tex, scaleMode = ScaleMode.ScaleToFit };
                img.style.width = 64f;
                img.style.height = 64f;
                portraitBox.Add(img);
            }
            else
            {
                var emblem = new Label("#" + sel.InstanceId);
                emblem.AddToClassList("box-tile-emblem");
                portraitBox.Add(emblem);
            }
            hdr.Add(portraitBox);

            var titleCol = new VisualElement();
            var nameLbl = new Label($"{_copy.Name(sel.SpeciesId)}  #{sel.InstanceId}");
            nameLbl.AddToClassList("heading-lg");
            titleCol.Add(nameLbl);
            string pathText = save.CreatureBox.FormatPath(save.CreatureBox.FolderOf(sel.InstanceId), _copy.Ui("ui.box.folder.root"));
            var subInfo = new Label($"LV{selLv} · {(def != null ? StageLabel(def.Stage) : "")} · {VesselLabel(sel.Vessel)}\n{_copy.Ui("ui.box.col_folder")}: {pathText}");
            subInfo.AddToClassList("muted-text");
            titleCol.Add(subInfo);
            hdr.Add(titleCol);
            card.Add(hdr);

            if (def != null)
            {
                var sb = new StringBuilder();
                sb.Append(_copy.Ui("ui.box.elem_prefix"));
                for (int i = 0; i < def.Mastery.Count; i++)
                {
                    if (i > 0) sb.Append(" / ");
                    sb.Append(_copy.Element(def.Mastery[i].Element.ToString())).Append(' ').Append(def.Mastery[i].Value);
                }
                CreatureStats scaled = def.Stats.AtLevel(selLv);
                sb.Append('\n').Append(_copy.Ui("ui.box.stats_summary")
                    .Replace("{hp}", scaled.Hp.ToString())
                    .Replace("{spd}", scaled.Speed.ToString())
                    .Replace("{yinAtk}", scaled.YinAtk.ToString())
                    .Replace("{yinDef}", scaled.YinDef.ToString())
                    .Replace("{yangAtk}", scaled.YangAtk.ToString())
                    .Replace("{yangDef}", scaled.YangDef.ToString())
                    .Replace("{total}", def.Stats.Total.ToString()));
                if (def.SignatureMove != null) sb.Append($"\n{_copy.Ui("ui.quests.kind_move")}: {_copy.Name(def.SignatureMove.Id)}");
                if (def.Trait != null) sb.Append($" · {_copy.Ui("ui.quests.kind_trait")}: {_copy.Name(def.Trait.Id)}");
                if (def.FieldUtility != FieldUtility.None) sb.Append($"\n{_copy.Ui("ui.journal.tab.Skills")}: {_copy.Ui("utility." + def.FieldUtility)}");
                if (sel.HasAffix) sb.Append($"\n{CraftJournal.FormatCreatureAffix(_copy, sel.Affix)}");
                var statsLbl = new Label(sb.ToString());
                statsLbl.AddToClassList("body-text");
                card.Add(statsLbl);
            }

            // Manual party / partner / evolution actions
            var actRow = new VisualElement();
            actRow.AddToClassList("box-toolbar-row");
            actRow.style.marginTop = 6f;

            bool inParty = ContainsId(save.Party, sel.InstanceId);
            int assignedMain = AssignedMainOf(save, sel.InstanceId);

            if (!inParty)
            {
                Action onAddParty = () => AddToParty(sel.InstanceId);
                var addPartyBtn = new Button(onAddParty) { text = _copy.Ui("ui.lobby.add_to_party") };
                addPartyBtn.AddToClassList("btn");
                addPartyBtn.AddToClassList("btn-primary");
                addPartyBtn.AddToClassList("box-tool-btn");
                bool canAdd = assignedMain == 0 && save.Party.Count < LobbySave.MaxParty;
                addPartyBtn.SetEnabled(canAdd);
                actRow.Add(addPartyBtn);
                if (canAdd) RegisterFocusTarget(addPartyBtn, onAddParty, _inspectorScroll);

                if (_focusedMainId > 0 && ContainsId(save.Party, _focusedMainId))
                {
                    Action onSwap = () => SwapIntoFocusedPartySlot(sel.InstanceId);
                    var swapBtn = new Button(onSwap)
                    { text = _copy.Ui("ui.box.swap_main").Replace("{slot}", (IndexOfId(save.Party, _focusedMainId) + 1).ToString()) };
                    swapBtn.AddToClassList("btn");
                    swapBtn.AddToClassList("box-tool-btn");
                    swapBtn.SetEnabled(assignedMain == 0);
                    actRow.Add(swapBtn);
                    if (assignedMain == 0) RegisterFocusTarget(swapBtn, onSwap, _inspectorScroll);

                    PartnerResult partnerCheck = CheckPartnerEligibility(save, _focusedMainId, sel);
                    Action onAssignSub = () => AssignAsSub(_focusedMainId, sel.InstanceId);
                    var assignSubBtn = new Button(onAssignSub)
                    { text = _copy.Ui("ui.box.assign_sub").Replace("{slot}", (IndexOfId(save.Party, _focusedMainId) + 1).ToString()) };
                    assignSubBtn.AddToClassList("btn");
                    assignSubBtn.AddToClassList("btn-primary");
                    assignSubBtn.AddToClassList("box-tool-btn");
                    assignSubBtn.SetEnabled(partnerCheck == PartnerResult.Ok);
                    actRow.Add(assignSubBtn);
                    if (partnerCheck == PartnerResult.Ok) RegisterFocusTarget(assignSubBtn, onAssignSub, _inspectorScroll);

                    if (partnerCheck != PartnerResult.Ok)
                    {
                        var reasonLbl = new Label(_copy.Ui("ui.box.cannot_sub") + _copy.Ui("ui.partner.reason." + partnerCheck));
                        reasonLbl.AddToClassList("muted-text");
                        card.Add(reasonLbl);
                    }
                }
            }
            else
            {
                Action onRemParty = () => RemoveFromParty(sel.InstanceId);
                var remBtn = new Button(onRemParty) { text = _copy.Ui("ui.lobby.remove_from_party") };
                remBtn.AddToClassList("btn");
                remBtn.AddToClassList("btn-danger");
                remBtn.AddToClassList("box-tool-btn");
                remBtn.SetEnabled(save.Party.Count > 1);
                actRow.Add(remBtn);
                if (save.Party.Count > 1) RegisterFocusTarget(remBtn, onRemParty, _inspectorScroll);
            }

            if (assignedMain > 0)
            {
                Action onUnsub = () => UnassignSub(sel.InstanceId);
                var unsubBtn = new Button(onUnsub) { text = _copy.Ui("ui.partner.remove") };
                unsubBtn.AddToClassList("btn");
                unsubBtn.AddToClassList("box-tool-btn");
                actRow.Add(unsubBtn);
                RegisterFocusTarget(unsubBtn, onUnsub, _inspectorScroll);
            }

            if (def != null && def.EvolvesTo != null)
            {
                IReadOnlyList<EvolutionPartnerWarning> evoWarnings = BuildEvolutionWarnings(save, sel.InstanceId, def.EvolvesTo.Id);
                if (evoWarnings.Count > 0)
                {
                    var warnText = new StringBuilder();
                    for (int wi = 0; wi < evoWarnings.Count; wi++)
                    {
                        EvolutionPartnerWarning w = evoWarnings[wi];
                        if (wi > 0) warnText.Append('\n');
                        int peerId = w.IsEvolvingSub ? w.MainInstanceId : w.SubInstanceId;
                        string peerName = _copy.Name(save.Get(peerId).SpeciesId);
                        if (w.BreaksStageLimit && w.BreaksRelation)
                        {
                            warnText.Append(w.IsEvolvingSub
                                ? $"⚠ 進化後將超過主力「{peerName}」階段並失去關係連線（將失效）"
                                : $"⚠ 進化後副手「{peerName}」將超過階段並失去關係連線（將失效）");
                        }
                        else if (w.BreaksStageLimit)
                        {
                            warnText.Append($"⚠ 進化後將超過主力「{peerName}」階段（將失效）");
                        }
                        else
                        {
                            warnText.Append($"⚠ 進化後與「{peerName}」失去關係連線（將失效）");
                        }
                    }

                    var warnLbl = new Label(warnText.ToString());
                    warnLbl.AddToClassList("muted-text");
                    warnLbl.style.color = new Color(1f, 0.72f, 0.28f);
                    warnLbl.style.unityFontStyleAndWeight = FontStyle.Bold;
                    card.Add(warnLbl);
                }

                Action onEvolve = () => TryEvolveSelected(sel);
                var evolveBtn = new Button(onEvolve) { text = _copy.Ui("ui.lobby.evolve") };
                evolveBtn.AddToClassList("btn");
                evolveBtn.AddToClassList("btn-accent");
                evolveBtn.AddToClassList("box-tool-btn");
                actRow.Add(evolveBtn);
                RegisterFocusTarget(evolveBtn, onEvolve, _inspectorScroll);
            }

            card.Add(actRow);

            // Folder quick-move targets
            var moveHead = new Label(_copy.Ui("ui.box.move_to_folder"));
            moveHead.AddToClassList("box-sidebar-heading");
            card.Add(moveHead);

            var moveRow = new VisualElement();
            moveRow.AddToClassList("box-toolbar-row");
            AddFolderMoveButton(moveRow, sel.InstanceId, BoxFolder.RootId, _copy.Ui("ui.box.folder.root"),
                save.CreatureBox.FolderOf(sel.InstanceId));
            IReadOnlyList<BoxFolder> folders = save.CreatureBox.Folders;
            for (int i = 0; i < folders.Count; i++)
            {
                BoxFolder f = folders[i];
                AddFolderMoveButton(moveRow, sel.InstanceId, f.Id, f.Name, save.CreatureBox.FolderOf(sel.InstanceId));
            }
            card.Add(moveRow);

            _inspectorScroll.Add(card);
        }

        private void AddFolderMoveButton(VisualElement row, int creatureId, int folderId, string label, int currentFolderId)
        {
            Action onMove = () => MoveSingleCreature(creatureId, folderId);
            var btn = new Button(onMove) { text = label };
            btn.AddToClassList("btn");
            btn.AddToClassList("box-mini-btn");
            if (currentFolderId == folderId)
            {
                btn.AddToClassList("box-chip-active");
                btn.SetEnabled(false);
            }
            else
            {
                RegisterFocusTarget(btn, onMove, _inspectorScroll);
            }
            row.Add(btn);
        }

        private void BuildGearInspectorTab(LobbySave save)
        {
            CraftCatalog catalog = _services.CraftCatalog;
            EquipmentModifiers mods = EquipmentRules.Collect(
                0, save.Equipment.Snapshot(), catalog, EquipmentRules.PlayerGrips, _services.Balance.Grips);

            var summaryCard = new VisualElement();
            summaryCard.AddToClassList("card-accent");
            string summary = _copy.Ui("ui.craft.player_stats")
                .Replace("{hp}", mods.PlayerHpPercent.ToString("+0;-0;0"))
                .Replace("{speed}", mods.PlayerSpeedPercent.ToString("+0;-0;0"))
                .Replace("{roll}", mods.PlayerRollPercent.ToString("+0;-0;0"));
            var sumLbl = new Label(summary);
            sumLbl.AddToClassList("body-text");
            summaryCard.Add(sumLbl);

            var gearActRow = new VisualElement();
            gearActRow.AddToClassList("box-toolbar-row");
            Action onRandGear = () => ApplyAutoLoadout(PlayerAutoLoadoutOptions.EquipmentOnly, false);
            var randGear = new Button(onRandGear)
            { text = _copy.Ui("ui.box.random.gear_only") };
            randGear.AddToClassList("btn");
            randGear.AddToClassList("btn-primary");
            randGear.AddToClassList("box-mini-btn");
            gearActRow.Add(randGear);
            RegisterFocusTarget(randGear, onRandGear, _inspectorScroll);

            var unequipAll = new Button(UnequipAllPlayerGear) { text = _copy.Ui("ui.box.unequip_all") };
            unequipAll.AddToClassList("btn");
            unequipAll.AddToClassList("btn-danger");
            unequipAll.AddToClassList("box-mini-btn");
            gearActRow.Add(unequipAll);
            RegisterFocusTarget(unequipAll, UnequipAllPlayerGear, _inspectorScroll);
            summaryCard.Add(gearActRow);
            _inspectorScroll.Add(summaryCard);

            // 7 equipment slots
            foreach (string slot in EquipmentSlots.All)
            {
                var slotCard = new VisualElement();
                slotCard.AddToClassList("card");
                bool has = save.Equipment.TryGetEntry(0, slot, out EquippedItem equipped);
                string itemLabel = has ? _copy.Ui(equipped.Item) : _copy.Ui("ui.paperdoll.empty_slot");
                var row = new VisualElement();
                row.AddToClassList("box-toolbar-row");

                var lbl = new Label($"{_copy.Ui("ui.craft.slot." + slot)}：{itemLabel}");
                lbl.AddToClassList("body-text");
                lbl.style.flexGrow = 1f;
                row.Add(lbl);

                if (has)
                {
                    string capturedSlot = slot;
                    Action onUnequip = () => UnequipSlot(capturedSlot);
                    var uBtn = new Button(onUnequip) { text = _copy.Ui("ui.craft.unequip") };
                    uBtn.AddToClassList("btn");
                    uBtn.AddToClassList("box-mini-btn");
                    row.Add(uBtn);
                    RegisterFocusTarget(uBtn, onUnequip, _inspectorScroll);
                }
                slotCard.Add(row);
                _inspectorScroll.Add(slotCard);
            }

            // Slot filter for stock
            var stockHead = new Label(_copy.Ui("ui.paperdoll.available_gear"));
            stockHead.AddToClassList("heading-lg");
            _inspectorScroll.Add(stockHead);

            var slotFilterRow = new VisualElement();
            slotFilterRow.AddToClassList("box-toolbar-row");
            Action onAllSlots = () => { _equipSlotFilter = string.Empty; RefreshQueryAndViews(); };
            var allSlotBtn = new Button(onAllSlots)
            { text = _copy.Ui("ui.box.all_option") };
            allSlotBtn.AddToClassList("btn");
            allSlotBtn.AddToClassList("box-mini-btn");
            SetActiveClass(allSlotBtn, "box-chip-active", string.IsNullOrEmpty(_equipSlotFilter));
            slotFilterRow.Add(allSlotBtn);
            RegisterFocusTarget(allSlotBtn, onAllSlots, _inspectorScroll);
            foreach (string slot in EquipmentSlots.All)
            {
                string captured = slot;
                Action onFilterSlot = () => { _equipSlotFilter = captured; RefreshQueryAndViews(); };
                var sb = new Button(onFilterSlot)
                { text = _copy.Ui("ui.craft.slot." + slot) };
                sb.AddToClassList("btn");
                sb.AddToClassList("box-mini-btn");
                SetActiveClass(sb, "box-chip-active", _equipSlotFilter == slot);
                slotFilterRow.Add(sb);
                RegisterFocusTarget(sb, onFilterSlot, _inspectorScroll);
            }
            _inspectorScroll.Add(slotFilterRow);

            bool any = false;
            foreach (CraftItem item in catalog.Items)
            {
                if (item.Equipment == null || !item.Equipment.Allows(0) || save.CraftStock.Count(item.Id) <= 0)
                {
                    continue;
                }
                if (!string.IsNullOrEmpty(_equipSlotFilter) && !item.Equipment.Fits(_equipSlotFilter))
                {
                    continue;
                }

                any = true;
                int total = save.CraftStock.Count(item.Id);
                _copyPick.TryGetValue(item.Id, out int pick);
                pick = Mathf.Clamp(pick, 0, total - 1);
                _copyPick[item.Id] = pick;

                var itemCard = new VisualElement();
                itemCard.AddToClassList("card");
                var title = new Label($"[{_copy.Ui("ui.craft.kind." + item.Equipment.Kind)}] {_copy.Ui(item.Id)} ×{total}");
                title.AddToClassList("body-text");
                itemCard.Add(title);

                var actRow = new VisualElement();
                actRow.AddToClassList("box-toolbar-row");
                if (total > 1)
                {
                    string itemId = item.Id;
                    var prev = new Button(() => { _copyPick[itemId] = (pick + total - 1) % total; RefreshQueryAndViews(); }) { text = "◀" };
                    prev.AddToClassList("btn");
                    prev.AddToClassList("box-mini-btn");
                    actRow.Add(prev);
                    var pickLbl = new Label($"{pick + 1}/{total}");
                    pickLbl.AddToClassList("muted-text");
                    pickLbl.style.marginRight = 4f;
                    actRow.Add(pickLbl);
                    var next = new Button(() => { _copyPick[itemId] = (pick + 1) % total; RefreshQueryAndViews(); }) { text = "▶" };
                    next.AddToClassList("btn");
                    next.AddToClassList("box-mini-btn");
                    actRow.Add(next);
                }

                foreach (string slot in EquipmentSlots.All)
                {
                    if (!item.Equipment.Fits(slot)) continue;
                    string itemId = item.Id;
                    string targetSlot = slot;
                    int copyIdx = pick;
                    Action onEquip = () => EquipItem(itemId, targetSlot, copyIdx);
                    var eqBtn = new Button(onEquip)
                    { text = _copy.Ui("ui.craft.equip_to").Replace("{slot}", _copy.Ui("ui.craft.slot." + slot)) };
                    eqBtn.AddToClassList("btn");
                    eqBtn.AddToClassList("btn-primary");
                    eqBtn.AddToClassList("box-mini-btn");
                    actRow.Add(eqBtn);
                    RegisterFocusTarget(eqBtn, onEquip, _inspectorScroll);
                }

                itemCard.Add(actRow);
                _inspectorScroll.Add(itemCard);
            }

            if (!any)
            {
                var noneLbl = new Label(_copy.Ui("ui.paperdoll.none_available"));
                noneLbl.AddToClassList("muted-text");
                _inspectorScroll.Add(noneLbl);
            }
        }

        private void BuildPresetsInspectorTab(LobbySave save)
        {
            var head = new Label(_copy.Ui("ui.preset.title"));
            head.AddToClassList("heading-lg");
            _inspectorScroll.Add(head);

            for (int slot = 0; slot < LobbySave.MaxPresets; slot++)
            {
                int capturedSlot = slot;
                LoadoutPreset preset = save.GetPreset(slot);
                var card = new VisualElement();
                card.AddToClassList("card");

                if (_presetRenameSlot == slot && preset != null)
                {
                    var tf = new TextField { value = _presetRenameText };
                    tf.AddToClassList("text-input");
                    RegisterEditableField(tf, val =>
                    {
                        string v = val ?? string.Empty;
                        _presetRenameText = v.Length > LoadoutPreset.MaxNameLength ? v.Substring(0, LoadoutPreset.MaxNameLength) : v;
                    });
                    card.Add(tf);

                    var row = new VisualElement();
                    row.AddToClassList("box-toolbar-row");
                    var okBtn = new Button(() =>
                    {
                        if (string.IsNullOrWhiteSpace(_presetRenameText)) return;
                        LobbySave candidate = _services.Save.Clone();
                        candidate.RenamePreset(capturedSlot, _presetRenameText.Trim());
                        CommitAndSetMessage(candidate, string.Empty);
                        _presetRenameSlot = -1;
                        RefreshAll();
                    })
                    { text = _copy.Ui("ui.preset.rename_ok") };
                    okBtn.AddToClassList("btn");
                    okBtn.AddToClassList("btn-primary");
                    okBtn.AddToClassList("box-mini-btn");
                    row.Add(okBtn);

                    var cancelBtn = new Button(() => { _presetRenameSlot = -1; RefreshQueryAndViews(); })
                    { text = _copy.Ui("ui.preset.rename_cancel") };
                    cancelBtn.AddToClassList("btn");
                    cancelBtn.AddToClassList("box-mini-btn");
                    row.Add(cancelBtn);
                    card.Add(row);
                }
                else
                {
                    var lbl = new Label($"{slot + 1}. {(preset != null ? preset.Name : _copy.Ui("ui.preset.empty"))}");
                    lbl.AddToClassList("body-text");
                    card.Add(lbl);

                    var row = new VisualElement();
                    row.AddToClassList("box-toolbar-row");

                    Action onSavePreset = () =>
                    {
                        LobbySave candidate = _services.Save.Clone();
                        string name = preset != null
                            ? preset.Name
                            : _copy.Ui("ui.preset.default_name").Replace("{n}", (capturedSlot + 1).ToString());
                        candidate.SavePreset(capturedSlot, name);
                        CommitAndSetMessage(candidate, string.Empty);
                        RefreshAll();
                    };
                    var saveBtn = new Button(onSavePreset) { text = _copy.Ui("ui.preset.save") };
                    saveBtn.AddToClassList("btn");
                    saveBtn.AddToClassList("btn-primary");
                    saveBtn.AddToClassList("box-mini-btn");
                    row.Add(saveBtn);
                    RegisterFocusTarget(saveBtn, onSavePreset, _inspectorScroll);

                    if (preset != null)
                    {
                        Action onApplyPreset = () =>
                        {
                            LobbySave candidate = _services.Save.Clone();
                            PresetApplyResult res = candidate.TryApplyPreset(capturedSlot, _services.CraftCatalog);
                            if (!res.Applied)
                            {
                                _message = _copy.Ui("ui.preset.failed");
                                RefreshQueryAndViews();
                                return;
                            }

                            string msg = (res.MissingCreatures + res.MissingItems == 0)
                                ? string.Empty
                                : _copy.Ui("ui.preset.applied").Replace("{creatures}", res.MissingCreatures.ToString())
                                    .Replace("{items}", res.MissingItems.ToString());
                            CommitAndSetMessage(candidate, msg);
                            RefreshAll();
                        };
                        var applyBtn = new Button(onApplyPreset) { text = _copy.Ui("ui.preset.apply") };
                        applyBtn.AddToClassList("btn");
                        applyBtn.AddToClassList("btn-accent");
                        applyBtn.AddToClassList("box-mini-btn");
                        row.Add(applyBtn);
                        RegisterFocusTarget(applyBtn, onApplyPreset, _inspectorScroll);

                        Action onRenamePreset = () =>
                        {
                            _presetRenameSlot = capturedSlot;
                            _presetRenameText = preset.Name;
                            RefreshQueryAndViews();
                        };
                        var renameBtn = new Button(onRenamePreset) { text = _copy.Ui("ui.preset.rename") };
                        renameBtn.AddToClassList("btn");
                        renameBtn.AddToClassList("box-mini-btn");
                        row.Add(renameBtn);
                        RegisterFocusTarget(renameBtn, onRenamePreset, _inspectorScroll);

                        Action onClearPreset = () =>
                        {
                            LobbySave candidate = _services.Save.Clone();
                            candidate.ClearPreset(capturedSlot);
                            CommitAndSetMessage(candidate, string.Empty);
                            RefreshAll();
                        };
                        var clearBtn = new Button(onClearPreset) { text = _copy.Ui("ui.preset.clear") };
                        clearBtn.AddToClassList("btn");
                        clearBtn.AddToClassList("btn-danger");
                        clearBtn.AddToClassList("box-mini-btn");
                        row.Add(clearBtn);
                        RegisterFocusTarget(clearBtn, onClearPreset, _inspectorScroll);
                    }

                    card.Add(row);
                }

                _inspectorScroll.Add(card);
            }
        }

        private void SelectFolder(int folderId)
        {
            _smartFolder = BoxSmartFolder.None;
            _currentFolderId = folderId;
            RefreshQueryAndViews();
        }

        private void GoUpFolder()
        {
            if (_smartFolder != BoxSmartFolder.None || _currentFolderId == BoxFolder.RootId)
            {
                return;
            }

            if (_services.Save.CreatureBox.TryGetFolder(_currentFolderId, out BoxFolder folder))
            {
                _currentFolderId = folder.ParentId;
                RefreshQueryAndViews();
            }
        }

        private void CreateFolder()
        {
            LobbySave candidate = _services.Save.Clone();
            int parentId = _smartFolder == BoxSmartFolder.None ? _currentFolderId : BoxFolder.RootId;
            string rawName = string.IsNullOrWhiteSpace(_folderNameInput)
                ? _copy.Ui("ui.box.folder_default").Replace("{id}", candidate.CreatureBox.NextFolderId.ToString())
                : _folderNameInput;
            if (!candidate.CreatureBox.TryCreateFolder(parentId, rawName, out BoxFolder created))
            {
                _message = _copy.Ui("ui.box.folder_create_fail");
                RefreshQueryAndViews();
                return;
            }

            if (CommitAndSetMessage(candidate, _copy.Ui("ui.box.folder_created").Replace("{name}", created.Name)))
            {
                _folderNameInput = string.Empty;
                _folderNameField.SetValueWithoutNotify(string.Empty);
                _smartFolder = BoxSmartFolder.None;
                _currentFolderId = created.Id;
            }
            RefreshAll();
        }

        private void RenameCurrentFolder()
        {
            if (_smartFolder != BoxSmartFolder.None || _currentFolderId == BoxFolder.RootId) return;
            LobbySave candidate = _services.Save.Clone();
            if (!candidate.CreatureBox.TryRenameFolder(_currentFolderId, _folderNameInput))
            {
                _message = _copy.Ui("ui.box.folder_rename_fail");
                RefreshQueryAndViews();
                return;
            }

            if (CommitAndSetMessage(candidate, _copy.Ui("ui.box.folder_renamed")))
            {
                _folderNameInput = string.Empty;
                _folderNameField.SetValueWithoutNotify(string.Empty);
            }
            RefreshAll();
        }

        private void DeleteCurrentFolder()
        {
            if (_smartFolder != BoxSmartFolder.None || _currentFolderId == BoxFolder.RootId) return;
            LobbySave candidate = _services.Save.Clone();
            int parentId = candidate.CreatureBox.TryGetFolder(_currentFolderId, out BoxFolder cur)
                ? cur.ParentId : BoxFolder.RootId;
            if (!candidate.CreatureBox.TryDeleteFolder(_currentFolderId))
            {
                return;
            }

            if (CommitAndSetMessage(candidate, _copy.Ui("ui.box.folder_deleted")))
            {
                _currentFolderId = parentId;
            }
            RefreshAll();
        }

        private void MoveSingleCreature(int creatureId, int folderId)
        {
            LobbySave candidate = _services.Save.Clone();
            if (!candidate.CreatureBox.TryMoveCreature(creatureId, folderId)) return;
            string path = candidate.CreatureBox.FormatPath(folderId, _copy.Ui("ui.box.folder.root"));
            CommitAndSetMessage(candidate, _copy.Ui("ui.box.folder_moved_single").Replace("{path}", path));
            RefreshAll();
        }

        private void MoveCheckedToCurrentFolder()
        {
            if (_checkedIds.Count == 0 || _smartFolder != BoxSmartFolder.None) return;
            LobbySave candidate = _services.Save.Clone();
            var ids = new List<int>(_checkedIds);
            int moved = candidate.CreatureBox.MoveCreatures(ids, _currentFolderId);
            if (moved > 0 && CommitAndSetMessage(candidate, _copy.Ui("ui.box.folder_moved_batch").Replace("{count}", moved.ToString())))
            {
                _checkedIds.Clear();
            }
            RefreshAll();
        }

        private void FillPartyFromChecked()
        {
            if (_checkedIds.Count == 0) return;
            LobbySave save = _services.Save;
            var newParty = new List<int>();
            foreach (int id in _checkedIds)
            {
                if (newParty.Count >= LobbySave.MaxParty) break;
                if (ContainsOwned(save, id) && !newParty.Contains(id))
                {
                    newParty.Add(id);
                }
            }

            for (int i = 0; i < save.Party.Count && newParty.Count < LobbySave.MaxParty; i++)
            {
                if (!newParty.Contains(save.Party[i]))
                {
                    newParty.Add(save.Party[i]);
                }
            }

            if (newParty.Count == 0) return;
            LobbySave candidate = save.Clone();
            var pairs = new List<PartnerPair>(candidate.Partners);
            pairs.RemoveAll(p => newParty.Contains(p.SubInstanceId) || !newParty.Contains(p.MainInstanceId));
            candidate.SetPartners(Array.Empty<PartnerPair>());
            candidate.SetParty(newParty);
            candidate.SetPartners(pairs);
            if (CommitAndSetMessage(candidate, _copy.Ui("ui.box.party_filled").Replace("{count}", newParty.Count.ToString())))
            {
                _checkedIds.Clear();
            }
            RefreshAll();
        }

        private void ApplyAutoLoadout(in PlayerAutoLoadoutOptions options, bool scopedToView)
        {
            LobbySave save = _services.Save;
            if (save == null) return;

            List<int> allowed = null;
            if (scopedToView)
            {
                allowed = new List<int>(_visibleItems.Count);
                for (int i = 0; i < _visibleItems.Count; i++)
                {
                    allowed.Add(_visibleItems[i].Creature.InstanceId);
                }
            }

            LobbySave candidate = save.Clone();
            _rollCounter++;
            ulong seed = save.LastPlanet.PlanetSeed
                ^ ((ulong)save.Owned.Count << 32)
                ^ (_rollCounter * 0x9E3779B97F4A7C15UL);
            if (seed == 0UL) seed = 0xD1B54A32D192ED03UL;

            List<int> excludedFromRandom = null;
            if (!scopedToView && save.Homesteads.Count > 0)
            {
                excludedFromRandom = new List<int>();
                for (int h = 0; h < save.Homesteads.Count; h++)
                {
                    IReadOnlyList<HomesteadAssignment> assignments = save.Homesteads[h].Assignments;
                    for (int a = 0; a < assignments.Count; a++)
                    {
                        excludedFromRandom.Add(assignments[a].CreatureInstanceId);
                    }
                }
            }

            PlayerAutoLoadoutResult result = PlayerAutoLoadoutRules.TryApply(
                candidate,
                seed,
                _services.CraftCatalog,
                new GameDatabaseRelationGraph(_services.Database),
                new GameDatabaseSpeciesLookup(_services.Database),
                _services.UnlockedPartnerSlots(),
                options,
                allowed,
                faintedCreatureIds: null,
                excludedCreatureIds: excludedFromRandom);

            if (!result.Applied)
            {
                _message = _copy.Ui("ui.autoloadout.failed");
                RefreshQueryAndViews();
                return;
            }

            int affixes = result.MainAffixCount + result.PartnerAffixCount;
            string msg = _copy.Ui("ui.autoloadout.applied")
                .Replace("{party}", result.PartyIds.Count.ToString())
                .Replace("{partners}", result.PartnerPairs.Count.ToString())
                .Replace("{gear}", result.EquippedItems.Count.ToString())
                .Replace("{affixes}", affixes.ToString())
                .Replace("{effects}", result.EquipmentEffectCount.ToString());
            CommitAndSetMessage(candidate, msg);
            RefreshAll();
        }

        private void MovePartySlot(int slotIndex, int delta)
        {
            int target = slotIndex + delta;
            LobbySave save = _services.Save;
            if (slotIndex < 0 || slotIndex >= save.Party.Count || target < 0 || target >= save.Party.Count) return;

            var party = new List<int>(save.Party);
            (party[slotIndex], party[target]) = (party[target], party[slotIndex]);
            LobbySave candidate = save.Clone();
            candidate.SetParty(party);
            CommitAndSetMessage(candidate, string.Empty);
            RefreshAll();
        }

        private void AddToParty(int instanceId)
        {
            LobbySave save = _services.Save;
            if (save.Party.Count >= LobbySave.MaxParty || ContainsId(save.Party, instanceId) || AssignedMainOf(save, instanceId) > 0) return;

            var party = new List<int>(save.Party) { instanceId };
            LobbySave candidate = save.Clone();
            candidate.SetParty(party);
            CommitAndSetMessage(candidate, string.Empty);
            RefreshAll();
        }

        private void SwapIntoFocusedPartySlot(int instanceId)
        {
            LobbySave save = _services.Save;
            int idx = IndexOfId(save.Party, _focusedMainId);
            if (idx < 0 || ContainsId(save.Party, instanceId) || AssignedMainOf(save, instanceId) > 0) return;

            var party = new List<int>(save.Party);
            party[idx] = instanceId;
            LobbySave candidate = save.Clone();
            candidate.SetParty(party);
            if (CommitAndSetMessage(candidate, string.Empty))
            {
                _focusedMainId = instanceId;
            }
            RefreshAll();
        }

        private void RemoveFromParty(int instanceId)
        {
            LobbySave save = _services.Save;
            if (save.Party.Count <= 1 || !ContainsId(save.Party, instanceId)) return;

            var party = new List<int>(save.Party);
            party.Remove(instanceId);
            LobbySave candidate = save.Clone();
            candidate.SetParty(party);
            CommitAndSetMessage(candidate, string.Empty);
            RefreshAll();
        }

        private void AssignAsSub(int mainId, int subId)
        {
            LobbySave save = _services.Save;
            OwnedCreature sub = save.Get(subId);
            if (CheckPartnerEligibility(save, mainId, sub) != PartnerResult.Ok) return;

            LobbySave candidate = save.Clone();
            var pairs = new List<PartnerPair>(candidate.Partners) { new PartnerPair(mainId, subId) };
            candidate.SetPartners(pairs);
            CommitAndSetMessage(candidate, string.Empty);
            RefreshAll();
        }

        private void UnassignSub(int subId)
        {
            LobbySave candidate = _services.Save.Clone();
            var pairs = new List<PartnerPair>(candidate.Partners);
            if (pairs.RemoveAll(p => p.SubInstanceId == subId) == 0) return;
            candidate.SetPartners(pairs);
            CommitAndSetMessage(candidate, string.Empty);
            RefreshAll();
        }

        private void TryEvolveSelected(OwnedCreature target)
        {
            if (_services.TryEvolve(target, out string msg))
            {
                _onSyncLiveAfterEvolve?.Invoke();
            }
            _message = msg;
            RefreshAll();
        }

        private void EquipItem(string itemId, string slot, int copyIndex)
        {
            LobbySave candidate = _services.Save.Clone();
            bool ok = candidate.Equipment.TryEquip(0, itemId, slot, EquipmentRules.PlayerGrips,
                _services.CraftCatalog, candidate.CraftStock, copyIndex);
            if (!ok)
            {
                _message = _copy.Ui("ui.craft.equip_failed");
                RefreshQueryAndViews();
                return;
            }
            CommitAndSetMessage(candidate, string.Empty);
            RefreshAll();
        }

        private void UnequipSlot(string slot)
        {
            LobbySave candidate = _services.Save.Clone();
            if (!candidate.Equipment.TryUnequip(0, slot, candidate.CraftStock))
            {
                _message = _copy.Ui("ui.craft.equip_failed");
                RefreshQueryAndViews();
                return;
            }
            CommitAndSetMessage(candidate, string.Empty);
            RefreshAll();
        }

        private void UnequipAllPlayerGear()
        {
            LobbySave candidate = _services.Save.Clone();
            foreach (EquippedItem entry in candidate.Equipment.Snapshot())
            {
                if (entry.Owner == 0 && !candidate.Equipment.TryUnequip(0, entry.Slot, candidate.CraftStock))
                {
                    _message = _copy.Ui("ui.craft.equip_failed");
                    RefreshQueryAndViews();
                    return;
                }
            }
            CommitAndSetMessage(candidate, string.Empty);
            RefreshAll();
        }

        private bool CommitAndSetMessage(LobbySave candidate, string successMessage)
        {
            (bool ok, string err) = _commitAndRefresh(candidate);
            _message = ok ? successMessage : (string.IsNullOrEmpty(err) ? _copy.Ui("ui.lobby.save_failed") : err);
            return ok;
        }

        private PartnerResult CheckPartnerEligibility(LobbySave save, int mainId, OwnedCreature sub)
        {
            var loadout = new PartnerLoadout(save.Party, _services.UnlockedPartnerSlots());
            var graph = new GameDatabaseRelationGraph(_services.Database);
            var species = new GameDatabaseSpeciesLookup(_services.Database);
            for (int i = 0; i < save.Partners.Count; i++)
            {
                PartnerPair pair = save.Partners[i];
                if (loadout.TryAssign(save.Get(pair.MainInstanceId), save.Get(pair.SubInstanceId), graph, species) != PartnerResult.Ok)
                {
                    return PartnerResult.NoRelation;
                }
            }

            PartnerResult res = loadout.TryAssign(save.Get(mainId), sub, graph, species);
            if (res == PartnerResult.Ok) loadout.Unassign(sub.InstanceId);
            return res;
        }

        private IReadOnlyList<EvolutionPartnerWarning> BuildEvolutionWarnings(LobbySave save, int evolvingInstanceId, string nextSpeciesId)
        {
            if (save.Party.Count == 0 || save.Partners.Count == 0 || _services.Database == null)
            {
                return Array.Empty<EvolutionPartnerWarning>();
            }

            var loadout = new PartnerLoadout(save.Party, _services.UnlockedPartnerSlots());
            var graph = new GameDatabaseRelationGraph(_services.Database);
            var species = new GameDatabaseSpeciesLookup(_services.Database);
            for (int i = 0; i < save.Partners.Count; i++)
            {
                PartnerPair pair = save.Partners[i];
                if (!species.TryGet(save.Get(pair.MainInstanceId).SpeciesId, out _) ||
                    !species.TryGet(save.Get(pair.SubInstanceId).SpeciesId, out _))
                {
                    continue;
                }

                loadout.TryAssign(save.Get(pair.MainInstanceId), save.Get(pair.SubInstanceId), graph, species);
            }

            if (!species.TryGet(nextSpeciesId, out _))
            {
                return Array.Empty<EvolutionPartnerWarning>();
            }

            return loadout.PreviewEvolutionImpact(evolvingInstanceId, nextSpeciesId, graph, species, id => save.Get(id).SpeciesId);
        }

        private CreatureBoxSpeciesMeta ResolveSpeciesMeta(string speciesId)
        {
            if (_speciesMetaCache.TryGetValue(speciesId, out CreatureBoxSpeciesMeta cached))
            {
                return cached;
            }

            if (_services.Database != null && _services.Database.TryGet(speciesId, out CreatureDef def))
            {
                Element primary = def.Mastery.Count > 0 ? def.Mastery[0].Element : Element.Metal;
                uint mask = 0;
                var tags = new StringBuilder();
                for (int i = 0; i < def.Mastery.Count; i++)
                {
                    Element el = def.Mastery[i].Element;
                    mask |= 1u << (int)el;
                    tags.Append(_copy.Element(el.ToString())).Append(' ');
                }
                if (def.SignatureMove != null) tags.Append(_copy.Name(def.SignatureMove.Id)).Append(' ');
                if (def.Trait != null) tags.Append(_copy.Name(def.Trait.Id)).Append(' ');
                if (def.FieldUtility != FieldUtility.None) tags.Append(_copy.Ui("utility." + def.FieldUtility)).Append(' ');

                cached = new CreatureBoxSpeciesMeta(
                    _copy.Name(speciesId),
                    def.LineId,
                    def.Stage,
                    primary,
                    mask,
                    def.Stats.Total,
                    tags.ToString());
            }
            else
            {
                cached = new CreatureBoxSpeciesMeta(speciesId, string.Empty, CreatureStage.Juvenile, Element.Metal, 1u, 0);
            }

            _speciesMetaCache[speciesId] = cached;
            return cached;
        }

        private void PruneSelections(LobbySave save)
        {
            if (_checkedIds.Count == 0) return;
            var ownedIds = new HashSet<int>();
            for (int i = 0; i < save.Owned.Count; i++) ownedIds.Add(save.Owned[i].InstanceId);
            _checkedIds.RemoveWhere(id => !ownedIds.Contains(id));
        }

        private void ToggleChecked(int id)
        {
            if (!_checkedIds.Remove(id)) _checkedIds.Add(id);
            RefreshQueryAndViews();
        }

        private string SmartFolderTitle(BoxSmartFolder folder) => folder switch
        {
            BoxSmartFolder.All => _copy.Ui("ui.box.folder.all"),
            BoxSmartFolder.Party => _copy.Ui("ui.box.folder.party"),
            BoxSmartFolder.Partners => _copy.Ui("ui.box.folder.partners"),
            BoxSmartFolder.Affixed => _copy.Ui("ui.box.folder.affixed"),
            BoxSmartFolder.Uncategorized => _copy.Ui("ui.box.folder.uncategorized"),
            _ => _copy.Ui("ui.box.folder.root"),
        };

        private string ProvisionSummary(OwnedCreature sub)
        {
            if (!_services.Database.TryGet(sub.SpeciesId, out CreatureDef def)) return _copy.Ui("ui.partner.unknown");
            string provision = sub.Vessel == VesselKind.TalismanCard ? _copy.Name(def.SignatureMove.Id)
                : sub.Vessel == VesselKind.GlassBead ? _copy.Name(def.Trait.Id) : _copy.Ui("ui.partner.overload");
            return VesselLabel(sub.Vessel) + " → " + provision;
        }

        private string VesselLabel(VesselKind v) => _copy.Ui("ui.vessel." + VesselKey(v));

        private string ShortVesselLabel(VesselKind v) => v switch
        {
            VesselKind.TalismanCard => _copy.Ui("ui.box.vessel_short_talisman"),
            VesselKind.GlassBead => _copy.Ui("ui.box.vessel_short_bead"),
            _ => _copy.Ui("ui.box.vessel_short_cube"),
        };

        private static string VesselKey(VesselKind v) => v == VesselKind.TalismanCard ? "talisman_card"
            : v == VesselKind.GlassBead ? "glass_bead" : "magic_cube";

        private string StageLabel(CreatureStage stage) => _copy.Ui("ui.stage." + stage.ToString().ToLowerInvariant());

        private static bool ContainsId(IReadOnlyList<int> list, int id) => IndexOfId(list, id) >= 0;

        private static int IndexOfId(IReadOnlyList<int> list, int id)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == id) return i;
            }
            return -1;
        }

        private static bool ContainsOwned(LobbySave save, int id)
        {
            for (int i = 0; i < save.Owned.Count; i++)
            {
                if (save.Owned[i].InstanceId == id) return true;
            }
            return false;
        }

        private static int AssignedMainOf(LobbySave save, int subId)
        {
            for (int i = 0; i < save.Partners.Count; i++)
            {
                if (save.Partners[i].SubInstanceId == subId) return save.Partners[i].MainInstanceId;
            }
            return 0;
        }

        private static int CountSubsForMain(LobbySave save, int mainId)
        {
            int c = 0;
            for (int i = 0; i < save.Partners.Count; i++)
            {
                if (save.Partners[i].MainInstanceId == mainId) c++;
            }
            return c;
        }

        private static void SetActiveClass(VisualElement el, string cls, bool active)
        {
            if (active) el.AddToClassList(cls);
            else el.RemoveFromClassList(cls);
        }

        public void Dispose()
        {
            UitkRuntimeHost.DestroyDocument(_doc);
        }
    }
}
