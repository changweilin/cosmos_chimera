using Cosmimera.Core.Random;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    // The peoples of other cultures' tales, the sci-fi peoples and the robots (NpcRace 15–24): their heads, tails and the
    // parts that stand off their bodies. REQ: docs/design/npc-world-races.md.
    public static partial class NpcMeshes
    {
        // Snout lengths in head radii, spanning forge npc/beast_heads.json min..max for each head slot with a muzzle.
        private const float SimianSnoutMin = 0.3f, SimianSnoutMax = 0.5f;
        private const float OxSnoutMin = 0.55f, OxSnoutMax = 0.8f;
        private const float HorseSnoutMin = 1f, HorseSnoutMax = 1.35f;

        private static readonly int[] SimianFaces = { 0xE8B0A0, 0xD0584A, 0xC8A07A, 0x8A98B0 };
        private static readonly int[] SimianEyes = { 0x5A3A1A, 0x8A5A1A, 0xB8862A, 0x3A2A1A };
        private static readonly int[] TenguEyes = { 0xE8B030, 0xC83020, 0x1A1418 };
        private static readonly int[] TenguBeaks = { 0x1A1A20, 0x3A3A40, 0x2A2226 };
        private static readonly int[] BovineEyes = { 0x2A1A12, 0x3A2616, 0x1A1418 };
        private static readonly int[] OxHorns = { 0xE8DCC0, 0x3A3430, 0xB8A890 };
        private static readonly int[] ShellEyes = { 0x101012, 0x2A2A30, 0x3A2A1A };
        private static readonly int[] StarbornEyes = { 0x0E0E14, 0x1A1A2E, 0x2A1A3A };
        private static readonly int[] MantidEyes = { 0x6AD040, 0xD0A030, 0x40A0C8, 0xA040C0 };
        private static readonly int[] AndroidEyes = { 0x40C8F0, 0x9AE8FF, 0xF06AC0, 0x7AF0A0 };
        private static readonly int[] AndroidLights = { 0x40D8FF, 0x6AFFB0, 0xFF6AB8, 0xFFD040 };
        private static readonly int[] AutomatonEyes = { 0x9FF0FF, 0xFF9A40, 0xFF4030, 0x9FFF9F };

        // Brass clockwork, industrial heavy, sleek composite, scrap, wooden mechanism, stone temple: plate, trim and visor
        // of each chassis.
        private static readonly int[][] ChassisTones =
        {
            new[] { 0xC89A40, 0x8A5A2A, 0x2A2018 },
            new[] { 0xE0B030, 0x3A3A40, 0x1A1A20 },
            new[] { 0xF0F2F4, 0x8A9AA8, 0x10202A },
            new[] { 0x8A5A3A, 0x6A7068, 0x2A2420 },
            new[] { 0xB8844A, 0x6A2A1E, 0x2A1A12 },
            new[] { 0x9A968A, 0x6E6A60, 0x2A2A28 },
        };

        private const int ChassisCount = 6;

        // The automaton's eyes, chest lights and seams share one colour, drawn on their own stream.
        private static Color AutomatonLight(in NpcSpec spec)
        {
            var rng = new Pcg32(Salt ^ spec.Seed, 0x4C494748ul);
            return Pick(AutomatonEyes, ref rng);
        }

        private static bool Construct(NpcRace race) => race == NpcRace.Android || race == NpcRace.Automaton;

        // Undead and machines neither carry nor give blood (characters.md 混血; npc-world-races.md 混血).
        private static bool Bloodless(NpcRace race) => Undead(race) || Construct(race);

        /// <summary>Which chassis an automaton is built on (0 brass, 1 industrial, 2 sleek, 3 scrap, 4 wooden mechanism,
        /// 5 stone temple).</summary>
        /// <remarks>
        /// REQ: docs/design/npc-world-races.md (機械人機殼). Own stream, so the chassis never shifts another draw; the chassis
        /// of the resident's era is preferred ×3. Pre: none. Post: in [0, 5]; deterministic per spec. Side effects: none.
        /// </remarks>
        internal static int ChassisOf(in NpcSpec spec)
        {
            int favoured = spec.Era switch
            {
                ArchEra.Steampunk => 0,
                ArchEra.Industrial => 1,
                ArchEra.Future => 2,
                ArchEra.Wasteland => 3,
                ArchEra.Agrarian or ArchEra.Mercantile => 4,
                ArchEra.Primal or ArchEra.Ancient => 5,
                _ => -1,
            };
            var rng = new Pcg32(Salt ^ spec.Seed, 0x43484153ul);
            int total = favoured >= 0 ? ChassisCount + 2 : ChassisCount;
            int roll = (int)rng.NextUInt((uint)total);
            for (int i = 0; i < ChassisCount; i++)
            {
                roll -= i == favoured ? 3 : 1;
                if (roll < 0)
                {
                    return i;
                }
            }

            return 3;
        }

        // First draw of the head stream after HeadStream for the muzzled head slots, so the UMA recipe (UmaSampleOf)
        // replays the same length the procedural head draws.
        private static float WorldSnout(NpcRace race, ref Pcg32 hv)
        {
            float t = hv.NextFloat();
            return race switch
            {
                NpcRace.Simian => math.lerp(SimianSnoutMin, SimianSnoutMax, t),
                NpcRace.Oxhead => math.lerp(OxSnoutMin, OxSnoutMax, t),
                NpcRace.Horseface => math.lerp(HorseSnoutMin, HorseSnoutMax, t),
                _ => 0f,
            };
        }

        private static bool Muzzled(NpcRace race) => race == NpcRace.Simian || race == NpcRace.Oxhead || race == NpcRace.Horseface;

        // The second head-stream draw of a simian: the bare face's colour, which its head slot's muzzle material takes.
        private static Color SimianFace(ref Pcg32 hv) => Pick(SimianFaces, ref hv);

        private static void WorldHead(Fig b, Fig glow, in NpcSpec spec, in Rig r, in Look look, float3 c, float hr, in HeadShape hs,
            float earSide, float ear, Color skin, ref Pcg32 hv, ref Color eye, ref bool lit, ref bool eyes, ref float eyeSize,
            ref float eyeX, ref float eyeY, ref float eyeZ)
        {
            float3 muzzle = c + new float3(0f, -0.2f * hr, 0.6f * hr);
            float snout = Muzzled(spec.Race) ? WorldSnout(spec.Race, ref hv) : 0f;
            switch (spec.Race)
            {
                case NpcRace.Simian:
                {
                    Color face = SimianFace(ref hv);
                    // Muzzle and the bare face around the eyes are the head slot's (forge npc_beast_head.py).
                    Mark(b, glow, false);
                    b.Tube(muzzle, muzzle + new float3(0f, -0.05f * hr, snout * hr), 0.42f * hr, 0.3f * hr, face, Shade(face, 0.92f), 7);
                    b.Ball(c + new float3(0f, 0.08f * hr, 0.55f * hr), new float3(0.62f, 0.38f, 0.4f) * hr, face, 7, 4);
                    Mark(b, glow, true);
                    // Round ears set low and wide, the first thing that tells a monkey from a dog-headed man.
                    float size = math.lerp(0.8f, 1.2f, hv.NextFloat()) * ear;
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.Ball(c + new float3(s * 0.95f, 0.02f, -0.05f) * hr, new float3(0.12f, 0.26f * size, 0.22f * size) * hr, Shade(face, 0.95f), 6, 4);
                    }

                    if (hv.NextUInt(3) == 0)
                    {
                        // Cheek ruffs: the swept whiskers of the old troop leaders.
                        for (int s = -1; s <= 1; s += 2)
                        {
                            b.Panel(c + new float3(s * 0.7f, -0.1f, 0.3f) * hr, c + new float3(s * 0.75f, -0.45f, 0.1f) * hr,
                                c + new float3(s * 1.15f, -0.35f, -0.1f) * hr, Shade(skin, 1.1f));
                        }
                    }

                    if (hv.NextUInt(5) < 2)
                    {
                        b.Panel(c + new float3(-0.15f, 0.9f, 0.2f) * hr, c + new float3(0.15f, 0.9f, 0.2f) * hr,
                            c + new float3(0f, 1.3f, -0.15f) * hr, Shade(skin, 0.9f));
                    }

                    eye = Pick(SimianEyes, ref hv);
                    eyeY = 0.12f;
                    break;
                }
                case NpcRace.Tengu:
                {
                    // The skin decides the line, so a red face always wears the long nose and a crow-black one the beak.
                    if (skin.r < 1.6f * skin.g)
                    {
                        // Crow line: a black hooked or straight beak.
                        Beak(b, muzzle, hr, Pick(TenguBeaks, ref hv), hv.NextUInt(2) == 0 ? 1u : 0u);
                    }
                    else
                    {
                        // Long-nosed line: the nose is the face's red, long and straight.
                        float len = math.lerp(0.8f, 1.3f, hv.NextFloat());
                        float3 root = c + new float3(0f, -0.05f, 0.8f) * hr;
                        b.Tube(root, root + new float3(0f, -0.08f * hr, len * hr), 0.16f * hr, 0.09f * hr, Shade(skin, 1.02f), Shade(skin, 0.95f), 6);
                        b.Ball(root + new float3(0f, -0.08f * hr, len * hr), new float3(0.09f * hr), Shade(skin, 0.95f), 5, 3);
                    }

                    if (hv.NextUInt(2) == 0)
                    {
                        Crest(b, c, hr, Shade(skin, 0.85f), hv.NextUInt(4));
                    }

                    eye = Pick(TenguEyes, ref hv);
                    eyeX = 0.5f;
                    eyeZ = 0.7f;
                    eyeSize = 0.14f;
                    break;
                }
                case NpcRace.Oxhead:
                {
                    Color pale = Shade(skin, BeastPale);
                    Mark(b, glow, false);
                    b.Tube(muzzle, muzzle + new float3(0f, -0.1f * hr, snout * hr), 0.55f * hr, 0.42f * hr, skin, pale, 7);
                    b.Ball(muzzle + new float3(0f, -0.1f * hr, snout * hr), new float3(0.42f, 0.3f, 0.12f) * hr, Shade(pale, 0.9f), 6, 4);
                    Mark(b, glow, true);
                    Color horn = Pick(OxHorns, ref hv);
                    uint style = hv.NextUInt(3);
                    float size = math.lerp(0.8f, 1.3f, hv.NextFloat());
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 a = c + new float3(s * 0.6f, 0.65f, 0.05f) * hr;
                        float3 mid = style switch
                        {
                            0 => a + new float3(s * 0.55f, 0.2f, 0f) * hr * size,
                            1 => a + new float3(s * 0.45f, 0.05f, 0.25f) * hr * size,
                            _ => a + new float3(s * 0.8f, 0f, -0.05f) * hr * size,
                        };
                        float3 tip = style switch
                        {
                            0 => mid + new float3(-s * 0.05f, 0.5f, 0.1f) * hr * size,
                            1 => mid + new float3(-s * 0.1f, 0.15f, 0.4f) * hr * size,
                            _ => mid + new float3(s * 0.4f, 0.15f, 0f) * hr * size,
                        };
                        b.Lock(a, mid, tip, c, 0.22f * hr, 0.22f * hr, horn, Shade(horn, 0.75f), 5, 7, 0.6f);
                        // Ears stick out sideways under the horns.
                        b.Tube(c + new float3(s * 0.8f, 0.35f, -0.05f) * hr, c + new float3(s * 1.25f, 0.3f, 0f) * hr, 0.14f * hr, 0.05f * hr,
                            skin, Shade(skin, 0.85f), 4);
                    }

                    if (hv.NextUInt(3) == 0)
                    {
                        b.Hoop(muzzle + new float3(0f, -0.3f * hr, (snout + 0.05f) * hr), 0.16f * hr, 0.03f * hr, look.Metal);
                    }

                    eye = Pick(BovineEyes, ref hv);
                    eyeX = 0.6f;
                    eyeZ = 0.62f;
                    eyeY = 0.15f;
                    break;
                }
                case NpcRace.Horseface:
                {
                    Mark(b, glow, false);
                    b.Tube(muzzle, muzzle + new float3(0f, -0.2f * hr, snout * hr), 0.45f * hr, 0.3f * hr, skin, Shade(skin, 0.9f), 7);
                    b.Ball(muzzle + new float3(0f, -0.25f * hr, snout * hr), new float3(0.3f, 0.22f, 0.12f) * hr, Hex(0x2A2226), 6, 3);
                    Mark(b, glow, true);
                    float earSize = math.lerp(0.8f, 1.2f, hv.NextFloat());
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 root = c + new float3(s * 0.4f, 0.8f, -0.05f) * hr;
                        b.Tube(root, root + new float3(s * 0.08f, 0.55f * earSize, 0.08f) * hr, 0.15f * hr, 0.02f, skin, Shade(skin, 0.8f), 4);
                    }

                    // The mane runs from the crown down the back of the neck in the hair's colour.
                    int tufts = 5 + (int)hv.NextUInt(4);
                    for (int i = 0; i < tufts; i++)
                    {
                        float k = i / (float)(tufts - 1);
                        float3 root = c + new float3(0f, (0.9f - 1.3f * k) * hr, (0.1f - 0.85f * k) * hr);
                        b.Panel(root + new float3(-0.08f * hr, 0f, 0.1f * hr), root + new float3(0.08f * hr, 0f, -0.1f * hr),
                            root + new float3((i & 1) == 0 ? -0.3f * hr : 0.3f * hr, 0.1f * hr, -0.45f * hr), Shade(look.Hair, 1f - 0.04f * (i & 1)));
                    }

                    if (hv.NextUInt(4) == 0)
                    {
                        b.Slab(c + new float3(0f, 0.55f, 0.75f) * hr, muzzle + new float3(0f, 0.2f * hr, snout * 0.6f * hr), 0.18f * hr, 0.04f * hr,
                            Hex(0xF0ECE4));
                    }

                    eye = Pick(BovineEyes, ref hv);
                    eyeX = 0.62f;
                    eyeZ = 0.6f;
                    eyeY = 0.25f;
                    break;
                }
                case NpcRace.Shrimpfolk:
                {
                    // Rostrum: the saw-edged spike forward over the face; feelers sweep back past the shoulders.
                    float rostrum = math.lerp(0.5f, 1f, hv.NextFloat());
                    float3 brow = c + new float3(0f, 0.55f, 0.75f) * hr;
                    b.Tube(brow, brow + new float3(0f, 0.12f, rostrum) * hr, 0.12f * hr, 0.01f, Shade(skin, 1.05f), Shade(skin, 0.8f), 4);
                    if (hv.NextUInt(3) == 0)
                    {
                        for (int i = 1; i <= 3; i++)
                        {
                            float3 at = brow + new float3(0f, 0.12f, rostrum) * hr * (i / 4f);
                            b.Panel(at, at + new float3(0f, 0f, 0.1f * hr), at + new float3(0f, 0.12f * hr, -0.02f * hr), Shade(skin, 0.9f));
                        }
                    }

                    float reach = math.lerp(1.6f, 2.6f, hv.NextFloat()), sweep = math.lerp(0.2f, 0.7f, hv.NextFloat());
                    for (int s = -1; s <= 1; s += 2)
                    {
                        for (int k = 0; k < 2; k++)
                        {
                            float3 root = c + new float3(s * (0.2f + 0.15f * k), 0.45f, 0.8f) * hr;
                            float3 bend = root + new float3(s * 0.4f, 0.6f - 0.3f * k, 0.3f) * hr;
                            float3 tip = bend + new float3(s * (0.3f + 0.2f * k), -0.2f * k, -reach * (sweep + 0.3f * k)) * hr;
                            b.Lock(root, bend, tip, c, 0.05f * hr, 0.05f * hr, Shade(skin, 0.95f), Shade(skin, 0.7f), 3, 6);
                        }
                    }

                    eye = Pick(ShellEyes, ref hv);
                    eyeX = 0.55f;
                    eyeY = 0.35f;
                    eyeZ = 0.7f;
                    eyeSize = 0.16f;
                    break;
                }
                case NpcRace.Crabfolk:
                {
                    // Eyes ride on stalks above the brow, so the head's own eyes are not drawn.
                    float stalk = math.lerp(0.3f, 0.55f, hv.NextFloat());
                    Color tone = Pick(ShellEyes, ref hv);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 root = c + new float3(s * 0.35f, 0.6f, 0.55f) * hr;
                        float3 top = root + new float3(s * 0.1f, stalk, 0.1f) * hr;
                        b.Tube(root, top, 0.08f * hr, 0.06f * hr, skin, Shade(skin, 0.9f), 5);
                        b.Ball(top, new float3(0.13f * hr), tone, 6, 4);
                    }

                    // Mouthparts: a fringe of small plates under the face.
                    for (int i = -2; i <= 2; i++)
                    {
                        float3 at = c + new float3(i * 0.12f, -0.45f, 0f) * hr;
                        at.z = c.z + hs.Front(i * 0.12f, -0.45f) * hr;
                        b.Panel(at, at + new float3(0.06f * hr, 0f, 0f), at + new float3(0.03f * hr, -0.2f * hr, 0.04f * hr), Shade(skin, 0.8f));
                    }

                    eye = tone;
                    eyes = false;
                    break;
                }
                case NpcRace.Starborn:
                {
                    // Pinhole ears instead of shells; the cranium itself is the face mean (FaceMean).
                    if (hv.NextUInt(2) == 0)
                    {
                        int lights = 3 + (int)hv.NextUInt(3);
                        Mark(b, glow, false);
                        for (int i = 0; i < lights; i++)
                        {
                            float x = (i - (lights - 1) * 0.5f) * 0.16f, y = 0.55f + 0.08f * math.abs(i - (lights - 1) * 0.5f);
                            glow.Ball(c + new float3(x, y, hs.Front(x, y) + 0.01f) * hr, new float3(0.045f * hr), Shade(look.Accent, 1.25f), 5, 3);
                        }

                        Mark(b, glow, true);
                    }

                    eye = Pick(StarbornEyes, ref hv);
                    eyeSize = 0.2f;
                    eyeX = 0.42f;
                    break;
                }
                case NpcRace.Mantid:
                {
                    float wide = math.lerp(0.9f, 1.2f, hv.NextFloat());
                    float jaw = math.lerp(0.25f, 0.45f, hv.NextFloat());
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 root = c + new float3(s * 0.3f, -0.45f, 0.65f) * hr;
                        b.Lock(root, root + new float3(s * 0.12f, -0.1f, 0.2f) * hr, root + new float3(-s * 0.1f, -0.2f, 0.2f + jaw) * hr, c,
                            0.08f * hr, 0.08f * hr, Shade(skin, 0.85f), Shade(skin, 0.6f), 4, 5);
                    }

                    float feel = math.lerp(1.2f, 2f, hv.NextFloat());
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 root = c + new float3(s * 0.2f, 0.75f, 0.55f) * hr;
                        b.Lock(root, root + new float3(s * 0.3f, 0.6f, 0.2f) * hr, root + new float3(s * 0.6f, 0.4f + 0.3f * feel, -0.5f * feel) * hr, c,
                            0.04f * hr, 0.04f * hr, Shade(skin, 0.9f), Shade(skin, 0.7f), 3, 6);
                    }

                    eye = Pick(MantidEyes, ref hv);
                    lit = true;
                    eyeX = 0.7f * wide;
                    eyeY = 0.25f;
                    eyeZ = 0.55f;
                    eyeSize = 0.26f;
                    break;
                }
                case NpcRace.Android:
                {
                    Mark(b, glow, false);
                    Ears(b, c, hr, earSide, skin, 0.18f * ear, 0.2f, 0.05f * ear);
                    Mark(b, glow, true);
                    // Seams are drawn on the skin like a zombie's stitches; a temple light marks the machine.
                    Color seam = Shade(skin, 0.6f);
                    if (hv.NextUInt(2) == 0)
                    {
                        for (int s = -1; s <= 1; s += 2)
                        {
                            b.Slab(c + new float3(s * 0.75f, -0.1f, hs.Front(0.75f, -0.1f) + 0.01f) * hr,
                                c + new float3(s * 0.35f, -0.7f, hs.Front(0.35f, -0.7f) + 0.01f) * hr, 0.02f * hr, 0.02f * hr, seam);
                        }
                    }
                    else
                    {
                        float s = hv.NextUInt(2) == 0 ? -1f : 1f;
                        b.Slab(c + new float3(s * 0.2f, 0.7f, hs.Front(0.2f, 0.7f) + 0.01f) * hr,
                            c + new float3(s * 0.6f, -0.3f, hs.Front(0.6f, -0.3f) + 0.01f) * hr, 0.02f * hr, 0.02f * hr, seam);
                    }

                    Color light = Pick(AndroidLights, ref hv);
                    int side = hv.NextUInt(2) == 0 ? -1 : 1;
                    glow.Ball(c + new float3(side * 0.9f * hs.Width(0.2f), 0.2f, 0.2f) * hr, new float3(0.06f, 0.12f, 0.12f) * hr, light, 6, 3);
                    if (hv.NextUInt(5) == 0)
                    {
                        // One cheek panel left open: the metal under the skin.
                        b.Ball(c + new float3(-side * 0.45f, -0.25f, hs.Front(0.45f, -0.25f) - 0.02f) * hr, new float3(0.2f, 0.16f, 0.05f) * hr,
                            look.Metal, 6, 3);
                    }

                    eye = Pick(AndroidEyes, ref hv);
                    lit = true;
                    break;
                }
                case NpcRace.Automaton:
                {
                    int chassis = ChassisOf(spec);
                    int[] tones = ChassisTones[chassis];
                    Color plate = Hex(tones[0]), trim = Hex(tones[1]), visor = Hex(tones[2]);
                    float tall = math.lerp(0.9f, 1.15f, hv.NextFloat());
                    switch (chassis)
                    {
                        case 0:
                            // Clockwork: a round brass dome with a single lens.
                            b.Ball(c, new float3(0.95f, 0.95f * tall, 0.95f) * hr, plate, 10, 6);
                            b.Hoop(c + new float3(0f, 0.05f * hr, 0f), 0.97f * hr, 0.06f * hr, trim);
                            b.Tube(c + new float3(0f, 0.95f * tall, 0f) * hr, c + new float3(0f, 1.25f * tall, 0f) * hr, 0.1f * hr, 0.06f * hr, trim, trim, 5);
                            break;
                        case 1:
                            // Industrial: a squared helm with a slot visor and warning stripes.
                            b.Ellipsoid(c, new float3(0.95f, 0f, 0f) * hr, new float3(0f, 0.9f * tall, 0f) * hr, new float3(0f, 0f, 0.95f) * hr, plate, 4, 3);
                            // The visor stands proud of the helm front (0.95 head radii), or the helm swallows it.
                            b.Slab(c + new float3(-0.6f, 0.05f, 0.93f) * hr, c + new float3(0.6f, 0.05f, 0.93f) * hr, 0.24f * hr, 0.16f * hr, visor);
                            b.Slab(c + new float3(-0.5f, 0.8f * tall, 0.3f) * hr, c + new float3(0.5f, 0.8f * tall, 0.3f) * hr, 0.12f * hr, 0.08f * hr, trim);
                            break;
                        case 2:
                            // Sleek: an egg with a wraparound light band.
                            b.Ball(c + new float3(0f, 0.08f * hr, 0f), new float3(0.85f, 1.05f * tall, 0.92f) * hr, plate, 12, 7);
                            break;
                        case 4:
                        {
                            // Wooden mechanism: a turned wooden ball of a head, a lacquered cap band, a top peg and ear pegs
                            // where the head turns on its dowel.
                            b.Ball(c, new float3(0.92f, 0.95f * tall, 0.92f) * hr, plate, 10, 6);
                            b.Ball(c + new float3(0f, 0.45f * tall, -0.05f) * hr, new float3(0.96f, 0.6f * tall, 0.96f) * hr, trim, 10, 4, 0f);
                            b.Ball(c + new float3(0f, 1.0f * tall, 0f) * hr, new float3(0.18f, 0.14f, 0.18f) * hr, trim, 6, 3);
                            for (int s = -1; s <= 1; s += 2)
                            {
                                b.Ball(c + new float3(s * 0.92f, -0.05f, 0f) * hr, new float3(0.12f, 0.16f, 0.16f) * hr, trim, 6, 3);
                            }

                            break;
                        }
                        case 5:
                        {
                            // Stone temple: a squared block of a head under a lintel, a lit rune on the brow.
                            b.Slab(c - new float3(0f, 0.9f * tall, 0f) * hr, c + new float3(0f, 0.8f * tall, 0f) * hr, 1.8f * hr, 1.8f * hr, plate);
                            b.Slab(c + new float3(-0.95f, 0.85f * tall, 0f) * hr, c + new float3(0.95f, 0.85f * tall, 0f) * hr, 1.1f * hr, 0.22f * hr, trim);
                            glow.Ball(c + new float3(0f, 0.5f * tall, 0.97f) * hr, new float3(0.1f, 0.16f, 0.05f) * hr, AutomatonLight(spec), 4, 2);
                            break;
                        }
                        default:
                            // Scrap: patched plates and a bent antenna.
                            b.Ellipsoid(c, new float3(0.9f, 0f, 0.1f) * hr, new float3(0f, 0.85f * tall, 0f) * hr, new float3(-0.1f, 0f, 0.9f) * hr, plate, 6, 4);
                            b.Ball(c + new float3(0.4f, 0.3f, 0.6f) * hr, new float3(0.4f, 0.35f, 0.3f) * hr, trim, 5, 3);
                            float3 root = c + new float3(-0.5f, 0.75f * tall, -0.1f) * hr;
                            b.Lock(root, root + new float3(-0.1f, 0.6f, 0f) * hr, root + new float3(0.25f, 0.9f, -0.2f) * hr, c,
                                0.04f * hr, 0.04f * hr, trim, trim, 3, 5);
                            break;
                    }

                    eye = AutomatonLight(spec);
                    lit = true;
                    if (chassis == 2)
                    {
                        // The band is the eye; it rides outside the egg (0.85 by 0.92 head radii), not through it.
                        glow.Hoop(c + new float3(0f, 0.12f * hr, 0f), 0.9f * hr, 0.08f * hr, eye, 0.99f * hr);
                        eyes = false;
                    }
                    else if (chassis == 0)
                    {
                        eyeX = 0f;
                        eyeSize = 0.2f;
                    }
                    else if (chassis == 5)
                    {
                        // Deep-set slits in the block, not round lenses.
                        eyeSize = 0.16f;
                    }

                    eyeZ = 0.92f;
                    break;
                }
            }
        }

        private static void WorldTail(Fig b, in NpcSpec spec, in Rig r, in Look look, float3 from)
        {
            switch (spec.Race)
            {
                case NpcRace.Simian:
                {
                    // A long tail that hangs, then curls up at the tip: the monkey from across a market.
                    float3 a = from + new float3(0.02f * r.H, -0.18f * r.H, -0.12f * r.H);
                    float3 m = a + new float3(0.06f * r.H, -0.12f * r.H, -0.14f * r.H);
                    float3 e = m + new float3(0.03f * r.H, 0.14f * r.H, -0.06f * r.H);
                    b.Lock(from, a, m, from + new float3(1f, 0f, 0f), r.ArmR * 0.5f, r.ArmR * 0.5f, look.Skin, Shade(look.Skin, 0.9f), 5, 7, 0.6f);
                    b.Lock(m, m + (m - a) * 0.3f, e, from + new float3(1f, 0f, 0f), r.ArmR * 0.4f, r.ArmR * 0.4f, Shade(look.Skin, 0.9f),
                        Shade(look.Skin, 0.85f), 4, 6);
                    break;
                }
                case NpcRace.Oxhead:
                case NpcRace.Horseface:
                {
                    bool horse = spec.Race == NpcRace.Horseface;
                    float3 tip = from + new float3(0f, -(horse ? 0.3f : 0.34f) * r.H, -(horse ? 0.12f : 0.07f) * r.H);
                    if (horse)
                    {
                        // A horse's tail is hair from the root down, in the mane's colour.
                        b.Lock(from, from + new float3(0f, -0.05f * r.H, -0.1f * r.H), tip, from + new float3(1f, 0f, 0f), r.LegR * 0.9f, r.LegR * 0.6f,
                            look.Hair, Shade(look.Hair, 0.85f), 5, 7);
                    }
                    else
                    {
                        b.Tube(from, tip, r.ArmR * 0.3f, r.ArmR * 0.2f, look.Skin, look.Skin, 4);
                        b.Ball(tip, new float3(r.ArmR * 0.6f, r.ArmR * 1.1f, r.ArmR * 0.6f), Shade(look.Hair, 0.8f), 5, 4);
                    }

                    break;
                }
                case NpcRace.Shrimpfolk:
                {
                    // Telson and uropods: a fan of five plates below the back segments.
                    float3 hub = from + new float3(0f, -0.12f * r.H, -0.1f * r.H);
                    b.Tube(from, hub, r.LegR * 0.8f, r.LegR * 0.5f, look.Skin, Shade(look.Skin, 0.9f), 6);
                    for (int i = -2; i <= 2; i++)
                    {
                        float3 tip = hub + new float3(i * 0.05f * r.H, -0.1f * r.H + math.abs(i) * 0.015f * r.H, -0.08f * r.H);
                        b.Panel(hub + new float3(-0.02f * r.H, 0f, 0f), hub + new float3(0.02f * r.H, 0f, 0f), tip, Shade(look.Skin, 1f - 0.05f * math.abs(i)));
                    }

                    break;
                }
            }
        }

        private static void WorldBody(Fig b, Fig glow, in NpcSpec spec, in Rig r, in Look look)
        {
            var pv = new Pcg32(Salt ^ spec.Seed, 0x574F524Cul);
            float3 back = r.Chest + new float3(0f, -0.03f * r.H, -r.TrunkZ);
            switch (spec.Race)
            {
                case NpcRace.Shrimpfolk:
                    Ride(b, glow, RideBody);
                    for (int i = 0; i < 5; i++)
                    {
                        float3 at = math.lerp(back + new float3(0f, 0.04f * r.H, 0f), r.Hip + new float3(0f, 0f, -r.TrunkZ * 0.9f), i / 4f);
                        b.Ball(at, new float3(r.TrunkX * 0.85f, 0.025f * r.H, r.TrunkZ * 0.45f), Shade(look.Skin, (i & 1) == 0 ? 1f : 0.9f), 7, 3, 0f);
                    }

                    Ride(b, glow, RideFree);
                    break;
                case NpcRace.Crabfolk:
                {
                    float wide = math.lerp(1f, 1.3f, pv.NextFloat());
                    Color shell = Shade(look.Skin, 1.05f);
                    Ride(b, glow, RideBody);
                    b.Ball(back + new float3(0f, 0.04f * r.H, -0.02f * r.H), new float3(r.TrunkX * 1.15f * wide, 0.12f * r.H, r.TrunkZ * 0.9f), shell, 10, 5, 0f);
                    if (pv.NextUInt(3) == 0)
                    {
                        for (int i = -1; i <= 1; i++)
                        {
                            float3 at = back + new float3(i * r.TrunkX * 0.5f, 0.1f * r.H, -r.TrunkZ * 0.6f);
                            b.Tube(at, at + new float3(0f, 0.03f * r.H, -0.03f * r.H), 0.012f * r.H, 0.002f, shell, Shade(shell, 0.8f), 4);
                        }
                    }

                    Ride(b, glow, RideFree);
                    // One great pincer, on the right two times in three, the other hand a small one.
                    int big = pv.NextUInt(3) == 0 ? -1 : 1;
                    float size = math.lerp(0.8f, 1.2f, pv.NextFloat());
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 hand = s < 0 ? r.HandL : r.HandR, elbow = s < 0 ? r.ElbowL : r.ElbowR;
                        float3 along = math.normalizesafe(hand - elbow, new float3(0f, -1f, 0f));
                        float k = (s == big ? 0.11f * size : 0.06f) * r.H;
                        float3 palm = hand + along * (0.4f * k);
                        b.Ball(palm, new float3(0.45f * k, 0.6f * k, 0.45f * k), shell, 7, 4);
                        b.Lock(palm, palm + along * (0.6f * k) + new float3(0f, 0f, 0.2f * k), palm + along * (1.1f * k), palm + new float3(1f, 0f, 0f),
                            0.28f * k, 0.28f * k, shell, Shade(shell, 0.7f), 4, 5);
                        b.Lock(palm, palm + along * (0.5f * k) + new float3(0f, 0f, -0.25f * k), palm + along * (0.9f * k), palm + new float3(1f, 0f, 0f),
                            0.2f * k, 0.2f * k, shell, Shade(shell, 0.7f), 4, 5);
                    }

                    break;
                }
                case NpcRace.Mantid:
                    // Folded forearm blades: the silhouette of a mantis without a second pair of arms.
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 elbow = s < 0 ? r.ElbowL : r.ElbowR, hand = s < 0 ? r.HandL : r.HandR;
                        float3 outer = new float3(s * r.ForeR * 0.6f, 0f, -r.ForeR * 0.4f);
                        float3 a = math.lerp(elbow, hand, 0.1f) + outer, e = math.lerp(elbow, hand, 0.95f) + outer;
                        b.Panel(a, e, math.lerp(a, e, 0.35f) + new float3(s * 0.03f * r.H, 0.01f * r.H, -0.05f * r.H), Shade(look.Skin, 0.85f));
                    }

                    break;
                case NpcRace.Automaton:
                    AutomatonBody(b, glow, spec, r, look, back);
                    break;
            }
        }

        // REQ: docs/design/npc-world-races.md#機械人 (Q-A23 B) — unclothed, so the chassis itself must read from across a
        // square: each of the six builds gets its own torso silhouette and one signature the others lack (brass barrel,
        // gear and key; industrial cab, pistons and stacks; sleek lit core and seams; scrap patches and loose wiring;
        // wooden slats, cog hatch and crank; stone blocks, rune line and moss).
        private static void AutomatonBody(Fig b, Fig glow, in NpcSpec spec, in Rig r, in Look look, float3 back)
        {
            var av = new Pcg32(Salt ^ spec.Seed, 0x41555442ul);
            int chassis = ChassisOf(spec);
            int[] tones = ChassisTones[chassis];
            Color plate = Hex(tones[0]), trim = Hex(tones[1]), dark = Hex(tones[2]), light = AutomatonLight(spec);
            float3 front = r.Chest + new float3(0f, -0.05f * r.H, r.TrunkZ);
            float3 belly = math.lerp(r.Waist, r.Chest, 0.3f);
            Ride(b, glow, RideBody);
            switch (chassis)
            {
                case 0:
                {
                    // A riveted brass barrel from hip to collar, banded twice, with the mainspring's gear behind a window.
                    b.Loft(new[]
                    {
                        new Ring(r.Hip, r.TrunkX * 0.85f, r.TrunkZ * 1.05f, trim),
                        new Ring(belly, r.TrunkX * 1.05f, r.TrunkZ * 1.25f, plate),
                        new Ring(r.Chest - new float3(0f, 0.04f * r.H, 0f), r.TrunkX * 1.08f, r.TrunkZ * 1.25f, plate),
                        new Ring(r.Chest + new float3(0f, 0.02f * r.H, 0f), r.TrunkX * 0.7f, r.TrunkZ * 0.8f, trim),
                    }, 10, true, true);
                    for (int i = 0; i < 2; i++)
                    {
                        float3 at = math.lerp(belly, r.Chest - new float3(0f, 0.04f * r.H, 0f), 0.15f + 0.7f * i);
                        b.Hoop(at, r.TrunkX * 1.08f, 0.008f * r.H, trim, r.TrunkZ * 1.28f);
                    }

                    float3 gear = new float3(0f, math.lerp(belly.y, front.y, 0.6f), r.Chest.z + r.TrunkZ * 1.22f);
                    float g = 0.05f * r.H * math.lerp(0.85f, 1.15f, av.NextFloat());
                    b.Ball(gear, new float3(g * 1.25f, g * 1.25f, 0.01f * r.H), dark, 10, 3);
                    b.Ball(gear + new float3(0f, 0f, 0.008f * r.H), new float3(g, g, 0.012f * r.H), trim, 8, 3);
                    for (int k = 0; k < 8; k++)
                    {
                        float a = k * math.PI / 4f;
                        b.Ball(gear + new float3(math.cos(a) * g, math.sin(a) * g, 0.01f * r.H), new float3(0.22f * g, 0.22f * g, 0.012f * r.H), trim, 4, 2);
                    }

                    glow.Ball(gear + new float3(0f, 0f, 0.02f * r.H), new float3(0.25f * g), light, 6, 3);
                    float3 key = back + new float3(0f, 0f, -0.07f * r.H);
                    b.Tube(back, key, 0.012f * r.H, 0.012f * r.H, trim, trim, 5);
                    // The bow stands in the shaft's plane, as a real key's does, so the profile shows its figure eight.
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.Ball(key + new float3(0f, s * 0.035f * r.H, -0.015f * r.H), new float3(0.008f * r.H, 0.03f * r.H, 0.028f * r.H), trim, 8, 4);
                    }
                    break;
                }
                case 1:
                {
                    // A square cab of a torso with hazard stripes across the belly and exhaust stacks over the back.
                    b.Slab(r.Hip, r.Chest + new float3(0f, 0.03f * r.H, 0f), r.TrunkX * 2.5f, r.TrunkZ * 2.4f, plate);
                    b.Slab(r.Hip - new float3(0f, 0.03f * r.H, 0f), r.Hip + new float3(0f, 0.04f * r.H, 0f), r.TrunkX * 2.6f, r.TrunkZ * 2.5f, trim);
                    for (int i = 0; i < 4; i++)
                    {
                        float x = (i - 1.5f) * r.TrunkX * 0.55f;
                        float3 at = new float3(r.Waist.x + x, r.Waist.y, r.Waist.z + r.TrunkZ * 1.22f);
                        b.Panel(at + new float3(-0.1f * r.TrunkX, -0.03f * r.H, 0f), at + new float3(0.12f * r.TrunkX, -0.03f * r.H, 0f),
                            at + new float3(0.2f * r.TrunkX, 0.03f * r.H, 0f), dark);
                    }

                    float3 grille = new float3(0f, front.y + 0.02f * r.H, r.Chest.z + r.TrunkZ * 1.22f);
                    b.Slab(grille - new float3(r.TrunkX * 0.5f, 0f, 0f), grille + new float3(r.TrunkX * 0.5f, 0f, 0f), 0.035f * r.H, 0.01f * r.H, dark);
                    glow.Slab(grille + new float3(-r.TrunkX * 0.35f, 0f, 0.006f * r.H), grille + new float3(r.TrunkX * 0.35f, 0f, 0.006f * r.H),
                        0.012f * r.H, 0.006f * r.H, light);
                    int stacks = 1 + (int)av.NextUInt(2);
                    for (int i = 0; i < stacks; i++)
                    {
                        float x = stacks == 1 ? 0f : (i == 0 ? -0.45f : 0.45f) * r.TrunkX;
                        float3 at = new float3(x, back.y - 0.05f * r.H, r.Chest.z - r.TrunkZ * 1.25f);
                        b.Tube(at, at + new float3(0f, 0.2f * r.H, -0.01f * r.H), 0.018f * r.H, 0.022f * r.H, trim, dark, 6);
                    }

                    break;
                }
                case 2:
                {
                    // A narrow-waisted shell: chest and hip plates with the waist left as a lit seam, and a core in the chest.
                    b.Ball(r.Chest + new float3(0f, -0.04f * r.H, r.TrunkZ * 0.1f), new float3(r.TrunkX * 1.02f, 0.11f * r.H, r.TrunkZ * 1.1f), plate, 12, 6);
                    b.Ball(r.Hip + new float3(0f, 0.01f * r.H, 0f), new float3(r.TrunkX * 0.9f, 0.06f * r.H, r.TrunkZ * 1.05f), plate, 12, 5);
                    glow.Hoop(math.lerp(r.Hip, r.Chest, 0.45f), r.TrunkX * 0.85f, 0.006f * r.H, light, r.TrunkZ * 0.95f);
                    float3 core = r.Chest + new float3(0f, -0.03f * r.H, r.TrunkZ * 1.2f);
                    b.Ball(core, new float3(0.045f * r.H, 0.045f * r.H, 0.012f * r.H), trim, 10, 3);
                    glow.Ball(core + new float3(0f, 0f, 0.008f * r.H), new float3(0.032f * r.H, 0.032f * r.H, 0.012f * r.H), light, 10, 3);
                    break;
                }
                case 4:
                {
                    // Wooden mechanism (からくり): a carved trunk of stacked blocks, lacquered slats over the ribs, the cog
                    // that drives it showing through an open chest hatch, and a crank handle in the back.
                    b.Loft(new[]
                    {
                        new Ring(r.Hip - new float3(0f, 0.02f * r.H, 0f), r.TrunkX * 0.95f, r.TrunkZ * 1.1f, trim),
                        new Ring(r.Waist, r.TrunkX * 0.92f, r.TrunkZ * 1.1f, plate),
                        new Ring(r.Chest - new float3(0f, 0.05f * r.H, 0f), r.TrunkX * 1.15f, r.TrunkZ * 1.25f, plate),
                        new Ring(r.Chest + new float3(0f, 0.02f * r.H, 0f), r.TrunkX * 0.85f, r.TrunkZ * 0.95f, plate),
                    }, 6, true, true);
                    for (int i = 0; i < 3; i++)
                    {
                        float y = math.lerp(belly.y, r.Chest.y - 0.05f * r.H, i / 2f);
                        float w = r.TrunkX * (0.8f + 0.1f * i);
                        b.Slab(new float3(-w, y, r.Chest.z + r.TrunkZ * 1.2f), new float3(w, y, r.Chest.z + r.TrunkZ * 1.2f), 0.012f * r.H, 0.014f * r.H, trim);
                    }

                    float3 hatch = new float3(r.TrunkX * 0.35f, math.lerp(belly.y, r.Chest.y, 0.55f), r.Chest.z + r.TrunkZ * 1.25f);
                    float g = 0.035f * r.H * math.lerp(0.85f, 1.15f, av.NextFloat());
                    b.Ball(hatch, new float3(g * 1.3f, g * 1.3f, 0.008f * r.H), dark, 4, 2);
                    for (int k = 0; k < 6; k++)
                    {
                        float a = k * math.PI / 3f;
                        b.Slab(hatch, hatch + new float3(math.cos(a) * g, math.sin(a) * g, 0.006f * r.H), 0.012f * r.H, 0.012f * r.H, plate);
                    }

                    float3 crank = back + new float3(0f, -0.04f * r.H, -0.04f * r.H);
                    b.Tube(back + new float3(0f, -0.04f * r.H, 0f), crank, 0.01f * r.H, 0.01f * r.H, trim, trim, 5);
                    b.Slab(crank, crank + new float3(0.06f * r.H, 0f, 0f), 0.014f * r.H, 0.014f * r.H, trim);
                    b.Tube(crank + new float3(0.06f * r.H, 0f, 0f), crank + new float3(0.06f * r.H, 0f, -0.04f * r.H), 0.012f * r.H, 0.012f * r.H, plate, plate, 5);
                    break;
                }
                case 5:
                {
                    // Stone temple guardian: a hewn block of a chest over a narrower belly block, a lit rune line down the
                    // front, a chipped corner and moss where rain sits.
                    b.Slab(r.Waist + new float3(0f, 0.02f * r.H, 0f), r.Chest + new float3(0f, 0.03f * r.H, 0f), r.TrunkX * 2.6f, r.TrunkZ * 2.4f, plate);
                    b.Slab(r.Hip - new float3(0f, 0.02f * r.H, 0f), r.Waist + new float3(0f, 0.02f * r.H, 0f), r.TrunkX * 1.9f, r.TrunkZ * 2f, Shade(plate, 0.9f));
                    float zf = r.Chest.z + r.TrunkZ * 1.21f;
                    // A lit diamond with a line falling from it: a glyph of no real script or faith.
                    float3 rune = new float3(0f, r.Chest.y - 0.06f * r.H, zf);
                    float rx = 0.045f * r.H, ry = 0.06f * r.H;
                    var corners = new[] { new float3(0f, ry, 0f), new float3(rx, 0f, 0f), new float3(0f, -ry, 0f), new float3(-rx, 0f, 0f) };
                    for (int k = 0; k < 4; k++)
                    {
                        glow.Slab(rune + corners[k], rune + corners[(k + 1) & 3], 0.01f * r.H, 0.005f * r.H, light);
                    }

                    glow.Slab(rune - new float3(0f, ry, 0f), new float3(0f, r.Waist.y + 0.04f * r.H, zf), 0.01f * r.H, 0.005f * r.H, light);
                    int chip = av.NextUInt(2) == 0 ? -1 : 1;
                    b.Ball(new float3(chip * r.TrunkX * 1.25f, r.Chest.y, r.Chest.z + r.TrunkZ * 1.15f), new float3(0.025f * r.H), Shade(plate, 0.75f), 4, 2);
                    Color moss = Hex(0x5A7A3A);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        if (av.NextUInt(2) == 0)
                        {
                            float3 sh = s < 0 ? r.ShoulderL : r.ShoulderR;
                            b.Ball(sh + new float3(0f, r.ArmR * 1.6f, 0f), new float3(r.ArmR * 1.6f, r.ArmR * 0.4f, r.ArmR * 1.5f), moss, 6, 3, 0f);
                        }
                    }

                    break;
                }
                default:
                {
                    // Scrap: a dented drum patched with plates of other machines, wiring hanging loose across the belly.
                    b.Ball(r.Chest + new float3(0f, -0.04f * r.H, r.TrunkZ * 0.1f), new float3(r.TrunkX * 1.08f, 0.12f * r.H, r.TrunkZ * 1.12f), plate, 7, 4);
                    b.Ball(belly, new float3(r.TrunkX * 0.9f, 0.08f * r.H, r.TrunkZ * 1.05f), Shade(plate, 0.85f), 6, 3);
                    int patches = 2 + (int)av.NextUInt(3);
                    for (int i = 0; i < patches; i++)
                    {
                        float x = (2f * av.NextFloat() - 1f) * r.TrunkX * 0.6f;
                        float3 at = OnTorso(3, r, x, av.NextFloat(), true);
                        float w = (0.025f + 0.025f * av.NextFloat()) * r.H;
                        // Square plates, not blobs: a four-sided flattened ball read as a lump of putty, not a repair.
                        b.Slab(at - new float3(0f, w * 0.4f, 0f), at + new float3(0f, w * 0.4f, 0f), w * 1.2f, 0.012f * r.H, (i & 1) == 0 ? trim : Shade(trim, 1.25f));
                    }

                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 a = belly + new float3(s * r.TrunkX * 0.5f, 0.02f * r.H, r.TrunkZ * 1.0f);
                        float3 e = r.Hip + new float3(s * r.TrunkX * 0.2f, 0.02f * r.H, r.TrunkZ * 1.0f);
                        b.Lock(a, math.lerp(a, e, 0.5f) + new float3(0f, -0.04f * r.H, 0.05f * r.H), e, a + new float3(1f, 0f, 0f),
                            0.006f * r.H, 0.006f * r.H, s < 0 ? Hex(0xB83A2A) : Hex(0x2A5AB8), dark, 3, 5);
                    }

                    glow.Ball(r.Chest + new float3(r.TrunkX * 0.45f, 0.01f * r.H, r.TrunkZ * 1.2f), new float3(0.008f * r.H), light, 5, 3);
                    break;
                }
            }

            // Shoulder caps: industrial ones are pauldrons, scrap ones never match.
            int odd = av.NextUInt(2) == 0 ? -1 : 1;
            for (int s = -1; s <= 1; s += 2)
            {
                float3 shoulder = s < 0 ? r.ShoulderL : r.ShoulderR;
                bool mismatched = chassis == 3 && s == odd;
                if (chassis == 5)
                {
                    // A dressed stone block on each shoulder, not a rounded cap.
                    b.Slab(shoulder + new float3(s * 0.01f * r.H, -r.ArmR * 0.6f, 0f), shoulder + new float3(s * 0.01f * r.H, r.ArmR * 1.4f, 0f),
                        r.ArmR * 3.6f, r.ArmR * 3.2f, plate);
                    continue;
                }

                float k = chassis == 1 ? 2.6f : chassis == 2 ? 1.5f : mismatched ? 2.5f : chassis == 4 ? 1.6f : 1.9f;
                Color cap = chassis == 1 || mismatched ? plate : trim;
                b.Ball(shoulder + new float3(s * 0.01f * r.H, 0.02f * r.H, 0f), new float3(r.ArmR * k, r.ArmR * k * 0.65f, r.ArmR * k * 0.9f), cap, 8, 4, 0f);
            }

            Ride(b, glow, RideFree);
            for (int s = -1; s <= 1; s += 2)
            {
                float3 shoulder = s < 0 ? r.ShoulderL : r.ShoulderR, elbow = s < 0 ? r.ElbowL : r.ElbowR, hand = s < 0 ? r.HandL : r.HandR;
                float3 hip = s < 0 ? r.HipL : r.HipR, knee = s < 0 ? r.KneeL : r.KneeR, ankle = s < 0 ? r.AnkleL : r.AnkleR;
                // Turned wood and composite are round, hewn stone is square.
                int sides = chassis == 2 ? 10 : chassis == 5 ? 4 : 6;
                // Ball bearings at the joints and a plate over each limb segment; between them the frame shows.
                b.Ball(elbow, new float3(r.ElbowRad * 1.35f), trim, 6, 4);
                float fore = chassis == 1 || chassis == 5 ? 1.5f : chassis == 3 && s == odd ? 1.6f : 1.2f;
                if (chassis >= 4)
                {
                    // Carved and hewn limbs are the material all the way up: no metal frame shows at the upper arm.
                    b.Tube(math.lerp(shoulder, elbow, 0.2f), math.lerp(shoulder, elbow, 0.85f), r.UpperR * 1.2f, r.UpperMidR * 1.2f, plate, plate, sides);
                }

                b.Tube(math.lerp(elbow, hand, 0.2f), math.lerp(elbow, hand, 0.8f), r.ForeR * fore, r.WristR * fore, plate, plate, sides);
                if (chassis == 1)
                {
                    // A hydraulic ram along the outside of the arm, shoulder to forearm.
                    float3 side = new float3(s * r.ForeR * 1.4f, 0f, 0f);
                    b.Tube(math.lerp(shoulder, elbow, 0.3f) + side, math.lerp(elbow, hand, 0.4f) + side, r.ForeR * 0.3f, r.ForeR * 0.3f, dark, dark, 5);
                }

                if (chassis == 2)
                {
                    glow.Hoop(math.lerp(elbow, hand, 0.84f), r.WristR * 1.3f, 0.004f * r.H, light);
                }

                b.Leg = s;
                b.Ball(knee, new float3(r.KneeRad * 1.35f), trim, 6, 4);
                float shin = chassis == 1 || chassis == 5 ? 1.45f : 1.2f;
                b.Tube(math.lerp(knee, ankle, 0.15f), math.lerp(knee, ankle, 0.85f), r.CalfR * shin, r.AnkleRad * shin, plate, plate, sides);
                b.Tube(math.lerp(hip, knee, 0.15f), math.lerp(hip, knee, 0.8f), r.ThighR * 1.1f, r.ThighMidR * 1.1f, chassis == 0 ? trim : plate, plate, sides);
                if (chassis == 1)
                {
                    float3 side = new float3(s * r.CalfR * 1.3f, 0f, r.CalfR * 0.4f);
                    b.Tube(math.lerp(knee, ankle, 0.1f) + side, math.lerp(knee, ankle, 0.75f) + side, r.CalfR * 0.3f, r.CalfR * 0.3f, dark, dark, 5);
                }

                b.Leg = 0;
            }

            AutomatonTrappings(b, glow, spec, r, look, back, chassis);
        }

        // REQ: docs/design/npc-world-races.md#機械人 (user 2026-11-26: 細節加更多地區／時代等隨機抽樣特徵) — the chassis
        // says how a machine was built; these say where it lives, when, and how long it has run. Own stream, drawn after
        // the chassis body, so adding them shifted no earlier draw.
        private static readonly int[] RustTones = { 0x8A4A26, 0x6A3A22, 0xA0603A };


        // Where a decoration sits on an automaton's torso. The trappings were first placed on one flat plane in front of
        // and behind the trunk, as if every chassis were the industrial box: on the sleek and scrap shells and the brass
        // and wooden barrels they hung in the air beside narrow waists and curved flanks (user report 2026-11-26: 奇怪的色塊).
        // Each chassis's plated torso is modelled as what its AutomatonBody draws: an ellipsoid (sleek, scrap), an elliptic
        // barrel (brass, wood) or a box (industrial, stone). y01 runs over the plated span bottom to top; x is clamped
        // inside the flank at that height; the point comes back just proud of the surface.
        private static float3 OnTorso(int chassis, in Rig r, float x, float y01, bool front)
        {
            float lift = 0.004f * r.H;
            float sign = front ? 1f : -1f;
            switch (chassis)
            {
                case 2:
                case 3:
                {
                    float3 c = r.Chest + new float3(0f, -0.04f * r.H, r.TrunkZ * 0.1f);
                    float3 rad = chassis == 2 ? new float3(r.TrunkX * 1.02f, 0.11f * r.H, r.TrunkZ * 1.1f)
                        : new float3(r.TrunkX * 1.08f, 0.12f * r.H, r.TrunkZ * 1.12f);
                    float dy = math.lerp(-0.7f, 0.7f, math.saturate(y01));
                    float ex = rad.x * math.sqrt(1f - dy * dy);
                    x = math.clamp(x, -0.8f * ex, 0.8f * ex);
                    float dz = math.sqrt(math.max(0f, 1f - dy * dy - (x / rad.x) * (x / rad.x)));
                    return new float3(x, c.y + dy * rad.y, c.z + sign * (rad.z * dz + lift));
                }
                case 0:
                case 4:
                {
                    float lo = chassis == 0 ? r.Hip.y + 0.03f * r.H : r.Waist.y;
                    float hi = r.Chest.y - 0.05f * r.H;
                    float y = math.lerp(lo, hi, math.saturate(y01));
                    float t = math.saturate((y - r.Hip.y) / math.max(1e-4f, r.Chest.y - r.Hip.y));
                    float rx = r.TrunkX * (chassis == 0 ? 1.05f : 1.0f), rz = r.TrunkZ * (chassis == 0 ? 1.25f : 1.12f);
                    x = math.clamp(x, -0.8f * rx, 0.8f * rx);
                    float dz = math.sqrt(math.max(0f, 1f - (x / rx) * (x / rx)));
                    return new float3(x, y, math.lerp(r.Hip.z, r.Chest.z, t) + sign * (rz * dz + lift));
                }
                default:
                {
                    float lo = chassis == 1 ? r.Hip.y + 0.02f * r.H : r.Waist.y + 0.03f * r.H;
                    float y = math.lerp(lo, r.Chest.y, math.saturate(y01));
                    float t = math.saturate((y - r.Hip.y) / math.max(1e-4f, r.Chest.y - r.Hip.y));
                    float hx = r.TrunkX * (chassis == 1 ? 1.25f : 1.3f);
                    x = math.clamp(x, -0.85f * hx, 0.85f * hx);
                    return new float3(x, y, math.lerp(r.Hip.z, r.Chest.z, t) + sign * (r.TrunkZ * 1.2f + lift));
                }
            }
        }

        // A painted or lit line laid along the torso surface in short pieces, so it follows a curved shell instead of
        // cutting a chord through it or standing off it.
        private static void TorsoLine(Fig f, int chassis, in Rig r, float x0, float y0, float x1, float y1, bool front, float width, Color tone)
        {
            const int Pieces = 4;
            float3 prev = OnTorso(chassis, r, x0, y0, front);
            bool across = math.abs(x1 - x0) > math.abs(y1 - y0) * r.TrunkX * 4f;
            for (int i = 1; i <= Pieces; i++)
            {
                float t = i / (float)Pieces;
                float3 next = OnTorso(chassis, r, math.lerp(x0, x1, t), math.lerp(y0, y1, t), front);
                // Slab puts its width along X unless the piece itself runs along X; a line across the chest is then as
                // tall as `width` and only paint-thin out of the surface.
                if (across)
                    f.Slab(prev, next, 0.005f * r.H, width, tone);
                else
                    f.Slab(prev, next, width, 0.005f * r.H, tone);
                prev = next;
            }
        }

        private static void AutomatonTrappings(Fig b, Fig glow, in NpcSpec spec, in Rig r, in Look look, float3 back, int chassis)
        {
            var tv = new Pcg32(Salt ^ spec.Seed, 0x54524150ul);
            int side = tv.NextUInt(2) == 0 ? -1 : 1;
            float3 shoulder = side < 0 ? r.ShoulderL : r.ShoulderR;
            Color light = AutomatonLight(spec);

            // Town colour (聚落文化色): a painted band round one upper arm, sometimes a stripe down the chest as well.
            Ride(b, glow, RideFree);
            if (tv.NextFloat() < 0.65f)
            {
                float3 elbow = side < 0 ? r.ElbowL : r.ElbowR;
                b.Tube(math.lerp(shoulder, elbow, 0.35f), math.lerp(shoulder, elbow, 0.55f), r.UpperR * 1.28f, r.UpperMidR * 1.28f, look.Accent, look.Accent, 8);
                if (tv.NextFloat() < 0.4f)
                {
                    Ride(b, glow, RideBody);
                    float x = side * r.TrunkX * 0.5f;
                    TorsoLine(b, chassis, r, x, 0.1f, x, 0.95f, true, 0.02f * r.H, look.Accent);
                    Ride(b, glow, RideFree);
                }
            }

            // Region fitting (地區), as a townsperson wears the region's signature piece: seven in ten.
            if (tv.NextFloat() < 0.7f)
            {
                switch (look.PieceRegion)
                {
                    case ArchRegion.Verdant:
                    {
                        // A vine grown up one leg and round the hip: it stood still long enough.
                        float3 hip = side < 0 ? r.HipL : r.HipR, knee = side < 0 ? r.KneeL : r.KneeR, ankle = side < 0 ? r.AnkleL : r.AnkleR;
                        Color vine = Hex(0x4A7A2E), leaf = Hex(0x6A9A3A);
                        b.Leg = side;
                        float3 prev = ankle + new float3(0f, 0.02f * r.H, 0f);
                        for (int i = 1; i <= 6; i++)
                        {
                            float t = i / 6f;
                            float a = t * math.PI * 3f;
                            float3 axis = t < 0.5f ? math.lerp(ankle, knee, t * 2f) : math.lerp(knee, hip, t * 2f - 1f);
                            float rad = (t < 0.5f ? r.CalfR : r.ThighR) * 1.35f;
                            float3 at = axis + new float3(math.cos(a) * rad, 0f, math.sin(a) * rad);
                            b.Tube(prev, at, 0.005f * r.H, 0.005f * r.H, vine, vine, 4);
                            b.Panel(at, at + new float3(side * 0.03f * r.H, 0.012f * r.H, 0f), at + new float3(side * 0.015f * r.H, 0.03f * r.H, 0.01f * r.H), leaf);
                            prev = at;
                        }

                        b.Leg = 0;
                        break;
                    }
                    case ArchRegion.Lava:
                    {
                        // Heat vents across the back, glowing, and soot up both shins from walking on cinders.
                        Ride(b, glow, RideBody);
                        for (int i = 0; i < 3; i++)
                        {
                            float y01 = 0.85f - 0.15f * i;
                            TorsoLine(glow, chassis, r, -r.TrunkX * 0.5f, y01, r.TrunkX * 0.5f, y01, false, 0.008f * r.H, Hex(0xFF7A30));
                        }

                        Ride(b, glow, RideFree);
                        for (int s = -1; s <= 1; s += 2)
                        {
                            float3 knee = s < 0 ? r.KneeL : r.KneeR, ankle = s < 0 ? r.AnkleL : r.AnkleR;
                            b.Leg = s;
                            b.Tube(math.lerp(knee, ankle, 0.55f), math.lerp(knee, ankle, 0.95f), r.CalfR * 1.5f, r.AnkleRad * 1.5f, Hex(0x2A2420), Hex(0x1A1614), 6);
                            b.Leg = 0;
                        }

                        break;
                    }
                    case ArchRegion.Ice:
                    {
                        // A fur ruff round the neck against the cold, and rime on the shoulders.
                        Ride(b, glow, RideBody);
                        b.Hoop(r.Neck - new float3(0f, 0.015f * r.H, 0f), r.NeckR * 2.6f, r.NeckR * 1.1f, Hex(0xE8E4DA));
                        for (int s = -1; s <= 1; s += 2)
                        {
                            float3 sh = s < 0 ? r.ShoulderL : r.ShoulderR;
                            b.Ball(sh + new float3(0f, r.ArmR * 1.2f, 0f), new float3(r.ArmR * 1.4f, r.ArmR * 0.3f, r.ArmR * 1.3f), Hex(0xE6F2FA), 6, 3, 0f);
                        }

                        Ride(b, glow, RideFree);
                        break;
                    }
                    case ArchRegion.Storm:
                    {
                        // A lightning rod off the back of the head, earthed by a copper strap down the back.
                        Ride(b, glow, RideHead);
                        float3 foot = r.Head + new float3(-side * 0.5f, 0.3f, -0.7f) * r.HeadR;
                        float3 tip = foot + new float3(0f, 0.12f * r.H, -0.01f * r.H);
                        b.Tube(foot, tip, 0.006f * r.H, 0.003f * r.H, Hex(0xB87333), Hex(0xB87333), 4);
                        glow.Ball(tip, new float3(0.01f * r.H), Hex(0xBFE8FF), 5, 3);
                        Ride(b, glow, RideBody);
                        TorsoLine(b, chassis, r, -side * r.TrunkX * 0.3f, 1f, -side * r.TrunkX * 0.3f, 0f, false, 0.014f * r.H, Hex(0xB87333));
                        Ride(b, glow, RideFree);
                        break;
                    }
                    case ArchRegion.Crystal:
                    {
                        // Crystals grown through the plating at one shoulder and the back, lit from within.
                        Ride(b, glow, RideBody);
                        Color shard = Hex(RegionGlow[(int)ArchRegion.Crystal]);
                        int n = 2 + (int)tv.NextUInt(3);
                        for (int i = 0; i < n; i++)
                        {
                            float3 at = i == 0 ? shoulder + new float3(0f, r.ArmR, 0f)
                                : OnTorso(chassis, r, (2f * tv.NextFloat() - 1f) * r.TrunkX * 0.7f, tv.NextFloat(), false);
                            float3 grow = (i == 0 ? new float3(side * 0.3f, 1f, 0f) : new float3(0f, 0.4f, -1f)) * (0.08f + 0.06f * tv.NextFloat()) * r.H;
                            float w = 0.02f * r.H;
                            glow.Panel(at + new float3(-w, 0f, 0f), at + new float3(w, 0f, 0f), at + grow, shard);
                            glow.Panel(at + new float3(0f, 0f, -w), at + new float3(0f, 0f, w), at + grow, Shade(shard, 0.85f));
                        }

                        Ride(b, glow, RideFree);
                        break;
                    }
                    default:
                    {
                        // Twilight: a paper lantern hung from the hip for the long dusk.
                        float3 hip = side < 0 ? r.HipL : r.HipR;
                        float3 hook = hip + new float3(side * r.TrunkX * 0.4f, 0f, r.TrunkZ * 0.6f);
                        float3 lamp = hook - new float3(0f, 0.08f * r.H, 0f);
                        b.Tube(hook, lamp, 0.002f * r.H, 0.002f * r.H, Hex(0x2A2020), Hex(0x2A2020), 3);
                        glow.Ball(lamp - new float3(0f, 0.03f * r.H, 0f), new float3(0.025f * r.H, 0.035f * r.H, 0.025f * r.H), Hex(RegionGlow[(int)ArchRegion.Twilight]), 8, 5);
                        b.Hoop(lamp, 0.018f * r.H, 0.003f * r.H, Hex(0x7A1E28));
                        b.Hoop(lamp - new float3(0f, 0.06f * r.H, 0f), 0.018f * r.H, 0.003f * r.H, Hex(0x7A1E28));
                        break;
                    }
                }
            }

            // Era fitting (時代): what the town's own age bolts on, whatever the chassis. One in two.
            if (tv.NextFloat() < 0.5f)
            {
                Ride(b, glow, RideBody);
                float3 chest = OnTorso(chassis, r, -side * r.TrunkX * 0.45f, 0.8f, true);
                switch (spec.Era)
                {
                    case ArchEra.Primal:
                        // A charm string of bone beads across the chest.
                        for (int i = 0; i < 7; i++)
                        {
                            float t = i / 6f;
                            float3 at = OnTorso(chassis, r, math.lerp(-r.TrunkX * 0.7f, r.TrunkX * 0.7f, t), 1f - 0.35f * math.sin(t * math.PI), true);
                            b.Ball(at, new float3((i == 3 ? 0.014f : 0.008f) * r.H), look.Bone, 5, 3);
                        }

                        break;
                    case ArchEra.Agrarian:
                        // A cow bell at the throat, so the field hands hear it coming.
                        float3 bell = OnTorso(chassis, r, 0f, 0.95f, true);
                        b.Tube(bell + new float3(0f, 0.02f * r.H, 0f), bell + new float3(0f, -0.02f * r.H, 0.01f * r.H), 0.012f * r.H, 0.022f * r.H,
                            Hex(0xB8862A), Hex(0x8A6220), 6);
                        break;
                    case ArchEra.Mercantile:
                        // A guild licence plate riveted over the heart.
                        b.Slab(chest - new float3(0.025f * r.H, 0f, 0f), chest + new float3(0.025f * r.H, 0f, 0f), 0.035f * r.H, 0.006f * r.H, Hex(0xC8A040));
                        break;
                    case ArchEra.Industrial:
                        // A serial plate and hazard paint on one knee.
                        b.Slab(chest - new float3(0.03f * r.H, 0f, 0f), chest + new float3(0.03f * r.H, 0f, 0f), 0.018f * r.H, 0.006f * r.H, Hex(0xD8D8D0));
                        Ride(b, glow, RideFree);
                        b.Leg = side;
                        b.Ball(side < 0 ? r.KneeL : r.KneeR, new float3(r.KneeRad * 1.45f, r.KneeRad * 0.6f, r.KneeRad * 1.45f), Hex(0xE0B030), 8, 3);
                        b.Leg = 0;
                        break;
                    case ArchEra.Steampunk:
                    {
                        // A pressure gauge on the chest, needle set by the stream, and a valve wheel on one shoulder.
                        b.Ball(chest, new float3(0.022f * r.H, 0.022f * r.H, 0.008f * r.H), Hex(0xB8862A), 10, 3);
                        b.Ball(chest + new float3(0f, 0f, 0.005f * r.H), new float3(0.018f * r.H, 0.018f * r.H, 0.006f * r.H), Hex(0xF0E8D0), 10, 3);
                        float a = math.lerp(0.3f, 2.8f, tv.NextFloat());
                        b.Slab(chest + new float3(0f, 0f, 0.011f * r.H), chest + new float3(math.cos(a), math.sin(a), 0f) * 0.015f * r.H + new float3(0f, 0f, 0.011f * r.H),
                            0.003f * r.H, 0.002f * r.H, Hex(0xB83A2A));
                        b.Hoop(shoulder + new float3(0f, r.ArmR * 1.4f, 0f), r.ArmR * 0.8f, r.ArmR * 0.15f, Hex(0xB83A2A));
                        break;
                    }
                    case ArchEra.Future:
                        // A floating sensor ring above the head.
                        Ride(b, glow, RideHead);
                        glow.Hoop(r.Head + new float3(0f, 1.35f, 0f) * r.HeadR, 0.7f * r.HeadR, 0.04f * r.HeadR, light);
                        break;
                    case ArchEra.Wasteland:
                        // Scavenged spikes bolted along one shoulder.
                        for (int i = 0; i < 3; i++)
                        {
                            float3 at = shoulder + new float3(side * r.ArmR * (0.6f * i - 0.4f), r.ArmR * 1.1f, (i - 1) * r.ArmR * 0.6f);
                            b.Tube(at, at + new float3(side * 0.01f * r.H, 0.05f * r.H, 0f), r.ArmR * 0.3f, 0.001f, Hex(0x5A5A58), Hex(0x8A8A86), 4);
                        }

                        break;
                    default:
                        // Ancient: worn glyph bands, the colour gone to the stone's own.
                        TorsoLine(b, chassis, r, -r.TrunkX, 0.4f, r.TrunkX, 0.4f, true, 0.012f * r.H, Shade(Hex(ChassisTones[chassis][1]), 0.9f));
                        TorsoLine(b, chassis, r, -r.TrunkX, 0.4f, r.TrunkX, 0.4f, false, 0.012f * r.H, Shade(Hex(ChassisTones[chassis][1]), 0.9f));
                        break;
                }

                Ride(b, glow, RideFree);
            }

            // Years in service (出廠年數) and upkeep: rust or lichen patches, and past repairs that never matched.
            Ride(b, glow, RideBody);
            int patches = (int)math.round(spec.Age01 * 3f + (1f - spec.Health01) * 3f + tv.NextFloat());
            Color worn = chassis == 4 ? Hex(0x5A4A2E) : chassis == 5 ? Hex(0x5A7A3A) : Pick(RustTones, ref tv);
            for (int i = 0; i < patches; i++)
            {
                bool front = tv.NextUInt(2) == 0;
                float3 at = OnTorso(chassis, r, (2f * tv.NextFloat() - 1f) * r.TrunkX * 0.8f, tv.NextFloat(), front);
                float w = (0.012f + 0.02f * tv.NextFloat()) * r.H;
                b.Ball(at, new float3(w, w * 0.7f, 0.004f * r.H), worn, 5, 2);
            }

            Ride(b, glow, RideFree);
            if (spec.Health01 < 0.5f && tv.NextFloat() < 0.6f)
            {
                // One forearm replaced from another make of machine.
                int other = (chassis + 1 + (int)tv.NextUInt(ChassisCount - 1)) % ChassisCount;
                int arm = tv.NextUInt(2) == 0 ? -1 : 1;
                float3 elbow = arm < 0 ? r.ElbowL : r.ElbowR, hand = arm < 0 ? r.HandL : r.HandR;
                b.Tube(math.lerp(elbow, hand, 0.15f), math.lerp(elbow, hand, 0.82f), r.ForeR * 1.55f, r.WristR * 1.55f, Hex(ChassisTones[other][0]), Hex(ChassisTones[other][1]), 6);
            }
        }
    }
}
