using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>Draws the settlement props (P1-19e): containers by the doors, tools leaning on the walls.</summary>
    /// <remarks>
    /// REQ: docs/design/everyday-objects.md#擺設點, Q-A17. Each blocking prop root (all but WallLean) carries a box collider on its rule-layer
    /// body (the character stops where creatures do) and is the object a hit shoves or shatters; WallLean props have
    /// no collider. Everything is built at once, like SettlementView: a run holds at most a few hundred props.
    /// Pre: Configure once. Post: see Configure. Side effects: creates GameObjects, meshes and materials and destroys
    /// them with this component.
    /// </remarks>
    public sealed class SettlementPropView : MonoBehaviour
    {
        // Feet sink a little so no sliver of sky shows under them on the terrain's interpolated triangles.
        private const float SinkM = 0.02f;
        private const int YawJitterDeg = 20;

        private readonly List<GameObject> _roots = new List<GameObject>();
        private readonly List<Mesh> _meshes = new List<Mesh>();
        private Material[] _materials;

        /// <summary>Prop roots in RunProps order.</summary>
        /// <remarks>Pre: none. Post: one per prop after Configure (a shattered one becomes null). Side effects: none.</remarks>
        public IReadOnlyList<GameObject> Roots => _roots;

        /// <summary>Builds every prop.</summary>
        /// <remarks>
        /// Pre: config valid; placed from SettlementProps.Fill with this kit; groundAltitude, kit and sceneryShader
        ///      (Cosmimera/ToonScenery) non-null; called once.
        /// Post: Roots.Count == placed.Count; each root stands on the ground at its prop's direction, +Y the local up,
        ///       its front out of the wall (a lamp: toward its road); blocking roots hold one BoxCollider as wide as the drawn object and as tall.
        /// Side effects: creates GameObjects, meshes and two materials; calls groundAltitude.
        /// </remarks>
        internal void Configure(in PlanetConfig config, IReadOnlyList<SettlementProps.Placed> placed,
            Func<float3, float> groundAltitude, ObjectKitTable kit, Shader sceneryShader)
        {
            Contract.Requires(config.IsValid, "config must be valid");
            Contract.Requires(placed != null && groundAltitude != null && kit != null && sceneryShader != null,
                "placed, groundAltitude, kit and sceneryShader are required");
            Contract.Requires(_materials == null, "Configure must be called once");
            _materials = ObjectMeshes.CreateMaterials(sceneryShader);
            foreach (SettlementProps.Placed p in placed)
            {
                RunProp prop = p.Prop;
                bool floor = RunProps.Blocks(prop.Stance);
                var root = new GameObject("Prop_" + prop.Site + "_" + p.Look.Function);
                root.transform.SetParent(transform, false);
                float3 world = config.ToWorld(prop.Direction, groundAltitude(prop.Direction) - SinkM);
                // Kits face −Z; the 180° turn puts their front out of the wall.
                // Containers turn freely; furniture and lamps keep their front to the street.
                Quaternion turn = prop.Stance switch
                {
                    PropStance.Floor => Quaternion.Euler(0f, 180f + YawOf(prop.Seed), 0f),
                    PropStance.WallLean => Quaternion.Euler(-SettlementProps.LeanTiltDeg, 0f, 0f) * Quaternion.Euler(0f, 180f, 0f),
                    _ => Quaternion.Euler(0f, 180f, 0f),
                };
                root.transform.SetPositionAndRotation((Vector3)world,
                    Quaternion.LookRotation((Vector3)prop.Facing, (Vector3)prop.Direction) * turn);

                if (ObjectMeshes.TryBuild(p.Look, kit, out Mesh mesh))
                {
                    _meshes.Add(mesh);
                    var body = new GameObject("Mesh");
                    body.transform.SetParent(root.transform, false);
                    body.transform.localScale = Vector3.one * p.Scale;
                    body.AddComponent<MeshFilter>().sharedMesh = mesh;
                    body.AddComponent<MeshRenderer>().sharedMaterials = _materials;
                }

                if (floor)
                {
                    var box = root.AddComponent<BoxCollider>();
                    box.center = new Vector3(0f, 0.5f * p.HeightM, 0f);
                    box.size = new Vector3(2f * p.HalfExtentM, p.HeightM, 2f * p.HalfExtentM);
                }

                _roots.Add(root);
            }
        }

        /// <summary>The drawn root of prop <paramref name="index"/>, or null when it was never drawn or is gone.</summary>
        /// <remarks>Pre: none. Post: null for an index outside Roots. Side effects: none.</remarks>
        public GameObject Root(int index) => index >= 0 && index < _roots.Count ? _roots[index] : null;

        // Containers set down by hand never line up with the wall.
        private static float YawOf(ulong seed) => (int)((seed >> 20) % (2 * YawJitterDeg + 1)) - YawJitterDeg;

        private void OnDestroy()
        {
            foreach (Mesh m in _meshes)
            {
                if (m != null) Destroy(m);
            }

            if (_materials == null) return;
            foreach (Material m in _materials)
            {
                if (m != null) Destroy(m);
            }
        }
    }
}
