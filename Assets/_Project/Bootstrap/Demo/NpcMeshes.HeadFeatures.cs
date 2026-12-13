using Cosmimera.Core.Random;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public static partial class NpcMeshes
    {
        // Finch cone, raptor hook, heron spear, broad bill: the four beak shapes that read at a distance.
        private static void Beak(Fig b, float3 muzzle, float hr, Color tone, uint style)
        {
            float3 root = muzzle + new float3(0f, 0.1f * hr, 0.1f * hr);
            Color tip = Shade(tone, 0.82f);
            switch (style)
            {
                case 1:
                {
                    float3 mid = muzzle + new float3(0f, 0.02f * hr, 0.7f * hr);
                    b.Tube(root, mid, 0.3f * hr, 0.14f * hr, tone, tone, 5);
                    b.Tube(mid, mid + new float3(0f, -0.3f * hr, 0.12f * hr), 0.14f * hr, 0.02f, tone, tip, 5);
                    break;
                }
                case 2:
                    b.Tube(root, muzzle + new float3(0f, -0.15f * hr, 1.4f * hr), 0.22f * hr, 0.015f, tone, tip, 5);
                    break;
                case 3:
                    b.Ball(muzzle + new float3(0f, -0.06f * hr, 0.6f * hr), new float3(0.32f, 0.1f, 0.55f) * hr, tone, 7, 4);
                    break;
                default:
                    b.Tube(root, muzzle + new float3(0f, -0.1f * hr, 0.95f * hr), 0.3f * hr, 0.02f, tone, tip, 5);
                    break;
            }
        }

        // Three upright feathers, a fan, one long plume, a swept-back tuft, or a smooth crown.
        // PA-16-03: Upgraded zero-thickness double-sided Panel triangles to solid 3-sided PrismFin pyramids so
        // ToonOutlined inverted-hull outlines never z-fight or flicker on crest edges.
        private static void Crest(Fig b, float3 c, float hr, Color tone, uint style)
        {
            float finThick = 0.045f * hr;
            switch (style)
            {
                case 1:
                    for (int i = -2; i <= 2; i++)
                    {
                        float3 root = c + new float3(i * 0.12f * hr, 0.9f * hr, -0.1f * hr);
                        b.PrismFin(root + new float3(0f, 0f, 0.15f * hr), root + new float3(0f, 0f, -0.15f * hr),
                            root + new float3(i * 0.25f * hr, 0.75f * hr, -0.3f * hr), finThick, Shade(tone, 1f - 0.06f * math.abs(i)));
                    }

                    break;
                case 2:
                {
                    float3 root = c + new float3(0f, 0.9f * hr, 0.1f * hr);
                    b.PrismFin(root + new float3(0f, 0f, 0.1f * hr), root + new float3(0f, 0f, -0.15f * hr),
                        root + new float3(0f, 0.8f * hr, -0.9f * hr), finThick * 1.15f, tone);
                    b.PrismFin(root + new float3(0f, 0.4f * hr, -0.45f * hr), root + new float3(0f, 0.3f * hr, -0.5f * hr),
                        root + new float3(0f, 0.2f * hr, -1.4f * hr), finThick * 0.95f, Shade(tone, 0.85f));
                    break;
                }
                case 3:
                    for (int i = 0; i < 4; i++)
                    {
                        float3 root = c + new float3(0f, (0.85f - 0.12f * i) * hr, (0.1f - 0.3f * i) * hr);
                        b.PrismFin(root + new float3(-0.2f * hr, 0f, 0f), root + new float3(0.2f * hr, 0f, 0f),
                            root + new float3(0f, 0.15f * hr, -0.6f * hr), finThick, Shade(tone, 1f - 0.07f * i));
                    }

                    break;
                case 4:
                    break;
                default:
                    for (int i = 0; i < 3; i++)
                    {
                        float3 root = c + new float3(0f, 0.9f * hr, (0.2f - 0.35f * i) * hr);
                        b.PrismFin(root + new float3(0f, 0f, 0.2f * hr), root + new float3(0f, 0f, -0.2f * hr),
                            root + new float3(0f, (0.7f - 0.1f * i) * hr, -(0.4f + 0.2f * i) * hr), finThick * 1.1f, Shade(tone, 1f - 0.08f * i));
                    }

                    break;
            }
        }

        // 0 swept back, 1 ram curl, 2 straight up and forward, 3 two pairs; demons add 4 curved out-up (their original),
        // 5–8 repeat 0–3 so every demon style has equal odds. Size scales length, not thickness at the root.
        private static void Horns(Fig b, float3 c, float hr, Color root, Color tip, uint style, float size)
        {
            uint shape = style >= 5 ? style - 5 : style;
            for (int s = -1; s <= 1; s += 2)
            {
                switch (shape)
                {
                    case 1:
                    {
                        // Ram: out, back, down and forward again around the ear.
                        float3 a = c + new float3(s * 0.55f, 0.6f, -0.1f) * hr;
                        float3 p = a + new float3(s * 0.35f, 0.25f, -0.35f) * hr * size;
                        float3 q = p + new float3(s * 0.25f, -0.45f, -0.05f) * hr * size;
                        float3 e = q + new float3(-s * 0.05f, -0.2f, 0.35f) * hr * size;
                        // Two curves meeting at the outermost point keep the spiral round instead of three bent pipes.
                        b.Lock(a, p, q, c, 0.24f * hr, 0.24f * hr, root, Color.Lerp(root, tip, 0.5f), 5, 7, 0.62f);
                        b.Lock(q, q + (q - p) * 0.35f, e, c, 0.16f * hr, 0.16f * hr, Color.Lerp(root, tip, 0.5f), tip, 4, 7);
                        break;
                    }
                    case 2:
                    {
                        float3 a = c + new float3(s * 0.4f, 0.75f, 0.2f) * hr;
                        float3 e = a + new float3(s * 0.1f, 0.85f, 0.3f) * hr * size;
                        b.Lock(a, (a + e) * 0.5f + new float3(s * 0.08f, 0f, -0.1f) * hr, e, c, 0.24f * hr, 0.24f * hr, root, tip, 5, 7);
                        break;
                    }
                    case 3:
                        for (int k = 0; k < 2; k++)
                        {
                            float3 a = c + new float3(s * (0.35f + 0.25f * k), 0.75f - 0.15f * k, 0.05f - 0.3f * k) * hr;
                            float3 e = a + new float3(s * 0.15f, 0.55f - 0.15f * k, -0.25f) * hr * size;
                            b.Lock(a, (a + e) * 0.5f + new float3(0f, 0.05f, 0.08f) * hr, e, c, (0.17f - 0.035f * k) * hr, (0.17f - 0.035f * k) * hr, root, tip, 4, 6);
                        }

                        break;
                    case 4:
                    {
                        float3 a = c + new float3(s * 0.55f, 0.65f, 0.2f) * hr;
                        float3 mid = a + new float3(s * 0.45f, 0.35f, 0f) * hr * size;
                        b.Lock(a, mid, mid + new float3(-s * 0.1f, 0.6f, 0.15f) * hr * size, c, 0.25f * hr, 0.25f * hr, root, tip, 6, 7);
                        break;
                    }
                    default:
                    {
                        float3 a = c + new float3(s * 0.5f, 0.7f, -0.2f) * hr;
                        float3 mid = a + new float3(s * 0.2f, 0.5f, -0.5f) * hr * size;
                        b.Lock(a, mid, mid + new float3(s * 0.05f, 0.5f, -0.25f) * hr * size, c, 0.21f * hr, 0.21f * hr, root, tip, 6, 7);
                        break;
                    }
                }
            }
        }

        // 0 full, 1 close-trimmed, 2 goatee, 3 forked, 4 braided, 5 moustache.
        // A smooth loft read as a bib strapped to the chin. The mass stays, and on it hang clumps of three tones at
        // uneven lengths (a ragged hem), sideburns tie it to the temples, and the moustache sweeps out from the
        // philtrum in two locks, a quarter of them curled up at the ends.
        private static void Beard(Fig b, float3 c, float hr, in Look look, in HeadShape hs, ulong seed)
        {
            Color hair = look.Hair, deep = Shade(look.Hair, 0.86f), lit = Retint(look.Hair, 0f, 0.92f, 0.07f);
            Color[] tones = { hair, deep, lit };
            // Its own stream: how the clumps fall must not move any other draw of the same seed.
            var bv = new Pcg32(Salt ^ seed, 0x42454152ul);
            float len = look.BeardLength;
            int style = look.BeardStyle;
            // Every style wears one: with the mass starting below the lips, the moustache is what closes a full beard
            // over the mouth without hiding it.
            {
                bool curl = bv.NextUInt(4) == 0;
                float y0 = -0.30f, y1 = -0.36f, y2 = curl ? -0.30f : -0.52f;
                float x2 = curl ? 0.42f : 0.34f;
                for (int s = -1; s <= 1; s += 2)
                {
                    float3 from = c + new float3(s * 0.03f, y0, hs.Front(0.03f, y0) + 0.045f) * hr;
                    float3 mid = c + new float3(s * 0.22f, y1, hs.Front(0.22f, y1) + 0.050f) * hr;
                    float3 end = c + new float3(s * x2, y2, hs.Front(x2, y2) + 0.030f) * hr;
                    b.Lock(from, mid, end, c, 0.1f * hr, 0.05f * hr, hair, deep, 5, 6, 0.3f);
                }
            }

            if (style == 0 || style == 1 || style == 3 || style == 4)
            {
                // Sideburns follow the temple and jaw width so they stay flush on both narrow and broad faces.
                float wTop = math.max(0.76f, hs.Width(0.05f) * 0.94f);
                float wJaw = math.max(0.64f, hs.Width(-0.35f) * 0.94f);
                float zTop = math.min(0.22f, hs.Shift(0.05f) + 0.14f);
                float zJaw = math.min(0.46f, hs.Shift(-0.35f) + 0.24f);
                for (int s = -1; s <= 1; s += 2)
                {
                    float3 top = c + new float3(s * wTop, 0.05f, zTop) * hr;
                    float3 jaw = c + new float3(s * wJaw, -0.35f, zJaw) * hr;
                    b.Lock(top, (top + jaw) * 0.5f + new float3(s * 0.04f, 0f, 0f) * hr, jaw, c, 0.16f * hr, 0.06f * hr, deep, hair, 4, 6, 0.8f);
                }
            }

            switch (style)
            {
                case 1:
                    b.Loft(new[]
                    {
                        new Ring(c + new float3(0f, -0.48f * hr, 0.42f * hr), 0.72f * hr, 0.54f * hr, hair),
                        new Ring(c + new float3(0f, -0.74f * hr, 0.5f * hr), 0.62f * hr, 0.5f * hr, deep),
                        new Ring(c + new float3(0f, -0.98f * hr, 0.58f * hr), 0.28f * hr, 0.25f * hr, deep),
                    }, 10, false, true);
                    // A few short tufts under the chin break the trimmed outline.
                    Fringe(b, c + new float3(0f, -0.82f, 0.56f) * hr, 0.45f * hr, 0.38f * hr, 5, 0.12f * hr, 0.06f * hr, hr, tones, ref bv);
                    break;
                case 2:
                    b.Ball(c + new float3(0f, -0.88f, 0.72f) * hr, new float3(0.2f, 0.28f + 0.1f * len, 0.16f) * hr, hair, 7, 5);
                    Fringe(b, c + new float3(0f, -1f - 0.08f * len, 0.74f) * hr, 0.12f * hr, 0.1f * hr, 3, (0.15f + 0.1f * len) * hr, 0.06f * hr, hr,
                        tones, ref bv);
                    break;
                case 5:
                    break;
                default:
                {
                    float body = style == 0 ? len : math.min(len, 0.7f);
                    b.Loft(new[]
                    {
                        new Ring(c + new float3(0f, -0.48f * hr, 0.42f * hr), 0.7f * hr, 0.53f * hr, hair),
                        new Ring(c + new float3(0f, -0.78f * hr, 0.55f * hr), 0.6f * hr, 0.45f * hr, Shade(hair, 0.93f)),
                        new Ring(c + new float3(0f, -(0.75f + body) * hr, 0.6f * hr), style == 0 ? 0.12f * hr : 0.4f * hr, style == 0 ? 0.1f * hr : 0.3f * hr,
                            deep),
                    }, 10, false, true);
                    float3 from = c + new float3(0f, -(0.75f + body) * hr, 0.6f * hr);
                    float rest = len - body + 0.4f;
                    if (style == 0)
                    {
                        // Clumps over the long taper from the jaw down, so the front reads as hair falling, not a cone.
                        Fringe(b, c + new float3(0f, -0.8f, 0.6f) * hr, 0.5f * hr, 0.4f * hr, 7, (0.4f + 0.6f * body) * hr, 0.12f * hr, hr, tones, ref bv);
                    }
                    else if (style == 3)
                    {
                        float3 back = from + new float3(0f, 0f, -hr);
                        for (int s = -1; s <= 1; s += 2)
                        {
                            float3 end = from + new float3(s * 0.3f, -rest, 0.1f) * hr;
                            b.Lock(from + new float3(s * 0.18f, 0.05f, 0f) * hr, from + new float3(s * 0.2f, -0.5f * rest, 0.08f) * hr, end, back,
                                0.17f * hr, 0.12f * hr, hair, deep, 5, 7, 0.3f);
                            b.Lock(from + new float3(s * 0.1f, 0f, 0.05f) * hr, from + new float3(s * 0.16f, -0.4f * rest, 0.12f) * hr,
                                end + new float3(-s * 0.06f, 0.12f, 0.04f) * hr, back, 0.09f * hr, 0.07f * hr, lit, hair, 4, 6);
                        }

                        Fringe(b, from + new float3(0f, 0.25f * hr, 0f), 0.42f * hr, 0.32f * hr, 5, 0.3f * hr, 0.1f * hr, hr, tones, ref bv);
                    }
                    else if (style == 4)
                    {
                        // A plait: alternating lobes down its length, bound by rings of the accent colour.
                        float plait = len - body + 0.5f;
                        float3 end = from - new float3(0f, plait * hr, -0.05f * hr);
                        const int Lobes = 5;
                        for (int k = 0; k < Lobes; k++)
                        {
                            float t = (k + 0.5f) / Lobes;
                            float w = math.lerp(0.2f, 0.1f, t) * hr;
                            b.Ball(math.lerp(from, end, t) + new float3((k % 2 == 0 ? -0.35f : 0.35f) * w, 0f, 0f),
                                new float3(w, 0.6f * plait / Lobes * hr, 0.8f * w), k % 2 == 0 ? hair : deep, 6, 4);
                        }

                        b.Lock(end, end - new float3(0f, 0.12f, -0.02f) * hr, end - new float3(0f, 0.25f, -0.03f) * hr, end + new float3(0f, 0f, -hr),
                            0.1f * hr, 0.08f * hr, hair, lit, 3, 6, 0.5f);
                        for (int k = 1; k <= 2; k++)
                        {
                            b.Hoop(math.lerp(from, end, k / 3f), (0.2f - 0.04f * k) * hr, 0.04f * hr, look.Accent);
                        }

                        Fringe(b, from + new float3(0f, 0.25f * hr, 0f), 0.42f * hr, 0.32f * hr, 5, 0.28f * hr, 0.1f * hr, hr, tones, ref bv);
                    }

                    break;
                }
            }
        }

        // `n` clumps hanging from the front half of an elliptical ring (rx, rz around `at`), each `drop` long give or take
        // a third, in turns of the given tones: the ragged hem of a beard.
        private static void Fringe(Fig b, float3 at, float rx, float rz, int n, float drop, float width, float hr, Color[] tones, ref Pcg32 rng)
        {
            for (int i = 0; i < n; i++)
            {
                float a = math.lerp(0.15f, 0.85f, (i + 0.5f) / n) * math.PI;
                float3 dir = new float3(math.cos(a), 0f, math.sin(a));
                float3 root = at + new float3(dir.x * rx, 0f, dir.z * rz) * 0.92f;
                float d = drop * math.lerp(0.65f, 1.3f, rng.NextFloat());
                float3 tip = root + dir * (0.06f * hr) + new float3(0f, -d, 0f);
                float3 mid = (root + tip) * 0.5f + dir * (0.05f * hr);
                Color tone = tones[(i + (int)rng.NextUInt(2)) % tones.Length];
                b.Lock(root, mid, tip, at + new float3(0f, -0.5f * d, 0f), width, 0.5f * width, tone, Shade(tone, 0.9f), 4, 5);
            }
        }

        // A tusk grows up out of the lower jaw and curves out and forward past the upper lip, as a boar's does; a straight
        // cone read as a peg. Ivory yellows toward the root, where two growth rings mark it; a broken one is a short
        // straight stump, darker at its flat end, without rings (level rings stand off a stump that leans).
        private static void Tusk(Fig b, float3 root, int side, float len, float splay, float r, float hr, Color ivory, bool broken)
        {
            Color old = Color.Lerp(ivory, Hex(0xB89A5C), 0.35f), tipTone = Shade(ivory, 1.06f);
            float l = len * (broken ? 0.5f : 1f);
            float3 tip = root + new float3(side * (0.04f + splay), l, 0.1f + 0.1f * len) * hr;
            float3 bend = root + new float3(side * 0.01f, 0.55f * l, 0.14f + 0.1f * len) * hr;
            if (broken)
            {
                b.Tube(root, tip, r, 0.75f * r, old, Shade(ivory, 0.8f), 6);
            }
            else
            {
                b.Lock(root, bend, tip, root - new float3(side, 0f, 0f) * hr, r, 0.9f * r, old, tipTone, 6, 7);
            }

            if (broken)
            {
                return;
            }

            for (int i = 1; i <= 2; i++)
            {
                float t = 0.1f * i;
                b.Hoop(Fig.Bezier(root, bend, tip, t), (1.02f - 0.04f * i) * r, 0.12f * r, Shade(old, 0.82f));
            }
        }

        // A fang curves a little back toward the throat and narrows to a point, white at the tip and ivory at the gum.
        private static void Fang(Fig b, float3 root, float3 head, float len, float r)
        {
            float3 tip = root + new float3(0f, -len, -0.15f * len);
            float3 bend = root + new float3(0f, -0.55f * len, 0.12f * len);
            b.Lock(root, bend, tip, head, r, 0.8f * r, Hex(0xEDE6D4), Color.white, 4, 6, 0.4f);
        }

        // `up` and `back` sweep the tip; `out` splays it: an elf's ear points back and up, a goblin's straight out. A right
        // ear scaled below 1 is torn; at 0 it is gone.
        private static void Ears(Fig b, float3 c, float hr, float side, Color skin, float up, float back, float outward, float rightScale = 1f)
        {
            bool rounded = outward <= 0.08f && up <= 0.28f && back <= 0.22f;
            for (int s = -1; s <= 1; s += 2)
            {
                float k = s > 0 ? rightScale : 1f;
                if (k <= 0f)
                {
                    continue;
                }

                if (rounded)
                {
                    float3 earC = c + new float3(s * (side + 0.03f * k), -0.02f, -0.05f) * hr;
                    float3 ex = math.normalize(new float3(s * 0.94f, 0f, -0.34f));
                    float3 ey = new float3(0f, 1f, 0f);
                    float3 ez = math.normalize(new float3(s * 0.34f, 0f, 0.94f));
                    b.Ellipsoid(earC, ex * (0.062f * k * hr), ey * (0.18f * k * hr), ez * (0.12f * k * hr), Shade(skin, 0.95f), 8, 5);
                    // Warm translucent rose-peach inner-ear tint avoids muddy grey linear darkening.
                    Color innerEar = Color.Lerp(Shade(skin, 0.80f), new Color(0.88f, 0.54f, 0.50f), 0.22f);
                    b.Ellipsoid(earC + ez * (0.028f * k * hr) + ex * (0.015f * k * hr),
                        ex * (0.038f * k * hr), ey * (0.11f * k * hr), ez * (0.08f * k * hr), innerEar, 6, 4);
                    b.Ball(earC - ey * (0.14f * k * hr) + ez * (0.018f * k * hr),
                        new float3(0.054f, 0.058f, 0.068f) * k * hr, Shade(skin, 0.96f), 6, 4);
                    continue;
                }

                float bladeK = math.min(k, 1.25f);
                float3 root = c + new float3(s * side * hr, -0.02f * hr, -0.05f * hr);
                float3 tip = root + new float3(s * (0.14f + outward * k) * hr, up * k * hr, -back * k * hr);
                float3 mid = math.lerp(root, tip, 0.45f) + new float3(s * 0.05f * hr, 0.06f * bladeK * hr, 0.02f * hr);
                b.Lock(root, mid, tip, c, 0.14f * bladeK * hr, 0.055f * bladeK * hr, skin, Shade(skin, 0.88f), 5, 6, 0.12f);
                Color pointedInner = Color.Lerp(Shade(skin, 0.76f), new Color(0.88f, 0.54f, 0.50f), 0.22f);
                b.Lock(root + new float3(s * 0.03f, 0.02f, 0.03f) * hr,
                    math.lerp(root, tip, 0.55f) + new float3(s * 0.02f, 0.02f, 0.035f) * hr,
                    math.lerp(root, tip, 0.78f) + new float3(0f, 0f, 0.02f) * hr,
                    c, 0.055f * bladeK * hr, 0.022f * bladeK * hr, pointedInner, Color.Lerp(Shade(skin, 0.78f), new Color(0.90f, 0.58f, 0.54f), 0.18f), 4, 5, 0.1f);
            }
        }

        // Half the zombies have lost their hair. Its own stream: existing residents keep their draws.
        private static bool ZombieBald(in NpcSpec spec) =>
            spec.Race == NpcRace.Zombie && new Pcg32(Salt ^ spec.Seed, 0x42414C44ul).NextUInt(2) == 0;

        // Whether something covers the scalp: a role's hat, or era headwear that is more than a band or goggles.
        private static bool Hatted(in NpcSpec spec, in Look look) => RoleHat(spec.Role) || HeadwearCoversScalp(spec, look);

        private static void Hair(Fig b, in NpcSpec spec, in Rig r, in Look look, in HeadShape hs, in Face f, ref Pcg32 rng)
        {
            if (look.HairStyle == 4)
            {
                return;
            }

            if (spec.Race == NpcRace.Zombie)
            {
                // The draw that once decided baldness stays, so every later draw on this stream is unchanged.
                rng.NextUInt(2);
                if (ZombieBald(spec))
                {
                    return;
                }
            }

            float3 c = r.Head;
            float hr = r.HeadR;
            // Crisper anime hair cel-sheen contrast across bangs, crown clumps, and tied locks.
            Color hair = look.Hair, deep = Shade(look.Hair, 0.78f), lit = Retint(look.Hair, 0.01f, 0.86f, 0.13f);
            // Its own stream: how the locks fall must not move any later draw (clothes, hats) for the same seed.
            var hv = new Pcg32(Salt ^ spec.Seed, 0x48414952ul);
            float part = (hv.NextFloat() - 0.5f) * 0.6f;
            bool hatted = Hatted(spec, look);
            int style = look.HairStyle;
            if (style == 6)
            {
                // Crest: shaved sides leave a single ridge of locks swept from brow to nape, the boldest profile a head can have.
                b.Ball(c + new float3(0f, 0.2f * hr, -0.1f * hr), new float3(0.97f, 0.9f, 0.99f) * hr, Color.Lerp(look.Skin, deep, 0.35f), 12, 7, 0.25f);
                for (int i = 0; i < 6; i++)
                {
                    float a = math.lerp(0.35f, 2.6f, i / 5f);
                    float3 root = c + new float3(0f, math.sin(a) * 0.92f * hr + 0.1f * hr, math.cos(a) * 0.9f * hr - 0.08f * hr);
                    float3 tip = c + new float3(0f, math.sin(a + 0.7f) * 1.45f * hr, math.cos(a + 0.7f) * 1.35f * hr - 0.15f * hr);
                    b.Lock(root, (root + tip) * 0.5f + new float3(0f, 0.25f * hr, 0f), tip, c + new float3(0f, 0f, -3f * hr), 0.1f * hr, 0.2f * hr,
                        hair, lit, 4, 6);
                }

                return;
            }

            // Size the base cap against the skull dimensions so wide, tall, or deep heads never clip through the scalp.
            float puff = style == 8 ? 1.2f : 1f;
            float3 capC = c + new float3(0f, 0.1f * hr + (puff - 1f) * 0.4f * hr, -0.12f * hr);
            float3 capR = new float3(math.max(0.99f, f.SkullW * 1.01f), math.max(1.00f, f.SkullH * 1.01f), math.max(1.01f, f.SkullD * 1.03f)) * hr * puff;
            b.Ball(capC, capR, hair, 12, 7, 0.05f);

            // Fringe anchored to the forehead surface (HeadShape.Front) so bangs frame any head depth without poking eyes or floating.
            int fringe = style == 7 || style == 2 ? 4 : 5;
            float heavy = style == 1 || style == 8 ? 1.15f : 1f;
            for (int i = 0; i < fringe; i++)
            {
                float x = math.lerp(-0.62f, 0.62f, i / (float)(fringe - 1));
                float sweep = (part - x) * 0.35f;
                float tx = x * 0.92f + sweep;
                float ty = 0.30f + 0.06f * math.abs(x) + 0.05f * hv.NextFloat();
                float tz = hs.Front(tx, ty) + 0.048f;
                float mx = x * 0.9f + sweep * 0.5f;
                float my = 0.56f;
                float mz = hs.Front(mx, my) + 0.11f;
                float3 root = OnCap(capC, capR, x * 0.6f, 0.95f, 0.35f, 1f);
                float3 mid = c + new float3(mx * hr, my * hr, mz * hr);
                float3 tip = c + new float3(tx * hr, ty * hr, tz * hr);
                b.Lock(root, mid, tip, capC, 0.34f * hr * heavy, 0.11f * hr, hair, (i & 1) == 0 ? lit : hair, 4, 6);
            }

            // Side locks clear the cheekbones and jaw width so long or bobbed hair frames broad faces cleanly.
            float sideFall = style == 1 ? 1.5f : style == 8 ? 0.75f : style == 0 ? 0.25f : 0.45f;
            float sideMidX = math.max(1.05f, hs.Width(0.05f) + 0.09f);
            float sideTipX = math.max(0.96f + 0.1f * sideFall, hs.Width(math.max(-0.6f, 0.1f - sideFall)) + 0.08f);
            for (int s = -1; s <= 1; s += 2)
            {
                float3 root = OnCap(capC, capR, s * 0.85f, 0.55f, 0.35f, 1f);
                float3 tip = c + new float3(s * sideTipX * hr, (0.1f - sideFall) * hr, 0.42f * hr);
                b.Lock(root, c + new float3(s * sideMidX * hr, 0.05f * hr, 0.55f * hr), tip, capC, 0.3f * hr, 0.11f * hr, hair, deep, 4, 6);
            }

            // Back locks around the nape: short for cropped and tied styles, a curtain to the shoulder blades for long hair.
            bool tied = style == 2 || style == 3 || style == 5 || style == 7;
            float fall = style == 1 ? 2.1f : style == 8 ? 0.85f : tied ? 0.35f : 0.5f;
            float flare = style == 8 ? 1.3f : 1f;
            const int Back = 6;
            for (int i = 0; i < Back; i++)
            {
                float a = math.lerp(1.85f, 4.43f, i / (float)(Back - 1));
                float sx = math.sin(a), cz = math.cos(a);
                float3 root = OnCap(capC, capR, sx * 0.8f, 0.7f, cz * 0.8f - 0.1f, 1f);
                float3 mid = c + new float3(sx * 1.12f * hr * flare, (0.15f - fall * 0.35f) * hr, (cz * 1.1f - 0.12f) * hr * flare);
                float3 tip = c + new float3(sx * (0.9f + 0.2f * flare) * hr, (0.05f - fall - 0.12f * hv.NextFloat()) * hr,
                    (cz * 0.82f - (style == 1 ? 0.45f : 0.12f)) * hr);
                b.Lock(root, mid, tip, capC, 0.38f * hr, 0.12f * hr, (i & 1) == 0 ? hair : deep, deep, 4, 6);
            }

            // Crown clumps break the cap's outline, the part a silhouette is read by; a hat would hide them anyway.
            if (!hatted && !tied)
            {
                int crown = style == 8 ? 5 : 3;
                float rise = style == 8 ? 0.4f : 0.18f;
                for (int i = 0; i < crown; i++)
                {
                    float x = math.lerp(-0.5f, 0.5f, i / (float)(crown - 1));
                    float3 root = OnCap(capC, capR, x, 1f, 0.15f, 0.98f);
                    float3 tip = c + new float3(x * 1.3f * hr, (0.75f + rise * 0.5f) * hr * puff, (-0.85f - 0.1f * hv.NextFloat()) * hr * puff);
                    b.Lock(root, OnCap(capC, capR, x * 1.1f, 1f, -0.3f, 1.05f + rise), tip, capC, 0.3f * hr, 0.1f * hr, lit, hair, 4, 6);
                }
            }

            switch (style)
            {
                case 2:
                    b.Ball(c + new float3(0f, 0.75f * hr, -0.78f * hr), new float3(0.44f, 0.42f, 0.4f) * hr, Color.Lerp(hair, deep, 0.45f), 10, 6);
                    b.Hoop(c + new float3(0f, 0.6f * hr, -0.62f * hr), 0.2f * hr, 0.04f * hr, look.Accent);
                    break;
                case 3:
                {
                    // A tail tied high at the back, swinging out and down with a little lift at the end.
                    float3 root = c + new float3(0f, 0.45f * hr, -0.95f * hr);
                    float3 tip = c + new float3(0.12f * hr, -1.6f * hr, -1.25f * hr);
                    b.Lock(root, c + new float3(0f, 0.1f * hr, -1.75f * hr), tip, root + new float3(1f, 0f, 0f), 0.32f * hr, 0.26f * hr, hair, lit, 6, 7);
                    b.Ball(root, new float3(0.14f * hr), look.Accent, 6, 4);
                    break;
                }
                case 5:
                    // Two braids brought forward over the shoulders: a plait reads as a chain of offset lobes, tied with a bead.
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 root = c + new float3(s * 0.8f * hr, -0.3f * hr, -0.25f * hr);
                        float3 mid = root + new float3(s * 0.25f * hr, -1f * hr, 0.25f * hr);
                        float3 end = mid + new float3(0f, -1.1f * hr, 0.25f * hr);
                        const int Lobes = 8;
                        for (int i = 0; i < Lobes; i++)
                        {
                            float t = (i + 0.5f) / Lobes;
                            float3 at = Fig.Bezier(root, mid, end, t) + new float3(((i & 1) == 0 ? 0.05f : -0.05f) * hr, 0f, 0f);
                            float size = math.lerp(0.2f, 0.12f, t) * hr;
                            b.Ball(at, new float3(size, size * 1.25f, size), (i & 1) == 0 ? hair : deep, 7, 4);
                        }

                        b.Lock(end, end + new float3(0f, -0.15f * hr, 0.02f * hr), end + new float3(0f, -0.35f * hr, 0.05f * hr),
                            end + new float3(0f, 0f, -1f), 0.13f * hr, 0.1f * hr, hair, lit, 3, 5);
                        b.Ball(end, new float3(0.13f * hr), look.Accent, 6, 4);
                    }

                    break;
                case 7:
                    b.Ball(c + new float3(0f, 1.08f * hr, -0.2f * hr), new float3(0.34f, 0.3f, 0.34f) * hr, hair, 10, 6);
                    b.Hoop(c + new float3(0f, 0.9f * hr, -0.18f * hr), 0.2f * hr, 0.05f * hr, look.Accent);
                    break;
            }
        }

        // A point on the hair cap in the direction (x, y, z), `lift` times its radius out.
        private static float3 OnCap(float3 centre, float3 radii, float x, float y, float z, float lift) =>
            centre + math.normalize(new float3(x, y, z)) * radii * lift;
    }
}
