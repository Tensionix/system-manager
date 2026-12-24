using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AudionSystemManager.Core;
using Microsoft.Win32;

namespace AudionSystemManager.Kits;

/// <summary>
/// PYTHON, as Audion Setup for Python 3.12 did it, for the line chosen on the page - 3.12, 3.13 or 3.14: the python.org installer with a
/// ready set of keys - for all users, into its own folder (C:\Python312, C:\Python313, C:\Python314, so pip works without asking for rights),
/// the path at the front of the system PATH (the Store stubs in the user PATH no longer catch "python"), the py launcher, nothing extra (no
/// .py associations, no shortcuts, no documentation, no debug symbols) - and after it what usually breaks: which python answers in a console
/// and whether a Store stub catches it. The lines stand side by side; py -3.12, py -3.14 pick one. 3.12 is the default because the runtimes
/// inside the Audion projects are 3.12: the wheel tag (cp312) has to match.
/// The portable build is python.org's full archive of the same release (python-3.N.M-amd64.zip, the one the Python install manager takes):
/// the whole Python with pip, nothing installed. python.org stopped making Windows installers for 3.12 after 3.12.10 (later releases are
/// sources only), so the latest version is the newest one that has the file.
/// </summary>
public static class PythonKit
{
    public const string Id = "python";
    const string Ftp = "https://www.python.org/ftp/python/";

    /// <summary>The lines of Python the section installs; the first is the default and keeps the folders and keys it had before the others came.</summary>
    public static readonly string[] Lines = { "3.12", "3.13", "3.14" };

    /// <summary>The line the page works with.</summary>
    public static string Line(Settings s) => Lines.Contains(s.PythonLine) ? s.PythonLine : Lines[0];

    public static string PrimaryLine(Settings s) => Lines.Contains(s.PythonPrimary) ? s.PythonPrimary : Lines[0];

    public static bool InstallsIntoPath(Settings s) => Line(s) == PrimaryLine(s) && Wanted(s, "path");

    /// <summary>3.14 → 314: the folder names (C:\Python314, Portable\Python314).</summary>
    static string Digits(string line) => line.Replace(".", "");

    /// <summary>A key of the settings or of the latest versions for a line: 3.12 keeps the plain one ("python.target", "python.exe").</summary>
    static string Key(string name, string line) => line == Lines[0] ? name : $"{name}.{line}";

    public static string TargetKey(string line) => Key("python.target", line);
    public static string PortableKey(string line) => Key("python.portable", line);
    public static string VersionKey(string kind, string line) => Key("python." + kind, line);
    public static string TargetDefault(string line) => @"C:\Python" + Digits(line);
    public static string PortableDefault(string line) => Paths.PortableDefault(line == Lines[0] ? "Python" : "Python" + Digits(line));

    public static string TargetDir(Settings s) => s.Folder(TargetKey(Line(s)), TargetDefault(Line(s)));
    public static string PortableDir(Settings s) => s.Folder(PortableKey(Line(s)), PortableDefault(Line(s)));

    public static string? ExecutableFor(Settings settings, string line) => Pythons().Where(p => p.Version == line).Select(p => p.Path)
        .Append(settings.Folder(PortableKey(line), PortableDefault(line)))
        .Select(folder => Path.Combine(folder, "python.exe")).FirstOrDefault(File.Exists);
    public static string Pattern(string kind, string line) => $@"^python-({Regex.Escape(line)}\.\d+)-amd64\.{(kind == "zip" ? "zip" : "exe")}$";
    static string Url(string version, string kind) => $"{Ftp}{version}/python-{version}-amd64.{kind}";

    /// <summary>An option of the install: its key of the installer (or what the program does after it), the default, the caption and the tip.</summary>
    public sealed record Option(string Id, string Label, string Tip, bool OnByDefault);

