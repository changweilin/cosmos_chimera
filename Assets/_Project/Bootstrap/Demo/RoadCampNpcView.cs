using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Presentation of road travelers and wilderness camp NPCs (P3-18): procedural NPC meshes, stride animation,
    /// and camp props (tent + campfire ring).
    /// </summary>
    /// <remarks>
    /// Pre: Configure once with valid config, data, groundAltitude, and shader.
    /// Post: one figure root per RoadCampNpc and one camp root per RoadCampSite; culled beyond DrawDistanceM.
    /// Side effects: creates GameObjects, meshes and materials under this component; destroys them on OnDestroy.
    /// </remarks>
    public sealed class RoadCampNpcView : MonoBehaviour
    {
        private const float SinkM = 0.03f;
        private const float DrawDistanceM = PopulaceView.DrawDistanceM;

        private readonly List<GameObject> _npcRoots = new List<GameObject>();
        private readonly List<Renderer> _npcRenderers = new List<Renderer>();
        private readonly List<ResidentStride> _strides = new List<ResidentStride>();
        private readonly List<float3> _lastDirs = new List<float3>();
        private readonly List<UnityEngine.Object> _owned = new List<UnityEngine.Object>();
        private PlanetConfig _config;
        private RunRoadCampNpcs _data;
        private Func<float3, float> _groundAltitude;
        private Func<float3> _focus;
        private long _lastNowMs = -1;

        /// <summary>NPC figure roots in <see cref="RunRoadCampNpcs.Npcs"/> order.</summary>
        /// <remarks>Pre: none. Post: non-null. Side effects: none.</remarks>
        public IReadOnlyList<GameObject> Npcs => _npcRoots;

        /// <summary>Builds all road travelers, camp NPCs, and wilderness camp tents/campfires.</summary>
        /// <remarks>
        /// Pre: config valid; data, groundAltitude, shader non-null; called once.
        /// Post: Npcs.Count == data.Npcs.Count.
        /// Side effects: allocates GameObjects, meshes, materials.
        /// </remarks>
        public void Configure(
            in PlanetConfig config,
            RunRoadCampNpcs data,
            Func<float3, float> groundAltitude,
            Shader shader,
            Shader sceneryShader,
            string planetTypeId,
            ulong seed,
            Func<float3> focus = null)
        {
            Contract.Requires(config.IsValid, "config must be valid");
            Contract.Requires(data != null && groundAltitude != null && shader != null, "data, groundAltitude and shader required");
            Contract.Requires(_npcRoots.Count == 0, "Configure must be called once");

            _config = config;
            _data = data;
            _groundAltitude = groundAltitude;
            _focus = focus;

            Material[] materials = sceneryShader != null
                ? new[]
                {
                    Own(PlanetLook.NpcBodyMaterial(shader)),
                    Own(PlanetLook.SceneryMaterial(sceneryShader, Color.white, Color.white, 0f, 0f, 0f, 1.2f)),
                    Own(PlanetLook.OutlineHullMaterial(shader, NpcMeshes.OutlineColor, NpcMeshes.OutlineWidthM,
                        NpcMeshes.OutlineDepthBiasM, NpcMeshes.OutlinePerMetre, fromVertexColor: true)),
                }
                : new[]
                {
                    Own(PlanetLook.NpcMaterial(shader, Color.white)),
                    Own(PlanetLook.CreatureMaterial(shader, new Color(1f, 0.9f, 0.6f), 0f)),
                };

            Material tentMat = Own(PlanetLook.CreatureMaterial(shader, new Color(0.76f, 0.63f, 0.45f), 0f));
            Material fireMat = Own(PlanetLook.CreatureMaterial(shader, new Color(1f, 0.56f, 0.14f), 0f));
            Material stoneMat = Own(PlanetLook.CreatureMaterial(shader, new Color(0.42f, 0.42f, 0.45f), 0f));

            // Build camp sites (tent + campfire stone ring).
            for (int c = 0; c < data.Camps.Count; c++)
            {
                RoadCampSite camp = data.Camps[c];
                float alt = groundAltitude(camp.Center);
                float3 world = config.ToWorld(camp.Center, alt - SinkM);
                var campRoot = new GameObject($"WildernessCamp_{c}");
                campRoot.transform.SetParent(transform, false);
                campRoot.transform.SetPositionAndRotation(
                    new Vector3(world.x, world.y, world.z),
                    Quaternion.LookRotation((Vector3)camp.Facing, (Vector3)camp.Center));

                GameObject fire = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(fire.GetComponent<Collider>());
                fire.name = "Campfire";
                fire.transform.SetParent(campRoot.transform, false);
                fire.transform.localPosition = new Vector3(0f, 0.25f, 0f);
                fire.transform.localScale = new Vector3(0.55f, 0.45f, 0.55f);
                fire.GetComponent<Renderer>().sharedMaterial = fireMat;

                GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(ring.GetComponent<Collider>());
                ring.name = "FireRing";
                ring.transform.SetParent(campRoot.transform, false);
                ring.transform.localPosition = new Vector3(0f, 0.08f, 0f);
                ring.transform.localScale = new Vector3(1.1f, 0.08f, 1.1f);
                ring.GetComponent<Renderer>().sharedMaterial = stoneMat;

                GameObject tent = GameObject.CreatePrimitive(PrimitiveType.Cube);
                tent.name = "CampTent";
                tent.transform.SetParent(campRoot.transform, false);
                tent.transform.localPosition = new Vector3(0f, 0.9f, -2.6f);
                tent.transform.localScale = new Vector3(2.4f, 1.8f, 2.2f);
                tent.GetComponent<Renderer>().sharedMaterial = tentMat;
            }

            // Build road travelers and camp NPCs.
            for (int i = 0; i < data.Npcs.Count; i++)
            {
                RoadCampNpc npc = data.Npcs[i];
                NpcSpec spec = NpcMeshes.SpecForTrialMaster(npc.Seed ^ seed);
                var root = new GameObject($"RoadCampNpc_{npc.Kind}_{i}");
                root.transform.SetParent(transform, false);
                Mesh mesh = NpcMeshes.Build(spec, root.transform, out ResidentStride stride, outline: sceneryShader != null);
                stride.SetRole(npc.Role);
                _owned.Add(mesh);

                var renderer = root.AddComponent<SkinnedMeshRenderer>();
                renderer.sharedMesh = mesh;
                renderer.bones = stride.Bones;
                renderer.rootBone = root.transform;
                Bounds bounds = mesh.bounds;
                bounds.Expand(new Vector3(stride.LegLength * 0.6f, stride.LegLength * 0.4f, stride.LegLength));
                renderer.localBounds = bounds;
                renderer.sharedMaterials = materials;

                float height = NpcMeshes.HeightM(spec);
                var capsule = root.AddComponent<CapsuleCollider>();
                capsule.radius = PopulacePlanner.BodyRadiusM;
                capsule.height = math.max(height, PopulacePlanner.BodyRadiusM * 2f);
                capsule.center = new Vector3(0f, capsule.height * 0.5f, 0f);

                float alt = groundAltitude(npc.HomeDirection);
                float3 world = config.ToWorld(npc.HomeDirection, alt - SinkM);
                root.transform.SetPositionAndRotation(
                    new Vector3(world.x, world.y, world.z),
                    Quaternion.LookRotation((Vector3)npc.Facing, (Vector3)npc.HomeDirection));

                _npcRoots.Add(root);
                _npcRenderers.Add(renderer);
                _strides.Add(stride);
                _lastDirs.Add(npc.HomeDirection);
            }
        }

        /// <summary>Advances road travelers and updates culling/animations for simulation time <paramref name="nowMs"/>.</summary>
        /// <remarks>Pre: nowMs &gt;= 0; dt &gt;= 0. Post: visible NPC transforms match rule poses. Side effects: moves transforms.</remarks>
        public void Sync(long nowMs, float dt)
        {
            if (_data == null || _npcRoots.Count == 0)
            {
                return;
            }

            float3 focus = _focus != null ? _focus() : float3.zero;
            bool hasFocus = _focus != null;
            float maxDistSq = DrawDistanceM * DrawDistanceM;
            bool timeAdvanced = _lastNowMs != nowMs;
            _lastNowMs = nowMs;

            for (int i = 0; i < _npcRoots.Count; i++)
            {
                GameObject root = _npcRoots[i];
                if (root == null) continue;

                _data.SamplePose(i, nowMs, out float3 dir, out float3 facing);
                float3 approxWorld = dir * _config.Radius;
                bool visible = !hasFocus || math.distancesq(approxWorld, focus) <= maxDistSq;
                if (_npcRenderers[i].enabled != visible)
                {
                    _npcRenderers[i].enabled = visible;
                }

                if (!visible) continue;

                float movedM = 0f;
                if (timeAdvanced)
                {
                    movedM = math.distance(_lastDirs[i], dir) * _config.Radius;
                    _lastDirs[i] = dir;
                    float alt = _groundAltitude(dir);
                    float3 world = _config.ToWorld(dir, alt - SinkM);
                    root.transform.SetPositionAndRotation(
                        new Vector3(world.x, world.y, world.z),
                        Quaternion.LookRotation((Vector3)facing, (Vector3)dir));
                }

                float speed = dt > 1e-4f ? movedM / dt : 0f;
                _strides[i].Tick(speed, dt, true);
            }
        }

        /// <summary>Returns the nearest visible road/camp NPC index within <paramref name="maxRadiusM"/>, or -1.</summary>
        /// <remarks>Pre: maxRadiusM &gt; 0. Post: -1 or valid index in Npcs. Side effects: none.</remarks>
        public int NearestNpcIndex(Vector3 worldPos, float maxRadiusM)
        {
            Contract.Requires(maxRadiusM > 0f, "maxRadiusM must be > 0");
            float bestSq = maxRadiusM * maxRadiusM;
            int best = -1;
            for (int i = 0; i < _npcRoots.Count; i++)
            {
                if (_npcRoots[i] == null || !_npcRenderers[i].enabled) continue;
                float dSq = (_npcRoots[i].transform.position - worldPos).sqrMagnitude;
                if (dSq <= bestSq)
                {
                    bestSq = dSq;
                    best = i;
                }
            }

            return best;
        }

        /// <summary>Faces NPC <paramref name="index"/> toward <paramref name="targetWorldPos"/> and triggers a talk gesture.</summary>
        /// <remarks>Pre: valid index. Post: NPC faces target and plays gesture. Side effects: rotates transform.</remarks>
        public void TriggerTalk(int index, Vector3 targetWorldPos)
        {
            if (index < 0 || index >= _npcRoots.Count || _npcRoots[index] == null) return;
            _strides[index].TriggerAction(NpcAction.TalkGesture, 1.5f);
            float3 up = _config.ToDirection((float3)_npcRoots[index].transform.position);
            float3 toPlayer = (float3)targetWorldPos - (float3)_npcRoots[index].transform.position;
            float3 tangent = toPlayer - up * math.dot(toPlayer, up);
            if (math.lengthsq(tangent) > 1e-6f)
            {
                _npcRoots[index].transform.rotation = Quaternion.LookRotation((Vector3)math.normalize(tangent), (Vector3)up);
            }
        }

        private T Own<T>(T obj) where T : UnityEngine.Object
        {
            _owned.Add(obj);
            return obj;
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _owned.Count; i++)
            {
                if (_owned[i] != null) Destroy(_owned[i]);
            }

            _owned.Clear();
        }
    }
}
