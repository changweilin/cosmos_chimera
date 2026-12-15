using System;
using Cosmimera.Core.Contracts;

namespace Cosmimera.Core.Audio
{
    /// <summary>Configuration parameters for spherical 3D spatial audio attenuation on a planet.</summary>
    /// <remarks>
    /// Pre: <see cref="MinDistanceM"/> &gt; 0; <see cref="MaxDistanceM"/> &gt; <see cref="MinDistanceM"/>;
    ///      <see cref="RolloffExponent"/> &gt; 0; <see cref="HorizonOcclusionStrength"/> in [0, 1].
    /// Post: immutable configuration suitable for deterministic attenuation evaluation.
    /// Side effects: throws <see cref="ContractException"/> in Editor/Development if parameters are out of range.
    /// </remarks>
    public readonly struct SphericalAudioConfig : IEquatable<SphericalAudioConfig>
    {
        /// <summary>Default configuration for standard combat and elemental 3D SFX.</summary>
        public static readonly SphericalAudioConfig DefaultSfx = new SphericalAudioConfig(
            minDistanceM: 3.0f,
            maxDistanceM: 48.0f,
            rolloffExponent: 1.35f,
            horizonOcclusionStrength: 0.75f,
            minAudibleHorizonM: 24.0f,
            occludedLowPassHz: 1200);

        /// <summary>Wide-range configuration for boss roars, thunder claps, and planetary hazards.</summary>
        public static readonly SphericalAudioConfig WideHazard = new SphericalAudioConfig(
            minDistanceM: 6.0f,
            maxDistanceM: 96.0f,
            rolloffExponent: 1.15f,
            horizonOcclusionStrength: 0.65f,
            minAudibleHorizonM: 40.0f,
            occludedLowPassHz: 900);

        /// <summary>Distance in meters within which gain remains at unity (1.0).</summary>
        public float MinDistanceM { get; }

        /// <summary>Maximum audible surface distance in meters beyond which gain is 0.</summary>
        public float MaxDistanceM { get; }

        /// <summary>Exponential rolloff curve steepness (&gt; 0; 1 = linear, &gt; 1 = faster near-field drop).</summary>
        public float RolloffExponent { get; }

        /// <summary>Maximum additional attenuation applied when the source is beyond the planet's geometric horizon [0, 1].</summary>
        public float HorizonOcclusionStrength { get; }

        /// <summary>Minimum effective horizon distance in meters so low-altitude ground sources are not abruptly cut off.</summary>
        public float MinAudibleHorizonM { get; }

        /// <summary>Target low-pass filter cutoff frequency in Hz at full horizon occlusion.</summary>
        public int OccludedLowPassHz { get; }

        /// <summary>Creates an immutable <see cref="SphericalAudioConfig"/>.</summary>
        /// <remarks>
        /// Pre: minDistanceM &gt; 0; maxDistanceM &gt; minDistanceM; rolloffExponent &gt; 0;
        ///      horizonOcclusionStrength in [0, 1]; minAudibleHorizonM &gt; 0; occludedLowPassHz in [200, 22000].
        /// Post: all properties initialized deterministically.
        /// Side effects: throws <see cref="ContractException"/> in Editor/Development on invalid arguments.
        /// </remarks>
        public SphericalAudioConfig(
            float minDistanceM,
            float maxDistanceM,
            float rolloffExponent,
            float horizonOcclusionStrength,
            float minAudibleHorizonM,
            int occludedLowPassHz)
        {
            Contract.Requires(minDistanceM > 0f && !float.IsNaN(minDistanceM), "minDistanceM must be positive");
            Contract.Requires(maxDistanceM > minDistanceM && !float.IsNaN(maxDistanceM), "maxDistanceM must exceed minDistanceM");
            Contract.Requires(rolloffExponent > 0f && !float.IsNaN(rolloffExponent), "rolloffExponent must be positive");
            Contract.Requires(horizonOcclusionStrength >= 0f && horizonOcclusionStrength <= 1f, "horizonOcclusionStrength must be in [0, 1]");
            Contract.Requires(minAudibleHorizonM > 0f && !float.IsNaN(minAudibleHorizonM), "minAudibleHorizonM must be positive");
            Contract.Requires(occludedLowPassHz >= 200 && occludedLowPassHz <= AudioRoutingRules.OpenLowPassCutoffHz,
                "occludedLowPassHz must be in [200, 22000]");

            MinDistanceM = minDistanceM;
            MaxDistanceM = maxDistanceM;
            RolloffExponent = rolloffExponent;
            HorizonOcclusionStrength = horizonOcclusionStrength;
            MinAudibleHorizonM = minAudibleHorizonM;
            OccludedLowPassHz = occludedLowPassHz;
        }

        /// <summary>Compares this configuration with another for exact equality.</summary>
        /// <remarks>Pre: none. Post: true iff all fields match. Side effects: none.</remarks>
        public bool Equals(SphericalAudioConfig other)
        {
            return MinDistanceM.Equals(other.MinDistanceM)
                && MaxDistanceM.Equals(other.MaxDistanceM)
                && RolloffExponent.Equals(other.RolloffExponent)
                && HorizonOcclusionStrength.Equals(other.HorizonOcclusionStrength)
                && MinAudibleHorizonM.Equals(other.MinAudibleHorizonM)
                && OccludedLowPassHz == other.OccludedLowPassHz;
        }

        /// <summary>Compares this configuration with an arbitrary object.</summary>
        /// <remarks>Pre: none. Post: true iff object is an equal SphericalAudioConfig. Side effects: none.</remarks>
        public override bool Equals(object obj) => obj is SphericalAudioConfig other && Equals(other);

        /// <summary>Computes a deterministic hash code for this configuration.</summary>
        /// <remarks>Pre: none. Post: equal configs return equal hashes. Side effects: none.</remarks>
        public override int GetHashCode()
        {
            unchecked
            {
                int h = 17;
                h = (h * 31) + MinDistanceM.GetHashCode();
                h = (h * 31) + MaxDistanceM.GetHashCode();
                h = (h * 31) + RolloffExponent.GetHashCode();
                h = (h * 31) + HorizonOcclusionStrength.GetHashCode();
                h = (h * 31) + MinAudibleHorizonM.GetHashCode();
                h = (h * 31) + OccludedLowPassHz;
                return h;
            }
        }
    }

