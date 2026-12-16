#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace PotionGiant.Dev
{
    /// <summary>
    /// Dev only (compiled in the editor, never in a player build). The report of the automated play-mode smoke test:
    /// PASS / FAIL / INFO lines appended to Temp/AgentBridge/playtest_progress.txt as they happen (so a hang or a
    /// crash still leaves the lines written so far), plus a capture of every error, exception and assert Unity logs
    /// while the test runs. The editor-side PlaytestRunner turns the progress file into playtest_report.txt.
    /// </summary>
    public static class PlaytestReport
    {
        public const string ProgressFileName = "playtest_progress.txt";
        public const string ReportFileName = "playtest_report.txt";
        public const string DoneFileName = "playtest_done.txt";
        public const string SaveFileName = "playtest_save.json";
        public const string ShotsFolderName = "shots";
        public const string SummaryPrefix = "PLAYTEST RESULT: ";

        const int MaxUniqueErrors = 100;
        const int StackLines = 5;

        sealed class LoggedError
        {
            public LogType type;
            public string message;
            public string[] stack;
            public int count;
            public double firstAt;
        }

        static readonly object gate = new object();
        static readonly Dictionary<string, LoggedError> byKey = new Dictionary<string, LoggedError>();
        static readonly List<LoggedError> errors = new List<LoggedError>();
        static readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
        static bool capturing;
        static int passed, failed, warned, errorTotal, warningLogs;
        static string lastLine = "";

        // ------------------------------------------------ paths ------------------------------------------------

        /// <summary>project/Temp/AgentBridge (the project root is the current directory in the editor).</summary>
        public static string Dir { get { return Path.Combine(Directory.GetCurrentDirectory(), "Temp", "AgentBridge"); } }
        public static string ProgressPath { get { return Path.Combine(Dir, ProgressFileName); } }
        public static string ReportPath { get { return Path.Combine(Dir, ReportFileName); } }
        public static string DonePath { get { return Path.Combine(Dir, DoneFileName); } }
        public static string SavePath { get { return Path.Combine(Dir, SaveFileName); } }
        public static string ShotsDir { get { return Path.Combine(Dir, ShotsFolderName); } }

        // ------------------------------------------------ state ------------------------------------------------

        public static bool Capturing { get { return capturing; } }
        public static int Passed { get { return passed; } }
        public static int Failed { get { return failed; } }
        public static int Warned { get { return warned; } }
        public static int ErrorTotal { get { lock (gate) return errorTotal; } }
        public static int UniqueErrors { get { lock (gate) return errors.Count; } }
        public static int WarningLogs { get { return warningLogs; } }
        public static string LastLine { get { return lastLine; } }
        /// <summary>Seconds since the capture began (about the moment play mode was entered).</summary>
        public static double Seconds { get { return clock.Elapsed.TotalSeconds; } }

        /// <summary>Starts listening to Unity's log. Safe to call again: it only starts (and zeroes the counters) once.</summary>
        public static void BeginCapture()
        {
            if (capturing) return;
            capturing = true;
            lock (gate)
            {
                byKey.Clear();
                errors.Clear();
                errorTotal = 0;
            }
            passed = failed = warned = warningLogs = 0;
            lastLine = "";
            try { Directory.CreateDirectory(Dir); } catch { }
            clock.Reset();
            clock.Start();
            Application.logMessageReceivedThreaded += OnLog;
        }

        public static void EndCapture()
        {
            if (!capturing) return;
            capturing = false;
            Application.logMessageReceivedThreaded -= OnLog;
            clock.Stop();
        }

        // ------------------------------------------------ lines ------------------------------------------------

        public static void Section(string title) { Append("\n== " + title + "  (t=" + Stamp() + " s) ==\n"); }
        public static void Pass(string text) { passed++; Line("PASS", text); }
        public static void Fail(string text) { failed++; Line("FAIL", text); }
        public static void Warn(string text) { warned++; Line("WARN", text); }
        public static void Info(string text) { Line("INFO", text); }

        /// <summary>Writes a PASS or FAIL line and returns ok.</summary>
        public static bool Check(bool ok, string text)
        {
            if (ok) Pass(text); else Fail(text);
            return ok;
        }

        /// <summary>A line with any four-letter tag (SHOT, PERF ...). Tags other than PASS / FAIL are never counted.</summary>
        public static void Line(string tag, string text)
        {
            string line = tag + " [" + Stamp() + "] " + text;
            lastLine = line;
            Append(line + "\n");
        }

        static string Stamp() { return clock.Elapsed.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture).PadLeft(5); }

        static void Append(string text)
        {
            try
            {
                lock (gate)
                {
                    Directory.CreateDirectory(Dir);
                    File.AppendAllText(ProgressPath, text);
                }
            }
            catch { }
        }

        // ------------------------------------------------ log capture ------------------------------------------------

        static void OnLog(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Log) return;
            if (type == LogType.Warning) { System.Threading.Interlocked.Increment(ref warningLogs); return; }

            string message = condition ?? "";
            string[] stack = FirstLines(stackTrace, StackLines);
            string key = (int)type + "|" + (message.Length > 300 ? message.Substring(0, 300) : message) + "|" + (stack.Length > 0 ? stack[0] : "");
            LoggedError entry;
            bool first = false;
            lock (gate)
            {
                errorTotal++;
                if (!byKey.TryGetValue(key, out entry))
                {
                    if (errors.Count >= MaxUniqueErrors) return;
                    entry = new LoggedError { type = type, message = message, stack = stack, firstAt = clock.Elapsed.TotalSeconds };
                    byKey.Add(key, entry);
                    errors.Add(entry);
                    first = true;
                }
                entry.count++;
            }
            if (!first) return;

            var sb = new StringBuilder(256);
            sb.Append("LOGE [").Append(Stamp()).Append("] ").Append(type).Append(": ").Append(OneLine(message)).Append('\n');
            for (int i = 0; i < stack.Length; i++) sb.Append("        ").Append(stack[i]).Append('\n');
            Append(sb.ToString());
        }

        static string[] FirstLines(string text, int max)
        {
            if (string.IsNullOrEmpty(text)) return new string[0];
            string[] raw = text.Split('\n');
            var list = new List<string>(max);
            for (int i = 0; i < raw.Length && list.Count < max; i++)
            {
                string s = raw[i].Trim();
                if (s.Length > 0) list.Add(s);
            }
            return list.ToArray();
        }

        static string OneLine(string s)
        {
            if (s == null) return "";
            s = s.Replace("\r", "").Replace("\n", " | ");
            return s.Length > 600 ? s.Substring(0, 600) + "..." : s;
        }

        /// <summary>Every distinct error logged during the run, with how often it happened and its first stack lines.</summary>
        public static string BuildErrorSection()
        {
            var sb = new StringBuilder(1024);
            lock (gate)
            {
                sb.Append("\n== Errors logged during the run: ").Append(errorTotal).Append(" (").Append(errors.Count)
                  .Append(" distinct), warnings logged: ").Append(warningLogs).Append(" ==\n");
                for (int i = 0; i < errors.Count; i++)
                {
                    LoggedError e = errors[i];
                    sb.Append("x").Append(e.count).Append("  ").Append(e.type).Append(": ").Append(OneLine(e.message))
                      .Append("   (first at ").Append(e.firstAt.ToString("F1", CultureInfo.InvariantCulture)).Append(" s)\n");
                    for (int k = 0; k < e.stack.Length; k++) sb.Append("        ").Append(e.stack[k]).Append('\n');
                }
                if (errors.Count == 0) sb.Append("(none)\n");
            }
            return sb.ToString();
        }

        /// <summary>The closing line of the report: "PLAYTEST RESULT: n passed, m failed, e errors logged".</summary>
        public static string Summary(int passCount, int failCount, int errorCount)
        {
            return SummaryPrefix + passCount + " passed, " + failCount + " failed, " + errorCount + " errors logged";
        }
    }
}
#endif
