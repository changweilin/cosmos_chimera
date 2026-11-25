using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>What a destructible dungeon prop at a wall foot is.</summary>
    /// <remarks>Pre: none. Post: stable values. Side effects: none.</remarks>
    internal enum DungeonPropKind
    {
        /// <summary>An everyday object from the dungeon stock (everyday-objects.md), dressed in its wall's era.</summary>
        Object = 0,

        /// <summary>A heap of fallen blocks under a damaged wall face.</summary>
        Rubble = 1,
    }

    /// <summary>One destructible prop standing at a dungeon wall foot, in the geometry's flat local frame.</summary>
    /// <remarks>Pre: built by <see cref="DungeonDressing.PlanProps"/>. Post: immutable. Side effects: none.</remarks>
    internal readonly struct DungeonProp
    {
        public DungeonProp(DungeonPropKind kind, float2 local, float2 facing, float yaw, float scale, ObjectLookSpec look,
            float radiusM, float heightM, int volumeL, string substance)
        {
            Kind = kind;
            Local = local;
            Facing = facing;
            Yaw = yaw;
            Scale = scale;
            Look = look;
            RadiusM = radiusM;
            HeightM = heightM;
            VolumeL = volumeL;
            Substance = substance;
        }

        /// <summary>What it is.</summary>
        public DungeonPropKind Kind { get; }

        /// <summary>Foot centre in RoomDungeonGeometry's local plane (x east, y north, metres).</summary>
        public float2 Local { get; }

        /// <summary>Unit direction out of the wall it stands against (local plane).</summary>
        public float2 Facing { get; }

        /// <summary>Turn about the local up, radians, from facing out of the wall.</summary>
        public float Yaw { get; }

        /// <summary>Uniform scale on the drawn mesh (rubble: on its scale-1 heap; object: fits the kit object in its footprint).</summary>
        public float Scale { get; }

        /// <summary>The object's look; null for rubble.</summary>
        public ObjectLookSpec Look { get; }

        /// <summary>Rule-layer hit/block radius (m).</summary>
        public float RadiusM { get; }

        /// <summary>Drawn height (m).</summary>
        public float HeightM { get; }

        /// <summary>Breakable volume (L).</summary>
        public int VolumeL { get; }

        /// <summary>env-materials substance id (destructibles.md#物質).</summary>
        public string Substance { get; }

        /// <summary>UI copy key (target HUD line, Data/Copy/strings.json).</summary>
        public string NameKey => Kind == DungeonPropKind.Rubble ? RubbleNameKey : SettlementProps.NameKeyOf(Look.Function);

        /// <summary>UI copy key of rubble.</summary>
        public const string RubbleNameKey = "ui.object.dungeon_rubble";

        /// <summary>Rule-layer body of rubble at scale 1: hit/block radius, height, volume, substance.</summary>
        /// <remarks>Pre: none. Post: all positive; substance an env-materials id. Side effects: none.</remarks>
        public static (float radiusM, float heightM, int volumeL, string substance) RubbleBody => (0.75f, 0.5f, 400, "stone");
    }

    // REQ: planet-world.md#地城文化 (牆腳物件可破壞), everyday-objects.md#地城擺設 (Q-A19) — the wall-foot props are
    // rule-layer destructibles; the face-mounted props stay part of the wall mesh. Shares 暫定.
    internal static partial class DungeonDressing
    {
        // Share of era-prop faces that also stand something at the wall foot.
        private const float FootPropShare = 0.6f;

        // Barrels come in pairs often enough that a lone one reads as chosen, not as a rule.
        private const float PairShare = 0.5f;

        /// <summary>Footprint radius of a wall-foot object; the kit object is shrunk (never grown) to fit inside it.</summary>
        public const float ObjectRadiusM = PropPlanner.FloorRadiusM;

        /// <summary>The destructible wall-foot props of one dungeon: stock objects in each face's era, and rubble where it is damaged.</summary>
        /// <remarks>
        /// REQ: planet-world.md#地城文化, everyday-objects.md#地城擺設.
        /// Pre: geometry and terrainId non-null; kit may be null (then no objects, only rubble).
        /// Post: same arguments → same list on every client (each module face draws from its own stream, keyed like the
        ///       wall decor, so a face's era and damage match what its wall shows); every prop stands clear of the wall
        ///       panels (RadiusM ≥ its distance budget from the wall line it faces); objects are floor-standing dungeon
        ///       stock delivered in every era, their look's source era the face's era. Side effects: allocates.
        /// </remarks>
        public static List<DungeonProp> PlanProps(RoomDungeonGeometry geometry, string terrainId, in DungeonCulture culture,
            ObjectKitTable kit)
        {
            Contract.Requires(geometry != null && terrainId != null, "geometry and terrainId required");
            Style style = StyleFor(terrainId);
            List<ObjectFunction> stock = kit != null
                ? SettlementProps.Pool(ObjectSite.Dungeon, ObjectFamily.Vessel, kit)
                : new List<ObjectFunction>();
            var props = new List<DungeonProp>();
            // Same module walk as WallPiece and Ring, so the hash of each face is the one its decor drew from.
            foreach (WallRun run in geometry.WallRuns)
            {
                float len = math.distance(run.From, run.To);
                float2 u2 = (run.To - run.From) / len;
                var ex = new float3(u2.x, 0f, u2.y);
                var ez = new float3(-u2.y, 0f, u2.x);
                float2 mid2 = 0.5f * (run.From + run.To);
                var mid = new float3(mid2.x, 0f, mid2.y);
                int modules = math.max(1, (int)math.round(len / ModuleM(style)));
                float step = len / modules;
                for (int m = 0; m < modules; m++)
                {
                    float3 c = mid + ex * (-0.5f * len + (m + 0.5f) * step);
                    uint hash = Hash(c);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        FootProps(geometry, style, culture, stock, kit,
                            new Face(c, ex, new float3(0f, 1f, 0f), ez * side, step, FaceOut(style)), hash + (uint)(side + 1), props);
                    }
                }
            }

            float r = geometry.ArenaRadiusM;
            float2 centre = geometry.ArenaCenterLocal;
            float2 gate = centre + geometry.ArenaGateAxis * r;
            float gap = RoomDungeonGeometry.ArenaGateOuterM + 0.6f;
            int n = math.max(12, (int)math.ceil(2f * math.PI * r / RingStepM));
            for (int i = 0; i < n; i += 2)
            {
                float a0 = i * 2f * math.PI / n, a1 = (i + 1) * 2f * math.PI / n;
                float2 d0 = new float2(math.cos(a0), math.sin(a0)), d1 = new float2(math.cos(a1), math.sin(a1));
                float2 m = centre + math.normalize(d0 + d1) * r;
                if (math.distance(m, gate) < gap)
                {
                    continue;
                }

                float2 t2 = math.normalize(d1 - d0);
                float2 o2 = math.normalize(d0 + d1);
                var mid = new float3(m.x, 0f, m.y);
                FootProps(geometry, style, culture, stock, kit, new Face(mid, new float3(t2.x, 0f, t2.y), new float3(0f, 1f, 0f),
                    -new float3(o2.x, 0f, o2.y), math.distance(d0, d1) * r, FaceOut(style)), Hash(mid), props);
            }

            return props;
        }

        private static void FootProps(RoomDungeonGeometry g, Style style, in DungeonCulture k, List<ObjectFunction> stock,
            ObjectKitTable kit, in Face f, uint hash, List<DungeonProp> into)
        {
            FaceStream(k, hash, out FaceRoll roll);
            var rng = new Pcg32(k.Seed ^ (hash * 0xC2B2AE3D27D4EB4Ful), 0x464F4F54ul);
            float footRoll = rng.NextFloat();
            float a = Along(ref rng, f, 0.5f);
            float side = rng.NextFloat() < 0.5f ? -1f : 1f;
            if (roll.EraProp && footRoll < FootPropShare && stock.Count > 0)
            {
                // Q-A19: the face's era dresses whatever the stock holds; a function with no native form in that era is
                // built from another era's form in this era's craft, pattern and emblem (ObjectLooks' anachronisms).
                ObjectFunction fn = stock[rng.NextInt(0, stock.Count)];
                bool accent = roll.Era == k.AccentEra;
                ArchRegion region = accent ? k.AccentRegion : k.Region;
                var mix = new ArchMix(accent ? k.Region : k.AccentRegion, accent ? k.Era : k.AccentEra, 0f, k.Age, k.Damage);
                PlaceObject(g, fn, region, roll.Era, mix, kit, a, ref rng, k.Seed ^ hash, f, into);
                if (fn == ObjectFunction.Barrel && rng.NextFloat() < PairShare)
                {
                    PlaceObject(g, fn, region, roll.Era, mix, kit, a + side * 0.9f, ref rng, k.Seed ^ hash ^ 0x5041495200000000ul,
                        f, into);
                }
            }

            if (roll.Damaged)
            {
                PlaceRubble(g, math.clamp(a - side * 1.7f, -0.45f * f.Len, 0.45f * f.Len), ref rng, f, into);
            }
        }

        private static void PlaceObject(RoomDungeonGeometry g, ObjectFunction fn, ArchRegion region, ArchEra era, in ArchMix mix,
            ObjectKitTable kit, float along, ref Pcg32 rng, ulong lookSeed, in Face f, List<DungeonProp> into)
        {
            float yaw = Range(ref rng, -0.45f, 0.45f);
            if (!TryFoot(g, along, ObjectRadiusM, f, out float2 at))
            {
                return;
            }

            ObjectLookSpec look = ObjectLooks.Sample(fn, region, era, mix, lookSeed);
            SettlementProps.Fit(look, kit, ObjectRadiusM, true, out float scale, out float _, out float height, out int volume);
            into.Add(new DungeonProp(DungeonPropKind.Object, at, math.normalize(new float2(f.Ez.x, f.Ez.z)), yaw, scale, look,
                ObjectRadiusM, height, volume, SettlementProps.SubstanceOf(fn, look.Parts.Era)));
        }

        private static void PlaceRubble(RoomDungeonGeometry g, float along, ref Pcg32 rng, in Face f, List<DungeonProp> into)
        {
            float scale = Range(ref rng, 0.85f, 1.15f);
            float yaw = Range(ref rng, -0.45f, 0.45f);
            (float radius, float height, int volume, string substance) = DungeonProp.RubbleBody;
            if (!TryFoot(g, along, radius * scale, f, out float2 at))
            {
                return;
            }

            into.Add(new DungeonProp(DungeonPropKind.Rubble, at, math.normalize(new float2(f.Ez.x, f.Ez.z)), yaw, scale, null,
                radius * scale, height * scale, math.max(1, (int)math.round(volume * scale * scale * scale)), substance));
        }

        // Its body clear of the panel face, plus a hand's width so the collider never starts inside the wall.
        private static bool TryFoot(RoomDungeonGeometry g, float along, float radius, in Face f, out float2 at)
        {
            float3 foot = f.Foot(along, radius + 0.15f);
            at = new float2(foot.x, foot.z);
            return Fits(g, at, radius);
        }

        /// <summary>Clearance every prop keeps from any wall line (panel half width plus a margin, plus its own radius).</summary>
        public const float PropWallMarginM = PanelFootHalfM + 0.1f;

        // Inside a room (the outer faces of an indoor grid look onto nothing) and clear of every wall: near a corner the
        // perpendicular wall, a pillar or a door jamb would otherwise swallow it.
        private static bool Fits(RoomDungeonGeometry g, float2 at, float radius)
        {
            if (g.RoomAt(g.LocalToDirection(at)) < 0)
            {
                return false;
            }

            float need = PropWallMarginM + radius;
            foreach (WallRun run in g.WallRuns)
            {
                if (SegmentDistance(at, run.From, run.To) < need)
                {
                    return false;
                }
            }

            return math.abs(math.distance(at, g.ArenaCenterLocal) - g.ArenaRadiusM) >= need;
        }

        private static float SegmentDistance(float2 p, float2 a, float2 b)
        {
            float2 ab = b - a;
            float t = math.saturate(math.dot(p - a, ab) / math.max(math.lengthsq(ab), 1e-6f));
            return math.distance(p, a + ab * t);
        }

        /// <summary>Draws one planned prop: a root on the floor facing out of its wall, the mesh, and a box collider on its body.</summary>
        /// <remarks>
        /// Pre: prop from PlanProps on geometry with this kit; config valid; floorAltitude non-null; rubbleMesh from
        ///      BuildRubble with dressingMaterials; objectMaterials from ObjectMeshes.CreateMaterials (null skips object meshes).
        /// Post: a root at the prop's foot, +Y the local up, its front out of the wall turned by Yaw; one BoxCollider as tall
        ///       as HeightM and as wide as the rule-layer body; an object's mesh is added to owned.
        /// Side effects: creates GameObjects and possibly a Mesh.
        /// </remarks>
        public static GameObject BuildPropView(in DungeonProp p, RoomDungeonGeometry geometry, in Cosmimera.Planet.PlanetConfig config,
            System.Func<float3, float> floorAltitude, Transform parent, Mesh rubbleMesh, Material[] dressingMaterials,
            ObjectKitTable kit, Material[] objectMaterials, List<Object> owned)
        {
            float3 up = geometry.LocalToDirection(p.Local);
            float3 ahead = geometry.LocalToDirection(p.Local + p.Facing) - up;
            float3 facing = math.normalizesafe(ahead - up * math.dot(ahead, up), Cosmimera.Planet.PlanetFrame.FromUp(up).North);
            Quaternion turn = Quaternion.AngleAxis(math.degrees(p.Yaw), (Vector3)up);
            var go = new GameObject(p.Kind == DungeonPropKind.Rubble ? "DungeonProp_Rubble" : "DungeonProp_" + p.Look.Function);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation((Vector3)config.ToWorld(up, floorAltitude(up)),
                turn * Quaternion.LookRotation((Vector3)facing, (Vector3)up));
            Mesh mesh = null;
            Material[] mats = dressingMaterials;
            Quaternion local = Quaternion.identity;
            if (p.Kind == DungeonPropKind.Rubble)
            {
                mesh = rubbleMesh;
            }
            else if (objectMaterials != null && ObjectMeshes.TryBuild(p.Look, kit, out mesh))
            {
                owned.Add(mesh);
                mats = objectMaterials;
                // Kits face −Z; the dungeon frame's +Z is out of the wall.
                local = Quaternion.Euler(0f, 180f, 0f);
            }

            if (mesh != null)
            {
                var body = new GameObject("Mesh");
                body.transform.SetParent(go.transform, false);
                body.transform.SetLocalPositionAndRotation(Vector3.zero, local);
                body.transform.localScale = Vector3.one * p.Scale;
                body.AddComponent<MeshFilter>().sharedMesh = mesh;
                body.AddComponent<MeshRenderer>().sharedMaterials = mats;
            }

            // The character is stopped by this box; creatures by the same body in WorldObjects.IsBlockedByDungeonProps.
            // Sized from the body, not mesh.bounds (SceneryMeshes pads those for wind sway).
            var box = go.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 0.5f * p.HeightM, 0f);
            box.size = new Vector3(1.6f * p.RadiusM, p.HeightM, 1.6f * p.RadiusM);
            return go;
        }

        /// <summary>Mesh of the rubble heap at scale 1 in its own frame (y up, +z out of the wall, origin on the floor).</summary>
        /// <remarks>
        /// Pre: none. Post: SubCount sub-meshes (body / trim / glow), bounds within RubbleBody's radius and height (±25 %).
        /// Side effects: allocates a Mesh (the caller owns it).
        /// </remarks>
        public static Mesh BuildRubble()
        {
            var s = new Sculptor("DungeonProp_Rubble", l => l);
            float3 x = new float3(1f, 0f, 0f), y = new float3(0f, 1f, 0f), z = new float3(0f, 0f, 1f);
            for (int k = 0; k < 4; k++)
            {
                float t = k * 1.9f;
                float size = 0.38f - 0.05f * k;
                Lump(s, new float3(math.cos(t) * 0.35f, 0f, math.sin(t) * 0.3f), x, y, z, size, (uint)(k * 2654435761u));
            }

            return s.Finish()[0];
        }
    }
}
