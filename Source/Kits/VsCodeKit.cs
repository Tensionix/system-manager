using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AudionSystemManager.Core;

namespace AudionSystemManager.Kits;

/// <summary>
/// VS CODE, as Audion Setup for VS Code did it. The installer is Inno Setup, and every box of its wizard is a task, named in /MERGETASKS in a
/// silent install. Then what it was all for: the settings (Presets\VSCode\settings.json, where trust in folders is off entirely - without
/// security.workspace.trust.enabled=false the editor keeps asking about every folder), and the extensions from the lists.
/// The lists are Presets\VSCode\extensions.txt (the core, always), extensions-ai.txt (the AI agents, by their sections: Claude, Codex and Kilo Code by
/// default) and extensions-optional.txt (by request). Every extension is a chip in the window: on or off against its list.
/// Portability of VS Code is one folder: with data\ beside Code.exe the editor keeps its settings and extensions there and writes nothing to
/// the profile. It does not update itself (an update would replace the folder with data in it), so the window updates it: a fresh archive,
/// the program replaced, data\ untouched.
/// </summary>
public static class VsCodeKit
{
    public const string Id = "vscode";

    public static string PortableDir(Settings s) => s.Folder("vscode.portable", Paths.PortableDefault("VSCode"));
    static string Presets => Path.Combine(Paths.Presets, "VSCode");
    public static string PresetSettings => Path.Combine(Presets, "settings.json");

    static string Platform(string kind) => kind switch { "user" => "win32-x64-user", "zip" => "win32-x64-archive", _ => "win32-x64" };
    static string Pattern(string kind) => kind switch
    {
        "user" => @"^VSCodeUserSetup-x64-(\d+\.\d+\.\d+)\.exe$",
        "zip" => @"^VSCode-win32-x64-(\d+\.\d+\.\d+)\.zip$",
        _ => @"^VSCodeSetup-x64-(\d+\.\d+\.\d+)\.exe$",
    };

    // ------------------------------------------------------------ the tasks of the wizard

    public sealed record Task_(string Id, string Label, string Tip);

    public static readonly Task_[] Tasks =
    {
        new("addcontextmenufiles", "МЕНЮ ФАЙЛОВ", "«Открыть с помощью Code» в контекстном меню файлов (задача addcontextmenufiles)."),
        new("addcontextmenufolders", "МЕНЮ ПАПОК", "«Открыть с помощью Code» в контекстном меню папок и их фона (задача addcontextmenufolders)."),
        new("associatewithfiles", "АССОЦИАЦИИ", "Code становится редактором для своих типов файлов (задача associatewithfiles)."),
        new("addtopath", "CODE В PATH", "Команда code в PATH: code . открывает папку из любой консоли (задача addtopath)."),
        new("desktopicon", "ЯРЛЫК НА СТОЛЕ", "Ярлык VS Code на рабочем столе (задача desktopicon)."),
    };

    public static bool TaskOn(Settings s, string id) => s.Option("vscode." + id, true);

    // ------------------------------------------------------------ the lists of extensions

    /// <summary>A section of a list: "Python: основной язык проектов", its comment (why these), the identifiers.</summary>
    public sealed record Section(string List, string Name, string Note, List<string> Ids);

    public static readonly string[] Lists = { "core", "ai", "optional" };

    static string ListFile(string list) => Path.Combine(Presets, list switch { "ai" => "extensions-ai.txt", "optional" => "extensions-optional.txt", _ => "extensions.txt" });

    /// <summary>
    /// The lists as the kit wrote them: a heading "# --- Name ---" opens a section, the comment lines in it say why, an identifier is a line
    /// of its own. What comes before the first heading belongs to no section.
    /// </summary>
    public static List<Section> Sections()
    {
        var all = new List<Section>();
        foreach (var list in Lists)
        {
            var file = ListFile(list);
            if (!File.Exists(file)) continue;
            Section? current = null;
            var note = new StringBuilder();
            void Close()
            {
                if (current != null) all.Add(current with { Note = note.ToString().Trim() });
                note.Clear();
            }
            foreach (var raw in File.ReadAllLines(file, Encoding.UTF8))
            {
                var line = raw.Trim();
                var head = Regex.Match(line, @"^#\s*-{2,}\s*(.+?)\s*-*$");
                if (head.Success)
                {
                    Close();
                    current = new Section(list, head.Groups[1].Value.TrimEnd(' ', '-'), "", new List<string>());
                    continue;
                }
                if (line.StartsWith('#'))
                {
                    if (current != null) note.AppendLine(line.TrimStart('#').Trim());
                    continue;
                }
                if (line.Length == 0) { if (current != null && note.Length > 0) note.AppendLine(); continue; }
                (current ??= new Section(list, list == "core" ? "Ядро" : list == "ai" ? "ИИ-агенты" : "По желанию", "", new List<string>())).Ids.Add(line);
            }
            Close();
        }
        // A section that only talks (the closing words of a list) has nothing to choose.
        return all.Where(x => x.Ids.Count > 0).ToList();
    }

