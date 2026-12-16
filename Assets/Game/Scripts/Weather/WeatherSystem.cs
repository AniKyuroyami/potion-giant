using UnityEngine;
using UnityEngine.Rendering;

namespace PotionGiant
{
    /// <summary>
    /// The ambient weather layer (HANDOFF section 5). Runs all the time, separately from potions:
    /// - walks the weighted chain in WeatherChain, one change every 45-90 s, forecast 15 s ahead, 10 s blends;
    /// - blends every value of the two WeatherState assets involved and exposes the result as Mods;
    /// - drives fog, ambient light, the sun, the camera background, the rain / snow / mist particles that follow
    ///   the camera, the rain and wind loops and distant thunder;
    /// - keeps Hazards.WaterFrozen set while snow has the ponds frozen.
    /// Built by WeatherPart (Systems/WeatherSystem); everything it needs is assigned there.
    /// </summary>
    [DefaultExecutionOrder(-90)]
    [DisallowMultipleComponent]
    public class WeatherSystem : MonoBehaviour, IWeather
    {
        // ------------------------------------------------ assigned by WeatherPart ------------------------------------------------

        [Header("States (indexed by WeatherKind)")]
        public WeatherState[] states = new WeatherState[WeatherChain.KindCount];

        [Header("Scene")]
        public Light sun;
        [Tooltip("Camera whose background is the sky and which the rain / snow box follows. Found at runtime if empty.")]
        public Camera targetCamera;
        [Tooltip("Main menu: no run, just a slow drift between Clear and Overcast.")]
        public bool menuMode;

        [Header("Particles (children of this object)")]
        public ParticleSystem rain;
        public ParticleSystem snow;
        public ParticleSystem mist;

        [Header("Chain timing (seconds)")]
        public float minInterval = 45f;
        public float maxInterval = 90f;
        [Tooltip("The first change of a run comes a little sooner so short runs still see weather.")]
        public float firstIntervalMin = 30f;
        public float firstIntervalMax = 50f;
        public float blendSeconds = 10f;
        public float forecastSeconds = 15f;
        [Tooltip("How long Force() holds a state.")]
        public float forcedHoldSeconds = 60f;
        public float menuIntervalMin = 25f;
        public float menuIntervalMax = 40f;

        [Header("Fog")]
        [Range(0.05f, 0.9f)] public float fogStartFraction = 0.25f;
        [Tooltip("How fast the applied visibility follows a change (4 = settles in about a second).")]
        public float visibilityEaseRate = 4f;
        [Tooltip("The menu camera orbits far from the island: fog distances are multiplied by this there.")]
        public float menuVisibilityScale = 4f;
        [Tooltip("Fog and sky tint while a disaster caps visibility (blizzard white-out, steam).")]
        public Color cappedTint = new Color(0.84f, 0.88f, 0.93f);
        [Range(0f, 1f)] public float cappedTintStrength = 0.7f;

        [Header("Wind")]
        public float windTurnDegPerSecond = 3f;
        public float cliffWindMultiplier = 2f;
        public float cliffWindMinRadius = 60f;

        [Header("Rain / snow box")]
        [Tooltip("Metres above the camera where drops are born.")]
        public float rainHeight = 16f;
        public float snowHeight = 9f;
        [Tooltip("Sideways drift in m/s with no wind, and extra drift per m/s of wind.")]
        public float rainDrift = 1.5f;
        public float rainWindTilt = 4.5f;
        public float snowDrift = 0.8f;
        public float snowWindTilt = 2f;

        [Header("Mist (toon puffs in thick fog)")]
        public float mistStartVisibility = 100f;
        public float mistFullVisibility = 45f;
        public float mistHeight = 2.5f;

        [Header("Audio")]
        [Range(0f, 1f)] public float rainLoopVolume = 0.7f;
        [Range(0f, 1f)] public float shelteredRainVolume = 0.55f;
        [Range(0f, 1f)] public float windLoopVolume = 0.8f;
        public float thunderMinGap = 15f;
        public float thunderMaxGap = 30f;
        [Range(0f, 1f)] public float thunderVolumeMin = 0.18f;
        [Range(0f, 1f)] public float thunderVolumeMax = 0.32f;
        public Color thunderFlashColor = new Color(0.80f, 0.85f, 1.00f);

