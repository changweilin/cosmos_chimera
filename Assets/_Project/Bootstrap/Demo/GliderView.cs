using System;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Procedural flying-creature glide carrier attached above the player character with spring unfold/fold,
    /// creature-tinted flapping soaring wings, turn banking, updraft pitch-up, and dual wingtip wind-ribbon trails.
    /// REQ: docs/design/elemental-interactions.md#3, #4; docs/design/field-utilities.md#4.
    /// </summary>
    /// <remarks>
    /// Pre: anchor non-null on main thread.
    /// Post: zero per-frame allocations; all procedural meshes, materials, carrier views, and objects destroyed on <see cref="Dispose"/>.
    /// Side effects: creates child GameObjects, Meshes, Materials, and TrailRenderers under <paramref name="anchor"/>.
    /// </remarks>
    internal sealed class GliderView : IDisposable
    {
        private readonly Transform _pivot;
        private readonly Transform _sailRoot;
        private readonly Transform _leftWing;
        private readonly Transform _rightWing;
        private readonly GameObject _fallbackBody;
        private readonly Material _wingMat;
        private readonly Material _bodyMat;
        private readonly Material _trailMat;
        private readonly Mesh _leftWingMesh;
        private readonly Mesh _rightWingMesh;
        private readonly TrailRenderer _leftTrail;
        private readonly TrailRenderer _rightTrail;
        private CreatureDef _carrierDef;
        private ICreatureView _carrierView;
        private Color _accentColor = new Color(0.74f, 0.96f, 1.0f, 0.92f);
        private float _unfold;
        private float _clock;
        private bool _disposed;

        /// <summary>Creates the flying-creature glide carrier mounted under <paramref name="anchor"/>.</summary>
        /// <remarks>Pre: anchor non-null on main thread. Post: folded and hidden until Sync sees gliding. Side effects: allocates GPU/scene objects.</remarks>
        internal GliderView(Transform anchor)
        {
            Contract.Requires(anchor != null, "anchor required");
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Sprites/Default")
                ?? Shader.Find("Standard");
            _wingMat = CreateMat(shader, _accentColor);
            _bodyMat = CreateMat(shader, new Color(0.45f, 0.86f, 0.72f, 1.0f));
            _trailMat = CreateTranslucentMat(shader, new Color(0.8f, 0.98f, 0.92f, 0.55f));

            var pivotGo = new GameObject("GliderPivot");
            _pivot = pivotGo.transform;
            _pivot.SetParent(anchor, false);
            _pivot.localPosition = new Vector3(0f, 2.05f, -0.05f);

            var carrierRootGo = new GameObject("GliderCarrier");
            _sailRoot = carrierRootGo.transform;
            _sailRoot.SetParent(_pivot, false);

            // Fallback silhouette shown only when no CreatureDef carrier is bound (e.g., standalone smoke tests).
            _fallbackBody = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Object.Destroy(_fallbackBody.GetComponent<Collider>());
            _fallbackBody.name = "GliderFallbackCreature";
            _fallbackBody.transform.SetParent(_sailRoot, false);
            _fallbackBody.transform.localPosition = new Vector3(0f, 0.08f, 0.05f);
            _fallbackBody.transform.localRotation = Quaternion.Euler(78f, 0f, 0f);
            _fallbackBody.transform.localScale = new Vector3(0.32f, 0.38f, 0.28f);
            var bodyRenderer = _fallbackBody.GetComponent<MeshRenderer>();
            bodyRenderer.sharedMaterial = _bodyMat;
            bodyRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            _leftWingMesh = BuildHalfWingMesh(-1f);
            _rightWingMesh = BuildHalfWingMesh(1f);
            _leftWing = CreateWing(_sailRoot, "Wing_L", _leftWingMesh, _wingMat);
            _rightWing = CreateWing(_sailRoot, "Wing_R", _rightWingMesh, _wingMat);

            _leftTrail = CreateWingTrail(_leftWing, "WingTrail_L", new Vector3(-1.28f, -0.02f, -0.26f), _trailMat);
            _rightTrail = CreateWingTrail(_rightWing, "WingTrail_R", new Vector3(1.28f, -0.02f, -0.26f), _trailMat);
            _pivot.gameObject.SetActive(false);
        }

        /// <summary>Binds the team creature with <see cref="FieldUtility.Fly"/> that carries the player while gliding.</summary>
        /// <remarks>
        /// Pre: none (either parameter may be null to revert to fallback silhouette).
        /// Post: carrier creature visual and element-tinted wings match <paramref name="carrierDef"/>.
        /// Side effects: disposes any prior carrier view and instantiates a new one when non-null.
        /// </remarks>
        internal void SetCarrier(CreatureDef carrierDef, ICreatureViewFactory viewFactory)
        {
            if (_disposed)
            {
                return;
            }

            if (ReferenceEquals(_carrierDef, carrierDef) && (_carrierDef == null || _carrierView != null))
            {
                return;
            }

            if (_carrierView != null)
            {
                _carrierView.Dispose();
                _carrierView = null;
            }

            _carrierDef = carrierDef;
            if (carrierDef != null && viewFactory != null)
            {
                _carrierView = viewFactory.Create(new CreatureViewRequest(carrierDef, true, SpawnRole.Normal, 0.42f));
                _carrierView.Root.SetParent(_sailRoot, false);
                _carrierView.Root.localPosition = new Vector3(0f, 0.08f, 0.05f);
                _carrierView.Root.localRotation = Quaternion.identity;
                _carrierView.Root.gameObject.SetActive(true);
                _fallbackBody.SetActive(false);

                Color c = PlaceholderCreatureViewFactory.ColorOf(carrierDef);
                _accentColor = new Color(
                    math.lerp(c.r, 0.92f, 0.35f),
                    math.lerp(c.g, 0.96f, 0.35f),
                    math.lerp(c.b, 1.0f, 0.35f),
                    0.94f);
            }
            else
            {
                _fallbackBody.SetActive(true);
                _accentColor = new Color(0.74f, 0.96f, 1.0f, 0.92f);
            }

            SetColor(_wingMat, _accentColor);
            SetColor(_bodyMat, _accentColor);
        }

        /// <summary>Animates carrier swoop-in, soaring wing flaps, turn banking, updraft pitch, and wingtip trails.</summary>
        /// <remarks>
        /// Pre: dt &gt;= 0.
        /// Post: carrier visibly unfolds/folds and banks/flaps with wind and updraft state.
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

            // Elastic unfold + rhythmic creature wing-flap (stronger during initial catch and updrafts).
            float scaleX = math.clamp(_unfold * (1f + 0.06f * math.sin(_unfold * math.PI)), 0.05f, 1.1f);
            float scaleZ = math.clamp(0.35f + 0.65f * _unfold, 0.1f, 1f);
            float flapHz = inUpdraft ? 9.5f : 4.2f;
            float flapAmp = inUpdraft ? 19f : 7f + 8f * (1f - _unfold);
            float flapDeg = math.sin(_clock * flapHz) * flapAmp + 6f;
            _leftWing.localRotation = Quaternion.Euler(0f, 0f, -flapDeg);
            _rightWing.localRotation = Quaternion.Euler(0f, 0f, flapDeg);

            float flutter = math.sin(_clock * (8f + 10f * windSpeed01)) * (1.0f + 1.5f * windSpeed01);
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
                : new Color(_accentColor.r, _accentColor.g, _accentColor.b, 0.38f + 0.34f * windSpeed01);
            SetColor(_trailMat, trailCol);
        }

        /// <summary>Destroys the glider hierarchy and owned carrier view, meshes, and materials.</summary>
        /// <remarks>Pre: main thread. Post: disposed; subsequent calls are no-ops. Side effects: Unity Destroy calls.</remarks>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_carrierView != null)
            {
                _carrierView.Dispose();
                _carrierView = null;
            }

            if (_pivot != null) Object.Destroy(_pivot.gameObject);
            if (_leftWingMesh != null) Object.Destroy(_leftWingMesh);
            if (_rightWingMesh != null) Object.Destroy(_rightWingMesh);
            if (_wingMat != null) Object.Destroy(_wingMat);
            if (_bodyMat != null) Object.Destroy(_bodyMat);
            if (_trailMat != null) Object.Destroy(_trailMat);
        }

        private static Transform CreateWing(Transform parent, string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0.1f, 0.05f);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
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

        private static Mesh BuildHalfWingMesh(float sideSign)
        {
            Vector3[] verts =
            {
                new Vector3(0f, 0.04f, 0.36f),                  // 0 root leading
                new Vector3(0f, 0.0f, -0.28f),                  // 1 root trailing
                new Vector3(sideSign * 0.68f, 0.08f, 0.18f),    // 2 mid leading
                new Vector3(sideSign * 1.32f, -0.02f, -0.28f),  // 3 outer tip
                new Vector3(sideSign * 0.65f, -0.01f, -0.24f),  // 4 mid trailing notch
            };

            int[] tris = sideSign >= 0f
                ? new[]
                {
                    0, 2, 1,  2, 4, 1,  2, 3, 4,
                    0, 1, 2,  2, 1, 4,  2, 4, 3,
                }
                : new[]
                {
                    0, 1, 2,  2, 1, 4,  2, 4, 3,
                    0, 2, 1,  2, 4, 1,  2, 3, 4,
                };

            var mesh = new Mesh { name = sideSign >= 0f ? "GliderWing_R" : "GliderWing_L", vertices = verts, triangles = tris };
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
