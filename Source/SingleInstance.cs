using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using AudionSystemManager.Core;

namespace AudionSystemManager;

/// <summary>
/// One program per folder. Two windows over the same Download\ and the same settings would start two installers at once: the second start
/// shows the window of the first and ends. Per folder of the program, so a copy in another folder runs by itself.
/// </summary>
static class SingleInstance
{
    static Mutex? _mutex;
    static EventWaitHandle? _show;

    static string Name()
    {
        var root = Path.GetFullPath(Paths.Root).TrimEnd('\\', '/').ToLowerInvariant();
        return @"Local\AudionSystemManager-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(root)))[..16];
    }

    /// <summary>true - this is the only program of its folder; false - another one runs, it was asked to show its window, and this one ends.</summary>
    public static bool Claim()
    {
        try
        {
            var name = Name();
            _mutex = new Mutex(true, name, out var created);
            if (created)
            {
                _show = new EventWaitHandle(false, EventResetMode.AutoReset, name + "-show");
                return true;
            }
            _mutex.Dispose(); _mutex = null;
            // the program that runs may bring its window to the front: this process has just been started by the user and may give it that
            AllowSetForegroundWindow(-1);
            if (EventWaitHandle.TryOpenExisting(name + "-show", out var show)) using (show) show.Set();
            return false;
        }
        catch { return true; }
    }

    /// <summary>Calls <paramref name="show"/> (on a thread of its own) each time a second start asks for the window.</summary>
    public static void Listen(Action show)
    {
        if (_show is not { } signal) return;
        new Thread(() => { while (signal.WaitOne()) show(); }) { IsBackground = true, Name = "a second start" }.Start();
    }

    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int processId);
}
