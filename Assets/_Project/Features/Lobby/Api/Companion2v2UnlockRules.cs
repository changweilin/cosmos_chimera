// ============================================================================
// SM-07 Patch — Pure C# Rules for Friend Codex 2vs2 Unlock & AI Follower System
// Target: Assets/_Project/Features/Lobby/Domain/Companion2v2UnlockRules.cs
// Pure C# domain logic; deterministic with zero engine dependencies.
// ============================================================================
using System;
using System.Collections.Generic;

namespace Cosmimera.Lobby
{
    /// <summary>Primary battle scale mode governed by Friend Codex progression.</summary>
    /// <remarks>Pre: none. Post: defined enum. Side effects: none.</remarks>
    public enum BattleFormatMode
    {
        /// <summary>Standard 1vs1 format active prior to obtaining the Friend Codex.</summary>
        Single1v1 = 1,
        /// <summary>2vs2 partner format unlocked upon obtaining the Friend Codex.</summary>
        Double2v2 = 2,
    }

    /// <summary>Team & gear configuration mode for an AI-controlled follower recruited from unlocked character codex entries.</summary>
    /// <remarks>Pre: none. Post: defined enum. Side effects: none.</remarks>
    public enum FollowerLoadoutMode
    {
        /// <summary>Uses the character's native signature Chimeras and native weapon/armor loadout.</summary>
        NativeCharacterLoadout = 0,
        /// <summary>Uses Chimeras and weapon/armor equipment assigned from the player's own roster and inventory.</summary>
        PlayerCustomLoadout = 1,
    }

    /// <summary>Supported 2vs2 encounter categories unlocked after obtaining the Friend Codex.</summary>
    /// <remarks>Pre: none. Post: defined enum. Side effects: none.</remarks>
    public enum DoubleBattleCategory
    {
        /// <summary>Wild Chimera ecological niche conflict (2 wild Chimeras vs player + AI follower).</summary>
        WildNicheConflict = 1,
        /// <summary>Double NPC trainer battle in overworld or settlements.</summary>
        DoubleNpcBattle = 2,
        /// <summary>Double Arena battle mode.</summary>
        DoubleArenaBattle = 3,
        /// <summary>Main-story 2vs2 set-piece battles (e.g., Singularity Palace 3-phase finale).</summary>
        MainStoryDoubleBattle = 4,
    }

    /// <summary>Immutable descriptor for an active AI-controlled follower accompanying the player in 2vs2 battles.</summary>
    /// <remarks>Pre: valid non-empty characterId. Post: value type initialized. Side effects: none.</remarks>
    public readonly struct FollowerPartnerSelection
    {
        public string CharacterId { get; }
        public FollowerLoadoutMode LoadoutMode { get; }
        /// <summary>Followers recruited via the Character Codex are always AI-controlled in 2vs2 combat.</summary>
        public bool IsAiControlled => true;

        public FollowerPartnerSelection(string characterId, FollowerLoadoutMode loadoutMode)
        {
            CharacterId = characterId ?? string.Empty;
            LoadoutMode = loadoutMode;
        }
    }

    /// <summary>
    /// Pure rules for 1vs1-to-2vs2 combat progression and Character Codex AI Follower recruitment.
    /// Before obtaining the Friend Codex (4.5 Return to Cradle Moon), regular combat is 1vs1.
    /// After obtaining the Friend Codex, 2vs2 unlocks and any character whose codex entry has been obtained
    /// can be recruited as an AI-controlled follower with either their native loadout or a player-built team.
    /// </summary>
    public static class Companion2v2UnlockRules
    {
        /// <summary>Returns true iff 2vs2 battles and the AI Follower system are unlocked.</summary>
        /// <remarks>Pre: none. Post: returns friendCodexUnlocked. Side effects: none.</remarks>
        public static bool Is2v2Unlocked(bool friendCodexUnlocked) => friendCodexUnlocked;

        /// <summary>Returns the default regular battle scale for the current progression state.</summary>
        /// <remarks>Pre: none. Post: Single1v1 before Friend Codex; Double2v2 after. Side effects: none.</remarks>
        public static BattleFormatMode GetDefaultBattleFormat(bool friendCodexUnlocked) =>
            friendCodexUnlocked ? BattleFormatMode.Double2v2 : BattleFormatMode.Single1v1;

        /// <summary>Checks whether a specific 2vs2 battle category is available.</summary>
        /// <remarks>Pre: valid DoubleBattleCategory. Post: true only when friendCodexUnlocked is true. Side effects: none.</remarks>
        public static bool IsDoubleBattleCategoryAvailable(DoubleBattleCategory category, bool friendCodexUnlocked)
        {
            if (!friendCodexUnlocked) return false;
            return Enum.IsDefined(typeof(DoubleBattleCategory), category);
        }

        /// <summary>Checks whether a character can be recruited as an AI follower.</summary>
        /// <remarks>
        /// Pre: unlockedCharacterCodexIds may be null or empty.
        /// Post: true iff friendCodexUnlocked is true and characterId is present in unlockedCharacterCodexIds.
        /// Side effects: none.
        /// </remarks>
        public static bool CanRecruitAsFollower(
            string characterId,
            IReadOnlyCollection<string> unlockedCharacterCodexIds,
            bool friendCodexUnlocked)
        {
            if (!friendCodexUnlocked) return false;
            if (string.IsNullOrWhiteSpace(characterId)) return false;
            if (unlockedCharacterCodexIds == null || unlockedCharacterCodexIds.Count == 0) return false;

            foreach (string id in unlockedCharacterCodexIds)
            {
                if (string.Equals(id, characterId, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        /// <summary>Attempts to create an AI follower selection with the requested loadout mode.</summary>
        /// <remarks>
        /// Pre: unlockedCharacterCodexIds contains obtained Character Codex IDs.
        /// Post: returns true and populates selection if eligible; otherwise false and default(FollowerPartnerSelection).
        /// Side effects: none.
        /// </remarks>
        public static bool TryCreateFollowerSelection(
            string characterId,
            FollowerLoadoutMode loadoutMode,
            IReadOnlyCollection<string> unlockedCharacterCodexIds,
            bool friendCodexUnlocked,
            out FollowerPartnerSelection selection)
        {
            if (!CanRecruitAsFollower(characterId, unlockedCharacterCodexIds, friendCodexUnlocked) ||
                !Enum.IsDefined(typeof(FollowerLoadoutMode), loadoutMode))
            {
                selection = default;
                return false;
            }

            selection = new FollowerPartnerSelection(characterId, loadoutMode);
            return true;
        }

        /// <summary>Returns all standard overworld/arena 2vs2 encounter categories unlocked by the Friend Codex.</summary>
        /// <remarks>Pre: none. Post: empty array before unlock; all 4 categories after unlock. Side effects: none.</remarks>
        public static IReadOnlyList<DoubleBattleCategory> GetAvailableDoubleBattleCategories(bool friendCodexUnlocked)
        {
            if (!friendCodexUnlocked)
                return Array.Empty<DoubleBattleCategory>();

            return new[]
            {
                DoubleBattleCategory.WildNicheConflict,
                DoubleBattleCategory.DoubleNpcBattle,
                DoubleBattleCategory.DoubleArenaBattle,
                DoubleBattleCategory.MainStoryDoubleBattle,
            };
        }
    }
}