    public static readonly Option[] Options =
    {
        new("path", "ДОБАВЛЯТЬ ОСНОВНОЙ PYTHON В PATH", "При установке основной версии её папки Python и Scripts добавляются в системный PATH. Установка других версий не меняет приоритет.", true),
        new("launcher", "ЛАУНЧЕР PY", "Include_launcher=1, InstallLauncherAllUsers=1: py.exe в C:\\Windows — вход, не зависящий от PATH: py -3.12, py -3.14 работают всегда и не путаются, когда рядом стоят несколько версий.", true),
        new("tcltk", "TCL/TK", "Include_tcltk=1: tkinter и IDLE. Без них не работают программы с окнами на tkinter.", true),
        new("associate", "АССОЦИАЦИИ .PY", "AssociateFiles=1: файлы .py открываются Python. По умолчанию выключено — .py остаются за тем, чем открывали раньше (редактором).", false),
        new("shortcuts", "ЯРЛЫКИ В «ПУСКЕ»", "Shortcuts=1: ярлыки Python, IDLE и документации в меню «Пуск». По умолчанию выключено.", false),
        new("doc", "ДОКУМЕНТАЦИЯ", "Include_doc=1: документация Python на диске. Не нужна на рабочей машине — есть docs.python.org; экономит место.", false),
        new("test", "ТЕСТЫ", "Include_test=1: набор тестов стандартной библиотеки (десятки мегабайт). Нужен только тем, кто собирает сам Python.", false),
        new("stubs", "УБРАТЬ ЗАГЛУШКИ МАГАЗИНА", "Заглушки Магазина — файлы python.exe и python3.exe нулевого размера в профиле: вместо Python они открывают Магазин. После установки программа их убирает и кладёт рядом с python.exe его копию python3.exe: заглушки возвращаются с каждым обновлением App Installer, но python3 тогда отвечает настоящий Python — его папка стоит в PATH раньше.", true),
        new("pip", "ОБНОВИТЬ PIP", "Установщик несёт тот pip, что был на момент сборки, и через полгода он устаревает. После установки pip обновляется до свежего.", true),
    };

    public static bool Wanted(Settings s, string id) => s.Option("python." + id, Options.First(o => o.Id == id).OnByDefault);

    // ------------------------------------------------------------ what is on the machine

    public sealed record Installed(string Version, string Path, string Scope);