        // ------------------------------------------------ state ------------------------------------------------

        const float TeleportDistance = 30f;
        const float MaxLeadSpeed = 12f;
        static readonly float[] QualityParticleScale = { 0.5f, 0.75f, 1f };

        readonly WeatherSnapshot[] table = new WeatherSnapshot[WeatherChain.KindCount];
        WeatherSnapshot blendFrom, blendTo, now;
        WeatherKind current = WeatherKind.Clear;
        WeatherKind next = WeatherKind.Clear;
        float blendT = 1f;
        float timeToNext = 60f;
        bool forecastRaised;
        bool pendingRunReset;
        System.Random rng;

        // wind
        float windAngle, windClock;
        Vector3 windDir = Vector3.forward;

        // thunder
        float thunderTimer = -1f, rumbleDelay, flashTime = -1f, flash;

        // look
        Camera cam;
        Transform camT;
        float camSearch;
        readonly Camera[] camBuffer = new Camera[4];
        bool lookDirty = true;
        float lookRefresh;
        float appliedVisibility = -1f, capWeight;
        float sentFogEnd = -1f, sentFogStart = -1f, sentLightIntensity = -1f;
        Color sentFog, sentAmbient, sentLight, sentSky;
        bool weFroze;

        // particles
        Transform rainT, snowT, mistT;
        ParticleSystem.EmissionModule rainEm, snowEm, mistEm;
        bool hasRain, hasSnow, hasMist, rainOn, snowOn, mistOn;
        float rainMaxRate, snowMaxRate, mistMaxRate;
        float rainFall = 24f, snowFall = 3f;
        float sentRainRate = -1f, sentSnowRate = -1f, sentMistRate = -1f;
        Vector3 lastCamPos, camVel;
        bool hasCamPos;
        float particleScale = 1f;

        // audio
        float audioTick, audioRefresh;
        float sentRainVolume = -1f, sentWindVolume = -1f;

        // ------------------------------------------------ IWeather ------------------------------------------------

        public WeatherKind Current { get { return current; } }
        /// <summary>The forecast state once the forecast is up, otherwise the current one.</summary>
        public WeatherKind Next { get { return forecastRaised ? next : current; } }
        public float TimeToNext { get { return timeToNext > 0f ? timeToNext : 0f; } }
        public bool ForecastVisible { get { return forecastRaised; } }
        /// <summary>Blended once per frame in Update (this component runs before the other systems).</summary>
        public WeatherModifiers Mods { get { return now.mods; } }

        public Vector3 WindAt(Vector3 position)
        {
            float speed = now.mods.windSpeed;
            if (speed <= 0.0001f) return Vector3.zero;
            if (OnWindyCliffs(position.x, position.z)) speed *= cliffWindMultiplier;
            return windDir * speed;
        }

        /// <summary>New run: snaps to Clear or Overcast and restarts the chain from a private generator seeded by the run's.</summary>
        public void ResetForRun(System.Random runRng)
        {
            pendingRunReset = false;
            // One draw from the run generator, then a private stream: the weather order of a Daily Run cannot be
            // disturbed by how other systems interleave their own draws.
            rng = new System.Random(runRng != null ? runRng.Next() : System.Environment.TickCount);
            BuildTable();

            WeatherKind previous = current;
            WeatherKind start = menuMode ? WeatherKind.Clear : WeatherChain.PickStart(rng.NextDouble());
            SnapTo(start);
            timeToNext = menuMode ? Range(menuIntervalMin, menuIntervalMax) : Range(firstIntervalMin, firstIntervalMax);

            windAngle = (float)(rng.NextDouble() * 360.0);
            windClock = 0f;
            windDir = Heading(windAngle);
            thunderTimer = -1f;
            rumbleDelay = 0f;
            flashTime = -1f;
            flash = 0f;

            if (hasRain) rain.Clear(true);
            if (hasSnow) snow.Clear(true);
            if (hasMist) mist.Clear(true);
            hasCamPos = false;
            sentRainVolume = -1f;
            sentWindVolume = -1f;
            audioTick = 0f;

            if (previous != start) GameEvents.RaiseWeatherChanged(previous, start);
        }

