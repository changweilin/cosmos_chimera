using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;


namespace Cosmimera.Bootstrap.Demo
{
    // REQ: docs/design/everyday-objects.md#範圍 (NPC 職業道具) — residents carry 1–2 objects of their profession,
    // assembled from the forge part kits, in hand or stowed on the hip or back.
    public static partial class NpcMeshes
    {
        private const ulong CarrySalt = 0x6361_7272_7970_726Ful; // "carrypro"


        // Kits are modelled for a 1.72 m adult; a goblin's hoe is shorter, an orc's a little longer.
        private const float KitHeightM = 1.72f;


        /// <summary>Profession objects <paramref name="spec"/> carries, in drawing order (the first may be held).</summary>
        /// <remarks>
        /// Pre: kit may be null. Post: empty when kit is null or no function of ObjectCatalog.CarriedBy(spec.Role) is
        /// delivered for every era; otherwise 1–2 distinct delivered functions of that list; same spec and kit → same list.
        /// Side effects: allocates the list.
        /// </remarks>
        internal static List<ObjectFunction> CarriedObjects(in NpcSpec spec, ObjectKitTable kit)
        {
            var picked = new List<ObjectFunction>(2);
            if (kit == null) return picked;
            var pool = new List<ObjectFunction>();
            foreach (ObjectFunction fn in ObjectCatalog.CarriedBy(spec.Role))
            {
                if (kit.HasEveryEra(fn)) pool.Add(fn);
            }


            if (pool.Count == 0) return picked;
            // Its own stream, so carrying never shifts the body, clothes or pose drawn from the resident's main stream.
            var rng = new Pcg32(spec.Seed ^ CarrySalt, (ulong)spec.Role);
            int count = pool.Count >= 2 && rng.NextUInt(2) == 0 ? 2 : 1;
            for (int i = 0; i < count; i++)
            {
                int k = rng.NextInt(0, pool.Count);
                picked.Add(pool[k]);
                pool.RemoveAt(k);
            }


            return picked;
        }


        /// <summary>Look of one carried object: the resident's culture and borrowed style, worn like its era's settlements.</summary>
        /// <remarks>Pre: fn defined. Post: deterministic per (spec, fn). Side effects: allocates the spec.</remarks>
        internal static ObjectLookSpec CarriedLook(in NpcSpec spec, ObjectFunction fn)
        {
            (float age, float damage) = ArchitectureMeshes.EraWear(spec.Era);
            ArchMix mix = spec.BorrowShare > 0f
                ? new ArchMix(spec.BorrowRegion, spec.BorrowEra, spec.BorrowShare, age, damage)
                : new ArchMix(spec.Region, spec.Era, 0f, age, damage);
            return ObjectLooks.Sample(fn, spec.Region, spec.Era, mix, spec.Seed ^ ((ulong)fn + 1UL) * 0x9E3779B97F4A7C15UL);
        }


        // The trades whose own hand prop is the very tool the kit now supplies (pole-hoe, axe, mace).
        private static bool KitReplacesHandProp(NpcRole role) =>
            role == NpcRole.Farmer || role == NpcRole.Miner || role == NpcRole.Artisan;


        // Hands left empty by Trade (the merchant's pack rides the back, a child's hands are free).
        private static bool HandFree(NpcRole role) =>
            KitReplacesHandProp(role) || role == NpcRole.Merchant || role == NpcRole.None;


        // Portable share of a vessel kit: the kits are stall-sized; a porter's box is smaller.
        private const float ShoulderedVesselScale = 0.6f;


