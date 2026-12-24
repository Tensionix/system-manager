using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AudionSystemManager.Core;
using Microsoft.Win32;

namespace AudionSystemManager.Kits;

/// <summary>
/// TERMINAL: Windows Terminal and the Audion settings for it (Presets\Terminal\settings.json - the Audion colour scheme with the orange
/// cursor #FF9807, the Russian interface, three keyboard shortcuts). The terminal keeps its settings in different places depending on where
/// it came from: the Store (and its Preview) - the LocalState of its package; unpacked - %LOCALAPPDATA%\Microsoft\Windows Terminal; the
/// portable build - settings\ beside WindowsTerminal.exe, when a file named .portable lies there. The settings go into every one that is
/// found; the previous ones are set aside beside them with the time in the name.
/// </summary>
public static class TerminalKit
{
    public const string Id = "terminal";
    public const string Repo = "microsoft/terminal";
    const string Family = "Microsoft.WindowsTerminal_8wekyb3d8bbwe";
    const string PreviewFamily = "Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe";
    const string PackagesKey = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";

    public static string Preset => Path.Combine(Paths.Presets, "Terminal", "settings.json");
    public static string PortableDir(Settings s) => s.Folder("terminal.portable", Paths.PortableDefault("Terminal"));
    static string Pattern => @"^Microsoft\.WindowsTerminal_(\d+\.\d+\.\d+\.\d+)_x64\.zip$";
    public static string AssetName(string version) => $"Microsoft.WindowsTerminal_{version}_x64.zip";

