using Cosmimera.Core.Random;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;


namespace Cosmimera.Bootstrap.Demo
{
    // Bare bones (骷髏): the anatomy that lets a skeleton read as one from across a square, and what a skeleton carries in
    // place of clothes (Q-A23 B: no garments, hats included). REQ: docs/design/characters.md#骷髏,
    // docs/design/npc-world-races.md#機械人 (細節：附加物件畫到認得出是什麼).
    public static partial class NpcMeshes
    {
        private static readonly int[] FlowerTones = { 0xF0A0B8, 0xF4F0E0, 0xF0D040, 0x8AA0F0 };


        // Old bone yellows; a skeleton's age is the years since it rose.
        private static Color BoneTone(in NpcSpec spec, in Look look) => Color.Lerp(look.Bone, Hex(0xC8B47E), 0.4f * math.saturate(spec.Age01));


        // A small knob or tooth as a four-sided cone: a Ball's minimum 8×5 grid, faceted, costs six times as much and a
        // crowd must stay under the vertex budget (NpcMeshesTests: < 30 000 per resident).
        private static void Bump(Fig f, float3 at, float3 up, float r, Color tone) =>
            f.Tube(at - up * (r * 0.4f), at + up * r, r, r * 0.35f, Shade(tone, 0.92f), Shade(tone, 1.12f), 4);


        // A flat round disc (coin, vertebra, bead) facing along `n`.
        private static void Disc(Fig f, float3 at, float3 n, float r, float thick, Color tone, int sides = 8) =>
            f.Tube(at - n * (thick * 0.5f), at + n * (thick * 0.5f), r, r, Shade(tone, 0.78f), Shade(tone, 1.04f), sides);


        // What this skeleton carries, decided once so the head and the body agree on it.
        private struct BonePlan
        {
            public int Side;
            public bool Ribbon, Region, Era, Broken, Mended;
            public int Cracks;
        }


        private static BonePlan PlanBones(in NpcSpec spec)
        {
            var v = new Pcg32(Salt ^ spec.Seed, 0x534B454Cul);
            var p = new BonePlan { Side = v.NextUInt(2) == 0 ? -1 : 1 };
            p.Ribbon = v.NextFloat() < 0.6f;
            p.Region = v.NextFloat() < 0.7f;
            p.Era = v.NextFloat() < 0.5f;
            bool frail = spec.Health01 < 0.5f;
            p.Broken = frail && v.NextFloat() < 0.5f;
            p.Mended = frail && v.NextFloat() < 0.6f;
            p.Cracks = (int)math.round(spec.Age01 * 2f + v.NextFloat() * 0.8f);
            return p;
        }


        // Ribcage half-width and half-depth: from the shoulders, so a broad skeleton has a broad cage.
        private static float CageW(in Rig r) => 0.8f * math.abs(r.ShoulderR.x - r.Chest.x);


        private static float CageZ(in Rig r, float y)
        {
            float t = math.saturate((y - r.Waist.y) / math.max(1e-4f, r.Chest.y - r.Waist.y));
            return math.lerp(r.Waist.z, r.Chest.z, t);
        }


        private static float RibY(in Rig r, int i) => math.lerp(r.Chest.y - 0.035f * r.H, math.lerp(r.Waist.y, r.Chest.y, 0.3f), i / 6f);


        // The front tip of a rib: the true ribs meet the breastbone, the last two float free at the flank.
        private static float3 RibFront(in Rig r, int i, int s)
        {
            float w = CageW(r), d = 0.7f * w, y = RibY(r, i);
            float z = CageZ(r, y);
            return i < 5 ? new float3(s * 0.022f * r.H, y - 0.05f * r.H, z + 0.95f * d) : new float3(s * 0.62f * w, y - 0.04f * r.H, z + 0.55f * d);
        }


        // Spine, rib basket, breastbone, collarbones, shoulder blades and pelvis: upgraded to chunky Supercell cartoon
        // bone blocks with cool-shadow vs warm-ivory contrast so ribs never vanish at 6-12 m.
        private static void Bones(Fig b, in NpcSpec spec, in Rig r, Color bone)
        {
            float h = r.H, w = CageW(r), d = 0.7f * w;
            Color dark = Color.Lerp(Shade(bone, 0.74f), Hex(0x6E7C94), 0.22f);
            Color pale = Shade(bone, 1.10f);
            BonePlan plan = PlanBones(spec);


            // Spine: a disc per vertebra on a gentle S, a spur behind each, the lumbar ones the stoutest.
            var spine = new[]
            {
                r.Hip + new float3(0f, 0.015f * h, -0.45f * d),
                r.Waist + new float3(0f, 0f, -0.35f * d),
                math.lerp(r.Waist, r.Chest, 0.6f) + new float3(0f, 0f, -0.95f * d),
                r.Chest + new float3(0f, 0f, -0.8f * d),
                r.Neck + new float3(0f, 0f, -0.15f * d),
                r.Head + new float3(0f, -0.75f * r.HeadR, -0.1f * r.HeadR),
            };
            for (int k = 0; k + 1 < spine.Length; k++)
            {
                b.Tube(spine[k], spine[k + 1], 0.0095f * h, 0.0085f * h, dark, dark, 6);
            }


            const int Discs = 16;
            for (int i = 0; i < Discs; i++)
            {
                float t = i / (float)(Discs - 1) * (spine.Length - 1);
                int k = math.min((int)t, spine.Length - 2);
                float3 at = math.lerp(spine[k], spine[k + 1], t - k);
                float3 up = math.normalizesafe(spine[k + 1] - spine[k]);
                float rad = math.lerp(0.022f, 0.0125f, i / (float)(Discs - 1)) * h;
                Disc(b, at, up, rad, 0.0125f * h, (i & 1) == 0 ? bone : pale, 6);
                b.Tube(at + new float3(0f, 0f, -rad * 0.6f), at + new float3(0f, -0.008f * h, -rad * 1.6f), 0.0055f * h, 0.0028f * h, dark, dark, 4);
            }


            // PA-22: Chunky Supercell cartoon ribs (width +41%, thickness +89%, tipShare 0.82) with cool rear shadow to
            // warm front ivory highlight, eliminating 6-12 m sub-pixel vanishing while reducing segment count (8 -> 6).
            Color ribBack = Color.Lerp(dark, bone, 0.35f);
            for (int i = 0; i < 7; i++)
            {
                float y = RibY(r, i), z = CageZ(r, y);
                float wi = w * (i == 0 ? 0.62f : i == 1 ? 0.8f : i == 2 ? 0.92f : i == 6 ? 0.88f : i == 5 ? 0.95f : 1f);
                var centre = new float3(0f, y, z);
                for (int s = -1; s <= 1; s += 2)
                {
                    float3 p0 = new float3(s * 0.012f * h, y, z - 0.85f * d);
                    float3 p2 = RibFront(r, i, s);
                    float3 p1 = new float3(s * 1.85f * wi, y + 0.01f * h, z - 0.1f * d);
                    if (plan.Broken && i == 4 && s == plan.Side)
                    {
                        float3 end = Fig.Bezier(p0, p1, p2, 0.6f);
                        b.Lock(p0, Fig.Bezier(p0, p1, p2, 0.3f), end, centre, 0.0155f * h, 0.0085f * h, ribBack, dark, 5, 4, 0.9f);
                        b.PrismFin(end + new float3(0f, 0.008f * h, 0f), end + new float3(0f, -0.007f * h, 0f),
                            end + new float3(0f, 0.001f * h, 0.014f * h), 0.0045f * h, dark);
                        continue;
                    }


                    b.Lock(p0, p1, p2, centre, 0.0155f * h, 0.0085f * h, ribBack, i < 5 ? pale : dark, 6, 4, 0.82f);
                }
            }


            // PA-22: Breastbone upgraded to chunky chamfered BevelSlab blocks catching crisp chest highlights.
            float yTop = RibY(r, 0), yLow = RibY(r, 4);
            float3 top = new float3(0f, yTop + 0.006f * h, CageZ(r, yTop) + 0.97f * d);
            float3 low = new float3(0f, yLow - 0.05f * h, CageZ(r, yLow) + 0.97f * d);
            b.BevelSlab(top + new float3(-0.022f * h, 0f, 0f), top + new float3(0.022f * h, 0f, 0f), 0.019f * h, 0.013f * h, pale, 0.26f);
            b.BevelSlab(top, low, 0.029f * h, 0.013f * h, bone, 0.26f);
            b.Tube(low, low + new float3(0f, -0.024f * h, -0.004f * h), 0.0085f * h, 0.003f * h, bone, dark, 5);


            for (int s = -1; s <= 1; s += 2)
            {
                float3 shoulder = s < 0 ? r.ShoulderL : r.ShoulderR;
                // Collarbone: stout sculpted bar from the breastbone out to the shoulder.
                float3 inner = top + new float3(s * 0.015f * h, 0.008f * h, 0f);
                float3 tip = shoulder + new float3(-s * 0.012f * h, 0.012f * h, 0.008f * h);
                float3 mid = math.lerp(inner, tip, 0.45f) + new float3(0f, 0.008f * h, 0.018f * h);
                b.Tube(inner, mid, 0.0105f * h, 0.009f * h, bone, bone, 6);
                b.Tube(mid, tip, 0.009f * h, 0.0115f * h, bone, pale, 6);


                // PA-22: Solid PrismFin scapula + BevelSlab ridge replacing zero-thickness Panel on the back.
                float zb = CageZ(r, yTop) - 1.02f * d;
                float3 a = new float3(s * 0.035f * h, yTop + 0.005f * h, zb);
                float3 o = new float3(s * 0.85f * math.abs(shoulder.x), yTop + 0.012f * h, zb + 0.35f * d);
                float3 c = new float3(s * 0.05f * h, yTop - 0.11f * h, zb + 0.08f * d);
                b.PrismFin(a, c, o, 0.006f * h, bone);
                b.BevelSlab(math.lerp(a, c, 0.25f) + new float3(0f, 0f, -0.005f * h), shoulder + new float3(-s * 0.01f * h, 0.005f * h, -0.012f * h),
                    0.009f * h, 0.011f * h, pale, 0.24f);
            }


            // Pelvis: two stout flaring hip blades, sacrum between them at the back, bold pubic arch in front.
            for (int s = -1; s <= 1; s += 2)
            {
                // Blades seen nearly edge-on from the front, as on a real pelvis: face-on they read as two discs.
                float3 n = math.normalize(new float3(s * 0.8f, 0f, 0.6f));
                float3 ax = math.normalize(math.cross(new float3(0f, 1f, 0f), n)) * 0.042f * h;
                float3 ay = math.normalize(math.cross(n, ax)) * 0.036f * h;
                float3 blade = r.Hip + new float3(s * 0.58f * w, 0.045f * h, -0.25f * d);
                b.Ellipsoid(blade, ax, ay, n * 0.011f * h, dark, 8, 5);
                b.Lock(blade - ax * 0.95f + ay * 0.2f, blade + ay * 1.25f, blade + ax * 0.95f + ay * 0.2f, blade - ay,
                    0.0115f * h, 0.011f * h, pale, pale, 6, 4, 1f);
                float3 socket = s < 0 ? r.HipL : r.HipR;
                b.Ball(socket, new float3(0.023f * h), pale, 8, 5);
                float3 pubis = new float3(0f, r.Hip.y - 0.045f * h, r.Hip.z + 0.7f * d);
                b.Tube(socket + new float3(-s * 0.01f * h, -0.015f * h, 0.3f * d), pubis, 0.012f * h, 0.0095f * h, bone, dark, 6);
                b.Tube(r.Hip + new float3(s * 0.62f * w, 0.0f, 0.2f * d), socket + new float3(0f, 0.01f * h, 0.15f * d), 0.0105f * h, 0.0105f * h, bone, bone, 6);
            }


            b.Ball(r.Hip + new float3(0f, 0.015f * h, -0.55f * d), new float3(0.034f * h, 0.048f * h, 0.018f * h), dark, 8, 5);
        }


