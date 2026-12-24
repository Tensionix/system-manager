using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AudionSystemManager.Core;

namespace AudionSystemManager.Kits;

/// <summary>
/// GIT. For the system: the Git for Windows installer (Inno Setup) with the choices of its wizard given as its own keys - /o:PathOption,
/// /o:EditorOption... (the names are those of its install.iss) - and its components. Portable: PortableGit, the self-extracting archive of
/// the same release, unpacked into a folder. Shared by both: the Audion settings of Git (Presets\Git\gitconfig), put into the global config
/// key by key with git config --global, so the owner's name, e-mail and credentials there stay as they are.
/// The release is tagged v2.56.0.windows.2; the files and this program speak of it as 2.56.0.2.
/// </summary>
public static class GitKit
{
    public const string Id = "git";
    public const string Repo = "git-for-windows/git";

    public static string SystemExe => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git", "cmd", "git.exe");
    public static string PortableDir(Settings s) => s.Folder("git.portable", Paths.PortableDefault("Git"));
    public static string PortableExe(Settings s) => Path.Combine(PortableDir(s), "cmd", "git.exe");
    public static string Preset => Path.Combine(Paths.Presets, "Git", "gitconfig");
    static string Pattern(string kind) => kind == "portable" ? @"^PortableGit-(\d+\.\d+\.\d+(?:\.\d+)?)-64-bit\.7z\.exe$" : @"^Git-(\d+\.\d+\.\d+(?:\.\d+)?)-64-bit\.exe$";
    static string Asset(string version, string kind) => kind == "portable" ? $"PortableGit-{version}-64-bit.7z.exe" : $"Git-{version}-64-bit.exe";

    /// <summary>
    /// "2.56.0.windows.2" (a tag, git --version, the version of git.exe) → "2.56.0.2", as the files of the release are named; the first build of a
    /// version has no fourth number there ("2.51.0.windows.1" → Git-2.51.0-64-bit.exe), so it is "2.51.0".
    /// </summary>
    public static string Normalize(string text)
    {
        var m = Regex.Match(text ?? "", @"(\d+\.\d+\.\d+)(?:\.windows\.(\d+))?");
        if (!m.Success) return "";
        return m.Groups[2].Success && m.Groups[2].Value != "1" ? $"{m.Groups[1].Value}.{m.Groups[2].Value}" : m.Groups[1].Value;
    }

    /// <summary>"2.56.0.2" → the tag of its release, "v2.56.0.windows.2"; "2.51.0" → "v2.51.0.windows.1".</summary>
    public static string Tag(string version)
    {
        var parts = version.Split('.');
        return parts.Length == 4 ? $"v{parts[0]}.{parts[1]}.{parts[2]}.windows.{parts[3]}" : $"v{version}.windows.1";
    }

