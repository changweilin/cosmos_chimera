using UnityEngine;
using UnityEngine.SceneManagement;

namespace Cosmimera.Bootstrap.Demo
{
    // The scene owns these immutable meshes across runs. Winter skeletons and
    // cheaper shapes stay in ScatterField's per-run cache.
    internal sealed class SceneryMeshBank : MonoBehaviour
    {
        [System.Serializable]
        private struct Entry
        {
            public SceneryArchetype Shape;
            public Mesh[] Variants;
        }

        [SerializeField] private Entry[] _entries;

        internal Mesh Lookup(SceneryArchetype shape, int variant)
        {
            foreach (var entry in _entries)
                if (entry.Shape == shape) return entry.Variants[variant];
            return null;
        }

#if UNITY_EDITOR
        internal void Bake(params SceneryArchetype[] shapes)
        {
            _entries = new Entry[shapes.Length];
            for (int i = 0; i < shapes.Length; i++)
            {
                var shape = shapes[i];
                var variants = new Mesh[SceneryMeshes.VariantCount(shape)];
                for (int v = 0; v < variants.Length; v++)
                    variants[v] = SceneryMeshes.Build(shape, v, includeUnderstory: true);
                _entries[i] = new Entry { Shape = shape, Variants = variants };
            }
        }
#endif
    }

#if UNITY_EDITOR
    // Operate on Unity's build copy only. No generated assets or edits to the source scene.
    internal sealed class BakeSceneryMeshes : UnityEditor.Build.IProcessSceneWithReport
    {
        public int callbackOrder => 0;

        public void OnProcessScene(Scene scene, UnityEditor.Build.Reporting.BuildReport report)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                if (!root.TryGetComponent<DemoGame>(out _) && !root.TryGetComponent<VegetationPlayerProbe>(out _))
                    continue;
                root.AddComponent<SceneryMeshBank>().Bake(SceneryArchetype.Willow, SceneryArchetype.Baobab,
                    SceneryArchetype.SwampTree, SceneryArchetype.Broadleaf, SceneryArchetype.Umbrella);
                return;
            }
        }
    }
#endif
}