    /// <summary>Computed spherical spatial audio result for a single sound event.</summary>
    /// <remarks>
    /// Pre: created by <see cref="SphericalAudioAttenuation.Evaluate"/>.
    /// Post: <see cref="Gain"/> in [0, 1]; <see cref="PanStereo"/> in [-1, 1]; <see cref="LowPassCutoffHz"/> in [200, 22000].
    /// Side effects: none.
    /// </remarks>
    public readonly struct SphericalSpatialSample : IEquatable<SphericalSpatialSample>
    {
        /// <summary>Final attenuated gain multiplier in [0, 1].</summary>
        public float Gain { get; }

        /// <summary>Stereo pan in [-1, 1] (-1 = full left, 0 = center, +1 = full right) in the listener's tangent plane.</summary>
        public float PanStereo { get; }

        /// <summary>Effective low-pass cutoff frequency in Hz accounting for planetary horizon diffraction.</summary>
        public int LowPassCutoffHz { get; }

        /// <summary>Great-circle surface + altitude distance in meters.</summary>
        public float EffectiveDistanceM { get; }

        /// <summary>Horizon occlusion factor in [0, 1] (0 = clear line of sight, 1 = fully occluded past horizon).</summary>
        public float HorizonOcclusion { get; }

        /// <summary>True when <see cref="Gain"/> exceeds the audibility threshold (0.001).</summary>
        public bool IsAudible => Gain > 0.001f;

        /// <summary>Creates an immutable <see cref="SphericalSpatialSample"/>.</summary>
        /// <remarks>
        /// Pre: gain in [0, 1]; panStereo in [-1, 1]; lowPassCutoffHz in [200, 22000]; effectiveDistanceM &gt;= 0; horizonOcclusion in [0, 1].
        /// Post: all fields stored verbatim.
        /// Side effects: none.
        /// </remarks>
        public SphericalSpatialSample(
            float gain,
            float panStereo,
            int lowPassCutoffHz,
            float effectiveDistanceM,
            float horizonOcclusion)
        {
            Gain = gain;
            PanStereo = panStereo;
            LowPassCutoffHz = lowPassCutoffHz;
            EffectiveDistanceM = effectiveDistanceM;
            HorizonOcclusion = horizonOcclusion;
        }

        /// <summary>Compares this sample with another for exact equality.</summary>
        /// <remarks>Pre: none. Post: true iff all fields match. Side effects: none.</remarks>
        public bool Equals(SphericalSpatialSample other)
        {
            return Gain.Equals(other.Gain)
                && PanStereo.Equals(other.PanStereo)
                && LowPassCutoffHz == other.LowPassCutoffHz
                && EffectiveDistanceM.Equals(other.EffectiveDistanceM)
                && HorizonOcclusion.Equals(other.HorizonOcclusion);
        }

        /// <summary>Compares this sample with an arbitrary object.</summary>
        /// <remarks>Pre: none. Post: true iff object is an equal SphericalSpatialSample. Side effects: none.</remarks>
        public override bool Equals(object obj) => obj is SphericalSpatialSample other && Equals(other);

        /// <summary>Computes a deterministic hash code for this sample.</summary>
        /// <remarks>Pre: none. Post: equal samples return equal hashes. Side effects: none.</remarks>
        public override int GetHashCode()
        {
            unchecked
            {
                int h = 17;
                h = (h * 31) + Gain.GetHashCode();
                h = (h * 31) + PanStereo.GetHashCode();
                h = (h * 31) + LowPassCutoffHz;
                h = (h * 31) + EffectiveDistanceM.GetHashCode();
                h = (h * 31) + HorizonOcclusion.GetHashCode();
                return h;
            }
        }
    }

