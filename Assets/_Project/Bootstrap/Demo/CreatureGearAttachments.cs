using System;
using System.Collections.Generic;
using Cosmimera.Crafting;
using Cosmimera.Save;
using Cosmimera.WorldGen;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Shared creature gear attachment builder for both the lobby <see cref="PaperdollPreview"/> and in-run
    /// <see cref="RunSession"/> views: virtual big hands holding weapons/shields, front accessory charm, and
    /// block shield VFX (P1-17c / P1-17d).
    /// </summary>
    internal static class CreatureGearAttachments
    {
        private static Mesh s_virtualHandRightMesh;
        private static Mesh s_virtualHandLeftMesh;

        private static readonly string[] AllSlots =
        {
            EquipmentSlots.MainHand, EquipmentSlots.OffHand, EquipmentSlots.Head, EquipmentSlots.Upper,
            EquipmentSlots.Hands, EquipmentSlots.Lower, EquipmentSlots.Accessory,
        };

        /// <summary>Collects the <see cref="PaperdollGear"/> entries equipped by <paramref name="owner"/>.</summary>
        internal static List<PaperdollGear> CollectFor(int owner, IReadOnlyList<EquippedItem> equipment, CraftCatalog catalog)
        {
            var result = new List<PaperdollGear>();
            if (equipment == null || catalog == null) return result;
            foreach (string slot in AllSlots)
            {
                for (int i = 0; i < equipment.Count; i++)
                {
                    EquippedItem entry = equipment[i];
                    if (entry.Owner != owner || entry.Slot != slot) continue;
                    if (!catalog.TryGetItem(entry.Item, out CraftItem item) || item.Equipment == null) continue;
                    GearLookSpec spec = GearLooks.ForCopy(GearLooks.KindFor(item.Equipment), entry.Look);
                    result.Add(new PaperdollGear(slot, slot + ":" + entry.Item + ":" + entry.Look.Origin.PlanetTypeId + ":" +
                        entry.Look.Origin.PlanetSeed + ":" + entry.Look.Seed, spec));
                    break;
                }
            }
            return result;
        }

        /// <summary>Creates the vertex-colour material used by procedural <see cref="GearMeshes"/>.</summary>
        internal static Material CreateGearMaterial(Shader sceneryShader, Shader fallbackToonShader)
        {
            if (sceneryShader != null)
            {
                return PlanetLook.SceneryMaterial(sceneryShader, Color.white, Color.white, 0f, 0f, 0f, 0f);
            }
            return CreateFlatMaterial(fallbackToonShader, Color.white);
        }

        /// <summary>Creates the pale glove material for virtual big hands.</summary>
        internal static Material CreateHandMaterial(Shader toonShader) =>
            CreateFlatMaterial(toonShader, new Color(0.94f, 0.93f, 0.98f));

        private static Material CreateFlatMaterial(Shader toonShader, Color color)
        {
            Shader shader = toonShader != null ? toonShader : Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            return new Material(shader) { color = color, enableInstancing = true };
        }

        /// <summary>
        /// Attaches a held weapon/shield (with virtual big hands) and front accessory charm under
        /// <paramref name="gearRoot"/>. Armour slots (Head/Upper/Hands/Lower) are skipped per gear-looks.md#範圍.
        /// </summary>
        internal static void AttachCreatureGear(Transform modelRoot, Transform gearRoot, in PaperdollGear gear,
            Material gearMat, Material handMat, Bounds body, List<Mesh> ownedMeshes)
        {
            if (gear.Slot == EquipmentSlots.Head || gear.Slot == EquipmentSlots.Upper ||
                gear.Slot == EquipmentSlots.Hands || gear.Slot == EquipmentSlots.Lower) return;
            float height = Mathf.Max(0.3f, body.size.y);
            GearLookSpec spec = gear.Spec;
            if (gear.Slot == EquipmentSlots.Accessory)
            {
                // REQ: gear-looks.md#宙獸飾品 — upright bodies wear it high (Socket_Head), low wide ones mid-body (Socket_Core_FX).
                bool upright = body.size.y >= body.size.z * 0.8f;
                float y = upright ? body.max.y - height * 0.3f : body.center.y;
                var socket = new Vector3(body.center.x, y, body.max.z + 0.02f);
                Mount(modelRoot, gearRoot, spec, gearMat, socket, Quaternion.identity,
                    Vector3.one * Mathf.Clamp(height / 0.8f, 0.6f, 4f), null, ownedMeshes);
                return;
            }

            float scale = Mathf.Clamp(height, 0.6f, 2.5f);
            float side = gear.Slot == EquipmentSlots.MainHand ? 1f : -1f;
            var hand = new Vector3(body.center.x + side * (body.extents.x + 0.22f * scale), body.center.y, body.center.z + 0.1f * scale);
            AddVirtualHand(gearRoot, hand, side, scale, handMat);
            Quaternion grip = GearLooks.FamilyOf(spec.Kind) == GearFamily.Shield ? Quaternion.Euler(0f, side * 25f, 0f) : Quaternion.Euler(55f, 0f, -side * 10f);
            Mount(modelRoot, gearRoot, spec, gearMat, hand, grip, Vector3.one * scale, null, ownedMeshes);
        }

        internal static void AddVirtualHand(Transform gearRoot, Vector3 at, float side, float scale, Material handMat)
        {
            // PA-19: Single shared Clash-style chamfered mitten-fist + thumb mesh (-50% draw calls, zero CreatePrimitive/Collider allocs).
            Mesh handMesh = GetOrCreateVirtualHandMesh(side);
            var palm = new GameObject(side > 0f ? "VirtualHand_R" : "VirtualHand_L");
            palm.transform.SetParent(gearRoot, true);
            palm.transform.position = at;
            palm.transform.localScale = WorldToLocal(gearRoot, new Vector3(0.16f, 0.13f, 0.11f) * scale);
            palm.AddComponent<MeshFilter>().sharedMesh = handMesh;
            var renderer = palm.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = handMat;
        }

        private static Mesh GetOrCreateVirtualHandMesh(float side)
        {
            if (side > 0f)
            {
                if (s_virtualHandRightMesh == null)
                {
                    s_virtualHandRightMesh = BuildVirtualHandMesh(1f);
                }

                return s_virtualHandRightMesh;
            }

            if (s_virtualHandLeftMesh == null)
            {
                s_virtualHandLeftMesh = BuildVirtualHandMesh(-1f);
            }

            return s_virtualHandLeftMesh;
        }

        private static Mesh BuildVirtualHandMesh(float side)
        {
            var verts = new List<Vector3>(48);
            var cols = new List<Color>(48);
            var tris = new List<int>(96);

            // Main chamfered mitten fist block in unit local space [-0.5, 0.5]
            AddChamferBox(verts, cols, tris, Vector3.zero, new Vector3(0.48f, 0.46f, 0.44f),
                new Color(1.00f, 0.98f, 0.96f, 1f), new Color(0.84f, 0.80f, 0.78f, 1f));

            // Integrated blocky thumb on the inner side (-side)
            Vector3 thumbCenter = new Vector3(-side * 0.48f, 0.18f, 0.24f);
            AddChamferBox(verts, cols, tris, thumbCenter, new Vector3(0.20f, 0.28f, 0.20f),
                new Color(1.00f, 0.99f, 0.97f, 1f), new Color(0.86f, 0.82f, 0.80f, 1f));

            var mesh = new Mesh { name = side > 0f ? "VirtualHandMesh_R" : "VirtualHandMesh_L" };
            mesh.SetVertices(verts);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            if (Application.isPlaying)
            {
                mesh.UploadMeshData(true);
            }

            return mesh;
        }

        private static void AddChamferBox(List<Vector3> verts, List<Color> cols, List<int> tris,
            Vector3 c, Vector3 h, Color topCol, Color botCol)
        {
            float bh = h.y * 0.25f;
            float bx = h.x * 0.18f;
            float bz = h.z * 0.18f;
            float sy = h.y - bh;
            int b = verts.Count;

            verts.Add(c + new Vector3(-h.x, -h.y, -h.z)); cols.Add(botCol);
            verts.Add(c + new Vector3( h.x, -h.y, -h.z)); cols.Add(botCol);
            verts.Add(c + new Vector3(-h.x,  sy,  -h.z)); cols.Add(topCol);
            verts.Add(c + new Vector3( h.x,  sy,  -h.z)); cols.Add(topCol);
            verts.Add(c + new Vector3(-h.x, -h.y,  h.z)); cols.Add(botCol);
            verts.Add(c + new Vector3( h.x, -h.y,  h.z)); cols.Add(botCol);
            verts.Add(c + new Vector3(-h.x,  sy,   h.z)); cols.Add(topCol);
            verts.Add(c + new Vector3( h.x,  sy,   h.z)); cols.Add(topCol);

            Color crownCol = Color.Lerp(topCol, Color.white, 0.35f);
            verts.Add(c + new Vector3(-(h.x - bx), h.y, -(h.z - bz))); cols.Add(crownCol);
            verts.Add(c + new Vector3( (h.x - bx), h.y, -(h.z - bz))); cols.Add(crownCol);
            verts.Add(c + new Vector3(-(h.x - bx), h.y,  (h.z - bz))); cols.Add(crownCol);
            verts.Add(c + new Vector3( (h.x - bx), h.y,  (h.z - bz))); cols.Add(crownCol);

            int[] q =
            {
                0, 2, 6, 4,  1, 5, 7, 3,
                0, 4, 5, 1,  0, 1, 3, 2,  4, 6, 7, 5,
                2, 8, 10, 6, 3, 7, 11, 9,
                2, 3, 9, 8,  6, 10, 11, 7,
                8, 9, 11, 10,
            };
            for (int i = 0; i < q.Length; i += 4)
            {
                tris.Add(b + q[i]); tris.Add(b + q[i + 1]); tris.Add(b + q[i + 2]);
                tris.Add(b + q[i]); tris.Add(b + q[i + 2]); tris.Add(b + q[i + 3]);
            }
        }

        internal static GameObject Mount(Transform modelRoot, Transform gearRoot, GearLookSpec spec, Material mat,
            Vector3 at, Quaternion rotation, Vector3 scale, Transform follow, List<Mesh> ownedMeshes,
            IAssetMeshProvider assetOverrides = null, string slotKey = null)
        {
            if (assetOverrides != null && !string.IsNullOrEmpty(slotKey))
            {
                var palette = new GearTintPalette(Color.white, Color.white, Color.white, Color.white, Color.white, 0f);
                GameObject modGo = null;
                GameObject modLod1 = null;
                bool assembled = false;

                // Prefer AG-03 modular weapon assembly (Grip/Guard/Head) for main-hand weapons.
                if (string.Equals(slotKey, EquipmentSlots.MainHand, System.StringComparison.OrdinalIgnoreCase))
                {
                    assembled = GearModularKit.TryAssembleHeldGear(
                        assetOverrides,
                        spec.Kind.ToString(),
                        spec.Kind.ToString(),
                        isGearV14Source: false,
                        AssetOverrideTable.AnyHint,
                        AssetOverrideTable.AnyHint,
                        palette,
                        gearRoot,
                        out modGo,
                        out modLod1);
                }

                if (!assembled)
                {
                    assembled = GearModularKit.TryAssembleHeldGear(
                        assetOverrides,
                        slotKey,
                        spec.Kind.ToString(),
                        isGearV14Source: false,
                        AssetOverrideTable.AnyHint,
                        AssetOverrideTable.AnyHint,
                        palette,
                        gearRoot,
                        out modGo,
                        out modLod1);
                }

                if (assembled && modGo != null)
                {
                    if (modLod1 != null)
                    {
                        if (Application.isPlaying) UnityEngine.Object.Destroy(modLod1);
                        else UnityEngine.Object.DestroyImmediate(modLod1);
                    }

                    Collider[] cols = modGo.GetComponentsInChildren<Collider>(true);
                    for (int i = 0; i < cols.Length; i++)
                    {
                        if (Application.isPlaying) UnityEngine.Object.Destroy(cols[i]);
                        else UnityEngine.Object.DestroyImmediate(cols[i]);
                    }

                    modGo.name = "Gear_" + slotKey;
                    modGo.transform.position = at;
                    modGo.transform.rotation = modelRoot.rotation * rotation;
                    modGo.transform.localScale = WorldToLocal(gearRoot, scale);
                    if (follow != null) modGo.transform.SetParent(follow, true);
                    return modGo;
                }
            }
            if (assetOverrides != null && !string.IsNullOrEmpty(slotKey) &&
                assetOverrides.TryResolve(AssetDomain.Gear, slotKey, AssetOverrideTable.AnyHint,
                    AssetOverrideTable.AnyHint, 0, out AssetOverrideEntry ov) &&
                ov.prefab != null)
            {
                // WorldProps gear GLBs are authored at 1:1 adult metres with socket pivot at (0,0,0).
                float authoredHeight = ov.naturalHeightM > 0.001f
                    ? ov.naturalHeightM
                    : Mathf.Max(0.15f, GearMeshes.NominalLength(spec.Kind) * spec.Length);
                GameObject overrideGo = AssetOverrideTable.InstantiateVisual(ov, gearRoot, "Gear_" + slotKey, authoredHeight);
                overrideGo.transform.position = at;
                overrideGo.transform.rotation = modelRoot.rotation * rotation;
                overrideGo.transform.localScale = Vector3.Scale(overrideGo.transform.localScale, WorldToLocal(gearRoot, scale));
                if (follow != null) overrideGo.transform.SetParent(follow, true);
                return overrideGo;
            }

            Mesh mesh = GearMeshes.Build(spec);
            if (Application.isPlaying && mesh.isReadable)
            {
                mesh.UploadMeshData(true);
            }
            ownedMeshes.Add(mesh);
            var go = new GameObject(mesh.name);
            go.transform.SetParent(gearRoot, false);
            go.transform.position = at;
            go.transform.rotation = modelRoot.rotation * rotation;
            go.transform.localScale = WorldToLocal(gearRoot, scale);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            if (follow != null) go.transform.SetParent(follow, true);
            return go;
        }

        internal static GameObject AttachBlockShield(Transform parent, in BlockShieldSpec spec, Material gearMat,
            float bodyRadiusM, List<Mesh> ownedMeshes)
        {
            Mesh mesh = GearMeshes.BuildBlockShield(spec);
            if (Application.isPlaying && mesh.isReadable)
            {
                mesh.UploadMeshData(true);
            }
            ownedMeshes.Add(mesh);
            var go = new GameObject("BlockShield");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, bodyRadiusM * 0.9f, bodyRadiusM + 0.35f);
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * Mathf.Max(0.75f, bodyRadiusM * 1.15f);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var sr = go.AddComponent<MeshRenderer>();
            sr.sharedMaterial = gearMat;
            sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            sr.receiveShadows = false;
            go.SetActive(false);
            return go;
        }

        internal static Bounds ComputeBounds(GameObject root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
            {
                return new Bounds(root.transform.position + Vector3.up, Vector3.one);
            }

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }
            return bounds;
        }

        internal static void StripColliders(GameObject root)
        {
            Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                DestroyObject(colliders[i]);
            }
        }

        private static Vector3 WorldToLocal(Transform gearRoot, Vector3 worldScale)
        {
            Vector3 parent = gearRoot.lossyScale;
            return new Vector3(worldScale.x / parent.x, worldScale.y / parent.y, worldScale.z / parent.z);
        }

        internal static void DestroyObject(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }
    }
}
