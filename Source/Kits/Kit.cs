using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AudionSystemManager.Core;

namespace AudionSystemManager.Kits;

/// <summary>Progress of a long step: the phase ("download", "unpack", "extensions"), done and total (total 0 - not known).</summary>
public delegate void Progress(string phase, long done, long total);

/// <summary>
/// What a section knows of its program in one mode: is it there, which version, where; the latest version at the source; the file in
/// Download\ the next install would take. The switch on top and the buttons at the bottom read this.
/// </summary>
public sealed record KitState(string Kit, string Mode, bool Installed, string Version, string Where, string Latest, string Downloaded, string DownloadedVersion)
{
    public bool? Newer => Versions.Newer(Version, Latest);

    /// <summary>The newest file in Download\ is older than the latest at the source (or there is none): СКАЧАТЬ has work.</summary>
    public bool DownloadDue => Downloaded.Length == 0 || (Latest.Length > 0 && Net.IsNewer(Latest, DownloadedVersion));

    /// <summary>A section of several programs (AI CLI) says its state in words ("2 из 3 · вход 2") instead of one version.</summary>
    public string? Summary { get; init; }

    /// <summary>For such a section: true - everything is there and the latest, false - something is missing or old, null - not known.</summary>
    public bool? AllCurrent { get; init; }
}

/// <summary>What every section shares: the files in Download\, the folder of a portable build, the version of a program file.</summary>
public static class Kit
{
    /// <summary>The version a program file says it is ("7.6.6 SHA: ..." → 7.6.6); "" when there is no such file.</summary>
    public static string FileVersion(string path)
    {
        try
        {
            if (!File.Exists(path)) return "";
            var info = FileVersionInfo.GetVersionInfo(path);
            var v = Net.Number(info.ProductVersion);
            return v.Length > 0 ? v : Net.Number(info.FileVersion);
        }
        catch { return ""; }
    }

    /// <summary>
    /// The files in Download\ that match a pattern with the version as its group 1, newest first by that version (not by the date: a
    /// file copied in later may be older).
    /// </summary>
    public static List<(string Path, string Version)> Downloaded(string pattern)
    {
        var regex = new Regex(pattern, RegexOptions.IgnoreCase);
        var list = new List<(string, string)>();
        try
        {
            foreach (var file in Directory.EnumerateFiles(Paths.Downloads))
            {
                var m = regex.Match(Path.GetFileName(file));
                if (m.Success) list.Add((file, m.Groups[1].Value));
            }
        }
        catch { }
        list.Sort((a, b) => Net.Compare(b.Item2, a.Item2));
        return list;
    }

    /// <summary>Takes away the older files of the same kind: keeping three installers side by side serves no purpose.</summary>
    public static void DropOlder(string pattern, string keep)
    {
        foreach (var (path, _) in Downloaded(pattern))
        {
            if (path.Equals(keep, StringComparison.OrdinalIgnoreCase)) continue;
            try { File.Delete(path); Log.Info(Lang.F("убрана прежняя: {0}", Path.GetFileName(path))); }
            catch (Exception ex) { Log.Warn(Lang.F("не убрал {0}: {1}", Path.GetFileName(path), ex.Message)); }
        }
    }

    /// <summary>
    /// Downloads a file into Download\ under its name. A file there already is taken only when it passes the check: against the published
    /// SHA-256 when the source gives one, else against the sum written down when this program downloaded it. A file that fails is removed
    /// and downloaded again. Progress goes to the window; the older files of the same kind go away after the new one is whole.
    /// </summary>
    public static async Task<string> FetchAsync(string url, string name, string pattern, string sha256, Progress progress, CancellationToken cancel)
    {
        var target = Path.Combine(Paths.Downloads, name);
        if (File.Exists(target))
        {
            if (await CheckAsync(target, sha256, cancel) is not { } problem)
            {
                Log.Ok(Lang.F("Уже скачан: {0} ({1})", name, Size(new FileInfo(target).Length)));
                return target;
            }
            Log.Warn(Lang.F("{0}: {1} — убираю и скачиваю заново", name, problem));
            File.Delete(target);
        }
        Log.Step(Lang.F("Качаю {0}", name));
        Log.Info(url);
        await Net.DownloadAsync(url, target, (done, total) => progress("download", done, total), cancel, sha256);
        Remember(target, await Net.Sha256Async(target, cancel));
        Log.Ok(Lang.F("Скачан: {0} ({1})", name, Size(new FileInfo(target).Length)));
        DropOlder(pattern, target);
        return target;
    }