        // A leg, foot and arm of bare bones: stout cartoon shafts with knobbed ends, two bones below the knee and elbow,
        // a kneecap, and a foot of heel and five toes instead of the shoe wedge the fleshed get.
        private static void BoneLimbs(Fig b, in NpcSpec spec, in Rig r, in Look look, int s, Color bone)
        {
            float h = r.H;
            Color dark = Color.Lerp(Shade(bone, 0.76f), Hex(0x6E7C94), 0.20f), pale = Shade(bone, 1.10f);
            float3 hip = s < 0 ? r.HipL : r.HipR, knee = s < 0 ? r.KneeL : r.KneeR, ankle = s < 0 ? r.AnkleL : r.AnkleR;
            b.Leg = s;
            b.Ball(hip + new float3(s * 0.022f * h, -0.012f * h, 0f), new float3(0.014f * h), bone, 8, 5);
            b.Tube(hip, knee + new float3(0f, 0.02f * h, 0f), 0.0135f * h, 0.0115f * h, bone, dark, 7);
            b.Ball(knee + new float3(0f, 0.012f * h, 0f), new float3(0.020f * h, 0.016f * h, 0.018f * h), pale, 8, 5);
            Bump(b, knee + new float3(0f, 0.004f * h, 0.014f * h), new float3(0f, 0f, 1f), 0.011f * h, pale);
            Disc(b, knee - new float3(0f, 0.012f * h, 0f), new float3(0f, 1f, 0f), 0.017f * h, 0.0095f * h, bone, 6);
            b.Tube(knee - new float3(0f, 0.012f * h, 0f), ankle, 0.0135f * h, 0.010f * h, bone, dark, 7);
            b.Tube(knee + new float3(s * 0.014f * h, -0.02f * h, -0.006f * h), ankle + new float3(s * 0.013f * h, 0f, -0.004f * h), 0.0068f * h, 0.0055f * h, dark, dark, 5);
            Bump(b, ankle + new float3(-s * 0.006f * h, 0f, 0f), new float3(-s, 0f, 0f), 0.0085f * h, pale);
            Bump(b, ankle + new float3(s * 0.01f * h, -0.002f * h, -0.004f * h), new float3(s, 0f, 0f), 0.0075f * h, pale);


            b.Leg = 2 * s;
            b.Ball(new float3(ankle.x, 0.012f * h, ankle.z - 0.012f * h), new float3(0.014f * h, 0.013f * h, 0.018f * h), bone, 8, 5);
            b.Ball(new float3(ankle.x, 0.02f * h, ankle.z + 0.012f * h), new float3(0.018f * h, 0.011f * h, 0.020f * h), bone, 8, 5);
            for (int k = 0; k < 5; k++)
            {
                float spread = (k - 2) * s;
                float3 root = new float3(ankle.x + spread * 0.005f * h, 0.017f * h, ankle.z + 0.024f * h);
                float3 ball = new float3(ankle.x + spread * 0.009f * h, 0.006f * h, ankle.z + 0.068f * h);
                float rad = (k == 0 ? 0.0055f : 0.0040f) * h;
                b.Tube(root, ball, rad, rad * 0.9f, bone, pale, 4);
                b.Tube(ball, ball + new float3(spread * 0.002f * h, -0.002f * h, (k == 0 ? 0.024f : 0.018f) * h), rad * 0.85f, rad * 0.6f, bone, dark, 4);
            }


            b.Leg = 0;
            b.Zone = s < 0 ? ZoneArmL : ZoneArmR;
            float3 shoulder = s < 0 ? r.ShoulderL : r.ShoulderR, elbow = s < 0 ? r.ElbowL : r.ElbowR, hand = s < 0 ? r.HandL : r.HandR;
            b.Tube(shoulder, elbow, 0.012f * h, 0.0105f * h, bone, dark, 7);
            b.Ball(elbow, new float3(0.0155f * h, 0.013f * h, 0.014f * h), pale, 8, 5);
            float3 along = math.normalizesafe(hand - elbow, new float3(0f, -1f, 0f));
            float3 across = math.normalizesafe(math.cross(along, new float3(0f, 0f, 1f)), new float3(1f, 0f, 0f));
            b.Tube(elbow + across * (0.0065f * h), hand + across * (0.0075f * h), 0.0072f * h, 0.0065f * h, bone, dark, 5);
            b.Tube(elbow - across * (0.0055f * h), hand - across * (0.0065f * h), 0.0065f * h, 0.0070f * h, bone, dark, 5);
            Disc(b, hand - along * (0.006f * h), along, 0.011f * h, 0.0095f * h, pale, 6);
            Hand(b, spec, r, look, hand, math.lerp(elbow, hand, 0.75f), s, bone, (s < 0 ? r.Left : r.Right) == ArmPose.Hang);
            b.Ball(shoulder, new float3(0.020f * h), pale, 8, 5);
            b.Zone = ZoneDefault;
        }


