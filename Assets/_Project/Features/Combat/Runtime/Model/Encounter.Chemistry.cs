using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;

namespace Cosmimera.Combat
{
    public sealed partial class Encounter
    {
        private readonly ChemistryEngine _chemistry = new ChemistryEngine();

        private struct SteamCloud
        {
            public float3 CenterDirection;
            public float RadiusM;
            public long ExpiresAtMs;
        }

        private readonly List<SteamCloud> _steamClouds = new List<SteamCloud>(8);

        private struct ConductNode
        {
            public float3 Position;
            public int Hop;
        }

        private readonly Queue<ConductNode> _conductQueue = new Queue<ConductNode>(32);
        private readonly HashSet<long> _conductVisitedObjects = new HashSet<long>();
        private readonly HashSet<int> _conductVisitedUnits = new HashSet<int>();
        private readonly HashSet<int> _conductDirectHits = new HashSet<int>();
        private readonly List<DestructibleCandidate> _conductObjectScratch = new List<DestructibleCandidate>(32);
        private readonly List<int> _conductUnitScratch = new List<int>(16);

        /// <summary>Currently active temporary ice bridges formed on sea water (BotW chemistry).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<IceBridge> ActiveIceBridges => _chemistry.ActiveIceBridges;

        /// <summary>Currently active grass-fire thermal updraft zones (BotW chemistry).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<UpdraftZone> ActiveUpdrafts => _chemistry.ActiveUpdrafts;

        /// <summary>Number of active steam clouds currently lingering from Fire+Water reactions.</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int ActiveSteamCloudCount => _steamClouds.Count;

        /// <summary>
        /// Samples thermal updraft lift strength (0..1000) at <paramref name="position"/> and <paramref name="nowMs"/>.
        /// REQ: docs/design/destructibles.md#進階元素環境互動.
        /// </summary>
        /// <remarks>
        /// Pre: position finite; nowMs >= 0.
        /// Post: 1000 inside any active grass-fire updraft (including linger), else 0.
        /// Side effects: none (pure query).
        /// </remarks>
        public int SampleUpdraftPermille(float3 position, long nowMs) =>
            _chemistry.SampleUpdraftPermille(_planet, position, nowMs);

        /// <summary>
        /// True when <paramref name="direction"/> is open sea water not currently covered by a walkable ice bridge.
        /// REQ: docs/design/destructibles.md#進階元素環境互動.
        /// </summary>
        /// <remarks>
        /// Pre: direction unit length; nowMs >= 0.
        /// Post: false when terrain is land or covered by a live IceBridge; true otherwise.
        /// Side effects: none.
        /// </remarks>
        public bool IsEffectiveSea(float3 direction, long nowMs)
        {
            Contract.Requires(math.abs(math.lengthsq(direction) - 1f) <= 2e-3f, "direction must be unit length");
            Contract.Requires(nowMs >= 0, "nowMs must be >= 0");
            return _surface.IsSea(direction) && !_chemistry.IsOnIceBridge(_planet, direction, nowMs);
        }

        private void StepChemistryPrune(long nowMs)
        {
            _chemistry.PruneExpired(nowMs);
            for (int i = _steamClouds.Count - 1; i >= 0; i--)
            {
                if (nowMs >= _steamClouds[i].ExpiresAtMs)
                {
                    _steamClouds.RemoveAt(i);
                }
            }
        }

        private void RefreshGrassUpdraft(int index, long nowMs)
        {
            if (_objects == null)
            {
                return;
            }

            FireKind kind = FireRules.KindOf(_objects.CompositionOf(index));
            if (kind == FireKind.Grass)
            {
                float3 up = _planet.ToDirection(_objects.CenterOf(index));
                _chemistry.RefreshUpdraft(_objects.IdOf(index), up,
                    _balance.Chemistry.UpdraftRadiusMm * 0.001f, nowMs + _balance.Chemistry.UpdraftLingerMs);
            }
        }

        private void RefreshAllBurningGrassUpdrafts(long nowMs)
        {
            if (_objects == null)
            {
                return;
            }

            for (int i = 0; i < _objects.Count; i++)
            {
                if (_objects.IsBurning(i))
                {
                    RefreshGrassUpdraft(i, nowMs);
                }
            }
        }

