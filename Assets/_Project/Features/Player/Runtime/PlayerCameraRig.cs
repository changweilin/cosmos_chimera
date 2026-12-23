using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Unity.Cinemachine;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Player
{
    /// <summary>Drives a view pivot from <see cref="ViewOrbit"/> and switches Cinemachine between third and first person.</summary>
    /// <remarks>
    /// Pre: <see cref="Configure"/> before the first LateUpdate; both cameras use the pivot as tracking target — third
    ///      person with CinemachineThirdPersonFollow, first person with HardLockToTarget + RotateWithFollowTarget — so
    ///      the camera inherits the pivot's planet-relative rotation instead of computing one against world Y.
    /// Post: after each LateUpdate the pivot sits EyeHeight above the character along local up, rotated by the orbit;
    ///       the brain's world up equals the local planet up regardless of pitch.
    /// Side effects: writes pivot transform, camera priorities and the brain's WorldUpOverride; owns one hidden
    ///       world-up transform (destroyed with the rig).
    /// </remarks>
    public sealed class PlayerCameraRig : MonoBehaviour
    {
        [SerializeField] private float _eyeHeight = 1.6f;
        [SerializeField] private float _sensitivityDegrees = 0.12f;
        [SerializeField] private float _gamepadDegreesPerSecond = 180f;

        private PlanetConfig _planet;
        private Transform _target;
        private Transform _pivot;
        private Transform _worldUp;
        private CinemachineCamera _thirdPerson;
        private CinemachineCamera _firstPerson;
        private CinemachineThirdPersonFollow _thirdPersonFollow;
        private float _baseThirdPersonDistance;
        private float _distanceScale = 1f;
        private ViewOrbit _orbit;
        private float2 _pendingLook;
        private bool _configured;
        private float _defaultEyeHeight;
        private float _sensitivityScale = 1f;
        private bool _invertX;
        private bool _invertY;

        /// <summary>True when the first-person camera is live.</summary>
        /// <remarks>Pre: none. Post: false after Configure. Side effects: none.</remarks>
        public bool IsFirstPerson { get; private set; }

        /// <summary>Horizontal camera heading (unit, tangent to the planet) for movement input.</summary>
        /// <remarks>Pre: Configure called. Post: unit, ⟂ local up of the last LateUpdate. Side effects: none.</remarks>
        public Vector3 Heading
        {
            get
            {
                Contract.Requires(_configured, "Configure has not been called");
                return _orbit.Heading;
            }
        }

        /// <summary>Wires the rig.</summary>
        /// <remarks>
        /// Pre: planet.IsValid; target, pivot, both cameras and brain non-null; target and pivot are distinct and
        ///      neither is a descendant of the other (the orbit, not the body, owns the pivot's rotation, and writing
        ///      the pivot must not move the body); on a repeated Configure, neither target nor pivot is (or is below)
        ///      the rig-owned WorldUpReference; thirdPerson != firstPerson (ToggleView must leave exactly one
        ///      live); target.position finite with some |component| of (position − planet.Center) > 1e-3 m (the
        ///      PlanetConfig.ToDirection domain) and every |component| of target.position ≤ MaxTargetComponent (so
        ///      float spacing cannot swallow the eye height); the transforms Cinemachine writes — both cameras' and the
        ///      brain's ControlledObject (its own GameObject unless overridden) — are none of target, pivot or
        ///      WorldUpReference, nor an ancestor of them (their pose writes would move the body, the pivot or the
        ///      level up), checked at Configure only (re-pointing ControlledObject later is the caller's to avoid);
        ///      serialized look multipliers in range (see AddLook).
        ///      All checked before anything is written.
        /// Post: third person live; any look queued before Configure is discarded; orbit heading == target forward
        ///       (tangent part); brain.WorldUpOverride == WorldUpReference.
        /// Side effects: mutates camera targets/priorities and brain settings.
        /// </remarks>
        public void Configure(in PlanetConfig planet, Transform target, Transform pivot, CinemachineCamera thirdPerson,
            CinemachineCamera firstPerson, CinemachineBrain brain)
        {
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(target != null && pivot != null && thirdPerson != null && firstPerson != null && brain != null,
                "all rig references are required");
            // Transform.IsChildOf is reflexive (x.IsChildOf(x) == true), so these two checks also reject target == pivot.
            Contract.Requires(!pivot.IsChildOf(target), "pivot must not be parented to the target");
            // LateUpdate writes the pivot's pose; a target below it would be dragged along (SOL P1 r9 N18).
            Contract.Requires(!target.IsChildOf(pivot), "target must not be parented to the pivot");
            // brain.WorldUpOverride exposes the rig-owned level transform after the first Configure; reusing it as the
            // pivot makes LateUpdate's level write overwrite the eye-height/pitch pose (SOL P1 r10 N20).
            Contract.Requires(_worldUp == null || (!pivot.IsChildOf(_worldUp) && !target.IsChildOf(_worldUp)),
                "target and pivot must not be the rig-owned world-up transform");
            Contract.Requires(thirdPerson != firstPerson, "third- and first-person cameras must be different objects");
            float3 offset = (float3)target.position - planet.Center;
            Contract.Requires(math.all(math.isfinite(offset)) && math.cmax(math.abs(offset)) > 1e-3f,
                "target must be finite and away from the planet centre (sol P1 r8 N16)");
            Contract.Requires(math.cmax(math.abs((float3)target.position)) <= MaxTargetComponent,
                "target position exceeds MaxTargetComponent (sol P1 r11 N23)");
            // SOL P1 r11: CinemachineCamera writes its own transform and the brain writes the Unity camera's; either
            // aliasing (or parenting) a transform the rig relies on corrupts it after the rig's LateUpdate.
            RequireNotMovedBy(thirdPerson.transform, target, pivot);
            RequireNotMovedBy(firstPerson.transform, target, pivot);
            // The brain writes ControlledObject, which may be overridden away from its own GameObject (SOL P1 r12 N24).
            RequireNotMovedBy(brain.ControlledObject.transform, target, pivot);
            RequireMultipliers();

            _planet = planet;
            _target = target;
            _pivot = pivot;
            _thirdPerson = thirdPerson;
            _firstPerson = firstPerson;
            _thirdPersonFollow = _thirdPerson.GetComponent<CinemachineThirdPersonFollow>();
            if (_thirdPersonFollow != null)
            {
                _baseThirdPersonDistance = _thirdPersonFollow.CameraDistance;
                _distanceScale = 1f;
            }
            _thirdPerson.Target.TrackingTarget = pivot;
            _firstPerson.Target.TrackingTarget = pivot;
            // Cinemachine blends and damps in WorldUpOverride.up. The pivot carries the look pitch, so it would tilt that
            // up by up to 80° (sol P1-05 F2); a separate level transform keeps it at the local planet up.
            if (_worldUp == null)
            {
                _worldUp = new GameObject("CameraWorldUp") { hideFlags = HideFlags.HideInHierarchy }.transform;
            }

            brain.WorldUpOverride = _worldUp;

            float3 up = PlanetFrame.At(planet, target.position).Up;
            _orbit = ViewOrbit.Create(up, SphericalMotor.TangentOr(target.forward, up, PlanetFrame.FromUp(up).North));
            SetFirstPerson(false);
            // Look queued before the rig had an orbit refers to no heading; consuming it here broke the Post above
            // (SOL P1 r7 N13: +90° queued yaw turned the initial heading sideways).
            _pendingLook = float2.zero;
            _configured = true;
            LateUpdate();
        }

        /// <summary>Transform whose up is the level local planet up; assigned to the brain's WorldUpOverride.</summary>
        /// <remarks>Pre: Configure called. Post: up == local up at the last LateUpdate. Side effects: none.</remarks>
        internal Transform WorldUpReference => _worldUp;

        /// <summary>Queues look input for the next LateUpdate.</summary>
        /// <remarks>
        /// Pre: each pointerDelta component finite with |·| ≤ MaxPointerDelta (pixels, mouse); each stick component in
        ///      [-1, 1] (+1e-3), scaled by deltaTime here; deltaTime in [0, MaxLookDeltaTime] (the project's Maximum
        ///      Allowed Timestep is 0.333 s, so Time.deltaTime satisfies it); the serialized multipliers are in range:
        ///      |sensitivity| ≤ MaxSensitivityDegrees, 0 ≤ gamepad rate ≤ MaxGamepadDegreesPerSecond, both finite.
        /// Post: yaw accumulates modulo 360, so pending yaw stays in (-360, 360). Pitch accumulates and **saturates**
        ///       at ±180°: input that pushes past a half turn in one direction within one frame is dropped, and later
        ///       opposite input starts from the saturated value. Any |pitch| ≥ 160 already drives the orbit to its
        ///       ±80° limit from every starting pitch. Once saturated, later opposite input in the same consumption
        ///       cycle — a partial or a full reversal — can end somewhere else than exact summation would (SOL P1 r6
        ///       N10, r7 N10-R7). The queued look is always finite.
        /// Side effects: mutates pending look.
        /// </remarks>
        public void AddLook(Vector2 pointerDelta, Vector2 stick, float deltaTime)
        {
            Contract.Requires(math.all(math.isfinite(new float4(pointerDelta.x, pointerDelta.y, stick.x, stick.y))),
                "look deltas must be finite");
            Contract.Requires(math.abs(pointerDelta.x) <= MaxPointerDelta && math.abs(pointerDelta.y) <= MaxPointerDelta,
                "pointer delta exceeds MaxPointerDelta");
            Contract.Requires(math.abs(stick.x) <= 1.001f && math.abs(stick.y) <= 1.001f, "stick components must be in [-1, 1]");
            Contract.Requires(deltaTime >= 0f && deltaTime <= MaxLookDeltaTime, "deltaTime must be in [0, MaxLookDeltaTime]");
            RequireMultipliers();
            float2 delta = ((float2)pointerDelta * _sensitivityDegrees
                + (float2)stick * (_gamepadDegreesPerSecond * deltaTime)) * _sensitivityScale;
            if (_invertX) delta.x = -delta.x;
            if (_invertY) delta.y = -delta.y;
            float2 look = _pendingLook + delta;
            // Bound the queue (sol P1 r5 N8): finite inputs could still multiply/accumulate to ±Infinity and wedge
            // LateUpdate, which only clears the queue after Advance succeeds. Yaw is periodic, so the wrap is exact;
            // the pitch saturation is the documented Post, not a no-op (sol P1 r6 N10).
            look.x = math.fmod(look.x, 360f);
            look.y = math.clamp(look.y, -180f, 180f);
            Contract.Ensures(math.all(math.isfinite(look)), "pending look must stay finite");
            _pendingLook = look;
        }

        /// <summary>Pending look queued for the next LateUpdate, (yaw, pitch) in degrees.</summary>
        /// <remarks>Pre: none. Post: yaw in (-360, 360), pitch in [-180, 180]. Side effects: none.</remarks>
        internal float2 PendingLook => _pendingLook;

        /// <summary>Largest |mouse sensitivity| (degrees per pixel) the rig accepts.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none. 10°/px is ~80× the default; with MaxPointerDelta it
        /// keeps one call's contribution at 1e7°, far from float overflow (SOL P1 r6 N8-R6).</remarks>
        public const float MaxSensitivityDegrees = 10f;

        /// <summary>Largest gamepad look rate (degrees per second) the rig accepts.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none. Ten turns per second; 20× the default.</remarks>
        public const float MaxGamepadDegreesPerSecond = 3600f;

        /// <summary>Largest per-call mouse delta accepted by <see cref="AddLook"/>, in pixels.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none. Far above any real frame's mouse motion; keeps
        /// delta × sensitivity finite for any sensitivity below 1e30.</remarks>
        public const float MaxPointerDelta = 1e6f;

        /// <summary>Largest per-call deltaTime accepted by <see cref="AddLook"/>, in seconds.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none. A frame longer than this is a stall, not input.</remarks>
        public const float MaxLookDeltaTime = 1f;

        /// <summary>Largest |component| of the target position accepted by <see cref="Configure"/>, in metres.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none. Float spacing below 2^15 m is ≤ 3.9 mm, so the eye
        /// height stays within 0.25 % of the default 1.6 m; PlanetConfig allows |Center| ≤ 16000 and R ≤ 8000, so every
        /// supported surface point is inside (SOL P1 r11 N23: at 1e8 m the 1.6 m eye height rounded to 0).</remarks>
        public const float MaxTargetComponent = 32768f;

        /// <summary>Switches the camera tracking target without resetting the orbit.</summary>
        /// <remarks>
        /// Pre: Configure called; target non-null, not pivot/worldUp or descendant of either, finite and within MaxTargetComponent.
        /// Post: camera tracks target; if eyeHeight > 0, eye height is set to eyeHeight, else restored to serialized default.
        /// Side effects: updates _target and _eyeHeight.
        /// </remarks>
        public void SetTarget(Transform target, float eyeHeight = -1f)
        {
            Contract.Requires(_configured, "Configure has not been called");
            Contract.Requires(target != null, "target is required");
            Contract.Requires(!target.IsChildOf(_pivot) && (_worldUp == null || !target.IsChildOf(_worldUp)),
                "target must not be parented to pivot or worldUp");
            float3 offset = (float3)target.position - _planet.Center;
            Contract.Requires(math.all(math.isfinite(offset)) && math.cmax(math.abs(offset)) > 1e-3f,
                "target must be finite and away from the planet centre");
            Contract.Requires(math.cmax(math.abs((float3)target.position)) <= MaxTargetComponent,
                "target position exceeds MaxTargetComponent");
            if (_defaultEyeHeight <= 0f)
            {
                _defaultEyeHeight = _eyeHeight;
            }

            _target = target;
            _eyeHeight = eyeHeight > 0f ? eyeHeight : _defaultEyeHeight;
        }

        /// <summary>Re-initializes the orbit to the target's current local planet frame and forward heading.</summary>
        /// <remarks>
        /// Pre: Configure called; target non-null, finite and away from planet center within MaxTargetComponent.
        /// Post: pending look cleared; orbit heading aligned with target forward (tangent part) and brain world up
        ///       matches the target's local planet up without triggering the single-step 90° guard.
        /// Side effects: updates orbit, clears pending look, and writes pivot and world-up transforms via LateUpdate.
        /// </remarks>
        public void ResetOrbit()
        {
            Contract.Requires(_configured, "Configure has not been called");
            Contract.Requires(_target != null, "target is required");
            float3 offset = (float3)_target.position - _planet.Center;
            Contract.Requires(math.all(math.isfinite(offset)) && math.cmax(math.abs(offset)) > 1e-3f,
                "target must be finite and away from the planet centre");
            Contract.Requires(math.cmax(math.abs((float3)_target.position)) <= MaxTargetComponent,
                "target position exceeds MaxTargetComponent");
            float3 up = PlanetFrame.At(_planet, _target.position).Up;
            _orbit = ViewOrbit.Create(up, SphericalMotor.TangentOr(_target.forward, up, PlanetFrame.FromUp(up).North));
            _pendingLook = float2.zero;
            LateUpdate();
        }

        /// <summary>Switches between third and first person.</summary>
        /// <remarks>Pre: Configure called. Post: IsFirstPerson toggled; exactly one camera has the higher priority. Side effects: priorities.</remarks>
        public void ToggleView()
        {
            Contract.Requires(_configured, "Configure has not been called");
            SetFirstPerson(!IsFirstPerson);
        }

        /// <summary>Applies user camera preferences (FOV, look sensitivity multiplier, axis inversion; P7-10).</summary>
        /// <remarks>
        /// Pre: fieldOfViewDeg in [55, 95]; sensitivityScale in [0.25, 3.0].
        /// Post: look multiplier and inversion updated; third/first-person Cinemachine lenses updated when configured.
        /// Side effects: mutates camera lens FOV and look multipliers.
        /// </remarks>
        public void ApplyCameraSettings(float fieldOfViewDeg, float sensitivityScale, bool invertX, bool invertY)
        {
            Contract.Requires(math.isfinite(fieldOfViewDeg) && fieldOfViewDeg >= 55f && fieldOfViewDeg <= 95f,
                "fieldOfViewDeg must be in [55, 95]");
            Contract.Requires(math.isfinite(sensitivityScale) && sensitivityScale >= 0.25f && sensitivityScale <= 3f,
                "sensitivityScale must be in [0.25, 3.0]");
            _sensitivityScale = sensitivityScale;
            _invertX = invertX;
            _invertY = invertY;
            if (_thirdPerson != null)
            {
                LensSettings lens = _thirdPerson.Lens;
                lens.FieldOfView = fieldOfViewDeg;
                _thirdPerson.Lens = lens;
            }
            if (_firstPerson != null)
            {
                LensSettings lens = _firstPerson.Lens;
                lens.FieldOfView = fieldOfViewDeg;
                _firstPerson.Lens = lens;
            }
        }

        /// <summary>Scales third-person follow distance relative to its configured base (e.g., 0.85x underwater).</summary>
        /// <remarks>
        /// REQ: docs/design/underwater.md#3.
        /// Pre: scale finite and in [0.25, 2.0].
        /// Post: third-person CameraDistance equals baseDistance * scale when CinemachineThirdPersonFollow is present.
        /// Side effects: mutates CameraDistance on the third-person follow component.
        /// </remarks>
        public void SetDistanceScale(float scale)
        {
            Contract.Requires(math.isfinite(scale) && scale >= 0.25f && scale <= 2f, "scale must be in [0.25, 2.0]");
            if (math.abs(_distanceScale - scale) < 1e-4f) return;
            _distanceScale = scale;
            if (_thirdPersonFollow != null && _baseThirdPersonDistance > 0f)
            {
                _thirdPersonFollow.CameraDistance = _baseThirdPersonDistance * scale;
            }
        }

        // Transform.IsChildOf is reflexive, so this also rejects writer == any of the three.
        private void RequireNotMovedBy(Transform writer, Transform target, Transform pivot)
        {
            Contract.Requires(!target.IsChildOf(writer) && !pivot.IsChildOf(writer) && (_worldUp == null || !_worldUp.IsChildOf(writer)),
                "a camera or brain transform must not be, or be an ancestor of, the target, pivot or world-up transform");
        }

        // Serialized fields can be edited in the inspector at any time, so they are checked where used, not only once.
        private void RequireMultipliers()
        {
            Contract.Requires(math.isfinite(_sensitivityDegrees) && math.abs(_sensitivityDegrees) <= MaxSensitivityDegrees,
                "sensitivity must be finite and within ±MaxSensitivityDegrees");
            Contract.Requires(math.isfinite(_gamepadDegreesPerSecond) && _gamepadDegreesPerSecond >= 0f
                && _gamepadDegreesPerSecond <= MaxGamepadDegreesPerSecond,
                "gamepad look rate must be finite and within [0, MaxGamepadDegreesPerSecond]");
        }

        private void SetFirstPerson(bool firstPerson)
        {
            IsFirstPerson = firstPerson;
            _firstPerson.Priority.Value = firstPerson ? 20 : 10;
            _thirdPerson.Priority.Value = firstPerson ? 10 : 20;
        }

        private void LateUpdate()
        {
            if (!_configured)
            {
                return;
            }

            float3 position = _target.position;
            float3 up = PlanetFrame.At(_planet, position).Up;
            _orbit.Advance(up, _pendingLook.x, _pendingLook.y);
            _pendingLook = float2.zero;
            _pivot.SetPositionAndRotation(position + up * _eyeHeight, _orbit.Rotation());
            _worldUp.SetPositionAndRotation(position, _orbit.LevelRotation());
        }

        private void OnDestroy()
        {
            if (_worldUp != null)
            {
                Destroy(_worldUp.gameObject);
            }
        }
    }
}
