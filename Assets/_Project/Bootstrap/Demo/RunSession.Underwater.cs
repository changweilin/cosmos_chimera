using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.GameData;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    // REQ: docs/design/underwater.md (P3-23).
    public sealed partial class RunSession
    {
        private UnderwaterLayout _underwaterLayout;
        private UnderwaterFeaturesView _underwaterFeaturesView;
        private SeaIcebergLayout _seaIcebergLayout;
        private SeaIcebergView _seaIcebergView;
        private LayoutClearance _underwaterClearance;

        private void InitUnderwater(in PlanetConfig config, LayoutClearance clearance, bool hasScenery)
        {
            _underwaterClearance = clearance;
            if (!_hasOcean || _setup.IsBeginnerQuest)
            {
                _underwaterLayout = UnderwaterLayout.Empty;
                _seaIcebergLayout = SeaIcebergLayout.Empty;
                return;
            }

            _groundAltitudeAt ??= BoltGround;
            WorldEra era = ArchitectureMeshes.PlanetStyleFor(_setup.PlanetType.Id, _setup.Seed).WorldEra;
            _underwaterLayout = UnderwaterPlanner.Plan(
                config,
                _plan.Seed,
                _setup.PlanetType.Id,
                era,
                WaterDepthAtDirection,
                (d, r) => clearance.IsInsideSettlement(d, r),
                _weather.RegionAt);

            _seaIcebergLayout = SeaIcebergPlanner.Plan(
                config,
                _plan.Seed,
                _setup.PlanetType.Id,
                WaterDepthAtDirection,
                (d, r) => clearance.IsInsideSettlement(d, r));

            bool hasDive = _utilityModifiers.CanDive;
            bool hasImmuneDeepSea = _utilities != null && _utilities.Contains(FieldUtility.ImmuneDeepSea);
            _encounter.AttachUnderwater(_underwaterLayout, WaterDepthAtDirection, IsInDeepSeaCityBubble, hasDive, hasImmuneDeepSea);

            if (hasScenery && _underwaterLayout.Features.Count > 0)
            {
                _underwaterFeaturesView = new UnderwaterFeaturesView(transform, _underwaterLayout, config, _groundAltitudeAt);
            }

            if (hasScenery && _seaIcebergLayout.Icebergs.Count > 0)
            {
                _seaIcebergView = new SeaIcebergView(transform, _seaIcebergLayout, config, _sceneryShader, _toonShader);
            }
        }

        private float WaterDepthAtDirection(float3 direction)
        {
            if (!_hasOcean || TrialInside || _surface == null) return 0f;
            if (_surface.TryGetCachedDryAltitude(direction, PlanetLook.SeaLevelM + 0.1f)) return 0f;
            float ground = _surface.GroundAltitude(direction);
            return math.max(0f, PlanetLook.SeaLevelM - ground);
        }

        private bool IsInDeepSeaCityBubble(float3 direction)
        {
            if (_layout == null || _underwaterClearance == null) return false;
            IReadOnlyList<RunSettlement> settlements = _layout.Settlements;
            float radiusM = _rig.Config.Radius;
            for (int i = 0; i < settlements.Count; i++)
            {
                RunSettlement s = settlements[i];
                if (s.Kind != SettlementKind.DeepSeaCity) continue;
                float domeRadiusM = math.max(12f, _underwaterClearance.SettlementRadiusM(i));
                float distM = math.acos(math.clamp(math.dot(direction, s.Center), -1f, 1f)) * radiusM;
                if (distM <= domeRadiusM) return true;
            }

            return false;
        }

        private void UpdateUnderwaterState(float3 player)
        {
            if (_encounter == null || _underwaterLayout == null) return;

            bool hasDive = _utilityModifiers.CanDive;
            bool hasImmuneDeepSea = _utilities != null && _utilities.Contains(FieldUtility.ImmuneDeepSea);
            _encounter.SetUnderwaterUtilities(hasDive, hasImmuneDeepSea);

            // REQ: docs/design/underwater.md#3 — underwater camera distance shrinks to 0.85x.
            if (_rig != null && _rig.CameraRig != null)
            {
                float targetScale = _encounter.IsPlayerUnderwater ? UnderwaterRules.CameraDistanceScale : 1f;
                _rig.CameraRig.SetDistanceScale(targetScale);
            }

            // REQ: docs/design/underwater.md#2 — hypoxia applies 1.5 m/s upward emergency buoyancy.
            if (_encounter.IsPlayerHypoxic && _rig != null && _rig.Character != null)
            {
                _rig.Character.SetAirflow(Vector3.zero, UnderwaterRules.HypoxiaBuoyancyMps);
            }

            _underwaterFeaturesView?.Sync(_rig.Config, player, _nowMs);
            _seaIcebergView?.Sync(_rig.Config, player, _nowMs * 0.001f);
        }

        // REQ: docs/design/underwater.md#2 — oxygen gauge displayed when submerged (> 1 m) and not infinite;
        // flashes red below 25%.
        private void DrawOxygenHud()
        {
            if (_encounter == null || _encounter.PlayerOxygen == null || !_encounter.PlayerOxygen.ShouldShowHud)
            {
                return;
            }

            PlayerOxygen o2 = _encounter.PlayerOxygen;
            Vector3 worldAnchor = (Vector3)PlayerPosition() + (Vector3)_rig.Config.ToDirection(PlayerPosition()) * 2.1f;
            Vector3 sp = _rig.Camera != null ? _rig.Camera.WorldToScreenPoint(worldAnchor) : new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 1f);
            if (sp.z <= 0f) return;

            float x = sp.x + 28f;
            float y = Screen.height - sp.y - 16f;
            float w = 84f;
            float h = 12f;

            Color prev = GUI.color;
            bool flash = o2.IsLowWarning && ((_nowMs / 250L) % 2L == 0L);
            GUI.color = new Color(0.05f, 0.12f, 0.20f, 0.82f);
            GUI.Box(new Rect(x - 2f, y - 2f, w + 4f, h + 4f), GUIContent.none);

            GUI.color = o2.IsLowWarning
                ? (flash ? new Color(1f, 0.22f, 0.22f, 0.95f) : new Color(0.85f, 0.15f, 0.15f, 0.7f))
                : new Color(0.24f, 0.86f, 0.98f, 0.92f);
            GUI.Box(new Rect(x, y, w * math.saturate(o2.Ratio), h), GUIContent.none);

            GUI.color = Color.white;
            int pct = (int)math.round(o2.Ratio * 100f);
            GUI.Label(new Rect(x, y - 18f, w + 24f, 18f), "O2 " + pct + "%", _weatherLabel);
            GUI.color = prev;
        }
    }
}
