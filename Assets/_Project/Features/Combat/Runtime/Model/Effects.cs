using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;

namespace Cosmimera.Combat
{
    /// <summary>A typed effect as the combat rules see it; mirrors <see cref="EffectDef"/> but is constructible in tests.</summary>
    /// <remarks>
    /// REQ: docs/design/combat.md#效果疊加, common.schema.json#/$defs/effect.
    /// Pre: build through the constructor or <see cref="FromDef"/>. Post: immutable; fields obey the constructor's Pre.
    /// Side effects: none.
    /// </remarks>
    public readonly struct EffectSpec
    {
        /// <summary>Creates a validated effect.</summary>
        /// <remarks>
        /// Pre: type is a defined EffectType; element is a defined Element even where it is meaningless (pass default);
        ///      for HealPercentMaxHp: 1 &lt;= percent &lt;= 100, delta == 0, maxStacks == 1;
        ///      otherwise: -100 &lt;= delta &lt;= 100, percent == 0, 1 &lt;= maxStacks &lt;= EffectDef.MaxStacksLimit;
        ///      anyElement only for CdModPercent.
        /// Post: properties equal the arguments. Side effects: none.
        /// </remarks>
        public EffectSpec(EffectType type, bool anyElement, Element element, int delta, int percent, int maxStacks)
            : this(type, anyElement, element, delta, percent, maxStacks, false, default, 0)
        {
        }

        /// <summary>Creates a validated effect, including ailment effects.</summary>
        /// <remarks>
        /// Pre: type is a defined EffectType; element and ailment are defined even where meaningless (pass default);
        ///      for HealPercentMaxHp: 1 &lt;= percent &lt;= 100, delta == 0, buildup == 0, maxStacks == 1;
        ///      for ApplyAilment: 1 &lt;= buildup &lt;= EffectDef.MaxBuildup, delta == 0, percent == 0, maxStacks == 1;
        ///      otherwise: -100 &lt;= delta &lt;= 100, percent == 0, buildup == 0, 1 &lt;= maxStacks &lt;= EffectDef.MaxStacksLimit;
        ///      anyElement only for CdModPercent; anyAilment only for AilmentResistMod.
        /// Post: properties equal the arguments. Side effects: none.
        /// </remarks>
        public EffectSpec(EffectType type, bool anyElement, Element element, int delta, int percent, int maxStacks,
            bool anyAilment, Ailment ailment, int buildup)
        {
            Contract.Requires(type >= EffectType.MasteryMod && type <= EffectType.AilmentResistMod, "undefined EffectType");
            Contract.Requires(element >= Element.Metal && element <= Element.Shadow, "undefined Element");
            Contract.Requires(ailment >= Ailment.Sunder && ailment <= Ailment.Eclipse, "undefined Ailment");
            Contract.Requires(!anyElement || type == EffectType.CdModPercent, "only cd_mod_percent accepts 'any' element");
            Contract.Requires(!anyAilment || type == EffectType.AilmentResistMod, "only ailment_resist_mod accepts 'any' ailment");
            if (type == EffectType.HealPercentMaxHp)
            {
                Contract.Requires(percent >= 1 && percent <= 100, "heal percent must be 1..100");
                Contract.Requires(delta == 0 && buildup == 0 && maxStacks == 1, "a heal has no delta/buildup and never stacks");
            }
            else if (type == EffectType.ApplyAilment)
            {
                Contract.Requires(buildup >= 1 && buildup <= EffectDef.MaxBuildup, "buildup must be 1..MaxBuildup");
                Contract.Requires(delta == 0 && percent == 0 && maxStacks == 1, "apply_ailment has no delta/percent and never stacks");
            }
            else
            {
                Contract.Requires(delta >= -100 && delta <= 100, "delta must be -100..100");
                Contract.Requires(percent == 0 && buildup == 0, "only heal has percent and only apply_ailment has buildup");
                Contract.Requires(maxStacks >= 1 && maxStacks <= EffectDef.MaxStacksLimit, "maxStacks must be 1..MaxStacksLimit");
            }

            Type = type;
            AnyElement = anyElement;
            Element = element;
            Delta = delta;
            Percent = percent;
            MaxStacks = maxStacks;
            AnyAilment = anyAilment;
            Ailment = ailment;
            Buildup = buildup;
        }

        /// <summary>Effect type.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public EffectType Type { get; }

        /// <summary>True for a cd_mod_percent scoped to every element.</summary>
        /// <remarks>Pre: none. Post: implies Type == CdModPercent. Side effects: none.</remarks>
        public bool AnyElement { get; }

        /// <summary>Element scope for MasteryMod / ResistMod / CdModPercent; meaningless otherwise.</summary>
        /// <remarks>Pre: none. Post: defined Element. Side effects: none.</remarks>
        public Element Element { get; }

        /// <summary>True for an ailment_resist_mod scoped to every ailment.</summary>
        /// <remarks>Pre: none. Post: implies Type == AilmentResistMod. Side effects: none.</remarks>
        public bool AnyAilment { get; }

        /// <summary>Ailment scope for ApplyAilment / AilmentResistMod; meaningless otherwise.</summary>
        /// <remarks>Pre: none. Post: defined Ailment. Side effects: none.</remarks>
        public Ailment Ailment { get; }

        /// <summary>Instant ailment gauge buildup for ApplyAilment; 0 otherwise.</summary>
        /// <remarks>Pre: none. Post: 1..EffectDef.MaxBuildup for ApplyAilment, else 0. Side effects: none.</remarks>
        public int Buildup { get; }

        /// <summary>Signed modifier: percentage points (mastery, resist, accuracy, crit rate / damage, block reduction, ailment resist)
        /// or relative percent (cd, evasion, speed, range, stagger capacity).</summary>
        /// <remarks>Pre: none. Post: -100..100; 0 for instant effects. Side effects: none.</remarks>
        public int Delta { get; }

        /// <summary>Heal amount as percent of max HP.</summary>
        /// <remarks>Pre: none. Post: 1..100 for a heal, else 0. Side effects: none.</remarks>
        public int Percent { get; }

        /// <summary>Stack limit per (source id, effect index) on one target; 1 = refresh only.</summary>
        /// <remarks>Pre: none. Post: 1..EffectDef.MaxStacksLimit. Side effects: none.</remarks>
        public int MaxStacks { get; }

        /// <summary>True when the effect resolves instantly instead of lasting a window.</summary>
        /// <remarks>Pre: none. Post: true iff Type == HealPercentMaxHp || Type == ApplyAilment. Side effects: none.</remarks>
        public bool IsInstant => Type == EffectType.HealPercentMaxHp || Type == EffectType.ApplyAilment;

        /// <summary>Converts an imported definition.</summary>
        /// <remarks>Pre: def != null and importer-validated. Post: same values as def. Side effects: none.</remarks>
        public static EffectSpec FromDef(EffectDef def)
        {
            Contract.Requires(def != null, "def must not be null");
            if (def.Type == EffectType.HealPercentMaxHp)
            {
                return new EffectSpec(def.Type, false, default, 0, def.Percent, 1);
            }

            if (def.Type == EffectType.ApplyAilment)
            {
                return new EffectSpec(def.Type, false, default, 0, 0, 1, false, def.Ailment, def.Buildup);
            }

            bool any = def.HasElement && def.AnyElement;
            Element element = def.HasElement && !any ? def.Element : default;
            bool anyAilment = def.HasAilment && def.AnyAilment;
            Ailment ailment = def.HasAilment && !anyAilment ? def.Ailment : default;
            return new EffectSpec(def.Type, any, element, def.Delta, 0, def.MaxStacks, anyAilment, ailment, 0);
        }
    }

