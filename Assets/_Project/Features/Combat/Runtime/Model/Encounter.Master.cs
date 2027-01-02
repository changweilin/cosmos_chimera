using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;

namespace Cosmimera.Combat
{
    public sealed partial class Encounter
    {
        private bool _playerMasterMode;
        private MasterStanceController _playerMaster;
        private Combatant _playerCombatant;
        private IReadOnlyList<EffectSpec> _playerGearEffects = Array.Empty<EffectSpec>();
        private WeaponLoadout _playerWeapons;
        private int _playerGearHpBonusPercent;
        private int _playerGearFlatHp;
        private int _playerGearFlatSpeed;
        private int _playerGearFlatYangAtk;
        private int _playerGearFlatYinAtk;
        private int _playerGearFlatYangDef;
        private int _playerGearFlatYinDef;
        private bool _playerBlockHeld;
        private bool _playerIsBlocking;
        private long _playerBlockPressedAtMs = long.MinValue / 2;
        private long _playerParryReadyAtMs = long.MinValue / 2;
        private long _playerLastBlockingMs = long.MinValue / 2;
        private long _playerStanceGaugeMilli;
        private long _playerGuardBrokenUntilMs;
        private int _playerWindupSlot = EncounterUnit.NoWindup;
        private int _playerWindupTargetId = CombatAi.NoTarget;
        private long _playerWindupStartedAtMs;
        private long _playerWindupEndsAtMs;
        private int _playerWindupDurationMs;
        private CastContext _playerWindupContext;
        private float3 _playerWindupForward;
        private int _playerWindupSourceUnitId = CombatAi.NoTarget;
        private bool _playerWindupIsGuardAttack;
        private bool _hasPendingPlayerDash;
        private float3 _pendingPlayerDashPos;
        private float3 _playerForward;
        private readonly List<int> _masterHpScratch = new List<int>(4);
        private readonly int[] _masterMasteryScratch = new int[10];
        private readonly int[] _masterResistScratch = new int[10];

        /// <summary>True when Player Master combat mode is enabled (player is main combatant, creatures are AI followers).</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool PlayerMasterMode => _playerMasterMode;

        /// <summary>Unit id of the player's currently active move-set creature, or <see cref="CombatAi.NoTarget"/>.</summary>
        /// <remarks>Pre: none. Post: CombatAi.NoTarget or active Player-side unit id. Side effects: none.</remarks>
        public int ActivePlayerMoveSetUnitId => _playerMaster != null ? _playerMaster.ActiveSourceUnitId : CombatAi.NoTarget;

        /// <summary>Whether the player character is blocking this tick in Player Master mode.</summary>
        /// <remarks>Pre: none. Post: false outside PlayerMasterMode. Side effects: none.</remarks>
        public bool IsPlayerBlocking => _playerIsBlocking;

        /// <summary>Whether the player character is rooted by a planted pavise block this tick (combat.md#格擋, Q-A41).</summary>
        /// <remarks>Pre: none. Post: true iff IsPlayerBlocking and the held shield is Planted. Side effects: none.</remarks>
        public bool IsPlayerRooted => _playerIsBlocking && _playerCombatant != null &&
            _playerCombatant.ShieldTrait == ShieldTrait.Planted;

        /// <summary>Reports the player character's facing for the pavise front cone in Player Master mode.</summary>
        /// <remarks>
        /// Pre: forward finite. Post: stored for hits resolved from now on; a zero vector counts every hit as frontal.
        /// Side effects: none beyond the stored facing.
        /// </remarks>
        public void SetPlayerForward(float3 forward)
        {
            Contract.Requires(math.all(math.isfinite(forward)), "player forward must be finite");
            _playerForward = forward;
        }

        /// <summary>True when the player character's guard is broken at <paramref name="nowMs"/>.</summary>
        /// <remarks>Pre: none. Post: true iff nowMs &lt; guard broken end. Side effects: none.</remarks>
        public bool IsPlayerGuardBroken(long nowMs) => nowMs < _playerGuardBrokenUntilMs;

        /// <summary>Normalized guard stance gauge in [0, 1] toward guard break in Player Master mode.</summary>
        /// <remarks>Pre: none. Post: in [0, 1]. Side effects: none.</remarks>
        public float PlayerStanceFraction
        {
            get
            {
                if (_player == null || _player.MaxHp <= 0)
                {
                    return 0f;
                }

                long capMilli = Math.Max(1L, (long)_balance.Block.CapacityHp(_player.MaxHp) * 1000L);
                return math.clamp(_playerStanceGaugeMilli / (float)capMilli, 0f, 1f);
            }
        }

        /// <summary>Equipped special shield trait in Player Master mode.</summary>
        /// <remarks>Pre: none. Post: defined ShieldTrait (None when unequipped). Side effects: none.</remarks>
        public ShieldTrait PlayerShieldTrait =>
            _playerCombatant != null ? _playerCombatant.ShieldTrait : ShieldTrait.None;

        /// <summary>Player's current combatant stance HP/stats when in Player Master or pooled mode, or null.</summary>
        /// <remarks>Pre: none. Post: null until SetPlayerMasterMode, SetPlayerEquipment, or SetPlayerHpPool runs. Side effects: none.</remarks>
        public Combatant PlayerCombatant => _playerCombatant;

        /// <summary>Primary weapon animation group equipped by the player in Player Master mode.</summary>
        /// <remarks>Pre: none. Post: UnarmedFist when unarmed/shield-only or outside PlayerMasterMode. Side effects: none.</remarks>
        public WeaponAnimGroup PlayerWeaponAnimGroup =>
            _playerCombatant != null ? _playerCombatant.ActiveWeaponAnimGroup : WeaponAnimGroup.UnarmedFist;

        /// <summary>Weapon animation group of the most recent accepted player cast in Player Master mode.</summary>
        /// <remarks>Pre: none. Post: defined WeaponAnimGroup. Side effects: none.</remarks>
        public WeaponAnimGroup LastPlayerCastAnimGroup { get; private set; } = WeaponAnimGroup.UnarmedFist;

        /// <summary>True iff the most recent accepted player cast was a sword+shield simultaneous guard-attack.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool LastPlayerCastWasGuardAttack { get; private set; }

        /// <summary>
        /// Enables or disables Player Master mode: player character is the main controlled combatant whose MaxHP sums
        /// fielded followers and whose stats, trait, and move set follow the active move-set creature.
        /// </summary>
        /// <remarks>
        /// Pre: none.
        /// Post: PlayerMasterMode == enabled; if enabled, fielded player followers are registered and player stance synced.
        /// Side effects: allocates master controller / combatant on first enable; updates PlayerVitals MaxHP.
        /// </remarks>
        public void SetPlayerMasterMode(bool enabled)
        {
            _playerMasterMode = enabled;
            if (!enabled)
            {
                _playerBlockHeld = false;
                _playerIsBlocking = false;
                _playerWindupSlot = EncounterUnit.NoWindup;
                _playerWindupIsGuardAttack = false;
                LastPlayerCastAnimGroup = WeaponAnimGroup.UnarmedFist;
                LastPlayerCastWasGuardAttack = false;
                if (_playerHpPool != null && _playerCombatant != null)
                {
                    SyncPlayerStatusToSelected();
                }

                return;
            }

            EnsurePlayerMasterInitialized();
            long nowMs = _lastTickMs >= 0 ? _lastTickMs : 0;
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (u.Side == EncounterSide.Player && u.IsActive)
                {
                    _playerMaster.RegisterSource(u.Id, u.Moves.Count, nowMs);
                }
            }

            RefreshPlayerMasterState(nowMs, emitSwitchEvent: false);
        }