        // A point on the cranium (head radii: x right, y up, front on +z or the back), lifted just proud of the bone.
        private static float3 SkullAt(float3 c, float hr, in Face f, float x, float y, bool front = true, float lift = 0.015f)
        {
            var rad = new float3(0.92f * f.SkullW, f.SkullH, 0.97f * f.SkullD);
            float u = math.clamp(x / rad.x, -0.98f, 0.98f), v = math.clamp(y / rad.y, -0.98f, 0.98f);
            float wz = math.sqrt(math.max(0.0004f, 1f - u * u - v * v)) * (front ? 1f : -1f);
            var p = new float3(u * rad.x, v * rad.y, wz * rad.z);
            float3 n = math.normalizesafe(new float3(u / rad.x, v / rad.y, wz / rad.z));
            return c + (p + n * lift) * hr;
        }


        // PA-22: The face of a skull upgraded to bold Supercell cartoon bone blocks: chunky brow ridge, faceted
        // cheekbones, 6 crisp bevelled ivory teeth, and a strong chamfered jaw/chin with cool bone shadow contrast.
        private static void SkullFace(Fig b, float3 c, float hr, in Face f, Color bone, bool open)
        {
            Color dark = Color.Lerp(Shade(bone, 0.72f), Hex(0x6E7C94), 0.24f);
            Color highlight = Shade(bone, 1.12f);
            Color tooth = Color.Lerp(bone, Hex(0xFAF6EC), 0.58f), hole = Hex(0x120E14);
            float front = 0.97f * f.SkullD;
            // Chunky sculpted brow block (4-sided bevelled ridge).
            b.Lock(c + new float3(-0.64f, 0.30f, 0.72f * front) * hr, c + new float3(0f, 0.37f, 1.20f * front) * hr, c + new float3(0.64f, 0.30f, 0.72f * front) * hr,
                c, 0.105f * hr, 0.075f * hr, highlight, bone, 6, 4, 1f);
            for (int s = -1; s <= 1; s += 2)
            {
                // Chunky Supercell zygomatic arch / cheekbone block catching front-top light over cool recess shadow.
                b.Lock(c + new float3(s * 0.30f, -0.22f, 0.84f * front) * hr, c + new float3(s * 0.68f, -0.19f, 0.70f * front) * hr,
                    c + new float3(s * 0.82f, -0.12f, 0.35f * front) * hr, c, 0.125f * hr, 0.085f * hr, highlight, dark, 6, 4, 0.92f);
                // The nose: two dark halves either side of a thin septum.
                float3 n0 = SkullAt(c, hr, f, s * 0.11f, -0.13f), n1 = SkullAt(c, hr, f, s * 0.012f, -0.08f), n2 = SkullAt(c, hr, f, s * 0.015f, -0.33f);
                b.Panel(n0, n1, n2, hole);
            }


            b.Ball(c + new float3(0f, -0.38f, 0.62f * front) * hr, new float3(0.46f, 0.21f, 0.38f) * hr, bone, 10, 5);
            float jo = open ? -0.14f : 0f;
            // 6 chunky bevelled cartoon teeth per arch instead of 8 thin slabs so the grin reads crisply at 6-12 m.
            for (int i = 0; i < 6; i++)
            {
                float a = math.lerp(-0.92f, 0.92f, i / 5f);
                b.BevelSlab(c + new float3(math.sin(a) * 0.34f, -0.43f, 0.63f * front + math.cos(a) * 0.34f) * hr,
                    c + new float3(math.sin(a) * 0.34f, -0.57f, 0.63f * front + math.cos(a) * 0.35f) * hr, 0.115f * hr, 0.075f * hr, tooth, 0.24f);
                b.BevelSlab(c + new float3(math.sin(a) * 0.31f, -0.69f + jo, 0.61f * front + math.cos(a) * 0.31f) * hr,
                    c + new float3(math.sin(a) * 0.31f, -0.57f + jo, 0.61f * front + math.cos(a) * 0.32f) * hr, 0.108f * hr, 0.072f * hr, tooth, 0.24f);
            }


            float3 chin = c + new float3(0f, -0.74f + jo, 0.88f * front) * hr;
            for (int s = -1; s <= 1; s += 2)
            {
                float3 angle = c + new float3(s * 0.54f, -0.52f + jo, 0.12f) * hr;
                b.Lock(angle, c + new float3(s * 0.48f, -0.75f + jo, 0.74f * front) * hr, chin, c + new float3(0f, -0.4f, 0.3f) * hr,
                    0.16f * hr, 0.095f * hr, bone, highlight, 6, 4, 1f);
                b.Tube(angle, c + new float3(s * 0.62f, -0.1f, 0.02f) * hr, 0.095f * hr, 0.07f * hr, bone, dark, 6);
            }


            // Chunky chamfered cartoon chin block (replaces small Ball, sharper silhouette and fewer vertices).
            b.BevelSlab(chin + new float3(0f, -0.09f, 0f) * hr, chin + new float3(0f, 0.11f, 0f) * hr, 0.36f * hr, 0.18f * hr, highlight, 0.26f);
        }


        // A hairline crack zig-zagging down the cranium from `x` at the crown.
        private static void SkullCrack(Fig b, float3 c, float hr, in Face f, float x)
        {
            float3 prev = SkullAt(c, hr, f, x, 0.85f, true, 0.01f);
            for (int i = 1; i <= 4; i++)
            {
                float3 next = SkullAt(c, hr, f, x + ((i & 1) == 0 ? -0.06f : 0.08f) + 0.03f * i, 0.85f - 0.13f * i, true, 0.01f);
                b.Tube(prev, next, 0.018f * hr, 0.014f * hr, Hex(0x3A3430), Hex(0x3A3430), 4);
                prev = next;
            }
        }


        // A small five-petalled flower facing `facing`, with a yellow heart.
        private static void Flower(Fig b, float3 at, float3 facing, float size, Color petal)
        {
            float3 n = math.normalizesafe(facing, new float3(0f, 0f, 1f));
            float3 u = math.normalizesafe(math.cross(n, new float3(0.2f, 1f, 0.1f)));
            float3 v = math.cross(n, u);
            for (int k = 0; k < 5; k++)
            {
                float a = k * math.PI * 0.4f;
                float3 dir = u * math.cos(a) + v * math.sin(a), side = u * math.cos(a + 1.57f) + v * math.sin(a + 1.57f);
                b.Panel(at, at + (dir + side * 0.45f) * size, at + dir * size * 1.1f + n * 0.1f * size, petal);
                b.Panel(at, at + dir * size * 1.1f + n * 0.1f * size, at + (dir - side * 0.45f) * size, Shade(petal, 0.92f));
            }


            b.Ball(at + n * 0.15f * size, new float3(0.3f * size), Hex(0xE8B020), 8, 5);
        }


        // A five-armed starfish lying on a surface that faces `n`: tapering arms curled down onto it from a raised centre,
        // a pale knob on each arm so the shape reads as an animal and not a painted star.
        private static void Starfish(Fig b, float3 at, float3 n, float size, Color tone)
        {
            n = math.normalizesafe(n, new float3(0f, 0f, 1f));
            float3 u = math.normalizesafe(math.cross(n, new float3(0.2f, 1f, 0.1f)), new float3(1f, 0f, 0f));
            float3 v = math.cross(n, u);
            for (int k = 0; k < 5; k++)
            {
                float a = k * math.PI * 0.4f + 0.3f;
                float3 dir = u * math.cos(a) + v * math.sin(a);
                b.Tube(at, at + dir * size - n * 0.15f * size, 0.3f * size, 0.06f * size, tone, Shade(tone, 1.1f), 4);
                Bump(b, at + dir * 0.5f * size + n * 0.12f * size, n, 0.06f * size, Shade(tone, 1.25f));
            }


            b.Ellipsoid(at, u * 0.3f * size, v * 0.3f * size, n * 0.15f * size, tone, 6, 3);
        }


        // The draped loop of a necklace from one side of the neck round the collarbones to the other.
        private static float3 Necklace(in Rig r, float t)
        {
            float w = CageW(r), d = 0.7f * w, y = RibY(r, 0);
            float z = CageZ(r, y);
            float3 l = new float3(-0.035f * r.H, r.Neck.y - 0.01f * r.H, r.Neck.z + 0.01f * r.H);
            float3 rr = new float3(0.035f * r.H, r.Neck.y - 0.01f * r.H, r.Neck.z + 0.01f * r.H);
            float3 low = new float3(0f, y - 0.11f * r.H, z + 1.25f * d);
            return Fig.Bezier(l, low, rr, t);
        }


