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
    /// D0 presentation of a <see cref="RunPopulace"/> (P3-18): one standing figure per resident, shaped by
    /// <see cref="NpcMeshes"/> and dressed in its settlement's region × era style mix.
    /// REQ: docs/design/characters.md#路人-npc.
    /// </summary>
    /// <remarks>
    /// Pre: Configure once. Post: one root per resident, all built immediately; geometry depends only on (populace,
    /// layout, ground function, planet type, seed, plan), so every client sees the same people. Each root carries one
    /// capsule on the rule layer's body circle (the character stops where creatures do). Figures farther than
    /// <see cref="DrawDistanceM"/> from the focus are not drawn; their colliders stay.
    /// Side effects: creates GameObjects, meshes and materials under this component and destroys them with it.
    /// </remarks>
    public sealed class PopulaceView : MonoBehaviour
    {
        /// <summary>Distance from the focus beyond which a figure is not drawn (m).</summary>
        /// <remarks>Pre: none. Post: constant > 0. Side effects: none.</remarks>
        public const float DrawDistanceM = 140f;

        // People sink a finger's width so soles never hover over the terrain's interpolated triangles.
        private const float SinkM = 0.03f;
        private const float CullEveryS = 0.25f;

        private readonly List<GameObject> _roots = new List<GameObject>();
        private readonly List<Renderer> _renderers = new List<Renderer>();
        private readonly List<ResidentStride> _strides = new List<ResidentStride>();
        private readonly List<Mesh> _meshes = new List<Mesh>();
        private readonly List<Material> _materials = new List<Material>();
        private readonly List<int> _residentIndices = new List<int>();
        private readonly List<bool> _residentIsSky = new List<bool>();
        private readonly List<float> _residentSkyAltM = new List<float>();
        private readonly List<bool> _needsSync = new List<bool>();
        private readonly List<float3> _previousFacing = new List<float3>();
        private PlanetConfig _config;
        private RunPopulace _populace;
        private Func<float3, float> _groundAltitude;
        private int _syncedStepVersion;
        private Func<float3> _focus;
        private float _nextCull;

        /// <summary>Figure roots built, one per RunPopulace resident, in populace order.</summary>
        /// <remarks>Pre: none. Post: ≥ 0. Side effects: none.</remarks>
        public IReadOnlyList<GameObject> Residents => _roots;

        /// <summary>Builds every resident of <paramref name="populace"/>.</summary>
        /// <remarks>
        /// Pre: config valid and the one the populace was generated for; populace, layout (the one the populace was
        ///      generated from), groundAltitude and shader non-null; sceneryShader is Cosmimera/ToonScenery, or null to
        ///      draw with shader (one flat colour, no glow); planetTypeId, seed and plan as given to SettlementView, so
        ///      people are dressed in the style their houses are built in; focus returns the world position figures are
        ///      culled around, or null to always draw everyone; called once.
        /// Post: Residents.Count == populace.Residents.Count. Each root's +Y is the local up and +Z the resident's
        ///       Facing; its origin is on the ground; it holds one mesh with NpcMeshes.SubMeshCount materials and one
        ///       CapsuleCollider of PopulacePlanner.BodyRadiusM as tall as the figure.
        /// Side effects: creates GameObjects, meshes and materials; calls groundAltitude.
        /// </remarks>
        public void Configure(in PlanetConfig config, RunPopulace populace, RunLayout layout, Func<float3, float> groundAltitude,
            Shader shader, Shader sceneryShader = null, string planetTypeId = null, ulong seed = 0, RunPlan plan = null,
            Func<float3> focus = null,
            Func<int, (ArchPlanetStyle style, ArchMix mix)?> settlementStyleOverride = null)
        {
            Contract.Requires(config.IsValid, "config must be valid");
            Contract.Requires(populace != null && layout != null && groundAltitude != null && shader != null,
                "populace, layout, groundAltitude and shader are required");
            Contract.Requires(_roots.Count == 0, "Configure must be called once");
            _config = config;
            _populace = populace;
            _groundAltitude = groundAltitude;
            _syncedStepVersion = populace.StepVersion;
            _focus = focus;
            ArchPlanetStyle style = ArchitectureMeshes.PlanetStyleFor(planetTypeId, seed);
            Material[] materials = sceneryShader != null
                ? new[]
                {
                    Own(PlanetLook.SceneryMaterial(sceneryShader, Color.white, Color.white, 0f, 0f, 0f, 0f)),
                    Own(PlanetLook.SceneryMaterial(sceneryShader, Color.white, Color.white, 0f, 0f, 0f, 1.2f)),
                    Own(PlanetLook.OutlineHullMaterial(shader, NpcMeshes.OutlineColor, NpcMeshes.OutlineWidthM,
                        NpcMeshes.OutlineDepthBiasM, NpcMeshes.OutlinePerMetre, fromVertexColor: true)),
                }
                : new[]
                {
                    Own(PlanetLook.NpcMaterial(shader, new Color(0.78f, 0.7f, 0.62f))),
                    Own(PlanetLook.CreatureMaterial(shader, new Color(1f, 0.9f, 0.6f), 0f)),
                };

            foreach (SettlementPopulace home in populace.Settlements)
            {
                RunSettlement settlement = layout.Settlements[home.Settlement];
                string theme = plan != null && settlement.Region < plan.Regions.Count ? plan.Regions[settlement.Region].ThemeId : null;
                (ArchPlanetStyle style, ArchMix mix)? over = settlementStyleOverride?.Invoke(home.Settlement);
                ArchPlanetStyle settlementStyle = over?.style ?? style;
                ArchMix mix = over?.mix ?? ArchitectureMeshes.MixFor(settlementStyle, settlement.Kind, theme, seed, settlement.Index);
                ArchEra era = ArchitectureMeshes.SettlementEra(settlementStyle, settlement.Kind);
                bool isSky = settlement.Domain == SettlementDomain.SkyIsland;
                for (int i = home.FirstResident; i < home.FirstResident + home.ResidentCount; i++)
                {
                    RunResident resident = populace.Residents[i];
                    NpcSpec spec = NpcMeshes.SpecFor(resident, settlementStyle.Tradition, era, mix);
                    float alt = isSky ? settlement.AltitudeM : groundAltitude(resident.Direction);
                    float3 world = config.ToWorld(resident.Direction, alt - SinkM);
                    var root = new GameObject("Resident_" + resident.Race + "_" + resident.Role);
                    root.transform.SetParent(transform, false);
                    root.transform.SetPositionAndRotation(new Vector3(world.x, world.y, world.z),
                        Quaternion.LookRotation((Vector3)resident.Facing, (Vector3)resident.Direction));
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
                    bounds.Expand(new Vector3(0f, stride.LegLength * 0.3f, stride.LegLength));
                    renderer.localBounds = bounds;
                    _meshes.Add(mesh);
                    stride.PreviousDirection = resident.Direction;
                    _strides.Add(stride);
                    renderer.sharedMaterials = materials;
                    float height = NpcMeshes.HeightM(spec);
                    var capsule = root.AddComponent<CapsuleCollider>();
                    capsule.radius = PopulacePlanner.BodyRadiusM;
                    capsule.height = math.max(height, PopulacePlanner.BodyRadiusM * 2f);
                    capsule.center = new Vector3(0f, capsule.height * 0.5f, 0f);
                    _roots.Add(root);
                    _renderers.Add(renderer);
                    _residentIndices.Add(i);
                    _residentIsSky.Add(isSky);
                    _residentSkyAltM.Add(settlement.AltitudeM);
                    _needsSync.Add(false);
                    _previousFacing.Add(resident.Facing);
                }
            }
        }

        private void Update()
        {
            if (_populace != null && _syncedStepVersion != _populace.StepVersion)
            {
                _syncedStepVersion = _populace.StepVersion;
                for (int i = 0; i < _roots.Count; i++)
                {
                    // Skip terrain sampling for off-range residents until they come within DrawDistanceM.
                    if (_focus != null && !_renderers[i].enabled)
                    {
                        _needsSync[i] = true;
                        continue;
                    }

                    int idx = _residentIndices[i];
                    ResidentStride stride = _strides[i];
                    float3 dir = _populace.CurrentDirection(idx);
                    float3 facing = _populace.CurrentFacing(idx);
                    if (!_needsSync[i] && math.distancesq(dir, stride.PreviousDirection) < 1e-12f &&
                        math.distancesq(facing, _previousFacing[i]) < 1e-12f)
                    {
                        stride.Advance(0f, _renderers[i].enabled);
                        continue;
                    }

                    SyncResident(i, true);
                }
            }

            if (_focus == null || Time.unscaledTime < _nextCull)
            {
                return;
            }

            _nextCull = Time.unscaledTime + CullEveryS;
            Vector3 focus = _focus();
            for (int i = 0; i < _roots.Count; i++)
            {
                Vector3 pos = _needsSync[i]
                    ? (Vector3)_config.ToWorld(_populace.CurrentDirection(_residentIndices[i]),
                        _residentIsSky[i] ? _residentSkyAltM[i] : 0f)
                    : _roots[i].transform.position;
                bool near = (pos - focus).sqrMagnitude < DrawDistanceM * DrawDistanceM;
                if (_renderers[i].enabled != near)
                {
                    _renderers[i].enabled = near;
                    if (near && _needsSync[i])
                    {
                        SyncResident(i, false);
                    }
                }
            }
        }

        private void SyncResident(int i, bool animate)
        {
            int idx = _residentIndices[i];
            float3 dir = _populace.CurrentDirection(idx);
            float3 facing = _populace.CurrentFacing(idx);
            float alt = _residentIsSky[i] ? _residentSkyAltM[i] : _groundAltitude(dir);
            float3 world = _config.ToWorld(dir, alt - SinkM);
            ResidentStride stride = _strides[i];
            float dist = animate ? math.distance(dir, stride.PreviousDirection) * _config.Radius : 0f;
            stride.Advance(dist, _renderers[i].enabled);
            stride.PreviousDirection = dir;
            _previousFacing[i] = facing;
            _needsSync[i] = false;
            _roots[i].transform.SetPositionAndRotation(new Vector3(world.x, world.y, world.z),
                Quaternion.LookRotation((Vector3)facing, (Vector3)dir));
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