    /// <summary>A trait trigger as the combat rules see it; mirrors <see cref="TriggerDef"/>.</summary>
    /// <remarks>
    /// REQ: docs/design/combat.md#被動技觸發. Pre: build through the constructor or <see cref="FromDef"/>.
    /// Post: immutable. Side effects: none.
    /// </remarks>
    public readonly struct TriggerSpec
    {
        /// <summary>Creates a validated trigger.</summary>
        /// <remarks>
        /// Pre: type defined; element is a defined Element even where it is meaningless (pass default);
        ///      OnHpBelow/OnHpAbove: 1 &lt;= percent &lt;= 100 and durationMs == 0; OnSummon/OnHitTaken/
        ///      OnMoveUsed/OnAllySwap: 1 &lt;= durationMs &lt;= 600000 and percent == 0; OnHpCrossBelow: both in those
        ///      ranges; Always: both 0;
        ///      anyElement only for OnHitTaken.
        /// Post: properties equal the arguments. Side effects: none.
        /// </remarks>
        public TriggerSpec(TriggerType type, bool anyElement, Element element, int percent, int durationMs)
        {
            Contract.Requires(type >= TriggerType.Always && type <= TriggerType.OnHpCrossBelow, "undefined TriggerType");
            Contract.Requires(element >= Element.Metal && element <= Element.Shadow, "undefined Element");
            Contract.Requires(!anyElement || type == TriggerType.OnHitTaken, "only on_hit_taken accepts 'any'");
            bool continuous = type == TriggerType.Always || type == TriggerType.OnHpBelow || type == TriggerType.OnHpAbove;
            bool threshold = type == TriggerType.OnHpBelow || type == TriggerType.OnHpAbove || type == TriggerType.OnHpCrossBelow;
            bool timed = !continuous;
            Contract.Requires(threshold ? percent >= 1 && percent <= 100 : percent == 0, "percent must match the trigger type");
            Contract.Requires(timed ? durationMs >= 1 && durationMs <= EffectBook.MaxDurationMs : durationMs == 0,
                "durationMs must match the trigger type");

            Type = type;
            AnyElement = anyElement;
            Element = element;
            Percent = percent;
            DurationMs = durationMs;
        }

        /// <summary>Trigger type.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public TriggerType Type { get; }

        /// <summary>True for on_hit_taken{any}.</summary>
        /// <remarks>Pre: none. Post: implies Type == OnHitTaken. Side effects: none.</remarks>
        public bool AnyElement { get; }

        /// <summary>Element scope for OnHitTaken / OnMoveUsed; meaningless otherwise.</summary>
        /// <remarks>Pre: none. Post: defined Element. Side effects: none.</remarks>
        public Element Element { get; }

        /// <summary>HP threshold percent for OnHpBelow / OnHpAbove / OnHpCrossBelow, else 0.</summary>
        /// <remarks>Pre: none. Post: 0..100. Side effects: none.</remarks>
        public int Percent { get; }

        /// <summary>Window length for event triggers, else 0.</summary>
        /// <remarks>Pre: none. Post: 0..600000. Side effects: none.</remarks>
        public int DurationMs { get; }

        /// <summary>True when the trigger is a state test evaluated at query time (always / HP thresholds).</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool IsContinuous => DurationMs == 0;

        /// <summary>Converts an imported definition.</summary>
        /// <remarks>Pre: def != null and importer-validated. Post: same values as def. Side effects: none.</remarks>
        public static TriggerSpec FromDef(TriggerDef def)
        {
            Contract.Requires(def != null, "def must not be null");
            switch (def.Type)
            {
                case TriggerType.OnHpBelow:
                case TriggerType.OnHpAbove:
                    return new TriggerSpec(def.Type, false, default, def.Percent, 0);
                case TriggerType.OnHitTaken:
                    return new TriggerSpec(def.Type, def.AnyElement, def.AnyElement ? default : def.Element, 0, def.DurationMs);
                case TriggerType.OnMoveUsed:
                    return new TriggerSpec(def.Type, false, def.Element, 0, def.DurationMs);
                case TriggerType.OnSummon:
                case TriggerType.OnAllySwap:
                    return new TriggerSpec(def.Type, false, default, 0, def.DurationMs);
                case TriggerType.OnHpCrossBelow:
                    return new TriggerSpec(def.Type, false, default, def.Percent, def.DurationMs);
                default:
                    return new TriggerSpec(TriggerType.Always, false, default, 0, 0);
            }
        }
    }

    /// <summary>Global effect-rule constants from Data/balance.json (#effects, #field).</summary>
    /// <remarks>
    /// REQ: docs/design/derived-stats/balance-keys.md. Pre: see constructor. Post: immutable. Side effects: none.
    /// </remarks>
    public sealed class EffectRulesConfig
    {
        /// <summary>Validates and stores the constants.</summary>
        /// <remarks>
        /// Pre: 0 &lt;= multiplierMinPercent &lt;= 100 &lt;= multiplierMaxPercent &lt;= 1000; 1 &lt;= fieldTickMs &lt;= 600000;
        ///      0 &lt;= critBaseRatePermille &lt;= 1000; 100 &lt;= critBaseDamagePercent &lt;= 1000.
        /// Post: properties equal the arguments. Side effects: none.
        /// </remarks>
        public EffectRulesConfig(int multiplierMinPercent, int multiplierMaxPercent, int fieldTickMs,
            int critBaseRatePermille = 50, int critBaseDamagePercent = 150)
        {
            Contract.Requires(critBaseRatePermille >= 0 && critBaseRatePermille <= 1000, "crit base rate must be 0..1000");
            Contract.Requires(critBaseDamagePercent >= 100 && critBaseDamagePercent <= 1000, "crit damage must be 100..1000");
            CritBaseRatePermille = critBaseRatePermille;
            CritBaseDamagePercent = critBaseDamagePercent;
            Contract.Requires(multiplierMinPercent >= 0 && multiplierMinPercent <= 100, "multiplierMinPercent must be 0..100");
            Contract.Requires(multiplierMaxPercent >= 100 && multiplierMaxPercent <= 1000, "multiplierMaxPercent must be 100..1000");
            Contract.Requires(fieldTickMs >= 1 && fieldTickMs <= EffectBook.MaxDurationMs, "fieldTickMs must be 1..600000");
            MultiplierMinPercent = multiplierMinPercent;
            MultiplierMaxPercent = multiplierMaxPercent;
            FieldTickMs = fieldTickMs;
        }

        /// <summary>Lowest multiplier (100 + Σ delta) a relative-percent modifier can reach.</summary>
        /// <remarks>Pre: none. Post: 0..100. Side effects: none.</remarks>
        public int MultiplierMinPercent { get; }

        /// <summary>Highest multiplier (100 + Σ delta) a relative-percent modifier can reach.</summary>
        /// <remarks>Pre: none. Post: 100..1000. Side effects: none.</remarks>
        public int MultiplierMaxPercent { get; }

        /// <summary>Interval between field resolutions (Q-C17).</summary>
        /// <remarks>Pre: none. Post: 1..600000. Side effects: none.</remarks>
        public int FieldTickMs { get; }

        /// <summary>Crit chance before crit_rate_mod (combat.md#暴擊), permille.</summary>
        /// <remarks>Pre: none. Post: 0..1000. Side effects: none.</remarks>
        public int CritBaseRatePermille { get; }

        /// <summary>Crit damage multiplier before crit_damage_mod, percent.</summary>
        /// <remarks>Pre: none. Post: 100..1000. Side effects: none.</remarks>
        public int CritBaseDamagePercent { get; }
    }

    /// <summary>Summed modifiers active on one combatant at one instant. Reused buffer; fill with <see cref="EffectBook.Collect"/>.</summary>
    /// <remarks>
    /// Sums are Int64: at most MaxStacksLimit × 100 per slot, so overflow would need ~10^15 slots.
    /// Pre: none. Post: all sums 0 after <see cref="Clear"/>. Side effects: none beyond its own fields.
    /// </remarks>
    public sealed class ModifierTotals
    {
        private const int ElementCount = 10;
        private const int AilmentCount = 10;
        private readonly long[] _mastery = new long[ElementCount];
        private readonly long[] _resist = new long[ElementCount];
        private readonly long[] _cd = new long[ElementCount];
        private readonly long[] _ailmentResist = new long[AilmentCount];
        private long _cdAny;
        private long _ailmentResistAny;

