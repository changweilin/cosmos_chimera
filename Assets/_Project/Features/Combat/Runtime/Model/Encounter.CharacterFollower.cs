using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Unity.Mathematics;

namespace Cosmimera.Combat
{
    /// <summary>Which character slot in a 2 vs 2 double-battle formation is currently player-controlled.</summary>
    /// <remarks>REQ: docs/design/combat.md#角色追隨者與雙打. Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum DualLeadRole
    {
        /// <summary>The player's primary character is player-controlled; the assigned follower is AI-controlled.</summary>
        Primary = 0,
        /// <summary>The assigned character follower is player-controlled; the primary character is AI-controlled.</summary>
        Follower = 1,
    }

    public sealed partial class Encounter
    {
        /// <summary>Maximum number of main+sub combos shared across lead and follower in a single battle.</summary>
        /// <remarks>REQ: docs/design/combat.md#角色追隨者與雙打. Pre: none. Post: constant 4. Side effects: none.</remarks>
        public const int MaxDualBattleCombos = 4;

        private const float FollowerFollowLeashM = 2.2f;
        private const float FollowerMoveSpeedMps = 6.5f;

        private bool _hasCharacterFollower;
        private string _followerCharacterId = string.Empty;
        private bool _followerIsNativeLoadout;
        private DualLeadRole _activeLeadRole = DualLeadRole.Primary;
        private int _primaryCharUnitId = CombatAi.NoTarget;
        private int _followerCharUnitId = CombatAi.NoTarget;
        private readonly List<int> _dualComboPool = new List<int>(MaxDualBattleCombos);
        private float3 _followerPosition;
        private float3 _followerForward;
        private bool _hasFollowerPosition;
        private long _lastLeadSwitchMs = long.MinValue / 2;
        private bool _hasLeadSwitched;

        /// <summary>True when a character follower is assigned to this encounter (2 vs 2 double-battle formation).</summary>
        /// <remarks>REQ: docs/design/combat.md#角色追隨者與雙打. Pre: none. Post: none. Side effects: none.</remarks>
        public bool HasCharacterFollower => _hasCharacterFollower;

        /// <summary>Assigned follower character ID, or empty when in single-character mode.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string FollowerCharacterId => _followerCharacterId;

        /// <summary>True when the assigned character follower uses its native creature+gear loadout.</summary>
        /// <remarks>Pre: none. Post: false when !HasCharacterFollower. Side effects: none.</remarks>
        public bool FollowerIsNativeLoadout => _hasCharacterFollower && _followerIsNativeLoadout;

        /// <summary>Which character slot (Primary or Follower) is currently controlled by the player.</summary>
        /// <remarks>REQ: docs/design/combat.md#角色追隨者與雙打. Pre: none. Post: Primary when !HasCharacterFollower. Side effects: none.</remarks>
        public DualLeadRole ActiveLeadRole => _hasCharacterFollower ? _activeLeadRole : DualLeadRole.Primary;

        /// <summary>Unit ID of the primary character's currently assigned in-field creature, or <see cref="CombatAi.NoTarget"/>.</summary>
        /// <remarks>Pre: none. Post: CombatAi.NoTarget or valid Player-side unit id. Side effects: none.</remarks>
        public int PrimaryCharacterUnitId => _primaryCharUnitId;

        /// <summary>Unit ID of the follower character's currently assigned in-field creature, or <see cref="CombatAi.NoTarget"/>.</summary>
        /// <remarks>Pre: none. Post: CombatAi.NoTarget or valid Player-side unit id. Side effects: none.</remarks>
        public int FollowerCharacterUnitId => _followerCharUnitId;

        /// <summary>Unit ID of whichever character is currently player-controlled.</summary>
        /// <remarks>REQ: docs/design/combat.md#角色追隨者與雙打. Pre: none. Post: PrimaryCharacterUnitId or FollowerCharacterUnitId. Side effects: none.</remarks>
        public int CurrentLeadUnitId =>
            ActiveLeadRole == DualLeadRole.Follower ? _followerCharUnitId : _primaryCharUnitId;

        /// <summary>Unit ID of whichever character is currently AI-controlled (or <see cref="CombatAi.NoTarget"/> in single mode).</summary>
        /// <remarks>REQ: docs/design/combat.md#角色追隨者與雙打. Pre: none. Post: NoTarget in single mode. Side effects: none.</remarks>
        public int CurrentAiFollowerUnitId =>
            !_hasCharacterFollower ? CombatAi.NoTarget
            : ActiveLeadRole == DualLeadRole.Follower ? _primaryCharUnitId : _followerCharUnitId;

