using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Unity.Mathematics;

namespace Cosmimera.Combat
{
    /// <summary>
    /// Temporary walkable ice disc spawned when an Ice move freezes sea water.
    /// REQ: docs/design/destructibles.md#進階元素環境互動.
    /// </summary>
    /// <remarks>Pre: created by ChemistryEngine. Post: immutable snapshot. Side effects: none.</remarks>
    public readonly struct IceBridge
    {
        internal IceBridge(float3 centerDirection, float radiusM, long expiresAtMs)
        {
            CenterDirection = centerDirection;
            RadiusM = radiusM;
            ExpiresAtMs = expiresAtMs;
        }

        /// <summary>Unit sphere direction at the ice disc center.</summary>
        /// <remarks>Pre: none. Post: unit vector. Side effects: none.</remarks>
        public float3 CenterDirection { get; }

        /// <summary>Surface radius of the ice disc in metres.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float RadiusM { get; }

        /// <summary>CombatTime (ms) when the ice melts naturally.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long ExpiresAtMs { get; }
    }

    /// <summary>
    /// Thermal updraft emitted by burning grass-type fires for jump/glide lift.
    /// REQ: docs/design/destructibles.md#進階元素環境互動.
    /// </summary>
    /// <remarks>Pre: created by ChemistryEngine. Post: immutable snapshot. Side effects: none.</remarks>
    public readonly struct UpdraftZone
    {
        internal UpdraftZone(long objectId, float3 centerDirection, float radiusM, long expiresAtMs)
        {
            ObjectId = objectId;
            CenterDirection = centerDirection;
            RadiusM = radiusM;
            ExpiresAtMs = expiresAtMs;
        }

        /// <summary>Burning destructible id backing this updraft.</summary>
        /// <remarks>Pre: none. Post: valid object id. Side effects: none.</remarks>
        public long ObjectId { get; }

        /// <summary>Unit sphere direction at the updraft center.</summary>
        /// <remarks>Pre: none. Post: unit vector. Side effects: none.</remarks>
        public float3 CenterDirection { get; }

        /// <summary>Surface radius of the updraft in metres.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float RadiusM { get; }

        /// <summary>CombatTime (ms) when the updraft (including linger) expires.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public long ExpiresAtMs { get; }
    }

    /// <summary>
    /// Pure deterministic rule-layer storage for BotW elemental chemistry states (ice bridges and thermal updrafts).
    /// REQ: docs/design/destructibles.md#進階元素環境互動.
    /// </summary>
    /// <remarks>
    /// Pre: single-owner host simulation; timestamps monotonic in CombatTime.
    /// Post: deterministic and allocation-light across ticks.
    /// Side effects: mutates internal lists only.
    /// </remarks>
    public sealed class ChemistryEngine
    {
        private readonly List<IceBridge> _iceBridges = new List<IceBridge>(16);
        private readonly List<UpdraftZone> _updrafts = new List<UpdraftZone>(32);

        /// <summary>Currently active walkable ice bridges.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<IceBridge> ActiveIceBridges => _iceBridges;

        /// <summary>Currently active grass-fire thermal updraft zones.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<UpdraftZone> ActiveUpdrafts => _updrafts;

        /// <summary>Spawns or refreshes an ice bridge on sea water at <paramref name="centerDirection"/>.</summary>
        /// <remarks>
        /// Pre: planet.IsValid; centerDirection unit length; radiusM &gt; 0; expiresAtMs &gt;= 0.
        /// Post: an ice bridge covers centerDirection until at least expiresAtMs.
        /// Side effects: adds or updates an entry in ActiveIceBridges.
        /// </remarks>
        public void TryFreezeWater(in PlanetConfig planet, float3 centerDirection, float radiusM, long expiresAtMs)
        {
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(math.abs(math.lengthsq(centerDirection) - 1f) <= 2e-3f,
                "centerDirection must be unit length");
            Contract.Requires(radiusM > 0f && math.isfinite(radiusM), "radiusM must be > 0");
            Contract.Requires(expiresAtMs >= 0, "expiresAtMs must be >= 0");

            float3 dir = math.normalize(centerDirection);
            for (int i = 0; i < _iceBridges.Count; i++)
            {
                IceBridge existing = _iceBridges[i];
                if (SurfaceDistM(planet, existing.CenterDirection, dir) <= radiusM * 0.5f)
                {
                    long nextExp = expiresAtMs > existing.ExpiresAtMs ? expiresAtMs : existing.ExpiresAtMs;
                    _iceBridges[i] = new IceBridge(existing.CenterDirection, math.max(existing.RadiusM, radiusM), nextExp);
                    return;
                }
            }

            _iceBridges.Add(new IceBridge(dir, radiusM, expiresAtMs));
        }

