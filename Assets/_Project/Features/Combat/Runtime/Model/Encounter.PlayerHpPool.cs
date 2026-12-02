using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Combat
{
    public sealed partial class Encounter : IPlayerHpPool
    {
        private List<int> _playerHpPool;

        /// <summary>
        /// Binds the player character's HP pool to the specified Player-side party pool unit ids (1..4 units).
        /// Player Hp/MaxHp become the sum across the pool; hits to the player damage <see cref="PlayerSelectedUnitId"/>
        /// and gear HP bonuses apply to each pool unit.
        /// </summary>
        /// <remarks>
        /// REQ: docs/design/combat.md#玩家角色HP.
        /// Pre: AttachPlayer has been called; unitIds non-null and non-empty; no duplicate ids; every id indexes a Player-side unit.
        /// Post: PlayerVitals.IsHpPooled == true; pool units receive current player gear HP bonuses; removed units revert to (0, 0).
        /// Side effects: mutates _playerHpPool, binds _player, updates gear HP bonuses on affected units, refreshes master state if active.
        /// </remarks>
        public void SetPlayerHpPool(IReadOnlyList<int> unitIds)
        {
            Contract.Requires(_player != null, "AttachPlayer must run before SetPlayerHpPool");
            Contract.Requires(unitIds != null && unitIds.Count >= 1, "unitIds must be non-null and non-empty");

            for (int i = 0; i < unitIds.Count; i++)
            {
                int id = unitIds[i];
                EncounterUnit u = Get(id);
                Contract.Requires(u.Side == EncounterSide.Player, "pool units must belong to EncounterSide.Player");
                for (int j = i + 1; j < unitIds.Count; j++)
                {
                    Contract.Requires(unitIds[j] != id, "pool unitIds must not contain duplicates");
                }
            }

            EnsurePlayerMasterInitialized();

            if (_playerHpPool != null)
            {
                for (int i = 0; i < _playerHpPool.Count; i++)
                {
                    int oldId = _playerHpPool[i];
                    if (!ContainsId(unitIds, oldId))
                    {
                        _units[oldId].Combatant.SetGearHpBonus(0, 0);
                    }
                }

                _playerHpPool.Clear();
            }
            else
            {
                _playerHpPool = new List<int>(unitIds.Count);
            }

            for (int i = 0; i < unitIds.Count; i++)
            {
                int id = unitIds[i];
                _playerHpPool.Add(id);
                _units[id].Combatant.SetGearHpBonus(_playerGearFlatHp, _playerGearHpBonusPercent);
            }

            _player.BindHpPool(this);

            if (_playerMasterMode)
            {
                long nowMs = _lastTickMs >= 0 ? _lastTickMs : 0;
                RefreshPlayerMasterState(nowMs, emitSwitchEvent: false);
            }
            else
            {
                SyncPlayerStatusToSelected();
            }
        }

        /// <summary>
        /// Restores an unfielded player-side unit's persistent HP (including 0 HP fainted state) after loadout refresh
        /// and <see cref="SetPlayerHpPool"/>.
        /// </summary>
        /// <remarks>
        /// REQ: docs/design/combat.md#召喚與輪替.
        /// Pre: unitId indexes an EncounterSide.Player unit; !unit.Fielded; 0 &lt;= hp &lt;= unit.Combatant.MaxHp.
        /// Post: unit.Combatant.Hp == hp; pooled player HP sum and selected status reflect the restored value.
        /// Side effects: mutates unit.Combatant.Hp and refreshes player master/status view when in _playerHpPool.
        /// </remarks>
        public void RestoreUnitHp(int unitId, int hp)
        {
            EncounterUnit u = Get(unitId);
            Contract.Requires(u.Side == EncounterSide.Player, "only player-side units can restore persistent HP");
            Contract.Requires(!u.Fielded, "cannot overwrite HP of a fielded unit");
            Contract.Requires(hp >= 0 && hp <= u.Combatant.MaxHp, "hp must be in 0..MaxHp");

            u.Combatant.SyncHpExternal(hp, u.Combatant.MaxHp);
            if (_playerHpPool != null && ContainsId(_playerHpPool, unitId))
            {
                if (_playerMasterMode)
                {
                    long nowMs = _lastTickMs >= 0 ? _lastTickMs : 0;
                    RefreshPlayerMasterState(nowMs, emitSwitchEvent: false);
                }
                else
                {
                    SyncPlayerStatusToSelected();
                }
            }
        }

        /// <summary>
        /// Unit id of the pool creature that absorbs damage and single-target healing aimed at the player,
        /// or <see cref="CombatAi.NoTarget"/> when no pool is bound or all pool units are fainted.
        /// </summary>
        /// <remarks>
        /// Pre: none.
        /// Post: CombatAi.NoTarget or an alive Player-side unit id in the bound pool (master active source → main → fielded → reserve).
        /// Side effects: none.
        /// </remarks>
        public int PlayerSelectedUnitId
        {
            get
            {
                if (_playerHpPool == null)
                {
                    return CombatAi.NoTarget;
                }

                if (_playerMasterMode && _playerMaster != null)
                {
                    int srcId = _playerMaster.ActiveSourceUnitId;
                    if (IsAliveInPool(srcId, requireFielded: true))
                    {
                        return srcId;
                    }
                }

                if (IsAliveInPool(_mainId, requireFielded: true))
                {
                    return _mainId;
                }

                for (int i = 0; i < _playerHpPool.Count; i++)
                {
                    int id = _playerHpPool[i];
                    if (IsAliveInPool(id, requireFielded: true))
                    {
                        return id;
                    }
                }

                for (int i = 0; i < _playerHpPool.Count; i++)
                {
                    int id = _playerHpPool[i];
                    if (IsAliveInPool(id, requireFielded: false))
                    {
                        return id;
                    }
                }

                return CombatAi.NoTarget;
            }
        }

        int IPlayerHpPool.TotalHp
        {
            get
            {
                if (_playerHpPool == null)
                {
                    return 0;
                }

                long sum = 0;
                for (int i = 0; i < _playerHpPool.Count; i++)
                {
                    sum += _units[_playerHpPool[i]].Combatant.Hp;
                }

                return sum > int.MaxValue ? int.MaxValue : (int)sum;
            }
        }

        int IPlayerHpPool.TotalMaxHp
        {
            get
            {
                if (_playerHpPool == null)
                {
                    return 1;
                }

                long sum = 0;
                for (int i = 0; i < _playerHpPool.Count; i++)
                {
                    sum += _units[_playerHpPool[i]].Combatant.MaxHp;
                }

                if (sum < 1)
                {
                    return 1;
                }

                return sum > int.MaxValue ? int.MaxValue : (int)sum;
            }
        }

        int IPlayerHpPool.SelectedMaxHp
        {
            get
            {
                int selId = PlayerSelectedUnitId;
                return selId >= 0 ? _units[selId].Combatant.MaxHp : 0;
            }
        }

        int IPlayerHpPool.DamageSelected(int amount, long nowMs)
        {
            int selId = PlayerSelectedUnitId;
            if (selId < 0 || amount <= 0)
            {
                return 0;
            }

            Combatant c = _units[selId].Combatant;
            int hpBefore = c.Hp;
            int dealt = amount < hpBefore ? amount : hpBefore;
            c.SyncHpExternal(hpBefore - dealt, c.MaxHp);
            // Only the hit that takes it to 0: a selection already at 0 (fainted out of band, not yet settled) was
            // reported once, and TeamState.Faint rejects a second report.
            if (hpBefore > 0 && c.IsFainted)
            {
                _events.Add(new EncounterEvent(EncounterEventKind.Faint, NoSource, selId, 0, 0));
                if (_playerMasterMode)
                {
                    long refreshMs = _lastTickMs > nowMs ? _lastTickMs : nowMs;
                    RefreshPlayerMasterState(refreshMs, emitSwitchEvent: true);
                }
                else
                {
                    SyncPlayerStatusToSelected();
                }
            }
            else if (dealt > 0)
            {
                NotifyPoolHpChanged(c, hpBefore, nowMs);
            }

            return dealt;
        }

        int IPlayerHpPool.HealSelected(int amount, long nowMs)
        {
            int selId = PlayerSelectedUnitId;
            if (selId < 0 || amount <= 0)
            {
                return 0;
            }

            Combatant c = _units[selId].Combatant;
            int hpBefore = c.Hp;
            int missing = c.MaxHp - hpBefore;
            if (missing <= 0)
            {
                return 0;
            }

            int restored = amount < missing ? amount : missing;
            c.SyncHpExternal(hpBefore + restored, c.MaxHp);
            NotifyPoolHpChanged(c, hpBefore, nowMs);
            return restored;
        }

        int IPlayerHpPool.HealSelectedPercent(int percent, long nowMs)
        {
            int selId = PlayerSelectedUnitId;
            if (selId < 0 || percent <= 0)
            {
                return 0;
            }

            Combatant c = _units[selId].Combatant;
            return ((IPlayerHpPool)this).HealSelected(EffectMath.HealAmount(c.MaxHp, percent), nowMs);
        }

        void IPlayerHpPool.RestoreAll(long nowMs)
        {
            if (_playerHpPool == null)
            {
                return;
            }

            for (int i = 0; i < _playerHpPool.Count; i++)
            {
                Combatant c = _units[_playerHpPool[i]].Combatant;
                long t = nowMs >= c.Book.WatermarkMs ? nowMs : c.Book.WatermarkMs;
                if (c.IsFainted)
                {
                    c.ReviveByPercent(100, t);
                }
                else if (c.Hp < c.MaxHp)
                {
                    c.HealByPercent(100, t);
                }
            }
        }

        private int PlayerDamageBasisMaxHp()
        {
            if (_playerHpPool != null)
            {
                int selectedMax = ((IPlayerHpPool)this).SelectedMaxHp;
                if (selectedMax > 0)
                {
                    return selectedMax;
                }
            }

            return _player.MaxHp;
        }

        private EncounterUnit BeginPlayerHp()
        {
            if (_playerHpPool != null)
            {
                int selId = PlayerSelectedUnitId;
                if (selId >= 0)
                {
                    EncounterUnit sel = _units[selId];
                    _playerCombatant.SyncHpExternal(sel.Combatant.Hp, sel.Combatant.MaxHp);
                    return sel;
                }

                _playerCombatant.SyncHpExternal(0, 1);
                return null;
            }

            _playerCombatant.SyncHpExternal(_player.Hp, _player.MaxHp);
            return null;
        }

        private void CommitPlayerHp(EncounterUnit sel, long nowMs)
        {
            if (_playerHpPool != null)
            {
                if (sel != null)
                {
                    int hpBefore = sel.Combatant.Hp;
                    bool wasAlive = !sel.Combatant.IsFainted;
                    int clamped = Math.Clamp(_playerCombatant.Hp, 0, sel.Combatant.MaxHp);
                    sel.Combatant.SyncHpExternal(clamped, sel.Combatant.MaxHp);
                    if (wasAlive && sel.Combatant.IsFainted)
                    {
                        _events.Add(new EncounterEvent(EncounterEventKind.Faint, NoSource, sel.Id, 0, 0));
                        if (_playerMasterMode)
                        {
                            long refreshMs = _lastTickMs > nowMs ? _lastTickMs : nowMs;
                            RefreshPlayerMasterState(refreshMs, emitSwitchEvent: true);
                        }
                        else
                        {
                            SyncPlayerStatusToSelected();
                        }
                    }
                    else if (!sel.Combatant.IsFainted && sel.Combatant.Hp != hpBefore &&
                        !_playerCombatant.Book.IsDelegatedTo(sel.Combatant.Book))
                    {
                        NotifyPoolHpChanged(sel.Combatant, hpBefore, nowMs);
                    }
                }

                return;
            }

            _player.SyncHp(_playerCombatant.Hp, nowMs);
        }

        private static void NotifyPoolHpChanged(Combatant c, int hpBefore, long nowMs)
        {
            long t = nowMs >= c.Book.WatermarkMs ? nowMs : c.Book.WatermarkMs;
            c.Book.NotifyHpChanged(hpBefore, c.Hp, c.MaxHp, t, out int crossHeal);
            if (crossHeal > 0)
            {
                c.HealByPercent(crossHeal, t);
            }
        }

        private bool IsAliveInPool(int unitId, bool requireFielded)
        {
            if (unitId < 0 || unitId >= _units.Count || !ContainsId(_playerHpPool, unitId))
            {
                return false;
            }

            EncounterUnit u = _units[unitId];
            return u.Side == EncounterSide.Player && !u.Combatant.IsFainted && (!requireFielded || u.Fielded);
        }

        private static bool ContainsId(IReadOnlyList<int> ids, int targetId)
        {
            for (int i = 0; i < ids.Count; i++)
            {
                if (ids[i] == targetId)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
