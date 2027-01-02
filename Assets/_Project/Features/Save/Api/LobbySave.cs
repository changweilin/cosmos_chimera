using System;
using System.Collections.Generic;
using System.IO;
using Cosmimera.Capture;
using Cosmimera.Codex;
using Cosmimera.Core;
using Cosmimera.Core.Contracts;
using Cosmimera.Creatures;
using Cosmimera.Crafting;
using Cosmimera.Food;
using Cosmimera.GameData;
using UnityEngine;

namespace Cosmimera.Save
{
    /// <summary>Cumulative battle count recorded against one wandering trainer profession ID.</summary>
    /// <remarks>Pre: professionId valid snake_case id; count &gt;= 1. Post: immutable. Side effects: none.</remarks>
    public readonly struct TrainerBattleCount
    {
        /// <summary>Creates a battle count entry for one profession.</summary>
        /// <remarks>Pre: professionId valid snake_case id; count &gt;= 1. Post: fields equal arguments. Side effects: none.</remarks>
        public TrainerBattleCount(string professionId, int count)
        {
            Contract.Requires(CraftInventory.ValidId(professionId), "professionId must be valid snake_case id");
            Contract.Requires(count >= 1, "count must be >= 1");
            ProfessionId = professionId;
            Count = count;
        }

        /// <summary>Trainer profession identifier (<c>trv_*</c>, <c>era_*</c> or <c>cul_*</c>).</summary>
        /// <remarks>Pre: none. Post: valid snake_case id. Side effects: none.</remarks>
        public string ProfessionId { get; }

        /// <summary>Cumulative recorded battles across non-abandoned runs.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public int Count { get; }
    }

    /// <summary>
    /// Lobby save: owned creatures and party. REQ: lobby-meta.md#進度保存 — Q-M4 roguelite: no mid-planet state is
    /// ever saved; a run only adds creatures here when it ends (victory, defeat or abandon).
    /// </summary>
    /// <remarks>
    /// Format: UTF-8 JSON, <see cref="FormatVersion"/> at the top. P4-06 (migrations, retired ids) builds on this; a
    /// newer version than we know is refused instead of silently dropping fields.
    /// Version 2 (P2-12): <c>exp</c> is cumulative level XP. Version 1 stored the old evolution XP, whose meaning differs,
    /// so it is not converted: a v1 creature restarts at T(stage floor) (option A, level-progression.md#獎勵量).
    /// Version 3 (P2-05, Q-C32): root <c>materials</c> — the lobby-wide evolution material stock. Older saves load with an
    /// empty stock; no past run's drops are reconstructed.
    /// Version 4 (D0-B2): root <c>player_exp</c> — cumulative player XP. Older saves load with 0 (player LV1); no past
    /// run's XP is reconstructed.
    /// Version 5: root <c>partners</c> stores main/sub instance-id pairs; formats 1–4 start unequipped.
    /// Version 6 (P4-05): root <c>eggs</c> — eggs incubating in the hatchery; formats 1–5 load with none.
    /// Version 7: root <c>craft_stock</c> stores gathered materials and crafted items; formats 1–6 load with none.
    /// Version 8: creature entries add <c>visual_vessel</c> (appearance preserved on late-game vessel conversion); formats 1–7 default <c>VisualVessel</c> to <c>Vessel</c>.
    /// Version 9 (D0-U3): equipment slots become main_hand/off_hand/upper/lower/accessory; formats 7–8 migrate
    /// weapon → main_hand, armor → upper, accessory → accessory (crafting.md#穿戴與數值).
    /// Version 10: root codex stores permanent knowledge; older saves recover owned forms.
    /// Version 11 (P3-31): creature entries add <c>niche_id</c> and <c>habit</c>; formats 1–10 leave <c>NicheId</c> empty
    /// until migrated once per individual via <c>SetEcology</c>.
    /// Version 12: root <c>presets</c> — up to MaxPresets favourite loadouts (party, subs, equipment, appearance);
    /// formats 1–11 load with none.
    /// Version 14 (P1-17b, gear-looks.md#外觀與數值): craft stacks add <c>looks</c> (tagged copies, oldest first), equipment
    /// entries add <c>look</c>, root <c>last_planet</c> names the planet lobby crafting takes its style from. Formats 1–13
    /// load untagged (each copy reads ItemLook.Default) with the cradle planet as last planet.
    /// Version 15 (P4-10, trainer-battles.md#職業圖鑑): root <c>trainer_battles</c> (per-profession battle counts
    /// unlocking character codex entries at 1 and 10 battles) and <c>completed_trials</c> (terrain trial badges).
    /// Formats 1–14 load with empty counts and no completed trials.
    /// Version 16 (cuisine.md#6): root <c>discovered_recipes</c> — signature recipe ids the player has cooked at least once;
    /// formats 1–15 load with none.
    /// Version 17 (lobby-meta.md#進度保存): root story milestone flags (<c>food_quest_done</c>,
    /// <c>migratory_return_done</c>, <c>rival_quest_done</c>, <c>ng_plus_unlocked</c>) and <c>active_checkpoint</c>
    /// (overworld auto-save or random-planet checkpoint); formats 1–16 load with false flags and null checkpoint.
    /// Version 18 (crafting.md#製造擴充, lobby-meta.md#進度保存): root <c>gold</c> (currency), NG+ cosmetic
    /// overrides (<c>cosmetic_character_id</c>, <c>cosmetic_outfit_character_id</c>, <c>cosmetic_accessory_character_id</c>),
    /// and <c>cosmetic_favorites</c>; formats 1–17 load with 0 gold and empty cosmetic overrides/favorites.
    /// Version 19 (creature-ecology.md#晝夜活動性): creature entries add <c>diel</c> (DielActivity + 1; 0 = not drawn);
    /// formats 1–18 load with Diel null until drawn once per individual by the ecology migration.
    /// Version 20 (crafting.md#穿戴與數值): player-only 7-slot equipment (adds <c>head</c> and <c>hands</c>);
    /// formats 7–19 return any creature-equipped items (<c>owner != 0</c>) back to <c>craft_stock</c> with their look.
    /// Version 21 (creature-eggs.md, Q-M8): egg entries add <c>species_id</c>, fixed when the egg is acquired; formats
    /// 6–20 load eggs with SpeciesId null until drawn once at hatch (<c>IncubatingEgg.DrawLegacySpecies</c>).
    /// Version 22 (planet-world.md#自然生物): creature entries add <c>look_size</c> (‰; 0 = not drawn), <c>look_shade</c>
    /// (‰) and <c>look_marks</c> (InjuryMarks) — cosmetic only, no HP penalty is stored (a capture heals). Formats 1–21
    /// load with Look null until drawn once per individual by the look migration.
    /// Version 23 (lobby-meta.md#神獸劇情): adds story progression flags (<c>weapon_quest_done</c>,
    /// <c>armor_quest_done</c>, <c>cradle_friend_duel_done</c>, <c>defeated_gatekeepers</c>, <c>completed_story_events</c>)
    /// and mythic storyline state (<c>first_loop_polar_mythic</c>, <c>captured_mythics</c>, <c>roaming_mythics</c>);
    /// formats 1–22 load with empty/false defaults.
    /// Version 24 (creatures.md#個體詞綴): creature entries add optional <c>affix</c> (1 slot: category/tier/floor_element/effects),
    /// and egg entries add <c>affix_tier</c> (1..3); formats 1–23 load creatures with Affix null and eggs with AffixTier 1.
    /// Version 25 (ui.md, field-utility-side-quests.md): adds <c>tracked_quest_id</c> (pinned navigation target, or empty
    /// for automatic main-story tracking) and <c>completed_side_quests</c> (completed field-utility side quest ids);
    /// formats 1–24 load with empty defaults.
    /// Version 26 (ui.md, lobby-meta.md): adds OS-style Creature Box directory hierarchy (<c>box_next_folder_id</c>,
    /// <c>box_folders</c>, <c>box_assignments</c>); formats 1–25 load with empty folders (all creatures in root 0).
    /// Version 27 (lobby-meta.md#星球家園系統): adds NG+ Planet Homestead slots (<c>homestead_next_id</c>,
    /// <c>homesteads</c> with guardian boss, stationed jobs, free-coordinate sandbox items, and pending production);
    /// formats 1–26 load with empty homesteads.
    /// Version 28 (combat.md#角色追隨者與雙打, P2-24): adds active character follower configuration
    /// (<c>follower_character_id</c>, <c>follower_loadout_mode</c>, <c>follower_custom_creature_id</c>,
    /// <c>follower_custom_equipment</c>); formats 1–27 load with <see cref="CharacterFollowerConfig.Empty"/>.
    /// Version 29 (crafting.md#製造擴充, D0-U4): equipment entries add independent <c>enchants</c> slots
    /// (legacy <c>durability</c>/<c>max_durability</c> fields are normalized to full on load; GD-01 removed durability wear).
    /// Version 30 (cuisine.md, GD-05): root <c>food_pantry</c> (persistent ingredients &amp; processed goods) and
    /// <c>bento_box</c> (persistent prepared food servings, capped at <see cref="FoodPantryRules.MaxBentoCarryCount"/>);
    /// formats 1–29 load with empty pantry and bento box.
    /// Version 31 (lobby-meta.md, GD-06): root <c>visited_mother_settlements</c> (unlocks early settlement-to-settlement
    /// fast travel at Settlement #2), <c>map_pins</c>, <c>next_map_pin_id</c>, and <c>tracked_map_pin_id</c>
    /// (persistent custom pins for the M-key spherical world map, up to <see cref="MaxMapPins"/> per planet);
    /// formats 1–30 load with visited settlements derived from <c>defeated_gatekeepers</c> and empty pins.
    /// Version 32 (crafting.md, GD-05 / beginner-quest.md, GD-08): root <c>pending_enchant_offer</c> (persists an unresolved
    /// 3-choice enchant offer across UI close/reload without losing the consumed medium or allowing rerolls); formats 1–31
    /// load with no pending offer and remap legacy Cradle checkpoint <c>beginner_quest_phase</c> 3→4 / 4→5.
    /// Pre: main thread. Side effects: instance methods mutate this object only; Load/Write do file I/O.
    /// Post: maintains type invariants across operations as documented per member.
    /// </remarks>
    public sealed class LobbySave
    {
        /// <summary>Current save format version.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int FormatVersion = 32;

        /// <summary>Maximum number of custom world-map pins persisted per planet.</summary>
        /// <remarks>Pre: none. Post: constant 12. Side effects: none.</remarks>
        public const int MaxMapPins = 12;

        /// <summary>Persistent custom pin placed on the M-key spherical world map.</summary>
        /// <remarks>Pre: valid planetId, finite non-zero direction, kind in 0..3. Post: immutable record with unit direction. Side effects: none.</remarks>
        public readonly struct MapPinSaveEntry
        {
            /// <summary>Constructs a saved map pin entry.</summary>
            /// <remarks>Pre: pinId &gt;= 1; planetId non-empty; direction finite non-zero; kind in 0..3. Post: fields assigned with normalized direction. Side effects: none.</remarks>
            public MapPinSaveEntry(int pinId, string planetId, string label, float dirX, float dirY, float dirZ, int kind)
            {
                Contract.Requires(pinId >= 1, "pinId must be >= 1");
                Contract.Requires(!string.IsNullOrEmpty(planetId), "planetId must be non-empty");
                Contract.Requires(kind >= 0 && kind <= 3, "kind must be in 0..3");
                float lenSq = dirX * dirX + dirY * dirY + dirZ * dirZ;
                Contract.Requires(!float.IsNaN(lenSq) && !float.IsInfinity(lenSq) && lenSq > 1e-8f,
                    "direction must be finite and non-zero");
                float inv = 1f / (float)Math.Sqrt(lenSq);
                PinId = pinId;
                PlanetId = planetId;
                Label = label ?? string.Empty;
                DirX = dirX * inv;
                DirY = dirY * inv;
                DirZ = dirZ * inv;
                Kind = kind;
            }

            /// <summary>Unique positive pin identifier.</summary>
            /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
            public int PinId { get; }

            /// <summary>Host planet identifier (e.g. <c>mother_planet</c>, <c>cradle_planet</c>).</summary>
            /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
            public string PlanetId { get; }

            /// <summary>Display label.</summary>
            /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
            public string Label { get; }

            /// <summary>Normalized sphere direction X.</summary>
            /// <remarks>Pre: none. Post: finite in [-1, 1]. Side effects: none.</remarks>
            public float DirX { get; }

            /// <summary>Normalized sphere direction Y.</summary>
            /// <remarks>Pre: none. Post: finite in [-1, 1]. Side effects: none.</remarks>
            public float DirY { get; }

            /// <summary>Normalized sphere direction Z.</summary>
            /// <remarks>Pre: none. Post: finite in [-1, 1]. Side effects: none.</remarks>
            public float DirZ { get; }

            /// <summary>Pin category code (0..3).</summary>
            /// <remarks>Pre: none. Post: in 0..3. Side effects: none.</remarks>
            public int Kind { get; }
        }

        /// <summary>Maximum number of cosmetic favorite presets.</summary>
        /// <remarks>Pre: none. Post: constant 8. Side effects: none.</remarks>
        public const int MaxCosmeticFavorites = 8;

        /// <summary>Immutable cosmetic-only favorite preset (純外觀我的最愛).</summary>
        /// <remarks>REQ: docs/design/gear-looks.md#外觀與數值. Pre: name non-empty. Post: immutable fields. Side effects: none.</remarks>
        public sealed class CosmeticFavoritePreset
        {
            /// <summary>Display name of the favorite preset.</summary>
            /// <remarks>Pre: none. Post: non-empty string. Side effects: none.</remarks>
            public string Name { get; }

            /// <summary>Selected character appearance id (empty = default CharacterId).</summary>
            /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
            public string CharacterId { get; }

            /// <summary>Selected outfit source character id (empty = follow CharacterId).</summary>
            /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
            public string OutfitCharacterId { get; }

            /// <summary>Selected accessory source character id (empty = follow CharacterId).</summary>
            /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
            public string AccessoryCharacterId { get; }

            /// <summary>Optional upper fashion item id.</summary>
            /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
            public string UpperFashionId { get; }

            /// <summary>Optional upper fashion dye id.</summary>
            /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
            public string UpperDyeId { get; }

            /// <summary>Optional lower fashion item id.</summary>
            /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
            public string LowerFashionId { get; }

            /// <summary>Optional lower fashion dye id.</summary>
            /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
            public string LowerDyeId { get; }

            /// <summary>Creates a cosmetic favorite preset.</summary>
            /// <remarks>Pre: !string.IsNullOrWhiteSpace(name). Post: fields initialized. Side effects: none.</remarks>
            public CosmeticFavoritePreset(string name, string characterId, string outfitCharacterId,
                string accessoryCharacterId, string upperFashionId = "", string upperDyeId = "",
                string lowerFashionId = "", string lowerDyeId = "")
            {
                Contract.Requires(!string.IsNullOrWhiteSpace(name), "favorite name is required");
                Name = name.Trim();
                CharacterId = characterId ?? string.Empty;
                OutfitCharacterId = outfitCharacterId ?? string.Empty;
                AccessoryCharacterId = accessoryCharacterId ?? string.Empty;
                UpperFashionId = upperFashionId ?? string.Empty;
                UpperDyeId = upperDyeId ?? string.Empty;
                LowerFashionId = lowerFashionId ?? string.Empty;
                LowerDyeId = lowerDyeId ?? string.Empty;
            }
        }

        /// <summary>Persistent state of one roaming mythic beast (Gold/Silver-style HP &amp; status persistence).</summary>
        /// <remarks>
        /// REQ: docs/design/lobby-meta.md#神獸劇情.
        /// Pre: constructed with valid ids, non-negative region, and HpPermille in 1..1000.
        /// Post: immutable snapshot value. Side effects: none.
        /// </remarks>
        public readonly struct RoamingMythicSaveEntry
        {
            /// <summary>Canonical mythic beast identifier (e.g. wind, fire, mountain, forest).</summary>
            /// <remarks>Pre: none. Post: valid snake_case id. Side effects: none.</remarks>
            public string Id { get; }

            /// <summary>Planet identifier where this roamer currently resides (<c>mother_planet</c> or <c>cradle_moon</c>).</summary>
            /// <remarks>Pre: none. Post: valid snake_case id. Side effects: none.</remarks>
            public string PlanetId { get; }

            /// <summary>Zero-based region index on <see cref="PlanetId"/>.</summary>
            /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
            public int RegionIndex { get; }

            /// <summary>Remaining HP in permille (1..1000).</summary>
            /// <remarks>Pre: none. Post: 1..1000. Side effects: none.</remarks>
            public int HpPermille { get; }

            /// <summary>Persistent status ailment id, or empty string when healthy.</summary>
            /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
            public string StatusAilmentId { get; }

            /// <summary>Creates a roaming mythic save entry.</summary>
            /// <remarks>
            /// Pre: id and planetId valid snake_case ids; regionIndex &gt;= 0; hpPermille in 1..1000;
            ///      statusAilmentId null/empty or valid snake_case id.
            /// Post: properties assigned. Side effects: none.
            /// </remarks>
            public RoamingMythicSaveEntry(
                string id,
                string planetId,
                int regionIndex,
                int hpPermille,
                string statusAilmentId)
            {
                Contract.Requires(CraftInventory.ValidId(id), "id must be a valid snake_case id");
                Contract.Requires(CraftInventory.ValidId(planetId), "planetId must be a valid snake_case id");
                Contract.Requires(regionIndex >= 0, "regionIndex must be >= 0");
                Contract.Requires(hpPermille >= 1 && hpPermille <= 1000, "hpPermille must be in 1..1000");
                Contract.Requires(string.IsNullOrEmpty(statusAilmentId) || CraftInventory.ValidId(statusAilmentId),
                    "statusAilmentId must be empty or valid snake_case id");
                Id = id;
                PlanetId = planetId;
                RegionIndex = regionIndex;
                HpPermille = hpPermille;
                StatusAilmentId = statusAilmentId ?? string.Empty;
            }
        }

        /// <summary>Cumulative battles against one trainer profession required for <see cref="CodexLevel.Complete"/>.</summary>
        /// <remarks>REQ: docs/design/trainer-battles.md#職業圖鑑. Pre: none. Post: constant 10. Side effects: none.</remarks>
        public const int ProfessionCompleteBattles = 10;

        /// <summary>Number of favourite-loadout slots.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int MaxPresets = 5;

        private readonly LoadoutPreset[] _presets = new LoadoutPreset[MaxPresets];

        /// <summary>Persistent encyclopedia knowledge, including known subjects no longer owned.</summary>
        /// <remarks>Pre: main thread. Post: same instance for this save's lifetime. Side effects: mutating it changes this save.</remarks>
        public CodexProgress Codex { get; } = new CodexProgress();

        /// <summary>Party size cap (creatures.md#隊伍規則: 6 主力).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int MaxParty = 6;

        private readonly List<OwnedCreature> _owned = new List<OwnedCreature>();
        private readonly List<int> _party = new List<int>();
        private readonly List<PartnerPair> _partners = new List<PartnerPair>();
        private readonly List<IncubatingEgg> _eggs = new List<IncubatingEgg>();
        private int _nextInstanceId = 1;
        private readonly MaterialInventory _materials = new MaterialInventory();
        private readonly CraftInventory _craftStock = new CraftInventory();
        private readonly Dictionary<string, int> _foodPantry = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _bentoBox = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly EquipmentLoadout _equipment = new EquipmentLoadout();
        private readonly Dictionary<string, int> _trainerBattles = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly HashSet<string> _completedTrials = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _discoveredRecipes = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<int> _defeatedGatekeepers = new HashSet<int>();
        private readonly HashSet<int> _visitedMotherSettlements = new HashSet<int>();
        private readonly List<MapPinSaveEntry> _mapPins = new List<MapPinSaveEntry>();
        private int _nextMapPinId = 1;
        private int _trackedMapPinId;
        private readonly HashSet<string> _completedStoryEvents = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _capturedMythics = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<RoamingMythicSaveEntry> _roamingMythics = new List<RoamingMythicSaveEntry>();
        private readonly HashSet<string> _completedSideQuests = new HashSet<string>(StringComparer.Ordinal);
        private readonly CreatureBoxDirectory _creatureBox = new CreatureBoxDirectory();
        private EnchantOffer? _pendingEnchantOffer;
        private int _nextHomesteadId = 1;
        private readonly List<HomesteadPlanet> _homesteads = new List<HomesteadPlanet>();

        /// <summary>Persistent unresolved 3-choice enchant offer whose medium was already consumed (v32+, GD-05).</summary>
        /// <remarks>Pre: none. Post: null when no offer is pending. Side effects: none.</remarks>
        public EnchantOffer? PendingEnchantOffer => _pendingEnchantOffer;

        /// <summary>Stores a pending 3-choice enchant offer on this save (v32+, GD-05).</summary>
        /// <remarks>Pre: offer.Candidates != null &amp;&amp; offer.Candidates.Count == CraftingExpansionRules.EnchantChoiceCount. Post: PendingEnchantOffer equals offer. Side effects: mutates this save.</remarks>
        public void SetPendingEnchantOffer(EnchantOffer offer)
        {
            Contract.Requires(offer.Candidates != null && offer.Candidates.Count == CraftingExpansionRules.EnchantChoiceCount,
                "offer must have EnchantChoiceCount candidates");
            _pendingEnchantOffer = offer;
        }

        /// <summary>Clears any pending 3-choice enchant offer (v32+, GD-05).</summary>
        /// <remarks>Pre: none. Post: PendingEnchantOffer == null. Side effects: mutates this save.</remarks>
        public void ClearPendingEnchantOffer()
        {
            _pendingEnchantOffer = null;
        }

        /// <summary>OS-style folder directory organizing owned creatures (v26+).</summary>
        /// <remarks>Pre: main thread. Post: same instance for this save's lifetime. Side effects: mutating it changes this save.</remarks>
        public CreatureBoxDirectory CreatureBox => _creatureBox;

        /// <summary>Claimed NG+ Homestead planets (0..HomesteadPlanet.MaxHomesteadSlots).</summary>
        /// <remarks>REQ: docs/design/lobby-meta.md#星球家園系統. Pre: none. Post: read-only list. Side effects: none.</remarks>
        public IReadOnlyList<HomesteadPlanet> Homesteads => _homesteads;

        /// <summary>True when NG+ story progression has unlocked the 2nd Homestead slot.</summary>
        /// <remarks>Pre: none. Post: boolean state. Side effects: none.</remarks>
        public bool HomesteadSlot2Unlocked => _completedStoryEvents.Contains(HomesteadPlanet.Slot2StoryEventId);

        /// <summary>True when NG+ story progression has unlocked the 3rd Homestead slot.</summary>
        /// <remarks>Pre: none. Post: boolean state. Side effects: none.</remarks>
        public bool HomesteadSlot3Unlocked => _completedStoryEvents.Contains(HomesteadPlanet.Slot3StoryEventId);

        /// <summary>Number of Homestead slots currently unlocked (0 before NG+, 1..3 during NG+).</summary>
        /// <remarks>Pre: none. Post: 0 when !NgPlusUnlocked, else 1..3. Side effects: none.</remarks>
        public int UnlockedHomesteadSlotCount()
        {
            if (!NgPlusUnlocked)
            {
                return 0;
            }

            int slots = 1;
            if (HomesteadSlot2Unlocked) slots++;
            if (HomesteadSlot3Unlocked) slots++;
            return Math.Min(HomesteadPlanet.MaxHomesteadSlots, slots);
        }

        /// <summary>Unlocks or locks NG+ Homestead slot <paramref name="slotNumber"/> (2 or 3).</summary>
        /// <remarks>
        /// Pre: slotNumber is 2 or 3.
        /// Post: corresponding story event flag matches <paramref name="unlocked"/>.
        /// Side effects: mutates CompletedStoryEvents.
        /// </remarks>
        public void SetHomesteadSlotUnlocked(int slotNumber, bool unlocked)
        {
            Contract.Requires(slotNumber == 2 || slotNumber == 3, "slotNumber must be 2 or 3");
            string eventId = slotNumber == 2
                ? HomesteadPlanet.Slot2StoryEventId
                : HomesteadPlanet.Slot3StoryEventId;
            if (unlocked)
            {
                _completedStoryEvents.Add(eventId);
            }
            else
            {
                _completedStoryEvents.Remove(eventId);
            }
        }