        /// <summary>Testing hook: snap to a state and hold it for forcedHoldSeconds, then the chain carries on from there.</summary>
        public void Force(WeatherKind kind)
        {
            int i = (int)kind;
            if (i < 0 || i >= WeatherChain.KindCount) return;
            WeatherKind previous = current;
            SnapTo(kind);
            timeToNext = Mathf.Max(forecastSeconds + 1f, forcedHoldSeconds);
            if (previous != kind) GameEvents.RaiseWeatherChanged(previous, kind);
        }

        // Extra read-only values for debugging and tooling (not part of IWeather).
        public float Blend01 { get { return blendT; } }
        public float RainAmount { get { return now.rain; } }
        public float SnowAmount { get { return now.snow; } }
        public Vector3 WindDirection { get { return windDir; } }

        // ------------------------------------------------ lifecycle ------------------------------------------------

        void Awake()
        {
            G.Weather = this;
            rng = new System.Random();
            BuildTable();
            CacheParticles();
            RefreshQuality();
            windAngle = Random.value * 360f;
            windDir = Heading(windAngle);
            SnapTo(WeatherKind.Clear);
            timeToNext = menuMode ? Range(menuIntervalMin, menuIntervalMax) : Range(firstIntervalMin, firstIntervalMax);
        }

        void OnEnable()
        {
            GameEvents.RunReset += HandleRunReset;
            GameEvents.RunStarted += HandleRunStarted;
            GameEvents.SettingsChanged += RefreshQuality;
            lookDirty = true;
        }

        void OnDisable()
        {
            GameEvents.RunReset -= HandleRunReset;
            GameEvents.RunStarted -= HandleRunStarted;
            GameEvents.SettingsChanged -= RefreshQuality;
        }

        void OnDestroy()
        {
            if (ReferenceEquals(G.Weather, this)) G.Weather = NullWeather.Instance;
        }

        void Start()
        {
            BindCamera();
        }

        void HandleRunReset()
        {
            pendingRunReset = true;
            lookDirty = true;
            sentRainVolume = -1f;
            sentWindVolume = -1f;
        }

        void HandleRunStarted()
        {
            // The game flow normally calls ResetForRun itself; this covers the case where it did not.
            if (pendingRunReset) ResetForRun(G.Flow.Rng);
        }

        void RefreshQuality()
        {
            int q = Mathf.Clamp(G.Settings.quality, 0, QualityParticleScale.Length - 1);
            particleScale = QualityParticleScale[q];
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (G.Flow.Paused) dt = 0f;

            if (dt > 0f)
            {
                StepClock(dt);
                StepBlend(dt);
                StepWind(dt);
                StepThunder(dt);
            }

            ApplyHazards();
            ApplyLook(dt);
            ApplyParticles(dt);
            ApplyAudio();
        }

        // ------------------------------------------------ the chain ------------------------------------------------

        void BuildTable()
        {
            for (int i = 0; i < table.Length; i++)
            {
                WeatherState s = states != null && i < states.Length ? states[i] : null;
                table[i] = s != null ? WeatherSnapshot.From(s) : WeatherDefaults.Snapshot((WeatherKind)i);
            }
        }

        void SnapTo(WeatherKind kind)
        {
            current = kind;
            next = kind;
            forecastRaised = false;
            blendTo = table[(int)kind];
            blendFrom = blendTo;
            now = blendTo;
            blendT = 1f;
            appliedVisibility = -1f;
            lookDirty = true;
        }

        void BeginBlend(WeatherKind target)
        {
            WeatherKind previous = current;
            blendFrom = now;               // start from what is on screen, so an interrupted blend never pops
            blendTo = table[(int)target];
            blendT = 0f;
            current = target;
            next = target;
            forecastRaised = false;
            if (previous != target) GameEvents.RaiseWeatherChanged(previous, target);
        }

