using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Lobby
{
    /// <summary>Lookup, protagonist-id mapping and legacy-event aliasing for <see cref="StoryFlags"/>.</summary>
    /// <remarks>
    /// Pre: none. Post: stateless after type init. Side effects: none.
    /// </remarks>
    public static class StoryFlagRegistry
    {
        private static readonly HashSet<string> Known = new HashSet<string>(StoryFlags.All, StringComparer.Ordinal);

        // REQ: docs/story/STORY_FLAG_REGISTRY.md §二 (var_protagonist enum yechengxi/luoen/yusen) vs the ring ids used by BeginnerQuestRules.
        // FENCE: registry enum values differ from persisted CharacterRing ids; saves already hold the ring ids · compare with BeginnerQuestRules.CharacterRing · registry §二
        private static readonly string[] RegistryEnum = { "yechengxi", "luoen", "yusen" };
        private static readonly string[] RingIds = { "ye_chengxi", "luo_en", "yumori_sumiha" };

        // Legacy events predate the registry and keep their ids so existing saves stay valid; each alias
        // also writes the registry flags that the same milestone represents.
        private static readonly Dictionary<string, string[]> LegacyAliases =
            new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                ["main_food_quest"] = new[] { StoryFlags.Ch01S03FoodQuestDone },
                ["main_migratory_return"] = new[] { StoryFlags.Ch03S02MigratoryLearned, StoryFlags.KeyMigratoryReturn },
                ["main_weapon_quest"] = new[] { StoryFlags.Ch04A2WeaponChainDone },
                ["main_armor_quest"] = new[] { StoryFlags.Ch04B2ArmorChainDone, StoryFlags.SysVesselConvertUnlocked },
                ["cradle_friend_duel"] = new[] { StoryFlags.Ch03S03CradleReunionDone, StoryFlags.Sys2v2FollowersUnlocked },
                ["rival_finale"] = new[]
                {
                    StoryFlags.Ch07S05VeilShattered, StoryFlags.StoryPart1Cleared, StoryFlags.FollowerRivalUnlocked,
                },
                ["polar_mythic_thunder"] = new[] { StoryFlags.MythicThunderCaptured },
                ["polar_mythic_shadow"] = new[] { StoryFlags.MythicShadowCaptured },
                ["mythic_art_of_war"] = new[] { StoryFlags.Ch11S03ArtOfWarCaptured },
                ["bh_battle_1_baiye_cang"] = new[] { StoryFlags.Ch01S05BaiyeDefeated },
                ["bh_battle_2_chairman_probe_1"] = new[] { StoryFlags.Ch01S06NoahTest1Done },
                ["bh_battle_3_barba_ngu"] = new[] { StoryFlags.Ch02S02BarbaDefeated },
                ["bh_battle_4_evelyn_kovacs"] = new[] { StoryFlags.Ch02S08EvelynDefeated, StoryFlags.KeyVeilCoords },
                ["bh_battle_5_sara_moretti"] = new[] { StoryFlags.Ch05S06SaraDefeated },
                ["bh_battle_6_chairman_probe_2"] = new[] { StoryFlags.Ch06S05NoahTest2Done },
                ["bh_battle_7_palace_phase_1"] = new[] { StoryFlags.Ch07S02Phase1Cleared },
                ["bh_battle_8_palace_phase_2"] = new[] { StoryFlags.Ch07S03Phase2Cleared },
                ["bh_battle_9_palace_phase_3_finale"] = new[] { StoryFlags.Ch07S04NoxRevealed },
                ["ng_plus_unlock_intro"] = new[] { StoryFlags.Ch08S01WorldTourDone },
                ["trial_metal"] = new[] { StoryFlags.Ch02S03TrialMetal },
                ["trial_wood"] = new[] { StoryFlags.Ch02S04TrialWood },
                ["trial_water"] = new[] { StoryFlags.Ch02S05TrialWater },
                ["trial_fire"] = new[] { StoryFlags.Ch02S06TrialFire },
                ["trial_earth"] = new[] { StoryFlags.Ch02S07TrialEarth },
                ["trial_wind"] = new[] { StoryFlags.Ch05S02TrialWind, StoryFlags.FollowerSierraUnlocked },
                ["trial_ice"] = new[] { StoryFlags.Ch05S03TrialIce, StoryFlags.FollowerAstridUnlocked },
                ["trial_thunder"] = new[] { StoryFlags.Ch05S04TrialThunder, StoryFlags.ItemDawitBeacon, StoryFlags.FollowerDawitUnlocked },
                ["trial_light"] = new[] { StoryFlags.Ch06A2TrialLight, StoryFlags.FollowerArjunUnlocked },
                ["trial_shadow"] = new[] { StoryFlags.Ch06B2TrialShadow, StoryFlags.ItemShadowPassageCoords, StoryFlags.FollowerNadiaUnlocked },
            };

        private static readonly string[] None = Array.Empty<string>();

        /// <summary>True when <paramref name="flagId"/> is a registered boolean flag.</summary>
        /// <remarks>Pre: none. Post: false for null. Side effects: none.</remarks>
        public static bool IsKnown(string flagId) => flagId != null && Known.Contains(flagId);

        /// <summary>Registry flags implied by legacy story event <paramref name="eventId"/>.</summary>
        /// <remarks>Pre: none. Post: never null; empty when the event has no alias. Side effects: none. Caller must not mutate the result.</remarks>
        public static IReadOnlyList<string> FlagsForLegacyEvent(string eventId)
        {
            if (eventId == null) return None;
            return LegacyAliases.TryGetValue(eventId, out string[] flags) ? flags : None;
        }

        /// <summary>Maps a persisted ring character id to the registry <c>var_protagonist</c> enum value.</summary>
        /// <remarks>Pre: ringId is one of ye_chengxi / luo_en / yumori_sumiha. Post: yechengxi / luoen / yusen. Side effects: none.</remarks>
        public static string ToRegistryEnum(string ringId)
        {
            int i = Array.IndexOf(RingIds, ringId);
            Contract.Requires(i >= 0, "unknown protagonist ring id");
            return RegistryEnum[i];
        }

        /// <summary>Inverse of <see cref="ToRegistryEnum"/>.</summary>
        /// <remarks>Pre: value is one of yechengxi / luoen / yusen. Post: ring id. Side effects: none.</remarks>
        public static string FromRegistryEnum(string value)
        {
            int i = Array.IndexOf(RegistryEnum, value);
            Contract.Requires(i >= 0, "unknown registry protagonist enum");
            return RingIds[i];
        }
    }
}
