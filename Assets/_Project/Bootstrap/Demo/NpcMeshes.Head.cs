using System;
using Cosmimera.Core.Random;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;


namespace Cosmimera.Bootstrap.Demo
{
    public static partial class NpcMeshes
    {
        // ---- head ----------------------------------------------------------------------------------------------


        // Machines and the star-born do not show their years (npc-world-races.md).
        private static bool Ageless(NpcRace race) => race == NpcRace.Vampire || race == NpcRace.Angel || race == NpcRace.Demon ||
                                                      race == NpcRace.Starborn || race == NpcRace.Android || race == NpcRace.Automaton;


        // The head's own stream up to the race's draws: face, ear growth and the default iris.
        private static Pcg32 HeadStream(in NpcSpec spec, in Look look, out Face f, out float ear, out Color eye)
        {
            // Its own stream: head variants can grow without reshuffling the clothes and poses of every existing resident.
            var hv = new Pcg32(Salt ^ spec.Seed, 0x48454144ul);
            bool ageless = Ageless(spec.Race);
            f = Face.Draw(spec, look, ageless, ref hv);
            // Ears, like noses, keep growing for life.
            ear = math.clamp(1f + 0.15f * Gauss(ref hv), 0.75f, 1.35f) * (ageless ? 1f : 1f + 0.12f * math.smoothstep(0.6f, 0.95f, spec.Age01));
            eye = Pick(HumanIris, ref hv);
            return hv;
        }


        // A werewolf head's draws, in stream order.
        private struct Wolf
        {
            public float Snout, MuzzleShade, EarSize, EarSplay, Ruff;
            public int Notch;
        }


        private static Wolf WolfDraws(ref Pcg32 hv)
        {
            var w = new Wolf();
            w.Snout = math.lerp(0.8f, 1.15f, hv.NextFloat()) * 0.95f;
            w.MuzzleShade = hv.NextUInt(2) == 0 ? 1.25f : 0.8f;
            w.EarSize = math.lerp(0.75f, 1.25f, hv.NextFloat());
            w.EarSplay = math.lerp(0.05f, 0.4f, hv.NextFloat());
            w.Notch = hv.NextUInt(5) == 0 ? 1 : 0;
            w.Ruff = math.lerp(0.85f, 1.25f, hv.NextFloat());
            return w;
        }


        private static float ReptileSnout(bool dragon, ref Pcg32 hv) =>
            dragon ? math.lerp(0.95f, 1.25f, hv.NextFloat()) : math.lerp(0.75f, 1.05f, hv.NextFloat());


        // Ruff and reptile jaw are paler than the skin; a wolf's nose is near black.
        private const float BeastPale = 1.12f;
        private static readonly Color WolfNose = Hex(0x1A1618);


        private static void Head(Fig b, Fig glow, in NpcSpec spec, in Traits t, in Rig r, in Look look, ref Pcg32 rng)
        {
            float3 c = r.Head;
            float hr = r.HeadR;
            Color skin = spec.Race == NpcRace.Skeleton ? BoneTone(spec, look) : look.Skin;
            var hv = HeadStream(spec, look, out Face f, out float ear, out Color eye);
            var hs = new HeadShape(f);
            if (spec.Race == NpcRace.Skeleton)
            {
                // Bone is a cranium plus a separate jaw (drawn below), not a fleshed face shape.
                b.Ball(c, new float3(0.92f * f.SkullW, f.SkullH, 0.97f * f.SkullD) * hr, skin, 14, 8);
            }
            else if (spec.Race == NpcRace.Automaton)
            {
                // A machine's head is its chassis helm (WorldHead), not a fleshed face shape.
            }
            else
            {
                HeadShell(b, c, hr, hs, skin, spec, look, f.EyeSpread);
            }




            // Rooted a little inside the outline, as on the old sphere: a plain ear shows its rim, not a triangle on a stalk.
            float earSide = 0.93f * hs.Width(-0.05f);
            bool lit = false, eyes = true;
            float eyeSize = 0.12f, eyeX = 0.4f, eyeY = 0.05f, eyeZ = 0.84f;
            float3 muzzle = c + new float3(0f, -0.2f * hr, 0.6f * hr);
            // Each race keeps its signature part (ear, beak, horn, fin, tusk); what varies is that part's shape, size and
            // colour, so a crowd of one people still reads as one people.
            switch (spec.Race)
            {
                case NpcRace.Elf:
                    if (hv.NextUInt(4) != 0)
                    {
                        Ears(b, c, hr, earSide, skin, math.lerp(0.55f, 1.1f, hv.NextFloat()) * ear, math.lerp(0.3f, 0.75f, hv.NextFloat()),
                            math.lerp(0.1f, 0.4f, hv.NextFloat()));
                    }
                    else
                    {
                        // The long level ear of the old lineages.
                        Ears(b, c, hr, earSide, skin, 0.2f * ear, 0.35f, math.lerp(0.6f, 0.95f, hv.NextFloat()) * ear);
                    }


                    eye = Pick(ElfIris, ref hv);
                    break;
                case NpcRace.Dwarf:
                {
                    float bulb = math.lerp(0.16f, 0.27f, hv.NextFloat()) * f.NoseW;
                    Color ruddy = Color.Lerp(Shade(skin, 0.96f), Hex(0xC86A5A), 0.28f * hv.NextFloat());
                    float3 tip = c + new float3(0f, -0.15f, hs.Front(0f, -0.15f) + 0.04f) * hr;
                    float3 bridgeRoot = c + new float3(0f, eyeY + 0.04f, hs.Front(0f, eyeY + 0.04f) - 0.05f) * hr;
                    b.Lock(bridgeRoot, math.lerp(bridgeRoot, tip, 0.55f) + new float3(0f, -0.01f, 0.02f) * hr, tip,
                        c + new float3(0f, 0f, -2f) * hr, 0.06f * f.NoseW * hr, 0.04f * hr, Shade(skin, 1.02f), ruddy, 4, 6, 0.6f);
                    b.Ball(tip - new float3(0f, 0f, 0.02f) * hr, new float3(bulb, bulb * 0.85f, bulb * 0.8f) * hr, ruddy, 8, 5);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.Ball(tip + new float3(s * bulb * 0.72f, -0.03f, -0.04f) * hr, new float3(bulb * 0.45f, bulb * 0.38f, bulb * 0.4f) * hr,
                            Shade(ruddy, 0.9f), 6, 4);
                    }


                    // PA-22: Lush curved Clash Royale brow arches with micro-3D overhang and warm-lit ridge.
                    float brow = math.lerp(0.08f, 0.14f, hv.NextFloat()) * f.BrowThick, tilt = math.clamp(f.BrowSlant, -0.05f, 0.05f);
                    Color dwarfBrow = Shade(look.Hair, 0.84f);
                    Color dwarfBrowTip = Color.Lerp(Shade(look.Hair, 0.95f), Hex(0xFFF0D4), 0.08f);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 inner = c + new float3(s * 0.11f, eyeY + 0.23f + tilt * 0.5f, hs.Front(0.11f, eyeY + 0.23f) + 0.024f) * hr;
                        float3 outer = c + new float3(s * 0.62f, eyeY + 0.20f - tilt * 0.5f, hs.Front(0.62f, eyeY + 0.20f) + 0.018f) * hr;
                        float3 peak = math.lerp(inner, outer, 0.55f) + new float3(0f, 0.038f * hr, 0.024f * hr);
                        b.Lock(inner, peak, outer, c, brow * 0.58f * hr, 0.034f * hr, dwarfBrow, dwarfBrowTip, 4, 6, 0.24f);
                    }


                    Ears(b, c, hr, earSide, skin, 0.2f * ear, 0.2f, 0.05f * ear);
                    break;
                }
                case NpcRace.Goblin:
                {
                    uint style = hv.NextUInt(3);
                    float size = math.lerp(0.8f, 1.4f, hv.NextFloat());
                    (float up, float back, float outward) = style == 0 ? (0.35f, 0.15f, 1.1f) : style == 1 ? (-0.35f, 0.25f, 0.95f) : (0.95f, 0.35f, 0.55f);
                    Ears(b, c, hr, earSide, skin, up * size, back, outward * size, hv.NextUInt(5) == 0 ? 0.6f : 1f);
                    float len = math.lerp(0.45f, 0.9f, hv.NextFloat()), droop = math.lerp(0.05f, 0.4f, hv.NextFloat());
                    // A bridge that rises before the tip droops, and a bulb at the end with flared nostrils: a straight
                    // cone read as a carrot stuck on the face. The tip hangs at least to the plain nose's tip (−0.2): any
                    // higher and the bulb sat between the goblin's wide eyes.
                    float3 bridge = c + new float3(0f, -0.04f, 0.8f) * hr;
                    float3 tip = c + new float3(0f, -0.2f - 0.5f * droop, 0.85f + len) * hr;
                    float3 arch = c + new float3(0f, -0.02f + 0.12f * len - 0.3f * droop, 0.85f + 0.55f * len) * hr;
                    Color nose = Shade(skin, 1.03f), under = Shade(skin, 0.86f);
                    b.Lock(bridge, arch, tip, c + new float3(0f, -2f, 0f) * hr, 0.13f * hr, 0.15f * hr, nose, under, 5, 7, 0.45f);
                    float3 along = math.normalize(tip - arch);
                    b.Ball(tip - along * (0.05f * hr), new float3(0.1f, 0.085f, 0.1f) * hr, Shade(skin, 0.97f), 7, 5);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.Ball(tip - along * (0.1f * hr) + new float3(s * 0.065f, -0.04f, 0f) * hr, new float3(0.045f, 0.04f, 0.05f) * hr, under, 5, 3);
                    }


                    if (hv.NextUInt(3) == 0)
                    {
                        // A wart on the bridge or the bulb.
                        float3 at = math.lerp(arch, tip, hv.NextFloat()) + new float3(hv.NextUInt(2) == 0 ? -0.07f : 0.07f, 0.04f, 0f) * hr;
                        b.Ball(at, new float3(0.035f, 0.035f, 0.035f) * hr, Shade(skin, 0.8f), 5, 3);
                    }
                    if (hv.NextUInt(10) < 3)
                    {
                        b.Tube(c + new float3(0.15f, -0.48f, hs.Front(0.15f, -0.48f) - 0.02f) * hr, c + new float3(0.16f, -0.32f, hs.Front(0.16f, -0.32f) + 0.02f) * hr, 0.05f * hr, 0.01f * hr, look.Bone,
                            look.Bone, 4);
                    }