        /// <summary>Σ evasion_mod_percent deltas.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public long EvasionPercent { get; private set; }

        /// <summary>Σ move_speed_mod_percent deltas.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public long MoveSpeedPercent { get; private set; }

        /// <summary>Σ range_mod_percent deltas.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public long RangePercent { get; private set; }

        /// <summary>Σ accuracy_mod deltas (percentage points added to move accuracy).</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public long AccuracyDelta { get; private set; }

        /// <summary>Σ crit_rate_mod deltas (percentage points).</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public long CritRateDelta { get; private set; }

        /// <summary>Σ crit_damage_mod deltas (percentage points over the base crit multiplier).</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public long CritDamageDelta { get; private set; }

        /// <summary>Σ stagger_capacity_mod_percent deltas (relative percent of the stagger gauge).</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public long StaggerCapacityPercent { get; private set; }

        /// <summary>Σ block_reduction_mod deltas (percentage points added to the block reduction).</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public long BlockReductionDelta { get; private set; }

        /// <summary>Σ mastery_mod deltas (percentage points) for <paramref name="element"/>.</summary>
        /// <remarks>Pre: element defined. Post: none. Side effects: none.</remarks>
        public long MasteryDelta(Element element) => _mastery[Index(element)];

        /// <summary>Σ resist_mod deltas (percentage points) for <paramref name="element"/>.</summary>
        /// <remarks>Pre: element defined. Post: none. Side effects: none.</remarks>
        public long ResistDelta(Element element) => _resist[Index(element)];

        /// <summary>Σ cd_mod_percent deltas that apply to a move of <paramref name="moveElement"/> (its element plus 'any').</summary>
        /// <remarks>Pre: moveElement defined. Post: none. Side effects: none.</remarks>
        public long CdPercent(Element moveElement) => _cdAny + _cd[Index(moveElement)];

        /// <summary>Σ ailment_resist_mod deltas that apply to <paramref name="ailment"/> (its ailment plus 'any').</summary>
        /// <remarks>Pre: ailment defined. Post: none. Side effects: none.</remarks>
        public long AilmentResistDelta(Ailment ailment) => _ailmentResistAny + _ailmentResist[AilmentIndex(ailment)];

        /// <summary>Adds <paramref name="delta"/> to <see cref="MoveSpeedPercent"/> (e.g. from active status ailments).</summary>
        /// <remarks>Pre: none. Post: MoveSpeedPercent increased by delta. Side effects: mutates this buffer.</remarks>
        internal void AddMoveSpeedPercent(long delta) => MoveSpeedPercent += delta;

        /// <summary>Adds <paramref name="delta"/> to <see cref="RangePercent"/> (e.g. from active status ailments).</summary>
        /// <remarks>Pre: none. Post: RangePercent increased by delta. Side effects: mutates this buffer.</remarks>
        internal void AddRangePercent(long delta) => RangePercent += delta;

        /// <summary>Adds <paramref name="delta"/> to <see cref="AccuracyDelta"/> (e.g. from active status ailments).</summary>
        /// <remarks>Pre: none. Post: AccuracyDelta increased by delta. Side effects: mutates this buffer.</remarks>
        internal void AddAccuracyDelta(long delta) => AccuracyDelta += delta;

        /// <summary>Adds <paramref name="delta"/> to <see cref="BlockReductionDelta"/> (e.g. from active status ailments).</summary>
        /// <remarks>Pre: none. Post: BlockReductionDelta increased by delta. Side effects: mutates this buffer.</remarks>
        internal void AddBlockReductionDelta(long delta) => BlockReductionDelta += delta;

        /// <summary>Adds <paramref name="delta"/> to <see cref="_cdAny"/> (e.g. from active status ailments).</summary>
        /// <remarks>Pre: none. Post: CdPercent increases for all elements. Side effects: mutates this buffer.</remarks>
        internal void AddCdAnyPercent(long delta) => _cdAny += delta;

        /// <summary>Adds <paramref name="delta"/> to all elemental resists (e.g. from Eclipse ailment).</summary>
        /// <remarks>Pre: none. Post: ResistDelta increases for all 10 elements. Side effects: mutates this buffer.</remarks>
        internal void AddAllResistDelta(long delta)
        {
            for (int i = 0; i < ElementCount; i++)
            {
                _resist[i] += delta;
            }
        }

        /// <summary>Resets every sum to 0.</summary>
        /// <remarks>Pre: none. Post: all sums 0. Side effects: mutates this buffer.</remarks>
        public void Clear()
        {
            for (int i = 0; i < ElementCount; i++)
            {
                _mastery[i] = 0;
                _resist[i] = 0;
                _cd[i] = 0;
                _ailmentResist[i] = 0;
            }

            _cdAny = 0;
            _ailmentResistAny = 0;
            EvasionPercent = 0;
            MoveSpeedPercent = 0;
            RangePercent = 0;
            AccuracyDelta = 0;
            CritRateDelta = 0;
            CritDamageDelta = 0;
            StaggerCapacityPercent = 0;
            BlockReductionDelta = 0;
        }

        internal void Add(in EffectSpec spec, int stacks)
        {
            long amount = (long)spec.Delta * stacks;
            switch (spec.Type)
            {
                case EffectType.MasteryMod:
                    _mastery[Index(spec.Element)] += amount;
                    break;
                case EffectType.ResistMod:
                    _resist[Index(spec.Element)] += amount;
                    break;
                case EffectType.CdModPercent:
                    if (spec.AnyElement)
                    {
                        _cdAny += amount;
                    }
                    else
                    {
                        _cd[Index(spec.Element)] += amount;
                    }

                    break;
                case EffectType.EvasionModPercent:
                    EvasionPercent += amount;
                    break;
                case EffectType.MoveSpeedModPercent:
                    MoveSpeedPercent += amount;
                    break;
                case EffectType.RangeModPercent:
                    RangePercent += amount;
                    break;
                case EffectType.AccuracyMod:
                    AccuracyDelta += amount;
                    break;
                case EffectType.CritRateMod:
                    CritRateDelta += amount;
                    break;
                case EffectType.CritDamageMod:
                    CritDamageDelta += amount;
                    break;
                case EffectType.StaggerCapacityModPercent:
                    StaggerCapacityPercent += amount;
                    break;
                case EffectType.BlockReductionMod:
                    BlockReductionDelta += amount;
                    break;
                case EffectType.AilmentResistMod:
                    if (spec.AnyAilment)
                    {
                        _ailmentResistAny += amount;
                    }
                    else
                    {
                        _ailmentResist[AilmentIndex(spec.Ailment)] += amount;
                    }

                    break;
            }
        }

        private static int Index(Element element)
        {
            Contract.Requires(element >= Element.Metal && element <= Element.Shadow, "undefined Element");
            return (int)element;
        }

        private static int AilmentIndex(Ailment ailment)
        {
            Contract.Requires(ailment >= Ailment.Sunder && ailment <= Ailment.Eclipse, "undefined Ailment");
            return (int)ailment;
        }
    }

    /// <summary>Outcome of an <see cref="EffectBook.Apply"/>.</summary>
    /// <remarks>Pre: none. Post: values are stable (part of the replay/net contract). Side effects: none.</remarks>
    public enum ApplyOutcome
    {
        /// <summary>No live slot existed (or it had expired); the effect starts at 1 stack.</summary>
        /// <remarks>Pre: none. Post: constant 0. Side effects: none.</remarks>
        Started = 0,
        /// <summary>A live slot gained a stack and its window was refreshed.</summary>
        /// <remarks>Pre: none. Post: constant 1. Side effects: none.</remarks>
        Stacked = 1,
        /// <summary>A live slot was already at MaxStacks; only its window was refreshed.</summary>
        /// <remarks>Pre: none. Post: constant 2. Side effects: none.</remarks>
        Refreshed = 2,
    }

