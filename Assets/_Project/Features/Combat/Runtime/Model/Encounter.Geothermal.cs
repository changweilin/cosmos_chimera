using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;

namespace Cosmimera.Combat
{
    /// <summary>A natural-gas vent detonation that fired during the last <see cref="Encounter.Tick"/>.</summary>
    /// <remarks>REQ: docs/design/planet-world.md#火山地熱. Pre: built by Encounter. Post: immutable. Side effects: none.</remarks>
    public readonly struct GeothermalBlast
    {
        internal GeothermalBlast(int featureId, float3 center, float radiusM, long nowMs)
        {
            FeatureId = featureId;
            Center = center;
            RadiusM = radiusM;
            AtMs = nowMs;
        }

        /// <summary>Index into <see cref="GeothermalLayout.Features"/>.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int FeatureId { get; }

        /// <summary>Unit direction of the vent center.</summary>
        /// <remarks>Pre: none. Post: unit vector. Side effects: none.</remarks>
        public float3 Center { get; }

        /// <summary>Blast radius in metres (6 m).</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float RadiusM { get; }

        /// <summary>CombatTime when the detonation occurred.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long AtMs { get; }
    }

    public sealed partial class Encounter
    {
        private GeothermalLayout _geothermal;
        private bool _geothermalImmuneVolcano;
        private bool _geothermalWeatherWard;
        private long _lastGeothermalStep = -1L;
        private long[] _geothermalLastEruptCycle;
        private long[] _gasVentReadyAtMs;
        private readonly List<GeothermalBlast> _geothermalBlasts = new List<GeothermalBlast>(4);
        private float _playerLaunchUpMps;
        private float _playerLaunchSideMps;

        /// <summary>Attaches rule-layer volcanic/geothermal features (P3-22). REQ: docs/design/planet-world.md#火山地熱.</summary>
        /// <remarks>
        /// Pre: layout != null; called at most once before the first Tick.
        /// Post: subsequent Ticks simulate all 7 geothermal feature kinds (LavaFlow, AshPlain, MudVolcano, Geyser,
        ///       SulfurVent, HotSpring, GasVent) deterministically.
        /// Side effects: stores layout reference and per-feature cycle/cooldown state arrays.
        /// </remarks>
        public void AttachGeothermal(GeothermalLayout layout, bool hasImmuneVolcano = false, bool hasWeatherWard = false)
        {
            Contract.Requires(layout != null, "layout must not be null");
            Contract.Requires(_geothermal == null, "geothermal already attached");
            Contract.Requires(_lastTickMs == long.MinValue, "attach before the first Tick");
            _geothermal = layout;
            _geothermalImmuneVolcano = hasImmuneVolcano;
            _geothermalWeatherWard = hasWeatherWard;
            int count = layout.Features.Count;
            _geothermalLastEruptCycle = new long[count];
            _gasVentReadyAtMs = new long[count];
            for (int i = 0; i < count; i++)
            {
                _geothermalLastEruptCycle[i] = -1L;
            }
        }

        /// <summary>Updates party immunities affecting geothermal hazards (<c>immune_volcano</c>, <c>weather_ward</c>).</summary>
        /// <remarks>Pre: none. Post: stored flags apply on the next Tick and modifier query. Side effects: updates flags.</remarks>
        public void SetGeothermalImmunities(bool hasImmuneVolcano, bool hasWeatherWard)
        {
            _geothermalImmuneVolcano = hasImmuneVolcano;
            _geothermalWeatherWard = hasWeatherWard;
        }

        /// <summary>Gas vent detonations that occurred during the last Tick (for presentation VFX).</summary>
        /// <remarks>Pre: none. Post: valid until next Tick. Side effects: none.</remarks>
        public IReadOnlyList<GeothermalBlast> GeothermalBlasts => _geothermalBlasts;

        /// <summary>Upward launch speed (m/s) for the player when <see cref="PlayerLaunchDirection"/> is non-zero.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public float PlayerLaunchUpMps => _playerLaunchUpMps;

        /// <summary>Outward horizontal launch speed (m/s) for the player when <see cref="PlayerLaunchDirection"/> is non-zero.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public float PlayerLaunchSideMps => _playerLaunchSideMps;

