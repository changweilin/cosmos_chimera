using Cosmimera.Bootstrap.Demo.UI;
using Cosmimera.Lobby;
using Cosmimera.Save;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class RunSession
    {
        private CreatureBoxView _creatureBox;
        private InputAction _boxAction;

        internal bool IsCreatureBoxOpen => _creatureBox != null;

        /// <summary>True when the player is currently standing inside any inhabited settlement.</summary>
        /// <remarks>Pre: none. Post: false if rig/layout absent, else checks surface clearance and 3D settlement bounds (incl. SkyIsland/DeepSea). Side effects: none.</remarks>
        internal bool IsPlayerInInhabitedSettlement()
        {
            if (_rig == null || _layout == null)
            {
                return false;
            }

            float3 playerPos = PlayerPosition();
            float3 playerDir = _rig.Config.ToDirection(playerPos);
            if (_clearance != null && _clearance.IsInsideSettlement(playerDir, 0f))
            {
                return true;
            }

            for (int i = 0; i < _layout.Settlements.Count; i++)
            {
                if (IsWithinSettlement(_layout.Settlements[i], playerPos))
                {
                    return true;
                }
            }

            if (_setup != null && _setup.IsHomesteadPlanet && IsPlayerInHomesteadSafeZone())
            {
                return true;
            }

            return false;
        }

        internal string CurrentSafeZoneSettlementName()
        {
            if (_rig == null || _layout == null)
            {
                return string.Empty;
            }

            float3 playerPos = PlayerPosition();
            float3 playerDir = _rig.Config.ToDirection(playerPos);
            int nearestIdx = -1;
            float bestDist = float.MaxValue;
            for (int i = 0; i < _layout.Settlements.Count; i++)
            {
                RunSettlement s = _layout.Settlements[i];
                if (!LayoutClearance.IsInhabited(s.Kind)) continue;
                float dist = math.distance(playerDir, s.Center) * _rig.Config.Radius;
                if (dist < bestDist && (IsWithinSettlement(s, playerPos) || (_clearance != null && _clearance.IsInsideSettlement(playerDir, 0f))))
                {
                    bestDist = dist;
                    nearestIdx = i;
                }
            }

            if (nearestIdx >= 0)
            {
                return SettlementDisplayName(_layout.Settlements[nearestIdx]);
            }

            if (_setup != null && _setup.IsHomesteadPlanet)
            {
                HomesteadPlanet h = _setup.Services?.Save?.FindHomestead(_setup.HomesteadId);
                if (h != null) return h.DisplayName;
            }

            return string.Empty;
        }

        internal CreatureBoxAccessRefusal EvaluateCreatureBoxAccess()
        {
            bool inCombat = _team != null && _team.InCombat;
            bool inTrainerBattle = _encounter != null && (_encounter.HasActiveTrainerBattle || _activeEncounterTrainerId >= 0);
            bool inIndoorDungeon = _trial != null && _trial.Inside;
            return CreatureBoxSafeZoneRules.EvaluateAccess(
                IsPlayerInInhabitedSettlement(),
                inCombat,
                inTrainerBattle,
                inIndoorDungeon,
                _setup != null && _setup.IsBeginnerQuest);
        }

        internal bool IsPlayerInSafeZone() => EvaluateCreatureBoxAccess() == CreatureBoxAccessRefusal.None;

        internal bool TryOpenCreatureBox()
        {
            if (_creatureBox != null) return true;
            if (_setup?.Services == null || !_started || _ended || _interactTarget >= 0 || _serviceOverlayOpen)
            {
                return false;
            }

            CreatureBoxAccessRefusal refusal = EvaluateCreatureBoxAccess();
            if (refusal != CreatureBoxAccessRefusal.None)
            {
                Toast(_copy.Ui("ui.box.refusal." + refusal));
                return false;
            }

            if (_journal != null)
            {
                CloseJournal();
            }

            _previousTimeScale = Time.timeScale;
            _previousPlayerInput = _rig.Input.enabled;
            _previousCursorLock = Cursor.lockState;
            _previousCursorVisible = Cursor.visible;
            _rig.Input.enabled = false;
            _rig.Character.SetInput(Vector2.zero, _rig.Character.Facing, false, false);
            _rollRequested = false;
            _overloadRequested = false;
            _abandonArmedUntilMs = -1;
            _runInput.Disable();
            _menuInput.Enable();
            Time.timeScale = 0;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            _creatureBox = new CreatureBoxView(
                _setup.Services,
                _copy,
                CurrentSafeZoneSettlementName(),
                CommitCreatureBoxSave,
                () => RefreshLiveLoadoutFromSave(fromSafeZone: true),
                CloseCreatureBox);
            return true;
        }

        private (bool ok, string error) CommitCreatureBoxSave(LobbySave candidate)
        {
            if (_setup?.Services == null)
            {
                return (false, _copy.Ui("ui.lobby.save_failed"));
            }

            bool ok = _setup.Services.CommitSave(candidate, out string err);
            if (ok)
            {
                RefreshLiveLoadoutFromSave(fromSafeZone: true);
            }
            return (ok, err);
        }

        internal void CloseCreatureBox()
        {
            if (_creatureBox == null) return;
            _creatureBox.Dispose();
            _creatureBox = null;
            Time.timeScale = _previousTimeScale;
            Cursor.lockState = _previousCursorLock;
            Cursor.visible = _previousCursorVisible;
            _menuInput?.Disable();
            if (_rig?.Input != null) _rig.Input.enabled = _previousPlayerInput;
            if (isActiveAndEnabled && !_ended) _runInput?.Enable();
        }

        private bool ReadCreatureBoxInput()
        {
            if (_creatureBox != null)
            {
                if ((_menuCancel != null && _menuCancel.WasPressedThisFrame()) ||
                    (!_creatureBox.EditingText && _boxAction != null && _boxAction.WasPressedThisFrame() &&
                     _boxAction.activeControl?.device is Keyboard))
                {
                    CloseCreatureBox();
                }
                else
                {
                    _creatureBox.ReadInput(_menuInput);
                }
                return true;
            }

            if (_journal == null && _interactTarget < 0 && _boxAction != null && _boxAction.WasPressedThisFrame())
            {
                TryOpenCreatureBox();
                return true;
            }

            return false;
        }
    }
}
