using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Crafting;
using Cosmimera.Creatures;
using Cosmimera.GameData;

namespace Cosmimera.Save
{
    /// <summary>Work assignment for a Creature Box creature stationed on a Homestead planet.</summary>
    /// <remarks>REQ: docs/design/lobby-meta.md#星球家園系統. Pre: none. Post: defined enum values. Side effects: none.</remarks>
    public enum HomesteadJob
    {
        /// <summary>Residing peacefully on the homestead without an active production task (default for Guardian BOSS).</summary>
        Idle = 0,

        /// <summary>Assists egg incubation progress across settlement and rest cycles.</summary>
        Hatching = 1,

        /// <summary>Gathers elemental and local crafting materials into the homestead pending buffer.</summary>
        Production = 2,

        /// <summary>Advances construction progress on unfinished sandbox blueprints.</summary>
        Building = 3,
    }

    /// <summary>Category of a player-placed sandbox structure on a Homestead planet.</summary>
    /// <remarks>REQ: docs/design/lobby-meta.md#星球家園系統. Pre: none. Post: defined enum values. Side effects: none.</remarks>
    public enum HomesteadItemKind
    {
        /// <summary>Full architectural structure assembled via ArchitectureMeshes.</summary>
        Building = 0,

        /// <summary>Everyday object assembled via ObjectMeshes / ObjectKitTable.</summary>
        EverydayObject = 1,
    }

    /// <summary>One stationed creature assignment on a Homestead planet.</summary>
    /// <remarks>
    /// REQ: docs/design/lobby-meta.md#星球家園系統.
    /// Pre: creatureInstanceId >= 1; job is a defined <see cref="HomesteadJob"/>.
    /// Post: immutable value record.
    /// Side effects: none.
    /// </remarks>
    public readonly struct HomesteadAssignment
    {
        /// <summary>Owned creature instance id stationed on this homestead.</summary>
        /// <remarks>Pre: none. Post: >= 1. Side effects: none.</remarks>
        public int CreatureInstanceId { get; }

        /// <summary>Assigned homestead job.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="HomesteadJob"/>. Side effects: none.</remarks>
        public HomesteadJob Job { get; }

        /// <summary>Creates a stationed creature assignment.</summary>
        /// <remarks>
        /// Pre: creatureInstanceId >= 1; job is a defined <see cref="HomesteadJob"/>.
        /// Post: properties initialized.
        /// Side effects: none.
        /// </remarks>
        public HomesteadAssignment(int creatureInstanceId, HomesteadJob job)
        {
            Contract.Requires(creatureInstanceId >= 1, "creatureInstanceId must be >= 1");
            Contract.Requires(Enum.IsDefined(typeof(HomesteadJob), job), "job must be defined");
            CreatureInstanceId = creatureInstanceId;
            Job = job;
        }
    }

