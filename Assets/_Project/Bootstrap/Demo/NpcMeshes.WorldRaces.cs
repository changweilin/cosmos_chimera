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
        // Snout lengths in head radii of the muzzled heads.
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


        // PA-22: Clash Royale miniature clay tonal grading — warm sunlight lift on crown/top planes,
        // cool plum-slate grounding on underside/shadow planes (zero extra shader passes or VRAM).
        private static Color ClayTop(Color c, float boost = 1.06f) =>
            Color.Lerp(Shade(c, boost), Hex(0xFFF2D6), 0.10f);


        private static Color ClayBottom(Color c, float dim = 0.80f) =>
            Color.Lerp(Shade(c, dim), Hex(0x2E344A), 0.14f);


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


        // First draw of the head stream after HeadStream for the muzzled heads: kept in that place so existing residents
        // keep their snouts.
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


        // The second head-stream draw of a simian: the bare face's colour.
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
                    b.Tube(muzzle, muzzle + new float3(0f, -0.05f * hr, snout * hr), 0.42f * hr, 0.3f * hr, face, Shade(face, 0.92f), 7);
                    b.Ball(c + new float3(0f, 0.08f * hr, 0.55f * hr), new float3(0.62f, 0.38f, 0.4f) * hr, face, 7, 4);
                    // Round ears set low and wide, the first thing that tells a monkey from a dog-headed man.
                    float size = math.lerp(0.8f, 1.2f, hv.NextFloat()) * ear;
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.Ball(c + new float3(s * 0.95f, 0.02f, -0.05f) * hr, new float3(0.12f, 0.26f * size, 0.22f * size) * hr, Shade(face, 0.95f), 6, 4);
                    }


                    if (hv.NextUInt(3) == 0)
                    {
                        // PA-22: Cheek ruffs sculpted as solid 3-sided PrismFin whiskers for crisp 6-12 m silhouettes.
                        for (int s = -1; s <= 1; s += 2)
                        {
                            b.PrismFin(c + new float3(s * 0.7f, -0.1f, 0.3f) * hr, c + new float3(s * 0.75f, -0.45f, 0.1f) * hr,
                                c + new float3(s * 1.15f, -0.35f, -0.1f) * hr, 0.036f * hr, ClayTop(skin, 1.10f));
                        }
                    }


                    if (hv.NextUInt(5) < 2)
                    {
                        b.PrismFin(c + new float3(-0.15f, 0.9f, 0.2f) * hr, c + new float3(0.15f, 0.9f, 0.2f) * hr,
                            c + new float3(0f, 1.3f, -0.15f) * hr, 0.042f * hr, ClayBottom(skin, 0.90f));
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
                        b.Tube(root, root + new float3(0f, -0.08f * hr, len * hr), 0.16f * hr, 0.09f * hr, ClayTop(skin, 1.05f), ClayBottom(skin, 0.92f), 6);
                        b.Ball(root + new float3(0f, -0.08f * hr, len * hr), new float3(0.09f * hr), ClayBottom(skin, 0.92f), 5, 3);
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
                    b.Tube(muzzle, muzzle + new float3(0f, -0.1f * hr, snout * hr), 0.55f * hr, 0.42f * hr, skin, pale, 7);
                    b.Ball(muzzle + new float3(0f, -0.1f * hr, snout * hr), new float3(0.42f, 0.3f, 0.12f) * hr, Shade(pale, 0.9f), 6, 4);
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
                        b.Lock(a, mid, tip, c, 0.22f * hr, 0.22f * hr, ClayTop(horn, 1.04f), Shade(horn, 0.68f), 5, 7, 0.6f);
                        // Ears stick out sideways under the horns.
                        b.Tube(c + new float3(s * 0.8f, 0.35f, -0.05f) * hr, c + new float3(s * 1.25f, 0.3f, 0f) * hr, 0.14f * hr, 0.05f * hr,
                            ClayTop(skin, 1.02f), ClayBottom(skin, 0.84f), 4);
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
                    b.Tube(muzzle, muzzle + new float3(0f, -0.2f * hr, snout * hr), 0.45f * hr, 0.3f * hr, skin, Shade(skin, 0.9f), 7);
                    b.Ball(muzzle + new float3(0f, -0.25f * hr, snout * hr), new float3(0.3f, 0.22f, 0.12f) * hr, Hex(0x2A2226), 6, 3);
                    float earSize = math.lerp(0.8f, 1.2f, hv.NextFloat());
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 root = c + new float3(s * 0.4f, 0.8f, -0.05f) * hr;
                        b.Tube(root, root + new float3(s * 0.08f, 0.55f * earSize, 0.08f) * hr, 0.15f * hr, 0.02f, skin, Shade(skin, 0.8f), 4);
                    }


                    // PA-22: Sculpted 3-sided PrismFin mane tufts with warm-top / cool-bottom clay contrast.
                    int tufts = 5 + (int)hv.NextUInt(4);
                    for (int i = 0; i < tufts; i++)
                    {
                        float k = i / (float)(tufts - 1);
                        float3 root = c + new float3(0f, (0.9f - 1.3f * k) * hr, (0.1f - 0.85f * k) * hr);
                        Color maneTone = (i & 1) == 0 ? ClayTop(look.Hair, 1.05f) : ClayBottom(look.Hair, 0.88f);
                        b.PrismFin(root + new float3(-0.08f * hr, 0f, 0.1f * hr), root + new float3(0.08f * hr, 0f, -0.1f * hr),
                            root + new float3((i & 1) == 0 ? -0.3f * hr : 0.3f * hr, 0.1f * hr, -0.45f * hr), 0.040f * hr, maneTone);
                    }


                    if (hv.NextUInt(4) == 0)
                    {
                        b.BevelSlab(c + new float3(0f, 0.55f, 0.75f) * hr, muzzle + new float3(0f, 0.2f * hr, snout * 0.6f * hr), 0.18f * hr, 0.038f * hr,
                            Hex(0xF0ECE4), 0.24f);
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
                    b.Tube(brow, brow + new float3(0f, 0.12f, rostrum) * hr, 0.12f * hr, 0.01f, ClayTop(skin, 1.06f), ClayBottom(skin, 0.78f), 4);
                    if (hv.NextUInt(3) == 0)
                    {
                        for (int i = 1; i <= 3; i++)
                        {
                            float3 at = brow + new float3(0f, 0.12f, rostrum) * hr * (i / 4f);
                            b.PrismFin(at, at + new float3(0f, 0f, 0.1f * hr), at + new float3(0f, 0.12f * hr, -0.02f * hr), 0.022f * hr, ClayTop(skin, 0.96f));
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


                    // PA-22: Sculpted 3-sided PrismFin mouthpart plates with cool-bottom carapace shadow.
                    for (int i = -2; i <= 2; i++)
                    {
                        float3 at = c + new float3(i * 0.12f, -0.45f, 0f) * hr;
                        at.z = c.z + hs.Front(i * 0.12f, -0.45f) * hr;
                        b.PrismFin(at, at + new float3(0.06f * hr, 0f, 0f), at + new float3(0.03f * hr, -0.2f * hr, 0.04f * hr), 0.018f * hr, ClayBottom(skin, 0.82f));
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
                        Color starGlow = Color.Lerp(look.Accent, Color.white, 0.35f);
                        // PA-22: Thin sculpted 4-point BevelSlab star-crest bezel framing the forehead constellation.
                        float3 crestAt = c + new float3(0f, 0.55f, hs.Front(0f, 0.55f) + 0.008f) * hr;
                        Color crestMetal = ClayTop(Color.Lerp(look.Metal, look.Accent, 0.35f), 1.08f);
                        b.BevelSlab(crestAt - new float3(0f, 0.14f, 0f) * hr, crestAt + new float3(0f, 0.14f, 0f) * hr, 0.055f * hr, 0.020f * hr, crestMetal, 0.26f);
                        b.BevelSlab(crestAt - new float3(0.14f, 0f, 0f) * hr, crestAt + new float3(0.14f, 0f, 0f) * hr, 0.020f * hr, 0.055f * hr, crestMetal, 0.26f);
                        for (int i = 0; i < lights; i++)
                        {
                            float x = (i - (lights - 1) * 0.5f) * 0.16f, y = 0.55f + 0.08f * math.abs(i - (lights - 1) * 0.5f);
                            glow.Ball(c + new float3(x, y, hs.Front(x, y) + 0.014f) * hr, new float3(0.045f * hr), starGlow, 5, 3);
                        }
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
                    Ears(b, c, hr, earSide, skin, 0.18f * ear, 0.2f, 0.05f * ear);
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
                        {
                            // Clockwork: a round brass dome with a single lens and sculpted PA-22 brass brow crest.
                            b.Ball(c, new float3(0.95f, 0.95f * tall, 0.95f) * hr, plate, 10, 6);
                            b.Hoop(c + new float3(0f, 0.05f * hr, 0f), 0.97f * hr, 0.06f * hr, trim);
                            // PA-22: Thin beveled polished-brass forehead ornament catching crown rim highlights.
                            Color brassCrest = ClayTop(Hex(0xCFA03A), 1.05f);
                            float3 browC = c + new float3(0f, 0.50f * tall, 0.86f) * hr;
                            b.BevelSlab(browC - new float3(0f, 0.14f, 0f) * hr, browC + new float3(0f, 0.16f, -0.03f) * hr, 0.28f * hr, 0.07f * hr, brassCrest, 0.24f);
                            for (int s = -1; s <= 1; s += 2)
                            {
                                b.PrismFin(browC + new float3(s * 0.12f, 0.09f, -0.02f) * hr, browC + new float3(s * 0.12f, -0.08f, -0.02f) * hr,
                                    browC + new float3(s * 0.42f, 0.04f, -0.14f) * hr, 0.026f * hr, brassCrest);
                            }


                            b.Tube(c + new float3(0f, 0.95f * tall, 0f) * hr, c + new float3(0f, 1.25f * tall, 0f) * hr, 0.1f * hr, 0.06f * hr, trim, trim, 5);
                            break;
                        }
                        case 1:
                            // Industrial: a squared helm with beveled PA-22 slot visor and crown warning plate.
                            b.Ellipsoid(c, new float3(0.95f, 0f, 0f) * hr, new float3(0f, 0.9f * tall, 0f) * hr, new float3(0f, 0f, 0.95f) * hr, plate, 4, 3);
                            // The visor stands proud of the helm front (0.95 head radii), or the helm swallows it.
                            b.BevelSlab(c + new float3(-0.6f, 0.05f, 0.93f) * hr, c + new float3(0.6f, 0.05f, 0.93f) * hr, 0.24f * hr, 0.16f * hr, visor, 0.22f);
                            b.BevelSlab(c + new float3(-0.5f, 0.8f * tall, 0.3f) * hr, c + new float3(0.5f, 0.8f * tall, 0.3f) * hr, 0.12f * hr, 0.08f * hr, trim, 0.22f);
                            break;
                        case 2:
                            // Sleek: an egg with a wraparound light band.
                            b.Ball(c + new float3(0f, 0.08f * hr, 0f), new float3(0.85f, 1.05f * tall, 0.92f) * hr, plate, 12, 7);
                            break;
                        case 4:
                        {
                            // Wooden mechanism: a turned wooden ball of a head, a lacquered cap band, a top peg, ear pegs
                            // and a thin PA-22 beveled twilight-vermilion forehead lacquer plaque.
                            Color vermilion = Hex(0x962430);
                            b.Ball(c, new float3(0.92f, 0.95f * tall, 0.92f) * hr, plate, 10, 6);
                            b.Ball(c + new float3(0f, 0.45f * tall, -0.05f) * hr, new float3(0.96f, 0.6f * tall, 0.96f) * hr, trim, 10, 4, 0f);
                            b.BevelSlab(c + new float3(0f, 0.42f * tall, 0.89f) * hr, c + new float3(0f, 0.68f * tall, 0.82f) * hr, 0.34f * hr, 0.055f * hr, ClayTop(vermilion, 1.04f), 0.24f);
                            b.Ball(c + new float3(0f, 1.0f * tall, 0f) * hr, new float3(0.18f, 0.14f, 0.18f) * hr, trim, 6, 3);
                            for (int s = -1; s <= 1; s += 2)
                            {
                                b.Ball(c + new float3(s * 0.92f, -0.05f, 0f) * hr, new float3(0.12f, 0.16f, 0.16f) * hr, trim, 6, 3);
                            }


                            break;
                        }
                        case 5:
                        {
                            // Stone temple: PA-22 beveled monolith head block under a chamfered lintel, lit rune on the brow.
                            b.BevelSlab(c - new float3(0f, 0.9f * tall, 0f) * hr, c + new float3(0f, 0.8f * tall, 0f) * hr, 1.8f * hr, 1.8f * hr, ClayTop(plate, 1.03f), 0.20f);
                            b.BevelSlab(c + new float3(-0.95f, 0.85f * tall, 0f) * hr, c + new float3(0.95f, 0.85f * tall, 0f) * hr, 1.1f * hr, 0.22f * hr, ClayBottom(trim, 0.94f), 0.24f);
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
                        Color fanTone = (i & 1) == 0 ? ClayTop(look.Skin, 1.04f - 0.04f * math.abs(i)) : ClayBottom(look.Skin, 0.92f - 0.04f * math.abs(i));
                        b.PrismFin(hub + new float3(-0.02f * r.H, 0f, 0f), hub + new float3(0.02f * r.H, 0f, 0f), tip, 0.008f * r.H, fanTone);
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
                    for (int i = 0; i < 5; i++)
                    {
                        float3 at = math.lerp(back + new float3(0f, 0.04f * r.H, 0f), r.Hip + new float3(0f, 0f, -r.TrunkZ * 0.9f), i / 4f);
                        b.Ball(at, new float3(r.TrunkX * 0.85f, 0.025f * r.H, r.TrunkZ * 0.45f), Shade(look.Skin, (i & 1) == 0 ? 1f : 0.9f), 7, 3, 0f);
                    }


                    break;
                case NpcRace.Crabfolk:
                    CrabBody(b, glow, spec, r, look, ref pv);
                    break;
                case NpcRace.Starborn:
                {
                    // PA-22: Sculpted astral back ornament (thin beveled spine diamond + paired PrismFin star-wings)
                    // for unmistakable 6-12 m rear silhouette without inflating flat plates into blocks.
                    float3 hub = back + new float3(0f, 0.02f * r.H, -0.03f * r.H);
                    Color crestTone = ClayTop(Color.Lerp(look.Metal, look.Accent, 0.35f), 1.06f);
                    Color starGlow = Color.Lerp(look.Accent, Color.white, 0.35f);
                    b.BevelSlab(hub - new float3(0f, 0.055f * r.H, 0f), hub + new float3(0f, 0.055f * r.H, 0f),
                        0.036f * r.H, 0.012f * r.H, crestTone, 0.26f);
                    glow.Ball(hub + new float3(0f, 0f, -0.008f * r.H), new float3(0.014f * r.H, 0.018f * r.H, 0.009f * r.H), starGlow, 6, 3);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.PrismFin(hub + new float3(s * 0.016f * r.H, 0.025f * r.H, 0f),
                            hub + new float3(s * 0.016f * r.H, -0.020f * r.H, 0f),
                            hub + new float3(s * 0.11f * r.H, 0.065f * r.H, -0.035f * r.H), 0.008f * r.H, crestTone);
                    }


                    break;
                }
                case NpcRace.Mantid:
                    // PA-22: Folded forearm scythe blades upgraded from zero-thickness Panel to solid 3-sided PrismFin.
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.Zone = s < 0 ? ZoneHandL : ZoneHandR;
                        float3 elbow = s < 0 ? r.ElbowL : r.ElbowR, hand = s < 0 ? r.HandL : r.HandR;
                        float3 outer = new float3(s * r.ForeR * 0.6f, 0f, -r.ForeR * 0.4f);
                        float3 a = math.lerp(elbow, hand, 0.1f) + outer, e = math.lerp(elbow, hand, 0.95f) + outer;
                        b.PrismFin(a, e, math.lerp(a, e, 0.35f) + new float3(s * 0.03f * r.H, 0.01f * r.H, -0.05f * r.H), 0.014f * r.H, ClayTop(look.Skin, 0.92f));
                    }


                    b.Zone = ZoneDefault;
                    break;
                case NpcRace.Automaton:
                    AutomatonBody(b, glow, spec, r, look, back);
                    break;
                case NpcRace.Skeleton:
                    SkeletonTrappings(b, glow, spec, r, look);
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
                    // PA-22: Chamfered BevelSlab cab & bumper catching chunky rim highlights, solid PrismFin hazard stripes.
                    b.BevelSlab(r.Hip, r.Chest + new float3(0f, 0.03f * r.H, 0f), r.TrunkX * 2.5f, r.TrunkZ * 2.4f, ClayTop(plate, 1.03f), 0.20f);
                    b.BevelSlab(r.Hip - new float3(0f, 0.03f * r.H, 0f), r.Hip + new float3(0f, 0.04f * r.H, 0f), r.TrunkX * 2.6f, r.TrunkZ * 2.5f, ClayBottom(trim, 0.94f), 0.22f);
                    for (int i = 0; i < 4; i++)
                    {
                        float x = (i - 1.5f) * r.TrunkX * 0.55f;
                        float3 at = new float3(r.Waist.x + x, r.Waist.y, r.Waist.z + r.TrunkZ * 1.22f);
                        b.PrismFin(at + new float3(-0.1f * r.TrunkX, -0.03f * r.H, 0f), at + new float3(0.12f * r.TrunkX, -0.03f * r.H, 0f),
                            at + new float3(0.2f * r.TrunkX, 0.03f * r.H, 0f), 0.004f * r.H, dark);
                    }


                    float3 grille = new float3(0f, front.y + 0.02f * r.H, r.Chest.z + r.TrunkZ * 1.22f);
                    b.BevelSlab(grille - new float3(r.TrunkX * 0.5f, 0f, 0f), grille + new float3(r.TrunkX * 0.5f, 0f, 0f), 0.035f * r.H, 0.01f * r.H, dark, 0.22f);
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
                        // Depths are the ring's corner radius; a six-sided ring's flat faces sit at cos 30° of it, and at
                        // 1.25 the front and back faces fell level with the frame's chest, which showed through as a dark
                        // sliver down the middle.
                        new Ring(r.Hip - new float3(0f, 0.02f * r.H, 0f), r.TrunkX * 0.95f, r.TrunkZ * 1.25f, trim),
                        new Ring(r.Waist, r.TrunkX * 0.92f, r.TrunkZ * 1.3f, plate),
                        new Ring(r.Chest - new float3(0f, 0.05f * r.H, 0f), r.TrunkX * 1.15f, r.TrunkZ * 1.45f, plate),
                        new Ring(r.Chest + new float3(0f, 0.02f * r.H, 0f), r.TrunkX * 0.85f, r.TrunkZ * 1.15f, plate),
                    }, 6, true, true);
                    Color lacquerSlat = Color.Lerp(trim, Hex(0x962430), 0.42f);
                    for (int i = 0; i < 3; i++)
                    {
                        float y = math.lerp(belly.y, r.Chest.y - 0.05f * r.H, i / 2f);
                        float w = r.TrunkX * (0.8f + 0.1f * i);
                        // PA-22: Thin beveled vermilion-lacquer rib plates preserving flat profile.
                        b.BevelSlab(new float3(-w, y, r.Chest.z + r.TrunkZ * 1.28f), new float3(w, y, r.Chest.z + r.TrunkZ * 1.28f), 0.012f * r.H, 0.014f * r.H, lacquerSlat, 0.22f);
                    }


                    float3 hatch = new float3(r.TrunkX * 0.35f, math.lerp(belly.y, r.Chest.y, 0.55f), r.Chest.z + r.TrunkZ * 1.32f);
                    float g = 0.035f * r.H * math.lerp(0.85f, 1.15f, av.NextFloat());
                    b.Ball(hatch, new float3(g * 1.3f, g * 1.3f, 0.008f * r.H), dark, 4, 2);
                    for (int k = 0; k < 6; k++)
                    {
                        float a = k * math.PI / 3f;
                        b.Slab(hatch, hatch + new float3(math.cos(a) * g, math.sin(a) * g, 0.006f * r.H), 0.012f * r.H, 0.012f * r.H, plate);
                    }


                    float3 crank = back + new float3(0f, -0.04f * r.H, -0.04f * r.H);
                    b.Tube(back + new float3(0f, -0.04f * r.H, 0f), crank, 0.01f * r.H, 0.01f * r.H, trim, trim, 5);
                    b.BevelSlab(crank, crank + new float3(0.06f * r.H, 0f, 0f), 0.014f * r.H, 0.014f * r.H, trim, 0.22f);
                    b.Tube(crank + new float3(0.06f * r.H, 0f, 0f), crank + new float3(0.06f * r.H, 0f, -0.04f * r.H), 0.012f * r.H, 0.012f * r.H, plate, plate, 5);
                    break;
                }
                case 5:
                {
                    // PA-22: Chamfered BevelSlab stone guardian blocks with warm-top / cool-bottom clay contrast.
                    b.BevelSlab(r.Waist + new float3(0f, 0.02f * r.H, 0f), r.Chest + new float3(0f, 0.03f * r.H, 0f), r.TrunkX * 2.6f, r.TrunkZ * 2.4f, ClayTop(plate, 1.04f), 0.20f);
                    b.BevelSlab(r.Hip - new float3(0f, 0.02f * r.H, 0f), r.Waist + new float3(0f, 0.02f * r.H, 0f), r.TrunkX * 1.9f, r.TrunkZ * 2f, ClayBottom(plate, 0.88f), 0.20f);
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
                        // PA-22: Thin beveled repair plates preserving flat 0.012*H thickness while catching rim highlights.
                        b.BevelSlab(at - new float3(0f, w * 0.4f, 0f), at + new float3(0f, w * 0.4f, 0f), w * 1.2f, 0.012f * r.H, (i & 1) == 0 ? trim : Shade(trim, 1.25f), 0.24f);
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
                    // PA-22: Chamfered stone pauldron block catching warm crown highlight.
                    b.BevelSlab(shoulder + new float3(s * 0.01f * r.H, -r.ArmR * 0.6f, 0f), shoulder + new float3(s * 0.01f * r.H, r.ArmR * 1.4f, 0f),
                        r.ArmR * 3.6f, r.ArmR * 3.2f, ClayTop(plate, 1.04f), 0.22f);
                    continue;
                }


                float k = chassis == 1 ? 2.6f : chassis == 2 ? 1.5f : mismatched ? 2.5f : chassis == 4 ? 1.6f : 1.9f;
                Color cap = chassis == 1 || mismatched ? plate : trim;
                b.Ball(shoulder + new float3(s * 0.01f * r.H, 0.02f * r.H, 0f), new float3(r.ArmR * k, r.ArmR * k * 0.65f, r.ArmR * k * 0.9f), cap, 8, 4, 0f);
            }


            for (int s = -1; s <= 1; s += 2)
            {
                float3 shoulder = s < 0 ? r.ShoulderL : r.ShoulderR, elbow = s < 0 ? r.ElbowL : r.ElbowR, hand = s < 0 ? r.HandL : r.HandR;
                float3 hip = s < 0 ? r.HipL : r.HipR, knee = s < 0 ? r.KneeL : r.KneeR, ankle = s < 0 ? r.AnkleL : r.AnkleR;
                // Turned wood and composite are round, hewn stone is square.
                int sides = chassis == 2 ? 10 : chassis == 5 ? 4 : 6;
                b.Zone = s < 0 ? ZoneArmL : ZoneArmR;
                glow.Zone = s < 0 ? ZoneArmL : ZoneArmR;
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


                b.Zone = ZoneDefault;
                glow.Zone = ZoneDefault;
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
        private static float3 OnTorso(int chassis, in Rig r, float x, float y01, bool front, float extra = 0f)
        {
            float lift = 0.004f * r.H + extra;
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
                    float rx = r.TrunkX * (chassis == 0 ? 1.05f : 1.0f), rz = r.TrunkZ * (chassis == 0 ? 1.25f : 1.22f);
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
        private static void TorsoLine(Fig f, int chassis, in Rig r, float x0, float y0, float x1, float y1, bool front, float width, Color tone,
            float extra = 0f)
        {
            const int Pieces = 4;
            float3 prev = OnTorso(chassis, r, x0, y0, front, extra);
            bool across = math.abs(x1 - x0) > math.abs(y1 - y0) * r.TrunkX * 4f;
            for (int i = 1; i <= Pieces; i++)
            {
                float t = i / (float)Pieces;
                float3 next = OnTorso(chassis, r, math.lerp(x0, x1, t), math.lerp(y0, y1, t), front, extra);
                // Slab puts its width along X unless the piece itself runs along X; a line across the chest is then as
                // tall as `width` and only paint-thin out of the surface.
                if (across)
                    f.Slab(prev, next, 0.005f * r.H, width, tone);
                else
                    f.Slab(prev, next, width, 0.005f * r.H, tone);
                prev = next;
            }
        }


        // REQ: user 2026-11-26 (附加組件必須細節繪製到不會讓玩家以為是異常色塊) — every trapping is drawn with the parts that
        // say what it is: a plate has a rim and rivets, rust has a dark core and a drip, a vent has its louvre frame, a band
        // its edge trims. A plain lump of colour on a machine reads as a rendering fault, not as a fitting.
        private static void Rivet(Fig f, float3 at, float h, Color tone) => f.Ball(at, new float3(0.0045f * h), Shade(tone, 0.6f), 4, 2);


        // A riveted plate facing out of the torso (front or back): a darker rim behind the face, a rivet at each corner.
        private static void Plate(Fig f, float3 at, float w, float hgt, float h, Color tone, bool front)
        {
            float s = front ? 1f : -1f;
            f.Slab(at - new float3(0f, hgt * 0.5f + 0.003f * h, 0f), at + new float3(0f, hgt * 0.5f + 0.003f * h, 0f), w + 0.006f * h, 0.006f * h, Shade(tone, 0.55f));
            float3 face = at + new float3(0f, 0f, s * 0.003f * h);
            f.BevelSlab(face - new float3(0f, hgt * 0.5f, 0f), face + new float3(0f, hgt * 0.5f, 0f), w, 0.006f * h, tone, 0.24f);
            for (int cx = -1; cx <= 1; cx += 2)
            {
                for (int cy = -1; cy <= 1; cy += 2)
                {
                    Rivet(f, face + new float3(cx * (w * 0.5f - 0.006f * h), cy * (hgt * 0.5f - 0.006f * h), s * 0.004f * h), h, tone);
                }
            }
        }


        // PA-22: Sculpted faceted crystal — chunky 1-step BevelSlab prism shaft + 4 solid PrismFin apex facets
        // preserving PA-13 alternating facet contrast (0.68f) and glowing tip highlight (1.18f) with half the vertices.
        private static void Shard(Fig body, Fig glow, float3 foot, float3 tip, float rad, Color tone)
        {
            float3 along = math.normalizesafe(tip - foot, new float3(0f, 1f, 0f));
            float3 u = math.normalizesafe(math.cross(along, new float3(0.3f, 0.2f, 1f)));
            float3 v = math.cross(along, u);
            var ring = new[] { u, v, -u, -v };
            float3 shoulder = math.lerp(foot, tip, 0.68f);
            glow.BevelSlab(foot, shoulder, rad * 1.85f, rad * 1.85f, tone, 0.24f);
            for (int k = 0; k < 4; k++)
            {
                float3 a2 = shoulder + ring[k] * rad * 0.82f, c2 = shoulder + ring[(k + 1) & 3] * rad * 0.82f;
                Color t = (k & 1) == 0 ? tone : Shade(tone, 0.68f);
                glow.PrismFin(a2, c2, tip, rad * 0.24f, Shade(t, 1.18f));
            }


            body.Ball(foot, new float3(rad * 1.6f, rad * 0.8f, rad * 1.6f), ClayBottom(Hex(0x4A4650), 0.96f), 6, 3);
        }


        private static void AutomatonTrappings(Fig b, Fig glow, in NpcSpec spec, in Rig r, in Look look, float3 back, int chassis)
        {
            var tv = new Pcg32(Salt ^ spec.Seed, 0x54524150ul);
            int side = tv.NextUInt(2) == 0 ? -1 : 1;
            float3 shoulder = side < 0 ? r.ShoulderL : r.ShoulderR;
            Color light = AutomatonLight(spec);
            float h = r.H;


            // Town colour (聚落文化色): a painted band with dark edge trims round one upper arm; some also carry the town's
            // roundel on the chest (ring, field, boss), which reads as an insignia where a bare stripe read as a smear.
            if (tv.NextFloat() < 0.65f)
            {
                float3 elbow = side < 0 ? r.ElbowL : r.ElbowR;
                float3 a = math.lerp(shoulder, elbow, 0.35f), e = math.lerp(shoulder, elbow, 0.55f);
                b.Tube(a, e, r.UpperR * 1.28f, r.UpperMidR * 1.28f, look.Accent, look.Accent, 8);
                Color edge = Shade(look.Accent, 0.45f);
                b.Tube(math.lerp(a, e, -0.06f), math.lerp(a, e, 0.08f), r.UpperR * 1.34f, r.UpperR * 1.34f, edge, edge, 8);
                b.Tube(math.lerp(a, e, 0.92f), math.lerp(a, e, 1.06f), r.UpperMidR * 1.34f, r.UpperMidR * 1.34f, edge, edge, 8);
                if (tv.NextFloat() < 0.4f)
                {
                    float3 at = OnTorso(chassis, r, side * r.TrunkX * 0.4f, 0.75f, true);
                    float rr = 0.03f * h;
                    b.Ball(at, new float3(rr * 1.15f, rr * 1.15f, 0.004f * h), edge, 12, 2);
                    b.Ball(at + new float3(0f, 0f, 0.003f * h), new float3(rr, rr, 0.004f * h), look.Accent, 12, 2);
                    b.Ball(at + new float3(0f, 0f, 0.006f * h), new float3(rr * 0.6f, rr * 0.6f, 0.004f * h), look.Cloth2, 10, 2);
                    b.Ball(at + new float3(0f, 0f, 0.009f * h), new float3(rr * 0.25f, rr * 0.25f, 0.004f * h), look.Accent, 8, 2);
                }
            }


            // Region fitting (地區), as a townsperson wears the region's signature piece: seven in ten.
            if (tv.NextFloat() < 0.7f)
            {
                switch (look.PieceRegion)
                {
                    case ArchRegion.Verdant:
                    {
                        // A vine grown up one leg: a stem in turns, a pair of pointed leaves with a midrib at each turn.
                        float3 hip = side < 0 ? r.HipL : r.HipR, knee = side < 0 ? r.KneeL : r.KneeR, ankle = side < 0 ? r.AnkleL : r.AnkleR;
                        Color vine = Hex(0x3A5A22), leaf = Hex(0x5A9A34), rib = Hex(0x2A4A1A);
                        b.Leg = side;
                        float3 prev = ankle + new float3(0f, 0.02f * h, 0f);
                        for (int i = 1; i <= 8; i++)
                        {
                            float t = i / 8f;
                            float a = t * math.PI * 3.5f;
                            float3 axis = t < 0.5f ? math.lerp(ankle, knee, t * 2f) : math.lerp(knee, hip, t * 2f - 1f);
                            float rad = (t < 0.5f ? r.CalfR : r.ThighR) * 1.4f;
                            var radial = new float3(math.cos(a), 0f, math.sin(a));
                            float3 at = axis + radial * rad;
                            b.Tube(prev, at, 0.006f * h, 0.006f * h, vine, vine, 5);
                            for (int l = -1; l <= 1; l += 2)
                            {
                                float3 dir = math.normalizesafe(radial + new float3(0f, 0.6f, 0f) + l * math.cross(radial, new float3(0f, 1f, 0f)) * 0.8f);
                                float3 tip = at + dir * 0.035f * h, mid = at + dir * 0.018f * h;
                                float3 wide = math.normalizesafe(math.cross(dir, radial)) * 0.009f * h;
                                // PA-22: Solid 3-sided PrismFin leaf replacing double zero-thickness Panels.
                                b.PrismFin(mid - wide, mid + wide, tip, 0.003f * h, ClayTop(leaf, 1.04f));
                                b.Tube(at, math.lerp(at, tip, 0.85f), 0.0015f * h, 0.001f * h, rib, rib, 3);
                            }


                            prev = at;
                        }


                        b.Leg = 0;
                        break;
                    }
                    case ArchRegion.Lava:
                    {
                        // Heat vents across the back: a dark louvre frame, the glowing slot set into it, a hood over each.
                        for (int i = 0; i < 3; i++)
                        {
                            float y01 = 0.85f - 0.16f * i;
                            TorsoLine(b, chassis, r, -r.TrunkX * 0.5f, y01, r.TrunkX * 0.5f, y01, false, 0.026f * h, Hex(0x2A2624));
                            TorsoLine(glow, chassis, r, -r.TrunkX * 0.44f, y01, r.TrunkX * 0.44f, y01, false, 0.01f * h, Hex(0xFF7A30), 0.004f * h);
                            TorsoLine(b, chassis, r, -r.TrunkX * 0.5f, y01 + 0.05f, r.TrunkX * 0.5f, y01 + 0.05f, false, 0.006f * h, Hex(0x4A4440), 0.01f * h);
                        }


                        // Soot climbing both shins, its top edge licked into tongues by the heat.
                        Color soot = Hex(0x2A2420);
                        for (int s = -1; s <= 1; s += 2)
                        {
                            float3 knee = s < 0 ? r.KneeL : r.KneeR, ankle = s < 0 ? r.AnkleL : r.AnkleR;
                            b.Leg = s;
                            float3 top = math.lerp(knee, ankle, 0.6f), bottom = math.lerp(knee, ankle, 0.95f);
                            b.Tube(top, bottom, r.CalfR * 1.5f, r.AnkleRad * 1.5f, soot, Hex(0x1A1614), 8);
                            for (int k = 0; k < 8; k++)
                            {
                                float a = k * math.PI / 4f + 0.2f * s;
                                var radial = new float3(math.cos(a), 0f, math.sin(a)) * r.CalfR * 1.52f;
                                float tongue = (0.025f + 0.02f * ((k * 5 + s + 3) % 3) / 2f) * h;
                                var across = new float3(-math.sin(a), 0f, math.cos(a)) * r.CalfR * 0.35f;
                                b.PrismFin(top + radial - across, top + radial + across, top + radial * 1.01f + new float3(0f, tongue, 0f), 0.003f * h, soot);
                            }


                            b.Leg = 0;
                        }


                        break;
                    }
                    case ArchRegion.Ice:
                    {
                        // A ruff of fur tufts round the neck, and icicles hanging from both shoulder caps.
                        float3 neck = r.Neck - new float3(0f, 0.015f * h, 0f);
                        for (int k = 0; k < 12; k++)
                        {
                            float a = k * math.PI / 6f;
                            var radial = new float3(math.cos(a), 0f, math.sin(a));
                            float3 at = neck + radial * r.NeckR * 2.1f + new float3(0f, (k & 1) * 0.008f * h, 0f);
                            b.Ellipsoid(at, radial * r.NeckR * 0.9f, new float3(0f, r.NeckR * 0.55f, 0f), math.cross(radial, new float3(0f, 1f, 0f)) * r.NeckR * 0.5f,
                                (k & 1) == 0 ? Hex(0xE8E4DA) : Hex(0xC8C0B0), 6, 3);
                        }


                        Color ice = Hex(0xE0F4FF);
                        for (int s = -1; s <= 1; s += 2)
                        {
                            float3 sh = s < 0 ? r.ShoulderL : r.ShoulderR;
                            b.Ball(sh + new float3(0f, r.ArmR * 1.15f, 0f), new float3(r.ArmR * 1.3f, r.ArmR * 0.25f, r.ArmR * 1.2f), Hex(0xF0F8FF), 8, 3, 0f);
                            for (int k = 0; k < 3; k++)
                            {
                                float3 root = sh + new float3(s * r.ArmR * (1.2f + 0.3f * k), r.ArmR * 0.4f, (k - 1) * r.ArmR * 0.7f);
                                float len = (0.03f + 0.012f * ((k + (s > 0 ? 1 : 0)) % 3)) * h;
                                b.Tube(root, root - new float3(0f, len, 0f), 0.006f * h, 0.0008f * h, ice, Shade(ice, 1.12f), 5);
                            }
                        }


                        break;
                    }
                    case ArchRegion.Storm:
                    {
                        // A lightning rod behind the head on two white insulators, a lit tip, and a copper earth strap
                        // clamped to the back at both ends.
                        Color copper = Hex(0xB87333), porcelain = Hex(0xF0EEE8);
                        float3 foot = r.Head + new float3(-side * 0.5f, 0.3f, -0.7f) * r.HeadR;
                        float3 tip = foot + new float3(0f, 0.14f * h, -0.01f * h);
                        b.Tube(foot, tip, 0.006f * h, 0.003f * h, copper, copper, 5);
                        for (int k = 0; k < 2; k++)
                        {
                            float3 at = math.lerp(foot, tip, 0.2f + 0.2f * k);
                            b.Ball(at, new float3(0.014f * h, 0.005f * h, 0.014f * h), porcelain, 8, 3);
                        }


                        glow.Ball(tip, new float3(0.011f * h), Hex(0xCCF0FF), 6, 4);
                        float x = -side * r.TrunkX * 0.3f;
                        // The strap runs from the rod's foot down the neck to the back, so the rod is visibly earthed.
                        float3 top = OnTorso(chassis, r, x, 1f, false);
                        b.Tube(foot, top, 0.005f * h, 0.005f * h, copper, copper, 4);
                        TorsoLine(b, chassis, r, x, 1f, x, 0f, false, 0.014f * h, copper);
                        Plate(b, OnTorso(chassis, r, x, 0.95f, false, 0.004f * h), 0.026f * h, 0.016f * h, h, Hex(0x6A6A70), false);
                        Plate(b, OnTorso(chassis, r, x, 0.05f, false, 0.004f * h), 0.026f * h, 0.016f * h, h, Hex(0x6A6A70), false);
                        break;
                    }
                    case ArchRegion.Crystal:
                    {
                        // Crystal clusters grown through the plating at one shoulder and on the back: faceted, lit, each
                        // from a foot of rock.
                        Color shard = Hex(RegionGlow[(int)ArchRegion.Crystal]);
                        int n = 2 + (int)tv.NextUInt(3);
                        for (int i = 0; i < n; i++)
                        {
                            float3 at = i == 0 ? shoulder + new float3(0f, r.ArmR, 0f)
                                : OnTorso(chassis, r, (2f * tv.NextFloat() - 1f) * r.TrunkX * 0.6f, tv.NextFloat(), false);
                            float3 grow = i == 0 ? new float3(side * 0.3f, 1f, 0f) : new float3(0f, 0.4f, -1f);
                            float len = (0.07f + 0.05f * tv.NextFloat()) * h;
                            for (int k = -1; k <= 1; k++)
                            {
                                float3 lean = math.normalizesafe(grow + new float3(0.45f * k, 0.15f * math.abs(k), 0.3f * k));
                                Shard(b, glow, at + lean * 0.004f * h, at + lean * len * (k == 0 ? 1f : 0.6f), 0.012f * h * (k == 0 ? 1f : 0.7f), shard);
                            }
                        }


                        break;
                    }
                    case ArchRegion.Ocean:
                    {
                        // Barnacles crusted on both shins up to the tide line, each with its dark mouth, and a starfish
                        // clinging to the chest plating.
                        Color crust = Hex(0xD8D0C0), mouth = Hex(0x3A3632);
                        for (int s = -1; s <= 1; s += 2)
                        {
                            float3 knee = s < 0 ? r.KneeL : r.KneeR, ankle = s < 0 ? r.AnkleL : r.AnkleR;
                            b.Leg = s;
                            for (int k = 0; k < 6; k++)
                            {
                                float a = k * 2.3f + s;
                                var radial = new float3(math.cos(a), 0f, math.sin(a));
                                float3 at = math.lerp(knee, ankle, 0.5f + 0.08f * k) + radial * r.CalfR * 1.35f;
                                Bump(b, at, radial, 0.007f * h, crust);
                                b.Ball(at + radial * 0.007f * h, new float3(0.0025f * h), mouth, 4, 2);
                            }
                        }


                        b.Leg = 0;
                        Starfish(b, OnTorso(chassis, r, side * r.TrunkX * 0.35f, 0.6f, true, 0.004f * h), new float3(0f, 0f, 1f), 0.035f * h, Hex(0xE0703A));
                        break;
                    }
                    case ArchRegion.Gale:
                    {
                        // Sand cloth wound round both knees to keep grit out of the joints, two cord bindings over it and
                        // the loose end flapping outward.
                        Color cloth = Hex(0xC8A070), cord = Hex(0x5A3A22);
                        for (int s = -1; s <= 1; s += 2)
                        {
                            float3 hip = s < 0 ? r.HipL : r.HipR, knee = s < 0 ? r.KneeL : r.KneeR, ankle = s < 0 ? r.AnkleL : r.AnkleR;
                            b.Leg = s;
                            float3 a0 = math.lerp(knee, hip, 0.18f), a1 = math.lerp(knee, ankle, 0.22f);
                            float rad = 0.7f * (r.ThighR + r.CalfR);
                            b.Tube(a0, a1, r.ThighR * 1.35f, r.CalfR * 1.45f, cloth, Shade(cloth, 0.88f), 8);
                            b.Hoop(math.lerp(a0, a1, 0.25f), rad * 1.03f, 0.002f * h, cord);
                            b.Hoop(math.lerp(a0, a1, 0.75f), rad * 1.03f, 0.002f * h, cord);
                            float3 end = knee + new float3(s * rad, 0f, 0f);
                            b.PrismFin(end, end + new float3(s * 0.04f * h, -0.02f * h, -0.015f * h), end + new float3(s * 0.035f * h, -0.035f * h, 0.005f * h), 0.004f * h, ClayTop(cloth, 1.03f));
                        }


                        b.Leg = 0;
                        break;
                    }
                    case ArchRegion.Radiant:
                    {
                        // Two solar wings on a short mast at the upper back: a pale frame, dark cells behind it ruled into a
                        // grid, each wing on its own strut.
                        Color frame = Hex(0xC8CCD0), cell = Hex(0x1E3A6A);
                        float3 mast = OnTorso(chassis, r, 0f, 0.85f, false, 0.01f * h);
                        float3 top = mast + new float3(0f, 0.06f * h, -0.02f * h);
                        b.Tube(mast, top, 0.005f * h, 0.004f * h, Hex(0x8A9098), Hex(0x8A9098), 5);
                        for (int s = -1; s <= 1; s += 2)
                        {
                            float3 cx = top + new float3(s * 0.065f * h, -0.01f * h, -0.006f * h);
                            b.Tube(top, cx, 0.003f * h, 0.003f * h, Hex(0x8A9098), Hex(0x8A9098), 4);
                            // PA-22: Thin beveled solar wing frame preserving flat 0.006*h thickness while catching rim light.
                            b.BevelSlab(cx - new float3(0f, 0.04f * h, 0f), cx + new float3(0f, 0.04f * h, -0.01f * h), 0.1f * h, 0.006f * h, frame, 0.22f);
                            b.Slab(cx + new float3(0f, -0.036f * h, -0.0035f * h), cx + new float3(0f, 0.036f * h, -0.0135f * h), 0.092f * h, 0.003f * h, cell);
                            for (int k = 1; k <= 3; k++)
                            {
                                float x = (k - 2) * 0.023f * h;
                                b.Slab(cx + new float3(x, -0.036f * h, -0.0052f * h), cx + new float3(x, 0.036f * h, -0.0152f * h), 0.0015f * h, 0.001f * h, frame);
                            }


                            // Slab lying along X takes its width along Z and its depth along Y.
                            b.Slab(cx + new float3(-0.046f * h, 0f, -0.0102f * h), cx + new float3(0.046f * h, 0f, -0.0102f * h), 0.001f * h, 0.0015f * h, frame);
                        }


                        break;
                    }
                    case ArchRegion.Metropolis:
                    {
                        // Neon piping down both sides of the chest plating in a dark channel, and a serial plate on the back
                        // with a barcode stamped on it.
                        Color neon = Hex(RegionGlow[(int)ArchRegion.Metropolis]);
                        for (int s = -1; s <= 1; s += 2)
                        {
                            float x = s * r.TrunkX * 0.6f;
                            TorsoLine(b, chassis, r, x, 0.95f, x, 0.1f, true, 0.011f * h, Hex(0x1E2026), 0.0005f * h);
                            TorsoLine(glow, chassis, r, x, 0.95f, x, 0.1f, true, 0.006f * h, neon, 0.002f * h);
                        }


                        float3 serial = OnTorso(chassis, r, -side * r.TrunkX * 0.3f, 0.6f, false, 0.004f * h);
                        Plate(b, serial, 0.05f * h, 0.028f * h, h, Hex(0xD8DCE0), false);
                        for (int k = 0; k < 8; k++)
                        {
                            float x = (k - 3.5f) * 0.0045f * h;
                            b.Slab(serial + new float3(x, -0.008f * h, -0.0075f * h), serial + new float3(x, 0.008f * h, -0.0075f * h),
                                k % 3 == 0 ? 0.0025f * h : 0.0013f * h, 0.001f * h, Hex(0x1E2026));
                        }


                        break;
                    }
                    case ArchRegion.Twilight:
                    {
                        // A paper lantern on a cord from the hip, with its cap, ribs, rim bands and a tassel.
                        float3 hip = side < 0 ? r.HipL : r.HipR;
                        float3 hook = hip + new float3(side * r.TrunkX * 0.4f, 0f, r.TrunkZ * 0.6f);
                        float3 lamp = hook - new float3(0f, 0.11f * h, 0f);
                        Color cord = Hex(0x2A2020), lacquer = Hex(0x962430);
                        b.Tube(hook, lamp + new float3(0f, 0.035f * h, 0f), 0.002f * h, 0.002f * h, cord, cord, 3);
                        glow.Ball(lamp, new float3(0.025f * h, 0.035f * h, 0.025f * h), Hex(RegionGlow[(int)ArchRegion.Twilight]), 10, 6);
                        b.Ball(lamp + new float3(0f, 0.034f * h, 0f), new float3(0.016f * h, 0.006f * h, 0.016f * h), lacquer, 8, 3);
                        b.Ball(lamp - new float3(0f, 0.034f * h, 0f), new float3(0.016f * h, 0.006f * h, 0.016f * h), lacquer, 8, 3);
                        for (int k = 0; k < 4; k++)
                        {
                            float a = k * math.PI / 2f + 0.4f;
                            var off = new float3(math.cos(a) * 0.026f * h, 0f, math.sin(a) * 0.026f * h);
                            b.Tube(lamp + off * 0.6f + new float3(0f, 0.03f * h, 0f), lamp + off, 0.0015f * h, 0.0015f * h, lacquer, lacquer, 3);
                            b.Tube(lamp + off, lamp + off * 0.6f - new float3(0f, 0.03f * h, 0f), 0.0015f * h, 0.0015f * h, lacquer, lacquer, 3);
                        }


                        b.Tube(lamp - new float3(0f, 0.04f * h, 0f), lamp - new float3(0f, 0.075f * h, 0f), 0.004f * h, 0.002f * h, Hex(0xC8302A), Hex(0xC8302A), 5);
                        break;
                    }
                }
            }


            // Era fitting (時代): what the town's own age bolts on, whatever the chassis. One in two.
            if (tv.NextFloat() < 0.5f)
            {
                float3 chest = OnTorso(chassis, r, -side * r.TrunkX * 0.4f, 0.8f, true, 0.004f * h);
                switch (spec.Era)
                {
                    case ArchEra.Primal:
                    {
                        // A charm necklace: beads on a cord, a fang at the middle.
                        float3 prev = default;
                        for (int i = 0; i < 9; i++)
                        {
                            float t = i / 8f;
                            float3 at = OnTorso(chassis, r, math.lerp(-r.TrunkX * 0.7f, r.TrunkX * 0.7f, t), 1f - 0.35f * math.sin(t * math.PI), true, 0.006f * h);
                            if (i > 0)
                            {
                                b.Tube(prev, at, 0.0015f * h, 0.0015f * h, Hex(0x5A3A22), Hex(0x5A3A22), 3);
                            }


                            if (i == 4)
                            {
                                b.Tube(at, at - new float3(0f, 0.04f * h, -0.004f * h), 0.008f * h, 0.0008f * h, look.Bone, Shade(look.Bone, 1.08f), 5);
                            }
                            else
                            {
                                b.Ball(at, new float3((i & 1) == 0 ? 0.008f * h : 0.006f * h), (i & 1) == 0 ? look.Bone : Hex(0x8A3A2A), 6, 4);
                            }


                            prev = at;
                        }


                        break;
                    }
                    case ArchEra.Agrarian:
                    {
                        // A cow bell at the throat: its leather strap up round the neck, a flared bell with a rolled rim,
                        // the clapper showing under it.
                        float3 bell = OnTorso(chassis, r, 0f, 0.92f, true, 0.016f * h);
                        Color strap = Hex(0x5A3A22), brass = Hex(0xCFA03A);
                        b.Tube(bell + new float3(0f, 0.02f * h, 0f), r.Neck + new float3(0f, 0f, r.NeckR * 1.1f), 0.004f * h, 0.004f * h, strap, strap, 4);
                        b.Tube(bell + new float3(0f, 0.022f * h, 0f), bell - new float3(0f, 0.018f * h, 0f), 0.01f * h, 0.022f * h, brass, Shade(brass, 0.85f), 8);
                        b.Hoop(bell - new float3(0f, 0.018f * h, 0f), 0.022f * h, 0.003f * h, Shade(brass, 0.7f));
                        b.Ball(bell - new float3(0f, 0.024f * h, 0f), new float3(0.006f * h), Hex(0x3A3430), 6, 4);
                        break;
                    }
                    case ArchEra.Mercantile:
                        // A guild licence plate over the heart: riveted brass, the guild's seal and two engraved lines.
                        Plate(b, chest, 0.05f * h, 0.036f * h, h, Hex(0xC8A040), true);
                        b.Ball(chest + new float3(-0.012f * h, 0f, 0.008f * h), new float3(0.008f * h, 0.008f * h, 0.003f * h), Hex(0x8A2A22), 10, 2);
                        for (int k = 0; k < 2; k++)
                        {
                            float3 l = chest + new float3(0.01f * h, (0.006f - 0.012f * k) * h, 0.007f * h);
                            b.Slab(l - new float3(0.01f * h, 0f, 0f), l + new float3(0.01f * h, 0f, 0f), 0.002f * h, 0.003f * h, Hex(0x6A5020));
                        }


                        break;
                    case ArchEra.Industrial:
                    {
                        // A stamped serial plate (rows of dark marks) and black-and-yellow hazard rings on one knee.
                        Plate(b, chest, 0.06f * h, 0.028f * h, h, Hex(0xD8D8D0), true);
                        for (int row = 0; row < 2; row++)
                        {
                            for (int k = 0; k < 5; k++)
                            {
                                float3 m = chest + new float3((-0.018f + 0.009f * k) * h, (0.005f - 0.01f * row) * h, 0.007f * h);
                                b.Slab(m - new float3(0f, 0.003f * h, 0f), m + new float3(0f, 0.003f * h, 0f), 0.004f * h, 0.002f * h, Hex(0x2A2A2A));
                            }
                        }


                        b.Leg = side;
                        float3 knee = side < 0 ? r.KneeL : r.KneeR;
                        for (int k = 0; k < 4; k++)
                        {
                            b.Hoop(knee + new float3(0f, (k - 1.5f) * r.KneeRad * 0.45f, 0f), r.KneeRad * 1.38f, r.KneeRad * 0.24f,
                                (k & 1) == 0 ? Hex(0xE0B030) : Hex(0x1A1A1A));
                        }


                        b.Leg = 0;
                        break;
                    }
                    case ArchEra.Steampunk:
                    {
                        // A pressure gauge on the chest: brass bezel, white face, tick marks, a red needle set by the
                        // stream, and its feed pipe running up over the shoulder; a valve wheel with spokes on the
                        // other shoulder.
                        Color brass = Hex(0xCFA03A), red = Hex(0xB83A2A);
                        b.Ball(chest, new float3(0.026f * h, 0.026f * h, 0.008f * h), brass, 12, 3);
                        float3 face = chest + new float3(0f, 0f, 0.006f * h);
                        b.Ball(face, new float3(0.02f * h, 0.02f * h, 0.005f * h), Hex(0xF0E8D0), 12, 3);
                        for (int k = 0; k < 5; k++)
                        {
                            float a = math.lerp(-0.6f, 3.74f, k / 4f);
                            float3 dir = new float3(math.cos(a), math.sin(a), 0f);
                            b.Slab(face + dir * 0.013f * h + new float3(0f, 0f, 0.005f * h), face + dir * 0.018f * h + new float3(0f, 0f, 0.005f * h),
                                0.0025f * h, 0.002f * h, Hex(0x2A2A2A));
                        }


                        float needle = math.lerp(-0.6f, 3.74f, tv.NextFloat());
                        b.Slab(face + new float3(0f, 0f, 0.007f * h), face + new float3(math.cos(needle), math.sin(needle), 0f) * 0.016f * h + new float3(0f, 0f, 0.007f * h),
                            0.003f * h, 0.002f * h, red);
                        b.Ball(face + new float3(0f, 0f, 0.008f * h), new float3(0.003f * h), Hex(0x2A2A2A), 5, 3);
                        float3 over = (side > 0 ? r.ShoulderL : r.ShoulderR) + new float3(0f, r.ArmR * 1.2f, 0f);
                        b.Tube(chest + new float3(0f, 0.026f * h, 0f), over, 0.004f * h, 0.004f * h, Hex(0xB87333), Hex(0xB87333), 5);
                        float3 hub = shoulder + new float3(0f, r.ArmR * 1.5f, 0f);
                        b.Tube(hub - new float3(0f, r.ArmR * 0.5f, 0f), hub, 0.004f * h, 0.004f * h, brass, brass, 5);
                        b.Hoop(hub, r.ArmR * 0.8f, r.ArmR * 0.14f, red);
                        b.Slab(hub - new float3(r.ArmR * 0.8f, 0f, 0f), hub + new float3(r.ArmR * 0.8f, 0f, 0f), r.ArmR * 0.14f, r.ArmR * 0.12f, red);
                        b.Slab(hub - new float3(0f, 0f, r.ArmR * 0.8f), hub + new float3(0f, 0f, r.ArmR * 0.8f), r.ArmR * 0.14f, r.ArmR * 0.12f, red);
                        b.Ball(hub, new float3(r.ArmR * 0.22f), brass, 6, 3);
                        break;
                    }
                    case ArchEra.Future:
                    {
                        // A sensor ring floating over the head: the ring, three emitter nodes on it, a fainter inner ring.
                        b.Zone = ZoneHead;
                        glow.Zone = ZoneHead;
                        float3 c = r.Head + new float3(0f, 1.35f, 0f) * r.HeadR;
                        glow.Hoop(c, 0.72f * r.HeadR, 0.04f * r.HeadR, light);
                        glow.Hoop(c, 0.45f * r.HeadR, 0.02f * r.HeadR, Shade(light, 0.7f));
                        for (int k = 0; k < 3; k++)
                        {
                            float a = k * math.PI * 2f / 3f + 0.5f;
                            b.Ball(c + new float3(math.cos(a), 0f, math.sin(a)) * 0.72f * r.HeadR, new float3(0.1f * r.HeadR, 0.07f * r.HeadR, 0.1f * r.HeadR), Hex(0x3A4450), 6, 3);
                        }


                        b.Zone = ZoneDefault;
                        glow.Zone = ZoneDefault;
                        break;
                    }
                    case ArchEra.Wasteland:
                    {
                        // Scavenged spikes on a bolted plate along one shoulder, each with its nut at the root.
                        Color steel = Hex(0x5A5A58);
                        float3 baseAt = shoulder + new float3(0f, r.ArmR * 1.05f, 0f);
                        b.Ball(baseAt, new float3(r.ArmR * 1.5f, r.ArmR * 0.2f, r.ArmR * 1.3f), Hex(0x3A3836), 8, 3);
                        for (int i = 0; i < 3; i++)
                        {
                            float3 at = baseAt + new float3(side * r.ArmR * (0.6f * i - 0.6f), r.ArmR * 0.15f, (i - 1) * r.ArmR * 0.6f);
                            b.Ball(at, new float3(r.ArmR * 0.3f, r.ArmR * 0.15f, r.ArmR * 0.3f), Hex(0x8A8A86), 6, 2);
                            b.Tube(at, at + new float3(side * 0.012f * h, 0.055f * h, 0f), r.ArmR * 0.26f, 0.001f, steel, Hex(0x9A9A96), 5);
                        }


                        break;
                    }
                    default:
                    {
                        // Ancient: a carved band front and back, cut with square glyph notches.
                        Color band = Shade(Hex(ChassisTones[chassis][1]), 0.9f);
                        for (int f = 0; f < 2; f++)
                        {
                            bool front = f == 0;
                            TorsoLine(b, chassis, r, -r.TrunkX, 0.4f, r.TrunkX, 0.4f, front, 0.02f * h, band);
                            for (int k = 0; k < 5; k++)
                            {
                                float3 at = OnTorso(chassis, r, (k - 2) * r.TrunkX * 0.32f, 0.4f, front, 0.005f * h);
                                b.BevelSlab(at - new float3(0f, 0.005f * h, 0f), at + new float3(0f, 0.005f * h, 0f), 0.01f * h, 0.004f * h, Shade(band, 0.55f), 0.22f);
                            }
                        }


                        break;
                    }
                }


            }


            // Years in service (出廠年數) and upkeep. Rust: a ragged blotch, a darker pitted core and a streak run down
            // from it. Wood: a dark water stain with grain lines through it. Stone: lichen, a cluster of pale-rimmed spots.
            int patches = (int)math.round(spec.Age01 * 3f + (1f - spec.Health01) * 3f + tv.NextFloat());
            Color worn = chassis == 4 ? Hex(0x5A4A2E) : chassis == 5 ? Hex(0x5A7A3A) : Pick(RustTones, ref tv);
            for (int i = 0; i < patches; i++)
            {
                bool front = tv.NextUInt(2) == 0;
                float x = (2f * tv.NextFloat() - 1f) * r.TrunkX * 0.6f, y01 = 0.15f + 0.75f * tv.NextFloat();
                float3 at = OnTorso(chassis, r, x, y01, front);
                float w = (0.014f + 0.016f * tv.NextFloat()) * h;
                float s = front ? 1f : -1f;
                float th = 0.003f * h;
                if (chassis == 5)
                {
                    for (int k = 0; k < 5; k++)
                    {
                        float a = k * 1.9f;
                        float3 p = at + new float3(math.cos(a) * w * 0.6f, math.sin(a) * w * 0.45f, 0f);
                        float d = w * (0.3f + 0.08f * k);
                        b.Ball(p, new float3(d, d, th), Shade(worn, 1.35f), 8, 2);
                        b.Ball(p + new float3(0f, 0f, s * 0.002f * h), new float3(d * 0.7f, d * 0.7f, th), worn, 8, 2);
                    }
                }
                else if (chassis == 4)
                {
                    b.Ball(at, new float3(w, w * 0.6f, th), worn, 10, 2);
                    for (int k = -1; k <= 1; k++)
                    {
                        float3 l = at + new float3(0f, k * w * 0.3f, s * 0.002f * h);
                        b.Slab(l - new float3(w * 1.3f, 0f, 0f), l + new float3(w * 1.1f, 0f, 0f), 0.002f * h, 0.0025f * h, Shade(worn, 0.7f));
                    }
                }
                else
                {
                    b.Ball(at, new float3(w, w * 0.7f, th), worn, 9, 2);
                    b.Ball(at + new float3(w * 0.4f, -w * 0.2f, 0f), new float3(w * 0.6f, w * 0.5f, th), Shade(worn, 1.15f), 7, 2);
                    // The pitted core sits off centre and only a shade darker, and the run-off is a tapering streak wider
                    // than the blotch's neck: a dark round core over a thin drip read as a keyhole.
                    b.Ball(at + new float3(-w * 0.25f, w * 0.15f, s * 0.002f * h), new float3(w * 0.4f, w * 0.3f, th), Shade(worn, 0.8f), 7, 2);
                    float3 drip = OnTorso(chassis, r, x + w * 0.2f, math.max(0f, y01 - 0.22f), front, -0.001f * h);
                    b.PrismFin(at + new float3(-w * 0.7f, -w * 0.2f, 0f), at + new float3(w * 0.7f, -w * 0.3f, 0f), drip, 0.002f * h, Shade(worn, 1.2f));
                }
            }


            if (spec.Health01 < 0.5f && tv.NextFloat() < 0.6f)
            {
                // One forearm replaced from another make of machine, fitted with a bolted collar at the elbow.
                int other = (chassis + 1 + (int)tv.NextUInt(ChassisCount - 1)) % ChassisCount;
                int arm = tv.NextUInt(2) == 0 ? -1 : 1;
                b.Zone = arm < 0 ? ZoneHandL : ZoneHandR;
                float3 elbow = arm < 0 ? r.ElbowL : r.ElbowR, hand = arm < 0 ? r.HandL : r.HandR;
                b.Tube(math.lerp(elbow, hand, 0.15f), math.lerp(elbow, hand, 0.82f), r.ForeR * 1.55f, r.WristR * 1.55f, Hex(ChassisTones[other][0]), Hex(ChassisTones[other][1]), 6);
                float3 collar = math.lerp(elbow, hand, 0.16f);
                b.Tube(collar - (hand - elbow) * 0.04f, collar + (hand - elbow) * 0.05f, r.ForeR * 1.75f, r.ForeR * 1.75f, Hex(0x3A3836), Hex(0x3A3836), 8);
                float3 along = math.normalizesafe(hand - elbow);
                float3 u = math.normalizesafe(math.cross(along, new float3(0f, 0f, 1f)));
                float3 v = math.cross(along, u);
                for (int k = 0; k < 4; k++)
                {
                    float a = k * math.PI / 2f + 0.78f;
                    b.Ball(collar + (u * math.cos(a) + v * math.sin(a)) * r.ForeR * 1.8f, new float3(0.005f * h), Hex(0x9A9A96), 5, 3);
                }
                b.Zone = ZoneDefault;
            }
        }
    }
}