        /// <summary>True when <paramref name="direction"/> stands on a non-expired ice bridge at <paramref name="nowMs"/>.</summary>
        /// <remarks>
        /// Pre: planet.IsValid; direction unit length; nowMs &gt;= 0.
        /// Post: true iff an ice bridge with nowMs &lt; ExpiresAtMs covers direction.
        /// Side effects: none (pure query).
        /// </remarks>
        public bool IsOnIceBridge(in PlanetConfig planet, float3 direction, long nowMs)
        {
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(math.abs(math.lengthsq(direction) - 1f) <= 2e-3f, "direction must be unit length");
            Contract.Requires(nowMs >= 0, "nowMs must be >= 0");

            float3 dir = math.normalize(direction);
            for (int i = 0; i < _iceBridges.Count; i++)
            {
                IceBridge b = _iceBridges[i];
                if (nowMs < b.ExpiresAtMs && SurfaceDistM(planet, b.CenterDirection, dir) <= b.RadiusM)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Melts all ice bridges overlapping (<paramref name="centerDirection"/>, <paramref name="radiusM"/>).</summary>
        /// <remarks>
        /// Pre: planet.IsValid; centerDirection unit length; radiusM &gt; 0.
        /// Post: overlapping bridges removed; returns count removed.
        /// Side effects: mutates ActiveIceBridges.
        /// </remarks>
        public int MeltIceBridgesAt(in PlanetConfig planet, float3 centerDirection, float radiusM)
        {
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(math.abs(math.lengthsq(centerDirection) - 1f) <= 2e-3f,
                "centerDirection must be unit length");
            Contract.Requires(radiusM > 0f && math.isfinite(radiusM), "radiusM must be > 0");

            float3 dir = math.normalize(centerDirection);
            int removed = 0;
            for (int i = _iceBridges.Count - 1; i >= 0; i--)
            {
                IceBridge b = _iceBridges[i];
                if (SurfaceDistM(planet, b.CenterDirection, dir) <= b.RadiusM + radiusM)
                {
                    _iceBridges.RemoveAt(i);
                    removed++;
                }
            }

            return removed;
        }

        /// <summary>Creates or refreshes a grass-fire updraft zone.</summary>
        /// <remarks>
        /// Pre: centerDirection unit length; radiusM &gt; 0; expiresAtMs &gt;= 0.
        /// Post: updraft for objectId exists until at least expiresAtMs.
        /// Side effects: mutates ActiveUpdrafts.
        /// </remarks>
        public void RefreshUpdraft(long objectId, float3 centerDirection, float radiusM, long expiresAtMs)
        {
            Contract.Requires(math.abs(math.lengthsq(centerDirection) - 1f) <= 2e-3f,
                "centerDirection must be unit length");
            Contract.Requires(radiusM > 0f && math.isfinite(radiusM), "radiusM must be > 0");
            Contract.Requires(expiresAtMs >= 0, "expiresAtMs must be >= 0");

            float3 dir = math.normalize(centerDirection);
            for (int i = 0; i < _updrafts.Count; i++)
            {
                if (_updrafts[i].ObjectId == objectId)
                {
                    long nextExp = expiresAtMs > _updrafts[i].ExpiresAtMs ? expiresAtMs : _updrafts[i].ExpiresAtMs;
                    _updrafts[i] = new UpdraftZone(objectId, dir, radiusM, nextExp);
                    return;
                }
            }

            _updrafts.Add(new UpdraftZone(objectId, dir, radiusM, expiresAtMs));
        }

        /// <summary>Samples thermal updraft lift strength (0..1000) at <paramref name="position"/>.</summary>
        /// <remarks>
        /// Pre: planet.IsValid; position finite; nowMs &gt;= 0.
        /// Post: 1000 inside any active updraft (nowMs &lt; ExpiresAtMs), else 0.
        /// Side effects: none (pure query).
        /// </remarks>
        public int SampleUpdraftPermille(in PlanetConfig planet, float3 position, long nowMs)
        {
            Contract.Requires(planet.IsValid, "planet must be valid");
            Contract.Requires(math.all(math.isfinite(position)), "position must be finite");
            Contract.Requires(nowMs >= 0, "nowMs must be >= 0");

            float3 dir = planet.ToDirection(position);
            for (int i = 0; i < _updrafts.Count; i++)
            {
                UpdraftZone z = _updrafts[i];
                if (nowMs < z.ExpiresAtMs && SurfaceDistM(planet, z.CenterDirection, dir) <= z.RadiusM)
                {
                    return 1000;
                }
            }

            return 0;
        }

        /// <summary>Prunes expired ice bridges and updraft zones at <paramref name="nowMs"/>.</summary>
        /// <remarks>
        /// Pre: nowMs &gt;= 0.
        /// Post: every remaining bridge and updraft has ExpiresAtMs &gt; nowMs.
        /// Side effects: mutates internal lists.
        /// </remarks>
        public void PruneExpired(long nowMs)
        {
            Contract.Requires(nowMs >= 0, "nowMs must be >= 0");
            for (int i = _iceBridges.Count - 1; i >= 0; i--)
            {
                if (nowMs >= _iceBridges[i].ExpiresAtMs)
                {
                    _iceBridges.RemoveAt(i);
                }
            }

            for (int i = _updrafts.Count - 1; i >= 0; i--)
            {
                if (nowMs >= _updrafts[i].ExpiresAtMs)
                {
                    _updrafts.RemoveAt(i);
                }
            }
        }

        private static float SurfaceDistM(in PlanetConfig planet, float3 dirA, float3 dirB)
        {
            float angle = math.atan2(math.length(math.cross(dirA, dirB)), math.dot(dirA, dirB));
            return angle * planet.Radius;
        }
    }
}
