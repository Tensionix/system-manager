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

public static class WslKit
{
    public sealed record Distro(string Name, string Folder, string Disk);
    public static readonly string[] OnlineDistros = { "Ubuntu-26.04", "Ubuntu-24.04", "Ubuntu-22.04", "Debian", "FedoraLinux-45", "openSUSE-Leap-16.1" };
    public static readonly string[] WorkspaceFolders = { "VHDX", "Backup", "Images", "Config", "Logs" };
    static readonly Dictionary<string, string> Utf8 = new() { ["WSL_UTF8"] = "1" };
    static string WslExe => Path.Combine(Environment.SystemDirectory, "wsl.exe");

    public static string DefaultRoot()
    {
        foreach (var path in new[] { @"S:\WSL", @"E:\WSL" }) if (Directory.Exists(path)) return path;
        return Directory.Exists(@"S:\") ? @"S:\WSL" : @"E:\WSL";
    }

    public static string Root(Settings s) => s.Folder("wsl.root", DefaultRoot());

    public static string ValidateRoot(string path, string systemDrive)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal))
            throw new InvalidOperationException(Lang.T("Выбери папку WSL на локальном диске данных."));
        var full = Path.GetFullPath(path).TrimEnd('\\', '/');
        var disk = Path.GetPathRoot(full + "\\")?.TrimEnd('\\', '/') ?? "";
        if (disk.Length == 0 || full.Equals(disk, StringComparison.OrdinalIgnoreCase) || disk.Equals(systemDrive.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(Lang.T("Папка WSL должна быть внутри несистемного диска."));
        return full;
    }

    public static bool IsDistroName(string name) => Regex.IsMatch(name, @"^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$")
        && !name.EndsWith('.') && !Regex.IsMatch(name, @"^(?:CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(?:\.|$)", RegexOptions.IgnoreCase);

    public static string Workspace(Settings s)
    {
        var root = ValidateRoot(Root(s), Path.GetPathRoot(Environment.SystemDirectory)!);
        CheckNoLinks(root);
        Directory.CreateDirectory(root);
        foreach (var part in WorkspaceFolders)
        {
            var folder = Path.Combine(root, part);
            CheckNoLinks(folder);
            Directory.CreateDirectory(folder);
        }
        return root;
    }

    static void CheckNoLinks(string path)
    {
        for (var directory = new DirectoryInfo(path); directory is not null; directory = directory.Parent)
            if (directory.Exists && directory.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException(Lang.F("Папка WSL проходит через ссылку: {0}", directory.FullName));
    }

    public static List<Distro> Distros()
    {
        var answer = new List<Distro>();
        using var root = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss");
        if (root is null) return answer;
        foreach (var key in root.GetSubKeyNames())
        {
            using var item = root.OpenSubKey(key);
            if (item?.GetValue("DistributionName") is not string name || item.GetValue("BasePath") is not string folder) continue;
            if (folder.StartsWith(@"\\?\", StringComparison.Ordinal)) folder = folder[4..];
            var leaf = Path.GetFileName(item.GetValue("VhdFileName") as string ?? "ext4.vhdx");
            if (!Path.IsPathFullyQualified(folder) || leaf.Length == 0) continue;
            answer.Add(new Distro(name, folder, Path.Combine(folder, leaf)));
        }
        return answer.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    static string NewFolder(Settings s, string name)
    {
        if (!IsDistroName(name)) throw new InvalidOperationException(Lang.T("Имя дистрибутива должно состоять из латиницы, цифр, точки, дефиса или подчёркивания."));
        var folder = Path.Combine(Workspace(s), "VHDX", name);
        CheckNoLinks(folder);
        if (Distros().Any(d => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) || Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
            throw new IOException(Lang.F("Имя или папка уже заняты: {0}", folder));
        return folder;
    }

    public static async Task RunAsync(CancellationToken cancel, params string[] args) => await RunCheckedAsync(args, cancel);

    static Task<ExecResult> InvokeAsync(string[] args, CancellationToken cancel, string? stdin = null) =>
        Exec.RunAsync(WslExe, args, line => Log.Raw(line.Replace("\0", "")), cancel, environment: Utf8, standardInput: stdin);

    static async Task RunCheckedAsync(string[] args, CancellationToken cancel, string? stdin = null)
    {
        var result = await InvokeAsync(args, cancel, stdin);
        CheckResult(result);
    }

    static void CheckResult(ExecResult result)
    {
        if (!result.Ok) throw new InvalidOperationException(Lang.F("WSL завершился с кодом {0}. Подробности в журнале.", result.Code));
    }

    static async Task RunDiskCommandAsync(string[] args, bool allowShutdown, CancellationToken cancel, string? temporaryExport = null)
    {
        var result = await InvokeAsync(args, cancel);
        if (!result.Ok && result.Out.Contains("ERROR_SHARING_VIOLATION", StringComparison.OrdinalIgnoreCase))
        {
            if (!allowShutdown)
                throw new IOException(Lang.T("WSL удерживает VHDX. Закрой задачи WSL и разреши остановку движка в разделе «Дистрибутивы»."));
            Log.Info(Lang.T("WSL удерживает VHDX. Останавливаю движок по разрешению."));
            await RunAsync(cancel, "--shutdown");
            if (temporaryExport != null && File.Exists(temporaryExport)) File.Delete(temporaryExport);
            result = await InvokeAsync(args, cancel);
        }
        CheckResult(result);
    }

    public static async Task<bool> UpdateAsync(Progress progress, Action<bool> stoppable, CancellationToken cancel)
    {
        var result = await InvokeAsync(new[] { "--update", "--web-download" }, cancel);
        if (result.Ok) return true;
        var arch = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x64";
        var product = new IdeKit.Product("wsl-engine", "WSL", "https://github.com/microsoft/WSL/releases/latest", "microsoft/WSL",
            $"wsl.{{version}}.0.{arch}.msi");
        var release = await IdeKit.PackageAsync(product, false, cancel);
        var file = await Kit.FetchAsync(release.Url, Path.GetFileName(new Uri(release.Url).AbsolutePath),
            @"^wsl\.(\d+(?:\.\d+)+)\." + arch + @"\.msi$", release.Sha256, progress, cancel);

        var program = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        var signature = await Exec.RunAsync(program, new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-Command",
            "$signature = Get-AuthenticodeSignature -LiteralPath $env:AUDION_WSL_MSI; if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch '(?:^|, )O=Microsoft Corporation(?:,|$)') { exit 1 }" },
            cancel: cancel, environment: new Dictionary<string, string> { ["AUDION_WSL_MSI"] = file }, timeoutMs: 30000);
        if (!signature.Ok) throw new IOException(Lang.T("Подпись Microsoft у установщика WSL не прошла проверку."));
        cancel.ThrowIfCancellationRequested();
        stoppable(false);
        var code = await Exec.RunElevatedAsync(Path.Combine(Environment.SystemDirectory, "msiexec.exe"),
            $"/i \"{file}\" /passive /norestart /l*v \"{Paths.InstallerLog("msiexec-wsl")}\"");
        if (code == 3010)
        {
            Log.Info(Lang.T("Перезагрузи Windows и повтори восстановление WSL."));
            return false;
        }
        if (code != 0) throw new InvalidOperationException(Lang.F("msiexec вернул код {0}.", code));
        return true;
    }

    public static Task InstallAsync(Settings s, string distro, string name, CancellationToken cancel)
    {
        if (!IsDistroName(distro)) throw new ArgumentException(Lang.T("Проверь имя дистрибутива из каталога WSL."));
        return RunAsync(cancel, "--install", distro, "--name", name, "--no-launch", "--location", NewFolder(s, name),
            "--version", "2", "--web-download");
    }

    public static Task InstallAsync(Settings s, string name, CancellationToken cancel) => InstallAsync(s, name, name, cancel);

    public static Task ImportAsync(Settings s, string name, string file, CancellationToken cancel)
    {
        if (!File.Exists(file)) throw new FileNotFoundException(Lang.T("Файл импорта не найден."), file);
        var image = file.ToLowerInvariant();
        if (!new[] { ".wsl", ".vhdx", ".vhd", ".tar", ".tar.gz", ".tar.xz" }.Any(image.EndsWith))
            throw new ArgumentException(Lang.T("Выбери образ WSL, TAR или VHDX."));
        var target = NewFolder(s, name);
        if (image.EndsWith(".wsl", StringComparison.Ordinal))
            return RunAsync(cancel, "--install", "--from-file", file, "--name", name, "--no-launch", "--location", target);
        if (image.EndsWith(".vhdx", StringComparison.Ordinal) || image.EndsWith(".vhd", StringComparison.Ordinal))
            return RunAsync(cancel, "--import", name, target, file, "--vhd");
        return RunAsync(cancel, "--import", name, target, file, "--version", "2");
    }

    public static async Task<string> ExportAsync(Settings s, Distro distro, bool vhd, CancellationToken cancel, bool allowShutdown = false)
    {
        if (!IsDistroName(distro.Name)) throw new InvalidOperationException(Lang.T("Имя дистрибутива не подходит для имени резервной копии."));
        var folder = Path.Combine(Workspace(s), "Backup", distro.Name);
        CheckNoLinks(folder);
        Directory.CreateDirectory(folder);
        var suffix = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
        var target = Path.Combine(folder, $"{distro.Name}-{suffix}.{(vhd ? "vhdx" : "tar")}");
        var part = Path.Combine(folder, $".{Guid.NewGuid():N}.part.{(vhd ? "vhdx" : "tar")}");
        if (File.Exists(target)) throw new IOException(target);
        var args = new List<string> { "--export", distro.Name, part };
        if (vhd) args.AddRange(new[] { "--format", "vhd" });
        try
        {
            if (vhd)
            {
                CheckCurrent(distro);
                await RunAsync(cancel, "--terminate", distro.Name);
                await RunDiskCommandAsync(args.ToArray(), allowShutdown, cancel, part);
            }
            else await RunCheckedAsync(args.ToArray(), cancel);
            if (new FileInfo(part).Length == 0) throw new IOException(Lang.T("WSL вернул пустую резервную копию."));
            File.Move(part, target);
        }
        finally
        {
            if (File.Exists(part)) File.Delete(part);
        }
        return target;
    }

    public static async Task CloneAsync(Settings s, Distro source, string destination, CancellationToken cancel)
    {
        _ = NewFolder(s, destination);
        var backup = await ExportAsync(s, source, false, cancel);
        await ImportAsync(s, destination, backup, cancel);
    }

    public static async Task MoveAsync(Settings s, Distro distro, CancellationToken cancel, bool allowShutdown = false)
    {
        if (!IsDistroName(distro.Name)) throw new ArgumentException(Lang.T("Проверь имя дистрибутива из каталога WSL."));
        var folder = Path.Combine(Workspace(s), "VHDX", distro.Name);
        CheckNoLinks(folder);
        if (Directory.Exists(folder) || File.Exists(folder)) throw new IOException(Lang.F("Папка уже занята: {0}", folder));
        CheckCurrent(distro);
        await RunAsync(cancel, "--terminate", distro.Name);
        await RunDiskCommandAsync(new[] { "--manage", distro.Name, "--move", folder }, allowShutdown, cancel);
    }

    public static List<Distro> PlanRegister(Settings s)
    {
        var root = ValidateRoot(Root(s), Path.GetPathRoot(Environment.SystemDirectory)!);
        var disks = Path.Combine(root, "VHDX");
        CheckNoLinks(disks);
        if (!Directory.Exists(disks)) return new();
        var existing = Distros();
        return Directory.EnumerateDirectories(disks)
            .Select(folder => new Distro(Path.GetFileName(folder), folder, Path.Combine(folder, "ext4.vhdx")))
            .Where(item => IsDistroName(item.Name) && File.Exists(item.Disk)
                && !File.GetAttributes(item.Folder).HasFlag(FileAttributes.ReparsePoint) && !File.GetAttributes(item.Disk).HasFlag(FileAttributes.ReparsePoint)
                && !existing.Any(d => d.Name.Equals(item.Name, StringComparison.OrdinalIgnoreCase) || string.Equals(d.Disk, item.Disk, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    public static async Task RegisterAsync(Settings s, IReadOnlyList<Distro> plan, CancellationToken cancel)
    {
        var current = PlanRegister(s);
        if (plan.Any(item => !current.Contains(item)))
            throw new InvalidOperationException(Lang.T("Список дисков WSL изменился. Проверь его ещё раз."));
        foreach (var item in plan)
        {
            cancel.ThrowIfCancellationRequested();
            Log.Info(item.Disk);
            await RunAsync(cancel, "--import-in-place", item.Name, item.Disk);
        }
    }

    internal static string? DefaultDistro()
    {
        using var root = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss");
        if (root?.GetValue("DefaultDistribution") is not string key || !Guid.TryParse(key, out _)) return null;
        using var distro = root.OpenSubKey(key);
        return distro?.GetValue("DistributionName") as string;
    }

    static string HostConfig => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".wslconfig");

    public static bool HasSavedConfig(Settings settings)
    {
        var config = Path.Combine(Root(settings), "Config");
        return File.Exists(Path.Combine(config, ".wslconfig")) || File.Exists(Path.Combine(config, "default-distro.txt"));
    }

    public static void SaveHostConfig(Settings settings, string? hostFile = null)
    {
        var config = Path.Combine(Workspace(settings), "Config");
        CopyConfig(hostFile ?? HostConfig, Path.Combine(config, ".wslconfig"));
        WriteConfig(Path.Combine(config, "default-distro.txt"), DefaultDistro() ?? "");
    }

    public static async Task RestoreHostConfigAsync(Settings settings, CancellationToken cancel, string? hostFile = null)
    {
        var config = Path.Combine(Workspace(settings), "Config");
        var saved = Path.Combine(config, ".wslconfig");
        if (File.Exists(saved))
            CopyConfig(saved, hostFile ?? HostConfig);
        var defaultFile = Path.Combine(config, "default-distro.txt");
        if (!File.Exists(defaultFile) || File.GetAttributes(defaultFile).HasFlag(FileAttributes.ReparsePoint)) return;
        var name = File.ReadAllText(defaultFile).Trim();
        if (IsDistroName(name) && Distros().Any(d => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            await RunAsync(cancel, "--set-default", name);
    }

    public static void ApplyHostPreset(string? hostFile = null)
    {
        var target = hostFile ?? HostConfig;
        WriteConfig(target, "[wsl2]\nmemory=8GB\nprocessors=4\n\n[experimental]\nautoMemoryReclaim=gradual\n");
        Log.Ok(target);
    }

    static void CopyConfig(string source, string destination)
    {
        if (!File.Exists(source)) return;
        if (File.GetAttributes(source).HasFlag(FileAttributes.ReparsePoint)) throw new IOException(source);
        WriteConfig(destination, File.ReadAllText(source));
        Log.Ok(destination);
    }

    static void WriteConfig(string destination, string text)
    {
        if (File.Exists(destination) && File.GetAttributes(destination).HasFlag(FileAttributes.ReparsePoint)) throw new IOException(destination);
        Kit.Backup(destination);
        SafeFile.WriteAllText(destination, text);
    }

    static void CheckCurrent(Distro distro)
    {
        if (!Distros().Contains(distro))
            throw new InvalidOperationException(Lang.T("Путь дистрибутива изменился. Выбери его ещё раз."));
    }

    public static async Task RemoveAsync(Settings s, Distro distro, CancellationToken cancel, bool allowShutdown = false)
    {
        var managed = Path.Combine(Workspace(s), "VHDX") + Path.DirectorySeparatorChar;
        if (!Path.GetFullPath(distro.Folder).StartsWith(managed, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(Lang.T("Удалять можно только дистрибутивы из выбранной папки WSL."));
        CheckNoLinks(distro.Folder);
        CheckCurrent(distro);
        var backup = await ExportAsync(s, distro, true, cancel, allowShutdown);
        Log.Ok(backup);
        CheckCurrent(distro);
        await RunAsync(cancel, "--unregister", distro.Name);
    }

    internal static Task LinuxInputAsync(Distro distro, string[] command, string input, CancellationToken cancel) =>
        RunCheckedAsync(new[] { "--distribution", distro.Name, "--user", "root", "--exec" }.Concat(command).ToArray(), cancel, input);

    public static Task LinuxScriptAsync(Distro distro, string script, CancellationToken cancel, string? user = null, string[]? arguments = null)
    {
        var args = new List<string> { "--distribution", distro.Name };
        if (!string.IsNullOrWhiteSpace(user))
        {
            if (!Regex.IsMatch(user, @"^[a-z_][a-z0-9_-]{0,31}$")) throw new InvalidOperationException(Lang.T("Проверь имя пользователя Linux."));
            args.AddRange(new[] { "--user", user });
        }
        args.AddRange(new[] { "--exec", "bash", "-s", "--" });
        if (arguments != null) args.AddRange(arguments);
        return RunCheckedAsync(args.ToArray(), cancel, script.Replace("\r\n", "\n", StringComparison.Ordinal) + "\n");
    }

    public static Task LinuxPresetAsync(Distro distro, string preset, CancellationToken cancel)
    {
        var directory = Path.Combine(Paths.Presets, "WSL");
        if (preset == "mc")
        {
            var data = Convert.ToBase64String(File.ReadAllBytes(Path.Combine(directory, "mc", "electricblue256.ini")));
            var script = """
                set -eu
                skin_dir="${XDG_DATA_HOME:-$HOME/.local/share}/mc/skins"
                mkdir -p "$skin_dir"
                target="$skin_dir/electricblue256.ini"
                if [ -f "$target" ]; then cp -a "$target" "$target.bak.$(date +%Y%m%d-%H%M%S)"; fi
                printf '%s' 'SKIN_DATA' | base64 -d > "$target"
                printf '%s\n' "$target"
                """.Replace("SKIN_DATA", data, StringComparison.Ordinal);
            return LinuxScriptAsync(distro, script, cancel);
        }
        var asset = preset switch
        {
            "micro" => Path.Combine("micro", "audion-micro-baseline.sh"),
            "neovim" or "lazyvim" => Path.Combine("neovim", "audion-nvim-base.sh"),
            _ => throw new ArgumentOutOfRangeException(nameof(preset)),
        };
        var text = File.ReadAllText(Path.Combine(directory, asset), Encoding.UTF8);
        return LinuxScriptAsync(distro, preset == "lazyvim" ? "export AUDION_NVIM_PROFILE=lazyvim\n" + text : text, cancel);
    }
}