        /// <summary>
        /// Applies the player's 7-slot equipment bonuses (combat modifiers, weapons/shield, HP %, and six-stat flat bonuses).
        /// </summary>
        /// <remarks>
        /// Pre: effects non-null with 0..EffectBook.MaxEquipmentEffects non-instant entries; hpBonusPercent >= 0; flat stats >= 0.
        /// Post: player combatant receives equipment effects, weapons/shield, and flat bonuses from now on.
        /// Side effects: updates _playerCombatant and refreshes player MaxHP if active.
        /// </remarks>
        public void SetPlayerEquipment(
            IReadOnlyList<EffectSpec> effects,
            in WeaponLoadout weapons,
            int hpBonusPercent = 0,
            int flatHp = 0,
            int flatSpeed = 0,
            int flatYangAtk = 0,
            int flatYinAtk = 0,
            int flatYangDef = 0,
            int flatYinDef = 0)
        {
            Contract.Requires(effects != null && effects.Count <= EffectBook.MaxEquipmentEffects,
                "effects must have 0..MaxEquipmentEffects entries");
            Contract.Requires(hpBonusPercent >= 0, "hpBonusPercent must be >= 0");
            Contract.Requires(flatHp >= 0 && flatSpeed >= 0 && flatYangAtk >= 0 && flatYinAtk >= 0 &&
                flatYangDef >= 0 && flatYinDef >= 0, "flat bonuses must be >= 0");

            EnsurePlayerMasterInitialized();
            var copy = new EffectSpec[effects.Count];
            for (int i = 0; i < effects.Count; i++)
            {
                Contract.Requires(!effects[i].IsInstant && effects[i].MaxStacks >= 1,
                    "equipment needs constructed non-instant effects");
                copy[i] = effects[i];
            }

            _playerGearEffects = copy;
            _playerWeapons = weapons;
            _playerGearHpBonusPercent = hpBonusPercent;
            _playerGearFlatHp = flatHp;
            _playerGearFlatSpeed = flatSpeed;
            _playerGearFlatYangAtk = flatYangAtk;
            _playerGearFlatYinAtk = flatYinAtk;
            _playerGearFlatYangDef = flatYangDef;
            _playerGearFlatYinDef = flatYinDef;

            _playerCombatant.Book.SetEquipmentEffectsRuntime(_playerGearEffects);
            _playerCombatant.SetWeaponsRuntime(_playerWeapons);

            if (_playerHpPool != null)
            {
                for (int i = 0; i < _playerHpPool.Count; i++)
                {
                    _units[_playerHpPool[i]].Combatant.SetGearHpBonus(_playerGearFlatHp, _playerGearHpBonusPercent);
                }
            }

            if (_playerMasterMode)
            {
                long nowMs = _lastTickMs >= 0 ? _lastTickMs : 0;
                RefreshPlayerMasterState(nowMs, emitSwitchEvent: false);
            }
        }

        /// <summary>Remaining voluntary move-set switch lockout (2000 ms default) for the player at <paramref name="nowMs"/>.</summary>
        /// <remarks>Pre: nowMs in CombatTime. Post: 0..MoveSetSwitchCooldownMs. Side effects: none.</remarks>
        public long PlayerMoveSetSwitchRemainingMs(long nowMs)
        {
            CombatTime.Require(nowMs, _lastTickMs >= 0 ? _lastTickMs : 0);
            return _playerMaster == null ? 0 : _playerMaster.SwitchLockoutRemainingMs(nowMs);
        }

        /// <summary>Remaining cooldown (ms) on the player's move-set slot for <paramref name="followerUnitId"/> (stays frozen while inactive).</summary>
        /// <remarks>Pre: followerUnitId registered; slot valid; nowMs in CombatTime. Post: >= 0. Side effects: none.</remarks>
        public long PlayerMoveCooldownRemainingMs(int followerUnitId, int slot, long nowMs)
        {
            Contract.Requires(_playerMaster != null && _playerMaster.HasSource(followerUnitId),
                "follower is not registered in player master");
            CombatTime.Require(nowMs, _lastTickMs >= 0 ? _lastTickMs : 0);
            return _playerMaster.GetCooldowns(followerUnitId).RemainingMs(slot, nowMs);
        }

        /// <summary>Safely reads remaining cooldown (ms) for <paramref name="followerUnitId"/> without throwing if unregistered.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns true and sets <paramref name="remainingMs"/> &gt;= 0 when registered and slot/time are valid; otherwise false and 0.
        /// Side effects: none.
        /// </remarks>
        public bool TryGetPlayerMoveCooldownRemainingMs(int followerUnitId, int slot, long nowMs, out long remainingMs)
        {
            remainingMs = 0;
            long minNow = _lastTickMs >= 0 ? _lastTickMs : 0;
            if (_playerMaster == null || !_playerMaster.HasSource(followerUnitId) || nowMs < minNow || nowMs > CombatTime.MaxMs)
            {
                return false;
            }

            MoveCooldowns cd = _playerMaster.GetCooldowns(followerUnitId);
            if (slot < 0 || slot >= cd.SlotCount)
            {
                return false;
            }

            remainingMs = cd.RemainingMs(slot, nowMs);
            return true;
        }

        /// <summary>
        /// Voluntarily switches the player's active move-set, non-HP stats, and trait to <paramref name="followerUnitId"/>.
        /// Enforces the 2000 ms lockout and freezes the outgoing follower's move-set cooldowns.
        /// </summary>
        /// <remarks>
        /// Pre: followerUnitId indexes Units; nowMs >= LastTickMs.
        /// Post: true iff PlayerMasterMode, follower is active Player-side, distinct from current source, and 2s lockout is 0;
        ///       on true, outgoing cooldowns freeze, incoming cooldowns unfreeze, active stats/trait sync, and MoveSetSwitched fires.
        /// Side effects: mutates _playerMaster, _playerCombatant, cancels active player windup, appends MoveSetSwitched on true.
        /// </remarks>
        public bool TrySwitchPlayerMoveSet(int followerUnitId, long nowMs)
        {
            Contract.Requires(followerUnitId >= 0 && followerUnitId < _units.Count, "unknown unit");
            Contract.Requires(nowMs >= _lastTickMs, "nowMs must not precede LastTickMs");
            if (!_playerMasterMode || _playerMaster == null)
            {
                return false;
            }

            EncounterUnit target = _units[followerUnitId];
            if (target.Side != EncounterSide.Player || !target.IsActive)
            {
                return false;
            }

            _playerMaster.RegisterSource(followerUnitId, target.Moves.Count, nowMs);
            int previousSource = _playerMaster.ActiveSourceUnitId;
            if (!_playerMaster.TrySwitchMoveSet(followerUnitId, nowMs, forced: false))
            {
                return false;
            }

            CancelPlayerWindup(nowMs);
            SyncPlayerCombatantToFollower(target);
            _events.Add(new EncounterEvent(EncounterEventKind.MoveSetSwitched, PlayerCharacterId, followerUnitId, 0,
                previousSource >= 0 ? previousSource : 0));
            return true;
        }

        /// <summary>Reports the player character's block key state in Player Master mode.</summary>
        /// <remarks>
        /// Pre: nowMs in CombatTime.
        /// Post: pressing block records nowMs for the press-to-parry perfect-block window (GD-02: 180 ms).
        /// Side effects: mutates block held/press state.
        /// </remarks>
        public void SetPlayerBlockHeld(bool held, long nowMs)
        {
            CombatTime.Require(nowMs, 0);
            if (!_playerBlockHeld && held)
            {
                if (nowMs >= _playerParryReadyAtMs)
                {
                    _playerBlockPressedAtMs = nowMs;
                    _playerParryReadyAtMs = nowMs + _balance.Block.PerfectCooldownMs;
                }
                else
                {
                    _playerBlockPressedAtMs = long.MinValue / 2;
                }
            }

            _playerBlockHeld = held;
        }

