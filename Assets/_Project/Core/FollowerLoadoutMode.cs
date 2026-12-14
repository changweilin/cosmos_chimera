namespace Cosmimera.Core
{
    /// <summary>How an assigned character follower builds its creature and equipment loadout.</summary>
    /// <remarks>REQ: docs/design/combat.md#角色追隨者與雙打. Pre: none. Post: stable save values. Side effects: none.</remarks>
    public enum FollowerLoadoutMode
    {
        /// <summary>Uses the follower character's native creature and gear loadout, level-scaled to the player's party.</summary>
        Native = 0,
        /// <summary>Uses a player-owned creature and player-supplied equipment assigned to the follower.</summary>
        Custom = 1,
    }
}
