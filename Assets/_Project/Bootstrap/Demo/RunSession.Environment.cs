using System;
using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.Player;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class RunSession
    {
        private static readonly int IceWeatherId = Shader.PropertyToID("_IceWeather");
        private static readonly int SceneryWeatherId = Shader.PropertyToID("_CosmiSceneryWeather");
        private static readonly int WeatherActiveId = Shader.PropertyToID("_CosmiWeatherActive");
        private static readonly int MazeExoticId = Shader.PropertyToID("_MazeExotic");
        private static readonly int SurfaceWeatherId = Shader.PropertyToID("_SurfaceWeather");
        private static readonly int DuneWeatherId = Shader.PropertyToID("_DuneWeather");
        private static readonly int SaltSprayId = Shader.PropertyToID("_SaltSpray");
        private static readonly int SolarFlareId = Shader.PropertyToID("_SolarFlare");
        private static readonly int IonStormId = Shader.PropertyToID("_IonStorm");
        private static readonly int RadDustId = Shader.PropertyToID("_RadDust");
        private static readonly int AirborneAshId = Shader.PropertyToID("_AirborneAsh");
        private static readonly int AshCoverId = Shader.PropertyToID("_AshCover");
        private static readonly int CoastalSaltCrustId = Shader.PropertyToID("_CosmiCoastalSaltCrust");

        private SurfaceFeatureLayout _surfaceFeatureLayout = SurfaceFeatureLayout.Empty;
        private LandformFeatureView _landformFeatureView;
        private float _landformFootingMoveScale = 1f;
        private CanyonFloodStage _canyonFloodStage = CanyonFloodStage.Dry;
        private float _riverFordDepthM;

        private void InitSurfaceFeatureView(in PlanetConfig config, Func<float3, float> groundAltitude, bool hasScenery)
        {
            if (!hasScenery || _surfaceFeatureLayout == null || _surfaceFeatureLayout.Features.Count == 0)
            {
                return;
            }

            _landformFeatureView = new LandformFeatureView(
                transform,
                _surfaceFeatureLayout,
                config,
                groundAltitude,
                PlanetLook.SeaLevelM,
                _sceneryShader,
                _toonShader,
                _setup.AssetOverrides,
                _setup.PlanetType?.Id);
        }

        private WeatherProfile WeatherAt(float3 direction, long nowMs) =>
            _setup.IsBeginnerQuest || IsInsideAnyInterior ? WeatherProfiles.For(WeatherKind.Clear) : _weather.ProfileAt(direction, nowMs);

        private WeatherState WeatherStateAt(float3 direction, long nowMs) =>
            _setup.IsBeginnerQuest || IsInsideAnyInterior ? default : _weather.StateAt(direction, nowMs);

        private float3 SunDirectionAt(float3 _, long nowMs) => SolarClock.SunDirection(nowMs);

        private long _cachedVortexMs = -1;
        private float3 _cachedVortexDir;

        private void VorticesAt(float3 direction, long nowMs, List<WindVortex> dst)
        {
            if (IsInsideAnyInterior || _weather == null) return;
            const float reachM = 32f;
            if (nowMs == _cachedVortexMs && math.distancesq(direction, _cachedVortexDir) < 1e-10f && reachM <= VortexViewReachM)
            {
                float invRadius = 1f / _rig.Config.Radius;
                for (int i = 0; i < _vortexScratch.Count; i++)
                {
                    WindVortex v = _vortexScratch[i];
                    float r = (reachM + v.OuterM) * invRadius;
                    if (math.distancesq(direction, v.Center) <= r * r)
                    {
                        dst.Add(v);
                    }
                }

                return;
            }

            _weather.VorticesAround(direction, nowMs, reachM, dst);
        }

        private bool IsNightAt(float3 direction, long nowMs) =>
            _weather != null && _weather.PhaseAt(direction, nowMs) == DayPhase.Night;

        private WeatherControlResult TryControlWeather(WeatherKind kind) =>
            ApplyLocalWeather(kind, _utilityModifiers.CanWeatherControl);

        private WeatherControlResult ApplyLocalWeather(WeatherKind kind, bool canControl)
        {
            float3 player = PlayerPosition();
            float3 direction = _rig.Config.ToDirection(player);
            int region = _weather.RegionAt(direction);
            bool native = _weather.CanSummon(direction, kind);
            if (canControl && !native) return WeatherControlResult.NotHere;
            WeatherControlResult result = _weatherControl.TryApply(region, kind, _nowMs, canControl,
                native, _weather.IsIndoor(direction));
            if (result == WeatherControlResult.Applied) UpdateEnvironment(player);
            return result;
        }

        private WeatherControlResult TryDispelExotics()
        {
            float3 player = PlayerPosition();
            int region = _weather.RegionAt(_rig.Config.ToDirection(player));
            WeatherControlResult result = _weatherControl.TryDispelExotics(region, _nowMs, _utilityModifiers.CanWeatherControl);
            if (result == WeatherControlResult.Applied) UpdateEnvironment(player);
            return result;
        }

        // REQ: planet-world.md#海浪 — every frame (not per tick): swells move continuously. Follows the eased heading the
        // grass bends to, so the sea and the meadow never disagree about the wind.
        private void TickSea(float dt)
        {
            if (_sea == null || _atmosphere == null) return;
            float3 player = PlayerPosition();
            float3 direction = _rig.Config.ToDirection(player);
            PlanetFrame frame = PlanetFrame.FromUp(direction);
            float heading = _atmosphere.WindHeadingRad;
            float3 downwind = frame.East * math.cos(heading) + frame.North * math.sin(heading);
            WeatherState s = _playerWeatherState;
            float wind = IsInsideAnyInterior ? 0f : math.saturate(math.max(0.12f, math.max(s.WindPermille, s.ThunderPermille) / 1000f) + 0.35f * _playerGust);
            _sea.Step(_rig.Config.ToWorld(direction, PlanetLook.SeaLevelM), direction, downwind, wind, _playerGust, dt);
            _sea.Publish(_playerGust);
            if (_surface == null || IsInsideAnyInterior) return;
            _groundAltitudeOrZero ??= _surface.GroundAltitude;
            _spray.Tick(dt, _rig.Config, player, downwind, _sea, _groundAltitudeOrZero, PlanetLook.SeaLevelM);
        }

        // REQ: planet-world.md 潛水視覺 — measured at the camera against the swell above it, so a wave washing over a
        // low camera dunks the view for a moment the way a real one would.
        private void TickDive(float dt)
        {
            if (_underwater == null || _atmosphere == null) return;
            Transform camera = _rig.Camera.transform;
            float3 eye = camera.position;
            float3 direction = _rig.Config.ToDirection(eye);
            float surface = PlanetLook.SeaLevelM + _sea.HeightAt(_rig.Config.ToWorld(direction, PlanetLook.SeaLevelM));
            float depth = IsInsideAnyInterior ? 0f : surface - _rig.Config.Altitude(eye);
            _atmosphere.SetUnderwater(depth, _shallowWater, _deepWater);
            float3 toSun = -(float3)_rig.Sun.transform.forward;
            float daylight = math.saturate((math.dot(direction, toSun) + 0.05f) / 0.3f);
            // Indoors the floor sits below sea level: no sea there, so no caustics on dungeon floors.
            float seaRadius = IsInsideAnyInterior ? 0f : _rig.Config.Radius + PlanetLook.SeaLevelM;
            _underwater.Tick(dt, _rig.Config, camera, PlayerPosition(), depth, seaRadius, toSun, daylight);
        }

        private void TickLightning(float dt)
        {
            if (_lightning == null || _atmosphere == null) return;
            float3 direction = _rig.Config.ToDirection(PlayerPosition());
            float thunder = IsInsideAnyInterior ? 0f : _playerWeatherState.ThunderPermille / 1000f;
            // Cached delegate: a method group here would allocate every frame.
            _groundAltitudeAt ??= BoltGround;
            float shake = _lightning.Tick(dt, _rig.Config, direction, thunder, _groundAltitudeAt);
            if (shake > 0f) _hitFeel?.PlayEnvironmentShake(shake);
            _atmosphere.SetStorm(_stormDarkness, _lightning.Flash);
        }

        // REQ: weather.md#落雷 — open sky only: no strikes in indoor dungeons, trials inside, or the cradle planet's tutorial.
        private int2 StormAt(float3 direction, long timeMs)
        {
            if (_setup.IsBeginnerQuest || IsInsideAnyInterior || _weather.IsIndoor(direction)) return int2.zero;
            WeatherState state = _weather.StateAt(direction, timeMs);
            int ion = state.Exotic == WeatherKind.IonStorm ? state.ExoticStrengthPermille : 0;
            return new int2(state.ThunderPermille, ion);
        }

        private bool VolcanicAt(float3 direction)
        {
            if (_setup.IsBeginnerQuest || IsInsideAnyInterior || _weather.IsIndoor(direction) || _rig.IsSea(direction)) return false;
            if (_setup.PlanetType.Id == "lava_planet") return true;
            return _terrainAt(direction).Id is "volcano" or "volcano_foothills" or "rift_valley";
        }

        private int2 FireWindAt(float3 direction, long timeMs)
        {
            if (IsInsideAnyInterior || _weather.IsIndoor(direction)) return int2.zero;
            return new int2(_weather.WindHeadingAt(direction, timeMs), _weather.StateAt(direction, timeMs).WindPermille);
        }

        private int FireWetAt(float3 direction, long timeMs)
        {
            if (IsInsideAnyInterior || _weather.IsIndoor(direction)) return 0;
            WeatherState state = _weather.StateAt(direction, timeMs);
            return math.max(state.RainPermille, state.SnowPermille);
        }

        private void DrawFires(float3 player)
        {
            if (_fireView == null || _objectTable == null || _worldObjects == null) return;
            _burning.Clear();
            for (int i = 0; i < _objectTable.Count; i++)
            {
                if (!_objectTable.IsBurning(i)) continue;
                long id = _objectTable.IdOf(i);
                float radius = _worldObjects.TryGet(id, out DestructibleCandidate c) ? c.HitRadiusM : 0.6f;
                _burning.Add(new FireView.Burning
                {
                    Id = id, Center = _objectTable.CenterOf(i), RadiusM = radius,
                    Kind = FireRules.KindOf(_objectTable.CompositionOf(i)),
                });
            }

            _burnFocus = player;
            _byPlayerDistance ??= (a, b) => math.distancesq(a.Center, _burnFocus).CompareTo(math.distancesq(b.Center, _burnFocus));
            if (_burning.Count > 1) _burning.Sort(_byPlayerDistance);
            float3 direction = _rig.Config.ToDirection(player);
            float3 downwind = WindField.Tangent(direction, _weather.WindHeadingAt(direction, _nowMs));
            float darkness = IsNight(direction) ? 1f : _stormDarkness * 0.6f;
            _fireView.Sync(_burning, _rig.Config, downwind, _playerWeatherState.WindPermille / 1000f, darkness, TickMs / 1000f);
        }

        private void DrawQuakes(float3 player)
        {
            if (_quakeView == null || _encounter == null) return;
            _groundAltitudeAt ??= BoltGround;
            float3 direction = _rig.Config.ToDirection(player);
            float darkness = IsNight(direction) ? 1f : _stormDarkness * 0.6f;
            float shake = _quakeView.Sync(_encounter.Quakes, _encounter.PendingBombs, _rig.Config, _groundAltitudeAt, _nowMs,
                player, _weather.RegionAt(direction), darkness, TickMs / 1000f, _encounter.CraterBomb);
            if (shake > 0f) _hitFeel?.PlayEnvironmentShake(shake);
            if (_fireView == null) return;
            IReadOnlyList<VolcanicBomb> landedBombs = _encounter.LandedBombs;
            for (int i = 0; i < landedBombs.Count; i++)
            {
                VolcanicBomb bomb = landedBombs[i];
                float ground = _groundAltitudeAt(bomb.Direction);
                float3 at = _rig.Config.ToWorld(bomb.Direction, ground);
                _fireView.Blast(at, bomb.Direction);
                _fireView.Scorch(at, bomb.Direction, QuakeSchedule.BombRadiusM * 0.6f, FireKind.Lava);
            }
        }

        // REQ: destructibles.md#延燒 — a kerosene blast flashes; anything that burnt down leaves scorched ground.
        private void FireAftermath(in ObjectEvent ev)
        {
            if (_fireView == null || !_worldObjects.TryGet(ev.ObjectId, out DestructibleCandidate c)) return;
            float3 up = _rig.Config.ToDirection(c.Center);
            if ((ev.Reactions & ObjectReaction.Blasted) != 0) _fireView.Blast(c.Center, up);
            if (ev.Kind != ObjectEventKind.Destroyed || ev.Cause != DestroyCause.Burnt) return;
            float ground = _surface != null ? _surface.GroundAltitude(up) : 0f;
            _fireView.Scorch(_rig.Config.ToWorld(up, ground), up, math.max(0.4f, c.HitRadiusM), FireRules.KindOf(c.Composition), ev.ObjectId);
        }

        private void DrawStrikes(float3 playerDirection)
        {
            if (_lightning == null || _encounter == null) return;
            _groundAltitudeAt ??= BoltGround;
            IReadOnlyList<LightningStrike> landedStrikes = _encounter.LandedStrikes;
            for (int i = 0; i < landedStrikes.Count; i++)
                _lightning.StrikeAt(_rig.Config, landedStrikes[i].Direction, playerDirection, _groundAltitudeAt);
            _warningDirections.Clear();
            _warningProgress.Clear();
            IReadOnlyList<LightningStrike> pendingStrikes = _encounter.PendingStrikes;
            for (int i = 0; i < pendingStrikes.Count; i++)
            {
                LightningStrike strike = pendingStrikes[i];
                _warningDirections.Add(strike.Direction);
                _warningProgress.Add(1f - (strike.LandsAtMs - _nowMs) / (float)LightningSchedule.WarningMs);
            }

            _lightning.ShowWarnings(_rig.Config, _warningDirections, _warningProgress, _groundAltitudeAt);
        }

        // Bolts over the sea end on the water, not on the sea floor.
        private float BoltGround(float3 direction)
        {
            float ground = _surface != null ? _surface.GroundAltitude(direction) : 0f;
            return _hasOcean ? math.max(ground, PlanetLook.SeaLevelM) : ground;
        }

        // Presentation: how deep under a cyclone's cloud shield a point is (0 outside, 1 near the eye wall).
        private float CycloneCover(float3 direction)
        {
            float cover = 0f;
            foreach (WindVortex v in _vortexScratch)
            {
                if (v.Kind != VortexKind.Cyclone) continue;
                float r = math.distance(direction, v.Center) * _rig.Config.Radius;
                float shield = 1f - math.smoothstep(0.35f * v.OuterM, 0.85f * v.OuterM, r);
                // The eye is clear.
                shield *= math.smoothstep(0.5f * v.CoreM, v.CoreM, r);
                cover = math.max(cover, shield * v.PeakPermille / 1000f);
            }

            return cover;
        }

        private AdvancedTerrainHazardSpec? _activeTerrainHazard;
        private bool _slipperyTerrain;
        private string _lastHazardToastTerrainId;

        private string ResolveAdvancedTerrainIdAt(float3 direction)
        {
            if (_setup.IsBeginnerQuest)
            {
                return null;
            }

            if (_trial != null && (_trial.Inside || (_trial.Maze && _trial.Geometry.Contains(direction))))
            {
                return _trial.Spec.Id;
            }

            if (_plan != null)
            {
                int region = RunPlanner.RegionAt(_plan, direction);
                if (region >= 0 && region < _plan.Regions.Count &&
                    AdvancedTerrains.TryGet(_plan.Regions[region].ThemeId, out AdvancedTerrainSpec regionSpec))
                {
                    return regionSpec.Id;
                }
            }

            if (!string.IsNullOrEmpty(_playerTerrain.Id) &&
                AdvancedTerrains.TryGet(_playerTerrain.Id, out AdvancedTerrainSpec terrainSpec))
            {
                return terrainSpec.Id;
            }

            return null;
        }

        private void RefreshAdvancedTerrainHazard(float3 direction)
        {
            string advTerrainId = ResolveAdvancedTerrainIdAt(direction);
            bool waived = _trial != null && _trial.Progress.WaivesImmunity &&
                string.Equals(advTerrainId, _trial.Spec.Id, StringComparison.Ordinal);
            IReadOnlyCollection<FieldUtility> active = (IReadOnlyCollection<FieldUtility>)_utilities ?? Array.Empty<FieldUtility>();

            if (AdvancedTerrainHazardRules.TryResolveActiveHazard(advTerrainId, active, waived,
                out AdvancedTerrainHazardSpec hazard, out _slipperyTerrain))
            {
                _activeTerrainHazard = hazard;
                _encounter?.SetActiveAdvancedTerrainHazard(hazard);
                if (!string.Equals(_lastHazardToastTerrainId, hazard.TerrainId, StringComparison.Ordinal))
                {
                    _lastHazardToastTerrainId = hazard.TerrainId;
                    Toast($"進入極端環境【{_copy.Ui("ui.trial.terrain." + hazard.TerrainId)}】！需持有【{_copy.Ui("utility." + hazard.ImmunityUtility)}】免疫危害");
                }
            }
            else
            {
                _activeTerrainHazard = null;
                _encounter?.SetActiveAdvancedTerrainHazard(null);
                _lastHazardToastTerrainId = null;
            }
        }

        // V23: Bounded multi-actor grass parting (player + follower + nearest visible creatures) and leaf-step puffs.
        private void TickVegetationInteraction()
        {
            if (_rig == null || _rig.Character == null) return;
            float3 player = PlayerPosition();
            if (_grassField != null)
            {
                _bendersBuffer.Clear();
                _bendersBuffer.Add(new GrassField.GrassBender { Position = player, RadiusM = 0.95f });
                if (_followerViewRoot != null && _followerViewRoot.activeSelf && _bendersBuffer.Count < 8)
                {
                    float3 fp = _followerViewRoot.transform.position;
                    if (math.distancesq(fp, player) <= 256f)
                        _bendersBuffer.Add(new GrassField.GrassBender { Position = fp, RadiusM = 0.85f });
                }

                if (_encounter != null)
                {
                    var units = _encounter.Units;
                    for (int i = 0; i < units.Count && _bendersBuffer.Count < 8; i++)
                    {
                        EncounterUnit u = units[i];
                        if (!u.Fielded || u.IsHidden || u.Combatant.IsFainted) continue;
                        if (math.distancesq(u.Position, player) > 256f) continue;
                        _bendersBuffer.Add(new GrassField.GrassBender { Position = u.Position, RadiusM = math.max(0.65f, u.BodyRadiusM * 1.15f) });
                    }
                }

                _grassField.SetBenders(_bendersBuffer);
            }

            if (_weatherView != null && _scatterField != null && !IsInsideAnyInterior && _playerWaterDepthM <= 0.05f &&
                _rig.Character.IsGrounded)
            {
                if (!math.all(math.isfinite(_lastStepPos)))
                {
                    _lastStepPos = player;
                }
                else
                {
                    float stepDist = math.distance(player, _lastStepPos);
                    if (stepDist > 5f)
                    {
                        _lastStepPos = player;
                        _stepAccumM = 0f;
                    }
                    else if (stepDist > 0.02f)
                    {
                        _stepAccumM += stepDist;
                        float3 moveDir = player - _lastStepPos;
                        _lastStepPos = player;
                        if (_stepAccumM >= 1.2f)
                        {
                            _stepAccumM = 0f;
                            if (_scatterField.CanopyDensityAt(player) > 0.12f)
                            {
                                _weatherView.EmitStepLeaves(player, _rig.Config.ToDirection(player), moveDir, _planetSeason ?? Season.Summer);
                            }
                        }
                    }
                }
            }
        }

        internal struct WeatherBlend
        {
            private long _lastMs;
            private bool _initialized;
            internal Vector4 Active;
            internal Vector4 Cover;

            // Match extinction to visible precipitation when crossing a weather cell.
            internal FogMedium Air(in WeatherState state) =>
                FogMedium.FromStrengths(state.FogPermille / 1000f, Active.x, Active.y, Active.z,
                    state.AshPermille / 1000f, state.Exotic, state.ExoticStrengthPermille / 1000f);

            internal void Advance(long nowMs, Vector4 active, Vector4 cover, bool snap)
            {
                // Several environment queries may share a combat tick. Never advance twice.
                long elapsed = nowMs - _lastMs;
                float step = !_initialized || snap || elapsed < 0 ? 1f : math.saturate(elapsed / 800f);
                // Independent channels reach exact zero so inactive particle systems stop.
                for (int i = 0; i < 4; i++)
                {
                    Active[i] = Mathf.MoveTowards(Active[i], active[i], step);
                    Cover[i] = Mathf.MoveTowards(Cover[i], cover[i], step);
                }
                _lastMs = nowMs;
                _initialized = true;
            }
        }

        private WeatherBlend _weatherBlend;

        private void UpdateSurfaceWeather(WeatherProfile profile, WeatherState state, WeatherState mazeState)
        {
            // Instanced grass and cached prop materials follow the same deposits without per-renderer updates.
            var cover = new Vector4(
                profile.GroundCoverPermille(GroundDeposit.Snow),
                profile.GroundCoverPermille(GroundDeposit.Water),
                profile.GroundCoverPermille(GroundDeposit.Sand),
                mazeState.Exotic == WeatherKind.DiamondDust ? mazeState.ExoticStrengthPermille : 0) * 0.001f;
            bool snap = IsInsideAnyInterior || _playerWaterDepthM > FieldUtilityRules.DiveDepthThresholdM;
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS || COSMI_PERF
            snap |= _previewClimate.HasValue && !_blendPreview;
#endif
            _weatherBlend.Advance(_nowMs, new Vector4(state.RainPermille, state.SnowPermille,
                state.SandPermille, state.WindPermille) * 0.001f, cover, snap);
            Vector4 active = _weatherBlend.Active;
            cover = _weatherBlend.Cover;
            Shader.SetGlobalVector(SceneryWeatherId, new Vector4(
                math.saturate(cover.x + active.y * 0.18f),
                math.saturate(cover.y + active.x * 0.65f),
                math.saturate(cover.z + active.z * 0.25f), cover.w));
            // V19/V24: Active precipitation vs lingering deposits + snow-shake gust impulse.
            float canopyShake = IsInsideAnyInterior || _playerWaterDepthM > FieldUtilityRules.DiveDepthThresholdM
                ? 0f : LocalWeatherView.SnowShake(cover.x, _playerGust, active.w);
            Shader.SetGlobalVector(WeatherActiveId, new Vector4(active.x, active.y, active.z, canopyShake));
            if (_terrainMaterial != null)
            {
                _terrainMaterial.SetFloat(SaltSprayId, state.Exotic == WeatherKind.SaltSpray ? state.ExoticStrengthPermille * 0.001f : 0f);
                _terrainMaterial.SetFloat(SolarFlareId, state.Exotic == WeatherKind.SolarFlare ? state.ExoticStrengthPermille * 0.001f : 0f);
                _terrainMaterial.SetFloat(IonStormId, state.Exotic == WeatherKind.IonStorm ? state.ExoticStrengthPermille * 0.001f : 0f);
                _terrainMaterial.SetFloat(RadDustId, state.Exotic == WeatherKind.RadDust ? state.ExoticStrengthPermille * 0.001f : 0f);
                _terrainMaterial.SetFloat(AirborneAshId, state.Exotic == WeatherKind.VolcanicAsh ? state.ExoticStrengthPermille * 0.001f : 0f);
                _terrainMaterial.SetFloat(AshCoverId, profile.GroundCoverPermille(GroundDeposit.Ash) * 0.001f);
                _terrainMaterial.SetVector(IceWeatherId, cover);
                _terrainMaterial.SetVector(DuneWeatherId, new Vector4(state.WindPermille, state.SandPermille,
                    state.Exotic == WeatherKind.Tornado ? state.ExoticStrengthPermille : 0,
                    state.Exotic == WeatherKind.CrystalDust ? state.ExoticStrengthPermille : 0) * 0.001f);
                if (_trial?.Spec.Id is "rainforest" or "volcano" or "labyrinth")
                {
                    var local = _trial.Spec.Id == "labyrinth" ? WeatherKind.Miasma :
                        _trial.Spec.Id == "volcano" ? WeatherKind.VolcanicAsh : WeatherKind.SporeHaze;
                    _terrainMaterial.SetFloat(MazeExoticId, mazeState.Exotic == local
                        ? mazeState.ExoticStrengthPermille * 0.001f : 0f);
                }
                _terrainMaterial.SetVector(SurfaceWeatherId, new Vector4(
                    active.x * 1000f,
                    state.BaseKind == WeatherKind.Heatwave ? state.BaseStrengthPermille : 0,
                    state.Exotic == WeatherKind.SporeHaze ? state.ExoticStrengthPermille : 0,
                    state.Exotic == WeatherKind.Miasma ? state.ExoticStrengthPermille : 0) * 0.001f);
            }
        }

        private void UpdateEnvironment(float3 player)
        {
            float3 direction = _rig.Config.ToDirection(player);
            _playerTerrain = _terrainAt(direction);
            _playerAltitudeM = _rig.Config.Altitude(player);
            float groundAltM = _surface != null ? _surface.GroundAltitude(direction) : _playerAltitudeM;
            if (_utilityModifiers.CanIceStride && _hasOcean && !IsInsideAnyInterior && _rig.IsSea(direction))
            {
                _encounter?.TryPlaceIceStridePatch(direction, _nowMs);
            }
            bool effectiveSea = _encounter != null ? _encounter.IsEffectiveSea(direction, _nowMs) : _rig.IsSea(direction);
            // Indoors there is no sea: the flat floor sits at altitude 0, below the planet's sea level.
            // On a frozen IceBridge (or IceStride patch), IsEffectiveSea is false so the player walks dry-shod without water slowdown.
            _playerWaterDepthM = _hasOcean && !IsInsideAnyInterior && (effectiveSea || (groundAltM < PlanetLook.SeaLevelM && effectiveSea))
                ? math.max(0f, PlanetLook.SeaLevelM - groundAltM)
                : 0f;
            RefreshAdvancedTerrainHazard(direction);
            // REQ: planet-world.md#季節 (P3-26) — winter ground snow slows movement & increases roll CD in temperate/polar bands.
            if (_setup.IsBeginnerQuest || IsInsideAnyInterior || _playerWaterDepthM > 0.05f)
            {
                _winterSnowMoveScale = 1f;
                _winterSnowSprintScale = 1f;
                _winterSnowRollCdPercent = 0;
            }
            else
            {
                bool immuneIce = _utilities != null && _utilities.Contains(FieldUtility.ImmuneIceCap);
                Seasons.EvaluateWinterSnowModifiers(_planetSeason, _setup.PlanetType.Id, direction,
                    immuneIce, _utilityModifiers.CanWeatherWard,
                    out _winterSnowMoveScale, out _winterSnowSprintScale, out _winterSnowRollCdPercent);
            }
            _playerWeather = WeatherAt(direction, _nowMs);
            var localWeather = TrialInside && _trial.Spec.Id is "space" or "temple" ? _roomWeather : _weather;
            WeatherState state = localWeather.StateAt(direction, _nowMs);
            // Only maze shading samples local anomalies. Deposits, HUD and combat stay on the outdoor simulation.
            WeatherState mazeState = ((_trial?.Spec.Id is "ice_cap" or "rainforest" or "volcano") && _trial.Geometry.Contains(direction)
                || _trial?.Spec.Id == "labyrinth" && (TrialInside || _trial.Maze && _trial.Geometry.Contains(direction)))
                ? _roomWeather.StateAt(direction, _nowMs) : state;
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS || COSMI_PERF
            if (_previewClimate.HasValue)
            {
                (state, _playerWeather) = _previewClimate.Value;
                mazeState = state;
            }
#endif
            _playerWeatherState = state;
            bool volcanic = _setup.PlanetType.Id == "lava_planet" || _playerTerrain.Id is "volcano" or "volcano_foothills";
            // REQ: weather.md#風向 — one rule-layer wind field drives grass, trees, particles and debris together. The
            // shaders take the prevailing heading and add each vortex's swirl per vertex; particles take the local wind.
            _vortexScratch.Clear();
            WindSample windHere;
            if (!IsInsideAnyInterior)
            {
                _weather.VorticesAround(direction, _nowMs, VortexViewReachM, _vortexScratch);
                _cachedVortexMs = _nowMs;
                _cachedVortexDir = direction;
                windHere = WindField.Sample(_setup.Seed, _rig.Config.Radius, direction, _nowMs, _vortexScratch);
            }
            else
            {
                _cachedVortexMs = -1;
                windHere = new WindSample(_weather.PrevailingHeadingAt(direction, _nowMs), 0);
            }
            int heading = windHere.HeadingTenths;
            float vortex = IsInsideAnyInterior ? 0f : windHere.VortexPermille / 1000f;
            _atmosphere.SetVortices(_vortexScratch, direction);
            _vortexView?.Sync(_vortexScratch, _rig.Config, player, _groundAltitudeAt ??= BoltGround);
            float gust = IsInsideAnyInterior ? 0f : math.max(_weather.GustAt(direction, _nowMs) / 1000f, vortex * 0.8f);
            _playerGust = gust;
            UpdateSurfaceWeather(_playerWeather, state, mazeState);
            float3 windTangent = WindField.Tangent(direction, heading);
            _playerDownwind = IsInsideAnyInterior ? float3.zero : windTangent;
            _playerWindSpeed01 = IsInsideAnyInterior ? 0f : math.saturate(math.max(state.WindPermille / 1000f, math.max(gust * 0.85f, vortex)));
            _playerWindWorld = IsInsideAnyInterior ? Vector3.zero : (Vector3)(windTangent * (_playerWindSpeed01 * 10.5f));
            if (_weatherView != null)
            {
                bool foliage = _worldObjects != null && _worldObjects.HasFoliage(direction, DebrisFoliageReachM);
                bool settlement = _nearSettlement != null && _nearSettlement(direction);
                float canopyShare = _scatterField != null ? _scatterField.CanopyDensityAt(player) : 0f;
                float meadowShare = _grassMeadowStrength > 0f ? GrassField.MeadowAt(_rig.Config, direction, _grassMeadowStrength) : 0f;
                if (meadowShare > 0f) meadowShare *= GrassField.FlowerExposure(_playerTerrain.Id, direction * _rig.Config.Radius);
                float waterDeposit = _weatherBlend.Cover.y;
                float snowDeposit = _weatherBlend.Cover.x;
                bool underwater = _playerWaterDepthM > FieldUtilityRules.DiveDepthThresholdM;
                _weatherView.Apply(player, PlanetFrame.FromUp(direction), state, volcanic, windTangent,
                    gust, foliage, settlement, IsInsideAnyInterior, underwater, canopyShare, meadowShare,
                    waterDeposit, snowDeposit, _planetSeason ?? Season.Summer, _grassBlooms, groundAltM - _playerAltitudeM,
                    _weatherBlend.Active);
            }

            float cloud = math.max(_baseCloud, state.CloudsPermille / 1000f);
            Vector4 fronts = _weatherBlend.Active;
            float storm = math.max(math.max(fronts.x, fronts.y), math.max(fronts.z, state.ThunderPermille * 0.001f));
            _atmosphere.SetWindHeading(IsInsideAnyInterior ? heading : _weather.PrevailingHeadingAt(direction, _nowMs));
            // Under a cyclone's bands the sky closes in even when the local weather vector is fair.
            float cyclone = IsInsideAnyInterior ? 0f : CycloneCover(direction);
            cloud = math.max(cloud, cyclone);
            _atmosphere.SetWeather(math.lerp(cloud, 0.96f, storm),
                _baseWind + 1.4f * math.max(storm, fronts.w) + 1.6f * gust);
            // A violent gust is felt as well as seen (weather.md#風向 暴風碎片).
            if (gust > 0.7f && !IsInsideAnyInterior) _hitFeel?.PlayEnvironmentShake(0.03f * (gust - 0.7f) / 0.3f);
            _stormDarkness = IsInsideAnyInterior ? 0f : math.saturate(math.max(math.max(state.RainPermille, state.ThunderPermille) / 1000f,
                cyclone * 0.7f));
            _atmosphere.SetSimulationTime(_nowMs);
            // REQ: weather.md#時段 & landform-identity.md (P3-47) — only twilight-planet eternal coasts fix illumination.
            bool isTwilight = PlanetBiome.ClimateFor(_setup.PlanetType.Id).IsTwilight;
            DayPhase? fixedPhase = !IsInsideAnyInterior && isTwilight
                ? (_playerTerrain.Id == "eternal_day" ? DayPhase.Day : _playerTerrain.Id == "eternal_night" ? DayPhase.Night : (DayPhase?)null)
                : null;
            _atmosphere.SetFixedPhaseOverride(fixedPhase);
            // P3-47: Evaporative salt crust shader global on eternal_day coasts when evaporation > water supply.
            float saltCrust = 0f;
            if (!IsInsideAnyInterior && _playerTerrain.Id == "eternal_day")
            {
                PlanetBiomeClimate pClimate = PlanetBiome.ClimateFor(_setup.PlanetType.Id);
                int moistPm = (int)math.round(PlanetBiome.SampleMoisture(_setup.Seed, direction, _setup.PlanetType.Id) * 1000f);
                int evapPm = (int)math.round(pClimate.BaseTemperature * 950f);
                var dayCtx = new EnvironmentSiteContext("eternal_day", _setup.PlanetType.Id, AtmosphereState.Breathable,
                    LiquidWaterState.PersistentLiquid,
                    isTwilight ? IlluminationRegime.ConstantEternalDay : IlluminationRegime.SeasonalPolar,
                    isTwilight ? ActiveSourceFlags.OrbitMatchesConstantLight : ActiveSourceFlags.None,
                    HistoricalRelicFlags.None, moistPm, (int)math.round(math.lerp(-18f, 44f, pClimate.BaseTemperature)));
                CoastalConditionState coastal = GeneralLandformRules.EvaluateCoastalConditions(dayCtx, evapPm, moistPm);
                saltCrust = coastal.HasSaltCrust ? 1f : 0f;
            }
            Shader.SetGlobalFloat(CoastalSaltCrustId, saltCrust);

            // P3-44/P3-48: Dynamic landform footing, river ford depth, desert slip-face, and canyon flash flood.
            UpdateLandformTraversalState(direction, groundAltM, state);

            // REQ: vision.md#美術投資 第 4 項 — indoors the dungeon keeps its own air (DungeonAtmosphere): no height fog, no shafts.
            _atmosphere.SetFogMedium(_fogMediumForTests ?? (IsInsideAnyInterior ? FogMedium.None : _weatherBlend.Air(state)));
            ApplyPlayerEnvironment();
            float vis = FieldUtilityRules.AdjustWeatherVisibilityM(
                _playerWeather.PlayerVisibilityRadiusM,
                WeatherProfiles.Clear.PlayerVisibilityRadiusM,
                _utilityModifiers.CanWeatherWard);
            if (_activeTerrainHazard.HasValue && math.isfinite(_activeTerrainHazard.Value.MaxVisibilityM))
            {
                vis = math.min(vis, _activeTerrainHazard.Value.MaxVisibilityM);
            }
            bool isDark = IsNightAt(direction, _nowMs) || IsInsideAnyInterior ||
                _playerWaterDepthM > FieldUtilityRules.DiveDepthThresholdM ||
                (_activeTerrainHazard.HasValue &&
                 (_activeTerrainHazard.Value.TerrainId is "cave" or "labyrinth" or "deep_sea"));
            vis = FieldUtilityRules.AdjustIlluminationVisibilityM(vis, isDark, _utilityModifiers.CanIlluminate);
            if (_encounter?.InDungeonSilt == true) vis = math.min(vis, Encounter.DungeonPulseRadius);
            _atmosphere.SetVisibilityRadius(vis);
        }

        private float _winterSnowMoveScale = 1f;
        private float _winterSnowSprintScale = 1f;
        private int _winterSnowRollCdPercent;

        private bool _playerRootedByShield;

        private void ApplyPlayerEnvironment()
        {
            if (_rig == null || _rig.Character == null) return;
            float terrain = _utilityModifiers.IgnoresTerrainSlow ? math.max(1f, _playerTerrain.MoveSpeedMultiplier) : _playerTerrain.MoveSpeedMultiplier;
            float sprint = _utilityModifiers.IgnoresTerrainSlow ? math.max(1f, _playerTerrain.SprintSpeedMultiplier) : _playerTerrain.SprintSpeedMultiplier;
            float acceleration = _utilityModifiers.IgnoresTerrainSlow ? math.max(1f, _playerTerrain.GroundAccelerationMultiplier) : _playerTerrain.GroundAccelerationMultiplier;
            if (_utilityModifiers.CanIceStride && acceleration < 1f)
            {
                acceleration = 1f;
            }
            if (_activeTerrainHazard.HasValue)
            {
                AdvancedTerrainHazardSpec h = _activeTerrainHazard.Value;
                float hazardSpeed = h.MoveSpeedPermille / 1000f;
                terrain *= hazardSpeed;
                sprint *= hazardSpeed;
            }
            if (_slipperyTerrain && !_utilityModifiers.CanIceStride)
            {
                acceleration *= 0.25f;
            }
            // REQ: weather.md#地表累積 — water, snow, sand or ash on the ground slows walking, sprinting and jumping alike.
            float ground = _playerWeather.PlayerGroundMultiplier;
            WaterAccessResult water = SpatialTraversalRules.EvaluateWaterAccess(_utilityModifiers, math.max(0f, _playerWaterDepthM));
            AltitudeAccessResult altitude = SpatialTraversalRules.EvaluateAltitudeAccess(_utilityModifiers, _rig.Config.Radius, math.max(0f, _playerAltitudeM));
            float wadeScale = _hasOcean && _playerWaterDepthM > 0.05f && _playerWaterDepthM <= FieldUtilityRules.DiveDepthThresholdM &&
                              !_utilityModifiers.CanSwim && !_utilityModifiers.CanDive
                ? water.SurfaceSpeedPermille / 1000f
                : 1f;
            _rig.Character.Weighted = _encounter?.PlayerCombatant != null &&
                _encounter.PlayerCombatant.Ailments.IsActive(Ailment.Weighted, _nowMs);
            if (_rig.Character.Weighted)
            {
                terrain *= 0.8f;
                sprint *= 0.8f;
            }

            if (_encounter != null && _encounter.ActiveMud.Count > 0 && _rig.Character.IsGrounded &&
                !_rig.Character.IsAerial && !_utilityModifiers.IgnoresTerrainSlow)
            {
                float mud = _encounter.MudSpeedScale(_rig.Config.ToDirection(PlayerPosition()), _nowMs);
                terrain *= mud;
                sprint *= mud;
            }
            _rig.Character.SetTerrainModifiers(
                terrain * _geothermalMoveScale * _winterSnowMoveScale * _landformFootingMoveScale * wadeScale * _utilityModifiers.MoveSpeedPermille / 1000f * _playerWeather.PlayerMoveSpeedMultiplier * ground * (1f + _playerEquipment.PlayerSpeedPercent * 0.01f),
                sprint * _geothermalMoveScale * _winterSnowSprintScale * _landformFootingMoveScale * wadeScale * _utilityModifiers.MoveSpeedPermille / 1000f * _playerWeather.PlayerSprintSpeedMultiplier * ground * (1f + _playerEquipment.PlayerSpeedPercent * 0.01f), acceleration);
            _rig.Character.SetJumpHeightMultiplier(ground);
            bool trench = TrialInside && _trial.Spec.Id == "deep_sea";
            _rig.Character.SetVerticalCurrent(trench ? _encounter.DungeonVerticalFlow : 0f);
            if (trench)
            {
                _rig.Character.SetTraversalEnvelope(new TraversalEnvelope(false, 0f, 1f, true, true,
                    _surface.CeilingAltitude(_rig.Config.ToDirection(PlayerPosition())), 0f, 1f, 1f, true));
                return;
            }
            bool enforceWater = _hasOcean && (_playerWaterDepthM > 0f || _playerAltitudeM <= PlanetLook.SeaLevelM + 0.5f);
            bool canGlide = _utilities != null && FieldUtilityRules.CanGlide(_utilities);
#if UNITY_EDITOR || COSMI_PERF
            canGlide |= ProbeGlide;
#endif
            _rig.Character.SetTraversalEnvelope(new TraversalEnvelope(
                !InVacuum && altitude.CanLiftOff,
                altitude.MaxAltitudeM,
                altitude.AirSpeedPermille / 1000f,
                water.CanCrossSurface && (_utilityModifiers.CanSwim || _utilityModifiers.CanDive),
                water.CanSubmerge,
                PlanetLook.SeaLevelM,
                FieldUtilityRules.DiveDepthThresholdM,
                water.SurfaceSpeedPermille / 1000f,
                water.UnderwaterSpeedPermille / 1000f,
                enforceWater,
                !InVacuum && (canGlide || _spaceStage == SpaceStage.HighAltitude),
                _utilityModifiers.CanCliffClimb));
        }

        private void UpdateLandformTraversalState(float3 direction, float groundAltM, in WeatherState state)
        {
            _landformFootingMoveScale = 1f;
            _canyonFloodStage = CanyonFloodStage.Dry;
            _riverFordDepthM = 0f;

            if (IsInsideAnyInterior || _setup.IsBeginnerQuest)
            {
                return;
            }

            bool onRoad = _clearance != null && _clearance.IsOnRoad(direction, 1.5f);
            bool ignoresSlow = _utilityModifiers.IgnoresTerrainSlow;

            switch (_playerTerrain.Id)
            {
                case "river_valley":
                {
                    float riverMask = _rig != null && _rig.Templates != null ? _rig.Templates.View.River(direction) : 0f;
                    if (riverMask > 0.05f)
                    {
                        RiverFordState ford = LandformTraversalRules.EvaluateRiverFordState(
                            state.RainPermille, riverMask, groundAltM, PlanetLook.SeaLevelM, onRoad);
                        _riverFordDepthM = ford.TotalDepthM;
                        if (!ignoresSlow) _landformFootingMoveScale = ford.MoveSpeedScale;
                    }
                    break;
                }
                case "swamp":
                {
                    if (!ignoresSlow)
                    {
                        float hummock = math.saturate(0.5f + 0.5f * math.sin(direction.x * 140f) * math.cos(direction.z * 140f));
                        LandformTraversalRules.EvaluateSwampSurface(groundAltM, PlanetLook.SeaLevelM, hummock, onRoad, out _landformFootingMoveScale);
                    }
                    break;
                }
                case "tundra":
                {
                    if (!ignoresSlow)
                    {
                        float mound = math.saturate(0.5f + 0.5f * math.sin(direction.x * 120f + direction.y * 90f));
                        LandformTraversalRules.EvaluateTundraFooting(groundAltM, PlanetLook.SeaLevelM, mound, _planetSeason, out _landformFootingMoveScale);
                    }
                    break;
                }
                case "desert":
                {
                    if (!ignoresSlow && _surface != null)
                    {
                        PlanetFrame frame = PlanetFrame.FromUp(direction);
                        float hE = _surface.GroundAltitude(math.normalize(direction + frame.East * (1.5f / _rig.Config.Radius)));
                        float hW = _surface.GroundAltitude(math.normalize(direction - frame.East * (1.5f / _rig.Config.Radius)));
                        float hN = _surface.GroundAltitude(math.normalize(direction + frame.North * (1.5f / _rig.Config.Radius)));
                        float hS = _surface.GroundAltitude(math.normalize(direction - frame.North * (1.5f / _rig.Config.Radius)));
                        float gx = (hE - hW) / 3f;
                        float gy = (hN - hS) / 3f;
                        float slopeMag = math.sqrt(gx * gx + gy * gy);
                        float slopeDeg = math.degrees(math.atan(slopeMag));
                        float3 downSlope = slopeMag > 1e-4f ? -(frame.East * gx + frame.North * gy) / slopeMag : float3.zero;
                        bool facingDownwind = math.dot(downSlope, _playerDownwind) > 0.25f;
                        int moisturePm = (int)math.round(PlanetBiome.SampleMoisture(_setup.Seed, direction, _setup.PlanetType.Id) * 1000f);
                        LiquidWaterState wState = PlanetBiome.ClimateFor(_setup.PlanetType.Id).IsVolcanic ? LiquidWaterState.None : LiquidWaterState.SeasonalOrTrace;
                        DesertFootingState desert = LandformTraversalRules.EvaluateDesertSurface(slopeDeg, facingDownwind, moisturePm, wState);
                        _landformFootingMoveScale = desert.MoveSpeedScale;
                    }
                    break;
                }
                case "canyon":
                {
                    float heightAboveFloor = math.max(0f, groundAltM - PlanetLook.SeaLevelM);
                    CanyonFloodState flood = LandformTraversalRules.EvaluateCanyonFlood(state.RainPermille, heightAboveFloor, onRoad);
                    _canyonFloodStage = flood.Stage;
                    if (!ignoresSlow) _landformFootingMoveScale = flood.MoveSpeedScale;
                    break;
                }
            }
        }
    }
}
