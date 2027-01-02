using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.GameData;
using Cosmimera.WorldGen;

namespace Cosmimera.Combat
{
    /// <summary>A move as the cast pipeline sees it; mirrors <see cref="MoveDef"/> but is constructible in tests.</summary>
    /// <remarks>
    /// Geometry (shape, range, dash) is deliberately absent: contact is decided by <see cref="MoveGeometry"/> and
    /// passed in as a bool, so this layer stays free of planet math.
    /// Pre: build through the constructor or <see cref="FromDef"/>. Post: immutable. Side effects: none.
    /// </remarks>
    public readonly struct CastMove
    {
        /// <summary>Creates a validated move.</summary>
        /// <remarks>
        /// Pre: id non-empty; element and kind defined; 0 &lt;= power &lt;= DamageModel.MaxPower (ignored when kind == Effect);
        ///      0 &lt;= accuracyPercent &lt;= 100; baseCooldownMs >= 0; hasEffect iff kind != Damage, and then effect was built
        ///      by the EffectSpec constructor (MaxStacks >= 1);
        ///      when hasEffect and !effect.IsInstant: 1 &lt;= effectDurationMs &lt;= EffectBook.MaxDurationMs, else effectDurationMs == 0.
        /// Post: properties equal the arguments. Side effects: none.
        /// </remarks>
        public CastMove(string id, Element element, MoveKind kind, int power, int accuracyPercent, int baseCooldownMs,
            bool hasEffect, in EffectSpec effect, int effectDurationMs, Polarity polarity = Polarity.Yin,
            RangeClass rangeClass = RangeClass.Melee, int effectChancePercent = 100, int selfCostHpPercent = 0,
            IReadOnlyList<EffectSpec> selfEffects = null, int selfEffectDurationMs = 0)
        {
            Contract.Requires(polarity == Polarity.Yin || polarity == Polarity.Yang, "undefined Polarity");
            Contract.Requires(rangeClass >= RangeClass.Melee && rangeClass <= RangeClass.Long, "undefined RangeClass");
            Polarity = polarity;
            RangeClass = rangeClass;
            Contract.Requires(!string.IsNullOrEmpty(id), "id must be non-empty");
            Contract.Requires(element >= Element.Metal && element <= Element.Shadow, "undefined Element");
            Contract.Requires(kind >= MoveKind.Damage && kind <= MoveKind.Both, "undefined MoveKind");
            Contract.Requires(power >= 0 && power <= DamageModel.MaxPower, "power must be 0..MaxPower");
            Contract.Requires(accuracyPercent >= 0 && accuracyPercent <= 100, "accuracyPercent must be 0..100");
            Contract.Requires(baseCooldownMs >= 0, "baseCooldownMs must be nonnegative");
            Contract.Requires(hasEffect == (kind != MoveKind.Damage), "hasEffect iff kind != Damage");
            Contract.Requires(effectChancePercent >= 1 && effectChancePercent <= 100, "effectChancePercent must be 1..100");
            Contract.Requires(kind != MoveKind.Damage || effectChancePercent == 100, "damage moves ignore effectChancePercent");
            Contract.Requires(selfCostHpPercent >= 0 && selfCostHpPercent <= 50, "selfCostHpPercent must be 0..50");
            if (hasEffect)
            {
                Contract.Requires(effect.MaxStacks >= 1, "effect must come from the EffectSpec constructor");
            }

            if (hasEffect && !effect.IsInstant)
            {
                Contract.Requires(effectDurationMs >= 1 && effectDurationMs <= EffectBook.MaxDurationMs,
                    "a timed effect needs 1..MaxDurationMs");
            }
            else
            {
                Contract.Requires(effectDurationMs == 0, "only a timed effect has a duration");
            }

            bool hasTimedSelf = false;
            EffectSpec[] copiedSelf = System.Array.Empty<EffectSpec>();
            if (selfEffects != null && selfEffects.Count > 0)
            {
                Contract.Requires(selfEffects.Count <= 2, "selfEffects must have 0..2 entries");
                copiedSelf = new EffectSpec[selfEffects.Count];
                for (int i = 0; i < selfEffects.Count; i++)
                {
                    Contract.Requires(selfEffects[i].MaxStacks >= 1, "selfEffects must come from EffectSpec constructor");
                    copiedSelf[i] = selfEffects[i];
                    if (!selfEffects[i].IsInstant)
                    {
                        hasTimedSelf = true;
                    }
                }
            }

            if (hasTimedSelf)
            {
                Contract.Requires(selfEffectDurationMs >= 1 && selfEffectDurationMs <= EffectBook.MaxDurationMs,
                    "a timed self_effect needs 1..MaxDurationMs");
            }
            else
            {
                Contract.Requires(selfEffectDurationMs == 0, "only timed self_effects have a duration");
            }

            Id = id;
            Element = element;
            Kind = kind;
            Power = power;
            AccuracyPercent = accuracyPercent;
            BaseCooldownMs = baseCooldownMs;
            HasEffect = hasEffect;
            Effect = effect;
            EffectDurationMs = effectDurationMs;
            EffectChancePercent = effectChancePercent;
            SelfCostHpPercent = selfCostHpPercent;
            SelfEffects = copiedSelf;
            SelfEffectDurationMs = selfEffectDurationMs;
        }

        /// <summary>Move id; also the stacking source id of its effect (combat.md#效果疊加).</summary>
        /// <remarks>Pre: none. Post: non-empty, except null on default(CastMove). Side effects: none.</remarks>
        public string Id { get; }

        /// <summary>Move element.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public Element Element { get; }

        /// <summary>Damage polarity: selects 陰攻/陽攻 and 陰守/陽守 (combat.md#傷害公式).</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public Polarity Polarity { get; }

        /// <summary>Coarse engagement distance band used for weapon-move range matching.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public RangeClass RangeClass { get; }

        /// <summary>Damage, effect or both.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public MoveKind Kind { get; }

        /// <summary>Damage power; ignored when Kind == Effect (kept as given, never applied).</summary>
        /// <remarks>Pre: none. Post: 0..DamageModel.MaxPower for every kind. Side effects: none.</remarks>
        public int Power { get; }

        /// <summary>Move accuracy percent used by the roll.</summary>
        /// <remarks>Pre: none. Post: 0..100. Side effects: none.</remarks>
        public int AccuracyPercent { get; }

        /// <summary>Cooldown before SPI and cd_mod_percent.</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int BaseCooldownMs { get; }

        /// <summary>Whether the move carries an effect.</summary>
        /// <remarks>Pre: none. Post: true iff Kind != Damage. Side effects: none.</remarks>
        public bool HasEffect { get; }

        /// <summary>The effect; meaningful only when <see cref="HasEffect"/>.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public EffectSpec Effect { get; }

        /// <summary>Window of a timed effect on each target; 0 for a heal or no effect.</summary>
        /// <remarks>Pre: none. Post: 0..EffectBook.MaxDurationMs. Side effects: none.</remarks>
        public int EffectDurationMs { get; }

        /// <summary>Probability percent (1..100) that <see cref="Effect"/> applies on a landed hostile hit.</summary>
        /// <remarks>Pre: none. Post: 1..100 (0 only on default(CastMove)). Side effects: none.</remarks>
        public int EffectChancePercent { get; }

        /// <summary>Caster HP cost (% of max HP, 0..50) paid on accepted cast, clamped to leave >= 1 HP.</summary>
        /// <remarks>Pre: none. Post: 0..50. Side effects: none.</remarks>
        public int SelfCostHpPercent { get; }

        /// <summary>Self-applied effects on accepted cast (0..2 entries).</summary>
        /// <remarks>Pre: none. Post: non-null except on default(CastMove). Side effects: none.</remarks>
        public IReadOnlyList<EffectSpec> SelfEffects { get; }

        /// <summary>Duration of timed <see cref="SelfEffects"/> in ms.</summary>
        /// <remarks>Pre: none. Post: 0..EffectBook.MaxDurationMs. Side effects: none.</remarks>
        public int SelfEffectDurationMs { get; }

        /// <summary>Whether the move deals damage.</summary>
        /// <remarks>Pre: none. Post: true iff Kind != Effect. Side effects: none.</remarks>
        public bool DealsDamage => Kind != MoveKind.Effect;

        /// <summary>Converts an imported definition.</summary>
        /// <remarks>Pre: def != null and importer-validated. Post: same values as def. Side effects: none.</remarks>
        public static CastMove FromDef(MoveDef def)
        {
            return FromDef(def, false);
        }

        /// <summary>Converts an imported definition, using its ★ version when <paramref name="downgraded"/>.</summary>
        /// <remarks>
        /// REQ: creatures.md#技能星級 — a skill provided by a partner always works at ★.
        /// Pre: def != null and importer-validated. Post: def's values, or its stored ★ values where present when
        ///      downgraded (identical to FromDef(def) for a ★ move). Side effects: none.
        /// </remarks>
        public static CastMove FromDef(MoveDef def, bool downgraded)
        {
            Contract.Requires(def != null, "def must not be null");
            EffectDef effectDef = def.EffectFor(downgraded);
            bool hasEffect = effectDef != null;
            EffectSpec effect = hasEffect ? EffectSpec.FromDef(effectDef) : default;
            int duration = def.HasEffectDuration ? def.EffectDurationMsFor(downgraded) : 0;
            IReadOnlyList<EffectDef> selfDefs = def.SelfEffectsFor(downgraded);
            EffectSpec[] selfSpecs = null;
            if (selfDefs.Count > 0)
            {
                selfSpecs = new EffectSpec[selfDefs.Count];
                for (int i = 0; i < selfDefs.Count; i++)
                {
                    selfSpecs[i] = EffectSpec.FromDef(selfDefs[i]);
                }
            }

            int selfDuration = def.HasSelfEffectDurationFor(downgraded) ? def.SelfEffectDurationMsFor(downgraded) : 0;
            int effectChance = def.Kind == MoveKind.Damage ? 100 : def.EffectChanceFor(downgraded);
            return new CastMove(def.Id, def.Element, def.Kind, def.PowerFor(downgraded), def.AccuracyFor(downgraded),
                def.CooldownMsFor(downgraded), hasEffect, effect, duration, def.Polarity, def.RangeClass,
                effectChance, def.SelfCostHpPercentFor(downgraded), selfSpecs, selfDuration);
        }
    }

    /// <summary>Per-slot move cooldowns of one combatant.</summary>
    /// <remarks>
    /// REQ: docs/design/combat.md#CD; user decision 2026-11-07: a cooldown starts at the instant the cast is accepted.
    /// Time watermark: every call taking nowMs requires nowMs >= the latest nowMs passed to <see cref="Start"/> or <see cref="Reset"/>.
    /// Invariant: ReadyAtMs(slot) &lt;= CombatTime.MaxMs + int.MaxValue for every slot (no Int64 wrap).
    /// Pre: constructed via public factory/constructor with valid arguments. Post: maintains instance invariants across member calls. Side effects: mutates instance state only where documented per method.
    /// </remarks>
    public sealed class MoveCooldowns
    {
        /// <summary>Most move slots a combatant may have (signature + partner moves + field utility moves, with headroom).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int MaxSlots = 16;

        private readonly long[] _readyAt;
        private long _watermarkMs;
        private bool _isFrozen;
        private long _frozenAtMs;

        /// <summary>Creates <paramref name="slotCount"/> slots, all ready.</summary>
        /// <remarks>
        /// Pre: 1 &lt;= slotCount &lt;= MaxSlots. Post: SlotCount == slotCount; every slot ready at 0; !IsFrozen.
        /// Side effects: allocates the slot array (construction only, never per frame).
        /// </remarks>
        public MoveCooldowns(int slotCount)
        {
            Contract.Requires(slotCount >= 1 && slotCount <= MaxSlots, "slotCount must be 1..MaxSlots");
            _readyAt = new long[slotCount];
        }

        /// <summary>Number of slots.</summary>
        /// <remarks>Pre: none. Post: 1..MaxSlots. Side effects: none.</remarks>
        public int SlotCount => _readyAt.Length;

        /// <summary>Whether this cooldown set is currently frozen (e.g. inactive move-set creature after a switch).</summary>
        /// <remarks>Pre: none. Post: true between Freeze and Unfreeze. Side effects: none.</remarks>
        public bool IsFrozen => _isFrozen;

        /// <summary>Earliest time the slot can be cast again (unfrozen effective timestamp).</summary>
        /// <remarks>Pre: 0 &lt;= slot &lt; SlotCount. Post: >= 0. Side effects: none.</remarks>
        public long ReadyAtMs(int slot)
        {
            RequireSlot(slot);
            return _readyAt[slot];
        }

        /// <summary>Remaining cooldown in ms at <paramref name="nowMs"/> (remains constant while frozen).</summary>
        /// <remarks>
        /// Pre: 0 &lt;= slot &lt; SlotCount; nowMs in CombatTime and >= watermark.
        /// Post: >= 0; 0 iff IsReady(slot, nowMs).
        /// Side effects: none (does not move watermark).
        /// </remarks>
        public long RemainingMs(int slot, long nowMs)
        {
            RequireSlot(slot);
            CombatTime.Require(nowMs, _watermarkMs);
            long effectiveNow = _isFrozen ? _frozenAtMs : nowMs;
            long rem = _readyAt[slot] - effectiveNow;
            return rem > 0 ? rem : 0;
        }

        /// <summary>Whether the slot can be cast at <paramref name="nowMs"/>.</summary>
        /// <remarks>
        /// Pre: 0 &lt;= slot &lt; SlotCount; nowMs in CombatTime and >= watermark. Post: true iff effective time >= ReadyAtMs(slot)
        /// (half-open cooldown [start, start + cd); cooling slots stay not-ready while frozen). Side effects: none.
        /// </remarks>
        public bool IsReady(int slot, long nowMs)
        {
            RequireSlot(slot);
            CombatTime.Require(nowMs, _watermarkMs);
            long effectiveNow = _isFrozen ? _frozenAtMs : nowMs;
            return effectiveNow >= _readyAt[slot];
        }

