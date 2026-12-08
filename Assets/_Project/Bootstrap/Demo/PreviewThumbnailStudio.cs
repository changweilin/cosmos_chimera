using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Crafting;
using Cosmimera.Creatures;
using Cosmimera.Food;
using Cosmimera.GameData;
using Cosmimera.Lobby;
using Cosmimera.WorldGen;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Cached 3D-to-2D thumbnail studio that renders characters, creatures, items, dishes, ingredients,
    /// elemental materials, eggs, buildings, and everyday objects into crisp UI textures on demand.
    /// </summary>
    /// <remarks>
    /// Pre: created on the main thread; never call capture methods from inside <c>OnGUI</c> on URP.
    /// Post: returns cached <see cref="Texture2D"/> instances owned by this studio (except external 2D portraits);
    ///       Dispose releases all generated textures, materials, RenderTexture, and stage GameObjects.
    /// Side effects: allocates offscreen RenderTexture, Camera, Lights, and cached Texture2D assets.
    /// </remarks>
    internal sealed class PreviewThumbnailStudio : IDisposable
    {
        private const int ThumbSize = 128;
        private const int HeadlessSize = 64;
        private static readonly Vector3 StageOrigin = new Vector3(0f, -800f, 0f);

        private readonly Shader _toonShader;
        private readonly Shader _sceneryShader;
        private readonly CharacterModelTable _characterModels;
        private readonly ConceptPortraitTable _portraits;
        private readonly CreatureModelTable _creatureModels;

        private readonly Dictionary<string, Texture2D> _cache = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        private readonly List<Texture2D> _generatedTextures = new List<Texture2D>();
        private readonly List<Material> _ownedMaterials = new List<Material>();

        private GameObject _stageRoot;
        private Transform _pivot;
        private Camera _camera;
        private RenderTexture _rt;
        private Material _gearMaterial;
        private Material[] _objectMaterials;
        private ICreatureViewFactory _creatureFactory;
        private bool _disposed;

        internal PreviewThumbnailStudio(
            Shader toonShader,
            Shader sceneryShader,
            CharacterModelTable characterModels,
            ConceptPortraitTable portraits,
            CreatureModelTable creatureModels)
        {
            _toonShader = toonShader;
            _sceneryShader = sceneryShader;
            _characterModels = characterModels;
            _portraits = portraits;
            _creatureModels = creatureModels;
        }

        internal Texture2D GetCharacter(string charId)
        {
            if (_disposed || string.IsNullOrEmpty(charId)) return null;
            Texture2D portrait = _portraits != null ? _portraits.FindCharacter(charId) : null;
            if (portrait != null) return portrait;

            string key = "char:" + CharacterModelTable.CanonicalAssetId(charId);
            if (_cache.TryGetValue(key, out Texture2D cached) && cached != null) return cached;

            if (_characterModels != null && _characterModels.TryFind(charId, out CharacterModelEntry entry) && entry.prefab != null)
            {
                Texture2D tex = CaptureCharacterPrefab(entry.prefab, entry.animatorController);
                if (tex != null)
                {
                    _cache[key] = tex;
                    return tex;
                }
            }

            return null;
        }

        internal Texture2D GetCreature(CreatureDef def)
        {
            if (_disposed || def == null) return null;
            Texture2D portrait = _portraits != null ? _portraits.FindCreature(def.LineId, def.Stage) : null;
            if (portrait != null) return portrait;

            string key = "creature:" + def.Id;
            if (_cache.TryGetValue(key, out Texture2D cached) && cached != null) return cached;

            Texture2D tex = CaptureCreature(def);
            if (tex != null) _cache[key] = tex;
            return tex;
        }

        internal Texture2D GetCraftItem(CraftItem item, ItemLook? look = null)
        {
            if (_disposed || item == null) return null;
            string key = look.HasValue
                ? $"craft:{item.Id}:{look.Value.Origin.PlanetTypeId}:{look.Value.Origin.PlanetSeed}:{look.Value.Seed}"
                : $"craft:{item.Id}";
            if (_cache.TryGetValue(key, out Texture2D cached) && cached != null) return cached;

            Mesh mesh = ItemMeshes.BuildCraftItem(item, look);
            Texture2D tex = CaptureOwnedMesh(mesh, GetGearMaterial(), Quaternion.Euler(16f, -32f, 0f));
            if (tex != null) _cache[key] = tex;
            return tex;
        }

        internal Texture2D GetVessel(VesselKind kind, Element? accent = null, int tier = 1)
        {
            if (_disposed) return null;
            string key = $"vessel:{kind}:{(accent.HasValue ? accent.Value.ToString() : "none")}:{tier}";
            if (_cache.TryGetValue(key, out Texture2D cached) && cached != null) return cached;

            Mesh mesh = ItemMeshes.BuildVessel(kind, accent, tier);
            Texture2D tex = CaptureOwnedMesh(mesh, GetGearMaterial(), Quaternion.Euler(14f, -26f, 0f));
            if (tex != null) _cache[key] = tex;
            return tex;
        }

        internal Texture2D GetFood(FoodItemSpec food)
        {
            if (_disposed || food == null) return null;
            string key = "food:" + food.Id;
            if (_cache.TryGetValue(key, out Texture2D cached) && cached != null) return cached;

            Mesh mesh = ItemMeshes.BuildDish(food);
            Texture2D tex = CaptureOwnedMesh(mesh, GetGearMaterial(), Quaternion.Euler(22f, -28f, 0f));
            if (tex != null) _cache[key] = tex;
            return tex;
        }

        internal Texture2D GetIngredient(IngredientSpec ingredient)
        {
            if (_disposed || ingredient == null) return null;
            string key = "ing:" + ingredient.Id;
            if (_cache.TryGetValue(key, out Texture2D cached) && cached != null) return cached;

            Mesh mesh = ItemMeshes.BuildIngredient(ingredient);
            Texture2D tex = CaptureOwnedMesh(mesh, GetGearMaterial(), Quaternion.Euler(16f, -30f, 0f));
            if (tex != null) _cache[key] = tex;
            return tex;
        }

        internal Texture2D GetElementalMaterial(MaterialKey matKey)
        {
            if (_disposed) return null;
            string key = $"mat:{matKey.Element}:{matKey.Tier}";
            if (_cache.TryGetValue(key, out Texture2D cached) && cached != null) return cached;

            Mesh mesh = ItemMeshes.BuildElementalMaterial(matKey);
            Texture2D tex = CaptureOwnedMesh(mesh, GetGearMaterial(), Quaternion.Euler(18f, -30f, 0f));
            if (tex != null) _cache[key] = tex;
            return tex;
        }

        internal Texture2D GetEgg(string eggId, bool ready, Element? element = null)
        {
            if (_disposed || string.IsNullOrEmpty(eggId)) return null;
            string key = $"egg:{eggId}:{(ready ? 1 : 0)}:{(element.HasValue ? element.Value.ToString() : "none")}";
            if (_cache.TryGetValue(key, out Texture2D cached) && cached != null) return cached;

            Mesh mesh = ItemMeshes.BuildEgg(eggId, ready, element);
            Texture2D tex = CaptureOwnedMesh(mesh, GetGearMaterial(), Quaternion.Euler(14f, -24f, 0f));
            if (tex != null) _cache[key] = tex;
            return tex;
        }

        internal Texture2D GetBuilding(HomesteadBlueprintSpec bp, ArchRegion region, ArchEra era)
        {
            if (_disposed || string.IsNullOrEmpty(bp.CatalogId)) return null;
            string key = $"bldg:{bp.CatalogId}:{region}:{era}";
            if (_cache.TryGetValue(key, out Texture2D cached) && cached != null) return cached;

            var spec = new ArchSpec(bp.MeshKind, region, era, bp.WidthM, bp.DepthM, bp.Storeys, 0.35f, 1UL);
            Mesh mesh = ArchitectureMeshes.Build(spec);
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Color fallbackCol = ArchitectureMeshes.PaletteFor(region, era, bp.MeshKind).Wall;
                Texture2D headless = CreateHeadlessMeshThumbnail(mesh, fallbackCol);
                Object.DestroyImmediate(mesh);
                _cache[key] = headless;
                return headless;
            }

            Material[] mats = BuildBuildingMaterials(region, era, bp.MeshKind, mesh.subMeshCount, out List<Material> tempMats);
            Texture2D tex = CaptureMeshWithMaterials(mesh, mats, Quaternion.Euler(16f, -36f, 0f));
            Object.DestroyImmediate(mesh);
            for (int i = 0; i < tempMats.Count; i++)
            {
                if (tempMats[i] != null) Object.DestroyImmediate(tempMats[i]);
            }
            if (tex != null) _cache[key] = tex;
            return tex;
        }

        internal Texture2D GetEverydayObject(string objectId, ArchRegion region, ArchEra era)
        {
            if (_disposed || string.IsNullOrEmpty(objectId)) return null;
            string key = $"obj:{objectId}:{region}:{era}";
            if (_cache.TryGetValue(key, out Texture2D cached) && cached != null) return cached;

            Mesh mesh = null;
            Material[] mats = null;
            if (Enum.TryParse(objectId, ignoreCase: true, out ObjectFunction fn))
            {
                ObjectKitTable kit = ObjectKitTable.Shared;
                if (kit != null)
                {
                    ObjectLookSpec lookSpec = ObjectLooks.Sample(fn, region, era, ArchMix.Pure(region, era), 1UL);
                    if (ObjectMeshes.TryBuild(lookSpec, kit, out Mesh built))
                    {
                        mesh = built;
                        mats = GetObjectMaterials();
                    }
                }
            }

            if (mesh == null)
            {
                mesh = ItemMeshes.BuildHarvestBundle((ulong)objectId.GetHashCode());
                mats = new[] { GetGearMaterial() };
            }

            Texture2D tex = CaptureMeshWithMaterials(mesh, mats, Quaternion.Euler(18f, -32f, 0f));
            Object.DestroyImmediate(mesh);
            if (tex != null) _cache[key] = tex;
            return tex;
        }

        private Texture2D CaptureOwnedMesh(Mesh mesh, Material material, Quaternion pose)
        {
            if (mesh == null) return null;
            try
            {
                return CaptureMeshWithMaterials(mesh, new[] { material }, pose);
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        private Texture2D CaptureMeshWithMaterials(Mesh mesh, Material[] materials, Quaternion pose)
        {
            if (mesh == null) return null;
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                return CreateHeadlessMeshThumbnail(mesh, new Color(0.65f, 0.72f, 0.85f));
            }

            EnsureStage();
            var go = new GameObject("ThumbTarget");
            go.transform.SetParent(_pivot, false);
            go.transform.localRotation = pose;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = materials;

            Texture2D tex = RenderStageObject(go, front34: false);
            Object.DestroyImmediate(go);
            return tex;
        }

        private Texture2D CaptureCharacterPrefab(GameObject prefab, RuntimeAnimatorController controller)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                return CreateHeadlessColorThumbnail(new Color(0.55f, 0.72f, 0.90f), new Color(0.92f, 0.78f, 0.48f));
            }

            EnsureStage();
            GameObject go = Object.Instantiate(prefab, _pivot, false);
            go.transform.localRotation = Quaternion.Euler(0f, 18f, 0f);
            CreatureGearAttachments.StripColliders(go);
            Animator anim = go.GetComponentInChildren<Animator>();
            if (anim != null)
            {
                if (controller != null) anim.runtimeAnimatorController = controller;
                anim.updateMode = AnimatorUpdateMode.UnscaledTime;
                anim.Update(0f);
            }

            Texture2D tex = RenderStageObject(go, front34: true);
            Object.DestroyImmediate(go);
            return tex;
        }

        private Texture2D CaptureCreature(CreatureDef def)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Element el = def.Mastery.Count > 0 ? def.Mastery[0].Element : Element.Wood;
                return CreateHeadlessColorThumbnail(ElementAccent(el), new Color(0.92f, 0.80f, 0.48f));
            }

            EnsureStage();
            _creatureFactory ??= _creatureModels != null
                ? (ICreatureViewFactory)new GlbCreatureViewFactory(
                    _creatureModels,
                    new ProceduralCreatureViewFactory(_toonShader),
                    _toonShader)
                : new ProceduralCreatureViewFactory(_toonShader);

            ICreatureView view = _creatureFactory.Create(new CreatureViewRequest(def, ally: true, SpawnRole.Normal, 0.55f));
            if (view is IAnimatedCreatureView anim)
            {
                anim.SetUnscaledTime(true);
                anim.SyncMotion(0f, false, false, 0f);
            }

            GameObject go = view.Root.gameObject;
            go.transform.SetParent(_pivot, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.Euler(0f, -26f, 0f);

            Texture2D tex = RenderStageObject(go, front34: true);
            view.Dispose();
            return tex;
        }

        private Texture2D RenderStageObject(GameObject target, bool front34)
        {
            Bounds bounds = CreatureGearAttachments.ComputeBounds(target);
            float maxExtent = Mathf.Max(0.28f, Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z)));
            float halfFovRad = _camera.fieldOfView * 0.5f * Mathf.Deg2Rad;
            float dist = (maxExtent * 0.68f) / Mathf.Max(0.1f, Mathf.Tan(halfFovRad));
            Vector3 centerLocal = bounds.center - _stageRoot.transform.position;

            if (front34)
            {
                _camera.transform.localPosition = centerLocal + new Vector3(0f, maxExtent * 0.08f, dist);
            }
            else
            {
                _camera.transform.localPosition = centerLocal + new Vector3(0f, maxExtent * 0.14f, dist);
            }
            _camera.transform.LookAt(_stageRoot.transform.position + centerLocal);

            RenderTexture prevActive = RenderTexture.active;
            _camera.enabled = true;
            _camera.Render();
            _camera.enabled = false;

            RenderTexture.active = _rt;
            var tex = new Texture2D(ThumbSize, ThumbSize, TextureFormat.RGBA32, mipChain: false)
            {
                name = "PreviewThumb_" + _generatedTextures.Count,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            tex.ReadPixels(new Rect(0, 0, ThumbSize, ThumbSize), 0, 0);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            RenderTexture.active = prevActive;

            _generatedTextures.Add(tex);
            return tex;
        }

        private void EnsureStage()
        {
            if (_stageRoot != null) return;

            _stageRoot = new GameObject("ThumbnailStudioStage");
            _stageRoot.hideFlags = HideFlags.DontSave;
            _stageRoot.transform.position = StageOrigin;

            var pivotGo = new GameObject("Pivot");
            pivotGo.transform.SetParent(_stageRoot.transform, false);
            _pivot = pivotGo.transform;

            _rt = new RenderTexture(ThumbSize, ThumbSize, 24, RenderTextureFormat.ARGB32)
            {
                name = "PreviewThumbnailRT",
            };
            _rt.Create();

            var camGo = new GameObject("ThumbnailCamera");
            camGo.transform.SetParent(_stageRoot.transform, false);
            _camera = camGo.AddComponent<Camera>();
            _camera.enabled = false;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(0.08f, 0.10f, 0.14f, 1f);
            _camera.fieldOfView = 28f;
            _camera.nearClipPlane = 0.05f;
            _camera.farClipPlane = 60f;
            _camera.targetTexture = _rt;

            var keyGo = new GameObject("KeyLight");
            keyGo.transform.SetParent(_stageRoot.transform, false);
            keyGo.transform.localRotation = Quaternion.Euler(32f, 148f, 0f);
            Light key = keyGo.AddComponent<Light>();
            key.type = LightType.Directional;
            key.intensity = 1.35f;
            key.color = new Color(1f, 0.98f, 0.94f);

            var fillGo = new GameObject("FillLight");
            fillGo.transform.SetParent(_stageRoot.transform, false);
            fillGo.transform.localRotation = Quaternion.Euler(15f, -35f, 0f);
            Light fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.intensity = 0.45f;
            fill.color = new Color(0.72f, 0.84f, 1f);
        }

        private Material GetGearMaterial()
        {
            if (_gearMaterial == null)
            {
                Shader scenery = _sceneryShader != null ? _sceneryShader : Shader.Find("Cosmimera/ToonScenery");
                _gearMaterial = CreatureGearAttachments.CreateGearMaterial(scenery, _toonShader);
                _ownedMaterials.Add(_gearMaterial);
            }
            return _gearMaterial;
        }

        private Material[] GetObjectMaterials()
        {
            if (_objectMaterials == null)
            {
                Shader scenery = _sceneryShader != null ? _sceneryShader : Shader.Find("Cosmimera/ToonScenery");
                if (scenery != null)
                {
                    _objectMaterials = ObjectMeshes.CreateMaterials(scenery);
                    for (int i = 0; i < _objectMaterials.Length; i++)
                    {
                        _ownedMaterials.Add(_objectMaterials[i]);
                    }
                }
                else
                {
                    _objectMaterials = new[] { GetGearMaterial(), GetGearMaterial() };
                }
            }
            return _objectMaterials;
        }

        private Material[] BuildBuildingMaterials(ArchRegion region, ArchEra era, BuildingKind kind,
            int subMeshCount, out List<Material> transient)
        {
            transient = new List<Material>();
            Shader scenery = _sceneryShader != null ? _sceneryShader : Shader.Find("Cosmimera/ToonScenery");
            if (scenery != null && subMeshCount >= ArchitectureMeshes.SubMeshCount)
            {
                ArchPalette p = ArchitectureMeshes.PaletteFor(region, era, kind);
                var mats = new Material[ArchitectureMeshes.SubMeshCount];
                mats[ArchitectureMeshes.WallSubMesh] = PlanetLook.SceneryMaterial(scenery, p.Wall, p.Weathering, p.WeatheringStrength, 0f, 0f, 0f);
                mats[ArchitectureMeshes.RoofSubMesh] = PlanetLook.SceneryMaterial(scenery, p.Roof, p.Weathering, p.WeatheringStrength, 0f, 0f, 0f);
                mats[ArchitectureMeshes.TrimSubMesh] = PlanetLook.SceneryMaterial(scenery, p.Trim, p.Trim, 0f, 0f, 0f, 0f);
                mats[ArchitectureMeshes.GlowSubMesh] = PlanetLook.SceneryMaterial(scenery, p.Glow, p.Glow, 0f, 0f, 0f, 0.9f);
                transient.AddRange(mats);
                return mats;
            }

            Material fallback = GetGearMaterial();
            var arr = new Material[Mathf.Max(1, subMeshCount)];
            for (int i = 0; i < arr.Length; i++) arr[i] = fallback;
            return arr;
        }

        private Texture2D CreateHeadlessMeshThumbnail(Mesh mesh, Color fallbackColor)
        {
            Color primary = fallbackColor;
            Color accent = Color.Lerp(fallbackColor, Color.white, 0.4f);
            var colors = new List<Color>();
            mesh.GetColors(colors);
            if (colors.Count > 0)
            {
                primary = colors[0];
                accent = colors[colors.Count / 2];
            }
            return CreateHeadlessColorThumbnail(primary, accent);
        }

        private Texture2D CreateHeadlessColorThumbnail(Color primary, Color accent)
        {
            var tex = new Texture2D(HeadlessSize, HeadlessSize, TextureFormat.RGBA32, mipChain: false)
            {
                name = "HeadlessThumb_" + _generatedTextures.Count,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };

            Color bg = new Color(0.08f, 0.10f, 0.14f, 1f);
            Color rim = new Color(0.84f, 0.70f, 0.42f, 1f);
            float c = (HeadlessSize - 1) * 0.5f;
            float r = HeadlessSize * 0.36f;

            for (int y = 0; y < HeadlessSize; y++)
            {
                for (int x = 0; x < HeadlessSize; x++)
                {
                    bool border = x <= 1 || y <= 1 || x >= HeadlessSize - 2 || y >= HeadlessSize - 2;
                    if (border)
                    {
                        tex.SetPixel(x, y, rim);
                        continue;
                    }

                    float dx = x - c;
                    float dy = y - c;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    if (dist <= r)
                    {
                        float t = Mathf.Clamp01(0.5f + (-dx + dy) / (2f * r));
                        tex.SetPixel(x, y, Color.Lerp(primary, accent, t * 0.65f));
                    }
                    else
                    {
                        tex.SetPixel(x, y, bg);
                    }
                }
            }

            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            _generatedTextures.Add(tex);
            return tex;
        }

        private static Color ElementAccent(Element el) => el switch
        {
            Element.Metal => new Color(0.76f, 0.78f, 0.84f),
            Element.Wood => new Color(0.32f, 0.72f, 0.42f),
            Element.Water => new Color(0.28f, 0.64f, 0.92f),
            Element.Fire => new Color(0.92f, 0.36f, 0.24f),
            Element.Earth => new Color(0.74f, 0.56f, 0.32f),
            Element.Ice => new Color(0.56f, 0.86f, 0.96f),
            Element.Wind => new Color(0.42f, 0.84f, 0.70f),
            Element.Thunder => new Color(0.94f, 0.80f, 0.26f),
            Element.Light => new Color(0.98f, 0.92f, 0.62f),
            Element.Shadow => new Color(0.58f, 0.40f, 0.84f),
            _ => new Color(0.84f, 0.72f, 0.44f),
        };

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            for (int i = 0; i < _generatedTextures.Count; i++)
            {
                if (_generatedTextures[i] != null) Object.DestroyImmediate(_generatedTextures[i]);
            }
            _generatedTextures.Clear();
            _cache.Clear();

            for (int i = 0; i < _ownedMaterials.Count; i++)
            {
                if (_ownedMaterials[i] != null) Object.DestroyImmediate(_ownedMaterials[i]);
            }
            _ownedMaterials.Clear();

            if (_camera != null) _camera.targetTexture = null;
            if (_rt != null)
            {
                _rt.Release();
                Object.DestroyImmediate(_rt);
                _rt = null;
            }
            if (_stageRoot != null)
            {
                Object.DestroyImmediate(_stageRoot);
                _stageRoot = null;
            }
        }
    }
}