    /// <summary>One player-placed sandbox building or everyday object persisted at free spherical coordinates.</summary>
    /// <remarks>
    /// REQ: docs/design/lobby-meta.md#星球家園系統.
    /// Pre: valid placement id, kind, snake_case catalogId, arch style indices, non-zero finite direction, finite yaw, and progress in 0..FullBuildProgressPpm.
    /// Post: immutable record with unit-length direction and yaw normalized to [0, 360).
    /// Side effects: none.
    /// </remarks>
    public readonly struct HomesteadPlacedItem
    {
        /// <summary>Parts-per-million threshold marking a completed structure (100%).</summary>
        /// <remarks>Pre: none. Post: constant 1,000,000. Side effects: none.</remarks>
        public const int FullBuildProgressPpm = 1_000_000;

        /// <summary>Unique placement id within the owning homestead (>= 1).</summary>
        /// <remarks>Pre: none. Post: >= 1. Side effects: none.</remarks>
        public int PlacementId { get; }

        /// <summary>Item category (Building or EverydayObject).</summary>
        /// <remarks>Pre: none. Post: defined <see cref="HomesteadItemKind"/>. Side effects: none.</remarks>
        public HomesteadItemKind Kind { get; }

        /// <summary>Catalog identifier (building blueprint id or snake_case ObjectFunction id).</summary>
        /// <remarks>Pre: none. Post: valid snake_case id. Side effects: none.</remarks>
        public string CatalogId { get; }

        /// <summary>Architectural/object region style index (0..9).</summary>
        /// <remarks>Pre: none. Post: 0..9. Side effects: none.</remarks>
        public int ArchRegion { get; }

        /// <summary>Architectural/object era style index (0..7).</summary>
        /// <remarks>Pre: none. Post: 0..7. Side effects: none.</remarks>
        public int ArchEra { get; }

        /// <summary>Unit sphere direction X component on the homestead planet.</summary>
        /// <remarks>Pre: none. Post: finite float in [-1, 1]. Side effects: none.</remarks>
        public float DirX { get; }

        /// <summary>Unit sphere direction Y component on the homestead planet.</summary>
        /// <remarks>Pre: none. Post: finite float in [-1, 1]. Side effects: none.</remarks>
        public float DirY { get; }

        /// <summary>Unit sphere direction Z component on the homestead planet.</summary>
        /// <remarks>Pre: none. Post: finite float in [-1, 1]. Side effects: none.</remarks>
        public float DirZ { get; }

        /// <summary>Local tangent-plane yaw angle in degrees [0, 360).</summary>
        /// <remarks>Pre: none. Post: in [0, 360). Side effects: none.</remarks>
        public float YawDeg { get; }

        /// <summary>Construction progress in parts per million (0..FullBuildProgressPpm).</summary>
        /// <remarks>Pre: none. Post: 0..FullBuildProgressPpm. Side effects: none.</remarks>
        public int BuildProgressPpm { get; }

        /// <summary>True once construction has reached 100%.</summary>
        /// <remarks>Pre: none. Post: BuildProgressPpm >= FullBuildProgressPpm. Side effects: none.</remarks>
        public bool IsCompleted => BuildProgressPpm >= FullBuildProgressPpm;

        /// <summary>Creates a placed homestead item snapshot.</summary>
        /// <remarks>
        /// Pre: placementId >= 1; kind defined; catalogId valid snake_case id; archRegion in 0..9; archEra in 0..7;
        ///      (dirX, dirY, dirZ) finite with length > 1e-4; yawDeg finite; buildProgressPpm in 0..FullBuildProgressPpm.
        /// Post: direction normalized to unit length; yawDeg normalized into [0, 360); all fields assigned.
        /// Side effects: none.
        /// </remarks>
        public HomesteadPlacedItem(
            int placementId,
            HomesteadItemKind kind,
            string catalogId,
            int archRegion,
            int archEra,
            float dirX,
            float dirY,
            float dirZ,
            float yawDeg,
            int buildProgressPpm)
        {
            Contract.Requires(placementId >= 1, "placementId must be >= 1");
            Contract.Requires(Enum.IsDefined(typeof(HomesteadItemKind), kind), "kind must be defined");
            Contract.Requires(CraftInventory.ValidId(catalogId), "catalogId must be valid snake_case id");
            Contract.Requires(archRegion >= 0 && archRegion <= 9, "archRegion must be in 0..9");
            Contract.Requires(archEra >= 0 && archEra <= 7, "archEra must be in 0..7");
            Contract.Requires(!float.IsNaN(dirX) && !float.IsInfinity(dirX)
                              && !float.IsNaN(dirY) && !float.IsInfinity(dirY)
                              && !float.IsNaN(dirZ) && !float.IsInfinity(dirZ), "direction must be finite");
            double lenSq = (double)dirX * dirX + (double)dirY * dirY + (double)dirZ * dirZ;
            Contract.Requires(lenSq > 1e-8, "direction must be non-zero");
            Contract.Requires(!float.IsNaN(yawDeg) && !float.IsInfinity(yawDeg), "yawDeg must be finite");
            Contract.Requires(buildProgressPpm >= 0 && buildProgressPpm <= FullBuildProgressPpm,
                "buildProgressPpm must be in 0..FullBuildProgressPpm");

            double invLen = 1.0 / Math.Sqrt(lenSq);
            float normYaw = yawDeg % 360f;
            if (normYaw < 0f)
            {
                normYaw += 360f;
            }
            if (normYaw >= 360f)
            {
                normYaw = 0f;
            }

            PlacementId = placementId;
            Kind = kind;
            CatalogId = catalogId;
            ArchRegion = archRegion;
            ArchEra = archEra;
            DirX = (float)(dirX * invLen);
            DirY = (float)(dirY * invLen);
            DirZ = (float)(dirZ * invLen);
            YawDeg = normYaw;
            BuildProgressPpm = buildProgressPpm;
        }

        /// <summary>Returns a copy with <see cref="BuildProgressPpm"/> updated to <paramref name="progressPpm"/>.</summary>
        /// <remarks>Pre: 0 &lt;= progressPpm &lt;= FullBuildProgressPpm. Post: only BuildProgressPpm differs. Side effects: none.</remarks>
        public HomesteadPlacedItem WithBuildProgress(int progressPpm)
        {
            Contract.Requires(progressPpm >= 0 && progressPpm <= FullBuildProgressPpm,
                "progressPpm must be in 0..FullBuildProgressPpm");
            return new HomesteadPlacedItem(
                PlacementId, Kind, CatalogId, ArchRegion, ArchEra, DirX, DirY, DirZ, YawDeg, progressPpm);
        }
    }

