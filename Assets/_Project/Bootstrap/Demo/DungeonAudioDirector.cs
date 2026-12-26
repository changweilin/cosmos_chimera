using Cosmimera.Core.Audio;
using Cosmimera.Core.Contracts;
using Cosmimera.WorldGen;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Audio;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Cosmimera.Bootstrap.Demo
{
    /// <summary>
    /// Dungeon dark-atmosphere audio layer (P3-30, combat-feel.md#地城氛圍): low-frequency ambient drone and cavern wind,
    /// cave reverb, periodic distant echoes, player footstep echoes, and elite/boss room approach stings.
    /// Presentation only; never touches rule state.
    /// </summary>
    /// <remarks>
    /// Pre: <see cref="Configure"/> once before use.
    /// Post: ambient loops and reverb follow the dungeon inside weight; stings fire on room entry; all generated clips
    ///       are destroyed in OnDestroy.
    /// Side effects: creates child AudioSources and an AudioReverbFilter, and modulates <see cref="BgmPlayer.Instance"/> tension.
    /// </remarks>
    internal sealed class DungeonAudioDirector : MonoBehaviour
    {
        private const string AudioDir = "Assets/_Project/Audio/SFX/dungeon/";
        private const float DroneMaxVolume = 0.28f;
        private const float WindMaxVolume = 0.18f;
        private const float DistantEchoVolume = 0.32f;
        private const float FootstepEchoVolume = 0.26f;
        private const float StingVolume = 0.55f;
        private const float FootstepStrideM = 1.9f;
        private const float DistantEchoMinS = 9f;
        private const float DistantEchoMaxS = 16f;

        private Transform _player;
        private DungeonAtmosphere _atmosphere;
        private AudioSource _droneSource;
        private AudioSource _windSource;
        private AudioSource _sfxSource;
        private AudioReverbFilter _reverb;

        private AudioClip _droneClip;
        private AudioClip _windClip;
        private AudioClip _distantEchoClip;
        private AudioClip _footstepEchoClip;
        private AudioClip _eliteStingClip;
        private AudioClip _bossStingClip;
        private bool _ownsDrone;
        private bool _ownsWind;
        private bool _ownsDistant;
        private bool _ownsFootstep;
        private bool _ownsElite;
        private bool _ownsBoss;

        private Vector3 _lastPlayerPos;
        private bool _hasLastPlayerPos;
        private float _stepAccumM;
        private float _nextDistantEchoS = 11f;
        private bool _tense;
        private float _ambientVolumeScale = 1f;
        private float _sfxVolumeScale = 1f;

        /// <summary>User ambient audio bus multiplier in [0, 1] (P7-10).</summary>
        /// <remarks>Pre: none. Post: clamped to [0, 1]. Side effects: none.</remarks>
        public float AmbientVolumeScale
        {
            get => _ambientVolumeScale;
            set => _ambientVolumeScale = Mathf.Clamp01(value);
        }

        /// <summary>User SFX audio bus multiplier in [0, 1] (P7-10).</summary>
        /// <remarks>Pre: none. Post: clamped to [0, 1]. Side effects: none.</remarks>
        public float SfxVolumeScale
        {
            get => _sfxVolumeScale;
            set => _sfxVolumeScale = Mathf.Clamp01(value);
        }

        /// <summary>Whether the dungeon ambient drone loop is currently audible.</summary>
        /// <remarks>Pre: none. Post: true iff drone source is playing with volume &gt; 0. Side effects: none.</remarks>
        public bool IsAmbientPlaying => _droneSource != null && _droneSource.isPlaying && _droneSource.volume > 0.001f;

        /// <summary>Whether the dungeon cave reverb filter is currently enabled.</summary>
        /// <remarks>Pre: none. Post: reflects AudioReverbFilter.enabled. Side effects: none.</remarks>
        public bool ReverbActive => _reverb != null && _reverb.enabled;

        /// <summary>Count of footstep echoes triggered in this dungeon.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int FootstepEchoCount { get; private set; }

        /// <summary>Count of elite room approach stings triggered.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int EliteStingCount { get; private set; }

        /// <summary>Count of boss room approach stings triggered.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int BossStingCount { get; private set; }

        /// <summary>Count of periodic distant echoes triggered.</summary>
        /// <remarks>Pre: none. Post: &gt;= 0. Side effects: none.</remarks>
        public int DistantEchoCount { get; private set; }

        /// <summary>Binds the player transform and dungeon atmosphere, and loads or synthesizes the dungeon audio clips.</summary>
        /// <remarks>
        /// Pre: player and atmosphere non-null; called once.
        /// Post: AudioSources and AudioReverbFilter created; loops start muted until atmosphere weight rises.
        /// Side effects: creates child GameObjects and AudioSources/Clips.
        /// </remarks>
        public void Configure(Transform player, DungeonAtmosphere atmosphere, SfxTable sfxTable = null, AudioMixerPipeline audioPipeline = null)
        {
            Contract.Requires(player != null && atmosphere != null, "player and atmosphere required");
            Contract.Requires(_player == null, "configure once");
            _player = player;
            _atmosphere = atmosphere;

            _droneClip = LoadOrFallback(sfxTable, "amb_dungeon_drone.wav", 52f, 2.0f, true, out _ownsDrone);
            _windClip = LoadOrFallback(sfxTable, "amb_dungeon_cavern_wind.wav", 110f, 2.0f, true, out _ownsWind);
            _distantEchoClip = LoadOrFallback(sfxTable, "sfx_dungeon_distant_echo.wav", 240f, 0.45f, false, out _ownsDistant);
            _footstepEchoClip = LoadOrFallback(sfxTable, "sfx_dungeon_footstep_echo.wav", 160f, 0.18f, false, out _ownsFootstep);
            _eliteStingClip = LoadOrFallback(sfxTable, "sfx_dungeon_elite_sting.wav", 196f, 0.65f, false, out _ownsElite);
            _bossStingClip = LoadOrFallback(sfxTable, "sfx_dungeon_boss_sting.wav", 98f, 0.9f, false, out _ownsBoss);

            AudioMixerGroup ambientGroup = audioPipeline != null ? audioPipeline.GetMixerGroup(AudioBus.Ambient) : null;
            AudioMixerGroup sfxGroup = audioPipeline != null ? audioPipeline.GetMixerGroup(AudioBus.Sfx) : null;
            _droneSource = CreateSource("DungeonDrone", _droneClip, loop: true, ambientGroup);
            _windSource = CreateSource("DungeonCavernWind", _windClip, loop: true, ambientGroup);
            _sfxSource = CreateSource("DungeonSfx", null, loop: false, sfxGroup);
            _reverb = _sfxSource.gameObject.AddComponent<AudioReverbFilter>();
            _reverb.reverbPreset = AudioReverbPreset.Cave;
            _reverb.enabled = false;
        }

        /// <summary>Triggers the approach sting and BGM tension shift when entering a room (P3-30).</summary>
        /// <remarks>
        /// Pre: Configured.
        /// Post: elite/guard/treasure rooms play the elite sting and tighten BGM; boss rooms play the boss sting and tighten BGM;
        ///       normal/entrance rooms relax BGM tension.
        /// Side effects: plays a one-shot AudioClip and updates <see cref="BgmPlayer.Instance"/> tension.
        /// </remarks>
        public void OnRoomEntered(DungeonRoomRole role)
        {
            if (_sfxSource == null)
            {
                return;
            }

            if (role == DungeonRoomRole.Boss)
            {
                if (_bossStingClip != null && _sfxVolumeScale > 0.001f)
                {
                    _sfxSource.PlayOneShot(_bossStingClip, StingVolume * _sfxVolumeScale);
                }

                BossStingCount++;
                SetTension(true);
            }
            else if (role == DungeonRoomRole.Elite || role == DungeonRoomRole.Guard || role == DungeonRoomRole.Treasure)
            {
                if (_eliteStingClip != null && _sfxVolumeScale > 0.001f)
                {
                    _sfxSource.PlayOneShot(_eliteStingClip, StingVolume * _sfxVolumeScale);
                }

                EliteStingCount++;
                SetTension(true);
            }
            else
            {
                SetTension(false);
            }
        }

        internal bool InVacuum { get; set; }

        private void LateUpdate()
        {
            if (_atmosphere == null || _player == null)
            {
                return;
            }

            float w = InVacuum ? 0f : _atmosphere.Weight;
            bool audible = w > 0.01f;
            if (_reverb != null && _reverb.enabled != audible)
            {
                _reverb.enabled = audible;
            }

            SyncLoop(_droneSource, DroneMaxVolume * w * _ambientVolumeScale, audible && _ambientVolumeScale > 0.001f);
            SyncLoop(_windSource, WindMaxVolume * w * _ambientVolumeScale, audible && _ambientVolumeScale > 0.001f);

            if (!audible)
            {
                _hasLastPlayerPos = false;
                _stepAccumM = 0f;
                if (_tense)
                {
                    SetTension(false);
                }

                return;
            }

            float dt = Time.unscaledDeltaTime;
            _nextDistantEchoS -= dt;
            if (_nextDistantEchoS <= 0f)
            {
                _nextDistantEchoS = UnityEngine.Random.Range(DistantEchoMinS, DistantEchoMaxS);
                if (_distantEchoClip != null && w > 0.4f && _ambientVolumeScale > 0.001f)
                {
                    _sfxSource.PlayOneShot(_distantEchoClip, DistantEchoVolume * w * _ambientVolumeScale);
                    DistantEchoCount++;
                }
            }

            Vector3 pos = _player.position;
            if (_hasLastPlayerPos)
            {
                float moved = Vector3.Distance(pos, _lastPlayerPos);
                // Ignore large teleports (entering/exiting the dungeon gate).
                if (moved < 5f)
                {
                    _stepAccumM += moved;
                    if (_stepAccumM >= FootstepStrideM)
                    {
                        _stepAccumM -= FootstepStrideM;
                        if (_footstepEchoClip != null && w > 0.4f && _sfxVolumeScale > 0.001f)
                        {
                            _sfxSource.PlayOneShot(_footstepEchoClip, FootstepEchoVolume * w * _sfxVolumeScale);
                            FootstepEchoCount++;
                        }
                    }
                }
            }

            _lastPlayerPos = pos;
            _hasLastPlayerPos = true;
        }

        private void SetTension(bool tense)
        {
            _tense = tense;
            if (BgmPlayer.Instance != null)
            {
                BgmPlayer.Instance.SetTension(tense);
            }
        }

        private static void SyncLoop(AudioSource src, float volume, bool audible)
        {
            if (src == null || src.clip == null)
            {
                return;
            }

            src.volume = volume;
            if (audible && !src.isPlaying)
            {
                src.Play();
            }
            else if (!audible && src.isPlaying)
            {
                src.Stop();
            }
        }

        private AudioSource CreateSource(string childName, AudioClip clip, bool loop, AudioMixerGroup mixerGroup)
        {
            var go = new GameObject(childName);
            go.transform.SetParent(transform, false);
            AudioSource src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.loop = loop;
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.volume = 0f;
            if (mixerGroup != null)
            {
                src.outputAudioMixerGroup = mixerGroup;
            }
            return src;
        }

        private static AudioClip LoadOrFallback(SfxTable sfxTable, string fileName, float fallbackHz, float fallbackSeconds, bool loop, out bool owned)
        {
            if (sfxTable != null)
            {
                string id = System.IO.Path.GetFileNameWithoutExtension(fileName);
                AudioClip fromTable = sfxTable.Find(id);
                if (fromTable != null)
                {
                    owned = false;
                    return fromTable;
                }
            }
#if UNITY_EDITOR
            AudioClip loaded = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioDir + fileName);
            if (loaded != null)
            {
                owned = false;
                return loaded;
            }
#endif
            owned = true;
            const int rate = 22050;
            int samples = math.max(256, (int)(rate * fallbackSeconds));
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)rate;
                float env = loop ? 1f : math.saturate(1f - i / (float)samples);
                data[i] = math.sin(2f * math.PI * fallbackHz * t) * 0.15f * env;
            }

            AudioClip clip = AudioClip.Create("Fallback_" + fileName, samples, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private void OnDestroy()
        {
            if (_tense)
            {
                SetTension(false);
            }

            if (_ownsDrone && _droneClip != null) Destroy(_droneClip);
            if (_ownsWind && _windClip != null) Destroy(_windClip);
            if (_ownsDistant && _distantEchoClip != null) Destroy(_distantEchoClip);
            if (_ownsFootstep && _footstepEchoClip != null) Destroy(_footstepEchoClip);
            if (_ownsElite && _eliteStingClip != null) Destroy(_eliteStingClip);
            if (_ownsBoss && _bossStingClip != null) Destroy(_bossStingClip);
        }
    }
}
