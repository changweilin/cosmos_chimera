using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Unity.Mathematics;

namespace Cosmimera.Combat
{
    /// <summary>
    /// PLA three-stage encounter alertness state for wild creatures and field trainers.
    /// REQ: docs/design/combat.md#野生領域, docs/design/trainer-battles.md#生成與遭遇.
    /// </summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum AlertState
    {
        /// <summary>Unaware of the player; susceptible to stealth capture and backstrike.</summary>
        Unaware = 0,
        /// <summary>Noticed movement or silhouette (?); still susceptible to backstrike before full aggro.</summary>
        Suspicious = 1,
        /// <summary>Fully alerted (!); engages in combat (or flees if Avoidant).</summary>
        Alerted = 2,
    }

    /// <summary>
    /// Seamless in-place battle boundary formed when engaging a field trainer.
    /// REQ: docs/design/trainer-battles.md#生成與遭遇.
    /// </summary>
    /// <remarks>Pre: construct via parameterized constructor. Post: immutable. Side effects: none.</remarks>
    public readonly struct BattleRing
    {
        /// <summary>Creates an active battle ring centered on <paramref name="centerDirection"/>.</summary>
        /// <remarks>
        /// Pre: centerDirection unit length; radiusM &gt; 0.
        /// Post: IsActive == true; CenterDirection normalized; RadiusM == radiusM.
        /// Side effects: none.
        /// </remarks>
        public BattleRing(float3 centerDirection, float radiusM)
        {
            Contract.Requires(math.abs(math.lengthsq(centerDirection) - 1f) <= 2e-3f,
                "centerDirection must be unit length");
            Contract.Requires(radiusM > 0f && math.isfinite(radiusM), "radiusM must be > 0");
            CenterDirection = math.normalize(centerDirection);
            RadiusM = radiusM;
            IsActive = true;
        }

        /// <summary>Unit sphere direction at the center of the battle ring.</summary>
        /// <remarks>Pre: none. Post: unit vector when IsActive. Side effects: none.</remarks>
        public float3 CenterDirection { get; }

        /// <summary>Great-circle radius of the battle ring in metres.</summary>
        /// <remarks>Pre: none. Post: &gt; 0 when IsActive. Side effects: none.</remarks>
        public float RadiusM { get; }

        /// <summary>Whether a trainer battle ring is currently active.</summary>
        /// <remarks>Pre: none. Post: false on default(BattleRing). Side effects: none.</remarks>
        public bool IsActive { get; }

        /// <summary>Whether <paramref name="position"/> lies within the battle ring on <paramref name="planet"/>.</summary>
        /// <remarks>
        /// Pre: planet.IsValid; position finite.
        /// Post: false when !IsActive; otherwise true iff geodesic surface distance &lt;= RadiusM.
        /// Side effects: none (pure).
        /// </remarks>
        public bool Contains(in PlanetConfig planet, float3 position)
        {
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(math.all(math.isfinite(position)), "position must be finite");
            if (!IsActive)
            {
                return false;
            }

            float3 dir = planet.ToDirection(position);
            float angle = math.atan2(math.length(math.cross(CenterDirection, dir)), math.dot(CenterDirection, dir));
            return angle * planet.Radius <= RadiusM;
        }
    }

    /// <summary>
    /// Pure spherical geometry and integer gauge rules for PLA 3-stage alert and backstrike angles.
    /// REQ: docs/design/combat.md#野生領域.
    /// </summary>
    /// <remarks>Pre: pure stateless helpers. Post: deterministic. Side effects: none.</remarks>
    public static class AlertRules
    {
        /// <summary>Returns true when <paramref name="targetPos"/> lies inside <paramref name="observerForward"/>'s local tangent vision cone.</summary>
        /// <remarks>
        /// Pre: planet.IsValid; positions and forward finite; halfAngleDeg in 1..180.
        /// Post: true if target coincides with observer or local tangent angle &lt;= halfAngleDeg.
        /// Side effects: none (pure).
        /// </remarks>
        public static bool IsInsideVisionCone(in PlanetConfig planet, float3 observerPos, float3 observerForward,
            float3 targetPos, int halfAngleDeg)
        {
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(math.all(math.isfinite(observerPos)) && math.all(math.isfinite(observerForward)) &&
                math.all(math.isfinite(targetPos)), "vectors must be finite");
            Contract.Requires(halfAngleDeg >= 1 && halfAngleDeg <= 180, "halfAngleDeg must be 1..180");

            float3 up = planet.ToDirection(observerPos);
            float3 toTarget = targetPos - observerPos;
            toTarget -= up * math.dot(toTarget, up);
            if (math.lengthsq(toTarget) <= 1e-8f)
            {
                return true;
            }

            float3 fwd = observerForward - up * math.dot(observerForward, up);
            if (math.lengthsq(fwd) <= 1e-8f)
            {
                return true;
            }

            float cos = math.dot(math.normalize(toTarget), math.normalize(fwd));
            return cos >= math.cos(math.radians(halfAngleDeg)) - 1e-5f;
        }