        /// <summary>Returns the Homestead with <paramref name="homesteadId"/>, or null if absent.</summary>
        /// <remarks>Pre: homesteadId >= 1. Post: matching HomesteadPlanet or null. Side effects: none.</remarks>
        public HomesteadPlanet FindHomestead(int homesteadId)
        {
            Contract.Requires(homesteadId >= 1, "homesteadId must be >= 1");
            for (int i = 0; i < _homesteads.Count; i++)
            {
                if (_homesteads[i].HomesteadId == homesteadId)
                {
                    return _homesteads[i];
                }
            }
            return null;
        }

        /// <summary>Returns the Homestead matching (<paramref name="seed"/>, <paramref name="planetTypeId"/>), or null.</summary>
        /// <remarks>Pre: planetTypeId non-empty. Post: matching HomesteadPlanet or null. Side effects: none.</remarks>
        public HomesteadPlanet FindHomesteadByPlanet(ulong seed, string planetTypeId)
        {
            Contract.Requires(!string.IsNullOrEmpty(planetTypeId), "planetTypeId must be non-empty");
            for (int i = 0; i < _homesteads.Count; i++)
            {
                if (_homesteads[i].Seed == seed &&
                    string.Equals(_homesteads[i].PlanetTypeId, planetTypeId, StringComparison.Ordinal))
                {
                    return _homesteads[i];
                }
            }
            return null;
        }

        /// <summary>Returns the HomesteadId where <paramref name="creatureInstanceId"/> is currently stationed, or 0 if none.</summary>
        /// <remarks>Pre: creatureInstanceId >= 1. Post: 0 or valid HomesteadId. Side effects: none.</remarks>
        public int FindHomesteadIdOfCreature(int creatureInstanceId)
        {
            Contract.Requires(creatureInstanceId >= 1, "creatureInstanceId must be >= 1");
            for (int i = 0; i < _homesteads.Count; i++)
            {
                IReadOnlyList<HomesteadAssignment> assignments = _homesteads[i].Assignments;
                for (int j = 0; j < assignments.Count; j++)
                {
                    if (assignments[j].CreatureInstanceId == creatureInstanceId)
                    {
                        return _homesteads[i].HomesteadId;
                    }
                }
            }
            return 0;
        }

        /// <summary>
        /// Establishes a new NG+ Homestead planet upon capturing its BOSS, automatically stationing
        /// <paramref name="guardianBossInstanceId"/> on the planet so wild creatures stay peaceful.
        /// </summary>
        /// <remarks>
        /// REQ: docs/design/lobby-meta.md#星球家園系統.
        /// Pre: NgPlusUnlocked is true; Homesteads.Count &lt; UnlockedHomesteadSlotCount();
        ///      FindHomesteadByPlanet(seed, planetTypeId) == null; guardianBossInstanceId owned and not sole party member.
        /// Post: created HomesteadPlanet added to Homesteads with IsGuardianPresent == true; guardian removed from party/partners/other homesteads.
        /// Side effects: mutates Homesteads, Party, Partners, and NextHomesteadId.
        /// </remarks>
        public HomesteadPlanet CreateHomestead(
            string displayName,
            ulong seed,
            string planetTypeId,
            PlanetSize size,
            CreatureStage bossStage,
            Element mainElement,
            int guardianBossInstanceId)
        {
            Contract.Requires(NgPlusUnlocked, "NG+ must be unlocked before claiming a homestead");
            Contract.Requires(_homesteads.Count < UnlockedHomesteadSlotCount(), "no unlocked homestead slots available");
            Contract.Requires(_nextHomesteadId < int.MaxValue, "homestead ids exhausted");
            Contract.Requires(!string.IsNullOrWhiteSpace(displayName), "displayName must be non-empty");
            Contract.Requires(seed > 0UL, "seed must be > 0");
            Contract.Requires(CraftInventory.ValidId(planetTypeId), "planetTypeId must be valid snake_case id");
            Contract.Requires(FindHomesteadByPlanet(seed, planetTypeId) == null, "planet is already a homestead");
            Contract.Requires(_owned.Exists(o => o.InstanceId == guardianBossInstanceId), "guardian boss must be owned");
            Contract.Requires(!(_party.Count == 1 && _party[0] == guardianBossInstanceId),
                "cannot station the sole remaining party member");

            RemoveCreatureFromActiveLoadoutAndHomesteads(guardianBossInstanceId);

            var homestead = new HomesteadPlanet(
                _nextHomesteadId,
                displayName,
                seed,
                planetTypeId,
                size,
                bossStage,
                mainElement,
                guardianBossInstanceId);
            _nextHomesteadId++;
            homestead.AssignCreature(guardianBossInstanceId, HomesteadJob.Idle);
            _homesteads.Add(homestead);
            return homestead;
        }

        /// <summary>Liberates a claimed Homestead planet so its slot becomes free for a new planet.</summary>
        /// <remarks>
        /// Pre: homesteadId >= 1.
        /// Post: returns true iff removed; all stationed creatures remain safely owned in the Creature Box.
        /// Side effects: mutates Homesteads.
        /// </remarks>
        public bool LiberateHomestead(int homesteadId)
        {
            Contract.Requires(homesteadId >= 1, "homesteadId must be >= 1");
            for (int i = 0; i < _homesteads.Count; i++)
            {
                if (_homesteads[i].HomesteadId == homesteadId)
                {
                    _homesteads.RemoveAt(i);
                    return true;
                }
            }
            return false;
        }

        /// <summary>Stations an owned creature on <paramref name="homesteadId"/> with <paramref name="job"/>.</summary>
        /// <remarks>
        /// Pre: homestead exists; creature owned; creature is not the sole remaining party member;
        ///      if newly stationed here, Assignments.Count &lt; MaxStationedCreatures.
        /// Post: creature is removed from party, partners, and any other homestead, and assigned here.
        /// Side effects: mutates Homesteads, Party, and Partners.
        /// </remarks>
        public void AssignCreatureToHomestead(int homesteadId, int creatureInstanceId, HomesteadJob job)
        {
            HomesteadPlanet target = FindHomestead(homesteadId);
            Contract.Requires(target != null, "homestead not found");
            Contract.Requires(_owned.Exists(o => o.InstanceId == creatureInstanceId), "creature must be owned");
            Contract.Requires(Enum.IsDefined(typeof(HomesteadJob), job), "job must be defined");
            Contract.Requires(!(_party.Count == 1 && _party[0] == creatureInstanceId),
                "cannot station the sole remaining party member");

            int currentHomesteadId = FindHomesteadIdOfCreature(creatureInstanceId);
            if (currentHomesteadId == homesteadId)
            {
                target.AssignCreature(creatureInstanceId, job);
                return;
            }

            Contract.Requires(target.Assignments.Count < HomesteadPlanet.MaxStationedCreatures,
                "homestead creature capacity reached");
            RemoveCreatureFromActiveLoadoutAndHomesteads(creatureInstanceId);
            target.AssignCreature(creatureInstanceId, job);
        }

