using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.SceneManagement;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace PotionGiant.EditorTools
{
    /// <summary>
    /// Dev tool: lets an external agent (Claude Code) drive the open editor without window focus.
    /// Drop a file at Temp/AgentBridge/cmd.txt:   line 1 = id, line 2 = command, line 3+ = argument.
    /// The answer is written to Temp/AgentBridge/result_{id}.txt. Errors logged by Unity are appended to
    /// Temp/AgentBridge/console.log. Commands: ping, refresh, call Type.Method, menu Path, play, stop, tests, status.
    /// It does nothing unless a command file appears.
    /// </summary>
    [InitializeOnLoad]
    public static class AgentBridge
    {
        static readonly string Dir = Path.Combine(Directory.GetCurrentDirectory(), "Temp", "AgentBridge");
        static readonly string CmdFile = Path.Combine(Dir, "cmd.txt");
        static readonly string LogFile = Path.Combine(Dir, "console.log");
        static readonly string AliveFile = Path.Combine(Dir, "alive.txt");
        const string PendingKey = "PG.AgentBridge.PendingRefresh";
        const string PendingPlayKey = "PG.AgentBridge.PendingPlay";

        static double nextPoll, nextAlive, refreshDeadline;
        static string refreshId;
        static bool sawCompile;
        static readonly List<string> compileErrors = new List<string>();
        static readonly object logLock = new object();

        static AgentBridge()
        {
            try { Directory.CreateDirectory(Dir); } catch { }
            EditorApplication.update += Tick;
            Application.logMessageReceivedThreaded += OnLog;
            CompilationPipeline.compilationStarted += _ => { compileErrors.Clear(); sawCompile = true; };
            CompilationPipeline.assemblyCompilationFinished += OnAssembly;
            CompilationPipeline.compilationFinished += _ => OnCompilationFinished();
            EditorApplication.playModeStateChanged += OnPlayMode;

            string pending = SessionState.GetString(PendingKey, "");
            if (pending.Length > 0)
            {
                SessionState.EraseString(PendingKey);
                WriteResult(pending, "OK compiled, domain reloaded");
            }
        }

        static void OnPlayMode(PlayModeStateChange change)
        {
            string id = SessionState.GetString(PendingPlayKey, "");
            if (id.Length == 0) return;
            if (change == PlayModeStateChange.EnteredPlayMode || change == PlayModeStateChange.EnteredEditMode)
            {
                SessionState.EraseString(PendingPlayKey);
                WriteResult(id, "OK " + change);
            }
        }

        static void OnAssembly(string path, CompilerMessage[] messages)
        {
            for (int i = 0; i < messages.Length; i++)
            {
                if (messages[i].type == CompilerMessageType.Error)
                    compileErrors.Add(messages[i].file + "(" + messages[i].line + "," + messages[i].column + "): " + messages[i].message);
            }
        }

        static void OnCompilationFinished()
        {
            if (compileErrors.Count == 0) return; // success: the domain reload answers the pending refresh
            string id = SessionState.GetString(PendingKey, "");
            if (id.Length == 0) id = refreshId ?? "";
            SessionState.EraseString(PendingKey);
            refreshId = null;
            File.WriteAllText(Path.Combine(Dir, "compile_errors.txt"), string.Join("\n", compileErrors));
            if (id.Length > 0) WriteResult(id, "COMPILE_ERRORS " + compileErrors.Count + "\n" + string.Join("\n", compileErrors));
        }

        static void OnLog(string condition, string stackTrace, LogType type)
        {
            bool tagged = condition != null && condition.StartsWith("[PG]");
            if (type == LogType.Log && !tagged) return;
            if (type == LogType.Warning && !tagged) return;
            try
            {
                lock (logLock)
                {
                    var sb = new StringBuilder();
                    sb.Append(DateTime.Now.ToString("HH:mm:ss.fff")).Append(' ').Append(type).Append(": ").Append(condition).Append('\n');
                    if (type != LogType.Log && !string.IsNullOrEmpty(stackTrace))
                    {
                        string[] lines = stackTrace.Split('\n');
                        for (int i = 0; i < lines.Length && i < 6; i++)
                            if (lines[i].Length > 0) sb.Append("    ").Append(lines[i]).Append('\n');
                    }
                    File.AppendAllText(LogFile, sb.ToString());
                }
            }
            catch { }
        }

        static void Tick()
        {
            double now = EditorApplication.timeSinceStartup;
            if (now >= nextAlive)
            {
                nextAlive = now + 2.0;
                try
                {
                    File.WriteAllText(AliveFile, DateTime.Now.ToString("o") + "\ncompiling=" + EditorApplication.isCompiling +
                        "\nplaying=" + EditorApplication.isPlaying + "\nupdating=" + EditorApplication.isUpdating);
                }
                catch { }
            }

            if (refreshId != null && !EditorApplication.isCompiling && !EditorApplication.isUpdating && now > refreshDeadline)
            {
                // Refresh finished and no compile was needed (a successful compile reloads the domain instead).
                string id = refreshId;
                refreshId = null;
                SessionState.EraseString(PendingKey);
                WriteResult(id, compileErrors.Count > 0
                    ? "COMPILE_ERRORS " + compileErrors.Count + "\n" + string.Join("\n", compileErrors)
                    : "OK no compile needed");
            }
            if (refreshId != null && EditorApplication.isCompiling) refreshDeadline = now + 1.5;

            if (now < nextPoll) return;
            nextPoll = now + 0.25;
            if (!File.Exists(CmdFile)) return;

            string[] lines;
            try
            {
                lines = File.ReadAllLines(CmdFile);
                File.Delete(CmdFile);
            }
            catch { return; }
            if (lines.Length < 2) return;
            string cmdId = lines[0].Trim();
            string cmd = lines[1].Trim();
            string arg = lines.Length > 2 ? string.Join("\n", lines, 2, lines.Length - 2).Trim() : "";
            try { Execute(cmdId, cmd, arg); }
            catch (Exception e) { WriteResult(cmdId, "EXCEPTION " + e); }
        }

        static void Execute(string id, string cmd, string arg)
        {
            string name = cmd;
            int sp = cmd.IndexOf(' ');
            if (sp > 0) { name = cmd.Substring(0, sp); arg = (cmd.Substring(sp + 1) + "\n" + arg).Trim(); }

            switch (name)
            {
                case "ping":
                    WriteResult(id, "OK pong " + Application.unityVersion);
                    break;
                case "status":
                    WriteResult(id, "OK compiling=" + EditorApplication.isCompiling + " playing=" + EditorApplication.isPlaying +
                        " scene=" + EditorSceneManager.GetActiveScene().path + " compileErrors=" + compileErrors.Count +
                        (compileErrors.Count > 0 ? "\n" + string.Join("\n", compileErrors) : ""));
                    break;
                case "refresh":
                    if (EditorApplication.isPlaying) { WriteResult(id, "ERROR in play mode"); break; }
                    refreshId = id;
                    sawCompile = false;
                    SessionState.SetString(PendingKey, id);
                    refreshDeadline = EditorApplication.timeSinceStartup + 3.0;
                    AssetDatabase.Refresh(ImportAssetOptions.Default);
                    break;
                case "call":
                    WriteResult(id, Call(arg));
                    break;
                case "menu":
                    WriteResult(id, EditorApplication.ExecuteMenuItem(arg) ? "OK menu" : "ERROR menu item not found: " + arg);
                    break;
                case "play":
                    if (EditorApplication.isPlaying) { WriteResult(id, "OK already playing"); break; }
                    SessionState.SetString(PendingPlayKey, id);
                    EditorApplication.isPlaying = true;
                    break;
                case "stop":
                    if (!EditorApplication.isPlaying) { WriteResult(id, "OK not playing"); break; }
                    SessionState.SetString(PendingPlayKey, id);
                    EditorApplication.isPlaying = false;
                    break;
                case "tests":
                    RunTests(id);
                    break;
                default:
                    WriteResult(id, "ERROR unknown command: " + name);
                    break;
            }
        }

        static string Call(string arg)
        {
            string target = arg;
            string param = null;
            int nl = arg.IndexOfAny(new[] { ' ', '\n' });
            if (nl > 0) { target = arg.Substring(0, nl).Trim(); param = arg.Substring(nl + 1).Trim(); }
            int dot = target.LastIndexOf('.');
            if (dot < 0) return "ERROR expected Namespace.Type.Method";
            string typeName = target.Substring(0, dot);
            string method = target.Substring(dot + 1);
            Type type = null;
            foreach (System.Reflection.Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                type = asm.GetType(typeName);
                if (type != null) break;
            }
            if (type == null) return "ERROR type not found: " + typeName;
            const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            MethodInfo mi = null;
            foreach (MethodInfo m in type.GetMethods(flags))
            {
                if (m.Name != method) continue;
                int n = m.GetParameters().Length;
                if ((string.IsNullOrEmpty(param) && n == 0) || (!string.IsNullOrEmpty(param) && n == 1)) { mi = m; break; }
                if (mi == null) mi = m;
            }
            if (mi == null) return "ERROR method not found: " + method;
            object[] args = mi.GetParameters().Length == 0 ? null : new object[] { param ?? "" };
            try
            {
                object ret = mi.Invoke(null, args);
                return "OK" + (ret != null ? "\n" + ret : "");
            }
            catch (TargetInvocationException e)
            {
                return "EXCEPTION " + e.InnerException;
            }
        }

        // ---- EditMode tests ----
        class TestCallbacks : ICallbacks
        {
            public string id;
            readonly StringBuilder failures = new StringBuilder();
            int passed, failed, skipped;
            public void RunStarted(ITestAdaptor testsToRun) { }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result)
            {
                if (result.Test.IsSuite) return;
                if (result.TestStatus == TestStatus.Passed) passed++;
                else if (result.TestStatus == TestStatus.Failed)
                {
                    failed++;
                    failures.Append("FAIL ").Append(result.Test.FullName).Append(": ").Append(result.Message).Append('\n');
                }
                else skipped++;
            }
            public void RunFinished(ITestResultAdaptor result)
            {
                WriteResult(id, (failed == 0 ? "OK" : "TESTS_FAILED") + " passed=" + passed + " failed=" + failed + " skipped=" + skipped + "\n" + failures);
            }
        }

        static TestRunnerApi testApi;
        static TestCallbacks testCallbacks;

        static void RunTests(string id)
        {
            if (testApi == null) testApi = ScriptableObject.CreateInstance<TestRunnerApi>();
            if (testCallbacks != null) testApi.UnregisterCallbacks(testCallbacks);
            testCallbacks = new TestCallbacks { id = id };
            testApi.RegisterCallbacks(testCallbacks);
            testApi.Execute(new ExecutionSettings(new Filter { testMode = TestMode.EditMode }));
        }

        public static void WriteResult(string id, string text)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                string tmp = Path.Combine(Dir, "result_" + id + ".tmp");
                File.WriteAllText(tmp, text);
                string final = Path.Combine(Dir, "result_" + id + ".txt");
                if (File.Exists(final)) File.Delete(final);
                File.Move(tmp, final);
            }
            catch (Exception e) { Debug.LogWarning("AgentBridge could not write result: " + e.Message); }
        }
    }
}
