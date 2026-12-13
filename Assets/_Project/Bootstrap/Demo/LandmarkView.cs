using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;


namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// D0 presentation of a <see cref="LandmarkLayout"/>: one procedural mesh per wonder, styled by the planet's
    /// tradition and each wonder's own era and age.
    /// REQ: docs/design/planet-world.md#奇觀地標.
    /// </summary>
    /// <remarks>
    /// Pre: Configure once. Post: one root per landmark, all built immediately (a planet has ≤ 12, and their whole
    /// point is to be visible from anywhere, so they are never streamed). Solid wonders carry one capsule on the rule
    /// layer's footprint circle, so the character stops where creatures do.
    /// Side effects: creates GameObjects, meshes and materials under this component and destroys them with it.
    /// </remarks>
    public sealed class LandmarkView : MonoBehaviour
    {
        private const int RimSamples = 8;
        // Floating wonders above this altitude sit beyond crisp shadow cascades.
        private const float HighAltitudeShadowCullM = 60f;
        private const float HeroicCrownMinHeightM = 8f;


        // PA-23-02: Clash Royale / Supercell heroic temple & floating wonder miniature palette.
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly Color WarmSunCrownTint = new Color(1.11f, 1.05f, 0.92f, 1f);
        private static readonly Color WarmGoldTrimTint = new Color(0.98f, 0.84f, 0.50f, 1f);
        private static readonly Color WarmBeaconGold = new Color(1.00f, 0.84f, 0.42f, 1f);
        private static readonly Color GroundIndigoAoTint = new Color(0.64f, 0.65f, 0.78f, 1f);
        private static readonly Color FloatingVioletUnderTint = new Color(0.54f, 0.48f, 0.84f, 1f);


        private readonly struct BeaconPulse
        {
            public readonly Material Material;
            public readonly Color BaseColor;
            public readonly float Phase;
            public readonly float Amplitude;
            public readonly float Speed;


            public BeaconPulse(Material material, Color baseColor, float phase, float amplitude, float speed)
            {
                Material = material;
                BaseColor = baseColor;
                Phase = phase;
                Amplitude = amplitude;
                Speed = speed;
            }
        }


        private readonly List<GameObject> _roots = new List<GameObject>();
        private readonly List<Mesh> _meshes = new List<Mesh>();
        private readonly List<Material> _materials = new List<Material>();
        private readonly List<BeaconPulse> _beacons = new List<BeaconPulse>();
        private Mesh _beaconCrownMesh;


        /// <summary>Landmark roots built, one per LandmarkLayout landmark, in layout order.</summary>
        /// <remarks>Pre: none. Post: ≥ 0. Side effects: none.</remarks>
        public IReadOnlyList<GameObject> Landmarks => _roots;


        /// <summary>Builds every landmark of <paramref name="layout"/>.</summary>
        /// <remarks>
        /// Pre: config valid and the one the layout was generated for; layout, groundAltitude and shader non-null;
        ///      sceneryShader is Cosmimera/ToonScenery, or null to draw with shader (flat colours, no weathering or
        ///      glow); planetTypeId picks the regional tradition (null or unknown: verdant) and seed the styles; called
        ///      once.
        /// Post: Landmarks.Count == layout.Landmarks.Count. Each root's +Y is the local up and +Z the landmark's
        ///       Facing. A ground wonder's origin is at most LandmarkMeshes.SinkM − 0.3 m above the lowest ground
        ///       under its footprint, so its base never floats; a floating one sits AltitudeM above the ground at its
        ///       centre (the station: above its elevator's origin, so it caps the tether). Solid ones hold one
        ///       CapsuleCollider of the footprint radius; the others hold no collider. The same arguments draw the same
        ///       wonders on every client.
        /// Side effects: creates GameObjects, meshes and materials; calls groundAltitude.
        /// </remarks>
        public void Configure(in PlanetConfig config, LandmarkLayout layout, Func<float3, float> groundAltitude, Shader shader,
            Shader sceneryShader = null, string planetTypeId = null, ulong seed = 0, IAssetMeshProvider assetOverrides = null)
        {
            Contract.Requires(config.IsValid, "config must be valid");
            Contract.Requires(layout != null && groundAltitude != null && shader != null,
                "layout, groundAltitude and shader are required");
            Contract.Requires(_roots.Count == 0, "Configure must be called once");
            ArchPlanetStyle style = ArchitectureMeshes.PlanetStyleFor(planetTypeId, seed);
            float elevatorOrigin = 0f;
            int index = 0;
            foreach (RunLandmark landmark in layout.Landmarks)
            {
                LandmarkSpec spec = LandmarkMeshes.SpecFor(style, landmark, seed);
                float altitude;
                if (landmark.Kind == LandmarkKind.SpaceStation)
                {
                    altitude = elevatorOrigin + landmark.AltitudeM;
                }
                else if (landmark.Solid)
                {
                    altitude = BaseAltitude(config, landmark, groundAltitude);
                }
                else
                {
                    altitude = groundAltitude(landmark.Direction) + landmark.AltitudeM;
                }


                if (landmark.Kind == LandmarkKind.SpaceElevator)
                {
                    elevatorOrigin = altitude;
                }


                float3 world = config.ToWorld(landmark.Direction, altitude);
                var root = new GameObject("Landmark_" + landmark.Kind);
                root.transform.SetParent(transform, false);
                root.transform.SetPositionAndRotation(new Vector3(world.x, world.y, world.z),
                    Quaternion.LookRotation((Vector3)landmark.Facing, (Vector3)landmark.Direction));
                bool isFloating = !landmark.Solid;
                ulong landmarkSeed = seed ^ ((ulong)(uint)index * 0x9E3779B97F4A7C15UL) ^ ((ulong)landmark.Kind << 32);
                string overrideKey = LandmarkOverrideKey(landmark.Kind);
                float bodyHeight;
                if (assetOverrides != null && !string.IsNullOrEmpty(overrideKey) &&
                    assetOverrides.TryResolve(AssetDomain.Landmarks, overrideKey, style.Region.ToString(),
                        AssetOverrideTable.AnyHint, 0, out AssetOverrideEntry ov) &&
                    ov.prefab != null)
                {
                    bodyHeight = landmark.Solid ? LandmarkMeshes.BodyHeightM(spec) : math.max(8f, landmark.FootprintRadiusM * 2f);
                    GameObject model = AssetOverrideTable.InstantiateVisual(ov, root.transform, "Model", bodyHeight,
                        landmark.FootprintRadiusM);
                    if (!landmark.Solid && landmark.AltitudeM >= HighAltitudeShadowCullM)
                    {
                        foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
                        {
                            r.shadowCastingMode = ShadowCastingMode.Off;
                        }
                    }
                }
                else
                {
                    Mesh mesh = LandmarkMeshes.Build(spec);
                    GradeLandmarkSculpture(mesh, isFloating, landmarkSeed);
                    Bounds meshBounds = mesh.bounds;
                    // Runtime wonders use CapsuleCollider (never MeshCollider), so drop CPU mesh copies to save RAM.
                    if (Application.isPlaying)
                    {
                        mesh.UploadMeshData(true);
                    }


                    _meshes.Add(mesh);
                    root.AddComponent<MeshFilter>().sharedMesh = mesh;
                    MeshRenderer meshRenderer = root.AddComponent<MeshRenderer>();
                    Material[] mats = MaterialsFor(spec, landmark, shader, sceneryShader, index, landmarkSeed);
                    meshRenderer.sharedMaterials = mats;
                    meshRenderer.lightProbeUsage = LightProbeUsage.Off;
                    meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                    meshRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                    if (!landmark.Solid && landmark.AltitudeM >= HighAltitudeShadowCullM)
                    {
                        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
                    }


                    bodyHeight = landmark.Solid ? LandmarkMeshes.BodyHeightM(spec) : meshBounds.size.y;
                    if (isFloating || bodyHeight >= HeroicCrownMinHeightM)
                    {
                        AttachBeaconCrown(root, meshBounds, landmark.FootprintRadiusM, mats[ArchitectureMeshes.GlowSubMesh]);
                    }
                }


                if (landmark.Solid)
                {
                    // The cylinder part runs from the mesh's sunk foot to the top of the solid body; the end caps
                    // lie below the ground and above anything the character can reach.
                    float r = landmark.FootprintRadiusM;
                    var capsule = root.AddComponent<CapsuleCollider>();
                    capsule.direction = 1;
                    capsule.radius = r;
                    capsule.height = bodyHeight + LandmarkMeshes.SinkM + 2f * r;
                    capsule.center = new Vector3(0f, (bodyHeight - LandmarkMeshes.SinkM) * 0.5f, 0f);
                }


                _roots.Add(root);
                index++;
            }
        }


        private static string LandmarkOverrideKey(LandmarkKind kind) => kind switch
        {
            LandmarkKind.Tower => "Observatory",
            LandmarkKind.Temple => "SunAltar",
            LandmarkKind.DungeonGate => "Stargate",
            LandmarkKind.GiantTree => "WorldTreePillar",
            LandmarkKind.IceCastle => "Spire",
            LandmarkKind.Labyrinth => "OutpostArch",
            LandmarkKind.ComputeCenter => "Observatory",
            LandmarkKind.MineShaft => "Obelisk",
            _ => string.Empty,
        };

        // PA-23-02: Zero-GC warm-gold night lamp beacon breathing for miniature temple/tower atmosphere.
        private void Update()
        {
            if (!Application.isPlaying)
            {
                return;
            }


            int count = _beacons.Count;
            if (count == 0)
            {
                return;
            }


            float t = Time.time;
            for (int i = 0; i < count; i++)
            {
                BeaconPulse b = _beacons[i];
                if (b.Material == null)
                {
                    continue;
                }


                float pulse = 1f + b.Amplitude * math.sin(t * b.Speed + b.Phase);
                Color c = b.BaseColor;
                c.r = math.saturate(c.r * pulse);
                c.g = math.saturate(c.g * (0.985f + 0.015f * pulse) * pulse);
                c.b = math.saturate(c.b * (0.94f + 0.06f * pulse));
                b.Material.SetColor(BaseColorId, c);
            }
        }


        // PA-23-02: Heroic long-range crown lift + cool-violet underside contrast on floating wonders.
        private static void GradeLandmarkSculpture(Mesh mesh, bool isFloating, ulong landmarkSeed)
        {
            if (mesh == null || !mesh.isReadable)
            {
                return;
            }


            int count = mesh.vertexCount;
            if (count == 0)
            {
                return;
            }


            Vector3[] verts = mesh.vertices;
            Vector3[] norms = mesh.normals;
            if (norms == null || norms.Length != count)
            {
                mesh.RecalculateNormals();
                norms = mesh.normals;
            }


            Color[] colors = mesh.colors;
            if (colors == null || colors.Length != count)
            {
                colors = new Color[count];
                for (int i = 0; i < count; i++)
                {
                    colors[i] = Color.white;
                }
            }


            Bounds b = mesh.bounds;
            float minY = b.min.y;
            float invH = 1f / math.max(b.size.y, 1e-4f);
            float tintBias = (((uint)(landmarkSeed >> 24) & 0xFFu) / 255f - 0.5f) * 0.04f;
            Color underTint = isFloating ? FloatingVioletUnderTint : GroundIndigoAoTint;


            for (int i = 0; i < count; i++)
            {
                Color c = colors[i];
                float alpha = c.a;
                float h = math.saturate((verts[i].y - minY) * invH);
                float ny = norms[i].y;


                // Heroic long-range silhouette top-crown sunlight lift.
                float crownFactor = math.smoothstep(0.45f, 1.0f, h) * 0.55f + math.smoothstep(0.28f, 0.90f, ny) * 0.45f;


                // Crisp architectural bevel catchlight for miniature temple tiers.
                float absNy = math.abs(ny);
                float bevelPop = (absNy > 0.22f && absNy < 0.72f && ny > 0f) ? 0.05f : 0f;


                // Floating wonders get deep cool-violet atmospheric underside contrast; grounded wonders get base contact AO.
                float underWeight = isFloating
                    ? math.saturate((1f - math.smoothstep(0.0f, 0.35f, h)) * 0.62f + math.smoothstep(-0.08f, -0.75f, ny) * 0.68f)
                    : math.saturate((1f - math.smoothstep(0.0f, 0.20f, h)) * 0.60f + math.smoothstep(-0.20f, -0.80f, ny) * 0.32f);


                Color graded = c;
                if (crownFactor > 0.001f)
                {
                    graded.r = math.lerp(graded.r, graded.r * (WarmSunCrownTint.r + tintBias), crownFactor * 0.68f);
                    graded.g = math.lerp(graded.g, graded.g * (WarmSunCrownTint.g + tintBias * 0.5f), crownFactor * 0.68f);
                    graded.b = math.lerp(graded.b, graded.b * (WarmSunCrownTint.b - tintBias * 0.5f), crownFactor * 0.68f);
                }


                if (bevelPop > 0f)
                {
                    graded.r += bevelPop * 0.95f;
                    graded.g += bevelPop * 0.88f;
                    graded.b += bevelPop * 0.74f;
                }


                if (underWeight > 0.001f)
                {
                    float strength = isFloating ? 0.82f : 0.68f;
                    graded.r = math.lerp(graded.r, graded.r * underTint.r, underWeight * strength);
                    graded.g = math.lerp(graded.g, graded.g * underTint.g, underWeight * strength);
                    graded.b = math.lerp(graded.b, graded.b * underTint.b, underWeight * strength);
                }


                graded.r = math.saturate(graded.r);
                graded.g = math.saturate(graded.g);
                graded.b = math.saturate(graded.b);
                graded.a = alpha;
                colors[i] = graded;
            }


            mesh.SetColors(colors);
        }


        // PA-23-02: Shared cached chamfered lantern finial crowning heroic wonders using the existing GlowSubMesh material.
        private void AttachBeaconCrown(GameObject root, Bounds meshBounds, float footprintRadiusM, Material glowMaterial)
        {
            if (glowMaterial == null)
            {
                return;
            }


            Mesh crownMesh = GetOrCreateBeaconCrownMesh();
            float crownRadius = math.clamp(footprintRadiusM * 0.14f, 0.45f, 2.2f);
            float crownHeight = crownRadius * 1.45f;
            var crown = new GameObject("BeaconCrown");
            crown.transform.SetParent(root.transform, false);
            crown.transform.localPosition = new Vector3(0f, meshBounds.max.y - crownHeight * 0.12f, 0f);
            crown.transform.localScale = new Vector3(crownRadius, crownHeight, crownRadius);
            crown.AddComponent<MeshFilter>().sharedMesh = crownMesh;
            MeshRenderer mr = crown.AddComponent<MeshRenderer>();
            mr.sharedMaterial = glowMaterial;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            mr.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }


        private Mesh GetOrCreateBeaconCrownMesh()
        {
            if (_beaconCrownMesh != null)
            {
                return _beaconCrownMesh;
            }


            const int sides = 8;
            var verts = new List<Vector3>(sides * 9);
            var norms = new List<Vector3>(sides * 9);
            var cols = new List<Color>(sides * 9);
            var tris = new List<int>(sides * 12);


            Color lowerCol = new Color(0.92f, 0.78f, 0.56f, 1f);
            Color midCol = new Color(1.00f, 0.92f, 0.72f, 1f);
            Color apexCol = new Color(1.00f, 0.98f, 0.88f, 1f);


            const float rBase = 0.62f;
            const float rWaist = 1.00f;
            const float yWaist = 0.42f;
            Vector3 apex = new Vector3(0f, 1.00f, 0f);


            for (int i = 0; i < sides; i++)
            {
                float a0 = i * (2f * math.PI / sides);
                float a1 = (i + 1) * (2f * math.PI / sides);
                Vector3 b0 = new Vector3(math.cos(a0) * rBase, 0f, math.sin(a0) * rBase);
                Vector3 b1 = new Vector3(math.cos(a1) * rBase, 0f, math.sin(a1) * rBase);
                Vector3 w0 = new Vector3(math.cos(a0) * rWaist, yWaist, math.sin(a0) * rWaist);
                Vector3 w1 = new Vector3(math.cos(a1) * rWaist, yWaist, math.sin(a1) * rWaist);


                // Lower flared lantern base
                Vector3 nLow = Vector3.Cross(w0 - b0, b1 - b0).normalized;
                int idx = verts.Count;
                verts.Add(b0); verts.Add(b1); verts.Add(w1); verts.Add(w0);
                norms.Add(nLow); norms.Add(nLow); norms.Add(nLow); norms.Add(nLow);
                cols.Add(lowerCol); cols.Add(lowerCol); cols.Add(midCol); cols.Add(midCol);
                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 1);
                tris.Add(idx); tris.Add(idx + 3); tris.Add(idx + 2);


                // Upper faceted spire crown
                Vector3 nTop = Vector3.Cross(apex - w0, w1 - w0).normalized;
                int tidx = verts.Count;
                verts.Add(w0); verts.Add(w1); verts.Add(apex);
                norms.Add(nTop); norms.Add(nTop); norms.Add(nTop);
                cols.Add(midCol); cols.Add(midCol); cols.Add(apexCol);
                tris.Add(tidx); tris.Add(tidx + 2); tris.Add(tidx + 1);
            }


            var mesh = new Mesh { name = "Landmark_BeaconCrown" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            if (Application.isPlaying)
            {
                mesh.UploadMeshData(true);
            }


            _beaconCrownMesh = mesh;
            _meshes.Add(mesh);
            return mesh;
        }


        // Low enough that the downhill edge of the footprint is still inside the mesh's sunk base, but never above the
        // centre's own ground (a wonder on a knoll sits on the knoll, not over it).
        private static float BaseAltitude(in PlanetConfig config, in RunLandmark landmark, Func<float3, float> groundAltitude)
        {
            float centre = groundAltitude(landmark.Direction);
            float lo = centre;
            PlanetFrame frame = PlanetFrame.FromUp(landmark.Direction);
            for (int i = 0; i < RimSamples; i++)
            {
                float a = i * (2f * math.PI / RimSamples);
                float3 rim = math.normalize(landmark.Direction +
                    (frame.East * math.cos(a) + frame.North * math.sin(a)) * (landmark.FootprintRadiusM / config.Radius));
                lo = math.min(lo, groundAltitude(rim));
            }


            return math.min(centre, lo + LandmarkMeshes.SinkM - 0.3f);
        }


        private Material[] MaterialsFor(in LandmarkSpec spec, in RunLandmark landmark, Shader shader, Shader sceneryShader,
            int index, ulong landmarkSeed)
        {
            ArchPalette p = LandmarkMeshes.PaletteFor(spec);
            bool isFloating = !landmark.Solid;
            Color roofColor = Color.Lerp(p.Roof, new Color(1.0f, 0.94f, 0.80f, 1f), 0.08f);
            Color trimColor = Color.Lerp(p.Trim, WarmGoldTrimTint, 0.16f);
            // Warm-gold temple lantern glow layered with the landmark's regional accent hue.
            Color beaconColor = Color.Lerp(p.Glow, WarmBeaconGold, isFloating ? 0.22f : 0.34f);
            float beaconGlowStrength = isFloating ? 1.95f : 1.80f;


            var set = new Material[ArchitectureMeshes.SubMeshCount];
            if (sceneryShader != null)
            {
                set[ArchitectureMeshes.WallSubMesh] = PlanetLook.SceneryMaterial(sceneryShader, p.Wall, p.Weathering, p.WeatheringStrength, 0f, 0f, 0f);
                set[ArchitectureMeshes.RoofSubMesh] = PlanetLook.SceneryMaterial(sceneryShader, roofColor, p.Weathering, p.WeatheringStrength, 0f, 0f, 0f);
                set[ArchitectureMeshes.TrimSubMesh] = PlanetLook.SceneryMaterial(sceneryShader, trimColor, trimColor, 0f, 0f, 0f, 0f);
                // Brighter than a building's lamps: a wonder's warm-gold lantern layers make it readable from across the planet.
                set[ArchitectureMeshes.GlowSubMesh] = PlanetLook.SceneryMaterial(sceneryShader, beaconColor, p.Glow, 0f, 0f, 0f, beaconGlowStrength);
            }
            else
            {
                set[ArchitectureMeshes.WallSubMesh] = PlanetLook.CreatureMaterial(shader, p.Wall, 0.03f);
                set[ArchitectureMeshes.RoofSubMesh] = PlanetLook.CreatureMaterial(shader, roofColor, 0.03f);
                set[ArchitectureMeshes.TrimSubMesh] = PlanetLook.CreatureMaterial(shader, trimColor, 0.03f);
                set[ArchitectureMeshes.GlowSubMesh] = PlanetLook.CreatureMaterial(shader, beaconColor, 0.03f);
            }


            for (int i = 0; i < set.Length; i++)
            {
                if (set[i] != null)
                {
                    set[i].enableInstancing = true;
                }
            }


            Material glowMat = set[ArchitectureMeshes.GlowSubMesh];
            if (glowMat != null && glowMat.HasProperty(BaseColorId))
            {
                float phase = ((uint)(landmarkSeed & 0xFFFFu) / 65535f) * (2f * math.PI) + index * 0.73f;
                float amp = isFloating ? 0.10f : 0.075f;
                float speed = isFloating ? 2.15f : 1.65f;
                _beacons.Add(new BeaconPulse(glowMat, beaconColor, phase, amp, speed));
            }


            _materials.AddRange(set);
            return set;
        }


        private void OnDestroy()
        {
            _beacons.Clear();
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