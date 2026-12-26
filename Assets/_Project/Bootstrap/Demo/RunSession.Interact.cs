using System.Collections.Generic;
using Cosmimera.Combat;
using Cosmimera.GameData;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Cosmimera.Bootstrap.Demo
{
    public sealed partial class RunSession
    {
        private void OpenInteract()
        {
            if (TryBeginnerVillageInteract() || TryLobbyGatekeeperInteract() || TrySingularityDomeInteract() ||
                TryStoryStrongholdsInteract() || TryCradleLandmarkInteract() || TryMainWorldNpcInteract() ||
                TryFieldReviveInteract() || TryStarRiftInteract() || TryTrialInteract() ||
                TryTunnelInteract() || TryLandmarkInteract() || TryResidentOrRoadCampInteract())
            {
                return;
            }

            if (TryAdvanceBeginnerDialogue())
            {
                return;
            }

            int id = _encounter.NearestInteractable(PlayerPosition());
            if (id < 0)
            {
                if (_trainers != null && (_team == null || !_team.InCombat) && !_encounter.HasActiveTrainerBattle &&
                    !HasActiveBeginnerTrainerBattle && _activeEncounterTrainerId < 0)
                {
                    int trainerIdx = _trainers.NearestInteractable(_rig.Config.ToDirection(PlayerPosition()),
                        _rig.Config.Radius);
                    if (trainerIdx >= 0)
                    {
                        StartWanderingTrainerBattle(trainerIdx);
                    }
                }

                return;
            }

            _interactTarget = id;
            NotifyBeginnerAdventureControl();
            _interactable = -1;
            _interactChoice = InteractChoice.Observe;
            _observeText = null;
            _menuInput.Enable();
            // Disabling the driver stops reading the stick, but the motor keeps its last input; zero it so the character
            // does not keep walking while the menu is up.
            _rig.Input.enabled = false;
            _rig.Character.SetInput(Vector2.zero, _rig.Character.Facing, false, false);
        }

        private void CloseInteract()
        {
            _interactTarget = -1;
            _observeText = null;
            _menuInput.Disable();
            _rig.Input.enabled = true;
        }

        private void ReadInteractMenu()
        {
            if (_menuCancel.WasPressedThisFrame() ||
                (_interactAction.WasPressedThisFrame() && _interactAction.activeControl?.device is Keyboard))
            {
                CloseInteract();
                return;
            }

            if (_menuUp.WasPressedThisFrame())
            {
                _interactChoice = (InteractChoice)(((int)_interactChoice + 3) % 4);
            }

            if (_menuDown.WasPressedThisFrame())
            {
                _interactChoice = (InteractChoice)(((int)_interactChoice + 1) % 4);
            }

            if (_menuSubmit.WasPressedThisFrame())
            {
                ChooseInteract(_interactChoice);
            }
        }

        private void ChooseInteract(InteractChoice choice)
        {
            int id = _interactTarget;
            EncounterUnit u = _encounter.Units[id];
            switch (choice)
            {
                case InteractChoice.Observe:
                    _observeText = ObserveText(u);
                    return;
                case InteractChoice.Provoke:
                    // REQ: equals Provoke (works on timid too); locking it lets Focus and the marker follow the fight.
                    CloseInteract();
                    _encounter.Provoke(id);
                    _lockedTarget = id;
                    _lockedObjectId = -1;
                    _characterAnimDriver?.TriggerCommandPoint();
                    return;
                case InteractChoice.Pet:
                    if (_encounter.IsConfrontationStandoff(id))
                    {
                        CloseInteract();
                        _encounter.JoinConfrontation(id);
                        return;
                    }
                    // Q-D2 (decided 2026-11-10): petting has no rule effect.
                    CloseInteract();
                    _characterAnimDriver?.TriggerPet(PetSizeIndex(u.Def.SizeClass));
                    Toast(_copy.Ui("ui.interact.pet_reaction").Replace("{target}", _copy.Name(u.Def.Id)));
                    return;
                default:
                    CloseInteract();
                    return;
            }
        }

        private string ObserveText(EncounterUnit u)
        {
            var elements = new List<string>(u.Def.Mastery.Count);
            foreach (ElementValue ev in u.Def.Mastery)
            {
                elements.Add(_copy.Element(ev.Element.ToString()));
            }

            return _copy.Ui("ui.interact.observe_detail")
                .Replace("{species}", _copy.Name(u.Def.Id))
                .Replace("{stage}", _copy.Ui("ui.stage." + u.Def.Stage.ToString().ToLowerInvariant()))
                .Replace("{element}", string.Join("/", elements))
                .Replace("{habit}", _copy.Ui("ui.habit." + u.Individual.Habit.ToString().ToLowerInvariant()))
                .Replace("{niche}", _copy.Ui("ui.niche." + u.Individual.Niche.Id))
                .Replace("{level}", u.Level.ToString());
        }

        private static int PetSizeIndex(CreatureSizeClass size) => size switch
        {
            CreatureSizeClass.XS => 0,
            CreatureSizeClass.S => 1,
            CreatureSizeClass.M => 2,
            CreatureSizeClass.L => 3,
            CreatureSizeClass.XL => 4,
            _ => 2,
        };

        private string BindingLabel(InputAction action) => _inputHints.BindingLabel(action);

        internal InputHints Hints => _inputHints;
    }
}