        private void RegisterSteamCloud(float3 worldPos, long nowMs)
        {
            _steamClouds.Add(new SteamCloud
            {
                CenterDirection = Up(worldPos),
                RadiusM = AilmentTuning.SteamRadiusM,
                ExpiresAtMs = nowMs + AilmentTuning.SteamDurationMs,
            });
        }

        private void ClearChemistryDirectHits() => _conductDirectHits.Clear();

        private void RecordChemistryDirectHit(int unitId) => _conductDirectHits.Add(unitId);

        private void ResolveVolumeChemistry(int casterId, int slot, in CastContext ctx, in HitVolume volume,
            float3 anchor, float3 forward, long nowMs)
        {
            ChemistryTuning chem = _balance.Chemistry;
            Element elem = ctx.Move.Element;

            if (elem == Element.Ice)
            {
                float radiusM = chem.IceBridgeRadiusMm * 0.001f;
                long expiresAt = nowMs + chem.IceBridgeDurationMs;
                float3 anchorDir = _planet.ToDirection(anchor);
                if (_surface.IsSea(anchorDir))
                {
                    _chemistry.TryFreezeWater(_planet, anchorDir, radiusM, expiresAt);
                }

                if ((volume.Kind == HitVolumeKind.Rect || volume.Kind == HitVolumeKind.Sector) && volume.ReachMm > 0)
                {
                    float3 up = anchorDir;
                    float3 fwd = Tangent(up, forward);
                    float arc = (volume.ReachMm * 0.0005f) / _planet.Radius;
                    float3 midDir = math.normalize(up * math.cos(arc) + fwd * math.sin(arc));
                    if (_surface.IsSea(midDir))
                    {
                        _chemistry.TryFreezeWater(_planet, midDir, radiusM, expiresAt);
                    }
                }

                return;
            }

            if (elem == Element.Fire)
            {
                float meltRadiusM = math.max(1f, volume.ReachMm * 0.001f);
                _chemistry.MeltIceBridgesAt(_planet, _planet.ToDirection(anchor), meltRadiusM);
                return;
            }

            if (elem == Element.Thunder)
            {
                TryTriggerThunderConduction(casterId, slot, ctx, volume, anchor, forward, nowMs);
                return;
            }

            if (elem == Element.Wind)
            {
                ResolveWindChemistry(casterId, ctx, volume, anchor, forward, nowMs);
            }
        }

        private void TryTriggerThunderConduction(int casterId, int slot, in CastContext ctx, in HitVolume volume,
            float3 anchor, float3 forward, long nowMs)
        {
            ChemistryTuning chem = _balance.Chemistry;
            float hopRadiusM = chem.ConductRadiusMm * 0.001f;
            _conductQueue.Clear();
            _conductVisitedObjects.Clear();
            _conductVisitedUnits.Clear();

            float3 anchorDir = _planet.ToDirection(anchor);
            if (_surface.IsSea(anchorDir))
            {
                _conductQueue.Enqueue(new ConductNode { Position = anchor, Hop = 1 });
            }

            if (_objectIndex != null && _objects != null)
            {
                float reachM = ((long)volume.ReachMm + volume.WidthMm + volume.HalfHeightMm) * 0.001f + _objectIndex.MaxHitRadiusM;
                _conductObjectScratch.Clear();
                _objectIndex.Query(anchor, reachM, _conductObjectScratch);
                _conductObjectScratch.Sort((a, b) => a.Id.CompareTo(b.Id));
                for (int i = 0; i < _conductObjectScratch.Count; i++)
                {
                    DestructibleCandidate c = _conductObjectScratch[i];
                    if (_objects.IsDestroyed(c.Id) || !c.Composition.Dominant.Conductive)
                    {
                        continue;
                    }

                    if (MoveGeometry.Overlaps(volume, _planet, anchor, forward, c.Center, c.HitRadiusM))
                    {
                        _conductVisitedObjects.Add(c.Id);
                        _conductQueue.Enqueue(new ConductNode { Position = c.Center, Hop = 1 });
                    }
                }
            }

            foreach (int hitUnitId in _conductDirectHits)
            {
                if (hitUnitId < 0 || hitUnitId >= _units.Count)
                {
                    continue;
                }

                EncounterUnit u = _units[hitUnitId];
                if (!u.IsActive)
                {
                    continue;
                }

                if (u.Combatant.Ailments.IsActive(Ailment.Soaked, nowMs) || _surface.IsSea(Up(u.Position)))
                {
                    _conductVisitedUnits.Add(u.Id);
                    _conductQueue.Enqueue(new ConductNode { Position = u.Position, Hop = 1 });
                }
            }

            if (_conductQueue.Count == 0)
            {
                return;
            }

            RunConductionBfs(casterId, slot, ctx.Move.Power, ctx.MasteryPercent, ctx.Attack, ctx.AttackerLevelPpm,
                hopRadiusM, chem.ConductMaxHops, chem.ConductFalloffPercent, chem.ConductShockBuildup, nowMs);
        }

