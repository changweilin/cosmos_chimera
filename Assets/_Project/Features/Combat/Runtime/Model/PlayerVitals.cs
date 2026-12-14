using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.WorldGen;

namespace Cosmimera.Combat
{
    /// <summary>Why a dodge-roll request was accepted or refused.</summary>
    public enum RollResult
    {
        /// <summary>Roll started.</summary>
        Ok = 0,
        /// <summary>The previous roll's cooldown is still running.</summary>
        OnCooldown = 1,
        /// <summary>The player is at 0 HP.</summary>
        Downed = 2,
    }

    /// <summary>The player character's yin or yang defence (combat.md#玩家角色的守, Q-C75).</summary>
    /// <remarks>Pre: per method. Post: deterministic results per method contract. Side effects: none.</remarks>
    public static class PlayerDefence
    {
        /// <summary>Base defence plus armor points for one polarity.</summary>
        /// <remarks>
        /// REQ: combat.md#玩家角色的守 — baseDefence (100, matching average adult creature defence) is not scaled by
        /// player level; level difference enters via the damage formula's level multiplier instead.
        /// Pre: baseDefence &gt;= 1; 1 &lt;= playerLevel &lt;= 100; armorPoints &gt;= 0.
        /// Post: baseDefence + armorPoints, saturated at int.MaxValue; &gt;= 1.
        /// Side effects: none.
        /// </remarks>
        public static int Compute(int baseDefence, int playerLevel, int armorPoints)
        {
            Contract.Requires(baseDefence >= 1, "baseDefence must be >= 1");
            Contract.Requires(playerLevel >= 1 && playerLevel <= 100, "playerLevel must be 1..100");
            Contract.Requires(armorPoints >= 0, "armorPoints must be >= 0");
            long total = (long)baseDefence + armorPoints;
            return total > int.MaxValue ? int.MaxValue : (int)total;
        }
    }

    /// <summary>Player-character tuning from <c>Data/balance.json#player</c>.</summary>
    /// <remarks>Values confirmed as provisional by the user 2026-11-06 (P2-06). Pre: constructed with valid parameters per constructor contract. Post: represents a valid value; immutable after construction where readonly. Side effects: none.</remarks>
    public readonly struct PlayerVitalsConfig
    {
        /// <summary>Builds a config.</summary>
        /// <remarks>
        /// Pre: maxHp >= 1; 0 &lt;= rollInvulnerableMs &lt;= rollDurationMs &lt;= rollCooldownMs.
        ///      Invulnerability inside the roll keeps i-frames tied to the animation; cooldown >= duration stops
        ///      chained rolls from giving permanent i-frames.
        /// Post: properties return the arguments unchanged.
        /// Side effects: none.
        /// </remarks>
        public PlayerVitalsConfig(int maxHp, int rollDurationMs, int rollInvulnerableMs, int rollCooldownMs)
        {
            Contract.Requires(maxHp >= 1, "player.max_hp must be >= 1");
            Contract.Requires(rollInvulnerableMs >= 0, "player.roll_invulnerable_ms must be >= 0");
            Contract.Requires(rollInvulnerableMs <= rollDurationMs, "i-frames must fit inside the roll");
            Contract.Requires(rollDurationMs <= rollCooldownMs, "roll cooldown must cover the roll");
            MaxHp = maxHp;
            RollDurationMs = rollDurationMs;
            RollInvulnerableMs = rollInvulnerableMs;
            RollCooldownMs = rollCooldownMs;
        }

        /// <summary>Fixed player HP; not derived from creature stats.</summary>
        /// <remarks>Pre: none. Post: >= 1 when built through the constructor; 0 for default(PlayerVitalsConfig). Side effects: none.</remarks>
        public int MaxHp { get; }

        /// <summary>Length of one dodge roll.</summary>
        /// <remarks>Pre: none. Post: >= RollInvulnerableMs. Side effects: none.</remarks>
        public int RollDurationMs { get; }

        /// <summary>I-frame window measured from roll start.</summary>
        /// <remarks>Pre: none. Post: 0..RollDurationMs. Side effects: none.</remarks>
        public int RollInvulnerableMs { get; }

        /// <summary>Minimum time between roll starts.</summary>
        /// <remarks>Pre: none. Post: >= RollDurationMs. Side effects: none.</remarks>
        public int RollCooldownMs { get; }
    }

