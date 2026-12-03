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
                float height = 0f;
                foreach (Vector3 p in pos) height = math.max(height, p.y);
                height *= kitScale;

                ObjectFamily family = ObjectCatalog.Get(carried[i]).Family;
                // A banner is a pole first: it stands through the hand or is slung like a long tool, never hip-hung.
                bool hafted = family == ObjectFamily.Hafted || carried[i] == ObjectFunction.Banner;
                // Kits face −Z; residents face +Z.
                Quaternion turn = Quaternion.Euler(0f, 180f, 0f);
                float3 at;
                Quaternion rot;
                float scale = kitScale;
                float2 tag;
                if (carried[i] == ObjectFunction.Backpack)
                {
                    // The kit hangs from its haul loop with the bag behind the straps: hook it under the nape.
                    backed = true;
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
                Append(b.Part, m, pos, col, body, tag);
                Append(glow.Part, m, pos, col, lit, tag);
            }

            return held;
        }

        // Copies only the vertices a triangle list uses, so body and glow figures do not carry each other's vertices.
        private static void Append(SceneryMeshes.Part into, float4x4 m, List<Vector3> pos, List<Color> col, List<int> tris, float2 tag)
        {
            Contract.Requires(tris.Count % 3 == 0, "whole triangles");
            var remap = new Dictionary<int, int>();
            foreach (int t in tris)
            {
                if (!remap.TryGetValue(t, out int index))
                {
                    index = into.P.Count;
                    into.Add(math.transform(m, (float3)pos[t]), col[t], tag);
                    remap[t] = index;
                }

                into.T.Add(index);
            }
        }
    }
}
