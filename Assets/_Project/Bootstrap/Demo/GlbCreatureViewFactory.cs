using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.GameData;
using Cosmimera.WorldGen;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using Object = UnityEngine.Object;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Runtime GLB creature view factory implementing <see cref="ICreatureViewFactory"/>.
    /// Instantiates imported GLB models from <see cref="CreatureModelTable"/>, applies size scaling,
    /// toon/emissive/transparent material handling, and PlayableGraph skeletal animation, while delegating
    /// unmodeled species to a fallback <see cref="ICreatureViewFactory"/>.
    /// </summary>
    /// <remarks>
    /// Pre: <paramref name="fallback"/> non-null; main thread.
    /// Post: produces collider-free views with owned materials and PlayableGraphs cleaned up on Dispose.
    /// Side effects: instantiates GameObjects, Materials, and PlayableGraphs per created view.
    /// </remarks>
    /// <summary>Exposes resolved grip-mode animation metadata and cached 7+2 GLB socket transforms on a creature view.</summary>
    /// <remarks>Pre: view not disposed. Post: O(1) socket queries with zero allocations. Side effects: none.</remarks>
    internal interface ICreatureSocketView
    {
        /// <summary>Resolved grip mode from <see cref="CreatureAnimTable"/> (e.g. <c>two_handed</c>, <c>dual_wield</c>, <c>one_hand_shield</c>).</summary>
        string GripMode { get; }

        /// <summary>Resolved body plan from <see cref="CreatureAnimTable"/>.</summary>
        string BodyPlan { get; }

        /// <summary>Looks up a cached socket transform by name (e.g. <c>Socket_Mouth</c>, <c>Socket_EggCore</c>, <c>Socket_Weapon_R</c>).</summary>
        bool TryGetSocket(string socketName, out Transform socket);
    }

    internal sealed class GlbCreatureViewFactory : ICreatureViewFactory
    {
        private readonly CreatureModelTable _table;
        private readonly ICreatureViewFactory _fallback;
        private readonly Shader _toonShader;
        private readonly OnDemandAssetLoader _streamingLoader;
        private readonly CreatureAnimTable _animTable;

        /// <summary>Creates a GLB creature view factory with a fallback factory, optional streaming loader, and optional anim table.</summary>
        /// <remarks>
        /// Pre: fallback != null.
        /// Post: ready to create GLB (resident or streamed on demand) or fallback creature views.
        /// Side effects: none.
        /// </remarks>
        public GlbCreatureViewFactory(
            CreatureModelTable table,
            ICreatureViewFactory fallback,
            Shader toonShader,
            OnDemandAssetLoader streamingLoader = null,
            CreatureAnimTable animTable = null)
        {
            Contract.Requires(fallback != null, "fallback factory required");
            _table = table;
            _fallback = fallback;
            _toonShader = toonShader;
            _streamingLoader = streamingLoader;
            _animTable = animTable;
        }

        /// <summary>
        /// Computes the relative uniform scale applied to the child GLB <c>Model</c> transform so it matches
        /// <paramref name="request"/>'s <c>BodyRadiusM</c> (including Boss/Elite scaling) and individual <c>SizePermille</c>.
        /// </summary>
        /// <remarks>
        /// Pre: request.Def != null; request.BodyRadiusM &gt; 0; request.Look.SizePermille &gt; 0.
        /// Post: result in [0.05, 10.0].
        /// Side effects: none (pure).
        /// </remarks>
        public static float ComputeScale(in CreatureViewRequest request)
        {
            Contract.Requires(request.Def != null, "def required");
            Contract.Requires(request.BodyRadiusM > 0f, "body radius must be positive");
            Contract.Requires(request.Look.SizePermille > 0, "look must be constructed");

            float nominalRadius = NominalRadiusM(request.Def.SizeClass);
            float scale = (request.BodyRadiusM / nominalRadius) * (request.Look.SizePermille / 1000f);
            return Mathf.Clamp(scale, 0.05f, 10f);
        }

        /// <inheritdoc/>
        public ICreatureView Create(in CreatureViewRequest request)
        {
            Contract.Requires(request.Def != null, "def required");
            // Validate scale preconditions before touching the scene so a Pre violation leaks no objects.
            float scale = ComputeScale(request);

            CreatureModelEntry entry = default;
            bool acquiredFromStream = false;
            bool found = _table != null &&
                         _table.TryFind(request.Def.LineId, request.Def.Stage, out entry) &&
                         entry.modelPrefab != null;
            if (!found && _streamingLoader != null)
            {
                acquiredFromStream = _streamingLoader.TryAcquireCreature(
                    request.Def.LineId, request.Def.Stage, out entry, pinned: request.Ally);
                found = acquiredFromStream && entry.modelPrefab != null;
            }

            if (!found)
            {
                return _fallback.Create(request);
            }

            // Wrap under a Root object kept at localScale = (1,1,1) because RunSession.SyncViews overwrites Root.localScale.
            var root = new GameObject((request.Ally ? "Ally " : "Wild ") + request.Def.Id);
            GameObject model = Object.Instantiate(entry.modelPrefab, root.transform, false);
            model.name = "Model";
            model.transform.localScale = Vector3.one * scale;
            model.transform.localPosition = new Vector3(0f, -entry.naturalMinY * scale, 0f);
            model.transform.localRotation = Quaternion.identity;

            StripNonVisualComponents(model);

            var ownedMaterials = new List<Material>(8);
            PrepareMaterials(model, request.Look.ShadePermille, ownedMaterials);

            if (request.Role == SpawnRole.Elite)
            {
                AddEliteAura(root.transform, request, ownedMaterials);
            }

            // REQ: docs/design/planet-world.md#自然生物 — injured wilds and scarred captures show scar/chipped-horn marks.
            if (request.Look.Marks != InjuryMarks.None)
            {
                AddInjuryMarks(root.transform, request, ownedMaterials);
            }

            Animator animator = model.GetComponentInChildren<Animator>(true);
            if (animator == null)
            {
                animator = model.AddComponent<Animator>();
            }

            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.applyRootMotion = false;

            string gripMode = string.Empty;
            string bodyPlan = string.Empty;
            if (_animTable != null && _animTable.TryFindLine(request.Def.LineId, out CreatureAnimLineEntry animEntry))
            {
                gripMode = animEntry.defaultGripMode ?? string.Empty;
                bodyPlan = animEntry.bodyPlan ?? string.Empty;
            }

            Dictionary<string, Transform> sockets = IndexSockets(model.transform);

            return new GlbCreatureView(
                root, animator, entry, ownedMaterials,
                acquiredFromStream ? _streamingLoader : null,
                acquiredFromStream ? request.Def.LineId : null,
                gripMode,
                bodyPlan,
                sockets);
        }

        private static Dictionary<string, Transform> IndexSockets(Transform modelRoot)
        {
            Dictionary<string, Transform> sockets = null;
            Transform[] all = modelRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                string n = all[i].name;
                if (!n.StartsWith("Socket_", StringComparison.Ordinal))
                {
                    continue;
                }

                sockets ??= new Dictionary<string, Transform>(9, StringComparer.Ordinal);
                if (!sockets.ContainsKey(n))
                {
                    sockets[n] = all[i];
                }
            }

            if (sockets != null)
            {
                AliasSocketIfMissing(sockets, "Socket_Weapon_R",
                    "Socket_RightHand", "Socket_RightPaw", "Socket_RightHoof", "Socket_RightFoot");
                AliasSocketIfMissing(sockets, "Socket_Weapon_L",
                    "Socket_LeftHand", "Socket_LeftPaw", "Socket_LeftHoof", "Socket_LeftFoot");
            }

            return sockets;
        }

        private static void AliasSocketIfMissing(
            Dictionary<string, Transform> sockets,
            string canonical,
            string alt1,
            string alt2,
            string alt3,
            string alt4)
        {
            if (sockets.ContainsKey(canonical))
            {
                return;
            }

            if (sockets.TryGetValue(alt1, out Transform t) ||
                sockets.TryGetValue(alt2, out t) ||
                sockets.TryGetValue(alt3, out t) ||
                sockets.TryGetValue(alt4, out t))
            {
                sockets[canonical] = t;
            }
        }

        private static float NominalRadiusM(CreatureSizeClass sizeClass) => sizeClass switch
        {
            CreatureSizeClass.XS => 0.2f,
            CreatureSizeClass.S => 0.4f,
            CreatureSizeClass.M => 0.7f,
            CreatureSizeClass.L => 1.1f,
            CreatureSizeClass.XL => 1.6f,
            _ => 0.7f,
        };

        private static void StripNonVisualComponents(GameObject go)
        {
            foreach (Collider col in go.GetComponentsInChildren<Collider>(true))
            {
                CreatureGearAttachments.DestroyObject(col);
            }

            foreach (Camera cam in go.GetComponentsInChildren<Camera>(true))
            {
                CreatureGearAttachments.DestroyObject(cam);
            }

            foreach (Light light in go.GetComponentsInChildren<Light>(true))
            {
                CreatureGearAttachments.DestroyObject(light);
            }
        }

        private void PrepareMaterials(GameObject model, int shadePermille, List<Material> owned)
        {
            var matCache = new Dictionary<Material, Material>(8);
            Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer renderer = renderers[r];
                Material[] shared = renderer.sharedMaterials;
                if (shared == null || shared.Length == 0)
                {
                    continue;
                }

                var next = new Material[shared.Length];
                for (int i = 0; i < shared.Length; i++)
                {
                    Material src = shared[i];
                    if (src == null)
                    {
                        continue;
                    }

                    if (!matCache.TryGetValue(src, out Material clone))
                    {
                        clone = CloneOrConvertMaterial(src, shadePermille);
                        matCache[src] = clone;
                        owned.Add(clone);
                    }

                    next[i] = clone;
                }

                renderer.sharedMaterials = next;
            }
        }

        private Material CloneOrConvertMaterial(Material src, int shadePermille)
        {
            // Preserve transparent (e.g. translucent serpent belly) and emissive glTFast materials as cloned PBR/Unlit mats.
            if (_toonShader == null || IsTransparent(src) || IsEmissive(src))
            {
                var cloned = new Material(src);
                if (shadePermille != 0)
                {
                    Color baseCol = ReadBaseColor(cloned);
                    WriteBaseColor(cloned, ApplyIndividualShade(baseCol, shadePermille));
                }

                return cloned;
            }

            Color col = ApplyIndividualShade(ReadBaseColor(src), shadePermille);
            Material toon = PlanetLook.CreatureMaterial(_toonShader, col, 0.008f);
            toon.SetFloat("_OutlinePerMetre", 0.002f);
            toon.SetFloat("_OutlineDepthBias", 0.006f);
            Texture tex = ReadBaseTexture(src);
            if (tex != null && toon.HasProperty("_BaseMap"))
            {
                toon.SetTexture("_BaseMap", tex);
            }

            return toon;
        }

        private static bool IsTransparent(Material mat)
        {
            if (mat.renderQueue >= 3000)
            {
                return true;
            }

            string renderType = mat.GetTag("RenderType", false, string.Empty);
            if (string.Equals(renderType, "Transparent", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (mat.HasProperty("_Surface") && mat.GetFloat("_Surface") >= 0.5f)
            {
                return true;
            }

            return ReadBaseColor(mat).a < 0.99f;
        }

        private static bool IsEmissive(Material mat)
        {
            if (mat.HasProperty("emissiveFactor"))
            {
                Color em = mat.GetColor("emissiveFactor");
                if (em.maxColorComponent > 0.05f)
                {
                    return true;
                }
            }

            if (mat.HasProperty("_EmissionColor"))
            {
                Color em = mat.GetColor("_EmissionColor");
                if (em.maxColorComponent > 0.05f)
                {
                    return true;
                }
            }

            return false;
        }

        private static Color ReadBaseColor(Material mat)
        {
            if (mat.HasProperty("baseColorFactor"))
            {
                return mat.GetColor("baseColorFactor");
            }

            if (mat.HasProperty("_BaseColor"))
            {
                return mat.GetColor("_BaseColor");
            }

            if (mat.HasProperty("_Color"))
            {
                return mat.GetColor("_Color");
            }

            return Color.white;
        }

        private static void WriteBaseColor(Material mat, Color color)
        {
            if (mat.HasProperty("baseColorFactor"))
            {
                mat.SetColor("baseColorFactor", color);
            }

            if (mat.HasProperty("_BaseColor"))
            {
                mat.SetColor("_BaseColor", color);
            }

            if (mat.HasProperty("_Color"))
            {
                mat.SetColor("_Color", color);
            }
        }

        private static Texture ReadBaseTexture(Material mat)
        {
            if (mat.HasProperty("baseColorTexture"))
            {
                Texture t = mat.GetTexture("baseColorTexture");
                if (t != null) return t;
            }

            if (mat.HasProperty("_BaseMap"))
            {
                Texture t = mat.GetTexture("_BaseMap");
                if (t != null) return t;
            }

            if (mat.HasProperty("_MainTex"))
            {
                Texture t = mat.GetTexture("_MainTex");
                if (t != null) return t;
            }

            return null;
        }

        private static Color ApplyIndividualShade(Color baseColor, int shadePermille)
        {
            if (shadePermille == 0)
            {
                return baseColor;
            }

            float t = Mathf.Clamp01(Mathf.Abs(shadePermille) / 1000f) * 0.55f;
            Color target = shadePermille > 0 ? Color.white : Color.black;
            Color tinted = Color.Lerp(baseColor, target, t);
            tinted.a = baseColor.a;
            return tinted;
        }

        private void AddEliteAura(Transform root, in CreatureViewRequest request, List<Material> owned)
        {
            float diameter = PlaceholderCreatureViewFactory.Scale(request);
            GameObject aura = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            aura.name = "EliteAura";
            CreatureGearAttachments.DestroyObject(aura.GetComponent<Collider>());
            aura.transform.SetParent(root, false);
            aura.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            aura.transform.localScale = new Vector3(diameter * 1.15f, 0.03f, diameter * 1.15f);

            var color = new Color(0.62f, 0.08f, 0.12f);
            Material mat;
            if (_toonShader != null)
            {
                mat = PlanetLook.CreatureMaterial(_toonShader, color, 0.01f);
            }
            else
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                mat = new Material(lit) { color = color };
            }

            owned.Add(mat);
            aura.GetComponent<Renderer>().sharedMaterial = mat;
        }

        private void AddInjuryMarks(Transform root, in CreatureViewRequest request, List<Material> owned)
        {
            float r = Mathf.Max(0.25f, request.BodyRadiusM * (request.Look.SizePermille / 1000f));
            var scarColor = new Color(0.54f, 0.24f, 0.22f);
            Material mat = _toonShader != null
                ? PlanetLook.CreatureMaterial(_toonShader, scarColor, 0.004f)
                : new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")) { color = scarColor };
            owned.Add(mat);

            if ((request.Look.Marks & InjuryMarks.Scar) != 0)
            {
                GameObject scar = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                scar.name = "Scar";
                CreatureGearAttachments.DestroyObject(scar.GetComponent<Collider>());
                scar.transform.SetParent(root, false);
                scar.transform.localPosition = new Vector3(r * 0.28f, r * 0.85f, r * 0.55f);
                scar.transform.localRotation = Quaternion.Euler(0f, 0f, 35f);
                scar.transform.localScale = new Vector3(r * 0.07f, r * 0.26f, r * 0.05f);
                Renderer mr = scar.GetComponent<Renderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }

            if ((request.Look.Marks & InjuryMarks.ChippedHorn) != 0)
            {
                GameObject chip = GameObject.CreatePrimitive(PrimitiveType.Cube);
                chip.name = "Chip";
                CreatureGearAttachments.DestroyObject(chip.GetComponent<Collider>());
                chip.transform.SetParent(root, false);
                chip.transform.localPosition = new Vector3(-r * 0.24f, r * 1.15f, r * 0.18f);
                chip.transform.localRotation = Quaternion.Euler(20f, 0f, -30f);
                chip.transform.localScale = new Vector3(r * 0.14f, r * 0.14f, r * 0.14f);
                Renderer mr = chip.GetComponent<Renderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
        }

        private sealed class GlbCreatureView : ICreatureView, IAnimatedCreatureView, ICreatureSocketView
        {
            private const int SlotIdle = 0;
            private const int SlotWalk = 1;
            private const int SlotRun = 2;
            private const int SlotGuard = 3;
            private const int SlotAttack = 4;
            private const int SlotCast = 5;
            private const int SlotRoll = 6;
            private const int SlotDown = 7;
            private const int SlotCount = 8;

            private GameObject _root;
            private readonly List<Material> _materials;
            private readonly OnDemandAssetLoader _streamingLoader;
            private readonly string _streamLineId;
            private readonly string _gripMode;
            private readonly string _bodyPlan;
            private readonly Dictionary<string, Transform> _sockets;
            private readonly AnimationClip[] _clips = new AnimationClip[SlotCount];
            private readonly AnimationClipPlayable[] _playables = new AnimationClipPlayable[SlotCount];
            private readonly float[] _weights = new float[SlotCount];
            private PlayableGraph _graph;
            private AnimationMixerPlayable _mixer;
            private bool _hasGraph;
            private int _activeSlot = -1;
            private int _oneShotSlot = -1;
            private float _oneShotRemaining;
            private float _downElapsed;
            private bool _fainted;

            public GlbCreatureView(
                GameObject root,
                Animator animator,
                in CreatureModelEntry entry,
                List<Material> materials,
                OnDemandAssetLoader streamingLoader = null,
                string streamLineId = null,
                string gripMode = "",
                string bodyPlan = "",
                Dictionary<string, Transform> sockets = null)
            {
                _root = root;
                _materials = materials;
                _streamingLoader = streamingLoader;
                _streamLineId = streamLineId;
                _gripMode = gripMode ?? string.Empty;
                _bodyPlan = bodyPlan ?? string.Empty;
                _sockets = sockets;

                _clips[SlotIdle] = entry.idleClip;
                _clips[SlotWalk] = entry.walkClip;
                _clips[SlotRun] = entry.runClip;
                _clips[SlotGuard] = entry.guardClip;
                _clips[SlotAttack] = entry.attackClip;
                _clips[SlotCast] = entry.castClip;
                _clips[SlotRoll] = entry.rollClip;
                _clips[SlotDown] = entry.downClip;

                bool anyClip = false;
                for (int i = 0; i < SlotCount; i++)
                {
                    if (_clips[i] != null)
                    {
                        anyClip = true;
                        break;
                    }
                }

                if (anyClip && animator != null)
                {
                    _graph = PlayableGraph.Create(root.name);
                    _graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
                    _mixer = AnimationMixerPlayable.Create(_graph, SlotCount);
                    var output = AnimationPlayableOutput.Create(_graph, "CreatureAnim", animator);
                    output.SetSourcePlayable(_mixer);

                    for (int i = 0; i < SlotCount; i++)
                    {
                        if (_clips[i] == null)
                        {
                            continue;
                        }

                        _playables[i] = AnimationClipPlayable.Create(_graph, _clips[i]);
                        _graph.Connect(_playables[i], 0, _mixer, i);
                    }

                    int startSlot = PickSlot(SlotIdle, SlotWalk, SlotRun);
                    if (startSlot >= 0)
                    {
                        _activeSlot = startSlot;
                        _weights[startSlot] = 1f;
                        _mixer.SetInputWeight(startSlot, 1f);
                    }

                    _graph.Play();
                    _graph.Evaluate(0f);
                    _hasGraph = true;
                }
            }

            public string GripMode => _gripMode;

            public string BodyPlan => _bodyPlan;

            public bool TryGetSocket(string socketName, out Transform socket)
            {
                if (_root != null && _sockets != null && !string.IsNullOrEmpty(socketName) &&
                    _sockets.TryGetValue(socketName, out socket) && socket != null)
                {
                    return true;
                }

                socket = null;
                return false;
            }

            public Transform Root
            {
                get
                {
                    Contract.Requires(_root != null, "creature view has been disposed");
                    return _root.transform;
                }
            }

            public void SyncMotion(float speedMps, bool isBlocking, bool isFainted, float dt)
            {
                if (_root == null || !_hasGraph || !_graph.IsValid())
                {
                    return;
                }

                float safeDt = dt > 0f ? dt : 0f;
                if (_oneShotSlot >= 0)
                {
                    _oneShotRemaining -= safeDt;
                    if (_oneShotRemaining <= 0f)
                    {
                        _oneShotSlot = -1;
                        _oneShotRemaining = 0f;
                    }
                }

                int targetSlot;
                if (isFainted || _fainted)
                {
                    if (_activeSlot != SlotDown && _clips[SlotDown] != null)
                    {
                        _downElapsed = 0f;
                        _playables[SlotDown].SetTime(0d);
                        _playables[SlotDown].SetSpeed(1d);
                    }

                    targetSlot = PickSlot(SlotDown, SlotIdle);
                    if (targetSlot == SlotDown && _clips[SlotDown] != null)
                    {
                        _downElapsed += safeDt;
                        double clipLen = Math.Max(0.05d, _clips[SlotDown].length);
                        if (_downElapsed >= clipLen)
                        {
                            // glTFast marks imported clips as looping; clamp at the final frame so fainted units stay down.
                            _playables[SlotDown].SetSpeed(0d);
                            _playables[SlotDown].SetTime(clipLen - 0.001d);
                        }
                    }
                }
                else if (_oneShotSlot >= 0 && _clips[_oneShotSlot] != null)
                {
                    targetSlot = _oneShotSlot;
                }
                else if (isBlocking)
                {
                    targetSlot = PickSlot(SlotGuard, SlotIdle);
                }
                else if (speedMps >= 4.2f)
                {
                    targetSlot = PickSlot(SlotRun, SlotWalk, SlotIdle);
                }
                else if (speedMps >= 0.35f)
                {
                    targetSlot = PickSlot(SlotWalk, SlotRun, SlotIdle);
                }
                else
                {
                    targetSlot = PickSlot(SlotIdle, SlotWalk, SlotRun);
                }

                if (targetSlot < 0)
                {
                    return;
                }

                _activeSlot = targetSlot;
                float blend = safeDt > 0f ? Mathf.Clamp01(safeDt * 10f) : 1f;
                for (int i = 0; i < SlotCount; i++)
                {
                    if (_clips[i] == null)
                    {
                        continue;
                    }

                    float goal = i == targetSlot ? 1f : 0f;
                    _weights[i] = Mathf.Lerp(_weights[i], goal, blend);
                    _mixer.SetInputWeight(i, _weights[i]);
                }
            }

            public void TriggerAttack(bool isRangedOrCast)
            {
                if (_root == null || !_hasGraph || !_graph.IsValid() || _fainted)
                {
                    return;
                }

                int slot = isRangedOrCast
                    ? PickSlot(SlotCast, SlotAttack)
                    : PickSlot(SlotAttack, SlotCast);
                TriggerOneShot(slot);
            }

            public void TriggerRoll()
            {
                if (_root == null || !_hasGraph || !_graph.IsValid() || _fainted)
                {
                    return;
                }

                TriggerOneShot(PickSlot(SlotRoll));
            }

            public void SetUnscaledTime(bool unscaled)
            {
                if (_root == null || !_hasGraph || !_graph.IsValid())
                {
                    return;
                }

                _graph.SetTimeUpdateMode(unscaled ? DirectorUpdateMode.UnscaledGameTime : DirectorUpdateMode.GameTime);
            }

            public void ShowFainted()
            {
                Contract.Requires(_root != null, "creature view has been disposed");
                if (_fainted)
                {
                    return;
                }

                _fainted = true;
                _oneShotSlot = -1;
                _oneShotRemaining = 0f;
                for (int i = 0; i < _materials.Count; i++)
                {
                    Material m = _materials[i];
                    if (m == null)
                    {
                        continue;
                    }

                    Color existing = ReadBaseColor(m);
                    var grey = new Color(Color.grey.r, Color.grey.g, Color.grey.b, existing.a);
                    WriteBaseColor(m, grey);
                    if (m.HasProperty("emissiveFactor"))
                    {
                        m.SetColor("emissiveFactor", Color.black);
                    }

                    if (m.HasProperty("_EmissionColor"))
                    {
                        m.SetColor("_EmissionColor", Color.black);
                    }
                }

                if (_hasGraph && _graph.IsValid() && _clips[SlotDown] != null)
                {
                    _downElapsed = 0f;
                    _playables[SlotDown].SetTime(0d);
                    _playables[SlotDown].SetSpeed(1d);
                    for (int i = 0; i < SlotCount; i++)
                    {
                        if (_clips[i] == null) continue;
                        _weights[i] = i == SlotDown ? 1f : 0f;
                        _mixer.SetInputWeight(i, _weights[i]);
                    }

                    _activeSlot = SlotDown;
                    _graph.Evaluate(0f);
                }
            }

            public void Dispose()
            {
                if (_root == null)
                {
                    return;
                }

                if (_hasGraph && _graph.IsValid())
                {
                    _graph.Destroy();
                    _hasGraph = false;
                }

                CreatureGearAttachments.DestroyObject(_root);
                _root = null;

                for (int i = 0; i < _materials.Count; i++)
                {
                    if (_materials[i] != null)
                    {
                        CreatureGearAttachments.DestroyObject(_materials[i]);
                    }
                }

                _materials.Clear();
                if (_streamingLoader != null && !string.IsNullOrEmpty(_streamLineId))
                {
                    _streamingLoader.ReleaseCreature(_streamLineId);
                }
            }

            private void TriggerOneShot(int slot)
            {
                if (slot < 0 || _clips[slot] == null)
                {
                    return;
                }

                _oneShotSlot = slot;
                _oneShotRemaining = _clips[slot].length > 0.05f ? _clips[slot].length : 0.45f;
                _playables[slot].SetSpeed(1d);
                _playables[slot].SetTime(0d);
                for (int i = 0; i < SlotCount; i++)
                {
                    if (_clips[i] == null) continue;
                    _weights[i] = i == slot ? 1f : 0f;
                    _mixer.SetInputWeight(i, _weights[i]);
                }

                _activeSlot = slot;
                _graph.Evaluate(0f);
            }

            private int PickSlot(int a) =>
                a >= 0 && a < SlotCount && _clips[a] != null ? a : -1;

            private int PickSlot(int a, int b) =>
                PickSlot(a) >= 0 ? a : PickSlot(b);

            private int PickSlot(int a, int b, int c) =>
                PickSlot(a) >= 0 ? a : PickSlot(b) >= 0 ? b : PickSlot(c);
        }
    }
}
