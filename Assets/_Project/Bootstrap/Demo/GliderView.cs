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
    /// Clash Royale miniature-sculpted 3D soaring wings, low-poly beveled avian fallback carrier,
    /// turn banking, updraft pitch-up, and dual wingtip wind-ribbon trails.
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
        private readonly Mesh _fallbackBodyMesh;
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


            // PA-20: Clash Royale low-poly beveled avian fallback sculpt (replaces PrimitiveType.Capsule; zero Collider alloc/Destroy).
            _fallbackBodyMesh = BuildFallbackBodyMesh();
            _fallbackBody = new GameObject("GliderFallbackCreature");
            _fallbackBody.transform.SetParent(_sailRoot, false);
            _fallbackBody.transform.localPosition = new Vector3(0f, 0.08f, 0.05f);
            _fallbackBody.transform.localRotation = Quaternion.identity;
            _fallbackBody.transform.localScale = Vector3.one;
            _fallbackBody.AddComponent<MeshFilter>().sharedMesh = _fallbackBodyMesh;
            var bodyRenderer = _fallbackBody.AddComponent<MeshRenderer>();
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
            if (_fallbackBodyMesh != null) Object.Destroy(_fallbackBodyMesh);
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
            // PA-06-02: Sleek anime wind-ribbon taper curve + bright-core-to-feathered-tail gradient (zero per-frame alloc).
            var widthCurve = new AnimationCurve(
                new Keyframe(0f, 0.72f),
                new Keyframe(0.12f, 1.0f),
                new Keyframe(0.65f, 0.42f),
                new Keyframe(1f, 0.0f));
            tr.widthCurve = widthCurve;
            tr.widthMultiplier = 0.08f;
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(new Color(0.86f, 0.97f, 1.0f), 0.35f),
                    new GradientColorKey(new Color(0.68f, 0.84f, 0.98f), 1f),
                },
                new[]
                {
                    new GradientAlphaKey(0.95f, 0f),
                    new GradientAlphaKey(0.58f, 0.45f),
                    new GradientAlphaKey(0.0f, 1f),
                });
            tr.colorGradient = grad;
            tr.sharedMaterial = mat;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.receiveShadows = false;
            tr.emitting = false;
            return tr;
        }


        /// <summary>
        /// Builds a Clash Royale miniature-sculpted 3D half-wing (21 verts / 38 tris, watertight manifold):
        /// arched rounded leading-edge spar, 3-step beveled feather trailing-edge contour, real airfoil thickness
        /// (eliminating zero-thickness double-sided Z-fighting), warm sunlit top / cool clay underside / bright wingtip rim.
        /// </summary>
        private static Mesh BuildHalfWingMesh(float sideSign)
        {
            Vector3[] verts =
            {
                // 0..3: Leading-edge rounded nose (root -> inner-mid -> outer-mid -> tip-lead bevel)
                new Vector3(0.00f,             0.036f,  0.360f), // 0: L0 root leading nose
                new Vector3(sideSign * 0.42f,  0.072f,  0.270f), // 1: L1 inner-mid leading nose
                new Vector3(sideSign * 0.86f,  0.056f,  0.095f), // 2: L2 outer-mid leading nose
                new Vector3(sideSign * 1.18f,  0.008f, -0.105f), // 3: L3 outer-tip leading bevel


                // 4..6: Upper arched spar crest (rounded cambered Clash leading ridge)
                new Vector3(0.00f,             0.096f,  0.175f), // 4: U0 root upper arch
                new Vector3(sideSign * 0.42f,  0.128f,  0.105f), // 5: U1 inner-mid upper arch (peak camber)
                new Vector3(sideSign * 0.84f,  0.094f, -0.030f), // 6: U2 outer-mid upper arch


                // 7..9: Lower belly spar ridge (3D airfoil thickness)
                new Vector3(0.00f,            -0.022f,  0.155f), // 7: B0 root lower belly
                new Vector3(sideSign * 0.42f,  0.006f,  0.090f), // 8: B1 inner-mid lower belly
                new Vector3(sideSign * 0.84f,  0.002f, -0.045f), // 9: B2 outer-mid lower belly


                // 10..14: Top trailing-edge 3-step beveled feather contour (Root -> Feather 1 -> Notch 1 -> Feather 2 -> Notch 2)
                new Vector3(0.00f,             0.012f, -0.280f), // 10: TT0 root trailing top
                new Vector3(sideSign * 0.36f,  0.022f, -0.345f), // 11: TT1 feather 1 tip top (inner tertiary)
                new Vector3(sideSign * 0.45f,  0.024f, -0.195f), // 12: TT2 notch 1 top
                new Vector3(sideSign * 0.77f,  0.016f, -0.335f), // 13: TT3 feather 2 tip top (mid secondary)
                new Vector3(sideSign * 0.86f,  0.012f, -0.190f), // 14: TT4 notch 2 top


                // 15..19: Bottom trailing-edge 3-step feather contour (bevel thickness offset)
                new Vector3(0.00f,            -0.010f, -0.280f), // 15: TB0 root trailing bottom
                new Vector3(sideSign * 0.36f,  0.004f, -0.345f), // 16: TB1 feather 1 tip bottom
                new Vector3(sideSign * 0.45f,  0.004f, -0.195f), // 17: TB2 notch 1 bottom
                new Vector3(sideSign * 0.77f, -0.002f, -0.335f), // 18: TB3 feather 2 tip bottom
                new Vector3(sideSign * 0.86f, -0.004f, -0.190f), // 19: TB4 notch 2 bottom


                // 20: Outer primary wingtip (Feather 3 tip, aligned with WingTrail anchor ±1.28, -0.02, -0.26)
                new Vector3(sideSign * 1.32f, -0.020f, -0.280f), // 20: F3 outer wingtip
            };


            // Outward-facing triangles for right wing (sideSign >= 0); mirrored across X flips winding for left wing.
            int[] tris =
            {
                // Top leading arch bevel (L -> U)
                0, 1, 5,   0, 5, 4,
                1, 2, 6,   1, 6, 5,
                2, 3, 6,   3, 20, 6,


                // Top main wing surface (U -> 3-step feathers TT & F3)
                4, 5, 12,  4, 12, 11,  4, 11, 10,
                5, 6, 14,  5, 14, 13,  5, 13, 12,
                6, 20, 14,


                // Bottom leading lower bevel (L -> B)
                0, 7, 8,   0, 8, 1,
                1, 8, 9,   1, 9, 2,
                2, 9, 3,   3, 9, 20,


                // Bottom main wing surface (B -> 3-step feathers TB & F3)
                7, 17, 8,  7, 16, 17,  7, 15, 16,
                8, 19, 9,  8, 18, 19,  8, 17, 18,
                9, 19, 20,


                // Trailing-edge beveled feather rim
                10, 11, 16,  10, 16, 15,
                11, 12, 17,  11, 17, 16,
                12, 13, 18,  12, 18, 17,
                13, 14, 19,  13, 19, 18,
                14, 20, 19,


                // Closed root cap (x = 0)
                0, 4, 7,   4, 10, 15,  4, 15, 7,
            };


            if (sideSign < 0f)
            {
                for (int i = 0; i < tris.Length; i += 3)
                {
                    (tris[i + 1], tris[i + 2]) = (tris[i + 2], tris[i + 1]);
                }
            }


            // PA-06-02 + PA-20: Cel-lit Clash clay ramp — warm sunlit top arch, cool indigo-slate underside, bright wingtip rim.
            Color topSparRoot  = new Color(1.00f, 0.98f, 0.91f, 1f);
            Color topSparMid   = new Color(1.00f, 1.00f, 0.96f, 1f);
            Color topLead      = new Color(1.00f, 0.99f, 0.94f, 1f);
            Color topTipRim    = new Color(1.00f, 1.00f, 0.99f, 1f);
            Color topFeather1  = new Color(0.94f, 0.96f, 0.99f, 1f);
            Color topNotch1    = new Color(0.86f, 0.89f, 0.96f, 1f);
            Color topFeather2  = new Color(0.96f, 0.98f, 1.00f, 1f);
            Color topNotch2    = new Color(0.88f, 0.91f, 0.97f, 1f);


            Color botRoot      = new Color(0.64f, 0.71f, 0.86f, 1f);
            Color botMid       = new Color(0.70f, 0.77f, 0.91f, 1f);
            Color botOuter     = new Color(0.76f, 0.83f, 0.95f, 1f);
            Color botTrail     = new Color(0.67f, 0.74f, 0.89f, 1f);


            Color[] colors =
            {
                // L0..L3
                topLead, topSparMid, topLead, topTipRim,
                // U0..U2
                topSparRoot, topSparMid, topSparMid,
                // B0..B2
                botRoot, botMid, botOuter,
                // TT0..TT4
                topNotch1, topFeather1, topNotch1, topFeather2, topNotch2,
                // TB0..TB4
                botRoot, botTrail, botTrail, botTrail, botOuter,
                // F3 outer wingtip bright rim
                topTipRim,
            };


            var mesh = new Mesh
            {
                name = sideSign >= 0f ? "GliderWing_R" : "GliderWing_L",
                vertices = verts,
                colors = colors,
                triangles = tris,
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            if (Application.isPlaying)
            {
                mesh.UploadMeshData(true);
            }


            return mesh;
        }


        /// <summary>
        /// Builds a low-poly Clash Royale beveled avian / glide-carrier sculpt mesh (29 verts / 54 tris, watertight manifold)
        /// replacing <see cref="PrimitiveType.Capsule"/> (zero runtime Collider allocation/Destroy, zero extra Shader pass/VRAM).
        /// </summary>
        private static Mesh BuildFallbackBodyMesh()
        {
            Color beakCol     = new Color(1.00f, 0.94f, 0.72f, 1f);
            Color crownCol    = new Color(1.00f, 0.99f, 0.94f, 1f);
            Color shoulderCol = new Color(0.94f, 0.97f, 0.99f, 1f);
            Color flankLowCol = new Color(0.76f, 0.84f, 0.94f, 1f);
            Color bellyCol    = new Color(0.64f, 0.72f, 0.87f, 1f);
            Color tailTopCol  = new Color(0.92f, 0.96f, 1.00f, 1f);
            Color tailTipCol  = new Color(1.00f, 1.00f, 0.98f, 1f);
            Color tailBotCol  = new Color(0.66f, 0.74f, 0.88f, 1f);


            // 1 beak tip + 4 hexagonal beveled body rings (24 verts) + 4 V-notched tail fan verts = 29 verts.
            var verts = new Vector3[29];
            var colors = new Color[29];


            // 0: Avian beak prow (+Z)
            verts[0] = new Vector3(0.000f, 0.036f, 0.500f);
            colors[0] = beakCol;


            // Ring 0 (1..6): Head / brow (z = +0.31)
            WriteHexRing(verts, colors, 1, 0.310f, 0.122f, 0.082f, 0.066f, 0.072f, -0.016f, -0.046f,
                crownCol, shoulderCol, flankLowCol, bellyCol);


            // Ring 1 (7..12): Chest / wing-mount shoulders (z = +0.06)
            WriteHexRing(verts, colors, 7, 0.060f, 0.145f, 0.155f, 0.068f, 0.135f, -0.058f, -0.115f,
                crownCol, shoulderCol, flankLowCol, bellyCol);


            // Ring 2 (13..18): Mid-torso taper (z = -0.14)
            WriteHexRing(verts, colors, 13, -0.140f, 0.102f, 0.112f, 0.045f, 0.095f, -0.045f, -0.082f,
                crownCol, shoulderCol, flankLowCol, bellyCol);


            // Ring 3 (19..24): Tail root (z = -0.28)
            WriteHexRing(verts, colors, 19, -0.280f, 0.052f, 0.056f, 0.028f, 0.048f, -0.012f, -0.028f,
                tailTopCol, tailTopCol, tailBotCol, bellyCol);


            // 25..28: Flared 3D beveled V-notched swallow tail fan
            verts[25] = new Vector3(0.210f, 0.042f, -0.500f);  colors[25] = tailTipCol; // right tail tip
            verts[26] = new Vector3(0.000f, 0.040f, -0.395f);  colors[26] = tailTopCol; // center V-notch top
            verts[27] = new Vector3(0.000f, 0.010f, -0.395f);  colors[27] = tailBotCol; // center V-notch bottom
            verts[28] = new Vector3(-0.210f, 0.042f, -0.500f); colors[28] = tailTipCol; // left tail tip


            // 6 beak tris + 3 * 12 body loft tris + 12 tail fan tris = 54 tris (162 indices).
            var tris = new int[162];
            int t = 0;


            // Beak cone (tip 0 -> Ring 0)
            for (int i = 0; i < 6; i++)
            {
                int ni = (i + 1) % 6;
                tris[t++] = 0;
                tris[t++] = 1 + ni;
                tris[t++] = 1 + i;
            }


            // Lofted hexagonal beveled torso (Ring 0->1, 1->2, 2->3)
            for (int r = 0; r < 3; r++)
            {
                int a = 1 + r * 6;
                int b = a + 6;
                for (int i = 0; i < 6; i++)
                {
                    int ni = (i + 1) % 6;
                    tris[t++] = a + i;
                    tris[t++] = a + ni;
                    tris[t++] = b + ni;
                    tris[t++] = a + i;
                    tris[t++] = b + ni;
                    tris[t++] = b + i;
                }
            }


            // Flared 3D beveled V-notched tail fan (Ring 3 -> verts 25..28)
            const int r3 = 19;
            // Top tail fan
            tris[t++] = r3 + 0; tris[t++] = r3 + 1; tris[t++] = 25;
            tris[t++] = r3 + 0; tris[t++] = 25;     tris[t++] = 26;
            tris[t++] = r3 + 5; tris[t++] = r3 + 0; tris[t++] = 26;
            tris[t++] = r3 + 5; tris[t++] = 26;     tris[t++] = 28;
            // Outer tail edges
            tris[t++] = r3 + 1; tris[t++] = r3 + 2; tris[t++] = 25;
            tris[t++] = r3 + 4; tris[t++] = r3 + 5; tris[t++] = 28;
            // Bottom tail fan
            tris[t++] = r3 + 2; tris[t++] = r3 + 3; tris[t++] = 27;
            tris[t++] = r3 + 2; tris[t++] = 27;     tris[t++] = 25;
            tris[t++] = r3 + 3; tris[t++] = r3 + 4; tris[t++] = 28;
            tris[t++] = r3 + 3; tris[t++] = 28;     tris[t++] = 27;
            // Rear V-notch bevel
            tris[t++] = 25;     tris[t++] = 27;     tris[t++] = 26;
            tris[t++] = 26;     tris[t++] = 27;     tris[t++] = 28;


            var mesh = new Mesh
            {
                name = "GliderFallbackBody",
                vertices = verts,
                colors = colors,
                triangles = tris,
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            if (Application.isPlaying)
            {
                mesh.UploadMeshData(true);
            }


            return mesh;
        }


        private static void WriteHexRing(
            Vector3[] verts,
            Color[] colors,
            int startIndex,
            float z,
            float yTop,
            float xHi,
            float yHi,
            float xLo,
            float yLo,
            float yBot,
            Color topCol,
            Color upperCol,
            Color lowerCol,
            Color botCol)
        {
            verts[startIndex + 0] = new Vector3(0f, yTop, z);     colors[startIndex + 0] = topCol;
            verts[startIndex + 1] = new Vector3(xHi, yHi, z);     colors[startIndex + 1] = upperCol;
            verts[startIndex + 2] = new Vector3(xLo, yLo, z);     colors[startIndex + 2] = lowerCol;
            verts[startIndex + 3] = new Vector3(0f, yBot, z);     colors[startIndex + 3] = botCol;
            verts[startIndex + 4] = new Vector3(-xLo, yLo, z);    colors[startIndex + 4] = lowerCol;
            verts[startIndex + 5] = new Vector3(-xHi, yHi, z);    colors[startIndex + 5] = upperCol;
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