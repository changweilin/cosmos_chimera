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
        private Func<float3, long, WeatherState> _weatherStateAt;
        private Func<float3, long, float3> _sunDirAt;
        private Action<float3, long, List<WindVortex>> _vorticesAt;
        private Func<float3, long, bool> _isNightAt;
        private readonly List<WindVortex> _weatherVortexScratch = new List<WindVortex>(8);
        private long _lastWeatherStep = -1;
        private long _lastSolarFlarePeriod = -1;
        private long _lastPlayerTornadoLaunchMs = -10_000;
        private float3 _pendingTornadoTangentVel;
        private float _pendingTornadoUpSpeed;
        private AdvancedTerrainHazardSpec? _activeTerrainHazard;
        private long _terrainGraceUntilMs;

        /// <summary>Protects the party from direct terrain hits while control returns after a gate transition.</summary>
        /// <remarks>Pre: nowMs nonnegative. Post: protection lasts at least the default door grace.
        /// Side effects: extends this encounter's terrain grace deadline.</remarks>
        public void BeginTerrainDoorGrace(long nowMs)
        {
            Contract.Requires(nowMs >= 0, "nowMs must be nonnegative");
            _terrainGraceUntilMs = Math.Max(_terrainGraceUntilMs, HazardCycleReachabilityRules.ComputeGraceUntilMs(
                nowMs, ActorInteractionState.DoorTransition, DoorTransitionGracePolicy.Default));
        }

        /// <summary>True while a SolarFlare exotic flash pulse (0.5 s every 20 s) is active for presentation glare.</summary>
        /// <remarks>Pre: none. Post: boolean. Side effects: none.</remarks>
        public bool IsSolarFlareFlashing { get; private set; }

        /// <summary>Sets or clears the active soft environmental hazard for an un-immunized advanced terrain.</summary>
        /// <remarks>
        /// REQ: docs/design/planet-world.md#進階地形軟性環境危害.
        /// Pre: when non-null, hazard.TickIntervalSec &gt;= 1.
        /// Post: subsequent 1-second weather ticks apply or omit the terrain hazard accordingly.
        /// Side effects: updates internal terrain hazard state.
        /// </remarks>
        public void SetActiveAdvancedTerrainHazard(AdvancedTerrainHazardSpec? hazard)
        {
            Contract.Requires(!hazard.HasValue || hazard.Value.TickIntervalSec >= 1, "hazard TickIntervalSec must be >= 1");
            _activeTerrainHazard = hazard;
        }

        /// <summary>
        /// Attaches optional rich weather-state, solar direction, vortex list, and night-phase providers for
        /// deterministic environmental hazards and exotic anomaly effects.
        /// REQ: docs/design/weather.md#屬性, docs/design/elemental-interactions.md#2.
        /// </summary>
        /// <remarks>
        /// Pre: stateAt may be null (clears providers); all supplied delegates must be deterministic.
        /// Post: subsequent ticks evaluate water/rain/snow exposure and exotic anomaly hazards.
        /// Side effects: stores delegate references.
        /// </remarks>
        public void SetWeatherInteractionContext(
            Func<float3, long, WeatherState> stateAt,
            Func<float3, long, float3> sunDirAt = null,
            Action<float3, long, List<WindVortex>> vorticesAt = null,
            Func<float3, long, bool> isNightAt = null)
        {
            _weatherStateAt = stateAt;
            _sunDirAt = sunDirAt;
            _vorticesAt = vorticesAt;
            _isNightAt = isNightAt;
        }

        /// <summary>Consumes a pending tornado launch impulse queued for the player character.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns true once when a tornado core launched the player, clearing the pending launch.
        /// Side effects: clears internal pending tornado launch state.
        /// </remarks>
        public bool ConsumePlayerTornadoLaunch(out float3 tangentVel, out float upSpeed)
        {
            if (_pendingTornadoUpSpeed > 0f)
            {
                tangentVel = _pendingTornadoTangentVel;
                upSpeed = _pendingTornadoUpSpeed;
                _pendingTornadoTangentVel = float3.zero;
                _pendingTornadoUpSpeed = 0f;
                return true;
            }

            tangentVel = float3.zero;
            upSpeed = 0f;
            return false;
        }

        private bool IsNightAtDirection(float3 direction, long nowMs) =>
            _isNightAt != null && _isNightAt(direction, nowMs);

        private bool IsStormWeatherAt(float3 direction, long nowMs)
        {
            WeatherProfile p = WeatherAt(direction, nowMs);
            if (p.Kind == WeatherKind.Thunderstorm || p.Kind == WeatherKind.IonStorm || p.Exotic == WeatherKind.IonStorm)
            {
                return true;
            }

            if (_weatherStateAt != null)
            {
                WeatherState s = _weatherStateAt(direction, nowMs);
                return s.ThunderPermille >= 400 || s.Exotic == WeatherKind.IonStorm;
            }

            return false;
        }

        private bool IsRainAt(float3 direction, long nowMs)
        {
            WeatherProfile p = WeatherAt(direction, nowMs);
            if (p.Kind == WeatherKind.Rain || p.Kind == WeatherKind.Thunderstorm)
            {
                return true;
            }

            return _weatherStateAt != null && _weatherStateAt(direction, nowMs).RainPermille >= 400;
        }

        private bool IsSaltSprayAt(float3 direction, long nowMs)
        {
            WeatherProfile p = WeatherAt(direction, nowMs);
            if (p.Kind == WeatherKind.SaltSpray || p.Exotic == WeatherKind.SaltSpray)
            {
                return true;
            }

            return _weatherStateAt != null && _weatherStateAt(direction, nowMs).Exotic == WeatherKind.SaltSpray;
        }

        private static bool IsMiasmaWeather(in WeatherProfile p) =>
            p.Kind == WeatherKind.Miasma || p.Exotic == WeatherKind.Miasma;

        private static Element MainElementOf(CreatureDef def)
        {
            if (def == null || def.Mastery == null || def.Mastery.Count == 0)
            {
                return Element.Wood;
            }

            ElementValue best = def.Mastery[0];
            for (int i = 1; i < def.Mastery.Count; i++)
            {
                if (def.Mastery[i].Value > best.Value)
                {
                    best = def.Mastery[i];
                }
            }

            return best.Element;
        }

        private bool IsUnitElement(EncounterUnit u, Element element) =>
            u != null && u.Def != null && MainElementOf(u.Def) == element;

        private bool IsSelectedPlayerElement(Element element)
        {
            int sel = SelectedPlayerUnitId();
            return sel >= 0 && sel < _units.Count && IsUnitElement(_units[sel], element);
        }

        private void StepWeatherInteractions(long previousMs, long nowMs, float3 playerPosition)
        {
            float3 playerDir = Up(playerPosition);
            WeatherProfile playerWeather = WeatherAt(playerDir, nowMs);
            bool hasSolarFlare = playerWeather.Kind == WeatherKind.SolarFlare || playerWeather.Exotic == WeatherKind.SolarFlare ||
                (_weatherStateAt != null && _weatherStateAt(playerDir, nowMs).Exotic == WeatherKind.SolarFlare);
            IsSolarFlareFlashing = hasSolarFlare && (nowMs % 20000L) < 500L;

            if (hasSolarFlare)
            {
                long period = nowMs / 20000L;
                if (period != _lastSolarFlarePeriod && (nowMs % 20000L) < 500L)
                {
                    _lastSolarFlarePeriod = period;
                    TriggerSolarFlareDazzle(playerDir, nowMs);
                }
            }

            if (_spaceRoom < 0 || (_cabin && _cabins[_spaceRoom].GetSnapshot().AllowsTornado))
                StepTornadoVortices(playerPosition, playerDir, nowMs);

            long firstStep = previousMs < 0 ? 1 : previousMs / 1000L + 1;
            long lastStep = nowMs / 1000L;
            if (lastStep < firstStep)
            {
                return;
            }

            for (long step = firstStep; step <= lastStep; step++)
            {
                if (step <= _lastWeatherStep)
                {
                    continue;
                }

                _lastWeatherStep = step;
                StepWeatherSecond(step, playerPosition, nowMs);
            }
        }

        private void TriggerSolarFlareDazzle(float3 playerDir, long nowMs)
        {
            if (_sunDirAt == null)
            {
                return;
            }

            float3 sunDir = _sunDirAt(playerDir, nowMs);
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (!u.IsActive || IsInSafeSettlement(u.Position, u.CollisionRadiusM))
                {
                    continue;
                }

                if (math.lengthsq(u.Forward) > 1e-6f && math.dot(math.normalize(u.Forward), sunDir) > 0.5f)
                {
                    int resist = u.Combatant.EffectiveResistPercent(Element.Light, nowMs);
                    AilmentActionResult ar = u.Combatant.Ailments.ApplyBuildup(Ailment.Dazzle, 100, resist, 0,
                        false, false, 1000, 300, 100, DamageModel.NeutralStat, LevelCurve.PpmOne,
                        u.Combatant.MaxHp, nowMs);
                    EmitAilmentEvents(NoSource, u, ar, nowMs);
                    _events.Add(new EncounterEvent(EncounterEventKind.WeatherHazard, NoSource, u.Id,
                        (int)WeatherKind.SolarFlare, 0));
                }
            }
        }

        private void StepTornadoVortices(float3 playerPosition, float3 playerDir, long nowMs)
        {
            if (_vorticesAt == null)
            {
                return;
            }

            _weatherVortexScratch.Clear();
            _vorticesAt(playerDir, nowMs, _weatherVortexScratch);
            for (int vIdx = 0; vIdx < _weatherVortexScratch.Count; vIdx++)
            {
                WindVortex v = _weatherVortexScratch[vIdx];
                if (v.Kind != VortexKind.Tornado || v.PeakPermille < 100)
                {
                    continue;
                }

                // Register tornado outer ring as a glideable updraft zone.
                float updraftRadiusM = math.max(6.0f, v.OuterM * 0.7f);
                _chemistry.RefreshUpdraft(-900_000L - vIdx, v.Center, updraftRadiusM, nowMs + 250);

                // Core 6 m sucks/displaces active units & applies Turbulent buildup.
                const float coreRadiusM = 6.0f;
                for (int i = 0; i < _units.Count; i++)
                {
                    EncounterUnit u = _units[i];
                    if (!u.IsActive || IsInSafeSettlement(u.Position, u.CollisionRadiusM))
                    {
                        continue;
                    }

                    float dist = ArcM(Up(u.Position), v.Center, _planet.Radius);
                    if (dist <= coreRadiusM + u.BodyRadiusM)
                    {
                        int resist = u.Combatant.EffectiveResistPercent(Element.Wind, nowMs);
                        AilmentActionResult ar = u.Combatant.Ailments.ApplyBuildup(Ailment.Turbulent, 25, resist, 0,
                            false, false, 1000, 1000, 100, DamageModel.NeutralStat, LevelCurve.PpmOne,
                            u.Combatant.MaxHp, nowMs);
                        EmitAilmentEvents(NoSource, u, ar, nowMs);

                        float3 uUp = Up(u.Position);
                        float3 vortexWorld = _planet.ToWorld(v.Center, _surface.GroundAltitude(v.Center));
                        float3 pull = Tangent(uUp, vortexWorld - u.Position, PlanetFrame.FromUp(uUp).North);
                        float3 swirl = math.cross(uUp, pull) * v.Spin;
                        float3 moveDir = math.normalize(pull * 0.5f + swirl * 0.85f + 1e-4f);
                        float stepRad = 0.25f / _planet.Radius;
                        PlaceIfAllowed(u, math.normalize(uUp * math.cos(stepRad) + moveDir * math.sin(stepRad)));
                    }
                }

                // Launch player into air if caught inside the 6 m funnel core.
                if (_player != null && !_player.IsDowned && !IsInSafeSettlement(playerPosition, PlayerBodyRadiusM) &&
                    nowMs - _lastPlayerTornadoLaunchMs >= 1500)
                {
                    float pDist = ArcM(playerDir, v.Center, _planet.Radius);
                    if (pDist <= coreRadiusM)
                    {
                        _lastPlayerTornadoLaunchMs = nowMs;
                        float3 outward = Tangent(playerDir, playerDir - v.Center, PlanetFrame.FromUp(playerDir).North);
                        float3 swirl = math.cross(playerDir, outward) * v.Spin;
                        _pendingTornadoTangentVel = math.normalize(outward * 0.45f + swirl * 0.9f + 1e-4f) * 5.0f;
                        _pendingTornadoUpSpeed = 10.0f;
                        _events.Add(new EncounterEvent(EncounterEventKind.WeatherHazard, NoSource, PlayerCharacterId,
                            (int)WeatherKind.Tornado, 0));
                    }
                }
            }
        }

        private void StepWeatherSecond(long step, float3 playerPosition, long nowMs)
        {
            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (!u.IsActive || IsInSafeSettlement(u.Position, u.CollisionRadiusM))
                {
                    continue;
                }

                float3 uDir = Up(u.Position);
                WeatherProfile wp = WeatherAt(uDir, nowMs);
                WeatherState ws = _weatherStateAt != null ? _weatherStateAt(uDir, nowMs) : default;
                int rainPermille = _weatherStateAt != null ? ws.RainPermille
                    : (wp.Kind == WeatherKind.Rain || wp.Kind == WeatherKind.Thunderstorm ? 700 : 0);
                int snowPermille = _weatherStateAt != null ? ws.SnowPermille
                    : (wp.Kind == WeatherKind.Blizzard ? 700 : 0);
                WeatherKind exotic = wp.Exotic != WeatherKind.Clear ? wp.Exotic
                    : (_weatherStateAt != null ? ws.Exotic : WeatherKind.Clear);

                bool inWater = _surface.IsSea(uDir) && !_chemistry.IsOnIceBridge(_planet, uDir, nowMs);
                bool onPuddle = _chemistry.IsOnPuddle(_planet, uDir, nowMs);
                if (inWater || onPuddle)
                {
                    if (u.Combatant.Ailments.IsActive(Ailment.Burn, nowMs))
                    {
                        // Water extinguishes Burn and emits steam.
                        AilmentActionResult ext = u.Combatant.Ailments.OnElementalHit(Element.Water,
                            u.Combatant.EffectiveResistPercent(Element.Water, nowMs), u.Combatant.MaxHp,
                            100, DamageModel.NeutralStat, LevelCurve.PpmOne, nowMs);
                        if (ext.Reaction == AilmentReactionKind.SteamExtinguish)
                        {
                            RegisterSteamCloud(u.Position, nowMs);
                            EmitAilmentEvents(NoSource, u, ext, nowMs);
                        }
                    }

                    int resist = u.Combatant.EffectiveResistPercent(Element.Water, nowMs);
                    AilmentActionResult ar = u.Combatant.Ailments.ApplyBuildup(Ailment.Soaked, 25, resist, 0,
                        false, false, 1000, 1000, 100, DamageModel.NeutralStat, LevelCurve.PpmOne,
                        u.Combatant.MaxHp, nowMs);
                    EmitAilmentEvents(NoSource, u, ar, nowMs);
                }
                else if (rainPermille >= 400)
                {
                    int resist = u.Combatant.EffectiveResistPercent(Element.Water, nowMs);
                    AilmentActionResult ar = u.Combatant.Ailments.ApplyBuildup(Ailment.Soaked, 12, resist, 0,
                        false, false, 1000, 1000, 100, DamageModel.NeutralStat, LevelCurve.PpmOne,
                        u.Combatant.MaxHp, nowMs);
                    EmitAilmentEvents(NoSource, u, ar, nowMs);
                }

                if (snowPermille >= 600)
                {
                    int resist = u.Combatant.EffectiveResistPercent(Element.Ice, nowMs);
                    AilmentActionResult ar = u.Combatant.Ailments.ApplyBuildup(Ailment.Frostbite, 8, resist, 0,
                        false, false, 1000, 1000, 100, DamageModel.NeutralStat, LevelCurve.PpmOne,
                        u.Combatant.MaxHp, nowMs);
                    EmitAilmentEvents(NoSource, u, ar, nowMs);
                }

                // RadDust: every 3 s deals 1% MaxHP Metal damage to non-Metal units (halved in rain).
                if (exotic == WeatherKind.RadDust && step % 3 == 0 && !IsUnitElement(u, Element.Metal))
                {
                    int permille = rainPermille > 0 ? 5 : 10;
                    int dealt = u.Combatant.ReceiveEnvironmentDamage(Element.Metal, permille, nowMs);
                    _events.Add(new EncounterEvent(EncounterEventKind.WeatherHazard, NoSource, u.Id,
                        (int)WeatherKind.RadDust, dealt));
                    if (u.Combatant.IsFainted)
                    {
                        _events.Add(new EncounterEvent(EncounterEventKind.Faint, NoSource, u.Id, 0, 0));
                        if (u.Side == EncounterSide.Player)
                        {
                            OnPlayerSideUnitFainted(nowMs);
                        }
                        continue;
                    }
                }

                // Miasma: every 5 s applies +35 Toxin buildup to non-Shadow units.
                if (exotic == WeatherKind.Miasma && step % 5 == 0 && !IsUnitElement(u, Element.Shadow))
                {
                    int resist = u.Combatant.EffectiveResistPercent(Element.Wood, nowMs);
                    AilmentActionResult ar = u.Combatant.Ailments.ApplyBuildup(Ailment.Toxin, 35, resist, 0,
                        false, false, 1000, 1000, 100, DamageModel.NeutralStat, LevelCurve.PpmOne,
                        u.Combatant.MaxHp, nowMs);
                    EmitAilmentEvents(NoSource, u, ar, nowMs);
                    _events.Add(new EncounterEvent(EncounterEventKind.WeatherHazard, NoSource, u.Id,
                        (int)WeatherKind.Miasma, 0));
                }
            }

            // Player-only RadDust check when player character is targetable independently (non-master mode).
            if (!_playerMasterMode && _player != null && !_player.IsDowned &&
                !IsInSafeSettlement(playerPosition, PlayerBodyRadiusM))
            {
                float3 pDir = Up(playerPosition);
                WeatherProfile pWp = WeatherAt(pDir, nowMs);
                WeatherState pWs = _weatherStateAt != null ? _weatherStateAt(pDir, nowMs) : default;
                int pRain = _weatherStateAt != null ? pWs.RainPermille : (pWp.Kind == WeatherKind.Rain ? 700 : 0);
                WeatherKind pExotic = pWp.Exotic != WeatherKind.Clear ? pWp.Exotic
                    : (_weatherStateAt != null ? pWs.Exotic : WeatherKind.Clear);
                if (pExotic == WeatherKind.RadDust && step % 3 == 0 && !IsSelectedPlayerElement(Element.Metal))
                {
                    int permille = pRain > 0 ? 5 : 10;
                    int amount = (int)(((long)PlayerDamageBasisMaxHp() * permille + 500) / 1000);
                    int dealt = _player.ApplyDamage(math.max(1, amount), nowMs);
                    _events.Add(new EncounterEvent(EncounterEventKind.WeatherHazard, NoSource, PlayerCharacterId,
                        (int)WeatherKind.RadDust, dealt));
                    if (_player.IsDowned)
                    {
                        _events.Add(new EncounterEvent(EncounterEventKind.PlayerDowned, NoSource, PlayerCharacterId, 0, 0));
                    }
                }
            }

            StepAdvancedTerrainHazardSecond(step, playerPosition, nowMs);
        }

        private void StepAdvancedTerrainHazardSecond(long step, float3 playerPosition, long nowMs)
        {
            if (!_activeTerrainHazard.HasValue)
            {
                return;
            }

            AdvancedTerrainHazardSpec h = _activeTerrainHazard.Value;
            if (step % h.TickIntervalSec != 0)
            {
                return;
            }

            // Snapshot the shared HP owner before a faint can switch the selected unit mid-tick.
            int selected = SelectedPlayerUnitId();
            bool playerSharesExposure = selected >= 0 && _units[selected].IsActive &&
                !IsInSafeSettlement(_units[selected].Position, _units[selected].CollisionRadiusM);

            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (!u.IsActive || u.Side != EncounterSide.Player || IsInSafeSettlement(u.Position, u.CollisionRadiusM))
                {
                    continue;
                }

                int resist = u.Combatant.EffectiveResistPercent(h.Element, nowMs);
                if (h.AilmentBuildupPerTick > 0)
                {
                    AilmentActionResult ar = u.Combatant.Ailments.ApplyBuildup(h.PrimaryAilment, h.AilmentBuildupPerTick, resist, 0,
                        false, false, 1000, 1000, 100, DamageModel.NeutralStat, LevelCurve.PpmOne,
                        u.Combatant.MaxHp, nowMs);
                    EmitAilmentEvents(NoSource, u, ar, nowMs);
                }

                if (h.HpDamagePermillePerTick > 0)
                {
                    int dealt = u.Combatant.ReceiveEnvironmentDamage(h.Element, h.HpDamagePermillePerTick, nowMs);
                    _events.Add(new EncounterEvent(EncounterEventKind.WeatherHazard, NoSource, u.Id,
                        (int)WeatherKind.Clear, dealt));
                    if (u.Combatant.IsFainted)
                    {
                        _events.Add(new EncounterEvent(EncounterEventKind.Faint, NoSource, u.Id, 0, 0));
                        OnPlayerSideUnitFainted(nowMs);
                    }
                }
            }

            if (!playerSharesExposure && !_playerMasterMode && _player != null && !_player.IsDowned &&
                h.HpDamagePermillePerTick > 0 && !IsInSafeSettlement(playerPosition, PlayerBodyRadiusM))
            {
                int amount = (int)(((long)PlayerDamageBasisMaxHp() * h.HpDamagePermillePerTick + 500) / 1000);
                int dealt = _player.ApplyDamage(math.max(1, amount), nowMs);
                _events.Add(new EncounterEvent(EncounterEventKind.WeatherHazard, NoSource, PlayerCharacterId,
                    (int)WeatherKind.Clear, dealt));
                if (_player.IsDowned)
                {
                    _events.Add(new EncounterEvent(EncounterEventKind.PlayerDowned, NoSource, PlayerCharacterId, 0, 0));
                }
            }
        }
    }
}
