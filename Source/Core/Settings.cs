using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AudionSystemManager.Core;

/// <summary>
/// The choices, in config\settings.json next to the program (portable, never the user profile). What was never chosen is
/// not written: a release carries no author's folders, modes or options, and the program's own defaults apply.
/// </summary>
public sealed class Settings
{
    /// <summary>
    /// "" - none chosen yet: the language of the system is used (Russian on a Russian Windows, English on any other). "ru" or "en" once
    /// the RU | EN chips were pressed. A release carries none.
    /// </summary>
    public string Language { get; set; } = "";
    public string Theme { get; set; } = "dark";
    public int FontStep { get; set; }
    public bool CompactNavigation { get; set; }

    /// <summary>The section chosen on top: pwsh, terminal, python, vscode.</summary>
    public string Section { get; set; } = "workspace";

    /// <summary>Whether the journal is visible when the window opens.</summary>
    public bool JournalOpen { get; set; } = true;

    /// <summary>The height of the journal in points, as the splitter above it was last left.</summary>
    public int JournalHeight { get; set; } = 240;

    /// <summary>The last width of the docked journal.</summary>
    public int JournalWidth { get; set; } = 300;

    /// <summary>Ask the sources for the latest versions when the window opens (four requests, kept for six hours).</summary>
    public bool CheckOnStart { get; set; } = true;

    /// <summary>The mode of every section: "system" (installed for the machine) or "portable" (a folder, nothing installed).</summary>
    public Dictionary<string, string> Modes { get; set; } = new();

    /// <summary>Folders the owner chose: "pwsh.portable", "terminal.portable", "python.portable", "python.target", "vscode.portable".</summary>
    public Dictionary<string, string> Folders { get; set; } = new();

    /// <summary>The options that were switched away from their defaults ("pwsh.remoting", "python.doc", "vscode.desktopicon"...).</summary>
    public Dictionary<string, bool> Options { get; set; } = new();

    /// <summary>The installer of VS Code: "system" (for the whole machine) or "user" (into the profile, no administrator rights).</summary>
    public string VsCodeKind { get; set; } = "system";
    /// <summary>The line of Python the PYTHON section works with: 3.12 (the runtimes of the Audion projects), 3.13 or 3.14.</summary>
    public string PythonLine { get; set; } = "3.12";

    /// <summary>The Python served by unqualified commands. Installing another line does not select it here.</summary>
    public string PythonPrimary { get; set; } = "3.12";

    /// <summary>Extensions of VS Code switched on or off against their lists (the core is on, the AI agents Claude and Codex are on, the rest off).</summary>
    public List<string> ExtensionsOn { get; set; } = new();
    public List<string> ExtensionsOff { get; set; } = new();

    public string Mode(string kit) => Modes.TryGetValue(kit, out var m) && m == "portable" ? "portable" : "system";

    public void SetMode(string kit, string mode) { Modes[kit] = mode == "portable" ? "portable" : "system"; Save(); }

    public string Folder(string key, string fallback) =>
        Folders.TryGetValue(key, out var f) && !string.IsNullOrWhiteSpace(f) ? f : fallback;

    // A portable installation can be shared. Keep each computer's model location separate.
    internal static string ModelKey(string host) => "localai.models." + Convert.ToHexStringLower(
        System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(host.ToUpperInvariant())))[..16];

    internal string ModelPath(string host)
    {
        var path=Folder(ModelKey(host),Folders.Keys.Any(k=>k.StartsWith("localai.models.",StringComparison.Ordinal))
            ? "" : Folder("strata.models",""));
        if(path.Length!=0)return path;
        var parent=Directory.GetParent(Paths.Root)?.FullName;
        return parent!=null && (File.Exists(Path.Combine(parent,"KIT.sha256")) || File.Exists(Path.Combine(parent,"BASE-runtime.sha256"))) && Directory.Exists(Path.Combine(parent,"Models"))
            ? Path.Combine(parent,"Models") : "";
    }

    public void SetFolder(string key, string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) Folders.Remove(key); else Folders[key] = path.Trim();
        Save();
    }

    public bool Option(string key, bool fallback) => Options.TryGetValue(key, out var v) ? v : fallback;

    /// <summary>Keeps an option only while it differs from its default: the file holds the owner's choices, not a copy of the defaults.</summary>
    public void SetOption(string key, bool value, bool fallback)
    {
        if (value == fallback) Options.Remove(key); else Options[key] = value;
        Save();
    }

    [JsonIgnore]
    public string LanguageInUse => LanguageFor(Language, CultureInfo.CurrentUICulture);

    /// <summary>The language of the window: the chosen one; with none chosen, Russian when the system speaks it, English otherwise (the only two there are).</summary>
    public static string LanguageFor(string chosen, CultureInfo system) => chosen switch
    {
        "ru" => "ru",
        "en" => "en",
        _ => string.Equals(system.TwoLetterISOLanguageName, "ru", StringComparison.OrdinalIgnoreCase) ? "ru" : "en",
    };

    static string File_ => Path.Combine(Paths.Config, "settings.json");
    static readonly JsonSerializerOptions Options_ = new() { WriteIndented = true };

    public static Settings Load()
    {
        try
        {
            if (File.Exists(File_)) return JsonSerializer.Deserialize<Settings>(File.ReadAllText(File_)) ?? new Settings();
        }
        catch { }
        var parent=Directory.GetParent(Paths.Root)?.FullName;
        if(parent!=null && (File.Exists(Path.Combine(parent,"KIT.sha256")) || File.Exists(Path.Combine(parent,"BASE-runtime.sha256"))) && Directory.Exists(Path.Combine(parent,"Models")))
            return new Settings {Section="local-servers",CheckOnStart=false};
        return new Settings();
    }

    // Screenshots navigate real pages but must not persist the example host, theme or navigation.
    internal bool PreviewOnly { get; set; }

    public void Save()
    {
        if (PreviewOnly) return;
        try { SafeFile.WriteAllText(File_, JsonSerializer.Serialize(this, Options_)); }
        catch (Exception ex) { Log.Warn("settings: " + ex.Message); }
    }
}
