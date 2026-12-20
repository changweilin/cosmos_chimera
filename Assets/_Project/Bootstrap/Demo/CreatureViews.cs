using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.WorldGen;
using UnityEngine;
using UnityEngine.Rendering;


namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>What a view factory may use to choose and size the scene representation of one creature unit.</summary>
    /// <remarks>
    /// Pre: Def != null; BodyRadiusM > 0. Post: none. Side effects: none.
    /// Def identifies species and stage, so evolving in the lobby changes the view on the next run without extra state
    /// (REQ: art-asset-pipeline.md 宙獸定稿 path is keyed by line and stage).
    /// </remarks>
    internal readonly struct CreatureViewRequest
    {
        public readonly CreatureDef Def;
        public readonly bool Ally;
        public readonly SpawnRole Role;
        public readonly float BodyRadiusM;


        /// <summary>Individual cosmetic traits (planet-world.md#自然生物): appearance only, never the hitbox.</summary>
        public readonly IndividualLook Look;


        public CreatureViewRequest(CreatureDef def, bool ally, SpawnRole role, float bodyRadiusM)
            : this(def, ally, role, bodyRadiusM, IndividualLook.Neutral)
        {
        }


        public CreatureViewRequest(CreatureDef def, bool ally, SpawnRole role, float bodyRadiusM, IndividualLook look)
        {
            Def = def;
            Ally = ally;
            Role = role;
            BodyRadiusM = bodyRadiusM;
            Look = look;
        }
    }


    /// <summary>Scene representation of one encounter unit; the run only positions, shows, greys out and disposes it.</summary>
    /// <remarks>Pre: main thread. Side effects: per member.</remarks>
    internal interface ICreatureView
    {
        /// <summary>Root transform the run places at the unit's position and facing.</summary>
        /// <remarks>Pre: not disposed. Post: non-null. Side effects: none.</remarks>
        Transform Root { get; }


        /// <summary>Marks the unit as fainted. Idempotent. Not callable after <see cref="Dispose"/>.</summary>
        /// <remarks>Pre: not disposed. Post: view reads as fainted. Side effects: mutates owned materials only.</remarks>
        void ShowFainted();


        /// <summary>Destroys the root and everything the view created. Idempotent.</summary>
        /// <remarks>
        /// Pre: main thread.
        /// Post: Root and ShowFainted are no longer callable; the root and owned materials are scheduled for destruction
        /// and are gone once Unity processes Destroy (end of frame), as with any Object.Destroy.
        /// Side effects: Destroy calls.
        /// </remarks>
        void Dispose();
    }


    /// <summary>Optional animation control interface implemented by rigged creature views (such as GLB models).</summary>
    /// <remarks>Pre: main thread; not disposed. Side effects: updates playable animation state on the creature view.</remarks>
    internal interface IAnimatedCreatureView
    {
        /// <summary>Updates locomotion/guard/fainted blend weights from current movement speed and combat state.</summary>
        /// <remarks>Pre: dt &gt;= 0. Post: target clip weights updated. Side effects: mutates PlayableGraph weights/timers.</remarks>
        void SyncMotion(float speedMps, bool isBlocking, bool isFainted, float dt);


        /// <summary>Triggers a one-shot attack or cast animation clip.</summary>
        /// <remarks>Pre: none. Post: one-shot clip begins from t=0 when available and not fainted. Side effects: updates PlayableGraph state.</remarks>
        void TriggerAttack(bool isRangedOrCast);


        /// <summary>Triggers a one-shot dodge roll animation clip.</summary>
        /// <remarks>Pre: none. Post: roll clip begins from t=0 when available and not fainted. Side effects: updates PlayableGraph state.</remarks>
        void TriggerRoll();


        /// <summary>Switches the animation graph between game time and unscaled time (for UI paperdoll previews).</summary>
        /// <remarks>Pre: none. Post: time update mode matches <paramref name="unscaled"/>. Side effects: updates PlayableGraph time mode.</remarks>
        void SetUnscaledTime(bool unscaled);
    }


    /// <summary>
    /// Builds creature views. The model-replacement seam required by art-asset-pipeline.md#佔位模型: real models land by
    /// adding a factory, not by editing <see cref="RunSession"/>.
    /// </summary>
    /// <remarks>Pre: main thread. Side effects: per member.</remarks>
    internal interface ICreatureViewFactory
    {
        /// <summary>Creates a view for <paramref name="request"/>; the caller owns it, sets its active state and disposes it.</summary>
        /// <remarks>
        /// Pre: request satisfies <see cref="CreatureViewRequest"/> preconditions.
        /// Post: result != null; any Collider on result.Root is scheduled for destruction and gone by the next frame (views must
        /// not take part in physics; combat geometry is rule-side).
        /// Side effects: instantiates scene objects and materials.
        /// </remarks>
        ICreatureView Create(in CreatureViewRequest request);
    }


    /// <summary>D0 placeholder: Clash Royale miniature figurine in the main element's colour, sized by body class and spawn role.</summary>
    /// <remarks>
    /// Pre: none at construction; toonShader may be null (falls back to a default lit material, as before the seam).
    /// Side effects: per member.
    /// </remarks>
    internal sealed class PlaceholderCreatureViewFactory : ICreatureViewFactory
    {
        // Indexed by (int)Element.
        private static readonly Color[] ElementColors =
        {
            new Color(0.75f, 0.75f, 0.8f), new Color(0.3f, 0.7f, 0.25f), new Color(0.2f, 0.5f, 0.95f),
            new Color(0.95f, 0.35f, 0.15f), new Color(0.6f, 0.45f, 0.25f), new Color(0.6f, 0.9f, 1f),
            new Color(0.6f, 0.95f, 0.7f), new Color(0.95f, 0.85f, 0.2f), new Color(1f, 0.97f, 0.75f),
            new Color(0.35f, 0.25f, 0.5f),
        };


        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        // Cool desaturated cel-slate reads as knocked-out without flat untextured Unity grey.
        internal static readonly Color FaintedColor = new Color(0.46f, 0.49f, 0.56f);
        // PA-23-03: Crisp warm-ivory eye focus colour for immediate +Z facing readability.
        private static readonly Color EyeFocusColor = new Color(1.00f, 0.96f, 0.80f);


        // PA-23-03: Shared static mesh cache (built once, UploadMeshData(true) at runtime, GPU Instancing friendly).
        private static Mesh s_allyFigurineMesh;
        private static Mesh s_wildFigurineMesh;
        private static Mesh s_allyEyesMesh;
        private static Mesh s_wildEyesMesh;
        private static Mesh s_scarMesh;
        private static Mesh s_hornChipMesh;
        private static Material s_sharedEyeMaterial;
        private static Shader s_sharedEyeShader;


        private readonly Shader _toonShader;


        /// <summary>Creates a factory that shades placeholders with <paramref name="toonShader"/> when given.</summary>
        /// <remarks>Pre: none. Post: ready to create views. Side effects: none.</remarks>
        public PlaceholderCreatureViewFactory(Shader toonShader)
        {
            _toonShader = toonShader;
        }


        /// <summary>Diameter in metres of the placeholder for <paramref name="request"/>.</summary>
        /// <remarks>Pre: BodyRadiusM > 0; Look constructed. Post: result > 0. Side effects: none (pure).</remarks>
        public static float Scale(in CreatureViewRequest request)
        {
            Contract.Requires(request.BodyRadiusM > 0f, "body radius must be positive");
            Contract.Requires(request.Look.SizePermille > 0, "look must be constructed");
            // Boss (x1.5) and Elite (x1.25) BodyRadiusM already carry rule-layer scaling (Encounter.AddBoss / AddElite),
            // so the visual scale matches each unit's hitbox without stacking another multiplier on top.
            // REQ: planet-world.md#自然生物 — individual ±8 % size is presentation only; combat keeps the class radius.
            return request.BodyRadiusM * 2f * request.Look.SizePermille / 1000f;
        }


        /// <summary>Body colour of the placeholder for <paramref name="request"/>: element colour shaded by the individual's coat.</summary>
        /// <remarks>Pre: Def != null. Post: a colour within MaxShadePermille of the element colour. Side effects: none (pure).</remarks>
        public static Color CoatColor(in CreatureViewRequest request)
        {
            Color baseColor = ColorOf(request.Def);
            int shade = request.Look.ShadePermille;
            return shade == 0 ? baseColor : Color.Lerp(baseColor, shade > 0 ? Color.white : Color.black, Mathf.Abs(shade) / 1000f);
        }


        /// <summary>Base colour of the placeholder for <paramref name="def"/> (its main element).</summary>
        /// <remarks>Pre: def != null. Post: one of the ten element colours. Side effects: none (pure).</remarks>
        public static Color ColorOf(CreatureDef def)
        {
            Contract.Requires(def != null, "def required");
            return ColorOf(RunPlanner.MainElement(def));
        }


        /// <summary>The placeholder colour of <paramref name="element"/>, shared by creatures and ground materials.</summary>
        /// <remarks>Pre: element is a defined value. Post: one of the ten element colours. Side effects: none (pure).</remarks>
        public static Color ColorOf(Element element)
        {
            Contract.Requires((int)element >= 0 && (int)element < ElementColors.Length, "element must be defined");
            return ElementColors[(int)element];
        }


        /// <inheritdoc/>
        public ICreatureView Create(in CreatureViewRequest request)
        {
            Contract.Requires(request.Def != null, "def required");
            // Before creating any GameObject: a Pre violation must not leave an ownerless scene object behind (SOL V-02).
            float scale = Scale(request);
            var go = new GameObject((request.Ally ? "Ally " : "Wild ") + request.Def.Id);
            go.transform.localScale = new Vector3(scale, scale, scale);


            Mesh bodyMesh = request.Ally ? GetSharedAllyFigurineMesh() : GetSharedWildFigurineMesh();
            go.AddComponent<MeshFilter>().sharedMesh = bodyMesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();


            Color color = CoatColor(request);
            Material material;
            if (_toonShader != null)
            {
                // Outline width is in world metres (the hull extrudes along the normalized world normal).
                material = PlanetLook.CreatureMaterial(_toonShader, color, 0.03f);
                material.enableInstancing = true;
                renderer.sharedMaterial = material;
            }
            else
            {
                material = CreateFallbackMaterial(color);
                renderer.sharedMaterial = material;
            }


            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;


            // PA-23-03: Crisp forward (+Z) eye/head focal point for instant miniature readability.
            MeshRenderer eyesRenderer = AttachEyes(go.transform, request.Ally, GetSharedEyeMaterial(_toonShader));


            // REQ: planet-world.md#自然生物 — scar/chip marks as sculpted beveled strokes read through the toon outline;
            // they share the one per-view material so PlaceholderView keeps owning (and greying) a single material.
            if ((request.Look.Marks & InjuryMarks.Scar) != 0)
            {
                Vector3 scarPos = request.Ally ? new Vector3(0.18f, 0.34f, 0.34f) : new Vector3(0.18f, 0.12f, 0.44f);
                AddMark(go.transform, "Scar", GetSharedScarMesh(), material, scarPos, Quaternion.Euler(0f, 0f, 35f),
                    new Vector3(0.06f, 0.34f, 0.06f));
            }


            if ((request.Look.Marks & InjuryMarks.ChippedHorn) != 0)
            {
                Vector3 chipPos = request.Ally ? new Vector3(-0.22f, 0.80f, 0.02f) : new Vector3(-0.20f, 0.42f, 0.10f);
                AddMark(go.transform, "Chip", GetSharedHornChipMesh(), material, chipPos, Quaternion.Euler(20f, 0f, -30f),
                    new Vector3(0.13f, 0.15f, 0.13f));
            }


            return new PlaceholderView(go, renderer, eyesRenderer, material, _toonShader != null);
        }


        private static MeshRenderer AttachEyes(Transform parent, bool ally, Material eyeMaterial)
        {
            var eyes = new GameObject("Eyes");
            eyes.transform.SetParent(parent, false);
            eyes.AddComponent<MeshFilter>().sharedMesh = ally ? GetSharedAllyEyesMesh() : GetSharedWildEyesMesh();
            MeshRenderer mr = eyes.AddComponent<MeshRenderer>();
            mr.sharedMaterial = eyeMaterial;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return mr;
        }


        private static void AddMark(Transform parent, string name, Mesh markMesh, Material bodyMaterial, Vector3 localPos,
            Quaternion localRot, Vector3 localScale)
        {
            var mark = new GameObject(name);
            mark.transform.SetParent(parent, false);
            mark.transform.localPosition = localPos;
            mark.transform.localRotation = localRot;
            mark.transform.localScale = localScale;
            mark.AddComponent<MeshFilter>().sharedMesh = markMesh;
            MeshRenderer markRenderer = mark.AddComponent<MeshRenderer>();
            markRenderer.sharedMaterial = bodyMaterial;
            // Raised 5-12 cm scar/chip marks should not rasterize into the shadow map.
            markRenderer.shadowCastingMode = ShadowCastingMode.Off;
            markRenderer.receiveShadows = false;
            markRenderer.lightProbeUsage = LightProbeUsage.Off;
            markRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }


        private static Material CreateFallbackMaterial(Color color)
        {
            Shader fallback = Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard")
                ?? Shader.Find("Sprites/Default");
            Material mat = fallback != null ? new Material(fallback) : new Material(Shader.Find("Hidden/InternalErrorShader"));
            mat.color = color;
            mat.enableInstancing = true;
            return mat;
        }


        private static Material GetSharedEyeMaterial(Shader toonShader)
        {
            if (s_sharedEyeMaterial != null && s_sharedEyeShader == toonShader)
            {
                return s_sharedEyeMaterial;
            }


            s_sharedEyeShader = toonShader;
            if (toonShader != null)
            {
                s_sharedEyeMaterial = PlanetLook.CreatureMaterial(toonShader, EyeFocusColor, 0.012f);
                s_sharedEyeMaterial.enableInstancing = true;
            }
            else
            {
                s_sharedEyeMaterial = CreateFallbackMaterial(EyeFocusColor);
            }


            return s_sharedEyeMaterial;
        }


        // PA-23-03: Heroic Clash Royale miniature figurine (fits unit capsule footprint [-0.46..0.46] x [-0.92..0.92]).
        private static Mesh GetSharedAllyFigurineMesh()
        {
            if (s_allyFigurineMesh != null) return s_allyFigurineMesh;


            var verts = new List<Vector3>(512);
            var norms = new List<Vector3>(512);
            var cols = new List<Color32>(512);
            var tris = new List<int>(768);


            // Sturdy beveled feet grounding the miniature stance.
            AppendBeveledBlock(verts, norms, cols, tris, new Vector3(-0.19f, -0.80f, 0.03f), new Vector3(0.16f, 0.14f, 0.22f), 8, 0.24f, 0.84f, 1.00f, -0.92f, 0.92f);
            AppendBeveledBlock(verts, norms, cols, tris, new Vector3(0.19f, -0.80f, 0.03f), new Vector3(0.16f, 0.14f, 0.22f), 8, 0.24f, 0.84f, 1.00f, -0.92f, 0.92f);
            // Broad heroic chamfered torso.
            AppendBeveledBlock(verts, norms, cols, tris, new Vector3(0.00f, -0.24f, 0.00f), new Vector3(0.36f, 0.44f, 0.30f), 8, 0.22f, 1.06f, 0.82f, -0.92f, 0.92f);
            // Chunky sculpted shoulder pauldrons for readable top-down silhouette.
            AppendBeveledBlock(verts, norms, cols, tris, new Vector3(-0.37f, -0.04f, 0.00f), new Vector3(0.12f, 0.17f, 0.16f), 6, 0.28f, 0.86f, 0.90f, -0.92f, 0.92f);
            AppendBeveledBlock(verts, norms, cols, tris, new Vector3(0.37f, -0.04f, 0.00f), new Vector3(0.12f, 0.17f, 0.16f), 6, 0.28f, 0.86f, 0.90f, -0.92f, 0.92f);
            // Iconic oversized miniature head + forward brow ridge (+Z facing).
            AppendBeveledBlock(verts, norms, cols, tris, new Vector3(0.00f, 0.48f, 0.04f), new Vector3(0.34f, 0.34f, 0.33f), 8, 0.26f, 0.88f, 0.92f, -0.92f, 0.92f);
            AppendBeveledBlock(verts, norms, cols, tris, new Vector3(0.00f, 0.62f, 0.24f), new Vector3(0.24f, 0.08f, 0.14f), 6, 0.30f, 0.85f, 0.95f, -0.92f, 0.92f);
            // Swept-back twin crest/ear nubs.
            AppendBeveledBlock(verts, norms, cols, tris, new Vector3(-0.24f, 0.78f, -0.05f), new Vector3(0.10f, 0.14f, 0.11f), 6, 0.30f, 0.55f, 1.00f, -0.92f, 0.92f);
            AppendBeveledBlock(verts, norms, cols, tris, new Vector3(0.24f, 0.78f, -0.05f), new Vector3(0.10f, 0.14f, 0.11f), 6, 0.30f, 0.55f, 1.00f, -0.92f, 0.92f);


            s_allyFigurineMesh = FinalizeCachedMesh("Creature_AllyMiniatureFigurine", verts, norms, cols, tris);
            return s_allyFigurineMesh;
        }


        // PA-23-03: Stocky Clash Royale wild beast figurine (fits unit sphere footprint [-0.48..0.48] cubed).
        private static Mesh GetSharedWildFigurineMesh()
        {
            if (s_wildFigurineMesh != null) return s_wildFigurineMesh;


            var verts = new List<Vector3>(512);
            var norms = new List<Vector3>(512);
            var cols = new List<Color32>(512);
            var tris = new List<int>(768);


            // Four stubby beveled stance paws.
            AppendBeveledBlock(verts, norms, cols, tris, new Vector3(-0.24f, -0.38f, 0.20f), new Vector3(0.12f, 0.10f, 0.13f), 6, 0.26f, 0.85f, 1.00f, -0.48f, 0.48f);
            AppendBeveledBlock(verts, norms, cols, tris, new Vector3(0.24f, -0.38f, 0.20f), new Vector3(0.12f, 0.10f, 0.13f), 6, 0.26f, 0.85f, 1.00f, -0.48f, 0.48f);
            AppendBeveledBlock(verts, norms, cols, tris, new Vector3(-0.24f, -0.38f, -0.20f), new Vector3(0.12f, 0.10f, 0.13f), 6, 0.26f, 0.85f, 1.00f, -0.48f, 0.48f);
            AppendBeveledBlock(verts, norms, cols, tris, new Vector3(0.24f, -0.38f, -0.20f), new Vector3(0.12f, 0.10f, 0.13f), 6, 0.26f, 0.85f, 1.00f, -0.48f, 0.48f);
            // Chunky faceted beast hull with warm sunlit dorsal plane and cool violet underbelly.
            AppendBeveledBlock(verts, norms, cols, tris, new Vector3(0.00f, -0.02f, -0.02f), new Vector3(0.42f, 0.34f, 0.40f), 8, 0.26f, 0.86f, 0.90f, -0.48f, 0.48f);
            // Forward-thrust snout/head focal block (+Z facing).
            AppendBeveledBlock(verts, norms, cols, tris, new Vector3(0.00f, 0.06f, 0.33f), new Vector3(0.26f, 0.20f, 0.15f), 8, 0.28f, 0.82f, 0.92f, -0.48f, 0.48f);
            // Twin swept-back dorsal ears/horns for unmistakable beast silhouette.
            AppendBeveledBlock(verts, norms, cols, tris, new Vector3(-0.21f, 0.34f, 0.08f), new Vector3(0.10f, 0.14f, 0.12f), 6, 0.28f, 0.50f, 1.00f, -0.48f, 0.48f);
            AppendBeveledBlock(verts, norms, cols, tris, new Vector3(0.21f, 0.34f, 0.08f), new Vector3(0.10f, 0.14f, 0.12f), 6, 0.28f, 0.50f, 1.00f, -0.48f, 0.48f);


            s_wildFigurineMesh = FinalizeCachedMesh("Creature_WildMiniatureFigurine", verts, norms, cols, tris);
            return s_wildFigurineMesh;
        }


        private static Mesh GetSharedAllyEyesMesh()
        {
            if (s_allyEyesMesh != null) return s_allyEyesMesh;
            s_allyEyesMesh = BuildDualEyeMesh("Creature_AllyEyes", 0.135f, 0.49f, 0.355f, 0.068f, 0.072f, 0.042f);
            return s_allyEyesMesh;
        }


        private static Mesh GetSharedWildEyesMesh()
        {
            if (s_wildEyesMesh != null) return s_wildEyesMesh;
            s_wildEyesMesh = BuildDualEyeMesh("Creature_WildEyes", 0.140f, 0.13f, 0.445f, 0.066f, 0.058f, 0.040f);
            return s_wildEyesMesh;
        }


        private static Mesh BuildDualEyeMesh(string name, float offsetX, float posY, float posZ, float rx, float ry, float rz)
        {
            var verts = new List<Vector3>(128);
            var norms = new List<Vector3>(128);
            var cols = new List<Color32>(128);
            var tris = new List<int>(192);
            AppendBeveledBlock(verts, norms, cols, tris, new Vector3(-offsetX, posY, posZ), new Vector3(rx, ry, rz), 6, 0.30f, 0.85f, 0.85f, posY - ry, posY + ry, true);
            AppendBeveledBlock(verts, norms, cols, tris, new Vector3(offsetX, posY, posZ), new Vector3(rx, ry, rz), 6, 0.30f, 0.85f, 0.85f, posY - ry, posY + ry, true);
            return FinalizeCachedMesh(name, verts, norms, cols, tris);
        }


        private static Mesh GetSharedScarMesh()
        {
            if (s_scarMesh != null) return s_scarMesh;
            var verts = new List<Vector3>(64);
            var norms = new List<Vector3>(64);
            var cols = new List<Color32>(64);
            var tris = new List<int>(96);
            AppendBeveledBlock(verts, norms, cols, tris, Vector3.zero, new Vector3(0.5f, 0.5f, 0.5f), 6, 0.30f, 0.55f, 0.55f, -0.5f, 0.5f);
            s_scarMesh = FinalizeCachedMesh("Creature_BeveledScar", verts, norms, cols, tris);
            return s_scarMesh;
        }


        private static Mesh GetSharedHornChipMesh()
        {
            if (s_hornChipMesh != null) return s_hornChipMesh;
            var verts = new List<Vector3>(64);
            var norms = new List<Vector3>(64);
            var cols = new List<Color32>(64);
            var tris = new List<int>(96);
            AppendBeveledBlock(verts, norms, cols, tris, Vector3.zero, new Vector3(0.5f, 0.5f, 0.5f), 6, 0.28f, 0.38f, 1.00f, -0.5f, 0.5f);
            s_hornChipMesh = FinalizeCachedMesh("Creature_BeveledHornChip", verts, norms, cols, tris);
            return s_hornChipMesh;
        }


        private static Mesh FinalizeCachedMesh(string name, List<Vector3> verts, List<Vector3> norms, List<Color32> cols, List<int> tris)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            if (Application.isPlaying)
            {
                mesh.UploadMeshData(true);
            }
            return mesh;
        }


        // Builds a chunky flat-faceted chamfered prism with Clash Royale warm-sun top + cool-violet underbelly vertex colours.
        private static void AppendBeveledBlock(List<Vector3> verts, List<Vector3> norms, List<Color32> cols, List<int> tris,
            Vector3 center, Vector3 halfSize, int sides, float bevelFrac, float topScale, float botScale,
            float figMinY, float figMaxY, bool pureBright = false)
        {
            float y0 = center.y - halfSize.y;
            float y3 = center.y + halfSize.y;
            float bevelH = halfSize.y * 2f * Mathf.Clamp(bevelFrac, 0.10f, 0.38f);
            float y1 = y0 + bevelH;
            float y2 = y3 - bevelH;


            float rxBotCap = halfSize.x * botScale * 0.72f;
            float rzBotCap = halfSize.z * botScale * 0.72f;
            float rxMidBot = halfSize.x * botScale;
            float rzMidBot = halfSize.z * botScale;
            float rxMidTop = halfSize.x * topScale;
            float rzMidTop = halfSize.z * topScale;
            float rxTopCap = halfSize.x * topScale * 0.72f;
            float rzTopCap = halfSize.z * topScale * 0.72f;


            Vector3 topCenter = new Vector3(center.x, y3, center.z);
            Vector3 botCenter = new Vector3(center.x, y0, center.z);


            for (int i = 0; i < sides; i++)
            {
                float a0 = (i + 0.5f) * (2f * Mathf.PI / sides);
                float a1 = (i + 1.5f) * (2f * Mathf.PI / sides);
                float c0 = Mathf.Cos(a0), s0 = Mathf.Sin(a0);
                float c1 = Mathf.Cos(a1), s1 = Mathf.Sin(a1);


                Vector3 p00 = new Vector3(center.x + c0 * rxBotCap, y0, center.z + s0 * rzBotCap);
                Vector3 p01 = new Vector3(center.x + c1 * rxBotCap, y0, center.z + s1 * rzBotCap);
                Vector3 p10 = new Vector3(center.x + c0 * rxMidBot, y1, center.z + s0 * rzMidBot);
                Vector3 p11 = new Vector3(center.x + c1 * rxMidBot, y1, center.z + s1 * rzMidBot);
                Vector3 p20 = new Vector3(center.x + c0 * rxMidTop, y2, center.z + s0 * rzMidTop);
                Vector3 p21 = new Vector3(center.x + c1 * rxMidTop, y2, center.z + s1 * rzMidTop);
                Vector3 p30 = new Vector3(center.x + c0 * rxTopCap, y3, center.z + s0 * rzTopCap);
                Vector3 p31 = new Vector3(center.x + c1 * rxTopCap, y3, center.z + s1 * rzTopCap);


                // Lower chamfer bevel, main sculpted wall, upper chamfer bevel.
                AddFacetQuad(verts, norms, cols, tris, p00, p01, p11, p10, figMinY, figMaxY, pureBright);
                AddFacetQuad(verts, norms, cols, tris, p10, p11, p21, p20, figMinY, figMaxY, pureBright);
                AddFacetQuad(verts, norms, cols, tris, p20, p21, p31, p30, figMinY, figMaxY, pureBright);


                // Top cap wedge (+Y)
                AddFacetTri(verts, norms, cols, tris, topCenter, p31, p30, Vector3.up, figMinY, figMaxY, pureBright);
                // Bottom cap wedge (-Y)
                AddFacetTri(verts, norms, cols, tris, botCenter, p00, p01, Vector3.down, figMinY, figMaxY, pureBright);
            }
        }


        private static void AddFacetQuad(List<Vector3> verts, List<Vector3> norms, List<Color32> cols, List<int> tris,
            Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float figMinY, float figMaxY, bool pureBright)
        {
            Vector3 n = Vector3.Cross(p3 - p0, p1 - p0).normalized;
            int idx = verts.Count;
            verts.Add(p0); verts.Add(p1); verts.Add(p2); verts.Add(p3);
            norms.Add(n); norms.Add(n); norms.Add(n); norms.Add(n);
            cols.Add(SculptureVertexColor(p0.y, n, figMinY, figMaxY, pureBright));
            cols.Add(SculptureVertexColor(p1.y, n, figMinY, figMaxY, pureBright));
            cols.Add(SculptureVertexColor(p2.y, n, figMinY, figMaxY, pureBright));
            cols.Add(SculptureVertexColor(p3.y, n, figMinY, figMaxY, pureBright));
            tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 1);
            tris.Add(idx); tris.Add(idx + 3); tris.Add(idx + 2);
        }


        private static void AddFacetTri(List<Vector3> verts, List<Vector3> norms, List<Color32> cols, List<int> tris,
            Vector3 p0, Vector3 p1, Vector3 p2, Vector3 n, float figMinY, float figMaxY, bool pureBright)
        {
            int idx = verts.Count;
            verts.Add(p0); verts.Add(p1); verts.Add(p2);
            norms.Add(n); norms.Add(n); norms.Add(n);
            cols.Add(SculptureVertexColor(p0.y, n, figMinY, figMaxY, pureBright));
            cols.Add(SculptureVertexColor(p1.y, n, figMinY, figMaxY, pureBright));
            cols.Add(SculptureVertexColor(p2.y, n, figMinY, figMaxY, pureBright));
            tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
        }


        // Warm sunlit top crown + cool violet underbelly shadow baked into vertex Color32.
        private static Color32 SculptureVertexColor(float y, Vector3 n, float minY, float maxY, bool pureBright)
        {
            if (pureBright)
            {
                return new Color32(255, 252, 240, 255);
            }


            float h = Mathf.Clamp01((y - minY) / Mathf.Max(maxY - minY, 1e-4f));
            float topBlend = Mathf.Clamp01(Mathf.InverseLerp(0.15f, 0.85f, n.y) * 0.65f + h * 0.35f);
            float bellyBlend = Mathf.Clamp01(Mathf.InverseLerp(-0.05f, -0.75f, n.y) * 0.65f + (1f - h) * 0.45f);


            // Base midtone -> warm sunlit top ivory -> cool violet underbelly shadow.
            Color c = new Color(0.89f, 0.88f, 0.91f, 1f);
            c = Color.Lerp(c, new Color(1.00f, 0.98f, 0.92f, 1f), topBlend * 0.80f);
            c = Color.Lerp(c, new Color(0.56f, 0.51f, 0.74f, 1f), bellyBlend * 0.75f);
            return c;
        }


        private sealed class PlaceholderView : ICreatureView
        {
            private GameObject _root;
            private readonly MeshRenderer _eyesRenderer;
            private readonly Material _material;
            private readonly bool _toon;
            private bool _fainted;


            public PlaceholderView(GameObject root, Renderer renderer, MeshRenderer eyesRenderer, Material material, bool toon)
            {
                _root = root;
                _eyesRenderer = eyesRenderer;
                _material = material;
                _toon = toon;
            }


            public Transform Root
            {
                get
                {
                    if (_root == null)
                    {
                        throw new ObjectDisposedException(nameof(PlaceholderView));
                    }


                    return _root.transform;
                }
            }


            public void ShowFainted()
            {
                if (_fainted)
                {
                    return;
                }


                _fainted = true;
                if (_toon)
                {
                    _material.SetColor(BaseColorId, FaintedColor);
                }
                else
                {
                    _material.color = FaintedColor;
                }


                if (_eyesRenderer != null)
                {
                    _eyesRenderer.sharedMaterial = _material;
                }
            }


            public void Dispose()
            {
                if (_root != null)
                {
                    CreatureGearAttachments.DestroyObject(_root);
                    _root = null;
                }


                // The material is per-view (never shared), so the view owns it; destroying the GameObject does not.
                if (_material != null)
                {
                    CreatureGearAttachments.DestroyObject(_material);
                }
            }
        }
    }
}