        void StepClock(float dt)
        {
            timeToNext -= dt;

            if (menuMode)
            {
                if (timeToNext <= 0f)
                {
                    BeginBlend(current == WeatherKind.Clear ? WeatherKind.Overcast : WeatherKind.Clear);
                    timeToNext = blendSeconds + Range(menuIntervalMin, menuIntervalMax);
                }
                return;
            }

            if (!forecastRaised && timeToNext <= forecastSeconds)
            {
                next = WeatherChain.Pick(current, UnlockedMask(), rng.NextDouble());
                forecastRaised = true;
                GameEvents.RaiseWeatherForecast(next, timeToNext > 0f ? timeToNext : 0f);
            }

            if (timeToNext <= 0f)
            {
                float overshoot = timeToNext;
                BeginBlend(next);
                timeToNext = Range(minInterval, maxInterval) + overshoot;
            }
        }

        static int UnlockedMask()
        {
            IProgression p = G.Progress;
            int mask = 0;
            for (int i = 0; i < WeatherChain.KindCount; i++)
                if (p.IsUnlocked((WeatherKind)i)) mask |= 1 << i;
            return mask;
        }

        void StepBlend(float dt)
        {
            if (blendT >= 1f) return;
            blendT += dt / Mathf.Max(0.01f, blendSeconds);
            if (blendT > 1f) blendT = 1f;
            WeatherSnapshot.Lerp(ref blendFrom, ref blendTo, blendT, out now);
        }

        float Range(float a, float b)
        {
            if (b < a) b = a;
            return a + (b - a) * (float)rng.NextDouble();
        }

        // ------------------------------------------------ wind and thunder ------------------------------------------------

        void StepWind(float dt)
        {
            windClock += dt;
            windAngle = Mathf.Repeat(windAngle + windTurnDegPerSecond * dt, 360f);
            windDir = Heading(windAngle + 18f * Mathf.Sin(windClock * 0.21f));
        }

        static Vector3 Heading(float degrees)
        {
            float r = degrees * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(r), 0f, Mathf.Cos(r));
        }

        bool OnWindyCliffs(float x, float z)
        {
            return RegionMap.RegionAt(x, z) == Region.Cliffs && RegionMap.Radius(x, z) > cliffWindMinRadius;
        }

        void StepThunder(float dt)
        {
            if (flashTime >= 0f)
            {
                // Two quick flickers, like lightning behind the clouds.
                flashTime += dt;
                float a = Pulse(flashTime, 0f, 0.12f);
                float b = 0.75f * Pulse(flashTime, 0.17f, 0.32f);
                flash = a > b ? a : b;
                if (flashTime > 0.5f) { flashTime = -1f; flash = 0f; }
            }

            if (rumbleDelay > 0f)
            {
                rumbleDelay -= dt;
                if (rumbleDelay <= 0f) G.Audio.Play(Sfx.Thunder, Random.Range(thunderVolumeMin, thunderVolumeMax));
            }

            if (!now.mods.strayLightning) { thunderTimer = -1f; return; }
            if (thunderTimer < 0f) thunderTimer = Random.Range(3f, 8f);     // the first rumble soon after the storm arrives
            thunderTimer -= dt;
            if (thunderTimer <= 0f)
            {
                thunderTimer = Random.Range(thunderMinGap, Mathf.Max(thunderMinGap, thunderMaxGap));
                flashTime = 0f;
                rumbleDelay = Random.Range(0.4f, 1.5f);                     // the sound arrives after the flash
            }
        }

        static float Pulse(float t, float start, float length)
        {
            float x = (t - start) / length;
            return x < 0f || x > 1f ? 0f : 1f - x;
        }

        // ------------------------------------------------ hazards ------------------------------------------------

        void ApplyHazards()
        {
            if (now.mods.pondsFrozen)
            {
                weFroze = true;
                if (!Hazards.WaterFrozen) Hazards.WaterFrozen = true;
            }
            else if (weFroze)
            {
                // Snow is over. A running blizzard still owns the ice.
                weFroze = false;
                if (!Hazards.BlizzardActive) Hazards.WaterFrozen = false;
            }
        }

