using System;
using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo.UI;
using Cosmimera.Capture;
using Cosmimera.Combat;
using Cosmimera.Core.Random;
using Cosmimera.Crafting;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.Planet;
using Cosmimera.Save;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class RunSession
    {
        private sealed class MainWorldNpcInstance
        {
            public SettlementNpcPlacement Placement;
            public GameObject Root;
            public ResidentStride Stride;
            public bool Present = true;
            public readonly List<UnityEngine.Object> Owned = new List<UnityEngine.Object>();
        }

        private readonly List<MainWorldNpcInstance> _mainWorldNpcs = new List<MainWorldNpcInstance>();
        private int _nearestMainWorldNpcIndex = -1;
        private int _activeMainWorldNpcIndex = -1;
        private GameOverlayView _serviceOverlay;
        private bool _serviceOverlayOpen;
        private bool _craftShowLocked;
        private string _npcFeedback = string.Empty;

        internal int MainWorldNpcCountForTests => _mainWorldNpcs.Count;
        internal bool ServiceOverlayOpenForTests => _serviceOverlayOpen;

        internal bool OpenMainWorldNpcForTests(int index)
        {
            if (index < 0 || index >= _mainWorldNpcs.Count)
            {
                return false;
            }

            OpenMainWorldNpcOverlay(_mainWorldNpcs[index].Placement);
            return true;
        }

        private void ConfigureMainWorldNpcs(Shader toonShader)
        {
            DisposeMainWorldNpcs();
            if (!_setup.IsLobbyPlanet || _layout == null || _layout.Settlements.Count == 0)
            {
                return;
            }

            var centers = new List<float3>(_layout.Settlements.Count);
            for (int i = 0; i < _layout.Settlements.Count; i++)
            {
                centers.Add(_layout.Settlements[i].Center);
            }

            List<SettlementNpcPlacement> placements = MainWorldNpcRules.BuildSettlementNpcs(
                centers, _rig.Config.Radius, _setup.Seed);
            placements.AddRange(MainWorldNpcRules.BuildQuestGiverNpcs(centers, _rig.Config.Radius, _setup.Seed));
            for (int i = 0; i < placements.Count; i++)
            {
                SettlementNpcPlacement p = placements[i];
                var inst = new MainWorldNpcInstance { Placement = p };
                if (toonShader != null)
                {
                    BuildMainWorldNpcView(inst, toonShader, i);
                }
                _mainWorldNpcs.Add(inst);
            }
        }

        private void BuildMainWorldNpcView(MainWorldNpcInstance inst, Shader toonShader, int index)
        {
            SettlementNpcPlacement p = inst.Placement;
            string name = $"MainWorldNpc_S{p.SettlementIndex + 1}_{p.Role}";
            GameObject root;
            ResidentStride stride;
            string storyId = p.GiverCharacterId;
            if (storyId != null)
            {
                // REQ: main-story life-quest givers are story characters: own model or fixed-seed human, with head cursor.
                StoryCharacterView.Result built = StoryCharacterView.Build(storyId, name, _setup.CharacterModels,
                    toonShader, inst.Owned);
                root = built.Root;
                stride = built.Stride;
                stride?.SetRole(AnimationRoleFor(p.Role));
            }
            else
            {
                NpcSpec spec = NpcMeshes.SpecForTrialMaster(_setup.Seed ^ unchecked((ulong)(index + 503)));
                root = new GameObject(name);
                Mesh mesh = NpcMeshes.Build(spec, root.transform, out stride);
                stride.SetRole(AnimationRoleFor(p.Role));
                var renderer = root.AddComponent<SkinnedMeshRenderer>();
                renderer.sharedMesh = mesh;
                renderer.bones = stride.Bones;
                renderer.rootBone = root.transform;
                Bounds bounds = mesh.bounds;
                bounds.Expand(new Vector3(stride.LegLength * 0.6f, stride.LegLength * 0.4f, stride.LegLength));
                renderer.localBounds = bounds;
                Material body = PlanetLook.NpcMaterial(toonShader, Color.white);
                Material accent = PlanetLook.CreatureMaterial(toonShader, new Color(0.95f, 0.92f, 0.8f), 0f);
                renderer.sharedMaterials = new[] { body, accent };
                inst.Owned.Add(mesh);
                inst.Owned.Add(body);
                inst.Owned.Add(accent);
            }

            Color primary = NpcRoleColor(p.Role);

            GameObject halo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            UnityEngine.Object.Destroy(halo.GetComponent<Collider>());
            halo.transform.SetParent(root.transform, false);
            halo.transform.localPosition = new Vector3(0f, 0.02f, 0f);
            halo.transform.localScale = new Vector3(1.4f, 0.01f, 1.4f);
            Material haloMat = PlanetLook.CreatureMaterial(toonShader, primary, 0f);
            halo.GetComponent<Renderer>().sharedMaterial = haloMat;

            float3 world = _rig.Config.ToWorld(p.Direction, _surface.GroundAltitude(p.Direction) - 0.03f);
            root.transform.SetPositionAndRotation(new Vector3(world.x, world.y, world.z),
                Quaternion.LookRotation((Vector3)p.Facing, (Vector3)p.Direction));

            inst.Owned.Add(haloMat);
            inst.Stride = stride;
            inst.Root = root;
        }

        private static NpcRole AnimationRoleFor(SettlementNpcRole role) => role switch
        {
            SettlementNpcRole.Merchant => NpcRole.Merchant,
            SettlementNpcRole.Craftsman => NpcRole.Artisan,
            SettlementNpcRole.Hatchery => NpcRole.Farmer,
            SettlementNpcRole.VesselConverter => NpcRole.Scholar,
            SettlementNpcRole.QuestGuide => NpcRole.Leader,
            SettlementNpcRole.Healer => NpcRole.Healer,
            _ => NpcRole.None,
        };

        private void TickMainWorldNpcAnimations(float dt, Vector3 focusPos)
        {
            if (_mainWorldNpcs.Count == 0 || dt <= 0f)
            {
                return;
            }

            const float MaxDistSq = PopulaceView.DrawDistanceM * PopulaceView.DrawDistanceM;
            for (int i = 0; i < _mainWorldNpcs.Count; i++)
            {
                MainWorldNpcInstance inst = _mainWorldNpcs[i];
                if (inst.Stride == null || inst.Root == null || !inst.Root.activeInHierarchy)
                {
                    continue;
                }

                bool near = (inst.Root.transform.position - focusPos).sqrMagnitude < MaxDistSq;
                inst.Stride.Tick(0f, dt, near);
            }
        }

        private static Color NpcRoleColor(SettlementNpcRole role) => role switch
        {
            SettlementNpcRole.Merchant => new Color(0.92f, 0.74f, 0.22f),
            SettlementNpcRole.Craftsman => new Color(0.88f, 0.45f, 0.20f),
            SettlementNpcRole.Hatchery => new Color(0.92f, 0.60f, 0.72f),
            SettlementNpcRole.VesselConverter => new Color(0.64f, 0.42f, 0.92f),
            SettlementNpcRole.QuestGuide => new Color(0.30f, 0.72f, 0.92f),
            SettlementNpcRole.Healer => new Color(0.28f, 0.84f, 0.52f),
            _ => Color.white,
        };

        private void DisposeMainWorldNpcs()
        {
            for (int i = 0; i < _mainWorldNpcs.Count; i++)
            {
                MainWorldNpcInstance inst = _mainWorldNpcs[i];
                if (inst.Root != null)
                {
                    Destroy(inst.Root);
                }

                for (int o = 0; o < inst.Owned.Count; o++)
                {
                    if (inst.Owned[o] != null) Destroy(inst.Owned[o]);
                }
            }
            _mainWorldNpcs.Clear();
            _nearestMainWorldNpcIndex = -1;
            _activeMainWorldNpcIndex = -1;
            _nextNpcPresenceMs = 0;
        }

        private long _nextNpcPresenceMs;

        // REQ: quest givers only stand out in the phases of their trade (QuestGiverSchedule), keeping plazas uncrowded.
        private void StepMainWorldNpcPresence()
        {
            if (_mainWorldNpcs.Count == 0 || _weather == null || _nowMs < _nextNpcPresenceMs)
            {
                return;
            }

            _nextNpcPresenceMs = _nowMs + 500;
            for (int i = 0; i < _mainWorldNpcs.Count; i++)
            {
                MainWorldNpcInstance inst = _mainWorldNpcs[i];
                if (inst.Placement.PresentPhaseMask == 15 || i == _activeMainWorldNpcIndex)
                {
                    continue;
                }

                DayPhase phase = _weather.PhaseAt(inst.Placement.Direction, _nowMs);
                inst.Present = QuestGiverSchedule.IsPresent(inst.Placement.PresentPhaseMask, phase);
                if (inst.Root != null && inst.Root.activeSelf != inst.Present)
                {
                    inst.Root.SetActive(inst.Present);
                }
            }
        }

        private void StepMainWorldNpcs(float3 player)
        {
            StepMainWorldNpcPresence();
            _nearestMainWorldNpcIndex = -1;
            if (!_setup.IsLobbyPlanet || _mainWorldNpcs.Count == 0 ||
                (_team != null && _team.InCombat) || _encounter.HasActiveTrainerBattle || _activeEncounterTrainerId >= 0)
            {
                return;
            }

            float3 playerDir = _rig.Config.ToDirection(player);
            float radius = _rig.Config.Radius;
            float bestDist = MainWorldNpcRules.InteractRadiusM;
            for (int i = 0; i < _mainWorldNpcs.Count; i++)
            {
                SettlementNpcPlacement p = _mainWorldNpcs[i].Placement;
                if (!_mainWorldNpcs[i].Present || !_discoveredSettlements.Contains(p.SettlementIndex))
                {
                    continue;
                }

                float dist = math.distance(playerDir, p.Direction) * radius;
                if (dist <= bestDist)
                {
                    bestDist = dist;
                    _nearestMainWorldNpcIndex = i;
                }
            }
        }

        private bool TryMainWorldNpcInteract()
        {
            if (_nearestMainWorldNpcIndex < 0 || _nearestMainWorldNpcIndex >= _mainWorldNpcs.Count)
            {
                return false;
            }

            _npcFeedback = string.Empty;
            SetActiveMainWorldNpc(_nearestMainWorldNpcIndex);
            OpenMainWorldNpcOverlay(_mainWorldNpcs[_nearestMainWorldNpcIndex].Placement);
            return true;
        }

        private void SetActiveMainWorldNpc(int index)
        {
            if (_activeMainWorldNpcIndex >= 0 && _activeMainWorldNpcIndex < _mainWorldNpcs.Count &&
                _activeMainWorldNpcIndex != index)
            {
                _mainWorldNpcs[_activeMainWorldNpcIndex].Stride?.SetPoseMode(NpcPoseMode.Idle);
            }

            _activeMainWorldNpcIndex = index;
            if (index >= 0 && index < _mainWorldNpcs.Count)
            {
                MainWorldNpcInstance inst = _mainWorldNpcs[index];
                inst.Stride?.SetPoseMode(NpcPoseMode.Talk);
                inst.Stride?.TriggerAction(NpcAction.TalkGesture);
                if (inst.Root != null && _rig != null && _rig.Character != null)
                {
                    float3 up = inst.Placement.Direction;
                    float3 toPlayer = (float3)PlayerPosition() - (float3)inst.Root.transform.position;
                    float3 tangent = toPlayer - up * math.dot(toPlayer, up);
                    if (math.lengthsq(tangent) > 1e-6f)
                    {
                        inst.Root.transform.rotation = Quaternion.LookRotation((Vector3)math.normalize(tangent), (Vector3)up);
                    }
                }
            }
        }

        private string NpcRoleTitle(SettlementNpcRole role) =>
            _copy.Ui("ui.npc." + MainWorldNpcRules.RoleKeyOf(role));

        private void OpenServiceOverlay()
        {
            _serviceOverlay ??= new GameOverlayView(transform);
            if (!_serviceOverlayOpen)
            {
                _previousTimeScale = Time.timeScale;
                _previousPlayerInput = _rig != null && _rig.Input != null && _rig.Input.enabled;
                _previousCursorLock = Cursor.lockState;
                _previousCursorVisible = Cursor.visible;
                if (_rig?.Input != null) _rig.Input.enabled = false;
                _rig?.Character?.SetInput(Vector2.zero, _rig.Character.Facing, false, false);
                _rollRequested = false;
                _overloadRequested = false;
                _runInput?.Disable();
                _menuInput?.Enable();
                Time.timeScale = 0f;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                _serviceOverlayOpen = true;
                _characterAnimDriver?.SetUnscaledAnimation(true);
                _characterAnimDriver?.SetTalking(true);
            }
            _characterAnimDriver?.TriggerTalkGesture();
        }

        private void CloseServiceOverlay()
        {
            if (!_serviceOverlayOpen)
            {
                return;
            }

            _serviceOverlayOpen = false;
            _serviceOverlay?.Hide();
            DisposeStarterShowcase();
            if (_activeMainWorldNpcIndex >= 0 && _activeMainWorldNpcIndex < _mainWorldNpcs.Count)
            {
                _mainWorldNpcs[_activeMainWorldNpcIndex].Stride?.SetPoseMode(NpcPoseMode.Idle);
            }
            _activeMainWorldNpcIndex = -1;
            _characterAnimDriver?.SetTalking(false);
            _characterAnimDriver?.SetUnscaledAnimation(false);
            Time.timeScale = _previousTimeScale > 0f ? _previousTimeScale : 1f;
            Cursor.lockState = _previousCursorLock;
            Cursor.visible = _previousCursorVisible;
            _menuInput?.Disable();
            if (_rig?.Input != null) _rig.Input.enabled = _previousPlayerInput;
            if (isActiveAndEnabled && !_ended) _runInput?.Enable();
        }

        private void OpenMainWorldNpcOverlay(SettlementNpcPlacement placement)
        {
            OpenServiceOverlay();
            string title = $"{NpcRoleTitle(placement.Role)}（聚落 #{placement.SettlementIndex + 1}）";
            switch (placement.Role)
            {
                case SettlementNpcRole.Merchant:
                    BuildMerchantOverlay(title, placement);
                    break;
                case SettlementNpcRole.Craftsman:
                    BuildCraftsmanOverlay(title, placement);
                    break;
                case SettlementNpcRole.Hatchery:
                    BuildHatcheryOverlay(title, placement);
                    break;
                case SettlementNpcRole.VesselConverter:
                    BuildVesselConverterOverlay(title, placement);
                    break;
                case SettlementNpcRole.QuestGuide:
                    if (placement.GiverCharacterId != null)
                    {
                        BuildQuestGiverOverlay(placement);
                    }
                    else
                    {
                        BuildQuestGuideOverlay(title, placement.SettlementIndex);
                    }

                    break;
                case SettlementNpcRole.Healer:
                    BuildHealerOverlay(title, placement);
                    break;
            }
        }

        private void SyncBagIntoCandidate(LobbySave candidate)
        {
            candidate.CraftStock.CopyFrom(_craftInventory);
        }

        private bool CommitNpcSave(LobbySave candidate, out string error)
        {
            if (_setup.Services == null)
            {
                error = "服務尚未就緒";
                return false;
            }

            if (!_setup.Services.CommitSave(candidate, out error))
            {
                return false;
            }

            _craftInventory.CopyFrom(candidate.CraftStock);
            return true;
        }

        private void BuildMerchantOverlay(string title, SettlementNpcPlacement placement)
        {
            LobbySave save = _setup.Services?.Save;
            if (save == null)
            {
                _serviceOverlay.Show(title, "存檔尚未載入");
                _serviceOverlay.AddFooterButton(_copy.Ui("ui.journal.close"), CloseServiceOverlay, true);
                return;
            }

            bool haggle = _utilityModifiers.HasMerchantHaggle;
            string haggleNote = haggle
                ? $" · 【商路議價：購買 -{ShopAndRepairRules.MerchantBuyDiscountPercent}% / 出售 +{ShopAndRepairRules.MerchantSellBonusPercent}%】"
                : string.Empty;
            string subtitle = string.IsNullOrEmpty(_npcFeedback)
                ? $"持有金幣：{save.Gold} G{haggleNote}"
                : $"{_npcFeedback}\n持有金幣：{save.Gold} G{haggleNote}";
            _serviceOverlay.Show(title, subtitle);
            _serviceOverlay.AddDialogueBox(NpcRoleTitle(placement.Role),
                "歡迎光臨！看看這些武器裝備，或是把不需要的素材交給我收購吧。");

            bool moonUnlocked = ShopAndRepairRules.CanAccessTier1EquipmentShop(
                StarSelectRules.MaxUnlockedSize(save.TutorialDone, save.CompletedTrialsSnapshot().Count) >= PlanetSize.Moon ||
                save.FoodQuestDone);

            if (!moonUnlocked)
            {
                _serviceOverlay.AddCard("1★ 武器裝備商店", "完成 2 號部落「食物系列主線」解鎖矮行星後開放購買。");
            }
            else
            {
                foreach (CraftItem item in _craftCatalog.Items)
                {
                    if (item.Equipment == null) continue;
                    bool isTwoHanded = item.Equipment.Kind == EquipmentKind.TwoHanded;
                    int price = ShopAndRepairRules.ApplyMerchantBuyDiscount(
                        ShopAndRepairRules.Tier1EquipmentGoldPrice(isTwoHanded), haggle);
                    string itemId = item.Id;
                    Texture2D itemThumb = Thumbnails().GetCraftItem(item);
                    _serviceOverlay.AddVisualActionCard(
                        _copy.Ui(itemId),
                        $"類型：{_copy.Ui("ui.craft.kind." + item.Equipment.Kind)} · 價格：{price} G",
                        itemThumb,
                        $"{price} G",
                        save.Gold >= price ? "badge-ok" : "badge-err",
                        ($"購買 ({price} G)", () =>
                        {
                            LobbySave candidate = _setup.Services.Save.Clone();
                            SyncBagIntoCandidate(candidate);
                            if (ShopAndRepairRules.TryBuyTier1Equipment(candidate.CraftStock, itemId, _setup.Services.Save.LastPlanet,
                                    price, candidate.Gold, out int rem) &&
                                candidate.TrySpendGold(candidate.Gold - rem) &&
                                CommitNpcSave(candidate, out string err))
                            {
                                _npcFeedback = $"已購買 {_copy.Ui(itemId)}！";
                            }
                            else
                            {
                                _npcFeedback = "購買失敗（金幣不足或背包已滿）";
                            }
                            OpenMainWorldNpcOverlay(placement);
                        }, save.Gold >= price, true));
                }
            }

            bool anySellable = false;
            foreach (CraftStack stack in _craftInventory.Snapshot())
            {
                if (!_craftCatalog.TryGetItem(stack.Id, out CraftItem item) || item.Equipment != null) continue;
                anySellable = true;
                int unitPrice = ShopAndRepairRules.ApplyMerchantSellBonus(
                    ShopAndRepairRules.MaterialSellPrice(CraftMaterialTier.Tier1, item.Category == "processed"), haggle);
                string stackId = stack.Id;
                Texture2D matThumb = Thumbnails().GetCraftItem(item);
                _serviceOverlay.AddVisualActionCard(
                    $"{_copy.Ui(stackId)} ×{stack.Quantity}",
                    $"單價：{unitPrice} G",
                    matThumb,
                    $"+{unitPrice} G",
                    "badge-info",
                    ($"出售 ×1 (+{unitPrice} G)", () =>
                    {
                        LobbySave candidate = _setup.Services.Save.Clone();
                        SyncBagIntoCandidate(candidate);
                        if (ShopAndRepairRules.TrySellMaterial(candidate.CraftStock, stackId, 1, unitPrice, candidate.Gold, out int newGold))
                        {
                            candidate.AddGold(newGold - candidate.Gold);
                            if (CommitNpcSave(candidate, out _))
                            {
                                _npcFeedback = $"已出售 {_copy.Ui(stackId)} ×1 (+{unitPrice} G)";
                            }
                        }
                        OpenMainWorldNpcOverlay(placement);
                    }, stack.Quantity >= 1, false));
            }

            if (!anySellable)
            {
                _serviceOverlay.AddCard("出售素材", "目前背包內沒有可出售的素材。");
            }

            _serviceOverlay.AddFooterButton(_copy.Ui("ui.journal.close"), CloseServiceOverlay, true);
        }

        private void BuildCraftsmanOverlay(string title, SettlementNpcPlacement placement)
        {
            LobbySave save = _setup.Services?.Save;
            if (save == null)
            {
                _serviceOverlay.Show(title, "存檔尚未載入");
                _serviceOverlay.AddFooterButton(_copy.Ui("ui.journal.close"), CloseServiceOverlay, true);
                return;
            }

            string sub = string.IsNullOrEmpty(_npcFeedback) ? "使用隊伍生活技能與背包材料進行製作" : _npcFeedback;
            _serviceOverlay.Show(title, sub, _craftShowLocked ? "隱藏未解鎖配方" : "顯示未解鎖配方", () =>
            {
                _craftShowLocked = !_craftShowLocked;
                OpenMainWorldNpcOverlay(placement);
            });
            _serviceOverlay.AddDialogueBox(NpcRoleTitle(placement.Role),
                "把原料和圖樣交給我吧！只要隊伍具備對應生活技能就能幫你打造。");

            var completedTrials = new HashSet<string>(_setup.Services.Save.CompletedTrialsSnapshot(), StringComparer.Ordinal);
            completedTrials.UnionWith(_outcome.CompletedTrials);
            MaterialInventory lobbyMaterials = _setup.Services.Save.Materials;

            bool any = false;
            foreach (CraftRecipe recipe in _craftCatalog.Recipes)
            {
                CraftResult preview = CraftRules.CanCraft(recipe, _utilities, _craftInventory,
                    completedTrials, (el, tier) => lobbyMaterials.Count(new MaterialKey(el, tier)));
                if ((preview == CraftResult.MissingSkill || preview == CraftResult.Locked) && !_craftShowLocked) continue;
                any = true;
                var inputsText = new System.Text.StringBuilder();
                for (int i = 0; i < recipe.Costs.Count; i++)
                {
                    if (inputsText.Length > 0) inputsText.Append(" + ");
                    CraftStack st = recipe.Costs[i];
                    inputsText.Append(_copy.Ui(st.Id)).Append("×").Append(st.Quantity)
                        .Append(" (持有 ").Append(_craftInventory.Count(st.Id)).Append(')');
                }
                for (int i = 0; i < recipe.MaterialCosts.Count; i++)
                {
                    if (inputsText.Length > 0) inputsText.Append(" + ");
                    ElementMaterialCost mc = recipe.MaterialCosts[i];
                    var key = new MaterialKey(mc.Element, mc.Tier);
                    inputsText.Append(_copy.Material(key)).Append("×").Append(mc.Quantity)
                        .Append(" (持有 ").Append(lobbyMaterials.Count(key)).Append(')');
                }
                CraftStack primaryGain = recipe.Gains[0];
                CraftRecipe captured = recipe;
                Texture2D outThumb = _craftCatalog.TryGetItem(primaryGain.Id, out CraftItem outItem)
                    ? Thumbnails().GetCraftItem(outItem) : null;
                _serviceOverlay.AddVisualActionCard(
                    $"{_copy.Ui(primaryGain.Id)} ×{primaryGain.Quantity}",
                    $"材料：{inputsText}\n狀態：{_copy.Ui("craft.result." + preview)}",
                    outThumb,
                    _copy.Ui("craft.result." + preview),
                    preview == CraftResult.Success ? "badge-ok" : "badge-warn",
                    ("製作", () =>
                    {
                        LobbySave candidate = _setup.Services.Save.Clone();
                        SyncBagIntoCandidate(candidate);
                        var candidateTrials = new HashSet<string>(candidate.CompletedTrialsSnapshot(), StringComparer.Ordinal);
                        candidateTrials.UnionWith(_outcome.CompletedTrials);
                        CraftResult res = CraftRules.TryCraft(captured, _utilities, candidate.CraftStock, _craftCatalog,
                            _setup.Services.Save.LastPlanet, candidateTrials,
                            (el, tier) => candidate.Materials.Count(new MaterialKey(el, tier)),
                            matCosts =>
                            {
                                var needs = new List<MaterialStack>(matCosts.Count);
                                for (int m = 0; m < matCosts.Count; m++)
                                    needs.Add(new MaterialStack(new MaterialKey(matCosts[m].Element, matCosts[m].Tier), matCosts[m].Quantity));
                                return candidate.Materials.TryConsume(needs);
                            });
                        if (res == CraftResult.Success && CommitNpcSave(candidate, out string err))
                        {
                            CraftStack craftedGain = captured.Gains[0];
                            _npcFeedback = $"製作完成：{_copy.Ui(craftedGain.Id)} ×{craftedGain.Quantity}";
                        }
                        else
                        {
                            _npcFeedback = _copy.Ui("craft.result." + res);
                        }
                        OpenMainWorldNpcOverlay(placement);
                    }, preview == CraftResult.Success, true));
            }

            if (!any)
            {
                _serviceOverlay.AddCard("製作配方", "目前隊伍生活技能尚未解鎖任何可用配方。");
            }

            if (_utilityModifiers.CanSalvageGear)
            {
                foreach (CraftStack stack in _craftInventory.Snapshot())
                {
                    if (!_craftCatalog.TryGetItem(stack.Id, out CraftItem gear) || gear.Equipment == null || stack.Quantity <= 0)
                    {
                        continue;
                    }

                    CraftRecipe matchingRecipe = null;
                    foreach (CraftRecipe r in _craftCatalog.Recipes)
                    {
                        if (r.Gains.Count > 0 && string.Equals(r.Gains[0].Id, gear.Id, StringComparison.Ordinal))
                        {
                            matchingRecipe = r;
                            break;
                        }
                    }

                    if (matchingRecipe == null) continue;
                    string salvageId = gear.Id;
                    IReadOnlyList<CraftStack> costs = matchingRecipe.Costs;
                    _serviceOverlay.AddVisualActionCard(
                        $"【拆解】{_copy.Ui(salvageId)} ×{stack.Quantity}",
                        "餘料再生：拆解閒置裝備回收 25% 製作材料",
                        Thumbnails().GetCraftItem(gear),
                        "可拆解",
                        "badge-info",
                        ("拆解回收", () =>
                        {
                            LobbySave candidate = _setup.Services.Save.Clone();
                            SyncBagIntoCandidate(candidate);
                            if (ShopAndRepairRules.TrySalvageEquipment(candidate.CraftStock, salvageId, costs, true) &&
                                CommitNpcSave(candidate, out _))
                            {
                                _npcFeedback = $"已拆解 {_copy.Ui(salvageId)}，回收部分製作素材！";
                            }
                            else
                            {
                                _npcFeedback = "拆解失敗（背包空間不足）";
                            }
                            OpenMainWorldNpcOverlay(placement);
                        }, true, false));
                }
            }

            foreach (EquippedItem worn in _runEquipment.Snapshot())
            {
                if (worn.Owner != 0 || worn.Durability >= worn.MaxDurability) continue;
                string wornSlot = worn.Slot;
                string wornId = worn.Item;
                bool hasGear = _craftCatalog.TryGetItem(wornId, out CraftItem wornItem);
                bool isWeapon = hasGear && wornItem.Equipment != null && wornItem.Equipment.IsWeapon;
                bool discount = CraftingExpansionRules.HasRepairDiscountUtility(isWeapon, _utilities);
                IReadOnlyList<CraftStack> recipeCosts = ShopAndRepairRules.FindRecipeCosts(_craftCatalog, wornId);
                List<CraftStack> repairCosts = ShopAndRepairRules.ComputeRepairCosts(recipeCosts, worn.Durability, worn.MaxDurability, discount);
                var costLabels = new List<string>(repairCosts.Count);
                foreach (CraftStack c in repairCosts)
                {
                    costLabels.Add($"{_copy.Ui(c.Id)} {_craftInventory.Count(c.Id)}/{c.Quantity}");
                }
                string repairDesc = $"耐久 {worn.Durability}/{worn.MaxDurability}" +
                    (costLabels.Count > 0 ? " · 需求：" + string.Join("、", costLabels) : string.Empty);
                _serviceOverlay.AddVisualActionCard(
                    $"【修理】{_copy.Ui(wornId)}",
                    repairDesc,
                    hasGear ? Thumbnails().GetCraftItem(wornItem, worn.Look) : null,
                    worn.IsBroken ? "已損壞" : "可修理",
                    worn.IsBroken ? "badge-err" : "badge-info",
                    (_copy.Ui("ui.craft.repair"), () =>
                    {
                        LobbySave candidate = _setup.Services.Save.Clone();
                        SyncBagIntoCandidate(candidate);
                        candidate.Equipment.Restore(_runEquipment.Snapshot());
                        if (ShopAndRepairRules.TryRepairEquippedSlot(candidate.Equipment, 0, wornSlot,
                                candidate.CraftStock, _craftCatalog, discount) &&
                            CommitNpcSave(candidate, out _))
                        {
                            _runEquipment.Restore(candidate.Equipment.Snapshot());
                            RefreshRunEquipmentModifiers();
                            _npcFeedback = _copy.Ui("ui.craft.repair_ok");
                        }
                        else
                        {
                            _npcFeedback = _copy.Ui("ui.craft.repair_failed");
                        }
                        OpenMainWorldNpcOverlay(placement);
                    }, true, false));
            }

            _serviceOverlay.AddFooterButton(_copy.Ui("ui.journal.close"), CloseServiceOverlay, true);
        }

        private void BuildHatcheryOverlay(string title, SettlementNpcPlacement placement)
        {
            LobbySave save = _setup.Services?.Save;
            if (save == null)
            {
                _serviceOverlay.Show(title, "存檔尚未載入");
                _serviceOverlay.AddFooterButton(_copy.Ui("ui.journal.close"), CloseServiceOverlay, true);
                return;
            }

            string sub = string.IsNullOrEmpty(_npcFeedback)
                ? $"孵化槽位：{save.Eggs.Count}/{HatchConfig.DefaultCapacity}（透過探索步行、戰鬥與 BOSS 戰累積進度）"
                : _npcFeedback;
            _serviceOverlay.Show(title, sub);
            _serviceOverlay.AddDialogueBox(NpcRoleTitle(placement.Role),
                "這裡代為照料孵化中的宙獸蛋，累積足夠步數與戰鬥經驗後就能在這裡破蛋而出！");

            if (save.Eggs.Count == 0)
            {
                _serviceOverlay.AddCard("孵蛋所空置中", "目前沒有正在孵化的宙獸蛋；探索星球並擊倒 BOSS 有機會取得新蛋。");
            }
            else
            {
                for (int i = 0; i < save.Eggs.Count; i++)
                {
                    IncubatingEgg egg = save.Eggs[i];
                    int eggIndex = i;
                    int pct = (int)(egg.ProgressPpm * 100L / HatchConfig.FullProgressPpm);
                    VesselKind eggVessel = Enum.IsDefined(typeof(VesselKind), egg.Vessel)
                        ? (VesselKind)egg.Vessel : VesselKind.GlassBead;
                    string vesselName = _copy.Ui("ui.vessel." + VesselKey(eggVessel));
                    Element? eggElem = egg.HasSpecies && _setup.Database != null &&
                                       _setup.Database.TryGet(egg.SpeciesId, out CreatureDef eggSpecies) &&
                                       eggSpecies.Mastery.Count > 0
                        ? eggSpecies.Mastery[0].Element
                        : (Element?)null;
                    Texture2D eggThumb = Thumbnails().GetEgg(egg.EggId, egg.IsReady, eggElem);
                    _serviceOverlay.AddVisualActionCard(
                        $"宙獸蛋 #{i + 1} ({egg.EggId})",
                        $"親代器皿：{vesselName} · 詞綴星等：{egg.AffixTier}★ · 孵化進度：{pct}%",
                        eggThumb,
                        egg.IsReady ? "可孵化" : $"{pct}%",
                        egg.IsReady ? "badge-ok" : "badge-info",
                        (egg.IsReady ? "孵化！" : "尚未完成", () =>
                        {
                            HatchEggAt(eggIndex);
                            OpenMainWorldNpcOverlay(placement);
                        }, egg.IsReady, true));
                }
            }

            _serviceOverlay.AddFooterButton(_copy.Ui("ui.journal.close"), CloseServiceOverlay, true);
        }

        internal bool HatchEggAtForTests(int eggIndex) => HatchEggAt(eggIndex);

        internal EggCatalog ResolveEggCatalog()
        {
            if (_setup.EggCatalog != null)
            {
                return _setup.EggCatalog;
            }

            if (_wildPool != null && _wildPool.Count > 0)
            {
                var outcomes = new List<EggOutcome>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < _wildPool.Count; i++)
                {
                    CreatureDef c = _wildPool[i];
                    if (c != null && c.Stage == CreatureStage.Juvenile && seen.Add(c.Id))
                    {
                        outcomes.Add(new EggOutcome(c.Id, 1));
                    }
                }

                if (outcomes.Count > 0)
                {
                    var sb = new System.Text.StringBuilder("[{\"id\":\"egg_mixed\",\"outcomes\":[");
                    for (int i = 0; i < outcomes.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        sb.Append("{\"species\":\"").Append(outcomes[i].SpeciesId).Append("\",\"weight\":1}");
                    }
                    sb.Append("]}]");
                    return EggCatalog.FromJson(sb.ToString());
                }
            }

            return null;
        }

        private void TryAcquireBossEgg(int bossGroupId)
        {
            EggCatalog catalog = ResolveEggCatalog();
            if (catalog == null)
            {
                return;
            }

            string eggId = "egg_mixed";
            if (!catalog.TryGet(eggId, out EggDef def))
            {
                return;
            }

            var rng = new Pcg32(_setup.Seed ^ unchecked((ulong)(bossGroupId + 17) * 0x9E3779B97F4A7C15UL), 'G');
            int vessel = (int)VesselKind.GlassBead;
            int affixTier = _setup.BossStage == CreatureStage.Adult ? 2 : 1;
            _outcome.AcquiredEggs.Add(IncubatingEgg.Acquire(def, vessel, ref rng, affixTier));
        }

        private bool HatchEggAt(int eggIndex)
        {
            LobbySave candidate = _setup.Services.Save.Clone();
            if (eggIndex < 0 || eggIndex >= candidate.Eggs.Count || !candidate.Eggs[eggIndex].IsReady)
            {
                return false;
            }

            var hatchery = new EggHatchery(HatchConfig.Default);
            for (int i = 0; i < candidate.Eggs.Count; i++)
            {
                hatchery.TryPlace(candidate.Eggs[i]);
            }

            IncubatingEgg egg = hatchery.Eggs[eggIndex];
            // REQ: creature-eggs.md (Q-M8) — the species was fixed when the egg was acquired;
            // formats 6-20 legacy eggs draw once from the egg table via DrawLegacySpecies.
            if (!egg.HasSpecies)
            {
                EggCatalog catalog = ResolveEggCatalog();
                if (catalog == null || !catalog.TryGet(egg.EggId, out EggDef def))
                {
                    _npcFeedback = "此蛋屬於已退役或未知蛋種，暫保留於孵蛋所。";
                    return false;
                }

                var rng = new Pcg32(_setup.Seed ^ unchecked((ulong)(eggIndex + 1) * 0xBF58476D1CE4E5B9UL), 'H');
                egg.DrawLegacySpecies(def, ref rng);
            }

            HatchResult result = hatchery.Hatch(egg);
            string speciesId = result.SpeciesId;
            candidate.SetEggs(hatchery.Eggs);

            VesselKind eggVessel = Enum.IsDefined(typeof(VesselKind), result.Vessel)
                ? (VesselKind)result.Vessel : VesselKind.GlassBead;
            CreatureDef hatchedDef = null;
            _setup.Database?.TryGet(speciesId, out hatchedDef);
            if (hatchedDef == null && _wildPool != null)
            {
                for (int i = 0; i < _wildPool.Count; i++)
                {
                    if (_wildPool[i].Id == speciesId) { hatchedDef = _wildPool[i]; break; }
                }
            }

            CreatureAffix affix = null;
            if (hatchedDef != null)
            {
                ulong affixSeed = _setup.Seed
                    ^ unchecked((ulong)(_nowMs + 1) * 0x9E3779B97F4A7C15UL)
                    ^ ((ulong)(candidate.Owned.Count + 1) * 0xBF58476D1CE4E5B9UL)
                    ^ ((ulong)eggIndex * 0x94D049BB133111EBUL);
                affix = CreatureAffixRules.RollForSpecies(hatchedDef, result.AffixTier, affixSeed);
            }

            // REQ: lobby-meta.md#收服與蛋 — hatched juveniles start at LV1 (exp = 0).
            candidate.Add(speciesId, eggVessel, 0, null, Habit.Tolerant, null, null, affix);
            if (CommitNpcSave(candidate, out string err))
            {
                string affixSuffix = affix != null
                    ? $"（{CraftJournal.FormatCreatureAffix(_copy, affix)}）"
                    : string.Empty;
                _npcFeedback = $"恭喜！孵化出了 {_copy.Name(speciesId)}{affixSuffix}！";
                return true;
            }
            else
            {
                _npcFeedback = err;
                return false;
            }
        }

        private void BuildVesselConverterOverlay(string title, SettlementNpcPlacement placement)
        {
            LobbySave save = _setup.Services?.Save;
            if (save == null)
            {
                _serviceOverlay.Show(title, "存檔尚未載入");
                _serviceOverlay.AddFooterButton(_copy.Ui("ui.journal.close"), CloseServiceOverlay, true);
                return;
            }

            bool unlocked = MainWorldNpcRules.CanConvertVessel(
                StarSelectRules.MaxUnlockedSize(save.TutorialDone, save.CompletedTrialsSnapshot().Count) >= PlanetSize.Moon ||
                save.FoodQuestDone);

            string sub = string.IsNullOrEmpty(_npcFeedback)
                ? "轉換器皿僅改變作為副手時提供的功能（外觀維持原始收服樣式）"
                : _npcFeedback;
            _serviceOverlay.Show(title, sub);
            _serviceOverlay.AddDialogueBox(NpcRoleTitle(placement.Role),
                "不同機能器皿會讓宙獸作為副手時發揮主動技、被動特性或超載抗性支援。需要調整哪一隻呢？");

            if (!unlocked)
            {
                _serviceOverlay.AddCard("尚未解鎖", "需完成 2 號部落「食物系列主線」解鎖矮行星後，方可進行機能器皿轉換。");
                _serviceOverlay.AddFooterButton(_copy.Ui("ui.journal.close"), CloseServiceOverlay, true);
                return;
            }

            foreach (OwnedCreature c in save.Owned)
            {
                Element specialty = Element.Wood;
                CreatureDef creatureDef = null;
                if (_setup.Database != null && _setup.Database.TryGet(c.SpeciesId, out CreatureDef def) && def.Mastery.Count > 0)
                {
                    creatureDef = def;
                    specialty = def.Mastery[0].Element;
                }
                else
                {
                    _setup.Database?.TryGet(c.SpeciesId, out creatureDef);
                }

                MaterialStack cost = MainWorldNpcRules.VesselConvertCost(specialty);
                int held = save.Materials.Count(cost.Key);
                bool canPay = held >= cost.Qty;

                var buttons = new List<(string, Action, bool, bool)>(2);
                foreach (VesselKind targetKind in Enum.GetValues(typeof(VesselKind)))
                {
                    if (targetKind == c.Vessel) continue;
                    int creatureId = c.InstanceId;
                    VesselKind nextVessel = targetKind;
                    buttons.Add((
                        $"轉為 {_copy.Ui("ui.vessel." + VesselKey(nextVessel))}",
                        () =>
                        {
                            LobbySave candidate = _setup.Services.Save.Clone();
                            if (candidate.Materials.TryConsume(new[] { cost }))
                            {
                                candidate.SetVessel(creatureId, nextVessel);
                                if (CommitNpcSave(candidate, out string err))
                                {
                                    _npcFeedback = $"已將 #{creatureId} {_copy.Name(c.SpeciesId)} 轉換為 {_copy.Ui("ui.vessel." + VesselKey(nextVessel))}！";
                                }
                                else
                                {
                                    _npcFeedback = err;
                                }
                            }
                            OpenMainWorldNpcOverlay(placement);
                        },
                        canPay,
                        false));
                }

                Texture2D cThumb = creatureDef != null ? Thumbnails().GetCreature(creatureDef) : null;
                _serviceOverlay.AddVisualActionCard(
                    $"#{c.InstanceId} {_copy.Name(c.SpeciesId)} LV{_progression.LevelOf(c.Exp)}",
                    $"目前功能器皿：{_copy.Ui("ui.vessel." + VesselKey(c.Vessel))}\n轉換消耗：{_copy.Material(cost.Key)} ×{cost.Qty}（持有 {held}）",
                    cThumb,
                    _copy.Ui("ui.vessel." + VesselKey(c.Vessel)),
                    canPay ? "badge-info" : "badge-warn",
                    buttons.ToArray());
            }

            _serviceOverlay.AddFooterButton(_copy.Ui("ui.journal.close"), CloseServiceOverlay, true);
        }

        private void BuildQuestGiverOverlay(SettlementNpcPlacement placement)
        {
            IReadOnlyList<SideQuestSpec> all = SideQuestCatalog.All;
            string giverName = placement.GiverCharacterId;
            string origin = string.Empty;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].GiverCharacterId == placement.GiverCharacterId)
                {
                    giverName = all[i].GiverName;
                    origin = all[i].GiverOrigin;
                    break;
                }
            }

            StoryProgressSnapshot snapshot = BuildStorySnapshot();
            PlanetSize maxUnlocked = ResolveUnlockedPlanetSize(_setup.Services?.Save);
            string sub = string.IsNullOrEmpty(_npcFeedback) ? origin : _npcFeedback;
            _serviceOverlay.Show($"{giverName}（聚落 #{placement.SettlementIndex + 1}）", sub);
            _serviceOverlay.AddDialogueBox(giverName, "這些是我委託的生活技任務。要選哪一個作為導航目標？");
            for (int i = 0; i < all.Count; i++)
            {
                SideQuestSpec spec = all[i];
                if (spec.GiverCharacterId != placement.GiverCharacterId)
                {
                    continue;
                }

                QuestHintDetail q = QuestNavigationRules.BuildSideQuestDetail(spec, snapshot, maxUnlocked);
                string badge = q.Completed ? "[已完成]" : (q.Unlocked ? "[進行中]" : "[未解鎖]");
                string questId = q.QuestId;
                string title = q.Title;
                string hint = q.Hints.Count > 0 ? $"\n提示：{q.Hints[0]}" : string.Empty;
                bool canTrack = q.Unlocked && !q.Completed;
                _serviceOverlay.AddActionCard(
                    $"{badge} {title}",
                    $"目標：{q.CurrentObjective}{hint}",
                    ("設為導航目標", () =>
                    {
                        _npcFeedback = SetTrackedQuestFromUi(questId, out string err)
                            ? $"已將導航目標設為：{title}"
                            : err ?? string.Empty;
                        BuildQuestGiverOverlay(placement);
                    }, canTrack, false),
                    ("完成並回報委託", () =>
                    {
                        _npcFeedback = CompleteSideQuestFromUi(questId, out string err)
                            ? $"已完成「{title}」！已解鎖場外生活技：{_copy.Ui("utility." + spec.Utility)}"
                            : err ?? string.Empty;
                        BuildQuestGiverOverlay(placement);
                    }, canTrack, true));
            }

            _serviceOverlay.AddFooterButton(_copy.Ui("ui.journal.close"), CloseServiceOverlay, true);
        }

        internal bool CompleteSideQuestForTests(string questId, out string error) => CompleteSideQuestFromUi(questId, out error);

        private bool CompleteSideQuestFromUi(string questId, out string error)
        {
            error = null;
            if (!SideQuestCatalog.TryGet(questId, out SideQuestSpec spec))
            {
                error = "找不到對應的生活技支線任務。";
                return false;
            }

            LobbySave save = _setup.Services?.Save;
            if (save == null)
            {
                error = "存檔尚未載入。";
                return false;
            }

            StoryProgressSnapshot snap = BuildStorySnapshot();
            PlanetSize maxUnlocked = ResolveUnlockedPlanetSize(save);
            if (!snap.HasCompletedSideQuest(spec.Id) &&
                (!snap.TutorialDone || (int)maxUnlocked < (int)spec.RequiredMinSize))
            {
                error = "尚未達成此支線任務的前置解鎖條件。";
                return false;
            }

            LobbySave candidate = save.Clone();
            candidate.RecordSideQuestCompleted(spec.Id);
            candidate.Codex.Record(Codex.CodexEvent.SkillAcquired, "fu_" + spec.Id);
            if (string.Equals(candidate.TrackedQuestId, spec.Id, StringComparison.Ordinal))
            {
                candidate.SetTrackedQuest(string.Empty);
            }

            if (!CommitNpcSave(candidate, out error))
            {
                return false;
            }

            RebuildActiveUtilities();
            InvalidateNavigationCache();
            Toast($"生活技「{_copy.Ui("utility." + spec.Utility)}」場外效果已解鎖！");
            return true;
        }

        private void BuildQuestGuideOverlay(string title, int settlementIndex)
        {
            StoryProgressSnapshot snapshot = BuildStorySnapshot();
            string sub = string.IsNullOrEmpty(_npcFeedback)
                ? $"主世界主線進度 · 地形試煉：{snapshot.CompletedTrialsCount} / 10 · 支線完成：{snapshot.CompletedSideQuestsCount} / {SideQuestCatalog.All.Count}"
                : _npcFeedback;
            _serviceOverlay.Show(title, sub);
            _serviceOverlay.AddDialogueBox(NpcRoleTitle(SettlementNpcRole.QuestGuide),
                "我可以幫你追蹤主線進度、支線委託與漫遊神獸動向。要選擇哪個目標作為導航？");

            // Settlement-specific main-story milestones (#2 Food, #4 Migratory Return, #5 Weapon, #6 Armor)
            if (settlementIndex == 1 && snapshot.TutorialDone && !snapshot.FoodQuestDone)
            {
                _serviceOverlay.AddCard(
                    "主線：食物系列主線（2 號部落）",
                    "學習採集與火烤料理，完成後解鎖矮行星與基礎料理生活技。",
                    "推進食物主線",
                    () => PlayLinkedStoryThen("main_food_quest", () =>
                    {
                        CompleteFoodQuestStory();
                        BuildQuestGuideOverlay(title, settlementIndex);
                    }));
            }
            if (settlementIndex == 3 && snapshot.FoodQuestDone && !snapshot.MigratoryReturnDone)
            {
                _serviceOverlay.AddCard(
                    "主線：候鳥歸途與返鄉搖籃星（4 號小鎮）",
                    "領悟跨星歸途航道，完成後解鎖返鄉搖籃星與歸途傳送生活技。",
                    "推進候鳥歸途主線",
                    () => PlayLinkedStoryThen("main_migratory_return", () =>
                    {
                        CompleteMigratoryReturnStory();
                        BuildQuestGuideOverlay(title, settlementIndex);
                    }));
            }
            if (settlementIndex == 4 && snapshot.MigratoryReturnDone && !snapshot.WeaponQuestDone)
            {
                _serviceOverlay.AddCard(
                    "主線：武器製造主線（5 號城邦）",
                    "完成重工鑄造坊的進階武器鍛造委託，解鎖雷煉鍛造生活技。",
                    "推進武器製造主線",
                    () => PlayLinkedStoryThen("main_weapon_quest", () =>
                    {
                        CompleteWeaponQuestStory();
                        BuildQuestGuideOverlay(title, settlementIndex);
                    }));
            }
            if (settlementIndex == 5 && snapshot.MigratoryReturnDone && !snapshot.ArmorQuestDone)
            {
                _serviceOverlay.AddCard(
                    "主線：防具製造主線（6 號小鎮）",
                    "完成染織花園的防具織裁委託，解鎖影織與光裁生活技。",
                    "推進防具製造主線",
                    () => PlayLinkedStoryThen("main_armor_quest", () =>
                    {
                        CompleteArmorQuestStory();
                        BuildQuestGuideOverlay(title, settlementIndex);
                    }));
            }

            // Black Hole 9-battle main story arc at this settlement (#2, #3, #7, #8, #9)
            BlackHoleEncounterPlan bhPlan = EvaluateBlackHoleBattleAtSettlement(settlementIndex);
            if (bhPlan != null)
            {
                _serviceOverlay.AddCard(
                    ResolveStoryText(bhPlan.LocationKey, bhPlan.LocationFallback),
                    bhPlan.IsTwoVsTwoWithFriend
                        ? "黑洞黨核心劇情戰（2 vs 2 並肩作戰，戰前自動回復全隊）。"
                        : "黑洞黨核心劇情戰（戰前自動回復全隊）。",
                    "觸發黑洞黨主線對決",
                    () => OpenBlackHoleEncounterOverlay(bhPlan));
            }

            if (settlementIndex == 7 || settlementIndex == 8)
            {
                StoryEncounterPlan polarPlan = NgPlusMythicEventRules.EvaluatePolarMythicFullEncounter(
                    snapshot, settlementIndex, StoryFriendDisplayName(), StoryRivalDisplayName());
                if (polarPlan.Kind != StoryEncounterKind.None)
                {
                    _serviceOverlay.AddCard(
                        ResolveStoryText(polarPlan.PreviewKey, polarPlan.PreviewPlaceholder),
                        "進入光／影關主前的極點神獸劇情（戰前自動回復全隊）。",
                        "檢視並觸發極點劇情",
                        () => OpenStoryEncounterOverlay(polarPlan));
                }
            }

            StoryEncounterPlan finalePlan = MainStoryRules.EvaluateRivalFinale(snapshot, StoryRivalDisplayName());
            if (finalePlan.Kind != StoryEncounterKind.None)
            {
                _serviceOverlay.AddCard(
                    ResolveStoryText(finalePlan.PreviewKey, finalePlan.PreviewPlaceholder),
                    "已完成 10 座地形試煉，可開啟宿敵終戰以解鎖二周目。",
                    "前往宿敵終戰",
                    () => OpenStoryEncounterOverlay(finalePlan));
            }

            StoryEncounterPlan artOfWarPlan = NgPlusMythicEventRules.EvaluateArtOfWarFinale(
                snapshot, StoryFriendDisplayName(), StoryRivalDisplayName());
            if (artOfWarPlan.Kind != StoryEncounterKind.None)
            {
                _serviceOverlay.AddCard(
                    ResolveStoryText(artOfWarPlan.PreviewKey, artOfWarPlan.PreviewPlaceholder),
                    "已集齊風、林、火、山、雷、陰六神獸！",
                    "觸發「孫子兵法」捕捉劇情",
                    () => OpenStoryEncounterOverlay(artOfWarPlan));
            }

            if (snapshot.RoamingMythics.Count > 0)
            {
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < snapshot.RoamingMythics.Count; i++)
                {
                    RoamingMythicState r = snapshot.RoamingMythics[i];
                    if (i > 0) sb.Append('\n');
                    string planet = r.Planet == StoryPlanetId.CradleMoon ? "搖籃星" : "母星球";
                    string ailment = string.IsNullOrEmpty(r.StatusAilmentId) ? "健康" : r.StatusAilmentId;
                    sb.Append($"{MythicDisplayName(r.Beast)} · {planet} 區域 #{r.RegionIndex + 1} · HP {r.HpPermille / 10f:0.0}%（{ailment}）");
                }

                List<RoamingMythicState> hereRoamers = GetRoamingMythicsInCurrentRegion();
                if (hereRoamers.Count > 0)
                {
                    MythicBeastId nearbyBeast = hereRoamers[0].Beast;
                    _serviceOverlay.AddCard(
                        "漫遊神獸追尋（金銀制）",
                        sb.ToString(),
                        $"遭遇本區【{MythicDisplayName(nearbyBeast)}】",
                        () => TryTriggerRoamingMythicEncounter(nearbyBeast));
                }
                else
                {
                    _serviceOverlay.AddCard("漫遊神獸追尋（金銀制）", sb.ToString());
                }
            }

            _serviceOverlay.AddCard(
                $"生活技支線任務總覽（{snapshot.CompletedSideQuestsCount} / {SideQuestCatalog.All.Count}）",
                "可於冒險手冊「任務清單」查看 60 項支線任務提示、委託角色與設為球面導航目標。",
                "開啟任務清單與支線總覽",
                () =>
                {
                    CloseServiceOverlay();
                    OpenJournal(AdventurePanel.Page.Quests);
                });

            StoryScriptCatalog storyCatalog = StoryScriptRuntime.Catalog;
            if (storyCatalog != null)
            {
                HashSet<string> activeFlags = ActiveStoryFlags();
                List<StoryScriptDef> availableScripts = StoryScriptProgression.EvaluateAvailable(storyCatalog, activeFlags);
                if (availableScripts.Count > 0)
                {
                    int limit = Math.Min(availableScripts.Count, 4);
                    for (int i = 0; i < limit; i++)
                    {
                        StoryScriptDef s = availableScripts[i];
                        _serviceOverlay.AddCard(
                            $"可進行劇本：{s.Code}｜{s.Title}",
                            $"{s.Chapter} · {s.Scenes.Count} 場次",
                            "開始演出",
                            () => OpenStoryScriptOverlay(s, () => OpenMainWorldNpcOverlayByIndex(settlementIndex)));
                    }
                }

                _serviceOverlay.AddCard(
                    $"劇本圖書館（全 {storyCatalog.All.Count} 篇）",
                    "檢視與回顧 Ch.00–Ch.11 主線、二週目贖罪線、跨章支線 Side-A～D 與宿緣彩蛋 Egg-01～05。",
                    "開啟劇本圖書館",
                    () => OpenStoryScriptLibraryOverlay());
            }

            PlanetSize maxUnlocked = ResolveUnlockedPlanetSize(_setup.Services?.Save);
            QuestHintDetail activeTrack = QuestNavigationRules.ResolveTrackedQuest(
                snapshot, maxUnlocked, StoryFriendDisplayName(), StoryRivalDisplayName());
            List<QuestHintDetail> mainDetails = QuestNavigationRules.BuildMainQuestDetails(
                snapshot, StoryFriendDisplayName(), StoryRivalDisplayName());
            for (int i = 0; i < mainDetails.Count; i++)
            {
                QuestHintDetail q = mainDetails[i];
                bool isTracked = string.Equals(activeTrack.QuestId, q.QuestId, StringComparison.Ordinal);
                string badge = isTracked ? "[導航中]" : (q.Completed ? "[已完成]" : (q.Unlocked ? "[進行中]" : "[未解鎖]"));
                string hintLine = q.Hints.Count > 0 ? $"\n提示：{q.Hints[0]}" : string.Empty;
                string body = $"目標：{q.CurrentObjective}\n地點：{q.TargetLabel}{hintLine}";
                string questId = q.QuestId;
                _serviceOverlay.AddActionCard(
                    $"{badge} {q.Title}",
                    body,
                    (isTracked ? "★ 導航中" : "設為導航目標", () =>
                    {
                        if (SetTrackedQuestFromUi(questId, out string err))
                        {
                            _npcFeedback = $"已將導航目標設為：{q.Title}";
                        }
                        else if (!string.IsNullOrEmpty(err))
                        {
                            _npcFeedback = err;
                        }
                        BuildQuestGuideOverlay(title, settlementIndex);
                    }, !isTracked, true));
            }
            _serviceOverlay.AddFooterButton(_copy.Ui("ui.journal.close"), CloseServiceOverlay, true);
        }

        private void BuildHealerOverlay(string title, SettlementNpcPlacement placement)
        {
            string sub = string.IsNullOrEmpty(_npcFeedback)
                ? "治療玩家與出戰宙獸體力，或休息一夜以刷新主世界星隙結晶。"
                : _npcFeedback;
            _serviceOverlay.Show(title, sub);
            _serviceOverlay.AddChoiceDialog(
                NpcRoleTitle(placement.Role),
                "要現在替全員治療體力與異常狀態，還是休息一夜讓主世界刷新星隙結晶呢？",
                null,
                ("治療全隊", () =>
                {
                    RestoreAllPartyVitals();
                    _npcFeedback = "全隊與角色體力已完全回復！";
                    OpenMainWorldNpcOverlay(placement);
                }, true, true),
                ("休息並刷新星隙", () =>
                {
                    RestoreAllPartyVitals();
                    RefreshStarRifts();
                    StepRoamingMythics();
                    _setup.Services?.ApplyHomesteadRestTick(out _);
                    CloseServiceOverlay();
                    Toast("休息完畢！主世界已刷新一輪新的星隙結晶。");
                }, true, false));
            _serviceOverlay.AddFooterButton(_copy.Ui("ui.journal.close"), CloseServiceOverlay, true);
        }

        private void RestoreAllPartyVitals()
        {
            ReviveAllFaintedParty(ReviveSource.NpcHeal, PlanetSize.Supergiant, healLiving: true);
            _carriedHpBySaveId.Clear();
            _characterAnimDriver?.SetDowned(false);
            _characterAnimDriver?.TriggerGetUp();
        }
    }
}
