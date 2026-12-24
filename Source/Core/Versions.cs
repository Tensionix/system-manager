using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AudionSystemManager.Kits;

namespace AudionSystemManager.Core;

/// <summary>The latest version of a thing to download, and where it is: the address and, when the source gives it, the SHA-256.</summary>
public sealed record Latest(string Version, string Url = "", string Sha256 = "");

/// <summary>
/// The latest versions the sources know: GitHub for PowerShell and Windows Terminal, python.org for Python, the update service of
/// Microsoft for VS Code. The answer is kept for six hours (fifteen minutes when a source did not answer): the window may be opened
/// many times a day, and the GitHub API gives an anonymous address 60 calls an hour.
/// Keys: pwsh (the latest release: the portable build), pwsh.msi (the newest release with the MSI: the installed PowerShell), terminal
/// (GitHub: the portable build), terminal.winget (WinGet: the installed terminal), python.exe, python.zip (3.12; the
/// other lines: python.exe.3.14 and so on), vscode.system, vscode.user, vscode.zip, git, gh, ai.claude, ai.codex, ai.grok.
/// </summary>
public static class Versions
{
    sealed class Cache
    {
        public Dictionary<string, Latest> Known { get; set; } = new();
        public Dictionary<string,DateTime> Seen {get;set;}=new();
        public DateTime Checked { get; set; }
        public bool Answered { get; set; }
    }

    static readonly object Gate = new();
    static Cache _cache = Load();
    static Task? _running;

    public static event Action? Changed;

    static string File_ => Path.Combine(Paths.State, "updates.json");

    static Cache Load()
    {
        try { if (File.Exists(File_)) return JsonSerializer.Deserialize<Cache>(File.ReadAllText(File_)) ?? new Cache(); }
        catch { }
        return new Cache();
    }

    public static Latest? Get(string key) { lock (Gate) return _cache.Known.TryGetValue(key, out var l) ? l : null; }

    static bool DisplayKey(string key)=>key.StartsWith("ide.") || key.StartsWith("engine.") || key.StartsWith("vscode.");
    public static string Of(string key)
    {
        lock(Gate)
        {
            if(DisplayKey(key) && DateTime.Now-_cache.Seen.GetValueOrDefault(key,_cache.Checked)>TimeSpan.FromHours(6)) return "";
            return Get(key)?.Version ?? "";
        }
    }

    public static DateTime Checked { get { lock (Gate) return _cache.Checked; } }

    /// <summary>A fresher answer found on the way (a download resolved the version again): kept, and the window is told.</summary>
    public static void Put(string key, Latest latest)
    {
        lock (Gate) { _cache.Known[key] = latest; _cache.Seen[key]=DateTime.Now; Save(); }
        Changed?.Invoke();
    }

    static void Save()
    {
        try { SafeFile.WriteAllText(File_, JsonSerializer.Serialize(_cache)); } catch { }
    }

    /// <summary>
    /// Asks every source; with <paramref name="force"/> false a fresh enough answer is taken from the cache - when it holds an answer for every
    /// source: a source added by a newer version of the program is asked at once, not hours later. One run at a time.
    /// </summary>
    public static Task CheckAsync(bool force, CancellationToken cancel = default)
    {
        lock (Gate)
        {
            var fresh = DateTime.Now - _cache.Checked < (_cache.Answered ? TimeSpan.FromHours(6) : TimeSpan.FromMinutes(15));
            if (!force && fresh && Jobs().All(j => _cache.Known.ContainsKey(j.Key))) { Changed?.Invoke(); return Task.CompletedTask; }
            if (_running is { IsCompleted: false }) return _running;
            return _running = RunAsync(cancel);
        }
    }

    /// <summary>Every source of a latest version, by its key.</summary>
    static (string Key, Func<CancellationToken, Task<Latest?>> Ask)[] Jobs() =>
        new (string Key, Func<CancellationToken, Task<Latest?>> Ask)[]
        {
            ("pwsh", PowerShellKit.LatestAsync),
            (PowerShellKit.MsiKey, PowerShellKit.LatestMsiAsync),
            ("terminal", TerminalKit.LatestAsync),
            (TerminalKit.WingetKey, TerminalKit.WingetLatestAsync),
            ("vscode.system", c => VsCodeKit.LatestAsync("system", c)),
            ("vscode.user", c => VsCodeKit.LatestAsync("user", c)),
            ("vscode.zip", c => VsCodeKit.LatestAsync("zip", c)),
            ("git", GitKit.LatestAsync),
            ("gh", GhKit.LatestAsync),
        }.Concat(PythonKit.Lines.SelectMany(line => new[] { "exe", "zip" }.Select(kind =>
            (PythonKit.VersionKey(kind, line), (Func<CancellationToken, Task<Latest?>>)(c => PythonKit.LatestAsync(kind, line, c))))))
        .Concat(AiKit.Agents.Select(a => ("ai." + a.Id, (Func<CancellationToken, Task<Latest?>>)(c => AiKit.LatestAsync(a, c)))))
        .Concat(ComponentUpdates.Keys.Select(key=>(key,(Func<CancellationToken,Task<Latest?>>)(ct=>ComponentUpdates.LatestAsync(key,ct))))).ToArray();

    static async Task RunAsync(CancellationToken cancel)
    {
        var started=DateTime.Now;
        var jobs = Jobs();
        var tasks = jobs.Select(async j =>
        {
            try { return (j.Key, Answer: await j.Ask(cancel)); }
            catch (Exception ex) { Log.Warn(Lang.F("{0}: версия не узнана ({1})", j.Key, ex.Message)); return (j.Key, Answer: (Latest?)null); }
        }).ToList();
        var results = await Task.WhenAll(tasks);
        lock (Gate)
        {
            foreach (var (key, answer) in results)
            {
                if(_cache.Seen.GetValueOrDefault(key)>started) continue;
                _cache.Seen[key]=DateTime.Now;
                if (answer != null) _cache.Known[key] = answer;
                else if (DisplayKey(key))
                    _cache.Known[key]=new Latest("");
            }
            _cache.Checked = DateTime.Now;
            _cache.Answered = results.All(r => r.Answer != null);
            Save();
        }
        Changed?.Invoke();
    }

    /// <summary>true - newer at the source, false - current, null - not known.</summary>
    public static bool? Newer(string installed, string latest) =>
        installed.Length == 0 || latest.Length == 0 ? null : Net.IsNewer(latest, installed);
}