        /// <summary>Recalls <paramref name="creatureInstanceId"/> from whichever Homestead currently stations it.</summary>
        /// <remarks>Pre: creatureInstanceId >= 1. Post: returns true iff recalled. Side effects: mutates Homesteads.</remarks>
        public bool UnassignCreatureFromHomestead(int creatureInstanceId)
        {
            Contract.Requires(creatureInstanceId >= 1, "creatureInstanceId must be >= 1");
            for (int i = 0; i < _homesteads.Count; i++)
            {
                if (_homesteads[i].UnassignCreature(creatureInstanceId))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Places a sandbox building or everyday object at spherical coordinates on <paramref name="homesteadId"/>.</summary>
        /// <remarks>
        /// Pre: homestead exists; capacity not exceeded; valid placement args.
        /// Post: returns newly created <see cref="HomesteadPlacedItem"/>.
        /// Side effects: mutates target Homestead PlacedItems.
        /// </remarks>
        public HomesteadPlacedItem PlaceHomesteadItem(
            int homesteadId,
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
            HomesteadPlanet target = FindHomestead(homesteadId);
            Contract.Requires(target != null, "homestead not found");
            return target.AddPlacedItem(kind, catalogId, archRegion, archEra, dirX, dirY, dirZ, yawDeg, initialProgressPpm);
        }

        /// <summary>Advances construction progress on a placed blueprint by <paramref name="deltaPpm"/>.</summary>
        /// <remarks>
        /// Pre: homesteadId >= 1; placementId >= 1; deltaPpm >= 0.
        /// Post: returns true iff homestead and item exist and progress was updated (clamped to FullBuildProgressPpm).
        /// Side effects: mutates target Homestead PlacedItems.
        /// </remarks>
        public bool AdvanceHomesteadItemProgress(int homesteadId, int placementId, int deltaPpm)
        {
            Contract.Requires(deltaPpm >= 0, "deltaPpm must be >= 0");
            HomesteadPlanet target = FindHomestead(homesteadId);
            if (target == null)
            {
                return false;
            }

            for (int i = 0; i < target.PlacedItems.Count; i++)
            {
                if (target.PlacedItems[i].PlacementId == placementId)
                {
                    long next = Math.Min((long)HomesteadPlacedItem.FullBuildProgressPpm,
                        (long)target.PlacedItems[i].BuildProgressPpm + deltaPpm);
                    return target.SetPlacedItemProgress(placementId, (int)next);
                }
            }

            return false;
        }

        /// <summary>Removes placed item <paramref name="placementId"/> from <paramref name="homesteadId"/>.</summary>
        /// <remarks>Pre: homesteadId >= 1; placementId >= 1. Post: returns true iff found and removed. Side effects: mutates target Homestead.</remarks>
        public bool RemoveHomesteadItem(int homesteadId, int placementId)
        {
            HomesteadPlanet target = FindHomestead(homesteadId);
            return target != null && target.RemovePlacedItem(placementId);
        }

        /// <summary>Adds produced materials and crafting items to <paramref name="homesteadId"/>'s unclaimed buffer.</summary>
        /// <remarks>
        /// Pre: homestead exists; stacks non-null when provided.
        /// Post: materials and craft items aggregated into PendingMaterials / PendingCraftItems.
        /// Side effects: mutates target Homestead.
        /// </remarks>
        public void AddHomesteadPendingProduction(
            int homesteadId,
            IReadOnlyList<MaterialStack> materials,
            IReadOnlyList<CraftStack> craftItems)
        {
            HomesteadPlanet target = FindHomestead(homesteadId);
            Contract.Requires(target != null, "homestead not found");
            if (materials != null)
            {
                for (int i = 0; i < materials.Count; i++)
                {
                    target.AddPendingMaterial(materials[i].Key, materials[i].Qty);
                }
            }

            if (craftItems != null)
            {
                for (int i = 0; i < craftItems.Count; i++)
                {
                    target.AddPendingCraftItem(craftItems[i].Id, craftItems[i].Quantity);
                }
            }
        }

        /// <summary>Claims all pending materials and craft items from <paramref name="homesteadId"/> atomically.</summary>
        /// <remarks>
        /// Pre: homestead exists.
        /// Post: returns true and clears pending buffer on success; returns false with <paramref name="overflowMaterial"/>
        ///       set if material stock would overflow (nothing mutated).
        /// Side effects: mutates Materials, CraftStock, and target Homestead pending buffer on true.
        /// </remarks>
        public bool ClaimHomesteadProduction(int homesteadId, out MaterialKey overflowMaterial)
        {
            HomesteadPlanet target = FindHomestead(homesteadId);
            Contract.Requires(target != null, "homestead not found");
            overflowMaterial = default;

            if (target.PendingMaterials.Count > 0 && WouldOverflow(target.PendingMaterials, out overflowMaterial))
            {
                return false;
            }

            if (target.PendingCraftItems.Count > 0)
            {
                var probe = new CraftInventory();
                probe.CopyFrom(_craftStock);
                if (!probe.TryExchange(Array.Empty<CraftStack>(), target.PendingCraftItems))
                {
                    return false;
                }
            }

            if (target.PendingMaterials.Count > 0)
            {
                AddMaterials(target.PendingMaterials);
            }

            if (target.PendingCraftItems.Count > 0)
            {
                _craftStock.TryExchange(Array.Empty<CraftStack>(), target.PendingCraftItems);
            }

            target.ClearPendingProduction();
            return true;
        }

        private void RemoveCreatureFromActiveLoadoutAndHomesteads(int creatureInstanceId)
        {
            _party.Remove(creatureInstanceId);
            _partners.RemoveAll(p => p.MainInstanceId == creatureInstanceId || p.SubInstanceId == creatureInstanceId);
            UnassignCreatureFromHomestead(creatureInstanceId);
        }

        /// <summary>True when signature recipe <paramref name="recipeId"/> has been cooked in some run.</summary>
        /// <remarks>REQ: docs/design/cuisine.md#6. Pre: recipeId non-empty. Post: discovery state. Side effects: none.</remarks>
        public bool IsRecipeDiscovered(string recipeId)
        {
            Contract.Requires(!string.IsNullOrEmpty(recipeId), "recipeId must be non-empty");
            return _discoveredRecipes.Contains(recipeId);
        }

        /// <summary>Sorted snapshot of discovered signature recipe ids.</summary>
        /// <remarks>Pre: none. Post: sorted ordinal list. Side effects: allocates.</remarks>
        public IReadOnlyList<string> DiscoveredRecipesSnapshot()
        {
            if (_discoveredRecipes.Count == 0)
            {
                return Array.Empty<string>();
            }

            var list = new List<string>(_discoveredRecipes);
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        /// <summary>Records that signature recipe <paramref name="recipeId"/> has been cooked.</summary>
        /// <remarks>Pre: recipeId valid snake_case id. Post: IsRecipeDiscovered(recipeId); returns true iff newly discovered. Side effects: mutates the discovered set.</remarks>
        public bool RecordRecipeDiscovered(string recipeId)
        {
            Contract.Requires(CraftInventory.ValidId(recipeId), "recipeId must be valid snake_case id");
            return _discoveredRecipes.Add(recipeId);
        }

        /// <summary>Cumulative battle count recorded for <paramref name="professionId"/> (0 if never battled).</summary>
        /// <remarks>Pre: professionId non-empty. Post: &gt;= 0. Side effects: none.</remarks>
        public int TrainerBattleCountOf(string professionId)
        {
            Contract.Requires(!string.IsNullOrEmpty(professionId), "professionId must be non-empty");
            return _trainerBattles.TryGetValue(professionId, out int count) ? count : 0;
        }

        /// <summary>Sorted snapshot of all trainer professions with at least one recorded battle.</summary>
        /// <remarks>Pre: none. Post: sorted by ProfessionId ordinal. Side effects: allocates.</remarks>
        public IReadOnlyList<TrainerBattleCount> TrainerBattlesSnapshot()
        {
            if (_trainerBattles.Count == 0)
            {
                return Array.Empty<TrainerBattleCount>();
            }

            var keys = new List<string>(_trainerBattles.Keys);
            keys.Sort(StringComparer.Ordinal);
            var list = new List<TrainerBattleCount>(keys.Count);
            foreach (string key in keys)
            {
                list.Add(new TrainerBattleCount(key, _trainerBattles[key]));
            }

            return list;
        }

        /// <summary>
        /// Adds <paramref name="delta"/> completed battles against <paramref name="professionId"/> and advances the
        /// corresponding <see cref="CodexKind.Character"/> entry (Basic at 1, Complete at <see cref="ProfessionCompleteBattles"/>).
        /// </summary>
        /// <remarks>
        /// REQ: docs/design/trainer-battles.md#職業圖鑑.
        /// Pre: professionId valid snake_case id; delta &gt;= 1.
        /// Post: TrainerBattleCountOf(professionId) increased by delta (saturating at int.MaxValue); Codex updated.
        /// Side effects: mutates trainer battle counts and Codex.
        /// </remarks>
        public void AddTrainerBattles(string professionId, int delta)
        {
            Contract.Requires(CraftInventory.ValidId(professionId), "professionId must be valid snake_case id");
            Contract.Requires(delta >= 1, "delta must be >= 1");

            _trainerBattles.TryGetValue(professionId, out int existing);
            long sum = (long)existing + delta;
            int total = sum >= int.MaxValue ? int.MaxValue : (int)sum;
            _trainerBattles[professionId] = total;

            Codex.Record(CodexEvent.Dialogue, professionId);
            if (total >= ProfessionCompleteBattles)
            {
                Codex.Record(CodexEvent.CharacterQuest, professionId);
            }
        }

        /// <summary>True when the terrain trial badge for <paramref name="terrainId"/> has been earned.</summary>
        /// <remarks>Pre: terrainId non-empty. Post: boolean badge state. Side effects: none.</remarks>
        public bool HasTrialBadge(string terrainId)
        {
            Contract.Requires(!string.IsNullOrEmpty(terrainId), "terrainId must be non-empty");
            return _completedTrials.Contains(terrainId);
        }

        /// <summary>Sorted snapshot of completed terrain trial identifiers.</summary>
        /// <remarks>Pre: none. Post: sorted ordinal list. Side effects: allocates.</remarks>
        public IReadOnlyList<string> CompletedTrialsSnapshot()
        {
            if (_completedTrials.Count == 0)
            {
                return Array.Empty<string>();
            }

            var list = new List<string>(_completedTrials);
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        /// <summary>Records completion of the terrain trial for <paramref name="terrainId"/>.</summary>
        /// <remarks>Pre: terrainId valid snake_case id. Post: HasTrialBadge(terrainId) is true; returns true iff newly earned. Side effects: mutates completed trial set.</remarks>
        public bool RecordTrialCompleted(string terrainId)
        {
            Contract.Requires(CraftInventory.ValidId(terrainId), "terrainId must be valid snake_case id");
            return _completedTrials.Add(terrainId);
        }

        /// <summary>Persistent gathering and crafting inventory, separate from evolution materials and food.</summary>
        /// <remarks>Pre: main thread. Post: same inventory for this save's lifetime. Side effects: mutating it changes this save.</remarks>
        public CraftInventory CraftStock => _craftStock;

        /// <summary>Returns an immutable snapshot of persistent ingredients &amp; processed goods sorted by id.</summary>
        /// <remarks>REQ: docs/design/cuisine.md (GD-05). Pre: none. Post: sorted read-only list. Side effects: allocates result list.</remarks>
        public IReadOnlyList<FoodStack> FoodPantrySnapshot() => SnapshotFoodMap(_foodPantry);

        /// <summary>Returns the stored count of <paramref name="ingredientId"/> in the persistent pantry.</summary>
        /// <remarks>Pre: ingredientId != null. Post: &gt;= 0. Side effects: none.</remarks>
        public int FoodPantryCount(string ingredientId)
        {
            Contract.Requires(ingredientId != null, "ingredientId must not be null");
            return _foodPantry.TryGetValue(ingredientId, out int qty) ? qty : 0;
        }

        /// <summary>Atomically replaces the persistent food pantry.</summary>
        /// <remarks>Pre: stacks != null; unique valid snake_case ids; qty &gt;= 1. Post: pantry matches stacks. Side effects: mutates pantry after validation.</remarks>
        public void ReplaceFoodPantry(IReadOnlyList<FoodStack> stacks)
        {
            Contract.Requires(stacks != null, "stacks must not be null");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < stacks.Count; i++)
            {
                FoodStack s = stacks[i];
                Contract.Requires(CraftInventory.ValidId(s.Id) && s.Quantity >= 1 && seen.Add(s.Id), "invalid or duplicate pantry stack");
            }
            _foodPantry.Clear();
            for (int i = 0; i < stacks.Count; i++)
            {
                _foodPantry[stacks[i].Id] = stacks[i].Quantity;
            }
        }

        /// <summary>Returns an immutable snapshot of the persistent departure bento box sorted by id.</summary>
        /// <remarks>REQ: docs/design/cuisine.md (GD-05). Pre: none. Post: sorted read-only list, total &lt;= MaxBentoCarryCount. Side effects: allocates result list.</remarks>
        public IReadOnlyList<FoodStack> BentoBoxSnapshot() => SnapshotFoodMap(_bentoBox);

        /// <summary>Returns the total number of servings currently packed in the departure bento box.</summary>
        /// <remarks>Pre: none. Post: 0..MaxBentoCarryCount. Side effects: none.</remarks>
        public int BentoBoxTotalCount()
        {
            int sum = 0;
            foreach (int qty in _bentoBox.Values) sum += qty;
            return sum;
        }

        /// <summary>Returns the stored count of <paramref name="foodId"/> in the departure bento box.</summary>
        /// <remarks>Pre: foodId != null. Post: &gt;= 0. Side effects: none.</remarks>
        public int BentoBoxCount(string foodId)
        {
            Contract.Requires(foodId != null, "foodId must not be null");
            return _bentoBox.TryGetValue(foodId, out int qty) ? qty : 0;
        }

        /// <summary>Atomically replaces the departure bento box, enforcing <see cref="FoodPantryRules.MaxBentoCarryCount"/>.</summary>
        /// <remarks>Pre: stacks != null; unique valid snake_case ids; qty &gt;= 1; total &lt;= MaxBentoCarryCount. Post: bento box matches stacks. Side effects: mutates bento box after validation.</remarks>
        public void ReplaceBentoBox(IReadOnlyList<FoodStack> stacks)
        {
            Contract.Requires(stacks != null, "stacks must not be null");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            long total = 0;
            for (int i = 0; i < stacks.Count; i++)
            {
                FoodStack s = stacks[i];
                Contract.Requires(CraftInventory.ValidId(s.Id) && s.Quantity >= 1 && seen.Add(s.Id), "invalid or duplicate bento stack");
                total += s.Quantity;
                Contract.Requires(total <= FoodPantryRules.MaxBentoCarryCount, "bento box exceeds max carry cap");
            }
            _bentoBox.Clear();
            for (int i = 0; i < stacks.Count; i++)
            {
                _bentoBox[stacks[i].Id] = stacks[i].Quantity;
            }
        }

        /// <summary>Adds <paramref name="quantity"/> servings of <paramref name="foodId"/> to the bento box if within cap.</summary>
        /// <remarks>Pre: valid snake_case foodId; quantity &gt;= 1. Post: returns true and adds iff total + quantity &lt;= MaxBentoCarryCount; false leaves bento unchanged. Side effects: mutates bento on true.</remarks>
        public bool TryAddToBentoBox(string foodId, int quantity = 1)
        {
            Contract.Requires(CraftInventory.ValidId(foodId), "foodId must be a valid snake_case id");
            Contract.Requires(quantity >= 1, "quantity must be >= 1");
            if ((long)BentoBoxTotalCount() + quantity > FoodPantryRules.MaxBentoCarryCount)
            {
                return false;
            }
            _bentoBox[foodId] = BentoBoxCount(foodId) + quantity;
            return true;
        }

        /// <summary>Removes <paramref name="quantity"/> servings of <paramref name="foodId"/> from the bento box if held.</summary>
        /// <remarks>Pre: valid snake_case foodId; quantity &gt;= 1. Post: returns true and removes iff count &gt;= quantity; false leaves bento unchanged. Side effects: mutates bento on true.</remarks>
        public bool TryRemoveFromBentoBox(string foodId, int quantity = 1)
        {
            Contract.Requires(CraftInventory.ValidId(foodId), "foodId must be a valid snake_case id");
            Contract.Requires(quantity >= 1, "quantity must be >= 1");
            int held = BentoBoxCount(foodId);
            if (held < quantity)
            {
                return false;
            }
            int remaining = held - quantity;
            if (remaining == 0) _bentoBox.Remove(foodId);
            else _bentoBox[foodId] = remaining;
            return true;
        }

        private static IReadOnlyList<FoodStack> SnapshotFoodMap(Dictionary<string, int> map)
        {
            if (map.Count == 0) return Array.Empty<FoodStack>();
            var list = new List<FoodStack>(map.Count);
            foreach (KeyValuePair<string, int> kv in map)
            {
                list.Add(new FoodStack(kv.Key, kv.Value));
            }
            list.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            return list.AsReadOnly();
        }

        /// <summary>Player and owned-creature equipment; item copies are reserved outside CraftStock.</summary>
        /// <remarks>Pre: main thread; callers validate owner ids against Owned. Post: same instance. Side effects: mutations change this save.</remarks>
        public EquipmentLoadout Equipment => _equipment;

        /// <summary>Planet lobby crafting takes its gear style from: the most recently departed planet, else the cradle planet.</summary>
        /// <remarks>REQ: gear-looks.md#外觀與數值. Pre: none. Post: constructed origin. Side effects: none.</remarks>
        public GearOrigin LastPlanet { get; private set; } = GearOrigin.Cradle;

        /// <summary>Records the planet just departed for.</summary>
        /// <remarks>Pre: origin constructed. Post: LastPlanet == origin. Side effects: mutates this save.</remarks>
        public void SetLastPlanet(GearOrigin origin)
        {
            Contract.Requires(CraftInventory.ValidId(origin.PlanetTypeId), "origin must be constructed");
            LastPlanet = origin;
        }

        /// <summary>Cumulative player XP (level-progression.md#玩家等級).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int PlayerExp { get; private set; }

        /// <summary>Format version the save was read from (FormatVersion for a new save); lower means it was migrated.</summary>
        /// <remarks>Pre: none. Post: 1..FormatVersion. Side effects: none.</remarks>
        public int LoadedFormatVersion { get; private set; } = FormatVersion;

        /// <summary>Starter line chosen in the lobby, or null before the first choice.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public string StarterLine { get; private set; }

        /// <summary>Chosen player character id (P7-02a, beginner-quest.md).</summary>
        /// <remarks>Pre: none. Post: non-null (empty before selection). Side effects: none.</remarks>
        public string CharacterId { get; private set; } = string.Empty;

        /// <summary>Assigned friend character id (next in ring order from CharacterId).</summary>
        /// <remarks>Pre: none. Post: non-null (empty before selection). Side effects: none.</remarks>
        public string FriendId { get; private set; } = string.Empty;

        /// <summary>Active character follower configuration (empty when in single-character 1 vs 1 mode).</summary>
        /// <remarks>REQ: docs/design/combat.md#角色追隨者與雙打. Pre: none. Post: non-null. Side effects: none.</remarks>
        public CharacterFollowerConfig ActiveFollower { get; private set; } = CharacterFollowerConfig.Empty;

        /// <summary>
        /// True once the player has unlocked 2 vs 2 double battles and character followers by completing the friend
        /// character codex (<see cref="FriendId"/> at <see cref="CodexLevel.Complete"/>).
        /// </summary>
        /// <remarks>REQ: docs/design/combat.md#角色追隨者與雙打. Pre: none. Post: pure query. Side effects: none.</remarks>
        public bool IsDoubleBattleUnlocked =>
            !string.IsNullOrEmpty(FriendId) &&
            Codex.Get(CodexKind.Character, FriendId) == CodexLevel.Complete;

        /// <summary>
        /// Returns whether <paramref name="characterId"/> may be assigned as the active character follower.
        /// Requires <see cref="IsDoubleBattleUnlocked"/>, a non-empty id different from <see cref="CharacterId"/>,
        /// and <see cref="CodexLevel.Complete"/> for that character in the codex.
        /// </summary>
        /// <remarks>REQ: docs/design/combat.md#角色追隨者與雙打. Pre: none. Post: pure boolean. Side effects: none.</remarks>
        public bool CanAssignCharacterFollower(string characterId)
        {
            if (!IsDoubleBattleUnlocked || string.IsNullOrWhiteSpace(characterId))
            {
                return false;
            }

            string trimmed = characterId.Trim();
            if (string.Equals(trimmed, CharacterId, StringComparison.Ordinal))
            {
                return false;
            }

            return Codex.Get(CodexKind.Character, trimmed) == CodexLevel.Complete;
        }

        /// <summary>Returns all character IDs currently eligible to be assigned as the active character follower.</summary>
        /// <remarks>
        /// REQ: docs/design/combat.md#角色追隨者與雙打.
        /// Pre: none. Post: empty when !IsDoubleBattleUnlocked; otherwise sorted unique character IDs at Complete
        /// excluding CharacterId. Side effects: allocates result list.
        /// </remarks>
        public IReadOnlyList<string> GetEligibleFollowerCharacterIds()
        {
            if (!IsDoubleBattleUnlocked)
            {
                return Array.Empty<string>();
            }

            IReadOnlyList<CodexRecord> snap = Codex.Snapshot();
            var eligible = new List<string>();
            for (int i = 0; i < snap.Count; i++)
            {
                CodexRecord rec = snap[i];
                if (rec.Kind == CodexKind.Character &&
                    rec.Level == CodexLevel.Complete &&
                    !string.Equals(rec.Id, CharacterId, StringComparison.Ordinal))
                {
                    eligible.Add(rec.Id);
                }
            }

            return eligible;
        }

        /// <summary>
        /// Assigns <paramref name="characterId"/> as the active character follower with the chosen loadout mode.
        /// </summary>
        /// <remarks>
        /// REQ: docs/design/combat.md#角色追隨者與雙打.
        /// Pre: mode defined; customCreatureInstanceId &gt;= 0.
        /// Post: returns true and updates ActiveFollower iff CanAssignCharacterFollower(characterId) and (Native or
        ///       customCreatureInstanceId == 0 or owned); otherwise returns false and leaves state unchanged.
        /// Side effects: updates ActiveFollower on true.
        /// </remarks>
        public bool TrySetCharacterFollower(
            string characterId,
            FollowerLoadoutMode mode,
            int customCreatureInstanceId = 0,
            IReadOnlyList<EquippedItem> customEquipment = null)
        {
            Contract.Requires(Enum.IsDefined(typeof(FollowerLoadoutMode), mode), "mode must be a defined FollowerLoadoutMode");
            Contract.Requires(customCreatureInstanceId >= 0, "customCreatureInstanceId must be >= 0");

            if (!CanAssignCharacterFollower(characterId))
            {
                return false;
            }

            if (mode == FollowerLoadoutMode.Custom && customCreatureInstanceId > 0)
            {
                bool owned = false;
                for (int i = 0; i < _owned.Count; i++)
                {
                    if (_owned[i].InstanceId == customCreatureInstanceId)
                    {
                        owned = true;
                        break;
                    }
                }

                if (!owned)
                {
                    return false;
                }
            }

            ActiveFollower = new CharacterFollowerConfig(characterId, mode, customCreatureInstanceId, customEquipment);
            return true;
        }

        /// <summary>Clears the active character follower, returning to single-character 1 vs 1 mode.</summary>
        /// <remarks>REQ: docs/design/combat.md#角色追隨者與雙打. Pre: none. Post: !ActiveFollower.HasFollower. Side effects: mutates ActiveFollower.</remarks>
        public void ClearCharacterFollower()
        {
            ActiveFollower = CharacterFollowerConfig.Empty;
        }

        /// <summary>Assigned rival character id (second in ring order from CharacterId).</summary>
        /// <remarks>Pre: none. Post: non-null (empty before selection). Side effects: none.</remarks>
        public string RivalId { get; private set; } = string.Empty;

        /// <summary>Rival's starter species id (counters player starter).</summary>
        /// <remarks>Pre: none. Post: non-null (empty before tutorial completion). Side effects: none.</remarks>
        public string RivalStarterId { get; private set; } = string.Empty;

        /// <summary>Friend's starter species id (remaining starter).</summary>
        /// <remarks>Pre: none. Post: non-null (empty before tutorial completion). Side effects: none.</remarks>
        public string FriendStarterId { get; private set; } = string.Empty;

        /// <summary>True once the beginner quest is finished (or migrated from an existing v1..v12 save with creatures).</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool TutorialDone { get; private set; }

        /// <summary>True once Town #2 food quest is completed (unlocks Moon size).</summary>
        /// <remarks>REQ: docs/design/lobby-meta.md#地球大廳. Pre: none. Post: boolean state. Side effects: none.</remarks>
        public bool FoodQuestDone { get; private set; }

        /// <summary>True once Town #4 Migratory Return quest is completed (unlocks Planet size).</summary>
        /// <remarks>REQ: docs/design/lobby-meta.md#地球大廳. Pre: none. Post: boolean state. Side effects: none.</remarks>
        public bool MigratoryReturnDone { get; private set; }

        /// <summary>True once Tribe #8/#9 Rival final battle is completed (completes first loop).</summary>
        /// <remarks>REQ: docs/design/lobby-meta.md#地球大廳. Pre: none. Post: boolean state. Side effects: none.</remarks>
        public bool RivalQuestDone { get; private set; }

        /// <summary>True once CityState #5 weapon crafting main-story line is completed.</summary>
        /// <remarks>REQ: docs/design/lobby-meta.md#地球大廳. Pre: none. Post: boolean state. Side effects: none.</remarks>
        public bool WeaponQuestDone { get; private set; }

        /// <summary>True once Town #6 armor crafting main-story line is completed.</summary>
        /// <remarks>REQ: docs/design/lobby-meta.md#地球大廳. Pre: none. Post: boolean state. Side effects: none.</remarks>
        public bool ArmorQuestDone { get; private set; }

        /// <summary>True once the formal Cradle Moon friend rematch (after Migratory Return) is completed.</summary>
        /// <remarks>REQ: docs/design/lobby-meta.md#地球大廳. Pre: none. Post: boolean state. Side effects: none.</remarks>
        public bool CradleFriendDuelDone { get; private set; }

        /// <summary>Which polar mythic (<c>"thunder"</c> or <c>"shadow"</c>) was claimed in loop 1, or empty string if neither yet.</summary>
        /// <remarks>REQ: docs/design/lobby-meta.md#神獸劇情. Pre: none. Post: empty, "thunder", or "shadow". Side effects: none.</remarks>
        public string FirstLoopPolarMythic { get; private set; } = string.Empty;

        /// <summary>Pinned quest id for navigation, or empty string for automatic main-story tracking.</summary>
        /// <remarks>REQ: docs/design/ui.md. Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string TrackedQuestId { get; private set; } = string.Empty;

        /// <summary>True once New Game+ (二周目) is unlocked after completing the first loop.</summary>
        /// <remarks>REQ: docs/design/lobby-meta.md#進度保存. Pre: none. Post: boolean state. Side effects: none.</remarks>
        public bool NgPlusUnlocked { get; private set; }

        /// <summary>Active overworld auto-save or random-planet checkpoint, or null when none is active.</summary>
        /// <remarks>REQ: docs/design/lobby-meta.md#進度保存. Pre: none. Post: checkpoint or null. Side effects: none.</remarks>
        public RunCheckpointSave ActiveCheckpoint { get; private set; }

        /// <summary>Current gold currency held by the player.</summary>
        /// <remarks>REQ: docs/design/crafting.md#製造擴充. Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int Gold { get; private set; }

        /// <summary>Optional active upper-body fashion item id (pure cosmetic overlay; empty = none).</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string ActiveUpperFashionId { get; private set; } = string.Empty;

        /// <summary>Optional active dye item id for upper-body fashion (empty = undyed).</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string ActiveUpperDyeId { get; private set; } = string.Empty;

        /// <summary>Optional active lower-body fashion item id (pure cosmetic overlay; empty = none).</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string ActiveLowerFashionId { get; private set; } = string.Empty;

        /// <summary>Optional active dye item id for lower-body fashion (empty = undyed).</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string ActiveLowerDyeId { get; private set; } = string.Empty;

        /// <summary>Updates the active pure-cosmetic fashion overlays and dye colors (D0-U4).</summary>
        /// <remarks>Pre: non-empty ids must be valid snake_case ids. Post: dye cleared automatically if its slot has no fashion. Side effects: mutates this save.</remarks>
        public void SetFashionOverlay(string upperFashionId, string upperDyeId, string lowerFashionId, string lowerDyeId)
        {
            string uf = upperFashionId ?? string.Empty;
            string ud = string.IsNullOrEmpty(uf) ? string.Empty : (upperDyeId ?? string.Empty);
            string lf = lowerFashionId ?? string.Empty;
            string ld = string.IsNullOrEmpty(lf) ? string.Empty : (lowerDyeId ?? string.Empty);
            Contract.Requires(uf.Length == 0 || CraftInventory.ValidId(uf), "invalid upperFashionId");
            Contract.Requires(ud.Length == 0 || CraftInventory.ValidId(ud), "invalid upperDyeId");
            Contract.Requires(lf.Length == 0 || CraftInventory.ValidId(lf), "invalid lowerFashionId");
            Contract.Requires(ld.Length == 0 || CraftInventory.ValidId(ld), "invalid lowerDyeId");
            ActiveUpperFashionId = uf;
            ActiveUpperDyeId = ud;
            ActiveLowerFashionId = lf;
            ActiveLowerDyeId = ld;
        }

        /// <summary>NG+ pure-cosmetic character appearance override (empty = default CharacterId).</summary>
        /// <remarks>REQ: docs/design/lobby-meta.md#進度保存. Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string CosmeticCharacterId { get; private set; } = string.Empty;

        /// <summary>NG+ pure-cosmetic outfit source character id (empty = follow active cosmetic character).</summary>
        /// <remarks>REQ: docs/design/lobby-meta.md#進度保存. Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string CosmeticOutfitCharacterId { get; private set; } = string.Empty;

        /// <summary>NG+ pure-cosmetic accessory source character id (empty = follow active cosmetic character).</summary>
        /// <remarks>REQ: docs/design/lobby-meta.md#進度保存. Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string CosmeticAccessoryCharacterId { get; private set; } = string.Empty;

        private readonly List<CosmeticFavoritePreset> _cosmeticFavorites = new List<CosmeticFavoritePreset>();

        /// <summary>Saved pure-cosmetic favorite presets (純外觀我的最愛).</summary>
        /// <remarks>REQ: docs/design/gear-looks.md#外觀與數值. Pre: none. Post: read-only list. Side effects: none.</remarks>
        public IReadOnlyList<CosmeticFavoritePreset> CosmeticFavorites => _cosmeticFavorites;

        /// <summary>Adds <paramref name="amount"/> gold to the player's wallet.</summary>
        /// <remarks>Pre: amount &gt;= 0. Post: Gold increased by amount. Side effects: mutates this save.</remarks>
        public void AddGold(int amount)
        {
            Contract.Requires(amount >= 0, "gold amount must be non-negative");
            Gold += amount;
        }

        /// <summary>Attempts to spend <paramref name="amount"/> gold.</summary>
        /// <remarks>Pre: amount &gt;= 0. Post: returns true and deducts if Gold &gt;= amount; otherwise false. Side effects: mutates this save on success.</remarks>
        public bool TrySpendGold(int amount)
        {
            Contract.Requires(amount >= 0, "gold amount must be non-negative");
            if (Gold < amount) return false;
            Gold -= amount;
            return true;
        }

        /// <summary>Sets NG+ pure-cosmetic character, outfit, and accessory overrides.</summary>
        /// <remarks>
        /// Pre: NgPlusUnlocked is true when setting any non-empty override.
        /// Post: CosmeticCharacterId, CosmeticOutfitCharacterId, CosmeticAccessoryCharacterId updated.
        /// Side effects: mutates this save.
        /// </remarks>
        public void SetCosmeticAppearance(string characterId, string outfitCharacterId, string accessoryCharacterId)
        {
            bool anyOverride = !string.IsNullOrEmpty(characterId) ||
                !string.IsNullOrEmpty(outfitCharacterId) ||
                !string.IsNullOrEmpty(accessoryCharacterId);
            Contract.Requires(!anyOverride || NgPlusUnlocked, "NG+ must be unlocked before setting cosmetic overrides");
            CosmeticCharacterId = characterId ?? string.Empty;
            CosmeticOutfitCharacterId = outfitCharacterId ?? string.Empty;
            CosmeticAccessoryCharacterId = accessoryCharacterId ?? string.Empty;
        }

        /// <summary>Adds or replaces a cosmetic favorite preset (up to MaxCosmeticFavorites).</summary>
        /// <remarks>Pre: preset != null. Post: preset stored; returns false if full and name not found. Side effects: mutates this save.</remarks>
        public bool SaveCosmeticFavorite(CosmeticFavoritePreset preset)
        {
            Contract.Requires(preset != null, "preset must be non-null");
            for (int i = 0; i < _cosmeticFavorites.Count; i++)
            {
                if (string.Equals(_cosmeticFavorites[i].Name, preset.Name, StringComparison.Ordinal))
                {
                    _cosmeticFavorites[i] = preset;
                    return true;
                }
            }

            if (_cosmeticFavorites.Count >= MaxCosmeticFavorites) return false;
            _cosmeticFavorites.Add(preset);
            return true;
        }

        /// <summary>Removes the cosmetic favorite preset at <paramref name="index"/>.</summary>
        /// <remarks>Pre: 0 &lt;= index &lt; CosmeticFavorites.Count. Post: count decreased by 1. Side effects: mutates this save.</remarks>
        public void RemoveCosmeticFavorite(int index)
        {
            Contract.Requires(index >= 0 && index < _cosmeticFavorites.Count, "favorite index out of range");
            _cosmeticFavorites.RemoveAt(index);
        }

        /// <summary>Marks Town #2 food quest as completed.</summary>
        /// <remarks>Pre: none. Post: FoodQuestDone == true. Side effects: mutates this save.</remarks>
        public void CompleteFoodQuest() => FoodQuestDone = true;

        /// <summary>Marks Town #4 Migratory Return quest as completed.</summary>
        /// <remarks>Pre: none. Post: MigratoryReturnDone == true. Side effects: mutates this save.</remarks>
        public void CompleteMigratoryReturn() => MigratoryReturnDone = true;

        /// <summary>Marks Tribe #8/#9 Rival finale as completed and unlocks New Game+ (二周目).</summary>
        /// <remarks>Pre: none. Post: RivalQuestDone == true and NgPlusUnlocked == true. Side effects: mutates this save.</remarks>
        public void CompleteRivalQuest()
        {
            RivalQuestDone = true;
            NgPlusUnlocked = true;
        }

        /// <summary>Marks CityState #5 weapon crafting main-story line as completed.</summary>
        /// <remarks>Pre: none. Post: WeaponQuestDone == true. Side effects: mutates this save.</remarks>
        public void CompleteWeaponQuest() => WeaponQuestDone = true;

        /// <summary>Marks Town #6 armor crafting main-story line as completed.</summary>
        /// <remarks>Pre: none. Post: ArmorQuestDone == true. Side effects: mutates this save.</remarks>
        public void CompleteArmorQuest() => ArmorQuestDone = true;

        /// <summary>Marks the formal Cradle Moon friend rematch as completed.</summary>
        /// <remarks>Pre: none. Post: CradleFriendDuelDone == true. Side effects: mutates this save.</remarks>
        public void CompleteCradleFriendDuel() => CradleFriendDuelDone = true;

        /// <summary>True when the companion gatekeeper battle at settlement <paramref name="settlementIndex"/> (1..8) was won.</summary>
        /// <remarks>Pre: 1 &lt;= settlementIndex &lt;= 8. Post: boolean state. Side effects: none.</remarks>
        public bool HasDefeatedGatekeeper(int settlementIndex)
        {
            Contract.Requires(settlementIndex >= 1 && settlementIndex <= 8, "settlementIndex must be in 1..8");
            return _defeatedGatekeepers.Contains(settlementIndex);
        }

        /// <summary>Records victory over the companion gatekeeper at settlement <paramref name="settlementIndex"/> (1..8).</summary>
        /// <remarks>Pre: 1 &lt;= settlementIndex &lt;= 8. Post: HasDefeatedGatekeeper(settlementIndex) == true; returns true iff newly recorded. Side effects: mutates this save.</remarks>
        public bool RecordGatekeeperDefeated(int settlementIndex)
        {
            Contract.Requires(settlementIndex >= 1 && settlementIndex <= 8, "settlementIndex must be in 1..8");
            _visitedMotherSettlements.Add(settlementIndex);
            return _defeatedGatekeepers.Add(settlementIndex);
        }

        /// <summary>ID of the custom map pin currently tracked for navigation (0 = none).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int TrackedMapPinId => _trackedMapPinId;

        /// <summary>True when the player has walked into Mother Planet settlement <paramref name="settlementIndex"/> (0..8).</summary>
        /// <remarks>Pre: 0 &lt;= settlementIndex &lt;= 8. Post: boolean state. Side effects: none.</remarks>
        public bool HasVisitedMotherSettlement(int settlementIndex)
        {
            Contract.Requires(settlementIndex >= 0 && settlementIndex <= 8, "settlementIndex must be in 0..8");
            return _visitedMotherSettlements.Contains(settlementIndex);
        }

        /// <summary>Records that the player has reached Mother Planet settlement <paramref name="settlementIndex"/> (0..8).</summary>
        /// <remarks>Pre: 0 &lt;= settlementIndex &lt;= 8. Post: HasVisitedMotherSettlement(settlementIndex) == true; returns true iff newly added. Side effects: mutates this save.</remarks>
        public bool RecordMotherSettlementVisited(int settlementIndex)
        {
            Contract.Requires(settlementIndex >= 0 && settlementIndex <= 8, "settlementIndex must be in 0..8");
            return _visitedMotherSettlements.Add(settlementIndex);
        }

        /// <summary>Sorted snapshot of visited Mother Planet settlement indices (0..8).</summary>
        /// <remarks>Pre: none. Post: ascending list. Side effects: allocates.</remarks>
        public IReadOnlyList<int> VisitedMotherSettlementsSnapshot()
        {
            if (_visitedMotherSettlements.Count == 0)
            {
                return Array.Empty<int>();
            }

            var list = new List<int>(_visitedMotherSettlements);
            list.Sort();
            return list;
        }

        /// <summary>Adds a persistent custom map pin for <paramref name="planetId"/> up to <see cref="MaxMapPins"/> per planet.</summary>
        /// <remarks>
        /// Pre: planetId non-empty; direction finite non-zero; kind in 0..3.
        /// Post: returns true and assigns created iff planet currently has fewer than MaxMapPins pins; otherwise returns false without mutation.
        /// Side effects: mutates this save on true.
        /// </remarks>
        public bool AddMapPin(string planetId, string label, float dirX, float dirY, float dirZ, int kind,
            out MapPinSaveEntry created)
        {
            Contract.Requires(!string.IsNullOrEmpty(planetId), "planetId must be non-empty");
            Contract.Requires(kind >= 0 && kind <= 3, "kind must be in 0..3");
            float lenSq = dirX * dirX + dirY * dirY + dirZ * dirZ;
            Contract.Requires(!float.IsNaN(lenSq) && !float.IsInfinity(lenSq) && lenSq > 1e-8f,
                "direction must be finite and non-zero");

            int countForPlanet = 0;
            for (int i = 0; i < _mapPins.Count; i++)
            {
                if (string.Equals(_mapPins[i].PlanetId, planetId, StringComparison.Ordinal))
                {
                    countForPlanet++;
                }
            }

            if (countForPlanet >= MaxMapPins)
            {
                created = default;
                return false;
            }

            int pinId = _nextMapPinId++;
            created = new MapPinSaveEntry(pinId, planetId, label, dirX, dirY, dirZ, kind);
            _mapPins.Add(created);
            return true;
        }

        /// <summary>Removes the map pin with <paramref name="pinId"/>; clears tracking if it was tracked.</summary>
        /// <remarks>Pre: pinId &gt;= 1. Post: returns true iff removed; TrackedMapPinId reset to 0 if matching. Side effects: mutates this save on true.</remarks>
        public bool RemoveMapPin(int pinId)
        {
            Contract.Requires(pinId >= 1, "pinId must be >= 1");
            for (int i = 0; i < _mapPins.Count; i++)
            {
                if (_mapPins[i].PinId != pinId) continue;
                _mapPins.RemoveAt(i);
                if (_trackedMapPinId == pinId) _trackedMapPinId = 0;
                return true;
            }

            return false;
        }

        /// <summary>Removes all custom map pins belonging to <paramref name="planetId"/>.</summary>
        /// <remarks>Pre: planetId non-empty. Post: returns removed count; clears TrackedMapPinId if its pin was removed. Side effects: mutates this save.</remarks>
        public int ClearMapPins(string planetId)
        {
            Contract.Requires(!string.IsNullOrEmpty(planetId), "planetId must be non-empty");
            int removed = 0;
            for (int i = _mapPins.Count - 1; i >= 0; i--)
            {
                if (!string.Equals(_mapPins[i].PlanetId, planetId, StringComparison.Ordinal)) continue;
                if (_trackedMapPinId == _mapPins[i].PinId) _trackedMapPinId = 0;
                _mapPins.RemoveAt(i);
                removed++;
            }

            return removed;
        }

        /// <summary>Snapshot of saved custom map pins, optionally filtered to one <paramref name="planetId"/>.</summary>
        /// <remarks>Pre: none. Post: read-only list of entries. Side effects: allocates when non-empty.</remarks>
        public IReadOnlyList<MapPinSaveEntry> MapPinsSnapshot(string planetId = null)
        {
            if (_mapPins.Count == 0)
            {
                return Array.Empty<MapPinSaveEntry>();
            }

            if (string.IsNullOrEmpty(planetId))
            {
                return new List<MapPinSaveEntry>(_mapPins);
            }

            var list = new List<MapPinSaveEntry>();
            for (int i = 0; i < _mapPins.Count; i++)
            {
                if (string.Equals(_mapPins[i].PlanetId, planetId, StringComparison.Ordinal))
                {
                    list.Add(_mapPins[i]);
                }
            }

            return list;
        }

        /// <summary>Sets the tracked map pin id (0 clears pin tracking).</summary>
        /// <remarks>Pre: pinId == 0 or matches an existing saved pin. Post: TrackedMapPinId == pinId. Side effects: mutates this save.</remarks>
        public void SetTrackedMapPin(int pinId)
        {
            Contract.Requires(pinId >= 0, "pinId must be >= 0");
            if (pinId != 0)
            {
                bool found = false;
                for (int i = 0; i < _mapPins.Count; i++)
                {
                    if (_mapPins[i].PinId == pinId) { found = true; break; }
                }
                Contract.Requires(found, "pinId must reference an existing map pin");
            }

            _trackedMapPinId = pinId;
        }

        /// <summary>Sorted snapshot of settlement indices (1..8) whose gatekeeper battles have been won.</summary>
        /// <remarks>Pre: none. Post: ascending list of indices. Side effects: allocates.</remarks>
        public IReadOnlyList<int> DefeatedGatekeepersSnapshot()
        {
            if (_defeatedGatekeepers.Count == 0)
            {
                return Array.Empty<int>();
            }

            var list = new List<int>(_defeatedGatekeepers);
            list.Sort();
            return list;
        }

        /// <summary>True when story event <paramref name="eventId"/> has been completed.</summary>
        /// <remarks>Pre: eventId valid snake_case id. Post: boolean state. Side effects: none.</remarks>
        public bool HasStoryEvent(string eventId)
        {
            Contract.Requires(CraftInventory.ValidId(eventId), "eventId must be valid snake_case id");
            return _completedStoryEvents.Contains(eventId);
        }

        /// <summary>Records completion of story event <paramref name="eventId"/>.</summary>
        /// <remarks>Pre: eventId valid snake_case id. Post: HasStoryEvent(eventId) == true; returns true iff newly recorded. Side effects: mutates this save.</remarks>
        public bool RecordStoryEvent(string eventId)
        {
            Contract.Requires(CraftInventory.ValidId(eventId), "eventId must be valid snake_case id");
            return _completedStoryEvents.Add(eventId);
        }

        /// <summary>Sorted snapshot of completed story event ids.</summary>
        /// <remarks>Pre: none. Post: sorted ordinal list. Side effects: allocates.</remarks>
        public IReadOnlyList<string> CompletedStoryEventsSnapshot()
        {
            if (_completedStoryEvents.Count == 0)
            {
                return Array.Empty<string>();
            }

            var list = new List<string>(_completedStoryEvents);
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        /// <summary>Sets the pinned navigation quest id, or clears it back to automatic main-story tracking when null or empty.</summary>
        /// <remarks>
        /// Pre: questId is null/empty or a valid snake_case id (<see cref="CraftInventory.ValidId"/>).
        /// Post: TrackedQuestId == (questId ?? string.Empty).
        /// Side effects: mutates this save.
        /// </remarks>
        public void SetTrackedQuest(string questId)
        {
            Contract.Requires(string.IsNullOrEmpty(questId) || CraftInventory.ValidId(questId),
                "questId must be empty or a valid snake_case id");
            TrackedQuestId = questId ?? string.Empty;
        }

        /// <summary>True when side quest <paramref name="questId"/> has been completed.</summary>
        /// <remarks>Pre: questId valid snake_case id. Post: boolean state. Side effects: none.</remarks>
        public bool HasCompletedSideQuest(string questId)
        {
            Contract.Requires(CraftInventory.ValidId(questId), "questId must be valid snake_case id");
            return _completedSideQuests.Contains(questId);
        }

        /// <summary>Records completion of side quest <paramref name="questId"/>.</summary>
        /// <remarks>
        /// Pre: questId valid snake_case id.
        /// Post: HasCompletedSideQuest(questId) == true; returns true iff newly recorded.
        /// Side effects: mutates this save.
        /// </remarks>
        public bool RecordSideQuestCompleted(string questId)
        {
            Contract.Requires(CraftInventory.ValidId(questId), "questId must be valid snake_case id");
            return _completedSideQuests.Add(questId);
        }

        /// <summary>Sorted snapshot of completed side quest ids.</summary>
        /// <remarks>Pre: none. Post: sorted ordinal list. Side effects: allocates.</remarks>
        public IReadOnlyList<string> CompletedSideQuestsSnapshot()
        {
            if (_completedSideQuests.Count == 0)
            {
                return Array.Empty<string>();
            }

            var list = new List<string>(_completedSideQuests);
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        /// <summary>Records which polar mythic (<c>"thunder"</c> or <c>"shadow"</c>) was claimed in loop 1.</summary>
        /// <remarks>
        /// Pre: mythicId is <c>"thunder"</c> or <c>"shadow"</c>; FirstLoopPolarMythic is currently empty or equal to mythicId.
        /// Post: FirstLoopPolarMythic == mythicId. Side effects: mutates this save.
        /// </remarks>
        public void SetFirstLoopPolarMythic(string mythicId)
        {
            Contract.Requires(mythicId == "thunder" || mythicId == "shadow",
                "mythicId must be \"thunder\" or \"shadow\"");
            Contract.Requires(string.IsNullOrEmpty(FirstLoopPolarMythic) || FirstLoopPolarMythic == mythicId,
                "FirstLoopPolarMythic is already locked to the opposite mythic");
            FirstLoopPolarMythic = mythicId;
        }

        /// <summary>True when mythic beast <paramref name="mythicId"/> has been captured.</summary>
        /// <remarks>Pre: mythicId valid snake_case id. Post: boolean state. Side effects: none.</remarks>
        public bool HasCapturedMythic(string mythicId)
        {
            Contract.Requires(CraftInventory.ValidId(mythicId), "mythicId must be valid snake_case id");
            return _capturedMythics.Contains(mythicId);
        }

        /// <summary>Records capture of mythic beast <paramref name="mythicId"/> and removes any active roaming entry for it.</summary>
        /// <remarks>Pre: mythicId valid snake_case id. Post: HasCapturedMythic(mythicId) == true and not roaming; returns true iff newly captured. Side effects: mutates this save.</remarks>
        public bool RecordMythicCaptured(string mythicId)
        {
            Contract.Requires(CraftInventory.ValidId(mythicId), "mythicId must be valid snake_case id");
            RemoveRoamingMythic(mythicId);
            return _capturedMythics.Add(mythicId);
        }

        /// <summary>Sorted snapshot of captured mythic beast ids.</summary>
        /// <remarks>Pre: none. Post: sorted ordinal list. Side effects: allocates.</remarks>
        public IReadOnlyList<string> CapturedMythicsSnapshot()
        {
            if (_capturedMythics.Count == 0)
            {
                return Array.Empty<string>();
            }

            var list = new List<string>(_capturedMythics);
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        /// <summary>Ordered snapshot of active roaming mythic beasts.</summary>
        /// <remarks>Pre: none. Post: sorted by Id ascending. Side effects: allocates.</remarks>
        public IReadOnlyList<RoamingMythicSaveEntry> RoamingMythicsSnapshot()
        {
            if (_roamingMythics.Count == 0)
            {
                return Array.Empty<RoamingMythicSaveEntry>();
            }

            var list = new List<RoamingMythicSaveEntry>(_roamingMythics);
            list.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            return list;
        }

        /// <summary>Adds or updates an active roaming mythic beast entry (retaining HP &amp; status across flee).</summary>
        /// <remarks>Pre: entry.Id and entry.PlanetId valid snake_case ids; entry.HpPermille in 1..1000. Post: entry stored by Id. Side effects: mutates this save.</remarks>
        public void UpsertRoamingMythic(RoamingMythicSaveEntry entry)
        {
            Contract.Requires(CraftInventory.ValidId(entry.Id), "entry.Id must be valid snake_case id");
            Contract.Requires(CraftInventory.ValidId(entry.PlanetId), "entry.PlanetId must be valid snake_case id");
            Contract.Requires(entry.RegionIndex >= 0, "entry.RegionIndex must be >= 0");
            Contract.Requires(entry.HpPermille >= 1 && entry.HpPermille <= 1000, "entry.HpPermille must be in 1..1000");
            for (int i = 0; i < _roamingMythics.Count; i++)
            {
                if (_roamingMythics[i].Id == entry.Id)
                {
                    _roamingMythics[i] = entry;
                    return;
                }
            }

            _roamingMythics.Add(entry);
        }

        /// <summary>Removes an active roaming mythic entry when captured.</summary>
        /// <remarks>Pre: mythicId valid snake_case id. Post: no roaming entry with mythicId remains; returns true iff removed. Side effects: mutates this save.</remarks>
        public bool RemoveRoamingMythic(string mythicId)
        {
            Contract.Requires(CraftInventory.ValidId(mythicId), "mythicId must be valid snake_case id");
            for (int i = 0; i < _roamingMythics.Count; i++)
            {
                if (_roamingMythics[i].Id == mythicId)
                {
                    _roamingMythics.RemoveAt(i);
                    return true;
                }
            }

            return false;
        }

        /// <summary>Sets or replaces the active overworld/random-planet checkpoint.</summary>
        /// <remarks>
        /// Pre: checkpoint != null.
        /// Post: ActiveCheckpoint is an independent clone of checkpoint.
        /// Side effects: mutates this save; allocates clone.
        /// </remarks>
        public void SetCheckpoint(RunCheckpointSave checkpoint)
        {
            Contract.Requires(checkpoint != null, "checkpoint must be non-null");
            ActiveCheckpoint = checkpoint.Clone();
        }

        /// <summary>Clears any active run/overworld checkpoint.</summary>
        /// <remarks>Pre: none. Post: ActiveCheckpoint == null. Side effects: mutates this save.</remarks>
        public void ClearCheckpoint() => ActiveCheckpoint = null;

        /// <summary>Records beginner-quest completion and character/rival/friend assignments (P7-02a).</summary>
        /// <remarks>
        /// Pre: all ids non-null and non-whitespace.
        /// Post: TutorialDone == true and all five ids match the arguments.
        /// Side effects: mutates this save.
        /// </remarks>
        public void CompleteTutorial(string characterId, string friendId, string rivalId,
            string rivalStarterId, string friendStarterId)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(characterId) && !string.IsNullOrWhiteSpace(friendId) &&
                !string.IsNullOrWhiteSpace(rivalId) && !string.IsNullOrWhiteSpace(rivalStarterId) &&
                !string.IsNullOrWhiteSpace(friendStarterId), "all tutorial ids are required");
            CharacterId = characterId;
            FriendId = friendId;
            RivalId = rivalId;
            RivalStarterId = rivalStarterId;
            FriendStarterId = friendStarterId;
            TutorialDone = true;
        }

        /// <summary>Records the chosen protagonist, friend, rival, and starter ids while the beginner quest is in progress.</summary>
        /// <remarks>
        /// Pre: all five ids non-null and non-whitespace.
        /// Post: CharacterId, FriendId, RivalId, RivalStarterId, FriendStarterId match the arguments; TutorialDone is unchanged.
        /// Side effects: mutates this save.
        /// </remarks>
        public void BeginTutorial(string characterId, string friendId, string rivalId,
            string rivalStarterId, string friendStarterId)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(characterId) && !string.IsNullOrWhiteSpace(friendId) &&
                !string.IsNullOrWhiteSpace(rivalId) && !string.IsNullOrWhiteSpace(rivalStarterId) &&
                !string.IsNullOrWhiteSpace(friendStarterId), "all tutorial ids are required");
            CharacterId = characterId;
            FriendId = friendId;
            RivalId = rivalId;
            RivalStarterId = rivalStarterId;
            FriendStarterId = friendStarterId;
        }

        /// <summary>Assigns player/friend/rival character ids for an existing pre-v13 save that skipped tutorial.</summary>
        /// <remarks>
        /// Pre: all three ids non-null and non-whitespace.
        /// Post: CharacterId, FriendId, RivalId match the arguments.
        /// Side effects: mutates this save.
        /// </remarks>
        public void SetCharacters(string characterId, string friendId, string rivalId)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(characterId) && !string.IsNullOrWhiteSpace(friendId) &&
                !string.IsNullOrWhiteSpace(rivalId), "character ids are required");
            CharacterId = characterId;
            FriendId = friendId;
            RivalId = rivalId;
        }

