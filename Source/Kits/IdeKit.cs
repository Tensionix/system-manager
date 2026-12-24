using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AudionSystemManager.Core;
using Microsoft.Win32;

namespace AudionSystemManager.Kits;

public static class IdeKit
{
    public sealed record Product(string Id, string Name, string Site, string Repo, string Installer, string Portable = "", string Exe = "");

    public static readonly Product[] Products =
    {
        new("bb", "bb", "https://getbb.app/", "get-bb/bb", "bb-{version}-x64.exe"),
        new("orca", "Orca", "https://orca.dev/docs/install", "stablyai/orca", "orca-windows-setup.exe"),
        new("t3code", "T3 Code", "https://t3.codes/download", "pingdotgg/t3code", "T3-Code-{version}-x64.exe"),
        new("zed", "Zed", "https://zed.dev/docs/windows", "zed-industries/zed", "Zed-x86_64.exe"),
        new("passenger", "Passenger", "https://passenger-ide.net/", "Zaneris/passenger", "Passenger-windows-x64.exe", "Passenger-windows-x64-portable.zip", "Passenger.exe"),
        new("herdr", "Herdr", "https://herdr.dev/download/", "", ""),
    };

    public static Product? Find(string id) => Products.FirstOrDefault(p => p.Id == id);
    public static string PortableFolder(Product product) => Paths.PortableDefault(product.Name);
    static string LocalProgram(string name) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", name);
    internal static string VersionKey(Product product, bool portable) => "ide." + product.Id + (portable ? ".zip" : "");

    public static (string Version, string Path) Installed(Product product)
    {
        if (product.Id=="strata-desktop") return StrataDesktop.Installed();
        if (product.Id=="bb" && File.Exists(Path.Combine(LocalProgram("bb"),"bb.exe")))
        {
            var exe=Path.Combine(LocalProgram("bb"),"bb.exe");
            return (Net.Number(FileVersionInfo.GetVersionInfo(exe).FileVersion),exe);
        }
        if (product.Id == "herdr") return FileState(Path.Combine(LocalProgram("herdr-app"), "herdr-app.exe"));
        if (WindowsApps.Find(product.Id).FirstOrDefault() is {} app) return (app.Version,app.Location);
        return ("", "");
    }

    internal static (string Version, string Path) FileState(string exe)
    {
        if (!File.Exists(exe)) return ("", "");
        var marker = Path.Combine(Path.GetDirectoryName(exe)!, ".audion-version");
        var version = File.Exists(marker) ? File.ReadAllText(marker).Trim() : Kit.FileVersion(exe);
        return (version, exe);
    }

    public static string LatestVersion(Product product, bool portable) => Versions.Of(VersionKey(product, portable));

    public static async Task<Latest> PackageAsync(Product product, bool portable, CancellationToken cancel)
    {
        if (portable && product.Portable.Length == 0) throw new InvalidOperationException(Lang.T("У этой среды нет портативного выпуска."));
        if (product.Id == "herdr") return await HerdrReleaseAsync("app", cancel);

        using var tagTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        tagTimeout.CancelAfter(TimeSpan.FromSeconds(25));
        using var response = await Net.Client.GetAsync($"https://github.com/{product.Repo}/releases/latest", HttpCompletionOption.ResponseHeadersRead, tagTimeout.Token);
        response.EnsureSuccessStatusCode();
        var tag = response.RequestMessage?.RequestUri?.Segments.LastOrDefault() ?? "";
        var version = Net.Number(tag);
        if (!Regex.IsMatch(tag, @"^(?:desktop-)?v?\d+(?:\.\d+)+$") || version.Length == 0)
            throw new InvalidOperationException(Lang.F("Не удалось определить стабильный выпуск {0}.", product.Name));
        var filename = (portable ? product.Portable : product.Installer).Replace("{version}", version, StringComparison.Ordinal);
        var html = await Net.GetTextAsync($"https://github.com/{product.Repo}/releases/expanded_assets/{tag}", 25, cancel);
        return GithubAsset(product.Repo,tag,version,filename,html);
    }

