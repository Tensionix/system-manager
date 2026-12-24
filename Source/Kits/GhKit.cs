using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AudionSystemManager.Core;

namespace AudionSystemManager.Kits;

/// <summary>
/// GitHub CLI (gh), in the section GIT and in its mode: for the system - the MSI of the release (for the whole machine, UAC); portable - the zip
/// of the same release in a folder. The download is checked against the checksums file of the release. Signing in is gh's own OAuth in the
/// browser (gh auth login --web), in a console window of its own: gh shows a one-time code there and asks to press Enter. Whether gh is signed
/// in is told by its hosts.yml - only whether it is there; it is never read.
/// </summary>
public static class GhKit
{
    public const string Repo = "cli/cli";

    public static string SystemExe => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "GitHub CLI", "gh.exe");
    public static string PortableDir(Settings s) => s.Folder("gh.portable", Paths.PortableDefault("GitHub CLI"));
    public static string PortableExe(Settings s) => Path.Combine(PortableDir(s), "bin", "gh.exe");
    static string Pattern(string kind) => kind == "zip" ? @"^gh_(\d+\.\d+\.\d+)_windows_amd64\.zip$" : @"^gh_(\d+\.\d+\.\d+)_windows_amd64\.msi$";

    static string ConfigDir => Environment.GetEnvironmentVariable("GH_CONFIG_DIR") is { Length: > 0 } dir ? dir
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GitHub CLI");

    public static bool SignedIn => File.Exists(Path.Combine(ConfigDir, "hosts.yml"));

    /// <summary>The gh of the mode of the section GIT; when it is not there, the other one (signing in is the same for both).</summary>
    public static string Exe(Settings s)
    {
        var first = s.Mode(GitKit.Id) == "portable" ? PortableExe(s) : SystemExe;
        var second = s.Mode(GitKit.Id) == "portable" ? SystemExe : PortableExe(s);
        return File.Exists(first) ? first : File.Exists(second) ? second : Exec.Which("gh.exe") ?? "";
    }

    public static string VersionOf(string exe) => AiKit.VersionOf(exe);

    public static async Task<Latest?> LatestAsync(CancellationToken cancel)
    {
        var tag = await Net.LatestTagAsync(Repo, cancel);
        return tag == null ? null : new Latest(Net.CleanTag(tag));
    }

    static async Task<string> DownloadAsync(string kind, Progress progress, CancellationToken cancel)
    {
        Log.Step(Lang.T("GitHub CLI: узнаю свежую версию"));
        var latest = await LatestAsync(cancel) ?? throw new InvalidOperationException(Lang.T("GitHub не ответил: свежая версия GitHub CLI неизвестна"));
        Versions.Put("gh", latest);
        var name = $"gh_{latest.Version}_windows_amd64.{kind}";
        var sha = "";
        try
        {
            var sums = await Net.GetTextAsync($"https://github.com/{Repo}/releases/download/v{latest.Version}/gh_{latest.Version}_checksums.txt", 30, cancel);
            sha = sums.Split('\n').Select(l => Regex.Match(l.Trim(), @"^([0-9a-fA-F]{64})\s+\*?(.+)$")).Where(m => m.Success && m.Groups[2].Value == name).Select(m => m.Groups[1].Value).FirstOrDefault() ?? "";
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { throw; }
        catch (Exception ex) { Log.Warn(Lang.F("суммы релиза не прочитаны ({0}): файл не будет проверен", ex.Message.Split('\n')[0])); }
        return await Kit.FetchAsync($"https://github.com/{Repo}/releases/download/v{latest.Version}/{name}", name, Pattern(kind), sha, progress, cancel);
    }

    /// <summary>gh in the mode of the section GIT: the MSI for the machine, or the zip into its portable folder. The latest already there - nothing.</summary>
    public static async Task InstallAsync(Settings s, Progress progress, Action<bool> stoppable, CancellationToken cancel)
    {
        var portable = s.Mode(GitKit.Id) == "portable";
        var exe = portable ? PortableExe(s) : SystemExe;
        var have = VersionOf(exe);
        var latest = Versions.Of("gh");
        if (have.Length > 0 && latest.Length > 0 && !Net.IsNewer(latest, have)) { Log.Ok(Lang.F("GitHub CLI {0} — последняя версия.", have)); return; }
        var file = await Kit.TakeOrDownloadAsync(Pattern(portable ? "zip" : "msi"), latest, () => DownloadAsync(portable ? "zip" : "msi", progress, cancel));
        if (portable)
        {
            var dir = PortableDir(s);
            if (Exec.RunningFrom(dir, "gh").Count > 0) throw new InvalidOperationException(Lang.T("портативный GitHub CLI запущен — закройте его и повторите"));
            Kit.RefuseOlder("GitHub CLI", have, Net.Number(Path.GetFileName(file)));
            await Task.Run(() => Kit.Deploy(file, dir, Path.Combine("bin", "gh.exe"), false, null, Array.Empty<string>(), progress, cancel), cancel);
        }
        else
        {
            var log = Paths.InstallerLog("msiexec-gh");
            Log.Step(Lang.F("Ставлю GitHub CLI {0}", Net.Number(Path.GetFileName(file))));
            Log.Info(Lang.T("Windows спросит права администратора: установка идёт для всей машины."));
            progress("install", 0, 0);
            stoppable(false);
            var code = await Exec.RunElevatedAsync("msiexec.exe", $"/i \"{file}\" /quiet /norestart /l*v \"{log}\"");
            stoppable(true);
            if (code == Exec.Declined) throw new InvalidOperationException(Lang.T("права администратора не даны: ничего не установлено"));
            if (code is not (0 or 3010)) { foreach (var line in Kit.LogErrors(log)) Log.Raw(line); throw new InvalidOperationException(Lang.F("msiexec вернул код {0}. Подробности: {1}", code, log)); }
        }
        Log.Ok(Lang.F("GitHub CLI {0} — {1}", VersionOf(exe), exe));
    }

    /// <summary>gh auth login in a console window of its own: OAuth in the browser with a one-time code, Git set to use gh's credentials over HTTPS.</summary>
    public static bool SignIn(Settings s)
    {
        var exe = Exe(s);
        if (exe.Length == 0) { Log.Warn(Lang.T("GitHub CLI не установлен: входить нечем")); return false; }
        Log.Step(Lang.T("GitHub CLI: вход — gh auth login --web"));
        return Exec.Launch(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
            $"/k \"title GitHub CLI & \"{exe}\" auth login --web --hostname github.com --git-protocol https\"", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
    }

    /// <summary>gh auth logout in a console window of its own: gh may ask which account.</summary>
    public static bool SignOut(Settings s)
    {
        var exe = Exe(s);
        if (exe.Length == 0) return false;
        Log.Step(Lang.T("GitHub CLI: выход — gh auth logout"));
        return Exec.Launch(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
            $"/k \"title GitHub CLI & \"{exe}\" auth logout --hostname github.com\"", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
    }
}
