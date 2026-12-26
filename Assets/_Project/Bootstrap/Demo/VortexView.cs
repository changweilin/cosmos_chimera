using System;
using System.Collections.Generic;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;


namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Presentation of the small wind vortices near the player (weather.md#風向): rotating helical wind-ribbon funnels,
    /// swirling cloud/water-vapor mist with an upper collar and ground-scour skirt, high-orbit tangential wind streaks,
    /// and orbiting 3D natural &amp; man-made debris fragments. Cyclones are drawn by the sky and cloud shaders, not here.
    /// </summary>
    /// <remarks>
    /// Pre: Sync from the main thread once per tick. Post: at most <see cref="Pool"/> vortices, nearest first.
    /// Side effects: creates and owns meshes, materials and particle systems under its root; Dispose destroys assets.
    /// </remarks>
    internal sealed class VortexView
    {
        internal const int Pool = 4;

        private sealed class Slot
        {
            public Transform Root;
            public Transform FunnelOuter;
            public Transform FunnelInner;
            public MeshFilter OuterFilter;
            public MeshFilter InnerFilter;
            public MeshRenderer OuterRenderer;
            public MeshRenderer InnerRenderer;
            public ParticleSystem VaporColumn;
            public ParticleSystem GroundSkirt;
            public ParticleSystem WindStreaks;
            public ParticleSystem NaturalDebris;
            public ParticleSystem ManmadeDebris;
            public VortexKind Kind;
            public bool Configured;
            public float OuterAngle;
            public float InnerAngle;
        }

        private readonly Transform _root;
        private readonly Material _vaporMat;
        private readonly Material _streakMat;
        private readonly Material _debrisMat;
        private readonly Material _tornadoRibbonOuterMat;
        private readonly Material _tornadoRibbonInnerMat;
        private readonly Material _dustRibbonMat;
        private readonly Material _eddyRibbonMat;
        private readonly MaterialPropertyBlock _vaporMpb = new MaterialPropertyBlock();

        private readonly Mesh _tornadoOuterMesh;
        private readonly Mesh _tornadoInnerMesh;
        private readonly Mesh _dustOuterMesh;
        private readonly Mesh _dustInnerMesh;
        private readonly Mesh _eddyOuterMesh;
        private readonly Mesh _eddyInnerMesh;

        private readonly Mesh[] _naturalMeshes;
        private readonly Mesh[] _manmadeMeshes;

        private readonly Slot[] _slots = new Slot[Pool];
        private readonly List<int> _order = new List<int>();
        private readonly float3[] _centers = new float3[WindField.MaxVortices * 4];
        private float _lastSyncTime = -1f;


        internal VortexView(Transform parent)
        {
            Shader moteShader = Resources.Load<Shader>("WeatherMote") ?? Shader.Find("Universal Render Pipeline/Unlit");
            Shader ribbonShader = Resources.Load<Shader>("WindVortex") ?? moteShader;
            Shader debrisShader = Resources.Load<Shader>("DebrisMote") ?? Shader.Find("Universal Render Pipeline/Unlit");

            _vaporMat = new Material(moteShader) { enableInstancing = true };
            _streakMat = new Material(moteShader) { enableInstancing = true };
            _debrisMat = new Material(debrisShader) { enableInstancing = true };
            if (_debrisMat.HasProperty("_BaseColor")) _debrisMat.SetColor("_BaseColor", Color.white);
            if (_debrisMat.HasProperty("_Emissive")) _debrisMat.SetFloat("_Emissive", 0.08f);

            _tornadoRibbonOuterMat = MakeRibbonMaterial(ribbonShader,
                new Color(0.84f, 0.94f, 1.00f, 0.78f), new Color(1.00f, 1.00f, 1.00f, 1.00f), 1.8f, 5.5f, 0.68f);
            _tornadoRibbonInnerMat = MakeRibbonMaterial(ribbonShader,
                new Color(0.62f, 0.80f, 0.92f, 0.72f), new Color(0.92f, 0.98f, 1.00f, 0.95f), 2.5f, 7.0f, 0.54f);
            _dustRibbonMat = MakeRibbonMaterial(ribbonShader,
                new Color(0.88f, 0.78f, 0.60f, 0.72f), new Color(1.00f, 0.96f, 0.86f, 0.92f), 2.2f, 5.0f, 0.58f);
            _eddyRibbonMat = MakeRibbonMaterial(ribbonShader,
                new Color(0.86f, 0.96f, 0.98f, 0.64f), new Color(1.00f, 1.00f, 1.00f, 0.92f), 1.4f, 4.0f, 0.50f);

            _vaporMpb.SetFloat("_Precipitation", -1f);

            // Normalized helical wind-ribbon funnels (unit base radius, scaled per vortex CoreM in Sync).
            _tornadoOuterMesh = BuildHelicalFunnel("VortexFunnel_Tornado_Outer", 7, 3.2f, 24f, 0.55f, 3.1f, 0.42f, 28, 0.82f);
            _tornadoInnerMesh = BuildHelicalFunnel("VortexFunnel_Tornado_Inner", 5, 3.8f, 22f, 0.34f, 1.85f, 0.30f, 24, 0.62f);
            _dustOuterMesh = BuildHelicalFunnel("VortexFunnel_DustDevil_Outer", 5, 3.4f, 12f, 0.48f, 1.55f, 0.32f, 22, 0.74f);
            _dustInnerMesh = BuildHelicalFunnel("VortexFunnel_DustDevil_Inner", 4, 4.0f, 10f, 0.28f, 0.95f, 0.22f, 18, 0.55f);
            _eddyOuterMesh = BuildHelicalFunnel("VortexFunnel_Eddy_Outer", 4, 1.8f, 2.2f, 0.9f, 1.8f, 0.28f, 18, 0.64f);
            _eddyInnerMesh = BuildHelicalFunnel("VortexFunnel_Eddy_Inner", 3, 2.2f, 1.6f, 0.45f, 1.25f, 0.20f, 14, 0.50f);

            _naturalMeshes = new[]
            {
                BuildFoldedLeafMesh(),
                BuildTwigBranchMesh(),
                BuildRockClodMesh(),
            };
            _manmadeMeshes = new[]
            {
                BuildWoodPlankMesh(),
                BuildRoofShingleMesh(),
                BuildCrateScrapMesh(),
            };

            _root = new GameObject("Wind vortices").transform;
            _root.SetParent(parent, false);
            for (int i = 0; i < Pool; i++)
            {
                _slots[i] = CreateSlot(i);
            }
        }


        internal void Dispose()
        {
            Object.Destroy(_vaporMat);
            Object.Destroy(_streakMat);
            Object.Destroy(_debrisMat);
            Object.Destroy(_tornadoRibbonOuterMat);
            Object.Destroy(_tornadoRibbonInnerMat);
            Object.Destroy(_dustRibbonMat);
            Object.Destroy(_eddyRibbonMat);

            Object.Destroy(_tornadoOuterMesh);
            Object.Destroy(_tornadoInnerMesh);
            Object.Destroy(_dustOuterMesh);
            Object.Destroy(_dustInnerMesh);
            Object.Destroy(_eddyOuterMesh);
            Object.Destroy(_eddyInnerMesh);

            foreach (Mesh m in _naturalMeshes) Object.Destroy(m);
            foreach (Mesh m in _manmadeMeshes) Object.Destroy(m);
        }


        /// <summary>Places a vortex rig on each nearest dust devil, tornado or eddy within reach.</summary>
        /// <remarks>
        /// Pre: vortices from WeatherService.VorticesAround; ground gives altitude (m) of a direction.
        /// Post: slots beyond the live vortices stop emitting and hide funnels. Side effects: transforms, meshes and emission.
        /// </remarks>
        internal void Sync(IReadOnlyList<WindVortex> vortices, in PlanetConfig planet, Vector3 player,
            Func<float3, float> ground)
        {
            float now = Time.time;
            float dt = _lastSyncTime < 0f ? 0.05f : Mathf.Clamp(now - _lastSyncTime, 0f, 0.2f);
            _lastSyncTime = now;

            _order.Clear();
            float3 p = player;
            for (int i = 0; i < vortices.Count && i < _centers.Length; i++)
            {
                if (vortices[i].Kind == VortexKind.Cyclone || vortices[i].PeakPermille < 60) continue;
                _centers[i] = planet.ToWorld(vortices[i].Center, 0f);
                _order.Add(i);
            }


            // Nearest first: insertion sort over a handful of entries, no comparer allocation.
            for (int a = 1; a < _order.Count; a++)
            {
                int key = _order[a];
                float d = math.distancesq(_centers[key], p);
                int b = a - 1;
                while (b >= 0 && math.distancesq(_centers[_order[b]], p) > d)
                {
                    _order[b + 1] = _order[b];
                    b--;
                }


                _order[b + 1] = key;
            }


            for (int slotIdx = 0; slotIdx < Pool; slotIdx++)
            {
                Slot s = _slots[slotIdx];
                if (slotIdx >= _order.Count)
                {
                    s.OuterRenderer.enabled = false;
                    s.InnerRenderer.enabled = false;
                    StopIfEmitting(s.VaporColumn);
                    StopIfEmitting(s.GroundSkirt);
                    StopIfEmitting(s.WindStreaks);
                    StopIfEmitting(s.NaturalDebris);
                    StopIfEmitting(s.ManmadeDebris);
                    continue;
                }


                WindVortex v = vortices[_order[slotIdx]];
                float3 up = v.Center;
                float3 foot = planet.ToWorld(up, ground(up));
                PlanetFrame frame = PlanetFrame.FromUp(up);
                s.Root.SetPositionAndRotation(foot, Quaternion.LookRotation(frame.North, frame.Up));

                bool reconfig = !s.Configured || s.Kind != v.Kind;
                if (reconfig)
                {
                    ConfigureSlotKind(s, v.Kind);
                    s.Kind = v.Kind;
                    s.Configured = true;
                }

                float peak = v.PeakPermille / 1000f;
                float scaleXZ = math.max(0.6f, v.CoreM * (v.Kind == VortexKind.Tornado ? 0.58f : v.Kind == VortexKind.DustDevil ? 0.65f : 0.72f));
                s.FunnelOuter.localScale = new Vector3(scaleXZ, 1f, scaleXZ);
                s.FunnelInner.localScale = new Vector3(scaleXZ, 1f, scaleXZ);

                float spinDegPerSec = v.Spin * (v.Kind == VortexKind.Tornado ? 195f : v.Kind == VortexKind.DustDevil ? 240f : 95f) * (0.65f + 0.55f * peak);
                s.OuterAngle += spinDegPerSec * dt;
                s.InnerAngle += spinDegPerSec * 1.42f * dt;
                s.FunnelOuter.localRotation = Quaternion.Euler(0f, s.OuterAngle, 0f);
                s.FunnelInner.localRotation = Quaternion.Euler(0f, s.InnerAngle, 0f);
                s.OuterRenderer.enabled = true;
                s.InnerRenderer.enabled = true;

                DriveParticles(s, v, peak);
                PlayIfStopped(s.VaporColumn);
                PlayIfStopped(s.GroundSkirt);
                PlayIfStopped(s.WindStreaks);
                PlayIfStopped(s.NaturalDebris);
                PlayIfStopped(s.ManmadeDebris);
            }
        }


        private Slot CreateSlot(int index)
        {
            var root = new GameObject("Vortex " + index).transform;
            root.SetParent(_root, false);

            var s = new Slot { Root = root };

            // Keep first 3 child ParticleSystems on the rig so WindCaptureTests finds liveParticles cleanly.
            s.VaporColumn = MakeParticle("VaporColumn", root, _vaporMat, 220, true);
            s.GroundSkirt = MakeParticle("GroundSkirt", root, _vaporMat, 120, true);
            s.WindStreaks = MakeParticle("WindStreaks", root, _streakMat, 200, false);
            var sr = s.WindStreaks.GetComponent<ParticleSystemRenderer>();
            sr.renderMode = ParticleSystemRenderMode.Stretch;
            sr.velocityScale = 0.14f;
            sr.lengthScale = 1.6f;

            s.NaturalDebris = MakeDebrisParticle("NaturalDebris", root, _debrisMat, _naturalMeshes, 90);
            s.ManmadeDebris = MakeDebrisParticle("ManmadeDebris", root, _debrisMat, _manmadeMeshes, 60);

            var outerGo = new GameObject("FunnelOuter");
            outerGo.transform.SetParent(root, false);
            s.FunnelOuter = outerGo.transform;
            s.OuterFilter = outerGo.AddComponent<MeshFilter>();
            s.OuterRenderer = outerGo.AddComponent<MeshRenderer>();
            s.OuterRenderer.shadowCastingMode = ShadowCastingMode.Off;
            s.OuterRenderer.receiveShadows = false;
            s.OuterRenderer.enabled = false;

            var innerGo = new GameObject("FunnelInner");
            innerGo.transform.SetParent(root, false);
            s.FunnelInner = innerGo.transform;
            s.InnerFilter = innerGo.AddComponent<MeshFilter>();
            s.InnerRenderer = innerGo.AddComponent<MeshRenderer>();
            s.InnerRenderer.shadowCastingMode = ShadowCastingMode.Off;
            s.InnerRenderer.receiveShadows = false;
            s.InnerRenderer.enabled = false;

            return s;
        }


        private ParticleSystem MakeParticle(string name, Transform parent, Material mat, int maxParticles, bool curlVapor)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.maxParticles = maxParticles;
            main.startSpeed = 0f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.rotation = new Vector3(90f, 0f, 0f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = curlVapor ? 0.65f : 0.28f;
            noise.frequency = 0.55f;

            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.16f), new GradientAlphaKey(0.82f, 0.66f), new GradientAlphaKey(0f, 1f) });
            fade.color = g;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = mat;
            if (curlVapor) psr.SetPropertyBlock(_vaporMpb);
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            return ps;
        }


        private static ParticleSystem MakeDebrisParticle(string name, Transform parent, Material mat, Mesh[] meshes, int maxParticles)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.maxParticles = maxParticles;
            main.startSpeed = 0f;
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, 2f * math.PI);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, 2f * math.PI);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, 2f * math.PI);

            var spin = ps.rotationOverLifetime;
            spin.enabled = true;
            spin.separateAxes = true;
            spin.x = new ParticleSystem.MinMaxCurve(-8f, 8f);
            spin.y = new ParticleSystem.MinMaxCurve(-7f, 7f);
            spin.z = new ParticleSystem.MinMaxCurve(-9f, 9f);

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radiusThickness = 0.25f;
            shape.rotation = new Vector3(90f, 0f, 0f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.40f), new Keyframe(0.14f, 1.0f), new Keyframe(0.84f, 0.96f), new Keyframe(1f, 0.0f)));

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = mat;
            psr.renderMode = ParticleSystemRenderMode.Mesh;
            psr.SetMeshes(meshes);
            psr.alignment = ParticleSystemRenderSpace.Local;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            return ps;
        }


        private void ConfigureSlotKind(Slot s, VortexKind kind)
        {
            switch (kind)
            {
                case VortexKind.Tornado:
                    s.OuterFilter.sharedMesh = _tornadoOuterMesh;
                    s.InnerFilter.sharedMesh = _tornadoInnerMesh;
                    s.OuterRenderer.sharedMaterial = _tornadoRibbonOuterMat;
                    s.InnerRenderer.sharedMaterial = _tornadoRibbonInnerMat;

                    // Swirling cloud/water vapor flaring outward into an upper storm-cloud collar.
                    SetMain(s.VaporColumn, 3.0f, 4.4f, 1.8f, 3.6f,
                        new Color(0.84f, 0.93f, 0.99f, 0.46f), new Color(0.97f, 0.99f, 1.00f, 0.56f));
                    SetSizeCurve(s.VaporColumn, new AnimationCurve(
                        new Keyframe(0.0f, 0.55f), new Keyframe(0.45f, 1.05f), new Keyframe(0.85f, 1.95f), new Keyframe(1.0f, 2.75f)));

                    SetMain(s.GroundSkirt, 1.4f, 2.2f, 1.2f, 2.4f,
                        new Color(0.82f, 0.91f, 0.97f, 0.44f), new Color(0.76f, 0.72f, 0.64f, 0.40f));
                    SetSizeCurve(s.GroundSkirt, AnimationCurve.Linear(0f, 0.8f, 1f, 2.1f));

                    SetMain(s.WindStreaks, 2.0f, 3.2f, 0.24f, 0.48f,
                        new Color(0.92f, 0.98f, 1.00f, 0.88f), new Color(0.68f, 0.88f, 1.00f, 0.76f));
                    SetSizeCurve(s.WindStreaks, AnimationCurve.Linear(0f, 0.7f, 1f, 1.2f));

                    SetMain(s.NaturalDebris, 3.2f, 4.8f, 0.45f, 1.05f, Color.white, new Color(0.92f, 0.94f, 0.88f));
                    SetMain(s.ManmadeDebris, 3.4f, 5.0f, 0.58f, 1.32f, Color.white, new Color(0.96f, 0.90f, 0.84f));
                    break;

                case VortexKind.DustDevil:
                    s.OuterFilter.sharedMesh = _dustOuterMesh;
                    s.InnerFilter.sharedMesh = _dustInnerMesh;
                    s.OuterRenderer.sharedMaterial = _dustRibbonMat;
                    s.InnerRenderer.sharedMaterial = _dustRibbonMat;

                    SetMain(s.VaporColumn, 1.9f, 2.9f, 0.65f, 1.35f,
                        new Color(0.90f, 0.82f, 0.68f, 0.42f), new Color(0.96f, 0.92f, 0.84f, 0.36f));
                    SetSizeCurve(s.VaporColumn, AnimationCurve.Linear(0f, 0.6f, 1f, 1.85f));

                    SetMain(s.GroundSkirt, 1.0f, 1.6f, 0.55f, 1.15f,
                        new Color(0.84f, 0.72f, 0.54f, 0.44f), new Color(0.94f, 0.86f, 0.72f, 0.36f));
                    SetSizeCurve(s.GroundSkirt, AnimationCurve.Linear(0f, 0.7f, 1f, 1.8f));

                    SetMain(s.WindStreaks, 1.4f, 2.2f, 0.14f, 0.28f,
                        new Color(1.00f, 0.96f, 0.86f, 0.80f), new Color(0.88f, 0.76f, 0.56f, 0.68f));
                    SetSizeCurve(s.WindStreaks, AnimationCurve.Linear(0f, 0.7f, 1f, 1.1f));

                    SetMain(s.NaturalDebris, 1.8f, 2.8f, 0.28f, 0.62f, Color.white, new Color(0.92f, 0.88f, 0.78f));
                    SetMain(s.ManmadeDebris, 1.8f, 2.8f, 0.30f, 0.66f, Color.white, new Color(0.92f, 0.84f, 0.74f));
                    break;

                default:
                    s.OuterFilter.sharedMesh = _eddyOuterMesh;
                    s.InnerFilter.sharedMesh = _eddyInnerMesh;
                    s.OuterRenderer.sharedMaterial = _eddyRibbonMat;
                    s.InnerRenderer.sharedMaterial = _eddyRibbonMat;

                    SetMain(s.VaporColumn, 1.6f, 2.6f, 0.38f, 0.78f,
                        new Color(0.88f, 0.97f, 1.00f, 0.34f), new Color(0.96f, 1.00f, 1.00f, 0.28f));
                    SetSizeCurve(s.VaporColumn, AnimationCurve.Linear(0f, 0.7f, 1f, 1.3f));

                    SetMain(s.GroundSkirt, 1.2f, 2.0f, 0.32f, 0.68f,
                        new Color(0.86f, 0.96f, 0.98f, 0.28f), new Color(0.95f, 0.99f, 1.00f, 0.22f));
                    SetSizeCurve(s.GroundSkirt, AnimationCurve.Linear(0f, 0.6f, 1f, 1.4f));

                    SetMain(s.WindStreaks, 1.4f, 2.4f, 0.08f, 0.16f,
                        new Color(0.94f, 1.00f, 1.00f, 0.72f), new Color(0.76f, 0.94f, 0.98f, 0.60f));
                    SetSizeCurve(s.WindStreaks, AnimationCurve.Constant(0f, 1f, 1f));

                    SetMain(s.NaturalDebris, 2.2f, 3.6f, 0.20f, 0.42f, Color.white, new Color(0.90f, 0.96f, 0.84f));
                    SetMain(s.ManmadeDebris, 2.0f, 3.0f, 0.22f, 0.36f, Color.white, new Color(0.92f, 0.88f, 0.82f));
                    break;
            }
        }


        private static void DriveParticles(Slot s, in WindVortex v, float peak)
        {
            float spin = v.Spin;
            switch (v.Kind)
            {
                case VortexKind.Tornado:
                    SetMotion(s.VaporColumn, v.CoreM * 0.70f, spin * (3.8f + 2.0f * peak), 1.4f, 3.0f, 5.4f, 7.6f, 38f * peak);
                    SetMotion(s.GroundSkirt, v.CoreM * 1.15f, spin * (4.6f + 2.0f * peak), 1.8f, 3.4f, 0.4f, 1.6f, 28f * peak);
                    // High tangential orbitalY dominates vel.y so wind streaks coil horizontally around the funnel.
                    SetMotion(s.WindStreaks, v.CoreM * 0.95f, spin * (6.2f + 2.8f * peak), 0.7f, 1.8f, 4.8f, 6.8f, 46f * peak);
                    SetMotion(s.NaturalDebris, v.CoreM * 1.15f, spin * (4.2f + 2.2f * peak), 0.85f, 2.15f, 4.2f, 6.8f, 22f * peak);
                    SetMotion(s.ManmadeDebris, v.CoreM * 1.35f, spin * (3.4f + 1.8f * peak), 0.75f, 1.95f, 3.4f, 5.8f, 13f * peak);
                    break;

                case VortexKind.DustDevil:
                    SetMotion(s.VaporColumn, v.CoreM * 0.65f, spin * (4.8f + 2.5f * peak), 0.4f, 1.0f, 2.6f, 4.8f, 28f * peak);
                    SetMotion(s.GroundSkirt, v.CoreM * 1.05f, spin * (5.2f + 2.4f * peak), 0.7f, 1.4f, 0.3f, 1.2f, 22f * peak);
                    SetMotion(s.WindStreaks, v.CoreM * 0.82f, spin * (7.8f + 3.2f * peak), 0.25f, 0.8f, 2.8f, 4.4f, 34f * peak);
                    SetMotion(s.NaturalDebris, v.CoreM * 0.95f, spin * (5.2f + 2.2f * peak), 0.3f, 0.9f, 2.2f, 4.2f, 16f * peak);
                    SetMotion(s.ManmadeDebris, v.CoreM * 1.1f, spin * (4.4f + 1.8f * peak), 0.3f, 0.8f, 1.8f, 3.2f, 4f * peak);
                    break;

                default:
                    SetMotion(s.VaporColumn, v.CoreM * 1.25f, spin * 1.6f, 0.1f, 0.4f, 0.25f, 0.8f, 10f * peak);
                    SetMotion(s.GroundSkirt, v.CoreM * 1.45f, spin * 1.8f, 0.2f, 0.6f, 0.1f, 0.45f, 9f * peak);
                    SetMotion(s.WindStreaks, v.CoreM * 1.35f, spin * 2.8f, 0.05f, 0.3f, 0.25f, 0.7f, 18f * peak);
                    SetMotion(s.NaturalDebris, v.CoreM * 1.35f, spin * 2.0f, 0.0f, 0.4f, 0.2f, 0.8f, 12f * peak);
                    SetMotion(s.ManmadeDebris, v.CoreM * 1.4f, spin * 1.6f, 0.0f, 0.3f, 0.1f, 0.4f, 0f);
                    break;
            }
        }


        private static void SetMain(ParticleSystem ps, float lifeMin, float lifeMax, float sizeMin, float sizeMax, Color cA, Color cB)
        {
            var m = ps.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            m.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            m.startColor = new ParticleSystem.MinMaxGradient(cA, cB);
        }


        private static void SetSizeCurve(ParticleSystem ps, AnimationCurve curve)
        {
            var s = ps.sizeOverLifetime;
            s.enabled = true;
            s.size = new ParticleSystem.MinMaxCurve(1f, curve);
        }


        private static void SetMotion(ParticleSystem ps, float radius, float orbY, float radMin, float radMax,
            float upMin, float upMax, float rate)
        {
            // All velocityOverLifetime curves use TwoConstants so Unity never rejects mixed curve modes.
            var shape = ps.shape;
            shape.radius = radius;
            var vel = ps.velocityOverLifetime;
            vel.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.y = new ParticleSystem.MinMaxCurve(upMin, upMax);
            vel.radial = new ParticleSystem.MinMaxCurve(radMin, radMax);
            vel.orbitalX = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.orbitalY = new ParticleSystem.MinMaxCurve(orbY, orbY);
            vel.orbitalZ = new ParticleSystem.MinMaxCurve(0f, 0f);
            var emission = ps.emission;
            emission.rateOverTime = rate;
        }


        private static void StopIfEmitting(ParticleSystem ps)
        {
            if (ps.isEmitting) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }


        private static void PlayIfStopped(ParticleSystem ps)
        {
            if (!ps.isEmitting) ps.Play(true);
        }


        private static Material MakeRibbonMaterial(Shader shader, Color baseCol, Color hiCol, float scroll, float freq, float opacity)
        {
            var m = new Material(shader) { enableInstancing = true };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseCol);
            if (m.HasProperty("_HighlightColor")) m.SetColor("_HighlightColor", hiCol);
            if (m.HasProperty("_ScrollSpeed")) m.SetFloat("_ScrollSpeed", scroll);
            if (m.HasProperty("_StreakFreq")) m.SetFloat("_StreakFreq", freq);
            if (m.HasProperty("_Opacity")) m.SetFloat("_Opacity", opacity);
            return m;
        }


        // Builds intertwined helical wind-stream ribbons flaring from baseR up to topR.
        private static Mesh BuildHelicalFunnel(string name, int ribbons, float turns, float heightM, float baseR,
            float topR, float widthBase, int segs, float peakAlpha)
        {
            var verts = new List<Vector3>(ribbons * (segs + 1) * 2);
            var uvs = new List<Vector2>(ribbons * (segs + 1) * 2);
            var cols = new List<Color>(ribbons * (segs + 1) * 2);
            var tris = new List<int>(ribbons * segs * 6);

            for (int r = 0; r < ribbons; r++)
            {
                float startA = r * (2f * math.PI / ribbons);
                float rTurns = turns * (0.88f + 0.24f * ((r % 3) / 2f));
                float rWidth = widthBase * (0.75f + 0.45f * ((r % 2) == 0 ? 1f : 0.45f));
                float rTopScale = 0.85f + 0.30f * ((r % 3) / 2f);
                int first = verts.Count;

                for (int i = 0; i <= segs; i++)
                {
                    float t = i / (float)segs;
                    float y = t * heightM;
                    // Concave funnel profile: narrow waist at bottom, graceful bell flare meeting the cloud collar.
                    float radius = math.lerp(baseR, topR * rTopScale, math.pow(t, 1.38f));
                    float angle = startA + t * rTurns * 2f * math.PI;
                    float ca = math.cos(angle), sa = math.sin(angle);
                    Vector3 center = new Vector3(ca * radius, y, sa * radius);

                    float bandH = rWidth * math.lerp(0.65f, 1.75f, t);
                    float edgeA = math.smoothstep(0f, 0.14f, t) * (1f - math.smoothstep(0.76f, 1.0f, t)) * peakAlpha;
                    float tint = 0.88f + 0.12f * t;
                    var c = new Color(tint, math.min(1f, tint + 0.03f), 1f, edgeA);

                    verts.Add(center + new Vector3(-ca * bandH * 0.12f, -bandH, -sa * bandH * 0.12f));
                    verts.Add(center + new Vector3(ca * bandH * 0.12f, bandH, sa * bandH * 0.12f));
                    uvs.Add(new Vector2(t, 0f));
                    uvs.Add(new Vector2(t, 1f));
                    cols.Add(c);
                    cols.Add(c);
                }

                for (int i = 0; i < segs; i++)
                {
                    int a = first + i * 2;
                    tris.Add(a);
                    tris.Add(a + 1);
                    tris.Add(a + 2);
                    tris.Add(a + 1);
                    tris.Add(a + 3);
                    tris.Add(a + 2);
                }
            }

            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh.UploadMeshData(false);
            return mesh;
        }


        private static Mesh BuildFoldedLeafMesh()
        {
            var m = new Mesh { name = "VortexLeaf" };
            m.vertices = new[]
            {
                new Vector3(-0.50f, 0.0f, 0.00f),
                new Vector3(-0.18f, 0.30f, 0.08f),
                new Vector3( 0.18f, 0.34f, 0.10f),
                new Vector3( 0.50f, 0.00f, 0.02f),
                new Vector3( 0.18f, -0.32f, 0.08f),
                new Vector3(-0.18f, -0.28f, 0.06f),
                new Vector3( 0.00f, 0.00f, -0.05f),
            };
            // ParticleSystemRenderer reads mesh colors as UNorm8 (Color32), not Float32 (Color).
            Color32 gA = new Color32(82, 168, 56, 255);
            Color32 gB = new Color32(143, 204, 71, 255);
            m.colors32 = new[] { gA, gB, gB, gA, gB, gA, gA };
            m.triangles = new[] { 6, 0, 1, 6, 1, 2, 6, 2, 3, 6, 3, 4, 6, 4, 5, 6, 5, 0 };
            m.RecalculateNormals();
            m.UploadMeshData(false);
            return m;
        }


        internal static Mesh BuildTwigBranchMesh()
        {
            var m = new Mesh { name = "VortexTwig" };
            Vector3[] v =
            {
                // Main shaft
                new Vector3(-0.75f, -0.06f, -0.06f), new Vector3(-0.75f,  0.06f, -0.06f),
                new Vector3(-0.75f,  0.06f,  0.06f), new Vector3(-0.75f, -0.06f,  0.06f),
                new Vector3( 0.75f, -0.04f, -0.04f), new Vector3( 0.75f,  0.04f, -0.04f),
                new Vector3( 0.75f,  0.04f,  0.04f), new Vector3( 0.75f, -0.04f,  0.04f),
                // Forked side twig
                new Vector3( 0.12f,  0.03f, -0.03f), new Vector3( 0.12f,  0.03f,  0.03f),
                new Vector3( 0.48f,  0.34f,  0.00f),
            };
            Color32 bark = new Color32(107, 71, 41, 255);
            Color32 barkHi = new Color32(143, 102, 61, 255);
            m.vertices = v;
            m.colors32 = new[] { bark, barkHi, barkHi, bark, bark, barkHi, barkHi, bark, bark, bark, barkHi };
            m.triangles = new[]
            {
                0, 1, 5, 0, 5, 4,  1, 2, 6, 1, 6, 5,  2, 3, 7, 2, 7, 6,  3, 0, 4, 3, 4, 7,
                0, 3, 2, 0, 2, 1,  4, 5, 6, 4, 6, 7,
                8, 9, 10, 8, 10, 9,
            };
            m.RecalculateNormals();
            m.UploadMeshData(false);
            return m;
        }


        private static Mesh BuildRockClodMesh()
        {
            var m = new Mesh { name = "VortexRock" };
            m.vertices = new[]
            {
                new Vector3( 0.00f,  0.34f,  0.02f),
                new Vector3( 0.34f,  0.08f,  0.14f),
                new Vector3( 0.14f,  0.10f, -0.32f),
                new Vector3(-0.30f,  0.06f, -0.14f),
                new Vector3(-0.18f,  0.12f,  0.30f),
                new Vector3( 0.04f, -0.30f, -0.04f),
            };
            Color32 d = new Color32(92, 89, 87, 255);
            Color32 l = new Color32(143, 138, 128, 255);
            m.colors32 = new[] { l, l, d, d, l, d };
            m.triangles = new[]
            {
                0, 2, 1, 0, 3, 2, 0, 4, 3, 0, 1, 4,
                5, 1, 2, 5, 2, 3, 5, 3, 4, 5, 4, 1,
            };
            m.RecalculateNormals();
            m.UploadMeshData(false);
            return m;
        }


        internal static Mesh BuildWoodPlankMesh()
        {
            var m = new Mesh { name = "VortexPlank" };
            m.vertices = new[]
            {
                new Vector3(-0.78f, -0.05f, -0.22f), new Vector3( 0.78f, -0.05f, -0.22f),
                new Vector3( 0.78f,  0.05f, -0.22f), new Vector3(-0.78f,  0.05f, -0.22f),
                new Vector3(-0.78f, -0.05f,  0.22f), new Vector3( 0.78f, -0.05f,  0.22f),
                new Vector3( 0.78f,  0.05f,  0.22f), new Vector3(-0.78f,  0.05f,  0.22f),
            };
            Color32 wA = new Color32(158, 107, 61, 255);
            Color32 wB = new Color32(194, 138, 82, 255);
            m.colors32 = new[] { wA, wA, wB, wB, wA, wA, wB, wB };
            m.triangles = new[]
            {
                0, 2, 1, 0, 3, 2,  4, 5, 6, 4, 6, 7,
                3, 6, 2, 3, 7, 6,  0, 1, 5, 0, 5, 4,
                0, 4, 7, 0, 7, 3,  1, 2, 6, 1, 6, 5,
            };
            m.RecalculateNormals();
            m.UploadMeshData(false);
            return m;
        }


        internal static Mesh BuildRoofShingleMesh()
        {
            var m = new Mesh { name = "VortexShingle" };
            m.vertices = new[]
            {
                new Vector3(-0.42f, -0.04f, -0.34f), new Vector3( 0.42f, -0.04f, -0.34f),
                new Vector3( 0.38f,  0.06f, -0.34f), new Vector3(-0.38f,  0.06f, -0.34f),
                new Vector3(-0.42f, -0.04f,  0.34f), new Vector3( 0.42f, -0.04f,  0.34f),
                new Vector3( 0.32f,  0.14f,  0.34f), new Vector3(-0.32f,  0.14f,  0.34f),
            };
            Color32 tA = new Color32(173, 77, 56, 255);
            Color32 tB = new Color32(214, 107, 77, 255);
            m.colors32 = new[] { tA, tA, tB, tB, tA, tA, tB, tB };
            m.triangles = new[]
            {
                0, 2, 1, 0, 3, 2,  4, 5, 6, 4, 6, 7,
                3, 6, 2, 3, 7, 6,  0, 1, 5, 0, 5, 4,
                0, 4, 7, 0, 7, 3,  1, 2, 6, 1, 6, 5,
            };
            m.RecalculateNormals();
            m.UploadMeshData(false);
            return m;
        }


        private static Mesh BuildCrateScrapMesh()
        {
            var m = new Mesh { name = "VortexScrap" };
            m.vertices = new[]
            {
                new Vector3(-0.36f, -0.28f, -0.04f), new Vector3( 0.36f, -0.28f, -0.04f),
                new Vector3( 0.30f,  0.30f, -0.04f), new Vector3(-0.36f,  0.22f, -0.04f),
                new Vector3(-0.36f, -0.28f,  0.04f), new Vector3( 0.36f, -0.28f,  0.04f),
                new Vector3( 0.30f,  0.30f,  0.04f), new Vector3(-0.36f,  0.22f,  0.04f),
            };
            Color32 sA = new Color32(128, 143, 158, 255);
            Color32 sB = new Color32(184, 199, 214, 255);
            m.colors32 = new[] { sA, sA, sB, sB, sA, sA, sB, sB };
            m.triangles = new[]
            {
                0, 2, 1, 0, 3, 2,  4, 5, 6, 4, 6, 7,
                3, 6, 2, 3, 7, 6,  0, 1, 5, 0, 5, 4,
                0, 4, 7, 0, 7, 3,  1, 2, 6, 1, 6, 5,
            };
            m.RecalculateNormals();
            m.UploadMeshData(false);
            return m;
        }
    }
}
