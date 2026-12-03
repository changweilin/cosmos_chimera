using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Unity.Mathematics;

namespace Cosmimera.WorldGen
{
    /// <summary>Settlement prop spot kind (everyday-objects.md#擺設點); values equal the presentation's ObjectSite.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum PropSite
    {
        /// <summary>Merchant's goods: in front of halls and merchants' houses.</summary>
        Stall = 0,
        /// <summary>Artisan's tools: at artisans' doors.</summary>
        Workshop = 1,
        /// <summary>Household goods: at residents' doors.</summary>
        Home = 2,
        /// <summary>Porters' and leaders' goods: at their doors, facing the street.</summary>
        Street = 3,
    }

    /// <summary>How a prop stands.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    public enum PropStance
    {
        /// <summary>Stands on the ground (containers): blocks and can be destroyed.</summary>
        Floor = 0,
        /// <summary>Leans against the wall (hafted tools): drawn only, blocks nothing.</summary>
        WallLean = 1,
        /// <summary>A stall, workbench or signboard taking a whole corner, front out of the wall: blocks and can be destroyed.</summary>
        Furniture = 2,
        /// <summary>A street lamp beside a settlement road, facing it: blocks and can be destroyed. Building is -1.</summary>
        Post = 3,
        /// <summary>A machine (loom, forge, kiln…) in the yard beside an artisan's side wall, front out of that wall:
        /// blocks and can be destroyed.</summary>
        Machine = 4,
    }

    /// <summary>One settlement prop spot.</summary>
    /// <remarks>Pre: built by PropPlanner. Post: immutable. Side effects: none.</remarks>
    public readonly struct RunProp
    {
        internal RunProp(int settlement, int building, PropSite site, PropStance stance, float3 direction, float3 facing,
            float radiusM, ulong seed)
        {
            Settlement = settlement;
            Building = building;
            Site = site;
            Stance = stance;
            Direction = direction;
            Facing = facing;
            RadiusM = radiusM;
            Seed = seed;
        }

        /// <summary>Index of the settlement in RunLayout.Settlements.</summary>
        /// <remarks>Pre: none. Post: valid layout index. Side effects: none.</remarks>
        public int Settlement { get; }

        /// <summary>Index in RunLayout.Buildings of the building whose wall it stands against; -1 for a Post by a road.</summary>
        /// <remarks>
        /// Pre: none. Post: Stance == Post ⇔ -1; otherwise a valid layout index of a building of Settlement.
        /// Side effects: none. Contract change (GeneratorVersion 2): road lamps belong to no building.
        /// </remarks>
        public int Building { get; }

        /// <summary>What kind of spot it is.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public PropSite Site { get; }

        /// <summary>How it stands.</summary>
        /// <remarks>Pre: none. Post: defined. Side effects: none.</remarks>
        public PropStance Stance { get; }

        /// <summary>Foot centre (unit direction).</summary>
        /// <remarks>Pre: none. Post: unit length. Side effects: none.</remarks>
        public float3 Direction { get; }

        /// <summary>Unit tangent out of the wall it stands against (a Post: toward its road; a Machine: out of the side wall).</summary>
        /// <remarks>Pre: none. Post: unit length, tangent to Direction. Side effects: none.</remarks>
        public float3 Facing { get; }

        /// <summary>Footprint radius (m): every prop but WallLean blocks a body this wide; Floor, Furniture and Machine
        /// objects fit inside it.</summary>
        /// <remarks>Pre: none. Post: &gt; 0. Side effects: none.</remarks>
        public float RadiusM { get; }

        /// <summary>Seed of what stands there and how it looks (presentation).</summary>
        /// <remarks>Pre: none. Post: any value. Side effects: none.</remarks>
        public ulong Seed { get; }
    }

    /// <summary>Settlement props of one run (P1-19e), generated from the layout and its populace.</summary>
    /// <remarks>
    /// REQ: docs/design/everyday-objects.md#擺設點, Q-A17 (規則層佈點＋阻擋＋可破壞).
    /// Pre: built by PropPlanner. Post: immutable. Side effects: none.
    /// </remarks>
    public sealed class RunProps
    {
        /// <summary>Bump when the same inputs would place different props.</summary>
        /// <remarks>Pre: none. Post: constant. Side effects: none.</remarks>
        public const int GeneratorVersion = 4;

        private readonly float _radius;
        private readonly RunProp[] _props;

        // Props are grouped by settlement; [_first[s], _first[s + 1]) are settlement s's.
        private readonly int[] _first;

        internal RunProps(float planetRadius, RunProp[] props)
        {
            _radius = planetRadius;
            _props = props;
            Props = props;
            int settlements = 0;
            foreach (RunProp p in props)
            {
                settlements = math.max(settlements, p.Settlement + 1);
            }

            _first = new int[settlements + 1];
            for (int i = 0; i < props.Length; i++)
            {
                Contract.Requires(i == 0 || props[i - 1].Settlement <= props[i].Settlement, "props grouped by settlement");
                _first[props[i].Settlement + 1] = i + 1;
            }

            for (int s = 1; s <= settlements; s++)
            {
                _first[s] = math.max(_first[s], _first[s - 1]);
            }
        }

        /// <summary>Whether props of this stance stand in the way and can be hit (Q-A17, Q-A29: all but leaning tools).</summary>
        /// <remarks>Pre: none. Post: false only for WallLean. Side effects: none.</remarks>
        public static bool Blocks(PropStance stance) => stance != PropStance.WallLean;

        /// <summary>No props (no kits delivered, or a run without settlements).</summary>
        /// <remarks>Pre: none. Post: Props empty. Side effects: allocates.</remarks>
        public static RunProps Empty(float planetRadius) => new RunProps(planetRadius, Array.Empty<RunProp>());

        /// <summary>Every prop, grouped by settlement in layout order, then by building.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<RunProp> Props { get; }

        /// <summary>Whether a body of radius <paramref name="clearanceM"/> overlaps a blocking prop's footprint (any stance but
        /// WallLean) in <paramref name="settlement"/>.</summary>
        /// <remarks>
        /// Static footprints for residents (destroyed props keep blocking them, as destroyed buildings do); creatures
        /// and hits go through the destructible index, which knows what is destroyed.
        /// Pre: settlement ≥ 0; direction finite and non-zero; clearanceM finite and ≥ 0.
        /// Post: deterministic; false for a settlement without props. Side effects: none.
        /// </remarks>
        public bool IsBlocked(int settlement, float3 direction, float clearanceM)
        {
            Contract.Requires(settlement >= 0, "settlement must be >= 0");
            Contract.Requires(math.all(math.isfinite(direction)) && math.lengthsq(direction) > 0f,
                "direction must be finite and non-zero");
            Contract.Requires(math.isfinite(clearanceM) && clearanceM >= 0f, "clearanceM must be finite and >= 0");
            if (settlement + 1 >= _first.Length)
            {
                return false;
            }

            float3 d = math.normalize(direction);
            for (int i = _first[settlement]; i < _first[settlement + 1]; i++)
            {
                RunProp p = _props[i];
                if (Blocks(p.Stance) && math.distance(d, p.Direction) * _radius <= p.RadiusM + clearanceM)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
