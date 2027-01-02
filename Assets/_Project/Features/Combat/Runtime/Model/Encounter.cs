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
    /// <summary>Which side of an encounter a unit fights for.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum EncounterSide
    {
        /// <summary>The player's fielded creatures.</summary>
        Player = 0,
        /// <summary>Wild creatures, elites and the boss.</summary>
        Wild = 1,
    }

    /// <summary>Ground under a direction, so the rule layer stays independent of how terrain is generated.</summary>
    /// <remarks>Pre: implementations are pure and deterministic. Post: see member. Side effects: none.</remarks>
    public interface IEncounterSurface
    {
        /// <summary>Terrain altitude (m above Radius) under unit <paramref name="direction"/>.</summary>
        /// <remarks>Pre: direction unit length. Post: finite. Side effects: none.</remarks>
        float GroundAltitude(float3 direction);

        /// <summary>Whether unit <paramref name="direction"/> is sea, where wild units may not stand.</summary>
        /// <remarks>
        /// REQ: combat.md#只在陸地. Pre: direction unit length. Post: deterministic for a given direction on one host.
        /// Side effects: none.
        /// </remarks>
        bool IsSea(float3 direction);

        /// <summary>Whether a body of radius <paramref name="clearanceM"/> centred at <paramref name="direction"/> overlaps a building.</summary>
        /// <remarks>
        /// REQ: planet-world.md#道路與建築 (buildings collide with the character and creatures).
        /// Pre: direction unit length; clearanceM finite and ≥ 0. Post: deterministic for a given input on one host.
        /// Side effects: none.
        /// </remarks>
        bool IsBlocked(float3 direction, float clearanceM);
    }

    /// <summary>What happened during one tick, for presentation (VFX, numbers, HUD) only.</summary>
    /// <remarks>Pre: produced by <see cref="Encounter.Tick"/>. Post: immutable. Side effects: none.</remarks>
    public readonly struct EncounterEvent
    {
        internal EncounterEvent(EncounterEventKind kind, int sourceId, int targetId, int slot, int amount, bool isCritical = false)
        {
            Kind = kind;
            SourceId = sourceId;
            TargetId = targetId;
            Slot = slot;
            Amount = amount;
            IsCritical = isCritical;
        }

        /// <summary>Event kind.</summary>
        /// <remarks>Pre: none. Post: defined value. Side effects: none.</remarks>
        public EncounterEventKind Kind { get; }

        /// <summary>Acting unit id.</summary>
        /// <remarks>Pre: none. Post: a unit id. Side effects: none.</remarks>
        public int SourceId { get; }

        /// <summary>Receiving unit id, <see cref="Encounter.PlayerCharacterId"/>, or <see cref="CombatAi.NoTarget"/> for Cast.</summary>
        /// <remarks>
        /// Pre: none. Post: a unit id, PlayerCharacterId (Cast/Hit/Miss/PlayerDowned aimed at the player character) or
        /// NoTarget. Side effects: none.
        /// </remarks>
        public int TargetId { get; }

        /// <summary>Move slot of the cast.</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int Slot { get; }

        /// <summary>Damage (Hit), heal (Support) or 0.</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int Amount { get; }

        /// <summary>Whether a landed <see cref="EncounterEventKind.Hit"/> was a critical hit (D0-S1).</summary>
        /// <remarks>Pre: none. Post: true only for critical hits. Side effects: none.</remarks>
        public bool IsCritical { get; }
    }

    /// <summary>Snapshot of an active ground field for presentation (VFX, HUD) only.</summary>
    /// <remarks>Pre: produced by <see cref="Encounter.CopyActiveFields"/>. Post: immutable. Side effects: none.</remarks>
    public readonly struct ActiveFieldSnapshot
    {
        internal ActiveFieldSnapshot(int casterId, EncounterSide side, Element element, float3 anchor, float radiusM,
            long remainingMs, int durationMs)
        {
            CasterId = casterId;
            Side = side;
            Element = element;
            Anchor = anchor;
            RadiusM = radiusM;
            RemainingMs = remainingMs;
            DurationMs = durationMs;
        }

        /// <summary>Unit that placed the field.</summary>
        /// <remarks>Pre: none. Post: unit id. Side effects: none.</remarks>
        public int CasterId { get; }

        /// <summary>Side of the caster.</summary>
        /// <remarks>Pre: none. Post: defined value. Side effects: none.</remarks>
        public EncounterSide Side { get; }

        /// <summary>Element of the field move.</summary>
        /// <remarks>Pre: none. Post: defined value. Side effects: none.</remarks>
        public Element Element { get; }

        /// <summary>World-space anchor on the planet surface.</summary>
        /// <remarks>Pre: none. Post: finite vector. Side effects: none.</remarks>
        public float3 Anchor { get; }

        /// <summary>Field radius in metres.</summary>
        /// <remarks>Pre: none. Post: > 0. Side effects: none.</remarks>
        public float RadiusM { get; }

        /// <summary>Remaining lifetime in milliseconds (>= 0).</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public long RemainingMs { get; }

        /// <summary>Total field duration in milliseconds (> 0).</summary>
        /// <remarks>Pre: none. Post: > 0. Side effects: none.</remarks>
        public int DurationMs { get; }
    }

    /// <summary>Encounter event kinds.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum EncounterEventKind
    {
        /// <summary>A cast was accepted.</summary>
        Cast = 0,
        /// <summary>A hostile move hit.</summary>
        Hit = 1,
        /// <summary>A hostile move touched but the roll missed (MISS feedback, combat.md#命中與閃避).</summary>
        Miss = 2,
        /// <summary>A self/ally move landed.</summary>
        Support = 3,
        /// <summary>The target reached 0 HP.</summary>
        Faint = 4,
        /// <summary>The player character reached 0 HP (TargetId == Encounter.PlayerCharacterId); the run is lost (Q-C33).</summary>
        PlayerDowned = 5,
        /// <summary>The target's stagger gauge filled (TargetId staggered, SourceId the hit that filled it; combat.md#失衡與擊退).</summary>
        Staggered = 6,
        /// <summary>SourceId's windup was cancelled and its cooldown refunded (Slot = that move; combat.md#前搖).</summary>
        Interrupted = 7,
        /// <summary>
        /// TargetId blocked SourceId's hit (Amount = damage after the block); follows that hit's Hit event (combat.md#格擋).
        /// </summary>
        Blocked = 8,
        /// <summary>
        /// The main (TargetId) released block within block.perfect_window_ms before SourceId's hit landed (combat.md#格擋);
        /// the hit itself resolves as a normal block. A Reflected event follows when the attacker can take damage.
        /// </summary>
        PerfectBlock = 9,
        /// <summary>TargetId's stance gauge filled on SourceId's hit: no block, cast or movement for block.guard_break_ms.</summary>
        GuardBroken = 10,
        /// <summary>
        /// TargetId's roll began at most creature_roll.perfect_dodge_ms before SourceId's move touched it; SourceId
        /// staggers (a Staggered event follows when it could stagger; combat.md#完美閃避).
        /// </summary>
        PerfectDodge = 11,
        /// <summary>
        /// Perfect-block counter-damage: SourceId (the blocker) dealt Amount to TargetId (the attacker), which also fills
        /// TargetId's stagger gauge (combat.md#格擋, Q-C59). A Faint or Staggered event may follow.
        /// </summary>
        Reflected = 12,
        /// <summary>
        /// A trainer battle ended (SourceId = trainer id, TargetId = CombatAi.NoTarget, Amount = 1 when the player won,
        /// 0 when the player's creatures all fainted; trainer-battles.md#共用規則).
        /// </summary>
        TrainerBattleEnded = 13,
        /// <summary>
        /// A lightning strike hit TargetId (a unit or Encounter.PlayerCharacterId) for Amount; SourceId is
        /// Encounter.NoSource (weather.md#落雷). A Faint or PlayerDowned event may follow.
        /// </summary>
        Struck = 14,
        /// <summary>
        /// Flames or a blast hurt TargetId (a unit or Encounter.PlayerCharacterId) for Amount; SourceId is
        /// Encounter.NoSource (destructibles.md#延燒). A Faint or PlayerDowned event may follow.
        /// </summary>
        Scorched = 15,
        /// <summary>
        /// A quake crack opened under TargetId (a unit or Encounter.PlayerCharacterId) for Amount; SourceId is
        /// Encounter.NoSource (planet-world.md#地震噴發). Units are thrown clear; for the player see
        /// Encounter.PlayerLaunchDirection. A Faint or PlayerDowned event may follow.
        /// </summary>
        Quaked = 16,
        /// <summary>
        /// A master combatant (PlayerCharacterId, BOSS, or Trainer master) switched its active move-set creature to
        /// TargetId (Slot = 1 if forced by follower death, 0 if voluntary; Amount = previous source unit id).
        /// </summary>
        MoveSetSwitched = 17,
        /// <summary>
        /// A wild unit's PLA alertness state changed (TargetId = unit id, Amount = (int)new AlertState; combat.md#野生領域).
        /// </summary>
        AlertStateChanged = 18,
        /// <summary>
        /// A stealth backstrike hit landed (SourceId = attacker, TargetId = victim, Slot = move slot, Amount = damage).
        /// </summary>
        Backstrike = 19,
        /// <summary>
        /// A Z-A Plus Move was cast (SourceId = caster, TargetId = target, Slot = move slot, Amount = 0).
        /// </summary>
        PlusMoveUsed = 20,
        /// <summary>
        /// BotW thunder conduction propagated to TargetId (SourceId = caster or NoSource, Slot = hop count, Amount = damage).
        /// </summary>
        ElementConducted = 21,
        /// <summary>
        /// An elemental status ailment triggered on TargetId (Slot = (int)Ailment, Amount = 1 if full Freeze else 0).
        /// </summary>
        AilmentTriggered = 22,
        /// <summary>
        /// A cross-element ailment reaction fired on TargetId (Slot = (int)AilmentReactionKind, Amount = bonus damage).
        /// </summary>
        AilmentReaction = 23,
        /// <summary>
        /// A weather or exotic anomaly hazard affected TargetId (Slot = (int)WeatherKind, Amount = damage or 0).
        /// </summary>
        WeatherHazard = 24,
        /// <summary>
        /// Player switched lead control between the primary character and assigned character follower
        /// (SourceId = PlayerCharacterId, TargetId = new lead unit id, Slot = 1 if forced by faint else 0,
        /// Amount = new active lead role 0=Primary / 1=Follower). REQ: docs/design/combat.md#角色追隨者與雙打.
        /// </summary>
        LeadCharacterSwitched = 25,
        /// <summary>
        /// A character (Lead or Follower) auto-relayed to the next alive combo in the 4-combo battle pool after faint
        /// (SourceId = PlayerCharacterId, TargetId = new fielded unit id, Slot = character role 0=Primary / 1=Follower,
        /// Amount = fainted unit id). REQ: docs/design/combat.md#角色追隨者與雙打.
        /// </summary>
        DualCharacterRelayed = 26,
        /// <summary>
        /// A hostile move touched but the evasion roll failed, dealing reduced non-crit glancing damage with no effects
        /// or ailment buildup (Amount = damage; GD-02, combat.md#命中與閃避).
        /// </summary>
        Graze = 27,
        /// <summary>
        /// An AI unit entered a visible, breakable counter-stance (TargetId = SourceId = unit id; counterable with Plus
        /// Move or BlockPierce weapon trait; GD-02, combat.md#電腦玩家-ai).
        /// </summary>
        CounterStance = 28,
    }

    /// <summary>How the player's support creature fights (combat.md#支援模式, Q-C60).</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum SupportMode
    {
        /// <summary>Picks its own target (nearest enemy); blocks automatically.</summary>
        Free = 0,
        /// <summary>Attacks the main's current target when it has one; blocks automatically.</summary>
        Focus = 1,
        /// <summary>As Free, but all-out: never blocks or dodges.</summary>
        FreeAllOut = 2,
        /// <summary>As Focus, but all-out: never blocks or dodges.</summary>
        FocusAllOut = 3,
    }

    /// <summary>Outcome of a player overload command (Q-C12).</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum OverloadResult
    {
        /// <summary>Overload activated until combat ends.</summary>
        Ok = 0,
        /// <summary>Overload can only be triggered during combat.</summary>
        NotInCombat = 1,
        /// <summary>Unit is not on the player's side.</summary>
        NotPlayerSide = 2,
        /// <summary>Unit is not currently fielded.</summary>
        NotFielded = 3,
        /// <summary>Fainted units cannot overload.</summary>
        Fainted = 4,
        /// <summary>Only adult-stage creatures can overload (Q-C12).</summary>
        NotAdult = 5,
        /// <summary>Overload has not been unlocked via a MagicCube sub-partner.</summary>
        NotUnlocked = 6,
        /// <summary>Unit is already overloaded.</summary>
        AlreadyOverloaded = 7,
        /// <summary>Unit already used its once-per-combat overload.</summary>
        AlreadyUsedThisCombat = 8,
    }

    /// <summary>Where a trainer stands in its battle with the player (trainer-battles.md#共用規則).</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum TrainerBattleState
    {
        /// <summary>Not fighting; creatures stay off the field. A trainer the player lost to returns here for a rematch.</summary>
        Idle = 0,
        /// <summary>Fighting the player.</summary>
        Active = 1,
        /// <summary>Beaten by the player; never challenges again this run.</summary>
        Defeated = 2,
    }

    /// <summary>One creature taking part in an encounter.</summary>
    /// <remarks>
    /// Pre: build through <see cref="Encounter.AddCreature"/>. Post: Combatant and moves fixed for the unit's lifetime.
    /// Side effects: Position/Forward/Fielded/Engaged are written only by the owning Encounter.
    /// </remarks>
    public sealed class EncounterUnit
    {
        internal EncounterUnit(int id, EncounterSide side, CreatureDef def, Combatant combatant, CastMove[] moves,
            HitVolume[] volumes, RangeClass[] rangeClasses, float bodyRadiusM, int speed, float3 home)
        {
            Id = id;
            Side = side;
            BaseDef = def;
            Def = def;
            Combatant = combatant;
            MoveSlots = moves;
            Moves = moves;
            Volumes = volumes;
            RangeClasses = rangeClasses;
            BodyRadiusM = bodyRadiusM;
            Speed = speed;
            Home = home;
        }

        /// <summary>Unique id inside the encounter; also the AI's target id.</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int Id { get; }

        /// <summary>Side.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public EncounterSide Side { get; }

        /// <summary>Life skills that count for this unit's object hits: its own and its vessel-matched partners'
        /// (destructibles.md#傷害). Empty unless set through <see cref="Encounter.SetHarvestUtilities"/>.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<FieldUtility> HarvestUtilities { get; internal set; } = System.Array.Empty<FieldUtility>();

        /// <summary>Base species form assigned at creation (never changes during temporary overload).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public CreatureDef BaseDef { get; }

        /// <summary>Current active species form (equals <see cref="BaseDef"/> except while overloaded with an overload form).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public CreatureDef Def { get; internal set; }

        /// <summary>Level its stats are currently scaled to (raised only by <see cref="Encounter.SetLevel"/>).</summary>
        /// <remarks>Pre: none. Post: 1..100; never decreases. Side effects: none.</remarks>
        public int Level { get; internal set; }

        /// <summary>Whether this unit is a planet boss (HP ×3, body and melee volumes ×1.5 — D0-R2).</summary>
        /// <remarks>Pre: none. Post: fixed at creation; true only for wild units built by Encounter.AddBoss or AddTrialBoss. Side effects: none.</remarks>
        public bool IsBoss { get; internal set; }

        /// <summary>Whether this unit is an Elite creature (body and collision ×1.25; PLA alpha-tier wild). REQ: docs/design/combat.md#野生領域.</summary>
        /// <remarks>Pre: none. Post: fixed at creation; false for Boss/Player units. Side effects: none.</remarks>
        public bool IsElite { get; internal set; }

        /// <summary>Current PLA three-stage alert state (Unaware, Suspicious, Alerted).</summary>
        /// <remarks>Pre: none. Post: defined AlertState. Side effects: none.</remarks>
        public AlertState AlertState { get; internal set; } = AlertState.Unaware;

        /// <summary>Current PLA alert gauge (0..alert_threshold).</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int AlertGauge { get; internal set; }

        internal bool IsFleeingAlert { get; set; }

        /// <summary>True for a terrain trial's dungeon boss fighting for the trial master (trainer-battles.md#地形試煉).</summary>
        /// <remarks>Pre: none. Post: implies IsBoss and IsTrainerOwned; fixed at creation. Side effects: none.</remarks>
        public bool IsTrialBoss { get; internal set; }

        // Set for a supergiant trial boss: it enters the field already overloaded.
        internal bool OverloadOnField { get; set; }

        /// <summary>Boss enrage stage reached so far (combat.md#BOSS-階段, Q-C48); 0 = opening stage.</summary>
        /// <remarks>
        /// Pre: none. Post: 0 for non-bosses; for a boss 0..CombatBalance.Enrage.StageCount and never decreases, so
        /// healing back above a line does not calm it. Side effects: none.
        /// </remarks>
        public int BossStage { get; internal set; }

        /// <summary><see cref="WindupSlot"/> value while no cast is winding up.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int NoWindup = -1;

        /// <summary>Slot of the cast now winding up (combat.md#前搖), or <see cref="NoWindup"/>.</summary>
        /// <remarks>Pre: none. Post: NoWindup or a valid slot; at most one windup per unit. Side effects: none.</remarks>
        public int WindupSlot { get; internal set; } = NoWindup;

        /// <summary>When the current windup started; meaningless while WindupSlot == NoWindup.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public long WindupStartedAtMs { get; internal set; }

        /// <summary>When the current windup resolves; meaningless while WindupSlot == NoWindup.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public long WindupEndsAtMs { get; internal set; }

        internal int WindupTargetId { get; set; }
        internal int WindupDurationMs { get; set; }
        internal CastContext WindupContext { get; set; }
        internal bool WindupIsGuardAttack { get; set; }

        /// <summary>End of the current stagger (combat.md#失衡與擊退); at or before now means not staggered.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public long StaggeredUntilMs { get; internal set; }

        // Milli-HP so the per-tick drain (capacity × permille/s × dt) keeps its precision at 50 ms ticks.
        internal long StaggerGaugeMilli { get; set; }
        internal long LastDamagedMs { get; set; }

        /// <summary>Whether the unit is staggered at <paramref name="nowMs"/>: it cannot cast and takes extra damage.</summary>
        /// <remarks>Pre: none. Post: true iff nowMs &lt; StaggeredUntilMs. Side effects: none.</remarks>
        public bool IsStaggered(long nowMs) => nowMs < StaggeredUntilMs;

        // Block (combat.md#格擋, GD-02). BlockHeld is the main's key state as last reported; IsBlocking is decided once
        // per tick before anything resolves, so every hit in a tick sees the same state whatever the unit order.
        /// <summary>Duration (ms) an AI unit holds a readable counter-stance (GD-02).</summary>
        /// <remarks>Pre: none. Post: constant 900. Side effects: none.</remarks>
        public const int CounterStanceDurationMs = 900;

        /// <summary>Cooldown (ms) after entering an AI counter-stance before the unit may enter another (GD-02).</summary>
        /// <remarks>Pre: none. Post: constant 4000. Side effects: none.</remarks>
        public const int CounterStanceCooldownMs = 4000;

        internal bool BlockHeld { get; set; }
        internal long BlockPressedAtMs { get; set; } = long.MinValue / 2;
        internal long ParryReadyAtMs { get; set; } = long.MinValue / 2;
        internal long CounterStanceUntilMs { get; set; } = long.MinValue / 2;
        internal long CounterStanceCooldownUntilMs { get; set; } = long.MinValue / 2;
        internal long StanceGaugeMilli { get; set; }
        internal long LastBlockingMs { get; set; } = long.MinValue / 2;

        /// <summary>Whether the unit is currently holding a telegraphed counter-stance (GD-02).</summary>
        /// <remarks>Pre: none. Post: true iff nowMs &lt; CounterStanceUntilMs. Side effects: none.</remarks>
        public bool IsInCounterStance(long nowMs) => nowMs < CounterStanceUntilMs;

        /// <summary>Whether the unit may enter a counter-stance at <paramref name="nowMs"/> (GD-02).</summary>
        /// <remarks>Pre: none. Post: true iff not currently in stance and cooldown elapsed. Side effects: none.</remarks>
        public bool CanEnterCounterStance(long nowMs) => nowMs >= CounterStanceCooldownUntilMs && !IsInCounterStance(nowMs);

        /// <summary>Whether the unit blocks hits this tick (main: key held; support: auto-block; AI tiers: EvaluateDefense).</summary>
        /// <remarks>Pre: none. Post: false for Wild-tier AI units and for inactive, rolling or guard-broken units. Side effects: none.</remarks>
        public bool IsBlocking { get; internal set; }

        /// <summary>End of the current guard break; at or before now means not broken.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public long GuardBrokenUntilMs { get; internal set; }

        /// <summary>Whether the guard is broken at <paramref name="nowMs"/>: no block, cast or movement.</summary>
        /// <remarks>Pre: none. Post: true iff nowMs &lt; GuardBrokenUntilMs. Side effects: none.</remarks>
        public bool IsGuardBroken(long nowMs) => nowMs < GuardBrokenUntilMs;

        /// <summary>Stance gauge fill in HP (capacity = MaxHp × block.stance_hp_permille).</summary>
        /// <remarks>Pre: none. Post: >= 0, below capacity. Side effects: none.</remarks>
        public int StanceGauge => (int)(StanceGaugeMilli / 1000);

        /// <summary>Start of the unit's last roll (combat.md#完美閃避).</summary>
        /// <remarks>Pre: none. Post: none; far in the past before the first roll. Side effects: none.</remarks>
        public long RollStartedAtMs { get; internal set; } = long.MinValue / 2;

        internal float3 RollHeading { get; set; }
        internal float RollDistanceM { get; set; }
        internal float RollRemainingM { get; set; }

        internal MoveDef[] MoveDefs { get; set; }

        /// <summary>Returns the <see cref="MoveDef"/> backing <paramref name="slot"/> (0 = signature, 1..4 = partner moves).</summary>
        /// <remarks>Pre: 0 &lt;= slot &lt; Moves.Count. Post: non-null MoveDef. Side effects: none.</remarks>
        public MoveDef MoveDefAt(int slot)
        {
            Contract.Requires(slot >= 0 && slot < MoveDefs.Length, "slot out of range");
            return MoveDefs[slot];
        }

        /// <summary>HP, cooldowns and effects.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public Combatant Combatant { get; }

        internal CastMove[] MoveSlots { get; }

        /// <summary>Moves by slot: signature followed by equipped talisman-card moves.</summary>
        /// <remarks>Pre: none. Post: length 1..5. Side effects: none.</remarks>
        public IReadOnlyList<CastMove> Moves { get; }

        internal HitVolume[] Volumes { get; }

        internal RangeClass[] RangeClasses { get; }

        /// <summary>Hit-test sphere radius (m), from the size class.</summary>
        /// <remarks>Pre: none. Post: > 0. Side effects: none.</remarks>
        public float BodyRadiusM { get; internal set; }

        /// <summary>
        /// Separation radius (m) on the sphere: no other active body's circle may overlap it (combat.md#實體碰撞). Distinct
        /// from <see cref="BodyRadiusM"/>, which sizes the hit-test sphere.
        /// </summary>
        /// <remarks>Pre: none. Post: > 0; boss = BossSizePermille/1000 × balance body_mm. Side effects: none.</remarks>
        public float CollisionRadiusM { get; internal set; }

        // Level-scaled speed stat (creatures.md#六大能力值); move speed is derived from it.
        internal int Speed { get; set; }

        /// <summary>Leash anchor for wild units (their spawn point); unused for the player's side.</summary>
        /// <remarks>Pre: none. Post: as constructed. Side effects: none.</remarks>
        public float3 Home { get; }

        /// <summary>Body-center world position.</summary>
        /// <remarks>Pre: none. Post: inside the combat shell. Side effects: none.</remarks>
        public float3 Position { get; internal set; }

        /// <summary>Unit tangent facing.</summary>
        /// <remarks>Pre: none. Post: unit, tangent at Position. Side effects: none.</remarks>
        public float3 Forward { get; internal set; }

        /// <summary>Whether the unit currently takes part (player: summoned; wild: always true until removed).</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool Fielded { get; internal set; }

        /// <summary>Wild only: aggroed by the player's side and therefore a valid target for it.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool Engaged { get; internal set; }

        internal bool Provoked { get; set; }

        /// <summary>Wild only: off the map outside its diel activity (creature-ecology.md#晝夜活動性).</summary>
        /// <remarks>Pre: none. Post: implies !Fielded. Side effects: none.</remarks>
        public bool IsHidden { get; internal set; }

        /// <summary>Wild only: the individual's niche, habit and wander means (creature-ecology.md); null for player units.</summary>
        /// <remarks>Pre: none. Post: non-null for every Wild unit. Side effects: none.</remarks>
        public WildIndividual Individual { get; internal set; }

        /// <summary>Wild only: wants to fight (territory, provoke or hit) but the engagement cap is full (combat.md#交戰上限).</summary>
        internal bool WantsEngage { get; set; }

        /// <summary>Wild only: confrontation index in the owning Encounter, or -1.</summary>
        /// <remarks>Pre: none. Post: >= -1. Side effects: none.</remarks>
        public int ConfrontationId { get; internal set; } = -1;

        /// <summary>Wild only: side (0 or 1) within the confrontation, or -1.</summary>
        /// <remarks>Pre: none. Post: -1, 0, or 1. Side effects: none.</remarks>
        public int ConfrontationSide { get; internal set; } = -1;

        /// <summary>Wild only: relay order (0..3) within its confrontation side.</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int ConfrontationOrder { get; internal set; }

        /// <summary>True while this wild unit is fighting on the player's side in an active confrontation.</summary>
        /// <remarks>Pre: none. Post: Wild only. Side effects: none.</remarks>
        public bool IsConfrontationAlly { get; internal set; }

        /// <summary>True after winning a confrontation: stays friendly, never aggros, capturable with bonus.</summary>
        /// <remarks>Pre: none. Post: Wild only. Side effects: none.</remarks>
        public bool IsFriendlyAfterConfrontation { get; internal set; }

        /// <summary>Owning trainer id from <see cref="Encounter.RegisterTrainer"/>, or -1 for a wild or player creature.</summary>
        /// <remarks>Pre: none. Post: -1 or a registered trainer id; fixed for the unit's lifetime. Side effects: none.</remarks>
        public int TrainerId { get; internal set; } = -1;

        /// <summary>Order in its trainer's team (lower fields first); 0 when not trainer-owned.</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int TrainerOrder { get; internal set; }

        /// <summary>True for a trainer's creature: never captured, taunted or petted (trainer-battles.md#共用規則).</summary>
        /// <remarks>Pre: none. Post: equals TrainerId >= 0. Side effects: none.</remarks>
        public bool IsTrainerOwned => TrainerId >= 0;

        /// <summary>Owning master unit id for BOSS/Trainer followers, or -1.</summary>
        /// <remarks>Pre: none. Post: -1 or valid master unit id. Side effects: none.</remarks>
        public int MasterUnitId { get; internal set; } = -1;

        /// <summary>Relay wave order for BOSS followers (0 = concurrent, >= 1 = relay reserve).</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int FollowerWaveOrder { get; internal set; }

        /// <summary>True when this unit is a trainer's Master avatar mirroring player rules.</summary>
        /// <remarks>Pre: none. Post: implies IsTrainerOwned. Side effects: none.</remarks>
        public bool IsTrainerMaster { get; internal set; }

        /// <summary>Computer player AI tier controlling this unit when AI-driven.</summary>
        /// <remarks>Pre: none. Post: defined ComputerAiTier. Side effects: none.</remarks>
        public ComputerAiTier AiTier { get; internal set; } = ComputerAiTier.Wild;

        /// <summary>Optional personality override applied on top of <see cref="AiTier"/>.</summary>
        /// <remarks>Pre: none. Post: defined ComputerAiPersonality. Side effects: none.</remarks>
        public ComputerAiPersonality AiPersonality { get; internal set; } = ComputerAiPersonality.Standard;

        internal long AiDefenseThreatKey { get; set; }
        internal ComputerAiDefensePlan AiDefensePlan { get; set; }
        internal bool AiBlockHeld { get; set; }

        internal Encounter OwnerEncounter { get; set; }
        internal MasterStanceController MasterStance { get; set; }
        internal int BaseBossMaxHp { get; set; }
        internal IReadOnlyList<TraitDef> PartnerTraits { get; set; }
        internal bool SelfSnapshotValid { get; set; }
        internal int SelfLevel { get; set; }
        internal CreatureStats SelfCore { get; set; }
        internal int[] SelfMastery { get; set; }
        internal int[] SelfResist { get; set; }

        // Distance (m) to the nearest intruder at the last engagement pass; orders who fills a free slot.
        internal float EngageDistanceM { get; set; }

        // Niche wander state (creature-ecology.md#四種遊蕩模式). Route is built lazily on the first idle decision because the
        // obstacle index may be attached after the unit; RouteIndex is the waypoint being walked to.
        internal float3[] Route { get; set; }
        internal int RouteIndex { get; set; }
        internal int RouteStep { get; set; } = 1;
        internal long LegRemainingMs { get; set; }
        internal int LegSpeedPermille { get; set; }
        internal bool Returning { get; set; }

        // Own stream per individual (seeded from WildIndividual.StreamKey): one unit's blocked leg never shifts another's.
        internal Pcg32 WanderRng;

        // Idle wander state (combat.md#遊蕩, D0-W1). WanderResumeMs == Encounter.WanderUnscheduled means "decide on the next
        // idle tick" — the unit was just spawned or just disengaged.
        internal bool HasWanderTarget { get; set; }
        internal float3 WanderTarget { get; set; }
        internal long WanderResumeMs { get; set; } = Encounter.WanderUnscheduled;

        // Side (+1 left of heading, −1 right) of the last wall slide that moved. Sticky so a unit keeps rounding a building
        // the same way; re-choosing every tick made it zigzag along the near wall (heading re-aims at the target each tick).
        internal int SlideSide { get; set; } = 1;

        internal float LastMoveSpeedMs { get; set; }
        internal bool HasGrassCover { get; set; }

        /// <summary>Last AI target id, or NoTarget.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public int TargetId { get; internal set; } = CombatAi.NoTarget;

        /// <summary>Whether the unit is fielded and alive.</summary>
        /// <remarks>Pre: none. Post: Fielded &amp;&amp; !Combatant.IsFainted. Side effects: none.</remarks>
        public bool IsActive => Fielded && !Combatant.IsFainted;
    }

    /// <summary>
    /// Deterministic real-time fight loop: AI decision → steering → cast → geometry → resolution, for every unit in id
    /// order. REQ: docs/design/combat.md (rules), docs/roadmap/demo.md (D0 glue), Q-T1 steering.
    /// </summary>
    /// <remarks>
    /// Field moves persist for field_duration_ms and resolve on <see cref="FieldTimeline"/> ticks (combat.md#場地).
    /// Wild units engage by territory (combat.md#野生領域, D0-E2): an intruder — the player character or an active
    /// player-side creature — inside the individual's habit radius starts the fight, and the nearest enemy, the player
    /// character included once attached through <see cref="AttachPlayer"/>, is the target.
    /// D0 simplifications (recorded in docs/tech-debt.md): steering is direct great-circle movement without obstacle
    /// avoidance; movement speed ignores move_speed effects. All of these are presentation-visible but never break a rule-layer contract.
    /// Pre: one owner, main thread. Side effects: owns its units and RNG stream.
    /// Post: maintains type invariants across operations as documented per member.
    /// </remarks>
    public sealed partial class Encounter
    {
        /// <summary>
        /// How far (m) the player may reach to pick a not-yet-engaged wild unit as a Focus target and so start the fight
        /// with it (<see cref="Provoke"/>). Kept at the pre-territory aggro radius so avoidant creatures stay catchable.
        /// </summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const float ProvokeRadiusM = 18f;

        /// <summary>Engaged wild units disengage when no intruder is within this distance (m).</summary>
        /// <remarks>Pre: none. Post: constant > every territory radius (TerritoryTuning Pre). Side effects: none.</remarks>
        public const float DisengageRadiusM = 40f;

        /// <summary>Target id of the player character in AI decisions and events (never a Units index).</summary>
        /// <remarks>Pre: none. Post: constant; above every unit id, so distance ties prefer creatures. Side effects: none.</remarks>
        public const int PlayerCharacterId = int.MaxValue;

        /// <summary>Target id the main creature carries while it attacks the focused object (<see cref="FocusObject"/>); never a Units index.</summary>
        /// <remarks>
        /// REQ: destructibles.md#誰能打. Pre: none. Post: constant, distinct from PlayerCharacterId and every unit id.
        /// Side effects: none. A Focus command with this target attacks the focused object.
        /// </remarks>
        public const int ObjectTargetId = int.MaxValue - 1;

        /// <summary>Hit-test sphere radius (m) of the player character: ~0.35 × 1.8 m, the BodyRadiusFor convention.</summary>
        /// <remarks>Pre: none. Post: constant > 0. Side effects: none.</remarks>
        public const float PlayerBodyRadiusM = 0.6f;

        /// <summary>Default v1 boss MaxHp multiplier; runtime uses <c>combat_balance.boss_hp_multiplier</c> when configured.</summary>
        /// <remarks>Pre: none. Post: constant >= 1. Side effects: none.</remarks>
        public const int BossHpMultiplier = 3;

        /// <summary>Boss body radius and melee hit-volume scale, in permille. REQ: planet-world.md (D0-R2).</summary>
        /// <remarks>Pre: none. Post: constant >= 1000. Side effects: none.</remarks>
        public const int BossSizePermille = 1500;

        /// <summary>Most wild units engaged with one player at a time, boss fights excepted (combat.md#交戰上限, Q-C63).</summary>
        /// <remarks>Pre: none. Post: constant; matches the player's two fielded creatures. Side effects: none.</remarks>
        public const int WildEngageCapPerPlayer = 2;
        private int _wildEngageCap = WildEngageCapPerPlayer;

        /// <summary>Current non-boss wild engagement cap (1 in single 1v1 mode, 2 in double 2v2 mode).</summary>
        /// <remarks>REQ: docs/design/combat.md#交戰上限. Pre: none. Post: 1 or 2. Side effects: none.</remarks>
        public int WildEngageCap => _wildEngageCap;

        /// <summary>True when this encounter is configured for 2 vs 2 double-battle engagement cap.</summary>
        /// <remarks>REQ: docs/design/combat.md#角色追隨者與雙打. Pre: none. Post: true iff WildEngageCap >= 2. Side effects: none.</remarks>
        public bool IsDoubleBattleMode => _wildEngageCap >= 2;

        /// <summary>Current co-op party size (1..4) applied to boss HP and stagger scaling (GD-10).</summary>
        /// <remarks>REQ: docs/design/multiplayer.md. Pre: none. Post: 1..4 (default 1 = solo). Side effects: none.</remarks>
        public int CoopPlayerCount { get; private set; } = 1;

        /// <summary>Updates the active co-op player count (1..4) and dynamically rescales live bosses (GD-10).</summary>
        /// <remarks>
        /// REQ: docs/design/multiplayer.md.
        /// Pre: playerCount in 1..4.
        /// Post: CoopPlayerCount == playerCount; every boss unit's MaxHp, Ailments.CoopHpScalePermille, and stagger capacity
        ///       reflect Balance.Coop scaling while preserving current HP and stagger ratios.
        /// Side effects: mutates CoopPlayerCount and live boss HP/stagger state.
        /// </remarks>
        public void SetCoopPlayerCount(int playerCount)
        {
            Contract.Requires(playerCount >= 1 && playerCount <= CoopTuning.PartySizeCount, "playerCount must be 1..4");
            if (CoopPlayerCount == playerCount)
            {
                return;
            }

            long refMs = _lastTickMs >= 0L ? _lastTickMs : 0L;
            int hpPermille = _balance.Coop.BossHpPermille(playerCount);
            var oldStaggerCaps = new int[_units.Count];
            for (int i = 0; i < _units.Count; i++)
            {
                if (_units[i].IsBoss)
                {
                    oldStaggerCaps[i] = StaggerCapacityHp(_units[i], refMs);
                }
            }

            CoopPlayerCount = playerCount;
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (!u.IsBoss)
                {
                    continue;
                }

                if (u.MasterStance != null)
                {
                    RefreshMasterUnitMaxHp(u);
                }
                else
                {
                    u.Combatant.ApplyCoopHpScalePermille(hpPermille);
                }
                u.Combatant.Ailments.CoopHpScalePermille = hpPermille;
                int oldCap = oldStaggerCaps[i];
                int newCap = StaggerCapacityHp(u, refMs);
                if (oldCap > 0 && u.StaggerGaugeMilli > 0)
                {
                    long scaled = (u.StaggerGaugeMilli * newCap + oldCap / 2) / oldCap;
                    u.StaggerGaugeMilli = Math.Clamp(scaled, 0L, (long)newCap * 1000L);
                }
            }
        }

        /// <summary>Applies authoritative co-op boss damage and advances boss enrage stages when HP crosses thresholds (GD-10).</summary>
        /// <remarks>
        /// Pre: unitId valid; damage &gt;= 0; nowMs &gt;= 0.
        /// Post: boss HP reduced by damage (clamped at 0) and UpdateBossStage evaluated.
        /// Side effects: mutates target combatant HP and boss enrage stage.
        /// </remarks>
        public int ApplyAuthoritativeBossDamage(int unitId, int damage, long nowMs)
        {
            EncounterUnit u = Get(unitId);
            int dealt = u.Combatant.ApplyAuthoritativeDamage(damage, nowMs);
            UpdateBossStage(u);
            return dealt;
        }

        /// <summary>Sets the non-boss wild engagement cap (1 for single 1 vs 1, 2 for double 2 vs 2).</summary>
        /// <remarks>
        /// REQ: docs/design/combat.md#交戰上限.
        /// Pre: cap is 1 or 2.
        /// Post: WildEngageCap == cap.
        /// Side effects: updates engagement cap for subsequent ticks.
        /// </remarks>
        public void SetWildEngageCap(int cap)
        {
            Contract.Requires(cap >= 1 && cap <= WildEngageCapPerPlayer, "wild engage cap must be 1 or 2");
            _wildEngageCap = cap;
        }

        private const float ArriveM = 0.4f;
        private const int MaxSlots = MoveCooldowns.MaxSlots;
        internal const long WanderUnscheduled = long.MinValue;

        private readonly PlanetConfig _planet;
        private readonly CombatBalance _balance;
        private readonly IEncounterSurface _surface;
        private readonly List<EncounterUnit> _units = new List<EncounterUnit>(32);
        private readonly List<EncounterUnit> _sepUnits = new List<EncounterUnit>(32);
        private readonly List<float3> _sepDirs = new List<float3>(32);
        private readonly List<EncounterUnit> _engParty = new List<EncounterUnit>(4);
        private readonly List<EncounterEvent> _events = new List<EncounterEvent>(64);
        private readonly List<AiEnemy> _enemyBuffer = new List<AiEnemy>(32);
        private readonly List<AiMoveOption> _optionBuffer = new List<AiMoveOption>(MaxSlots);
        private readonly List<PlacedField> _fields = new List<PlacedField>(16);
        private readonly int[] _overloadMastery = new int[10];
        private readonly int[] _overloadResist = new int[10];
        private enum ConfrontationState { Standoff = 0, Active = 1, Resolved = 2 }

        private sealed class ConfrontationRecord
        {
            public ConfrontationRecord(int id, ConfrontationKind kind, float3 center)
            {
                Id = id;
                Kind = kind;
                Center = center;
                State = ConfrontationState.Standoff;
                AlliedSide = -1;
            }

            public int Id { get; }
            public ConfrontationKind Kind { get; }
            public float3 Center { get; }
            public ConfrontationState State { get; set; }
            public int AlliedSide { get; set; }
        }

        private readonly List<ConfrontationRecord> _confrontations = new List<ConfrontationRecord>(4);
        private readonly List<TrainerBattleState> _trainers = new List<TrainerBattleState>(4);
        private readonly List<int> _trainerAlertGauges = new List<int>(4);
        private readonly List<AlertState> _trainerAlertStates = new List<AlertState>(4);
        private int _activeTrainer = -1;
        private BattleRing _activeBattleRing;
        private bool _playerCrouching;
        private bool _wasInCombat;
        private Pcg32 _rng;
        // Dedicated deterministic RNG stream for AI defense decisions so combat hit/crit rolls stay invariant.
        private Pcg32 _aiRng;
        private readonly int _rangeCapMm;
        private long _lastTickMs = long.MinValue;
        private PlayerVitals _player;
        private int _playerYinDefence;
        private int _playerYangDefence;
        private float3 _playerCenter;
        private float3 _playerPush;
        private DestructibleTable _objects;
        private IDestructibleIndex _objectIndex;
        private Func<float3, bool> _isNight;
        // Separate stream: object drops must not shift combat, wander, capture or creature-material rolls.
        private Pcg32 _objectRng;
        private readonly List<ObjectEvent> _objectEvents = new List<ObjectEvent>(16);
        private readonly List<DestructibleCandidate> _candidateBuffer = new List<DestructibleCandidate>(32);
        private readonly List<int> _burntBuffer = new List<int>(8);
        private bool _hasObjectFocus;
        private DestructibleCandidate _objectFocus;
        // Edge point of the focused object's hit sphere nearest the main creature, refreshed each time it decides.
        private float3 _objectAim;
        private readonly HashSet<int> _overloadedThisCombat = new HashSet<int>();
        private int _mainId = CombatAi.NoTarget;

        /// <summary>The support creature's mode (combat.md#支援模式); Free until changed.</summary>
        /// <remarks>Pre: none. Post: a defined SupportMode. Side effects: none.</remarks>
        public SupportMode SupportMode { get; private set; } = SupportMode.Free;

        /// <summary>Sets how the player's support creature fights from the next Tick on.</summary>
        /// <remarks>
        /// Pre: mode is a defined SupportMode.
        /// Post: SupportMode == mode. Focus modes hand the main's target to the support AI; all-out modes stop its
        ///       automatic block (a block already raised this tick stays until the next Tick).
        /// Side effects: none beyond the property.
        /// </remarks>
        public void SetSupportMode(SupportMode mode)
        {
            Contract.Requires(mode >= SupportMode.Free && mode <= SupportMode.FocusAllOut, "undefined support mode");
            SupportMode = mode;
        }

        private bool SupportFocuses => SupportMode == SupportMode.Focus || SupportMode == SupportMode.FocusAllOut;

        private bool SupportAllOut => SupportMode == SupportMode.FreeAllOut || SupportMode == SupportMode.FocusAllOut;
        private bool _directControl;
        private float3 _directMoveTangent;
        private float3 _directFacingTangent;
        private int _directTargetId = CombatAi.NoTarget;

        /// <summary>True when the player directly controls the main creature in combat (combat.md, Q-C55).</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool DirectControl => _directControl;

        /// <summary>Enables or disables direct player control of the main creature.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: DirectControl == enabled; when false, pending direct movement/facing/target inputs are cleared.
        /// Side effects: while DirectControl is true and an active main exists, the player character cannot be targeted.
        /// </remarks>
        public void SetDirectControl(bool enabled)
        {
            _directControl = enabled;
            if (!enabled)
            {
                _directMoveTangent = float3.zero;
                _directFacingTangent = float3.zero;
                _directTargetId = CombatAi.NoTarget;
            }
        }

        /// <summary>Sets movement, facing, and locked target for the directly controlled main creature.</summary>
        /// <remarks>
        /// Pre: moveTangent and facingTangent are finite.
        /// Post: stored for the next Tick; zero vectors leave position/facing unchanged.
        /// Side effects: none.
        /// </remarks>
        public void SetDirectInput(float3 moveTangent, float3 facingTangent, int targetId)
        {
            Contract.Requires(math.all(math.isfinite(moveTangent)) && math.all(math.isfinite(facingTangent)),
                "direct input vectors must be finite");
            _directMoveTangent = moveTangent;
            _directFacingTangent = facingTangent;
            _directTargetId = targetId;
        }

        /// <summary>Attempts to cast <paramref name="slot"/> on <paramref name="unitId"/> under direct player control.</summary>
        /// <remarks>
        /// Pre: unitId is a valid unit index; slot >= 0; nowMs >= LastTickMs.
        /// Post: returns true iff a cast was accepted (windup started or immediate resolve ran).
        /// Side effects: mutates unit cooldowns/windup, Events, and targets when windupMs == 0.
        /// </remarks>
        public bool TryDirectCast(int unitId, int slot, int targetId, long nowMs) =>
            TryDirectCast(unitId, slot, targetId, nowMs, requestPlusMove: false);

        /// <summary>Attempts to cast <paramref name="slot"/> on <paramref name="unitId"/> under direct player control, optionally as a Z-A Plus Move.</summary>
        /// <remarks>
        /// Pre: unitId is a valid unit index; slot >= 0; nowMs >= LastTickMs.
        /// Post: returns true iff a cast was accepted; consumes 1 gauge segment when Plus Move accepted (unless Overloaded).
        /// Side effects: mutates gauge, unit cooldowns/windup, Events, and targets when windupMs == 0.
        /// </remarks>
        public bool TryDirectCast(int unitId, int slot, int targetId, long nowMs, bool requestPlusMove)
        {
            Contract.Requires(unitId >= 0 && unitId < _units.Count, "unknown unit");
            Contract.Requires(slot >= 0, "slot must be non-negative");
            Contract.Requires(nowMs >= _lastTickMs, "nowMs must not precede LastTickMs");
            EncounterUnit u = _units[unitId];
            if (!u.IsActive || u.Side != EncounterSide.Player || slot >= u.Moves.Count)
            {
                return false;
            }

            bool guardAttack = u.IsBlocking && u.Combatant.CanAttackWhileBlocking;
            if (u.IsStaggered(nowMs) || u.IsGuardBroken(nowMs) || (u.IsBlocking && !guardAttack) || IsRolling(u, nowMs) ||
                u.Combatant.Ailments.IsFrozen(nowMs) || u.WindupSlot != EncounterUnit.NoWindup)
            {
                return false;
            }

            int resolvedTarget = targetId;
            if (resolvedTarget == ObjectTargetId)
            {
                if (!ObjectFocusIntact())
                {
                    resolvedTarget = CombatAi.NoTarget;
                }
            }
            else if (!IsValidEnemy(u, resolvedTarget))
            {
                resolvedTarget = CombatAi.NoTarget;
            }

            HitVolume vol = u.Volumes[slot];
            if (resolvedTarget == CombatAi.NoTarget && vol.Anchor == HitVolumeAnchor.AimPoint)
            {
                resolvedTarget = NearestValidEnemy(u);
            }

            int beforeEvents = _events.Count;
            TryCast(u, PartnerOf(u), slot, resolvedTarget, nowMs, requestPlusMove);
            return _events.Count > beforeEvents;
        }

        private int NearestValidEnemy(EncounterUnit self)
        {
            int best = CombatAi.NoTarget;
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < _units.Count; i++)
            {
                if (!IsValidEnemy(self, i))
                {
                    continue;
                }

                float d2 = math.lengthsq(_units[i].Position - self.Position);
                if (d2 < bestDistSq)
                {
                    bestDistSq = d2;
                    best = i;
                }
            }

            return best;
        }
        private long _lastCombatReviveMs = -1;

        // A field is ground-anchored and keeps the caster modifiers frozen at cast (combat.md#被動技觸發: "施放者的修正值在此刻
        // 凍結…每次場地結算都用同一份"), so it outlives its caster fainting or being recalled.
        private readonly struct PlacedField
        {
            public PlacedField(int casterId, EncounterSide side, int slot, in CastContext ctx, in HitVolume volume,
                float3 anchor, float3 forward, in FieldTimeline timeline)
            {
                CasterId = casterId;
                Side = side;
                Slot = slot;
                Ctx = ctx;
                Volume = volume;
                Anchor = anchor;
                Forward = forward;
                Timeline = timeline;
            }

            public int CasterId { get; }
            public EncounterSide Side { get; }
            public int Slot { get; }
            public CastContext Ctx { get; }
            public HitVolume Volume { get; }
            public float3 Anchor { get; }
            public float3 Forward { get; }
            public FieldTimeline Timeline { get; }
        }

        /// <summary>Number of fields still alive after the last tick (presentation and tests).</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int ActiveFieldCount => _fields.Count;

        /// <summary>Copies snapshots of all currently active ground fields into <paramref name="destination"/>.</summary>
        /// <remarks>
        /// Pre: destination != null; nowMs in CombatTime.
        /// Post: destination contains one snapshot per entry in _fields.
        /// Side effects: clears and populates destination (no heap allocation when capacity suffices).
        /// </remarks>
        public void CopyActiveFields(List<ActiveFieldSnapshot> destination, long nowMs)
        {
            Contract.Requires(destination != null, "destination list required");
            CombatTime.Require(nowMs, 0);
            destination.Clear();
            for (int i = 0; i < _fields.Count; i++)
            {
                PlacedField f = _fields[i];
                long elapsed = nowMs - f.Timeline.PlacedMs;
                long remaining = f.Timeline.LifetimeMs - elapsed;
                if (remaining < 0)
                {
                    remaining = 0;
                }

                destination.Add(new ActiveFieldSnapshot(
                    f.CasterId,
                    f.Side,
                    f.Ctx.Move.Element,
                    f.Anchor,
                    f.Volume.ReachMm * 0.001f,
                    remaining,
                    f.Timeline.LifetimeMs));
            }
        }

        /// <summary>Creates an empty encounter.</summary>
        /// <remarks>
        /// Pre: planet.Radius >= MoveGeometry.MinSupportedRadiusM; balance and surface non-null.
        /// Post: no units; combat RNG seeded from (seed, 'C') and wander RNG from (seed, 'W') so all peers replay the same rolls.
        /// Side effects: allocates buffers.
        /// </remarks>
        public Encounter(in PlanetConfig planet, CombatBalance balance, IEncounterSurface surface, ulong seed)
        {
            Contract.Requires(planet.IsValid && planet.Radius >= MoveGeometry.MinSupportedRadiusM,
                "combat needs R >= MoveGeometry.MinSupportedRadiusM");
            Contract.Requires(balance != null && surface != null, "balance and surface must not be null");
            _planet = planet;
            HazardBlocksDoor = ActiveDoorBlocked;
            _proposedDoorBlocked = ProposedDoorBlocked;
            _balance = balance;
            _surface = surface;
            _rng = new Pcg32(seed, 'C');
            _aiRng = new Pcg32(seed ^ 0x41495F5449455231UL, 0xA1E7UL);
            _objectRng = new Pcg32(seed, 'O');
            _rangeCapMm = balance.Horizon.CapMm(planet.Radius);
            PlayerOverloadGauge = new OverloadGauge(balance.OverloadGauge.Max, balance.OverloadGauge.SegmentCost);
            BossEnrageTuning enrage = balance.Enrage;
            _enrageEffects = new EffectSpec[enrage.StageCount + 1][];
            _enrageEffects[0] = Array.Empty<EffectSpec>();
            for (int stage = 1; stage <= enrage.StageCount; stage++)
            {
                _enrageEffects[stage] = new[]
                {
                    new EffectSpec(EffectType.MoveSpeedModPercent, false, default, enrage.MoveSpeedPercent(stage), 0, 1),
                    new EffectSpec(EffectType.CdModPercent, true, default, enrage.CdPercent(stage), 0, 1),
                };
            }
        }

        // Built once so a stage change during Tick does not allocate.
        private readonly EffectSpec[][] _enrageEffects;

        // REQ: combat.md#失衡與擊退. No gain while staggered, and the gauge restarts from zero, so a stagger cannot chain.
        private void AddStagger(EncounterUnit t, int sourceId, int damage, long nowMs)
        {
            t.LastDamagedMs = nowMs;
            if (t.IsStaggered(nowMs))
            {
                return;
            }

            if (t.Combatant.Ailments.IsActive(Ailment.Weighted, nowMs))
            {
                damage = (int)((long)damage * 135 / 100);
            }

            long capacityMilli = (long)StaggerCapacityHp(t, nowMs) * 1000;
            t.StaggerGaugeMilli = math.min(capacityMilli, t.StaggerGaugeMilli + (long)damage * 1000);
            if (t.StaggerGaugeMilli < capacityMilli)
            {
                return;
            }

            Stagger(t, sourceId, nowMs);
        }

        /// <summary>Player-side Z-A overload gauge (0..Max, segmented for Plus Moves).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public OverloadGauge PlayerOverloadGauge { get; }

        /// <summary>Active in-place trainer battle ring, or default(IsActive == false) outside trainer battles.</summary>
        /// <remarks>Pre: none. Post: IsActive == HasActiveTrainerBattle. Side effects: none.</remarks>
        public BattleRing ActiveBattleRing => _activeBattleRing;

        /// <summary>Whether the player character is currently crouching for PLA stealth.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool IsPlayerCrouching => _playerCrouching;

        /// <summary>Reports whether the player character is crouching for PLA 3-stage alert stealth.</summary>
        /// <remarks>Pre: none. Post: IsPlayerCrouching == crouching. Side effects: stores crouch state.</remarks>
        public void SetPlayerCrouching(bool crouching) => _playerCrouching = crouching;

        private void Stagger(EncounterUnit t, int sourceId, long nowMs) =>
            StaggerWithDuration(t, sourceId, _balance.Stagger.DurationMs, nowMs);

        private void StaggerWithDuration(EncounterUnit t, int sourceId, int durationMs, long nowMs)
        {
            t.StaggerGaugeMilli = 0;
            t.StaggeredUntilMs = nowMs + System.Math.Max(1, durationMs);
            _events.Add(new EncounterEvent(EncounterEventKind.Staggered, sourceId, t.Id, 0, 0));
            if (t.WindupSlot != EncounterUnit.NoWindup)
            {
                CancelWindup(t, nowMs);
            }
        }

        // REQ: combat.md#完美閃避 — the attacker staggers outright; a fainted, recalled or already staggered attacker is
        // left alone (a field can outlive its caster).
        private void StaggerAttacker(int attackerId, int dodgerId, long nowMs)
        {
            if (attackerId < 0 || attackerId >= _units.Count)
            {
                return;
            }

            EncounterUnit a = _units[attackerId];
            if (a.IsActive && !a.IsStaggered(nowMs))
            {
                Stagger(a, dodgerId, nowMs);
            }
        }

        // REQ: combat.md#格擋. Support auto-blocks while an enemy windup has picked it as the target (Q-C56) and it is not
        // itself winding up — dropping its own attack for every incoming windup would leave the support idle. All-out
        // support modes never block (Q-C60).
        private void UpdateBlocking(long nowMs, int dtMs)
        {
            for (int i = 0; i < _units.Count; i++)
            {
                _units[i].IsBlocking = false;
            }

            for (int i = 0; i < _units.Count && !SupportAllOut; i++)
            {
                EncounterUnit w = _units[i];
                if (w.Side != EncounterSide.Wild || !w.IsActive || w.WindupSlot == EncounterUnit.NoWindup ||
                    w.WindupTargetId < 0 || w.WindupTargetId >= _units.Count)
                {
                    continue;
                }

                EncounterUnit t = _units[w.WindupTargetId];
                if (t.Side == EncounterSide.Player && !IsMain(t) && t.WindupSlot == EncounterUnit.NoWindup)
                {
                    t.IsBlocking = true;
                }
            }

            UpdateComputerAiDefense(nowMs, dtMs);

            BlockTuning b = _balance.Block;
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                bool player = u.Side == EncounterSide.Player;
                if (!player && u.AiTier == ComputerAiTier.Wild && u.StanceGaugeMilli == 0)
                {
                    continue;
                }

                if (IsRolling(u, nowMs) && u.WindupSlot != EncounterUnit.NoWindup)
                {
                    // Q-C58: rolling out of a windup abandons it with the cooldown refunded. Done here, not in TryRoll,
                    // so the Interrupted event lands in this tick's Events instead of being cleared by it.
                    CancelWindup(u, nowMs);
                }

                bool blocking = u.IsActive && !u.IsGuardBroken(nowMs) && !IsRolling(u, nowMs) &&
                    (player ? (IsMain(u) ? u.BlockHeld : u.IsBlocking) : u.IsBlocking);
                u.IsBlocking = blocking;
                if (blocking)
                {
                    u.LastBlockingMs = nowMs;
                    if (u.WindupSlot != EncounterUnit.NoWindup && !u.WindupIsGuardAttack)
                    {
                        // Q-C56: no casting while blocking unless wielding sword+shield for a half-damage guard-attack.
                        CancelWindup(u, nowMs);
                    }
                }
                else if (u.StanceGaugeMilli > 0 && nowMs - u.LastBlockingMs >= b.StanceRegenDelayMs)
                {
                    long drain = (long)b.CapacityHp(u.Combatant.MaxHp) * b.StanceRegenPermillePerS * dtMs / 1000;
                    u.StanceGaugeMilli = math.max(0L, u.StanceGaugeMilli - drain);
                }
            }
        }

        // Same rule as Tick's AI role: with no main reported, every player unit acts as a main.
        private bool IsMain(EncounterUnit u) => _mainId == CombatAi.NoTarget || u.Id == _mainId;

        private bool IsRolling(EncounterUnit u, long nowMs) =>
            nowMs >= u.RollStartedAtMs && nowMs - u.RollStartedAtMs < _balance.CreatureRoll.DurationMs;

        private bool IsPerfectBlock(EncounterUnit t, long nowMs)
        {
            if (!t.IsActive || t.IsGuardBroken(nowMs))
            {
                return false;
            }

            if (t.Side == EncounterSide.Player && IsMain(t))
            {
                return t.IsBlocking && nowMs >= t.BlockPressedAtMs &&
                    nowMs - t.BlockPressedAtMs <= _balance.Block.PerfectWindowMs;
            }

            return t.Side == EncounterSide.Wild && t.AiTier != ComputerAiTier.Wild && t.IsInCounterStance(nowMs);
        }

        // REQ: combat.md#格擋 (Q-C59): a perfect block returns reflect_percent of the move's damage, settled with the
        // attacker's own resist, and that damage fills the attacker's stagger gauge like any hit. A field can outlive
        // its caster, so an inactive attacker takes nothing.
        private void Reflect(int attackerId, int blockerId, int slot, in CastContext ctx, int percent, long nowMs)
        {
            if (percent <= 0 || attackerId < 0 || attackerId >= _units.Count || !_units[attackerId].IsActive)
            {
                return;
            }

            EncounterUnit a = _units[attackerId];
            int dealt = a.Combatant.ReceiveReflect(ctx, percent, nowMs);
            UpdateBossStage(a);
            _events.Add(new EncounterEvent(EncounterEventKind.Reflected, blockerId, attackerId, slot, dealt));
            if (a.Combatant.IsFainted)
            {
                _events.Add(new EncounterEvent(EncounterEventKind.Faint, blockerId, attackerId, slot, 0));
                return;
            }

            if (dealt > 0)
            {
                AddStagger(a, blockerId, dealt, nowMs);
            }
        }

        private void AddStance(EncounterUnit t, int sourceId, int preBlockDamage, long nowMs)
        {
            if (t.Combatant.Ailments.IsActive(Ailment.Sunder, nowMs))
            {
                preBlockDamage = (int)((long)preBlockDamage * 135 / 100);
            }

            BlockTuning b = _balance.Block;
            long capacityMilli = (long)b.CapacityHp(t.Combatant.MaxHp) * 1000;
            t.StanceGaugeMilli = math.min(capacityMilli, t.StanceGaugeMilli + (long)preBlockDamage * 1000);
            if (t.StanceGaugeMilli < capacityMilli)
            {
                return;
            }

            t.StanceGaugeMilli = 0;
            t.GuardBrokenUntilMs = nowMs + b.GuardBreakMs;
            t.IsBlocking = false;
            _events.Add(new EncounterEvent(EncounterEventKind.GuardBroken, sourceId, t.Id, 0, 0));
            if (t.WindupSlot != EncounterUnit.NoWindup)
            {
                CancelWindup(t, nowMs);
            }
        }

        // REQ: combat.md#失衡與擊退 — armor's 失衡值 (stagger_capacity_mod_percent) scales the gauge, summed then applied
        // once with the shared relative-percent clamp like every other relative modifier.
        private int StaggerCapacityHp(EncounterUnit u, long nowMs)
        {
            int baseCap = u.IsBoss
                ? _balance.Coop.ScaleBossStaggerCapacity(_balance.Stagger.CapacityHp(u.Combatant.SoloMaxHp), CoopPlayerCount)
                : _balance.Stagger.CapacityHp(u.Combatant.MaxHp);
            return EffectMath.ApplyPercent(baseCap,
                u.Combatant.StaggerCapacityPercent(nowMs), _balance.Effects);
        }

        /// <summary>Normalized stagger gauge fraction in [0, 1] for unit <paramref name="unitId"/> at <paramref name="nowMs"/>.</summary>
        /// <remarks>
        /// Pre: <paramref name="unitId"/> indexes Units; <paramref name="nowMs"/> &gt;= 0.
        /// Post: 1f while staggered; otherwise gauge / capacity clamped to [0, 1].
        /// Side effects: none.
        /// </remarks>
        public float UnitStaggerFraction(int unitId, long nowMs)
        {
            Contract.Requires(unitId >= 0 && unitId < _units.Count, "unknown unit");
            Contract.Requires(nowMs >= 0, "nowMs must be >= 0");
            EncounterUnit u = _units[unitId];
            if (u.IsStaggered(nowMs))
            {
                return 1f;
            }

            long capMilli = Math.Max(1L, (long)StaggerCapacityHp(u, nowMs) * 1000L);
            return math.clamp(u.StaggerGaugeMilli / (float)capMilli, 0f, 1f);
        }

        // REQ: combat.md#格擋 — armor's 格擋減免率 adds percentage points to the base / shield block value (a special
        // shield's own, lower value; Q-A41). The block itself
        // saturates at 100 %; only the excess goes to the perfect-block reflect, as extra percent of the move's damage.
        private int BlockTotalPermille(EncounterUnit t, long nowMs)
        {
            int basePermille = t.Combatant.HasShield ? _balance.Block.ShieldPermilleFor(t.Combatant.ShieldTrait)
                : _balance.Block.BasePermille;
            long total = basePermille + t.Combatant.BlockReductionDelta(nowMs) * 10;
            return total < 0 ? 0 : total > 2000 ? 2000 : (int)total;
        }

        // REQ: combat.md#格擋 (Q-A41) — a planted pavise stops a hit from its front cone completely. The direction is taken
        // from the attacker, not the volume anchor: an aimed volume lands on the holder and has no direction. The stance
        // gauge still takes the pre-block damage, so a pavise can be broken.
        private int PlantedBlockPermille(ShieldTrait trait, int blockTotal, int casterId, float3 anchor, float3 holderPos,
            float3 holderForward)
        {
            if (trait != ShieldTrait.Planted || blockTotal >= 1000)
            {
                return blockTotal;
            }

            float3 from = casterId >= 0 && casterId < _units.Count && _units[casterId].IsActive ? _units[casterId].Position
                : anchor;
            float3 up = Up(holderPos);
            float3 to = from - holderPos;
            to -= math.dot(to, up) * up;
            float3 face = holderForward - math.dot(holderForward, up) * up;
            // A blow from straight above, or a holder with no facing, meets the face of the shield.
            if (math.lengthsq(to) < 1e-8f || math.lengthsq(face) < 1e-8f)
            {
                return 1000;
            }

            float cosHalf = math.cos(math.radians(_balance.Block.PlantedFrontHalfAngleDeg));
            return math.dot(math.normalize(to), math.normalize(face)) >= cosHalf ? 1000 : blockTotal;
        }

        // REQ: combat.md#格擋 (Q-A41) — percent of a blocked move's damage returned to its attacker. A perfect block returns
        // reflect_percent (mirror_reflect_percent for a mirror shield against a projectile) plus the block value above
        // 100 %; a spiked shield adds thorns_percent on every blocked hit, perfect or not.
        private int BlockReturnPercent(ShieldTrait trait, bool perfectBlock, bool projectile, int blockTotal)
        {
            BlockTuning b = _balance.Block;
            int percent = 0;
            if (perfectBlock)
            {
                percent = (trait == ShieldTrait.Mirror && projectile ? b.MirrorReflectPercent : b.ReflectPercent) +
                    math.max(0, blockTotal - 1000) / 10;
            }

            if (trait == ShieldTrait.Thorns)
            {
                percent += b.ThornsPercent;
            }

            return math.min(1000, percent);
        }

        // REQ: crafting.md#武器數值模型 (Q-A42) — a flail lowers the block value it meets, a pavise's full front block included.
        private int PierceBlock(WeaponTrait trait, int blockTotal)
        {
            if (trait != WeaponTrait.BlockPierce)
            {
                return blockTotal;
            }

            return math.max(0, blockTotal - _balance.WeaponTraits.BlockPiercePoints * 10);
        }

        // REQ: crafting.md#武器數值模型 (Q-A42) — a sling fills the stagger gauge faster; the damage dealt is unchanged.
        private int WeaponStaggerDamage(WeaponTrait trait, int damage)
        {
            if (trait != WeaponTrait.StaggerBoost)
            {
                return damage;
            }

            long boosted = (long)damage * (100 + _balance.WeaponTraits.StaggerBonusPercent) / 100;
            return boosted > int.MaxValue ? int.MaxValue : (int)boosted;
        }

        // REQ: crafting.md#武器數值模型 (Q-A42) — a sickle / scythe hit may add a bleed stack worth bleed_tick_percent of the
        // hit per second. Rolled on the encounter stream only for bleed casts, so other casts keep their roll order.
        private void TryBleed(EncounterUnit t, int damage, long nowMs) => TryBleed(t.Combatant, damage, nowMs);

        private void TryBleed(Combatant target, int damage, long nowMs)
        {
            WeaponTraitTuning w = _balance.WeaponTraits;
            if (w.BleedChancePercent == 0 || !HitResolver.RollEffectChance(w.BleedChancePercent, ref _rng))
            {
                return;
            }

            int perTick = (int)math.max(1L, (long)damage * w.BleedTickPercent / 100);
            target.Ailments.AddBleed(perTick, w.BleedDurationMs, w.BleedMaxStacks, nowMs);
        }

        // REQ: crafting.md#武器數值模型 (Q-A42) — a harpoon hit pulls a non-boss target toward the caster (replacing its
        // knockback), stopping where the two collision radii touch: Separate would push a deeper pull back out anyway.
        private void PullTowardCaster(EncounterUnit t, int casterId)
        {
            int pullMm = _balance.WeaponTraits.PullMm;
            if (t.IsBoss || pullMm == 0)
            {
                return;
            }

            float3 casterPos;
            float casterRadius;
            if (casterId == PlayerCharacterId)
            {
                casterPos = _playerCenter;
                casterRadius = _balance.Collision.CharacterMm * 0.001f;
            }
            else if (casterId >= 0 && casterId < _units.Count && _units[casterId].IsActive)
            {
                casterPos = _units[casterId].Position;
                casterRadius = _units[casterId].CollisionRadiusM;
            }
            else
            {
                return;
            }

            float3 up = Up(t.Position);
            float gapM = ArcM(up, Up(casterPos), _planet.Radius) - t.CollisionRadiusM - casterRadius;
            float pullM = math.min(pullMm * 0.001f, gapM);
            if (pullM <= 0f)
            {
                return;
            }

            float3 toward = Tangent(up, casterPos - t.Position, t.Forward);
            float step = pullM / _planet.Radius;
            PlaceIfAllowed(t, math.normalize(up * math.cos(step) + toward * math.sin(step)));
        }

        // REQ: combat.md#格擋 — block.move_speed_permille while blocking; a planted pavise does not move (Q-A41).
        private int BlockMoveSpeedPermille(EncounterUnit u)
        {
            if (!u.IsBlocking)
            {
                return 1000;
            }

            return u.Combatant.ShieldTrait == ShieldTrait.Planted ? 0 : _balance.Block.MoveSpeedPermille;
        }

        private void DrainStagger(EncounterUnit u, long nowMs, int dtMs)
        {
            StaggerTuning s = _balance.Stagger;
            if (u.StaggerGaugeMilli <= 0 || nowMs - u.LastDamagedMs < s.RegenDelayMs)
            {
                return;
            }

            long drain = (long)StaggerCapacityHp(u, nowMs) * s.RegenPermillePerS * dtMs / 1000;
            u.StaggerGaugeMilli = math.max(0L, u.StaggerGaugeMilli - drain);
        }

        // REQ: combat.md#失衡與擊退. Pushed away from the volume's anchor (the caster for caster-anchored moves, the
        // impact point for aimed ones); sea and building rules are the same as for any other displacement.
        internal void Knockback(EncounterUnit t, float3 anchor, float3 forward, int damage, long nowMs = 0)
        {
            StaggerTuning s = _balance.Stagger;
            if (t.IsBoss || s.KnockbackMm == 0 ||
                (long)damage * 1000 < (long)s.KnockbackHpPermille * t.Combatant.MaxHp)
            {
                return;
            }

            float3 up = Up(t.Position);
            float3 away = Tangent(up, t.Position - anchor, forward);
            float step = s.KnockbackMm * 0.001f / _planet.Radius;
            if (nowMs >= 0 && t.Combatant.Ailments.IsActive(Ailment.Turbulent, nowMs))
            {
                step *= 1.8f;
            }

            if (ImpartMomentum(t, away * (step * _planet.Radius))) return;
            PlaceIfAllowed(t, math.normalize(up * math.cos(step) + away * math.sin(step)));
        }

        // REQ: combat.md#BOSS-階段. Stages only advance; the layer replaces (not stacks on) the previous stage's.
        private void UpdateBossStage(EncounterUnit u)
        {
            if (!u.IsBoss || u.Combatant.Hp <= 0)
            {
                return;
            }

            int stage = _balance.Enrage.StageFor(u.Combatant.Hp, u.Combatant.MaxHp);
            if (stage <= u.BossStage)
            {
                return;
            }

            u.BossStage = stage;
            u.Combatant.Book.SetPhaseEffects(_enrageEffects[stage]);
        }

        private void ApplySunderDamage(EncounterUnit u, long nowMs)
        {
            int sunderDmg = u.Combatant.Ailments.ComputeSunderDamage(
                u.Combatant.EffectiveResistPercent(Element.Metal, nowMs),
                u.Combatant.Core.YangDef);
            int dealt = u.Combatant.ApplyDirectDamage(sunderDmg, nowMs);
            UpdateBossStage(u);
            _events.Add(new EncounterEvent(EncounterEventKind.Hit, u.Id, u.Id, 0, dealt));
            if (u.Combatant.IsFainted)
            {
                _events.Add(new EncounterEvent(EncounterEventKind.Faint, u.Id, u.Id, 0, 0));
                if (u.Side == EncounterSide.Player)
                {
                    OnPlayerSideUnitFainted(nowMs);
                }
            }
        }

        private void UpdateUnitAilments(EncounterUnit u, long nowMs)
        {
            AilmentBook ailments = u.Combatant.Ailments;
            int woodResist = ailments.IsActive(Ailment.Toxin, nowMs) ? u.Combatant.EffectiveResistPercent(Element.Wood, nowMs) : 0;
            int fireResist = ailments.IsActive(Ailment.Burn, nowMs) ? u.Combatant.EffectiveResistPercent(Element.Fire, nowMs) : 0;
            int thunderResist = ailments.IsActive(Ailment.Shock, nowMs) ? u.Combatant.EffectiveResistPercent(Element.Thunder, nowMs) : 0;
            AilmentStepResult step = ailments.Step(
                nowMs,
                u.Combatant.MaxHp,
                woodResist,
                fireResist,
                thunderResist,
                u.Combatant.Core.YangDef,
                u.Combatant.Core.YinDef);

            if (step.TotalDamage > 0)
            {
                int dealt = u.Combatant.ApplyDirectDamage(step.TotalDamage, nowMs);
                UpdateBossStage(u);
                _events.Add(new EncounterEvent(EncounterEventKind.Hit, u.Id, u.Id, 0, dealt));
                if (u.Combatant.IsFainted)
                {
                    _events.Add(new EncounterEvent(EncounterEventKind.Faint, u.Id, u.Id, 0, 0));
                    if (u.Side == EncounterSide.Player)
                    {
                        OnPlayerSideUnitFainted(nowMs);
                    }

                    return;
                }
            }

            if (step.ShockPulse)
            {
                if (u.WindupSlot != EncounterUnit.NoWindup && u.WindupDurationMs >= AilmentTuning.ShockInterruptWindupMs)
                {
                    CancelWindup(u, nowMs);
                }

                if (_playerMasterMode && u.Id == SelectedPlayerUnitId() &&
                    _playerWindupSlot != EncounterUnit.NoWindup &&
                    _playerWindupDurationMs >= AilmentTuning.ShockInterruptWindupMs)
                {
                    CancelPlayerWindup(nowMs);
                }

                // Chain lightning to nearby same-side units that are Soaked or Shocked (expanded to 7 m in storms).
                float3 uDir = Up(u.Position);
                bool stormExpanded = step.ShockChainExpanded || IsStormWeatherAt(uDir, nowMs);
                float chainRadius = stormExpanded
                    ? AilmentTuning.ExpandedShockChainRadiusM
                    : AilmentTuning.DefaultAilmentRadiusM;
                if (step.ShockChainExpanded)
                {
                    _events.Add(new EncounterEvent(EncounterEventKind.AilmentReaction, u.Id, u.Id,
                        (int)AilmentReactionKind.HighVoltageConduction, 0));
                }

                for (int i = 0; i < _units.Count; i++)
                {
                    EncounterUnit other = _units[i];
                    if (other.Id == u.Id || !other.IsActive || other.Side != u.Side)
                    {
                        continue;
                    }

                    if (!other.Combatant.Ailments.IsActive(Ailment.Soaked, nowMs)
                        && !other.Combatant.Ailments.IsActive(Ailment.Shock, nowMs)
                        && !stormExpanded)
                    {
                        continue;
                    }

                    if (ArcM(uDir, Up(other.Position), _planet.Radius) <= chainRadius)
                    {
                        _chemistry.RecordConductionArc(u.Position, other.Position, 1, nowMs);
                        int chainDmg = other.Combatant.ApplyDirectDamage(Math.Max(1, step.ShockDamage), nowMs);
                        UpdateBossStage(other);
                        _events.Add(new EncounterEvent(EncounterEventKind.Hit, u.Id, other.Id, 0, chainDmg));
                        if (other.Combatant.IsFainted)
                        {
                            _events.Add(new EncounterEvent(EncounterEventKind.Faint, u.Id, other.Id, 0, 0));
                            if (other.Side == EncounterSide.Player)
                            {
                                OnPlayerSideUnitFainted(nowMs);
                            }
                        }
                    }
                }
            }
        }

        private void EmitAilmentEvents(int sourceId, EncounterUnit target, in AilmentActionResult ar, long nowMs)
        {
            if (ar.Triggered)
            {
                int freezeFlag = ar.TriggeredAilment == Ailment.Frostbite && target.Combatant.Ailments.IsFrozen(nowMs) ? 1 : 0;
                _events.Add(new EncounterEvent(EncounterEventKind.AilmentTriggered, sourceId, target.Id,
                    (int)ar.TriggeredAilment, freezeFlag));
            }

            if (ar.Reaction != AilmentReactionKind.None)
            {
                _events.Add(new EncounterEvent(EncounterEventKind.AilmentReaction, sourceId, target.Id,
                    (int)ar.Reaction, ar.BonusDamage));
                if (ar.Reaction == AilmentReactionKind.Shatter || ar.Reaction == AilmentReactionKind.MeltBurst ||
                    ar.Reaction == AilmentReactionKind.ToxicIgnition || ar.Reaction == AilmentReactionKind.LightShadowClash ||
                    ar.Reaction == AilmentReactionKind.HeavySlam)
                {
                    _chemistry.RecordBurst(target.Position, ar.BonusElement, ar.Reaction, 2.5f, nowMs);
                }
            }
        }

        private void EmitPlayerAilmentEvents(int sourceId, in AilmentActionResult ar, long nowMs)
        {
            if (ar.Triggered)
            {
                int freezeFlag = ar.TriggeredAilment == Ailment.Frostbite && _playerCombatant.Ailments.IsFrozen(nowMs) ? 1 : 0;
                _events.Add(new EncounterEvent(EncounterEventKind.AilmentTriggered, sourceId, PlayerCharacterId,
                    (int)ar.TriggeredAilment, freezeFlag));
            }

            if (ar.Reaction != AilmentReactionKind.None)
            {
                _events.Add(new EncounterEvent(EncounterEventKind.AilmentReaction, sourceId, PlayerCharacterId,
                    (int)ar.Reaction, ar.BonusDamage));
                if (ar.Reaction == AilmentReactionKind.Shatter || ar.Reaction == AilmentReactionKind.MeltBurst ||
                    ar.Reaction == AilmentReactionKind.ToxicIgnition || ar.Reaction == AilmentReactionKind.LightShadowClash ||
                    ar.Reaction == AilmentReactionKind.HeavySlam)
                {
                    _chemistry.RecordBurst(_playerCenter, ar.BonusElement, ar.Reaction, 2.5f, nowMs);
                }
            }
        }

        private void SpreadAilments(EncounterUnit source, int casterId, in CastContext ctx, long nowMs) =>
            SpreadAilmentsFrom(source.Id, source.Position, source.Side, source.Combatant.Ailments, ctx, nowMs);

        private void SpreadAilmentsFrom(int excludeUnitId, float3 position, EncounterSide side,
            AilmentBook sourceAilments, in CastContext ctx, long nowMs)
        {
            float3 srcDir = Up(position);
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit other = _units[i];
                if (other.Id == excludeUnitId || !other.IsActive || other.Side != side)
                {
                    continue;
                }

                if (ArcM(srcDir, Up(other.Position), _planet.Radius) > AilmentTuning.DefaultAilmentRadiusM)
                {
                    continue;
                }

                SpreadSingleAilment(sourceAilments, other, Ailment.Burn, ctx, nowMs);
                SpreadSingleAilment(sourceAilments, other, Ailment.Soaked, ctx, nowMs);
                SpreadSingleAilment(sourceAilments, other, Ailment.Frostbite, ctx, nowMs);
                SpreadSingleAilment(sourceAilments, other, Ailment.Toxin, ctx, nowMs);
                SpreadSingleAilment(sourceAilments, other, Ailment.Shock, ctx, nowMs);
            }
        }

        private static void SpreadSingleAilment(AilmentBook sourceAilments, EncounterUnit target, Ailment ailment,
            in CastContext ctx, long nowMs)
        {
            if (!sourceAilments.IsActive(ailment, nowMs))
            {
                return;
            }

            Element elem = AilmentTuning.ElementOf(ailment);
            int resist = target.Combatant.EffectiveResistPercent(elem, nowMs);
            target.Combatant.Ailments.ApplyBuildup(
                ailment, 50, resist, 0, false, false, 1000, 1000,
                ctx.MasteryPercent, ctx.Attack, ctx.AttackerLevelPpm, target.Combatant.MaxHp, nowMs);
        }

        /// <summary><see cref="ObjectEvent.SourceId"/> of an object that burnt out on its own.</summary>
        /// <remarks>Pre: none. Post: constant; never a unit id. Side effects: none.</remarks>
        public const int NoSource = -1;

        private Func<float3, float> _terrainMoveSpeedMultiplier;
        private Func<float3, float, bool> _isInsideSettlement;
        private Func<float3, float3, float3> _routeVia;
        private WeatherProfile _weather = WeatherProfiles.Clear;
        private Func<float3, long, WeatherProfile> _weatherProvider;
        /// <summary>Whether the player is off the ground and outside water for Heavy Slam.</summary>
        /// <remarks>Pre: update before combat. Post: used by subsequent hits. Side effects: none.</remarks>
        public bool PlayerAirborne { get; set; }

        private float _playerMoveSpeedMs = 5.0f;
        private Func<float3, bool> _grassCoverAt;
        private Func<float3, float3, bool> _treeCoverBetween;
        private int _partyDetectionPermille = 1000;
        private bool _preventWildEscape;
        private bool _wildProactiveAggroSuppressed;

        /// <summary>True when wild creatures on this planet are prevented from proactively aggroing (homestead Guardian BOSS peace).</summary>
        /// <remarks>REQ: docs/design/lobby-meta.md#星球家園系統. Pre: none. Post: boolean state. Side effects: none.</remarks>
        public bool WildProactiveAggroSuppressed => _wildProactiveAggroSuppressed;

        /// <summary>Suppresses or restores proactive territory aggro for wild creatures on this planet.</summary>
        /// <remarks>
        /// REQ: docs/design/lobby-meta.md#星球家園系統 — while the captured Guardian BOSS is stationed on a Homestead
        /// planet, wild creatures never proactively aggro (manual provoke/hit still starts combat); withdrawing the BOSS
        /// immediately restores normal wild aggro.
        /// Pre: none.
        /// Post: WildProactiveAggroSuppressed == suppressed; when suppressed is true, any unengaged/unprovoked wilds
        ///       immediately clear WantsEngage.
        /// Side effects: updates _wildProactiveAggroSuppressed and clears WantsEngage on idle wilds when suppressed.
        /// </remarks>
        public void SetWildProactiveAggroSuppressed(bool suppressed)
        {
            _wildProactiveAggroSuppressed = suppressed;
            if (!suppressed)
            {
                return;
            }

            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (u.Side == EncounterSide.Wild && !u.Engaged && !u.Provoked)
                {
                    u.WantsEngage = false;
                }
            }
        }

        /// <summary>Maximum ground speed (m/s) that still qualifies as stationary/slow-moving for grass or fog stealth.</summary>
        /// <remarks>Pre: none. Post: constant &gt; 0. Side effects: none.</remarks>
        public const float SlowStealthSpeedThresholdMs = 2.0f;

        /// <summary>Sets a deterministic check answering whether a body at <c>(direction, clearanceM)</c> overlaps an inhabited settlement.</summary>
        /// <remarks>
        /// REQ: docs/design/planet-world.md#道路與建築, docs/design/planet-world.md#聚落安全區,
        /// docs/design/creature-ecology.md, docs/design/trainer-battles.md —
        /// wild creatures cannot enter settlements or chase/target/damage player parties inside them, and
        /// environmental hazards (lightning, fire/blasts, earthquakes/lava) deal no damage inside them.
        /// Scripted trainer battles and PvP ArenaMatch are unaffected.
        /// Pre: isInsideSettlement may be null (clears settlement check); otherwise pure and deterministic for (direction, clearanceM).
        /// Post: subsequent wander target draws, steering, dashes, separation, engagement, combat resolution and
        ///       environmental hazards enforce settlement safe-zone rules.
        /// Side effects: stores the callback.
        /// </remarks>
        public void SetSettlementCheck(Func<float3, float, bool> isInsideSettlement)
        {
            _isInsideSettlement = isInsideSettlement;
        }

        private bool IsInSafeSettlement(float3 worldPosition, float bodyRadiusM = 0f) =>
            _isInsideSettlement != null && _isInsideSettlement(Up(worldPosition), bodyRadiusM);

        /// <summary>Sets where the player's creatures aim on their way to a destination (a gate before a wall).</summary>
        /// <remarks>
        /// REQ: docs/design/settlement-structures.md#城牆 (宙獸移動要認得城門).
        /// Pre: via may be null (straight steering); otherwise pure and deterministic for (unit ground direction,
        ///      destination direction), returning a non-zero direction. Return the exact origin to wait for reopening.
        /// Post: subsequent player-side steering heads for via(from, destination) instead of the destination; arrival is
        ///       still judged on the destination. Wild steering is unchanged.
        /// Side effects: stores the callback.
        /// </remarks>
        public void SetRouteWaypoint(Func<float3, float3, float3> via)
        {
            _routeVia = via;
        }

        /// <summary>Sets a deterministic terrain move-speed multiplier queried at each unit's ground direction.</summary>
        /// <remarks>
        /// REQ: docs/design/planet-world.md#地貌行動影響.
        /// Pre: multiplierAt may be null (resets to 1.0); when non-null, returns a finite value &gt; 0.
        /// Post: subsequent Steer steps scale creature movement speed by the returned factor.
        /// Side effects: stores the callback.
        /// </remarks>
        public void SetTerrainMoveSpeedMultiplier(Func<float3, float> multiplierAt)
        {
            _terrainMoveSpeedMultiplier = multiplierAt;
        }

        /// <summary>Sets a uniform active weather profile for the encounter.</summary>
        /// <remarks>
        /// REQ: docs/design/planet-world.md#天氣影響.
        /// Pre: <paramref name="weather"/> is a valid <see cref="WeatherProfile"/> from <see cref="WeatherProfiles"/>.
        /// Post: clears any dynamic weather provider and applies <paramref name="weather"/> until changed.
        /// Side effects: updates weather state.
        /// </remarks>
        public void SetWeather(in WeatherProfile weather)
        {
            Contract.Requires(weather.CreatureMoveSpeedMultiplier > 0f && weather.AdaptedCreatureMoveSpeedMultiplier > 0f
                && weather.TerritoryRadiusPermille > 0, "weather profile must be valid");
            _weatherProvider = null;
            _weather = weather;
        }

        /// <summary>Sets a deterministic dynamic weather provider queried by ground direction and simulation time.</summary>
        /// <remarks>
        /// REQ: docs/design/planet-world.md#天氣影響.
        /// Pre: <paramref name="weatherAt"/> may be null (reverts to uniform <see cref="SetWeather"/> profile).
        /// Post: subsequent ticks and casts query <paramref name="weatherAt"/> at the unit's ground direction and nowMs.
        /// Side effects: stores the callback.
        /// </remarks>
        public void SetWeatherProvider(Func<float3, long, WeatherProfile> weatherAt)
        {
            _weatherProvider = weatherAt;
        }

        /// <summary>Sets the rule-layer lookup for intact grass cover.</summary>
        /// <remarks>
        /// REQ: docs/design/destructibles.md#碰撞.
        /// Pre: grassCoverAt may be null (no grass); otherwise deterministic for a unit ground direction and current destroyed set.
        /// Post: subsequent ticks halve detection distance for slow-moving players and allies in grass or fog; grass and fog
        ///       enable the same concealment effect and do not compound. Existing engagements and provocation are unchanged.
        /// Side effects: stores the callback; Tick queries it once per slow-moving player or active ally.
        /// </remarks>
        public void SetGrassCoverProvider(Func<float3, bool> grassCoverAt)
        {
            _grassCoverAt = grassCoverAt;
        }

        /// <summary>Sets the rule-layer lookup for an intact tree screening an intruder from an observer.</summary>
        /// <remarks>
        /// REQ: docs/design/planet-world.md#地貌行動影響 (樹後隱蔽).
        /// Pre: treeCoverBetween may be null (no trees); otherwise deterministic for (observer, intruder) world points and the
        ///      current destroyed set.
        /// Post: subsequent ticks halve a wild unit's detection distance for a slow-moving player or ally that a tree hides
        ///       from that unit; tree, grass and fog cover do not compound. Existing engagements and provocation are unchanged.
        /// Side effects: stores the callback; Tick queries it only for an intruder inside the full detection distance.
        /// </remarks>
        public void SetTreeCoverProvider(Func<float3, float3, bool> treeCoverBetween)
        {
            _treeCoverBetween = treeCoverBetween;
        }

        /// <summary>Updates the player character's current ground speed (m/s) for grass and fog stealth checks.</summary>
        /// <remarks>
        /// REQ: docs/design/planet-world.md#天氣影響.
        /// Pre: <paramref name="speedMs"/> &gt;= 0 and finite.
        /// Post: stored speed is used on subsequent ticks to evaluate slow-moving grass or fog stealth.
        /// Side effects: updates stored player speed.
        /// </remarks>
        public void SetPlayerMoveSpeedMs(float speedMs)
        {
            Contract.Requires(math.isfinite(speedMs) && speedMs >= 0f, "speedMs must be finite and >= 0");
            _playerMoveSpeedMs = speedMs;
        }

        /// <summary>
        /// Configures team field-utility modifiers for wild territory detection (<c>party_stealth</c>) and escape prevention (<c>prevent_escape</c>).
        /// </summary>
        /// <remarks>
        /// REQ: docs/design/field-utilities.md.
        /// Pre: <paramref name="partyDetectionPermille"/> in 100..1000.
        /// Post: subsequent ticks scale wild territory radius by <paramref name="partyDetectionPermille"/>/1000 and extend disengage range when <paramref name="preventWildEscape"/> is true.
        /// Side effects: updates stored field-utility modifiers.
        /// </remarks>
        public void SetExplorationUtilityModifiers(int partyDetectionPermille, bool preventWildEscape)
        {
            Contract.Requires(partyDetectionPermille >= 100 && partyDetectionPermille <= 1000,
                "partyDetectionPermille must be 100..1000");
            _partyDetectionPermille = partyDetectionPermille;
            _preventWildEscape = preventWildEscape;
        }

        /// <summary>
        /// Forces all currently engaged non-boss wild units to disengage (<c>quick_escape</c>).
        /// </summary>
        /// <remarks>
        /// REQ: docs/design/field-utilities.md.
        /// Pre: none.
        /// Post: non-boss, non-trainer active wild units have Engaged=false and Provoked=false; boss and trainer-owned units
        ///       remain unchanged (a trainer battle cannot be escaped, trainer-battles.md). Returns true iff at least one unit disengaged.
        /// Side effects: mutates wild engagement flags.
        /// </remarks>
        public bool ForceDisengageAllWild()
        {
            bool disengagedAny = false;
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit w = _units[i];
                if (w.Side == EncounterSide.Wild && w.IsActive && !w.IsBoss && !w.IsTrainerOwned &&
                    (w.Engaged || w.Provoked || w.WantsEngage))
                {
                    w.Engaged = false;
                    w.WantsEngage = false;
                    w.Provoked = false;
                    w.HasWanderTarget = false;
                    w.WanderResumeMs = WanderUnscheduled;
                    disengagedAny = true;
                }
            }

            return disengagedAny;
        }

        /// <summary>Relocates fielded allies after a quick escape without re-triggering summon traits.</summary>
        /// <remarks>
        /// Pre: direction unit; caller has checked a safe, open landing site for the party.
        /// Post: active player units stand at direction, retaining HP, cooldowns and effects with no target.
        /// Side effects: moves allied units; no summon or swap events.
        /// </remarks>
        public void RelocateParty(float3 direction)
        {
            Contract.Requires(math.abs(math.lengthsq(direction) - 1f) <= 2e-3f, "direction must be unit length");
            foreach (EncounterUnit unit in _units)
            {
                if (unit.Side != EncounterSide.Player || !unit.IsActive) continue;
                unit.Position = GroundPoint(direction, unit.BodyRadiusM);
                unit.Forward = PlanetFrame.FromUp(direction).North;
                unit.TargetId = CombatAi.NoTarget;
            }
        }

        /// <summary>Lets moves hit generated scene objects. REQ: docs/design/destructibles.md, ADR-0009.</summary>
        /// <remarks>
        /// Pre: table, index and isNight non-null; called at most once, before the first Tick; isNight(direction) answers
        ///      "sun below the horizon there" at the host's current time.
        /// Post: every damaging hostile volume (any side, fields included) applies to each object it overlaps; burning
        ///       objects tick each Tick; destroyed objects roll drops on the object stream (seed, 'O').
        /// Side effects: stores the references.
        /// </remarks>
        public void AttachDestructibles(DestructibleTable table, IDestructibleIndex index, Func<float3, bool> isNight)
        {
            Contract.Requires(table != null && index != null && isNight != null, "table, index and isNight are required");
            Contract.Requires(_objects == null, "destructibles already attached");
            Contract.Requires(_lastTickMs == long.MinValue, "attach before the first Tick");
            _objects = table;
            _objectIndex = index;
            _isNight = isNight;
        }

        /// <summary>Sets the object a <c>Focus(ObjectTargetId)</c> command attacks. REQ: destructibles.md#誰能打.</summary>
        /// <remarks>
        /// Pre: destructibles attached; target from the attached index (objects never move, so its centre stays valid).
        /// Post: FocusedObjectId == target.Id. While the command is Focus(ObjectTargetId) and the object is not
        ///       destroyed, the main creature decides by CombatAi against the object alone, as an immobile enemy at the
        ///       edge of its hit sphere nearest the creature (so reach and stand-off count from the object's surface);
        ///       its TargetId is ObjectTargetId and it aims there. Once destroyed, the command acts as Free. The support
        ///       never takes the object (it is absent from its enemy list), and nothing is provoked.
        /// Side effects: replaces any previous object focus.
        /// </remarks>
        public void FocusObject(in DestructibleCandidate target)
        {
            Contract.Requires(_objects != null, "attach destructibles before focusing an object");
            _objectFocus = target;
            _hasObjectFocus = true;
        }

        /// <summary>Forgets the focused object.</summary>
        /// <remarks>Pre: none. Post: FocusedObjectId == -1; Focus(ObjectTargetId) acts as Free. Side effects: none beyond that.</remarks>
        public void ClearObjectFocus() => _hasObjectFocus = false;

        /// <summary>Id of the object <see cref="FocusObject"/> set, or -1.</summary>
        /// <remarks>Pre: none. Post: -1 when none is set (a destroyed object stays set until cleared). Side effects: none.</remarks>
        public long FocusedObjectId => _hasObjectFocus ? _objectFocus.Id : -1;

        /// <summary>Object events of the last tick, in resolution order.</summary>
        /// <remarks>Pre: none. Post: cleared at the start of each Tick; empty when nothing is attached. Side effects: none.</remarks>
        public IReadOnlyList<ObjectEvent> ObjectEvents => _objectEvents;

        /// <summary>Ranged-distance cap on this planet (mm), from balance.Horizon and planet.Radius.</summary>
        /// <remarks>Pre: none. Post: 1..ranged_distance.cap_mm; fixed for the encounter's lifetime. Side effects: none.</remarks>
        public int RangeCapMm => _rangeCapMm;

        /// <summary>All units in id order.</summary>
        /// <remarks>Pre: none. Post: Units[i].Id == i. Side effects: none.</remarks>
        public IReadOnlyList<EncounterUnit> Units => _units;

        /// <summary>Events of the last tick.</summary>
        /// <remarks>Pre: none. Post: cleared at the start of each Tick. Side effects: none.</remarks>
        public IReadOnlyList<EncounterEvent> Events => _events;

        /// <summary>
        /// World-space displacement the caller must apply to the player character's feet after the last Tick so it no
        /// longer overlaps a wild unit (combat.md#實體碰撞). The character is driven by Unity physics outside this
        /// model, hence the push is reported rather than applied.
        /// </summary>
        /// <remarks>
        /// Pre: none.
        /// Post: zero before the first Tick and when the character overlapped nothing; otherwise a move along the sphere
        ///       that keeps the feet's distance from the planet centre.
        /// Side effects: none.
        /// </remarks>
        public float3 PlayerPush => _playerPush;

        /// <summary>Hit-test radius for a size class (m): ~0.35 × the class's representative height (creatures.md#體型級距).</summary>
        /// <remarks>Pre: sizeClass defined. Post: > 0. Side effects: none.</remarks>
        public static float BodyRadiusFor(CreatureSizeClass sizeClass)
        {
            switch (sizeClass)
            {
                case CreatureSizeClass.XS: return 0.1f;
                case CreatureSizeClass.S: return 0.16f;
                case CreatureSizeClass.M: return 0.35f;
                case CreatureSizeClass.L: return 0.7f;
                case CreatureSizeClass.XL: return 1.1f;
                default:
                    Contract.Requires(false, "undefined CreatureSizeClass");
                    return 0f;
            }
        }

        /// <summary>
        /// Adds a creature at <paramref name="level"/> (CON/STR/SPI/AGI scaled from the form's LV100 basis,
        /// level-progression.md#四維縮放) at full HP, standing on the ground under <paramref name="direction"/>.
        /// </summary>
        /// <remarks>
        /// Pre: def non-null with a signature move; partnerMove null or a MoveDef; direction unit length; 1 &lt;= level &lt;= 100.
        /// Post: returns the unit with Id == previous Units.Count and Level == level; Fielded == (side == Wild); Forward tangent.
        /// Side effects: allocates the unit; does not fire on_summon (call <see cref="Field"/> for the player's side).
        /// </remarks>
        public EncounterUnit AddCreature(EncounterSide side, CreatureDef def, MoveDef partnerMove, float3 direction, int level)
        {
            Contract.Requires(side == EncounterSide.Player, "wild units carry an individual: use AddWild");
            return AddUnit(side, def, partnerMove, direction, level, false);
        }

        /// <summary>Adds a wild creature with its individual ecology (habit sets territory, niche sets wander).</summary>
        /// <remarks>
        /// Pre: as AddCreature; individual non-null. REQ: creature-ecology.md, combat.md#野生領域.
        /// Post: as AddCreature with side Wild; Individual == individual; Home is the ground point under direction;
        ///       Hp == max(1, MaxHp × WildIndividual.InjuredStartHpPermille / 1000) when individual.Injured, else MaxHp
        ///       (planet-world.md#自然生物).
        /// Side effects: allocates the unit and seeds its own wander stream from individual.StreamKey.
        /// </remarks>
        public EncounterUnit AddWild(CreatureDef def, MoveDef partnerMove, float3 direction, int level,
            WildIndividual individual)
        {
            Contract.Requires(individual != null, "wild units need an individual");
            EncounterUnit u = AddUnit(EncounterSide.Wild, def, partnerMove, direction, level, false, null, individual);
            ApplyInjury(u);
            return u;
        }

        /// <summary>
        /// Adds a wild Elite creature (PLA alpha-tier encounter: body and collision ×<c>elite_size_permille</c>/1000,
        /// visually distinct from BOSS, higher backstrike/live-capture resistance). REQ: docs/design/combat.md#野生領域.
        /// </summary>
        /// <remarks>
        /// Pre: as AddWild.
        /// Post: as AddWild with IsElite == true, IsBoss == false, BodyRadiusM and CollisionRadiusM scaled by 1.25x.
        /// Side effects: allocates the unit.
        /// </remarks>
        public EncounterUnit AddElite(CreatureDef def, MoveDef partnerMove, float3 direction, int level,
            WildIndividual individual)
        {
            Contract.Requires(individual != null, "wild units need an individual");
            EncounterUnit u = AddUnit(EncounterSide.Wild, def, partnerMove, direction, level, false, null, individual);
            u.IsElite = true;
            if (_balance.Tuning.EliteHpMultiplier > 1)
            {
                u.Combatant.MultiplyMaxHp(_balance.Tuning.EliteHpMultiplier);
            }
            float scale = _balance.StealthEncounter.EliteSizePermille / 1000f;
            u.BodyRadiusM *= scale;
            u.CollisionRadiusM *= scale;
            u.Position = GroundPoint(direction, u.BodyRadiusM);
            return u;
        }

        /// <summary>Applies dungeon elite affix modifiers to a non-boss unit (P3-07).</summary>
        /// <remarks>
        /// Pre: unitId is a valid unit index; !unit.IsBoss; affixIds != null.
        /// Post: resolved affix effects are installed on the unit's phase-effect layer; returns count applied.
        /// Side effects: mutates the unit's Combatant.Effects phase layer.
        /// </remarks>
        public int ApplyDungeonAffixes(int unitId, IReadOnlyList<string> affixIds)
        {
            Contract.Requires(unitId >= 0 && unitId < _units.Count, "invalid unitId");
            Contract.Requires(affixIds != null, "affixIds must not be null");
            EncounterUnit u = _units[unitId];
            Contract.Requires(!u.IsBoss, "boss phase effects are reserved for enrage");
            IReadOnlyList<EffectSpec> effects = DungeonAffixEffects.EffectsFor(affixIds);
            u.Combatant.Book.SetPhaseEffects(effects);
            return effects.Count;
        }

        // REQ: planet-world.md#自然生物 — only plain wild units start injured. Bosses (AddBoss), trial bosses and trainer
        // creatures never reach here, and generation never marks an elite injured (RunEcology).
        private static void ApplyInjury(EncounterUnit u)
        {
            if (u.Individual.Injured)
            {
                u.Combatant.StartInjured(WildIndividual.InjuredStartHpPermille);
            }
        }

        /// <summary>Registers a wild confrontation from <see cref="RunPlan.Confrontations"/>.</summary>
        /// <remarks>
        /// Pre: kind defined; center unit length.
        /// Post: returns the confrontation id to pass to <see cref="AddWildInConfrontation"/>.
        /// Side effects: allocates a confrontation record.
        /// </remarks>
        public int RegisterConfrontation(ConfrontationKind kind, float3 center)
        {
            Contract.Requires(math.abs(math.lengthsq(center) - 1f) <= 2e-3f, "center must be unit length");
            int id = _confrontations.Count;
            _confrontations.Add(new ConfrontationRecord(id, kind, math.normalize(center)));
            return id;
        }

        /// <summary>Adds a wild unit participating in a registered confrontation (order 0..1 fielded in standoff; 2+ wait as reserves).</summary>
        /// <remarks>
        /// Pre: as AddWild; confrontationId valid; side 0 or 1; order >= 0.
        /// Post: unit added with confrontation metadata; Fielded iff order < 2; starting HP as AddWild (injury).
        /// Side effects: allocates the unit.
        /// </remarks>
        public EncounterUnit AddWildInConfrontation(CreatureDef def, MoveDef partnerMove, float3 direction, int level,
            WildIndividual individual, int confrontationId, int side, int order)
        {
            Contract.Requires(individual != null, "wild units need an individual");
            Contract.Requires(confrontationId >= 0 && confrontationId < _confrontations.Count, "invalid confrontationId");
            Contract.Requires(side == 0 || side == 1, "side must be 0 or 1");
            Contract.Requires(order >= 0, "order must be >= 0");
            EncounterUnit u = AddUnit(EncounterSide.Wild, def, partnerMove, direction, level, false, null, individual);
            ApplyInjury(u);
            u.ConfrontationId = confrontationId;
            u.ConfrontationSide = side;
            u.ConfrontationOrder = order;
            u.Fielded = order < 2;
            return u;
        }

        /// <summary>True while the player is actively fighting on one side of a wild confrontation.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool HasActiveConfrontation
        {
            get
            {
                for (int i = 0; i < _confrontations.Count; i++)
                {
                    if (_confrontations[i].State == ConfrontationState.Active)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        /// <summary>Maximum player creatures allowed on the field right now (1 during a confrontation relay, else 2).</summary>
        /// <remarks>Pre: none. Post: 1 or 2. Side effects: none.</remarks>
        public int PlayerFieldCap => HasActiveConfrontation ? 1 : 2;

        /// <summary>True when <paramref name="unitId"/> belongs to a confrontation still in standoff.</summary>
        /// <remarks>Pre: valid unitId. Post: none. Side effects: none.</remarks>
        public bool IsConfrontationStandoff(int unitId)
        {
            EncounterUnit u = Get(unitId);
            return u.ConfrontationId >= 0 && u.ConfrontationId < _confrontations.Count &&
                _confrontations[u.ConfrontationId].State == ConfrontationState.Standoff;
        }

        /// <summary>True when <paramref name="unitId"/> belongs to a confrontation not yet resolved (standoff or active).</summary>
        /// <remarks>Pre: valid unitId. Post: false for units never in a confrontation. Side effects: none.</remarks>
        public bool IsInOpenConfrontation(int unitId)
        {
            EncounterUnit u = Get(unitId);
            return u.ConfrontationId >= 0 && u.ConfrontationId < _confrontations.Count &&
                _confrontations[u.ConfrontationId].State != ConfrontationState.Resolved;
        }

        /// <summary>Joins <paramref name="unitId"/>'s side in a standoff confrontation, starting the 1+1 vs 2 relay fight.</summary>
        /// <remarks>
        /// Pre: unitId valid; unit is in a Standoff confrontation.
        /// Post: confrontation becomes Active; player field capped to 1; 1 wild ally + up to 2 wild enemies active.
        /// Side effects: recalls excess player creatures; fields/unfields confrontation units.
        /// </remarks>
        public bool JoinConfrontation(int unitId)
        {
            EncounterUnit u = Get(unitId);
            if (u.ConfrontationId < 0 || u.ConfrontationId >= _confrontations.Count)
            {
                return false;
            }

            return ActivateConfrontation(u.ConfrontationId, u.ConfrontationSide);
        }

        /// <summary>Most creatures one side fields in a trainer battle (trainer-battles.md#共用規則).</summary>
        /// <remarks>Pre: none. Post: constant; matches the player's two fielded creatures. Side effects: none.</remarks>
        public const int TrainerFieldCap = 2;

        /// <summary>Registers a trainer whose creatures are added with <see cref="AddTrainerCreature"/>.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns a new id (previous trainer count); TrainerState(id) == Idle.
        /// Side effects: allocates a trainer record.
        /// </remarks>
        public int RegisterTrainer()
        {
            _trainers.Add(TrainerBattleState.Idle);
            _trainerAlertGauges.Add(0);
            _trainerAlertStates.Add(AlertState.Unaware);
            return _trainers.Count - 1;
        }

        /// <summary>Current PLA alert state of trainer <paramref name="trainerId"/>.</summary>
        /// <remarks>Pre: trainerId registered. Post: defined AlertState. Side effects: none.</remarks>
        public AlertState TrainerAlertState(int trainerId)
        {
            Contract.Requires(trainerId >= 0 && trainerId < _trainers.Count, "invalid trainerId");
            return _trainerAlertStates[trainerId];
        }

        /// <summary>Current PLA alert gauge of trainer <paramref name="trainerId"/>.</summary>
        /// <remarks>Pre: trainerId registered. Post: >= 0. Side effects: none.</remarks>
        public int TrainerAlertGauge(int trainerId)
        {
            Contract.Requires(trainerId >= 0 && trainerId < _trainers.Count, "invalid trainerId");
            return _trainerAlertGauges[trainerId];
        }

        /// <summary>
        /// Advances a field trainer's PLA 3-stage alert gauge against <paramref name="playerPosition"/>.
        /// REQ: docs/design/trainer-battles.md#生成與遭遇.
        /// </summary>
        /// <remarks>
        /// Pre: trainerId registered; positions/forward finite; territoryMm >= 0; dtMs in 0..1000.
        /// Post: updates TrainerAlertGauge/State (respecting crouch, grass, and tree cover) and returns new AlertState.
        /// Side effects: mutates trainer alert state.
        /// </remarks>
        public AlertState StepTrainerAlert(int trainerId, float3 trainerPosition, float3 trainerForward,
            float3 playerPosition, int territoryMm, int dtMs)
        {
            Contract.Requires(trainerId >= 0 && trainerId < _trainers.Count, "invalid trainerId");
            Contract.Requires(math.all(math.isfinite(trainerPosition)) && math.all(math.isfinite(trainerForward)) &&
                math.all(math.isfinite(playerPosition)), "vectors must be finite");
            Contract.Requires(territoryMm >= 0 && dtMs >= 0 && dtMs <= 1000, "invalid territoryMm or dtMs");
            if (_trainers[trainerId] != TrainerBattleState.Idle)
            {
                return _trainerAlertStates[trainerId];
            }

            bool safe = IsInSafeSettlement(playerPosition, PlayerBodyRadiusM);
            float dist = safe ? float.PositiveInfinity : math.distance(trainerPosition, playerPosition);
            bool inOuter = !safe && territoryMm > 0 && dist <= territoryMm * 1.5f * 0.001f;
            bool inFront = inOuter && AlertRules.IsInsideVisionCone(_planet, trainerPosition, trainerForward,
                playerPosition, _balance.StealthEncounter.VisionHalfAngleDeg);
            bool playerSlow = _playerMoveSpeedMs <= SlowStealthSpeedThresholdMs;
            bool grassCover = playerSlow && _grassCoverAt != null && _grassCoverAt(Up(playerPosition));
            bool treeCover = playerSlow && _treeCoverBetween != null && _treeCoverBetween(trainerPosition, playerPosition);
            bool stealthCover = _playerCrouching || grassCover || treeCover;

            int next = AlertRules.StepGauge(_trainerAlertGauges[trainerId], inOuter, inFront, stealthCover,
                dtMs, _balance.StealthEncounter, out AlertState nextState);
            _trainerAlertGauges[trainerId] = next;
            _trainerAlertStates[trainerId] = nextState;
            return nextState;
        }

        /// <summary>Battle state of trainer <paramref name="trainerId"/>.</summary>
        /// <remarks>Pre: trainerId registered. Post: defined value. Side effects: none.</remarks>
        public TrainerBattleState TrainerState(int trainerId)
        {
            Contract.Requires(trainerId >= 0 && trainerId < _trainers.Count, "invalid trainerId");
            return _trainers[trainerId];
        }

        /// <summary>True while a trainer battle is running; wild units neither join it nor start other fights.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool HasActiveTrainerBattle => _activeTrainer >= 0;

        /// <summary>Adds a creature to a trainer's team; it waits off the field until <see cref="StartTrainerBattle"/>.</summary>
        /// <remarks>
        /// Pre: as AddCreature; trainerId registered and Idle; order >= 0 and unused by that trainer's other creatures.
        /// Post: Wild-side unit with TrainerId == trainerId, TrainerOrder == order, Fielded == false, Individual == null.
        /// Side effects: allocates the unit.
        /// </remarks>
        public EncounterUnit AddTrainerCreature(CreatureDef def, MoveDef partnerMove, float3 direction, int level,
            int trainerId, int order)
        {
            return AddTrainerCreature(def, partnerMove != null ? new[] { partnerMove } : null, null,
                direction, level, trainerId, order);
        }

        /// <summary>Adds a trainer creature with multiple sub-partner moves and traits (all downgraded to ★).</summary>
        /// <remarks>
        /// Pre: as AddTrainerCreature; optional partnerMoves/partnerTraits contain no null entries.
        /// Post: Wild-side unit with TrainerId == trainerId, TrainerOrder == order, Fielded == false, Individual == null.
        /// Side effects: allocates the unit.
        /// </remarks>
        public EncounterUnit AddTrainerCreature(CreatureDef def, IReadOnlyList<MoveDef> partnerMoves,
            IReadOnlyList<TraitDef> partnerTraits, float3 direction, int level, int trainerId, int order)
        {
            Contract.Requires(trainerId >= 0 && trainerId < _trainers.Count, "invalid trainerId");
            Contract.Requires(_trainers[trainerId] == TrainerBattleState.Idle, "add creatures before the battle starts");
            Contract.Requires(order >= 0, "order must be >= 0");
            ValidatePartnerLists(partnerMoves, partnerTraits);
            for (int i = 0; i < _units.Count; i++)
            {
                Contract.Requires(_units[i].TrainerId != trainerId || _units[i].IsTrialBoss ||
                                  _units[i].TrainerOrder != order, "order already used by this trainer");
            }

            EncounterUnit u = AddUnit(EncounterSide.Wild, def, null, direction, level, false, partnerMoves);
            ApplyPartnerTraits(u, partnerTraits);
            u.TrainerId = trainerId;
            u.TrainerOrder = order;
            u.Fielded = false;
            u.AiTier = ComputerAiTier.GeneralPlayer;
            return u;
        }

        /// <summary>
        /// Adds a terrain trial's dungeon boss to the trial master's team: it takes the field first, beside the master's
        /// lowest-order creature, and its slot is not refilled after it faints. REQ: trainer-battles.md#地形試煉.
        /// </summary>
        /// <remarks>
        /// Pre: as AddBoss; trainerId registered and Idle; the trainer has no trial boss yet; overloaded only for an Adult def.
        /// Post: as AddBoss (HP and size multipliers), plus TrainerId == trainerId, TrainerOrder == 0 ordered ahead of
        ///       every other creature, IsTrialBoss, Fielded == false. When overloaded it is overloaded each time it is
        ///       fielded, until the trainer battle ends.
        /// Side effects: allocates the unit.
        /// </remarks>
        public EncounterUnit AddTrialBoss(CreatureDef def, MoveDef partnerMove, float3 direction, int level,
            WildIndividual individual, int trainerId, bool overloaded)
        {
            return AddTrialBoss(def, partnerMove != null ? new[] { partnerMove } : null, null,
                direction, level, individual, trainerId, overloaded);
        }

        /// <summary>Adds a terrain trial boss with multiple sub-partner moves and traits (all downgraded to ★).</summary>
        /// <remarks>
        /// Pre: as AddTrialBoss; optional partnerMoves/partnerTraits contain no null entries.
        /// Post: as AddTrialBoss with all partner moves and traits attached.
        /// Side effects: allocates the unit.
        /// </remarks>
        public EncounterUnit AddTrialBoss(CreatureDef def, IReadOnlyList<MoveDef> partnerMoves,
            IReadOnlyList<TraitDef> partnerTraits, float3 direction, int level,
            WildIndividual individual, int trainerId, bool overloaded)
        {
            Contract.Requires(individual != null, "wild units need an individual");
            Contract.Requires(trainerId >= 0 && trainerId < _trainers.Count, "invalid trainerId");
            Contract.Requires(_trainers[trainerId] == TrainerBattleState.Idle, "add creatures before the battle starts");
            Contract.Requires(!overloaded || (def != null && def.Stage == CreatureStage.Adult), "only an adult can overload");
            ValidatePartnerLists(partnerMoves, partnerTraits);
            for (int i = 0; i < _units.Count; i++)
            {
                Contract.Requires(_units[i].TrainerId != trainerId || !_units[i].IsTrialBoss, "trainer already has a trial boss");
            }

            EncounterUnit u = AddUnit(EncounterSide.Wild, def, null, direction, level, true, partnerMoves, individual);
            ApplyPartnerTraits(u, partnerTraits);
            u.TrainerId = trainerId;
            u.TrainerOrder = 0;
            u.IsTrialBoss = true;
            u.OverloadOnField = overloaded;
            u.Fielded = false;
            u.AiTier = ComputerAiTier.BossMythic;
            u.AiPersonality = def.IsMythic ? ComputerAiPersonality.Mythic : ComputerAiPersonality.Standard;
            return u;
        }

        /// <summary>Starts trainer <paramref name="trainerId"/>'s battle: its lowest-order creatures take the field engaged.</summary>
        /// <remarks>
        /// REQ: trainer-battles.md#共用規則.
        /// Pre: trainerId registered; it owns at least one creature.
        /// Post: true iff the trainer was Idle, no other trainer battle or confrontation was active and no active wild unit
        ///       was engaged, provoked or waiting to engage; then TrainerState == Active, HasActiveTrainerBattle, and up to
        ///       TrainerFieldCap of its creatures (lowest order first) are Fielded and Engaged. False changes nothing.
        /// Side effects: mutates the trainer record and its units.
        /// </remarks>
        public bool StartTrainerBattle(int trainerId)
        {
            Contract.Requires(trainerId >= 0 && trainerId < _trainers.Count, "invalid trainerId");
            Contract.Requires(TrainerTeamSize(trainerId) > 0, "trainer has no creatures");
            if (_trainers[trainerId] != TrainerBattleState.Idle || _activeTrainer >= 0 || HasActiveConfrontation)
            {
                return false;
            }

            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit w = _units[i];
                if (w.Side == EncounterSide.Wild && w.IsActive && (w.Engaged || w.WantsEngage || w.Provoked))
                {
                    return false;
                }
            }

            _trainers[trainerId] = TrainerBattleState.Active;
            _activeTrainer = trainerId;
            _trainerAlertStates[trainerId] = AlertState.Alerted;
            _trainerAlertGauges[trainerId] = _balance.StealthEncounter.AlertThreshold;

            float3 trainerDir = float3.zero;
            for (int i = 0; i < _units.Count; i++)
            {
                if (_units[i].TrainerId == trainerId)
                {
                    trainerDir = Up(_units[i].Position);
                    break;
                }
            }

            float3 playerDir = math.lengthsq(_playerCenter - _planet.Center) > 1e-6f ? Up(_playerCenter) : trainerDir;
            float3 sumDir = trainerDir + playerDir;
            float3 ringCenter = math.lengthsq(sumDir) > 1e-6f ? math.normalize(sumDir) : trainerDir;
            _activeBattleRing = new BattleRing(ringCenter, _balance.StealthEncounter.BattleRingRadiusM);

            EncounterUnit trainerMaster = null;
            for (int i = 0; i < _units.Count; i++)
            {
                if (_units[i].TrainerId == trainerId && _units[i].IsTrainerMaster)
                {
                    trainerMaster = _units[i];
                    break;
                }
            }

            long nowMs = _lastTickMs >= 0 ? _lastTickMs : 0;
            if (trainerMaster != null)
            {
                trainerMaster.Fielded = true;
                Engage(trainerMaster);
                for (int i = 0; i < _units.Count; i++)
                {
                    EncounterUnit f = _units[i];
                    if (f.TrainerId == trainerId && !f.IsTrainerMaster)
                    {
                        f.MasterUnitId = trainerMaster.Id;
                    }
                }
            }

            int fielded = 0;
            EncounterUnit firstFollower = null;
            while (fielded < TrainerFieldCap && FieldNextTrainerReserve(trainerId, out EncounterUnit fieldedFollower))
            {
                if (firstFollower == null) firstFollower = fieldedFollower;
                if (trainerMaster != null)
                {
                    trainerMaster.MasterStance.RegisterSource(fieldedFollower.Id, fieldedFollower.Moves.Count, nowMs);
                }
                fielded++;
            }

            if (trainerMaster != null && firstFollower != null)
            {
                RefreshMasterUnitMaxHp(trainerMaster);
                TrySwitchMasterMoveSetInternal(trainerMaster, firstFollower, nowMs, forced: true);
            }

            return true;
        }

        /// <summary>Aborts an active trainer battle as a loss (e.g. player party wiped out while an AI ally remained on field).</summary>
        /// <remarks>
        /// Pre: trainerId registered; 0 &lt;= nowMs &lt;= CombatTime.MaxMs; nowMs &gt;= last tick time.
        /// Post: if trainerId was active, TrainerState(trainerId) == Idle and !HasActiveTrainerBattle; otherwise no-op.
        /// Side effects: mutates trainer state and units, and appends TrainerBattleEnded(0).
        /// </remarks>
        public void CancelTrainerBattle(int trainerId, long nowMs)
        {
            Contract.Requires(trainerId >= 0 && trainerId < _trainers.Count, "invalid trainerId");
            CombatTime.Require(nowMs, _lastTickMs);
            if (_activeTrainer == trainerId)
            {
                EndTrainerBattle(trainerId, false, nowMs);
            }
        }

        private int TrainerTeamSize(int trainerId)
        {
            int n = 0;
            for (int i = 0; i < _units.Count; i++)
            {
                if (_units[i].TrainerId == trainerId)
                {
                    n++;
                }
            }

            return n;
        }

        private bool FieldNextTrainerReserve(int trainerId) => FieldNextTrainerReserve(trainerId, out _);

        private bool FieldNextTrainerReserve(int trainerId, out EncounterUnit fieldedUnit)
        {
            EncounterUnit best = null;
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (u.TrainerId == trainerId && !u.IsTrainerMaster && !u.Fielded && !u.Combatant.IsFainted &&
                    (best == null || u.IsTrialBoss || (!best.IsTrialBoss && u.TrainerOrder < best.TrainerOrder)))
                {
                    best = u;
                }
            }

            if (best == null)
            {
                fieldedUnit = null;
                return false;
            }

            best.Fielded = true;
            Engage(best);
            if (best.OverloadOnField && !best.Combatant.IsOverloaded)
            {
                BeginUnitOverload(best);
            }

            fieldedUnit = best;
            return true;
        }

        // REQ: trainer-battles.md#共用規則 — reserves relay in team order; the battle ends only when one side has no
        // creature left (never by distance), and both sides are fully restored afterwards.
        private void AdvanceTrainerBattle(long nowMs)
        {
            if (_activeTrainer < 0)
            {
                return;
            }

            int trainerId = _activeTrainer;
            int fielded = 0;
            int alive = 0;
            bool playerAlive = false;
            EncounterUnit trainerMaster = null;
            EncounterUnit firstActiveFollower = null;
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (u.TrainerId == trainerId)
                {
                    if (u.IsTrainerMaster)
                    {
                        trainerMaster = u;
                    }
                    else if (!u.Combatant.IsFainted)
                    {
                        alive++;
                        if (u.Fielded)
                        {
                            fielded++;
                            if (firstActiveFollower == null) firstActiveFollower = u;
                        }
                    }
                    else if (u.IsTrialBoss && u.Fielded)
                    {
                        // REQ: trainer-battles.md#地形試煉 — once the boss falls its slot stays empty.
                        fielded++;
                    }
                }
                else if (u.Side == EncounterSide.Player && !u.Combatant.IsFainted)
                {
                    playerAlive = true;
                }
            }

            if (_playerMasterMode && _player != null && _player.IsDowned)
            {
                playerAlive = false;
            }

            bool masterFainted = trainerMaster != null && trainerMaster.Combatant.IsFainted;
            if (alive == 0 || masterFainted || !playerAlive)
            {
                EndTrainerBattle(trainerId, alive == 0 || masterFainted, nowMs);
                return;
            }

            while (fielded < TrainerFieldCap && FieldNextTrainerReserve(trainerId, out EncounterUnit nextFollower))
            {
                if (firstActiveFollower == null) firstActiveFollower = nextFollower;
                if (trainerMaster != null)
                {
                    trainerMaster.MasterStance.RegisterSource(nextFollower.Id, nextFollower.Moves.Count, nowMs);
                }
                fielded++;
            }

            if (trainerMaster != null)
            {
                RefreshMasterUnitMaxHp(trainerMaster);

                int activeSrc = trainerMaster.MasterStance.ActiveSourceUnitId;
                bool activeValid = activeSrc >= 0 && activeSrc < _units.Count && _units[activeSrc].IsActive &&
                    _units[activeSrc].TrainerId == trainerId && !_units[activeSrc].IsTrainerMaster;
                if (!activeValid && firstActiveFollower != null)
                {
                    TrySwitchMasterMoveSetInternal(trainerMaster, firstActiveFollower, nowMs, forced: true);
                }
                else if (activeValid && trainerMaster.WindupSlot == EncounterUnit.NoWindup &&
                    trainerMaster.MasterStance.SwitchLockoutRemainingMs(nowMs) == 0)
                {
                    TryTacticalMasterSwitch(trainerMaster, _units[activeSrc], nowMs, isTrainer: true, trainerId);
                }
            }
        }

        private void EndTrainerBattle(int trainerId, bool playerWon, long nowMs)
        {
            _trainers[trainerId] = playerWon ? TrainerBattleState.Defeated : TrainerBattleState.Idle;
            _activeTrainer = -1;
            _activeBattleRing = default;
            if (!playerWon)
            {
                _trainerAlertGauges[trainerId] = 0;
                _trainerAlertStates[trainerId] = AlertState.Unaware;
            }
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (u.TrainerId == trainerId)
                {
                    if (u.Combatant.IsOverloaded)
                    {
                        u.Combatant.EndOverload();
                        if (u.Def != u.BaseDef)
                        {
                            ApplyUnitForm(u, u.BaseDef, out _);
                        }
                    }

                    u.Fielded = false;
                    u.Engaged = false;
                    u.WantsEngage = false;
                    u.TargetId = CombatAi.NoTarget;
                    u.AiDefenseThreatKey = 0;
                    u.AiDefensePlan = ComputerAiDefensePlan.Uncommitted;
                    u.AiBlockHeld = false;
                    _overloadedThisCombat.Remove(u.Id);
                    u.MasterStance?.ResetAll(nowMs);
                    RestoreFull(u, nowMs);
                }
                else if (u.Side == EncounterSide.Player)
                {
                    RestoreFull(u, nowMs);
                }
            }

            _events.Add(new EncounterEvent(EncounterEventKind.TrainerBattleEnded, trainerId, CombatAi.NoTarget, 0,
                playerWon ? 1 : 0));
        }

        private static void RestoreFull(EncounterUnit u, long nowMs)
        {
            Combatant c = u.Combatant;
            if (c.IsFainted)
            {
                c.Revive(c.MaxHp, nowMs);
            }
            else if (c.Hp < c.MaxHp)
            {
                c.HealByPercent(100, nowMs);
            }
        }

        /// <summary>Adds a player creature with all equipped card moves and bead traits.</summary>
        /// <remarks>
        /// Pre: same as AddCreature; moves/traits non-null, each contains at most four non-null definitions.
        /// Post: signature followed by moves in separate cooldown slots; traits retain independent triggers.
        /// Side effects: allocates a player unit; does not fire on_summon.
        /// </remarks>
        public EncounterUnit AddEquippedCreature(CreatureDef def, IReadOnlyList<MoveDef> moves,
            IReadOnlyList<TraitDef> traits, float3 direction, int level)
        {
            return AddEquippedCreature(def, moves, traits, direction, level, null, null, null, null);
        }

        /// <summary>Adds a player creature with equipped card moves, bead traits, and field-utility combat skills.</summary>
        /// <remarks>
        /// Pre: same as AddEquippedCreature(5 args); optional fieldMoves/fieldTraits entries non-null when lists are provided.
        /// Post: signature, partner cards, main field move (full star), partner field moves (★); traits include main/partner field traits.
        ///       A field move or trait already present (the signature, the creature's own trait, or a partner's card move or
        ///       bead trait) is not added again: a field utility occupies the creature's one active or passive slot
        ///       (creatures.md#嚴格1主1被), so it would otherwise take two cooldown slots or apply its effects twice.
        /// Side effects: allocates a player unit; does not fire on_summon.
        /// </remarks>
        public EncounterUnit AddEquippedCreature(CreatureDef def, IReadOnlyList<MoveDef> moves,
            IReadOnlyList<TraitDef> traits, float3 direction, int level,
            MoveDef mainFieldMove, IReadOnlyList<MoveDef> partnerFieldMoves,
            TraitDef mainFieldTrait, IReadOnlyList<TraitDef> partnerFieldTraits)
        {
            Contract.Requires(moves != null && traits != null && moves.Count <= 4 && traits.Count <= 4,
                "equipped moves and traits must contain at most four definitions");
            foreach (MoveDef move in moves) Contract.Requires(move != null, "move must not be null");
            foreach (TraitDef trait in traits) Contract.Requires(trait != null, "trait must not be null");

            var allMoves = new List<MoveDef>(moves.Count + 1 + (partnerFieldMoves?.Count ?? 0));
            var downgradeFlags = new List<bool>(moves.Count + 1 + (partnerFieldMoves?.Count ?? 0));
            foreach (MoveDef move in moves)
            {
                allMoves.Add(move);
                downgradeFlags.Add(true);
            }

            // REQ: creatures.md#嚴格1主1被 — fu_move_<utility> is the signature (or a partner's card move), not an extra move.
            var moveIds = new HashSet<string> { def.SignatureMove.Id };
            foreach (MoveDef move in allMoves) moveIds.Add(move.Id);
            if (mainFieldMove != null && moveIds.Add(mainFieldMove.Id))
            {
                allMoves.Add(mainFieldMove);
                downgradeFlags.Add(false);
            }

            if (partnerFieldMoves != null)
            {
                foreach (MoveDef move in partnerFieldMoves)
                {
                    Contract.Requires(move != null, "partner field move must not be null");
                    if (!moveIds.Add(move.Id)) continue;
                    allMoves.Add(move);
                    downgradeFlags.Add(true);
                }
            }

            EncounterUnit unit = AddUnit(EncounterSide.Player, def, null, direction, level, false, allMoves, null, downgradeFlags);
            unit.PartnerTraits = traits;
            foreach (TraitDef trait in traits)
            {
                // REQ: creatures.md#技能星級 — a partner-provided trait always works at ★.
                AddTraitToBook(unit.Combatant.Book, trait, true);
            }

            var traitIds = new HashSet<string>();
            if (def.Trait != null) traitIds.Add(def.Trait.Id);
            foreach (TraitDef trait in traits) traitIds.Add(trait.Id);
            if (mainFieldTrait != null && traitIds.Add(mainFieldTrait.Id))
            {
                AddTraitToBook(unit.Combatant.Book, mainFieldTrait, false);
            }

            if (partnerFieldTraits != null)
            {
                foreach (TraitDef trait in partnerFieldTraits)
                {
                    Contract.Requires(trait != null, "partner field trait must not be null");
                    if (!traitIds.Add(trait.Id)) continue;
                    AddTraitToBook(unit.Combatant.Book, trait, true);
                }
            }

            return unit;
        }

        private static void AddTraitToBook(EffectBook book, TraitDef trait, bool downgraded)
        {
            IReadOnlyList<EffectDef> source = trait.EffectsFor(downgraded);
            var effects = new EffectSpec[source.Count];
            for (int i = 0; i < effects.Length; i++) effects[i] = EffectSpec.FromDef(source[i]);
            book.AddPartnerTrait(trait.Id, TriggerSpec.FromDef(trait.Trigger), effects);
        }

        /// <summary>
        /// Adds the planet boss: a wild unit like <see cref="AddCreature"/>, with MaxHp × <see cref="BossHpMultiplier"/>
        /// and body radius and melee move volumes × <see cref="BossSizePermille"/>/1000. REQ: planet-world.md (D0-R2).
        /// </summary>
        /// <remarks>
        /// Pre: as AddWild.
        /// Post: as AddWild, plus IsBoss; MaxHp == BossHpMultiplier × the AddCreature MaxHp at that
        ///       level; BodyRadiusM == BossSizePermille/1000 × BodyRadiusFor(def.SizeClass). Mid/long and dash volumes are
        ///       unchanged (the decision names melee reach only).
        /// Side effects: allocates the unit.
        /// </remarks>
        public EncounterUnit AddBoss(CreatureDef def, MoveDef partnerMove, float3 direction, int level,
            WildIndividual individual)
        {
            return AddBoss(def, partnerMove != null ? new[] { partnerMove } : null, null, direction, level, individual);
        }

        /// <summary>Adds the planet boss with multiple sub-partner moves and traits (all downgraded to ★).</summary>
        /// <remarks>
        /// Pre: as AddBoss; optional partnerMoves/partnerTraits contain no null entries.
        /// Post: as AddBoss with all partner moves and traits attached.
        /// Side effects: allocates the unit.
        /// </remarks>
        public EncounterUnit AddBoss(CreatureDef def, IReadOnlyList<MoveDef> partnerMoves,
            IReadOnlyList<TraitDef> partnerTraits, float3 direction, int level, WildIndividual individual)
        {
            Contract.Requires(individual != null, "wild units need an individual");
            ValidatePartnerLists(partnerMoves, partnerTraits);
            EncounterUnit u = AddUnit(EncounterSide.Wild, def, null, direction, level, true, partnerMoves, individual);
            ApplyPartnerTraits(u, partnerTraits);
            u.AiTier = ComputerAiTier.BossMythic;
            u.AiPersonality = def.IsMythic ? ComputerAiPersonality.Mythic : ComputerAiPersonality.Standard;
            return u;
        }

        private static void ValidatePartnerLists(IReadOnlyList<MoveDef> partnerMoves, IReadOnlyList<TraitDef> partnerTraits)
        {
            if (partnerMoves != null)
            {
                for (int i = 0; i < partnerMoves.Count; i++) Contract.Requires(partnerMoves[i] != null, "partner move must not be null");
            }
            if (partnerTraits != null)
            {
                for (int i = 0; i < partnerTraits.Count; i++) Contract.Requires(partnerTraits[i] != null, "partner trait must not be null");
            }
        }

        private static void ApplyPartnerTraits(EncounterUnit unit, IReadOnlyList<TraitDef> partnerTraits)
        {
            if (partnerTraits == null) return;
            for (int i = 0; i < partnerTraits.Count; i++)
            {
                AddTraitToBook(unit.Combatant.Book, partnerTraits[i], true);
            }
        }

        private EncounterUnit AddUnit(EncounterSide side, CreatureDef def, MoveDef partnerMove, float3 direction, int level,
            bool boss, IReadOnlyList<MoveDef> partnerMoves = null, WildIndividual individual = null,
            IReadOnlyList<bool> partnerDowngradeFlags = null)
        {
            Contract.Requires(def != null && def.SignatureMove != null, "creature needs a signature move");
            Contract.Requires(level >= 1 && level <= 100, "level must be 1..100");
            Contract.Requires(math.abs(math.lengthsq(direction) - 1f) <= 2e-3f, "direction must be unit length");
            int slots = partnerMoves != null ? 1 + partnerMoves.Count : partnerMove != null ? 2 : 1;
            var moves = new CastMove[slots];
            var volumes = new HitVolume[slots];
            var ranges = new RangeClass[slots];
            var defs = new MoveDef[slots];
            CreatureStats s = def.Stats.AtLevel(level);
            for (int i = 0; i < slots; i++)
            {
                MoveDef m = i == 0 ? def.SignatureMove : partnerMoves != null ? partnerMoves[i - 1] : partnerMove;
                defs[i] = m;
                bool downgraded = i > 0 && (partnerDowngradeFlags == null || partnerDowngradeFlags[i - 1]);
                moves[i] = CastMove.FromDef(m, downgraded);
                volumes[i] = BuildVolume(m, boss);
                ranges[i] = m.RangeClass;
            }

            var mastery = new int[10];
            var resist = new int[10];
            FillElementTables(def, mastery, resist);

            EffectBook book = BookFor(def.Trait);
            var combatant = new Combatant(_balance.Stats, _balance.Effects, s, mastery, resist, book, slots);
            combatant.ConfigureOverloadGauge(_balance.OverloadGauge);
            combatant.Level = level;
            combatant.ConfigureCombatBalance(_balance.Tuning);
            float radius = BodyRadiusFor(def.SizeClass);
            int collisionMm = _balance.Collision.BodyMm(def.SizeClass);
            if (boss)
            {
                combatant.MultiplyMaxHp(_balance.Tuning.BossHpMultiplier);
                combatant.Ailments.IsBoss = true;
                if (CoopPlayerCount > 1)
                {
                    int coopHpPermille = _balance.Coop.BossHpPermille(CoopPlayerCount);
                    combatant.ApplyCoopHpScalePermille(coopHpPermille);
                    combatant.Ailments.CoopHpScalePermille = coopHpPermille;
                }

                radius = radius * BossSizePermille / 1000f;
                // REQ: combat.md#實體碰撞 — a boss's body grows with its hit volume.
                collisionMm = ScaleBoss(collisionMm);
            }

            float3 position = GroundPoint(direction, radius);
            var unit = new EncounterUnit(_units.Count, side, def, combatant, moves, volumes, ranges, radius, s.Speed, position)
            {
                OwnerEncounter = this,
                Level = level,
                IsBoss = boss,
                CollisionRadiusM = collisionMm * 0.001f,
                MoveDefs = defs,
                Position = position,
                Forward = PlanetFrame.FromUp(direction).North,
                Fielded = side == EncounterSide.Wild,
                Individual = individual,
                SelfSnapshotValid = true,
                SelfLevel = level,
                SelfCore = s,
                SelfMastery = mastery,
                SelfResist = resist,
            };
            if (individual != null)
            {
                unit.WanderRng = new Pcg32(individual.StreamKey, 'W');
            }

            _units.Add(unit);
            return unit;
        }

        private bool AnyActiveEngaged()
        {
            for (int i = 0; i < _units.Count; i++)
            {
                if (_units[i].Engaged && _units[i].IsActive)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Raises a unit to <paramref name="level"/> between battles: CON/SPI/AGI and STR-scaled hit volumes are re-derived
        /// from the form's LV100 basis. REQ: Q-C31 (2026-11-09) — level-up effects settle when the battle ends.
        /// </summary>
        /// <remarks>
        /// Pre: unitId indexes Units; unit not fainted; unit.Level &lt;= level &lt;= 100; called between Ticks while no
        ///      active unit is Engaged (stats must not change mid-fight, Q-C31).
        /// Post: Level == level; volumes and stats equal those AddCreature (or AddBoss when IsBoss, keeping its HP and melee
        ///       multipliers) would build at that level; Hp grows by the MaxHp
        ///       increase; position, cooldowns and effects unchanged. level == Level is a no-op.
        /// Side effects: mutates the unit.
        /// </remarks>
        public void SetLevel(int unitId, int level)
        {
            Contract.Requires(unitId >= 0 && unitId < _units.Count, "unknown unit");
            EncounterUnit u = _units[unitId];
            Contract.Requires(level >= u.Level && level <= 100, "level must be in Level..100");
            Contract.Requires(!u.Combatant.IsFainted, "a fainted unit cannot level up");
            // The Pre "between battles" is checkable here: a battle exists exactly while an active wild is engaged
            // (RunSession.AnyEngaged), so a mid-fight call is a caller bug rather than a rule we can only document.
            Contract.Requires(!AnyActiveEngaged(), "stats must not change mid-fight (Q-C31)");
            if (level == u.Level)
            {
                return;
            }

            CreatureStats s = u.Def.Stats.AtLevel(level);
            u.Combatant.Level = level;
            u.Combatant.Rescale(s);
            u.Speed = s.Speed;
            u.Level = level;
        }

        private HitVolume BuildVolume(MoveDef m, bool boss)
        {
            // MoveDef.Origin is only defined for bursts (its getter enforces that); Build ignores it otherwise.
            BurstOrigin origin = m.Shape == MoveShape.Burst ? m.Origin : BurstOrigin.Caster;
            // creatures.md#六大能力值: range is a shared base value now, so every creature feeds the same stat.
            HitVolume v = MoveGeometry.Build(m.Shape, m.Movement, m.RangeClass, origin, m.BaseRangeMm,
                _balance.Stats.Coefficients.SharedBaseStat, _balance.Stats, _balance.Hit);
            // Melee volumes are already "the body's reach" scaled by STR (combat.md#射程), so a larger boss body scales
            // them the same way. Ranged caps (36 m) and data-authored dash lengths stay untouched.
            if (!boss || m.RangeClass != RangeClass.Melee || v.DashDistanceMm > 0)
            {
                return v;
            }

            return new HitVolume(v.Kind, v.Anchor, ScaleBoss(v.ReachMm), ScaleBoss(v.WidthMm), v.HalfAngleDeciDeg,
                ScaleBoss(v.HalfHeightMm), ScaleBoss(v.CastDistanceMm), v.DashDistanceMm, v.IsProjectile);
        }

        private static int ScaleBoss(int mm) => (int)((long)mm * BossSizePermille / 1000);

        /// <summary>Puts a player-side unit on the field at <paramref name="direction"/> and fires on_summon.</summary>
        /// <remarks>
        /// Pre: unitId is a Player-side, unfielded, non-fainted unit; nowMs >= last tick time; direction unit length.
        /// Post: unit.Fielded; positioned on the ground there.
        /// Side effects: mutates the unit's Combatant (trait heals) via EnterField.
        /// </remarks>
        public void Field(int unitId, float3 direction, bool bySwap, long nowMs)
        {
            EncounterUnit u = Get(unitId);
            Contract.Requires(u.Side == EncounterSide.Player && !u.Fielded && !u.Combatant.IsFainted,
                "only an unfielded, conscious player-side unit can be fielded");
            if (HasActiveConfrontation)
            {
                // REQ: creature-ecology.md#棲位食物鏈階級與野生對抗 — 1 player creature + 1 wild ally vs 2 wild enemies.
                for (int i = 0; i < _units.Count; i++)
                {
                    if (_units[i].Side == EncounterSide.Player && _units[i].Fielded)
                    {
                        Unfield(_units[i].Id);
                    }
                }
            }
            u.Position = GroundPoint(math.normalize(direction), u.BodyRadiusM);
            u.Forward = PlanetFrame.FromUp(math.normalize(direction)).North;
            u.Fielded = true;
            u.Combatant.EnterField(bySwap, nowMs);
            if (u.WindupSlot != EncounterUnit.NoWindup)
            {
                CancelWindup(u, nowMs);
            }

            if (_playerMasterMode)
            {
                RefreshPlayerMasterState(nowMs, emitSwitchEvent: false);
            }
            else if (_playerHpPool != null)
            {
                SyncPlayerStatusToSelected();
            }
        }

        /// <summary>Takes a player-side unit off the field (recall or switch out).</summary>
        /// <remarks>Pre: unitId is a fielded Player-side unit. Post: !Fielded. Side effects: none beyond that.</remarks>
        public void Unfield(int unitId)
        {
            EncounterUnit u = Get(unitId);
            Contract.Requires(u.Side == EncounterSide.Player && u.Fielded, "only a fielded player-side unit can be recalled");
            u.Fielded = false;
            u.TargetId = CombatAi.NoTarget;
            u.BlockHeld = false;
            u.IsBlocking = false;
            u.RollRemainingM = 0f;
            if (_playerMasterMode)
            {
                RefreshPlayerMasterState(_lastTickMs >= 0 ? _lastTickMs : 0, emitSwitchEvent: true);
            }
            else if (_playerHpPool != null)
            {
                SyncPlayerStatusToSelected();
            }
        }

        /// <summary>Reports the block key state for a player-side unit (combat.md#格擋, GD-02; only the main's state is used).</summary>
        /// <remarks>
        /// Pre: unitId is a Player-side unit. Post: a false → true press records nowMs as the press time, which makes a
        ///       hit landing within block.perfect_window_ms afterwards a perfect block (0 damage, 0 stance). Takes effect
        ///       from the next Tick.
        /// Side effects: mutates the unit's block key state only.
        /// </remarks>
        public void SetBlockHeld(int unitId, bool held, long nowMs)
        {
            EncounterUnit u = Get(unitId);
            Contract.Requires(u.Side == EncounterSide.Player, "only player-side units block");
            if (!u.BlockHeld && held)
            {
                if (nowMs >= u.ParryReadyAtMs)
                {
                    u.BlockPressedAtMs = nowMs;
                    u.ParryReadyAtMs = nowMs + _balance.Block.PerfectCooldownMs;
                }
                else
                {
                    u.BlockPressedAtMs = long.MinValue / 2;
                }
            }

            u.BlockHeld = held;
        }

        /// <summary>Starts a roll for a player-side creature (Q-C55: the main rolls in combat; combat.md#完美閃避).</summary>
        /// <remarks>
        /// Pre: unitId is a Player-side unit; direction is finite.
        /// Post: true iff the unit is active, not staggered, not guard-broken and nowMs &gt;= last roll start +
        ///       creature_roll.cooldown_ms; then RollStartedAtMs == nowMs, the next Tick cancels a windup in progress and
        ///       refunds its cooldown before it can resolve (Q-C58; Interrupted is raised there), hits are i-framed (no roll drawn, MISS feedback) for invulnerable_ms, and for
        ///       duration_ms the unit neither blocks, steers nor casts while Tick carries it 2 × CollisionRadiusM ×
        ///       distance_height_permille / 1000 along <paramref name="direction"/> projected on the ground (backwards
        ///       when that projection is near zero), at constant speed; buildings stop it like any other move.
        /// Side effects: sets the roll state.
        /// </remarks>
        public bool TryRoll(int unitId, long nowMs, float3 direction)
        {
            EncounterUnit u = Get(unitId);
            Contract.Requires(u.Side == EncounterSide.Player, "only player-side creatures roll");
            Contract.Requires(math.all(math.isfinite(direction)), "direction must be finite");
            return TryRollInternal(u, nowMs, direction);
        }

        private bool TryRollInternal(EncounterUnit u, long nowMs, float3 direction)
        {
            int cooldownMs = u.Combatant.Ailments.IsActive(Ailment.Soaked, nowMs)
                ? _balance.CreatureRoll.CooldownMs * 125 / 100
                : _balance.CreatureRoll.CooldownMs;
            if (!u.IsActive || u.IsStaggered(nowMs) || u.IsGuardBroken(nowMs) ||
                u.Combatant.Ailments.IsFrozen(nowMs) || nowMs - u.RollStartedAtMs < cooldownMs)
            {
                return false;
            }

            float3 up = Up(u.Position);
            float3 flat = direction - up * math.dot(direction, up);
            u.RollHeading = math.lengthsq(flat) > 1e-8f ? math.normalize(flat) : -u.Forward;
            // Q-C58: roll distance follows body height; the size-class collision radius is the height proxy.
            float dist = 2f * u.CollisionRadiusM * _balance.CreatureRoll.DistanceHeightPermille / 1000f;
            if (u.Combatant.Ailments.IsActive(Ailment.Weighted, nowMs))
            {
                dist *= 0.5f;
            }

            u.RollDistanceM = dist;
            u.RollRemainingM = dist;
            u.RollStartedAtMs = nowMs;

            if (u.Combatant.Ailments.OnRoll(nowMs))
            {
                ApplySunderDamage(u, nowMs);
            }

            return true;
        }

        private void RollStep(EncounterUnit u, long nowMs)
        {
            int duration = _balance.CreatureRoll.DurationMs;
            long elapsed = math.clamp(nowMs - u.RollStartedAtMs, 0L, duration);
            float covered = u.RollDistanceM * elapsed / duration;
            float step = covered - (u.RollDistanceM - u.RollRemainingM);
            u.RollRemainingM = u.RollDistanceM - covered;
            if (step <= 0f)
            {
                return;
            }

            float3 up = Up(u.Position);
            float3 heading = Tangent(up, u.RollHeading, -u.Forward);
            float angle = step / _planet.Radius;
            float3 forward = u.Forward;
            PlaceIfAllowed(u, math.normalize(up * math.cos(angle) + heading * math.sin(angle)));
            u.Forward = Tangent(Up(u.Position), forward);
            u.RollHeading = Tangent(Up(u.Position), heading);
        }

        /// <summary>Removes a wild unit from play (captured, or left behind when its region unloads).</summary>
        /// <remarks>Pre: unitId is a Wild unit. Post: !Fielded, !Engaged. Side effects: none beyond that.</remarks>
        public void Remove(int unitId)
        {
            EncounterUnit u = Get(unitId);
            Contract.Requires(u.Side == EncounterSide.Wild, "only wild units are removed");
            u.Fielded = false;
            u.Engaged = false;
            u.Provoked = false;
            u.WantsEngage = false;
        }

        /// <summary>Puts a wild unit taken out with <see cref="Remove"/> back into play where it stood (leaving an indoor dungeon).</summary>
        /// <remarks>
        /// REQ: docs/decisions/ADR-0011-interior-dungeon-sphere.md — surface wilds sit out while the party is indoors.
        /// Pre: unitId is a Wild unit that is not trainer-owned and not Fielded.
        /// Post: Fielded; still !Engaged, !Provoked and not waiting to engage; position, HP and knocked-out state unchanged.
        /// Side effects: none beyond that.
        /// </remarks>
        public void Restore(int unitId)
        {
            EncounterUnit u = Get(unitId);
            Contract.Requires(u.Side == EncounterSide.Wild && !u.IsTrainerOwned, "only non-trainer wild units are restored");
            Contract.Requires(!u.Fielded, "unit is already in play");
            Contract.Requires(!u.IsHidden, "a hidden unit comes back through ReturnHome");
            u.Fielded = true;
        }

        /// <summary>Whether a wild unit is fighting or about to (engaged, waiting for a slot, provoked, or a confrontation ally).</summary>
        /// <remarks>
        /// REQ: creature-ecology.md#晝夜活動性 — an individual in combat leaves only after the fight.
        /// Pre: unitId indexes Units. Post: none. Side effects: none.
        /// </remarks>
        public bool IsInCombat(int unitId)
        {
            EncounterUnit u = Get(unitId);
            return u.Engaged || u.WantsEngage || u.Provoked || u.IsConfrontationAlly;
        }

        /// <summary>Takes a wild unit off the map outside its active day phase.</summary>
        /// <remarks>
        /// REQ: creature-ecology.md#晝夜活動性.
        /// Pre: unitId is a Fielded, not fainted, not trainer-owned, not boss Wild unit with !IsInCombat(unitId).
        /// Post: !Fielded, IsHidden; idle wander restarts on return (route progress and HP kept).
        /// Side effects: mutates the unit.
        /// </remarks>
        public void Hide(int unitId)
        {
            EncounterUnit u = Get(unitId);
            Contract.Requires(u.Side == EncounterSide.Wild && !u.IsTrainerOwned && !u.IsBoss, "only plain wild units hide");
            Contract.Requires(u.IsActive, "only an active unit hides");
            Contract.Requires(!IsInCombat(unitId), "a fighting unit leaves only after the fight");
            u.Fielded = false;
            u.IsHidden = true;
            u.HasWanderTarget = false;
            u.WanderResumeMs = WanderUnscheduled;
            u.Returning = false;
        }

        /// <summary>Puts a hidden wild unit back on the map at its home when its active phase starts.</summary>
        /// <remarks>
        /// REQ: creature-ecology.md#晝夜活動性 — it returns to its home range, not to where it hid.
        /// Pre: unitId is a Wild unit with IsHidden.
        /// Post: Fielded, !IsHidden, Position == Home, not engaged; next idle tick decides a new wander leg.
        /// Side effects: mutates the unit.
        /// </remarks>
        public void ReturnHome(int unitId)
        {
            EncounterUnit u = Get(unitId);
            Contract.Requires(u.Side == EncounterSide.Wild && u.IsHidden, "only a hidden wild unit returns");
            u.IsHidden = false;
            u.Fielded = true;
            u.Engaged = false;
            u.Provoked = false;
            u.WantsEngage = false;
            u.Position = u.Home;
            u.Forward = Tangent(Up(u.Home), u.Forward);
            u.HasWanderTarget = false;
            u.WanderResumeMs = WanderUnscheduled;
            u.Returning = false;
        }

        /// <summary>
        /// Makes the player character a target of wild units from now on (Q-C33, 2026-11-10). Hits on it go through
        /// <paramref name="vitals"/> (dodge-roll i-frames apply); reaching 0 HP raises one PlayerDowned event.
        /// </summary>
        /// <remarks>
        /// Pre: vitals non-null; no player attached yet; yinDefence, yangDefence &gt;= 1 (see <see cref="PlayerDefence.Compute"/>).
        /// Post: wild units may target <see cref="PlayerCharacterId"/> while !vitals.IsDowned; their hits use the
        ///       attack/defence ratio against these defences (combat.md#玩家角色的守).
        /// Side effects: keeps a reference to vitals; Tick mutates it through ApplyDamage.
        /// </remarks>
        public void AttachPlayer(PlayerVitals vitals, int yinDefence, int yangDefence)
        {
            Contract.Requires(vitals != null, "vitals must not be null");
            Contract.Requires(_player == null, "a player is already attached");
            Contract.Requires(yinDefence >= 1 && yangDefence >= 1, "player defences must be >= 1");
            _player = vitals;
            _playerYinDefence = yinDefence;
            _playerYangDefence = yangDefence;
        }

        /// <summary>Sets the life skills that give <paramref name="unitId"/>'s moves the harvest bonus on matching objects.</summary>
        /// <remarks>
        /// REQ: destructibles.md#傷害 (Q-C77) — the caster's own field_utility plus those of partners whose vessel matches;
        /// the caller resolves the vessel rule. Other team members and tools never count.
        /// Pre: unitId indexes Units; utilities non-null. Post: Units[unitId].HarvestUtilities is a copy of utilities.
        /// Side effects: mutates the unit.
        /// </remarks>
        public void SetHarvestUtilities(int unitId, IReadOnlyCollection<FieldUtility> utilities)
        {
            Contract.Requires(utilities != null, "utilities must not be null");
            var copy = new FieldUtility[utilities.Count];
            int i = 0;
            foreach (FieldUtility u in utilities) copy[i++] = u;
            Get(unitId).HarvestUtilities = copy;
        }

        /// <summary>The player starts a fight with a wild unit (Focus on it), whatever its habit.</summary>
        /// <remarks>
        /// Pre: unitId is an active Wild unit.
        /// Post: Engaged from the next Tick (if still active and the engagement cap allows, combat.md#交戰上限; otherwise it
        ///       waits for a slot); then it stays engaged until no intruder is within DisengageRadiusM. Engaged itself
        ///       is unchanged until then. No effect on a trainer-owned unit or while a trainer battle runs
        ///       (trainer-battles.md#共用規則).
        /// Side effects: mutates the unit.
        /// </remarks>
        public void Provoke(int unitId)
        {
            EncounterUnit u = Get(unitId);
            Contract.Requires(u.Side == EncounterSide.Wild && u.IsActive, "only an active wild unit can be provoked");
            if (u.IsTrainerOwned || _activeTrainer >= 0)
            {
                return;
            }

            if (IsConfrontationStandoff(unitId))
            {
                ActivateConfrontation(u.ConfrontationId, 1 - u.ConfrontationSide);
                return;
            }
            // Deferred to the Tick: input is read before the host's between-battles step, and an Engaged flag set here
            // would make that step's level-ups look mid-fight (SetLevel's Q-C31 guard).
            u.Provoked = true;
        }

        /// <summary>Territory radius (m) of a wild unit, from its individual habit (combat.md#野生領域).</summary>
        /// <remarks>Pre: unitId is a Wild unit. Post: >= 0; 0 means it never starts a fight by proximity. Side effects: none.</remarks>
        public float TerritoryRadiusM(int unitId) => _balance.Territory.RadiusMm(WildOf(unitId).Habit) * 0.001f;

        /// <summary>Route / area radius (m) of a wild unit around Home, from its niche (creature-ecology.md).</summary>
        /// <remarks>Pre: unitId is a Wild unit. Post: > 0, or 0 for an unbounded_random niche (no home range). Side effects: none.</remarks>
        public float WanderRadiusM(int unitId) => WildOf(unitId).Niche.RadiusMm * 0.001f;

        private WildIndividual WildOf(int unitId)
        {
            EncounterUnit u = Get(unitId);
            Contract.Requires(u.Side == EncounterSide.Wild && u.Individual != null, "unit must be a wild unit");
            return u.Individual;
        }

        /// <summary>Triggers temporary combat overload for <paramref name="unitId"/> (Q-C12).</summary>
        /// <remarks>
        /// Pre: unitId indexes Units.
        /// Post: returns Ok and sets Combatant.IsOverloaded iff inCombat, player side, fielded, alive, Adult stage,
        ///       overloadUnlocked, and not yet used in this combat; otherwise state unchanged.
        /// Side effects: mutates Combatant and _overloadedThisCombat on Ok.
        /// </remarks>
        public OverloadResult TryTriggerOverload(int unitId, bool inCombat, bool overloadUnlocked)
        {
            EncounterUnit u = Get(unitId);
            if (!inCombat)
            {
                return OverloadResult.NotInCombat;
            }

            if (u.Side != EncounterSide.Player)
            {
                return OverloadResult.NotPlayerSide;
            }

            if (!u.Fielded)
            {
                return OverloadResult.NotFielded;
            }

            if (u.Combatant.IsFainted)
            {
                return OverloadResult.Fainted;
            }

            if (u.BaseDef.Stage != CreatureStage.Adult)
            {
                return OverloadResult.NotAdult;
            }

            if (!overloadUnlocked)
            {
                return OverloadResult.NotUnlocked;
            }

            if (u.Combatant.IsOverloaded)
            {
                return OverloadResult.AlreadyOverloaded;
            }

            if (_overloadedThisCombat.Contains(unitId))
            {
                return OverloadResult.AlreadyUsedThisCombat;
            }

            BeginUnitOverload(u);
            _overloadedThisCombat.Add(unitId);
            return OverloadResult.Ok;
        }

        private void BeginUnitOverload(EncounterUnit u)
        {
            CreatureDef overloadForm = u.BaseDef.OverloadForm;
            if (overloadForm != null)
            {
                ApplyUnitForm(u, overloadForm, out CreatureStats scaled);
                FillElementTables(overloadForm, _overloadMastery, _overloadResist);
                u.Combatant.BeginOverload(scaled, _overloadMastery, _overloadResist);
            }
            else
            {
                u.Combatant.BeginOverload();
            }
        }

        /// <summary>Reverts all overloaded units and resets per-combat overload usage when combat ends (Q-C12).</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: every unit has Combatant.IsOverloaded == false and Def == BaseDef; once-per-combat lock cleared.
        /// Side effects: mutates overloaded combatants, unit forms and _overloadedThisCombat.
        /// </remarks>
        public void EndCombatOverload()
        {
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                u.Combatant.EndOverload();
                if (u.Def != u.BaseDef)
                {
                    ApplyUnitForm(u, u.BaseDef, out _);
                }
            }

            _overloadedThisCombat.Clear();
        }

        private static void FillElementTables(CreatureDef def, int[] mastery, int[] resist)
        {
            Array.Clear(mastery, 0, mastery.Length);
            foreach (ElementValue ev in def.Mastery)
            {
                mastery[(int)ev.Element] = ev.Value;
            }

            for (int e = 0; e < 10; e++)
            {
                resist[e] = def.GetResist((Element)e);
            }
        }

        private void ApplyUnitForm(EncounterUnit u, CreatureDef form, out CreatureStats scaled)
        {
            Contract.Requires(form != null && form.SignatureMove != null, "form needs a signature move");
            // The frozen CastContext names the old form's move; resolving it with the new form's volumes would mix the
            // two. No nowMs here, so the cooldown is kept (overload is the player's own choice, not an interruption).
            u.WindupSlot = EncounterUnit.NoWindup;
            scaled = form.Stats.AtLevel(u.Level);
            u.MoveDefs[0] = form.SignatureMove;
            u.MoveSlots[0] = CastMove.FromDef(form.SignatureMove);
            u.RangeClasses[0] = form.SignatureMove.RangeClass;
            for (int i = 0; i < u.Volumes.Length; i++)
            {
                u.Volumes[i] = BuildVolume(u.MoveDefs[i], u.IsBoss);
            }

            float radius = BodyRadiusFor(form.SizeClass);
            int collisionMm = _balance.Collision.BodyMm(form.SizeClass);
            if (u.IsBoss)
            {
                radius = radius * BossSizePermille / 1000f;
                collisionMm = ScaleBoss(collisionMm);
            }

            u.Def = form;
            u.BodyRadiusM = radius;
            u.CollisionRadiusM = collisionMm * 0.001f;
            u.Speed = scaled.Speed;
            float3 dir = math.normalizesafe(u.Position, new float3(0f, 1f, 0f));
            u.Position = GroundPoint(dir, radius);
            if (form.Trait != null)
            {
                var effects = new EffectSpec[form.Trait.Effects.Count];
                for (int i = 0; i < effects.Length; i++)
                {
                    effects[i] = EffectSpec.FromDef(form.Trait.Effects[i]);
                }

                u.Combatant.Book.SetInnateTrait(form.Trait.Id, TriggerSpec.FromDef(form.Trait.Trigger), effects);
            }
        }

        /// <summary>Remaining combat revive cooldown in ms at <paramref name="nowMs"/> (Q-C36).</summary>
        /// <remarks>Pre: nowMs in CombatTime. Post: 0..ReviveRules.CombatCooldownMs. Side effects: none.</remarks>
        public long ReviveCooldownRemainingMs(long nowMs)
        {
            CombatTime.Require(nowMs, 0);
            if (_lastCombatReviveMs < 0)
            {
                return 0;
            }

            long elapsed = nowMs - _lastCombatReviveMs;
            return elapsed >= ReviveRules.CombatCooldownMs ? 0 : ReviveRules.CombatCooldownMs - elapsed;
        }

        /// <summary>Revives a fainted player unit according to Q-C36 tier and combat rules.</summary>
        /// <remarks>
        /// Pre: unitId indexes Units; sourceTier is a defined PlanetSize; nowMs in CombatTime and >= unit's Book watermark.
        /// Post: returns InvalidUnit if not player side; NotFainted if alive; OnCooldown if inCombat within 60 s of
        ///       previous combat revive; Ok and unit.Combatant.Hp == ReviveRules.ComputeReviveHp(...) otherwise.
        /// Side effects: mutates Combatant and _lastCombatReviveMs on Ok.
        /// </remarks>
        public ReviveResult TryRevive(int unitId, ReviveSource source, PlanetSize sourceTier, bool inCombat, long nowMs)
        {
            EncounterUnit u = Get(unitId);
            if (u.Side != EncounterSide.Player)
            {
                return ReviveResult.InvalidUnit;
            }

            if (!u.Combatant.IsFainted)
            {
                return ReviveResult.NotFainted;
            }

            if (inCombat && ReviveCooldownRemainingMs(nowMs) > 0)
            {
                return ReviveResult.OnCooldown;
            }

            int hp = ReviveRules.ComputeReviveHp(u.Combatant.MaxHp, sourceTier, inCombat);
            u.Combatant.Revive(hp, nowMs);
            if (inCombat)
            {
                _lastCombatReviveMs = nowMs;
            }

            return ReviveResult.Ok;
        }

        /// <summary>Advances the fight to <paramref name="nowMs"/>.</summary>
        /// <remarks>
        /// Pre: nowMs > previous tick's nowMs (strictly increasing CombatTime); 0 &lt; dtMs &lt;= 1000; mainId is a fielded
        ///      Player unit or NoTarget; player position inside the combat shell.
        /// Post: Events lists, in order: resolutions of fields placed in earlier ticks (fields in placement order, targets
        ///       in id order), then each acting unit's cast and its resolutions in unit-id order (a new field resolves
        ///       at once); positions stay on the ground. Idle (not engaged) wild units wander by their niche
        ///       (creature-ecology.md#四種遊蕩模式): pause, then a leg whose speed and time budget are drawn from the
        ///       individual means; shuttle/loop walk a seeded route of up to 3 waypoints inside WanderRadiusM of Home,
        ///       bounded_random picks points inside that cap and unbounded_random steps from the current position. A
        ///       bounded unit never steps outside its cap (the step is undone and the leg ends); one left outside by a
        ///       fight first walks back (to Home, or its current waypoint). Arrival, a blocked step or an exhausted budget
        ///       ends the leg; routes keep their progress. Engagement is capped at WildEngageCapPerPlayer wild units
        ///       (combat.md#交戰上限) except while a boss is engaged; others that want to fight wait for a slot.
        ///       Last, overlapping bodies are pushed apart (combat.md#實體碰撞): active units (CollisionRadiusM) and the
        ///       character at playerPosition (balance body_mm.character), in two sweeps in unit-id order. Allies
        ///       yield fully to the character and supports to the directly controlled main. Other pairs split by
        ///       inverse footprint area. Crowds and blocked pushes may leave overlap. PlayerPush reports the feet shift.
        ///       AI probes ahead for sea (wild only) and restricted areas. At contact a blocked step slides along
        ///       the obstacle or stops when no turn is clear.
        ///       A unit already inside (spawned or pushed there) may move freely.
        ///       Windup (combat.md#前搖): an accepted cast with windup_ms > 0 (boss × boss.windup_permille) raises Cast and
        ///       resolves on the first Tick with nowMs >= WindupEndsAtMs, after that unit's steering, tracking the target
        ///       chosen at cast time; meanwhile the unit moves but starts no other cast. Fainting, recall, disengaging or
        ///       staggering cancels it, refunds its cooldown and raises Interrupted.
        ///       Stagger (combat.md#失衡與擊退): every damaging hit on a unit fills its gauge (capacity = MaxHp ×
        ///       stagger.gauge_hp_permille); full → Staggered for stagger.duration_ms (no casts, damage taken +bonus).
        ///       A hit of at least knockback_hp_permille of MaxHp pushes a non-boss target knockback_mm away from the
        ///       volume anchor. The player character neither staggers nor is knocked back.
        ///       Block (combat.md#格擋, Q-C56): decided once per tick before anything resolves — the main blocks while its
        ///       key is held (SetBlockHeld), a support while a wild windup targets it and it is not winding up; never while
        ///       rolling or guard-broken. A blocking unit casts nothing (raising the guard cancels its windup) and moves at
        ///       block.move_speed_permille; a blocked hit keeps (1000 − base_permille)/1000 of its damage (shield_permille when
        ///       the unit holds a shield, crafting.md#穿戴與數值) and adds its
        ///       pre-block damage to the stance gauge; full → GuardBroken for guard_break_ms (no block, cast or movement).
        ///       A perfect block (release within perfect_window_ms) also raises PerfectBlock and Reflected: the attacker
        ///       takes block.reflect_percent of the move's damage at its own resist, which fills its stagger gauge.
        ///       Shield traits (Q-A41): Thorns adds block.thorns_percent to every blocked hit's return; Mirror uses
        ///       block.mirror_reflect_percent for a perfectly blocked projectile; Planted holds the unit still while
        ///       blocking and fully blocks hits from within block.planted_front_half_angle_deg of its facing.
        ///       Roll (combat.md#完美閃避): within creature_roll.invulnerable_ms of TryRoll hits become MISS with no roll
        ///       drawn; contact within perfect_dodge_ms also raises PerfectDodge and staggers the attacker. A rolling unit
        ///       travels its roll distance at constant speed and neither steers nor casts.
        /// Side effects: mutates units, the combat stream and each wandering unit's own stream, Events and PlayerPush.
        ///          No allocation after warm-up.
        /// </remarks>
        public void Tick(long nowMs, int dtMs, float3 playerPosition, in AiCommand command, int mainId)
        {
            Contract.Requires(nowMs > _lastTickMs, "ticks must strictly advance CombatTime");
            Contract.Requires(dtMs > 0 && dtMs <= 1000, "dtMs must be 1..1000");
            long previousMs = _lastTickMs;
            _lastTickMs = nowMs;
            _resolvedBossAttacks.Clear();
            _landedBombs.Clear();
            _events.Clear();
            _objectEvents.Clear();
            // Units stand with their body centre one radius above the ground (GroundPoint); the character's position is
            // its feet, so lift it the same way to keep MoveGeometry's height test consistent.
            _playerCenter = playerPosition + Up(playerPosition) * PlayerBodyRadiusM;
            _mainId = mainId;
            StepChemistryPrune(nowMs);
            UpdateEngagement(playerPosition, nowMs, dtMs);
            if (_playerMasterMode)
            {
                EnsureActivePlayerSourceValid(nowMs);
            }
            else if (_playerHpPool != null)
            {
                SyncPlayerStatusToSelected();
            }

            UpdateBlocking(nowMs, dtMs);
            UpdatePlayerMasterBlocking(nowMs, dtMs);

            // Fields placed in earlier ticks resolve before any unit acts, in placement order, so every peer sees the same
            // RNG draw order. Their tick-0 resolution already happened inside the placing TryCast.
            ResolveFields(previousMs, nowMs);
            StepPlayerMasterWindup(nowMs);

            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (!u.IsActive)
                {
                    u.LastMoveSpeedMs = 0f;
                    if (u.WindupSlot != EncounterUnit.NoWindup)
                    {
                        CancelWindup(u, nowMs);
                    }

                    continue;
                }

                u.LastMoveSpeedMs = 0f;
                DrainStagger(u, nowMs, dtMs);
                UpdateUnitAilments(u, nowMs);
                if (!u.IsActive)
                {
                    continue;
                }

                if (u.Combatant.Ailments.IsFrozen(nowMs))
                {
                    if (u.WindupSlot != EncounterUnit.NoWindup)
                    {
                        CancelWindup(u, nowMs);
                    }

                    u.IsBlocking = false;
                    continue;
                }

                bool player = u.Side == EncounterSide.Player;
                if (u.IsGuardBroken(nowMs))
                {
                    if (u.WindupSlot != EncounterUnit.NoWindup)
                    {
                        CancelWindup(u, nowMs);
                    }

                    continue;
                }

                if (u.RollRemainingM > 0f)
                {
                    // The tick that finishes the travel is still a roll tick: no steering on top of the last step.
                    RollStep(u, nowMs);
                    continue;
                }

                if (IsRolling(u, nowMs))
                {
                    continue;
                }

                if (!player && !u.Engaged && !u.IsConfrontationAlly)
                {
                    if (u.WindupSlot != EncounterUnit.NoWindup)
                    {
                        CancelWindup(u, nowMs);
                    }

                    if (IsConfrontationStandoff(u.Id))
                    {
                        FaceConfrontationOpponent(u);
                    }
                    else if (u.IsFleeingAlert)
                    {
                        float3 away = u.Position - playerPosition;
                        float3 upU = Up(u.Position);
                        float3 awayTan = away - upU * math.dot(away, upU);
                        if (math.lengthsq(awayTan) > 1e-6f)
                        {
                            float3 fleeDir = math.normalize(upU + math.normalize(awayTan) * 0.25f);
                            Steer(u, fleeDir, nowMs, dtMs, 1000);
                        }
                    }
                    else if (!u.IsFriendlyAfterConfrontation)
                    {
                        Wander(u, nowMs, dtMs);
                    }

                    continue;
                }

                bool playerSide = player || u.IsConfrontationAlly;
                EncounterUnit partner = PartnerOf(u);
                AiRole role = !_playerMasterMode && player && u.Id == mainId ? AiRole.Main : AiRole.Support;
                if (_directControl && !_playerMasterMode && player && role == AiRole.Main)
                {
                    // REQ: combat.md (Q-C55) — direct player control replaces AI movement and auto-casting for the main.
                    if (_directTargetId == ObjectTargetId && ObjectFocusIntact())
                    {
                        FillObjectEnemy(u);
                        u.TargetId = ObjectTargetId;
                    }
                    else
                    {
                        u.TargetId = IsValidEnemy(u, _directTargetId) ? _directTargetId : CombatAi.NoTarget;
                    }

                    float3 up = Up(u.Position);
                    float3 moveTan = _directMoveTangent - up * math.dot(up, _directMoveTangent);
                    if (math.lengthsq(moveTan) > 1e-6f)
                    {
                        float3 destDir = math.normalize(up + math.normalize(moveTan) * 0.25f);
                        Steer(u, destDir, nowMs, dtMs, BlockMoveSpeedPermille(u));
                        if (!u.IsActive)
                        {
                            if (u.WindupSlot != EncounterUnit.NoWindup)
                            {
                                CancelWindup(u, nowMs);
                            }

                            continue;
                        }
                    }

                    float3 faceTan = _directFacingTangent - up * math.dot(up, _directFacingTangent);
                    if (math.lengthsq(faceTan) > 1e-6f)
                    {
                        u.Forward = math.normalize(faceTan);
                    }

                    if (u.WindupSlot != EncounterUnit.NoWindup && nowMs >= u.WindupEndsAtMs)
                    {
                        ResolveWindup(u, partner, nowMs);
                    }

                    continue;
                }

                AiCommand cmd = player && role == AiRole.Main ? command : new AiCommand(AiCommandKind.Free, CombatAi.NoTarget);
                bool onObject = player && cmd.Kind == AiCommandKind.Focus && cmd.TargetId == ObjectTargetId && ObjectFocusIntact();
                if (cmd.Kind == AiCommandKind.Focus && !onObject && !IsValidEnemy(u, cmd.TargetId))
                {
                    cmd = new AiCommand(AiCommandKind.Free, CombatAi.NoTarget);
                }

                // REQ: combat.md#支援模式 — only a focus mode hands the main's target to the support.
                int mainTarget = role == AiRole.Support && mainId >= 0 && SupportFocuses ? _units[mainId].TargetId
                    : CombatAi.NoTarget;
                float3 leashAnchor = playerSide ? playerPosition : u.Home;
                if (onObject)
                {
                    FillObjectEnemy(u);
                }
                else
                {
                    FillEnemies(u);
                }

                FillOptions(u, nowMs);
                var input = new AiInput(u.Position, u.Def.AiStyle, role, cmd, mainTarget, leashAnchor,
                    partner != null, partner != null ? partner.Position : float3.zero,
                    u.Combatant.Hp, u.Combatant.MaxHp,
                    partner != null ? partner.Combatant.Hp : 1, partner != null ? partner.Combatant.MaxHp : 1);
                AiDecision d = CombatAi.Decide(_planet, _balance.Ai, input, _enemyBuffer, _optionBuffer);
                if (!playerSide && u.AiTier != ComputerAiTier.Wild)
                {
                    ApplyComputerAiTactics(u, partner, ref d, nowMs);
                }

                u.TargetId = d.TargetId;

                Steer(u, d.DestinationDirection, nowMs, dtMs, BlockMoveSpeedPermille(u));
                if (!u.IsActive)
                {
                    if (u.WindupSlot != EncounterUnit.NoWindup)
                    {
                        CancelWindup(u, nowMs);
                    }

                    continue;
                }

                if (d.TargetId != CombatAi.NoTarget)
                {
                    u.Forward = TangentToward(u.Position, TargetPosition(d.TargetId), u.Forward);
                }

                // REQ: combat.md#前搖. The windup resolves after this tick's steering, so it hits where the caster and
                // its target are now (tracking), and a unit never starts a second cast while one is winding up.
                if (u.WindupSlot != EncounterUnit.NoWindup)
                {
                    if (nowMs >= u.WindupEndsAtMs)
                    {
                        ResolveWindup(u, partner, nowMs);
                    }
                }
                else if (d.CastSlot != CombatAi.NoCast && !u.IsStaggered(nowMs) && !u.IsBlocking)
                {
                    TryCast(u, partner, d.CastSlot, d.TargetId, nowMs);
                }
            }

            StepLightning(previousMs, nowMs, playerPosition);
            StepQuakes(previousMs, nowMs, playerPosition);
            StepGeothermal(previousMs, nowMs, playerPosition);
            StepUnderwater(previousMs, nowMs, playerPosition);
            StepFire(previousMs, nowMs);
            StepWeatherInteractions(previousMs, nowMs, playerPosition);
            BurnObjects(nowMs);
            AdvanceConfrontations();
            AdvanceCharacterFollower(nowMs);
            AdvanceTrainerBattle(nowMs);
            AdvanceMasterUnits(nowMs);
            if (_playerMasterMode)
            {
                RefreshPlayerMasterState(nowMs, emitSwitchEvent: true);
            }
            Separate(playerPosition);
            if (_cabins != null) StepSpace(playerPosition, dtMs);
            if (_temples != null) StepTemple(playerPosition, nowMs);
            StepDungeonPulse(previousMs, nowMs, dtMs, playerPosition);
            bool inCombat = AnyActiveEngaged() || _activeTrainer >= 0 || HasActiveConfrontation;
            if (_wasInCombat && !inCombat)
            {
                PlayerOverloadGauge.Reset();
            }

            _wasInCombat = inCombat;
        }

        private void BurnObjects(long nowMs)
        {
            if (_objects == null)
            {
                return;
            }

            _burntBuffer.Clear();
            _objects.Tick(nowMs, _burntBuffer);
            foreach (int index in _burntBuffer)
            {
                EmitDestroyed(index, NoSource, 0);
            }
        }

        // REQ: destructibles.md#誰能打 — every damaging volume resolves against every object it touches; objects never roll
        // and never draw from the combat stream (destructibles.md#傷害), so attaching them leaves combat replays unchanged.
        private void ResolveObjects(int casterId, EncounterSide casterSide, in CastContext ctx, in HitVolume volume,
            float3 anchor, float3 forward, long nowMs)
        {
            if (_objects == null || !ctx.Move.DealsDamage)
            {
                return;
            }

            float reachM = ((long)volume.ReachMm + volume.WidthMm + volume.HalfHeightMm) * 0.001f + _objectIndex.MaxHitRadiusM;
            _candidateBuffer.Clear();
            _objectIndex.Query(anchor, reachM, _candidateBuffer);
            foreach (DestructibleCandidate c in _candidateBuffer)
            {
                if (_objects.IsDestroyed(c.Id) ||
                    !MoveGeometry.Overlaps(volume, _planet, anchor, forward, c.Center, c.HitRadiusM))
                {
                    continue;
                }

                int index = _objects.IndexOf(c.Id);
                if (index < 0)
                {
                    index = _objects.Register(c.Id, c.Composition, c.VolumeL, c.Center);
                }

                // REQ: destructibles.md#傷害 — the caster's life skill on its matching substance: ×harvest, and a break is a harvest.
                // REQ: planet-world.md#礦物 (Q-W66) — an earth or metal move mines any mineral the same way.
                bool mined = c.Mineral && HarvestRules.MinesByMove(ctx.Move.Element);
                bool harvest = casterId >= 0 && casterId < _units.Count && (mined ||
                    HarvestRules.AnyHarvests(_units[casterId].HarvestUtilities, c.Composition.Dominant.Id));
                int scalePermille = harvest ? _balance.HarvestDamagePermille : 1000;
                if (ctx.DamageScalePermille != 1000)
                {
                    scalePermille = (int)math.max(1L, ((long)scalePermille * ctx.DamageScalePermille + 500) / 1000);
                }

                ObjectHitResult r = _objects.ApplyHit(index, ctx.Move.Element,
                    ctx.EffectivePower, ctx.MasteryPercent, nowMs, scalePermille);
                _objectEvents.Add(new ObjectEvent(ObjectEventKind.Hit, c.Id, casterId, r.Damage, r.Reactions, r.Cause,
                    default, ctx.Move.Power));
                OnObjectHitChemistry(casterId, casterSide, c, r, ctx, nowMs);
                if (r.Destroyed)
                {
                    MiningHit mining = !c.Mineral ? MiningHit.None : mined ? MiningHit.EarthMetalMove : MiningHit.OtherMove;
                    EmitDestroyed(index, casterId, ctx.Move.Power, harvest, harvest && mined, mining, c.GemElement);
                }

                if ((r.Reactions & ObjectReaction.Blasted) != 0)
                {
                    QueueBlast(c.Center);
                }
            }
        }

        private void EmitDestroyed(int index, int sourceId, int power, bool harvested = false, bool mined = false,
            MiningHit mining = MiningHit.None, Element? gemElement = null)
        {
            // REQ: destructibles.md#影素材 — night is judged where the object stood.
            ObjectDrop drop = _objects.RollDrop(index, _isNight(_planet.ToDirection(_objects.CenterOf(index))), ref _objectRng,
                mining, gemElement);
            _objectEvents.Add(new ObjectEvent(ObjectEventKind.Destroyed, _objects.IdOf(index), sourceId, 0,
                ObjectReaction.None, _objects.CauseOf(index), drop, power, harvested, mined));
        }

        /// <summary>Breaks an intact destructible obstacle immediately via the <c>OpenObstacle</c> life skill.</summary>
        /// <remarks>
        /// REQ: docs/design/field-utilities.md#4-主動生活主動技.
        /// Pre: <paramref name="nowMs"/> &gt;= 0.
        /// Post: returns true and appends a Destroyed <see cref="ObjectEvent"/> if the object existed and broke.
        /// Side effects: mutates destructible state and <see cref="ObjectEvents"/>.
        /// </remarks>
        public bool TryBreakObstacle(in DestructibleCandidate candidate, int sourceId, long nowMs)
        {
            Contract.Requires(nowMs >= 0, "nowMs must be >= 0");
            if (_objects == null || _objects.IsDestroyed(candidate.Id))
            {
                return false;
            }

            int index = _objects.IndexOf(candidate.Id);
            if (index < 0)
            {
                index = _objects.Register(candidate.Id, candidate.Composition, candidate.VolumeL, candidate.Center);
            }

            ObjectHitResult r = _objects.ApplyHit(index, Element.Earth, 10_000, 200, nowMs, _balance.HarvestDamagePermille);
            if (!r.Destroyed)
            {
                r = _objects.ApplyHit(index, Element.Earth, 100_000, 200, nowMs, _balance.HarvestDamagePermille);
            }

            if (!r.Destroyed)
            {
                return false;
            }

            bool mined = candidate.Mineral;
            EmitDestroyed(index, sourceId, 200, true, mined,
                mined ? MiningHit.EarthMetalMove : MiningHit.None, candidate.GemElement);
            return true;
        }

        /// <summary>
        /// Reach (m) for close interaction with an idle wild (observe / provoke / pet), measured between body edges.
        /// REQ: combat.md#近身互動 (D0-W3); 3 m is the value decided in Q-D2 (2026-11-10).
        /// </summary>
        public const float InteractRadiusM = 3f;

        /// <summary>The idle wild unit the character at <paramref name="playerPosition"/> can interact with, if any.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns the id of the active, not Engaged, not Provoked and not waiting-to-engage Wild unit whose body edge is within
        ///       InteractRadiusM of the character's body edge (arc on the sphere minus both collision radii), the
        ///       smallest such gap winning and ties going to the lower id; -1 when there is none.
        /// Side effects: none.
        /// </remarks>
        public int NearestInteractable(float3 playerPosition)
        {
            float3 here = Up(playerPosition);
            float character = _balance.Collision.CharacterMm * 0.001f;
            int best = -1;
            float bestGap = float.MaxValue;
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (u.Side != EncounterSide.Wild || !u.IsActive || u.Engaged || u.Provoked || u.WantsEngage ||
                    u.IsConfrontationAlly || u.IsTrainerOwned)
                {
                    continue;
                }

                float gap = ArcM(here, Up(u.Position), _planet.Radius) - u.CollisionRadiusM - character;
                if (gap <= InteractRadiusM && gap < bestGap)
                {
                    best = i;
                    bestGap = gap;
                }
            }

            return best;
        }

        /// <summary>Sweeps of the pairwise push-out per Tick.</summary>
        /// <remarks>Pre: none. Post: >= 1. Side effects: none.</remarks>
        public const int SeparationPasses = 2;

        // REQ: combat.md#實體碰撞 (D0-W2). Runs after every move of the tick, so this tick's casts used un-separated
        // positions; the shift is at most a body width. Two sweeps settle a pair and most 3-body pile-ups; residual overlap
        // in a crowd is left to later ticks rather than iterating to convergence, keeping the cost O(passes × n²), n ≤ 32.
        private void Separate(float3 playerPosition)
        {
            float r = _planet.Radius;
            float invR = 1f / r;
            float3 playerStart = Up(playerPosition);
            float3 playerDir = playerStart;
            float playerRadius = _balance.Collision.CharacterMm * 0.001f;

            _sepUnits.Clear();
            _sepDirs.Clear();
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (u.IsActive)
                {
                    _sepUnits.Add(u);
                    _sepDirs.Add(Up(u.Position));
                }
            }

            int activeCount = _sepUnits.Count;
            for (int pass = 0; pass < SeparationPasses; pass++)
            {
                for (int i = 0; i < activeCount; i++)
                {
                    EncounterUnit a = _sepUnits[i];
                    float ra = a.CollisionRadiusM;
                    float3 da = _sepDirs[i];

                    for (int j = i + 1; j < activeCount; j++)
                    {
                        EncounterUnit b = _sepUnits[j];
                        float rb = b.CollisionRadiusM;
                        float3 db = _sepDirs[j];
                        float maxChord = (ra + rb) * invR + 1e-5f;
                        if (math.distancesq(da, db) > maxChord * maxChord)
                        {
                            continue;
                        }

                        bool allied = a.Side == EncounterSide.Player && b.Side == EncounterSide.Player;
                        bool controlled = allied && _directControl && !_playerMasterMode;
                        if (PushApart(ref da, ra, ref db, rb, r, controlled && a.Id == _mainId, controlled && b.Id == _mainId))
                        {
                            if (!math.all(da == _sepDirs[i])) PlaceIfAllowed(a, da);
                            if (!math.all(db == _sepDirs[j])) PlaceIfAllowed(b, db);
                            da = Up(a.Position);
                            _sepDirs[i] = da;
                            _sepDirs[j] = Up(b.Position);
                        }
                        else
                        {
                            da = _sepDirs[i];
                        }
                    }

                    float playerChord = (ra + playerRadius) * invR + 1e-5f;
                    if (math.distancesq(da, playerDir) <= playerChord * playerChord &&
                        PushApart(ref da, ra, ref playerDir, playerRadius, r, false, a.Side == EncounterSide.Player))
                    {
                        PlaceIfAllowed(a, da);
                        _sepDirs[i] = Up(a.Position);
                    }
                }
            }

            // Rotating the feet about the centre keeps their altitude; the character's ground probe re-seats it.
            _playerPush = math.all(playerDir == playerStart)
                ? float3.zero
                : _planet.Center + playerDir * math.length(playerPosition - _planet.Center) - playerPosition;
        }

        // atan2(|a×b|, a·b) instead of acos(a·b): body-scale arcs at R ≥ 320 are ~1e-3 rad, where float acos near 1 is off
        // by ~2 cm (dθ ≈ ε/θ); the cross-product form keeps sub-millimetre accuracy.
        private static float ArcM(float3 a, float3 b, float planetRadius)
        {
            return math.atan2(math.length(math.cross(a, b)), math.dot(a, b)) * planetRadius;
        }

        // REQ: combat.md#只在陸地. A push never moves a wild onto the sea, nor any unit into a building or a wild into a settlement;
        // its share of the overlap stays unresolved and later ticks (or the other body's own share) settle it.
        private void PlaceIfAllowed(EncounterUnit u, float3 direction)
        {
            long nowMs = _lastTickMs >= 0 ? _lastTickMs : 0;
            if (u.Side == EncounterSide.Wild && IsEffectiveSea(direction, nowMs))
            {
                return;
            }

            if (EntersRestrictedArea(u, Up(u.Position), direction))
            {
                return;
            }

            Place(u, direction);
        }

        private bool IsStepBlocked(EncounterUnit u, float3 from, float3 to, long nowMs,
            ref int fromBlocked, ref int fromSettlement)
        {
            if (u.Side == EncounterSide.Wild && IsEffectiveSea(to, nowMs))
            {
                return true;
            }

            if (fromBlocked != 1 && _surface.IsBlocked(to, u.CollisionRadiusM))
            {
                if (fromBlocked < 0)
                {
                    fromBlocked = _surface.IsBlocked(from, u.CollisionRadiusM) ? 1 : 0;
                }

                if (fromBlocked == 0)
                {
                    return true;
                }
            }

            if (u.Side == EncounterSide.Wild && _isInsideSettlement != null &&
                fromSettlement != 1 && _isInsideSettlement(to, u.CollisionRadiusM))
            {
                if (fromSettlement < 0)
                {
                    fromSettlement = _isInsideSettlement(from, u.CollisionRadiusM) ? 1 : 0;
                }

                if (fromSettlement == 0)
                {
                    return true;
                }
            }

            return false;
        }

        private bool EntersRestrictedArea(EncounterUnit u, float3 from, float3 to) =>
            EntersBuilding(u, from, to) || EntersSettlement(u, from, to);

        // REQ: planet-world.md#道路與建築. Only entering is refused: a unit that starts inside a footprint (a spawn on a lot,
        // a push from a third body) must be able to walk out, or it would be frozen for the rest of the run.
        private bool EntersBuilding(EncounterUnit u, float3 from, float3 to)
        {
            return _surface.IsBlocked(to, u.CollisionRadiusM) && !_surface.IsBlocked(from, u.CollisionRadiusM);
        }

        private bool EntersSettlement(EncounterUnit u, float3 from, float3 to)
        {
            return u.Side == EncounterSide.Wild && _isInsideSettlement != null &&
                _isInsideSettlement(to, u.CollisionRadiusM) && !_isInsideSettlement(from, u.CollisionRadiusM);
        }

        private bool IsInsideSettlement(EncounterUnit u, float3 direction)
        {
            return u.Side == EncounterSide.Wild && _isInsideSettlement != null &&
                _isInsideSettlement(direction, u.CollisionRadiusM);
        }

        private void Place(EncounterUnit u, float3 direction)
        {
            u.Position = GroundPoint(direction, u.BodyRadiusM);
            u.Forward = Tangent(direction, u.Forward);
        }

        // Moves two unit directions apart along their great circle until the arc between them is ra + rb; the larger
        // footprint (radius²) yields less. Coincident directions fall back to a's East (b) and its opposite (a), so the pair
        // still separates deterministically. Returns whether they overlapped.
        private static bool PushApart(ref float3 da, float ra, ref float3 db, float rb, float planetRadius,
            bool fixedA, bool fixedB)
        {
            float overlap = ra + rb - ArcM(da, db, planetRadius);
            if (overlap <= 0f)
            {
                return false;
            }

            // Tangent at a pointing to b is n×a, tangent at b pointing to a is −(n×b), with n = a×b; each body moves against
            // its own. Gate on |n| = sin θ rather than on the projection residual b − (a·b)a: for identical non-axial float
            // directions |a| ≠ 1 by ~1e-7, the residual is radial (not tangent) and passed a 1e-7 gate, so both headings
            // pointed the same way and the pair never separated (SOL W-B2-SOL-01). 1e-6 rad ≤ 1.3 mm at R = 1280.
            float3 n = math.cross(da, db);
            float3 headingB;
            float3 headingA;
            if (math.length(n) > 1e-6f)
            {
                headingA = -math.normalize(math.cross(n, da));
                headingB = math.normalize(math.cross(n, db));
            }
            else
            {
                headingB = PlanetFrame.FromUp(da).East;
                headingA = -headingB;
            }

            // REQ: docs/roadmap/game-design-review.md GD-09. Never re-normalize the stationary body.
            float wa = ra * ra;
            float wb = rb * rb;
            if (!fixedA)
            {
                float turnA = fixedB ? overlap / planetRadius : overlap * wb / (wa + wb) / planetRadius;
                da = math.normalize(da * math.cos(turnA) + headingA * math.sin(turnA));
            }
            if (!fixedB)
            {
                float turnB = fixedA ? overlap / planetRadius : overlap * wa / (wa + wb) / planetRadius;
                db = math.normalize(db * math.cos(turnB) + headingB * math.sin(turnB));
            }
            return true;
        }

        private void TryCast(EncounterUnit u, EncounterUnit partner, int slot, int targetId, long nowMs,
            bool requestPlusMove = false)
        {
            EncounterUnit src = SourceUnitOf(u);
            MoveCooldowns cds = CooldownsOf(u);
            CastMove move = src.Moves[slot];
            WeatherProfile weather = WeatherAt(Up(u.Position), nowMs);
            bool guardAttack = u.IsBlocking && u.Combatant.CanAttackWhileBlocking;
            int damageScalePermille = guardAttack ? _balance.Block.GuardAttackDamagePermille : 1000;
            int windupMs = WindupMsFor(u, slot, nowMs);
            if (windupMs == 0 && IsDungeonAttack(u, slot))
                windupMs = _balance.Effects.FieldTickMs;
            bool freePlus = src.Combatant.IsOverloaded;
            OverloadGauge gauge = u.Side == EncounterSide.Player ? PlayerOverloadGauge : u.Combatant.OverloadGauge;
            bool isPlusMove = freePlus || (requestPlusMove && gauge.AvailableSegments > 0);
            if (u.Combatant.BeginCast(slot, move, nowMs, weather, cds, out CastContext ctx,
                    damageScalePermille, guardAttack, _balance.WeaponTraits,
                    deferCooldown: windupMs > 0, isPlusMove: isPlusMove, plusTuning: _balance.PlusMove,
                    isNight: IsNightAtDirection(Up(u.Position), nowMs)) != CastResult.Accepted)
            {
                return;
            }

            if (isPlusMove && !freePlus)
            {
                gauge.TryConsumeSegment();
            }

            _events.Add(new EncounterEvent(EncounterEventKind.Cast, u.Id, targetId, slot, 0));
            if (isPlusMove)
            {
                _events.Add(new EncounterEvent(EncounterEventKind.PlusMoveUsed, u.Id, targetId, slot, 0));
            }

            if (windupMs > 0)
            {
                u.WindupSlot = slot;
                u.WindupTargetId = targetId;
                u.WindupDurationMs = windupMs;
                u.WindupContext = ctx;
                u.WindupIsGuardAttack = guardAttack;
                u.WindupStartedAtMs = nowMs;
                u.WindupEndsAtMs = nowMs + windupMs;
                return;
            }

            ResolveCast(u, partner, slot, targetId, ctx, weather, nowMs);
        }

        private int WindupMsFor(EncounterUnit u, int slot, long nowMs = 0)
        {
            EncounterUnit src = SourceUnitOf(u);
            int ms = src.MoveDefs[slot].WindupMs;
            if (u.IsBoss)
            {
                ms = (int)((long)ms * _balance.BossWindupPermille / 1000);
            }

            if (nowMs >= 0 && u.Combatant.Ailments.IsActive(Ailment.Shock, nowMs))
            {
                ms = (int)((long)ms * 125 / 100);
            }

            return ms;
        }

        // REQ: combat.md#前搖 — the hit tracks the target chosen at cast time; a target that is gone falls back to the
        // caster's current facing, like a cast with no target.
        private void ResolveWindup(EncounterUnit u, EncounterUnit partner, long nowMs)
        {
            int slot = u.WindupSlot;
            int targetId = u.WindupTargetId;
            CastContext ctx = u.WindupContext;
            bool targetAlive = targetId == ObjectTargetId ? ObjectFocusIntact() : IsValidEnemy(u, targetId);
            if (!targetAlive)
            {
                targetId = CombatAi.NoTarget;
            }
            else
            {
                u.Forward = TangentToward(u.Position, TargetPosition(targetId), u.Forward);
            }

            if (IsDungeonAttack(u, slot) && !CanResolveDungeonAttack(u, nowMs))
            {
                // The cast remains interruptible. Resources were paid once, cooldown starts only on resolution.
                u.WindupStartedAtMs = nowMs;
                u.WindupEndsAtMs = nowMs + u.WindupDurationMs;
                _events.Add(new EncounterEvent(EncounterEventKind.Cast, u.Id, targetId, slot, 0));
                return;
            }

            u.WindupSlot = EncounterUnit.NoWindup;
            u.WindupIsGuardAttack = false;
            CooldownsOf(u).Start(slot, nowMs, ctx.CooldownMs);
            ResolveCast(u, partner, slot, targetId, ctx, WeatherAt(Up(u.Position), nowMs), nowMs);
        }

        private void CancelWindup(EncounterUnit u, long nowMs)
        {
            int slot = u.WindupSlot;
            u.WindupSlot = EncounterUnit.NoWindup;
            u.WindupIsGuardAttack = false;
            MoveCooldowns cds = CooldownsOf(u);
            if (!cds.IsReady(slot, nowMs))
            {
                cds.Refund(slot, nowMs);
            }

            _events.Add(new EncounterEvent(EncounterEventKind.Interrupted, u.Id, CombatAi.NoTarget, slot, 0));
        }

        private HitVolume CastVolume(EncounterUnit u, int slot, in CastContext ctx)
        {
            EncounterUnit src = SourceUnitOf(u);
            // u.Volumes stays unbounded so range modifiers scale the raw value; the planet cap comes last (Q-D1).
            HitVolume volume = EffectMath.ApplyRange(src.Volumes[slot], src.RangeClasses[slot],
                ctx.RangePercentSum, _balance.Stats, _balance.Effects);
            if (ctx.IsPlusMove && ctx.PlusRangeBonusPercent > 0)
            {
                volume = MoveGeometry.ScaleAoE(volume, ctx.PlusRangeBonusPercent);
            }

            if (IsPositionUnderwater(u.Position))
            {
                int uwBonus = UnderwaterCombatRules.HitVolumeBonusPercent(true, ctx.Move.Element);
                if (uwBonus > 0)
                {
                    volume = MoveGeometry.ScaleAoE(volume, uwBonus);
                }
            }

            return MoveGeometry.ApplyPlanetCap(volume, src.RangeClasses[slot], _rangeCapMm);
        }

        private void AimCast(EncounterUnit u, int slot, int targetId, in HitVolume volume,
            in WeatherProfile weather, ref Pcg32 rng, out float3 anchor, out float3 castForward)
        {
            castForward = u.Forward;
            if (weather.ProjectileDriftDegrees > 0f && SourceUnitOf(u).RangeClasses[slot] != RangeClass.Melee)
            {
                float maxRad = math.radians(weather.ProjectileDriftDegrees);
                float angleRad = ((rng.NextInt(0, 2001) - 1000) / 1000f) * maxRad;
                castForward = math.normalize(math.mul(quaternion.AxisAngle(Up(u.Position), angleRad), castForward));
            }

            anchor = u.Position;
            if (volume.Anchor == HitVolumeAnchor.AimPoint)
            {
                float3 aim = targetId >= 0 ? TargetPosition(targetId) : u.Position + castForward * (volume.CastDistanceMm * 0.001f);
                anchor = MoveGeometry.ResolveAnchor(volume, _planet, u.Position, aim);
            }
        }

        private static int FieldLifetime(MoveDef move, in CastContext ctx)
        {
            if (!ctx.IsPlusMove || ctx.PlusDurationBonusPercent <= 0) return move.FieldDurationMs;
            long scaled = ((long)move.FieldDurationMs * (100 + ctx.PlusDurationBonusPercent) + 50L) / 100L;
            return (int)Math.Min(scaled, EffectBook.MaxDurationMs);
        }

        private void ResolveCast(EncounterUnit u, EncounterUnit partner, int slot, int targetId, in CastContext ctx,
            in WeatherProfile weather, long nowMs)
        {
            EncounterUnit src = SourceUnitOf(u);
            HitVolume volume = CastVolume(u, slot, ctx);
            if (volume.Kind == HitVolumeKind.Caster)
            {
                Support(u, u, ctx, slot, nowMs);
                return;
            }

            if (volume.Kind == HitVolumeKind.Ally)
            {
                if (partner != null && MoveGeometry.Overlaps(volume, _planet, u.Position, u.Forward, partner.Position,
                        partner.BodyRadiusM))
                {
                    Support(u, partner, ctx, slot, nowMs);
                }

                return;
            }

            AimCast(u, slot, targetId, volume, weather, ref _rng, out float3 anchor, out float3 castForward);

            AffectDungeonSurface(ctx.Move.Element, volume, anchor, castForward, nowMs);
            if (src.MoveDefs[slot].Shape == MoveShape.Field)
            {
                int fieldLifeMs = FieldLifetime(src.MoveDefs[slot], ctx);
                var timeline = new FieldTimeline(nowMs, fieldLifeMs, _balance.Effects.FieldTickMs);
                var field = new PlacedField(u.Id, u.Side, slot, ctx, volume, anchor, castForward, timeline);
                _fields.Add(field);
                // nowMs - 1 makes the placement instant itself the first resolution (FieldTimeline.TicksDue contract).
                int due = timeline.TicksDue(nowMs - 1, nowMs);
                for (int k = 0; k < due; k++)
                {
                    ResolveVolume(u.Id, u.Side, slot, ctx, volume, anchor, castForward, nowMs);
                }

                return;
            }

            if (u.IsBoss && u.Side == EncounterSide.Wild)
                _resolvedBossAttacks.Add(new AttackArea(volume, anchor, castForward, nowMs, nowMs + 1));
            ResolveVolume(u.Id, u.Side, slot, ctx, volume, anchor, castForward, nowMs);

            if (volume.DashDistanceMm > 0)
            {
                // Hits are tested from the start position (the rect covers the whole path), then the caster moves.
                float3 end = MoveGeometry.ResolveDashEnd(volume, _planet, u.Position, castForward);
                float3 endDirection = _planet.ToDirection(end);
                // REQ: combat.md#只在陸地. A wild dash ending on the sea keeps the hits (already resolved) but not the
                // displacement, matching the "a step onto the sea does not move" steering rule (SOL W-B2-SOL-02).
                if (u.Side == EncounterSide.Wild && IsEffectiveSea(endDirection, nowMs))
                {
                    return;
                }

                // Same rule for a wall or settlement: a dash may not end inside a building (or settlement for wilds) it started outside of.
                if (EntersRestrictedArea(u, Up(u.Position), endDirection))
                {
                    return;
                }

                u.Position = GroundPoint(endDirection, u.BodyRadiusM);
                u.Forward = Tangent(Up(u.Position), u.Forward);
            }
        }

        private void ResolveVolume(int casterId, EncounterSide side, int slot, in CastContext ctx, in HitVolume volume,
            float3 anchor, float3 forward, long nowMs, bool fieldTick = false)
        {
            // One impact per cast. Lingering field damage caps at Medium in combat feedback.
            _surfaceHitResolved = fieldTick;
            bool casterIsAlly = side == EncounterSide.Player ||
                (casterId >= 0 && casterId < _units.Count && _units[casterId].IsConfrontationAlly);
            if (!casterIsAlly && _playerMasterMode)
            {
                EnsureActivePlayerSourceValid(nowMs);
            }

            bool playerOverlaps = !casterIsAlly &&
                (_activeTrainer >= 0 || !IsInSafeSettlement(_playerCenter, PlayerBodyRadiusM)) &&
                PlayerTargetable() &&
                MoveGeometry.Overlaps(volume, _planet, anchor, forward, _playerCenter, PlayerBodyRadiusM);
            int selectedPlayerId = !casterIsAlly ? SelectedPlayerUnitId() : CombatAi.NoTarget;
            bool selectedResolvedInLoop = false;
            ClearChemistryDirectHits();
            float3 casterPos = casterId == PlayerCharacterId ? _playerCenter
                : (casterId >= 0 && casterId < _units.Count ? _units[casterId].Position : anchor);
            bool casterInSteam = IsPositionInSteam(casterPos, nowMs);

            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit t = _units[i];
                // Any hostile volume hits every active enemy it touches (combat.md#場地 for fields; "被擊中即開戰" for the
                // rest), including a wild unit that has not engaged; the Engaged gate only governs AI target choice
                // (SOL D0-E1-01 for fields, D0-E2 E2-SOL-01 for caster/front volumes).
                bool targetIsAlly = t.Side == EncounterSide.Player || t.IsConfrontationAlly;
                bool eligible = casterIsAlly != targetIsAlly && t.IsActive;
                if (!eligible ||
                    (_activeTrainer < 0 && targetIsAlly && IsInSafeSettlement(t.Position, t.CollisionRadiusM)) ||
                    !MoveGeometry.Overlaps(volume, _planet, anchor, forward, t.Position, t.BodyRadiusM))
                {
                    continue;
                }

                // Deduplicate AoE hits overlapping both the player character and the selected Cosmos Beast: resolve once.
                if (_playerMasterMode && playerOverlaps && t.Id == selectedPlayerId)
                {
                    continue;
                }

                if (t.Id == selectedPlayerId)
                {
                    selectedResolvedInLoop = true;
                }

                bool isBackstrike = casterIsAlly && t.Side == EncounterSide.Wild && !t.Engaged &&
                    t.AlertState != AlertState.Alerted &&
                    AlertRules.IsBackstrikeAngle(_planet, t.Position, t.Forward, casterPos,
                        _balance.StealthEncounter.BackstrikeHalfAngleDeg);
                CastContext effectiveCtx = isBackstrike ? ctx.WithGuaranteedCrit(true) : ctx;
                if (casterInSteam || IsPositionInSteam(t.Position, nowMs))
                {
                    effectiveCtx = effectiveCtx.WithAccuracyDeltaOffset(-15);
                }

                int bonus = t.IsStaggered(nowMs) ? _balance.Stagger.DamageTakenBonusPercent : 0;
                if (IsUnitElement(t, Element.Metal) && IsSaltSprayAt(Up(t.Position), nowMs))
                {
                    // REQ: docs/design/weather.md#屬性 鹽霧 — Metal-element creatures suffer -10% effective defense (corrosion).
                    bonus += 10;
                }
                if (effectiveCtx.Move.Element == Element.Fire &&
                    (IsPositionUnderwater(casterPos) || IsPositionUnderwater(t.Position)))
                {
                    // REQ: docs/design/underwater.md#4 — Fire moves deal -30% power underwater.
                    bonus = Math.Max(0, bonus - 30);
                }
                if (t.Combatant.Ailments.IsActive(Ailment.Eclipse, nowMs))
                {
                    // Flank / back hit (+15% damage) when the attack arrives from beside or behind the target's facing.
                    float3 toAttacker = anchor - t.Position;
                    if (math.lengthsq(toAttacker) > 1e-6f && math.dot(math.normalize(toAttacker), t.Forward) <= 0.35f)
                    {
                        bonus += 15;
                    }
                }

                bool counterStanceActive = t.Side == EncounterSide.Wild && t.IsInCounterStance(nowMs);
                bool counterShattered = counterStanceActive &&
                    (effectiveCtx.IsPlusMove || effectiveCtx.WeaponTrait == WeaponTrait.BlockPierce);
                bool perfectBlock;
                bool blocked;
                if (counterShattered)
                {
                    t.CounterStanceUntilMs = nowMs;
                    t.AiBlockHeld = false;
                    t.IsBlocking = false;
                    perfectBlock = false;
                    blocked = false;
                }
                else
                {
                    perfectBlock = IsPerfectBlock(t, nowMs);
                    blocked = t.IsBlocking || perfectBlock;
                }

                long sinceRoll = nowMs - t.RollStartedAtMs;
                bool invulnerable = sinceRoll >= 0 && sinceRoll < _balance.CreatureRoll.InvulnerableMs;
                int blockTotal = blocked
                    ? PierceBlock(effectiveCtx.WeaponTrait, PlantedBlockPermille(t.Combatant.ShieldTrait, BlockTotalPermille(t, nowMs),
                        casterId, anchor, t.Position, t.Forward))
                    : 0;
                HitReport r = t.Combatant.ReceiveHostile(effectiveCtx, true, ref _rng, nowMs, bonus, math.min(1000, blockTotal),
                    invulnerable, airborne: false, isPerfectBlock: perfectBlock);
                bool hit = r.Outcome == HitOutcome.Hit;
                bool grazed = r.Outcome == HitOutcome.Graze;
                UpdateBossStage(t);
                // An i-frame dodge (Invulnerable) shows MISS; a failed evasion roll shows Graze damage (GD-02).
                EncounterEventKind outcomeEvent = hit ? EncounterEventKind.Hit
                    : grazed ? EncounterEventKind.Graze
                    : EncounterEventKind.Miss;
                _events.Add(new EncounterEvent(outcomeEvent, casterId, t.Id, slot, r.Damage, hit && r.Critical));
                if (hit)
                {
                    if (_hazardRooms != null && r.Damage > 0)
                        DungeonImpact(casterId, t.Position, r.Damage, t.Combatant.MaxHp,
                            t.Combatant.EffectiveResistPercent(effectiveCtx.Move.Element, nowMs), r.Fainted, r.Critical, nowMs);
                    RecordChemistryDirectHit(t.Id);
                    if (r.AilmentResult.Reaction == AilmentReactionKind.SteamExtinguish)
                    {
                        RegisterSteamCloud(t.Position, nowMs);
                    }

                    EmitAilmentEvents(casterId, t, r.AilmentResult, nowMs);

                    if (!r.Fainted && !perfectBlock && effectiveCtx.Move.Element == Element.Thunder &&
                        IsPositionUnderwater(t.Position))
                    {
                        // REQ: docs/design/underwater.md#4 — Thunder moves gain +25% Shock/Conductive buildup on underwater targets.
                        int extraBuildup = math.max(10, (effectiveCtx.Move.Power * 25 + 50) / 100);
                        int thunderResist = t.Combatant.EffectiveResistPercent(Element.Thunder, nowMs);
                        AilmentActionResult uwShock = t.Combatant.Ailments.ApplyBuildup(Ailment.Shock, extraBuildup,
                            thunderResist, 0, blocked, perfectBlock, 1000, 1000, effectiveCtx.MasteryPercent, effectiveCtx.Attack,
                            effectiveCtx.AttackerLevelPpm, t.Combatant.MaxHp, nowMs);
                        EmitAilmentEvents(casterId, t, uwShock, nowMs);
                    }

                    if (!r.Fainted && !perfectBlock && effectiveCtx.Move.Element == Element.Wood &&
                        (IsUnitWetOrInWater(t, nowMs) || IsRainAt(Up(t.Position), nowMs)))
                    {
                        int woodResist = t.Combatant.EffectiveResistPercent(Element.Wood, nowMs);
                        AilmentActionResult woodAr = t.Combatant.Ailments.ApplyBuildup(Ailment.Toxin, 35, woodResist, 0,
                            blocked, perfectBlock, 1000, 1000, effectiveCtx.MasteryPercent, effectiveCtx.Attack,
                            effectiveCtx.AttackerLevelPpm, t.Combatant.MaxHp, nowMs);
                        _chemistry.RecordBurst(t.Position, Element.Wood, AilmentReactionKind.None, 2.0f, nowMs);
                        EmitAilmentEvents(casterId, t, woodAr, nowMs);
                    }

                    if (casterIsAlly)
                    {
                        PlayerOverloadGauge.Add(_balance.OverloadGauge.GainOnHit);
                    }
                    else if (casterId >= 0 && casterId < _units.Count)
                    {
                        _units[casterId].Combatant.OverloadGauge.Add(_balance.OverloadGauge.GainOnHit);
                    }

                    if (r.Damage > 0)
                    {
                        if (targetIsAlly)
                        {
                            PlayerOverloadGauge.Add(_balance.OverloadGauge.GainOnDamageTaken);
                        }
                        else
                        {
                            t.Combatant.OverloadGauge.Add(_balance.OverloadGauge.GainOnDamageTaken);
                        }
                    }

                    if (isBackstrike)
                    {
                        _events.Add(new EncounterEvent(EncounterEventKind.Backstrike, casterId, t.Id, slot, r.Damage));
                    }
                }
                else if (grazed && r.Damage > 0)
                {
                    if (targetIsAlly)
                    {
                        PlayerOverloadGauge.Add(_balance.OverloadGauge.GainOnDamageTaken);
                    }
                    else
                    {
                        t.Combatant.OverloadGauge.Add(_balance.OverloadGauge.GainOnDamageTaken);
                    }
                }

                // REQ: docs/design/combat.md#電腦玩家-ai (GD-02) — enemy AI dodge rolls never stagger the player.
                if (invulnerable && sinceRoll < _balance.CreatureRoll.PerfectDodgeMs && targetIsAlly && IsMain(t))
                {
                    _events.Add(new EncounterEvent(EncounterEventKind.PerfectDodge, casterId, t.Id, slot, 0));
                    PlayerOverloadGauge.Add(_balance.OverloadGauge.GainOnPerfectDodge);
                    StaggerAttacker(casterId, t.Id, nowMs);
                }

                if (counterShattered && (hit || grazed) && !r.Fainted)
                {
                    t.StanceGaugeMilli = 0;
                    t.GuardBrokenUntilMs = nowMs + _balance.Block.GuardBreakMs;
                    t.IsBlocking = false;
                    _events.Add(new EncounterEvent(EncounterEventKind.GuardBroken, casterId, t.Id, 0, 0));
                    if (t.WindupSlot != EncounterUnit.NoWindup)
                    {
                        CancelWindup(t, nowMs);
                    }
                }

                if ((hit || grazed) && blocked)
                {
                    if (perfectBlock)
                    {
                        t.ParryReadyAtMs = nowMs;
                        _events.Add(new EncounterEvent(EncounterEventKind.PerfectBlock, casterId, t.Id, slot, 0));
                        if (targetIsAlly)
                        {
                            PlayerOverloadGauge.Add(_balance.OverloadGauge.GainOnPerfectBlock);
                        }
                        else
                        {
                            t.Combatant.OverloadGauge.Add(_balance.OverloadGauge.GainOnPerfectBlock);
                        }

                        if (counterStanceActive)
                        {
                            t.CounterStanceUntilMs = nowMs;
                            t.AiBlockHeld = false;
                        }
                    }

                    _events.Add(new EncounterEvent(EncounterEventKind.Blocked, casterId, t.Id, slot, r.Damage));
                    if (!perfectBlock && !r.Fainted)
                    {
                        AddStance(t, casterId, r.PreBlockDamage, nowMs);
                    }

                    Reflect(casterId, t.Id, slot, effectiveCtx,
                        BlockReturnPercent(t.Combatant.ShieldTrait, perfectBlock, volume.IsProjectile, blockTotal), nowMs);
                }
                if (r.Fainted)
                {
                    _events.Add(new EncounterEvent(EncounterEventKind.Faint, casterId, t.Id, slot, 0));
                    if (t.Side == EncounterSide.Player)
                    {
                        OnPlayerSideUnitFainted(nowMs);
                    }
                }
                else if ((hit || (grazed && r.Damage > 0)) && t.Side == EncounterSide.Wild)
                {
                    if (t.AlertState != AlertState.Alerted)
                    {
                        t.AlertGauge = _balance.StealthEncounter.AlertThreshold;
                        SetAlertState(t, AlertState.Alerted);
                    }

                    if (casterIsAlly && IsConfrontationStandoff(t.Id))
                    {
                        ActivateConfrontation(t.ConfrontationId, 1 - t.ConfrontationSide);
                    }
                    // Being hit starts the fight even outside its territory (avoidant only fights back, Q-C35); a MISS does
                    // not, or an avoidant unit would join from a roll it never felt (E2-SOL-02). A full cap makes it wait
                    // instead (combat.md#交戰上限: a hit does not add a third wild).
                    else if (!t.Engaged && !t.IsConfrontationAlly && _activeTrainer < 0)
                    {
                        if (HasEngageSlot(t))
                        {
                            Engage(t);
                        }
                        else
                        {
                            t.WantsEngage = true;
                        }
                    }
                }

                if (hit && !r.Fainted && isBackstrike)
                {
                    ApplyBackstrikeStagger(t, casterId, nowMs);
                }

                if (hit && r.Damage > 0 && !r.Fainted)
                {
                    AddStagger(t, casterId, WeaponStaggerDamage(effectiveCtx.WeaponTrait, r.Damage), nowMs);
                    if (r.AilmentResult.StaggerDamage > 0)
                    {
                        AddStagger(t, casterId, r.AilmentResult.StaggerDamage, nowMs);
                    }

                    if (effectiveCtx.WeaponTrait == WeaponTrait.Pull)
                    {
                        PullTowardCaster(t, casterId);
                    }
                    else
                    {
                        Knockback(t, anchor, forward, r.Damage, nowMs);
                    }

                    if (effectiveCtx.WeaponTrait == WeaponTrait.Bleed && !perfectBlock)
                    {
                        TryBleed(t, r.Damage, nowMs);
                    }
                    if (r.AilmentResult.SpreadTriggered)
                    {
                        SpreadAilments(t, casterId, effectiveCtx, nowMs);
                    }
                }
            }

            // The player character resolves last: its id is above every unit id, and targets resolve in id order.
            if (playerOverlaps && !selectedResolvedInLoop && PlayerTargetable())
            {
                HitPlayer(casterId, slot, ctx, volume, anchor, nowMs);
            }

            ResolveObjects(casterId, side, ctx, volume, anchor, forward, nowMs);
            ResolveVolumeChemistry(casterId, side, slot, ctx, volume, anchor, forward, nowMs);
            TryDetonateGasVentsFromMove(ctx, volume, anchor, forward, nowMs);
        }

        private void ApplyBackstrikeStagger(EncounterUnit t, int casterId, long nowMs)
        {
            if (t.IsBoss)
            {
                int gaugeAdd = (int)((long)StaggerCapacityHp(t, nowMs) *
                    _balance.StealthEncounter.BossBackstrikeStaggerPermille / 1000L);
                if (gaugeAdd > 0)
                {
                    AddStagger(t, casterId, gaugeAdd, nowMs);
                }

                return;
            }

            if (t.IsElite)
            {
                int durMs = (int)((long)_balance.Stagger.DurationMs *
                    _balance.StealthEncounter.EliteBackstrikeStaggerPermille / 1000L);
                StaggerWithDuration(t, casterId, durMs, nowMs);
                return;
            }

            Stagger(t, casterId, nowMs);
        }

        private void SetAlertState(EncounterUnit w, AlertState nextState)
        {
            if (w.AlertState == nextState)
            {
                return;
            }

            w.AlertState = nextState;
            if (_player != null || _engParty.Count > 0)
            {
                _events.Add(new EncounterEvent(EncounterEventKind.AlertStateChanged, NoSource, w.Id, 0, (int)nextState));
            }
        }

        // Player defence (Q-C35, Q-C75): evasion 0 and resist 0; the attack/defence ratio uses the level-based defence
        // plus armor given to AttachPlayer. Timed effects are not applied (the character has no EffectBook).
        private void HitPlayer(int casterId, int slot, in CastContext ctx, in HitVolume volume, float3 anchor, long nowMs)
        {
            if (_playerMasterMode)
            {
                HitPlayerMaster(casterId, slot, ctx, volume, anchor, nowMs);
                return;
            }

            CastMove move = ctx.Move;
            int chance = _balance.Stats.HitChancePermille(ctx.EffectiveAccuracyPercent, 0);
            HitOutcome outcome = HitResolver.Resolve(true, _player.IsInvulnerable(nowMs), chance, ref _rng);
            int dealt = 0;
            if ((outcome == HitOutcome.Hit || outcome == HitOutcome.Graze) && move.DealsDamage)
            {
                int defence = move.Polarity == Polarity.Yang ? _playerYangDefence : _playerYinDefence;
                int raw = DamageModel.Compute(ctx.EffectivePower, ctx.MasteryPercent, DamageModel.NeutralStat,
                    ctx.Attack, defence, ctx.AttackerLevelPpm);
                raw = CastContext.ScaleDamage(raw, ctx.DamageScalePermille);
                bool playerCrit = false;
                if (outcome == HitOutcome.Graze)
                {
                    raw = CastContext.ScaleDamage(raw, _balance.Stats.Coefficients.GrazeDamagePermille);
                }
                else if (HitResolver.RollCrit(ctx.CritRatePermille, ref _rng))
                {
                    playerCrit = true;
                    raw = DamageModel.ApplyCrit(raw, ctx.CritDamagePercent);
                }

                dealt = _player.ApplyDamage(raw, nowMs);
                if (_hazardRooms != null && outcome == HitOutcome.Hit)
                    DungeonImpact(casterId, _playerCenter, dealt, PlayerDamageBasisMaxHp(), DamageModel.NeutralStat,
                        _player.IsDowned, playerCrit, nowMs);
                EncounterEventKind evKind = outcome == HitOutcome.Graze ? EncounterEventKind.Graze : EncounterEventKind.Hit;
                _events.Add(new EncounterEvent(evKind, casterId, PlayerCharacterId, slot, dealt, playerCrit));
                if (_player.IsDowned)
                {
                    _events.Add(new EncounterEvent(EncounterEventKind.PlayerDowned, casterId, PlayerCharacterId, slot, 0));
                }
                return;
            }

            // An i-frame dodge (Invulnerable) shows MISS; a non-damaging Graze deals 0.
            _events.Add(new EncounterEvent(outcome == HitOutcome.Graze ? EncounterEventKind.Graze : EncounterEventKind.Miss,
                casterId, PlayerCharacterId, slot, dealt));
            if (_player.IsDowned)
            {
                _events.Add(new EncounterEvent(EncounterEventKind.PlayerDowned, casterId, PlayerCharacterId, slot, 0));
            }
        }

        /// <summary>Copy of the combat stream, for draw-count oracles (SOL E2-SOL-05).</summary>
        /// <remarks>Pre: none. Post: detached copy; drawing from it does not move the encounter's stream. Side effects: none.</remarks>
        internal Pcg32 RngForTests => _rng;

        /// <summary>Copy of a wild unit's wander stream, for golden-vector oracles (SOL W-B2-SOL-05).</summary>
        /// <remarks>Pre: unitId indexes Units. Post: detached copy; drawing from it does not move the unit's stream. Side effects: none.</remarks>
        internal Pcg32 WanderRngForTests(int unitId) => Get(unitId).WanderRng;

        private bool PlayerTargetable() => _player != null && !_player.IsDowned &&
            (_playerMasterMode || !(_directControl && _mainId >= 0 && _mainId < _units.Count && _units[_mainId].IsActive));

        private float3 TargetPosition(int id) => id == PlayerCharacterId ? _playerCenter
            : id == ObjectTargetId ? _objectAim : _units[id].Position;

        private bool ObjectFocusIntact() => _hasObjectFocus && !_objects.IsDestroyed(_objectFocus.Id);

        // CombatAi measures reach to a zero-radius centre; a building's hit sphere can be wider than every move's reach,
        // so the creature would stand at the wall forever without casting. Presenting the nearest surface point instead
        // makes reach, stand-off and aim count from the object's edge. Facing points into the object, so a flank-style
        // creature circles to the side it is already on rather than into the object.
        private void FillObjectEnemy(EncounterUnit self)
        {
            float3 c = _objectFocus.Center;
            float3 upC = Up(c);
            float3 rel = self.Position - c;
            float3 tangent = rel - math.dot(rel, upC) * upC;
            float h = math.length(tangent);
            _objectAim = h > 1e-4f ? c + tangent * (math.min(_objectFocus.HitRadiusM, h) / h) : c;
            float3 upA = Up(_objectAim);
            float3 inward = -tangent - math.dot(-tangent, upA) * upA;
            float3 forward = math.lengthsq(inward) > 1e-12f ? math.normalize(inward) : PlanetFrame.FromUp(upA).North;
            _enemyBuffer.Clear();
            _enemyBuffer.Add(new AiEnemy(ObjectTargetId, _objectAim, forward, true));
        }

        private void ResolveFields(long previousMs, long nowMs)
        {
            int write = 0;
            for (int i = 0; i < _fields.Count; i++)
            {
                PlacedField f = _fields[i];
                FieldTimeline tl = f.Timeline;
                // previousMs >= PlacedMs here (placement happened in an earlier tick), so (previousMs, nowMs] never
                // re-counts tick 0.
                int due = tl.TicksDue(previousMs, nowMs);
                for (int k = 0; k < due; k++)
                {
                    ResolveVolume(f.CasterId, f.Side, f.Slot, f.Ctx, f.Volume, f.Anchor, f.Forward, nowMs, fieldTick: true);
                }

                // Kept for its whole life [placed, placed + life), not just until its last resolution (SOL D0-E1-02).
                if (tl.IsAlive(nowMs))
                {
                    _fields[write++] = f;
                }
            }

            _fields.RemoveRange(write, _fields.Count - write);
        }

        private void Support(EncounterUnit caster, EncounterUnit receiver, in CastContext ctx, int slot, long nowMs)
        {
            HitReport r = receiver.Combatant.ReceiveSupport(ctx, nowMs);
            UpdateBossStage(receiver);
            _events.Add(new EncounterEvent(EncounterEventKind.Support, caster.Id, receiver.Id, slot, r.Healed));
            if (r.Fainted)
            {
                _events.Add(new EncounterEvent(EncounterEventKind.Faint, caster.Id, receiver.Id, slot, 0));
            }
        }

        private void UpdateEngagement(float3 playerPosition, long nowMs, int dtMs)
        {
            // Cover belongs to the intruder, not the observer. Query each intruder once even when many wilds observe it.
            bool playerSafe = IsInSafeSettlement(playerPosition, PlayerBodyRadiusM);
            bool playerSlowGlobal = _playerMoveSpeedMs <= SlowStealthSpeedThresholdMs;
            bool playerInGrass = !playerSafe && playerSlowGlobal &&
                ((_grassCoverAt != null && _grassCoverAt(Up(playerPosition))) || IsInKelpCover(Up(playerPosition)));
            _engParty.Clear();
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit p = _units[i];
                if (p.Side == EncounterSide.Player && p.IsActive && !IsInSafeSettlement(p.Position, p.CollisionRadiusM))
                {
                    float3 pUp = Up(p.Position);
                    p.HasGrassCover = p.LastMoveSpeedMs <= SlowStealthSpeedThresholdMs &&
                        ((_grassCoverAt != null && _grassCoverAt(pUp)) || IsInKelpCover(pUp));
                    _engParty.Add(p);
                }
                else
                {
                    p.HasGrassCover = false;
                }
            }

            float disengageRadiusM = _preventWildEscape ? DisengageRadiusM * 1.5f : DisengageRadiusM;
            float stealthScale = _partyDetectionPermille * 0.001f;
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit w = _units[i];
                if (w.Side != EncounterSide.Wild || !w.IsActive ||
                    w.IsConfrontationAlly || w.IsFriendlyAfterConfrontation || IsConfrontationStandoff(w.Id) ||
                    w.IsTrainerOwned)
                {
                    continue;
                }

                // REQ: trainer-battles.md#共用規則 — wild units sit out a trainer battle; none was engaged when it started.
                if (_activeTrainer >= 0)
                {
                    w.WantsEngage = false;
                    w.Provoked = false;
                    continue;
                }

                float playerDist = playerSafe ? float.PositiveInfinity : math.distance(w.Position, playerPosition);
                float nearest = playerDist;
                float3 nearestPos = playerPosition;
                for (int j = 0; j < _engParty.Count; j++)
                {
                    float d = math.distance(w.Position, _engParty[j].Position);
                    if (d < nearest)
                    {
                        nearest = d;
                        nearestPos = _engParty[j].Position;
                    }
                }

                if (float.IsPositiveInfinity(nearest))
                {
                    // REQ: planet-world.md#聚落安全區 — when the player and all active party creatures are safely inside a
                    // settlement, wild units immediately disengage and drop aggro.
                    w.Engaged = false;
                    w.WantsEngage = false;
                    w.Provoked = false;
                    w.IsFleeingAlert = false;
                    w.AlertGauge = 0;
                    SetAlertState(w, AlertState.Unaware);
                    continue;
                }

                // WeatherProfile.TerritoryRadiusPermille <= 1000 everywhere; skip expensive region weather lookup when far.
                float maxOuterTerritoryM = _balance.Territory.RadiusMm(w.Individual.Habit) * 0.001f * stealthScale * 1.5f;
                if (_wildProactiveAggroSuppressed || (nearest > maxOuterTerritoryM + 1e-3f && w.Individual.Habit != Habit.Avoidant))
                {
                    w.EngageDistanceM = nearest;
                    if (w.Engaged)
                    {
                        w.Engaged = nearest <= disengageRadiusM;
                        if (!w.Engaged)
                        {
                            w.AlertGauge = 0;
                            SetAlertState(w, AlertState.Unaware);
                        }
                    }
                    else
                    {
                        w.WantsEngage = (w.WantsEngage && nearest <= disengageRadiusM) || w.Provoked;
                        if (!w.WantsEngage && w.AlertGauge > 0)
                        {
                            w.AlertGauge = AlertRules.StepGauge(w.AlertGauge, false, false, false, dtMs,
                                _balance.StealthEncounter, out AlertState nextDecay);
                            SetAlertState(w, nextDecay);
                            if (nextDecay == AlertState.Unaware) w.IsFleeingAlert = false;
                        }
                    }

                    w.Provoked = false;
                    continue;
                }

                WeatherProfile weather = WeatherAt(Up(w.Position), nowMs);

                int territoryMm = (int)((long)_balance.Territory.RadiusMm(w.Individual.Habit)
                    * weather.TerritoryRadiusPermille / 1000L
                    * _partyDetectionPermille / 1000L);
                bool intruderInRange = false;
                bool miasmaWeather = IsMiasmaWeather(weather);
                bool playerSlowStealth = (weather.StealthEnabled || playerInGrass ||
                    (miasmaWeather && IsSelectedPlayerElement(Element.Shadow))) && playerSlowGlobal;
                if (territoryMm > 0 && !playerSafe)
                {
                    int playerThresholdMm = (_playerCrouching || playerSlowStealth) ? territoryMm / 2 : territoryMm;
                    if (playerThresholdMm == territoryMm && playerSlowGlobal && _treeCoverBetween != null &&
                        playerDist <= territoryMm * 0.001f && playerDist > territoryMm / 2 * 0.001f &&
                        _treeCoverBetween(w.Position, playerPosition))
                    {
                        playerThresholdMm = territoryMm / 2;
                    }

                    playerThresholdMm = math.max(playerThresholdMm, LabyrinthDetectionMm(w.Position, playerPosition, playerSlowGlobal));
                    // Non-crouching intruders crossing the (possibly cover-halved) threshold trigger immediate aggro
                    // to preserve P3-12 grass/fog/tree detection rules; crouching ramps through the 3-stage alert gauge.
                    if (!_playerCrouching && playerDist <= playerThresholdMm * 0.001f)
                    {
                        intruderInRange = true;
                    }
                }

                bool anyStealthInOuter = false;
                for (int j = 0; j < _engParty.Count; j++)
                {
                    if (intruderInRange || territoryMm <= 0)
                    {
                        break;
                    }

                    EncounterUnit p = _engParty[j];
                    float d = math.distance(w.Position, p.Position);
                    bool petSlow = p.LastMoveSpeedMs <= SlowStealthSpeedThresholdMs;
                    bool petSlowStealth = (weather.StealthEnabled || p.HasGrassCover ||
                        (miasmaWeather && IsUnitElement(p, Element.Shadow))) && petSlow;
                    int petThresholdMm = (_playerCrouching || petSlowStealth) ? territoryMm / 2 : territoryMm;
                    if (petThresholdMm == territoryMm && petSlow && _treeCoverBetween != null &&
                        d <= territoryMm * 0.001f && d > territoryMm / 2 * 0.001f &&
                        _treeCoverBetween(w.Position, p.Position))
                    {
                        petThresholdMm = territoryMm / 2;
                    }

                    if (!_playerCrouching && d <= petThresholdMm * 0.001f)
                    {
                        intruderInRange = true;
                    }
                    else if (d <= territoryMm * 1.5f * 0.001f)
                    {
                        anyStealthInOuter = true;
                    }
                }

                w.EngageDistanceM = nearest;
                if (w.Engaged)
                {
                    w.Engaged = nearest <= disengageRadiusM;
                    if (!w.Engaged)
                    {
                        w.AlertGauge = 0;
                        w.IsFleeingAlert = false;
                        SetAlertState(w, AlertState.Unaware);
                    }
                }
                else
                {
                    if (intruderInRange || w.Provoked)
                    {
                        w.AlertGauge = _balance.StealthEncounter.AlertThreshold;
                        SetAlertState(w, AlertState.Alerted);
                        w.WantsEngage = true;
                    }
                    else if (w.Individual.Habit == Habit.Avoidant)
                    {
                        // Avoidant wilds never proximity-aggro, but flee when an exposed player approaches closely.
                        float fleeCheckM = _balance.Territory.RadiusMm(Habit.Vigilant) * 0.001f;
                        bool exposed = !_playerCrouching && !playerSlowStealth;
                        bool inFleeBand = !_wildProactiveAggroSuppressed && !playerSafe && exposed && playerDist <= fleeCheckM;
                        bool inFront = inFleeBand && AlertRules.IsInsideVisionCone(_planet, w.Position, w.Forward,
                            playerPosition, _balance.StealthEncounter.VisionHalfAngleDeg);
                        w.AlertGauge = AlertRules.StepGauge(w.AlertGauge, inFleeBand, inFront, _playerCrouching || playerSlowStealth, dtMs,
                            _balance.StealthEncounter, out AlertState nextAvoidState);
                        SetAlertState(w, nextAvoidState);
                        w.IsFleeingAlert = nextAvoidState == AlertState.Alerted;
                        w.WantsEngage = w.WantsEngage && nearest <= disengageRadiusM;
                    }
                    else
                    {
                        float outerM = territoryMm * 1.5f * 0.001f;
                        bool inOuter = !_wildProactiveAggroSuppressed && territoryMm > 0 && nearest <= outerM;
                        bool stealthCover = _playerCrouching || (nearest == playerDist ? playerSlowStealth : anyStealthInOuter);
                        bool inFront = inOuter && AlertRules.IsInsideVisionCone(_planet, w.Position, w.Forward,
                            nearestPos, _balance.StealthEncounter.VisionHalfAngleDeg);
                        w.AlertGauge = AlertRules.StepGauge(w.AlertGauge, inOuter, inFront, stealthCover, dtMs,
                            _balance.StealthEncounter, out AlertState nextState);
                        SetAlertState(w, nextState);
                        if (nextState == AlertState.Alerted)
                        {
                            w.WantsEngage = true;
                        }
                        else
                        {
                            w.WantsEngage = w.WantsEngage && nearest <= disengageRadiusM;
                        }
                    }
                }

                w.Provoked = false;
            }

            FillEngageSlots();
        }

        private void FaceConfrontationOpponent(EncounterUnit u)
        {
            int enemySide = 1 - u.ConfrontationSide;
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit other = _units[i];
                if (other.ConfrontationId == u.ConfrontationId && other.ConfrontationSide == enemySide && other.IsActive)
                {
                    u.Forward = TangentToward(u.Position, other.Position, u.Forward);
                    return;
                }
            }
        }

        private bool ActivateConfrontation(int confId, int alliedSide)
        {
            if (confId < 0 || confId >= _confrontations.Count)
            {
                return false;
            }

            ConfrontationRecord rec = _confrontations[confId];
            if (rec.State != ConfrontationState.Standoff || (alliedSide != 0 && alliedSide != 1))
            {
                return false;
            }

            rec.State = ConfrontationState.Active;
            rec.AlliedSide = alliedSide;
            int enemySide = 1 - alliedSide;

            // Keep at most 1 player creature fielded (1 player + 1 wild ally vs 2 wild enemies).
            bool keptOnePlayer = false;
            for (int i = 0; i < _units.Count; i++)
            {
                if (_units[i].Side == EncounterSide.Player && _units[i].Fielded)
                {
                    if (!keptOnePlayer)
                    {
                        keptOnePlayer = true;
                    }
                    else
                    {
                        Unfield(_units[i].Id);
                    }
                }
            }

            int allyFielded = 0;
            int enemyFielded = 0;
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (u.ConfrontationId != confId || u.Combatant.IsFainted)
                {
                    continue;
                }

                if (u.ConfrontationSide == alliedSide)
                {
                    u.IsConfrontationAlly = true;
                    u.Engaged = false;
                    u.WantsEngage = false;
                    u.Fielded = allyFielded < 1;
                    if (u.Fielded)
                    {
                        allyFielded++;
                    }
                }
                else if (u.ConfrontationSide == enemySide)
                {
                    u.IsConfrontationAlly = false;
                    if (enemyFielded < WildEngageCapPerPlayer)
                    {
                        u.Fielded = true;
                        Engage(u);
                        enemyFielded++;
                    }
                    else
                    {
                        u.Fielded = false;
                        u.Engaged = false;
                        u.WantsEngage = false;
                    }
                }
            }

            return true;
        }

        private void AdvanceConfrontations()
        {
            for (int c = 0; c < _confrontations.Count; c++)
            {
                ConfrontationRecord rec = _confrontations[c];
                if (rec.State != ConfrontationState.Active)
                {
                    continue;
                }

                int alliedSide = rec.AlliedSide;
                int enemySide = 1 - alliedSide;
                int activeAllies = 0;
                int activeEnemies = 0;
                int engagedEnemies = 0;
                int aliveEnemies = 0;

                for (int i = 0; i < _units.Count; i++)
                {
                    EncounterUnit u = _units[i];
                    if (u.ConfrontationId != rec.Id)
                    {
                        continue;
                    }

                    if (u.ConfrontationSide == alliedSide && u.IsActive)
                    {
                        activeAllies++;
                    }
                    else if (u.ConfrontationSide == enemySide && !u.Combatant.IsFainted)
                    {
                        aliveEnemies++;
                        if (u.Fielded)
                        {
                            activeEnemies++;
                            if (u.Engaged)
                            {
                                engagedEnemies++;
                            }
                        }
                    }
                }

                if (aliveEnemies == 0)
                {
                    // Victory: surviving allies become friendly and capturable with bonus.
                    rec.State = ConfrontationState.Resolved;
                    for (int i = 0; i < _units.Count; i++)
                    {
                        EncounterUnit u = _units[i];
                        if (u.ConfrontationId == rec.Id && u.ConfrontationSide == alliedSide)
                        {
                            u.IsConfrontationAlly = false;
                            if (!u.Combatant.IsFainted)
                            {
                                u.IsFriendlyAfterConfrontation = true;
                            }
                        }
                    }
                    continue;
                }

                if (activeEnemies > 0 && engagedEnemies == 0)
                {
                    // Player fled beyond disengage radius: end the confrontation cleanly and restore normal fielding cap.
                    rec.State = ConfrontationState.Resolved;
                    for (int i = 0; i < _units.Count; i++)
                    {
                        EncounterUnit u = _units[i];
                        if (u.ConfrontationId == rec.Id)
                        {
                            u.IsConfrontationAlly = false;
                            u.Engaged = false;
                            u.WantsEngage = false;
                        }
                    }
                    continue;
                }

                // Relay reserves into empty active slots (1 wild ally, up to 2 wild enemies).
                if (activeAllies < 1)
                {
                    FieldNextConfrontationReserve(rec.Id, alliedSide, engage: false);
                }

                while (activeEnemies < WildEngageCapPerPlayer && FieldNextConfrontationReserve(rec.Id, enemySide, engage: true))
                {
                    activeEnemies++;
                }
            }
        }

        private bool FieldNextConfrontationReserve(int confId, int side, bool engage)
        {
            EncounterUnit best = null;
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (u.ConfrontationId == confId && u.ConfrontationSide == side && !u.Fielded && !u.Combatant.IsFainted &&
                    (best == null || u.ConfrontationOrder < best.ConfrontationOrder))
                {
                    best = u;
                }
            }

            if (best == null)
            {
                return false;
            }

            best.Fielded = true;
            if (engage)
            {
                Engage(best);
            }

            return true;
        }

        // REQ: combat.md#交戰上限 (Q-C63) — at most WildEngageCapPerPlayer non-boss wild units fight the player at once; a
        // boss never takes a slot and, while one is engaged, every waiting unit joins. Free slots go to the waiting units
        // nearest an intruder (ties → lower id). Selection rescans the unit list instead of sorting: no allocation per tick.
        private void FillEngageSlots()
        {
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit w = _units[i];
                if (w.Side == EncounterSide.Wild && w.IsActive && w.WantsEngage && !w.Engaged && (w.IsBoss || BossEngaged()))
                {
                    Engage(w);
                }
            }

            int free = _wildEngageCap - EngagedNonBossCount();
            while (free > 0)
            {
                EncounterUnit best = null;
                for (int i = 0; i < _units.Count; i++)
                {
                    EncounterUnit w = _units[i];
                    if (w.Side == EncounterSide.Wild && w.IsActive && w.WantsEngage && !w.Engaged &&
                        (best == null || w.EngageDistanceM < best.EngageDistanceM))
                    {
                        best = w;
                    }
                }

                if (best == null)
                {
                    break;
                }

                Engage(best);
                free--;
            }
        }

        private void Engage(EncounterUnit w)
        {
            w.Engaged = true;
            w.WantsEngage = false;
            // Re-decide from scratch after the fight: the old leg may now be far behind (combat.md#遊蕩).
            w.HasWanderTarget = false;
            w.WanderResumeMs = WanderUnscheduled;
            w.Returning = false;
        }

        private bool HasEngageSlot(EncounterUnit w)
            => w.IsBoss || BossEngaged() || EngagedNonBossCount() < _wildEngageCap;

        private bool BossEngaged()
        {
            for (int i = 0; i < _units.Count; i++)
            {
                if (_units[i].IsBoss && _units[i].Engaged && _units[i].IsActive)
                {
                    return true;
                }
            }

            return false;
        }

        private int EngagedNonBossCount()
        {
            int n = 0;
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit w = _units[i];
                if (w.Side == EncounterSide.Wild && w.IsActive && w.Engaged && !w.IsBoss && !w.IsTrainerOwned)
                {
                    n++;
                }
            }

            return n;
        }

        // REQ: creature-ecology.md#四種遊蕩模式 (P3-31), combat.md#遊蕩. Engagement for this tick was already decided from the
        // pre-move positions, so a wander step can only bring a unit into someone's territory on the next tick — same as
        // any other movement.
        private void Wander(EncounterUnit u, long nowMs, int dtMs)
        {
            WildIndividual ind = u.Individual;
            NicheDef niche = ind.Niche;
            float capM = niche.RadiusMm * 0.001f;
            bool bounded = niche.Mode != WanderMode.UnboundedRandom;
            if (bounded && u.Route == null)
            {
                BuildRoute(u, capM);
            }

            if (!u.HasWanderTarget)
            {
                if (u.WanderResumeMs == WanderUnscheduled)
                {
                    // Just spawned or just out of a fight. creature-ecology.md#戰鬥、障礙與重現性: a bounded unit outside its
                    // range walks back first; an unbounded one carries on from where the fight left it.
                    if (bounded && !InsideCap(u, u.Position, capM))
                    {
                        u.WanderTarget = niche.Mode == WanderMode.BoundedRandom ? Up(u.Home) : u.Route[u.RouteIndex];
                        u.Returning = true;
                        StartLeg(u);
                    }
                    else
                    {
                        u.WanderResumeMs = nowMs + DrawPause(u);
                        return;
                    }
                }
                else if (nowMs < u.WanderResumeMs)
                {
                    return;
                }
                else if (!u.Returning && !PickLegTarget(u, capM, nowMs))
                {
                    u.WanderResumeMs = nowMs + DrawPause(u);
                    return;
                }
                else
                {
                    StartLeg(u);
                }
            }

            float3 before = u.Position;
            SteerResult step = Steer(u, u.WanderTarget, nowMs, dtMs, u.LegSpeedPermille);
            // A bounded unit may never step out of its cap (wall slides included); a returning one is outside by design.
            if (bounded && !u.Returning && step != SteerResult.Blocked && !InsideCap(u, u.Position, capM))
            {
                u.Position = before;
                step = SteerResult.Blocked;
            }

            u.LegRemainingMs -= dtMs;
            if (step == SteerResult.Arrived)
            {
                if (niche.Mode == WanderMode.Shuttle || niche.Mode == WanderMode.Loop)
                {
                    AdvanceRoute(u, niche.Mode);
                }

                EndLeg(u, nowMs, keepTarget: false);
            }
            else if (step == SteerResult.Blocked || u.LegRemainingMs <= 0)
            {
                // Routes and return legs keep their progress (same target next leg); random modes draw a new destination.
                // Resuming re-reads Route[RouteIndex] for routes, and Returning skips the draw for a return leg.
                bool route = u.Returning || niche.Mode == WanderMode.Shuttle || niche.Mode == WanderMode.Loop;
                EndLeg(u, nowMs, keepTarget: route);
            }
        }

        // Speed and budget are drawn once per leg (creature-ecology.md: no per-frame redraw, tick rate never changes the
        // number of draws).
        private void StartLeg(EncounterUnit u)
        {
            NicheDef n = u.Individual.Niche;
            u.LegSpeedPermille = BoundedNormal.Sample(ref u.WanderRng, u.Individual.SpeedPermilleMean, n.SpeedPermille.ActionSd,
                n.SpeedPermille.Min, n.SpeedPermille.Max);
            u.LegRemainingMs = BoundedNormal.Sample(ref u.WanderRng, u.Individual.MoveMsMean, n.MoveMs.ActionSd, n.MoveMs.Min,
                n.MoveMs.Max);
            u.HasWanderTarget = true;
        }

        private void EndLeg(EncounterUnit u, long nowMs, bool keepTarget)
        {
            u.HasWanderTarget = false;
            if (!keepTarget)
            {
                u.Returning = false;
            }

            u.WanderResumeMs = nowMs + DrawPause(u);
        }

        private int DrawPause(EncounterUnit u)
        {
            NicheDef n = u.Individual.Niche;
            return BoundedNormal.Sample(ref u.WanderRng, u.Individual.PauseMsMean, n.PauseMs.ActionSd, n.PauseMs.Min, n.PauseMs.Max);
        }

        private bool PickLegTarget(EncounterUnit u, float capM, long nowMs)
        {
            NicheDef n = u.Individual.Niche;
            switch (n.Mode)
            {
                case WanderMode.Shuttle:
                case WanderMode.Loop:
                    if (u.Route.Length < 2)
                    {
                        return false; // no second waypoint could be placed (all sea / walled): stay put, never teleport.
                    }

                    u.WanderTarget = u.Route[u.RouteIndex];
                    return true;
                case WanderMode.BoundedRandom:
                    return TryLandWanderPoint(u, u.Home, capM, out float3 inCap) && Set(u, inCap);
                default:
                    // Unbounded: from the current position, about as far as the leg's mean speed covers in its mean budget.
                    float speedMs = u.Combatant.MoveSpeedMmS(nowMs) * 0.001f * u.Individual.SpeedPermilleMean / 1000f;
                    float reachM = math.max(ArriveM * 2f, speedMs * u.Individual.MoveMsMean * 0.001f);
                    return TryLandWanderPoint(u, u.Position, reachM, out float3 free) && Set(u, free);
            }
        }

        private static bool Set(EncounterUnit u, float3 target)
        {
            u.WanderTarget = target;
            return true;
        }

        // Up to 3 waypoints: Home plus two seeded points in the cap (shuttle A→B→C→B→A, loop A→B→C→A); start phase and
        // shuttle direction are seeded so a pack does not move in lockstep. Points that stay sea or walled after the
        // retries are dropped rather than replaced by a fallback.
        private void BuildRoute(EncounterUnit u, float capM)
        {
            var points = new List<float3>(3) { Up(u.Home) };
            if (u.Individual.Niche.Mode != WanderMode.BoundedRandom)
            {
                for (int k = 0; k < 2; k++)
                {
                    if (TryLandWanderPoint(u, u.Home, capM, out float3 p))
                    {
                        points.Add(p);
                    }
                }
            }

            u.Route = points.ToArray();
            u.RouteIndex = (int)u.WanderRng.NextUInt((uint)u.Route.Length);
            u.RouteStep = u.WanderRng.NextUInt(2) == 0 ? 1 : -1;
        }

        private static void AdvanceRoute(EncounterUnit u, WanderMode mode)
        {
            int n = u.Route.Length;
            if (n < 2)
            {
                return;
            }

            if (mode == WanderMode.Loop)
            {
                u.RouteIndex = (u.RouteIndex + u.RouteStep + n) % n;
                return;
            }

            int next = u.RouteIndex + u.RouteStep;
            if (next < 0 || next >= n)
            {
                u.RouteStep = -u.RouteStep;
                next = u.RouteIndex + u.RouteStep;
            }

            u.RouteIndex = next;
        }

        private bool InsideCap(EncounterUnit u, float3 position, float capM)
            => ArcM(Up(position), Up(u.Home), _planet.Radius) <= capM + ArriveM;

        /// <summary>Destination draws per wander leg before giving up on a disk that is (almost) all sea.</summary>
        /// <remarks>Pre: none. Post: >= 1. Side effects: none.</remarks>
        public const int WanderSeaRetries = 8;

        // REQ: combat.md#只在陸地. Redraws come from the unit's own stream, so the count of draws is still a pure function
        // of its key and positions; a coast-hugging spawn just pauses again instead of walking into the water. A
        // destination inside a building is redrawn the same way (planet-world.md#道路與建築).
        private bool TryLandWanderPoint(EncounterUnit u, float3 center, float radiusM, out float3 target)
        {
            long nowMs = _lastTickMs >= 0 ? _lastTickMs : 0;
            for (int i = 0; i < WanderSeaRetries; i++)
            {
                target = WanderPoint(ref u.WanderRng, center, radiusM);
                if (!IsEffectiveSea(target, nowMs) && !_surface.IsBlocked(target, u.CollisionRadiusM) &&
                    !IsInsideSettlement(u, target))
                {
                    return true;
                }
            }

            target = default;
            return false;
        }

        // Uniform over the disk (sqrt of the radial draw); the disk is laid on the sphere by arc length, which differs from
        // the flat disk's area by ≈ θ²/12: < 0.1 % for the ≤ 32 m niche radii at R ≥ 320 (SOL Q-D1 B).
        private float3 WanderPoint(ref Pcg32 rng, float3 center, float radiusM)
        {
            float3 up = Up(center);
            float theta = rng.NextFloat() * 2f * math.PI;
            float arc = radiusM * math.sqrt(rng.NextFloat()) / _planet.Radius;
            PlanetFrame f = PlanetFrame.FromUp(up);
            float3 heading = f.East * math.cos(theta) + f.North * math.sin(theta);
            return math.normalize(up * math.cos(arc) + heading * math.sin(arc));
        }

        private bool IsValidEnemy(EncounterUnit self, int id)
        {
            bool selfIsAlly = self.Side == EncounterSide.Player || self.IsConfrontationAlly;
            bool wildSafeFilter = self.Side == EncounterSide.Wild && !self.IsTrainerOwned;
            if (id == PlayerCharacterId)
            {
                return !selfIsAlly && PlayerTargetable() &&
                    (!wildSafeFilter || !IsInSafeSettlement(_playerCenter, PlayerBodyRadiusM));
            }

            if (id < 0 || id >= _units.Count)
            {
                return false;
            }

            EncounterUnit t = _units[id];
            bool targetIsAlly = t.Side == EncounterSide.Player || t.IsConfrontationAlly;
            if (selfIsAlly == targetIsAlly || !t.IsActive)
            {
                return false;
            }

            if (wildSafeFilter && targetIsAlly && IsInSafeSettlement(t.Position, t.CollisionRadiusM))
            {
                return false;
            }

            return selfIsAlly ? t.Engaged : true;
        }

        private bool IsValidEnemy(EncounterSide side, int id)
        {
            bool wildSafeFilter = side == EncounterSide.Wild && _activeTrainer < 0;
            if (id == PlayerCharacterId)
            {
                return side == EncounterSide.Wild && PlayerTargetable() &&
                    (!wildSafeFilter || !IsInSafeSettlement(_playerCenter, PlayerBodyRadiusM));
            }

            if (id < 0 || id >= _units.Count)
            {
                return false;
            }

            EncounterUnit t = _units[id];
            bool targetIsAlly = t.Side == EncounterSide.Player || t.IsConfrontationAlly;
            bool sideIsAlly = side == EncounterSide.Player;
            if (sideIsAlly == targetIsAlly || !t.IsActive)
            {
                return false;
            }

            if (wildSafeFilter && targetIsAlly && IsInSafeSettlement(t.Position, t.CollisionRadiusM))
            {
                return false;
            }

            return sideIsAlly ? t.Engaged : true;
        }

        private void FillEnemies(EncounterUnit self)
        {
            _enemyBuffer.Clear();
            for (int i = 0; i < _units.Count; i++)
            {
                if (IsValidEnemy(self, i))
                {
                    EncounterUnit t = _units[i];
                    _enemyBuffer.Add(new AiEnemy(t.Id, t.Position, t.Forward, true));
                }
            }

            if (IsValidEnemy(self, PlayerCharacterId))
            {
                // The rule layer has no character facing; North is a deterministic stand-in that only affects where a
                // flank-style creature circles to.
                _enemyBuffer.Add(new AiEnemy(PlayerCharacterId, _playerCenter, PlanetFrame.FromUp(Up(_playerCenter)).North,
                    true));
            }
        }

        private void FillOptions(EncounterUnit u, long nowMs)
        {
            _optionBuffer.Clear();
            EncounterUnit src = SourceUnitOf(u);
            MoveCooldowns cds = CooldownsOf(u);
            long rangePercent = u.Combatant.RangePercent(nowMs);
            for (int s = 0; s < src.Moves.Count; s++)
            {
                // The AI must judge reach on what the cast will actually use — same range modifiers, then the planet cap,
                // in TryCast's order — or it fires from beyond reach (SOL Q-D1 B, Q-D1-IMPL-01).
                HitVolume v = MoveGeometry.ApplyPlanetCap(EffectMath.ApplyRange(src.Volumes[s], src.RangeClasses[s],
                    rangePercent, _balance.Stats, _balance.Effects), src.RangeClasses[s], _rangeCapMm);
                AiMoveTargeting targeting = v.Kind == HitVolumeKind.Caster ? AiMoveTargeting.Self
                    : v.Kind == HitVolumeKind.Ally ? AiMoveTargeting.Ally : AiMoveTargeting.Hostile;
                int reach = targeting == AiMoveTargeting.Self ? 0 : CombatAi.ReachMmOf(v);
                CastMove move = src.Moves[s];
                AiMoveCategory category = AiMoveCategory.Standard;
                int healPercent = 0;
                if (move.HasEffect && move.Effect.Type == EffectType.HealPercentMaxHp)
                {
                    category = AiMoveCategory.Heal;
                    healPercent = move.Effect.Percent;
                }
                else if (targeting != AiMoveTargeting.Hostile && move.HasEffect)
                {
                    category = AiMoveCategory.Buff;
                }
                else if (targeting == AiMoveTargeting.Hostile && move.Power == 0 && move.HasEffect)
                {
                    category = AiMoveCategory.Control;
                }

                _optionBuffer.Add(new AiMoveOption(s, targeting, reach, move.Power,
                    cds.IsReady(s, nowMs), category, healPercent));
            }
        }

        private EncounterUnit PartnerOf(EncounterUnit u)
        {
            if (u.Side != EncounterSide.Player)
            {
                return null;
            }

            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit p = _units[i];
                if (p != u && p.Side == EncounterSide.Player && p.IsActive)
                {
                    return p;
                }
            }

            return null;
        }

        private float GroundSpeedMps(EncounterUnit u, float3 up, long nowMs, int speedPermille)
        {
            // REQ: combat.md#效果疊加 (tech-debt D0-E3): move_speed_mod_percent scales both combat and wander steps.
            // REQ: planet-world.md#地貌行動影響: landform movement multiplier scales creature ground speed.
            // REQ: planet-world.md#天氣影響: weather scales creature speed (adapted creatures ignore penalties).
            float terrainScale = _terrainMoveSpeedMultiplier != null ? _terrainMoveSpeedMultiplier(up) : 1f;
            Contract.Requires(math.isfinite(terrainScale) && terrainScale > 0f, "terrain move speed multiplier must be finite and > 0");
            WeatherProfile weather = WeatherAt(up, nowMs);
            float weatherScale = WeatherMoveSpeedScale(u, weather);
            float geothermalScale = math.min(GeothermalCreatureMoveSpeedScale(up), MudSpeedScale(up, nowMs));
            float underwaterScale = UnderwaterCreatureMoveSpeedScale(u, up);
            return u.Combatant.MoveSpeedMmS(nowMs) * 0.001f * speedPermille / 1000f * terrainScale * weatherScale * geothermalScale * underwaterScale;
        }

        private enum SteerResult
        {
            Moving,
            Arrived,
            Blocked,
        }

        // Arrived when the unit is (already or now) within ArriveM of the destination; Blocked when a wild's next step
        // would land on the sea (combat.md#只在陸地), or every slide around a wall is walled too, in which case it does not
        // move this tick.
        private SteerResult Steer(EncounterUnit u, float3 destinationDirection, long nowMs, int dtMs, int speedPermille)
        {
            float3 up = Up(u.Position);
            float3 dest = math.normalize(destinationDirection);
            float angle = math.acos(math.clamp(math.dot(up, dest), -1f, 1f));
            float r = _planet.Radius;
            if (angle * r <= ArriveM)
            {
                return SteerResult.Arrived;
            }

            float speedMs = GroundSpeedMps(u, up, nowMs, speedPermille);
            u.LastMoveSpeedMs = speedMs;
            // REQ: settlement-structures.md#城牆 — round a wall ring through its gate rather than slide along it.
            float3 aim = dest;
            float aimAngle = angle;
            if (_routeVia != null && u.Side == EncounterSide.Player)
            {
                float3 waypoint = _routeVia(up, dest);
                if (math.all(waypoint == up)) return SteerResult.Blocked;
                aim = math.normalize(waypoint);
                aimAngle = math.acos(math.clamp(math.dot(up, aim), -1f, 1f));
                if (aimAngle * r < 1e-3f)
                {
                    // Standing on the waypoint: no heading to take from it, so head for the destination.
                    aim = dest;
                    aimAngle = angle;
                }
            }

            float step = math.min(aimAngle, speedMs * dtMs * 0.001f / r);
            float3 heading = Tangent(up, aim - up);
            float3 next = math.normalize(up * math.cos(step) + heading * math.sin(step));
            int fromBlocked = -1;
            int fromSettlement = -1;
            bool blocked = IsStepBlocked(u, up, next, nowMs, ref fromBlocked, ref fromSettlement);
            bool turned = false;
            if (step > 0f && step < aimAngle && !(_directControl && !_playerMasterMode && u.Id == _mainId))
            {
                // REQ: docs/roadmap/game-design-review.md GD-09. Five tangent rays: forward, ±45°, ±90°.
                // Check the actual landing too, so a clear probe beyond a thin obstacle cannot admit a blocked step.
                float probe = math.min(aimAngle, step + math.min(u.CollisionRadiusM, 0.4f) / r);
                float3 ahead = math.normalize(up * math.cos(probe) + heading * math.sin(probe));
                if (blocked || IsStepBlocked(u, up, ahead, nowMs, ref fromBlocked, ref fromSettlement))
                {
                    turned = TrySlide(u, up, step, probe, nowMs, ref heading, ref next, ref fromBlocked, ref fromSettlement);
                }
            }
            if (blocked && !turned)
            {
                // At contact retain tight turns (including 135°) for narrow passages and manual movement.
                turned = TrySlide(u, up, step, step, nowMs, ref heading, ref next, ref fromBlocked, ref fromSettlement);
                if (!turned) return SteerResult.Blocked;
            }

            u.Position = GroundPoint(next, u.BodyRadiusM);
            u.Forward = Tangent(next, heading);
            if (u.Combatant.Ailments.OnMoveDistance(step * r, nowMs))
            {
                ApplySunderDamage(u, nowMs);
            }

            if (turned || !aim.Equals(dest))
            {
                float rest = math.acos(math.clamp(math.dot(next, dest), -1f, 1f));
                return rest * r <= ArriveM ? SteerResult.Arrived : SteerResult.Moving;
            }

            return (angle - step) * r <= ArriveM ? SteerResult.Arrived : SteerResult.Moving;
        }

        // cos/sin of the slide turns on one side: 45° keeps most of the progress along a wall met at an angle; 90° follows
        // a wall met head-on; 135° is needed once the target is past the wall's middle, where the heading tilts back toward
        // the wall and a 90° turn on the sticky side still points into it (without it the unit flipped sides each tick).
        private static readonly float2[] SlideTurns =
        {
            new float2(0.70710678f, 0.70710678f), new float2(0f, 1f), new float2(-0.70710678f, 0.70710678f),
        };

        // REQ: planet-world.md#道路與建築. Sliding (rather than stopping) keeps a chasing creature from pinning itself on
        // the near wall of a house the character walked around. The unit's last slide side is tried first, then the other;
        // sea rules still apply to every turned step.
        private bool TrySlide(EncounterUnit u, float3 up, float step, float probe, long nowMs, ref float3 heading, ref float3 next,
            ref int fromBlocked, ref int fromSettlement)
        {
            float3 left = math.cross(up, heading);
            for (int k = 0; k < 2; k++)
            {
                int sideSign = k == 0 ? u.SlideSide : -u.SlideSide;
                foreach (float2 turn in SlideTurns)
                {
                    if (probe > step && turn.x < 0f) break;
                    float3 h = heading * turn.x + left * (turn.y * sideSign);
                    if (probe > step)
                    {
                        float3 ahead = math.normalize(up * math.cos(probe) + h * math.sin(probe));
                        if (IsStepBlocked(u, up, ahead, nowMs, ref fromBlocked, ref fromSettlement))
                        {
                            continue;
                        }
                    }
                    float3 n = math.normalize(up * math.cos(step) + h * math.sin(step));
                    if (!IsStepBlocked(u, up, n, nowMs, ref fromBlocked, ref fromSettlement))
                    {
                        heading = h;
                        next = n;
                        u.SlideSide = sideSign;
                        return true;
                    }
                }
            }

            return false;
        }

        private float3 GroundPoint(float3 direction, float bodyRadius)
        {
            return _planet.ToWorld(direction, _surface.GroundAltitude(direction) + bodyRadius);
        }

        private WeatherProfile WeatherAt(float3 up, long nowMs)
        {
            if (_weatherProvider == null)
            {
                return _weather;
            }

            WeatherProfile w = _weatherProvider(up, nowMs);
            Contract.Requires(w.CreatureMoveSpeedMultiplier > 0f && w.AdaptedCreatureMoveSpeedMultiplier > 0f
                && w.TerritoryRadiusPermille > 0, "weather provider returned invalid profile");
            return w;
        }

        private static float WeatherMoveSpeedScale(EncounterUnit u, in WeatherProfile weather)
        {
            IReadOnlyList<ElementValue> mastery = u.Def.Mastery;
            // REQ: weather.md#地表累積 — ground deposits slow creatures too, except those of the matching element.
            float ground = weather.CreatureGroundMultiplier(mastery);
            for (int i = 0; i < mastery.Count; i++)
            {
                if (weather.IsFavouredElement(mastery[i].Element))
                {
                    return weather.AdaptedCreatureMoveSpeedMultiplier * ground;
                }
            }

            return weather.CreatureMoveSpeedMultiplier * ground;
        }

        private float3 Up(float3 position) => _planet.ToDirection(position);

        // REQ: tech-debt D0-E4 · docs/reviews/D0-E4-proposal-sol.md. In float, a target almost straight above/below left a
        // ~4e-6 residue after removing the radial part; normalising it gave a forward 0.0135 off the tangent plane and
        // tripped MoveGeometry's unit-tangent Pre. Promoting before the subtraction keeps the projection exact enough, and
        // a projected offset below the float position uncertainty (tau) is treated as "no bearing" (keep the heading).
        internal float3 TangentToward(float3 from, float3 to, float3 fallback)
        {
            double3 offset = (double3)from - (double3)_planet.Center;
            double radius = math.length(offset);
            double3 up = offset / radius;
            double3 delta = (double3)to - (double3)from;
            double3 tangent = math.cross(math.cross(up, delta), up);
            double length = math.length(tangent);

            const double FloatUnitRoundoff = 5.9604644775390625e-8; // 2^-24
            double scale = math.max(1.0, math.max(radius, math.max(math.cmax(math.abs((double3)from)),
                math.max(math.cmax(math.abs((double3)to)), math.cmax(math.abs((double3)_planet.Center))))));
            // 16·u·S bounds per-axis coordinate rounding with margin; (1 + |d|/|r|) adds the error of the up estimate
            // itself, which the projection scales by |d| (derivation in the proposal).
            double tau = 16.0 * FloatUnitRoundoff * scale * (1.0 + math.length(delta) / radius);
            float3 candidate = length > tau ? (float3)(tangent / length) : fallback;
            // ProjectOnTangent re-orthogonalises against the float up and maps a zero/radial fallback to North.
            return PlanetFrame.FromUp((float3)up).ProjectOnTangent(candidate);
        }

        private static float3 Tangent(float3 up, float3 v) => Tangent(up, v, v);

        private static float3 Tangent(float3 up, float3 v, float3 fallback)
        {
            float3 t = v - math.dot(v, up) * up;
            float len = math.length(t);
            if (len > 1e-6f)
            {
                return t / len;
            }

            t = fallback - math.dot(fallback, up) * up;
            len = math.length(t);
            return len > 1e-6f ? t / len : PlanetFrame.FromUp(up).North;
        }

        private EncounterUnit Get(int unitId)
        {
            Contract.Requires(unitId >= 0 && unitId < _units.Count, "unknown unit id");
            return _units[unitId];
        }

        private static EffectBook BookFor(TraitDef trait)
        {
            if (trait == null)
            {
                return new EffectBook();
            }

            var effects = new EffectSpec[trait.Effects.Count];
            for (int i = 0; i < effects.Length; i++)
            {
                effects[i] = EffectSpec.FromDef(trait.Effects[i]);
            }

            return new EffectBook(trait.Id, TriggerSpec.FromDef(trait.Trigger), effects);
        }
    }
}
