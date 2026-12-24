using AudionSystemManager.Core;
using System.Text.RegularExpressions;

namespace AudionSystemManager.Kits;

// The only caller of the mutating mode is the typed confirmation dialog.
internal static class PythonNuke
{
    internal sealed record Plan(string Summary, string Hash, bool SkipWinget, int Count);
    static string T(string ru, string en) => Lang.Code == "en" ? en : ru;
    static string Shell => Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
    static string Script => Path.Combine(Paths.App, @"PythonNuke\Invoke-PythonNuke.ps1");
    static string Args(string mode, bool skip) =>
        $"-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{Script}\" -Mode {mode}" +
        (skip ? " -KeepWinget" : "");

    internal static string[] UninstallLineArgs(string line) =>
        PythonKit.Lines.Contains(line) ? ["uninstall","--id","Python.Python." + line,"--exact","--source","winget"] :
        throw new ArgumentOutOfRangeException(nameof(line));

    internal static Plan Parse(string text, bool audit, bool skip)
    {
        var lines = text.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries);
        var rows = lines.Where(x => x.StartsWith(audit ? "[Found] " : "[Plan] ",StringComparison.Ordinal)).ToArray();
        var digest = lines.SingleOrDefault(x => x.StartsWith("PlanHash="))?[9..] ?? "";
        if (!audit && !Regex.IsMatch(digest, @"\A[A-F0-9]{64}\z") ||
            !lines.Contains($"Count={rows.Length}") || lines.Length != rows.Length + (audit ? 1 : 2))
            throw new InvalidDataException(T("Не удалось проверить план очистки.", "Could not verify the cleanup plan."));
        return new Plan(string.Join(Environment.NewLine, rows.Select(x => x[(x.IndexOf(']')+2)..].TrimEnd())),digest,skip,rows.Length);
    }

    internal static async Task<Plan> Scan(bool audit, bool skip, CancellationToken cancel)
    {
        var result = await Exec.RunAsync(Shell, Args(audit ? "Audit" : "DryRun",skip), cancel:cancel, timeoutMs:120000);
        cancel.ThrowIfCancellationRequested();
        if (result.Code != 0 || result.TimedOut)
            throw new InvalidOperationException(T("Ошибка проверки Python", "Python scan failed") + $" ({result.Code})");
        return Parse(result.Out,audit,skip);
    }

    internal static string ApplyArgs(Plan plan, string typed)
    {
        if (typed != "NUKE" || plan.Count < 1 || !Regex.IsMatch(plan.Hash, @"\A[A-F0-9]{64}\z"))
            throw new InvalidOperationException();
        return Args("Nuke",plan.SkipWinget) + " -PlanHash " + plan.Hash + " -Confirmation NUKE";
    }

    internal static async Task Apply(Plan plan, string typed)
    {
        var code = await Exec.RunElevatedAsync(Shell,ApplyArgs(plan,typed));
        if (code == Exec.Declined) throw new OperationCanceledException();
        if (code == 0) return;
        throw new InvalidOperationException(code switch
        {
            10 or 11 => T("Изменился план или пользователь. Повтори проверку.", "Plan or user changed. Scan again."),
            12 => T("Закрой процессы Python и повтори проверку.", "Close running Python processes and scan again."),
            13 => T("Есть защищённые пути. Проверь список перед удалением без WinGet.", "Protected paths detected. Review the list before skipping WinGet."),
            14 => T("WinGet недоступен. Проверь установщик приложений Windows.", "WinGet unavailable. Check Windows App Installer."),
            15 => T("WinGet не завершил удаление. Проведи аудит.", "WinGet uninstall failed. Run an audit."),
            16 => T("Остались элементы Python. Проведи аудит.", "Python items remain. Run an audit."),
            _ => T("Очистка прервана. Проведи аудит.", "Cleanup interrupted. Run an audit.") + $" ({code})"
        });
    }
}
