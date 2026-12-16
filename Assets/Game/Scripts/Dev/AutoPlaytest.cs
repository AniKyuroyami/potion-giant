#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PotionGiant.Dev
{
    /// <summary>
    /// Dev only: the automated play-mode smoke test. Nothing in the game references this class; the editor-side
    /// PlaytestRunner adds it to a DontDestroyOnLoad object when play mode starts with the playtest flag set.
    /// It drives the whole game through the shared contract only (G.*, GameEvents, Hazards, Disaster, Refuge,
    /// MapObject, RegionMap, uGUI) and writes PASS / FAIL lines through PlaytestReport.
    /// Order: 1 main menu, 2 game scene checks, 3 every potion at a safe and a deadly spot (with 8, the performance
    /// samples), 4 weather, 5 a natural run to the cash-out and the end screen, 6 pause, 7 quit to the menu.
    /// Screenshots are taken along the way into Temp/AgentBridge/shots.
    /// This file: lifecycle, event bookkeeping, shared helpers, steps 1 and 2. AutoPlaytestSteps.cs: 3, 4, 6, 7 and
    /// the performance samples. AutoPlaytestRun.cs: 5. AutoPlaytestTools.cs: places, buttons, screenshots, reset checks.
    /// </summary>
    [DisallowMultipleComponent]
    public partial class AutoPlaytest : MonoBehaviour
    {
        // ---- read by the editor runner ----
        public static bool Finished;
        public static string CurrentStep = "";

        const float Tolerance = 5f;           // HP a "safe" spot may cost over a whole disaster
        const float ConfirmDamage = 10f;      // HP that proves a "deadly" spot (or death)
        const float ScriptedTimeScale = 4f;
        const float WeatherTimeScale = 8f;
        const float RunTimeScale = 6f;
        // Soft budgets in seconds since the driver started: later steps are skipped (as FAIL "not run") rather than
        // letting the runner's hard 420 s timeout cut the report off.
        const float BudgetPotions = 285f;
        const float BudgetWeather = 318f;
        const float BudgetRun = 350f;

        static readonly int KindCount = Enum.GetValues(typeof(DamageKind)).Length;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        float startedAt;
        bool handlerFaultReported;

        // ---- time scale ----
        float desiredTimeScale = 1f;
        bool enforceTimeScale;
        int timeScaleFixes;
        bool pauseExpected;             // only step 6 pauses the game on purpose
        int outsidePauses;

        // ---- waits ----
        bool waitOk;
        float waitTook;

        // ---- the throw this test asked for, and the natural ones it keeps out of the way ----
        bool policing;                  // end every disaster that is not the one under test, one frame after it starts
        bool lockClear;                 // keep the weather Clear while scripted tests run
        float nextWeatherCheck;
        bool expecting;
        PotionType pendingType;
        PotionThrow myThrow;
        Disaster myDisaster;
        bool myLaunched, myLanded;
        bool throwOk, landOk;
        float landWaited;
        readonly List<Disaster> toEnd = new List<Disaster>(8);
        int foreignEnded;
        int foreignMask;                // bit per PotionType ended since the last BeginWindow

        // ---- damage window ----
        readonly float[] damageByKind = new float[32];
        int damageEvents;
        bool winDied;
        DamageKind winKilledBy;
        float winStartHealth, winMinHealth;
        float winStartGameTime, winFirstDamageAfter;

        // ---- global event counters ----
        readonly List<string> phaseLog = new List<string>(64);
        int seq;
        int runResets, runStarts, deaths, revives, subtitles, toasts;
        bool runResetSeen, runStartedSeen;

        // ---- parking ----
        Vector3 parkedAt, lastParkFeet;
        float lastParkYaw;
        bool parkOk;

        // ---- step 2 baselines ----
        ParticleSystem[] particleSystems = new ParticleSystem[0];
        int initialMapObjects = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Finished = false;
            CurrentStep = "";
        }

        float Elapsed { get { return Time.realtimeSinceStartup - startedAt; } }

        // ====================================================================================================
        //  lifecycle
        // ====================================================================================================

        void Awake()
        {
            Finished = false;
            DontDestroyOnLoad(gameObject);
            PlaytestReport.BeginCapture();
            startedAt = Time.realtimeSinceStartup;
        }

        void OnEnable()
        {
            GameEvents.PhaseChanged += OnPhaseChanged;
            GameEvents.RunStarted += OnRunStarted;
            GameEvents.RunReset += OnRunReset;
            GameEvents.WaveStarted += OnWaveStarted;
            GameEvents.WaveSurvived += OnWaveSurvived;
            GameEvents.PotionTell += OnPotionTell;
            GameEvents.PotionLaunched += OnPotionLaunched;
            GameEvents.PotionLanded += OnPotionLanded;
            GameEvents.PotionSurvived += OnPotionSurvived;
            GameEvents.RunEnded += OnRunEnded;
            GameEvents.CashOutOffered += OnCashOutOffered;
            GameEvents.CashOutClosed += OnCashOutClosed;
            GameEvents.DisasterStarted += OnDisasterStarted;
            GameEvents.DisasterEnded += OnDisasterEnded;
            GameEvents.PlayerDamaged += OnPlayerDamaged;
            GameEvents.PlayerDied += OnPlayerDied;
            GameEvents.PlayerRevived += OnPlayerRevived;
            GameEvents.CoinsAwarded += OnCoinsAwarded;
            GameEvents.Subtitle += OnSubtitle;
            GameEvents.Toast += OnToast;
        }

        void OnDisable()
        {
            GameEvents.PhaseChanged -= OnPhaseChanged;
            GameEvents.RunStarted -= OnRunStarted;
            GameEvents.RunReset -= OnRunReset;
            GameEvents.WaveStarted -= OnWaveStarted;
            GameEvents.WaveSurvived -= OnWaveSurvived;
            GameEvents.PotionTell -= OnPotionTell;
            GameEvents.PotionLaunched -= OnPotionLaunched;
            GameEvents.PotionLanded -= OnPotionLanded;
            GameEvents.PotionSurvived -= OnPotionSurvived;
            GameEvents.RunEnded -= OnRunEnded;
            GameEvents.CashOutOffered -= OnCashOutOffered;
            GameEvents.CashOutClosed -= OnCashOutClosed;
            GameEvents.DisasterStarted -= OnDisasterStarted;
            GameEvents.DisasterEnded -= OnDisasterEnded;
            GameEvents.PlayerDamaged -= OnPlayerDamaged;
            GameEvents.PlayerDied -= OnPlayerDied;
            GameEvents.PlayerRevived -= OnPlayerRevived;
            GameEvents.CoinsAwarded -= OnCoinsAwarded;
            GameEvents.Subtitle -= OnSubtitle;
            GameEvents.Toast -= OnToast;
        }

        void OnDestroy()
        {
            if (shotTexture != null) Destroy(shotTexture);
        }

        IEnumerator Start()
        {
            Application.runInBackground = true;
            yield return RunSafe("1. Main menu", StepMenu());
            if (InGameScene())
            {
                yield return RunSafe("2. Game scene", StepGameScene());
                yield return RunSafe("3. Potions: safe spot, deadly spot, reset  (8. performance sampled inside)", StepPotions());
                yield return RunSafe("4. Weather", StepWeather());
                yield return RunSafe("5. Run loop", StepRunLoop());
                yield return RunSafe("6. Pause", StepPause());
                yield return RunSafe("7. Quit to the menu", StepQuit());
            }
            else
            {
                PlaytestReport.Section("2-7 skipped");
                PlaytestReport.Fail("the Game scene never loaded (active scene '" + SceneManager.GetActiveScene().name + "'): steps 2 to 7 were not run");
            }
            Conclude();
        }

        void Update()
        {
            if (!pauseExpected && G.Flow.Paused) ResumeFromOutside();

            if (enforceTimeScale && !G.Flow.Paused && !Mathf.Approximately(Time.timeScale, desiredTimeScale))
            {
                Time.timeScale = desiredTimeScale;
                timeScaleFixes++;
            }

            if (toEnd.Count > 0)
            {
                for (int i = 0; i < toEnd.Count; i++)
                {
                    Disaster d = toEnd[i];
                    if (d == null || !d.Running || !policing || IsMine(d)) continue;
                    foreignEnded++;
                    foreignMask |= 1 << (int)d.Type;
                    try { d.End(); }
                    catch (Exception e) { Debug.LogException(e); }
                }
                toEnd.Clear();
            }

            if (lockClear && Time.unscaledTime >= nextWeatherCheck)
            {
                nextWeatherCheck = Time.unscaledTime + 1f;
                if (G.Weather.Current != WeatherKind.Clear) G.Weather.Force(WeatherKind.Clear);
            }
        }

        /// <summary>Somebody at the keyboard paused the game: go on, or every wait from here on would time out.</summary>
        void ResumeFromOutside()
        {
            outsidePauses++;
            Button resume = FindButton("resume");
            if (resume != null && resume.gameObject.activeInHierarchy) resume.onClick.Invoke();   // closes the pause screen too
            if (G.Flow.Paused) G.Flow.SetPaused(false);
            if (outsidePauses == 1) PlaytestReport.Info("the game was paused from outside the test (Esc?); resuming it");
        }

        void Conclude()
        {
            CurrentStep = "finishing";
            enforceTimeScale = false;
            policing = false;
            lockClear = false;
            try
            {
                if (G.Flow.Paused) G.Flow.SetPaused(false);
            }
            catch (Exception e) { Debug.LogException(e); }
            Time.timeScale = 1f;

            PlaytestReport.Section("Totals");
            int written = 0;
            for (int i = 0; i < shotFiles.Count; i++) if (File.Exists(shotFiles[i])) written++;
            PlaytestReport.Info("screenshots: " + shotFiles.Count + " requested, " + written + " Game-view PNGs on disk, " + camShots +
                " camera fallbacks (*_cam.png) in " + PlaytestReport.ShotsDir +
                (written == 0 && shotFiles.Count > 0 ? "  - no Game-view PNGs: the Game view was hidden, so frame times above exclude its rendering" : ""));
            PlaytestReport.Info("events seen: " + runStarts + " RunStarted, " + runResets + " RunReset, " + deaths + " PlayerDied, " + revives +
                " PlayerRevived, " + subtitles + " subtitles, " + toasts + " toasts; natural disasters ended by the harness: " + foreignEnded +
                "; time scale re-applied " + timeScaleFixes + " times, paused from outside " + outsidePauses + " times");
            PlaytestReport.Info("phase log: " + string.Join(" > ", phaseLog.ToArray()));
            PlaytestReport.Info("driver finished after " + F(Elapsed) + " s: " + PlaytestReport.Passed + " passed, " + PlaytestReport.Failed +
                " failed, " + PlaytestReport.Warned + " inconclusive");
            try { File.WriteAllText(PlaytestReport.DonePath, DateTime.Now.ToString("o")); } catch { }
            Finished = true;
        }

        // ====================================================================================================
        //  coroutine plumbing: every step runs through RunSafe so an exception in the harness becomes a FAIL
        //  line and the next step still runs. Nested IEnumerators are flattened here, never handed to Unity.
        // ====================================================================================================

        IEnumerator RunSafe(string title, IEnumerator root)
        {
            PlaytestReport.Section(title);
            CurrentStep = title;
            var stack = new Stack<IEnumerator>(6);
            stack.Push(root);
            while (stack.Count > 0)
            {
                IEnumerator top = stack.Peek();
                bool moved = false, aborted = false;
                object current = null;
                try
                {
                    moved = top.MoveNext();
                    if (moved) current = top.Current;
                }
                catch (Exception e)
                {
                    aborted = true;
                    PlaytestReport.Fail("step '" + title + "' aborted: the test harness threw " + e.GetType().Name + ": " + e.Message +
                        "  " + FirstStackLine(e));
                }
                if (aborted) yield break;
                if (!moved) { stack.Pop(); continue; }
                var nested = current as IEnumerator;
                if (nested != null) { stack.Push(nested); continue; }
                yield return current;
            }
        }

        static string FirstStackLine(Exception e)
        {
            string s = e.StackTrace;
            if (string.IsNullOrEmpty(s)) return "";
            int nl = s.IndexOf('\n');
            return (nl > 0 ? s.Substring(0, nl) : s).Trim();
        }

        /// <summary>Unscaled seconds. A long hitch counts as at most 0.25 s so a slow frame cannot eat a timeout.</summary>
        static float RealDt { get { return Mathf.Min(Time.unscaledDeltaTime, 0.25f); } }

        IEnumerator WaitReal(float seconds)
        {
            float t = 0f;
            while (t < seconds)
            {
                yield return null;
                t += RealDt;
            }
        }

        /// <summary>Scaled (game) seconds, given up after three times the expected real time.</summary>
        IEnumerator WaitGame(float gameSeconds)
        {
            float t = 0f, real = 0f;
            float cap = gameSeconds / Mathf.Max(0.05f, desiredTimeScale) * 3f + 2f;
            while (t < gameSeconds && real < cap)
            {
                yield return null;
                t += Time.deltaTime;
                real += RealDt;
            }
        }

        /// <summary>Polls a condition every frame; sets waitOk and waitTook (unscaled seconds).</summary>
        IEnumerator WaitFor(Func<bool> condition, float timeoutReal)
        {
            float t = 0f;
            waitOk = false;
            while (true)
            {
                if (condition()) { waitOk = true; break; }
                if (t >= timeoutReal) break;
                yield return null;
                t += RealDt;
            }
            waitTook = t;
        }

        IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        void SetTimeScale(float scale)
        {
            desiredTimeScale = scale;
            enforceTimeScale = !Mathf.Approximately(scale, 1f);   // at x1 the game owns Time.timeScale again
            if (!G.Flow.Paused) Time.timeScale = scale;
        }

        static string F(float v) { return v.ToString("F1", Inv); }
        static string F2(float v) { return v.ToString("F2", Inv); }
        static string V(Vector3 p) { return "(" + p.x.ToString("F1", Inv) + ", " + p.y.ToString("F1", Inv) + ", " + p.z.ToString("F1", Inv) + ")"; }
        static string Label(PotionType t) { return PotionCatalog.DisasterName(t) + " (" + t + ")"; }
        static bool InGameScene() { return SceneManager.GetActiveScene().name == G.GameScene; }

        static float FlatDist(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>Heading in degrees (0 = +Z, clockwise) from one point towards another.</summary>
        static float YawTowards(Vector3 from, Vector3 to)
        {
            float dx = to.x - from.x, dz = to.z - from.z;
            if (dx * dx + dz * dz < 0.0001f) return 0f;
            return Mathf.Atan2(dx, dz) * Mathf.Rad2Deg;
        }

        // ====================================================================================================
        //  event bookkeeping. Handlers run inside other systems' Raise calls, so they must never throw.
        // ====================================================================================================

        void HandlerFault(string where, Exception e)
        {
            if (handlerFaultReported) return;
            handlerFaultReported = true;
            PlaytestReport.Fail("test harness event handler " + where + " threw " + e.GetType().Name + ": " + e.Message);
        }

        void OnPhaseChanged(RunPhase p)
        {
            seq++;
            if (phaseLog.Count < 80) phaseLog.Add(p.ToString());
            if (logRun) RunLog("PhaseChanged " + p);
        }

        void OnRunStarted() { seq++; runStarts++; runStartedSeen = true; if (logRun) RunLog("RunStarted"); }
        void OnRunReset() { seq++; runResets++; runResetSeen = true; }
        void OnPlayerRevived() { seq++; revives++; }
        void OnSubtitle(string text, float seconds) { subtitles++; }
        void OnToast(string text) { toasts++; }

        void OnPotionTell(PotionThrow t)
        {
            try
            {
                seq++;
                if (t == null) return;
                if (expecting && myThrow == null && t.type == pendingType) myThrow = t;
                if (logRun) RunTell(t);
            }
            catch (Exception e) { HandlerFault("PotionTell", e); }
        }

        void OnPotionLaunched(PotionThrow t)
        {
            try
            {
                seq++;
                if (t == null) return;
                if (expecting && myThrow == null && t.type == pendingType) myThrow = t;
                if (IsMineThrow(t)) myLaunched = true;
                if (logRun) RunRecord(t).launch = seq;
            }
            catch (Exception e) { HandlerFault("PotionLaunched", e); }
        }

        void OnPotionLanded(PotionThrow t)
        {
            try
            {
                seq++;
                if (t == null) return;
                if (expecting && myThrow == null && t.type == pendingType) myThrow = t;
                if (IsMineThrow(t)) { myLaunched = true; myLanded = true; }
                if (logRun) RunRecord(t).land = seq;
            }
            catch (Exception e) { HandlerFault("PotionLanded", e); }
        }

        void OnDisasterStarted(Disaster d)
        {
            try
            {
                seq++;
                if (d == null) return;
                if (expecting && myThrow == null && myDisaster == null && d.Type == pendingType)
                {
                    myThrow = d.Throw;      // the flow skipped the tell events: adopt the disaster itself
                    myDisaster = d;
                    myLaunched = true;
                    myLanded = true;
                }
                if (IsMine(d)) { myDisaster = d; myLanded = true; }
                else if (policing) toEnd.Add(d);
                if (logRun && d.Throw != null) RunRecord(d.Throw).started = seq;
            }
            catch (Exception e) { HandlerFault("DisasterStarted", e); }
        }

        void OnDisasterEnded(Disaster d)
        {
            try
            {
                seq++;
                if (logRun && d != null && d.Throw != null) RunRecord(d.Throw).ended = seq;
            }
            catch (Exception e) { HandlerFault("DisasterEnded", e); }
        }

        void OnPlayerDamaged(DamageInfo info)
        {
            seq++;
            int k = (int)info.kind;
            if (k >= 0 && k < damageByKind.Length) damageByKind[k] += info.amount;
            if (damageEvents == 0) winFirstDamageAfter = Time.time - winStartGameTime;
            damageEvents++;
        }

        void OnPlayerDied(DamageInfo info)
        {
            seq++;
            deaths++;
            winDied = true;
            winKilledBy = info.kind;
            if (logRun) { runDiedSeq = seq; RunLog("PlayerDied " + info.kind); }
        }

        bool IsMineThrow(PotionThrow t)
        {
            if (t == null || myThrow == null) return false;
            return ReferenceEquals(t, myThrow) || (t.id == myThrow.id && t.id != 0 && t.type == myThrow.type);
        }

        bool IsMine(Disaster d)
        {
            if (d == null) return false;
            if (myThrow != null) return IsMineThrow(d.Throw);
            return myDisaster == d && myDisaster != null;
        }

        // ---- damage window ----

        void BeginWindow()
        {
            Array.Clear(damageByKind, 0, damageByKind.Length);
            damageEvents = 0;
            winDied = false;
            winStartHealth = G.Player.Health;
            winMinHealth = winStartHealth;
            winStartGameTime = Time.time;
            winFirstDamageAfter = -1f;
            foreignMask = 0;
        }

        void TrackHealth()
        {
            float h = G.Player.Health;
            if (h < winMinHealth) winMinHealth = h;
        }

        /// <summary>Damage that counts against the spot under test: the potion's own kinds plus unattributed kinds.</summary>
        static bool IsRelevant(DamageKind kind, PotionType type)
        {
            switch (kind)
            {
                case DamageKind.Other:
                case DamageKind.PotionPool:
                    return true;
                case DamageKind.Crush:
                case DamageKind.Fissure:
                case DamageKind.Boulder:
                    return type == PotionType.Purple;
                default:
                    return DamageInfo.PotionOf(kind) == type;
            }
        }

        float RelevantDamage(PotionType type)
        {
            float sum = 0f;
            for (int k = 0; k < KindCount && k < damageByKind.Length; k++)
                if (IsRelevant((DamageKind)k, type)) sum += damageByKind[k];
            return sum;
        }

        float TotalDamage()
        {
            float sum = 0f;
            for (int k = 0; k < damageByKind.Length; k++) sum += damageByKind[k];
            return sum;
        }

        string DamageSummary()
        {
            float total = TotalDamage();
            if (total <= 0f) return "no damage";
            var sb = new StringBuilder(64);
            sb.Append("damage ").Append(F(total)).Append(" HP [");
            bool first = true;
            for (int k = 0; k < KindCount && k < damageByKind.Length; k++)
            {
                if (damageByKind[k] <= 0f) continue;
                if (!first) sb.Append(", ");
                first = false;
                sb.Append((DamageKind)k).Append(' ').Append(F(damageByKind[k]));
            }
            sb.Append(']');
            return sb.ToString();
        }

        string ForeignNote()
        {
            if (foreignMask == 0) return "";
            var sb = new StringBuilder(48);
            sb.Append("; natural potions ended meanwhile:");
            for (int i = 0; i < PotionCatalog.Count; i++)
                if ((foreignMask & (1 << i)) != 0) sb.Append(' ').Append((PotionType)i);
            return sb.ToString();
        }

        // ====================================================================================================
        //  1. main menu
        // ====================================================================================================

        IEnumerator StepMenu()
        {
            yield return WaitReal(1.5f);

            Scene scene = SceneManager.GetActiveScene();
            PlaytestReport.Check(scene.name == G.MenuScene, "menu: the active scene is '" + scene.name + "' (expected " + G.MenuScene + ")");
            Canvas[] canvases = FindObjectsByType<Canvas>(FindObjectsSortMode.None);
            PlaytestReport.Check(canvases.Length > 0, "menu: a Canvas exists (" + canvases.Length + " active)");
            Camera[] cameras = FindObjectsByType<Camera>(FindObjectsSortMode.None);
            PlaytestReport.Check(cameras.Length > 0, "menu: a Camera exists (" + cameras.Length + " active, Camera.main " +
                (Camera.main != null ? "'" + Camera.main.name + "'" : "is null") + ")");
            PlaytestReport.Check(!(G.Audio is NullAudio), "menu: G.Audio is a real audio service (" + G.Audio.GetType().Name + ")");
            PlaytestReport.Check(EventSystem.current != null, "menu: an EventSystem is active (needed for every click)");
            PlaytestReport.Info("menu: G.Progress is " + G.Progress.GetType().Name + ", coins " + G.Progress.Coins + ", level " + G.Progress.Level +
                ", best wave " + SaveSystem.Data.bestWave + ", unlockEverything " + G.Settings.unlockEverything + ", save file " + SaveSystem.FilePath);

            yield return Shot("menu");

            PlaytestReport.Info("menu buttons: " + ButtonList());
            Button play = FindButton("play");
            if (play == null)
            {
                PlaytestReport.Fail("menu: no Button whose child Text says 'Play'");
            }
            else
            {
                bool usable = play.isActiveAndEnabled && play.IsInteractable();
                PlaytestReport.Check(usable, "menu: the Play button '" + play.name + "' is active and interactable");
                play.onClick.Invoke();
            }

            yield return WaitFor(InGameScene, 15f);
            if (!PlaytestReport.Check(waitOk, "menu: Play loads the '" + G.GameScene + "' scene" + (waitOk ? " (" + F(waitTook) + " s)" : " - still in '" +
                SceneManager.GetActiveScene().name + "' after 15 s")))
            {
                // Keep going so the rest of the game still gets tested.
                SceneManager.LoadScene(G.GameScene);
                yield return WaitFor(InGameScene, 15f);
                PlaytestReport.Info("fallback: SceneManager.LoadScene(\"" + G.GameScene + "\") " + (waitOk ? "worked" : "did not load it either"));
            }
        }

        // ====================================================================================================
        //  2. game scene
        // ====================================================================================================

        IEnumerator StepGameScene()
        {
            // The first frames of the scene: let Awake / Start run, then look at what the game did by itself.
            yield return WaitFor(() => G.Player.Exists && !(G.Flow is NullFlow) && G.Flow.Phase != RunPhase.Idle, 5f);
            RunPhase firstPhase = G.Flow.Phase;
            float countdownLeft = G.Flow.PhaseTimeLeft;
            Vector3 spawn = G.Player.Position;
            Vector3 spawnForward = G.Player.Forward;

            particleSystems = FindObjectsByType<ParticleSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            initialMapObjects = MapObject.All.Count;

            PlaytestReport.Check(G.Player.Exists, "game: G.Player exists (" + G.Player.GetType().Name + ")");
            PlaytestReport.Check(!(G.Flow is NullFlow), "game: G.Flow is a real game flow (" + G.Flow.GetType().Name + ")");
            PlaytestReport.Check(!(G.Weather is NullWeather), "game: G.Weather is a real weather system (" + G.Weather.GetType().Name + ")");
            PlaytestReport.Check(!(G.Progress is NullProgression), "game: G.Progress is a real progression (" + G.Progress.GetType().Name + ")");
            PlaytestReport.Check(!(G.Audio is NullAudio), "game: G.Audio is a real audio service (" + G.Audio.GetType().Name + ")");
            PlaytestReport.Check(MapObject.All.Count > 300, "game: MapObject.All.Count > 300 (is " + MapObject.All.Count + ")");

            int lookouts = 0, shelters = 0, clearings = 0, beacons = 0;
            for (int i = 0; i < Refuge.All.Count; i++)
            {
                Refuge r = Refuge.All[i];
                if (r == null) continue;
                if (r.kind == RefugeKind.Lookout) lookouts++;
                else if (r.kind == RefugeKind.Shelter) shelters++;
                else if (r.kind == RefugeKind.Clearing) clearings++;
                if (r.beacon != null) beacons++;
            }
            PlaytestReport.Check(Refuge.All.Count == 28, "game: Refuge.All.Count == 28 (is " + Refuge.All.Count + ": " + lookouts + " lookouts, " +
                shelters + " shelters, " + clearings + " stone circles; " + beacons + " have a beacon)");
            string refugeProblems = RefugeProblems();
            PlaytestReport.Check(refugeProblems.Length == 0, "game: every refuge standPoint is sane" + (refugeProblems.Length == 0
                ? " (near its object; lookout decks above the " + F(RegionMap.FloodTop) + " m flood line)" : ": " + refugeProblems));
            PlaytestReport.Check(RegionMap.HasHeightData, "game: RegionMap.HasHeightData (baked ground heights loaded)");

            var missing = new StringBuilder();
            for (int i = 0; i < PotionCatalog.Count; i++)
                if (Disaster.Get((PotionType)i) == null) missing.Append(' ').Append((PotionType)i);
            PlaytestReport.Check(missing.Length == 0, "game: all " + PotionCatalog.Count + " Disaster.Get(type) are registered" +
                (missing.Length == 0 ? "" : " - missing:" + missing));

            GameDatabase db = GameDatabase.Active;
            int potionDefs = 0, weatherDefs = 0;
            if (db != null)
            {
                for (int i = 0; i < PotionCatalog.Count; i++) if (db.Potion((PotionType)i) != null) potionDefs++;
                for (int i = 0; i < 6; i++) if (db.Weather((WeatherKind)i) != null) weatherDefs++;
            }
            PlaytestReport.Check(db != null && potionDefs == PotionCatalog.Count && weatherDefs == 6, "game: GameDatabase.Active has " +
                (db == null ? "NOT been set" : potionDefs + "/" + PotionCatalog.Count + " potion definitions and " + weatherDefs + "/6 weather states"));

            float r0 = RegionMap.Radius(spawn);
            PlaytestReport.Check(r0 >= RegionMap.PitRadius && r0 <= RegionMap.RoadOuter && spawn.y >= 4.5f && spawn.y <= 7.5f,
                "game: the player spawns on the ring road (radius " + F(r0) + " m, expected 22..31; y " + F(spawn.y) + ", expected about 5..7)");
            Vector3 toGiant = new Vector3(-spawn.x, 0f, -spawn.z).normalized;
            float facing = Vector3.Dot(spawnForward, toGiant);
            PlaytestReport.Check(facing > 0.7f, "game: the player spawns facing the giant (forward . toGiant = " + F2(facing) + ")");
            PlaytestReport.Check(G.Player.Cam != null, "game: G.Player.Cam is set");
            PlaytestReport.Check(G.Player.IsAlive && G.Player.Health >= G.Player.MaxHealth - 0.5f && G.Player.MaxHealth > 0f,
                "game: the player starts alive at full health (" + F(G.Player.Health) + "/" + F(G.Player.MaxHealth) + ")");

            yield return WaitFor(() => G.Player.IsGrounded, 2f);
            PlaytestReport.Check(waitOk, "game: the player is grounded within 2 s" + (waitOk ? " (" + F(waitTook) + " s)" : " - still airborne at " + V(G.Player.Position)));

            PlaytestReport.Check(firstPhase == RunPhase.Countdown, "game: the run starts by itself in Countdown (phase " + firstPhase + ", " +
                F(countdownLeft) + " s left, wave " + G.Flow.Wave + ")");

            int unlocked = 0;
            for (int i = 0; i < PotionCatalog.Count; i++) if (G.Progress.IsUnlocked((PotionType)i)) unlocked++;
            PlaytestReport.Info("game: " + unlocked + "/" + PotionCatalog.Count + " potions unlocked, level " + G.Progress.Level + "/" + G.Progress.MaxLevel +
                ", weather " + G.Weather.Current + " (visibility " + F(G.Weather.Mods.visibility) + " m), quality " + G.Settings.quality +
                ", " + particleSystems.Length + " ParticleSystems cached, timeScale " + F(Time.timeScale));

            yield return Shot("spawn");
        }

        string RefugeProblems()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < Refuge.All.Count; i++)
            {
                Refuge r = Refuge.All[i];
                if (r == null) continue;
                Vector3 sp = r.standPoint;
                string problem = null;
                if (sp == Vector3.zero) problem = "standPoint not set";
                else if (FlatDist(sp, r.transform.position) > 14f) problem = "standPoint " + F(FlatDist(sp, r.transform.position)) + " m from its object";
                else if (r.kind == RefugeKind.Lookout && sp.y < RegionMap.FloodTop + 0.5f) problem = "deck at y " + F(sp.y) + ", not above the flood";
                else if (r.kind != RefugeKind.Lookout && Mathf.Abs(sp.y - RegionMap.GroundHeight(sp)) > 3f)
                    problem = "standPoint y " + F(sp.y) + " but the ground there is " + F(RegionMap.GroundHeight(sp));
                if (problem != null) sb.Append(" [").Append(r.name).Append(": ").Append(problem).Append(']');
            }
            return sb.ToString();
        }
    }
}
#endif
