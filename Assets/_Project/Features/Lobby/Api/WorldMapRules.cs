using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Unity.Mathematics;

namespace Cosmimera.Lobby
{
    /// <summary>Category tag for player-placed custom map pins on the spherical world map.</summary>
    /// <remarks>Pre: none. Post: defined enum (0..3). Side effects: none.</remarks>
    public enum WorldMapPinKind
    {
        Landmark = 0,
        Resource = 1,
        Danger = 2,
        Custom = 3,
    }

    /// <summary>Immutable descriptor for one custom map pin on the spherical world map.</summary>
    /// <remarks>
    /// Pre: pinId &gt;= 1; direction finite and non-zero; kind defined.
    /// Post: stores normalized unit sphere direction.
    /// Side effects: none.
    /// </remarks>
    public readonly struct WorldMapPin
    {
        /// <summary>Unique positive pin identifier within the save/session.</summary>
        /// <remarks>Pre: none. Post: &gt;= 1. Side effects: none.</remarks>
        public int PinId { get; }

        /// <summary>Display label of the pin.</summary>
        /// <remarks>Pre: none. Post: non-null string. Side effects: none.</remarks>
        public string Label { get; }

        /// <summary>Normalized unit sphere direction on the host planet.</summary>
        /// <remarks>Pre: none. Post: unit-length float3. Side effects: none.</remarks>
        public float3 Direction { get; }

        /// <summary>Visual pin category.</summary>
        /// <remarks>Pre: none. Post: defined WorldMapPinKind. Side effects: none.</remarks>
        public WorldMapPinKind Kind { get; }

        /// <summary>Constructs a normalized spherical map pin.</summary>
        /// <remarks>
        /// Pre: pinId &gt;= 1; direction finite with lengthSq &gt; 1e-8f; kind defined.
        /// Post: properties assigned with unit-length Direction.
        /// Side effects: none.
        /// </remarks>
        public WorldMapPin(int pinId, string label, float3 direction, WorldMapPinKind kind)
        {
            Contract.Requires(pinId >= 1, "pinId must be >= 1");
            Contract.Requires(math.all(math.isfinite(direction)) && math.lengthsq(direction) > 1e-8f,
                "direction must be finite and non-zero");
            Contract.Requires(Enum.IsDefined(typeof(WorldMapPinKind), kind), "kind must be defined");

            PinId = pinId;
            Label = label ?? string.Empty;
            Direction = math.normalize(direction);
            Kind = kind;
        }
    }

    /// <summary>
    /// Pure cube-sphere cartographic mapping and orthographic globe projection math for the M-key spherical world map.
    /// REQ: docs/design/lobby-meta.md, docs/design/planet-world.md (GD-06; strictly cube-sphere, zero equirectangular).
    /// </summary>
    /// <remarks>
    /// Pre: finite non-zero direction vectors and valid cube-face indices (0..5).
    /// Post: deterministic pure spherical math; pole-safe orthonormal tangent bases.
    /// Side effects: none (pure).
    /// </remarks>
    public static class WorldMapProjection
    {
        private const float MaxPitchRad = 1.553343f; // 89 degrees

        /// <summary>Builds a left-handed <c>PlanetFrame</c>-aligned orthonormal (east, north) tangent basis around <paramref name="viewDir"/>.</summary>
        /// <remarks>
        /// Pre: viewDir finite with lengthSq &gt; 1e-8f.
        /// Post: east and north are unit-length, mutually orthogonal, orthogonal to normalize(viewDir), and satisfy
        ///       cross(north, east) == normalize(viewDir) (matching PlanetFrame.FromUp); no pole flip occurs inside [-89°, +89°].
        /// Side effects: none.
        /// </remarks>
        public static void BuildViewBasis(float3 viewDir, out float3 east, out float3 north)
        {
            Contract.Requires(math.all(math.isfinite(viewDir)) && math.lengthsq(viewDir) > 1e-8f,
                "viewDir must be finite and non-zero");

            float3 v = math.normalize(viewDir);
            // Match PlanetFrame.FromUp (cross(North, East) == Up) so East sits on the right when looking North.
            float3 eastRaw = math.cross(v, new float3(0f, 1f, 0f));
            east = math.lengthsq(eastRaw) > 1e-10f
                ? math.normalize(eastRaw)
                : math.normalize(new float3(0f, 0f, 1f) - v * v.z);
            north = math.cross(east, v);
        }

