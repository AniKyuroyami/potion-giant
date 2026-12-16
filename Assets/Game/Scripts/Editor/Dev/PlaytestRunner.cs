using System;
using System.Globalization;
using System.IO;
using System.Text;
using PotionGiant.Dev;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PotionGiant.EditorTools
{
    /// <summary>
    /// Dev tool: runs the automated play-mode smoke test (PotionGiant.Dev.AutoPlaytest) without a human.
    ///   bridge.sh 60 call PotionGiant.EditorTools.PlaytestRunner.Run       -> "started" (returns at once)
    ///   bridge.sh 30 call PotionGiant.EditorTools.PlaytestRunner.Status    -> "running", "done" or "idle"
    ///   bridge.sh 30 call PotionGiant.EditorTools.PlaytestRunner.Progress  -> the last lines written so far
    ///   bridge.sh 30 call PotionGiant.EditorTools.PlaytestRunner.Abort     -> stops a run early, the report is still written
    /// The report is Temp/AgentBridge/playtest_report.txt, written once play mode has ended. Its last line is
    /// "PLAYTEST RESULT: n passed, m failed, e errors logged". Play mode is cut off after 420 s.
    ///
    /// The state lives in SessionState because entering play mode reloads the domain. The user's save file is never
    /// touched: while a test runs, SaveSystem points at Temp/AgentBridge/playtest_save.json.
    /// </summary>
    [InitializeOnLoad]
    public static class PlaytestRunner
    {
        const double TimeoutSeconds = 420.0;        // from entering play mode
        const double StartTimeoutSeconds = 120.0;   // from Run() to entering play mode (includes the domain reload)

        const string StateKey = "PG.Playtest.State";
        const string SinceKey = "PG.Playtest.Since";
        const string StateStarting = "starting";    // Run was called, play mode not entered yet
        const string StateRunning = "running";      // the driver is in the scene
        const string StateStopping = "stopping";    // leaving play mode, the report is written after that
        const string StateDone = "done";

        static string state;                        // cached copy of SessionState, refreshed on every domain load
        static double since;                        // seconds (UTC clock) at which the current state began
        static bool driverInThisDomain;
        static int unpaused;

        static PlaytestRunner()
        {
            state = SessionState.GetString(StateKey, "");
            double.TryParse(SessionState.GetString(SinceKey, "0"), NumberStyles.Float, CultureInfo.InvariantCulture, out since);
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.update += Tick;
            // This runs after the domain reload and before the first scene object wakes up.
            if (state == StateStarting && EditorApplication.isPlayingOrWillChangePlaymode) PrepareDomain();
        }

        // ------------------------------------------------ commands ------------------------------------------------

        /// <summary>Starts the test and returns immediately: "started", or "ERROR ..." with the reason it was refused.</summary>
        public static string Run()
        {
            if (Active) return "ERROR a playtest is already running";
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "ERROR the editor is in play mode; stop it first";
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return "ERROR the editor is compiling or importing; try again when it is done";
            if (EditorUtility.scriptCompilationFailed) return "ERROR the scripts have compile errors, play mode cannot start";
            if (!File.Exists(SceneBuilder.MenuScenePath)) return "ERROR " + SceneBuilder.MenuScenePath + " does not exist; run SceneBuilder.BuildAll first";

            string unsaved = SaveOpenScenes();
            if (unsaved.Length > 0) return "ERROR " + unsaved;

            try
            {
                Directory.CreateDirectory(PlaytestReport.Dir);
                File.Delete(PlaytestReport.ProgressPath);
                File.Delete(PlaytestReport.ReportPath);
                File.Delete(PlaytestReport.DonePath);
                File.Delete(PlaytestReport.SavePath);
            }
            catch (Exception e) { return "ERROR could not clear the previous report: " + e.Message; }

            EditorSceneManager.OpenScene(SceneBuilder.MenuScenePath, OpenSceneMode.Single);
            PlaytestReport.EndCapture();            // only matters when play mode does not reload the domain
            driverInThisDomain = false;
            unpaused = 0;
            SetState(StateStarting);
            EditorApplication.isPlaying = true;
            return "started";
        }

        /// <summary>"running", "done" (the report of this editor session is on disk) or "idle".</summary>
        public static string Status()
        {
            if (Active) return "running";
            return state == StateDone ? "done" : "idle";
        }

        /// <summary>The step being tested, the time used and the last lines of the progress file.</summary>
        public static string Progress()
        {
            var sb = new StringBuilder();
            sb.Append(Status());
            if (Active) sb.Append(" (").Append(state).Append(", ").Append(Seconds(StateAge)).Append(" s) ").Append(AutoPlaytest.CurrentStep);
            sb.Append('\n');
            string[] lines = ReadProgress().Split('\n');
            for (int i = Mathf.Max(0, lines.Length - 25); i < lines.Length; i++) sb.Append(lines[i].TrimEnd('\r')).Append('\n');
            return sb.ToString();
        }

        /// <summary>Stops a run early. What was tested so far is still reported.</summary>
        public static string Abort()
        {
            if (!Active) return "ERROR no playtest is running";
            if (state != StateStopping) StopPlaying("the playtest was aborted during '" + AutoPlaytest.CurrentStep + "'");
            return "stopping";
        }

        [MenuItem("Tools/Potion Giant/Run Automated Playtest", priority = 40)]
        static void RunFromMenu()
        {
            string result = Run();
            if (result != "started") Debug.LogWarning("[PG] Playtest: " + result);
        }

        // ------------------------------------------------ state ------------------------------------------------

        static bool Active { get { return state == StateStarting || state == StateRunning || state == StateStopping; } }
        static double Now { get { return DateTime.UtcNow.Ticks / (double)TimeSpan.TicksPerSecond; } }
        static double StateAge { get { return Now - since; } }
        static string Seconds(double s) { return s.ToString("F0", CultureInfo.InvariantCulture); }

        static void SetState(string value)
        {
            state = value;
            since = Now;
            SessionState.SetString(StateKey, value);
            SessionState.SetString(SinceKey, since.ToString("R", CultureInfo.InvariantCulture));
        }

        /// <summary>Saves every open scene that has changes. Returns "" or why that is not possible.</summary>
        static string SaveOpenScenes()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (!scene.isDirty) continue;
                if (string.IsNullOrEmpty(scene.path)) return "the open scene has unsaved changes and no file yet; save or close it first (opening the menu scene would discard them)";
                if (!EditorSceneManager.SaveScene(scene)) return "could not save " + scene.path;
            }
            return "";
        }

        // ------------------------------------------------ play mode ------------------------------------------------

        /// <summary>Before the first Awake: protect the user's save file and start listening for errors.</summary>
        static void PrepareDomain()
        {
            if (SaveSystem.FilePath != PlaytestReport.SavePath) SaveSystem.SetPathForTests(PlaytestReport.SavePath);
            PlaytestReport.BeginCapture();
        }

        static void OnPlayModeChanged(PlayModeStateChange change)
        {
            switch (change)
            {
                case PlayModeStateChange.ExitingEditMode:
                    // Lost again if the domain reloads (the constructor repeats it), needed if it does not.
                    if (state == StateStarting) PrepareDomain();
                    break;

                case PlayModeStateChange.EnteredPlayMode:
                    if (state != StateStarting) break;
                    PrepareDomain();
                    SetState(StateRunning);
                    driverInThisDomain = true;
                    new GameObject("~AutoPlaytest").AddComponent<AutoPlaytest>();   // makes itself DontDestroyOnLoad
                    break;

                case PlayModeStateChange.ExitingPlayMode:
                    if (state != StateRunning) break;
                    if (!DriverDone) PlaytestReport.Fail("play mode was stopped from outside during '" + AutoPlaytest.CurrentStep + "', before the test was finished");
                    SetState(StateStopping);
                    break;

                case PlayModeStateChange.EnteredEditMode:
                    if (state == StateStarting)
                    {
                        PlaytestReport.Fail("play mode was cancelled before it started");
                        Finish();
                    }
                    else if (state == StateRunning || state == StateStopping) Finish();
                    break;
            }
        }

        static bool DriverDone { get { return AutoPlaytest.Finished || File.Exists(PlaytestReport.DonePath); } }

        static void Tick()
        {
            if (!Active) return;

            if (state == StateStarting)
            {
                if (EditorApplication.isPlaying || StateAge < StartTimeoutSeconds) return;
                EditorApplication.isPlaying = false;
                PlaytestReport.Fail("play mode did not start within " + Seconds(StartTimeoutSeconds) + " s");
                Finish();
                return;
            }

            if (state == StateStopping)
            {
                // Normally EnteredEditMode finishes the report; this covers a domain reload that swallowed the event.
                if (!EditorApplication.isPlayingOrWillChangePlaymode) Finish();
                return;
            }

            if (!EditorApplication.isPlayingOrWillChangePlaymode)
            {
                PlaytestReport.Fail("play mode ended before the test was finished");
                Finish();
                return;
            }
            if (EditorApplication.isPaused)
            {
                // "Error Pause" in the Console stops the game on the first logged error; the test has to go on.
                EditorApplication.isPaused = false;
                unpaused++;
            }
            if (DriverDone) StopPlaying("");
            else if (!driverInThisDomain) StopPlaying("the scripts were recompiled during play mode, which stopped the test driver");
            else if (StateAge > TimeoutSeconds)
                StopPlaying("hard timeout after " + Seconds(TimeoutSeconds) + " s during '" + AutoPlaytest.CurrentStep + "' (last line: " + PlaytestReport.LastLine + ")");
        }

        static void StopPlaying(string failure)
        {
            if (failure.Length > 0) PlaytestReport.Fail(failure);
            SetState(StateStopping);
            Time.timeScale = 1f;
            EditorApplication.isPlaying = false;
        }

        // ------------------------------------------------ the report ------------------------------------------------

        static void Finish()
        {
            string summary = "";
            try { summary = WriteReport(); }
            catch (Exception e) { Debug.LogError("[PG] Could not write the playtest report: " + e); }
            PlaytestReport.EndCapture();
            SaveSystem.SetPathForTests(null);       // back to the user's own save file
            driverInThisDomain = false;
            SetState(StateDone);
            if (summary.Length > 0) Debug.Log("[PG] " + summary + "  (" + PlaytestReport.ReportPath + ")");
        }

        static string ReadProgress()
        {
            try { return File.Exists(PlaytestReport.ProgressPath) ? File.ReadAllText(PlaytestReport.ProgressPath) : ""; }
            catch (IOException) { return ""; }
        }

        /// <summary>
        /// Progress file + failures again + logged errors + summary line. Everything is counted from the progress file,
        /// which survives a domain reload; the in-memory error list adds how often each error came.
        /// </summary>
        static string WriteReport()
        {
            string progress = ReadProgress();
            string[] lines = progress.Split('\n');
            int passed = 0, failed = 0, inconclusive = 0, loggedErrors = 0;
            var failures = new StringBuilder();
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].TrimEnd('\r');
                if (line.StartsWith("PASS [", StringComparison.Ordinal)) passed++;
                else if (line.StartsWith("WARN [", StringComparison.Ordinal)) inconclusive++;
                else if (line.StartsWith("LOGE [", StringComparison.Ordinal)) loggedErrors++;
                else if (line.StartsWith("FAIL [", StringComparison.Ordinal))
                {
                    failed++;
                    failures.Append(line).Append('\n');
                }
            }

            var report = new StringBuilder(progress.Length + 4096);
            report.Append("Potion Giant automated playtest, ").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture))
                  .Append(", Unity ").Append(Application.unityVersion).Append('\n');
            report.Append("PASS / FAIL are checks, WARN is inconclusive or cosmetic (not counted as a failure), LOGE is an error the game logged, SHOT is a screenshot in ")
                  .Append(PlaytestReport.ShotsDir).Append('\n');
            if (unpaused > 0) report.Append("The editor paused the game ").Append(unpaused).Append(" times (Console > Error Pause); the runner resumed it each time.\n");
            report.Append(progress);
            if (progress.Length == 0) report.Append("\n(the test wrote no lines at all)\n");

            report.Append("\n== Failures: ").Append(failed).Append(", inconclusive: ").Append(inconclusive).Append(" ==\n");
            report.Append(failed > 0 ? failures.ToString() : "(none)\n");

            int errors = loggedErrors;
            if (PlaytestReport.Capturing)
            {
                errors = PlaytestReport.ErrorTotal;
                report.Append(PlaytestReport.BuildErrorSection());
            }
            else
            {
                report.Append("\n== Errors logged during the run: ").Append(loggedErrors).Append(" distinct (see the LOGE lines; the repeat counts were lost in a domain reload) ==\n");
            }

            string summary = PlaytestReport.Summary(passed, failed, errors);
            report.Append('\n').Append(summary).Append('\n');

            // Written next to its place and moved, so a waiting agent never reads half a report.
            Directory.CreateDirectory(PlaytestReport.Dir);
            string temp = PlaytestReport.ReportPath + ".tmp";
            File.WriteAllText(temp, report.ToString());
            File.Delete(PlaytestReport.ReportPath);
            File.Move(temp, PlaytestReport.ReportPath);
            return summary;
        }
    }
}