        /// <summary>
        /// Draws the carried objects. Returns true when one is held in the right hand; <paramref name="shouldered"/> is
        /// true when a vessel rides the right shoulder, <paramref name="backed"/> when a backpack is worn. Trade then
        /// skips its own prop in that place.
        /// </summary>
        private static bool Carry(Fig b, Fig glow, in NpcSpec spec, in Rig r, ObjectKitTable kit, int maxCarried, out bool shouldered,
            out bool backed)
        {
            shouldered = false;
            backed = false;
            List<ObjectFunction> carried = CarriedObjects(spec, kit);
            if (carried.Count == 0) return false;


            float h = r.H;
            float kitScale = math.clamp(h / KitHeightM, 0.6f, 1.15f);
            bool held = false;
            int hipSide = 1;
            var pos = new List<Vector3>();
            var col = new List<Color>();
            var body = new List<int>();
            var lit = new List<int>();
            for (int i = 0; i < carried.Count && i < maxCarried; i++)
            {
                ObjectLookSpec look = CarriedLook(spec, carried[i]);
                if (!ObjectMeshes.CanBuild(look, kit)) continue;
                pos.Clear();
                col.Clear();
                body.Clear();
                lit.Clear();
                ObjectMeshes.Assemble(look, kit, pos, null, col, body, lit);
                float localH = 0f;
                foreach (Vector3 p in pos) localH = math.max(localH, p.y);
                float height = localH * kitScale;


                ObjectFamily family = ObjectCatalog.Get(carried[i]).Family;
                // A banner is a pole first: it stands through the hand or is slung like a long tool, never hip-hung.
                bool hafted = family == ObjectFamily.Hafted || carried[i] == ObjectFunction.Banner;
                // Kits face −Z; residents face +Z.
                Quaternion turn = Quaternion.Euler(0f, 180f, 0f);
                float3 at;
                Quaternion rot;
                float scale = kitScale;
                float2 tag;
                bool isBackpack = false;
                bool isBackSlung = false;
                if (carried[i] == ObjectFunction.Backpack)
                {
                    // The kit hangs from its haul loop with the bag behind the straps: hook it under the nape.
                    backed = true;
                    isBackpack = true;
                    at = r.Chest + new float3(0f, 0.12f * h, -r.TrunkZ * 1.15f);
                    rot = turn;
                    tag = new float2(ZoneSpine, 1f);
                }
                else if (family == ObjectFamily.Vessel && !shouldered)
                {
                    // Boxes and casks ride the shoulder like the porter's load they replace; never on the hip, where a
                    // stall-sized crate would stand in front of the legs.
                    shouldered = true;
                    scale = kitScale * ShoulderedVesselScale;
                    at = r.ShoulderR + new float3(0.02f * h, 0.03f * h, 0f);
                    rot = turn;
                    tag = new float2(ZoneSpine, 1f);
                }
                else if (family == ObjectFamily.Vessel)
                {
                    continue;
                }
                else if (!held && HandFree(spec.Role))
                {
                    held = true;
                    tag = new float2(ZoneHandR, 1f);
                    if (hafted && height > 0.6f * h)
                    {
                        // A long tool stands on the ground through the hand, like the old farmer's pole.
                        at = new float3(r.HandR.x, 0.01f, r.HandR.z);
                        rot = Quaternion.Euler(6f, 0f, -4f) * turn;
                    }
                    else if (hafted)
                    {
                        rot = Quaternion.Euler(35f, 0f, -12f) * turn;
                        at = r.HandR - (float3)(rot * new Vector3(0f, 0.12f * height, 0f));
                    }
                    else
                    {
                        rot = Quaternion.Euler(-10f, 0f, 0f) * turn;
                        at = r.HandR + new float3(0f, -0.02f * h, 0.03f * h);
                    }
                }
                else if (hafted)
                {
                    // Slung diagonally across the back, centred between the shoulder blades.
                    isBackSlung = true;
                    rot = Quaternion.Euler(0f, 0f, 35f) * turn;
                    float3 back = r.Chest + new float3(0f, -0.08f * h, -r.TrunkZ * 1.5f);
                    at = back - (float3)(rot * new Vector3(0f, 0.5f * height, 0f));
                    tag = new float2(ZoneSpine, 1f);
                }
                else
                {
                    float3 hip = hipSide > 0 ? r.HipR : r.HipL;
                    at = hip + new float3(hipSide * r.TrunkX * 0.6f, -0.03f * h, r.TrunkZ * 0.2f);
                    rot = turn;
                    hipSide = -hipSide;
                    tag = new float2(ZoneDefault, 1f);
                }


                float4x4 m = float4x4.TRS(at, rot, new float3(scale));
                float stow = tag.x == ZoneHandR ? 1f : 0.94f;
                Append(b.Part, m, pos, col, body, tag, localH, stow);
                AddCarryBevelAccent(b, m, pos, col, body, lit.Count > 0, isBackpack, isBackSlung, hafted, scale, h, tag, stow);
                Append(glow.Part, m, pos, col, lit, tag, 0f, 1f);
            }


            return held;
        }