    /// <summary>
    /// Pure spherical 3D spatial audio attenuation and tangent-plane stereo panning for cube-sphere planets (P7-03).
    /// Computes great-circle surface propagation, planetary horizon diffraction occlusion, and local-frame stereo pan
    /// without relying on <c>Vector3.up</c> or Euclidean chord distances.
    /// </summary>
    /// <remarks>
    /// Pre: planet is centered at origin with positive radius <c>PlanetConfig.Radius</c>.
    /// Post: all outputs are finite, clamped, and pole-safe.
    /// Side effects: none (pure).
    /// </remarks>
    public static class SphericalAudioAttenuation
    {
        /// <summary>
        /// Computes the great-circle surface arc distance in meters between two planet-centered positions,
        /// combined with their radial altitude difference.
        /// </summary>
        /// <remarks>
        /// Pre: <paramref name="planetRadiusM"/> &gt; 0.
        /// Post: returns a finite non-negative distance in meters (&gt;= Euclidean chord distance along the surface).
        /// Side effects: throws <see cref="ContractException"/> in Editor/Development if <paramref name="planetRadiusM"/> &lt;= 0.
        /// </remarks>
        public static float ComputeSurfaceDistanceM(
            float ax, float ay, float az,
            float bx, float by, float bz,
            float planetRadiusM)
        {
            Contract.Requires(planetRadiusM > 0f && !float.IsNaN(planetRadiusM), "planetRadiusM must be positive");

            double ra = Math.Sqrt((double)ax * ax + (double)ay * ay + (double)az * az);
            double rb = Math.Sqrt((double)bx * bx + (double)by * by + (double)bz * bz);
            if (ra < 1e-6 || rb < 1e-6)
            {
                double dx = (double)bx - ax;
                double dy = (double)by - ay;
                double dz = (double)bz - az;
                return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
            }

            double dot = ((double)ax * bx + (double)ay * by + (double)az * bz) / (ra * rb);
            if (dot > 1.0) dot = 1.0;
            else if (dot < -1.0) dot = -1.0;

            double angleRad = Math.Acos(dot);
            double arcM = planetRadiusM * angleRad;
            double dAltM = rb - ra;
            return (float)Math.Sqrt(arcM * arcM + dAltM * dAltM);
        }

