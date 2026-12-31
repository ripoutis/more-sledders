using System;
using System.Collections.Generic;
using System.IO;

namespace MoreSledders
{
    public enum LogLevel
    {
        Debug,
        Info,
        Warning,
        Error
    }

    public struct LogLine
    {
        public DateTime Time;
        public LogLevel Level;
        public string Source;
        public string Text;
        public long Order;
    }

    public static class Log
    {
        private static readonly object gate = new object();
        private static readonly List<LogLine> lines = new List<LogLine>();
        private static readonly List<LogLine> gameLines = new List<LogLine>();
        private static StreamWriter writer;
        private const int Capacity = 600;
        private static long order;
        internal const string GameSource = "Unity";
        internal static string FilePath { get; private set; }
        internal static string OpenError { get; private set; }

        public static int Revision { get; private set; }

        internal static void Open(string folder)
        {
            lock (gate)
            {
                for (int i = 0; i < 5 && writer == null; i++)
                {
                    var path = Path.Combine(folder, i == 0 ? "latest.log" : "latest-" + (i + 1) + ".log");
                    try
                    {
                        var previous = Path.Combine(folder, "previous.log");
                        if (i == 0 && File.Exists(path))
                        {
                            if (File.Exists(previous)) File.Delete(previous);
                            File.Move(path, previous);
                        }
                        writer = new StreamWriter(new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite));
                        writer.AutoFlush = true;
                        FilePath = path;
                    }
                    catch (IOException e)
                    {
                        OpenError = e.Message;
                    }
                    catch (UnauthorizedAccessException e)
                    {
                        OpenError = e.Message;
                    }
                }
                if (writer == null) return;
                foreach (var line in lines) WriteLine(line);
            }
        }

        internal static void Close()
        {
            lock (gate)
            {
                if (writer != null) writer.Dispose();
                writer = null;
            }
        }

        private static void WriteLine(LogLine line)
        {
            if (writer == null) return;
            try
            {
                writer.WriteLine(line.Time.ToString("HH:mm:ss.fff") + " [" + line.Level + "] [" + line.Source + "] " + line.Text);
            }
            catch (IOException e)
            {
                writer = null;
                OpenError = e.Message;
                lines.Add(new LogLine { Time = DateTime.Now, Level = LogLevel.Warning, Source = "Loader", Text = "The log file could not be written, so it stops here: " + e.Message, Order = ++order });
            }
        }

        private const int RepeatLimit = 5;
        private static readonly Dictionary<string, int> repeats = new Dictionary<string, int>();

        private static bool Repeating(string source, ref string text)
        {
            if (repeats.Count > 400) repeats.Clear();
            var key = source + "/" + text;
            int count;
            repeats.TryGetValue(key, out count);
            repeats[key] = ++count;
            if (count == RepeatLimit) text += "\n(this keeps repeating, so it is not written again)";
            return count > RepeatLimit;
        }

        internal static string Text()
        {
            lock (gate)
            {
                var text = new System.Text.StringBuilder();
                foreach (var line in lines) text.Append(line.Time.ToString("HH:mm:ss")).Append("  ").Append(line.Source).Append(": ").Append(line.Text).Append("\r\n");
                return text.ToString();
            }
        }

        public static void Write(LogLevel level, string source, string text)
        {
            var line = new LogLine { Time = DateTime.Now, Level = level, Source = source ?? "", Text = text ?? "" };
            lock (gate)
            {
                if (level >= LogLevel.Warning || line.Source == GameSource)
                {
                    if (Repeating(line.Source, ref line.Text)) return;
                }
                line.Order = ++order;
                var list = line.Source == GameSource ? gameLines : lines;
                list.Add(line);
                if (list.Count > Capacity) list.RemoveRange(0, list.Count - Capacity);
                Revision++;
                WriteLine(line);
            }
        }

        public static void Debug(string source, string text) { Write(LogLevel.Debug, source, text); }
        public static void Info(string source, string text) { Write(LogLevel.Info, source, text); }
        public static void Warn(string source, string text) { Write(LogLevel.Warning, source, text); }
        public static void Error(string source, string text) { Write(LogLevel.Error, source, text); }

        public static List<LogLine> Snapshot()
        {
            return Snapshot(true);
        }

        internal static List<LogLine> Snapshot(bool everything)
        {
            lock (gate)
            {
                var list = new List<LogLine>(lines);
                if (!everything) return list;
                list.AddRange(gameLines);
                list.Sort((a, b) => a.Order.CompareTo(b.Order));
                return list;
            }
        }

        private static readonly Dictionary<string, bool> once = new Dictionary<string, bool>();

        internal static void Once(string source, string what, Exception e)
        {
            var root = e is System.Reflection.TargetInvocationException && e.InnerException != null ? e.InnerException : e;
            var key = source + "/" + what + "/" + root.GetType().Name;
            lock (gate)
            {
                if (once.ContainsKey(key)) return;
                once[key] = true;
            }
            Write(LogLevel.Warning, source, what + ": " + root);
        }

        public static void Clear()
        {
            lock (gate)
            {
                lines.Clear();
                gameLines.Clear();
                Revision++;
            }
        }
    }

    public sealed class Logger
    {
        private readonly string source;

        public Logger(string source)
        {
            this.source = source;
        }

        public void Debug(string text) { Log.Debug(source, text); }
        public void Info(string text) { Log.Info(source, text); }
        public void Warn(string text) { Log.Warn(source, text); }
        public void Error(string text) { Log.Error(source, text); }
    }
}
