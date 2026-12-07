using System;
using Cosmimera.Core.Contracts;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Procedural wind-sail glider attached above the player character with spring unfold/fold animation,
    /// turn banking, updraft pitch-up, and dual wingtip wind-ribbon trails.
    /// REQ: docs/design/elemental-interactions.md#3, #4.
    /// </summary>
    /// <remarks>
    /// Pre: anchor non-null on main thread.
    /// Post: zero per-frame allocations; all procedural meshes, materials, and objects destroyed on <see cref="Dispose"/>.
    /// Side effects: creates child GameObjects, Mesh, Materials, and TrailRenderers under <paramref name="anchor"/>.
    /// </remarks>
    internal sealed class GliderView : IDisposable
    {
        private readonly Transform _pivot;
        private readonly Transform _sailRoot;
        private readonly Material _sailMat;
        private readonly Material _frameMat;
        private readonly Material _trailMat;
        private readonly Mesh _sailMesh;
        private readonly TrailRenderer _leftTrail;
        private readonly TrailRenderer _rightTrail;
        private float _unfold;
        private float _clock;
        private bool _disposed;

        /// <summary>Creates the procedural wind-sail glider mounted under <paramref name="anchor"/>.</summary>
        /// <remarks>Pre: anchor non-null on main thread. Post: folded and hidden until Sync sees gliding. Side effects: allocates GPU/scene objects.</remarks>
        internal GliderView(Transform anchor)
        {
            Contract.Requires(anchor != null, "anchor required");
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            _sailMat = CreateMat(shader, new Color(0.74f, 0.96f, 1.0f, 0.92f));
            _frameMat = CreateMat(shader, new Color(0.24f, 0.28f, 0.34f, 1.0f));
            _trailMat = CreateTranslucentMat(shader, new Color(0.8f, 0.98f, 0.92f, 0.55f));

            var pivotGo = new GameObject("GliderPivot");
            _pivot = pivotGo.transform;
            _pivot.SetParent(anchor, false);
            _pivot.localPosition = new Vector3(0f, 2.05f, -0.05f);

            var sailGo = new GameObject("WindSail");
            _sailRoot = sailGo.transform;
            _sailRoot.SetParent(_pivot, false);
            _sailMesh = BuildWingMesh();
            sailGo.AddComponent<MeshFilter>().sharedMesh = _sailMesh;
            var mr = sailGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _sailMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // Central crossbar spar.
            GameObject spar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.Destroy(spar.GetComponent<Collider>());
            spar.name = "GliderSpar";
            spar.transform.SetParent(_sailRoot, false);
            spar.transform.localPosition = new Vector3(0f, -0.04f, 0f);
            spar.transform.localScale = new Vector3(2.35f, 0.04f, 0.06f);
            var sparRenderer = spar.GetComponent<MeshRenderer>();
            sparRenderer.sharedMaterial = _frameMat;
            sparRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // Handle grips hanging down toward the character's raised hands.
            GameObject grip = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.Destroy(grip.GetComponent<Collider>());
            grip.name = "GliderGrip";
            grip.transform.SetParent(_sailRoot, false);
            grip.transform.localPosition = new Vector3(0f, -0.22f, 0.1f);
            grip.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            grip.transform.localScale = new Vector3(0.04f, 0.38f, 0.04f);
            var gripRenderer = grip.GetComponent<MeshRenderer>();
            gripRenderer.sharedMaterial = _frameMat;
            gripRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            _leftTrail = CreateWingTrail(_sailRoot, "WingTrail_L", new Vector3(-1.25f, 0.02f, -0.28f), _trailMat);
            _rightTrail = CreateWingTrail(_sailRoot, "WingTrail_R", new Vector3(1.25f, 0.02f, -0.28f), _trailMat);
            _pivot.gameObject.SetActive(false);
        }

        /// <summary>Animates glider unfold, turn banking, updraft pitch, and wingtip wind trails.</summary>
        /// <remarks>
        /// Pre: dt &gt;= 0.
        /// Post: glider visibly unfolds/folds and tilts with bankAngleDeg and wind/updraft state.
        /// Side effects: updates local transforms, material color, and trail emitters.
        /// </remarks>
        internal void Sync(bool gliding, float bankAngleDeg, bool inUpdraft, float windSpeed01, float dt)
        {
            if (_disposed || _pivot == null)
            {
                return;
            }

            Contract.Requires(dt >= 0f, "dt must be >= 0");
            _clock += dt;

            float target = gliding ? 1f : 0f;
            float rate = gliding ? 9f : 12f;
            _unfold = math.lerp(_unfold, target, math.saturate(dt * rate));
            if (!gliding && _unfold < 0.02f)
            {
                _unfold = 0f;
                if (_pivot.gameObject.activeSelf)
                {
                    _leftTrail.emitting = false;
                    _rightTrail.emitting = false;
                    _pivot.gameObject.SetActive(false);
                }

                return;
            }

            if (!_pivot.gameObject.activeSelf)
            {
                _pivot.gameObject.SetActive(true);
            }

            // Elastic overshoot feel at full unfold + gentle wind flutter.
            float scaleX = math.clamp(_unfold * (1f + 0.06f * math.sin(_unfold * math.PI)), 0.05f, 1.1f);
            float scaleZ = math.clamp(0.3f + 0.7f * _unfold, 0.1f, 1f);
            float flutter = math.sin(_clock * (10f + 12f * windSpeed01)) * (1.2f + 1.8f * windSpeed01);
            float pitch = inUpdraft ? -14f : 4f;
            _sailRoot.localScale = new Vector3(scaleX, _unfold, scaleZ);
            _pivot.localRotation = Quaternion.Euler(pitch + flutter, 0f, -bankAngleDeg);

            bool emitTrails = gliding && _unfold > 0.65f;
            _leftTrail.emitting = emitTrails;
            _rightTrail.emitting = emitTrails;
            float trailWidth = inUpdraft ? 0.14f : 0.07f + 0.06f * windSpeed01;
            _leftTrail.widthMultiplier = trailWidth;
            _rightTrail.widthMultiplier = trailWidth;
            Color trailCol = inUpdraft
                ? new Color(0.55f, 1f, 0.78f, 0.72f)
                : new Color(0.84f, 0.98f, 1f, 0.36f + 0.35f * windSpeed01);
            SetColor(_trailMat, trailCol);
        }

        /// <summary>Destroys the glider hierarchy and owned mesh/materials.</summary>
        /// <remarks>Pre: main thread. Post: disposed; subsequent calls are no-ops. Side effects: Unity Destroy calls.</remarks>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_pivot != null) Object.Destroy(_pivot.gameObject);
            if (_sailMesh != null) Object.Destroy(_sailMesh);
            if (_sailMat != null) Object.Destroy(_sailMat);
            if (_frameMat != null) Object.Destroy(_frameMat);
            if (_trailMat != null) Object.Destroy(_trailMat);
        }

        private static TrailRenderer CreateWingTrail(Transform parent, string name, Vector3 localPos, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var tr = go.AddComponent<TrailRenderer>();
            tr.time = 0.42f;
            tr.minVertexDistance = 0.12f;
            tr.startWidth = 0.08f;
            tr.endWidth = 0.0f;
            tr.sharedMaterial = mat;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.emitting = false;
            return tr;
        }

        private static Mesh BuildWingMesh()
        {
            // Arched swept delta-wing sail (double-sided for clean visibility from below and above).
            Vector3[] topVerts =
            {
                new Vector3(0f, 0.14f, 0.52f),      // 0 nose
                new Vector3(0f, 0.08f, -0.35f),     // 1 center tail
                new Vector3(-0.7f, 0.12f, 0.18f),   // 2 mid-left leading
                new Vector3(-1.3f, -0.02f, -0.28f), // 3 left tip
                new Vector3(0.7f, 0.12f, 0.18f),    // 4 mid-right leading
                new Vector3(1.3f, -0.02f, -0.28f),  // 5 right tip
            };

            int[] tris =
            {
                // Top faces
                0, 1, 2,
                2, 1, 3,
                0, 4, 1,
                4, 5, 1,
                // Bottom faces (reversed winding)
                0, 2, 1,
                2, 3, 1,
                0, 1, 4,
                4, 1, 5,
            };

            var mesh = new Mesh { name = "GliderSail", vertices = topVerts, triangles = tris };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Material CreateMat(Shader shader, Color color)
        {
            var mat = shader != null ? new Material(shader) : new Material(Shader.Find("Standard"));
            SetColor(mat, color);
            return mat;
        }

        private static Material CreateTranslucentMat(Shader shader, Color color)
        {
            Material mat = CreateMat(shader, color);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_SrcBlend"))
            {
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            }

            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            mat.renderQueue = 3000;
            return mat;
        }

        private static void SetColor(Material mat, Color color)
        {
            if (mat == null) return;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        }
    }
}
