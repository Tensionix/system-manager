using System;
using System.IO;

namespace AudionSystemManager.Core;

/// <summary>
/// Where things live in the project:
///   Start.exe             the launcher at the root
///   App\                  the program and its read-only data (config\i18n.json)
///   config\settings.json  the choices: language, theme, font, the mode and the options of every section
///   config\presets.json   the settings files of the machine this program put the author's settings into, as it left them
///   Presets\              the settings this program carries over: Windows Terminal, VS Code and its lists of extensions
///   Download\             what the buttons download: installers and portable archives (the folder can be carried along)
///   Portable\             where the portable builds are unpacked unless a section names another folder
///   ._runtime\            throwaway: logs, the last answers about versions, the logs of the installers
/// A build run straight from Source\bin has no launcher above it: the project root is found by walking up to the
/// folder that holds Source\AudionSystemManager.csproj, so a debug run works with the same folders as the real program.
/// </summary>
public static class Paths
{
    public static string App { get; } = AppContext.BaseDirectory.TrimEnd('\\', '/');

    public static string Root { get; } = FindRoot();

    static string FindRoot()
    {
        var env = Environment.GetEnvironmentVariable("AUDION_SYSTEM_ROOT");
        if (!string.IsNullOrWhiteSpace(env) && Directory.Exists(env)) return Path.GetFullPath(env);
        for (var dir = new DirectoryInfo(App); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Start.exe")) ||
                File.Exists(Path.Combine(dir.FullName, "Source", "AudionSystemManager.csproj")))
                return dir.FullName;
        return App;
    }

    public static string State => Ensure(Path.Combine(Root, "._runtime"));
    public static string Config => Ensure(Path.Combine(Root, "config"));
    public static string Logs => Ensure(Path.Combine(State, "logs"));
    public static string Downloads => Ensure(Path.Combine(Root, "Download"));
    public static string Presets => Path.Combine(Root, "Presets");

    /// <summary>The default folder of a portable build: Portable\&lt;name&gt; beside the program.</summary>
    public static string PortableDefault(string name) => Path.Combine(Root, "Portable", name);

    /// <summary>Read-only data that ships with the program: App\config\...</summary>
    public static string Data(string name) => Path.Combine(App, "config", name);

    /// <summary>A fresh name for the log of an installer: ._runtime\logs\&lt;what&gt;-&lt;time&gt;.log.</summary>
    public static string InstallerLog(string what) => Path.Combine(Logs, $"{what}-{DateTime.Now:yyyy-MM-dd_HHmmss}.log");

    static string Ensure(string dir)
    {
        Directory.CreateDirectory(dir);
        return dir;
    }
}