        private void TriggerEnvironmentLightningConduction(float3 strikePos, long struckObjectId, long nowMs)
        {
            ChemistryTuning chem = _balance.Chemistry;
            float hopRadiusM = chem.ConductRadiusMm * 0.001f;
            _conductQueue.Clear();
            _conductVisitedObjects.Clear();
            _conductVisitedUnits.Clear();
            _conductDirectHits.Clear();

            float3 strikeDir = _planet.ToDirection(strikePos);
            bool conductiveTrigger = _surface.IsSea(strikeDir);
            if (struckObjectId >= 0 && _objects != null)
            {
                int slotIdx = _objects.IndexOf(struckObjectId);
                if (slotIdx >= 0 && _objects.CompositionOf(slotIdx).Dominant.Conductive)
                {
                    conductiveTrigger = true;
                    _conductVisitedObjects.Add(struckObjectId);
                }
            }

            if (!conductiveTrigger)
            {
                return;
            }

            _conductQueue.Enqueue(new ConductNode { Position = strikePos, Hop = 1 });
            RunConductionBfs(NoSource, 0, LightningSchedule.ObjectPower, 100, DamageModel.NeutralStat,
                GameData.LevelCurve.PpmOne, hopRadiusM, chem.ConductMaxHops, chem.ConductFalloffPercent,
                chem.ConductShockBuildup, nowMs);
        }

