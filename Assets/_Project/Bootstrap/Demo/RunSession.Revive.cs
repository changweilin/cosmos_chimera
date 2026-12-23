using System;
using Cosmimera.Bootstrap.Demo.UI;
using Cosmimera.Combat;
using Cosmimera.GameData;
using Cosmimera.Player;
using Cosmimera.WorldGen;
using Unity.Mathematics;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class RunSession
    {
        // REQ: docs/design/combat.md#召喚與輪替 (D0-R1, Q-C36) — fainted creatures remain fainted for the run until
        // revived via consumable item, settlement healer NPC, or campfire/hot spring.
        private const float HealerInteractRadiusM = 4.5f;
        private const float CampfireInteractRadiusM = 6.0f;
        private int _reviveSalveStock = 2;

        internal int ReviveSalveCountForTests => _reviveSalveStock;

        internal int ActivePartyUnitForTests => _partyUnits.Count > 0 ? _partyUnits[0] : -1;

        internal void FaintUnitForTests(int unitId)
        {
            if (_encounter.Units[unitId].Fielded)
            {
                _encounter.Unfield(unitId);
            }

            _encounter.RestoreUnitHp(unitId, 0);
        }

        internal void TeleportPlayerForTests(float3 direction)
        {
            _rig.Character.Teleport(_rig.Config.ToWorld(direction, _surface.GroundAltitude(direction) + 1f));
            _rig.CameraRig.ResetOrbit();
        }

        internal ReviveResult TryUseReviveConsumableForTests(int unitId, out string message) =>
            TryUseReviveConsumable(unitId, out message);

        internal bool TryFieldReviveInteractForTests(out ReviveSource source, out int revivedCount) =>
            TryFieldReviveInteract(out source, out revivedCount);

        private void DrawReviveConsumables(AdventurePanel ui)
        {
            if (_encounter == null)
            {
                return;
            }

            PlanetSize tier = CurrentPlanetSize();
            bool inCombat = _team != null && _team.InCombat;
            int pct = ReviveRules.RecoveryPercent(tier, inCombat);
            long cdMs = _encounter.ReviveCooldownRemainingMs(_nowMs);
            string cdNote = inCombat && cdMs > 0 ? $" · 冷卻 {(cdMs + 999) / 1000}s" : string.Empty;
            string combatNote = inCombat ? "（戰鬥中減半）" : string.Empty;

            ui.Label($"昏厥復甦藥劑 ×{_reviveSalveStock} · 回復 {pct}% HP{combatNote}{cdNote}");
            bool anyFainted = false;
            foreach (int id in _partyUnits)
            {
                EncounterUnit u = _encounter.Units[id];
                if (!u.Combatant.IsFainted)
                {
                    continue;
                }

                anyFainted = true;
                bool canUse = _reviveSalveStock > 0 && (!inCombat || cdMs <= 0);
                if (ui.Button($"復甦 {_copy.Name(u.Def.Id)} (+{pct}% HP)", canUse))
                {
                    TryUseReviveConsumable(id, out string msg);
                    ui.Message = msg;
                    UnityEngine.GUIUtility.ExitGUI();
                }
            }

            if (!anyFainted && _reviveSalveStock > 0)
            {
                ui.Label("目前沒有昏厥中的夥伴。");
            }
        }

        private ReviveResult TryUseReviveConsumable(int unitId, out string message)
        {
            if (_encounter == null)
            {
                message = "目前無法使用復甦道具。";
                return ReviveResult.InvalidUnit;
            }

            if (_reviveSalveStock <= 0)
            {
                message = "昏厥復甦藥劑已用盡。";
                return ReviveResult.InvalidUnit;
            }

            bool inCombat = _team != null && _team.InCombat;
            PlanetSize tier = CurrentPlanetSize();
            ReviveResult result = _encounter.TryRevive(unitId, ReviveSource.ConsumableItem, tier, inCombat, _nowMs);
            if (result == ReviveResult.OnCooldown)
            {
                long remainSec = (_encounter.ReviveCooldownRemainingMs(_nowMs) + 999) / 1000;
                message = $"戰鬥中復甦道具冷卻中（剩餘 {remainSec} 秒）。";
                Toast(message);
                return result;
            }

            if (result != ReviveResult.Ok)
            {
                message = result == ReviveResult.NotFainted ? "該宙獸並未昏厥。" : "無法對該目標使用復甦道具。";
                return result;
            }

            _reviveSalveStock--;
            _team?.TryClearRetired(unitId);
            if (_rig != null && _rig.Character != null &&
                _rig.Character.PrepareActionFromCrouch(PostureActionKind.UseItem, _nowMs))
            {
                _characterAnimDriver?.TriggerStandUp();
            }

            _characterAnimDriver?.TriggerUseItemOther();
            CaptureLivePartyHpSnapshot();
            EncounterUnit revived = _encounter.Units[unitId];
            int pct = ReviveRules.RecoveryPercent(tier, inCombat);
            message = $"已使用復甦藥劑：{_copy.Name(revived.Def.Id)} 回復 {pct}% HP！";
            Toast(message);
            return ReviveResult.Ok;
        }

        private bool TryFieldReviveInteract() => TryFieldReviveInteract(out _, out _);

        private bool TryFieldReviveInteract(out ReviveSource source, out int revivedCount)
        {
            source = ReviveSource.ConsumableItem;
            revivedCount = 0;
            if (_encounter == null || _rig == null || (_team != null && _team.InCombat))
            {
                return false;
            }

            float3 playerDir = _rig.Config.ToDirection(PlayerPosition());
            float radius = _rig.Config.Radius;

            if (IsNearSettlementHealer(playerDir, radius))
            {
                source = ReviveSource.NpcHeal;
                revivedCount = ReviveAllFaintedParty(ReviveSource.NpcHeal, CurrentPlanetSize(), healLiving: true);
                _characterAnimDriver?.TriggerUseItemOther();
                Toast(revivedCount > 0
                    ? $"聚落治療師救治了 {revivedCount} 隻昏厥宙獸並恢復全隊體力！"
                    : "聚落治療師替全隊恢復了體力！");
                return true;
            }

            if (FindFirstFaintedPartyUnit() >= 0 && IsNearCampfireOrHotSpring(playerDir, radius))
            {
                source = ReviveSource.CampfireOrSpring;
                PlanetSize tier = CurrentPlanetSize();
                revivedCount = ReviveAllFaintedParty(ReviveSource.CampfireOrSpring, tier, healLiving: false);
                if (revivedCount > 0)
                {
                    _characterAnimDriver?.TriggerFieldDeploy();
                    int pct = ReviveRules.RecoveryPercent(tier, inCombat: false);
                    Toast($"營火／溫泉復甦：已救起 {revivedCount} 隻昏厥宙獸（{pct}% HP）！");
                    return true;
                }
            }

            return false;
        }

        private bool IsNearSettlementHealer(float3 playerDir, float radius)
        {
            if (_populace == null || _populace.Residents == null)
            {
                return false;
            }

            for (int i = 0; i < _populace.Residents.Count; i++)
            {
                RunResident r = _populace.Residents[i];
                if (r.Role != NpcRole.Healer)
                {
                    continue;
                }

                if (math.distance(playerDir, r.Direction) * radius <= HealerInteractRadiusM)
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsNearCampfireOrHotSpring(float3 playerDir, float radius)
        {
            if (_plan != null &&
                (math.distance(playerDir, StartAnchorDirection()) * radius <= CampfireInteractRadiusM ||
                 math.distance(playerDir, _plan.LandingDirection) * radius <= CampfireInteractRadiusM))
            {
                return true;
            }

            if (_geothermalLayout != null && _geothermalLayout.Features != null)
            {
                float springReach = GeothermalRules.HotSpringRadiusM + 1.0f;
                for (int i = 0; i < _geothermalLayout.Features.Count; i++)
                {
                    GeothermalFeature f = _geothermalLayout.Features[i];
                    if (f.Kind == GeothermalKind.HotSpring &&
                        math.distance(playerDir, f.Center) * radius <= springReach)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private int ReviveAllFaintedParty(ReviveSource source, PlanetSize tier, bool healLiving)
        {
            int revived = 0;
            foreach (int id in _partyUnits)
            {
                Combatant c = _encounter.Units[id].Combatant;
                if (c.IsFainted)
                {
                    if (_encounter.TryRevive(id, source, tier, inCombat: false, _nowMs) == ReviveResult.Ok)
                    {
                        _team?.TryClearRetired(id);
                        revived++;
                    }
                }
                else if (healLiving)
                {
                    c.HealByPercent(100, _nowMs);
                }
            }

            if (healLiving)
            {
                _vitals?.Revive(_nowMs);
            }

            CaptureLivePartyHpSnapshot();
            return revived;
        }
    }
}
