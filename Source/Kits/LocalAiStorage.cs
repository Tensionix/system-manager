using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using AudionSystemManager.Core;

namespace AudionSystemManager.Kits;

public static class LocalAiStorage
{
    public sealed record Volume(string Root, string Kind, long Size, long Free)
    {
        public string Folder => Path.Combine(Root, "AI", "Models");
    }

    static string SystemVolume => Path.GetPathRoot(Environment.SystemDirectory)!;

    public static Volume? Choose(IEnumerable<Volume> volumes, string systemVolume) => volumes
        .Where(disk => !string.Equals(disk.Root, systemVolume, StringComparison.OrdinalIgnoreCase) && disk.Kind is "NVMe" or "SSD")
        .OrderBy(disk => disk.Kind == "NVMe" ? 0 : 1)
        .ThenByDescending(disk => disk.Size)
        .ThenByDescending(disk => disk.Free)
        .ThenBy(disk => disk.Root, StringComparer.OrdinalIgnoreCase)
        .FirstOrDefault();

    public static async Task<Volume?> SuggestAsync(CancellationToken cancel) =>
        Choose(await VolumesAsync(cancel),SystemVolume);

    internal static async Task<Volume[]> VolumesAsync(CancellationToken cancel)
    {
        const string script = """
            $ErrorActionPreference = 'Stop'
            $disks = @(Get-Disk)
            $physical = @(Get-PhysicalDisk -ErrorAction SilentlyContinue)
            $volumes = @(
                foreach ($volume in (Get-Volume | Where-Object { $_.DriveLetter -and $_.DriveType -eq 'Fixed' })) {
                    $partition = Get-Partition -DriveLetter $volume.DriveLetter -ErrorAction SilentlyContinue
                    if ($null -eq $partition) { continue }
                    $disk = $disks | Where-Object Number -eq $partition.DiskNumber | Select-Object -First 1
                    if ($null -eq $disk -or $disk.IsOffline -or $disk.IsReadOnly -or $partition.IsReadOnly) { continue }
                    $kind = if ($disk.BusType -eq 'NVMe') { 'NVMe' }
                    else {
                        $serial = ([string] $disk.SerialNumber).Trim()
                        $unique = ([string] $disk.UniqueId).Trim()
                        $device = @($physical | Where-Object {
                            ($unique -and ([string] $_.UniqueId).Trim() -eq $unique) -or
                            ($serial -and ([string] $_.SerialNumber).Trim() -eq $serial)
                        })
                        if ($device.Count -eq 1 -and $device[0].MediaType -eq 'SSD') { 'SSD' }
                    }
                    if ($kind) {
                        [pscustomobject] @{
                            Root = ([string] $volume.DriveLetter + ':\')
                            Kind = $kind
                            Size = [long] $partition.Size
                            Free = [long] $volume.SizeRemaining
                        }
                    }
                }
            )
            ConvertTo-Json -InputObject $volumes -Compress
            """;
        var executable = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        var result = await Exec.RunAsync(executable, new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-Command", script }, cancel: cancel, timeoutMs: 12000);
        if (!result.Ok) throw new IOException(Lang.T("Windows не вернула список дисков для моделей."));
        var volumes = JsonSerializer.Deserialize<Volume[]>(result.Out) ?? Array.Empty<Volume>();
        return volumes;
    }

    static string? VolumeId(string root)
    {
        var name = new StringBuilder(128);
        return GetVolumeNameForVolumeMountPoint(root, name, (uint)name.Capacity) ? name.ToString() : null;
    }

    public static string ModelDirectory(string path)
    {
        path = path.Trim().Trim('"');
        if (path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2..].Contains(':') ||
            !Path.IsPathFullyQualified(path) || path.Any(char.IsControl))
            throw new IOException(Lang.T("Выбери папку моделей на локальном диске данных."));
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var relative = Path.GetRelativePath(Paths.Root, full);
        if (!Path.IsPathFullyQualified(relative) && relative != ".." && !relative.StartsWith(@"..\", StringComparison.Ordinal))
            throw new IOException(Lang.T("Выбери папку вне Dev Manager."));
        DataDrive(full);
        if (File.Exists(full)) throw new IOException(Lang.T("Выбери папку моделей на локальном диске данных."));
        return full;
    }

    public static string Remember(Settings settings, string path)
    {
        var full = ModelDirectory(path);
        Directory.CreateDirectory(full);
        DataDrive(full);
        settings.SetFolder(Settings.ModelKey(Environment.MachineName), full);
        return full;
    }

    public static DriveInfo DataDrive(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal))
            throw new IOException(Lang.T("Выбери папку моделей на локальном диске данных."));
        var directory = new DirectoryInfo(Path.GetFullPath(path));
        var root = directory.Root.FullName;
        var identity = VolumeId(root);
        if (identity == null || root.Equals(SystemVolume, StringComparison.OrdinalIgnoreCase) ||
            identity.Equals(VolumeId(SystemVolume), StringComparison.OrdinalIgnoreCase))
            throw new IOException(Lang.T("Выбери папку моделей на отдельном разделе. Системный том исключён."));
        var drive = new DriveInfo(root);
        if (drive.DriveType != DriveType.Fixed || !drive.IsReady || directory.FullName == root)
            throw new IOException(Lang.T("Выбери папку моделей внутри доступного локального раздела."));
        for (var ancestor = directory; ancestor != null; ancestor = ancestor.Parent)
            if (ancestor.Exists && ancestor.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new IOException(Lang.F("Папка моделей проходит через ссылку или точку подключения {0}.", ancestor.FullName));
        return drive;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetVolumeNameForVolumeMountPoint(string mountPoint, StringBuilder volumeName, uint bufferLength);
}
