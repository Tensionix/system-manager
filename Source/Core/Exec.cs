using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AudionSystemManager.Core;

public sealed record ExecResult(int Code, string Out, bool TimedOut)
{
    public bool Ok => Code == 0 && !TimedOut;
}

/// <summary>
/// Runs the programs the sections need: the installers (msiexec, python.org's setup, VS Code's setup), code.cmd, pip, winget.
/// The window itself runs as the user. What needs administrator rights (an install for the whole machine) is started through
/// the shell with the "runas" verb, so Windows asks UAC exactly then and only for that program - as the kits always did.
/// </summary>
public static class Exec
{
    /// <summary>The exit code of a start the user declined in the UAC prompt.</summary>
    public const int Declined = -1223;

    /// <summary>The console code page of Windows (866 on a Russian system): what cmd and the system tools print in.</summary>
    public static readonly Encoding Oem = MakeOem();

    static Encoding MakeOem()
    {
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
        }
        catch { return Encoding.UTF8; }
    }

    public static bool IsAdmin
    {
        get
        {
            try
            {
                using var identity = WindowsIdentity.GetCurrent();
                return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }
    }

    /// <summary>
    /// Runs a program with no window and hands every line of its output (both streams) to <paramref name="line"/> as it comes.
    /// The end of the program is not the end of its output: a helper it left behind may hold the pipe, so after the exit the
    /// streams get three seconds to close, and the verdict is the exit code. Cancelling kills the program and what it started.
    /// </summary>
    public static Task<ExecResult> RunAsync(string file, string arguments, Action<string>? line = null, CancellationToken cancel = default,
        Encoding? encoding = null, IDictionary<string, string>? environment = null, string? workDir = null, int timeoutMs = 0) =>
        RunAsync(new ProcessStartInfo(file, arguments), line, cancel, encoding, environment, workDir, timeoutMs);

    /// <summary>
    /// The same with the arguments one by one: each reaches the program exactly as given - a path with spaces, quotes or a backslash at
    /// its end needs no quoting by hand. For programs that read their command line the usual way (git, not cmd and not msiexec).
    /// </summary>
    public static Task<ExecResult> RunAsync(string file, IReadOnlyList<string> arguments, Action<string>? line = null, CancellationToken cancel = default,
        Encoding? encoding = null, IDictionary<string, string>? environment = null, string? workDir = null, int timeoutMs = 0, string? standardInput = null)
    {
        var info = new ProcessStartInfo(file);
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        return RunAsync(info, line, cancel, encoding, environment, workDir, timeoutMs, standardInput);
    }

    static async Task<ExecResult> RunAsync(ProcessStartInfo info, Action<string>? line, CancellationToken cancel,
        Encoding? encoding, IDictionary<string, string>? environment, string? workDir, int timeoutMs, string? standardInput = null)
    {
        info.UseShellExecute = false;
        info.CreateNoWindow = true;
        info.RedirectStandardInput = true;
        if (standardInput is not null) info.StandardInputEncoding = new UTF8Encoding(false);
        info.RedirectStandardOutput = true;
        info.RedirectStandardError = true;
        info.StandardOutputEncoding = encoding ?? Encoding.UTF8;
        info.StandardErrorEncoding = encoding ?? Encoding.UTF8;
        if (workDir != null) info.WorkingDirectory = workDir;
        if (environment != null) foreach (var (k, v) in environment) info.Environment[k] = v;
        var all = new StringBuilder();
        var outDone = new TaskCompletionSource();
        var errDone = new TaskCompletionSource();
        var exited = new TaskCompletionSource();
        using var process = new Process { StartInfo = info };
        void Take(string? text, TaskCompletionSource done)
        {
            if (text == null) { done.TrySetResult(); return; }
            lock (all) all.AppendLine(text);
            try { line?.Invoke(text); } catch { }
        }
        process.OutputDataReceived += (_, e) => Take(e.Data, outDone);
        process.ErrorDataReceived += (_, e) => Take(e.Data, errDone);
        // Subscribed before the events are on: a program that ends between the two lines would never say so otherwise.
        process.Exited += (_, _) => exited.TrySetResult();
        process.EnableRaisingEvents = true;
        try { process.Start(); }
        catch (Exception ex) { return new ExecResult(-2, ex.Message, false); }
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        var timedOut = false;
        using (cancel.Register(() => { try { process.Kill(true); } catch { } }))
        {
            var input = SendInputAsync();
            var limit = timeoutMs > 0 ? Task.Delay(timeoutMs) : Task.Delay(Timeout.Infinite);
            if (await Task.WhenAny(exited.Task, limit) != exited.Task)
            {
                timedOut = true;
                try { process.Kill(true); } catch { }
            }
            await Task.WhenAny(Task.WhenAll(input, outDone.Task, errDone.Task), Task.Delay(3000));
        }
        cancel.ThrowIfCancellationRequested();
        int code;
        try { code = process.HasExited ? process.ExitCode : -1; } catch { code = -1; }
        lock (all) return new ExecResult(timedOut ? -1 : code, all.ToString(), timedOut);

        async Task SendInputAsync()
        {
            try
            {
                if (standardInput is not null) await process.StandardInput.WriteAsync(standardInput.AsMemory(), cancel);
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException) { }
            finally { try { process.StandardInput.Close(); } catch (IOException) { } }
        }
    }

    /// <summary>
    /// Starts a program with administrator rights and waits for it: through the shell with "runas", so Windows asks UAC (an elevated
    /// window asks nothing). No output can be read from such a program - the installers write their logs to a file instead.
    /// The exit code; <see cref="Declined"/> when the prompt was declined.
    /// </summary>
    public static async Task<int> RunElevatedAsync(string file, string arguments, string? workDir = null)
    {
        try
        {
            var info = new ProcessStartInfo(file, arguments)
            {
                UseShellExecute = true,
                Verb = IsAdmin ? "" : "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = workDir ?? Path.GetDirectoryName(file) ?? Environment.CurrentDirectory,
            };
            using var process = Process.Start(info);
            if (process == null) return -2;
            await process.WaitForExitAsync();
            return process.ExitCode;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223) { return Declined; }
    }

    /// <summary>A program on its own, the way a double click starts it: it outlives this window.</summary>
    public static bool Launch(string file, string arguments = "", string? workDir = null)
    {
        try
        {
            Process.Start(new ProcessStartInfo(file, arguments)
            {
                UseShellExecute = true,
                WorkingDirectory = workDir ?? Path.GetDirectoryName(file) ?? Environment.CurrentDirectory,
            });
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn(Lang.F("Не удалось запустить {0}: {1}", file, ex.Message));
            return false;
        }
    }

    /// <summary>Opens a link, a folder or a file the way the shell would.</summary>
    public static void Open(string target)
    {
        try
        {
            var exists = target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || target.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                || File.Exists(target) || Directory.Exists(target);
            if (IsAdmin && exists) Process.Start(new ProcessStartInfo("explorer.exe", "\"" + target + "\"") { UseShellExecute = false });
            else Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex) { Log.Warn(Lang.F("Не удалось открыть {0}: {1}", target, ex.Message)); }
    }

    /// <summary>A text file in Notepad: a file with no extension or with .json would otherwise ask "how do you want to open this".</summary>
    public static void OpenText(string path)
    {
        try { Process.Start(new ProcessStartInfo("notepad.exe", "\"" + path + "\"") { UseShellExecute = false }); }
        catch (Exception ex) { Log.Warn(Lang.F("Не удалось открыть {0}: {1}", path, ex.Message)); }
    }

    /// <summary>The folder in Explorer with the file selected.</summary>
    public static void Reveal(string path)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = false }); }
        catch { }
    }

    /// <summary>Moves a file or a folder to the Recycle Bin, silently. false when the shell refused.</summary>
    public static bool ToRecycleBin(string path)
    {
        try
        {
            var op = new ShFileOp
            {
                wFunc = 3, // FO_DELETE
                pFrom = Path.GetFullPath(path) + "\0\0",
                fFlags = 0x0040 | 0x0010 | 0x0004 | 0x0400, // FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI
            };
            return SHFileOperation(ref op) == 0 && !op.fAnyOperationsAborted && !File.Exists(path) && !Directory.Exists(path);
        }
        catch { return false; }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct ShFileOp
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHFileOperation(ref ShFileOp op);

    /// <summary>The processes whose program lies inside a folder: a portable build that runs cannot be replaced.</summary>
    public static List<(int Pid, string Path)> RunningFrom(string folder, params string[] names)
    {
        var found = new List<(int, string)>();
        var root = Path.GetFullPath(folder).TrimEnd('\\') + "\\";
        foreach (var name in names)
            foreach (var p in Process.GetProcessesByName(name))
                using (p)
                {
                    try
                    {
                        var path = p.MainModule?.FileName;
                        if (path != null && path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) found.Add((p.Id, path));
                    }
                    catch { }
                }
        return found;
    }

    /// <summary>PATH as Windows holds it now (machine, then user): a program installed a moment ago adds itself there, not to this process.</summary>
    public static string FreshPath()
    {
        var machine = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.Machine) ?? "";
        var user = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User) ?? "";
        return Environment.ExpandEnvironmentVariables(machine + ";" + user);
    }

    /// <summary>The first file of that name in the folders of PATH (as it is now in Windows), or null.</summary>
    public static string? Which(string name, string? path = null)
    {
        foreach (var dir in (path ?? FreshPath()).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                var candidate = Path.Combine(dir.Trim('"'), name);
                if (File.Exists(candidate)) return candidate;
            }
            catch { }
        }
        return null;
    }
}
