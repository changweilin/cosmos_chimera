using System;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Unity.Mathematics;

namespace Cosmimera.Combat
{
    public sealed partial class Encounter
    {
        /// <summary>Assigns a 4-tier computer AI profile and optional personality to <paramref name="unitId"/>.</summary>
        /// <remarks>
        /// Pre: unitId indexes Units; tier and personality are defined enums.
        /// Post: unit's AiTier == tier and AiPersonality == personality; previous defense plan cleared.
        /// Side effects: mutates unit AI profile fields.
        /// </remarks>
        public void SetUnitAiProfile(int unitId, ComputerAiTier tier,
            ComputerAiPersonality personality = ComputerAiPersonality.Standard)
        {
            EncounterUnit u = Get(unitId);
            Contract.Requires(Enum.IsDefined(typeof(ComputerAiTier), tier), "undefined ComputerAiTier");
            Contract.Requires(Enum.IsDefined(typeof(ComputerAiPersonality), personality),
                "undefined ComputerAiPersonality");
            u.AiTier = tier;
            u.AiPersonality = personality;
            u.AiDefenseThreatKey = 0;
            u.AiDefensePlan = ComputerAiDefensePlan.Uncommitted;
            u.AiBlockHeld = false;
            u.CounterStanceUntilMs = long.MinValue / 2;
            u.CounterStanceCooldownUntilMs = long.MinValue / 2;
        }

        /// <summary>Assigns a 4-tier computer AI profile and optional personality to all units owned by <paramref name="trainerId"/>.</summary>
        /// <remarks>
        /// Pre: trainerId registered; tier and personality are defined enums.
        /// Post: all units with TrainerId == trainerId have AiTier == tier and AiPersonality == personality.
        /// Side effects: mutates matching units' AI profile fields.
        /// </remarks>
        public void SetTrainerAiProfile(int trainerId, ComputerAiTier tier,
            ComputerAiPersonality personality = ComputerAiPersonality.Standard)
        {
            Contract.Requires(trainerId >= 0 && trainerId < _trainers.Count, "invalid trainerId");
            Contract.Requires(Enum.IsDefined(typeof(ComputerAiTier), tier), "undefined ComputerAiTier");
            Contract.Requires(Enum.IsDefined(typeof(ComputerAiPersonality), personality),
                "undefined ComputerAiPersonality");
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (u.TrainerId == trainerId)
                {
                    u.AiTier = tier;
                    u.AiPersonality = personality;
                    u.AiDefenseThreatKey = 0;
                    u.AiDefensePlan = ComputerAiDefensePlan.Uncommitted;
                    u.AiBlockHeld = false;
                    u.CounterStanceUntilMs = long.MinValue / 2;
                    u.CounterStanceCooldownUntilMs = long.MinValue / 2;
                }
            }
        }

