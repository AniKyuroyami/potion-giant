using UnityEngine;

namespace PotionGiant
{
    /// <summary>
    /// The game's only audio service (G.Audio). One lives under Systems in each scene.
    /// One-shots (Play = 2D, PlayAt = 3D) go through a small pool of child AudioSources; every LoopSfx has its own
    /// looping child source whose volume eases towards the target set by SetLoop. Clips, sources and the mix tables are
    /// assigned in the editor by AudioPart, so everything is visible in the Hierarchy and tunable in the Inspector.
    /// Fades run on unscaled time, so UI sounds and fades keep working while the game is paused (Time.timeScale == 0).
    /// </summary>
    [DefaultExecutionOrder(-98)]
    [DisallowMultipleComponent]
    public class AudioManager : MonoBehaviour, IAudio
    {
        [Header("Clips (assigned by AudioPart)")]
        [Tooltip("Indexed by (int)Sfx.")] public AudioClip[] sfxClips = new AudioClip[0];
        [Tooltip("Indexed by (int)LoopSfx.")] public AudioClip[] loopClips = new AudioClip[0];

        [Header("Mix (same indices as the clips)")]
        [Tooltip("Volume of each Sfx when a caller asks for volume 1.")] public float[] sfxGain = new float[0];
        [Tooltip("Random pitch spread (0.05 = +-5%) when the same Sfx repeats quickly. 0 keeps it exact.")] public float[] sfxPitchJitter = new float[0];
        [Tooltip("Volume of each loop when a caller asks for volume 1.")] public float[] loopGain = new float[0];
        [Tooltip("Playback pitch of each loop (the three wind loops share one recording at different pitches).")] public float[] loopPitch = new float[0];

        [Header("Sources (children, created by AudioPart)")]
        [Tooltip("Pool for one-shots.")] public AudioSource[] voices = new AudioSource[0];
        [Tooltip("One looping source per LoopSfx, indexed by (int)LoopSfx.")] public AudioSource[] loopSources = new AudioSource[0];
        [Tooltip("Optional always-on breeze under everything, so the island is never dead silent.")] public AudioSource ambienceSource;

        [Header("One-shots")]
        [Tooltip("The same Sfx cannot start again within this many seconds: bursts do not stack into clipping.")] public float minRepeatInterval = 0.06f;
        [Tooltip("A repeat within this many seconds gets the random pitch spread.")] public float repeatPitchWindow = 1.5f;
        [Tooltip("3D sounds are at full volume inside this distance.")] public float minDistance = 8f;
        [Tooltip("3D sounds fade out linearly to silence at this distance (the island is about 325 m across).")] public float maxDistance = 220f;

        [Header("Loops")]
        [Tooltip("Seconds a loop takes to fade to a new volume.")] public float loopFadeTime = 0.5f;
        [Tooltip("Loop volume while the game is paused.")] [Range(0f, 1f)] public float pausedLoopDuck = 0.35f;
        [Tooltip("Volume of the always-on breeze (0 = off).")] [Range(0f, 1f)] public float ambienceVolume = 0.12f;
        [Tooltip("Main menu: start the Wind loop softly on Start.")] public bool menuAmbience;
        [Range(0f, 1f)] public float menuWindVolume = 0.55f;

        // one-shot state
        float[] lastPlayed;         // per Sfx: realtime of the last start
        bool[] sfxIsUi;             // per Sfx: keeps playing while the listener is paused
        float[] voiceFreeAt;        // per voice: realtime when its clip is over
        float[] voiceStartedAt;
        Transform[] voiceTransforms;
        uint randomState = 0x9E3779B9u;

        // loop state
        float[] loopTarget;         // what SetLoop asked for, 0..1
        float[] loopCurrent;        // eased value
        float[] loopApplied;        // last volume written to the source
        bool[] loopPlaying;
        int[] loopSetFrame;
        int playingLoops;
        float duck = 1f;
        float ambienceCurrent;
        float ambienceApplied = -1f;
        bool ambiencePlaying;
        bool ready;

        // ------------------------------------------------ lifecycle ------------------------------------------------

