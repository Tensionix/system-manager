using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using AudionSystemManager.Kits;
using Microsoft.Win32;

namespace AudionSystemManager.Core;

public static class PythonPath
{
    const string MachineEnvironment = @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment";

    public static string? MachineFolder(string line)
    {
        if (!PythonKit.Lines.Contains(line)) return null;
        var folder = PythonKit.Pythons(machineOnly: true).FirstOrDefault(p => p.Version == line)?.Path;
        return folder != null && Path.IsPathFullyQualified(folder) && !folder.StartsWith(@"\\", StringComparison.Ordinal)
            && File.Exists(Path.Combine(folder, "python.exe")) ? folder : null;
    }

    static string Comparable(string value) => Environment.ExpandEnvironmentVariables(value.Trim().Trim('"'))
        .TrimEnd('\\', '/').Replace('/', '\\');

    public static bool Same(string a, string b) => string.Equals(Comparable(a), Comparable(b), StringComparison.OrdinalIgnoreCase);

    // Keep each unrelated entry byte for byte, including unexpanded Windows variables.
    public static string Promote(string path, string folder)
    {
        var scripts = Path.Combine(folder, "Scripts");
        var rest = path.Split(';').Where(entry => !Same(entry, folder) && !Same(entry, scripts));
        return string.Join(';', new[] { folder, scripts }.Concat(rest)).TrimEnd(';');
    }

    public static void SetLauncherDefault(string line) =>
        Environment.SetEnvironmentVariable("PY_PYTHON", line, EnvironmentVariableTarget.User);

    // Run by our own elevated executable. This takes a supported version, never a caller's path.
    internal static int ApplyForMachine(string line)
    {
        try
        {
            if (!Exec.IsAdmin || MachineFolder(line) is not { } folder || folder.Contains(';')) return 1;
            var python3 = Path.Combine(folder, "python3.exe");
            if (!File.Exists(python3)) File.Copy(Path.Combine(folder, "python.exe"), python3);
            using var key = Registry.LocalMachine.OpenSubKey(MachineEnvironment, writable: true);
            if (key == null) return 1;
            var oldPath = key.GetValue("Path", "", RegistryValueOptions.DoNotExpandEnvironmentNames) as string ?? "";
            var newPath = Promote(oldPath, folder);
            if (newPath != oldPath)
                key.SetValue("Path", newPath, oldPath.Length == 0 ? RegistryValueKind.ExpandString : key.GetValueKind("Path"));
            SendMessageTimeout(new IntPtr(0xffff), 0x001a, IntPtr.Zero, "Environment", 2, 2000, out _);
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return 1;
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr wParam, string lParam, uint flags, uint timeout, out IntPtr result);
}
