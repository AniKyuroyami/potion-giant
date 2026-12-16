using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PotionGiant
{
    /// <summary>What decides the starting tier. A plain struct, so the choice can be tested without the hardware.</summary>
    public struct DeviceFacts
    {
        public string graphicsName;
        public int graphicsMemoryMb, systemMemoryMb, processorCount, shaderLevel;
        public bool mobile, web;

        public static DeviceFacts Read()
        {
            return new DeviceFacts
            {
                graphicsName = SystemInfo.graphicsDeviceName ?? "",
                graphicsMemoryMb = SystemInfo.graphicsMemorySize,
                systemMemoryMb = SystemInfo.systemMemorySize,
                processorCount = SystemInfo.processorCount,
                shaderLevel = SystemInfo.graphicsShaderLevel,
                mobile = Application.isMobilePlatform || SystemInfo.deviceType == DeviceType.Handheld,
                web = Application.platform == RuntimePlatform.WebGLPlayer,
            };
        }

        /// <summary>First guess of the tier: 0 Low, 1 Medium, 2 High, 3 Ultra. Real frame times correct it later.</summary>
        public int GuessTier()
        {
            string n = graphicsName.ToLowerInvariant();
            if (Has(n, "swiftshader", "llvmpipe", "softpipe", "basic render", "software")) return GameSettings.QualityLow;

            if (mobile)
            {
                // iPad Pro and the like run the desktop path; current flagships the medium one; everything else starts low.
                if (Has(n, "apple m")) return GameSettings.QualityHigh;
                bool strongName = Has(n, "adreno (tm) 73", "adreno (tm) 74", "adreno (tm) 75", "adreno (tm) 8", "mali-g71", "mali-g72",
                    "immortalis", "xclipse", "apple a15", "apple a16", "apple a17", "apple a18", "apple a19");
                return strongName && processorCount >= 6 && !web ? GameSettings.QualityMedium : GameSettings.QualityLow;
            }

            if (Has(n, "apple"))
                return Has(n, " pro", " max", " ultra") ? GameSettings.QualityUltra : GameSettings.QualityHigh;

            int tier;
            if (IsIntegrated(n)) tier = Has(n, "780m", "880m", "890m", "8060s", "8050s", "arc") && systemMemoryMb >= 15000 ? GameSettings.QualityMedium : GameSettings.QualityLow;
            else if (web) tier = Has(n, "rtx", "radeon rx", "arc") ? GameSettings.QualityHigh : GameSettings.QualityMedium;   // no memory figures in a browser
            else if (graphicsMemoryMb >= 7000) tier = GameSettings.QualityUltra;
            else if (graphicsMemoryMb >= 5000 || (graphicsMemoryMb >= 3500 && Has(n, "rtx"))) tier = GameSettings.QualityHigh;
            else if (graphicsMemoryMb >= 1900) tier = GameSettings.QualityMedium;
            else tier = GameSettings.QualityLow;

            if (shaderLevel < 45) tier = Mathf.Min(tier, GameSettings.QualityLow);
            if (processorCount <= 4) tier = Mathf.Min(tier, GameSettings.QualityHigh);
            if (processorCount <= 2) tier = Mathf.Min(tier, GameSettings.QualityMedium);
            return tier;
        }

        static bool IsIntegrated(string n)
        {
            if (Has(n, "geforce", "nvidia", "quadro", "radeon rx", "radeon pro")) return false;
            if (n.Contains("intel")) return !Has(n, "arc(tm) a3", "arc(tm) a5", "arc(tm) a7", "arc(tm) b5", "arc a3", "arc a5", "arc a7", "arc b5");
            // "AMD Radeon(TM) Graphics", "Radeon Vega 8 Graphics", "Radeon 780M Graphics"
            return (n.Contains("radeon") && Has(n, "graphics", "vega")) || Has(n, "adreno", "qualcomm", "mali", "powervr");
        }

        static bool Has(string text, params string[] parts)
        {
            for (int i = 0; i < parts.Length; i++) if (text.Contains(parts[i])) return true;
            return false;
        }
    }

    /// <summary>
    /// Runs the game at the right level on every device. Picks one of the four tiers (Low, Medium, High, Ultra: quality
    /// levels with their own URP asset, built by LightingPart), by itself ("Auto", the default) or the player's choice.
    /// On Auto it looks at the hardware first and then at real frame times, and moves one tier down or up when the guess
    /// was clearly wrong. On every tier it lowers the render resolution for a while when the graphics card cannot hold the
    /// target frame rate. Everything that scales with the tier is set here: the PG_LOW_DETAIL shader keyword, camera
    /// anti-aliasing, grass, particle budget and frame rate. One per scene.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    [DisallowMultipleComponent]
    public class QualityApplier : MonoBehaviour
    {
        struct Tier
        {
            public string name;                 // also the name of the quality level
            public bool lowDetail;              // PG_LOW_DETAIL
            public float renderScale, minScale; // of the screen resolution
            public float megapixels;            // never render more than this many million pixels
            public float grassDensity, grassDistance, particles;
            public AntialiasingMode antialiasing;
            public AntialiasingQuality antialiasingQuality;
        }

        static readonly Tier[] Tiers =
        {
            new Tier { name = "Low", lowDetail = true, renderScale = 0.75f, minScale = 0.5f, megapixels = 1.3f,
                grassDensity = 0.3f, grassDistance = 28f, particles = 0.45f,
                antialiasing = AntialiasingMode.None },
            new Tier { name = "Medium", renderScale = 0.9f, minScale = 0.6f, megapixels = 2.1f,
                grassDensity = 0.6f, grassDistance = 45f, particles = 0.7f,
                antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing, antialiasingQuality = AntialiasingQuality.Low },
            new Tier { name = "High", renderScale = 1f, minScale = 0.65f, megapixels = 4.2f,
                grassDensity = 0.85f, grassDistance = 65f, particles = 1f,
                antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing, antialiasingQuality = AntialiasingQuality.Medium },
            new Tier { name = "Ultra", renderScale = 1f, minScale = 0.75f, megapixels = 8.4f,
                grassDensity = 1f, grassDistance = 90f, particles = 1f,
                antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing, antialiasingQuality = AntialiasingQuality.High },
        };

        const string LowDetailKeyword = "PG_LOW_DETAIL";
        const float ScaleStep = 0.05f;
        const float WarmUpSeconds = 3f;          // loading, shader warm-up and the first spawn do not count
        const float WindowSeconds = 0.5f;        // frame times are averaged over this long
        const float TierCheckSeconds = 6f;       // how long Auto watches before it corrects the tier

        // ------------------------------------------------ public ------------------------------------------------

        /// <summary>The tier in use: 0 Low, 1 Medium, 2 High, 3 Ultra.</summary>
        public static int CurrentTier { get; private set; }
        /// <summary>What Auto chose for this device (also while the player has picked another tier).</summary>
        public static int AutoTier { get; private set; }
        /// <summary>Multiply particle counts and emission rates with this (0.45 on Low .. 1 on High and Ultra).</summary>
        public static float ParticleScale { get { return particleScale; } }
        /// <summary>Share of the screen resolution the world is rendered at right now.</summary>
        public static float RenderScale { get; private set; }
        /// <summary>Average frame rate over the last half second.</summary>
        public static float FramesPerSecond { get; private set; }
        /// <summary>Frame rate the dynamic resolution aims for.</summary>
        public static float TargetFps { get; private set; }
        /// <summary>The editor shares the graphics card with its own windows, so its frame times say little: inside the
        /// editor nothing is adapted by measurement unless a test switches this on.</summary>
        public static bool AdaptInEditor;

        public static int TierCount { get { return Tiers.Length; } }
        public static string TierName(int tier) { return Tiers[Mathf.Clamp(tier, 0, Tiers.Length - 1)].name; }
        /// <summary>Render scale of a tier before pixel cap and dynamic resolution (LightingPart writes it into the asset).</summary>
        public static float TierRenderScale(int tier) { return Tiers[Mathf.Clamp(tier, 0, Tiers.Length - 1)].renderScale; }

        static float particleScale = 1f;

        // ------------------------------------------------ state ------------------------------------------------

        static bool initialised;
        static string device = "";
        static int correctionsLeft = 2;           // tier corrections per session, so it can never swing back and forth
        static bool correctedDown;

        UniversalRenderPipelineAsset pipeline;
        int pipelineTier, screenWidth, screenHeight;
        Camera cam;
        bool applying, mobile, gpuTimings;
        float maxScale = 1f, floorScale = 0.5f;
        readonly FrameTiming[] timing = new FrameTiming[1];

        float warmUp, windowTime, gpuSum, cpuSum, calmTime, slowTime, checkTime, checkFrameSum, checkLoadSum, sinceChange, retryIn, retryWait = 6f;
        int windowFrames, gpuFrames, checkWindows;
        float camSearch;

        // ------------------------------------------------ lifecycle ------------------------------------------------

        void Awake()
        {
            mobile = Application.isMobilePlatform || SystemInfo.deviceType == DeviceType.Handheld;
            if (!initialised)
            {
                initialised = true;
                device = SystemInfo.graphicsDeviceName + " / " + SystemInfo.processorType;
                GameSettings s = G.Settings;
                // A tier found by measuring on this very machine is better than a guess.
                AutoTier = s.autoTier >= 0 && s.autoDevice == device ? s.autoTier : DeviceFacts.Read().GuessTier();
            }
            Apply();
        }

        void OnEnable()
        {
            GameEvents.SettingsChanged += HandleSettingsChanged;
            StartMeasuring();
        }

        void OnDisable()
        {
            GameEvents.SettingsChanged -= HandleSettingsChanged;
            RestoreAsset();
        }

        void Start() { SetUpCamera(); }

        void HandleSettingsChanged() { if (!applying) Apply(); }

        // ------------------------------------------------ applying a tier ------------------------------------------------

        void Apply()
        {
            GameSettings s = G.Settings;
            int tier = s.qualityChoice >= 0 ? Mathf.Min(s.qualityChoice, Tiers.Length - 1) : AutoTier;
            Tier t = Tiers[tier];
            bool changed = tier != CurrentTier || pipeline == null;
            CurrentTier = tier;

            if (changed)
            {
                RestoreAsset();
                int level = LevelOf(t.name, tier);
                if (level >= 0 && QualitySettings.GetQualityLevel() != level) QualitySettings.SetQualityLevel(level, true);
                pipeline = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
                if (pipeline == null) pipeline = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
                pipelineTier = tier;
                StartMeasuring();
            }

            if (t.lowDetail) Shader.EnableKeyword(LowDetailKeyword);
            else Shader.DisableKeyword(LowDetailKeyword);

            particleScale = t.particles;
            ApplyGrass(t.grassDensity, t.grassDistance);
            ApplyFrameRate(tier);

            // Resolution limits. Phones and laptops with very dense screens are capped by pixel count, not by a percentage.
            screenWidth = Screen.width;
            screenHeight = Screen.height;
            float pixels = Mathf.Max(1f, screenWidth * (float)screenHeight) / 1000000f;
            float cap = Mathf.Sqrt(t.megapixels / pixels);
            maxScale = Snap(Mathf.Clamp(Mathf.Min(t.renderScale, cap) * s.resolutionScale, 0.35f, 1f));
            floorScale = s.dynamicResolution ? Snap(Mathf.Clamp(Mathf.Min(t.minScale, maxScale * 0.7f), 0.35f, maxScale)) : maxScale;
            SetScale(changed ? maxScale : Mathf.Clamp(RenderScale, floorScale, maxScale));

            SetUpCamera();

            // Older code (weather particles) reads the 0..2 value; tell it when the tier moved.
            int shown = Mathf.Min(tier, GameSettings.QualityHigh);
            if (s.quality != shown)
            {
                s.quality = shown;
                applying = true;
                GameEvents.RaiseSettingsChanged();
                applying = false;
            }
        }

        static int LevelOf(string name, int fallback)
        {
            string[] names = QualitySettings.names;
            for (int i = 0; i < names.Length; i++) if (names[i] == name) return i;
            return names.Length == 0 ? -1 : Mathf.Clamp(fallback, 0, names.Length - 1);
        }

        static void ApplyGrass(float density, float distance)
        {
            // GRASS HOOK: the lead or the grass author connects this once PotionGiant.GrassField exists:
            // GrassField.DensityScale = density; GrassField.MaxDistance = distance;
        }

        void ApplyFrameRate(int tier)
        {
            if (mobile)
            {
                // Screens of phones are always synchronised; without a target Unity stays at 30.
                bool weak = tier == GameSettings.QualityLow && (SystemInfo.systemMemorySize < 3500 || SystemInfo.processorCount < 6);
                TargetFps = weak ? 30f : 60f;
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = (int)TargetFps;
                Screen.sleepTimeout = SleepTimeout.NeverSleep;
            }
            else
            {
                TargetFps = 60f;                       // the resolution is held for 60; faster screens may run faster
                QualitySettings.vSyncCount = 1;        // no tearing
                Application.targetFrameRate = -1;
            }
        }

        void SetUpCamera()
        {
            cam = G.Player.Cam;
            if (cam == null) cam = Camera.main;
            if (cam == null) return;
            Tier t = Tiers[CurrentTier];
            UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
            data.antialiasing = t.antialiasing;
            data.antialiasingQuality = t.antialiasingQuality;
            data.dithering = !t.lowDetail;             // no colour bands in the sky
        }

        // ------------------------------------------------ dynamic resolution ------------------------------------------------

        static float Snap(float v) { return Mathf.Round(v / ScaleStep) * ScaleStep; }

        void SetScale(float scale)
        {
            RenderScale = scale;
            if (pipeline != null && !Mathf.Approximately(pipeline.renderScale, scale)) pipeline.renderScale = scale;
            sinceChange = 0f;
        }

        /// <summary>In the editor the pipeline asset is a file: leave it the way LightingPart wrote it.</summary>
        void RestoreAsset()
        {
            if (pipeline != null) pipeline.renderScale = TierRenderScale(pipelineTier);
            pipeline = null;
        }

        void StartMeasuring()
        {
            warmUp = WarmUpSeconds;
            windowTime = gpuSum = cpuSum = calmTime = slowTime = checkTime = checkFrameSum = checkLoadSum = 0f;
            windowFrames = gpuFrames = checkWindows = 0;
            retryIn = 0f;
            retryWait = 6f;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (cam == null)
            {
                camSearch -= dt;
                if (camSearch <= 0f) { camSearch = 1f; SetUpCamera(); }
            }

            if (Screen.width != screenWidth || Screen.height != screenHeight) Apply();      // window resized, phone turned

            if (!Application.isFocused || dt > 0.5f) { StartMeasuring(); return; }     // in the background, or a loading hitch
            if (warmUp > 0f) { warmUp -= dt; return; }

            windowTime += dt;
            windowFrames++;
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, timing) > 0 && timing[0].gpuFrameTime > 0.05)
            {
                gpuSum += (float)timing[0].gpuFrameTime;
                cpuSum += (float)timing[0].cpuMainThreadFrameTime;
                gpuFrames++;
            }
            if (windowTime < WindowSeconds) return;

            float frameMs = windowTime / windowFrames * 1000f;
            gpuTimings = gpuFrames > windowFrames / 2;
            float gpuMs = gpuTimings ? gpuSum / gpuFrames : 0f, cpuMs = gpuTimings ? cpuSum / gpuFrames : 0f;
            FramesPerSecond = 1000f / Mathf.Max(0.01f, frameMs);
            float span = windowTime;
            windowTime = gpuSum = cpuSum = 0f;
            windowFrames = gpuFrames = 0;

            if (Application.isEditor && !AdaptInEditor) return;
            sinceChange += span;
            if (G.Settings.dynamicResolution) StepResolution(span, frameMs, gpuMs, cpuMs);
            if (G.Settings.qualityChoice < 0) StepTier(span, frameMs, gpuMs, cpuMs);
        }

        /// <summary>
        /// Down quickly (the player feels a slow frame at once), up slowly, always in steps of 5 % and never twice within a
        /// second, so the picture does not pump. With graphics timings the headroom is known; without them (browser, some
        /// phones) it tries a step up now and then and waits longer after every try that did not hold.
        /// </summary>
        void StepResolution(float span, float frameMs, float gpuMs, float cpuMs)
        {
            float budget = 1000f / TargetFps;
            bool slow = frameMs > budget * 1.08f;
            // A slow processor is not helped by fewer pixels.
            bool graphicsBound = gpuMs <= 0f || gpuMs > budget * 0.85f || gpuMs > cpuMs;
            float load = gpuMs > 0f ? gpuMs / budget : frameMs / budget;

            if (slow && graphicsBound)
            {
                slowTime += span;
                calmTime = 0f;
                if (slowTime >= 1f && sinceChange >= 1f && RenderScale > floorScale + 0.01f)
                {
                    // Cost follows the pixel count, the square of the scale. Aim a little below the limit.
                    float wanted = RenderScale * Mathf.Sqrt(0.88f / Mathf.Max(0.9f, load));
                    float next = Mathf.Clamp(Snap(Mathf.Min(wanted, RenderScale - ScaleStep)), Mathf.Max(floorScale, RenderScale - 0.15f), maxScale);
                    if (sinceChange < 8f) retryWait = Mathf.Min(retryWait * 2f, 120f);     // the last step up did not hold
                    retryIn = retryWait;
                    slowTime = 0f;
                    SetScale(next);
                }
                return;
            }

            slowTime = 0f;
            if (RenderScale >= maxScale - 0.01f) { calmTime = 0f; return; }
            calmTime += span;
            retryIn -= span;
            float after = (RenderScale + ScaleStep) / RenderScale;
            bool known = gpuMs > 0f && load * after * after < 0.82f && calmTime >= 2.5f;
            // Also with timings: a laptop that clocks its graphics card down looks busier than it is.
            bool attempt = frameMs < budget * 1.03f && calmTime >= 5f && retryIn <= 0f;
            if (!known && !attempt) return;
            calmTime = 0f;
            SetScale(Mathf.Min(maxScale, RenderScale + ScaleStep));
        }

        // ------------------------------------------------ correcting the tier ------------------------------------------------

        /// <summary>Auto only: after a few seconds of real frames, one tier down when far too slow, one up when bored.</summary>
        void StepTier(float span, float frameMs, float gpuMs, float cpuMs)
        {
            if (correctionsLeft <= 0) return;
            checkTime += span;
            checkWindows++;
            checkFrameSum += frameMs;
            checkLoadSum += Mathf.Max(gpuMs, cpuMs);
            if (checkTime < TierCheckSeconds) return;

            float budget = 1000f / TargetFps;
            float averageFrame = checkFrameSum / checkWindows, averageLoad = checkLoadSum / checkWindows;
            bool resolutionExhausted = RenderScale <= floorScale + 0.01f || !G.Settings.dynamicResolution;
            bool far = averageFrame > budget * 1.35f, bit = averageFrame > budget * 1.12f;

            int step = 0;
            if (CurrentTier > 0 && (far || (bit && resolutionExhausted))) step = -1;
            else if (gpuTimings && !correctedDown && CurrentTier < Tiers.Length - 1 && averageLoad < budget * 0.34f
                     && RenderScale >= maxScale - 0.01f && !(mobile && CurrentTier >= GameSettings.QualityHigh)) step = 1;

            if (step == 0)
            {
                // Right enough. Remember it for the next start and keep watching for trouble.
                Remember();
                checkTime = checkFrameSum = checkLoadSum = 0f;
                checkWindows = 0;
                return;
            }
            // Switching takes a moment: never in the middle of a disaster.
            if (G.Flow.Phase == RunPhase.Wave) return;

            correctionsLeft--;
            if (step < 0) correctedDown = true;
            AutoTier = CurrentTier + step;
            Debug.Log("[PG] Quality: " + TierName(CurrentTier) + " -> " + TierName(AutoTier) + " after measuring "
                + averageFrame.ToString("F1") + " ms per frame (" + averageLoad.ToString("F1") + " ms busy)");
            Remember();
            Apply();
            applying = true;
            GameEvents.RaiseSettingsChanged();       // an open settings screen shows the new tier
            applying = false;
        }

        static void Remember()
        {
            GameSettings s = G.Settings;
            if (s.autoTier == AutoTier && s.autoDevice == device) return;
            s.autoTier = AutoTier;
            s.autoDevice = device;
            SaveSystem.Save();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            initialised = false;
            correctionsLeft = 2;
            correctedDown = false;
            CurrentTier = AutoTier = GameSettings.QualityHigh;
            particleScale = 1f;
            RenderScale = 1f;
            FramesPerSecond = 0f;
            TargetFps = 60f;
        }
    }
}
