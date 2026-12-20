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
        private const int Resolution = 256;
        private const float Width = 48f;
        private static readonly int Map = Shader.PropertyToID("_CosmiForestFloor");
        private static readonly int Origin = Shader.PropertyToID("_CosmiFloorOrigin");
        private static readonly int East = Shader.PropertyToID("_CosmiFloorEast");
        private static readonly int North = Shader.PropertyToID("_CosmiFloorNorth");
        private readonly Dictionary<long, (float3 point, float root, float crown)> _stands = new();
        private readonly Color32[] _pixels = new Color32[Resolution * Resolution];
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
            _stands[key] = (point, math.max(0.36f, root), crown);
            if (math.all(math.isfinite(_centre)) && math.distancesq(point, _centre) < Width * Width) _dirty = true;
        }

        internal void Remove(long key)
        {
            if (_stands.Remove(key, out var stand) && math.all(math.isfinite(_centre)) &&
                math.distancesq(stand.point, _centre) < Width * Width)
                _dirty = true;
        }

        internal void Refresh(float3 focus, in PlanetConfig config)
        {
            if (!_dirty && math.all(math.isfinite(_centre)) && math.distancesq(_centre, focus) < 9f) return;
            _dirty = false;
            _centre = focus;
            PlanetFrame frame = PlanetFrame.FromUp(config.ToDirection(focus));
            Array.Clear(_pixels, 0, _pixels.Length);
            foreach (var stand in _stands.Values)
            {
                float3 delta = stand.point - focus;
                if (math.lengthsq(delta) > Width * Width) continue;
                Stamp(new float2(math.dot(delta, frame.East), math.dot(delta, frame.North)), stand.root, stand.crown);
            }

            if (_texture == null)
                _texture = new Texture2D(Resolution, Resolution, TextureFormat.RGBA32, false, true)
                    { name = "ForestFloor", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            _texture.SetPixels32(_pixels);
            _texture.Apply(false, false);
            UploadCount++;
            Shader.SetGlobalTexture(Map, _texture);
            Shader.SetGlobalVector(Origin, new Vector4(focus.x, focus.y, focus.z, 1f + (int)_season));
            Shader.SetGlobalVector(East, (Vector3)(frame.East / Width));
            Shader.SetGlobalVector(North, (Vector3)(frame.North / Width));
        }

        private void Stamp(float2 offset, float root, float crown)
        {
            const float texels = Resolution / Width;
            float2 centre = offset * texels + (Resolution - 1) * 0.5f;
            float radius = math.max(root, crown) * texels;
            int2 lo = math.max(0, (int2)math.floor(centre - radius));
            int2 hi = math.min(Resolution - 1, (int2)math.ceil(centre + radius));
            for (int y = lo.y; y <= hi.y; y++)
            {
                for (int x = lo.x; x <= hi.x; x++)
                {
                    float dist = math.distance(centre, new float2(x, y)) / texels;
                    float contact = 1f - math.smoothstep(root * 0.17f, root, dist);
                    float canopy = crown > 0f ? 1f - math.smoothstep(crown * 0.34f, crown, dist) : 0f;
                    // Max keeps overlapping crowns independent of cell streaming order.
                    ref Color32 pixel = ref _pixels[y * Resolution + x];
                    pixel.r = (byte)math.max(pixel.r, (int)(255f * contact));
                    pixel.g = (byte)math.max(pixel.g, (int)(255f * canopy));
                }
            }
        }

        internal void Release()
        {
            if (_texture == null) return;
            if (Shader.GetGlobalTexture(Map) == _texture)
            {
                Shader.SetGlobalVector(Origin, Vector4.zero);
                Shader.SetGlobalTexture(Map, null);
            }
            UnityEngine.Object.Destroy(_texture);
            _texture = null;
            _dirty = true;
        }
    }
}