        /// <summary>Returns true when <paramref name="attackerPos"/> lies inside the rear backstrike cone behind <paramref name="targetForward"/>.</summary>
        /// <remarks>
        /// Pre: planet.IsValid; positions and forward finite; backstrikeHalfAngleDeg in 1..180.
        /// Post: true iff attacker is behind target within ±backstrikeHalfAngleDeg of -targetForward on the local tangent plane.
        /// Side effects: none (pure).
        /// </remarks>
        public static bool IsBackstrikeAngle(in PlanetConfig planet, float3 targetPos, float3 targetForward,
            float3 attackerPos, int backstrikeHalfAngleDeg)
        {
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(math.all(math.isfinite(targetPos)) && math.all(math.isfinite(targetForward)) &&
                math.all(math.isfinite(attackerPos)), "vectors must be finite");
            Contract.Requires(backstrikeHalfAngleDeg >= 1 && backstrikeHalfAngleDeg <= 180,
                "backstrikeHalfAngleDeg must be 1..180");

            float3 up = planet.ToDirection(targetPos);
            float3 toAttacker = attackerPos - targetPos;
            toAttacker -= up * math.dot(toAttacker, up);
            if (math.lengthsq(toAttacker) <= 1e-8f)
            {
                return false;
            }

            float3 fwd = targetForward - up * math.dot(targetForward, up);
            if (math.lengthsq(fwd) <= 1e-8f)
            {
                return false;
            }

            float cosRear = math.dot(math.normalize(toAttacker), -math.normalize(fwd));
            return cosRear >= math.cos(math.radians(backstrikeHalfAngleDeg)) - 1e-5f;
        }

        /// <summary>Maps an integer alert gauge value to its <see cref="AlertState"/>.</summary>
        /// <remarks>
        /// Pre: gauge >= 0; tuning non-null.
        /// Post: Alerted if gauge >= AlertThreshold; Suspicious if gauge >= SuspiciousThreshold; else Unaware.
        /// Side effects: none (pure).
        /// </remarks>
        public static AlertState StateFor(int gauge, StealthEncounterTuning tuning)
        {
            Contract.Requires(gauge >= 0, "gauge must be >= 0");
            Contract.Requires(tuning != null, "tuning must be non-null");
            if (gauge >= tuning.AlertThreshold)
            {
                return AlertState.Alerted;
            }

            return gauge >= tuning.SuspiciousThreshold ? AlertState.Suspicious : AlertState.Unaware;
        }

        /// <summary>Steps an alert gauge by <paramref name="dtMs"/> and returns the updated gauge and state.</summary>
        /// <remarks>
        /// Pre: currentGauge >= 0; dtMs >= 0; tuning non-null.
        /// Post: result in 0..tuning.AlertThreshold; nextState == StateFor(result, tuning).
        /// Side effects: none (pure).
        /// </remarks>
        public static int StepGauge(int currentGauge, bool inRange, bool inFrontCone, bool stealthCover, int dtMs,
            StealthEncounterTuning tuning, out AlertState nextState)
        {
            Contract.Requires(currentGauge >= 0, "currentGauge must be >= 0");
            Contract.Requires(dtMs >= 0, "dtMs must be >= 0");
            Contract.Requires(tuning != null, "tuning must be non-null");

            int next;
            if (!inRange)
            {
                int drop = (int)((long)tuning.DecayPerSec * dtMs / 1000L);
                next = currentGauge > drop ? currentGauge - drop : 0;
            }
            else
            {
                int rate = inFrontCone ? tuning.FillPerSecFront : tuning.FillPerSecSide;
                if (stealthCover)
                {
                    rate /= 2;
                }

                int add = (int)((long)rate * dtMs / 1000L);
                long sum = (long)currentGauge + add;
                next = sum >= tuning.AlertThreshold ? tuning.AlertThreshold : (int)sum;
            }

            nextState = StateFor(next, tuning);
            return next;
        }
    }
}