        /// <summary>
        /// Computes the geometric horizon distance in meters between a listener and source above a sphere of radius <paramref name="planetRadiusM"/>.
        /// </summary>
        /// <remarks>
        /// Pre: <paramref name="planetRadiusM"/> &gt; 0.
        /// Post: returns a finite non-negative horizon distance in meters.
        /// Side effects: throws <see cref="ContractException"/> in Editor/Development if <paramref name="planetRadiusM"/> &lt;= 0.
        /// </remarks>
        public static float ComputeGeometricHorizonM(float listenerAltitudeM, float sourceAltitudeM, float planetRadiusM)
        {
            Contract.Requires(planetRadiusM > 0f && !float.IsNaN(planetRadiusM), "planetRadiusM must be positive");

            double h1 = listenerAltitudeM > 0f ? listenerAltitudeM : 0.0;
            double h2 = sourceAltitudeM > 0f ? sourceAltitudeM : 0.0;
            double r = planetRadiusM;
            double d1 = Math.Sqrt(2.0 * r * h1 + h1 * h1);
            double d2 = Math.Sqrt(2.0 * r * h2 + h2 * h2);
            return (float)(d1 + d2);
        }

        /// <summary>
        /// Evaluates spherical attenuation, planetary horizon occlusion, low-pass diffraction cutoff, and local tangent-plane stereo pan.
        /// </summary>
        /// <remarks>
        /// Pre: <paramref name="planetRadiusM"/> &gt; 0; <paramref name="config"/> is valid.
        /// Post: returns a <see cref="SphericalSpatialSample"/> with Gain in [0, 1], PanStereo in [-1, 1], and LowPassCutoffHz in [200, 22000].
        /// Side effects: throws <see cref="ContractException"/> in Editor/Development if <paramref name="planetRadiusM"/> &lt;= 0.
        /// </remarks>
        public static SphericalSpatialSample Evaluate(
            float listenerX, float listenerY, float listenerZ,
            float listenerFwdX, float listenerFwdY, float listenerFwdZ,
            float sourceX, float sourceY, float sourceZ,
            float planetRadiusM,
            in SphericalAudioConfig config)
        {
            Contract.Requires(planetRadiusM > 0f && !float.IsNaN(planetRadiusM), "planetRadiusM must be positive");
            Contract.Requires(config.MaxDistanceM > config.MinDistanceM && config.MinDistanceM > 0f, "config must be valid");

            float distM = ComputeSurfaceDistanceM(
                listenerX, listenerY, listenerZ,
                sourceX, sourceY, sourceZ,
                planetRadiusM);

            if (distM >= config.MaxDistanceM)
            {
                return new SphericalSpatialSample(0f, 0f, config.OccludedLowPassHz, distM, 1f);
            }

            // Distance rolloff in [0, 1].
            float baseGain;
            if (distM <= config.MinDistanceM)
            {
                baseGain = 1f;
            }
            else
            {
                float t = (distM - config.MinDistanceM) / (config.MaxDistanceM - config.MinDistanceM);
                if (t < 0f) t = 0f;
                else if (t > 1f) t = 1f;
                baseGain = (float)Math.Pow(1.0 - t, config.RolloffExponent);
            }

            // Planetary curvature horizon occlusion: sound diffracting over the horizon loses both gain and high frequencies.
            double rListener = Math.Sqrt((double)listenerX * listenerX + (double)listenerY * listenerY + (double)listenerZ * listenerZ);
            double rSource = Math.Sqrt((double)sourceX * sourceX + (double)sourceY * sourceY + (double)sourceZ * sourceZ);
            float altListener = (float)Math.Max(0.0, rListener - planetRadiusM);
            float altSource = (float)Math.Max(0.0, rSource - planetRadiusM);
            float geomHorizon = ComputeGeometricHorizonM(altListener, altSource, planetRadiusM);
            float effectiveHorizon = Math.Max(geomHorizon, config.MinAudibleHorizonM);

            float occlusion = 0f;
            if (distM > effectiveHorizon && config.MaxDistanceM > effectiveHorizon)
            {
                float over = (distM - effectiveHorizon) / (config.MaxDistanceM - effectiveHorizon);
                if (over < 0f) over = 0f;
                else if (over > 1f) over = 1f;
                occlusion = over;
            }

            float finalGain = baseGain * (1f - occlusion * config.HorizonOcclusionStrength);
            if (finalGain < 0f) finalGain = 0f;
            else if (finalGain > 1f) finalGain = 1f;

            int cutoffHz = AudioRoutingRules.OpenLowPassCutoffHz -
                (int)Math.Round(occlusion * (AudioRoutingRules.OpenLowPassCutoffHz - config.OccludedLowPassHz));
            if (cutoffHz < config.OccludedLowPassHz) cutoffHz = config.OccludedLowPassHz;
            if (cutoffHz > AudioRoutingRules.OpenLowPassCutoffHz) cutoffHz = AudioRoutingRules.OpenLowPassCutoffHz;

            float pan = ComputeTangentPan(
                listenerX, listenerY, listenerZ,
                listenerFwdX, listenerFwdY, listenerFwdZ,
                sourceX, sourceY, sourceZ,
                rListener);

            return new SphericalSpatialSample(finalGain, pan, cutoffHz, distM, occlusion);
        }