    /// <summary>
    /// Timed effects on one combatant, plus its trait. Stacking key = (source id, effect index): the same move or trait
    /// refreshes / stacks no matter who cast it; different sources always add up.
    /// REQ: docs/design/combat.md#效果疊加, #被動技觸發 (user decisions 2026-11-06).
    /// </summary>
    /// <remarks>
    /// Windows are half-open [applied, applied + duration). A re-application inside the window adds one stack up to
    /// MaxStacks and restarts the window for the whole stack (so a stack never decays piecemeal). Continuous trait
    /// triggers (always, on_hp_below/above) are not stored: <see cref="Collect"/> tests them against the HP it is given.
    /// Time watermark as in <see cref="TeamState"/>: commands (Apply / Notify* / Clear) record nowMs; every call taking
    /// nowMs requires nowMs >= the watermark; Collect never moves it.
    /// Allocation: slots live in a pre-sized list; Apply only allocates when more distinct sources are live than ever before.
    /// Pre: constructed via public factory/constructor with valid arguments. Post: maintains instance invariants across member calls. Side effects: mutates instance state only where documented per method.
    /// </remarks>
    public sealed class EffectBook
    {
        /// <summary>Longest effect or trigger window. Mirrors common.schema.json#/$defs/durationMs.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int MaxDurationMs = 600_000;

        /// <summary>Maximum equipment modifier entries on one combatant (supports 7 player slots with up to 8 enchant slots).</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int MaxEquipmentEffects = 128;

        private struct Slot
        {
            public string SourceId;
            public int Index;
            public EffectSpec Spec;
            public int Stacks;
            public long ExpiresMs;
        }

        private readonly List<Slot> _slots = new List<Slot>(16);
        private string _traitId;
        private TriggerSpec _trigger;
        private EffectSpec[] _traitEffects;
        private EffectSpec[] _equipmentEffects = System.Array.Empty<EffectSpec>();
        private EffectSpec[] _phaseEffects = System.Array.Empty<EffectSpec>();
        private long _watermarkMs;
        private bool _crossBelowSpent;
        private readonly List<EffectBook> _partnerTraits = new List<EffectBook>(4);
        private EffectBook _delegateBook;

        /// <summary>Latest simulation time this book has seen; zero before combat starts.</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        internal long WatermarkMs => _delegateBook != null ? _delegateBook._watermarkMs : _watermarkMs;

        /// <summary>Binds this book to delegate timed slots, traits, and event notifications to <paramref name="target"/> while retaining own equipment/phase layers.</summary>
        /// <remarks>Pre: target != this and target does not delegate. Post: subsequent queries/mutations forward to target until unbound (null). Side effects: stores reference.</remarks>
        internal void BindDelegate(EffectBook target)
        {
            Contract.Requires(target != this && (target == null || target._delegateBook == null),
                "cannot create EffectBook delegation cycle");
            _delegateBook = target;
        }

        /// <summary>True when this book currently delegates to <paramref name="target"/>.</summary>
        /// <remarks>Pre: none. Post: true iff target != null and bound. Side effects: none.</remarks>
        internal bool IsDelegatedTo(EffectBook target) => target != null && ReferenceEquals(_delegateBook, target);

        /// <summary>Replaces departure equipment modifiers independently of innate and partner traits.</summary>
        /// <remarks>
        /// Pre: simulation watermark is zero; effects non-null with 0..MaxEquipmentEffects constructed, non-instant entries.
        /// Post: each supplied effect contributes once to Collect, including after Clear or innate-trait changes;
        ///       an empty list removes all equipment modifiers. Invalid input preserves the previous modifiers.
        /// Side effects: copies effects; does not consume partner-trait slots or change timed effects.
        /// </remarks>
        public void SetEquipmentEffects(IReadOnlyList<EffectSpec> effects)
        {
            Contract.Requires(_watermarkMs == 0, "equipment must be assigned before simulation time advances");
            Contract.Requires(effects != null && effects.Count <= MaxEquipmentEffects,
                "equipment effects must contain 0..MaxEquipmentEffects entries");
            var copy = new EffectSpec[effects.Count];
            for (int i = 0; i < effects.Count; i++)
            {
                Contract.Requires(!effects[i].IsInstant && effects[i].MaxStacks >= 1,
                    "equipment needs constructed non-instant effects");
                copy[i] = effects[i];
            }
            _equipmentEffects = copy;
        }

        /// <summary>Replaces the boss-phase modifier layer (enrage, Q-C48); may change at any simulation time.</summary>
        /// <remarks>
        /// REQ: docs/design/combat.md#BOSS-階段.
        /// Pre: effects non-null with 0..8 constructed, non-instant entries.
        /// Post: each supplied effect contributes once to every later Collect, alongside equipment; survives Clear;
        ///       an empty list removes the layer.
        /// Side effects: copies effects; timed effects, traits and equipment are unchanged.
        /// </remarks>
        public void SetPhaseEffects(IReadOnlyList<EffectSpec> effects)
        {
            Contract.Requires(effects != null && effects.Count <= 8, "phase effects must contain 0..8 entries");
            var copy = new EffectSpec[effects.Count];
            for (int i = 0; i < effects.Count; i++)
            {
                Contract.Requires(!effects[i].IsInstant && effects[i].MaxStacks >= 1,
                    "phase effects need constructed non-instant effects");
                copy[i] = effects[i];
            }

            _phaseEffects = copy;
        }

        /// <summary>Adds a sub-partner trait before combat starts, retaining its own trigger and charge.</summary>
        /// <remarks>
        /// Pre: called before any timed command; traitId/effects satisfy the trait constructor; at most four partner traits.
        /// Post: distinct trait ids contribute to every notification and modifier query; duplicate ids are ignored.
        /// Side effects: allocates a private book for a new trait.
        /// </remarks>
        public void AddPartnerTrait(string traitId, in TriggerSpec trigger, IReadOnlyList<EffectSpec> effects)
        {
            Contract.Requires(_watermarkMs == 0, "partner traits must be assigned before combat");
            var book = new EffectBook(traitId, trigger, effects);
            if (_traitId == traitId) return;
            foreach (EffectBook existing in _partnerTraits) if (existing._traitId == traitId) return;
            Contract.Requires(_partnerTraits.Count < 4, "at most four partner traits");
            _partnerTraits.Add(book);
        }

        /// <summary>Creates a book for a combatant without a trait.</summary>
        /// <remarks>Pre: none. Post: HasTrait false; no active effects. Side effects: none.</remarks>
        public EffectBook()
        {
            _traitEffects = new EffectSpec[0];
        }

        /// <summary>Creates a book for a combatant whose trait is <paramref name="traitId"/>.</summary>
        /// <remarks>
        /// Pre: traitId non-empty; traitEffects non-null with 1..TraitDef.MaxEffects entries, none instant unless the trigger is an event
        ///      trigger (a heal on a continuous trigger would have to fire every query).
        /// Post: HasTrait true; no active effects. Side effects: copies traitEffects.
        /// </remarks>
        public EffectBook(string traitId, in TriggerSpec trigger, IReadOnlyList<EffectSpec> traitEffects)
        {
            Contract.Requires(!string.IsNullOrEmpty(traitId), "traitId must be non-empty");
            Contract.Requires(traitEffects != null && traitEffects.Count >= 1 && traitEffects.Count <= TraitDef.MaxEffects,
                "a trait has 1..TraitDef.MaxEffects effects");
            _traitId = traitId;
            _trigger = trigger;
            _traitEffects = new EffectSpec[traitEffects.Count];
            for (int i = 0; i < traitEffects.Count; i++)
            {
                Contract.Requires(!(traitEffects[i].IsInstant && trigger.IsContinuous),
                    "a heal needs an event trigger");
                _traitEffects[i] = traitEffects[i];
            }
        }

        /// <summary>Whether this combatant has a trait.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool HasTrait => _delegateBook != null ? _delegateBook.HasTrait : (_traitId != null || _partnerTraits.Count > 0);

