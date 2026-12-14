using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.WorldGen;
using Unity.Mathematics;

namespace Cosmimera.Lobby
{
    /// <summary>
    /// Pure rules governing NG+ Homestead slot unlocking (1 -> 2 -> 3), Guardian BOSS peace,
    /// and Safe-Zone Star Portal access.
    /// REQ: docs/design/lobby-meta.md#星球家園系統.
    /// </summary>
    /// <remarks>Pre: valid boolean flags and instance ids. Post: deterministic evaluations. Side effects: none (pure).</remarks>
    public static class HomesteadSlotPolicy
    {
        /// <summary>Maximum number of Homestead planets unlocked across NG+ progression.</summary>
        /// <remarks>Pre: none. Post: constant 3. Side effects: none.</remarks>
        public const int MaxHomesteadSlots = 3;

        /// <summary>Story event flag id unlocking Homestead Slot #2 in NG+.</summary>
        /// <remarks>Pre: none. Post: constant "homestead_slot_2_unlocked". Side effects: none.</remarks>
        public const string Slot2StoryEventId = "homestead_slot_2_unlocked";

        /// <summary>Story event flag id unlocking Homestead Slot #3 in NG+.</summary>
        /// <remarks>Pre: none. Post: constant "homestead_slot_3_unlocked". Side effects: none.</remarks>
        public const string Slot3StoryEventId = "homestead_slot_3_unlocked";

        /// <summary>Returns how many Homestead slots (0..3) are currently unlocked.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: 0 iff !ngPlusUnlocked; 1 + (slot2StoryDone ? 1 : 0) + (slot3StoryDone ? 1 : 0) capped at MaxHomesteadSlots.
        /// Side effects: none (pure).
        /// </remarks>
        public static int UnlockedSlotCount(bool ngPlusUnlocked, bool slot2StoryDone, bool slot3StoryDone)
        {
            if (!ngPlusUnlocked)
            {
                return 0;
            }

            int count = 1 + (slot2StoryDone ? 1 : 0) + (slot3StoryDone ? 1 : 0);
            return count > MaxHomesteadSlots ? MaxHomesteadSlots : count;
        }