    /// <summary>
    /// Persistent state of one NG+ Homestead Planet (星球家園), including its Guardian BOSS,
    /// stationed Creature Box workers, free-coordinate sandbox structures, and unclaimed production stock.
    /// </summary>
    /// <remarks>
    /// REQ: docs/design/lobby-meta.md#星球家園系統.
    /// Pre: constructed with valid ids, non-zero seed, defined enums, and valid GuardianBossInstanceId.
    /// Post: enforces capacity caps and unique assignments/placements.
    /// Side effects: instance mutation methods alter internal lists only.
    /// </remarks>
    public sealed class HomesteadPlanet
    {
        /// <summary>Maximum number of Homestead planets unlocked across NG+ story progression.</summary>
        /// <remarks>Pre: none. Post: constant 3. Side effects: none.</remarks>
        public const int MaxHomesteadSlots = 3;

        /// <summary>Maximum stationed creatures allowed per Homestead planet (including its Guardian BOSS).</summary>
        /// <remarks>Pre: none. Post: constant 24. Side effects: none.</remarks>
        public const int MaxStationedCreatures = 24;

        /// <summary>Maximum sandbox placed buildings/everyday objects persisted per Homestead planet.</summary>
        /// <remarks>Pre: none. Post: constant 128. Side effects: none.</remarks>
        public const int MaxPlacedItems = 128;

        /// <summary>Story event flag id unlocking Homestead Slot #2 in NG+.</summary>
        /// <remarks>Pre: none. Post: constant "homestead_slot_2_unlocked". Side effects: none.</remarks>
        public const string Slot2StoryEventId = "homestead_slot_2_unlocked";

        /// <summary>Story event flag id unlocking Homestead Slot #3 in NG+.</summary>
        /// <remarks>Pre: none. Post: constant "homestead_slot_3_unlocked". Side effects: none.</remarks>
        public const string Slot3StoryEventId = "homestead_slot_3_unlocked";

        private readonly List<HomesteadAssignment> _assignments = new List<HomesteadAssignment>();
        private readonly List<HomesteadPlacedItem> _placedItems = new List<HomesteadPlacedItem>();
        private readonly List<MaterialStack> _pendingMaterials = new List<MaterialStack>();
        private readonly List<CraftStack> _pendingCraftItems = new List<CraftStack>();

        /// <summary>Unique persistent id of this Homestead planet (>= 1).</summary>
        /// <remarks>Pre: none. Post: >= 1. Side effects: none.</remarks>
        public int HomesteadId { get; }

        /// <summary>Player-facing planet display name.</summary>
        /// <remarks>Pre: none. Post: non-empty string. Side effects: none.</remarks>
        public string DisplayName { get; }

        /// <summary>Deterministic planet generation seed (> 0).</summary>
        /// <remarks>Pre: none. Post: > 0. Side effects: none.</remarks>
        public ulong Seed { get; }

        /// <summary>Planet type definition id.</summary>
        /// <remarks>Pre: none. Post: valid snake_case id. Side effects: none.</remarks>
        public string PlanetTypeId { get; }

        /// <summary>Size tier of the homestead planet.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="PlanetSize"/>. Side effects: none.</remarks>
        public PlanetSize Size { get; }

        /// <summary>Original BOSS stage of the planet.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="CreatureStage"/>. Side effects: none.</remarks>
        public CreatureStage BossStage { get; }

        /// <summary>Dominant element of the homestead planet.</summary>
        /// <remarks>Pre: none. Post: defined <see cref="Element"/>. Side effects: none.</remarks>
        public Element MainElement { get; }

