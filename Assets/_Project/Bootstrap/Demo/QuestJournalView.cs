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

            // 1. Active Navigation Header
            ui.Heading(copy.Ui("ui.journal.tab.Quests"));
            string pinnedMode = string.IsNullOrEmpty(snapshot.TrackedQuestId) ? "自動主線追蹤" : "手動指定導航";
            ui.Label($"[{pinnedMode}] {activeTrack.Title}");
            ui.Label($"當前目標：{activeTrack.CurrentObjective}");
            if (!string.IsNullOrEmpty(activeTrack.TargetLabel))
            {
                string navLine = string.IsNullOrEmpty(currentNavSummary)
                    ? $"導航地點：{activeTrack.TargetLabel}"
                    : $"導航地點：{activeTrack.TargetLabel} · {currentNavSummary}";
                ui.Label(navLine);
            }

            ui.BeginRow();
            if (ui.Button("查看目前導航提示"))
            {
                _selectedQuestId = activeTrack.QuestId;
                GUIUtility.ExitGUI();
            }
            if (!string.IsNullOrEmpty(snapshot.TrackedQuestId) && ui.Button(copy.Ui("ui.quests.auto_track")))
            {
                onSetTrackedQuest?.Invoke(string.Empty);
                GUIUtility.ExitGUI();
            }
            ui.EndRow();

            // 2. Mode Switcher (Main Story vs Side Quests)
            ui.Heading($"{copy.Ui("ui.quests.main_tab")} ({mainDone}/{mainDetails.Count}) · {copy.Ui("ui.quests.side_tab")} ({sideDone}/{sideStatuses.Count})");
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
                DrawSideList(ui, copy, sideStatuses, snapshot, maxUnlocked, activeTrack.QuestId, onSetTrackedQuest);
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
            string statusTag = detail.Completed ? "[已完成]" : (detail.Unlocked ? "[進行中]" : "[未解鎖]");
            ui.Heading($"{copy.Ui("ui.quests.hints_heading")} — {statusTag} {detail.Title}");
            if (!string.IsNullOrEmpty(detail.Summary))
            {
                ui.Label(detail.Summary);
            }
            ui.Label($"當前推進：{detail.CurrentObjective}");
            ui.Label($"導航目標：{detail.TargetLabel}");
            for (int i = 0; i < detail.Hints.Count; i++)
            {
                ui.Label("・" + detail.Hints[i]);
            }

            bool isPinned = string.Equals(pinnedId, detail.QuestId, StringComparison.Ordinal);
            bool isActive = string.Equals(activeId, detail.QuestId, StringComparison.Ordinal);
            ui.BeginRow();
            if (ui.Button(isPinned ? copy.Ui("ui.quests.tracking") : (isActive ? "★ 導航中（鎖定此項）" : copy.Ui("ui.quests.track_btn")), !isPinned))
            {
                onSetTrackedQuest?.Invoke(detail.QuestId);
                GUIUtility.ExitGUI();
            }
            if (ui.Button("收合提示"))
            {
                _selectedQuestId = string.Empty;
                GUIUtility.ExitGUI();
            }
            ui.EndRow();
        }

        private void DrawMainList(
            AdventurePanel ui,
            DemoCopy copy,
            IReadOnlyList<QuestHintDetail> mains,
            string activeTrackId,
            Action<string> onSetTrackedQuest)
        {
            ui.Heading($"{copy.Ui("ui.quests.main_tab")}清單");
            for (int i = 0; i < mains.Count; i++)
            {
                QuestHintDetail q = mains[i];
                bool isTracked = string.Equals(activeTrackId, q.QuestId, StringComparison.Ordinal);
                string badge = isTracked ? "[導航中]" : q.Completed ? "[已完成]" : (q.Unlocked ? "[進行中]" : "[未解鎖]");
                ui.Label($"{badge} {q.Title}\n  目標：{q.CurrentObjective}（{q.TargetLabel}）");
                ui.BeginRow();
                if (ui.Button("查看提示"))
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
            }
        }

        private void DrawSideList(
            AdventurePanel ui,
            DemoCopy copy,
            IReadOnlyList<SideQuestStatus> allSides,
            StoryProgressSnapshot snapshot,
            PlanetSize maxUnlocked,
            string activeTrackId,
            Action<string> onSetTrackedQuest)
        {
            ui.Heading($"{copy.Ui("ui.quests.side_tab")}篩選");
            ui.Label("搜尋支線名稱／角色／屬性／技能 ID：");
            string nextSearch = ui.TextField("QuestSearch", _search);
            if (!string.Equals(nextSearch, _search, StringComparison.Ordinal))
            {
                _search = nextSearch;
                _sidePage = 0;
                GUIUtility.ExitGUI();
            }

            // Status filter
            string[] statusNames = { "全部狀態", "進行中", "已完成", "未解鎖" };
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

            // Category filter
            ui.BeginRow();
            if (ui.Button((_sideCategoryFilter == -1 ? "● " : "") + "全部分類"))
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
            ui.Label($"第 {_sidePage + 1}/{totalPages} 頁 · 符合 {filtered.Count} / {allSides.Count} 項");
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
                string badge = isTracked ? "[導航中]" : st.Completed ? "[已完成]" : (st.Unlocked ? "[可接取]" : "[未解鎖]");
                string kindText = sp.IsMove ? "主動" : "被動";
                ui.Label(
                    $"{badge} [{SideQuestCatalog.CategoryDisplayName(sp.Category)}] {sp.Title}（{kindText} {sp.StarRating}★ · {sp.AlignedElements}）\n" +
                    $"  委託人：{sp.GiverName} ｜ 地點：{sp.PreferredSettlementIndex + 1} 號聚落周邊 ｜ 能力：{sp.Utility}");

                ui.BeginRow();
                if (ui.Button("查看提示"))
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
