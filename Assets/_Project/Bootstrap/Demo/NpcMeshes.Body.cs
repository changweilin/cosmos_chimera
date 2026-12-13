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

                // PA-25 rev 14: Shrimpfolk has NO bipedal legs — lower body is a curved armored shrimp tail + 5-blade tail fan.
                if (spec.Race != NpcRace.Shrimpfolk)
                {
                float3 hip = s < 0 ? r.HipL : r.HipR, knee = s < 0 ? r.KneeL : r.KneeR, ankle = s < 0 ? r.AnkleL : r.AnkleR;
                b.Leg = s;
                // PA-25 rev 12: Embed thigh root inside pelvis + cap hip/knee/ankle joints for watertight limb attachment.
                float3 hipEmbed = hip + new float3(-s * r.ThighR * 0.25f, 0.026f * r.H, 0f);
                float3 thigh = math.lerp(hip, knee, 0.32f), calf = math.lerp(knee, ankle, 0.3f);
                b.Tube(hipEmbed, hip, r.ThighR * 1.12f, r.ThighR, dark, skin, 7);
                b.Ball(hip, new float3(r.ThighR * 1.12f), skin, 6, 4);
                b.Tube(hip, thigh, r.ThighR, r.ThighMidR, skin, skin, 7);
                b.Tube(thigh, knee, r.ThighMidR, r.KneeRad, skin, dark, 7);
                b.Ball(knee, new float3(r.KneeRad * 1.06f), dark, 6, 4);
                // PA-25 rev 15: True digitigrade Z-shaped hind legs (raised backward hock) for animal/beast/hooved prototypes.
                bool digitigrade = spec.Race is NpcRace.Werewolf or NpcRace.Avian or NpcRace.Lizardfolk
                    or NpcRace.Dragonkin or NpcRace.Oxhead or NpcRace.Horseface or NpcRace.Demon;
                if (digitigrade)
                {
                    float3 hock = math.lerp(knee, ankle, 0.58f) + new float3(0f, 0.02f * r.H, -0.068f * r.H);
                    b.Tube(knee, hock, r.KneeRad, r.CalfR * 0.92f, dark, dark, 7);
                    b.Ball(hock, new float3(r.CalfR * 0.96f), dark, 6, 4);
                    b.Tube(hock, ankle, r.CalfR * 0.85f, r.AnkleRad * 0.92f, dark, skin, 7);
                }
                else
                {
                    b.Tube(knee, calf, r.KneeRad, r.CalfR, dark, dark, 7);
                    b.Tube(calf, ankle, r.CalfR, r.AnkleRad, dark, skin, 7);
                }
                b.Ball(ankle, new float3(r.AnkleRad * 1.05f), skin, 6, 4);

                // Digitigrade races stand on a longer foot; everyone gets a wedge that reads as a shoe from above.
                float len = spec.Race == NpcRace.Werewolf || spec.Race == NpcRace.Avian || spec.Race == NpcRace.Lizardfolk ||
                            spec.Race == NpcRace.Dragonkin ? 2.6f : 2f;
                Color footTone = spec.Race == NpcRace.Avian ? Hex(0xE0A83A)
                    : spec.Race == NpcRace.Oxhead || spec.Race == NpcRace.Horseface ? Hex(0x2A2420) : dark;
                b.Leg = 2 * s;
                b.Ball(new float3(ankle.x, foot * 0.55f, ankle.z + foot * (len - 1.2f) * 0.5f),
                    new float3(foot * 0.95f, foot * 0.6f, foot * len * 0.6f), footTone, 7, 4, -0.5f);
                }

                b.Leg = 0;
                b.Zone = s < 0 ? ZoneArmL : ZoneArmR;
                float3 shoulder = s < 0 ? r.ShoulderL : r.ShoulderR, elbow = s < 0 ? r.ElbowL : r.ElbowR, hand = s < 0 ? r.HandL : r.HandR;
                float3 upper = math.lerp(shoulder, elbow, 0.38f), fore = math.lerp(elbow, hand, 0.25f);
                // PA-25 rev 12: Clavicle/deltoid bridge solidly connects upper chest to shoulder socket + elbow/wrist caps.
                float3 clavRoot = r.Chest - r.Fwd * (0.026f * r.H) + new float3(s * r.ChestX * 0.48f, 0f, 0f);
                b.Tube(clavRoot, shoulder, r.UpperR * 1.28f, r.UpperR * 1.12f, skin, skin, 6);
                b.Ball(shoulder, new float3(r.UpperR * 1.30f, r.UpperR * 1.22f, r.UpperR * 1.22f), skin, 6, 4);
                b.Tube(shoulder, upper, r.UpperR, r.UpperMidR, skin, skin, 6);
                b.Tube(upper, elbow, r.UpperMidR, r.ElbowRad, skin, dark, 6);
                b.Ball(elbow, new float3(r.ElbowRad * 1.06f), dark, 6, 4);
                b.Tube(elbow, fore, r.ElbowRad, r.ForeR, dark, dark, 6);
                b.Tube(fore, hand, r.ForeR, r.WristR, dark, skin, 6);
                // A crabfolk's pincers (CrabBody) close round the wrist; fingers inside them only spend the vertex budget.
                if (spec.Race != NpcRace.Crabfolk && spec.Race != NpcRace.Shrimpfolk && spec.Race != NpcRace.Mantid)
                {
                    Hand(b, spec, r, look, hand, fore, s, skin, (s < 0 ? r.Left : r.Right) == ArmPose.Hang);
                }
                // PA-16-01: Guards & Leaders gain chamfered BevelSlab pauldrons/bracers catching crisp 6-12 m highlights.
                if (spec.Role == NpcRole.Guard || spec.Role == NpcRole.Leader)
                {
                    float3 armDir = math.normalizesafe(elbow - shoulder, new float3(0f, -1f, 0f));
                    float3 outDir = new float3(s, 0.25f, 0f);
                    outDir = math.normalizesafe(outDir);
                    Color armor = spec.Role == NpcRole.Leader ? look.Accent : look.Metal;
                    b.BevelSlab(shoulder + outDir * (r.ArmR * 0.65f) - armDir * (r.ArmR * 0.55f),
                        shoulder + outDir * (r.ArmR * 0.85f) + armDir * (r.ArmR * 1.05f),
                        r.ArmR * 2.15f, r.ArmR * 1.15f, armor, 0.26f);
                    float3 wristDir = math.normalizesafe(hand - fore, new float3(0f, -1f, 0f));
                    b.BevelSlab(hand - wristDir * (r.ArmR * 1.45f), hand - wristDir * (r.ArmR * 0.25f),
                        r.WristR * 2.35f, r.WristR * 2.25f, Shade(armor, 0.94f), 0.22f);
                }
                b.Zone = ZoneDefault;
            }

            if (bones)
            {
                Bones(b, spec, r, skin);
            }
            else
            {
                // PA-25 rev 11: Sculpted 5-ring torso calibrated to chr_protagonist_yeh_chengxi
                // (defined hip flare -> slim high waist -> crisp ribcage/chest -> tapered clavicle/shoulder line).
                b.Loft(new[]
                {
                    new Ring(r.Hip - new float3(0f, 0.025f * r.H, 0f), r.HipX * 0.92f, r.HipZ * 0.94f, dark),
                    new Ring(r.Hip + r.Fwd * (0.025f * r.H), r.HipX, r.HipZ, skin),
                    new Ring(r.Waist, r.WaistX, r.WaistZ, skin),
                    new Ring(r.Chest - r.Fwd * (0.045f * r.H), r.ChestX, r.ChestZ * 1.05f, skin),
                    new Ring(r.Chest, r.ChestX * 0.84f, r.ChestZ * 0.86f, skin),
                }, 8, true, true);
            }

            if (!bones)
            {
                b.Zone = ZoneHead;
                // PA-25 rev 12: Embed neck base inside upper chest and extend cleanly into skull center (zero floating head).
                float3 neckRoot = r.Chest - r.Fwd * (0.032f * r.H);
                float3 neckHead = r.Head + new float3(0f, r.HeadR * 0.12f, 0f);
                b.Tube(neckRoot, r.Neck, r.NeckR * 1.24f, r.NeckR, dark, skin, 7);
                b.Tube(r.Neck, neckHead, r.NeckR, r.NeckR * 0.94f, skin, skin, 7);
                b.Zone = ZoneDefault;
            }

            Tail(b, spec, r, look);
            Wings(b, glow, spec, r, look);
            WorldBody(b, glow, spec, r, look);
        }

        // PA-16-01: Clash Royale-style chunky stylized Mitten Block + independent thumb (saving ~150-300 vertices per NPC
        // vs. 4-5 multi-segment fingers invisible at 6-12 m), while clawed races retain 3 crisp conical claws.
        // Preserves wrist/palm alignment for held props and stays inside ZoneArmL/ZoneArmR for ResidentStride 13-bone weights.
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
            float curl = hanging ? 0.35f : 0.85f;
            float hulk = spec.Race == NpcRace.Werewolf || spec.Race == NpcRace.Orc ? 1.18f : 1f;
            Color nail = spec.Race == NpcRace.Avian || spec.Race == NpcRace.Tengu ? Hex(0x3A3028) : spec.Race == NpcRace.Werewolf ? Hex(0x2A2420)
                : spec.Race == NpcRace.Automaton ? look.Metal : Shade(look.Bone, 0.9f);
            Color knuckle = Shade(skin, 1.05f);
            Color innerPalm = Shade(skin, 0.86f);

            // Compact chunky palm block
            float3 palmBase = wrist + along * (0.08f * u);
            float3 knuckleLine = wrist + along * (0.96f * u) + palm * (0.08f * curl * u);
            if (skeleton)
            {
                b.BevelSlab(palmBase, knuckleLine, 1.05f * u, 0.36f * u, skin, 0.20f);
            }
            else
            {
                b.BevelSlab(palmBase, knuckleLine, 1.28f * u * hulk, 0.68f * u * hulk, skin, 0.25f);
            }

            // Finger mass: 3 crisp conical claws for clawed races, or a single sculpted Clash Mitten Block for others.
            if (clawed)
            {
                const int Claws = 3;
                for (int i = 0; i < Claws; i++)
                {
                    float k = i / (float)(Claws - 1);
                    float3 root = knuckleLine + across * ((0.38f - 0.76f * k) * u * hulk) - palm * (0.04f * u);
                    float reach = (i == 1 ? 0.95f : 0.82f) * u * hulk;
                    float3 dir = math.normalize(along + across * ((0.5f - k) * 0.24f) + palm * (0.55f * curl));
                    float3 tip = root + dir * reach;
                    b.Tube(root, tip, 0.20f * u * hulk, 0.04f * u, knuckle, nail, 4);
                }
            }
            else
            {
                float reach = (skeleton ? 0.82f : 0.92f) * u * hulk;
                float3 fingerMid = knuckleLine + along * (reach * 0.54f) + palm * (reach * 0.28f * curl);
                float3 fingerTip = knuckleLine + along * (reach * (1f - 0.38f * curl)) + palm * (reach * 0.76f * curl);
                float mw = (skeleton ? 0.96f : 1.22f) * u * hulk;
                float md = (skeleton ? 0.28f : 0.56f) * u * hulk;
                // Two-part beveled mitten fist catches crisp upper knuckle highlight & curled fingertip block.
                b.BevelSlab(knuckleLine - along * (0.06f * u), fingerMid, mw, md, knuckle, 0.26f);
                b.BevelSlab(fingerMid - along * (0.05f * u), fingerTip, mw * 0.88f, md * 0.82f, innerPalm, 0.24f);
            }

            // Independent chunky thumb: keeps grip silhouette and held-tool alignment unmistakable at 6-12 m.
            float thumbR = (skeleton ? 0.18f : 0.28f) * u * hulk;
            float3 tRoot = wrist + along * (0.30f * u) + across * (0.52f * u * hulk) + palm * (0.10f * u);
            float3 tMid = tRoot + along * (0.38f * u) + across * (0.28f * u * hulk) + palm * (0.16f * u);
            float3 tTip = tMid + along * (0.34f * u) - across * (0.24f * curl * u) + palm * (0.26f * curl * u);
            b.Lock(tRoot, tMid, tTip, tRoot - palm * u, thumbR, thumbR, skin, knuckle, 2, 5, 0.85f);

            if (spec.Race == NpcRace.Merfolk)
            {
                // Single solid prism fin webbing between thumb and mitten block (low vertex cost, zero flicker).
                Color web = Color.Lerp(skin, look.Accent, 0.42f);
                b.PrismFin(tRoot + along * (0.2f * u), knuckleLine + across * (0.45f * u), tTip, 0.05f * u, web);
            }

            if (clawed)
            {
                float3 hook = tTip + math.normalizesafe(tTip - tMid) * (0.24f * u) + palm * (0.12f * u);
                b.Tube(tTip, hook, 0.13f * u, 0.03f * u, nail, Shade(nail, 0.82f), 4);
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
            Color ray = Shade(tone, 0.78f), skin = Shade(tone, 1.08f), edge = Retint(tone, 0f, 0.75f, 0.12f);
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
            // PA-25 rev 13: Embed wing roots cleanly into the upper-back scapulae (-0.62 ChestZ) so wings never float off the back.
            float3 back = r.Chest + new float3(0f, -0.048f * r.H, -r.ChestZ * 0.62f);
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
                    Color feather = angel ? Hex(0xFAF8F2) : look.Skin;
                    Color tipTone = angel ? Hex(0xFFFDF8) : Color.Lerp(look.Skin, look.Hair, 0.55f);
                    Color covert = angel ? Hex(0xE8E0D4) : Shade(look.Skin, 1.06f);
                    float span = (angel ? 0.3f : 0.19f) * r.H, drop = (angel ? 0.6f : 0.42f) * r.H;
                    float fw = (angel ? 0.075f : 0.056f) * r.H;
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 root = back + new float3(s * 0.05f * r.H, 0.02f * r.H, 0f);
                        float3 wrist = back + new float3(s * span, 0.15f * r.H, -0.09f * r.H);
                        float3 elbow = back + new float3(s * span * 0.55f, 0.02f * r.H, -0.05f * r.H);
                        // Folded wings lie along the back, turned a little outward: this is their outside.
                        float3 outside = math.normalize(new float3(s * 0.4f, 0.05f, -1f));
                        // Scapula root socket firmly welds wing arm into upper back
                        b.Ball(root, new float3(r.ArmR * 1.45f, r.ArmR * 1.35f, r.ArmR * 1.25f), Shade(covert, 0.92f), 6, 4);
                        b.Lock(root, elbow + new float3(0f, 0.1f * r.H, 0f), wrist, back, r.ArmR * 1.25f, r.ArmR * 0.9f, Shade(covert, 0.95f), covert, 5, 6, 0.6f);

                        // PA-25 rev 14: Dense continuous overlapping feather sheet (10 primaries + 12 secondaries + 14 coverts
                        // with 1.45x blade width and solid backing web so feathers form ONE cohesive sweeping wing with zero gaps).
                        const int Primaries = 10, Secondaries = 12;
                        float denseFw = fw * 1.45f;
                        var webTop = new float3[Primaries + Secondaries];
                        var webBot = new float3[Primaries + Secondaries];
                        for (int i = 0; i < Primaries + Secondaries; i++)
                        {
                            bool primary = i < Primaries;
                            float k = primary ? i / (float)(Primaries - 1) : (i - Primaries + 1) / (float)Secondaries;
                            float3 at = primary
                                ? math.lerp(wrist, math.lerp(wrist, elbow, 0.35f), k)
                                : math.lerp(math.lerp(wrist, elbow, 0.35f), root, k);
                            float reach = primary ? drop * (1f - 0.05f * k) : drop * (0.92f - 0.38f * k);
                            float fan = primary ? 0.14f - 0.07f * k : 0.04f * (1f - k);
                            float3 dir = math.normalize(new float3(s * fan, -1f, -0.18f + 0.1f * k));
                            float3 tip = at + dir * reach;
                            tip.y = math.max(tip.y, 0.08f * r.H);
                            float3 lift = outside * (0.0018f * r.H * (Primaries + Secondaries - i));
                            Color tone = Shade(feather, (i & 1) == 0 ? 1f : 0.93f);
                            b.Feather(at + lift, tip + lift, outside, primary ? denseFw * 0.98f : denseFw * 1.05f, primary ? 0.62f : 0.90f, tone, tipTone);
                            webTop[i] = at;
                            webBot[i] = math.lerp(at, tip, 0.78f);
                        }
                        for (int i = 0; i < Primaries + Secondaries - 1; i++)
                        {
                            b.Panel(webTop[i], webTop[i + 1], webBot[i], Shade(feather, 0.92f));
                            b.Panel(webTop[i + 1], webBot[i + 1], webBot[i], Shade(tipTone, 0.94f));
                        }

                        // Dense two-tier coverts overlapping seamlessly over flight-feather quills.
                        const int Coverts = 14;
                        for (int i = 0; i < Coverts; i++)
                        {
                            float k = i / (float)(Coverts - 1);
                            float3 at = math.lerp(wrist, root, k) + new float3(0f, 0.012f * r.H, 0f);
                            float3 tip = at + math.normalize(new float3(s * 0.06f, -1f, -0.12f)) * drop * (0.36f - 0.10f * k);
                            float3 lift = outside * (0.036f * r.H + 0.0016f * r.H * i);
                            b.Feather(at + lift, tip + lift, outside, denseFw * 1.12f, 0.92f, Shade(covert, (i & 1) == 0 ? 1f : 0.94f), covert);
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
                    Color membrane = Shade(look.Skin, 0.66f), finger = Shade(look.Skin, 0.82f);
                    Color vein = Shade(look.Skin, 0.46f);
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
                                    Color c = Color.Lerp(membrane, vein, (1f - belly) * 0.48f);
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
                glow.Hoop(r.Head + new float3(0f, r.HeadR * 1.55f, 0f), r.HeadR * 0.85f, r.HeadR * 0.09f, Hex(0xFFF4BD));
                glow.Zone = ZoneDefault;
            }
        }
    }
}
