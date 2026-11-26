using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Combat
{
    /// <summary>
    /// Tracks a master combatant's active move-set source, voluntary 2s switch lockout, and per-source frozen
    /// cooldowns shared by Player Master, BOSS Master, and Trainer Master.
    /// REQ: docs/design/combat.md#主控與追隨者.
    /// </summary>
    /// <remarks>
    /// Pre: switchCooldownMs >= 0.
    /// Post: at most one source is active (unfrozen) at any time; all inactive registered sources remain frozen.
    /// Side effects: allocates internal dictionary on construction/registration only.
    /// </remarks>
    public sealed class MasterStanceController
    {
        private readonly int _switchCooldownMs;
        private readonly Dictionary<int, MoveCooldowns> _cooldowns = new Dictionary<int, MoveCooldowns>(4);
        private long _lastSwitchMs;
        private bool _hasSwitched;

        /// <summary>Creates a controller with <paramref name="switchCooldownMs"/> lockout between voluntary switches.</summary>
        /// <remarks>Pre: switchCooldownMs >= 0. Post: ActiveSourceUnitId == CombatAi.NoTarget. Side effects: allocates dictionary.</remarks>
        public MasterStanceController(int switchCooldownMs)
        {
            Contract.Requires(switchCooldownMs >= 0, "switchCooldownMs must be >= 0");
            _switchCooldownMs = switchCooldownMs;
        }

        /// <summary>Unit id currently supplying the master's move set, non-HP stats, and trait; or <see cref="CombatAi.NoTarget"/>.</summary>
        /// <remarks>Pre: none. Post: CombatAi.NoTarget or a registered unit id. Side effects: none.</remarks>
        public int ActiveSourceUnitId { get; private set; } = CombatAi.NoTarget;

        /// <summary>Voluntary move-set switch lockout duration in ms (2000 ms default).</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int SwitchCooldownMs => _switchCooldownMs;

        /// <summary>Returns whether <paramref name="unitId"/> has registered per-source cooldown state.</summary>
        /// <remarks>Pre: none. Post: true iff registered. Side effects: none.</remarks>
        public bool HasSource(int unitId) => _cooldowns.ContainsKey(unitId);

        /// <summary>Registers a move-set source unit with <paramref name="slotCount"/> slots.</summary>
        /// <remarks>
        /// Pre: unitId >= 0; 1 &lt;= slotCount &lt;= MoveCooldowns.MaxSlots; nowMs in CombatTime.
        /// Post: if no active source existed, unitId becomes active (unfrozen); otherwise its cooldowns start frozen at nowMs.
        /// Side effects: allocates MoveCooldowns when unitId is newly registered.
        /// </remarks>
        public void RegisterSource(int unitId, int slotCount, long nowMs)
        {
            Contract.Requires(unitId >= 0, "unitId must be >= 0");
            Contract.Requires(slotCount >= 1 && slotCount <= MoveCooldowns.MaxSlots, "slotCount out of range");
            Contract.Requires(nowMs >= 0 && nowMs <= CombatTime.MaxMs, "nowMs out of CombatTime");
            if (_cooldowns.ContainsKey(unitId))
            {
                return;
            }

            var cd = new MoveCooldowns(slotCount);
            if (ActiveSourceUnitId == CombatAi.NoTarget)
            {
                ActiveSourceUnitId = unitId;
            }
            else
            {
                cd.Freeze(nowMs);
            }

            _cooldowns[unitId] = cd;
        }

        /// <summary>Returns the per-source <see cref="MoveCooldowns"/> for <paramref name="unitId"/>.</summary>
        /// <remarks>Pre: HasSource(unitId). Post: non-null MoveCooldowns. Side effects: none.</remarks>
        public MoveCooldowns GetCooldowns(int unitId)
        {
            Contract.Requires(_cooldowns.TryGetValue(unitId, out MoveCooldowns cd), "source unit is not registered");
            return _cooldowns[unitId];
        }

        /// <summary>Tries to get the per-source <see cref="MoveCooldowns"/> for <paramref name="unitId"/>.</summary>
        /// <remarks>Pre: none. Post: true iff registered. Side effects: none.</remarks>
        public bool TryGetCooldowns(int unitId, out MoveCooldowns cooldowns) => _cooldowns.TryGetValue(unitId, out cooldowns);

        /// <summary>Remaining voluntary move-set switch lockout in ms at <paramref name="nowMs"/>.</summary>
        /// <remarks>Pre: nowMs in CombatTime. Post: 0..SwitchCooldownMs. Side effects: none.</remarks>
        public long SwitchLockoutRemainingMs(long nowMs)
        {
            Contract.Requires(nowMs >= 0 && nowMs <= CombatTime.MaxMs, "nowMs out of CombatTime");
            if (!_hasSwitched || _switchCooldownMs == 0)
            {
                return 0;
            }

            long rem = _lastSwitchMs + _switchCooldownMs - nowMs;
            return rem > 0 ? rem : 0;
        }

        /// <summary>
        /// Switches active move-set source to <paramref name="targetUnitId"/>, freezing the outgoing source's cooldowns
        /// and unfreezing the incoming source's cooldowns.
        /// </summary>
        /// <remarks>
        /// Pre: HasSource(targetUnitId); nowMs in CombatTime.
        /// Post: false if targetUnitId is already active or (!forced and lockout running); otherwise true, previous
        ///       active source's cooldowns are frozen at nowMs, targetUnitId's cooldowns are unfrozen at nowMs, and
        ///       voluntary switches start the lockout at nowMs.
        /// Side effects: mutates ActiveSourceUnitId, cooldown freeze states, and lockout timer on true.
        /// </remarks>
        public bool TrySwitchMoveSet(int targetUnitId, long nowMs, bool forced = false)
        {
            Contract.Requires(_cooldowns.ContainsKey(targetUnitId), "target source unit must be registered");
            Contract.Requires(nowMs >= 0 && nowMs <= CombatTime.MaxMs, "nowMs out of CombatTime");

            if (targetUnitId == ActiveSourceUnitId)
            {
                return false;
            }

            if (!forced && SwitchLockoutRemainingMs(nowMs) > 0)
            {
                return false;
            }

            if (ActiveSourceUnitId != CombatAi.NoTarget && _cooldowns.TryGetValue(ActiveSourceUnitId, out MoveCooldowns prev))
            {
                prev.Freeze(nowMs);
            }

            _cooldowns[targetUnitId].Unfreeze(nowMs);
            ActiveSourceUnitId = targetUnitId;
            if (!forced)
            {
                _lastSwitchMs = nowMs;
                _hasSwitched = true;
            }

            return true;
        }

        /// <summary>Clears the active source when no valid source remains on the field (freezes the previous source).</summary>
        /// <remarks>Pre: nowMs in CombatTime. Post: ActiveSourceUnitId == CombatAi.NoTarget. Side effects: freezes active cooldowns.</remarks>
        public void ClearActiveSource(long nowMs)
        {
            Contract.Requires(nowMs >= 0 && nowMs <= CombatTime.MaxMs, "nowMs out of CombatTime");
            if (ActiveSourceUnitId != CombatAi.NoTarget && _cooldowns.TryGetValue(ActiveSourceUnitId, out MoveCooldowns prev))
            {
                prev.Freeze(nowMs);
            }

            ActiveSourceUnitId = CombatAi.NoTarget;
        }

        /// <summary>Resets all per-source cooldowns and clears switch lockout for a new combat.</summary>
        /// <remarks>Pre: nowMs in CombatTime. Post: all registered cooldowns reset; lockout cleared. Side effects: mutates state.</remarks>
        public void ResetAll(long nowMs)
        {
            Contract.Requires(nowMs >= 0 && nowMs <= CombatTime.MaxMs, "nowMs out of CombatTime");
            _hasSwitched = false;
            _lastSwitchMs = 0;
            foreach (KeyValuePair<int, MoveCooldowns> pair in _cooldowns)
            {
                pair.Value.Reset(nowMs);
                if (pair.Key != ActiveSourceUnitId)
                {
                    pair.Value.Freeze(nowMs);
                }
            }
        }

        /// <summary>Computes aggregated MaxHP from active follower MaxHPs, optional master base HP, and HP % modifier.</summary>
        /// <remarks>
        /// Pre: bonusBaseHp >= 0; hpBonusPercent >= 0.
        /// Post: >= 1, capped at int.MaxValue.
        /// Side effects: none.
        /// </remarks>
        public static int ComputeAggregatedMaxHp(IReadOnlyList<int> activeFollowerMaxHps, int bonusBaseHp = 0, int hpBonusPercent = 0)
        {
            Contract.Requires(bonusBaseHp >= 0, "bonusBaseHp must be >= 0");
            Contract.Requires(hpBonusPercent >= 0, "hpBonusPercent must be >= 0");
            long sum = bonusBaseHp;
            if (activeFollowerMaxHps != null)
            {
                for (int i = 0; i < activeFollowerMaxHps.Count; i++)
                {
                    if (activeFollowerMaxHps[i] > 0)
                    {
                        sum += activeFollowerMaxHps[i];
                    }
                }
            }

            if (sum < 1)
            {
                sum = 1;
            }

            long scaled = (sum * (100L + hpBonusPercent)) / 100L;
            if (scaled < 1)
            {
                return 1;
            }

            return scaled > int.MaxValue ? int.MaxValue : (int)scaled;
        }

        /// <summary>Scales <paramref name="currentHp"/> proportionally when MaxHP changes from <paramref name="oldMaxHp"/> to <paramref name="newMaxHp"/>.</summary>
        /// <remarks>
        /// Pre: currentHp >= 0; oldMaxHp >= 1; newMaxHp >= 1.
        /// Post: 0 iff currentHp == 0; otherwise 1..newMaxHp preserving HP ratio without granting free heals.
        /// Side effects: none.
        /// </remarks>
        public static int ScaleHpProportionally(int currentHp, int oldMaxHp, int newMaxHp)
        {
            Contract.Requires(currentHp >= 0, "currentHp must be >= 0");
            Contract.Requires(oldMaxHp >= 1 && newMaxHp >= 1, "maxHps must be >= 1");
            if (currentHp == 0)
            {
                return 0;
            }

            if (oldMaxHp == newMaxHp)
            {
                return currentHp > newMaxHp ? newMaxHp : currentHp;
            }

            long scaled = ((long)currentHp * newMaxHp + oldMaxHp / 2L) / oldMaxHp;
            if (scaled < 1)
            {
                return 1;
            }

            return scaled > newMaxHp ? newMaxHp : (int)scaled;
        }
    }
}