        // ------------------------------------------------ fog, light, sky ------------------------------------------------

        void BindCamera()
        {
            Camera c = targetCamera;
            if (c == null) c = G.Player.Cam;
            if (c == null) c = Camera.main;
            if (c == null)
            {
                int n = Camera.GetAllCameras(camBuffer);
                for (int i = 0; i < n && c == null; i++)
                    if (camBuffer[i] != null && camBuffer[i].isActiveAndEnabled) c = camBuffer[i];
                for (int i = 0; i < camBuffer.Length; i++) camBuffer[i] = null;
            }
            if (c == null) return;
            cam = c;
            camT = c.transform;
            hasCamPos = false;
            lookDirty = true;
        }

        void ApplyLook(float dt)
        {
            if (cam == null)
            {
                // Not found yet (the menu camera is made after this object) or destroyed: look again twice a second.
                camSearch -= Time.unscaledDeltaTime;
                if (camSearch <= 0f) { camSearch = 0.5f; BindCamera(); }
            }

            lookRefresh -= Time.unscaledDeltaTime;
            if (lookRefresh <= 0f) { lookRefresh = 1f; lookDirty = true; }

            // Visibility: the weather's, unless a disaster caps it lower. Eased so a cap never snaps.
            float weatherVisibility = now.mods.visibility;
            float cap = Hazards.VisibilityCap;
            bool capped = cap < weatherVisibility;
            float target = capped ? Mathf.Max(2f, cap) : weatherVisibility;
            if (appliedVisibility <= 0f) appliedVisibility = target;
            else if (dt > 0f) appliedVisibility += (target - appliedVisibility) * (1f - Mathf.Exp(-visibilityEaseRate * dt));
            if (Mathf.Abs(appliedVisibility - target) < 0.05f) appliedVisibility = target;

            float capTarget = capped ? Mathf.Clamp01(1f - cap / Mathf.Max(1f, weatherVisibility)) : 0f;
            capWeight = Mathf.MoveTowards(capWeight, capTarget, dt * 1.2f);

            Color fog = now.fogColor, sky = now.skyColor, ambient = now.ambientColor;
            if (capWeight > 0.001f)
            {
                float w = capWeight * cappedTintStrength;
                fog = Color.LerpUnclamped(fog, cappedTint, w);
                sky = Color.LerpUnclamped(sky, cappedTint, w);
            }
            if (flash > 0.001f)
            {
                sky = Color.LerpUnclamped(sky, thunderFlashColor, flash * 0.45f);
                fog = Color.LerpUnclamped(fog, thunderFlashColor, flash * 0.30f);
                ambient = Color.LerpUnclamped(ambient, thunderFlashColor, flash * 0.25f);
            }

            float end = appliedVisibility * (menuMode ? Mathf.Max(1f, menuVisibilityScale) : 1f);
            float start = end * fogStartFraction;

            bool force = lookDirty;
            lookDirty = false;
            if (force)
            {
                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.Linear;
                RenderSettings.ambientMode = AmbientMode.Flat;
                if (cam != null) cam.clearFlags = CameraClearFlags.SolidColor;
            }

            if (force || Mathf.Abs(end - sentFogEnd) > 0.05f || Mathf.Abs(start - sentFogStart) > 0.05f)
            {
                RenderSettings.fogStartDistance = start;
                RenderSettings.fogEndDistance = end;
                sentFogStart = start;
                sentFogEnd = end;
            }
            if (force || Differs(fog, sentFog)) { RenderSettings.fogColor = fog; sentFog = fog; }
            if (force || Differs(ambient, sentAmbient)) { RenderSettings.ambientLight = ambient; sentAmbient = ambient; }

            if (sun != null)
            {
                if (force || Differs(now.lightColor, sentLight)) { sun.color = now.lightColor; sentLight = now.lightColor; }
                if (force || Mathf.Abs(now.lightIntensity - sentLightIntensity) > 0.002f)
                {
                    sun.intensity = now.lightIntensity;
                    sentLightIntensity = now.lightIntensity;
                }
            }

            if (cam != null && (force || Differs(sky, sentSky))) { cam.backgroundColor = sky; sentSky = sky; }
        }