        /// <summary>Replaces the innate trait (e.g. during temporary overload form switching), keeping timed slots and partner traits.</summary>
        /// <remarks>
        /// Pre: traitId non-empty; traitEffects non-null with 1..TraitDef.MaxEffects entries, none instant unless event trigger.
        /// Post: HasTrait true; innate trait updated; partner traits and active timed effects preserved.
        /// Side effects: mutates innate trait fields and resets _crossBelowSpent for the new innate trait.
        /// </remarks>
        internal void SetInnateTrait(string traitId, in TriggerSpec trigger, IReadOnlyList<EffectSpec> traitEffects)
        {
            Contract.Requires(!string.IsNullOrEmpty(traitId), "traitId must be non-empty");
            Contract.Requires(traitEffects != null && traitEffects.Count >= 1 && traitEffects.Count <= TraitDef.MaxEffects,
                "a trait has 1..TraitDef.MaxEffects effects");
            var next = new EffectSpec[traitEffects.Count];
            for (int i = 0; i < traitEffects.Count; i++)
            {
                Contract.Requires(!(traitEffects[i].IsInstant && trigger.IsContinuous),
                    "a heal needs an event trigger");
                next[i] = traitEffects[i];
            }

            _traitId = traitId;
            _trigger = trigger;
            _traitEffects = next;
            _crossBelowSpent = false;
        }

        /// <summary>Clears the innate trait when switching to a source creature without a trait.</summary>
        /// <remarks>Pre: none. Post: innate trait removed; partner traits and equipment preserved. Side effects: mutates innate trait fields.</remarks>
        internal void ClearInnateTrait()
        {
            _traitId = null;
            _trigger = default;
            _traitEffects = System.Array.Empty<EffectSpec>();
            _crossBelowSpent = false;
        }

        /// <summary>Clears all partner traits so master stance switches can mirror the active source's partner traits.</summary>
        /// <remarks>Pre: none. Post: partner traits empty. Side effects: mutates _partnerTraits.</remarks>
        internal void ClearPartnerTraits()
        {
            _partnerTraits.Clear();
        }

        /// <summary>Adds a partner trait at runtime (used when syncing a master's active stance to a creature).</summary>
        /// <remarks>Pre: traitId/effects valid; fewer than 4 partner traits. Post: added if distinct. Side effects: allocates EffectBook.</remarks>
        internal void AddPartnerTraitRuntime(string traitId, in TriggerSpec trigger, IReadOnlyList<EffectSpec> effects)
        {
            var book = new EffectBook(traitId, trigger, effects);
            if (_traitId == traitId) return;
            foreach (EffectBook existing in _partnerTraits) if (existing._traitId == traitId) return;
            Contract.Requires(_partnerTraits.Count < 4, "at most four partner traits");
            _partnerTraits.Add(book);
        }

        /// <summary>Replaces equipment effects at runtime (used for master stance updates).</summary>
        /// <remarks>Pre: effects non-null with 0..MaxEquipmentEffects valid non-instant entries. Post: equipment updated. Side effects: copies array.</remarks>
        internal void SetEquipmentEffectsRuntime(IReadOnlyList<EffectSpec> effects)
        {
            Contract.Requires(effects != null && effects.Count <= MaxEquipmentEffects,
                "equipment effects must contain 0..MaxEquipmentEffects entries");
            var copy = new EffectSpec[effects.Count];
            for (int i = 0; i < effects.Count; i++)
            {
                Contract.Requires(!effects[i].IsInstant && effects[i].MaxStacks >= 1,
                    "equipment needs constructed non-instant effects");
                copy[i] = effects[i];
            }
            _equipmentEffects = copy;
        }

        /// <summary>
        /// Applies a timed effect from <paramref name="sourceId"/> (move or trait id) at <paramref name="nowMs"/>.
        /// </summary>
        /// <remarks>
        /// Pre: sourceId non-empty; effectIndex >= 0; !spec.IsInstant (heals resolve via <see cref="EffectMath.HealAmount"/>);
        ///      1 &lt;= durationMs &lt;= MaxDurationMs; nowMs in CombatTime and >= watermark.
        /// Post: the slot (sourceId, effectIndex) is live until nowMs + durationMs with
        ///       stacks = min(previous live stacks + 1, spec.MaxStacks), or 1 when no live slot existed.
        /// Side effects: records the watermark; may drop expired slots; may grow the slot list.
        /// </remarks>
        public ApplyOutcome Apply(string sourceId, int effectIndex, in EffectSpec spec, int durationMs, long nowMs)
        {
            if (_delegateBook != null)
            {
                return _delegateBook.Apply(sourceId, effectIndex, spec, durationMs, nowMs);
            }

            Contract.Requires(!string.IsNullOrEmpty(sourceId), "sourceId must be non-empty");
            Contract.Requires(effectIndex >= 0, "effectIndex must be nonnegative");
            Contract.Requires(!spec.IsInstant, "instant effects are not stored");
            Contract.Requires(spec.MaxStacks >= 1, "spec must come from the EffectSpec constructor (default has MaxStacks 0)");
            Contract.Requires(durationMs >= 1 && durationMs <= MaxDurationMs, "durationMs must be 1..MaxDurationMs");
            Advance(nowMs);

            long expires = nowMs + durationMs;
            for (int i = _slots.Count - 1; i >= 0; i--)
            {
                Slot s = _slots[i];
                if (s.ExpiresMs <= nowMs)
                {
                    _slots.RemoveAt(i);
                    continue;
                }

                if (s.Index != effectIndex || s.SourceId != sourceId)
                {
                    continue;
                }

                ApplyOutcome outcome = s.Stacks < spec.MaxStacks ? ApplyOutcome.Stacked : ApplyOutcome.Refreshed;
                // A data edit between applications can lower MaxStacks; clamp instead of keeping an illegal stack.
                s.Stacks = s.Stacks < spec.MaxStacks ? s.Stacks + 1 : spec.MaxStacks;
                s.Spec = spec;
                s.ExpiresMs = expires;
                _slots[i] = s;
                return outcome;
            }

            _slots.Add(new Slot { SourceId = sourceId, Index = effectIndex, Spec = spec, Stacks = 1, ExpiresMs = expires });
            return ApplyOutcome.Started;
        }

        /// <summary>Current stacks of (sourceId, effectIndex) at <paramref name="nowMs"/>; 0 when absent or expired.</summary>
        /// <remarks>Pre: sourceId non-null; nowMs in CombatTime and >= watermark. Post: 0..MaxStacksLimit. Side effects: none.</remarks>
        public int StacksOf(string sourceId, int effectIndex, long nowMs)
        {
            if (_delegateBook != null)
            {
                return _delegateBook.StacksOf(sourceId, effectIndex, nowMs);
            }

            Contract.Requires(sourceId != null, "sourceId must not be null");
            CombatTime.Require(nowMs, _watermarkMs);
            foreach (Slot s in _slots)
            {
                if (s.ExpiresMs > nowMs && s.Index == effectIndex && s.SourceId == sourceId)
                {
                    return s.Stacks;
                }
            }

            foreach (EffectBook partner in _partnerTraits)
            {
                int stacks = partner.StacksOf(sourceId, effectIndex, nowMs);
                if (stacks > 0) return stacks;
            }

            return 0;
        }

        /// <summary>Removes all active timed effects whose modifier is harmful to the bearer at <paramref name="nowMs"/>.</summary>
        /// <remarks>
        /// Pre: nowMs in CombatTime and >= watermark.
        /// Post: returns count of removed negative timed slots; positive or neutral timed slots and traits remain.
        /// Side effects: advances watermark to nowMs; mutates active slot list.
        /// </remarks>
        public int RemoveNegativeTimedEffects(long nowMs)
        {
            if (_delegateBook != null)
            {
                return _delegateBook.RemoveNegativeTimedEffects(nowMs);
            }

            Advance(nowMs);
            int removed = 0;
            for (int i = _slots.Count - 1; i >= 0; i--)
            {
                Slot s = _slots[i];
                if (s.ExpiresMs <= nowMs)
                {
                    _slots.RemoveAt(i);
                    continue;
                }

                // For CD modifier, positive delta slows cooldowns (harmful); for all other stats, negative delta is harmful.
                bool isNegative = s.Spec.Type == EffectType.CdModPercent ? s.Spec.Delta > 0 : s.Spec.Delta < 0;
                if (isNegative)
                {
                    _slots.RemoveAt(i);
                    removed++;
                }
            }

            foreach (EffectBook partner in _partnerTraits) removed += partner.RemoveNegativeTimedEffects(nowMs);
            return removed;
        }

