using System;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Player
{
    /// <summary>
    /// Pure C# tap-vs-hold disambiguator for shared Shift (tap to dodge roll, hold to sprint)
    /// and Gamepad R3 (tap to crouch, hold to toggle camera view).
    /// REQ: docs/design/controls.md#5.
    /// </summary>
    /// <remarks>
    /// Pre: timestamps/deltas passed to <see cref="Step"/> and <see cref="StepHoldOnce"/> are finite &gt;= 0.
    /// Post: releasing before <c>holdThresholdSeconds</c> emits a tap; reaching the threshold enters hold mode and suppresses tap on release.
    /// Side effects: mutates value-type state fields only.
    /// </remarks>
    public struct SprintRollDisambiguator
    {
        /// <summary>Default hold threshold (190 ms, midpoint of 180–200 ms spec).</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public const float DefaultHoldThresholdSeconds = 0.19f;

        /// <summary>True while the input key/button is currently held down.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsHeld { get; private set; }

        /// <summary>True once held past the hold threshold (sprint active, or long-press already fired).</summary>
        /// <remarks>Pre: none. Post: false when released or reset. Side effects: none.</remarks>
        public bool IsSprinting { get; private set; }

        /// <summary>Accumulated hold duration in seconds for the current press.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0f. Side effects: none.</remarks>
        public float HeldSeconds { get; private set; }

        /// <summary>Advances tap-roll vs hold-sprint state for one frame.</summary>
        /// <remarks>
        /// Pre: <paramref name="dtSeconds"/> finite and &gt;= 0; <paramref name="holdThresholdSeconds"/> finite and &gt; 0.
        /// Post: returns true on the single frame a short tap is released (&lt; threshold); sets <see cref="IsSprinting"/> once held &gt;= threshold.
        /// Side effects: mutates state fields.
        /// </remarks>
        public bool Step(bool keyPressed, float dtSeconds, float holdThresholdSeconds = DefaultHoldThresholdSeconds)
        {
            Contract.Requires(float.IsFinite(dtSeconds) && dtSeconds >= 0f, "dtSeconds must be finite and >= 0");
            Contract.Requires(float.IsFinite(holdThresholdSeconds) && holdThresholdSeconds > 0f,
                "holdThresholdSeconds must be finite and > 0");

            if (keyPressed)
            {
                if (!IsHeld)
                {
                    IsHeld = true;
                    HeldSeconds = 0f;
                    IsSprinting = false;
                }
                else
                {
                    HeldSeconds += dtSeconds;
                }

                if (HeldSeconds >= holdThresholdSeconds)
                {
                    IsSprinting = true;
                }

                return false;
            }

            if (IsHeld)
            {
                bool tapRoll = !IsSprinting && HeldSeconds < holdThresholdSeconds;
                IsHeld = false;
                HeldSeconds = 0f;
                IsSprinting = false;
                return tapRoll;
            }

            return false;
        }

        /// <summary>Advances tap vs one-shot long-press state (e.g. R3 tap crouch vs hold view toggle).</summary>
        /// <remarks>
        /// Pre: <paramref name="dtSeconds"/> finite and &gt;= 0; <paramref name="holdThresholdSeconds"/> finite and &gt; 0.
        /// Post: sets <paramref name="holdTriggered"/> true on the single frame the threshold is crossed; returns true on release if released before threshold.
        /// Side effects: mutates state fields.
        /// </remarks>
        public bool StepHoldOnce(
            bool keyPressed,
            float dtSeconds,
            float holdThresholdSeconds,
            out bool holdTriggered)
        {
            Contract.Requires(float.IsFinite(dtSeconds) && dtSeconds >= 0f, "dtSeconds must be finite and >= 0");
            Contract.Requires(float.IsFinite(holdThresholdSeconds) && holdThresholdSeconds > 0f,
                "holdThresholdSeconds must be finite and > 0");

            holdTriggered = false;
            bool wasHoldFired = IsSprinting;
            bool tapped = Step(keyPressed, dtSeconds, holdThresholdSeconds);
            if (!wasHoldFired && IsSprinting)
            {
                holdTriggered = true;
            }

            return tapped;
        }

        /// <summary>Clears held/sprint timers so an interrupted press never emits a delayed tap on release.</summary>
        /// <remarks>Pre: none. Post: IsHeld, IsSprinting, HeldSeconds reset. Side effects: mutates state fields.</remarks>
        public void Reset()
        {
            IsHeld = false;
            IsSprinting = false;
            HeldSeconds = 0f;
        }
    }
}
