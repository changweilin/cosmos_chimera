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

            UpdateHeaderAndToolbar(save);
            RebuildFilterBar();
            RebuildSidebar(save);
            RebuildBatchBar(save);
            RebuildContentPane(save);
            RebuildInspector(save);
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
                var lbl = new Label("★ " + SmartFolderTitle(_smartFolder));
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

            var sortBtn = new Button(() =>
            {
                int idx = Array.IndexOf(SortKeys, _sortKey);
                _sortKey = SortKeys[(idx + 1) % SortKeys.Length];
                RefreshQueryAndViews();
            })
            { text = "排序：" + _copy.Ui("ui.box.sort." + _sortKey) };
            sortBtn.AddToClassList("btn");
            sortBtn.AddToClassList("box-tool-btn");
            _filterBar.Add(sortBtn);

            var dirBtn = new Button(() =>
            {
                _descending = !_descending;
                RefreshQueryAndViews();
            })
            { text = _copy.Ui(_descending ? "ui.box.sort.desc" : "ui.box.sort.asc") };
            dirBtn.AddToClassList("btn");
            dirBtn.AddToClassList("box-tool-btn");
            _filterBar.Add(dirBtn);

            var scopeBtn = new Button(() =>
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
            })
            {
                text = _smartFolder == BoxSmartFolder.None
                    ? _copy.Ui(_includeSubfolders ? "ui.box.filter.scope_subtree" : "ui.box.filter.scope_direct")
                    : _copy.Ui("ui.box.filter.scope_global")
            };
            scopeBtn.AddToClassList("btn");
            scopeBtn.AddToClassList("box-tool-btn");
            SetActiveClass(scopeBtn, "box-chip-active", _includeSubfolders);
            _filterBar.Add(scopeBtn);

            var globalSearchBtn = new Button(() =>
            {
                _searchEntireBox = !_searchEntireBox;
                RefreshQueryAndViews();
            })
            { text = _copy.Ui("ui.box.filter.scope_global") + (_searchEntireBox ? " ✓" : "") };
            globalSearchBtn.AddToClassList("btn");
            globalSearchBtn.AddToClassList("box-tool-btn");
            SetActiveClass(globalSearchBtn, "box-chip-active", _searchEntireBox);
            _filterBar.Add(globalSearchBtn);

            var roleBtn = new Button(() =>
            {
                _roleFilter = (BoxRoleFilter)(((int)_roleFilter + 1) % 4);
                RefreshQueryAndViews();
            })
            { text = _copy.Ui("ui.box.filter.role_" + _roleFilter) };
            roleBtn.AddToClassList("btn");
            roleBtn.AddToClassList("box-tool-btn");
            SetActiveClass(roleBtn, "box-chip-active", _roleFilter != BoxRoleFilter.All);
            _filterBar.Add(roleBtn);

            var affixBtn = new Button(() =>
            {
                _affixFilter = (BoxAffixFilter)(((int)_affixFilter + 1) % 3);
                RefreshQueryAndViews();
            })
            { text = _copy.Ui("ui.box.filter.affix_" + _affixFilter) };
            affixBtn.AddToClassList("btn");
            affixBtn.AddToClassList("box-tool-btn");
            SetActiveClass(affixBtn, "box-chip-active", _affixFilter != BoxAffixFilter.All);
            _filterBar.Add(affixBtn);

            var stageBtn = new Button(() =>
            {
                if (!_stageFilter.HasValue) _stageFilter = FilterStages[0];
                else
                {
                    int idx = Array.IndexOf(FilterStages, _stageFilter.Value);
                    _stageFilter = idx + 1 < FilterStages.Length ? FilterStages[idx + 1] : (CreatureStage?)null;
                }
                RefreshQueryAndViews();
            })
            { text = _stageFilter.HasValue ? "階段：" + StageLabel(_stageFilter.Value) : "階段：全部" };
            stageBtn.AddToClassList("btn");
            stageBtn.AddToClassList("box-tool-btn");
            SetActiveClass(stageBtn, "box-chip-active", _stageFilter.HasValue);
            _filterBar.Add(stageBtn);

            var vesselBtn = new Button(() =>
            {
                if (!_vesselFilter.HasValue) _vesselFilter = AllVessels[0];
                else
                {
                    int idx = Array.IndexOf(AllVessels, _vesselFilter.Value);
                    _vesselFilter = idx + 1 < AllVessels.Length ? AllVessels[idx + 1] : (VesselKind?)null;
                }
                RefreshQueryAndViews();
            })
            { text = _vesselFilter.HasValue ? "器皿：" + VesselLabel(_vesselFilter.Value) : "器皿：全部" };
            vesselBtn.AddToClassList("btn");
            vesselBtn.AddToClassList("box-tool-btn");
            SetActiveClass(vesselBtn, "box-chip-active", _vesselFilter.HasValue);
            _filterBar.Add(vesselBtn);

            var elemBtn = new Button(() =>
            {
                if (!_elementFilter.HasValue) _elementFilter = AllElements[0];
                else
                {
                    int idx = Array.IndexOf(AllElements, _elementFilter.Value);
                    _elementFilter = idx + 1 < AllElements.Length ? AllElements[idx + 1] : (Element?)null;
                }
                RefreshQueryAndViews();
            })
            { text = _elementFilter.HasValue ? "屬性：" + _copy.Element(_elementFilter.Value.ToString()) : "屬性：全部" };
            elemBtn.AddToClassList("btn");
            elemBtn.AddToClassList("box-tool-btn");
            SetActiveClass(elemBtn, "box-chip-active", _elementFilter.HasValue);
            _filterBar.Add(elemBtn);

            var resetBtn = new Button(() =>
            {
                _elementFilter = null;
                _stageFilter = null;
                _vesselFilter = null;
                _roleFilter = BoxRoleFilter.All;
                _affixFilter = BoxAffixFilter.All;
                _keyword = string.Empty;
                _searchField.SetValueWithoutNotify(string.Empty);
                RefreshQueryAndViews();
            })
            { text = _copy.Ui("ui.box.filter.reset") };
            resetBtn.AddToClassList("btn");
            resetBtn.AddToClassList("box-tool-btn");
            _filterBar.Add(resetBtn);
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
            AddSmartFolderButton(BoxSmartFolder.Affixed, $"{_copy.Ui("ui.box.folder.affixed")} ({affixCount})");
            AddSmartFolderButton(BoxSmartFolder.Uncategorized, $"{_copy.Ui("ui.box.folder.uncategorized")} ({rootCount})");

            var dirHead = new Label(_copy.Ui("ui.box.folder.my_dirs"));
            dirHead.AddToClassList("box-sidebar-heading");
            _sidebarScroll.Add(dirHead);

            var rootBtn = new Button(() => SelectFolder(BoxFolder.RootId))
            { text = $"📁 {_copy.Ui("ui.box.folder.root")} ({save.Owned.Count})" };
            rootBtn.AddToClassList("box-tree-btn");
            SetActiveClass(rootBtn, "box-tree-btn-active", _smartFolder == BoxSmartFolder.None && _currentFolderId == BoxFolder.RootId);
            _sidebarScroll.Add(rootBtn);

            AppendFolderTreeButtons(save, BoxFolder.RootId, depth: 1);
        }

        private void AddSmartFolderButton(BoxSmartFolder folder, string label)
        {
            var btn = new Button(() =>
            {
                _smartFolder = folder;
                RefreshQueryAndViews();
            })
            { text = label };
            btn.AddToClassList("box-tree-btn");
            SetActiveClass(btn, "box-tree-btn-active", _smartFolder == folder);
            _sidebarScroll.Add(btn);
        }

        private void AppendFolderTreeButtons(LobbySave save, int parentId, int depth)
        {
            IReadOnlyList<BoxFolder> children = save.CreatureBox.ChildrenOf(parentId);
            for (int i = 0; i < children.Count; i++)
            {
                BoxFolder folder = children[i];
                int count = save.CreatureBox.CountInFolder(folder.Id, save.Owned, includeSubfolders: true);
                string indent = new string(' ', depth * 2);
                var btn = new Button(() => SelectFolder(folder.Id))
                { text = $"{indent}📂 {folder.Name} ({count})" };
                btn.AddToClassList("box-tree-btn");
                SetActiveClass(btn, "box-tree-btn-active", _smartFolder == BoxSmartFolder.None && _currentFolderId == folder.Id);
                _sidebarScroll.Add(btn);

                AppendFolderTreeButtons(save, folder.Id, depth + 1);
            }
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
            var countLbl = new Label($"已勾選 {_checkedIds.Count} 隻：");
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
            }

            var fillPartyBtn = new Button(FillPartyFromChecked) { text = "以勾選補滿主力" };
            fillPartyBtn.AddToClassList("btn");
            fillPartyBtn.AddToClassList("btn-accent");
            fillPartyBtn.AddToClassList("box-tool-btn");
            _batchBar.Add(fillPartyBtn);

            var selectVisibleBtn = new Button(() =>
            {
                for (int i = 0; i < _visibleItems.Count; i++)
                {
                    _checkedIds.Add(_visibleItems[i].Creature.InstanceId);
                }
                RefreshQueryAndViews();
            })
            { text = "全選此頁" };
            selectVisibleBtn.AddToClassList("btn");
            selectVisibleBtn.AddToClassList("box-tool-btn");
            _batchBar.Add(selectVisibleBtn);

            var clearBtn = new Button(() =>
            {
                _checkedIds.Clear();
                RefreshQueryAndViews();
            })
            { text = "取消勾選" };
            clearBtn.AddToClassList("btn");
            clearBtn.AddToClassList("box-tool-btn");
            _batchBar.Add(clearBtn);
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
                    var tile = new Button(() => SelectFolder(f.Id));
                    tile.AddToClassList("box-folder-tile");
                    var glyph = new Label("📁");
                    glyph.AddToClassList("box-folder-glyph");
                    var nameLbl = new Label($"{f.Name}\n({count})");
                    nameLbl.AddToClassList("box-folder-tile-name");
                    tile.Add(glyph);
                    tile.Add(nameLbl);
                    grid.Add(tile);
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
                        var folderRow = new Button(() => SelectFolder(f.Id))
                        { text = $"📁  {f.Name}   ({count} 隻)" };
                        folderRow.AddToClassList("box-list-row");
                        folderRow.AddToClassList("body-text");
                        _contentScroll.Add(folderRow);
                    }
                }

                var header = new VisualElement();
                header.AddToClassList("box-list-header");
                AddHeaderCell(header, "✓", "box-col-check");
                AddHeaderCell(header, "名稱 / #ID", "box-col-name");
                AddHeaderCell(header, "目錄", "box-col-folder");
                AddHeaderCell(header, "身分", "box-col-role");
                AddHeaderCell(header, "Lv", "box-col-lv");
                AddHeaderCell(header, "屬性", "box-col-elem");
                AddHeaderCell(header, "器皿", "box-col-vessel");
                AddHeaderCell(header, "總和", "box-col-stats");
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
                ? $"主{item.PartySlot + 1}"
                : item.AssignedMainId > 0 ? $"副#{item.AssignedMainId}" : $"#{id}";
            var roleLbl = new Label(roleTag);
            roleLbl.AddToClassList("box-tile-meta");
            top.Add(roleLbl);
            tile.Add(top);

            var thumb = new VisualElement();
            thumb.AddToClassList("box-tile-thumb");
            Texture2D portrait = _services.Portraits?.FindCreature(item.LineId, item.Stage);
            if (portrait != null)
            {
                var img = new Image { image = portrait, scaleMode = ScaleMode.ScaleToFit };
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

            string affixStar = item.Creature.HasAffix ? $" ★{item.Creature.Affix.Tier}" : string.Empty;
            var nameLbl = new Label(item.DisplayName + affixStar);
            nameLbl.AddToClassList("box-tile-name");
            tile.Add(nameLbl);

            var metaLbl = new Label($"LV{item.Level} · {_copy.Element(item.PrimaryElement.ToString())} · {ShortVesselLabel(item.Creature.Vessel)}");
            metaLbl.AddToClassList("box-tile-meta");
            tile.Add(metaLbl);

            tile.RegisterCallback<ClickEvent>(_ =>
            {
                _selectedCreatureId = id;
                RefreshQueryAndViews();
            });

            return tile;
        }

        private VisualElement BuildCreatureListRow(in CreatureBoxItem item)
        {
            int id = item.Creature.InstanceId;
            var row = new VisualElement();
            row.AddToClassList("box-list-row");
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

            string affixStar = item.Creature.HasAffix ? $" ★{item.Creature.Affix.Tier}" : string.Empty;
            AddRowCell(row, $"{item.DisplayName}{affixStar} (#{id})", "box-col-name");
            AddRowCell(row, item.FolderPath, "box-col-folder");
            string roleText = item.PartySlot >= 0
                ? $"主力#{item.PartySlot + 1}"
                : item.AssignedMainId > 0 ? $"副手→#{item.AssignedMainId}" : "待機";
            AddRowCell(row, roleText, "box-col-role");
            AddRowCell(row, "LV" + item.Level, "box-col-lv");
            AddRowCell(row, _copy.Element(item.PrimaryElement.ToString()), "box-col-elem");
            AddRowCell(row, ShortVesselLabel(item.Creature.Vessel), "box-col-vessel");
            AddRowCell(row, item.StatTotal.ToString(), "box-col-stats");

            row.RegisterCallback<ClickEvent>(_ =>
            {
                _selectedCreatureId = id;
                RefreshQueryAndViews();
            });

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
            var partyHead = new Label($"{_copy.Ui("ui.lobby.team")} ({save.Party.Count}/{LobbySave.MaxParty} · 攜帶 {carriedCount}/{carriedCap})");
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
                var title = new Label($"{slotTag} {_copy.Name(member.SpeciesId)} LV{lv} (副{subCount})");
                title.AddToClassList("body-text");
                slotCard.Add(title);

                var actions = new VisualElement();
                actions.AddToClassList("box-toolbar-row");

                var focusBtn = new Button(() =>
                {
                    _focusedMainId = memberId;
                    _selectedCreatureId = memberId;
                    RefreshQueryAndViews();
                })
                { text = "選取" };
                focusBtn.AddToClassList("btn");
                focusBtn.AddToClassList("box-mini-btn");
                actions.Add(focusBtn);

                var upBtn = new Button(() => MovePartySlot(slotIdx, -1)) { text = "◀" };
                upBtn.AddToClassList("btn");
                upBtn.AddToClassList("box-mini-btn");
                upBtn.SetEnabled(slotIdx > 0);
                actions.Add(upBtn);

                var downBtn = new Button(() => MovePartySlot(slotIdx, 1)) { text = "▶" };
                downBtn.AddToClassList("btn");
                downBtn.AddToClassList("box-mini-btn");
                downBtn.SetEnabled(slotIdx + 1 < save.Party.Count);
                actions.Add(downBtn);

                var remBtn = new Button(() => RemoveFromParty(memberId)) { text = "×" };
                remBtn.AddToClassList("btn");
                remBtn.AddToClassList("btn-danger");
                remBtn.AddToClassList("box-mini-btn");
                remBtn.SetEnabled(save.Party.Count > 1);
                actions.Add(remBtn);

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
            var btn = new Button(() =>
            {
                _inspectorTab = tab;
                RefreshQueryAndViews();
            })
            { text = label };
            btn.AddToClassList("btn");
            btn.AddToClassList("box-tool-btn");
            SetActiveClass(btn, "box-chip-active", _inspectorTab == tab);
            row.Add(btn);
        }

        private void BuildCreatureInspectorTab(LobbySave save)
        {
            // Focused main's assigned sub-partners
            if (_focusedMainId > 0 && ContainsId(save.Party, _focusedMainId))
            {
                OwnedCreature main = save.Get(_focusedMainId);
                int unlockedSubs = _services.UnlockedPartnerSlots();
                int subCount = CountSubsForMain(save, _focusedMainId);
                var subHead = new Label($"主力「{_copy.Name(main.SpeciesId)}」副手 ({subCount}/{unlockedSubs})");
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
                    var unassignBtn = new Button(() => UnassignSub(sub.InstanceId)) { text = _copy.Ui("ui.partner.remove") };
                    unassignBtn.AddToClassList("btn");
                    unassignBtn.AddToClassList("box-mini-btn");
                    subCard.Add(unassignBtn);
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
            Texture2D tex = def != null ? _services.Portraits?.FindCreature(def.LineId, def.Stage) : null;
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
            var subInfo = new Label($"LV{selLv} · {(def != null ? StageLabel(def.Stage) : "")} · {VesselLabel(sel.Vessel)}\n目錄：{pathText}");
            subInfo.AddToClassList("muted-text");
            titleCol.Add(subInfo);
            hdr.Add(titleCol);
            card.Add(hdr);

            if (def != null)
            {
                var sb = new StringBuilder();
                sb.Append("屬性：");
                for (int i = 0; i < def.Mastery.Count; i++)
                {
                    if (i > 0) sb.Append(" / ");
                    sb.Append(_copy.Element(def.Mastery[i].Element.ToString())).Append(' ').Append(def.Mastery[i].Value);
                }
                CreatureStats scaled = def.Stats.AtLevel(selLv);
                sb.Append($"\nHP {scaled.Hp} · 速 {scaled.Speed} · 陰攻/守 {scaled.YinAtk}/{scaled.YinDef} · 陽攻/守 {scaled.YangAtk}/{scaled.YangDef}（總 {def.Stats.Total}）");
                if (def.SignatureMove != null) sb.Append($"\n招牌招：{_copy.Name(def.SignatureMove.Id)}");
                if (def.Trait != null) sb.Append($" · 特性：{_copy.Name(def.Trait.Id)}");
                if (def.FieldUtility != FieldUtility.None) sb.Append($"\n生活技：{_copy.Ui("utility." + def.FieldUtility)}");
                if (sel.HasAffix) sb.Append($"\n詞綴：{CraftJournal.FormatCreatureAffix(_copy, sel.Affix)}");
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
                var addPartyBtn = new Button(() => AddToParty(sel.InstanceId))
                { text = _copy.Ui("ui.lobby.add_to_party") };
                addPartyBtn.AddToClassList("btn");
                addPartyBtn.AddToClassList("btn-primary");
                addPartyBtn.AddToClassList("box-tool-btn");
                addPartyBtn.SetEnabled(assignedMain == 0 && save.Party.Count < LobbySave.MaxParty);
                actRow.Add(addPartyBtn);

                if (_focusedMainId > 0 && ContainsId(save.Party, _focusedMainId))
                {
                    var swapBtn = new Button(() => SwapIntoFocusedPartySlot(sel.InstanceId))
                    { text = $"替換主力 #{IndexOfId(save.Party, _focusedMainId) + 1}" };
                    swapBtn.AddToClassList("btn");
                    swapBtn.AddToClassList("box-tool-btn");
                    swapBtn.SetEnabled(assignedMain == 0);
                    actRow.Add(swapBtn);

                    PartnerResult partnerCheck = CheckPartnerEligibility(save, _focusedMainId, sel);
                    var assignSubBtn = new Button(() => AssignAsSub(_focusedMainId, sel.InstanceId))
                    { text = $"設為 #{IndexOfId(save.Party, _focusedMainId) + 1} 副手" };
                    assignSubBtn.AddToClassList("btn");
                    assignSubBtn.AddToClassList("btn-primary");
                    assignSubBtn.AddToClassList("box-tool-btn");
                    assignSubBtn.SetEnabled(partnerCheck == PartnerResult.Ok);
                    actRow.Add(assignSubBtn);

                    if (partnerCheck != PartnerResult.Ok)
                    {
                        var reasonLbl = new Label("無法設為副手：" + _copy.Ui("ui.partner.reason." + partnerCheck));
                        reasonLbl.AddToClassList("muted-text");
                        card.Add(reasonLbl);
                    }
                }
            }
            else
            {
                var remBtn = new Button(() => RemoveFromParty(sel.InstanceId))
                { text = _copy.Ui("ui.lobby.remove_from_party") };
                remBtn.AddToClassList("btn");
                remBtn.AddToClassList("btn-danger");
                remBtn.AddToClassList("box-tool-btn");
                remBtn.SetEnabled(save.Party.Count > 1);
                actRow.Add(remBtn);
            }

            if (assignedMain > 0)
            {
                var unsubBtn = new Button(() => UnassignSub(sel.InstanceId)) { text = _copy.Ui("ui.partner.remove") };
                unsubBtn.AddToClassList("btn");
                unsubBtn.AddToClassList("box-tool-btn");
                actRow.Add(unsubBtn);
            }

            if (def != null && def.EvolvesTo != null)
            {
                var evolveBtn = new Button(() => TryEvolveSelected(sel)) { text = _copy.Ui("ui.lobby.evolve") };
                evolveBtn.AddToClassList("btn");
                evolveBtn.AddToClassList("btn-accent");
                evolveBtn.AddToClassList("box-tool-btn");
                actRow.Add(evolveBtn);
            }

            card.Add(actRow);

            // Folder quick-move targets
            var moveHead = new Label("移動至資料夾：");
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
            var btn = new Button(() => MoveSingleCreature(creatureId, folderId)) { text = label };
            btn.AddToClassList("btn");
            btn.AddToClassList("box-mini-btn");
            if (currentFolderId == folderId)
            {
                btn.AddToClassList("box-chip-active");
                btn.SetEnabled(false);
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
            var randGear = new Button(() => ApplyAutoLoadout(PlayerAutoLoadoutOptions.EquipmentOnly, false))
            { text = _copy.Ui("ui.box.random.gear_only") };
            randGear.AddToClassList("btn");
            randGear.AddToClassList("btn-primary");
            randGear.AddToClassList("box-mini-btn");
            gearActRow.Add(randGear);

            var unequipAll = new Button(UnequipAllPlayerGear) { text = "全部卸下" };
            unequipAll.AddToClassList("btn");
            unequipAll.AddToClassList("btn-danger");
            unequipAll.AddToClassList("box-mini-btn");
            gearActRow.Add(unequipAll);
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
                    var uBtn = new Button(() => UnequipSlot(capturedSlot)) { text = _copy.Ui("ui.craft.unequip") };
                    uBtn.AddToClassList("btn");
                    uBtn.AddToClassList("box-mini-btn");
                    row.Add(uBtn);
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
            var allSlotBtn = new Button(() => { _equipSlotFilter = string.Empty; RefreshQueryAndViews(); }) { text = "全部" };
            allSlotBtn.AddToClassList("btn");
            allSlotBtn.AddToClassList("box-mini-btn");
            SetActiveClass(allSlotBtn, "box-chip-active", string.IsNullOrEmpty(_equipSlotFilter));
            slotFilterRow.Add(allSlotBtn);
            foreach (string slot in EquipmentSlots.All)
            {
                string captured = slot;
                var sb = new Button(() => { _equipSlotFilter = captured; RefreshQueryAndViews(); })
                { text = _copy.Ui("ui.craft.slot." + slot) };
                sb.AddToClassList("btn");
                sb.AddToClassList("box-mini-btn");
                SetActiveClass(sb, "box-chip-active", _equipSlotFilter == slot);
                slotFilterRow.Add(sb);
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
                    var eqBtn = new Button(() => EquipItem(itemId, targetSlot, copyIdx))
                    { text = _copy.Ui("ui.craft.equip_to").Replace("{slot}", _copy.Ui("ui.craft.slot." + slot)) };
                    eqBtn.AddToClassList("btn");
                    eqBtn.AddToClassList("btn-primary");
                    eqBtn.AddToClassList("box-mini-btn");
                    actRow.Add(eqBtn);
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

                    var saveBtn = new Button(() =>
                    {
                        LobbySave candidate = _services.Save.Clone();
                        string name = preset != null
                            ? preset.Name
                            : _copy.Ui("ui.preset.default_name").Replace("{n}", (capturedSlot + 1).ToString());
                        candidate.SavePreset(capturedSlot, name);
                        CommitAndSetMessage(candidate, string.Empty);
                        RefreshAll();
                    })
                    { text = _copy.Ui("ui.preset.save") };
                    saveBtn.AddToClassList("btn");
                    saveBtn.AddToClassList("btn-primary");
                    saveBtn.AddToClassList("box-mini-btn");
                    row.Add(saveBtn);

                    if (preset != null)
                    {
                        var applyBtn = new Button(() =>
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
                        })
                        { text = _copy.Ui("ui.preset.apply") };
                        applyBtn.AddToClassList("btn");
                        applyBtn.AddToClassList("btn-accent");
                        applyBtn.AddToClassList("box-mini-btn");
                        row.Add(applyBtn);

                        var renameBtn = new Button(() =>
                        {
                            _presetRenameSlot = capturedSlot;
                            _presetRenameText = preset.Name;
                            RefreshQueryAndViews();
                        })
                        { text = _copy.Ui("ui.preset.rename") };
                        renameBtn.AddToClassList("btn");
                        renameBtn.AddToClassList("box-mini-btn");
                        row.Add(renameBtn);

                        var clearBtn = new Button(() =>
                        {
                            LobbySave candidate = _services.Save.Clone();
                            candidate.ClearPreset(capturedSlot);
                            CommitAndSetMessage(candidate, string.Empty);
                            RefreshAll();
                        })
                        { text = _copy.Ui("ui.preset.clear") };
                        clearBtn.AddToClassList("btn");
                        clearBtn.AddToClassList("btn-danger");
                        clearBtn.AddToClassList("box-mini-btn");
                        row.Add(clearBtn);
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
                ? $"資料夾 {candidate.CreatureBox.NextFolderId}"
                : _folderNameInput;
            if (!candidate.CreatureBox.TryCreateFolder(parentId, rawName, out BoxFolder created))
            {
                _message = "無法建立資料夾（名稱重複／無效、已達上限 64 個或深度超過 5 層）";
                RefreshQueryAndViews();
                return;
            }

            if (CommitAndSetMessage(candidate, $"已建立資料夾「{created.Name}」"))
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
                _message = "重命名失敗（請輸入有效且不與同層重複的名稱）";
                RefreshQueryAndViews();
                return;
            }

            if (CommitAndSetMessage(candidate, "已重新命名資料夾"))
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

            if (CommitAndSetMessage(candidate, "已刪除資料夾（宙獸已安全移回上層目錄）"))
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
            CommitAndSetMessage(candidate, $"已移至 {path}");
            RefreshAll();
        }

        private void MoveCheckedToCurrentFolder()
        {
            if (_checkedIds.Count == 0 || _smartFolder != BoxSmartFolder.None) return;
            LobbySave candidate = _services.Save.Clone();
            var ids = new List<int>(_checkedIds);
            int moved = candidate.CreatureBox.MoveCreatures(ids, _currentFolderId);
            if (moved > 0 && CommitAndSetMessage(candidate, $"已將 {moved} 隻宙獸移至目前目錄"))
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
            if (CommitAndSetMessage(candidate, $"已從勾選項目編成 {newParty.Count} 隻主力隊伍"))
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

        private static string ShortVesselLabel(VesselKind v) => v switch
        {
            VesselKind.TalismanCard => "符籙",
            VesselKind.GlassBead => "琉璃",
            _ => "魔方",
        };

        private static string VesselKey(VesselKind v) => v == VesselKind.TalismanCard ? "talisman_card"
            : v == VesselKind.GlassBead ? "glass_bead" : "magic_cube";

        private static string StageLabel(CreatureStage stage) => stage switch
        {
            CreatureStage.Juvenile => "幼年",
            CreatureStage.Adolescent => "少年",
            CreatureStage.Adult => "成年",
            CreatureStage.Overload => "超載",
            _ => stage.ToString(),
        };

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
            if (_doc != null)
            {
                UnityEngine.Object.Destroy(_doc.gameObject);
            }
        }
    }
}