        // PA-22: Upgrades carried lanterns, scrolls, pouches, packs and back-mounted props with Clash Royale BevelSlab
        // chamfered trim/caps fitted to the kit's true local bounds. Flat props preserve their exact thin-to-wide ratio,
        // non-glowing trims inherit PA-14's stow AO, and glowing lantern cores remain completely unobstructed.
        private static void AddCarryBevelAccent(Fig b, float4x4 m, List<Vector3> pos, List<Color> col, List<int> body,
            bool hasGlow, bool isBackpack, bool isBackSlung, bool hafted, float scale, float h, float2 tag, float stow)
        {
            if (body.Count == 0) return;


            float3 minP = new float3(float.MaxValue);
            float3 maxP = new float3(float.MinValue);
            float3 sumCol = float3.zero;
            int count = 0;
            for (int i = 0; i < body.Count; i++)
            {
                int idx = body[i];
                float3 p = (float3)pos[idx];
                minP = math.min(minP, p);
                maxP = math.max(maxP, p);
                Color c = col[idx];
                sumCol += new float3(c.r, c.g, c.b);
                count++;
            }


            float3 ext = maxP - minP;
            float w = ext.x * scale;
            float d = ext.z * scale;
            float spanY = ext.y * scale;
            if (count == 0 || spanY < 0.008f || w < 0.004f || d < 0.004f) return;


            float3 avg = sumCol / count;
            Color baseTone = new Color(avg.x, avg.y, avg.z, 1f);
            Color trimTone = Shade(baseTone, 1.04f * stow);
            Color darkTrim = Shade(baseTone, 0.86f * stow);
            float midX = (minP.x + maxP.x) * 0.5f;
            float midZ = (minP.z + maxP.z) * 0.5f;


            int prevZone = b.Zone;
            b.Zone = (int)tag.x;


            if (hasGlow)
            {
                // Lanterns / lit relics: chunky chamfered top cap + bottom plinth framing the full-bright glow core.
                float capY = math.max(ext.y * 0.16f, 0.014f / math.max(scale, 0.1f));
                float3 botA = math.transform(m, new float3(midX, minP.y - capY * 0.15f, midZ));
                float3 botB = math.transform(m, new float3(midX, minP.y + capY * 0.85f, midZ));
                float3 topA = math.transform(m, new float3(midX, maxP.y - capY * 0.90f, midZ));
                float3 topB = math.transform(m, new float3(midX, maxP.y + capY * 0.15f, midZ));
                b.BevelSlab(botA, botB, w * 1.05f, d * 1.05f, darkTrim, 0.26f);
                b.BevelSlab(topA, topB, w * 1.08f, d * 1.08f, trimTone, 0.28f);
            }
            else if (isBackpack)
            {
                // Backpacks: chamfered upper lid flap + reinforced lower bedroll base block.
                float3 lidA = math.transform(m, new float3(midX, math.lerp(minP.y, maxP.y, 0.66f), midZ));
                float3 lidB = math.transform(m, new float3(midX, maxP.y + ext.y * 0.03f, midZ));
                b.BevelSlab(lidA, lidB, w * 1.05f, d * 1.06f, trimTone, 0.26f);
                float3 baseA = math.transform(m, new float3(midX, minP.y, midZ));
                float3 baseB = math.transform(m, new float3(midX, math.lerp(minP.y, maxP.y, 0.18f), midZ));
                b.BevelSlab(baseA, baseB, w * 1.03f, d * 1.04f, darkTrim, 0.24f);
            }
            else if (isBackSlung)
            {
                // Back-mounted poles / banners / tools: chunky bevelled harness collar anchoring the shaft to the spine.
                float3 colA = math.transform(m, new float3(midX, math.lerp(minP.y, maxP.y, 0.44f), midZ));
                float3 colB = math.transform(m, new float3(midX, math.lerp(minP.y, maxP.y, 0.56f), midZ));
                float collarW = math.clamp(w * 1.06f, 0.022f * h, 0.085f * h);
                float collarD = math.clamp(d * 1.06f, 0.018f * h, 0.065f * h);
                b.BevelSlab(colA, colB, collarW, collarD, darkTrim, 0.24f);
            }
            else if (!hafted)
            {
                // Scrolls, books, pouches, satchels & shouldered vessels: preserve exact thin/thick aspect ratio for
                // flat items while adding crisp bevelled casing bands for 6-12 m readability.
                float minPlan = math.min(w, d);
                float maxPlan = math.max(w, d);
                bool isFlat = minPlan < 0.55f * maxPlan;
                float bandMin = isFlat ? 0.36f : 0.62f;
                float bandMax = isFlat ? 0.64f : 0.88f;
                float pad = isFlat ? 1.03f : 1.06f;
                float bevel = isFlat ? 0.20f : 0.26f;
                float3 bandA = math.transform(m, new float3(midX, math.lerp(minP.y, maxP.y, bandMin), midZ));
                float3 bandB = math.transform(m, new float3(midX, math.lerp(minP.y, maxP.y, bandMax), midZ));
                b.BevelSlab(bandA, bandB, w * pad, d * pad, trimTone, bevel);
            }


            b.Zone = prevZone;
        }


        // Copies only the vertices a triangle list uses, so body and glow figures do not carry each other's vertices.
        private static void Append(SceneryMeshes.Part into, float4x4 m, List<Vector3> pos, List<Color> col, List<int> tris, float2 tag, float shadeH = 0f, float stow = 1f)
        {
            Contract.Requires(tris.Count % 3 == 0, "whole triangles");
            var remap = new Dictionary<int, int>();
            foreach (int t in tris)
            {
                if (!remap.TryGetValue(t, out int index))
                {
                    index = into.P.Count;
                    Color c = shadeH > 0.01f
                        ? Shade(col[t], math.lerp(0.86f, 1.06f, math.saturate(pos[t].y / shadeH)) * stow)
                        : col[t];
                    into.Add(math.transform(m, (float3)pos[t]), c, tag);
                    remap[t] = index;
                }


                into.T.Add(index);
            }
        }
    }
}