        /// <summary>The creature entered the field (initial summon or switch-in): fires on_summon.</summary>
        /// <remarks>
        /// REQ: combat.md#被動技觸發 — every entry counts as a summon. Pre: nowMs in CombatTime and >= watermark.
        /// Post: if the trait is on_summon, its effects are applied with the trigger's window.
        /// Side effects: records the watermark. Instant trait effects are returned through <paramref name="healPercent"/>.
        /// </remarks>
        public void NotifySummoned(long nowMs, out int healPercent)
        {
            if (_delegateBook != null)
            {
                _delegateBook.NotifySummoned(nowMs, out healPercent);
                return;
            }

            Fire(TriggerType.OnSummon, true, nowMs, out healPercent);
            foreach (EffectBook partner in _partnerTraits)
            { partner.NotifySummoned(nowMs, out int heal); healPercent += heal; }
        }

        /// <summary>The creature entered the field by a switch (not the opening summon): fires on_ally_swap.</summary>
        /// <remarks>
        /// REQ: combat.md#被動技觸發 (user decision 2026-11-06: the creature swapped in). Call in addition to
        /// <see cref="NotifySummoned"/>.
        /// Pre: nowMs in CombatTime and >= watermark.
        /// Post: if the trait is on_ally_swap, its effects are applied with the trigger's window.
        /// Side effects: records the watermark. Instant trait effects are returned through <paramref name="healPercent"/>.
        /// </remarks>
        public void NotifySwappedIn(long nowMs, out int healPercent)
        {
            if (_delegateBook != null)
            {
                _delegateBook.NotifySwappedIn(nowMs, out healPercent);
                return;
            }

            Fire(TriggerType.OnAllySwap, true, nowMs, out healPercent);
            foreach (EffectBook partner in _partnerTraits)
            { partner.NotifySwappedIn(nowMs, out int heal); healPercent += heal; }
        }

        /// <summary>The creature was hit (contact + roll succeeded) by a move of <paramref name="moveElement"/>: fires on_hit_taken.</summary>
        /// <remarks>
        /// Pre: moveElement defined; nowMs in CombatTime and >= watermark. Post: fires iff trigger is any or matches.
        /// Side effects: records the watermark.
        /// </remarks>
        public void NotifyHitTaken(Element moveElement, long nowMs, out int healPercent)
        {
            if (_delegateBook != null)
            {
                _delegateBook.NotifyHitTaken(moveElement, nowMs, out healPercent);
                return;
            }

            // Checked before matching: an 'any' trait would otherwise fire for an undefined element (SOL P2-09 E3).
            Contract.Requires(moveElement >= Element.Metal && moveElement <= Element.Shadow, "undefined Element");
            bool match = _traitId != null && _trigger.Type == TriggerType.OnHitTaken
                && (_trigger.AnyElement || _trigger.Element == moveElement);
            Fire(TriggerType.OnHitTaken, match, nowMs, out healPercent);
            foreach (EffectBook partner in _partnerTraits)
            { partner.NotifyHitTaken(moveElement, nowMs, out int heal); healPercent += heal; }
        }

        /// <summary>The creature used a move of <paramref name="moveElement"/>: fires on_move_used for that element.</summary>
        /// <remarks>
        /// Pre: moveElement defined; nowMs in CombatTime and >= watermark.
        /// Post: fires iff the trait is on_move_used and its element matches <paramref name="moveElement"/> (no 'any' scope).
        /// Side effects: records the watermark. Instant trait effects are returned through <paramref name="healPercent"/>.
        /// </remarks>
        public void NotifyMoveUsed(Element moveElement, long nowMs, out int healPercent)
        {
            if (_delegateBook != null)
            {
                _delegateBook.NotifyMoveUsed(moveElement, nowMs, out healPercent);
                return;
            }

            Contract.Requires(moveElement >= Element.Metal && moveElement <= Element.Shadow, "undefined Element");
            bool match = _traitId != null && _trigger.Type == TriggerType.OnMoveUsed && _trigger.Element == moveElement;
            Fire(TriggerType.OnMoveUsed, match, nowMs, out healPercent);
            foreach (EffectBook partner in _partnerTraits)
            { partner.NotifyMoveUsed(moveElement, nowMs, out int heal); healPercent += heal; }
        }

        /// <summary>The creature's HP changed from <paramref name="previousHp"/> to <paramref name="hp"/>: fires on_hp_cross_below.</summary>
        /// <remarks>
        /// REQ: combat.md#被動技觸發 (Q-C18, user decision 2026-11-07: once per combat). Call after every HP change
        /// (damage, heal, field tick) with the values before and after it.
        /// Pre: maxHp >= 1; 0 &lt;= previousHp, hp &lt;= maxHp; nowMs in CombatTime and >= watermark.
        /// Post: fires iff the trait is on_hp_cross_below{p}, it has not fired since construction or the last
        ///       <see cref="Clear"/>, previousHp·100 >= p·maxHp, and 0 &lt; hp·100 &lt; p·maxHp. A drop straight to 0
        ///       does not fire and keeps the charge, so the trait never acts as a revive.
        /// Side effects: records the watermark; spends the charge when it fires.
        /// </remarks>
        public void NotifyHpChanged(int previousHp, int hp, int maxHp, long nowMs, out int healPercent)
        {
            if (_delegateBook != null)
            {
                _delegateBook.NotifyHpChanged(previousHp, hp, maxHp, nowMs, out healPercent);
                return;
            }

            Contract.Requires(maxHp >= 1 && previousHp >= 0 && previousHp <= maxHp && hp >= 0 && hp <= maxHp,
                "need 0 <= previousHp, hp <= maxHp, maxHp >= 1");
            long threshold = (long)_trigger.Percent * maxHp;
            bool match = _traitId != null && _trigger.Type == TriggerType.OnHpCrossBelow && !_crossBelowSpent
                && hp >= 1 && (long)previousHp * 100 >= threshold && (long)hp * 100 < threshold;
            Fire(TriggerType.OnHpCrossBelow, match, nowMs, out healPercent);
            if (match)
            {
                _crossBelowSpent = true;
            }
            foreach (EffectBook partner in _partnerTraits)
            { partner.NotifyHpChanged(previousHp, hp, maxHp, nowMs, out int heal); healPercent += heal; }
        }

        /// <summary>Removes every timed effect and re-arms on_hp_cross_below (end of combat).</summary>
        /// <remarks>
        /// Pre: nowMs in CombatTime and >= watermark. Post: no live slots; on_hp_cross_below can fire again.
        /// Side effects: records the watermark.
        /// </remarks>
        public void Clear(long nowMs)
        {
            if (_delegateBook != null)
            {
                _delegateBook.Clear(nowMs);
                return;
            }

            Advance(nowMs);
            _slots.Clear();
            _crossBelowSpent = false;
            foreach (EffectBook partner in _partnerTraits) partner.Clear(nowMs);
        }