    public static string VersionOf(string exe)
    {
        try { return File.Exists(exe) ? Normalize(System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).ProductVersion ?? "") : ""; }
        catch { return ""; }
    }

    // ------------------------------------------------------------ the choices of the wizard

    /// <summary>A choice of the wizard: its key of the installer with the value when on and when off; or a set of components.</summary>
    public sealed record Choice(string Id, string Label, string Tip, bool OnByDefault, string Key = "", string On = "", string Off = "", string[]? Components = null);

    public static readonly Choice[] Choices =
    {
        new("path", "GIT В PATH", "Git в системном PATH: команда git работает в любой консоли, редакторе и скрипте (PathOption=Cmd). Выключено — только в Git Bash (BashOnly).", true, "PathOption", "Cmd", "BashOnly"),
        new("vscode", "РЕДАКТОР VS CODE", "Редактор сообщений коммитов — VS Code (EditorOption=VisualStudioCode). Выключено — Блокнот. Если VS Code не найден, установщик возьмёт Vim.", true, "EditorOption", "VisualStudioCode", "Notepad"),
        new("main", "ВЕТКА MAIN", "Первая ветка нового репозитория — main (DefaultBranchOption=main). Выключено — решает Git (master).", true, "DefaultBranchOption", "main", " "),
        new("crlf", "CRLF В WINDOWS", "Перевод строк: при выдаче — CRLF, в коммит — LF (CRLFOption=CRLFAlways, core.autocrlf=true). Выключено — как есть (CRLFCommitAsIs).", true, "CRLFOption", "CRLFAlways", "CRLFCommitAsIs"),
        new("gcm", "МЕНЕДЖЕР ПАРОЛЕЙ", "Git Credential Manager: пароли и токены GitHub и других серверов хранятся в диспетчере учётных данных Windows, вход — через браузер (UseCredentialManager=Enabled).", true, "UseCredentialManager", "Enabled", "Disabled"),
        new("winssl", "СЕРТИФИКАТЫ WINDOWS", "HTTPS через хранилище сертификатов Windows (CURLOption=WinSSL): корпоративные и свои корневые сертификаты работают без настройки. Выключено — OpenSSL со своим набором.", true, "CURLOption", "WinSSL", "OpenSSL"),
        new("fscache", "КЭШ ФАЙЛОВОЙ СИСТЕМЫ", "Кэш файловой системы ускоряет git status в больших папках (PerformanceTweaksFSCache=Enabled).", true, "PerformanceTweaksFSCache", "Enabled", "Disabled"),
        new("symlinks", "СИМВОЛЬНЫЕ ССЫЛКИ", "Символические ссылки в репозиториях (EnableSymlinks=Enabled). Для создания ссылок Windows нужен режим разработчика или права администратора; по умолчанию выключено.", false, "EnableSymlinks", "Enabled", "Disabled"),
        new("menu", "МЕНЮ ПРОВОДНИКА", "«Open Git Bash here» и «Open Git GUI here» в меню папок (компоненты ext\\shellhere, ext\\guihere).", true, Components: new[] { "ext", "ext\\shellhere", "ext\\guihere" }),
        new("lfs", "GIT LFS", "Git Large File Storage: большие файлы в репозиториях (компонент gitlfs).", true, Components: new[] { "gitlfs" }),
        new("assoc", "АССОЦИАЦИИ", "Файлы .gitconfig и .sh открываются средствами Git (компоненты assoc, assoc_sh).", true, Components: new[] { "assoc", "assoc_sh" }),
        new("wt", "ПРОФИЛЬ В TERMINAL", "Профиль Git Bash в Windows Terminal (компонент windowsterminal).", true, Components: new[] { "windowsterminal" }),
        new("desktop", "ЯРЛЫК НА СТОЛЕ", "Ярлык Git Bash на рабочем столе (компонент icons\\desktop).", false, Components: new[] { "icons\\desktop" }),
    };

    public static bool Wanted(Settings s, Choice c) => s.Option("git." + c.Id, c.OnByDefault);

    /// <summary>The keys of the installer from the choices: /COMPONENTS names every component wanted (it replaces the default set), /o: each choice.</summary>
    public static List<string> Arguments(Settings s, string log)
    {
        var components = new List<string> { "icons" };
        foreach (var c in Choices.Where(c => c.Components != null && Wanted(s, c))) components.AddRange(c.Components!);
        var list = new List<string> { "/VERYSILENT", "/NORESTART", "/NOCANCEL", "/SP-", "/SUPPRESSMSGBOXES", "/CLOSEAPPLICATIONS", "/RESTARTAPPLICATIONS", $"/LOG=\"{log}\"",
            $"/COMPONENTS=\"{string.Join(',', components)}\"", "/o:SSHOption=OpenSSH", "/o:BashTerminalOption=MinTTY", "/o:GitPullBehaviorOption=Merge" };
        foreach (var c in Choices.Where(c => c.Key.Length > 0)) list.Add($"/o:{c.Key}={(Wanted(s, c) ? c.On : c.Off)}");
        return list;
    }

    // ------------------------------------------------------------ state, the latest, the download

    public static KitState State(Settings s)
    {
        var mode = s.Mode(Id);
        var exe = mode == "portable" ? PortableExe(s) : SystemExe;
        var version = VersionOf(exe);
        var file = Kit.Downloaded(Pattern(mode)).FirstOrDefault();
        return new KitState(Id, mode, version.Length > 0, version, version.Length > 0 ? (mode == "portable" ? PortableDir(s) : exe) : "", Versions.Of(Id), file.Path ?? "", file.Version ?? "");
    }

    public static async Task<Latest?> LatestAsync(CancellationToken cancel)
    {
        var tag = await Net.LatestTagAsync(Repo, cancel);
        return tag == null ? null : new Latest(Normalize(tag));
    }

    /// <summary>The SHA-256 of a file of the release from the GitHub API (digest), "" when the API does not answer: the file is then not checked.</summary>
    static async Task<string> DigestAsync(string version, string name, CancellationToken cancel)
    {
        try
        {
            var json = await Net.GetTextAsync($"https://api.github.com/repos/{Repo}/releases/tags/{Tag(version)}", 25, cancel);
            using var doc = JsonDocument.Parse(json);
            foreach (var asset in doc.RootElement.GetProperty("assets").EnumerateArray())
                if (asset.GetProperty("name").GetString() == name && asset.TryGetProperty("digest", out var d) && d.GetString() is { } digest && digest.StartsWith("sha256:"))
                    return digest[7..];
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { throw; }
        catch (Exception ex) { Log.Warn(Lang.F("суммы релиза не прочитаны ({0}): файл не будет проверен", ex.Message.Split('\n')[0])); }
        return "";
    }

    public static async Task<string> DownloadAsync(string kind, Progress progress, CancellationToken cancel)
    {
        Log.Step(Lang.T("Git: узнаю свежую версию"));
        var latest = await LatestAsync(cancel) ?? throw new InvalidOperationException(Lang.T("GitHub не ответил: свежая версия Git неизвестна"));
        Versions.Put(Id, latest);
        var name = Asset(latest.Version, kind);
        Log.Info(Lang.F("свежая версия: {0}, файл: {1}", latest.Version, name));
        var sha = await DigestAsync(latest.Version, name, cancel);
        return await Kit.FetchAsync($"https://github.com/{Repo}/releases/download/{Tag(latest.Version)}/{name}", name, Pattern(kind), sha, progress, cancel);
    }

    // ------------------------------------------------------------ install for the machine

    public static async Task InstallAsync(Settings s, bool force, Progress progress, Action<bool> stoppable, CancellationToken cancel)
    {
        var installed = VersionOf(SystemExe);
        var latest = Versions.Of(Id);
        if (!force && installed.Length > 0 && latest.Length > 0 && !Net.IsNewer(latest, installed))
        {
            Log.Ok(Lang.F("Git {0} — последняя версия: установщик не нужен.", installed));
            if (s.Option("git.settings", true)) ApplySettings(SystemExe, guarded: true);
            return;
        }
        var setup = await Kit.TakeOrDownloadAsync(Pattern("system"), latest, () => DownloadAsync("system", progress, cancel));
        var version = Net.Number(Path.GetFileName(setup));
        Log.Step(Lang.F("Ставлю Git {0}", version));
        Log.Info(installed.Length > 0 ? Lang.F("установлен: Git {0}", installed) : Lang.T("Git не установлен"));
        var log = Paths.InstallerLog("git-setup");
        var arguments = Arguments(s, log);
        Log.Info(string.Join(' ', arguments.Where(a => !a.StartsWith("/LOG", StringComparison.Ordinal))));
        Log.Info(Lang.T("Windows спросит права администратора: установка идёт для всей машины."));
        progress("install", 0, 0);
        stoppable(false);
        var code = await Exec.RunElevatedAsync(setup, string.Join(' ', arguments));
        stoppable(true);
        if (code == Exec.Declined) throw new InvalidOperationException(Lang.T("права администратора не даны: ничего не установлено"));
        if (code != 0)
        {
            foreach (var line in Kit.LogErrors(log)) Log.Raw(line);
            throw new InvalidOperationException(Lang.F("установщик вернул код {0}. Подробности: {1}", code, log));
        }
        var now = VersionOf(SystemExe);
        if (now.Length == 0) throw new InvalidOperationException(Lang.T("после установки git.exe не найден"));
        Log.Ok(Lang.F("Git {0} — {1}", now, SystemExe));
        if (s.Option("git.settings", true)) ApplySettings(SystemExe, guarded: true);
        Log.Ok(Lang.F("Готово. Лог установки: {0}", log));
    }

    // ------------------------------------------------------------ portable

    /// <summary>
    /// PortableGit is a self-extracting 7-Zip archive: it unpacks itself (-o the folder, -y no questions) into a stage beside the folder, then the
    /// stage replaces the folder. No rights needed. The first start of git-bash.exe finishes the setup of a portable Git by itself.
    /// </summary>
    public static async Task DeployAsync(Settings s, Progress progress, CancellationToken cancel)
    {
        var dir = PortableDir(s);
        if (Kit.FolderProblem(dir, "git-bash.exe") is { } problem) throw new InvalidOperationException(problem);
        var running = Exec.RunningFrom(dir, "git", "bash", "mintty", "git-bash");
        if (running.Count > 0) throw new InvalidOperationException(Lang.F("портативный Git запущен (PID {0}) — закройте его и повторите", running[0].Pid));
        var archive = await Kit.TakeOrDownloadAsync(Pattern("portable"), Versions.Of(Id), () => DownloadAsync("portable", progress, cancel));
        Kit.RefuseOlder("Git", VersionOf(PortableExe(s)), Net.Number(Path.GetFileName(archive)));
        progress("unpack", 0, 0);
        await Task.Run(() => Kit.Deploy(Path.GetFileName(archive), stage =>
        {
            Directory.CreateDirectory(stage);
            var r = Exec.RunAsync(archive, $"-o\"{stage}\" -y", null, cancel, timeoutMs: 20 * 60 * 1000).GetAwaiter().GetResult();
            if (r.Code != 0) throw new InvalidOperationException(Lang.F("самораспаковка вернула код {0}", r.Code));
        }, dir, "git-bash.exe", Array.Empty<string>()), cancel);
        Log.Ok(Lang.F("Портативный Git {0}: {1}", VersionOf(PortableExe(s)), dir));
        if (s.Option("git.settings", true)) ApplySettings(PortableExe(s), guarded: true);
        Log.Info(Lang.T("Портативный Git не в PATH: запуск — git-bash.exe в его папке или полным путём к cmd\\git.exe. Глобальные настройки (~\\.gitconfig) у него общие с установленным."));
    }

    public static bool Start(Settings s, bool portable)
    {
        var bash = portable ? Path.Combine(PortableDir(s), "git-bash.exe") : Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(SystemExe)!)!, "git-bash.exe");
        return File.Exists(bash) && Exec.Launch(bash, "--cd-to-home");
    }

    // ------------------------------------------------------------ the settings of Git

    /// <summary>The keys of the preset: "core.autocrlf" → "true", in the order of the file (read by git itself).</summary>
    public static List<(string Key, string Value)> PresetKeys(string? git)
    {
        var list = new List<(string, string)>();
        if (!File.Exists(Preset)) return list;
        if (git != null && File.Exists(git))
        {
            var r = Exec.RunAsync(git, new[] { "config", "-f", Preset, "--list" }, null, default, timeoutMs: 15000).GetAwaiter().GetResult();
            if (r.Ok) return Pairs(r.Out);
        }
        // without git: the simple form of the file - [section] and key = value
        var section = "";
        foreach (var raw in File.ReadAllLines(Preset))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith(';')) continue;
            var head = Regex.Match(line, @"^\[([^\]\s""]+)(?:\s+""([^""]*)"")?\]$");
            if (head.Success) { section = head.Groups[2].Success ? $"{head.Groups[1].Value}.{head.Groups[2].Value}" : head.Groups[1].Value; continue; }
            var eq = line.IndexOf('=');
            if (eq > 0 && section.Length > 0) list.Add(($"{section}.{line[..eq].Trim()}".ToLowerInvariant(), line[(eq + 1)..].Trim().Trim('"')));
        }
        return list;
    }

    static List<(string, string)> Pairs(string text) =>
        text.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Contains('='))
            .Select(l => (l[..l.IndexOf('=')], l[(l.IndexOf('=') + 1)..])).ToList();

    /// <summary>The global settings of this user as git reads them (only ~\.gitconfig).</summary>
    public static Dictionary<string, string> GlobalKeys(string git) => Keys(git, "config --global --list");

    /// <summary>What is in force for this user outside any repository: the system config of Git and the global one (the later wins).</summary>
    public static Dictionary<string, string> EffectiveKeys(string git) => Keys(git, "config --list");

    static Dictionary<string, string> Keys(string git, string arguments)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(git)) return map;
        var r = Exec.RunAsync(git, arguments, null, default, workDir: Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), timeoutMs: 15000).GetAwaiter().GetResult();
        foreach (var (k, v) in Pairs(r.Out)) map[k] = v;
        return map;
    }

    /// <summary>The file git --global writes: GIT_CONFIG_GLOBAL when it is set, else ~\.gitconfig.</summary>
    static string GlobalFile => Environment.GetEnvironmentVariable("GIT_CONFIG_GLOBAL") is { Length: > 0 } named ? Path.GetFullPath(named)
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".gitconfig");

    /// <summary>The id under which a key this program set is written down (config\presets.json keeps its SHA-256).</summary>
    static string PutId(string key) => $"git:{GlobalFile}:{key}";

    /// <summary>
    /// The preset into the global config, key by key; the rest of the global config (name, e-mail, credentials) stays. <paramref name="guarded"/>
    /// - an install, an update or an unpacking: a key the owner changed since this program set it keeps the owner's value (ПЕРЕНЕСТИ НАСТРОЙКИ
    /// sets the whole preset).
    /// </summary>
    public static void ApplySettings(string git, bool guarded = false)
    {
        Log.Step(Lang.T("Git: настройки Audion"));
        if (!File.Exists(git)) throw new InvalidOperationException(Lang.T("git.exe не найден: сначала поставьте Git"));
        var keys = PresetKeys(git);
        if (keys.Count == 0) { Log.Warn(Lang.F("в наборе нет настроек: {0}", Preset)); return; }
        var current = guarded ? GlobalKeys(git) : null;
        Kit.Backup(GlobalFile);
        var failed = new List<string>();
        foreach (var (key, value) in keys)
        {
            if (current != null && current.TryGetValue(key, out var mine) && mine != value && Kit.ValueChangedSincePut(PutId(key), mine))
            {
                Log.Info(Lang.F("   оставлен как есть: {0} = {1} — менялся после того, как его поставила эта программа", key, mine));
                continue;
            }
            // the key and the value go to git as they are, and what git kept is read back
            var r = Exec.RunAsync(git, new[] { "config", "--global", key, value }, null, default, timeoutMs: 15000).GetAwaiter().GetResult();
            var kept = r.Ok ? Exec.RunAsync(git, new[] { "config", "--global", "--get", key }, null, default, timeoutMs: 15000).GetAwaiter().GetResult() : r;
            var now = kept.Out.TrimEnd('\r', '\n');
            if (r.Ok && kept.Ok && now == value) { Log.Ok($"   {key} = {value}"); Kit.RememberValue(PutId(key), value); }
            else
            {
                Log.Warn(r.Ok ? Lang.F("   {0}: записано «{1}», git читает «{2}»", key, value, now) : Lang.F("   {0}: git вернул код {1}", key, r.Code));
                failed.Add(key);
            }
        }
        if (failed.Count > 0) throw new InvalidOperationException(Lang.F("не перенесено ключей: {0} из {1} — {2}", failed.Count, keys.Count, string.Join(", ", failed)));
    }

    /// <summary>Keys that belong to a person or a machine, or may hold a secret: never taken into the preset (it ships with the program).</summary>
    public static bool Personal(string key, string value) =>
        Regex.IsMatch(key, @"^(user\.|credential\.|http\.|https\.|url\.|safe\.directory|includeif\.|include\.|gpg\.|sendemail\.|github\.|gitlab\.)", RegexOptions.IgnoreCase)
        || value.Contains('@') || Regex.IsMatch(value, "(token|password|secret)", RegexOptions.IgnoreCase);

    /// <summary>The global settings of this machine become the preset, without what is personal (the previous preset is set aside).</summary>
    public static void CaptureSettings(string git)
    {
        Log.Step(Lang.T("Git: беру настройки с машины"));
        if (!File.Exists(git)) throw new InvalidOperationException(Lang.T("git.exe не найден: сначала поставьте Git"));
        var keys = GlobalKeys(git);
        var taken = keys.Where(p => !Personal(p.Key, p.Value)).ToList();
        var skipped = keys.Count - taken.Count;
        if (taken.Count == 0) throw new InvalidOperationException(Lang.T("в глобальных настройках Git нет ничего, кроме личного: набор не изменён"));
        Directory.CreateDirectory(Path.GetDirectoryName(Preset)!);
        Kit.Backup(Preset);
        var fresh = Preset + ".new";
        File.WriteAllText(fresh, "# Audion settings of Git: put into the global config key by key (git config --global).\n# Taken from a machine; personal keys (user, credential, url, http) are never here.\n");
        foreach (var (key, value) in taken)
        {
            var r = Exec.RunAsync(git, new[] { "config", "-f", fresh, "--add", key, value }, null, default, timeoutMs: 15000).GetAwaiter().GetResult();
            if (!r.Ok)
            {
                // a preset short of a key is not written over the whole one
                File.Delete(fresh);
                throw new InvalidOperationException(Lang.F("{0}: git вернул код {1} — набор не изменён", key, r.Code));
            }
        }
        File.Move(fresh, Preset, true);
        // the keys of the machine and the preset agree now: a later change of the preset reaches them with the next install
        foreach (var (key, value) in taken) Kit.RememberValue(PutId(key), value);
        Log.Ok(Lang.F("в наборе ключей: {0}; личных и машинных пропущено: {1}", taken.Count, skipped));
    }
}
