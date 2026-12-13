using Cosmimera.Core.Random;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;


namespace Cosmimera.Bootstrap.Demo
{
    // 蟹將: the carapace, walking legs and pincers that stand off a crabfolk's clothed body, and what grows on or is
    // painted on the shell. REQ: docs/design/npc-world-races.md#蟹將.
    public static partial class NpcMeshes
    {
        private readonly struct Carapace
        {
            public readonly float3 C, R;


            public Carapace(float3 c, float3 r)
            {
                C = c;
                R = r;
            }


            // A point on the shell's back face: u across, v up, both −1..1 over its outline.
            public float3 At(float u, float v, float lift)
            {
                float k = math.sqrt(math.max(0f, 1f - u * u - v * v));
                float3 n = math.normalizesafe(new float3(u / R.x, v / R.y, -k / R.z));
                return C + new float3(u * R.x, v * R.y, -k * R.z) + n * lift;
            }


            // A point on the rim, `a` radians round from the right (0) through the top (π/2).
            public float3 Rim(float a) => C + new float3(math.cos(a) * R.x, math.sin(a) * R.y, -0.08f * R.z);
        }


        // A line laid along the shell in short pieces so it follows the dome.
        private static void ShellLine(Fig f, in Carapace cp, float u0, float v0, float u1, float v1, float rad, Color tone, float lift)
        {
            float3 prev = cp.At(u0, v0, lift);
            for (int i = 1; i <= 3; i++)
            {
                float t = i / 3f;
                float3 next = cp.At(math.lerp(u0, u1, t), math.lerp(v0, v1, t), lift);
                f.Tube(prev, next, rad, rad, tone, tone, 3);
                prev = next;
            }
        }


