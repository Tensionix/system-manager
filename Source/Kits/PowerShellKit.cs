using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AudionSystemManager.Core;
using Microsoft.Win32;

namespace AudionSystemManager.Kits;

/// <summary>
/// POWERSHELL 7, as Audion Setup for PowerShell 7 did it. WinGet installs the same MSI, but with its defaults; the options are the public
/// properties of the package, and their names are read out of the package itself (its Component and InstallExecuteSequence tables), not
/// invented. The choice survives updates: the package keeps it in PREVIOUS_* and puts it back on the next install, whoever installs it.
/// What is enabled is read where the installer writes its own set: HKLM\SOFTWARE\Microsoft\PowerShellCore\InstallerProperties.
/// The installed one comes from the LTS channel; the portable build is the zip of the latest stable release,
/// unpacked into a folder.
/// </summary>
public static class PowerShellKit
{
    public const string Id = "pwsh";
    public const string Repo = "PowerShell/PowerShell";
    const string PropertiesKey = @"SOFTWARE\Microsoft\PowerShellCore\InstallerProperties";

    public static string SystemExe => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PowerShell", "7", "pwsh.exe");
    public static string PortableDir(Settings s) => s.Folder("pwsh.portable", Paths.PortableDefault("PowerShell"));

    public static string AssetName(string version, string kind) => $"PowerShell-{version}-win-x64.{kind}";
    static string Pattern(string kind) => @"^PowerShell-(\d+\.\d+\.\d+)-win-x64\." + kind + "$";
    static string Url(string version, string name) => $"https://github.com/{Repo}/releases/download/v{version}/{name}";

    // ------------------------------------------------------------ the options of the package

    /// <summary>An option of the MSI: its public properties, the names the installer records it under, and whether it is on by default.</summary>
    public sealed record Option(string Id, string[] Properties, string[] Recorded, string Label, string Tip, bool OnByDefault);

    public static readonly Option[] Options =
    {
        new("explorer", new[] { "ADD_EXPLORER_CONTEXT_MENU_OPENPOWERSHELL" }, new[] { "AddExplorerContextMenuOpenPowerShell" },
            "ОТКРЫТЬ ЗДЕСЬ", "Пункт «Открыть здесь PowerShell 7» в меню папок Проводника (свойство ADD_EXPLORER_CONTEXT_MENU_OPENPOWERSHELL).", true),
        new("runps1", new[] { "ADD_FILE_CONTEXT_MENU_RUNPOWERSHELL" }, new[] { "AddFileContextMenuRunPowerShell" },
            "ВЫПОЛНИТЬ .PS1", "Пункт «Выполнить с помощью PowerShell 7» в меню файлов .ps1 (свойство ADD_FILE_CONTEXT_MENU_RUNPOWERSHELL). WinGet его не ставит.", true),
        new("path", new[] { "ADD_PATH" }, new[] { "AddToPath" },
            "ДОБАВИТЬ POWERSHELL В СИСТЕМНЫЙ PATH", "Применяется установщиком MSI. После установки путь виден в новых консолях.", true),
        new("manifest", new[] { "REGISTER_MANIFEST" }, new[] { "RegisterManifest" },
            "ЖУРНАЛ СОБЫТИЙ", "Манифест журнала событий Windows: сообщения PowerShell видны в «Просмотре событий» (свойство REGISTER_MANIFEST).", true),
        new("mu", new[] { "USE_MU", "ENABLE_MU" }, new[] { "UseMU", "EnableMU" },
            "MICROSOFT UPDATE", "Обновления через Microsoft Update и WSUS (свойства USE_MU и ENABLE_MU): PowerShell обновляется вместе с Windows. Главное, чего не даёт WinGet: без этого он сам не обновляется.", true),
        new("remoting", new[] { "ENABLE_PSREMOTING" }, new[] { "EnablePSRemoting" },
            "УДАЛЁННОЕ ВЗАИМОДЕЙСТВИЕ", "Enable-PSRemoting (свойство ENABLE_PSREMOTING): открывает слушателя WinRM, к машине можно подключаться удалённо. " +
            "Поэтому включается только по прямой просьбе. Однажды включённое переживает обновления само; выключение здесь не останавливает WinRM — для этого Disable-PSRemoting.", false),
        new("telemetry", new[] { "DISABLE_TELEMETRY" }, new[] { "DisableTelemetry" },
            "БЕЗ ТЕЛЕМЕТРИИ", "Отключить телеметрию PowerShell (свойство DISABLE_TELEMETRY: переменная POWERSHELL_TELEMETRY_OPTOUT). " +
            "Если телеметрию отключали раньше, программа это видит и не включает её обратно.", false),
    };

