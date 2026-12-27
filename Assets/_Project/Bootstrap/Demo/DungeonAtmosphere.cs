using System;
using System.Collections.Generic;
using Cosmimera.Core.Contracts;
using Cosmimera.Planet;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;


namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>Per-terrain look of an interior dungeon (combat-feel.md#地城氛圍; PA-24 Supercell stylized pass).</summary>
    /// <remarks>Pre: none. Post: immutable. Side effects: none.</remarks>
    internal readonly struct DungeonMood
    {
        /// <summary>Flat ambient replacing the sky ambient.</summary>
        public readonly Color Ambient;


        /// <summary>Fog and camera clear colour (no ceiling yet, so this is also what shows above the walls).</summary>
        public readonly Color Fog;


        /// <summary>Colour of the room emitters and their point lights.</summary>
        public readonly Color Light;


        /// <summary>Fog start / end, m.</summary>
        public readonly float FogStartM;
        public readonly float FogEndM;


        /// <summary>URP ColorAdjustments saturation (−100…100).</summary>
        public readonly float Saturation;


        /// <summary>Indoors: ambient, sun, sky and clear colour are pulled dark. Surface mazes keep the sky and time of day.</summary>
        public readonly bool Darken;


        /// <summary>Deterministic lamp/torch breathing speed (rad/s) tailored to the dungeon's cultural mood.</summary>
        public readonly float PulseSpeed;


        /// <summary>Deterministic lamp/torch breathing amplitude (0…0.15) around base intensity.</summary>
        public readonly float PulseAmplitude;


        private DungeonMood(Color ambient, Color fog, Color light, float fogStartM, float fogEndM, float saturation,
            bool darken = true, float pulseSpeed = 3.8f, float pulseAmplitude = 0.06f)
        {
            Darken = darken;
            Ambient = ambient;
            Fog = fog;
            Light = light;
            FogStartM = fogStartM;
            FogEndM = fogEndM;
            Saturation = saturation;
            PulseSpeed = pulseSpeed;
            PulseAmplitude = pulseAmplitude;
        }


        /// <summary>Mood for an interior advanced terrain; unknown ids get a neutral cool-indigo mood.</summary>
        /// <remarks>Pre: none. Post: FogStartM &lt; FogEndM. Side effects: none.</remarks>
        // PA-07-05 + PA-24: Supercell / Clash Royale stylized cultural dungeon palettes — warm golden/amber/arcane
        // point lights dramatically contrasted against cool royal-purple / deep-indigo shadows, while keeping
        // FogStartM >= 10 m for crystal-clear 6–12 m combat arena readability.
        public static DungeonMood For(string terrainId) => terrainId switch
        {
            // 神殿暖金塵光：冷紫藍陰影襯托暖金日塵光束與神聖光暈
            "temple" => new DungeonMood(new Color(0.18f, 0.16f, 0.25f), new Color(0.06f, 0.05f, 0.10f),
                new Color(1.00f, 0.84f, 0.42f), 12f, 74f, -4f, true, 2.6f, 0.05f),
            // 古墓冷紫奧術霧氣：深暮紫藍暗影搭配神秘奧術紫晶光源
            "crypt" or "tomb" => new DungeonMood(new Color(0.14f, 0.12f, 0.26f), new Color(0.07f, 0.04f, 0.14f),
                new Color(0.74f, 0.56f, 1.00f), 11f, 64f, -6f, true, 3.2f, 0.07f),
            // 熔爐琥珀餘燼光暈：冷紫黑曜暗影與熾熱琥珀火光強烈冷暖對比
            "forge" => new DungeonMood(new Color(0.15f, 0.12f, 0.22f), new Color(0.06f, 0.03f, 0.09f),
                new Color(1.00f, 0.56f, 0.18f), 11f, 62f, 4f, true, 5.4f, 0.08f),
            // 寒窟冰青微塵：冰藍紫暗影襯托清透冰青微塵與晶體散射
            "frost_cavern" or "ice_cavern" => new DungeonMood(new Color(0.11f, 0.18f, 0.30f), new Color(0.03f, 0.08f, 0.17f),
                new Color(0.42f, 0.96f, 1.00f), 12f, 68f, -2f, true, 2.2f, 0.05f),
            "laboratory" => new DungeonMood(new Color(0.13f, 0.19f, 0.29f), new Color(0.03f, 0.07f, 0.14f),
                new Color(0.40f, 0.94f, 1.00f), 12f, 74f, -10f, true, 2.8f, 0.04f),
            "deep_sea" => new DungeonMood(new Color(0.08f, 0.16f, 0.28f), new Color(0.02f, 0.06f, 0.15f),
                new Color(0.26f, 1.00f, 0.88f), 10f, 58f, -4f, true, 2.4f, 0.06f),
            "cave" => new DungeonMood(new Color(0.15f, 0.14f, 0.23f), new Color(0.05f, 0.04f, 0.10f),
                new Color(1.00f, 0.64f, 0.24f), 10f, 60f, -6f, true, 4.8f, 0.08f),
            "tower" => new DungeonMood(new Color(0.15f, 0.15f, 0.27f), new Color(0.05f, 0.05f, 0.13f),
                new Color(1.00f, 0.90f, 0.48f), 12f, 82f, -6f, true, 3.2f, 0.06f),
            "space" => new DungeonMood(new Color(0.14f, 0.15f, 0.29f), new Color(0.02f, 0.02f, 0.09f),
                new Color(0.78f, 0.88f, 1.00f), 14f, 92f, -8f, true, 2.0f, 0.04f),
            // Surface mazes (combat-feel.md#地城氛圍): no darkening; the haze above the walls takes the terrain's tint.
            // A haze, not a wall of fog: the maze has to stay readable from one end of a corridor to the other.
            "rainforest" => new DungeonMood(default, new Color(0.42f, 0.60f, 0.46f), default, 30f, 240f, -4f, false),
            "volcano" => new DungeonMood(default, new Color(0.48f, 0.31f, 0.30f), default, 35f, 260f, -2f, false),
            "ice_cap" => new DungeonMood(default, new Color(0.78f, 0.90f, 0.98f), default, 40f, 300f, -5f, false),
            "labyrinth" => new DungeonMood(default, new Color(0.26f, 0.20f, 0.38f), default, 28f, 210f, -8f, false),
            _ => new DungeonMood(new Color(0.15f, 0.15f, 0.24f), new Color(0.04f, 0.05f, 0.11f),
                new Color(0.96f, 0.90f, 0.82f), 10f, 70f, -10f, true, 3.6f, 0.05f),
        };
    }


    /// <summary>
    /// Advanced-terrain dungeon atmosphere (combat-feel.md#地城氛圍): short terrain-tinted fog, stylized chroma and
    /// vignette; indoors also cool-indigo darkened ambient, sun and sky and one lamp with a point light per room.
    /// Presentation only; never touches rule state.
    /// </summary>
    /// <remarks>
    /// Pre: <see cref="Configure"/> once before use; the surface AtmosphereDriver (if any) writes in its own LateUpdate,
    ///      which this runs after (execution order), so the override wins while inside.
    /// Post: while weight is 0 nothing is overridden; after a full fade-out the fog distances it changed are restored.
    /// Side effects: RenderSettings, sun intensity, sky shader globals, a global Volume, point lights.
    /// </remarks>
    [DefaultExecutionOrder(1000)]
    internal sealed class DungeonAtmosphere : MonoBehaviour
    {
        private const float FadeSeconds = 0.6f;
        private const float SunScale = 0.22f;
        // PA-24: Balanced vignette keeps 6–12 m combat readability open while framing edges in cool shadow mystery.
        private const float VignetteIntensity = 0.30f;
        private const float LightIntensity = 3.65f;
        private const float LampRangeCellScale = 0.85f;
        // Forward (Steam Deck) caps additional lights at 4 per object; only the nearest rooms' lights stay on.
        private const int MaxLiveLights = 4;
        // Room-entry beat (combat-feel.md#地城氛圍 節奏): fog closes in fast, then opens over the rest.
        private const float NarrowRiseSeconds = 0.15f;
        private const float NarrowSeconds = 1.1f;
        private const float NarrowFogScale = 0.40f;
        private const float NarrowVignette = 0.16f;
        private const float MinCombatFogStartM = 6f;


        // PA-24: Deep royal-indigo shadow anchor for chromatic vignette and upper-wall zenith gradient (never muddy black).
        private static readonly Color CoolShadowBase = new Color(0.05f, 0.04f, 0.12f, 1f);


        private static readonly int SkyHorizonId = Shader.PropertyToID("_CosmiSkyHorizon");
        private static readonly int SkyZenithId = Shader.PropertyToID("_CosmiSkyZenith");
        private static readonly int SunColorId = Shader.PropertyToID("_CosmiSunColor");


        private readonly List<Light> _lights = new List<Light>();
        private readonly List<Object> _owned = new List<Object>();
        private Transform[] _lightTransforms = Array.Empty<Transform>();
        private float[] _lightDistSq = Array.Empty<float>();


        private Camera _camera;
        private Light _sun;
        private Transform _player;
        private DungeonMood _mood;
        private Color _zenithFog;
        private bool _warmFlickerTint;
        private Volume _volume;
        private VolumeProfile _profile;
        private float _weight;
        private bool _inside;
        private bool _fogTouched;
        private float _baseFogStart;
        private float _baseFogEnd;
        private float _writtenFogStart = float.NaN;
        private float _writtenFogEnd = float.NaN;
        private float _liveRadiusM;
        private Vignette _vignette;
        private float _narrowAge = float.MaxValue;


        /// <summary>Current blend, 0 (surface) … 1 (fully inside).</summary>
        /// <remarks>Pre: none. Post: in [0, 1]. Side effects: none.</remarks>
        public float Weight => _weight;


        /// <summary>Lamps built, and how many of their point lights are enabled now.</summary>
        /// <remarks>Pre: none. Post: lit &lt;= MaxLiveLights and lit &lt;= lamps. Side effects: none.</remarks>
        public (int lamps, int lit) LampCounts
        {
            get
            {
                int lit = 0;
                foreach (Light l in _lights)
                {
                    lit += l.enabled ? 1 : 0;
                }


                return (_lights.Count, lit);
            }
        }


        /// <summary>Binds the camera, sun, player and mood, and creates the post-process volume.</summary>
        /// <remarks>
        /// Pre: camera, sun and player non-null; called once.
        /// Post: weight 0; volume present with weight 0; camera post-processing on.
        /// Side effects: creates a root Volume GameObject and a runtime VolumeProfile, destroyed with this component.
        /// </remarks>
        public void Configure(Camera camera, Light sun, Transform player, in DungeonMood mood)
        {
            Contract.Requires(camera != null && sun != null && player != null, "camera, sun and player required");
            Contract.Requires(_camera == null, "configure once");
            _camera = camera;
            _sun = sun;
            _player = player;
            _mood = mood;
            _zenithFog = Color.Lerp(mood.Fog, CoolShadowBase, 0.35f);
            _zenithFog.a = 1f;
            _warmFlickerTint = mood.Darken && mood.Light.r > mood.Light.b + 0.15f;


            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _vignette = _profile.Add<Vignette>(true);
            _vignette.intensity.Override(VignetteIntensity);
            _vignette.smoothness.Override(0.52f);
            // PA-07-05 + PA-24: Chromatic cool-purple/indigo vignette tinted by terrain mood (zero muddy black).
            Color vigTint = Color.Lerp(CoolShadowBase, mood.Fog, mood.Darken ? 0.55f : 0.40f);
            vigTint.a = 1f;
            _vignette.color.Override(vigTint);
            ColorAdjustments adjust = _profile.Add<ColorAdjustments>(true);
            adjust.saturation.Override(mood.Saturation);
            // PA-24: Crisp Supercell warm-vs-cool contrast without adding any extra shader pass or Volume override.
            adjust.contrast.Override(mood.Darken ? 10f : 4f);
            // Own root, not a child: entering the dungeon hides every child of the run object, and ScatterField treats
            // them as its roots.
            var volumeGo = new GameObject("DungeonVolume");
            _owned.Add(volumeGo);
            _volume = volumeGo.AddComponent<Volume>();
            _volume.isGlobal = true;
            // Above the run's base profile, so its own vignette/saturation are replaced rather than summed.
            _volume.priority = 10f;
            _volume.weight = 0f;
            _volume.sharedProfile = _profile;
            UniversalAdditionalCameraData camData = camera.GetUniversalAdditionalCameraData();
            if (camData != null)
            {
                camData.renderPostProcessing = true;
            }
        }


        /// <summary>Places one lamp with a point light in every room of <paramref name="geometry"/>.</summary>
        /// <remarks>
        /// Pre: Configured; geometry non-null; groundAltitude returns the floor altitude for a unit direction; lamp is null
        ///      (lights without a drawn lamp) or a DungeonDressing lamp mesh with one material per sub-mesh in materials;
        ///      lightHeightM &gt; 0; parent non-null. Call once per dungeon.
        /// Post: one light per room (four in the boss arena), all disabled until the player is near; no colliders.
        /// Side effects: creates GameObjects under parent (the caller owns the mesh and materials).
        /// </remarks>
        public void BuildRoomLights(RoomDungeonGeometry geometry, System.Func<float3, float> groundAltitude,
            in PlanetConfig config, Mesh lamp, Material[] materials, float lightHeightM, Transform parent)
        {
            Contract.Requires(_camera != null, "configure first");
            Contract.Requires(geometry != null && groundAltitude != null && parent != null,
                "geometry, groundAltitude and parent required");
            Contract.Requires(lamp == null || (materials != null && materials.Length == lamp.subMeshCount),
                "one material per lamp sub-mesh");
            Contract.Requires(lightHeightM > 0f, "lightHeightM must be > 0");
            RoomDungeon dungeon = geometry.Dungeon;
            float cell = dungeon.CellSizeM;
            // Clear of the wall panels (DungeonDressing.PanelFootHalfM) but off the room's middle, where fights and
            // spawns happen.
            float inset = cell * 0.5f - DungeonDressing.PanelFootHalfM - 1.8f;
            _liveRadiusM = cell * 1.6f;
            for (int r = 0; r < dungeon.Rooms.Count; r++)
            {
                float3 center = geometry.RoomCenter(r);
                PlanetFrame frame = PlanetFrame.FromUp(center);
                if (r == dungeon.BossRoom)
                {
                    float ring = geometry.ArenaRadiusM - DungeonDressing.PanelFootHalfM - 1.5f;
                    for (int k = 0; k < 4; k++)
                    {
                        float a = k * math.PI * 0.5f + math.PI * 0.25f;
                        float3 offset = (frame.East * math.cos(a) + frame.North * math.sin(a)) * ring;
                        AddLamp(math.normalize(center * geometry.Radius + offset), groundAltitude, config, lamp, materials,
                            lightHeightM, parent, cell);
                    }


                    continue;
                }


                // Alternate corners by room index so neighbouring rooms do not line their lights up along one axis.
                float sx = (r & 1) == 0 ? 1f : -1f;
                float sy = (r & 2) == 0 ? 1f : -1f;
                float3 corner = (frame.East * sx + frame.North * sy) * inset;
                AddLamp(math.normalize(center * geometry.Radius + corner), groundAltitude, config, lamp, materials,
                    lightHeightM, parent, cell);
            }


            int count = _lights.Count;
            _lightDistSq = new float[count];
            _lightTransforms = new Transform[count];
            for (int i = 0; i < count; i++)
            {
                _lightTransforms[i] = _lights[i].transform;
            }
        }


        /// <summary>Starts fading toward the dungeon look (true) or back to the surface look (false).</summary>
        /// <remarks>Pre: Configured. Post: target set; the blend moves over FadeSeconds. Side effects: none until LateUpdate.</remarks>
        public void SetInside(bool inside)
        {
            _inside = inside;
        }


        /// <summary>Plays the room-entry beat: view briefly narrows (shorter fog, stronger vignette), then reopens.</summary>
        /// <remarks>
        /// Pre: Configured. Post: the beat restarts; it is scaled by the inside blend, so it shows nothing on the surface.
        /// Side effects: none until LateUpdate.
        /// </remarks>
        public void NarrowView()
        {
            _narrowAge = 0f;
        }


        private float NarrowAmount()
        {
            if (_narrowAge >= NarrowSeconds)
            {
                return 0f;
            }


            if (_narrowAge < NarrowRiseSeconds)
            {
                return _narrowAge / NarrowRiseSeconds;
            }


            return 1f - math.smoothstep(NarrowRiseSeconds, NarrowSeconds, _narrowAge);
        }


        private void AddLamp(float3 dir, System.Func<float3, float> groundAltitude, in PlanetConfig config, Mesh lamp,
            Material[] materials, float lightHeightM, Transform parent, float cell)
        {
            float3 at = config.ToWorld(dir, groundAltitude(dir));
            var go = new GameObject("DungeonLamp");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation((Vector3)at, Quaternion.LookRotation((Vector3)PlanetFrame.FromUp(dir).North,
                (Vector3)dir));
            if (lamp != null)
            {
                go.AddComponent<MeshFilter>().sharedMesh = lamp;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = materials;
                // PA-24: Keep emitter lamp meshes free of shadow/probe/motion-vector overhead (aligned with PA-07).
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.lightProbeUsage = LightProbeUsage.Off;
                mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                mr.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            }


            var lightGo = new GameObject("Light");
            lightGo.transform.SetParent(go.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, lightHeightM, 0f);
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = _mood.Light;
            light.range = cell * LampRangeCellScale;
            light.intensity = LightIntensity;
            light.shadows = LightShadows.None;
            light.enabled = false;
            _lights.Add(light);
        }


        private void LateUpdate()
        {
            if (_camera == null)
            {
                return;
            }


            float step = Time.unscaledDeltaTime / FadeSeconds;
            _weight = math.saturate(_weight + (_inside ? step : -step));
            _volume.weight = _weight;
            if (_narrowAge < NarrowSeconds)
            {
                _narrowAge += Time.unscaledDeltaTime;
            }


            float narrow = NarrowAmount();
            _vignette.intensity.Override(VignetteIntensity + NarrowVignette * narrow);
            UpdateLights();
            if (_weight <= 0f)
            {
                RestoreFog();
                return;
            }


            float w = _weight;
            RenderSettings.fogColor = Color.Lerp(RenderSettings.fogColor, _mood.Fog, w);
            ApplyFog(w, narrow);
            if (!_mood.Darken)
            {
                return;
            }


            RenderSettings.ambientLight = Color.Lerp(RenderSettings.ambientLight, _mood.Ambient, w);
            _camera.backgroundColor = Color.Lerp(_camera.backgroundColor, _mood.Fog, w);
            // At night the surface key light is the moon (AtmosphereDriver.SetSkyBody), not the sun.
            Light key = RenderSettings.sun != null && RenderSettings.sun.enabled ? RenderSettings.sun : _sun;
            key.intensity *= math.lerp(1f, SunScale, w);
            Shader.SetGlobalColor(SkyHorizonId, Color.Lerp(Shader.GetGlobalColor(SkyHorizonId), _mood.Fog, w));
            Shader.SetGlobalColor(SkyZenithId, Color.Lerp(Shader.GetGlobalColor(SkyZenithId), _zenithFog, w));
            Shader.SetGlobalColor(SunColorId, Shader.GetGlobalColor(SunColorId) * math.lerp(1f, SunScale, w));
        }


        // Weather (AtmosphereDriver.SetVisibilityRadius) may rewrite the fog distances while inside; a value that is not
        // the one written here last is a new surface base, so the fade always returns to what the surface wants now.
        private void ApplyFog(float w, float narrow)
        {
            if (!_fogTouched || RenderSettings.fogStartDistance != _writtenFogStart
                || RenderSettings.fogEndDistance != _writtenFogEnd)
            {
                _baseFogStart = RenderSettings.fogStartDistance;
                _baseFogEnd = RenderSettings.fogEndDistance;
                _fogTouched = true;
            }


            _writtenFogStart = math.lerp(_baseFogStart, _mood.FogStartM, w);
            _writtenFogEnd = math.lerp(_baseFogEnd, _mood.FogEndM, w) * (1f - NarrowFogScale * narrow * w);
            // PA-24: Preserve crisp 6–12 m combat zone readability even during room-entry narrow beats.
            float maxStart = math.min(_writtenFogEnd * 0.85f, math.max(MinCombatFogStartM, _writtenFogEnd * 0.5f));
            _writtenFogStart = math.min(_writtenFogStart, maxStart);
            RenderSettings.fogStartDistance = _writtenFogStart;
            RenderSettings.fogEndDistance = _writtenFogEnd;
        }


        private void RestoreFog()
        {
            if (!_fogTouched)
            {
                return;
            }


            if (RenderSettings.fogStartDistance == _writtenFogStart && RenderSettings.fogEndDistance == _writtenFogEnd)
            {
                RenderSettings.fogStartDistance = _baseFogStart;
                RenderSettings.fogEndDistance = _baseFogEnd;
            }


            _fogTouched = false;
        }


        internal bool PowerOff { get; set; }

        // Keeps at most MaxLiveLights on: the nearest ones within reach of the player. Selection over ≤ 20 lights,
        // allocation-free.
        private void UpdateLights()
        {
            int n = _lights.Count;
            if (n == 0)
            {
                return;
            }


            Vector3 p = _player.position;
            float reachSq = _liveRadiusM * _liveRadiusM;
            float time = Time.time;
            for (int i = 0; i < n; i++)
            {
                _lightDistSq[i] = _weight > 0f ? (_lightTransforms[i].position - p).sqrMagnitude : float.MaxValue;
            }


            for (int i = 0; i < n; i++)
            {
                float d = _lightDistSq[i];
                int closer = 0;
                for (int j = 0; j < n && closer < MaxLiveLights; j++)
                {
                    if (_lightDistSq[j] < d || (_lightDistSq[j] == d && j < i))
                    {
                        closer++;
                    }
                }


                bool on = !PowerOff && d <= reachSq && closer < MaxLiveLights;
                if (_lights[i].enabled != on)
                {
                    _lights[i].enabled = on;
                }


                if (on)
                {
                    // PA-07-05 + PA-24: Dual-harmonic deterministic cultural breathing (torch/ember crackle vs
                    // serene golden dust or icy crystal pulse) with subtle warm colour-temperature shift on fire lights.
                    float phase = time * _mood.PulseSpeed + i * 1.73f;
                    float wave = 0.65f * math.sin(phase) + 0.35f * math.sin(phase * 2.13f + 0.7f);
                    float pulse = _mood.Darken ? (1f - _mood.PulseAmplitude + _mood.PulseAmplitude * (0.5f + 0.5f * wave)) : 1f;
                    _lights[i].intensity = LightIntensity * _weight * pulse;
                    if (_warmFlickerTint)
                    {
                        float warmth = 0.05f * wave;
                        Color baseLight = _mood.Light;
                        _lights[i].color = new Color(
                            math.saturate(baseLight.r + warmth * 0.4f),
                            math.saturate(baseLight.g + warmth),
                            math.saturate(baseLight.b - warmth * 0.6f),
                            1f);
                    }
                }
            }
        }


        private void OnDestroy()
        {
            RestoreFog();
            foreach (Object o in _owned)
            {
                if (o != null)
                {
                    Destroy(o);
                }
            }


            if (_profile != null)
            {
                Destroy(_profile);
            }
        }
    }
}