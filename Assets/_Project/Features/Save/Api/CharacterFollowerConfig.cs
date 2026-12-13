using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Cosmimera.Core.Contracts;
using Cosmimera.Crafting;

namespace Cosmimera.Save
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

    /// <summary>
    /// Immutable configuration for the player's active character follower (unlocked after obtaining the friend character codex).
    /// REQ: docs/design/combat.md#角色追隨者與雙打, docs/design/lobby-meta.md.
    /// </summary>
    /// <remarks>
    /// Pre: created via <see cref="Empty"/> or the validated constructor.
    /// Post: immutable; <see cref="CustomEquipment"/> is always non-null and read-only.
    /// Side effects: none.
    /// </remarks>
    public sealed class CharacterFollowerConfig
    {
        /// <summary>Maximum number of main+sub combos permitted in a single battle (shared between lead and follower).</summary>
        /// <remarks>Pre: none. Post: constant 4. Side effects: none.</remarks>
        public const int MaxBattleCombos = 4;

        /// <summary>Default level used when scaling a native follower with an empty party list.</summary>
        /// <remarks>Pre: none. Post: constant 10. Side effects: none.</remarks>
        public const int DefaultNativeLevel = 10;

        private static readonly IReadOnlyList<EquippedItem> EmptyEquipment = Array.Empty<EquippedItem>();

        /// <summary>Empty configuration representing single-character (1 vs 1) mode with no character follower assigned.</summary>
        /// <remarks>Pre: none. Post: HasFollower == false. Side effects: none.</remarks>
        public static readonly CharacterFollowerConfig Empty = new CharacterFollowerConfig();

        private CharacterFollowerConfig()
        {
            CharacterId = string.Empty;
            LoadoutMode = FollowerLoadoutMode.Native;
            CustomCreatureInstanceId = 0;
            CustomEquipment = EmptyEquipment;
        }

        /// <summary>Creates a validated character follower configuration.</summary>
        /// <remarks>
        /// Pre: characterId non-empty valid id; mode defined; customCreatureInstanceId &gt;= 0 (0 when Native);
        ///      customEquipment optional (ignored/empty when Native).
        /// Post: HasFollower == true; properties match arguments.
        /// Side effects: copies customEquipment if non-empty.
        /// </remarks>
        public CharacterFollowerConfig(
            string characterId,
            FollowerLoadoutMode mode,
            int customCreatureInstanceId = 0,
            IReadOnlyList<EquippedItem> customEquipment = null)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(characterId), "characterId is required");
            Contract.Requires(Enum.IsDefined(typeof(FollowerLoadoutMode), mode), "mode must be a defined FollowerLoadoutMode");
            Contract.Requires(customCreatureInstanceId >= 0, "customCreatureInstanceId must be >= 0");

            CharacterId = characterId.Trim();
            LoadoutMode = mode;
            if (mode == FollowerLoadoutMode.Native)
            {
                CustomCreatureInstanceId = 0;
                CustomEquipment = EmptyEquipment;
            }
            else
            {
                CustomCreatureInstanceId = customCreatureInstanceId;
                if (customEquipment == null || customEquipment.Count == 0)
                {
                    CustomEquipment = EmptyEquipment;
                }
                else
                {
                    var copy = new List<EquippedItem>(customEquipment.Count);
                    var seenSlots = new HashSet<string>(StringComparer.Ordinal);
                    for (int i = 0; i < customEquipment.Count; i++)
                    {
                        EquippedItem item = customEquipment[i];
                        Contract.Requires(!string.IsNullOrEmpty(item.Slot), "custom equipment slot must be non-empty");
                        Contract.Requires(seenSlots.Add(item.Slot), "duplicate custom equipment slot");
                        copy.Add(item);
                    }

                    CustomEquipment = new ReadOnlyCollection<EquippedItem>(copy);
                }
            }
        }

        /// <summary>Assigned character ID from the codex, or empty when no follower is active.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string CharacterId { get; }

        /// <summary>Whether the follower uses its native creature+gear or player-supplied custom loadout.</summary>
        /// <remarks>Pre: none. Post: defined FollowerLoadoutMode. Side effects: none.</remarks>
        public FollowerLoadoutMode LoadoutMode { get; }

        /// <summary>Optional player-owned creature instance ID assigned to the follower in Custom mode (0 = auto from pool).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0; 0 when Native. Side effects: none.</remarks>
        public int CustomCreatureInstanceId { get; }

        /// <summary>Optional player-supplied equipment items assigned to the follower in Custom mode.</summary>
        /// <remarks>Pre: none. Post: non-null read-only list; empty when Native. Side effects: none.</remarks>
        public IReadOnlyList<EquippedItem> CustomEquipment { get; }

        /// <summary>True when a character follower is assigned (enabling 2 vs 2 double-battle formation).</summary>
        /// <remarks>Pre: none. Post: true iff CharacterId is non-empty. Side effects: none.</remarks>
        public bool HasFollower => !string.IsNullOrEmpty(CharacterId);

        /// <summary>
        /// Maximum number of player-owned combos that may enter the 4-combo battle pool.
        /// In Native mode the follower's native combo occupies 1 of the 4 battle slots, leaving 3 for the player;
        /// in Custom or single mode the player supplies all 4 slots (with 1 assigned to the follower in Custom mode).
        /// </summary>
        /// <remarks>Pre: none. Post: 3 when HasFollower &amp;&amp; Native; otherwise 4. Side effects: none.</remarks>
        public int EffectivePlayerPoolLimit =>
            HasFollower && LoadoutMode == FollowerLoadoutMode.Native ? MaxBattleCombos - 1 : MaxBattleCombos;

        /// <summary>
        /// Computes the dynamically scaled level for a native-mode character follower from the player's party levels.
        /// Uses half-up integer rounding and clamps to 1..100.
        /// </summary>
        /// <remarks>
        /// REQ: docs/design/combat.md#角色追隨者與雙打.
        /// Pre: playerPartyLevels may be null or empty (returns DefaultNativeLevel); non-empty elements &gt;= 1.
        /// Post: result in 1..100.
        /// Side effects: none (pure).
        /// </remarks>
        public static int ComputeNativeScaledLevel(IReadOnlyList<int> playerPartyLevels)
        {
            if (playerPartyLevels == null || playerPartyLevels.Count == 0)
            {
                return DefaultNativeLevel;
            }

            long sum = 0;
            for (int i = 0; i < playerPartyLevels.Count; i++)
            {
                int lvl = playerPartyLevels[i];
                Contract.Requires(lvl >= 1, "party creature level must be >= 1");
                sum += lvl;
            }

            int avg = (int)((sum * 2L + playerPartyLevels.Count) / (2L * playerPartyLevels.Count));
            if (avg < 1) return 1;
            if (avg > 100) return 100;
            return avg;
        }
    }
}