        /// <summary>Whether gas vent <paramref name="featureId"/> is currently recharging after a detonation.</summary>
        /// <remarks>
        /// Pre: featureId in [0, layout.Features.Count) when attached; nowMs &gt;= 0.
        /// Post: true iff nowMs &lt; readyAtMs.
        /// Side effects: none.
        /// </remarks>
        public bool IsGasVentRecharging(int featureId, long nowMs)
        {
            Contract.Requires(nowMs >= 0L, "nowMs must be >= 0");
            if (_geothermal == null || featureId < 0 || featureId >= _gasVentReadyAtMs.Length) return false;
            return nowMs < _gasVentReadyAtMs[featureId];
        }

        /// <summary>
        /// Computes geothermal movement speed and dodge-roll cooldown multipliers at <paramref name="direction"/>
        /// (AshPlain: 0.85x speed, 1.15x roll CD unless weather_ward; MudVolcano: 0.75x speed).
        /// </summary>
        /// <remarks>
        /// Pre: direction unit.
        /// Post: moveSpeedScale in (0, 1]; rollCooldownScale &gt;= 1f.
        /// Side effects: none.
        /// </remarks>
        public void GeothermalPlayerModifiersAt(float3 direction, out float moveSpeedScale, out float rollCooldownScale)
        {
            moveSpeedScale = 1f;
            rollCooldownScale = 1f;
            if (_geothermal == null) return;
            IReadOnlyList<GeothermalFeature> features = _geothermal.Features;
            for (int i = 0; i < features.Count; i++)
            {
                GeothermalFeature f = features[i];
                if (f.Kind != GeothermalKind.AshPlain && f.Kind != GeothermalKind.MudVolcano) continue;
                if (!GeothermalRules.Contains(f, direction, _planet.Radius)) continue;
                if (f.Kind == GeothermalKind.AshPlain && !_geothermalWeatherWard)
                {
                    moveSpeedScale = math.min(moveSpeedScale, GeothermalRules.AshMoveSpeedScale);
                    rollCooldownScale = math.max(rollCooldownScale, GeothermalRules.AshRollCooldownScale);
                }
                else if (f.Kind == GeothermalKind.MudVolcano)
                {
                    moveSpeedScale = math.min(moveSpeedScale, GeothermalRules.MudMoveSpeedScale);
                }
            }
        }

        private float GeothermalCreatureMoveSpeedScale(float3 direction)
        {
            if (_geothermal == null) return 1f;
            float scale = 1f;
            IReadOnlyList<GeothermalFeature> features = _geothermal.Features;
            for (int i = 0; i < features.Count; i++)
            {
                GeothermalFeature f = features[i];
                if (f.Kind != GeothermalKind.AshPlain && f.Kind != GeothermalKind.MudVolcano) continue;
                if (!GeothermalRules.Contains(f, direction, _planet.Radius)) continue;
                if (f.Kind == GeothermalKind.AshPlain) scale = math.min(scale, GeothermalRules.AshMoveSpeedScale);
                else if (f.Kind == GeothermalKind.MudVolcano) scale = math.min(scale, GeothermalRules.MudMoveSpeedScale);
            }

            return scale;
        }

        private void StepGeothermal(long previousMs, long nowMs, float3 playerPosition)
        {
            _geothermalBlasts.Clear();
            if (_geothermal == null || _geothermal.Features.Count == 0) return;

            IReadOnlyList<GeothermalFeature> features = _geothermal.Features;

            // 1. Periodic eruption triggers (MudVolcano & Geyser): fires once per cycle when entering Erupting.
            for (int i = 0; i < features.Count; i++)
            {
                GeothermalFeature f = features[i];
                if (f.Kind != GeothermalKind.MudVolcano && f.Kind != GeothermalKind.Geyser) continue;
                GeothermalPhase phase = GeothermalRules.PhaseAt(f, nowMs, out long cycle);
                if (phase == GeothermalPhase.Erupting && _geothermalLastEruptCycle[i] != cycle)
                {
                    _geothermalLastEruptCycle[i] = cycle;
                    if (f.Kind == GeothermalKind.MudVolcano) ResolveMudVolcanoEruption(f, nowMs);
                    else ResolveGeyserEruption(f, nowMs);
                }
            }

            // 2. Fixed 1-second continuous effects (LavaFlow, SulfurVent, HotSpring, GasVent fire/lava contact).
            long firstStep = previousMs < 0 ? 1 : previousMs / GeothermalRules.TickStepMs + 1;
            long lastStep = nowMs / GeothermalRules.TickStepMs;
            for (long step = firstStep; step <= lastStep; step++)
            {
                if (step <= _lastGeothermalStep) continue;
                _lastGeothermalStep = step;
                StepGeothermalSecond(nowMs);
            }
        }

