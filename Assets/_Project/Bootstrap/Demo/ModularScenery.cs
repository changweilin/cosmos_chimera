using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Cosmimera.Bootstrap.Demo
{
    // One cache per owning field. Keep imported glTF materials intact for non-scenery consumers.
    internal sealed class ModularScenery
    {
        private enum Part { Bark = 1, Crown, Crop, Stone, Evergreen }
        private readonly Dictionary<(Part, int, Color, Color, bool, int), Material> _materials = new();
        private readonly Dictionary<(Color, Color, float, float, float, float, int), Material> _legacyMaterials = new();

        internal void Bind(GameObject near, GameObject far, Shader shader, int finish = 0,
            Color? primaryTint = null, Color? primaryAccent = null,
            Color? foliageTint = null, Color? foliageAccent = null,
            float harmonize = 0f, bool cropLod1NoShadows = false)
        {
            Renderer[] close = near.GetComponentsInChildren<Renderer>();
            Part primaryPart = Assign(close, shader, finish, primaryTint, primaryAccent, foliageTint, foliageAccent,
                harmonize, forceNoShadows: false);
            if (far == null) return;

            far.transform.SetParent(near.transform, false);
            far.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            far.transform.localScale = Vector3.one;
            far.SetActive(true);
            Renderer[] distant = far.GetComponentsInChildren<Renderer>();
            Assign(distant, shader, finish, primaryTint, primaryAccent, foliageTint, foliageAccent,
                harmonize, forceNoShadows: cropLod1NoShadows && primaryPart == Part.Crop);
            var group = near.AddComponent<LODGroup>();
            float lod0Threshold = primaryPart is Part.Bark or Part.Crown or Part.Evergreen ? 0.16f : 0.18f;
            float cullThreshold = primaryPart == Part.Crop ? 0.012f : primaryPart == Part.Stone ? 0.01f : 0f;
            group.SetLODs(new[] { new LOD(lod0Threshold, close), new LOD(cullThreshold, distant) });
            group.RecalculateBounds();
        }

        internal void BindLegacy(GameObject near, GameObject far, Shader shader,
            Color tint, Color accent, float sway, float translucency, float glow,
            float surfaceKind, int finish, bool castShadows)
        {
            if (shader == null || shader.name != "Cosmimera/ToonScenery") return;
            Renderer[] close = near.GetComponentsInChildren<Renderer>(true);
            AssignLegacy(close, shader, tint, accent, sway, translucency, glow, surfaceKind, finish, castShadows);
            if (far == null) return;

            far.transform.SetParent(near.transform, false);
            far.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            far.transform.localScale = Vector3.one;
            far.SetActive(true);
            Renderer[] distant = far.GetComponentsInChildren<Renderer>(true);
            AssignLegacy(distant, shader, tint, accent, sway, translucency, glow, surfaceKind, finish,
                castShadows && sway <= 0.06f);
            var group = near.AddComponent<LODGroup>();
            group.SetLODs(new[] { new LOD(0.18f, close), new LOD(0.01f, distant) });
            group.RecalculateBounds();
        }

        private Part Assign(Renderer[] renderers, Shader shader, int finish,
            Color? primaryTint, Color? primaryAccent,
            Color? foliageTint, Color? foliageAccent,
            float harmonize, bool forceNoShadows)
        {
            Part primary = 0;
            if (shader == null || shader.name != "Cosmimera/ToonScenery") return primary;
            foreach (Renderer renderer in renderers)
            {
                if (renderer.sharedMaterial == null) continue;
                string name = renderer.sharedMaterial.name;
                Part part;
                if (name == "ToonScenery_Trunk") part = Part.Bark;
                else if (name == "ToonScenery_Canopy")
                    part = renderer.name.Contains("_pine_") ? Part.Evergreen : Part.Crown;
                else if (name.StartsWith("ToonScenery_Crop_", System.StringComparison.Ordinal)) part = Part.Crop;
                else if (name == "ToonScenery_Rock_Triplanar") part = Part.Stone;
                else continue;

                if (primary == 0) primary = part;
                var source = renderer.sharedMaterial;
                Color authored = source.HasProperty("baseColorFactor") ? source.GetColor("baseColorFactor") : Color.white;
                bool crown = part == Part.Crown || part == Part.Evergreen;
                bool crop = part == Part.Crop;
                float partBlend = crop ? 0f : Mathf.Clamp01(harmonize);
                Color tint = authored;
                Color accent = new Color(1f, 0.88f, 0.61f);
                if (partBlend > 0f)
                {
                    if (crown && foliageTint.HasValue) tint = foliageTint.Value;
                    else if (!crown && primaryTint.HasValue) tint = primaryTint.Value;
                    if (crown && foliageAccent.HasValue) accent = foliageAccent.Value;
                    else if (!crown && primaryAccent.HasValue) accent = primaryAccent.Value;
                }
                var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                bool packed = crown
                    ? !mesh.HasVertexAttribute(VertexAttribute.TexCoord3)
                    : (part is Part.Bark or Part.Crop) && !mesh.HasVertexAttribute(VertexAttribute.TexCoord1);
                int blendKey = Mathf.RoundToInt(partBlend * 100f);
                var key = (part, finish, tint, accent, packed, blendKey);
                if (!_materials.TryGetValue(key, out Material mat))
                {
                    float sway = part == Part.Stone ? 0f : crop ? 0.048f : 0.06f;
                    float accentStrength = crown ? (partBlend > 0f ? 0.55f : 0.45f) : (partBlend > 0f ? 0.75f : 0f);
                    mat = PlanetLook.SceneryMaterial(shader, tint, accent,
                        accentStrength, sway, crown ? 0.55f : crop ? 0.2f : 0f, 0f);
                    mat.SetFloat("_ModularPart", (float)part);
                    mat.SetFloat("_ModularBlend", partBlend);
                    mat.SetFloat("_SceneryCull", crown || crop ? 0f : 2f);
                    if (crown)
                    {
                        mat.EnableKeyword("_COSMI_LEAF_CLIP");
                        mat.SetFloat("_AlphaToMask", 1f);
                    }
                    else
                    {
                        mat.DisableKeyword("_COSMI_LEAF_CLIP");
                        mat.SetFloat("_AlphaToMask", 0f);
                    }
                    if (part == Part.Stone) mat.SetFloat("_StoneFinish", finish);
                    if (packed) mat.SetFloat("_PackedCrown", 1f);
                    _materials.Add(key, mat);
                }
                renderer.SetPropertyBlock(null, 0);
                renderer.sharedMaterial = mat;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                if (forceNoShadows) renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            return primary;
        }

        private void AssignLegacy(Renderer[] renderers, Shader shader,
            Color tint, Color accent, float sway, float translucency, float glow,
            float surfaceKind, int finish, bool castShadows)
        {
            foreach (Renderer renderer in renderers)
            {
                Material[] shared = renderer.sharedMaterials;
                if (shared == null || shared.Length == 0) continue;
                bool changed = false;
                for (int i = 0; i < shared.Length; i++)
                {
                    Material source = shared[i];
                    if (source == null) continue;
                    Color baseCol = source.HasProperty("baseColorFactor") ? source.GetColor("baseColorFactor")
                        : source.HasProperty("_BaseColor") ? source.GetColor("_BaseColor")
                        : source.HasProperty("_Color") ? source.GetColor("_Color")
                        : Color.white;
                    Color effective = new Color(baseCol.r * tint.r, baseCol.g * tint.g, baseCol.b * tint.b, 1f);
                    var key = (effective, accent, sway, translucency, glow, surfaceKind, finish);
                    if (!_legacyMaterials.TryGetValue(key, out Material mat))
                    {
                        float accentStrength = surfaceKind > 0.5f ? 0.5f : 0.35f;
                        mat = PlanetLook.SceneryMaterial(shader, effective, accent, accentStrength, sway, translucency, glow, surfaceKind);
                        mat.DisableKeyword("_COSMI_LEAF_CLIP");
                        mat.SetFloat("_AlphaToMask", 0f);
                        if (finish != 0) mat.SetFloat("_StoneFinish", finish);
                        _legacyMaterials.Add(key, mat);
                    }
                    shared[i] = mat;
                    renderer.SetPropertyBlock(null, i);
                    changed = true;
                }
                if (changed) renderer.sharedMaterials = shared;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                renderer.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
        }

        internal void Release()
        {
            foreach (Material mat in _materials.Values) Object.Destroy(mat);
            _materials.Clear();
            foreach (Material mat in _legacyMaterials.Values) Object.Destroy(mat);
            _legacyMaterials.Clear();
        }
    }
}
