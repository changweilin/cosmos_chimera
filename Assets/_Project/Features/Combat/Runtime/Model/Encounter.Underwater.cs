using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.WorldGen;
using Unity.Mathematics;

namespace Cosmimera.Combat
{
    public sealed partial class Encounter
    {
        private UnderwaterLayout _underwaterLayout;
        private Func<float3, float> _waterDepthAt;
        private Func<float3, bool> _inSafeBubbleAt;
        private PlayerOxygen _playerOxygen;
        private bool _underwaterHasDive;
        private bool _underwaterHasImmuneDeepSea;
        private long[] _ventLastEruptCycle;

        /// <summary>Player oxygen tank (non-null once <see cref="AttachUnderwater"/> is called).</summary>
        /// <remarks>Pre: none. Post: null before AttachUnderwater, non-null after. Side effects: none.</remarks>
        public PlayerOxygen PlayerOxygen => _playerOxygen;

        /// <summary>True when the player is currently submerged deeper than 1 m.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsPlayerUnderwater => _playerOxygen != null && _playerOxygen.IsSubmerged;

        /// <summary>True when the player is currently suffering hypoxia (0 oxygen underwater).</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsPlayerHypoxic => _playerOxygen != null && _playerOxygen.IsHypoxic;

        /// <summary>Attaches rule-layer underwater exploration, oxygen, combat modifiers, and seafloor features (P3-23).</summary>
        /// <remarks>
        /// REQ: docs/design/underwater.md.
        /// Pre: layout != null; waterDepthAt != null; called at most once before the first Tick.
        /// Post: subsequent Ticks simulate oxygen drain/recovery, hypoxia damage, DeepSeaVent eruptions, KelpForest
        ///       stealth cover, terrestrial creature speed penalty, and Fire/Thunder underwater combat modifiers.
        /// Side effects: stores layout/predicates and allocates PlayerOxygen and vent cycle tracker.
        /// </remarks>
        public void AttachUnderwater(
            UnderwaterLayout layout,
            Func<float3, float> waterDepthAt,
            Func<float3, bool> inSafeBubbleAt = null,
            bool hasDive = false,
            bool hasImmuneDeepSea = false)
        {
            Contract.Requires(layout != null && waterDepthAt != null, "layout and waterDepthAt must not be null");
            Contract.Requires(_underwaterLayout == null, "underwater already attached");
            Contract.Requires(_lastTickMs == long.MinValue, "attach before the first Tick");

            _underwaterLayout = layout;
            _waterDepthAt = waterDepthAt;
            _inSafeBubbleAt = inSafeBubbleAt;
            _underwaterHasDive = hasDive;
            _underwaterHasImmuneDeepSea = hasImmuneDeepSea;
            _playerOxygen = new PlayerOxygen();
            _ventLastEruptCycle = new long[layout.Features.Count];
            for (int i = 0; i < _ventLastEruptCycle.Length; i++)
            {
                _ventLastEruptCycle[i] = -1L;
            }
        }

        /// <summary>Updates party underwater life-skill flags (<c>dive</c>, <c>immune_deep_sea</c>).</summary>
        /// <remarks>Pre: none. Post: flags apply on the next Tick. Side effects: updates flags.</remarks>
        public void SetUnderwaterUtilities(bool hasDive, bool hasImmuneDeepSea)
        {
            _underwaterHasDive = hasDive;
            _underwaterHasImmuneDeepSea = hasImmuneDeepSea;
        }

        /// <summary>True when world position <paramref name="worldPos"/> is underwater deeper than 1 m.</summary>
        /// <remarks>Pre: none. Post: false when underwater is not attached or depth &lt;= 1 m. Side effects: none.</remarks>
        public bool IsPositionUnderwater(float3 worldPos)
        {
            if (_waterDepthAt == null) return false;
            return _waterDepthAt(_planet.ToDirection(worldPos)) > UnderwaterRules.SubmergedDepthThresholdM;
        }

        private float UnderwaterCreatureMoveSpeedScale(EncounterUnit u, float3 direction)
        {
            if (_waterDepthAt == null) return 1f;
            if (_waterDepthAt(direction) <= UnderwaterRules.SubmergedDepthThresholdM) return 1f;
            bool adapted = UnderwaterCombatRules.IsAquaticAdapted(u.Def, false, false, false);
            return UnderwaterCombatRules.CreatureMoveSpeedPermille(true, adapted) / 1000f;
        }

