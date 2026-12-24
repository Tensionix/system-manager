using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AudionSystemManager.Core;

namespace AudionSystemManager.Kits;

/// <summary>
/// AI CLI: the agents of the console - Claude Code, Codex, Grok Build, and the exotic Antigravity CLI last. Each is installed the way its
/// authors install it: their own install script (PowerShell, as their documentation gives it - irm … | iex) puts the program into the profile
/// of the user and its folder into the user PATH, no administrator rights. An installed one is updated by its own command where it has one.
/// Signing in is OAuth in the browser, started by the CLI itself in a console window of its own (the CLI may ask something there). Whether an
/// agent is signed in is told by the file it keeps its sign-in in - only whether that file is there; the file is never read. Antigravity CLI
/// keeps its sign-in in the Windows Credential Manager under a name it does not tell: its sign-in is not looked at.
/// </summary>
public static class AiKit
{
    public const string Id = "ai";

    static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    /// <summary>
    /// An agent: where its program usually is, its install script, where its latest version is told, its commands for update, sign in ("" -
    /// the CLI signs in on its first start) and sign out ("" - only from inside the CLI), whether it is signed in (null - not known), and
    /// whether it is exotic: not installed by the button below unless ticked, and not counted on the switch on top until it is installed.
    /// </summary>
    public sealed record Agent(string Id, string Name, string Logo, string Script, string LatestUrl, string[] Exes, string ExeName,
        string Update, string Login, string Logout, Func<bool?> SignedIn, string Site, string Note, bool Exotic = false);

    public static readonly Agent[] Agents =
    {
        new("claude", "Claude Code", "claude", "https://claude.ai/install.ps1", "https://downloads.claude.ai/claude-code-releases/latest",
            new[] { Path.Combine(Home, ".local", "bin", "claude.exe") }, "claude.exe",
            "update", "auth login", "auth logout", () => File.Exists(Path.Combine(Home, ".claude", ".credentials.json")),
            "https://code.claude.com/docs",
            "Агент Anthropic в консоли. Вход — по подписке Claude (Pro, Max, Team, Enterprise) в браузере; с ключом API счёт идёт отдельно. Обновляется сам и командой claude update."),
        new("codex", "Codex", "openai", "https://chatgpt.com/codex/install.ps1", "https://releases.openai.com/codex/channels/latest",
            new[] { Path.Combine(LocalAppData, "Programs", "OpenAI", "Codex", "bin", "codex.exe") }, "codex.exe",
            "", "login", "logout", () => File.Exists(Path.Combine(Environment.GetEnvironmentVariable("CODEX_HOME") is { Length: > 0 } c ? c : Path.Combine(Home, ".codex"), "auth.json")),
            "https://developers.openai.com/codex/cli",
            "Агент OpenAI в консоли. Вход — по аккаунту ChatGPT в браузере (codex login). Обновление — тем же установщиком, он заменяет версию."),
        new("grok", "Grok Build", "grok", "https://x.ai/cli/install.ps1", "https://x.ai/cli/stable",
            new[] { Path.Combine(Home, ".grok", "bin", "grok.exe") }, "grok.exe",
            "update", "login --oauth", "logout", () => File.Exists(Path.Combine(Home, ".grok", "auth.json")),
            "https://x.ai/cli",
            "Агент xAI в консоли (Grok Build CLI); на нём же работает панель Grok в VS Code. Вход — по подписке SuperGrok или X Premium+ в браузере (grok login). Обновляется командой grok update."),
        new("antigravity", "Antigravity CLI", "icon:orbit", "https://antigravity.google/cli/install.ps1",
            "https://antigravity-cli-auto-updater-974169037036.us-central1.run.app/manifests/windows_amd64.json",
            new[] { Path.Combine(LocalAppData, "agy", "bin", "agy.exe") }, "agy.exe",
            "update", "", "", () => null,
            "https://antigravity.google/docs/install/",
            "Агент Google в консоли (agy), пришёл на смену Gemini CLI. Вход — аккаунтом Google в браузере при первом запуске; вход agy хранит в диспетчере учётных данных Windows, выход — командой /logout в самом agy. Обновляется сам в фоне и командой agy update.",
            Exotic: true),
    };

    public sealed record AgentState(Agent Agent, string Exe, string Version, string Latest, bool? SignedIn)
    {
        public bool Installed => Exe.Length > 0;
        public bool? Newer => Versions.Newer(Version, Latest);
    }