        /// <summary>Sums every modifier active at <paramref name="nowMs"/> into <paramref name="into"/>.</summary>
        /// <remarks>
        /// on_hp_below{p} holds iff hp·100 &lt; p·maxHp, on_hp_above{p} iff hp·100 > p·maxHp (strict, exact integers).
        /// Pre: into != null; 1 &lt;= maxHp; 0 &lt;= hp &lt;= maxHp; nowMs in CombatTime and >= watermark.
        /// Post: into holds Σ delta × stacks over live slots plus continuous trait effects; previous contents discarded.
        /// Side effects: overwrites into only.
        /// </remarks>
        public void Collect(long nowMs, int hp, int maxHp, ModifierTotals into)
        {
            Contract.Requires(into != null, "into must not be null");
            Contract.Requires(maxHp >= 1 && hp >= 0 && hp <= maxHp, "need 0 <= hp <= maxHp, maxHp >= 1");
            if (_delegateBook != null)
            {
                CombatTime.Require(nowMs, _delegateBook._watermarkMs);
                into.Clear();
                foreach (EffectSpec effect in _equipmentEffects) into.Add(effect, 1);
                foreach (EffectSpec effect in _phaseEffects) into.Add(effect, 1);
                _delegateBook.CollectInto(nowMs, hp, maxHp, into);
                foreach (EffectBook partner in _delegateBook._partnerTraits) partner.CollectInto(nowMs, hp, maxHp, into);
                return;
            }

            CombatTime.Require(nowMs, _watermarkMs);
            into.Clear();
            CollectInto(nowMs, hp, maxHp, into);
            foreach (EffectBook partner in _partnerTraits) partner.CollectInto(nowMs, hp, maxHp, into);
        }

        private void CollectInto(long nowMs, int hp, int maxHp, ModifierTotals into)
        {
            foreach (EffectSpec effect in _equipmentEffects) into.Add(effect, 1);
            foreach (EffectSpec effect in _phaseEffects) into.Add(effect, 1);
            foreach (Slot s in _slots)
            {
                if (s.ExpiresMs > nowMs)
                {
                    into.Add(s.Spec, s.Stacks);
                }
            }

            if (_traitId == null || !ContinuousHolds(hp, maxHp))
            {
                return;
            }

            foreach (EffectSpec e in _traitEffects)
            {
                into.Add(e, 1);
            }
        }

        private bool ContinuousHolds(int hp, int maxHp)
        {
            long scaledHp = (long)hp * 100;
            switch (_trigger.Type)
            {
                case TriggerType.Always:
                    return true;
                case TriggerType.OnHpBelow:
                    return scaledHp < (long)_trigger.Percent * maxHp;
                case TriggerType.OnHpAbove:
                    return scaledHp > (long)_trigger.Percent * maxHp;
                default:
                    return false;
            }
        }

        private void Fire(TriggerType type, bool match, long nowMs, out int healPercent)
        {
            Advance(nowMs);
            healPercent = 0;
            if (_traitId == null || _trigger.Type != type || !match)
            {
                return;
            }

            for (int i = 0; i < _traitEffects.Length; i++)
            {
                if (_traitEffects[i].IsInstant)
                {
                    healPercent += _traitEffects[i].Percent;
                }
                else
                {
                    Apply(_traitId, i, _traitEffects[i], _trigger.DurationMs, nowMs);
                }
            }
        }

        // Lets Combatant check its Pre before an early return without moving the watermark (ARGON cast review K1).
        internal void RequireTime(long nowMs)
        {
            CombatTime.Require(nowMs, WatermarkMs);
        }

        private void Advance(long nowMs)
        {
            CombatTime.Require(nowMs, _watermarkMs);
            _watermarkMs = nowMs;
        }
    }

    /// <summary>Applies summed modifiers to base and derived values. Pure.</summary>
    /// <remarks>
    /// REQ: docs/design/combat.md#效果疊加. Mastery/resist deltas are percentage points; cd/evasion/speed/range deltas are
    /// relative: all of one kind are summed, the multiplier 100 + Σ is clamped to the config band, applied once, and
    /// the derived value's own cap/floor is re-applied (user decision 2026-11-06). Summing first keeps the result
    /// independent of the order effects were applied in, which peers cannot agree on.
    /// Pre: per method. Post: deterministic results per method contract. Side effects: none.
    /// </remarks>
    public static class EffectMath
    {
        /// <summary>Effective mastery percent for DamageModel.</summary>
        /// <remarks>
        /// Pre: baseMastery >= 0. Post: 0 &lt;= result &lt;= DamageModel.MaxMasteryPercent (combat.md: negative sums floor at 0).
        /// Side effects: none.
        /// </remarks>
        public static int EffectiveMastery(int baseMastery, long delta)
        {
            Contract.Requires(baseMastery >= 0, "baseMastery must be nonnegative");
            return SaturatingAdd(baseMastery, delta, 0, DamageModel.MaxMasteryPercent);
        }

        /// <summary>Effective resist percent for DamageModel.</summary>
        /// <remarks>Pre: none. Post: -ResistClamp &lt;= result &lt;= ResistClamp (DamageModel saturates there). Side effects: none.</remarks>
        public static int EffectiveResist(int baseResist, long delta)
        {
            return SaturatingAdd(baseResist, delta, -DamageModel.ResistClamp, DamageModel.ResistClamp);
        }

        /// <summary>The clamped multiplier percent for a relative-percent sum.</summary>
        /// <remarks>Pre: config != null. Post: config.MultiplierMinPercent..MultiplierMaxPercent. Side effects: none.</remarks>
        public static int Multiplier(long percentSum, EffectRulesConfig config)
        {
            Contract.Requires(config != null, "config must not be null");
            long m = percentSum > 1_000_000 ? 1_000_000 : percentSum < -1_000_000 ? -1_000_000 : percentSum;
            return (int)Clamp(100 + m, config.MultiplierMinPercent, config.MultiplierMaxPercent);
        }

        /// <summary>value × multiplier / 100, rounded half up.</summary>
        /// <remarks>
        /// Pre: value >= 0; config != null. Post: result >= 0; == value when percentSum == 0; non-decreasing in percentSum.
        /// Side effects: none.
        /// </remarks>
        public static int ApplyPercent(int value, long percentSum, EffectRulesConfig config)
        {
            Contract.Requires(value >= 0, "value must be nonnegative");
            long scaled = ((long)value * Multiplier(percentSum, config) + 50) / 100;
            return scaled > int.MaxValue ? int.MaxValue : (int)scaled;
        }

        /// <summary>Cooldown after SPI and cd_mod_percent.</summary>
        /// <remarks>
        /// Ceil like DerivedStats.EffectiveCooldownMs: a cooldown must never come ready earlier than the multiplier allows.
        /// Pre: stats, config non-null; baseCooldownMs >= 0; spi >= 0.
        /// Post: result >= CdFloorMs; == stats.EffectiveCooldownMs(base, spi) when percentSum == 0; non-decreasing in percentSum.
        /// Side effects: none.
        /// </remarks>
        public static int EffectiveCooldownMs(DerivedStats stats, int baseCooldownMs, int spi, long percentSum,
            EffectRulesConfig config)
        {
            Contract.Requires(stats != null, "stats must not be null");
            int derived = stats.EffectiveCooldownMs(baseCooldownMs, spi);
            long cd = ((long)derived * Multiplier(percentSum, config) + 99) / 100;
            int floor = stats.Coefficients.CdFloorMs;
            return cd < floor ? floor : cd > int.MaxValue ? int.MaxValue : (int)cd;
        }

        /// <summary>Evasion after AGI and evasion_mod_percent.</summary>
        /// <remarks>
        /// Pre: stats, config non-null; agi >= 0. Post: 0 &lt;= result &lt;= EvasionCapPermille; non-decreasing in percentSum.
        /// Side effects: none.
        /// </remarks>
        public static int EvasionPermille(DerivedStats stats, int agi, long percentSum, EffectRulesConfig config)
        {
            Contract.Requires(stats != null, "stats must not be null");
            int e = ApplyPercent(stats.EvasionPermille(agi), percentSum, config);
            int cap = stats.Coefficients.EvasionCapPermille;
            return e > cap ? cap : e;
        }

