using System.Collections.Generic;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    // One cache per owning field. Keep imported glTF materials intact for non-scenery consumers.
    internal sealed class ModularScenery
    {
        private enum Part { Bark = 1, Crown, Crop, Stone, Evergreen }
        private readonly Dictionary<(Part, int, Color, bool), Material> _materials = new();

        internal void Bind(GameObject near, GameObject far, Shader shader, int finish = 0)
        {
            Renderer[] close = near.GetComponentsInChildren<Renderer>();
            Assign(close, shader, finish);
            if (far == null) return;

            far.transform.SetParent(near.transform, false);
            far.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            far.transform.localScale = Vector3.one;
            far.SetActive(true);
            Renderer[] distant = far.GetComponentsInChildren<Renderer>();
            Assign(distant, shader, finish);
            var group = near.AddComponent<LODGroup>();
            group.SetLODs(new[] { new LOD(0.12f, close), new LOD(0f, distant) });
            group.RecalculateBounds();
        }

        private void Assign(Renderer[] renderers, Shader shader, int finish)
        {
            if (shader == null || shader.name != "Cosmimera/ToonScenery") return;
            foreach (Renderer renderer in renderers)
            {
                string name = renderer.sharedMaterial.name;
                Part part;
                if (name == "ToonScenery_Trunk") part = Part.Bark;
                else if (name == "ToonScenery_Canopy")
                    part = renderer.name.Contains("_pine_") ? Part.Evergreen : Part.Crown;
                else if (name.StartsWith("ToonScenery_Crop_", System.StringComparison.Ordinal)) part = Part.Crop;
                else if (name == "ToonScenery_Rock_Triplanar") part = Part.Stone;
                else continue;

                var source = renderer.sharedMaterial;
                Color tint = source.HasProperty("baseColorFactor") ? source.GetColor("baseColorFactor") : Color.white;
                bool crown = part == Part.Crown || part == Part.Evergreen;
                bool packed = crown && !renderer.GetComponent<MeshFilter>().sharedMesh.HasVertexAttribute(
                    UnityEngine.Rendering.VertexAttribute.TexCoord3);
                var key = (part, finish, tint, packed);
                if (!_materials.TryGetValue(key, out Material mat))
                {
                    bool crop = part == Part.Crop;
                    float sway = part == Part.Stone ? 0f : crop ? 0.048f : 0.06f;
                    mat = PlanetLook.SceneryMaterial(shader, tint, new Color(1f, 0.88f, 0.61f),
                        crown ? 0.45f : 0f, sway, crown ? 0.55f : crop ? 0.2f : 0f, 0f);
                    mat.SetFloat("_ModularPart", (float)part);
                    mat.SetFloat("_SceneryCull", crown || crop ? 0f : 2f);
                    if (part == Part.Stone) mat.SetFloat("_StoneFinish", finish);
                    if (packed) mat.SetFloat("_PackedCrown", 1f);
                    _materials.Add(key, mat);
                }
                renderer.SetPropertyBlock(null, 0);
                renderer.sharedMaterial = mat;
            }
        }

        internal void Release()
        {
            foreach (Material mat in _materials.Values) Object.Destroy(mat);
            _materials.Clear();
        }
    }
}