        /// <summary>Owned creature instance id of the captured BOSS that established this Homestead.</summary>
        /// <remarks>Pre: none. Post: >= 1. Side effects: none.</remarks>
        public int GuardianBossInstanceId { get; }

        /// <summary>Next placement id cursor for new sandbox items (>= 1).</summary>
        /// <remarks>Pre: none. Post: >= 1 and exceeds all PlacedItems ids. Side effects: none.</remarks>
        public int NextPlacementId { get; private set; }

        /// <summary>Creatures currently stationed on this Homestead planet.</summary>
        /// <remarks>Pre: none. Post: read-only list of unique creature ids. Side effects: none.</remarks>
        public IReadOnlyList<HomesteadAssignment> Assignments => _assignments;

        /// <summary>Sandbox buildings and everyday objects placed on this Homestead planet.</summary>
        /// <remarks>Pre: none. Post: read-only list of placed items. Side effects: none.</remarks>
        public IReadOnlyList<HomesteadPlacedItem> PlacedItems => _placedItems;

        /// <summary>Unclaimed elemental evolution materials produced by stationed workers.</summary>
        /// <remarks>Pre: none. Post: read-only list of stacks. Side effects: none.</remarks>
        public IReadOnlyList<MaterialStack> PendingMaterials => _pendingMaterials;

        /// <summary>Unclaimed crafting materials/items produced by stationed workers.</summary>
        /// <remarks>Pre: none. Post: read-only list of stacks. Side effects: none.</remarks>
        public IReadOnlyList<CraftStack> PendingCraftItems => _pendingCraftItems;

        /// <summary>
        /// True when the captured Guardian BOSS is currently stationed on this Homestead planet.
        /// While true, wild creatures on this planet will not proactively aggro.
        /// </summary>
        /// <remarks>Pre: none. Post: matches presence of GuardianBossInstanceId in Assignments. Side effects: none.</remarks>
        public bool IsGuardianPresent
        {
            get
            {
                for (int i = 0; i < _assignments.Count; i++)
                {
                    if (_assignments[i].CreatureInstanceId == GuardianBossInstanceId)
                    {
                        return true;
                    }
                }
                return false;
            }
        }

        /// <summary>Creates a Homestead planet record.</summary>
        /// <remarks>
        /// Pre: homesteadId >= 1; displayName non-whitespace; seed > 0; planetTypeId valid snake_case id;
        ///      size, bossStage, mainElement defined; guardianBossInstanceId >= 1; nextPlacementId >= 1.
        /// Post: properties initialized with empty collections unless populated via Add/Assign.
        /// Side effects: none.
        /// </remarks>
        public HomesteadPlanet(
            int homesteadId,
            string displayName,
            ulong seed,
            string planetTypeId,
            PlanetSize size,
            CreatureStage bossStage,
            Element mainElement,
            int guardianBossInstanceId,
            int nextPlacementId = 1)
        {
            Contract.Requires(homesteadId >= 1, "homesteadId must be >= 1");
            Contract.Requires(!string.IsNullOrWhiteSpace(displayName), "displayName must be non-empty");
            Contract.Requires(seed > 0UL, "seed must be > 0");
            Contract.Requires(CraftInventory.ValidId(planetTypeId), "planetTypeId must be valid snake_case id");
            Contract.Requires(Enum.IsDefined(typeof(PlanetSize), size), "size must be defined");
            Contract.Requires(Enum.IsDefined(typeof(CreatureStage), bossStage), "bossStage must be defined");
            Contract.Requires(Enum.IsDefined(typeof(Element), mainElement), "mainElement must be defined");
            Contract.Requires(guardianBossInstanceId >= 1, "guardianBossInstanceId must be >= 1");
            Contract.Requires(nextPlacementId >= 1, "nextPlacementId must be >= 1");

            HomesteadId = homesteadId;
            DisplayName = displayName.Trim();
            Seed = seed;
            PlanetTypeId = planetTypeId;
            Size = size;
            BossStage = bossStage;
            MainElement = mainElement;
            GuardianBossInstanceId = guardianBossInstanceId;
            NextPlacementId = nextPlacementId;
        }

