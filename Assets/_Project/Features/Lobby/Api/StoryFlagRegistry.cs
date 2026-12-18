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