        // Region growth, era goods and wear on the body (the skull's share is SkeletonHeadTrappings).
        private static void SkeletonTrappings(Fig b, Fig glow, in NpcSpec spec, in Rig r, in Look look)
        {
            BonePlan plan = PlanBones(spec);
            var tv = new Pcg32(Salt ^ spec.Seed, 0x534B5452ul);
            int side = plan.Side;
            float h = r.H, w = CageW(r), d = 0.7f * w;
            float3 shoulder = side < 0 ? r.ShoulderL : r.ShoulderR, elbow = side < 0 ? r.ElbowL : r.ElbowR, hand = side < 0 ? r.HandL : r.HandR;


            // Town colour: a ribbon tied round the upper arm bone, a knot and two swallow-tailed ends hanging from it.
            if (plan.Ribbon)
            {
                b.Zone = side < 0 ? ZoneArmL : ZoneArmR;
                float3 at = math.lerp(shoulder, elbow, 0.45f);
                b.Tube(at + new float3(0f, 0.008f * h, 0f), at - new float3(0f, 0.008f * h, 0f), 0.0125f * h, 0.0125f * h, look.Accent, Shade(look.Accent, 0.85f), 8);
                float3 knot = at + new float3(side * 0.013f * h, 0f, 0.004f * h);
                Bump(b, knot, new float3(side, 0f, 0f), 0.007f * h, Shade(look.Accent, 0.9f));
                for (int k = -1; k <= 1; k += 2)
                {
                    float3 end = knot + new float3(side * 0.012f * h, -0.055f * h, k * 0.012f * h);
                    float3 wide = new float3(0f, 0f, 0.006f * h);
                    b.Panel(knot, end + wide, end + new float3(0f, 0.01f * h, 0f), look.Accent);
                    b.Panel(knot, end + new float3(0f, 0.01f * h, 0f), end - wide, Shade(look.Accent, 0.9f));
                }
                b.Zone = ZoneDefault;
            }


            if (plan.Region)
            {
                switch (look.PieceRegion)
                {
                    case ArchRegion.Verdant:
                    {
                        // A flowering vine climbing the spine and out through the ribs.
                        Color vine = Hex(0x3A5A22), leaf = Hex(0x5A9A34);
                        Color petal = Hex(FlowerTones[tv.NextUInt((uint)FlowerTones.Length)]);
                        float3 prev = r.Hip + new float3(0f, 0.02f * h, -0.3f * d);
                        for (int i = 1; i <= 10; i++)
                        {
                            float t = i / 10f, a = t * math.PI * 4f;
                            float y = math.lerp(r.Hip.y + 0.02f * h, RibY(r, 1), t);
                            float3 at = new float3(math.cos(a) * 0.03f * h, y, CageZ(r, y) - 0.6f * d + math.sin(a) * 0.03f * h);
                            if (i >= 7)
                            {
                                // Out through the gaps toward the front.
                                at = math.lerp(at, new float3(side * 0.7f * w, y, CageZ(r, y) + 0.4f * d), (i - 6) / 4f);
                            }


                            b.Tube(prev, at, 0.0045f * h, 0.0045f * h, vine, vine, 5);
                            float3 dir = math.normalizesafe(new float3(math.cos(a + 1f), 0.6f, math.sin(a + 1f)));
                            float3 wide = math.normalizesafe(math.cross(dir, new float3(0f, 1f, 0f))) * 0.008f * h;
                            b.Panel(at, at + dir * 0.016f * h + wide, at + dir * 0.03f * h, leaf);
                            b.Panel(at, at + dir * 0.03f * h, at + dir * 0.016f * h - wide, Shade(leaf, 0.85f));
                            if (i >= 8)
                            {
                                Flower(b, at + new float3(0f, 0.012f * h, 0.006f * h), new float3(side * 0.3f, 0.3f, 1f), 0.014f * h, petal);
                            }


                            prev = at;
                        }


                        break;
                    }
                    case ArchRegion.Lava:
                    {
                        // An ember lodged in the ribcage where a heart was, coals round it; the shins charred black with
                        // the glow showing through cracks in the char.
                        float3 heart = new float3(side * 0.15f * w, math.lerp(RibY(r, 2), RibY(r, 3), 0.5f), CageZ(r, RibY(r, 2)) + 0.1f * d);
                        glow.Ball(heart, new float3(0.024f * h, 0.028f * h, 0.022f * h), Hex(0xFF7A30), 8, 5);
                        glow.Ball(heart + new float3(0f, 0f, 0.012f * h), new float3(0.012f * h), Hex(0xFFD070), 8, 5);
                        for (int k = 0; k < 4; k++)
                        {
                            float a = k * 1.57f + 0.4f;
                            Bump(b, heart + new float3(math.cos(a) * 0.024f * h, -0.02f * h, math.sin(a) * 0.02f * h), new float3(0f, 1f, 0f), 0.009f * h, Hex(0x2A2220));
                        }


                        for (int s = -1; s <= 1; s += 2)
                        {
                            float3 knee = s < 0 ? r.KneeL : r.KneeR, ankle = s < 0 ? r.AnkleL : r.AnkleR;
                            b.Leg = s;
                            float3 top = math.lerp(knee, ankle, 0.35f);
                            // Char deepens toward the ground over the bone's own shaft, not a sleeve round it.
                            b.Tube(top, ankle, 0.0115f * h, 0.0085f * h, Color.Lerp(BoneTone(spec, look), Hex(0x2A2420), 0.35f), Hex(0x1A1614), 7);
                            for (int k = 0; k < 3; k++)
                            {
                                float3 a0 = math.lerp(top, ankle, 0.35f + 0.2f * k) + new float3(s * 0.004f * h, 0f, 0.0115f * h);
                                glow.Tube(a0, a0 + new float3(-s * 0.005f * h, -0.02f * h, 0.001f * h), 0.0022f * h, 0.0012f * h, Hex(0xFF7A30), Hex(0xFFB040), 4);
                            }
                        }


                        b.Leg = 0;
                        break;
                    }
                    case ArchRegion.Ice:
                    {
                        // Icicles from the rib ends and the collarbones, frost in tufts on the shoulders.
                        Color ice = Hex(0xCFE8F4);
                        for (int s = -1; s <= 1; s += 2)
                        {
                            for (int i = 2; i < 7; i += 2)
                            {
                                float3 at = RibFront(r, i, s) + new float3(s * 0.01f * h, -0.004f * h, 0f);
                                float len = (0.03f + 0.012f * ((i + s + 4) % 3)) * h;
                                glow.Tube(at, at - new float3(0f, len, 0f), 0.005f * h, 0.0004f * h, ice, Hex(0xF4FBFF), 5);
                            }


                            float3 sh = s < 0 ? r.ShoulderL : r.ShoulderR;
                            for (int k = 0; k < 4; k++)
                            {
                                Bump(b, sh + new float3(-s * k * 0.01f * h, 0.01f * h, (k - 1.5f) * 0.006f * h), new float3(0f, 1f, 0f), 0.008f * h, Hex(0xEAF4FA));
                            }
                        }


                        break;
                    }
                    case ArchRegion.Storm:
                    {
                        // Copper wire wound round the forearm, a spark crackling at its loose end.
                        b.Zone = side < 0 ? ZoneArmL : ZoneArmR;
                        glow.Zone = side < 0 ? ZoneArmL : ZoneArmR;
                        Color copper = Hex(0xB87333);
                        float3 a0 = math.lerp(elbow, hand, 0.15f), a1 = math.lerp(elbow, hand, 0.8f);
                        float3 along = math.normalizesafe(a1 - a0);
                        float3 u = math.normalizesafe(math.cross(along, new float3(0f, 0f, 1f))), v = math.cross(along, u);
                        float3 prev = a0 + u * 0.016f * h;
                        for (int i = 1; i <= 24; i++)
                        {
                            float t = i / 24f, a = t * math.PI * 12f;
                            float3 at = math.lerp(a0, a1, t) + (u * math.cos(a) + v * math.sin(a)) * 0.016f * h;
                            b.Tube(prev, at, 0.0022f * h, 0.0022f * h, copper, Shade(copper, 0.85f), 4);
                            prev = at;
                        }


                        float3 loose = prev + new float3(side * 0.02f * h, -0.012f * h, 0.01f * h);
                        b.Tube(prev, loose, 0.0022f * h, 0.0018f * h, copper, copper, 4);
                        glow.Ball(loose, new float3(0.006f * h), Hex(0xE0F0FF), 8, 5);
                        for (int k = 0; k < 3; k++)
                        {
                            float a = k * 2.1f;
                            glow.Tube(loose, loose + new float3(math.cos(a), math.sin(a), 0.4f) * 0.014f * h, 0.0016f * h, 0.0004f * h, Hex(0xC0E0FF), Hex(0xFFFFFF), 3);
                        }


                        b.Zone = ZoneDefault;
                        glow.Zone = ZoneDefault;
                        break;
                    }
                    case ArchRegion.Crystal:
                    {
                        // Crystal grown out of the bone at one shoulder and the opposite hip.
                        Color tone = Color.Lerp(look.Glow, Hex(0xB080F0), 0.5f);
                        float3 sh = shoulder + new float3(-side * 0.02f * h, 0.012f * h, 0f);
                        Shard(b, glow, sh, sh + new float3(side * 0.02f * h, 0.07f * h, -0.01f * h), 0.012f * h, tone);
                        Shard(b, glow, sh + new float3(-side * 0.02f * h, 0f, 0.005f * h), sh + new float3(-side * 0.01f * h, 0.05f * h, 0.02f * h), 0.009f * h, tone);
                        Shard(b, glow, sh + new float3(side * 0.01f * h, -0.005f * h, -0.01f * h), sh + new float3(side * 0.045f * h, 0.035f * h, -0.02f * h), 0.008f * h, tone);
                        float3 hp = r.Hip + new float3(-side * 0.62f * w, 0.07f * h, -0.15f * d);
                        Shard(b, glow, hp, hp + new float3(-side * 0.04f * h, 0.05f * h, -0.01f * h), 0.01f * h, tone);
                        Shard(b, glow, hp + new float3(0f, 0f, 0.01f * h), hp + new float3(-side * 0.01f * h, 0.04f * h, 0.03f * h), 0.007f * h, tone);
                        break;
                    }
                    case ArchRegion.Ocean:
                    {
                        // Barnacles crusted on both shins up to where the tide reached, each with its dark mouth so it
                        // reads as a shell, not a fleck; a branch of red coral grown from one hip bone.
                        Color crust = Hex(0xD8D0C0), mouth = Hex(0x3A3632);
                        for (int s = -1; s <= 1; s += 2)
                        {
                            float3 knee = s < 0 ? r.KneeL : r.KneeR, ankle = s < 0 ? r.AnkleL : r.AnkleR;
                            b.Leg = s;
                            for (int k = 0; k < 5; k++)
                            {
                                float a = k * 2.3f + s;
                                var radial = new float3(math.cos(a), 0f, math.abs(math.sin(a)) + 0.3f);
                                radial = math.normalizesafe(radial);
                                float3 at = math.lerp(knee, ankle, 0.45f + 0.1f * k) + radial * 0.011f * h;
                                Bump(b, at, radial, 0.006f * h, crust);
                                b.Ball(at + radial * 0.006f * h, new float3(0.0022f * h), mouth, 4, 2);
                            }
                        }


                        b.Leg = 0;
                        Color coral = Hex(0xE05A4A);
                        float3 root = (side < 0 ? r.HipL : r.HipR) + new float3(side * 0.02f * h, 0.05f * h, 0f);
                        float3 crown = root + new float3(side * 0.03f * h, 0.08f * h, 0.01f * h);
                        b.Tube(root, crown, 0.005f * h, 0.0025f * h, coral, Shade(coral, 1.1f), 5);
                        for (int k = 0; k < 3; k++)
                        {
                            float3 fork = math.lerp(root, crown, 0.35f + 0.25f * k);
                            float lean = (k & 1) == 0 ? 1f : -0.6f;
                            float3 twig = fork + new float3(side * (0.015f + 0.005f * k) * lean * h, 0.03f * h, (k - 1) * 0.008f * h);
                            b.Tube(fork, twig, 0.003f * h, 0.0015f * h, coral, Shade(coral, 1.1f), 4);
                        }


                        break;
                    }
                    case ArchRegion.Gale:
                    {
                        // A girdle of shell disc beads slung on the pelvis, white with a red-ochre bead every fourth, and
                        // two short strands hanging at the front.
                        float3 g = r.Hip + new float3(0f, 0.035f * h, -0.15f * d);
                        float rx = 0.78f * w, rz = 0.72f * d + 0.01f * h;
                        Color cord = Hex(0x5A3A22), white = Hex(0xF0E8D8), ochre = Hex(0xA04A2A);
                        b.Hoop(g, rx, 0.0018f * h, cord, rz);
                        for (int i = 0; i < 14; i++)
                        {
                            float a = math.PI * (0.1f + 0.8f * i / 13f);
                            var radial = new float3(math.cos(a) * rx, 0f, math.sin(a) * rz);
                            float3 tangent = math.normalizesafe(new float3(-math.sin(a) * rx, 0f, math.cos(a) * rz));
                            Disc(b, g + radial, tangent, 0.0055f * h, 0.004f * h, i % 4 == 0 ? ochre : white, 6);
                        }


                        for (int s = -1; s <= 1; s += 2)
                        {
                            float3 top = g + new float3(s * 0.3f * rx, 0f, rz * 0.95f);
                            for (int k = 1; k <= 4; k++)
                            {
                                Disc(b, top - new float3(0f, 0.012f * h * k, 0f), new float3(0f, 1f, 0f), 0.0045f * h, 0.004f * h, k == 4 ? ochre : white, 6);
                            }
                        }


                        break;
                    }
                    case ArchRegion.Radiant:
                    {
                        // A marigold garland over one shoulder, across the ribs to the other hip, the heads threaded close in
                        // orange and gold, a red tassel at its low end.
                        float3 from = shoulder + new float3(0f, 0.012f * h, 0f);
                        float3 to = (side < 0 ? r.HipR : r.HipL) + new float3(0f, 0.04f * h, 0.3f * d);
                        float y = RibY(r, 3);
                        var mid = new float3(0f, y, CageZ(r, y) + 1.05f * d);
                        for (int i = 0; i <= 13; i++)
                        {
                            float3 at = Fig.Bezier(from, mid, to, i / 13f);
                            b.Ball(at, new float3(0.011f * h), (i & 1) == 0 ? Hex(0xF08A20) : Hex(0xF0B830), 6, 3);
                        }


                        b.Tube(to, to - new float3(0f, 0.04f * h, 0f), 0.004f * h, 0.002f * h, Hex(0xC8302A), Hex(0xC8302A), 5);
                        break;
                    }
                    case ArchRegion.Metropolis:
                    {
                        // A data cable threaded in and out of the ribs down one side, a moulded plug on its end and a status
                        // light on the plug: the city's one lit thing on a skeleton.
                        Color cable = Hex(0x2A2E36), shell = Hex(0xD8DCE0);
                        float3 prev = shoulder + new float3(-side * 0.01f * h, -0.01f * h, 0.3f * d);
                        for (int i = 0; i < 6; i++)
                        {
                            float3 at = RibFront(r, i, side) + new float3(side * 0.03f * h * (1 - (i & 1)), 0f, ((i & 1) == 0 ? 0.008f : -0.012f) * h);
                            b.Tube(prev, at, 0.0028f * h, 0.0028f * h, cable, cable, 5);
                            prev = at;
                        }


                        float3 plug = prev + new float3(side * 0.01f * h, -0.03f * h, 0.004f * h);
                        b.Tube(prev, plug, 0.0028f * h, 0.0028f * h, cable, cable, 5);
                        b.Tube(plug, plug - new float3(0f, 0.022f * h, 0f), 0.006f * h, 0.005f * h, shell, Shade(shell, 0.85f), 6);
                        for (int k = -1; k <= 1; k += 2)
                        {
                            float3 pin = plug - new float3(k * 0.002f * h, 0.022f * h, 0f);
                            b.Slab(pin, pin - new float3(0f, 0.006f * h, 0f), 0.0015f * h, 0.001f * h, Hex(0xC8A040));
                        }


                        glow.Ball(plug + new float3(0f, -0.008f * h, 0.006f * h), new float3(0.0025f * h), Hex(RegionGlow[(int)ArchRegion.Metropolis]), 4, 2);
                        break;
                    }
                }
            }


            if (plan.Era)
            {
                switch (spec.Era)
                {
                    case ArchEra.Primal:
                    case ArchEra.Mercantile:
                    {
                        // Primal: beads on a cord with a fang at the middle. Mercantile: coins, each rimmed and stamped.
                        bool coins = spec.Era == ArchEra.Mercantile;
                        Color cord = Hex(0x5A3A22), gold = Hex(0xE8BA44);
                        float3 prev = Necklace(r, 0f);
                        for (int i = 1; i <= 12; i++)
                        {
                            float3 at = Necklace(r, i / 12f);
                            b.Tube(prev, at, 0.0015f * h, 0.0015f * h, cord, cord, 3);
                            prev = at;
                        }


                        for (int i = 1; i < 10; i++)
                        {
                            float3 at = Necklace(r, i / 10f) + new float3(0f, -0.002f * h, 0.002f * h);
                            if (coins)
                            {
                                var face = new float3(0f, 0f, 1f);
                                Disc(b, at, face, 0.011f * h, 0.003f * h, Shade(gold, 0.7f));
                                Disc(b, at + face * 0.002f * h, face, 0.0085f * h, 0.002f * h, gold);
                                Disc(b, at + face * 0.0035f * h, face, 0.0032f * h, 0.0015f * h, Shade(gold, 1.15f), 4);
                            }
                            else if (i == 5)
                            {
                                b.Lock(at, at + new float3(0.004f * h, -0.02f * h, 0.006f * h), at + new float3(-0.002f * h, -0.042f * h, 0.002f * h), at + new float3(0f, -0.02f * h, -0.05f * h),
                                    0.007f * h, 0.006f * h, Hex(0xF0E8D0), Hex(0xD8CCA8), 5, 5);
                            }
                            else
                            {
                                Disc(b, at, math.normalizesafe(Necklace(r, i / 10f + 0.01f) - at), (i & 1) == 0 ? 0.0065f * h : 0.005f * h, 0.008f * h,
                                    (i & 1) == 0 ? Hex(0xA04A2A) : Hex(0x3A8A8A), 6);
                            }
                        }


                        break;
                    }
                    case ArchEra.Industrial:
                    {
                        // A brass identity tag wired to the breastbone, rows of stamped marks on it.
                        Color brass = Hex(0xCFA03A);
                        float y = RibY(r, 2);
                        float3 at = new float3(0f, y - 0.045f * h, CageZ(r, y) + 0.97f * d + 0.012f * h);
                        b.Tube(at + new float3(0f, 0.02f * h, -0.006f * h), at + new float3(0f, 0.016f * h, 0f), 0.0015f * h, 0.0015f * h, Hex(0x6A6A70), Hex(0x6A6A70), 3);
                        Plate(b, at, 0.04f * h, 0.026f * h, h, brass, true);
                        for (int row = 0; row < 2; row++)
                        {
                            for (int k = 0; k < 4; k++)
                            {
                                float3 m = at + new float3((k - 1.5f) * 0.007f * h, (0.5f - row) * 0.009f * h, 0.0075f * h);
                                b.Slab(m - new float3(0f, 0.0025f * h, 0f), m + new float3(0f, 0.0025f * h, 0f), 0.0035f * h, 0.002f * h, Shade(brass, 0.45f));
                            }
                        }


                        break;
                    }
                    case ArchEra.Ancient:
                    {
                        // Gold armlets on both upper arm bones, each a band between two beaded rims.
                        Color gold = Hex(0xE8BA44);
                        for (int s = -1; s <= 1; s += 2)
                        {
                            b.Zone = s < 0 ? ZoneArmL : ZoneArmR;
                            float3 sh = s < 0 ? r.ShoulderL : r.ShoulderR, el = s < 0 ? r.ElbowL : r.ElbowR;
                            float3 a = math.lerp(sh, el, 0.3f), e = math.lerp(sh, el, 0.4f);
                            b.Tube(a, e, 0.012f * h, 0.012f * h, gold, Shade(gold, 0.85f), 8);
                            // Raised rims at both edges: the band reads as worked gold, not a yellow smear.
                            b.Hoop(a, 0.013f * h, 0.0025f * h, Shade(gold, 1.15f));
                            b.Hoop(e, 0.013f * h, 0.0025f * h, Shade(gold, 1.15f));
                        }


                        b.Zone = ZoneDefault;
                        break;
                    }
                    case ArchEra.Wasteland:
                    {
                        // A rebar splint lashed to the shin with wire, a nut at each end.
                        float3 knee = side < 0 ? r.KneeL : r.KneeR, ankle = side < 0 ? r.AnkleL : r.AnkleR;
                        float3 off = new float3(side * 0.012f * h, 0f, 0.012f * h);
                        float3 a = math.lerp(knee, ankle, 0.1f) + off, e = math.lerp(knee, ankle, 0.9f) + off;
                        b.Leg = side;
                        b.Tube(a, e, 0.004f * h, 0.004f * h, Hex(0x7A4A2A), Hex(0x6A3A22), 6);
                        b.Ball(a, new float3(0.0065f * h, 0.004f * h, 0.0065f * h), Hex(0x5A5A60), 6, 5);
                        b.Ball(e, new float3(0.0065f * h, 0.004f * h, 0.0065f * h), Hex(0x5A5A60), 6, 5);
                        for (int k = 0; k < 3; k++)
                        {
                            float3 at = math.lerp(knee, ankle, 0.25f + 0.25f * k) + off * 0.5f;
                            for (int turn = 0; turn < 2; turn++)
                            {
                                b.Hoop(at + new float3(0f, turn * 0.004f * h, 0f), 0.019f * h, 0.0015f * h, Hex(0x8A8A90), 0.017f * h);
                            }
                        }


                        b.Leg = 0;
                        break;
                    }
                }
            }


            // Age: hairline cracks on the long bones. Ill health: a forearm bound to a stick splint with twine.
            for (int i = 0; i < plan.Cracks; i++)
            {
                int s = (i & 1) == 0 ? side : -side;
                bool leg = i < 2;
                float3 a0 = leg ? (s < 0 ? r.HipL : r.HipR) : (s < 0 ? r.ShoulderL : r.ShoulderR);
                float3 a1 = leg ? (s < 0 ? r.KneeL : r.KneeR) : (s < 0 ? r.ElbowL : r.ElbowR);
                float rad = (leg ? 0.0105f : 0.009f) * h;
                b.Leg = leg ? s : 0;
                b.Zone = leg ? ZoneDefault : (s < 0 ? ZoneArmL : ZoneArmR);
                float3 prev = math.lerp(a0, a1, 0.35f) + new float3(0f, 0f, rad);
                for (int k = 1; k <= 3; k++)
                {
                    float3 next = math.lerp(a0, a1, 0.35f + 0.08f * k) + new float3(((k & 1) == 0 ? -0.5f : 0.5f) * rad, 0f, rad * 0.95f);
                    b.Tube(prev, next, 0.0016f * h, 0.0012f * h, Hex(0x3A3430), Hex(0x3A3430), 4);
                    prev = next;
                }
            }


            b.Leg = 0;
            b.Zone = ZoneDefault;
            if (plan.Mended)
            {
                b.Zone = side < 0 ? ZoneArmR : ZoneArmL;
                float3 el = side < 0 ? r.ElbowR : r.ElbowL, hd = side < 0 ? r.HandR : r.HandL;
                float3 out_ = new float3(-side * 0.012f * h, 0f, 0.006f * h);
                b.Tube(math.lerp(el, hd, 0.1f) + out_, math.lerp(el, hd, 0.85f) + out_, 0.0045f * h, 0.004f * h, Hex(0x8A6A42), Hex(0x6A5032), 5);
                for (int k = 0; k < 3; k++)
                {
                    float3 at = math.lerp(el, hd, 0.25f + 0.25f * k) + out_ * 0.5f;
                    b.Hoop(at, 0.02f * h, 0.0022f * h, Hex(0xC8A870), 0.016f * h);
                    b.Hoop(at + new float3(0f, 0.005f * h, 0f), 0.02f * h, 0.0022f * h, Hex(0xB89860), 0.016f * h);
                }
                b.Zone = ZoneDefault;
            }
        }