        private void StepGeothermalSecond(long nowMs)
        {
            IReadOnlyList<GeothermalFeature> features = _geothermal.Features;
            float3 playerDir = _planet.ToDirection(_playerCenter);
            bool playerEligible = _player != null && !_player.IsDowned && !IsInSafeSettlement(_playerCenter, PlayerBodyRadiusM);
            int selectedId = SelectedPlayerUnitId();
            bool inCombat = AnyActiveEngaged() || _activeTrainer >= 0 || HasActiveConfrontation;

            for (int i = 0; i < features.Count; i++)
            {
                GeothermalFeature f = features[i];
                switch (f.Kind)
                {
                    case GeothermalKind.LavaFlow:
                        StepLavaFlow(f, playerDir, playerEligible, selectedId, nowMs);
                        break;
                    case GeothermalKind.SulfurVent:
                        StepSulfurVent(f, playerDir, playerEligible, nowMs);
                        break;
                    case GeothermalKind.HotSpring:
                        if (!inCombat) StepHotSpring(f, playerDir, playerEligible, nowMs);
                        break;
                    case GeothermalKind.GasVent:
                        CheckGasVentPassiveIgnition(f, nowMs);
                        break;
                }
            }
        }

        private void StepLavaFlow(in GeothermalFeature f, float3 playerDir, bool playerEligible, int selectedId, long nowMs)
        {
            bool playerInLava = playerEligible && !_geothermalImmuneVolcano &&
                GeothermalRules.Contains(f, playerDir, _planet.Radius);
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (!u.IsActive || IsInSafeSettlement(u.Position, u.CollisionRadiusM)) continue;
                if (u.Side == EncounterSide.Player && _geothermalImmuneVolcano) continue;
                if (!GeothermalRules.Contains(f, _planet.ToDirection(u.Position), _planet.Radius)) continue;
                if (playerInLava && u.Id == selectedId) continue;

                int dealt = u.Combatant.ReceiveEnvironmentDamage(Element.Fire, GeothermalRules.LavaDamagePermillePerS, nowMs);
                ScorchEvents(u, dealt, nowMs);
            }

            if (playerInLava)
            {
                ScorchPlayer(GeothermalRules.LavaDamagePermillePerS, nowMs);
            }

            // Contact ignites flammables on the lava strip.
            if (_objectIndex != null && _objects != null)
            {
                float3 mid = _planet.ToWorld(f.Center, _surface.GroundAltitude(f.Center));
                _fireBuffer.Clear();
                _objectIndex.Query(mid, f.LengthM * 0.5f + f.RadiusM, _fireBuffer);
                for (int k = 0; k < _fireBuffer.Count; k++)
                {
                    DestructibleCandidate c = _fireBuffer[k];
                    if (_objects.IsDestroyed(c.Id) || c.Composition.Dominant.Flammable == Flammability.None) continue;
                    if (!GeothermalRules.Contains(f, _planet.ToDirection(c.Center), _planet.Radius)) continue;
                    int idx = _objects.IndexOf(c.Id);
                    if (idx < 0) idx = _objects.Register(c.Id, c.Composition, c.VolumeL, c.Center);
                    IgniteSlot(idx, nowMs);
                }
            }
        }