        void Awake()
        {
            int sfxCount = sfxClips != null ? sfxClips.Length : 0;
            lastPlayed = new float[sfxCount];
            sfxIsUi = new bool[sfxCount];
            for (int i = 0; i < sfxCount; i++)
            {
                lastPlayed[i] = -1000f;
                sfxIsUi[i] = IsUiSound((Sfx)i);
            }

            int voiceCount = voices != null ? voices.Length : 0;
            voiceFreeAt = new float[voiceCount];
            voiceStartedAt = new float[voiceCount];
            voiceTransforms = new Transform[voiceCount];
            for (int i = 0; i < voiceCount; i++)
            {
                AudioSource v = voices[i];
                if (v == null) continue;
                voiceTransforms[i] = v.transform;
                v.playOnAwake = false;
                v.loop = false;
                v.dopplerLevel = 0f;
                v.rolloffMode = AudioRolloffMode.Linear;
                v.minDistance = minDistance;
                v.maxDistance = maxDistance;
            }

            int loopCount = loopSources != null ? loopSources.Length : 0;
            loopTarget = new float[loopCount];
            loopCurrent = new float[loopCount];
            loopApplied = new float[loopCount];
            loopPlaying = new bool[loopCount];
            loopSetFrame = new int[loopCount];
            for (int i = 0; i < loopCount; i++)
            {
                loopSetFrame[i] = -1;
                AudioSource s = loopSources[i];
                if (s == null) continue;
                if (s.clip == null && loopClips != null && i < loopClips.Length) s.clip = loopClips[i];
                s.playOnAwake = false;
                s.loop = true;
                s.spatialBlend = 0f;
                s.volume = 0f;
                s.pitch = i < loopPitch.Length && loopPitch[i] > 0f ? loopPitch[i] : 1f;
                if (s.isPlaying) s.Stop();
            }

            if (ambienceSource != null)
            {
                ambienceSource.playOnAwake = false;
                ambienceSource.loop = true;
                ambienceSource.spatialBlend = 0f;
                ambienceSource.volume = 0f;
                if (ambienceSource.isPlaying) ambienceSource.Stop();
            }

            ready = true;
            G.Audio = this;
        }

        void OnEnable()
        {
            GameEvents.RunReset += HandleRunReset;
            GameEvents.SettingsChanged += ApplySettings;
        }

        void Start()
        {
            ApplySettings();
            if (ambienceSource != null && ambienceSource.clip != null && ambienceVolume > 0f)
            {
                ambienceSource.volume = 0f;
                ambienceSource.Play();
                ambiencePlaying = true;
            }
            if (menuAmbience) SetLoop(LoopSfx.Wind, menuWindVolume);
        }

        void OnDisable()
        {
            GameEvents.RunReset -= HandleRunReset;
            GameEvents.SettingsChanged -= ApplySettings;
            StopEverythingNow();
        }

        void OnDestroy()
        {
            if (ReferenceEquals(G.Audio, this)) G.Audio = NullAudio.Instance;
        }

        void ApplySettings()
        {
            AudioListener.volume = Mathf.Clamp01(G.Settings.masterVolume);
        }

        /// <summary>New run: stop every loop, except one that another system already set again on this very frame.</summary>
        void HandleRunReset()
        {
            if (!ready) return;
            int frame = Time.frameCount;
            for (int i = 0; i < loopTarget.Length; i++)
                if (loopSetFrame[i] != frame) loopTarget[i] = 0f;
        }

        // ------------------------------------------------ one-shots ------------------------------------------------

        public void Play(Sfx sfx, float volume = 1f)
        {
            PlayInternal((int)sfx, volume, false, Vector3.zero);
        }

        public void PlayAt(Sfx sfx, Vector3 position, float volume = 1f)
        {
            PlayInternal((int)sfx, volume, true, position);
        }

        void PlayInternal(int id, float volume, bool spatial, Vector3 position)
        {
            if (!ready || id < 0 || id >= sfxClips.Length || volume <= 0f) return;
            AudioClip clip = sfxClips[id];
            if (clip == null) return;

            float now = Time.realtimeSinceStartup;
            float since = now - lastPlayed[id];
            if (since < minRepeatInterval) return;

            int v = PickVoice(now);
            if (v < 0) return;

            float pitch = 1f;
            float jitter = id < sfxPitchJitter.Length ? sfxPitchJitter[id] : 0f;
            if (jitter > 0f && since < repeatPitchWindow) pitch = 1f + jitter * (NextRandom() * 2f - 1f);
            float gain = id < sfxGain.Length ? sfxGain[id] : 1f;

            AudioSource source = voices[v];
            source.Stop();
            source.clip = clip;
            source.pitch = pitch;
            source.volume = Mathf.Clamp01(volume * gain);
            source.spatialBlend = spatial ? 1f : 0f;
            source.ignoreListenerPause = !spatial && sfxIsUi[id];
            if (spatial) voiceTransforms[v].position = position;
            source.Play();

            lastPlayed[id] = now;
            voiceStartedAt[v] = now;
            voiceFreeAt[v] = now + clip.length / pitch + 0.05f;
        }