        /// <summary>Freezes all cooling slots at <paramref name="nowMs"/> so their remaining time pauses.</summary>
        /// <remarks>
        /// Pre: nowMs in CombatTime and >= watermark.
        /// Post: IsFrozen == true; no-op if already frozen.
        /// Side effects: records watermark and freeze timestamp.
        /// </remarks>
        public void Freeze(long nowMs)
        {
            CombatTime.Require(nowMs, _watermarkMs);
            _watermarkMs = nowMs;
            if (_isFrozen)
            {
                return;
            }

            _frozenAtMs = nowMs;
            _isFrozen = true;
        }

        /// <summary>Unfreezes all cooling slots at <paramref name="nowMs"/>, resuming their remaining cooldowns.</summary>
        /// <remarks>
        /// Pre: nowMs in CombatTime and >= watermark.
        /// Post: !IsFrozen; every cooling slot's ReadyAtMs shifts by nowMs − frozenAtMs so RemainingMs is preserved.
        /// Side effects: updates _readyAt, records watermark, clears freeze flag.
        /// </remarks>
        public void Unfreeze(long nowMs)
        {
            CombatTime.Require(nowMs, _watermarkMs);
            _watermarkMs = nowMs;
            if (!_isFrozen)
            {
                return;
            }

            long delta = nowMs - _frozenAtMs;
            if (delta > 0)
            {
                for (int i = 0; i < _readyAt.Length; i++)
                {
                    if (_readyAt[i] > _frozenAtMs)
                    {
                        _readyAt[i] += delta;
                    }
                }
            }

            _isFrozen = false;
        }

        /// <summary>Starts the slot's cooldown at <paramref name="nowMs"/>.</summary>
        /// <remarks>
        /// Pre: !IsFrozen; IsReady(slot, nowMs); cooldownMs >= 0. Post: ReadyAtMs(slot) == nowMs + cooldownMs.
        /// Side effects: records the watermark.
        /// </remarks>
        public void Start(int slot, long nowMs, int cooldownMs)
        {
            Contract.Requires(!_isFrozen, "cannot start cooldown while frozen");
            Contract.Requires(IsReady(slot, nowMs), "slot is still cooling down");
            Contract.Requires(cooldownMs >= 0, "cooldownMs must be nonnegative");
            _watermarkMs = nowMs;
            _readyAt[slot] = nowMs + cooldownMs;
        }

        /// <summary>Gives back a cooldown started by a cast that never resolved (combat.md#前搖: interrupted windup).</summary>
        /// <remarks>
        /// Pre: 0 &lt;= slot &lt; SlotCount; nowMs in CombatTime and >= watermark.
        /// Post: slot becomes ready even if frozen; a slot already ready is unchanged. Side effects: records the watermark.
        /// </remarks>
        public void Refund(int slot, long nowMs)
        {
            RequireSlot(slot);
            CombatTime.Require(nowMs, _watermarkMs);
            _watermarkMs = nowMs;
            long effectiveNow = _isFrozen ? _frozenAtMs : nowMs;
            if (_readyAt[slot] > effectiveNow)
            {
                _readyAt[slot] = effectiveNow;
            }
        }

        /// <summary>Makes every slot ready (start of a new combat) and clears any freeze.</summary>
        /// <remarks>
        /// Pre: nowMs in CombatTime and >= watermark. Post: every ReadyAtMs == 0; !IsFrozen. Side effects: records the watermark.
        /// </remarks>
        public void Reset(long nowMs)
        {
            CombatTime.Require(nowMs, _watermarkMs);
            _watermarkMs = nowMs;
            _isFrozen = false;
            _frozenAtMs = 0;
            for (int i = 0; i < _readyAt.Length; i++)
            {
                _readyAt[i] = 0;
            }
        }

        private void RequireSlot(int slot)
        {
            Contract.Requires(slot >= 0 && slot < _readyAt.Length, "slot out of range");
        }
    }

    /// <summary>Why <see cref="Combatant.BeginCast"/> refused, or that it accepted.</summary>
    /// <remarks>Pre: none. Post: values are stable (part of the replay/net contract). Side effects: none.</remarks>
    public enum CastResult
    {
        /// <summary>The cast went out; its cooldown started.</summary>
        Accepted = 0,
        /// <summary>The slot is still cooling down; nothing changed.</summary>
        OnCooldown = 1,
        /// <summary>The caster has 0 HP; nothing changed.</summary>
        Fainted = 2,
    }

    /// <summary>
    /// Pure weather-to-ailment buildup and duration modifiers. REQ: docs/design/status-ailments.md#4, docs/design/weather.md.
    /// </summary>
    /// <remarks>Pre: none. Post: pure deterministic permille scales (1000 = 1.0x). Side effects: none.</remarks>
    public static class WeatherAilmentModifiers
    {
        /// <summary>Computes (buildupPermille, durationPermille) for <paramref name="ailment"/> under <paramref name="weather"/> and <paramref name="isNight"/>.</summary>
        /// <remarks>Pre: ailment defined. Post: both values in [500, 2000]. Side effects: none.</remarks>
        public static (int buildupPermille, int durationPermille) Resolve(Ailment ailment, in WeatherProfile weather, bool isNight = false)
        {
            Contract.Requires(ailment >= Ailment.Sunder && ailment <= Ailment.Eclipse, "undefined Ailment");
            int buildup = 1000;
            int duration = 1000;

            WeatherKind baseKind = weather.Kind;
            WeatherKind exotic = weather.Exotic;

            if (ailment == Ailment.Soaked && (baseKind == WeatherKind.Rain || baseKind == WeatherKind.Thunderstorm))
            {
                buildup = 1250;
            }
            else if (ailment == Ailment.Burn)
            {
                if (baseKind == WeatherKind.Rain || baseKind == WeatherKind.Thunderstorm)
                {
                    duration = 750;
                }
                else if (baseKind == WeatherKind.Heatwave || baseKind == WeatherKind.VolcanicAsh || exotic == WeatherKind.VolcanicAsh)
                {
                    duration = 1250;
                }
            }
            else if (ailment == Ailment.Frostbite)
            {
                if (baseKind == WeatherKind.Blizzard || baseKind == WeatherKind.DiamondDust || exotic == WeatherKind.DiamondDust)
                {
                    buildup = 1300;
                }
                else if (baseKind == WeatherKind.Heatwave || baseKind == WeatherKind.VolcanicAsh || exotic == WeatherKind.VolcanicAsh)
                {
                    buildup = 750;
                }
            }
            else if (ailment == Ailment.Eclipse)
            {
                if (isNight || baseKind == WeatherKind.Fog || baseKind == WeatherKind.Miasma || exotic == WeatherKind.Miasma)
                {
                    duration = 1250;
                }
            }

            return (buildup, duration);
        }
    }

    /// <summary>A cast frozen at the moment it went out: what every target resolves against.</summary>
    /// <remarks>
    /// The caster's modifiers are sampled once, after on_move_used fired (user decision 2026-11-07: the triggering
    /// move benefits), so every target and every field tick of this cast sees the same mastery even if the caster's
    /// buffs expire mid-flight.
    /// Pre: obtained from <see cref="Combatant.BeginCast"/>. Post: immutable. Side effects: none.
    /// </remarks>
    public readonly struct CastContext
    {
        internal CastContext(in CastMove move, int masteryPercent, long rangePercentSum, int cooldownMs, long castAtMs,
            int powerDeltaPercent = 0, int weaponPowerPermille = 1000, int accuracyDelta = 0, int critRatePermille = 0,
            int critDamagePercent = 100, int attack = 0, int attackerLevelPpm = LevelCurve.PpmOne,
            int damageScalePermille = 1000, bool isGuardAttack = false, WeaponTrait weaponTrait = WeaponTrait.None,
            int ailmentBuildupPermille = 1000, int buffBonusPercent = 0,
            bool isPlusMove = false, PlusMoveTuning plusTuning = null, bool guaranteedCrit = false,
            int ailmentDurationPermille = 1000, int elementDamagePermille = 1000)
        {
            WeaponTrait = weaponTrait;
            ElementDamageOffsetPermille = elementDamagePermille - 1000;
            AilmentBuildupOffsetPermille = ailmentBuildupPermille - 1000;
            AilmentDurationOffsetPermille = ailmentDurationPermille - 1000;
            BuffBonusPercent = buffBonusPercent;
            Attack = attack;
            // Offset keeps default(CastContext) at the neutral 1.0 scale.
            AttackerLevelPpmOffset = attackerLevelPpm - LevelCurve.PpmOne;
            AccuracyDelta = accuracyDelta;
            CritRatePermille = critRatePermille;
            CritDamageOffsetPercent = critDamagePercent - 100;
            // Stored as an offset so default(CastContext) stays a neutral ×1.
            WeaponPowerOffsetPermille = weaponPowerPermille - 1000;
            DamageScaleOffsetPermille = damageScalePermille - 1000;
            IsGuardAttack = isGuardAttack;
            Move = move;
            MasteryPercent = masteryPercent;
            RangePercentSum = rangePercentSum;
            CooldownMs = cooldownMs;
            CastAtMs = castAtMs;
            PowerDeltaPercent = powerDeltaPercent;
            IsPlusMove = isPlusMove;
            GuaranteedCrit = guaranteedCrit;
            if (isPlusMove && plusTuning != null)
            {
                PlusDamageBonusPercent = plusTuning.DamageBonusPercent;
                PlusWeaknessDamageBonusPercent = plusTuning.WeaknessDamageBonusPercent;
                PlusBlockPierceMinPercent = plusTuning.BlockPierceMinPercent;
                PlusDurationBonusPercent = plusTuning.DurationBonusPercent;
                PlusHealBonusPercent = plusTuning.HealBonusPercent;
                PlusRangeBonusPercent = plusTuning.RangeBonusPercent;
            }
            else
            {
                PlusDamageBonusPercent = 0;
                PlusWeaknessDamageBonusPercent = 0;
                PlusBlockPierceMinPercent = 0;
                PlusDurationBonusPercent = 0;
                PlusHealBonusPercent = 0;
                PlusRangeBonusPercent = 0;
            }
        }

        /// <summary>The move cast.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public CastMove Move { get; }

        /// <summary>Caster's effective mastery in the move element.</summary>
        /// <remarks>Pre: none. Post: 0..DamageModel.MaxMasteryPercent. Side effects: none.</remarks>
        public int MasteryPercent { get; }

        /// <summary>Caster's range_mod_percent sum; feed to <see cref="EffectMath.ApplyRange"/> with the built volume.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public long RangePercentSum { get; }

        /// <summary>Effective cooldown that was started.</summary>
        /// <remarks>Pre: none. Post: >= CdFloorMs for an Accepted cast; 0 on default(CastContext). Side effects: none.</remarks>
        public int CooldownMs { get; }

        /// <summary>Time the cast went out.</summary>
        /// <remarks>Pre: none. Post: in CombatTime. Side effects: none.</remarks>
        public long CastAtMs { get; }

        /// <summary>Weather percentage modifier on move power frozen at cast time.</summary>
        /// <remarks>Pre: none. Post: in [-90, 100]. Side effects: none.</remarks>
        public int PowerDeltaPercent { get; }

        private int WeaponPowerOffsetPermille { get; }

        private int ElementDamageOffsetPermille { get; }

        private int AttackerLevelPpmOffset { get; }

        // Offset keeps default(CastContext) at the neutral 1000 (100%) damage multiplier.
        private int DamageScaleOffsetPermille { get; }

        /// <summary>Final cast damage multiplier in permille (1000 = normal, 500 = half-damage guard-attack).</summary>
        /// <remarks>Pre: none. Post: 1..1000. Side effects: none.</remarks>
        public int DamageScalePermille => 1000 + DamageScaleOffsetPermille;

        /// <summary>True when this cast was fired simultaneously while blocking with sword and shield.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool IsGuardAttack { get; }

        /// <summary>Trait of the weapon hand used for this cast; None when unarmed or the hand did not match the move.</summary>
        /// <remarks>Pre: none. Post: defined (None on default(CastContext)). Side effects: none.</remarks>
        public WeaponTrait WeaponTrait { get; }

        // Offset keeps default(CastContext) at the neutral 1000 (x1) buildup.
        private int AilmentBuildupOffsetPermille { get; }
        private int AilmentDurationOffsetPermille { get; }

        /// <summary>Scale on the ailment buildup this cast applies, permille (blowgun, Plus Move, weather).</summary>
        /// <remarks>Pre: none. Post: &gt;= 500. Side effects: none.</remarks>
        public int AilmentBuildupPermille => 1000 + AilmentBuildupOffsetPermille;

        /// <summary>Scale on the ailment duration this cast applies, permille (weather/night).</summary>
        /// <remarks>Pre: none. Post: &gt;= 500. Side effects: none.</remarks>
        public int AilmentDurationPermille => 1000 + AilmentDurationOffsetPermille;

        /// <summary>Extra magnitude of the timed effects this cast gives the caster or allies, percent (war banner, Q-A42).</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int BuffBonusPercent { get; }

        // REQ: crafting.md#武器數值模型 (Q-A42) — the banner strengthens a buff, keeping its sign and type; magnitude rounds
        // away from zero and stays inside the effect delta range.
        internal static EffectSpec BoostBuff(in EffectSpec effect, int bonusPercent)
        {
            if (bonusPercent <= 0 || effect.Delta == 0 || effect.IsInstant || effect.Type == EffectType.ApplyAilment)
            {
                return effect;
            }

            int magnitude = System.Math.Min(100, (System.Math.Abs(effect.Delta) * (100 + bonusPercent) + 99) / 100);
            int delta = effect.Delta < 0 ? -magnitude : magnitude;
            return new EffectSpec(effect.Type, effect.AnyElement, effect.Element, delta, 0, effect.MaxStacks, effect.AnyAilment,
                effect.Ailment, 0);
        }

        internal static int ScaleDamage(int raw, int scalePermille)
        {
            if (raw <= 0 || scalePermille == 1000)
            {
                return raw;
            }

            long scaled = ((long)raw * scalePermille + 500) / 1000;
            return (int)(scaled <= 0 ? 1 : scaled);
        }

        /// <summary>Caster's <see cref="LevelCurve"/> damage scale frozen at cast time, ppm.</summary>
        /// <remarks>Pre: none. Post: 1..LevelCurve.PpmOne (PpmOne on default). Side effects: none.</remarks>
        public int AttackerLevelPpm => LevelCurve.PpmOne + AttackerLevelPpmOffset;

        /// <summary>Caster's attack for the move's polarity (陰攻 or 陽攻) frozen at cast time (combat.md#傷害公式).</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int Attack { get; }

        /// <summary>Caster's accuracy_mod sum frozen at cast time, percentage points.</summary>
        /// <remarks>Pre: none. Post: none (0 on default). Side effects: none.</remarks>
        public int AccuracyDelta { get; }

        /// <summary>Move accuracy plus <see cref="AccuracyDelta"/>, clamped for the hit roll.</summary>
        /// <remarks>Pre: none. Post: 0..DerivedStats.MaxAccuracyPercent. Side effects: none.</remarks>
        public int EffectiveAccuracyPercent
        {
            get
            {
                long a = (long)Move.AccuracyPercent + AccuracyDelta;
                return a < 0 ? 0 : a > DerivedStats.MaxAccuracyPercent ? DerivedStats.MaxAccuracyPercent : (int)a;
            }
        }

        /// <summary>Caster's crit chance frozen at cast time (combat.md#暴擊), permille.</summary>
        /// <remarks>Pre: none. Post: 0..1000 (0 on default: no crit). Side effects: none.</remarks>
        public int CritRatePermille { get; }

        // Offset so default(CastContext) is a neutral ×1.
        private int CritDamageOffsetPercent { get; }

        /// <summary>Caster's crit multiplier frozen at cast time, percent.</summary>
        /// <remarks>Pre: none. Post: 100..DamageModel.MaxCritDamagePercent (100 on default). Side effects: none.</remarks>
        public int CritDamagePercent => 100 + CritDamageOffsetPercent;

        /// <summary>Weapon multiplier on move power frozen at cast time, permille (1000 when unarmed).</summary>
        /// <remarks>Pre: none. Post: 1..DamageModel.MaxWeaponPermille for an Accepted cast. Side effects: none.</remarks>
        public int WeaponPowerPermille => 1000 + WeaponPowerOffsetPermille;

        /// <summary>Elemental balance damage multiplier frozen at cast time, permille (1000 in v1).</summary>
        /// <remarks>Pre: none. Post: 1..CombatBalanceTuning.MaxElementPermille (1000 on default). Side effects: none.</remarks>
        public int ElementDamagePermille => 1000 + ElementDamageOffsetPermille;

        /// <summary>Move power after the frozen weather delta, weapon multiplier, and elemental balance multiplier.</summary>
        /// <remarks>Pre: obtained from an Accepted BeginCast. Post: as DamageModel.ScalePowerByPermille(DamageModel.ScalePower(power, delta, weapon), elementDamage). Side effects: none.</remarks>
        public int EffectivePower => DamageModel.ScalePowerByPermille(
            DamageModel.ScalePower(Move.Power, PowerDeltaPercent, WeaponPowerPermille), ElementDamagePermille);

        /// <summary>Whether this cast was upgraded into a Z-A Plus Move.</summary>
        /// <remarks>Pre: none. Post: false on default(CastContext). Side effects: none.</remarks>
        public bool IsPlusMove { get; }

        /// <summary>Plus Move damage bonus percent on non-weakness hits.</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int PlusDamageBonusPercent { get; }

        /// <summary>Plus Move damage bonus percent when hitting a weakness (resist &lt; 100).</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int PlusWeaknessDamageBonusPercent { get; }

        /// <summary>Minimum percent of pre-block damage retained when piercing a normal block.</summary>
        /// <remarks>Pre: none. Post: 0..100. Side effects: none.</remarks>
        public int PlusBlockPierceMinPercent { get; }

        /// <summary>Plus Move duration bonus percent for timed effects and fields.</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int PlusDurationBonusPercent { get; }

        /// <summary>Plus Move instant heal bonus percent.</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int PlusHealBonusPercent { get; }

        /// <summary>Plus Move AoE and range bonus percent.</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int PlusRangeBonusPercent { get; }

        /// <summary>Whether the cast is guaranteed to critically hit (e.g. PLA stealth backstrike).</summary>
        /// <remarks>Pre: none. Post: false on default(CastContext). Side effects: none.</remarks>
        public bool GuaranteedCrit { get; }

        internal CastContext WithGuaranteedCrit(bool guaranteedCrit)
        {
            if (GuaranteedCrit == guaranteedCrit)
            {
                return this;
            }

            PlusMoveTuning plus = IsPlusMove
                ? new PlusMoveTuning(PlusDamageBonusPercent, PlusWeaknessDamageBonusPercent, PlusBlockPierceMinPercent,
                    PlusDurationBonusPercent, PlusHealBonusPercent, 0, PlusRangeBonusPercent)
                : null;
            return new CastContext(Move, MasteryPercent, RangePercentSum, CooldownMs, CastAtMs,
                PowerDeltaPercent, WeaponPowerPermille, AccuracyDelta, CritRatePermille, CritDamagePercent,
                Attack, AttackerLevelPpm, DamageScalePermille, IsGuardAttack, WeaponTrait,
                AilmentBuildupPermille, BuffBonusPercent, IsPlusMove, plus, guaranteedCrit, AilmentDurationPermille,
                ElementDamagePermille);
        }

        internal CastContext WithAccuracyDeltaOffset(int delta)
        {
            if (delta == 0)
            {
                return this;
            }

            PlusMoveTuning plus = IsPlusMove
                ? new PlusMoveTuning(PlusDamageBonusPercent, PlusWeaknessDamageBonusPercent, PlusBlockPierceMinPercent,
                    PlusDurationBonusPercent, PlusHealBonusPercent, 0, PlusRangeBonusPercent)
                : null;
            return new CastContext(Move, MasteryPercent, RangePercentSum, CooldownMs, CastAtMs,
                PowerDeltaPercent, WeaponPowerPermille, AccuracyDelta + delta, CritRatePermille, CritDamagePercent,
                Attack, AttackerLevelPpm, DamageScalePermille, IsGuardAttack, WeaponTrait,
                AilmentBuildupPermille, BuffBonusPercent, IsPlusMove, plus, GuaranteedCrit, AilmentDurationPermille,
                ElementDamagePermille);
        }
    }

