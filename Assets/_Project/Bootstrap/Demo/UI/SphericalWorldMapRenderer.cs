using System;
using System.Collections.Generic;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo.UI
{
    /// <summary>
    /// Renders an interactive rotating orthographic globe from a 6-face cube-sphere cartographic atlas
    /// (zero equirectangular projection, zero per-frame heap allocation).
    /// REQ: docs/design/lobby-meta.md, docs/design/planet-world.md (GD-06).
    /// </summary>
    internal sealed class SphericalWorldMapRenderer : IDisposable
    {
        internal const int AtlasRes = 64;
        internal const int GlobeSize = 320;
        private const float Center = (GlobeSize - 1) * 0.5f;
        private const float GlobeRadiusPx = 152f;
        internal const float GlobeRadiusNorm = GlobeRadiusPx / (GlobeSize * 0.5f);

        private readonly Texture2D _texture;
        private readonly Color32[] _atlasPixels;
        private readonly Color32[] _workPixels;
        private bool _atlasBaked;

        internal Texture2D Texture => _texture;

        internal SphericalWorldMapRenderer()
        {
            _texture = new Texture2D(GlobeSize, GlobeSize, TextureFormat.RGBA32, false, false)
            {
                name = "SphericalWorldMapGlobe",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            _atlasPixels = new Color32[6 * AtlasRes * AtlasRes];
            _workPixels = new Color32[GlobeSize * GlobeSize];
        }

        internal void EnsureAtlasBaked(Func<float3, bool> isSea, Func<float3, float> groundAltitude, float planetRadiusM)
        {
            if (_atlasBaked)
            {
                return;
            }

            float maxAlt = math.max(12f, planetRadiusM * 0.045f);
            for (int face = 0; face < 6; face++)
            {
                int faceOffset = face * AtlasRes * AtlasRes;
                for (int y = 0; y < AtlasRes; y++)
                {
                    float v = (y + 0.5f) / AtlasRes;
                    for (int x = 0; x < AtlasRes; x++)
                    {
                        float u = (x + 0.5f) / AtlasRes;
                        float3 dir = WorldMapProjection.CubeFaceUvToDirection(face, u, v);
                        bool sea = isSea != null && isSea(dir);
                        float alt = groundAltitude != null ? groundAltitude(dir) : 0f;

                        Color32 col;
                        if (sea)
                        {
                            float depth01 = math.clamp(-alt / math.max(4f, maxAlt * 0.35f), 0f, 1f);
                            col = LerpColor(
                                new Color32(42, 92, 134, 255),
                                new Color32(18, 44, 78, 255),
                                depth01);
                        }
                        else
                        {
                            float elev01 = math.clamp(alt / maxAlt, 0f, 1f);
                            float polar01 = math.smoothstep(0.66f, 0.88f, math.abs(dir.y));
                            Color32 land = elev01 < 0.38f
                                ? LerpColor(new Color32(62, 108, 72, 255), new Color32(114, 138, 86, 255), elev01 / 0.38f)
                                : LerpColor(new Color32(138, 128, 92, 255), new Color32(182, 174, 158, 255), (elev01 - 0.38f) / 0.62f);
                            col = LerpColor(land, new Color32(204, 218, 228, 255), polar01 * 0.72f);
                        }

                        _atlasPixels[faceOffset + y * AtlasRes + x] = col;
                    }
                }
            }

            _atlasBaked = true;
        }

        internal void Render(
            float3 viewDir,
            float3 playerDir,
            float3 playerFacing,
            RunLayout layout,
            Func<int, bool> isSettlementAccessible,
            int selectedSettlementIndex,
            IReadOnlyList<StarRiftEntry> starRifts,
            IReadOnlyList<float3> dungeonDirs,
            bool hasQuestTarget,
            float3 questDir,
            bool questIsMain,
            IReadOnlyList<WorldMapPin> pins,
            int trackedPinId)
        {
            WorldMapProjection.BuildViewBasis(viewDir, out float3 east, out float3 north);
            float3 v = math.normalize(viewDir);
            float invR = 1f / GlobeRadiusPx;
            float3 lightDir = math.normalize(east * -0.35f + north * 0.45f + v * 0.82f);
            var bgClear = new Color32(0, 0, 0, 0);
            var rimGold = new Color32(214, 182, 114, 220);
            var gridLine = new Color32(224, 210, 178, 34);

            for (int py = 0; py < GlobeSize; py++)
            {
                float ny = (py - Center) * invR;
                float ny2 = ny * ny;
                int rowOffset = py * GlobeSize;
                for (int px = 0; px < GlobeSize; px++)
                {
                    float nx = (px - Center) * invR;
                    float r2 = nx * nx + ny2;
                    if (r2 > 1.022f)
                    {
                        _workPixels[rowOffset + px] = bgClear;
                        continue;
                    }

                    if (r2 > 1f)
                    {
                        float rimAlpha = Mathf.Clamp01((1.022f - r2) / 0.022f);
                        _workPixels[rowOffset + px] = new Color32(rimGold.r, rimGold.g, rimGold.b,
                            (byte)Mathf.RoundToInt(rimGold.a * rimAlpha));
                        continue;
                    }

                    float z = Mathf.Sqrt(Mathf.Max(0f, 1f - r2));
                    float3 dir = math.normalize(east * nx + north * ny + v * z);
                    WorldMapProjection.DirectionToCubeFaceUv(dir, out int face, out float fu, out float fv);

                    int ax = Mathf.Clamp((int)(fu * (AtlasRes - 1)), 0, AtlasRes - 1);
                    int ay = Mathf.Clamp((int)(fv * (AtlasRes - 1)), 0, AtlasRes - 1);
                    Color32 baseCol = _atlasPixels[face * AtlasRes * AtlasRes + ay * AtlasRes + ax];

                    // Subtle cube-face graticule helps read spherical curvature.
                    float edgeU = Mathf.Min(fu, 1f - fu);
                    float edgeV = Mathf.Min(fv, 1f - fv);
                    if (edgeU < 0.014f || edgeV < 0.014f)
                    {
                        baseCol = Blend(baseCol, gridLine);
                    }

                    float ndl = Mathf.Clamp01(math.dot(dir, lightDir));
                    float shade = 0.62f + 0.44f * ndl;
                    float limb = Mathf.Clamp01(z * 4.5f);
                    float finalShade = shade * (0.76f + 0.24f * limb);
                    Color32 shaded = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt(baseCol.r * finalShade), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(baseCol.g * finalShade), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(baseCol.b * finalShade), 0, 255),
                        255);

                    // Subtle atmospheric blue-gold halo near the globe limb.
                    if (z < 0.22f)
                    {
                        float f = (0.22f - z) / 0.22f;
                        shaded = Blend(shaded, new Color32(168, 198, 224, (byte)Mathf.RoundToInt(f * f * 84f)));
                    }

                    _workPixels[rowOffset + px] = shaded;
                }
            }

            // Roads on front hemisphere.
            if (layout != null && layout.Roads != null)
            {
                var mainRoad = new Color32(226, 196, 130, 215);
                var trailRoad = new Color32(180, 162, 126, 165);
                for (int r = 0; r < layout.Roads.Count; r++)
                {
                    RunRoad road = layout.Roads[r];
                    if (road.Points == null || road.Points.Count < 2) continue;
                    Color32 roadCol = road.Class == RoadClass.Main ? mainRoad : trailRoad;
                    int thick = road.Class == RoadClass.Main ? 1 : 0;
                    bool prevOk = false;
                    float px0 = 0f, py0 = 0f;
                    for (int p = 0; p < road.Points.Count; p++)
                    {
                        if (!WorldMapProjection.TryProjectToGlobe(road.Points[p], v, east, north,
                                out float nx, out float ny, out _))
                        {
                            prevOk = false;
                            continue;
                        }

                        float px1 = Center + nx * GlobeRadiusPx;
                        float py1 = Center + ny * GlobeRadiusPx;
                        if (prevOk)
                        {
                            DrawLine(px0, py0, px1, py1, roadCol, thick);
                        }

                        px0 = px1;
                        py0 = py1;
                        prevOk = true;
                    }
                }
            }

            // Dungeon entrances (amber squares).
            if (dungeonDirs != null)
            {
                var dungeonFill = new Color32(236, 146, 56, 255);
                var dungeonEdge = new Color32(28, 20, 16, 255);
                for (int i = 0; i < dungeonDirs.Count; i++)
                {
                    if (!WorldMapProjection.TryProjectToGlobe(dungeonDirs[i], v, east, north,
                            out float nx, out float ny, out _)) continue;
                    DrawSquare(Center + nx * GlobeRadiusPx, Center + ny * GlobeRadiusPx, 3, dungeonFill, dungeonEdge);
                }
            }

            // Star Rifts (element colored diamonds).
            if (starRifts != null)
            {
                var riftEdge = new Color32(255, 255, 255, 240);
                for (int i = 0; i < starRifts.Count; i++)
                {
                    StarRiftEntry rift = starRifts[i];
                    if (rift.Cleared || math.lengthsq(rift.Direction) < 0.5f) continue;
                    if (!WorldMapProjection.TryProjectToGlobe(rift.Direction, v, east, north,
                            out float nx, out float ny, out _)) continue;
                    Color ec = UiProceduralArt.ElementAccentColor(rift.MainElement);
                    var fill = new Color32(
                        (byte)Mathf.RoundToInt(ec.r * 255f),
                        (byte)Mathf.RoundToInt(ec.g * 255f),
                        (byte)Mathf.RoundToInt(ec.b * 255f), 255);
                    DrawDiamond(Center + nx * GlobeRadiusPx, Center + ny * GlobeRadiusPx, 4, fill, riftEdge);
                }
            }

            // Settlements (teal = accessible fast travel, muted ivory = unvisited, gold halo = selected).
            if (layout != null && layout.Settlements != null)
            {
                var openFill = new Color32(72, 224, 178, 255);
                var lockedFill = new Color32(194, 188, 174, 220);
                var edge = new Color32(18, 24, 30, 255);
                var selRing = new Color32(250, 212, 92, 255);
                for (int i = 0; i < layout.Settlements.Count; i++)
                {
                    RunSettlement s = layout.Settlements[i];
                    if (!LayoutClearance.IsInhabited(s.Kind)) continue;
                    if (!WorldMapProjection.TryProjectToGlobe(s.Center, v, east, north,
                            out float nx, out float ny, out _)) continue;
                    float cx = Center + nx * GlobeRadiusPx;
                    float cy = Center + ny * GlobeRadiusPx;
                    bool open = isSettlementAccessible != null && isSettlementAccessible(i);
                    if (i == selectedSettlementIndex)
                    {
                        DrawCircleOutline(cx, cy, 8f, selRing);
                    }
                    DrawDisc(cx, cy, 5f, open ? openFill : lockedFill, edge);
                }
            }

            // Custom pins.
            if (pins != null)
            {
                var edge = new Color32(16, 18, 22, 255);
                var trackRing = new Color32(255, 228, 92, 255);
                for (int i = 0; i < pins.Count; i++)
                {
                    WorldMapPin pin = pins[i];
                    if (!WorldMapProjection.TryProjectToGlobe(pin.Direction, v, east, north,
                            out float nx, out float ny, out _)) continue;
                    float cx = Center + nx * GlobeRadiusPx;
                    float cy = Center + ny * GlobeRadiusPx;
                    Color32 fill = PinColor(pin.Kind);
                    if (pin.PinId == trackedPinId)
                    {
                        DrawCircleOutline(cx, cy, 7.5f, trackRing);
                    }
                    DrawDiamond(cx, cy, 4, fill, edge);
                }
            }

            // Active quest target.
            if (hasQuestTarget && math.lengthsq(questDir) > 0.5f &&
                WorldMapProjection.TryProjectToGlobe(questDir, v, east, north, out float qnx, out float qny, out _))
            {
                float cx = Center + qnx * GlobeRadiusPx;
                float cy = Center + qny * GlobeRadiusPx;
                Color32 qFill = questIsMain
                    ? new Color32(252, 206, 62, 255)
                    : new Color32(72, 224, 248, 255);
                DrawCircleOutline(cx, cy, 8.5f, qFill);
                DrawDiamond(cx, cy, 3, qFill, new Color32(22, 18, 12, 255));
            }

            // Player marker + facing arrow.
            if (math.lengthsq(playerDir) > 0.5f &&
                WorldMapProjection.TryProjectToGlobe(playerDir, v, east, north, out float pnx, out float pny, out _))
            {
                float cx = Center + pnx * GlobeRadiusPx;
                float cy = Center + pny * GlobeRadiusPx;
                DrawDisc(cx, cy, 5f, new Color32(255, 96, 84, 255), new Color32(255, 255, 255, 255));
                if (math.lengthsq(playerFacing) > 1e-4f)
                {
                    float fx = math.dot(math.normalize(playerFacing), east);
                    float fy = math.dot(math.normalize(playerFacing), north);
                    float fLen = math.sqrt(fx * fx + fy * fy);
                    if (fLen > 0.05f)
                    {
                        DrawLine(cx, cy, cx + (fx / fLen) * 11f, cy + (fy / fLen) * 11f,
                            new Color32(255, 255, 255, 255), 1);
                    }
                }
            }

            _texture.SetPixels32(_workPixels);
            _texture.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        }

        private static Color32 PinColor(WorldMapPinKind kind) => kind switch
        {
            WorldMapPinKind.Landmark => new Color32(114, 198, 255, 255),
            WorldMapPinKind.Resource => new Color32(112, 232, 134, 255),
            WorldMapPinKind.Danger => new Color32(246, 98, 118, 255),
            _ => new Color32(228, 162, 255, 255),
        };

        private static Color32 LerpColor(Color32 a, Color32 b, float t)
        {
            t = Mathf.Clamp01(t);
            return new Color32(
                (byte)Mathf.RoundToInt(a.r + (b.r - a.r) * t),
                (byte)Mathf.RoundToInt(a.g + (b.g - a.g) * t),
                (byte)Mathf.RoundToInt(a.b + (b.b - a.b) * t),
                255);
        }

        private static Color32 Blend(Color32 dst, Color32 src)
        {
            float a = src.a / 255f;
            return new Color32(
                (byte)Mathf.RoundToInt(dst.r * (1f - a) + src.r * a),
                (byte)Mathf.RoundToInt(dst.g * (1f - a) + src.g * a),
                (byte)Mathf.RoundToInt(dst.b * (1f - a) + src.b * a),
                dst.a);
        }

        private void SetPixelInsideGlobe(int x, int y, Color32 col)
        {
            if (x < 0 || x >= GlobeSize || y < 0 || y >= GlobeSize) return;
            float dx = x - Center;
            float dy = y - Center;
            if (dx * dx + dy * dy > GlobeRadiusPx * GlobeRadiusPx) return;
            _workPixels[y * GlobeSize + x] = Blend(_workPixels[y * GlobeSize + x], col);
        }

        private void DrawLine(float x0, float y0, float x1, float y1, Color32 color, int thickness)
        {
            float dx = x1 - x0;
            float dy = y1 - y0;
            int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy))));
            if (steps > 512) steps = 512;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                int px = Mathf.RoundToInt(x0 + dx * t);
                int py = Mathf.RoundToInt(y0 + dy * t);
                for (int oy = -thickness; oy <= thickness; oy++)
                {
                    for (int ox = -thickness; ox <= thickness; ox++)
                    {
                        SetPixelInsideGlobe(px + ox, py + oy, color);
                    }
                }
            }
        }

        private void DrawDisc(float cx, float cy, float radius, Color32 fill, Color32 border)
        {
            int minX = Mathf.FloorToInt(cx - radius - 1f);
            int maxX = Mathf.CeilToInt(cx + radius + 1f);
            int minY = Mathf.FloorToInt(cy - radius - 1f);
            int maxY = Mathf.CeilToInt(cy + radius + 1f);
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    if (d <= radius - 0.8f) SetPixelInsideGlobe(x, y, fill);
                    else if (d <= radius + 0.6f) SetPixelInsideGlobe(x, y, border);
                }
            }
        }

        private void DrawCircleOutline(float cx, float cy, float radius, Color32 color)
        {
            int minX = Mathf.FloorToInt(cx - radius - 1.5f);
            int maxX = Mathf.CeilToInt(cx + radius + 1.5f);
            int minY = Mathf.FloorToInt(cy - radius - 1.5f);
            int maxY = Mathf.CeilToInt(cy + radius + 1.5f);
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    if (Mathf.Abs(d - radius) <= 0.9f) SetPixelInsideGlobe(x, y, color);
                }
            }
        }

        private void DrawDiamond(float cx, float cy, int radius, Color32 fill, Color32 border)
        {
            int icx = Mathf.RoundToInt(cx);
            int icy = Mathf.RoundToInt(cy);
            for (int oy = -radius - 1; oy <= radius + 1; oy++)
            {
                for (int ox = -radius - 1; ox <= radius + 1; ox++)
                {
                    int manhattan = Mathf.Abs(ox) + Mathf.Abs(oy);
                    if (manhattan < radius) SetPixelInsideGlobe(icx + ox, icy + oy, fill);
                    else if (manhattan == radius) SetPixelInsideGlobe(icx + ox, icy + oy, border);
                }
            }
        }

        private void DrawSquare(float cx, float cy, int half, Color32 fill, Color32 border)
        {
            int icx = Mathf.RoundToInt(cx);
            int icy = Mathf.RoundToInt(cy);
            for (int oy = -half; oy <= half; oy++)
            {
                for (int ox = -half; ox <= half; ox++)
                {
                    bool edge = Mathf.Abs(ox) == half || Mathf.Abs(oy) == half;
                    SetPixelInsideGlobe(icx + ox, icy + oy, edge ? border : fill);
                }
            }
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