    /// <summary>The set the installer recorded the last time it ran (empty when PowerShell 7 was never installed by its MSI).</summary>
    public static Dictionary<string, string> Recorded()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var key = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(PropertiesKey);
            if (key == null) return result;
            foreach (var name in key.GetValueNames()) result[name] = Convert.ToString(key.GetValue(name)) ?? "";
        }
        catch { }
        return result;
    }

    /// <summary>What is on now, by the record of the installer (remoting also needs WinRM to run).</summary>
    public static Dictionary<string, bool> Enabled()
    {
        var saved = Recorded();
        var state = new Dictionary<string, bool>();
        foreach (var o in Options) state[o.Id] = o.Recorded.All(r => saved.TryGetValue(r, out var v) && v == "1");
        if (state["remoting"]) state["remoting"] = WinRmRunning();
        var dir = Path.GetDirectoryName(SystemExe)!;
        var path = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.Machine) ?? "";
        state["path"] = path.Split(';').Any(entry => PythonPath.Same(entry, dir));
        return state;
    }

    static bool WinRmRunning() => Scm.State("WinRM") == "RUNNING";

    /// <summary>
    /// The default of an option on this machine: the five are on; remoting and telemetry follow what the installer recorded, so the
    /// window never switches them silently.
    /// </summary>
    public static bool DefaultOf(Option o, Dictionary<string, string> recorded) =>
        o.OnByDefault || o.Recorded.All(r => recorded.TryGetValue(r, out var v) && v == "1");

    public static bool Wanted(Settings s, Option o, Dictionary<string, string> recorded) => s.Option("pwsh." + o.Id, DefaultOf(o, recorded));

    // ------------------------------------------------------------ state

    public static KitState State(Settings s)
    {
        var mode = s.Mode(Id);
        var kind = mode == "portable" ? "zip" : "msi";
        var exe = mode == "portable" ? Path.Combine(PortableDir(s), "pwsh.exe") : SystemExe;
        var version = Kit.FileVersion(exe);
        var file = Kit.Downloaded(Pattern(kind)).FirstOrDefault();
        return new KitState(Id, mode, version.Length > 0, version, version.Length > 0 ? exe : "", Versions.Of(Key(kind)), file.Path ?? "", file.Version ?? "");
    }

    /// <summary>The key of the latest release with the MSI: the installed PowerShell is measured against it, the portable one against the latest release ("pwsh").</summary>
    public const string MsiKey = "pwsh.msi";

    static string Key(string kind) => kind == "msi" ? MsiKey : Id;

    public static async Task<Latest?> LatestAsync(CancellationToken cancel)
    {
        var tag = await Net.LatestTagAsync(Repo, cancel);
        return tag == null ? null : new Latest(Net.CleanTag(tag));
    }

    /// <summary>
    /// Resolve the MSI from the official LTS feed. A newer stable Store release never changes the chosen channel.
    /// </summary>
    public static async Task<Latest?> LatestMsiAsync(CancellationToken cancel)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(await Net.GetTextAsync("https://aka.ms/pwsh-buildinfo-lts", 30, cancel));
            if (doc.RootElement.TryGetProperty("ReleaseTag", out var lts) && lts.GetString() is { Length: > 0 } ltsTag)
                return await FirstWithMsiAsync(new[] { Net.CleanTag(ltsTag) }, url => Net.ExistsAsync(url, cancel));
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { throw; }
        catch (Exception ex) { Log.Info(Lang.F("выпуск LTS PowerShell не узнан: {0}", ex.Message.Split('\n')[0])); }
        return null;
    }

    /// <summary>The first of the versions whose release has the MSI (asked by HEAD), with its address; null when none has it.</summary>
    public static async Task<Latest?> FirstWithMsiAsync(IEnumerable<string> versions, Func<string, Task<bool>> exists)
    {
        foreach (var version in versions.Distinct())
        {
            var url = Url(version, AssetName(version, "msi"));
            if (await exists(url)) return new Latest(version, url);
        }
        return null;
    }

    // ------------------------------------------------------------ download

    /// <summary>The installer (msi) or the portable build (zip) of the latest release into Download\, checked against the release's hashes.sha256.</summary>
    public static async Task<string> DownloadAsync(string kind, Progress progress, CancellationToken cancel)
    {
        Latest latest;
        if (kind == "msi")
        {
            Log.Step(Lang.T("PowerShell 7: проверяю выпуск LTS с MSI"));
            latest = await LatestMsiAsync(cancel) ?? throw new InvalidOperationException(Lang.T("MSI для текущего выпуска PowerShell LTS недоступен. Проверь соединение или открой официальный список выпусков."));
        }
        else
        {
            Log.Step(Lang.T("PowerShell 7: узнаю свежую версию"));
            latest = await LatestAsync(cancel) ?? throw new InvalidOperationException(Lang.T("GitHub не ответил: свежая версия PowerShell неизвестна"));
        }
        Versions.Put(Key(kind), latest);
        var name = AssetName(latest.Version, kind);
        Log.Info(Lang.F("свежая версия: {0}, файл: {1}", latest.Version, name));
        var sha = await HashAsync(latest.Version, name, cancel);
        return await Kit.FetchAsync(Url(latest.Version, name), name, Pattern(kind), sha, progress, cancel);
    }

    /// <summary>The release lists the SHA-256 of every file in hashes.sha256; "" when that file is not there (the download is then not checked).</summary>
    static async Task<string> HashAsync(string version, string name, CancellationToken cancel)
    {
        try
        {
            var text = await Net.GetTextAsync(Url(version, "hashes.sha256"), 30, cancel);
            foreach (var line in text.Split('\n'))
            {
                var m = Regex.Match(line.Trim(), @"^([0-9A-Fa-f]{64})\s+\*?(.+)$");
                if (m.Success && m.Groups[2].Value.Trim().Equals(name, StringComparison.OrdinalIgnoreCase)) return m.Groups[1].Value;
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { throw; }
        catch (Exception ex) { Log.Warn(Lang.F("суммы релиза не прочитаны ({0}): файл не будет проверен", ex.Message)); }
        return "";
    }

    // ------------------------------------------------------------ install for the machine

    /// <summary>
    /// Installs PowerShell 7 from the newest MSI in Download\ (downloading the latest when there is none) with the chosen options; when the
    /// same version is installed, the options are added to it (REINSTALL=ALL). Nothing to do - says so, unless <paramref name="force"/>.
    /// msiexec runs with administrator rights: Windows asks UAC for it.
    /// </summary>
    public static async Task InstallAsync(Settings s, bool force, Progress progress, Action<bool> stoppable, CancellationToken cancel)
    {
        await InstallPackageAsync(s, force, progress, stoppable, cancel);
        ProfileIfWanted(s);
    }

    static async Task InstallPackageAsync(Settings s, bool force, Progress progress, Action<bool> stoppable, CancellationToken cancel)
    {
        // Nothing to install - the latest is there with the chosen options: no download at all.
        var installedNow = Kit.FileVersion(SystemExe);
        var latest = Versions.Of(MsiKey);
        if (!force && installedNow.Length > 0 && latest.Length > 0 && !Net.IsNewer(latest, installedNow)
            && Options.All(o => Wanted(s, o, Recorded()) == Enabled()[o.Id]))
        {
            Log.Ok(Lang.F("PowerShell {0} — последняя версия, и все опции такие, как выбрано: ставить нечего.", installedNow));
            return;
        }
        var msi = await Kit.TakeOrDownloadAsync(Pattern("msi"), latest, () => DownloadAsync("msi", progress, cancel));
        var packageVersion = Msi.ProductVersion(msi);
        if (packageVersion.Length == 0) packageVersion = Net.Number(Path.GetFileName(msi));
        Log.Step(Lang.F("PowerShell 7: пакет {0} (версия {1})", Path.GetFileName(msi), packageVersion));

        var installed = Kit.FileVersion(SystemExe);
        var recorded = Recorded();
        var enabled = Enabled();
        Log.Info(installed.Length > 0 ? Lang.F("установлен: PowerShell {0}", installed) : Lang.T("PowerShell 7 не установлен"));
        var same = installed.Length > 0 && Net.Compare(installed, packageVersion) == 0;
        var changes = Options.Where(o => Wanted(s, o, recorded) != enabled[o.Id]).ToList();
        if (same && changes.Count == 0 && !force)
        {
            Log.Ok(Lang.F("PowerShell {0} уже стоит, и все опции такие, как выбрано.", packageVersion));
            return;
        }
        if (installed.Length > 0 && Net.IsNewer(installed, packageVersion) && !force)
            throw new InvalidOperationException(Lang.F("установлен PowerShell {0}, а в загрузках более старый {1}: скачайте свежий", installed, packageVersion));

        var properties = new List<string>();
        foreach (var o in Options)
        {
            var on = Wanted(s, o, recorded);
            foreach (var p in o.Properties) properties.Add($"{p}={(on ? 1 : 0)}");
        }
        var log = Paths.InstallerLog("msiexec-pwsh");
        var arguments = $"/i \"{msi}\" /quiet /norestart /l*v \"{log}\" " + string.Join(' ', properties);
        // The same version: an ordinary install would do nothing. Reinstalling every component applies the properties to what is installed.
        if (same) arguments += " REINSTALL=ALL REINSTALLMODE=amus";
        Log.Step(same ? Lang.F("Доустанавливаю опции к PowerShell {0}", packageVersion) : Lang.F("Ставлю PowerShell {0}", packageVersion));
        Log.Info("msiexec " + string.Join(' ', properties) + (same ? " REINSTALL=ALL REINSTALLMODE=amus" : ""));
        if (Wanted(s, Options.First(o => o.Id == "remoting"), recorded) && !enabled["remoting"])
            Log.Warn(Lang.T("удалённое взаимодействие: служба WinRM будет запущена"));
        Log.Info(Lang.T("Windows спросит права администратора: установка идёт для всей машины."));
        progress("install", 0, 0);
        stoppable(false);
        var code = await Exec.RunElevatedAsync("msiexec.exe", arguments);
        stoppable(true);
        if (code == Exec.Declined) throw new InvalidOperationException(Lang.T("права администратора не даны: ничего не установлено"));
        if (code is not (0 or 3010))
        {
            foreach (var line in Kit.LogErrors(log)) Log.Raw(line);
            throw new InvalidOperationException(Lang.F("msiexec вернул код {0}. Подробности: {1}", code, log));
        }
        if (code == 3010) Log.Warn(Lang.T("установщик просит перезагрузку — это нормально, опции уже применены"));

        Log.Step(Lang.T("Проверяю"));
        var now = Kit.FileVersion(SystemExe);
        if (now.Length == 0) throw new InvalidOperationException(Lang.T("после установки pwsh.exe не найден"));
        Log.Info(Lang.F("PowerShell {0} — {1}", now, SystemExe));
        var after = Enabled();
        foreach (var o in Options)
        {
            var text = $"   {Lang.T(o.Label)}: {(after[o.Id] ? Lang.T("включено") : Lang.T("нет"))}";
            if (after[o.Id] == Wanted(s, o, Recorded())) Log.Ok(text); else Log.Warn(text);
        }
        Log.Ok(Lang.F("Готово. Лог установки: {0}", log));
        Log.Info(Lang.T("Обновления придут через Windows Update вместе с остальными продуктами Microsoft; выбор опций сохранён в пакете — следующая версия встанет с теми же галочками."));
    }

    // ------------------------------------------------------------ portable

    public static async Task DeployAsync(Settings s, Progress progress, CancellationToken cancel)
    {
        var dir = PortableDir(s);
        if (Kit.FolderProblem(dir, "pwsh.exe") is { } problem) throw new InvalidOperationException(problem);
        var running = Exec.RunningFrom(dir, "pwsh");
        if (running.Count > 0) throw new InvalidOperationException(Lang.F("портативный PowerShell запущен (PID {0}) — закройте его и повторите", running[0].Pid));
        var archive = await Kit.TakeOrDownloadAsync(Pattern("zip"), Versions.Of(Id), () => DownloadAsync("zip", progress, cancel));
        var version = Net.Number(Path.GetFileName(archive));
        var current = Kit.FileVersion(Path.Combine(dir, "pwsh.exe"));
        Kit.RefuseOlder("PowerShell", current, version);
        if (current.Length > 0 && Net.Compare(current, version) == 0)
            Log.Info(Lang.F("в папке уже PowerShell {0}: разворачиваю заново поверх", current));
        await Task.Run(() => Kit.Deploy(archive, dir, "pwsh.exe", false, null, Array.Empty<string>(), progress, cancel), cancel);
        Log.Ok(Lang.F("Портативный PowerShell {0}: {1}", Kit.FileVersion(Path.Combine(dir, "pwsh.exe")), Path.Combine(dir, "pwsh.exe")));
        Log.Info(Lang.T("Ставить его не нужно: папку можно унести целиком. Профиль и модули пользователя он берёт из «Документов», как и установленный."));
        ProfileIfWanted(s);
    }

    // ------------------------------------------------------------ the profile

    /// <summary>
    /// The author's settings after an install or an unpacking: the Audion profile when its box is ticked (the default); unticked - PowerShell
    /// goes in clean and the profile on the machine is left alone. A profile changed since this program put it stays: an update does not take
    /// the owner's edits away (ПЕРЕНЕСТИ ПРОФИЛЬ puts the Audion one over it).
    /// </summary>
    static void ProfileIfWanted(Settings s)
    {
        if (!s.Option("pwsh.profile", true)) Log.Info(Lang.T("Настройки автора выключены: профиль не трогаю, PowerShell 7 стоит чистым."));
        else if (Kit.ChangedSincePut(ProfilePath)) Kit.SayKept(ProfilePath);
        else ApplyProfile();
    }

    /// <summary>The profile of PowerShell 7 for this user and its console (the installed and the portable PowerShell share it).</summary>
    public static string ProfilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PowerShell", "Microsoft.PowerShell_profile.ps1");
    public static string PresetProfile => Path.Combine(Paths.Presets, "PowerShell", "Microsoft.PowerShell_profile.ps1");

    /// <summary>The Audion profile into Documents\PowerShell; the previous one is set aside beside it with the time in its name.</summary>
    public static void ApplyProfile()
    {
        Log.Step(Lang.T("PowerShell: профиль Audion"));
        if (!File.Exists(PresetProfile)) throw new FileNotFoundException(Lang.F("в наборе нет профиля: {0}", PresetProfile));
        Directory.CreateDirectory(Path.GetDirectoryName(ProfilePath)!);
        Kit.Backup(ProfilePath);
        File.Copy(PresetProfile, ProfilePath, true);
        Kit.RememberPut(ProfilePath);
        Log.Ok(Lang.F("профиль: {0}", ProfilePath));
        Log.Info(Lang.T("Действует в новых окнах PowerShell 7."));
    }

    /// <summary>The profile of this machine becomes the preset (the previous preset is set aside).</summary>
    public static void CaptureProfile()
    {
        Log.Step(Lang.T("PowerShell: беру профиль с машины"));
        if (!File.Exists(ProfilePath)) throw new InvalidOperationException(Lang.F("на этой машине нет профиля PowerShell 7: {0}", ProfilePath));
        Directory.CreateDirectory(Path.GetDirectoryName(PresetProfile)!);
        Kit.Backup(PresetProfile);
        File.Copy(ProfilePath, PresetProfile, true);
        Kit.RememberPut(ProfilePath);
        Log.Ok(Lang.F("в набор: {0}", ProfilePath));
    }

    /// <summary>The portable PowerShell in a console window of its own.</summary>
    public static bool Start(Settings s, bool portable)
    {
        var exe = portable ? Path.Combine(PortableDir(s), "pwsh.exe") : SystemExe;
        return File.Exists(exe) && Exec.Launch(exe, "-NoLogo", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
    }
}

/// <summary>The version written inside an MSI (the Property table, ProductVersion): the name of a file can lie, the package does not.</summary>
public static class Msi
{
    public static string ProductVersion(string path)
    {
        IntPtr db = IntPtr.Zero, view = IntPtr.Zero, record = IntPtr.Zero;
        try
        {
            if (MsiOpenDatabase(path, IntPtr.Zero, out db) != 0) return "";
            if (MsiDatabaseOpenView(db, "SELECT `Value` FROM `Property` WHERE `Property`='ProductVersion'", out view) != 0) return "";
            if (MsiViewExecute(view, IntPtr.Zero) != 0) return "";
            if (MsiViewFetch(view, out record) != 0) return "";
            uint size = 256;
            var text = new StringBuilder((int)size);
            return MsiRecordGetString(record, 1, text, ref size) == 0 ? text.ToString() : "";
        }
        catch { return ""; }
        finally
        {
            if (record != IntPtr.Zero) MsiCloseHandle(record);
            if (view != IntPtr.Zero) MsiCloseHandle(view);
            if (db != IntPtr.Zero) MsiCloseHandle(db);
        }
    }

    [DllImport("msi.dll", CharSet = CharSet.Unicode)] static extern uint MsiOpenDatabase(string path, IntPtr persist, out IntPtr handle);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] static extern uint MsiDatabaseOpenView(IntPtr database, string query, out IntPtr view);
    [DllImport("msi.dll")] static extern uint MsiViewExecute(IntPtr view, IntPtr record);
    [DllImport("msi.dll")] static extern uint MsiViewFetch(IntPtr view, out IntPtr record);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] static extern uint MsiRecordGetString(IntPtr record, uint field, StringBuilder value, ref uint size);
    [DllImport("msi.dll")] static extern uint MsiCloseHandle(IntPtr handle);
}
