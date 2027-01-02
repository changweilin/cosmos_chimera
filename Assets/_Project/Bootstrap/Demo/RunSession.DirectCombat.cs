using System;
using Cosmimera.Combat;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.Player;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class RunSession
    {
        private bool IsDirectControlling =>
            _team != null && _team.InCombat && !_returnedToPlayer &&
            _mainId >= 0 && _mainId < _encounter.Units.Count && _encounter.Units[_mainId].IsActive;

        private int CurrentDirectTargetId() =>
            _lockedObjectId >= 0 ? Encounter.ObjectTargetId
            : _lockedTarget >= 0 ? _lockedTarget
            : CombatAi.NoTarget;

        private void UpdateDirectControlState()
        {
            bool direct = IsDirectControlling;
            _encounter.SetPlayerMasterMode(direct);
            if (_rig != null && _rig.Input != null)
            {
                _rig.Input.SuppressCharacterInput = false;
            }

            if (direct)
            {
                _combatInput?.Enable();
            }
            else
            {
                _recallHoldSeconds = 0f;
                _plusMoveArmed = false;
                _combatInput?.Disable();
                _encounter.SetPlayerBlockHeld(false, _nowMs);
            }

            if (_rig != null && _rig.CameraRig != null && _rig.Character != null)
            {
                _rig.CameraRig.SetTarget(_rig.Character.transform);
            }
        }

        private void ReadDirectCombatInput()
        {
            if (_quickWheelOpen)
            {
                ReadQuickWheelInput();
            }

            // Keyboard 1/2 are bound to Cast2/Cast3 in combat; only Gamepad D-pad left/right trigger SelectFirst/SelectSecond directly.
            if (PressedWithoutCommand(_selectFirstAction) && _selectFirstAction.activeControl?.device is Gamepad &&
                _team.Active.Count > 0)
            {
                if (_encounter.HasCharacterFollower)
                {
                    if (_encounter.ActiveLeadRole != DualLeadRole.Primary)
                    {
                        if (_encounter.TrySwitchLeadCharacter(_nowMs))
                        {
                            _mainId = _encounter.CurrentLeadUnitId;
                            _plusMoveArmed = false;
                            if (_characterAnimDriver != null) _characterAnimDriver.TriggerMoveSetSwitch();
                        }
                        else if (_encounter.LeadSwitchCooldownRemainingMs(_nowMs) > 0)
                        {
                            Toast(_copy.Ui("ui.hud.switch_cooldown"));
                        }
                    }
                }
                else if (_encounter.TrySwitchPlayerMoveSet(_team.Active[0], _nowMs))
                {
                    _mainId = _encounter.ActivePlayerMoveSetUnitId;
                    _plusMoveArmed = false;
                    if (_characterAnimDriver != null) _characterAnimDriver.TriggerMoveSetSwitch();
                }
                else if (_encounter.PlayerMoveSetSwitchRemainingMs(_nowMs) > 0)
                {
                    Toast(_copy.Ui("ui.hud.switch_cooldown"));
                }
            }

            if (PressedWithoutCommand(_selectSecondAction) && _selectSecondAction.activeControl?.device is Gamepad &&
                _team.Active.Count > 1)
            {
                if (_encounter.HasCharacterFollower)
                {
                    if (_encounter.ActiveLeadRole != DualLeadRole.Follower)
                    {
                        if (_encounter.TrySwitchLeadCharacter(_nowMs))
                        {
                            _mainId = _encounter.CurrentLeadUnitId;
                            _plusMoveArmed = false;
                            if (_characterAnimDriver != null) _characterAnimDriver.TriggerMoveSetSwitch();
                        }
                        else if (_encounter.LeadSwitchCooldownRemainingMs(_nowMs) > 0)
                        {
                            Toast(_copy.Ui("ui.hud.switch_cooldown"));
                        }
                    }
                }
                else if (_encounter.TrySwitchPlayerMoveSet(_team.Active[1], _nowMs))
                {
                    _mainId = _encounter.ActivePlayerMoveSetUnitId;
                    _plusMoveArmed = false;
                    if (_characterAnimDriver != null) _characterAnimDriver.TriggerMoveSetSwitch();
                }
                else if (_encounter.PlayerMoveSetSwitchRemainingMs(_nowMs) > 0)
                {
                    Toast(_copy.Ui("ui.hud.switch_cooldown"));
                }
            }

            if (_switchAction.WasPressedThisFrame() && _team.Active.Count > 1)
            {
                if (_switchAction.activeControl?.device is Gamepad)
                {
                    _commandChordConsumedWhileHeld = true;
                }
                if (_encounter.HasCharacterFollower)
                {
                    if (_encounter.TrySwitchLeadCharacter(_nowMs))
                    {
                        _mainId = _encounter.CurrentLeadUnitId;
                        _plusMoveArmed = false;
                        if (_characterAnimDriver != null) _characterAnimDriver.TriggerMoveSetSwitch();
                    }
                    else if (_encounter.LeadSwitchCooldownRemainingMs(_nowMs) > 0)
                    {
                        Toast(_copy.Ui("ui.hud.switch_cooldown"));
                    }
                }
                else
                {
                    int otherId = _mainId == _team.Active[0] ? _team.Active[1] : _team.Active[0];
                    if (_encounter.TrySwitchPlayerMoveSet(otherId, _nowMs))
                    {
                        _mainId = _encounter.ActivePlayerMoveSetUnitId;
                        _plusMoveArmed = false;
                        if (_characterAnimDriver != null) _characterAnimDriver.TriggerMoveSetSwitch();
                    }
                    else if (_encounter.PlayerMoveSetSwitchRemainingMs(_nowMs) > 0)
                    {
                        Toast(_copy.Ui("ui.hud.switch_cooldown"));
                    }
                }
            }

            if (PressedWithoutCommand(_cycleTargetAction))
            {
                CycleTarget();
            }

            bool shiftTapRoll = _rig != null && _rig.Input != null && _rig.Input.ConsumeTapRoll();
            bool padRoll = _rollAction.WasPressedThisFrame() &&
                _rollAction.activeControl?.device is Gamepad && !_commandModifierAction.IsPressed();
            if (shiftTapRoll || padRoll)
            {
                _rollRequested = true;
            }

            if (_overloadAction.WasPressedThisFrame())
            {
                _overloadRequested = true;
            }

            if (_abandonAction.WasPressedThisFrame())
            {
                RequestAbandon();
            }

            bool blockHeld = _blockAction != null && _blockAction.IsPressed() &&
                (!(_blockAction.activeControl?.device is Gamepad) || !_commandModifierAction.IsPressed());
            _encounter.SetPlayerBlockHeld(blockHeld, _nowMs);

            if (!_quickWheelOpen && _combatCaptureAction != null && PressedWithoutCommand(_combatCaptureAction))
            {
                TryCapture();
            }

            if (!_quickWheelOpen && _plusMoveAction != null && PressedWithoutCommand(_plusMoveAction))
            {
                TogglePlusMoveArmed();
            }

            if (!_quickWheelOpen && _castActions != null)
            {
                OverloadGauge overloadGauge = _encounter.PlayerOverloadGauge;
                bool overloadActive = _mainId >= 0 && _mainId < _encounter.Units.Count &&
                    _encounter.Units[_mainId].Combatant.IsOverloaded;
                if (_plusMoveArmed && (overloadActive || overloadGauge == null || overloadGauge.AvailableSegments <= 0))
                {
                    _plusMoveArmed = false;
                }

                int targetId = CurrentDirectTargetId();
                float3 playerPos = PlayerPosition();
                float3 playerFwd = _rig != null && _rig.Character != null
                    ? (float3)_rig.Character.transform.forward
                    : new float3(0f, 0f, 1f);
                bool plusArmed = _plusMoveArmed;
                bool blockedByHud = _castActions[0].activeControl?.device is Mouse &&
                    _hud != null && _hud.IsPointerOverInteractiveButton;
                if (!blockedByHud && PressedWithoutCommand(_castActions[0]))
                {
                    TriggerPlayerCast(0, targetId, playerPos, playerFwd, plusArmed);
                }

                for (int s = 1; s < _castActions.Length; s++)
                {
                    if (_castActions[s].WasPressedThisFrame())
                    {
                        TriggerPlayerCast(s, targetId, playerPos, playerFwd, plusArmed);
                    }
                }
            }

            if (_supportModeAction != null && PressedWithoutCommand(_supportModeAction))
            {
                CycleSupportMode();
            }

            if (_quickWheelAction != null && PressedWithoutCommand(_quickWheelAction))
            {
                _quickWheelOpen = !_quickWheelOpen;
                _quickWheelIndex = 0;
            }

            if (_returnToPlayerAction != null)
            {
                if (_returnToPlayerAction.activeControl?.device is Gamepad)
                {
                    if (_returnToPlayerAction.WasPressedThisFrame())
                    {
                        ReturnToPlayerInCombat();
                    }
                }
                else if (_returnToPlayerAction.IsPressed())
                {
                    _recallHoldSeconds += Time.deltaTime;
                    if (_recallHoldSeconds >= 0.45f)
                    {
                        _recallHoldSeconds = 0f;
                        ReturnToPlayerInCombat();
                    }
                }
                else
                {
                    _recallHoldSeconds = 0f;
                }
            }
        }

        private void CycleSupportMode()
        {
            SupportMode next = (SupportMode)(((int)_encounter.SupportMode + 1) % 4);
            _encounter.SetSupportMode(next);
            if (next == SupportMode.FocusAllOut || next == SupportMode.FreeAllOut)
            {
                _characterAnimDriver?.TriggerCommandAttack();
            }
            else
            {
                _characterAnimDriver?.TriggerCommandPoint();
            }
            string label = next switch
            {
                SupportMode.Free => "自由",
                SupportMode.Focus => "集火",
                SupportMode.FreeAllOut => "自由(猛攻)",
                SupportMode.FocusAllOut => "集火(猛攻)",
                _ => next.ToString(),
            };
            Toast($"支援模式：{label}");
        }

        // REQ: controls.md#戰鬥層 (GD-03) — tap RB / Left Alt toggles next cast as a Plus Move without 3-key chording.
        private void TogglePlusMoveArmed()
        {
            if (!IsDirectControlling || _encounter == null || _mainId < 0 || _mainId >= _encounter.Units.Count)
            {
                _plusMoveArmed = false;
                return;
            }

            if (_encounter.Units[_mainId].Combatant.IsOverloaded)
            {
                _plusMoveArmed = false;
                return;
            }

            if (_plusMoveArmed)
            {
                _plusMoveArmed = false;
                return;
            }

            OverloadGauge gauge = _encounter.PlayerOverloadGauge;
            if (gauge != null && gauge.AvailableSegments > 0)
            {
                _plusMoveArmed = true;
            }
            else
            {
                Toast("超載量表不足（需 1 格）");
            }
        }

        private void TriggerPlayerCast(int slot, int targetId, float3 playerPos, float3 playerFwd, bool requestPlusMove = false)
        {
            if (_rig != null && _rig.Character != null &&
                _rig.Character.PrepareActionFromCrouch(PostureActionKind.Attack, _nowMs))
            {
                _characterAnimDriver?.TriggerStandUp();
                _pendingCastSlot = slot;
                _pendingCastTargetId = targetId;
                _pendingCastPlusMove = requestPlusMove;
                if (requestPlusMove)
                {
                    _plusMoveArmed = false;
                }
                return;
            }

            bool accepted = _encounter.TryPlayerCast(slot, targetId, playerPos, playerFwd, _nowMs, requestPlusMove);
            if (accepted && requestPlusMove)
            {
                _plusMoveArmed = false;
            }
        }

        private void ReturnToPlayerInCombat()
        {
            _quickWheelOpen = false;
            _pendingCastSlot = -1;
            _pendingCastPlusMove = false;
            _plusMoveArmed = false;
            _pendingCaptureAfterStandUp = false;
            for (int i = _team.Active.Count - 1; i >= 0; i--)
            {
                _encounter.Unfield(_team.Active[i]);
            }

            _team.RecallAll(_nowMs);
            _mainId = CombatAi.NoTarget;
            _returnedToPlayer = true;
            UpdateDirectControlState();
            _characterAnimDriver?.TriggerRecall();
            Toast("已收回追隨者（可自由行動或投擲收服一般／菁英宙獸）");
        }

        private void ReadQuickWheelInput()
        {
            if (_menuCancel.WasPressedThisFrame())
            {
                _quickWheelOpen = false;
                return;
            }

            int reserveCount = 0;
            foreach (int id in _team.Pool)
            {
                if (!In(_team.Active, id) && !_encounter.Units[id].Combatant.IsFainted && !_team.IsRetired(id))
                {
                    reserveCount++;
                }
            }

            if (reserveCount == 0)
            {
                return;
            }

            if (_menuUp.WasPressedThisFrame())
            {
                _quickWheelIndex = (_quickWheelIndex - 1 + reserveCount) % reserveCount;
            }

            if (_menuDown.WasPressedThisFrame())
            {
                _quickWheelIndex = (_quickWheelIndex + 1) % reserveCount;
            }

            if (_menuSubmit.WasPressedThisFrame())
            {
                int idx = 0;
                foreach (int id in _team.Pool)
                {
                    if (In(_team.Active, id) || _encounter.Units[id].Combatant.IsFainted || _team.IsRetired(id))
                    {
                        continue;
                    }

                    if (idx == _quickWheelIndex)
                    {
                        if (_team.Switch(_mainId, id, _nowMs) == TeamResult.Ok)
                        {
                            float3 at = _encounter.Units[_mainId].Position;
                            _encounter.Unfield(_mainId);
                            _encounter.Field(id, _rig.Config.ToDirection(at), true, _nowMs);
                            _mainId = id;
                            UpdateDirectControlState();
                        }
                        else
                        {
                            Toast(_copy.Ui("ui.hud.switch_cooldown"));
                        }

                        _quickWheelOpen = false;
                        break;
                    }

                    idx++;
                }
            }
        }

        // REQ: combat-feel.md#BOSS-戰加強 名牌與頂部大血條. The trial final (trainer-battles.md#地形試煉) takes precedence: its
        // boss is trainer-owned, so it never appears in _wild, and the trial master's bench is shown under the bar.
        // The trial boss of an active final battle, with the master's bench size and how many of it still stand.
        private EncounterUnit TrialFinalBoss(out int bench, out int benchAlive)
        {
            bench = 0;
            benchAlive = 0;
            if (_trial == null || _trial.TrainerId < 0)
            {
                return null;
            }

            EncounterUnit boss = null;
            foreach (int id in _trial.FinalUnits)
            {
                EncounterUnit u = _encounter.Units[id];
                if (u.IsTrialBoss)
                {
                    boss = u;
                    continue;
                }

                bench++;
                benchAlive += u.Combatant.IsFainted ? 0 : 1;
            }

            return boss;
        }
    }
}