    internal static Latest GithubAsset(string repo,string tag,string version,string filename,string html)
    {
        var href = $"/{repo}/releases/download/{tag}/{filename}";
        var start = html.IndexOf($"href=\"{href}\"", StringComparison.OrdinalIgnoreCase);
        var end = start < 0 ? -1 : html.IndexOf("</li>", start, StringComparison.OrdinalIgnoreCase);
        if (end < 0) throw new InvalidOperationException(Lang.F("В выпуске {0} нет файла {1}.", version, filename));
        var digest = Regex.Match(html[start..end], @"sha256:([a-fA-F0-9]{64})");
        if (!digest.Success) throw new InvalidOperationException(Lang.F("Для {0} источник не опубликовал SHA-256.", filename));
        return new Latest(version, "https://github.com" + href, digest.Groups[1].Value);
    }

    static async Task<Latest> HerdrReleaseAsync(string component, CancellationToken cancel)
    {
        using var info = JsonDocument.Parse(await Net.GetTextAsync($"https://releases.herdr.dev/{component}/latest.json", 25, cancel));
        var version = info.RootElement.GetProperty("version").GetString() ?? "";
        var target = info.RootElement.GetProperty("targets").GetProperty("windows-x86_64");
        var url = target.GetProperty("url").GetString() ?? "";
        var digest = target.GetProperty("sha256").GetString() ?? "";
        if (!Regex.IsMatch(version, @"^\d+(?:\.\d+)+$") || !Regex.IsMatch(digest, @"^[a-fA-F0-9]{64}$")
            || !url.StartsWith($"https://releases.herdr.dev/{component}/{version}/", StringComparison.Ordinal))
            throw new InvalidDataException(Lang.T("Некорректная опись выпуска Herdr."));
        return new Latest(version, url, digest);
    }

    public static async Task CheckAsync(Product product, CancellationToken cancel)
    {
        await ComponentUpdates.Check(VersionKey(product,false),cancel);
        if(product.Portable.Length!=0) await ComponentUpdates.Check(VersionKey(product,true),cancel);
    }

    public static async Task<string> DownloadAsync(Product product, bool portable, Progress progress, CancellationToken cancel)
    {
        return (await FetchRelease(product,portable,progress,cancel)).File;
    }

    internal static async Task<(string File,string Version)> FetchRelease(Product product,bool portable,Progress progress,CancellationToken cancel)
    {
        var release = await PackageAsync(product, portable, cancel);
        Versions.Put(VersionKey(product, portable), release);
        return (await StoreAsync(product.Id, release, progress, cancel),release.Version);
    }