        /// <summary>Assigns or updates a creature's job on this Homestead planet.</summary>
        /// <remarks>
        /// Pre: creatureInstanceId >= 1; job defined; if new assignment, Assignments.Count &lt; MaxStationedCreatures.
        /// Post: creature is listed in Assignments with <paramref name="job"/>.
        /// Side effects: mutates Assignments.
        /// </remarks>
        public void AssignCreature(int creatureInstanceId, HomesteadJob job)
        {
            Contract.Requires(creatureInstanceId >= 1, "creatureInstanceId must be >= 1");
            Contract.Requires(Enum.IsDefined(typeof(HomesteadJob), job), "job must be defined");

            for (int i = 0; i < _assignments.Count; i++)
            {
                if (_assignments[i].CreatureInstanceId == creatureInstanceId)
                {
                    _assignments[i] = new HomesteadAssignment(creatureInstanceId, job);
                    return;
                }
            }

            Contract.Requires(_assignments.Count < MaxStationedCreatures, "homestead creature capacity reached");
            _assignments.Add(new HomesteadAssignment(creatureInstanceId, job));
        }

        /// <summary>Removes <paramref name="creatureInstanceId"/> from this Homestead planet.</summary>
        /// <remarks>Pre: creatureInstanceId >= 1. Post: returns true iff removed. Side effects: mutates Assignments.</remarks>
        public bool UnassignCreature(int creatureInstanceId)
        {
            Contract.Requires(creatureInstanceId >= 1, "creatureInstanceId must be >= 1");
            for (int i = 0; i < _assignments.Count; i++)
            {
                if (_assignments[i].CreatureInstanceId == creatureInstanceId)
                {
                    _assignments.RemoveAt(i);
                    return true;
                }
            }
            return false;
        }

        /// <summary>Places a new sandbox item and allocates its sequential PlacementId.</summary>
        /// <remarks>
        /// Pre: PlacedItems.Count &lt; MaxPlacedItems; valid parameters per <see cref="HomesteadPlacedItem"/>.
        /// Post: returns created item; NextPlacementId incremented by 1.
        /// Side effects: mutates PlacedItems and NextPlacementId.
        /// </remarks>
        public HomesteadPlacedItem AddPlacedItem(
            HomesteadItemKind kind,
            string catalogId,
            int archRegion,
            int archEra,
            float dirX,
            float dirY,
            float dirZ,
            float yawDeg,
            int initialProgressPpm = 0)
        {
            Contract.Requires(_placedItems.Count < MaxPlacedItems, "homestead placed item capacity reached");
            Contract.Requires(NextPlacementId < int.MaxValue, "placement ids exhausted");

            var item = new HomesteadPlacedItem(
                NextPlacementId,
                kind,
                catalogId,
                archRegion,
                archEra,
                dirX,
                dirY,
                dirZ,
                yawDeg,
                initialProgressPpm);
            NextPlacementId++;
            _placedItems.Add(item);
            return item;
        }

        internal void RestorePlacedItem(HomesteadPlacedItem item)
        {
            Contract.Requires(_placedItems.Count < MaxPlacedItems, "homestead placed item capacity reached");
            _placedItems.Add(item);
            if (item.PlacementId >= NextPlacementId)
            {
                NextPlacementId = item.PlacementId + 1;
            }
        }

        /// <summary>Updates construction progress on placed item <paramref name="placementId"/>.</summary>
        /// <remarks>
        /// Pre: placementId >= 1; 0 &lt;= progressPpm &lt;= FullBuildProgressPpm.
        /// Post: returns true iff item existed and was updated.
        /// Side effects: mutates PlacedItems.
        /// </remarks>
        public bool SetPlacedItemProgress(int placementId, int progressPpm)
        {
            Contract.Requires(placementId >= 1, "placementId must be >= 1");
            Contract.Requires(progressPpm >= 0 && progressPpm <= HomesteadPlacedItem.FullBuildProgressPpm,
                "progressPpm out of range");
            for (int i = 0; i < _placedItems.Count; i++)
            {
                if (_placedItems[i].PlacementId == placementId)
                {
                    _placedItems[i] = _placedItems[i].WithBuildProgress(progressPpm);
                    return true;
                }
            }
            return false;
        }