        private void UpdateComputerAiDefense(long nowMs, int dtMs)
        {
            int perfectBlockMs = _balance.Block.PerfectWindowMs;
            int perfectDodgeMs = _balance.CreatureRoll.PerfectDodgeMs;
            int rollInvulnMs = _balance.CreatureRoll.InvulnerableMs;

            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (u.Side == EncounterSide.Player || u.IsConfrontationAlly || !u.IsActive || !u.Engaged ||
                    u.AiTier == ComputerAiTier.Wild)
                {
                    u.AiBlockHeld = false;
                    u.CounterStanceUntilMs = long.MinValue / 2;
                    continue;
                }

                if (u.Combatant.Ailments.IsFrozen(nowMs) || u.IsGuardBroken(nowMs) || u.IsStaggered(nowMs))
                {
                    u.AiBlockHeld = false;
                    u.CounterStanceUntilMs = long.MinValue / 2;
                    u.AiDefenseThreatKey = 0;
                    u.AiDefensePlan = ComputerAiDefensePlan.Uncommitted;
                    continue;
                }

                if (u.IsInCounterStance(nowMs) && !IsRolling(u, nowMs))
                {
                    u.AiBlockHeld = true;
                    u.IsBlocking = true;
                    continue;
                }

                ComputerAiProfile profile = _balance.ComputerAi.Resolve(u.AiTier, u.AiPersonality);
                if (!profile.CanDefend)
                {
                    u.AiBlockHeld = false;
                    continue;
                }

                ComputerAiThreat threat = FindIncomingThreatForAi(u, nowMs);
                int stanceCap = _balance.Block.CapacityHp(u.Combatant.MaxHp);
                int rollCd = u.Combatant.Ailments.IsActive(Ailment.Soaked, nowMs)
                    ? _balance.CreatureRoll.CooldownMs * 125 / 100
                    : _balance.CreatureRoll.CooldownMs;
                bool canRoll = !u.IsStaggered(nowMs) && !u.IsGuardBroken(nowMs) && !IsRolling(u, nowMs) &&
                    nowMs - u.RollStartedAtMs >= rollCd;

                var selfState = new ComputerAiUnitState(
                    u.Combatant.Hp,
                    u.Combatant.MaxHp,
                    u.StanceGauge,
                    stanceCap,
                    u.IsStaggered(nowMs),
                    u.IsGuardBroken(nowMs),
                    canRoll,
                    u.AiBlockHeld,
                    u.WindupSlot != EncounterUnit.NoWindup,
                    u.CanEnterCounterStance(nowMs),
                    u.IsInCounterStance(nowMs));

                long threatKey = u.AiDefenseThreatKey;
                ComputerAiDefensePlan plan = u.AiDefensePlan;
                ComputerAiDefenseAction action = ComputerPlayerAi.EvaluateDefense(
                    in profile,
                    in selfState,
                    in threat,
                    nowMs,
                    perfectBlockMs,
                    perfectDodgeMs,
                    rollInvulnMs,
                    ref threatKey,
                    ref plan,
                    ref _aiRng);
                u.AiDefenseThreatKey = threatKey;
                u.AiDefensePlan = plan;

                switch (action)
                {
                    case ComputerAiDefenseAction.HoldBlock:
                        u.AiBlockHeld = true;
                        u.IsBlocking = true;
                        break;

                    case ComputerAiDefenseAction.EnterCounterStance:
                        u.CounterStanceUntilMs = nowMs + EncounterUnit.CounterStanceDurationMs;
                        u.CounterStanceCooldownUntilMs = nowMs + EncounterUnit.CounterStanceCooldownMs;
                        u.AiBlockHeld = true;
                        u.IsBlocking = true;
                        _events.Add(new EncounterEvent(EncounterEventKind.CounterStance, u.Id, u.Id, 0, 0));
                        break;

                    case ComputerAiDefenseAction.DodgeRoll:
                        u.CounterStanceUntilMs = nowMs;
                        u.AiBlockHeld = false;
                        u.IsBlocking = false;
                        float3 rollDir = ComputeAiDodgeDirection(u, threat.AttackerPosition);
                        TryRollInternal(u, nowMs, rollDir);
                        break;

                    default:
                        u.AiBlockHeld = false;
                        break;
                }
            }
        }

        private ComputerAiThreat FindIncomingThreatForAi(EncounterUnit u, long nowMs)
        {
            int bestId = CombatAi.NoTarget;
            long bestStart = 0;
            long bestEnd = long.MaxValue;
            float3 bestPos = float3.zero;
            int bestSlot = 0;

            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit a = _units[i];
                if (!a.IsActive || (a.Side != EncounterSide.Player && !a.IsConfrontationAlly) ||
                    a.WindupSlot == EncounterUnit.NoWindup)
                {
                    continue;
                }

                if (!IsWindupThreateningUnit(a.WindupTargetId, a.Position, SourceUnitOf(a).Volumes[a.WindupSlot],
                        SourceUnitOf(a).RangeClasses[a.WindupSlot], a.Combatant.RangePercent(nowMs), u))
                {
                    continue;
                }

                if (a.WindupEndsAtMs < bestEnd)
                {
                    bestId = a.Id;
                    bestStart = a.WindupStartedAtMs;
                    bestEnd = a.WindupEndsAtMs;
                    bestPos = a.Position;
                    bestSlot = a.WindupSlot;
                }
            }

            if (_playerMasterMode && _playerWindupSlot != EncounterUnit.NoWindup &&
                _playerWindupSourceUnitId >= 0 && _playerWindupSourceUnitId < _units.Count)
            {
                EncounterUnit src = _units[_playerWindupSourceUnitId];
                long rangePct = _playerCombatant != null ? _playerCombatant.RangePercent(nowMs) : 100L;
                if (IsWindupThreateningUnit(_playerWindupTargetId, _playerCenter, src.Volumes[_playerWindupSlot],
                        src.RangeClasses[_playerWindupSlot], rangePct, u) &&
                    _playerWindupEndsAtMs < bestEnd)
                {
                    bestId = PlayerCharacterId;
                    bestStart = _playerWindupStartedAtMs;
                    bestEnd = _playerWindupEndsAtMs;
                    bestPos = _playerCenter;
                    bestSlot = _playerWindupSlot;
                }
            }

            if (bestId == CombatAi.NoTarget)
            {
                return new ComputerAiThreat(CombatAi.NoTarget, 0, 0, float3.zero, 0);
            }

            long idPart = bestId == PlayerCharacterId ? 0xFFFFFFL : (long)(uint)bestId;
            long key = (bestStart << 24) ^ (idPart << 4) ^ ((long)bestSlot & 0xFL) ^ 0x1000000000000000L;
            if (key == 0) key = 1;
            return new ComputerAiThreat(bestId, bestStart, bestEnd, bestPos, key);
        }

        private bool IsWindupThreateningUnit(int windupTargetId, float3 attackerPos, in HitVolume baseVol,
            RangeClass rangeClass, long rangePercent, EncounterUnit defender)
        {
            if (windupTargetId == defender.Id)
            {
                return true;
            }

            if (windupTargetId != CombatAi.NoTarget)
            {
                return false;
            }

            HitVolume vol = MoveGeometry.ApplyPlanetCap(
                EffectMath.ApplyRange(baseVol, rangeClass, rangePercent, _balance.Stats, _balance.Effects),
                rangeClass, _rangeCapMm);
            if (vol.Kind == HitVolumeKind.Caster || vol.Kind == HitVolumeKind.Ally)
            {
                return false;
            }

            float reachM = CombatAi.ReachMmOf(vol) * 0.001f + defender.BodyRadiusM;
            float distM = ArcM(Up(attackerPos), Up(defender.Position), _planet.Radius);
            return distM <= reachM;
        }

        private float3 ComputeAiDodgeDirection(EncounterUnit u, float3 attackerPos)
        {
            float3 up = Up(u.Position);
            float3 away = u.Position - attackerPos;
            away -= up * math.dot(away, up);
            float3 back = math.lengthsq(away) > 1e-6f ? math.normalize(away) : -u.Forward;
            float3 side = math.cross(up, back);
            float sideSign = (u.Id & 1) == 0 ? 1f : -1f;
            float3 dir = back * 0.55f + side * (0.835f * sideSign);
            return math.lengthsq(dir) > 1e-6f ? math.normalize(dir) : -u.Forward;
        }

        private void ApplyComputerAiTactics(EncounterUnit u, EncounterUnit partner, ref AiDecision decision, long nowMs)
        {
            ComputerAiProfile profile = _balance.ComputerAi.Resolve(u.AiTier, u.AiPersonality);

            // 1. Autonomous Overload for eligible Adult units with an OverloadForm.
            if (u.BaseDef.Stage == CreatureStage.Adult && u.BaseDef.OverloadForm != null &&
                !u.Combatant.IsOverloaded && !_overloadedThisCombat.Contains(u.Id) &&
                ComputerPlayerAi.ShouldTriggerOverload(in profile, u.Combatant.Hp, u.Combatant.MaxHp))
            {
                BeginUnitOverload(u);
                _overloadedThisCombat.Add(u.Id);
                FillOptions(u, nowMs);
            }

            if (decision.TargetId == CombatAi.NoTarget)
            {
                return;
            }

            // 2. Tactical target prioritization (focus staggered or low-HP enemies).
            int chosenTarget = decision.TargetId;
            if (profile.StaggerFocusBonusPermille > 0 && _enemyBuffer.Count > 1)
            {
                float3 selfUp = Up(u.Position);
                int bestId = chosenTarget;
                double bestScore = double.PositiveInfinity;
                for (int i = 0; i < _enemyBuffer.Count; i++)
                {
                    AiEnemy e = _enemyBuffer[i];
                    if (!e.IsAlive)
                    {
                        continue;
                    }

                    double distM = ArcM(selfUp, Up(e.Position), _planet.Radius);
                    GetTargetVulnerability(e.Id, nowMs, out bool staggered, out bool lowHp);
                    double score = ComputerPlayerAi.ScoreTargetPriority(in profile, distM, staggered, lowHp);
                    if (score < bestScore || (score == bestScore && e.Id < bestId))
                    {
                        bestScore = score;
                        bestId = e.Id;
                    }
                }

                if (bestId != chosenTarget)
                {
                    chosenTarget = bestId;
                    float3 leashAnchor = u.Home;
                    var focusInput = new AiInput(u.Position, u.Def.AiStyle, AiRole.Main,
                        new AiCommand(AiCommandKind.Focus, chosenTarget), CombatAi.NoTarget, leashAnchor,
                        partner != null, partner != null ? partner.Position : float3.zero,
                        u.Combatant.Hp, u.Combatant.MaxHp,
                        partner != null ? partner.Combatant.Hp : 1, partner != null ? partner.Combatant.MaxHp : 1);
                    decision = CombatAi.Decide(_planet, _balance.Ai, focusInput, _enemyBuffer, _optionBuffer);
                }
            }

            // 3. Weakness-aware hostile move selection (preserving Q-C22 heal/buff priority).
            if (profile.WeaknessWeightPermille > 0 && decision.CastSlot != CombatAi.NoCast &&
                decision.TargetId != CombatAi.NoTarget)
            {
                AiMoveCategory pickedCat = AiMoveCategory.Standard;
                for (int i = 0; i < _optionBuffer.Count; i++)
                {
                    if (_optionBuffer[i].Slot == decision.CastSlot)
                    {
                        pickedCat = _optionBuffer[i].Category;
                        break;
                    }
                }

                if (pickedCat == AiMoveCategory.Standard)
                {
                    double targetDistM = ArcM(Up(u.Position), Up(TargetPosition(decision.TargetId)), _planet.Radius);
                    GetTargetVulnerability(decision.TargetId, nowMs, out bool targetStaggered, out bool targetLowHp);

                    int bestSlot = decision.CastSlot;
                    long bestMoveScore = -1;
                    EncounterUnit src = SourceUnitOf(u);

                    for (int i = 0; i < _optionBuffer.Count; i++)
                    {
                        AiMoveOption opt = _optionBuffer[i];
                        if (!opt.IsReady || opt.Targeting != AiMoveTargeting.Hostile ||
                            opt.Category != AiMoveCategory.Standard)
                        {
                            continue;
                        }

                        if (targetDistM > opt.ReachMm / 1000.0)
                        {
                            continue;
                        }

                        int estDmg = EstimateMoveDamage(u.Combatant, src.Moves[opt.Slot], decision.TargetId, nowMs);
                        long score = ComputerPlayerAi.ScoreHostileMove(in profile, opt.Power, estDmg,
                            targetStaggered, targetLowHp);
                        if (score > bestMoveScore || (score == bestMoveScore && opt.Slot < bestSlot))
                        {
                            bestMoveScore = score;
                            bestSlot = opt.Slot;
                        }
                    }

                    if (bestSlot != decision.CastSlot)
                    {
                        decision = new AiDecision(decision.TargetId, bestSlot, decision.DestinationDirection);
                    }
                }
            }
        }

        private void GetTargetVulnerability(int targetId, long nowMs, out bool staggered, out bool lowHp)
        {
            if (targetId == PlayerCharacterId)
            {
                staggered = false;
                lowHp = _player != null && _player.MaxHp > 0 && (long)_player.Hp * 100L < 35L * _player.MaxHp;
                return;
            }

            if (targetId >= 0 && targetId < _units.Count)
            {
                EncounterUnit t = _units[targetId];
                staggered = t.IsStaggered(nowMs);
                lowHp = t.Combatant.MaxHp > 0 && (long)t.Combatant.Hp * 100L < 35L * t.Combatant.MaxHp;
                return;
            }

            staggered = false;
            lowHp = false;
        }

        private int EstimateMoveDamage(Combatant attacker, in CastMove move, int targetId, long nowMs)
        {
            if (move.Power == 0)
            {
                return 0;
            }

            int atk = move.Polarity == Polarity.Yang ? attacker.Core.YangAtk : attacker.Core.YinAtk;
            int mastery = attacker.EffectiveMasteryPercent(move.Element, nowMs);

            int def;
            int resist;
            if (targetId == PlayerCharacterId)
            {
                if (_playerCombatant != null)
                {
                    def = move.Polarity == Polarity.Yang ? _playerCombatant.Core.YangDef : _playerCombatant.Core.YinDef;
                    resist = _playerCombatant.EffectiveResistPercent(move.Element, nowMs);
                }
                else
                {
                    def = move.Polarity == Polarity.Yang ? _playerYangDefence : _playerYinDefence;
                    if (def <= 0) def = _balance.PlayerBaseDefence;
                    resist = DamageModel.NeutralStat;
                }
            }
            else if (targetId >= 0 && targetId < _units.Count)
            {
                Combatant tc = _units[targetId].Combatant;
                def = move.Polarity == Polarity.Yang ? tc.Core.YangDef : tc.Core.YinDef;
                resist = tc.EffectiveResistPercent(move.Element, nowMs);
            }
            else
            {
                def = DamageModel.NeutralStat;
                resist = DamageModel.NeutralStat;
            }

            return DamageModel.Compute(move.Power, mastery, resist, atk, def);
        }

        private void TryTacticalMasterSwitch(EncounterUnit master, EncounterUnit currentSrc, long nowMs,
            bool isTrainer, int trainerId)
        {
            ComputerAiProfile profile = _balance.ComputerAi.Resolve(master.AiTier, master.AiPersonality);
            long currentScore = BestReadyMoveScore(master, currentSrc, master.TargetId, in profile, nowMs,
                out bool currentHasReady);

            EncounterUnit bestAlt = null;
            long bestAltScore = -1;
            bool bestAltHasReady = false;

            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit alt = _units[i];
                if (alt.Id == currentSrc.Id || !alt.IsActive)
                {
                    continue;
                }

                if (isTrainer)
                {
                    if (alt.TrainerId != trainerId || alt.IsTrainerMaster)
                    {
                        continue;
                    }
                }
                else
                {
                    if (alt.Id != master.Id && alt.MasterUnitId != master.Id)
                    {
                        continue;
                    }
                }

                long altScore = BestReadyMoveScore(master, alt, master.TargetId, in profile, nowMs, out bool altReady);
                if (!altReady)
                {
                    continue;
                }

                if (bestAlt == null || altScore > bestAltScore)
                {
                    bestAlt = alt;
                    bestAltScore = altScore;
                    bestAltHasReady = true;
                }
            }

            if (bestAlt != null && ComputerPlayerAi.ShouldSwitchMasterMoveSet(in profile, currentScore, bestAltScore,
                    currentHasReady, bestAltHasReady))
            {
                TrySwitchMasterMoveSetInternal(master, bestAlt, nowMs, forced: false);
            }
        }

        private long BestReadyMoveScore(EncounterUnit master, EncounterUnit source, int targetId,
            in ComputerAiProfile profile, long nowMs, out bool hasReady)
        {
            hasReady = false;
            if (!master.MasterStance.TryGetCooldowns(source.Id, out MoveCooldowns cds))
            {
                return 0;
            }

            bool targetValid = targetId == PlayerCharacterId
                ? PlayerTargetable()
                : targetId >= 0 && targetId < _units.Count && _units[targetId].IsActive;
            GetTargetVulnerability(targetValid ? targetId : CombatAi.NoTarget, nowMs, out bool staggered, out bool lowHp);

            long bestScore = 0;
            for (int s = 0; s < source.Moves.Count; s++)
            {
                if (!cds.IsReady(s, nowMs))
                {
                    continue;
                }

                hasReady = true;
                CastMove move = source.Moves[s];
                int estDmg = targetValid
                    ? EstimateMoveDamage(source.Combatant, move, targetId, nowMs)
                    : move.Power;
                long score = ComputerPlayerAi.ScoreHostileMove(in profile, move.Power, estDmg, staggered, lowHp);
                if (score > bestScore)
                {
                    bestScore = score;
                }
            }

            return bestScore;
        }
    }
}