    /// <summary>The program of an agent: its usual place first, then PATH.</summary>
    public static string FindExe(Agent a) =>
        a.Exes.FirstOrDefault(File.Exists) ?? Exec.Which(a.ExeName) ?? (a.Id == "codex" ? Exec.Which("codex.cmd") : null) ?? "";

    // The version of a program file costs a start of the program: it is asked again only when the file changes.
    static readonly ConcurrentDictionary<string, (DateTime Stamp, string Version)> Known = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The version a program of an agent says; <paramref name="fresh"/> - asked again whatever is remembered (after an update).</summary>
    public static string VersionOf(string exe, bool fresh = false)
    {
        if (exe.Length == 0 || !File.Exists(exe)) return "";
        var stamp = File.GetLastWriteTimeUtc(exe);
        if (!fresh && Known.TryGetValue(exe, out var known) && known.Stamp == stamp) return known.Version;
        var r = Exec.RunAsync(exe.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) ? Path.Combine(Environment.SystemDirectory, "cmd.exe") : exe,
            exe.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) ? $"/d /c \"\"{exe}\" --version\"" : "--version", null, default, timeoutMs: 20000).GetAwaiter().GetResult();
        var version = Net.Number(r.Out);
        Known[exe] = (stamp, version);
        return version;
    }

    public static List<AgentState> States() =>
        Agents.Select(a =>
        {
            var exe = FindExe(a);
            return new AgentState(a, exe, VersionOf(exe), Versions.Of("ai." + a.Id), a.SignedIn());
        }).ToList();

    /// <summary>Is this agent installed and updated by the button below? Exotic ones only when ticked.</summary>
    public static bool Picked(Settings s, Agent a) => s.Option("ai." + a.Id, !a.Exotic);

    /// <summary>
    /// For the switch on top and the buttons at the bottom: how many are there, how many signed in, is everything the latest. An exotic agent
    /// counts only once it is installed: one nobody asked for does not make the section orange.
    /// </summary>
    public static KitState State(Settings s)
    {
        var all = States().Where(x => !x.Agent.Exotic || x.Installed).ToList();
        var installed = all.Count(x => x.Installed);
        var signed = all.Count(x => x.Installed && x.SignedIn == true);
        bool? current = installed < all.Count || all.Any(x => x.Newer == true) ? false : all.All(x => x.Newer == false) ? true : null;
        return new KitState(Id, "system", installed > 0, $"{installed}/{all.Count}", "", "", "", "")
        {
            Summary = Lang.F("{0} из {1} · вход {2}", installed, all.Count, signed),
            AllCurrent = current,
        };
    }

    // ------------------------------------------------------------ the latest

    public static async Task<Latest?> LatestAsync(Agent a, CancellationToken cancel)
    {
        var text = (await Net.GetTextAsync(a.LatestUrl, 25, cancel)).Trim();
        if (text.StartsWith('{'))
        {
            using var doc = JsonDocument.Parse(text);
            text = doc.RootElement.TryGetProperty("tag_name", out var tag) ? tag.GetString() ?? "" : doc.RootElement.TryGetProperty("version", out var v) ? v.GetString() ?? "" : "";
        }
        var version = Net.Number(text);
        return version.Length > 0 ? new Latest(version) : null;
    }

    // ------------------------------------------------------------ install, update

    /// <summary>
    /// The environment of an install script: PATH as Windows holds it, with System32 first - not the PATH this program was started with. A shell
    /// of Git Bash or MSYS puts its own tar first, and the script of Codex then unpacks with the wrong tar.
    /// </summary>
    static Dictionary<string, string> ScriptEnvironment() => new()
    {
        ["POWERSHELL_TELEMETRY_OPTOUT"] = "1",
        ["Path"] = Environment.SystemDirectory + ";" + Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0") + ";" + Exec.FreshPath(),
    };

    /// <summary>
    /// The install script of the authors, in Windows PowerShell (it is there on every Windows 10 and 11; the scripts are written for it). Its
    /// output goes to the journal line by line; it is told to speak UTF-8 first, so Cyrillic paths come out whole.
    /// </summary>
    static async Task<int> RunScriptAsync(Agent a, CancellationToken cancel)
    {
        var powershell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        // Every stream of the script as text to the output (*>&1): with its error stream redirected, Windows PowerShell would write its
        // messages as CLIXML. A script that throws ends with code 1.
        var command = "[Console]::OutputEncoding=[Text.Encoding]::UTF8; $ProgressPreference='SilentlyContinue'; " +
                      "[Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12; " +
                      $"try {{ & {{ irm '{a.Script}' | iex }} *>&1 | Out-String -Stream -Width 300 }} catch {{ $_ | Out-String -Stream -Width 300; exit 1 }}";
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(command));
        Log.Info($"irm {a.Script} | iex");
        var r = await Exec.RunAsync(powershell, "-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded,
            line => { var t = Clean(line); if (t.Length > 0) Log.Raw("   " + t); }, cancel, Encoding.UTF8, ScriptEnvironment(), Home, 20 * 60 * 1000);
        return r.Code;
    }

    /// <summary>The colours and cursor moves of a console out of a line for the journal.</summary>
    static string Clean(string line) => System.Text.RegularExpressions.Regex.Replace(line, @"\x1B\[[0-9;?]*[A-Za-z]", "").Trim();

    /// <summary>What became of an update: the latest reached (or no latest known to compare with), moved on but behind the latest, or stuck.</summary>
    public enum Outcome { Reached, Moved, Stuck }

    /// <summary>
    /// The version before and after against the latest. Stuck - the version did not move while a newer one is out, or it cannot be read:
    /// the update failed, whatever the command said. Moved - newer than before (or a fresh install) but behind the latest: the channel of
    /// the agent may lag its latest, that is no failure.
    /// </summary>
    public static Outcome Judge(string before, string after, string latest)
    {
        if (after.Length == 0) return Outcome.Stuck;
        if (latest.Length == 0 || !Net.IsNewer(latest, after)) return Outcome.Reached;
        return before.Length == 0 || Net.IsNewer(after, before) ? Outcome.Moved : Outcome.Stuck;
    }

    /// <summary>
    /// Puts one agent in place: missing - its install script; installed and old - its update command, and the script when the command failed
    /// or the version did not move. The version is read anew after it and compared with the latest: an update that left the old version
    /// ends failed, not done.
    /// </summary>
    public static async Task InstallAsync(Agent a, bool force, CancellationToken cancel)
    {
        var exe = FindExe(a);
        var version = VersionOf(exe);
        var latest = Versions.Of("ai." + a.Id);
        if (exe.Length > 0 && !force && latest.Length > 0 && !Net.IsNewer(latest, version))
        {
            Log.Ok(Lang.F("{0} {1} — последняя версия.", a.Name, version));
            EnsureInUserPath(Path.GetDirectoryName(exe)!);
            return;
        }
        // what the update is measured against: the latest the window knows, asked once more when it knows none
        if (latest.Length == 0)
        {
            try { if (await LatestAsync(a, cancel) is { Version.Length: > 0 } answer) { Versions.Put("ai." + a.Id, answer); latest = answer.Version; } }
            catch (Exception ex) when (ex is not OperationCanceledException) { }
        }
        var outcome = Outcome.Stuck;
        if (exe.Length > 0 && a.Update.Length > 0)
        {
            Log.Step(Lang.F("{0} {1}: обновляю его собственной командой", a.Name, version));
            Log.Info($"{a.ExeName} {a.Update}");
            var r = await Exec.RunAsync(exe, a.Update, line => { var t = Clean(line); if (t.Length > 0) Log.Raw("   " + t); }, cancel, Encoding.UTF8, null, Home, 20 * 60 * 1000);
            var after = VersionOf(FindExe(a), fresh: true);
            outcome = Judge(version, after, latest);
            if (r.Code != 0 && outcome != Outcome.Reached) outcome = Outcome.Stuck;
            if (outcome == Outcome.Stuck)
                Log.Warn(r.Code != 0 ? Lang.F("   {0} {1} вернул код {2}: обновляю установщиком авторов", a.ExeName, a.Update, r.Code)
                    : Lang.F("   после {0} {1} стоит {2}, а последняя — {3}: обновляю установщиком авторов", a.ExeName, a.Update, after.Length > 0 ? after : "?", latest));
        }
        else Log.Step(exe.Length > 0 ? Lang.F("{0} {1}: обновляю установщиком авторов", a.Name, version) : Lang.F("{0}: ставлю установщиком авторов", a.Name));
        if (outcome == Outcome.Stuck)
        {
            var code = await RunScriptAsync(a, cancel);
            if (code != 0) throw new InvalidOperationException(Lang.F("установщик {0} вернул код {1}", a.Name, code));
        }
        var now = FindExe(a);
        if (now.Length == 0) throw new InvalidOperationException(Lang.F("{0}: после установки программа не найдена", a.Name));
        var reached = VersionOf(now, fresh: true);
        outcome = Judge(version, reached, latest);
        if (outcome == Outcome.Stuck && exe.Length > 0)
            throw new InvalidOperationException(reached.Length == 0 ? Lang.F("{0}: версия после обновления не читается — {1}", a.Name, now)
                : Lang.F("{0} не обновился: стоит {1}, а последняя — {2}", a.Name, reached, latest));
        if (outcome == Outcome.Reached) Log.Ok(Lang.F("{0} {1} — {2}", a.Name, reached, now));
        else Log.Warn(Lang.F("{0} {1} — {2}; последняя — {3}", a.Name, reached.Length > 0 ? reached : "?", now, latest.Length > 0 ? latest : "?"));
        EnsureInUserPath(Path.GetDirectoryName(now)!);
    }

    /// <summary>
    /// The folder of an agent in the user PATH, so a new console finds the command: an installer that only says "add it yourself" (Claude Code
    /// does) leaves it to the user. The value is kept as Windows keeps it (unexpanded), and the windows are told the environment changed.
    /// </summary>
    public static void EnsureInUserPath(string dir)
    {
        try
        {
            if (Exec.FreshPath().Split(';').Any(p => string.Equals(p.Trim().TrimEnd('\\'), dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) return;
            using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey("Environment");
            var raw = key.GetValue("Path", "", Microsoft.Win32.RegistryValueOptions.DoNotExpandEnvironmentNames) as string ?? "";
            key.SetValue("Path", raw.Length == 0 ? dir : raw.TrimEnd(';') + ";" + dir, Microsoft.Win32.RegistryValueKind.ExpandString);
            NotifyPathChange();
            Log.Ok(Lang.F("   {0} — в PATH пользователя: новые консоли найдут команду", dir));
        }
        catch (Exception ex) { Log.Warn(Lang.F("   не добавил {0} в PATH пользователя: {1}", dir, ex.Message)); }
    }

    internal static void NotifyPathChange()=>SendMessageTimeout(new IntPtr(0xFFFF), 0x001A, IntPtr.Zero, "Environment", 0x0002, 3000, out _);

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr wParam, string lParam, uint flags, uint timeout, out IntPtr result);

    /// <summary>Every agent that is missing or old; the current ones are left alone. One that fails does not stop the others.</summary>
    public static async Task InstallAllAsync(IEnumerable<Agent> which, CancellationToken cancel)
    {
        var failed = new List<string>();
        foreach (var a in which)
        {
            cancel.ThrowIfCancellationRequested();
            try { await InstallAsync(a, false, cancel); }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { Log.Error(Lang.F("{0}: {1}", a.Name, ex.Message)); failed.Add(a.Name); }
        }
        if (failed.Count > 0) throw new InvalidOperationException(Lang.F("не встали: {0}", string.Join(", ", failed)));
    }

    // ------------------------------------------------------------ sign in, sign out, start

    /// <summary>
    /// Sign in: the CLI's own command in a console window of its own (cmd /k keeps it open with the answer). It opens the browser for OAuth;
    /// a question of the CLI is answered there.
    /// </summary>
    public static bool SignIn(Agent a)
    {
        var exe = FindExe(a);
        if (exe.Length == 0) { Log.Warn(Lang.F("{0} не установлен: входить нечем", a.Name)); return false; }
        Log.Step(Lang.F("{0}: вход — {1}", a.Name, (a.ExeName + " " + a.Login).Trim()));
        return Exec.Launch(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/k \"title {a.Name} & \"{exe}\" {a.Login}\"", Home);
    }

    public static async Task SignOutAsync(Agent a, CancellationToken cancel)
    {
        var exe = FindExe(a);
        if (exe.Length == 0 || a.Logout.Length == 0) return;
        Log.Step(Lang.F("{0}: выход — {1} {2}", a.Name, a.ExeName, a.Logout));
        var r = await Exec.RunAsync(exe, a.Logout, line => { var t = Clean(line); if (t.Length > 0) Log.Raw("   " + t); }, cancel, Encoding.UTF8, null, Home, 60000);
        if (r.Code == 0) Log.Ok(Lang.F("{0}: выход выполнен", a.Name)); else Log.Warn(Lang.F("   {0} {1} вернул код {2}", a.ExeName, a.Logout, r.Code));
    }

    /// <summary>The agent itself in a console window of its own, in the home folder.</summary>
    public static bool Start(Agent a)
    {
        var exe = FindExe(a);
        return exe.Length > 0 && Exec.Launch(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/k \"title {a.Name} & \"{exe}\"\"", Home);
    }
}