    /// <summary>What one move did to one combatant.</summary>
    /// <remarks>Pre: obtained from Combatant.ReceiveHostile / ReceiveSupport (default is an empty report). Post: immutable. Side effects: none.</remarks>
    public readonly struct HitReport
    {
        internal HitReport(HitOutcome outcome, int damage, int healed, int hpBefore, int hpAfter, bool effectApplied)
            : this(outcome, damage, healed, hpBefore, hpAfter, effectApplied, damage)
        {
        }

        internal HitReport(HitOutcome outcome, int damage, int healed, int hpBefore, int hpAfter, bool effectApplied,
            int preBlockDamage, bool critical = false, AilmentActionResult ailmentResult = default)
        {
            Critical = critical;
            PreBlockDamage = preBlockDamage;
            Outcome = outcome;
            Damage = damage;
            Healed = healed;
            HpBefore = hpBefore;
            HpAfter = hpAfter;
            EffectApplied = effectApplied;
            AilmentResult = ailmentResult;
        }

        /// <summary>Ailment trigger or cross-element reaction produced by this hit, if any.</summary>
        /// <remarks>Pre: none. Post: default when no ailment/reaction fired. Side effects: none.</remarks>
        public AilmentActionResult AilmentResult { get; }

        /// <summary>Contact / roll result; Miss must get explicit feedback (combat.md#命中與閃避).</summary>
        /// <remarks>
        /// Pre: none. Post: defined; Invulnerable only when the caller passed invulnerable (a rolling creature).
        /// Side effects: none.
        /// </remarks>
        public HitOutcome Outcome { get; }

        /// <summary>Formula damage (with any taken bonus) before a block reduced it; feeds the stance gauge.</summary>
        /// <remarks>
        /// Pre: none. Post: 0 on NoContact/Invulnerable/Miss; >= Damage whenever a Hit or damaging Graze did not faint the target. Not clamped to HP.
        /// Side effects: none.
        /// </remarks>
        public int PreBlockDamage { get; }

        /// <summary>HP removed by the move's damage.</summary>
        /// <remarks>Pre: none. Post: 0 on NoContact/Invulnerable/Miss; &lt;= HpBefore on Hit and damaging Graze. Side effects: none.</remarks>
        public int Damage { get; }

        /// <summary>HP restored afterwards (move heal or trait heals).</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int Healed { get; }

        /// <summary>HP before the move landed.</summary>
        /// <remarks>Pre: none. Post: >= 1 (fainted combatants are never targets), except 0 on default(HitReport). Side effects: none.</remarks>
        public int HpBefore { get; }

        /// <summary>HP after damage, trait triggers and heals.</summary>
        /// <remarks>Pre: none. Post: == HpBefore − Damage + Healed. Side effects: none.</remarks>
        public int HpAfter { get; }

        /// <summary>Whether the move's timed effect was applied to this combatant.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool EffectApplied { get; }

        /// <summary>Whether the damage was a critical hit (combat.md#暴擊).</summary>
        /// <remarks>Pre: none. Post: false unless Outcome == Hit and the move deals damage. Side effects: none.</remarks>
        public bool Critical { get; }

        /// <summary>Whether this move took the combatant to 0 HP.</summary>
        /// <remarks>Pre: none. Post: true iff HpBefore >= 1 and HpAfter == 0. Side effects: none.</remarks>
        public bool Fainted => HpBefore >= 1 && HpAfter == 0;
    }

    /// <summary>
    /// One creature in combat: HP, move cooldowns, trait/effect book. Resolves casts it makes and moves that land on
    /// it, in a fixed order every peer replays identically.
    /// REQ: docs/design/combat.md#傷害公式, #命中與閃避, #CD, #效果疊加, #被動技觸發.
    /// </summary>
    /// <remarks>
    /// Order (user decisions 2026-11-07):
    ///   cast  — refuse if fainted or cooling down → on_move_used fires (its buffs apply to this cast) → sample
    ///           modifiers → start cooldown at the cast instant.
    ///   hit   — sample target modifiers → roll (only on contact) → damage → on_hp_cross_below / on_hit_taken fire
    ///           (their buffs apply from the next hit, not this one) → heals.
    ///   0 HP  — a fainted combatant fires no trait events and takes no effects, so no trait or move revives it.
    /// Heals from trait events go through the same HP path and are reported back via NotifyHpChanged too, keeping
    /// the "notify after every HP change" contract of <see cref="EffectBook.NotifyHpChanged"/>.
    /// Invariant: 0 &lt;= Hp &lt;= MaxHp.
    /// Pre: constructed via public factory/constructor with valid arguments. Post: maintains instance invariants across member calls. Side effects: mutates instance state only where documented per method.
    /// </remarks>
    public sealed class Combatant
    {
        private const int ElementCount = 10;

        private readonly DerivedStats _stats;
        private readonly EffectRulesConfig _rules;
        private CreatureStats _core;
        private readonly int[] _mastery = new int[ElementCount];
        private readonly int[] _resist = new int[ElementCount];
        private readonly ModifierTotals _totals = new ModifierTotals();
        private readonly AilmentBook _ownAilments;
        private AilmentBook _boundAilments;
        private CombatBalanceTuning _combatBalance = CombatBalanceTuning.Default;
        private int _hpMultiplier = 1;
        private int _coopHpScalePermille = DerivedStats.Permille;
        private int _gearHpPoints;
        private int _gearHpPercent;
        private int _level = 100;
        private int _preOverloadMaxHp;
        private CreatureStats _preOverloadCore;
        private int[] _preOverloadMastery;
        private int[] _preOverloadResist;
        private bool _hasOverloadFormStats;
        private WeaponLoadout _weapons;
        private long _acceptedCasts;
        private readonly bool[] _elementFloor100 = new bool[ElementCount];
        private bool[] _delegatedElementFloor100;

        /// <summary>Creates a combatant at full HP with all moves ready.</summary>
        /// <remarks>
        /// Pre: stats, rules, book non-null; every core stat >= 0 (core is already level-scaled); masteryByElement and
        ///      resistByElement have exactly 10 entries indexed by <see cref="Element"/>; mastery
        ///      0..DamageModel.MaxMasteryPercent; resist −ResistClamp..ResistClamp; 1 &lt;= moveSlots &lt;= MoveCooldowns.MaxSlots.
        /// Post: Hp == MaxHp == stats.MaxHpFromPoints(core.Hp); Core == core; Book == book; every slot ready.
        /// Side effects: copies the element tables; allocates per-combatant buffers (construction only).
        /// </remarks>
        public Combatant(DerivedStats stats, EffectRulesConfig rules, in CreatureStats core,
            IReadOnlyList<int> masteryByElement, IReadOnlyList<int> resistByElement, EffectBook book, int moveSlots)
        {
            Contract.Requires(stats != null && rules != null && book != null, "stats, rules and book must not be null");
            RequireCore(core);
            Contract.Requires(masteryByElement != null && masteryByElement.Count == ElementCount,
                "masteryByElement needs one entry per Element");
            Contract.Requires(resistByElement != null && resistByElement.Count == ElementCount,
                "resistByElement needs one entry per Element");
            for (int i = 0; i < ElementCount; i++)
            {
                Contract.Requires(masteryByElement[i] >= 0 && masteryByElement[i] <= DamageModel.MaxMasteryPercent,
                    "mastery must be 0..MaxMasteryPercent");
                Contract.Requires(resistByElement[i] >= -DamageModel.ResistClamp && resistByElement[i] <= DamageModel.ResistClamp,
                    "resist must be -ResistClamp..ResistClamp");
                _mastery[i] = masteryByElement[i];
                _resist[i] = resistByElement[i];
            }

            _stats = stats;
            _rules = rules;
            _core = core;
            Book = book;
            _ownAilments = new AilmentBook();
            SoloMaxHp = stats.MaxHpFromPoints(core.Hp);
            MaxHp = SoloMaxHp;
            Hp = MaxHp;
            Cooldowns = new MoveCooldowns(moveSlots);
            OverloadGauge = new OverloadGauge(OverloadGaugeTuning.Default.Max, OverloadGaugeTuning.Default.SegmentCost);
        }

