using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;

namespace AudionSystemManager;

public enum Level { Note, Ok, Warn, Bad }

/// <summary>What the views share: the settings, the one running operation, the line under the window.</summary>
public static class Session
{
    public static Settings Settings { get; } = DevShots.Dir == null ? Settings.Load() : new Settings { PreviewOnly = true };

    /// <summary>The main window: the owner of every dialog.</summary>
    public static Window? Owner { get; set; }

    /// <summary>Something on the machine or on the disk changed: views read their state again.</summary>
    public static event Action? Refresh;

    public static void Changed() => UI(() => Refresh?.Invoke());

    public static void UI(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess()) action(); else Dispatcher.UIThread.Post(action);
    }

    // ------------------------------------------------------------ one long operation at a time

    public static bool Busy { get; private set; }
    public static string BusyText { get; private set; } = "";
    public static event Action? BusyChanged;

    /// <summary>0..1, or -1 when the length is not known.</summary>
    public static double Progress { get; private set; }
    public static event Action? ProgressChanged;

    /// <summary>
    /// false while an installer runs with administrator rights: it cannot be stopped from here (this window has no rights over it), and an
    /// installer broken off half-way is worse than one let finish. STOP is gray then.
    /// </summary>
    public static bool Stoppable { get; private set; } = true;

    /// <summary>An operation began: the window opens its journal.</summary>
    public static event Action? Started;

    static CancellationTokenSource? _cancel;

    public static void CancelOperation() { if (Stoppable) _cancel?.Cancel(); }

    /// <summary>
    /// Runs a long operation: a download, an install, a portable build, the extensions. The window shows its name, a progress bar and STOP.
    /// A second one is refused while one runs - two installers at once would fight.
    /// </summary>
    public static async Task<bool> RunAsync(string title, Func<Kits.Progress, Action<bool>, CancellationToken, Task> work)
    {
        if (Busy) { Notify(Lang.F("Занято: {0}", BusyText), Level.Warn); return false; }
        Busy = true; BusyText = title; Progress = -1; Stoppable = true;
        _cancel = new CancellationTokenSource();
        UI(() => { Started?.Invoke(); BusyChanged?.Invoke(); ProgressChanged?.Invoke(); });
        Log.Step(title);
        try
        {
            await Task.Run(() => work((phase, done, total) =>
            {
                Progress = total > 0 ? Math.Min(1, (double)done / total) : -1;
                BusyText = phase switch
                {
                    "download" when total > 0 => Lang.F("{0}: {1:N1} из {2:N1} МБ", title, done / 1048576.0, total / 1048576.0),
                    "download" => Lang.F("{0}: {1:N1} МБ", title, done / 1048576.0),
                    "unpack" => Lang.F("{0}: распаковка", title),
                    "extensions" => Lang.F("{0}: расширения {1} из {2}", title, done, total),
                    "install" => Lang.F("{0}: работает установщик", title),
                    "copy" => $"{title} · {(Lang.Code=="en" ? "Copy" : "Копирование")} {done/1e9:0.0} / {total/1e9:0.0} GB",
                    "verify" => $"{title} · SHA-256 {done/1e9:0.0} / {total/1e9:0.0} GB",
                    _ => title,
                };
                // only the line under the window follows the progress: the pages read their state when an operation starts and ends
                UI(() => ProgressChanged?.Invoke());
            }, stoppable =>
            {
                Stoppable = stoppable;
                UI(() => BusyChanged?.Invoke());
            }, _cancel.Token));
            Notify(Lang.F("Готово: {0}", title), Level.Ok);
            return true;
        }
        catch (OperationCanceledException)
        {
            Notify(Lang.F("Остановлено: {0}", title), Level.Warn);
            return false;
        }
        catch (Exception ex)
        {
            Notify(Lang.F("{0}: {1}", title, ex.Message), Level.Bad);
            return false;
        }
        finally
        {
            Busy = false; BusyText = ""; Progress = 0; Stoppable = true;
            _cancel.Dispose(); _cancel = null;
            UI(() => { BusyChanged?.Invoke(); ProgressChanged?.Invoke(); Changed(); });
        }
    }

    /// <summary>A short action that changes files but is quick (the settings of the terminal): the same journal and line, no progress.</summary>
    public static void Quick(string title, Action work)
    {
        if (Busy) { Notify(Lang.F("Занято: {0}", BusyText), Level.Warn); return; }
        UI(() => Started?.Invoke());
        // the work says its own heading in the journal
        try { work(); Notify(Lang.F("Готово: {0}", title), Level.Ok); }
        catch (Exception ex) { Notify(Lang.F("{0}: {1}", title, ex.Message), Level.Bad); }
        Changed();
    }

    // ------------------------------------------------------------ the line under the window

    public static event Action<string, Level>? Notice;

    /// <summary>A short message for the status line; the same text goes to the journal.</summary>
    public static void Notify(string text, Level level = Level.Note)
    {
        text = Lang.T(text);
        switch (level)
        {
            case Level.Ok: Log.Ok(text); break;
            case Level.Warn: Log.Warn(text); break;
            case Level.Bad: Log.Error(text); break;
            default: Log.Info(text); break;
        }
        UI(() => Notice?.Invoke(text, level));
    }
}
