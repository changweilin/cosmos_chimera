using System;
using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo.UI;
using Cosmimera.Combat;
using Cosmimera.Creatures;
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
        /// <summary>Maximum distance from the player at which homestead placed-item colliders stay enabled (matches P1-03 ~128 m).</summary>
        /// <remarks>REQ: docs/roadmap/phase-4.md (P4-13). Pre: none. Post: constant 128 m. Side effects: none.</remarks>
        internal const float HomesteadColliderActiveRadiusM = 128f;

        /// <summary>Hard cap on simultaneously enabled placed-item BoxColliders on a Homestead planet.</summary>
        /// <remarks>REQ: docs/roadmap/phase-4.md (P4-13). Pre: none. Post: constant 64. Side effects: none.</remarks>
        internal const int HomesteadMaxActiveColliders = 64;

        private sealed class HomesteadPlacedInstance
        {
            public HomesteadPlacedItem Item;
            public float3 Direction;
            public GameObject Root;
            public MeshRenderer Renderer;
            public BoxCollider Collider;
            public Material[] CompletedMaterials;
            public readonly List<UnityEngine.Object> Owned = new List<UnityEngine.Object>();
        }

        private readonly List<HomesteadPlacedInstance> _homesteadPlacedViews = new List<HomesteadPlacedInstance>();
        private readonly List<ICreatureView> _homesteadCreatureViews = new List<ICreatureView>();
        private readonly List<(float3 Dir, bool IsBuilding)> _homesteadOccupancyBuffer = new List<(float3, bool)>(128);
        private readonly List<Material> _homesteadSharedMaterials = new List<Material>();
        private readonly Dictionary<(ArchRegion, ArchEra, BuildingKind), Material[]> _homesteadBuildingMaterialCache
            = new Dictionary<(ArchRegion, ArchEra, BuildingKind), Material[]>();
        private readonly List<(int Index, float DistSq)> _homesteadColliderScratch
            = new List<(int, float)>(HomesteadPlanet.MaxPlacedItems);
        private static readonly Comparison<(int Index, float DistSq)> HomesteadColliderDistCompare =
            (a, b) => a.DistSq.CompareTo(b.DistSq);

        private Shader _homesteadSceneryShader;
        private Shader _homesteadToonShader;
        private Material _homesteadBlueprintMat;
        private Material _homesteadFallbackMat;
        private Material[] _homesteadObjectMaterials;
        private Material _homesteadPreviewValidMat;
        private Material _homesteadPreviewInvalidMat;
        private GameObject _homesteadPreviewRoot;
        private MeshFilter _homesteadPreviewFilter;
        private MeshRenderer _homesteadPreviewRenderer;
        private Mesh _homesteadPreviewMesh;

        private bool _homesteadPeaceActive;
        private bool _homesteadBuildMode;
        private HomesteadItemKind _buildCategory = HomesteadItemKind.Building;
        private int _buildCatalogIndex;
        private ArchRegion _buildRegion = ArchRegion.Verdant;
        private ArchEra _buildEra = ArchEra.Mercantile;
        private float _buildYawDeg;
        private int _previewCacheKey = int.MinValue;
        private float3 _lastPreviewDir;
        private PlacementValidationResult _lastPreviewValid;
        private float _realtimeBuildAccumPpm;

        private InputActionMap _buildInput;
        private InputAction _buildPlaceAction;
        private InputAction _buildDemolishAction;
        private InputAction _buildNextAction;
        private InputAction _buildPrevAction;
        private InputAction _buildRotateRightAction;
        private InputAction _buildRotateLeftAction;
        private InputAction _buildToggleCategoryAction;
        private InputAction _buildOpenPaletteAction;

        private void ConfigureHomesteadBuildInput()
        {
            if (_actions == null || _buildInput != null)
            {
                return;
            }

            InputActionMap found = _actions.FindActionMap("DemoBuild", throwIfNotFound: false);
            if (found == null)
            {
                return;
            }

            _buildInput = found.Clone();
            _buildPlaceAction = _buildInput.FindAction("Place", throwIfNotFound: false);
            _buildDemolishAction = _buildInput.FindAction("Demolish", throwIfNotFound: false);
            _buildNextAction = _buildInput.FindAction("NextItem", throwIfNotFound: false);
            _buildPrevAction = _buildInput.FindAction("PrevItem", throwIfNotFound: false);
            _buildRotateRightAction = _buildInput.FindAction("RotateRight", throwIfNotFound: false);
            _buildRotateLeftAction = _buildInput.FindAction("RotateLeft", throwIfNotFound: false);
            _buildToggleCategoryAction = _buildInput.FindAction("ToggleCategory", throwIfNotFound: false);
            _buildOpenPaletteAction = _buildInput.FindAction("OpenPalette", throwIfNotFound: false);
        }

        private void SyncBuildInputEnabled(bool active)
        {
            if (_buildInput == null) return;
            if (active && !_buildInput.enabled) _buildInput.Enable();
            else if (!active && _buildInput.enabled) _buildInput.Disable();
        }

        internal bool IsHomesteadBuildMode => _homesteadBuildMode;
        internal bool IsHomesteadPeaceActiveForTests => _homesteadPeaceActive;
        internal int HomesteadPlacedViewCountForTests => _homesteadPlacedViews.Count;
        internal int HomesteadActiveColliderCountForTests
        {
            get
            {
                int active = 0;
                for (int i = 0; i < _homesteadPlacedViews.Count; i++)
                {
                    if (_homesteadPlacedViews[i].Collider != null && _homesteadPlacedViews[i].Collider.enabled)
                    {
                        active++;
                    }
                }
                return active;
            }
        }
        internal int HomesteadUniqueMaterialCountForTests
        {
            get
            {
                var set = new HashSet<Material>();
                for (int i = 0; i < _homesteadPlacedViews.Count; i++)
                {
                    MeshRenderer r = _homesteadPlacedViews[i].Renderer;
                    if (r == null) continue;
                    Material[] mats = r.sharedMaterials;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        if (mats[m] != null) set.Add(mats[m]);
                    }
                }
                return set.Count;
            }
        }
        internal void SyncHomesteadColliderBudgetForTests() => SyncHomesteadColliderBudget();

        private void ConfigureHomestead(Shader toonShader, Shader sceneryShader)
        {
            _homesteadToonShader = toonShader;
            _homesteadSceneryShader = sceneryShader ?? Shader.Find("Cosmimera/ToonScenery");
            _homesteadBuildMode = false;
            _realtimeBuildAccumPpm = 0f;

            if (_setup == null || !_setup.IsHomesteadPlanet)
            {
                return;
            }

            ArchPlanetStyle planetStyle = ArchitectureMeshes.PlanetStyleFor(_setup.PlanetType.Id, _setup.Seed);
            _buildRegion = planetStyle.Tradition;
            _buildEra = planetStyle.Era;

            Shader hologramShader = Resources.Load<Shader>("HomesteadHologram") ?? Shader.Find("Cosmimera/HomesteadHologram");
            if (hologramShader != null)
            {
                _homesteadBlueprintMat = CreateHologramMaterial(hologramShader, new Color(0.28f, 0.82f, 0.98f, 0.44f));
                _homesteadPreviewValidMat = CreateHologramMaterial(hologramShader, new Color(0.24f, 0.90f, 0.46f, 0.50f));
                _homesteadPreviewInvalidMat = CreateHologramMaterial(hologramShader, new Color(0.96f, 0.28f, 0.24f, 0.54f));
                _homesteadSharedMaterials.Add(_homesteadBlueprintMat);
                _homesteadSharedMaterials.Add(_homesteadPreviewValidMat);
                _homesteadSharedMaterials.Add(_homesteadPreviewInvalidMat);
            }
            else if (_homesteadToonShader != null)
            {
                _homesteadBlueprintMat = PlanetLook.CreatureMaterial(_homesteadToonShader, new Color(0.28f, 0.78f, 0.96f), 0f);
                _homesteadPreviewValidMat = PlanetLook.CreatureMaterial(_homesteadToonShader, new Color(0.24f, 0.88f, 0.42f), 0f);
                _homesteadPreviewInvalidMat = PlanetLook.CreatureMaterial(_homesteadToonShader, new Color(0.92f, 0.28f, 0.24f), 0f);
                _homesteadSharedMaterials.Add(_homesteadBlueprintMat);
                _homesteadSharedMaterials.Add(_homesteadPreviewValidMat);
                _homesteadSharedMaterials.Add(_homesteadPreviewInvalidMat);
            }

            if (_homesteadBlueprintMat != null) _homesteadBlueprintMat.enableInstancing = true;
            if (_homesteadPreviewValidMat != null) _homesteadPreviewValidMat.enableInstancing = true;
            if (_homesteadPreviewInvalidMat != null) _homesteadPreviewInvalidMat.enableInstancing = true;

            if (_homesteadSceneryShader != null)
            {
                _homesteadObjectMaterials = ObjectMeshes.CreateMaterials(_homesteadSceneryShader);
                for (int i = 0; i < _homesteadObjectMaterials.Length; i++)
                {
                    if (_homesteadObjectMaterials[i] != null) _homesteadObjectMaterials[i].enableInstancing = true;
                    _homesteadSharedMaterials.Add(_homesteadObjectMaterials[i]);
                }
            }

            SyncHomesteadGuardianPeace();
            RebuildHomesteadPlacedObjects();
            RebuildHomesteadStationedViews();
        }

        private HomesteadPlanet ResolveActiveHomestead() =>
            _setup?.Services?.Save?.FindHomestead(_setup.HomesteadId) ?? _setup?.HomesteadOverrideForTests;

        internal void SyncHomesteadGuardianPeace()
        {
            if (_encounter == null || _setup == null || !_setup.IsHomesteadPlanet)
            {
                return;
            }

            HomesteadPlanet h = ResolveActiveHomestead();
            bool peaceful = h != null && h.IsGuardianPresent;
            _homesteadPeaceActive = peaceful;
            _encounter.SetWildProactiveAggroSuppressed(peaceful);
        }

        internal bool IsPlayerInHomesteadSafeZone()
        {
            if (_setup == null || !_setup.IsHomesteadPlanet || _rig == null)
            {
                return false;
            }

            if (_homesteadPeaceActive)
            {
                return true;
            }

            float3 playerPos = PlayerPosition();
            float3 playerDir = _rig.Config.ToDirection(playerPos);
            float radius = _rig.Config.Radius;
            float3 anchor = StartAnchorDirection();
            if (math.distance(playerDir, anchor) * radius <= 25f)
            {
                return true;
            }

            HomesteadPlanet h = ResolveActiveHomestead();
            if (h != null)
            {
                for (int i = 0; i < h.PlacedItems.Count; i++)
                {
                    HomesteadPlacedItem item = h.PlacedItems[i];
                    if (item.Kind == HomesteadItemKind.Building &&
                        string.Equals(item.CatalogId, "camp_hub", StringComparison.Ordinal))
                    {
                        float3 hubDir = new float3(item.DirX, item.DirY, item.DirZ);
                        if (math.distance(playerDir, hubDir) * radius <= 25f)
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        internal void ToggleHomesteadBuildMode()
        {
            if (_setup == null || !_setup.IsHomesteadPlanet)
            {
                return;
            }

            _homesteadBuildMode = !_homesteadBuildMode;
            if (_homesteadBuildMode)
            {
                _previewCacheKey = int.MinValue;
                SyncBuildInputEnabled(true);
                Toast(_copy.Ui("ui.homestead.build_mode_on"));
            }
            else
            {
                SyncBuildInputEnabled(false);
                SetHomesteadPreviewVisible(false);
                Toast(_copy.Ui("ui.homestead.build_mode_off"));
            }
        }

        private void StepHomestead(float dt)
        {
            if (_setup == null || !_setup.IsHomesteadPlanet || _started == false || _ended)
            {
                SyncBuildInputEnabled(false);
                return;
            }

            StepRealtimeHomesteadBuilding(dt);
            SyncHomesteadColliderBudget();
            if (!_homesteadBuildMode || _journal != null || _creatureBox != null || _worldMap != null || _serviceOverlayOpen || _interactTarget >= 0)
            {
                SyncBuildInputEnabled(false);
                SetHomesteadPreviewVisible(false);
                return;
            }

            SyncBuildInputEnabled(true);
            UpdateHomesteadPreviewPose();
            ReadHomesteadBuildHotkeys();
        }

        private void StepRealtimeHomesteadBuilding(float dt)
        {
            LobbySave save = _setup.Services?.Save;
            HomesteadPlanet h = save?.FindHomestead(_setup.HomesteadId);
            if (save == null || h == null || dt <= 0f)
            {
                return;
            }

            int builders = 0;
            for (int i = 0; i < h.Assignments.Count; i++)
            {
                if (h.Assignments[i].Job == HomesteadJob.Building)
                {
                    builders++;
                }
            }

            if (builders == 0)
            {
                return;
            }

            int unfinishedPlacementId = -1;
            int currentPpm = 0;
            for (int i = 0; i < h.PlacedItems.Count; i++)
            {
                if (!h.PlacedItems[i].IsCompleted)
                {
                    unfinishedPlacementId = h.PlacedItems[i].PlacementId;
                    currentPpm = h.PlacedItems[i].BuildProgressPpm;
                    break;
                }
            }

            if (unfinishedPlacementId < 0)
            {
                _realtimeBuildAccumPpm = 0f;
                return;
            }

            _realtimeBuildAccumPpm += HomesteadWorkRules.ComputeRealtimeBuildStepPpm(builders, dt);
            int stepPpm = (int)_realtimeBuildAccumPpm;
            if (stepPpm < 100_000 && currentPpm + stepPpm < HomesteadPlacedItem.FullBuildProgressPpm)
            {
                return;
            }

            _realtimeBuildAccumPpm -= stepPpm;
            LobbySave candidate = save.Clone();
            if (candidate.AdvanceHomesteadItemProgress(h.HomesteadId, unfinishedPlacementId, stepPpm) &&
                _setup.Services.CommitSave(candidate, out _))
            {
                HomesteadPlanet updated = candidate.FindHomestead(h.HomesteadId);
                for (int i = 0; i < updated.PlacedItems.Count; i++)
                {
                    if (updated.PlacedItems[i].PlacementId == unfinishedPlacementId && updated.PlacedItems[i].IsCompleted)
                    {
                        RebuildHomesteadPlacedObjects();
                        Toast(_copy.Ui("ui.homestead.blueprint_finished"));
                        break;
                    }
                }
            }
        }

        private void ReadHomesteadBuildHotkeys()
        {
            if (_buildInput == null || !_buildInput.enabled)
            {
                return;
            }

            if (_buildToggleCategoryAction != null && _buildToggleCategoryAction.WasPressedThisFrame())
            {
                _buildCategory = _buildCategory == HomesteadItemKind.Building
                    ? HomesteadItemKind.EverydayObject
                    : HomesteadItemKind.Building;
                _buildCatalogIndex = 0;
                _previewCacheKey = int.MinValue;
            }
            else if (_buildPrevAction != null && _buildPrevAction.WasPressedThisFrame())
            {
                CycleBuildCatalog(-1);
            }
            else if (_buildNextAction != null && _buildNextAction.WasPressedThisFrame())
            {
                CycleBuildCatalog(1);
            }
            else if (_buildRotateLeftAction != null && _buildRotateLeftAction.WasPressedThisFrame())
            {
                _buildYawDeg = (_buildYawDeg + 345f) % 360f;
            }
            else if (_buildRotateRightAction != null && _buildRotateRightAction.WasPressedThisFrame())
            {
                _buildYawDeg = (_buildYawDeg + 15f) % 360f;
            }
            else if (_buildOpenPaletteAction != null && _buildOpenPaletteAction.WasPressedThisFrame())
            {
                OpenHomesteadBuildPaletteOverlay();
            }
            else if (_buildPlaceAction != null && _buildPlaceAction.WasPressedThisFrame())
            {
                TryPlaceCurrentHomesteadItem();
            }
            else if (_buildDemolishAction != null && _buildDemolishAction.WasPressedThisFrame())
            {
                TryDemolishNearestHomesteadItem();
            }
        }

        private void CycleBuildCatalog(int delta)
        {
            int count = _buildCategory == HomesteadItemKind.Building
                ? HomesteadPlacementRules.Buildings.Count
                : HomesteadPlacementRules.CuratedEverydayObjects.Count;
            if (count == 0) return;
            _buildCatalogIndex = (_buildCatalogIndex % count + count + delta) % count;
            _previewCacheKey = int.MinValue;
        }

        private string CurrentBuildCatalogId()
        {
            if (_buildCategory == HomesteadItemKind.Building)
            {
                int idx = Mathf.Clamp(_buildCatalogIndex, 0, HomesteadPlacementRules.Buildings.Count - 1);
                return HomesteadPlacementRules.Buildings[idx].CatalogId;
            }

            int objIdx = Mathf.Clamp(_buildCatalogIndex, 0, HomesteadPlacementRules.CuratedEverydayObjects.Count - 1);
            return HomesteadPlacementRules.CuratedEverydayObjects[objIdx];
        }

        private string CurrentBuildDisplayLabel()
        {
            string id = CurrentBuildCatalogId();
            if (_buildCategory == HomesteadItemKind.Building && HomesteadPlacementRules.TryFindBuilding(id, out HomesteadBlueprintSpec spec))
            {
                return BuildingDisplayLabel(spec);
            }
            return ObjectDisplayLabel(id);
        }

        private string BuildingDisplayLabel(in HomesteadBlueprintSpec spec)
        {
            string key = "ui.homestead.building." + spec.CatalogId;
            string loc = _copy.Ui(key);
            return !string.Equals(loc, key, StringComparison.Ordinal) ? loc : spec.DefaultLabel;
        }

        private string ObjectDisplayLabel(string catalogId)
        {
            string key = "ui.homestead.object." + catalogId;
            string loc = _copy.Ui(key);
            return !string.Equals(loc, key, StringComparison.Ordinal) ? loc : catalogId;
        }

        private string ArchRegionLabel(ArchRegion region)
        {
            string key = "ui.arch.region." + region;
            string loc = _copy.Ui(key);
            return !string.Equals(loc, key, StringComparison.Ordinal) ? loc : region.ToString();
        }

        private string ArchEraLabel(ArchEra era)
        {
            string key = "ui.arch.era." + era;
            string loc = _copy.Ui(key);
            return !string.Equals(loc, key, StringComparison.Ordinal) ? loc : era.ToString();
        }

        private void UpdateHomesteadPreviewPose()
        {
            if (_rig == null || _rig.Character == null || _surface == null)
            {
                return;
            }

            float3 playerPos = PlayerPosition();
            float3 playerDir = _rig.Config.ToDirection(playerPos);
            PlanetFrame frame = PlanetFrame.FromUp(playerDir);
            float3 fwd = (float3)_rig.Character.transform.forward;
            float3 tangentFwd = fwd - frame.Up * math.dot(fwd, frame.Up);
            if (math.lengthsq(tangentFwd) <= 1e-5f)
            {
                tangentFwd = frame.North;
            }
            tangentFwd = math.normalize(tangentFwd);

            float arcRad = 5.0f / _rig.Config.Radius;
            float3 targetDir = math.normalize(playerDir * math.cos(arcRad) + tangentFwd * math.sin(arcRad));
            float groundAlt = _surface.GroundAltitude(targetDir);

            HomesteadPlanet h = _setup.Services?.Save?.FindHomestead(_setup.HomesteadId);
            _homesteadOccupancyBuffer.Clear();
            if (h != null)
            {
                for (int i = 0; i < h.PlacedItems.Count; i++)
                {
                    HomesteadPlacedItem item = h.PlacedItems[i];
                    _homesteadOccupancyBuffer.Add((new float3(item.DirX, item.DirY, item.DirZ),
                        item.Kind == HomesteadItemKind.Building));
                }
            }

            _lastPreviewDir = targetDir;
            _lastPreviewValid = HomesteadPlacementRules.ValidatePlacement(
                targetDir,
                groundAlt,
                seaLevel: 0f,
                _rig.Config.Radius,
                _buildCategory == HomesteadItemKind.Building,
                _homesteadOccupancyBuffer,
                HomesteadPlanet.MaxPlacedItems);

            if (_homesteadToonShader == null)
            {
                return;
            }

            EnsureHomesteadPreviewMesh();
            if (_homesteadPreviewRoot == null)
            {
                return;
            }

            _homesteadPreviewRoot.SetActive(true);
            float3 world = _rig.Config.ToWorld(targetDir, groundAlt);
            PlanetFrame targetFrame = PlanetFrame.FromUp(targetDir);
            Quaternion rot = Quaternion.LookRotation((Vector3)targetFrame.North, (Vector3)targetFrame.Up)
                             * Quaternion.AngleAxis(_buildYawDeg, Vector3.up);
            _homesteadPreviewRoot.transform.SetPositionAndRotation((Vector3)world, rot);

            if (_homesteadPreviewRenderer != null)
            {
                Material mat = _lastPreviewValid == PlacementValidationResult.Ok
                    ? _homesteadPreviewValidMat
                    : _homesteadPreviewInvalidMat;
                int subCount = _homesteadPreviewMesh != null ? Math.Max(1, _homesteadPreviewMesh.subMeshCount) : 1;
                var mats = new Material[subCount];
                for (int i = 0; i < subCount; i++) mats[i] = mat;
                _homesteadPreviewRenderer.sharedMaterials = mats;
            }
        }

        private void EnsureHomesteadPreviewMesh()
        {
            int key = ((int)_buildCategory << 24) ^ (_buildCatalogIndex << 16) ^ ((int)_buildRegion << 8) ^ (int)_buildEra;
            if (_homesteadPreviewRoot != null && _previewCacheKey == key)
            {
                return;
            }

            _previewCacheKey = key;
            if (_homesteadPreviewRoot == null)
            {
                _homesteadPreviewRoot = new GameObject("HomesteadBuildPreview");
                _homesteadPreviewRoot.transform.SetParent(transform, false);
                _homesteadPreviewFilter = _homesteadPreviewRoot.AddComponent<MeshFilter>();
                _homesteadPreviewRenderer = _homesteadPreviewRoot.AddComponent<MeshRenderer>();
            }

            if (_homesteadPreviewMesh != null)
            {
                Destroy(_homesteadPreviewMesh);
                _homesteadPreviewMesh = null;
            }

            string id = CurrentBuildCatalogId();
            _homesteadPreviewMesh = BuildSandboxMesh(_buildCategory, id, _buildRegion, _buildEra, 0x70524556UL);
            _homesteadPreviewFilter.sharedMesh = _homesteadPreviewMesh;
        }

        private void SetHomesteadPreviewVisible(bool visible)
        {
            if (_homesteadPreviewRoot != null && _homesteadPreviewRoot.activeSelf != visible)
            {
                _homesteadPreviewRoot.SetActive(visible);
            }
        }

        private const string LocalHomesteadOwnerId = "local_owner";

        private string ResolveLocalHomesteadActorId()
        {
            if (_netClient != null && _netClient.HandshakeCompleted && _netClient.Handshake.Accepted)
            {
                return "peer_" + _netClient.Handshake.AssignedPeerId;
            }

            return LocalHomesteadOwnerId;
        }

        /// <summary>Evaluates multiplayer Homestead ACL and anti-grief rules for an operation (P4-13).</summary>
        /// <remarks>Pre: homestead != null; actorPlayerId non-whitespace. Post: returns deterministic decision. Side effects: updates AccessControlJson audit log on Demolish.</remarks>
        internal static HomesteadAccessDecision EvaluateHomesteadOperation(
            HomesteadPlanet homestead,
            string actorPlayerId,
            HomesteadOperation op,
            HomesteadDemolishContext? demolishContext = null)
        {
            HomesteadAccessPolicy policy = HomesteadAccessSaveAdapter.DeserializePolicyOrLegacyDefault(
                homestead.AccessControlJson,
                homestead.HomesteadId,
                LocalHomesteadOwnerId,
                out HomesteadDemolishAuditLog auditLog);

            HomesteadAccessDecision decision = HomesteadAccessControlRules.EvaluateOperation(
                policy,
                actorPlayerId,
                op,
                demolishContext,
                auditLog);

            if (op == HomesteadOperation.Demolish && demolishContext.HasValue)
            {
                homestead.SetAccessControlJson(HomesteadAccessSaveAdapter.SerializePolicyToJson(policy, auditLog));
            }

            return decision;
        }

        private void TryPlaceCurrentHomesteadItem()
        {
            LobbySave save = _setup.Services?.Save;
            HomesteadPlanet h = save?.FindHomestead(_setup.HomesteadId);
            if (save == null || h == null)
            {
                return;
            }

            HomesteadAccessDecision access = EvaluateHomesteadOperation(h, ResolveLocalHomesteadActorId(), HomesteadOperation.Place);
            if (!access.Allowed)
            {
                Toast("ACL denied: " + access.DenyReason);
                return;
            }

            UpdateHomesteadPreviewPose();
            if (_lastPreviewValid != PlacementValidationResult.Ok)
            {
                Toast(_copy.Ui("ui.homestead.place_invalid." + _lastPreviewValid));
                return;
            }

            string catalogId = CurrentBuildCatalogId();
            // Everyday objects complete immediately; architectural buildings start at 50% blueprint (or 100% if no builders? start at 0% so builders/assist finish them, or 100% for camp_hub/everyday objects).
            int initialProgress = _buildCategory == HomesteadItemKind.EverydayObject
                ? HomesteadPlacedItem.FullBuildProgressPpm
                : 0;

            LobbySave candidate = save.Clone();
            candidate.PlaceHomesteadItem(
                h.HomesteadId,
                _buildCategory,
                catalogId,
                (int)_buildRegion,
                (int)_buildEra,
                _lastPreviewDir.x,
                _lastPreviewDir.y,
                _lastPreviewDir.z,
                _buildYawDeg,
                initialProgress);

            if (!_setup.Services.CommitSave(candidate, out string err))
            {
                Toast(err);
                return;
            }

            RebuildHomesteadPlacedObjects();
            Toast(_copy.Ui("ui.homestead.placed_toast").Replace("{item}", CurrentBuildDisplayLabel()));
        }

        private void TryDemolishNearestHomesteadItem()
        {
            LobbySave save = _setup.Services?.Save;
            HomesteadPlanet h = save?.FindHomestead(_setup.HomesteadId);
            if (save == null || h == null || h.PlacedItems.Count == 0 || _rig == null)
            {
                Toast(_copy.Ui("ui.homestead.demolish_none"));
                return;
            }

            float3 playerDir = _rig.Config.ToDirection(PlayerPosition());
            float radius = _rig.Config.Radius;
            int bestId = -1;
            HomesteadPlacedItem bestItem = default;
            float bestDist = 8.0f;
            for (int i = 0; i < h.PlacedItems.Count; i++)
            {
                HomesteadPlacedItem item = h.PlacedItems[i];
                float dist = math.distance(playerDir, new float3(item.DirX, item.DirY, item.DirZ)) * radius;
                if (dist <= bestDist)
                {
                    bestDist = dist;
                    bestId = item.PlacementId;
                    bestItem = item;
                }
            }

            if (bestId < 0)
            {
                Toast(_copy.Ui("ui.homestead.demolish_none"));
                return;
            }

            var demolishCtx = new HomesteadDemolishContext(
                bestItem.PlacementId,
                bestItem.CatalogId,
                LocalHomesteadOwnerId,
                bestItem.Kind == HomesteadItemKind.Building && bestItem.IsCompleted,
                _netTickCounter);
            LobbySave candidate = save.Clone();
            HomesteadPlanet candidateHomestead = candidate.FindHomestead(h.HomesteadId);
            HomesteadAccessDecision access = EvaluateHomesteadOperation(
                candidateHomestead, ResolveLocalHomesteadActorId(), HomesteadOperation.Demolish, demolishCtx);
            if (!access.Allowed)
            {
                _setup.Services.CommitSave(candidate, out _);
                Toast("ACL denied: " + access.DenyReason);
                return;
            }

            if (candidate.RemoveHomesteadItem(h.HomesteadId, bestId) &&
                _setup.Services.CommitSave(candidate, out string err))
            {
                RebuildHomesteadPlacedObjects();
                Toast(_copy.Ui("ui.homestead.demolished_toast"));
            }
        }

        private void OpenHomesteadBuildPaletteOverlay()
        {
            if (!_setup.IsHomesteadPlanet || _setup.Services?.Save == null)
            {
                return;
            }

            OpenServiceOverlay();
            LobbySave save = _setup.Services.Save;
            HomesteadPlanet h = save.FindHomestead(_setup.HomesteadId);
            string currentName = CurrentBuildDisplayLabel();
            string regionText = ArchRegionLabel(_buildRegion);
            string eraText = ArchEraLabel(_buildEra);
            _serviceOverlay.Show(
                _copy.Ui("ui.homestead.palette_title"),
                _copy.Ui("ui.homestead.palette_subtitle")
                    .Replace("{item}", currentName)
                    .Replace("{region}", regionText)
                    .Replace("{era}", eraText)
                    .Replace("{yaw}", _buildYawDeg.ToString("0")));

            _serviceOverlay.SetTabs(
                (_copy.Ui("ui.homestead.tab_buildings"), _buildCategory == HomesteadItemKind.Building, () =>
                {
                    _buildCategory = HomesteadItemKind.Building;
                    _buildCatalogIndex = 0;
                    _previewCacheKey = int.MinValue;
                    OpenHomesteadBuildPaletteOverlay();
                }),
                (_copy.Ui("ui.homestead.tab_objects"), _buildCategory == HomesteadItemKind.EverydayObject, () =>
                {
                    _buildCategory = HomesteadItemKind.EverydayObject;
                    _buildCatalogIndex = 0;
                    _previewCacheKey = int.MinValue;
                    OpenHomesteadBuildPaletteOverlay();
                }));

            _serviceOverlay.AddActionCard(
                _copy.Ui("ui.homestead.palette_settings_title"),
                _copy.Ui("ui.homestead.palette_settings_body"),
                (_copy.Ui("ui.homestead.palette_region_btn").Replace("{region}", regionText), () =>
                {
                    _buildRegion = (ArchRegion)(((int)_buildRegion + 1) % 10);
                    _previewCacheKey = int.MinValue;
                    OpenHomesteadBuildPaletteOverlay();
                }, true, false),
                (_copy.Ui("ui.homestead.palette_era_btn").Replace("{era}", eraText), () =>
                {
                    _buildEra = (ArchEra)(((int)_buildEra + 1) % 8);
                    _previewCacheKey = int.MinValue;
                    OpenHomesteadBuildPaletteOverlay();
                }, true, false),
                (_copy.Ui("ui.homestead.palette_rotate_btn").Replace("{yaw}", _buildYawDeg.ToString("0")), () =>
                {
                    _buildYawDeg = (_buildYawDeg + 45f) % 360f;
                    OpenHomesteadBuildPaletteOverlay();
                }, true, false),
                (_copy.Ui("ui.homestead.palette_place_now"), () =>
                {
                    CloseServiceOverlay();
                    TryPlaceCurrentHomesteadItem();
                }, true, true));

            if (h != null)
            {
                int unfinishedId = -1;
                for (int i = 0; i < h.PlacedItems.Count; i++)
                {
                    if (!h.PlacedItems[i].IsCompleted)
                    {
                        unfinishedId = h.PlacedItems[i].PlacementId;
                        break;
                    }
                }

                _serviceOverlay.AddActionCard(
                    _copy.Ui("ui.homestead.palette_progress_title"),
                    _copy.Ui("ui.homestead.palette_progress_body")
                        .Replace("{count}", h.PlacedItems.Count.ToString())
                        .Replace("{max}", HomesteadPlanet.MaxPlacedItems.ToString()),
                    (_copy.Ui("ui.homestead.palette_assist_btn"), () =>
                    {
                        if (unfinishedId > 0)
                        {
                            LobbySave candidate = save.Clone();
                            candidate.AdvanceHomesteadItemProgress(h.HomesteadId, unfinishedId, HomesteadPlacedItem.FullBuildProgressPpm);
                            if (_setup.Services.CommitSave(candidate, out _))
                            {
                                RebuildHomesteadPlacedObjects();
                                Toast(_copy.Ui("ui.homestead.blueprint_finished"));
                            }
                        }
                        OpenHomesteadBuildPaletteOverlay();
                    }, unfinishedId > 0, false),
                    (_copy.Ui("ui.homestead.palette_demolish_btn"), () =>
                    {
                        CloseServiceOverlay();
                        TryDemolishNearestHomesteadItem();
                    }, h.PlacedItems.Count > 0, false));
            }

            if (_buildCategory == HomesteadItemKind.Building)
            {
                for (int i = 0; i < HomesteadPlacementRules.Buildings.Count; i++)
                {
                    int idx = i;
                    HomesteadBlueprintSpec bp = HomesteadPlacementRules.Buildings[i];
                    Texture2D bpThumb = Thumbnails().GetBuilding(bp, _buildRegion, _buildEra);
                    _serviceOverlay.AddVisualActionCard(
                        BuildingDisplayLabel(bp),
                        _copy.Ui("ui.homestead.palette_size_meta")
                            .Replace("{w}", bp.WidthM.ToString("0.#"))
                            .Replace("{d}", bp.DepthM.ToString("0.#"))
                            .Replace("{storeys}", bp.Storeys.ToString()),
                        bpThumb,
                        idx == _buildCatalogIndex ? _copy.Ui("ui.homestead.palette_selected") : $"{bp.Storeys}F",
                        idx == _buildCatalogIndex ? "badge-ok" : "badge-info",
                        (idx == _buildCatalogIndex ? _copy.Ui("ui.homestead.palette_selected") : _copy.Ui("ui.homestead.palette_select_bp"), () =>
                        {
                            _buildCatalogIndex = idx;
                            _previewCacheKey = int.MinValue;
                            CloseServiceOverlay();
                            TryPlaceCurrentHomesteadItem();
                        }, true, idx == _buildCatalogIndex));
                }
            }
            else
            {
                for (int i = 0; i < HomesteadPlacementRules.CuratedEverydayObjects.Count; i++)
                {
                    int idx = i;
                    string objId = HomesteadPlacementRules.CuratedEverydayObjects[i];
                    Texture2D objThumb = Thumbnails().GetEverydayObject(objId, _buildRegion, _buildEra);
                    _serviceOverlay.AddVisualActionCard(
                        ObjectDisplayLabel(objId),
                        _copy.Ui("ui.homestead.palette_object_desc"),
                        objThumb,
                        idx == _buildCatalogIndex ? _copy.Ui("ui.homestead.palette_selected") : ArchEraLabel(_buildEra),
                        idx == _buildCatalogIndex ? "badge-ok" : "badge-info",
                        (idx == _buildCatalogIndex ? _copy.Ui("ui.homestead.palette_selected_place") : _copy.Ui("ui.homestead.palette_select_place"), () =>
                        {
                            _buildCatalogIndex = idx;
                            _previewCacheKey = int.MinValue;
                            CloseServiceOverlay();
                            TryPlaceCurrentHomesteadItem();
                        }, true, idx == _buildCatalogIndex));
                }
            }

            _serviceOverlay.AddFooterButton(_copy.Ui("ui.journal.close"), CloseServiceOverlay, true);
        }

        private void RebuildHomesteadPlacedObjects()
        {
            DisposeHomesteadPlacedViews();
            if (_setup == null || !_setup.IsHomesteadPlanet || _surface == null || _rig == null)
            {
                return;
            }

            HomesteadPlanet h = ResolveActiveHomestead();
            if (h == null)
            {
                return;
            }

            for (int i = 0; i < h.PlacedItems.Count; i++)
            {
                HomesteadPlacedItem item = h.PlacedItems[i];
                var inst = new HomesteadPlacedInstance
                {
                    Item = item,
                    Direction = math.normalize(new float3(item.DirX, item.DirY, item.DirZ)),
                };
                if (_homesteadToonShader != null || _homesteadSceneryShader != null)
                {
                    BuildHomesteadPlacedView(inst);
                }
                _homesteadPlacedViews.Add(inst);
            }
            SyncHomesteadColliderBudget();
        }

        // REQ: P4-13 / P1-03 — keep placed-item physics colliders enabled only within ~128 m of the player and capped
        // at HomesteadMaxActiveColliders so a max-capacity (128-item) homestead stays within physics budget with zero GC.
        private void SyncHomesteadColliderBudget()
        {
            if (_homesteadPlacedViews.Count == 0 || _rig == null)
            {
                return;
            }

            float radius = _rig.Config.Radius;
            float3 playerDir = _rig.Config.ToDirection(PlayerPosition());
            float maxChord = HomesteadColliderActiveRadiusM / math.max(1f, radius);
            float maxChordSq = maxChord * maxChord;

            _homesteadColliderScratch.Clear();
            for (int i = 0; i < _homesteadPlacedViews.Count; i++)
            {
                HomesteadPlacedInstance inst = _homesteadPlacedViews[i];
                if (inst.Collider == null) continue;
                float distSq = math.distancesq(playerDir, inst.Direction);
                if (distSq <= maxChordSq)
                {
                    _homesteadColliderScratch.Add((i, distSq));
                }
                else if (inst.Collider.enabled)
                {
                    inst.Collider.enabled = false;
                }
            }

            if (_homesteadColliderScratch.Count <= HomesteadMaxActiveColliders)
            {
                for (int k = 0; k < _homesteadColliderScratch.Count; k++)
                {
                    BoxCollider col = _homesteadPlacedViews[_homesteadColliderScratch[k].Index].Collider;
                    if (!col.enabled) col.enabled = true;
                }
                return;
            }

            _homesteadColliderScratch.Sort(HomesteadColliderDistCompare);
            for (int k = 0; k < _homesteadColliderScratch.Count; k++)
            {
                BoxCollider col = _homesteadPlacedViews[_homesteadColliderScratch[k].Index].Collider;
                bool shouldEnable = k < HomesteadMaxActiveColliders;
                if (col.enabled != shouldEnable) col.enabled = shouldEnable;
            }
        }

        private void BuildHomesteadPlacedView(HomesteadPlacedInstance inst)
        {
            HomesteadPlacedItem item = inst.Item;
            float3 dir = new float3(item.DirX, item.DirY, item.DirZ);
            float groundAlt = _surface.GroundAltitude(dir);
            float3 world = _rig.Config.ToWorld(dir, groundAlt - 0.1f);
            PlanetFrame frame = PlanetFrame.FromUp(dir);
            Quaternion rot = Quaternion.LookRotation((Vector3)frame.North, (Vector3)frame.Up)
                             * Quaternion.AngleAxis(item.YawDeg, Vector3.up);

            var root = new GameObject($"HomesteadItem_{item.PlacementId}_{item.CatalogId}");
            root.transform.SetParent(transform, false);
            root.transform.SetPositionAndRotation((Vector3)world, rot);

            var region = (ArchRegion)item.ArchRegion;
            var era = (ArchEra)item.ArchEra;
            Mesh mesh = BuildSandboxMesh(item.Kind, item.CatalogId, region, era,
                _setup.Seed ^ ((ulong)item.PlacementId * 0x9E3779B97F4A7C15UL));
            inst.Owned.Add(mesh);
            root.AddComponent<MeshFilter>().sharedMesh = mesh;

            MeshRenderer renderer = root.AddComponent<MeshRenderer>();
            Material[] completedMats = BuildCompletedMaterials(item.Kind, item.CatalogId, region, era, mesh.subMeshCount, inst.Owned);
            inst.CompletedMaterials = completedMats;

            if (!item.IsCompleted && _homesteadBlueprintMat != null)
            {
                var bpMats = new Material[Math.Max(1, mesh.subMeshCount)];
                for (int i = 0; i < bpMats.Length; i++) bpMats[i] = _homesteadBlueprintMat;
                renderer.sharedMaterials = bpMats;
            }
            else
            {
                renderer.sharedMaterials = completedMats;
            }

            BoxCollider collider;
            if (item.Kind == HomesteadItemKind.Building &&
                HomesteadPlacementRules.TryFindBuilding(item.CatalogId, out HomesteadBlueprintSpec bp))
            {
                var archSpec = new ArchSpec(bp.MeshKind, region, era, bp.WidthM, bp.DepthM, bp.Storeys, 0.35f, 1UL);
                Vector3 body = ArchitectureMeshes.BodySize(archSpec);
                collider = root.AddComponent<BoxCollider>();
                collider.size = body;
                collider.center = new Vector3(0f, body.y * 0.5f, 0f);
            }
            else
            {
                collider = root.AddComponent<BoxCollider>();
                collider.size = new Vector3(0.9f, 1.0f, 0.9f);
                collider.center = new Vector3(0f, 0.5f, 0f);
            }

            inst.Root = root;
            inst.Renderer = renderer;
            inst.Collider = collider;
        }

        private Mesh BuildSandboxMesh(HomesteadItemKind kind, string catalogId, ArchRegion region, ArchEra era, ulong seed)
        {
            if (kind == HomesteadItemKind.Building &&
                HomesteadPlacementRules.TryFindBuilding(catalogId, out HomesteadBlueprintSpec bp))
            {
                var spec = new ArchSpec(bp.MeshKind, region, era, bp.WidthM, bp.DepthM, bp.Storeys, 0.35f, seed);
                return ArchitectureMeshes.Build(spec);
            }

            if (Enum.TryParse(catalogId, ignoreCase: true, out ObjectFunction fn))
            {
                ObjectKitTable kit = ObjectKitTable.Shared;
                if (kit != null)
                {
                    ObjectLookSpec lookSpec = ObjectLooks.Sample(fn, region, era, ArchMix.Pure(region, era), seed);
                    if (ObjectMeshes.TryBuild(lookSpec, kit, out Mesh objMesh))
                    {
                        return objMesh;
                    }
                }
            }

            // Fallback placeholder box when kit resources are absent in minimal test environments.
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Mesh copy = UnityEngine.Object.Instantiate(cube.GetComponent<MeshFilter>().sharedMesh);
            Destroy(cube);
            return copy;
        }

        private Material[] BuildCompletedMaterials(
            HomesteadItemKind kind,
            string catalogId,
            ArchRegion region,
            ArchEra era,
            int subMeshCount,
            List<UnityEngine.Object> owned)
        {
            if (kind == HomesteadItemKind.Building &&
                HomesteadPlacementRules.TryFindBuilding(catalogId, out HomesteadBlueprintSpec bp) &&
                _homesteadSceneryShader != null &&
                subMeshCount >= ArchitectureMeshes.SubMeshCount)
            {
                var key = (region, era, bp.MeshKind);
                if (!_homesteadBuildingMaterialCache.TryGetValue(key, out Material[] cached))
                {
                    // REQ: P4-13 — share instanced materials per (region, era, kind) so up to 128 buildings SRP-batch cleanly.
                    ArchPalette p = ArchitectureMeshes.PaletteFor(region, era, bp.MeshKind);
                    cached = new Material[ArchitectureMeshes.SubMeshCount];
                    cached[ArchitectureMeshes.WallSubMesh] = PlanetLook.SceneryMaterial(
                        _homesteadSceneryShader, p.Wall, p.Weathering, p.WeatheringStrength, 0f, 0f, 0f);
                    cached[ArchitectureMeshes.RoofSubMesh] = PlanetLook.SceneryMaterial(
                        _homesteadSceneryShader, p.Roof, p.Weathering, p.WeatheringStrength, 0f, 0f, 0f);
                    cached[ArchitectureMeshes.TrimSubMesh] = PlanetLook.SceneryMaterial(
                        _homesteadSceneryShader, p.Trim, p.Trim, 0f, 0f, 0f, 0f);
                    cached[ArchitectureMeshes.GlowSubMesh] = PlanetLook.SceneryMaterial(
                        _homesteadSceneryShader, p.Glow, p.Glow, 0f, 0f, 0f, 0.9f);
                    for (int i = 0; i < cached.Length; i++)
                    {
                        if (cached[i] != null) cached[i].enableInstancing = true;
                        _homesteadSharedMaterials.Add(cached[i]);
                    }
                    _homesteadBuildingMaterialCache[key] = cached;
                }
                return cached;
            }

            if (_homesteadObjectMaterials != null && subMeshCount == _homesteadObjectMaterials.Length)
            {
                return _homesteadObjectMaterials;
            }

            if (_homesteadFallbackMat == null)
            {
                _homesteadFallbackMat = _homesteadToonShader != null
                    ? PlanetLook.CreatureMaterial(_homesteadToonShader, new Color(0.82f, 0.78f, 0.68f), 0f)
                    : new Material(Shader.Find("Hidden/InternalErrorShader"));
                _homesteadFallbackMat.enableInstancing = true;
                _homesteadSharedMaterials.Add(_homesteadFallbackMat);
            }
            var arr = new Material[Math.Max(1, subMeshCount)];
            for (int i = 0; i < arr.Length; i++) arr[i] = _homesteadFallbackMat;
            return arr;
        }

        internal void RebuildHomesteadStationedViews()
        {
            DisposeHomesteadCreatureViews();
            if (_setup == null || !_setup.IsHomesteadPlanet || _viewFactory == null || _rig == null || _surface == null)
            {
                return;
            }

            LobbySave save = _setup.Services?.Save;
            HomesteadPlanet h = save?.FindHomestead(_setup.HomesteadId);
            if (save == null || h == null || _setup.Database == null)
            {
                return;
            }

            float3 anchorDir = StartAnchorDirection();
            PlanetFrame anchorFrame = PlanetFrame.FromUp(anchorDir);
            for (int i = 0; i < h.Assignments.Count; i++)
            {
                HomesteadAssignment assign = h.Assignments[i];
                OwnedCreature owned = save.Get(assign.CreatureInstanceId);
                if (!_setup.Database.TryGet(owned.SpeciesId, out CreatureDef def))
                {
                    continue;
                }

                bool isGuardian = owned.InstanceId == h.GuardianBossInstanceId;
                SpawnRole role = isGuardian ? SpawnRole.Boss : SpawnRole.Normal;
                float radiusM = StageBodyRadiusM(def.Stage);
                ICreatureView view = _viewFactory.Create(new CreatureViewRequest(
                    def,
                    ally: true,
                    role,
                    radiusM,
                    owned.Look ?? IndividualLook.Neutral));

                float angle = i * (2f * math.PI / Math.Max(1, h.Assignments.Count));
                float ringRadiusM = isGuardian ? 4.5f : 7.5f + (i % 3) * 2.2f;
                float3 offsetDir = math.normalize(
                    anchorDir + (anchorFrame.East * math.cos(angle) + anchorFrame.North * math.sin(angle)) * (ringRadiusM / _rig.Config.Radius));
                float alt = _surface.GroundAltitude(offsetDir);
                float3 pos = _rig.Config.ToWorld(offsetDir, alt);
                PlanetFrame f = PlanetFrame.FromUp(offsetDir);
                float3 lookDir = math.normalize(anchorDir - offsetDir);
                float3 tangentLook = lookDir - f.Up * math.dot(lookDir, f.Up);
                if (math.lengthsq(tangentLook) <= 1e-5f) tangentLook = f.North;
                view.Root.SetPositionAndRotation((Vector3)pos, Quaternion.LookRotation((Vector3)tangentLook, (Vector3)f.Up));
                view.Root.gameObject.SetActive(true);
                _homesteadCreatureViews.Add(view);
            }
        }

        private static Material CreateHologramMaterial(Shader shader, Color color)
        {
            var mat = new Material(shader);
            mat.SetColor("_BaseColor", color);
            return mat;
        }

        private static float StageBodyRadiusM(CreatureStage stage) => stage switch
        {
            CreatureStage.Juvenile => 0.65f,
            CreatureStage.Adolescent => 0.90f,
            CreatureStage.Adult => 1.15f,
            CreatureStage.Overload => 1.35f,
            _ => 0.75f,
        };

        private void OpenHomesteadClaimPrompt(int capturedIndex, CreatureDef bossDef, WildInfo wildInfo)
        {
            LobbySave save = _setup.Services?.Save;
            if (save == null || !save.NgPlusUnlocked)
            {
                return;
            }

            PlanetSize size = CurrentPlanetSize();
            Element mainElement = _plan != null && _plan.Elements != null && _plan.Elements.Shares.Count > 0
                ? _plan.Elements.Shares[0].Element
                : Element.Wood;
            string planetName = _copy.PlanetName(_setup.PlanetType.Id, _setup.Seed);
            string bossName = _copy.Name(bossDef.Id);
            int unlocked = save.UnlockedHomesteadSlotCount();

            Texture2D claimGlobe = UiProceduralArt.PlanetGlobe(_setup.PlanetType.Id, mainElement);
            OpenServiceOverlay();
            if (save.Homesteads.Count < unlocked)
            {
                _serviceOverlay.Show(
                    _copy.Ui("ui.homestead.claim_title"),
                    _copy.Ui("ui.homestead.claim_subtitle")
                        .Replace("{planet}", planetName)
                        .Replace("{boss}", bossName));
                _serviceOverlay.AddChoiceDialog(
                    $"{planetName}（{_copy.Planet(_setup.PlanetType.Id)}）",
                    _copy.Ui("ui.homestead.claim_card_body")
                        .Replace("{boss}", bossName)
                        .Replace("{used}", save.Homesteads.Count.ToString())
                        .Replace("{unlocked}", unlocked.ToString()),
                    claimGlobe,
                    (_copy.Ui("ui.homestead.claim_confirm"), () =>
                    {
                        _outcome.PendingHomesteadClaim = new RunOutcome.HomesteadClaimRequest(
                            _setup.Seed,
                            _setup.PlanetType.Id,
                            size,
                            _setup.BossStage,
                            mainElement,
                            planetName,
                            capturedIndex);
                        CloseServiceOverlay();
                        Toast(_copy.Ui("ui.homestead.claim_queued").Replace("{planet}", planetName));
                    }, true, true),
                    (_copy.Ui("ui.homestead.claim_skip"), CloseServiceOverlay, true, false));
            }
            else
            {
                _serviceOverlay.Show(
                    _copy.Ui("ui.homestead.claim_full_title"),
                    _copy.Ui("ui.homestead.claim_full_subtitle")
                        .Replace("{used}", save.Homesteads.Count.ToString())
                        .Replace("{unlocked}", unlocked.ToString()));
                _serviceOverlay.AddDialogueBox(
                    _copy.Ui("ui.homestead.claim_full_title"),
                    _copy.Ui("ui.homestead.claim_full_subtitle")
                        .Replace("{used}", save.Homesteads.Count.ToString())
                        .Replace("{unlocked}", unlocked.ToString()),
                    claimGlobe);
                for (int i = 0; i < save.Homesteads.Count; i++)
                {
                    HomesteadPlanet existing = save.Homesteads[i];
                    int libId = existing.HomesteadId;
                    string libName = existing.DisplayName;
                    Texture existingGlobe = UiProceduralArt.PlanetGlobe(existing.PlanetTypeId, existing.MainElement);
                    _serviceOverlay.AddVisualActionCard(
                        _copy.Ui("ui.homestead.claim_liberate_title")
                            .Replace("{liberate}", libName)
                            .Replace("{planet}", planetName),
                        _copy.Ui("ui.homestead.claim_liberate_body")
                            .Replace("{liberate}", libName)
                            .Replace("{boss}", bossName),
                        existingGlobe,
                        null,
                        null,
                        (_copy.Ui("ui.homestead.claim_liberate_btn"), () =>
                        {
                            _outcome.PendingHomesteadClaim = new RunOutcome.HomesteadClaimRequest(
                                _setup.Seed,
                                _setup.PlanetType.Id,
                                size,
                                _setup.BossStage,
                                mainElement,
                                planetName,
                                capturedIndex,
                                liberateHomesteadId: libId);
                            CloseServiceOverlay();
                            Toast(_copy.Ui("ui.homestead.claim_queued").Replace("{planet}", planetName));
                        }, true, true));
                }
                _serviceOverlay.AddFooterButton(_copy.Ui("ui.homestead.claim_skip"), CloseServiceOverlay, false);
            }
        }

        private void DisposeHomesteadPlacedViews()
        {
            for (int i = 0; i < _homesteadPlacedViews.Count; i++)
            {
                HomesteadPlacedInstance inst = _homesteadPlacedViews[i];
                if (inst.Root != null) Destroy(inst.Root);
                for (int o = 0; o < inst.Owned.Count; o++)
                {
                    if (inst.Owned[o] != null) Destroy(inst.Owned[o]);
                }
            }
            _homesteadPlacedViews.Clear();
        }

        private void DisposeHomesteadCreatureViews()
        {
            for (int i = 0; i < _homesteadCreatureViews.Count; i++)
            {
                _homesteadCreatureViews[i]?.Dispose();
            }
            _homesteadCreatureViews.Clear();
        }

        private void DisposeHomestead()
        {
            DisposeHomesteadPlacedViews();
            DisposeHomesteadCreatureViews();
            if (_homesteadPreviewRoot != null)
            {
                Destroy(_homesteadPreviewRoot);
                _homesteadPreviewRoot = null;
            }
            if (_homesteadPreviewMesh != null)
            {
                Destroy(_homesteadPreviewMesh);
                _homesteadPreviewMesh = null;
            }
            for (int i = 0; i < _homesteadSharedMaterials.Count; i++)
            {
                if (_homesteadSharedMaterials[i] != null) Destroy(_homesteadSharedMaterials[i]);
            }
            _homesteadSharedMaterials.Clear();
            _homesteadBuildingMaterialCache.Clear();
            _homesteadColliderScratch.Clear();
            _homesteadObjectMaterials = null;
            _homesteadBlueprintMat = null;
            _homesteadFallbackMat = null;
            _homesteadPreviewValidMat = null;
            _homesteadPreviewInvalidMat = null;
            _homesteadBuildMode = false;
            _buildInput?.Disable();
            _buildInput?.Dispose();
            _buildInput = null;
        }
    }
}
