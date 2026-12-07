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
    /// D0 presentation of <see cref="RunTrainers"/> (P3-32): one standing/wandering procedural figure per outdoor
    /// trainer, shaped by <see cref="NpcMeshes.SpecForTrainer"/> using its borrowed <see cref="RunTrainer.PropRole"/>.
    /// REQ: docs/design/trainer-battles.md#外觀佔位.
    /// </summary>
    /// <remarks>
    /// Pre: Configure once.
    /// Post: Trainers.Count == trainers.Trainers.Count. Each root holds one SkinnedMeshRenderer with stride bones
    ///       and one CapsuleCollider; figures beyond <see cref="DrawDistanceM"/> from focus hide renderers while
    ///       colliders stay active.
    /// Side effects: creates GameObjects, meshes and materials under this component and destroys them with it.
    /// </remarks>
    public sealed class TrainerView : MonoBehaviour
    {
        /// <summary>Distance from the focus beyond which a trainer figure is not drawn (m).</summary>
        /// <remarks>Pre: none. Post: constant &gt; 0. Side effects: none.</remarks>
        public const float DrawDistanceM = 140f;

        // Soles sink slightly so feet do not hover over interpolated terrain triangles.
        private const float SinkM = 0.03f;
        private const float CullEveryS = 0.25f;
        private const float TurnRateRadS = 7.5f;

        private readonly List<GameObject> _roots = new List<GameObject>();
        private readonly List<Renderer> _renderers = new List<Renderer>();
        private readonly List<ResidentStride> _strides = new List<ResidentStride>();
        private readonly List<Mesh> _meshes = new List<Mesh>();
        private readonly List<Material> _materials = new List<Material>();
        private readonly List<bool> _needsSync = new List<bool>();
        private readonly List<float3> _visualFacing = new List<float3>();
        private readonly List<float3> _targetFacing = new List<float3>();
        private readonly List<float> _pendingDist = new List<float>();
        private readonly List<float> _moveSpeed = new List<float>();
        private readonly List<Vector3> _visualLagWorld = new List<Vector3>();
        private readonly List<Vector3?> _lookTargets = new List<Vector3?>();
        private PlanetConfig _config;
        private RunTrainers _trainers;
        private Func<float3, float> _groundAltitude;
        private Func<float3> _focus;
        private int _syncedStepVersion = -1;
        private float _cullCooldown;

        /// <summary>Created trainer root GameObjects, in <see cref="RunTrainers.Trainers"/> order.</summary>
        /// <remarks>Pre: none. Post: read-only, non-null. Side effects: none.</remarks>
        public IReadOnlyList<GameObject> Trainers => _roots;

        /// <summary>Builds every wandering trainer figure for <paramref name="trainers"/>.</summary>
        /// <remarks>
        /// Pre: config valid; trainers, groundAltitude and shader non-null; called once.
        /// Post: Trainers.Count == trainers.Trainers.Count.
        /// Side effects: allocates child GameObjects, skinned meshes and materials; evaluates groundAltitude.
        /// </remarks>
        public void Configure(in PlanetConfig config, RunTrainers trainers, Func<float3, float> groundAltitude,
            Shader shader, Shader sceneryShader = null, string planetTypeId = null, ulong seed = 0,
            Func<float3> focus = null)
        {
            Contract.Requires(config.IsValid, "config must be valid");
            Contract.Requires(trainers != null && groundAltitude != null && shader != null,
                "trainers, groundAltitude and shader are required");
            Contract.Requires(_roots.Count == 0, "Configure must be called once");

            _config = config;
            _trainers = trainers;
            _groundAltitude = groundAltitude;
            _focus = focus;
            _syncedStepVersion = trainers.StepVersion;

            ArchPlanetStyle style = ArchitectureMeshes.PlanetStyleFor(planetTypeId, seed);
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

            for (int i = 0; i < trainers.Trainers.Count; i++)
            {
                RunTrainer t = trainers.Trainers[i];
                NpcSpec spec = NpcMeshes.SpecForTrainer(t, style.Tradition, style.Era, seed);
                float3 dir = trainers.CurrentDirection(i);
                float3 facing = trainers.CurrentFacing(i);
                float alt = groundAltitude(dir);
                float3 world = config.ToWorld(dir, alt - SinkM);

                var root = new GameObject($"Trainer_{i}_{t.ProfessionId}");
                root.transform.SetParent(transform, false);
                root.transform.SetPositionAndRotation(new Vector3(world.x, world.y, world.z),
                    Quaternion.LookRotation((Vector3)facing, (Vector3)dir));

                Mesh mesh = NpcMeshes.Build(spec, root.transform, out ResidentStride stride);
                if (sceneryShader != null)
                {
                    NpcMeshes.AddOutlineHull(mesh);
                }

                var renderer = root.AddComponent<SkinnedMeshRenderer>();
                renderer.sharedMesh = mesh;
                renderer.bones = stride.Bones;
                renderer.rootBone = root.transform;
                Bounds bounds = mesh.bounds;
                bounds.Expand(new Vector3(stride.LegLength * 0.6f, stride.LegLength * 0.4f, stride.LegLength));
                renderer.localBounds = bounds;
                renderer.sharedMaterials = materials;

                stride.PreviousDirection = dir;
                _meshes.Add(mesh);
                _renderers.Add(renderer);
                _strides.Add(stride);
                _needsSync.Add(false);
                _visualFacing.Add(facing);
                _targetFacing.Add(facing);
                _pendingDist.Add(0f);
                _moveSpeed.Add(0f);
                _visualLagWorld.Add(Vector3.zero);
                _lookTargets.Add(null);

                float height = NpcMeshes.HeightM(spec);
                var capsule = root.AddComponent<CapsuleCollider>();
                capsule.radius = PopulacePlanner.BodyRadiusM;
                capsule.height = math.max(height, PopulacePlanner.BodyRadiusM * 2f);
                capsule.center = new Vector3(0f, capsule.height * 0.5f, 0f);
                _roots.Add(root);
            }
        }

        internal void SetTrainerPose(int index, NpcPoseMode mode)
        {
            if (index >= 0 && index < _strides.Count)
            {
                _strides[index].SetPoseMode(mode);
            }
        }

        internal void TriggerTrainerAction(int index, NpcAction action, float durationSec = 0f)
        {
            if (index >= 0 && index < _strides.Count)
            {
                _strides[index].TriggerAction(action, durationSec);
            }
        }

        internal void SetTrainerLookTarget(int index, Vector3? worldTarget)
        {
            if (index >= 0 && index < _lookTargets.Count)
            {
                _lookTargets[index] = worldTarget;
            }
        }

        /// <summary>Synchronizes all trainer root transforms and stride poses to the latest rule-layer positions.</summary>
        /// <remarks>Pre: none (no-op before Configure). Post: root positions match RunTrainers directions. Side effects: mutates transforms and bones.</remarks>
        public void Sync()
        {
            if (_trainers == null || _syncedStepVersion == _trainers.StepVersion)
            {
                return;
            }

            _syncedStepVersion = _trainers.StepVersion;
            for (int i = 0; i < _roots.Count; i++)
            {
                // Skip terrain sampling for off-range trainers until they come within DrawDistanceM.
                if (_focus != null && !_renderers[i].enabled)
                {
                    _needsSync[i] = true;
                    continue;
                }

                ResidentStride stride = _strides[i];
                float3 dir = _trainers.CurrentDirection(i);
                float3 facing = _trainers.CurrentFacing(i);
                if (!_needsSync[i] && math.distancesq(dir, stride.PreviousDirection) < 1e-12f &&
                    math.distancesq(facing, _targetFacing[i]) < 1e-12f)
                {
                    continue;
                }

                SyncTrainer(i, !_needsSync[i]);
            }
        }

        private void SyncTrainer(int i, bool animate)
        {
            float3 dir = _trainers.CurrentDirection(i);
            float3 facing = _trainers.CurrentFacing(i);
            float alt = _groundAltitude(dir);
            float3 world = _config.ToWorld(dir, alt - SinkM);
            ResidentStride stride = _strides[i];
            Vector3 oldPos = _roots[i].transform.position;
            var newPos = new Vector3(world.x, world.y, world.z);
            _roots[i].transform.position = newPos;

            if (animate)
            {
                float dist = math.distance(dir, stride.PreviousDirection) * _config.Radius;
                if (dist > 1e-5f && dist < 1.5f)
                {
                    _pendingDist[i] = math.min(_pendingDist[i] + dist, 1.5f);
                    _moveSpeed[i] = math.max(_moveSpeed[i], dist / 0.05f);
                    _visualLagWorld[i] = Vector3.ClampMagnitude(_visualLagWorld[i] + (oldPos - newPos), 1.2f);
                }
            }
            else
            {
                _pendingDist[i] = 0f;
                _moveSpeed[i] = 0f;
                _visualLagWorld[i] = Vector3.zero;
                _visualFacing[i] = facing;
                _roots[i].transform.rotation = Quaternion.LookRotation((Vector3)facing, (Vector3)dir);
            }

            _targetFacing[i] = facing;
            stride.PreviousDirection = dir;
            _needsSync[i] = false;
        }

        private void LateUpdate()
        {
            if (_trainers == null)
            {
                return;
            }

            Sync();

            float dt = Time.deltaTime;
            float lagDecay = 1f - math.exp(-dt * 26f);
            float maxTurn = TurnRateRadS * dt;
            for (int i = 0; i < _roots.Count; i++)
            {
                if (!_renderers[i].enabled)
                {
                    continue;
                }

                float3 dir = _trainers.CurrentDirection(i);
                float3 desiredFacing = _targetFacing[i];
                if (_lookTargets[i].HasValue)
                {
                    float3 toTarget = (float3)_lookTargets[i].Value - (float3)_roots[i].transform.position;
                    float3 tangent = toTarget - dir * math.dot(toTarget, dir);
                    if (math.lengthsq(tangent) > 1e-6f)
                    {
                        desiredFacing = math.normalize(tangent);
                    }
                }
                float3 visFacing = SlerpTangent(dir, _visualFacing[i], desiredFacing, maxTurn);
                _visualFacing[i] = visFacing;
                _roots[i].transform.rotation = Quaternion.LookRotation((Vector3)visFacing, (Vector3)dir);

                Vector3 lag = _visualLagWorld[i];
                if (lag.sqrMagnitude > 1e-7f)
                {
                    lag = Vector3.Lerp(lag, Vector3.zero, lagDecay);
                    if (lag.sqrMagnitude < 1e-7f) lag = Vector3.zero;
                    _visualLagWorld[i] = lag;
                }

                float pending = _pendingDist[i];
                float stepDist = 0f;
                if (pending > 0f)
                {
                    stepDist = math.min(pending, math.max(_moveSpeed[i] * dt, pending * math.saturate(dt / 0.05f)));
                    _pendingDist[i] = pending - stepDist;
                }

                Vector3 lagLocal = lag.sqrMagnitude > 0f ? _roots[i].transform.InverseTransformDirection(lag) : Vector3.zero;
                _strides[i].Tick(stepDist, dt, true, lagLocal);
            }

            if (_focus == null)
            {
                return;
            }

            _cullCooldown -= Time.unscaledDeltaTime;
            if (_cullCooldown > 0f)
            {
                return;
            }

            _cullCooldown = CullEveryS;
            float3 f = _focus();
            var focus = new Vector3(f.x, f.y, f.z);
            float maxDistSq = DrawDistanceM * DrawDistanceM;
            for (int i = 0; i < _roots.Count; i++)
            {
                Vector3 pos = _needsSync[i]
                    ? (Vector3)_config.ToWorld(_trainers.CurrentDirection(i), 0f)
                    : _roots[i].transform.position;
                bool near = (pos - focus).sqrMagnitude < maxDistSq;
                if (_renderers[i].enabled != near)
                {
                    _renderers[i].enabled = near;
                    if (near && _needsSync[i])
                    {
                        SyncTrainer(i, false);
                    }
                }
            }
        }

        private static float3 SlerpTangent(float3 up, float3 current, float3 target, float maxRadians)
        {
            float3 a = math.normalizesafe(current - up * math.dot(current, up), target);
            float3 b = math.normalizesafe(target - up * math.dot(target, up), a);
            float dot = math.clamp(math.dot(a, b), -1f, 1f);
            float angle = math.acos(dot);
            if (angle <= 1e-4f || angle <= maxRadians)
            {
                return b;
            }

            float t = maxRadians / angle;
            float sinA = math.sin(angle);
            if (sinA < 1e-5f)
            {
                float3 perp = math.normalizesafe(math.cross(up, a));
                return math.normalize(math.cos(maxRadians) * a + math.sin(maxRadians) * perp);
            }

            return math.normalize((math.sin((1f - t) * angle) * a + math.sin(t * angle) * b) / sinA);
        }

        private Material Own(Material material)
        {
            _materials.Add(material);
            return material;
        }

        private void OnDestroy()
        {
            foreach (Material m in _materials)
            {
                if (m != null)
                {
                    Destroy(m);
                }
            }

            foreach (Mesh mesh in _meshes)
            {
                if (mesh != null)
                {
                    Destroy(mesh);
                }
            }
        }
    }
}
