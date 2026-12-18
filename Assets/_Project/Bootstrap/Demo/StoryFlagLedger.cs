using Cosmimera.Core.Contracts;
using Cosmimera.Lobby;
using Cosmimera.Save;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>Reads and writes registry flags on <see cref="LobbySave"/> without changing the save format.</summary>
    /// <remarks>
    /// Pre: save non-null. Post: flags persist as story events (same ids). Side effects: mutate the passed save only.
    /// Lives in Bootstrap because Save does not reference Lobby.
    /// </remarks>
    public static class StoryFlagLedger
    {
        /// <summary>True when registered flag <paramref name="flagId"/> is set.</summary>
        /// <remarks>Pre: save non-null; flagId registered. Post: boolean. Side effects: none.</remarks>
        public static bool Has(LobbySave save, string flagId)
        {
            Contract.Requires(save != null, "save required");
            Contract.Requires(StoryFlagRegistry.IsKnown(flagId), "unregistered story flag");
            return save.HasStoryEvent(flagId);
        }

        /// <summary>Sets registered flag <paramref name="flagId"/>.</summary>
        /// <remarks>Pre: save non-null; flagId registered. Post: Has(save, flagId); true iff newly set. Side effects: mutates save.</remarks>
        public static bool Set(LobbySave save, string flagId)
        {
            Contract.Requires(save != null, "save required");
            Contract.Requires(StoryFlagRegistry.IsKnown(flagId), "unregistered story flag");
            return save.RecordStoryEvent(flagId);
        }

        /// <summary>Records legacy story event <paramref name="eventId"/> and every registry flag it aliases.</summary>
        /// <remarks>Pre: save non-null; eventId valid snake_case. Post: event and aliased flags are set; true iff the event was newly recorded. Side effects: mutates save.</remarks>
        public static bool RecordEvent(LobbySave save, string eventId)
        {
            Contract.Requires(save != null, "save required");
            bool added = save.RecordStoryEvent(eventId);
            var aliased = StoryFlagRegistry.FlagsForLegacyEvent(eventId);
            for (int i = 0; i < aliased.Count; i++)
            {
                save.RecordStoryEvent(aliased[i]);
            }

            return added;
        }
    }
}
