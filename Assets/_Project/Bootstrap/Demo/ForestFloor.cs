using System;
using System.Collections.Generic;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    // One local tangent map for both terrain and instanced grass. The red channel is contact
    // occlusion and green is the wider drip line. Neither depends on camera orientation.
    internal sealed class ForestFloor
    {
        // Keep 3 m of travel plus a bilinear tap outside the 24 m fade at the original texel pitch.
        private const int Resolution = 292;
        private const float Width = Resolution * (48f / 256f);
        private static readonly int Focus = Shader.PropertyToID("_CosmiFloorFocus");
        private static readonly int Map = Shader.PropertyToID("_CosmiForestFloor");
        private static readonly int Origin = Shader.PropertyToID("_CosmiFloorOrigin");
        private static readonly int East = Shader.PropertyToID("_CosmiFloorEast");
        private static readonly int North = Shader.PropertyToID("_CosmiFloorNorth");
        private static readonly ProfilerMarker RefreshMarker = new ProfilerMarker("ForestFloor.Refresh");
        private readonly Dictionary<long, (float3 point, float root, float crown)> _stands = new();
        private readonly List<(float3 point, float root, float crown)> _pendingAdded = new();
        private readonly byte[] _pixels = new byte[Resolution * Resolution * 2];
        private readonly Season _season;
        private Texture2D _texture;
        private PlanetFrame _frame;
        private float3 _centre = new float3(float.NaN);
        private bool _dirty = true;
        private bool _fullRebuild = true;

        internal int StandCount => _stands.Count;
        internal int UploadCount { get; private set; }
        internal bool NeedsRebuild => _texture == null || _fullRebuild;
        internal Texture2D TextureForTests => _texture;

        // V22/V23/V24: O(1) CPU canopy drip-line lookup from the cached RG buffer (zero GPU readback, zero GC).
        internal float SampleCanopyAt(float3 worldPos)
        {
            if (!math.all(math.isfinite(_centre))) return 0f;
            float3 delta = worldPos - _centre;
            float u = math.dot(delta, _frame.East) / Width + 0.5f;
            float v = math.dot(delta, _frame.North) / Width + 0.5f;
            if (u < 0f || u >= 1f || v < 0f || v >= 1f) return 0f;
            int x = math.clamp((int)(u * Resolution), 0, Resolution - 1);
            int y = math.clamp((int)(v * Resolution), 0, Resolution - 1);
            return _pixels[2 * (y * Resolution + x) + 1] / 255f;
        }

        internal ForestFloor(Season season) => _season = season;

        internal void Add(long key, float3 point, ScatterShape shape, float size, bool bare)
        {
            float root = shape switch
            {
                ScatterShape.Tree => size * 0.21f,
                ScatterShape.OreVein or ScatterShape.Crystal => size * 0.84f,
                ScatterShape.Rock or ScatterShape.Shrub or ScatterShape.Mushroom => size * 0.68f,
                ScatterShape.Bamboo or ScatterShape.Cactus or ScatterShape.Spire => size * 0.32f,
                _ => 0f,
            };
            if (root <= 0f) return;

            float crown = shape == ScatterShape.Tree ? size * (bare ? 0.4f : 0.62f) : 0f;
            root = math.max(0.36f, root);
            if (_stands.TryGetValue(key, out var old))
            {
                if (old.point.Equals(point) && old.root == root && old.crown == crown) return;
                if (InRange(old.point, old.root, old.crown) || InRange(point, root, crown))
                {
                    _fullRebuild = true;
                    _dirty = true;
                }
                _stands[key] = (point, root, crown);
                return;
            }
            _stands[key] = (point, root, crown);
            if (InRange(point, root, crown))
            {
                if (!_fullRebuild) _pendingAdded.Add((point, root, crown));
                _dirty = true;
            }
        }

        private bool InRange(float3 point, float root, float crown)
        {
            float reach = Width * 0.5f + math.max(root, crown);
            return math.distancesq(point, _centre) <= reach * reach;
        }

        internal void Remove(long key)
        {
            if (_stands.Remove(key, out var stand) && InRange(stand.point, stand.root, stand.crown))
            {
                _fullRebuild = true;
                _dirty = true;
            }
        }

        internal void Refresh(float3 focus, in PlanetConfig config)
        {
            using var _ = RefreshMarker.Auto();
            Shader.SetGlobalVector(Focus, new Vector4(focus.x, focus.y, focus.z, 1f));
            if (!math.all(math.isfinite(_centre)) || math.distancesq(_centre, focus) >= 9f)
            {
                _centre = focus;
                _fullRebuild = true;
                _dirty = true;
            }
            else if (_texture == null)
            {
                _fullRebuild = true;
            }
            else if (!_dirty) return;
            _dirty = false;
            if (_fullRebuild)
            {
                _frame = PlanetFrame.FromUp(config.ToDirection(_centre));
                Array.Clear(_pixels, 0, _pixels.Length);
                foreach (var stand in _stands.Values)
                {
                    if (!InRange(stand.point, stand.root, stand.crown)) continue;
                    float3 delta = stand.point - _centre;
                    Stamp(new float2(math.dot(delta, _frame.East), math.dot(delta, _frame.North)), stand.root, stand.crown);
                }
                _pendingAdded.Clear();
                _fullRebuild = false;
            }
            else if (_pendingAdded.Count > 0)
            {
                // Stamp uses math.max, so newly added stands merge identically onto the cached pixel buffer.
                for (int i = 0; i < _pendingAdded.Count; i++)
                {
                    var stand = _pendingAdded[i];
                    if (!InRange(stand.point, stand.root, stand.crown)) continue;
                    float3 delta = stand.point - _centre;
                    Stamp(new float2(math.dot(delta, _frame.East), math.dot(delta, _frame.North)), stand.root, stand.crown);
                }
                _pendingAdded.Clear();
            }

            if (_texture == null)
                _texture = new Texture2D(Resolution, Resolution, TextureFormat.RG16, false, true)
                    { name = "ForestFloor", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            _texture.SetPixelData(_pixels, 0);
            _texture.Apply(false, false);
            UploadCount++;
            Shader.SetGlobalTexture(Map, _texture);
            Shader.SetGlobalVector(Origin, new Vector4(_centre.x, _centre.y, _centre.z, 1f + (int)_season));
            Shader.SetGlobalVector(East, (Vector3)(_frame.East / Width));
            Shader.SetGlobalVector(North, (Vector3)(_frame.North / Width));
        }

        private void Stamp(float2 offset, float root, float crown)
        {
            const float texels = Resolution / Width;
            float2 centre = offset * texels + (Resolution - 1) * 0.5f;
            float rootTexels = root * texels;
            float crownTexels = crown * texels;
            float radius = math.max(rootTexels, crownTexels);
            float radiusSq = radius * radius;
            float rootScale = 1f / (rootTexels * 0.83f);
            float crownScale = crown > 0f ? 1f / (crownTexels * 0.66f) : 0f;
            int2 lo = math.max(0, (int2)math.floor(centre - radius));
            int2 hi = math.min(Resolution - 1, (int2)math.ceil(centre + radius));
            for (int y = lo.y; y <= hi.y; y++)
            {
                float dy = centre.y - y;
                float dySq = dy * dy;
                int row = y * Resolution;
                for (int x = lo.x; x <= hi.x; x++)
                {
                    float dx = centre.x - x;
                    float d2 = dx * dx + dySq;
                    if (d2 >= radiusSq) continue;
                    float dist = math.sqrt(d2);
                    // Crowns cover many more pixels than roots. Skip zero contributions without
                    // changing the max blend or its independence from cell streaming order.
                    int p = 2 * (row + x);
                    if (dist < rootTexels)
                    {
                        float contact = math.min(1f, (rootTexels - dist) * rootScale);
                        _pixels[p] = (byte)math.max(_pixels[p], (int)(255f * contact * contact * (3f - 2f * contact)));
                    }
                    if (dist < crownTexels)
                    {
                        float canopy = math.min(1f, (crownTexels - dist) * crownScale);
                        _pixels[p + 1] = (byte)math.max(_pixels[p + 1], (int)(255f * canopy * canopy * (3f - 2f * canopy)));
                    }
                }
            }
        }

        internal void Release()
        {
            _pendingAdded.Clear();
            _fullRebuild = true;
            if (_texture == null) return;
            if (Shader.GetGlobalTexture(Map) == _texture)
            {
                Shader.SetGlobalVector(Origin, Vector4.zero);
                Shader.SetGlobalVector(Focus, Vector4.zero);
                Shader.SetGlobalTexture(Map, null);
            }
            UnityEngine.Object.Destroy(_texture);
            _texture = null;
            _dirty = true;
        }
    }
}