        /// <summary>Move speed after AGI and move_speed_mod_percent.</summary>
        /// <remarks>Pre: stats, config non-null; agi >= 0. Post: result >= 0; non-decreasing in percentSum. Side effects: none.</remarks>
        public static int MoveSpeedMmS(DerivedStats stats, int agi, long percentSum, EffectRulesConfig config)
        {
            Contract.Requires(stats != null, "stats must not be null");
            return ApplyPercent(stats.MoveSpeedMmS(agi), percentSum, config);
        }

        /// <summary>A hit volume with range_mod_percent applied to its reach and cast distance.</summary>
        /// <remarks>
        /// "Range" = how far the move reaches: Rect/Sector length and the cast distance of aim-point / ally moves. AoE
        /// radii, widths and angles keep their values, and a dash never scales (derived-stats.md). The result gets the
        /// same bound <see cref="MoveGeometry.Build"/> gave the unmodified value (combat.md: re-apply the original
        /// limits): mid/long ranges are capped at RangedCapMm (horizon bound), melee ranges are not (SOL P2-09 E2).
        /// Pre: stats, config non-null; rangeClass defined; volume came from MoveGeometry.Build with that rangeClass,
        ///      so for mid/long its range dimensions are &lt;= RangedCapMm — except a dash, whose path length is never
        ///      capped or scaled (SOL P2-09 r2 E8). Checked before any early return.
        /// Post: equals volume when percentSum == 0 or volume is a dash; Kind/Anchor/Width/Angle/Height/Dash unchanged;
        ///       range dimensions non-decreasing in percentSum and, for a non-dash mid/long volume, &lt;= RangedCapMm.
        /// Side effects: none.
        /// </remarks>
        public static HitVolume ApplyRange(in HitVolume volume, RangeClass rangeClass, long percentSum, DerivedStats stats,
            EffectRulesConfig config)
        {
            Contract.Requires(stats != null && config != null, "stats and config must not be null");
            Contract.Requires(rangeClass >= RangeClass.Melee && rangeClass <= RangeClass.Long, "undefined RangeClass");
            bool reachIsRange = volume.Kind == HitVolumeKind.Rect || volume.Kind == HitVolumeKind.Sector;
            bool dash = volume.DashDistanceMm > 0;
            int cap = rangeClass == RangeClass.Melee ? int.MaxValue : stats.Coefficients.RangedCapMm;
            Contract.Requires(volume.CastDistanceMm <= cap && (!reachIsRange || dash || volume.ReachMm <= cap),
                "a mid/long volume's range exceeds RangedCapMm; build it with MoveGeometry.Build");
            if (percentSum == 0 || dash)
            {
                return volume;
            }

            int reach = reachIsRange ? Capped(volume.ReachMm, percentSum, cap, config) : volume.ReachMm;
            int cast = Capped(volume.CastDistanceMm, percentSum, cap, config);
            return new HitVolume(volume.Kind, volume.Anchor, reach, volume.WidthMm, volume.HalfAngleDeciDeg,
                volume.HalfHeightMm, cast, volume.DashDistanceMm, volume.IsProjectile);
        }

        /// <summary>HP restored by a heal of <paramref name="percent"/> % of max HP, rounded half up.</summary>
        /// <remarks>
        /// Pre: maxHp >= 1; 0 &lt;= percent. Post: 0 &lt;= result; result >= 1 when percent >= 1. Caller clamps HP at maxHp.
        /// Side effects: none.
        /// </remarks>
        public static int HealAmount(int maxHp, int percent)
        {
            Contract.Requires(maxHp >= 1 && percent >= 0, "need maxHp >= 1 and percent >= 0");
            long heal = ((long)maxHp * percent + 50) / 100;
            if (percent > 0 && heal < 1)
            {
                heal = 1;
            }

            return heal > int.MaxValue ? int.MaxValue : (int)heal;
        }

        private static int Capped(int value, long percentSum, int cap, EffectRulesConfig config)
        {
            int scaled = ApplyPercent(value, percentSum, config);
            return scaled > cap ? cap : scaled;
        }

        // Compare against the headroom instead of adding first: base + long.MaxValue wraps negative and saturated the
        // wrong way (SOL P2-09 E1). value is an int, so lo - value and hi - value cannot overflow a long.
        private static int SaturatingAdd(int value, long delta, int lo, int hi)
        {
            if (delta >= (long)hi - value)
            {
                return hi;
            }

            if (delta <= (long)lo - value)
            {
                return lo;
            }

            return (int)(value + delta);
        }

        private static long Clamp(long v, long lo, long hi)
        {
            return v < lo ? lo : v > hi ? hi : v;
        }
    }

    /// <summary>When a placed field resolves. REQ: docs/design/combat.md#場地 (Q-C17, 2026-11-06).</summary>
    /// <remarks>
    /// The first resolution happens at placement, then every FieldTickMs while t &lt; placed + lifetime, so a field
    /// resolves ceil(lifetime / tick) times and each target at most once per resolution.
    /// Pre: constructor. Post: immutable. Side effects: none.
    /// </remarks>
    public readonly struct FieldTimeline
    {
        /// <summary>Creates a timeline.</summary>
        /// <remarks>
        /// Pre: placedMs in 0..CombatTime.MaxMs − lifetimeMs; 1 &lt;= lifetimeMs &lt;= EffectBook.MaxDurationMs;
        ///      1 &lt;= tickMs &lt;= EffectBook.MaxDurationMs.
        /// Post: properties equal the arguments. Side effects: none.
        /// </remarks>
        public FieldTimeline(long placedMs, int lifetimeMs, int tickMs)
        {
            Contract.Requires(lifetimeMs >= 1 && lifetimeMs <= EffectBook.MaxDurationMs, "lifetimeMs must be 1..600000");
            Contract.Requires(tickMs >= 1 && tickMs <= EffectBook.MaxDurationMs, "tickMs must be 1..600000");
            Contract.Requires(placedMs >= 0 && placedMs <= CombatTime.MaxMs - lifetimeMs, "placedMs out of CombatTime");
            PlacedMs = placedMs;
            LifetimeMs = lifetimeMs;
            TickMs = tickMs;
        }

        /// <summary>Placement time.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public long PlacedMs { get; }

        /// <summary>Lifetime (move field_duration_ms).</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public int LifetimeMs { get; }

        /// <summary>Interval between resolutions.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public int TickMs { get; }

        /// <summary>Total resolutions over the field's life.</summary>
        /// <remarks>Pre: none. Post: ceil(LifetimeMs / TickMs) >= 1. Side effects: none.</remarks>
        public int TotalTicks => (LifetimeMs + TickMs - 1) / TickMs;

        /// <summary>Whether the field still exists at <paramref name="nowMs"/>.</summary>
        /// <remarks>Pre: none. Post: true iff PlacedMs &lt;= nowMs &lt; PlacedMs + LifetimeMs. Side effects: none.</remarks>
        public bool IsAlive(long nowMs) => nowMs >= PlacedMs && nowMs - PlacedMs < LifetimeMs;

        /// <summary>Number of resolutions due in the half-open interval (fromMs, toMs].</summary>
        /// <remarks>
        /// Simulation steps call this with (previous step, this step]; summing over consecutive steps never double-counts
        /// or skips, whatever the step size. Pass fromMs = PlacedMs − 1 on the placement step to include tick 0.
        /// Pre: -1 &lt;= fromMs &lt;= toMs &lt;= CombatTime.MaxMs. Post: 0..TotalTicks. Side effects: none.
        /// </remarks>
        public int TicksDue(long fromMs, long toMs)
        {
            Contract.Requires(fromMs >= -1 && fromMs <= toMs && toMs <= CombatTime.MaxMs, "need -1 <= fromMs <= toMs <= MaxMs");
            return CountUpTo(toMs) - CountUpTo(fromMs);
        }

        // Ticks k with PlacedMs + k·TickMs <= t, k in 0..TotalTicks-1.
        private int CountUpTo(long t)
        {
            if (t < PlacedMs)
            {
                return 0;
            }

            long k = (t - PlacedMs) / TickMs + 1;
            int total = TotalTicks;
            return k > total ? total : (int)k;
        }
    }
}