        private void RunConductionBfs(int casterId, int slot, int basePower, int mastery, int attack, int levelPpm,
            float hopRadiusM, int maxHops, int falloffPercent, int shockBuildup, long nowMs)
        {
            while (_conductQueue.Count > 0)
            {
                ConductNode node = _conductQueue.Dequeue();
                if (node.Hop > maxHops)
                {
                    continue;
                }

                int scalePct = math.max(10, 100 - node.Hop * falloffPercent);
                int hopPower = basePower > 0 ? math.max(1, (int)(((long)basePower * scalePct + 50) / 100)) : 0;

                // Propagate to nearby soaked or in-water units (deterministic ID order).
                _conductUnitScratch.Clear();
                for (int i = 0; i < _units.Count; i++)
                {
                    EncounterUnit u = _units[i];
                    if (!u.IsActive || _conductVisitedUnits.Contains(u.Id))
                    {
                        continue;
                    }

                    bool isWet = u.Combatant.Ailments.IsActive(Ailment.Soaked, nowMs) || _surface.IsSea(Up(u.Position));
                    if (!isWet && node.Hop > 1)
                    {
                        continue;
                    }

                    if (ArcM(Up(node.Position), Up(u.Position), _planet.Radius) <= hopRadiusM + u.BodyRadiusM)
                    {
                        _conductUnitScratch.Add(u.Id);
                    }
                }

                for (int k = 0; k < _conductUnitScratch.Count; k++)
                {
                    EncounterUnit u = _units[_conductUnitScratch[k]];
                    _conductVisitedUnits.Add(u.Id);
                    if (!_conductDirectHits.Contains(u.Id) &&
                        !(_activeTrainer < 0 && u.Side == EncounterSide.Player && IsInSafeSettlement(u.Position, u.CollisionRadiusM)))
                    {
                        int resist = u.Combatant.EffectiveResistPercent(Element.Thunder, nowMs);
                        int dealt = 0;
                        if (hopPower > 0)
                        {
                            int dmg = DamageModel.Compute(hopPower, mastery, resist, attack,
                                u.Combatant.Core.Defence(Polarity.Yin), 0, levelPpm);
                            dealt = u.Combatant.ApplyDirectDamage(dmg, nowMs);
                            UpdateBossStage(u);
                        }

                        if (!u.Combatant.IsFainted && shockBuildup > 0)
                        {
                            u.Combatant.Ailments.ApplyBuildup(Ailment.Shock, shockBuildup, resist, 0,
                                false, false, 1000, 1000, mastery, attack, levelPpm, u.Combatant.MaxHp, nowMs);
                        }

                        _events.Add(new EncounterEvent(EncounterEventKind.ElementConducted, casterId, u.Id, node.Hop, dealt));
                        if (u.Combatant.IsFainted)
                        {
                            _events.Add(new EncounterEvent(EncounterEventKind.Faint, casterId, u.Id, slot, 0));
                            if (u.Side == EncounterSide.Player)
                            {
                                OnPlayerSideUnitFainted(nowMs);
                            }
                        }
                        else if (u.Side == EncounterSide.Wild && !u.Engaged && !u.IsConfrontationAlly && _activeTrainer < 0)
                        {
                            if (HasEngageSlot(u))
                            {
                                Engage(u);
                            }
                            else
                            {
                                u.WantsEngage = true;
                            }
                        }
                    }

                    bool unitWet = u.Combatant.Ailments.IsActive(Ailment.Soaked, nowMs) || _surface.IsSea(Up(u.Position));
                    if (unitWet && node.Hop < maxHops)
                    {
                        _conductQueue.Enqueue(new ConductNode { Position = u.Position, Hop = node.Hop + 1 });
                    }
                }

                // Propagate to nearby conductive destructibles (deterministic ID order).
                if (_objectIndex != null && _objects != null && node.Hop < maxHops)
                {
                    _conductObjectScratch.Clear();
                    _objectIndex.Query(node.Position, hopRadiusM + _objectIndex.MaxHitRadiusM, _conductObjectScratch);
                    _conductObjectScratch.Sort((a, b) => a.Id.CompareTo(b.Id));
                    for (int i = 0; i < _conductObjectScratch.Count; i++)
                    {
                        DestructibleCandidate c = _conductObjectScratch[i];
                        if (_objects.IsDestroyed(c.Id) || _conductVisitedObjects.Contains(c.Id) ||
                            !c.Composition.Dominant.Conductive)
                        {
                            continue;
                        }

                        if (ArcM(Up(node.Position), Up(c.Center), _planet.Radius) <= hopRadiusM + c.HitRadiusM)
                        {
                            _conductVisitedObjects.Add(c.Id);
                            _conductQueue.Enqueue(new ConductNode { Position = c.Center, Hop = node.Hop + 1 });
                        }
                    }
                }
            }
        }