                    eye = Pick(GoblinEyes, ref hv);
                    eyeSize = 0.2f * math.lerp(0.85f, 1.15f, hv.NextFloat());
                    lit = true;
                    break;
                }
                case NpcRace.Orc:
                {
                    float jaw = math.lerp(0.85f, 1.15f, hv.NextFloat());
                    float len = math.lerp(0.22f, 0.38f, hv.NextFloat()), splay = math.lerp(0f, 0.12f, hv.NextFloat());
                    int broken = hv.NextUInt(5) == 0 ? (hv.NextUInt(2) == 0 ? -1 : 1) : 0;
                    for (int s = -1; s <= 1; s += 2)
                    {
                        Tusk(b, c + new float3(s * 0.32f * jaw, -0.55f, hs.Front(0.32f * jaw, -0.55f) - 0.04f) * hr, s, len, splay, 0.08f * hr, hr,
                            look.Bone, broken == s);
                    }


                    if (hv.NextUInt(5) < 3)
                    {
                        Color ridgeHi = Color.Lerp(Shade(skin, 1.04f), Hex(0xFFF0D4), 0.08f);
                        Color ridgeSh = Color.Lerp(Shade(skin, 0.85f), Hex(0x7A4848), 0.16f);
                        float ry = 0.30f;
                        b.Lock(c + new float3(-0.5f, ry - 0.02f, hs.Front(0.5f, ry) + 0.018f) * hr,
                            c + new float3(0f, ry + 0.022f, hs.Front(0f, ry) + 0.036f) * hr,
                            c + new float3(0.5f, ry - 0.02f, hs.Front(0.5f, ry) + 0.018f) * hr,
                            c, 0.060f * hr, 0.038f * hr, ridgeHi, ridgeSh, 4, 6, 0.36f);
                    }


                    if (hv.NextUInt(10) < 3)
                    {
                        // War paint under the eyes in the clan's colour.
                        for (int s = -1; s <= 1; s += 2)
                        {
                            b.Slab(c + new float3(s * 0.42f, -0.05f, hs.Front(0.42f, -0.05f)) * hr, c + new float3(s * 0.4f, -0.36f, hs.Front(0.4f, -0.36f)) * hr, 0.07f * hr, 0.03f * hr,
                                Shade(look.Accent, 0.8f));
                        }
                    }


                    Ears(b, c, hr, earSide, skin, math.lerp(0.15f, 0.5f, hv.NextFloat()) * ear, 0.3f, 0.2f * ear);
                    eye = Pick(OrcIris, ref hv);
                    break;
                }
                case NpcRace.Avian:
                    Beak(b, muzzle, hr, Pick(BeakTones, ref hv), hv.NextUInt(4));
                    Crest(b, c, hr, hv.NextUInt(5) == 0 ? Shade(skin, 1.15f) : look.Accent, hv.NextUInt(5));
                    if (hv.NextUInt(2) == 0)
                    {
                        // A crown of a second colour cut level above the eyes: plumage that reads at a glance.
                        b.Ball(c + new float3(0f, 0.15f * hr, -0.05f * hr), new float3(0.95f, 0.9f, 0.99f) * hr, Pick(PlumeCrowns, ref hv), 9, 5, 0.2f);
                    }


                    eyeX = 0.6f;
                    eyeZ = 0.62f;
                    eyeSize = 0.15f;
                    eye = Hex(0x20181A);
                    break;
                case NpcRace.Merfolk:
                {
                    Color fin = Shade(look.Accent, 1.05f);
                    switch (hv.NextUInt(3))
                    {
                        case 0:
                            Fin(b, c + new float3(0f, 0.92f * hr, 0.45f * hr), c + new float3(0f, 0.55f * hr, -0.95f * hr), new float3(0f, 1f, -0.25f),
                                0.75f * hr, 5, fin);
                            break;
                        case 1:
                            for (int i = 0; i < 3; i++)
                            {
                                float3 root = c + new float3(0f, (0.95f - 0.2f * i) * hr, (0.3f - 0.4f * i) * hr);
                                Fin(b, root + new float3(0f, 0f, 0.2f * hr), root + new float3(0f, -0.1f * hr, -0.22f * hr), new float3(0f, 1f, -0.4f),
                                    0.4f * hr, 3, Shade(fin, 1f - 0.06f * i));
                            }


                            break;
                        default:
                            // A frill of three spines fanning out over the crown.
                            for (int i = -1; i <= 1; i++)
                            {
                                float3 root = c + new float3(i * 0.25f * hr, 0.85f * hr, -0.1f * hr);
                                Fin(b, root + new float3(0f, 0f, 0.18f * hr), root + new float3(0f, 0f, -0.18f * hr), new float3(i * 0.55f, 1f, -0.45f),
                                    0.8f * hr, 2, Shade(fin, 1f - 0.08f * math.abs(i)));
                            }


                            break;
                    }


                    float earFin = math.lerp(0.5f, 1f, hv.NextFloat());
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 root = c + new float3(s * 0.88f * hr, 0f, 0f);
                        Fin(b, root + new float3(0f, 0.25f * hr, 0.1f * hr), root + new float3(0f, -0.3f * hr, 0.1f * hr),
                            new float3(s * 0.85f, 0.3f, -0.5f), 0.75f * earFin * hr, 3, Shade(look.Accent, 0.95f));
                    }


                    if (hv.NextUInt(5) < 3)
                    {
                        Color slit = Shade(skin, 0.62f);
                        for (int s = -1; s <= 1; s += 2)
                        {
                            for (int i = 0; i < 3; i++)
                            {
                                float3 g = c + new float3(s * 0.8f, -0.38f - 0.13f * i, 0.18f) * hr;
                                b.Slab(g, g + new float3(0f, 0f, -0.25f * hr), 0.03f * hr, 0.03f * hr, slit);
                            }
                        }
                    }


                    if (hv.NextUInt(5) < 2)
                    {
                        Color spot = Color.Lerp(skin, Color.white, 0.4f);
                        for (int i = 0; i < 5; i++)
                        {
                            float a = (i - 2) * 0.35f;
                            b.Ball(c + new float3(math.sin(a) * 0.6f, 0.62f + 0.06f * (i & 1), math.cos(a) * 0.6f) * hr, new float3(0.07f * hr), spot, 5, 3);
                        }
                    }