        /// <summary>Removes placed item <paramref name="placementId"/>.</summary>
        /// <remarks>Pre: placementId >= 1. Post: returns true iff found and removed. Side effects: mutates PlacedItems.</remarks>
        public bool RemovePlacedItem(int placementId)
        {
            Contract.Requires(placementId >= 1, "placementId must be >= 1");
            for (int i = 0; i < _placedItems.Count; i++)
            {
                if (_placedItems[i].PlacementId == placementId)
                {
                    _placedItems.RemoveAt(i);
                    return true;
                }
            }
            return false;
        }

        /// <summary>Adds elemental material quantity to the unclaimed homestead production buffer.</summary>
        /// <remarks>Pre: qty >= 1; tier in 1..MaterialDrops.MaxTier. Post: aggregated in PendingMaterials. Side effects: mutates PendingMaterials.</remarks>
        public void AddPendingMaterial(MaterialKey key, int qty)
        {
            Contract.Requires(Enum.IsDefined(typeof(Element), key.Element), "key.Element must be defined");
            Contract.Requires(key.Tier >= 1 && key.Tier <= MaterialDrops.MaxTier, "key.Tier out of range");
            Contract.Requires(qty >= 1, "qty must be >= 1");

            for (int i = 0; i < _pendingMaterials.Count; i++)
            {
                if (_pendingMaterials[i].Key.Equals(key))
                {
                    long sum = (long)_pendingMaterials[i].Qty + qty;
                    int clamped = sum >= int.MaxValue ? int.MaxValue : (int)sum;
                    _pendingMaterials[i] = new MaterialStack(key, clamped);
                    return;
                }
            }

            _pendingMaterials.Add(new MaterialStack(key, qty));
        }

        /// <summary>Adds a crafting item stack to the unclaimed homestead production buffer.</summary>
        /// <remarks>Pre: itemId valid snake_case id; qty >= 1. Post: aggregated in PendingCraftItems. Side effects: mutates PendingCraftItems.</remarks>
        public void AddPendingCraftItem(string itemId, int qty)
        {
            Contract.Requires(CraftInventory.ValidId(itemId), "itemId must be valid snake_case id");
            Contract.Requires(qty >= 1, "qty must be >= 1");

            for (int i = 0; i < _pendingCraftItems.Count; i++)
            {
                if (string.Equals(_pendingCraftItems[i].Id, itemId, StringComparison.Ordinal))
                {
                    long sum = (long)_pendingCraftItems[i].Quantity + qty;
                    int clamped = sum >= int.MaxValue ? int.MaxValue : (int)sum;
                    _pendingCraftItems[i] = new CraftStack(itemId, clamped);
                    return;
                }
            }

            _pendingCraftItems.Add(new CraftStack(itemId, qty));
        }

        /// <summary>Clears unclaimed pending materials and craft items after claiming.</summary>
        /// <remarks>Pre: none. Post: PendingMaterials and PendingCraftItems empty. Side effects: mutates pending lists.</remarks>
        public void ClearPendingProduction()
        {
            _pendingMaterials.Clear();
            _pendingCraftItems.Clear();
        }

        /// <summary>Optional serialized multiplayer ACL policy and demolish audit log JSON (P4-13).</summary>
        /// <remarks>Pre: none. Post: non-null string (empty for legacy/single-player default). Side effects: none.</remarks>
        public string AccessControlJson { get; private set; } = string.Empty;

        /// <summary>Updates the persisted multiplayer ACL JSON payload for this Homestead planet (P4-13).</summary>
        /// <remarks>Pre: none (null normalized to empty string). Post: AccessControlJson equals normalized value. Side effects: mutates AccessControlJson.</remarks>
        public void SetAccessControlJson(string json)
        {
            AccessControlJson = string.IsNullOrWhiteSpace(json) ? string.Empty : json;
        }

        /// <summary>Creates an independent deep copy of this Homestead planet.</summary>
        /// <remarks>Pre: none. Post: independent copy with equal data. Side effects: allocates.</remarks>
        public HomesteadPlanet Clone()
        {
            var copy = new HomesteadPlanet(
                HomesteadId, DisplayName, Seed, PlanetTypeId, Size, BossStage, MainElement,
                GuardianBossInstanceId, NextPlacementId);
            copy._assignments.AddRange(_assignments);
            copy._placedItems.AddRange(_placedItems);
            copy._pendingMaterials.AddRange(_pendingMaterials);
            copy._pendingCraftItems.AddRange(_pendingCraftItems);
            copy.AccessControlJson = AccessControlJson;
            return copy;
        }
    }
}
