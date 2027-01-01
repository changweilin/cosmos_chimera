using Cosmimera.Combat;
using Cosmimera.GameData;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class RunSession
    {
        private void DispatchCombatFeedback(in EncounterEvent ev, float3 playerPos)
        {
            if (ev.Kind == EncounterEventKind.Struck || ev.Kind == EncounterEventKind.Scorched || ev.Kind == EncounterEventKind.Quaked)
            {
                StruckFeedback(ev, playerPos);
                // REQ: planet-world.md#地震噴發 / #火山地熱 — quake crack or geyser/gas blast launches the player.
                if (ev.Kind == EncounterEventKind.Quaked && ev.TargetId == Encounter.PlayerCharacterId && _rig.Character != null &&
                    math.lengthsq(_encounter.PlayerLaunchDirection) > 1e-6f)
                {
                    float side = _encounter.PlayerLaunchSideMps > 0f ? _encounter.PlayerLaunchSideMps : 4f;
                    float up = _encounter.PlayerLaunchUpMps > 0f ? _encounter.PlayerLaunchUpMps : 6f;
                    _rig.Character.Launch((Vector3)(_encounter.PlayerLaunchDirection * side), up);
                }

                return;
            }

            if (ev.Kind == EncounterEventKind.AilmentReaction && ev.TargetId == Encounter.PlayerCharacterId &&
                ev.Slot == (int)AilmentReactionKind.HeavySlam && _rig?.Character != null)
            {
                _rig.Character.HeavySlam();
            }

            if (_feedback == null)
            {
                return;
            }

            if (ev.Kind == EncounterEventKind.AlertStateChanged)
            {
                if (ev.TargetId >= 0 && ev.TargetId < _encounter.Units.Count)
                {
                    EncounterUnit dstAlert = _encounter.Units[ev.TargetId];
                    _feedback.ShowAlertCue(dstAlert.Position, _rig.Config.ToDirection(dstAlert.Position),
                        dstAlert.BodyRadiusM, (AlertState)ev.Amount);
                }

                return;
            }

            if (ev.Kind == EncounterEventKind.ElementConducted)
            {
                if (ev.TargetId >= 0 && ev.TargetId < _encounter.Units.Count)
                {
                    EncounterUnit dstCond = _encounter.Units[ev.TargetId];
                    _feedback.ShowConduction(dstCond.Position, dstCond.Forward, _rig.Config.ToDirection(dstCond.Position),
                        dstCond.BodyRadiusM, ev.Amount);
                }

                return;
            }

            if (ev.Kind == EncounterEventKind.AilmentTriggered)
            {
                if (TryResolveFeedbackTarget(ev.TargetId, playerPos, out float3 tPos, out _, out float3 tUp, out float tRad))
                {
                    _feedback.ShowAilmentTriggered(tPos, tUp, tRad, (Ailment)ev.Slot, ev.Amount != 0);
                }

                return;
            }

            if (ev.Kind == EncounterEventKind.AilmentReaction)
            {
                if (TryResolveFeedbackTarget(ev.TargetId, playerPos, out float3 tPos, out float3 tFwd, out float3 tUp, out float tRad))
                {
                    var reaction = (AilmentReactionKind)ev.Slot;
                    _feedback.ShowAilmentReaction(tPos, tFwd, tUp, tRad, reaction, ev.Amount);
                    if (reaction == AilmentReactionKind.Shatter || reaction == AilmentReactionKind.ToxicIgnition ||
                        reaction == AilmentReactionKind.LightShadowClash || reaction == AilmentReactionKind.HeavySlam)
                    {
                        _hitFeel?.PlayEnvironmentShake(0.055f);
                    }
                }

                return;
            }

            if (ev.Kind == EncounterEventKind.WeatherHazard)
            {
                if (ev.Amount > 0 && TryResolveFeedbackTarget(ev.TargetId, playerPos, out float3 tPos, out float3 tFwd, out float3 tUp, out float tRad))
                {
                    _feedback.ShowHit(tPos, tFwd, tUp, tRad, ev.Amount, new Color(0.75f, 0.85f, 0.35f, 1f), HitTier.Light, false);
                    if (ev.TargetId == Encounter.PlayerCharacterId)
                    {
                        _hitFeel?.PlayPlayerHit();
                        _characterAnimDriver?.TriggerHitReact();
                    }
                }

                return;
            }

            bool playerSource = ev.SourceId == Encounter.PlayerCharacterId;
            if (!playerSource && (ev.SourceId < 0 || ev.SourceId >= _encounter.Units.Count))
            {
                return;
            }

            EncounterUnit src = playerSource
                ? (_mainId >= 0 && _mainId < _encounter.Units.Count ? _encounter.Units[_mainId] : null)
                : _encounter.Units[ev.SourceId];
            float3 srcPos = playerSource ? playerPos : src.Position;
            float3 srcFwd = playerSource
                ? (_rig.Character != null ? (float3)_rig.Character.transform.forward : new float3(0f, 0f, 1f))
                : src.Forward;
            MoveDef move = src != null && ev.Slot >= 0 && ev.Slot < src.Moves.Count ? src.MoveDefAt(ev.Slot) : null;
            Color elemColor = move != null ? PlaceholderCreatureViewFactory.ColorOf(move.Element) : Color.white;

            if (ev.Kind == EncounterEventKind.PlusMoveUsed)
            {
                float srcRadius = src != null ? src.BodyRadiusM : _balance.Collision.CharacterMm * 0.001f;
                _feedback.ShowPlusMove(srcPos, srcFwd, _rig.Config.ToDirection(srcPos), srcRadius);
                return;
            }

            if (ev.Kind == EncounterEventKind.Cast)
            {
                float3 up = _rig.Config.ToDirection(srcPos);
                bool isPlusMove = IsPlusMoveInCurrentTick(ev.SourceId, ev.Slot);
                CreatureSizeClass? casterSize = playerSource ? (CreatureSizeClass?)null : src?.Def?.SizeClass;
                _feedback.ShowCast(srcPos, srcFwd, up, move, elemColor, casterSize, isPlusMove);
                if (!playerSource && src != null && _views.TryGetValue(src.Id, out ICreatureView castView) &&
                    castView is IAnimatedCreatureView castAnim)
                {
                    bool isRangedOrCast = move != null &&
                        (move.Shape == MoveShape.Line || move.Shape == MoveShape.Cone ||
                         move.Shape == MoveShape.Arc || move.Shape == MoveShape.Field ||
                         move.Shape == MoveShape.Burst);
                    castAnim.TriggerAttack(isRangedOrCast);
                }

                _feelBatches[FeelBatchIndex(ev.SourceId, ev.Slot)].HadCast = true;
                return;
            }

            float3 targetPos;
            float3 targetFwd;
            float targetRadius;
            if (ev.TargetId == Encounter.PlayerCharacterId)
            {
                targetPos = playerPos;
                targetFwd = _rig.Character != null ? (float3)_rig.Character.transform.forward : srcFwd;
                targetRadius = _balance.Collision.CharacterMm * 0.001f;
            }
            else if (ev.TargetId >= 0 && ev.TargetId < _encounter.Units.Count)
            {
                EncounterUnit dst = _encounter.Units[ev.TargetId];
                targetPos = dst.Position;
                targetFwd = dst.Forward;
                targetRadius = dst.BodyRadiusM;
            }
            else
            {
                return;
            }

            float3 targetUp = _rig.Config.ToDirection(targetPos);
            if (ev.Kind == EncounterEventKind.Miss)
            {
                _feedback.ShowMiss(targetPos, targetFwd, targetUp, targetRadius);
            }
            else if (ev.Kind == EncounterEventKind.Graze)
            {
                _feedback.ShowGraze(targetPos, targetFwd, targetUp, targetRadius, ev.Amount);
            }
            else if (ev.Kind == EncounterEventKind.CounterStance)
            {
                _feedback.ShowCounterStance(targetPos, targetFwd, targetUp, targetRadius);
            }
            else if (ev.Kind == EncounterEventKind.Hit)
            {
                if (ev.TargetId == Encounter.PlayerCharacterId)
                {
                    Element? playerHitElem = move != null ? move.Element : (Element?)null;
                    _feedback.ShowHit(targetPos, targetFwd, targetUp, targetRadius, ev.Amount, elemColor,
                        ev.IsCritical ? HitTier.Medium : HitTier.Light, false, ev.IsCritical, playerHitElem);
                    _hitFeel?.PlayPlayerHit();
                    return;
                }

                EncounterUnit dst = _encounter.Units[ev.TargetId];
                Element hitElement = src != null && ev.Slot >= 0 && ev.Slot < src.Moves.Count ? src.Moves[ev.Slot].Element : Element.Wood;
                int resist = dst.Combatant.EffectiveResistPercent(hitElement, _nowMs);
                bool knockedOut = dst.Combatant.IsFainted;
                HitTier tier = HitFeel.Classify(ev.Amount,
                    dst.Combatant.MaxHp, resist, knockedOut, ev.IsCritical);
                _feedback.ShowHit(targetPos, targetFwd, targetUp, targetRadius, ev.Amount, elemColor, tier,
                    HitFeel.IsWeakness(resist, ev.Amount), ev.IsCritical, hitElement);
                AddFeelTarget(ev.SourceId, ev.Slot, ev.TargetId, tier, (src != null && src.IsBoss) || dst.IsBoss,
                    math.distance(targetPos, playerPos));
                if (knockedOut && dst.Side == EncounterSide.Wild)
                {
                    // Slow-mo marks the player's win; the player's own creature going down only gets the hitstop.
                    _hitFeel?.PlaySlowMo(dst.IsBoss);
                }

                if (dst.IsBoss)
                {
                    BossPhaseFeedback(dst, targetFwd, targetUp, elemColor);
                }
            }
            else if (ev.Kind == EncounterEventKind.Support)
            {
                _feedback.ShowSupport(targetPos, targetFwd, targetUp, targetRadius, ev.Amount);
            }
            else if (ev.Kind == EncounterEventKind.Blocked)
            {
                _feedback.ShowBlock(targetPos, targetFwd, targetUp, targetRadius, perfect: false);
            }
            else if (ev.Kind == EncounterEventKind.PerfectBlock)
            {
                if (ev.TargetId == Encounter.PlayerCharacterId)
                {
                    _perfectBlockFlashUntilMs = _nowMs + 450;
                }
                _feedback.ShowBlock(targetPos, targetFwd, targetUp, targetRadius, perfect: true);
            }
            else if (ev.Kind == EncounterEventKind.GuardBroken)
            {
                _feedback.ShowGuardBreak(targetPos, targetFwd, targetUp, targetRadius);
            }
            else if (ev.Kind == EncounterEventKind.PerfectDodge)
            {
                _feedback.ShowPerfectDodge(targetPos, targetFwd, targetUp, targetRadius);
                if (ev.TargetId >= 0 && _views.TryGetValue(ev.TargetId, out ICreatureView dodgeView) &&
                    dodgeView is IAnimatedCreatureView dodgeAnim)
                {
                    dodgeAnim.TriggerRoll();
                }
            }
            else if (ev.Kind == EncounterEventKind.Reflected)
            {
                _feedback.ShowHit(targetPos, targetFwd, targetUp, targetRadius, ev.Amount, elemColor, HitTier.Medium, false);
            }
            else if (ev.Kind == EncounterEventKind.Staggered)
            {
                _feedback.ShowStagger(targetPos, targetFwd, targetUp, targetRadius);
            }
            else if (ev.Kind == EncounterEventKind.Backstrike)
            {
                _feedback.ShowBackstrike(targetPos, targetFwd, targetUp, targetRadius);
                bool dstBoss = ev.TargetId >= 0 && ev.TargetId < _encounter.Units.Count && _encounter.Units[ev.TargetId].IsBoss;
                _hitFeel?.PlayCast(ev.SourceId, _feelTargets[0], 0, HitTier.Heavy, dstBoss, math.distance(targetPos, playerPos));
            }
        }

        // REQ: weather.md#落雷 — a strike has no caster, so it gets its own feedback: a heavy thunder-coloured hit.
        private void StruckFeedback(in EncounterEvent ev, float3 playerPos)
        {
            if (_feedback == null) return;
            // Scorched ticks every second while standing in flames: lighter feedback than a lightning strike.
            bool fire = ev.Kind == EncounterEventKind.Scorched;
            Element element = fire ? Element.Fire : ev.Kind == EncounterEventKind.Quaked ? Element.Earth : Element.Thunder;
            Color thunder = PlaceholderCreatureViewFactory.ColorOf(element);
            HitTier tier = fire ? HitTier.Light : HitTier.Heavy;
            if (ev.Kind == EncounterEventKind.Struck)
            {
                AudioMixerPipeline.Instance?.PlaySpatialSfx(
                    "sfx_weather_thunder_clap",
                    playerPos,
                    0.9f,
                    Cosmimera.Core.Audio.SphericalAudioConfig.WideHazard);
            }
            if (ev.TargetId == Encounter.PlayerCharacterId)
            {
                float3 fwd = _rig.Character != null ? (float3)_rig.Character.transform.forward : new float3(0f, 0f, 1f);
                _feedback.ShowHit(playerPos, fwd, _rig.Config.ToDirection(playerPos), _balance.Collision.CharacterMm * 0.001f,
                    ev.Amount, thunder, tier, false, false, element);
                _hitFeel?.PlayPlayerHit();
                _characterAnimDriver?.TriggerHitReact();
                return;
            }

            if (ev.TargetId < 0 || ev.TargetId >= _encounter.Units.Count) return;
            EncounterUnit dst = _encounter.Units[ev.TargetId];
            _feedback.ShowHit(dst.Position, dst.Forward, _rig.Config.ToDirection(dst.Position), dst.BodyRadiusM, ev.Amount,
                thunder, tier, false, false, element);
        }

        private static int[][] NewFeelTargets()
        {
            var t = new int[MaxFeelBatches][];
            for (int i = 0; i < t.Length; i++)
            {
                t[i] = new int[MaxFeelTargets];
            }

            return t;
        }

        private int FeelBatchIndex(int sourceId, int slot)
        {
            for (int i = 0; i < _feelBatchCount; i++)
            {
                if (_feelBatches[i].SourceId == sourceId && _feelBatches[i].Slot == slot)
                {
                    return i;
                }
            }

            // Overflow (more than 16 distinct casts in one 50 ms tick) folds into the last batch: still one hitstop there.
            if (_feelBatchCount == MaxFeelBatches)
            {
                return MaxFeelBatches - 1;
            }

            _feelBatches[_feelBatchCount] = new CastFeelBatch
            {
                SourceId = sourceId, Slot = slot, Tier = HitTier.Miss, NearestM = float.MaxValue,
            };
            return _feelBatchCount++;
        }

        private void AddFeelTarget(int sourceId, int slot, int targetId, HitTier tier, bool boss, float distanceM)
        {
            int i = FeelBatchIndex(sourceId, slot);
            ref CastFeelBatch b = ref _feelBatches[i];
            if (tier > b.Tier)
            {
                b.Tier = tier;
            }

            b.Boss |= boss;
            b.NearestM = math.min(b.NearestM, distanceM);
            if (b.TargetCount < MaxFeelTargets)
            {
                _feelTargets[i][b.TargetCount++] = targetId;
            }
        }

        private void FlushHitFeel()
        {
            if (_hitFeel == null)
            {
                return;
            }

            for (int i = 0; i < _feelBatchCount; i++)
            {
                CastFeelBatch b = _feelBatches[i];
                if (b.TargetCount == 0)
                {
                    continue;
                }

                // No Cast event from this (source, slot) in the tick means a field tick (casts resolve in the tick they start).
                HitTier tier = b.HadCast ? b.Tier : HitFeel.CapForFieldTick(b.Tier);
                _hitFeel.PlayCast(b.SourceId, _feelTargets[i], b.TargetCount, tier, b.Boss, b.NearestM);
            }

            _feelBatchCount = 0;
        }

        // REQ: combat-feel.md#BOSS-戰加強 — shockwave at HP 66 % and 33 % (presentation only; behaviour change is Q-C48).
        private void BossPhaseFeedback(EncounterUnit boss, float3 forward, float3 up, Color elemColor)
        {
            long hp1000 = (long)boss.Combatant.Hp * 1000;
            int passed = hp1000 <= 333L * boss.Combatant.MaxHp ? 2 : hp1000 <= 666L * boss.Combatant.MaxHp ? 1 : 0;
            _bossPhaseLinesPassed.TryGetValue(boss.Id, out int before);
            if (passed <= before || boss.Combatant.IsFainted)
            {
                return;
            }

            _bossPhaseLinesPassed[boss.Id] = passed;
            _feedback.ShowBossPhase(boss.Position, forward, up, boss.BodyRadiusM, elemColor);
            _hitFeel?.PlayCast(boss.Id, _feelTargets[0], 0, HitTier.Knockout, true, 0f);
            // Scales with the body so a giant boss and its 9× shockwave ring both fit in frame (暫定).
            _hitFeel?.PlayPhasePullBack(math.clamp(boss.BodyRadiusM * 1.5f, 2f, 6f));
        }

        private bool TryResolveFeedbackTarget(int targetId, float3 playerPos,
            out float3 pos, out float3 fwd, out float3 up, out float radius)
        {
            if (targetId == Encounter.PlayerCharacterId)
            {
                pos = playerPos;
                fwd = _rig.Character != null ? (float3)_rig.Character.transform.forward : new float3(0f, 0f, 1f);
                up = _rig.Config.ToDirection(pos);
                radius = _balance.Collision.CharacterMm * 0.001f;
                return true;
            }

            if (targetId >= 0 && targetId < _encounter.Units.Count)
            {
                EncounterUnit dst = _encounter.Units[targetId];
                pos = dst.Position;
                fwd = dst.Forward;
                up = _rig.Config.ToDirection(pos);
                radius = dst.BodyRadiusM;
                return true;
            }

            pos = float3.zero;
            fwd = float3.zero;
            up = float3.zero;
            radius = 0f;
            return false;
        }

        private bool IsPlusMoveInCurrentTick(int sourceId, int slot)
        {
            var events = _encounter.Events;
            for (int i = 0; i < events.Count; i++)
            {
                EncounterEvent other = events[i];
                if (other.Kind == EncounterEventKind.PlusMoveUsed && other.SourceId == sourceId && other.Slot == slot)
                {
                    return true;
                }
            }

            return false;
        }

        private void Toast(string text)
        {
            _toast = text;
            _toastUntilMs = _nowMs + 2500;
        }
    }
}