    static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    /// <summary>The Windows Terminal packages of this user: "Microsoft.WindowsTerminal_1.25.2733.0_x64__8wekyb3d8bbwe" → (Preview?, version).</summary>
    public static List<(bool Preview, string Version)> Packages()
    {
        var found = new List<(bool, string)>();
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PackagesKey);
            foreach (var name in key?.GetSubKeyNames() ?? Array.Empty<string>())
            {
                var parts = name.Split('_');
                if (parts.Length < 2) continue;
                if (parts[0] == "Microsoft.WindowsTerminal") found.Add((false, parts[1]));
                else if (parts[0] == "Microsoft.WindowsTerminalPreview") found.Add((true, parts[1]));
            }
        }
        catch { }
        return found.OrderByDescending(p => p.Item2, Comparer<string>.Create(Net.Compare)).ToList();
    }

    /// <summary>Where the settings of the installed terminals live, as the kit found them: the Store, its Preview, the unpacked one.</summary>
    public static List<(string Kind, string Path)> Targets()
    {
        var list = new List<(string, string)>();
        foreach (var (family, kind) in new[] { (Family, "Магазин"), (PreviewFamily, "Магазин (Preview)") })
        {
            var dir = Path.Combine(LocalAppData, "Packages", family, "LocalState");
            if (Directory.Exists(dir)) list.Add((kind, Path.Combine(dir, "settings.json")));
        }
        var plain = Path.Combine(LocalAppData, "Microsoft", "Windows Terminal");
        if (Directory.Exists(plain)) list.Add(("Распакованный", Path.Combine(plain, "settings.json")));
        return list;
    }

    /// <summary>
    /// The release of the portable terminal. Its exe says the number of the build (1.25.260930003), not of the release (1.25.2733.0) the
    /// sources and the Store speak of, so the release is written beside it when it is unpacked (.audion-version) and read from there.
    /// </summary>
    public static string PortableVersion(string dir)
    {
        var exe = Path.Combine(dir, "WindowsTerminal.exe");
        if (!File.Exists(exe)) return "";
        var release = PortableRelease(dir);
        return release.Length > 0 ? release : Kit.FileVersion(exe);
    }

    /// <summary>The release written beside the portable terminal when it was unpacked; "" when there is none (then only the build is known).</summary>
    public static string PortableRelease(string dir)
    {
        try
        {
            var file = Path.Combine(dir, VersionFile);
            if (File.Exists(file)) return Net.Number(File.ReadAllText(file));
        }
        catch { }
        return "";
    }

    const string VersionFile = ".audion-version";

    public static string PortableSettings(Settings s) => Path.Combine(PortableDir(s), "settings", "settings.json");

    public static KitState State(Settings s)
    {
        var mode = s.Mode(Id);
        string version, where;
        if (mode == "portable")
        {
            var exe = Path.Combine(PortableDir(s), "WindowsTerminal.exe");
            version = PortableVersion(PortableDir(s));
            where = version.Length > 0 ? exe : "";
        }
        else
        {
            var package = Packages().FirstOrDefault(p => !p.Preview);
            version = package.Version ?? "";
            where = version.Length > 0 ? Lang.T("Магазин Windows") : "";
        }
        var file = Kit.Downloaded(Pattern).FirstOrDefault();
        // the portable build comes from GitHub, the installed terminal from WinGet (or the Store): each is measured against its own source
        var latest = mode == "portable" ? Versions.Of(Id) : Versions.Of(WingetKey);
        return new KitState(Id, mode, version.Length > 0, version, where, latest, mode == "portable" ? file.Path ?? "" : "", mode == "portable" ? file.Version ?? "" : "");
    }

    public static async Task<Latest?> LatestAsync(CancellationToken cancel)
    {
        var tag = await Net.LatestTagAsync(Repo, cancel);
        return tag == null ? null : new Latest(Net.CleanTag(tag));
    }

    /// <summary>The key of the latest version WinGet gives: the installed terminal is measured against it.</summary>
    public const string WingetKey = "terminal.winget";

    internal static string? Winget()
    {
        var winget = Exec.Which("winget.exe") ?? Path.Combine(LocalAppData, "Microsoft", "WindowsApps", "winget.exe");
        return File.Exists(winget) ? winget : null;
    }

    /// <summary>
    /// The latest Windows Terminal WinGet can install: the package in the winget source (winget show). The installed terminal is updated
    /// through WinGet or the Store, and a release reaches them days after GitHub: measured against GitHub, the window said ОБНОВИТЬ while
    /// WinGet had nothing newer. Without WinGet the answer is empty: there is nothing it could install.
    /// </summary>
    public static async Task<Latest?> WingetLatestAsync(CancellationToken cancel)
    {
        if (Winget() is not { } winget) return new Latest("");
        var r = await Exec.RunAsync(winget, "show --id Microsoft.WindowsTerminal --exact --source winget --accept-source-agreements --disable-interactivity",
            null, cancel, timeoutMs: 120000);
        var version = WingetVersion(r.Out);
        return version.Length > 0 ? new Latest(version) : null;
    }

    /// <summary>The version in the answer of winget show. Its words are in the language of Windows ("Версия: 1.25.2733.0"), the number is not: the first "label: number" line.</summary>
    public static string WingetVersion(string output)
    {
        foreach (var line in output.Split('\n'))
        {
            var m = System.Text.RegularExpressions.Regex.Match(line.Trim(), @"^[^:]+:\s*(\d+(?:\.\d+){1,3})$");
            if (m.Success) return m.Groups[1].Value;
        }
        return "";
    }

    /// <summary>What the preset holds, read from the file itself (it changes): scheme and cursor, font, theme, language.</summary>
    public static string PresetSummary()
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Preset), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            var root = doc.RootElement;
            var parts = new List<string>();
            if (root.TryGetProperty("profiles", out var profiles) && profiles.TryGetProperty("defaults", out var defaults))
            {
                if (defaults.TryGetProperty("colorScheme", out var scheme) && scheme.GetString() is { } name)
                {
                    var cursor = root.TryGetProperty("schemes", out var schemes)
                        ? schemes.EnumerateArray().Where(x => x.TryGetProperty("name", out var n) && n.GetString() == name)
                            .Select(x => x.TryGetProperty("cursorColor", out var c) ? c.GetString() : null).FirstOrDefault() : null;
                    parts.Add(cursor != null ? Lang.F("схема {0} (курсор {1})", name, cursor) : Lang.F("схема {0}", name));
                }
                if (defaults.TryGetProperty("font", out var font) && font.TryGetProperty("face", out var face))
                    parts.Add(font.TryGetProperty("size", out var size) ? Lang.F("шрифт {0}, {1}", face.GetString() ?? "", size.ToString()) : Lang.F("шрифт {0}", face.GetString() ?? ""));
                else parts.Add(Lang.T("шрифт терминала"));
            }
            if (root.TryGetProperty("theme", out var theme)) parts.Add(Lang.F("тема {0}", theme.GetString() ?? ""));
            if (root.TryGetProperty("language", out var language)) parts.Add(Lang.F("язык {0}", language.GetString() ?? ""));
            return string.Join(" · ", parts);
        }
        catch (Exception ex) { return Lang.F("файл не читается: {0}", ex.Message); }
    }

    /// <summary>
    /// Puts the preset into these settings files; the previous ones are set aside first. <paramref name="guarded"/> - an install or an
    /// unpacking: a file changed since this program put it stays as it is (the buttons ПЕРЕНЕСТИ НАСТРОЙКИ put the preset over it).
    /// </summary>
    static void Apply(IEnumerable<(string Kind, string Path)> targets, bool guarded = false)
    {
        if (!File.Exists(Preset)) throw new FileNotFoundException(Lang.F("не нашёл настройки: {0}", Preset));
        // A broken file in place of the settings is a terminal with the defaults and no clue why: the preset is read first.
        if (Kit.JsonProblem(Preset) is { } problem) throw new InvalidDataException(Lang.F("в файле настроек ошибка JSON: {0}", problem));
        Log.Info(Lang.F("источник: {0}", Preset));
        foreach (var (kind, path) in targets)
        {
            if (guarded && Kit.ChangedSincePut(path)) { Kit.SayKept(path); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            Kit.Backup(path);
            File.Copy(Preset, path, true);
            Kit.RememberPut(path);
            Log.Ok(Lang.F("готово: {0} — {1}", Lang.T(kind), path));
        }
        Log.Info(Lang.F("В настройках: {0}", PresetSummary()));
    }

    /// <summary>The author's settings after an install: into every installed terminal when its box is ticked (the default); unticked - the terminal keeps its own.</summary>
    public static void ApplySystemIfWanted(Settings s)
    {
        if (s.Option("terminal.preset", true)) PutSystem(true);
        else Log.Info(Lang.T("Настройки автора выключены: настройки терминала не трогаю."));
    }

    /// <summary>The Audion settings into every installed Windows Terminal.</summary>
    public static void ApplySystem() => PutSystem(false);

    /// <summary>The same; <paramref name="guarded"/> - after an install: a file changed since this program put it stays.</summary>
    static void PutSystem(bool guarded)
    {
        Log.Step(Lang.T("Windows Terminal: перенос настроек"));
        var targets = Targets();
        if (targets.Count == 0) throw new InvalidOperationException(Lang.T("Windows Terminal на этой машине не найден"));
        if (System.Diagnostics.Process.GetProcessesByName("WindowsTerminal").Length > 0)
            Log.Warn(Lang.T("Терминал запущен. Он подхватит новые настройки сам, но при выходе может записать поверх своё состояние — лучше закрыть его окна."));
        Apply(targets, guarded);
    }

    /// <summary>
    /// Installs Windows Terminal (or updates it) from WinGet - the same package as the Store, for the user, no administrator rights. On
    /// Windows 11 it is there already; Windows 10 may lack it.
    /// </summary>
    public static async Task InstallAsync(Progress progress, CancellationToken cancel)
    {
        var winget = Winget() ?? throw new InvalidOperationException(Lang.T("WinGet не найден: поставьте «Установщик приложений» из Магазина Windows"));
        var installed = Packages().FirstOrDefault(p => !p.Preview).Version ?? "";
        var verb = installed.Length > 0 ? "upgrade" : "install";
        Log.Step(installed.Length > 0 ? Lang.F("Windows Terminal {0}: обновляю через WinGet", installed) : Lang.T("Windows Terminal: ставлю через WinGet"));
        progress("install", 0, 0);
        var result = await Exec.RunAsync(winget, $"{verb} --id Microsoft.WindowsTerminal --exact --source winget --accept-package-agreements --accept-source-agreements --disable-interactivity",
            WingetLine, cancel);
        var now = Packages().FirstOrDefault(p => !p.Preview).Version ?? "";
        if (now.Length == 0) throw new InvalidOperationException(Lang.F("WinGet вернул код {0}, а Windows Terminal так и не появился", result.Code));
        if (installed.Length > 0 && Net.Compare(now, installed) == 0) Log.Ok(Lang.F("Windows Terminal {0}: новее нет, обновлять нечего.", now));
        else Log.Ok(Lang.F("Windows Terminal {0} установлен.", now));
    }

    /// <summary>A line of WinGet for the journal: its spinner and its bars are not words.</summary>
    public static void WingetLine(string line)
    {
        var text = line.Trim();
        if (text.Length == 0 || text.All(c => c is '-' or '\\' or '|' or '/' or ' ') || text.Contains('█') || text.Contains('▒')) return;
        Log.Raw(text);
    }

    // ------------------------------------------------------------ portable

    public static async Task<string> DownloadAsync(Progress progress, CancellationToken cancel)
    {
        Log.Step(Lang.T("Windows Terminal: узнаю свежую версию"));
        var latest = await LatestAsync(cancel) ?? throw new InvalidOperationException(Lang.T("GitHub не ответил: свежая версия Windows Terminal неизвестна"));
        Versions.Put(Id, latest);
        var name = AssetName(latest.Version);
        Log.Info(Lang.F("свежая версия: {0}, файл: {1}", latest.Version, name));
        return await Kit.FetchAsync($"https://github.com/{Repo}/releases/download/v{latest.Version}/{name}", name, Pattern, "", progress, cancel);
    }

    /// <summary>
    /// The portable Windows Terminal: the zip of the release unpacked into its folder, with the file .portable beside WindowsTerminal.exe -
    /// then the terminal keeps its settings in settings\ next to itself and writes nothing to the profile. settings\ and .portable survive an
    /// update. With <paramref name="preset"/> the Audion settings go there too.
    /// </summary>
    public static async Task DeployAsync(Settings s, bool preset, Progress progress, CancellationToken cancel)
    {
        var dir = PortableDir(s);
        if (Kit.FolderProblem(dir, "WindowsTerminal.exe") is { } problem) throw new InvalidOperationException(problem);
        var running = Exec.RunningFrom(dir, "WindowsTerminal", "OpenConsole");
        if (running.Count > 0) throw new InvalidOperationException(Lang.F("портативный Windows Terminal запущен (PID {0}) — закройте его и повторите", running[0].Pid));
        var archive = await Kit.TakeOrDownloadAsync(Pattern, Versions.Of(Id), () => DownloadAsync(progress, cancel));
        var release = Net.Number(Path.GetFileName(archive));
        Kit.RefuseOlder("Windows Terminal", PortableRelease(dir), release);
        await Task.Run(() => Kit.Deploy(archive, dir, "WindowsTerminal.exe", true, null, new[] { "settings", ".portable" }, progress, cancel), cancel);
        File.WriteAllText(Path.Combine(dir, VersionFile), release);
        var marker = Path.Combine(dir, ".portable");
        if (!File.Exists(marker)) File.WriteAllText(marker, "");
        Log.Ok(Lang.T("Портативный режим включён: файл .portable на месте, настройки останутся в settings\\ рядом."));
        if (preset) { Log.Step(Lang.T("Кладу настройки Audion")); Apply(new[] { ("Портативный", PortableSettings(s)) }, true); }
        Log.Ok(Lang.F("Портативный Windows Terminal {0}: {1}", PortableVersion(dir), dir));
    }

    public static void ApplyPortable(Settings s)
    {
        Log.Step(Lang.T("Портативный Windows Terminal: перенос настроек"));
        if (!File.Exists(Path.Combine(PortableDir(s), "WindowsTerminal.exe"))) throw new InvalidOperationException(Lang.T("портативный Windows Terminal не развёрнут"));
        if (Exec.RunningFrom(PortableDir(s), "WindowsTerminal").Count > 0)
            Log.Warn(Lang.T("Терминал запущен. Он подхватит новые настройки сам, но при выходе может записать поверх своё состояние — лучше закрыть его окна."));
        Apply(new[] { ("Портативный", PortableSettings(s)) });
    }

    public static bool Start(Settings s, bool portable)
    {
        if (portable)
        {
            var exe = Path.Combine(PortableDir(s), "WindowsTerminal.exe");
            return File.Exists(exe) && Exec.Launch(exe);
        }
        var wt = Path.Combine(LocalAppData, "Microsoft", "WindowsApps", "wt.exe");
        return File.Exists(wt) && Exec.Launch(wt, "", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
    }

    // ------------------------------------------------------------ take the settings from the machine

    /// <summary>
    /// The settings of the Windows Terminal of this machine become the preset (the previous preset is set aside beside it): the Store's first,
    /// else the unpacked one's. So the preset keeps up with what was changed in the terminal itself.
    /// </summary>
    public static void Capture()
    {
        Log.Step(Lang.T("Windows Terminal: беру настройки с машины"));
        var source = Targets().Select(t => t.Path).FirstOrDefault(File.Exists)
            ?? throw new InvalidOperationException(Lang.T("на этой машине нет настроек Windows Terminal"));
        if (Kit.JsonProblem(source) is { } problem) throw new InvalidDataException(Lang.F("в настройках терминала ошибка JSON: {0}", problem));
        Directory.CreateDirectory(Path.GetDirectoryName(Preset)!);
        Kit.Backup(Preset);
        File.Copy(source, Preset, true);
        Kit.RememberPut(source);
        Log.Ok(Lang.F("в набор: {0}", source));
        Log.Info(Lang.F("В настройках: {0}", PresetSummary()));
    }

    // ------------------------------------------------------------ the default terminal of Windows 11

    /// <summary>
    /// Which program opens a console window when a console program starts (Windows 11): HKCU\Console\%%Startup, two GUIDs - the console host
    /// and the terminal. Windows Terminal, the classic console of Windows, or "let Windows decide" (zeros). A portable Windows Terminal cannot be
    /// the default: Windows finds the default terminal by the registration of the installed package.
    /// </summary>
    public static readonly (string Id, string Label, string Console, string Terminal, string Tip)[] Defaults =
    {
        ("wt", "WINDOWS TERMINAL", "{2EACA947-7F5F-4CFA-BA87-8F7FBEEFBE69}", "{E12CFF52-A866-4C77-9A90-F570A7AA2C6B}",
            "Консольные программы открываются во вкладках Windows Terminal — с его схемой, шрифтом и сочетаниями клавиш."),
        ("conhost", "КОНСОЛЬ WINDOWS", "{B23D10C0-E52E-411E-9D5B-C09FDF709C7D}", "{B23D10C0-E52E-411E-9D5B-C09FDF709C7D}",
            "Консольные программы открываются в классическом окне консоли Windows (conhost), как в Windows 10."),
        ("auto", "ПУСТЬ РЕШАЕТ WINDOWS", "{00000000-0000-0000-0000-000000000000}", "{00000000-0000-0000-0000-000000000000}",
            "Windows выбирает сама — обычно Windows Terminal, если он установлен."),
    };

    const string StartupKey = @"Console\%%Startup";

    /// <summary>"wt", "conhost", "auto" - what is set now; "" when something else (Windows Terminal Preview, another terminal).</summary>
    public static string DefaultTerminal()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(StartupKey);
            var terminal = key?.GetValue("DelegationTerminal") as string;
            if (terminal == null) return "auto";
            return Defaults.FirstOrDefault(d => string.Equals(d.Terminal, terminal, StringComparison.OrdinalIgnoreCase)).Id ?? "";
        }
        catch { return ""; }
    }

    public static void SetDefaultTerminal(string id)
    {
        var choice = Defaults.First(d => d.Id == id);
        Log.Step(Lang.F("Терминал по умолчанию: {0}", Lang.T(choice.Label)));
        if (id == "wt" && Packages().All(p => p.Preview)) throw new InvalidOperationException(Lang.T("Windows Terminal из Магазина не установлен: портативный терминалом по умолчанию стать не может"));
        using var key = Registry.CurrentUser.CreateSubKey(StartupKey);
        key.SetValue("DelegationConsole", choice.Console, RegistryValueKind.String);
        key.SetValue("DelegationTerminal", choice.Terminal, RegistryValueKind.String);
        Log.Ok(Lang.F("Терминал по умолчанию: {0}. Действует для консольных программ, запущенных после этого.", Lang.T(choice.Label)));
    }

    // ------------------------------------------------------------ the font

    public const string FontRepo = "microsoft/cascadia-code";

    /// <summary>
    /// Cascadia Code and Cascadia Mono with their NF (Nerd Font: the icons of prompts and file lists) and PL (Powerline) variants: the variable
    /// fonts of the release, installed for this user (no rights needed). Windows 11 has Cascadia Mono already (and leaves it to Windows), not NF and PL.
    /// </summary>
    public static bool FontInstalled(string family = "Cascadia Code NF")
    {
        foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            try
            {
                using var key = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts");
                if (key?.GetValueNames().Any(n => FontEntryIs(n, family)) == true) return true;
            }
            catch { }
        }
        return false;
    }

    /// <summary>
    /// Whether a value of the Fonts key ("Cascadia Mono (TrueType)", "Cascadia Code Regular (TrueType)", "A &amp; A Italic (TrueType)") names
    /// exactly this family. Not by the beginning: "Cascadia Code NF Italic" is not "Cascadia Code NF", or the upright face would be skipped
    /// as soon as the italic one is in.
    /// </summary>
    public static bool FontEntryIs(string valueName, string family)
    {
        var name = System.Text.RegularExpressions.Regex.Replace(valueName, @"\s*\([^)]*\)\s*$", "");
        return name.Split(" & ").Select(part => part.Trim()).Any(part =>
            part.Equals(family, StringComparison.OrdinalIgnoreCase) || part.Equals(family + " Regular", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>"CascadiaCodeNFItalic.ttf" → "Cascadia Code NF Italic": the name Windows shows the font under.</summary>
    public static string FontName(string file)
    {
        var name = Path.GetFileNameWithoutExtension(file);
        return System.Text.RegularExpressions.Regex.Replace(name, @"(?<=[a-z])(?=[A-Z])|(?<=[A-Z]{2})(?=[A-Z][a-z])", " ");
    }

    public static async Task InstallFontAsync(Progress progress, CancellationToken cancel)
    {
        Log.Step(Lang.T("Шрифт Cascadia: узнаю свежую версию"));
        var tag = await Net.LatestTagAsync(FontRepo, cancel) ?? throw new InvalidOperationException(Lang.T("GitHub не ответил: свежая версия Cascadia неизвестна"));
        var version = Net.CleanTag(tag);
        var name = $"CascadiaCode-{version}.zip";
        var archive = await Kit.FetchAsync($"https://github.com/{FontRepo}/releases/download/{tag}/{name}", name, @"^CascadiaCode-(\d+\.\d+)\.zip$", "", progress, cancel);
        var fonts = Path.Combine(LocalAppData, "Microsoft", "Windows", "Fonts");
        Directory.CreateDirectory(fonts);
        using var zip = System.IO.Compression.ZipFile.OpenRead(archive);
        // the variable fonts: ttf\*.ttf, not ttf\static\ (the same fonts cut into weights) and not otf\ or woff2\
        var entries = zip.Entries.Where(e => System.Text.RegularExpressions.Regex.IsMatch(e.FullName.Replace('\\', '/'), @"(^|/)ttf/[^/]+\.ttf$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)).ToList();
        if (entries.Count == 0) throw new InvalidDataException(Lang.T("в архиве нет шрифтов ttf"));
        using var key = Registry.CurrentUser.CreateSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts");
        int skipped = 0, same = 0, written = 0;
        foreach (var entry in entries)
        {
            var target = Path.Combine(fonts, entry.Name);
            // the same file of the same release is in place already (and loaded by Windows, so it could not be overwritten anyway)
            if (File.Exists(target) && new FileInfo(target).Length == entry.Length)
            {
                key.SetValue(FontName(entry.Name) + " (TrueType)", target, RegistryValueKind.String);
                same++; continue;
            }
            // a family Windows has already (Cascadia Mono comes with Windows 11) is left to Windows: two fonts of one name fight
            if (FontInstalled(FontName(entry.Name)) && !File.Exists(target)) { skipped++; continue; }
            try { entry.ExtractToFile(target, true); }
            catch (IOException) { Log.Warn(Lang.F("   {0} занят (шрифт уже загружен) — оставляю прежний", entry.Name)); continue; }
            key.SetValue(FontName(entry.Name) + " (TrueType)", target, RegistryValueKind.String);
            AddFontResource(target);
            Log.Ok(Lang.F("   {0} — {1}", FontName(entry.Name), entry.Name));
            written++;
        }
        SendMessageTimeout(new IntPtr(0xFFFF), 0x001D, IntPtr.Zero, IntPtr.Zero, 0x0002, 2000, out _);
        if (same > 0) Log.Info(Lang.F("   уже стоят те же файлы: {0}", same));
        if (skipped > 0) Log.Info(Lang.F("   уже есть в Windows, не трогаю: {0}", skipped));
        Log.Ok(written > 0
            ? Lang.F("Шрифт Cascadia {0} установлен для пользователя: {1} файлов. В Windows Terminal — «Cascadia Code NF» или «Cascadia Mono NF» в профиле.", version, written)
            : Lang.F("Шрифт Cascadia {0} уже стоит для пользователя. В Windows Terminal — «Cascadia Code NF» или «Cascadia Mono NF» в профиле.", version));
    }

    [System.Runtime.InteropServices.DllImport("gdi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int AddFontResource(string file);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
}