        /// <summary>Z-A overload gauge used to empower moves into Plus Moves.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public OverloadGauge OverloadGauge { get; private set; }

        internal void ConfigureOverloadGauge(OverloadGaugeTuning tuning)
        {
            Contract.Requires(tuning != null, "tuning must be non-null");
            OverloadGauge = new OverloadGauge(tuning.Max, tuning.SegmentCost);
        }

        /// <summary>Active combat balance tuning for HP floor, speed-to-crit, Burn attack penalty, and elemental damage scale.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public CombatBalanceTuning CombatBalance => _combatBalance;

        /// <summary>Applies a <see cref="CombatBalanceTuning"/> set to this combatant and its own ailment book, re-deriving MaxHp.</summary>
        /// <remarks>
        /// Pre: tuning != null.
        /// Post: CombatBalance == tuning; own Ailments.Tuning == tuning; MaxHp re-derived with current Level and HpBaseFlat;
        ///       Hp preserves damage taken when MaxHp grows or clamps to MaxHp when MaxHp shrinks.
        /// Side effects: mutates CombatBalance, own AilmentBook tuning, MaxHp, and Hp.
        /// </remarks>
        public void ConfigureCombatBalance(CombatBalanceTuning tuning)
        {
            Contract.Requires(tuning != null, "tuning must not be null");
            _combatBalance = tuning;
            _ownAilments.ConfigureCombatBalance(tuning);
            int oldMax = MaxHp;
            int newMax = DeriveMaxHp(_core.Hp);
            MaxHp = newMax;
            if (newMax >= oldMax)
            {
                Hp += newMax - oldMax;
            }
            else if (Hp > newMax)
            {
                Hp = newMax;
            }
        }

        /// <summary>This combatant's elemental status ailment gauges and active windows (follows the bound creature when synced).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public AilmentBook Ailments => _boundAilments ?? _ownAilments;

        /// <summary>Binds this combatant's <see cref="Ailments"/> view to <paramref name="source"/> (null restores own).</summary>
        /// <remarks>Pre: source != _ownAilments. Post: Ailments returns source ?? _ownAilments. Side effects: stores reference.</remarks>
        internal void BindAilments(AilmentBook source)
        {
            Contract.Requires(source != _ownAilments, "cannot bind Ailments to own book");
            _boundAilments = source;
        }

        /// <summary>Max HP from the HP stat (× the boss multiplier and co-op player-count scaling).</summary>
        /// <remarks>Pre: none. Post: >= 1. Side effects: none.</remarks>
        public int MaxHp { get; private set; }

        /// <summary>Solo Max HP before co-op player-count scaling is applied (used as stagger/boss baseline).</summary>
        /// <remarks>Pre: none. Post: >= 1. Side effects: none.</remarks>
        public int SoloMaxHp { get; private set; }

        /// <summary>Individual level whose <see cref="LevelCurve"/> scale multiplies this combatant's outgoing base damage.</summary>
        /// <remarks>
        /// Pre: set 1..100 by whoever applied AtLevel to the core; default 100 (scale 1.0) keeps level-less callers unchanged.
        /// Post: read by BeginCast (frozen into the CastContext). Side effects: none.
        /// </remarks>
        public int Level
        {
            get => _level;
            // Public: Net.ArenaMatch builds its own combatants and must apply the same level scale (e74d918).
            set
            {
                Contract.Requires(value >= 1 && value <= 100, "level must be 1..100");
                _level = value;
            }
        }

        /// <summary>Current (level-scaled; overload form while overloaded) six core stats.</summary>
        /// <remarks>Pre: none. Post: every value >= 0. Side effects: none.</remarks>
        public CreatureStats Core => _core;

        private static void RequireCore(in CreatureStats core)
        {
            Contract.Requires(core.Hp >= 0 && core.Speed >= 0 && core.YinAtk >= 0 && core.YangAtk >= 0 && core.YinDef >= 0
                && core.YangDef >= 0, "stats must be nonnegative");
        }

        /// <summary>
        /// Re-derives the stat-driven values after a level-up between battles (Q-C31, 2026-11-09: growth applies when
        /// the battle ends). The damage already taken is kept: Hp rises by exactly the MaxHp increase.
        /// </summary>
        /// <remarks>
        /// Pre: !IsFainted (a fainted creature earns no XP); every core stat >= 0; MaxHpFromPoints(core.Hp) × HP multiplier
        ///      >= MaxHp (levels never go down, and level scaling is monotone).
        /// Post: MaxHp == stats.MaxHpFromPoints(core.Hp) × the multiplier set by <see cref="MultiplyMaxHp"/> (1 if never set);
        ///       Hp == old Hp + (new MaxHp − old MaxHp); Core == core from the next query; cooldowns, effects and
        ///       mastery/resist unchanged.
        /// Side effects: mutates this combatant.
        /// </remarks>
        private int DeriveSoloMaxHp(int hpPoints)
        {
            int rawHp = _combatBalance.HpBaseFlat > 0
                ? _stats.MaxHpFromPoints(hpPoints + _gearHpPoints, _combatBalance.HpBaseFlat, LevelCurve.Ppm(_level))
                : _stats.MaxHpFromPoints(hpPoints + _gearHpPoints);
            long baseHp = (long)rawHp * _hpMultiplier;
            long scaled = baseHp * (100L + _gearHpPercent) / 100L;
            if (scaled < 1)
            {
                return 1;
            }

            return scaled > int.MaxValue ? int.MaxValue : (int)scaled;
        }

        private int DeriveMaxHp(int hpPoints)
        {
            int soloMax = DeriveSoloMaxHp(hpPoints);
            SoloMaxHp = soloMax;
            long effectiveSolo = soloMax;
            if (IsOverloaded && !_hasOverloadFormStats)
            {
                int bonus = soloMax / 4;
                if (bonus < 1)
                {
                    bonus = 1;
                }
                effectiveSolo += bonus;
            }

            if (_coopHpScalePermille == DerivedStats.Permille)
            {
                return effectiveSolo > int.MaxValue ? int.MaxValue : (int)effectiveSolo;
            }

            long scaled = (effectiveSolo * _coopHpScalePermille + 500L) / DerivedStats.Permille;
            if (scaled < 1L)
            {
                return 1;
            }

            return scaled > int.MaxValue ? int.MaxValue : (int)scaled;
        }

        /// <summary>Applies co-op MaxHP scaling permille (GD-10) while preserving the unit's current HP ratio.</summary>
        /// <remarks>
        /// Pre: permille in 1000..10000.
        /// Post: SoloMaxHp unchanged; MaxHp == round(SoloMaxHp * permille / 1000); Hp keeps prior ratio (0 stays 0; living stays &gt;= 1).
        /// Side effects: mutates _coopHpScalePermille, MaxHp, and Hp.
        /// </remarks>
        internal void ApplyCoopHpScalePermille(int permille)
        {
            Contract.Requires(permille >= DerivedStats.Permille && permille <= 10000, "coop HP permille must be 1000..10000");
            if (_coopHpScalePermille == permille)
            {
                return;
            }

            int oldMax = MaxHp;
            int oldHp = Hp;
            _coopHpScalePermille = permille;
            int newMax = DeriveMaxHp(_core.Hp);
            MaxHp = newMax;
            if (oldHp <= 0)
            {
                Hp = 0;
            }
            else if (oldHp >= oldMax)
            {
                Hp = newMax;
            }
            else
            {
                long scaledHp = ((long)oldHp * newMax + oldMax / 2L) / oldMax;
                Hp = (int)System.Math.Clamp(scaledHp, 1L, newMax);
            }
        }

        internal void Rescale(in CreatureStats core)
        {
            Contract.Requires(!IsFainted, "a fainted combatant cannot level up");
            RequireCore(core);
            int maxHp = DeriveMaxHp(core.Hp);
            Contract.Requires(maxHp >= MaxHp, "a level-up never lowers MaxHp");
            Hp += maxHp - MaxHp;
            MaxHp = maxHp;
            _core = core;
        }

        /// <summary>Multiplies MaxHp for this combatant's whole life (boss fights: HP ×3, Q-C48) and refills HP.</summary>
        /// <remarks>
        /// Pre: called once, right after construction (Hp == MaxHp, never multiplied before); 1 &lt;= multiplier;
        ///      MaxHp × multiplier fits Int32.
        /// Post: MaxHp == old MaxHp × multiplier; Hp == MaxHp; later <see cref="Rescale"/> calls keep the multiplier.
        /// Side effects: mutates this combatant.
        /// </remarks>
        internal void MultiplyMaxHp(int multiplier)
        {
            Contract.Requires(multiplier >= 1, "multiplier must be >= 1");
            Contract.Requires(_hpMultiplier == 1 && Hp == MaxHp, "multiply MaxHp once, before any damage");
            Contract.Requires((long)MaxHp * multiplier <= int.MaxValue, "MaxHp would exceed Int32");
            _hpMultiplier = multiplier;
            SoloMaxHp = MaxHp * multiplier;
            MaxHp = DeriveMaxHp(_core.Hp);
            Hp = MaxHp;
        }

        /// <summary>Lowers starting HP of an injured wild unit (planet-world.md#自然生物); MaxHp is unchanged.</summary>
        /// <remarks>
        /// Pre: called right after construction/MultiplyMaxHp, before any damage (Hp == MaxHp); 1 &lt;= hpPermille &lt;= 1000.
        /// Post: Hp == max(1, MaxHp × hpPermille / 1000) (floor); MaxHp unchanged.
        /// Side effects: mutates Hp. No Book notification: nothing has observed this combatant's HP yet.
        /// </remarks>
        internal void StartInjured(int hpPermille)
        {
            Contract.Requires(hpPermille >= 1 && hpPermille <= 1000, "hpPermille must be 1..1000");
            Contract.Requires(Hp == MaxHp, "set starting HP before any damage");
            long hp = (long)MaxHp * hpPermille / 1000;
            Hp = hp < 1 ? 1 : (int)hp;
        }

        /// <summary>Current HP.</summary>
        /// <remarks>Pre: none. Post: 0..MaxHp. Side effects: none.</remarks>
        public int Hp { get; private set; }

        /// <summary>Whether HP is 0.</summary>
        /// <remarks>Pre: none. Post: true iff Hp == 0. Side effects: none.</remarks>
        public bool IsFainted => Hp == 0;

        /// <summary>Effective resist (base or overload form plus active effects) to <paramref name="element"/> at <paramref name="nowMs"/>.</summary>
        /// <remarks>
        /// Pre: element is one of the 10 elements; nowMs &gt;= 0.
        /// Post: −ResistClamp..ResistClamp; equals the resist a hostile hit of that element would use at nowMs.
        /// Side effects: refreshes the internal modifier scratch only; HP, cooldowns, effects and RNG unchanged.
        /// </remarks>
        public int EffectiveResistPercent(Element element, long nowMs)
        {
            Contract.Requires((int)element >= 0 && (int)element < ElementCount, "element out of range");
            Contract.Requires(nowMs >= 0, "nowMs must be >= 0");
            Book.Collect(nowMs, Hp, MaxHp, _totals);
            Ailments.CollectModifiers(_totals, nowMs);
            return EffectMath.EffectiveResist(_resist[(int)element], _totals.ResistDelta(element));
        }

        /// <summary>Effective mastery (base or active stance plus active effects) for <paramref name="element"/> at <paramref name="nowMs"/>.</summary>
        /// <remarks>
        /// Pre: element is one of the 10 elements; nowMs &gt;= 0.
        /// Post: 0..MaxMasteryPercent.
        /// Side effects: refreshes internal modifier scratch only.
        /// </remarks>
        public int EffectiveMasteryPercent(Element element, long nowMs)
        {
            Contract.Requires((int)element >= 0 && (int)element < ElementCount, "element out of range");
            Contract.Requires(nowMs >= 0, "nowMs must be >= 0");
            Book.Collect(nowMs, Hp, MaxHp, _totals);
            Ailments.CollectModifiers(_totals, nowMs);
            int m = EffectMath.EffectiveMastery(_mastery[(int)element], _totals.MasteryDelta(element));
            if (HasElementMasteryFloor(element) && m < 100) m = 100;
            return m;
        }

        /// <summary>Whether this combatant is currently in temporary combat overload (Q-C12).</summary>
        /// <remarks>Pre: none. Post: true between BeginOverload and EndOverload. Side effects: none.</remarks>
        public bool IsOverloaded { get; private set; }