        /// <summary>Projects a sphere point onto the orthographic globe disc centered on <paramref name="viewDir"/>.</summary>
        /// <remarks>
        /// Pre: pointDir, viewDir, east, north finite and non-zero.
        /// Post: nx, ny in [-1, 1] and depth = dot(normalize(pointDir), normalize(viewDir)); returns true iff depth &gt;= 0f (front hemisphere).
        /// Side effects: none.
        /// </remarks>
        public static bool TryProjectToGlobe(
            float3 pointDir,
            float3 viewDir,
            float3 east,
            float3 north,
            out float nx,
            out float ny,
            out float depth)
        {
            Contract.Requires(math.all(math.isfinite(pointDir)) && math.lengthsq(pointDir) > 1e-8f,
                "pointDir must be finite and non-zero");
            Contract.Requires(math.all(math.isfinite(viewDir)) && math.lengthsq(viewDir) > 1e-8f,
                "viewDir must be finite and non-zero");

            float3 p = math.normalize(pointDir);
            float3 v = math.normalize(viewDir);
            depth = math.dot(p, v);
            nx = math.dot(p, east);
            ny = math.dot(p, north);
            return depth >= 0f;
        }

        /// <summary>Unprojects normalized globe disc coordinates back onto the unit sphere front hemisphere.</summary>
        /// <remarks>
        /// Pre: nx, ny finite; viewDir, east, north finite and non-zero.
        /// Post: returns true and outputs unit worldDir iff nx*nx + ny*ny &lt;= 1f; otherwise returns false and outputs float3.zero.
        /// Side effects: none.
        /// </remarks>
        public static bool TryUnprojectFromGlobe(
            float nx,
            float ny,
            float3 viewDir,
            float3 east,
            float3 north,
            out float3 worldDir)
        {
            Contract.Requires(math.isfinite(nx) && math.isfinite(ny), "nx and ny must be finite");
            Contract.Requires(math.all(math.isfinite(viewDir)) && math.lengthsq(viewDir) > 1e-8f,
                "viewDir must be finite and non-zero");

            float r2 = nx * nx + ny * ny;
            if (r2 > 1f)
            {
                worldDir = float3.zero;
                return false;
            }

            float z = math.sqrt(math.max(0f, 1f - r2));
            float3 v = math.normalize(viewDir);
            worldDir = math.normalize(east * nx + north * ny + v * z);
            return true;
        }

        /// <summary>Rotates a globe view direction by yaw (longitude) and pitch (latitude), clamped away from the poles.</summary>
        /// <remarks>
        /// Pre: currentViewDir finite and non-zero; deltaYawRad and deltaPitchRad finite.
        /// Post: returns unit-length float3 with pitch clamped inside [-89°, +89°].
        /// Side effects: none.
        /// </remarks>
        public static float3 RotateViewDirection(float3 currentViewDir, float deltaYawRad, float deltaPitchRad)
        {
            Contract.Requires(math.all(math.isfinite(currentViewDir)) && math.lengthsq(currentViewDir) > 1e-8f,
                "currentViewDir must be finite and non-zero");
            Contract.Requires(math.isfinite(deltaYawRad) && math.isfinite(deltaPitchRad), "deltas must be finite");

            float3 v = math.normalize(currentViewDir);
            float yaw = math.atan2(v.x, v.z) + deltaYawRad;
            float pitch = math.clamp(math.asin(math.clamp(v.y, -1f, 1f)) + deltaPitchRad, -MaxPitchRad, MaxPitchRad);
            float cosPitch = math.cos(pitch);
            return math.normalize(new float3(cosPitch * math.sin(yaw), math.sin(pitch), cosPitch * math.cos(yaw)));
        }