        /// <summary>A voice that has finished, else the one that started longest ago.</summary>
        int PickVoice(float now)
        {
            int oldest = -1;
            float oldestStart = float.MaxValue;
            for (int i = 0; i < voices.Length; i++)
            {
                if (voices[i] == null) continue;
                if (now >= voiceFreeAt[i]) return i;
                if (voiceStartedAt[i] < oldestStart)
                {
                    oldestStart = voiceStartedAt[i];
                    oldest = i;
                }
            }
            return oldest;
        }

        static bool IsUiSound(Sfx sfx)
        {
            switch (sfx)
            {
                case Sfx.UiClick:
                case Sfx.UiHover:
                case Sfx.Coin:
                case Sfx.Bank:
                case Sfx.LevelUp:
                case Sfx.Countdown:
                    return true;
                default:
                    return false;
            }
        }

        float NextRandom()
        {
            randomState = randomState * 1664525u + 1013904223u;
            return (randomState >> 8) * (1f / 16777216f);
        }

        // ------------------------------------------------ loops ------------------------------------------------

        public void SetLoop(LoopSfx loop, float volume)
        {
            int i = (int)loop;
            if (!ready || !isActiveAndEnabled || i < 0 || i >= loopSources.Length) return;
            float target = Mathf.Clamp01(volume);
            loopTarget[i] = target;
            loopSetFrame[i] = Time.frameCount;
            if (target > 0f && !loopPlaying[i]) StartLoop(i);
        }

        public void StopAllLoops()
        {
            if (!ready) return;
            for (int i = 0; i < loopTarget.Length; i++) loopTarget[i] = 0f;
        }

        void StartLoop(int i)
        {
            AudioSource s = loopSources[i];
            if (s == null || s.clip == null) return;
            // The wind loops share one recording: start each somewhere else in it so they never line up.
            int samples = s.clip.samples;
            if (samples > 0) s.timeSamples = (int)((i * 0.381966f % 1f) * samples) % samples;
            loopCurrent[i] = 0f;
            loopApplied[i] = 0f;
            s.volume = 0f;
            s.Play();
            loopPlaying[i] = true;
            playingLoops++;
        }

        void Update()
        {
            if (playingLoops == 0 && !ambiencePlaying) return;

            float dt = Time.unscaledDeltaTime;
            if (dt > 0.1f) dt = 0.1f;
            float fade = loopFadeTime > 0.01f ? loopFadeTime : 0.01f;
            float follow = 3f / fade;          // exponential part of the fade
            float floor = 0.125f / fade;       // minimum speed, so a fade always ends

            duck = Mathf.MoveTowards(duck, G.Flow.Paused ? pausedLoopDuck : 1f, dt * 4f);

            for (int i = 0; i < loopPlaying.Length; i++)
            {
                if (!loopPlaying[i]) continue;
                float target = loopTarget[i];
                float current = loopCurrent[i];
                if (current != target)
                {
                    float diff = target > current ? target - current : current - target;
                    float speed = diff * follow;
                    if (speed < floor) speed = floor;
                    current = Mathf.MoveTowards(current, target, speed * dt);
                    loopCurrent[i] = current;
                }

                AudioSource s = loopSources[i];
                if (current <= 0f && target <= 0f)
                {
                    s.Stop();
                    s.volume = 0f;
                    loopApplied[i] = 0f;
                    loopPlaying[i] = false;
                    playingLoops--;
                    continue;
                }

                float vol = current * (i < loopGain.Length ? loopGain[i] : 1f) * duck;
                if (vol != loopApplied[i])
                {
                    s.volume = vol;
                    loopApplied[i] = vol;
                }
            }

            if (ambiencePlaying)
            {
                ambienceCurrent = Mathf.MoveTowards(ambienceCurrent, ambienceVolume, dt / fade * 0.5f);
                float vol = ambienceCurrent * duck;
                if (vol != ambienceApplied)
                {
                    ambienceSource.volume = vol;
                    ambienceApplied = vol;
                }
            }
        }

        /// <summary>Hard stop for when the component is disabled or the scene unloads (no fade: nothing would run it).</summary>
        void StopEverythingNow()
        {
            if (!ready) return;
            for (int i = 0; i < loopSources.Length; i++)
            {
                loopTarget[i] = 0f;
                loopCurrent[i] = 0f;
                loopApplied[i] = 0f;
                loopPlaying[i] = false;
                AudioSource s = loopSources[i];
                if (s != null)
                {
                    s.Stop();
                    s.volume = 0f;
                }
            }
            playingLoops = 0;
            for (int i = 0; i < voices.Length; i++)
            {
                if (voices[i] != null) voices[i].Stop();
                voiceFreeAt[i] = 0f;
            }
            if (ambienceSource != null) ambienceSource.Stop();
            ambiencePlaying = false;
            ambienceCurrent = 0f;
            ambienceApplied = -1f;
        }
    }
}