        /// <summary>Enters temporary combat overload (+25% MaxHp, minimum +1; Q-C12 fallback when no 4th form exists).</summary>
        /// <remarks>
        /// Pre: !IsFainted &amp;&amp; !IsOverloaded.
        /// Post: IsOverloaded == true; MaxHp increased; Hp increased by the same delta.
        /// Side effects: mutates MaxHp, Hp, IsOverloaded.
        /// </remarks>
        public void BeginOverload()
        {
            Contract.Requires(!IsFainted && !IsOverloaded, "must be alive and not already overloaded");
            _preOverloadMaxHp = MaxHp;
            _hasOverloadFormStats = false;
            IsOverloaded = true;
            int newMax = DeriveMaxHp(_core.Hp);
            int delta = newMax - MaxHp;
            MaxHp = newMax;
            Hp = System.Math.Clamp(Hp + System.Math.Max(1, delta), 1, MaxHp);
        }

        /// <summary>Enters temporary combat overload by switching to the overload form's stats, mastery and resist (Q-C12).</summary>
        /// <remarks>
        /// Pre: !IsFainted &amp;&amp; !IsOverloaded; every core stat >= 0; masteryByElement and resistByElement have 10 valid entries.
        /// Post: IsOverloaded == true; MaxHp == MaxHpFromPoints(core.Hp) * _hpMultiplier; Hp grows by max(0, newMaxHp - oldMaxHp)
        ///       and is clamped to 1..MaxHp; Core/mastery/resist match the overload form.
        /// Side effects: mutates MaxHp, Hp, Core, mastery, resist and IsOverloaded; snapshots pre-overload values.
        /// </remarks>
        internal void BeginOverload(in CreatureStats core, IReadOnlyList<int> masteryByElement, IReadOnlyList<int> resistByElement)
        {
            Contract.Requires(!IsFainted && !IsOverloaded, "must be alive and not already overloaded");
            RequireCore(core);
            Contract.Requires(masteryByElement != null && masteryByElement.Count == ElementCount,
                "masteryByElement needs one entry per Element");
            Contract.Requires(resistByElement != null && resistByElement.Count == ElementCount,
                "resistByElement needs one entry per Element");

            _preOverloadMaxHp = MaxHp;
            _preOverloadCore = _core;
            _preOverloadMastery ??= new int[ElementCount];
            _preOverloadResist ??= new int[ElementCount];
            System.Array.Copy(_mastery, _preOverloadMastery, ElementCount);
            System.Array.Copy(_resist, _preOverloadResist, ElementCount);
            _hasOverloadFormStats = true;

            for (int i = 0; i < ElementCount; i++)
            {
                Contract.Requires(masteryByElement[i] >= 0 && masteryByElement[i] <= DamageModel.MaxMasteryPercent,
                    "mastery must be 0..MaxMasteryPercent");
                Contract.Requires(resistByElement[i] >= -DamageModel.ResistClamp && resistByElement[i] <= DamageModel.ResistClamp,
                    "resist must be -ResistClamp..ResistClamp");
                _mastery[i] = masteryByElement[i];
                _resist[i] = resistByElement[i];
            }

            int newMaxHp = DeriveMaxHp(core.Hp);
            int delta = newMaxHp - MaxHp;
            MaxHp = newMaxHp;
            if (delta > 0)
            {
                Hp += delta;
            }
            else if (Hp > MaxHp)
            {
                Hp = MaxHp;
            }

            _core = core;
            IsOverloaded = true;
        }

        /// <summary>Reverts temporary combat overload when combat ends (Q-C12).</summary>
        /// <remarks>
        /// Pre: none. Post: IsOverloaded == false; MaxHp and any form-switched stats/mastery/resist restored and Hp clamped to MaxHp.
        /// Side effects: mutates MaxHp, Hp, stats, mastery, resist, IsOverloaded when overloaded.
        /// </remarks>
        public void EndOverload()
        {
            if (!IsOverloaded)
            {
                return;
            }

            IsOverloaded = false;
            if (_hasOverloadFormStats)
            {
                _core = _preOverloadCore;
                System.Array.Copy(_preOverloadMastery, _mastery, ElementCount);
                System.Array.Copy(_preOverloadResist, _resist, ElementCount);
                _hasOverloadFormStats = false;
            }

            MaxHp = DeriveMaxHp(_core.Hp);
            if (Hp > MaxHp)
            {
                Hp = MaxHp;
            }
        }

        /// <summary>Revives a fainted combatant with <paramref name="hp"/> (Q-C36).</summary>
        /// <remarks>
        /// Pre: IsFainted; 1 &lt;= hp &lt;= MaxHp; nowMs in CombatTime and >= Book watermark.
        /// Post: !IsFainted; Hp == hp.
        /// Side effects: mutates Hp and Book.
        /// </remarks>
        internal int Revive(int hp, long nowMs)
        {
            Contract.Requires(IsFainted, "must be fainted to revive");
            Contract.Requires(hp >= 1 && hp <= MaxHp, "hp must be in 1..MaxHp");
            Book.RequireTime(nowMs);
            Hp = hp;
            Book.NotifyHpChanged(0, Hp, MaxHp, nowMs, out _);
            return Hp;
        }

        /// <summary>This combatant's trait and timed effects.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public EffectBook Book { get; }

        /// <summary>Whether the equipped weapon loadout allows attacking while blocking (sword + shield).</summary>
        /// <remarks>Pre: none. Post: true iff equipped loadout has shield and single Sword1H weapon. Side effects: none.</remarks>
        internal bool CanAttackWhileBlocking => _weapons.CanAttackWhileBlocking;

        /// <summary>Primary animation weapon group for the equipped loadout (UnarmedFist when unarmed or shield-only).</summary>
        /// <remarks>Pre: none. Post: defined WeaponAnimGroup. Side effects: none.</remarks>
        internal WeaponAnimGroup ActiveWeaponAnimGroup => _weapons.PrimaryAnimGroup;

        /// <summary>Animation group for the next accepted cast (alternates hands when dual-wielding).</summary>
        /// <remarks>Pre: none. Post: defined WeaponAnimGroup. Side effects: none.</remarks>
        internal WeaponAnimGroup NextCastAnimGroup => _weapons.AnimGroupForCast(_acceptedCasts);

        /// <summary>This combatant's move cooldowns.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public MoveCooldowns Cooldowns { get; }

        /// <summary>Tries to cast the move in <paramref name="slot"/>.</summary>
        /// <remarks>
        /// Pre: 0 &lt;= slot &lt; Cooldowns.SlotCount; move from the CastMove constructor; nowMs in CombatTime and >= every
        ///      watermark of Book and Cooldowns.
        /// Post: Fainted iff IsFainted on entry; else OnCooldown iff !Cooldowns.IsReady(slot, nowMs) on entry; on those two nothing
        ///       changes and context is default. Accepted otherwise: on_move_used{move.Element} has fired (heals applied),
        ///       context.MasteryPercent / RangePercentSum reflect modifiers after that, and
        ///       Cooldowns.ReadyAtMs(slot) == nowMs + context.CooldownMs.
        /// Side effects: on Accepted, mutates Book, Hp (trait heal) and Cooldowns.
        /// </remarks>
        public CastResult BeginCast(int slot, in CastMove move, long nowMs, out CastContext context)
        {
            return BeginCast(slot, move, nowMs, WeatherProfiles.Clear, out context);
        }

        /// <summary>Starts casting <paramref name="move"/> in <paramref name="slot"/> under <paramref name="weather"/>.</summary>
        /// <remarks>
        /// Pre: 0 &lt;= slot &lt; Cooldowns.SlotCount; move from the CastMove constructor; nowMs in CombatTime and >= every
        ///      watermark of Book and Cooldowns.
        /// Post: Fainted iff IsFainted on entry; else OnCooldown iff !Cooldowns.IsReady(slot, nowMs) on entry; on those two nothing
        ///       changes; else Accepted, weather elemental CD and power deltas apply, on_move_used fires, context freezes the
        ///       effective mastery, range, power delta and cooldown, and Cooldowns.ReadyAtMs(slot) == nowMs + context.CooldownMs.
        /// Side effects: on Accepted, mutates Book, Hp (trait heal) and Cooldowns.
        /// </remarks>
        public CastResult BeginCast(int slot, in CastMove move, long nowMs, in WeatherProfile weather, out CastContext context)
        {
            return BeginCast(slot, move, nowMs, weather, Cooldowns, out context);
        }

        /// <summary>Starts casting <paramref name="move"/> in <paramref name="slot"/> using <paramref name="cooldownsOverride"/>.</summary>
        /// <remarks>
        /// Pre: cooldownsOverride non-null; damageScalePermille 1..1000; remaining preconditions match <see cref="BeginCast(int, in CastMove, long, in WeatherProfile, out CastContext)"/>.
        /// Post: starts cooldown on cooldownsOverride instead of this.Cooldowns and freezes damageScalePermille/isGuardAttack into context;
        ///       with weaponTraits, the matching hand's trait and its blowgun / banner numbers are frozen into context too.
        /// Side effects: mutates Book, Hp (trait heal) and cooldownsOverride.
        /// </remarks>
        internal CastResult BeginCast(int slot, in CastMove move, long nowMs, in WeatherProfile weather,
            MoveCooldowns cooldownsOverride, out CastContext context,
            int damageScalePermille = 1000, bool isGuardAttack = false, WeaponTraitTuning weaponTraits = null,
            bool deferCooldown = false, bool isPlusMove = false, PlusMoveTuning plusTuning = null, bool guaranteedCrit = false,
            bool isNight = false)
        {
            Contract.Requires(move.Id != null, "move must come from the CastMove constructor");
            Contract.Requires(cooldownsOverride != null, "cooldownsOverride must not be null");
            Contract.Requires(damageScalePermille >= 1 && damageScalePermille <= 1000, "damageScalePermille must be 1..1000");
            // Both checks run before any early return so a refused cast still enforces Pre (ARGON cast review K1).
            bool ready = cooldownsOverride.IsReady(slot, nowMs);
            Book.RequireTime(nowMs);
            context = default;
            if (IsFainted)
            {
                return CastResult.Fainted;
            }

            if (!ready)
            {
                return CastResult.OnCooldown;
            }

            Book.NotifyMoveUsed(move.Element, nowMs, out int healPercent);
            HealPercent(healPercent, nowMs);

            if (move.SelfCostHpPercent > 0 && Hp > 1)
            {
                int cost = EffectMath.HealAmount(MaxHp, move.SelfCostHpPercent);
                int dealt = System.Math.Min(Hp - 1, cost);
                if (dealt > 0)
                {
                    int beforeCost = Hp;
                    Hp -= dealt;
                    Book.NotifyHpChanged(beforeCost, Hp, MaxHp, nowMs, out int costCrossHeal);
                    HealPercent(costCrossHeal, nowMs);
                }
            }

            Book.Collect(nowMs, Hp, MaxHp, _totals);
            Ailments.CollectModifiers(_totals, nowMs);
            long masteryDelta = _totals.MasteryDelta(move.Element);
            int weaponPower = 1000;
            int speed = 1000;
            int weaponAcc = 0;
            int weaponCritRate = 0;
            int weaponCritDmg = 0;
            int weaponCdPct = 0;
            WeaponTrait trait = WeaponTrait.None;
            if (_weapons.HandCount > 0)
            {
                // REQ: crafting.md#武器數值模型 (GD-02 soft synergy) — dual wield alternates hands per accepted cast;
                // base multipliers, grip bonuses, matching-element mastery, affixes, and weapon trait always apply,
                // while matching range/polarity adds resonance damage via PowerPermille.
                WeaponProfile hand = _weapons.Hand(_acceptedCasts);
                _acceptedCasts++;
                if (hand.Element == move.Element)
                {
                    masteryDelta += hand.ElementMastery;
                }

                weaponPower = _weapons.PowerPermille(hand, move.RangeClass, move.DealsDamage, move.Polarity);
                speed = _weapons.SpeedPermille(hand);
                weaponAcc = hand.Affixes.AccuracyDelta;
                weaponCritRate = hand.Affixes.CritRateDelta;
                weaponCritDmg = hand.Affixes.CritDamageDelta;
                weaponCdPct = hand.Affixes.CdPercentDelta;
                trait = weaponTraits != null ? hand.Trait : WeaponTrait.None;
            }

            int mastery = EffectMath.EffectiveMastery(_mastery[(int)move.Element], masteryDelta);
            if (HasElementMasteryFloor(move.Element) && mastery < 100)
            {
                mastery = 100;
            }

            int cd = EffectMath.EffectiveCooldownMs(_stats, move.BaseCooldownMs, _core.Speed,
                _totals.CdPercent(move.Element) + weather.CdDeltaPercent(move.Element) + weaponCdPct, _rules);
            if (speed != 1000)
            {
                long sped = ((long)cd * 1000 + speed - 1) / speed;
                int floor = _stats.Coefficients.CdFloorMs;
                cd = sped < floor ? floor : sped > int.MaxValue ? int.MaxValue : (int)sped;
            }

            if (!deferCooldown)
            {
                cooldownsOverride.Start(slot, nowMs, cd);
            }

            int speedCritPermille = _combatBalance.SpeedCritBonusPermille(_core.Speed);
            int critRatePermille = (int)ClampLong(
                _rules.CritBaseRatePermille + (_totals.CritRateDelta + weaponCritRate) * 10 + speedCritPermille,
                0, DerivedStats.Permille);
            int critDamagePercent = (int)ClampLong(_rules.CritBaseDamagePercent + _totals.CritDamageDelta + weaponCritDmg,
                100, DamageModel.MaxCritDamagePercent);
            long accDelta = _totals.AccuracyDelta + weaponAcc;
            if (move.RangeClass != RangeClass.Melee && Ailments.IsActive(Ailment.Turbulent, nowMs))
            {
                accDelta -= 15;
            }

            int attack = _core.Attack(move.Polarity);
            if (Ailments.IsActive(Ailment.Burn, nowMs))
            {
                attack = System.Math.Max(0, attack - _combatBalance.BurnAttackPenalty);
            }

            PlusMoveTuning resolvedPlus = isPlusMove ? (plusTuning ?? PlusMoveTuning.Default) : null;
            int buildupPermille = trait == WeaponTrait.AilmentBoost
                ? 1000 + weaponTraits.AilmentBuildupBonusPercent * 10
                : 1000;
            long rangePercentSum = _totals.RangePercent;
            if (move.Element == Element.Light && (weather.Kind == WeatherKind.CrystalDust || weather.Exotic == WeatherKind.CrystalDust))
            {
                // REQ: weather.md#晶塵 — Light moves refract through suspended crystal dust (+15% range).
                rangePercentSum += 15;
            }

            if (resolvedPlus != null)
            {
                buildupPermille += resolvedPlus.AilmentBuildupBonusPercent * 10;
                rangePercentSum += resolvedPlus.RangeBonusPercent;
            }

            int ailmentDurationPermille = 1000;
            if (move.HasEffect && move.Effect.Type == EffectType.ApplyAilment)
            {
                (int wBuildup, int wDur) = WeatherAilmentModifiers.Resolve(move.Effect.Ailment, weather, isNight);
                buildupPermille = (int)(((long)buildupPermille * wBuildup + 500) / 1000);
                ailmentDurationPermille = wDur;
            }

            context = new CastContext(move, mastery, rangePercentSum, cd, nowMs,
                weather.PowerDeltaPercent(move.Element), weaponPower,
                ClampInt(accDelta, -1000, 1000),
                critRatePermille, critDamagePercent, attack, LevelCurve.Ppm(Level),
                damageScalePermille, isGuardAttack, trait,
                buildupPermille,
                trait == WeaponTrait.BuffBoost ? weaponTraits.BuffBonusPercent : 0,
                isPlusMove, resolvedPlus, guaranteedCrit, ailmentDurationPermille,
                _combatBalance.ElementDamagePermille(move.Element));

            if (move.SelfEffects != null && move.SelfEffects.Count > 0)
            {
                int selfHeal = 0;
                for (int i = 0; i < move.SelfEffects.Count; i++)
                {
                    EffectSpec se = move.SelfEffects[i];
                    if (se.Type == EffectType.HealPercentMaxHp)
                    {
                        selfHeal += ScalePlusPercent(se.Percent, context.PlusHealBonusPercent, 100);
                    }
                    else if (se.Type == EffectType.ApplyAilment)
                    {
                        Element aElem = AilmentTuning.ElementOf(se.Ailment);
                        int elemResist = EffectMath.EffectiveResist(_resist[(int)aElem], _totals.ResistDelta(aElem));
                        int ailmentResistDelta = (int)ClampLong(_totals.AilmentResistDelta(se.Ailment), -100, 100);
                        Ailments.ApplyBuildup(
                            se.Ailment, se.Buildup, elemResist, ailmentResistDelta,
                            false, false, 1000, 1000,
                            mastery, attack, LevelCurve.Ppm(Level), MaxHp, nowMs);
                    }
                    else
                    {
                        int selfDur = se.Delta >= 0
                            ? ScalePlusDuration(move.SelfEffectDurationMs, context.PlusDurationBonusPercent)
                            : move.SelfEffectDurationMs;
                        Book.Apply(move.Id, i + 1, CastContext.BoostBuff(se, context.BuffBonusPercent), selfDur, nowMs);
                    }
                }

                if (selfHeal > 0)
                {
                    HealPercent(selfHeal, nowMs);
                }
            }

            return CastResult.Accepted;
        }