        /// <summary>Maps a direction on the unit sphere to a cube-sphere face index (0..5) and UV coordinates in [0, 1].</summary>
        /// <remarks>
        /// Face order: 0:+X, 1:-X, 2:+Y, 3:-Y, 4:+Z, 5:-Z.
        /// Pre: dir finite with lengthSq &gt; 1e-8f.
        /// Post: face in 0..5; u and v clamped to [0, 1]. Round-trips with <see cref="CubeFaceUvToDirection"/>.
        /// Side effects: none.
        /// </remarks>
        public static void DirectionToCubeFaceUv(float3 dir, out int face, out float u, out float v)
        {
            Contract.Requires(math.all(math.isfinite(dir)) && math.lengthsq(dir) > 1e-8f,
                "dir must be finite and non-zero");

            float3 d = math.normalize(dir);
            float ax = math.abs(d.x);
            float ay = math.abs(d.y);
            float az = math.abs(d.z);

            float su, sv, ma;
            if (ax >= ay && ax >= az)
            {
                ma = ax;
                if (d.x >= 0f) { face = 0; su = -d.z; sv = d.y; }
                else { face = 1; su = d.z; sv = d.y; }
            }
            else if (ay >= ax && ay >= az)
            {
                ma = ay;
                if (d.y >= 0f) { face = 2; su = d.x; sv = -d.z; }
                else { face = 3; su = d.x; sv = d.z; }
            }
            else
            {
                ma = az;
                if (d.z >= 0f) { face = 4; su = d.x; sv = d.y; }
                else { face = 5; su = -d.x; sv = d.y; }
            }

            float inv = 0.5f / math.max(1e-6f, ma);
            u = math.clamp(su * inv + 0.5f, 0f, 1f);
            v = math.clamp(sv * inv + 0.5f, 0f, 1f);
        }

        /// <summary>Maps a cube-sphere face index (0..5) and UV coordinates in [0, 1] back to a unit sphere direction.</summary>
        /// <remarks>
        /// Face order: 0:+X, 1:-X, 2:+Y, 3:-Y, 4:+Z, 5:-Z.
        /// Pre: face in 0..5; u and v finite in [0, 1].
        /// Post: unit-length float3 matching <see cref="DirectionToCubeFaceUv"/>.
        /// Side effects: none.
        /// </remarks>
        public static float3 CubeFaceUvToDirection(int face, float u, float v)
        {
            Contract.Requires(face >= 0 && face <= 5, "face must be in 0..5");
            Contract.Requires(math.isfinite(u) && math.isfinite(v) && u >= 0f && u <= 1f && v >= 0f && v <= 1f,
                "u and v must be in [0, 1]");

            float su = u * 2f - 1f;
            float sv = v * 2f - 1f;
            float3 cube = face switch
            {
                0 => new float3(1f, sv, -su),
                1 => new float3(-1f, sv, su),
                2 => new float3(su, 1f, -sv),
                3 => new float3(su, -1f, sv),
                4 => new float3(su, sv, 1f),
                _ => new float3(-su, sv, -1f),
            };
            return math.normalize(cube);
        }

        /// <summary>Finds the index of the closest map pin within <paramref name="maxAngleRad"/> of <paramref name="targetDir"/>.</summary>
        /// <remarks>
        /// Pre: targetDir finite and non-zero; maxAngleRad &gt;= 0f.
        /// Post: returns index in [0, pins.Count) if matched, or -1 if pins is null/empty or none within maxAngleRad.
        /// Side effects: none.
        /// </remarks>
        public static int FindNearestPin(IReadOnlyList<WorldMapPin> pins, float3 targetDir, float maxAngleRad)
        {
            Contract.Requires(math.all(math.isfinite(targetDir)) && math.lengthsq(targetDir) > 1e-8f,
                "targetDir must be finite and non-zero");
            Contract.Requires(maxAngleRad >= 0f, "maxAngleRad must be >= 0");

            if (pins == null || pins.Count == 0)
            {
                return -1;
            }

            float3 t = math.normalize(targetDir);
            float bestDot = math.cos(math.min(math.PI, maxAngleRad));
            int bestIndex = -1;
            for (int i = 0; i < pins.Count; i++)
            {
                float d = math.dot(t, pins[i].Direction);
                if (d >= bestDot)
                {
                    bestDot = d;
                    bestIndex = i;
                }
            }

            return bestIndex;
        }
    }
}