        /// <summary>
        /// Attempts to cast <paramref name="slot"/> of the player's currently active move-set creature from
        /// <paramref name="playerPosition"/> facing <paramref name="playerForward"/>.
        /// </summary>
        /// <remarks>
        /// Pre: slot >= 0; playerPosition and playerForward finite; nowMs >= LastTickMs.
        /// Post: true iff PlayerMasterMode, player alive/not blocked/not rolling/not guard-broken/not winding up, active
        ///       move-set creature valid, and slot off cooldown; cooldown starts when windup finishes (or immediately when
        ///       windup_ms == 0).
        /// Side effects: mutates active move-set cooldowns (when instant), player windup or resolves cast immediately, appends events.
        /// </remarks>
        public bool TryPlayerCast(int slot, int targetId, float3 playerPosition, float3 playerForward, long nowMs) =>
            TryPlayerCast(slot, targetId, playerPosition, playerForward, nowMs, requestPlusMove: false);

        /// <summary>
        /// Attempts to cast <paramref name="slot"/> of the player's currently active move-set creature, optionally
        /// spending 1 <see cref="Encounter.PlayerOverloadGauge"/> segment to upgrade it into a Z-A Plus Move.
        /// REQ: docs/design/combat.md#強化招式, docs/design/combat.md#CD.
        /// </summary>
        /// <remarks>
        /// Pre: slot >= 0; playerPosition and playerForward finite; nowMs >= LastTickMs.
        /// Post: true iff PlayerMasterMode, player alive/not blocked/not rolling/not guard-broken/not winding up, active
        ///       move-set creature valid, and slot off cooldown; Overloaded sources upgrade automatically for free.
        /// Side effects: consumes 1 gauge segment when Plus Move accepted (unless Overloaded), starts windup or resolves cast, appends events.
        /// </remarks>
        public bool TryPlayerCast(int slot, int targetId, float3 playerPosition, float3 playerForward, long nowMs,
            bool requestPlusMove)
        {
            Contract.Requires(slot >= 0, "slot must be non-negative");
            Contract.Requires(math.all(math.isfinite(playerPosition)) && math.all(math.isfinite(playerForward)),
                "position and forward must be finite");
            Contract.Requires(nowMs >= _lastTickMs, "nowMs must not precede LastTickMs");
            if (!_playerMasterMode || _playerMaster == null || _player == null || _player.IsDowned)
            {
                return false;
            }

            int activeId = _playerMaster.ActiveSourceUnitId;
            if (activeId < 0 || activeId >= _units.Count)
            {
                return false;
            }

            EncounterUnit source = _units[activeId];
            if (!source.IsActive || slot >= source.Moves.Count)
            {
                return false;
            }

            bool guardAttack = _playerIsBlocking && _playerCombatant.CanAttackWhileBlocking;
            if ((_playerIsBlocking && !guardAttack) || IsPlayerGuardBroken(nowMs) || _player.IsRolling(nowMs) ||
                _playerCombatant.Ailments.IsFrozen(nowMs) || _playerWindupSlot != EncounterUnit.NoWindup)
            {
                return false;
            }

            _playerCenter = playerPosition + Up(playerPosition) * PlayerBodyRadiusM;
            float3 up = Up(_playerCenter);
            float3 forward = Tangent(up, playerForward, PlanetFrame.FromUp(up).North);

            int resolvedTarget = targetId;
            if (resolvedTarget == ObjectTargetId)
            {
                if (!ObjectFocusIntact())
                {
                    resolvedTarget = CombatAi.NoTarget;
                }
            }
            else if (!IsValidEnemy(EncounterSide.Player, resolvedTarget))
            {
                resolvedTarget = CombatAi.NoTarget;
            }

            HitVolume vol = source.Volumes[slot];
            if (resolvedTarget == CombatAi.NoTarget && vol.Anchor == HitVolumeAnchor.AimPoint)
            {
                resolvedTarget = NearestValidEnemyForSide(EncounterSide.Player, _playerCenter);
            }

            if (resolvedTarget != CombatAi.NoTarget)
            {
                forward = TangentToward(_playerCenter, TargetPosition(resolvedTarget), forward);
            }

            int windupMs = source.MoveDefs[slot].WindupMs;
            if (_playerCombatant.Ailments.IsActive(Ailment.Shock, nowMs))
            {
                windupMs = (int)((long)windupMs * 125 / 100);
            }

            bool freePlus = source.Combatant.IsOverloaded;
            bool isPlusMove = freePlus || (requestPlusMove && PlayerOverloadGauge.AvailableSegments > 0);

            EncounterUnit hpUnit = BeginPlayerHp();
            MoveCooldowns cds = _playerMaster.GetCooldowns(activeId);
            CastMove move = source.Moves[slot];
            WeatherProfile weather = WeatherAt(up, nowMs);
            WeaponAnimGroup castAnimGroup = _playerCombatant.NextCastAnimGroup;
            int damageScalePermille = guardAttack ? _balance.Block.GuardAttackDamagePermille : 1000;
            if (_playerCombatant.BeginCast(slot, move, nowMs, weather, cds, out CastContext ctx,
                    damageScalePermille, guardAttack, _balance.WeaponTraits,
                    deferCooldown: windupMs > 0, isPlusMove: isPlusMove, plusTuning: _balance.PlusMove,
                    isNight: IsNightAtDirection(up, nowMs)) != CastResult.Accepted)
            {
                return false;
            }

            if (isPlusMove && !freePlus)
            {
                PlayerOverloadGauge.TryConsumeSegment();
            }

            CommitPlayerHp(hpUnit, nowMs);
            LastPlayerCastAnimGroup = castAnimGroup;
            LastPlayerCastWasGuardAttack = guardAttack;
            _events.Add(new EncounterEvent(EncounterEventKind.Cast, PlayerCharacterId, resolvedTarget, slot, 0));
            if (isPlusMove)
            {
                _events.Add(new EncounterEvent(EncounterEventKind.PlusMoveUsed, PlayerCharacterId, resolvedTarget, slot, 0));
            }

            if (windupMs > 0)
            {
                _playerWindupSlot = slot;
                _playerWindupTargetId = resolvedTarget;
                _playerWindupStartedAtMs = nowMs;
                _playerWindupEndsAtMs = nowMs + windupMs;
                _playerWindupDurationMs = windupMs;
                _playerWindupContext = ctx;
                _playerWindupForward = forward;
                _playerWindupSourceUnitId = activeId;
                _playerWindupIsGuardAttack = guardAttack;
                return true;
            }

            ResolvePlayerCast(source, slot, resolvedTarget, ctx, weather, _playerCenter, forward, nowMs);
            return true;
        }

        /// <summary>Consumes any pending player dash destination from a player-cast dash move.</summary>
        /// <remarks>Pre: none. Post: true once per dash cast, returning surface position. Side effects: clears pending dash.</remarks>
        public bool TryConsumePlayerDash(out float3 destination)
        {
            if (!_hasPendingPlayerDash)
            {
                destination = float3.zero;
                return false;
            }

            _hasPendingPlayerDash = false;
            destination = _pendingPlayerDashPos;
            return true;
        }

