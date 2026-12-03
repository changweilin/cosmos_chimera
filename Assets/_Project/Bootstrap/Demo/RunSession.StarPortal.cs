using System;
using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.Core.Random;
using Cosmimera.Crafting;
using Cosmimera.Creatures;
using Cosmimera.GameData;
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
        private int _starPortalTab;
        private string _portalError = string.Empty;
        private int _managingHomesteadId;
        private int _confirmLiberateHomesteadId;
        private readonly List<StarRiftEntry> _portalRifts = new List<StarRiftEntry>();
        private ulong _portalRollCounter;

        internal bool ReadStarPortalInput()
        {
            if (_portalAction != null && _portalAction.WasPressedThisFrame())
            {
                if (_journal == null && _creatureBox == null && _interactTarget < 0 && !_serviceOverlayOpen)
                {
                    TryOpenSafeZoneStarPortal();
                    return true;
                }
            }

            if (_homesteadBuildAction != null && _homesteadBuildAction.WasPressedThisFrame())
            {
                if (_setup != null && _setup.IsHomesteadPlanet &&
                    _journal == null && _creatureBox == null && _interactTarget < 0 && !_serviceOverlayOpen)
                {
                    ToggleHomesteadBuildMode();
                    return true;
                }
            }

            return false;
        }

        internal bool TryOpenSafeZoneStarPortal(int initialTab = -1)
        {
            if (_setup?.Services == null || !_started || _ended || _interactTarget >= 0 || _serviceOverlayOpen)
            {
                return false;
            }

            bool inCombat = _team != null && _team.InCombat;
            bool inTrainerBattle = _encounter != null && (_encounter.HasActiveTrainerBattle || _activeEncounterTrainerId >= 0);
            bool inIndoorDungeon = _trial != null && _trial.Inside;
            CreatureBoxAccessRefusal refusal = HomesteadSlotPolicy.EvaluateStarPortalAccess(
                IsPlayerInInhabitedSettlement(),
                inCombat,
                inTrainerBattle,
                inIndoorDungeon,
                _setup.IsBeginnerQuest);
            if (refusal != CreatureBoxAccessRefusal.None)
            {
                Toast(_copy.Ui("ui.portal.refusal." + refusal));
                return false;
            }

            if (_journal != null)
            {
                CloseJournal();
            }

            if (initialTab == 0 || initialTab == 1)
            {
                _starPortalTab = initialTab;
            }

            _portalError = string.Empty;
            _managingHomesteadId = 0;
            _confirmLiberateHomesteadId = 0;
            OpenStarPortalOverlay();
            return true;
        }

        private void EnsurePortalRifts()
        {
            _portalRifts.Clear();
            if (_setup.IsLobbyPlanet && _starRifts.Count > 0)
            {
                _portalRifts.AddRange(_starRifts);
                return;
            }

            List<PlanetTypeDef> types = _setup.Services != null
                ? _setup.Services.SelectablePlanetTypes()
                : BuildFallbackSelectableTypes();
            if (types.Count == 0)
            {
                return;
            }

            LobbySave save = _setup.Services?.Save;
            PlanetSize maxUnlocked = ResolveUnlockedPlanetSize(save);
            CreatureStage storyCap = StarSelectRules.MaxBossStageForSize(maxUnlocked);
            CreatureStage levelCap = _progression.MaxBossStage(_progression.PlayerLevelOf(_playerExp));
            CreatureStage maxBossStage = (int)storyCap < (int)levelCap ? storyCap : levelCap;

            List<StarRiftEntry> generated = StarRiftRules.GenerateRifts(
                LobbyPlanet.Seed,
                _riftRefreshEpoch,
                maxUnlocked,
                maxBossStage,
                types,
                Array.Empty<float3>(),
                LobbyPlanet.RadiusM);
            for (int i = 0; i < generated.Count; i++)
            {
                StarRiftEntry entry = generated[i];
                bool cleared = _riftRefreshEpoch == _setup.RiftRefreshEpoch &&
                               _setup.ClearedRiftIndices != null &&
                               ContainsInt(_setup.ClearedRiftIndices, entry.RiftIndex);
                _portalRifts.Add(entry.WithCleared(cleared));
            }
        }

        private void OpenStarPortalOverlay()
        {
            OpenServiceOverlay();
            if (_managingHomesteadId > 0)
            {
                BuildHomesteadManageOverlay(_managingHomesteadId);
                return;
            }

            LobbySave save = _setup.Services?.Save;
            bool ngPlus = save != null && save.NgPlusUnlocked;
            string tabSwitchLabel = _starPortalTab == 0
                ? _copy.Ui("ui.portal.switch_to_homestead")
                : _copy.Ui("ui.portal.switch_to_rifts");
            string subtitle = string.IsNullOrEmpty(_portalError)
                ? (_starPortalTab == 0
                    ? _copy.Ui("ui.portal.subtitle_rifts")
                    : _copy.Ui("ui.portal.subtitle_homestead"))
                : _portalError;

            _serviceOverlay.Show(
                _copy.Ui("ui.portal.title"),
                subtitle,
                tabSwitchLabel,
                () =>
                {
                    _starPortalTab = _starPortalTab == 0 ? 1 : 0;
                    _portalError = string.Empty;
                    _confirmLiberateHomesteadId = 0;
                    OpenStarPortalOverlay();
                });

            if (_starPortalTab == 0)
            {
                DrawPortalRandomPlanetsTab(save);
            }
            else
            {
                DrawPortalHomesteadsTab(save, ngPlus);
            }

            if (_setup.IsHomesteadPlanet)
            {
                _serviceOverlay.AddFooterButton(_copy.Ui("ui.homestead.return_lobby"), () =>
                {
                    _outcome.TravelToLobbyPlanet = true;
                    CloseServiceOverlay();
                    End(true, false);
                }, false);
            }

            _serviceOverlay.AddFooterButton(_copy.Ui("ui.journal.close"), CloseServiceOverlay, true);
        }

        private void DrawPortalRandomPlanetsTab(LobbySave save)
        {
            EnsurePortalRifts();
            for (int i = 0; i < _portalRifts.Count; i++)
            {
                StarRiftEntry rift = _portalRifts[i];
                if (rift.Cleared) continue;
                int stars = StarRiftRules.StarRating(rift.Size);
                string starsStr = new string('★', stars);
                string sizeLabel = _copy.Ui("ui.star_select.size_" + rift.Size.ToString().ToLowerInvariant());
                string bossLabel = _copy.Ui("ui.stage." + rift.BossStage.ToString().ToLowerInvariant());
                string planetName = _copy.PlanetName(rift.PlanetTypeId, rift.Seed);
                MaterialStack cost = StarSelectRules.LaunchCost(rift.Size, rift.MainElement);
                int held = save?.Materials.Count(cost.Key) ?? 0;

                var elemDesc = new System.Text.StringBuilder();
                for (int s = 0; s < rift.Elements.Shares.Count; s++)
                {
                    if (s > 0) elemDesc.Append(" / ");
                    PlanetElementShare sh = rift.Elements.Shares[s];
                    elemDesc.Append(_copy.Element(sh.Element.ToString())).Append(' ').Append(sh.Percent).Append('%');
                }

                StarRiftEntry captured = rift;
                _serviceOverlay.AddActionCard(
                    $"{starsStr} {planetName}（{_copy.Planet(rift.PlanetTypeId)}）",
                    $"規模：{sizeLabel} · BOSS 階段：{bossLabel}\n" +
                    $"屬性分佈：{elemDesc}\n" +
                    $"所需元素素材：{_copy.Material(cost.Key)} ×{cost.Qty}（持有：{held}）\n" +
                    $"Seed：{rift.Seed}",
                    (_copy.Ui("ui.star_rift.launch"), () => LaunchPortalRift(captured), held >= cost.Qty, true));
            }

            List<PlanetTypeDef> selectable = _setup.Services != null
                ? _setup.Services.SelectablePlanetTypes()
                : BuildFallbackSelectableTypes();
            if (selectable.Count > 0)
            {
                _customPlanetTypeIndex = Mathf.Clamp(_customPlanetTypeIndex, 0, selectable.Count - 1);
                PlanetTypeDef customType = selectable[_customPlanetTypeIndex];
                _serviceOverlay.AddSeedInputCard(
                    _copy.Ui("ui.star_rift.custom_seed"),
                    $"輸入自訂 Seed 並選擇星球類型（目前：{_copy.Planet(customType.Id)}）；出發仍依實際尺寸與主屬性消耗元素素材。",
                    _customSeedInput,
                    val => _customSeedInput = val,
                    $"切換類型：{_copy.Planet(customType.Id)}",
                    () =>
                    {
                        _customPlanetTypeIndex = (_customPlanetTypeIndex + 1) % selectable.Count;
                        OpenStarPortalOverlay();
                    },
                    "以此 Seed 啟動星隙",
                    () =>
                    {
                        if (!ulong.TryParse((_customSeedInput ?? string.Empty).Trim(), out ulong parsedSeed) || parsedSeed == 0UL)
                        {
                            _portalError = "請輸入大於 0 的有效整數 Seed。";
                            OpenStarPortalOverlay();
                            return;
                        }

                        PlanetSize maxUnlocked = ResolveUnlockedPlanetSize(save);
                        CreatureStage storyCap = StarSelectRules.MaxBossStageForSize(maxUnlocked);
                        CreatureStage levelCap = _progression.MaxBossStage(_progression.PlayerLevelOf(_playerExp));
                        CreatureStage maxBossStage = (int)storyCap < (int)levelCap ? storyCap : levelCap;

                        if (!StarRiftRules.TryBuildCustomSeedRift(parsedSeed, customType, maxUnlocked, maxBossStage,
                                out StarRiftEntry customRift))
                        {
                            _portalError = "此 Seed 或星球類型無效。";
                            OpenStarPortalOverlay();
                            return;
                        }

                        LaunchPortalRift(customRift);
                    });
            }
        }

        private void LaunchPortalRift(StarRiftEntry rift)
        {
            PlanetTypeDef planetType = _setup.Services?.FindPlanetType(rift.PlanetTypeId);
            if (planetType == null || _setup.Services == null)
            {
                _portalError = "無法解析目標星球類型";
                OpenStarPortalOverlay();
                return;
            }

            if (!_setup.Services.TryPayForStarRift(rift, planetType, out string err))
            {
                _portalError = err;
                OpenStarPortalOverlay();
                return;
            }

            _outcome.PendingStarRiftLaunch = rift;
            _outcome.PendingStarRiftPlanetType = planetType;
            _outcome.NewRiftRefreshEpoch = _riftRefreshEpoch;
            CloseServiceOverlay();
            End(true, false);
        }

        private void DrawPortalHomesteadsTab(LobbySave save, bool ngPlus)
        {
            if (!ngPlus || save == null)
            {
                _serviceOverlay.AddCard(
                    _copy.Ui("ui.homestead.locked_title"),
                    _copy.Ui("ui.homestead.locked_body"));
                return;
            }

            int unlocked = save.UnlockedHomesteadSlotCount();
            _serviceOverlay.AddCard(
                _copy.Ui("ui.homestead.slots_header")
                    .Replace("{used}", save.Homesteads.Count.ToString())
                    .Replace("{unlocked}", unlocked.ToString())
                    .Replace("{max}", HomesteadPlanet.MaxHomesteadSlots.ToString()),
                _copy.Ui("ui.homestead.slots_hint"));

            if (save.Homesteads.Count == 0)
            {
                _serviceOverlay.AddCard(
                    _copy.Ui("ui.homestead.empty_title"),
                    _copy.Ui("ui.homestead.empty_body"));
                return;
            }

            for (int i = 0; i < save.Homesteads.Count; i++)
            {
                HomesteadPlanet h = save.Homesteads[i];
                bool here = _setup.IsHomesteadPlanet && _setup.HomesteadId == h.HomesteadId;
                bool peaceful = h.IsGuardianPresent;
                OwnedCreature guardian = save.Get(h.GuardianBossInstanceId);
                string guardianName = _copy.Name(guardian.SpeciesId);
                string sizeLabel = _copy.Ui("ui.star_select.size_" + h.Size.ToString().ToLowerInvariant());
                string peaceBadge = peaceful
                    ? _copy.Ui("ui.homestead.peace_on")
                    : _copy.Ui("ui.homestead.peace_off");

                CountHomesteadJobs(h, out int hatchers, out int producers, out int builders);
                string body =
                    $"類型：{_copy.Planet(h.PlanetTypeId)} · 規模：{sizeLabel} · 主屬性：{_copy.Element(h.MainElement.ToString())}\n" +
                    $"鎮守 BOSS：{guardianName}（{peaceBadge}）\n" +
                    $"駐守宙獸：{h.Assignments.Count}/{HomesteadPlanet.MaxStationedCreatures}（孵蛋 {hatchers} · 生產 {producers} · 建造 {builders}）\n" +
                    $"沙盒物件：{h.PlacedItems.Count}/{HomesteadPlanet.MaxPlacedItems} · 待領物資：元素 {h.PendingMaterials.Count} 種 / 素材 {h.PendingCraftItems.Count} 種";

                HomesteadPlanet captured = h;
                if (_confirmLiberateHomesteadId == h.HomesteadId)
                {
                    _serviceOverlay.AddActionCard(
                        $"確認解放「{h.DisplayName}」？",
                        "解放後家園建築與地形進駐將清除，鎮守 BOSS 與所有駐守宙獸會安全保留在宙獸盒子中。",
                        ("確認解放家園", () =>
                        {
                            LobbySave candidate = save.Clone();
                            candidate.LiberateHomestead(captured.HomesteadId);
                            if (!_setup.Services.CommitSave(candidate, out string err))
                            {
                                _portalError = err;
                            }
                            else
                            {
                                _confirmLiberateHomesteadId = 0;
                                if (_setup.IsHomesteadPlanet && _setup.HomesteadId == captured.HomesteadId)
                                {
                                    _outcome.TravelToLobbyPlanet = true;
                                    CloseServiceOverlay();
                                    End(true, false);
                                    return;
                                }
                            }
                            OpenStarPortalOverlay();
                        }, true, true),
                        ("取消", () =>
                        {
                            _confirmLiberateHomesteadId = 0;
                            OpenStarPortalOverlay();
                        }, true, false));
                }
                else
                {
                    _serviceOverlay.AddActionCard(
                        here ? $"{h.DisplayName}（目前所在）" : h.DisplayName,
                        body,
                        (here ? "目前已在星內" : _copy.Ui("ui.homestead.enter_btn"), () =>
                        {
                            _outcome.PendingHomesteadVisitId = captured.HomesteadId;
                            CloseServiceOverlay();
                            End(true, false);
                        }, !here, true),
                        (_copy.Ui("ui.homestead.manage_btn"), () =>
                        {
                            _managingHomesteadId = captured.HomesteadId;
                            _confirmLiberateHomesteadId = 0;
                            _portalError = string.Empty;
                            OpenStarPortalOverlay();
                        }, true, false),
                        (_copy.Ui("ui.homestead.liberate_btn"), () =>
                        {
                            _confirmLiberateHomesteadId = captured.HomesteadId;
                            OpenStarPortalOverlay();
                        }, true, false));
                }
            }
        }

        private void BuildHomesteadManageOverlay(int homesteadId)
        {
            LobbySave save = _setup.Services?.Save;
            HomesteadPlanet h = save?.FindHomestead(homesteadId);
            if (save == null || h == null)
            {
                _managingHomesteadId = 0;
                OpenStarPortalOverlay();
                return;
            }

            bool peaceful = h.IsGuardianPresent;
            OwnedCreature guardian = save.Get(h.GuardianBossInstanceId);
            string guardianName = _copy.Name(guardian.SpeciesId);
            string subtitle = string.IsNullOrEmpty(_portalError)
                ? (peaceful ? _copy.Ui("ui.homestead.peace_on") : _copy.Ui("ui.homestead.peace_off"))
                : _portalError;

            _serviceOverlay.Show(
                $"家園管理 · {h.DisplayName}",
                subtitle,
                "返回家園清單",
                () =>
                {
                    _managingHomesteadId = 0;
                    _portalError = string.Empty;
                    OpenStarPortalOverlay();
                });

            bool canStationGuardian = !(save.Party.Count == 1 && save.Party[0] == h.GuardianBossInstanceId);
            _serviceOverlay.AddActionCard(
                $"鎮守 BOSS：{guardianName}",
                peaceful
                    ? "鎮守 BOSS 目前駐守於此家園，星內所有野生宙獸均不會主動攻擊。"
                    : "鎮守 BOSS 目前不在家園（位於隊伍／盒子／其他位置），星內野生宙獸會恢復主動攻擊！",
                (peaceful ? "調回宙獸盒子（解除和平）" : "派駐鎮守（啟用和平）", () =>
                {
                    LobbySave candidate = save.Clone();
                    if (peaceful)
                    {
                        candidate.UnassignCreatureFromHomestead(h.GuardianBossInstanceId);
                    }
                    else
                    {
                        candidate.AssignCreatureToHomestead(h.HomesteadId, h.GuardianBossInstanceId, HomesteadJob.Idle);
                    }

                    CommitPortalSave(candidate);
                }, peaceful || canStationGuardian, true),
                ("開啟宙獸盒子（配裝／組隊）", () =>
                {
                    CloseServiceOverlay();
                    TryOpenCreatureBox();
                }, true, false));

            // Pending production card
            var prodText = new System.Text.StringBuilder();
            if (h.PendingMaterials.Count == 0 && h.PendingCraftItems.Count == 0)
            {
                prodText.Append("目前無待領取的生產物資（指派「生產」宙獸並經過結算或休息後產出）。");
            }
            else
            {
                for (int i = 0; i < h.PendingMaterials.Count; i++)
                {
                    if (i > 0) prodText.Append(" · ");
                    prodText.Append(_copy.Material(h.PendingMaterials[i].Key)).Append(" ×").Append(h.PendingMaterials[i].Qty);
                }
                for (int i = 0; i < h.PendingCraftItems.Count; i++)
                {
                    if (prodText.Length > 0) prodText.Append(" · ");
                    prodText.Append(_copy.Ui(h.PendingCraftItems[i].Id)).Append(" ×").Append(h.PendingCraftItems[i].Quantity);
                }
            }

            _serviceOverlay.AddActionCard(
                "家園生產倉庫",
                prodText.ToString(),
                ("一鍵領取物資", () =>
                {
                    LobbySave candidate = save.Clone();
                    if (!candidate.ClaimHomesteadProduction(h.HomesteadId, out MaterialKey overflow))
                    {
                        _portalError = $"領取失敗：{_copy.Material(overflow)} 庫存已滿";
                        OpenStarPortalOverlay();
                        return;
                    }
                    CommitPortalSave(candidate);
                }, h.PendingMaterials.Count > 0 || h.PendingCraftItems.Count > 0, true),
                ("一鍵隨機指派盒子宙獸工作", () =>
                {
                    AutoAssignHomesteadWorkers(save, h.HomesteadId);
                }, h.Assignments.Count < HomesteadPlanet.MaxStationedCreatures, false));

            // Stationed creatures
            for (int i = 0; i < h.Assignments.Count; i++)
            {
                HomesteadAssignment assign = h.Assignments[i];
                OwnedCreature c = save.Get(assign.CreatureInstanceId);
                int level = _progression.LevelOf(c.Exp);
                bool isGuardian = c.InstanceId == h.GuardianBossInstanceId;
                string tag = isGuardian ? " [鎮守BOSS]" : string.Empty;
                HomesteadJob nextJob = (HomesteadJob)(((int)assign.Job + 1) % 4);
                int capturedId = c.InstanceId;
                _serviceOverlay.AddActionCard(
                    $"{_copy.Name(c.SpeciesId)} LV{level}{tag}",
                    $"目前任務：{HomesteadJobLabel(assign.Job)}",
                    ($"切換任務 → {HomesteadJobLabel(nextJob)}", () =>
                    {
                        LobbySave candidate = save.Clone();
                        candidate.AssignCreatureToHomestead(h.HomesteadId, capturedId, nextJob);
                        CommitPortalSave(candidate);
                    }, true, false),
                    ("調回盒子", () =>
                    {
                        LobbySave candidate = save.Clone();
                        candidate.UnassignCreatureFromHomestead(capturedId);
                        CommitPortalSave(candidate);
                    }, true, false));
            }

            // Available box creatures to station
            if (h.Assignments.Count < HomesteadPlanet.MaxStationedCreatures)
            {
                var partyOrSub = new HashSet<int>(save.Party);
                foreach (PartnerPair p in save.Partners)
                {
                    partyOrSub.Add(p.SubInstanceId);
                }

                int shown = 0;
                for (int i = 0; i < save.Owned.Count && shown < 16; i++)
                {
                    OwnedCreature o = save.Owned[i];
                    if (partyOrSub.Contains(o.InstanceId) || save.FindHomesteadIdOfCreature(o.InstanceId) > 0)
                    {
                        continue;
                    }

                    shown++;
                    int cid = o.InstanceId;
                    int lv = _progression.LevelOf(o.Exp);
                    _serviceOverlay.AddActionCard(
                        $"進駐候選：{_copy.Name(o.SpeciesId)} LV{lv}",
                        "目前位於宙獸盒子待機，可指派至本家園協助孵蛋、生產或建造。",
                        ("孵蛋", () => StationWithJob(save, h.HomesteadId, cid, HomesteadJob.Hatching), true, false),
                        ("生產", () => StationWithJob(save, h.HomesteadId, cid, HomesteadJob.Production), true, false),
                        ("建造", () => StationWithJob(save, h.HomesteadId, cid, HomesteadJob.Building), true, false));
                }
            }

            if (_setup.IsHomesteadPlanet)
            {
                _serviceOverlay.AddFooterButton(_copy.Ui("ui.homestead.return_lobby"), () =>
                {
                    _outcome.TravelToLobbyPlanet = true;
                    CloseServiceOverlay();
                    End(true, false);
                }, false);
            }

            _serviceOverlay.AddFooterButton(_copy.Ui("ui.journal.close"), CloseServiceOverlay, true);
        }

        private void StationWithJob(LobbySave save, int homesteadId, int creatureId, HomesteadJob job)
        {
            LobbySave candidate = save.Clone();
            candidate.AssignCreatureToHomestead(homesteadId, creatureId, job);
            CommitPortalSave(candidate);
        }

        private void AutoAssignHomesteadWorkers(LobbySave save, int homesteadId)
        {
            LobbySave candidate = save.Clone();
            HomesteadPlanet h = candidate.FindHomestead(homesteadId);
            if (h == null) return;

            var busy = new HashSet<int>(candidate.Party);
            foreach (PartnerPair p in candidate.Partners) busy.Add(p.SubInstanceId);

            _portalRollCounter++;
            var rng = new Pcg32(candidate.LastPlanet.PlanetSeed ^ (_portalRollCounter * 0x9E3779B97F4A7C15UL), 'W');
            var pool = new List<OwnedCreature>();
            for (int i = 0; i < candidate.Owned.Count; i++)
            {
                OwnedCreature o = candidate.Owned[i];
                if (!busy.Contains(o.InstanceId) && candidate.FindHomesteadIdOfCreature(o.InstanceId) == 0)
                {
                    pool.Add(o);
                }
            }

            int assigned = 0;
            while (pool.Count > 0 && h.Assignments.Count < HomesteadPlanet.MaxStationedCreatures)
            {
                int idx = (int)rng.NextUInt((uint)pool.Count);
                OwnedCreature pick = pool[idx];
                pool.RemoveAt(idx);
                HomesteadJob job = (HomesteadJob)(1 + rng.NextUInt(3));
                candidate.AssignCreatureToHomestead(homesteadId, pick.InstanceId, job);
                assigned++;
            }

            if (assigned == 0)
            {
                _portalError = "盒子內沒有可進駐的空閒宙獸（主力／副手不會被自動調離）。";
                OpenStarPortalOverlay();
                return;
            }

            CommitPortalSave(candidate);
        }

        private void CommitPortalSave(LobbySave candidate)
        {
            if (!_setup.Services.CommitSave(candidate, out string err))
            {
                _portalError = err;
                OpenStarPortalOverlay();
                return;
            }

            _portalError = string.Empty;
            if (_setup.IsHomesteadPlanet)
            {
                RefreshLiveLoadoutFromSave(fromSafeZone: true);
                RebuildHomesteadPlacedObjects();
            }
            OpenStarPortalOverlay();
        }

        private static void CountHomesteadJobs(HomesteadPlanet h, out int hatchers, out int producers, out int builders)
        {
            hatchers = 0;
            producers = 0;
            builders = 0;
            for (int i = 0; i < h.Assignments.Count; i++)
            {
                switch (h.Assignments[i].Job)
                {
                    case HomesteadJob.Hatching: hatchers++; break;
                    case HomesteadJob.Production: producers++; break;
                    case HomesteadJob.Building: builders++; break;
                }
            }
        }

        private string HomesteadJobLabel(HomesteadJob job) => job switch
        {
            HomesteadJob.Idle => _copy.Ui("ui.homestead.job_idle"),
            HomesteadJob.Hatching => _copy.Ui("ui.homestead.job_hatching"),
            HomesteadJob.Production => _copy.Ui("ui.homestead.job_production"),
            HomesteadJob.Building => _copy.Ui("ui.homestead.job_building"),
            _ => job.ToString(),
        };
    }
}
