using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Presentation of the five seafloor underwater features (P3-23, docs/design/underwater.md#5):
    /// CoralReef, DeepSeaVent (bubble column + thermal plume), WhaleFall, Shipwreck (era-colored), and KelpForest.
    /// </summary>
    /// <remarks>Pure presentation: reads <see cref="UnderwaterLayout"/>; never writes rule state.</remarks>
    internal sealed class UnderwaterFeaturesView
    {
        private const float CullRadiusM = 200f;

        private sealed class Entry
        {
            public UnderwaterFeature Feature;
            public GameObject Root;
            public ParticleSystem ThermalJet;
        }

        private readonly Transform _root;
        private readonly List<Entry> _entries = new List<Entry>();
        private readonly List<Mesh> _meshes = new List<Mesh>();
        private readonly Material _coralMat;
        private readonly Material _ventMat;
        private readonly Material _whaleMat;
        private readonly Material _wreckMat;
        private readonly Material _chestMat;
        private readonly Material _kelpMat;
        private readonly Material _bubbleMat;
        private readonly Material _moteMat;

        /// <summary>Number of seafloor features instantiated (for tests).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        internal int FeatureCount => _entries.Count;

        /// <summary>Creates procedural meshes and emitters for <paramref name="layout"/> under <paramref name="parent"/>.</summary>
        /// <remarks>
        /// Pre: parent != null; layout != null; planet.IsValid; groundAltitude != null.
        /// Post: one visual entry per underwater feature.
        /// Side effects: creates GameObjects, meshes, materials, and particle systems.
        /// </remarks>
        internal UnderwaterFeaturesView(Transform parent, UnderwaterLayout layout, in PlanetConfig planet, Func<float3, float> groundAltitude)
        {
            Contract.Requires(parent != null && layout != null && groundAltitude != null, "parent, layout, groundAltitude required");
            Contract.Requires(planet.IsValid, "planet must be valid");

            _root = new GameObject("UnderwaterFeatures").transform;
            _root.SetParent(parent, false);

            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            Shader bubbleShader = Resources.Load<Shader>("Bubble") ?? unlit;
            Shader moteShader = Resources.Load<Shader>("WeatherMote") ?? unlit;

            _coralMat = new Material(lit) { color = new Color(0.95f, 0.36f, 0.48f) };
            _ventMat = new Material(lit) { color = new Color(0.24f, 0.22f, 0.25f) };
            _whaleMat = new Material(lit) { color = new Color(0.84f, 0.82f, 0.76f) };
            _wreckMat = new Material(lit) { color = new Color(0.42f, 0.30f, 0.20f) };
            _chestMat = new Material(lit) { color = new Color(0.86f, 0.68f, 0.22f) };
            _kelpMat = new Material(lit) { color = new Color(0.14f, 0.54f, 0.32f) };
            _bubbleMat = new Material(bubbleShader);
            _moteMat = new Material(moteShader);

            IReadOnlyList<UnderwaterFeature> features = layout.Features;
            for (int i = 0; i < features.Count; i++)
            {
                _entries.Add(BuildEntry(features[i], planet, groundAltitude));
            }
        }

        /// <summary>Updates culling and DeepSeaVent thermal eruption visuals for this frame.</summary>
        /// <remarks>Pre: planet.IsValid; nowMs &gt;= 0. Post: distant entries culled; vents animate phase. Side effects: toggles GameObjects &amp; particles.</remarks>
        internal void Sync(in PlanetConfig planet, float3 playerPos, long nowMs)
        {
            float3 playerDir = planet.ToDirection(playerPos);
            float minDot = math.cos(CullRadiusM / planet.Radius);

            for (int i = 0; i < _entries.Count; i++)
            {
                Entry e = _entries[i];
                bool visible = math.dot(e.Feature.Center, playerDir) >= minDot;
                if (e.Root.activeSelf != visible) e.Root.SetActive(visible);
                if (!visible || e.ThermalJet == null) continue;

                GeothermalPhase phase = UnderwaterRules.VentPhaseAt(e.Feature, nowMs, out _);
                var emission = e.ThermalJet.emission;
                emission.rateOverTime = phase == GeothermalPhase.Erupting ? 36f
                    : phase == GeothermalPhase.Warning ? 12f : 1f;
            }
        }

        /// <summary>Releases all owned meshes and materials.</summary>
        /// <remarks>Pre: none. Post: resources destroyed. Side effects: destroys Unity assets.</remarks>
        internal void Dispose()
        {
            for (int i = 0; i < _meshes.Count; i++)
            {
                if (_meshes[i] != null) Object.Destroy(_meshes[i]);
            }

            _meshes.Clear();
            _entries.Clear();
            Object.Destroy(_coralMat);
            Object.Destroy(_ventMat);
            Object.Destroy(_whaleMat);
            Object.Destroy(_wreckMat);
            Object.Destroy(_chestMat);
            Object.Destroy(_kelpMat);
            Object.Destroy(_bubbleMat);
            Object.Destroy(_moteMat);
        }

        private Entry BuildEntry(in UnderwaterFeature f, in PlanetConfig planet, Func<float3, float> groundAltitude)
        {
            var go = new GameObject("UW_" + f.Kind + "_" + f.Id);
            go.transform.SetParent(_root, false);
            float ground = groundAltitude(f.Center);
            go.transform.position = planet.ToWorld(f.Center, ground);
            go.transform.rotation = Quaternion.FromToRotation(Vector3.up, (Vector3)f.Center);

            ParticleSystem thermalJet = null;
            switch (f.Kind)
            {
                case UnderwaterFeatureKind.CoralReef:
                    BuildCoralCluster(go.transform, f.RadiusM);
                    break;
                case UnderwaterFeatureKind.DeepSeaVent:
                    BuildVentChimney(go.transform, out thermalJet);
                    break;
                case UnderwaterFeatureKind.WhaleFall:
                    BuildWhaleSkeleton(go.transform);
                    break;
                case UnderwaterFeatureKind.Shipwreck:
                    BuildShipwreckHull(go.transform);
                    break;
                case UnderwaterFeatureKind.KelpForest:
                    BuildKelpStalks(go.transform, f.RadiusM);
                    break;
            }

            return new Entry { Feature = f, Root = go, ThermalJet = thermalJet };
        }

        private void BuildCoralCluster(Transform parent, float radiusM)
        {
            int count = 6;
            for (int i = 0; i < count; i++)
            {
                float a = i * (2f * math.PI / count);
                float r = radiusM * (0.25f + 0.1f * (i % 3));
                var mound = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                mound.name = "Coral_" + i;
                Object.Destroy(mound.GetComponent<Collider>());
                mound.transform.SetParent(parent, false);
                mound.transform.localPosition = new Vector3(math.cos(a) * r, 0.55f, math.sin(a) * r);
                mound.transform.localScale = new Vector3(1.4f + (i % 3) * 0.4f, 1.1f + (i % 2) * 0.6f, 1.4f);
                mound.GetComponent<MeshRenderer>().sharedMaterial = _coralMat;
            }
        }

        private void BuildVentChimney(Transform parent, out ParticleSystem thermalJet)
        {
            var chimney = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            chimney.name = "Chimney";
            Object.Destroy(chimney.GetComponent<Collider>());
            chimney.transform.SetParent(parent, false);
            chimney.transform.localPosition = new Vector3(0f, 1.4f, 0f);
            chimney.transform.localScale = new Vector3(1.8f, 1.4f, 1.8f);
            chimney.GetComponent<MeshRenderer>().sharedMaterial = _ventMat;

            // Continuous oxygen-refill bubble column.
            var bubbleGo = new GameObject("OxygenBubbles");
            bubbleGo.transform.SetParent(parent, false);
            bubbleGo.transform.localPosition = new Vector3(0f, 2.4f, 0f);
            var bubbles = bubbleGo.AddComponent<ParticleSystem>();
            var bm = bubbles.main;
            bm.loop = true;
            bm.startColor = new Color(0.80f, 0.98f, 1f, 0.85f);
            bm.startSpeed = 2.6f;
            bm.startSize = 0.24f;
            bm.startLifetime = 3.2f;
            bm.maxParticles = 80;
            var be = bubbles.emission;
            be.rateOverTime = 16f;
            var br = bubbles.GetComponent<ParticleSystemRenderer>();
            br.sharedMaterial = _bubbleMat;
            br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // Periodic superheated thermal jet.
            var jetGo = new GameObject("ThermalJet");
            jetGo.transform.SetParent(parent, false);
            jetGo.transform.localPosition = new Vector3(0f, 2.6f, 0f);
            thermalJet = jetGo.AddComponent<ParticleSystem>();
            var jm = thermalJet.main;
            jm.loop = true;
            jm.startColor = new Color(1.0f, 0.46f, 0.14f, 0.82f);
            jm.startSpeed = 5.5f;
            jm.startSize = 0.55f;
            jm.startLifetime = 1.6f;
            jm.maxParticles = 64;
            var je = thermalJet.emission;
            je.rateOverTime = 1f;
            var jr = thermalJet.GetComponent<ParticleSystemRenderer>();
            jr.sharedMaterial = _moteMat;
            jr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private void BuildWhaleSkeleton(Transform parent)
        {
            var spine = GameObject.CreatePrimitive(PrimitiveType.Cube);
            spine.name = "Spine";
            Object.Destroy(spine.GetComponent<Collider>());
            spine.transform.SetParent(parent, false);
            spine.transform.localPosition = new Vector3(0f, 0.5f, 0f);
            spine.transform.localScale = new Vector3(0.6f, 0.5f, 9.0f);
            spine.GetComponent<MeshRenderer>().sharedMaterial = _whaleMat;

            for (int r = -3; r <= 3; r++)
            {
                var rib = GameObject.CreatePrimitive(PrimitiveType.Cube);
                rib.name = "Rib_" + (r + 3);
                Object.Destroy(rib.GetComponent<Collider>());
                rib.transform.SetParent(parent, false);
                rib.transform.localPosition = new Vector3(0f, 1.3f, r * 1.15f);
                rib.transform.localScale = new Vector3(3.4f - math.abs(r) * 0.35f, 0.25f, 0.25f);
                rib.GetComponent<MeshRenderer>().sharedMaterial = _whaleMat;
            }
        }

        private void BuildShipwreckHull(Transform parent)
        {
            var hull = GameObject.CreatePrimitive(PrimitiveType.Cube);
            hull.name = "Hull";
            Object.Destroy(hull.GetComponent<Collider>());
            hull.transform.SetParent(parent, false);
            hull.transform.localPosition = new Vector3(0f, 1.1f, 0f);
            hull.transform.localRotation = Quaternion.Euler(0f, 12f, 14f);
            hull.transform.localScale = new Vector3(3.4f, 2.0f, 9.5f);
            hull.GetComponent<MeshRenderer>().sharedMaterial = _wreckMat;

            var chest = GameObject.CreatePrimitive(PrimitiveType.Cube);
            chest.name = "SunkenChest";
            Object.Destroy(chest.GetComponent<Collider>());
            chest.transform.SetParent(parent, false);
            chest.transform.localPosition = new Vector3(1.8f, 0.45f, 2.2f);
            chest.transform.localScale = new Vector3(1.0f, 0.7f, 0.75f);
            chest.GetComponent<MeshRenderer>().sharedMaterial = _chestMat;
        }

        private void BuildKelpStalks(Transform parent, float radiusM)
        {
            int stalks = 10;
            for (int i = 0; i < stalks; i++)
            {
                float a = i * (2f * math.PI / stalks);
                float r = radiusM * (0.2f + 0.55f * ((i * 37) % 10) / 10f);
                var stalk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                stalk.name = "Kelp_" + i;
                Object.Destroy(stalk.GetComponent<Collider>());
                stalk.transform.SetParent(parent, false);
                stalk.transform.localPosition = new Vector3(math.cos(a) * r, 2.2f, math.sin(a) * r);
                stalk.transform.localScale = new Vector3(0.28f, 2.2f, 0.28f);
                stalk.GetComponent<MeshRenderer>().sharedMaterial = _kelpMat;
            }
        }
    }
}