        private static int ScalePlusPercent(int value, int bonusPercent, int maxClamp)
        {
            if (value <= 0 || bonusPercent <= 0)
            {
                return value;
            }

            long scaled = ((long)value * (100 + bonusPercent) + 50L) / 100L;
            return scaled > maxClamp ? maxClamp : (int)scaled;
        }

        private static int ScalePlusDuration(int durationMs, int bonusPercent)
        {
            if (durationMs <= 0 || bonusPercent <= 0)
            {
                return durationMs;
            }

            long scaled = ((long)durationMs * (100 + bonusPercent) + 50L) / 100L;
            return scaled > EffectBook.MaxDurationMs ? EffectBook.MaxDurationMs : (int)scaled;
        }

        /// <summary>Sets or clears the post-bonus 100% element effectiveness floor for <paramref name="element"/>.</summary>
        /// <remarks>
        /// REQ: docs/design/crafting.md#製造擴充 — accessory elemental affix guarantees >= 100% after all bonuses.
        /// Pre: Book.WatermarkMs == 0; element defined.
        /// Post: casts of element clamp effective mastery to at least 100.
        /// Side effects: mutates element floor flag.
        /// </remarks>
        public void SetElementMasteryFloor(Element element, bool enabled)
        {
            Contract.Requires(Book.WatermarkMs == 0, "element floors must be assigned before simulation time advances");
            Contract.Requires(element >= Element.Metal && element <= Element.Shadow, "undefined Element");
            _elementFloor100[(int)element] = enabled;
        }

        internal void BindElementMasteryFloors(Combatant source)
        {
            _delegatedElementFloor100 = source?._elementFloor100;
        }

        private bool HasElementMasteryFloor(Element element)
        {
            int idx = (int)element;
            return _elementFloor100[idx] || (_delegatedElementFloor100 != null && _delegatedElementFloor100[idx]);
        }

        internal void SetGearHpBonus(int flatPoints, int percent)
        {
            Contract.Requires(flatPoints >= 0 && percent >= 0, "gear HP bonuses must be >= 0");
            Contract.Requires(!IsOverloaded, "cannot change gear HP bonus while overloaded");
            if (_gearHpPoints == flatPoints && _gearHpPercent == percent)
            {
                return;
            }

            _gearHpPoints = flatPoints;
            _gearHpPercent = percent;
            int newMaxHp = DeriveMaxHp(_core.Hp);
            int delta = newMaxHp - MaxHp;
            MaxHp = newMaxHp;
            if (Hp > 0)
            {
                long nextHp = (long)Hp + delta;
                if (nextHp < 1)
                {
                    nextHp = 1;
                }
                else if (nextHp > MaxHp)
                {
                    nextHp = MaxHp;
                }

                Hp = (int)nextHp;
            }
        }

        internal void SetAggregatedMaxHp(int newMaxHp)
        {
            Contract.Requires(newMaxHp >= 1, "newMaxHp must be >= 1");
            if (newMaxHp == MaxHp)
            {
                return;
            }

            Hp = MasterStanceController.ScaleHpProportionally(Hp, MaxHp, newMaxHp);
            MaxHp = newMaxHp;
        }

        internal void SyncHpExternal(int newHp, int newMaxHp)
        {
            Contract.Requires(newMaxHp >= 1, "newMaxHp must be >= 1");
            Contract.Requires(newHp >= 0 && newHp <= newMaxHp, "newHp must be in 0..newMaxHp");
            MaxHp = newMaxHp;
            Hp = newHp;
        }

        internal void SetActiveStanceStats(int level, in CreatureStats core, IReadOnlyList<int> masteryByElement,
            IReadOnlyList<int> resistByElement)
        {
            Contract.Requires(level >= 1 && level <= 100, "level must be 1..100");
            RequireCore(core);
            Contract.Requires(masteryByElement != null && masteryByElement.Count == ElementCount,
                "masteryByElement needs one entry per Element");
            Contract.Requires(resistByElement != null && resistByElement.Count == ElementCount,
                "resistByElement needs one entry per Element");
            _level = level;
            _core = new CreatureStats(core.Hp, core.Speed, core.YangAtk, core.YinAtk, core.YangDef, core.YinDef);
            for (int i = 0; i < ElementCount; i++)
            {
                _mastery[i] = masteryByElement[i];
                _resist[i] = resistByElement[i];
            }
        }

        internal int GetBaseMastery(Element e) => _mastery[(int)e];
        internal int GetBaseResist(Element e) => _resist[(int)e];

        internal void SetWeaponsRuntime(in WeaponLoadout loadout)
        {
            _weapons = loadout;
            _acceptedCasts = 0;
        }

        /// <summary>Replaces the departure weapon loadout; default(WeaponLoadout) is unarmed.</summary>
        /// <remarks>
        /// REQ: docs/design/crafting.md#穿戴與數值.
        /// Pre: Book's simulation watermark is zero (departure only, like equipment effects).
        /// Post: later accepted casts use the loadout's multiplier, speed and element mastery, starting from the first hand;
        ///       HasShield equals loadout.HasShield.
        /// Side effects: replaces weapon state and resets hand alternation.
        /// </remarks>
        public void SetWeapons(in WeaponLoadout loadout)
        {
            Contract.Requires(Book.WatermarkMs == 0, "weapons must be assigned before simulation time advances");
            _weapons = loadout;
            _acceptedCasts = 0;
        }

        // REQ: combat.md#暴擊 — base from balance.json#crit, raised by crit_rate_mod / crit_damage_mod percentage points.
        private int CritRatePermille()
        {
            int speedCritPermille = _combatBalance.SpeedCritBonusPermille(_core.Speed);
            return (int)ClampLong(_rules.CritBaseRatePermille + _totals.CritRateDelta * 10 + speedCritPermille,
                0, DerivedStats.Permille);
        }

        private int CritDamagePercent()
        {
            return (int)ClampLong(_rules.CritBaseDamagePercent + _totals.CritDamageDelta, 100,
                DamageModel.MaxCritDamagePercent);
        }

        private static long ClampLong(long v, long min, long max) => v < min ? min : v > max ? max : v;

        private static int ClampInt(long v, int min, int max) => (int)ClampLong(v, min, max);

        /// <summary>Σ block_reduction_mod (percentage points) active at <paramref name="nowMs"/>.</summary>
        /// <remarks>
        /// REQ: combat.md#格擋 — armor's 格擋減免率 adds to the base / shield block value.
        /// Pre: nowMs in CombatTime and >= Book's watermark. Post: none. Side effects: overwrites the modifier buffer only.
        /// </remarks>
        public long BlockReductionDelta(long nowMs)
        {
            Book.Collect(nowMs, Hp, MaxHp, _totals);
            Ailments.CollectModifiers(_totals, nowMs);
            return _totals.BlockReductionDelta;
        }

        /// <summary>Σ stagger_capacity_mod_percent active at <paramref name="nowMs"/>.</summary>
        /// <remarks>
        /// REQ: combat.md#失衡與擊退 — armor's 失衡值 scales the stagger gauge capacity.
        /// Pre: nowMs in CombatTime and >= Book's watermark. Post: none. Side effects: overwrites the modifier buffer only.
        /// </remarks>
        public long StaggerCapacityPercent(long nowMs)
        {
            Book.Collect(nowMs, Hp, MaxHp, _totals);
            return _totals.StaggerCapacityPercent;
        }

        /// <summary>Whether a shield is held (block uses block.shield_permille).</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool HasShield => _weapons.HasShield;

        /// <summary>Block mechanic of the held shield (combat.md#格擋).</summary>
        /// <remarks>Pre: none. Post: None unless HasShield. Side effects: none.</remarks>
        public ShieldTrait ShieldTrait => _weapons.ShieldTrait;

        /// <summary>Move speed (mm/s) at <paramref name="nowMs"/> after AGI and the active move_speed_mod_percent.</summary>
        /// <remarks>
        /// REQ: combat.md#效果疊加 — modifiers are summed first, then applied once with the [10%, 300%] clamp.
        /// Pre: nowMs in CombatTime and >= Book's watermark.
        /// Post: result >= 0; equals EffectMath.MoveSpeedMmS(stats, agi, Σ move_speed deltas active at nowMs, rules), so it
        ///       equals stats.MoveSpeedMmS(agi) when no modifier is active.
        /// Side effects: overwrites the internal modifier buffer only; no allocation.
        /// </remarks>
        public int MoveSpeedMmS(long nowMs)
        {
            Book.Collect(nowMs, Hp, MaxHp, _totals);
            Ailments.CollectModifiers(_totals, nowMs);
            return EffectMath.MoveSpeedMmS(_stats, _core.Speed, _totals.MoveSpeedPercent, _rules);
        }

        /// <summary>Σ range_mod_percent active at <paramref name="nowMs"/>, as a cast starting now would see it before its own on_move_used.</summary>
        /// <remarks>
        /// REQ: SOL Q-D1-IMPL-01 — AI reach must use the same range modifiers as BeginCast, or a debuffed caster stands
        /// still and fires short forever. Unlike BeginCast this does not fire on_move_used (a preview must not spend
        /// triggers), so a range buff the cast itself would grant is missing; every on_move_used range trait in Data is
        /// positive (2026-11-11), so the preview errs short and the AI steps closer instead of firing out of reach.
        /// Pre: nowMs in CombatTime and >= Book's watermark.
        /// Post: equals the RangePercentSum BeginCast(…, nowMs) would report when the move's on_move_used grants no range.
        /// Side effects: overwrites the internal modifier buffer only; no allocation.
        /// </remarks>
        public long RangePercent(long nowMs)
        {
            Book.Collect(nowMs, Hp, MaxHp, _totals);
            Ailments.CollectModifiers(_totals, nowMs);
            return _totals.RangePercent;
        }

        /// <summary>Resolves an enemy-targeted move (any shape except self/ally) landing on this combatant.</summary>
        /// <remarks>
        /// Call once per (cast or field tick, target), in the host's deterministic target order.
        /// Pre: !IsFainted (callers drop fainted targets before geometry); cast from BeginCast; rng is the host's combat
        ///      stream; nowMs in CombatTime and >= every watermark of Book.
        /// Post: Outcome follows <see cref="HitResolver.Resolve"/> with this combatant's evasion after modifiers sampled
        ///       before the hit. On Hit: Damage = min(HpBefore, DamageModel.Compute(power, cast mastery, effective resist)) for
        ///       damaging moves; then, if still alive, on_hp_cross_below / on_hit_taken fire, the move's timed effect is
        ///       applied (or its heal added), and all heals resolve once. Trait buffs gained here never change this
        ///       hit's damage. On NoContact / Miss: nothing but the roll changes.
        /// Side effects: advances rng by one draw iff geometricContact; mutates Hp and Book on Hit.
        /// </remarks>
        public HitReport ReceiveHostile(in CastContext cast, bool geometricContact, ref Pcg32 rng, long nowMs)
        {
            return ReceiveHostile(cast, geometricContact, ref rng, nowMs, 0);
        }