    /// <summary>
    /// Encounter-backed HP pool for the player character (sum of party pool creatures; hits damage the selected unit).
    /// </summary>
    internal interface IPlayerHpPool
    {
        int TotalHp { get; }
        int TotalMaxHp { get; }
        int SelectedMaxHp { get; }
        int DamageSelected(int amount, long nowMs);
        int HealSelected(int amount, long nowMs);
        int HealSelectedPercent(int percent, long nowMs);
        void RestoreAll(long nowMs);
    }

    /// <summary>
    /// Player HP and dodge-roll i-frames. i-frames bypass the hit roll entirely.
    /// REQ: docs/design/combat.md#命中與閃避; feeds <see cref="HitResolver.Resolve"/>'s invulnerable argument.
    /// </summary>
    /// <remarks>
    /// Time is integer ms in 0..CombatTime.MaxMs supplied by the simulation (host-authoritative, replayable); the
    /// bounded domain keeps now − rollStart from wrapping (SOL P2-06 V1). Windows are half-open [start, start + length)
    /// so a hit landing exactly on the boundary tick is not invulnerable on any peer.
    /// Time watermark: TryRoll, ApplyDamage, Heal, HealPercent, and Revive record their nowMs; every member taking nowMs
    /// requires nowMs >= that watermark. Queries never move it. "State unchanged" means HP and roll state.
    /// Pre: constructed via public factory/constructor with valid arguments. Post: maintains instance invariants across member calls. Side effects: mutates instance state only where documented per method.
    /// </remarks>
    public sealed class PlayerVitals
    {
        private readonly PlayerVitalsConfig _config;
        private IPlayerHpPool _pool;
        private int _hp;
        private int _maxHp;
        private long _rollStartMs;
        private bool _hasRolled;
        private long _lastNowMs;

        /// <summary>Creates a player at full HP who has never rolled.</summary>
        /// <remarks>Pre: config built through its constructor. Post: Hp == MaxHp; !IsDowned. Side effects: none.</remarks>
        public PlayerVitals(PlayerVitalsConfig config)
        {
            Contract.Requires(config.MaxHp >= 1, "config was default-constructed");
            _config = config;
            _maxHp = config.MaxHp;
            _hp = config.MaxHp;
        }

        /// <summary>True when player HP is backed by an <see cref="Encounter"/> party pool rather than standalone HP.</summary>
        /// <remarks>Pre: none. Post: true iff bound via <see cref="Encounter.SetPlayerHpPool"/>. Side effects: none.</remarks>
        public bool IsHpPooled => _pool != null;

        /// <summary>Current HP (sum of pool creatures when <see cref="IsHpPooled"/>).</summary>
        /// <remarks>Pre: none. Post: 0..MaxHp. Side effects: none.</remarks>
        public int Hp => _pool != null ? _pool.TotalHp : _hp;

        /// <summary>Maximum HP (sum of pool creatures when <see cref="IsHpPooled"/>; else config or dynamic master MaxHP).</summary>
        /// <remarks>Pre: none. Post: >= 1. Side effects: none.</remarks>
        public int MaxHp => _pool != null ? _pool.TotalMaxHp : _maxHp;

        /// <summary>Base un-summoned MaxHp from <see cref="PlayerVitalsConfig"/>.</summary>
        /// <remarks>Pre: none. Post: >= 1. Side effects: none.</remarks>
        public int BaseMaxHp => _config.MaxHp;

        /// <summary>Binds player HP queries and mutations to an encounter party HP pool.</summary>
        /// <remarks>Pre: pool != null. Post: IsHpPooled == true; Hp/MaxHp read from pool. Side effects: stores pool reference.</remarks>
        internal void BindHpPool(IPlayerHpPool pool)
        {
            Contract.Requires(pool != null, "pool must not be null");
            _pool = pool;
        }