        // The skull's share of the trappings: moss, frost, a lightning scar, crystal, a candle; a wreath, circlet,
        // monocle or implant by era.
        private static void SkeletonHeadTrappings(Fig b, Fig glow, in NpcSpec spec, in Rig r, in Look look, float3 c, float hr, in Face f)
        {
            BonePlan plan = PlanBones(spec);
            var tv = new Pcg32(Salt ^ spec.Seed, 0x534B4844ul);
            int side = plan.Side;
            float top = f.SkullH * hr;
            if (plan.Region)
            {
                switch (look.PieceRegion)
                {
                    case ArchRegion.Verdant:
                    {
                        // Moss on the crown: a cushion of small tufts in two greens.
                        for (int k = 0; k < 6; k++)
                        {
                            float a = k * 2.4f, rr = 0.15f + 0.22f * ((k * 7) % 5) / 4f;
                            float3 at = SkullAt(c, hr, f, side * 0.15f + math.cos(a) * rr, 0.72f + math.sin(a) * rr * 0.4f, k % 3 != 0, 0.02f);
                            b.Ball(at, new float3(0.09f, 0.06f, 0.09f) * hr, (k & 1) == 0 ? Hex(0x4A7A2A) : Hex(0x6A9A3A), 8, 5);
                        }


                        break;
                    }
                    case ArchRegion.Ice:
                    {
                        // A frost cap on the crown and icicles from the jaw.
                        b.Ball(c + new float3(0f, 0.45f * f.SkullH, 0f) * hr, new float3(0.86f * f.SkullW, 0.6f * f.SkullH, 0.92f * f.SkullD) * hr, Hex(0xEAF4FA), 12, 6, 0.35f);
                        for (int k = -2; k <= 2; k++)
                        {
                            float3 at = c + new float3(k * 0.14f, -0.8f, 0.78f * f.SkullD - math.abs(k) * 0.06f) * hr;
                            glow.Tube(at, at - new float3(0f, (0.22f + 0.08f * ((k + 2) % 2)) * hr, 0f), 0.045f * hr, 0.004f * hr, Hex(0xCFE8F4), Hex(0xF4FBFF), 5);
                        }


                        break;
                    }
                    case ArchRegion.Storm:
                    {
                        // A lightning scar: a branching figure burned into the bone, still faintly lit.
                        Color lit = Hex(0x9AD0FF);
                        float x = side * 0.35f, y = 0.8f;
                        float3 prev = SkullAt(c, hr, f, x, y, true, 0.01f);
                        for (int i = 1; i <= 5; i++)
                        {
                            float nx = x + side * 0.1f * i + ((i & 1) == 0 ? -0.05f : 0.05f), ny = y - 0.16f * i;
                            float3 next = SkullAt(c, hr, f, nx, ny, true, 0.01f);
                            glow.Tube(prev, next, 0.02f * hr, 0.016f * hr, lit, lit, 4);
                            float3 twig = SkullAt(c, hr, f, nx - side * 0.12f, ny - 0.06f, true, 0.01f);
                            glow.Tube(next, twig, 0.012f * hr, 0.006f * hr, lit, lit, 4);
                            prev = next;
                        }


                        break;
                    }
                    case ArchRegion.Crystal:
                    {
                        Color tone = Color.Lerp(look.Glow, Hex(0xB080F0), 0.5f);
                        float3 foot = SkullAt(c, hr, f, -side * 0.6f, 0.55f, false, 0f);
                        Shard(b, glow, foot, foot + new float3(-side * 0.25f, 0.4f, -0.1f) * hr, 0.08f * hr, tone);
                        Shard(b, glow, foot + new float3(0f, -0.05f, 0.08f) * hr, foot + new float3(-side * 0.35f, 0.15f, 0.05f) * hr, 0.06f * hr, tone);
                        break;
                    }
                    case ArchRegion.Twilight:
                    {
                        // A candle stuck to the crown: wax pooled and run down the bone, a lit flame.
                        Color wax = Hex(0xF6ECD0);
                        float3 foot = c + new float3(side * 0.15f * hr, top * 0.96f, 0f);
                        b.Ball(foot, new float3(0.2f, 0.06f, 0.2f) * hr, Shade(wax, 0.95f), 10, 5);
                        b.Tube(foot, foot + new float3(0f, 0.45f * hr, 0f), 0.09f * hr, 0.085f * hr, Shade(wax, 0.88f), Shade(wax, 1.08f), 8);
                        b.Tube(foot + new float3(0f, 0.45f * hr, 0f), foot + new float3(0f, 0.52f * hr, 0f), 0.012f * hr, 0.01f * hr, Hex(0x1A1614), Hex(0x1A1614), 4);
                        glow.Ball(foot + new float3(0f, 0.6f * hr, 0f), new float3(0.05f, 0.1f, 0.05f) * hr, Hex(0xFFB040), 8, 5);
                        glow.Ball(foot + new float3(0f, 0.57f * hr, 0f), new float3(0.025f, 0.05f, 0.025f) * hr, Hex(0xFFF0C0), 8, 5);
                        for (int k = 0; k < 3; k++)
                        {
                            float x = side * 0.15f + (k - 1) * 0.14f;
                            float3 a0 = SkullAt(c, hr, f, x, 0.85f, true, 0.02f), a2 = SkullAt(c, hr, f, x + 0.02f, 0.85f - 0.2f - 0.1f * k, true, 0.02f);
                            b.Lock(a0, (a0 + a2) * 0.5f, a2, c, 0.05f * hr, 0.03f * hr, wax, wax, 4, 5, 0.8f);
                        }


                        break;
                    }
                    case ArchRegion.Ocean:
                    {
                        // A starfish clinging to the side of the cranium.
                        float3 at = SkullAt(c, hr, f, side * 0.55f, 0.4f, true, 0.04f);
                        Starfish(b, at, at - c, 0.32f * hr, Hex(0xE0703A));
                        break;
                    }
                    case ArchRegion.Gale:
                    {
                        // A thong round the crown and an ostrich plume standing in it at the back, its tip bent downwind.
                        float y = 0.55f * f.SkullH;
                        float ring = math.sqrt(1f - 0.55f * 0.55f);
                        b.Hoop(c + new float3(0f, y, 0f) * hr, 0.95f * f.SkullW * ring * hr, 0.03f * hr, Hex(0x6A4A2A), 0.99f * f.SkullD * ring * hr);
                        float3 foot = c + new float3(side * 0.35f * f.SkullW, y, -0.85f * f.SkullD * ring) * hr;
                        float3 p1 = foot + new float3(side * 0.05f, 0.7f, -0.1f) * hr, p2 = foot + new float3(side * 0.55f, 1.15f, -0.25f) * hr;
                        Color plume = Hex(0xF0ECE4), dark = Hex(0x3A3430);
                        float3 prev = foot;
                        for (int i = 1; i <= 8; i++)
                        {
                            float t = i / 8f;
                            float3 at = Fig.Bezier(foot, p1, p2, t);
                            b.Tube(prev, at, 0.012f * hr, 0.008f * hr, plume, plume, 3);
                            float3 along = math.normalizesafe(at - prev);
                            float3 across = math.normalizesafe(math.cross(along, new float3(0f, 0f, 1f)), new float3(1f, 0f, 0f));
                            float len = (0.18f + 0.1f * math.sin(t * math.PI)) * hr;
                            Color tone = i >= 7 ? dark : plume;
                            b.Panel(prev, at, at + across * len - along * 0.05f * hr, tone);
                            b.Panel(prev, at, at - across * len - along * 0.05f * hr, Shade(tone, 0.92f));
                            prev = at;
                        }


                        break;
                    }
                    case ArchRegion.Radiant:
                    {
                        // PA-22: Gilt sun disc upgraded to chunky chamfered metallic BevelSlab ring blocks and
                        // alternating BevelSlab + PrismFin rays with warm gold vs cool bone-shadow bronze contrast
                        // (fewer vertices than the old 16+12+1 tubes and far bolder 6-12 m readability).
                        Color gilt = Hex(0xE8BA44);
                        Color giltHi = Shade(gilt, 1.12f);
                        Color coolBronze = Color.Lerp(Shade(gilt, 0.58f), Hex(0x586882), 0.30f);
                        float3 o = c + new float3(0f, 0.15f, -1.15f * f.SkullD) * hr;
                        float rad = 1.2f * f.SkullW * hr;
                        for (int k = 0; k < 12; k++)
                        {
                            float a0 = k * math.PI / 6f, a1 = (k + 1) * math.PI / 6f;
                            float3 p0 = o + new float3(math.cos(a0), math.sin(a0), 0f) * rad;
                            float3 p1 = o + new float3(math.cos(a1), math.sin(a1), 0f) * rad;
                            b.BevelSlab(p0, p1, 0.135f * hr, 0.095f * hr, (k & 1) == 0 ? giltHi : gilt, 0.28f);
                        }


                        // Cool-shadowed inner bronze ring anchors the warm gilt halo behind the cranium.
                        float innerRad = rad * 0.84f;
                        for (int k = 0; k < 6; k++)
                        {
                            float a0 = k * math.PI / 3f, a1 = (k + 1) * math.PI / 3f;
                            float3 p0 = o + new float3(math.cos(a0) * innerRad, math.sin(a0) * innerRad, -0.025f * hr);
                            float3 p1 = o + new float3(math.cos(a1) * innerRad, math.sin(a1) * innerRad, -0.025f * hr);
                            b.BevelSlab(p0, p1, 0.085f * hr, 0.065f * hr, coolBronze, 0.24f);
                        }


                        for (int k = 0; k < 12; k++)
                        {
                            float a = k * math.PI / 6f + math.PI / 12f;
                            var dir = new float3(math.cos(a), math.sin(a), 0f);
                            var tang = new float3(-dir.y, dir.x, 0f);
                            float3 rBase = o + dir * (rad * 1.02f);
                            if ((k & 1) == 0)
                            {
                                b.BevelSlab(rBase, o + dir * (rad * 1.48f), 0.115f * hr, 0.075f * hr, giltHi, 0.30f);
                            }
                            else
                            {
                                b.PrismFin(rBase - tang * (0.065f * hr), rBase + tang * (0.065f * hr),
                                    o + dir * (rad * 1.32f), 0.045f * hr, gilt);
                            }
                        }


                        b.BevelSlab(SkullAt(c, hr, f, 0f, 0.15f, false, 0f), o, 0.09f * hr, 0.09f * hr, coolBronze, 0.24f);
                        break;
                    }
                    case ArchRegion.Metropolis:
                    {
                        // An earpiece in the ear hole with a microphone boom to the jaw, a status light on the cup: the same
                        // piece a living townsperson wears.
                        Color dark = Hex(0x2A2E36);
                        float3 cup = c + new float3(side * 0.95f * f.SkullW, -0.05f, 0.05f) * hr;
                        b.Ball(cup, new float3(0.12f, 0.2f, 0.18f) * hr, dark, 8, 5);
                        float3 mic = c + new float3(side * 0.42f, -0.62f, 0.75f * f.SkullD) * hr;
                        b.Tube(cup + new float3(0f, -0.08f, 0.08f) * hr, mic, 0.025f * hr, 0.02f * hr, dark, dark, 4);
                        b.Ball(mic, new float3(0.05f) * hr, Shade(dark, 1.2f), 6, 3);
                        glow.Ball(cup + new float3(side * 0.12f, 0.06f, 0f) * hr, new float3(0.03f) * hr, Hex(RegionGlow[(int)ArchRegion.Metropolis]), 4, 2);
                        break;
                    }
                }
            }


            if (plan.Era)
            {
                Color gold = Hex(0xE8BA44);
                switch (spec.Era)
                {
                    case ArchEra.Agrarian:
                    {
                        // A plaited straw wreath at the brow, wheat ears and small flowers tucked into it.
                        float y = 0.32f * f.SkullH;
                        float ring = math.sqrt(1f - 0.32f * 0.32f);
                        b.Hoop(c + new float3(0f, y, 0f) * hr, 0.95f * f.SkullW * ring * hr, 0.05f * hr, Hex(0xC8A050), 0.99f * f.SkullD * ring * hr);
                        b.Hoop(c + new float3(0f, y + 0.05f, 0f) * hr, 0.92f * f.SkullW * ring * hr, 0.035f * hr, Hex(0xB08840), 0.96f * f.SkullD * ring * hr);
                        Color petal = Hex(FlowerTones[tv.NextUInt((uint)FlowerTones.Length)]);
                        for (int k = 0; k < 6; k++)
                        {
                            float a = math.PI * 0.5f + (k - 2.5f) * 0.45f;
                            var radial = new float3(math.cos(a) * 0.95f * f.SkullW, 0f, math.sin(a) * 0.99f * f.SkullD) * ring;
                            float3 at = c + (new float3(0f, y + 0.04f, 0f) + radial * 1.04f) * hr;
                            if ((k & 1) == 0)
                            {
                                float3 tip = at + (math.normalizesafe(radial) * 0.12f + new float3(0f, 0.25f, 0f)) * hr;
                                b.Tube(at, tip, 0.012f * hr, 0.01f * hr, Hex(0xA08838), Hex(0xA08838), 4);
                                b.Ellipsoid(tip, new float3(0.05f, 0f, 0f) * hr, new float3(0f, 0.11f, 0f) * hr, new float3(0f, 0f, 0.05f) * hr, Hex(0xE0B850), 8, 5);
                            }
                            else
                            {
                                Flower(b, at, radial, 0.1f * hr, petal);
                            }
                        }


                        break;
                    }
                    case ArchEra.Ancient:
                    {
                        // A gold circlet with a stone set at the brow.
                        float y = 0.42f * f.SkullH, ring = math.sqrt(1f - 0.42f * 0.42f);
                        b.Hoop(c + new float3(0f, y, 0f) * hr, 0.95f * f.SkullW * ring * hr, 0.04f * hr, gold, 0.99f * f.SkullD * ring * hr);
                        float3 gem = c + new float3(0f, y + 0.02f, 0.99f * f.SkullD * ring + 0.04f) * hr;
                        b.Ball(gem, new float3(0.1f, 0.12f, 0.04f) * hr, Shade(gold, 0.8f), 8, 5);
                        glow.Ball(gem + new float3(0f, 0f, 0.025f * hr), new float3(0.065f, 0.085f, 0.035f) * hr, look.Accent, 8, 5);
                        break;
                    }
                    case ArchEra.Steampunk:
                    {
                        // A brass monocle ringing one socket, a glint on its glass, its chain down to the collarbone.
                        float3 at = c + new float3(side * 0.38f, 0.05f, 0.97f * f.SkullD + 0.02f) * hr;
                        float3 prev = at + new float3(0.27f, 0f, 0f) * hr;
                        for (int k = 1; k <= 12; k++)
                        {
                            float a = k * math.PI / 6f;
                            float3 next = at + new float3(math.cos(a) * 0.27f, math.sin(a) * 0.29f, 0f) * hr;
                            b.Tube(prev, next, 0.03f * hr, 0.03f * hr, Hex(0xCFA03A), Hex(0x9E7628), 5);
                            prev = next;
                        }


                        glow.Panel(at + new float3(-0.12f, 0.16f, 0.01f) * hr, at + new float3(-0.04f, 0.18f, 0.01f) * hr, at + new float3(-0.16f, 0.06f, 0.01f) * hr, Hex(0xF4F8FF));
                        float3 hang = at + new float3(side * 0.27f, -0.05f, 0f) * hr;
                        float3 end = Necklace(r, side < 0 ? 0.3f : 0.7f);
                        float3 dip = (hang + end) * 0.5f + new float3(0f, -0.04f * r.H, 0.01f * r.H);
                        for (int k = 0; k < 8; k++)
                        {
                            float3 l0 = Fig.Bezier(hang, dip, end, k / 8f), l1 = Fig.Bezier(hang, dip, end, (k + 1) / 8f);
                            b.Tube(l0, l1, 0.002f * r.H, 0.0012f * r.H, Hex(0xCFA03A), Hex(0x8A6828), 4);
                        }


                        break;
                    }
                    case ArchEra.Future:
                    {
                        // An implant at the temple: a ring with a lit lens, a lit seam running back over the crown.
                        float3 at = SkullAt(c, hr, f, side * 0.86f * f.SkullW, 0.1f, true, 0f) + new float3(side * 0.02f, 0f, -0.25f) * hr;
                        var axis = new float3(side, 0f, 0f);
                        b.Ellipsoid(at, new float3(0f, 0.16f, 0f) * hr, new float3(0f, 0f, 0.16f) * hr, axis * 0.05f * hr, Hex(0x3A4048), 10, 5);
                        glow.Ellipsoid(at + axis * 0.04f * hr, new float3(0f, 0.09f, 0f) * hr, new float3(0f, 0f, 0.09f) * hr, axis * 0.03f * hr, look.Glow, 10, 5);
                        float3 prev = at + new float3(0f, 0.1f, -0.05f) * hr;
                        for (int k = 1; k <= 4; k++)
                        {
                            float3 next = SkullAt(c, hr, f, side * (0.8f - 0.12f * k), 0.3f + 0.12f * k, false, 0.01f);
                            glow.Tube(prev, next, 0.018f * hr, 0.018f * hr, look.Glow, look.Glow, 4);
                            prev = next;
                        }


                        break;
                    }
                }
            }
        }
    }
}