        /// <summary>Independent HP of the currently player-controlled character's in-field creature.</summary>
        /// <remarks>REQ: docs/design/combat.md#角色追隨者與雙打. Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int LeadCharacterHp => UnitHpOrZero(CurrentLeadUnitId);

        /// <summary>Independent MaxHP of the currently player-controlled character's in-field creature.</summary>
        /// <remarks>REQ: docs/design/combat.md#角色追隨者與雙打. Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int LeadCharacterMaxHp => UnitMaxHpOrZero(CurrentLeadUnitId);

        /// <summary>Independent HP of the currently AI-controlled follower character's in-field creature (0 in single mode).</summary>
        /// <remarks>REQ: docs/design/combat.md#角色追隨者與雙打. Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int FollowerCharacterHp => UnitHpOrZero(CurrentAiFollowerUnitId);

        /// <summary>Independent MaxHP of the currently AI-controlled follower character's in-field creature (0 in single mode).</summary>
        /// <remarks>REQ: docs/design/combat.md#角色追隨者與雙打. Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int FollowerCharacterMaxHp => UnitMaxHpOrZero(CurrentAiFollowerUnitId);

        /// <summary>Number of alive reserve combos remaining in the 4-combo battle pool (not currently assigned to either character).</summary>
        /// <remarks>REQ: docs/design/combat.md#角色追隨者與雙打. Pre: none. Post: 0..MaxDualBattleCombos. Side effects: none.</remarks>
        public int DualAliveReserveCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _dualComboPool.Count; i++)
                {
                    int id = _dualComboPool[i];
                    if (id == _primaryCharUnitId || id == _followerCharUnitId)
                    {
                        continue;
                    }

                    if (id >= 0 && id < _units.Count && !_units[id].Combatant.IsFainted)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        /// <summary>True when a dual-character pool is configured and all combos in the pool have fainted.</summary>
        /// <remarks>REQ: docs/design/combat.md#角色追隨者與雙打. Pre: none. Post: false when pool is empty. Side effects: none.</remarks>
        public bool IsDualPartyWipedOut
        {
            get
            {
                if (_dualComboPool.Count == 0)
                {
                    return false;
                }

                for (int i = 0; i < _dualComboPool.Count; i++)
                {
                    int id = _dualComboPool[i];
                    if (id >= 0 && id < _units.Count && !_units[id].Combatant.IsFainted)
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        /// <summary>Current world position of the AI character follower on the planet sphere.</summary>
        /// <remarks>Pre: none. Post: finite float3 (zero if not configured). Side effects: none.</remarks>
        public float3 FollowerWorldPosition => _followerPosition;

        /// <summary>Current facing direction of the AI character follower tangent to the sphere.</summary>
        /// <remarks>Pre: none. Post: finite float3. Side effects: none.</remarks>
        public float3 FollowerWorldForward => _followerForward;

        /// <summary>
        /// Configures single-character (1 vs 1) battle formation with a 1..4 combo pool and 1 active creature on field.
        /// </summary>
        /// <remarks>
        /// REQ: docs/design/combat.md#角色追隨者與雙打.
        /// Pre: poolUnitIds non-null, count in 1..MaxDualBattleCombos, unique Player-side unit ids;
        ///      primaryUnitId is in poolUnitIds.
        /// Post: !HasCharacterFollower; WildEngageCap == 1; PrimaryCharacterUnitId == primaryUnitId.
        /// Side effects: updates wild engagement cap and dual-character pool state.
        /// </remarks>
        public void ConfigureSingleCharacterFormation(IReadOnlyList<int> poolUnitIds, int primaryUnitId)
        {
            ValidateDualPool(poolUnitIds);
            Contract.Requires(ContainsId(poolUnitIds, primaryUnitId), "primaryUnitId must be in poolUnitIds");

            _hasCharacterFollower = false;
            _followerCharacterId = string.Empty;
            _followerIsNativeLoadout = false;
            _activeLeadRole = DualLeadRole.Primary;
            _primaryCharUnitId = primaryUnitId;
            _followerCharUnitId = CombatAi.NoTarget;
            _dualComboPool.Clear();
            for (int i = 0; i < poolUnitIds.Count; i++)
            {
                _dualComboPool.Add(poolUnitIds[i]);
            }

            _hasFollowerPosition = false;
            _wildEngageCap = 1;
        }

        /// <summary>
        /// Configures 2 vs 2 double-battle formation with a character follower (AI-controlled) sharing the 4-combo battle pool.
        /// </summary>
        /// <remarks>
        /// REQ: docs/design/combat.md#角色追隨者與雙打.
        /// Pre: followerCharacterId non-empty; poolUnitIds non-null, count in 2..MaxDualBattleCombos, unique Player-side
        ///      unit ids; primaryUnitId and followerUnitId are distinct and both in poolUnitIds.
        /// Post: HasCharacterFollower == true; WildEngageCap == 2; PrimaryCharacterUnitId == primaryUnitId;
        ///       FollowerCharacterUnitId == followerUnitId; ActiveLeadRole == Primary.
        /// Side effects: updates wild engagement cap, dual-character pool, AI tier of follower unit to StoryPlayer,
        ///               and initializes follower sphere position near player if attached.
        /// </remarks>
        public void ConfigureCharacterFollower(
            string followerCharacterId,
            bool isNativeLoadout,
            IReadOnlyList<int> poolUnitIds,
            int primaryUnitId,
            int followerUnitId)
        {
            Contract.Requires(!string.IsNullOrWhiteSpace(followerCharacterId), "followerCharacterId is required");
            ValidateDualPool(poolUnitIds);
            Contract.Requires(poolUnitIds.Count >= 2, "double battle requires at least 2 combos in the pool");
            Contract.Requires(ContainsId(poolUnitIds, primaryUnitId), "primaryUnitId must be in poolUnitIds");
            Contract.Requires(ContainsId(poolUnitIds, followerUnitId), "followerUnitId must be in poolUnitIds");
            Contract.Requires(primaryUnitId != followerUnitId, "primary and follower must start with distinct combo units");

            _hasCharacterFollower = true;
            _followerCharacterId = followerCharacterId.Trim();
            _followerIsNativeLoadout = isNativeLoadout;
            _activeLeadRole = DualLeadRole.Primary;
            _primaryCharUnitId = primaryUnitId;
            _followerCharUnitId = followerUnitId;
            _dualComboPool.Clear();
            for (int i = 0; i < poolUnitIds.Count; i++)
            {
                _dualComboPool.Add(poolUnitIds[i]);
            }

            // Follower AI operates at StoryPlayer tactical tier while obeying SupportMode.
            _units[followerUnitId].AiTier = ComputerAiTier.StoryPlayer;
            _wildEngageCap = WildEngageCapPerPlayer;

            if (math.lengthsq(_playerCenter) > 1e-6f)
            {
                _followerPosition = _playerCenter;
                _followerForward = _playerForward;
                _hasFollowerPosition = true;
            }
        }

        private bool IsEncounterInCombat() => AnyActiveEngaged() || _activeTrainer >= 0 || HasActiveConfrontation;

        /// <summary>Remaining voluntary lead-character switch cooldown in ms at <paramref name="nowMs"/>.</summary>
        /// <remarks>Pre: nowMs in CombatTime. Post: >= 0. Side effects: none.</remarks>
        public long LeadSwitchCooldownRemainingMs(long nowMs)
        {
            Contract.Requires(nowMs >= 0 && nowMs <= CombatTime.MaxMs, "nowMs out of CombatTime");
            if (!_hasLeadSwitched || !IsEncounterInCombat())
            {
                return 0;
            }

            int cd = _balance.MoveSetSwitchCooldownMs;
            if (cd <= 0)
            {
                return 0;
            }

            long rem = _lastLeadSwitchMs + cd - nowMs;
            return rem > 0 ? rem : 0;
        }

        /// <summary>
        /// Switches player control between the primary character and the assigned character follower.
        /// Works in both exploration (no cooldown) and combat (2 s voluntary switch cooldown; forced bypasses cooldown).
        /// </summary>
        /// <remarks>
        /// REQ: docs/design/combat.md#角色追隨者與雙打.
        /// Pre: nowMs in CombatTime.
        /// Post: returns false if !HasCharacterFollower, target role's unit is fainted/absent, or (!forced &amp;&amp; cooldown active);
        ///       otherwise toggles ActiveLeadRole, swaps active move-set source (freezing outgoing CDs) if in master mode,
        ///       and emits <see cref="EncounterEventKind.LeadCharacterSwitched"/>.
        /// Side effects: updates ActiveLeadRole, _mainId, master stance, and appends event on true.
        /// </remarks>
        public bool TrySwitchLeadCharacter(long nowMs, bool forced = false)
        {
            Contract.Requires(nowMs >= 0 && nowMs <= CombatTime.MaxMs, "nowMs out of CombatTime");
            if (!_hasCharacterFollower)
            {
                return false;
            }

            DualLeadRole nextRole = _activeLeadRole == DualLeadRole.Primary
                ? DualLeadRole.Follower
                : DualLeadRole.Primary;
            int nextUnitId = nextRole == DualLeadRole.Follower ? _followerCharUnitId : _primaryCharUnitId;
            if (nextUnitId < 0 || nextUnitId >= _units.Count || _units[nextUnitId].Combatant.IsFainted)
            {
                return false;
            }

            if (!forced && IsEncounterInCombat() && LeadSwitchCooldownRemainingMs(nowMs) > 0)
            {
                return false;
            }

            _activeLeadRole = nextRole;
            if (!forced && IsEncounterInCombat())
            {
                _lastLeadSwitchMs = nowMs;
                _hasLeadSwitched = true;
            }

            // Keep _mainId and PlayerMaster move-set controller synchronized so outgoing CDs freeze automatically.
            if (_units[nextUnitId].Fielded)
            {
                _mainId = nextUnitId;
                if (_playerMasterMode && _playerMaster != null)
                {
                    if (!_playerMaster.HasSource(nextUnitId))
                    {
                        _playerMaster.RegisterSource(nextUnitId, _units[nextUnitId].Moves.Count, nowMs);
                    }

                    _playerMaster.TrySwitchMoveSet(nextUnitId, nowMs, forced: true);
                    RefreshPlayerMasterState(nowMs, emitSwitchEvent: false);
                }
            }

            // Swap AI tier so the newly AI-controlled character fights at StoryPlayer tier.
            int aiUnitId = CurrentAiFollowerUnitId;
            if (aiUnitId >= 0 && aiUnitId < _units.Count)
            {
                _units[aiUnitId].AiTier = ComputerAiTier.StoryPlayer;
            }

            _events.Add(new EncounterEvent(
                EncounterEventKind.LeadCharacterSwitched,
                PlayerCharacterId,
                nextUnitId,
                forced ? 1 : 0,
                (int)_activeLeadRole));
            return true;
        }

        /// <summary>
        /// Advances dual-character faint relays (auto-switching fainted lead or follower to the next alive combo in
        /// the 4-combo pool, or forcing a lead switch when no reserve remains) and exploration follower positioning.
        /// </summary>
        /// <remarks>
        /// REQ: docs/design/combat.md#角色追隨者與雙打.
        /// Pre: nowMs in CombatTime.
        /// Post: any fainted primary/follower slot has been relayed if an alive reserve existed; if the active lead
        ///       has no alive unit and the other role is alive, control switches to the surviving role.
        /// Side effects: may field reserve units, toggle ActiveLeadRole, update follower world position, and emit events.
        /// </remarks>
        public void AdvanceCharacterFollower(long nowMs)
        {
            if (_dualComboPool.Count == 0)
            {
                return;
            }

            // 1. Relay fainted Primary character combo to next alive reserve.
            if (IsUnitFaintedOrInvalid(_primaryCharUnitId))
            {
                int faintedId = _primaryCharUnitId;
                int nextId = FindNextAliveDualReserve();
                if (nextId != CombatAi.NoTarget)
                {
                    RelayCharacterSlot(DualLeadRole.Primary, faintedId, nextId, nowMs);
                }
            }

            // 2. Relay fainted Follower character combo to next alive reserve.
            if (_hasCharacterFollower && IsUnitFaintedOrInvalid(_followerCharUnitId))
            {
                int faintedId = _followerCharUnitId;
                int nextId = FindNextAliveDualReserve();
                if (nextId != CombatAi.NoTarget)
                {
                    RelayCharacterSlot(DualLeadRole.Follower, faintedId, nextId, nowMs);
                }
            }

            // 3. If currently controlled character has no alive unit left, force lead switch to surviving partner.
            if (_hasCharacterFollower && IsUnitFaintedOrInvalid(CurrentLeadUnitId))
            {
                int otherUnitId = CurrentAiFollowerUnitId;
                if (!IsUnitFaintedOrInvalid(otherUnitId))
                {
                    TrySwitchLeadCharacter(nowMs, forced: true);
                }
            }

            // 4. Update exploration follower sphere position behind the player character.
            if (_hasCharacterFollower && math.lengthsq(_playerCenter) > 1e-6f)
            {
                UpdateFollowerExplorationPosition();
            }
        }

        private void RelayCharacterSlot(DualLeadRole role, int faintedId, int nextUnitId, long nowMs)
        {
            EncounterUnit nextUnit = _units[nextUnitId];
            if (!nextUnit.Fielded)
            {
                float3 spawnPos = math.lengthsq(_playerCenter) > 1e-6f ? _playerCenter : nextUnit.Position;
                float3 spawnDir = math.lengthsq(spawnPos) > 1e-6f ? math.normalize(spawnPos) : new float3(0f, 1f, 0f);
                Field(nextUnitId, spawnDir, false, nowMs);
            }

            if (role == DualLeadRole.Primary)
            {
                _primaryCharUnitId = nextUnitId;
            }
            else
            {
                _followerCharUnitId = nextUnitId;
            }

            if (role == ActiveLeadRole)
            {
                _mainId = nextUnitId;
                if (_playerMasterMode && _playerMaster != null)
                {
                    if (!_playerMaster.HasSource(nextUnitId))
                    {
                        _playerMaster.RegisterSource(nextUnitId, nextUnit.Moves.Count, nowMs);
                    }

                    _playerMaster.TrySwitchMoveSet(nextUnitId, nowMs, forced: true);
                    RefreshPlayerMasterState(nowMs, emitSwitchEvent: false);
                }
            }
            else
            {
                nextUnit.AiTier = ComputerAiTier.StoryPlayer;
            }

            _events.Add(new EncounterEvent(
                EncounterEventKind.DualCharacterRelayed,
                PlayerCharacterId,
                nextUnitId,
                (int)role,
                faintedId));
        }

        private int FindNextAliveDualReserve()
        {
            for (int i = 0; i < _dualComboPool.Count; i++)
            {
                int id = _dualComboPool[i];
                if (id == _primaryCharUnitId || id == _followerCharUnitId)
                {
                    continue;
                }

                if (id >= 0 && id < _units.Count && !_units[id].Combatant.IsFainted)
                {
                    return id;
                }
            }

            return CombatAi.NoTarget;
        }

        private void UpdateFollowerExplorationPosition()
        {
            if (!_hasFollowerPosition)
            {
                _followerPosition = _playerCenter;
                _followerForward = _playerForward;
                _hasFollowerPosition = true;
                return;
            }

            float3 leadUp = Up(_playerCenter);
            float3 folUp = Up(_followerPosition);
            double distM = ArcM(leadUp, folUp, _planet.Radius);
            if (distM <= FollowerFollowLeashM)
            {
                return;
            }

            // Step along the sphere tangent toward the lead character using PlanetFrame (never Vector3.up).
            float3 tangent = _playerCenter - _followerPosition;
            tangent -= math.dot(tangent, folUp) * folUp;
            float tLen = math.length(tangent);
            if (tLen <= 1e-5f)
            {
                return;
            }

            float3 dir = tangent / tLen;
            float maxStep = math.min((float)(distM - FollowerFollowLeashM), FollowerMoveSpeedMps * 0.05f);
            float3 stepped = _followerPosition + dir * maxStep;
            float3 nextDir = math.normalize(stepped);
            float r = math.length(_playerCenter);
            _followerPosition = nextDir * r;
            _followerForward = dir;
        }

        private void ValidateDualPool(IReadOnlyList<int> poolUnitIds)
        {
            Contract.Requires(poolUnitIds != null, "poolUnitIds must be non-null");
            Contract.Requires(poolUnitIds.Count >= 1 && poolUnitIds.Count <= MaxDualBattleCombos,
                "dual battle pool size must be 1..4");
            for (int i = 0; i < poolUnitIds.Count; i++)
            {
                int id = poolUnitIds[i];
                EncounterUnit u = Get(id);
                Contract.Requires(u.Side == EncounterSide.Player, "dual battle pool units must be Player-side");
                for (int j = i + 1; j < poolUnitIds.Count; j++)
                {
                    Contract.Requires(poolUnitIds[j] != id, "dual battle pool must not contain duplicate ids");
                }
            }
        }

        private bool IsUnitFaintedOrInvalid(int unitId) =>
            unitId < 0 || unitId >= _units.Count || _units[unitId].Combatant.IsFainted;

        private int UnitHpOrZero(int unitId) =>
            unitId >= 0 && unitId < _units.Count ? _units[unitId].Combatant.Hp : 0;

        private int UnitMaxHpOrZero(int unitId) =>
            unitId >= 0 && unitId < _units.Count ? _units[unitId].Combatant.MaxHp : 0;
    }
}