        private void ResolveWindChemistry(int casterId, in CastContext ctx, in HitVolume volume,
            float3 anchor, float3 forward, long nowMs)
        {
            ChemistryTuning chem = _balance.Chemistry;
            float spreadRadiusM = chem.WindSpreadRadiusMm * 0.001f;
            float3 anchorDir = _planet.ToDirection(anchor);
            float3 windDir = Tangent(anchorDir, forward);

            // 1. Disperse overlapping steam clouds.
            float clearRadiusM = math.max(1f, volume.ReachMm * 0.001f);
            for (int i = _steamClouds.Count - 1; i >= 0; i--)
            {
                if (ArcM(anchorDir, _steamClouds[i].CenterDirection, _planet.Radius) <=
                    _steamClouds[i].RadiusM + clearRadiusM)
                {
                    _steamClouds.RemoveAt(i);
                }
            }

            // 2. Fan burning objects downwind into nearby flammables.
            if (_objectIndex != null && _objects != null && chem.WindSpreadHeat > 0)
            {
                float reachM = ((long)volume.ReachMm + volume.WidthMm + volume.HalfHeightMm) * 0.001f + _objectIndex.MaxHitRadiusM;
                _conductObjectScratch.Clear();
                _objectIndex.Query(anchor, reachM, _conductObjectScratch);
                for (int i = 0; i < _conductObjectScratch.Count; i++)
                {
                    DestructibleCandidate burning = _conductObjectScratch[i];
                    if (_objects.IsDestroyed(burning.Id))
                    {
                        continue;
                    }

                    int bIdx = _objects.IndexOf(burning.Id);
                    if (bIdx < 0 || !_objects.IsBurning(bIdx) ||
                        !MoveGeometry.Overlaps(volume, _planet, anchor, forward, burning.Center, burning.HitRadiusM))
                    {
                        continue;
                    }

                    float3 bUp = _planet.ToDirection(burning.Center);
                    float3 bFwd = Tangent(bUp, windDir);
                    _fireBuffer.Clear();
                    _objectIndex.Query(burning.Center, spreadRadiusM, _fireBuffer);
                    for (int k = 0; k < _fireBuffer.Count; k++)
                    {
                        DestructibleCandidate targetObj = _fireBuffer[k];
                        if (targetObj.Id == burning.Id || _objects.IsDestroyed(targetObj.Id) ||
                            targetObj.Composition.Dominant.Flammable == Flammability.None)
                        {
                            continue;
                        }

                        int tIdx = _objects.IndexOf(targetObj.Id);
                        if (tIdx >= 0 && _objects.IsBurning(tIdx))
                        {
                            continue;
                        }

                        float3 toward = targetObj.Center - burning.Center;
                        toward -= bUp * math.dot(toward, bUp);
                        if (math.lengthsq(toward) > 1e-6f && math.dot(math.normalize(toward), bFwd) < 0f)
                        {
                            continue;
                        }

                        int total = HeatOf(targetObj.Id) + chem.WindSpreadHeat;
                        if (total < FireRules.IgniteHeat)
                        {
                            _heat[targetObj.Id] = total;
                            continue;
                        }

                        _heat.Remove(targetObj.Id);
                        if (tIdx < 0)
                        {
                            tIdx = _objects.Register(targetObj.Id, targetObj.Composition, targetObj.VolumeL, targetObj.Center);
                        }

                        IgniteSlot(tIdx, nowMs);
                    }
                }
            }

            // 3. Spread active spreadable ailments downwind from overlapped units.
            foreach (int srcId in _conductDirectHits)
            {
                if (srcId < 0 || srcId >= _units.Count)
                {
                    continue;
                }

                EncounterUnit src = _units[srcId];
                if (!src.IsActive)
                {
                    continue;
                }

                float3 srcUp = Up(src.Position);
                float3 srcFwd = Tangent(srcUp, windDir);
                for (int i = 0; i < _units.Count; i++)
                {
                    EncounterUnit dst = _units[i];
                    if (dst.Id == src.Id || !dst.IsActive || dst.Side != src.Side)
                    {
                        continue;
                    }

                    if (ArcM(srcUp, Up(dst.Position), _planet.Radius) > spreadRadiusM + dst.BodyRadiusM)
                    {
                        continue;
                    }

                    float3 toward = dst.Position - src.Position;
                    toward -= srcUp * math.dot(toward, srcUp);
                    if (math.lengthsq(toward) > 1e-6f && math.dot(math.normalize(toward), srcFwd) < 0f)
                    {
                        continue;
                    }

                    SpreadSingleAilment(src.Combatant.Ailments, dst, Ailment.Burn, ctx, nowMs);
                    SpreadSingleAilment(src.Combatant.Ailments, dst, Ailment.Soaked, ctx, nowMs);
                    SpreadSingleAilment(src.Combatant.Ailments, dst, Ailment.Frostbite, ctx, nowMs);
                    SpreadSingleAilment(src.Combatant.Ailments, dst, Ailment.Toxin, ctx, nowMs);
                    SpreadSingleAilment(src.Combatant.Ailments, dst, Ailment.Shock, ctx, nowMs);
                }
            }
        }
    }
}
