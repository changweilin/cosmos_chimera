using System;
using System.Collections.Generic;
using Cosmimera.Lobby;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;

namespace Cosmimera.Bootstrap.Demo
{
    internal sealed class InputHints : IDisposable
    {
        private readonly InputActionMap[] _maps;
        private readonly Dictionary<InputAction, string> _kbLabels = new Dictionary<InputAction, string>(16);
        private readonly Dictionary<InputAction, string> _padLabels = new Dictionary<InputAction, string>(16);
        private InputDevice _lastDevice;
        private GamepadGlyphStyle _glyphStyle = GamepadGlyphStyle.Auto;

        internal GamepadGlyphStyle GlyphStyle
        {
            get => _glyphStyle;
            set
            {
                if (_glyphStyle != value)
                {
                    _glyphStyle = value;
                    _padLabels.Clear();
                }
            }
        }

        internal void InvalidateCache()
        {
            _kbLabels.Clear();
            _padLabels.Clear();
        }

        internal InputHints(params InputActionMap[] maps)
        {
            _maps = maps;
            InputSystem.onEvent += ReadInput;
            InputSystem.onDeviceChange += DeviceChanged;
            InputSystem.onActionChange += ActionChanged;
        }

        internal bool UsesGamepad => _lastDevice is Gamepad && _lastDevice.added && _lastDevice.enabled;

        internal void Inherit(InputHints previous) => _lastDevice = previous._lastDevice;

        internal string BindingLabel(InputAction action)
        {
            if (action == null) return string.Empty;
            bool pad = UsesGamepad;
            Dictionary<InputAction, string> cache = pad ? _padLabels : _kbLabels;
            if (!cache.TryGetValue(action, out string label))
            {
                label = action.GetBindingDisplayString(group: pad ? "Gamepad" : "Keyboard&Mouse");
                if (pad && !string.IsNullOrEmpty(label))
                {
                    bool isDeck = SteamDeckCompliance.IsSteamDeckEnvironment(
                        Environment.GetEnvironmentVariable("SteamDeck"),
                        SystemInfo.operatingSystem,
                        Screen.width,
                        Screen.height);
                    GamepadGlyphStyle resolved = GamepadGlyphResolver.Resolve(
                        _glyphStyle,
                        _lastDevice?.displayName ?? _lastDevice?.name,
                        isDeck);
                    label = RewriteGamepadFaceTokens(label, resolved);
                }
                cache[action] = label;
            }

            return label;
        }

        private static string RewriteGamepadFaceTokens(string raw, GamepadGlyphStyle style)
        {
            if (string.IsNullOrEmpty(raw)) return raw;
            string south = GamepadGlyphResolver.FaceButtonLabel(style, 0);
            string east = GamepadGlyphResolver.FaceButtonLabel(style, 1);
            string west = GamepadGlyphResolver.FaceButtonLabel(style, 2);
            string north = GamepadGlyphResolver.FaceButtonLabel(style, 3);
            return raw
                .Replace("Button South", south)
                .Replace("Button East", east)
                .Replace("Button West", west)
                .Replace("Button North", north);
        }

        private void ReadInput(InputEventPtr input, InputDevice device)
        {
            if (input.handled || !device.enabled || !(device is Gamepad || device is Keyboard || device is Mouse) ||
                !(input.IsA<StateEvent>() || input.IsA<DeltaStateEvent>())) return;

            // Action callbacks omit a second device's press while an equally strong control is held on the first.
            // Only meaningful changes to enabled bindings count; releases and stick jitter cannot steal prompts.
            foreach (InputControl control in input.EnumerateChangedControls(device, magnitudeThreshold: 0.25f))
            {
                if (control is AxisControl axis &&
                    Mathf.Abs(axis.ReadValueFromEvent(input) - axis.ReadValue()) < 0.1f) continue;
                if (!IsBound(control)) continue;
                _lastDevice = device;
                return;
            }
        }

        private bool IsBound(InputControl control)
        {
            foreach (InputActionMap map in _maps)
            {
                if (!map.enabled) continue;
                // IMGUI consumes pointer clicks and scrolling without an InputAction binding.
                if (control.device is Mouse mouse && (control == mouse.leftButton || control.parent == mouse.scroll)) return true;
                foreach (InputAction action in map.actions)
                {
                    if (!action.enabled) continue;
                    var bindings = action.bindings;
                    int compositeStart = -1;
                    string compositeType = null;
                    for (int i = 0; i < bindings.Count; i++)
                    {
                        InputBinding binding = bindings[i];
                        if (binding.isComposite)
                        {
                            compositeStart = i;
                            compositeType = binding.path;
                            continue;
                        }

                        if (!binding.isPartOfComposite)
                        {
                            compositeStart = -1;
                            compositeType = null;
                        }

                        if (!MatchesBindingControl(binding, control)) continue;

                        if (binding.isPartOfComposite &&
                            string.Equals(compositeType, "OneModifier", StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(binding.name, "binding", StringComparison.OrdinalIgnoreCase))
                        {
                            if (!IsCompositeModifierPressed(bindings, compositeStart, control.device))
                            {
                                continue;
                            }
                        }

                        return true;
                    }
                }
            }
            return false;
        }

        private static bool MatchesBindingControl(InputBinding binding, InputControl control)
        {
            string path = binding.effectivePath;
            if (string.IsNullOrEmpty(path)) return false;
            for (InputControl parent = control; parent != null && !(parent is InputDevice); parent = parent.parent)
            {
                if (InputControlPath.Matches(path, parent)) return true;
            }
            return false;
        }

        private static bool IsCompositeModifierPressed(
            UnityEngine.InputSystem.Utilities.ReadOnlyArray<InputBinding> bindings,
            int compositeStart,
            InputDevice device)
        {
            if (compositeStart < 0 || device == null) return false;
            for (int i = compositeStart + 1; i < bindings.Count && bindings[i].isPartOfComposite; i++)
            {
                if (!string.Equals(bindings[i].name, "modifier", StringComparison.OrdinalIgnoreCase)) continue;
                string modPath = bindings[i].effectivePath;
                if (string.IsNullOrEmpty(modPath)) return false;
                var controls = device.allControls;
                for (int c = 0; c < controls.Count; c++)
                {
                    if (InputControlPath.Matches(modPath, controls[c]) && controls[c].IsPressed())
                    {
                        return true;
                    }
                }
                return false;
            }
            return false;
        }

        private void DeviceChanged(InputDevice device, InputDeviceChange change)
        {
            if (device == _lastDevice && (change == InputDeviceChange.Removed ||
                change == InputDeviceChange.Disconnected || change == InputDeviceChange.Disabled)) _lastDevice = null;
        }

        private void ActionChanged(object obj, InputActionChange change)
        {
            if (change == InputActionChange.BoundControlsChanged)
            {
                _kbLabels.Clear();
                _padLabels.Clear();
            }
        }

        /// <summary>Stops observing the owned session's actions.</summary>
        /// <remarks>Pre: none. Post: subsequent input cannot change hints. Side effects: removes input callbacks.</remarks>
        public void Dispose()
        {
            InputSystem.onEvent -= ReadInput;
            InputSystem.onDeviceChange -= DeviceChanged;
            InputSystem.onActionChange -= ActionChanged;
        }
    }
}
