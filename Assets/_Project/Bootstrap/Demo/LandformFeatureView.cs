using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Presentation and solid Unity colliders for deterministic general-surface landform features
    /// planned by <see cref="SurfaceFeaturePlanner"/> (P3-45 cavern rock shelves, ordinary cave mouths,
    /// karst return ramps; P3-47 salt-crust ridges, brine pools, sea-ice floes, geothermal polynyas).
    /// </summary>
    /// <remarks>
    /// Pre: valid parent Transform, layout, and PlanetConfig.
    /// Post: builds meshes/colliders aligned with PlanetFrame; zero dungeon triggers; zero per-frame GC in Sync.
    /// Side effects: creates/destroys GameObjects, meshes, and shared materials under this view.
    /// </remarks>
    internal sealed class LandformFeatureView
    {
        private const float CullRadiusM = 260f;

        private sealed class Entry
        {
            public SurfaceFeature Feature;
            public GameObject Root;
        }

        private readonly Transform _root;
        private readonly List<Entry> _entries = new List<Entry>();
        private readonly List<Collider> _rockShelfColliders = new List<Collider>();
        private readonly List<Mesh> _meshes = new List<Mesh>();
        private readonly List<Material> _materials = new List<Material>();
        private readonly Material _rockMat;
        private readonly Material _limestoneMat;
        private readonly Material _saltMat;
        private readonly Material _brineMat;
        private readonly Material _seaIceMat;
        private readonly Material _polynyaMat;
        private readonly IAssetMeshProvider _assetOverrides;
        private readonly string _regionHint;
        private readonly string _eraHint;

        /// <summary>Number of instantiated surface feature GameObjects.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        internal int FeatureCount => _entries.Count;

        /// <summary>Active solid colliders belonging to cavern_outer <see cref="SurfaceFeatureKind.RockShelf"/> overhangs.</summary>
        /// <remarks>Pre: none. Post: non-null read-only list. Side effects: none.</remarks>
        internal IReadOnlyList<Collider> RockShelfColliders => _rockShelfColliders;

        /// <summary>Instantiates procedural meshes and colliders for all entries in <paramref name="layout"/>.</summary>
        /// <remarks>
        /// Pre: parent, layout, and groundAltitude non-null; planet.IsValid.
        /// Post: each feature placed on local ground (or sea level for coastal ice/polynyas) aligned to PlanetFrame.
        /// Side effects: creates Unity objects under parent.
        /// </remarks>
        internal LandformFeatureView(
            Transform parent,
            SurfaceFeatureLayout layout,
            in PlanetConfig planet,
            Func<float3, float> groundAltitude,
            float seaLevelM,
            Shader sceneryShader = null,
            Shader toonShader = null,
            IAssetMeshProvider assetOverrides = null,
            string regionHint = null,
            string eraHint = null)
        {
            Contract.Requires(parent != null && layout != null && groundAltitude != null, "parent, layout, and groundAltitude required");
            Contract.Requires(planet.IsValid, "planet must be valid");
            _assetOverrides = assetOverrides;
            _regionHint = regionHint;
            _eraHint = eraHint;

            _root = new GameObject("SurfaceLandformFeatures").transform;
            _root.SetParent(parent, false);

            Shader fallback = toonShader
                ?? Shader.Find("Cosmimera/ToonOutlined")
                ?? Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard");
            Shader propsShader = sceneryShader ?? Shader.Find("Cosmimera/ToonScenery");

            Color rockBase = new Color(0.42f, 0.40f, 0.37f);
            Color rockTop = new Color(0.56f, 0.54f, 0.49f);
            Color limeBase = new Color(0.80f, 0.77f, 0.68f);
            Color limeTop = new Color(0.92f, 0.89f, 0.81f);
            if (!string.IsNullOrEmpty(_regionHint))
            {
                Color planetRock = PlanetLook.RoadColor(_regionHint, true);
                Color planetGround = PlanetLook.GroundColor(_regionHint);
                rockBase = Color.Lerp(rockBase, planetRock, 0.55f);
                rockTop = Color.Lerp(rockTop, planetGround, 0.45f);
                limeBase = Color.Lerp(limeBase, planetRock, 0.30f);
                limeTop = Color.Lerp(limeTop, planetGround, 0.25f);
            }

            _rockMat = MakeMat(propsShader, fallback, rockBase, rockTop, stoneFinish: 3f);
            _limestoneMat = MakeMat(propsShader, fallback, limeBase, limeTop, stoneFinish: 1f);
            _saltMat = MakeMat(propsShader, fallback, new Color(0.93f, 0.91f, 0.85f), new Color(0.99f, 0.98f, 0.94f));
            _brineMat = MakeMat(propsShader, fallback, new Color(0.54f, 0.84f, 0.86f), new Color(0.76f, 0.94f, 0.95f));
            _seaIceMat = MakeMat(propsShader, fallback, new Color(0.78f, 0.90f, 0.97f), new Color(0.95f, 0.98f, 1.00f));
            _polynyaMat = MakeMat(propsShader, fallback, new Color(0.18f, 0.48f, 0.64f), new Color(0.42f, 0.82f, 0.90f), glow: 0.25f);

            IReadOnlyList<SurfaceFeature> features = layout.Features;
            for (int i = 0; i < features.Count; i++)
            {
                _entries.Add(BuildEntry(features[i], planet, groundAltitude, seaLevelM));
            }
        }

        /// <summary>Updates distance culling with zero GC allocations.</summary>
        /// <remarks>Pre: planet.IsValid. Post: distant features deactivated beyond <see cref="CullRadiusM"/>. Side effects: toggles GameObject active flags.</remarks>
        internal void Sync(in PlanetConfig planet, float3 playerPos, float timeSec)
        {
            float3 playerDir = planet.ToDirection(playerPos);
            float minDot = math.cos(CullRadiusM / planet.Radius);
            for (int i = 0; i < _entries.Count; i++)
            {
                Entry e = _entries[i];
                bool visible = math.dot(e.Feature.Center, playerDir) >= minDot;
                if (e.Root.activeSelf != visible)
                {
                    e.Root.SetActive(visible);
                }
            }
        }

        /// <summary>Destroys all owned meshes, materials, and GameObjects.</summary>
        /// <remarks>Pre: none. Post: resources freed. Side effects: destroys Unity objects.</remarks>
        internal void Dispose()
        {
            for (int i = 0; i < _meshes.Count; i++)
            {
                if (_meshes[i] != null) Object.Destroy(_meshes[i]);
            }

            _meshes.Clear();
            for (int i = 0; i < _materials.Count; i++)
            {
                if (_materials[i] != null) Object.Destroy(_materials[i]);
            }

            _materials.Clear();
            _rockShelfColliders.Clear();
            _entries.Clear();
            if (_root != null) Object.Destroy(_root.gameObject);
        }

        private Material MakeMat(Shader props, Shader fallback, Color body, Color top, float glow = 0f, float stoneFinish = 0f)
        {
            Material m = props != null
                ? PlanetLook.SceneryMaterial(props, body, top, glow > 0f ? 0.5f : 0.65f, 0f, 0f, glow)
                : new Material(fallback) { color = body, enableInstancing = true };
            if (props != null && stoneFinish > 0f) m.SetFloat("_StoneFinish", stoneFinish);
            _materials.Add(m);
            return m;
        }

        private Entry BuildEntry(in SurfaceFeature f, in PlanetConfig planet, Func<float3, float> groundAltitude, float seaLevelM)
        {
            bool atSea = f.Kind == SurfaceFeatureKind.SeaIceFloe || f.Kind == SurfaceFeatureKind.GeothermalPolynya;
            float alt = atSea ? seaLevelM : groundAltitude(f.Center);
            float3 pos = planet.ToWorld(f.Center, alt);
            float3 fwd = f.Facing - f.Center * math.dot(f.Facing, f.Center);
            fwd = math.lengthsq(fwd) > 1e-6f ? math.normalize(fwd) : PlanetFrame.FromUp(f.Center).North;
            Quaternion rot = Quaternion.LookRotation((Vector3)fwd, (Vector3)f.Center);

            var go = new GameObject($"SF_{f.Kind}_{f.Id}");
            go.transform.SetParent(_root, false);
            go.transform.SetPositionAndRotation(new Vector3(pos.x, pos.y, pos.z), rot);

            if (_assetOverrides != null)
            {
                GameObject modVisual = null;
                GameObject modLod1 = null;
                FloraRocksModularKit.TryAssembleLandform(
                    _assetOverrides,
                    "landform_" + f.Kind,
                    _regionHint,
                    _eraHint,
                    new FloraRocksTintPalette(Color.white, Color.white, Color.white, Color.black),
                    go.transform,
                    out modVisual,
                    out modLod1);
            }

            switch (f.Kind)
            {
                case SurfaceFeatureKind.RockShelf:
                    BuildRockShelf(go, f);
                    break;
                case SurfaceFeatureKind.OrdinaryCaveMouth:
                    BuildOrdinaryCaveMouth(go, f);
                    break;
                case SurfaceFeatureKind.KarstReturnRamp:
                    BuildKarstReturnRamp(go, f);
                    break;
                case SurfaceFeatureKind.SaltCrustRidge:
                    BuildSaltCrustRidge(go, f);
                    break;
                case SurfaceFeatureKind.BrinePool:
                    BuildFlatPool(go, f, _brineMat, 0.08f);
                    break;
                case SurfaceFeatureKind.SeaIceFloe:
                    BuildSeaIceFloe(go, f);
                    break;
                case SurfaceFeatureKind.GeothermalPolynya:
                    BuildFlatPool(go, f, _polynyaMat, 0.06f);
                    break;
            }

            return new Entry { Feature = f, Root = go };
        }

        private void BuildRockShelf(GameObject go, in SurfaceFeature f)
        {
            float w = f.RadiusM * 2f;
            float len = math.max(5f, f.LengthM);
            float clearH = math.max(2.9f, f.HeightM);
            float thick = 1.25f;

            // Overhead rock slab leaving a clear walkable corridor beneath.
            GameObject roof = AddBox(go, "ShelfRoof", new Vector3(0f, clearH + thick * 0.5f, 0f),
                new Vector3(w, thick, len), _rockMat, solid: true);
            _rockShelfColliders.Add(roof.GetComponent<Collider>());

            // Flanking support pillars outside the center corridor.
            float pillarX = w * 0.42f;
            GameObject left = AddBox(go, "ShelfPillarL", new Vector3(-pillarX, clearH * 0.5f, 0f),
                new Vector3(1.4f, clearH + 1.0f, len * 0.72f), _rockMat, solid: true);
            GameObject right = AddBox(go, "ShelfPillarR", new Vector3(pillarX, clearH * 0.5f, 0f),
                new Vector3(1.4f, clearH + 1.0f, len * 0.72f), _rockMat, solid: true);
            _rockShelfColliders.Add(left.GetComponent<Collider>());
            _rockShelfColliders.Add(right.GetComponent<Collider>());
        }

        private void BuildOrdinaryCaveMouth(GameObject go, in SurfaceFeature f)
        {
            // Arch framing a shadowed recess. Explicitly NO dungeon trigger or portal component.
            float w = f.RadiusM * 2f;
            float h = math.max(3.6f, f.HeightM);
            void Solid(string name, Vector3 position, Vector3 size)
            {
                var block = new GameObject(name);
                block.transform.SetParent(go.transform, false);
                block.transform.localPosition = position;
                block.AddComponent<BoxCollider>().size = size;
            }

            Solid("CaveLintel", new Vector3(0f, h + 0.7f, 0f), new Vector3(w, 1.4f, 3.6f));
            Solid("CaveWallL", new Vector3(-w * 0.42f, h * 0.5f, 0f), new Vector3(1.6f, h + 1.2f, 3.8f));
            Solid("CaveWallR", new Vector3(w * 0.42f, h * 0.5f, 0f), new Vector3(1.6f, h + 1.2f, 3.8f));
            // Dark recessed interior backing wall (solid so ordinary cave mouth never drops players out of world).
            Solid("CaveShadowBack", new Vector3(0f, h * 0.5f, -1.9f), new Vector3(w * 0.78f, h + 0.5f, 0.8f));
            // Flanking collapsed blocks for cavern_outer silhouette.
            Solid("CollapsedA", new Vector3(-w * 0.56f, 0.75f, 2.2f), new Vector3(1.8f, 1.5f, 1.6f));
            Solid("CollapsedB", new Vector3(w * 0.52f, 0.6f, 2.4f), new Vector3(1.5f, 1.2f, 1.4f));

            Mesh mesh = CaveRock(w, h);
            _meshes.Add(mesh);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _rockMat;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }

        // Follow the collision envelope with broken stone courses. Bake skylight loss into
        // the inner rings so the throat stays shaded even beyond the shadow cascade.
        internal static Mesh CaveRock(float w, float h)
        {
            var geo = new ArchitectureMeshes.Geo();
            int Vertex(float3 p, Color c) => geo.Part.Add(p, c, float2.zero);
            var profile = new (float x, float y, float chip)[]
            {
                (-1, -0.48f, 0.24f), (-1, 0.18f, -0.08f), (-0.96f, 0.32f, 0.15f),
                (-1, 0.68f, -0.12f), (-0.82f, 0.91f, 0.25f), (-0.5f, 1, -0.17f),
                (-0.14f, 0.97f, 0.14f), (0.26f, 1.04f, -0.09f), (0.56f, 1, 0.23f),
                (0.87f, 0.89f, -0.13f), (1, 0.58f, 0.16f), (0.96f, 0.45f, -0.1f),
                (1, 0.19f, 0.22f), (1, -0.48f, -0.12f)
            };
            int Ring(float radius, float height, float z, Color tint, float relief)
            {
                int start = geo.Part.P.Count;
                foreach (var (x, y, chip) in profile)
                {
                    float offset = chip * relief;
                    float3 p = new float3(x * (radius + offset), y * (height - offset), z + offset);
                    int v = Vertex(p, tint);
                    if (v == start || start == 0) continue;
                    int prev = v - profile.Length;
                    // Profile runs clockwise from the left foot. Courses run from rear to throat.
                    geo.Quad(prev - 1, v - 1, v, prev, float3.zero, 0.94f + chip);
                }
                return start;
            }

            void Cap(int start, float z, Color tint, float facing)
            {
                int core = Vertex(new float3(-0.35f, h * 0.32f, z), tint);
                for (int i = 0; i < profile.Length; i++)
                    geo.Tri(start + i, start + (i + 1) % profile.Length, core, new float3(0, 0, facing));
            }

            float r = w * 0.42f - 0.8f;
            int rear = Ring(w * 0.48f, h + 1.1f, -2.28f, new Color(0.46f, 0.48f, 0.58f), 0.7f);
            Ring(w * 0.54f, h + 1.62f, -0.6f, new Color(0.81f, 0.75f, 0.72f), 1.8f);
            Ring(w * 0.51f, h + 1.42f, 1.36f, new Color(1.24f, 1.08f, 0.86f), 1.6f);
            Ring(r + 0.65f, h + 0.45f, 2.08f, new Color(0.88f, 0.74f, 0.66f), 1.3f);
            Ring(r + 0.38f, h + 0.31f, 1.96f, new Color(1.19f, 1.03f, 0.78f), 1.2f);
            Ring(r + 0.34f, h + 0.25f, 1.91f, new Color(0.38f, 0.29f, 0.34f), 1.1f);
            Ring(r, h, 1.62f, new Color(0.56f, 0.65f, 0.76f), 0.6f);
            Ring(r + 0.05f, h, 0.17f, new Color(0.12f, 0.39f, 0.46f), 0.6f);
            Ring(r, h, -0.26f, new Color(0.08f, 0.15f, 0.26f), 0.5f);
            int throat = Ring(r * 0.81f, h * 0.85f, -1.49f, new Color(0.045f, 0.086f, 0.16f), 0.6f);
            Cap(throat, -2.05f, new Color(0.005f, 0.009f, 0.024f), 1);
            Cap(rear, -2.65f, new Color(0.84f, 0.72f, 0.58f), -1);

            // Tilt the mineral tips away from the path. Use the same draw as the fallen rock.
            void Spire(float3 foot, float radius, float height, float lean, Color tip)
            {
                int apex = Vertex(foot + new float3(lean, height, 0.12f), tip);
                for (int i = 0; i < 6; i++)
                {
                    math.sincos(i * math.PI / 3f, out float x, out float z);
                    float3 edge = new float3(x, 0, z) * radius;
                    Vertex(foot + edge, new Color(0.20f, 0.18f, 0.26f));
                    Vertex(foot + edge * 0.84f + new float3(lean * 0.6f, height * (0.72f + x * 0.11f), 0), tip);
                }
                for (int i = 0; i < 6; i++)
                {
                    int a = apex + 1 + i * 2;
                    int b = apex + 1 + (i + 1) % 6 * 2;
                    float3 outward = geo.Part.P[a] + geo.Part.P[b] - foot * 2f;
                    geo.Quad(a, b, b + 1, a + 1, outward, i % 2 == 0 ? 0.66f : 1f);
                    geo.Tri(a + 1, b + 1, apex, new float3(0, 1, 0));
                }
            }

            var stone = new Color(1.16f, 0.96f, 0.81f);
            var quartz = new Color(0.36f, 1.12f, 1.29f);
            Spire(new float3(-w * 0.41f, -1.6f, -1.93f), 1.52f, h + 2.38f, 0.54f, stone);
            Spire(new float3(w * 0.36f, -1.6f, -1.88f), 1.84f, h + 1.86f, -0.56f, stone);
            Spire(new float3(-w * 0.56f, -0.85f, 2.2f), 1.19f, 2.64f, 0.32f, stone);
            Spire(new float3(w * 0.52f, -0.85f, 2.4f), 1.02f, 2.29f, -0.21f, stone);
            Spire(new float3(-r - 0.52f, -0.6f, 2.18f), 0.38f, 3.37f, -0.32f, quartz);
            Spire(new float3(-r - 0.39f, -0.6f, 2.45f), 0.26f, 2.3f, 0.25f, quartz);
            Spire(new float3(r + 0.55f, -0.5f, 2.57f), 0.27f, 1.75f, 0.27f, quartz);

            var data = new SceneryMeshes.MeshData();
            data.EmitFaceted(geo.Part, 0, 0.98f, null);
            return data.ToMesh("SpringCave");
        }

        private void BuildKarstReturnRamp(GameObject go, in SurfaceFeature f)
        {
            float w = math.max(4.5f, f.RadiusM * 2f);
            float len = math.max(10f, f.LengthM);
            float rise = math.max(2.2f, f.HeightM);
            float slopeRad = math.atan2(rise, len);
            float hyp = math.sqrt(len * len + rise * rise);

            var ramp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ramp.name = "KarstRampDeck";
            ramp.transform.SetParent(go.transform, false);
            ramp.transform.localPosition = new Vector3(0f, rise * 0.5f - 0.15f, 0f);
            ramp.transform.localRotation = Quaternion.Euler(-math.degrees(slopeRad), 0f, 0f);
            ramp.transform.localScale = new Vector3(w, 0.6f, hyp);
            var renderer = ramp.GetComponent<Renderer>();
            renderer.sharedMaterial = _limestoneMat;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }

        private void BuildSaltCrustRidge(GameObject go, in SurfaceFeature f)
        {
            float w = math.max(3.6f, f.RadiusM * 2f);
            float len = math.max(7f, f.LengthM);
            AddBox(go, "SaltRidgePlate", new Vector3(0f, 0.12f, 0f), new Vector3(w, 0.45f, len), _saltMat, solid: true);
        }

        private void BuildSeaIceFloe(GameObject go, in SurfaceFeature f)
        {
            float d = f.RadiusM * 2f;
            AddBox(go, "SeaIcePlate", new Vector3(0f, 0.12f, 0f), new Vector3(d, 0.55f, d * 0.86f), _seaIceMat, solid: true);
            AddBox(go, "PressureRidge", new Vector3(0f, 0.55f, -d * 0.2f), new Vector3(d * 0.72f, 0.65f, 0.9f), _saltMat, solid: true);
        }

        private static void BuildFlatPool(GameObject go, in SurfaceFeature f, Material mat, float thickness)
        {
            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = f.Kind == SurfaceFeatureKind.BrinePool ? "BrineBasin" : "PolynyaWater";
            disc.transform.SetParent(go.transform, false);
            disc.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            disc.transform.localScale = new Vector3(f.RadiusM * 2f, thickness, f.RadiusM * 2f);
            var renderer = disc.GetComponent<Renderer>();
            renderer.sharedMaterial = mat;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            Object.Destroy(disc.GetComponent<Collider>());
        }

        private static GameObject AddBox(GameObject parent, string name, Vector3 localPos, Vector3 localScale, Material mat, bool solid)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent.transform, false);
            box.transform.localPosition = localPos;
            box.transform.localScale = localScale;
            var renderer = box.GetComponent<Renderer>();
            renderer.sharedMaterial = mat;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            if (!solid) Object.Destroy(box.GetComponent<Collider>());
            return box;
        }
    }
}