        // A hunched carapace over the upper back, wider than the shoulders: a darker rim below its edge, chunky
        // bevelled dorsal plates, bold grooves, specular tubercles, sculpted flank teeth, and two walking legs a side.
        private static void CrabBody(Fig b, Fig glow, in NpcSpec spec, in Rig r, in Look look, ref Pcg32 pv)
        {
            float h = r.H;
            float wide = math.lerp(1f, 1.3f, pv.NextFloat());
            Color shell = Shade(look.Skin, 1.05f), rim = Shade(shell, 0.56f), groove = Shade(shell, 0.52f), pale = Shade(shell, 1.22f);
            Color plateHi = Shade(shell, 1.09f);
            var cp = new Carapace(r.Chest + new float3(0f, -0.05f * h, -r.TrunkZ * 0.7f), new float3(r.TrunkX * 1.2f * wide, 0.14f * h, r.TrunkZ * 0.8f));
            b.Ball(cp.C, cp.R, shell, 12, 6);
            b.Ball(cp.C + new float3(0f, -0.008f * h, 0.10f * cp.R.z), cp.R * new float3(1.06f, 1.05f, 0.58f), rim, 12, 5);


            // PA-22: Clash Royale sculptural bevelled carapace armor plates (central heart crest + flanking plates)
            // so the shell catches crisp faceted highlights at 6-12 m gameplay distance.
            b.BevelSlab(cp.At(0f, -0.34f, 0.006f * h), cp.At(0f, 0.36f, 0.006f * h), 0.54f * cp.R.x, 0.24f * cp.R.z, plateHi, 0.28f);
            for (int s = -1; s <= 1; s += 2)
            {
                b.BevelSlab(cp.At(s * 0.44f, -0.22f, 0.004f * h), cp.At(s * 0.48f, 0.28f, 0.004f * h), 0.36f * cp.R.x, 0.18f * cp.R.z, shell, 0.26f);
            }


            // Grooves bow outward round the heart region and an arch crosses above it: thickened for 6-12 m readability.
            for (int s = -1; s <= 1; s += 2)
            {
                ShellLine(b, cp, s * 0.22f, 0.4f, s * 0.36f, 0f, 0.0052f * h, groove, 0.003f * h);
                ShellLine(b, cp, s * 0.36f, 0f, s * 0.2f, -0.5f, 0.0052f * h, groove, 0.003f * h);
                ShellLine(b, cp, s * 0.6f, 0.3f, s * 0.22f, 0.4f, 0.0052f * h, groove, 0.003f * h);
            }


            ShellLine(b, cp, -0.22f, 0.4f, 0.22f, 0.4f, 0.0046f * h, groove, 0.003f * h);
            for (int k = 0; k < 8; k++)
            {
                float u = (pv.NextFloat() * 2f - 1f) * 0.75f, v = (pv.NextFloat() * 2f - 1f) * 0.7f;
                float3 bumpAt = cp.At(u, v, 0.002f * h);
                Bump(b, bumpAt, math.normalizesafe(bumpAt - cp.C), 0.0115f * h, pale);
            }


            // PA-22: Paired sculptural shoulder bosses catching crisp specular highlights along the carapace crest.
            for (int s = -1; s <= 1; s += 2)
            {
                float3 bossAt = cp.At(s * 0.56f, 0.18f, 0.004f * h);
                Bump(b, bossAt, math.normalizesafe(bossAt - cp.C), 0.0135f * h, pale);
            }


            if (pv.NextUInt(3) == 0)
            {
                for (int i = -1; i <= 1; i++)
                {
                    float3 at = cp.At(i * 0.45f, 0.3f, 0f);
                    b.Tube(at, at + new float3(i * 0.012f * h, 0.036f * h, -0.042f * h), 0.016f * h, 0.0025f * h, shell, Hex(0x1E1618), 5);
                }
            }


            for (int s = -1; s <= 1; s += 2)
            {
                // PA-22: Solid 3-sided PrismFin flank teeth replace thin tubes, sharpening silhouette while saving vertices.
                for (int k = 0; k < 4; k++)
                {
                    float a = math.radians(22f + 15f * k);
                    a = s > 0 ? a : math.PI - a;
                    float3 at = cp.Rim(a), radial = math.normalize(new float3(math.cos(a) / cp.R.x, math.sin(a) / cp.R.y, 0f));
                    float3 tangent = math.normalize(new float3(-radial.y, radial.x, 0f));
                    float len = (k == 0 ? 0.044f : 0.028f) * h;
                    float baseHalf = (k == 0 ? 0.014f : 0.010f) * h;
                    float3 toothRoot = at - radial * (0.006f * h);
                    float3 toothTip = at + radial * len + new float3(0f, 0.005f * h, -0.006f * h);
                    b.PrismFin(toothRoot - tangent * baseHalf, toothRoot + tangent * baseHalf, toothTip, 0.0075f * h, k == 0 ? plateHi : shell);
                }


                // Walking legs: coxa from under the lower rim, out to a knee, a pointed obsidian dactyl folded down.
                for (int k = 0; k < 2; k++)
                {
                    float a = math.radians(-12f - 26f * k);
                    a = s > 0 ? a : math.PI - a;
                    float3 root = cp.Rim(a) + new float3(-s * 0.01f * h, 0f, 0.01f * h);
                    float3 knee = root + new float3(s * 0.065f * h, 0.03f * h - 0.01f * h * k, -0.02f * h);
                    float3 tip = knee + new float3(s * 0.02f * h, -0.12f * h, 0.015f * h);
                    b.Tube(root, knee, 0.014f * h, 0.0115f * h, Shade(shell, 0.78f), shell, 4);
                    b.Tube(knee, tip, 0.0115f * h, 0.0022f * h, shell, Hex(0x1E1618), 4);
                }
            }


            CrabTrappings(b, glow, spec, r, look, cp, shell);


            // PA-22: Exaggerated chunky Clash Royale obsidian great pincer (right 2/3 of the time) with bevelled dorsal
            // carapace guard, bold specular tubercles, and thick dark-obsidian jaws for iconic 6-12 m silhouette.
            int big = pv.NextUInt(3) == 0 ? -1 : 1;
            float size = math.lerp(0.8f, 1.2f, pv.NextFloat());
            for (int s = -1; s <= 1; s += 2)
            {
                b.Zone = s < 0 ? ZoneHandL : ZoneHandR;
                float3 hand = s < 0 ? r.HandL : r.HandR, elbow = s < 0 ? r.ElbowL : r.ElbowR;
                float3 along = math.normalizesafe(hand - elbow, new float3(0f, -1f, 0f));
                float3 outw = math.normalizesafe(new float3(s, 0f, 0f) - along * along.x * s, new float3(s, 0f, 0f));
                float3 fwd = math.normalizesafe(math.cross(outw, along)) * s;
                float k = (s == big ? 0.148f * size : 0.078f) * h;
                Color tip = Hex(0x1E1618);
                Disc(b, hand - along * (0.05f * k), along, 0.38f * k, 0.34f * k, rim, 8);
                float3 palm = hand + along * (0.45f * k);
                b.Ellipsoid(palm, along * (0.68f * k), outw * (0.50f * k), fwd * (0.42f * k), shell, 8, 5);
                b.BevelSlab(palm - along * (0.34f * k) + fwd * (0.22f * k), palm + along * (0.36f * k) + fwd * (0.22f * k),
                    0.58f * k, 0.22f * k, plateHi, 0.28f);
                b.Lock(palm - along * 0.4f * k + outw * 0.44f * k, palm + outw * 0.50f * k, palm + along * 0.45f * k + outw * 0.34f * k, palm,
                    0.085f * k, 0.07f * k, groove, groove, 5, 4, 1f);
                for (int t = 0; t < 3; t++)
                {
                    Bump(b, palm + along * ((t - 1) * 0.25f * k) + fwd * (0.38f * k) + outw * (0.12f * k), fwd, 0.072f * k, pale);
                }


                float3 fixedBase = palm + along * (0.52f * k) - outw * (0.16f * k);
                float3 fixedTip = fixedBase + along * (0.94f * k) + outw * (0.14f * k);
                b.Lock(fixedBase, fixedBase + along * (0.52f * k) - outw * (0.10f * k), fixedTip, palm - outw * k,
                    0.26f * k, 0.22f * k, shell, tip, 5, 5, 0.55f);
                float3 dactBase = palm + along * (0.50f * k) + outw * (0.32f * k);
                float3 dactTip = dactBase + along * (0.88f * k) - outw * (0.10f * k);
                Disc(b, dactBase, fwd, 0.16f * k, 0.24f * k, rim, 6);
                b.Lock(dactBase, dactBase + along * (0.48f * k) + outw * (0.25f * k), dactTip, palm + outw * k,
                    0.22f * k, 0.19f * k, shell, tip, 5, 5, 0.55f);
                for (int t = 1; t <= 2; t++)
                {
                    float q = 0.25f + 0.25f * t;
                    Bump(b, Fig.Bezier(fixedBase, fixedBase + along * (0.52f * k) - outw * (0.10f * k), fixedTip, q) + outw * (0.14f * k), outw, 0.068f * k, pale);
                    Bump(b, Fig.Bezier(dactBase, dactBase + along * (0.48f * k) + outw * (0.25f * k), dactTip, q) - outw * (0.12f * k), -outw, 0.062f * k, pale);
                }
            }
            b.Zone = ZoneDefault;
        }


