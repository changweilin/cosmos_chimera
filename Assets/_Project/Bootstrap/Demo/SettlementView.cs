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
    /// D0 presentation of a <see cref="RunLayout"/> (P3-11): draped road ribbons, stone bridges over the sea, and
    /// buildings shaped by <see cref="ArchitectureMeshes"/> in the planet's tradition and era, each settlement mixing in
    /// a secondary style nudged by its region theme.
    /// REQ: docs/design/planet-world.md#道路與建築.
    /// </summary>
    /// <remarks>
    /// Pre: Configure once. Post: one mesh per road and one root per building, all built immediately; geometry depends
    /// only on (layout, ground function), so every client draws the same village.
    /// Why build everything at once, unlike ScatterField: a run has ≈ 10 roads and ≤ 60 buildings — a few thousand
    /// vertices total, cheaper than streaming bookkeeping.
    /// Each building carries one box collider on the rule layer's footprint (it blocks the character); road ribbons and
    /// bridge masonry have none, so the terrain stays the only walking surface.
    /// Side effects: creates GameObjects, meshes and materials under this component and destroys them with it.
    /// </remarks>
    public sealed partial class SettlementView : MonoBehaviour
    {
        // Matches the terrain's finest vertex spacing (PlanetTerrain: 1 m), so the ribbon follows every bump it can see.
        private const float SampleM = 1f;
        // Seven columns across the paved width plus a worn verge column on each side (|across| > 1), which ToonRoad
        // thins into ragged tufts.
        private const int Columns = 9;
        private static readonly float[] Across = { -1.3f, -1f, -0.66f, -0.33f, 0f, 0.33f, 0.66f, 1f, 1.3f };
        // Just enough to clear the terrain mesh's chords between its 1 m vertices; ToonRoad's depth offset does the rest,
        // so the surface reads as part of the ground instead of a strip laid on it.
        private const float RoadLiftM = 0.07f;
        // PA-23: Low-profile chamfered curb & cambered crown relief (<= 3.4 cm) preserves flat-object proportion fidelity
        // while catching crisp tabletop highlights from 6-12 m top-down views.
        private const float PavedCrownLiftM = 0.022f;
        private const float PavedGutterLiftM = 0.010f;
        private const float PavedCurbLiftM = 0.034f;
        internal const float MaxCurbLiftM = PavedCurbLiftM;
        private const float TrailCurbLiftM = 0.012f;
        // Bridge decks keep the old lift: FieldSpecimen's carts ride the deck at this height.
        private const float DeckLiftM = 0.12f;
        // Bridge deck height above sea level (altitude 0); the terrain shader paints water below 0.
        private const float BridgeDeckM = 0.6f;
        private const float SinkM = 0.15f;
        private const float ParapetM = 0.75f;
        private const float ParapetWidthM = 0.35f;
        // PA-23: Chamfered stone coping overhang and low-profile inner curbstone wheel-guard on bridge parapets.
        private const float ParapetCopingOverhangM = 0.055f;
        private const float ParapetCopingHeightM = 0.09f;
        private const float BridgeCurbWidthM = 0.16f;
        private const float BridgeCurbHeightM = 0.13f;
        // Rows (metres) between bridge piers; each span between two piers is one arch.
        private const int PierEvery = 10;
        private const int LampEvery = 5;
        private const float ArchRiseM = 2.2f;


        // PA-23: Clash Royale miniature-sculpture warm-sunlit top vs. cool violet-indigo grounding AO palette.
        private static readonly Color WarmSunTop = new Color(1.07f, 1.03f, 0.94f, 1f);
        private static readonly Color CoolIndigoAo = new Color(0.76f, 0.74f, 0.91f, 1f);
        private static readonly Color RoadMortarAo = new Color(0.16f, 0.14f, 0.28f, 1f);
        private static readonly Color WarmStoneLift = new Color(1f, 0.96f, 0.88f, 1f);
        private static readonly Color WarmWindowLift = new Color(1f, 0.86f, 0.56f, 1f);


        private Material _mainRoad;
        private Material _trail;
        private Material _roadSurface;
        private Func<float3, string> _terrainAt;
        private static readonly Color BridgeStone = C(0xA69D90);
        private static readonly Color BridgeMoss = C(0x4E7A50);
        private static readonly Color BridgeLamp = C(0xFFCF6E);


        private readonly List<Mesh> _meshes = new List<Mesh>();
        private readonly List<GameObject> _roads = new List<GameObject>();
        private readonly List<GameObject> _buildings = new List<GameObject>();
        private readonly Dictionary<Color, Material> _materials = new Dictionary<Color, Material>();
        private readonly Dictionary<int, Material[]> _styleMaterials = new Dictionary<int, Material[]>();
        private readonly List<Material> _ownedMaterials = new List<Material>();
        private Material[] _bridgeMaterials;
        private PlanetConfig _config;
        private Func<float3, float> _groundAltitude;
        private Shader _shader;
        private Shader _sceneryShader;
        private ArchPlanetStyle _style;
        private ArchPlanetStyle[] _settlementStyles;
        private ArchMix[] _mixes;
        private ulong _seed;
        private IAssetMeshProvider _assetOverrides;

#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
        internal bool KeepMeshReadableForTests { get; set; }
#endif


        /// <summary>Road meshes built, one per RunLayout road.</summary>
        /// <remarks>Pre: none. Post: ≥ 0. Side effects: none.</remarks>
        public IReadOnlyList<GameObject> Roads => _roads;


        /// <summary>Building roots built, one per RunLayout building, in layout order.</summary>
        /// <remarks>Pre: none. Post: ≥ 0. Side effects: none.</remarks>
        public IReadOnlyList<GameObject> Buildings => _buildings;


        /// <summary>Builds every road and building of <paramref name="layout"/>.</summary>
        /// <remarks>
        /// Pre: config valid and the one the layout was generated for; layout, groundAltitude and shader non-null;
        ///      sceneryShader is Cosmimera/ToonScenery, or null to draw the same meshes with shader (flat colours, no
        ///      weathering or glow); planetTypeId picks the regional tradition (null or unknown: verdant) and seed the
        ///      planet's era; plan, when given, is the plan the layout was generated from (its region themes nudge
        ///      each settlement's style; null: no nudge); terrainAt, when given, names the landform at a direction (it
        ///      turns swamp crossings into boardwalks and drifts sand, snow or leaves over the road; null: none);
        ///      called once.
        /// Post: Roads.Count == layout.Roads.Count; Buildings.Count == layout.Buildings.Count; WallSegments.Count ==
        ///       layout.Walls.Count, each a BoxCollider of its segment's length, thickness and height. Road vertices sit
        ///       RoadLiftM above the ground (bridge rows: at least BridgeDeckM above sea level); a road with a run of
        ///       two or more bridge rows has a "Bridge" child (parapets, arches, piers, lamps); building bases sit below
        ///       the lowest corner of their footprint, so no wall floats on a slope. Each building root holds one mesh
        ///       with ArchitectureMeshes.SubMeshCount materials and one BoxCollider no wider than its footprint. The
        ///       same (layout, ground, planetTypeId, seed, plan) draws the same settlement on every client.
        /// Side effects: creates GameObjects, meshes and materials; calls groundAltitude.
        /// </remarks>
        public void Configure(in PlanetConfig config, RunLayout layout, Func<float3, float> groundAltitude, Shader shader,
            Shader sceneryShader = null, string planetTypeId = null, ulong seed = 0, RunPlan plan = null,
            Func<float3, string> terrainAt = null,
            Func<int, (ArchPlanetStyle style, ArchMix mix)?> settlementStyleOverride = null,
            IAssetMeshProvider assetOverrides = null)
        {
            Contract.Requires(config.IsValid, "config must be valid");
            Contract.Requires(layout != null && groundAltitude != null && shader != null,
                "layout, groundAltitude and shader are required");
            Contract.Requires(_roads.Count == 0 && _buildings.Count == 0, "Configure must be called once");
            _config = config;
            _groundAltitude = groundAltitude;
            _shader = shader;
            _sceneryShader = sceneryShader;
            _assetOverrides = assetOverrides;
            _style = ArchitectureMeshes.PlanetStyleFor(planetTypeId, seed);
            _seed = seed;
            _settlementStyles = new ArchPlanetStyle[layout.Settlements.Count];
            _mixes = new ArchMix[layout.Settlements.Count];
            for (int i = 0; i < _mixes.Length; i++)
            {
                RunSettlement s = layout.Settlements[i];
                string theme = plan != null && s.Region < plan.Regions.Count ? plan.Regions[s.Region].ThemeId : null;
                (ArchPlanetStyle style, ArchMix mix)? over = settlementStyleOverride?.Invoke(i);
                if (over.HasValue)
                {
                    _settlementStyles[i] = over.Value.style;
                    _mixes[i] = over.Value.mix;
                }
                else
                {
                    _settlementStyles[i] = _style;
                    _mixes[i] = ArchitectureMeshes.MixFor(_style, s.Kind, theme, seed, i);
                }
            }


            _terrainAt = terrainAt;
            _mainRoad = RoadMaterial(PlanetLook.RoadColor(planetTypeId, true));
            _trail = RoadMaterial(PlanetLook.RoadColor(planetTypeId, false));
            Shader roadShader = sceneryShader != null ? Resources.Load<Shader>("ToonRoad") : null;
            if (roadShader != null)
            {
                _roadSurface = Own(new Material(roadShader));
                // PA-23: Warm sunlit stone surface paired with cool indigo-violet mortar joints and grounded verge.
                Color stoneBase = PaveColor(_style, PlanetLook.RoadColor(planetTypeId, true));
                Color trailCol = PlanetLook.RoadColor(planetTypeId, false);
                _roadSurface.SetColor("_Stone", Color.Lerp(stoneBase, WarmStoneLift, 0.08f));
                _roadSurface.SetColor("_Joint", Color.Lerp(trailCol, RoadMortarAo, 0.52f));
                Color vergeBase = Color.Lerp(PlanetLook.GroundColor(planetTypeId), trailCol, 0.28f);
                _roadSurface.SetColor("_Verge", Color.Lerp(vergeBase, RoadMortarAo, 0.14f));
                _roadSurface.SetColor("_Glow", LaneGlow(_style.Region));
            }
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
            bool prevKeepReadable = SceneryMeshes.MeshData.KeepMeshReadableForTests;
            if (KeepMeshReadableForTests)
            {
                SceneryMeshes.MeshData.KeepMeshReadableForTests = true;
            }
            try
            {
#endif
            foreach (RunRoad road in layout.Roads)
            {
                _roads.Add(BuildRoad(road));
            }


            for (int i = 0; i < layout.Buildings.Count; i++)
            {
                RunBuilding building = layout.Buildings[i];
                _buildings.Add(BuildBuilding(building, i, layout.Settlements[building.Settlement]));
            }


            foreach (RunSettlement s in layout.Settlements)
            {
                if (s.Domain == SettlementDomain.SkyIsland && s.BuildingCount > 0)
                {
                    BuildSkyDeck(layout, s);
                }
            }


            BuildWalls(layout);
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
            }
            finally
            {
                SceneryMeshes.MeshData.KeepMeshReadableForTests = prevKeepReadable;
            }
#endif
        }


        /// <summary>Road surface drawn by ToonRoad; values are the shader's style ids.</summary>
        internal enum RoadStyle
        {
            Dirt = 0,
            Gravel = 1,
            Cobble = 2,
            Flagstone = 3,
            Brick = 4,
            Paved = 5,
            Boardwalk = 6,
            GlowLane = 7,
        }


        private static float AcrossOf(int column) => Across[column];


        // PA-23: Crisp, strictly low-profile chamfered curb & subtle crown lift across the 9-column road ribbon.
        private static float RoadCurbProfileM(RoadStyle style, RoadClass roadClass, int column)
        {
            if (style == RoadStyle.Dirt) return 0f;
            bool pavedMain = roadClass == RoadClass.Main && style != RoadStyle.Gravel;
            return column switch
            {
                4 => pavedMain ? PavedCrownLiftM : PavedCrownLiftM * 0.55f,
                3 or 5 => pavedMain ? PavedCrownLiftM * 0.78f : PavedCrownLiftM * 0.42f,
                2 or 6 => pavedMain ? PavedGutterLiftM : PavedGutterLiftM * 0.5f,
                1 or 7 => pavedMain ? PavedCurbLiftM : TrailCurbLiftM,
                _ => 0f,
            };
        }


        // PA-23: Warm-sunlit crown & curb top vs. cool indigo-violet gutter/verge AO tint, preserving overlay alpha.
        private static Color RoadVertexColor(Color overlay, int column, RoadStyle style)
        {
            if (style == RoadStyle.Dirt) return overlay;
            Color tint = column switch
            {
                4 => new Color(1.03f, 1.01f, 0.96f, 1f),
                3 or 5 => new Color(1.01f, 1.00f, 0.97f, 1f),
                1 or 7 => new Color(1.04f, 1.01f, 0.95f, 1f),
                2 or 6 => new Color(0.91f, 0.90f, 0.96f, 1f),
                _ => new Color(0.84f, 0.82f, 0.93f, 1f),
            };
            return new Color(
                math.saturate(overlay.r * tint.r),
                math.saturate(overlay.g * tint.g),
                math.saturate(overlay.b * tint.b),
                overlay.a);
        }


        // REQ: settlement-structures.md 地區×時代 (道路造型暫定) — the planet's era paves its main roads; trails are one step
        // humbler. Region swaps setts for what its builders quarry (basalt flags on the lava world, sandstone slabs on
        // the crystal world).
        internal static RoadStyle StyleFor(in ArchPlanetStyle style, RoadClass roadClass)
        {
            bool main = roadClass != RoadClass.Trail;
            RoadStyle paving = style.Era switch
            {
                ArchEra.Primal => RoadStyle.Dirt,
                ArchEra.Agrarian => main ? RoadStyle.Gravel : RoadStyle.Dirt,
                ArchEra.Mercantile => main ? RoadStyle.Cobble : RoadStyle.Gravel,
                ArchEra.Industrial => main ? RoadStyle.Brick : RoadStyle.Gravel,
                ArchEra.Steampunk => main ? RoadStyle.Brick : RoadStyle.Cobble,
                ArchEra.Future => main ? RoadStyle.GlowLane : RoadStyle.Paved,
                ArchEra.Wasteland => main ? RoadStyle.Paved : RoadStyle.Dirt,
                _ => main ? RoadStyle.Flagstone : RoadStyle.Dirt,
            };
            if (paving == RoadStyle.Cobble && (style.Region == ArchRegion.Lava || style.Region == ArchRegion.Crystal))
            {
                return RoadStyle.Flagstone;
            }


            return paving;
        }


        // Swamp crossings become boardwalks wherever builders lay wood; future roads keep their lanes over it.
        internal static RoadStyle StyleOn(RoadStyle paving, string terrain)
        {
            if (terrain == "swamp" && paving != RoadStyle.GlowLane && paving != RoadStyle.Paved) return RoadStyle.Boardwalk;
            return paving;
        }


        private static RoadStyle BridgeStyle(RoadStyle paving) =>
            paving == RoadStyle.Dirt || paving == RoadStyle.Gravel ? RoadStyle.Boardwalk
            : paving == RoadStyle.Cobble ? RoadStyle.Flagstone : paving;


        // rgb = what drifts over the road there, a = how much; white with a = 0 elsewhere (fallback shaders multiply rgb).
        internal static Color OverlayOn(string terrain) => terrain switch
        {
            "desert" or "canyon" => new Color(0.86f, 0.74f, 0.52f, 0.55f),
            "glacier" or "ice_field" or "tundra" or "cirque" => new Color(0.93f, 0.95f, 0.98f, 0.5f),
            "forest" or "river_valley" => new Color(0.46f, 0.34f, 0.2f, 0.28f),
            "volcano_foothills" or "basalt_terrace" or "rift_valley" => new Color(0.24f, 0.22f, 0.21f, 0.35f),
            "archipelago" or "fjord" => new Color(0.84f, 0.8f, 0.66f, 0.25f),
            _ => new Color(1f, 1f, 1f, 0f),
        };


        // Brick, asphalt and future lanes have their own colours; stone and soil take the planet's road colour.
        private static Color PaveColor(in ArchPlanetStyle style, Color soil) => StyleFor(style, RoadClass.Main) switch
        {
            RoadStyle.Brick => Color.Lerp(soil, new Color(0.62f, 0.32f, 0.24f), 0.6f),
            RoadStyle.GlowLane => Color.Lerp(soil, new Color(0.86f, 0.88f, 0.9f), 0.7f),
            RoadStyle.Paved => Color.Lerp(soil, new Color(0.24f, 0.24f, 0.26f), 0.75f),
            _ => soil,
        };


        private static Color LaneGlow(ArchRegion region) => region switch
        {
            ArchRegion.Lava => new Color(1f, 0.5f, 0.2f),
            ArchRegion.Twilight => new Color(0.75f, 0.5f, 1f),
            ArchRegion.Crystal => new Color(0.4f, 1f, 0.85f),
            _ => new Color(0.45f, 0.85f, 1f),
        };


        private Material RoadMaterial(Color soil) => _sceneryShader == null ? MaterialFor(soil, 0f) :
            Own(PlanetLook.SceneryMaterial(_sceneryShader, soil, soil, 0f, 0f, 0f, 0f));


        private GameObject BuildRoad(RunRoad road)
        {
            var centres = new List<float3>();
            var bridges = new List<bool>();
            IReadOnlyList<float3> pts = road.Points;
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                int steps = math.max(1, (int)math.ceil(math.distance(pts[i], pts[i + 1]) * _config.Radius / SampleM));
                for (int s = 0; s < steps; s++)
                {
                    float t = (float)s / steps;
                    centres.Add(math.normalize(math.lerp(pts[i], pts[i + 1], t)));
                    // A row between a land and a sea vertex counts as bridge, so the deck starts on the shore.
                    bridges.Add(road.Bridge[i] || road.Bridge[i + 1]);
                }
            }


            centres.Add(pts[pts.Count - 1]);
            bridges.Add(road.Bridge[pts.Count - 1]);


            int rows = centres.Count;
            float3 origin = _config.ToWorld(centres[0], _groundAltitude(centres[0]));
            var vertices = new Vector3[rows * Columns];
            var colors = new Color[vertices.Length];
            var uv = new Vector2[vertices.Length];
            var surface = new Vector4[vertices.Length];
            var column = new float3[Columns];
            var ground = new float[Columns];
            var sides = new float3[rows];
            var decks = new float[rows];
            var floors = new float[rows];
            var centreAlt = new float[rows];
            bool anyBridge = false;
            float halfWidth = road.WidthM * 0.5f;
            RoadStyle baseStyle = StyleFor(_style, road.Class);
            float wear = math.saturate(ArchitectureMeshes.EraWear(road.Class == RoadClass.Trail && _style.Era != ArchEra.Future
                ? ArchEra.Ancient : _style.Era).damage + (road.Class == RoadClass.Main ? 0f : 0.15f));
            float along = 0f;
            for (int r = 0; r < rows; r++)
            {
                float3 up = centres[r];
                float3 ahead = centres[math.min(r + 1, rows - 1)] - centres[math.max(r - 1, 0)];
                float3 side = math.normalize(math.cross(up, ahead));
                float rowMax = float.MinValue;
                float rowMin = float.MaxValue;
                float3 site = up * _config.Radius;
                float left = _groundAltitude(math.normalize(site - side * halfWidth));
                float right = _groundAltitude(math.normalize(site + side * halfWidth));
                // On a traverse the uphill bank encroaches on the shoulder; stay inside the scatter clearance.
                float crossGrade = math.clamp((right - left) / road.WidthM, -1f, 1f);
                if (r > 0) along += math.distance(centres[r - 1], up) * _config.Radius;
                centreAlt[r] = _groundAltitude(up);


                // REQ: settlement-structures.md 地區×時代 — the landform the road crosses overrides the era's paving
                // where people would build differently (boardwalks over swamp) and drifts sand, snow or leaves over it.
                string terrain = _terrainAt?.Invoke(up);
                RoadStyle style = bridges[r] ? BridgeStyle(baseStyle) : StyleOn(baseStyle, terrain);
                Color overlay = OverlayOn(terrain);
                for (int c = 0; c < Columns; c++)
                {
                    float across = AcrossOf(c);
                    float offsetM = across * halfWidth;
                    if (!bridges[r] && math.abs(across) <= 1f)
                    {
                        offsetM *= 0.95f + 0.05f * noise.snoise(site * 0.22f + c)
                            - 0.15f * math.max(0f, math.sign(offsetM) * crossGrade);
                    }


                    column[c] = math.normalize(up + side * (offsetM / _config.Radius));
                    ground[c] = _groundAltitude(column[c]);
                    if (math.abs(across) <= 1f)
                    {
                        rowMax = math.max(rowMax, ground[c]);
                        rowMin = math.min(rowMin, ground[c]);
                    }


                    int v = r * Columns + c;
                    uv[v] = new Vector2(along, across);
                    colors[v] = RoadVertexColor(overlay, c, style);
                    surface[v] = new Vector4((float)style, 0f, wear, road.WidthM);
                }


                sides[r] = side;
                decks[r] = math.max(BridgeDeckM, rowMax + DeckLiftM);
                floors[r] = rowMin;
                anyBridge |= bridges[r];


                for (int c = 0; c < Columns; c++)
                {
                    // Decks stay flat across their width; on land each column drapes over its own ground with subtle
                    // chamfered curb relief so paved edges catch top-down light cleanly.
                    float curbLift = bridges[r] ? 0f : RoadCurbProfileM(style, road.Class, c);
                    float alt = bridges[r] ? decks[r] : ground[c] + RoadLiftM + curbLift;
                    float3 p = _config.ToWorld(column[c], alt) - origin;
                    vertices[r * Columns + c] = new Vector3(p.x, p.y, p.z);
                }
            }


            // Grade per row (rise per metre along the road) for the shader's steps on steep stone paths.
            for (int r = 0; r < rows; r++)
            {
                int a = math.max(r - 2, 0), b = math.min(r + 2, rows - 1);
                float run = math.max(1e-3f, (uv[b * Columns].x - uv[a * Columns].x));
                float grade = (centreAlt[b] - centreAlt[a]) / run;
                for (int c = 0; c < Columns; c++)
                {
                    Vector4 s4 = surface[r * Columns + c];
                    s4.y = grade;
                    surface[r * Columns + c] = s4;
                }
            }


            var triangles = new int[(rows - 1) * (Columns - 1) * 6];
            int k = 0;
            for (int r = 0; r + 1 < rows; r++)
            {
                for (int c = 0; c + 1 < Columns; c++)
                {
                    int a = r * Columns + c;
                    int b = a + Columns;
                    // cross(ahead, side) == up, so (a, b, a+1) winds front-facing toward the sky.
                    triangles[k++] = a;
                    triangles[k++] = b;
                    triangles[k++] = a + 1;
                    triangles[k++] = a + 1;
                    triangles[k++] = b;
                    triangles[k++] = b + 1;
                }
            }


            var mesh = new Mesh { name = "Road" };
            if (vertices.Length > ushort.MaxValue)
            {
                mesh.indexFormat = IndexFormat.UInt32;
            }


            mesh.vertices = vertices;
            mesh.colors = colors;
            mesh.uv = uv;
            mesh.SetUVs(1, surface);
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            if (Application.isPlaying
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
                && !KeepMeshReadableForTests
#endif
               )
            {
                mesh.UploadMeshData(true);
            }


            _meshes.Add(mesh);


            var go = new GameObject(road.Class == RoadClass.Main ? "Road_Main" : "Road_Trail");
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(new Vector3(origin.x, origin.y, origin.z), Quaternion.identity);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _roadSurface != null ? _roadSurface : road.Class == RoadClass.Main ? _mainRoad : _trail;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            if (anyBridge)
            {
                BuildBridge(go.transform, origin, road.WidthM * 0.5f, centres, sides, bridges, decks, floors);
            }


            return go;
        }


        // Masonry for every run of bridge rows: a parapet on both edges whose outer face drops to an arch between
        // piers, a pier every PierEvery rows standing on the sea floor, and lamp posts. Rows are 1 m apart.
        private void BuildBridge(Transform road, float3 origin, float halfWidthM, List<float3> centres, float3[] sides,
            List<bool> bridges, float[] decks, float[] floors)
        {
            // Split at complete spans so an ocean crossing doesn't submit its entire length to every shadow cascade.
            const int sectionRows = 12 * PierEvery;
            int rows = centres.Count;
            int start = -1;
            for (int r = 0; r <= rows; r++)
            {
                bool on = r < rows && bridges[r];
                if (on && start < 0)
                {
                    start = r;
                }
                else if (!on && start >= 0)
                {
                    for (int first = start; first < r - 1; first += sectionRows)
                    {
                        var stone = new ArchitectureMeshes.Geo();
                        var glow = new ArchitectureMeshes.Geo();
                        int last = math.min(first + sectionRows, r - 1);
                        BridgeRun(stone, glow, origin, halfWidthM, centres, sides, decks, floors, first, last, last == r - 1);
                        EmitBridgeSection(road, centres[0], stone, glow);
                    }


                    start = -1;
                }
            }
        }

        private void EmitBridgeSection(Transform road, float3 up, ArchitectureMeshes.Geo stone, ArchitectureMeshes.Geo glow)
        {
            var data = new SceneryMeshes.MeshData(2);
            data.Reserve(stone.Part.T.Count + glow.Part.T.Count);
            data.EmitFaceted(stone.Part, 0, 0.8f, null);
            data.EmitFaceted(glow.Part, 1, 0.8f, null);
            Mesh mesh = data.ToMesh("Bridge");
            // PA-23: Warm sunlit coping & top highlights vs. cool indigo-violet waterline/under-arch AO.
            ApplyBridgeMiniatureContrast(mesh, up);
            if (Application.isPlaying
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
                && !KeepMeshReadableForTests
#endif
               )
            {
                mesh.UploadMeshData(true);
            }


            _meshes.Add(mesh);
            var go = new GameObject("Bridge");
            go.transform.SetParent(road, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            if (_bridgeMaterials == null)
            {
                _bridgeMaterials = _sceneryShader != null
                    ? new[]
                    {
                        Own(PlanetLook.SceneryMaterial(_sceneryShader, BridgeStone, BridgeMoss, 0.72f, 0f, 0f, 0f)),
                        Own(PlanetLook.SceneryMaterial(_sceneryShader, BridgeLamp, BridgeLamp, 0f, 0f, 0f, 1.25f)),
                    }
                    : new[] { MaterialFor(BridgeStone, 0f), MaterialFor(BridgeLamp, 0f) };
            }


            MeshRenderer bridgeRenderer = go.AddComponent<MeshRenderer>();
            bridgeRenderer.sharedMaterials = _bridgeMaterials;
            bridgeRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            bridgeRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }


        private void BridgeRun(ArchitectureMeshes.Geo stone, ArchitectureMeshes.Geo glow, float3 origin, float halfWidthM,
            List<float3> centres, float3[] sides, float[] decks, float[] floors, int first, int last, bool finalSection)
        {
            // Shared edge vertices belong to both sections, posts and piers only to the following one.
            int lastPost = finalSection ? last : last - 1;
            float3 At(int r, float lateralM, float alt) =>
                _config.ToWorld(math.normalize(centres[r] + sides[r] * (lateralM / _config.Radius)), alt) - origin;


            // How far the outer face hangs below the deck: shallow at mid-span, down to the pier at each end of a span.
            float Drop(int r)
            {
                float t = ((r - first) % PierEvery) / (float)PierEvery;
                float x = 2f * t - 1f;
                float arch = 0.5f + ArchRiseM * (1f - math.sqrt(math.max(0f, 1f - x * x)));
                return math.min(arch, math.max(0.5f, decks[r] - floors[r] + 0.5f));
            }


            for (int e = -1; e <= 1; e += 2)
            {
                float inner = e * (halfWidthM - 0.05f), outer = e * (halfWidthM + ParapetWidthM);
                // PA-23: Chamfered coping overhang and low-profile inner curbstone wheel-guard.
                float outerCap = e * (halfWidthM + ParapetWidthM + ParapetCopingOverhangM);
                float innerCap = e * (halfWidthM - 0.05f - ParapetCopingOverhangM * 0.7f);
                float curbInner = e * math.max(0.25f, halfWidthM - 0.05f - BridgeCurbWidthM);
                int count = last - first + 1;
                var low = new int[count];
                var outShoulder = new int[count];
                var outCapEdge = new int[count];
                var outTop = new int[count];
                var inTop = new int[count];
                var inCapEdge = new int[count];
                var inShoulder = new int[count];
                var inCurbTop = new int[count];
                var curbLip = new int[count];
                var curbFoot = new int[count];
                for (int r = first; r <= last; r++)
                {
                    int i = r - first;
                    float deck = decks[r], foot = deck - Drop(r);
                    float capBase = deck + ParapetM - ParapetCopingHeightM;
                    float capTop = deck + ParapetM + 0.03f;
                    // Weed and damp climb the stone from the waterline (accent mask = 1 − a).
                    low[i] = stone.V(At(r, outer, foot), 0.58f, math.saturate((foot + 0.2f) / 1.5f));
                    outShoulder[i] = stone.V(At(r, outer, capBase), 0.94f, 1f);
                    outCapEdge[i] = stone.V(At(r, outerCap, capBase + 0.02f), 0.98f, 1f);
                    outTop[i] = stone.V(At(r, outer, capTop), 1.06f, 1f);
                    inTop[i] = stone.V(At(r, inner, capTop), 1.06f, 0.80f);
                    inCapEdge[i] = stone.V(At(r, innerCap, capBase + 0.02f), 0.96f, 0.85f);
                    inShoulder[i] = stone.V(At(r, inner, capBase), 0.88f, 0.92f);
                    inCurbTop[i] = stone.V(At(r, inner, deck + BridgeCurbHeightM), 0.82f, 1f);
                    curbLip[i] = stone.V(At(r, curbInner, deck + BridgeCurbHeightM * 0.72f), 0.96f, 1f);
                    curbFoot[i] = stone.V(At(r, curbInner, deck - 0.05f), 0.72f, 1f);
                }


                for (int i = 0; i + 1 < count; i++)
                {
                    int r = first + i;
                    float3 up = centres[r], side = sides[r] * e;
                    float blockVar = (i / 2 & 1) == 0 ? 1f : 0.95f;
                    stone.Quad(low[i], low[i + 1], outShoulder[i + 1], outShoulder[i], side, blockVar);
                    stone.Quad(outShoulder[i], outShoulder[i + 1], outCapEdge[i + 1], outCapEdge[i], side - up * 0.45f, 0.86f);
                    stone.Quad(outCapEdge[i], outCapEdge[i + 1], outTop[i + 1], outTop[i], side + up * 0.65f, 1.04f);
                    stone.Quad(outTop[i], outTop[i + 1], inTop[i + 1], inTop[i], up, 1.07f);
                    stone.Quad(inTop[i], inTop[i + 1], inCapEdge[i + 1], inCapEdge[i], -side + up * 0.65f, 1.01f);
                    stone.Quad(inCapEdge[i], inCapEdge[i + 1], inShoulder[i + 1], inShoulder[i], -side - up * 0.45f, 0.82f);
                    stone.Quad(inShoulder[i], inShoulder[i + 1], inCurbTop[i + 1], inCurbTop[i], -side, 0.88f);
                    stone.Quad(inCurbTop[i], inCurbTop[i + 1], curbLip[i + 1], curbLip[i], up - side * 0.35f, 1.02f);
                    stone.Quad(curbLip[i], curbLip[i + 1], curbFoot[i + 1], curbFoot[i], -side, 0.80f);
                }


                for (int r = first; r <= lastPost; r++)
                {
                    if ((r - first) % LampEvery != 0)
                    {
                        continue;
                    }


                    float3 up = centres[r], side = sides[r];
                    float3 forward = math.cross(side, up);
                    float3 foot = At(r, e * (halfWidthM + ParapetWidthM * 0.5f - 0.03f), decks[r] - 0.2f);
                    // PA-23: Grounded plinth + main stone pier + chamfered cap for crisp miniature lamp silhouette.
                    Post(stone, foot, side, forward, up, 0.33f, 0.28f, 0.72f, 0.88f);
                    Post(stone, foot + up * 0.28f, side, forward, up, 0.26f, ParapetM + 0.37f, 0.84f, 1.02f);
                    Post(stone, foot + up * (ParapetM + 0.63f), side, forward, up, 0.31f, 0.09f, 0.96f, 1.08f);
                    if ((r - first) % (LampEvery * 2) == 0)
                    {
                        Post(glow, foot + up * (ParapetM + 0.72f), side, forward, up, 0.17f, 0.36f, 1.02f, 1.14f);
                    }
                }
            }


            for (int r = first; r <= lastPost; r += PierEvery)
            {
                float top = decks[r] - 0.45f, bottom = floors[r] - 1f;
                if (top - bottom < 1.2f)
                {
                    continue; // the deck already rests on the shore here
                }


                float3 up = centres[r], side = sides[r];
                float3 forward = math.cross(side, up);
                float3 head = At(r, 0f, top), foot = At(r, 0f, bottom);
                float half = halfWidthM + ParapetWidthM;
                var c = new float3[8];
                for (int k = 0; k < 4; k++)
                {
                    float sx = k == 0 || k == 3 ? -1f : 1f, sz = k < 2 ? -1f : 1f;
                    c[k] = foot + side * (sx * half * 1.14f) + forward * (sz * 1.18f);
                    c[4 + k] = head + side * (sx * half) + forward * (sz * 0.85f);
                }


                PostFaces(stone, c, 0.54f, 0.90f, math.saturate((bottom + 0.2f) / 1.5f), 1f);


                // PA-23: Stepped masonry capital collar below the bridge springline.
                float3 capFoot = At(r, 0f, top - 0.22f);
                float3 capHead = At(r, 0f, top + 0.06f);
                for (int k = 0; k < 4; k++)
                {
                    float sx = k == 0 || k == 3 ? -1f : 1f, sz = k < 2 ? -1f : 1f;
                    c[k] = capFoot + side * (sx * half * 1.07f) + forward * (sz * 0.96f);
                    c[4 + k] = capHead + side * (sx * half * 1.03f) + forward * (sz * 0.90f);
                }


                PostFaces(stone, c, 0.82f, 1.02f, 1f, 1f);
            }
        }


        private static void Post(ArchitectureMeshes.Geo geo, float3 foot, float3 side, float3 forward, float3 up, float half,
            float height, float toneFoot, float toneHead)
        {
            var c = new float3[8];
            for (int k = 0; k < 4; k++)
            {
                float sx = k == 0 || k == 3 ? -1f : 1f, sz = k < 2 ? -1f : 1f;
                c[k] = foot + side * (sx * half) + forward * (sz * half);
                c[4 + k] = c[k] + up * height;
            }


            PostFaces(geo, c, toneFoot, toneHead, 1f, 1f);
        }


        // Four sides and a cap of a box given as a ring of four corners and the ring above it.
        private static void PostFaces(ArchitectureMeshes.Geo geo, float3[] c, float toneFoot, float toneHead, float accentFoot,
            float accentHead)
        {
            float3 inside = float3.zero;
            foreach (float3 p in c)
            {
                inside += p * 0.125f;
            }


            for (int k = 0; k < 4; k++)
            {
                int n = (k + 1) & 3;
                geo.Quad(geo.V(c[k], toneFoot, accentFoot), geo.V(c[n], toneFoot, accentFoot), geo.V(c[4 + n], toneHead, accentHead),
                    geo.V(c[4 + k], toneHead, accentHead), (c[k] + c[n] + c[4 + n] + c[4 + k]) * 0.25f - inside, (k & 1) == 0 ? 1f : 0.94f);
            }


            geo.Quad(geo.V(c[4], toneHead, accentHead), geo.V(c[5], toneHead, accentHead), geo.V(c[6], toneHead, accentHead),
                geo.V(c[7], toneHead, accentHead), (c[4] + c[5] + c[6] + c[7]) * 0.25f - inside, 1.04f);
        }


        private GameObject BuildBuilding(RunBuilding b, int index, RunSettlement settlement)
        {
            float3 up = b.Direction;
            float3 across = math.normalize(math.cross(up, b.Facing));
            bool isSky = settlement.Domain == SettlementDomain.SkyIsland;
            float lo = isSky ? settlement.AltitudeM : _groundAltitude(up);
            float hi = lo;
            if (!isSky)
            {
                for (int i = 0; i < 4; i++)
                {
                    float3 corner = b.Facing * ((i & 1) == 0 ? 0.5f : -0.5f) * b.DepthM +
                                    across * ((i & 2) == 0 ? 0.5f : -0.5f) * b.WidthM;
                    float alt = _groundAltitude(math.normalize(up + corner / _config.Radius));
                    lo = math.min(lo, alt);
                    hi = math.max(hi, alt);
                }
            }


            float baseAlt = lo - SinkM;
            float3 world = _config.ToWorld(up, baseAlt);
            var root = new GameObject("Building_" + b.Kind);
            root.transform.SetParent(transform, false);
            root.transform.SetPositionAndRotation(new Vector3(world.x, world.y, world.z),
                Quaternion.LookRotation((Vector3)b.Facing, (Vector3)up));


            // Local frame: +Z = Facing (entrance), +Y = planet up, +X = across. The slope (hi − lo) is added below the
            // entrance floor so the uphill side still shows full storeys.
            ArchPlanetStyle settlementStyle = _settlementStyles[settlement.Index];
            ArchEra era = ArchitectureMeshes.SettlementEra(settlementStyle, settlement.Kind);
            // Golden-ratio stride: neighbouring lots get unrelated variation streams from one planet seed.
            var spec = new ArchSpec(b.Kind, settlementStyle.Tradition, era, b.WidthM, b.DepthM, b.Storeys, hi - lo + SinkM,
                _seed ^ ((ulong)(index + 1) * 0x9E3779B97F4A7C15ul), _mixes[settlement.Index]);
            Vector3 body = ArchitectureMeshes.BodySize(spec);
            string overrideKey = BuildingOverrideKey(b.Kind, index);
            string eraHint = BuildingOverrideEraHint(era);
            GameObject modBuilding = null;
            GameObject modBuildingLod1 = null;
            bool usedModularBuilding = _assetOverrides != null && !string.IsNullOrEmpty(overrideKey) &&
                !string.IsNullOrEmpty(eraHint) &&
                SettlementModularKit.TryAssembleBuilding(
                    _assetOverrides,
                    overrideKey,
                    settlementStyle.Tradition.ToString(),
                    eraHint,
                    new SettlementTintPalette(Color.white, Color.white, Color.white, Color.white, 0f),
                    root.transform,
                    out modBuilding,
                    out modBuildingLod1,
                    targetHeightM: body.y,
                    maxFootprintRadiusM: math.min(b.WidthM, b.DepthM) * 0.55f);
            if (usedModularBuilding && modBuilding != null)
            {
                if (modBuildingLod1 != null)
                {
                    if (Application.isPlaying) Destroy(modBuildingLod1);
                    else DestroyImmediate(modBuildingLod1);
                }
            }
            else if (_assetOverrides != null && !string.IsNullOrEmpty(overrideKey) && !string.IsNullOrEmpty(eraHint) &&
                _assetOverrides.TryResolveVariant(AssetDomain.Settlements, overrideKey, settlementStyle.Tradition.ToString(),
                    eraHint, 0, (uint)index, out AssetOverrideEntry ov) &&
                ov.prefab != null)
            {
                AssetOverrideTable.InstantiateVisual(ov, root.transform, "Model", body.y,
                    math.min(b.WidthM, b.DepthM) * 0.55f);
            }
            else
            {
                Mesh mesh = ArchitectureMeshes.Build(spec);
                // PA-23: Grounded cool indigo-violet base plinth AO + warm sunlit roof/ledge lift for 6-12 m diorama depth.
                ApplyBuildingMiniatureContrast(mesh, body.y, hi - lo + SinkM);
                if (Application.isPlaying
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
                    && !KeepMeshReadableForTests
#endif
                   )
                {
                    mesh.UploadMeshData(true);
                }


                _meshes.Add(mesh);
                root.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer buildingRenderer = root.AddComponent<MeshRenderer>();
                buildingRenderer.sharedMaterials = MaterialsFor(era, b.Kind, settlement.Index);
                buildingRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                buildingRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            }
            // One box on the rule layer's footprint: the character stops where creatures do (planet-world.md#道路與建築);
            // roofs and porches overhang it without blocking.
            var box = root.AddComponent<BoxCollider>();
            box.size = body;
            box.center = new Vector3(0f, body.y * 0.5f, 0f);
            return root;
        }

        private static string BuildingOverrideEraHint(ArchEra era) => era switch
        {
            ArchEra.Agrarian or ArchEra.Mercantile => "Medieval",
            _ => era.ToString(),
        };

        private static string BuildingOverrideKey(BuildingKind kind, int index) => kind switch
        {
            BuildingKind.House => (index & 1) == 0 ? "CottageHouse" : "TavernInn",
            BuildingKind.Hall => (index & 1) == 0 ? "GuildHall" : "MarketStall",
            BuildingKind.Tower => (index % 3) switch
            {
                0 => "Watchtower",
                1 => "AlchemyTower",
                _ => "Windmill",
            },
            BuildingKind.Factory => "SmithyForge",
            BuildingKind.Pillar => (index & 1) == 0 ? "AstralObelisk" : "ShrineWell",
            BuildingKind.Tent => "MarketStall",
            _ => string.Empty,
        };


        private void BuildSkyDeck(RunLayout layout, RunSettlement s)
        {
            float maxDistM = LayoutClearance.MinSettlementRadiusM;
            int end = math.min(s.FirstBuilding + s.BuildingCount, layout.Buildings.Count);
            for (int i = s.FirstBuilding; i < end; i++)
            {
                RunBuilding b = layout.Buildings[i];
                float distM = math.distance(s.Center, b.Direction) * _config.Radius;
                float halfDiagM = 0.5f * math.sqrt(b.WidthM * b.WidthM + b.DepthM * b.DepthM);
                maxDistM = math.max(maxDistM, distM + halfDiagM + LayoutClearance.SettlementApronM);
            }


            const float thicknessM = 3f;
            float3 world = _config.ToWorld(s.Center, s.AltitudeM);
            PlanetFrame frame = PlanetFrame.FromUp(s.Center);
            var deck = new GameObject("SkyIslandDeck_" + s.Index);
            deck.transform.SetParent(transform, false);
            deck.transform.SetPositionAndRotation(new Vector3(world.x, world.y, world.z),
                Quaternion.LookRotation((Vector3)frame.North, (Vector3)s.Center));
            Mesh mesh = BuildDiscMesh(maxDistM, thicknessM);
            if (Application.isPlaying
#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
                && !KeepMeshReadableForTests
#endif
               )
            {
                mesh.UploadMeshData(true);
            }


            _meshes.Add(mesh);
            deck.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer deckRenderer = deck.AddComponent<MeshRenderer>();
            deckRenderer.sharedMaterial = _mainRoad;
            deckRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            deckRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            var collider = deck.AddComponent<BoxCollider>();
            collider.size = new Vector3(maxDistM * 2f, thicknessM, maxDistM * 2f);
            collider.center = new Vector3(0f, -thicknessM * 0.5f, 0f);
        }


        // PA-23: Tiered 24-sided Clash Royale diorama floating-island deck with low-profile chamfered curb rim,
        // layered stone cornice border, warm sunlit top deck, and cool purple-indigo underside AO.
        private static Mesh BuildDiscMesh(float radiusM, float thicknessM)
        {
            const int sides = 24;
            var verts = new List<Vector3>(sides * 12 + 2);
            var cols = new List<Color>(sides * 12 + 2);
            var tris = new List<int>(sides * 36);


            Color topCenter = new Color(1.06f, 1.03f, 0.95f, 1f);
            Color topBorder = new Color(0.99f, 0.97f, 0.92f, 1f);
            Color curbBevelIn = new Color(0.92f, 0.90f, 0.96f, 1f);
            Color curbTop = new Color(1.08f, 1.04f, 0.94f, 1f);
            Color corniceLip = new Color(0.86f, 0.85f, 0.94f, 1f);
            Color underShelf = new Color(0.70f, 0.68f, 0.86f, 1f);
            Color keelCol = new Color(0.56f, 0.54f, 0.76f, 1f);
            Color tipCol = new Color(0.48f, 0.46f, 0.68f, 1f);


            float rInner = radiusM * 0.90f;
            float rCurbIn = radiusM * 0.935f;
            float rCurbOut = radiusM * 0.985f;
            float rCornice = radiusM * 1.02f;
            float rShelf = radiusM * 0.88f;
            float rKeel = radiusM * 0.58f;


            const float curbH = 0.075f;
            const float corniceY = -0.20f;
            float shelfY = -thicknessM * 0.38f;
            float keelY = -thicknessM;
            float tipY = -thicknessM * 1.12f;


            int AddRing(float r, float y, Color col)
            {
                int start = verts.Count;
                for (int i = 0; i < sides; i++)
                {
                    float ang = i * (2f * math.PI / sides);
                    verts.Add(new Vector3(math.cos(ang) * r, y, math.sin(ang) * r));
                    cols.Add(col);
                }
                return start;
            }


            void StitchBand(int ringA, int ringB)
            {
                for (int i = 0; i < sides; i++)
                {
                    int next = (i + 1) % sides;
                    int a0 = ringA + i;
                    int a1 = ringA + next;
                    int b0 = ringB + i;
                    int b1 = ringB + next;
                    tris.Add(a0);
                    tris.Add(a1);
                    tris.Add(b0);
                    tris.Add(a1);
                    tris.Add(b1);
                    tris.Add(b0);
                }
            }


            // Center cap (+Y) and bottom tip (-Y)
            int centerTop = verts.Count;
            verts.Add(Vector3.zero);
            cols.Add(topCenter);
            int centerBot = verts.Count;
            verts.Add(new Vector3(0f, tipY, 0f));
            cols.Add(tipCol);


            // 1. Flat walkable plaza top disc
            int r0 = AddRing(rInner, 0f, topBorder);
            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                tris.Add(centerTop);
                tris.Add(r0 + next);
                tris.Add(r0 + i);
            }


            // 2. Crisp inner chamfer up to low-profile curbstone rim (separate rings for crisp faceted normals)
            int r1a = AddRing(rInner, 0f, curbBevelIn);
            int r1b = AddRing(rCurbIn, curbH, curbTop);
            StitchBand(r1a, r1b);


            // 3. Flat warm-sunlit curbstone top rim
            int r2a = AddRing(rCurbIn, curbH, curbTop);
            int r2b = AddRing(rCurbOut, curbH, curbTop);
            StitchBand(r2a, r2b);


            // 4. Outer chamfered cornice bevel
            int r3a = AddRing(rCurbOut, curbH, curbTop);
            int r3b = AddRing(rCornice, corniceY, corniceLip);
            StitchBand(r3a, r3b);


            // 5. Recessed underside tier (layered tabletop board thickness)
            int r4a = AddRing(rCornice, corniceY, corniceLip);
            int r4b = AddRing(rShelf, shelfY, underShelf);
            StitchBand(r4a, r4b);


            // 6. Tapered floating rock keel
            int r5a = AddRing(rShelf, shelfY, underShelf);
            int r5b = AddRing(rKeel, keelY, keelCol);
            StitchBand(r5a, r5b);


            // 7. Bottom cap (-Y)
            int r6 = AddRing(rKeel, keelY, keelCol);
            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                tris.Add(centerBot);
                tris.Add(r6 + i);
                tris.Add(r6 + next);
            }


            var mesh = new Mesh { name = "SkyIslandDeck" };
            mesh.SetVertices(verts);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }


        // PA-23: Warm-sunlit top + cool purple-indigo grounding AO vertex contrast for bridge masonry.
        private static void ApplyBridgeMiniatureContrast(Mesh mesh, float3 upDir)
        {
            if (mesh == null || !mesh.isReadable) return;
            Vector3[] norms = mesh.normals;
            Color[] cols = mesh.colors;
            if (norms == null || norms.Length == 0 || cols == null || cols.Length != norms.Length) return;


            var up = new Vector3(upDir.x, upDir.y, upDir.z);
            for (int i = 0; i < cols.Length; i++)
            {
                Color c = cols[i];
                float upDot = Vector3.Dot(norms[i], up);
                Color tint = Color.white;
                if (upDot > 0.20f)
                {
                    float w = math.saturate((upDot - 0.20f) / 0.80f) * 0.22f;
                    tint = Color.Lerp(Color.white, WarmSunTop, w);
                }
                else if (upDot < -0.10f)
                {
                    float w = math.saturate((-upDot - 0.10f) / 0.90f) * 0.28f;
                    tint = Color.Lerp(Color.white, CoolIndigoAo, w);
                }


                // Deepen cool AO near waterline / lower masonry tones while preserving moss alpha mask.
                float lum = (c.r + c.g + c.b) * 0.3333333f;
                if (lum < 0.72f)
                {
                    float coolW = math.saturate((0.72f - lum) / 0.32f) * 0.24f;
                    tint = Color.Lerp(tint, CoolIndigoAo, coolW);
                }


                cols[i] = new Color(
                    math.saturate(c.r * tint.r),
                    math.saturate(c.g * tint.g),
                    math.saturate(c.b * tint.b),
                    c.a);
            }


            mesh.colors = cols;
        }


        // PA-23: Grounded cool purple-indigo base plinth AO + warm sunlit roof/ledge contrast for settlement buildings.
        private static void ApplyBuildingMiniatureContrast(Mesh mesh, float bodyHeightM, float plinthHeightM)
        {
            if (mesh == null || !mesh.isReadable) return;
            Vector3[] verts = mesh.vertices;
            Vector3[] norms = mesh.normals;
            Color[] cols = mesh.colors;
            if (verts == null || verts.Length == 0 || norms == null || norms.Length != verts.Length) return;
            if (cols == null || cols.Length != verts.Length)
            {
                cols = new Color[verts.Length];
                for (int i = 0; i < cols.Length; i++) cols[i] = Color.white;
            }


            float baseBandM = math.max(0.60f, plinthHeightM + 0.45f);
            float invHeight = 1f / math.max(1f, bodyHeightM);
            for (int i = 0; i < verts.Length; i++)
            {
                Color c = cols[i];
                float y = verts[i].y;
                float ny = norms[i].y;
                Color tint = Color.white;


                if (y < baseBandM)
                {
                    float baseT = 1f - math.saturate(y / baseBandM);
                    tint = Color.Lerp(tint, CoolIndigoAo, baseT * 0.28f);
                }


                if (ny > 0.30f)
                {
                    float topT = math.saturate((ny - 0.30f) / 0.70f) * (0.65f + 0.35f * math.saturate(y * invHeight));
                    tint = Color.Lerp(tint, WarmSunTop, topT * 0.20f);
                }
                else if (ny < -0.20f)
                {
                    float underT = math.saturate((-ny - 0.20f) / 0.80f);
                    tint = Color.Lerp(tint, CoolIndigoAo, underT * 0.22f);
                }


                cols[i] = new Color(
                    math.saturate(c.r * tint.r),
                    math.saturate(c.g * tint.g),
                    math.saturate(c.b * tint.b),
                    c.a);
            }


            mesh.colors = cols;
        }


        /// <summary>Hides building <paramref name="index"/> and its colliders (it was destroyed; destructibles.md#碰撞).</summary>
        /// <remarks>
        /// Pre: Configure ran; 0 &lt;= index &lt; Buildings.Count. Post: Buildings[index] is inactive (indices stay aligned
        ///      with RunLayout.Buildings). Side effects: deactivates a GameObject.
        /// </remarks>
        public void RemoveBuilding(int index)
        {
            Contract.Requires(index >= 0 && index < _buildings.Count, "index out of range");
            _buildings[index].SetActive(false);
        }


        private Material[] MaterialsFor(ArchEra era, BuildingKind kind, int settlement)
        {
            // Megaliths share one stone everywhere; everything else is coloured by its settlement's style mix (a
            // building's own shade is baked into its vertex colours, so one material set serves the whole settlement).
            int key = kind == BuildingKind.Pillar ? -1 : settlement;
            if (_styleMaterials.TryGetValue(key, out Material[] set))
            {
                return set;
            }


            ArchPlanetStyle settlementStyle = _settlementStyles[settlement];
            ArchPalette p = ArchitectureMeshes.PaletteFor(settlementStyle.Tradition, era, kind, _mixes[settlement]);
            Color warmGlow = Color.Lerp(p.Glow, WarmWindowLift, 0.12f);
            set = new Material[ArchitectureMeshes.SubMeshCount];
            if (_sceneryShader != null)
            {
                set[ArchitectureMeshes.WallSubMesh] =
                    Own(PlanetLook.SceneryMaterial(_sceneryShader, p.Wall, p.Weathering, p.WeatheringStrength, 0f, 0f, 0f));
                set[ArchitectureMeshes.RoofSubMesh] =
                    Own(PlanetLook.SceneryMaterial(_sceneryShader, p.Roof, p.Weathering, p.WeatheringStrength, 0f, 0f, 0f));
                set[ArchitectureMeshes.TrimSubMesh] = Own(PlanetLook.SceneryMaterial(_sceneryShader, p.Trim, p.Trim, 0f, 0f, 0f, 0f));
                set[ArchitectureMeshes.GlowSubMesh] = Own(PlanetLook.SceneryMaterial(_sceneryShader, warmGlow, warmGlow, 0f, 0f, 0f, 1.20f));
            }
            else
            {
                set[ArchitectureMeshes.WallSubMesh] = MaterialFor(p.Wall, 0.03f);
                set[ArchitectureMeshes.RoofSubMesh] = MaterialFor(p.Roof, 0.03f);
                set[ArchitectureMeshes.TrimSubMesh] = MaterialFor(p.Trim, 0.03f);
                set[ArchitectureMeshes.GlowSubMesh] = MaterialFor(warmGlow, 0.03f);
            }


            _styleMaterials[key] = set;
            return set;
        }


        private Material Own(Material material)
        {
            if (material != null)
            {
                material.enableInstancing = true;
            }


            _ownedMaterials.Add(material);
            return material;
        }


        private Material MaterialFor(Color color, float outlineWidthM)
        {
            if (!_materials.TryGetValue(color, out Material m))
            {
                m = PlanetLook.CreatureMaterial(_shader, color, outlineWidthM);
                m.enableInstancing = true;
                _materials[color] = m;
            }


            return m;
        }


        private void OnDestroy()
        {
            foreach (Material m in _materials.Values)
            {
                if (m != null)
                {
                    Destroy(m);
                }
            }


            foreach (Material m in _ownedMaterials)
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


        private static Color C(int rgb) =>
            new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f);
    }
}