        /// <summary>
        /// Updates dynamic MaxHP (e.g. when summoned creatures enter or leave the field) while scaling current HP
        /// proportionally so summoning/recalling never yields free healing.
        /// </summary>
        /// <remarks>
        /// Pre: !IsHpPooled; newMaxHp >= 1; nowMs in CombatTime and >= watermark.
        /// Post: MaxHp == newMaxHp; Hp scaled proportionally (0 stays 0, alive stays >= 1).
        /// Side effects: mutates MaxHp and Hp; advances watermark.
        /// </remarks>
        public void SetDynamicMaxHp(int newMaxHp, long nowMs)
        {
            Contract.Requires(_pool == null, "dynamic MaxHP cannot be set while HP is pooled");
            Contract.Requires(newMaxHp >= 1, "newMaxHp must be >= 1");
            AdvanceTime(nowMs);
            if (newMaxHp == _maxHp)
            {
                return;
            }

            _hp = MasterStanceController.ScaleHpProportionally(_hp, _maxHp, newMaxHp);
            _maxHp = newMaxHp;
        }

        /// <summary>Synchronizes HP from the player's master combatant (clamped to 0..MaxHp).</summary>
        /// <remarks>Pre: !IsHpPooled; 0 &lt;= newHp &lt;= MaxHp; nowMs in CombatTime and >= watermark. Post: Hp == newHp. Side effects: mutates Hp; advances watermark.</remarks>
        internal void SyncHp(int newHp, long nowMs)
        {
            Contract.Requires(_pool == null, "SyncHp cannot be called while HP is pooled");
            Contract.Requires(newHp >= 0 && newHp <= _maxHp, "newHp must be in 0..MaxHp");
            AdvanceTime(nowMs);
            _hp = newHp;
        }

        /// <summary>True at 0 HP. What happens next (defeat, rescue in co-op) belongs to P3/P6.</summary>
        /// <remarks>Pre: none. Post: IsDowned iff Hp == 0. Side effects: none.</remarks>
        public bool IsDowned => Hp == 0;

        /// <summary>Starts a dodge roll.</summary>
        /// <remarks>
        /// Pre: 0 &lt;= nowMs &lt;= CombatTime.MaxMs; nowMs >= the time watermark.
        /// Post: Downed if IsDowned (checked first, even during cooldown); else OnCooldown if a roll started within
        ///       the last RollCooldownMs; else Ok and a roll starts at nowMs. Refusals leave HP and roll state unchanged.
        /// Side effects: records the roll start on Ok; advances the watermark to nowMs.
        /// </remarks>
        public RollResult TryRoll(long nowMs)
        {
            return TryRoll(nowMs, WeatherProfiles.Clear);
        }

        /// <summary>Starts a dodge roll under <paramref name="weather"/>, scaling the roll cooldown.</summary>
        /// <remarks>
        /// Pre: 0 &lt;= nowMs &lt;= CombatTime.MaxMs; nowMs >= the time watermark; weather.PlayerRollCooldownMultiplier &gt; 0;
        ///      foodCooldownModPercent in -100..100.
        /// Post: Downed if IsDowned (checked first, even during cooldown); else OnCooldown if a roll started within
        ///       the weather/food-scaled RollCooldownMs (at least RollDurationMs); else Ok and a roll starts at nowMs.
        ///       Refusals leave HP and roll state unchanged.
        /// Side effects: records the roll start on Ok; advances the watermark to nowMs.
        /// </remarks>
        public RollResult TryRoll(long nowMs, in WeatherProfile weather, int foodCooldownModPercent = 0) =>
            TryRoll(nowMs, weather, foodCooldownModPercent, hasWeatherWard: false);