        /// <summary>Owned creatures in acquisition order.</summary>
        /// <remarks>Pre: none. Post: unique InstanceIds. Side effects: none.</remarks>
        public IReadOnlyList<OwnedCreature> Owned => _owned;

        /// <summary>Party instance ids (≤ 6, each owned, no duplicates).</summary>
        /// <remarks>Pre: none. Post: as stated. Side effects: none.</remarks>
        public IReadOnlyList<int> Party => _party;

        /// <summary>Persisted sub-partner assignments, including pairs invalidated by evolution.</summary>
        /// <remarks>Pre: none. Post: each sub serves one main and is outside Party. Side effects: none.</remarks>
        public IReadOnlyList<PartnerPair> Partners => _partners.AsReadOnly();

        /// <summary>Replaces assignments after the caller validates relations and stages through PartnerLoadout.</summary>
        /// <remarks>
        /// Pre: pairs non-null; mains in Party; subs owned and outside Party; each sub unique; at most four subs per main.
        /// Post: Partners equals pairs in order; invalid input leaves this save unchanged. Side effects: copies pairs.
        /// </remarks>
        public void SetPartners(IReadOnlyList<PartnerPair> pairs)
        {
            Contract.Requires(pairs != null, "pairs are required");
            var copy = new List<PartnerPair>(pairs);
            var seen = new HashSet<int>();
            var counts = new Dictionary<int, int>();
            foreach (PartnerPair pair in copy)
            {
                Contract.Requires(_party.Contains(pair.MainInstanceId), "partner main must be in party");
                Contract.Requires(!_party.Contains(pair.SubInstanceId) && _owned.Exists(o => o.InstanceId == pair.SubInstanceId),
                    "sub must be owned and outside party");
                Contract.Requires(seen.Add(pair.SubInstanceId), "sub must be unique");
                counts.TryGetValue(pair.MainInstanceId, out int count);
                Contract.Requires(count < PartnerLoadout.MaxSubsPerMain, "main has too many subs");
                counts[pair.MainInstanceId] = count + 1;
            }
            _partners.Clear();
            _partners.AddRange(copy);
            foreach (PartnerPair pair in copy)
            {
                UnassignCreatureFromHomestead(pair.SubInstanceId);
            }
        }

        /// <summary>The favourite loadout in <paramref name="slot"/>, or null when the slot is empty.</summary>
        /// <remarks>Pre: 0 &lt;= slot &lt; MaxPresets. Post: immutable preset or null. Side effects: none.</remarks>
        public LoadoutPreset GetPreset(int slot)
        {
            Contract.Requires(slot >= 0 && slot < MaxPresets, "preset slot out of range");
            return _presets[slot];
        }

        /// <summary>Stores the current party, subs, equipment and appearances in <paramref name="slot"/>, replacing its content.</summary>
        /// <remarks>
        /// Pre: 0 &lt;= slot &lt; MaxPresets; name non-blank, at most LoadoutPreset.MaxNameLength; Party non-empty.
        /// Post: GetPreset(slot) captures Party, Partners, the equipment of the player, every main and every sub, and their
        ///       VisualVessel; nothing else in this save changes. Side effects: mutates this save.
        /// </remarks>
        public void SavePreset(int slot, string name)
        {
            Contract.Requires(slot >= 0 && slot < MaxPresets, "preset slot out of range");
            Contract.Requires(_party.Count >= 1, "no party to store");
            var covered = new HashSet<int> { 0 };
            covered.UnionWith(_party);
            foreach (PartnerPair p in _partners) covered.Add(p.SubInstanceId);

            var equipment = new List<EquippedItem>();
            foreach (EquippedItem e in _equipment.Snapshot()) if (e.Owner == 0) equipment.Add(e);
            var visuals = new List<VisualChoice>();
            foreach (int id in covered) if (id != 0) visuals.Add(new VisualChoice(id, Get(id).VisualVessel));
            _presets[slot] = new LoadoutPreset(name, _party, _partners, equipment, visuals);
        }

        /// <summary>Renames the preset in <paramref name="slot"/> without touching its content.</summary>
        /// <remarks>
        /// Pre: 0 &lt;= slot &lt; MaxPresets; slot non-empty; name non-blank, at most LoadoutPreset.MaxNameLength.
        /// Post: GetPreset(slot).Name == name; party, partners, equipment and visuals unchanged. Side effects: mutates this save.
        /// </remarks>
        public void RenamePreset(int slot, string name)
        {
            Contract.Requires(slot >= 0 && slot < MaxPresets, "preset slot out of range");
            LoadoutPreset p = _presets[slot];
            Contract.Requires(p != null, "preset slot is empty");
            _presets[slot] = new LoadoutPreset(name, p.Party, p.Partners, p.Equipment, p.Visuals);
        }

        /// <summary>Empties a preset slot.</summary>
        /// <remarks>Pre: 0 &lt;= slot &lt; MaxPresets. Post: GetPreset(slot) == null. Side effects: mutates this save.</remarks>
        public void ClearPreset(int slot)
        {
            Contract.Requires(slot >= 0 && slot < MaxPresets, "preset slot out of range");
            _presets[slot] = null;
        }

        /// <summary>Switches to the favourite loadout in <paramref name="slot"/>, all-or-nothing.</summary>
        /// <remarks>
        /// REQ: crafting.md#穿戴與數值 grip rules still apply — each entry goes through EquipmentLoadout.TryEquip.
        /// Pre: 0 &lt;= slot &lt; MaxPresets; slot non-empty; catalog non-null.
        /// Post: Applied false leaves this save untouched (no preset creature left in the roster, or a covered wearer's
        ///       gear could not return to a full stack). Applied true: Party/Partners/VisualVessel follow the preset for creatures
        ///       still owned; every covered wearer (player, preset mains and subs) is stripped to stock and re-equipped with
        ///       what stock still holds. Entries that no longer resolve are counted in the result, never silently dropped
        ///       from the stored preset. Creatures outside the preset keep their gear.
        /// Side effects: mutates this save on success (party, partners, owned, equipment, craft stock).
        /// </remarks>
        public PresetApplyResult TryApplyPreset(int slot, CraftCatalog catalog) =>
            TryApplyPreset(slot, catalog, allowedCreatureIds: null);

        /// <summary>
        /// Switches to the favourite loadout in <paramref name="slot"/>, all-or-nothing, optionally restricting
        /// party and sub-partner candidates to <paramref name="allowedCreatureIds"/> (wilderness carried-only check).
        /// </summary>
        /// <remarks>
        /// REQ: crafting.md#穿戴與數值, creatures.md#隊伍規則.
        /// Pre: 0 &lt;= slot &lt; MaxPresets; slot non-empty; catalog non-null.
        /// Post: Applied false leaves this save untouched (no preset creature left in the roster/allowedCreatureIds, or a
        ///       covered wearer's gear could not return to a full stack). Creatures outside allowedCreatureIds are skipped
        ///       and counted in MissingCreatures.
        /// Side effects: mutates this save on success (party, partners, owned, equipment, craft stock).
        /// </remarks>
        public PresetApplyResult TryApplyPreset(int slot, CraftCatalog catalog, IReadOnlyCollection<int> allowedCreatureIds)
        {
            Contract.Requires(slot >= 0 && slot < MaxPresets, "preset slot out of range");
            Contract.Requires(catalog != null, "catalog is required");
            LoadoutPreset preset = _presets[slot];
            Contract.Requires(preset != null, "preset slot is empty");

            // Work on a copy: equipment moves items through the bag, and a mid-way refusal must not leak.
            LobbySave c = Clone();
            int missingCreatures = 0, missingItems = 0;
            HashSet<int> allowedSet = allowedCreatureIds != null
                ? (allowedCreatureIds as HashSet<int> ?? new HashSet<int>(allowedCreatureIds))
                : null;

            var party = new List<int>();
            foreach (int id in preset.Party)
            {
                bool allowed = allowedSet == null || allowedSet.Contains(id);
                if (allowed && c._owned.Exists(o => o.InstanceId == id)) party.Add(id); else missingCreatures++;
            }

            if (party.Count == 0) return new PresetApplyResult(false, missingCreatures, 0);

            c._partners.Clear(); // SetParty refuses to promote a current sub
            c.SetParty(party);
            var pairs = new List<PartnerPair>();
            var subs = new HashSet<int>();
            var perMain = new Dictionary<int, int>();
            foreach (PartnerPair pair in preset.Partners)
            {
                perMain.TryGetValue(pair.MainInstanceId, out int n);
                bool subAllowed = allowedSet == null || allowedSet.Contains(pair.SubInstanceId);
                bool fits = subAllowed && party.Contains(pair.MainInstanceId) && !party.Contains(pair.SubInstanceId) &&
                    c._owned.Exists(o => o.InstanceId == pair.SubInstanceId) && n < PartnerLoadout.MaxSubsPerMain &&
                    subs.Add(pair.SubInstanceId);
                if (!fits) { missingCreatures++; continue; }
                perMain[pair.MainInstanceId] = n + 1;
                pairs.Add(pair);
            }

            c.SetPartners(pairs);

            foreach (VisualChoice v in preset.Visuals)
            {
                int i = c._owned.FindIndex(o => o.InstanceId == v.InstanceId);
                if (i < 0) { missingCreatures++; continue; }
                OwnedCreature o = c._owned[i];
                c._owned[i] = new OwnedCreature(o.InstanceId, o.SpeciesId, o.Vessel, o.Exp, v.Vessel, o.NicheId, o.Habit, o.Diel, o.Look, o.Affix);
            }

            var covered = new HashSet<int> { 0 };
            covered.UnionWith(party);
            covered.UnionWith(subs);
            foreach (EquippedItem e in c._equipment.Snapshot())
            {
                if (e.Owner == 0 && !c._equipment.TryUnequip(e.Owner, e.Slot, c._craftStock))
                    return new PresetApplyResult(false, missingCreatures, 0);
            }

            foreach (EquippedItem e in preset.Equipment)
            {
                if (e.Owner != 0) continue; // player-only equipment (legacy creature entries skipped)
                // The preset remembers which copy was worn; fall back to the newest copy if that one is gone.
                int copy = c._craftStock.Count(e.Item) > 0 ? c._craftStock.FindCopy(e.Item, e.Look) : -1;
                if (!c._equipment.TryEquip(0, e.Item, e.Slot, EquipmentRules.PlayerGrips, catalog, c._craftStock, copy)) missingItems++;
            }

            _craftStock.CopyFrom(c._craftStock);
            _owned.Clear(); _owned.AddRange(c._owned);
            _party.Clear(); _party.AddRange(c._party);
            _partners.Clear(); _partners.AddRange(c._partners);
            _homesteads.Clear(); _homesteads.AddRange(c._homesteads);
            _equipment.Restore(c._equipment.Snapshot());
            return new PresetApplyResult(true, missingCreatures, missingItems);
        }

        /// <summary>Eggs incubating in the hatchery, with their progress.</summary>
        /// <remarks>Pre: none. Post: at most HatchConfig.DefaultCapacity entries. Side effects: none.</remarks>
        public IReadOnlyList<IncubatingEgg> Eggs => _eggs.AsReadOnly();

        /// <summary>Replaces the incubating eggs (call with <c>EggHatchery.Eggs</c> after run events or hatching).</summary>
        /// <remarks>
        /// Pre: eggs non-null; count &lt;= HatchConfig.DefaultCapacity.
        /// Post: Eggs equals copies of the input in order, so later hatchery mutation never leaks into the save;
        ///       invalid input leaves this save unchanged. Side effects: allocates copies.
        /// </remarks>
        public void SetEggs(IReadOnlyList<IncubatingEgg> eggs)
        {
            Contract.Requires(eggs != null, "eggs are required");
            Contract.Requires(eggs.Count <= HatchConfig.DefaultCapacity, "too many eggs for the hatchery");
            var copy = new List<IncubatingEgg>(eggs.Count);
            foreach (IncubatingEgg e in eggs) copy.Add(new IncubatingEgg(e.EggId, e.SpeciesId, e.Vessel, e.ProgressPpm, e.AffixTier));
            _eggs.Clear();
            _eggs.AddRange(copy);
        }

        /// <summary>Lobby-wide evolution material stock (Q-C32: shared by every creature, not per individual).</summary>
        /// <remarks>
        /// Pre: none. Post: non-null; the same instance for the save's lifetime, so <c>EvolutionRules.TryEvolve</c> can
        ///      consume from it directly. Side effects: none (mutating the returned inventory mutates this save).
        /// </remarks>
        public MaterialInventory Materials => _materials;

