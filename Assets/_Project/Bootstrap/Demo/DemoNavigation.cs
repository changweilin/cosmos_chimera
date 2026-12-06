using Cosmimera.Planet;
using Unity.Mathematics;

namespace Cosmimera.Bootstrap.Demo
{
    internal static class DemoNavigation
    {
        // A same-point or antipodal target has no unique tangent bearing; do not invent a direction for the HUD.
        internal static bool TryBearing(float3 up, float3 target, float3 heading, out float angle)
        {
            angle = 0f;
            if (!math.all(math.isfinite(up)) || !math.all(math.isfinite(target)) ||
                !math.all(math.isfinite(heading)) || math.lengthsq(up) < 1e-6f || math.lengthsq(target) < 1e-6f)
            {
                return false;
            }

            up = math.normalize(up);
            target = math.normalize(target);
            float3 toward = target - up * math.dot(up, target);
            float3 forward = heading - up * math.dot(up, heading);
            if (math.lengthsq(toward) < 1e-6f || math.lengthsq(forward) < 1e-6f)
            {
                return false;
            }

            PlanetFrame frame = PlanetFrame.FromUp(up);
            forward = frame.ProjectOnTangent(forward);
            toward = frame.ProjectOnTangent(toward);
            angle = math.degrees(math.atan2(math.dot(toward, math.cross(up, forward)), math.dot(toward, forward)));
            return true;
        }

        internal static string CompassArrow(float angleDeg)
        {
            if (!math.isfinite(angleDeg))
            {
                return "•";
            }

            float abs = math.abs(angleDeg);
            if (abs < 22.5f) return "↑";
            if (abs < 67.5f) return angleDeg < 0f ? "↖" : "↗";
            if (abs < 112.5f) return angleDeg < 0f ? "←" : "→";
            if (abs < 157.5f) return angleDeg < 0f ? "↙" : "↘";
            return "↓";
        }

        internal static string FormatDistance(int meters)
        {
            int clamped = meters < 0 ? 0 : meters;
            return clamped >= 1000 ? $"{clamped / 1000f:0.0} km" : $"{clamped} m";
        }

        // Projects a target unit direction onto the player's local tangent plane normalized by rangeM (clamped to rim).
        internal static bool TryProjectToMinimap(
            float3 playerUp,
            float3 targetDir,
            float3 cameraHeading,
            float planetRadiusM,
            float rangeM,
            out float nx,
            out float ny,
            out float distanceM,
            out bool clampedToRim)
        {
            clampedToRim = false;
            if (!TryProjectToMinimapUnclamped(
                    playerUp, targetDir, cameraHeading, planetRadiusM, rangeM,
                    out nx, out ny, out distanceM))
            {
                return false;
            }

            clampedToRim = distanceM > rangeM;
            if (clampedToRim)
            {
                float len = math.sqrt(nx * nx + ny * ny);
                if (len > 1e-5f)
                {
                    nx /= len;
                    ny /= len;
                }
            }

            return true;
        }

        // Unclamped tangent projection for road segments crossing the minimap rim.
        internal static bool TryProjectToMinimapUnclamped(
            float3 playerUp,
            float3 targetDir,
            float3 cameraHeading,
            float planetRadiusM,
            float rangeM,
            out float nx,
            out float ny,
            out float distanceM)
        {
            nx = 0f;
            ny = 0f;
            distanceM = 0f;

            if (!math.all(math.isfinite(playerUp)) || !math.all(math.isfinite(targetDir)) ||
                !math.all(math.isfinite(cameraHeading)) || !math.isfinite(planetRadiusM) || !math.isfinite(rangeM) ||
                planetRadiusM <= 0f || rangeM <= 0f ||
                math.lengthsq(playerUp) < 1e-6f || math.lengthsq(targetDir) < 1e-6f || math.lengthsq(cameraHeading) < 1e-6f)
            {
                return false;
            }

            playerUp = math.normalize(playerUp);
            targetDir = math.normalize(targetDir);
            float dot = math.clamp(math.dot(playerUp, targetDir), -1f, 1f);
            distanceM = math.acos(dot) * planetRadiusM;

            float3 forwardRaw = cameraHeading - playerUp * math.dot(playerUp, cameraHeading);
            if (math.lengthsq(forwardRaw) < 1e-6f)
            {
                return false;
            }

            PlanetFrame frame = PlanetFrame.FromUp(playerUp);
            float3 fwd = frame.ProjectOnTangent(forwardRaw);
            float3 right = math.cross(playerUp, fwd);

            float3 toward = targetDir - playerUp * dot;
            if (math.lengthsq(toward) < 1e-8f)
            {
                return dot >= 0f;
            }

            float3 towardDir = math.normalize(toward);
            float scale = distanceM / rangeM;
            nx = math.dot(towardDir, right) * scale;
            ny = math.dot(towardDir, fwd) * scale;
            return true;
        }
    }
}
