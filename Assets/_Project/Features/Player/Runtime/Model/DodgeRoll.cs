using Cosmimera.Core.Contracts;
using Unity.Mathematics;

namespace Cosmimera.Player
{
    /// <summary>Pure state machine for directional dodge-roll movement on a sphere.</summary>
    /// <remarks>
    /// REQ: docs/design/combat.md#完美閃避 — moves at constant speed along Move input (backward when idle) without turning.
    /// Pre: start via <see cref="Start"/> with valid unit <c>up</c> and <c>facing</c>, finite <c>move</c> and <c>viewForward</c>,
    ///      and positive finite <c>distanceM</c> and <c>durationSeconds</c>.
    /// Post: <see cref="Step"/> parallel-transports the roll heading across sphere curvature and emits constant tangent
    ///       velocity until the duration elapses.
    /// Side effects: none (value type).
    /// </remarks>
    internal struct DodgeRoll
    {
        private float3 _direction;
        private float3 _up;
        private float _speed;
        private float _remainingSeconds;

        /// <summary>True while a dodge roll is still in progress.</summary>
        /// <remarks>Pre: none. Post: true iff remaining time &gt; 0 and speed &gt; 0. Side effects: none.</remarks>
        public readonly bool IsActive => _remainingSeconds > 0f && _speed > 0f;

        /// <summary>Creates an active roll along <paramref name="move"/> relative to <paramref name="viewForward"/>, or backward when idle.</summary>
        /// <remarks>
        /// Pre: up unit (±1e-3); facing unit tangent to up; move and viewForward finite; distanceM &gt; 0; durationSeconds &gt; 0;
        ///      distanceM / durationSeconds ≤ SphericalMotor.MaxStateSpeed.
        /// Post: <see cref="IsActive"/> is true; direction is unit and tangent to <paramref name="up"/>.
        /// Side effects: none.
        /// </remarks>
        public static DodgeRoll Start(
            float2 move,
            float3 viewForward,
            float3 facing,
            float3 up,
            float distanceM,
            float durationSeconds)
        {
            Contract.Requires(math.abs(math.lengthsq(up) - 1f) <= 2e-3f, "up must be unit length");
            Contract.Requires(math.all(math.isfinite(facing)), "facing must be finite");
            Contract.Requires(math.all(math.isfinite(move)) && math.all(math.isfinite(viewForward)),
                "move and viewForward must be finite");
            Contract.Requires(math.isfinite(distanceM) && distanceM > 0f, "distanceM must be finite and > 0");
            Contract.Requires(math.isfinite(durationSeconds) && durationSeconds > 0f, "durationSeconds must be finite and > 0");

            float speed = distanceM / durationSeconds;
            Contract.Requires(math.isfinite(speed) && speed <= SphericalMotor.MaxStateSpeed,
                "roll speed must be finite and <= MaxStateSpeed");

            up = math.normalize(up);
            float3 tangentFacing = SphericalMotor.TangentOr(facing, up, float3.zero);
            Contract.Requires(math.any(tangentFacing != 0f), "facing must be tangent to up");

            float3 direction;
            if (math.lengthsq(move) > 1e-6f)
            {
                float2 clampedMove = math.lengthsq(move) > 1f ? math.normalize(move) : move;
                float3 forward = SphericalMotor.TangentOr(viewForward, up, tangentFacing);
                float3 right = math.cross(up, forward);
                float3 wish = right * clampedMove.x + forward * clampedMove.y;
                direction = SphericalMotor.TangentOr(wish, up, -tangentFacing);
            }
            else
            {
                direction = -tangentFacing;
            }

            return new DodgeRoll
            {
                _direction = direction,
                _up = up,
                _speed = speed,
                _remainingSeconds = durationSeconds,
            };
        }

        /// <summary>Advances the roll by <paramref name="dt"/> at <paramref name="up"/> and outputs the tangent roll velocity.</summary>
        /// <remarks>
        /// Pre: up unit (±1e-3) and &lt; 90° from previous up when active; 0 &lt; dt ≤ 0.1.
        /// Post: returns true and sets <paramref name="rollVelocity"/> (tangent to <paramref name="up"/>) while active;
        ///       returns false and outputs zero once finished.
        /// Side effects: mutates this value (advances remaining time and transports direction).
        /// </remarks>
        public bool Step(float3 up, float dt, out float3 rollVelocity)
        {
            Contract.Requires(dt > 0f && dt <= 0.1f, "dt must be in (0, 0.1]");
            Contract.Requires(math.abs(math.lengthsq(up) - 1f) <= 2e-3f, "up must be unit length");

            if (!IsActive)
            {
                rollVelocity = float3.zero;
                return false;
            }

            up = math.normalize(up);
            Contract.Requires(math.dot(up, _up) > 0f, "up moved more than 90 degrees in one step");

            quaternion transport = SphericalMotor.FromTo(_up, up);
            _direction = SphericalMotor.TangentOr(math.mul(transport, _direction), up, _direction);
            _up = up;

            rollVelocity = _direction * _speed;
            float nextRemaining = _remainingSeconds - dt;
            _remainingSeconds = nextRemaining <= 1e-5f ? 0f : nextRemaining;
            return true;
        }
    }
}