    /// <summary>
    /// The file an install takes: the latest of its kind. When Download\ holds it, the download step finds it there and checks it without
    /// downloading it again; when it holds an older one, the latest is downloaded first. When the source cannot be reached (no network),
    /// the file that is there is taken, with a word about it - the Download folder carried to another machine must still install - but
    /// never a file that changed since this program downloaded it.
    /// </summary>
    public static async Task<string> TakeOrDownloadAsync(string pattern, string latest, Func<Task<string>> download)
    {
        var have = Downloaded(pattern).FirstOrDefault();
        if (have.Path != null && latest.Length > 0 && Net.IsNewer(latest, have.Version))
            Log.Info(Lang.F("в загрузках {0}, а последняя — {1}: скачиваю её", have.Version, latest));
        try { return await download(); }
        catch (Exception ex) when (have.Path != null && File.Exists(have.Path) && ex is not OperationCanceledException)
        {
            var known = Recorded(have.Path);
            if (known != null && !known.Equals(await Net.Sha256Async(have.Path), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(Lang.F("{0} изменился после скачивания, а скачать заново не удалось: {1}", Path.GetFileName(have.Path), ex.Message));
            Log.Warn(Lang.F("свежую версию скачать не удалось ({0}): беру то, что есть в загрузках — {1}", ex.Message, Path.GetFileName(have.Path)));
            if (known == null) Log.Warn(Lang.T("этот файл скачан не этой программой: сверить его не с чем"));
            return have.Path;
        }
    }

    /// <summary>Why a file in Download\ must not be used, or null: its sum against the published one, else against the one written down.</summary>
    static async Task<string?> CheckAsync(string path, string published, CancellationToken cancel)
    {
        var actual = await Net.Sha256Async(path, cancel);
        if (!string.IsNullOrWhiteSpace(published))
        {
            if (!actual.Equals(published.Trim(), StringComparison.OrdinalIgnoreCase)) return Lang.T("сумма SHA-256 не совпала с опубликованной");
            Log.Ok(Lang.T("Контрольная сумма SHA-256 совпала."));
            Remember(path, actual);
            return null;
        }
        var known = Recorded(path);
        return known != null && !known.Equals(actual, StringComparison.OrdinalIgnoreCase) ? Lang.T("файл изменился после скачивания") : null;
    }

    // The SHA-256 of what this program downloaded (or checked against a published sum), by file name: ._runtime\downloads.json. It lets a
    // file be checked when the source gives no sum or cannot be reached.
    static readonly object SumsGate = new();
    static string SumsFile => Path.Combine(Paths.State, "downloads.json");

    static Dictionary<string, string> Sums()
    {
        try { return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(SumsFile)) ?? new(); }
        catch { return new(); }
    }

    static string? Recorded(string path)
    {
        lock (SumsGate) return Sums().GetValueOrDefault(Path.GetFileName(path).ToLowerInvariant());
    }

    static void Remember(string path, string sha256)
    {
        lock (SumsGate)
        {
            try
            {
                var sums = Sums();
                sums[Path.GetFileName(path).ToLowerInvariant()] = sha256;
                // what is gone from Download\ needs no sum
                foreach (var name in sums.Keys.Where(n => !File.Exists(Path.Combine(Paths.Downloads, n))).ToList()) sums.Remove(name);
                Directory.CreateDirectory(Paths.State);
                File.WriteAllText(SumsFile, System.Text.Json.JsonSerializer.Serialize(sums, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception ex) { Log.Warn(Lang.F("сумма загрузки не записана: {0}", ex.Message)); }
        }
    }

    // What this program put in place of a program's own settings, by the path: config\presets.json (the full path → the SHA-256 of the file
    // as it was left). An install or an update puts the author's settings again only into a file nobody changed since: a file changed after it
    // was put is an edit of the owner (or of the program itself) and stays. The buttons that put the settings on purpose write always. Kept in
    // config\ beside the choices, not in ._runtime\, which goes whole.
    static readonly object PutGate = new();
    static string PutFile => Path.Combine(Paths.Config, "presets.json");

    static Dictionary<string, string> Puts()
    {
        try { return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(PutFile)) ?? new(); }
        catch { return new(); }
    }

    static string Sha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream)).ToLowerInvariant();
    }

    /// <summary>
    /// Has a file of settings changed since this program put the author's ones into it? false when the file is not there, holds what was put,
    /// or was never put by this program (no record: an install puts the settings over it, the previous set aside, as it always did).
    /// </summary>
    public static bool ChangedSincePut(string path)
    {
        try
        {
            if (!File.Exists(path)) return false;
            string? put;
            lock (PutGate) put = Puts().GetValueOrDefault(Path.GetFullPath(path).ToLowerInvariant());
            return put != null && !put.Equals(Sha256(path), StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    /// <summary>Writes down a file of settings as this program left it: the author's ones put, or the preset taken from it.</summary>
    public static void RememberPut(string path)
    {
        try { Keep(Path.GetFullPath(path).ToLowerInvariant(), Sha256(path)); }
        catch (Exception ex) { Log.Warn(Lang.F("не записал, что положено в {0}: {1}", path, ex.Message)); }
    }

    static void Keep(string id, string sha256)
    {
        lock (PutGate)
        {
            try
            {
                var puts = Puts();
                puts[id] = sha256;
                // a file that is gone needs no record; a value (a key of Git) is no file
                foreach (var gone in puts.Keys.Where(p => Path.IsPathRooted(p) && !File.Exists(p)).ToList()) puts.Remove(gone);
                SafeFile.WriteAllText(PutFile, System.Text.Json.JsonSerializer.Serialize(puts, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception ex) { Log.Warn(Lang.F("не записал, что положено в {0}: {1}", id, ex.Message)); }
        }
    }

    static string Sha256Of(string text) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    /// <summary>
    /// The same for one value this program set - a key of Git ("git:&lt;the global config&gt;:&lt;key&gt;"), kept as its SHA-256: has it changed
    /// since? false when it is not set (null) or no record is kept.
    /// </summary>
    public static bool ValueChangedSincePut(string id, string? current)
    {
        if (current == null) return false;
        string? put;
        lock (PutGate) put = Puts().GetValueOrDefault(id.ToLowerInvariant());
        return put != null && !put.Equals(Sha256Of(current), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Writes down a value as this program set it (or took it into the preset).</summary>
    public static void RememberValue(string id, string value) => Keep(id.ToLowerInvariant(), Sha256Of(value));

    /// <summary>A file of settings left alone by an install: the owner changed it after this program put it.</summary>
    public static void SayKept(string path) => Log.Info(Lang.F("оставлен как есть: {0} — менялся после того, как его положила эта программа", path));

    /// <summary>
    /// A portable build is never replaced by an older one. With no network the file in Download\ may be older than what the folder holds (a
    /// folder brought from another machine), and the older program would get the data of the newer one. The same version unpacks again.
    /// </summary>
    public static void RefuseOlder(string what, string current, string archive)
    {
        if (current.Length > 0 && archive.Length > 0 && Net.IsNewer(current, archive))
            throw new InvalidOperationException(Lang.F("в папке {0} {1}, а в загрузках более старый {2}: скачайте свежий", what, current, archive));
    }

    public static string Size(long bytes) => bytes >= 1L << 30 ? Lang.F("{0:N1} ГБ", bytes / 1073741824.0)
        : bytes >= 1 << 20 ? Lang.F("{0:N1} МБ", bytes / 1048576.0) : Lang.F("{0:N0} КБ", Math.Max(1, bytes / 1024));

    /// <summary>
    /// May a portable build go into this folder? Only a folder that is empty, not there yet, or holds this program already (its
    /// <paramref name="marker"/> file): replacing the program clears the folder, and a folder of other things must never be cleared.
    /// </summary>
    public static string? FolderProblem(string folder, string marker)
    {
        try
        {
            var full = Path.GetFullPath(folder);
            if (Path.GetPathRoot(full)?.TrimEnd('\\').Equals(full.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) == true)
                return Lang.T("корень диска не годится: выберите папку");
            if (!Directory.Exists(full)) return null;
            if (File.Exists(Path.Combine(full, marker))) return null;
            if (!Directory.EnumerateFileSystemEntries(full).Any()) return null;
            return Lang.F("папка {0} не пуста, и в ней нет {1}: выберите пустую папку или папку с этой программой", full, marker);
        }
        catch (Exception ex) { return ex.Message; }
    }

    /// <summary>
    /// Puts a new portable build into its folder so that a failure at any step leaves the previous build working, with the owner's data in
    /// it. The archive is unpacked into a stage of this run's own beside the folder; then the folder is renamed aside whole, what is the
    /// owner's (<paramref name="keep"/>, paths inside the folder: VS Code's data, Terminal's settings, Python's Lib\site-packages and
    /// Scripts) moves from it into the stage, and the stage takes the name of the folder. Every step is a rename on the same disk, and
    /// when one fails the steps done are undone in reverse. Only when the new build is in place does the previous one go.
    /// </summary>
    public static void Deploy(string archive, string folder, string marker, bool stripTop, IReadOnlyCollection<string>? skip, string[] keep,
        Progress progress, CancellationToken cancel, bool recycleOld=false, Action? verify=null) =>
        Deploy(Path.GetFileName(archive), stage =>
        {
            var files = Zip.Extract(archive, stage, stripTop, skip, (d, t) => progress("unpack", d, t), cancel);
            Log.Info(Lang.F("файлов: {0}", files));
        }, folder, marker, keep,recycleOld,verify);

    /// <summary>The same with any way of unpacking into the stage (the self-extracting archive of PortableGit unpacks itself).</summary>
    public static void Deploy(string what, Action<string> unpack, string folder, string marker, string[] keep,bool recycleOld=false, Action? verify=null)
    {
        var full = Path.GetFullPath(folder).TrimEnd('\\');
        if(recycleOld) ComponentCare.CheckInstall(full);
        if (FolderProblem(full, marker) is { } problem) throw new InvalidOperationException(problem);
        var parent = Path.GetDirectoryName(full)!;
        Directory.CreateDirectory(parent);
        // names no other folder has: a folder beside that happens to be called like a stage is someone else's and is never touched
        var run = Guid.NewGuid().ToString("N")[..8];
        var stage = Path.Combine(parent, $".{Path.GetFileName(full)}.stage-{run}");
        var aside = Path.Combine(parent, $".{Path.GetFileName(full)}.previous-{run}");
        var asideTaken = false;
        var carried = new List<string>();
        try
        {
            Log.Step(Lang.F("Распаковываю {0}", what));
            Directory.CreateDirectory(stage);
            unpack(stage);
            if (!File.Exists(Path.Combine(stage, marker))) throw new InvalidDataException(Lang.F("в архиве нет {0}", marker));
            if (Directory.Exists(full))
            {
                try { Directory.Move(full, aside); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    throw new IOException(Lang.F("папку {0} не переименовать — в ней открыт файл или запущена программа; закройте и повторите ({1})", full, ex.Message), ex);
                }
                asideTaken = true;
                foreach (var path in keep)
                {
                    var from = Path.Combine(aside, path);
                    if (!Directory.Exists(from) && !File.Exists(from)) continue;
                    var to = Path.Combine(stage, path);
                    if (Directory.Exists(to)) RemoveTree(to); else if (File.Exists(to)) File.Delete(to);
                    Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                    if (Directory.Exists(from)) Directory.Move(from, to); else File.Move(from, to);
                    carried.Add(path);
                    Log.Info(Lang.F("переношу в новую сборку: {0}", path));
                }
            }
            Directory.Move(stage, full);
            try { verify?.Invoke(); if(recycleOld) ComponentCare.RecordEngine(full); }
            catch { Directory.Move(full, stage); throw; }
        }
        catch
        {
            if (asideTaken)
            {
                for (int i = carried.Count - 1; i >= 0; i--)
                {
                    var from = Path.Combine(stage, carried[i]);
                    try
                    {
                        if (Directory.Exists(from)) Directory.Move(from, Path.Combine(aside, carried[i])); else File.Move(from, Path.Combine(aside, carried[i]));
                        carried.RemoveAt(i);
                    }
                    catch (Exception back) { Log.Error(Lang.F("не вернул на место {0}: оно в {1} ({2})", carried[i], from, back.Message)); }
                }
                if (!Directory.Exists(full))
                {
                    try { Directory.Move(aside, full); asideTaken = false; Log.Warn(Lang.F("прежняя сборка на месте: {0}", full)); }
                    catch (Exception back) { Log.Error(Lang.F("прежняя сборка осталась в {0}: {1}", aside, back.Message)); }
                }
            }
            throw;
        }
        finally
        {
            // the stage goes only when nothing of the owner's is left in it
            if (carried.Count == 0 && Directory.Exists(stage)) try { RemoveTree(stage); } catch { }
        }
        if (asideTaken)
            try
            {
                if(!recycleOld) RemoveTree(aside);
                else if(!AgentRecycle.Move(aside)) Log.Warn("Recycle Bin · "+aside);
            }
            catch (Exception ex) { Log.Warn(Lang.F("прежняя сборка не убрана: {0} ({1})", aside, ex.Message)); }
        Log.Ok(Lang.F("готово: {0}", full));
    }

    /// <summary>Deletes a folder with everything in it; a link inside is removed as a link, never followed; read-only files go too.</summary>
    public static void RemoveTree(string folder)
    {
        var info = new DirectoryInfo(folder);
        if (!info.Exists) return;
        if (info.Attributes.HasFlag(FileAttributes.ReparsePoint)) { info.Delete(false); return; }
        foreach (var entry in info.EnumerateFileSystemInfos())
        {
            if (entry is DirectoryInfo dir) RemoveTree(dir.FullName);
            else
            {
                if (entry.Attributes.HasFlag(FileAttributes.ReadOnly)) entry.Attributes &= ~FileAttributes.ReadOnly;
                entry.Delete();
            }
        }
        info.Delete(false);
    }

    /// <summary>
    /// A copy of a file beside it with the time in its name: what the settings were before this program replaced them. A copy is never
    /// written over (two in one second get a number), and none is made when the latest copy holds the same.
    /// </summary>
    public static string? Backup(string path)
    {
        if (!File.Exists(path)) return null;
        var name = Path.GetFileName(path);
        var latest = Directory.EnumerateFiles(Path.GetDirectoryName(Path.GetFullPath(path))!, name + ".*.bak")
            .OrderByDescending(f => f, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
        if (latest != null && File.ReadAllBytes(latest).AsSpan().SequenceEqual(File.ReadAllBytes(path)))
        {
            Log.Info(Lang.F("прежние уже отложены: {0}", Path.GetFileName(latest)));
            return latest;
        }
        var stamp = $"{path}.{DateTime.Now:yyyy-MM-dd_HHmmss}";
        var backup = stamp + ".bak";
        for (int n = 2; File.Exists(backup); n++) backup = $"{stamp}_{n}.bak";
        File.Copy(path, backup, false);
        Log.Info(Lang.F("прежние отложены: {0}", Path.GetFileName(backup)));
        return backup;
    }

    /// <summary>Is the text a JSON a program can read (comments and trailing commas allowed, as Windows Terminal and VS Code allow them)?</summary>
    public static string? JsonProblem(string path)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path),
                new System.Text.Json.JsonDocumentOptions { CommentHandling = System.Text.Json.JsonCommentHandling.Skip, AllowTrailingCommas = true });
            return null;
        }
        catch (Exception ex) { return ex.Message; }
    }

    /// <summary>
    /// The lines of a log of msiexec or of an installer that say what went wrong: the last errors, at most a few.
    /// </summary>
    public static IEnumerable<string> LogErrors(string log, int max = 6)
    {
        try
        {
            if (!File.Exists(log)) return Array.Empty<string>();
            var lines = File.ReadAllLines(log);
            return lines.Where(l => Regex.IsMatch(l, @"(Error \d{4}|error|ошибка|Return value 3|failed|0x8007)", RegexOptions.IgnoreCase))
                .Select(l => l.Trim()).Where(l => l.Length > 0).TakeLast(max).ToList();
        }
        catch { return Array.Empty<string>(); }
    }
}
