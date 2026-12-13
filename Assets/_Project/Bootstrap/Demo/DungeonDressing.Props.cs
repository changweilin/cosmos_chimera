using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Core.Random;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;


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


        /// <summary>A breakable treasure chest in a <see cref="DungeonRoomRole.Treasure"/> room (P3-07, Q-W3).</summary>
        TreasureChest = 2,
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
        public string NameKey => Kind == DungeonPropKind.Rubble ? RubbleNameKey
            : Kind == DungeonPropKind.TreasureChest ? TreasureChestNameKey
            : SettlementProps.NameKeyOf(Look.Function);


        /// <summary>UI copy key of rubble.</summary>
        public const string RubbleNameKey = "ui.object.dungeon_rubble";


        /// <summary>UI copy key of a dungeon treasure chest (P3-07, Q-W3).</summary>
        public const string TreasureChestNameKey = "ui.object.treasure_chest";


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


        // Low 1-level beveled sculptural floor plinth height under wall-foot crates/barrels/braziers (< 0.45 m shadow cutoff).
        private const float PropPlinthHeightM = 0.045f;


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
            float gap = geometry.ArenaGateOuterRadiusM + 0.6f;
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


        /// <summary>Plans one breakable treasure chest at the centre of every <see cref="DungeonRoomRole.Treasure"/> room (P3-07, Q-W3).</summary>
        /// <remarks>
        /// Pre: geometry non-null.
        /// Post: one TreasureChest prop per Treasure room, facing north, radius 0.9 m, height 0.9 m, wood substance, 800 L.
        /// Side effects: allocates the returned list.
        /// </remarks>
        public static List<DungeonProp> PlanTreasureChests(RoomDungeonGeometry geometry)
        {
            Contract.Requires(geometry != null, "geometry must not be null");
            var chests = new List<DungeonProp>();
            RoomDungeon dungeon = geometry.Dungeon;
            for (int r = 0; r < dungeon.Rooms.Count; r++)
            {
                if (dungeon.Rooms[r].Role != DungeonRoomRole.Treasure)
                {
                    continue;
                }

                float2 center = geometry.RoomCenterLocal(r);
                chests.Add(new DungeonProp(DungeonPropKind.TreasureChest, center, new float2(0f, 1f), 0f, 1f, null,
                    0.9f, 0.9f, 800, "wood"));
            }

            return chests;
        }


        /// <summary>Draws one planned prop: a root on the floor facing out of its wall, the mesh, and a box collider on its body.</summary>
        /// <remarks>
        /// Pre: prop from PlanProps or PlanTreasureChests on geometry with this kit; config valid; floorAltitude non-null;
        ///      rubbleMesh from BuildRubble with dressingMaterials; objectMaterials from ObjectMeshes.CreateMaterials (null skips object meshes).
        /// Post: a root at the prop's foot, +Y the local up, its front out of the wall turned by Yaw; one BoxCollider as tall
        ///       as HeightM and as wide as the rule-layer body; an object's mesh is added to owned.
        /// Side effects: creates GameObjects and possibly a Mesh.
        /// </remarks>
        public static GameObject BuildPropView(in DungeonProp p, RoomDungeonGeometry geometry, in Cosmimera.Planet.PlanetConfig config,
            System.Func<float3, float> floorAltitude, Transform parent, Mesh rubbleMesh, Material[] dressingMaterials,
            ObjectKitTable kit, Material[] objectMaterials, List<Object> owned, Mesh chestMesh = null)
        {
            float3 up = geometry.LocalToDirection(p.Local);
            float3 ahead = geometry.LocalToDirection(p.Local + p.Facing) - up;
            float3 facing = math.normalizesafe(ahead - up * math.dot(ahead, up), Cosmimera.Planet.PlanetFrame.FromUp(up).North);
            Quaternion turn = Quaternion.AngleAxis(math.degrees(p.Yaw), (Vector3)up);
            string goName = p.Kind == DungeonPropKind.Rubble ? "DungeonProp_Rubble"
                : p.Kind == DungeonPropKind.TreasureChest ? "DungeonProp_TreasureChest"
                : "DungeonProp_" + p.Look.Function;
            var go = new GameObject(goName);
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
            else if (p.Kind == DungeonPropKind.TreasureChest)
            {
                mesh = chestMesh;
            }
            else if (objectMaterials != null && ObjectMeshes.TryBuild(p.Look, kit, out mesh))
            {
                if (Application.isPlaying)
                {
                    mesh.UploadMeshData(true);
                }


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
                MeshRenderer propRenderer = body.AddComponent<MeshRenderer>();
                propRenderer.sharedMaterials = mats;
                propRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                propRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                // Low floor rubble and tiny wall-foot vessels sit inside wall shadow volumes.
                if (p.HeightM < 0.45f)
                {
                    propRenderer.shadowCastingMode = ShadowCastingMode.Off;
                }


                // PA-22: 1-level beveled sculptural floor plinth under crates/barrels/braziers, aligned with FacetCos=0.65f.
                if (p.Kind == DungeonPropKind.Object && dressingMaterials != null)
                {
                    Mesh plinthMesh = BuildPropPlinth(p.Look.Function == ObjectFunction.Barrel, p.RadiusM);
                    owned?.Add(plinthMesh);
                    var plinth = new GameObject("Base");
                    plinth.transform.SetParent(go.transform, false);
                    plinth.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                    plinth.AddComponent<MeshFilter>().sharedMesh = plinthMesh;
                    MeshRenderer plinthRenderer = plinth.AddComponent<MeshRenderer>();
                    plinthRenderer.sharedMaterials = dressingMaterials;
                    plinthRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                    plinthRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                    plinthRenderer.shadowCastingMode = ShadowCastingMode.Off;
                }
            }


            // The character is stopped by this box; creatures by the same body in WorldObjects.IsBlockedByDungeonProps.
            // Sized from the body, not mesh.bounds (SceneryMeshes pads those for wind sway).
            var box = go.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 0.5f * p.HeightM, 0f);
            box.size = new Vector3(1.6f * p.RadiusM, p.HeightM, 1.6f * p.RadiusM);
            return go;
        }


        // PA-22: 1-level beveled sculptural floor base for wall-foot crates, barrels and braziers (FacetCos=0.65f via Sculptor).
        private static Mesh BuildPropPlinth(bool round, float radiusM)
        {
            var s = new Sculptor(round ? "DungeonProp_RoundPlinth" : "DungeonProp_SquarePlinth", l => l);
            float3 x = new float3(1f, 0f, 0f), y = new float3(0f, 1f, 0f), z = new float3(0f, 0f, 1f);
            float baseH = PropPlinthHeightM * 0.56f;
            float bevelH = PropPlinthHeightM - baseH;
            Color rimBase = Dim(Rgb(0.86f, 0.84f, 0.80f), 0.84f);
            Color rimHi = Rgb(0.96f, 0.93f, 0.87f);
            if (round)
            {
                // 8-sided drum stays smooth under FacetCos=0.65f while the 1-level beveled collar catches warm rim highlights.
                float rOuter = radiusM * 0.92f;
                float rInner = radiusM * 0.78f;
                s.Prism(TrimSub, float3.zero, y, rOuter, rOuter, baseH, 8, rimBase, x);
                s.Prism(TrimSub, new float3(0f, baseH, 0f), y, rOuter, rInner, bevelH, 8, rimHi, x);
                s.Prism(BodySub, new float3(0f, PropPlinthHeightM - 0.004f, 0f), y, rInner * 0.92f, rInner * 0.92f, 0.008f,
                    8, Dim(Rgb(0.78f, 0.76f, 0.74f), 0.78f), x);
            }
            else
            {
                // 90-degree crisp square skid/pedestal corners under FacetCos=0.65f with a 1-level chamfered top lip.
                float half = radiusM * 0.82f;
                s.Box(TrimSub, new float3(0f, 0.5f * baseH, 0f), x, y, z, new float3(half, 0.5f * baseH, half), 1f, 1f, rimBase);
                s.Box(TrimSub, new float3(0f, baseH + 0.5f * bevelH, 0f), x, y, z, new float3(half, 0.5f * bevelH, half),
                    0.84f, 0.84f, rimHi);
                s.Box(BodySub, new float3(0f, PropPlinthHeightM, 0f), x, y, z, new float3(half * 0.74f, 0.004f, half * 0.74f),
                    1f, 1f, Dim(Rgb(0.78f, 0.76f, 0.74f), 0.78f));
            }


            Mesh mesh = s.Finish()[0];
            if (Application.isPlaying)
            {
                mesh.UploadMeshData(true);
            }


            return mesh;
        }


        // PA-22: 1-level beveled miniature stone block aligned with FacetCos=0.65f for crisp faceted bevel highlights.
        private static void BevelRubbleBlock(Sculptor s, int sub, float3 at, float3 x, float3 y, float3 z, float3 half,
            float yaw, Color baseCol, Color capCol)
        {
            float c = math.cos(yaw);
            float sn = math.sin(yaw);
            float3 rx = x * c + z * sn;
            float3 rz = -x * sn + z * c;
            float bodyH = half.y * 1.36f;
            float capH = half.y * 0.64f;
            s.Box(sub, at + y * (0.5f * bodyH), rx, y, rz, new float3(half.x, 0.5f * bodyH, half.z), 0.94f, 0.94f, baseCol);
            s.Box(sub, at + y * (bodyH + 0.5f * capH), rx, y, rz, new float3(half.x * 0.94f, 0.5f * capH, half.z * 0.94f),
                0.66f, 0.66f, capCol);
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
            Color stone = Rgb(0.86f, 0.85f, 0.83f);
            Color trimStone = Rgb(0.94f, 0.91f, 0.86f);


            // PA-22: 4 primary 1-level beveled ashlar boulders (bounds strictly within radius <= 0.74 m, height <= 0.50 m).
            for (int k = 0; k < 4; k++)
            {
                float t = k * 1.9f;
                float size = 0.34f - 0.04f * k;
                float3 pos = new float3(math.cos(t) * 0.30f, 0f, math.sin(t) * 0.26f);
                float3 half = new float3(size * 0.95f, size * 0.72f, size * 0.76f);
                float tone = 0.84f + (k % 3) * 0.06f;
                BevelRubbleBlock(s, BodySub, pos, x, y, z, half, t * 0.65f + 0.35f, Dim(stone, tone * 0.86f),
                    Rgb(math.min(1f, stone.r * tone * 1.06f), math.min(1f, stone.g * tone * 1.04f), math.min(1f, stone.b * tone)));
            }


            // 2 chipped 1-level beveled trim cornice fragments for two-tone Clash Royale sculptural readability.
            BevelRubbleBlock(s, TrimSub, new float3(-0.08f, 0.16f, 0.06f), x, y, z, new float3(0.24f, 0.14f, 0.16f), 0.48f,
                Dim(trimStone, 0.86f), Rgb(0.98f, 0.95f, 0.89f));
            BevelRubbleBlock(s, TrimSub, new float3(0.22f, 0.08f, -0.18f), x, y, z, new float3(0.18f, 0.10f, 0.14f), -0.72f,
                Dim(trimStone, 0.82f), trimStone);


            // 3 low faceted perimeter gravel chips grounding the heap cleanly into the floor.
            for (int k = 0; k < 3; k++)
            {
                float a = 0.7f + k * 2.15f;
                float3 chipPos = new float3(math.cos(a) * 0.52f, 0f, math.sin(a) * 0.46f);
                float chipR = 0.10f + (k == 1 ? 0.03f : 0f);
                s.Box(k == 1 ? TrimSub : BodySub, chipPos + y * (chipR * 0.42f), x, y, z,
                    new float3(chipR, chipR * 0.42f, chipR * 0.82f), 0.62f, 0.62f, k == 1 ? trimStone : Dim(stone, 0.88f));
            }


            Mesh mesh = s.Finish()[0];
            if (Application.isPlaying)
            {
                mesh.UploadMeshData(true);
            }


            return mesh;
        }


        /// <summary>Mesh of a stylized beveled treasure chest at scale 1 (y up, origin on the floor, P3-07).</summary>
        /// <remarks>
        /// Pre: none. Post: SubCount sub-meshes (body / trim / glow) sized for a 0.9 m chest footprint.
        /// Side effects: allocates a Mesh (the caller owns it).
        /// </remarks>
        public static Mesh BuildTreasureChest()
        {
            var s = new Sculptor("DungeonProp_TreasureChest", l => l);
            float3 x = new float3(1f, 0f, 0f), y = new float3(0f, 1f, 0f), z = new float3(0f, 0f, 1f);
            Color wood = Rgb(0.56f, 0.34f, 0.16f);
            Color woodLid = Rgb(0.64f, 0.40f, 0.19f);
            Color gold = Rgb(0.98f, 0.80f, 0.24f);
            Color glow = Rgb(1.00f, 0.92f, 0.45f);

            // Lower chest box + beveled domed lid.
            s.Box(BodySub, new float3(0f, 0.28f, 0f), x, y, z, new float3(0.62f, 0.28f, 0.42f), 0.96f, 0.96f, wood);
            s.Box(BodySub, new float3(0f, 0.68f, 0f), x, y, z, new float3(0.64f, 0.14f, 0.44f), 0.82f, 0.82f, woodLid);
            // Gold trim bands and corner reinforcement.
            s.Box(TrimSub, new float3(0f, 0.54f, 0f), x, y, z, new float3(0.66f, 0.04f, 0.46f), 1f, 1f, gold);
            s.Box(TrimSub, new float3(-0.36f, 0.46f, 0f), x, y, z, new float3(0.06f, 0.40f, 0.47f), 0.94f, 0.94f, gold);
            s.Box(TrimSub, new float3(0.36f, 0.46f, 0f), x, y, z, new float3(0.06f, 0.40f, 0.47f), 0.94f, 0.94f, gold);
            // Glowing lock clasp on front (+z).
            s.Box(GlowSub, new float3(0f, 0.54f, 0.47f), x, y, z, new float3(0.10f, 0.12f, 0.04f), 0.88f, 0.88f, glow);

            Mesh mesh = s.Finish()[0];
            if (Application.isPlaying)
            {
                mesh.UploadMeshData(true);
            }

            return mesh;
        }
    }
}