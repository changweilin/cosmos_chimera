using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;

namespace Cosmimera.Planet
{
    /// <summary>One landform stamp grid in memory (synthesized by WorldGen.LandformSynth, ADR-0008).</summary>
    /// <remarks>Pre: build with the constructor. Post: immutable. Side effects: none.</remarks>
    public sealed class TemplateSource
    {
        /// <summary>Creates a source.</summary>
        /// <remarks>
        /// Pre: size >= 2; heights and water have size² entries (row-major, row 0 = north, column 0 = west);
        ///      0 &lt;= seaNorm &lt; 1; reliefM >= 0 (elev_max_m − max(elev_min_m, 0)).
        /// Post: properties equal the arguments. Side effects: none (arrays are referenced, not copied).
        /// </remarks>
        public TemplateSource(string id, int size, ushort[] heights, byte[] water, float seaNorm, float reliefM)
        {
            Contract.Requires(!string.IsNullOrEmpty(id), "id must be non-empty");
            Contract.Requires(size >= 2 && heights != null && water != null &&
                heights.Length == size * size && water.Length == size * size, "heights/water must be size² entries");
            Contract.Requires(seaNorm >= 0f && seaNorm < 1f && reliefM >= 0f, "seaNorm in [0,1), reliefM >= 0");
            Id = id;
            Size = size;
            Heights = heights;
            Water = water;
            SeaNorm = seaNorm;
            ReliefM = reliefM;
        }

        /// <summary>Template id.</summary>
        /// <remarks>Pre: none. Post: non-empty. Side effects: none.</remarks>
        public string Id { get; }

        /// <summary>Grid edge length.</summary>
        /// <remarks>Pre: none. Post: >= 2. Side effects: none.</remarks>
        public int Size { get; }

        /// <summary>Normalized heights (0 ↔ elev_min, 65535 ↔ elev_max).</summary>
        /// <remarks>Pre: none. Post: Size² entries. Side effects: none.</remarks>
        public ushort[] Heights { get; }

        /// <summary>0 land, 1 sea, 2 river.</summary>
        /// <remarks>Pre: none. Post: Size² entries. Side effects: none.</remarks>
        public byte[] Water { get; }

        /// <summary>Normalized height of sea level.</summary>
        /// <remarks>Pre: none. Post: [0,1). Side effects: none.</remarks>
        public float SeaNorm { get; }

        /// <summary>Real relief above sea level (m), used to scale the stamp.</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public float ReliefM { get; }
    }

    /// <summary>Where one template is stamped on the sphere.</summary>
    /// <remarks>Pre: none. Post: plain values. Side effects: none.</remarks>
    public readonly struct TemplatePlacement
    {
        /// <summary>Creates a placement.</summary>
        /// <remarks>
        /// Pre: source >= 0; center unit length; 0 &lt; halfAngleRad &lt;= 0.6 (gnomonic distortion stays &lt; 1.5×).
        /// Post: properties equal the arguments. Side effects: none.
        /// </remarks>
        public TemplatePlacement(int source, float3 center, float rotationRad, float halfAngleRad)
        {
            Contract.Requires(source >= 0, "source index must be >= 0");
            Contract.Requires(math.abs(math.lengthsq(center) - 1f) <= 2e-3f, "center must be unit length");
            Contract.Requires(halfAngleRad > 0f && halfAngleRad <= 0.6f, "halfAngleRad must be in (0, 0.6]");
            Source = source;
            Center = center;
            RotationRad = rotationRad;
            HalfAngleRad = halfAngleRad;
        }

        /// <summary>Index into the source list.</summary>
        /// <remarks>Pre: none. Post: >= 0. Side effects: none.</remarks>
        public int Source { get; }

        /// <summary>Stamp center direction.</summary>
        /// <remarks>Pre: none. Post: unit. Side effects: none.</remarks>
        public float3 Center { get; }

        /// <summary>Rotation of the template about Center (rad).</summary>
        /// <remarks>Pre: none. Post: finite. Side effects: none.</remarks>
        public float RotationRad { get; }

        /// <summary>Angular half extent (rad) from Center to the template's edge midpoints.</summary>
        /// <remarks>Pre: none. Post: (0, 0.6]. Side effects: none.</remarks>
        public float HalfAngleRad { get; }
    }

