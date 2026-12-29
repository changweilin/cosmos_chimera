using System;
using Cosmimera.Combat;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;

namespace Cosmimera.Bootstrap.Demo
{
    // REQ: docs/design/planet-world.md#火山地熱 (P3-22).
    public sealed partial class RunSession
    {
        private GeothermalLayout _geothermalLayout;
        private GeothermalView _geothermalView;
        private float _geothermalMoveScale = 1f;
        private int _geothermalRollCdPercent;

        private void InitGeothermal(in PlanetConfig config, LayoutClearance clearance, bool hasScenery)
        {
            if (_setup.IsBeginnerQuest)
            {
                _geothermalLayout = GeothermalLayout.Empty;
                return;
            }

            bool lavaPlanet = _setup.PlanetType.Id == "lava_planet";
            _geothermalLayout = GeothermalPlanner.Plan(
                config,
                _plan.Seed,
                _plan.LandingDirection,
                lavaPlanet,
                d => _rig.IsSea(d),
                (d, r) => clearance.IsInsideSettlement(d, r) || clearance.IsOnRoad(d, r),
                VolcanicAt,
                _weather.RegionAt);

            bool hasVolcanoImmune = _utilities != null && _utilities.Contains(FieldUtility.ImmuneVolcano);
            bool hasWeatherWard = _utilityModifiers.CanWeatherWard;
            _encounter.AttachGeothermal(_geothermalLayout, hasVolcanoImmune, hasWeatherWard);

            if (hasScenery && _geothermalLayout.Features.Count > 0)
            {
                _groundAltitudeAt ??= BoltGround;
                _geothermalView = new GeothermalView(transform, _geothermalLayout, config, _groundAltitudeAt);
            }
        }

        private void UpdateGeothermalModifiers(float3 playerDir)
        {
            if (_encounter == null) return;
            bool hasVolcanoImmune = _utilities != null && _utilities.Contains(FieldUtility.ImmuneVolcano);
            _encounter.SetGeothermalImmunities(hasVolcanoImmune, _utilityModifiers.CanWeatherWard);
            _encounter.GeothermalPlayerModifiersAt(playerDir, out _geothermalMoveScale, out float rollScale);
            _geothermalRollCdPercent = (int)math.round((rollScale - 1f) * 100f);
        }

        private System.Func<int, long, bool> _isGasVentRecharging;

        private void DrawGeothermal(float3 player)
        {
            if (_geothermalView == null || _encounter == null) return;
            _isGasVentRecharging ??= _encounter.IsGasVentRecharging;
            _geothermalView.Sync(_rig.Config, player, _nowMs, _isGasVentRecharging);

            if (_fireView != null && _encounter.GeothermalBlasts.Count > 0)
            {
                _groundAltitudeAt ??= BoltGround;
                for (int i = 0; i < _encounter.GeothermalBlasts.Count; i++)
                {
                    GeothermalBlast blast = _encounter.GeothermalBlasts[i];
                    float3 pos = _rig.Config.ToWorld(blast.Center, _groundAltitudeAt(blast.Center));
                    _fireView.Blast(pos, blast.Center);
                    _fireView.Scorch(pos, blast.Center, blast.RadiusM * 0.65f, FireKind.Lava);
                }
            }
        }
    }
}
