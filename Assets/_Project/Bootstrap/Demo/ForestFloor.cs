using System;
using System.Collections.Generic;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;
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
        private readonly Dictionary<long, (float3 point, float root, float crown)> _stands = new();
        private readonly byte[] _pixels = new byte[Resolution * Resolution * 2];
        private readonly Season _season;
        private Texture2D _texture;
        private float3 _centre = new float3(float.NaN);
        private bool _dirty = true;

        internal int StandCount => _stands.Count;
        internal int UploadCount { get; private set; }
        internal Texture2D TextureForTests => _texture;

        internal ForestFloor(Season season) => _season = season;

        internal void Add(long key, float3 point, ScatterShape shape, float size, bool bare)
        {
            float root = shape switch
            {
                ScatterShape.Tree => size * 0.21f,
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
                _dirty |= InRange(old.point, old.root, old.crown);
            }
            _stands[key] = (point, root, crown);
            _dirty |= InRange(point, root, crown);
        }

        private bool InRange(float3 point, float root, float crown)
        {
            float reach = Width * 0.5f + math.max(root, crown);
            return math.distancesq(point, _centre) <= reach * reach;
        }

        internal void Remove(long key)
        {
            if (_stands.Remove(key, out var stand) && InRange(stand.point, stand.root, stand.crown))
                _dirty = true;
        }

        internal void Refresh(float3 focus, in PlanetConfig config)
        {
            Shader.SetGlobalVector(Focus, new Vector4(focus.x, focus.y, focus.z, 1f));
            if (!math.all(math.isfinite(_centre)) || math.distancesq(_centre, focus) >= 9f) _centre = focus;
            else if (!_dirty) return;
            _dirty = false;
            PlanetFrame frame = PlanetFrame.FromUp(config.ToDirection(_centre));
            Array.Clear(_pixels, 0, _pixels.Length);
            foreach (var stand in _stands.Values)
            {
                if (!InRange(stand.point, stand.root, stand.crown)) continue;
                float3 delta = stand.point - _centre;
                Stamp(new float2(math.dot(delta, frame.East), math.dot(delta, frame.North)), stand.root, stand.crown);
            }

            if (_texture == null)
                _texture = new Texture2D(Resolution, Resolution, TextureFormat.RG16, false, true)
                    { name = "ForestFloor", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            _texture.SetPixelData(_pixels, 0);
            _texture.Apply(false, false);
            UploadCount++;
            Shader.SetGlobalTexture(Map, _texture);
            Shader.SetGlobalVector(Origin, new Vector4(_centre.x, _centre.y, _centre.z, 1f + (int)_season));
            Shader.SetGlobalVector(East, (Vector3)(frame.East / Width));
            Shader.SetGlobalVector(North, (Vector3)(frame.North / Width));
        }

        private void Stamp(float2 offset, float root, float crown)
        {
            const float texels = Resolution / Width;
            float2 centre = offset * texels + (Resolution - 1) * 0.5f;
            float radius = math.max(root, crown) * texels;
            float rootScale = 1f / (root * texels * 0.83f);
            float crownScale = crown > 0f ? 1f / (crown * texels * 0.66f) : 0f;
            int2 lo = math.max(0, (int2)math.floor(centre - radius));
            int2 hi = math.min(Resolution - 1, (int2)math.ceil(centre + radius));
            for (int y = lo.y; y <= hi.y; y++)
            {
                for (int x = lo.x; x <= hi.x; x++)
                {
                    float dx = centre.x - x, dy = centre.y - y;
                    float d2 = dx * dx + dy * dy;
                    if (d2 >= radius * radius) continue;
                    float dist = math.sqrt(d2);
                    float contact = math.saturate((root * texels - dist) * rootScale);
                    float canopy = math.saturate((crown * texels - dist) * crownScale);
                    // Max keeps overlapping crowns independent of cell streaming order.
                    int p = 2 * (y * Resolution + x);
                    _pixels[p] = (byte)math.max(_pixels[p], (int)(255f * contact * contact * (3f - 2f * contact)));
                    _pixels[p + 1] = (byte)math.max(_pixels[p + 1], (int)(255f * canopy * canopy * (3f - 2f * canopy)));
                }
            }
        }

        internal void Release()
        {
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
