using System;
using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo.UI;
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

            if (initialTab >= 0 && initialTab <= 2)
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
            string subtitle = string.IsNullOrEmpty(_portalError)
                ? (_starPortalTab == 0
                    ? _copy.Ui("ui.portal.subtitle_rifts")
                    : _starPortalTab == 1
                        ? _copy.Ui("ui.portal.subtitle_homestead")
                        : _copy.Ui("ui.portal.subtitle_multiplayer"))
                : _portalError;

            _serviceOverlay.Show(_copy.Ui("ui.portal.title"), subtitle);
            _serviceOverlay.SetTabs(
                (_copy.Ui("ui.portal.tab_rifts"), _starPortalTab == 0, () =>
                {
                    _starPortalTab = 0;
                    _portalError = string.Empty;
                    _confirmLiberateHomesteadId = 0;
                    OpenStarPortalOverlay();
                }),
                (_copy.Ui("ui.portal.tab_homestead"), _starPortalTab == 1, () =>
                {
                    _starPortalTab = 1;
                    _portalError = string.Empty;
                    _confirmLiberateHomesteadId = 0;
                    OpenStarPortalOverlay();
                }),
                (_copy.Ui("ui.portal.tab_multiplayer"), _starPortalTab == 2, () =>
                {
                    _starPortalTab = 2;
                    _portalError = string.Empty;
                    _confirmLiberateHomesteadId = 0;
                    OpenStarPortalOverlay();
                }));

            if (_starPortalTab == 0)
            {
                DrawPortalRandomPlanetsTab(save);
            }
            else if (_starPortalTab == 1)
            {
                DrawPortalHomesteadsTab(save, ngPlus);
            }
            else
            {
                DrawPortalMultiplayerTab(save);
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
            AddRiftOfferingSelectorCard(OpenStarPortalOverlay);
            for (int i = 0; i < _portalRifts.Count; i++)
            {
                StarRiftEntry rift = _portalRifts[i];
                if (rift.Cleared) continue;
                int stars = StarRiftRules.StarRating(rift.Size);
                string starsStr = new string('★', stars);
                string sizeLabel = _copy.Ui("ui.star_select.size_" + rift.Size.ToString().ToLowerInvariant());
                string bossLabel = _copy.Ui("ui.stage." + rift.BossStage.ToString().ToLowerInvariant());
                string planetName = _copy.PlanetName(rift.PlanetTypeId, rift.Seed);
                StarRiftOffering offering = BuildSelectedOffering(rift.MainElement);
                string offeringSummary = FormatOfferingSummary(rift, save, out bool canAfford);

                var elemDesc = new System.Text.StringBuilder();
                for (int s = 0; s < rift.Elements.Shares.Count; s++)
                {
                    if (s > 0) elemDesc.Append(" / ");
                    PlanetElementShare sh = rift.Elements.Shares[s];
                    elemDesc.Append(_copy.Element(sh.Element.ToString())).Append(' ').Append(sh.Percent).Append('%');
                }

                StarRiftEntry captured = rift;
                string body = _copy.Ui("ui.portal.rift_card_body")
                    .Replace("{size}", sizeLabel)
                    .Replace("{boss}", bossLabel)
                    .Replace("{elements}", elemDesc.ToString())
                    .Replace("{offering}", offeringSummary)
                    .Replace("{seed}", rift.Seed.ToString());

                var elemSegments = new List<(Color color, float fraction)>(rift.Elements.Shares.Count);
                for (int s = 0; s < rift.Elements.Shares.Count; s++)
                {
                    PlanetElementShare sh = rift.Elements.Shares[s];
                    elemSegments.Add((UiProceduralArt.ElementAccentColor(sh.Element), sh.Percent / 100f));
                }

                string constellationPrefix = ConstellationCatalog.TryGet(rift.PlanetTypeId, out ConstellationSpec con)
                    ? _copy.Ui(con.CopyKey) + " · "
                    : string.Empty;
                Season? previewSeason = Seasons.ForPlanet(rift.Seed, rift.PlanetTypeId);
                string seasonSuffix = previewSeason.HasValue
                    ? " · " + _copy.Ui("ui.season." + previewSeason.Value.ToString().ToLowerInvariant())
                    : string.Empty;

                _serviceOverlay.AddRichPlanetCard(
                    $"{starsStr} {constellationPrefix}{planetName}（{_copy.Planet(rift.PlanetTypeId)}{seasonSuffix}）",
                    body,
                    UiProceduralArt.PlanetGlobe(rift.PlanetTypeId, rift.MainElement),
                    offering.HasOffering ? sizeLabel : _copy.Ui("ui.star_rift.free_entry"),
                    canAfford ? "badge-ok" : "badge-err",
                    elemSegments,
                    (_copy.Ui("ui.star_rift.launch"), () => LaunchPortalRift(captured), canAfford, true));
            }

            List<PlanetTypeDef> selectable = _setup.Services != null
                ? _setup.Services.SelectablePlanetTypes()
                : BuildFallbackSelectableTypes();
            if (selectable.Count > 0)
            {
                _customPlanetTypeIndex = Mathf.Clamp(_customPlanetTypeIndex, 0, selectable.Count - 1);
                PlanetTypeDef customType = selectable[_customPlanetTypeIndex];
                string planetLabel = _copy.Planet(customType.Id);
                _serviceOverlay.AddSeedInputCard(
                    _copy.Ui("ui.star_rift.custom_seed"),
                    _copy.Ui("ui.portal.custom_seed_body").Replace("{planet}", planetLabel),
                    _customSeedInput,
                    val => _customSeedInput = val,
                    _copy.Ui("ui.portal.custom_seed_cycle").Replace("{planet}", planetLabel),
                    () =>
                    {
                        _customPlanetTypeIndex = (_customPlanetTypeIndex + 1) % selectable.Count;
                        OpenStarPortalOverlay();
                    },
                    _copy.Ui("ui.portal.custom_seed_launch"),
                    () =>
                    {
                        if (!ulong.TryParse((_customSeedInput ?? string.Empty).Trim(), out ulong parsedSeed) || parsedSeed == 0UL)
                        {
                            _portalError = _copy.Ui("ui.portal.custom_seed_invalid");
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
                            _portalError = _copy.Ui("ui.portal.custom_seed_type_invalid");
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
                _portalError = _copy.Ui("ui.portal.resolve_type_failed");
                OpenStarPortalOverlay();
                return;
            }

            StarRiftOffering offering = BuildSelectedOffering(rift.MainElement);
            if (!_setup.Services.TryPayForStarRift(rift, planetType, offering, out string err))
            {
                _portalError = err;
                OpenStarPortalOverlay();
                return;
            }

            _outcome.PendingStarRiftLaunch = rift;
            _outcome.PendingStarRiftPlanetType = planetType;
            _outcome.PendingStarRiftOffering = offering;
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
                string body = _copy.Ui("ui.homestead.card_body")
                    .Replace("{planet}", _copy.Planet(h.PlanetTypeId))
                    .Replace("{size}", sizeLabel)
                    .Replace("{element}", _copy.Element(h.MainElement.ToString()))
                    .Replace("{guardian}", guardianName)
                    .Replace("{peace}", peaceBadge)
                    .Replace("{stationed}", h.Assignments.Count.ToString())
                    .Replace("{maxStationed}", HomesteadPlanet.MaxStationedCreatures.ToString())
                    .Replace("{hatchers}", hatchers.ToString())
                    .Replace("{producers}", producers.ToString())
                    .Replace("{builders}", builders.ToString())
                    .Replace("{placed}", h.PlacedItems.Count.ToString())
                    .Replace("{maxPlaced}", HomesteadPlanet.MaxPlacedItems.ToString())
                    .Replace("{mats}", h.PendingMaterials.Count.ToString())
                    .Replace("{crafts}", h.PendingCraftItems.Count.ToString());

                HomesteadPlanet captured = h;
                if (_confirmLiberateHomesteadId == h.HomesteadId)
                {
                    _serviceOverlay.AddChoiceDialog(
                        _copy.Ui("ui.homestead.liberate_confirm_title").Replace("{name}", h.DisplayName),
                        _copy.Ui("ui.homestead.liberate_confirm_body"),
                        UiProceduralArt.PlanetGlobe(h.PlanetTypeId, h.MainElement),
                        (_copy.Ui("ui.homestead.liberate_confirm_btn"), () =>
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
                        (_copy.Ui("ui.homestead.cancel_btn"), () =>
                        {
                            _confirmLiberateHomesteadId = 0;
                            OpenStarPortalOverlay();
                        }, true, false));
                }
                else
                {
                    float capFrac = Mathf.Clamp01(h.Assignments.Count / (float)HomesteadPlanet.MaxStationedCreatures);
                    var capSegments = new (Color, float)[]
                    {
                        (peaceful ? new Color(0.36f, 0.78f, 0.52f) : new Color(0.92f, 0.68f, 0.28f), capFrac)
                    };
                    _serviceOverlay.AddRichPlanetCard(
                        here ? h.DisplayName + _copy.Ui("ui.homestead.here_suffix") : h.DisplayName,
                        body,
                        UiProceduralArt.PlanetGlobe(h.PlanetTypeId, h.MainElement),
                        sizeLabel,
                        peaceful ? "badge-ok" : "badge-warn",
                        capSegments,
                        (here ? _copy.Ui("ui.homestead.already_here") : _copy.Ui("ui.homestead.enter_btn"), () =>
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
                _copy.Ui("ui.homestead.manage_title").Replace("{name}", h.DisplayName),
                subtitle,
                _copy.Ui("ui.homestead.back_to_list"),
                () =>
                {
                    _managingHomesteadId = 0;
                    _portalError = string.Empty;
                    OpenStarPortalOverlay();
                });

            bool canStationGuardian = !(save.Party.Count == 1 && save.Party[0] == h.GuardianBossInstanceId);
            _serviceOverlay.AddActionCardWithBadge(
                _copy.Ui("ui.homestead.guardian_title").Replace("{boss}", guardianName),
                _copy.Ui(peaceful ? "ui.homestead.guardian_peace_desc" : "ui.homestead.guardian_aggro_desc"),
                UiProceduralArt.ElementBadge(h.MainElement),
                peaceful ? _copy.Ui("ui.homestead.peace_on") : _copy.Ui("ui.homestead.peace_off"),
                peaceful ? "badge-ok" : "badge-warn",
                (_copy.Ui(peaceful ? "ui.homestead.guardian_recall" : "ui.homestead.guardian_station"), () =>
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
                (_copy.Ui("ui.homestead.open_box_btn"), () =>
                {
                    CloseServiceOverlay();
                    TryOpenCreatureBox();
                }, true, false));

            // Pending production card
            var prodText = new System.Text.StringBuilder();
            if (h.PendingMaterials.Count == 0 && h.PendingCraftItems.Count == 0)
            {
                prodText.Append(_copy.Ui("ui.homestead.warehouse_empty"));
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
                _copy.Ui("ui.homestead.warehouse_title"),
                prodText.ToString(),
                (_copy.Ui("ui.homestead.warehouse_claim"), () =>
                {
                    LobbySave candidate = save.Clone();
                    if (!candidate.ClaimHomesteadProduction(h.HomesteadId, out MaterialKey overflow))
                    {
                        _portalError = _copy.Ui("ui.homestead.warehouse_overflow").Replace("{material}", _copy.Material(overflow));
                        OpenStarPortalOverlay();
                        return;
                    }
                    CommitPortalSave(candidate);
                }, h.PendingMaterials.Count > 0 || h.PendingCraftItems.Count > 0, true),
                (_copy.Ui("ui.homestead.auto_assign_btn"), () =>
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
                string tag = isGuardian ? _copy.Ui("ui.homestead.worker_guardian_tag") : string.Empty;
                HomesteadJob nextJob = (HomesteadJob)(((int)assign.Job + 1) % 4);
                int capturedId = c.InstanceId;
                Texture2D workerThumb = _setup.Database != null && _setup.Database.TryGet(c.SpeciesId, out CreatureDef workerDef)
                    ? Thumbnails().GetCreature(workerDef)
                    : null;
                _serviceOverlay.AddVisualActionCard(
                    $"{_copy.Name(c.SpeciesId)} LV{level}{tag}",
                    _copy.Ui("ui.homestead.worker_job_line").Replace("{job}", HomesteadJobLabel(assign.Job)),
                    workerThumb,
                    HomesteadJobLabel(assign.Job),
                    "badge-info",
                    (_copy.Ui("ui.homestead.worker_cycle_job").Replace("{job}", HomesteadJobLabel(nextJob)), () =>
                    {
                        LobbySave candidate = save.Clone();
                        candidate.AssignCreatureToHomestead(h.HomesteadId, capturedId, nextJob);
                        CommitPortalSave(candidate);
                    }, true, false),
                    (_copy.Ui("ui.homestead.worker_recall"), () =>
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
                    Texture2D candThumb = _setup.Database != null && _setup.Database.TryGet(o.SpeciesId, out CreatureDef candDef)
                        ? Thumbnails().GetCreature(candDef)
                        : null;
                    _serviceOverlay.AddVisualActionCard(
                        _copy.Ui("ui.homestead.candidate_title")
                            .Replace("{name}", _copy.Name(o.SpeciesId))
                            .Replace("{lv}", lv.ToString()),
                        _copy.Ui("ui.homestead.candidate_body"),
                        candThumb,
                        $"LV{lv}",
                        "badge-info",
                        (_copy.Ui("ui.homestead.job_hatching"), () => StationWithJob(save, h.HomesteadId, cid, HomesteadJob.Hatching), true, false),
                        (_copy.Ui("ui.homestead.job_production"), () => StationWithJob(save, h.HomesteadId, cid, HomesteadJob.Production), true, false),
                        (_copy.Ui("ui.homestead.job_building"), () => StationWithJob(save, h.HomesteadId, cid, HomesteadJob.Building), true, false));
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
                _portalError = _copy.Ui("ui.homestead.auto_assign_empty");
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
