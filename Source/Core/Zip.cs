using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;

namespace AudionSystemManager.Core;

/// <summary>
/// Unpacks the portable archives: PowerShell, Windows Terminal, Python, VS Code. Every name is checked to land inside the target (a name
/// with ".." or a drive would write anywhere), names are read with / and \ alike, a single top folder (terminal-1.25.2733.0\) can be
/// taken off, and folders that are not wanted (Python's Doc\) can be left out.
/// </summary>
public static class Zip
{
    /// <summary>The one folder every entry of the archive is in, or "" when there is none.</summary>
    public static string TopFolder(ZipArchive archive)
    {
        string? top = null;
        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName.Replace('\\', '/');
            var slash = name.IndexOf('/');
            if (slash <= 0) return "";
            var first = name[..slash];
            if (top == null) top = first;
            else if (!top.Equals(first, StringComparison.OrdinalIgnoreCase)) return "";
        }
        return top ?? "";
    }

    /// <summary>
    /// Unpacks <paramref name="archive"/> into <paramref name="target"/>. <paramref name="stripTop"/>: the single top folder of the archive is
    /// taken off. <paramref name="skip"/>: entries under these folders (as they are after the top is taken off) are left out. Returns the number of files.
    /// </summary>
    public static int Extract(string archive, string target, bool stripTop, IReadOnlyCollection<string>? skip, Action<long, long>? progress, CancellationToken cancel)
    {
        using var zip = ZipFile.OpenRead(archive);
        var top = stripTop ? TopFolder(zip) : "";
        var root = Path.GetFullPath(target).TrimEnd('\\') + "\\";
        Directory.CreateDirectory(root);
        var entries = zip.Entries.ToList();
        long total = entries.Sum(e => e.Length), done = 0;
        int files = 0;
        foreach (var entry in entries)
        {
            cancel.ThrowIfCancellationRequested();
            var name = entry.FullName.Replace('\\', '/');
            if (top.Length > 0) name = name[(top.Length + 1)..];
            if (name.Length == 0) continue;
            if (skip != null && skip.Any(s => name.StartsWith(s.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase))) continue;
            var path = Path.GetFullPath(Path.Combine(root, name.Replace('/', '\\')));
            if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(Lang.F("в архиве имя вне папки: {0}", entry.FullName));
            if (name.EndsWith('/')) { Directory.CreateDirectory(path); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            entry.ExtractToFile(path, true);
            files++;
            done += entry.Length;
            if (files % 50 == 0) progress?.Invoke(done, total);
        }
        progress?.Invoke(total, total);
        return files;
    }

    /// <summary>Whether an archive holds this file (under its top folder or not): a download that is not what it should be is caught before the folder is touched.</summary>
    public static bool Holds(string archive, string file)
    {
        using var zip = ZipFile.OpenRead(archive);
        var top = TopFolder(zip);
        var want = (top.Length > 0 ? top + "/" : "") + file.Replace('\\', '/');
        return zip.Entries.Any(e => e.FullName.Replace('\\', '/').Equals(want, StringComparison.OrdinalIgnoreCase)
            || e.FullName.Replace('\\', '/').Equals(file.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase));
    }
}
