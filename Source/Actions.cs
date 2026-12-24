using System;
using System.Linq;
using System.Threading.Tasks;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;

namespace AudionSystemManager;

/// <summary>
/// The sections by their ids and the two permanent buttons at the bottom (DOWNLOAD and INSTALL / UNPACK): what each means for the section
/// chosen on top in the mode chosen on its page. The pages call the same methods from their own buttons.
/// </summary>
public static class Actions
{
    public static readonly string[] Kits = { PowerShellKit.Id, TerminalKit.Id, PythonKit.Id, VsCodeKit.Id, GitKit.Id, AiKit.Id };

    public static string Title(string id) => id switch { "pwsh" => "POWERSHELL 7", "terminal" => "TERMINAL", "python" => "PYTHON", "git" => "GIT", "ai" => "AI CLI", _ => "VS CODE" };
    public static string Name(string id) => id switch { "pwsh" => "PowerShell 7", "terminal" => "Windows Terminal", "python" => "Python " + PythonKit.Line(Session.Settings), "git" => "Git", "ai" => "AI CLI", _ => "VS Code" };
    public static string Glyph(string id) => id switch { "pwsh" => "terminal", "terminal" => "square-terminal", "python" => "logo:python", "git" => "logo:git", "ai" => "bot", _ => "logo:vscode" };
    public static string Ink(string id) => id switch { "pwsh" => "AppInkPwsh", "terminal" => "AppInkTerminal", "python" => "AppInkPython", "git" => "AppInkGit", "ai" => "AppInkAi", _ => "AppInkVsCode" };

    /// <summary>The picture of a section: the logo of Python and VS Code in their colours, the prompt of PowerShell and Terminal in the accent of the section.</summary>
    public static Avalonia.Controls.Control Icon(string id, double size) =>
        Glyph(id).StartsWith("logo:", StringComparison.Ordinal) ? Views.Ui.Logo(Glyph(id)[5..], size) : Views.Ui.Icon(Glyph(id), size, false, Ink(id));

    public static KitState StateOf(string id) => id switch
    {
        "pwsh" => PowerShellKit.State(Session.Settings),
        "terminal" => TerminalKit.State(Session.Settings),
        "python" => PythonKit.State(Session.Settings),
        "git" => GitKit.State(Session.Settings),
        "ai" => AiKit.State(Session.Settings),
        _ => VsCodeKit.State(Session.Settings),
    };

    static bool Portable(string id) => Session.Settings.Mode(id) == "portable";

    /// <summary>Is there anything to download in this mode? The installed Windows Terminal comes from the Store (or WinGet), not as a file.</summary>
    public static bool CanDownload(string id) => id != "ai" && !(id == "terminal" && !Portable(id));

    /// <summary>DOWNLOAD: the installer or the portable archive of the latest version into Download\.</summary>
    public static Task<bool> DownloadAsync(string id)
    {
        var s = Session.Settings;
        var portable = Portable(id);
        var what = portable ? Lang.T("портативная сборка") : Lang.T("установщик");
        return Session.RunAsync(Lang.F("{0}: скачать ({1})", Name(id), what), async (progress, _, cancel) =>
        {
            switch (id)
            {
                case "pwsh": await PowerShellKit.DownloadAsync(portable ? "zip" : "msi", progress, cancel); break;
                case "terminal": await TerminalKit.DownloadAsync(progress, cancel); break;
                case "python": await PythonKit.DownloadAsync(s, portable ? "zip" : "exe", progress, cancel); break;
                case "git": await GitKit.DownloadAsync(portable ? "portable" : "system", progress, cancel); break;
                case "ai": break;
                default: await VsCodeKit.DownloadAsync(portable ? "zip" : VsCodeKit.Kind(s), progress, cancel); break;
            }
        });
    }

    /// <summary>
    /// INSTALL (the system mode) or UNPACK (the portable one): what the old kits did with their main command file, with the options of the
    /// page. <paramref name="force"/> - again, even when the same version is there.
    /// </summary>
    public static async Task<bool> InstallAsync(string id, bool force = false)
    {
        var s = Session.Settings;
        var portable = Portable(id);
        // VS Code: an update of the one that is there replaces the program only, with no window. An install, a reinstall and an unpacking
        // again choose first in a window what goes in with it - the settings of the author and which extensions; a closed window starts
        // nothing, and the journal says so. While another operation runs the window is not shown: the run below says the program is busy.
        if (id == VsCodeKit.Id && (force || !VsCodeKit.IsUpdate(s)) && !Session.Busy && Session.Owner is { } owner
            && !await Views.ExtensionsWindow.AskAsync(owner, portable ? "РАЗВЕРНУТЬ" : "УСТАНОВИТЬ", true, portable))
        {
            Log.Info(portable ? Lang.T("VS Code: развёртывание не начато — окно выбора закрыто") : Lang.T("VS Code: установка не начата — окно выбора закрыто"));
            return false;
        }
        var title = id == "ai" ? Lang.T("AI CLI: поставить и обновить")
            : portable ? Lang.F("{0}: развернуть портативную сборку", Name(id)) : Lang.F("{0}: установить", Name(id));
        return await Session.RunAsync(title, async (progress, stoppable, cancel) =>
        {
            switch (id)
            {
                case "pwsh":
                    if (portable) await PowerShellKit.DeployAsync(s, progress, cancel);
                    else await PowerShellKit.InstallAsync(s, force, progress, stoppable, cancel);
                    break;
                case "terminal":
                    if (portable) await TerminalKit.DeployAsync(s, s.Option("terminal.preset", true), progress, cancel);
                    else
                    {
                        var state = TerminalKit.State(s);
                        if (!state.Installed || state.Newer == true || force) await TerminalKit.InstallAsync(progress, cancel);
                        TerminalKit.ApplySystemIfWanted(s);
                    }
                    break;
                case "python":
                    if (portable) await PythonKit.DeployAsync(s, progress, cancel);
                    else await PythonKit.InstallAsync(s, force, progress, stoppable, cancel);
                    break;
                case "git":
                    if (portable) await GitKit.DeployAsync(s, progress, cancel);
                    else await GitKit.InstallAsync(s, force, progress, stoppable, cancel);
                    break;
                case "ai":
                    await AiKit.InstallAllAsync(AiKit.Agents.Where(a => AiKit.Picked(s, a)), cancel);
                    break;
                default:
                    if (portable) await VsCodeKit.DeployAsync(s, progress, cancel);
                    else await VsCodeKit.InstallAsync(s, force, progress, stoppable, cancel);
                    break;
            }
        });
    }

    /// <summary>The program of a section in a window of its own: the installed one or the portable one, by the mode.</summary>
    public static void Start(string id)
    {
        var s = Session.Settings;
        var portable = Portable(id);
        var ok = id switch
        {
            "pwsh" => PowerShellKit.Start(s, portable),
            "terminal" => TerminalKit.Start(s, portable),
            "python" => PythonKit.Start(s, portable),
            "git" => GitKit.Start(s, portable),
            "ai" => false,
            _ => VsCodeKit.Start(s, portable),
        };
        if (!ok) Session.Notify(Lang.F("{0}: запускать нечего — программа не установлена", Name(id)), Level.Warn);
    }
}