        /// <summary>Finds the first material key that banking <paramref name="stacks"/> would push past int.MaxValue.</summary>
        /// <remarks>
        /// Pre: stacks non-null.
        /// Post: true iff AddMaterials(stacks) would overflow; then <paramref name="overflow"/> is the lowest such key in
        ///       Snapshot order (element, then tier), so the UI names the same key every retry. false sets it to default.
        ///       <see cref="ArgumentException"/> in every build for a stack outside the save domain (see AddMaterials).
        /// Side effects: allocates.
        /// </remarks>
        public bool WouldOverflow(IReadOnlyList<MaterialStack> stacks, out MaterialKey overflow)
        {
            Contract.Requires(stacks != null, "stacks must not be null");
            var keys = new List<MaterialKey>();
            Dictionary<MaterialKey, long> totals = SumInDomain(stacks);
            foreach (KeyValuePair<MaterialKey, long> t in totals)
            {
                if (_materials.Count(t.Key) + t.Value > int.MaxValue)
                {
                    keys.Add(t.Key);
                }
            }

            overflow = default;
            if (keys.Count == 0)
            {
                return false;
            }

            keys.Sort((a, b) => a.Element != b.Element ? ((int)a.Element).CompareTo((int)b.Element) : a.Tier.CompareTo(b.Tier));
            overflow = keys[0];
            return true;
        }

        /// <summary>Banks the materials a run brought back, all or nothing.</summary>
        /// <remarks>
        /// Pre: stacks non-null.
        /// Post: each key's count grew by the sum of its stacks. <see cref="InvalidOperationException"/> in every build,
        ///       with the stock unchanged, when any key would exceed int.MaxValue (summed in long first, so a partial
        ///       deposit never happens). <see cref="ArgumentException"/> in every build, stock unchanged, for a stack
        ///       outside the save domain — a tier outside 1..MaterialDrops.MaxTier, a qty below 1 or an undefined
        ///       element (default(MaterialStack) included) — because ToJson could not write it back (SOL W-04).
        /// Side effects: mutates this save.
        /// </remarks>
        public void AddMaterials(IReadOnlyList<MaterialStack> stacks)
        {
            Contract.Requires(stacks != null, "stacks must not be null");
            Dictionary<MaterialKey, long> totals = SumInDomain(stacks);
            foreach (KeyValuePair<MaterialKey, long> t in totals)
            {
                if (_materials.Count(t.Key) + t.Value > int.MaxValue)
                {
                    throw new InvalidOperationException("lobby save: material stock for " + t.Key + " would overflow");
                }
            }

            foreach (KeyValuePair<MaterialKey, long> t in totals)
            {
                _materials.Add(t.Key, (int)t.Value);
            }
        }

        private static Dictionary<MaterialKey, long> SumInDomain(IReadOnlyList<MaterialStack> stacks)
        {
            var totals = new Dictionary<MaterialKey, long>();
            foreach (MaterialStack st in stacks)
            {
                if (!InSaveDomain(st.Key) || st.Qty < 1)
                {
                    throw new ArgumentException("lobby save: material " + st.Key + " x" + st.Qty + " is outside the save domain");
                }

                totals.TryGetValue(st.Key, out long sum);
                totals[st.Key] = sum + st.Qty;
            }

            return totals;
        }

        // The domain FromJson accepts; ToJson must never produce anything outside it (round-trip Post).
        private static bool InSaveDomain(MaterialKey key) =>
            Enum.IsDefined(typeof(Element), key.Element) && key.Tier >= 1 && key.Tier <= MaterialDrops.MaxTier;

        /// <summary>An independent deep copy, used as the candidate of an all-or-nothing lobby change.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: the copy's ToJson equals this one's and LoadedFormatVersion matches; mutating either never affects the
        ///       other (OwnedCreature is an immutable struct, the lists and stock are copied).
        /// Side effects: allocates.
        /// </remarks>
        public LobbySave Clone()
        {
            var c = new LobbySave
            {
                StarterLine = StarterLine, _nextInstanceId = _nextInstanceId, LoadedFormatVersion = LoadedFormatVersion,
                PlayerExp = PlayerExp, LastPlanet = LastPlanet,
                CharacterId = CharacterId, FriendId = FriendId, RivalId = RivalId,
                RivalStarterId = RivalStarterId, FriendStarterId = FriendStarterId, TutorialDone = TutorialDone,
                FoodQuestDone = FoodQuestDone, MigratoryReturnDone = MigratoryReturnDone,
                RivalQuestDone = RivalQuestDone, NgPlusUnlocked = NgPlusUnlocked,
                WeaponQuestDone = WeaponQuestDone, ArmorQuestDone = ArmorQuestDone,
                CradleFriendDuelDone = CradleFriendDuelDone,
                FirstLoopPolarMythic = FirstLoopPolarMythic,
                TrackedQuestId = TrackedQuestId,
                ActiveCheckpoint = ActiveCheckpoint?.Clone(),
                Gold = Gold,
                CosmeticCharacterId = CosmeticCharacterId,
                ActiveUpperFashionId = ActiveUpperFashionId,
                ActiveUpperDyeId = ActiveUpperDyeId,
                ActiveLowerFashionId = ActiveLowerFashionId,
                ActiveLowerDyeId = ActiveLowerDyeId,
                CosmeticOutfitCharacterId = CosmeticOutfitCharacterId,
                CosmeticAccessoryCharacterId = CosmeticAccessoryCharacterId,
            };
            c._cosmeticFavorites.AddRange(_cosmeticFavorites);
            c._owned.AddRange(_owned);
            c._party.AddRange(_party);
            c._partners.AddRange(_partners);
            foreach (IncubatingEgg e in _eggs) c._eggs.Add(new IncubatingEgg(e.EggId, e.SpeciesId, e.Vessel, e.ProgressPpm, e.AffixTier));
            foreach (MaterialStack m in _materials.Snapshot())
            {
                c._materials.Add(m.Key, m.Qty);
            }
            c._craftStock.CopyFrom(_craftStock);
            foreach (KeyValuePair<string, int> kv in _foodPantry) c._foodPantry[kv.Key] = kv.Value;
            foreach (KeyValuePair<string, int> kv in _bentoBox) c._bentoBox[kv.Key] = kv.Value;
            c._equipment.Restore(_equipment.Snapshot());
            c.Codex.Restore(Codex.Snapshot());
            foreach (KeyValuePair<string, int> kv in _trainerBattles)
            {
                c._trainerBattles[kv.Key] = kv.Value;
            }
            foreach (string trial in _completedTrials)
            {
                c._completedTrials.Add(trial);
            }
            foreach (string recipe in _discoveredRecipes)
            {
                c._discoveredRecipes.Add(recipe);
            }
            foreach (int gk in _defeatedGatekeepers)
            {
                c._defeatedGatekeepers.Add(gk);
            }
            foreach (int vs in _visitedMotherSettlements)
            {
                c._visitedMotherSettlements.Add(vs);
            }
            c._nextMapPinId = _nextMapPinId;
            c._trackedMapPinId = _trackedMapPinId;
            c._pendingEnchantOffer = _pendingEnchantOffer;
            for (int i = 0; i < _mapPins.Count; i++)
            {
                c._mapPins.Add(_mapPins[i]);
            }
            foreach (string ev in _completedStoryEvents)
            {
                c._completedStoryEvents.Add(ev);
            }
            foreach (string m in _capturedMythics)
            {
                c._capturedMythics.Add(m);
            }
            c._roamingMythics.AddRange(_roamingMythics);
            foreach (string sq in _completedSideQuests)
            {
                c._completedSideQuests.Add(sq);
            }
            c._creatureBox.Restore(_creatureBox.NextFolderId, _creatureBox.Folders, _creatureBox.AssignmentsSnapshot());
            c._nextHomesteadId = _nextHomesteadId;
            for (int i = 0; i < _homesteads.Count; i++)
            {
                c._homesteads.Add(_homesteads[i].Clone());
            }
            c.ActiveFollower = ActiveFollower; // CharacterFollowerConfig is immutable
            Array.Copy(_presets, c._presets, MaxPresets); // LoadoutPreset is immutable

            return c;
        }

        /// <summary>Records the starter choice and adds the starter.</summary>
        /// <remarks>
        /// Pre: StarterLine == null; lineId and speciesId non-empty; exp &gt;= 0 (T(starter level), LV10).
        /// Post: StarterLine == lineId; the starter is owned with that exp (vessel magic_cube is irrelevant for a main
        ///       creature, lobby-meta.md: "作為主力 無差別"; talisman_card chosen as default) and in the party.
        /// Side effects: mutates this save.
        /// </remarks>
        public OwnedCreature ChooseStarter(string lineId, string speciesId, int exp)
            => ChooseStarter(lineId, speciesId, exp, null, Habit.Tolerant);

        /// <summary>Records the starter choice and adds the starter with its drawn ecology.</summary>
        /// <remarks>
        /// Pre: StarterLine == null; lineId and speciesId non-empty; exp &gt;= 0; habit is a defined Habit.
        /// Post: StarterLine == lineId; the starter is owned with that exp and ecology, and is in the party.
        /// Side effects: mutates this save.
        /// </remarks>
        public OwnedCreature ChooseStarter(string lineId, string speciesId, int exp, string nicheId, Habit habit,
            DielActivity? diel = null)
        {
            Contract.Requires(StarterLine == null, "starter already chosen");
            Contract.Requires(!string.IsNullOrEmpty(lineId), "lineId must be non-empty");
            StarterLine = lineId;
            return Add(speciesId, VesselKind.TalismanCard, exp, nicheId, habit, diel);
        }

        /// <summary>Adds a captured creature; it joins the party if there is room.</summary>
        /// <remarks>
        /// Pre: speciesId non-empty; vessel defined; exp &gt;= 0 (a capture keeps its encounter level: T(L)).
        /// Post: one more owned creature with a fresh InstanceId and that exp; in Party iff Party had &lt; 6 before.
        ///       <see cref="InvalidOperationException"/> in every build, with the save unchanged, once instance ids are
        ///       exhausted (the next id would be int.MaxValue and the cursor could not advance past it).
        /// Side effects: mutates this save.
        /// </remarks>
        public OwnedCreature Add(string speciesId, VesselKind vessel, int exp)
            => Add(speciesId, vessel, exp, null, Habit.Tolerant);

        /// <summary>Adds a captured creature with its individual ecology and optional innate affix; it joins the party if there is room.</summary>
        /// <remarks>
        /// Pre: speciesId non-empty; vessel defined; exp &gt;= 0; habit is a defined Habit; diel null (not drawn) or defined;
        ///      look null (not drawn) or constructed; affix null or constructed.
        /// Post: one more owned creature with a fresh InstanceId, that exp, and that niche/habit/diel/look/affix; in Party iff
        ///       Party had &lt; 6 before.
        ///       <see cref="InvalidOperationException"/> in every build, with the save unchanged, once instance ids are
        ///       exhausted.
        /// Side effects: mutates this save.
        /// </remarks>
        public OwnedCreature Add(string speciesId, VesselKind vessel, int exp, string nicheId, Habit habit,
            DielActivity? diel = null, IndividualLook? look = null, CreatureAffix affix = null)
        {
            // Checked before any mutation: incrementing first would overflow the cursor and write a save FromJson rejects
            // (SOL P2-12 R4).
            if (_nextInstanceId >= int.MaxValue)
            {
                throw new InvalidOperationException("lobby save: creature instance ids are exhausted");
            }

            var c = new OwnedCreature(_nextInstanceId, speciesId, vessel, exp, vessel, nicheId, habit, diel, look, affix);
            _nextInstanceId++;
            _owned.Add(c);
            Codex.Record(CodexEvent.Capture, speciesId);
            if (_party.Count < MaxParty)
            {
                _party.Add(c.InstanceId);
            }

            return c;
        }

        /// <summary>Replaces the party.</summary>
        /// <remarks>
        /// Pre: 1..6 distinct owned instance ids; none currently assigned as a sub (unassign before promotion).
        /// Post: Party equals instanceIds in order; assignments of removed mains are released. Side effects: mutates this save.
        /// </remarks>
        public void SetParty(IReadOnlyList<int> instanceIds)
        {
            Contract.Requires(instanceIds != null && instanceIds.Count >= 1 && instanceIds.Count <= MaxParty,
                "party must hold 1..6 creatures");
            // Copy first: callers may pass Party itself, and clearing _party would empty the input (SOL D0 H1).
            var copy = new List<int>(instanceIds);
            var seen = new HashSet<int>();
            foreach (int id in copy)
            {
                Contract.Requires(seen.Add(id), "party ids must be distinct");
                Contract.Requires(_owned.Exists(o => o.InstanceId == id), "party ids must be owned");
                Contract.Requires(!_partners.Exists(p => p.SubInstanceId == id), "unassign sub before making it a main");
            }

            _party.Clear();
            _party.AddRange(copy);
            _partners.RemoveAll(p => !_party.Contains(p.MainInstanceId));
            foreach (int id in copy)
            {
                UnassignCreatureFromHomestead(id);
            }
        }

        /// <summary>Replaces an owned creature's cumulative XP (run rewards are applied in the lobby, Q-M4).</summary>
        /// <remarks>
        /// Pre: instanceId owned; exp &gt;= 0. Post: Get(instanceId).Exp == exp; species, vessel, visual vessel and order unchanged.
        /// Side effects: mutates this save.
        /// </remarks>
        public void SetExp(int instanceId, int exp)
        {
            int i = _owned.FindIndex(o => o.InstanceId == instanceId);
            Contract.Requires(i >= 0, "instance id is not owned");
            OwnedCreature o = _owned[i];
            _owned[i] = new OwnedCreature(o.InstanceId, o.SpeciesId, o.Vessel, exp, o.VisualVessel, o.NicheId, o.Habit, o.Diel, o.Look, o.Affix);
        }

        /// <summary>Replaces an owned creature's form after a successful lobby evolution.</summary>
        /// <remarks>
        /// Pre: instanceId owned; speciesId non-empty (the caller resolved it from the evolution requirement).
        /// Post: Get(instanceId).SpeciesId == speciesId; id, vessel, visual vessel, exp, ecology, party membership and order unchanged.
        /// Side effects: mutates this save.
        /// </remarks>
        public void SetSpecies(int instanceId, string speciesId)
        {
            Contract.Requires(!string.IsNullOrEmpty(speciesId), "speciesId must be non-empty");
            int i = _owned.FindIndex(o => o.InstanceId == instanceId);
            Contract.Requires(i >= 0, "instance id is not owned");
            OwnedCreature o = _owned[i];
            _owned[i] = o.WithSpecies(speciesId);
            Codex.Record(CodexEvent.Capture, speciesId);
        }

        /// <summary>Replaces an owned creature's form and redrawn ecology after a successful lobby evolution.</summary>
        /// <remarks>
        /// Pre: instanceId owned; speciesId and nicheId non-empty; habit is a defined Habit; diel null or defined.
        /// Post: Get(instanceId) has the new SpeciesId, NicheId, Habit and Diel; id, vessel, visual vessel, exp, party membership and order unchanged.
        /// Side effects: mutates this save.
        /// </remarks>
        public void SetSpecies(int instanceId, string speciesId, string nicheId, Habit habit, DielActivity? diel = null)
        {
            Contract.Requires(!string.IsNullOrEmpty(speciesId), "speciesId must be non-empty");
            Contract.Requires(!string.IsNullOrEmpty(nicheId), "nicheId must be non-empty");
            int i = _owned.FindIndex(o => o.InstanceId == instanceId);
            Contract.Requires(i >= 0, "instance id is not owned");
            _owned[i] = _owned[i].WithSpecies(speciesId, nicheId, habit, diel);
            Codex.Record(CodexEvent.Capture, speciesId);
        }

        /// <summary>Assigns an owned creature's ecology (e.g. one-time legacy save migration).</summary>
        /// <remarks>
        /// Pre: instanceId owned; nicheId non-empty; habit is a defined Habit; diel null or defined.
        /// Post: Get(instanceId).NicheId == nicheId, Habit == habit and Diel == diel; all other fields unchanged.
        /// Side effects: mutates this save.
        /// </remarks>
        public void SetEcology(int instanceId, string nicheId, Habit habit, DielActivity? diel = null)
        {
            Contract.Requires(!string.IsNullOrEmpty(nicheId), "nicheId must be non-empty");
            int i = _owned.FindIndex(o => o.InstanceId == instanceId);
            Contract.Requires(i >= 0, "instance id is not owned");
            _owned[i] = _owned[i].WithEcology(nicheId, habit, diel);
        }

        /// <summary>Assigns an owned creature's cosmetic look (one-time legacy save migration).</summary>
        /// <remarks>
        /// Pre: instanceId owned; look constructed.
        /// Post: Get(instanceId).Look == look; all other fields unchanged.
        /// Side effects: mutates this save.
        /// </remarks>
        public void SetLook(int instanceId, IndividualLook look)
        {
            int i = _owned.FindIndex(o => o.InstanceId == instanceId);
            Contract.Requires(i >= 0, "instance id is not owned");
            _owned[i] = _owned[i].WithLook(look);
        }

        /// <summary>Replaces an owned creature's functional capture-item category without changing its appearance (Q-C13).</summary>
        /// <remarks>
        /// Pre: instanceId owned; vessel is a defined VesselKind.
        /// Post: Get(instanceId).Vessel == vessel; id, species, exp, VisualVessel, party membership and order unchanged.
        /// Side effects: mutates this save.
        /// </remarks>
        public void SetVessel(int instanceId, VesselKind vessel)
        {
            Contract.Requires(Enum.IsDefined(typeof(VesselKind), vessel), "vessel must be a defined VesselKind");
            int i = _owned.FindIndex(o => o.InstanceId == instanceId);
            Contract.Requires(i >= 0, "instance id is not owned");
            _owned[i] = _owned[i].WithVessel(vessel);
        }

        /// <summary>Changes only an owned creature's appearance; its functional vessel is untouched.</summary>
        /// <remarks>
        /// Pre: instanceId owned; vessel is a defined VesselKind.
        /// Post: Get(instanceId).VisualVessel == vessel; every other field and party membership unchanged. Side effects: mutates this save.
        /// </remarks>
        public void SetVisualVessel(int instanceId, VesselKind vessel)
        {
            Contract.Requires(Enum.IsDefined(typeof(VesselKind), vessel), "vessel must be a defined VesselKind");
            int i = _owned.FindIndex(o => o.InstanceId == instanceId);
            Contract.Requires(i >= 0, "instance id is not owned");
            OwnedCreature o = _owned[i];
            _owned[i] = new OwnedCreature(o.InstanceId, o.SpeciesId, o.Vessel, o.Exp, vessel, o.NicheId, o.Habit, o.Diel, o.Look, o.Affix);
        }

        /// <summary>Owned creature by instance id.</summary>
        /// <remarks>Pre: id owned. Post: InstanceId == id. Side effects: none.</remarks>
        public OwnedCreature Get(int instanceId)
        {
            int i = _owned.FindIndex(o => o.InstanceId == instanceId);
            Contract.Requires(i >= 0, "instance id is not owned");
            return _owned[i];
        }