    /// <summary>Burst-side description of one placed stamp.</summary>
    /// <remarks>Pre: built by PlanetTemplates. Post: blittable. Side effects: none.</remarks>
    public struct TemplateStamp
    {
        /// <summary>Center direction.</summary>
        public float3 Center;
        /// <summary>Template +x (east) tangent at Center.</summary>
        public float3 Right;
        /// <summary>Template +y (north) tangent at Center.</summary>
        public float3 Up;
        /// <summary>tan(half angle): gnomonic plane coordinate of the template edge.</summary>
        public float TanHalf;
        /// <summary>First sample index in the shared arrays.</summary>
        public int Offset;
        /// <summary>Grid edge length.</summary>
        public int Size;
        /// <summary>Planet metres of the template's full land relief.</summary>
        public float Amplitude;
        /// <summary>Normalized sea level.</summary>
        public float SeaNorm;
    }

    internal struct WaterSample
    {
        internal byte Kind;
        internal byte Coverage;
    }

    /// <summary>Read-only, Burst-compatible view of the placed templates; default == no templates.</summary>
    /// <remarks>
    /// Pre: obtained from <see cref="PlanetTemplates.View"/> (or default). Post: valid while the owner is not disposed.
    /// Side effects: none.
    /// </remarks>
    public readonly struct TemplateView
    {
        // Inside a stamp the template drives the shape; a quarter of the noise keeps small-scale texture so stamps do
        // not look smoother than the procedural land around them.
        private const float NoiseKeep = 0.25f;
        private const float BlendStart = 0.65f;
        private const float SeaDepthFraction = 0.12f;
        private const float RiverDepthM = 1.2f;

        // FENCE: job safety rejects a default (unconstructed) container even when Count == 0 makes it unread, which
        //        broke every terrain job without templates. The buffers are immutable after Create and PlanetRig frees
        //        them only after the terrain completed its jobs, so skipping the safety handle loses no protection.
        //        Verify: remove the attributes and run ChunkMeshTests (schedules ChunkMeshJob with a default view).
        //        Ref: docs/roadmap/demo.md P3-03.
        [NativeDisableContainerSafetyRestriction] private readonly NativeArray<TemplateStamp>.ReadOnly _stamps;
        [NativeDisableContainerSafetyRestriction] private readonly NativeArray<ushort>.ReadOnly _heights;
        [NativeDisableContainerSafetyRestriction] private readonly NativeArray<WaterSample>.ReadOnly _water;
        private readonly int _count;

        internal TemplateView(NativeArray<TemplateStamp> stamps, NativeArray<ushort> heights, NativeArray<WaterSample> water)
        {
            _stamps = stamps.AsReadOnly();
            _heights = heights.AsReadOnly();
            _water = water.AsReadOnly();
            _count = stamps.Length;
        }

        /// <summary>Number of stamps.</summary>
        /// <remarks>Pre: none. Post: >= 0; 0 for default. Side effects: none.</remarks>
        public int Count => _count;

        /// <summary>Placement of stamp <paramref name="index"/> (centre, tangent axes, extent).</summary>
        /// <remarks>
        /// Pre: 0 &lt;= index &lt; Count.
        /// Post: the stamp <see cref="TryGetStamp"/> reports under that index; a copy.
        /// Side effects: none.
        /// </remarks>
        public TemplateStamp Stamp(int index)
        {
            Contract.Requires(index >= 0 && index < _count, "index out of range");
            return _stamps[index];
        }

        /// <summary>Height at <paramref name="dir"/> given the procedural height there.</summary>
        /// <remarks>
        /// Pre: dir unit length. Post: equals noiseHeight outside every stamp and where Count == 0; inside a stamp it
        ///      blends (smoothstep over the outer 35 % of the half extent) to template + 0.25·noise, so there is no
        ///      cliff at the seam. |result| &lt;= |noiseHeight| + 1.25 · max Amplitude + 1.2 m.
        /// Side effects: none. Burst-compatible.
        /// </remarks>
        public float Apply(float3 dir, float noiseHeight) => ApplyWithRiver(dir, noiseHeight, out _);

        internal bool CollectIntersecting(float3 chunkCenter, float chunkHalfAngleRad, out FixedList128Bytes<int> indices)
        {
            indices = default;
            for (int i = 0; i < _count; i++)
            {
                TemplateStamp s = _stamps[i];
                float stampMaxAngle = math.atan(s.TanHalf * 1.41421356f);
                float maxAngle = chunkHalfAngleRad + stampMaxAngle + 1e-3f;
                if (maxAngle < math.PI && math.dot(chunkCenter, s.Center) < math.cos(maxAngle))
                {
                    continue;
                }

                if (indices.Length >= indices.Capacity)
                {
                    return false;
                }

                indices.Add(i);
            }

            return true;
        }

        internal float ApplySubset(float3 dir, float noiseHeight, in FixedList128Bytes<int> indices) =>
            ApplySubset(dir, noiseHeight, indices, out _);

        internal float ApplySubset(float3 dir, float noiseHeight, in FixedList128Bytes<int> indices, out float river)
        {
            float h = noiseHeight;
            float bestRiver = 0f;
            for (int k = 0; k < indices.Length; k++)
            {
                TemplateStamp s = _stamps[indices[k]];
                float c = math.dot(dir, s.Center);
                if (c <= 0.5f)
                {
                    continue;
                }

                float3 p = dir / c;
                float u = math.dot(p, s.Right) / s.TanHalf;
                float v = math.dot(p, s.Up) / s.TanHalf;
                float m = math.max(math.abs(u), math.abs(v));
                if (m >= 1f)
                {
                    continue;
                }

                float w = 1f - math.smoothstep(BlendStart, 1f, m);
                float tpl = SampleStamp(s, u, v, out float stampRiver);
                h = math.lerp(h, tpl + noiseHeight * NoiseKeep, w);
                bestRiver = math.max(bestRiver, stampRiver * w);
            }

            river = bestRiver;
            return h;
        }

        internal float ApplyWithRiver(float3 dir, float noiseHeight, out float river)
        {
            float h = noiseHeight;
            float bestRiver = 0f;
            for (int i = 0; i < _count; i++)
            {
                TemplateStamp s = _stamps[i];
                float c = math.dot(dir, s.Center);
                if (c <= 0.5f)
                {
                    continue; // beyond 60°: outside any stamp (half angle ≤ 0.6 rad ≈ 34°, corners ≤ ~45°)
                }

                // Gnomonic projection onto the tangent plane at Center: great circles stay straight, so
                // rivers and coastlines keep their shape (planet-world.md: 模板 gnomonic 投影).
                float3 p = dir / c;
                float u = math.dot(p, s.Right) / s.TanHalf;
                float v = math.dot(p, s.Up) / s.TanHalf;
                float m = math.max(math.abs(u), math.abs(v));
                if (m >= 1f)
                {
                    continue;
                }

                float w = 1f - math.smoothstep(BlendStart, 1f, m);
                float tpl = SampleStamp(s, u, v, out float stampRiver);
                h = math.lerp(h, tpl + noiseHeight * NoiseKeep, w);
                bestRiver = math.max(bestRiver, stampRiver * w);
            }

            river = bestRiver;
            return h;
        }

        /// <summary>Whether <paramref name="dir"/> lies on a stamp's sea (nearest sample).</summary>
        /// <remarks>Pre: dir unit length. Post: false outside every stamp. Side effects: none.</remarks>
        public bool IsSea(float3 dir)
        {
            for (int i = 0; i < _count; i++)
            {
                TemplateStamp s = _stamps[i];
                float c = math.dot(dir, s.Center);
                if (c <= 0.5f)
                {
                    continue;
                }

                float3 p = dir / c;
                float u = math.dot(p, s.Right) / s.TanHalf;
                float v = math.dot(p, s.Up) / s.TanHalf;
                if (math.max(math.abs(u), math.abs(v)) >= 1f)
                {
                    continue;
                }

                int x = (int)math.round((u * 0.5f + 0.5f) * (s.Size - 1));
                int y = (int)math.round((0.5f - v * 0.5f) * (s.Size - 1));
                if (_water[s.Offset + y * s.Size + x].Kind == 1)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>How much of a river channel <paramref name="dir"/> lies in (P1-18 riverbed look).</summary>
        /// <remarks>
        /// Pre: dir unit length.
        /// Post: in [0, 1]: the same bilinear river mask that carves the channel in <see cref="Apply"/>, times that stamp's
        ///       blend weight, strongest stamp wins; 1 on the channel's centre line, falling to 0 one grid cell away;
        ///       0 outside every stamp and where Count == 0.
        /// Side effects: none. Burst-compatible.
        /// </remarks>
        public float River(float3 dir) => RiverAt(dir, false);

        /// <summary>Filtered river footprint shared by rendered banks and vegetation placement.</summary>
        /// <remarks>Pre: live or default view, unit direction. Post: [0,1], zero off stamps. Side effects: none.</remarks>
        public float RiverCoverage(float3 dir) => RiverAt(dir, true);

        private float RiverAt(float3 dir, bool filtered)
        {
            float best = 0f;
            for (int i = 0; i < _count; i++)
            {
                TemplateStamp s = _stamps[i];
                float c = math.dot(dir, s.Center);
                if (c <= 0.5f)
                {
                    continue;
                }

                float3 p = dir / c;
                float u = math.dot(p, s.Right) / s.TanHalf;
                float v = math.dot(p, s.Up) / s.TanHalf;
                float m = math.max(math.abs(u), math.abs(v));
                if (m >= 1f)
                {
                    continue;
                }

                float fx = math.clamp((u * 0.5f + 0.5f) * (s.Size - 1), 0f, s.Size - 1.001f);
                float fy = math.clamp((0.5f - v * 0.5f) * (s.Size - 1), 0f, s.Size - 1.001f);
                int x0 = (int)fx;
                int y0 = (int)fy;
                float tx = fx - x0;
                float ty = fy - y0;
                int i00 = s.Offset + y0 * s.Size + x0;
                int i10 = i00 + s.Size;
                float river = filtered ? Coverage(i00, i10, tx, ty)
                    : math.lerp(math.lerp(Is(i00, 2), Is(i00 + 1, 2), tx), math.lerp(Is(i10, 2), Is(i10 + 1, 2), tx), ty);
                best = math.max(best, river * (1f - math.smoothstep(BlendStart, 1f, m)));
            }

            return best;
        }

        /// <summary>Finds the stamp that shapes the ground most at <paramref name="dir"/>.</summary>
        /// <remarks>
        /// Pre: dir unit length.
        /// Post: false (index −1, weight 0) outside every stamp and where Count == 0; otherwise index is the stamp with
        ///       the largest blend weight (lowest index on a tie) and weight is that stamp's share in <see cref="Apply"/>:
        ///       1 in the inner 65 % of the half extent, falling to 0 at the edge.
        /// Side effects: none. Burst-compatible.
        /// </remarks>
        public bool TryGetStamp(float3 dir, out int index, out float weight)
        {
            index = -1;
            weight = 0f;
            for (int i = 0; i < _count; i++)
            {
                TemplateStamp s = _stamps[i];
                float c = math.dot(dir, s.Center);
                if (c <= 0.5f)
                {
                    continue;
                }

                float3 p = dir / c;
                float m = math.max(math.abs(math.dot(p, s.Right)), math.abs(math.dot(p, s.Up))) / s.TanHalf;
                if (m >= 1f)
                {
                    continue;
                }

                float w = 1f - math.smoothstep(BlendStart, 1f, m);
                if (w > weight)
                {
                    index = i;
                    weight = w;
                }
            }

            return index >= 0;
        }

        private float SampleStamp(in TemplateStamp s, float u, float v, out float river)
        {
            float fx = math.clamp((u * 0.5f + 0.5f) * (s.Size - 1), 0f, s.Size - 1.001f);
            float fy = math.clamp((0.5f - v * 0.5f) * (s.Size - 1), 0f, s.Size - 1.001f);
            int x0 = (int)fx;
            int y0 = (int)fy;
            float tx = fx - x0;
            float ty = fy - y0;
            int i00 = s.Offset + y0 * s.Size + x0;
            int i01 = i00 + 1;
            int i10 = i00 + s.Size;
            int i11 = i10 + 1;
            float n = math.lerp(math.lerp(_heights[i00], _heights[i01], tx), math.lerp(_heights[i10], _heights[i11], tx), ty)
                      * (1f / 65535f);
            float sea = math.lerp(math.lerp(Is(i00, 1), Is(i01, 1), tx), math.lerp(Is(i10, 1), Is(i11, 1), tx), ty);
            river = Coverage(i00, i10, tx, ty);
            float channel = math.lerp(math.lerp(Is(i00, 2), Is(i01, 2), tx), math.lerp(Is(i10, 2), Is(i11, 2), tx), ty);
            float land = (n - s.SeaNorm) / (1f - s.SeaNorm) * s.Amplitude;
            // Bilinear masks carve smooth basins/channels instead of 1-sample steps at every coastline.
            return land - sea * s.Amplitude * SeaDepthFraction - channel * RiverDepthM;
        }

        private float Coverage(int a, int b, float x, float y) =>
            math.lerp(math.lerp(_water[a].Coverage, _water[a + 1].Coverage, x),
                math.lerp(_water[b].Coverage, _water[b + 1].Coverage, x), y) * (1f / 255f);

        private float Is(int index, byte value) => _water[index].Kind == value ? 1f : 0f;
    }

    /// <summary>Owns the native buffers of the templates placed on one planet.</summary>
    /// <remarks>
    /// Pre: create with <see cref="Create"/> on the main thread; Dispose after every job using <see cref="View"/> finished.
    /// Post: View valid until Dispose. Side effects: allocates persistent native memory.
    /// REQ: docs/roadmap/demo.md (P3-03 D0), docs/design/planet-world.md#1-骨架層程序化地貌.
    /// </remarks>
    public sealed class PlanetTemplates : IDisposable
    {
        /// <summary>Full land relief of a template with ≥ 2500 m real relief, as a fraction of R.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const float AmplitudeFractionOfRadius = 0.045f;

        private NativeArray<TemplateStamp> _stamps;
        private NativeArray<ushort> _heights;
        private NativeArray<WaterSample> _water;

        private readonly string[] _stampIds;

        private PlanetTemplates(NativeArray<TemplateStamp> stamps, NativeArray<ushort> heights, NativeArray<WaterSample> water,
            float maxAmplitude, string[] stampIds)
        {
            _stampIds = stampIds;
            _stamps = stamps;
            _heights = heights;
            _water = water;
            MaxAbsContribution = 1.25f * maxAmplitude + 1.2f;
        }

        /// <summary>Burst view of the stamps.</summary>
        /// <remarks>Pre: not disposed. Post: Count == placements. Side effects: none.</remarks>
        public TemplateView View => new TemplateView(_stamps, _heights, _water);

        /// <summary>Source id of each stamp, indexed like <see cref="TemplateView.TryGetStamp"/>'s index.</summary>
        /// <remarks>Pre: none (stays readable after Dispose). Post: one non-empty id per placement. Side effects: none.</remarks>
        public IReadOnlyList<string> StampIds => _stampIds;

        /// <summary>Bound on how far templates move the surface beyond the noise bound (m).</summary>
        /// <remarks>Pre: none. Post: >= 0; |View.Apply(d, n)| &lt;= |n| + this. Side effects: none.</remarks>
        public float MaxAbsContribution { get; }

        /// <summary>Places templates.</summary>
        /// <remarks>
        /// Pre: config valid; sources non-empty; each placement's Source indexes sources.
        /// Post: one stamp per placement; amplitude = 0.045 R · clamp(relief / 2500 m, 0.35, 1).
        /// Side effects: allocates persistent native arrays (Dispose required).
        /// </remarks>
        public static PlanetTemplates Create(in PlanetConfig config, IReadOnlyList<TemplateSource> sources,
            IReadOnlyList<TemplatePlacement> placements)
        {
            Contract.Requires(config.IsValid, "config must be valid");
            Contract.Requires(sources != null && sources.Count > 0 && placements != null, "sources and placements required");
            int total = 0;
            foreach (TemplatePlacement p in placements)
            {
                Contract.Requires(p.Source < sources.Count, "placement source out of range");
                total += sources[p.Source].Size * sources[p.Source].Size;
            }

            var stamps = new NativeArray<TemplateStamp>(placements.Count, Allocator.Persistent);
            var heights = new NativeArray<ushort>(math.max(total, 1), Allocator.Persistent);
            var water = new NativeArray<WaterSample>(math.max(total, 1), Allocator.Persistent);
            var ids = new string[placements.Count];
            int offset = 0;
            float maxAmp = 0f;
            for (int i = 0; i < placements.Count; i++)
            {
                TemplatePlacement p = placements[i];
                TemplateSource src = sources[p.Source];
                ids[i] = src.Id;
                NativeArray<ushort>.Copy(src.Heights, 0, heights, offset, src.Heights.Length);
                BakeWater(src, water, offset);
                PlanetFrame f = PlanetFrame.FromUp(p.Center);
                // REQ: docs/architecture/planet-tech.md (Q-T5) — PlanetFrame.East is now screen-right when facing North.
                float3 east = f.East;
                float cr = math.cos(p.RotationRad);
                float sr = math.sin(p.RotationRad);
                float amp = config.Radius * AmplitudeFractionOfRadius * math.clamp(src.ReliefM / 2500f, 0.35f, 1f);
                maxAmp = math.max(maxAmp, amp);
                stamps[i] = new TemplateStamp
                {
                    Center = p.Center,
                    Right = east * cr + f.North * sr,
                    Up = f.North * cr - east * sr,
                    TanHalf = math.tan(p.HalfAngleRad),
                    Offset = offset,
                    Size = src.Size,
                    Amplitude = amp,
                    SeaNorm = src.SeaNorm,
                };
                offset += src.Heights.Length;
            }

            return new PlanetTemplates(stamps, heights, water, maxAmp, ids);
        }

        // Bake in stamp space so adjacent chunks and different LODs sample the same rounded bends.
        // Only river cells contribute. The 5x5 binomial kernel sums to 256, saturated to a byte.
        private static readonly int[] BankWeights = { 1, 4, 6, 4, 1 };

        private static void BakeWater(TemplateSource src, NativeArray<WaterSample> water, int offset)
        {
            int n = src.Size;
            for (int i = 0; i < src.Water.Length; i++)
            {
                byte kind = src.Water[i];
                if (kind == 0) continue;
                WaterSample cell = water[offset + i];
                cell.Kind = kind;
                water[offset + i] = cell;
                if (kind != 2) continue;

                int x = i % n, y = i / n;
                // A one-cell tributary has no interior. Preserve its spine through the blur.
                bool thin = (x > 0 && x + 1 < n && src.Water[i - 1] != 2 && src.Water[i + 1] != 2) ||
                            (y > 0 && y + 1 < n && src.Water[i - n] != 2 && src.Water[i + n] != 2);
                if (thin)
                {
                    cell.Coverage = 255;
                    water[offset + i] = cell;
                }
                for (int row = math.max(0, y - 2); row <= math.min(n - 1, y + 2); row++)
                for (int col = math.max(0, x - 2); col <= math.min(n - 1, x + 2); col++)
                {
                    int index = offset + row * n + col;
                    WaterSample target = water[index];
                    int weight = BankWeights[row - y + 2] * BankWeights[col - x + 2];
                    target.Coverage = (byte)math.min(255, target.Coverage + weight);
                    water[index] = target;
                }
            }
        }

        /// <summary>Surface height at <paramref name="dir"/> with templates over <paramref name="noise"/>.</summary>
        /// <remarks>Pre: not disposed; noise valid; dir unit. Post: View.Apply(dir, noise.Sample(dir)). Side effects: none.</remarks>
        public float Sample(in PlanetHeight noise, float3 dir) => View.Apply(math.normalize(dir), noise.Sample(dir));

        /// <summary>Releases native memory.</summary>
        /// <remarks>Pre: no job reads View. Post: View invalid. Side effects: frees memory; idempotent.</remarks>
        public void Dispose()
        {
            if (_stamps.IsCreated)
            {
                _stamps.Dispose();
                _heights.Dispose();
                _water.Dispose();
            }
        }
    }
}
