using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.WorldGen;

namespace Cosmimera.Lobby
{
    /// <summary>Day-phase presence of side-quest giver NPCs, derived from their trade and quest content.</summary>
    /// <remarks>
    /// Pre: none. Post: pure, deterministic. Side effects: none.
    /// Why: ~7 givers per settlement standing at once crowds the plaza; each giver is only out during the phases that
    /// fit their work, and per-phase headcount per settlement is capped.
    /// </remarks>
    public static class QuestGiverSchedule
    {
        /// <summary>Max givers of one settlement present in the same phase.</summary>
        public const int MaxPresentPerPhase = 4;

        /// <summary>Bit for <paramref name="phase"/> in a phase mask.</summary>
        /// <remarks>Pre: phase defined. Post: 1 &lt;&lt; (int)phase. Side effects: none.</remarks>
        public static int Bit(DayPhase phase) => 1 << (int)phase;

        /// <summary>Whether <paramref name="mask"/> includes <paramref name="phase"/>.</summary>
        /// <remarks>Pre: none. Post: bit test. Side effects: none.</remarks>
        public static bool IsPresent(int mask, DayPhase phase) => (mask & Bit(phase)) != 0;

        private static readonly int Dawn = Bit(DayPhase.Dawn);
        private static readonly int Day = Bit(DayPhase.Day);
        private static readonly int Dusk = Bit(DayPhase.Dusk);
        private static readonly int Night = Bit(DayPhase.Night);

        /// <summary>Phases a quest's giver is out for, from the quest's utility, falling back to its category.</summary>
        /// <remarks>Pre: spec constructed. Post: mask with 2 or 3 phases set. Side effects: none.</remarks>
        public static int PhasesFor(in SideQuestSpec spec)
        {
            switch (spec.Id)
            {
                // Stealth and shadow trades work out of sight.
                case "side_party_stealth":
                case "side_quick_escape":
                case "side_steal_item":
                case "side_camp_beacon":
                case "side_craft_tailor_shadow":
                case "side_craft_enchant_shadow":
                case "side_forage_fungi":
                case "side_sense_treasure":
                    return Dusk | Night;
                // Animals and crops follow the morning.
                case "side_produce_milk":
                case "side_harvest_crops":
                case "side_hunt_sky":
                    return Dawn | Day;
                case "side_hunt_ground":
                    return Dawn | Dusk;
                case "side_craft_enchant_light":
                case "side_craft_dye_light":
                case "side_craft_jewelcraft_light":
                    return Dawn | Day;
                case "side_craft_enchant_fire":
                case "side_craft_smelt_fire":
                case "side_craft_smith_fire":
                    return Dusk | Night;
                case "side_chill_brew":
                    return Day | Dusk;
            }

            switch (spec.Category)
            {
                case SideQuestCategory.Exploration: return Dawn | Day;
                case SideQuestCategory.CombatAndCapture: return Day | Dusk;
                case SideQuestCategory.GatheringAndEcology: return Dawn | Day;
                case SideQuestCategory.CookingAndProcessing: return Dawn | Dusk;
                case SideQuestCategory.ForgingAndSmelting: return Day | Dusk;
                case SideQuestCategory.WeavingAndDyeing: return Dawn | Day;
                case SideQuestCategory.WoodworkAndJewelry: return Day | Dusk;
                case SideQuestCategory.EnchantingAndArcana: return Dusk | Night;
                default: throw new ArgumentOutOfRangeException(nameof(spec), spec.Category, "undefined SideQuestCategory");
            }
        }

        /// <summary>Assigns each giver a phase mask, capping crowding per phase.</summary>
        /// <remarks>
        /// Pre: giverIds distinct, in catalog order. Post: one mask per giver; each has at least one phase; the union of a
        /// giver's quests' phases is the wish; in every phase at most <see cref="MaxPresentPerPhase"/> givers are present
        /// because a giver whose every wished phase is full is moved to the least-loaded phase overall.
        /// Side effects: none.
        /// </remarks>
        public static int[] AssignMasks(IReadOnlyList<string> giverIds, IReadOnlyList<SideQuestSpec> quests)
        {
            Contract.Requires(giverIds != null && quests != null, "arguments required");
            var masks = new int[giverIds.Count];
            var load = new int[4];
            for (int g = 0; g < giverIds.Count; g++)
            {
                int wish = 0;
                for (int q = 0; q < quests.Count; q++)
                {
                    if (quests[q].GiverCharacterId == giverIds[g])
                    {
                        wish |= PhasesFor(quests[q]);
                    }
                }

                int mask = 0;
                for (int p = 0; p < 4; p++)
                {
                    if ((wish & (1 << p)) == 0)
                    {
                        continue;
                    }

                    if (load[p] < MaxPresentPerPhase)
                    {
                        mask |= 1 << p;
                    }
                }

                if (mask == 0)
                {
                    int free = 0;
                    for (int p = 1; p < 4; p++)
                    {
                        if (load[p] < load[free]) free = p;
                    }

                    mask = 1 << free;
                }

                for (int p = 0; p < 4; p++)
                {
                    if ((mask & (1 << p)) != 0)
                    {
                        load[p]++;
                    }
                }

                masks[g] = mask;
            }

            return masks;
        }
    }
}