        /// <summary>Serializes to JSON.</summary>
        /// <remarks>
        /// Pre: none. Post: FromJson(ToJson()) reproduces this save. <see cref="InvalidOperationException"/> in every
        ///      build, with nothing produced, when the stock holds a key outside the save domain (reachable only by
        ///      calling Materials.Add directly with a tier above MaterialDrops.MaxTier — SOL W-04): writing it would make
        ///      a file this class refuses to load. Side effects: allocates.
        /// </remarks>
        public string ToJson()
        {
            var dto = new Dto
            {
                version = FormatVersion,
                next_instance_id = _nextInstanceId,
                starter_line = StarterLine ?? string.Empty,
                party = _party.ToArray(),
                owned = new CreatureDto[_owned.Count],
                player_exp = PlayerExp,
                partners = new PartnerDto[_partners.Count],
                eggs = new EggDto[_eggs.Count],
                character_id = CharacterId ?? string.Empty,
                friend_id = FriendId ?? string.Empty,
                rival_id = RivalId ?? string.Empty,
                rival_starter_id = RivalStarterId ?? string.Empty,
                friend_starter_id = FriendStarterId ?? string.Empty,
                tutorial_done = TutorialDone,
                food_quest_done = FoodQuestDone,
                migratory_return_done = MigratoryReturnDone,
                rival_quest_done = RivalQuestDone,
                ng_plus_unlocked = NgPlusUnlocked,
                weapon_quest_done = WeaponQuestDone,
                armor_quest_done = ArmorQuestDone,
                cradle_friend_duel_done = CradleFriendDuelDone,
                first_loop_polar_mythic = FirstLoopPolarMythic ?? string.Empty,
                tracked_quest_id = TrackedQuestId ?? string.Empty,
                has_checkpoint = ActiveCheckpoint != null,
                active_checkpoint = ActiveCheckpoint != null ? ToCheckpointDto(ActiveCheckpoint) : null,
                gold = Gold,
                cosmetic_character_id = CosmeticCharacterId ?? string.Empty,
                active_upper_fashion_id = ActiveUpperFashionId ?? string.Empty,
                active_upper_dye_id = ActiveUpperDyeId ?? string.Empty,
                active_lower_fashion_id = ActiveLowerFashionId ?? string.Empty,
                active_lower_dye_id = ActiveLowerDyeId ?? string.Empty,
                cosmetic_outfit_character_id = CosmeticOutfitCharacterId ?? string.Empty,
                cosmetic_accessory_character_id = CosmeticAccessoryCharacterId ?? string.Empty,
                cosmetic_favorites = ToCosmeticFavoriteDtos(_cosmeticFavorites),
            };
            IReadOnlyList<TrainerBattleCount> trainerCounts = TrainerBattlesSnapshot();
            dto.trainer_battles = new TrainerCountDto[trainerCounts.Count];
            for (int i = 0; i < trainerCounts.Count; i++)
            {
                dto.trainer_battles[i] = new TrainerCountDto { id = trainerCounts[i].ProfessionId, count = trainerCounts[i].Count };
            }

            IReadOnlyList<string> completedTrials = CompletedTrialsSnapshot();
            dto.completed_trials = new string[completedTrials.Count];
            for (int i = 0; i < completedTrials.Count; i++)
            {
                dto.completed_trials[i] = completedTrials[i];
            }

            IReadOnlyList<string> recipes = DiscoveredRecipesSnapshot();
            dto.discovered_recipes = new string[recipes.Count];
            for (int i = 0; i < recipes.Count; i++)
            {
                dto.discovered_recipes[i] = recipes[i];
            }

            IReadOnlyList<int> gatekeepers = DefeatedGatekeepersSnapshot();
            dto.defeated_gatekeepers = new int[gatekeepers.Count];
            for (int i = 0; i < gatekeepers.Count; i++)
            {
                dto.defeated_gatekeepers[i] = gatekeepers[i];
            }

            IReadOnlyList<string> storyEvents = CompletedStoryEventsSnapshot();
            dto.completed_story_events = new string[storyEvents.Count];
            for (int i = 0; i < storyEvents.Count; i++)
            {
                dto.completed_story_events[i] = storyEvents[i];
            }

            IReadOnlyList<string> capturedMythics = CapturedMythicsSnapshot();
            dto.captured_mythics = new string[capturedMythics.Count];
            for (int i = 0; i < capturedMythics.Count; i++)
            {
                dto.captured_mythics[i] = capturedMythics[i];
            }

            IReadOnlyList<RoamingMythicSaveEntry> roamers = RoamingMythicsSnapshot();
            dto.roaming_mythics = new RoamingMythicDto[roamers.Count];
            for (int i = 0; i < roamers.Count; i++)
            {
                RoamingMythicSaveEntry r = roamers[i];
                dto.roaming_mythics[i] = new RoamingMythicDto
                {
                    id = r.Id,
                    planet_id = r.PlanetId,
                    region_index = r.RegionIndex,
                    hp_permille = r.HpPermille,
                    status_ailment_id = r.StatusAilmentId ?? string.Empty,
                };
            }

            IReadOnlyList<string> completedSideQuests = CompletedSideQuestsSnapshot();
            dto.completed_side_quests = new string[completedSideQuests.Count];
            for (int i = 0; i < completedSideQuests.Count; i++)
            {
                dto.completed_side_quests[i] = completedSideQuests[i];
            }

            dto.box_next_folder_id = _creatureBox.NextFolderId;
            IReadOnlyList<BoxFolder> boxFolders = _creatureBox.Folders;
            dto.box_folders = new BoxFolderDto[boxFolders.Count];
            for (int i = 0; i < boxFolders.Count; i++)
            {
                dto.box_folders[i] = new BoxFolderDto
                {
                    id = boxFolders[i].Id,
                    parent_id = boxFolders[i].ParentId,
                    name = boxFolders[i].Name,
                };
            }

            IReadOnlyList<KeyValuePair<int, int>> boxAssignments = _creatureBox.AssignmentsSnapshot();
            dto.box_assignments = new BoxAssignmentDto[boxAssignments.Count];
            for (int i = 0; i < boxAssignments.Count; i++)
            {
                dto.box_assignments[i] = new BoxAssignmentDto
                {
                    instance_id = boxAssignments[i].Key,
                    folder_id = boxAssignments[i].Value,
                };
            }

            dto.homestead_next_id = _nextHomesteadId;
            dto.homesteads = ToHomesteadDtos(_homesteads);
            dto.follower_character_id = ActiveFollower.CharacterId;
            dto.follower_loadout_mode = (int)ActiveFollower.LoadoutMode;
            dto.follower_custom_creature_id = ActiveFollower.CustomCreatureInstanceId;
            dto.follower_custom_equipment = new EquipmentDto[ActiveFollower.CustomEquipment.Count];
            for (int i = 0; i < ActiveFollower.CustomEquipment.Count; i++)
            {
                dto.follower_custom_equipment[i] = ToEquipmentDto(ActiveFollower.CustomEquipment[i]);
            }
            var presetDtos = new List<PresetDto>();
            for (int slot = 0; slot < MaxPresets; slot++)
            {
                LoadoutPreset p = _presets[slot];
                if (p == null) continue;
                var pd = new PresetDto
                {
                    slot = slot, name = p.Name, party = new List<int>(p.Party).ToArray(),
                    partners = new PartnerDto[p.Partners.Count], equipment = new EquipmentDto[p.Equipment.Count],
                    visuals = new VisualDto[p.Visuals.Count],
                };
                for (int i = 0; i < pd.partners.Length; i++)
                    pd.partners[i] = new PartnerDto { main = p.Partners[i].MainInstanceId, sub = p.Partners[i].SubInstanceId };
                for (int i = 0; i < pd.equipment.Length; i++)
                    pd.equipment[i] = ToEquipmentDto(p.Equipment[i]);
                for (int i = 0; i < pd.visuals.Length; i++)
                    pd.visuals[i] = new VisualDto { instance_id = p.Visuals[i].InstanceId, vessel = (int)p.Visuals[i].Vessel };
                presetDtos.Add(pd);
            }

            dto.presets = presetDtos.ToArray();
            IReadOnlyList<CodexRecord> knowledge = Codex.Snapshot();
            dto.codex = new CodexDto[knowledge.Count];
            for (int i = 0; i < knowledge.Count; i++)
                dto.codex[i] = new CodexDto { kind = (int)knowledge[i].Kind, id = knowledge[i].Id, level = (int)knowledge[i].Level };
            IReadOnlyList<CraftStack> craftStock = _craftStock.Snapshot();
            var tagged = new Dictionary<string, IReadOnlyList<ItemLook>>(StringComparer.Ordinal);
            foreach (ItemLookList list in _craftStock.LookSnapshot()) tagged[list.Id] = list.Looks;
            dto.craft_stock = new CraftDto[craftStock.Count];
            for (int i = 0; i < craftStock.Count; i++)
            {
                var cd = new CraftDto { id = craftStock[i].Id, qty = craftStock[i].Quantity, looks = Array.Empty<LookDto>() };
                if (tagged.TryGetValue(cd.id, out IReadOnlyList<ItemLook> looks))
                {
                    cd.looks = new LookDto[looks.Count];
                    for (int k = 0; k < looks.Count; k++) cd.looks[k] = ToDto(looks[k]);
                }
                dto.craft_stock[i] = cd;
            }
            IReadOnlyList<FoodStack> pantry = FoodPantrySnapshot();
            dto.food_pantry = new FoodStackDto[pantry.Count];
            for (int i = 0; i < pantry.Count; i++)
            {
                dto.food_pantry[i] = new FoodStackDto { id = pantry[i].Id, qty = pantry[i].Quantity };
            }
            IReadOnlyList<FoodStack> bento = BentoBoxSnapshot();
            dto.bento_box = new FoodStackDto[bento.Count];
            for (int i = 0; i < bento.Count; i++)
            {
                dto.bento_box[i] = new FoodStackDto { id = bento[i].Id, qty = bento[i].Quantity };
            }
            IReadOnlyList<int> visitedMother = VisitedMotherSettlementsSnapshot();
            dto.visited_mother_settlements = new int[visitedMother.Count];
            for (int i = 0; i < visitedMother.Count; i++)
            {
                dto.visited_mother_settlements[i] = visitedMother[i];
            }
            dto.next_map_pin_id = _nextMapPinId;
            dto.tracked_map_pin_id = _trackedMapPinId;
            if (_pendingEnchantOffer.HasValue)
            {
                EnchantOffer offer = _pendingEnchantOffer.Value;
                var candDtos = new EnchantCandidateDto[offer.Candidates.Count];
                for (int i = 0; i < offer.Candidates.Count; i++)
                {
                    candDtos[i] = ToEnchantCandidateDto(offer.Candidates[i]);
                }
                dto.pending_enchant_offer = new PendingEnchantOfferDto
                {
                    present = true,
                    owner = offer.Owner,
                    equipment_slot = offer.EquipmentSlot,
                    enchant_slot_index = offer.EnchantSlotIndex,
                    item_id = offer.ItemId ?? string.Empty,
                    has_existing = offer.HasExisting,
                    existing = offer.HasExisting ? ToEnchantCandidateDto(offer.Existing) : null,
                    candidates = candDtos,
                };
            }
            dto.map_pins = new MapPinDto[_mapPins.Count];
            for (int i = 0; i < _mapPins.Count; i++)
            {
                MapPinSaveEntry p = _mapPins[i];
                dto.map_pins[i] = new MapPinDto
                {
                    pin_id = p.PinId,
                    planet_id = p.PlanetId,
                    label = p.Label,
                    dir_x = p.DirX,
                    dir_y = p.DirY,
                    dir_z = p.DirZ,
                    kind = p.Kind,
                };
            }
            dto.last_planet = new OriginDto { planet = LastPlanet.PlanetTypeId, seed = unchecked((long)LastPlanet.PlanetSeed) };
            IReadOnlyList<EquippedItem> equipment = _equipment.Snapshot();
            dto.equipment = new EquipmentDto[equipment.Count];
            for (int i = 0; i < equipment.Count; i++)
            {
                EquippedItem item = equipment[i];
                if (item.Owner != 0)
                    throw new InvalidOperationException("Equipment owner must be 0 (player-only)");
                dto.equipment[i] = ToEquipmentDto(item);
            }
            for (int i = 0; i < _eggs.Count; i++)
            {
                dto.eggs[i] = new EggDto
                {
                    egg_id = _eggs[i].EggId, species_id = _eggs[i].SpeciesId ?? string.Empty, vessel = _eggs[i].Vessel,
                    progress_ppm = _eggs[i].ProgressPpm,
                    affix_tier = _eggs[i].AffixTier,
                };
            }
            for (int i = 0; i < _partners.Count; i++)
            {
                dto.partners[i] = new PartnerDto { main = _partners[i].MainInstanceId, sub = _partners[i].SubInstanceId };
            }
            IReadOnlyList<MaterialStack> stock = _materials.Snapshot();
            dto.materials = new MaterialDto[stock.Count];
            for (int i = 0; i < stock.Count; i++)
            {
                if (!InSaveDomain(stock[i].Key))
                {
                    throw new InvalidOperationException("lobby save: material " + stock[i].Key + " is outside the save domain");
                }

                dto.materials[i] = new MaterialDto
                {
                    element = ElementId(stock[i].Key.Element), tier = stock[i].Key.Tier, qty = stock[i].Qty,
                };
            }

            for (int i = 0; i < _owned.Count; i++)
            {
                OwnedCreature o = _owned[i];
                dto.owned[i] = new CreatureDto
                {
                    instance_id = o.InstanceId, species_id = o.SpeciesId, vessel = (int)o.Vessel,
                    visual_vessel = (int)o.VisualVessel, exp = o.Exp,
                    niche_id = o.NicheId ?? string.Empty, habit = (int)o.Habit,
                    diel = o.Diel.HasValue ? (int)o.Diel.Value + 1 : 0,
                    look_size = o.Look.HasValue ? o.Look.Value.SizePermille : 0,
                    look_shade = o.Look.HasValue ? o.Look.Value.ShadePermille : 0,
                    look_marks = o.Look.HasValue ? (int)o.Look.Value.Marks : 0,
                    affix = o.Affix != null ? ToAffixDto(o.Affix) : null,
                };
            }

            return JsonUtility.ToJson(dto, true);
        }

        /// <summary>Parses a save, migrating formats 1 through FormatVersion to the current format.</summary>
        /// <remarks>
        /// Pre: json non-empty; progression non-null; stageOf non-null (returns null for an unknown species).
        /// Post: the save it encodes with every Exp in 0..progression.MaxExp (higher values are clipped, never earned);
        ///       a format-1 creature gets progression.MigrationExp(stage of its species) and LoadedFormatVersion == 1.
        ///       <see cref="InvalidDataException"/> in every build (Contract checks are stripped from Release, and a
        ///       Release that loaded and re-wrote a newer save would silently drop its fields — SOL D0 H2) for: not a
        ///       save, a newer FormatVersion, duplicate/non-positive instance ids, next id below 1 or not above every owned
        ///       id, an undefined vessel, a negative exp, a party entry that is not owned or listed twice, a party over 6,
        ///       a party empty while creatures are owned (or non-empty without any), or a format-1 species stageOf
        ///       does not know (it cannot be migrated without guessing), and — format 3+ — a material entry with an
        ///       unknown element id, a tier outside 1..MaterialDrops.MaxTier, a qty below 1, or an (element, tier) listed
        ///       twice, and — format 4+ — a negative player_exp. Formats 1–2 load with an empty material stock (their
        ///       materials field is ignored); formats 1–3 load with PlayerExp 0. PlayerExp above
        ///       progression.PlayerMaxExp is clipped.
        ///       Format 5+ refuses unowned/non-party mains, unowned/party subs, duplicate subs, and overfull assignments.
        ///       Format 6+ refuses more than HatchConfig.DefaultCapacity eggs, an empty egg_id, an undefined egg vessel,
        ///       or egg progress_ppm outside 0..IncubatingEgg.FullProgressPpm (formats 1–5 ignore eggs).
        ///       Format 7+ refuses craft_stock entries with an invalid item id, qty &lt;= 0, duplicate item id, or
        ///       capacity overflow beyond CraftInventory.DefaultCapacity, and refuses equipment entries with an unknown
        ///       owner, invalid slot, invalid/empty item id, or duplicate (owner, slot) pair (formats 1–6 ignore
        ///       craft_stock and equipment; format 20+ also refuses creature equipment with owner != 0).
        ///       Format 8+ refuses an undefined visual_vessel on any owned creature (formats 1–7 default VisualVessel to Vessel).
        ///       Format 22+ refuses a drawn creature look (look_size != 0) outside the IndividualLook bounds.
        /// Side effects: allocates.
        /// </remarks>
        public static LobbySave FromJson(string json, Progression progression, Func<string, CreatureStage?> stageOf)
        {
            Contract.Requires(progression != null && stageOf != null, "progression and stageOf are required");
            Check(!string.IsNullOrEmpty(json), "save json is empty");
            Dto dto = JsonUtility.FromJson<Dto>(json);
            Check(dto != null && dto.version >= 1, "not a lobby save");
            Check(dto.version <= FormatVersion, "save is from a newer game version");
            var save = new LobbySave
            {
                StarterLine = string.IsNullOrEmpty(dto.starter_line) ? null : dto.starter_line,
                _nextInstanceId = dto.next_instance_id,
                LoadedFormatVersion = dto.version,
            };
            // Independent of owned: with an empty roster the per-creature check below never runs (SOL P2-12 R4).
            Check(dto.next_instance_id >= 1, "next_instance_id must be >= 1");
            var ids = new HashSet<int>();
            foreach (CreatureDto c in dto.owned ?? new CreatureDto[0])
            {
                Check(c.instance_id >= 1 && ids.Add(c.instance_id), "duplicate or non-positive instance id");
                Check(c.instance_id < dto.next_instance_id, "next_instance_id must exceed every owned id");
                Check(Enum.IsDefined(typeof(VesselKind), c.vessel) && !string.IsNullOrEmpty(c.species_id),
                    "creature entry has an undefined vessel or empty species");
                Check(c.exp >= 0, "creature entry has a negative exp");
                int exp = c.exp;
                if (dto.version == 1)
                {
                    CreatureStage? stage = stageOf(c.species_id);
                    Check(stage.HasValue, "format-1 creature '" + c.species_id + "' is unknown and cannot be migrated");
                    exp = progression.MigrationExp(stage.Value);
                }

                VesselKind vessel = (VesselKind)c.vessel;
                VesselKind visualVessel = vessel;
                if (dto.version >= 8)
                {
                    Check(Enum.IsDefined(typeof(VesselKind), c.visual_vessel),
                        "creature entry has an undefined visual_vessel");
                    visualVessel = (VesselKind)c.visual_vessel;
                }

                string nicheId = string.Empty;
                Habit habit = Habit.Tolerant;
                if (dto.version >= 11)
                {
                    Check(Enum.IsDefined(typeof(Habit), c.habit), "creature entry has an undefined habit");
                    nicheId = c.niche_id ?? string.Empty;
                    habit = (Habit)c.habit;
                }

                DielActivity? diel = null;
                if (dto.version >= 19 && c.diel != 0)
                {
                    Check(Enum.IsDefined(typeof(DielActivity), c.diel - 1), "creature entry has an undefined diel");
                    diel = (DielActivity)(c.diel - 1);
                }

                IndividualLook? look = null;
                if (dto.version >= 22 && c.look_size != 0)
                {
                    Check(IndividualLook.IsValid(c.look_size, c.look_shade, (InjuryMarks)c.look_marks),
                        "creature entry has an out-of-range look");
                    look = new IndividualLook(c.look_size, c.look_shade, (InjuryMarks)c.look_marks);
                }

                CreatureAffix affix = null;
                if (dto.version >= 24 && c.affix != null &&
                    (c.affix.category != 0 || c.affix.tier != 0 || c.affix.floor_element != 0 ||
                     (c.affix.effects != null && c.affix.effects.Length > 0)))
                {
                    affix = FromAffixDto(c.affix);
                }

                save._owned.Add(new OwnedCreature(c.instance_id, c.species_id, vessel,
                    Math.Min(exp, progression.MaxExp), visualVessel, nicheId, habit, diel, look, affix));
            }

            // Party is the XP settlement roster, so a duplicate would be paid twice (SOL P2-12 R3). An owned roster always
            // has a party: ChooseStarter/Add put the first creature in it and SetParty never empties it.
            int[] party = dto.party ?? new int[0];
            Check(party.Length <= MaxParty, "party holds more than 6 creatures");
            Check(party.Length > 0 == ids.Count > 0, "party must be non-empty exactly when creatures are owned");
            var inParty = new HashSet<int>();
            foreach (int p in party)
            {
                Check(ids.Contains(p), "party entry is not owned");
                Check(inParty.Add(p), "party lists a creature twice");
            }

            save._party.AddRange(party);
            if (dto.version >= 6)
            {
                Check((dto.eggs?.Length ?? 0) <= HatchConfig.DefaultCapacity, "more eggs than hatchery slots");
                foreach (EggDto egg in dto.eggs ?? Array.Empty<EggDto>())
                {
                    Check(egg != null && !string.IsNullOrEmpty(egg.egg_id), "egg entry has no id");
                    Check(Enum.IsDefined(typeof(VesselKind), egg.vessel), "egg entry has an unknown vessel");
                    Check(egg.progress_ppm >= 0 && egg.progress_ppm <= HatchConfig.FullProgressPpm, "egg progress out of range");
                    int affixTier = 1;
                    if (dto.version >= 24)
                    {
                        Check(egg.affix_tier >= CreatureAffix.MinTier && egg.affix_tier <= CreatureAffix.MaxTier,
                            "egg entry has an out-of-range affix_tier");
                        affixTier = egg.affix_tier;
                    }
                    // REQ: creature-eggs.md (Q-M8) — formats 6–20 drew the species at hatch, so their eggs load undrawn;
                    // an empty species_id is such an egg saved again before it hatched.
                    save._eggs.Add(new IncubatingEgg(egg.egg_id, dto.version >= 21 ? egg.species_id : null, egg.vessel,
                        egg.progress_ppm, affixTier));
                }
            }
            if (dto.version >= 5)
            {
                var subs = new HashSet<int>();
                var counts = new Dictionary<int, int>();
                foreach (PartnerDto pair in dto.partners ?? Array.Empty<PartnerDto>())
                {
                    Check(pair != null && inParty.Contains(pair.main), "partner main must be in party");
                    Check(ids.Contains(pair.sub) && !inParty.Contains(pair.sub), "sub must be owned and outside party");
                    Check(subs.Add(pair.sub), "sub assigned twice");
                    counts.TryGetValue(pair.main, out int count);
                    Check(count < PartnerLoadout.MaxSubsPerMain, "main has too many subs");
                    counts[pair.main] = count + 1;
                    save._partners.Add(new PartnerPair(pair.main, pair.sub));
                }
            }
            if (dto.version >= 4)
            {
                Check(dto.player_exp >= 0, "player_exp must be >= 0");
                save.PlayerExp = Math.Min(dto.player_exp, progression.PlayerMaxExp);
            }

            if (dto.version >= 3)
            {
                var keys = new HashSet<MaterialKey>();
                foreach (MaterialDto m in dto.materials ?? new MaterialDto[0])
                {
                    Element element = default;
                    Check(m != null && TryParseElement(m.element, out element), "material entry has an unknown element");
                    Check(m.tier >= 1 && m.tier <= MaterialDrops.MaxTier, "material entry has a tier outside 1..3");
                    Check(m.qty >= 1, "material entry has a qty below 1");
                    var key = new MaterialKey(element, m.tier);
                    Check(keys.Add(key), "material entry lists an element and tier twice");
                    save._materials.Add(key, m.qty);
                }
            }

            if (dto.version >= 14 && dto.last_planet != null && !string.IsNullOrEmpty(dto.last_planet.planet))
            {
                Check(CraftInventory.ValidId(dto.last_planet.planet), "invalid last planet");
                save.LastPlanet = new GearOrigin(dto.last_planet.planet, unchecked((ulong)dto.last_planet.seed));
            }

            if (dto.version >= 7)
            {
                var craftIds = new HashSet<string>(StringComparer.Ordinal);
                var stacks = new List<CraftStack>();
                var lookLists = new List<ItemLookList>();
                foreach (CraftDto item in dto.craft_stock ?? Array.Empty<CraftDto>())
                {
                    Check(item != null && CraftInventory.ValidId(item.id), "invalid crafting item id");
                    Check(item.qty > 0 && craftIds.Add(item.id), "invalid or duplicate crafting stack");
                    stacks.Add(new CraftStack(item.id, item.qty));
                    if (dto.version < 14 || item.looks == null || item.looks.Length == 0) continue;
                    Check(item.looks.Length <= item.qty, "crafting stack has more looks than copies");
                    var looks = new List<ItemLook>(item.looks.Length);
                    foreach (LookDto l in item.looks)
                    {
                        Check(TryFromDto(l, out ItemLook look), "invalid item look");
                        looks.Add(look);
                    }
                    lookLists.Add(new ItemLookList(item.id, looks));
                }
                Check(save._craftStock.TryExchange(Array.Empty<CraftStack>(), stacks), "crafting inventory overflow");
                save._craftStock.RestoreLooks(lookLists);
                var entries = new List<EquippedItem>();
                var slots = new HashSet<string>(StringComparer.Ordinal);
                foreach (EquipmentDto item in dto.equipment ?? Array.Empty<EquipmentDto>())
                {
                    Check(item != null && item.owner >= 0 &&
                        (item.owner == 0 || save._owned.Exists(o => o.InstanceId == item.owner)), "unknown equipment owner");
                    string slot = dto.version >= 9 ? item.slot : EquipmentSlots.MigrateLegacy(item.slot);
                    Check(EquipmentSlots.IsValid(slot), "invalid equipment slot");
                    Check(CraftInventory.ValidId(item.item) && slots.Add(item.owner + ":" + slot), "invalid or duplicate equipment entry");
                    EquippedItem entry = EntryFromDto(dto.version, item, slot);
                    if (item.owner != 0)
                    {
                        Check(dto.version < 20, "creature equipment is disallowed in version 20+");
                        // Return pre-v20 creature-equipped items back into stock with their look preserved.
                        save._craftStock.TryMoveCopies(null, 0, new[] { new ItemCopy(entry.Item, entry.Look) }, out _);
                        continue;
                    }
                    entries.Add(entry);
                }
                save._equipment.Restore(entries);
            }
            if (dto.version >= 10)
            {
                Check(dto.codex != null, "missing codex records");
                var knowledge = new List<CodexRecord>();
                var knowledgeKeys = new HashSet<string>(StringComparer.Ordinal);
                foreach (CodexDto item in dto.codex)
                {
                    Check(item != null && Enum.IsDefined(typeof(CodexKind), item.kind) && !string.IsNullOrWhiteSpace(item.id)
                        && (item.level == (int)CodexLevel.Basic || item.level == (int)CodexLevel.Complete), "invalid codex record");
                    Check(knowledgeKeys.Add(item.kind + ":" + item.id), "duplicate codex record");
                    knowledge.Add(new CodexRecord((CodexKind)item.kind, item.id, (CodexLevel)item.level));
                }
                save.Codex.Restore(knowledge);
            }
            if (dto.version >= 12)
            {
                foreach (PresetDto pd in dto.presets ?? Array.Empty<PresetDto>())
                {
                    Check(pd != null && pd.slot >= 0 && pd.slot < MaxPresets && save._presets[pd.slot] == null, "invalid or duplicate preset slot");
                    Check(!string.IsNullOrWhiteSpace(pd.name) && pd.name.Length <= LoadoutPreset.MaxNameLength, "invalid preset name");
                    int[] pparty = pd.party ?? new int[0];
                    Check(pparty.Length >= 1 && pparty.Length <= MaxParty, "preset party must hold 1..6");
                    var mains = new HashSet<int>();
                    foreach (int id in pparty) Check(id >= 1 && mains.Add(id), "preset party ids must be distinct and >= 1");
                    var pairs = new List<PartnerPair>();
                    var psubs = new HashSet<int>();
                    var perMain = new Dictionary<int, int>();
                    foreach (PartnerDto pair in pd.partners ?? Array.Empty<PartnerDto>())
                    {
                        Check(pair != null && mains.Contains(pair.main) && !mains.Contains(pair.sub) && pair.sub >= 1 && psubs.Add(pair.sub),
                            "invalid preset partner");
                        perMain.TryGetValue(pair.main, out int n);
                        Check(n < PartnerLoadout.MaxSubsPerMain, "preset main has too many subs");
                        perMain[pair.main] = n + 1;
                        pairs.Add(new PartnerPair(pair.main, pair.sub));
                    }

                    var gear = new List<EquippedItem>();
                    var gearKeys = new HashSet<string>(StringComparer.Ordinal);
                    foreach (EquipmentDto e in pd.equipment ?? Array.Empty<EquipmentDto>())
                    {
                        Check(e != null && (e.owner == 0 || mains.Contains(e.owner) || psubs.Contains(e.owner)), "preset equipment owner outside preset");
                        Check(EquipmentSlots.IsValid(e.slot) && CraftInventory.ValidId(e.item) && gearKeys.Add(e.owner + ":" + e.slot),
                            "invalid or duplicate preset equipment");
                        if (e.owner != 0)
                        {
                            Check(dto.version < 20, "preset creature equipment is disallowed in version 20+");
                            continue;
                        }
                        gear.Add(EntryFromDto(dto.version, e, e.slot));
                    }

                    var looks = new List<VisualChoice>();
                    var lookIds = new HashSet<int>();
                    foreach (VisualDto v in pd.visuals ?? Array.Empty<VisualDto>())
                    {
                        Check(v != null && v.instance_id >= 1 && lookIds.Add(v.instance_id) && Enum.IsDefined(typeof(VesselKind), v.vessel),
                            "invalid preset visual");
                        looks.Add(new VisualChoice(v.instance_id, (VesselKind)v.vessel));
                    }

                    save._presets[pd.slot] = new LoadoutPreset(pd.name, pparty, pairs, gear, looks);
                }
            }
            if (dto.version >= 13)
            {
                save.CharacterId = dto.character_id ?? string.Empty;
                save.FriendId = dto.friend_id ?? string.Empty;
                save.RivalId = dto.rival_id ?? string.Empty;
                save.RivalStarterId = dto.rival_starter_id ?? string.Empty;
                save.FriendStarterId = dto.friend_starter_id ?? string.Empty;
                save.TutorialDone = dto.tutorial_done;
            }
            else
            {
                save.TutorialDone = save._owned.Count > 0 || !string.IsNullOrEmpty(save.StarterLine);
            }

            if (dto.version >= 15)
            {
                var seenProf = new HashSet<string>(StringComparer.Ordinal);
                foreach (TrainerCountDto t in dto.trainer_battles ?? Array.Empty<TrainerCountDto>())
                {
                    Check(t != null && CraftInventory.ValidId(t.id) && t.count >= 1 && seenProf.Add(t.id),
                        "invalid trainer battle entry");
                    save.AddTrainerBattles(t.id, t.count);
                }

                var seenTrials = new HashSet<string>(StringComparer.Ordinal);
                foreach (string trialId in dto.completed_trials ?? Array.Empty<string>())
                {
                    Check(CraftInventory.ValidId(trialId) && seenTrials.Add(trialId), "invalid completed trial entry");
                    save.RecordTrialCompleted(trialId);
                }
            }

            if (dto.version >= 16)
            {
                var seenRecipes = new HashSet<string>(StringComparer.Ordinal);
                foreach (string recipeId in dto.discovered_recipes ?? Array.Empty<string>())
                {
                    Check(CraftInventory.ValidId(recipeId) && seenRecipes.Add(recipeId), "invalid discovered recipe entry");
                    save.RecordRecipeDiscovered(recipeId);
                }
            }

            if (dto.version >= 17)
            {
                save.FoodQuestDone = dto.food_quest_done;
                save.MigratoryReturnDone = dto.migratory_return_done;
                save.RivalQuestDone = dto.rival_quest_done;
                save.NgPlusUnlocked = dto.ng_plus_unlocked || dto.rival_quest_done;
                if (dto.has_checkpoint)
                {
                    Check(dto.active_checkpoint != null, "missing active_checkpoint payload");
                    save.ActiveCheckpoint = FromCheckpointDto(dto.active_checkpoint);
                }
            }

            if (dto.version >= 18)
            {
                Check(dto.gold >= 0, "gold cannot be negative");
                save.Gold = dto.gold;
                save.CosmeticCharacterId = dto.cosmetic_character_id ?? string.Empty;
                if (dto.version >= 29)
                {
                    save.SetFashionOverlay(
                        dto.active_upper_fashion_id ?? string.Empty,
                        dto.active_upper_dye_id ?? string.Empty,
                        dto.active_lower_fashion_id ?? string.Empty,
                        dto.active_lower_dye_id ?? string.Empty);
                }
                save.CosmeticOutfitCharacterId = dto.cosmetic_outfit_character_id ?? string.Empty;
                save.CosmeticAccessoryCharacterId = dto.cosmetic_accessory_character_id ?? string.Empty;
                foreach (CosmeticFavoriteDto cf in dto.cosmetic_favorites ?? Array.Empty<CosmeticFavoriteDto>())
                {
                    Check(cf != null && !string.IsNullOrWhiteSpace(cf.name), "invalid cosmetic favorite entry");
                    save._cosmeticFavorites.Add(new CosmeticFavoritePreset(
                        cf.name, cf.character_id, cf.outfit_character_id, cf.accessory_character_id,
                        cf.upper_fashion_id, cf.upper_dye_id, cf.lower_fashion_id, cf.lower_dye_id));
                }
            }

            if (dto.version >= 23)
            {
                save.WeaponQuestDone = dto.weapon_quest_done;
                save.ArmorQuestDone = dto.armor_quest_done;
                save.CradleFriendDuelDone = dto.cradle_friend_duel_done;
                string firstPolar = dto.first_loop_polar_mythic ?? string.Empty;
                Check(firstPolar.Length == 0 || firstPolar == "thunder" || firstPolar == "shadow",
                    "invalid first_loop_polar_mythic");
                save.FirstLoopPolarMythic = firstPolar;

                var seenGatekeepers = new HashSet<int>();
                foreach (int gk in dto.defeated_gatekeepers ?? Array.Empty<int>())
                {
                    Check(gk >= 1 && gk <= 8 && seenGatekeepers.Add(gk), "invalid defeated gatekeeper index");
                    save._defeatedGatekeepers.Add(gk);
                    save._visitedMotherSettlements.Add(gk);
                }

                var seenEvents = new HashSet<string>(StringComparer.Ordinal);
                foreach (string ev in dto.completed_story_events ?? Array.Empty<string>())
                {
                    Check(CraftInventory.ValidId(ev) && seenEvents.Add(ev), "invalid completed story event id");
                    save._completedStoryEvents.Add(ev);
                }

                var seenMythics = new HashSet<string>(StringComparer.Ordinal);
                foreach (string m in dto.captured_mythics ?? Array.Empty<string>())
                {
                    Check(CraftInventory.ValidId(m) && seenMythics.Add(m), "invalid captured mythic id");
                    save._capturedMythics.Add(m);
                }

                var seenRoamers = new HashSet<string>(StringComparer.Ordinal);
                foreach (RoamingMythicDto rm in dto.roaming_mythics ?? Array.Empty<RoamingMythicDto>())
                {
                    Check(rm != null && CraftInventory.ValidId(rm.id) && seenRoamers.Add(rm.id),
                        "invalid or duplicate roaming mythic id");
                    Check(CraftInventory.ValidId(rm.planet_id) && rm.region_index >= 0,
                        "invalid roaming mythic location");
                    Check(rm.hp_permille >= 1 && rm.hp_permille <= 1000, "roaming mythic hp_permille out of range");
                    Check(string.IsNullOrEmpty(rm.status_ailment_id) || CraftInventory.ValidId(rm.status_ailment_id),
                        "invalid roaming mythic status_ailment_id");
                    if (!save._capturedMythics.Contains(rm.id))
                    {
                        save._roamingMythics.Add(new RoamingMythicSaveEntry(
                            rm.id, rm.planet_id, rm.region_index, rm.hp_permille, rm.status_ailment_id));
                    }
                }
            }

            if (dto.version >= 25)
            {
                string tracked = dto.tracked_quest_id ?? string.Empty;
                Check(tracked.Length == 0 || CraftInventory.ValidId(tracked), "invalid tracked_quest_id");
                save.TrackedQuestId = tracked;

                var seenSideQuests = new HashSet<string>(StringComparer.Ordinal);
                foreach (string sq in dto.completed_side_quests ?? Array.Empty<string>())
                {
                    Check(CraftInventory.ValidId(sq) && seenSideQuests.Add(sq), "invalid completed side quest id");
                    save._completedSideQuests.Add(sq);
                }
            }

            if (dto.version >= 26)
            {
                BoxFolderDto[] folderDtos = dto.box_folders ?? Array.Empty<BoxFolderDto>();
                Check(folderDtos.Length <= BoxFolder.MaxFolders, "too many creature box folders");
                int nextFolderId = dto.box_next_folder_id == 0 ? 1 : dto.box_next_folder_id;
                Check(nextFolderId >= 1, "invalid box_next_folder_id");

                var folderList = new List<BoxFolder>(folderDtos.Length);
                var folderMap = new Dictionary<int, BoxFolder>(folderDtos.Length);
                int maxFolderId = 0;
                foreach (BoxFolderDto fd in folderDtos)
                {
                    Check(fd != null && fd.id >= 1 && fd.parent_id >= 0 && fd.parent_id != fd.id &&
                        BoxFolder.IsValidName(fd.name), "invalid creature box folder entry");
                    Check(!folderMap.ContainsKey(fd.id), "duplicate creature box folder id");
                    var folder = new BoxFolder(fd.id, fd.parent_id, fd.name);
                    folderMap.Add(folder.Id, folder);
                    folderList.Add(folder);
                    if (folder.Id > maxFolderId) maxFolderId = folder.Id;
                }

                Check(nextFolderId > maxFolderId, "box_next_folder_id must exceed all folder ids");

                var siblingNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < folderList.Count; i++)
                {
                    BoxFolder f = folderList[i];
                    Check(f.ParentId == BoxFolder.RootId || folderMap.ContainsKey(f.ParentId),
                        "creature box folder parent does not exist");
                    Check(siblingNames.Add(f.ParentId + ":" + f.Name), "duplicate sibling creature box folder name");

                    int depth = 0;
                    int cursor = f.Id;
                    var visited = new HashSet<int>();
                    while (cursor != BoxFolder.RootId)
                    {
                        Check(visited.Add(cursor), "creature box folder cycle detected");
                        depth++;
                        Check(depth <= BoxFolder.MaxDepth, "creature box folder depth exceeds limit");
                        cursor = folderMap[cursor].ParentId;
                    }
                }

                BoxAssignmentDto[] assignDtos = dto.box_assignments ?? Array.Empty<BoxAssignmentDto>();
                var assignList = new List<KeyValuePair<int, int>>(assignDtos.Length);
                var seenCreatures = new HashSet<int>();
                foreach (BoxAssignmentDto ad in assignDtos)
                {
                    Check(ad != null && ids.Contains(ad.instance_id) && seenCreatures.Add(ad.instance_id),
                        "invalid or duplicate creature box assignment");
                    Check(ad.folder_id == BoxFolder.RootId || folderMap.ContainsKey(ad.folder_id),
                        "creature box assignment references missing folder");
                    assignList.Add(new KeyValuePair<int, int>(ad.instance_id, ad.folder_id));
                }

                save._creatureBox.Restore(nextFolderId, folderList, assignList);
            }

