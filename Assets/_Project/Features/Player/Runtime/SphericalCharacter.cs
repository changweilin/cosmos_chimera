using Cosmimera.Planet;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Player
{
    /// <summary>
    /// Runtime spatial traversal bounds pushed from active field utilities (Swim, Dive, Fly, Levitate) and water state.
    /// </summary>
    /// <remarks>
    /// Pre: speed scales and shallow depth finite and &gt;= 0; maxAltitudeM finite and &gt;= 0; seaLevelM finite.
    /// Post: immutable value used by <see cref="SphericalCharacter"/> in FixedUpdate without per-frame allocation.
    /// Side effects: none.
    /// </remarks>
    public readonly struct TraversalEnvelope
    {
        /// <summary>Neutral ground-only traversal envelope.</summary>
        /// <remarks>Pre: none. Post: all abilities inactive. Side effects: none.</remarks>
        public static TraversalEnvelope Default => default;

        /// <summary>Creates a validated spatial traversal envelope for <see cref="SphericalCharacter"/>.</summary>
        /// <remarks>
        /// Pre: all floats finite; maxAltitudeM, maxShallowDepthM, and speed scales &gt;= 0.
        /// Post: immutable envelope matching arguments.
        /// Side effects: none.
        /// </remarks>
        public TraversalEnvelope(
            bool aerialActive,
            float maxAltitudeM,
            float airSpeedScale,
            bool canSurfaceSwim,
            bool canDive,
            float seaLevelM,
            float maxShallowDepthM,
            float waterSurfaceSpeedScale,
            float underwaterSpeedScale,
            bool enforceWaterBoundary,
            bool canGlide = false,
            bool canCliffClimb = false)
        {
            Cosmimera.Core.Contracts.Contract.Requires(
                math.isfinite(maxAltitudeM) && maxAltitudeM >= 0f,
                "maxAltitudeM must be finite and >= 0");
            Cosmimera.Core.Contracts.Contract.Requires(
                math.isfinite(airSpeedScale) && airSpeedScale >= 0f,
                "airSpeedScale must be finite and >= 0");
            Cosmimera.Core.Contracts.Contract.Requires(
                math.isfinite(seaLevelM),
                "seaLevelM must be finite");
            Cosmimera.Core.Contracts.Contract.Requires(
                math.isfinite(maxShallowDepthM) && maxShallowDepthM >= 0f,
                "maxShallowDepthM must be finite and >= 0");
            Cosmimera.Core.Contracts.Contract.Requires(
                math.isfinite(waterSurfaceSpeedScale) && waterSurfaceSpeedScale >= 0f,
                "waterSurfaceSpeedScale must be finite and >= 0");
            Cosmimera.Core.Contracts.Contract.Requires(
                math.isfinite(underwaterSpeedScale) && underwaterSpeedScale >= 0f,
                "underwaterSpeedScale must be finite and >= 0");

            AerialActive = aerialActive;
            MaxAltitudeM = maxAltitudeM;
            AirSpeedScale = airSpeedScale;
            CanSurfaceSwim = canSurfaceSwim;
            CanDive = canDive;
            SeaLevelM = seaLevelM;
            MaxShallowDepthM = maxShallowDepthM;
            WaterSurfaceSpeedScale = waterSurfaceSpeedScale;
            UnderwaterSpeedScale = underwaterSpeedScale;
            EnforceWaterBoundary = enforceWaterBoundary;
            CanGlide = canGlide;
            CanCliffClimb = canCliffClimb;
        }

        /// <summary>True when Fly or Levitate aerial motion is enabled.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool AerialActive { get; }

        /// <summary>Upper radial altitude limit above sea level in meters.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0f. Side effects: none.</remarks>
        public float MaxAltitudeM { get; }

        /// <summary>Horizontal/vertical air speed scale multiplier.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0f. Side effects: none.</remarks>
        public float AirSpeedScale { get; }

        /// <summary>True when the character can swim across water surface without sinking.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool CanSurfaceSwim { get; }

        /// <summary>True when the character can submerge deeper than <see cref="MaxShallowDepthM"/>.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool CanDive { get; }

        /// <summary>Reference water surface altitude above planet radius (m).</summary>
        /// <remarks>Pre: none. Post: finite float. Side effects: none.</remarks>
        public float SeaLevelM { get; }

        /// <summary>Maximum permitted water depth (m) without Dive (typically 1 m).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0f. Side effects: none.</remarks>
        public float MaxShallowDepthM { get; }

        /// <summary>Horizontal speed scale while swimming at the water surface.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0f. Side effects: none.</remarks>
        public float WaterSurfaceSpeedScale { get; }

        /// <summary>3D speed scale while submerged with Dive active.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0f. Side effects: none.</remarks>
        public float UnderwaterSpeedScale { get; }

        /// <summary>True when ocean surface/depth boundaries are enforced in FixedUpdate.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool EnforceWaterBoundary { get; }

        /// <summary>True when a party creature with <see cref="FieldUtility.Fly"/> enables wind-riding gliding.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool CanGlide { get; }

        /// <summary>True when a party creature with <c>FieldUtility.CliffClimb</c> enables climbing steep slopes and cliffs.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool CanCliffClimb { get; }
    }

    /// <summary>Rigidbody glue that walks a capsule over the planet using <see cref="SphericalMotor"/>.</summary>
    /// <remarks>
    /// Pre: <see cref="Configure"/> is called once before the first FixedUpdate; the GameObject has a Rigidbody and a
    ///      CapsuleCollider whose axis is the transform's local Y.
    /// Post: after each FixedUpdate the body's up equals the local planet up and its forward equals the motor facing.
    /// Side effects: owns Rigidbody velocity and rotation; reads physics via one SphereCast per FixedUpdate.
    /// Gravity is integrated by the motor rather than a separate PlanetGravity force: the motor overwrites velocity
    /// every step, so an external force would be applied and then discarded.
    /// </remarks>
    [RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider))]
    public sealed class SphericalCharacter : MonoBehaviour
    {
        [SerializeField] private float _walkSpeed = 5f;
        [SerializeField] private float _sprintSpeed = 8f;
        [SerializeField] private float _jumpHeight = 1.2f;
        [SerializeField] private float _maxSlopeDegrees = 50f;
        [SerializeField] private LayerMask _groundMask = ~0;

        private static PhysicsMaterial s_frictionless;

        private static PhysicsMaterial Frictionless => s_frictionless != null
            ? s_frictionless
            : s_frictionless = new PhysicsMaterial("SphericalCharacterFrictionless")
            {
                staticFriction = 0f,
                dynamicFriction = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum,
                bounciness = 0f,
                bounceCombine = PhysicsMaterialCombine.Minimum,
            };

        private Rigidbody _body;
        private CapsuleCollider _capsule;
        private PlanetConfig _planet;
        private MotorSettings _settings;
        private MotorState _state;
        private MotorInput _input;
        private JumpBuffer _jump;
        private bool _slamming;

        /// <summary>Suppresses jumping and aerial traversal while under Earth pressure.</summary>
        /// <remarks>Pre: set before physics. Post: blocks lift while true. Side effects: none.</remarks>
        public bool Weighted { get; set; }

        /// <summary>Forces an airborne character down along local gravity until landing.</summary>
        /// <remarks>Pre: configured. Post: no effect on land or in water. Side effects: cancels pending launch and glide.</remarks>
        public void HeavySlam()
        {
            Cosmimera.Core.Contracts.Contract.Requires(_configured, "Configure first");
            if (_state.Grounded || _inWaterTraversal) return;
            _slamming = true;
            _glideRequested = false;
            _pendingLaunchUp = 0f;
            _pendingLaunch = float3.zero;
        }
        private bool _configured;

        /// <summary>True while standing on walkable ground (updated each FixedUpdate).</summary>
        /// <remarks>Pre: none. Post: false before the first FixedUpdate. Side effects: none.</remarks>
        public bool IsGrounded => _state.Grounded;

        /// <summary>True while gliding with wind carry or thermal updraft lift.</summary>
        /// <remarks>Pre: none. Post: false when grounded, rolling, swimming, or flying. Side effects: none.</remarks>
        public bool IsGliding => _state.Gliding;

        /// <summary>True while climbing a steep slope or cliff wall with <c>CliffClimb</c>.</summary>
        /// <remarks>Pre: none. Post: false when grounded, gliding, swimming, or flying. Side effects: none.</remarks>
        public bool IsClimbing => _state.Climbing;

        /// <summary>Current visual bank roll angle (degrees, in [-28, 28]) while gliding.</summary>
        /// <remarks>Pre: none. Post: 0 when not gliding. Side effects: none.</remarks>
        public float GlideBankAngleDeg { get; private set; }

        /// <summary>Current velocity in world space (m/s).</summary>
        /// <remarks>Pre: none. Post: finite. Side effects: none.</remarks>
        public Vector3 Velocity => _state.Velocity;

        /// <summary>Locomotion speed in m/s before slope alignment and ground adhesion.</summary>
        /// <remarks>Pre: none. Post: non-negative, zero at rest. Side effects: none.</remarks>
        public float PlanarSpeed => math.length(_state.PlanarVelocity);

        /// <summary>Current walking speed budget for ground escape, including terrain and crouch.</summary>
        /// <remarks>Pre: none. Post: metres per second. Side effects: none.</remarks>
        public float WalkSpeedMps => _configured ? _settings.WalkSpeed : _walkSpeed;

        /// <summary>Gravity acceleration (m/s²) the motor applies; loose objects (PlanetGravity) fall at the same rate.</summary>
        /// <remarks>Pre: none. Post: &gt; 0 (the motor default before Configure). Side effects: none.</remarks>
        public float Gravity => _configured ? _settings.Gravity : MotorSettings.Default.Gravity;

        /// <summary>Current body forward, tangent to the planet.</summary>
        /// <remarks>Pre: Configure called. Post: unit, ⟂ local up. Side effects: none.</remarks>
        public Vector3 Facing
        {
            get
            {
                Cosmimera.Core.Contracts.Contract.Requires(_configured, "Configure has not been called");
                return _state.Facing;
            }
        }

        private float _terrainMoveSpeedScale = 1f;
        private float _terrainSprintSpeedScale = 1f;
        private float _terrainGroundAccelScale = 1f;
        private float _jumpHeightScale = 1f;
        private TraversalEnvelope _traversal;
        private float _verticalInput;
        private float _verticalCurrent;

        /// <summary>Sets the radial component of the local water current in m/s.</summary>
        /// <remarks>Pre: finite speed. Post: affects diving only. Side effects: replaces previous flow.</remarks>
        public void SetVerticalCurrent(float speed)
        {
            Cosmimera.Core.Contracts.Contract.Requires(math.isfinite(speed), "invalid current");
            _verticalCurrent = speed;
        }
        private bool _orbitalDrift;
        private float _cabinGravity = -1f;

        /// <summary>Sets local drift or rotating cabin gravity. Negative gravity restores the planet motor.</summary>
        /// <remarks>Pre: finite acceleration in m/s². Post: applies next physics step. Side effects: traversal only.</remarks>
        public void SetOrbitalMotion(bool drift, float gravity = -1f)
        {
            Cosmimera.Core.Contracts.Contract.Requires(math.isfinite(gravity), "invalid cabin gravity");
            // At the rotation axis there is no apparent weight. The ground motor requires positive gravity.
            _orbitalDrift = drift || gravity == 0f;
            _cabinGravity = gravity == 0f ? -1f : gravity;
        }
        private CrouchPosture _crouch;
        private DodgeRoll _roll;
        private float _standingCapsuleHeight = 1.8f;
        private float _standingCapsuleCenterY = 0.9f;
        private bool _inWaterTraversal;
        private float3 _lastSafeSurfaceDir;
        private float3 _pendingLaunch;
        private float _pendingLaunchUp;
        private bool _hasSafeSurfaceDir;
        private System.Func<float3, float> _ceilingAtDirection;
        private bool _wasUnderCeiling;
        private float3 _lastUnboundedDir;
        private bool _hasUnboundedDir;
        private bool _glideRequested;
        private float3 _windVelocity;
        private float _updraftLiftSpeed;
        private GroundContact _lastGround;

        /// <summary>True while the character is crouched on the ground.</summary>
        /// <remarks>Pre: none. Post: false when airborne/waterborne or standing up for an action. Side effects: none.</remarks>
        public bool IsCrouching => _crouch.IsCrouching;

        /// <summary>True while an active dodge roll is running.</summary>
        /// <remarks>Pre: none. Post: false when idle, aerial, or waterborne. Side effects: none.</remarks>
        public bool IsRolling => _roll.IsActive;

        /// <summary>True while swimming on the water surface or diving underwater.</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool IsInWater => _inWaterTraversal;

        /// <summary>True while aerial traversal (Fly or Levitate) is active.</summary>
        /// <remarks>Pre: none. Post: mirrors <see cref="TraversalEnvelope.AerialActive"/>. Side effects: none.</remarks>
        public bool IsAerial => _traversal.AerialActive;

        /// <summary>True while the character is transitioning from crouch to standing to execute a queued action.</summary>
        /// <remarks>Pre: none. Post: cleared once <see cref="TickStandUpAction"/> completes. Side effects: none.</remarks>
        public bool IsStandingUpForAction => _crouch.IsStandingUpForAction;

        /// <summary>True when grounded crouch toggling is permitted (neither flying nor in water traversal).</summary>
        /// <remarks>Pre: none. Post: bool. Side effects: none.</remarks>
        public bool CanGroundCrouch => !_traversal.AerialActive && !_inWaterTraversal;

        /// <summary>Current radial altitude above <see cref="PlanetConfig.Radius"/> (m).</summary>
        /// <remarks>Pre: none. Post: finite altitude after Configure; 0 before Configure. Side effects: none.</remarks>
        public float AltitudeM => _configured ? _planet.Altitude(_body.position) : 0f;

        /// <summary>True when the current traversal envelope permits wind-riding gliding (granted by a creature with Fly).</summary>
        /// <remarks>Pre: none. Post: mirrors <see cref="TraversalEnvelope.CanGlide"/>. Side effects: none.</remarks>
        public bool CanGlide => _traversal.CanGlide;

        /// <summary>True when the current traversal envelope permits steep-cliff climbing (granted by a creature with CliffClimb).</summary>
        /// <remarks>Pre: none. Post: mirrors <see cref="TraversalEnvelope.CanCliffClimb"/>. Side effects: none.</remarks>
        public bool CanCliffClimb => _traversal.CanCliffClimb;

        /// <summary>Updates active spatial traversal rules (Swim, Dive, Fly, Levitate, Glide, CliffClimb, water boundaries).</summary>
        /// <remarks>Pre: none. Post: following FixedUpdate steps enforce <paramref name="envelope"/>; revoking CanGlide/CanCliffClimb cancels active states. Side effects: mutates traversal state.</remarks>
        public void SetTraversalEnvelope(in TraversalEnvelope envelope)
        {
            _traversal = envelope;
            if (!envelope.CanGlide)
            {
                _glideRequested = false;
                _state.Gliding = false;
            }

            if (!envelope.CanCliffClimb)
            {
                _state.Climbing = false;
            }
        }

        /// <summary>Sets an optional per-direction altitude ceiling (m above planet radius), or null for none.</summary>
        /// <remarks>
        /// REQ: 無天花板的地城要限高，不可讓玩家越過邊牆。
        /// Pre: <paramref name="ceilingAtDirection"/> returns a finite altitude (m) when capped or float.PositiveInfinity when uncapped.
        /// Post: FixedUpdate caps ground and aerial altitude to the returned ceiling and blocks high-altitude entry from uncapped space.
        /// Side effects: stores provider and resets entry-tracking state.
        /// </remarks>
        public void SetCeilingProvider(System.Func<float3, float> ceilingAtDirection)
        {
            _ceilingAtDirection = ceilingAtDirection;
            _wasUnderCeiling = false;
            _hasUnboundedDir = false;
        }

        /// <summary>Sets vertical intent in [-1, 1] used during Fly, Levitate, or Dive movement.</summary>
        /// <remarks>Pre: <paramref name="vertical"/> is finite. Post: clamped vertical axis stored. Side effects: none.</remarks>
        public void SetVerticalInput(float vertical)
        {
            Cosmimera.Core.Contracts.Contract.Requires(math.isfinite(vertical), "vertical must be finite");
            _verticalInput = math.clamp(vertical, -1f, 1f);
        }

        /// <summary>Sets local world-space wind velocity and thermal updraft climb speed for wind-riding gliding.</summary>
        /// <remarks>
        /// Pre: windVelocity finite; updraftLiftSpeed finite and in [0, 30].
        /// Post: subsequent motor steps apply wind carry and updraft lift while gliding.
        /// Side effects: stores airflow fields.
        /// </remarks>
        public void SetAirflow(Vector3 windVelocity, float updraftLiftSpeed)
        {
            Cosmimera.Core.Contracts.Contract.Requires(
                math.all(math.isfinite((float3)windVelocity)) &&
                math.isfinite(updraftLiftSpeed) && updraftLiftSpeed >= 0f && updraftLiftSpeed <= 30f,
                "windVelocity finite; updraftLiftSpeed in [0, 30]");
            _windVelocity = windVelocity;
            _updraftLiftSpeed = updraftLiftSpeed;
        }

        /// <summary>Toggles gliding when airborne with sufficient ground clearance (or inside an updraft).</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns updated IsGliding intent; false when grounded, aerial-override active, waterborne, or rolling.
        /// Side effects: mutates glide request state.
        /// </remarks>
        public bool TryToggleGlide()
        {
            if (_glideRequested || _state.Gliding)
            {
                _glideRequested = false;
                _state.Gliding = false;
                return false;
            }

            if (!CanGlideNow())
            {
                return false;
            }

            _glideRequested = true;
            _state.Gliding = true;
            return true;
        }

        /// <summary>Explicitly sets gliding state when allowed, or cancels gliding when false.</summary>
        /// <remarks>Pre: none. Post: glide intent updated. Side effects: mutates glide request state.</remarks>
        public void SetGliding(bool gliding)
        {
            if (!gliding)
            {
                _glideRequested = false;
                _state.Gliding = false;
                return;
            }

            if (CanGlideNow())
            {
                _glideRequested = true;
                _state.Gliding = true;
            }
        }

        private bool CanGlideNow()
        {
            if (!_configured || !_traversal.CanGlide || _state.Grounded || _traversal.AerialActive || _inWaterTraversal || _roll.IsActive || _crouch.IsCrouching)
            {
                return false;
            }

            if (_updraftLiftSpeed > 0f)
            {
                return true;
            }

            return !_lastGround.Hit || _lastGround.Distance >= GlideSettings.MinGlideClearanceM;
        }

        /// <summary>Teleports the character to <paramref name="worldPosition"/> at rest and resyncs motor orientation state.</summary>
        /// <remarks>
        /// Pre: <see cref="Configure"/> called; <paramref name="worldPosition"/> is finite and not at planet center.
        /// Post: body and transform are at <paramref name="worldPosition"/> with zero linear velocity and a valid tangent facing.
        /// Side effects: mutates Rigidbody position, velocity, rotation, and transform.
        /// </remarks>
        public void Teleport(Vector3 worldPosition)
        {
            Cosmimera.Core.Contracts.Contract.Requires(_configured, "Configure has not been called");
            float3 pos = worldPosition;
            Cosmimera.Core.Contracts.Contract.Requires(
                math.all(math.isfinite(pos)) && math.lengthsq(pos - _planet.Center) > 1e-4f,
                "worldPosition must be finite and away from planet center");

            float3 up = PlanetFrame.At(_planet, pos).Up;
            float3 facing = SphericalMotor.TangentOr(transform.forward, up, PlanetFrame.FromUp(up).North);
            _body.linearVelocity = Vector3.zero;
            _body.position = worldPosition;
            transform.position = worldPosition;
            _state = SphericalMotor.Initial(up, facing);
            _roll = default;
            _glideRequested = false;
            GlideBankAngleDeg = 0f;
            _hasSafeSurfaceDir = false;
            _wasUnderCeiling = false;
            _hasUnboundedDir = false;
            ApplyRotation(up, _state.Facing, immediate: true);
        }

        /// <summary>Applies landform movement and friction multipliers (1 = neutral).</summary>
        /// <remarks>
        /// REQ: docs/design/planet-world.md#地貌行動影響.
        /// Pre: all multipliers finite and &gt; 0.
        /// Post: motor settings scale walk, sprint, and ground acceleration accordingly while remaining valid.
        /// Side effects: updates motor settings.
        /// </remarks>
        public void SetTerrainModifiers(float moveSpeedMultiplier, float sprintSpeedMultiplier, float groundAccelerationMultiplier)
        {
            Cosmimera.Core.Contracts.Contract.Requires(
                math.isfinite(moveSpeedMultiplier) && moveSpeedMultiplier > 0f &&
                math.isfinite(sprintSpeedMultiplier) && sprintSpeedMultiplier > 0f &&
                math.isfinite(groundAccelerationMultiplier) && groundAccelerationMultiplier > 0f,
                "terrain multipliers must be finite and > 0");
            _terrainMoveSpeedScale = moveSpeedMultiplier;
            _terrainSprintSpeedScale = sprintSpeedMultiplier;
            _terrainGroundAccelScale = groundAccelerationMultiplier;
            if (_configured)
            {
                ApplyMotorSettings();
            }
        }

        /// <summary>Scales jump height (e.g. by weather deposits on the ground).</summary>
        /// <remarks>
        /// REQ: docs/design/weather.md#地表累積.
        /// Pre: multiplier finite and in (0, 1].
        /// Post: the next jump rises to the serialized jump height × multiplier.
        /// Side effects: reapplies motor settings when configured.
        /// </remarks>
        public void SetJumpHeightMultiplier(float multiplier)
        {
            Cosmimera.Core.Contracts.Contract.Requires(math.isfinite(multiplier) && multiplier > 0f && multiplier <= 1f,
                "jump multiplier must be in (0, 1]");
            if (multiplier == _jumpHeightScale) return;
            _jumpHeightScale = multiplier;
            if (_configured)
            {
                ApplyMotorSettings();
            }
        }

        /// <summary>Toggles ground crouch posture when allowed (grounded and neither flying nor swimming).</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: returns updated <see cref="IsCrouching"/> state; always false when flying or swimming.
        /// Side effects: updates capsule collider height and motor walk speed when configured.
        /// </remarks>
        public bool ToggleCrouch()
        {
            _crouch.TryToggle(CanGroundCrouch);
            ApplyPostureState();
            return _crouch.IsCrouching;
        }

        /// <summary>Explicitly sets ground crouch posture, standing up immediately if disallowed.</summary>
        /// <remarks>
        /// Pre: none.
        /// Post: <see cref="IsCrouching"/> equals <paramref name="crouching"/> &amp;&amp; ground crouch permitted.
        /// Side effects: updates capsule collider height and motor walk speed when configured.
        /// </remarks>
        public void SetCrouching(bool crouching)
        {
            _crouch.SetCrouching(crouching, CanGroundCrouch);
            ApplyPostureState();
        }

        /// <summary>
        /// Checks whether <paramref name="action"/> requires standing up from crouch; if so, exits crouch and queues stand-up.
        /// </summary>
        /// <remarks>
        /// Pre: <paramref name="nowMs"/> &gt;= 0.
        /// Post: returns true iff the character was crouched and <paramref name="action"/> requires standing first.
        /// Side effects: clears crouch posture and updates collider/speed when returning true.
        /// </remarks>
        public bool PrepareActionFromCrouch(PostureActionKind action, long nowMs)
        {
            bool startedStandUp = _crouch.OnActionRequested(action, nowMs);
            if (startedStandUp)
            {
                ApplyPostureState();
            }

            return startedStandUp;
        }

        /// <summary>Polls whether a queued stand-up transition has finished at <paramref name="nowMs"/>.</summary>
        /// <remarks>
        /// Pre: <paramref name="nowMs"/> &gt;= 0.
        /// Post: returns true and outputs <paramref name="readyAction"/> when the stand-up transition completes.
        /// Side effects: clears pending stand-up state on completion.
        /// </remarks>
        public bool TickStandUpAction(long nowMs, out PostureActionKind readyAction) =>
            _crouch.TickStandUp(nowMs, out readyAction);

        private void ApplyPostureState()
        {
            if (!_configured)
            {
                return;
            }

            if (_capsule != null)
            {
                float footY = _standingCapsuleCenterY - _standingCapsuleHeight * 0.5f;
                float targetHeight = _crouch.IsCrouching
                    ? math.max(_capsule.radius * 2f, _standingCapsuleHeight * CrouchPosture.DefaultCapsuleHeightScale)
                    : _standingCapsuleHeight;
                _capsule.height = targetHeight;
                Vector3 center = _capsule.center;
                center.y = footY + targetHeight * 0.5f;
                _capsule.center = center;
            }

            ApplyMotorSettings();
        }

        private void ApplyMotorSettings()
        {
            MotorSettings baseSettings = MotorSettings.Default;
            _settings = baseSettings;
            float crouchScale = CrouchPosture.ResolveSpeedMultiplier(_crouch.IsCrouching);
            _settings.WalkSpeed = math.min(MotorSettings.MaxSpeed, _walkSpeed * _terrainMoveSpeedScale * crouchScale);
            _settings.SprintSpeed = math.clamp(_sprintSpeed * _terrainSprintSpeedScale, _settings.WalkSpeed, MotorSettings.MaxSpeed);
            _settings.GroundAcceleration = math.min(MotorSettings.MaxAcceleration, baseSettings.GroundAcceleration * _terrainGroundAccelScale);
            _settings.JumpHeight = _jumpHeight * _jumpHeightScale;
            _settings.MaxSlopeDegrees = _maxSlopeDegrees;
            Cosmimera.Core.Contracts.Contract.Requires(_settings.IsValid, "serialized motor tuning is out of range (MotorSettings.IsValid)");
        }

        /// <summary>Binds the character to <paramref name="planet"/> and resets motion, keeping the current position.</summary>
        /// <remarks>
        /// Pre: planet.IsValid; the transform is not at the planet centre.
        /// Post: Rigidbody has useGravity == false, rotation frozen (the motor rotates it), interpolation on; capsule is
        ///       frictionless; body up ==
        ///       local up; motor state at rest facing the current forward projected on the tangent plane.
        /// Side effects: mutates Rigidbody settings and transform rotation.
        /// </remarks>
        public void Configure(in PlanetConfig planet)
        {
            Cosmimera.Core.Contracts.Contract.Requires(planet.IsValid, "planet must be valid");
            _planet = planet;
            _body = GetComponent<Rigidbody>();
            _capsule = GetComponent<CapsuleCollider>();
            _standingCapsuleHeight = _capsule.height;
            _standingCapsuleCenterY = _capsule.center.y;
            _crouch = default;
            _roll = default;
            _inWaterTraversal = false;
            Weighted = false;
            _slamming = false;
            _body.useGravity = false;
            _body.freezeRotation = true;
            _body.interpolation = RigidbodyInterpolation.Interpolate;
            _body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            // The motor presses the body into the ground (StickSpeed) and sets velocity itself; with default friction
            // that press becomes drag and halves walking speed (measured 9.7 m instead of 25 m in 5 s).
            _capsule.sharedMaterial = Frictionless;

            ApplyMotorSettings();

            float3 up = PlanetFrame.At(planet, transform.position).Up;
            float3 facing = SphericalMotor.TangentOr(transform.forward, up, PlanetFrame.FromUp(up).North);
            _state = SphericalMotor.Initial(up, facing);
            ApplyRotation(up, _state.Facing, immediate: true);
            _configured = true;
        }

        /// <summary>Sets the intent used by the following fixed steps.</summary>
        /// <remarks>
        /// Pre: move and viewForward finite (move longer than 1 is normalised; viewForward may have any length).
        /// Post: jumpPressed is buffered for JumpBuffer.WindowSeconds or until a jump starts, so a press in a frame
        ///       without a fixed step (or just before landing) is kept.
        /// Side effects: mutates pending input.
        /// </remarks>
        public void SetInput(Vector2 move, Vector3 viewForward, bool sprint, bool jumpPressed)
        {
            Cosmimera.Core.Contracts.Contract.Requires(math.all(math.isfinite((float2)move)) && math.all(math.isfinite((float3)viewForward)),
                "move and viewForward must be finite");
            _input.Move = math.lengthsq((float2)move) > 1f ? math.normalize((float2)move) : (float2)move;
            _input.ViewForward = viewForward;
            _input.Sprint = sprint;
            if (sprint && math.lengthsq((float2)move) > 1e-4f && _crouch.IsCrouching)
            {
                SetCrouching(false);
            }
            if (jumpPressed)
            {
                _jump.Press(Time.time);
            }
        }

        private void FixedUpdate()
        {
            if (!_configured)
            {
                return;
            }

            float3 position = _body.position;
            float3 up = PlanetFrame.At(_planet, position).Up;
            float ceiling = _ceilingAtDirection != null ? _ceilingAtDirection(up) : float.PositiveInfinity;
            float3 blockedInward = float3.zero;
            if (math.isfinite(ceiling))
            {
                float altitude = _planet.Altitude(position);
                if (!_wasUnderCeiling && altitude > ceiling + 0.05f)
                {
                    if (_hasUnboundedDir)
                    {
                        // Entered a height-capped zone from uncapped airspace: push back horizontally instead of dropping inside.
                        float3 enteredDir = up;
                        up = _lastUnboundedDir;
                        position = _planet.ToWorld(up, altitude);
                        _body.position = position;
                        blockedInward = SphericalMotor.TangentOr(enteredDir - up, up, _state.Facing);
                        float inwardSpeed = math.dot(_state.PlanarVelocity, blockedInward);
                        if (inwardSpeed > 0f)
                        {
                            _state.PlanarVelocity -= blockedInward * inwardSpeed;
                            _state.Velocity = _state.PlanarVelocity + up * _state.VerticalSpeed;
                            _body.linearVelocity = _state.Velocity;
                        }

                        ceiling = _ceilingAtDirection(up);
                    }
                    else
                    {
                        position = _planet.ToWorld(up, ceiling);
                        _body.position = position;
                        _wasUnderCeiling = true;
                    }
                }
                else
                {
                    _wasUnderCeiling = true;
                }
            }
            else
            {
                _wasUnderCeiling = false;
                _lastUnboundedDir = up;
                _hasUnboundedDir = true;
            }

            GroundContact ground = ProbeGround(position, up);
            _lastGround = ground;

            if (_state.Grounded || _inWaterTraversal) _slamming = false;
            if (_orbitalDrift || (_traversal.AerialActive && !Weighted && !_slamming))
            {
                _inWaterTraversal = false;
                _roll = default;
                _glideRequested = false;
                GlideBankAngleDeg = 0f;
                if (_crouch.IsCrouching) SetCrouching(false);
                StepAerial(position, up, ground, ceiling, blockedInward);
                return;
            }

            if (_traversal.EnforceWaterBoundary)
            {
                float altitude = _planet.Altitude(position);
                float depth = _traversal.SeaLevelM - altitude;

                if (_traversal.CanDive && depth > 0.05f && (_verticalInput < 0f || depth > 0.35f))
                {
                    _inWaterTraversal = true;
                    if (_crouch.IsCrouching) SetCrouching(false);
                    StepUnderwaterSwim(up, ground, altitude, depth);
                    return;
                }

                if (_traversal.CanSurfaceSwim && depth >= 0.2f)
                {
                    if (ground.Hit && altitude - ground.Distance >= _traversal.SeaLevelM - 0.15f && _verticalInput >= 0f)
                    {
                        _inWaterTraversal = false;
                        _lastSafeSurfaceDir = up;
                        _hasSafeSurfaceDir = true;
                        StepGroundMotor(up, ground, ceiling, blockedInward);
                        return;
                    }

                    _inWaterTraversal = true;
                    if (_crouch.IsCrouching) SetCrouching(false);
                    StepSurfaceSwim(up, altitude, depth);
                    return;
                }

                if (depth <= _traversal.MaxShallowDepthM)
                {
                    _inWaterTraversal = false;
                    _lastSafeSurfaceDir = up;
                    _hasSafeSurfaceDir = true;
                    StepGroundMotor(up, ground, ceiling, blockedInward);
                    return;
                }

                _inWaterTraversal = true;
                _glideRequested = false;
                GlideBankAngleDeg = 0f;
                if (_crouch.IsCrouching) SetCrouching(false);
                ClampDeepWaterEntry(up);
                return;
            }

            _inWaterTraversal = false;
            StepGroundMotor(up, ground, ceiling, blockedInward);
        }

        private void StepGroundMotor(float3 up, GroundContact ground, float ceiling, float3 blockedInward)
        {
            if (!_state.Grounded)
            {
                // Feed back what physics actually did vertically: a ceiling stops a jump, a steep slope holds the body,
                // and without this the motor's own integration would keep accelerating a body that is not falling.
                // Clamped into the motor's state domain (sol r4 N4); only a broken physics step gets near 1e4 m/s.
                _state.VerticalSpeed = math.clamp(math.dot((float3)_body.linearVelocity, _state.Up),
                    -SphericalMotor.MaxStateSpeed, SphericalMotor.MaxStateSpeed);
            }

            // Expiry is decided before the step, so a stale press can never reach the motor (sol P1-05 F1).
            bool forcedDown = Weighted || _slamming;
            if (forcedDown)
            {
                _jump.Consume();
                _glideRequested = false;
                if (_slamming) _state.VerticalSpeed = math.min(-12f, _state.VerticalSpeed);
            }
            _input.Jump = !forcedDown && _jump.IsPending(Time.time);
            bool isRolling = _roll.Step(up, Time.fixedDeltaTime, out float3 rollVelocity);
            if (!forcedDown && _traversal.CanGlide && _updraftLiftSpeed > 0f && !_state.Grounded && !isRolling && _verticalInput > 0.5f && !_traversal.AerialActive && !_inWaterTraversal)
            {
                _glideRequested = true;
            }

            var glideInput = new GlideInput
            {
                Gliding = _traversal.CanGlide && _glideRequested && !isRolling,
                WindVelocity = _windVelocity,
                UpdraftLiftSpeed = _updraftLiftSpeed,
            };
            ClimbInput climbInput = default;
            if (!forcedDown && _traversal.CanCliffClimb && !_traversal.AerialActive && !_inWaterTraversal && !isRolling && !glideInput.Gliding)
            {
                float3 probeDir = TangentMoveDirection(up);
                if (math.lengthsq(probeDir) <= 1e-6f)
                {
                    probeDir = _state.Facing;
                }

                float3 probeOrigin = (float3)_body.position + up * _capsule.center.y;
                if (Physics.SphereCast(probeOrigin, _capsule.radius * 0.85f, probeDir, out RaycastHit wallHit,
                    ClimbSettings.WallProbeDistanceM, _groundMask, QueryTriggerInteraction.Ignore))
                {
                    climbInput = new ClimbInput
                    {
                        CanClimb = true,
                        WallHit = true,
                        WallNormal = math.normalize((float3)wallHit.normal),
                    };
                }
                else
                {
                    climbInput = new ClimbInput { CanClimb = true };
                }
            }

            MotorSettings motor = _settings;
            if (_cabinGravity >= 0f) motor.Gravity = math.min(_cabinGravity, MotorSettings.MaxAcceleration);
            _state = SphericalMotor.Step(motor, _state, _input, ground, up, Time.fixedDeltaTime, isRolling, rollVelocity, glideInput, climbInput);
            if (_state.Grounded || isRolling)
            {
                _glideRequested = false;
            }

            if (_state.Gliding)
            {
                float3 desiredDir = TangentMoveDirection(up);
                float signedTurn = math.lengthsq(desiredDir) > 1e-6f
                    ? math.dot(math.cross(_state.Facing, desiredDir), up)
                    : 0f;
                float targetBank = math.clamp(signedTurn * 28f, -28f, 28f);
                GlideBankAngleDeg = math.lerp(GlideBankAngleDeg, targetBank, math.saturate(Time.fixedDeltaTime * 8f));
            }
            else
            {
                GlideBankAngleDeg = math.lerp(GlideBankAngleDeg, 0f, math.saturate(Time.fixedDeltaTime * 10f));
            }
            if (_state.JumpStarted)
            {
                _jump.Consume();
            }

            if (_slamming) _pendingLaunchUp = 0f;
            if (_pendingLaunchUp > 0f)
            {
                // Thrown like a jump the player did not ask for: airborne at once, the shove decays under air control.
                float3 shove = _pendingLaunch - up * math.dot(_pendingLaunch, up);
                _state.PlanarVelocity = _state.PlanarVelocity + shove;
                _state.VerticalSpeed = math.max(_state.VerticalSpeed, _pendingLaunchUp);
                _state.Grounded = false;
                _state.Velocity = _state.PlanarVelocity + up * _state.VerticalSpeed;
                _pendingLaunch = float3.zero;
                _pendingLaunchUp = 0f;
            }

            if (math.lengthsq(blockedInward) > 0f)
            {
                float inward = math.dot(_state.PlanarVelocity, blockedInward);
                if (inward > 0f)
                {
                    _state.PlanarVelocity -= blockedInward * inward;
                }
            }

            if (math.isfinite(ceiling))
            {
                float altitude = _planet.Altitude(_body.position);
                if (_state.VerticalSpeed > 0f)
                {
                    float remaining = ceiling - altitude;
                    float maxUp = remaining <= 0f ? 0f : remaining / Time.fixedDeltaTime;
                    _state.VerticalSpeed = math.min(_state.VerticalSpeed, maxUp);
                }

                if (altitude > ceiling + 0.02f)
                {
                    _body.position = _planet.ToWorld(up, ceiling);
                }

                _state.Velocity = _state.PlanarVelocity + up * _state.VerticalSpeed;
            }

            _body.linearVelocity = _state.Velocity;
            ApplyRotation(up, _state.Facing, immediate: false);
        }

        /// <summary>Throws the character: an upward pop plus a sideways shove, as from ground cracking open beneath it.</summary>
        /// <remarks>
        /// REQ: planet-world.md#地震噴發. Pre: tangentVelocity finite (its vertical part is dropped); upSpeed in (0, 30].
        /// Post: applied on the next ground-motor step (held while flying, swimming or diving); a second call before
        ///       then replaces the first. Side effects: pending motor state.
        /// </remarks>
        public void Launch(Vector3 tangentVelocity, float upSpeed)
        {
            Cosmimera.Core.Contracts.Contract.Requires(math.all(math.isfinite((float3)tangentVelocity)) && upSpeed > 0f && upSpeed <= 30f,
                "tangentVelocity finite; upSpeed in (0, 30]");
            _pendingLaunch = tangentVelocity;
            _pendingLaunchUp = upSpeed;
        }

        /// <summary>Starts a directional dodge roll over <paramref name="durationSeconds"/> covering <paramref name="distanceM"/>.</summary>
        /// <remarks>
        /// REQ: docs/design/combat.md#完美閃避 — moves at constant speed along the current Move input (backward when idle) without turning.
        /// Pre: <see cref="Configure"/> called; <paramref name="distanceM"/> and <paramref name="durationSeconds"/> finite and &gt; 0;
        ///      distanceM / durationSeconds ≤ SphericalMotor.MaxStateSpeed.
        /// Post: following ground-motor steps move at constant speed in the resolved tangent direction until durationSeconds elapses,
        ///       or until cancelled by Teleport or aerial/water traversal.
        /// Side effects: mutates active roll state.
        /// </remarks>
        public void StartRoll(float distanceM, float durationSeconds)
        {
            Cosmimera.Core.Contracts.Contract.Requires(_configured, "Configure has not been called");
            Cosmimera.Core.Contracts.Contract.Requires(math.isfinite(distanceM) && distanceM > 0f, "distanceM must be finite and > 0");
            Cosmimera.Core.Contracts.Contract.Requires(math.isfinite(durationSeconds) && durationSeconds > 0f, "durationSeconds must be finite and > 0");
            float3 viewForward = math.lengthsq(_input.ViewForward) > 0f ? _input.ViewForward : (float3)_state.Facing;
            _roll = DodgeRoll.Start(_input.Move, viewForward, _state.Facing, _state.Up, distanceM, durationSeconds);
        }

        private void StepAerial(float3 position, float3 up, GroundContact ground, float ceiling, float3 blockedInward)
        {
            float altitude = _planet.Altitude(position);
            float baseSpeed = (_input.Sprint ? _sprintSpeed : _walkSpeed) * _traversal.AirSpeedScale;
            float dt = Time.fixedDeltaTime;
            float climb = _verticalInput * baseSpeed;
            float maxAlt = _orbitalDrift ? ceiling : math.min(_traversal.MaxAltitudeM, ceiling);
            float3 drift = float3.zero;
            if (_orbitalDrift)
            {
                // Read post-collision velocity so a wall cancels thrust instead of storing it.
                float3 velocity = _body.linearVelocity;
                float radial = math.dot(velocity, up);
                float impulse = _settings.AirAcceleration * dt;
                bool grab = ground.Hit && ground.Distance <= 0.05f && _verticalInput < 0f;
                drift = grab ? float3.zero : velocity - up * radial + TangentMoveDirection(up) * impulse;
                drift *= math.min(1f, _sprintSpeed / math.max(0.001f, math.length(drift)));
                climb = grab ? 0f : math.clamp(radial + _verticalInput * impulse, -_walkSpeed, _walkSpeed);
            }

            if (climb > 0f)
            {
                float remaining = maxAlt - altitude;
                climb = remaining <= 0f ? 0f : math.min(climb, remaining / dt);
            }

            if (altitude > maxAlt + 0.02f)
            {
                _body.position = _planet.ToWorld(up, maxAlt);
            }

            float minFloor = _traversal.EnforceWaterBoundary && !_traversal.CanDive
                ? _traversal.SeaLevelM - _traversal.MaxShallowDepthM
                : float.NegativeInfinity;
            if (climb < 0f && math.isfinite(minFloor))
            {
                float room = altitude - minFloor;
                climb = room <= 0f ? 0f : math.max(climb, -room / dt);
            }

            if (altitude < minFloor)
            {
                _body.position = _planet.ToWorld(up, minFloor);
            }

            if (ground.Hit && ground.Distance <= 0.03f && climb < 0f)
            {
                climb = 0f;
            }

            float3 moveDir = _orbitalDrift ? drift : TangentMoveDirection(up);
            if (math.lengthsq(blockedInward) > 0f)
            {
                float inward = math.dot(moveDir, blockedInward);
                if (inward > 0f)
                {
                    moveDir -= blockedInward * inward;
                }
            }

            float3 facing = math.lengthsq(moveDir) > 1e-6f
                ? RotateFacingToward(up, _state.Facing, moveDir, Time.fixedDeltaTime)
                : _state.Facing;
            bool grounded = ground.Hit && ground.Distance <= 0.05f && climb <= 0f;
            SyncMotorState(up, facing, _orbitalDrift ? moveDir : moveDir * baseSpeed, climb, grounded);
            _body.linearVelocity = _state.Velocity;
            ApplyRotation(_state.Up, _state.Facing, immediate: false);
        }

        private void StepSurfaceSwim(float3 up, float altitude, float depth)
        {
            float speed = (_input.Sprint ? _sprintSpeed : _walkSpeed) * _traversal.WaterSurfaceSpeedScale;
            float radialVel = math.clamp((_traversal.SeaLevelM - altitude) * 6f, -4f, 4f);
            float minAlt = _traversal.SeaLevelM - _traversal.MaxShallowDepthM;
            if (!_traversal.CanDive && altitude < minAlt)
            {
                _body.position = _planet.ToWorld(up, minAlt);
                radialVel = math.max(0f, radialVel);
            }

            float3 moveDir = TangentMoveDirection(up);
            float3 facing = math.lengthsq(moveDir) > 1e-6f
                ? RotateFacingToward(up, _state.Facing, moveDir, Time.fixedDeltaTime)
                : _state.Facing;
            SyncMotorState(up, facing, moveDir * speed, radialVel, grounded: false);
            _body.linearVelocity = _state.Velocity;
            _lastSafeSurfaceDir = _state.Up;
            _hasSafeSurfaceDir = true;
            ApplyRotation(_state.Up, _state.Facing, immediate: false);
        }

        private void StepUnderwaterSwim(float3 up, GroundContact ground, float altitude, float depth)
        {
            float speed = (_input.Sprint ? _sprintSpeed : _walkSpeed) * _traversal.UnderwaterSpeedScale;
            float climb = _verticalInput * speed + _verticalCurrent;
            if (altitude >= _traversal.SeaLevelM && climb > 0f)
            {
                climb = 0f;
            }

            if (ground.Hit && ground.Distance <= 0.03f && climb < 0f)
            {
                climb = 0f;
            }

            float3 moveDir = TangentMoveDirection(up);
            float3 facing = math.lengthsq(moveDir) > 1e-6f
                ? RotateFacingToward(up, _state.Facing, moveDir, Time.fixedDeltaTime)
                : _state.Facing;
            bool grounded = ground.Hit && ground.Distance <= 0.05f && climb <= 0f;
            SyncMotorState(up, facing, moveDir * speed, climb, grounded);
            _body.linearVelocity = _state.Velocity;
            if (depth <= _traversal.MaxShallowDepthM)
            {
                _lastSafeSurfaceDir = _state.Up;
                _hasSafeSurfaceDir = true;
            }

            ApplyRotation(_state.Up, _state.Facing, immediate: false);
        }

        private void ClampDeepWaterEntry(float3 up)
        {
            float clampedAlt = _traversal.SeaLevelM - _traversal.MaxShallowDepthM;
            float3 pushTangent = _hasSafeSurfaceDir
                ? SphericalMotor.TangentOr(_lastSafeSurfaceDir - up, up, -_state.Facing)
                : -SphericalMotor.TangentOr(_state.Facing, up, PlanetFrame.FromUp(up).North);
            float3 safePos = _planet.ToWorld(up, clampedAlt) + pushTangent * 0.25f;
            _body.position = safePos;
            float3 safeUp = PlanetFrame.At(_planet, safePos).Up;
            SyncMotorState(safeUp, _state.Facing, float3.zero, 0f, grounded: false);
            _body.linearVelocity = Vector3.zero;
            ApplyRotation(_state.Up, _state.Facing, immediate: false);
        }

        private void SyncMotorState(float3 up, float3 facing, float3 planarVelocity, float verticalSpeed, bool grounded)
        {
            float3 unitUp = math.normalize(up);
            float3 tangentFacing = SphericalMotor.TangentOr(facing, unitUp, PlanetFrame.FromUp(unitUp).North);
            float3 tangentVel = planarVelocity - unitUp * math.dot(planarVelocity, unitUp);
            _state.Up = unitUp;
            _state.Facing = tangentFacing;
            _state.PlanarVelocity = tangentVel;
            _state.VerticalSpeed = grounded ? 0f : math.clamp(verticalSpeed, -SphericalMotor.MaxStateSpeed, SphericalMotor.MaxStateSpeed);
            _state.Grounded = grounded;
            _state.JumpStarted = false;
            _state.Velocity = tangentVel + unitUp * _state.VerticalSpeed;
        }

        private float3 TangentMoveDirection(float3 up)
        {
            float3 fallback = SphericalMotor.TangentOr(_state.Facing, up, PlanetFrame.FromUp(up).North);
            float3 camFwd = SphericalMotor.TangentOr(_input.ViewForward, up, fallback);
            float3 camRight = math.normalize(math.cross(up, camFwd));
            float3 desired = camFwd * _input.Move.y + camRight * _input.Move.x;
            return math.lengthsq(desired) > 1e-6f ? math.normalize(desired) : float3.zero;
        }

        private float3 RotateFacingToward(float3 up, float3 currentFacing, float3 desiredDir, float dt)
        {
            float3 cur = SphericalMotor.TangentOr(currentFacing, up, desiredDir);
            float3 tgt = SphericalMotor.TangentOr(desiredDir, up, cur);
            float maxRad = math.radians(_settings.TurnRateDegrees) * dt;
            float dot = math.clamp(math.dot(cur, tgt), -1f, 1f);
            float angle = math.acos(dot);
            if (angle <= maxRad || angle < 1e-4f)
            {
                return tgt;
            }

            float t = maxRad / angle;
            return SphericalMotor.TangentOr(math.lerp(cur, tgt, t), up, tgt);
        }

        private GroundContact ProbeGround(float3 position, float3 up)
        {
            float radius = _capsule.radius * 0.95f;
            float halfHeight = math.max(_capsule.height * 0.5f, _capsule.radius);
            // Start inside the lower hemisphere so ground already touching the capsule is still reported.
            float3 bottomSphere = position + up * (_capsule.center.y - halfHeight + _capsule.radius);
            float3 origin = bottomSphere + up * 0.1f;
            float maxDistance = 0.1f + _settings.SnapDistance + 0.5f;
            if (!Physics.SphereCast(origin, radius, -up, out RaycastHit hit, maxDistance, _groundMask, QueryTriggerInteraction.Ignore))
            {
                return default;
            }

            return new GroundContact
            {
                Hit = true,
                Normal = math.normalize((float3)hit.normal),
                // Gap between the capsule's bottom and the ground; the 0.05 radius shrink sinks the probe sphere.
                Distance = math.max(0f, hit.distance - 0.1f - (_capsule.radius - radius)),
            };
        }

        private void ApplyRotation(float3 up, float3 facing, bool immediate)
        {
            Quaternion rotation = quaternion.LookRotationSafe(facing, up);
            if (immediate)
            {
                transform.rotation = rotation;
                _body.rotation = rotation;
            }
            else
            {
                // Direct assignment, not MoveRotation: the body is dynamic with frozen rotation, and interpolation
                // already smooths the rendered transform between fixed steps.
                _body.rotation = rotation;
            }
        }
    }
}
