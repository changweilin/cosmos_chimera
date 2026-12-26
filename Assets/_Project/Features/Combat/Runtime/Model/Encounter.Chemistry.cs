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

        /// <summary>Currently active temporary ice bridges formed on sea water or puddles (BotW chemistry).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<IceBridge> ActiveIceBridges => _chemistry.ActiveIceBridges;

        /// <summary>Currently active thermal/wind updraft zones (BotW chemistry).</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<UpdraftZone> ActiveUpdrafts => _chemistry.ActiveUpdrafts;

        /// <summary>Currently active conductive water puddles on land.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<WaterPuddle> ActiveWaterPuddles => _chemistry.ActiveWaterPuddles;

        /// <summary>Temporary mud and frozen soil on land.</summary>
        /// <remarks>Pre: none. Post: live read-only view. Side effects: none.</remarks>
        public IReadOnlyList<MudPatch> ActiveMud => _chemistry.Mud;

        /// <summary>Ground movement scale for a position on the planet.</summary>
        /// <remarks>Pre: unit direction, nonnegative time. Post: normal speed outside live soft mud. Side effects: none.</remarks>
        public float MudSpeedScale(float3 direction, long nowMs)
        {
            Contract.Requires(math.abs(math.lengthsq(direction) - 1f) <= 2e-3f, "direction must be unit length");
            Contract.Requires(nowMs >= 0, "nowMs must be >= 0");
            return _chemistry.OnMud(_planet, direction, nowMs) ? GeothermalRules.MudMoveSpeedScale : 1f;
        }

        /// <summary>Currently active steam clouds from Fire+Water reactions.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<SteamCloud> ActiveSteamClouds => _chemistry.ActiveSteamClouds;

        /// <summary>Transient thunder conduction arcs emitted during the current simulation timestamp.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<ConductionArc> ActiveConductionArcs => _chemistry.ActiveConductionArcs;

        /// <summary>Transient light refraction beams emitted during the current simulation timestamp.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<RefractionBeam> ActiveRefractionBeams => _chemistry.ActiveRefractionBeams;

        /// <summary>Transient elemental reaction bursts emitted during the current simulation timestamp.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<ReactionBurstPoint> ActiveReactionBursts => _chemistry.ActiveReactionBursts;

        /// <summary>Number of active steam clouds currently lingering from Fire+Water reactions.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int ActiveSteamCloudCount => _chemistry.ActiveSteamClouds.Count;

        /// <summary>
        /// Samples thermal updraft lift strength (0..1000) at <paramref name="position"/> and <paramref name="nowMs"/>.
        /// REQ: docs/design/destructibles.md#進階元素環境互動.
        /// </summary>
        /// <remarks>
        /// Pre: position finite; nowMs &gt;= 0.
        /// Post: 1000 inside any active updraft (including linger), else 0.
        /// Side effects: none (pure query).
        /// </remarks>
        public int SampleUpdraftPermille(float3 position, long nowMs) =>
            _chemistry.SampleUpdraftPermille(_planet, position, nowMs);

        /// <summary>
        /// True when <paramref name="direction"/> is open sea water not currently covered by a walkable ice bridge.
        /// REQ: docs/design/destructibles.md#進階元素環境互動.
        /// </summary>
        /// <remarks>
        /// Pre: direction unit length; nowMs &gt;= 0.
        /// Post: false when terrain is land or covered by a live IceBridge; true otherwise.
        /// Side effects: none.
        /// </remarks>
        public bool IsEffectiveSea(float3 direction, long nowMs)
        {
            Contract.Requires(math.abs(math.lengthsq(direction) - 1f) <= 2e-3f, "direction must be unit length");
            Contract.Requires(nowMs >= 0, "nowMs must be >= 0");
            return _surface.IsSea(direction) && !_chemistry.IsOnIceBridge(_planet, direction, nowMs);
        }

        /// <summary>Freezes a temporary walkable ice patch on sea water for <c>IceStride</c> traversal.</summary>
        /// <remarks>
        /// REQ: docs/design/field-utilities.md#5-被動生活被動技.
        /// Pre: <paramref name="direction"/> unit length; <paramref name="nowMs"/> &gt;= 0.
        /// Post: returns true and creates/refreshes a temporary IceBridge iff <paramref name="direction"/> is sea.
        /// Side effects: mutates active ice bridges.
        /// </remarks>
        public bool TryPlaceIceStridePatch(float3 direction, long nowMs)
        {
            Contract.Requires(math.abs(math.lengthsq(direction) - 1f) <= 2e-3f, "direction must be unit length");
            Contract.Requires(nowMs >= 0, "nowMs must be >= 0");
            if (!_surface.IsSea(direction))
            {
                return false;
            }

            _chemistry.TryFreezeWater(_planet, direction, 2.5f, nowMs + 6000);
            return true;
        }

        private void StepChemistryPrune(long nowMs) => _chemistry.PruneExpired(nowMs);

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
            _chemistry.AddSteamCloud(Up(worldPos), AilmentTuning.SteamRadiusM, nowMs + AilmentTuning.SteamDurationMs);
        }

        private bool IsPositionInSteam(float3 worldPos, long nowMs) =>
            _chemistry.ActiveSteamClouds.Count > 0 &&
            math.lengthsq(worldPos - _planet.Center) >= 1e-4f &&
            _chemistry.IsInSteam(_planet, Up(worldPos), nowMs);

        private void ClearChemistryDirectHits() => _conductDirectHits.Clear();

        private void RecordChemistryDirectHit(int unitId) => _conductDirectHits.Add(unitId);

        private void OnObjectHitChemistry(int casterId, EncounterSide casterSide, in DestructibleCandidate candidate,
            in ObjectHitResult hit, in CastContext ctx, long nowMs)
        {
            if ((hit.Reactions & ObjectReaction.Extinguished) != 0)
            {
                RegisterSteamCloud(candidate.Center, nowMs);
            }

            if ((hit.Reactions & ObjectReaction.Shattered) != 0)
            {
                _chemistry.RecordBurst(candidate.Center, ctx.Move.Element, AilmentReactionKind.Shatter, 2.5f, nowMs);
                // Frozen stone/object shattering sends out crystal splinters to nearby opposing units.
                if (candidate.Composition.Dominant.Brittle != Brittleness.Always)
                {
                    SplashShatterDamage(casterId, casterSide, candidate.Center, ctx, nowMs);
                }
            }

            if ((hit.Reactions & ObjectReaction.Overgrown) != 0)
            {
                _chemistry.RecordBurst(candidate.Center, Element.Wood, AilmentReactionKind.None, 2.2f, nowMs);
            }
        }

        private void SplashShatterDamage(int casterId, EncounterSide casterSide, float3 center, in CastContext ctx, long nowMs)
        {
            float3 centerUp = Up(center);
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (!u.IsActive || u.Side == casterSide ||
                    (_activeTrainer < 0 && u.Side == EncounterSide.Player && IsInSafeSettlement(u.Position, u.CollisionRadiusM)))
                {
                    continue;
                }

                if (ArcM(centerUp, Up(u.Position), _planet.Radius) <= 2.5f + u.BodyRadiusM)
                {
                    int resist = u.Combatant.EffectiveResistPercent(ctx.Move.Element, nowMs);
                    int dmg = DamageModel.Compute(25, ctx.MasteryPercent, resist, ctx.Attack,
                        u.Combatant.Core.Defence(ctx.Move.Polarity), 0, ctx.AttackerLevelPpm);
                    int dealt = u.Combatant.ApplyDirectDamage(dmg, nowMs);
                    UpdateBossStage(u);
                    _events.Add(new EncounterEvent(EncounterEventKind.Hit, casterId, u.Id, 0, dealt));
                    if (u.Combatant.IsFainted)
                    {
                        _events.Add(new EncounterEvent(EncounterEventKind.Faint, casterId, u.Id, 0, 0));
                        if (u.Side == EncounterSide.Player)
                        {
                            OnPlayerSideUnitFainted(nowMs);
                        }
                    }
                }
            }
        }

        private void ResolveVolumeChemistry(int casterId, EncounterSide casterSide, int slot, in CastContext ctx,
            in HitVolume volume, float3 anchor, float3 forward, long nowMs)
        {
            ChemistryTuning chem = _balance.Chemistry;
            Element elem = ctx.Move.Element;
            float3 anchorDir = _planet.ToDirection(anchor);

            if (elem == Element.Water)
            {
                if (!_surface.IsSea(anchorDir))
                {
                    float puddleRadius = math.clamp(volume.WidthMm * 0.0005f, 2.0f, 4.0f);
                    _chemistry.TrySpawnPuddle(_planet, anchorDir, puddleRadius, nowMs + 15000);
                }

                return;
            }

            if (elem == Element.Earth)
            {
                _chemistry.MuddyPuddles(_planet, anchorDir, volume.ReachMm * 0.001f, nowMs);
                return;
            }

            if (elem == Element.Ice)
            {
                float radiusM = chem.IceBridgeRadiusMm * 0.001f;
                long expiresAt = nowMs + chem.IceBridgeDurationMs;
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

                float freezeRadius = math.max(radiusM, volume.ReachMm * 0.001f);
                _chemistry.FreezeMud(_planet, anchorDir, freezeRadius, nowMs, expiresAt);
                _chemistry.FreezePuddlesAt(_planet, anchorDir, freezeRadius, expiresAt);
                return;
            }

            if (elem == Element.Fire)
            {
                float meltRadiusM = math.max(1f, volume.ReachMm * 0.001f);
                int melted = _chemistry.MeltIceBridgesAt(_planet, anchorDir, meltRadiusM);
                int evaporated = _chemistry.EvaporatePuddlesAt(_planet, anchorDir, meltRadiusM);
                if (melted > 0 || evaporated > 0)
                {
                    RegisterSteamCloud(anchor, nowMs);
                }

                WeatherProfile wp = WeatherAt(anchorDir, nowMs);
                if (wp.Kind == WeatherKind.SporeHaze || wp.Exotic == WeatherKind.SporeHaze)
                {
                    TriggerSporeIgnition(anchor, nowMs);
                }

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
                return;
            }

            if (elem == Element.Light)
            {
                ResolveLightRefraction(casterId, casterSide, ctx, volume, anchor, forward, nowMs);
                return;
            }

            if (elem == Element.Shadow)
            {
                ResolveShadowBulbPulse(casterSide, ctx, volume, anchor, forward, nowMs);
            }
        }

        private void TriggerSporeIgnition(float3 anchor, long nowMs)
        {
            // REQ: docs/design/weather.md#屬性 孢子霧 — Fire moves ignite spores in a 3 m explosion hurting everyone & igniting flammables.
            const float sporeRadiusM = 3.0f;
            const int sporePermille = 80;
            float3 anchorDir = Up(anchor);
            _chemistry.RecordBurst(anchor, Element.Wood, AilmentReactionKind.ToxicIgnition, sporeRadiusM, nowMs);

            bool playerInHazard = _player != null && !_player.IsDowned && !IsInSafeSettlement(_playerCenter, PlayerBodyRadiusM) &&
                SurfaceDistanceM(_playerCenter, anchorDir) <= sporeRadiusM + PlayerBodyRadiusM;
            int selectedId = SelectedPlayerUnitId();

            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (!u.IsActive || IsInSafeSettlement(u.Position, u.CollisionRadiusM) ||
                    SurfaceDistanceM(u.Position, anchorDir) > sporeRadiusM + u.BodyRadiusM)
                {
                    continue;
                }

                if (playerInHazard && u.Id == selectedId)
                {
                    continue;
                }

                int dealt = u.Combatant.ReceiveEnvironmentDamage(Element.Fire, sporePermille, nowMs);
                _events.Add(new EncounterEvent(EncounterEventKind.WeatherHazard, NoSource, u.Id, (int)WeatherKind.SporeHaze, dealt));
                if (u.Combatant.IsFainted)
                {
                    _events.Add(new EncounterEvent(EncounterEventKind.Faint, NoSource, u.Id, 0, 0));
                    if (u.Side == EncounterSide.Player)
                    {
                        OnPlayerSideUnitFainted(nowMs);
                    }
                }
            }

            if (playerInHazard)
            {
                int amount = (int)(((long)PlayerDamageBasisMaxHp() * sporePermille + 500) / 1000);
                int dealt = _player.ApplyDamage(math.max(1, amount), nowMs);
                _events.Add(new EncounterEvent(EncounterEventKind.WeatherHazard, NoSource, PlayerCharacterId,
                    (int)WeatherKind.SporeHaze, dealt));
                if (_player.IsDowned)
                {
                    _events.Add(new EncounterEvent(EncounterEventKind.PlayerDowned, NoSource, PlayerCharacterId, 0, 0));
                }
            }

            if (_objectIndex != null && _objects != null)
            {
                _fireBuffer.Clear();
                _objectIndex.Query(anchor, sporeRadiusM, _fireBuffer);
                for (int i = 0; i < _fireBuffer.Count; i++)
                {
                    DestructibleCandidate c = _fireBuffer[i];
                    if (_objects.IsDestroyed(c.Id) || c.Composition.Dominant.Flammable == Flammability.None)
                    {
                        continue;
                    }

                    int idx = _objects.IndexOf(c.Id);
                    if (idx < 0)
                    {
                        idx = _objects.Register(c.Id, c.Composition, c.VolumeL, c.Center);
                    }

                    IgniteSlot(idx, nowMs);
                }
            }
        }

        private void ResolveLightRefraction(int casterId, EncounterSide casterSide, in CastContext ctx,
            in HitVolume volume, float3 anchor, float3 forward, long nowMs)
        {
            if (_objectIndex == null || _objects == null)
            {
                return;
            }

            float reachM = ((long)volume.ReachMm + volume.WidthMm + volume.HalfHeightMm) * 0.001f + _objectIndex.MaxHitRadiusM;
            _conductObjectScratch.Clear();
            _objectIndex.Query(anchor, reachM, _conductObjectScratch);
            _conductObjectScratch.Sort((a, b) => a.Id.CompareTo(b.Id));

            for (int i = 0; i < _conductObjectScratch.Count; i++)
            {
                DestructibleCandidate c = _conductObjectScratch[i];
                if (_objects.IsDestroyed(c.Id))
                {
                    continue;
                }

                Substance dom = c.Composition.Dominant;
                bool refractive = dom.Id == "crystal" || dom.Id == "glass" || dom.Element == Element.Ice;
                if (!refractive || !MoveGeometry.Overlaps(volume, _planet, anchor, forward, c.Center, c.HitRadiusM))
                {
                    continue;
                }

                EncounterUnit best = null;
                float bestDist = 8.0f;
                float3 cUp = Up(c.Center);
                for (int uIdx = 0; uIdx < _units.Count; uIdx++)
                {
                    EncounterUnit u = _units[uIdx];
                    if (!u.IsActive || u.Side == casterSide ||
                        (_activeTrainer < 0 && u.Side == EncounterSide.Player && IsInSafeSettlement(u.Position, u.CollisionRadiusM)))
                    {
                        continue;
                    }

                    float d = ArcM(cUp, Up(u.Position), _planet.Radius);
                    if (d <= 8.0f + u.BodyRadiusM && (best == null || d < bestDist - 1e-4f || (math.abs(d - bestDist) <= 1e-4f && u.Id < best.Id)))
                    {
                        best = u;
                        bestDist = d;
                    }
                }

                if (best == null)
                {
                    continue;
                }

                _chemistry.RecordRefractionBeam(c.Center, best.Position, Element.Light, nowMs);
                int resist = best.Combatant.EffectiveResistPercent(Element.Light, nowMs);
                int power = math.max(1, ctx.EffectivePower / 2);
                int dmg = DamageModel.Compute(power, ctx.MasteryPercent, resist, ctx.Attack,
                    best.Combatant.Core.Defence(ctx.Move.Polarity), 0, ctx.AttackerLevelPpm);
                int dealt = best.Combatant.ApplyDirectDamage(dmg, nowMs);
                UpdateBossStage(best);
                _events.Add(new EncounterEvent(EncounterEventKind.Hit, casterId, best.Id, 0, dealt));
                if (!best.Combatant.IsFainted)
                {
                    AilmentActionResult ar = best.Combatant.Ailments.ApplyBuildup(Ailment.Dazzle, 35, resist, 0,
                        false, false, 1000, 1000, ctx.MasteryPercent, ctx.Attack, ctx.AttackerLevelPpm,
                        best.Combatant.MaxHp, nowMs);
                    EmitAilmentEvents(casterId, best, ar, nowMs);
                }
                else
                {
                    _events.Add(new EncounterEvent(EncounterEventKind.Faint, casterId, best.Id, 0, 0));
                    if (best.Side == EncounterSide.Player)
                    {
                        OnPlayerSideUnitFainted(nowMs);
                    }
                }
            }
        }

        private void ResolveShadowBulbPulse(EncounterSide casterSide, in CastContext ctx,
            in HitVolume volume, float3 anchor, float3 forward, long nowMs)
        {
            if (_objectIndex == null || _objects == null)
            {
                return;
            }

            float reachM = ((long)volume.ReachMm + volume.WidthMm + volume.HalfHeightMm) * 0.001f + _objectIndex.MaxHitRadiusM;
            _conductObjectScratch.Clear();
            _objectIndex.Query(anchor, reachM, _conductObjectScratch);
            for (int i = 0; i < _conductObjectScratch.Count; i++)
            {
                DestructibleCandidate c = _conductObjectScratch[i];
                string domId = c.Composition.Dominant.Id;
                if ((domId != "bulb" && domId != "fiber") ||
                    !MoveGeometry.Overlaps(volume, _planet, anchor, forward, c.Center, c.HitRadiusM))
                {
                    continue;
                }

                const float pulseRadiusM = 4.0f;
                _chemistry.RecordBurst(c.Center, Element.Shadow, AilmentReactionKind.None, pulseRadiusM, nowMs);
                float3 cUp = Up(c.Center);
                for (int uIdx = 0; uIdx < _units.Count; uIdx++)
                {
                    EncounterUnit u = _units[uIdx];
                    if (!u.IsActive || u.Side == casterSide ||
                        (_activeTrainer < 0 && u.Side == EncounterSide.Player && IsInSafeSettlement(u.Position, u.CollisionRadiusM)))
                    {
                        continue;
                    }

                    if (ArcM(cUp, Up(u.Position), _planet.Radius) <= pulseRadiusM + u.BodyRadiusM)
                    {
                        int resist = u.Combatant.EffectiveResistPercent(Element.Shadow, nowMs);
                        AilmentActionResult ar = u.Combatant.Ailments.ApplyBuildup(Ailment.Eclipse, 40, resist, 0,
                            false, false, 1000, 1000, ctx.MasteryPercent, ctx.Attack, ctx.AttackerLevelPpm,
                            u.Combatant.MaxHp, nowMs);
                        EmitAilmentEvents(NoSource, u, ar, nowMs);
                    }
                }
            }
        }

        private void TryTriggerThunderConduction(int casterId, int slot, in CastContext ctx, in HitVolume volume,
            float3 anchor, float3 forward, long nowMs)
        {
            ChemistryTuning chem = _balance.Chemistry;
            float3 anchorDir = _planet.ToDirection(anchor);
            float hopRadiusM = chem.ConductRadiusMm * 0.001f + (IsStormWeatherAt(anchorDir, nowMs) ? 2.0f : 0f);
            _conductQueue.Clear();
            _conductVisitedObjects.Clear();
            _conductVisitedUnits.Clear();

            if (_surface.IsSea(anchorDir) || _chemistry.IsOnPuddle(_planet, anchorDir, nowMs))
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
                    if (_objects.IsDestroyed(c.Id) || !IsConductiveCandidate(c, nowMs))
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

                if (IsUnitWetOrInWater(u, nowMs))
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
            float3 strikeDir = _planet.ToDirection(strikePos);
            float hopRadiusM = chem.ConductRadiusMm * 0.001f + (IsStormWeatherAt(strikeDir, nowMs) ? 2.0f : 0f);
            _conductQueue.Clear();
            _conductVisitedObjects.Clear();
            _conductVisitedUnits.Clear();
            _conductDirectHits.Clear();

            bool conductiveTrigger = _surface.IsSea(strikeDir) || _chemistry.IsOnPuddle(_planet, strikeDir, nowMs);
            if (struckObjectId >= 0 && _objects != null)
            {
                int slotIdx = _objects.IndexOf(struckObjectId);
                if (slotIdx >= 0 && (_objects.CompositionOf(slotIdx).Dominant.Conductive || _objects.IsWet(slotIdx, nowMs)))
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

        private bool IsConductiveCandidate(in DestructibleCandidate c, long nowMs)
        {
            if (c.Composition.Dominant.Conductive)
            {
                return true;
            }

            int idx = _objects.IndexOf(c.Id);
            return idx >= 0 && _objects.IsWet(idx, nowMs);
        }

        private bool IsUnitWetOrInWater(EncounterUnit u, long nowMs)
        {
            float3 uDir = Up(u.Position);
            return u.Combatant.Ailments.IsActive(Ailment.Soaked, nowMs) ||
                _surface.IsSea(uDir) ||
                _chemistry.IsOnPuddle(_planet, uDir, nowMs);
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

                    bool isWet = IsUnitWetOrInWater(u, nowMs);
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
                    _chemistry.RecordConductionArc(node.Position, u.Position, node.Hop, nowMs);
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
                            AilmentActionResult ar = u.Combatant.Ailments.ApplyBuildup(Ailment.Shock, shockBuildup, resist, 0,
                                false, false, 1000, 1000, mastery, attack, levelPpm, u.Combatant.MaxHp, nowMs);
                            EmitAilmentEvents(casterId, u, ar, nowMs);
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

                    bool unitWet = IsUnitWetOrInWater(u, nowMs);
                    if (unitWet && node.Hop < maxHops)
                    {
                        _conductQueue.Enqueue(new ConductNode { Position = u.Position, Hop = node.Hop + 1 });
                    }
                }

                // Propagate to nearby conductive or wet destructibles (deterministic ID order).
                if (_objectIndex != null && _objects != null && node.Hop < maxHops)
                {
                    _conductObjectScratch.Clear();
                    _objectIndex.Query(node.Position, hopRadiusM + _objectIndex.MaxHitRadiusM, _conductObjectScratch);
                    _conductObjectScratch.Sort((a, b) => a.Id.CompareTo(b.Id));
                    for (int i = 0; i < _conductObjectScratch.Count; i++)
                    {
                        DestructibleCandidate c = _conductObjectScratch[i];
                        if (_objects.IsDestroyed(c.Id) || _conductVisitedObjects.Contains(c.Id) ||
                            !IsConductiveCandidate(c, nowMs))
                        {
                            continue;
                        }

                        if (ArcM(Up(node.Position), Up(c.Center), _planet.Radius) <= hopRadiusM + c.HitRadiusM)
                        {
                            _conductVisitedObjects.Add(c.Id);
                            _chemistry.RecordConductionArc(node.Position, c.Center, node.Hop, nowMs);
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
            _chemistry.DisperseSteamAt(_planet, anchorDir, clearRadiusM);

            // 2. Fan burning objects downwind into nearby flammables & generate/extend updrafts.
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
                    _chemistry.RefreshUpdraft(-burning.Id - 1_000_000L, bUp,
                        chem.UpdraftRadiusMm * 0.001f, nowMs + 4000);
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
