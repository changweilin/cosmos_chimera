using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Core.Audio
{
    /// <summary>High-level gameplay audio states driving BGM routing and bus ducking.</summary>
    /// <remarks>
    /// Pre: none.
    /// Post: enumerates all seven canonical P7-03 audio routing states.
    /// Side effects: none.
    /// </remarks>
    public enum AudioGameState
    {
        /// <summary>Default overworld or town exploration.</summary>
        Exploration = 0,

        /// <summary>NPC conversation or narrative cutscene prioritizing voice clarity.</summary>
        Dialogue = 1,

        /// <summary>Standard wild or trainer encounter prioritizing elemental SFX readability.</summary>
        NormalCombat = 2,

        /// <summary>Planet-scale or trial warden boss encounter.</summary>
        Boss = 3,

        /// <summary>SM-13 mythic beast encounter with peak orchestral intensity.</summary>
        Mythic = 4,

        /// <summary>Submerged underwater exploration or encounter with low-pass muffling.</summary>
        Underwater = 5,

        /// <summary>Paused menu state heavily ducking world audio while preserving UI clarity.</summary>
        Paused = 6
    }

    /// <summary>Logical audio mixer buses controlled by deterministic ducking profiles.</summary>
    /// <remarks>
    /// Pre: none.
    /// Post: enumerates the six canonical Cosmimera audio mixer buses.
    /// Side effects: none.
    /// </remarks>
    public enum AudioBus
    {
        /// <summary>Master output bus.</summary>
        Master = 0,

        /// <summary>Streaming background music bus.</summary>
        Bgm = 1,

        /// <summary>Combat, elemental, and world sound effects bus.</summary>
        Sfx = 2,

        /// <summary>Biome and environmental ambience bus.</summary>
        Ambient = 3,

        /// <summary>User interface feedback bus.</summary>
        Ui = 4,

        /// <summary>Character voice and dialogue cue bus.</summary>
        Voice = 5
    }

    /// <summary>Planet-scale boss tiers mapped to the four rousing boss BGM tracks.</summary>
    /// <remarks>
    /// Pre: none.
    /// Post: enumerates none plus the four canonical boss scale tiers.
    /// Side effects: none.
    /// </remarks>
    public enum BossScaleTier
    {
        /// <summary>No boss scale tier active.</summary>
        None = 0,

        /// <summary>Asteroid-class boss tier (<c>bgm_boss_asteroid</c>).</summary>
        Asteroid = 1,

        /// <summary>Dwarf-planet-class boss tier (<c>bgm_boss_dwarf_planet</c>).</summary>
        DwarfPlanet = 2,

        /// <summary>Planet-class boss tier (<c>bgm_boss_planet</c>).</summary>
        Planet = 3,

        /// <summary>Supergiant-class boss tier (<c>bgm_boss_supergiant</c>).</summary>
        Supergiant = 4
    }

    /// <summary>The ten canonical creature and move elements for SFX slot resolution.</summary>
    /// <remarks>
    /// Pre: none.
    /// Post: enumerates all ten elements defined in <c>common.schema.json</c>.
    /// Side effects: none.
    /// </remarks>
    public enum AudioElement
    {
        /// <summary>Metal element.</summary>
        Metal = 0,

        /// <summary>Wood element.</summary>
        Wood = 1,

        /// <summary>Water element.</summary>
        Water = 2,

        /// <summary>Fire element.</summary>
        Fire = 3,

        /// <summary>Earth element.</summary>
        Earth = 4,

        /// <summary>Ice element.</summary>
        Ice = 5,

        /// <summary>Wind element.</summary>
        Wind = 6,

        /// <summary>Thunder element.</summary>
        Thunder = 7,

        /// <summary>Light element.</summary>
        Light = 8,

        /// <summary>Shadow element.</summary>
        Shadow = 9
    }

    /// <summary>Immutable input snapshot passed into <see cref="AudioRoutingRules.Evaluate"/>.</summary>
    /// <remarks>
    /// Pre: <see cref="State"/> and <see cref="BossTier"/> must be defined enum values.
    /// Post: holds an immutable routing query context with normalized non-null string fields.
    /// Side effects: none.
    /// </remarks>
    public readonly struct AudioRoutingContext : IEquatable<AudioRoutingContext>
    {
        /// <summary>Current gameplay audio state.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns the requested <see cref="AudioGameState"/>.
        /// Side effects: none.
        /// </remarks>
        public AudioGameState State { get; }

        /// <summary>Requested scene BGM track ID (e.g., <c>bgm_forest</c>).</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns a non-null track ID string (empty string if omitted).
        /// Side effects: none.
        /// </remarks>
        public string SceneTrackId { get; }

        /// <summary>Active boss scale tier when in <see cref="AudioGameState.Boss"/>.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns the configured <see cref="BossScaleTier"/>.
        /// Side effects: none.
        /// </remarks>
        public BossScaleTier BossTier { get; }

        /// <summary>Optional SM-13 mythic lineage ID when in <see cref="AudioGameState.Mythic"/>.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns a non-null lineage ID string (empty string if omitted).
        /// Side effects: none.
        /// </remarks>
        public string MythicLineId { get; }

        /// <summary>True when a boss or mythic encounter has entered its enraged/overload phase.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns true if phase escalation is active.
        /// Side effects: none.
        /// </remarks>
        public bool IsEnraged { get; }

        /// <summary>True when underwater low-pass muffling should be layered over the active state.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns true if underwater muffling override is active.
        /// Side effects: none.
        /// </remarks>
        public bool IsUnderwaterOverride { get; }

        /// <summary>Creates an immutable <see cref="AudioRoutingContext"/>.</summary>
        /// <remarks>
        /// Pre: <paramref name="state"/> and <paramref name="bossTier"/> are defined enum values.
        /// Post: all properties are initialized deterministically; null string inputs become empty strings.
        /// Side effects: throws <see cref="ContractException"/> in Editor/Development if enum values are undefined.
        /// </remarks>
        public AudioRoutingContext(
            AudioGameState state,
            string sceneTrackId,
            BossScaleTier bossTier = BossScaleTier.None,
            string mythicLineId = "",
            bool isEnraged = false,
            bool isUnderwaterOverride = false)
        {
            Contract.Requires(Enum.IsDefined(typeof(AudioGameState), state), "state must be a defined AudioGameState");
            Contract.Requires(Enum.IsDefined(typeof(BossScaleTier), bossTier), "bossTier must be a defined BossScaleTier");

            State = state;
            SceneTrackId = sceneTrackId ?? string.Empty;
            BossTier = bossTier;
            MythicLineId = mythicLineId ?? string.Empty;
            IsEnraged = isEnraged;
            IsUnderwaterOverride = isUnderwaterOverride;
        }

        /// <summary>Compares this context with another <see cref="AudioRoutingContext"/> for value equality.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns true iff all six fields match using ordinal string comparison.
        /// Side effects: none.
        /// </remarks>
        public bool Equals(AudioRoutingContext other)
        {
            return State == other.State
                && string.Equals(SceneTrackId, other.SceneTrackId, StringComparison.Ordinal)
                && BossTier == other.BossTier
                && string.Equals(MythicLineId, other.MythicLineId, StringComparison.Ordinal)
                && IsEnraged == other.IsEnraged
                && IsUnderwaterOverride == other.IsUnderwaterOverride;
        }

        /// <summary>Compares this context with an arbitrary object.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns true iff <paramref name="obj"/> is an equal <see cref="AudioRoutingContext"/>.
        /// Side effects: none.
        /// </remarks>
        public override bool Equals(object obj)
        {
            return obj is AudioRoutingContext other && Equals(other);
        }

        /// <summary>Computes a deterministic hash code for this context.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: equal contexts return identical hash codes.
        /// Side effects: none.
        /// </remarks>
        public override int GetHashCode()
        {
            unchecked
            {
                int hash = 17;
                hash = (hash * 31) + (int)State;
                hash = (hash * 31) + StringComparer.Ordinal.GetHashCode(SceneTrackId ?? string.Empty);
                hash = (hash * 31) + (int)BossTier;
                hash = (hash * 31) + StringComparer.Ordinal.GetHashCode(MythicLineId ?? string.Empty);
                hash = (hash * 31) + (IsEnraged ? 1 : 0);
                hash = (hash * 31) + (IsUnderwaterOverride ? 1 : 0);
                return hash;
            }
        }
    }

    /// <summary>Deterministic integer millibel (100 mB = 1.0 dB) ducking targets for all six audio buses.</summary>
    /// <remarks>
    /// Pre: all millibel values must be within [<see cref="AudioRoutingRules.MinBusMillibels"/>, <see cref="AudioRoutingRules.MaxBusMillibels"/>].
    /// Post: stores exact integer gain targets, low-pass cutoff frequency in Hz, and crossfade duration in ms.
    /// Side effects: none.
    /// </remarks>
    public readonly struct BusDuckingProfile : IEquatable<BusDuckingProfile>
    {
        /// <summary>Master bus target gain in millibels.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns an integer in [-8000, 0].
        /// Side effects: none.
        /// </remarks>
        public int MasterMb { get; }

        /// <summary>BGM bus target gain in millibels.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns an integer in [-8000, 0].
        /// Side effects: none.
        /// </remarks>
        public int BgmMb { get; }

        /// <summary>SFX bus target gain in millibels.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns an integer in [-8000, 0].
        /// Side effects: none.
        /// </remarks>
        public int SfxMb { get; }

        /// <summary>Ambient bus target gain in millibels.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns an integer in [-8000, 0].
        /// Side effects: none.
        /// </remarks>
        public int AmbientMb { get; }

        /// <summary>UI bus target gain in millibels.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns an integer in [-8000, 0].
        /// Side effects: none.
        /// </remarks>
        public int UiMb { get; }

        /// <summary>Voice bus target gain in millibels.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns an integer in [-8000, 0].
        /// Side effects: none.
        /// </remarks>
        public int VoiceMb { get; }

        /// <summary>Target low-pass filter cutoff frequency in Hz (22000 = bypassed/open).</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns a positive frequency in Hz within [200, 22050].
        /// Side effects: none.
        /// </remarks>
        public int LowPassCutoffHz { get; }

        /// <summary>Target crossfade and mixer snapshot transition duration in milliseconds.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns a non-negative duration in milliseconds.
        /// Side effects: none.
        /// </remarks>
        public int CrossfadeMs { get; }

        /// <summary>Creates an immutable <see cref="BusDuckingProfile"/> with clamped millibel gains.</summary>
        /// <remarks>
        /// Pre: <paramref name="lowPassCutoffHz"/> is in [200, 22050]; <paramref name="crossfadeMs"/> is in [0, 5000].
        /// Post: all bus gains are clamped to [<see cref="AudioRoutingRules.MinBusMillibels"/>, <see cref="AudioRoutingRules.MaxBusMillibels"/>].
        /// Side effects: throws <see cref="ContractException"/> in Editor/Development if cutoff or crossfade is out of range.
        /// </remarks>
        public BusDuckingProfile(
            int masterMb,
            int bgmMb,
            int sfxMb,
            int ambientMb,
            int uiMb,
            int voiceMb,
            int lowPassCutoffHz,
            int crossfadeMs)
        {
            Contract.Requires(lowPassCutoffHz >= 200 && lowPassCutoffHz <= 22050, "lowPassCutoffHz must be in [200, 22050]");
            Contract.Requires(crossfadeMs >= 0 && crossfadeMs <= 5000, "crossfadeMs must be in [0, 5000]");

            MasterMb = AudioRoutingRules.ClampMillibels(masterMb);
            BgmMb = AudioRoutingRules.ClampMillibels(bgmMb);
            SfxMb = AudioRoutingRules.ClampMillibels(sfxMb);
            AmbientMb = AudioRoutingRules.ClampMillibels(ambientMb);
            UiMb = AudioRoutingRules.ClampMillibels(uiMb);
            VoiceMb = AudioRoutingRules.ClampMillibels(voiceMb);
            LowPassCutoffHz = lowPassCutoffHz;
            CrossfadeMs = crossfadeMs;
        }

        /// <summary>Retrieves the target millibel gain for the specified <see cref="AudioBus"/>.</summary>
        /// <remarks>
        /// Pre: <paramref name="bus"/> must be a defined <see cref="AudioBus"/> value.
        /// Post: returns the corresponding integer millibel target in [-8000, 0].
        /// Side effects: throws <see cref="ArgumentOutOfRangeException"/> if <paramref name="bus"/> is undefined.
        /// </remarks>
        public int GetBusMillibels(AudioBus bus)
        {
            switch (bus)
            {
                case AudioBus.Master:
                    return MasterMb;
                case AudioBus.Bgm:
                    return BgmMb;
                case AudioBus.Sfx:
                    return SfxMb;
                case AudioBus.Ambient:
                    return AmbientMb;
                case AudioBus.Ui:
                    return UiMb;
                case AudioBus.Voice:
                    return VoiceMb;
                default:
                    throw new ArgumentOutOfRangeException(nameof(bus), bus, "Undefined AudioBus.");
            }
        }

        /// <summary>Compares this profile with another <see cref="BusDuckingProfile"/>.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns true iff all bus millibels, cutoff Hz, and crossfade ms are equal.
        /// Side effects: none.
        /// </remarks>
        public bool Equals(BusDuckingProfile other)
        {
            return MasterMb == other.MasterMb
                && BgmMb == other.BgmMb
                && SfxMb == other.SfxMb
                && AmbientMb == other.AmbientMb
                && UiMb == other.UiMb
                && VoiceMb == other.VoiceMb
                && LowPassCutoffHz == other.LowPassCutoffHz
                && CrossfadeMs == other.CrossfadeMs;
        }

        /// <summary>Compares this profile with an arbitrary object.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns true iff <paramref name="obj"/> is an equal <see cref="BusDuckingProfile"/>.
        /// Side effects: none.
        /// </remarks>
        public override bool Equals(object obj)
        {
            return obj is BusDuckingProfile other && Equals(other);
        }

        /// <summary>Computes a deterministic hash code for this profile.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: equal profiles return identical hash codes.
        /// Side effects: none.
        /// </remarks>
        public override int GetHashCode()
        {
            unchecked
            {
                int hash = 17;
                hash = (hash * 31) + MasterMb;
                hash = (hash * 31) + BgmMb;
                hash = (hash * 31) + SfxMb;
                hash = (hash * 31) + AmbientMb;
                hash = (hash * 31) + UiMb;
                hash = (hash * 31) + VoiceMb;
                hash = (hash * 31) + LowPassCutoffHz;
                hash = (hash * 31) + CrossfadeMs;
                return hash;
            }
        }
    }

    /// <summary>Immutable output decision returned by <see cref="AudioRoutingRules.Evaluate"/>.</summary>
    /// <remarks>
    /// Pre: <see cref="TargetBgmTrackId"/> must be a known BGM track ID from <c>bgm_prompts.json</c>.
    /// Post: encapsulates the resolved track ID, bus ducking profile, effective state, and priority flags.
    /// Side effects: none.
    /// </remarks>
    public readonly struct AudioRoutingDecision : IEquatable<AudioRoutingDecision>
    {
        /// <summary>Resolved canonical BGM track ID.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: always returns one of the 25 canonical <c>bgm_*</c> IDs.
        /// Side effects: none.
        /// </remarks>
        public string TargetBgmTrackId { get; }

        /// <summary>Resolved bus ducking targets and filter settings.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns the deterministic <see cref="BusDuckingProfile"/>.
        /// Side effects: none.
        /// </remarks>
        public BusDuckingProfile Ducking { get; }

        /// <summary>Effective audio state after resolving context rules.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns a defined <see cref="AudioGameState"/>.
        /// Side effects: none.
        /// </remarks>
        public AudioGameState EffectiveState { get; }

        /// <summary>True when boss-priority routing is active (Boss or Mythic).</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns true iff <see cref="EffectiveState"/> is Boss or Mythic.
        /// Side effects: none.
        /// </remarks>
        public bool IsBossPriority { get; }

        /// <summary>True when mythic-priority routing is active.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns true iff <see cref="EffectiveState"/> is Mythic.
        /// Side effects: none.
        /// </remarks>
        public bool IsMythicPriority { get; }

        /// <summary>Creates an immutable <see cref="AudioRoutingDecision"/>.</summary>
        /// <remarks>
        /// Pre: <paramref name="targetBgmTrackId"/> is a known canonical BGM track ID.
        /// Post: initializes all decision fields deterministically.
        /// Side effects: throws <see cref="ContractException"/> in Editor/Development if <paramref name="targetBgmTrackId"/> is unknown.
        /// </remarks>
        public AudioRoutingDecision(
            string targetBgmTrackId,
            BusDuckingProfile ducking,
            AudioGameState effectiveState,
            bool isBossPriority,
            bool isMythicPriority)
        {
            Contract.Requires(AudioRoutingRules.IsKnownBgmTrackId(targetBgmTrackId), "targetBgmTrackId must be a known bgm_prompts track ID");

            TargetBgmTrackId = targetBgmTrackId;
            Ducking = ducking;
            EffectiveState = effectiveState;
            IsBossPriority = isBossPriority;
            IsMythicPriority = isMythicPriority;
        }

        /// <summary>Compares this decision with another <see cref="AudioRoutingDecision"/>.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns true iff all fields are equal.
        /// Side effects: none.
        /// </remarks>
        public bool Equals(AudioRoutingDecision other)
        {
            return string.Equals(TargetBgmTrackId, other.TargetBgmTrackId, StringComparison.Ordinal)
                && Ducking.Equals(other.Ducking)
                && EffectiveState == other.EffectiveState
                && IsBossPriority == other.IsBossPriority
                && IsMythicPriority == other.IsMythicPriority;
        }

        /// <summary>Compares this decision with an arbitrary object.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns true iff <paramref name="obj"/> is an equal <see cref="AudioRoutingDecision"/>.
        /// Side effects: none.
        /// </remarks>
        public override bool Equals(object obj)
        {
            return obj is AudioRoutingDecision other && Equals(other);
        }

        /// <summary>Computes a deterministic hash code for this decision.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: equal decisions return identical hash codes.
        /// Side effects: none.
        /// </remarks>
        public override int GetHashCode()
        {
            unchecked
            {
                int hash = 17;
                hash = (hash * 31) + StringComparer.Ordinal.GetHashCode(TargetBgmTrackId ?? string.Empty);
                hash = (hash * 31) + Ducking.GetHashCode();
                hash = (hash * 31) + (int)EffectiveState;
                hash = (hash * 31) + (IsBossPriority ? 1 : 0);
                hash = (hash * 31) + (IsMythicPriority ? 1 : 0);
                return hash;
            }
        }
    }

    /// <summary>
    /// Pure deterministic BGM routing and bus ducking state machine for Cosmos Chimera (P7-03).
    /// Zero engine dependencies; all dB values are expressed in exact integer millibels (100 mB = 1.0 dB).
    /// </summary>
    /// <remarks>
    /// Pre: none (stateless pure rule engine).
    /// Post: every evaluation produces a deterministic, reproducible <see cref="AudioRoutingDecision"/> aligned with <c>Data/audio/audio-manifest.json</c>.
    /// Side effects: none.
    /// </remarks>
    public static class AudioRoutingRules
    {
        /// <summary>Minimum permitted bus attenuation in millibels (-80.0 dB silence floor).</summary>
        public const int MinBusMillibels = -8000;

        /// <summary>Maximum permitted bus attenuation in millibels (0.0 dB unity ceiling).</summary>
        public const int MaxBusMillibels = 0;

        /// <summary>Default exploration fallback track ID.</summary>
        public const string DefaultExplorationTrackId = "bgm_town";

        /// <summary>Default normal combat fallback track ID when scene track is unspecified.</summary>
        public const string DefaultCombatTrackId = "bgm_grassland";

        /// <summary>Canonical underwater BGM track ID.</summary>
        public const string UnderwaterTrackId = "bgm_deep_sea";

        /// <summary>Canonical asteroid-tier boss BGM track ID.</summary>
        public const string BossAsteroidTrackId = "bgm_boss_asteroid";

        /// <summary>Canonical dwarf-planet-tier boss BGM track ID.</summary>
        public const string BossDwarfPlanetTrackId = "bgm_boss_dwarf_planet";

        /// <summary>Canonical planet-tier boss BGM track ID.</summary>
        public const string BossPlanetTrackId = "bgm_boss_planet";

        /// <summary>Canonical supergiant-tier and mythic boss BGM track ID.</summary>
        public const string BossSupergiantTrackId = "bgm_boss_supergiant";

        /// <summary>Open (bypassed) low-pass filter cutoff frequency in Hz.</summary>
        public const int OpenLowPassCutoffHz = 22000;

        /// <summary>Underwater muffled low-pass filter cutoff frequency in Hz.</summary>
        public const int UnderwaterLowPassCutoffHz = 800;

        /// <summary>Paused menu soft low-pass filter cutoff frequency in Hz.</summary>
        public const int PausedLowPassCutoffHz = 1600;

        private static readonly HashSet<string> KnownBgmTrackIds = new HashSet<string>(StringComparer.Ordinal)
        {
            "bgm_town",
            "bgm_village",
            "bgm_forest",
            "bgm_rainforest",
            "bgm_mountain",
            "bgm_grassland",
            "bgm_desert",
            "bgm_icefield",
            "bgm_swamp",
            "bgm_beach",
            "bgm_ruins",
            "bgm_canyon",
            "bgm_space",
            "bgm_cave",
            "bgm_labyrinth",
            "bgm_deep_sea",
            "bgm_volcano",
            "bgm_tower",
            "bgm_laboratory",
            "bgm_ice_cap",
            "bgm_temple",
            "bgm_boss_asteroid",
            "bgm_boss_dwarf_planet",
            "bgm_boss_planet",
            "bgm_boss_supergiant"
        };

        private static readonly HashSet<string> KnownMythicLineIds = new HashSet<string>(StringComparer.Ordinal)
        {
            "line_mythic_wind_pterosaur",
            "line_mythic_wood_sauropod",
            "line_mythic_fire_tyrannosaur",
            "line_mythic_earth_triceratops",
            "line_mythic_thunder_garuda",
            "line_mythic_water_kunpeng"
        };

        /// <summary>Evaluates the target BGM track ID and six-bus ducking profile for a gameplay audio context.</summary>
        /// <remarks>
        /// Pre: <paramref name="context"/> has defined <see cref="AudioGameState"/> and <see cref="BossScaleTier"/> values.
        /// Post: returns an immutable <see cref="AudioRoutingDecision"/> whose <see cref="AudioRoutingDecision.TargetBgmTrackId"/> is guaranteed to be one of the 25 canonical tracks.
        /// Side effects: none.
        /// </remarks>
        public static AudioRoutingDecision Evaluate(AudioRoutingContext context)
        {
            Contract.Requires(Enum.IsDefined(typeof(AudioGameState), context.State), "context.State must be a defined AudioGameState");
            Contract.Requires(Enum.IsDefined(typeof(BossScaleTier), context.BossTier), "context.BossTier must be a defined BossScaleTier");

            string targetTrack = ResolveBgmTrackId(
                context.State,
                context.SceneTrackId,
                context.BossTier,
                context.MythicLineId,
                context.IsEnraged);

            BusDuckingProfile ducking = ResolveDucking(context.State, context.IsUnderwaterOverride);
            bool isMythic = context.State == AudioGameState.Mythic;
            bool isBoss = context.State == AudioGameState.Boss || isMythic;

            AudioRoutingDecision decision = new AudioRoutingDecision(
                targetTrack,
                ducking,
                context.State,
                isBoss,
                isMythic);

            Contract.Ensures(IsKnownBgmTrackId(decision.TargetBgmTrackId), "Resolved BGM track ID must exist in canonical 25-track table");
            return decision;
        }

        /// <summary>Deterministically resolves the canonical BGM track ID for the given state and encounter metadata.</summary>
        /// <remarks>
        /// Pre: <paramref name="state"/> and <paramref name="bossTier"/> are defined enum values.
        /// Post: returns one of the 25 canonical <c>bgm_*</c> track IDs aligned with <c>tools/audio/bgm_prompts.json</c>.
        /// Side effects: none.
        /// </remarks>
        public static string ResolveBgmTrackId(
            AudioGameState state,
            string sceneTrackId,
            BossScaleTier bossTier = BossScaleTier.None,
            string mythicLineId = "",
            bool isEnraged = false)
        {
            Contract.Requires(Enum.IsDefined(typeof(AudioGameState), state), "state must be a defined AudioGameState");
            Contract.Requires(Enum.IsDefined(typeof(BossScaleTier), bossTier), "bossTier must be a defined BossScaleTier");

            switch (state)
            {
                case AudioGameState.Mythic:
                    // All 6 SM-13 mythic lines (and any mythic fallback) route to the supergiant apex track.
                    return BossSupergiantTrackId;

                case AudioGameState.Boss:
                    return ResolveBossTrackId(bossTier, isEnraged);

                case AudioGameState.Underwater:
                    return UnderwaterTrackId;

                case AudioGameState.NormalCombat:
                    return IsKnownBgmTrackId(sceneTrackId) ? sceneTrackId : DefaultCombatTrackId;

                case AudioGameState.Dialogue:
                case AudioGameState.Paused:
                case AudioGameState.Exploration:
                    return IsKnownBgmTrackId(sceneTrackId) ? sceneTrackId : DefaultExplorationTrackId;

                default:
                    throw new ArgumentOutOfRangeException(nameof(state), state, "Undefined AudioGameState.");
            }
        }

        /// <summary>Deterministically resolves the six-bus ducking profile (in integer millibels) for a gameplay audio state.</summary>
        /// <remarks>
        /// Pre: <paramref name="state"/> is a defined <see cref="AudioGameState"/> value.
        /// Post: returns a <see cref="BusDuckingProfile"/> matching <c>Data/audio/audio-manifest.json#routing_states</c>; when <paramref name="isUnderwaterOverride"/> is true on non-Paused states, applies the 800 Hz underwater low-pass cap and extra attenuation floor.
        /// Side effects: throws <see cref="ArgumentOutOfRangeException"/> if <paramref name="state"/> is undefined.
        /// </remarks>
        public static BusDuckingProfile ResolveDucking(AudioGameState state, bool isUnderwaterOverride = false)
        {
            Contract.Requires(Enum.IsDefined(typeof(AudioGameState), state), "state must be a defined AudioGameState");

            BusDuckingProfile baseProfile;
            switch (state)
            {
                case AudioGameState.Exploration:
                    baseProfile = new BusDuckingProfile(0, -200, 0, -100, 0, 0, OpenLowPassCutoffHz, 1200);
                    break;

                case AudioGameState.Dialogue:
                    baseProfile = new BusDuckingProfile(0, -900, -1200, -800, 0, 0, OpenLowPassCutoffHz, 300);
                    break;

                case AudioGameState.NormalCombat:
                    baseProfile = new BusDuckingProfile(0, -200, 0, -600, 0, -200, OpenLowPassCutoffHz, 450);
                    break;

                case AudioGameState.Boss:
                    baseProfile = new BusDuckingProfile(0, 0, 0, -900, 0, -200, OpenLowPassCutoffHz, 400);
                    break;

                case AudioGameState.Mythic:
                    baseProfile = new BusDuckingProfile(0, 0, 0, -1000, 0, -200, OpenLowPassCutoffHz, 350);
                    break;

                case AudioGameState.Underwater:
                    baseProfile = new BusDuckingProfile(0, -300, -400, 0, 0, -600, UnderwaterLowPassCutoffHz, 800);
                    break;

                case AudioGameState.Paused:
                    baseProfile = new BusDuckingProfile(0, -1200, -1800, -2000, 0, -600, PausedLowPassCutoffHz, 200);
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(state), state, "Undefined AudioGameState.");
            }

            if (!isUnderwaterOverride || state == AudioGameState.Underwater || state == AudioGameState.Paused)
            {
                return baseProfile;
            }

            int combinedBgm = Math.Min(baseProfile.BgmMb, -300);
            int combinedSfx = Math.Min(baseProfile.SfxMb, -400);
            int combinedVoice = Math.Min(baseProfile.VoiceMb, -600);
            int combinedCutoff = Math.Min(baseProfile.LowPassCutoffHz, UnderwaterLowPassCutoffHz);

            return new BusDuckingProfile(
                baseProfile.MasterMb,
                combinedBgm,
                combinedSfx,
                baseProfile.AmbientMb,
                baseProfile.UiMb,
                combinedVoice,
                combinedCutoff,
                baseProfile.CrossfadeMs);
        }

        /// <summary>Checks whether a track ID is one of the 25 canonical BGM tracks from <c>tools/audio/bgm_prompts.json</c>.</summary>
        /// <remarks>
        /// Pre: none (null or empty strings are accepted and return false).
        /// Post: returns true iff <paramref name="trackId"/> matches one of the 25 canonical track IDs.
        /// Side effects: none.
        /// </remarks>
        public static bool IsKnownBgmTrackId(string trackId)
        {
            return !string.IsNullOrEmpty(trackId) && KnownBgmTrackIds.Contains(trackId);
        }

        /// <summary>Checks whether a lineage ID is one of the six SM-13 mythic beast lineages.</summary>
        /// <remarks>
        /// Pre: none (null or empty strings are accepted and return false).
        /// Post: returns true iff <paramref name="lineId"/> matches one of the six canonical SM-13 mythic line IDs.
        /// Side effects: none.
        /// </remarks>
        public static bool IsKnownMythicLineId(string lineId)
        {
            return !string.IsNullOrEmpty(lineId) && KnownMythicLineIds.Contains(lineId);
        }

        /// <summary>Builds the canonical elemental SFX slot ID for a given element and attack phase.</summary>
        /// <remarks>
        /// Pre: <paramref name="element"/> is a defined <see cref="AudioElement"/>; <paramref name="phase"/> is one of <c>"windup"</c>, <c>"impact"</c>, or <c>"sustain"</c>.
        /// Post: returns <c>"sfx_elem_&lt;element&gt;_&lt;phase&gt;"</c> matching <c>Data/audio/audio-manifest.json</c>.
        /// Side effects: throws <see cref="ArgumentException"/> if <paramref name="phase"/> is not a valid slot phase, or <see cref="ArgumentOutOfRangeException"/> if <paramref name="element"/> is undefined.
        /// </remarks>
        public static string GetElementSfxSlotId(AudioElement element, string phase)
        {
            Contract.Requires(Enum.IsDefined(typeof(AudioElement), element), "element must be a defined AudioElement");
            Contract.Requires(!string.IsNullOrEmpty(phase), "phase must be non-empty");

            if (!string.Equals(phase, "windup", StringComparison.Ordinal)
                && !string.Equals(phase, "impact", StringComparison.Ordinal)
                && !string.Equals(phase, "sustain", StringComparison.Ordinal))
            {
                throw new ArgumentException("Phase must be one of: windup, impact, sustain.", nameof(phase));
            }

            string elemKey;
            switch (element)
            {
                case AudioElement.Metal:
                    elemKey = "metal";
                    break;
                case AudioElement.Wood:
                    elemKey = "wood";
                    break;
                case AudioElement.Water:
                    elemKey = "water";
                    break;
                case AudioElement.Fire:
                    elemKey = "fire";
                    break;
                case AudioElement.Earth:
                    elemKey = "earth";
                    break;
                case AudioElement.Ice:
                    elemKey = "ice";
                    break;
                case AudioElement.Wind:
                    elemKey = "wind";
                    break;
                case AudioElement.Thunder:
                    elemKey = "thunder";
                    break;
                case AudioElement.Light:
                    elemKey = "light";
                    break;
                case AudioElement.Shadow:
                    elemKey = "shadow";
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(element), element, "Undefined AudioElement.");
            }

            return "sfx_elem_" + elemKey + "_" + phase;
        }

        /// <summary>Clamps an integer millibel gain to the valid mixer range [-8000, 0].</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns an integer within [<see cref="MinBusMillibels"/>, <see cref="MaxBusMillibels"/>].
        /// Side effects: none.
        /// </remarks>
        public static int ClampMillibels(int millibels)
        {
            if (millibels < MinBusMillibels)
            {
                return MinBusMillibels;
            }

            if (millibels > MaxBusMillibels)
            {
                return MaxBusMillibels;
            }

            return millibels;
        }

        private static string ResolveBossTrackId(BossScaleTier bossTier, bool isEnraged)
        {
            switch (bossTier)
            {
                case BossScaleTier.Asteroid:
                    return isEnraged ? BossDwarfPlanetTrackId : BossAsteroidTrackId;

                case BossScaleTier.DwarfPlanet:
                    return isEnraged ? BossPlanetTrackId : BossDwarfPlanetTrackId;

                case BossScaleTier.Planet:
                case BossScaleTier.None:
                    return isEnraged ? BossSupergiantTrackId : BossPlanetTrackId;

                case BossScaleTier.Supergiant:
                    return BossSupergiantTrackId;

                default:
                    throw new ArgumentOutOfRangeException(nameof(bossTier), bossTier, "Undefined BossScaleTier.");
            }
        }
    }
}