        static bool Differs(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) > 0.004f;
        }

        // ------------------------------------------------ rain, snow, mist ------------------------------------------------

        void CacheParticles()
        {
            hasRain = rain != null;
            hasSnow = snow != null;
            hasMist = mist != null;
            if (hasRain) { rainT = rain.transform; rainEm = rain.emission; rainMaxRate = Prepare(rain, ref rainEm, 660f); rainFall = MeanSpeed(rain, 24f); }
            if (hasSnow) { snowT = snow.transform; snowEm = snow.emission; snowMaxRate = Prepare(snow, ref snowEm, 95f); snowFall = MeanSpeed(snow, 3f); }
            if (hasMist) { mistT = mist.transform; mistEm = mist.emission; mistMaxRate = Prepare(mist, ref mistEm, 2.3f); }
        }

        /// <summary>The emission rate saved on the system is its rate at full strength. Starts it silent.</summary>
        static float Prepare(ParticleSystem ps, ref ParticleSystem.EmissionModule emission, float fallbackRate)
        {
            float max = emission.rateOverTime.constant;
            if (max <= 0f) max = fallbackRate;
            ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            emission.rateOverTime = 0f;
            return max;
        }

        static float MeanSpeed(ParticleSystem ps, float fallback)
        {
            ParticleSystem.MinMaxCurve c = ps.main.startSpeed;
            float v = c.mode == ParticleSystemCurveMode.TwoConstants ? 0.5f * (c.constantMin + c.constantMax) : c.constant;
            return v > 0.1f ? v : fallback;
        }

        void ApplyParticles(float dt)
        {
            if (cam == null) return;
            Vector3 p = camT.position;

            // Smoothed horizontal camera velocity, so drops are born where the camera is about to be.
            if (!hasCamPos)
            {
                hasCamPos = true;
                lastCamPos = p;
                camVel = Vector3.zero;
            }
            else if (dt > 0f)
            {
                float dx = p.x - lastCamPos.x, dz = p.z - lastCamPos.z;
                if (dx * dx + dz * dz > TeleportDistance * TeleportDistance) camVel = Vector3.zero;
                else
                {
                    float k = 1f - Mathf.Exp(-6f * dt);
                    camVel.x += (dx / dt - camVel.x) * k;
                    camVel.z += (dz / dt - camVel.z) * k;
                    float sq = camVel.x * camVel.x + camVel.z * camVel.z;
                    if (sq > MaxLeadSpeed * MaxLeadSpeed)
                    {
                        float s = MaxLeadSpeed / Mathf.Sqrt(sq);
                        camVel.x *= s;
                        camVel.z *= s;
                    }
                }
                lastCamPos = p;
            }

            float wind = now.mods.windSpeed;

            if (hasRain)
            {
                SetRate(rain, ref rainEm, Mathf.Clamp01(now.rain) * rainMaxRate * particleScale, rainMaxRate, ref sentRainRate, ref rainOn);
                if (rainOn) Aim(rainT, p, rainHeight, rainFall, rainDrift + wind * rainWindTilt);
            }

            if (hasSnow)
            {
                SetRate(snow, ref snowEm, Mathf.Clamp01(now.snow) * snowMaxRate * particleScale, snowMaxRate, ref sentSnowRate, ref snowOn);
                if (snowOn) Aim(snowT, p, snowHeight, snowFall, snowDrift + wind * snowWindTilt);
            }

            if (hasMist)
            {
                float amount = Mathf.InverseLerp(mistStartVisibility, mistFullVisibility, now.mods.visibility);
                SetRate(mist, ref mistEm, amount * mistMaxRate, mistMaxRate, ref sentMistRate, ref mistOn);
                if (mistOn)
                {
                    // A ring of puffs lying on the ground (or the flood) around the camera.
                    float x = p.x + camVel.x * 1.5f, z = p.z + camVel.z * 1.5f;
                    float ground = RegionMap.GroundHeight(x, z);
                    if (Hazards.WaterLevel > ground) ground = Hazards.WaterLevel;
                    mistT.position = new Vector3(x, ground + mistHeight, z);
                }
            }
        }

        /// <summary>Sets the emission rate (only when it moved noticeably) and starts / stops the system with it.</summary>
        static void SetRate(ParticleSystem ps, ref ParticleSystem.EmissionModule emission, float rate, float maxRate, ref float sent, ref bool on)
        {
            if (rate < maxRate * 0.01f) rate = 0f;
            if (Mathf.Abs(rate - sent) > maxRate * 0.02f || (rate <= 0f) != (sent <= 0f))
            {
                emission.rateOverTime = rate;
                sent = rate;
            }
            bool want = rate > 0f;
            if (want == on) return;
            on = want;
            if (want) ps.Play(false);
            else ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);   // what is in the air finishes falling
        }

        /// <summary>
        /// Puts an emitter above the camera and points it along the fall direction (down, leaning with the wind).
        /// The box is shifted upwind and ahead of the camera by the time a drop needs to reach eye level.
        /// </summary>
        void Aim(Transform emitter, Vector3 cameraPosition, float height, float fallSpeed, float lateralSpeed)
        {
            float lx = windDir.x * lateralSpeed, lz = windDir.z * lateralSpeed;
            float lead = height / Mathf.Max(0.5f, fallSpeed);
            emitter.SetPositionAndRotation(
                new Vector3(cameraPosition.x + (camVel.x - lx) * lead, cameraPosition.y + height, cameraPosition.z + (camVel.z - lz) * lead),
                Quaternion.LookRotation(new Vector3(lx, -fallSpeed, lz), Vector3.forward));
        }

        // ------------------------------------------------ audio ------------------------------------------------

        void ApplyAudio()
        {
            audioTick -= Time.unscaledDeltaTime;
            if (audioTick > 0f) return;
            audioTick = 0.2f;

            // Loops can be stopped behind our back (StopAllLoops on a restart), so repeat the volumes every 2 s.
            audioRefresh -= 0.2f;
            bool force = audioRefresh <= 0f;
            if (force) audioRefresh = 2f;

            IPlayer player = G.Player;
            bool hasPlayer = player.Exists;
            float rainAmount = Mathf.Clamp01(now.rain);
            float snowAmount = Mathf.Clamp01(now.snow);

            float rainVolume = rainAmount * rainLoopVolume;
            if (hasPlayer && player.Sheltered) rainVolume *= shelteredRainVolume;

            float speed = now.mods.windSpeed;
            if (speed > 0f)
            {
                Vector3 ear = hasPlayer ? player.Position : lastCamPos;
                if (OnWindyCliffs(ear.x, ear.z)) speed *= cliffWindMultiplier;
            }
            float windVolume = Mathf.Clamp01(speed / 3f * windLoopVolume + snowAmount * 0.15f + rainAmount * 0.08f);

            if (force || Mathf.Abs(rainVolume - sentRainVolume) > 0.02f)
            {
                G.Audio.SetLoop(LoopSfx.Rain, rainVolume);
                sentRainVolume = rainVolume;
            }
            if (force || Mathf.Abs(windVolume - sentWindVolume) > 0.02f)
            {
                G.Audio.SetLoop(LoopSfx.Wind, windVolume);
                sentWindVolume = windVolume;
            }
        }

        // ------------------------------------------------ editor testing ------------------------------------------------

        [ContextMenu("Force Clear")] void ForceClear() { Force(WeatherKind.Clear); }
        [ContextMenu("Force Overcast")] void ForceOvercast() { Force(WeatherKind.Overcast); }
        [ContextMenu("Force Rain")] void ForceRain() { Force(WeatherKind.Rain); }
        [ContextMenu("Force Fog")] void ForceFog() { Force(WeatherKind.Fog); }
        [ContextMenu("Force Storm")] void ForceStorm() { Force(WeatherKind.Storm); }
        [ContextMenu("Force Snow")] void ForceSnow() { Force(WeatherKind.Snow); }
    }
}
