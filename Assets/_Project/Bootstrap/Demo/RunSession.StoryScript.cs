using System;
using System.Collections.Generic;
using Cosmimera.Lobby;
using Cosmimera.Save;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class RunSession
    {
        private sealed class StoryPlaybackStep
        {
            public readonly string SceneTitle;
            public readonly int SceneIndex;
            public readonly int SceneCount;
            public readonly StoryBeatDef Beat;

            public StoryPlaybackStep(string sceneTitle, int sceneIndex, int sceneCount, StoryBeatDef beat)
            {
                SceneTitle = sceneTitle;
                SceneIndex = sceneIndex;
                SceneCount = sceneCount;
                Beat = beat;
            }
        }

        private StoryCastContext BuildStoryCastContext()
        {
            LobbySave save = _setup.Services?.Save;
            string protagonist = save?.CharacterId ?? _setup.PlayerCharacterId;
            string friend = save?.FriendId ?? _setup.FriendId;
            string rival = save?.RivalId ?? _setup.RivalId;
            return new StoryCastContext(protagonist, friend, rival, friend);
        }

        private HashSet<string> ActiveStoryFlags()
        {
            LobbySave save = _setup.Services?.Save;
            var flags = new HashSet<string>(StringComparer.Ordinal);
            if (save != null)
            {
                IReadOnlyList<string> events = save.CompletedStoryEventsSnapshot();
                for (int i = 0; i < events.Count; i++)
                {
                    flags.Add(events[i]);
                }

                if (save.TutorialDone) flags.Add(StoryFlags.NewGameStart);
                if (save.FoodQuestDone) flags.Add(StoryFlags.Ch01S03FoodQuestDone);
                if (save.MigratoryReturnDone)
                {
                    flags.Add(StoryFlags.Ch03S02MigratoryLearned);
                    flags.Add(StoryFlags.KeyMigratoryReturn);
                }

                if (save.CradleFriendDuelDone)
                {
                    flags.Add(StoryFlags.Ch03S03CradleReunionDone);
                    flags.Add(StoryFlags.Sys2v2FollowersUnlocked);
                }

                if (save.WeaponQuestDone) flags.Add(StoryFlags.Ch04A2WeaponChainDone);
                if (save.ArmorQuestDone)
                {
                    flags.Add(StoryFlags.Ch04B2ArmorChainDone);
                    flags.Add(StoryFlags.SysVesselConvertUnlocked);
                }

                if (save.RivalQuestDone || save.NgPlusUnlocked)
                {
                    flags.Add(StoryFlags.StoryPart1Cleared);
                    flags.Add(StoryFlags.Ch07S05VeilShattered);
                    flags.Add(StoryFlags.FollowerRivalUnlocked);
                }
            }
            else if (_setup.TutorialDone)
            {
                flags.Add(StoryFlags.NewGameStart);
            }

            return flags;
        }

        private void RecordStoryFlagsOnSave(IReadOnlyList<string> flags)
        {
            if (flags == null || flags.Count == 0)
            {
                return;
            }

            LobbySave save = _setup.Services?.Save;
            if (save == null)
            {
                return;
            }

            LobbySave candidate = save.Clone();
            bool changed = false;
            for (int i = 0; i < flags.Count; i++)
            {
                if (StoryFlagRegistry.IsKnown(flags[i]) && StoryFlagLedger.Set(candidate, flags[i]))
                {
                    changed = true;
                }
            }

            if (changed && _setup.Services.CommitSave(candidate, out _))
            {
                RebuildActiveUtilities();
                InvalidateNavigationCache();
            }
        }

        private void RecordStoryFlagSingle(string flagId)
        {
            LobbySave save = _setup.Services?.Save;
            if (save == null || !StoryFlagRegistry.IsKnown(flagId))
            {
                return;
            }

            LobbySave candidate = save.Clone();
            if (StoryFlagLedger.Set(candidate, flagId) && _setup.Services.CommitSave(candidate, out _))
            {
                InvalidateNavigationCache();
            }
        }

        private void RecordTrialStoryFlags(string terrainId)
        {
            if (string.IsNullOrEmpty(terrainId))
            {
                return;
            }

            string eventId = "trial_" + terrainId;
            LobbySave save = _setup.Services?.Save;
            if (save == null)
            {
                return;
            }

            LobbySave candidate = save.Clone();
            if (StoryFlagLedger.RecordEvent(candidate, eventId))
            {
                _setup.Services.CommitSave(candidate, out _);
                InvalidateNavigationCache();
            }
        }

        internal void OpenStoryScriptOverlay(
            StoryScriptDef script,
            Action onCompleted = null,
            string finishButtonLabel = null,
            bool persistFlagsOnFinish = true,
            Action<(string label, Action action)[]> customFinishChoices = null)
        {
            if (script == null)
            {
                onCompleted?.Invoke();
                return;
            }

            var steps = new List<StoryPlaybackStep>();
            for (int s = 0; s < script.Scenes.Count; s++)
            {
                StorySceneDef scene = script.Scenes[s];
                for (int b = 0; b < scene.Beats.Count; b++)
                {
                    steps.Add(new StoryPlaybackStep(scene.Title, s + 1, script.Scenes.Count, scene.Beats[b]));
                }
            }

            if (steps.Count == 0)
            {
                if (persistFlagsOnFinish)
                {
                    RecordStoryFlagsOnSave(script.CompletionFlags);
                }

                onCompleted?.Invoke();
                return;
            }

            StoryCastContext cast = BuildStoryCastContext();
            OpenServiceOverlay();
            RenderStoryStep(script, steps, 0, cast, onCompleted, finishButtonLabel, persistFlagsOnFinish, customFinishChoices);
        }

        private void RenderStoryStep(
            StoryScriptDef script,
            List<StoryPlaybackStep> steps,
            int index,
            StoryCastContext cast,
            Action onCompleted,
            string finishButtonLabel,
            bool persistFlagsOnFinish,
            Action<(string label, Action action)[]> customFinishChoices)
        {
            if (index < 0 || index >= steps.Count)
            {
                if (persistFlagsOnFinish)
                {
                    RecordStoryFlagsOnSave(script.CompletionFlags);
                }

                CloseServiceOverlay();
                onCompleted?.Invoke();
                return;
            }

            StoryPlaybackStep step = steps[index];
            StoryBeatDef beat = step.Beat;
            StoryResolvedLine line = StoryScriptResolver.ResolveBeat(beat, cast);

            string title = $"{script.Code}｜{script.Title}";
            string subtitle = $"{step.SceneTitle}（場次 {step.SceneIndex}/{step.SceneCount} · 第 {index + 1}/{steps.Count} 句）";
            _serviceOverlay.Show(title, subtitle);

            Texture2D portrait = ResolveStoryCharacterPortrait(line.SpeakerCharacterId, line.Speaker);
            string body = string.IsNullOrEmpty(line.Stage)
                ? line.Body
                : $"（{line.Stage}）\n{line.Body}";

            if (beat.Kind == StoryBeatKind.Choice && beat.Options.Count > 0)
            {
                var choices = new (string, Action, bool, bool)[beat.Options.Count];
                for (int i = 0; i < beat.Options.Count; i++)
                {
                    StoryBeatOption opt = beat.Options[i];
                    int optIndex = i;
                    choices[i] = (opt.Label, () =>
                    {
                        var inserted = new List<StoryPlaybackStep>(opt.Beats.Count);
                        for (int k = 0; k < opt.Beats.Count; k++)
                        {
                            inserted.Add(new StoryPlaybackStep(step.SceneTitle, step.SceneIndex, step.SceneCount, opt.Beats[k]));
                        }

                        steps.InsertRange(index + 1, inserted);
                        RenderStoryStep(script, steps, index + 1, cast, onCompleted, finishButtonLabel, persistFlagsOnFinish, customFinishChoices);
                    }, true, optIndex == 0);
                }

                _serviceOverlay.AddChoiceDialog("劇情選擇", string.IsNullOrEmpty(body) ? "請選擇回應：" : body, portrait, choices);
            }
            else
            {
                _serviceOverlay.AddDialogueBox(line.Speaker, body, portrait);
            }

            bool isLast = index == steps.Count - 1;
            if (isLast)
            {
                if (customFinishChoices != null)
                {
                    customFinishChoices(Array.Empty<(string, Action)>());
                }
                else
                {
                    string doneLabel = string.IsNullOrEmpty(finishButtonLabel) ? "完成本段劇本" : finishButtonLabel;
                    _serviceOverlay.AddFooterButton(doneLabel, () =>
                    {
                        if (persistFlagsOnFinish)
                        {
                            RecordStoryFlagsOnSave(script.CompletionFlags);
                        }

                        CloseServiceOverlay();
                        onCompleted?.Invoke();
                    }, true);
                }
            }
            else
            {
                if (beat.Kind != StoryBeatKind.Choice)
                {
                    _serviceOverlay.AddFooterButton("下一句", () =>
                        RenderStoryStep(script, steps, index + 1, cast, onCompleted, finishButtonLabel, persistFlagsOnFinish, customFinishChoices), true);
                }

                _serviceOverlay.AddFooterButton("略過至段尾", () =>
                {
                    int nextChoice = steps.Count - 1;
                    for (int i = index + 1; i < steps.Count; i++)
                    {
                        if (steps[i].Beat.Kind == StoryBeatKind.Choice)
                        {
                            nextChoice = i;
                            break;
                        }
                    }

                    RenderStoryStep(script, steps, nextChoice, cast, onCompleted, finishButtonLabel, persistFlagsOnFinish, customFinishChoices);
                }, false);
            }

            _serviceOverlay.AddFooterButton(_copy.Ui("ui.journal.close"), CloseServiceOverlay, false);
        }

        private Texture2D ResolveStoryCharacterPortrait(string characterId, string speaker)
        {
            if (!string.IsNullOrEmpty(characterId))
            {
                Texture2D byId = Thumbnails()?.GetCharacter(characterId);
                if (byId != null)
                {
                    return byId;
                }
            }

            return ResolveStorySpeakerPortrait(speaker);
        }

        internal void OpenStoryScriptLibraryOverlay(string filterPart = null)
        {
            StoryScriptCatalog catalog = StoryScriptRuntime.Catalog;
            OpenServiceOverlay();
            if (catalog == null)
            {
                _serviceOverlay.Show("劇本圖書館", "尚未載入 Story/story_scripts.json。");
                _serviceOverlay.AddFooterButton(_copy.Ui("ui.journal.close"), CloseServiceOverlay, false);
                return;
            }

            HashSet<string> activeFlags = ActiveStoryFlags();
            int completed = 0;
            for (int i = 0; i < catalog.All.Count; i++)
            {
                if (StoryScriptProgression.IsCompleted(catalog.All[i], activeFlags))
                {
                    completed++;
                }
            }

            _serviceOverlay.Show(
                $"劇本圖書館（全 {catalog.All.Count} 篇 · 已讀 {completed} 篇）",
                "可隨時回顧任一主線、二週目贖罪、跨章支線或宿緣彩蛋劇本。");

            _serviceOverlay.AddChoiceDialog(
                "分類篩選",
                string.IsNullOrEmpty(filterPart) ? "目前顯示：全部劇本" : $"目前篩選：{StoryPartLabel(filterPart)}",
                null,
                ("全部", () => OpenStoryScriptLibraryOverlay(null), true, string.IsNullOrEmpty(filterPart)),
                ("一週目主線", () => OpenStoryScriptLibraryOverlay("part1"), true, filterPart == "part1"),
                ("二週目後日談", () => OpenStoryScriptLibraryOverlay("part2"), true, filterPart == "part2"),
                ("跨章支線", () => OpenStoryScriptLibraryOverlay("side"), true, filterPart == "side"),
                ("宿緣彩蛋", () => OpenStoryScriptLibraryOverlay("egg"), true, filterPart == "egg"));

            for (int i = 0; i < catalog.All.Count; i++)
            {
                StoryScriptDef script = catalog.All[i];
                if (!string.IsNullOrEmpty(filterPart) && script.Part != filterPart)
                {
                    continue;
                }

                bool done = StoryScriptProgression.IsCompleted(script, activeFlags);
                bool ready = StoryScriptProgression.ArePrerequisitesMet(script, activeFlags);
                string status = done ? "已完成" : ready ? "可進行" : "未解鎖（可預覽）";
                string desc = $"{script.Chapter} · {status} · {script.Scenes.Count} 場次";
                StoryScriptDef captured = script;
                _serviceOverlay.AddCard(
                    $"{script.Code}｜{script.Title}",
                    desc,
                    done ? "重播" : "播放",
                    () => OpenStoryScriptOverlay(captured, () => OpenStoryScriptLibraryOverlay(filterPart), "返回劇本庫", persistFlagsOnFinish: ready));
            }

            _serviceOverlay.AddFooterButton(_copy.Ui("ui.journal.close"), CloseServiceOverlay, false);
        }

        private void PlayLinkedStoryThen(string legacyEventId, Action onCompleted)
        {
            StoryScriptDef script = StoryScriptRuntime.Catalog?.FindByLegacyEvent(legacyEventId);
            if (script == null)
            {
                onCompleted?.Invoke();
                return;
            }

            OpenStoryScriptOverlay(script, onCompleted, finishButtonLabel: "完成並推進主線");
        }

        private void OpenMainWorldNpcOverlayByIndex(int settlementIndex)
        {
            for (int i = 0; i < _mainWorldNpcs.Count; i++)
            {
                SettlementNpcPlacement p = _mainWorldNpcs[i].Placement;
                if (p.SettlementIndex == settlementIndex && p.Role == SettlementNpcRole.QuestGuide)
                {
                    OpenMainWorldNpcOverlay(p);
                    return;
                }
            }

            CloseServiceOverlay();
        }

        private static string StoryPartLabel(string part) => part switch
        {
            "part1" => "一週目主線",
            "part2" => "二週目後日談",
            "side" => "跨章支線",
            "egg" => "宿緣彩蛋",
            _ => "全部",
        };
    }
}