            if (dto.version >= 27)
            {
                HomesteadDto[] homesteadDtos = dto.homesteads ?? Array.Empty<HomesteadDto>();
                Check(homesteadDtos.Length <= HomesteadPlanet.MaxHomesteadSlots, "too many homesteads");
                int nextHomesteadId = dto.homestead_next_id == 0 ? 1 : dto.homestead_next_id;
                Check(nextHomesteadId >= 1, "invalid homestead_next_id");

                var inPartners = new HashSet<int>();
                foreach (PartnerPair pair in save._partners)
                {
                    inPartners.Add(pair.SubInstanceId);
                }

                var stationedAcrossAll = new HashSet<int>();
                var seenHomesteadIds = new HashSet<int>();
                var seenPlanets = new HashSet<string>(StringComparer.Ordinal);
                int maxHomesteadId = 0;
                foreach (HomesteadDto hd in homesteadDtos)
                {
                    Check(hd != null && hd.homestead_id >= 1 && seenHomesteadIds.Add(hd.homestead_id),
                        "invalid or duplicate homestead_id");
                    Check(!string.IsNullOrWhiteSpace(hd.display_name), "homestead display_name is required");
                    ulong hSeed = unchecked((ulong)hd.seed);
                    Check(hSeed > 0UL && CraftInventory.ValidId(hd.planet_type_id), "invalid homestead seed or planet_type_id");
                    Check(seenPlanets.Add(hSeed + ":" + hd.planet_type_id), "duplicate homestead planet");
                    Check(Enum.IsDefined(typeof(PlanetSize), hd.planet_size), "invalid homestead planet_size");
                    Check(Enum.IsDefined(typeof(CreatureStage), hd.boss_stage), "invalid homestead boss_stage");
                    Check(TryParseElement(hd.main_element, out Element mainElement), "invalid homestead main_element");
                    Check(hd.guardian_boss_instance_id >= 1 && ids.Contains(hd.guardian_boss_instance_id),
                        "homestead guardian_boss_instance_id must be owned");

                    int nextPlacementId = hd.next_placement_id <= 0 ? 1 : hd.next_placement_id;
                    var h = new HomesteadPlanet(
                        hd.homestead_id,
                        hd.display_name,
                        hSeed,
                        hd.planet_type_id,
                        (PlanetSize)hd.planet_size,
                        (CreatureStage)hd.boss_stage,
                        mainElement,
                        hd.guardian_boss_instance_id,
                        nextPlacementId);

                    foreach (HomesteadAssignmentDto ad in hd.assignments ?? Array.Empty<HomesteadAssignmentDto>())
                    {
                        Check(ad != null && Enum.IsDefined(typeof(HomesteadJob), ad.job),
                            "invalid homestead assignment job");
                        if (ad.creature_instance_id < 1 || !ids.Contains(ad.creature_instance_id))
                        {
                            continue;
                        }

                        if (inParty.Contains(ad.creature_instance_id) ||
                            inPartners.Contains(ad.creature_instance_id) ||
                            !stationedAcrossAll.Add(ad.creature_instance_id))
                        {
                            continue;
                        }

                        if (h.Assignments.Count < HomesteadPlanet.MaxStationedCreatures)
                        {
                            h.AssignCreature(ad.creature_instance_id, (HomesteadJob)ad.job);
                        }
                    }

                    HomesteadPlacedDto[] placedDtos = hd.placed_items ?? Array.Empty<HomesteadPlacedDto>();
                    Check(placedDtos.Length <= HomesteadPlanet.MaxPlacedItems, "too many homestead placed_items");
                    var seenPlacements = new HashSet<int>();
                    foreach (HomesteadPlacedDto pd in placedDtos)
                    {
                        Check(pd != null && pd.placement_id >= 1 && seenPlacements.Add(pd.placement_id),
                            "invalid or duplicate homestead placement_id");
                        Check(Enum.IsDefined(typeof(HomesteadItemKind), pd.kind), "invalid homestead item kind");
                        Check(CraftInventory.ValidId(pd.catalog_id), "invalid homestead item catalog_id");
                        Check(pd.arch_region >= 0 && pd.arch_region <= 9, "homestead item arch_region out of range");
                        Check(pd.arch_era >= 0 && pd.arch_era <= 7, "homestead item arch_era out of range");
                        Check(!float.IsNaN(pd.dir_x) && !float.IsInfinity(pd.dir_x)
                              && !float.IsNaN(pd.dir_y) && !float.IsInfinity(pd.dir_y)
                              && !float.IsNaN(pd.dir_z) && !float.IsInfinity(pd.dir_z),
                            "homestead item direction must be finite");
                        double dirLenSq = (double)pd.dir_x * pd.dir_x + (double)pd.dir_y * pd.dir_y + (double)pd.dir_z * pd.dir_z;
                        Check(dirLenSq > 1e-8, "homestead item direction must be non-zero");
                        Check(!float.IsNaN(pd.yaw_deg) && !float.IsInfinity(pd.yaw_deg),
                            "homestead item yaw_deg must be finite");
                        Check(pd.build_progress_ppm >= 0 && pd.build_progress_ppm <= HomesteadPlacedItem.FullBuildProgressPpm,
                            "homestead item build_progress_ppm out of range");
                        h.RestorePlacedItem(new HomesteadPlacedItem(
                            pd.placement_id,
                            (HomesteadItemKind)pd.kind,
                            pd.catalog_id,
                            pd.arch_region,
                            pd.arch_era,
                            pd.dir_x,
                            pd.dir_y,
                            pd.dir_z,
                            pd.yaw_deg,
                            pd.build_progress_ppm));
                    }

                    foreach (MaterialDto md in hd.pending_materials ?? Array.Empty<MaterialDto>())
                    {
                        Element matElem = default;
                        Check(md != null && TryParseElement(md.element, out matElem),
                            "invalid homestead pending material element");
                        Check(md.tier >= 1 && md.tier <= MaterialDrops.MaxTier && md.qty >= 1,
                            "invalid homestead pending material tier or qty");
                        h.AddPendingMaterial(new MaterialKey(matElem, md.tier), md.qty);
                    }

                    foreach (HomesteadCraftDto cd in hd.pending_craft_items ?? Array.Empty<HomesteadCraftDto>())
                    {
                        Check(cd != null && CraftInventory.ValidId(cd.id) && cd.qty >= 1,
                            "invalid homestead pending craft item");
                        h.AddPendingCraftItem(cd.id, cd.qty);
                    }

                    if (!string.IsNullOrWhiteSpace(hd.access_control_json))
                    {
                        h.SetAccessControlJson(hd.access_control_json);
                    }

                    if (h.HomesteadId > maxHomesteadId) maxHomesteadId = h.HomesteadId;
                    save._homesteads.Add(h);
                }

                save._nextHomesteadId = Math.Max(nextHomesteadId, maxHomesteadId + 1);
            }

            if (dto.version >= 28 && !string.IsNullOrWhiteSpace(dto.follower_character_id))
            {
                Check(Enum.IsDefined(typeof(FollowerLoadoutMode), dto.follower_loadout_mode),
                    "invalid follower_loadout_mode");
                var fMode = (FollowerLoadoutMode)dto.follower_loadout_mode;
                int fCreatureId = dto.follower_custom_creature_id;
                Check(fCreatureId >= 0, "invalid follower_custom_creature_id");
                if (fMode == FollowerLoadoutMode.Custom && fCreatureId > 0)
                {
                    Check(ids.Contains(fCreatureId), "follower_custom_creature_id must be owned");
                }

                var fGear = new List<EquippedItem>();
                foreach (EquipmentDto eq in dto.follower_custom_equipment ?? Array.Empty<EquipmentDto>())
                {
                    Check(eq != null && !string.IsNullOrEmpty(eq.slot) && !string.IsNullOrEmpty(eq.item),
                        "invalid follower custom equipment entry");
                    fGear.Add(EntryFromDto(dto.version, eq, eq.slot));
                }

                save.ActiveFollower = new CharacterFollowerConfig(
                    dto.follower_character_id, fMode, fCreatureId, fGear);
            }

            if (dto.version >= 30)
            {
                var pantryList = new List<FoodStack>();
                var seenPantry = new HashSet<string>(StringComparer.Ordinal);
                foreach (FoodStackDto fs in dto.food_pantry ?? Array.Empty<FoodStackDto>())
                {
                    Check(fs != null && CraftInventory.ValidId(fs.id) && fs.qty >= 1 && seenPantry.Add(fs.id),
                        "invalid food_pantry entry");
                    pantryList.Add(new FoodStack(fs.id, fs.qty));
                }
                save.ReplaceFoodPantry(pantryList);

                var bentoList = new List<FoodStack>();
                var seenBento = new HashSet<string>(StringComparer.Ordinal);
                long bentoTotal = 0;
                foreach (FoodStackDto fs in dto.bento_box ?? Array.Empty<FoodStackDto>())
                {
                    Check(fs != null && CraftInventory.ValidId(fs.id) && fs.qty >= 1 && seenBento.Add(fs.id),
                        "invalid bento_box entry");
                    bentoTotal += fs.qty;
                    Check(bentoTotal <= FoodPantryRules.MaxBentoCarryCount, "bento_box exceeds max carry cap");
                    bentoList.Add(new FoodStack(fs.id, fs.qty));
                }
                save.ReplaceBentoBox(bentoList);
            }

            if (dto.version >= 31)
            {
                var seenVisited = new HashSet<int>();
                foreach (int vs in dto.visited_mother_settlements ?? Array.Empty<int>())
                {
                    Check(vs >= 0 && vs <= 8 && seenVisited.Add(vs), "invalid visited_mother_settlements index");
                    save._visitedMotherSettlements.Add(vs);
                }

                int maxPinId = 0;
                var seenPinIds = new HashSet<int>();
                var countByPlanet = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (MapPinDto mp in dto.map_pins ?? Array.Empty<MapPinDto>())
                {
                    float lenSq = mp == null ? 0f : mp.dir_x * mp.dir_x + mp.dir_y * mp.dir_y + mp.dir_z * mp.dir_z;
                    Check(mp != null && mp.pin_id >= 1 && seenPinIds.Add(mp.pin_id) &&
                          !string.IsNullOrEmpty(mp.planet_id) && mp.kind >= 0 && mp.kind <= 3 &&
                          !float.IsNaN(lenSq) && !float.IsInfinity(lenSq) && lenSq > 1e-8f,
                        "invalid map_pins entry");
                    countByPlanet.TryGetValue(mp.planet_id, out int pc);
                    Check(pc + 1 <= MaxMapPins, "map_pins exceeds max per planet");
                    countByPlanet[mp.planet_id] = pc + 1;
                    save._mapPins.Add(new MapPinSaveEntry(mp.pin_id, mp.planet_id, mp.label,
                        mp.dir_x, mp.dir_y, mp.dir_z, mp.kind));
                    if (mp.pin_id > maxPinId) maxPinId = mp.pin_id;
                }

                save._nextMapPinId = Math.Max(maxPinId + 1, Math.Max(1, dto.next_map_pin_id));
                if (dto.tracked_map_pin_id != 0 && seenPinIds.Contains(dto.tracked_map_pin_id))
                {
                    save._trackedMapPinId = dto.tracked_map_pin_id;
                }
            }

            if (dto.version >= 32 && dto.pending_enchant_offer != null && dto.pending_enchant_offer.present)
            {
                PendingEnchantOfferDto po = dto.pending_enchant_offer;
                Check(po.owner >= 0 && EquipmentSlots.IsValid(po.equipment_slot) &&
                      po.enchant_slot_index >= 0 && po.enchant_slot_index < CraftingExpansionRules.MaxEnchantSlots &&
                      po.candidates != null && po.candidates.Length == CraftingExpansionRules.EnchantChoiceCount,
                    "invalid pending_enchant_offer");
                string itemId = string.IsNullOrEmpty(po.item_id) ? null : po.item_id;
                Check(itemId == null || CraftInventory.ValidId(itemId), "invalid pending_enchant_offer item_id");
                var candidates = new EnchantCandidate[po.candidates.Length];
                for (int i = 0; i < po.candidates.Length; i++)
                {
                    candidates[i] = FromEnchantCandidateDto(po.candidates[i]);
                }
                EnchantCandidate existing = po.has_existing ? FromEnchantCandidateDto(po.existing) : default;
                save._pendingEnchantOffer = new EnchantOffer(po.owner, po.equipment_slot, po.enchant_slot_index,
                    candidates, po.has_existing, existing, itemId);
            }

            // GD-08: Pre-v32 Cradle checkpoints used BeginnerFieldStep without GrassUpdraft (3 -> ReachBossLair, 4 -> Complete).
            if (dto.version < 32 && save.ActiveCheckpoint != null &&
                save.ActiveCheckpoint.WorldKind == SaveWorldKind.CradlePlanet &&
                (save.ActiveCheckpoint.BeginnerQuestPhase == 3 || save.ActiveCheckpoint.BeginnerQuestPhase == 4))
            {
                RunCheckpointSave oldCp = save.ActiveCheckpoint;
                save.SetCheckpoint(new RunCheckpointSave(
                    oldCp.WorldKind, oldCp.CheckpointKind, oldCp.PlanetSeed, oldCp.PlanetTypeId,
                    oldCp.PlanetSize, oldCp.BossStage, oldCp.PlayerDirX, oldCp.PlayerDirY, oldCp.PlayerDirZ,
                    oldCp.BeginnerQuestPhase + 1, oldCp.DiscoveredSettlements,
                    oldCp.SurfaceBossDefeated, oldCp.DungeonBossDefeated));
            }

            foreach (OwnedCreature creature in save.Owned) save.Codex.Record(CodexEvent.Capture, creature.SpeciesId);
            return save;
        }

        private static CheckpointDto ToCheckpointDto(RunCheckpointSave cp)
        {
            var settled = new int[cp.DiscoveredSettlements.Count];
            for (int i = 0; i < cp.DiscoveredSettlements.Count; i++)
            {
                settled[i] = cp.DiscoveredSettlements[i];
            }

            return new CheckpointDto
            {
                world_kind = (int)cp.WorldKind,
                checkpoint_kind = (int)cp.CheckpointKind,
                planet_seed = unchecked((long)cp.PlanetSeed),
                planet_type_id = cp.PlanetTypeId,
                planet_size = (int)cp.PlanetSize,
                boss_stage = (int)cp.BossStage,
                dir_x = cp.PlayerDirX,
                dir_y = cp.PlayerDirY,
                dir_z = cp.PlayerDirZ,
                beginner_quest_phase = cp.BeginnerQuestPhase,
                discovered_settlements = settled,
                surface_boss_defeated = cp.SurfaceBossDefeated,
                dungeon_boss_defeated = cp.DungeonBossDefeated,
            };
        }

