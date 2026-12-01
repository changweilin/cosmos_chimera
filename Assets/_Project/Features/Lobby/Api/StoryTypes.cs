using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Lobby
{
    /// <summary>Speaker category for story dialogue lines (worldview copy filled in later).</summary>
    /// <remarks>REQ: docs/design/lobby-meta.md. Pre: none. Post: defined enum. Side effects: none.</remarks>
    public enum StorySpeakerRole
    {
        Narrator = 0,
        Friend = 1,
        Rival = 2,
        Mythic = 3,
    }

    /// <summary>Action option offered at the end of a non-ambush companion or mythic story encounter.</summary>
    /// <remarks>REQ: docs/design/lobby-meta.md#地球大廳. Pre: none. Post: defined enum. Side effects: none.</remarks>
    public enum StoryChoiceKind
    {
        FightNow = 0,
        PrepareFirst = 1,
    }

    /// <summary>Kind of main-world or mythic storyline encounter.</summary>
    /// <remarks>REQ: docs/design/lobby-meta.md. Pre: none. Post: defined enum. Side effects: none.</remarks>
    public enum StoryEncounterKind
    {
        None = 0,
        FriendWelcome = 1,
        RivalOutpost = 2,
        CradleFriendDuel = 3,
        PolarMythic = 4,
        RivalFinale = 5,
        ArtOfWar = 6,
    }

    /// <summary>Canonical identifiers of the seven mythic beasts (風林火山雷陰＋孫子兵法).</summary>
    /// <remarks>REQ: docs/design/lobby-meta.md#神獸劇情, creatures.md#綜合值預算與三池交換. Pre: none. Post: defined enum. Side effects: none.</remarks>
    public enum MythicBeastId
    {
        Wind = 0,
        Forest = 1,
        Fire = 2,
        Mountain = 3,
        Thunder = 4,
        Shadow = 5,
        ArtOfWar = 6,
    }

    /// <summary>Celestial body hosting a roaming mythic beast.</summary>
    /// <remarks>REQ: docs/design/lobby-meta.md#神獸劇情. Pre: none. Post: defined enum. Side effects: none.</remarks>
    public enum StoryPlanetId
    {
        MotherPlanet = 0,
        CradleMoon = 1,
    }

    /// <summary>Mapping between <see cref="MythicBeastId"/> and canonical snake_case identifiers.</summary>
    /// <remarks>Pre: valid enum or string inputs. Post: stable ids and species line ids. Side effects: none.</remarks>
    public static class MythicBeastIds
    {
        /// <summary>Returns the canonical snake_case identifier for <paramref name="beast"/>.</summary>
        /// <remarks>Pre: beast is a defined MythicBeastId. Post: non-empty snake_case id. Side effects: none.</remarks>
        public static string ToId(MythicBeastId beast)
        {
            Contract.Requires(Enum.IsDefined(typeof(MythicBeastId), beast), "beast must be defined");
            return beast switch
            {
                MythicBeastId.Wind => "wind",
                MythicBeastId.Forest => "forest",
                MythicBeastId.Fire => "fire",
                MythicBeastId.Mountain => "mountain",
                MythicBeastId.Thunder => "thunder",
                MythicBeastId.Shadow => "shadow",
                MythicBeastId.ArtOfWar => "art_of_war",
                _ => throw new ArgumentOutOfRangeException(nameof(beast), beast, "undefined MythicBeastId"),
            };
        }

        /// <summary>Returns the canonical species <c>line_id</c> in game data for <paramref name="beast"/>.</summary>
        /// <remarks>
        /// Pre: beast is a defined MythicBeastId.
        /// Post: matches Data/_incoming mythic species line ids (<c>line_mythic_*</c>; <c>line_mythic_art_of_war</c> reserved).
        /// Side effects: none.
        /// </remarks>
        public static string SpeciesLineIdOf(MythicBeastId beast)
        {
            Contract.Requires(Enum.IsDefined(typeof(MythicBeastId), beast), "beast must be defined");
            return beast switch
            {
                MythicBeastId.Wind => "line_mythic_wind_pterosaur",
                MythicBeastId.Forest => "line_mythic_wood_sauropod",
                MythicBeastId.Fire => "line_mythic_fire_tyrannosaur",
                MythicBeastId.Mountain => "line_mythic_earth_tortoise",
                MythicBeastId.Thunder => "line_mythic_thunder_dragon",
                MythicBeastId.Shadow => "line_mythic_shadow_serpent",
                MythicBeastId.ArtOfWar => "line_mythic_art_of_war",
                _ => throw new ArgumentOutOfRangeException(nameof(beast), beast, "undefined MythicBeastId"),
            };
        }

        /// <summary>Parses a snake_case mythic id into <see cref="MythicBeastId"/>.</summary>
        /// <remarks>Pre: none. Post: returns true and sets beast iff id matches one of the 7 mythic ids. Side effects: none.</remarks>
        public static bool TryParse(string id, out MythicBeastId beast)
        {
            switch (id)
            {
                case "wind": beast = MythicBeastId.Wind; return true;
                case "forest": beast = MythicBeastId.Forest; return true;
                case "fire": beast = MythicBeastId.Fire; return true;
                case "mountain": beast = MythicBeastId.Mountain; return true;
                case "thunder": beast = MythicBeastId.Thunder; return true;
                case "shadow": beast = MythicBeastId.Shadow; return true;
                case "art_of_war": beast = MythicBeastId.ArtOfWar; return true;
                default:
                    beast = default;
                    return false;
            }
        }

        /// <summary>Returns the canonical snake_case planet id for <paramref name="planet"/>.</summary>
        /// <remarks>Pre: planet is a defined StoryPlanetId. Post: <c>mother_planet</c> or <c>cradle_moon</c>. Side effects: none.</remarks>
        public static string PlanetToId(StoryPlanetId planet)
        {
            Contract.Requires(Enum.IsDefined(typeof(StoryPlanetId), planet), "planet must be defined");
            return planet == StoryPlanetId.CradleMoon ? "cradle_moon" : "mother_planet";
        }

        /// <summary>Parses a canonical snake_case planet id into <see cref="StoryPlanetId"/>.</summary>
        /// <remarks>Pre: none. Post: true iff <c>mother_planet</c> or <c>cradle_moon</c>. Side effects: none.</remarks>
        public static bool TryParsePlanet(string id, out StoryPlanetId planet)
        {
            switch (id)
            {
                case "mother_planet": planet = StoryPlanetId.MotherPlanet; return true;
                case "cradle_moon": planet = StoryPlanetId.CradleMoon; return true;
                default:
                    planet = default;
                    return false;
            }
        }
    }

    /// <summary>One placeholder story dialogue line keyed for future localization/copywriting.</summary>
    /// <remarks>Pre: speaker and textKey non-null. Post: immutable record. Side effects: none.</remarks>
    public readonly struct StoryDialogueLine
    {
        /// <summary>Speaker role.</summary>
        /// <remarks>Pre: none. Post: defined role. Side effects: none.</remarks>
        public StorySpeakerRole Role { get; }

        /// <summary>Speaker display name (or placeholder title).</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string Speaker { get; }

        /// <summary>Localization key for this line (worldview/dialogue copy filled later).</summary>
        /// <remarks>Pre: none. Post: non-empty key. Side effects: none.</remarks>
        public string TextKey { get; }

        /// <summary>Placeholder text shown until copywriting is populated.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string PlaceholderText { get; }

        /// <summary>Creates a story dialogue line.</summary>
        /// <remarks>Pre: role defined; speaker non-null; textKey non-empty. Post: fields assigned. Side effects: none.</remarks>
        public StoryDialogueLine(StorySpeakerRole role, string speaker, string textKey, string placeholderText)
        {
            Contract.Requires(Enum.IsDefined(typeof(StorySpeakerRole), role), "role must be defined");
            Contract.Requires(speaker != null, "speaker must be non-null");
            Contract.Requires(!string.IsNullOrEmpty(textKey), "textKey must be non-empty");
            Role = role;
            Speaker = speaker;
            TextKey = textKey;
            PlaceholderText = placeholderText ?? string.Empty;
        }
    }

    /// <summary>One player choice in a story encounter prompt.</summary>
    /// <remarks>Pre: textKey non-empty. Post: immutable choice descriptor. Side effects: none.</remarks>
    public readonly struct StoryChoice
    {
        /// <summary>Action semantic of this choice.</summary>
        /// <remarks>Pre: none. Post: defined enum. Side effects: none.</remarks>
        public StoryChoiceKind Kind { get; }

        /// <summary>Localization key for the choice button label.</summary>
        /// <remarks>Pre: none. Post: non-empty string. Side effects: none.</remarks>
        public string TextKey { get; }

        /// <summary>Placeholder button label shown until copywriting is populated.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string PlaceholderLabel { get; }

        /// <summary>Creates a story choice.</summary>
        /// <remarks>Pre: kind defined; textKey non-empty. Post: fields assigned. Side effects: none.</remarks>
        public StoryChoice(StoryChoiceKind kind, string textKey, string placeholderLabel)
        {
            Contract.Requires(Enum.IsDefined(typeof(StoryChoiceKind), kind), "kind must be defined");
            Contract.Requires(!string.IsNullOrEmpty(textKey), "textKey must be non-empty");
            Kind = kind;
            TextKey = textKey;
            PlaceholderLabel = placeholderLabel ?? string.Empty;
        }
    }

    /// <summary>Runtime state of one Gold/Silver-style roaming mythic beast.</summary>
    /// <remarks>REQ: docs/design/lobby-meta.md#神獸劇情. Pre: valid bounds. Post: immutable record. Side effects: none.</remarks>
    public readonly struct RoamingMythicState
    {
        /// <summary>Which mythic beast is roaming.</summary>
        /// <remarks>Pre: none. Post: defined MythicBeastId. Side effects: none.</remarks>
        public MythicBeastId Beast { get; }

        /// <summary>Current host celestial body (Mother Planet or Cradle Moon).</summary>
        /// <remarks>Pre: none. Post: defined StoryPlanetId. Side effects: none.</remarks>
        public StoryPlanetId Planet { get; }

        /// <summary>Zero-based region index on <see cref="Planet"/>.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int RegionIndex { get; }

        /// <summary>Persisted HP in permille (1..1000) across flee encounters.</summary>
        /// <remarks>Pre: none. Post: 1..1000. Side effects: none.</remarks>
        public int HpPermille { get; }

        /// <summary>Persisted status ailment id across flee encounters, or empty string when healthy.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string StatusAilmentId { get; }

        /// <summary>Creates a roaming mythic state snapshot.</summary>
        /// <remarks>
        /// Pre: beast and planet defined; regionIndex &gt;= 0; hpPermille in 1..1000.
        /// Post: properties assigned. Side effects: none.
        /// </remarks>
        public RoamingMythicState(
            MythicBeastId beast,
            StoryPlanetId planet,
            int regionIndex,
            int hpPermille,
            string statusAilmentId)
        {
            Contract.Requires(Enum.IsDefined(typeof(MythicBeastId), beast), "beast must be defined");
            Contract.Requires(Enum.IsDefined(typeof(StoryPlanetId), planet), "planet must be defined");
            Contract.Requires(regionIndex >= 0, "regionIndex must be >= 0");
            Contract.Requires(hpPermille >= 1 && hpPermille <= 1000, "hpPermille must be in 1..1000");
            Beast = beast;
            Planet = planet;
            RegionIndex = regionIndex;
            HpPermille = hpPermille;
            StatusAilmentId = statusAilmentId ?? string.Empty;
        }
    }

    /// <summary>Pure immutable snapshot of story progress read from persistence.</summary>
    /// <remarks>Pre: valid counts and optional collections. Post: safe pure input for story rules. Side effects: none.</remarks>
    public sealed class StoryProgressSnapshot
    {
        private readonly HashSet<int> _defeatedGatekeepers;
        private readonly HashSet<string> _completedEvents;
        private readonly HashSet<string> _capturedMythics;
        private readonly HashSet<string> _completedTrials;
        private readonly HashSet<string> _completedSideQuests;

        /// <summary>True once the Cradle Moon beginner quest is completed.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool TutorialDone { get; }

        /// <summary>True once Town #2 food quest is completed.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool FoodQuestDone { get; }

        /// <summary>True once Town #4 Migratory Return quest is completed.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool MigratoryReturnDone { get; }

        /// <summary>True once Cradle Moon formal friend rematch is completed.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool CradleFriendDuelDone { get; }

        /// <summary>True once CityState #5 weapon line is completed.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool WeaponQuestDone { get; }

        /// <summary>True once Town #6 armor line is completed.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool ArmorQuestDone { get; }

        /// <summary>True once all 10 trials + rival finale are completed.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool RivalQuestDone { get; }

        /// <summary>True once New Game+ (二周目) is unlocked.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool NgPlusUnlocked { get; }

        /// <summary>Number of completed terrain trials (0..10).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int CompletedTrialsCount { get; }

        /// <summary>Loop-1 polar mythic claimed (<see cref="MythicBeastId.Thunder"/> or <see cref="MythicBeastId.Shadow"/>), or null.</summary>
        /// <remarks>Pre: none. Post: Thunder, Shadow, or null. Side effects: none.</remarks>
        public MythicBeastId? FirstLoopPolarMythic { get; }

        /// <summary>Active roaming mythic beasts.</summary>
        /// <remarks>Pre: none. Post: non-null read-only list. Side effects: none.</remarks>
        public IReadOnlyList<RoamingMythicState> RoamingMythics { get; }

        /// <summary>Pinned quest id for navigation, or empty string for automatic main-story tracking.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string TrackedQuestId { get; }

        /// <summary>Total count of completed side quests.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int CompletedSideQuestsCount => _completedSideQuests.Count;

        /// <summary>Constructs an immutable story progress snapshot.</summary>
        /// <remarks>
        /// Pre: completedTrialsCount &gt;= 0; firstLoopPolarMythic is null, Thunder, or Shadow.
        /// Post: snapshot initialized with defensive copies. Side effects: allocates internal sets.
        /// </remarks>
        public StoryProgressSnapshot(
            bool tutorialDone,
            bool foodQuestDone,
            bool migratoryReturnDone,
            bool cradleFriendDuelDone,
            bool weaponQuestDone,
            bool armorQuestDone,
            bool rivalQuestDone,
            bool ngPlusUnlocked,
            int completedTrialsCount,
            MythicBeastId? firstLoopPolarMythic,
            IEnumerable<int> defeatedGatekeepers = null,
            IEnumerable<string> completedEvents = null,
            IEnumerable<string> capturedMythics = null,
            IReadOnlyList<RoamingMythicState> roamingMythics = null,
            IEnumerable<string> completedTrials = null,
            IEnumerable<string> completedSideQuests = null,
            string trackedQuestId = null)
        {
            Contract.Requires(completedTrialsCount >= 0, "completedTrialsCount must be >= 0");
            Contract.Requires(!firstLoopPolarMythic.HasValue ||
                firstLoopPolarMythic.Value == MythicBeastId.Thunder ||
                firstLoopPolarMythic.Value == MythicBeastId.Shadow,
                "firstLoopPolarMythic must be null, Thunder, or Shadow");

            TutorialDone = tutorialDone;
            FoodQuestDone = foodQuestDone;
            MigratoryReturnDone = migratoryReturnDone;
            CradleFriendDuelDone = cradleFriendDuelDone;
            WeaponQuestDone = weaponQuestDone;
            ArmorQuestDone = armorQuestDone;
            RivalQuestDone = rivalQuestDone;
            NgPlusUnlocked = ngPlusUnlocked;

            _defeatedGatekeepers = defeatedGatekeepers != null
                ? new HashSet<int>(defeatedGatekeepers)
                : new HashSet<int>();
            _completedEvents = completedEvents != null
                ? new HashSet<string>(completedEvents, StringComparer.Ordinal)
                : new HashSet<string>(StringComparer.Ordinal);
            _capturedMythics = capturedMythics != null
                ? new HashSet<string>(capturedMythics, StringComparer.Ordinal)
                : new HashSet<string>(StringComparer.Ordinal);
            _completedTrials = completedTrials != null
                ? new HashSet<string>(completedTrials, StringComparer.Ordinal)
                : new HashSet<string>(StringComparer.Ordinal);
            _completedSideQuests = completedSideQuests != null
                ? new HashSet<string>(completedSideQuests, StringComparer.Ordinal)
                : new HashSet<string>(StringComparer.Ordinal);
            CompletedTrialsCount = Math.Max(completedTrialsCount, _completedTrials.Count);
            FirstLoopPolarMythic = firstLoopPolarMythic;
            RoamingMythics = roamingMythics ?? Array.Empty<RoamingMythicState>();
            TrackedQuestId = trackedQuestId ?? string.Empty;
        }

        /// <summary>True when companion gatekeeper at <paramref name="settlementIndex"/> (1..8) was defeated.</summary>
        /// <remarks>Pre: 0 &lt;= settlementIndex &lt;= 8. Post: true for index 0 or recorded indices. Side effects: none.</remarks>
        public bool HasDefeatedGatekeeper(int settlementIndex)
        {
            Contract.Requires(settlementIndex >= 0 && settlementIndex <= 8, "settlementIndex must be in 0..8");
            return settlementIndex == 0 || _defeatedGatekeepers.Contains(settlementIndex);
        }

        /// <summary>True when story event <paramref name="eventId"/> has been completed.</summary>
        /// <remarks>Pre: eventId non-empty. Post: boolean. Side effects: none.</remarks>
        public bool HasEvent(string eventId)
        {
            Contract.Requires(!string.IsNullOrEmpty(eventId), "eventId must be non-empty");
            return _completedEvents.Contains(eventId);
        }

        /// <summary>True when mythic beast <paramref name="beast"/> has been captured.</summary>
        /// <remarks>Pre: beast defined. Post: boolean. Side effects: none.</remarks>
        public bool HasCapturedMythic(MythicBeastId beast)
        {
            Contract.Requires(Enum.IsDefined(typeof(MythicBeastId), beast), "beast must be defined");
            return _capturedMythics.Contains(MythicBeastIds.ToId(beast));
        }

        /// <summary>True when terrain trial <paramref name="terrainId"/> badge has been earned.</summary>
        /// <remarks>Pre: terrainId non-empty. Post: boolean. Side effects: none.</remarks>
        public bool HasTrialBadge(string terrainId)
        {
            Contract.Requires(!string.IsNullOrEmpty(terrainId), "terrainId must be non-empty");
            return _completedTrials.Contains(terrainId);
        }

        /// <summary>True when side quest <paramref name="questId"/> has been completed.</summary>
        /// <remarks>Pre: questId non-empty. Post: boolean. Side effects: none.</remarks>
        public bool HasCompletedSideQuest(string questId)
        {
            Contract.Requires(!string.IsNullOrEmpty(questId), "questId must be non-empty");
            return _completedSideQuests.Contains(questId);
        }
    }

    /// <summary>Status entry for a main-story or mythic chapter shown in Quest Guide UI.</summary>
    /// <remarks>Pre: non-empty id and keys. Post: immutable record. Side effects: none.</remarks>
    public readonly struct StoryTrackStatus
    {
        /// <summary>Stable snake_case track id.</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public string Id { get; }

        /// <summary>Localization key for track title.</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public string TitleKey { get; }

        /// <summary>Placeholder title until copywriting is populated.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public string PlaceholderTitle { get; }

        /// <summary>Localization key for track summary.</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public string SummaryKey { get; }

        /// <summary>Placeholder summary until copywriting is populated.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public string PlaceholderSummary { get; }

        /// <summary>Whether prerequisites for this track are unlocked.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool Unlocked { get; }

        /// <summary>Whether this track is completed.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool Completed { get; }

        /// <summary>Creates a story track status entry.</summary>
        /// <remarks>Pre: id, titleKey, summaryKey non-empty. Post: fields assigned. Side effects: none.</remarks>
        public StoryTrackStatus(
            string id,
            string titleKey,
            string placeholderTitle,
            string summaryKey,
            string placeholderSummary,
            bool unlocked,
            bool completed)
        {
            Contract.Requires(!string.IsNullOrEmpty(id), "id must be non-empty");
            Contract.Requires(!string.IsNullOrEmpty(titleKey), "titleKey must be non-empty");
            Contract.Requires(!string.IsNullOrEmpty(summaryKey), "summaryKey must be non-empty");
            Id = id;
            TitleKey = titleKey;
            PlaceholderTitle = placeholderTitle ?? string.Empty;
            SummaryKey = summaryKey;
            PlaceholderSummary = placeholderSummary ?? string.Empty;
            Unlocked = unlocked;
            Completed = completed;
        }
    }

    /// <summary>Complete plan for one triggered story encounter (dialogue, choices, healing, boss team).</summary>
    /// <remarks>Pre: constructed by <see cref="MainStoryRules"/> or <see cref="MythicStoryRules"/>. Post: immutable plan. Side effects: none.</remarks>
    public sealed class StoryEncounterPlan
    {
        /// <summary>True when no encounter applies.</summary>
        /// <remarks>Pre: none. Post: Kind == StoryEncounterKind.None. Side effects: none.</remarks>
        public static readonly StoryEncounterPlan None = new StoryEncounterPlan(
            StoryEncounterKind.None, string.Empty, -1, false, false, null, null, null, null, null);

        /// <summary>Kind of encounter.</summary>
        /// <remarks>Pre: none. Post: defined enum. Side effects: none.</remarks>
        public StoryEncounterKind Kind { get; }

        /// <summary>Stable story event identifier persisted on completion.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string EventId { get; }

        /// <summary>Associated settlement index (0..8), or -1 if not tied to a Mother Planet settlement.</summary>
        /// <remarks>Pre: none. Post: -1..8. Side effects: none.</remarks>
        public int SettlementIndex { get; }

        /// <summary>True when this encounter sits outside the settlement gate (Rival outpost); false when inside plaza.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool IsOutpostOutsideGate { get; }

        /// <summary>True when the companion/campfire heals the player team to full HP before combat.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool HealsTeamBeforeBattle { get; }

        /// <summary>Primary mythic beast involved, if any.</summary>
        /// <remarks>Pre: none. Post: nullable MythicBeastId. Side effects: none.</remarks>
        public MythicBeastId? PrimaryMythic { get; }

        /// <summary>Full mythic team deployed in boss battle (e.g. Thunder+Wind+Fire or Shadow+Mountain+Forest).</summary>
        /// <remarks>Pre: none. Post: non-null read-only list. Side effects: none.</remarks>
        public IReadOnlyList<MythicBeastId> BossTeam { get; }

        /// <summary>Localization key for the 45 m preview banner before interaction.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string PreviewKey { get; }

        /// <summary>Placeholder preview banner text.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string PreviewPlaceholder { get; }

        /// <summary>Ordered placeholder dialogue lines.</summary>
        /// <remarks>Pre: none. Post: non-null read-only list. Side effects: none.</remarks>
        public IReadOnlyList<StoryDialogueLine> Dialogue { get; }

        /// <summary>Player choices (typically FightNow / PrepareFirst).</summary>
        /// <remarks>Pre: none. Post: non-null read-only list. Side effects: none.</remarks>
        public IReadOnlyList<StoryChoice> Choices { get; }

        /// <summary>Constructs a story encounter plan.</summary>
        /// <remarks>Pre: kind defined; settlementIndex in -1..8. Post: fields assigned. Side effects: none.</remarks>
        public StoryEncounterPlan(
            StoryEncounterKind kind,
            string eventId,
            int settlementIndex,
            bool isOutpostOutsideGate,
            bool healsTeamBeforeBattle,
            MythicBeastId? primaryMythic,
            IReadOnlyList<MythicBeastId> bossTeam,
            string previewKey,
            string previewPlaceholder,
            IReadOnlyList<StoryDialogueLine> dialogue,
            IReadOnlyList<StoryChoice> choices = null)
        {
            Contract.Requires(Enum.IsDefined(typeof(StoryEncounterKind), kind), "kind must be defined");
            Contract.Requires(settlementIndex >= -1 && settlementIndex <= 8, "settlementIndex must be in -1..8");
            Kind = kind;
            EventId = eventId ?? string.Empty;
            SettlementIndex = settlementIndex;
            IsOutpostOutsideGate = isOutpostOutsideGate;
            HealsTeamBeforeBattle = healsTeamBeforeBattle;
            PrimaryMythic = primaryMythic;
            BossTeam = bossTeam ?? Array.Empty<MythicBeastId>();
            PreviewKey = previewKey ?? string.Empty;
            PreviewPlaceholder = previewPlaceholder ?? string.Empty;
            Dialogue = dialogue ?? Array.Empty<StoryDialogueLine>();
            Choices = choices ?? Array.Empty<StoryChoice>();
        }
    }
}