        private void ResolveMudVolcanoEruption(in GeothermalFeature f, long nowMs)
        {
            float3 playerDir = _planet.ToDirection(_playerCenter);
            bool playerHit = _player != null && !_player.IsDowned && !IsInSafeSettlement(_playerCenter, PlayerBodyRadiusM) &&
                GeothermalRules.Contains(f, playerDir, _planet.Radius, PlayerBodyRadiusM);
            int selectedId = SelectedPlayerUnitId();

            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (!u.IsActive || IsInSafeSettlement(u.Position, u.CollisionRadiusM)) continue;
                if (!GeothermalRules.Contains(f, _planet.ToDirection(u.Position), _planet.Radius, u.BodyRadiusM)) continue;

                int earthResist = u.Combatant.EffectiveResistPercent(Element.Earth, nowMs);
                AilmentActionResult ar = u.Combatant.Ailments.ApplyBuildup(Ailment.Weighted, GeothermalRules.MudWeightedBuildup,
                    earthResist, 0, false, false, 1000, 300, 100, DamageModel.NeutralStat, LevelCurve.PpmOne,
                    u.Combatant.MaxHp, nowMs);
                EmitAilmentEvents(NoSource, u, ar, nowMs);

                if (playerHit && u.Id == selectedId) continue;
                int dealt = u.Combatant.ReceiveEnvironmentDamage(Element.Earth, GeothermalRules.MudEruptDamagePermille, nowMs);
                _events.Add(new EncounterEvent(EncounterEventKind.Quaked, NoSource, u.Id, 0, dealt));
                if (u.Combatant.IsFainted)
                {
                    _events.Add(new EncounterEvent(EncounterEventKind.Faint, NoSource, u.Id, 0, 0));
                    if (u.Side == EncounterSide.Player) OnPlayerSideUnitFainted(nowMs);
                }
            }

