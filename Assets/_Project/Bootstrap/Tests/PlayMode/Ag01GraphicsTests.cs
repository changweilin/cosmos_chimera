#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cosmimera.Bootstrap.Demo;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Cosmimera.Bootstrap.Tests
{
    public sealed class Ag01GraphicsTests
    {
        const string Folder = "Assets/_Project/Art/WorldProps/flora_rocks/";
        internal static readonly string Output =
            (System.Environment.GetEnvironmentVariable("COSMIMERA_AG01_OUTPUT") ?? "Logs/AG01/Unity").TrimEnd('/', '\\') + "/";
        readonly ModularScenery _materials = new();
        readonly List<LODGroup> _groups = new();
        readonly Dictionary<string, Vector4> _saved = new();
        GameObject _stage;
        float _verdant;
        Material _ground;
        Camera _camera;

        void Global(string name, Vector4 value)
        {
            if (!_saved.ContainsKey(name)) _saved.Add(name, Shader.GetGlobalVector(name));
            Shader.SetGlobalVector(name, value);
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            foreach (var pair in _saved) Shader.SetGlobalVector(pair.Key, pair.Value);
            _saved.Clear();
            Shader.SetGlobalFloat("_CosmiVerdant", _verdant);
            _groups.Clear();
            _materials.Release();
            Object.Destroy(_stage);
            Object.Destroy(_ground);
            yield return null;
        }

        [UnityTest, Category("Slow")]
        public IEnumerator AllStagesAndSeasons()
        {
            _verdant = Shader.GetGlobalFloat("_CosmiVerdant");
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Requires a graphics device");
            Directory.CreateDirectory(Output);
            var timer = System.Diagnostics.Stopwatch.StartNew();
            var meshes = new[] { "modules", "samples" }.SelectMany(dir => Directory.GetFiles(Folder + dir, "*.glb"))
                .SelectMany(path => AssetDatabase.LoadAllAssetsAtPath(path.Replace('\\', '/'))).OfType<Mesh>().Distinct().ToArray();
            timer.Stop();
            Debug.Log($"AG01 assets load={timer.Elapsed.TotalMilliseconds:F2}ms meshes={meshes.Length} " +
                $"vertices={meshes.Sum(m => m.vertexCount)} vb={meshes.Sum(m => m.vertexCount * Enumerable.Range(0, m.vertexBufferCount).Sum(m.GetVertexBufferStride))} " +
                $"memory={meshes.Sum(m => UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(m))}");
            var table = AssetDatabase.LoadAssetAtPath<AssetOverrideTable>("Assets/_Project/Bootstrap/Demo/AssetOverrideTable.asset");
            var shader = Shader.Find("Cosmimera/ToonScenery");
            Assert.IsTrue(shader != null && shader.isSupported && !ShaderUtil.ShaderHasError(shader));
            _stage = new GameObject("AG01");
            Transform host = _stage.transform;
            var palette = new FloraRocksTintPalette(Color.white, Color.white, Color.white, Color.black);
            const string any = AssetOverrideTable.AnyHint;
            var used = new HashSet<string>();
            void Pair(GameObject near, GameObject far, int finish = 0)
            {
                Assert.IsNotNull(near);
                Assert.IsNotNull(far, near.name);
                _materials.Bind(near, far, shader, finish);
                var group = near.GetComponent<LODGroup>();
                var levels = group.GetLODs();
                Assert.AreEqual(2, levels.Length);
                foreach (var level in levels)
                {
                    Assert.IsNotEmpty(level.renderers);
                    foreach (var renderer in level.renderers)
                    {
                        Assert.AreSame(shader, renderer.sharedMaterial.shader, renderer.name + " " + renderer.sharedMaterial.name);
                        var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                        used.Add(AssetDatabase.GetAssetPath(mesh));
                        float modularPart = renderer.sharedMaterial.GetFloat("_ModularPart");
                        bool packed = renderer.sharedMaterial.GetFloat("_PackedCrown") > 0.5f;
                        if (modularPart is 2 or 5)
                        {
                            Assert.AreEqual(mesh.vertexCount, mesh.uv2.Length);
                            Assert.AreEqual(!packed, mesh.HasVertexAttribute(VertexAttribute.TexCoord3));
                            Assert.IsTrue((packed ? mesh.uv : mesh.uv4).Any(uv => uv.y < -0.9f));
                        }
                        else if (modularPart is 1 or 3)
                        {
                            Assert.AreEqual(mesh.vertexCount, (packed ? mesh.uv : mesh.uv2).Length);
                        }
                    }
                }
                var bounds = levels[0].renderers[0].bounds;
                foreach (var rend in levels[0].renderers) bounds.Encapsulate(rend.bounds);
                float scale = 3.65f / Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
                float x = (_groups.Count % 4 - 1.5f) * 4.45f;
                near.transform.localScale = Vector3.one * scale;
                near.transform.localPosition = new Vector3(x, 0, 0) - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) * scale;
                _groups.Add(group);
            }

            foreach (string tree in new[] { "broadleaf", "pine", "willow" })
            {
                Assert.IsTrue(FloraRocksModularKit.TryAssembleTree(table, "flora_tree_" + tree, any, any, palette, host, out var near, out var far));
                Pair(near, far);
            }
            GameObject Sample(string key) => Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "samples/sample_" + key + ".glb"), host);
            Pair(Sample("willow_assembled"), Sample("willow_assembled_lod1"));
            int finish = 0;
            foreach (string rock in new[] { "boulder", "columns", "tor", "ledge" })
            {
                Assert.IsTrue(FloraRocksModularKit.TryAssembleRockOrLandform(table, "rock_" + rock, any, any, palette, host, out var near, out var far));
                Pair(near, far, ++finish);
            }
            foreach (string crop in new[] { "crop_frost_berry", "crop_golden_rice", "crop_star_wheat" })
            foreach (string stage in new[] { "Stage_Seed", "Stage_Growing", "Stage_Mature", "Stage_Harvest" })
            {
                Assert.IsTrue(FloraRocksModularKit.TryAssembleCrop(table, crop, stage, any, any, false, 0, palette, host, out var near));
                Assert.AreEqual(1, near.GetComponentsInChildren<Renderer>().Length);
                Assert.IsTrue(table.TryResolve(AssetDomain.Crops, crop, any, any, 1, out var far));
                Pair(near, Object.Instantiate(far.prefab.transform.Find(stage).gameObject, host, false));
            }
            foreach (string key in new[] { "broadleaf_assembled", "rock_tor_triplanar", "crop_golden_rice_field" })
                Pair(Sample(key), Sample(key + "_lod1"), key.StartsWith("rock") ? 3 : 0);
            Assert.AreEqual(34, used.Count);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.transform.SetParent(host);
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.intensity = 1.15f;
            sun.transform.rotation = Quaternion.Euler(43f, -33f, 0f);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.transform.SetParent(host);
            floor.transform.localScale = Vector3.one * 15;
            _ground = new Material(Shader.Find("Universal Render Pipeline/Lit")) {color = new Color(0.46f,0.52f,0.41f)};
            floor.GetComponent<Renderer>().sharedMaterial = _ground;
            _camera = new GameObject("Camera").AddComponent<Camera>();
            _camera.transform.SetParent(host);
            _camera.enabled = false;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(.61f,.78f,.9f);
            _camera.fieldOfView = 31;
            _camera.transform.position = new Vector3(0, 5.2f, -18);
            _camera.transform.LookAt(new Vector3(0,1.65f,0));
            Shader.SetGlobalFloat("_CosmiVerdant", 1f);
            Global("_CosmiPlanet", new Vector4(0,-640,0,640));
            Global("_CosmiSkyHorizon", new Vector4(.65f,.78f,.9f,1));
            Global("_CosmiWind", Vector4.zero);
            yield return null;
            for (int row=0; row<6; row++)
            {
                for (int i=0; i<_groups.Count; i++) _groups[i].gameObject.SetActive(i/4 == row);
                foreach (string state in new[]{"summer","spring","autumn","snow","wind","gust","far"})
                {
                    int season = state=="spring" ? 0 : state=="autumn" ? 2 : state=="snow" ? 3 : 1;
                    var mask = Vector4.zero;
                    mask[season] = 1;
                    Global("_CosmiSeason", mask);
                    Global("_CosmiSceneryWeather", new Vector4(season==3 ? .95f : 0f,0,0,0));
                    Global("_CosmiWind", new Vector4(state is "wind" or "gust" ? 1f : 0f,1.5f,8,0));
                    foreach (var g in _groups) if (g.gameObject.activeInHierarchy) g.ForceLOD(state=="far" ? 1 : 0);
                    yield return null;
                    if (state == "gust")
                        for (int frame = 0; frame < 12; frame++) yield return null;
                    ScatterFieldTests.Shoot(_camera, Output + row + "-" + state + ".png");
                }
            }

            for (int i = 0; i < _groups.Count; i++) _groups[i].gameObject.SetActive(i/4 == 1);
            for (int i = 4; i < 8; i++) _groups[i].ForceLOD(0);
            for (int season = 0; season < 4; season++)
            {
                var mask = Vector4.zero;
                mask[season] = 1;
                Global("_CosmiSeason", mask);
                foreach (string coat in new[] { "moss", "snow", "sand" })
                {
                    Shader.SetGlobalFloat("_CosmiVerdant", coat == "sand" ? 0f : 1f);
                    Global("_CosmiSceneryWeather", new Vector4(coat == "snow" ? 1 : 0, 0, coat == "sand" ? 1 : 0, 0));
                    ScatterFieldTests.Shoot(_camera, Output + $"stone-{season}-{coat}.png");
                }
            }
            Shader.SetGlobalFloat("_CosmiVerdant", 1f);
            Global("_CosmiSceneryWeather", Vector4.zero);
            Global("_CosmiSeason", new Vector4(0,1,0,0));

            // Verify native distance selection against the same camera with forced detail.
            foreach (int level in new[]{0, 1})
            {
                float distance = level == 0 ? 18 : 150 * Mathf.Max(1, QualitySettings.lodBias);
                _camera.transform.position = new Vector3(0, 4, -distance);
                _camera.transform.LookAt(new Vector3(0,1.65f,0));
                for (int row=0; row<6; row++)
                {
                    for (int i=0; i<_groups.Count; i++) _groups[i].gameObject.SetActive(i/4 == row);
                    foreach (var group in _groups) if (group.gameObject.activeInHierarchy) group.ForceLOD(-1);
                    string path = Output + $"auto-{row}-{level}.png";
                    ScatterFieldTests.Shoot(_camera, path);
                    foreach (var group in _groups) if (group.gameObject.activeInHierarchy) group.ForceLOD(level);
                    ScatterFieldTests.Shoot(_camera, Output + "forced.png");
                    Assert.IsTrue(File.ReadAllBytes(path).SequenceEqual(File.ReadAllBytes(Output + "forced.png")), path);
                }
            }
            var rt = new RenderTexture(1280, 720, 24);
            var pixel = new Texture2D(1, 1, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                _camera.targetTexture = rt;
                Global("_CosmiWind", new Vector4(1,1.5f,8,0));
                for (int i = 0; i < _groups.Count; i++)
                {
                    var group = _groups[i];
                    group.gameObject.SetActive(true);
                    group.transform.localPosition += new Vector3(0,0,(i/4)*4);
                }
                for (int copy = 1; copy <= 4; copy++)
                foreach (var group in _groups)
                {
                    var clone = Object.Instantiate(group, host);
                    clone.transform.localPosition += new Vector3((copy % 2 == 0 ? -1 : 1) * ((copy+1)/2)*18, 0, 0);
                }
                _camera.transform.position = new Vector3(0, 27, -37);
                _camera.transform.LookAt(new Vector3(0,1,10));
                _camera.fieldOfView = 55;
                var groups = host.GetComponentsInChildren<LODGroup>();
                Assert.AreEqual(115, groups.Length);
                foreach (int level in new[]{0, 1, -1})
                {
                    foreach (var group in groups) group.ForceLOD(level);
                    var times = new List<double>();
                    for (int frame=0; frame<80; frame++)
                    {
                        yield return null;
                        double start = Time.realtimeSinceStartupAsDouble;
                        _camera.Render();
                        RenderTexture.active = rt;
                        pixel.ReadPixels(new Rect(0,0,1,1),0,0);
                        if (frame>=20) times.Add((Time.realtimeSinceStartupAsDouble-start)*1000);
                        RenderTexture.active = previous;
                    }
                    Debug.Log($"AG01 draws {level} batches={UnityStats.batches} calls={UnityStats.drawCalls} triangles={UnityStats.triangles}");
                    times.Sort();
                    Debug.Log($"AG01 timing {level} p50={times[30]:F3} p95={times[56]:F3} ms");
                    ScatterFieldTests.Shoot(_camera, Output + "load-" + level + ".png");
                    _camera.targetTexture = rt;
                }
            }
            finally
            {
                _camera.targetTexture = null;
                RenderTexture.active = previous;
                Object.Destroy(rt);
                Object.Destroy(pixel);
            }
        }
    }
}
#endif