        /// <summary>
        /// Adds a follower (concurrent at waveOrder == 0, or relay/車輪戰 reserve at waveOrder >= 1) controlled by
        /// BOSS <paramref name="bossUnitId"/>. BOSS mirrors player Master+Follower rules.
        /// </summary>
        /// <remarks>
        /// Pre: bossUnitId indexes a Boss unit; def valid; waveOrder >= 0.
        /// Post: follower unit added with MasterUnitId == bossUnitId; waveOrder == 0 enters fielded and raises BOSS MaxHP.
        /// Side effects: allocates follower unit, initializes BOSS MasterStanceController if needed, updates BOSS MaxHP.
        /// </remarks>
        public EncounterUnit AddBossFollower(int bossUnitId, CreatureDef def, IReadOnlyList<MoveDef> partnerMoves,
            IReadOnlyList<TraitDef> partnerTraits, float3 direction, int level, WildIndividual individual, int waveOrder = 0)
        {
            EncounterUnit boss = Get(bossUnitId);
            Contract.Requires(boss.IsBoss && boss.Side == EncounterSide.Wild, "bossUnitId must be a boss unit");
            Contract.Requires(individual != null, "wild units need an individual");
            Contract.Requires(waveOrder >= 0, "waveOrder must be >= 0");
            ValidatePartnerLists(partnerMoves, partnerTraits);

            EnsureUnitMasterInitialized(boss, isBossMaster: true);
            long nowMs = _lastTickMs >= 0 ? _lastTickMs : 0;

            EncounterUnit follower = AddUnit(EncounterSide.Wild, def, null, direction, level, false, partnerMoves, individual);
            ApplyPartnerTraitsWithRecord(follower, partnerTraits);
            follower.MasterUnitId = bossUnitId;
            follower.FollowerWaveOrder = waveOrder;
            follower.Fielded = waveOrder == 0;
            follower.Engaged = follower.Fielded && boss.Engaged;
            follower.AiTier = ComputerAiTier.BossMythic;
            follower.AiPersonality = def.IsMythic ? ComputerAiPersonality.Mythic : ComputerAiPersonality.Standard;
            if (follower.Fielded)
            {
                boss.MasterStance.RegisterSource(follower.Id, follower.Moves.Count, nowMs);
            }

            RefreshMasterUnitMaxHp(boss);
            return follower;
        }

        /// <summary>
        /// Registers the main avatar unit for trainer <paramref name="trainerId"/> so the trainer mirrors Player
        /// Master+Follower rules (MaxHP = sum of fielded followers, active stats/trait/moveset switchable with 2s lockout).
        /// </summary>
        /// <remarks>
        /// Pre: trainerId registered and Idle; trainer has no master unit yet; def valid.
        /// Post: Wild-side TrainerMaster unit added, waiting off-field until StartTrainerBattle.
        /// Side effects: allocates unit with MasterStanceController.
        /// </remarks>
        public EncounterUnit AddTrainerMaster(int trainerId, CreatureDef def, float3 direction, int level)
        {
            Contract.Requires(trainerId >= 0 && trainerId < _trainers.Count, "invalid trainerId");
            Contract.Requires(_trainers[trainerId] == TrainerBattleState.Idle, "add trainer master before battle starts");
            for (int i = 0; i < _units.Count; i++)
            {
                Contract.Requires(_units[i].TrainerId != trainerId || !_units[i].IsTrainerMaster,
                    "trainer already has a master unit");
            }

            EncounterUnit master = AddUnit(EncounterSide.Wild, def, null, direction, level, false, null);
            master.TrainerId = trainerId;
            master.TrainerOrder = -1;
            master.IsTrainerMaster = true;
            master.Fielded = false;
            master.AiTier = ComputerAiTier.GeneralPlayer;
            EnsureUnitMasterInitialized(master, isBossMaster: false);
            return master;
        }

        /// <summary>
        /// Switches BOSS or Trainer master <paramref name="masterUnitId"/> to use <paramref name="sourceUnitId"/>'s
        /// move set, non-HP stats, and trait, enforcing the 2000 ms lockout and freezing the outgoing cooldowns.
        /// </summary>
        /// <remarks>
        /// Pre: masterUnitId and sourceUnitId index Units; nowMs >= LastTickMs.
        /// Post: true iff master has MasterStance, source is itself (for BOSS) or its active follower, and lockout is 0.
        /// Side effects: freezes outgoing cooldowns, unfreezes incoming cooldowns, syncs master stats/trait, emits MoveSetSwitched.
        /// </remarks>
        public bool TrySwitchMasterMoveSet(int masterUnitId, int sourceUnitId, long nowMs)
        {
            Contract.Requires(masterUnitId >= 0 && masterUnitId < _units.Count, "unknown master unit");
            Contract.Requires(sourceUnitId >= 0 && sourceUnitId < _units.Count, "unknown source unit");
            Contract.Requires(nowMs >= _lastTickMs, "nowMs must not precede LastTickMs");
            return TrySwitchMasterMoveSetInternal(_units[masterUnitId], _units[sourceUnitId], nowMs, forced: false);
        }

        /// <summary>Remaining move-set switch lockout (ms) for BOSS/Trainer master <paramref name="masterUnitId"/>.</summary>
        /// <remarks>Pre: masterUnitId indexes Units; nowMs in CombatTime. Post: >= 0. Side effects: none.</remarks>
        public long MasterMoveSetSwitchRemainingMs(int masterUnitId, long nowMs)
        {
            EncounterUnit master = Get(masterUnitId);
            CombatTime.Require(nowMs, _lastTickMs >= 0 ? _lastTickMs : 0);
            return master.MasterStance == null ? 0 : master.MasterStance.SwitchLockoutRemainingMs(nowMs);
        }

        private void EnsurePlayerMasterInitialized()
        {
            if (_playerMaster == null)
            {
                _playerMaster = new MasterStanceController(_balance.MoveSetSwitchCooldownMs);
            }

            if (_playerCombatant == null)
            {
                var neutralResist = new int[10];
                for (int i = 0; i < 10; i++) neutralResist[i] = DamageModel.NeutralStat;
                var core = new CreatureStats(100, 100, 100, 100, _balance.PlayerBaseDefence, _balance.PlayerBaseDefence);
                _playerCombatant = new Combatant(_balance.Stats, _balance.Effects, core, new int[10], neutralResist,
                    new EffectBook(), MaxSlots);
                _playerCombatant.ConfigureOverloadGauge(_balance.OverloadGauge);
            }
        }

        private void EnsureUnitMasterInitialized(EncounterUnit master, bool isBossMaster)
        {
            if (master.MasterStance != null)
            {
                return;
            }

            long nowMs = _lastTickMs >= 0 ? _lastTickMs : 0;
            master.MasterStance = new MasterStanceController(_balance.MoveSetSwitchCooldownMs);
            if (isBossMaster)
            {
                master.BaseBossMaxHp = master.Combatant.MaxHp;
                master.MasterStance.RegisterSource(master.Id, master.Moves.Count, nowMs);
            }
        }

        private void RefreshPlayerMasterState(long nowMs, bool emitSwitchEvent)
        {
            if (!_playerMasterMode || _player == null)
            {
                return;
            }

            EnsurePlayerMasterInitialized();
            _masterHpScratch.Clear();
            int firstActiveId = CombatAi.NoTarget;
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (u.Side == EncounterSide.Player && u.IsActive)
                {
                    _masterHpScratch.Add(u.Combatant.MaxHp);
                    _playerMaster.RegisterSource(u.Id, u.Moves.Count, nowMs);
                    if (firstActiveId == CombatAi.NoTarget)
                    {
                        firstActiveId = u.Id;
                    }
                }
            }

