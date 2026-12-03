using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public static partial class NpcMeshes
    {
        // ---- body ----------------------------------------------------------------------------------------------

        private static void Flesh(Fig b, Fig glow, in NpcSpec spec, in Traits t, in Rig r, in Look look)
        {
            Color skin = spec.Race == NpcRace.Skeleton ? BoneTone(spec, look) : look.Skin;
            Color dark = Shade(skin, 0.86f);
            bool bones = spec.Race == NpcRace.Skeleton;
            float foot = r.LegR * 1.15f;
            for (int s = -1; s <= 1; s += 2)
            {
                if (bones)
                {
                    BoneLimbs(b, spec, r, look, s, skin);
                    continue;
                }

                float3 hip = s < 0 ? r.HipL : r.HipR, knee = s < 0 ? r.KneeL : r.KneeR, ankle = s < 0 ? r.AnkleL : r.AnkleR;
                b.Leg = s;
                float3 thigh = math.lerp(hip, knee, 0.32f), calf = math.lerp(knee, ankle, 0.3f);
                b.Tube(hip, thigh, r.ThighR, r.ThighMidR, skin, skin, 7);
                b.Tube(thigh, knee, r.ThighMidR, r.KneeRad, skin, dark, 7);
                b.Tube(knee, calf, r.KneeRad, r.CalfR, dark, dark, 7);
                b.Tube(calf, ankle, r.CalfR, r.AnkleRad, dark, skin, 7);

                // Digitigrade races stand on a longer foot; everyone gets a wedge that reads as a shoe from above.
                float len = spec.Race == NpcRace.Werewolf || spec.Race == NpcRace.Avian || spec.Race == NpcRace.Lizardfolk ||
                            spec.Race == NpcRace.Dragonkin ? 2.6f : 2f;
                Color footTone = spec.Race == NpcRace.Avian ? Hex(0xE0A83A)
                    : spec.Race == NpcRace.Oxhead || spec.Race == NpcRace.Horseface ? Hex(0x2A2420) : dark;
                b.Leg = 2 * s;
                b.Ball(new float3(ankle.x, foot * 0.55f, ankle.z + foot * (len - 1.2f) * 0.5f),
                    new float3(foot * 0.95f, foot * 0.6f, foot * len * 0.6f), footTone, 7, 4, -0.5f);

                b.Leg = 0;
                b.Zone = s < 0 ? ZoneArmL : ZoneArmR;
                float3 shoulder = s < 0 ? r.ShoulderL : r.ShoulderR, elbow = s < 0 ? r.ElbowL : r.ElbowR, hand = s < 0 ? r.HandL : r.HandR;
                float3 upper = math.lerp(shoulder, elbow, 0.38f), fore = math.lerp(elbow, hand, 0.25f);
                b.Tube(shoulder, upper, r.UpperR, r.UpperMidR, skin, skin, 6);
                b.Tube(upper, elbow, r.UpperMidR, r.ElbowRad, skin, dark, 6);
                b.Tube(elbow, fore, r.ElbowRad, r.ForeR, dark, dark, 6);
                b.Tube(fore, hand, r.ForeR, r.WristR, dark, skin, 6);
                // A crabfolk's pincers (CrabBody) close round the wrist; fingers inside them only spend the vertex budget.
                if (spec.Race != NpcRace.Crabfolk)
                {
                    Hand(b, spec, r, look, hand, fore, s, skin, (s < 0 ? r.Left : r.Right) == ArmPose.Hang);
                }
                b.Ball(shoulder, new float3(r.ArmR * 1.3f), skin, 6, 4);
                b.Zone = ZoneDefault;
            }

            if (bones)
            {
                Bones(b, spec, r, skin);
            }
            else
            {
                float belly = r.Belly;
                b.Loft(new[]
                {
                    new Ring(r.Hip - new float3(0f, 0.03f * r.H, 0f), r.TrunkX * 0.82f, r.TrunkZ * 0.95f, dark),
                    new Ring(r.Waist, r.TrunkX * 0.8f * belly, r.TrunkZ * belly, skin),
                    new Ring(r.Chest - r.Fwd * (0.05f * r.H), r.TrunkX, r.TrunkZ * 1.08f, skin),
                    new Ring(r.Chest, r.TrunkX * 0.86f, r.TrunkZ * 0.9f, skin),
                }, 8, true, true);
            }

            if (!bones)
            {
                b.Zone = ZoneHead;
                b.Tube(r.Chest, r.Head, r.NeckR, r.NeckR * 0.9f, dark, skin, 6);
                b.Zone = ZoneDefault;
            }

            Tail(b, spec, r, look);
            Wings(b, glow, spec, r, look);
            WorldBody(b, glow, spec, r, look);
        }

        // A hand at the end of the forearm: a palm, four fingers and a thumb, or claws for the races that have them.
        // Hanging hands curl a little, hands that hold or reach close into a grip. Palms face the body when hanging, so
        // the thumbs point forward. REQ: user feedback 2026-11-25 (五指或爪子，視種族而定).
        private static void Hand(Fig b, in NpcSpec spec, in Rig r, in Look look, float3 wrist, float3 fore, int s, Color skin, bool hanging)
        {
            float u = r.ArmR;
            float3 along = math.normalizesafe(wrist - fore, new float3(0f, -1f, 0f));
            float3 across = math.normalizesafe(math.cross(along, new float3(1f, 0f, 0f)), new float3(0f, 0f, 1f));
            float3 palm = math.normalizesafe(math.cross(along, across)) * s;
            bool skeleton = spec.Race == NpcRace.Skeleton;
            bool clawed = spec.Race == NpcRace.Werewolf || spec.Race == NpcRace.Lizardfolk || spec.Race == NpcRace.Dragonkin ||
                          spec.Race == NpcRace.Demon || spec.Race == NpcRace.Avian || spec.Race == NpcRace.Mantid ||
                          spec.Race == NpcRace.Tengu;
            // Avian hands keep three long fingers and a thumb, like the wing hand they came from.
            int fingers = spec.Race == NpcRace.Avian ? 3 : 4;
            float curl = hanging ? 0.35f : 0.85f;
            float thick = skeleton ? 0.16f : spec.Race == NpcRace.Werewolf || spec.Race == NpcRace.Orc ? 0.27f : 0.22f;
            Color nail = spec.Race == NpcRace.Avian || spec.Race == NpcRace.Tengu ? Hex(0x3A3028) : spec.Race == NpcRace.Werewolf ? Hex(0x2A2420)
                : spec.Race == NpcRace.Automaton ? look.Metal : Shade(look.Bone, 0.9f);
            Color knuckle = Shade(skin, 0.92f);

            float3 palmC = wrist + along * (0.5f * u);
            if (skeleton)
            {
                // Bones only: the palm is a narrow plate, the gaps between fingers are the point.
                b.Ellipsoid(palmC, across * (0.55f * u), along * (0.5f * u), palm * (0.18f * u), skin);
            }
            else
            {
                b.Ellipsoid(palmC, across * (0.62f * u), along * (0.62f * u), palm * (0.34f * u), skin);
            }

            float[] length = fingers == 3 ? new[] { 1.05f, 1.15f, 1f } : new[] { 0.9f, 1f, 0.93f, 0.74f };
            var roots = new float3[fingers + 1];
            var mids = new float3[fingers + 1];
            var tips = new float3[fingers + 1];
            for (int i = 0; i < fingers; i++)
            {
                float k = i / (float)(fingers - 1);
                float3 root = wrist + along * (1.0f * u) + across * ((0.42f - 0.84f * k) * u) - palm * (0.04f * u);
                float reach = length[i] * u * (clawed ? 0.8f : 0.95f);
                // Curl bends each finger toward the palm along its length; the outer fingers fan slightly.
                float3 dir = math.normalize(along + across * ((0.5f - k) * 0.25f));
                float3 mid = root + dir * (reach * 0.55f) + palm * (reach * 0.25f * curl);
                float3 tip = root + dir * (reach * (1f - 0.35f * curl)) + palm * (reach * 0.75f * curl);
                b.Lock(root, mid, tip, root - palm * u, thick * u, thick * u, skin, knuckle, 3, 6, 0.9f);
                roots[i + 1] = root;
                mids[i + 1] = mid;
                tips[i + 1] = tip;
                if (clawed)
                {
                    float3 on = math.normalizesafe(tip - mid);
                    float3 hook = tip + on * (0.28f * u) + palm * (0.18f * u);
                    b.Lock(tip - on * (0.05f * u), (tip + hook) * 0.5f - palm * (0.05f * u), hook, tip - palm * u,
                        0.11f * u, 0.11f * u, nail, Shade(nail, 0.8f), 3, 5, 0.6f);
                }
            }

            // Thumb: from the heel of the palm, out to the front, then folding in across the fingers as the grip closes.
            float3 tRoot = wrist + along * (0.3f * u) + across * (0.5f * u) + palm * (0.08f * u);
            float3 tMid = tRoot + along * (0.4f * u) + across * (0.3f * u) + palm * (0.15f * u);
            float3 tTip = tMid + along * (0.35f * u) - across * (0.25f * curl * u) + palm * (0.25f * curl * u);
            b.Lock(tRoot, tMid, tTip, tRoot - palm * u, (thick + 0.03f) * u, (thick + 0.03f) * u, skin, knuckle, 3, 6, 0.9f);
            roots[0] = tRoot;
            mids[0] = tMid;
            tips[0] = tTip;
            if (spec.Race == NpcRace.Merfolk)
            {
                // Webbing between every pair of digits, thumb included, to two thirds of their length; its free edge dips
                // between the fingers so the hand still reads as five.
                Color web = Color.Lerp(skin, look.Accent, 0.4f);
                const int Rows = 4;
                for (int f = 0; f < fingers; f++)
                {
                    var pts = new float3[Rows * 3];
                    var tones = new Color[Rows * 3];
                    var backs = new Color[Rows * 3];
                    for (int i = 0; i < Rows; i++)
                    {
                        float t = i / (float)(Rows - 1) * 0.68f;
                        float3 p0 = Fig.Bezier(roots[f], mids[f], tips[f], t), p1 = Fig.Bezier(roots[f + 1], mids[f + 1], tips[f + 1], t);
                        float3 mid = (p0 + p1) * 0.5f - along * (0.18f * u * (i / (float)(Rows - 1)));
                        pts[i * 3] = p0;
                        pts[i * 3 + 1] = mid;
                        pts[i * 3 + 2] = p1;
                        for (int k = 0; k < 3; k++)
                        {
                            tones[i * 3 + k] = Shade(web, 1f - 0.12f * t);
                            backs[i * 3 + k] = Shade(web, 0.85f);
                        }
                    }

                    b.Sheet(pts, tones, Rows, 3, palm, backs);
                }
            }

            if (clawed)
            {
                float3 hook = tTip + math.normalizesafe(tTip - tMid) * (0.22f * u) + palm * (0.12f * u);
                b.Lock(tTip, (tTip + hook) * 0.5f, hook, tTip - palm * u, 0.1f * u, 0.1f * u, nail, Shade(nail, 0.8f), 3, 5, 0.6f);
            }
        }

        // A ray fin: a membrane along the base line from `a` to `b`, held out toward `outward` by evenly spaced darker
        // rays, its edge scalloped between ray tips and swept back toward `b`. A flat triangle read as cut card; the rays
        // and scallops are what read as a fish. Height swells to its peak a third of the way along and tapers at both ends.
        private static void Fin(Fig b, float3 a, float3 bEnd, float3 outward, float reach, int rays, Color tone)
        {
            float3 along = bEnd - a;
            float baseLength = math.length(along);
            if (baseLength < 1e-5f || reach < 1e-5f)
            {
                return;
            }

            float3 dir = math.normalizesafe(outward - along * (math.dot(outward, along) / (baseLength * baseLength)), new float3(0f, 1f, 0f));
            float3 side = math.normalizesafe(math.cross(along, dir), new float3(1f, 0f, 0f));
            int rows = rays * 2 + 1;
            const int Cols = 3;
            var pts = new float3[rows * Cols];
            var tones = new Color[rows * Cols];
            var backs = new Color[rows * Cols];
            Color ray = Shade(tone, 0.88f), skin = Shade(tone, 1.06f), edge = Retint(tone, 0f, 0.75f, 0.12f);
            for (int i = 0; i < rows; i++)
            {
                float t = i / (float)(rows - 1);
                bool onRay = (i & 1) == 0;
                float height = reach * math.max(0.15f, math.pow(math.sin(math.PI * math.min(1f, t * 0.85f + 0.08f)), 0.6f)) * (onRay ? 1f : 0.86f);
                float3 root = a + along * t;
                float3 sweep = along / baseLength * (height * 0.3f);
                pts[i * Cols] = root;
                pts[i * Cols + 1] = root + dir * (height * 0.55f) + sweep * 0.4f + side * (height * 0.05f);
                pts[i * Cols + 2] = root + dir * height + sweep;
                for (int k = 0; k < Cols; k++)
                {
                    Color c = onRay ? ray : k == Cols - 1 ? edge : skin;
                    tones[i * Cols + k] = c;
                    backs[i * Cols + k] = Shade(c, 0.88f);
                }
            }

            b.Sheet(pts, tones, rows, Cols, side, backs);
        }

        private static void Tail(Fig b, in NpcSpec spec, in Rig r, in Look look)
        {
            float root = r.TrunkZ * 0.8f;
            float3 from = r.Hip + new float3(0f, 0.02f * r.H, -root);
            switch (spec.Race)
            {
                case NpcRace.Lizardfolk:
                case NpcRace.Dragonkin:
                {
                    // Three segments sagging to just above the ground: weight behind the hips balances the long snout.
                    float thick = r.LegR * (spec.Race == NpcRace.Dragonkin ? 1.5f : 1.15f);
                    float3 a = from + new float3(0f, -0.1f * r.H, -0.16f * r.H);
                    float3 c = a + new float3(0.04f * r.H, -0.14f * r.H, -0.2f * r.H);
                    float3 d = new float3(c.x + 0.05f * r.H, math.max(0.04f, c.y - 0.08f * r.H), c.z - 0.2f * r.H);
                    // One smooth curve, round in section, so the joints between segments do not show as kinks.
                    b.Lock(from, a + (c - a) * 0.2f, c, from + new float3(1f, 0f, 0f), thick, thick, look.Skin, Shade(look.Skin, 0.88f), 5, 8, 0.75f);
                    b.Lock(c, (c + d) * 0.5f + new float3(0f, 0.01f * r.H, 0f), d, c + new float3(1f, 0f, 0f), thick * 0.56f, thick * 0.56f,
                        Shade(look.Skin, 0.88f), Shade(look.Skin, 0.8f), 4, 7);
                    break;
                }
                case NpcRace.Werewolf:
                {
                    float3 tip = from + new float3(0f, -0.12f * r.H, -0.3f * r.H);
                    b.Ball((from + tip) * 0.5f, new float3(r.LegR * 1.3f, 0.1f * r.H, 0.17f * r.H), Shade(look.Skin, 0.92f), 7, 5);
                    break;
                }
                case NpcRace.Demon:
                {
                    float3 a = from + new float3(0.05f * r.H, -0.2f * r.H, -0.2f * r.H);
                    float3 c = a + new float3(0.08f * r.H, 0.06f * r.H, -0.16f * r.H);
                    b.Lock(from, a, c, from + new float3(1f, 0f, 0f), r.ArmR * 0.55f, r.ArmR * 0.55f, look.Skin, Shade(look.Skin, 0.9f), 6, 6, 0.55f);
                    b.Panel(c + new float3(0f, 0.05f * r.H, 0f), c + new float3(0.03f * r.H, -0.03f * r.H, -0.05f * r.H),
                        c + new float3(-0.03f * r.H, -0.03f * r.H, 0.02f * r.H), Shade(look.Skin, 0.8f));
                    break;
                }
                case NpcRace.Avian:
                {
                    // A fanned train of tail feathers, the middle pair longest and on top.
                    Color tipTone = Color.Lerp(look.Skin, look.Hair, 0.55f);
                    for (int i = -3; i <= 3; i++)
                    {
                        float3 quill = from + new float3(i * 0.012f * r.H, 0.01f * r.H * (3 - math.abs(i)), 0f);
                        float3 tip = from + new float3(i * 0.055f * r.H, -0.15f * r.H + math.abs(i) * 0.012f * r.H, -0.26f * r.H + math.abs(i) * 0.03f * r.H);
                        b.Feather(quill, tip, new float3(0f, 0.6f, -0.4f), 0.03f * r.H, 0.8f, Shade(look.Skin, (i & 1) == 0 ? 0.86f : 0.95f), tipTone);
                    }

                    break;
                }
                case NpcRace.Merfolk:
                {
                    // Calf and forearm fins: the swimmer's silhouette without taking the legs away from someone who
                    // walks to market.
                    // Limb fins take the skin's colour toward the accent, the way a fish's fins are its body thinned out.
                    Color limbFin = Color.Lerp(look.Skin, look.Accent, 0.45f);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.Leg = s;
                        float3 knee = s < 0 ? r.KneeL : r.KneeR, ankle = s < 0 ? r.AnkleL : r.AnkleR;
                        float3 behind = new float3(0f, 0f, -r.CalfR * 0.8f);
                        Fin(b, math.lerp(knee, ankle, 0.08f) + behind, math.lerp(knee, ankle, 0.92f) + behind, new float3(s * 0.35f, -0.1f, -1f),
                            0.075f * r.H, 5, limbFin);
                        b.Leg = 0;
                        b.Zone = s < 0 ? ZoneArmL : ZoneArmR;
                        float3 elbow = s < 0 ? r.ElbowL : r.ElbowR, hand = s < 0 ? r.HandL : r.HandR;
                        float3 outer = new float3(s * r.ForeR * 0.8f, 0f, -r.ForeR * 0.5f);
                        Fin(b, math.lerp(elbow, hand, 0.12f) + outer, math.lerp(elbow, hand, 0.78f) + outer, new float3(s * 0.7f, 0f, -0.7f),
                            0.05f * r.H, 4, limbFin);
                        b.Zone = ZoneDefault;
                    }

                    break;
                }
                default:
                    WorldTail(b, spec, r, look, from);
                    break;
            }
        }

        private static void Wings(Fig b, Fig glow, in NpcSpec spec, in Rig r, in Look look)
        {
            float3 back = r.Chest + new float3(0f, -0.04f * r.H, -r.TrunkZ * 0.95f);
            switch (spec.Race)
            {
                case NpcRace.Angel:
                case NpcRace.Avian:
                case NpcRace.Tengu:
                {
                    // Folded as a resting bird holds them: the arm rises to a wrist above the shoulder, flight feathers
                    // hang from it in overlapping rows, coverts lie over their roots and a leading edge of down rounds the
                    // top. Each feather is cupped and curved, so the light picks out every row.
                    bool angel = spec.Race == NpcRace.Angel;
                    Color feather = angel ? Hex(0xF6F2E8) : look.Skin;
                    Color tipTone = angel ? Hex(0xFFFDF6) : Color.Lerp(look.Skin, look.Hair, 0.55f);
                    Color covert = angel ? Hex(0xEDE6D8) : Shade(look.Skin, 1.06f);
                    float span = (angel ? 0.3f : 0.19f) * r.H, drop = (angel ? 0.6f : 0.42f) * r.H;
                    float fw = (angel ? 0.075f : 0.056f) * r.H;
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 root = back + new float3(s * 0.05f * r.H, 0.02f * r.H, 0f);
                        float3 wrist = back + new float3(s * span, 0.15f * r.H, -0.09f * r.H);
                        float3 elbow = back + new float3(s * span * 0.55f, 0.02f * r.H, -0.05f * r.H);
                        // Folded wings lie along the back, turned a little outward: this is their outside.
                        float3 outside = math.normalize(new float3(s * 0.4f, 0.05f, -1f));
                        b.Lock(root, elbow + new float3(0f, 0.1f * r.H, 0f), wrist, back, r.ArmR * 1.25f, r.ArmR * 0.9f, Shade(covert, 0.95f), covert, 5, 6, 0.6f);

                        // Primaries from the wrist, longest; secondaries along the forearm, shorter toward the body.
                        const int Primaries = 6, Secondaries = 7;
                        for (int i = 0; i < Primaries + Secondaries; i++)
                        {
                            bool primary = i < Primaries;
                            float k = primary ? i / (float)(Primaries - 1) : (i - Primaries + 1) / (float)Secondaries;
                            float3 at = primary
                                ? math.lerp(wrist, math.lerp(wrist, elbow, 0.35f), k)
                                : math.lerp(math.lerp(wrist, elbow, 0.35f), root, k);
                            float reach = primary ? drop * (1f - 0.06f * k) : drop * (0.9f - 0.42f * k);
                            float fan = primary ? 0.12f - 0.06f * k : 0.04f * (1f - k);
                            float3 dir = math.normalize(new float3(s * fan, -1f, -0.18f + 0.1f * k));
                            float3 tip = at + dir * reach;
                            tip.y = math.max(tip.y, 0.08f * r.H);
                            float3 lift = outside * (0.0025f * r.H * (Primaries + Secondaries - i));
                            Color tone = Shade(feather, (i & 1) == 0 ? 1f : 0.94f);
                            b.Feather(at + lift, tip + lift, outside, primary ? fw * 0.95f : fw, primary ? 0.55f : 0.85f, tone, tipTone);
                        }

                        // Coverts: one row of short, broad feathers hiding where the flight feathers join the arm.
                        const int Coverts = 8;
                        for (int i = 0; i < Coverts; i++)
                        {
                            float k = i / (float)(Coverts - 1);
                            float3 at = math.lerp(wrist, root, k) + new float3(0f, 0.01f * r.H, 0f);
                            float3 tip = at + math.normalize(new float3(s * 0.05f, -1f, -0.12f)) * drop * (0.3f - 0.08f * k);
                            float3 lift = outside * (0.045f * r.H + 0.002f * r.H * i);
                            b.Feather(at + lift, tip + lift, outside, fw * 1.1f, 0.9f, Shade(covert, (i & 1) == 0 ? 1f : 0.95f), covert);
                        }
                    }

                    break;
                }
                case NpcRace.Demon:
                case NpcRace.Dragonkin:
                {
                    // Membrane between three fingers; a dragonkin's are too small to fly on, a demon's are not.
                    // The membrane sags between curved finger bones and its trailing edge is cut in scallops from tip
                    // to tip; a hooked thumb claw marks the wrist. Flat triangles between straight sticks read as paper.
                    float size = (spec.Race == NpcRace.Demon ? 0.46f : 0.3f) * r.H;
                    Color membrane = Shade(look.Skin, 0.62f), finger = Shade(look.Skin, 0.8f);
                    Color vein = Shade(look.Skin, 0.5f);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 outside = math.normalize(new float3(s * 0.45f, 0.1f, -1f));
                        // The wrist sits out to the side at shoulder height, so from the front the wings flare past the
                        // shoulders; a high wrist behind the head made a tent of the two membranes.
                        float3 elbow = back + new float3(s * size * 0.38f, size * 0.12f, -size * 0.15f);
                        float3 wrist = back + new float3(s * size * 0.8f, size * 0.42f, -size * 0.32f);
                        float bone = r.ArmR * 0.75f;
                        b.Lock(back, elbow, wrist, back - outside, bone, bone, finger, finger, 4, 6, 0.6f);
                        float3 claw = wrist + new float3(s * size * 0.06f, size * 0.12f, size * 0.02f);
                        b.Lock(wrist, claw + new float3(0f, 0.03f * size, 0f), claw + new float3(s * size * 0.03f, -0.02f * size, 0.05f * size),
                            wrist, bone * 0.7f, bone * 0.7f, finger, Hex(0x2A2224), 3, 5);

                        // Finger tips, outermost first, ending with the edge that runs back down to the body.
                        var tips = new float3[5];
                        var bends = new float3[5];
                        tips[0] = wrist + new float3(s * size * 0.32f, size * 0.22f, -size * 0.06f);
                        for (int i = 0; i < 3; i++)
                        {
                            tips[i + 1] = wrist + new float3(s * size * (0.6f - 0.32f * i), -size * (0.42f + 0.36f * i), -size * (0.22f + 0.05f * i));
                        }

                        float3 hip = back + new float3(s * size * 0.08f, -size * 0.55f, 0f);
                        tips[4] = hip;
                        for (int i = 0; i < 5; i++)
                        {
                            // Bones bow outward from the straight line to the tip, like a hand spread against wind.
                            bends[i] = math.lerp(wrist, tips[i], 0.5f) + outside * (0.06f * size) + new float3(s * 0.04f * size, 0.04f * size, 0f);
                            if (i < 4)
                            {
                                b.Lock(wrist, bends[i], tips[i], wrist - outside, bone * 0.55f, bone * 0.55f, finger, Shade(finger, 0.85f), 4, 5);
                            }
                        }

                        // Panel -1 is the leading membrane between the arm and the top finger; without it the wedge
                        // over the wrist showed as a hole. Scallops stay shallow: deep ones between tips read as tears.
                        const int Rows = 5, Cols = 5;
                        for (int f = -1; f < 4; f++)
                        {
                            var pts = new float3[Rows * Cols];
                            var tones = new Color[Rows * Cols];
                            var backs = new Color[Rows * Cols];
                            float3 edgeMid = ((f < 0 ? back : tips[f]) + tips[f + 1]) * 0.5f;
                            float scallop = f < 0 ? 0.12f : f == 3 ? 0.04f : 0.07f;
                            for (int i = 0; i < Rows; i++)
                            {
                                float t = i / (float)(Rows - 1);
                                float3 l0 = f < 0 ? Fig.Bezier(wrist, elbow, back, t) : Fig.Bezier(wrist, bends[f], tips[f], t);
                                float3 l1 = f + 1 == 4 ? math.lerp(back, hip, t) : Fig.Bezier(wrist, bends[f + 1], tips[f + 1], t);
                                for (int k = 0; k < Cols; k++)
                                {
                                    float v = k / (float)(Cols - 1);
                                    float belly = 4f * v * (1f - v);
                                    float3 p = math.lerp(l0, l1, v)
                                               + (wrist - edgeMid) * (scallop * belly * t * t)
                                               - outside * (0.05f * size * belly * math.sin(math.PI * t));
                                    pts[i * Cols + k] = p;
                                    // Darker where it is stretched thin between bones, darkest along the veins at the bones.
                                    Color c = Color.Lerp(membrane, vein, (1f - belly) * 0.35f);
                                    tones[i * Cols + k] = c;
                                    backs[i * Cols + k] = Shade(c, 0.8f);
                                }
                            }

                            b.Sheet(pts, tones, Rows, Cols, outside, backs);
                        }

                        // Where every bone leaves the wrist the panels meet at a point and twist; a fan over the first
                        // stretch of each bone closes the gaps that showed there from behind.
                        float3 last = Fig.Bezier(wrist, elbow, back, 0.45f);
                        for (int f = 0; f < 4; f++)
                        {
                            float3 next = Fig.Bezier(wrist, bends[f], tips[f], 0.45f);
                            b.Panel(wrist, last, next, membrane);
                            last = next;
                        }
                    }

                    break;
                }
            }

            if (spec.Race == NpcRace.Angel)
            {
                glow.Zone = ZoneHead;
                glow.Hoop(r.Head + new float3(0f, r.HeadR * 1.55f, 0f), r.HeadR * 0.85f, r.HeadR * 0.09f, Hex(0xFFF0B0));
                glow.Zone = ZoneDefault;
            }
        }
    }
}
