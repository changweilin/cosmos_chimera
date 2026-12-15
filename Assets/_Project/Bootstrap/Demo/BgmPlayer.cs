using Cosmimera.Core.Audio;
using UnityEngine;
using UnityEngine.Audio;

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Plays background music with seamless looping and cross-fading between tracks.
    /// REQ: docs/roadmap/phase-7.md#P7-03.
    /// </summary>
    /// <remarks>
    /// Pre: initialized with an optional BgmTable. Post: controls audio playback without interrupting gameplay.
    /// Side effects: manages two AudioSource components for cross-fading.
    /// </remarks>
    public sealed class BgmPlayer : MonoBehaviour
    {
        private AudioSource _sourceA;
        private AudioSource _sourceB;
        private bool _usingA = true;
        private BgmTable _table;
        private string _currentTrackId;
        private float _fadeDuration = 1.5f;
        private float _fadeTimer;
        private bool _isFading;
        private float _masterVolume = 0.6f;
        private float _volumeScale = 1f;
        private float _duckingScale = 1f;
        private bool _tense;
        private float _tensionPitch = 1f;

        /// <summary>Active singleton player instance.</summary>
        /// <remarks>Pre: none. Post: valid instance or null. Side effects: none.</remarks>
        public static BgmPlayer Instance { get; private set; }

        /// <summary>Currently playing track id.</summary>
        /// <remarks>Pre: none. Post: track id or null. Side effects: none.</remarks>
        public string CurrentTrackId => _currentTrackId;

        /// <summary>Initializes audio sources and data table.</summary>
        /// <remarks>Pre: none. Post: AudioSources attached and configured. Side effects: adds components.</remarks>
        public void Initialize(BgmTable table, float volume = 0.6f)
        {
            _table = table;
            _masterVolume = Mathf.Clamp01(volume);
            if (_sourceA == null)
            {
                _sourceA = gameObject.AddComponent<AudioSource>();
                _sourceA.loop = true;
                _sourceA.playOnAwake = false;
            }
            if (_sourceB == null)
            {
                _sourceB = gameObject.AddComponent<AudioSource>();
                _sourceB.loop = true;
                _sourceB.playOnAwake = false;
            }
            Instance = this;
        }

        /// <summary>Transitions playback to <paramref name="trackId"/> with cross-fading.</summary>
        /// <remarks>Pre: none. Post: new track playing or stopped if not found. Side effects: changes audio output.</remarks>
        public void Play(string trackId, float fadeDuration = 1.5f)
        {
            if (string.IsNullOrEmpty(trackId) || trackId == _currentTrackId)
            {
                return;
            }

            AudioClip nextClip = _table != null ? _table.Find(trackId) : null;
            if (nextClip == null)
            {
                Stop(fadeDuration);
                _currentTrackId = trackId;
                return;
            }

            _currentTrackId = trackId;
            _fadeDuration = Mathf.Max(0.1f, fadeDuration);
            _fadeTimer = 0f;
            _isFading = true;

            AudioSource incoming = _usingA ? _sourceB : _sourceA;
            if (incoming != null)
            {
                incoming.clip = nextClip;
                incoming.volume = 0f;
                incoming.Play();
            }
            _usingA = !_usingA;
        }

        /// <summary>Fades out active music.</summary>
        /// <remarks>Pre: none. Post: audio fading to 0. Side effects: stops audio when faded.</remarks>
        public void Stop(float fadeDuration = 1.5f)
        {
            _currentTrackId = null;
            _fadeDuration = Mathf.Max(0.1f, fadeDuration);
            _fadeTimer = 0f;
            _isFading = true;
        }

        /// <summary>Routes both crossfade AudioSources to an optional Unity <see cref="AudioMixerGroup"/> (P7-03).</summary>
        /// <remarks>Pre: initialized. Post: both internal AudioSources route to <paramref name="group"/>. Side effects: mutates outputAudioMixerGroup.</remarks>
        public void SetOutputMixerGroup(AudioMixerGroup group)
        {
            if (_sourceA != null)
            {
                _sourceA.outputAudioMixerGroup = group;
            }

            if (_sourceB != null)
            {
                _sourceB.outputAudioMixerGroup = group;
            }
        }

        /// <summary>Updates the user BGM bus volume multiplier in [0, 1] (P7-10).</summary>
        /// <remarks>Pre: none. Post: active non-fading AudioSource volume reflects scale. Side effects: mutates AudioSource.volume.</remarks>
        public void SetVolumeScale(float scale)
        {
            _volumeScale = Mathf.Clamp01(scale);
            ApplyActiveVolumeIfSteady();
        }

        /// <summary>Evaluates <see cref="AudioRoutingRules"/> for <paramref name="context"/> and applies BGM track and ducking (P7-03 / SM-24).</summary>
        /// <remarks>
        /// Pre: context is valid.
        /// Post: updates ducking gain from millibels and transitions track when a non-empty target track is selected.
        /// Side effects: mutates active AudioSource volume and may start a crossfade.
        /// </remarks>
        public AudioRoutingDecision ApplyRouting(AudioRoutingContext context)
        {
            AudioRoutingDecision decision = AudioRoutingRules.Evaluate(context);
            _duckingScale = Mathf.Clamp01(Mathf.Pow(10f, decision.Ducking.BgmMb / 2000f));
            ApplyActiveVolumeIfSteady();
            if (!string.IsNullOrEmpty(decision.TargetBgmTrackId))
            {
                float fadeSec = Mathf.Max(0.1f, decision.Ducking.CrossfadeMs / 1000f);
                Play(decision.TargetBgmTrackId, fadeSec);
            }
            return decision;
        }

        private void ApplyActiveVolumeIfSteady()
        {
            if (!_isFading)
            {
                AudioSource active = _usingA ? _sourceA : _sourceB;
                if (active != null && active.isPlaying)
                {
                    active.volume = _masterVolume * _volumeScale * _duckingScale;
                }
            }
        }

        /// <summary>Tightens or relaxes BGM tension (P3-30 elite/boss room approach).</summary>
        /// <remarks>Pre: none. Post: target tension updated; pitch smoothly shifts toward 1.05 when tense or 1.0 when calm. Side effects: modulates AudioSource pitch in Update.</remarks>
        public void SetTension(bool tense)
        {
            _tense = tense;
        }

        private void Update()
        {
            float targetPitch = _tense ? 1.05f : 1f;
            if (!Mathf.Approximately(_tensionPitch, targetPitch))
            {
                _tensionPitch = Mathf.MoveTowards(_tensionPitch, targetPitch, Time.unscaledDeltaTime * 0.15f);
                if (_sourceA != null) _sourceA.pitch = _tensionPitch;
                if (_sourceB != null) _sourceB.pitch = _tensionPitch;
            }

            if (!_isFading)
            {
                return;
            }

            _fadeTimer += Time.deltaTime;
            float progress = Mathf.Clamp01(_fadeTimer / _fadeDuration);

            AudioSource outgoing = _usingA ? _sourceB : _sourceA;
            AudioSource incoming = _usingA ? _sourceA : _sourceB;

            float targetVol = _masterVolume * _volumeScale * _duckingScale;
            if (outgoing != null && outgoing.isPlaying)
            {
                outgoing.volume = Mathf.Lerp(targetVol, 0f, progress);
                if (progress >= 1f)
                {
                    outgoing.Stop();
                }
            }

            if (incoming != null && incoming.isPlaying)
            {
                incoming.volume = Mathf.Lerp(0f, targetVol, progress);
            }

            if (progress >= 1f)
            {
                _isFading = false;
            }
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