        /// <summary>
        /// Returns true iff the Homestead's captured <paramref name="guardianBossInstanceId"/> is currently
        /// stationed on that Homestead planet (suppressing wild proactive aggro).
        /// </summary>
        /// <remarks>
        /// Pre: guardianBossInstanceId >= 1; stationedCreatureIds != null.
        /// Post: true iff guardianBossInstanceId appears in stationedCreatureIds.
        /// Side effects: none (pure).
        /// </remarks>
        public static bool IsHomesteadPeaceful(int guardianBossInstanceId, IReadOnlyList<int> stationedCreatureIds)
        {
            Contract.Requires(guardianBossInstanceId >= 1, "guardianBossInstanceId must be >= 1");
            Contract.Requires(stationedCreatureIds != null, "stationedCreatureIds must be non-null");
            for (int i = 0; i < stationedCreatureIds.Count; i++)
            {
                if (stationedCreatureIds[i] == guardianBossInstanceId)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Evaluates whether the unified Safe-Zone Star Portal may be opened right now.</summary>
        /// <remarks>
        /// REQ: docs/design/lobby-meta.md#星球家園系統 — Star Portal shares safe-zone access gating with Creature Box.
        /// Pre: none.
        /// Post: returns <see cref="CreatureBoxAccessRefusal.None"/> iff in safe zone and outside combat, trainer duel,
        ///       indoor dungeon, and beginner quest.
        /// Side effects: none (pure).
        /// </remarks>
        public static CreatureBoxAccessRefusal EvaluateStarPortalAccess(
            bool inSafeZone,
            bool inCombat,
            bool inTrainerBattle,
            bool inIndoorDungeon,
            bool isBeginnerQuest) =>
            CreatureBoxSafeZoneRules.EvaluateAccess(
                inSafeZone,
                inCombat,
                inTrainerBattle,
                inIndoorDungeon,
                isBeginnerQuest);

        /// <summary>
        /// Creates the default single-player backward-compatible <see cref="HomesteadAccessPolicy"/> for a Homestead slot.
        /// </summary>
        /// <remarks>
        /// REQ: docs/design/lobby-meta.md#星球家園系統 (P4-13).
        /// Pre: homesteadId >= 1; ownerPlayerId non-whitespace.
        /// Post: returns OwnerOnly policy with 0 concurrent visitors and anti-grief locks enabled.
        /// Side effects: allocates HomesteadAccessPolicy.
        /// </remarks>
        public static HomesteadAccessPolicy CreateDefaultAccessPolicy(int homesteadId, string ownerPlayerId) =>
            HomesteadAccessPolicy.CreateSinglePlayerDefault(homesteadId, ownerPlayerId);
    }

    /// <summary>Immutable descriptor of one creature stationed on a Homestead for pure work simulation.</summary>
    /// <remarks>
    /// REQ: docs/design/lobby-meta.md#星球家園系統.
    /// Pre: instanceId >= 1; job in 0..3; primaryElement defined; level >= 1.
    /// Post: immutable record. Side effects: none.
    /// </remarks>
    public readonly struct HomesteadWorkerInfo
    {
        /// <summary>Owned creature instance id.</summary>
        /// <remarks>Pre: none. Post: >= 1. Side effects: none.</remarks>
        public int InstanceId { get; }

        /// <summary>HomesteadJob integer value (0=Idle, 1=Hatching, 2=Production, 3=Building).</summary>
        /// <remarks>Pre: none. Post: 0..3. Side effects: none.</remarks>
        public int Job { get; }

        /// <summary>Worker's primary element.</summary>
        /// <remarks>Pre: none. Post: defined Element. Side effects: none.</remarks>
        public Element PrimaryElement { get; }

        /// <summary>Worker's current level (>= 1).</summary>
        /// <remarks>Pre: none. Post: >= 1. Side effects: none.</remarks>
        public int Level { get; }

        /// <summary>True when the worker provides the <c>egg_hatch_boost</c> field utility.</summary>
        /// <remarks>Pre: none. Post: boolean flag. Side effects: none.</remarks>
        public bool HasEggHatchBoost { get; }

        /// <summary>Creates a worker descriptor.</summary>
        /// <remarks>
        /// Pre: instanceId >= 1; job in 0..3; primaryElement defined; level >= 1.
        /// Post: properties initialized. Side effects: none.
        /// </remarks>
        public HomesteadWorkerInfo(
            int instanceId,
            int job,
            Element primaryElement,
            int level,
            bool hasEggHatchBoost)
        {
            Contract.Requires(instanceId >= 1, "instanceId must be >= 1");
            Contract.Requires(job >= 0 && job <= 3, "job must be in 0..3");
            Contract.Requires(Enum.IsDefined(typeof(Element), primaryElement), "primaryElement must be defined");
            Contract.Requires(level >= 1, "level must be >= 1");

            InstanceId = instanceId;
            Job = job;
            PrimaryElement = primaryElement;
            Level = level;
            HasEggHatchBoost = hasEggHatchBoost;
        }
    }

    /// <summary>One produced crafting material stack output by Homestead Production workers.</summary>
    /// <remarks>Pre: itemId non-empty; quantity >= 1. Post: immutable record. Side effects: none.</remarks>
    public readonly struct HomesteadCraftProduction
    {
        /// <summary>Crafting item id.</summary>
        /// <remarks>Pre: none. Post: non-empty string. Side effects: none.</remarks>
        public string ItemId { get; }

        /// <summary>Produced quantity (>= 1).</summary>
        /// <remarks>Pre: none. Post: >= 1. Side effects: none.</remarks>
        public int Quantity { get; }

        /// <summary>Creates a craft production entry.</summary>
        /// <remarks>Pre: itemId non-empty; quantity >= 1. Post: properties initialized. Side effects: none.</remarks>
        public HomesteadCraftProduction(string itemId, int quantity)
        {
            Contract.Requires(!string.IsNullOrEmpty(itemId), "itemId must be non-empty");
            Contract.Requires(quantity >= 1, "quantity must be >= 1");
            ItemId = itemId;
            Quantity = quantity;
        }
    }

    /// <summary>Result of one deterministic Homestead work tick across Hatching, Production, and Building.</summary>
    /// <remarks>Pre: created by <see cref="HomesteadWorkRules.ComputeSettlementTick"/>. Post: immutable results. Side effects: none.</remarks>
    public readonly struct HomesteadWorkTickResult
    {
        /// <summary>Total egg incubation progress (in ppm) contributed by Hatching workers.</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public long EggProgressPpm { get; }

        /// <summary>Construction progress (in ppm) contributed to unfinished blueprints by Building workers.</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int BuildProgressPerBlueprintPpm { get; }

        /// <summary>Elemental evolution material stacks produced by Production workers.</summary>
        /// <remarks>Pre: none. Post: non-null list. Side effects: none.</remarks>
        public IReadOnlyList<MaterialStack> ProducedMaterials { get; }

        /// <summary>Local crafting material stacks produced by Production workers.</summary>
        /// <remarks>Pre: none. Post: non-null list. Side effects: none.</remarks>
        public IReadOnlyList<HomesteadCraftProduction> ProducedCraftItems { get; }

        /// <summary>Creates a Homestead work tick result.</summary>
        /// <remarks>
        /// Pre: eggProgressPpm >= 0; buildProgressPerBlueprintPpm >= 0; lists non-null.
        /// Post: properties initialized. Side effects: none.
        /// </remarks>
        public HomesteadWorkTickResult(
            long eggProgressPpm,
            int buildProgressPerBlueprintPpm,
            IReadOnlyList<MaterialStack> producedMaterials,
            IReadOnlyList<HomesteadCraftProduction> producedCraftItems)
        {
            Contract.Requires(eggProgressPpm >= 0, "eggProgressPpm must be >= 0");
            Contract.Requires(buildProgressPerBlueprintPpm >= 0, "buildProgressPerBlueprintPpm must be >= 0");
            Contract.Requires(producedMaterials != null && producedCraftItems != null, "lists must be non-null");
            EggProgressPpm = eggProgressPpm;
            BuildProgressPerBlueprintPpm = buildProgressPerBlueprintPpm;
            ProducedMaterials = producedMaterials;
            ProducedCraftItems = producedCraftItems;
        }
    }

    /// <summary>
    /// Pure deterministic simulation rules for Homestead Hatching (孵蛋), Production (生產), and Building (建造).
    /// REQ: docs/design/lobby-meta.md#星球家園系統.
    /// </summary>
    /// <remarks>Pre: valid worker info, counts, and seed. Post: deterministic outputs. Side effects: none (pure).</remarks>
    public static class HomesteadWorkRules
    {
        /// <summary>Base egg incubation progress per Hatching worker per settlement/rest tick (3% = 30,000 ppm).</summary>
        /// <remarks>Pre: none. Post: constant 30,000. Side effects: none.</remarks>
        public const int BaseHatchPerWorkerPpm = 30_000;

        /// <summary>Construction progress per Building worker per settlement/rest tick (50% = 500,000 ppm).</summary>
        /// <remarks>Pre: none. Post: constant 500,000. Side effects: none.</remarks>
        public const int BaseBuildPerWorkerTickPpm = 500_000;

        /// <summary>Real-time construction speed per Building worker while visiting a Homestead (20% per second).</summary>
        /// <remarks>Pre: none. Post: constant 200,000. Side effects: none.</remarks>
        public const int RealtimeBuildPpmPerWorkerPerSecond = 200_000;

        /// <summary>Computes one deterministic Homestead work tick across all stationed workers.</summary>
        /// <remarks>
        /// Pre: planetMainElement defined; workers != null; completedHatcheries >= 0; completedWorkshops >= 0; tickCounter >= 0.
        /// Post: deterministic outputs matching stationed worker jobs, elements, and built facility bonuses.
        /// Side effects: allocates result collections.
        /// </remarks>
        public static HomesteadWorkTickResult ComputeSettlementTick(
            ulong seed,
            int tickCounter,
            Element planetMainElement,
            IReadOnlyList<HomesteadWorkerInfo> workers,
            int completedHatcheries,
            int completedWorkshops,
            IReadOnlyList<string> validCraftMaterialIds)
        {
            Contract.Requires(Enum.IsDefined(typeof(Element), planetMainElement), "planetMainElement must be defined");
            Contract.Requires(workers != null, "workers must be non-null");
            Contract.Requires(completedHatcheries >= 0, "completedHatcheries must be >= 0");
            Contract.Requires(completedWorkshops >= 0, "completedWorkshops must be >= 0");
            Contract.Requires(tickCounter >= 0, "tickCounter must be >= 0");

            var rng = new Pcg32(seed ^ unchecked((ulong)(tickCounter + 1) * 0x9E3779B97F4A7C15UL), 'H');
            long totalEggPpm = 0;
            int totalBuildPpm = 0;
            var matAccum = new Dictionary<MaterialKey, int>();
            var craftAccum = new Dictionary<string, int>(StringComparer.Ordinal);

            int hatcheryScalePct = 100 + 25 * Math.Min(completedHatcheries, 4);
            int workshopBonus = Math.Min(completedWorkshops, 3);

            for (int i = 0; i < workers.Count; i++)
            {
                HomesteadWorkerInfo w = workers[i];
                if (w.Job == 1) // Hatching
                {
                    long gain = BaseHatchPerWorkerPpm;
                    if (w.HasEggHatchBoost || w.PrimaryElement == Element.Fire || w.PrimaryElement == Element.Light)
                    {
                        gain = gain * 150 / 100;
                    }
                    gain = gain * hatcheryScalePct / 100;
                    totalEggPpm += gain;
                }
                else if (w.Job == 2) // Production
                {
                    Element elem = rng.NextUInt(2) == 0 ? planetMainElement : w.PrimaryElement;
                    int tier = w.Level >= 40 ? 2 : 1;
                    var key = new MaterialKey(elem, tier);
                    matAccum.TryGetValue(key, out int existingMat);
                    matAccum[key] = existingMat + 1;

                    if (validCraftMaterialIds != null && validCraftMaterialIds.Count > 0)
                    {
                        string chosenId = validCraftMaterialIds[(int)rng.NextUInt((uint)validCraftMaterialIds.Count)];
                        if (!string.IsNullOrEmpty(chosenId))
                        {
                            int qty = 1 + workshopBonus;
                            craftAccum.TryGetValue(chosenId, out int existingCraft);
                            craftAccum[chosenId] = existingCraft + qty;
                        }
                    }
                }
                else if (w.Job == 3) // Building
                {
                    totalBuildPpm += BaseBuildPerWorkerTickPpm;
                }
            }

            var matList = new List<MaterialStack>(matAccum.Count);
            foreach (KeyValuePair<MaterialKey, int> kv in matAccum)
            {
                matList.Add(new MaterialStack(kv.Key, kv.Value));
            }
            matList.Sort((a, b) => a.Key.Element != b.Key.Element
                ? ((int)a.Key.Element).CompareTo((int)b.Key.Element)
                : a.Key.Tier.CompareTo(b.Key.Tier));

            var craftList = new List<HomesteadCraftProduction>(craftAccum.Count);
            foreach (KeyValuePair<string, int> kv in craftAccum)
            {
                craftList.Add(new HomesteadCraftProduction(kv.Key, kv.Value));
            }
            craftList.Sort((a, b) => string.CompareOrdinal(a.ItemId, b.ItemId));

            return new HomesteadWorkTickResult(totalEggPpm, totalBuildPpm, matList, craftList);
        }

        /// <summary>Computes real-time blueprint construction progress in ppm for <paramref name="deltaSeconds"/>.</summary>
        /// <remarks>
        /// Pre: builderCount >= 0; deltaSeconds >= 0 and finite.
        /// Post: >= 0. Side effects: none (pure).
        /// </remarks>
        public static int ComputeRealtimeBuildStepPpm(int builderCount, float deltaSeconds)
        {
            Contract.Requires(builderCount >= 0, "builderCount must be >= 0");
            Contract.Requires(!float.IsNaN(deltaSeconds) && !float.IsInfinity(deltaSeconds) && deltaSeconds >= 0f,
                "deltaSeconds must be finite and >= 0");
            if (builderCount == 0 || deltaSeconds <= 0f)
            {
                return 0;
            }

            double raw = (double)builderCount * RealtimeBuildPpmPerWorkerPerSecond * deltaSeconds;
            return raw >= 1_000_000.0 ? 1_000_000 : (int)raw;
        }
    }

    /// <summary>Validation outcome for placing a sandbox item on a Homestead planet.</summary>
    /// <remarks>Pre: none. Post: defined enum values. Side effects: none.</remarks>
    public enum PlacementValidationResult
    {
        Ok = 0,
        InvalidDirection = 1,
        Underwater = 2,
        TooCloseToExisting = 3,
        CapacityReached = 4,
    }

    /// <summary>Catalog descriptor for a Homestead sandbox building blueprint.</summary>
    /// <remarks>Pre: valid non-empty ids, dimensions, and BuildingKind. Post: immutable record. Side effects: none.</remarks>
    public readonly struct HomesteadBlueprintSpec
    {
        /// <summary>Stable snake_case catalog id (e.g. "camp_hub", "hatchery").</summary>
        /// <remarks>Pre: none. Post: non-empty string. Side effects: none.</remarks>
        public string CatalogId { get; }

        /// <summary>Underlying architectural mesh template kind.</summary>
        /// <remarks>Pre: none. Post: defined BuildingKind. Side effects: none.</remarks>
        public BuildingKind MeshKind { get; }

        /// <summary>Default Traditional Chinese label.</summary>
        /// <remarks>Pre: none. Post: non-empty string. Side effects: none.</remarks>
        public string DefaultLabel { get; }

        /// <summary>Footprint width (m).</summary>
        /// <remarks>Pre: none. Post: > 0. Side effects: none.</remarks>
        public float WidthM { get; }

        /// <summary>Footprint depth (m).</summary>
        /// <remarks>Pre: none. Post: > 0. Side effects: none.</remarks>
        public float DepthM { get; }

        /// <summary>Storey count.</summary>
        /// <remarks>Pre: none. Post: >= 1. Side effects: none.</remarks>
        public int Storeys { get; }

        /// <summary>Creates a blueprint specification.</summary>
        /// <remarks>
        /// Pre: catalogId and defaultLabel non-empty; meshKind defined; widthM > 0; depthM > 0; storeys >= 1.
        /// Post: properties initialized. Side effects: none.
        /// </remarks>
        public HomesteadBlueprintSpec(
            string catalogId,
            BuildingKind meshKind,
            string defaultLabel,
            float widthM,
            float depthM,
            int storeys)
        {
            Contract.Requires(!string.IsNullOrEmpty(catalogId), "catalogId must be non-empty");
            Contract.Requires(Enum.IsDefined(typeof(BuildingKind), meshKind), "meshKind must be defined");
            Contract.Requires(!string.IsNullOrEmpty(defaultLabel), "defaultLabel must be non-empty");
            Contract.Requires(widthM > 0f && depthM > 0f, "dimensions must be > 0");
            Contract.Requires(storeys >= 1, "storeys must be >= 1");

            CatalogId = catalogId;
            MeshKind = meshKind;
            DefaultLabel = defaultLabel;
            WidthM = widthM;
            DepthM = depthM;
            Storeys = storeys;
        }
    }

    /// <summary>
    /// Pure catalog and spatial placement validation rules for free-coordinate Homestead sandbox building.
    /// REQ: docs/design/lobby-meta.md#星球家園系統.
    /// </summary>
    /// <remarks>Pre: valid sphere directions, altitudes, and capacities. Post: deterministic validation. Side effects: none (pure).</remarks>
    public static class HomesteadPlacementRules
    {
        /// <summary>Minimum separation (m) between two buildings.</summary>
        /// <remarks>Pre: none. Post: constant 6 m. Side effects: none.</remarks>
        public const float BuildingToBuildingClearanceM = 6.0f;

        /// <summary>Minimum separation (m) between a building and an everyday object.</summary>
        /// <remarks>Pre: none. Post: constant 3.5 m. Side effects: none.</remarks>
        public const float BuildingToObjectClearanceM = 3.5f;

        /// <summary>Minimum separation (m) between two everyday objects.</summary>
        /// <remarks>Pre: none. Post: constant 1.2 m. Side effects: none.</remarks>
        public const float ObjectToObjectClearanceM = 1.2f;

        /// <summary>Curated architectural building blueprints available in the Homestead sandbox builder.</summary>
        /// <remarks>Pre: none. Post: 7 blueprints. Side effects: none.</remarks>
        public static IReadOnlyList<HomesteadBlueprintSpec> Buildings { get; } = new[]
        {
            new HomesteadBlueprintSpec("camp_hub", BuildingKind.Hall, "家園營地", 10f, 8f, 1),
            new HomesteadBlueprintSpec("hatchery", BuildingKind.House, "家園孵化場", 8f, 7f, 1),
            new HomesteadBlueprintSpec("workshop", BuildingKind.Factory, "家園生產工坊", 12f, 9f, 2),
            new HomesteadBlueprintSpec("house", BuildingKind.House, "家園小屋", 7f, 6f, 1),
            new HomesteadBlueprintSpec("warehouse", BuildingKind.Hall, "家園倉庫", 9f, 7f, 1),
            new HomesteadBlueprintSpec("watchtower", BuildingKind.Tower, "家園瞭望塔", 5f, 5f, 3),
            new HomesteadBlueprintSpec("shrine", BuildingKind.Pillar, "家園紀念碑", 3.5f, 3.5f, 2),
        };

        /// <summary>Curated everyday object catalog ids (matching lowercase ObjectFunction names) for sandbox placement.</summary>
        /// <remarks>Pre: none. Post: 24 curated object ids. Side effects: none.</remarks>
        public static IReadOnlyList<string> CuratedEverydayObjects { get; } = new[]
        {
            "workbench", "stall", "table", "chair", "shelf", "signboard",
            "lantern", "streetlamp", "torch", "forge", "anvil", "loom",
            "kiln", "generator", "stove", "pot", "barrel", "crate",
            "strongbox", "altar", "banner", "bell", "cart", "boat",
        };

        /// <summary>Looks up a building blueprint spec by <paramref name="catalogId"/>.</summary>
        /// <remarks>Pre: none. Post: returns true and sets spec iff found. Side effects: none.</remarks>
        public static bool TryFindBuilding(string catalogId, out HomesteadBlueprintSpec spec)
        {
            for (int i = 0; i < Buildings.Count; i++)
            {
                if (string.Equals(Buildings[i].CatalogId, catalogId, StringComparison.Ordinal))
                {
                    spec = Buildings[i];
                    return true;
                }
            }

            spec = default;
            return false;
        }

        /// <summary>Validates whether a sandbox item can be placed at <paramref name="unitDir"/>.</summary>
        /// <remarks>
        /// Pre: planetRadiusM > 0; maxItems >= 1.
        /// Post: returns PlacementValidationResult.Ok iff capacity, direction, elevation above sea level, and clearance hold.
        /// Side effects: none (pure).
        /// </remarks>
        public static PlacementValidationResult ValidatePlacement(
            float3 unitDir,
            float groundAltitude,
            float seaLevel,
            float planetRadiusM,
            bool isBuilding,
            IReadOnlyList<(float3 Dir, bool IsBuilding)> existingItems,
            int maxItems)
        {
            Contract.Requires(planetRadiusM > 0f, "planetRadiusM must be > 0");
            Contract.Requires(maxItems >= 1, "maxItems must be >= 1");

            int existingCount = existingItems?.Count ?? 0;
            if (existingCount >= maxItems)
            {
                return PlacementValidationResult.CapacityReached;
            }

            if (math.any(math.isnan(unitDir)) || math.any(math.isinf(unitDir)))
            {
                return PlacementValidationResult.InvalidDirection;
            }

            float lenSq = math.lengthsq(unitDir);
            if (lenSq <= 1e-6f)
            {
                return PlacementValidationResult.InvalidDirection;
            }

            float3 normDir = unitDir / math.sqrt(lenSq);
            if (groundAltitude < seaLevel - 0.1f)
            {
                return PlacementValidationResult.Underwater;
            }

            if (existingItems != null)
            {
                for (int i = 0; i < existingItems.Count; i++)
                {
                    float3 other = existingItems[i].Dir;
                    float otherLenSq = math.lengthsq(other);
                    if (otherLenSq <= 1e-6f) continue;
                    float3 normOther = other / math.sqrt(otherLenSq);
                    float distM = math.distance(normDir, normOther) * planetRadiusM;
                    float clearanceM = isBuilding && existingItems[i].IsBuilding
                        ? BuildingToBuildingClearanceM
                        : (isBuilding || existingItems[i].IsBuilding
                            ? BuildingToObjectClearanceM
                            : ObjectToObjectClearanceM);
                    if (distM < clearanceM)
                    {
                        return PlacementValidationResult.TooCloseToExisting;
                    }
                }
            }

            return PlacementValidationResult.Ok;
        }

        /// <summary>
        /// Evaluates multiplayer ACL authorization for <see cref="HomesteadOperation.Place"/> and, when authorized,
        /// validates spatial placement constraints on the Homestead planet (P4-13).
        /// </summary>
        /// <remarks>
        /// Pre: policy != null; actorPlayerId non-whitespace; planetRadiusM > 0; maxItems >= 1.
        /// Post: when ACL denies placement, PlacementResult is Ok and AccessDecision.Allowed is false;
        ///       when ACL allows placement, PlacementResult reflects <see cref="ValidatePlacement"/>.
        /// Side effects: none (pure).
        /// </remarks>
        public static HomesteadAuthorizedPlacementOutcome ValidateAuthorizedPlacement(
            HomesteadAccessPolicy policy,
            string actorPlayerId,
            float3 unitDir,
            float groundAltitude,
            float seaLevel,
            float planetRadiusM,
            bool isBuilding,
            IReadOnlyList<(float3 Dir, bool IsBuilding)> existingItems,
            int maxItems)
        {
            Contract.Requires(policy != null, "policy must not be null");
            Contract.Requires(!string.IsNullOrWhiteSpace(actorPlayerId), "actorPlayerId must be non-empty");
            Contract.Requires(planetRadiusM > 0f, "planetRadiusM must be > 0");
            Contract.Requires(maxItems >= 1, "maxItems must be >= 1");

            HomesteadAccessDecision access = HomesteadAccessControlRules.EvaluateOperation(
                policy,
                actorPlayerId,
                HomesteadOperation.Place);

            if (!access.Allowed)
            {
                return new HomesteadAuthorizedPlacementOutcome(access, PlacementValidationResult.Ok);
            }

            PlacementValidationResult spatial = ValidatePlacement(
                unitDir,
                groundAltitude,
                seaLevel,
                planetRadiusM,
                isBuilding,
                existingItems,
                maxItems);

            return new HomesteadAuthorizedPlacementOutcome(access, spatial);
        }
    }

    /// <summary>Combined ACL and spatial validation result for multiplayer Homestead item placement (P4-13).</summary>
    /// <remarks>
    /// Pre: valid accessDecision and defined placementResult.
    /// Post: CanPlace is true iff AccessDecision.Allowed and PlacementResult == Ok.
    /// Side effects: none.
    /// </remarks>
    public readonly struct HomesteadAuthorizedPlacementOutcome
    {
        /// <summary>ACL authorization outcome for <see cref="HomesteadOperation.Place"/>.</summary>
        /// <remarks>Pre: none. Post: valid HomesteadAccessDecision. Side effects: none.</remarks>
        public HomesteadAccessDecision AccessDecision { get; }

        /// <summary>Spatial placement validation outcome (meaningful when AccessDecision.Allowed is true).</summary>
        /// <remarks>Pre: none. Post: defined PlacementValidationResult. Side effects: none.</remarks>
        public PlacementValidationResult PlacementResult { get; }

        /// <summary>True iff both ACL authorization and spatial placement validation succeeded.</summary>
        /// <remarks>Pre: none. Post: AccessDecision.Allowed &amp;&amp; PlacementResult == Ok. Side effects: none.</remarks>
        public bool CanPlace => AccessDecision.Allowed && PlacementResult == PlacementValidationResult.Ok;

        /// <summary>Creates a combined placement outcome.</summary>
        /// <remarks>
        /// Pre: placementResult defined.
        /// Post: properties initialized.
        /// Side effects: none.
        /// </remarks>
        public HomesteadAuthorizedPlacementOutcome(
            HomesteadAccessDecision accessDecision,
            PlacementValidationResult placementResult)
        {
            Contract.Requires(Enum.IsDefined(typeof(PlacementValidationResult), placementResult),
                "placementResult must be defined");
            AccessDecision = accessDecision;
            PlacementResult = placementResult;
        }
    }
}
