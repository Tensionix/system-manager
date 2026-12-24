using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AudionSystemManager.Core;

public enum LogLevel { Info, Ok, Warn, Error, Raw, Step }

/// <summary>A line of the journal as it was written.</summary>
public sealed record LogEntry(DateTime Time, LogLevel Level, string Text);

/// <summary>
/// The journal: one line per event, shown in the JOURNAL dock and kept in ._runtime\logs\yyyy-MM-dd.log.
/// Lines reach the window from any thread - the window marshals them. The last lines are also kept in memory for the sections that
/// show them from the start of the program.
/// </summary>
public static class Log
{
    public static event Action<DateTime, LogLevel, string>? Line;

    static readonly object Gate = new();
    static readonly Queue<LogEntry> Buffer = new();

    /// <summary>How many of the last lines the program keeps in memory.</summary>
    public const int BufferSize = 4000;

    /// <summary>The last lines, oldest first.</summary>
    public static List<LogEntry> Recent() { lock (Gate) return Buffer.ToList(); }

    public static void Info(string text) => Write(LogLevel.Info, text);
    public static void Ok(string text) => Write(LogLevel.Ok, text);
    public static void Warn(string text) => Write(LogLevel.Warn, text);
    public static void Error(string text) => Write(LogLevel.Error, text);

    /// <summary>The heading of a step of an operation ("Качаю ...", "Проверяю"): the cyan lines of the kits.</summary>
    public static void Step(string text) => Write(LogLevel.Step, text);

    /// <summary>Output of a process, as it came.</summary>
    public static void Raw(string text) => Write(LogLevel.Raw, text);

    static void Write(LogLevel level, string text)
    {
        var now = DateTime.Now;
        lock (Gate)
        {
            Buffer.Enqueue(new LogEntry(now, level, text));
            while (Buffer.Count > BufferSize) Buffer.Dequeue();
        }
        try
        {
            lock (Gate)
                File.AppendAllText(Path.Combine(Paths.Logs, now.ToString("yyyy-MM-dd") + ".log"),
                    $"{now:HH:mm:ss} {level,-5} {text.Replace('\n', ' ').Replace('\r', ' ')}{Environment.NewLine}");
        }
        catch { }
        try { Line?.Invoke(now, level, text); } catch { }
    }
}
