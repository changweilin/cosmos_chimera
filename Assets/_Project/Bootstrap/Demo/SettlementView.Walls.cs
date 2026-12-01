using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    // REQ: docs/design/settlement-structures.md#城牆 — walls block the character segment by segment and break the same
    // way. One mesh per walled settlement keeps a city's hundred segments to one draw; a broken segment's vertices are
    // folded onto their centre, so the rest of the ring stays as built.
    public sealed partial class SettlementView
    {
        private sealed class WallRing
        {
            public Mesh Mesh;
            public Vector3[] Vertices;
            public int First;
            public int[][] BySegment;
        }

        private readonly List<GameObject> _wallSegments = new List<GameObject>();
        private readonly List<WallRing> _wallRings = new List<WallRing>();
        private int[] _wallRingOf = Array.Empty<int>();

        /// <summary>One collider root per RunLayout.Walls entry, in that order (null once broken).</summary>
        /// <remarks>Pre: none. Post: Count == layout.Walls.Count after Configure. Side effects: none.</remarks>
        public IReadOnlyList<GameObject> WallSegments => _wallSegments;

        private void BuildWalls(RunLayout layout)
        {
            IReadOnlyList<RunWall> walls = layout.Walls;
            _wallRingOf = new int[walls.Count];
            var gates = new List<RunGate>();
            for (int first = 0; first < walls.Count;)
            {
                int s = walls[first].Settlement;
                int end = first;
                while (end < walls.Count && walls[end].Settlement == s) end++;

                gates.Clear();
                foreach (RunGate gate in layout.Gates)
                {
                    if (gate.Settlement == s) gates.Add(gate);
                }

                RunSettlement settlement = layout.Settlements[s];
                ArchPlanetStyle settlementStyle = _settlementStyles[s];
                ArchEra era = ArchitectureMeshes.SettlementEra(settlementStyle, settlement.Kind);
                float3 origin = _config.ToWorld(settlement.Center, _groundAltitude(settlement.Center));
                Mesh mesh = ArchitectureMeshes.BuildWalls(_config, walls, first, end, gates, _groundAltitude, origin, settlementStyle.Era);
                _meshes.Add(mesh);
                var ring = new WallRing { Mesh = mesh, First = first, BySegment = SegmentVertices(mesh, end - first) };
                ring.Vertices = mesh.vertices;
                // UV1 only carried the segment tags; the scenery shader would read it as wind and sway the stones.
                mesh.SetUVs(1, Array.Empty<Vector2>());
                mesh.MarkDynamic();
                int ringIndex = _wallRings.Count;
                _wallRings.Add(ring);

                var root = new GameObject("Walls_" + s + "_" + walls[first].Kind);
                root.transform.SetParent(transform, false);
                root.transform.position = (Vector3)origin;
                root.AddComponent<MeshFilter>().sharedMesh = mesh;
                Material[] materials = WallMaterialsFor(walls[first].Kind, era, s);
                root.AddComponent<MeshRenderer>().sharedMaterials = materials;
                for (int i = first; i < end; i++)
                {
                    _wallRingOf[i] = ringIndex;
                    _wallSegments.Add(SegmentCollider(root.transform, walls[i], i, materials[ArchitectureMeshes.WallSubMesh]));
                }

                first = end;
            }
        }

        private static int[][] SegmentVertices(Mesh mesh, int segments)
        {
            var tags = new List<Vector2>();
            mesh.GetUVs(1, tags);
            var lists = new List<int>[segments];
            for (int k = 0; k < segments; k++) lists[k] = new List<int>();
            for (int v = 0; v < tags.Count; v++)
            {
                int k = (int)math.round(tags[v].x) - 1;
                if (k >= 0 && k < segments) lists[k].Add(v);
            }

            var result = new int[segments][];
            for (int k = 0; k < segments; k++) result[k] = lists[k].ToArray();
            return result;
        }

        private GameObject SegmentCollider(Transform parent, in RunWall w, int index, Material debris)
        {
            float3 mid = math.normalize(w.A + w.B);
            float3 along = math.normalize(w.B - w.A);
            float length = math.distance(w.A, w.B) * _config.Radius;
            float3 foot = _config.ToWorld(mid, _groundAltitude(mid));
            var go = new GameObject("Wall_" + index);
            go.transform.SetParent(parent, true);
            go.transform.SetPositionAndRotation((Vector3)foot, Quaternion.LookRotation((Vector3)along, (Vector3)mid));
            // The rule layer's body: the segment's own length, thickness and height, from just below the ground.
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(w.ThicknessM, w.HeightM + WallFootM, length);
            box.center = new Vector3(0f, 0.5f * (w.HeightM - WallFootM), 0f);
            // Never drawn: only names the colour the debris takes when the segment shatters (ObjectPhysics.Shatter).
            var tint = go.AddComponent<MeshRenderer>();
            tint.sharedMaterial = debris;
            tint.enabled = false;
            return go;
        }

        private const float WallFootM = 0.3f;

        /// <summary>Folds wall segment <paramref name="index"/> away (it was broken) and drops its collider root.</summary>
        /// <remarks>
        /// Pre: Configure ran; 0 &lt;= index &lt; WallSegments.Count. Post: the segment draws nothing; WallSegments[index]
        ///      is null; the rest of its ring is unchanged. Idempotent. Side effects: re-uploads one ring's vertices;
        ///      destroys the collider root if still present.
        /// </remarks>
        public void RemoveWall(int index)
        {
            Contract.Requires(index >= 0 && index < _wallSegments.Count, "index out of range");
            if (_wallSegments[index] != null)
            {
                Destroy(_wallSegments[index]);
                _wallSegments[index] = null;
            }

            WallRing ring = _wallRings[_wallRingOf[index]];
            int[] verts = ring.BySegment[index - ring.First];
            if (verts.Length == 0) return;
            Vector3 centre = Vector3.zero;
            foreach (int v in verts) centre += ring.Vertices[v];
            centre /= verts.Length;
            foreach (int v in verts) ring.Vertices[v] = centre;
            ring.Mesh.SetVertices(ring.Vertices);
        }

        private Material[] WallMaterialsFor(WallKind kind, ArchEra era, int settlement)
        {
            ArchPlanetStyle settlementStyle = _settlementStyles[settlement];
            ArchPalette p = ArchitectureMeshes.PaletteFor(settlementStyle.Tradition, era, BuildingKind.Tower, _mixes[settlement]);
            (Color body, Color cap, Color trim, Color glow) = ArchitectureMeshes.WallColors(kind, p);
            var set = new Material[ArchitectureMeshes.SubMeshCount];
            if (_sceneryShader != null)
            {
                set[ArchitectureMeshes.WallSubMesh] =
                    Own(PlanetLook.SceneryMaterial(_sceneryShader, body, p.Weathering, p.WeatheringStrength, 0f, 0f, 0f));
                set[ArchitectureMeshes.RoofSubMesh] = Own(PlanetLook.SceneryMaterial(_sceneryShader, cap, cap, 0f, 0f, 0f, 0f));
                set[ArchitectureMeshes.TrimSubMesh] = Own(PlanetLook.SceneryMaterial(_sceneryShader, trim, trim, 0f, 0f, 0f, 0f));
                set[ArchitectureMeshes.GlowSubMesh] = Own(PlanetLook.SceneryMaterial(_sceneryShader, glow, glow, 0f, 0f, 0f, 0.9f));
            }
            else
            {
                set[ArchitectureMeshes.WallSubMesh] = MaterialFor(body, 0.03f);
                set[ArchitectureMeshes.RoofSubMesh] = MaterialFor(cap, 0.03f);
                set[ArchitectureMeshes.TrimSubMesh] = MaterialFor(trim, 0.03f);
                set[ArchitectureMeshes.GlowSubMesh] = MaterialFor(glow, 0.03f);
            }

            return set;
        }
    }
}