        private bool IsInKelpCover(float3 direction) =>
            _underwaterLayout != null && _underwaterLayout.IsInKelpForest(direction, _planet.Radius);

        private void StepUnderwater(long previousMs, long nowMs, float3 playerPosition)
        {
            if (_underwaterLayout == null || _waterDepthAt == null || _playerOxygen == null) return;

            int dtMs = previousMs < 0 ? 0 : (int)math.clamp(nowMs - previousMs, 0L, 10_000L);
            float3 playerDir = _planet.ToDirection(playerPosition);
            if (_hazardRooms?.Dungeon.TerrainId == "deep_sea" && _hazardRooms.RoomAt(playerDir) >= 0)
            {
                _playerOxygen.Step(dtMs, _waterDepthAt(playerDir), _underwaterHasDive, true, true);
                return;
            }
            float playerDepth = _waterDepthAt(playerDir);
            bool inBubble = (_inSafeBubbleAt != null && _inSafeBubbleAt(playerDir)) ||
                            _underwaterLayout.IsInVentBubbleColumn(playerDir, _planet.Radius);

            int hypoxiaTicks = _playerOxygen.Step(dtMs, playerDepth, _underwaterHasDive, _underwaterHasImmuneDeepSea, inBubble);
            if (hypoxiaTicks > 0 && _player != null && !_player.IsDowned && !IsInSafeSettlement(playerPosition, PlayerBodyRadiusM))
            {
                for (int t = 0; t < hypoxiaTicks && !_player.IsDowned; t++)
                {
                    int amount = (int)(((long)PlayerDamageBasisMaxHp() * UnderwaterRules.HypoxiaDamagePermillePerS + 500) / 1000);
                    int dealt = _player.ApplyDamage(math.max(1, amount), nowMs);
                    _events.Add(new EncounterEvent(EncounterEventKind.WeatherHazard, NoSource, PlayerCharacterId, 0, dealt));
                    if (_player.IsDowned)
                    {
                        _events.Add(new EncounterEvent(EncounterEventKind.PlayerDowned, NoSource, PlayerCharacterId, 0, 0));
                    }
                }
            }

            // DeepSeaVent periodic thermal eruptions (15 s cycle, 8% MaxHP Fire/Water damage).
            IReadOnlyList<UnderwaterFeature> features = _underwaterLayout.Features;
            for (int i = 0; i < features.Count; i++)
            {
                UnderwaterFeature f = features[i];
                if (f.Kind != UnderwaterFeatureKind.DeepSeaVent) continue;
                GeothermalPhase phase = UnderwaterRules.VentPhaseAt(f, nowMs, out long cycle);
                if (phase == GeothermalPhase.Erupting && _ventLastEruptCycle[i] != cycle)
                {
                    _ventLastEruptCycle[i] = cycle;
                    ResolveDeepSeaVentEruption(f, nowMs);
                }
            }
        }

        private void ResolveDeepSeaVentEruption(in UnderwaterFeature f, long nowMs)
        {
            float3 playerDir = _planet.ToDirection(_playerCenter);
            bool playerHit = _player != null && !_player.IsDowned && !IsInSafeSettlement(_playerCenter, PlayerBodyRadiusM) &&
                UnderwaterRules.Contains(f, playerDir, _planet.Radius, PlayerBodyRadiusM);
            int selectedId = SelectedPlayerUnitId();

            for (int i = 0; i < _units.Count; i++)
            {
                EncounterUnit u = _units[i];
                if (!u.IsActive || IsInSafeSettlement(u.Position, u.CollisionRadiusM)) continue;
                if (!UnderwaterRules.Contains(f, _planet.ToDirection(u.Position), _planet.Radius, u.BodyRadiusM)) continue;
                if (playerHit && u.Id == selectedId) continue;

                int fireResist = u.Combatant.EffectiveResistPercent(Element.Fire, nowMs);
                int waterResist = u.Combatant.EffectiveResistPercent(Element.Water, nowMs);
                Element elem = fireResist >= waterResist ? Element.Fire : Element.Water;
                int dealt = u.Combatant.ReceiveEnvironmentDamage(elem, UnderwaterRules.VentDamagePermille, nowMs);
                ScorchEvents(u, dealt, nowMs);
            }

            if (playerHit)
            {
                ScorchPlayer(UnderwaterRules.VentDamagePermille, nowMs);
            }
        }
    }
}
