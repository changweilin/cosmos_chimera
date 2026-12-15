using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>Bobbing, spinning cursor floating over a main-story character's head.</summary>
    /// <remarks>Pre: none. Post: animates local Y/yaw of its transform each frame. Side effects: none.</remarks>
    internal sealed class StoryCursorBob : MonoBehaviour
    {
        private Vector3 _basePos;

        private void Awake() => _basePos = transform.localPosition;

        private void Update()
        {
            transform.localPosition = _basePos + new Vector3(0f, Mathf.Sin(Time.time * 2.4f) * 0.08f, 0f);
            transform.localRotation = Quaternion.Euler(0f, Time.time * 90f, 0f);
        }
    }

    /// <summary>Builds the world body of a main-story character: own model if registered, else a fixed-seed procedural human.</summary>
    /// <remarks>
    /// REQ: characters.md — every main-story character has its own model; placeholder is a procedural human whose look
    /// depends on the character id only (never on planet seed), marked by a head cursor.
    /// </remarks>
    internal static class StoryCharacterView
    {
        /// <summary>Gap (m) between head top and cursor tip.</summary>
        public const float CursorGapM = 0.25f;

        private static readonly Color CursorColor = new Color(1f, 0.82f, 0.2f);

        /// <summary>Result of <see cref="Build"/>; Stride is null when a registered model prefab is used.</summary>
        internal readonly struct Result
        {
            /// <summary>Root object; caller positions it and destroys it.</summary>
            public readonly GameObject Root;

            /// <summary>Procedural walk/pose driver, or null for prefab models.</summary>
            public readonly ResidentStride Stride;

            /// <summary>True when no registered model existed and the procedural human was built.</summary>
            public readonly bool IsPlaceholder;

            /// <summary>Creates a result.</summary>
            public Result(GameObject root, ResidentStride stride, bool isPlaceholder)
            {
                Root = root;
                Stride = stride;
                IsPlaceholder = isPlaceholder;
            }
        }

        /// <summary>Stable 64-bit FNV-1a hash of a character id.</summary>
        /// <remarks>Pre: none. Post: same id, same seed on every platform. Side effects: none.</remarks>
        public static ulong SeedFor(string characterId)
        {
            ulong h = 0xcbf29ce484222325UL;
            string id = CharacterModelTable.CanonicalAssetId(characterId ?? string.Empty);
            for (int i = 0; i < id.Length; i++)
            {
                h = unchecked((h ^ id[i]) * 0x100000001b3UL);
            }

            return h;
        }

        /// <summary>Builds the character body plus head cursor under a new root.</summary>
        /// <remarks>
        /// Pre: characterId non-empty, toonShader non-null, owned non-null. Post: Root has a body and a "StoryCursor" child
        /// above the head; every created Mesh/Material is appended to <paramref name="owned"/>. Side effects: allocates objects.
        /// </remarks>
        public static Result Build(string characterId, string rootName, CharacterModelTable table, Shader toonShader,
            List<Object> owned)
        {
            Contract.Requires(!string.IsNullOrEmpty(characterId), "characterId is required");
            Contract.Requires(toonShader != null, "toonShader is required");
            Contract.Requires(owned != null, "owned is required");

            var root = new GameObject(rootName);
            float topM;
            ResidentStride stride = null;
            bool placeholder = false;

            GameObject prefab = table != null ? table.FindPrefab(characterId) : null;
            if (prefab != null)
            {
                GameObject model = Object.Instantiate(prefab, root.transform, false);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                if (table.TryFind(characterId, out CharacterModelEntry entry))
                {
                    var anim = model.GetComponentInChildren<Animator>();
                    if (anim != null && anim.runtimeAnimatorController == null)
                    {
                        anim.runtimeAnimatorController = entry.animatorController;
                    }
                }

                topM = 1.7f;
                var renderers = model.GetComponentsInChildren<Renderer>();
                if (renderers.Length > 0)
                {
                    Bounds b = renderers[0].bounds;
                    for (int i = 1; i < renderers.Length; i++)
                    {
                        b.Encapsulate(renderers[i].bounds);
                    }

                    topM = Mathf.Max(0.5f, b.max.y - root.transform.position.y);
                }
            }
            else
            {
                placeholder = true;
                string canonical = CharacterModelTable.CanonicalAssetId(characterId);
                NpcSpec spec = canonical.StartsWith("chr_blackhole_", System.StringComparison.Ordinal)
                    ? NpcMeshes.SpecForBlackHoleLeader(canonical)
                    : NpcMeshes.SpecForStoryCharacter(SeedFor(characterId));
                Mesh mesh = NpcMeshes.Build(spec, root.transform, out stride);
                var renderer = root.AddComponent<SkinnedMeshRenderer>();
                renderer.sharedMesh = mesh;
                renderer.bones = stride.Bones;
                renderer.rootBone = root.transform;
                Bounds bounds = mesh.bounds;
                bounds.Expand(new Vector3(stride.LegLength * 0.6f, stride.LegLength * 0.4f, stride.LegLength));
                renderer.localBounds = bounds;
                Material body = PlanetLook.NpcMaterial(toonShader, Color.white);
                Material accent = PlanetLook.CreatureMaterial(toonShader, new Color(0.95f, 0.92f, 0.8f), 0f);
                renderer.sharedMaterials = new[] { body, accent };
                owned.Add(mesh);
                owned.Add(body);
                owned.Add(accent);
                topM = NpcMeshes.HeightM(spec);
            }

            AddCursor(root.transform, topM + CursorGapM, toonShader, owned);
            return new Result(root, stride, placeholder);
        }

        private static void AddCursor(Transform parent, float heightM, Shader toonShader, List<Object> owned)
        {
            var go = new GameObject("StoryCursor");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, heightM, 0f);
            Mesh mesh = BuildCursorMesh();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            Material mat = PlanetLook.CreatureMaterial(toonShader, CursorColor, 0.6f);
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            go.AddComponent<StoryCursorBob>();
            owned.Add(mesh);
            owned.Add(mat);
        }

        /// <summary>Downward-pointing four-sided pyramid, tip at the origin, 0.3 m wide and 0.4 m tall.</summary>
        /// <remarks>Pre: none. Post: closed mesh with 6 faces. Side effects: allocates a Mesh.</remarks>
        internal static Mesh BuildCursorMesh()
        {
            const float w = 0.15f;
            const float h = 0.4f;
            var v = new[]
            {
                new Vector3(0f, 0f, 0f),
                new Vector3(-w, h, -w), new Vector3(w, h, -w), new Vector3(w, h, w), new Vector3(-w, h, w),
            };
            var mesh = new Mesh { name = "StoryCursor" };
            mesh.vertices = v;
            mesh.triangles = new[]
            {
                0, 2, 1, 0, 3, 2, 0, 4, 3, 0, 1, 4,
                1, 2, 3, 1, 3, 4,
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
