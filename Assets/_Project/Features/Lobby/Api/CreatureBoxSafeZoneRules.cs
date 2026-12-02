namespace Cosmimera.Lobby
{
    /// <summary>Reason why opening the OS-directory Creature Box is allowed or refused at the current moment.</summary>
    public enum CreatureBoxAccessRefusal
    {
        /// <summary>Player is safely inside an inhabited settlement and out of combat/dungeon restrictions.</summary>
        None = 0,
        /// <summary>Player is outside any inhabited settlement safe zone (wilderness, ruins, or lair).</summary>
        OutsideSafeZone = 1,
        /// <summary>Player is currently engaged in wild combat.</summary>
        InCombat = 2,
        /// <summary>Player is currently in a trainer or story duel.</summary>
        InTrainerBattle = 3,
        /// <summary>Player is inside an indoor dungeon trial.</summary>
        InDungeon = 4,
        /// <summary>Beginner quest tutorial locks full Creature Box access until completion.</summary>
        BeginnerQuestLocked = 5,
    }

    /// <summary>
    /// Pure rule gate determining whether the Creature Box (宙獸盒子) may be opened in the current world state.
    /// REQ: docs/design/planet-world.md#聚落安全區.
    /// </summary>
    /// <remarks>Pre: boolean state flags reflect live session state. Post: deterministic refusal reason or None. Side effects: none.</remarks>
    public static class CreatureBoxSafeZoneRules
    {
        /// <summary>Evaluates whether the Creature Box can be opened right now.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns <see cref="CreatureBoxAccessRefusal.None"/> iff in an inhabited settlement, not in beginner quest,
        ///       not in an indoor dungeon, not in a trainer battle, and not in wild combat.
        /// Side effects: none (pure).
        /// </remarks>
        public static CreatureBoxAccessRefusal EvaluateAccess(
            bool inInhabitedSettlement,
            bool inCombat,
            bool inTrainerBattle,
            bool inIndoorDungeon,
            bool isBeginnerQuest)
        {
            if (isBeginnerQuest)
            {
                return CreatureBoxAccessRefusal.BeginnerQuestLocked;
            }

            if (inIndoorDungeon)
            {
                return CreatureBoxAccessRefusal.InDungeon;
            }

            if (inTrainerBattle)
            {
                return CreatureBoxAccessRefusal.InTrainerBattle;
            }

            if (inCombat)
            {
                return CreatureBoxAccessRefusal.InCombat;
            }

            if (!inInhabitedSettlement)
            {
                return CreatureBoxAccessRefusal.OutsideSafeZone;
            }

            return CreatureBoxAccessRefusal.None;
        }
    }
}
