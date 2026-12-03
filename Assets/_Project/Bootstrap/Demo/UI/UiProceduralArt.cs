using System;
using System.Collections.Generic;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using UnityEngine;
using UnityEngine.UIElements;

namespace Cosmimera.Bootstrap.Demo.UI
{
    internal enum UiIconKind
    {
        Folder = 0,
        FolderOpen = 1,
        Star = 2,
        Lock = 3,
        Check = 4,
        Portal = 5,
        Build = 6,
        Box = 7,
        Book = 8,
        Compass = 9,
        Gear = 10,
        Worker = 11,
    }

    /// <summary>
    /// Generates and caches high-fidelity SDF anti-aliased procedural textures, 9-slice frames,
    /// bar sheen overlays, element medallions, vessel silhouettes, icons, and shaded planet globes.
    /// </summary>
    internal static class UiProceduralArt
    {
        private static Texture2D _washiTile;
        private static Texture2D _inkGradient;
        private static Texture2D _goldFrame;
        private static Texture2D _washiFrame;
        private static Texture2D _dropShadowFrame;
        private static Texture2D _barSheen;
        private static Texture2D _worldBarTrack;
        private static readonly Dictionary<Element, Texture2D> _elementBadges = new Dictionary<Element, Texture2D>();
        private static readonly Dictionary<VesselKind, Texture2D> _vesselIcons = new Dictionary<VesselKind, Texture2D>();
        private static readonly Dictionary<UiIconKind, Texture2D> _uiIcons = new Dictionary<UiIconKind, Texture2D>();
        private static readonly Dictionary<(string planetTypeId, Element elem), Texture2D> _planetGlobes =
            new Dictionary<(string, Element), Texture2D>();

        internal static Color ElementAccentColor(Element element) => element switch
        {
            Element.Metal => new Color(0.76f, 0.78f, 0.84f, 1f),
            Element.Wood => new Color(0.32f, 0.72f, 0.42f, 1f),
            Element.Water => new Color(0.28f, 0.64f, 0.92f, 1f),
            Element.Fire => new Color(0.92f, 0.36f, 0.24f, 1f),
            Element.Earth => new Color(0.74f, 0.56f, 0.32f, 1f),
            Element.Ice => new Color(0.56f, 0.86f, 0.96f, 1f),
            Element.Wind => new Color(0.42f, 0.84f, 0.70f, 1f),
            Element.Thunder => new Color(0.94f, 0.80f, 0.26f, 1f),
            Element.Light => new Color(0.98f, 0.92f, 0.62f, 1f),
            Element.Shadow => new Color(0.58f, 0.40f, 0.84f, 1f),
            _ => new Color(0.78f, 0.66f, 0.40f, 1f),
        };

        internal static Texture2D WashiPaperTile()
        {
            if (_washiTile != null) return _washiTile;
            const int size = 128;
            var tex = NewTexture(size, size, FilterMode.Bilinear, TextureWrapMode.Repeat, "UiWashiTile");
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float py = (y / (float)size) * Mathf.PI * 2f;
                for (int x = 0; x < size; x++)
                {
                    float pxAng = (x / (float)size) * Mathf.PI * 2f;
                    uint h1 = Hash2((uint)(x & 127), (uint)(y & 127));
                    uint h2 = Hash2((uint)((x >> 2) & 31), (uint)((y >> 1) & 63));
                    float fiberWave = Mathf.Sin(py * 6f + Mathf.Cos(pxAng * 2f) * 1.4f) * 2.2f;
                    float fineNoise = ((int)(h1 % 9) - 4) * 0.8f;
                    float coarseNoise = ((int)(h2 % 7) - 3) * 0.9f;
                    bool goldFleck = (h1 & 1023u) == 17u;
                    int delta = Mathf.RoundToInt(fiberWave + fineNoise + coarseNoise);
                    byte r = ClampByte(243 + delta + (goldFleck ? 8 : 0));
                    byte g = ClampByte(237 + delta + (goldFleck ? 2 : 0));
                    byte b = ClampByte(224 + delta - (goldFleck ? 16 : 1));
                    px[y * size + x] = new Color32(r, g, b, 255);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            _washiTile = tex;
            return tex;
        }

        internal static Texture2D InkBannerGradient()
        {
            if (_inkGradient != null) return _inkGradient;
            const int w = 128;
            const int h = 16;
            var tex = NewTexture(w, h, FilterMode.Bilinear, TextureWrapMode.Clamp, "UiInkBannerGrad");
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                bool hairline = y == 0 || y == h - 1;
                for (int x = 0; x < w; x++)
                {
                    float u = x / (float)(w - 1);
                    float edge = Mathf.Pow(Mathf.Sin(u * Mathf.PI), 0.62f);
                    if (hairline)
                    {
                        float goldA = edge * 0.72f;
                        px[y * w + x] = new Color(0.84f, 0.71f, 0.44f, goldA);
                    }
                    else
                    {
                        float alpha = Mathf.Lerp(0.12f, 0.90f, edge);
                        px[y * w + x] = new Color(0.06f, 0.08f, 0.11f, alpha);
                    }
                }
            }
            tex.SetPixels32(px);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            _inkGradient = tex;
            return tex;
        }