    /// <summary>Every Python the registry knows (PEP 514), with those not in PATH: version, folder, for all or for the user.</summary>
    public static List<Installed> Pythons(bool machineOnly = false)
    {
        var found = new List<Installed>();
        foreach (var (hive, scope) in new[] { (RegistryHive.LocalMachine, "для всех"), (RegistryHive.CurrentUser, "для пользователя") })
        {
            if (machineOnly && hive != RegistryHive.LocalMachine) break;
            try
            {
                using var core = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64).OpenSubKey(@"SOFTWARE\Python\PythonCore");
                foreach (var tag in core?.GetSubKeyNames() ?? Array.Empty<string>())
                {
                    using var install = core!.OpenSubKey(tag + @"\InstallPath");
                    if (install?.GetValue("") is string path && path.Length > 0) found.Add(new Installed(tag, path.TrimEnd('\\'), scope));
                }
            }
            catch { }
        }
        return found;
    }

    /// <summary>The Store stubs: zero-size python*.exe in the profile that open the Store instead of running anything.</summary>
    public static List<string> StoreStubs()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps");
        try { return Directory.EnumerateFiles(dir, "python*.exe").Where(f => new FileInfo(f).Length == 0).ToList(); }
        catch { return new(); }
    }

    public static string? Launcher()
    {
        var windows = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "py.exe");
        return File.Exists(windows) ? windows : Exec.Which("py.exe");
    }

    /// <summary>The python3.exe that answers "python3" in a new console, and whether it is a Store stub.</summary>
    public static (string? Path, bool Stub) Python3InPath()
    {
        var path = Exec.Which("python3.exe");
        return (path, path != null && path.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The python.exe that answers "python" in a new console, and whether it is a Store stub.</summary>
    public static (string? Path, bool Stub) PythonInPath()
    {
        var path = Exec.Which("python.exe");
        return (path, path != null && path.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The installed Python of the line the page works with, as the registry knows it.</summary>
    public static string SystemExe(Settings s)
    {
        var entry = Pythons().FirstOrDefault(p => p.Version == Line(s));
        return entry != null ? Path.Combine(entry.Path, "python.exe") : "";
    }

    public static KitState State(Settings s)
    {
        var mode = s.Mode(Id);
        var kind = mode == "portable" ? "zip" : "exe";
        var exe = mode == "portable" ? Path.Combine(PortableDir(s), "python.exe") : SystemExe(s);
        var version = exe.Length > 0 ? Kit.FileVersion(exe) : "";
        var file = Kit.Downloaded(Pattern(kind, Line(s))).FirstOrDefault();
        return new KitState(Id, mode, version.Length > 0, version, version.Length > 0 ? exe : "", Versions.Of(VersionKey(kind, Line(s))), file.Path ?? "", file.Version ?? "");
    }

    // ------------------------------------------------------------ the latest

    /// <summary>
    /// The newest release of a line that has the file of this kind at python.org (exe - the installer, zip - the full portable archive):
    /// the folders of the release list are read, and the newest are asked one by one until a file is there.
    /// </summary>
    public static async Task<Latest?> LatestAsync(string kind, string line, CancellationToken cancel)
    {
        var html = await Net.GetTextAsync(Ftp, 30, cancel);
        var versions = Regex.Matches(html, $@"href=""({Regex.Escape(line)}\.\d+)/""").Select(m => m.Groups[1].Value).Distinct()
            .OrderByDescending(v => v, Comparer<string>.Create(Net.Compare)).ToList();
        foreach (var v in versions)
            if (await Net.ExistsAsync(Url(v, kind), cancel)) return new Latest(v, Url(v, kind));
        return null;
    }

    public static async Task<string> DownloadAsync(Settings s, string kind, Progress progress, CancellationToken cancel)
    {
        var line = Line(s);
        Log.Step(Lang.F("Python {0}: узнаю свежую версию с установщиком для Windows", line));
        var latest = await LatestAsync(kind, line, cancel) ?? throw new InvalidOperationException(Lang.T("python.org не ответил: свежая версия Python неизвестна"));
        Versions.Put(VersionKey(kind, line), latest);
        var name = $"python-{latest.Version}-amd64.{kind}";
        Log.Info(Lang.F("свежая версия: {0}, файл: {1}", latest.Version, name));
        return await Kit.FetchAsync(latest.Url, name, Pattern(kind, line), "", progress, cancel);
    }

    // ------------------------------------------------------------ install for the machine

    /// <summary>The keys of the installer, from the options: each means what the old script said it means.</summary>
    public static List<string> Arguments(Settings s, string target)
    {
        string On(string id) => Wanted(s, id) ? "1" : "0";
        return new List<string>
        {
            "/quiet",
            "InstallAllUsers=1",
            $"TargetDir=\"{target}\"",
            "PrependPath=" + (InstallsIntoPath(s) ? "1" : "0"),
            "AppendPath=0",
            "Include_launcher=" + On("launcher"),
            "InstallLauncherAllUsers=" + On("launcher"),
            "AssociateFiles=" + On("associate"),
            "Shortcuts=" + On("shortcuts"),
            "Include_doc=" + On("doc"),
            "Include_debug=0",
            "Include_symbols=0",
            "Include_test=" + On("test"),
            "Include_pip=1",
            "Include_tcltk=" + On("tcltk"),
        };
    }

    public static async Task InstallAsync(Settings s, bool force, Progress progress, Action<bool> stoppable, CancellationToken cancel)
    {
        // The Python of the line is there and no newer installer exists: the installer is not needed, nor its download.
        var line = Line(s);
        var present = Pythons().FirstOrDefault(p => p.Version == line);
        var latest = Versions.Of(VersionKey("exe", line));
        if (present != null && !force)
        {
            var have = Kit.FileVersion(Path.Combine(present.Path, "python.exe"));
            if (have.Length > 0 && latest.Length > 0 && !Net.IsNewer(latest, have))
            {
                Log.Ok(Lang.F("Python {0} уже установлен: {1}", have, present.Path));
                await AfterInstallAsync(s, Path.Combine(present.Path, "python.exe"), cancel);
                return;
            }
        }
        var setup = await Kit.TakeOrDownloadAsync(Pattern("exe", line), latest, () => DownloadAsync(s, "exe", progress, cancel));
        var version = Net.Number(Path.GetFileName(setup));
        var target = TargetDir(s);
        Log.Step(Lang.F("Python: дистрибутив {0} (версия {1}), папка {2}", Path.GetFileName(setup), version, target));
        ShowState();
        var same = Pythons().FirstOrDefault(p => p.Version == line);
        if (same != null && !force)
        {
            var have = Kit.FileVersion(Path.Combine(same.Path, "python.exe"));
            if (have.Length == 0 || !Net.IsNewer(version, have))
            {
                Log.Ok(Lang.F("Python {0} уже установлен: {1}", have.Length > 0 ? have : line, same.Path));
                await AfterInstallAsync(s, Path.Combine(same.Path, "python.exe"), cancel);
                return;
            }
            Log.Info(Lang.F("установлен {0}, ставлю {1} поверх (та же линия {2}, пакеты остаются)", have, version, line));
        }
        var log = Paths.InstallerLog("python-setup");
        var arguments = Arguments(s, target);
        Log.Step(Lang.F("Ставлю Python {0}", version));
        Log.Info(Path.GetFileName(setup) + " " + string.Join(' ', arguments));
        Log.Info(Lang.T("Windows спросит права администратора: установка для всех пользователей и запись в системный PATH."));
        progress("install", 0, 0);
        stoppable(false);
        var code = await Exec.RunElevatedAsync(setup, string.Join(' ', arguments) + $" /log \"{log}\"");
        stoppable(true);
        if (code == Exec.Declined) throw new InvalidOperationException(Lang.T("права администратора не даны: ничего не установлено"));
        if (code != 0)
        {
            foreach (var error in Kit.LogErrors(log)) Log.Raw(error);
            throw new InvalidOperationException(Lang.F("установщик вернул код {0} — Python не установлен. Подробности: {1}", code, log));
        }
        var exe = Path.Combine(target, "python.exe");
        if (!File.Exists(exe)) throw new InvalidOperationException(Lang.F("установщик отработал, но {0} не появился", exe));
        Log.Ok(Lang.F("поставлен: {0}", exe));
        await AfterInstallAsync(s, exe, cancel);
        Log.Ok(Lang.F("Готово. Python {0} стоит в {1}", Kit.FileVersion(exe), target));
        Log.Info(Lang.F("В уже открытых окнах PATH прежний — новые консоли увидят его сразу. Окружение под задачу: py -{0} -m venv .venv", line));
    }

    static void ShowState()
    {
        foreach (var p in Pythons()) Log.Info($"   Python {p.Version,-6} {Lang.T(p.Scope),-18} {p.Path}");
        if (Pythons().Count == 0) Log.Info(Lang.T("   установленного Python нет"));
        Log.Info(Lang.F("   лаунчер py: {0}", Launcher() ?? Lang.T("нет")));
        var (path, stub) = PythonInPath();
        Log.Info(Lang.F("   python в PATH: {0}", path == null ? Lang.T("нет") : stub ? path + Lang.T(" — это заглушка Магазина") : path));
    }

    /// <summary>What comes after the installer, as the user: the Store stubs go, PATH is read fresh, the versions are shown, pip is updated.</summary>
    static async Task AfterInstallAsync(Settings s, string exe, CancellationToken cancel)
    {
        if (InstallsIntoPath(s) && Wanted(s, "stubs"))
        {
            Log.Step(Lang.T("Убираю заглушки Магазина"));
            var stubs = StoreStubs();
            if (stubs.Count == 0) Log.Info(Lang.T("   их нет"));
            foreach (var file in stubs)
            {
                try { File.Delete(file); Log.Ok(Lang.F("   убрана: {0}", Path.GetFileName(file))); }
                catch (Exception ex)
                {
                    Log.Warn(Lang.F("   не смог убрать {0}: {1}", Path.GetFileName(file), ex.Message));
                    Log.Info(Lang.T("   Параметры → Приложения → Дополнительные параметры приложения → Псевдонимы выполнения приложений: выключить python.exe и python3.exe"));
                }
            }
            await Python3BesideAsync(exe);
        }
        if (InstallsIntoPath(s) && Exec.Which("python.exe") is { } first && PythonPath.Same(first, exe))
            PythonPath.SetLauncherDefault(PrimaryLine(s));
        Log.Step(Lang.T("Проверяю"));
        if (Launcher() is { } py)
        {
            Log.Info(Lang.F("   py: {0}", py));
            await Exec.RunAsync(py, "--list", l => Log.Raw("   " + l.Trim()), cancel);
        }
        else Log.Warn(Lang.T("   py.exe не найден — проверьте установку"));
        var (path, stub) = PythonInPath();
        if (path != null) { if (stub) Log.Warn(Lang.F("   python: {0} — всё ещё заглушка!", path)); else Log.Info(Lang.F("   python: {0}", path)); }
        var (path3, stub3) = Python3InPath();
        if (path3 != null) { if (stub3) Log.Warn(Lang.F("   python3: {0} — всё ещё заглушка!", path3)); else Log.Info(Lang.F("   python3: {0}", path3)); }
        if (Wanted(s, "pip")) await UpgradePipAsync(exe, cancel);
    }

    /// <summary>
    /// python3.exe beside python.exe - a copy of it. The Store stubs come back whenever App Installer is updated: they are the aliases of
    /// its PythonRedirector, and Windows registers them again with the package. python.org puts no python3.exe, so "python3" fell to the
    /// stub and opened the Store with the newest Python. A python3.exe in the folder of the installed Python stands before the stubs (the
    /// system PATH comes before the user's), so python3 answers by the real Python whatever App Installer does. Renewed at every install:
    /// the copy follows python.exe of the release.
    /// </summary>
    static async Task Python3BesideAsync(string exe)
    {
        var copy = Path.Combine(Path.GetDirectoryName(exe)!, "python3.exe");
        if (Writable(Path.GetDirectoryName(exe)!))
        {
            try { File.Copy(exe, copy, true); Log.Ok(Lang.F("   python3: {0} — заглушка Магазина его больше не перехватит", copy)); }
            catch (Exception ex) { Log.Warn(Lang.F("   не смог положить {0}: {1}", copy, ex.Message)); }
            return;
        }
        Log.Info(Lang.T("   Python стоит там, куда обычному пользователю писать нельзя: Windows спросит права администратора."));
        var code = await Exec.RunElevatedAsync(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/d /c copy /y \"{exe}\" \"{copy}\" >nul");
        if (code == 0) Log.Ok(Lang.F("   python3: {0} — заглушка Магазина его больше не перехватит", copy));
        else Log.Warn(Lang.F("   не смог положить {0}: код {1}", copy, code));
    }

    static readonly Dictionary<string, string> Utf8 = new() { ["PYTHONUTF8"] = "1", ["PYTHONIOENCODING"] = "utf-8", ["PIP_DISABLE_PIP_VERSION_CHECK"] = "1" };

    public static async Task<string> PipVersionAsync(string exe, CancellationToken cancel = default)
    {
        var r = await Exec.RunAsync(exe, "-m pip --version", null, cancel, environment: Utf8, timeoutMs: 60000);
        var m = Regex.Match(r.Out, @"pip\s+([\d.]+)");
        return r.Ok && m.Success ? m.Groups[1].Value : "";
    }

    /// <summary>
    /// pip of one Python to the latest. Where the user cannot write (a Python in Program Files) pip runs with administrator rights, through
    /// cmd that writes its output to a file - an elevated program gives no output to this window. A failure is thrown, so the operation
    /// ends as failed, not as done: "already the latest" is said only after pip itself answered that it succeeded.
    /// </summary>
    public static async Task UpgradePipAsync(string exe, CancellationToken cancel)
    {
        var before = await PipVersionAsync(exe, cancel);
        if (before.Length == 0) { Log.Info(Lang.F("   {0}: pip не установлен, пропускаю", exe)); return; }
        Log.Step(Lang.F("Обновляю pip: {0} (сейчас {1})", exe, before));
        var site = Path.Combine(Path.GetDirectoryName(exe)!, "Lib", "site-packages");
        int code;
        if (Writable(site))
        {
            // a portable Python is not in PATH by design: pip's warning about its Scripts folder says nothing new
            var r = await Exec.RunAsync(exe, "-m pip install --upgrade pip --disable-pip-version-check --no-warn-script-location", l => Log.Raw("   " + l), cancel, environment: Utf8);
            code = r.Code;
        }
        else
        {
            var log = Paths.InstallerLog("pip");
            Log.Info(Lang.T("   Python стоит там, куда обычному пользователю писать нельзя: Windows спросит права администратора."));
            code = await Exec.RunElevatedAsync(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                $"/d /c \"\"{exe}\" -m pip install --upgrade pip --disable-pip-version-check > \"{log}\" 2>&1\"");
            if (File.Exists(log)) foreach (var line in File.ReadAllLines(log)) Log.Raw("   " + line);
            if (code == Exec.Declined) throw new InvalidOperationException(Lang.T("права администратора не даны: pip не обновлён"));
        }
        if (code != 0) throw new InvalidOperationException(Lang.F("pip не обновлён: {0} вернул код {1}", exe, code));
        var after = await PipVersionAsync(exe, cancel);
        if (after.Length > 0 && after != before) Log.Ok(Lang.F("   pip {0} → {1}", before, after));
        else Log.Ok(Lang.F("   pip {0} — уже свежий", after.Length > 0 ? after : before));
    }

    static bool Writable(string dir)
    {
        try
        {
            if (!Directory.Exists(dir)) return false;
            var probe = Path.Combine(dir, ".audion-write-probe");
            File.WriteAllText(probe, "probe");
            File.Delete(probe);
            return true;
        }
        catch { return false; }
    }

    /// <summary>
    /// pip of every Python the py launcher knows - not just the one that happens to come first in PATH: when 3.13 arrives, both are
    /// updated. The embedded runtimes inside the Audion projects are not there: they are embeddable, they have no pip and should not.
    /// </summary>
    public static async Task UpgradeAllPipAsync(CancellationToken cancel)
    {
        var py = Launcher() ?? throw new InvalidOperationException(Lang.T("лаунчер py.exe не найден — Python в системе не установлен"));
        Log.Step(Lang.T("Обновление pip у всех Python, которые знает лаунчер py"));
        var r = await Exec.RunAsync(py, "--list-paths", null, cancel);
        var exes = new List<(string Version, string Exe)>();
        foreach (var line in r.Out.Split('\n'))
        {
            var m = Regex.Match(line, @"^\s*-V:([\d.]+)\S*\s+\*?\s*(.+\\python\.exe)\s*$", RegexOptions.IgnoreCase);
            if (m.Success) exes.Add((m.Groups[1].Value, m.Groups[2].Value.Trim()));
        }
        if (exes.Count == 0) throw new InvalidOperationException(Lang.T("лаунчер py не показал ни одной установки"));
        foreach (var (version, exe) in exes) Log.Info($"   Python {version,-6} {exe}");
        // one Python that fails does not stop the others; the operation ends failed when any did
        var failed = new List<string>();
        foreach (var (_, exe) in exes)
        {
            try { await UpgradePipAsync(exe, cancel); }
            catch (Exception ex) when (ex is not OperationCanceledException) { Log.Warn("   " + ex.Message); failed.Add(exe); }
        }
        if (failed.Count > 0) throw new InvalidOperationException(Lang.F("pip не обновлён у {0} из {1}: {2}", failed.Count, exes.Count, string.Join(", ", failed)));
    }

    // ------------------------------------------------------------ portable

    /// <summary>
    /// The portable Python: the full archive of python.org unpacked into its folder (without Doc\ unless the documentation is asked for).
    /// An update keeps the owner's packages: Lib\site-packages and Scripts\ of the previous build move over to the new one - a newer 3.N.M of
    /// the same line keeps the same ABI; every line has a folder of its own. Then pip is updated.
    /// </summary>
    public static async Task DeployAsync(Settings s, Progress progress, CancellationToken cancel)
    {
        var line = Line(s);
        var dir = PortableDir(s);
        if (Kit.FolderProblem(dir, "python.exe") is { } problem) throw new InvalidOperationException(problem);
        var running = Exec.RunningFrom(dir, "python", "pythonw");
        if (running.Count > 0) throw new InvalidOperationException(Lang.F("портативный Python запущен (PID {0}) — закройте его и повторите", running[0].Pid));
        var archive = await Kit.TakeOrDownloadAsync(Pattern("zip", line), Versions.Of(VersionKey("zip", line)), () => DownloadAsync(s, "zip", progress, cancel));
        Kit.RefuseOlder("Python", Kit.FileVersion(Path.Combine(dir, "python.exe")), Net.Number(Path.GetFileName(archive)));
        var skip = Wanted(s, "doc") ? null : new[] { "Doc" };
        // the owner's packages and their commands go over to the new build; a failed update gives them back to the previous one
        var keep = new[] { Path.Combine("Lib", "site-packages"), "Scripts" };
        await Task.Run(() => Kit.Deploy(archive, dir, "python.exe", false, skip, keep, progress, cancel), cancel);
        var exe = Path.Combine(dir, "python.exe");
        Log.Ok(Lang.F("Портативный Python {0}: {1}", Kit.FileVersion(exe), exe));
        if (Wanted(s, "pip")) await UpgradePipAsync(exe, cancel);
        Log.Info(Lang.F("Ставить его не нужно и в реестр он не пишет: py -{0} его не видит, запуск — полным путём к python.exe. Окружение под задачу: python -m venv .venv", line));
    }

    public static bool Start(Settings s, bool portable)
    {
        var exe = portable ? Path.Combine(PortableDir(s), "python.exe") : SystemExe(s);
        return exe.Length > 0 && File.Exists(exe) && Exec.Launch(exe, "", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
    }
}