        /// <summary>As <see cref="ReceiveHostile(in CastContext, bool, ref Pcg32, long)"/>, taking extra damage (stagger).</summary>
        /// <remarks>
        /// REQ: combat.md#失衡與擊退 — a staggered unit takes more damage.
        /// Pre: as the four-argument overload; 0 &lt;= damageTakenBonusPercent &lt;= 1000.
        /// Post: as the four-argument overload, except the formula damage is first scaled by (100 + bonus)/100 rounded
        ///       half up (a nonzero raw stays >= 1; immunity stays 0). Side effects: as the four-argument overload.
        /// </remarks>
        public HitReport ReceiveHostile(in CastContext cast, bool geometricContact, ref Pcg32 rng, long nowMs,
            int damageTakenBonusPercent)
        {
            return ReceiveHostile(cast, geometricContact, ref rng, nowMs, damageTakenBonusPercent, 0, false);
        }

        /// <summary>As the five-argument overload, with a block reduction, roll i-frames, and optional perfect-block flag.</summary>
        /// <remarks>
        /// REQ: combat.md#格擋, #完美閃避, #命中與閃避 (GD-02).
        /// Pre: as the five-argument overload; 0 &lt;= blockPermille &lt;= 1000.
        /// Post: invulnerable with contact → Outcome Invulnerable, no roll drawn, nothing changes.
        ///       Failed evasion roll → Outcome Graze (30% non-crit damage, no MoveHitTaken/effects/ailments; 0 on perfect block).
        ///       Hit with isPerfectBlock → 0 damage and 0 ailment buildup (bypasses Plus Move normal-block pierce).
        ///       Otherwise as the five-argument overload, except the bonus-scaled damage (PreBlockDamage) is scaled by
        ///       (1000 − blockPermille)/1000 rounded half up; a nonzero value stays >= 1 unless blockPermille == 1000.
        /// Side effects: as the five-argument overload; no rng draw when invulnerable; no crit/effect draw on Graze.
        /// </remarks>
        public HitReport ReceiveHostile(in CastContext cast, bool geometricContact, ref Pcg32 rng, long nowMs,
            int damageTakenBonusPercent, int blockPermille, bool invulnerable, bool airborne = false,
            bool isPerfectBlock = false)
        {
            Contract.Requires(!IsFainted, "a fainted combatant is not a target");
            Contract.Requires(blockPermille >= 0 && blockPermille <= 1000, "blockPermille must be 0..1000");
            Contract.Requires(damageTakenBonusPercent >= 0 && damageTakenBonusPercent <= 1000,
                "damageTakenBonusPercent must be 0..1000");
            CastMove move = cast.Move;
            Contract.Requires(move.Id != null, "cast must come from BeginCast");
            int hpBefore = Hp;

            Book.Collect(nowMs, Hp, MaxHp, _totals);
            Ailments.CollectModifiers(_totals, nowMs);
            int evasion = EffectMath.EvasionPermille(_stats, _stats.Coefficients.SharedBaseStat, _totals.EvasionPercent,
                _rules);
            int chance = _stats.HitChancePermille(cast.EffectiveAccuracyPercent, evasion);
            HitOutcome outcome = HitResolver.Resolve(geometricContact, invulnerable, chance, ref rng);
            if (outcome == HitOutcome.NoContact || outcome == HitOutcome.Invulnerable || outcome == HitOutcome.Miss)
            {
                return new HitReport(outcome, 0, 0, hpBefore, hpBefore, false);
            }

            if (outcome == HitOutcome.Graze)
            {
                if (!move.DealsDamage)
                {
                    return new HitReport(HitOutcome.Graze, 0, 0, hpBefore, hpBefore, false);
                }

                int grazeResist = EffectMath.EffectiveResist(_resist[(int)move.Element], _totals.ResistDelta(move.Element));
                int grazeRaw = DamageModel.Compute(cast.EffectivePower, cast.MasteryPercent, grazeResist,
                    cast.Attack, _core.Defence(move.Polarity), cast.AttackerLevelPpm);
                if (cast.IsPlusMove && grazeRaw > 0)
                {
                    int plusBonus = grazeResist < DamageModel.NeutralStat
                        ? cast.PlusWeaknessDamageBonusPercent
                        : cast.PlusDamageBonusPercent;
                    if (plusBonus > 0)
                    {
                        grazeRaw = (int)System.Math.Min(int.MaxValue, ((long)grazeRaw * (100 + plusBonus) + 50) / 100);
                    }
                }

                grazeRaw = CastContext.ScaleDamage(grazeRaw, cast.DamageScalePermille);
                if (damageTakenBonusPercent > 0)
                {
                    grazeRaw = (int)System.Math.Min(int.MaxValue, ((long)grazeRaw * (100 + damageTakenBonusPercent) + 50) / 100);
                }

                grazeRaw = CastContext.ScaleDamage(grazeRaw, _stats.Coefficients.GrazeDamagePermille);
                int grazePreBlock = grazeRaw;
                if (isPerfectBlock)
                {
                    grazeRaw = 0;
                }
                else if (blockPermille > 0)
                {
                    int effBlock = blockPermille;
                    if (cast.IsPlusMove && cast.PlusBlockPierceMinPercent > 0)
                    {
                        int maxBlock = System.Math.Max(0, 1000 - cast.PlusBlockPierceMinPercent * 10);
                        effBlock = System.Math.Min(effBlock, maxBlock);
                    }

                    long kept = ((long)grazeRaw * (1000 - effBlock) + 500) / 1000;
                    grazeRaw = (int)(grazeRaw > 0 && kept == 0 && effBlock < 1000 ? 1 : kept);
                }

                int grazeDamage = grazeRaw > Hp ? Hp : grazeRaw;
                Hp -= grazeDamage;
                if (Hp == 0)
                {
                    return new HitReport(HitOutcome.Graze, grazeDamage, 0, hpBefore, 0, false, grazePreBlock, false);
                }

                Book.NotifyHpChanged(hpBefore, Hp, MaxHp, nowMs, out int grazeCrossHeal);
                int grazeHpBeforeHeal = Hp;
                HealPercent(grazeCrossHeal, nowMs);
                return new HitReport(HitOutcome.Graze, grazeDamage, Hp - grazeHpBeforeHeal, hpBefore, Hp, false,
                    grazePreBlock, false);
            }

            int damage = 0;
            int preBlock = 0;
            bool critical = false;
            if (move.DealsDamage)
            {
                int resist = EffectMath.EffectiveResist(_resist[(int)move.Element], _totals.ResistDelta(move.Element));
                int raw = DamageModel.Compute(cast.EffectivePower, cast.MasteryPercent, resist,
                    cast.Attack, _core.Defence(move.Polarity), cast.AttackerLevelPpm);
                if (cast.IsPlusMove && raw > 0)
                {
                    int plusBonus = resist < DamageModel.NeutralStat
                        ? cast.PlusWeaknessDamageBonusPercent
                        : cast.PlusDamageBonusPercent;
                    if (plusBonus > 0)
                    {
                        raw = (int)System.Math.Min(int.MaxValue, ((long)raw * (100 + plusBonus) + 50) / 100);
                    }
                }

                raw = CastContext.ScaleDamage(raw, cast.DamageScalePermille);
                int effCritRate = cast.CritRatePermille;
                int effCritDamage = cast.CritDamagePercent;
                if (Ailments.IsActive(Ailment.Dazzle, nowMs))
                {
                    effCritRate = System.Math.Min(DerivedStats.Permille, effCritRate + 150);
                    effCritDamage = System.Math.Min(DamageModel.MaxCritDamagePercent, effCritDamage + 20);
                }

                critical = cast.GuaranteedCrit || HitResolver.RollCrit(effCritRate, ref rng);
                if (critical)
                {
                    raw = DamageModel.ApplyCrit(raw, effCritDamage);
                }
                if (damageTakenBonusPercent > 0)
                {
                    raw = (int)System.Math.Min(int.MaxValue, ((long)raw * (100 + damageTakenBonusPercent) + 50) / 100);
                }

                preBlock = raw;
                if (isPerfectBlock)
                {
                    // REQ: docs/design/combat.md#格擋 (GD-02) — perfect block fully negates damage (even against Plus Moves).
                    raw = 0;
                }
                else if (blockPermille > 0)
                {
                    int effBlock = blockPermille;
                    if (cast.IsPlusMove && cast.PlusBlockPierceMinPercent > 0)
                    {
                        int maxBlock = System.Math.Max(0, 1000 - cast.PlusBlockPierceMinPercent * 10);
                        effBlock = System.Math.Min(effBlock, maxBlock);
                    }

                    long kept = ((long)raw * (1000 - effBlock) + 500) / 1000;
                    raw = (int)(raw > 0 && kept == 0 && effBlock < 1000 ? 1 : kept);
                }

                damage = raw > Hp ? Hp : raw;
                Hp -= damage;
                if (Hp == 0)
                {
                    // Q-C18 spirit (user decision 2026-11-07): nothing may fire on a fainted unit, so no heal revives it.
                    return new HitReport(outcome, damage, 0, hpBefore, 0, false, preBlock, critical);
                }
            }

            int hpAfterDamage = Hp;
            Book.NotifyHpChanged(hpBefore, hpAfterDamage, MaxHp, nowMs, out int crossHeal);
            Book.NotifyHitTaken(move.Element, nowMs, out int hitHeal);

            bool applied = false;
            int moveHeal = 0;
            AilmentActionResult ailmentResult = default;
            bool rollEffect = move.HasEffect && HitResolver.RollEffectChance(
                move.EffectChancePercent > 0 ? move.EffectChancePercent : 100, ref rng);
            if (rollEffect && move.Effect.Type == EffectType.HealPercentMaxHp)
            {
                // combat.md#主動技效果: the target is whoever the shape hits, so a heal on an enemy shape heals that enemy.
                moveHeal = ScalePlusPercent(move.Effect.Percent, cast.PlusHealBonusPercent, 100);
            }
            else if (rollEffect && move.Effect.Type == EffectType.ApplyAilment)
            {
                Ailment ailment = move.Effect.Ailment;
                Element aElem = AilmentTuning.ElementOf(ailment);
                int elemResist = EffectMath.EffectiveResist(_resist[(int)aElem], _totals.ResistDelta(aElem));
                int ailmentResistDelta = (int)ClampLong(_totals.AilmentResistDelta(ailment), -100, 100);
                ailmentResult = Ailments.ApplyBuildup(
                    ailment, move.Effect.Buildup, elemResist, ailmentResistDelta,
                    blockPermille > 0, isPerfectBlock, cast.AilmentBuildupPermille, cast.AilmentDurationPermille,
                    cast.MasteryPercent, cast.Attack, cast.AttackerLevelPpm, MaxHp, nowMs);
                applied = ailmentResult.Triggered;
            }
            else if (rollEffect && !isPerfectBlock)
            {
                int durMs = ScalePlusDuration(move.EffectDurationMs, cast.PlusDurationBonusPercent);
                Book.Apply(move.Id, 0, move.Effect, durMs, nowMs);
                applied = true;
            }

            // A hit reaction also goes into the report, but its damage is already applied below.
            int buildupDamage = ailmentResult.BonusDamage;
            if (move.DealsDamage && Hp > 0)
            {
                int hitElemResist = EffectMath.EffectiveResist(_resist[(int)move.Element], _totals.ResistDelta(move.Element));
                if (!isPerfectBlock && move.Element == Element.Earth && blockPermille < 1000 &&
                    (!move.HasEffect || move.Effect.Type != EffectType.ApplyAilment))
                {
                    int resistDelta = (int)ClampLong(_totals.AilmentResistDelta(Ailment.Weighted), -100, 100);
                    ailmentResult = Ailments.ApplyBuildup(Ailment.Weighted, 35, hitElemResist, resistDelta,
                        blockPermille > 0, false, cast.AilmentBuildupPermille, cast.AilmentDurationPermille,
                        cast.MasteryPercent, cast.Attack, cast.AttackerLevelPpm, MaxHp, nowMs);
                    applied |= ailmentResult.Triggered;
                }

                AilmentActionResult hitReaction = Ailments.OnElementalHit(
                    move.Element, hitElemResist, MaxHp, cast.MasteryPercent, cast.Attack, cast.AttackerLevelPpm, nowMs, airborne);
                if (hitReaction.Reaction != AilmentReactionKind.None)
                {
                    if (ailmentResult.Reaction == AilmentReactionKind.None)
                    {
                        ailmentResult = new AilmentActionResult(ailmentResult.Triggered, ailmentResult.TriggeredAilment,
                            hitReaction.Reaction, hitReaction.BonusDamage, hitReaction.StaggerDamage,
                            ailmentResult.SpreadTriggered, hitReaction.BonusElement, hitReaction.BonusPolarity);
                    }
                    if (hitReaction.BonusDamage > 0)
                    {
                        int extra = ApplyDirectDamage(hitReaction.BonusDamage, nowMs);
                        damage += extra;
                        if (Hp == 0)
                        {
                            return new HitReport(outcome, damage, 0, hpBefore, 0, applied, preBlock, critical, ailmentResult);
                        }
                    }
                }
            }

            if (buildupDamage > 0 && Hp > 0)
            {
                int extra = ApplyDirectDamage(buildupDamage, nowMs);
                damage += extra;
                if (Hp == 0)
                {
                    return new HitReport(outcome, damage, 0, hpBefore, 0, applied, preBlock, critical, ailmentResult);
                }
            }

            int hpBeforeHeal = Hp;
            HealPercent(crossHeal + hitHeal + moveHeal, nowMs);
            return new HitReport(outcome, damage, Hp - hpBeforeHeal, hpBefore, Hp, applied, preBlock, critical, ailmentResult);
        }