        internal static Texture2D GoldFrameTexture()
        {
            if (_goldFrame != null) return _goldFrame;
            _goldFrame = BuildFrameTexture(
                fill: new Color(0.07f, 0.09f, 0.12f, 0.94f),
                outerBorder: new Color(0.80f, 0.67f, 0.41f, 0.94f),
                innerBorder: new Color(0.94f, 0.84f, 0.60f, 0.38f),
                cornerAccent: new Color(0.98f, 0.88f, 0.58f, 1f),
                name: "UiGoldFrame");
            return _goldFrame;
        }

        internal static Texture2D WashiFrameTexture()
        {
            if (_washiFrame != null) return _washiFrame;
            _washiFrame = BuildFrameTexture(
                fill: new Color(0.96f, 0.94f, 0.89f, 0.98f),
                outerBorder: new Color(0.62f, 0.50f, 0.30f, 1f),
                innerBorder: new Color(0.84f, 0.77f, 0.63f, 0.72f),
                cornerAccent: new Color(0.72f, 0.24f, 0.20f, 0.96f),
                name: "UiWashiFrame");
            return _washiFrame;
        }

        internal static Texture2D DropShadowFrame()
        {
            if (_dropShadowFrame != null) return _dropShadowFrame;
            const int size = 48;
            var tex = NewTexture(size, size, FilterMode.Bilinear, TextureWrapMode.Clamp, "UiDropShadowFrame");
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int edgeDist = Mathf.Min(Mathf.Min(x, size - 1 - x), Mathf.Min(y, size - 1 - y));
                    float t = Mathf.Clamp01(edgeDist / 15f);
                    float alpha = t * t * 0.55f;
                    tex.SetPixel(x, y, new Color(0.02f, 0.03f, 0.05f, alpha));
                }
            }
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            _dropShadowFrame = tex;
            return _dropShadowFrame;
        }

        internal static Texture2D BarSheenTexture()
        {
            if (_barSheen != null) return _barSheen;
            const int w = 32;
            const int h = 12;
            var tex = NewTexture(w, h, FilterMode.Bilinear, TextureWrapMode.Clamp, "UiBarSheen");
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                // Texture coordinates run bottom (0) to top (h - 1).
                float v = y / (float)(h - 1);
                Color col;
                if (v >= 0.55f)
                {
                    float t = Mathf.InverseLerp(0.55f, 1.0f, v);
                    col = new Color(1f, 1f, 1f, Mathf.Lerp(0.05f, 0.34f, t));
                }
                else if (v <= 0.30f)
                {
                    float t = Mathf.InverseLerp(0.30f, 0.0f, v);
                    col = new Color(0f, 0f, 0f, Mathf.Lerp(0.0f, 0.24f, t));
                }
                else
                {
                    col = Color.clear;
                }

                for (int x = 0; x < w; x++)
                {
                    px[y * w + x] = col;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            _barSheen = tex;
            return _barSheen;
        }

        internal static Texture2D WorldBarTrackTexture()
        {
            if (_worldBarTrack != null) return _worldBarTrack;
            const int w = 32;
            const int h = 12;
            var tex = NewTexture(w, h, FilterMode.Bilinear, TextureWrapMode.Clamp, "UiWorldBarTrack");
            Color border = new Color(0.78f, 0.65f, 0.40f, 0.92f);
            Color fill = new Color(0.06f, 0.08f, 0.11f, 0.88f);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    bool rim = x == 0 || x == w - 1 || y == 0 || y == h - 1;
                    tex.SetPixel(x, y, rim ? border : fill);
                }
            }
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            _worldBarTrack = tex;
            return _worldBarTrack;
        }

        internal static Texture2D ElementBadge(Element element)
        {
            if (_elementBadges.TryGetValue(element, out Texture2D cached) && cached != null)
            {
                return cached;
            }

            const int size = 48;
            var tex = NewTexture(size, size, FilterMode.Bilinear, TextureWrapMode.Clamp, "UiElem_" + element);
            Color baseCol = ElementAccentColor(element);
            Color rimLight = new Color(0.92f, 0.80f, 0.52f, 1f);
            Color rimDark = new Color(0.46f, 0.36f, 0.18f, 1f);
            Color innerDark = Color.Lerp(baseCol, new Color(0.08f, 0.10f, 0.14f, 1f), 0.46f);
            Color motifHi = Color.Lerp(baseCol, Color.white, 0.72f);

            float c = (size - 1) * 0.5f;
            float rOuter = size * 0.45f;
            float rInner = size * 0.36f;
            float aa = 1.15f / rInner;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - c;
                    float dy = y - c;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float outerMask = 1f - SmoothStep(rOuter - 1.0f, rOuter + 0.9f, dist);
                    if (outerMask <= 0.001f)
                    {
                        tex.SetPixel(x, y, Color.clear);
                        continue;
                    }

                    float rimFactor = SmoothStep(rInner - 0.8f, rInner + 0.8f, dist);
                    float light = Mathf.Clamp01(0.5f + (-dx * 0.5f + dy * 0.65f) / (rOuter * 1.4f));
                    Color rimCol = Color.Lerp(rimDark, rimLight, light);
                    Color discCol = Color.Lerp(innerDark, baseCol, light * 0.85f);

                    float nx = dx / rInner;
                    float ny = dy / rInner;
                    float motifSdf = ElementMotifSdf(element, nx, ny);
                    float motifMask = 1f - SmoothStep(-aa, aa, motifSdf);
                    discCol = Color.Lerp(discCol, motifHi, motifMask);

                    Color col = Color.Lerp(discCol, rimCol, rimFactor);
                    col.a = outerMask;
                    tex.SetPixel(x, y, col);
                }
            }

            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            _elementBadges[element] = tex;
            return tex;
        }

        internal static Texture2D VesselIcon(VesselKind vessel)
        {
            if (_vesselIcons.TryGetValue(vessel, out Texture2D cached) && cached != null)
            {
                return cached;
            }

            const int size = 40;
            var tex = NewTexture(size, size, FilterMode.Bilinear, TextureWrapMode.Clamp, "UiVessel_" + vessel);
            Color primary = vessel switch
            {
                VesselKind.TalismanCard => new Color(0.86f, 0.34f, 0.28f, 1f),
                VesselKind.GlassBead => new Color(0.40f, 0.82f, 0.94f, 1f),
                _ => new Color(0.82f, 0.58f, 0.96f, 1f),
            };
            Color border = new Color(0.96f, 0.90f, 0.72f, 1f);
            float c = (size - 1) * 0.5f;
            float aa = 1.6f / size;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - c) / c;
                    float ny = (y - c) / c;
                    Color outCol = Color.clear;

                    if (vessel == VesselKind.TalismanCard)
                    {
                        float box = SdBox(nx, ny, 0.46f, 0.80f);
                        float mask = 1f - SmoothStep(-aa, aa, box);
                        if (mask > 0.001f)
                        {
                            float inner = SdBox(nx, ny, 0.34f, 0.68f);
                            float seal = SdBox(nx, ny, 0.14f, 0.38f);
                            float rim = SmoothStep(-aa, aa, inner);
                            float sealMask = 1f - SmoothStep(-aa, aa, seal);
                            outCol = Color.Lerp(primary, new Color(1f, 0.94f, 0.76f, 1f), sealMask);
                            outCol = Color.Lerp(outCol, border, rim);
                            outCol.a = mask;
                        }
                    }
                    else if (vessel == VesselKind.GlassBead)
                    {
                        float d = Mathf.Sqrt(nx * nx + ny * ny) - 0.76f;
                        float mask = 1f - SmoothStep(-aa, aa, d);
                        if (mask > 0.001f)
                        {
                            float spec = Mathf.Exp(-((nx + 0.26f) * (nx + 0.26f) + (ny - 0.26f) * (ny - 0.26f)) * 12f);
                            float rim = SmoothStep(-0.14f - aa, -0.14f + aa, d);
                            outCol = Color.Lerp(primary, Color.white, spec * 0.88f);
                            outCol = Color.Lerp(outCol, border, rim);
                            outCol.a = mask;
                        }
                    }
                    else
                    {
                        float hex = Mathf.Max(Mathf.Abs(nx) * 1.05f, Mathf.Abs(nx) * 0.5f + Mathf.Abs(ny) * 0.866f) - 0.76f;
                        float mask = 1f - SmoothStep(-aa, aa, hex);
                        if (mask > 0.001f)
                        {
                            float rim = SmoothStep(-0.13f - aa, -0.13f + aa, hex);
                            float seam = Mathf.Min(
                                ny < 0.06f ? Mathf.Abs(nx) - 0.05f : 1f,
                                ny >= 0f ? Mathf.Abs(ny - Mathf.Abs(nx) * 0.5f) - 0.05f : 1f);
                            float seamMask = 1f - SmoothStep(-aa, aa, seam);
                            outCol = Color.Lerp(primary, border, Mathf.Max(rim, seamMask * 0.85f));
                            outCol.a = mask;
                        }
                    }

                    tex.SetPixel(x, y, outCol);
                }
            }

            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            _vesselIcons[vessel] = tex;
            return tex;
        }

        internal static Texture2D Icon(UiIconKind kind)
        {
            if (_uiIcons.TryGetValue(kind, out Texture2D cached) && cached != null)
            {
                return cached;
            }

            const int size = 40;
            var tex = NewTexture(size, size, FilterMode.Bilinear, TextureWrapMode.Clamp, "UiIcon_" + kind);
            Color gold = new Color(0.92f, 0.79f, 0.48f, 1f);
            Color ivory = new Color(0.96f, 0.94f, 0.89f, 1f);
            Color bronze = new Color(0.64f, 0.49f, 0.25f, 1f);
            Color teal = new Color(0.45f, 0.84f, 0.94f, 1f);
            Color crimson = new Color(0.86f, 0.34f, 0.28f, 1f);
            float c = (size - 1) * 0.5f;
            float aa = 1.6f / size;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - c) / c;
                    float ny = (y - c) / c;
                    Color outCol = Color.clear;

                    switch (kind)
                    {
                        case UiIconKind.Folder:
                        case UiIconKind.FolderOpen:
                        {
                            float tab = SdBox(nx + 0.44f, ny - 0.48f, 0.34f, 0.16f);
                            float body = SdBox(nx, ny + 0.10f, 0.78f, 0.50f);
                            float d = Mathf.Min(tab, body);
                            float mask = 1f - SmoothStep(-aa, aa, d);
                            if (mask > 0.001f)
                            {
                                float inner = Mathf.Min(tab + 0.08f, body + 0.08f);
                                float borderMask = SmoothStep(-aa, aa, inner);
                                bool flap = kind == UiIconKind.FolderOpen && ny < 0.08f && nx > -0.66f;
                                Color fill = flap ? new Color(0.98f, 0.88f, 0.60f, 1f) : gold;
                                outCol = Color.Lerp(fill, bronze, borderMask);
                                outCol.a = mask;
                            }
                            break;
                        }
                        case UiIconKind.Star:
                        {
                            float d1 = SdSegment(nx, ny, 0f, -0.76f, 0f, 0.76f) - 0.14f;
                            float d2 = SdSegment(nx, ny, -0.76f, 0f, 0.76f, 0f) - 0.14f;
                            float d3 = (Mathf.Abs(nx) + Mathf.Abs(ny)) * 0.707f - 0.38f;
                            float d = Mathf.Min(Mathf.Min(d1, d2), d3);
                            float mask = 1f - SmoothStep(-aa, aa, d);
                            if (mask > 0.001f)
                            {
                                outCol = Color.Lerp(gold, ivory, Mathf.Clamp01(0.4f - (Mathf.Abs(nx) + Mathf.Abs(ny)) * 0.3f));
                                outCol.a = mask;
                            }
                            break;
                        }
                        case UiIconKind.Lock:
                        {
                            float shackle = Mathf.Abs(Mathf.Sqrt(nx * nx + (ny - 0.28f) * (ny - 0.28f)) - 0.36f) - 0.10f;
                            if (ny < 0.22f) shackle = 1f;
                            float body = SdBox(nx, ny + 0.24f, 0.54f, 0.46f);
                            float d = Mathf.Min(shackle, body);
                            float mask = 1f - SmoothStep(-aa, aa, d);
                            if (mask > 0.001f)
                            {
                                float keyhole = SdBox(nx, ny + 0.24f, 0.10f, 0.18f);
                                float holeMask = 1f - SmoothStep(-aa, aa, keyhole);
                                outCol = Color.Lerp(gold, new Color(0.18f, 0.15f, 0.12f, 1f), holeMask);
                                outCol.a = mask;
                            }
                            break;
                        }
                        case UiIconKind.Check:
                        {
                            float s1 = SdSegment(nx, ny, -0.58f, -0.04f, -0.14f, -0.44f) - 0.12f;
                            float s2 = SdSegment(nx, ny, -0.14f, -0.44f, 0.62f, 0.44f) - 0.12f;
                            float d = Mathf.Min(s1, s2);
                            float mask = 1f - SmoothStep(-aa, aa, d);
                            if (mask > 0.001f)
                            {
                                outCol = ivory;
                                outCol.a = mask;
                            }
                            break;
                        }
                        case UiIconKind.Portal:
                        {
                            float r = Mathf.Sqrt(nx * nx + ny * ny);
                            float ring = Mathf.Abs(r - 0.66f) - 0.14f;
                            float core = r - 0.28f;
                            float ringMask = 1f - SmoothStep(-aa, aa, ring);
                            float coreMask = 1f - SmoothStep(-aa, aa, core);
                            float mask = Mathf.Max(ringMask, coreMask);
                            if (mask > 0.001f)
                            {
                                outCol = Color.Lerp(teal, ivory, coreMask);
                                outCol.a = mask;
                            }
                            break;
                        }
                        case UiIconKind.Build:
                        {
                            float roof = Mathf.Max(ny - 0.72f, Mathf.Max(-ny + 0.06f, Mathf.Abs(nx) - (0.84f - ny) * 1.12f));
                            float wall = SdBox(nx, ny + 0.30f, 0.52f, 0.40f);
                            float roofMask = 1f - SmoothStep(-aa, aa, roof);
                            float wallMask = 1f - SmoothStep(-aa, aa, wall);
                            float mask = Mathf.Max(roofMask, wallMask);
                            if (mask > 0.001f)
                            {
                                outCol = Color.Lerp(ivory, gold, roofMask);
                                outCol.a = mask;
                            }
                            break;
                        }
                        case UiIconKind.Box:
                        {
                            float box = SdBox(nx, ny, 0.70f, 0.62f);
                            float mask = 1f - SmoothStep(-aa, aa, box);
                            if (mask > 0.001f)
                            {
                                float rim = SmoothStep(-aa, aa, SdBox(nx, ny, 0.56f, 0.48f));
                                float latch = 1f - SmoothStep(-aa, aa, SdBox(nx, ny - 0.10f, 0.56f, 0.08f));
                                outCol = Color.Lerp(new Color(0.32f, 0.42f, 0.56f, 1f), gold, Mathf.Max(rim, latch));
                                outCol.a = mask;
                            }
                            break;
                        }
                        case UiIconKind.Book:
                        {
                            float cover = SdBox(nx, ny, 0.64f, 0.72f);
                            float mask = 1f - SmoothStep(-aa, aa, cover);
                            if (mask > 0.001f)
                            {
                                bool spine = nx <= -0.36f;
                                float l1 = 1f - SmoothStep(-aa, aa, SdBox(nx - 0.12f, ny - 0.22f, 0.30f, 0.06f));
                                float l2 = 1f - SmoothStep(-aa, aa, SdBox(nx - 0.12f, ny + 0.08f, 0.30f, 0.06f));
                                outCol = spine ? bronze : Color.Lerp(gold, ivory, Mathf.Max(l1, l2));
                                outCol.a = mask;
                            }
                            break;
                        }
                        case UiIconKind.Compass:
                        {
                            float r = Mathf.Sqrt(nx * nx + ny * ny);
                            float ring = Mathf.Abs(r - 0.72f) - 0.08f;
                            float needle = Mathf.Abs(nx) * 2.4f + Mathf.Abs(ny) - 0.72f;
                            float ringMask = 1f - SmoothStep(-aa, aa, ring);
                            float needleMask = 1f - SmoothStep(-aa, aa, needle);
                            float mask = Mathf.Max(ringMask, needleMask);
                            if (mask > 0.001f)
                            {
                                Color nCol = ny > 0f ? crimson : ivory;
                                outCol = Color.Lerp(gold, nCol, needleMask);
                                outCol.a = mask;
                            }
                            break;
                        }
                        case UiIconKind.Gear:
                        {
                            float r = Mathf.Sqrt(nx * nx + ny * ny);
                            float a = Mathf.Atan2(ny, nx);
                            float outerR = 0.62f + 0.15f * Mathf.Cos(a * 6f);
                            float d = Mathf.Max(r - outerR, 0.24f - r);
                            float mask = 1f - SmoothStep(-aa, aa, d);
                            if (mask > 0.001f)
                            {
                                outCol = ivory;
                                outCol.a = mask;
                            }
                            break;
                        }
                        case UiIconKind.Worker:
                        {
                            float head = Mathf.Sqrt(nx * nx + (ny - 0.36f) * (ny - 0.36f)) - 0.27f;
                            float body = Mathf.Max(ny - 0.04f, Mathf.Max(-ny - 0.70f, Mathf.Abs(nx) - 0.50f));
                            float d = Mathf.Min(head, body);
                            float mask = 1f - SmoothStep(-aa, aa, d);
                            if (mask > 0.001f)
                            {
                                outCol = gold;
                                outCol.a = mask;
                            }
                            break;
                        }
                    }

                    tex.SetPixel(x, y, outCol);
                }
            }

            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            _uiIcons[kind] = tex;
            return tex;
        }

        internal static Texture2D PlanetGlobe(string planetTypeId, Element mainElement)
        {
            string keyId = planetTypeId ?? string.Empty;
            var key = (keyId, mainElement);
            if (_planetGlobes.TryGetValue(key, out Texture2D cached) && cached != null)
            {
                return cached;
            }

            const int size = 64;
            var tex = NewTexture(size, size, FilterMode.Bilinear, TextureWrapMode.Clamp, "UiGlobe_" + keyId + "_" + mainElement);
            ResolvePlanetColors(keyId, mainElement, out Color seaOrBase, out Color landOrAccent, out Color atmoRim, out float gloss);

            Vector3 lightDir = new Vector3(-0.45f, 0.55f, 0.70f).normalized;
            Vector3 viewDir = new Vector3(0f, 0f, 1f);
            float c = (size - 1) * 0.5f;
            float rad = size * 0.42f;
            uint seed = (uint)keyId.GetHashCode() ^ ((uint)mainElement * 2654435761u);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - c) / rad;
                    float dy = (y - c) / rad;
                    float r2 = dx * dx + dy * dy;
                    float r = Mathf.Sqrt(r2);
                    float sphereMask = 1f - SmoothStep(0.95f, 1.04f, r);
                    if (sphereMask <= 0.001f)
                    {
                        float halo = Mathf.Exp(-Mathf.Max(0f, r - 0.96f) * 8f) * 0.35f;
                        tex.SetPixel(x, y, halo > 0.01f ? new Color(atmoRim.r, atmoRim.g, atmoRim.b, halo) : Color.clear);
                        continue;
                    }

                    float nz = Mathf.Sqrt(Mathf.Max(0.0001f, 1f - r2));
                    Vector3 normal = new Vector3(dx, dy, nz).normalized;

                    // Deterministic procedural surface pattern (continents + latitude bands).
                    float lon = Mathf.Atan2(normal.x, normal.z);
                    float lat = Mathf.Asin(Mathf.Clamp(normal.y, -1f, 1f));
                    float band = Mathf.Sin(lat * 6f + (seed & 7u) * 0.5f) * 0.35f;
                    float terrain = ValueNoise2D(lon * 2.2f + (seed & 15u), lat * 2.6f, seed) + band * 0.35f;
                    float landMask = SmoothStep(0.46f, 0.58f, terrain);
                    Color albedo = Color.Lerp(seaOrBase, landOrAccent, landMask);

                    float ndotl = Mathf.Clamp01(Vector3.Dot(normal, lightDir));
                    float celLight = Mathf.Lerp(0.24f, 1.0f, SmoothStep(0.05f, 0.65f, ndotl));
                    Color lit = albedo * celLight;

                    // Specular highlight on wet/icy worlds.
                    if (gloss > 0.01f)
                    {
                        Vector3 halfVec = (lightDir + viewDir).normalized;
                        float spec = Mathf.Pow(Mathf.Clamp01(Vector3.Dot(normal, halfVec)), 24f) * gloss * (1f - landMask * 0.65f);
                        lit += Color.white * spec;
                    }

                    // Fresnel atmosphere rim.
                    float fresnel = Mathf.Pow(1f - Mathf.Clamp01(normal.z), 2.4f);
                    lit = Color.Lerp(lit, atmoRim, fresnel * 0.72f);
                    lit.a = sphereMask;
                    tex.SetPixel(x, y, lit);
                }
            }

            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            _planetGlobes[key] = tex;
            return tex;
        }

        internal static void ApplyWashiSurface(VisualElement el)
        {
            if (el == null) return;
            el.style.backgroundImage = new StyleBackground(WashiPaperTile());
            el.style.unityBackgroundImageTintColor = Color.white;
        }

        internal static void ApplySoftBannerSurface(VisualElement el)
        {
            if (el == null) return;
            el.style.backgroundImage = new StyleBackground(InkBannerGradient());
            el.style.backgroundColor = new StyleColor(Color.clear);
        }

        internal static void ApplyNineSliceFrame(VisualElement el, bool washi)
        {
            if (el == null) return;
            el.style.backgroundImage = new StyleBackground(washi ? WashiFrameTexture() : GoldFrameTexture());
            el.style.unitySliceLeft = 14;
            el.style.unitySliceRight = 14;
            el.style.unitySliceTop = 14;
            el.style.unitySliceBottom = 14;
        }

        internal static void ApplyDropShadow(VisualElement el)
        {
            if (el == null) return;
            el.style.backgroundImage = new StyleBackground(DropShadowFrame());
            el.style.unitySliceLeft = 16;
            el.style.unitySliceRight = 16;
            el.style.unitySliceTop = 16;
            el.style.unitySliceBottom = 16;
        }

        internal static void ApplyBarSheen(VisualElement fillEl)
        {
            if (fillEl == null) return;
            fillEl.style.backgroundImage = new StyleBackground(BarSheenTexture());
        }

        internal static Image CreateIcon(Texture2D texture, float size = 18f)
        {
            var img = new Image
            {
                image = texture,
                scaleMode = ScaleMode.ScaleToFit,
                pickingMode = PickingMode.Ignore,
            };
            img.AddToClassList("ui-icon");
            img.style.width = size;
            img.style.height = size;
            return img;
        }

        private static Texture2D BuildFrameTexture(Color fill, Color outerBorder, Color innerBorder, Color cornerAccent, string name)
        {
            const int size = 48;
            var tex = NewTexture(size, size, FilterMode.Bilinear, TextureWrapMode.Clamp, name);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int edgeDist = Mathf.Min(Mathf.Min(x, size - 1 - x), Mathf.Min(y, size - 1 - y));
                    int cornerManh = Mathf.Min(x, size - 1 - x) + Mathf.Min(y, size - 1 - y);
                    bool isCornerDiamond = edgeDist >= 2 && cornerManh <= 10 && cornerManh >= 7;
                    Color col = fill;
                    if (edgeDist == 0) col = new Color(outerBorder.r, outerBorder.g, outerBorder.b, outerBorder.a * 0.72f);
                    else if (edgeDist == 1) col = outerBorder;
                    else if (isCornerDiamond) col = cornerAccent;
                    else if (edgeDist == 4) col = innerBorder;
                    tex.SetPixel(x, y, col);
                }
            }
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return tex;
        }

        private static float ElementMotifSdf(Element element, float nx, float ny) => element switch
        {
            Element.Metal => Mathf.Abs((Mathf.Abs(nx) + Mathf.Abs(ny)) - 0.46f) - 0.11f,
            Element.Wood => Mathf.Min(SdBox(nx, ny + 0.14f, 0.10f, 0.36f), (Mathf.Abs(nx) + Mathf.Abs(ny - 0.22f)) - 0.42f),
            Element.Water => Mathf.Max(ny - 0.52f, Mathf.Sqrt(nx * nx + (ny + 0.12f) * (ny + 0.12f)) - (0.36f - ny * 0.34f)),
            Element.Fire => Mathf.Max(Mathf.Abs(nx) - 0.42f * (1f - (ny + 0.46f) * 0.68f), Mathf.Max(-ny - 0.48f, ny - 0.56f)),
            Element.Earth => Mathf.Max(SdBox(nx, ny, 0.48f, 0.38f), -SdBox(nx, ny, 0.20f, 0.16f)),
            Element.Ice => Mathf.Min(
                Mathf.Min(SdSegment(nx, ny, 0f, -0.56f, 0f, 0.56f), SdSegment(nx, ny, -0.56f, 0f, 0.56f, 0f)),
                Mathf.Min(SdSegment(nx, ny, -0.40f, -0.40f, 0.40f, 0.40f), SdSegment(nx, ny, -0.40f, 0.40f, 0.40f, -0.40f))) - 0.08f,
            Element.Wind => Mathf.Min(SdSegment(nx, ny, -0.48f, 0.18f, 0.48f, 0.18f), SdSegment(nx, ny, -0.38f, -0.20f, 0.44f, -0.20f)) - 0.09f,
            Element.Thunder => Mathf.Min(
                SdSegment(nx, ny, 0.16f, 0.54f, -0.18f, 0.02f),
                Mathf.Min(SdSegment(nx, ny, -0.18f, 0.02f, 0.20f, 0.02f), SdSegment(nx, ny, 0.20f, 0.02f, -0.16f, -0.54f))) - 0.10f,
            Element.Light => Mathf.Min(SdSegment(nx, ny, 0f, -0.60f, 0f, 0.60f), SdSegment(nx, ny, -0.60f, 0f, 0.60f, 0f)) - 0.11f,
            Element.Shadow => Mathf.Max(Mathf.Sqrt(nx * nx + ny * ny) - 0.50f, -(Mathf.Sqrt((nx - 0.24f) * (nx - 0.24f) + (ny - 0.12f) * (ny - 0.12f)) - 0.38f)),
            _ => 1f,
        };

        private static void ResolvePlanetColors(
            string planetTypeId,
            Element fallbackElement,
            out Color baseCol,
            out Color accentCol,
            out Color atmoRim,
            out float gloss)
        {
            gloss = 0.28f;
            switch (planetTypeId)
            {
                case "verdant_planet":
                    baseCol = new Color(0.16f, 0.44f, 0.72f, 1f);
                    accentCol = new Color(0.28f, 0.68f, 0.34f, 1f);
                    atmoRim = new Color(0.56f, 0.86f, 0.96f, 1f);
                    gloss = 0.42f;
                    break;
                case "lava_planet":
                    baseCol = new Color(0.24f, 0.15f, 0.14f, 1f);
                    accentCol = new Color(0.94f, 0.36f, 0.14f, 1f);
                    atmoRim = new Color(1.0f, 0.54f, 0.24f, 1f);
                    gloss = 0.14f;
                    break;
                case "ice_crystal_planet":
                    baseCol = new Color(0.46f, 0.74f, 0.90f, 1f);
                    accentCol = new Color(0.88f, 0.96f, 1.0f, 1f);
                    atmoRim = new Color(0.72f, 0.94f, 1.0f, 1f);
                    gloss = 0.62f;
                    break;
                case "storm_planet":
                    baseCol = new Color(0.22f, 0.32f, 0.46f, 1f);
                    accentCol = new Color(0.44f, 0.76f, 0.68f, 1f);
                    atmoRim = new Color(0.64f, 0.90f, 0.94f, 1f);
                    gloss = 0.36f;
                    break;
                case "mineral_planet":
                    baseCol = new Color(0.44f, 0.36f, 0.26f, 1f);
                    accentCol = new Color(0.82f, 0.64f, 0.34f, 1f);
                    atmoRim = new Color(0.92f, 0.80f, 0.54f, 1f);
                    gloss = 0.20f;
                    break;
                case "twilight_planet":
                    baseCol = new Color(0.24f, 0.18f, 0.38f, 1f);
                    accentCol = new Color(0.66f, 0.40f, 0.78f, 1f);
                    atmoRim = new Color(0.86f, 0.64f, 0.96f, 1f);
                    gloss = 0.24f;
                    break;
                case "ocean_planet":
                    baseCol = new Color(0.12f, 0.40f, 0.76f, 1f);
                    accentCol = new Color(0.28f, 0.74f, 0.66f, 1f);
                    atmoRim = new Color(0.48f, 0.88f, 1.0f, 1f);
                    gloss = 0.72f;
                    break;
                case "gale_planet":
                    baseCol = new Color(0.66f, 0.54f, 0.36f, 1f);
                    accentCol = new Color(0.46f, 0.76f, 0.64f, 1f);
                    atmoRim = new Color(0.76f, 0.92f, 0.84f, 1f);
                    gloss = 0.16f;
                    break;
                case "radiant_planet":
                    baseCol = new Color(0.82f, 0.62f, 0.26f, 1f);
                    accentCol = new Color(0.98f, 0.90f, 0.56f, 1f);
                    atmoRim = new Color(1.0f, 0.96f, 0.74f, 1f);
                    gloss = 0.46f;
                    break;
                case "metropolis_planet":
                    baseCol = new Color(0.24f, 0.28f, 0.34f, 1f);
                    accentCol = new Color(0.62f, 0.70f, 0.80f, 1f);
                    atmoRim = new Color(0.64f, 0.84f, 0.98f, 1f);
                    gloss = 0.54f;
                    break;
                default:
                {
                    Color accent = ElementAccentColor(fallbackElement);
                    baseCol = Color.Lerp(accent, new Color(0.12f, 0.16f, 0.24f, 1f), 0.52f);
                    accentCol = accent;
                    atmoRim = Color.Lerp(accent, Color.white, 0.42f);
                    break;
                }
            }
        }

        private static float ValueNoise2D(float x, float y, uint seed)
        {
            int ix = Mathf.FloorToInt(x);
            int iy = Mathf.FloorToInt(y);
            float fx = x - ix;
            float fy = y - iy;
            float ux = fx * fx * (3f - 2f * fx);
            float uy = fy * fy * (3f - 2f * fy);
            float n00 = (Hash2((uint)ix ^ seed, (uint)iy) & 255u) / 255f;
            float n10 = (Hash2((uint)(ix + 1) ^ seed, (uint)iy) & 255u) / 255f;
            float n01 = (Hash2((uint)ix ^ seed, (uint)(iy + 1)) & 255u) / 255f;
            float n11 = (Hash2((uint)(ix + 1) ^ seed, (uint)(iy + 1)) & 255u) / 255f;
            return Mathf.Lerp(Mathf.Lerp(n00, n10, ux), Mathf.Lerp(n01, n11, ux), uy);
        }

        private static float SdBox(float x, float y, float bx, float by)
        {
            float dx = Mathf.Abs(x) - bx;
            float dy = Mathf.Abs(y) - by;
            return Mathf.Sqrt(Mathf.Max(dx, 0f) * Mathf.Max(dx, 0f) + Mathf.Max(dy, 0f) * Mathf.Max(dy, 0f)) +
                   Mathf.Min(Mathf.Max(dx, dy), 0f);
        }

        private static float SdSegment(float px, float py, float ax, float ay, float bx, float by)
        {
            float pax = px - ax;
            float pay = py - ay;
            float bax = bx - ax;
            float bay = by - ay;
            float denom = bax * bax + bay * bay;
            float h = denom > 1e-6f ? Mathf.Clamp01((pax * bax + pay * bay) / denom) : 0f;
            float dx = pax - bax * h;
            float dy = pay - bay * h;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / Mathf.Max(1e-5f, edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static Texture2D NewTexture(int width, int height, FilterMode filter, TextureWrapMode wrap, string name)
        {
            return new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false)
            {
                name = name,
                filterMode = filter,
                wrapMode = wrap,
                hideFlags = HideFlags.HideAndDontSave,
            };
        }

        private static uint Hash2(uint x, uint y)
        {
            uint h = x * 374761393u + y * 668265263u;
            h = (h ^ (h >> 13)) * 1274126177u;
            return h ^ (h >> 16);
        }

        private static byte ClampByte(int v) => (byte)(v < 0 ? 0 : (v > 255 ? 255 : v));
    }
}
