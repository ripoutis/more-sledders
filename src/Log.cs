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
    }

    public static class Log
    {
        private static readonly object gate = new object();
        private static readonly List<LogLine> lines = new List<LogLine>();
        private static StreamWriter writer;
        private const int Capacity = 600;

        public static int Revision { get; private set; }

        internal static void Open(string path)
        {
            lock (gate)
            {
                try
                {
                    var previous = Path.Combine(Path.GetDirectoryName(path), "previous.log");
                    if (File.Exists(path))
                    {
                        if (File.Exists(previous)) File.Delete(previous);
                        File.Move(path, previous);
                    }
                    writer = new StreamWriter(new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite));
                    writer.AutoFlush = true;
                }
                catch
                {
                    writer = null;
                }
            }
        }

        public static void Write(LogLevel level, string source, string text)
        {
            var line = new LogLine { Time = DateTime.Now, Level = level, Source = source ?? "", Text = text ?? "" };
            lock (gate)
            {
                lines.Add(line);
                if (lines.Count > Capacity) lines.RemoveRange(0, lines.Count - Capacity);
                Revision++;
                if (writer != null)
                {
                    try
                    {
                        writer.WriteLine(line.Time.ToString("HH:mm:ss.fff") + " [" + level + "] [" + line.Source + "] " + line.Text);
                    }
                    catch
                    {
                    }
                }
            }
        }

        public static void Debug(string source, string text) { Write(LogLevel.Debug, source, text); }
        public static void Info(string source, string text) { Write(LogLevel.Info, source, text); }
        public static void Warn(string source, string text) { Write(LogLevel.Warning, source, text); }
        public static void Error(string source, string text) { Write(LogLevel.Error, source, text); }

        public static List<LogLine> Snapshot()
        {
            lock (gate) return new List<LogLine>(lines);
        }

        public static void Clear()
        {
            lock (gate)
            {
                lines.Clear();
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