        /// <summary>Resolves a self/ally move landing on this combatant: no roll (user decision 2026-11-07).</summary>
        /// <remarks>
        /// Damage/both on self/ally is a cost (user decision 2026-11-07, ARGON cast review K3): it hurts the receiver with
        /// the caster's frozen mastery and the receiver's resist, may faint it, and is not a hostile hit.
        /// Pre: !IsFainted; cast from BeginCast; nowMs in CombatTime and >= every watermark of Book.
        /// Post: Outcome == Hit. Damage = min(HpBefore, DamageModel.Compute(power, cast mastery, effective resist)) when the
        ///       move deals damage, else 0; if that faints the receiver nothing else happens. Otherwise on_hp_cross_below
        ///       may fire (it is an HP change), the move's timed effect is applied or its heal added, and heals resolve
        ///       once. on_hit_taken never fires — that trigger means a hostile hit.
        /// Side effects: mutates Hp and Book. Does not touch any rng.
        /// </remarks>
        public HitReport ReceiveSupport(in CastContext cast, long nowMs)
        {
            Contract.Requires(!IsFainted, "a fainted combatant cannot be supported (no revive)");
            CastMove move = cast.Move;
            Contract.Requires(move.Id != null, "cast must come from BeginCast");
            Book.RequireTime(nowMs);
            int hpBefore = Hp;
            int damage = 0;
            int crossHeal = 0;
            if (move.DealsDamage)
            {
                Book.Collect(nowMs, Hp, MaxHp, _totals);
                int resist = EffectMath.EffectiveResist(_resist[(int)move.Element], _totals.ResistDelta(move.Element));
                int raw = DamageModel.Compute(move.Power, cast.MasteryPercent, resist,
                    cast.Attack, _core.Defence(move.Polarity), cast.AttackerLevelPpm);
                damage = raw > Hp ? Hp : raw;
                Hp -= damage;
                if (Hp == 0)
                {
                    return new HitReport(HitOutcome.Hit, damage, 0, hpBefore, 0, false);
                }

                Book.NotifyHpChanged(hpBefore, Hp, MaxHp, nowMs, out crossHeal);
            }

            int hpAfterDamage = Hp;
            bool applied = false;
            int moveHeal = 0;
            if (move.HasEffect && move.Effect.IsInstant)
            {
                moveHeal = ScalePlusPercent(move.Effect.Percent, cast.PlusHealBonusPercent, 100);
            }
            else if (move.HasEffect)
            {
                int durMs = ScalePlusDuration(move.EffectDurationMs, cast.PlusDurationBonusPercent);
                Book.Apply(move.Id, 0, CastContext.BoostBuff(move.Effect, cast.BuffBonusPercent), durMs, nowMs);
                applied = true;
            }

            HealPercent(crossHeal + moveHeal, nowMs);
            return new HitReport(HitOutcome.Hit, damage, Hp - hpAfterDamage, hpBefore, Hp, applied);
        }

        /// <summary>Takes a perfect block's counter-damage from the move this combatant cast (combat.md#格擋, Q-C59).</summary>
        /// <remarks>
        /// Not a hostile hit: no roll, no on_hit_taken, no timed effect (like a cost, ReceiveSupport).
        /// Pre: !IsFainted; cast is one this combatant began (BeginCast); 0 &lt;= percent &lt;= 1000; nowMs in CombatTime and
        ///      >= every watermark of Book.
        /// Post: returns damage dealt = min(HpBefore, round_half_up(DamageModel.Compute(power, cast mastery, this
        ///       combatant's effective resist) × percent / 100)), at least 1 when that formula damage and percent are
        ///       nonzero; 0 for non-damaging moves. If still alive, on_hp_cross_below may fire and its heal resolves.
        /// Side effects: mutates Hp and Book. Does not touch any rng.
        /// </remarks>
        public int ReceiveReflect(in CastContext cast, int percent, long nowMs)
        {
            Contract.Requires(!IsFainted, "a fainted combatant takes no counter-damage");
            Contract.Requires(percent >= 0 && percent <= 1000, "percent must be 0..1000");
            CastMove move = cast.Move;
            Contract.Requires(move.Id != null, "cast must come from BeginCast");
            Book.RequireTime(nowMs);
            if (!move.DealsDamage || percent == 0)
            {
                return 0;
            }

            Book.Collect(nowMs, Hp, MaxHp, _totals);
            int resist = EffectMath.EffectiveResist(_resist[(int)move.Element], _totals.ResistDelta(move.Element));
            // combat.md#傷害公式: the reflected move turns back on its caster, so its own defence applies (like its resist).
            int raw = DamageModel.Compute(cast.EffectivePower, cast.MasteryPercent, resist,
                cast.Attack, _core.Defence(move.Polarity), cast.AttackerLevelPpm);
            raw = CastContext.ScaleDamage(raw, cast.DamageScalePermille);
            long scaled = ((long)raw * percent + 50) / 100;
            int amount = (int)System.Math.Min(int.MaxValue, raw > 0 && scaled == 0 ? 1 : scaled);
            int hpBefore = Hp;
            int damage = amount > Hp ? Hp : amount;
            Hp -= damage;
            if (Hp > 0)
            {
                Book.NotifyHpChanged(hpBefore, Hp, MaxHp, nowMs, out int crossHeal);
                HealPercent(crossHeal, nowMs);
            }

            return damage;
        }

        /// <summary>Applies host-authoritative damage directly without elemental resistance gating (e.g. co-op boss sync).</summary>
        /// <remarks>
        /// Pre: !IsFainted; amount &gt;= 0; nowMs at or after the effect book's clock.
        /// Post: Hp decreases by min(amount, Hp); if still alive, on_hp_cross_below may fire and its heal resolves. Returns HP removed.
        /// Side effects: mutates Hp and Book. Does not touch any rng.
        /// </remarks>
        public int ApplyAuthoritativeDamage(int amount, long nowMs)
        {
            Contract.Requires(!IsFainted, "a fainted combatant takes no authoritative damage");
            Contract.Requires(amount >= 0, "amount must be >= 0");
            Book.RequireTime(nowMs);
            if (amount == 0)
            {
                return 0;
            }

            int hpBefore = Hp;
            int damage = amount > Hp ? Hp : amount;
            Hp -= damage;
            if (Hp > 0)
            {
                Book.NotifyHpChanged(hpBefore, Hp, MaxHp, nowMs, out int crossHeal);
                HealPercent(crossHeal, nowMs);
            }

            return damage;
        }

        /// <summary>Takes environmental damage (lightning, fire, lava): a share of max HP, reduced by elemental resistance.</summary>
        /// <remarks>
        /// Pre: !IsFainted; 0 &lt;= permilleOfMaxHp &lt;= 1000; element defined; nowMs at or after the effect book's clock.
        /// Post: amount = MaxHp × permille / 1000 × (100 − effective resist) / 100, rounded, at least 1 when both factors
        ///       are nonzero; 0 when the effective resist is ≥ 100 (immune). Hp decreases by min(amount, Hp); if still
        ///       alive, on_hp_cross_below may fire and its heal resolves. Returns the HP removed.
        /// Side effects: mutates Hp and Book. Does not touch any rng.
        /// </remarks>
        public int ReceiveEnvironmentDamage(Element element, int permilleOfMaxHp, long nowMs)
        {
            Contract.Requires(!IsFainted, "a fainted combatant takes no environmental damage");
            Contract.Requires(permilleOfMaxHp >= 0 && permilleOfMaxHp <= 1000, "permilleOfMaxHp must be 0..1000");
            Contract.Requires((int)element >= 0 && (int)element < ElementCount, "element out of range");
            Book.RequireTime(nowMs);
            Book.Collect(nowMs, Hp, MaxHp, _totals);
            int resist = EffectMath.EffectiveResist(_resist[(int)element], _totals.ResistDelta(element));
            if (resist >= 100 || permilleOfMaxHp == 0)
            {
                return 0;
            }

            long scaled = ((long)MaxHp * permilleOfMaxHp * (100 - resist) + 50_000) / 100_000;
            int amount = (int)System.Math.Min(int.MaxValue, scaled == 0 ? 1 : scaled);
            int hpBefore = Hp;
            int damage = amount > Hp ? Hp : amount;
            Hp -= damage;
            if (Hp > 0)
            {
                Book.NotifyHpChanged(hpBefore, Hp, MaxHp, nowMs, out int crossHeal);
                HealPercent(crossHeal, nowMs);
            }

            return damage;
        }

        /// <summary>The creature entered the field: fires on_summon, and on_ally_swap too when it came in by a switch.</summary>
        /// <remarks>
        /// REQ: combat.md#被動技觸發 (every entry is a summon; on_ally_swap = the creature swapped in). Routing the trait heal
        /// through here is the only way it reaches Hp (ARGON cast review K2).
        /// Pre: !IsFainted (a fainted creature cannot enter); nowMs in CombatTime and >= every watermark of Book.
        /// Post: returns HP restored (>= 0); Hp == previous Hp + result &lt;= MaxHp.
        /// Side effects: mutates Book (trait windows) and Hp (trait heals, resolved once for both triggers).
        /// </remarks>
        public int EnterField(bool bySwap, long nowMs)
        {
            Contract.Requires(!IsFainted, "a fainted combatant cannot enter the field");
            int hpBefore = Hp;
            Book.NotifySummoned(nowMs, out int summonHeal);
            int swapHeal = 0;
            if (bySwap)
            {
                Book.NotifySwappedIn(nowMs, out swapHeal);
            }

            HealPercent(summonHeal + swapHeal, nowMs);
            return Hp - hpBefore;
        }

        /// <summary>Heals a living combatant by <paramref name="percent"/>% of MaxHp (e.g. from food or consumables).</summary>
        /// <remarks>
        /// Pre: !IsFainted; 0 &lt;= percent &lt;= 100; nowMs in CombatTime and >= every watermark of Book.
        /// Post: returns HP restored (&gt;= 0); Hp == previous Hp + result &lt;= MaxHp.
        /// Side effects: mutates Hp and notifies Book of the HP change.
        /// </remarks>
        public int HealByPercent(int percent, long nowMs)
        {
            Contract.Requires(!IsFainted, "cannot heal a fainted combatant; use ReviveByPercent");
            Contract.Requires(percent >= 0 && percent <= 100, "percent must be 0..100");
            Book.RequireTime(nowMs);
            int hpBefore = Hp;
            HealPercent(percent, nowMs);
            return Hp - hpBefore;
        }

        /// <summary>Revives a fainted combatant with <paramref name="percent"/>% of MaxHp (minimum 1 HP).</summary>
        /// <remarks>
        /// Pre: IsFainted; 1 &lt;= percent &lt;= 100; nowMs in CombatTime and >= every watermark of Book.
        /// Post: !IsFainted; 1 &lt;= Hp &lt;= MaxHp; returns restored HP.
        /// Side effects: mutates Hp and advances Book watermark.
        /// </remarks>
        public int ReviveByPercent(int percent, long nowMs)
        {
            Contract.Requires(IsFainted, "combatant is not fainted");
            Contract.Requires(percent >= 1 && percent <= 100, "percent must be 1..100");
            int amount = EffectMath.HealAmount(MaxHp, percent);
            if (amount < 1) amount = 1;
            if (amount > MaxHp) amount = MaxHp;
            Revive(amount, nowMs);
            return Hp;
        }

        /// <summary>Cleanses all harmful timed effects from this combatant's <see cref="Book"/>.</summary>
        /// <remarks>
        /// Pre: !IsFainted; nowMs in CombatTime and >= every watermark of Book.
        /// Post: returns number of negative timed effects removed (&gt;= 0).
        /// Side effects: mutates Book.
        /// </remarks>
        public int CleanseNegativeEffects(long nowMs)
        {
            Contract.Requires(!IsFainted, "a fainted combatant cannot be cleansed");
            return Book.RemoveNegativeTimedEffects(nowMs);
        }

        /// <summary>Applies direct non-hit damage (DoT, Sunder, reaction burst) and notifies Book if still alive.</summary>
        /// <remarks>Pre: !IsFainted; damage &gt;= 0; nowMs &gt;= Book watermark. Post: Hp reduced by min(damage, Hp). Side effects: mutates Hp and Book.</remarks>
        internal int ApplyDirectDamage(int damage, long nowMs)
        {
            Contract.Requires(!IsFainted, "a fainted combatant takes no direct damage");
            Contract.Requires(damage >= 0, "damage must be >= 0");
            Book.RequireTime(nowMs);
            if (damage == 0)
            {
                return 0;
            }

            int hpBefore = Hp;
            int dealt = damage > Hp ? Hp : damage;
            Hp -= dealt;
            if (Hp > 0)
            {
                Book.NotifyHpChanged(hpBefore, Hp, MaxHp, nowMs, out int crossHeal);
                HealPercent(crossHeal, nowMs);
            }

            return dealt;
        }

        private void HealPercent(int percent, long nowMs)
        {
            if (percent <= 0 || Hp == MaxHp)
            {
                return;
            }

            int amount = EffectMath.HealAmount(MaxHp, percent);
            if (Ailments.IsActive(Ailment.Toxin, nowMs))
            {
                amount /= 2;
            }

            if (amount <= 0)
            {
                return;
            }

            int previous = Hp;
            Hp = amount >= MaxHp - Hp ? MaxHp : Hp + amount;
            // A heal can never cross below, but the book's contract is "notify after every HP change".
            Book.NotifyHpChanged(previous, Hp, MaxHp, nowMs, out int _);
        }
    }
}
