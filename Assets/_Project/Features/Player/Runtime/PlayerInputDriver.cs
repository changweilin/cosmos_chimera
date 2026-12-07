using Cosmimera.Core.Contracts;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Cosmimera.Player
{
    /// <summary>Reads the Player action map and forwards intent to <see cref="SphericalCharacter"/> and <see cref="PlayerCameraRig"/>.</summary>
    /// <remarks>
    /// Pre: <see cref="Configure"/> once; the asset has a "Player" map with Move, Look, Jump, Sprint, ToggleView and CommandModifier.
    /// Post: while enabled, every Update pushes the latest input; nothing else reads devices for the player.
    /// Side effects: enables/disables the actions it uses.
    /// </remarks>
    public sealed class PlayerInputDriver : MonoBehaviour
    {
        private SphericalCharacter _character;
        private PlayerCameraRig _rig;
        private InputAction _move;
        private InputAction _look;
        private InputAction _jump;
        private InputAction _sprint;
        private InputAction _toggleView;
        private InputAction _commandModifier;
        private InputAction _crouch;
        private SprintRollDisambiguator _shiftRollSprint;
        private SprintRollDisambiguator _padRightStick;
        private bool _tapRollPending;
        private const float PadViewHoldSeconds = 0.35f;

        /// <summary>When true, Move/Jump/Sprint are not forwarded to SphericalCharacter (e.g. direct creature control).</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool SuppressCharacterInput { get; set; }

        /// <summary>Current movement input vector from Player/Move.</summary>
        /// <remarks>Pre: none. Post: finite 2D vector. Side effects: none.</remarks>
        public Vector2 MoveInput => _move != null ? _move.ReadValue<Vector2>() : Vector2.zero;

        /// <summary>True on frames where Player/Jump was pressed.</summary>
        /// <remarks>Pre: none. Post: none. Side effects: none.</remarks>
        public bool JumpPressedThisFrame => _jump != null && _jump.WasPressedThisFrame();

        /// <summary>Consumes a pending keyboard Left Shift tap-roll emitted on key release.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns true once when a short Shift tap (&lt; threshold) was released, and clears the pending flag.
        /// Side effects: clears internal pending tap-roll flag.
        /// </remarks>
        public bool ConsumeTapRoll()
        {
            bool pending = _tapRollPending;
            _tapRollPending = false;
            return pending;
        }

        /// <summary>Binds actions and targets.</summary>
        /// <remarks>
        /// Pre: actions, character, rig non-null; actions contains Player/Move, Player/Look, Player/Jump, Player/Sprint,
        /// Player/ToggleView and Player/CommandModifier.
        /// Post: actions enabled. Side effects: enables input actions.
        /// </remarks>
        public void Configure(InputActionAsset actions, SphericalCharacter character, PlayerCameraRig rig)
        {
            Contract.Requires(actions != null && character != null && rig != null, "all references are required");
            _character = character;
            _rig = rig;
            _move = actions.FindAction("Player/Move");
            _look = actions.FindAction("Player/Look");
            _jump = actions.FindAction("Player/Jump");
            _sprint = actions.FindAction("Player/Sprint");
            _toggleView = actions.FindAction("Player/ToggleView");
            _commandModifier = actions.FindAction("Player/CommandModifier");
            _crouch = actions.FindAction("Player/Crouch", throwIfNotFound: false);
            Contract.Requires(_move != null && _look != null && _jump != null && _sprint != null &&
                _toggleView != null && _commandModifier != null,
                "actions must contain Player/Move, Player/Look, Player/Jump, Player/Sprint, Player/ToggleView and Player/CommandModifier");

            SetEnabled(true);
        }

        private void OnEnable() => SetEnabled(true);

        private void OnDisable()
        {
            _shiftRollSprint.Reset();
            _padRightStick.Reset();
            _tapRollPending = false;
            SetEnabled(false);
        }

        private void SetEnabled(bool enabled)
        {
            if (!enabled)
            {
                _shiftRollSprint.Reset();
                _padRightStick.Reset();
                _tapRollPending = false;
            }

            if (_move == null)
            {
                return;
            }

            foreach (InputAction action in new[] { _move, _look, _jump, _sprint, _toggleView, _commandModifier, _crouch })
            {
                if (action == null)
                {
                    continue;
                }

                if (enabled)
                {
                    action.Enable();
                }
                else
                {
                    action.Disable();
                }
            }
        }

        private void Update()
        {
            if (_move == null)
            {
                return;
            }

            Vector2 look = _look.ReadValue<Vector2>();
            // Mouse delta is already per-frame; stick deflection must be scaled by time. One action carries both.
            bool pointer = _look.activeControl?.device is Pointer;
            _rig.AddLook(pointer ? look : Vector2.zero, pointer ? Vector2.zero : look, Time.deltaTime);
            // Player and run maps have independent owners; a command chord must not also toggle the camera.
            // Keyboard uses its dedicated ToggleView key; Gamepad R3 shares tap-crouch / hold-view below.
            if (_toggleView.WasPressedThisFrame() && !(_toggleView.activeControl?.device is Gamepad))
            {
                _rig.ToggleView();
            }

            if (!SuppressCharacterInput)
            {
                bool padCommand = _commandModifier != null && _commandModifier.IsPressed();
                if (_crouch != null && _crouch.WasPressedThisFrame() && !(_crouch.activeControl?.device is Gamepad))
                {
                    _character.ToggleCrouch();
                }

                bool padR3Held = _crouch != null && _crouch.IsPressed() &&
                    _crouch.activeControl?.device is Gamepad && !padCommand;
                if (_character.CanGroundCrouch)
                {
                    bool tapCrouch = _padRightStick.StepHoldOnce(padR3Held, Time.deltaTime, PadViewHoldSeconds, out bool longView);
                    if (longView)
                    {
                        _rig.ToggleView();
                    }
                    else if (tapCrouch)
                    {
                        _character.ToggleCrouch();
                    }
                }
                else
                {
                    _padRightStick.Reset();
                }

                bool sprintPressed = _sprint.IsPressed();
                bool sprintFromGamepad = sprintPressed && _sprint.activeControl?.device is Gamepad;
                bool shiftHeld = sprintPressed && !sprintFromGamepad;
                if (_shiftRollSprint.Step(shiftHeld, Time.deltaTime))
                {
                    _tapRollPending = true;
                }

                bool effectiveSprint = sprintFromGamepad || _shiftRollSprint.IsSprinting;
                bool jumpPressed = _jump.WasPressedThisFrame();
                if (jumpPressed && !_character.IsGrounded)
                {
                    _character.TryToggleGlide();
                }

                _character.SetInput(_move.ReadValue<Vector2>(), _rig.Heading, effectiveSprint, jumpPressed);
                bool crouchHeld = _crouch != null && _crouch.IsPressed() &&
                    (!(_crouch.activeControl?.device is Gamepad) || !padCommand);
                float vertical = (_jump.IsPressed() ? 1f : 0f) - (crouchHeld ? 1f : 0f);
                _character.SetVerticalInput(vertical);
            }
            else
            {
                _shiftRollSprint.Reset();
                _padRightStick.Reset();
                _tapRollPending = false;
            }
        }
    }
}