        private static RunCheckpointSave FromCheckpointDto(CheckpointDto dto)
        {
            Check(Enum.IsDefined(typeof(SaveWorldKind), dto.world_kind), "invalid checkpoint world_kind");
            Check(Enum.IsDefined(typeof(SaveCheckpointKind), dto.checkpoint_kind), "invalid checkpoint_kind");
            Check(!string.IsNullOrWhiteSpace(dto.planet_type_id), "invalid checkpoint planet_type_id");
            Check(Enum.IsDefined(typeof(PlanetSize), dto.planet_size), "invalid checkpoint planet_size");
            Check(Enum.IsDefined(typeof(CreatureStage), dto.boss_stage), "invalid checkpoint boss_stage");
            Check(!float.IsNaN(dto.dir_x) && !float.IsInfinity(dto.dir_x) &&
                  !float.IsNaN(dto.dir_y) && !float.IsInfinity(dto.dir_y) &&
                  !float.IsNaN(dto.dir_z) && !float.IsInfinity(dto.dir_z), "invalid checkpoint player direction");
            Check(dto.beginner_quest_phase >= 0, "invalid checkpoint beginner_quest_phase");

            var worldKind = (SaveWorldKind)dto.world_kind;
            var cpKind = (SaveCheckpointKind)dto.checkpoint_kind;
            Check(SaveCheckpointPolicy.CanSaveCheckpoint(worldKind, cpKind, insideDungeon: false),
                "checkpoint_kind not valid for world_kind");

            if (dto.discovered_settlements != null)
            {
                foreach (int s in dto.discovered_settlements)
                {
                    Check(s >= 0, "invalid checkpoint discovered_settlement index");
                }
            }

            return new RunCheckpointSave(
                worldKind,
                cpKind,
                unchecked((ulong)dto.planet_seed),
                dto.planet_type_id,
                (PlanetSize)dto.planet_size,
                (CreatureStage)dto.boss_stage,
                dto.dir_x,
                dto.dir_y,
                dto.dir_z,
                dto.beginner_quest_phase,
                dto.discovered_settlements,
                dto.surface_boss_defeated,
                dto.dungeon_boss_defeated);
        }

        // Lower-case enum name ("light"): readable in the file and stable across enum reordering. Enum.Parse is not used
        // because it also accepts numeric strings ("8"), which would make a hand-edited save silently remap elements.
        private static string ElementId(Element e) => e.ToString().ToLowerInvariant();

        private static bool TryParseElement(string id, out Element element)
        {
            foreach (Element e in (Element[])Enum.GetValues(typeof(Element)))
            {
                if (ElementId(e) == id)
                {
                    element = e;
                    return true;
                }
            }

            element = default;
            return false;
        }

        private static void Check(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidDataException("lobby save: " + message);
            }
        }

        /// <summary>Loads from <paramref name="path"/>, or returns a new empty save when the file does not exist.</summary>
        /// <remarks>
        /// Pre: path non-empty; see FromJson. Post: see FromJson; when the file was an older format, the original bytes
        ///      exist at <paramref name="path"/> + ".v{N}.bak" (an existing backup is never overwritten).
        /// Side effects: reads the file; may write the backup.
        /// </remarks>
        public static LobbySave Load(string path, Progression progression, Func<string, CreatureStage?> stageOf)
        {
            Contract.Requires(!string.IsNullOrEmpty(path), "path must not be empty");
            if (!File.Exists(path))
            {
                return new LobbySave();
            }

            LobbySave save = FromJson(File.ReadAllText(path), progression, stageOf);
            // Migration is lossy by design (old evolution XP is dropped), so keep the original before Write replaces it.
            string backup = path + ".v" + save.LoadedFormatVersion + ".bak";
            if (save.LoadedFormatVersion < FormatVersion && !File.Exists(backup))
            {
                File.Copy(path, backup);
            }

            return save;
        }

        /// <summary>Sets cumulative player XP.</summary>
        /// <remarks>
        /// Pre: progression non-null; 0 &lt;= exp &lt;= progression.PlayerMaxExp (the same domain FromJson keeps, so
        ///      Write/Load and Clone agree — SOL W-B2-SOL-04). Post: PlayerExp == exp. Side effects: mutates this save.
        /// </remarks>
        public void SetPlayerExp(int exp, Progression progression)
        {
            Contract.Requires(progression != null, "progression is required");
            Contract.Requires(exp >= 0 && exp <= progression.PlayerMaxExp, "player exp must be in [0, PlayerMaxExp]");
            PlayerExp = exp;
        }

        internal void SetRawPlayerExp(int exp)
        {
            Contract.Requires(exp >= 0, "player exp must be >= 0");
            PlayerExp = exp;
        }

        /// <summary>Writes atomically to <paramref name="path"/> (flush-to-disk temp file + replace + rotating backups).</summary>
        /// <remarks>Pre: path non-empty; directory writable. Post: Load(path) equals this. Side effects: writes files.</remarks>
        public void Write(string path)
        {
            SaveSlotStore.WriteAtomicWithBackup(this, path);
        }

        private static LookDto ToDto(ItemLook look) => new LookDto
        {
            planet = look.Origin.PlanetTypeId, planet_seed = unchecked((long)look.Origin.PlanetSeed), seed = unchecked((long)look.Seed),
        };

        // JsonUtility fills a missing nested object with an empty instance, so "no look" is an empty planet id.
        private static bool TryFromDto(LookDto dto, out ItemLook look)
        {
            look = default;
            if (dto == null || !CraftInventory.ValidId(dto.planet)) return false;
            look = new ItemLook(new GearOrigin(dto.planet, unchecked((ulong)dto.planet_seed)), unchecked((ulong)dto.seed));
            return true;
        }

        private static EnchantCandidateDto ToEnchantCandidateDto(EnchantCandidate candidate)
        {
            CreatureAffixEffect[] raw = candidate.ToAffixEffects();
            var effDtos = new CreatureAffixEffectDto[raw.Length];
            for (int k = 0; k < raw.Length; k++)
            {
                effDtos[k] = new CreatureAffixEffectDto
                {
                    type = (int)raw[k].Type,
                    any_element = raw[k].AnyElement,
                    element = (int)raw[k].Element,
                    delta = raw[k].Delta,
                };
            }
            return new EnchantCandidateDto
            {
                floor_element = candidate.FloorElement.HasValue ? (int)candidate.FloorElement.Value + 1 : 0,
                effects = effDtos,
            };
        }

        private static EnchantCandidate FromEnchantCandidateDto(EnchantCandidateDto ed)
        {
            Check(ed != null, "null enchant candidate");
            Element? floor = null;
            if (ed.floor_element != 0)
            {
                int rawEl = ed.floor_element - 1;
                Check(Enum.IsDefined(typeof(Element), rawEl), "invalid pending enchant floor element");
                floor = (Element)rawEl;
            }
            int count = ed.effects == null ? 0 : ed.effects.Length;
            var rawEffects = new CreatureAffixEffect[count];
            for (int k = 0; k < count; k++)
            {
                CreatureAffixEffectDto ce = ed.effects[k];
                Check(ce != null && Enum.IsDefined(typeof(EffectType), ce.type) && Enum.IsDefined(typeof(Element), ce.element),
                    "pending enchant effect has undefined enum");
                var et = (EffectType)ce.type;
                var el = (Element)ce.element;
                Check(CreatureAffixEffect.IsValid(et, ce.any_element, el, ce.delta),
                    "pending enchant effect out of range");
                rawEffects[k] = new CreatureAffixEffect(et, ce.any_element, el, ce.delta);
            }
            return EnchantCandidate.FromAffixEffects(rawEffects, floor);
        }

        private static EquipmentDto ToEquipmentDto(EquippedItem item)
        {
            EquippedEnchantDto[] enchantDtos = Array.Empty<EquippedEnchantDto>();
            if (item.Enchants != null && item.Enchants.Count > 0)
            {
                enchantDtos = new EquippedEnchantDto[item.Enchants.Count];
                for (int i = 0; i < item.Enchants.Count; i++)
                {
                    EquippedEnchantSlot slot = item.Enchants[i];
                    CreatureAffixEffect[] raw = slot.ToAffixEffects();
                    var effDtos = new CreatureAffixEffectDto[raw.Length];
                    for (int k = 0; k < raw.Length; k++)
                    {
                        effDtos[k] = new CreatureAffixEffectDto
                        {
                            type = (int)raw[k].Type,
                            any_element = raw[k].AnyElement,
                            element = (int)raw[k].Element,
                            delta = raw[k].Delta,
                        };
                    }
                    enchantDtos[i] = new EquippedEnchantDto
                    {
                        slot_index = slot.SlotIndex,
                        floor_element = slot.FloorElement.HasValue ? (int)slot.FloorElement.Value + 1 : 0,
                        effects = effDtos,
                    };
                }
            }
            return new EquipmentDto
            {
                owner = item.Owner,
                slot = item.Slot,
                item = item.Item,
                look = ToDto(item.Look),
                durability = EquippedItem.DefaultMaxDurability,
                max_durability = EquippedItem.DefaultMaxDurability,
                enchants = enchantDtos,
            };
        }

        private static EquippedItem EntryFromDto(int version, EquipmentDto eq, string slot)
        {
            ItemLook look = ItemLook.Default(eq.item, 0);
            if (version >= 14 && eq.look != null && !string.IsNullOrEmpty(eq.look.planet))
            {
                Check(TryFromDto(eq.look, out ItemLook parsed), "invalid equipment look");
                look = parsed;
            }
            if (version < 29)
            {
                return new EquippedItem(eq.owner, slot, eq.item, look);
            }
            // REQ: crafting.md#製造擴充 (GD-01) — normalize any legacy v29 durability values to full on load.
            List<EquippedEnchantSlot> enchants = null;
            if (eq.enchants != null && eq.enchants.Length > 0)
            {
                enchants = new List<EquippedEnchantSlot>(eq.enchants.Length);
                var seen = new HashSet<int>();
                for (int i = 0; i < eq.enchants.Length; i++)
                {
                    EquippedEnchantDto ed = eq.enchants[i];
                    Check(ed != null && ed.slot_index >= 0 && ed.slot_index < CraftingExpansionRules.MaxEnchantSlots &&
                        seen.Add(ed.slot_index), "invalid or duplicate equipment enchant slot");
                    Element? floor = null;
                    if (ed.floor_element != 0)
                    {
                        int rawEl = ed.floor_element - 1;
                        Check(Enum.IsDefined(typeof(Element), rawEl), "invalid equipment enchant floor element");
                        floor = (Element)rawEl;
                    }
                    int count = ed.effects == null ? 0 : ed.effects.Length;
                    var rawEffects = new CreatureAffixEffect[count];
                    for (int k = 0; k < count; k++)
                    {
                        CreatureAffixEffectDto ce = ed.effects[k];
                        Check(ce != null && Enum.IsDefined(typeof(EffectType), ce.type) && Enum.IsDefined(typeof(Element), ce.element),
                            "equipment enchant effect has undefined enum");
                        var et = (EffectType)ce.type;
                        var el = (Element)ce.element;
                        Check(CreatureAffixEffect.IsValid(et, ce.any_element, el, ce.delta),
                            "equipment enchant effect out of range");
                        rawEffects[k] = new CreatureAffixEffect(et, ce.any_element, el, ce.delta);
                    }
                    enchants.Add(EquippedEnchantSlot.FromAffixEffects(ed.slot_index, rawEffects, floor));
                }
            }
            return new EquippedItem(eq.owner, slot, eq.item, look,
                EquippedItem.DefaultMaxDurability, EquippedItem.DefaultMaxDurability, enchants);
        }

#pragma warning disable 0649, IDE1006
        [Serializable] private sealed class Dto
        {
            public int version;
            public int next_instance_id;
            public string starter_line;
            public int[] party;
            public CreatureDto[] owned;
            public MaterialDto[] materials;
            public int player_exp;
            public PartnerDto[] partners;
            public EggDto[] eggs;
            public CraftDto[] craft_stock;
            public FoodStackDto[] food_pantry;
            public FoodStackDto[] bento_box;
            public EquipmentDto[] equipment;
            public CodexDto[] codex;
            public PresetDto[] presets;
            public OriginDto last_planet;
            public string character_id;
            public string friend_id;
            public string rival_id;
            public string rival_starter_id;
            public string friend_starter_id;
            public bool tutorial_done;
            public TrainerCountDto[] trainer_battles;
            public string[] completed_trials;
            public string[] discovered_recipes;
            public bool food_quest_done;
            public bool migratory_return_done;
            public bool rival_quest_done;
            public bool ng_plus_unlocked;
            public bool has_checkpoint;
            public CheckpointDto active_checkpoint;
            public int gold;
            public string cosmetic_character_id;
            public string active_upper_fashion_id;
            public string active_upper_dye_id;
            public string active_lower_fashion_id;
            public string active_lower_dye_id;
            public string cosmetic_outfit_character_id;
            public string cosmetic_accessory_character_id;
            public CosmeticFavoriteDto[] cosmetic_favorites;
            public bool weapon_quest_done;
            public bool armor_quest_done;
            public bool cradle_friend_duel_done;
            public string first_loop_polar_mythic;
            public int[] defeated_gatekeepers;
            public string[] completed_story_events;
            public string[] captured_mythics;
            public RoamingMythicDto[] roaming_mythics;
            public string tracked_quest_id;
            public string[] completed_side_quests;
            public int box_next_folder_id;
            public BoxFolderDto[] box_folders;
            public BoxAssignmentDto[] box_assignments;
            public int homestead_next_id;
            public HomesteadDto[] homesteads;
            public string follower_character_id;
            public int follower_loadout_mode;
            public int follower_custom_creature_id;
            public EquipmentDto[] follower_custom_equipment;
            public int[] visited_mother_settlements;
            public int next_map_pin_id;
            public int tracked_map_pin_id;
            public MapPinDto[] map_pins;
            public PendingEnchantOfferDto pending_enchant_offer;
        }

        [Serializable] private sealed class PendingEnchantOfferDto
        {
            public bool present;
            public int owner;
            public string equipment_slot;
            public int enchant_slot_index;
            public string item_id;
            public bool has_existing;
            public EnchantCandidateDto existing;
            public EnchantCandidateDto[] candidates;
        }

        [Serializable] private sealed class EnchantCandidateDto
        {
            public int floor_element;
            public CreatureAffixEffectDto[] effects;
        }

        [Serializable] private sealed class MapPinDto
        {
            public int pin_id;
            public string planet_id;
            public string label;
            public float dir_x;
            public float dir_y;
            public float dir_z;
            public int kind;
        }

        [Serializable] private sealed class HomesteadDto
        {
            public int homestead_id;
            public string display_name;
            public long seed;
            public string planet_type_id;
            public int planet_size;
            public int boss_stage;
            public string main_element;
            public int guardian_boss_instance_id;
            public int next_placement_id;
            public HomesteadAssignmentDto[] assignments;
            public HomesteadPlacedDto[] placed_items;
            public MaterialDto[] pending_materials;
            public HomesteadCraftDto[] pending_craft_items;
            public string access_control_json;
        }

        [Serializable] private sealed class HomesteadAssignmentDto
        {
            public int creature_instance_id;
            public int job;
        }

        [Serializable] private sealed class HomesteadPlacedDto
        {
            public int placement_id;
            public int kind;
            public string catalog_id;
            public int arch_region;
            public int arch_era;
            public float dir_x;
            public float dir_y;
            public float dir_z;
            public float yaw_deg;
            public int build_progress_ppm;
        }

        [Serializable] private sealed class HomesteadCraftDto
        {
            public string id;
            public int qty;
        }

        private static HomesteadDto[] ToHomesteadDtos(List<HomesteadPlanet> list)
        {
            var result = new HomesteadDto[list.Count];
            for (int i = 0; i < list.Count; i++)
            {
                HomesteadPlanet h = list[i];
                var assignments = new HomesteadAssignmentDto[h.Assignments.Count];
                for (int a = 0; a < h.Assignments.Count; a++)
                {
                    assignments[a] = new HomesteadAssignmentDto
                    {
                        creature_instance_id = h.Assignments[a].CreatureInstanceId,
                        job = (int)h.Assignments[a].Job,
                    };
                }

                var placed = new HomesteadPlacedDto[h.PlacedItems.Count];
                for (int p = 0; p < h.PlacedItems.Count; p++)
                {
                    HomesteadPlacedItem item = h.PlacedItems[p];
                    placed[p] = new HomesteadPlacedDto
                    {
                        placement_id = item.PlacementId,
                        kind = (int)item.Kind,
                        catalog_id = item.CatalogId,
                        arch_region = item.ArchRegion,
                        arch_era = item.ArchEra,
                        dir_x = item.DirX,
                        dir_y = item.DirY,
                        dir_z = item.DirZ,
                        yaw_deg = item.YawDeg,
                        build_progress_ppm = item.BuildProgressPpm,
                    };
                }

                var pendingMats = new MaterialDto[h.PendingMaterials.Count];
                for (int m = 0; m < h.PendingMaterials.Count; m++)
                {
                    MaterialStack ms = h.PendingMaterials[m];
                    pendingMats[m] = new MaterialDto
                    {
                        element = ElementId(ms.Key.Element),
                        tier = ms.Key.Tier,
                        qty = ms.Qty,
                    };
                }

                var pendingCrafts = new HomesteadCraftDto[h.PendingCraftItems.Count];
                for (int c = 0; c < h.PendingCraftItems.Count; c++)
                {
                    CraftStack cs = h.PendingCraftItems[c];
                    pendingCrafts[c] = new HomesteadCraftDto
                    {
                        id = cs.Id,
                        qty = cs.Quantity,
                    };
                }

                result[i] = new HomesteadDto
                {
                    homestead_id = h.HomesteadId,
                    display_name = h.DisplayName,
                    seed = unchecked((long)h.Seed),
                    planet_type_id = h.PlanetTypeId,
                    planet_size = (int)h.Size,
                    boss_stage = (int)h.BossStage,
                    main_element = ElementId(h.MainElement),
                    guardian_boss_instance_id = h.GuardianBossInstanceId,
                    next_placement_id = h.NextPlacementId,
                    assignments = assignments,
                    placed_items = placed,
                    pending_materials = pendingMats,
                    pending_craft_items = pendingCrafts,
                    access_control_json = h.AccessControlJson,
                };
            }
            return result;
        }

        [Serializable] private sealed class BoxFolderDto
        {
            public int id;
            public int parent_id;
            public string name;
        }

        [Serializable] private sealed class BoxAssignmentDto
        {
            public int instance_id;
            public int folder_id;
        }

        [Serializable] private sealed class RoamingMythicDto
        {
            public string id;
            public string planet_id;
            public int region_index;
            public int hp_permille;
            public string status_ailment_id;
        }

        [Serializable] private sealed class CosmeticFavoriteDto
        {
            public string name;
            public string character_id;
            public string outfit_character_id;
            public string accessory_character_id;
            public string upper_fashion_id;
            public string upper_dye_id;
            public string lower_fashion_id;
            public string lower_dye_id;
        }

        private static CosmeticFavoriteDto[] ToCosmeticFavoriteDtos(List<CosmeticFavoritePreset> list)
        {
            var result = new CosmeticFavoriteDto[list.Count];
            for (int i = 0; i < list.Count; i++)
            {
                CosmeticFavoritePreset p = list[i];
                result[i] = new CosmeticFavoriteDto
                {
                    name = p.Name,
                    character_id = p.CharacterId,
                    outfit_character_id = p.OutfitCharacterId,
                    accessory_character_id = p.AccessoryCharacterId,
                    upper_fashion_id = p.UpperFashionId,
                    upper_dye_id = p.UpperDyeId,
                    lower_fashion_id = p.LowerFashionId,
                    lower_dye_id = p.LowerDyeId,
                };
            }
            return result;
        }

        [Serializable] private sealed class CheckpointDto
        {
            public int world_kind;
            public int checkpoint_kind;
            public long planet_seed;
            public string planet_type_id;
            public int planet_size;
            public int boss_stage;
            public float dir_x;
            public float dir_y;
            public float dir_z;
            public int beginner_quest_phase;
            public int[] discovered_settlements;
            public bool surface_boss_defeated;
            public bool dungeon_boss_defeated;
        }

        [Serializable] private sealed class TrainerCountDto
        {
            public string id;
            public int count;
        }

        [Serializable] private sealed class PresetDto
        {
            public int slot;
            public string name;
            public int[] party;
            public PartnerDto[] partners;
            public EquipmentDto[] equipment;
            public VisualDto[] visuals;
        }

        [Serializable] private sealed class VisualDto
        {
            public int instance_id;
            public int vessel;
        }

        [Serializable] private sealed class CodexDto
        {
            public int kind;
            public string id;
            public int level;
        }

        [Serializable] private sealed class EquipmentDto
        {
            public int owner;
            public string slot;
            public string item;
            public LookDto look;
            public int durability;
            public int max_durability;
            public EquippedEnchantDto[] enchants;
        }

        [Serializable] private sealed class EquippedEnchantDto
        {
            public int slot_index;
            // Element + 1 so JsonUtility's default 0 reads as "null" rather than Metal.
            public int floor_element;
            public CreatureAffixEffectDto[] effects;
        }

        [Serializable] private sealed class FoodStackDto
        {
            public string id;
            public int qty;
        }

        [Serializable] private sealed class CraftDto
        {
            public string id;
            public int qty;
            public LookDto[] looks;
        }

        // Seeds are stored as their 64-bit pattern in a long: JsonUtility round-trips long exactly.
        [Serializable] private sealed class LookDto
        {
            public string planet;
            public long planet_seed;
            public long seed;
        }

        [Serializable] private sealed class OriginDto
        {
            public string planet;
            public long seed;
        }

        [Serializable] private sealed class EggDto
        {
            public string egg_id;
            public string species_id;
            public int vessel;
            public long progress_ppm;
            public int affix_tier;
        }

        [Serializable] private sealed class PartnerDto
        {
            public int main;
            public int sub;
        }

        [Serializable] private sealed class MaterialDto
        {
            public string element;
            public int tier;
            public int qty;
        }

        [Serializable] private sealed class CreatureDto
        {
            public int instance_id;
            public string species_id;
            public int vessel;
            public int visual_vessel;
            public int exp;
            public string niche_id;
            public int habit;
            // DielActivity + 1 so JsonUtility's default 0 reads as "not drawn" rather than Diurnal.
            public int diel;
            // 0 (below IndividualLook.MinSizePermille) = look not drawn; shade/marks are ignored then.
            public int look_size;
            public int look_shade;
            public int look_marks;
            public CreatureAffixDto affix;
        }

        [Serializable] private sealed class CreatureAffixDto
        {
            public int category;
            public int tier;
            // Element + 1 so JsonUtility's default 0 reads as "null" rather than Metal.
            public int floor_element;
            public CreatureAffixEffectDto[] effects;
        }

        [Serializable] private sealed class CreatureAffixEffectDto
        {
            public int type;
            public bool any_element;
            public int element;
            public int delta;
        }

        private static CreatureAffixDto ToAffixDto(CreatureAffix affix)
        {
            var effDtos = new CreatureAffixEffectDto[affix.Effects.Count];
            for (int i = 0; i < affix.Effects.Count; i++)
            {
                CreatureAffixEffect e = affix.Effects[i];
                effDtos[i] = new CreatureAffixEffectDto
                {
                    type = (int)e.Type,
                    any_element = e.AnyElement,
                    element = (int)e.Element,
                    delta = e.Delta,
                };
            }

            return new CreatureAffixDto
            {
                category = (int)affix.Category,
                tier = affix.Tier,
                floor_element = affix.FloorElement.HasValue ? (int)affix.FloorElement.Value + 1 : 0,
                effects = effDtos,
            };
        }

        private static CreatureAffix FromAffixDto(CreatureAffixDto dto)
        {
            Check(Enum.IsDefined(typeof(CreatureAffixCategory), dto.category) &&
                (CreatureAffixCategory)dto.category != CreatureAffixCategory.Auto,
                "creature affix has an invalid category");
            Check(dto.tier >= CreatureAffix.MinTier && dto.tier <= CreatureAffix.MaxTier,
                "creature affix has an out-of-range tier");
            Element? floorElement = null;
            if (dto.floor_element != 0)
            {
                Check(Enum.IsDefined(typeof(Element), dto.floor_element - 1),
                    "creature affix has an invalid floor_element");
                floorElement = (Element)(dto.floor_element - 1);
            }

            Check(dto.effects != null && dto.effects.Length >= 1 && dto.effects.Length <= CreatureAffix.MaxEffects,
                "creature affix has an invalid effects array");
            var effects = new CreatureAffixEffect[dto.effects.Length];
            for (int i = 0; i < dto.effects.Length; i++)
            {
                CreatureAffixEffectDto e = dto.effects[i];
                Check(e != null && Enum.IsDefined(typeof(EffectType), e.type) && Enum.IsDefined(typeof(Element), e.element),
                    "creature affix effect has an undefined enum");
                var effectType = (EffectType)e.type;
                var element = (Element)e.element;
                Check(CreatureAffixEffect.IsValid(effectType, e.any_element, element, e.delta),
                    "creature affix effect is out of range");
                effects[i] = new CreatureAffixEffect(effectType, e.any_element, element, e.delta);
            }

            var category = (CreatureAffixCategory)dto.category;
            Check(CreatureAffix.IsValid(category, dto.tier, floorElement, effects),
                "creature affix failed category validation");
            return new CreatureAffix(category, dto.tier, floorElement, effects);
        }
#pragma warning restore 0649, IDE1006
    }
}
