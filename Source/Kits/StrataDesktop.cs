using AudionSystemManager.Core;

namespace AudionSystemManager.Kits;

// The Windows desktop setup ships control\strata.py and its own private python.
// No PATH edits or global Python environment are needed.
internal static class StrataDesktop
{
    internal const string Executable="strata-desktop.exe";
    static string? KnownFolder;
    static IEnumerable<string> Locations()
    {
        if(KnownFolder is {} folder) yield return folder;
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Strata");
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Strata");
        yield return LocalAiKit.StrataFolder;
    }
    internal static string? Folder=>Locations().FirstOrDefault(d=>File.Exists(Path.Combine(d,Executable)));

    internal static string? ChooseTerminal(params string?[] paths)=>paths.FirstOrDefault(folder=>
        folder!=null && File.Exists(Path.Combine(folder,"strata.py")) && File.Exists(Path.Combine(folder,"python","python.exe")));

    internal static string? Bundled=>Folder is {} home ? ChooseTerminal(Path.Combine(home,"control")) : null;

    internal static string RemovalWarning(string? terminal,string? bundled,bool en)
    {
        if(terminal==null) return "";
        if(string.Equals(terminal,bundled,StringComparison.OrdinalIgnoreCase))
            return en ? "The active bundled CLI will also be removed." : "Вместе с приложением удалится активный встроенный CLI.";
        var portable=string.Equals(terminal,LocalAiKit.StrataPortable,StringComparison.OrdinalIgnoreCase);
        var notice=portable
            ? (en?"Portable Strata Terminal is installed.":"Установлена портативная Strata Terminal.")
            : (en?"A separate Strata Terminal is installed.":"Обнаружена отдельная установка Strata Terminal.");
        return notice+(en
            ? "\nLeave “Also remove my Strata data” unchecked. Clearing shared data can remove models, chats and settings used by Terminal."
            : "\nНе ставь галочку «Also remove my Strata data» (удалить данные Strata). Можно потерять общие модели, чаты и настройки.");
    }

    internal static (string Version,string Path) Installed()
    {
        var entries=WindowsApps.Find("strata-desktop").Distinct().ToList();
        var dirs=entries.Select(x=>x.Location.Trim('"')).Where(Path.IsPathFullyQualified);
        KnownFolder=dirs.FirstOrDefault(d=>File.Exists(Path.Combine(d,Executable)));
        if(Folder is not {} home) return ("","");
        var exe=Path.Combine(home,Executable);
        var version=Kit.FileVersion(exe);
        if(version=="" && entries.Count==1) version=entries[0].Version;
        return (version,exe);
    }

    internal static void RequireStopped()
    {
        if(Folder is {} home && Exec.RunningFrom(home,"strata-desktop","python","pythonw","strata","node").Count!=0)
            throw new IOException(Lang.T("Закрой Strata Desktop и останови его сервер."));
    }

    internal static async Task Install(Progress progress,Action<bool> stop,CancellationToken ct)
    {
        RequireStopped();
        await IdeKit.InstallAsync(LocalAiKit.Desktop,false,progress,stop,ct);
        if(Installed().Path=="") throw new IOException(Lang.T("Установка Strata Desktop не подтверждена."));
        if(Bundled is {} cli) Log.Ok("Strata Desktop · CLI · "+cli);
        else Log.Warn(Lang.T("Встроенный CLI не найден. Можно развернуть Strata Terminal отдельно."));
    }
}