    static Task<string> StoreAsync(string id, Latest release, Progress progress, CancellationToken cancel)
    {
        var file = Path.GetFileName(new Uri(release.Url).AbsolutePath);
        var extension = file.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase) ? ".tar.gz" : Path.GetExtension(file);
        var name = $"{id}-{release.Version}-{file}";
        var pattern = "^" + Regex.Escape(id) + @"-(\d+(?:\.\d+)+)-.*" + Regex.Escape(extension) + "$";
        return Kit.FetchAsync(release.Url, name, pattern, release.Sha256, progress, cancel);
    }

    public static async Task InstallAsync(Product product, bool portable, Progress progress, Action<bool> stoppable, CancellationToken cancel)
    {
        if (product.Id == "herdr" && !portable) { await InstallHerdrAsync(progress, cancel); return; }
        var (file,version) = await FetchRelease(product, portable, progress, cancel);
        if (portable)
        {
            var folder = PortableFolder(product);
            Kit.RefuseOlder(product.Name, FileState(Path.Combine(folder, product.Exe)).Version, version);
            if (Exec.RunningFrom(folder, Path.GetFileNameWithoutExtension(product.Exe)).Count > 0)
                throw new InvalidOperationException(Lang.F("Сначала закрой {0}.", product.Name));
            var entries = ZipFile.OpenRead(file);
            bool strip;
            using (entries) strip = !entries.Entries.Any(e => e.FullName.Equals(product.Exe, StringComparison.OrdinalIgnoreCase));
            Kit.Deploy(file, stage =>
            {
                Zip.Extract(file, stage, strip, new[] { "data" }, (d, t) => progress("unpack", d, t), cancel);
                Directory.CreateDirectory(Path.Combine(stage, "data"));
                File.WriteAllText(Path.Combine(stage, ".audion-version"), version);
            }, folder, product.Exe, new[] { "data" },recycleOld:true);
            Log.Ok(folder);
            return;
        }

        var have = Installed(product).Version;
        if(product.Id=="strata-desktop") StrataDesktop.RequireStopped();
        Kit.RefuseOlder(product.Name, have, version);
        cancel.ThrowIfCancellationRequested();
        stoppable(false);
        progress("install", 0, 0);
        using var setup = Process.Start(new ProcessStartInfo(file) { UseShellExecute = true, WorkingDirectory = Paths.Downloads })
            ?? throw new InvalidOperationException(Lang.T("Установщик не запустился."));
        await setup.WaitForExitAsync();
        if (setup.ExitCode is not (0 or 3010)) throw new InvalidOperationException(Lang.F("Установщик вернул код {0}.", setup.ExitCode));
        if (setup.ExitCode == 3010) Log.Warn(Lang.T("Установщик просит перезагрузку."));
        var installed = Installed(product);
        if (setup.ExitCode==0 && have.Length>0 && Versions.Newer(installed.Version,version)==true)
            throw new IOException($"{product.Name} · expected {version}, found {installed.Version}");
        if (installed.Version.Length > 0) Log.Ok(Lang.F("Установлен {0} {1}.", product.Name, installed.Version));
        else Log.Info(Lang.T("Установщик завершён. Версия в списке установленных программ пока не видна."));
    }

    static async Task InstallHerdrAsync(Progress progress, CancellationToken cancel)
    {
        const string appExe = "herdr-app.exe";
        const string coreExe = "herdr-core.exe";
        var app = LocalProgram("herdr-app");
        var core = LocalProgram("herdr-core");
        if (Exec.RunningFrom(app, "herdr-app").Count > 0) throw new InvalidOperationException(Lang.F("Сначала закрой {0}.", "Herdr"));
        var release = await HerdrReleaseAsync("app", cancel);
        Kit.RefuseOlder("Herdr", FileState(Path.Combine(app, appExe)).Version, release.Version);
        Versions.Put("ide.herdr",release);
        var archive = await StoreAsync("herdr", release, progress, cancel);
        if (!File.Exists(Path.Combine(core, coreExe)) && Exec.Which(coreExe) is null)
        {
            var coreRelease = await HerdrReleaseAsync("core", cancel);
            var coreFile = await StoreAsync("herdr-core", coreRelease, progress, cancel);
            using var listing = ZipFile.OpenRead(coreFile);
            bool strip = !listing.Entries.Any(e => e.FullName.Equals(coreExe, StringComparison.OrdinalIgnoreCase));
            Kit.Deploy(coreFile, core, coreExe, strip, null, Array.Empty<string>(), progress, cancel);
            AiKit.EnsureInUserPath(core);
        }
        Kit.Deploy(archive, stage =>
        {
            using var input = new GZipStream(File.OpenRead(archive), CompressionMode.Decompress);
            using var reader = new TarReader(input);
            while (reader.GetNextEntry() is { } entry)
            {
                cancel.ThrowIfCancellationRequested();
                var name = entry.Name.StartsWith("./", StringComparison.Ordinal) ? entry.Name[2..] : entry.Name;
                if (name.TrimEnd('/') == "herdr-app") continue;
                if (!name.StartsWith("herdr-app/", StringComparison.Ordinal)) throw new InvalidDataException(entry.Name);
                var path = Path.GetFullPath(Path.Combine(stage, name[10..]));
                if (!path.StartsWith(stage + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(entry.Name);
                if (entry.EntryType == TarEntryType.Directory) { Directory.CreateDirectory(path); continue; }
                if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile)) throw new InvalidDataException(entry.Name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
                entry.DataStream?.CopyTo(output);
            }
            File.WriteAllText(Path.Combine(stage, ".audion-version"), release.Version);
            HerdrRemoval.Record(stage);
        }, app, appExe, Array.Empty<string>(),recycleOld:true);
        AiKit.EnsureInUserPath(app);
        Log.Ok(Path.Combine(app, appExe));
    }
}
