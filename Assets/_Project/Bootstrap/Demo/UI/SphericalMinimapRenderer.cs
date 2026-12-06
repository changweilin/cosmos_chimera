using System;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo.UI
{
    /// <summary>
    /// Renders a BotW-style circular spherical tangent-plane minimap texture with zero per-frame heap allocation.
    /// </summary>
    internal sealed class SphericalMinimapRenderer : IDisposable
    {
        internal const int Size = 128;
        private const float Center = (Size - 1) * 0.5f;
        private const float RadiusPx = 61f;

        private readonly Texture2D _texture;
        private readonly Color32[] _basePixels;
        private readonly Color32[] _workPixels;

        internal Texture2D Texture => _texture;

        internal SphericalMinimapRenderer()
        {
            _texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false, false)
            {
                name = "SphericalMinimapDisc",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            _basePixels = new Color32[Size * Size];
            _workPixels = new Color32[Size * Size];
            BuildBaseDisc();
        }

        private void BuildBaseDisc()
        {
            var bg = new Color32(14, 19, 26, 214);
            var ring = new Color32(198, 166, 102, 54);
            var cross = new Color32(148, 138, 114, 34);

            for (int y = 0; y < Size; y++)
            {
                float dy = y - Center;
                for (int x = 0; x < Size; x++)
                {
                    float dx = x - Center;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    if (dist > RadiusPx + 1.2f)
                    {
                        _basePixels[y * Size + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    byte alpha = (byte)Mathf.RoundToInt(Mathf.Clamp01(RadiusPx + 0.8f - dist) * bg.a);
                    Color32 c = new Color32(bg.r, bg.g, bg.b, alpha);

                    // Subtle 45m / 90m range rings and orthogonal hairlines.
                    if (Mathf.Abs(dist - RadiusPx * 0.42f) < 0.7f || Mathf.Abs(dist - RadiusPx * 0.82f) < 0.7f)
                    {
                        c = Blend(c, ring);
                    }
                    else if ((Mathf.Abs(dx) < 0.6f || Mathf.Abs(dy) < 0.6f) && dist < RadiusPx - 2f)
                    {
                        c = Blend(c, cross);
                    }

                    _basePixels[y * Size + x] = c;
                }
            }
        }

        internal void Render(
            float3 playerUp,
            float3 cameraHeading,
            float planetRadiusM,
            float rangeM,
            RunLayout layout,
            bool isInsideSafeZone,
            LayoutClearance clearance = null)
        {
            Array.Copy(_basePixels, _workPixels, _basePixels.Length);

            if (layout != null && planetRadiusM > 0f && rangeM > 0f &&
                math.all(math.isfinite(playerUp)) && math.all(math.isfinite(cameraHeading)))
            {
                var safeZoneFill = isInsideSafeZone
                    ? new Color32(58, 132, 92, 62)
                    : new Color32(72, 138, 96, 42);
                var safeZoneBorder = new Color32(138, 212, 162, 132);
                if (layout.Settlements != null)
                {
                    for (int i = 0; i < layout.Settlements.Count; i++)
                    {
                        RunSettlement s = layout.Settlements[i];
                        if (!LayoutClearance.IsInhabited(s.Kind))
                        {
                            continue;
                        }

                        float safeRadiusM = clearance != null
                            ? math.max(LayoutClearance.MinSettlementRadiusM, clearance.SettlementRadiusM(i))
                            : LayoutClearance.MinSettlementRadiusM;
                        float safeRadiusPx = (safeRadiusM / rangeM) * RadiusPx;
                        if (DemoNavigation.TryProjectToMinimap(
                                playerUp, s.Center, cameraHeading, planetRadiusM, rangeM,
                                out float nx, out float ny, out float distM, out _) &&
                            distM <= rangeM + safeRadiusM)
                        {
                            float cx = Center + nx * RadiusPx;
                            float cy = Center + ny * RadiusPx;
                            DrawRing(cx, cy, safeRadiusPx, safeZoneFill, safeZoneBorder);
                        }
                    }
                }

                var mainRoadCol = new Color32(212, 184, 126, 200);
                var trailCol = new Color32(168, 152, 118, 145);
                if (layout.Roads != null)
                {
                    float cullRangeM = rangeM * 1.35f;
                    for (int r = 0; r < layout.Roads.Count; r++)
                    {
                        RunRoad road = layout.Roads[r];
                        if (road.Points == null || road.Points.Count < 2)
                        {
                            continue;
                        }

                        Color32 roadColor = road.Class == RoadClass.Main ? mainRoadCol : trailCol;
                        int thickness = road.Class == RoadClass.Main ? 1 : 0;
                        bool prevValid = false;
                        float px0 = 0f, py0 = 0f;
                        for (int p = 0; p < road.Points.Count; p++)
                        {
                            if (!DemoNavigation.TryProjectToMinimapUnclamped(
                                    playerUp, road.Points[p], cameraHeading, planetRadiusM, rangeM,
                                    out float ux, out float uy, out float distM) ||
                                distM > cullRangeM)
                            {
                                prevValid = false;
                                continue;
                            }

                            float px1 = Center + ux * RadiusPx;
                            float py1 = Center + uy * RadiusPx;
                            if (prevValid)
                            {
                                DrawLine(px0, py0, px1, py1, roadColor, thickness);
                            }

                            px0 = px1;
                            py0 = py1;
                            prevValid = true;
                        }
                    }
                }
            }

            _texture.SetPixels32(_workPixels);
            _texture.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        }

        private void DrawRing(float cx, float cy, float radiusPx, Color32 fill, Color32 border)
        {
            int minX = Mathf.Max(0, Mathf.FloorToInt(cx - radiusPx - 2f));
            int maxX = Mathf.Min(Size - 1, Mathf.CeilToInt(cx + radiusPx + 2f));
            int minY = Mathf.Max(0, Mathf.FloorToInt(cy - radiusPx - 2f));
            int maxY = Mathf.Min(Size - 1, Mathf.CeilToInt(cy + radiusPx + 2f));

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float dxDisc = x - Center;
                    float dyDisc = y - Center;
                    if (dxDisc * dxDisc + dyDisc * dyDisc > RadiusPx * RadiusPx)
                    {
                        continue;
                    }

                    float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    if (d > radiusPx + 1f)
                    {
                        continue;
                    }

                    int idx = y * Size + x;
                    Color32 tint = Mathf.Abs(d - radiusPx) <= 1.1f ? border : fill;
                    _workPixels[idx] = Blend(_workPixels[idx], tint);
                }
            }
        }

        private void DrawLine(float x0, float y0, float x1, float y1, Color32 color, int extraThickness)
        {
            float dx = x1 - x0;
            float dy = y1 - y0;
            int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy))));
            if (steps > 256)
            {
                steps = 256;
            }

            float maxR2 = (RadiusPx - 1f) * (RadiusPx - 1f);
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                int px = Mathf.RoundToInt(x0 + dx * t);
                int py = Mathf.RoundToInt(y0 + dy * t);
                for (int oy = -extraThickness; oy <= extraThickness; oy++)
                {
                    int yy = py + oy;
                    if (yy < 0 || yy >= Size) continue;
                    for (int ox = -extraThickness; ox <= extraThickness; ox++)
                    {
                        int xx = px + ox;
                        if (xx < 0 || xx >= Size) continue;
                        float ddx = xx - Center;
                        float ddy = yy - Center;
                        if (ddx * ddx + ddy * ddy > maxR2) continue;
                        int idx = yy * Size + xx;
                        _workPixels[idx] = Blend(_workPixels[idx], color);
                    }
                }
            }
        }

        private static Color32 Blend(Color32 dst, Color32 src)
        {
            if (dst.a == 0) return dst;
            float a = src.a / 255f;
            byte r = (byte)Mathf.RoundToInt(dst.r * (1f - a) + src.r * a);
            byte g = (byte)Mathf.RoundToInt(dst.g * (1f - a) + src.g * a);
            byte b = (byte)Mathf.RoundToInt(dst.b * (1f - a) + src.b * a);
            return new Color32(r, g, b, dst.a);
        }

        public void Dispose()
        {
            if (_texture != null)
            {
                UnityEngine.Object.DestroyImmediate(_texture);
            }
        }
    }
}