        // Projects the source offset onto the listener's local tangent-plane right axis (localUp x forward, Unity left-handed).
        private static float ComputeTangentPan(
            float lx, float ly, float lz,
            float fx, float fy, float fz,
            float sx, float sy, float sz,
            double rListener)
        {
            if (rListener < 1e-6)
            {
                return 0f;
            }

            // Local spherical up at listener position (never Vector3.up).
            double ux = lx / rListener;
            double uy = ly / rListener;
            double uz = lz / rListener;

            // Project listener forward onto the local tangent plane.
            double fDotU = fx * ux + fy * uy + fz * uz;
            double tfx = fx - fDotU * ux;
            double tfy = fy - fDotU * uy;
            double tfz = fz - fDotU * uz;
            double tfLen = Math.Sqrt(tfx * tfx + tfy * tfy + tfz * tfz);
            if (tfLen < 1e-6)
            {
                return 0f;
            }

            tfx /= tfLen;
            tfy /= tfLen;
            tfz /= tfLen;

            // Unity left-handed coordinate system: right = cross(up, forward).
            double rx = uy * tfz - uz * tfy;
            double ry = uz * tfx - ux * tfz;
            double rz = ux * tfy - uy * tfx;

            // Project (source - listener) onto the listener's tangent plane.
            double dx = (double)sx - lx;
            double dy = (double)sy - ly;
            double dz = (double)sz - lz;
            double dDotU = dx * ux + dy * uy + dz * uz;
            double tdx = dx - dDotU * ux;
            double tdy = dy - dDotU * uy;
            double tdz = dz - dDotU * uz;
            double tdLen = Math.Sqrt(tdx * tdx + tdy * tdy + tdz * tdz);
            if (tdLen < 1e-4)
            {
                return 0f;
            }

            double pan = (tdx * rx + tdy * ry + tdz * rz) / tdLen;
            if (pan < -1.0) pan = -1.0;
            else if (pan > 1.0) pan = 1.0;
            return (float)pan;
        }
    }
}
