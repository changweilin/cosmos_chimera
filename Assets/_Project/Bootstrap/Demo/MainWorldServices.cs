using System;
using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.Core.Contracts;
using Cosmimera.Crafting;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.Save;
using Cosmimera.WorldGen;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>Live run context passed into Journal party/equipment UI to enforce safe-zone vs wilderness rules.</summary>
    internal sealed class FieldLoadoutUiContext
    {
        internal FieldLoadoutUiContext(
            bool inSafeZone,
            bool inCombat,
            FieldCarriedRoster carriedRoster,
            IReadOnlyCollection<int> faintedSaveIds,
            Func<int, (int hp, int maxHp, bool hasLiveHp)> getLiveHp)
        {
            InSafeZone = inSafeZone;
            InCombat = inCombat;
            CarriedRoster = carriedRoster;
            FaintedSaveIds = faintedSaveIds;
            GetLiveHp = getLiveHp;
        }

        internal bool InSafeZone { get; }
        internal bool InCombat { get; }
        internal FieldCarriedRoster CarriedRoster { get; }
        internal IReadOnlyCollection<int> FaintedSaveIds { get; }
        internal Func<int, (int hp, int maxHp, bool hasLiveHp)> GetLiveHp { get; }
    }

    /// <summary>
    /// Live bridge exposing persistent save, menu services, Star Rift launches, and starter selection between
    /// <see cref="DemoGame"/> and an active <see cref="RunSession"/>.
    /// REQ: docs/design/lobby-meta.md, docs/design/beginner-quest.md.
    /// </summary>
    /// <remarks>
    /// Pre: constructed by DemoGame after LoadData completes.
    /// Post: provides valid references and transactional save commits without requiring a separate lobby screen.
    /// Side effects: save mutations commit to disk via DemoGame except deferred beginner-quest starter previews.
    /// </remarks>
    public sealed class MainWorldServices
    {
        private readonly DemoGame _game;
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
        private LobbySave _testSave;
        private readonly string _testSavePath;
        private readonly GameDatabase _testDb;
        private readonly Progression _testProgression;

        internal static MainWorldServices CreateForTests(LobbySave initialSave, string savePath, GameDatabase db, Progression progression)
        {
            Contract.Requires(initialSave != null, "initialSave is required");
            return new MainWorldServices(initialSave, savePath, db, progression);
        }

        private MainWorldServices(LobbySave initialSave, string savePath, GameDatabase db, Progression progression)
        {
            _testSave = initialSave;
            _testSavePath = savePath;
            _testDb = db;
            _testProgression = progression;
        }
#endif

        internal MainWorldServices(DemoGame game)
        {
            Contract.Requires(game != null, "game is required");
            _game = game;
        }

        /// <summary>Current live save snapshot.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public LobbySave Save
        {
            get
            {
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
                if (_game == null) return _testSave;
#endif
                return _game.LiveSave;
            }
        }

        /// <summary>Game database asset.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public GameDatabase Database
        {
            get
            {
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
                if (_game == null) return _testDb;
#endif
                return _game.LiveDatabase;
            }
        }

        /// <summary>Player and creature progression table.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public Progression Progression
        {
            get
            {
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
                if (_game == null) return _testProgression;
#endif
                return _game.LiveProgression;
            }
        }

        /// <summary>Combat balance rules.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public CombatBalance Balance => _game.LiveBalance;

        /// <summary>Crafting catalog.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public CraftCatalog CraftCatalog => _game.LiveCraftCatalog;

        /// <summary>Current localization copy helper.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public DemoCopy Copy => _game.LiveCopy;

        /// <summary>Current active language code (zh-TW / en / ja).</summary>
        /// <remarks>Pre: none. Post: non-empty string. Side effects: none.</remarks>
        public string Language
        {
            get
            {
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
                if (_game == null) return "zh-TW";
#endif
                return _game.LiveLanguage;
            }
        }

        /// <summary>2D portrait catalog for creature and character thumbnails.</summary>
        /// <remarks>Pre: none. Post: may be null in minimal test scenes. Side effects: none.</remarks>
        public ConceptPortraitTable Portraits
        {
            get
            {
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
                if (_game == null) return null;
#endif
                return _game.LivePortraits;
            }
        }

        /// <summary>Cached 3D-to-2D visual preview studio for items, dishes, materials, buildings, and unportraited entities.</summary>
        /// <remarks>Pre: none. Post: non-null in runtime; may be null in minimal test scenes. Side effects: allocates studio on first access.</remarks>
        internal PreviewThumbnailStudio Thumbnails
        {
            get
            {
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
                if (_game == null) return null;
#endif
                return _game.LiveThumbnails;
            }
        }

        /// <summary>Current number of unlocked sub-partner slots per party main.</summary>
        /// <remarks>Pre: save loaded. Post: 0..PartnerLoadout.MaxSubsPerMain. Side effects: none.</remarks>
        public int UnlockedPartnerSlots()
        {
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
            if (_game == null) return PartnerLoadout.MaxSubsPerMain;
#endif
            return _game.UnlockedPartnerSlotsForServices();
        }

        /// <summary>Attempts to evolve <paramref name="creature"/> via <see cref="LobbyTransactions.Evolve"/>.</summary>
        /// <remarks>
        /// Pre: creature is owned in Save.
        /// Post: returns true and updates Save on commit; returns false with localized refusal/error message otherwise.
        /// Side effects: atomic save file I/O on true.
        /// </remarks>
        public bool TryEvolve(OwnedCreature creature, out string message) =>
            _game.TryEvolveFromServices(creature, out message);

        /// <summary>Available selectable non-cradle planet types.</summary>
        /// <remarks>Pre: none. Post: non-null list. Side effects: allocates returned list.</remarks>
        public List<PlanetTypeDef> SelectablePlanetTypes()
        {
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
            if (_game == null)
            {
                var list = new List<PlanetTypeDef>();
                if (_testDb != null)
                {
                    foreach (GameDef d in _testDb.All)
                    {
                        if (d is PlanetTypeDef pt && !string.Equals(pt.Id, "cradle_planet", StringComparison.Ordinal))
                        {
                            list.Add(pt);
                        }
                    }
                }
                return list;
            }
#endif
            return _game.BuildSelectablePlanetTypes();
        }

        /// <summary>Resolves a planet type definition by <paramref name="planetTypeId"/>.</summary>
        /// <remarks>Pre: planetTypeId non-empty. Post: matching PlanetTypeDef or null. Side effects: none.</remarks>
        public PlanetTypeDef FindPlanetType(string planetTypeId)
        {
            Contract.Requires(!string.IsNullOrEmpty(planetTypeId), "planetTypeId is required");
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
            if (_game == null)
            {
                if (_testDb != null)
                {
                    foreach (GameDef d in _testDb.All)
                    {
                        if (d is PlanetTypeDef pt && string.Equals(pt.Id, planetTypeId, StringComparison.Ordinal))
                        {
                            return pt;
                        }
                    }
                }
                return null;
            }
#endif
            return _game.FindPlanetTypeById(planetTypeId);
        }

        /// <summary>Commits <paramref name="candidate"/> to disk and updates the live save reference.</summary>
        /// <remarks>
        /// Pre: candidate != null.
        /// Post: returns true and replaces LiveSave on write success; returns false with localized error on failure.
        /// Side effects: atomic file I/O; updates DemoGame party id tracking.
        /// </remarks>
        public bool CommitSave(LobbySave candidate, out string error)
        {
            Contract.Requires(candidate != null, "candidate is required");
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
            if (_game == null)
            {
                if (!string.IsNullOrEmpty(_testSavePath))
                {
                    if (!LobbyTransactions.TryWrite(candidate, _testSavePath, out Exception writeErr))
                    {
                        error = writeErr?.Message ?? "write failed";
                        return false;
                    }
                }
                _testSave = candidate;
                error = null;
                return true;
            }
#endif
            return _game.CommitFromServices(candidate, out error);
        }

        /// <summary>Cycles the active UI language (zh-TW → en → ja) and returns the rebuilt copy.</summary>
        /// <remarks>Pre: none. Post: returned DemoCopy reflects new Language. Side effects: mutates DemoGame language.</remarks>
        public DemoCopy CycleLanguage() => _game.CycleLanguageFromServices();

        /// <summary>Opens the developer test-save switcher overlay.</summary>
        /// <remarks>Pre: none. Post: overlay shown. Side effects: opens UI overlay.</remarks>
        public void OpenDevTestSaves() => _game.OpenDevTestSavesOverlay();

        /// <summary>Current persistent user settings (P7-10).</summary>
        /// <remarks>Pre: none. Post: non-null after DemoGame.LoadData. Side effects: none.</remarks>
        public UserSettings Settings
        {
            get
            {
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
                if (_game == null) return UserSettings.CreateDefault();
#endif
                return _game.LiveSettings;
            }
        }

        /// <summary>Shared InputActionAsset for runtime binding overrides (P7-10).</summary>
        /// <remarks>Pre: none. Post: may be null in minimal scenes. Side effects: none.</remarks>
        public UnityEngine.InputSystem.InputActionAsset InputActions
        {
            get
            {
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
                if (_game == null) return null;
#endif
                return _game.LiveActions;
            }
        }

        /// <summary>Persists <see cref="Settings"/> to disk and applies them across runtime subsystems (P7-10).</summary>
        /// <remarks>Pre: none. Post: settings written and applied. Side effects: file I/O and Unity runtime state.</remarks>
        public void SaveAndApplySettings() => _game.SaveAndApplySettings();

        /// <summary>Opens the multi-slot save manager overlay (P4-14).</summary>
        /// <remarks>Pre: none. Post: overlay shown. Side effects: opens UI overlay.</remarks>
        public void OpenSaveSlots() => _game.OpenSaveSlotsOverlay();

        /// <summary>Opens the title screen overlay (P7-10).</summary>
        /// <remarks>Pre: none. Post: overlay shown. Side effects: opens UI overlay.</remarks>
        public void OpenTitleScreen() => _game.OpenTitleOverlay();

        /// <summary>Opens the achievement progress overlay (P7-13 / SM-16).</summary>
        /// <remarks>Pre: none. Post: overlay shown. Side effects: opens UI overlay.</remarks>
        public void OpenAchievements() => _game.OpenAchievementsOverlay();

        /// <summary>Opens the trilingual credits and third-party license overlay (P7-04 / SM-15).</summary>
        /// <remarks>Pre: none. Post: overlay shown. Side effects: opens UI overlay.</remarks>
        public void OpenCreditsAndLicenses() => _game.OpenCreditsAndLicensesOverlay();

        /// <summary>Exports a PII-redacted diagnostic bundle JSON file (P7-13 / SM-16).</summary>
        /// <remarks>Pre: none. Post: returns true iff file written. Side effects: file I/O.</remarks>
        public bool ExportDiagnosticBundle(out string outputPath) =>
            _game.ExportDiagnosticBundle(out outputPath, out _);

        /// <summary>Toggles NG+ Homestead slot <paramref name="slotNumber"/> (2 or 3) and commits to disk.</summary>
        /// <remarks>Pre: slotNumber is 2 or 3. Post: returns true iff save commit succeeded. Side effects: file I/O.</remarks>
        public bool SetHomesteadSlotUnlocked(int slotNumber, bool unlocked, out string error)
        {
            Contract.Requires(slotNumber == 2 || slotNumber == 3, "slotNumber must be 2 or 3");
            if (_game.LiveSave == null)
            {
                error = "Save not loaded";
                return false;
            }

            LobbySave candidate = _game.LiveSave.Clone();
            candidate.SetHomesteadSlotUnlocked(slotNumber, unlocked);
            return _game.CommitFromServices(candidate, out error);
        }

        /// <summary>Executes one Homestead work tick (Hatching, Production, Building) during a Healer rest.</summary>
        /// <remarks>Pre: none. Post: returns true if committed or no homesteads exist. Side effects: updates and writes save.</remarks>
        public bool ApplyHomesteadRestTick(out long eggProgressPpm)
        {
            eggProgressPpm = 0L;
            if (_game.LiveSave == null || _game.LiveSave.Homesteads.Count == 0)
            {
                return true;
            }

            LobbySave candidate = _game.LiveSave.Clone();
            eggProgressPpm = LobbyTransactions.ApplyHomesteadWorkTick(
                candidate,
                _game.LiveDatabase,
                _game.LiveCraftCatalog,
                _game.LiveProgression,
                candidate.LastPlanet.PlanetSeed ^ 0x484F4D45UL,
                tickCounter: candidate.Owned.Count + 1,
                applyEggProgressToCandidate: true);
            return _game.CommitFromServices(candidate, out _);
        }

        /// <summary>Quits the application.</summary>
        /// <remarks>Pre: none. Post: requests application exit. Side effects: Application.Quit.</remarks>
        public void QuitGame() => Application.Quit();

        /// <summary>Enters a Star Rift free of charge (GD-06 legacy overload).</summary>
        /// <remarks>
        /// Pre: planetType != null.
        /// Post: delegates to offering overload with <see cref="StarRiftOffering.Free"/>.
        /// Side effects: none.
        /// </remarks>
        public bool TryPayForStarRift(StarRiftEntry rift, PlanetTypeDef planetType, out string error)
        {
            Contract.Requires(planetType != null, "planetType is required");
            return TryPayForStarRift(rift, planetType, StarRiftOffering.Free, out error);
        }

        /// <summary>Verifies and deducts an optional evolution-material offering to enter a Star Rift (free when <see cref="StarRiftOffering.Free"/>).</summary>
        /// <remarks>
        /// Pre: planetType != null.
        /// Post: returns true free when !offering.HasOffering; otherwise deducts offering cost and commits save iff affordable.
        /// Side effects: mutates Save.Materials and writes save iff offering.HasOffering and affordable.
        /// </remarks>
        public bool TryPayForStarRift(StarRiftEntry rift, PlanetTypeDef planetType, in StarRiftOffering offering, out string error)
        {
            Contract.Requires(planetType != null, "planetType is required");
            return _game.TryPayStarSelectCostFromServices(rift.Size, offering, out error);
        }

        /// <summary>
        /// Records the in-world Stage 3 starter choice in memory (persisted on Stage 6 victory) and resolves Friend/Rival starters.
        /// </summary>
        /// <remarks>
        /// Pre: !string.IsNullOrEmpty(characterId) and starter != null.
        /// Post: returns true; friendStarter counters/is countered per ring; rivalStarter counters player; starterInstanceId &gt;= 1.
        /// Side effects: updates in-memory save copy for this beginner quest session.
        /// </remarks>
        public bool RecordStarterChoice(
            string characterId,
            CreatureDef starter,
            out CreatureDef friendStarter,
            out CreatureDef rivalStarter,
            out int starterInstanceId)
        {
            Contract.Requires(!string.IsNullOrEmpty(characterId), "characterId is required");
            Contract.Requires(starter != null, "starter is required");
            return _game.RecordStarterChoiceFromServices(characterId, starter, out friendStarter, out rivalStarter, out starterInstanceId);
        }

        /// <summary>Draws the full Party / Sub-Partner / Evolution UI into <paramref name="ui"/>.</summary>
        /// <remarks>Pre: ui != null. Post: UI populated. Side effects: may commit save and invoke onPartyChanged on edit.</remarks>
        internal void DrawPartnersTab(AdventurePanel ui, bool allowEdit, Action onPartyChanged,
            FieldLoadoutUiContext context = null) =>
            _game.DrawPartnersInMenu(ui, allowEdit, onPartyChanged, context);

        /// <summary>Draws the Equipment Paperdoll &amp; NG+ Cosmetics UI into <paramref name="ui"/>.</summary>
        /// <remarks>Pre: ui != null. Post: UI populated. Side effects: may commit save and update preview.</remarks>
        internal void DrawEquipmentTab(AdventurePanel ui, Action onEquipmentChanged,
            FieldLoadoutUiContext context = null, Action<LobbySave> syncBagIntoCandidate = null) =>
            _game.DrawEquipmentInMenu(ui, onEquipmentChanged, context, syncBagIntoCandidate);
    }
}
