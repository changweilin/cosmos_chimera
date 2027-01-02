using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cosmimera.Capture;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.Creatures;
using Cosmimera.Crafting;
using Cosmimera.Food;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.Save;
using Cosmimera.WorldGen;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>How a lobby save transaction ended.</summary>
    /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
    internal enum CommitStatus
    {
        Committed,
        Refused,
        StockFull,
        WriteFailed,
    }

    /// <summary>How eggs hatch while a run is settled (lobby-meta.md#????, Q-M3).</summary>
    /// <remarks>
    /// Pre: Catalog non-null. Post: Hatched lists (eggId, speciesId) for the last Committed settlement only.
    /// Side effects: Settle rewrites Hatched.
    /// </remarks>
    internal sealed class HatchSettlement
    {
        /// <summary>Egg definitions, needed only to draw the species of eggs restored from save formats 6–20; such an egg
        /// whose id is missing stays incubating (retired id never breaks a save).</summary>
        public EggCatalog Catalog;

        /// <summary>Seed of the legacy species draw; the same save, outcome and seed always hatch the same species.</summary>
        public ulong Seed;

        /// <summary>Optional species lookup used to roll each hatchling's innate affix from its egg's inherited tier.</summary>
        public Func<string, CreatureDef> ResolveSpecies;

        /// <summary>Eggs hatched by the last Committed settlement, in hatch order.</summary>
        public readonly List<(string eggId, string speciesId)> Hatched = new List<(string, string)>();
    }

    /// <summary>
    /// All-or-nothing lobby save changes: every change is applied to a <see cref="LobbySave.Clone"/> candidate, written,
    /// and only then handed back as the new live save. A failed write leaves the live save exactly as it was, so memory
    /// and disk never disagree (SOL P2-05 W-01, W-02).
    /// </summary>
    /// <remarks>Pre: main thread. Side effects: file I/O at the given path; never mutates the live save.</remarks>
    internal static class LobbyTransactions
    {
        /// <summary>Writes <paramref name="candidate"/>; reports failure instead of throwing for recoverable write errors.</summary>
        /// <remarks>
        /// Pre: candidate non-null; path non-empty.
        /// Post: true iff the file now holds candidate. false iff writing threw an I/O, access or save-domain error
        ///       (<paramref name="error"/> holds it); File.Replace keeps the previous file whole in that case.
        /// Side effects: writes files.
        /// </remarks>
        public static bool TryWrite(LobbySave candidate, string path, out Exception error)
        {
            Contract.Requires(candidate != null && !string.IsNullOrEmpty(path), "candidate and path are required");
            error = null;
            try
            {
                candidate.Write(path);
                return true;
            }
            // InvalidOperationException: ToJson refuses a stock outside the save domain (W-04); treated like a failed
            // write so the live save is kept rather than the lobby crashing mid-frame.
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException)
            {
                error = e;
                return false;
            }
        }

        /// <summary>Evolves one owned creature in the lobby and persists it, or changes nothing.</summary>
        /// <remarks>
        /// Pre: live non-null; instanceId owned by live; requirement built from that creature's species; progression
        ///      non-null; path non-empty.
        /// Post: Committed → <paramref name="next"/> is a new save with the creature's species replaced and the
        ///       materials consumed, and the file holds it. Refused → requirement not met (<paramref name="result"/>
        ///       lists every shortfall), nothing written. WriteFailed → <paramref name="error"/> set. In every case
        ///       except Committed, next == live. live itself is never mutated.
        /// Side effects: writes files on success.
        /// </remarks>
        public static CommitStatus Evolve(LobbySave live, int instanceId, in EvolutionRequirement requirement,
            Progression progression, string path, out LobbySave next, out EvolutionResult result, out Exception error,
            CreatureDef evolvedDef = null)
        {
            Contract.Requires(live != null && progression != null, "live and progression are required");
            // Checked here, not only in TryWrite: a Refused early return would otherwise hide a bad path (SOL r2 R2-04).
            Contract.Requires(!string.IsNullOrEmpty(path), "path must not be empty");
            next = live;
            error = null;
            LobbySave candidate = live.Clone();
            // TryEvolve consumes from the inventory it is given: hand it the candidate's, so a refused or unwritten
            // evolution never touches the live stock.
            result = EvolutionRules.TryEvolve(candidate.Get(instanceId), requirement, candidate.Materials,
                EvolutionVenue.Lobby, progression);
            if (!result.Succeeded)
            {
                return CommitStatus.Refused;
            }

            if (evolvedDef != null && evolvedDef.Niches.Count > 0)
            {
                WildIndividual ind = WildIndividual.Draw(evolvedDef, null,
                    WildIndividual.KeyFor(Fnv1a64(evolvedDef.Id), (ulong)instanceId));
                candidate.SetSpecies(instanceId, result.Creature.SpeciesId, ind.Niche.Id, ind.Habit, ind.Diel);
            }
            else
            {
                candidate.SetSpecies(instanceId, result.Creature.SpeciesId);
            }

            if (!TryWrite(candidate, path, out error))
            {
                return CommitStatus.WriteFailed;
            }

            next = candidate;
            return CommitStatus.Committed;
        }

        /// <summary>
        /// One-time migration for legacy saves whose owned creatures have no drawn niche/habit, diel activity or look yet.
        /// REQ: docs/design/creature-ecology.md#戰鬥、障礙與重現性, #晝夜活動性; planet-world.md#自然生物.
        /// </summary>
        /// <remarks>
        /// Pre: live and defOf non-null; path non-empty.
        /// Post: Committed with next == live (no disk write) when every owned creature already has a look and either has
        ///       ecology and diel or lacks niche candidates; otherwise next has the missing part drawn deterministically
        ///       from each creature's
        ///       InstanceId (no habitat filter) and persisted to path: no ecology → niche, habit and diel; ecology without
        ///       diel (formats 11–18) → diel only, from the kept niche, which is never redrawn. An individual whose kept
        ///       niche its form no longer offers keeps Diel null (nothing to draw from). No look (formats 1–21, or a
        ///       starter/hatchling saved without one) → size and coat shade from the same InstanceId key, never injury
        ///       marks (the creature was not caught injured), whatever its species. WriteFailed leaves next == live
        ///       and sets error.
        /// Side effects: writes path only when at least one creature is migrated.
        /// </remarks>
        public static CommitStatus MigrateEcology(LobbySave live, Func<string, CreatureDef> defOf, string path,
            out LobbySave next, out Exception error)
        {
            Contract.Requires(live != null && defOf != null, "live and defOf are required");
            Contract.Requires(!string.IsNullOrEmpty(path), "path must not be empty");
            next = live;
            error = null;
            LobbySave candidate = null;
            foreach (OwnedCreature o in live.Owned)
            {
                // One key per individual for every migrated part, so an individual migrated in several steps gets what a
                // one-step migration would have drawn.
                ulong key = WildIndividual.KeyFor(0x4D494752UL, (ulong)o.InstanceId);
                if (!o.Look.HasValue)
                {
                    candidate ??= live.Clone();
                    candidate.SetLook(o.InstanceId, WildIndividual.DrawLook(key, false));
                }

                if (o.HasEcology && o.Diel.HasValue)
                {
                    continue;
                }

                CreatureDef def = defOf(o.SpeciesId);
                if (def == null || def.Niches.Count == 0)
                {
                    continue;
                }

                if (!o.HasEcology)
                {
                    candidate ??= live.Clone();
                    WildIndividual ind = WildIndividual.Draw(def, null, key);
                    candidate.SetEcology(o.InstanceId, ind.Niche.Id, ind.Habit, ind.Diel);
                    continue;
                }

                NicheDef kept = null;
                foreach (NicheCandidate c in def.Niches)
                {
                    if (c.Niche != null && c.Niche.Id == o.NicheId)
                    {
                        kept = c.Niche;
                        break;
                    }
                }

                if (kept == null)
                {
                    continue;
                }

                candidate ??= live.Clone();
                candidate.SetEcology(o.InstanceId, o.NicheId, o.Habit, WildIndividual.DrawDiel(def, kept, key));
            }

            if (candidate == null)
            {
                return CommitStatus.Committed;
            }

            if (!TryWrite(candidate, path, out error))
            {
                return CommitStatus.WriteFailed;
            }

            next = candidate;
            return CommitStatus.Committed;
        }

        private static ulong Fnv1a64(string text)
        {
            ulong h = 14695981039346656037UL;
            for (int i = 0; i < text.Length; i++)
            {
                h = unchecked((h ^ text[i]) * 1099511628211UL);
            }

            return h;
        }

        /// <summary>Banks a finished run (XP, captures, materials) into the lobby save and persists it, or changes nothing.</summary>
        /// <remarks>
        /// Pre: live, partyIds, outcome and progression non-null; outcome.PlayerExp &lt;= progression.PlayerMaxExp; partyIds owned by live and outcome.PartyExp.Count == partyIds.Count;
        ///      outcome.PlayerExp &gt;= live.PlayerExp (a run never takes player XP away); path non-empty.
        ///      PartnerExp keys are departure subs, and their values never decrease or exceed progression.MaxExp.
        /// Post: Committed → <paramref name="next"/> holds the outcome and the file holds next. StockFull → banking would
        ///       push <paramref name="overflow"/> past int.MaxValue; nothing applied, nothing written (never truncated).
        ///       WriteFailed → <paramref name="error"/> set. Otherwise next == live; live is never mutated, so after a
        ///       non-Committed result calling again with the same live and outcome is a safe retry. Not idempotent after
        ///       Committed: settling the same outcome into next banks it again (no settlement token, SOL r2 R2-01) —
        ///       callers submit an outcome until its first Committed and never after.
        ///       Eggs: outcome.EggProgressPpm is added to every egg incubating in live (eggs placed by this settlement never
        ///       gain from the run that produced them); with <paramref name="hatch"/> non-null, ready eggs with a known
        ///       definition hatch into new owned creatures (LV1, vessel inherited), otherwise they wait in the hatchery.
        /// Side effects: writes files on success; rewrites hatch.Hatched when hatch is non-null.
        /// </remarks>
        public static CommitStatus Settle(LobbySave live, IReadOnlyList<int> partyIds, RunOutcome outcome, Progression progression,
            string path, out LobbySave next, out MaterialKey overflow, out Exception error, HatchSettlement hatch = null,
            GameDatabase db = null, CraftCatalog craftCatalog = null)
        {
            Contract.Requires(live != null && partyIds != null && outcome != null && progression != null,
                "live, partyIds, outcome and progression are required");
            Contract.Requires(outcome.PlayerExp <= progression.PlayerMaxExp, "outcome.PlayerExp must not exceed PlayerMaxExp");
            Contract.Requires(outcome.PartyExp.Count == partyIds.Count, "one PartyExp entry per party slot");
            Contract.Requires(outcome.PlayerExp >= live.PlayerExp, "outcome.PlayerExp must not be below live.PlayerExp");
            // Before the StockFull early return, so a caller bug is never masked by a data refusal (SOL r2 R2-04).
            Contract.Requires(!string.IsNullOrEmpty(path), "path must not be empty");
            for (int i = 0; i < partyIds.Count; i++)
            {
                Contract.Requires(live.Owned.Any(o => o.InstanceId == partyIds[i]), "party ids must be owned by live");
            }

            next = live;
            error = null;
            // Checked before any change so the player is told which key is full (W-02): AddMaterials would only throw.
            foreach (KeyValuePair<int, int> partner in outcome.PartnerExp)
            {
                Contract.Requires(live.Partners.Any(p => p.SubInstanceId == partner.Key && partyIds.Contains(p.MainInstanceId)),
                    "partner XP must belong to an equipped sub of a departing main");
                Contract.Requires(partner.Value >= live.Get(partner.Key).Exp && partner.Value <= progression.MaxExp,
                    "partner XP must not decrease or exceed MaxExp");
            }
            foreach (KeyValuePair<string, int> kv in outcome.TrainerBattles)
            {
                Contract.Requires(CraftInventory.ValidId(kv.Key) && kv.Value >= 1,
                    "trainer battle entries must use valid profession ids and count >= 1");
            }
            foreach (string trialId in outcome.CompletedTrials)
            {
                Contract.Requires(CraftInventory.ValidId(trialId), "completed trial ids must be valid snake_case");
            }
            foreach (string recipeId in outcome.DiscoveredRecipes)
            {
                Contract.Requires(CraftInventory.ValidId(recipeId), "discovered recipe ids must be valid snake_case");
            }
            if (outcome.FoodPantry != null)
            {
                var seenPantry = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < outcome.FoodPantry.Count; i++)
                {
                    FoodStack s = outcome.FoodPantry[i];
                    Contract.Requires(CraftInventory.ValidId(s.Id) && s.Quantity >= 1 && seenPantry.Add(s.Id),
                        "FoodPantry entries must have unique valid ids and qty >= 1");
                }
            }
            if (outcome.BentoBox != null)
            {
                var seenBento = new HashSet<string>(StringComparer.Ordinal);
                long bentoTotal = 0;
                for (int i = 0; i < outcome.BentoBox.Count; i++)
                {
                    FoodStack s = outcome.BentoBox[i];
                    Contract.Requires(CraftInventory.ValidId(s.Id) && s.Quantity >= 1 && seenBento.Add(s.Id),
                        "BentoBox entries must have unique valid ids and qty >= 1");
                    bentoTotal += s.Quantity;
                }
                Contract.Requires(bentoTotal <= FoodPantryRules.MaxBentoCarryCount, "BentoBox exceeds max carry cap");
            }
            Contract.Requires(outcome.GoldEarned >= 0, "GoldEarned must be non-negative");
            if (live.WouldOverflow(outcome.Materials, out overflow))
            {
                return CommitStatus.StockFull;
            }

            LobbySave candidate = live.Clone();
            List<(string eggId, string speciesId)> hatched = null;
            // XP before captures: a new capture never receives its own capture reward (Q-M4).
            for (int i = 0; i < partyIds.Count; i++)
            {
                candidate.SetExp(partyIds[i], outcome.PartyExp[i]);
            }

            candidate.SetPlayerExp(outcome.PlayerExp, progression);
            foreach (KeyValuePair<int, int> partner in outcome.PartnerExp) candidate.SetExp(partner.Key, partner.Value);

            var capturedIds = new List<int>(outcome.Captured.Count);
            long homesteadEggProgressPpm = 0;
            try
            {
                foreach ((string speciesId, VesselKind vessel, int exp, string nicheId, Habit habit, DielActivity? diel,
                             IndividualLook? look, CreatureAffix affix) in outcome.Captured)
                {
                    OwnedCreature added = candidate.Add(speciesId, vessel, exp, nicheId, habit, diel, look, affix);
                    capturedIds.Add(added.InstanceId);
                }

                if (outcome.PendingHomesteadClaim != null &&
                    candidate.NgPlusUnlocked &&
                    outcome.PendingHomesteadClaim.CapturedBossIndex >= 0 &&
                    outcome.PendingHomesteadClaim.CapturedBossIndex < capturedIds.Count)
                {
                    RunOutcome.HomesteadClaimRequest claim = outcome.PendingHomesteadClaim;
                    int bossInstanceId = capturedIds[claim.CapturedBossIndex];
                    if (claim.LiberateHomesteadId > 0)
                    {
                        candidate.LiberateHomestead(claim.LiberateHomesteadId);
                    }

                    if (candidate.Homesteads.Count < candidate.UnlockedHomesteadSlotCount() &&
                        candidate.FindHomesteadByPlanet(claim.PlanetSeed, claim.PlanetTypeId) == null &&
                        !(candidate.Party.Count == 1 && candidate.Party[0] == bossInstanceId))
                    {
                        candidate.CreateHomestead(
                            claim.DisplayName,
                            claim.PlanetSeed,
                            claim.PlanetTypeId,
                            claim.PlanetSize,
                            claim.BossStage,
                            claim.MainElement,
                            bossInstanceId);
                    }
                }

                if (!outcome.Abandoned && candidate.Homesteads.Count > 0)
                {
                    homesteadEggProgressPpm = ApplyHomesteadWorkTick(
                        candidate,
                        db,
                        craftCatalog,
                        progression,
                        outcome.PendingHomesteadClaim?.PlanetSeed ?? candidate.LastPlanet.PlanetSeed,
                        tickCounter: candidate.Owned.Count + outcome.NewRiftRefreshEpoch,
                        applyEggProgressToCandidate: false);
                }

                hatched = ApplyHatchery(candidate, outcome.EggProgressPpm + homesteadEggProgressPpm, outcome.AcquiredEggs, hatch);
            }
            catch (InvalidOperationException e)
            {
                // Instance ids exhausted: no retry can fix it, but the live save stays intact and the error is shown.
                error = e;
                return CommitStatus.WriteFailed;
            }

            candidate.AddMaterials(outcome.Materials);
            if (outcome.GoldEarned > 0)
            {
                candidate.AddGold(outcome.GoldEarned);
            }
            candidate.Codex.Merge(outcome.Codex);
            // Recipe discovery is knowledge, like the codex: kept on abandon (cuisine.md#6).
            var recipeIds = new List<string>(outcome.DiscoveredRecipes);
            recipeIds.Sort(StringComparer.Ordinal);
            foreach (string recipeId in recipeIds) candidate.RecordRecipeDiscovered(recipeId);
            if (!outcome.Abandoned)
            {
                if (outcome.TrainerBattles.Count > 0)
                {
                    var profIds = new List<string>(outcome.TrainerBattles.Keys);
                    profIds.Sort(StringComparer.Ordinal);
                    foreach (string profId in profIds)
                    {
                        candidate.AddTrainerBattles(profId, outcome.TrainerBattles[profId]);
                    }
                }

                if (outcome.CompletedTrials.Count > 0)
                {
                    var trialIds = new List<string>(outcome.CompletedTrials);
                    trialIds.Sort(StringComparer.Ordinal);
                    foreach (string trialId in trialIds)
                    {
                        candidate.RecordTrialCompleted(trialId);
                    }
                }
            }
            // The run already spent from its departure copy: adding its final stock would duplicate old items.
            if (outcome.CraftStock != null && !candidate.CraftStock.TryExchange(candidate.CraftStock.Snapshot(), outcome.CraftStock))
            {
                error = new InvalidOperationException("Final crafting stock exceeds capacity");
                return CommitStatus.WriteFailed;
            }
            if (outcome.CraftStock != null && outcome.CraftLooks != null) candidate.CraftStock.RestoreLooks(outcome.CraftLooks);
            if (outcome.FoodPantry != null) candidate.ReplaceFoodPantry(outcome.FoodPantry);
            if (outcome.BentoBox != null) candidate.ReplaceBentoBox(outcome.BentoBox);
            if (outcome.Equipment != null) candidate.Equipment.Restore(outcome.Equipment);
            if (!TryWrite(candidate, path, out error))
            {
                return CommitStatus.WriteFailed;
            }

            if (hatch != null)
            {
                hatch.Hatched.Clear();
                hatch.Hatched.AddRange(hatched);
            }

            next = candidate;
            return CommitStatus.Committed;
        }

        // Hatch creatures start at exp 0 (LV1): the egg table lists juveniles only (validate-data egg_outcome_stage).
        private static List<(string eggId, string speciesId)> ApplyHatchery(LobbySave candidate, long progressPpm,
            IReadOnlyList<IncubatingEgg> acquiredEggs, HatchSettlement hatch)
        {
            var hatched = new List<(string eggId, string speciesId)>();
            var hatchery = new EggHatchery(HatchConfig.Default);
            foreach (IncubatingEgg egg in candidate.Eggs)
            {
                hatchery.TryPlace(egg);
            }

            if (hatchery.Eggs.Count > 0)
            {
                hatchery.AddProgressPpm(progressPpm);
            }

            if (hatch != null && hatchery.Eggs.Count > 0)
            {
                var rng = new Pcg32(hatch.Seed, 'H');
                var affixRng = new Pcg32(hatch.Seed, 'A');
                foreach (IncubatingEgg egg in new List<IncubatingEgg>(hatchery.Eggs))
                {
                    if (!egg.IsReady)
                    {
                        continue;
                    }

                    // REQ: creature-eggs.md (Q-M8) — formats 6–20 stored no species; draw it once, here, from the
                    // same seeded stream. A retired egg id cannot be drawn, so that egg keeps incubating.
                    if (!egg.HasSpecies)
                    {
                        if (hatch.Catalog == null || !hatch.Catalog.TryGet(egg.EggId, out EggDef def))
                        {
                            continue;
                        }

                        egg.DrawLegacySpecies(def, ref rng);
                    }

                    HatchResult result = hatchery.Hatch(egg);
                    CreatureDef hatchedDef = hatch.ResolveSpecies?.Invoke(result.SpeciesId);
                    CreatureAffix affix = null;
                    if (hatchedDef != null)
                    {
                        ulong affixSeed = ((ulong)affixRng.NextUInt() << 32) | affixRng.NextUInt();
                        affix = CreatureAffixRules.RollForSpecies(hatchedDef, result.AffixTier, affixSeed);
                    }
                    candidate.Add(result.SpeciesId, (VesselKind)result.Vessel, 0, null, Habit.Tolerant, null, null, affix);
                    hatched.Add((egg.EggId, result.SpeciesId));
                }
            }

            // Place newly acquired run eggs into any slots freed by hatching or already open.
            if (acquiredEggs != null)
            {
                for (int i = 0; i < acquiredEggs.Count; i++)
                {
                    IncubatingEgg newEgg = acquiredEggs[i];
                    if (newEgg != null)
                    {
                        hatchery.TryPlace(newEgg);
                    }
                }
            }

            candidate.SetEggs(hatchery.Eggs);
            return hatched;
        }

        private static readonly string[] FallbackRawMaterialIds = { "raw_iron_ore", "raw_stone", "raw_crystal" };

        /// <summary>
        /// Simulates one settlement or Healer-rest work tick across every claimed Homestead planet,
        /// accumulating Hatching, Production, and Building progress deterministically.
        /// </summary>
        /// <remarks>
        /// REQ: docs/design/lobby-meta.md#星球家園系統.
        /// Pre: candidate != null; progression != null; tickCounter >= 0.
        /// Post: returns total egg progress (ppm) generated; updates blueprint progress and pending production on candidate;
        ///       also advances candidate.Eggs when <paramref name="applyEggProgressToCandidate"/> is true.
        /// Side effects: mutates candidate homesteads (and candidate.Eggs if applyEggProgressToCandidate is true).
        /// </remarks>
        internal static long ApplyHomesteadWorkTick(
            LobbySave candidate,
            GameDatabase db,
            CraftCatalog craftCatalog,
            Progression progression,
            ulong seed,
            int tickCounter,
            bool applyEggProgressToCandidate)
        {
            Contract.Requires(candidate != null, "candidate is required");
            Contract.Requires(progression != null, "progression is required");
            Contract.Requires(tickCounter >= 0, "tickCounter must be >= 0");

            if (candidate.Homesteads.Count == 0)
            {
                return 0L;
            }

            List<string> rawMaterialIds = null;
            if (craftCatalog != null)
            {
                rawMaterialIds = new List<string>();
                foreach (CraftItem item in craftCatalog.Items)
                {
                    if (item != null && string.Equals(item.Category, "raw", StringComparison.Ordinal))
                    {
                        rawMaterialIds.Add(item.Id);
                    }
                }
            }
            IReadOnlyList<string> validMaterials = rawMaterialIds != null && rawMaterialIds.Count > 0
                ? (IReadOnlyList<string>)rawMaterialIds
                : FallbackRawMaterialIds;

            long totalEggProgressPpm = 0L;
            for (int h = 0; h < candidate.Homesteads.Count; h++)
            {
                HomesteadPlanet homestead = candidate.Homesteads[h];
                int completedHatcheries = 0;
                int completedWorkshops = 0;
                for (int p = 0; p < homestead.PlacedItems.Count; p++)
                {
                    HomesteadPlacedItem item = homestead.PlacedItems[p];
                    if (item.Kind != HomesteadItemKind.Building || !item.IsCompleted) continue;
                    if (string.Equals(item.CatalogId, "hatchery", StringComparison.Ordinal)) completedHatcheries++;
                    else if (string.Equals(item.CatalogId, "workshop", StringComparison.Ordinal)) completedWorkshops++;
                }

                var workers = new List<HomesteadWorkerInfo>(homestead.Assignments.Count);
                for (int a = 0; a < homestead.Assignments.Count; a++)
                {
                    HomesteadAssignment assign = homestead.Assignments[a];
                    OwnedCreature owned = candidate.Get(assign.CreatureInstanceId);
                    Element primary = homestead.MainElement;
                    bool hasHatchBoost = false;
                    if (db != null && db.TryGet(owned.SpeciesId, out CreatureDef def))
                    {
                        if (def.Mastery.Count > 0) primary = def.Mastery[0].Element;
                        hasHatchBoost = def.FieldUtility == FieldUtility.EggHatchBoost;
                    }
                    int level = Math.Max(1, progression.LevelOf(owned.Exp));
                    workers.Add(new HomesteadWorkerInfo(
                        owned.InstanceId, (int)assign.Job, primary, level, hasHatchBoost));
                }

                HomesteadWorkTickResult result = HomesteadWorkRules.ComputeSettlementTick(
                    seed ^ (ulong)homestead.HomesteadId * 0x9E3779B97F4A7C15UL,
                    tickCounter + h,
                    homestead.MainElement,
                    workers,
                    completedHatcheries,
                    completedWorkshops,
                    validMaterials);

                totalEggProgressPpm += result.EggProgressPpm;

                if (result.BuildProgressPerBlueprintPpm > 0)
                {
                    for (int p = 0; p < homestead.PlacedItems.Count; p++)
                    {
                        HomesteadPlacedItem item = homestead.PlacedItems[p];
                        if (!item.IsCompleted)
                        {
                            candidate.AdvanceHomesteadItemProgress(
                                homestead.HomesteadId,
                                item.PlacementId,
                                result.BuildProgressPerBlueprintPpm);
                        }
                    }
                }

                if (result.ProducedMaterials.Count > 0 || result.ProducedCraftItems.Count > 0)
                {
                    var craftStacks = new List<CraftStack>(result.ProducedCraftItems.Count);
                    for (int c = 0; c < result.ProducedCraftItems.Count; c++)
                    {
                        HomesteadCraftProduction cp = result.ProducedCraftItems[c];
                        craftStacks.Add(new CraftStack(cp.ItemId, cp.Quantity));
                    }
                    candidate.AddHomesteadPendingProduction(homestead.HomesteadId, result.ProducedMaterials, craftStacks);
                }
            }

            if (applyEggProgressToCandidate && totalEggProgressPpm > 0 && candidate.Eggs.Count > 0)
            {
                var hatchery = new EggHatchery(HatchConfig.Default);
                foreach (IncubatingEgg egg in candidate.Eggs)
                {
                    hatchery.TryPlace(egg);
                }
                hatchery.AddProgressPpm(totalEggProgressPpm);
                candidate.SetEggs(hatchery.Eggs);
            }

            return totalEggProgressPpm;
        }
    }
}