        /// <summary>Starts a dodge roll under <paramref name="weather"/> with optional <c>WeatherWard</c> penalty halving.</summary>
        /// <remarks>
        /// Pre: 0 &lt;= nowMs &lt;= CombatTime.MaxMs; nowMs >= the time watermark; weather.PlayerRollCooldownMultiplier &gt; 0;
        ///      foodCooldownModPercent in -100..100.
        /// Post: Downed if IsDowned; else OnCooldown if within the warded weather/food-scaled RollCooldownMs; else Ok and starts roll.
        ///       Refusals leave HP and roll state unchanged.
        /// Side effects: records the roll start on Ok; advances the watermark to nowMs.
        /// </remarks>
        public RollResult TryRoll(long nowMs, in WeatherProfile weather, int foodCooldownModPercent, bool hasWeatherWard)
        {
            Contract.Requires(weather.PlayerRollCooldownMultiplier > 0f, "weather roll cooldown multiplier must be > 0");
            Contract.Requires(foodCooldownModPercent >= -100 && foodCooldownModPercent <= 100,
                "food cooldown modifier must be -100..100");
            AdvanceTime(nowMs);
            if (IsDowned)
            {
                return RollResult.Downed;
            }

            double weatherMult = hasWeatherWard && weather.PlayerRollCooldownMultiplier > 1f
                ? 1d + (weather.PlayerRollCooldownMultiplier - 1d) * 0.5d
                : weather.PlayerRollCooldownMultiplier;
            long effectiveCooldownMs = System.Math.Max(_config.RollDurationMs,
                (long)System.Math.Ceiling(_config.RollCooldownMs * weatherMult * (100 + foodCooldownModPercent) / 100d));
            if (_hasRolled && nowMs - _rollStartMs < effectiveCooldownMs)
            {
                return RollResult.OnCooldown;
            }

            _rollStartMs = nowMs;
            _hasRolled = true;
            return RollResult.Ok;
        }

        /// <summary>Whether the roll animation is playing at <paramref name="nowMs"/>.</summary>
        /// <remarks>
        /// Pre: 0 &lt;= nowMs &lt;= CombatTime.MaxMs; nowMs >= the time watermark.
        /// Post: true iff a roll started at s with s &lt;= nowMs &lt; s + RollDurationMs.
        /// Side effects: none (does not move the watermark).
        /// </remarks>
        public bool IsRolling(long nowMs) => InWindow(nowMs, _config.RollDurationMs);

        /// <summary>Whether hits at <paramref name="nowMs"/> are ignored without a roll.</summary>
        /// <remarks>
        /// Pre: 0 &lt;= nowMs &lt;= CombatTime.MaxMs; nowMs >= the time watermark.
        /// Post: true iff a roll started at s with s &lt;= nowMs &lt; s + RollInvulnerableMs.
        /// Side effects: none (does not move the watermark).
        /// </remarks>
        public bool IsInvulnerable(long nowMs) => InWindow(nowMs, _config.RollInvulnerableMs);

        /// <summary>Whether a hit at <paramref name="nowMs"/> lands inside the perfect-dodge window of an active roll.</summary>
        /// <remarks>
        /// Pre: 0 &lt;= nowMs &lt;= CombatTime.MaxMs; nowMs >= the time watermark; perfectDodgeMs >= 0.
        /// Post: true iff IsInvulnerable(nowMs) and a roll started at s with s &lt;= nowMs &lt; s + perfectDodgeMs.
        /// Side effects: none (does not move the watermark).
        /// </remarks>
        public bool IsPerfectDodge(long nowMs, int perfectDodgeMs)
        {
            Contract.Requires(perfectDodgeMs >= 0, "perfectDodgeMs must be >= 0");
            return IsInvulnerable(nowMs) && InWindow(nowMs, perfectDodgeMs);
        }

