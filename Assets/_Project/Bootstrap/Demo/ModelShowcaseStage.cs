using System;
using System.Collections.Generic;
using Cosmimera.Creatures;
using Cosmimera.GameData;
using Cosmimera.WorldGen;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Isolated 3D RenderTexture stage for Pokémon-style 3-slot character and starter selection showcases.
    /// Renders only in-world Cosmimera assets (characters + signature vessels, or starter creatures + ground rings).
    /// </summary>
    /// <remarks>
    /// Pre: created on the main thread; toonShader/sceneryShader may be null.
    /// Post: Dispose releases RenderTexture, stage GameObjects, views, meshes, and transient materials.
    /// Side effects: allocates offscreen RenderTexture, Camera, Lights, and showcase models.
    /// </remarks>
    internal sealed class ModelShowcaseStage : IDisposable
    {
        private const int StageWidth = 1024;
        private const int StageHeight = 420;
        private static readonly Vector3 StageOrigin = new Vector3(0f, -650f, 0f);

        private sealed class SlotEntry
        {
            public GameObject Anchor;
            public Transform ModelPivot;
            public Transform VesselPivot;
            public GameObject Ring;
            public Material RingMaterial;
            public ICreatureView CreatureView;
            public Vector3 BaseLocalPos;
            public Bounds LocalHitBounds;
            public Color BaseRingColor;
            public float CurrentZ;
            public float CurrentScale = 1f;
            public float InspectYaw;
        }

        private readonly Shader _toonShader;
        private readonly Shader _sceneryShader;
        private readonly CreatureModelTable _creatureModels;
        private readonly GameObject _stageRoot;
        private readonly Camera _camera;
        private readonly RenderTexture _rt;
        private readonly List<SlotEntry> _slots = new List<SlotEntry>(3);
        private readonly List<Object> _owned = new List<Object>();

        private Material _gearMaterial;
        private int _selectedIndex;
        private int _hoveredIndex = -1;
        private float _elapsed;
        private float _cameraBaseY = 0.9f;
        private float _cameraBaseZ = 4.4f;
        private float _cameraLookY = 0.8f;
        private float _cameraCurrentX;
        private bool _disposed;

        internal Texture Texture => _rt;
        internal int SlotCount => _slots.Count;
        internal int SelectedIndex => _selectedIndex;
        internal int HoveredIndex => _hoveredIndex;

        internal ModelShowcaseStage(Shader toonShader, Shader sceneryShader, CreatureModelTable creatureModels = null)
        {
            _toonShader = toonShader;
            _sceneryShader = sceneryShader;
            _creatureModels = creatureModels;

            _stageRoot = new GameObject("ModelShowcaseStage");
            _stageRoot.hideFlags = HideFlags.DontSave;
            _stageRoot.transform.position = StageOrigin;

            _rt = new RenderTexture(StageWidth, StageHeight, 24, RenderTextureFormat.ARGB32)
            {
                name = "ModelShowcaseRT",
            };
            _rt.Create();

            var camGo = new GameObject("ShowcaseCamera");
            camGo.transform.SetParent(_stageRoot.transform, false);
            _camera = camGo.AddComponent<Camera>();
            // URP renders active cameras with targetTexture automatically; disabled under -nographics headless tests.
            _camera.enabled = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
            _camera.depth = -90f;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(0.05f, 0.07f, 0.13f, 1f);
            _camera.fieldOfView = 32f;
            _camera.nearClipPlane = 0.1f;
            _camera.farClipPlane = 40f;
            _camera.targetTexture = _rt;

            var keyGo = new GameObject("ShowcaseKeyLight");
            keyGo.transform.SetParent(_stageRoot.transform, false);
            keyGo.transform.localRotation = Quaternion.Euler(28f, 155f, 0f);
            Light key = keyGo.AddComponent<Light>();
            key.type = LightType.Directional;
            key.intensity = 1.35f;
            key.color = new Color(1f, 0.98f, 0.94f);

            var rimGo = new GameObject("ShowcaseRimLight");
            rimGo.transform.SetParent(_stageRoot.transform, false);
            rimGo.transform.localRotation = Quaternion.Euler(14f, -35f, 0f);
            Light rim = rimGo.AddComponent<Light>();
            rim.type = LightType.Directional;
            rim.intensity = 0.45f;
            rim.color = new Color(0.68f, 0.80f, 1f);
        }

        internal void SetupCharacters(CharacterModelTable table, IReadOnlyList<string> characterIds)
        {
            ClearSlots();
            if (characterIds == null || characterIds.Count == 0) return;

            _camera.backgroundColor = new Color(0.05f, 0.07f, 0.13f, 1f);
            _cameraBaseY = 1.05f;
            _cameraBaseZ = 4.65f;
            _cameraLookY = 0.82f;
            EnsureGearMaterial();

            int count = characterIds.Count;
            for (int i = 0; i < count; i++)
            {
                string cid = characterIds[i];
                Vector3 basePos = SlotArcPosition(i, count, spacingX: 1.55f, arcBackZ: -0.25f);
                Color ringCol = CharacterAccentColor(cid);
                SlotEntry slot = CreateSlotRoot($"CharacterSlot_{cid}", basePos, ringCol, ringRadius: 0.52f);

                GameObject model = null;
                if (table != null && table.TryFind(cid, out CharacterModelEntry entry) && entry.prefab != null)
                {
                    model = Object.Instantiate(entry.prefab, slot.ModelPivot, false);
                    CreatureGearAttachments.StripColliders(model);
                    Animator anim = model.GetComponentInChildren<Animator>();
                    if (anim != null)
                    {
                        if (entry.animatorController != null) anim.runtimeAnimatorController = entry.animatorController;
                        anim.updateMode = AnimatorUpdateMode.UnscaledTime;
                    }
                }
                else
                {
                    model = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    CreatureGearAttachments.StripColliders(model);
                    model.transform.SetParent(slot.ModelPivot, false);
                    model.transform.localPosition = new Vector3(0f, 0.85f, 0f);
                    model.transform.localScale = new Vector3(0.55f, 0.85f, 0.55f);
                    Renderer r = model.GetComponentInChildren<Renderer>();
                    if (r != null)
                    {
                        Material mat = CreateFlatMaterial(ringCol);
                        _owned.Add(mat);
                        r.sharedMaterial = mat;
                    }
                }

                // Float only the character's own signature Cosmimera capture vessel beside them.
                VesselKind vessel = BeginnerQuestRules.SignatureVessel(cid);
                Mesh vesselMesh = ItemMeshes.BuildVessel(vessel, accentElement: null, tier: 1);
                _owned.Add(vesselMesh);
                var vesselGo = new GameObject("SignatureVessel");
                vesselGo.transform.SetParent(slot.VesselPivot, false);
                vesselGo.transform.localPosition = Vector3.zero;
                vesselGo.transform.localScale = Vector3.one * 0.85f;
                vesselGo.AddComponent<MeshFilter>().sharedMesh = vesselMesh;
                vesselGo.AddComponent<MeshRenderer>().sharedMaterial = _gearMaterial;
                slot.VesselPivot.localPosition = new Vector3(0.54f, 0.95f, 0.16f);

                Bounds b = CreatureGearAttachments.ComputeBounds(slot.Anchor);
                Vector3 localCenter = slot.Anchor.transform.InverseTransformPoint(b.center);
                Vector3 size = new Vector3(
                    Mathf.Max(0.95f, b.size.x * 1.15f),
                    Mathf.Max(1.65f, b.size.y * 1.05f),
                    Mathf.Max(0.95f, b.size.z * 1.15f));
                slot.LocalHitBounds = new Bounds(localCenter, size);
                _slots.Add(slot);
            }

            _selectedIndex = Mathf.Clamp(_selectedIndex, 0, _slots.Count - 1);
            ApplyImmediateVisuals();
        }

        internal void SetupStarters(IReadOnlyList<CreatureDef> starters)
        {
            ClearSlots();
            if (starters == null || starters.Count == 0) return;

            _camera.backgroundColor = new Color(0.08f, 0.11f, 0.17f, 1f);
            _cameraBaseY = 0.85f;
            _cameraBaseZ = 3.75f;
            _cameraLookY = 0.52f;

            ICreatureViewFactory procedural = new ProceduralCreatureViewFactory(_toonShader);
            ICreatureViewFactory factory = _creatureModels != null
                ? (ICreatureViewFactory)new GlbCreatureViewFactory(_creatureModels, procedural, _toonShader)
                : procedural;

            int count = starters.Count;
            for (int i = 0; i < count; i++)
            {
                CreatureDef def = starters[i];
                Vector3 basePos = SlotArcPosition(i, count, spacingX: 1.45f, arcBackZ: -0.22f);
                Element elem = def.Mastery.Count > 0 ? def.Mastery[0].Element : Element.Light;
                Color ringCol = ElementRingColor(elem);
                SlotEntry slot = CreateSlotRoot($"StarterSlot_{def.Id}", basePos, ringCol, ringRadius: 0.58f);

                ICreatureView view = factory.Create(new CreatureViewRequest(def, ally: true, SpawnRole.Normal, 0.58f));
                if (view is IAnimatedCreatureView anim)
                {
                    anim.SetUnscaledTime(true);
                    anim.SyncMotion(0f, false, false, 0f);
                }

                GameObject model = view.Root.gameObject;
                model.transform.SetParent(slot.ModelPivot, false);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                CreatureGearAttachments.StripColliders(model);
                slot.CreatureView = view;

                Bounds b = CreatureGearAttachments.ComputeBounds(slot.Anchor);
                Vector3 localCenter = slot.Anchor.transform.InverseTransformPoint(b.center);
                Vector3 size = new Vector3(
                    Mathf.Max(1.0f, b.size.x * 1.25f),
                    Mathf.Max(1.1f, b.size.y * 1.2f),
                    Mathf.Max(1.0f, b.size.z * 1.25f));
                slot.LocalHitBounds = new Bounds(localCenter, size);
                _slots.Add(slot);
            }

            _selectedIndex = Mathf.Clamp(_selectedIndex, 0, _slots.Count - 1);
            ApplyImmediateVisuals();
        }

        internal void SelectIndex(int index)
        {
            if (_slots.Count == 0) return;
            int clamped = Mathf.Clamp(index, 0, _slots.Count - 1);
            if (_selectedIndex != clamped)
            {
                _selectedIndex = clamped;
                _slots[_selectedIndex].InspectYaw = 0f;
                if (_slots[_selectedIndex].CreatureView is IAnimatedCreatureView anim)
                {
                    anim.TriggerAttack(false);
                }
            }
        }

        internal void SetHoveredIndex(int index)
        {
            _hoveredIndex = index >= 0 && index < _slots.Count ? index : -1;
        }

        internal void RotateSelected(float deltaDegrees)
        {
            if (_selectedIndex < 0 || _selectedIndex >= _slots.Count) return;
            _slots[_selectedIndex].InspectYaw = Mathf.Repeat(_slots[_selectedIndex].InspectYaw + deltaDegrees, 360f);
        }

        internal int PickSlotAtViewport(float u, float v)
        {
            if (_disposed || _camera == null || _slots.Count == 0) return -1;
            Ray ray = _camera.ViewportPointToRay(new Vector3(Mathf.Clamp01(u), Mathf.Clamp01(v), 0f));

            int best = -1;
            float bestDist = float.MaxValue;
            for (int i = 0; i < _slots.Count; i++)
            {
                SlotEntry slot = _slots[i];
                if (slot.Anchor == null) continue;
                Vector3 worldCenter = slot.Anchor.transform.TransformPoint(slot.LocalHitBounds.center);
                Vector3 worldSize = slot.LocalHitBounds.size * slot.CurrentScale;
                var worldBounds = new Bounds(worldCenter, worldSize);
                if (worldBounds.IntersectRay(ray, out float dist) && dist < bestDist)
                {
                    bestDist = dist;
                    best = i;
                }
            }

            return best;
        }

        internal void Tick(float unscaledDt)
        {
            if (_disposed || _slots.Count == 0) return;
            float dt = Mathf.Clamp(unscaledDt, 0f, 0.1f);
            _elapsed += dt;
            float blend = dt > 0f ? Mathf.Clamp01(dt * 10f) : 1f;

            for (int i = 0; i < _slots.Count; i++)
            {
                SlotEntry slot = _slots[i];
                bool selected = i == _selectedIndex;
                bool hovered = i == _hoveredIndex;

                float targetZ = selected ? 0.48f : hovered ? 0.18f : 0f;
                float targetScale = selected ? 1.12f : hovered ? 1.05f : 1f;
                slot.CurrentZ = Mathf.Lerp(slot.CurrentZ, targetZ, blend);
                slot.CurrentScale = Mathf.Lerp(slot.CurrentScale, targetScale, blend);

                slot.Anchor.transform.localPosition = slot.BaseLocalPos + new Vector3(0f, 0f, slot.CurrentZ);
                slot.ModelPivot.localScale = Vector3.one * slot.CurrentScale;
                slot.ModelPivot.localRotation = Quaternion.Euler(0f, slot.InspectYaw, 0f);

                if (slot.VesselPivot != null)
                {
                    float bob = Mathf.Sin(_elapsed * 2.1f + i * 1.7f) * 0.045f;
                    slot.VesselPivot.localPosition = new Vector3(0.54f, 0.95f + bob, 0.16f);
                    slot.VesselPivot.localRotation = Quaternion.Euler(10f, _elapsed * 42f + i * 45f, 0f);
                }

                if (slot.Ring != null && slot.RingMaterial != null)
                {
                    float ringScale = selected ? 1.22f + 0.04f * Mathf.Sin(_elapsed * 3.2f) : hovered ? 1.10f : 0.95f;
                    slot.Ring.transform.localScale = new Vector3(ringScale, 0.015f, ringScale);
                    Color ringCol = selected
                        ? Color.Lerp(slot.BaseRingColor, Color.white, 0.35f)
                        : hovered
                            ? Color.Lerp(slot.BaseRingColor, Color.white, 0.15f)
                            : slot.BaseRingColor * 0.65f;
                    ringCol.a = 1f;
                    WriteMaterialColor(slot.RingMaterial, ringCol);
                }

                if (slot.CreatureView is IAnimatedCreatureView anim)
                {
                    anim.SyncMotion(0f, false, false, dt);
                }
            }

            float targetCamX = _slots[_selectedIndex].BaseLocalPos.x * 0.22f;
            _cameraCurrentX = Mathf.Lerp(_cameraCurrentX, targetCamX, blend);
            _camera.transform.localPosition = new Vector3(_cameraCurrentX, _cameraBaseY, _cameraBaseZ);
            _camera.transform.LookAt(_stageRoot.transform.position + new Vector3(_cameraCurrentX * 0.7f, _cameraLookY, 0f));
        }

        private void ApplyImmediateVisuals()
        {
            Tick(0.1f);
            _cameraCurrentX = _slots.Count > 0 ? _slots[_selectedIndex].BaseLocalPos.x * 0.22f : 0f;
            _camera.transform.localPosition = new Vector3(_cameraCurrentX, _cameraBaseY, _cameraBaseZ);
            _camera.transform.LookAt(_stageRoot.transform.position + new Vector3(_cameraCurrentX * 0.7f, _cameraLookY, 0f));
        }

        private SlotEntry CreateSlotRoot(string name, Vector3 basePos, Color ringColor, float ringRadius)
        {
            var anchor = new GameObject(name);
            anchor.transform.SetParent(_stageRoot.transform, false);
            anchor.transform.localPosition = basePos;

            var modelPivot = new GameObject("ModelPivot");
            modelPivot.transform.SetParent(anchor.transform, false);

            var vesselPivot = new GameObject("VesselPivot");
            vesselPivot.transform.SetParent(anchor.transform, false);

            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            CreatureGearAttachments.StripColliders(ring);
            ring.name = "SelectionRing";
            ring.transform.SetParent(anchor.transform, false);
            ring.transform.localPosition = new Vector3(0f, 0.015f, 0f);
            float diameter = ringRadius * 2f;
            ring.transform.localScale = new Vector3(diameter, 0.015f, diameter);

            Material ringMat = CreateFlatMaterial(ringColor);
            _owned.Add(ringMat);
            ring.GetComponent<Renderer>().sharedMaterial = ringMat;

            return new SlotEntry
            {
                Anchor = anchor,
                ModelPivot = modelPivot.transform,
                VesselPivot = vesselPivot.transform,
                Ring = ring,
                RingMaterial = ringMat,
                BaseLocalPos = basePos,
                BaseRingColor = ringColor,
            };
        }

        private void EnsureGearMaterial()
        {
            if (_gearMaterial != null) return;
            Shader scenery = _sceneryShader != null ? _sceneryShader : Shader.Find("Cosmimera/ToonScenery");
            _gearMaterial = CreatureGearAttachments.CreateGearMaterial(scenery, _toonShader);
            _owned.Add(_gearMaterial);
        }

        private Material CreateFlatMaterial(Color color)
        {
            if (_toonShader != null)
            {
                return PlanetLook.CreatureMaterial(_toonShader, color, 0f);
            }
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            return new Material(lit) { color = color };
        }

        private static void WriteMaterialColor(Material mat, Color color)
        {
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            else mat.color = color;
        }

        private static Vector3 SlotArcPosition(int index, int count, float spacingX, float arcBackZ)
        {
            float offset = index - (count - 1) * 0.5f;
            float z = Mathf.Abs(offset) > 0.1f ? arcBackZ : 0f;
            return new Vector3(offset * spacingX, 0f, z);
        }

        private static Color CharacterAccentColor(string characterId) => CharacterModelTable.CanonicalAssetId(characterId) switch
        {
            "chr_yeh_chengxi" => new Color(0.38f, 0.80f, 0.96f),
            "chr_roen" => new Color(0.70f, 0.48f, 0.96f),
            _ => new Color(0.92f, 0.42f, 0.36f),
        };

        private static Color ElementRingColor(Element element) => element switch
        {
            Element.Light => new Color(0.96f, 0.62f, 0.22f),
            Element.Shadow => new Color(0.45f, 0.62f, 0.96f),
            Element.Thunder => new Color(0.96f, 0.86f, 0.28f),
            _ => new Color(0.84f, 0.72f, 0.44f),
        };

        private void ClearSlots()
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                SlotEntry s = _slots[i];
                s.CreatureView?.Dispose();
                if (s.Anchor != null) Object.DestroyImmediate(s.Anchor);
            }
            _slots.Clear();

            for (int i = 0; i < _owned.Count; i++)
            {
                if (_owned[i] != null) Object.DestroyImmediate(_owned[i]);
            }
            _owned.Clear();
            _gearMaterial = null;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            ClearSlots();
            if (_camera != null) _camera.targetTexture = null;
            if (_rt != null)
            {
                _rt.Release();
                Object.DestroyImmediate(_rt);
            }
            if (_stageRoot != null) Object.DestroyImmediate(_stageRoot);
        }
    }
}
