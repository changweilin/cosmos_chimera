using System.Collections.Generic;
using Cosmimera.Core.Random;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    public static partial class NpcMeshes
    {
        // ---- trades --------------------------------------------------------------------------------------------

        private static void Trade(Fig b, Fig glow, in NpcSpec spec, in Rig r, in Look look, int maxCarried)
        {
            float h = r.H, hr = r.HeadR;
            float3 hand = r.HandR, crown = r.Head + new float3(0f, 0.55f * hr, -0.05f * hr);
            float3 backAt = r.Chest + new float3(0f, -0.08f * h, -r.TrunkZ * 1.5f);
            Color wood = Hex(0x7A5A3A);
            bool late = look.UpperEra == ArchEra.Future || look.UpperEra == ArchEra.Steampunk;
            // REQ: everyday-objects.md#範圍 — kit objects take over the trade's hand tool; hats, aprons and armour stay.
            bool held = Carry(b, glow, spec, r, ObjectKitTable.Shared, maxCarried, out bool shouldered, out bool backed);
            switch (spec.Role)
            {
                case NpcRole.Farmer:
                    b.Zone = ZoneHead;
                    AppendGear(b, GearKind.Headwear, GearContext.Labor, spec, crown + new float3(0f, 0.12f * hr, 0f),
                        Quaternion.identity, hr * 4.5f);
                    b.Zone = ZoneDefault;
                    if (!held)
                    {
                        b.Zone = ZoneHandR;
                        Pole(b, hand, h * 1.02f, wood);
                        b.Slab(new float3(hand.x, h * 1.02f, hand.z), new float3(hand.x, h * 1.02f, hand.z + 0.16f * h), 0.07f * h, 0.012f * h, look.Metal);
                        b.Zone = ZoneDefault;
                    }

                    break;
                case NpcRole.Forager:
                {
                    // Bow slung across the back, quiver over the shoulder.
                    b.Zone = ZoneSpine;
                    AppendGear(b, GearKind.Longbow, GearContext.Travel, spec, backAt + new float3(0f, -0.25f * h, -0.03f * h),
                        Quaternion.Euler(0f, 180f, 25f), h * 0.45f);
                    b.Tube(backAt + new float3(0.1f * h, 0.2f * h, 0.02f * h), backAt + new float3(-0.04f * h, -0.12f * h, 0.02f * h), 0.03f * h,
                        0.025f * h, look.Leather, Shade(look.Leather, 0.85f), 6);
                    b.Zone = ZoneDefault;
                    break;
                }
                case NpcRole.Fisher:
                {
                    b.Zone = ZoneHandR;
                    float3 tip = hand + new float3(0.1f * h, 0.85f * h, 0.75f * h);
                    b.Tube(hand - new float3(0f, 0.1f * h, 0.08f * h), tip, 0.009f * h, 0.003f * h, wood, Shade(wood, 1.2f), 4);
                    b.Tube(tip, tip - new float3(0f, 0.5f * h, 0f), 0.002f * h, 0.002f * h, look.Bone, look.Bone, 3);
                    b.Zone = ZoneDefault;
                    b.Loft(new[]
                    {
                        new Ring(r.HipL + new float3(-r.TrunkX * 0.5f, -0.1f * h, 0f), 0.05f * h, 0.045f * h, Hex(0xB89A5A)),
                        new Ring(r.HipL + new float3(-r.TrunkX * 0.5f, 0.02f * h, 0f), 0.065f * h, 0.055f * h, Hex(0xC8AA6A)),
                    }, 7, true, true);
                    break;
                }
                case NpcRole.Miner:
                    b.Zone = ZoneHead;
                    glow.Zone = ZoneHead;
                    b.Ball(crown, new float3(1.08f, 0.62f, 1.1f) * hr, look.Metal, 8, 4, -0.15f);
                    glow.Ball(crown + new float3(0f, 0.15f * hr, 1.05f * hr), new float3(0.2f, 0.2f, 0.1f) * hr, look.Glow, 6, 3);
                    b.Zone = ZoneDefault;
                    glow.Zone = ZoneDefault;
                    if (!held)
                    {
                        b.Zone = ZoneHandR;
                        AppendGear(b, GearKind.Axe, GearContext.Labor, spec, hand - new float3(0f, 0.15f * h, 0f),
                            Quaternion.Euler(35f, 0f, -12f), h * 0.65f);
                        b.Zone = ZoneDefault;
                    }

                    break;
                case NpcRole.Artisan:
                    // Apron, and a hammer held where the work would be.
                    b.Zone = ZoneSpine;
                    b.Slab(r.Chest + new float3(0f, -0.06f * h, r.TrunkZ * 1.35f), r.Hip + new float3(0f, -0.22f * h, r.TrunkZ * 1.5f),
                        r.TrunkX * 1.35f, 0.008f * h, look.Leather);
                    b.Zone = ZoneDefault;
                    if (!held)
                    {
                        b.Zone = ZoneHandR;
                        AppendGear(b, GearKind.Mace, GearContext.Labor, spec, hand - new float3(0f, 0.05f * h, 0f),
                            Quaternion.Euler(45f, 0f, -10f), h * 0.5f);
                        b.Zone = ZoneDefault;
                    }

                    break;
                case NpcRole.Merchant:
                    // A pack taller than the shoulders with a bedroll on top: wares travel on the back.
                    if (backed)
                    {
                        b.Ball(r.HipR + new float3(r.TrunkX * 0.4f, -0.03f * h, r.TrunkZ * 0.6f), new float3(0.03f, 0.04f, 0.03f) * h, look.Cloth2, 6, 4);
                        break;
                    }

                    b.Zone = ZoneSpine;
                    b.Slab(backAt + new float3(0f, -0.2f * h, -0.06f * h), backAt + new float3(0f, 0.16f * h, -0.06f * h), 0.2f * h, 0.13f * h,
                        look.Leather);
                    b.Tube(backAt + new float3(-0.13f * h, 0.2f * h, -0.06f * h), backAt + new float3(0.13f * h, 0.2f * h, -0.06f * h), 0.05f * h,
                        0.05f * h, look.Accent, Shade(look.Accent, 0.9f), 7);
                    b.Zone = ZoneDefault;
                    b.Ball(r.HipR + new float3(r.TrunkX * 0.4f, -0.03f * h, r.TrunkZ * 0.6f), new float3(0.03f, 0.04f, 0.03f) * h, look.Cloth2, 6, 4);
                    break;
                case NpcRole.Guard:
                {
                    b.Zone = ZoneHead;
                    b.Ball(crown + new float3(0f, -0.05f * hr, 0f), new float3(1.1f, 0.85f, 1.12f) * hr, look.Metal, 8, 5, -0.1f);
                    b.Tube(crown + new float3(0f, 0.75f * hr, 0f), crown + new float3(0f, 1.25f * hr, -0.1f * hr), 0.1f * hr, 0.02f * hr, look.Accent,
                        look.Accent, 4);
                    b.Zone = ZoneHandR;
                    glow.Zone = ZoneHandR;
                    float reach = math.min(h * 1.25f, h + 0.9f);
                    AppendGear(b, GearKind.Spear, GearContext.Combat, spec, new float3(hand.x, 0.02f, hand.z),
                        Quaternion.identity, reach * 0.6f);
                    if (late)
                    {
                        float3 head = new float3(hand.x, reach, hand.z);
                        glow.Tube(head, head + new float3(0f, 0.14f * h, 0f), 0.02f * h, 0.002f, look.Glow, look.Glow, 4);
                    }
                    glow.Zone = ZoneDefault;
                    // Shield on the forearm, face outward.
                    b.Zone = ZoneHandL;
                    float3 boss = (r.ElbowL + r.HandL) * 0.5f + new float3(-0.035f * h, 0f, 0.03f * h);
                    AppendGear(b, GearKind.Shield, GearContext.Combat, spec, boss, Quaternion.Euler(0f, -75f, 0f), h * 0.26f);
                    b.Zone = ZoneDefault;
                    break;
                }
                case NpcRole.Scholar:
                    b.Zone = ZoneHandR;
                    b.Slab(hand + new float3(-0.05f * h, 0.03f * h, 0.03f * h), hand + new float3(0.05f * h, 0.03f * h, 0.03f * h), 0.13f * h,
                        0.035f * h, look.Accent);
                    b.Slab(hand + new float3(-0.045f * h, 0.03f * h, 0.035f * h), hand + new float3(0.045f * h, 0.03f * h, 0.035f * h), 0.12f * h,
                        0.025f * h, Hex(0xEFE8D0));
                    b.Zone = ZoneDefault;
                    break;
                case NpcRole.Cleric:
                {
                    b.Zone = ZoneHandR;
                    glow.Zone = ZoneHandR;
                    float reach = math.min(h * 1.1f, h + 0.5f);
                    AppendGear(b, GearKind.MagicStaff, GearContext.Ceremony, spec, new float3(hand.x, 0.02f, hand.z),
                        Quaternion.identity, reach * 0.6f);
                    glow.Ball(new float3(hand.x, reach + 0.05f * h, hand.z), new float3(0.045f * h), look.Glow, 7, 5);
                    glow.Zone = ZoneDefault;
                    b.Zone = ZoneSpine;
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.Slab(r.Chest + new float3(s * r.TrunkX * 0.45f, 0f, r.TrunkZ * 1.3f),
                            r.Hip + new float3(s * r.TrunkX * 0.5f, -0.2f * h, r.TrunkZ * 1.45f), 0.035f * h, 0.006f * h, look.Accent);
                    }
                    b.Zone = ZoneDefault;

                    break;
                }
                case NpcRole.Healer:
                    b.Zone = ZoneHead;
                    b.Ball(r.Head + new float3(0f, 0.12f * hr, -0.1f * hr), new float3(1.07f, 1.05f, 1.1f) * hr, Hex(0xF0ECE0), 8, 5, 0.12f);
                    b.Zone = ZoneArmL;
                    b.Hoop(math.lerp(r.ShoulderL, r.ElbowL, 0.5f), r.ArmR * 1.6f, 0.012f * h, look.Accent);
                    b.Zone = ZoneDefault;
                    b.Slab(r.HipL + new float3(-r.TrunkX * 0.55f, -0.1f * h, 0f), r.HipL + new float3(-r.TrunkX * 0.55f, 0.02f * h, 0f), 0.1f * h,
                        0.05f * h, look.Leather);
                    break;
                case NpcRole.Laborer:
                {
                    if (shouldered)
                    {
                        break;
                    }

                    b.Zone = ZoneSpine;
                    float3 load = r.ShoulderR + new float3(0.02f * h, 0.09f * h, 0f);
                    b.Slab(load + new float3(0f, -0.06f * h, 0f), load + new float3(0f, 0.08f * h, 0f), 0.18f * h, 0.17f * h, Hex(0x9A7A4A));
                    b.Slab(load + new float3(0f, -0.005f * h, 0f), load + new float3(0f, 0.025f * h, 0f), 0.185f * h, 0.175f * h, Hex(0x6A5030));
                    b.Zone = ZoneDefault;
                    break;
                }
                case NpcRole.Performer:
                {
                    b.Zone = ZoneHead;
                    AppendGear(b, GearKind.Headwear, GearContext.Travel, spec, crown + new float3(0f, 0.15f * hr, 0f),
                        Quaternion.identity, hr * 4.2f);
                    b.Panel(crown + new float3(0.7f * hr, 0.5f * hr, 0f), crown + new float3(0.8f * hr, 0.5f * hr, -0.25f * hr),
                        crown + new float3(1.3f * hr, 1.9f * hr, -0.9f * hr), Hex(0xE8E0D0));
                    // Lute held across the body.
                    b.Zone = ZoneHandR;
                    float3 bowl = hand + new float3(-0.1f * h, -0.02f * h, 0.03f * h);
                    b.Ball(bowl, new float3(0.085f, 0.1f, 0.045f) * h, Hex(0xB8763A), 7, 5);
                    b.Tube(bowl, bowl + new float3(-0.24f * h, 0.16f * h, 0f), 0.014f * h, 0.011f * h, Hex(0x5A3A22), Hex(0x5A3A22), 4);
                    b.Zone = ZoneDefault;
                    break;
                }
                case NpcRole.Leader:
                    Cape(b, r, look.Accent, look.Cloth2, 0.8f, false);
                    b.Zone = ZoneHead;
                    glow.Zone = ZoneHead;
                    b.Hoop(r.Head + new float3(0f, 0.55f * hr, 0f), hr * 0.92f, 0.012f * h, Hex(0xE0B840));
                    glow.Ball(r.Head + new float3(0f, 0.62f * hr, 0.88f * hr), new float3(0.1f, 0.13f, 0.06f) * hr, look.Glow, 5, 3);
                    glow.Zone = ZoneDefault;
                    b.Zone = ZoneHandR;
                    AppendGear(b, GearKind.MagicStaff, GearContext.Status, spec, new float3(hand.x, 0.02f, hand.z),
                        Quaternion.identity, math.min(h * 0.95f, h + 0.3f) * 0.55f);
                    b.Zone = ZoneDefault;
                    break;
            }
        }

        private static void AppendGear(Fig b, GearKind kind, GearContext ctx, in NpcSpec spec, float3 pos, Quaternion rot, float scale)
        {
            ArchMix mix = spec.BorrowShare > 0f
                ? new ArchMix(spec.BorrowRegion, spec.BorrowEra, spec.BorrowShare, 0f, 0f)
                : ArchMix.Pure(spec.Region, spec.Era);
            GearLookSpec look = GearLooks.Sample(kind, ctx, spec.Region, spec.Era, mix,
                spec.Seed ^ ((ulong)kind + 1UL) * 0x9E3779B97F4A7C15UL);
            SceneryMeshes.Part src = GearMeshes.BuildPart(look);
            var mat = float4x4.TRS(pos, rot, new float3(scale));
            int baseIdx = b.Part.P.Count;
            float2 tag = b.CurrentTag();
            for (int i = 0; i < src.P.Count; i++)
            {
                b.Part.Add(math.transform(mat, src.P[i]), src.C[i], tag);
            }
            for (int i = 0; i < src.T.Count; i += 3)
            {
                b.Part.T.Add(baseIdx + src.T[i]);
                b.Part.T.Add(baseIdx + src.T[i + 1]);
                b.Part.T.Add(baseIdx + src.T[i + 2]);
            }
        }

        // A shaft standing on the ground through the hand.
        private static void Pole(Fig b, float3 hand, float top, Color tone) =>
            b.Tube(new float3(hand.x, 0.01f, hand.z), new float3(hand.x, top, hand.z), 0.012f + 0.004f * top, 0.011f + 0.003f * top, Shade(tone, 0.85f),
                tone, 5);

        // ---- age and health ------------------------------------------------------------------------------------

        private static void Ailments(Fig b, in NpcSpec spec, in Rig r, in Look look, ref Pcg32 rng)
        {
            float h = r.H;
            Color linen = Hex(0xEDE6D6);
            if (look.Cane)
            {
                b.Zone = ZoneHandL;
                b.Tube(new float3(r.HandL.x, 0.01f, r.HandL.z), r.HandL + new float3(0f, 0.02f * h, 0f), 0.011f, 0.013f, Hex(0x4A3424), Hex(0x6A4A30), 5);
                b.Tube(r.HandL + new float3(0f, 0.02f * h, -0.04f * h), r.HandL + new float3(0f, 0.02f * h, 0.05f * h), 0.014f, 0.014f, Hex(0x6A4A30),
                    Hex(0x6A4A30), 5);
                b.Zone = ZoneDefault;
            }

            if (look.Bandaged)
            {
                // Where the wrap goes is the person's own story; how many there are follows how ill they are.
                int wraps = spec.Health01 < 0.25f ? 3 : spec.Health01 < 0.35f ? 2 : 1;
                uint first = rng.NextUInt(3);
                for (int i = 0; i < wraps; i++)
                {
                    switch ((first + i) % 3)
                    {
                        case 0:
                            b.Zone = ZoneHead;
                            b.Hoop(r.Head + new float3(0f, 0.38f * r.HeadR, 0f), r.HeadR * 1f, 0.016f * h, linen);
                            b.Zone = ZoneDefault;
                            break;
                        case 1:
                            b.Zone = ZoneArmR;
                            b.Tube(math.lerp(r.ElbowR, r.HandR, 0.15f), math.lerp(r.ElbowR, r.HandR, 0.8f), r.ArmR * 1.35f, r.ArmR * 1.2f, linen,
                                Shade(linen, 0.9f), 6);
                            b.Zone = ZoneDefault;
                            break;
                        default:
                            b.Leg = -1;
                            b.Tube(math.lerp(r.KneeL, r.AnkleL, 0.1f), math.lerp(r.KneeL, r.AnkleL, 0.6f), r.LegR * 1.45f, r.LegR * 1.3f, linen,
                                Shade(linen, 0.9f), 7);
                            b.Leg = 0;
                            break;
                    }
                }
            }
        }
    }
}
