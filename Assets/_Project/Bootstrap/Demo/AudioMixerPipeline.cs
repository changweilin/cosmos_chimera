using System;
using Cosmimera.Core.Audio;
using Cosmimera.Core.Contracts;
using Cosmimera.Lobby;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Audio;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Runtime six-bus AudioMixer pipeline, deterministic state ducking, underwater/pause low-pass modulation,
    /// weather ambient bed crossfader, and pooled spherical 3D SFX emitter (P7-03).
    /// Works both with an authored Unity <see cref="AudioMixer"/> asset and in standalone fallback mode.
    /// </summary>
    /// <remarks>
    /// Pre: <see cref="Initialize"/> called once on the main thread before playback.
    /// Post: manages pooled AudioSources with zero Update-frame allocations; cleans up active singleton on destroy.
    /// Side effects: creates child GameObjects with AudioSource and optional AudioLowPassFilter components.
    /// </remarks>
    public sealed class AudioMixerPipeline : MonoBehaviour
    {
        private const int SpatialPoolSize = 16;
        private const float DefaultLowPassHz = 22000f;

        /// <summary>Active singleton pipeline instance.</summary>
        /// <remarks>Pre: none. Post: valid instance or null. Side effects: none.</remarks>
        public static AudioMixerPipeline Instance { get; private set; }

        [SerializeField] private AudioMixer _mixer;

        private SfxTable _sfxTable;
        private BgmPlayer _bgmPlayer;
        private Transform _listenerTransform;
        private float _planetRadiusM = 640f;

        // Optional Unity AudioMixerGroup bindings resolved when an AudioMixer asset is assigned.
        private AudioMixerGroup _bgmGroup;
        private AudioMixerGroup _sfxGroup;
        private AudioMixerGroup _ambientGroup;
        private AudioMixerGroup _uiGroup;
        private AudioMixerGroup _voiceGroup;

        // User volume multipliers in [0, 1] per bus (indexed by AudioBus 0..5).
        private readonly float[] _userBusScales = { 1f, 1f, 1f, 1f, 1f, 1f };

        // Current and target ducking linear multipliers per bus (indexed by AudioBus 0..5).
        private readonly float[] _currentDucking = { 1f, 1f, 1f, 1f, 1f, 1f };
        private readonly float[] _targetDucking = { 1f, 1f, 1f, 1f, 1f, 1f };

        private float _currentLowPassHz = DefaultLowPassHz;
        private float _targetLowPassHz = DefaultLowPassHz;
        private float _transitionRateHz = 4f;
        private AudioGameState _activeState = AudioGameState.Exploration;
        private bool _isUnderwaterOverride;
        private AudioRoutingDecision _lastDecision;
        private bool _hasDecision;

        // Pooled spatial SFX emitters (zero per-shot allocation).
        private AudioSource[] _spatialPool;
        private AudioLowPassFilter[] _spatialFilters;
        private int _nextPoolIndex;

        // Dedicated 2D UI / Voice one-shot sources.
        private AudioSource _uiSource;
        private AudioSource _voiceSource;

        // Weather / underwater ambient loop crossfader.
        private AudioSource _ambientA;
        private AudioSource _ambientB;
        private AudioLowPassFilter _ambientFilterA;
        private AudioLowPassFilter _ambientFilterB;
        private bool _ambientUsingA = true;
        private string _currentAmbientId;
        private float _ambientFadeProgress = 1f;
        private float _ambientFadeDuration = 1.2f;
        private float _ambientBaseVolume = 0.25f;

        // Optional low-pass filter attached to BgmPlayer's GameObject for underwater/pause muffling.
        private AudioLowPassFilter _bgmLowPass;

        /// <summary>Current gameplay audio routing state.</summary>
        /// <remarks>Pre: none. Post: defined AudioGameState. Side effects: none.</remarks>
        public AudioGameState ActiveState => _activeState;

        /// <summary>True when underwater low-pass override is active.</summary>
        /// <remarks>Pre: none. Post: boolean flag. Side effects: none.</remarks>
        public bool IsUnderwaterOverride => _isUnderwaterOverride;

        /// <summary>Current target low-pass cutoff frequency in Hz.</summary>
        /// <remarks>Pre: none. Post: in [200, 22050]. Side effects: none.</remarks>
        public float TargetLowPassCutoffHz => _targetLowPassHz;

        /// <summary>Current smoothed low-pass cutoff frequency in Hz.</summary>
        /// <remarks>Pre: none. Post: in [200, 22050]. Side effects: none.</remarks>
        public float CurrentLowPassCutoffHz => _currentLowPassHz;

        /// <summary>Last routing decision evaluated by <see cref="ApplyRoutingState"/>.</summary>
        /// <remarks>Pre: none. Post: valid decision if evaluated at least once. Side effects: none.</remarks>
        public AudioRoutingDecision LastDecision => _lastDecision;

        /// <summary>Loaded runtime audio manifest metadata, or null if not supplied (P7-03 / SM-24).</summary>
        /// <remarks>Pre: none. Post: AudioManifestRuntime or null. Side effects: none.</remarks>
        public AudioManifestRuntime LoadedManifest { get; private set; }

        /// <summary>Resolved SFX table bound to this pipeline.</summary>
        /// <remarks>Pre: none. Post: SfxTable or null. Side effects: none.</remarks>
        public SfxTable SfxTable => _sfxTable;

        /// <summary>Total spatial SFX shots played since initialization (diagnostic/test counter).</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int SpatialPlayCount { get; private set; }

        /// <summary>Last spatial sample computed by <see cref="PlaySpatialSfx"/> (diagnostic/test inspection).</summary>
        /// <remarks>Pre: none. Post: last evaluated SphericalSpatialSample. Side effects: none.</remarks>
        public SphericalSpatialSample LastSpatialSample { get; private set; }

        /// <summary>Resolved AudioMixerGroup for a given bus, or null if no AudioMixer asset is assigned.</summary>
        /// <remarks>Pre: none. Post: AudioMixerGroup or null. Side effects: none.</remarks>
        public AudioMixerGroup GetMixerGroup(AudioBus bus)
        {
            return bus switch
            {
                AudioBus.Bgm => _bgmGroup,
                AudioBus.Sfx => _sfxGroup,
                AudioBus.Ambient => _ambientGroup,
                AudioBus.Ui => _uiGroup,
                AudioBus.Voice => _voiceGroup,
                _ => null,
            };
        }

        /// <summary>Initializes the six-bus pipeline, spatial pool, ambient crossfader, and optional Unity AudioMixer bindings.</summary>
        /// <remarks>
        /// Pre: called on main thread.
        /// Post: pool of 16 spatial AudioSources, UI/Voice sources, and Ambient loop sources are ready.
        /// Side effects: creates child GameObjects and sets <see cref="Instance"/>.
        /// </remarks>
        public void Initialize(SfxTable sfxTable, BgmPlayer bgmPlayer = null, AudioMixer mixer = null, AudioManifestRuntime manifest = null)
        {
            _sfxTable = sfxTable;
            _bgmPlayer = bgmPlayer;
            LoadedManifest = manifest;
            if (mixer != null)
            {
                _mixer = mixer;
            }

            ResolveMixerGroups();
            EnsureSources();
            AttachBgmRouting();

            // Initialize to Exploration ducking baseline immediately without fade lag.
            ApplyRoutingState(new AudioRoutingContext(AudioGameState.Exploration, AudioRoutingRules.DefaultExplorationTrackId), immediate: true);
            Instance = this;
        }

        /// <summary>Updates the active spherical listener transform and planet radius used for 3D attenuation.</summary>
        /// <remarks>
        /// Pre: <paramref name="planetRadiusM"/> &gt; 0.
        /// Post: subsequent spatial SFX calls evaluate great-circle distance and tangent-plane pan against this listener.
        /// Side effects: mutates listener tracking references.
        /// </remarks>
        public void SetSpatialContext(Transform listener, float planetRadiusM)
        {
            Contract.Requires(planetRadiusM > 0f && !float.IsNaN(planetRadiusM), "planetRadiusM must be positive");
            _listenerTransform = listener;
            _planetRadiusM = planetRadiusM;
        }

        /// <summary>Applies user volume settings from <see cref="UserSettings"/> to all buses.</summary>
        /// <remarks>
        /// Pre: <paramref name="settings"/> non-null.
        /// Post: bus scales updated and pushed to Unity AudioMixer (if assigned) and managed sources.
        /// Side effects: mutates bus scale state and mixer exposed parameters.
        /// </remarks>
        public void ApplyUserSettings(UserSettings settings)
        {
            Contract.Requires(settings != null, "settings must not be null");

            _userBusScales[(int)AudioBus.Master] = Mathf.Clamp01(settings.MasterVolume);
            _userBusScales[(int)AudioBus.Bgm] = Mathf.Clamp01(settings.BgmVolume);
            _userBusScales[(int)AudioBus.Sfx] = Mathf.Clamp01(settings.SfxVolume);
            _userBusScales[(int)AudioBus.Ambient] = Mathf.Clamp01(settings.AmbientVolume);
            _userBusScales[(int)AudioBus.Ui] = Mathf.Clamp01(settings.SfxVolume);
            _userBusScales[(int)AudioBus.Voice] = Mathf.Clamp01(settings.MasterVolume);

            PushMixerParameters();
        }

        /// <summary>Returns the current effective linear gain in [0, 1] for <paramref name="bus"/> (user scale × ducking).</summary>
        /// <remarks>Pre: bus is a defined AudioBus. Post: returns value in [0, 1]. Side effects: none.</remarks>
        public float GetEffectiveBusGain(AudioBus bus)
        {
            int idx = (int)bus;
            if (idx < 0 || idx >= _userBusScales.Length)
            {
                return 1f;
            }

            return Mathf.Clamp01(_userBusScales[idx] * _currentDucking[idx]);
        }

        /// <summary>Returns the target ducking linear gain in [0, 1] for <paramref name="bus"/>.</summary>
        /// <remarks>Pre: bus is a defined AudioBus. Post: returns value in [0, 1]. Side effects: none.</remarks>
        public float GetTargetDuckingGain(AudioBus bus)
        {
            int idx = (int)bus;
            if (idx < 0 || idx >= _targetDucking.Length)
            {
                return 1f;
            }

            return _targetDucking[idx];
        }

        /// <summary>
        /// Evaluates <see cref="AudioRoutingRules"/> for <paramref name="context"/> and updates all six bus ducking targets,
        /// underwater/pause low-pass cutoff, and optional <see cref="BgmPlayer"/> routing.
        /// </summary>
        /// <remarks>
        /// Pre: <paramref name="context"/> has valid enum fields.
        /// Post: bus ducking targets and cutoff frequency match the deterministic <see cref="AudioRoutingDecision"/>.
        /// Side effects: updates ducking targets, optional BgmPlayer, and AudioMixer parameters.
        /// </remarks>
        public AudioRoutingDecision ApplyRoutingState(AudioRoutingContext context, bool immediate = false, bool driveBgm = false)
        {
            AudioRoutingDecision decision = AudioRoutingRules.Evaluate(context);
            _activeState = decision.EffectiveState;
            _isUnderwaterOverride = context.IsUnderwaterOverride;
            _lastDecision = decision;
            _hasDecision = true;

            BusDuckingProfile d = decision.Ducking;
            _targetDucking[(int)AudioBus.Master] = MillibelsToLinear(d.MasterMb);
            _targetDucking[(int)AudioBus.Bgm] = MillibelsToLinear(d.BgmMb);
            _targetDucking[(int)AudioBus.Sfx] = MillibelsToLinear(d.SfxMb);
            _targetDucking[(int)AudioBus.Ambient] = MillibelsToLinear(d.AmbientMb);
            _targetDucking[(int)AudioBus.Ui] = MillibelsToLinear(d.UiMb);
            _targetDucking[(int)AudioBus.Voice] = MillibelsToLinear(d.VoiceMb);

            _targetLowPassHz = d.LowPassCutoffHz;
            float fadeSec = Mathf.Max(0.05f, d.CrossfadeMs / 1000f);
            _transitionRateHz = 1f / fadeSec;

            if (immediate)
            {
                for (int i = 0; i < _currentDucking.Length; i++)
                {
                    _currentDucking[i] = _targetDucking[i];
                }
                _currentLowPassHz = _targetLowPassHz;
                PushMixerParameters();
                ApplyLowPassToManagedSources();
            }

            if (driveBgm && _bgmPlayer != null)
            {
                _bgmPlayer.ApplyRouting(context);
            }

            return decision;
        }

        /// <summary>Plays a 3D sound effect using spherical great-circle attenuation and tangent-plane stereo panning.</summary>
        /// <remarks>
        /// Pre: initialized.
        /// Post: if clip is found and audible, plays on the next pooled AudioSource and increments <see cref="SpatialPlayCount"/>.
        /// Side effects: mutates a pooled AudioSource and starts playback.
        /// </remarks>
        public bool PlaySpatialSfx(
            string clipId,
            float3 worldPos,
            float volume = 1f,
            SphericalAudioConfig? config = null,
            float pitchJitter = 0.04f,
            AudioClip fallbackClip = null)
        {
            AudioClip clip = (_sfxTable != null && !string.IsNullOrEmpty(clipId))
                ? _sfxTable.Find(clipId)
                : null;
            if (clip == null)
            {
                clip = fallbackClip;
            }
            if (clip == null)
            {
                return false;
            }

            return PlaySpatialClip(clip, worldPos, volume, config ?? SphericalAudioConfig.DefaultSfx, pitchJitter);
        }

        /// <summary>Plays an element-specific windup or impact SFX at <paramref name="worldPos"/> with spherical 3D attenuation.</summary>
        /// <remarks>
        /// Pre: initialized; phase is <c>"windup"</c> or <c>"impact"</c>.
        /// Post: plays <c>sfx_el_&lt;element&gt;_&lt;phase&gt;</c> if present in <see cref="SfxTable"/>.
        /// Side effects: plays on a pooled AudioSource.
        /// </remarks>
        public bool PlayElementSfx(
            AudioElement element,
            string phase,
            float3 worldPos,
            float volume = 0.85f,
            AudioClip fallbackClip = null)
        {
            string id = SfxTable.ElementClipId(element, phase);
            return PlaySpatialSfx(id, worldPos, volume, SphericalAudioConfig.DefaultSfx, 0.04f, fallbackClip);
        }

        /// <summary>Plays a 3D AudioClip directly through the spherical spatial pool.</summary>
        /// <remarks>
        /// Pre: <paramref name="clip"/> non-null.
        /// Post: computes <see cref="LastSpatialSample"/>; skips playback if inaudible; otherwise plays on a pooled source.
        /// Side effects: mutates pooled AudioSource state and starts audio playback.
        /// </remarks>
        public bool PlaySpatialClip(
            AudioClip clip,
            float3 worldPos,
            float volume,
            in SphericalAudioConfig config,
            float pitchJitter = 0.04f)
        {
            if (clip == null || _spatialPool == null || _spatialPool.Length == 0)
            {
                return false;
            }

            float busGain = GetEffectiveBusGain(AudioBus.Sfx);
            if (busGain <= 0.001f || volume <= 0.001f)
            {
                return false;
            }

            SphericalSpatialSample sample;
            if (_listenerTransform != null)
            {
                Vector3 lp = _listenerTransform.position;
                Vector3 lf = _listenerTransform.forward;
                sample = SphericalAudioAttenuation.Evaluate(
                    lp.x, lp.y, lp.z,
                    lf.x, lf.y, lf.z,
                    worldPos.x, worldPos.y, worldPos.z,
                    _planetRadiusM,
                    in config);
            }
            else
            {
                sample = new SphericalSpatialSample(1f, 0f, AudioRoutingRules.OpenLowPassCutoffHz, 0f, 0f);
            }

            LastSpatialSample = sample;
            if (!sample.IsAudible)
            {
                return false;
            }

            int idx = _nextPoolIndex;
            _nextPoolIndex = (_nextPoolIndex + 1) % _spatialPool.Length;

            AudioSource src = _spatialPool[idx];
            if (src == null)
            {
                return false;
            }

            src.Stop();
            src.clip = clip;
            src.spatialBlend = 0f;
            src.panStereo = sample.PanStereo;
            src.volume = Mathf.Clamp01(volume * busGain * sample.Gain);
            src.pitch = pitchJitter > 0f ? 1f + UnityEngine.Random.Range(-pitchJitter, pitchJitter) : 1f;

            AudioLowPassFilter lpf = _spatialFilters[idx];
            if (lpf != null)
            {
                float effectiveCutoff = Mathf.Min(_currentLowPassHz, sample.LowPassCutoffHz);
                bool needFilter = effectiveCutoff < DefaultLowPassHz - 100f;
                lpf.enabled = needFilter;
                if (needFilter)
                {
                    lpf.cutoffFrequency = effectiveCutoff;
                }
            }

            src.Play();
            SpatialPlayCount++;
            return true;
        }

        /// <summary>Plays a 2D UI feedback SFX on the UI bus (never ducked by pause or dialogue).</summary>
        /// <remarks>Pre: initialized. Post: plays clip if found and UI bus gain &gt; 0. Side effects: triggers one-shot UI sound.</remarks>
        public bool PlayUiSfx(string clipId, float volume = 0.7f)
        {
            if (_uiSource == null || _sfxTable == null || string.IsNullOrEmpty(clipId))
            {
                return false;
            }

            AudioClip clip = _sfxTable.Find(clipId);
            if (clip == null)
            {
                return false;
            }

            float gain = GetEffectiveBusGain(AudioBus.Ui);
            if (gain <= 0.001f)
            {
                return false;
            }

            _uiSource.PlayOneShot(clip, Mathf.Clamp01(volume * gain));
            return true;
        }

        /// <summary>Crossfades the weather or underwater ambient loop bed on the Ambient bus.</summary>
        /// <remarks>
        /// Pre: initialized.
        /// Post: transitions smoothly to <paramref name="ambientClipId"/>, or fades out if null/empty.
        /// Side effects: updates ambient AudioSource clips and playback state.
        /// </remarks>
        public void SetWeatherAmbient(string ambientClipId, float baseVolume = 0.25f, float fadeDurationSec = 1.2f)
        {
            _ambientBaseVolume = Mathf.Clamp01(baseVolume);
            if (string.Equals(_currentAmbientId, ambientClipId, StringComparison.Ordinal))
            {
                return;
            }

            _currentAmbientId = ambientClipId;
            _ambientFadeDuration = Mathf.Max(0.1f, fadeDurationSec);
            _ambientFadeProgress = 0f;

            AudioClip nextClip = (!string.IsNullOrEmpty(ambientClipId) && _sfxTable != null)
                ? _sfxTable.Find(ambientClipId)
                : null;

            AudioSource incoming = _ambientUsingA ? _ambientB : _ambientA;
            if (incoming != null)
            {
                if (nextClip != null)
                {
                    incoming.clip = nextClip;
                    incoming.volume = 0f;
                    incoming.Play();
                }
                else
                {
                    incoming.Stop();
                    incoming.clip = null;
                }
            }

            _ambientUsingA = !_ambientUsingA;
        }

        /// <summary>Converts integer millibels ([-8000, 0]) to linear amplitude in [0, 1].</summary>
        /// <remarks>Pre: none. Post: returns 0 at &lt;= -8000 mB, 1 at &gt;= 0 mB. Side effects: none.</remarks>
        public static float MillibelsToLinear(int millibels)
        {
            if (millibels <= AudioRoutingRules.MinBusMillibels)
            {
                return 0f;
            }

            if (millibels >= AudioRoutingRules.MaxBusMillibels)
            {
                return 1f;
            }

            return Mathf.Clamp01(Mathf.Pow(10f, millibels / 2000f));
        }

        /// <summary>Converts linear gain in [0, 1] to decibels in [-80, 0] for Unity AudioMixer parameters.</summary>
        /// <remarks>Pre: none. Post: returns finite dB in [-80, 0]. Side effects: none.</remarks>
        public static float LinearToDecibels(float linear)
        {
            if (linear <= 0.0001f)
            {
                return -80f;
            }

            return Mathf.Clamp(20f * Mathf.Log10(linear), -80f, 0f);
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f)
            {
                return;
            }

            bool dirty = false;
            float step = dt * _transitionRateHz;
            for (int i = 0; i < _currentDucking.Length; i++)
            {
                if (!Mathf.Approximately(_currentDucking[i], _targetDucking[i]))
                {
                    _currentDucking[i] = Mathf.MoveTowards(_currentDucking[i], _targetDucking[i], step);
                    dirty = true;
                }
            }

            if (!Mathf.Approximately(_currentLowPassHz, _targetLowPassHz))
            {
                float hzStep = Mathf.Max(1000f, Mathf.Abs(_targetLowPassHz - _currentLowPassHz)) * step;
                _currentLowPassHz = Mathf.MoveTowards(_currentLowPassHz, _targetLowPassHz, hzStep);
                ApplyLowPassToManagedSources();
                dirty = true;
            }

            if (dirty)
            {
                PushMixerParameters();
            }

            UpdateAmbientCrossfade(dt);
        }

        private void UpdateAmbientCrossfade(float dt)
        {
            float ambientGain = GetEffectiveBusGain(AudioBus.Ambient) * _ambientBaseVolume;
            if (_ambientFadeProgress < 1f)
            {
                _ambientFadeProgress = Mathf.Clamp01(_ambientFadeProgress + dt / _ambientFadeDuration);
            }

            AudioSource outgoing = _ambientUsingA ? _ambientB : _ambientA;
            AudioSource incoming = _ambientUsingA ? _ambientA : _ambientB;

            if (outgoing != null && outgoing.isPlaying)
            {
                outgoing.volume = Mathf.Lerp(ambientGain, 0f, _ambientFadeProgress);
                if (_ambientFadeProgress >= 1f)
                {
                    outgoing.Stop();
                }
            }

            if (incoming != null && incoming.isPlaying)
            {
                incoming.volume = Mathf.Lerp(0f, ambientGain, _ambientFadeProgress);
            }
        }

        private void ResolveMixerGroups()
        {
            if (_mixer == null)
            {
                return;
            }

            _bgmGroup = FindGroup("BGM");
            _sfxGroup = FindGroup("SFX");
            _ambientGroup = FindGroup("Ambient");
            _uiGroup = FindGroup("UI");
            _voiceGroup = FindGroup("Voice");
        }

        private AudioMixerGroup FindGroup(string groupName)
        {
            AudioMixerGroup[] matches = _mixer.FindMatchingGroups(groupName);
            return matches != null && matches.Length > 0 ? matches[0] : null;
        }

        private void EnsureSources()
        {
            if (_spatialPool == null)
            {
                _spatialPool = new AudioSource[SpatialPoolSize];
                _spatialFilters = new AudioLowPassFilter[SpatialPoolSize];
                for (int i = 0; i < SpatialPoolSize; i++)
                {
                    var go = new GameObject("SpatialSfx_" + i);
                    go.transform.SetParent(transform, false);
                    AudioSource src = go.AddComponent<AudioSource>();
                    src.playOnAwake = false;
                    src.loop = false;
                    src.spatialBlend = 0f;
                    if (_sfxGroup != null)
                    {
                        src.outputAudioMixerGroup = _sfxGroup;
                    }

                    AudioLowPassFilter lpf = go.AddComponent<AudioLowPassFilter>();
                    lpf.cutoffFrequency = DefaultLowPassHz;
                    lpf.enabled = false;

                    _spatialPool[i] = src;
                    _spatialFilters[i] = lpf;
                }
            }

            if (_uiSource == null)
            {
                var uiGo = new GameObject("UiSfxSource");
                uiGo.transform.SetParent(transform, false);
                _uiSource = uiGo.AddComponent<AudioSource>();
                _uiSource.playOnAwake = false;
                _uiSource.spatialBlend = 0f;
                if (_uiGroup != null)
                {
                    _uiSource.outputAudioMixerGroup = _uiGroup;
                }
            }

            if (_voiceSource == null)
            {
                var voiceGo = new GameObject("VoiceSfxSource");
                voiceGo.transform.SetParent(transform, false);
                _voiceSource = voiceGo.AddComponent<AudioSource>();
                _voiceSource.playOnAwake = false;
                _voiceSource.spatialBlend = 0f;
                if (_voiceGroup != null)
                {
                    _voiceSource.outputAudioMixerGroup = _voiceGroup;
                }
            }

            if (_ambientA == null)
            {
                CreateAmbientChannel("WeatherAmbientA", out _ambientA, out _ambientFilterA);
                CreateAmbientChannel("WeatherAmbientB", out _ambientB, out _ambientFilterB);
            }
        }

        private void CreateAmbientChannel(string childName, out AudioSource source, out AudioLowPassFilter filter)
        {
            var go = new GameObject(childName);
            go.transform.SetParent(transform, false);
            source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f;
            source.volume = 0f;
            if (_ambientGroup != null)
            {
                source.outputAudioMixerGroup = _ambientGroup;
            }

            filter = go.AddComponent<AudioLowPassFilter>();
            filter.cutoffFrequency = DefaultLowPassHz;
            filter.enabled = false;
        }

        private void AttachBgmRouting()
        {
            if (_bgmPlayer == null)
            {
                return;
            }

            if (_bgmGroup != null)
            {
                _bgmPlayer.SetOutputMixerGroup(_bgmGroup);
            }

            _bgmLowPass = _bgmPlayer.GetComponent<AudioLowPassFilter>();
            if (_bgmLowPass == null)
            {
                _bgmLowPass = _bgmPlayer.gameObject.AddComponent<AudioLowPassFilter>();
            }
            _bgmLowPass.cutoffFrequency = DefaultLowPassHz;
            _bgmLowPass.enabled = false;
        }

        private void ApplyLowPassToManagedSources()
        {
            bool muffled = _currentLowPassHz < DefaultLowPassHz - 100f;
            if (_bgmLowPass != null)
            {
                _bgmLowPass.enabled = muffled;
                if (muffled)
                {
                    _bgmLowPass.cutoffFrequency = _currentLowPassHz;
                }
            }

            if (_ambientFilterA != null)
            {
                _ambientFilterA.enabled = muffled;
                if (muffled) _ambientFilterA.cutoffFrequency = _currentLowPassHz;
            }

            if (_ambientFilterB != null)
            {
                _ambientFilterB.enabled = muffled;
                if (muffled) _ambientFilterB.cutoffFrequency = _currentLowPassHz;
            }
        }

        private void PushMixerParameters()
        {
            if (_mixer == null)
            {
                return;
            }

            _mixer.SetFloat("MasterVol", LinearToDecibels(GetEffectiveBusGain(AudioBus.Master)));
            _mixer.SetFloat("BgmVol", LinearToDecibels(GetEffectiveBusGain(AudioBus.Bgm)));
            _mixer.SetFloat("SfxVol", LinearToDecibels(GetEffectiveBusGain(AudioBus.Sfx)));
            _mixer.SetFloat("AmbientVol", LinearToDecibels(GetEffectiveBusGain(AudioBus.Ambient)));
            _mixer.SetFloat("UiVol", LinearToDecibels(GetEffectiveBusGain(AudioBus.Ui)));
            _mixer.SetFloat("VoiceVol", LinearToDecibels(GetEffectiveBusGain(AudioBus.Voice)));
            _mixer.SetFloat("WorldLowPassHz", _currentLowPassHz);
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }
    }
}
