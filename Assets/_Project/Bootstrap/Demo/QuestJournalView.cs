using System;
using System.Collections.Generic;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Renders the Adventure Handbook "Quests" (任務清單) tab:
    /// Main Story (10) &amp; Side Quests (60) list, Hint Viewer, and Spherical Navigation pinning.
    /// </summary>
    internal sealed class QuestJournalView
    {
        private const int SidePageSize = 10;

        private bool _showingSideQuests;
        private int _sideCategoryFilter = -1; // -1 = All, 0..7 = SideQuestCategory
        private int _statusFilter; // 0 = All, 1 = Active, 2 = Completed, 3 = Locked
        private int _sidePage;
        private string _search = string.Empty;
        private string _selectedQuestId = string.Empty;

        internal void Draw(
            AdventurePanel ui,
            DemoCopy copy,
            StoryProgressSnapshot snapshot,
            PlanetSize maxUnlocked,
            string friendName,
            string rivalName,
            string currentNavSummary,
            Action<string> onSetTrackedQuest)
        {
            List<QuestHintDetail> mainDetails = QuestNavigationRules.BuildMainQuestDetails(snapshot, friendName, rivalName);
            List<SideQuestStatus> sideStatuses = SideQuestCatalog.BuildStatuses(snapshot, maxUnlocked);
            QuestHintDetail activeTrack = QuestNavigationRules.ResolveTrackedQuest(snapshot, maxUnlocked, friendName, rivalName);

            int mainDone = 0;
            for (int i = 0; i < mainDetails.Count; i++)
            {
                if (mainDetails[i].Completed) mainDone++;
            }

            int sideDone = 0;
            for (int i = 0; i < sideStatuses.Count; i++)
            {
                if (sideStatuses[i].Completed) sideDone++;
            }

            // 1. Active Navigation Header + Completion Bars
            ui.Heading(copy.Ui("ui.journal.tab.Quests"));
            bool isManual = !string.IsNullOrEmpty(snapshot.TrackedQuestId);
            string pinnedMode = isManual
                ? copy.Ui("ui.quests.manual_mode")
                : copy.Ui("ui.quests.auto_mode");

            ui.BeginCard(accent: true);
            ui.BeginRow();
            ui.Badge(pinnedMode, isManual ? "badge-warn" : "badge-info");
            ui.Label(activeTrack.Title);
            ui.EndRow();
            ui.Label(copy.Ui("ui.quests.current_objective").Replace("{objective}", activeTrack.CurrentObjective));
            if (!string.IsNullOrEmpty(activeTrack.TargetLabel))
            {
                string loc = string.IsNullOrEmpty(currentNavSummary)
                    ? activeTrack.TargetLabel
                    : $"{activeTrack.TargetLabel} · {currentNavSummary}";
                ui.Label(copy.Ui("ui.quests.nav_location").Replace("{target}", loc));
            }
            ui.ProgressBar(
                mainDetails.Count > 0 ? mainDone / (float)mainDetails.Count : 0f,
                $"{copy.Ui("ui.quests.main_tab")} ({mainDone}/{mainDetails.Count})");
            ui.ProgressBar(
                sideStatuses.Count > 0 ? sideDone / (float)sideStatuses.Count : 0f,
                $"{copy.Ui("ui.quests.side_tab")} ({sideDone}/{sideStatuses.Count})");

            ui.BeginRow();
            if (ui.Button(copy.Ui("ui.quests.view_active_hints")))
            {
                _selectedQuestId = activeTrack.QuestId;
                GUIUtility.ExitGUI();
            }
            if (isManual && ui.Button(copy.Ui("ui.quests.auto_track")))
            {
                onSetTrackedQuest?.Invoke(string.Empty);
                GUIUtility.ExitGUI();
            }
            ui.EndRow();
            ui.EndCard();

            // 2. Mode Switcher (Main Story vs Side Quests)
            ui.BeginRow();
            if (ui.Button($"{(!_showingSideQuests ? "▶ " : "")}{copy.Ui("ui.quests.main_tab")} ({mainDone}/{mainDetails.Count})"))
            {
                _showingSideQuests = false;
                GUIUtility.ExitGUI();
            }
            if (ui.Button($"{(_showingSideQuests ? "▶ " : "")}{copy.Ui("ui.quests.side_tab")} ({sideDone}/{sideStatuses.Count})"))
            {
                _showingSideQuests = true;
                GUIUtility.ExitGUI();
            }
            ui.EndRow();

            // 3. Expanded Hint Viewer Card (if selected)
            if (!string.IsNullOrEmpty(_selectedQuestId) &&
                QuestNavigationRules.FindQuestDetail(_selectedQuestId, snapshot, maxUnlocked, friendName, rivalName, out QuestHintDetail selected))
            {
                DrawHintCard(ui, copy, selected, snapshot.TrackedQuestId, activeTrack.QuestId, onSetTrackedQuest);
            }

            // 4. List Body
            if (!_showingSideQuests)
            {
                DrawMainList(ui, copy, mainDetails, activeTrack.QuestId, onSetTrackedQuest);
            }
            else
            {
                DrawSideList(ui, copy, sideStatuses, activeTrack.QuestId, onSetTrackedQuest);
            }
        }

        private void DrawHintCard(
            AdventurePanel ui,
            DemoCopy copy,
            in QuestHintDetail detail,
            string pinnedId,
            string activeId,
            Action<string> onSetTrackedQuest)
        {
            string statusTag = detail.Completed
                ? copy.Ui("ui.quests.status_done")
                : (detail.Unlocked ? copy.Ui("ui.quests.status_active") : copy.Ui("ui.quests.status_locked"));
            string statusBadgeCls = detail.Completed ? "badge-ok" : (detail.Unlocked ? "badge-info" : "badge-err");

            ui.Heading(copy.Ui("ui.quests.hints_heading"));
            ui.BeginCard(accent: true);
            ui.BeginRow();
            ui.Badge(statusTag.Trim('[', ']'), statusBadgeCls);
            ui.Label(detail.Title);
            ui.EndRow();
            if (!string.IsNullOrEmpty(detail.Summary))
            {
                ui.Label(detail.Summary);
            }
            ui.Label(copy.Ui("ui.quests.current_objective").Replace("{objective}", detail.CurrentObjective));
            ui.Label(copy.Ui("ui.quests.nav_location").Replace("{target}", detail.TargetLabel));
            for (int i = 0; i < detail.Hints.Count; i++)
            {
                ui.Label("・" + detail.Hints[i]);
            }

            bool isPinned = string.Equals(pinnedId, detail.QuestId, StringComparison.Ordinal);
            bool isActive = string.Equals(activeId, detail.QuestId, StringComparison.Ordinal);
            string trackLabel = isPinned
                ? copy.Ui("ui.quests.tracking")
                : (isActive ? copy.Ui("ui.quests.tracking_pin_btn") : copy.Ui("ui.quests.track_btn"));

            ui.BeginRow();
            if (ui.Button(trackLabel, !isPinned))
            {
                onSetTrackedQuest?.Invoke(detail.QuestId);
                GUIUtility.ExitGUI();
            }
            if (ui.Button(copy.Ui("ui.quests.hide_hints")))
            {
                _selectedQuestId = string.Empty;
                GUIUtility.ExitGUI();
            }
            ui.EndRow();
            ui.EndCard();
        }

        private void DrawMainList(
            AdventurePanel ui,
            DemoCopy copy,
            IReadOnlyList<QuestHintDetail> mains,
            string activeTrackId,
            Action<string> onSetTrackedQuest)
        {
            ui.Heading(copy.Ui("ui.quests.main_list_heading"));
            for (int i = 0; i < mains.Count; i++)
            {
                QuestHintDetail q = mains[i];
                bool isTracked = string.Equals(activeTrackId, q.QuestId, StringComparison.Ordinal);
                string badge = isTracked
                    ? copy.Ui("ui.quests.tracking")
                    : q.Completed ? copy.Ui("ui.quests.status_done") : (q.Unlocked ? copy.Ui("ui.quests.status_active") : copy.Ui("ui.quests.status_locked"));
                string badgeCls = isTracked ? "badge-warn" : (q.Completed ? "badge-ok" : (q.Unlocked ? "badge-info" : "badge-err"));

                ui.BeginCard(accent: isTracked);
                ui.BeginRow();
                ui.Badge(badge.Trim('[', ']'), badgeCls);
                ui.Label(q.Title);
                ui.EndRow();
                ui.Label(copy.Ui("ui.quests.current_objective").Replace("{objective}", $"{q.CurrentObjective} ({q.TargetLabel})"));
                ui.BeginRow();
                if (ui.Button(copy.Ui("ui.quests.view_hints")))
                {
                    _selectedQuestId = q.QuestId;
                    GUIUtility.ExitGUI();
                }
                if (ui.Button(isTracked ? copy.Ui("ui.quests.tracking") : copy.Ui("ui.quests.track_btn"), !isTracked))
                {
                    onSetTrackedQuest?.Invoke(q.QuestId);
                    GUIUtility.ExitGUI();
                }
                ui.EndRow();
                ui.EndCard();
            }
        }

        private void DrawSideList(
            AdventurePanel ui,
            DemoCopy copy,
            IReadOnlyList<SideQuestStatus> allSides,
            string activeTrackId,
            Action<string> onSetTrackedQuest)
        {
            ui.Heading(copy.Ui("ui.quests.side_filter_heading"));
            ui.Label(copy.Ui("ui.quests.search_prompt"));
            string nextSearch = ui.TextField("QuestSearch", _search);
            if (!string.Equals(nextSearch, _search, StringComparison.Ordinal))
            {
                _search = nextSearch;
                _sidePage = 0;
                GUIUtility.ExitGUI();
            }

            string[] statusNames =
            {
                copy.Ui("ui.quests.filter_all_status"),
                copy.Ui("ui.quests.status_active").Trim('[', ']'),
                copy.Ui("ui.quests.status_done").Trim('[', ']'),
                copy.Ui("ui.quests.status_locked").Trim('[', ']'),
            };
            ui.BeginRow();
            for (int s = 0; s < statusNames.Length; s++)
            {
                string label = (_statusFilter == s ? "● " : "") + statusNames[s];
                if (ui.Button(label))
                {
                    _statusFilter = s;
                    _sidePage = 0;
                    GUIUtility.ExitGUI();
                }
            }
            ui.EndRow();

            ui.BeginRow();
            if (ui.Button((_sideCategoryFilter == -1 ? "● " : "") + copy.Ui("ui.quests.filter_all_categories")))
            {
                _sideCategoryFilter = -1;
                _sidePage = 0;
                GUIUtility.ExitGUI();
            }
            for (int c = 0; c < 8; c++)
            {
                var cat = (SideQuestCategory)c;
                string label = (_sideCategoryFilter == c ? "● " : "") + SideQuestCatalog.CategoryDisplayName(cat);
                if (ui.Button(label))
                {
                    _sideCategoryFilter = c;
                    _sidePage = 0;
                    GUIUtility.ExitGUI();
                }
            }
            ui.EndRow();

            var filtered = new List<SideQuestStatus>(allSides.Count);
            for (int i = 0; i < allSides.Count; i++)
            {
                SideQuestStatus st = allSides[i];
                if (_sideCategoryFilter >= 0 && (int)st.Spec.Category != _sideCategoryFilter) continue;
                if (_statusFilter == 1 && (!st.Unlocked || st.Completed)) continue;
                if (_statusFilter == 2 && !st.Completed) continue;
                if (_statusFilter == 3 && (st.Unlocked || st.Completed)) continue;
                if (!string.IsNullOrEmpty(_search) && !MatchesSearch(st.Spec, _search)) continue;
                filtered.Add(st);
            }

            int totalPages = Math.Max(1, (filtered.Count + SidePageSize - 1) / SidePageSize);
            if (_sidePage >= totalPages) _sidePage = totalPages - 1;
            if (_sidePage < 0) _sidePage = 0;

            ui.BeginRow();
            if (ui.Button("◀", _sidePage > 0))
            {
                _sidePage--;
                GUIUtility.ExitGUI();
            }
            ui.Label(copy.Ui("ui.quests.page_info")
                .Replace("{page}", (_sidePage + 1).ToString())
                .Replace("{total}", totalPages.ToString())
                .Replace("{count}", filtered.Count.ToString())
                .Replace("{all}", allSides.Count.ToString()));
            if (ui.Button("▶", _sidePage + 1 < totalPages))
            {
                _sidePage++;
                GUIUtility.ExitGUI();
            }
            ui.EndRow();

            int start = _sidePage * SidePageSize;
            int end = Math.Min(filtered.Count, start + SidePageSize);
            for (int i = start; i < end; i++)
            {
                SideQuestStatus st = filtered[i];
                SideQuestSpec sp = st.Spec;
                bool isTracked = string.Equals(activeTrackId, sp.Id, StringComparison.Ordinal);
                string badge = isTracked
                    ? copy.Ui("ui.quests.tracking")
                    : st.Completed ? copy.Ui("ui.quests.status_done") : (st.Unlocked ? copy.Ui("ui.quests.status_available") : copy.Ui("ui.quests.status_locked"));
                string badgeCls = isTracked ? "badge-warn" : (st.Completed ? "badge-ok" : (st.Unlocked ? "badge-info" : "badge-err"));
                string kindText = copy.Ui(sp.IsMove ? "ui.quests.kind_move" : "ui.quests.kind_trait");
                string giverLine = copy.Ui("ui.quests.giver_line")
                    .Replace("{giver}", sp.GiverName)
                    .Replace("{settlement}", (sp.PreferredSettlementIndex + 1).ToString())
                    .Replace("{utility}", copy.Ui("utility." + sp.Utility));

                ui.BeginCard(accent: isTracked);
                ui.BeginRow();
                ui.Badge(badge.Trim('[', ']'), badgeCls);
                ui.Badge(SideQuestCatalog.CategoryDisplayName(sp.Category), "badge-info");
                ui.Label($"{sp.Title} ({kindText} {sp.StarRating}★ · {sp.AlignedElements})");
                ui.EndRow();
                ui.Label(giverLine);

                ui.BeginRow();
                if (ui.Button(copy.Ui("ui.quests.view_hints")))
                {
                    _selectedQuestId = sp.Id;
                    GUIUtility.ExitGUI();
                }
                bool canTrack = st.Unlocked && !st.Completed && !isTracked;
                if (ui.Button(isTracked ? copy.Ui("ui.quests.tracking") : copy.Ui("ui.quests.track_btn"), canTrack))
                {
                    onSetTrackedQuest?.Invoke(sp.Id);
                    GUIUtility.ExitGUI();
                }
                ui.EndRow();
                ui.EndCard();
            }

            if (filtered.Count == 0)
            {
                ui.Label(copy.Ui("ui.journal.empty"));
            }
        }

        private static bool MatchesSearch(in SideQuestSpec spec, string query)
        {
            return spec.Title.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                   spec.GiverName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                   spec.AlignedElements.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                   spec.Utility.ToString().IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                   spec.Id.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                   spec.CreatureLineId.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
