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
        private readonly Material _darkMat;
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

            _rockMat = MakeMat(propsShader, fallback, new Color(0.42f, 0.40f, 0.37f), new Color(0.56f, 0.54f, 0.49f));
            _darkMat = MakeMat(propsShader, fallback, new Color(0.10f, 0.11f, 0.14f), new Color(0.14f, 0.16f, 0.20f));
            _limestoneMat = MakeMat(propsShader, fallback, new Color(0.80f, 0.77f, 0.68f), new Color(0.92f, 0.89f, 0.81f));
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

        private Material MakeMat(Shader props, Shader fallback, Color body, Color top, float glow = 0f)
        {
            Material m = props != null
                ? PlanetLook.SceneryMaterial(props, body, top, glow, 0f, 0.1f, 0f)
                : new Material(fallback) { color = body, enableInstancing = true };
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
            AddBox(go, "CaveLintel", new Vector3(0f, h + 0.7f, 0f), new Vector3(w, 1.4f, 3.6f), _rockMat, solid: true);
            AddBox(go, "CaveWallL", new Vector3(-w * 0.42f, h * 0.5f, 0f), new Vector3(1.6f, h + 1.2f, 3.8f), _rockMat, solid: true);
            AddBox(go, "CaveWallR", new Vector3(w * 0.42f, h * 0.5f, 0f), new Vector3(1.6f, h + 1.2f, 3.8f), _rockMat, solid: true);
            // Dark recessed interior backing wall (solid so ordinary cave mouth never drops players out of world).
            AddBox(go, "CaveShadowBack", new Vector3(0f, h * 0.5f, -1.9f), new Vector3(w * 0.78f, h + 0.5f, 0.8f), _darkMat, solid: true);
            // Flanking collapsed blocks for cavern_outer silhouette.
            AddBox(go, "CollapsedA", new Vector3(-w * 0.56f, 0.75f, 2.2f), new Vector3(1.8f, 1.5f, 1.6f), _rockMat, solid: true);
            AddBox(go, "CollapsedB", new Vector3(w * 0.52f, 0.6f, 2.4f), new Vector3(1.5f, 1.2f, 1.4f), _rockMat, solid: true);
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
            ramp.GetComponent<Renderer>().sharedMaterial = _limestoneMat;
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
            disc.GetComponent<Renderer>().sharedMaterial = mat;
            Object.Destroy(disc.GetComponent<Collider>());
        }

        private static GameObject AddBox(GameObject parent, string name, Vector3 localPos, Vector3 localScale, Material mat, bool solid)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent.transform, false);
            box.transform.localPosition = localPos;
            box.transform.localScale = localScale;
            box.GetComponent<Renderer>().sharedMaterial = mat;
            if (!solid) Object.Destroy(box.GetComponent<Collider>());
            return box;
        }
    }
}