            if (playerHit)
            {
                int amount = (int)(((long)PlayerDamageBasisMaxHp() * GeothermalRules.MudEruptDamagePermille + 500) / 1000);
                int dealt = _player.ApplyDamage(math.max(1, amount), nowMs);
                _events.Add(new EncounterEvent(EncounterEventKind.Quaked, NoSource, PlayerCharacterId, 0, dealt));
                if (_player.IsDowned) _events.Add(new EncounterEvent(EncounterEventKind.PlayerDowned, NoSource, PlayerCharacterId, 0, 0));
            }
        }

        private void ResolveGeyserEruption(in GeothermalFeature f, long nowMs)
        {
            float3 playerDir = _planet.ToDirection(_playerCenter);
            bool playerHit = _player != null && !_player.IsDowned && !IsInSafeSettlement(_playerCenter, PlayerBodyRadiusM) &&
                GeothermalRules.Contains(f, playerDir, _planet.Radius, PlayerBodyRadiusM);
            int selectedId = SelectedPlayerUnitId();

            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (!u.IsActive || IsInSafeSettlement(u.Position, u.CollisionRadiusM)) continue;
                float3 dir = _planet.ToDirection(u.Position);
                if (!GeothermalRules.Contains(f, dir, _planet.Radius, u.BodyRadiusM)) continue;

                // Push non-boss creatures outward from the vent.
                if (!u.IsBoss)
                {
                    float3 away = AwayFromPoint(f.Center, dir);
                    float step = (f.RadiusM + 1.5f) / _planet.Radius;
                    PlaceIfAllowed(u, math.normalize(dir * math.cos(step) + away * math.sin(step)));
                }

                if (playerHit && u.Id == selectedId) continue;

                // Fire/Water damage: use whichever resistance is higher (planet-world.md#火山地熱).
                int fireResist = u.Combatant.EffectiveResistPercent(Element.Fire, nowMs);
                int waterResist = u.Combatant.EffectiveResistPercent(Element.Water, nowMs);
                Element elem = fireResist >= waterResist ? Element.Fire : Element.Water;
                int dealt = u.Combatant.ReceiveEnvironmentDamage(elem, GeothermalRules.GeyserDamagePermille, nowMs);
                _events.Add(new EncounterEvent(EncounterEventKind.Quaked, NoSource, u.Id, 0, dealt));
                if (u.Combatant.IsFainted)
                {
                    _events.Add(new EncounterEvent(EncounterEventKind.Faint, NoSource, u.Id, 0, 0));
                    if (u.Side == EncounterSide.Player) OnPlayerSideUnitFainted(nowMs);
                }
            }

            if (playerHit)
            {
                int amount = (int)(((long)PlayerDamageBasisMaxHp() * GeothermalRules.GeyserDamagePermille + 500) / 1000);
                int dealt = _player.ApplyDamage(math.max(1, amount), nowMs);
                _playerLaunch = AwayFromPoint(f.Center, playerDir);
                _playerLaunchUpMps = GeothermalRules.GeyserLaunchUpMps;
                _playerLaunchSideMps = GeothermalRules.GeyserLaunchSideMps;
                _events.Add(new EncounterEvent(EncounterEventKind.Quaked, NoSource, PlayerCharacterId, 0, dealt));
                if (_player.IsDowned) _events.Add(new EncounterEvent(EncounterEventKind.PlayerDowned, NoSource, PlayerCharacterId, 0, 0));
            }
        }

        private void StepSulfurVent(in GeothermalFeature f, float3 playerDir, bool playerEligible, long nowMs)
        {
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (!u.IsActive || IsInSafeSettlement(u.Position, u.CollisionRadiusM)) continue;
                if (u.Side == EncounterSide.Player && _geothermalImmuneVolcano) continue;
                if (!GeothermalRules.Contains(f, _planet.ToDirection(u.Position), _planet.Radius)) continue;

                int woodResist = u.Combatant.EffectiveResistPercent(Element.Wood, nowMs);
                AilmentActionResult toxin = u.Combatant.Ailments.ApplyBuildup(Ailment.Toxin, GeothermalRules.SulfurToxinBuildupPerS,
                    woodResist, 0, false, false, 1000, 300, 100, DamageModel.NeutralStat, LevelCurve.PpmOne,
                    u.Combatant.MaxHp, nowMs);
                EmitAilmentEvents(NoSource, u, toxin, nowMs);

                int metalResist = u.Combatant.EffectiveResistPercent(Element.Metal, nowMs);
                AilmentActionResult sunder = u.Combatant.Ailments.ApplyBuildup(Ailment.Sunder, GeothermalRules.SulfurSunderBuildupPerS,
                    metalResist, 0, false, false, 1000, 300, 100, DamageModel.NeutralStat, LevelCurve.PpmOne,
                    u.Combatant.MaxHp, nowMs);
                EmitAilmentEvents(NoSource, u, sunder, nowMs);
            }
        }

        private void StepHotSpring(in GeothermalFeature f, float3 playerDir, bool playerEligible, long nowMs)
        {
            bool playerInSpring = playerEligible && GeothermalRules.Contains(f, playerDir, _planet.Radius);
            int selectedId = SelectedPlayerUnitId();

            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (!u.IsActive || u.Side != EncounterSide.Player) continue;
                if (!GeothermalRules.Contains(f, _planet.ToDirection(u.Position), _planet.Radius)) continue;

                u.Combatant.Ailments.Clear(Ailment.Frostbite);
                if (playerInSpring && u.Id == selectedId && _player != null && _player.IsHpPooled) continue;
                u.Combatant.HealByPercent(GeothermalRules.HotSpringHealPermillePerS / 10, nowMs);
            }

            if (playerInSpring && _player != null && _player.Hp < _player.MaxHp)
            {
                int heal = (int)(((long)_player.MaxHp * GeothermalRules.HotSpringHealPermillePerS + 500) / 1000);
                if (heal > 0) _player.Heal(math.max(1, heal), nowMs);
            }
        }

        private void CheckGasVentPassiveIgnition(in GeothermalFeature f, long nowMs)
        {
            if (nowMs < _gasVentReadyAtMs[f.Id]) return;

            // Check burning destructibles within vent radius.
            if (_objectIndex != null && _objects != null)
            {
                float3 pos = _planet.ToWorld(f.Center, _surface.GroundAltitude(f.Center));
                _fireBuffer.Clear();
                _objectIndex.Query(pos, f.RadiusM + 1f, _fireBuffer);
                for (int k = 0; k < _fireBuffer.Count; k++)
                {
                    int idx = _objects.IndexOf(_fireBuffer[k].Id);
                    if (idx >= 0 && _objects.IsBurning(idx))
                    {
                        DetonateGasVent(f, nowMs);
                        return;
                    }
                }
            }

            // Check active quake lava touching the gas vent.
            for (int q = 0; q < _quakes.Count; q++)
            {
                Quake quake = _quakes[q];
                if (nowMs < quake.CrackMs || nowMs >= quake.CoolEndMs) continue;
                if (NearestCrack(quake, f.Center, QuakeSchedule.LavaHalfWidthM + f.RadiusM, out _))
                {
                    DetonateGasVent(f, nowMs);
                    return;
                }
            }
        }

        private void TryDetonateGasVentsFromMove(in CastContext ctx, in HitVolume volume, float3 anchor, float3 forward, long nowMs)
        {
            if (_geothermal == null || ctx.Move.Element != Element.Fire) return;
            IReadOnlyList<GeothermalFeature> features = _geothermal.Features;
            for (int i = 0; i < features.Count; i++)
            {
                GeothermalFeature f = features[i];
                if (f.Kind != GeothermalKind.GasVent || nowMs < _gasVentReadyAtMs[f.Id]) continue;
                float3 ventPos = _planet.ToWorld(f.Center, _surface.GroundAltitude(f.Center));
                if (MoveGeometry.Overlaps(volume, _planet, anchor, forward, ventPos, f.RadiusM))
                {
                    DetonateGasVent(f, nowMs);
                }
            }
        }

        private void TryDetonateGasVentsAtPoint(float3 direction, float radiusM, long nowMs)
        {
            if (_geothermal == null) return;
            IReadOnlyList<GeothermalFeature> features = _geothermal.Features;
            for (int i = 0; i < features.Count; i++)
            {
                GeothermalFeature f = features[i];
                if (f.Kind != GeothermalKind.GasVent || nowMs < _gasVentReadyAtMs[f.Id]) continue;
                if (GeothermalRules.Contains(f, direction, _planet.Radius, radiusM))
                {
                    DetonateGasVent(f, nowMs);
                }
            }
        }

        private void DetonateGasVent(in GeothermalFeature f, long nowMs)
        {
            _gasVentReadyAtMs[f.Id] = nowMs + GeothermalRules.GasRechargeMs;
            float blastR = GeothermalRules.GasBlastRadiusM;
            _geothermalBlasts.Add(new GeothermalBlast(f.Id, f.Center, blastR, nowMs));

            float3 playerDir = _planet.ToDirection(_playerCenter);
            bool playerHit = _player != null && !_player.IsDowned && !IsInSafeSettlement(_playerCenter, PlayerBodyRadiusM) &&
                GeothermalRules.DistanceM(f, playerDir, _planet.Radius) <= blastR + PlayerBodyRadiusM;
            int selectedId = SelectedPlayerUnitId();

            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (!u.IsActive || IsInSafeSettlement(u.Position, u.CollisionRadiusM)) continue;
                float3 dir = _planet.ToDirection(u.Position);
                if (GeothermalRules.DistanceM(f, dir, _planet.Radius) > blastR + u.BodyRadiusM) continue;

                if (!u.IsBoss)
                {
                    float3 away = AwayFromPoint(f.Center, dir);
                    float step = (blastR * 0.5f) / _planet.Radius;
                    PlaceIfAllowed(u, math.normalize(dir * math.cos(step) + away * math.sin(step)));
                }

                if (playerHit && u.Id == selectedId) continue;
                int dealt = u.Combatant.ReceiveEnvironmentDamage(Element.Fire, GeothermalRules.GasBlastDamagePermille, nowMs);
                ScorchEvents(u, dealt, nowMs);
            }

            if (playerHit)
            {
                ScorchPlayer(GeothermalRules.GasBlastDamagePermille, nowMs);
                _playerLaunch = AwayFromPoint(f.Center, playerDir);
                _playerLaunchUpMps = 4.5f;
                _playerLaunchSideMps = 5f;
            }

            // Ignite nearby flammables within 6 m blast radius.
            if (_objectIndex != null && _objects != null)
            {
                float3 center = _planet.ToWorld(f.Center, _surface.GroundAltitude(f.Center));
                _fireBuffer.Clear();
                _objectIndex.Query(center, blastR, _fireBuffer);
                for (int k = 0; k < _fireBuffer.Count; k++)
                {
                    DestructibleCandidate c = _fireBuffer[k];
                    if (_objects.IsDestroyed(c.Id) || c.Composition.Dominant.Flammable == Flammability.None) continue;
                    int idx = _objects.IndexOf(c.Id);
                    if (idx < 0) idx = _objects.Register(c.Id, c.Composition, c.VolumeL, c.Center);
                    IgniteSlot(idx, nowMs);
                }
            }
        }

        private static float3 AwayFromPoint(float3 fromDir, float3 targetDir)
        {
            float3 diff = targetDir - fromDir;
            float3 tangent = diff - targetDir * math.dot(diff, targetDir);
            if (math.lengthsq(tangent) > 1e-8f) return math.normalize(tangent);
            return PlanetFrame.FromUp(targetDir).East;
        }
    }
}