        // What grows on or is painted on a crabfolk's shell: the region's growth, the town's or the era's mark, and with
        // age barnacles, with ill health a crack sealed with resin.
        private static void CrabTrappings(Fig b, Fig glow, in NpcSpec spec, in Rig r, in Look look, in Carapace cp, Color shell)
        {
            var tv = new Pcg32(Salt ^ spec.Seed, 0x43524142ul);
            float h = r.H;
            int side = tv.NextUInt(2) == 0 ? -1 : 1;
            if (tv.NextFloat() < 0.6f)
            {
                switch (look.PieceRegion)
                {
                    case ArchRegion.Verdant:
                    {
                        // Kelp strands caught over the top of the shell, hanging in waves down the back.
                        Color kelp = Hex(0x5A6A2A);
                        for (int k = 0; k < 3; k++)
                        {
                            float u = side * (0.15f + 0.25f * k);
                            float3 prev = cp.Rim(math.PI * 0.5f - u * 1.2f) + new float3(0f, 0.004f * h, 0f);
                            for (int i = 1; i <= 6; i++)
                            {
                                float v = 0.95f - 0.28f * i;
                                float3 next = cp.At(math.clamp(u + 0.06f * math.sin(i * 1.7f + k), -0.95f, 0.95f), math.max(v, -0.95f), 0.006f * h);
                                if (v < -0.95f)
                                {
                                    next = prev + new float3(0.01f * h * math.sin(i + k), -0.035f * h, -0.004f * h);
                                }


                                float3 wide = new float3(0.012f * h, 0f, 0f);
                                b.Panel(prev - wide, prev + wide, next + wide * 0.8f, Shade(kelp, (i & 1) == 0 ? 1f : 0.85f));
                                b.Panel(prev - wide, next + wide * 0.8f, next - wide * 0.8f, Shade(kelp, 0.92f));
                                prev = next;
                            }
                        }


                        break;
                    }
                    case ArchRegion.Lava:
                    {
                        // Scorched where it brushed the lava: a ragged burn down one flank, embers still smouldering in
                        // its cracks. One glow in a round soot ring read as an eye.
                        Color soot = Hex(0x2A2220);
                        for (int k = 0; k < 7; k++)
                        {
                            float u = side * (0.35f + 0.08f * ((k * 3) % 4)), v = 0.45f - 0.14f * k;
                            float3 at = cp.At(u, v, 0f), n = math.normalizesafe(at - cp.C);
                            float3 across = math.normalizesafe(math.cross(n, new float3(0f, 1f, 0f)));
                            b.Ellipsoid(at, across * (0.012f + 0.006f * (k % 3)) * h, math.cross(n, across) * 0.02f * h, n * 0.004f * h, soot, 8, 5);
                            if ((k & 1) == 0)
                            {
                                float3 c0 = at + n * 0.003f * h - across * 0.006f * h;
                                glow.Tube(c0, c0 + across * 0.012f * h + math.cross(n, across) * 0.006f * h, 0.0018f * h, 0.0012f * h, Hex(0xFF7A30), Hex(0xFFB040), 4);
                            }
                        }


                        break;
                    }
                    case ArchRegion.Ice:
                    {
                        Color frost = Hex(0xEAF4FA);
                        for (int k = 0; k < 14; k++)
                        {
                            float a = math.radians(30f + 120f * k / 13f);
                            b.Ball(cp.Rim(a) + new float3(0f, 0.004f * h, -0.01f * h), new float3(0.014f * h, 0.008f * h, 0.014f * h), frost, 8, 5);
                        }


                        for (int k = 0; k < 6; k++)
                        {
                            float a = math.radians(-160f + 28f * k);
                            float3 at = cp.Rim(a);
                            glow.Tube(at, at - new float3(0f, (0.03f + 0.012f * (k % 3)) * h, 0f), 0.006f * h, 0.0005f * h, Hex(0xCFE8F4), Hex(0xF4FBFF), 5);
                        }


                        break;
                    }
                    case ArchRegion.Storm:
                    {
                        // A conch horn on a cord slung from the shell: a spiralled cone with a flared pink lip.
                        float3 hang = cp.Rim(side > 0 ? 0f : math.PI) + new float3(0f, -0.04f * h, 0.02f * h);
                        float3 tipEnd = hang + new float3(side * 0.02f * h, -0.08f * h, 0.03f * h);
                        b.Tube(cp.Rim(side > 0 ? 0.6f : math.PI - 0.6f), hang, 0.0018f * h, 0.0018f * h, Hex(0x5A3A22), Hex(0x5A3A22), 3);
                        b.Lock(hang, hang + new float3(side * 0.03f * h, -0.03f * h, 0.02f * h), tipEnd, hang + new float3(-side * 0.05f * h, 0f, 0f),
                            0.03f * h, 0.028f * h, Hex(0xF0E0C8), Hex(0xC8A888), 6, 7);
                        for (int i = 1; i <= 4; i++)
                        {
                            float3 at = Fig.Bezier(hang, hang + new float3(side * 0.03f * h, -0.03f * h, 0.02f * h), tipEnd, i / 5f);
                            b.Hoop(at, (0.03f - 0.006f * i) * h, 0.002f * h, Hex(0xB89878));
                        }


                        b.Ball(hang + new float3(0f, 0.004f * h, 0f), new float3(0.03f * h, 0.012f * h, 0.03f * h), Hex(0xF6AEAE), 10, 5);
                        break;
                    }
                    case ArchRegion.Crystal:
                    {
                        Color tone = Color.Lerp(look.Glow, Hex(0x80C0F0), 0.5f);
                        for (int k = 0; k < 3; k++)
                        {
                            float3 foot = cp.At(side * (0.2f + 0.2f * k), 0.45f - 0.2f * k, 0f);
                            Shard(b, glow, foot, foot + new float3(side * 0.02f * h, 0.05f * h, -0.04f * h) * (1f - 0.2f * k), (0.012f - 0.002f * k) * h, tone);
                        }


                        break;
                    }
                    case ArchRegion.Twilight:
                    {
                        // Deep-sea lights: a row of glowing spots along each groove and the upper rim.
                        Color lit = Color.Lerp(look.Glow, Hex(0x60F0E0), 0.6f);
                        for (int i = 0; i < 5; i++)
                        {
                            float v = 0.45f - 0.22f * i;
                            for (int s = -1; s <= 1; s += 2)
                            {
                                glow.Ball(cp.At(s * 0.42f, v, 0.002f * h), new float3(0.006f * h), lit, 8, 5);
                            }
                        }


                        for (int k = 0; k < 7; k++)
                        {
                            glow.Ball(cp.Rim(math.radians(45f + 15f * k)) + new float3(0f, 0f, -0.012f * h), new float3(0.005f * h), lit, 8, 5);
                        }


                        break;
                    }
                    case ArchRegion.Ocean:
                    {
                        // A decorator crab's garden: anemones planted on the shell, each a squat column ringed with
                        // tentacles, and a yellow sponge with its pores.
                        for (int k = 0; k < 3; k++)
                        {
                            float3 foot = cp.At(side * (0.5f - 0.35f * k), 0.5f - 0.3f * k, 0f);
                            float3 n = math.normalizesafe(foot - cp.C);
                            float3 u = math.normalizesafe(math.cross(n, new float3(0f, 1f, 0f)), new float3(1f, 0f, 0f)), v = math.cross(n, u);
                            Color body = k == 1 ? Hex(0xE07A3A) : Hex(0xE86A8A);
                            float3 top = foot + n * 0.016f * h;
                            b.Tube(foot, top, 0.009f * h, 0.011f * h, Shade(body, 0.85f), body, 6);
                            for (int t = 0; t < 8; t++)
                            {
                                float a = t * math.PI / 4f;
                                float3 dir = u * math.cos(a) + v * math.sin(a);
                                b.Tube(top, top + dir * 0.012f * h + n * 0.01f * h, 0.0025f * h, 0.0008f * h, body, Shade(body, 1.2f), 3);
                            }
                        }


                        float3 sp = cp.At(-side * 0.45f, -0.1f, 0f);
                        float3 sn = math.normalizesafe(sp - cp.C);
                        float3 su = math.normalizesafe(math.cross(sn, new float3(0f, 1f, 0f)), new float3(1f, 0f, 0f)), sv = math.cross(sn, su);
                        b.Ellipsoid(sp, su * 0.02f * h, sv * 0.016f * h, sn * 0.014f * h, Hex(0xE0C040), 6, 3);
                        for (int p = 0; p < 4; p++)
                        {
                            Disc(b, sp + sn * 0.013f * h + su * ((p - 1.5f) * 0.007f * h) + sv * ((p & 1) * 0.005f * h), sn, 0.0025f * h, 0.002f * h, Hex(0x7A6020), 5);
                        }


                        break;
                    }
                    case ArchRegion.Gale:
                    {
                        // Painted in white clay: two chevrons of dots down the shell, and a red-ochre band along the top.
                        for (int row = 0; row < 2; row++)
                        {
                            for (int k = -3; k <= 3; k++)
                            {
                                float3 at = cp.At(k * 0.13f, 0.4f - row * 0.35f - math.abs(k) * 0.08f, 0.002f * h);
                                Disc(b, at, math.normalizesafe(at - cp.C), 0.0055f * h, 0.002f * h, Hex(0xF0ECE0), 6);
                            }
                        }


                        // Two halves, so the three-piece chords of each stay near the dome instead of sinking into it.
                        ShellLine(b, cp, -0.8f, 0.5f, 0f, 0.55f, 0.006f * h, Hex(0xA04A2A), 0.004f * h);
                        ShellLine(b, cp, 0f, 0.55f, 0.8f, 0.5f, 0.006f * h, Hex(0xA04A2A), 0.004f * h);
                        break;
                    }
                    case ArchRegion.Radiant:
                    {
                        // A marigold garland draped rim to rim across the shell, orange and gold heads, a red tassel at
                        // each end.
                        for (int i = 0; i <= 14; i++)
                        {
                            float t = i / 14f, x = 2f * t - 1f;
                            float3 at = cp.At(0.88f * x, 0.35f - 0.45f * (1f - x * x), 0.01f * h);
                            b.Ball(at, new float3(0.011f * h), (i & 1) == 0 ? Hex(0xF08A20) : Hex(0xF0B830), 6, 3);
                        }


                        for (int s = -1; s <= 1; s += 2)
                        {
                            float3 end = cp.At(0.88f * s, 0.35f, 0.01f * h);
                            b.Tube(end, end - new float3(0f, 0.035f * h, 0f), 0.004f * h, 0.002f * h, Hex(0xC8302A), Hex(0xC8302A), 5);
                        }


                        break;
                    }
                    case ArchRegion.Metropolis:
                    {
                        // An alloy patch bolted over an old crack: a riveted plate with a stamped barcode and a status light.
                        Color alloy = Hex(0x8A9098);
                        float3 at = cp.At(side * 0.3f, 0.1f, 0.002f * h);
                        float3 n = math.normalizesafe(at - cp.C);
                        float3 u = math.normalizesafe(math.cross(n, new float3(0f, 1f, 0f)), new float3(1f, 0f, 0f)), v = math.cross(n, u);
                        b.Ellipsoid(at, u * 0.03f * h, v * 0.022f * h, n * 0.003f * h, alloy, 8, 3);
                        for (int k = 0; k < 6; k++)
                        {
                            float a = k * math.PI / 3f;
                            Rivet(b, at + (u * math.cos(a) * 0.025f + v * math.sin(a) * 0.018f) * h + n * 0.003f * h, h, alloy);
                        }


                        for (int k = 0; k < 7; k++)
                        {
                            float3 bar = at + u * ((k - 3) * 0.004f * h) + n * 0.004f * h;
                            b.Slab(bar - v * 0.006f * h, bar + v * 0.006f * h, k % 3 == 0 ? 0.0025f * h : 0.0012f * h, 0.001f * h, Hex(0x1E2026));
                        }


                        glow.Ball(at + (u * 0.02f + v * 0.012f) * h + n * 0.005f * h, new float3(0.003f * h), Hex(RegionGlow[(int)ArchRegion.Metropolis]), 4, 2);
                        break;
                    }
                }
            }


            if (tv.NextFloat() < 0.5f)
            {
                float3 mid = cp.At(0f, 0.25f, 0.003f * h);
                switch (spec.Era)
                {
                    case ArchEra.Primal:
                    {
                        // A spiral carved into the shell.
                        float3 prev = mid;
                        for (int i = 1; i <= 16; i++)
                        {
                            float a = i * 0.6f, rr = 0.012f * i / 16f * 3f;
                            float3 next = cp.At(math.sin(a) * rr / cp.R.x * h * 0.9f, 0.25f + math.cos(a) * rr / cp.R.y * h * 0.9f, 0.003f * h);
                            b.Tube(prev, next, 0.0025f * h, 0.0025f * h, Shade(shell, 0.55f), Shade(shell, 0.55f), 4);
                            prev = next;
                        }


                        break;
                    }
                    case ArchEra.Agrarian:
                    case ArchEra.Mercantile:
                    {
                        // The town's crest painted at the centre of the shell: rim, field, inner disc, boss.
                        float3 n = math.normalizesafe(mid - cp.C);
                        float3 u = math.normalizesafe(math.cross(new float3(0f, 1f, 0f), n)), v = math.cross(n, u);
                        float rr = 0.032f * h;
                        b.Ellipsoid(mid, u * rr * 1.15f, v * rr * 1.15f, n * 0.004f * h, Shade(look.Accent, 0.45f), 10, 4);
                        b.Ellipsoid(mid + n * 0.003f * h, u * rr, v * rr, n * 0.004f * h, look.Accent, 10, 4);
                        b.Ellipsoid(mid + n * 0.006f * h, u * rr * 0.6f, v * rr * 0.6f, n * 0.004f * h, look.Cloth2, 10, 5);
                        b.Ellipsoid(mid + n * 0.009f * h, u * rr * 0.25f, v * rr * 0.25f, n * 0.004f * h, look.Accent, 8, 5);
                        break;
                    }
                    case ArchEra.Industrial:
                    case ArchEra.Steampunk:
                    {
                        // Industrial: a riveted steel guard along the upper rim. Steampunk: the same in brass, studs along the grooves.
                        Color metal = spec.Era == ArchEra.Industrial ? Hex(0x6A6E74) : Hex(0xCFA03A);
                        float3 prev = cp.Rim(math.radians(30f)) + new float3(0f, 0.004f * h, -0.006f * h);
                        for (int k = 1; k <= 10; k++)
                        {
                            float3 next = cp.Rim(math.radians(30f + 12f * k)) + new float3(0f, 0.004f * h, -0.006f * h);
                            b.Tube(prev, next, 0.008f * h, 0.008f * h, metal, Shade(metal, 0.85f), 6);
                            Bump(b, next + new float3(0f, 0f, -0.007f * h), new float3(0f, 0f, -1f), 0.004f * h, Shade(metal, 0.6f));
                            prev = next;
                        }


                        if (spec.Era == ArchEra.Steampunk)
                        {
                            for (int i = 0; i < 4; i++)
                            {
                                for (int s = -1; s <= 1; s += 2)
                                {
                                    float3 stud = cp.At(s * 0.3f, 0.4f - 0.25f * i, 0.002f * h);
                                    Bump(b, stud, math.normalizesafe(stud - cp.C), 0.007f * h, Hex(0xE8BC52));
                                }
                            }
                        }


                        break;
                    }
                    case ArchEra.Ancient:
                    {
                        // Gold inlaid along the grooves.
                        Color gold = Hex(0xE8BA44);
                        ShellLine(b, cp, -0.3f, 0.55f, -0.28f, -0.55f, 0.0045f * h, gold, 0.003f * h);
                        ShellLine(b, cp, 0.3f, 0.55f, 0.28f, -0.55f, 0.0045f * h, gold, 0.003f * h);
                        ShellLine(b, cp, -0.29f, 0.02f, 0.29f, 0.02f, 0.0045f * h, gold, 0.003f * h);
                        break;
                    }
                    case ArchEra.Future:
                    {
                        // A lit seam round the rim.
                        float3 prev = cp.Rim(math.radians(-30f)) + new float3(0f, 0f, -0.01f * h);
                        for (int k = 1; k <= 12; k++)
                        {
                            float3 next = cp.Rim(math.radians(-30f + 20f * k)) + new float3(0f, 0f, -0.01f * h);
                            glow.Tube(prev, next, 0.004f * h, 0.004f * h, look.Glow, look.Glow, 4);
                            prev = next;
                        }


                        break;
                    }
                    case ArchEra.Wasteland:
                    {
                        // A scrap patch bolted over a hole, a white warning cross painted beside it.
                        float3 at = cp.At(-side * 0.35f, -0.2f, 0.004f * h);
                        float3 n = math.normalizesafe(at - cp.C);
                        float3 u = math.normalizesafe(math.cross(new float3(0f, 1f, 0f), n)), v = math.cross(n, u);
                        Color scrap = Hex(0x7A5A40);
                        b.Ellipsoid(at, u * 0.03f * h, v * 0.026f * h, n * 0.004f * h, Shade(scrap, 0.6f), 8, 5);
                        b.Ellipsoid(at + n * 0.003f * h, u * 0.027f * h, v * 0.023f * h, n * 0.004f * h, scrap, 8, 5);
                        for (int k = 0; k < 4; k++)
                        {
                            float a = k * 1.57f + 0.78f;
                            Bump(b, at + n * 0.005f * h + (u * math.cos(a) + v * math.sin(a)) * 0.02f * h, n, 0.0045f * h, Hex(0x5A5A60));
                        }


                        float3 x0 = cp.At(side * 0.35f, 0.1f, 0.003f * h);
                        b.Tube(x0 + (u + v) * 0.02f * h, x0 - (u + v) * 0.02f * h, 0.004f * h, 0.004f * h, Hex(0xF0F0E8), Hex(0xF0F0E8), 4);
                        b.Tube(x0 + (u - v) * 0.02f * h, x0 - (u - v) * 0.02f * h, 0.004f * h, 0.004f * h, Hex(0xF0F0E8), Hex(0xF0F0E8), 4);
                        break;
                    }
                }
            }


            // Barnacles with age, in clusters near the lower rim: ribbed six-plate cones closed by a pale beak. A lone
            // pale cone with a dark hole read as an eye.
            int clusters = math.min(2, (int)math.round(spec.Age01 * 3f + tv.NextFloat() - 0.5f));
            for (int i = 0; i < clusters; i++)
            {
                float u0 = (tv.NextFloat() * 2f - 1f) * 0.6f, v0 = -0.35f - 0.4f * tv.NextFloat();
                for (int j = 0; j < 3; j++)
                {
                    float3 at = cp.At(math.clamp(u0 + (j % 2) * 0.09f - 0.04f, -0.9f, 0.9f), math.max(-0.92f, v0 + (j / 2) * 0.1f - 0.03f * j), 0f);
                    float3 n = math.normalizesafe(at - cp.C);
                    float rr = (0.006f + 0.003f * ((i + j) % 3)) * h;
                    b.Tube(at, at + n * rr * 0.8f, rr, rr * 0.6f, Hex(0xD8D0BE), Hex(0xF0E8D8), 6);
                    for (int k = 0; k < 4; k++)
                    {
                        float a = k * math.PI / 2f + 0.4f;
                        float3 u = math.normalizesafe(math.cross(n, new float3(0f, 1f, 0f))), v = math.cross(n, u);
                        float3 o = (u * math.cos(a) + v * math.sin(a)) * rr * 0.9f;
                        b.Tube(at + o, at + o * 0.65f + n * rr * 0.8f, rr * 0.12f, rr * 0.08f, Hex(0x847C70), Hex(0xA8A090), 3);
                    }


                    Bump(b, at + n * rr * 0.7f, n, rr * 0.35f, Hex(0xA8A090));
                }
            }


            // Ill health: a crack across the shell sealed with amber resin.
            if (spec.Health01 < 0.5f && tv.NextFloat() < 0.6f)
            {
                float3 prev = cp.At(side * 0.6f, 0.5f, 0.002f * h);
                for (int i = 1; i <= 4; i++)
                {
                    float3 next = cp.At(side * (0.6f - 0.12f * i) + ((i & 1) == 0 ? 0.05f : -0.05f), 0.5f - 0.2f * i, 0.002f * h);
                    b.Tube(prev, next, 0.003f * h, 0.003f * h, Hex(0x1A1614), Hex(0x1A1614), 4);
                    Bump(b, next, math.normalizesafe(next - cp.C), 0.006f * h, Hex(0xC88A2A));
                    prev = next;
                }
            }
        }
    }
}