                    eye = Pick(MerfolkEyes, ref hv);
                    eyeSize = 0.16f;
                    break;
                }
                case NpcRace.Lizardfolk:
                case NpcRace.Dragonkin:
                {
                    bool dragon = spec.Race == NpcRace.Dragonkin;
                    float snout = ReptileSnout(dragon, ref hv);
                    b.Tube(muzzle, muzzle + new float3(0f, -0.08f * hr, snout * hr), 0.55f * hr, 0.3f * hr, skin, Shade(skin, 0.92f), 7);
                    b.Ball(muzzle + new float3(0f, -0.3f * hr, 0.35f * hr), new float3(0.42f, 0.2f, 0.6f) * hr, Shade(skin, BeastPale), 6, 4);
                    if (dragon)
                    {
                        Horns(b, c, hr, look.Bone, Shade(look.Bone, 0.85f), hv.NextUInt(4), math.lerp(0.8f, 1.3f, hv.NextFloat()));
                        if (hv.NextUInt(10) < 3)
                        {
                            // Barbels from the upper lip: the long-whiskered river dragons.
                            for (int s = -1; s <= 1; s += 2)
                            {
                                float3 root = muzzle + new float3(s * 0.25f * hr, -0.1f * hr, snout * 0.8f * hr);
                                b.Tube(root, root + new float3(s * 0.35f * hr, -0.7f * hr, 0.1f * hr), 0.05f * hr, 0.01f * hr, look.Accent, look.Accent, 4);
                            }
                        }
                    }


                    uint crest = dragon ? 0u : hv.NextUInt(3);
                    int spines = dragon ? 3 + (int)hv.NextUInt(4) : 4;
                    switch (crest)
                    {
                        case 1:
                            // PA-22: Neck frill upgraded to solid PrismFin blades eliminating outline flicker.
                            for (int i = -2; i <= 2; i++)
                            {
                                float a = i * 0.45f;
                                float3 root = c + new float3(math.sin(a) * 0.6f, -0.2f, -math.cos(a) * 0.55f) * hr;
                                b.PrismFin(root + new float3(0f, 0.25f * hr, 0f), root - new float3(0f, 0.25f * hr, 0f),
                                    root + new float3(math.sin(a) * 0.75f, 0.3f, -math.cos(a) * 0.6f) * hr, 0.032f * hr, Shade(look.Accent, (i & 1) == 0 ? 1.04f : 0.85f));
                            }


                            break;
                        case 2:
                            for (int i = 0; i < 5; i++)
                            {
                                b.Ball(c + new float3(0f, 0.95f - 0.22f * i, 0.25f - 0.28f * i) * hr, new float3(0.1f * hr), Shade(look.Accent, 0.9f), 5, 3);
                            }


                            break;
                        default:
                            for (int i = 0; i < spines; i++)
                            {
                                float k = i / (float)math.max(1, spines - 1);
                                float3 root = c + new float3(0f, (0.95f - 0.75f * k) * hr, -(0.2f + 0.75f * k) * hr);
                                b.PrismFin(root + new float3(0f, 0f, 0.14f * hr), root + new float3(0f, -0.1f * hr, -0.14f * hr),
                                    root + new float3(0f, 0.4f * hr, -0.3f * hr), 0.034f * hr, Shade(look.Accent, 0.96f));
                            }


                            break;
                    }


                    if (!dragon && hv.NextUInt(10) < 3)
                    {
                        b.PrismFin(muzzle + new float3(0f, -0.35f * hr, 0.4f * hr), muzzle + new float3(0f, -0.4f * hr, -0.3f * hr),
                            muzzle + new float3(0f, -0.95f * hr, -0.05f * hr), 0.024f * hr, Shade(look.Accent, 1.08f));
                    }


                    eye = Pick(ReptileEyes, ref hv);
                    lit = true;
                    eyeX = 0.55f;
                    eyeZ = 0.7f;
                    eyeY = 0.2f;
                    break;
                }
                case NpcRace.Zombie:
                {
                    eye = Hex(0xD8E890);
                    lit = true;
                    float a = math.lerp(-1.2f, 1.2f, hv.NextFloat());
                    // Bared skull on the scalp, hidden under a hat (it would poke through the brim).
                    if (!Hatted(spec, look))
                        b.Ball(c + new float3(math.sin(a) * 0.55f, 0.55f, math.cos(a) * 0.5f) * hr, new float3(0.3f, 0.25f, 0.3f) * hr, look.Bone, 5, 3);
                    if (hv.NextUInt(2) == 0)
                    {
                        // Stitches across the face, darker than the skin they hold together.
                        float3 from = c + new float3(-0.5f, 0.35f, hs.Front(-0.5f, 0.35f) + 0.01f) * hr, to = c + new float3(0.1f, -0.3f, hs.Front(0.1f, -0.3f) + 0.01f) * hr;
                        b.Slab(from, to, 0.03f * hr, 0.03f * hr, Shade(skin, 0.5f));
                        for (int i = 1; i <= 3; i++)
                        {
                            float3 p = math.lerp(from, to, i / 4f);
                            b.Slab(p + new float3(-0.08f, -0.06f, 0f) * hr, p + new float3(0.08f, 0.06f, 0f) * hr, 0.025f * hr, 0.025f * hr, Shade(skin, 0.45f));
                        }
                    }


                    if (hv.NextUInt(10) < 4)
                    {
                        b.Ball(c + new float3(0f, -0.48f, hs.Front(0f, -0.48f) - 0.04f) * hr, new float3(0.2f, 0.14f, 0.08f) * hr, Hex(0x2A1E20), 6, 3);
                    }


                    Ears(b, c, hr, earSide, skin, 0.18f * ear, 0.2f, 0.05f, hv.NextUInt(4) == 0 ? 0f : 1f);
                    break;
                }
                case NpcRace.Skeleton:
                {
                    bool open = hv.NextUInt(10) < 4;
                    SkullFace(b, c, hr, f, skin, open);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.Ball(c + new float3(s * 0.38f * hr, 0.05f * hr, 0.8f * hr), new float3(0.24f, 0.26f, 0.16f) * hr, Hex(0x1A1618), 6, 4);
                    }


                    if (hv.NextUInt(10) < 4)
                    {
                        SkullCrack(b, c, hr, f, math.lerp(-0.4f, 0.4f, hv.NextFloat()));
                    }


                    SkeletonHeadTrappings(b, glow, spec, r, look, c, hr, f);


                    eye = Color.Lerp(Pick(BoneGlow, ref hv), look.Glow, 0.25f);
                    eyes = hv.NextUInt(7) != 0;
                    lit = true;
                    eyeSize = 0.09f;
                    eyeZ = 0.86f;
                    break;
                }
                case NpcRace.Werewolf:
                {
                    var wolf = WolfDraws(ref hv);
                    float len = wolf.Snout;
                    Color snoutTone = Shade(skin, wolf.MuzzleShade);
                    b.Tube(muzzle, muzzle + new float3(0f, -0.12f * hr, len * hr), 0.5f * hr, 0.26f * hr, skin, snoutTone, 7);
                    b.Ball(muzzle + new float3(0f, -0.06f * hr, (len + 0.05f) * hr), new float3(0.16f) * hr, WolfNose, 5, 3);
                    float earSize = wolf.EarSize, splay = wolf.EarSplay;
                    int notch = wolf.Notch;
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 root = c + new float3(s * 0.5f * hr, 0.75f * hr, -0.1f * hr);
                        float k = earSize * (notch == s ? 0.65f : 1f);
                        b.Tube(root, root + new float3(s * splay * hr, 0.7f * k * hr, -0.05f * hr), 0.28f * hr, 0.02f, skin, Shade(skin, 0.8f), 4);
                    }


                    // The ruff: what turns a tall dog-headed man into a wolf from across a square.
                    float ruff = wolf.Ruff;
                    b.Ball(r.Neck + new float3(0f, -0.01f * r.H, -0.01f * r.H), new float3(r.TrunkX * 1.02f * ruff, 0.07f * r.H * ruff, r.TrunkZ * 1.5f),
                        Shade(skin, BeastPale), 8, 4);
                    eye = Pick(WolfEyes, ref hv);
                    lit = true;
                    eyeY = 0.2f;
                    break;
                }
                case NpcRace.Vampire:
                {
                    Ears(b, c, hr, earSide, skin, math.lerp(0.15f, 0.6f, hv.NextFloat()) * ear, 0.4f, 0.1f);
                    eye = Pick(VampireEyes, ref hv);
                    lit = true;
                    float fang = math.lerp(0.09f, 0.16f, hv.NextFloat());
                    for (int s = -1; s <= 1; s += 2)
                    {
                        Fang(b, c + new float3(s * 0.14f, -0.39f, hs.Front(0.14f, -0.39f) - 0.03f) * hr, c, fang * hr, 0.04f * hr);
                    }


                    break;
                }
                case NpcRace.Demon:
                {
                    Color horn = Pick(DemonHorns, ref hv);
                    Horns(b, c, hr, horn, Color.Lerp(horn, Hex(0x5A4A48), 0.4f), 4u + hv.NextUInt(5), math.lerp(0.8f, 1.25f, hv.NextFloat()));
                    Ears(b, c, hr, earSide, skin, math.lerp(0.3f, 0.6f, hv.NextFloat()) * ear, 0.3f, 0.35f);
                    eye = Pick(DemonEyes, ref hv);
                    lit = true;
                    break;
                }
                case NpcRace.Angel:
                    Ears(b, c, hr, earSide, skin, 0.18f * ear, 0.2f, 0.05f);
                    eye = Pick(AngelIris, ref hv);
                    break;
                case NpcRace.Simian:
                case NpcRace.Tengu:
                case NpcRace.Oxhead:
                case NpcRace.Horseface:
                case NpcRace.Shrimpfolk:
                case NpcRace.Crabfolk:
                case NpcRace.Starborn:
                case NpcRace.Mantid:
                case NpcRace.Android:
                case NpcRace.Automaton:
                    WorldHead(b, glow, spec, r, look, c, hr, hs, earSide, ear, skin, ref hv, ref eye, ref lit, ref eyes, ref eyeSize, ref eyeX,
                        ref eyeY, ref eyeZ);
                    break;
                default:
                    Ears(b, c, hr, earSide, skin, 0.18f * ear, 0.2f, 0.05f * ear);
                    break;
            }


            bool plainFace = spec.Race == NpcRace.Human || spec.Race == NpcRace.Elf || spec.Race == NpcRace.Orc ||
                             spec.Race == NpcRace.Zombie || spec.Race == NpcRace.Vampire || spec.Race == NpcRace.Angel ||
                             spec.Race == NpcRace.Demon || spec.Race == NpcRace.Starborn || spec.Race == NpcRace.Android;
            eyeX *= f.EyeSpread;
            eyeSize *= f.EyeSize;
            // Eyes sit in the skull, not on it: from here eyeZ is the skull's own front at the eye, and every eye below is
            // placed so only a shallow cap shows past it. A skeleton's lights stay deep in their sockets.
            if (spec.Race != NpcRace.Skeleton)
            {
                eyeZ = hs.Front(eyeX, eyeY);
            }


            Blood(b, spec, c, hr, hs, earSide, skin, ear, ref eye, out Color odd, ref hv);
            if (plainFace)
            {
                Color noseShade = Shade(skin, 0.93f);
                float tipY = -0.1f - 0.1f * f.NoseLen + f.Tip;
                float3 tip = c + new float3(0f, tipY, hs.Front(0f, tipY) + 0.075f + 0.095f * (f.NoseLen - 1f) + 0.075f * f.Bridge) * hr;
                DrawPlainNose(b, c, hr, in hs, in f, eyeY, skin, noseShade, tip);


                if (spec.Health01 < 0.5f || spec.Age01 > 0.75f)
                {
                    // Sleek crescent under-eye hollows hugging the face surface.
                    Color hollow = Color.Lerp(skin, Hex(0x6E4850), 0.32f);
                    float hy = eyeY - 0.145f;
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 hIn = c + new float3(s * math.max(0.08f, eyeX - 0.14f), hy - 0.01f, hs.Front(math.max(0.08f, eyeX - 0.14f), hy) + 0.008f) * hr;
                        float3 hMid = c + new float3(s * eyeX, hy - 0.025f, hs.Front(eyeX, hy) + 0.010f) * hr;
                        float3 hOut = c + new float3(s * (eyeX + 0.14f), hy, hs.Front(eyeX + 0.14f, hy) + 0.008f) * hr;
                        b.Lock(hIn, hMid, hOut, c, 0.022f * hr, 0.010f * hr, hollow, Shade(hollow, 0.94f), 4, 5, 0.25f);
                    }
                }


                if ((spec.Race == NpcRace.Human || spec.Race == NpcRace.Elf) && Value(skin) > 0.75f && hv.NextUInt(7) == 0)
                {
                    Color freckle = Color.Lerp(skin, Hex(0x8A5030), 0.45f);
                    for (int i = 0; i < 8; i++)
                    {
                        float s = (i & 1) == 0 ? -1f : 1f;
                        float fx = s * (0.22f + 0.07f * (i % 3)), fy = -0.12f - 0.05f * ((i >> 1) % 2);
                        float3 at = c + new float3(fx, fy, hs.Front(fx, fy) + 0.003f) * hr;
                        b.Ball(at, new float3(0.018f, 0.018f, 0.007f) * hr, freckle, 5, 3);
                    }
                }


                float mouthY = math.min(-0.42f * math.lerp(1f, f.FaceLen, 0.5f) + f.MouthY, (tip.y - c.y) / hr - 0.16f);
                DrawPlainMouth(b, c, hr, in hs, in f, in spec, skin, mouthY);
                DrawPlainBrows(b, c, hr, in hs, in f, eyeX, eyeY, look.Hair, skin);
            }
            else if (spec.Race == NpcRace.Dwarf)
            {
                float mouthY = math.min(-0.42f * math.lerp(1f, f.FaceLen, 0.5f) + f.MouthY, -0.31f);
                DrawPlainMouth(b, c, hr, in hs, in f, in spec, skin, mouthY);
            }


            if (look.Child)
            {
                eyeSize *= 1.25f;
            }


            bool layeredEyes = (plainFace || spec.Race == NpcRace.Dwarf) && !lit;
            for (int s = -1; s <= 1 && eyes; s += 2)
            {
                float3 surface = c + new float3(s * eyeX, eyeY, eyeZ) * hr;
                Color tone = s > 0 && odd.a > 0f ? odd : eye;
                DrawEye(b, glow, in spec, in hs, in f, in look, c, hr, s, surface, eyeX, eyeY, eyeSize, skin, tone, lit, layeredEyes);
            }


            if (!t.Furred)
            {
                Hair(b, spec, r, look, hs, f, ref rng);
            }


            if (look.Beard)
            {
                Beard(b, c, hr, look, hs, spec.Seed);
            }
        }


        private static void DrawPlainNose(Fig b, float3 c, float hr, in HeadShape hs, in Face f, float eyeY, Color skin, Color noseShade, float3 tip)
        {
            // PA-22: Warm sunlit bridge crest, soft glabella junction cushion, and terracotta under-nose shadow.
            float3 bridgeRoot = c + new float3(0f, eyeY + 0.025f, hs.Front(0f, eyeY + 0.025f) - 0.038f) * hr;
            float3 bridgeMid = math.lerp(bridgeRoot, tip, 0.52f) + new float3(0f, 0.016f * f.Bridge * hr, 0.018f * hr);
            Color bridgeTop = Color.Lerp(Shade(skin, 1.05f), Hex(0xFFF2DC), 0.12f);
            Color tipWarm = Color.Lerp(noseShade, Hex(0xE8927E), 0.12f);
            Color under = Color.Lerp(Shade(skin, 0.85f), Hex(0x8C4C44), 0.20f);
            Color nostril = Color.Lerp(Shade(skin, 0.62f), Hex(0x4A2A24), 0.25f);
            // Soft glabella transition cushion blending the upper bridge smoothly into the brow plane.
            b.Ellipsoid(bridgeRoot + new float3(0f, 0.018f, 0.016f) * hr,
                new float3(0.056f * f.NoseW * hr, 0f, 0f), new float3(0f, 0.048f * hr, 0f), new float3(0f, 0f, 0.030f * hr),
                Color.Lerp(skin, bridgeTop, 0.45f), 6, 3);
            b.Lock(bridgeRoot, bridgeMid, tip, c + new float3(0f, 0f, -2f) * hr, 0.048f * f.NoseW * hr, 0.032f * hr, bridgeTop, tipWarm, 4, 6, 0.68f);
            b.Ball(tip, new float3(0.068f * f.NoseW, 0.056f, 0.066f) * hr, tipWarm, 7, 4);
            b.Ball(tip + new float3(0f, -0.028f, -0.016f) * hr, new float3(0.052f * f.NoseW, 0.032f, 0.044f) * hr, under, 6, 3);
            for (int s = -1; s <= 1; s += 2)
            {
                b.Ball(tip + new float3(s * 0.068f * f.NoseW, -0.022f, -0.036f) * hr, new float3(0.044f * f.NoseW, 0.036f, 0.042f) * hr, under, 6, 3);
                b.Ball(tip + new float3(s * 0.044f * f.NoseW, -0.034f, -0.028f) * hr, new float3(0.018f * f.NoseW, 0.012f, 0.014f) * hr, nostril, 5, 3);
            }
        }


        private static void DrawPlainMouth(Fig b, float3 c, float hr, in HeadShape hs, in Face f, in NpcSpec spec, Color skin, float mouthY)
        {
            Color lip = spec.Race == NpcRace.Zombie
                ? Color.Lerp(skin, Hex(0x5E4E52), 0.45f)
                : spec.Race == NpcRace.Vampire
                    ? Color.Lerp(skin, Hex(0x8C3A48), 0.48f)
                    : spec.Race == NpcRace.Orc || spec.Race == NpcRace.Goblin
                        ? Shade(skin, 0.78f)
                        : Color.Lerp(skin, Hex(0xB85E56), (spec.Sex == NpcSex.Female ? 0.42f : 0.24f) * math.lerp(0.6f, 1f, spec.Health01));
            Color upperLip = Shade(lip, 0.86f);
            Color lowerLip = Shade(lip, 1.08f);
            Color seam = Shade(lip, 0.52f);


            float w = 0.175f * f.LipW;
            float cornerZ = hs.Front(w, mouthY) + 0.008f;
            float centerZ = hs.Front(0f, mouthY) + 0.011f;
            float3 cornerL = c + new float3(-w, mouthY + f.Curve, cornerZ) * hr;
            float3 cornerR = c + new float3(w, mouthY + f.Curve, cornerZ) * hr;
            float3 center = c + new float3(0f, mouthY, centerZ) * hr;


            b.Lock(cornerL, center + new float3(0f, -0.004f * hr, 0.002f * hr), cornerR, c, 0.010f * hr, 0.008f * hr, seam, seam, 4, 5, 0.45f);
            float upW = 0.024f * f.LipUp * hr;
            float lowW = 0.028f * f.LipLow * hr;
            b.Lock(cornerL + new float3(0.01f * hr, 0.005f * hr, 0f), center + new float3(0f, 0.018f * hr, 0.004f * hr),
                cornerR + new float3(-0.01f * hr, 0.005f * hr, 0f), c, upW, 0.015f * hr, upperLip, upperLip, 5, 5, 0.30f);
            b.Lock(cornerL + new float3(0.015f * hr, -0.005f * hr, 0f), center + new float3(0f, -0.022f * hr, 0.005f * hr),
                cornerR + new float3(-0.015f * hr, -0.005f * hr, 0f), c, lowW, 0.018f * hr, lowerLip, lowerLip, 5, 5, 0.25f);


            // PA-22: Warm terracotta chin-hollow shadow under the lower lip matching PA-13 clay warmth.
            b.Ball(c + new float3(0f, mouthY - 0.075f, hs.Front(0f, mouthY - 0.075f) + 0.002f) * hr,
                new float3(0.065f * f.LipW, 0.018f, 0.010f) * hr, Color.Lerp(Shade(skin, 0.87f), Hex(0x94524E), 0.18f), 6, 3);
        }


        private static void DrawPlainBrows(Fig b, float3 c, float hr, in HeadShape hs, in Face f, float eyeX, float eyeY, Color hair, Color skin)
        {
            // PA-22: Micro-3D sculpted brow ridge + bold Clash Royale eyebrow ribbon for 6-12 m readability.
            Color browRoot = Shade(hair, 0.72f);
            Color browTip = Color.Lerp(Shade(hair, 0.94f), Hex(0xFFF0D4), 0.08f);
            Color ridgeWarm = Color.Lerp(Shade(skin, 1.04f), Hex(0xFFF2DC), 0.10f);
            Color ridgeShadow = Color.Lerp(Shade(skin, 0.88f), Hex(0x8C4E4C), 0.14f);
            float slant = math.clamp(f.BrowSlant, -0.055f, 0.055f);
            float thick = 0.056f * f.BrowThick * hr;
            for (int s = -1; s <= 1; s += 2)
            {
                float ix = eyeX - 0.16f + f.BrowGap, iy = eyeY + 0.23f + slant;
                float ox = eyeX + 0.19f * f.BrowLen, oy = eyeY + 0.20f - slant;
                float mx = math.lerp(ix, ox, 0.55f);
                float my = math.lerp(iy, oy, 0.55f) + 0.025f + f.BrowArch;
                float3 rIn = c + new float3(s * ix, iy + 0.008f, hs.Front(ix, iy) + 0.010f) * hr;
                float3 rPeak = c + new float3(s * mx, my + 0.010f, hs.Front(mx, my) + 0.014f) * hr;
                float3 rOut = c + new float3(s * ox, oy + 0.006f, hs.Front(ox, oy) + 0.008f) * hr;
                b.Lock(rIn, rPeak, rOut, c, 0.032f * hr, 0.016f * hr, ridgeWarm, ridgeShadow, 3, 4, 0.20f);
                float3 inner = c + new float3(s * ix, iy, hs.Front(ix, iy) + 0.018f) * hr;
                float3 peak = c + new float3(s * mx, my, hs.Front(mx, my) + 0.021f) * hr;
                float3 outer = c + new float3(s * ox, oy, hs.Front(ox, oy) + 0.015f) * hr;
                b.Lock(inner, peak, outer, c, thick, 0.022f * hr, browRoot, browTip, 5, 5, 0.18f);
            }
        }


        private static void DrawEye(Fig b, Fig glow, in NpcSpec spec, in HeadShape hs, in Face f, in Look look,
            float3 c, float hr, int s, float3 surface, float eyeX, float eyeY, float eyeSize, Color skin, Color tone, bool lit, bool layeredEyes)
        {
            float zIn = hs.Front(math.max(0f, eyeX - 0.14f), eyeY);
            float zOut = hs.Front(eyeX + 0.14f, eyeY);
            float ang = math.clamp(math.atan2(zIn - zOut, 0.28f) * 0.45f, 0f, 0.16f);
            float3 eyeFwd = new float3(s * math.sin(ang), 0f, math.cos(ang));
            float3 eyeOut = new float3(s * math.cos(ang), 0f, -math.sin(ang));
            float3 eyeUp = new float3(0f, 1f, 0f);
            float3 lightRight = s * eyeOut;


            if (layeredEyes)
            {
                float open = f.EyeOpen;
                float tilt = f.EyeTilt;
                float irisOpen = math.min(1f, open);
                const float WhiteDepth = 0.014f, Clear = 0.009f; // PA-25 rev 4: Flush non-protruding eyes (only glasses/goggles sit proud)
                Color white = Hex(0xF8F4EC);
                float3 whites = surface + eyeFwd * ((Clear - WhiteDepth) * hr);
                b.Ellipsoid(whites - eyeOut * (0.055f * hr) - eyeUp * (tilt * 0.35f * hr) - eyeFwd * (0.006f * hr),
                    eyeOut * (0.145f * hr), eyeUp * (0.125f * open * hr), eyeFwd * (WhiteDepth * hr), white, 8, 4);
                b.Ellipsoid(whites + eyeOut * (0.065f * hr) + eyeUp * (tilt * 0.35f * hr),
                    eyeOut * (0.145f * hr), eyeUp * (0.115f * open * hr), eyeFwd * (WhiteDepth * hr), white, 8, 4);


                Color lash = Color.Lerp(Shade(look.Hair, 0.24f), Hex(0x19121A), 0.72f);
                // PA-22: Micro-3D eyelash overhang + sculpted outer lash wing flick for crisp facial readability.
                float lashW = (spec.Sex == NpcSex.Female ? 0.028f : 0.021f) * math.lerp(1.1f, 0.9f, irisOpen);
                float3 lashIn = surface - eyeOut * (0.18f * hr) + eyeUp * ((0.065f * open - tilt * 0.45f) * hr) + eyeFwd * ((Clear + 0.006f) * hr);
                float3 lashMid = surface + eyeUp * ((0.135f * open + 0.011f) * hr) + eyeFwd * ((Clear + 0.010f) * hr);
                float3 lashOut = surface + eyeOut * (0.20f * hr) + eyeUp * ((0.085f * open + tilt * 0.55f) * hr) + eyeFwd * ((Clear + 0.006f) * hr);
                b.Lock(lashIn, lashMid, lashOut, c, lashW * hr, 0.018f * hr, lash, lash, 5, 5, 0.24f);
                float wingLen = spec.Sex == NpcSex.Female ? 0.055f : 0.030f;
                b.PrismFin(lashOut - eyeOut * (0.025f * hr) + eyeUp * (0.010f * hr),
                    lashOut - eyeOut * (0.020f * hr) - eyeUp * (0.014f * hr),
                    lashOut + eyeOut * (wingLen * hr) + eyeUp * ((0.018f + tilt * 0.25f) * hr) + eyeFwd * (0.004f * hr),
                    0.008f * hr, lash);
                Color crease = Color.Lerp(Shade(skin, 0.84f), Hex(0x8E4E4A), 0.18f);
                b.Lock(lashIn + eyeUp * (0.036f * hr) - eyeFwd * (0.003f * hr),
                    lashMid + eyeUp * (0.046f * hr) - eyeFwd * (0.003f * hr),
                    lashOut + eyeUp * (0.036f * hr) - eyeFwd * (0.003f * hr),
                    c, 0.011f * hr, 0.009f * hr, crease, crease, 4, 4, 0.15f);


                float depth = 0.075f * eyeSize;
                float rx = eyeSize * 1.02f;
                float ry = eyeSize * 1.15f * irisOpen;
                float3 irisC = surface + eyeFwd * ((Clear + 0.0025f - depth) * hr);
                b.Ellipsoid(irisC - eyeFwd * (0.001f * hr), eyeOut * (rx * 1.08f * hr), eyeUp * (ry * 1.08f * hr),
                    eyeFwd * (depth * 0.9f * hr), Shade(tone, 0.58f), 8, 4);
                b.Ellipsoid(irisC, eyeOut * (rx * hr), eyeUp * (ry * hr), eyeFwd * (depth * hr), tone, 8, 4);
                b.Ellipsoid(irisC - eyeUp * (ry * 0.30f * hr) + eyeFwd * (0.002f * hr), eyeOut * (rx * 0.62f * hr),
                    eyeUp * (ry * 0.34f * hr), eyeFwd * (depth * 0.92f * hr), Color.Lerp(tone, Color.white, 0.44f), 6, 3);
                b.Ellipsoid(irisC + eyeFwd * (depth * 0.42f * hr), eyeOut * (rx * 0.46f * hr),
                    eyeUp * (ry * 0.48f * hr), eyeFwd * (depth * 0.65f * hr), Hex(0x161218), 6, 3);
                b.Ellipsoid(irisC + lightRight * (rx * 0.32f * hr) + eyeUp * (ry * 0.32f * hr) + eyeFwd * (depth * 0.55f * hr),
                    eyeOut * (rx * 0.22f * hr), eyeUp * (ry * 0.22f * hr), eyeFwd * (depth * 0.56f * hr), Hex(0xFFFFFF), 6, 3);
                return;
            }


            float gDepth = spec.Race == NpcRace.Skeleton ? 0.36f * eyeSize : 0.14f * eyeSize;
            float3 gIris = spec.Race == NpcRace.Skeleton ? surface : surface + eyeFwd * ((0.004f - gDepth) * hr);
            (lit ? glow : b).Ellipsoid(gIris, eyeOut * (eyeSize * hr), eyeUp * (eyeSize * 1.15f * hr), eyeFwd * (gDepth * hr), tone, 7, 4);


            if (spec.Race == NpcRace.Skeleton || spec.Race == NpcRace.Automaton || spec.Race == NpcRace.Mantid)
            {
                return;
            }


            // Sleek upper socket arch and crisp pupil/catchlight for beasts, glowing eyes, and world races.
            Color rim = lit ? Hex(0x221820) : Shade(skin, 0.55f);
            float3 archC = gIris + eyeFwd * (gDepth * 0.72f * hr);
            b.Lock(archC - eyeOut * (eyeSize * 1.2f * hr) + eyeUp * (eyeSize * 0.55f * hr),
                archC + eyeUp * (eyeSize * 1.15f * hr),
                archC + eyeOut * (eyeSize * 1.2f * hr) + eyeUp * (eyeSize * 0.55f * hr),
                c, 0.020f * hr, 0.016f * hr, rim, rim, 4, 4, 0.25f);


            if (lit)
            {
                bool slit = spec.Race == NpcRace.Dragonkin || spec.Race == NpcRace.Lizardfolk ||
                            spec.Race == NpcRace.Demon || spec.Race == NpcRace.Vampire || spec.Race == NpcRace.Werewolf;
                float px = slit ? 0.22f : 0.42f;
                b.Ellipsoid(gIris + eyeFwd * (gDepth * 0.50f * hr), eyeOut * (eyeSize * px * hr),
                    eyeUp * (eyeSize * 0.72f * hr), eyeFwd * (gDepth * 0.55f * hr), Hex(0x161218), 6, 3);
                glow.Ellipsoid(gIris + lightRight * (eyeSize * 0.34f * hr) + eyeUp * (eyeSize * 0.34f * hr) + eyeFwd * (gDepth * 0.52f * hr),
                    eyeOut * (eyeSize * 0.20f * hr), eyeUp * (eyeSize * 0.20f * hr), eyeFwd * (gDepth * 0.56f * hr), Hex(0xFFFFFF), 5, 3);
            }
            else
            {
                b.Ellipsoid(gIris + lightRight * (eyeSize * 0.32f * hr) + eyeUp * (eyeSize * 0.32f * hr) + eyeFwd * (gDepth * 0.52f * hr),
                    eyeOut * (eyeSize * 0.22f * hr), eyeUp * (eyeSize * 0.22f * hr), eyeFwd * (gDepth * 0.56f * hr), Hex(0xFFFDF8), 5, 3);
            }
        }


        // The head as one surface, not a sphere with a jaw and cheekbones stuck on: horizontal superellipse sections from
        // the underside of the chin to the crown. Width is set at four heights (chin, angle of the jaw, cheekbones,
        // temples), each section also has a depth, a forward shift (the jaw and chin sit in front of the neck) and a
        // squareness exponent (2 = round, larger = flat sides and front, the square jaw). Between the keys a monotone
        // cubic keeps the outline smooth without bulging past either key; above the temples the cranium is an
        // elliptical dome. Units are head radii with the origin at the head centre.
        // REQ: characters.md#路人-npc (臉型).
        private readonly struct HeadShape
        {
            private const float TempleY = 0.2f;
            private readonly float[] _y, _w, _d, _z, _n;


            public readonly float Top, Bottom;


            public HeadShape(in Face f)
            {
                float fl = f.FaceLen, sq = f.JawAngle, fat = f.Cheek, jowl = f.Jowl;
                Top = f.SkullH;
                Bottom = -(0.78f * fl + 0.2f * f.ChinH) - 0.06f * jowl;
                float jawY = -0.62f * fl;
                float chinY = math.min(Bottom + 0.14f * f.ChinH, jawY - 0.06f);
                float cranium = 0.97f * f.SkullD;
                float chin = 0.3f * f.ChinW * (1f + 0.4f * jowl);
                _y = new[] { Bottom, chinY, jawY, -0.18f * fl, TempleY };
                // Soft cheeks and a double chin widen the lower face; they belong to the outline, not to extra balls.
                _w = new[] { 0.45f * chin, chin, 0.74f * f.JawW * (1f + 0.25f * fat), 0.9f * f.CheekW * (1f + 0.3f * fat), 0.9f * f.SkullW };
                _d = new[] { 0.12f + 0.08f * jowl, 0.36f + 0.1f * jowl, 0.6f + 0.1f * fat, 0.9f * cranium, cranium };
                _z = new[] { 0.5f + f.ChinJut, 0.5f + f.ChinJut, 0.2f, 0.05f + 0.04f * fat, 0f };
                _n = new[] { 2f, 2f + 1.1f * sq, 2f + 2.0f * sq, 2f + 0.5f * sq, 2f };
            }


            // Half width of the section at height y.
            public float Width(float y) => y > TempleY ? _w[4] * Dome(y) : Pchip(_y, _w, y);


            // Half depth of the section at height y.
            public float Depth(float y) => y > TempleY ? _d[4] * Dome(y) : Pchip(_y, _d, y);


            // Forward shift of the section's centre at height y.
            public float Shift(float y) => y > TempleY ? 0f : Pchip(_y, _z, y);


            // Superellipse exponent of the section at height y.
            public float Exponent(float y) => y > TempleY ? 2f : Pchip(_y, _n, y);


            // Depth of the front surface at (x, y); past the section's edge, its centre (a side-set eye stays in the head).
            public float Front(float x, float y)
            {
                float w = Width(y), n = Exponent(y);
                if (w < 1e-4f)
                {
                    return Shift(y);
                }


                float u = math.min(1f, math.abs(x) / w);
                return Shift(y) + Depth(y) * math.pow(math.max(0f, 1f - math.pow(u, n)), 1f / n);
            }


            private float Dome(float y)
            {
                float t = math.saturate((y - TempleY) / math.max(1e-3f, Top - TempleY));
                return math.sqrt(1f - t * t);
            }


            // Monotone cubic (Fritsch–Butland slopes), level at both end keys: the temple is the widest point of the
            // cranium and the chin's underside levels off.
            private static float Pchip(float[] xs, float[] ys, float x)
            {
                int last = xs.Length - 1;
                if (x <= xs[0])
                {
                    return ys[0];
                }


                if (x >= xs[last])
                {
                    return ys[last];
                }


                int i = 0;
                while (x > xs[i + 1])
                {
                    i++;
                }


                float h = xs[i + 1] - xs[i], t = (x - xs[i]) / h, t2 = t * t, t3 = t2 * t;
                return (2f * t3 - 3f * t2 + 1f) * ys[i] + (t3 - 2f * t2 + t) * h * Slope(xs, ys, i) +
                       (-2f * t3 + 3f * t2) * ys[i + 1] + (t3 - t2) * h * Slope(xs, ys, i + 1);
            }


            private static float Slope(float[] xs, float[] ys, int i)
            {
                if (i == 0 || i == xs.Length - 1)
                {
                    return 0f;
                }


                float d0 = (ys[i] - ys[i - 1]) / (xs[i] - xs[i - 1]), d1 = (ys[i + 1] - ys[i]) / (xs[i + 1] - xs[i]);
                return d0 * d1 <= 0f ? 0f : 2f / (1f / d0 + 1f / d1);
            }
        }


        // 22 sections × 24 around, spaced by a cosine so the chin and crown, where the outline turns fastest, get the
        // most rows. Vertex colours carry warm chin grounding, subtle orbital depth, and healthy cheekbone blush.
        private static void HeadShell(Fig b, float3 c, float hr, in HeadShape hs, Color tone, in NpcSpec spec, in Look look, float eyeSpread)
        {
            const int Rows = 22, Sides = 24;
            var points = new float3[Rows * Sides];
            var tones = new Color[Rows * Sides];
            bool livingWarm = spec.Race == NpcRace.Human || spec.Race == NpcRace.Elf || spec.Race == NpcRace.Dwarf ||
                              spec.Race == NpcRace.Angel || spec.Race == NpcRace.Android || spec.Race == NpcRace.Orc ||
                              spec.Race == NpcRace.Goblin || spec.Race == NpcRace.Demon;
            bool rosyCheeks = spec.Race == NpcRace.Human || spec.Race == NpcRace.Elf || spec.Race == NpcRace.Dwarf ||
                              spec.Race == NpcRace.Angel || spec.Race == NpcRace.Android;
            Color low = livingWarm ? Color.Lerp(Shade(tone, 0.89f), Hex(0x94524E), 0.16f) : Shade(tone, 0.86f);
            // PA-22: Warm sunlit clay highlight, cool terracotta-plum jaw/cheek contour, and ear-junction warmth.
            Color warmLift = Color.Lerp(Shade(tone, 1.07f), Hex(0xFFF3DE), 0.14f);
            Color jawCool = livingWarm ? Color.Lerp(Shade(tone, 0.82f), Hex(0x7C434E), 0.24f) : Color.Lerp(Shade(tone, 0.80f), Hex(0x3A3D52), 0.16f);
            Color earWarm = livingWarm ? Color.Lerp(Shade(tone, 0.90f), Hex(0xB86A5C), 0.22f) : Shade(tone, 0.88f);
            Color blushTone = Color.Lerp(tone, Hex(0xE88278), 0.55f);
            float healthScale = math.smoothstep(0.25f, 0.7f, spec.Health01);
            float blushAmp = rosyCheeks
                ? (look.Child ? 0.22f : spec.Sex == NpcSex.Female ? 0.19f : 0.09f) * healthScale
                : spec.Race == NpcRace.Orc || spec.Race == NpcRace.Goblin || spec.Race == NpcRace.Demon
                    ? 0.06f * healthScale
                    : 0f;
            float eyeX = 0.4f * eyeSpread;


            for (int i = 0; i < Rows; i++)
            {
                float u = (i + 1f) / (Rows + 1f);
                float y = math.lerp(hs.Bottom, hs.Top, 0.5f - 0.5f * math.cos(math.PI * u));
                float w = hs.Width(y), d = hs.Depth(y), z = hs.Shift(y), e = 2f / hs.Exponent(y);
                Color rowTone = Color.Lerp(low, tone, math.saturate((y - hs.Bottom) / (hs.Top - hs.Bottom)));
                for (int k = 0; k < Sides; k++)
                {
                    float a = k * math.PI * 2f / Sides, ca = math.cos(a), sa = math.sin(a);
                    float x = w * math.sign(ca) * math.pow(math.abs(ca), e), zz = z + d * math.sign(sa) * math.pow(math.abs(sa), e);
                    points[i * Sides + k] = c + new float3(x, y, zz) * hr;


                    Color vTone = rowTone;
                    float ux = w > 1e-4f ? math.abs(x) / w : 0f;
                    // PA-22: Smooth warm ear-junction ambient cushion where Ears() roots into the temples.
                    float earSideMask = math.saturate((math.abs(ca) - 0.80f) / 0.18f) * math.saturate(1f - math.abs(sa + 0.05f) * 2.6f);
                    float earYMask = math.exp(-((y + 0.02f) * (y + 0.02f)) / 0.026f);
                    float earBlend = earSideMask * earYMask * 0.45f;
                    if (earBlend > 0.005f)
                    {
                        vTone = Color.Lerp(vTone, earWarm, earBlend);
                    }


                    // PA-22: Cool terracotta-plum under-jaw grounding plane enhancing Clash Royale head-to-neck separation.
                    float jawUnder = math.saturate((-0.44f - y) / 0.34f) * (1f - 0.45f * math.saturate(sa - 0.65f));
                    if (jawUnder > 0.005f)
                    {
                        vTone = Color.Lerp(vTone, jawCool, jawUnder * 0.34f);
                    }


                    if (sa > 0.25f)
                    {
                        float front = math.saturate((sa - 0.3f) / 0.4f);
                        if (livingWarm)
                        {
                            float dxEye = math.abs(x) - eyeX * 0.95f;
                            float dyEye = y - 0.10f;
                            float orb = math.exp(-(dxEye * dxEye / 0.032f + dyEye * dyEye / 0.018f));
                            vTone = Shade(vTone, 1f - 0.065f * orb * front);


                            float lift = math.saturate(1f - math.abs(y - 0.16f) * 2.2f) * math.saturate(sa - 0.55f) * 0.035f;
                            if (lift > 0f)
                            {
                                vTone = Color.Lerp(vTone, Color.white, lift);
                            }


                            // PA-22: Warm sunlit forehead & upper cheekbone highlight + soft terracotta sub-cheek hollow.
                            float browLift = math.saturate((y - 0.28f) / 0.42f) * math.saturate((sa - 0.35f) / 0.50f);
                            float chinTipLift = math.exp(-((y + 0.64f) * (y + 0.64f)) / 0.018f) * math.saturate(1f - ux * 2.2f) * math.saturate((sa - 0.65f) / 0.30f);
                            float warmMask = math.saturate(browLift * 0.38f + chinTipLift * 0.30f);
                            if (warmMask > 0.005f)
                            {
                                vTone = Color.Lerp(vTone, warmLift, warmMask);
                            }


                            float dxHollow = ux - 0.64f;
                            float dyHollow = y + 0.34f;
                            float cheekHollow = math.exp(-(dxHollow * dxHollow / 0.065f + dyHollow * dyHollow / 0.028f)) * front;
                            if (cheekHollow > 0.005f)
                            {
                                vTone = Color.Lerp(vTone, jawCool, cheekHollow * 0.22f);
                            }
                        }


                        if (blushAmp > 0f)
                        {
                            float dxCheek = ux - 0.46f;
                            float dyCheek = y + 0.14f;
                            float blush = math.exp(-(dxCheek * dxCheek / 0.055f + dyCheek * dyCheek / 0.025f));
                            vTone = Color.Lerp(vTone, blushTone, blushAmp * blush * front);
                        }
                    }


                    tones[i * Sides + k] = vTone;
                }
            }


            b.Shell(points, tones, Rows, Sides, c + new float3(0f, hs.Bottom, hs.Shift(hs.Bottom)) * hr, c + new float3(0f, hs.Top, 0f) * hr, low, tone);
        }


        // Socket centre for the layered-eye mesh probes, in the same pose as Build.
        internal static (float3 centre, float radius) EyeSocketOf(in NpcSpec spec)
        {
            Look look = LookOf(spec, out Pcg32 rng);
            Rig rig = Rig.Pose(spec, TraitsOf(spec), look, ref rng);
            HeadStream(spec, look, out Face face, out _, out _);
            float x = 0.4f * face.EyeSpread;
            float z = new HeadShape(face).Front(x, 0.05f);
            return (rig.Head + new float3(x, 0.05f, z) * rig.HeadR, rig.HeadR);
        }

        /// <summary>The face shape drawn for <paramref name="spec"/> and its head's half widths at temple, cheekbone, jaw and chin, and chin-to-crown height (head radii).</summary>
        /// <remarks>Pre: none. Post: widths &gt; 0; same spec, same result. Side effects: none.</remarks>
        internal static (FaceShape shape, float temple, float cheek, float jaw, float chin, float height) HeadOf(in NpcSpec spec)
        {
            Face f = FaceOf(spec);
            var hs = new HeadShape(f);
            float fl = f.FaceLen;
            return (f.Shape, hs.Width(TempleProbe), hs.Width(-0.18f * fl), hs.Width(-0.62f * fl), hs.Width(-0.78f * fl), hs.Top - hs.Bottom);
        }


        private const float TempleProbe = 0.2f;


        // Mixed blood shows as a trace of the other race's signature part, sized by its share: a quarter-elf's ear is
        // barely pointed, a half-orc's tusks just clear the lip. Where the own race already grows that kind of part
        // (horns, big ears, fangs) the own one stands alone. Eyes take a blood line's colour by its share, and about one
        // mixed resident in ten has one eye of each.
        // REQ: characters.md#路人-npc (混血與跨文化).
        private static void Blood(Fig b, in NpcSpec spec, float3 c, float hr, in HeadShape skull, float earSide, Color skin, float ear, ref Color eye,
            out Color odd, ref Pcg32 hv)
        {
            odd = Color.clear;
            NpcHeritage h = spec.Heritage;
            if (h.BloodLines == 0)
            {
                return;
            }


            NpcRace own = spec.Race;
            bool plainEars = own == NpcRace.Human || own == NpcRace.Dwarf || own == NpcRace.Orc || own == NpcRace.Vampire ||
                             own == NpcRace.Angel || own == NpcRace.Demon;
            bool horned = own == NpcRace.Demon || own == NpcRace.Dragonkin;
            for (int i = 0; i < h.BloodLines; i++)
            {
                NpcRace race = h.BloodRace(i);
                float share = h.BloodShare(i);
                // Half blood draws the trace at 0.8 of the pure part, a 1/16 line at about a third.
                float k = 0.25f + 1.1f * share;
                int[] palette = EyePalette(race);
                if (palette != null && hv.NextFloat() < share)
                {
                    eye = Pick(palette, ref hv);
                }


                switch (race)
                {
                    case NpcRace.Elf when plainEars:
                        Ears(b, c, hr, earSide, skin, 0.85f * k * ear, 0.5f * k, 0.12f * k * ear);
                        break;
                    case NpcRace.Goblin when plainEars:
                        Ears(b, c, hr, earSide, skin, 0.3f * k * ear, 0.2f * k, 1f * k * ear);
                        break;
                    case NpcRace.Werewolf when plainEars:
                        for (int s = -1; s <= 1; s += 2)
                        {
                            float3 root = c + new float3(s * 0.55f, 0.65f, -0.1f) * hr;
                            b.Tube(root, root + new float3(s * 0.15f, 0.55f * k, -0.05f) * hr, 0.22f * k * hr, 0.02f, skin, Shade(skin, 0.8f), 4);
                        }


                        break;
                    case NpcRace.Merfolk when plainEars:
                        for (int s = -1; s <= 1; s += 2)
                        {
                            float3 root = c + new float3(s * earSide, 0f, 0f) * hr;
                            Fin(b, root + new float3(0f, 0.2f * hr, 0.08f * hr), root + new float3(0f, -0.22f * hr, 0.08f * hr),
                                new float3(s * 0.85f, 0.3f, -0.5f), 0.7f * k * hr, 3, Shade(Pick(SkinTones[(int)NpcRace.Merfolk], ref hv), 1.05f));
                        }


                        break;
                    case NpcRace.Orc when own != NpcRace.Orc && own != NpcRace.Avian && own != NpcRace.Lizardfolk && own != NpcRace.Dragonkin && own != NpcRace.Werewolf:
                        for (int s = -1; s <= 1; s += 2)
                        {
                            float3 at = c + new float3(s * 0.3f, -0.55f, skull.Front(0.3f, -0.55f) - 0.02f) * hr;
                            Tusk(b, at, s, 0.22f * k, 0.02f, 0.06f * k * hr, hr, Hex(0xE8E2D0), false);
                        }


                        break;
                    case NpcRace.Vampire when own != NpcRace.Vampire && own != NpcRace.Avian:
                        for (int s = -1; s <= 1; s += 2)
                        {
                            float3 at = c + new float3(s * 0.13f, -0.42f, skull.Front(0.13f, -0.42f) - 0.01f) * hr;
                            Fang(b, at, c, 0.13f * k * hr, 0.032f * hr);
                        }


                        break;
                    case NpcRace.Demon when !horned:
                    case NpcRace.Dragonkin when !horned:
                    {
                        // Horn buds: the roots grow with the share, not only the length, or a trace reads as two pins.
                        Color root = race == NpcRace.Demon ? Pick(DemonHorns, ref hv) : Hex(0xE8E2D0);
                        float sweep = race == NpcRace.Demon ? 0.15f : -0.4f;
                        for (int s = -1; s <= 1; s += 2)
                        {
                            float3 a = c + new float3(s * 0.42f, 0.72f, 0.15f) * hr;
                            b.Tube(a, a + new float3(s * 0.12f, 0.5f, sweep) * hr * k, 0.13f * k * hr, 0.015f, root, Shade(root, 0.8f), 5);
                        }


                        if (race == NpcRace.Dragonkin)
                        {
                            Scales(b, c, hr, skull, Shade(skin, 0.86f), k);
                        }


                        break;
                    }
                    case NpcRace.Lizardfolk when !horned && own != NpcRace.Lizardfolk:
                        Scales(b, c, hr, skull, Shade(skin, 0.86f), k);
                        break;
                    case NpcRace.Avian when own != NpcRace.Avian:
                    {
                        // A tuft of crown feathers swept back: plumage in place of, or through, the hair.
                        Color plume = Pick(PlumeCrowns, ref hv);
                        for (int j = -1; j <= 1; j++)
                        {
                            float3 root = c + new float3(j * 0.18f, 0.85f, -0.35f) * hr;
                            b.PrismFin(root + new float3(-0.06f, 0f, 0.1f) * hr, root + new float3(0.06f, 0f, -0.1f) * hr,
                                root + new float3(j * 0.2f, 0.35f, -0.5f) * hr * k, 0.030f * hr, Shade(plume, 1f - 0.08f * math.abs(j)));
                        }


                        break;
                    }
                    case NpcRace.Angel when own != NpcRace.Angel:
                    {
                        // Gilt freckles across the cheekbones: the celestial line shows in the skin before the eyes.
                        Color gilt = Color.Lerp(skin, Hex(0xF0C860), 0.7f);
                        for (int j = 0; j < 6; j++)
                        {
                            float x = ((j & 1) == 0 ? -1f : 1f) * (0.24f + 0.08f * (j % 3)), y = -0.08f - 0.05f * (j / 3);
                            b.Ball(c + new float3(x, y, skull.Front(x, y) + 0.005f) * hr, new float3(0.022f * hr), gilt, 4, 2);
                        }


                        break;
                    }
                }
            }


            if (hv.NextUInt(10) == 0)
            {
                int[] palette = EyePalette(h.BloodRace((int)hv.NextUInt((uint)h.BloodLines)));
                odd = palette != null ? Pick(palette, ref hv) : Color.clear;
            }
        }


        // A patch of five overlapping scales on each temple, flattened against the skull.
        private static void Scales(Fig b, float3 c, float hr, in HeadShape skull, Color tone, float k)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                for (int j = 0; j < 5; j++)
                {
                    float x = s * (0.62f + 0.06f * (j % 2)), y = 0.32f - 0.12f * j;
                    float z = skull.Front(x, y);
                    b.Ball(c + new float3(x, y, z - 0.02f) * hr, new float3(0.09f, 0.07f, 0.04f) * k * hr, tone, 5, 3);
                }
            }
        }


        private static int[] EyePalette(NpcRace race) => race switch
        {
            NpcRace.Human => HumanIris,
            NpcRace.Dwarf => HumanIris,
            NpcRace.Elf => ElfIris,
            NpcRace.Orc => OrcIris,
            NpcRace.Angel => AngelIris,
            NpcRace.Goblin => GoblinEyes,
            NpcRace.Lizardfolk => ReptileEyes,
            NpcRace.Dragonkin => ReptileEyes,
            NpcRace.Werewolf => WolfEyes,
            NpcRace.Vampire => VampireEyes,
            NpcRace.Demon => DemonEyes,
            NpcRace.Merfolk => MerfolkEyes,
            NpcRace.Simian => SimianEyes,
            NpcRace.Tengu => TenguEyes,
            NpcRace.Oxhead => BovineEyes,
            NpcRace.Horseface => BovineEyes,
            NpcRace.Shrimpfolk => ShellEyes,
            NpcRace.Crabfolk => ShellEyes,
            NpcRace.Starborn => StarbornEyes,
            NpcRace.Mantid => MantidEyes,
            NpcRace.Android => AndroidEyes,
            NpcRace.Automaton => AutomatonEyes,
            _ => null,
        };


        // One face: every field is a bounded normal around the race's mean (set by FaceMean), shifted by sex and age.
        // Multipliers sit near 1, offsets near 0 (head radii).
        // REQ: characters.md#路人-npc (臉).
        internal struct Face
        {
            public float SkullW, SkullH, SkullD, CheekW, Cheek, FaceLen, JawW, ChinW, ChinJut, ChinH, Jowl;
            public float LipW, LipUp, LipLow, MouthY, Curve;
            public float NoseLen, NoseW, Bridge, Tip;
            public float EyeSize, EyeSpread, EyeTilt, EyeOpen;
            public float BrowThick, BrowArch, BrowSlant, BrowLen, BrowGap;
            public float JawAngle;  // 0 a rounded jaw .. 1 a squared corner at the angle of the jaw
            public FaceShape Shape;


            public static Face Draw(in NpcSpec spec, in Look look, bool ageless, ref Pcg32 rng)
            {
                float sex = spec.Sex == NpcSex.Male ? 1f : -1f;
                bool child = look.Child;
                float elder = ageless ? 0f : math.smoothstep(0.6f, 0.95f, spec.Age01);
                float fat = look.Fat - (spec.Sex == NpcSex.Female ? 0.06f : 0f);
                FaceShape shape = PickShape(spec, child, fat, ref rng);
                // Race mean, then the face shape on top: the shape is a family resemblance, the normals below are the person.
                Face m = MeanOf(spec);
                Add(ref m, ShapeMean(shape), 1f);
                var f = default(Face);
                f.Shape = shape;
                f.JawAngle = math.saturate(m.JawAngle + 0.15f * Gauss(ref rng));
                f.SkullW = N(1f + m.SkullW, 0.04f, ref rng);
                f.SkullH = N(1f + m.SkullH, 0.04f, ref rng);
                f.SkullD = N(1f + m.SkullD, 0.04f, ref rng);
                f.CheekW = N(1f + m.CheekW, 0.08f, ref rng);
                f.Cheek = math.clamp(2.5f * (fat - 0.2f) + (child ? 0.25f : 0f) + m.Cheek + 0.06f * Gauss(ref rng), 0f, 0.45f);
                f.FaceLen = N(1f + m.FaceLen - (child ? 0.1f : 0f), 0.06f, ref rng);
                f.JawW = N(1f + m.JawW + 0.06f * sex - (child ? 0.12f : 0f), 0.08f, ref rng);
                f.ChinW = N(1f + m.ChinW + 0.08f * sex, 0.12f, ref rng);
                f.ChinJut = N(m.ChinJut - (child ? 0.05f : 0f), 0.06f, ref rng);
                f.ChinH = N(1f + m.ChinH, 0.12f, ref rng);
                f.Jowl = math.saturate((fat - 0.3f) * 5f + 0.4f * elder - 0.2f);
                f.LipW = N(1f + m.LipW, 0.1f, ref rng);
                f.LipUp = Rel(1f + m.LipUp - 0.1f * sex - 0.25f * elder, 0.2f, ref rng);
                f.LipLow = Rel(1f + m.LipLow - 0.05f * sex - 0.2f * elder, 0.2f, ref rng);
                f.MouthY = N(m.MouthY, 0.03f, ref rng);
                f.Curve = N(m.Curve - 0.03f * elder, 0.035f, ref rng);
                f.NoseLen = N(1f + m.NoseLen + 0.18f * elder - (child ? 0.25f : 0f), 0.12f, ref rng);
                f.NoseW = N(1f + m.NoseW + 0.05f * sex, 0.14f, ref rng);
                f.Bridge = N(m.Bridge - (child ? 0.15f : 0f), 0.15f, ref rng);
                f.Tip = math.clamp(N(m.Tip, 0.05f, ref rng), -0.08f, 0.1f);
                f.EyeSize = N(1f + m.EyeSize - 0.03f * sex, 0.08f, ref rng);
                f.EyeSpread = N(1f + m.EyeSpread, 0.06f, ref rng);
                f.EyeTilt = math.clamp(N(m.EyeTilt, 0.03f, ref rng), -0.07f, 0.09f);
                f.EyeOpen = math.clamp(N(1f + m.EyeOpen - 0.12f * elder, 0.12f, ref rng), 0.55f, 1.4f);
                f.BrowThick = Rel(1f + m.BrowThick + 0.25f * sex, 0.2f, ref rng);
                f.BrowArch = N(m.BrowArch, 0.04f, ref rng);
                f.BrowSlant = N(m.BrowSlant, 0.045f, ref rng);
                f.BrowLen = N(1f + m.BrowLen, 0.1f, ref rng);
                f.BrowGap = N(m.BrowGap, 0.04f, ref rng);
                return f;
            }


            // Bounded normal (|z| ≤ 3.46) never reaches zero or flips a multiplier for these σ, so no clamp is needed
            // beyond the few fields that can collide with a neighbour (tip, lids).
            private static float N(float mean, float sigma, ref Pcg32 rng) => mean + sigma * Gauss(ref rng);


            // Thickness means fall well below 1 (an elf woman's brow 0.45, an old zombie's lip 0.35), where an absolute
            // σ 0.2 at |z| 3.46 turns them negative and the mesh inside out. Read as a share of the person's own mean,
            // σ 20 % keeps them above 0.3 × the mean with the same single draw, so no later field shifts.
            // REQ: characters.md#路人-npc (上唇與下唇厚度各 σ 20 %、眉毛粗細 σ 20 %).
            private static float Rel(float mean, float share, ref Pcg32 rng) => mean * (1f + share * Gauss(ref rng));


            // A mixed face averages the race means by blood share: a half-orc has half an orc's jaw, not a coin-flip one.
            private static Face MeanOf(in NpcSpec spec)
            {
                NpcHeritage h = spec.Heritage;
                Face m = default;
                Add(ref m, FaceMean(spec.Race), 1f - h.BloodShareTotal);
                for (int i = 0; i < h.BloodLines; i++)
                {
                    Add(ref m, FaceMean(h.BloodRace(i)), h.BloodShare(i));
                }


                return m;
            }


            private static void Add(ref Face a, in Face b, float k)
            {
                a.SkullW += k * b.SkullW;
                a.SkullH += k * b.SkullH;
                a.SkullD += k * b.SkullD;
                a.CheekW += k * b.CheekW;
                a.Cheek += k * b.Cheek;
                a.FaceLen += k * b.FaceLen;
                a.JawW += k * b.JawW;
                a.ChinW += k * b.ChinW;
                a.ChinJut += k * b.ChinJut;
                a.ChinH += k * b.ChinH;
                a.Jowl += k * b.Jowl;
                a.LipW += k * b.LipW;
                a.LipUp += k * b.LipUp;
                a.LipLow += k * b.LipLow;
                a.MouthY += k * b.MouthY;
                a.Curve += k * b.Curve;
                a.NoseLen += k * b.NoseLen;
                a.NoseW += k * b.NoseW;
                a.Bridge += k * b.Bridge;
                a.Tip += k * b.Tip;
                a.EyeSize += k * b.EyeSize;
                a.EyeSpread += k * b.EyeSpread;
                a.EyeTilt += k * b.EyeTilt;
                a.EyeOpen += k * b.EyeOpen;
                a.BrowThick += k * b.BrowThick;
                a.BrowArch += k * b.BrowArch;
                a.BrowSlant += k * b.BrowSlant;
                a.BrowLen += k * b.BrowLen;
                a.BrowGap += k * b.BrowGap;
                a.JawAngle += k * b.JawAngle;
            }


            // Fat rounds a face and children's faces are round before bone sets them; men run square, women oval or heart.
            private static FaceShape PickShape(in NpcSpec spec, bool child, float fat, ref Pcg32 rng)
            {
                float[] odds = (float[])ShapeOdds.Clone();
                bool male = spec.Sex == NpcSex.Male;
                odds[(int)FaceShape.Square] *= male ? 1.8f : 0.6f;
                odds[(int)FaceShape.Oval] *= male ? 1f : 1.3f;
                odds[(int)FaceShape.InvertedTriangle] *= male ? 0.8f : 1.4f;
                float plump = math.saturate((fat - 0.24f) * 8f);
                odds[(int)FaceShape.Round] *= (child ? 3f : 1f) * (1f + 3f * plump);
                odds[(int)FaceShape.Long] *= 1f - 0.7f * plump;
                odds[(int)FaceShape.InvertedTriangle] *= 1f - 0.7f * plump;
                NpcHeritage h = spec.Heritage;
                Lean(odds, spec.Race, 1f - h.BloodShareTotal);
                for (int i = 0; i < h.BloodLines; i++)
                {
                    Lean(odds, h.BloodRace(i), h.BloodShare(i));
                }


                return (FaceShape)Weighted(odds, ref rng);
            }


            private static void Lean(float[] odds, NpcRace race, float share)
            {
                float[] lean = (int)race < RaceShape.Length ? RaceShape[(int)race] : null;
                for (int i = 0; lean != null && i < odds.Length; i++)
                {
                    odds[i] *= math.lerp(1f, lean[i], share);
                }
            }
        }


        /// <summary>The six face shapes (臉型).</summary>
        internal enum FaceShape
        {
            Oval, Round, Long, Square, Triangle, InvertedTriangle,
        }


        // Base odds of each face shape (oval, round, long, square, triangle, inverted triangle).
        private static readonly float[] ShapeOdds = { 3f, 1.5f, 1.2f, 1.2f, 0.6f, 1f };


        // PA-25 rev 18: Per-race face-shape odds for ALL 25 races (Oval, Round, Long, Square, Triangle, InvertedTriangle)
        private static readonly float[][] RaceShape =
        {
            new[] { 1.6f, 1.2f, 1.2f, 1.2f, 0.9f, 1.1f }, // Human: balanced full diversity
            new[] { 1.6f, 0.3f, 2.2f, 0.4f, 0.2f, 2.2f }, // Elf: slender oval, long, heart/inverted-triangle
            new[] { 0.6f, 2.2f, 0.3f, 2.8f, 1.4f, 0.3f }, // Dwarf: sturdy square, round, broad jaw
            new[] { 0.6f, 1.2f, 0.4f, 0.5f, 0.6f, 3.2f }, // Goblin: wide cranium tapering to pointed chin
            new[] { 0.5f, 0.8f, 0.6f, 3.2f, 2.6f, 0.2f }, // Orc: massive square & heavy-jaw triangle
            new[] { 1.4f, 0.8f, 1.2f, 0.4f, 0.4f, 2.4f }, // Avian: sleek aerodynamic oval & inverted-triangle
            new[] { 1.8f, 1.2f, 1.4f, 0.6f, 0.5f, 1.8f }, // Merfolk: graceful oval, sculpted cheeks, tapered chin
            new[] { 0.8f, 0.4f, 2.4f, 1.6f, 1.4f, 1.2f }, // Lizardfolk: elongated reptilian skull & strong jaw
            new[] { 0.9f, 0.3f, 2.2f, 2.0f, 1.4f, 1.6f }, // Dragonkin: regal angular long & squared draconic jaw
            new[] { 1.0f, 0.3f, 2.4f, 1.2f, 1.0f, 1.4f }, // Zombie: gaunt sunken cheeks & long skull
            new[] { 1.2f, 0.5f, 1.8f, 1.6f, 0.8f, 1.6f }, // Skeleton: crisp sculpted cranium & angular jaw
            new[] { 0.7f, 0.6f, 2.2f, 2.0f, 1.8f, 0.8f }, // Werewolf: fierce angular long/square lupine skull
            new[] { 1.3f, 0.2f, 2.6f, 0.6f, 0.3f, 2.4f }, // Vampire: aristocratic long & sharp inverted-triangle
            new[] { 2.2f, 1.4f, 0.8f, 0.4f, 0.2f, 1.4f }, // Angel: harmonious oval, soft round, delicate heart
            new[] { 1.0f, 0.4f, 1.4f, 1.4f, 0.8f, 2.4f }, // Demon: sharp high-cheekbone inverted-triangle & angular
            new[] { 1.0f, 2.4f, 0.6f, 1.2f, 1.6f, 0.8f }, // Simian: expressive round & broad-muzzle triangle
            new[] { 1.2f, 0.6f, 1.8f, 1.4f, 0.8f, 1.6f }, // Tengu: proud hawkish long & angular jaw
            new[] { 0.4f, 1.0f, 0.8f, 3.4f, 2.4f, 0.2f }, // Oxhead: monumental square & broad bovine jaw
            new[] { 0.6f, 0.2f, 3.6f, 1.0f, 0.8f, 0.8f }, // Horseface: distinctly long noble equine skull
            new[] { 1.2f, 0.8f, 1.8f, 0.8f, 0.6f, 2.2f }, // Shrimpfolk: elongated carapace head & tapered rostrum
            new[] { 0.5f, 1.6f, 0.3f, 3.2f, 1.8f, 0.4f }, // Crabfolk: wide armored broad-square carapace head
            new[] { 1.4f, 0.6f, 1.4f, 0.3f, 0.2f, 3.2f }, // Starborn: high luminous cranium & delicate chin
            new[] { 0.5f, 0.2f, 1.2f, 0.3f, 0.2f, 3.8f }, // Mantid: quintessential inverted-triangle mantis head
            new[] { 1.8f, 1.0f, 1.2f, 1.2f, 0.5f, 1.8f }, // Android: refined symmetrical oval, heart & sleek square
            new[] { 0.4f, 0.6f, 0.6f, 3.8f, 1.2f, 0.4f }, // Automaton: heavy beveled armored square helm
        };


        // What each shape adds to the race mean. Width is read at three heights (temples = skull, cheekbones, jaw); length
        // and the chin finish it. Triangle = narrow brow over a wide jaw; inverted triangle = wide brow tapering to a point.
        // REQ: characters.md#路人-npc (臉型).
        private static Face ShapeMean(FaceShape shape) => shape switch
        {
            FaceShape.Round => new Face { FaceLen = -0.14f, SkullW = 0.07f, CheekW = 0.06f, JawW = 0.12f, ChinW = 0.2f, ChinH = -0.15f, Cheek = 0.15f },
            FaceShape.Long => new Face { FaceLen = 0.2f, SkullW = -0.06f, SkullH = 0.07f, CheekW = -0.04f, JawW = -0.06f, ChinH = 0.22f },
            FaceShape.Square => new Face { FaceLen = -0.03f, JawW = 0.18f, ChinW = 0.36f, ChinH = -0.1f, JawAngle = 0.9f },
            FaceShape.Triangle => new Face { SkullW = -0.06f, CheekW = 0.02f, JawW = 0.17f, ChinW = 0.18f, JawAngle = 0.32f },
            FaceShape.InvertedTriangle => new Face { SkullW = 0.06f, CheekW = 0.1f, JawW = -0.18f, ChinW = -0.34f, ChinH = 0.12f, ChinJut = 0.025f },
            _ => new Face { JawW = -0.03f, ChinW = -0.06f, JawAngle = 0.1f },
        };


        /// <summary>The face shape drawn for <paramref name="spec"/> (what Build gives it).</summary>
        /// <remarks>Pre: none. Post: defined; same spec, same shape. Side effects: none.</remarks>
        internal static FaceShape ShapeOf(in NpcSpec spec) => FaceOf(spec).Shape;


        /// <summary>The era each garment of <paramref name="spec"/> is cut in (what Build dresses it in).</summary>
        /// <remarks>
        /// Pre: none. Post: same spec, same eras; a resident without family culture or borrowed share wears Worn(spec.Era)
        /// throughout. Side effects: none.
        /// </remarks>
        internal static (ArchEra upper, ArchEra lower, ArchEra head) GarmentErasOf(in NpcSpec spec)
        {
            Look look = LookOf(spec);
            return (look.UpperEra, look.LowerEra, look.HeadEra);
        }


        // Replays Build's main stream through the look.
        private static Look LookOf(in NpcSpec spec) => LookOf(spec, out _);

        private static Look LookOf(in NpcSpec spec, out Pcg32 rng)
        {
            rng = new Pcg32(Salt ^ spec.Seed, ((ulong)spec.Race << 16) | ((ulong)spec.Role << 8) | (ulong)spec.Sex);
            return Look.Draw(spec, TraitsOf(spec), ref rng);
        }


        // Replays Build's draws up to the face: the main stream through the look, then the head stream's first draws.
        private static Face FaceOf(in NpcSpec spec)
        {
            Look look = LookOf(spec);
            var hv = new Pcg32(Salt ^ spec.Seed, 0x48454144ul);
            bool ageless = Ageless(spec.Race);
            return Face.Draw(spec, look, ageless, ref hv);
        }


        // Each race's departure from the human mean face (0 = same as a human).
        private static Face FaceMean(NpcRace race) => race switch
        {
            NpcRace.Elf => new Face
            {
                SkullW = -0.06f, FaceLen = 0.06f, JawW = -0.08f, ChinW = -0.1f, LipUp = -0.15f, LipLow = -0.15f, NoseW = -0.12f,
                NoseLen = 0.05f, EyeTilt = 0.035f, EyeOpen = -0.1f, BrowArch = 0.03f, BrowThick = -0.3f,
            },
            NpcRace.Dwarf => new Face { SkullW = 0.06f, NoseW = 0.2f, BrowThick = 0.4f, FaceLen = -0.05f },
            NpcRace.Goblin => new Face { SkullW = 0.04f, EyeSize = 0.1f },
            NpcRace.Orc => new Face
            {
                JawW = 0.25f, ChinW = 0.25f, JawAngle = 0.3f, ChinJut = 0.04f, NoseW = 0.35f, NoseLen = -0.15f, Bridge = -0.3f, LipUp = 0.2f, LipLow = 0.3f,
                BrowThick = 0.4f, EyeSize = -0.1f, EyeOpen = -0.1f,
            },
            NpcRace.Zombie => new Face { CheekW = -0.1f, LipUp = -0.3f, LipLow = -0.3f, EyeOpen = 0.1f, Curve = -0.03f },
            NpcRace.Vampire => new Face
            {
                SkullW = -0.04f, FaceLen = 0.05f, CheekW = 0.08f, JawW = -0.04f, LipUp = -0.2f, LipLow = -0.15f, NoseLen = 0.08f,
                NoseW = -0.1f, BrowArch = 0.05f, BrowSlant = 0.03f,
            },
            NpcRace.Angel => new Face { EyeSize = 0.1f, EyeOpen = 0.1f, LipUp = 0.05f, LipLow = 0.05f, NoseW = -0.08f, BrowThick = -0.2f, FaceLen = -0.03f },
            NpcRace.Demon => new Face { EyeTilt = 0.05f, BrowSlant = 0.06f, BrowArch = 0.04f, JawW = 0.05f, CheekW = 0.06f, Bridge = 0.1f },
            // PA-25 rev 18: Dedicated cranial & facial feature baselines for ALL remaining races
            NpcRace.Avian => new Face { SkullW = -0.05f, SkullD = 0.08f, CheekW = -0.06f, JawW = -0.12f, EyeSize = 0.14f, EyeSpread = 0.08f, EyeTilt = 0.03f, BrowArch = 0.03f },
            NpcRace.Merfolk => new Face { SkullW = -0.03f, CheekW = 0.06f, JawW = -0.08f, ChinW = -0.10f, EyeSize = 0.16f, EyeSpread = 0.08f, EyeTilt = 0.04f, NoseW = -0.12f, LipUp = 0.08f, LipLow = 0.10f },
            NpcRace.Lizardfolk => new Face { SkullW = 0.04f, SkullD = 0.18f, FaceLen = 0.10f, JawW = 0.14f, JawAngle = 0.45f, EyeTilt = 0.04f, BrowThick = 0.25f, BrowSlant = 0.04f },
            NpcRace.Dragonkin => new Face { SkullW = 0.08f, SkullD = 0.20f, CheekW = 0.10f, JawW = 0.18f, JawAngle = 0.65f, ChinJut = 0.05f, EyeSize = 0.06f, EyeTilt = 0.05f, BrowThick = 0.35f, BrowSlant = 0.06f },
            NpcRace.Skeleton => new Face { SkullW = -0.02f, CheekW = 0.12f, JawW = -0.06f, JawAngle = 0.55f, EyeSize = 0.22f, EyeOpen = 0.18f },
            NpcRace.Werewolf => new Face { SkullW = 0.08f, SkullD = 0.22f, CheekW = 0.12f, JawW = 0.20f, JawAngle = 0.55f, ChinJut = 0.06f, BrowThick = 0.42f, BrowSlant = 0.06f, EyeTilt = 0.04f },
            NpcRace.Simian => new Face { SkullW = 0.06f, FaceLen = -0.06f, CheekW = 0.10f, JawW = 0.14f, ChinJut = 0.06f, NoseW = 0.24f, Bridge = -0.22f, LipW = 0.16f, EyeSize = 0.10f, BrowThick = 0.28f },
            NpcRace.Tengu => new Face { SkullW = -0.02f, FaceLen = 0.06f, CheekW = 0.08f, JawW = 0.04f, NoseLen = 0.32f, Bridge = 0.26f, EyeTilt = 0.05f, BrowThick = 0.32f, BrowSlant = 0.05f },
            NpcRace.Oxhead => new Face { SkullW = 0.18f, SkullD = 0.16f, FaceLen = 0.04f, JawW = 0.32f, ChinW = 0.30f, JawAngle = 0.80f, NoseW = 0.40f, BrowThick = 0.45f, BrowSlant = 0.05f },
            NpcRace.Horseface => new Face { SkullW = -0.08f, SkullH = 0.12f, SkullD = 0.24f, FaceLen = 0.26f, JawW = 0.06f, ChinH = 0.20f, NoseLen = 0.28f, Bridge = 0.22f, EyeSpread = 0.10f },
            NpcRace.Shrimpfolk => new Face { SkullW = -0.04f, SkullD = 0.22f, FaceLen = 0.08f, JawW = -0.10f, EyeSpread = 0.20f, EyeSize = 0.18f },
            NpcRace.Crabfolk => new Face { SkullW = 0.24f, SkullH = -0.12f, SkullD = 0.10f, JawW = 0.26f, JawAngle = 0.75f, EyeSpread = 0.22f, BrowThick = 0.30f },
            // A tall, deep cranium over a small pointed chin and a faint nose and mouth.
            NpcRace.Starborn => new Face
            {
                SkullH = 0.32f, SkullD = 0.28f, JawW = -0.2f, ChinW = -0.15f, NoseW = -0.4f, Bridge = -0.3f, LipUp = -0.3f, LipLow = -0.3f,
                EyeSize = 0.25f, EyeTilt = 0.06f, BrowThick = -0.3f,
            },
            NpcRace.Mantid => new Face { SkullW = 0.16f, SkullH = -0.08f, JawW = -0.26f, ChinW = -0.36f, ChinH = 0.14f, EyeSize = 0.32f, EyeSpread = 0.24f, EyeTilt = 0.07f },
            NpcRace.Android => new Face { SkullW = -0.02f, CheekW = 0.02f, JawW = -0.04f, NoseW = -0.08f, EyeSize = 0.08f, EyeTilt = 0.02f, BrowThick = -0.12f },
            NpcRace.Automaton => new Face { SkullW = 0.16f, SkullH = 0.08f, SkullD = 0.16f, JawW = 0.28f, ChinW = 0.30f, JawAngle = 0.95f, BrowThick = 0.40f },
            _ => default,
        };


        private static Color Pick(int[] tones, ref Pcg32 rng) => Hex(tones[rng.NextUInt((uint)tones.Length)]);


        // Pupils sit on whites for plain faces, so these are the iris read from a few metres: dark enough to hold.
        private static readonly int[] HumanIris = { 0x2A1A12, 0x3E2616, 0x5A4022, 0x3A5A7A, 0x3E6A44, 0x5A6066 };
        private static readonly int[] ElfIris = { 0x3A6A9A, 0x3E7A50, 0x6A4A8A, 0x7A8A90, 0x8A6A2A };
        private static readonly int[] OrcIris = { 0x3A2414, 0x8A5A1A, 0x8A2A1A };
        private static readonly int[] AngelIris = { 0x5A90C8, 0xB89A30, 0x5A9A8A, 0x7A6AB8 };
        private static readonly int[] GoblinEyes = { 0xF0D040, 0xF08A30, 0xE04030, 0xA0E040 };
        private static readonly int[] ReptileEyes = { 0xF0C030, 0xE06030, 0x60D060, 0xC040C0 };
        private static readonly int[] WolfEyes = { 0xF0C030, 0x9FD8F0, 0xA0E060 };
        private static readonly int[] VampireEyes = { 0xE83030, 0xA040E0, 0xE0B030 };
        private static readonly int[] DemonEyes = { 0xFFD040, 0xFF4030, 0xB060FF };
        private static readonly int[] BoneGlow = { 0x9FF0FF, 0x9FFF9F, 0xC090FF, 0xFFC060 };
        private static readonly int[] MerfolkEyes = { 0x20181A, 0x1A4A5A, 0x5A4A1A };
        private static readonly int[] BeakTones = { 0xE8B03A, 0xE07A2A, 0x3A3A40, 0xE8DCC0 };
        private static readonly int[] PlumeCrowns = { 0x2A2A30, 0xE8E4DA, 0xB8402E, 0x3A6AA8, 0x8A6A3A };
        private static readonly int[] DemonHorns = { 0x2A2226, 0xD8CCB0, 0x5A1A1A };
    }
}