    /// <summary>On by its list: the core always, of the AI agents Claude, Codex (the everyday set of the old Install-VSCode.cmd) and Kilo Code, nothing by request.</summary>
    public static bool DefaultOn(Section section) => section.List switch
    {
        "core" => true,
        "ai" => Regex.IsMatch(section.Name, "claude|codex|kilo", RegexOptions.IgnoreCase),
        _ => false,
    };

    public static bool On(Settings s, Section section, string id) =>
        s.ExtensionsOff.Contains(id, StringComparer.OrdinalIgnoreCase) ? false
        : s.ExtensionsOn.Contains(id, StringComparer.OrdinalIgnoreCase) || DefaultOn(section);

    public static void Set(Settings s, Section section, string id, bool on, bool save = true)
    {
        s.ExtensionsOn.RemoveAll(x => x.Equals(id, StringComparison.OrdinalIgnoreCase));
        s.ExtensionsOff.RemoveAll(x => x.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (on != DefaultOn(section)) (on ? s.ExtensionsOn : s.ExtensionsOff).Add(id);
        if (save) s.Save();
    }

    public static List<string> Chosen(Settings s) =>
        Sections().SelectMany(x => x.Ids.Where(id => On(s, x, id))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>The extensions in a folder of extensions ("ms-python.python-2026.1.0" → ms-python.python).</summary>
    public static HashSet<string> InstalledExtensions(string folder)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var dir in Directory.EnumerateDirectories(folder))
            {
                var m = Regex.Match(Path.GetFileName(dir), @"^(.+?)-\d+\.\d+");
                if (m.Success) set.Add(m.Groups[1].Value);
            }
        }
        catch { }
        return set;
    }

    public static string ExtensionsFolder(Settings s, bool portable) => portable
        ? Path.Combine(PortableDir(s), "data", "extensions")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".vscode", "extensions");

    // ------------------------------------------------------------ what is on the machine

    /// <summary>code.cmd of the installed VS Code: first what is in PATH, then the usual places of both installers.</summary>
    public static string? FindCode()
    {
        if (Exec.Which("code.cmd") is { } inPath && File.Exists(Path.Combine(Path.GetDirectoryName(inPath)!, "..", "Code.exe"))) return inPath;
        foreach (var candidate in new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Microsoft VS Code", "bin", "code.cmd"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft VS Code", "bin", "code.cmd"),
        })
            if (File.Exists(candidate)) return candidate;
        return null;
    }

    public static string? SystemExe() => FindCode() is { } code ? Path.GetFullPath(Path.Combine(Path.GetDirectoryName(code)!, "..", "Code.exe")) : null;

    public static bool MachineWide(string exe) => exe.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// How the installed VS Code was installed: "system" (VSCodeSetup, for the machine) or "user" (VSCodeUserSetup, into the profile). Told
    /// by its uninstall entry - the machine's installer writes it to HKLM, the profile's to HKCU - whose InstallLocation is its folder; with
    /// no such entry, by where it stands.
    /// </summary>
    public static string InstalledKind(string exe)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(exe))!.TrimEnd('\\');
        foreach (var (root, kind) in new[] { (Microsoft.Win32.Registry.CurrentUser, "user"), (Microsoft.Win32.Registry.LocalMachine, "system") })
        {
            try
            {
                using var uninstall = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                foreach (var name in uninstall?.GetSubKeyNames() ?? Array.Empty<string>())
                {
                    using var entry = uninstall!.OpenSubKey(name);
                    if (entry?.GetValue("DisplayName") is string title && title.StartsWith("Microsoft Visual Studio Code", StringComparison.OrdinalIgnoreCase)
                        && entry.GetValue("InstallLocation") is string location && location.TrimEnd('\\').Equals(dir, StringComparison.OrdinalIgnoreCase))
                        return kind;
                }
            }
            catch { }
        }
        return MachineWide(exe) ? "system" : "user";
    }

    /// <summary>
    /// The installer the section takes: the kind of the installed VS Code when there is one - the other kind would not update it but put a
    /// second VS Code beside it; the kind chosen on the page only when none is installed.
    /// </summary>
    public static string Kind(Settings s) => SystemExe() is { } exe ? InstalledKind(exe) : s.VsCodeKind == "user" ? "user" : "system";

    public static KitState State(Settings s)
    {
        var mode = s.Mode(Id);
        var exe = mode == "portable" ? Path.Combine(PortableDir(s), "Code.exe") : SystemExe() ?? "";
        var version = exe.Length > 0 ? Kit.FileVersion(exe) : "";
        var kind = mode == "portable" ? "zip" : exe.Length > 0 ? InstalledKind(exe) : s.VsCodeKind == "user" ? "user" : "system";
        var file = Kit.Downloaded(Pattern(kind)).FirstOrDefault();
        return new KitState(Id, mode, version.Length > 0, version, version.Length > 0 ? exe : "", Versions.Of("vscode." + kind), file.Path ?? "", file.Version ?? "");
    }

    /// <summary>The menus of Explorer: on Windows 11 VS Code registers them as a shell extension in PackagedCom, not as the old keys.</summary>
    public static string MenusState()
    {
        try
        {
            using var packaged = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Classes\PackagedCom\Package");
            var modern = packaged?.GetSubKeyNames().FirstOrDefault(n => n.Contains("VisualStudioCode", StringComparison.OrdinalIgnoreCase));
            if (modern != null) return Lang.T("есть (меню Windows 11)");
            foreach (var root in new[] { Microsoft.Win32.Registry.LocalMachine, Microsoft.Win32.Registry.CurrentUser })
            {
                using var key = root.OpenSubKey(@"SOFTWARE\Classes\Directory\shell\VSCode");
                if (key != null) return root == Microsoft.Win32.Registry.LocalMachine ? Lang.T("есть, для всех") : Lang.T("есть, для пользователя");
            }
        }
        catch { }
        return Lang.T("нет");
    }

    /// <summary>Is trust in folders off in these settings (the question the editor asks of every folder)?</summary>
    public static bool? TrustOff(string settingsFile)
    {
        try
        {
            if (!File.Exists(settingsFile)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(settingsFile), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            return doc.RootElement.TryGetProperty("security.workspace.trust.enabled", out var v) && v.ValueKind == JsonValueKind.False;
        }
        catch { return null; }
    }

    public static string UserSettings(Settings s, bool portable) => portable
        ? Path.Combine(PortableDir(s), "data", "user-data", "User", "settings.json")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Code", "User", "settings.json");

    // ------------------------------------------------------------ the latest and the download

    /// <summary>
    /// The update service of Microsoft answers with the version, the address and the SHA-256 at once. When it does not answer, the permanent
    /// address stays: the name of the file comes from where it redirects, only without a sum.
    /// </summary>
    public static async Task<Latest?> LatestAsync(string kind, CancellationToken cancel)
    {
        try
        {
            var json = await Net.GetTextAsync($"https://update.code.visualstudio.com/api/update/{Platform(kind)}/stable/latest", 30, cancel);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var version = root.TryGetProperty("productVersion", out var v) ? v.GetString() ?? "" : "";
            if (version.Length > 0)
                return new Latest(version, root.GetProperty("url").GetString() ?? "", root.TryGetProperty("sha256hash", out var h) ? h.GetString() ?? "" : "");
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { throw; }
        catch (Exception ex) { Log.Info(Lang.F("сервис обновлений VS Code не ответил: {0}", ex.Message.Split('\n')[0])); }
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        cts.CancelAfter(TimeSpan.FromSeconds(60));
        using var request = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Head, $"https://update.code.visualstudio.com/latest/{Platform(kind)}/stable");
        using var response = await Net.Client.SendAsync(request, cts.Token);
        var final = response.RequestMessage?.RequestUri;
        var name = final == null ? "" : Path.GetFileName(final.AbsolutePath);
        var number = Regex.Match(name, @"(\d+\.\d+\.\d+)");
        return number.Success ? new Latest(number.Value, final!.ToString(), "") : null;
    }

    public static async Task<string> DownloadAsync(string kind, Progress progress, CancellationToken cancel)
    {
        Log.Step(Lang.T("VS Code: узнаю свежую версию"));
        var latest = await LatestAsync(kind, cancel) ?? throw new InvalidOperationException(Lang.T("сервис обновлений VS Code не ответил: свежая версия неизвестна"));
        Versions.Put("vscode." + kind, latest);
        var name = Path.GetFileName(new Uri(latest.Url).AbsolutePath);
        if (!Regex.IsMatch(name, Pattern(kind), RegexOptions.IgnoreCase))
            name = kind switch { "user" => $"VSCodeUserSetup-x64-{latest.Version}.exe", "zip" => $"VSCode-win32-x64-{latest.Version}.zip", _ => $"VSCodeSetup-x64-{latest.Version}.exe" };
        Log.Info(Lang.F("свежая версия: {0}, файл: {1}", latest.Version, name));
        if (latest.Sha256.Length > 0) Log.Info(Lang.T("сумма SHA-256 известна, проверю после загрузки"));
        return await Kit.FetchAsync(latest.Url, name, Pattern(kind), latest.Sha256, progress, cancel);
    }

    // ------------------------------------------------------------ install for the machine (or the profile)

    /// <summary>
    /// Is the button an update - VS Code is there (installed, or unpacked in the portable mode) and a newer version is out? An update replaces
    /// the program only, with no window of the choice: the settings and the extensions stay as the owner and VS Code keep them (VS Code updates
    /// its extensions itself). An install, a reinstall and an unpacking again set them up after the window.
    /// </summary>
    public static bool IsUpdate(Settings s) => State(s) is { Installed: true, Newer: true };

    public static async Task InstallAsync(Settings s, bool force, Progress progress, Action<bool> stoppable, CancellationToken cancel)
    {
        // the installed VS Code is updated by an installer of its own kind, whatever is chosen on the page
        var kind = Kind(s);
        var machine = kind == "system";
        if (SystemExe() != null && kind != (s.VsCodeKind == "user" ? "user" : "system"))
            Log.Info(machine ? Lang.T("VS Code стоит на всю машину: обновляю его установщиком для машины") : Lang.T("VS Code стоит в профиле: обновляю его установщиком в профиль"));
        // The latest (or a newer) VS Code is there: no installer, nor its download - straight to the settings and the extensions.
        var present = SystemExe();
        var presentVersion = present != null ? Kit.FileVersion(present) : "";
        var latest = Versions.Of("vscode." + kind);
        var update = !force && presentVersion.Length > 0 && latest.Length > 0 && Net.IsNewer(latest, presentVersion);
        if (!force && presentVersion.Length > 0 && latest.Length > 0 && !Net.IsNewer(latest, presentVersion))
        {
            Log.Ok(Lang.F("VS Code {0} уже стоит: установщик не нужен, кладу настройки и расширения.", presentVersion));
            await ConfigureAsync(s, false, true, true, progress, cancel, guarded: true);
            Log.Ok(Lang.T("Готово. Про доверие к папкам редактор больше не спросит: security.workspace.trust.enabled выключен."));
            return;
        }
        var setup = await Kit.TakeOrDownloadAsync(Pattern(kind), latest, () => DownloadAsync(kind, progress, cancel));
        var version = Net.Number(Path.GetFileName(setup));
        Log.Step(Lang.F("VS Code: установщик {0}, ставится {1}", Path.GetFileName(setup), machine ? Lang.T("на всю машину") : Lang.T("в профиль пользователя")));
        var exe = SystemExe();
        var installed = exe != null ? Kit.FileVersion(exe) : "";
        Log.Info(installed.Length > 0 ? Lang.F("установлен: VS Code {0} — {1}", installed, exe!) : Lang.T("VS Code не установлен"));
        if (installed.Length > 0 && Net.Compare(installed, version) >= 0 && !force)
            Log.Ok(Lang.F("VS Code {0} уже стоит: установщик не нужен, кладу настройки и расширения.", installed));
        else
        {
            if (exe != null && Exec.RunningFrom(Path.GetDirectoryName(exe)!, "Code").Count > 0)
                throw new InvalidOperationException(Lang.T("VS Code запущен — закройте все его окна: установщик заменяет программу"));
            var tasks = new List<string> { "!runcode" };
            foreach (var t in Tasks) tasks.Add(TaskOn(s, t.Id) ? t.Id : "!" + t.Id);
            var log = Paths.InstallerLog("vscode-setup");
            var arguments = $"/VERYSILENT /NORESTART /SP- /MERGETASKS=\"{string.Join(',', tasks)}\" /LOG=\"{log}\"";
            Log.Step(Lang.F("Ставлю VS Code {0}", version));
            Log.Info("/MERGETASKS=" + string.Join(',', tasks));
            progress("install", 0, 0);
            int code;
            if (machine)
            {
                Log.Info(Lang.T("Windows спросит права администратора: этот установщик ставит VS Code на всю машину."));
                stoppable(false);
                code = await Exec.RunElevatedAsync(setup, arguments);
                stoppable(true);
            }
            else code = (await Exec.RunAsync(setup, arguments, null, cancel)).Code;
            if (code == Exec.Declined) throw new InvalidOperationException(Lang.T("права администратора не даны: ничего не установлено"));
            if (code != 0)
            {
                foreach (var line in Kit.LogErrors(log)) Log.Raw(line);
                throw new InvalidOperationException(Lang.F("установщик вернул код {0}. Подробности: {1}", code, log));
            }
            Log.Ok(Lang.F("установлено, лог: {0}", log));
        }
        if (update)
        {
            Log.Info(Lang.T("Настройки и расширения не тронуты: обновлена только программа."));
            Log.Ok(Lang.F("Готово: VS Code {0} — {1}", Kit.FileVersion(SystemExe() ?? ""), SystemExe() ?? ""));
            return;
        }
        await ConfigureAsync(s, false, true, true, progress, cancel, guarded: true);
        Log.Ok(Lang.T("Готово. Про доверие к папкам редактор больше не спросит: security.workspace.trust.enabled выключен."));
    }

    /// <summary>
    /// The settings and the extensions, for the installed VS Code or the portable one: what the kit was made for. <paramref name="guarded"/> -
    /// an install, an update or an unpacking: a file of settings changed since this program put it stays as it is (ТОЛЬКО НАСТРОЙКИ puts the
    /// author's ones over it).
    /// </summary>
    public static async Task ConfigureAsync(Settings s, bool portable, bool settings, bool extensions, Progress progress, CancellationToken cancel, bool guarded = false)
    {
        var code = portable ? Path.Combine(PortableDir(s), "bin", "code.cmd") : FindCode();
        if (code == null || !File.Exists(code)) throw new InvalidOperationException(portable ? Lang.T("портативный VS Code не развёрнут") : Lang.T("VS Code не установлен: консольная команда code не найдена"));
        if (settings && s.Option("vscode.settings", true))
        {
            Log.Step(Lang.T("Кладу настройки"));
            await PutSettingsAsync(s, UserSettings(s, portable), guarded, cancel);
        }
        if (extensions) await InstallExtensionsAsync(s, code, ExtensionsFolder(s, portable), progress, cancel);
    }

    async static Task PutSettingsAsync(Settings s, string target, bool guarded, CancellationToken cancel)
    {
        if (!File.Exists(PresetSettings)) { Log.Warn(Lang.F("нет файла настроек {0} — настройки пропускаю", PresetSettings)); return; }
        if (Kit.JsonProblem(PresetSettings) is { } problem) throw new InvalidDataException(Lang.F("в settings.json ошибка JSON: {0}", problem));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (guarded && Kit.ChangedSincePut(target)) Kit.SayKept(target);
        else
        {
            Kit.Backup(target);
            File.Copy(PresetSettings, target, true);
            Log.Ok(Lang.F("настройки: {0}", target));
            if (s.Option("vscode.ripgrep", true)) await SetRipgrepAsync(target, cancel);
            // written down with the path of ripgrep in it: that is how the file was left
            Kit.RememberPut(target);
        }
        // the keys and the snippets go along when the preset has them
        var user = Path.GetDirectoryName(target)!;
        if (File.Exists(PresetKeybindings))
        {
            var keys = Path.Combine(user, "keybindings.json");
            if (guarded && Kit.ChangedSincePut(keys)) Kit.SayKept(keys);
            else
            {
                Kit.Backup(keys);
                File.Copy(PresetKeybindings, keys, true);
                Kit.RememberPut(keys);
                Log.Ok(Lang.F("клавиши: {0}", keys));
            }
        }
        if (Directory.Exists(PresetSnippets))
        {
            var snippets = Path.Combine(user, "snippets");
            Directory.CreateDirectory(snippets);
            var count = 0;
            foreach (var file in Directory.EnumerateFiles(PresetSnippets))
            {
                var to = Path.Combine(snippets, Path.GetFileName(file));
                if (guarded && Kit.ChangedSincePut(to)) { Kit.SayKept(to); continue; }
                if (File.Exists(to) && !File.ReadAllBytes(to).AsSpan().SequenceEqual(File.ReadAllBytes(file))) Kit.Backup(to);
                File.Copy(file, to, true);
                Kit.RememberPut(to);
                count++;
            }
            if (count > 0) Log.Ok(Lang.F("сниппеты: {0} — {1}", count, snippets));
        }
    }

    public static string PresetKeybindings => Path.Combine(Presets, "keybindings.json");
    public static string PresetSnippets => Path.Combine(Presets, "snippets");

    /// <summary>What the preset holds: "settings.json · keybindings.json · сниппетов 3".</summary>
    public static string PresetContents()
    {
        var parts = new List<string>();
        if (File.Exists(PresetSettings)) parts.Add("settings.json");
        if (File.Exists(PresetKeybindings)) parts.Add("keybindings.json");
        var snippets = Directory.Exists(PresetSnippets) ? Directory.EnumerateFiles(PresetSnippets).Count() : 0;
        if (snippets > 0) parts.Add(Lang.F("сниппетов: {0}", snippets));
        return parts.Count == 0 ? Lang.T("пусто") : string.Join(" · ", parts);
    }

    /// <summary>
    /// The settings, the keys and the snippets of the VS Code of this machine (the installed one, or the portable one in its mode) become the
    /// preset; the previous files are set aside. The path of ripgrep is taken out: it is the machine's own and is written anew at every install.
    /// </summary>
    public static void Capture(Settings s, bool portable)
    {
        Log.Step(Lang.T("VS Code: беру настройки с машины"));
        var user = Path.GetDirectoryName(UserSettings(s, portable))!;
        var settings = Path.Combine(user, "settings.json");
        if (!File.Exists(settings)) throw new InvalidOperationException(Lang.F("на этой машине нет настроек VS Code: {0}", settings));
        if (Kit.JsonProblem(settings) is { } problem) throw new InvalidDataException(Lang.F("в settings.json ошибка JSON: {0}", problem));
        Directory.CreateDirectory(Presets);
        Kit.Backup(PresetSettings);
        var text = File.ReadAllText(settings);
        text = new Regex("^\\s*\"todo-tree\\.ripgrep\\.ripgrep\"\\s*:\\s*\"[^\"]*\",?\\s*\\r?\\n", RegexOptions.Multiline).Replace(text, "");
        File.WriteAllText(PresetSettings, text, new UTF8Encoding(false));
        // the files of the machine and the preset agree now: a later change of the preset reaches them with the next install
        Kit.RememberPut(settings);
        Log.Ok(Lang.F("в набор: {0}", settings));
        var keys = Path.Combine(user, "keybindings.json");
        if (File.Exists(keys)) { Kit.Backup(PresetKeybindings); File.Copy(keys, PresetKeybindings, true); Kit.RememberPut(keys); Log.Ok(Lang.F("в набор: {0}", keys)); }
        var snippets = Path.Combine(user, "snippets");
        if (Directory.Exists(snippets) && Directory.EnumerateFiles(snippets).Any())
        {
            Directory.CreateDirectory(PresetSnippets);
            foreach (var file in Directory.EnumerateFiles(snippets)) { File.Copy(file, Path.Combine(PresetSnippets, Path.GetFileName(file)), true); Kit.RememberPut(file); }
            Log.Ok(Lang.F("в набор: сниппеты — {0}", Directory.EnumerateFiles(snippets).Count()));
        }
        Log.Info(Lang.F("В наборе: {0}", PresetContents()));
    }

    /// <summary>Every installed extension to its latest version, by VS Code itself (code --update-extensions).</summary>
    public static async Task UpdateExtensionsAsync(Settings s, bool portable, CancellationToken cancel)
    {
        var code = portable ? Path.Combine(PortableDir(s), "bin", "code.cmd") : FindCode();
        if (code == null || !File.Exists(code)) throw new InvalidOperationException(portable ? Lang.T("портативный VS Code не развёрнут") : Lang.T("VS Code не установлен: консольная команда code не найдена"));
        Log.Step(Lang.T("VS Code: обновляю расширения"));
        var r = await Exec.RunAsync(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/d /c \"\"{code}\" --update-extensions\"",
            line => { var t = line.Trim(); if (t.Length > 0 && !t.Contains("DeprecationWarning")) Log.Raw("   " + t); }, cancel, timeoutMs: 30 * 60 * 1000);
        if (!r.Ok) throw new InvalidOperationException(Lang.F("code --update-extensions вернул код {0}", r.Code));
        Log.Ok(Lang.T("Расширения обновлены."));
    }

    /// <summary>
    /// Todo Tree finds its marks with ripgrep. It used to take it from VS Code, but that moved from vscode-ripgrep to @vscode/ripgrep, and the
    /// path inside the editor holds the hash of the build and changes with every update - it cannot be written down. So a ripgrep installed
    /// on its own is taken (on a fresh system WinGet installs it: a package of the user, no rights), and its real path is written in: the
    /// zero-size link WinGet puts in its Links folder runs fine, but Todo Tree does not trust it.
    /// </summary>
    static async Task SetRipgrepAsync(string settingsFile, CancellationToken cancel)
    {
        var rg = FindRipgrep();
        if (rg == null && Exec.Which("winget.exe") is { } winget)
        {
            Log.Info(Lang.T("   ripgrep не найден — ставлю через WinGet (нужен Todo Tree для поиска пометок)"));
            await Exec.RunAsync(winget, "install --id BurntSushi.ripgrep.MSVC --exact --source winget --accept-package-agreements --accept-source-agreements --disable-interactivity",
                TerminalKit.WingetLine, cancel);
            rg = FindRipgrep();
        }
        if (rg == null) { Log.Warn(Lang.T("   ripgrep не найден — Todo Tree будет ругаться. Поставить: winget install BurntSushi.ripgrep.MSVC")); return; }
        var text = File.ReadAllText(settingsFile);
        var value = $"\"todo-tree.ripgrep.ripgrep\": {JsonSerializer.Serialize(rg)}";
        var pattern = new Regex("\"todo-tree\\.ripgrep\\.ripgrep\"\\s*:\\s*\"[^\"]*\"");
        text = pattern.IsMatch(text) ? pattern.Replace(text, value.Replace("$", "$$"), 1) : new Regex(@"^\{", RegexOptions.Multiline).Replace(text, "{\n  " + value.Replace("$", "$$") + ",", 1);
        File.WriteAllText(settingsFile, text, new UTF8Encoding(false));
        Log.Ok(Lang.F("   ripgrep для Todo Tree: {0}", rg));
    }

    static string? FindRipgrep()
    {
        var links = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Links", "rg.exe");
        foreach (var candidate in new[] { Exec.Which("rg.exe"), File.Exists(links) ? links : null })
        {
            if (candidate == null) continue;
            try
            {
                var info = new FileInfo(candidate);
                if (info.LinkTarget is { } target) return Path.GetFullPath(Path.Combine(info.DirectoryName!, target));
                return info.FullName;
            }
            catch { return candidate; }
        }
        return null;
    }

    /// <summary>
    /// The chosen extensions, one by one, through code.cmd (never Code.exe: its --install-extension opens an editor window for each). --force
    /// takes away the question about trusting the publisher: in a silent install there is nobody to answer it. code.cmd writes warnings of Node
    /// to its error stream; the verdict is the exit code.
    /// </summary>
    static async Task InstallExtensionsAsync(Settings s, string code, string folder, Progress progress, CancellationToken cancel)
    {
        var ids = Chosen(s);
        // What is installed already is not downloaded again: VS Code updates its extensions itself.
        var there = InstalledExtensions(folder);
        Log.Step(Lang.F("Ставлю расширения: {0}", ids.Count));
        var failed = new List<string>();
        var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        for (int i = 0; i < ids.Count; i++)
        {
            cancel.ThrowIfCancellationRequested();
            progress("extensions", i, ids.Count);
            if (there.Contains(ids[i])) { Log.Info($"   [{i + 1,2}/{ids.Count}] = {ids[i]} " + Lang.T("(уже стоит)")); continue; }
            var r = await Exec.RunAsync(cmd, $"/d /c \"\"{code}\" --install-extension {ids[i]} --force\"", null, cancel, timeoutMs: 15 * 60 * 1000);
            var mark = $"[{i + 1,2}/{ids.Count}]";
            if (r.Ok) Log.Ok($"   {mark} + {ids[i]}");
            else
            {
                Log.Warn(Lang.F("   {0} ! {1} (код {2})", mark, ids[i], r.Code));
                foreach (var line in r.Out.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.Contains("DeprecationWarning")).TakeLast(3)) Log.Raw("      " + line);
                failed.Add(ids[i]);
            }
        }
        progress("extensions", ids.Count, ids.Count);
        if (failed.Count == 0) Log.Ok(Lang.F("   встали все: {0}", ids.Count));
        if (ids.Any(id => id.Contains("grok", StringComparison.OrdinalIgnoreCase))) CheckGrok();
        // the operation ends failed when any extension did not go in: the window says so, not "done"
        if (failed.Count > 0) throw new InvalidOperationException(Lang.F("не встало расширений: {0} из {1} — {2}", failed.Count, ids.Count, string.Join(", ", failed)));
    }

    /// <summary>
    /// The Grok extension is only a panel: the work is done by Grok Build CLI, installed on its own into %USERPROFILE%\.grok. Without it the
    /// panel stays empty, so it is checked at once and said plainly.
    /// </summary>
    static void CheckGrok()
    {
        var grok = Exec.Which("grok.exe") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".grok", "bin", "grok.exe");
        if (File.Exists(grok)) Log.Info(Lang.F("   Grok Build CLI: {0}", grok));
        else
        {
            Log.Warn(Lang.T("   Grok Build CLI не найден — панель Grok останется пустой"));
            Log.Info(Lang.T("   поставить: irm https://x.ai/cli/install.ps1 | iex; войти: grok login (по подписке SuperGrok или X Premium+)"));
        }
    }

    // ------------------------------------------------------------ portable

    public static async Task DeployAsync(Settings s, Progress progress, CancellationToken cancel)
    {
        var dir = PortableDir(s);
        if (Kit.FolderProblem(dir, "Code.exe") is { } problem) throw new InvalidOperationException(problem);
        var running = Exec.RunningFrom(dir, "Code");
        if (running.Count > 0) throw new InvalidOperationException(Lang.F("портативный VS Code запущен (PID {0}) — закройте его и повторите", running[0].Pid));
        var update = IsUpdate(s);
        var archive = await Kit.TakeOrDownloadAsync(Pattern("zip"), Versions.Of("vscode.zip"), () => DownloadAsync("zip", progress, cancel));
        var current = Kit.FileVersion(Path.Combine(dir, "Code.exe"));
        Kit.RefuseOlder("VS Code", current, Net.Number(Path.GetFileName(archive)));
        if (current.Length > 0) Log.Info(Lang.F("развёрнута версия {0}: меняю программу, data\\ не трогаю — там настройки и расширения", current));
        await Task.Run(() => Kit.Deploy(archive, dir, "Code.exe", false, null, new[] { "data" }, progress, cancel), cancel);
        Directory.CreateDirectory(Path.Combine(dir, "data", "user-data", "User"));
        Log.Ok(Lang.T("Портативный режим: папка data на месте, настройки и расширения останутся в ней."));
        if (update) Log.Info(Lang.T("Настройки и расширения не тронуты: обновлена только программа."));
        else await ConfigureAsync(s, true, true, true, progress, cancel, guarded: true);
        Log.Ok(Lang.F("Готово: портативный VS Code {0} — {1}", Kit.FileVersion(Path.Combine(dir, "Code.exe")), dir));
        Log.Info(Lang.T("Всё своё редактор держит в data — папку можно унести целиком. Сам себя он не обновляет: обновляет эта программа."));
    }

    public static bool Start(Settings s, bool portable)
    {
        var exe = portable ? Path.Combine(PortableDir(s), "Code.exe") : SystemExe();
        return exe != null && File.Exists(exe) && Exec.Launch(exe);
    }
}
