using System;
using System.Collections.Generic;
using Cosmimera.Bootstrap.Demo.UI;
using Cosmimera.Core.Contracts;
using Cosmimera.Lobby;
using Cosmimera.Player;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Applies <see cref="UserSettings"/> to Unity runtime subsystems (display, audio, accessibility, input rebinding)
    /// and executes safe spherical unstuck teleports (P7-10).
    /// </summary>
    /// <remarks>
    /// Pre: called on main thread from Bootstrap / DemoGame.
    /// Post: Unity runtime state reflects the provided <see cref="UserSettings"/>.
    /// Side effects: mutates Screen, QualitySettings, AudioListener, InputActionAsset, and optional player Rigidbody.
    /// </remarks>
    public static class SystemSettingsApplier
    {
        /// <summary>Applies display, audio, performance preset, and input binding overrides from <paramref name="settings"/>.</summary>
        /// <remarks>
        /// Pre: settings non-null.
        /// Post: Unity runtime subsystems updated.
        /// Side effects: updates Screen, QualitySettings, AudioListener, InputActionAsset, and RuntimePerformanceMonitor.
        /// </remarks>
        public static void ApplyAll(
            UserSettings settings,
            RuntimePerformanceMonitor perfMonitor = null,
            InputActionAsset inputActions = null)
        {
            Contract.Requires(settings != null, "settings must not be null");

            ApplyDisplay(settings, perfMonitor);
            ApplyAudio(settings, Application.isFocused);
            ApplyInputBindings(settings, inputActions);
            UitkRuntimeHost.ApplyTextScale(settings.Accessibility.UiTextScalePercent);
        }

        /// <summary>Applies independent BGM, SFX, and Ambient audio bus volumes (P7-10 / P7-03).</summary>
        /// <remarks>Pre: settings non-null. Post: non-null audio targets updated. Side effects: mutates audio bus scales.</remarks>
        internal static void ApplyAudioBuses(
            UserSettings settings,
            BgmPlayer bgm = null,
            CombatFeedback feedback = null,
            DungeonAudioDirector dungeonAudio = null,
            AudioMixerPipeline pipeline = null)
        {
            Contract.Requires(settings != null, "settings must not be null");
            AudioMixerPipeline targetPipeline = pipeline != null ? pipeline : AudioMixerPipeline.Instance;
            if (targetPipeline != null)
            {
                targetPipeline.ApplyUserSettings(settings);
            }
            if (bgm != null)
            {
                bgm.SetVolumeScale(settings.BgmVolume);
            }
            if (feedback != null)
            {
                feedback.SfxVolumeScale = settings.SfxVolume;
            }
            if (dungeonAudio != null)
            {
                dungeonAudio.AmbientVolumeScale = settings.AmbientVolume;
                dungeonAudio.SfxVolumeScale = settings.SfxVolume;
            }
        }

        /// <summary>Applies FOV, look sensitivity, and axis inversion to the active player camera rig (P7-10).</summary>
        /// <remarks>Pre: settings non-null. Post: camera rig / fallback camera updated. Side effects: mutates camera parameters.</remarks>
        public static void ApplyCamera(
            UserSettings settings,
            PlayerCameraRig cameraRig,
            Camera fallbackCamera = null)
        {
            Contract.Requires(settings != null, "settings must not be null");
            if (cameraRig != null)
            {
                cameraRig.ApplyCameraSettings(
                    settings.FieldOfViewDeg,
                    settings.CameraSensitivity,
                    settings.InvertCameraX,
                    settings.InvertCameraY);
            }
            if (fallbackCamera != null)
            {
                fallbackCamera.fieldOfView = settings.FieldOfViewDeg;
            }
        }

        /// <summary>Applies accessibility settings (shake intensity, hit flash, UI text scale; P7-10).</summary>
        /// <remarks>Pre: settings non-null. Post: runtime accessibility targets updated. Side effects: mutates HitFeelDirector, CombatFeedback, PanelSettings.</remarks>
        internal static void ApplyAccessibility(
            UserSettings settings,
            HitFeelDirector hitFeel = null,
            CombatFeedback feedback = null)
        {
            Contract.Requires(settings != null, "settings must not be null");
            AccessibilitySettings acc = settings.Accessibility;
            if (hitFeel != null)
            {
                hitFeel.ShakeIntensity = acc.ShakeIntensity;
            }
            if (feedback != null)
            {
                feedback.HitFlashEnabled = acc.HitFlashEnabled;
            }
            UitkRuntimeHost.ApplyTextScale(acc.UiTextScalePercent);
        }

        /// <summary>Applies display mode, resolution, VSync, and FPS target.</summary>
        /// <remarks>Pre: settings non-null. Post: display &amp; FPS settings updated. Side effects: mutates Screen/QualitySettings.</remarks>
        public static void ApplyDisplay(UserSettings settings, RuntimePerformanceMonitor perfMonitor = null)
        {
            Contract.Requires(settings != null, "settings must not be null");

            if (perfMonitor != null)
            {
                perfMonitor.ApplyPreset(settings.PerformancePreset);
            }

            QualitySettings.vSyncCount = settings.VSyncEnabled ? 1 : 0;
            if (settings.TargetFps > 0)
            {
                Application.targetFrameRate = settings.TargetFps;
            }
            else if (perfMonitor == null)
            {
                Application.targetFrameRate = SteamDeckCompliance.BudgetFor(settings.PerformancePreset).TargetFps;
            }

            FullScreenMode mode = settings.DisplayMode switch
            {
                DisplayMode.ExclusiveFullscreen => FullScreenMode.ExclusiveFullScreen,
                DisplayMode.Windowed => FullScreenMode.Windowed,
                _ => FullScreenMode.FullScreenWindow,
            };

            if (settings.ResolutionWidth > 0 && settings.ResolutionHeight > 0)
            {
                Screen.SetResolution(settings.ResolutionWidth, settings.ResolutionHeight, mode);
            }
            else if (Screen.fullScreenMode != mode)
            {
                Screen.fullScreenMode = mode;
            }
        }

        /// <summary>Applies master volume and focus-loss muting.</summary>
        /// <remarks>Pre: settings non-null. Post: AudioListener.volume updated. Side effects: mutates AudioListener.volume.</remarks>
        public static void ApplyAudio(UserSettings settings, bool hasFocus)
        {
            Contract.Requires(settings != null, "settings must not be null");
            AudioListener.volume = (!hasFocus && settings.MuteWhenUnfocused) ? 0f : settings.MasterVolume;
        }

        /// <summary>Applies saved Input System binding overrides to <paramref name="inputActions"/>.</summary>
        /// <remarks>Pre: settings non-null. Post: binding overrides applied or cleared. Side effects: mutates inputActions.</remarks>
        public static void ApplyInputBindings(UserSettings settings, InputActionAsset inputActions)
        {
            Contract.Requires(settings != null, "settings must not be null");
            if (inputActions == null) return;

            if (string.IsNullOrEmpty(settings.InputSystemOverridesJson))
            {
                inputActions.RemoveAllBindingOverrides();
            }
            else
            {
                inputActions.LoadBindingOverridesFromJson(settings.InputSystemOverridesJson);
            }
        }

        /// <summary>Captures current Input System overrides back into <paramref name="settings"/>.</summary>
        /// <remarks>Pre: settings and inputActions non-null. Post: InputSystemOverridesJson updated. Side effects: mutates settings.</remarks>
        public static void CaptureInputBindings(UserSettings settings, InputActionAsset inputActions)
        {
            Contract.Requires(settings != null, "settings must not be null");
            Contract.Requires(inputActions != null, "inputActions must not be null");
            settings.InputSystemOverridesJson = inputActions.SaveBindingOverridesAsJson();
        }

        /// <summary>
        /// Teleports <paramref name="playerBody"/> to the nearest safe spherical anchor when unstuck is permitted,
        /// zeroing linear and angular velocity and aligning local up with the planet surface normal.
        /// </summary>
        /// <remarks>
        /// Pre: playerBody non-null; safeAnchors non-empty; planetRadiusM &gt; 0.
        /// Post: returns true and moves playerBody iff <see cref="SphericalUnstuckRules.CanUnstuck"/> passes.
        /// Side effects: teleports Rigidbody and resets velocity.
        /// </remarks>
        public static bool TryExecuteUnstuck(
            Rigidbody playerBody,
            IReadOnlyList<float3> safeAnchors,
            float planetRadiusM,
            Func<float3, float> sampleGroundHeightM,
            float nowSec,
            ref float lastUnstuckSec,
            bool inLockedDuel)
        {
            Contract.Requires(playerBody != null, "playerBody must not be null");
            Contract.Requires(safeAnchors != null && safeAnchors.Count > 0, "safeAnchors must be non-empty");
            Contract.Requires(planetRadiusM > 0f, "planetRadiusM must be positive");

            if (!SphericalUnstuckRules.CanUnstuck(nowSec, lastUnstuckSec, inLockedDuel))
            {
                return false;
            }

            Vector3 pos = playerBody.position;
            float3 curDir = pos.sqrMagnitude > 1e-6f ? math.normalize((float3)pos) : new float3(0f, 1f, 0f);
            float3 anchor = SphericalUnstuckRules.FindNearestSafeAnchor(curDir, safeAnchors);
            float groundH = sampleGroundHeightM != null ? sampleGroundHeightM(anchor) : 0f;
            float3 safePos = SphericalUnstuckRules.ComputeSafePosition(anchor, planetRadiusM, groundH);

            playerBody.linearVelocity = Vector3.zero;
            playerBody.angularVelocity = Vector3.zero;
            playerBody.position = (Vector3)safePos;
            playerBody.transform.position = (Vector3)safePos;
            playerBody.transform.rotation = Quaternion.FromToRotation(Vector3.up, (Vector3)anchor);

            lastUnstuckSec = nowSec;
            return true;
        }
    }
}