            if (_masterHpScratch.Count > 0)
            {
                if (_playerHpPool == null)
                {
                    int aggMax = MasterStanceController.ComputeAggregatedMaxHp(_masterHpScratch, _playerGearFlatHp, _playerGearHpBonusPercent);
                    _player.SetDynamicMaxHp(aggMax, nowMs);
                    _playerCombatant.SyncHpExternal(_player.Hp, _player.MaxHp);
                }

                int currentId = _playerMaster.ActiveSourceUnitId;
                if (currentId < 0 || currentId >= _units.Count || !_units[currentId].IsActive)
                {
                    int previous = currentId;
                    if (_playerMaster.TrySwitchMoveSet(firstActiveId, nowMs, forced: true))
                    {
                        CancelPlayerWindup(nowMs);
                        SyncPlayerCombatantToFollower(_units[firstActiveId]);
                        if (emitSwitchEvent && previous >= 0)
                        {
                            _events.Add(new EncounterEvent(EncounterEventKind.MoveSetSwitched, PlayerCharacterId, firstActiveId, 1, previous));
                        }
                    }
                }
                else
                {
                    SyncPlayerCombatantToFollower(_units[currentId]);
                }
            }
            else
            {
                _playerMaster.ClearActiveSource(nowMs);
                CancelPlayerWindup(nowMs);
                if (_playerHpPool == null)
                {
                    int fallbackMax = MasterStanceController.ComputeAggregatedMaxHp(new[] { _player.BaseMaxHp }, _playerGearFlatHp, _playerGearHpBonusPercent);
                    _player.SetDynamicMaxHp(fallbackMax, nowMs);
                    _playerCombatant.SyncHpExternal(_player.Hp, _player.MaxHp);
                }

                int poolSel = _playerHpPool != null ? PlayerSelectedUnitId : CombatAi.NoTarget;
                if (poolSel >= 0)
                {
                    SyncPlayerCombatantToFollower(_units[poolSel]);
                }
                else
                {
                    var neutralResist = new int[10];
                    for (int i = 0; i < 10; i++) neutralResist[i] = DamageModel.NeutralStat;
                    int armorYin = math.max(0, _playerYinDefence - _balance.PlayerBaseDefence);
                    int armorYang = math.max(0, _playerYangDefence - _balance.PlayerBaseDefence);
                    var fallbackCore = new CreatureStats(
                        100 + _playerGearFlatHp,
                        100 + _playerGearFlatSpeed,
                        100 + _playerGearFlatYangAtk,
                        100 + _playerGearFlatYinAtk,
                        _balance.PlayerBaseDefence + armorYang + _playerGearFlatYangDef,
                        _balance.PlayerBaseDefence + armorYin + _playerGearFlatYinDef);
                    _playerCombatant.SetActiveStanceStats(100, fallbackCore, new int[10], neutralResist);
                    UnbindPlayerCombatantStatus();
                }
            }
        }

        private int SelectedPlayerUnitId()
        {
            if (_playerHpPool != null)
            {
                return PlayerSelectedUnitId;
            }

            if (_playerMasterMode && _playerMaster != null)
            {
                int srcId = _playerMaster.ActiveSourceUnitId;
                if (srcId >= 0 && srcId < _units.Count && _units[srcId].Side == EncounterSide.Player && _units[srcId].IsActive)
                {
                    return srcId;
                }
            }

            return CombatAi.NoTarget;
        }

        private void UnbindPlayerCombatantStatus()
        {
            if (_playerCombatant == null)
            {
                return;
            }

            _playerCombatant.Book.BindDelegate(null);
            _playerCombatant.Book.ClearInnateTrait();
            _playerCombatant.Book.ClearPartnerTraits();
            _playerCombatant.BindAilments(null);
            _playerCombatant.BindElementMasteryFloors(null);
        }

        private void SyncPlayerStatusToSelected()
        {
            if (_playerCombatant == null)
            {
                return;
            }

            int selId = SelectedPlayerUnitId();
            if (selId >= 0)
            {
                SyncPlayerCombatantToFollower(_units[selId]);
            }
            else
            {
                UnbindPlayerCombatantStatus();
            }
        }

        private void EnsureActivePlayerSourceValid(long nowMs)
        {
            if (!_playerMasterMode || _playerMaster == null)
            {
                return;
            }

            int srcId = _playerMaster.ActiveSourceUnitId;
            if (srcId < 0 || srcId >= _units.Count || !_units[srcId].IsActive)
            {
                RefreshPlayerMasterState(nowMs, emitSwitchEvent: true);
            }
        }

        private void OnPlayerSideUnitFainted(long nowMs)
        {
            if (_playerMasterMode)
            {
                RefreshPlayerMasterState(nowMs, emitSwitchEvent: true);
            }
            else if (_playerHpPool != null)
            {
                SyncPlayerStatusToSelected();
            }
        }

        private void SyncPlayerCombatantToFollower(EncounterUnit follower)
        {
            int armorYin = math.max(0, _playerYinDefence - _balance.PlayerBaseDefence);
            int armorYang = math.max(0, _playerYangDefence - _balance.PlayerBaseDefence);
            CreatureStats src = follower.Combatant.Core;
            var syncedCore = new CreatureStats(
                src.Hp + _playerGearFlatHp,
                src.Speed + _playerGearFlatSpeed,
                src.YangAtk + _playerGearFlatYangAtk,
                src.YinAtk + _playerGearFlatYinAtk,
                src.YangDef + armorYang + _playerGearFlatYangDef,
                src.YinDef + armorYin + _playerGearFlatYinDef);

            for (int e = 0; e < 10; e++)
            {
                _masterMasteryScratch[e] = follower.Combatant.GetBaseMastery((Element)e);
                _masterResistScratch[e] = follower.Combatant.GetBaseResist((Element)e);
            }

            _playerCombatant.SetActiveStanceStats(follower.Combatant.Level, syncedCore, _masterMasteryScratch, _masterResistScratch);
            if (_playerHpPool != null)
            {
                _playerCombatant.SyncHpExternal(follower.Combatant.Hp, follower.Combatant.MaxHp);
            }

            _playerCombatant.Book.BindDelegate(follower.Combatant.Book);
            _playerCombatant.BindAilments(follower.Combatant.Ailments);
            _playerCombatant.BindElementMasteryFloors(follower.Combatant);
        }

        private static void SyncTraitBooks(EffectBook target, EncounterUnit source)
        {
            TraitDef trait = source.Def.Trait;
            if (trait != null)
            {
                var effects = new EffectSpec[trait.Effects.Count];
                for (int i = 0; i < effects.Length; i++) effects[i] = EffectSpec.FromDef(trait.Effects[i]);
                target.SetInnateTrait(trait.Id, TriggerSpec.FromDef(trait.Trigger), effects);
            }
            else
            {
                target.ClearInnateTrait();
            }

            target.ClearPartnerTraits();
            if (source.PartnerTraits != null)
            {
                for (int i = 0; i < source.PartnerTraits.Count; i++)
                {
                    TraitDef pt = source.PartnerTraits[i];
                    if (pt == null) continue;
                    IReadOnlyList<EffectDef> srcEffects = pt.EffectsFor(true);
                    var pe = new EffectSpec[srcEffects.Count];
                    for (int k = 0; k < pe.Length; k++) pe[k] = EffectSpec.FromDef(srcEffects[k]);
                    target.AddPartnerTraitRuntime(pt.Id, TriggerSpec.FromDef(pt.Trigger), pe);
                }
            }
        }

        private void CancelPlayerWindup(long nowMs)
        {
            if (_playerWindupSlot == EncounterUnit.NoWindup)
            {
                return;
            }

            int slot = _playerWindupSlot;
            int srcId = _playerWindupSourceUnitId;
            _playerWindupSlot = EncounterUnit.NoWindup;
            _playerWindupIsGuardAttack = false;
            if (_playerMaster != null && _playerMaster.TryGetCooldowns(srcId, out MoveCooldowns cds) &&
                !cds.IsReady(slot, nowMs))
            {
                cds.Refund(slot, nowMs);
            }

            _events.Add(new EncounterEvent(EncounterEventKind.Interrupted, PlayerCharacterId, CombatAi.NoTarget, slot, 0));
        }

        private void UpdatePlayerMasterBlocking(long nowMs, int dtMs)
        {
            if (!_playerMasterMode || _player == null)
            {
                _playerIsBlocking = false;
                return;
            }

            bool blocking = !_player.IsDowned && !IsPlayerGuardBroken(nowMs) && !_player.IsRolling(nowMs) &&
                !_playerCombatant.Ailments.IsFrozen(nowMs) && _playerBlockHeld;
            _playerIsBlocking = blocking;
            if (blocking)
            {
                _playerLastBlockingMs = nowMs;
                if (_playerWindupSlot != EncounterUnit.NoWindup && !_playerWindupIsGuardAttack)
                {
                    CancelPlayerWindup(nowMs);
                }
            }
            else if (_playerStanceGaugeMilli > 0 && nowMs - _playerLastBlockingMs >= _balance.Block.StanceRegenDelayMs)
            {
                long drain = (long)_balance.Block.CapacityHp(_player.MaxHp) * _balance.Block.StanceRegenPermillePerS * dtMs / 1000;
                _playerStanceGaugeMilli = math.max(0L, _playerStanceGaugeMilli - drain);
            }
        }

        private void StepPlayerMasterWindup(long nowMs)
        {
            if (!_playerMasterMode || _playerWindupSlot == EncounterUnit.NoWindup)
            {
                return;
            }

            if (_player == null || _player.IsDowned || IsPlayerGuardBroken(nowMs) || _player.IsRolling(nowMs) ||
                _playerCombatant.Ailments.IsFrozen(nowMs))
            {
                CancelPlayerWindup(nowMs);
                return;
            }

            if (nowMs < _playerWindupEndsAtMs)
            {
                return;
            }

            int slot = _playerWindupSlot;
            int targetId = _playerWindupTargetId;
            CastContext ctx = _playerWindupContext;
            int sourceId = _playerWindupSourceUnitId;
            _playerWindupSlot = EncounterUnit.NoWindup;
            _playerWindupIsGuardAttack = false;
            if (sourceId < 0 || sourceId >= _units.Count)
            {
                return;
            }

            EncounterUnit source = _units[sourceId];
            if (_playerMaster != null && _playerMaster.TryGetCooldowns(sourceId, out MoveCooldowns cds))
            {
                cds.Start(slot, nowMs, ctx.CooldownMs);
            }

            bool targetAlive = targetId == ObjectTargetId ? ObjectFocusIntact() : IsValidEnemy(EncounterSide.Player, targetId);
            float3 forward = _playerWindupForward;
            if (!targetAlive)
            {
                targetId = CombatAi.NoTarget;
            }
            else
            {
                forward = TangentToward(_playerCenter, TargetPosition(targetId), forward);
            }

            ResolvePlayerCast(source, slot, targetId, ctx, WeatherAt(Up(_playerCenter), nowMs), _playerCenter, forward, nowMs);
        }

        private void ResolvePlayerCast(EncounterUnit source, int slot, int targetId, in CastContext ctx,
            in WeatherProfile weather, float3 position, float3 castForward, long nowMs)
        {
            HitVolume volume = EffectMath.ApplyRange(source.Volumes[slot], source.RangeClasses[slot],
                ctx.RangePercentSum, _balance.Stats, _balance.Effects);
            if (ctx.IsPlusMove && ctx.PlusRangeBonusPercent > 0)
            {
                volume = MoveGeometry.ScaleAoE(volume, ctx.PlusRangeBonusPercent);
            }

            volume = MoveGeometry.ApplyPlanetCap(volume, source.RangeClasses[slot], _rangeCapMm);

            if (volume.Kind == HitVolumeKind.Caster)
            {
                EncounterUnit hpUnit = BeginPlayerHp();
                HitReport r = _playerCombatant.ReceiveSupport(ctx, nowMs);
                CommitPlayerHp(hpUnit, nowMs);
                _events.Add(new EncounterEvent(EncounterEventKind.Support, PlayerCharacterId, PlayerCharacterId, slot, r.Healed));
                if (_player.IsDowned)
                {
                    _events.Add(new EncounterEvent(EncounterEventKind.PlayerDowned, PlayerCharacterId, PlayerCharacterId, slot, 0));
                }

                return;
            }

            if (volume.Kind == HitVolumeKind.Ally)
            {
                for (int i = 0; i < _units.Count; i++)
                {
                    EncounterUnit ally = _units[i];
                    if (ally.Side == EncounterSide.Player && ally.IsActive &&
                        MoveGeometry.Overlaps(volume, _planet, position, castForward, ally.Position, ally.BodyRadiusM))
                    {
                        Support(ally, ally, ctx, slot, nowMs);
                        break;
                    }
                }

                return;
            }

            if (weather.ProjectileDriftDegrees > 0f && source.RangeClasses[slot] != RangeClass.Melee)
            {
                float maxRad = math.radians(weather.ProjectileDriftDegrees);
                float angleRad = ((_rng.NextInt(0, 2001) - 1000) / 1000f) * maxRad;
                castForward = math.normalize(math.mul(quaternion.AxisAngle(Up(position), angleRad), castForward));
            }

            float3 anchor = position;
            if (volume.Anchor == HitVolumeAnchor.AimPoint)
            {
                float3 aim = targetId >= 0 ? TargetPosition(targetId) : position + castForward * (volume.CastDistanceMm * 0.001f);
                anchor = MoveGeometry.ResolveAnchor(volume, _planet, position, aim);
            }

            AffectDungeonSurface(ctx.Move.Element, volume, anchor, castForward, nowMs);
            if (source.MoveDefs[slot].Shape == MoveShape.Field)
            {
                int fieldLifeMs = source.MoveDefs[slot].FieldDurationMs;
                if (ctx.IsPlusMove && ctx.PlusDurationBonusPercent > 0)
                {
                    long scaled = ((long)fieldLifeMs * (100 + ctx.PlusDurationBonusPercent) + 50L) / 100L;
                    fieldLifeMs = scaled > EffectBook.MaxDurationMs ? EffectBook.MaxDurationMs : (int)scaled;
                }

                var timeline = new FieldTimeline(nowMs, fieldLifeMs, _balance.Effects.FieldTickMs);
                var field = new PlacedField(PlayerCharacterId, EncounterSide.Player, slot, ctx, volume, anchor, castForward, timeline);
                _fields.Add(field);
                int due = timeline.TicksDue(nowMs - 1, nowMs);
                for (int k = 0; k < due; k++)
                {
                    ResolveVolume(PlayerCharacterId, EncounterSide.Player, slot, ctx, volume, anchor, castForward, nowMs);
                }

                return;
            }

            ResolveVolume(PlayerCharacterId, EncounterSide.Player, slot, ctx, volume, anchor, castForward, nowMs);

            if (volume.DashDistanceMm > 0)
            {
                float3 end = MoveGeometry.ResolveDashEnd(volume, _planet, position, castForward);
                float3 endDirection = _planet.ToDirection(end);
                float playerRadius = _balance.Collision.CharacterMm * 0.001f;
                if (!(_surface.IsBlocked(endDirection, playerRadius) && !_surface.IsBlocked(Up(position), playerRadius)))
                {
                    _hasPendingPlayerDash = true;
                    _pendingPlayerDashPos = _planet.ToWorld(endDirection, _surface.GroundAltitude(endDirection));
                }
            }
        }

        /// <summary>Notifies the encounter that the player character started a dodge roll, applying Burn extinguish and Sunder laceration to the selected creature.</summary>
        /// <remarks>
        /// REQ: docs/design/status-ailments.md.
        /// Pre: nowMs in CombatTime and >= LastTickMs (or >= 0 before first Tick).
        /// Post: if a selected creature is active, its Burn remaining time drops by 2 s and active Sunder deals laceration damage (possibly fainting it).
        /// Side effects: mutates the selected creature's AilmentBook and HP; may append Hit/Faint/PlayerDowned events.
        /// </remarks>
        public void NotifyPlayerRolled(long nowMs)
        {
            CombatTime.Require(nowMs, _lastTickMs >= 0 ? _lastTickMs : 0);
            int selId = SelectedPlayerUnitId();
            if (selId < 0)
            {
                return;
            }

            EncounterUnit sel = _units[selId];
            if (sel.Combatant.IsFainted)
            {
                return;
            }

            if (sel.Combatant.Ailments.OnRoll(nowMs))
            {
                ApplySunderDamage(sel, nowMs);
                if (sel.Combatant.IsFainted && _player != null && _player.IsDowned)
                {
                    _events.Add(new EncounterEvent(EncounterEventKind.PlayerDowned, sel.Id, PlayerCharacterId, 0, 0));
                }
            }
        }

        // A hit with no volume (tests, scripted damage) is not a projectile and takes its direction from the caster.
        internal void HitPlayerMaster(int casterId, int slot, in CastContext ctx, long nowMs) =>
            HitPlayerMaster(casterId, slot, ctx, default, _playerCenter, nowMs);

        internal void HitPlayerMaster(int casterId, int slot, in CastContext ctx, in HitVolume volume, float3 anchor, long nowMs)
        {
            SyncPlayerStatusToSelected();
            EncounterUnit hpUnit = BeginPlayerHp();
            bool invulnerable = _player.IsInvulnerable(nowMs);
            bool perfectDodge = invulnerable && _player.IsPerfectDodge(nowMs, _balance.CreatureRoll.PerfectDodgeMs);
            bool perfectBlock = _playerIsBlocking && !IsPlayerGuardBroken(nowMs) &&
                nowMs >= _playerBlockPressedAtMs &&
                nowMs - _playerBlockPressedAtMs <= _balance.Block.PerfectWindowMs;
            bool blocked = _playerIsBlocking || perfectBlock;
            int blockTotal = 0;
            if (blocked)
            {
                int basePermille = _playerCombatant.HasShield
                    ? _balance.Block.ShieldPermilleFor(_playerCombatant.ShieldTrait)
                    : _balance.Block.BasePermille;
                long total = basePermille + _playerCombatant.BlockReductionDelta(nowMs) * 10;
                blockTotal = PierceBlock(ctx.WeaponTrait, PlantedBlockPermille(_playerCombatant.ShieldTrait,
                    (int)math.clamp(total, 0L, 2000L), casterId, anchor, _playerCenter, _playerForward));
            }

            int bonus = 0;
            if (IsSelectedPlayerElement(Element.Metal) && IsSaltSprayAt(Up(_playerCenter), nowMs))
            {
                bonus += 10;
            }

            if (_playerCombatant.Ailments.IsActive(Ailment.Eclipse, nowMs))
            {
                float3 toAttacker = anchor - _playerCenter;
                if (math.lengthsq(toAttacker) > 1e-6f && math.lengthsq(_playerForward) > 1e-6f &&
                    math.dot(math.normalize(toAttacker), math.normalize(_playerForward)) <= 0.35f)
                {
                    bonus += 15;
                }
            }

            CastContext effectiveCtx = ctx;
            if (IsPositionInSteam(_playerCenter, nowMs) ||
                (casterId >= 0 && casterId < _units.Count && IsPositionInSteam(_units[casterId].Position, nowMs)))
            {
                effectiveCtx = effectiveCtx.WithAccuracyDeltaOffset(-15);
            }

            HitReport r = _playerCombatant.ReceiveHostile(effectiveCtx, true, ref _rng, nowMs, bonus,
                math.min(1000, blockTotal), invulnerable, PlayerAirborne, isPerfectBlock: perfectBlock);
            CommitPlayerHp(hpUnit, nowMs);
            bool hit = r.Outcome == HitOutcome.Hit;
            bool grazed = r.Outcome == HitOutcome.Graze;
            EncounterEventKind outcomeEvent = hit ? EncounterEventKind.Hit
                : grazed ? EncounterEventKind.Graze
                : EncounterEventKind.Miss;
            _events.Add(new EncounterEvent(outcomeEvent, casterId, PlayerCharacterId, slot, r.Damage, hit && r.Critical));
            if (hit)
            {
                if (_hazardRooms != null && r.Damage > 0)
                    DungeonImpact(casterId, _playerCenter, r.Damage, _playerCombatant.MaxHp,
                        _playerCombatant.EffectiveResistPercent(effectiveCtx.Move.Element, nowMs), r.Fainted, r.Critical, nowMs);
                if (r.AilmentResult.Reaction == AilmentReactionKind.SteamExtinguish)
                {
                    RegisterSteamCloud(_playerCenter, nowMs);
                }

                EmitPlayerAilmentEvents(casterId, r.AilmentResult, nowMs);
            }
            if (perfectDodge)
            {
                _events.Add(new EncounterEvent(EncounterEventKind.PerfectDodge, casterId, PlayerCharacterId, slot, 0));
                PlayerOverloadGauge.Add(_balance.OverloadGauge.GainOnPerfectDodge);
                StaggerAttacker(casterId, PlayerCharacterId, nowMs);
            }

            if ((hit || grazed) && blocked)
            {
                if (perfectBlock)
                {
                    _playerParryReadyAtMs = nowMs;
                    _events.Add(new EncounterEvent(EncounterEventKind.PerfectBlock, casterId, PlayerCharacterId, slot, 0));
                    PlayerOverloadGauge.Add(_balance.OverloadGauge.GainOnPerfectBlock);
                }

                _events.Add(new EncounterEvent(EncounterEventKind.Blocked, casterId, PlayerCharacterId, slot, r.Damage));
                if (!perfectBlock && !r.Fainted)
                {
                    BlockTuning b = _balance.Block;
                    long capMilli = (long)b.CapacityHp(_player.MaxHp) * 1000;
                    long preBlock = r.PreBlockDamage;
                    if (_playerCombatant.Ailments.IsActive(Ailment.Sunder, nowMs))
                    {
                        preBlock = preBlock * 135 / 100;
                    }

                    _playerStanceGaugeMilli = math.min(capMilli, _playerStanceGaugeMilli + preBlock * 1000);
                    if (_playerStanceGaugeMilli >= capMilli)
                    {
                        _playerStanceGaugeMilli = 0;
                        _playerGuardBrokenUntilMs = nowMs + b.GuardBreakMs;
                        _playerIsBlocking = false;
                        _events.Add(new EncounterEvent(EncounterEventKind.GuardBroken, casterId, PlayerCharacterId, 0, 0));
                        CancelPlayerWindup(nowMs);
                    }
                }

                Reflect(casterId, PlayerCharacterId, slot, ctx,
                    BlockReturnPercent(_playerCombatant.ShieldTrait, perfectBlock, volume.IsProjectile, blockTotal), nowMs);
            }

            if ((hit || grazed) && r.Damage > 0 && !r.Fainted)
            {
                PlayerOverloadGauge.Add(_balance.OverloadGauge.GainOnDamageTaken);
                if (hit && ctx.WeaponTrait == WeaponTrait.Bleed && !perfectBlock)
                {
                    TryBleed(_playerCombatant, r.Damage, nowMs);
                }

                if (hit && r.AilmentResult.SpreadTriggered)
                {
                    int excludeId = hpUnit != null ? hpUnit.Id : SelectedPlayerUnitId();
                    SpreadAilmentsFrom(excludeId, _playerCenter, EncounterSide.Player, _playerCombatant.Ailments, ctx, nowMs);
                }
            }

            if (_player.IsDowned)
            {
                _events.Add(new EncounterEvent(EncounterEventKind.PlayerDowned, casterId, PlayerCharacterId, slot, 0));
            }
        }

        private int NearestValidEnemyForSide(EncounterSide side, float3 fromPos)
        {
            int best = CombatAi.NoTarget;
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < _units.Count; i++)
            {
                if (!IsValidEnemy(side, i))
                {
                    continue;
                }

                float d2 = math.lengthsq(_units[i].Position - fromPos);
                if (d2 < bestDistSq)
                {
                    bestDistSq = d2;
                    best = i;
                }
            }

            return best;
        }

        private static EncounterUnit SourceUnitOf(EncounterUnit unit)
        {
            if (unit.MasterStance == null)
            {
                return unit;
            }

            int srcId = unit.MasterStance.ActiveSourceUnitId;
            return unit.OwnerEncounter != null && srcId >= 0 && srcId < unit.OwnerEncounter._units.Count
                ? unit.OwnerEncounter._units[srcId]
                : unit;
        }

        private static MoveCooldowns CooldownsOf(EncounterUnit unit)
        {
            if (unit.MasterStance != null && unit.MasterStance.ActiveSourceUnitId >= 0)
            {
                return unit.MasterStance.GetCooldowns(unit.MasterStance.ActiveSourceUnitId);
            }

            return unit.Combatant.Cooldowns;
        }

        private bool TrySwitchMasterMoveSetInternal(EncounterUnit master, EncounterUnit source, long nowMs, bool forced)
        {
            if (master.MasterStance == null)
            {
                return false;
            }

            bool isSelf = source.Id == master.Id && master.IsBoss;
            bool isOwnedActiveFollower = source.MasterUnitId == master.Id && source.IsActive;
            if (!isSelf && !isOwnedActiveFollower)
            {
                return false;
            }

            master.MasterStance.RegisterSource(source.Id, source.Moves.Count, nowMs);
            int prev = master.MasterStance.ActiveSourceUnitId;
            if (!master.MasterStance.TrySwitchMoveSet(source.Id, nowMs, forced))
            {
                return false;
            }

            if (master.WindupSlot != EncounterUnit.NoWindup)
            {
                CancelWindup(master, nowMs);
            }

            SyncMasterUnitToSource(master, source);
            _events.Add(new EncounterEvent(EncounterEventKind.MoveSetSwitched, master.Id, source.Id, forced ? 1 : 0,
                prev >= 0 ? prev : 0));
            return true;
        }

        private void SyncMasterUnitToSource(EncounterUnit master, EncounterUnit source)
        {
            if (source.Id == master.Id && master.SelfSnapshotValid)
            {
                master.Combatant.SetActiveStanceStats(master.SelfLevel, master.SelfCore, master.SelfMastery, master.SelfResist);
                SyncTraitBooks(master.Combatant.Book, master);
                return;
            }

            for (int e = 0; e < 10; e++)
            {
                _masterMasteryScratch[e] = source.Combatant.GetBaseMastery((Element)e);
                _masterResistScratch[e] = source.Combatant.GetBaseResist((Element)e);
            }

            master.Combatant.SetActiveStanceStats(source.Combatant.Level, source.Combatant.Core,
                _masterMasteryScratch, _masterResistScratch);
            SyncTraitBooks(master.Combatant.Book, source);
        }

        private void RefreshMasterUnitMaxHp(EncounterUnit master)
        {
            if (master.MasterStance == null)
            {
                return;
            }

            _masterHpScratch.Clear();
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (u.MasterUnitId == master.Id && u.IsActive)
                {
                    _masterHpScratch.Add(u.Combatant.MaxHp);
                }
            }

            int baseHp = 0;
            if (master.IsBoss)
            {
                int hpPermille = _balance.Coop.BossHpPermille(CoopPlayerCount);
                baseHp = hpPermille == DerivedStats.Permille
                    ? master.BaseBossMaxHp
                    : Math.Max(1, (int)(((long)master.BaseBossMaxHp * hpPermille + 500L) / DerivedStats.Permille));
            }
            if (baseHp == 0 && _masterHpScratch.Count == 0)
            {
                return;
            }

            int aggMaxHp = MasterStanceController.ComputeAggregatedMaxHp(_masterHpScratch, baseHp, 0);
            master.Combatant.SetAggregatedMaxHp(aggMaxHp);
        }

        private void AdvanceMasterUnits(long nowMs)
        {
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit master = _units[i];
                if (master.MasterStance == null)
                {
                    continue;
                }

                if (master.IsBoss)
                {
                    if (master.Combatant.IsFainted)
                    {
                        for (int k = 0; k < _units.Count; k++)
                        {
                            EncounterUnit f = _units[k];
                            if (f.MasterUnitId == master.Id && f.Fielded)
                            {
                                f.Fielded = false;
                                f.Engaged = false;
                                f.WantsEngage = false;
                            }
                        }

                        continue;
                    }

                    if (master.IsActive)
                    {
                        AdvanceBossFollowersAndStance(master, nowMs);
                    }
                }
            }
        }

        private void AdvanceBossFollowersAndStance(EncounterUnit boss, long nowMs)
        {
            bool changed = false;
            int activeFollowers = 0;
            EncounterUnit firstActiveFollower = null;
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit f = _units[i];
                if (f.MasterUnitId != boss.Id)
                {
                    continue;
                }

                if (f.IsActive)
                {
                    activeFollowers++;
                    if (firstActiveFollower == null)
                    {
                        firstActiveFollower = f;
                    }

                    if (boss.Engaged && !f.Engaged)
                    {
                        Engage(f);
                    }
                }
                else if (f.Fielded && f.Combatant.IsFainted)
                {
                    f.Fielded = false;
                    changed = true;
                }
            }

            // Relay the next wave follower (車輪戰) when a fielded slot opens.
            if (activeFollowers == 0)
            {
                EncounterUnit nextWave = null;
                for (int i = 0; i < _units.Count; i++)
                {
                    EncounterUnit f = _units[i];
                    if (f.MasterUnitId == boss.Id && !f.Fielded && !f.Combatant.IsFainted &&
                        (nextWave == null || f.FollowerWaveOrder < nextWave.FollowerWaveOrder))
                    {
                        nextWave = f;
                    }
                }

                if (nextWave != null)
                {
                    float3 bossUp = Up(boss.Position);
                    float3 offsetDir = math.normalize(bossUp + Tangent(bossUp, boss.Forward) * (2.5f / _planet.Radius));
                    Place(nextWave, offsetDir);
                    nextWave.Fielded = true;
                    nextWave.Engaged = boss.Engaged;
                    boss.MasterStance.RegisterSource(nextWave.Id, nextWave.Moves.Count, nowMs);
                    firstActiveFollower = nextWave;
                    activeFollowers++;
                    changed = true;
                }
            }

            if (changed)
            {
                RefreshMasterUnitMaxHp(boss);
            }

            int activeSrc = boss.MasterStance.ActiveSourceUnitId;
            bool activeSrcValid = activeSrc == boss.Id ||
                (activeSrc >= 0 && activeSrc < _units.Count && _units[activeSrc].MasterUnitId == boss.Id && _units[activeSrc].IsActive);
            if (!activeSrcValid)
            {
                EncounterUnit fallback = firstActiveFollower ?? boss;
                TrySwitchMasterMoveSetInternal(boss, fallback, nowMs, forced: true);
            }
            else if (boss.Engaged && boss.WindupSlot == EncounterUnit.NoWindup &&
                boss.MasterStance.SwitchLockoutRemainingMs(nowMs) == 0 && firstActiveFollower != null)
            {
                TryTacticalMasterSwitch(boss, _units[activeSrc], nowMs, isTrainer: false, trainerId: -1);
            }
        }

        private static bool HasAnyReadyMove(EncounterUnit master, EncounterUnit source, long nowMs)
        {
            if (!master.MasterStance.TryGetCooldowns(source.Id, out MoveCooldowns cds))
            {
                return true;
            }

            for (int s = 0; s < source.Moves.Count; s++)
            {
                if (cds.IsReady(s, nowMs))
                {
                    return true;
                }
            }

            return false;
        }

        private void ApplyPartnerTraitsWithRecord(EncounterUnit unit, IReadOnlyList<TraitDef> partnerTraits)
        {
            unit.PartnerTraits = partnerTraits;
            ApplyPartnerTraits(unit, partnerTraits);
        }
    }
}
