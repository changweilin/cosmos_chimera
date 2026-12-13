using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public static partial class NpcMeshes
    {
        // ========================================================================================================
        // PA-25 rev 10 — Clash Royale Benchmark All-25-Race Hero Sculpt & Visual Consistency Pass
        // ========================================================================================================
        // Elevates EVERY SINGLE ONE of the 25 NpcRace values with unmistakable, stylized, beveled miniature
        // focal silhouettes (inspired by Clash Royale's chunky-yet-refined heroic read at 6-12 m), while strictly
        // preserving flush non-protruding eyes, protagonist ~7-head silhouette, and deterministic PCG hashing
        // (zero UnityEngine.Random calls).
        // ========================================================================================================

        private static void ApplyClashRoyaleRaceSculpt(Fig b, Fig glow, in NpcSpec spec, in Rig r, in Look look)
        {
            float h = r.H;
            float hr = r.HeadR;
            float fit = 1.04f;
            bool hatCovers = HeadwearCoversScalp(spec, look);

            // Unified Clash Royale satin-cel material accents (warm-lit gold/brass, crisp cool-shadow steel, luminous gem)
            Color goldHi = DressWarmTop(Hex(0xF5C242), 0.16f);
            Color goldLo = DressCoolShadow(Hex(0xB87E1E), 0.22f);
            Color steelHi = DressWarmTop(look.Metal, 0.20f);
            Color steelLo = DressCoolShadow(look.Metal, 0.28f);
            Color accHi = DressWarmTop(look.Accent, 0.18f);
            Color accLo = DressCoolShadow(look.Accent, 0.24f);
            Color skinHi = DressWarmTop(look.Skin, 0.14f);
            Color skinLo = DressCoolShadow(look.Skin, 0.20f);
            Color boneHi = DressWarmTop(Hex(0xF6F0DC), 0.10f);
            Color gemGlow = look.Glow;

            b.Zone = ZoneHead;
            glow.Zone = ZoneHead;

            switch (spec.Race)
            {
                case NpcRace.Human:
                {
                    // Heroic Clash Royale tailored collar clasp & sculpted brow-warmth / belt emblem
                    b.Zone = ZoneSpine;
                    glow.Zone = ZoneSpine;
                    float3 collar = r.Chest + new float3(0f, 0.042f * h, r.TrunkZ * 1.10f * fit);
                    b.BevelSlab(collar - new float3(0.032f * h, 0f, 0f), collar + new float3(0.032f * h, 0f, 0f),
                        0.018f * h, 0.014f * h, goldHi, 0.26f);
                    float3 buckle = r.Waist + new float3(0f, 0.008f * h, r.TrunkZ * 1.12f * fit);
                    b.BevelSlab(buckle - new float3(0.026f * h, 0f, 0f), buckle + new float3(0.026f * h, 0f, 0f),
                        0.022f * h, 0.016f * h, goldHi, 0.28f);
                    b.Ball(buckle + new float3(0f, 0f, 0.010f * h), new float3(0.010f, 0.010f, 0.007f) * h, accHi, 6, 4);
                    break;
                }

                case NpcRace.Elf:
                {
                    // Layered filigree ear-cuffs + sculpted twin leaf-crest brow circlet (Archer/Princess elegance)
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 earMid = r.Head + new float3(s * 1.10f * hr, 0.02f * hr, -0.02f * hr);
                        b.Hoop(earMid, 0.12f * hr, 0.028f * hr, goldHi);
                        b.PrismFin(earMid + new float3(s * 0.08f * hr, 0.04f * hr, -0.04f * hr),
                            earMid + new float3(s * 0.10f * hr, -0.04f * hr, 0.02f * hr),
                            earMid + new float3(s * 0.36f * hr, 0.16f * hr, -0.14f * hr), 0.032f * hr, goldHi);
                    }
                    if (!hatCovers)
                    {
                        float3 browMid = r.Head + new float3(0f, 0.56f * hr, 0.88f * hr);
                        b.BevelSlab(browMid - new float3(0.32f * hr, 0.04f * hr, 0.06f * hr),
                            browMid + new float3(0.32f * hr, 0.04f * hr, -0.06f * hr), 0.06f * hr, 0.04f * hr, goldHi, 0.24f);
                        glow.Ball(browMid + new float3(0f, 0.02f * hr, 0.04f * hr), new float3(0.065f, 0.095f, 0.045f) * hr, gemGlow, 6, 4);
                    }
                    break;
                }

                case NpcRace.Dwarf:
                {
                    // Chunky Clash Royale Royal-Giant/Barbarian sculpted gold beard-clasps + forged rune bracers
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 braidRing = r.Head + new float3(s * 0.34f * hr, -0.88f * hr, 0.64f * hr);
                        b.Hoop(braidRing, 0.135f * hr, 0.052f * hr, goldHi);
                        b.Hoop(braidRing + new float3(0f, -0.16f * hr, 0.02f * hr), 0.115f * hr, 0.044f * hr, goldLo);
                    }
                    b.Zone = ZoneArmL;
                    b.Hoop(math.lerp(r.ElbowL, r.HandL, 0.68f), r.ForeR * 1.24f, 0.024f * h, goldHi);
                    b.Zone = ZoneArmR;
                    b.Hoop(math.lerp(r.ElbowR, r.HandR, 0.68f), r.ForeR * 1.24f, 0.024f * h, goldHi);
                    break;
                }

                case NpcRace.Goblin:
                {
                    // Clash Royale Goblin-Barrel charm: twin chunky gold ear-hoops + spiky leather collar studs
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 earTip = r.Head + new float3(s * 1.38f * hr, -0.06f * hr, -0.04f * hr);
                        b.Hoop(earTip, 0.16f * hr, 0.036f * hr, goldHi);
                    }
                    b.Zone = ZoneSpine;
                    for (int i = -2; i <= 2; i++)
                    {
                        float3 stud = r.Chest + new float3(i * 0.028f * h, 0.048f * h, r.TrunkZ * 1.08f * fit);
                        b.Ball(stud, new float3(0.011f, 0.011f, 0.012f) * h, goldHi, 6, 3);
                    }
                    break;
                }

                case NpcRace.Orc:
                {
                    // Sculpted ivory war-tusk bands + jagged bone/iron shoulder crest (Clash Royale Hog/Goblin-Giant punch)
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 tusk = r.Head + new float3(s * 0.30f * hr, -0.44f * hr, 0.88f * hr);
                        b.Tube(tusk, tusk + new float3(s * 0.08f * hr, 0.24f * hr, 0.10f * hr), 0.075f * hr, 0.022f * hr, boneHi, boneHi, 7);
                        b.Hoop(tusk + new float3(s * 0.03f * hr, 0.08f * hr, 0.04f * hr), 0.072f * hr, 0.024f * hr, goldHi);
                    }
                    b.Zone = ZoneSpine;
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 sh = s < 0 ? r.ShoulderL : r.ShoulderR;
                        b.PrismFin(sh + new float3(s * 0.02f * h, 0.04f * h, -0.02f * h),
                            sh + new float3(s * 0.02f * h, 0.04f * h, 0.03f * h),
                            sh + new float3(s * 0.085f * h, 0.095f * h, 0f), 0.020f * h, boneHi);
                    }
                    break;
                }

                case NpcRace.Avian:
                {
                    // Multi-layered swept 3-tier crest plumes + crisp wing-mantle shoulder feathers
                    if (!hatCovers)
                    {
                        for (int k = 0; k < 3; k++)
                        {
                            float lift = 0.86f + k * 0.10f;
                            float back = -0.06f - k * 0.16f;
                            Color pCol = k == 1 ? accHi : skinHi;
                            b.PrismFin(r.Head + new float3(0f, lift * hr, (0.14f - k * 0.10f) * hr),
                                r.Head + new float3(0f, (lift - 0.14f) * hr, (0.04f - k * 0.12f) * hr),
                                r.Head + new float3(0f, (lift + 0.42f) * hr, (back - 0.44f) * hr), 0.052f * hr, pCol);
                        }
                    }
                    b.Zone = ZoneSpine;
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 sh = s < 0 ? r.ShoulderL : r.ShoulderR;
                        b.PrismFin(sh + new float3(0f, 0.03f * h, -0.02f * h),
                            sh + new float3(0f, -0.04f * h, -0.03f * h),
                            sh + new float3(s * 0.09f * h, -0.02f * h, -0.09f * h), 0.022f * h, accHi);
                    }
                    break;
                }

                case NpcRace.Merfolk:
                {
                    // PA-25 rev 17: True scalloped fan-fins (dorsal head/spine crest, flared gill-ear fins, forearm & calf fins)
                    // + splayed 4-digit webbed hands and 3-toe webbed flipper feet.
                    for (int k = 0; k < 5; k++)
                    {
                        float3 fBase = r.Head + new float3(0f, (0.88f - k * 0.16f) * hr, (0.36f - k * 0.30f) * hr);
                        float3 fTip  = fBase + new float3(0f, 0.62f * hr, -0.34f * hr);
                        b.Tube(fBase, fTip, 0.065f * hr, 0.018f * hr, accHi, gemGlow, 5);
                        if (k < 4)
                        {
                            float3 fNext = r.Head + new float3(0f, (0.88f - (k + 1) * 0.16f) * hr, (0.36f - (k + 1) * 0.30f) * hr) + new float3(0f, 0.56f * hr, -0.32f * hr);
                            b.PrismFin(fBase, fTip, fNext, 0.024f * hr, gemGlow);
                        }
                    }
                    for (int s = -1; s <= 1; s += 2)
                    {
                        // Flared ribbed gill-ear fan fins
                        float3 finRoot = r.Head + new float3(s * 0.94f * hr, 0.04f * hr, -0.04f * hr);
                        float3 fTop = finRoot + new float3(s * 0.56f * hr, 0.36f * hr, -0.22f * hr);
                        float3 fMid = finRoot + new float3(s * 0.68f * hr, 0.02f * hr, -0.28f * hr);
                        float3 fBot = finRoot + new float3(s * 0.46f * hr, -0.28f * hr, -0.20f * hr);
                        b.PrismFin(finRoot, fTop, fMid, 0.026f * hr, accHi);
                        b.PrismFin(finRoot, fMid, fBot, 0.026f * hr, gemGlow);
                        b.Tube(finRoot, fTop, 0.036f * hr, 0.012f * hr, accHi, gemGlow, 5);
                        b.Tube(finRoot, fMid, 0.036f * hr, 0.012f * hr, accHi, gemGlow, 5);
                        b.Tube(finRoot, fBot, 0.032f * hr, 0.012f * hr, accHi, gemGlow, 5);
                        // Sweeping forearm blade-fin + webbed amphibian hand
                        b.Zone = s < 0 ? ZoneArmL : ZoneArmR;
                        float3 el = s < 0 ? r.ElbowL : r.ElbowR;
                        float3 hd = s < 0 ? r.HandL : r.HandR;
                        b.PrismFin(el, hd, math.lerp(el, hd, 0.45f) + new float3(s * 0.055f * h, 0.015f * h, -0.045f * h), 0.010f * h, gemGlow);
                        float3 fL = hd + new float3(-0.028f * h, -0.024f * h, 0.044f * h);
                        float3 fC = hd + new float3(0f, -0.028f * h, 0.056f * h);
                        float3 fR = hd + new float3(0.028f * h, -0.024f * h, 0.044f * h);
                        b.PrismFin(hd, fL, fC, 0.006f * h, gemGlow);
                        b.PrismFin(hd, fC, fR, 0.006f * h, gemGlow);
                        b.Tube(hd, fL, 0.006f * h, 0.002f * h, skinHi, accHi, 5);
                        b.Tube(hd, fC, 0.006f * h, 0.002f * h, skinHi, accHi, 5);
                        b.Tube(hd, fR, 0.006f * h, 0.002f * h, skinHi, accHi, 5);
                        // Calf fin + broad webbed flipper foot
                        b.Zone = s < 0 ? ZoneLegL : ZoneLegR;
                        float3 kn = s < 0 ? r.KneeL : r.KneeR;
                        float3 ak = s < 0 ? r.AnkleL : r.AnkleR;
                        b.PrismFin(kn, ak, math.lerp(kn, ak, 0.50f) + new float3(s * 0.048f * h, 0.010f * h, -0.048f * h), 0.010f * h, accHi);
                        float3 tL = ak + new float3(-0.036f * h, -0.032f * h, 0.075f * h);
                        float3 tC = ak + new float3(0f, -0.034f * h, 0.088f * h);
                        float3 tR = ak + new float3(0.036f * h, -0.032f * h, 0.075f * h);
                        b.PrismFin(ak, tL, tC, 0.007f * h, gemGlow);
                        b.PrismFin(ak, tC, tR, 0.007f * h, gemGlow);
                    }
                    b.Zone = ZoneSpine;
                    glow.Zone = ZoneSpine;
                    float3 pearl = r.Chest + new float3(0f, 0.038f * h, r.TrunkZ * 1.12f * fit);
                    b.Hoop(r.Neck + new float3(0f, -0.02f * h, 0f), r.NeckR * 1.55f, 0.016f * h, goldHi);
                    glow.Ball(pearl, new float3(0.016f, 0.018f, 0.012f) * h, gemGlow, 7, 4);
                    break;
                }

                case NpcRace.Lizardfolk:
                {
                    // Stepped 3-ridge beveled dorsal head-crest spines + contrast scale collar plates
                    if (!hatCovers)
                    {
                        for (int k = 0; k < 3; k++)
                        {
                            float yOff = 0.88f - k * 0.18f;
                            float zOff = 0.16f - k * 0.36f;
                            b.PrismFin(r.Head + new float3(0f, yOff * hr, (zOff + 0.16f) * hr),
                                r.Head + new float3(0f, (yOff - 0.12f) * hr, (zOff - 0.14f) * hr),
                                r.Head + new float3(0f, (yOff + 0.36f) * hr, (zOff - 0.24f) * hr), 0.055f * hr, accHi);
                        }
                    }
                    b.Zone = ZoneSpine;
                    b.BevelSlab(r.Chest + new float3(-0.048f * h, 0.030f * h, r.TrunkZ * 1.06f * fit),
                        r.Chest + new float3(0.048f * h, 0.030f * h, r.TrunkZ * 1.06f * fit), 0.024f * h, 0.014f * h, goldLo, 0.26f);
                    break;
                }

                case NpcRace.Dragonkin:
                {
                    // PA-25 rev 17: Multi-tined branching draconic stag antlers (main beam + forward brow tine + outer trez tine + royal fork)
                    // + sweeping dragon whiskers + glowing elemental chest scale crest.
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 a0 = r.Head + new float3(s * 0.54f * hr, 0.78f * hr, 0.02f * hr);
                        float3 a1 = r.Head + new float3(s * 1.08f * hr, 1.48f * hr, -0.24f * hr);
                        float3 a2 = r.Head + new float3(s * 1.56f * hr, 2.24f * hr, -0.52f * hr);
                        float3 aCrownA = a2 + new float3(s * 0.34f * hr, 0.52f * hr, -0.14f * hr);
                        float3 aCrownB = a2 + new float3(-s * 0.18f * hr, 0.58f * hr, 0.24f * hr);
                        float3 browTip = a1 + new float3(s * 0.18f * hr, 0.38f * hr, 0.56f * hr);
                        float3 trezTip = math.lerp(a1, a2, 0.55f) + new float3(s * 0.56f * hr, 0.34f * hr, 0.18f * hr);
                        b.Tube(a0, a1, 0.18f * hr, 0.13f * hr, goldLo, goldHi, 7);
                        b.Tube(a1, a2, 0.13f * hr, 0.09f * hr, goldHi, boneHi, 7);
                        b.Tube(a2, aCrownA, 0.09f * hr, 0.025f * hr, boneHi, boneHi, 6);
                        b.Tube(a2, aCrownB, 0.085f * hr, 0.025f * hr, boneHi, boneHi, 6);
                        b.Tube(a1, browTip, 0.095f * hr, 0.025f * hr, goldHi, boneHi, 6);
                        b.Tube(math.lerp(a1, a2, 0.55f), trezTip, 0.085f * hr, 0.025f * hr, goldHi, boneHi, 6);
                        b.Hoop(math.lerp(a0, a1, 0.45f), 0.17f * hr, 0.042f * hr, goldHi);
                        // Sweeping dragon whiskers from snout
                        float3 w0 = r.Head + new float3(s * 0.38f * hr, -0.22f * hr, 1.18f * hr);
                        float3 w1 = r.Head + new float3(s * 1.12f * hr, -0.34f * hr, 0.84f * hr);
                        float3 w2 = r.Head + new float3(s * 1.48f * hr, -0.12f * hr, 0.16f * hr);
                        b.Tube(w0, w1, 0.040f * hr, 0.024f * hr, goldHi, accHi, 5);
                        b.Tube(w1, w2, 0.024f * hr, 0.010f * hr, accHi, goldHi, 5);
                    }
                    b.Zone = ZoneSpine;
                    glow.Zone = ZoneSpine;
                    float3 crest = r.Chest + new float3(0f, 0.015f * h, r.TrunkZ * 1.14f * fit);
                    b.PrismFin(crest + new float3(-0.038f * h, 0.022f * h, 0f),
                        crest + new float3(0.038f * h, 0.022f * h, 0f),
                        crest + new float3(0f, -0.042f * h, 0.018f * h), 0.016f * h, goldHi);
                    glow.Ball(crest + new float3(0f, 0.002f * h, 0.014f * h), new float3(0.014f, 0.018f, 0.010f) * h, gemGlow, 7, 4);
                    break;
                }

                case NpcRace.Zombie:
                {
                    // PA-25 rev 13: Unmistakable stylized undead decay — exposed pale cheekbone/jaw patch, crooked stitched scar,
                    // sunken glowing hollow eye, exposed ivory rib patches on torn chest, bruised necrosis & tattered wraps.
                    Color bonePale = Hex(0xE8DFC8);
                    Color bruise = Hex(0x5D4B6E);
                    Color rag = Hex(0x7E7464);
                    // Exposed cheekbone & crooked stitched brow/jaw wounds
                    b.Ball(r.Head + new float3(0.46f * hr, -0.22f * hr, 0.72f * hr), new float3(0.24f, 0.16f, 0.12f) * hr, bonePale, 6, 4);
                    b.Ball(r.Head + new float3(-0.38f * hr, 0.34f * hr, 0.74f * hr), new float3(0.22f, 0.14f, 0.10f) * hr, bruise, 6, 4);
                    float3 scar = r.Head + new float3(0.18f * hr, 0.42f * hr, 0.86f * hr);
                    b.BevelSlab(scar - new float3(0.44f * hr, 0.06f * hr, 0.04f * hr),
                        scar + new float3(0.44f * hr, 0.08f * hr, -0.04f * hr), 0.065f * hr, 0.038f * hr, Hex(0x3B2E36), 0.22f);
                    glow.Ball(r.Head + new float3(-0.32f * hr, 0.06f * hr, 0.86f * hr), new float3(0.075f, 0.075f, 0.032f) * hr, Hex(0xA6FF4D), 6, 4);
                    // Exposed ivory ribs peeking through torn chest & bruised shoulder
                    b.Zone = ZoneSpine;
                    glow.Zone = ZoneSpine;
                    for (int ri = 0; ri < 3; ri++)
                    {
                        float3 ribAt = r.Chest + new float3(0.032f * h, (-0.045f - ri * 0.032f) * h, r.ChestZ * 0.98f * fit);
                        b.BevelSlab(ribAt - new float3(0.032f * h, 0f, 0f), ribAt + new float3(0.032f * h, -0.006f * h, -0.012f * h),
                            0.014f * h, 0.014f * h, bonePale, 0.20f);
                    }
                    b.Hoop(r.Neck + new float3(0f, -0.018f * h, 0f), r.NeckR * 1.55f, 0.024f * h, rag);
                    break;
                }

                case NpcRace.Skeleton:
                {
                    // Clash Royale Skeleton King / Guard iconic aesthetic: forged iron-gold brow crown + warm socket rim glow
                    if (!hatCovers)
                    {
                        b.Hoop(r.Head + new float3(0f, 0.62f * hr, 0.02f * hr), 0.92f * hr, 0.065f * hr, steelHi);
                        for (int s = -1; s <= 1; s++)
                        {
                            float3 spike = r.Head + new float3(s * 0.44f * hr, 0.68f * hr, 0.78f * hr);
                            b.PrismFin(spike - new float3(0.10f * hr, 0f, 0f), spike + new float3(0.10f * hr, 0f, 0f),
                                spike + new float3(0f, (s == 0 ? 0.34f : 0.24f) * hr, 0.06f * hr), 0.045f * hr, goldHi);
                        }
                    }
                    for (int s = -1; s <= 1; s += 2)
                    {
                        glow.Ball(r.Head + new float3(s * 0.34f * hr, 0.08f * hr, 0.80f * hr), new float3(0.065f, 0.065f, 0.035f) * hr, Hex(0xFFB838), 6, 4);
                    }
                    break;
                }

                case NpcRace.Werewolf:
                {
                    // PA-25 rev 17: Snarling upper & lower curved wolf fangs + massive curved razor hand-claws + layered fur ruff-mane
                    for (int s = -1; s <= 1; s += 2)
                    {
                        // Upper curved wolf fangs jutting down from muzzle
                        float3 uF = r.Head + new float3(s * 0.22f * hr, -0.26f * hr, 1.32f * hr);
                        b.Tube(uF, uF + new float3(s * 0.03f * hr, -0.32f * hr, 0.06f * hr), 0.075f * hr, 0.016f * hr, boneHi, boneHi, 6);
                        // Lower fangs jutting up slightly forward
                        float3 lF = r.Head + new float3(s * 0.16f * hr, -0.50f * hr, 1.24f * hr);
                        b.Tube(lF, lF + new float3(s * 0.02f * hr, 0.20f * hr, 0.08f * hr), 0.055f * hr, 0.014f * hr, boneHi, boneHi, 5);
                        // 4 long curved razor claws per hand
                        b.Zone = s < 0 ? ZoneArmL : ZoneArmR;
                        float3 hd = s < 0 ? r.HandL : r.HandR;
                        for (int ci = -1; ci <= 2; ci++)
                        {
                            float cx = (ci - 0.5f) * 0.012f * h;
                            float3 c0 = hd + new float3(cx, -0.008f * h, 0.012f * h);
                            float3 c1 = c0 + new float3(cx * 0.35f, -0.020f * h, 0.034f * h);
                            float3 c2 = c1 + new float3(0f, -0.028f * h, 0.016f * h);
                            b.Tube(c0, c1, 0.0075f * h, 0.0050f * h, boneHi, boneHi, 5);
                            b.Tube(c1, c2, 0.0050f * h, 0.0014f * h, boneHi, Hex(0xFFFFFF), 5);
                        }
                    }
                    b.Zone = ZoneHead;
                    b.Hoop(r.Head + new float3(0.84f * hr, 0.74f * hr, -0.02f * hr), 0.14f * hr, 0.034f * hr, goldHi);
                    b.Zone = ZoneSpine;
                    for (int i = -2; i <= 2; i++)
                    {
                        float ang = i * 0.52f;
                        float3 rootP = r.Neck + new float3(math.sin(ang) * 0.085f * h, -0.025f * h, math.cos(ang) * 0.075f * h);
                        b.PrismFin(rootP + new float3(-0.018f * h, 0.02f * h, 0f),
                            rootP + new float3(0.018f * h, 0.02f * h, 0f),
                            rootP + new float3(math.sin(ang) * 0.055f * h, -0.045f * h, math.cos(ang) * 0.045f * h),
                            0.018f * h, skinHi);
                    }
                    break;
                }

                case NpcRace.Vampire:
                {
                    // PA-25 rev 14: Billowing multi-ring pleated aristocratic cloak with flared standing Dracula collar,
                    // sinusoidal cloth folds, midnight-black exterior & crimson-velvet lining (zero stiff flat boxes).
                    b.Zone = ZoneSpine;
                    glow.Zone = ZoneSpine;
                    Color cloakOut = Hex(0x1C182A);
                    Color cloakIn = Hex(0x9E162C);
                    const int Rows = 6, Cols = 9;
                    var pts = new float3[Rows * Cols];
                    var outs = new Color[Rows * Cols];
                    var ins = new Color[Rows * Cols];
                    for (int ri = 0; ri < Rows; ri++)
                    {
                        float t = ri / (float)(Rows - 1);
                        float y = math.lerp(r.Neck.y + 0.015f * h, r.H * 0.14f, t);
                        float halfW = math.lerp(r.ChestX * 1.05f, r.ChestX * 2.15f, math.pow(t, 0.85f));
                        float zBack = -r.ChestZ * (0.95f + 1.45f * t + 0.35f * t * t);
                        for (int ci = 0; ci < Cols; ci++)
                        {
                            float u = (ci / (float)(Cols - 1)) * 2f - 1f;
                            float pleat = math.cos(u * math.PI * 3.0f) * (0.018f * h * t);
                            float arcZ = (1f - u * u) * (-0.045f * h * (0.4f + 0.6f * t));
                            float scallopY = (ri == Rows - 1) ? -math.abs(math.sin(u * math.PI * 2.5f)) * 0.035f * h : 0f;
                            pts[ri * Cols + ci] = new float3(u * halfW, y + scallopY, zBack + arcZ + pleat);
                            outs[ri * Cols + ci] = Shade(cloakOut, 0.90f + 0.12f * (1f - t));
                            ins[ri * Cols + ci] = Shade(cloakIn, 0.85f + 0.18f * (1f - t));
                        }
                    }
                    b.Sheet(pts, outs, Rows, Cols, new float3(0f, 0f, -1f), ins);
                    // Flared standing Dracula collar curving smoothly around neck/shoulders
                    const int CCols = 7;
                    var cPts = new float3[2 * CCols];
                    var cOut = new Color[2 * CCols];
                    var cIn = new Color[2 * CCols];
                    for (int ci = 0; ci < CCols; ci++)
                    {
                        float ang = math.lerp(-1.95f, 1.95f, ci / (float)(CCols - 1));
                        float rBot = r.NeckR * 1.95f;
                        float rTop = r.NeckR * 3.40f;
                        cPts[ci] = r.Neck + new float3(math.sin(ang) * rBot, -0.025f * h, -math.cos(ang) * rBot);
                        cPts[CCols + ci] = r.Neck + new float3(math.sin(ang) * rTop, 0.105f * h, -math.cos(ang) * rTop - 0.02f * h);
                        cOut[ci] = cloakOut; cOut[CCols + ci] = cloakOut;
                        cIn[ci] = cloakIn; cIn[CCols + ci] = Hex(0xC8243E);
                    }
                    b.Sheet(cPts, cOut, 2, CCols, new float3(0f, 0.2f, -1f), cIn);
                    float3 brooch = r.Chest + new float3(0f, 0.042f * h, r.TrunkZ * 1.12f * fit);
                    b.Hoop(brooch, 0.020f * h, 0.008f * h, goldHi);
                    glow.Ball(brooch + new float3(0f, 0f, 0.006f * h), new float3(0.012f, 0.016f, 0.008f) * h, Hex(0xF43F5E), 6, 4);
                    break;
                }

                case NpcRace.Angel:
                {
                    // PA-25 rev 13: Strictly horizontal luminous golden halo elevated cleanly above hair/crown (zero collision!)
                    // Wings are sculpted & scapula-rooted in NpcMeshes.Body.cs (remove floating shoulder fin triangles).
                    if (!hatCovers)
                    {
                        float3 haloAt = r.Head + new float3(0f, 1.62f * hr, 0f);
                        glow.Hoop(haloAt, 0.86f * hr, 0.046f * hr, Hex(0xFFE878));
                        b.Hoop(haloAt + new float3(0f, 0.03f * hr, 0f), 0.90f * hr, 0.024f * hr, goldHi);
                    }
                    b.Zone = ZoneSpine;
                    b.Hoop(r.Neck + new float3(0f, -0.012f * h, 0f), r.NeckR * 1.62f, 0.018f * h, goldHi);
                    break;
                }

                case NpcRace.Demon:
                {
                    // PA-25 rev 17: Heavy ribbed helical curved ram horns sweeping up -> back -> wide out -> curving down & forward past cheeks
                    Color hornDark = Hex(0x282434);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 h0 = r.Head + new float3(s * 0.48f * hr, 0.72f * hr, 0.14f * hr);
                        float3 h1 = r.Head + new float3(s * 1.18f * hr, 1.32f * hr, -0.22f * hr);
                        float3 h2 = r.Head + new float3(s * 1.72f * hr, 1.10f * hr, -0.64f * hr);
                        float3 h3 = r.Head + new float3(s * 1.84f * hr, 0.34f * hr, -0.46f * hr);
                        float3 h4 = r.Head + new float3(s * 1.54f * hr, -0.18f * hr, 0.16f * hr);
                        float3 h5 = r.Head + new float3(s * 1.34f * hr, -0.04f * hr, 0.72f * hr);
                        b.Tube(h0, h1, 0.30f * hr, 0.25f * hr, hornDark, hornDark, 8);
                        b.Tube(h1, h2, 0.25f * hr, 0.21f * hr, hornDark, steelLo, 8);
                        b.Tube(h2, h3, 0.21f * hr, 0.16f * hr, steelLo, hornDark, 8);
                        b.Tube(h3, h4, 0.16f * hr, 0.11f * hr, hornDark, accLo, 7);
                        b.Tube(h4, h5, 0.11f * hr, 0.035f * hr, accLo, Hex(0xFF6B2B), 7);
                        b.Hoop(math.lerp(h0, h1, 0.55f), 0.27f * hr, 0.045f * hr, goldHi);
                        b.Hoop(math.lerp(h1, h2, 0.55f), 0.23f * hr, 0.038f * hr, steelHi);
                    }
                    glow.Ball(r.Head + new float3(0f, 0.42f * hr, 0.90f * hr), new float3(0.065f, 0.095f, 0.035f) * hr, Hex(0xFF6B2B), 6, 4);
                    b.Zone = ZoneSpine;
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 sh = s < 0 ? r.ShoulderL : r.ShoulderR;
                        b.PrismFin(sh + new float3(0f, 0.03f * h, 0f),
                            sh + new float3(0f, -0.02f * h, -0.04f * h),
                            sh + new float3(s * 0.095f * h, 0.085f * h, -0.04f * h), 0.018f * h, accLo);
                    }
                    break;
                }

                case NpcRace.Simian:
                {
                    // Golden Monkey-King inspired brow circlet + forehead gem + layered cheek fur tufts
                    if (!hatCovers)
                    {
                        b.Hoop(r.Head + new float3(0f, 0.56f * hr, 0.04f * hr), 0.96f * hr, 0.056f * hr, goldHi);
                        glow.Ball(r.Head + new float3(0f, 0.56f * hr, 0.96f * hr), new float3(0.08f, 0.08f, 0.05f) * hr, Hex(0xFF4D4D), 7, 4);
                    }
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 cheek = r.Head + new float3(s * 0.88f * hr, -0.18f * hr, 0.12f * hr);
                        b.PrismFin(cheek + new float3(0f, 0.14f * hr, 0f), cheek + new float3(0f, -0.14f * hr, 0f),
                            cheek + new float3(s * 0.28f * hr, -0.04f * hr, -0.08f * hr), 0.036f * hr, skinHi);
                    }
                    break;
                }

                case NpcRace.Tengu:
                {
                    // Yamabushi crimson-gold forehead tokin badge + twin swept crow-plume shoulder fins
                    if (!hatCovers)
                    {
                        float3 tokin = r.Head + new float3(0f, 0.86f * hr, 0.42f * hr);
                        b.BevelSlab(tokin - new float3(0.18f * hr, 0f, 0f), tokin + new float3(0.18f * hr, 0f, 0f),
                            0.20f * hr, 0.18f * hr, Hex(0xDC2626), 0.26f);
                        b.Hoop(tokin, 0.22f * hr, 0.038f * hr, goldHi);
                    }
                    b.Zone = ZoneSpine;
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 sh = s < 0 ? r.ShoulderL : r.ShoulderR;
                        b.PrismFin(sh + new float3(0f, 0.03f * h, -0.03f * h),
                            sh + new float3(0f, -0.04f * h, -0.03f * h),
                            sh + new float3(s * 0.10f * h, 0.04f * h, -0.10f * h), 0.020f * h, Hex(0x1E2232));
                    }
                    break;
                }

                case NpcRace.Oxhead:
                {
                    // Heavy forged bronze nose-ring + riveted twin horn-bands + chunky bronze shoulder yoke
                    b.Hoop(r.Head + new float3(0f, -0.26f * hr, 1.06f * hr), 0.18f * hr, 0.044f * hr, goldHi);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.Hoop(r.Head + new float3(s * 0.78f * hr, 0.88f * hr, 0.06f * hr), 0.19f * hr, 0.048f * hr, goldLo);
                    }
                    b.Zone = ZoneSpine;
                    b.BevelSlab(r.ShoulderL + new float3(0f, 0.035f * h, 0f), r.ShoulderR + new float3(0f, 0.035f * h, 0f),
                        0.032f * h, 0.045f * h, goldLo, 0.26f);
                    break;
                }

                case NpcRace.Horseface:
                {
                    // PA-25 rev 17: Sculpted equine horse head (elongated nasal bridge, flared muzzle/nostrils, jowl cheeks, tall cupped ears,
                    // thick sweeping crest mane) + lush multi-strand flowing horse tail sweeping from the rump.
                    b.Tube(r.Head + new float3(0f, 0.02f * hr, 0.52f * hr), r.Head + new float3(0f, -0.46f * hr, 2.02f * hr), 0.46f * hr, 0.30f * hr, skinHi, skinLo, 8);
                    b.Ball(r.Head + new float3(0f, -0.50f * hr, 2.08f * hr), new float3(0.36f, 0.28f, 0.30f) * hr, skinLo, 8, 6);
                    b.Ball(r.Head + new float3(0f, -0.48f * hr, 0.56f * hr), new float3(0.56f, 0.42f, 0.52f) * hr, skinHi, 8, 6);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.Tube(r.Head + new float3(s * 0.46f * hr, 0.72f * hr, -0.02f * hr), r.Head + new float3(s * 0.70f * hr, 1.96f * hr, 0.12f * hr), 0.22f * hr, 0.045f * hr, skinHi, skinLo, 7);
                        b.Hoop(r.Head + new float3(s * 0.78f * hr, -0.14f * hr, 0.42f * hr), 0.13f * hr, 0.036f * hr, goldHi);
                    }
                    if (!hatCovers)
                    {
                        for (int k = 0; k < 5; k++)
                        {
                            float3 mRoot = r.Head + new float3(0f, (1.02f - k * 0.22f) * hr, (0.20f - k * 0.30f) * hr);
                            b.PrismFin(mRoot + new float3(0f, 0.14f * hr, 0.12f * hr),
                                mRoot + new float3(0f, -0.16f * hr, -0.12f * hr),
                                mRoot + new float3(0f, 0.36f * hr, -0.38f * hr), 0.068f * hr, look.Hair);
                        }
                    }
                    // Lush long flowing multi-strand horse tail sweeping dynamically from rump
                    b.Zone = ZoneSpine;
                    float3 tDock = r.Hip + new float3(0f, 0.01f * h, -r.HipZ * 0.85f);
                    float3 tArch = tDock + new float3(0.05f * h, 0.02f * h, -0.16f * h);
                    b.Tube(tDock, tArch, 0.028f * h, 0.034f * h, look.Hair, look.Hair, 7);
                    for (int si = -2; si <= 2; si++)
                    {
                        float3 sMid = tArch + new float3((0.06f + si * 0.022f) * h, -0.18f * h, (-0.10f + math.abs(si) * 0.015f) * h);
                        float3 sEnd = sMid + new float3((0.05f + si * 0.026f) * h, -0.22f * h, 0.02f * h);
                        b.Tube(tArch, sMid, 0.026f * h, 0.030f * h, look.Hair, look.Hair, 6);
                        b.Tube(sMid, sEnd, 0.030f * h, 0.010f * h, look.Hair, skinLo, 6);
                    }
                    break;
                }

                case NpcRace.Shrimpfolk:
                {
                    // PA-25 rev 14: True mantis-shrimp warrior — serrated rostrum crest, extended protruding stalked eyes,
                    // sweeping antennae, legless 6-segment curved armored shrimp tail + 5-blade tail fan, and lethal raptorial strike-claws.
                    b.Tube(r.Head + new float3(0f, 0.14f * hr, 0.65f * hr), r.Head + new float3(0f, 0.38f * hr, 1.65f * hr), 0.24f * hr, 0.05f * hr, skinHi, accHi, 6);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        // Extended protruding stalked shrimp eyes
                        float3 stalk0 = r.Head + new float3(s * 0.42f * hr, 0.34f * hr, 0.66f * hr);
                        float3 stalk1 = r.Head + new float3(s * 0.82f * hr, 0.66f * hr, 1.12f * hr);
                        b.Tube(stalk0, stalk1, 0.085f * hr, 0.075f * hr, skinHi, accHi, 6);
                        b.Ball(stalk1, new float3(0.16f, 0.16f, 0.16f) * hr, Hex(0x161A26), 7, 5);
                        // Long sweeping shrimp antennae
                        float3 ant0 = r.Head + new float3(s * 0.32f * hr, 0.48f * hr, 0.78f * hr);
                        float3 ant1 = r.Head + new float3(s * 1.10f * hr, 1.48f * hr, 0.64f * hr);
                        float3 ant2 = r.Head + new float3(s * 1.85f * hr, 1.12f * hr, -0.58f * hr);
                        b.Tube(ant0, ant1, 0.052f * hr, 0.028f * hr, accHi, skinHi, 6);
                        b.Tube(ant1, ant2, 0.028f * hr, 0.012f * hr, skinHi, goldHi, 6);
                        // PA-25 rev 17: Peacock Mantis-Shrimp heavy calcified hammer-club "Iron Fists" (蝦蛄鐵拳)
                        b.Zone = s < 0 ? ZoneArmL : ZoneArmR;
                        float3 wr = s < 0 ? r.HandL : r.HandR;
                        float3 knuckle = wr + new float3(s * 0.024f * h, -0.025f * h, 0.105f * h);
                        float3 heel = knuckle + new float3(-s * 0.018f * h, -0.065f * h, -0.032f * h);
                        b.Tube(wr, knuckle, r.ForeR * 2.15f, r.ForeR * 2.35f, accHi, Hex(0x28E0D8), 8);
                        b.Ball(knuckle, new float3(r.ForeR * 2.75f, r.ForeR * 2.65f, r.ForeR * 3.15f), boneHi, 10, 7);
                        b.Hoop(math.lerp(wr, knuckle, 0.65f), r.ForeR * 2.45f, 0.014f * h, goldHi);
                        b.Ball(heel, new float3(r.ForeR * 2.10f, r.ForeR * 1.95f, r.ForeR * 2.25f), accHi, 8, 6);
                    }
                    // Curved 6-segment armored shrimp abdomen replacing bipedal legs + 5-blade fanned tail
                    b.Zone = ZoneSpine;
                    float3 prev = r.Hip;
                    for (int seg = 1; seg <= 6; seg++)
                    {
                        float ft = seg / 6f;
                        float ang = ft * 1.35f;
                        float3 next = new float3(0f, math.lerp(r.Hip.y, 0.07f * h, ft), -math.sin(ang) * 0.22f * h + ft * 0.10f * h);
                        float rad = math.lerp(r.HipX * 0.95f, r.HipX * 0.34f, ft);
                        b.Tube(prev, next, rad * 1.06f, rad * 0.92f, (seg & 1) == 0 ? skinHi : accHi, skinLo, 8);
                        b.Hoop(next, rad * 1.02f, 0.012f * h, goldHi);
                        prev = next;
                    }
                    for (int f = -2; f <= 2; f++)
                    {
                        float3 fanTip = prev + new float3(f * 0.042f * h, -0.035f * h, 0.085f * h - math.abs(f) * 0.012f * h);
                        b.PrismFin(prev + new float3(-0.015f * h, 0.01f * h, 0f), prev + new float3(0.015f * h, 0.01f * h, 0f), fanTip, 0.014f * h, f == 0 ? goldHi : accHi);
                    }
                    break;
                }

                case NpcRace.Crabfolk:
                {
                    // PA-25 rev 14: Twin separately protruding crab eye-stalks, coiled spiral hermit-crab shell on back,
                    // and dramatically asymmetric giant hydraulic-shear crusher claw (right) vs smaller cutter claw (left).
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 e0 = r.Head + new float3(s * 0.46f * hr, 0.62f * hr, 0.42f * hr);
                        float3 e1 = r.Head + new float3(s * 0.68f * hr, 1.24f * hr, 0.56f * hr);
                        b.Tube(e0, e1, 0.10f * hr, 0.085f * hr, skinHi, accHi, 6);
                        b.Ball(e1, new float3(0.18f, 0.18f, 0.18f) * hr, Hex(0x161A26), 7, 5);
                        b.Hoop(e1 - new float3(0f, 0.08f * hr, 0f), 0.14f * hr, 0.032f * hr, goldHi);
                    }
                    // Asymmetric spiral hermit-crab conch shell mounted on upper back
                    b.Zone = ZoneSpine;
                    Color shellA = Hex(0xE8BC7C), shellB = Hex(0xC66238);
                    float3 shBase = r.Chest + new float3(0f, -0.02f * h, -r.ChestZ * 1.10f);
                    for (int wi = 0; wi < 12; wi++)
                    {
                        float ft = wi / 11f;
                        float ang = ft * 3.8f;
                        float rad = math.lerp(r.ChestX * 0.96f, r.ChestX * 0.16f, ft);
                        float3 wPos = shBase + new float3(math.cos(ang) * 0.055f * h + ft * 0.12f * h, math.sin(ang) * 0.045f * h + ft * 0.10f * h, -ft * 0.22f * h);
                        b.Ball(wPos, new float3(rad, rad * 0.92f, rad * 0.95f), (wi & 1) == 0 ? shellA : shellB, 8, 6);
                    }
                    // Dramatically asymmetric hydraulic-shear pincers (Right = 1.65x giant crusher shear, Left = 0.95x cutter)
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.Zone = s < 0 ? ZoneArmL : ZoneArmR;
                        float sc = s > 0 ? 1.65f : 0.95f;
                        float3 wr = s < 0 ? r.HandL : r.HandR;
                        float3 palm = wr + new float3(s * 0.015f * h, -0.05f * h * sc, 0.055f * h * sc);
                        b.Ball(palm, new float3(r.WristR * 2.6f * sc, r.WristR * 2.9f * sc, r.WristR * 3.2f * sc), accHi, 8, 6);
                        // Upper fixed shear anvil jaw + lower angled serrated cutting jaw
                        b.Tube(palm, palm + new float3(-s * 0.025f * h * sc, -0.075f * h * sc, 0.085f * h * sc), r.WristR * 1.5f * sc, r.WristR * 0.35f * sc, accHi, boneHi, 6);
                        b.Tube(palm, palm + new float3(s * 0.025f * h * sc, -0.095f * h * sc, 0.025f * h * sc), r.WristR * 1.2f * sc, r.WristR * 0.25f * sc, skinHi, boneHi, 6);
                    }
                    break;
                }

                case NpcRace.Starborn:
                {
                    // Floating astral halo-ring + glowing forehead star-crystal + floating shoulder prism-shards
                    if (!hatCovers)
                    {
                        glow.Hoop(r.Head + new float3(0f, 1.64f * hr, -0.04f * hr), 0.84f * hr, 0.038f * hr, gemGlow);
                    }
                    glow.Ball(r.Head + new float3(0f, 0.48f * hr, 0.90f * hr), new float3(0.075f, 0.105f, 0.040f) * hr, gemGlow, 6, 4);
                    b.Zone = ZoneSpine;
                    glow.Zone = ZoneSpine;
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 sh = (s < 0 ? r.ShoulderL : r.ShoulderR) + new float3(s * 0.055f * h, 0.075f * h, -0.02f * h);
                        glow.Ball(sh, new float3(0.014f, 0.026f, 0.014f) * h, gemGlow, 5, 3);
                    }
                    break;
                }

                case NpcRace.Mantid:
                {
                    // PA-25 rev 14: Fierce praying-mantis raptorial scythe-blades (spined femur + huge sweeping curved razor tibia),
                    // bulging faceted compound eyes, long whip antennae & folded translucent jade wings.
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 a0 = r.Head + new float3(s * 0.30f * hr, 0.78f * hr, 0.44f * hr);
                        float3 a1 = r.Head + new float3(s * 0.92f * hr, 1.62f * hr, 0.52f * hr);
                        b.Tube(a0, a1, 0.042f * hr, 0.014f * hr, skinHi, goldHi, 6);
                        glow.Ball(r.Head + new float3(s * 0.88f * hr, 0.22f * hr, 0.46f * hr), new float3(0.34f, 0.40f, 0.32f) * hr, Hex(0xFACF4A), 7, 5);
                        b.Zone = s < 0 ? ZoneArmL : ZoneArmR;
                        float3 el = s < 0 ? r.ElbowL : r.ElbowR;
                        float3 wr = s < 0 ? r.HandL : r.HandR;
                        float3 scytheMid = wr + new float3(s * 0.035f * h, 0.035f * h, 0.145f * h);
                        float3 scytheTip = scytheMid + new float3(-s * 0.045f * h, -0.195f * h, 0.055f * h);
                        b.PrismFin(el, wr, scytheMid, 0.020f * h, skinHi);
                        b.PrismFin(wr, scytheMid, scytheTip, 0.018f * h, accHi);
                        b.Tube(scytheMid, scytheTip, 0.012f * h, 0.003f * h, goldHi, Hex(0xE8FF8A), 5);
                    }
                    break;
                }

                case NpcRace.Android:
                {
                    // Sleek white-gold ceramic cheek-trim + holographic cyan temple HUD + glowing chest core badge
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float3 ear = r.Head + new float3(s * 0.96f * hr, 0.06f * hr, 0.08f * hr);
                        b.Hoop(ear, 0.14f * hr, 0.032f * hr, steelHi);
                        glow.Ball(ear + new float3(s * 0.05f * hr, 0f, 0.04f * hr), new float3(0.045f, 0.045f, 0.035f) * hr, Hex(0x38E8FF), 6, 3);
                    }
                    b.Zone = ZoneSpine;
                    glow.Zone = ZoneSpine;
                    float3 core = r.Chest + new float3(0f, 0.018f * h, r.TrunkZ * 1.13f * fit);
                    b.Hoop(core, 0.022f * h, 0.008f * h, steelHi);
                    glow.Ball(core + new float3(0f, 0f, 0.006f * h), new float3(0.013f, 0.013f, 0.008f) * h, Hex(0x38E8FF), 6, 4);
                    break;
                }

                case NpcRace.Automaton:
                {
                    // Clash Royale P.E.K.K.A / Mini-P.E.K.K.A inspired beveled brass/steel helm-crest + glowing visor + steam-vent fin
                    if (!hatCovers)
                    {
                        b.PrismFin(r.Head + new float3(0f, 0.92f * hr, 0.36f * hr),
                            r.Head + new float3(0f, 0.88f * hr, -0.44f * hr),
                            r.Head + new float3(0f, 1.38f * hr, -0.18f * hr), 0.075f * hr, goldHi);
                    }
                    glow.BevelSlab(r.Head + new float3(-0.46f * hr, 0.10f * hr, 0.88f * hr),
                        r.Head + new float3(0.46f * hr, 0.10f * hr, 0.88f * hr), 0.085f * hr, 0.045f * hr, Hex(0x38E8FF), 0.22f);
                    b.Zone = ZoneSpine;
                    b.BevelSlab(r.Chest + new float3(0f, 0.04f * h, -r.TrunkZ * 1.18f * fit),
                        r.Waist + new float3(0f, 0.05f * h, -r.TrunkZ * 1.16f * fit), 0.048f * h, 0.042f * h, steelLo, 0.28f);
                    break;
                }
            }

            b.Zone = ZoneDefault;
            glow.Zone = ZoneDefault;
        }
    }
}