        /// <summary>Applies damage that already passed the hit test.</summary>
        /// <remarks>
        /// Pre: amount >= 0 (DamageModel output); 0 &lt;= nowMs &lt;= CombatTime.MaxMs; nowMs >= the time watermark.
        /// Post: if IsInvulnerable(nowMs) or IsDowned, returns 0 and Hp is unchanged; otherwise when IsHpPooled routes to
        ///       the selected pool creature (discarding overflow on faint), else decreases Hp by min(amount, Hp).
        /// Side effects: mutates Hp (or selected pool creature); advances the watermark to nowMs. The i-frame check is
        ///       repeated here so a caller that skipped HitResolver cannot damage a rolling player.
        /// </remarks>
        public int ApplyDamage(int amount, long nowMs)
        {
            Contract.Requires(amount >= 0, "damage must be >= 0");
            AdvanceTime(nowMs);
            if (IsDowned || IsInvulnerable(nowMs))
            {
                return 0;
            }

            if (_pool != null)
            {
                return _pool.DamageSelected(amount, nowMs);
            }

            int dealt = amount < _hp ? amount : _hp;
            _hp -= dealt;
            return dealt;
        }

        /// <summary>Restores up to <paramref name="amount"/> HP to a living player (or the selected pool creature).</summary>
        /// <remarks>
        /// Pre: amount >= 0; 0 &lt;= nowMs &lt;= CombatTime.MaxMs; nowMs >= the time watermark.
        /// Post: if IsDowned, returns 0 and Hp is unchanged; otherwise restores up to amount and returns HP restored.
        /// Side effects: mutates Hp (or selected pool creature); advances the watermark to nowMs.
        /// </remarks>
        public int Heal(int amount, long nowMs)
        {
            Contract.Requires(amount >= 0, "heal amount must be >= 0");
            AdvanceTime(nowMs);
            if (IsDowned || amount == 0)
            {
                return 0;
            }

            if (_pool != null)
            {
                return _pool.HealSelected(amount, nowMs);
            }

            if (_hp == _maxHp)
            {
                return 0;
            }

            int missing = _maxHp - _hp;
            int restored = amount < missing ? amount : missing;
            _hp += restored;
            return restored;
        }

        /// <summary>Restores <paramref name="percent"/>% of MaxHp (or selected pool creature's MaxHp) to a living player.</summary>
        /// <remarks>
        /// Pre: 0 &lt;= percent &lt;= 100; 0 &lt;= nowMs &lt;= CombatTime.MaxMs; nowMs >= the time watermark.
        /// Post: if IsDowned or percent == 0, returns 0 and Hp is unchanged; otherwise returns HP restored (&gt;= 0).
        /// Side effects: mutates Hp (or selected pool creature); advances the watermark to nowMs.
        /// </remarks>
        public int HealPercent(int percent, long nowMs)
        {
            Contract.Requires(percent >= 0 && percent <= 100, "heal percent must be 0..100");
            if (percent == 0)
            {
                AdvanceTime(nowMs);
                return 0;
            }

            if (_pool != null)
            {
                AdvanceTime(nowMs);
                if (IsDowned)
                {
                    return 0;
                }

                return _pool.HealSelectedPercent(percent, nowMs);
            }

            return Heal(EffectMath.HealAmount(_maxHp, percent), nowMs);
        }

        /// <summary>Restores the player (and all pool creatures when pooled) to full HP, including from Downed.</summary>
        /// <remarks>
        /// REQ: docs/design/beginner-quest.md#失敗與中斷.
        /// Pre: 0 &lt;= nowMs &lt;= CombatTime.MaxMs; nowMs &gt;= the time watermark.
        /// Post: Hp == MaxHp and !IsDowned.
        /// Side effects: mutates Hp (or revives/heals all pool creatures); advances the watermark to nowMs.
        /// </remarks>
        public void Revive(long nowMs)
        {
            AdvanceTime(nowMs);
            if (_pool != null)
            {
                _pool.RestoreAll(nowMs);
                return;
            }

            _hp = _maxHp;
        }

        private bool InWindow(long nowMs, int lengthMs)
        {
            CombatTime.Require(nowMs, _lastNowMs);
            return _hasRolled && nowMs >= _rollStartMs && nowMs - _rollStartMs < lengthMs;
        }

        private void AdvanceTime(long nowMs)
        {
            CombatTime.Require(nowMs, _lastNowMs);
            _lastNowMs = nowMs;
        }
    }
}
