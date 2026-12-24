using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AudionSystemManager.Kits;

namespace AudionSystemManager.Core;

/// <summary>
/// The command line, for the checks of a build and for runs with no window (nothing to click, the journal goes to the console):
///   --state                                       the state of every section in both modes
///   --latest                                      ask the sources for the latest versions now
///   --run &lt;section&gt; &lt;download|install&gt; [--mode system|portable] [--force]
///                                                 what DOWNLOAD and INSTALL at the bottom do, for pwsh, terminal, python, vscode, git, gh or ai;
///                                                 --mode for this run only, the settings keep theirs
/// It ends with 0 when everything asked for is done, 1 when something failed, 2 when the command is not understood.
/// </summary>
public static class Cli
{
    static readonly string[] Sections = { "pwsh", "terminal", "python", "vscode", "git", "gh", "ai", "opencode" };

    const string Usage = "Use: --state | --latest | --run <kit> <download|install> [--mode system|portable] [--force] | --basalt-server | --workspace";

    /// <summary>A command line understood: the command; for --run its section, verb, mode (null - the one of the settings) and --force.</summary>
    public sealed record Command(string Name, string Section = "", string Verb = "", string? Mode = null, bool Force = false);

    [DllImport("kernel32.dll")]
    static extern bool AttachConsole(int processId);

    /// <summary>Runs the command if the arguments hold one. false - they do not: the window starts as usual.</summary>
    public static bool TryRun(string[] args, out int exit)
    {
        exit = 0;
        // the window's own: no options at all, or --shots <folder> (the window draws its pages into files)
        if (!args.Any(a => a.StartsWith("--", StringComparison.Ordinal)) || args.Contains("--shots")) return false;
        // A window program has no console of its own: what it prints goes to the console of the one that started it, when there is one.
        try { AttachConsole(-1); Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        if (args[0] == "--agent-removal")
        {
            exit = AgentRemoval.Command(args[1..]).GetAwaiter().GetResult();
            return true;
        }
        if (args[0] == "--local-ai")
        {
            exit = LocalAssistantKit.RunAsync(args[1..]).GetAwaiter().GetResult();
            return true;
        }
        if (args[0] == "--workspace")
        {
            exit = WorkspaceCli.Run(args[1..]).GetAwaiter().GetResult();
            return true;
        }
        if (args[0] == "--basalt-server")
        {
            exit = BasaltServerAsync(args).GetAwaiter().GetResult();
            return true;
        }
        if (Parse(args, out var command) is { } problem) { Say("[ERROR] " + problem); Say(Usage); exit = 2; return true; }
        Log.Line += (_, level, text) => Write(level, text);
        exit = command!.Name switch
        {
            "--state" => State(),
            "--latest" => LatestAsync().GetAwaiter().GetResult(),
            _ => RunAsync(command).GetAwaiter().GetResult(),
        };
        return true;
    }

    /// <summary>
    /// Reads the whole command line before anything is done. A word it does not know, a mode other than system or portable, an option
    /// given twice or without its value: nothing runs, and the answer is 2. A typo must never turn into another mode of an install.
    /// </summary>
    public static string? Parse(string[] args, out Command? command)
    {
        command = null;
        var name = args.ElementAtOrDefault(0) ?? "";
        switch (name)
        {
            case "--state":
            case "--latest":
                if (args.Length > 1) return $"{name} takes nothing more, not '{args[1]}'.";
                command = new Command(name);
                return null;
            case "--run":
                var section = args.ElementAtOrDefault(1) ?? "";
                var verb = args.ElementAtOrDefault(2) ?? "";
                if (!Sections.Contains(section) && IdeKit.Find(section) is null) return $"Unknown section '{section}'.";
                if (verb is not ("download" or "install")) return $"Unknown action '{verb}': download or install.";
                string? mode = null;
                var force = false;
                for (int i = 3; i < args.Length; i++)
                {
                    if (args[i] == "--mode" && mode == null)
                    {
                        mode = args.ElementAtOrDefault(++i) ?? "";
                        if (mode is not ("system" or "portable")) return $"--mode takes system or portable, not '{mode}'.";
                    }
                    else if (args[i] == "--force" && !force) force = true;
                    else return $"Unknown or repeated option '{args[i]}'.";
                }
                if (section == "opencode" && mode == "system") return "OpenCode uses the portable mode.";
                command = new Command(name, section, verb, mode, force);
                return null;
            default:
                return $"Unknown option '{name}'.";
        }
    }

    static void Say(string text) { try { Console.WriteLine(text); } catch { } }

    static async Task<int> BasaltServerAsync(string[] args)
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromMinutes(90));
        Log.Line += (_, level, text) => Write(level, text);
        try
        {
            switch (args)
            {
                case ["--basalt-server", "catalog", var path]:
                    LocalAiStorage.Volume? volume = null;
                    try { volume = await LocalAiStorage.SuggestAsync(cancel.Token); }
                    catch (IOException e) when (!cancel.IsCancellationRequested) { Log.Warn(e.Message); }
                    SafeFile.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(new
                    {
                        preferBasalt = (await WorkspaceRuntime.Devices(cancel.Token)).Any(d => d.BasaltCompatible),
                        data = volume?.Folder ?? "", port = BasaltKit.Port, networkPort = 8080,
                        models = BasaltKit.Models.Select(model => new { model.Name, model.File, model.Context, model.ExpertTiers }),
                    }));
                    return 0;
                case ["--basalt-server", "plan", var path]:
                    var check = await BasaltServerKit.InspectAsync(BasaltServerKit.ReadPlan(path), cancel.Token);
                    Say(System.Text.Json.JsonSerializer.Serialize(new
                    {
                        check.Model.Name, check.Model.Context, check.Gpu, bytes = check.Weights.Size, check.Free, check.ExistingSize,
                        directory = check.Plan.Data, endpoint = check.Plan.Api.AbsoluteUri,
                    }));
                    return 0;
                case ["--basalt-server", "apply", var path]:
                    await BasaltServerKit.ApplyAsync(BasaltServerKit.ReadPlan(path), Settings.Load(), (_, _, _) => { }, _ => { }, cancel.Token);
                    return 0;
                case ["--basalt-server", "status"]:
                    var state = BasaltServerKit.Status();
                    Say(System.Text.Json.JsonSerializer.Serialize(new { running = BasaltServerKit.Running, state.Phase, state.Error }));
                    return 0;
                case ["--basalt-server", "start"]:
                    await BasaltServerKit.StartAsync(cancel.Token);
                    return 0;
                case ["--basalt-server", "stop"]:
                    await BasaltServerKit.StopAsync(cancel.Token);
                    return 0;
                case ["--basalt-server", "client-md", var path]:
                    var plan = BasaltServerKit.Saved() ?? throw new InvalidOperationException("Apply a Basalt server plan first.");
                    SafeFile.WriteAllText(path, BasaltServerKit.ClientMarkdown(plan));
                    Say(System.IO.Path.GetFullPath(path));
                    return 0;
                default:
                    Say("Use: --basalt-server catalog <output.json> | plan|apply <plan.json> | status | start | stop | client-md <output.md>");
                    return 2;
            }
        }
        catch (Exception ex) { Log.Error(ex.Message); return 1; }
    }

    static void Write(LogLevel level, string text)
    {
        var mark = level switch { LogLevel.Ok => "[OK]   ", LogLevel.Warn => "[WARN] ", LogLevel.Error => "[ERROR]", LogLevel.Step => "[STEP] ", _ => "       " };
        Say(mark + " " + text);
    }

    static int State()
    {
        foreach (var id in new[] { "pwsh", "terminal", "python", "vscode", "git" })
            foreach (var mode in new[] { "system", "portable" })
            {
                var s = Settings.Load();
                s.Modes[id] = mode;
                var state = id switch { "pwsh" => PowerShellKit.State(s), "terminal" => TerminalKit.State(s), "python" => PythonKit.State(s), "git" => GitKit.State(s), _ => VsCodeKit.State(s) };
                Say($"{id,-9} {mode,-9} installed={(state.Installed ? state.Version : "-"),-14} latest={(state.Latest.Length > 0 ? state.Latest : "?"),-14} downloaded={(state.Downloaded.Length > 0 ? System.IO.Path.GetFileName(state.Downloaded) : "-")}  {state.Where}");
            }
        foreach (var a in AiKit.States())
            Say($"ai.{a.Agent.Id,-11} installed={(a.Installed ? a.Version : "-"),-14} latest={(a.Latest.Length > 0 ? a.Latest : "?"),-14} signed-in={(a.SignedIn switch { true => "yes", false => "no", null => "?" })}  {a.Exe}");
        var gh = GhKit.Exe(Settings.Load());
        Say($"gh        installed={(gh.Length > 0 ? GhKit.VersionOf(gh) : "-"),-14} latest={(Versions.Of("gh") is { Length: > 0 } g ? g : "?"),-14} signed-in={(GhKit.SignedIn ? "yes" : "no")}  {gh}");
        return 0;
    }

    static async Task<int> LatestAsync()
    {
        await Versions.CheckAsync(true);
        var keys = new[] { "pwsh", PowerShellKit.MsiKey, "terminal", TerminalKit.WingetKey }.Concat(PythonKit.Lines.SelectMany(l => new[] { PythonKit.VersionKey("exe", l), PythonKit.VersionKey("zip", l) })).Concat(new[] { "vscode.system", "vscode.user", "vscode.zip", "git", "gh" }).Concat(AiKit.Agents.Select(a => "ai." + a.Id)).ToArray();
        foreach (var key in keys) Say($"{key,-14} {(Versions.Of(key) is { Length: > 0 } v ? v : "?")}");
        // a machine without WinGet has no version of it to give, and that is no failure of the sources
        return keys.All(k => Versions.Of(k).Length > 0 || k == TerminalKit.WingetKey) ? 0 : 1;
    }

    static async Task<int> RunAsync(Command command)
    {
        var (section, verb, force) = (command.Section, command.Verb, command.Force);
        var s = Settings.Load();
        if (command.Mode != null) s.Modes[section] = command.Mode;
        var portable = s.Mode(section) == "portable";
        var step = -1L;
        void Progress(string phase, long done, long total)
        {
            if (total <= 0) return;
            var tenth = done * 10 / total;
            if (tenth > step) { step = tenth; Say($"        {phase} {tenth * 10}%"); }
            if (tenth >= 10) step = -1;
        }
        void Stoppable(bool _) { }
        using var cancel = new CancellationTokenSource(TimeSpan.FromMinutes(60));
        try
        {
            if (section == "opencode")
            {
                if (verb == "download") await LocalAiKit.DownloadOpenCodeAsync(Progress, cancel.Token);
                else await LocalAiKit.InstallOpenCodeAsync(Progress, Stoppable, cancel.Token);
                Log.Ok("done");
                return 0;
            }
            if (IdeKit.Find(section) is { } product)
            {
                if (verb == "download") await IdeKit.DownloadAsync(product, portable, Progress, cancel.Token);
                else await IdeKit.InstallAsync(product, portable, Progress, Stoppable, cancel.Token);
                Log.Ok("done");
                return 0;
            }
            if (verb == "download")
            {
                switch (section)
                {
                    case "pwsh": await PowerShellKit.DownloadAsync(portable ? "zip" : "msi", Progress, cancel.Token); break;
                    case "terminal": await TerminalKit.DownloadAsync(Progress, cancel.Token); break;
                    case "python": await PythonKit.DownloadAsync(s, portable ? "zip" : "exe", Progress, cancel.Token); break;
                    case "git": await GitKit.DownloadAsync(portable ? "portable" : "system", Progress, cancel.Token); break;
                    case "ai": case "gh": Say("[INFO] nothing to download: installed by its own installer"); break;
                    default: await VsCodeKit.DownloadAsync(portable ? "zip" : VsCodeKit.Kind(s), Progress, cancel.Token); break;
                }
            }
            else
            {
                switch (section)
                {
                    case "pwsh": if (portable) await PowerShellKit.DeployAsync(s, Progress, cancel.Token); else await PowerShellKit.InstallAsync(s, force, Progress, Stoppable, cancel.Token); break;
                    case "terminal":
                        if (portable) await TerminalKit.DeployAsync(s, s.Option("terminal.preset", true), Progress, cancel.Token);
                        else
                        {
                            var state = TerminalKit.State(s);
                            if (!state.Installed || state.Newer == true || force) await TerminalKit.InstallAsync(Progress, cancel.Token);
                            TerminalKit.ApplySystemIfWanted(s);
                        }
                        break;
                    case "python": if (portable) await PythonKit.DeployAsync(s, Progress, cancel.Token); else await PythonKit.InstallAsync(s, force, Progress, Stoppable, cancel.Token); break;
                    case "git": if (portable) await GitKit.DeployAsync(s, Progress, cancel.Token); else await GitKit.InstallAsync(s, force, Progress, Stoppable, cancel.Token); break;
                    case "gh": s.Modes["git"] = s.Mode(section); await GhKit.InstallAsync(s, Progress, Stoppable, cancel.Token); break;
                    case "ai": await AiKit.InstallAllAsync(AiKit.Agents.Where(a => AiKit.Picked(s, a)), cancel.Token); break;
                    default: if (portable) await VsCodeKit.DeployAsync(s, Progress, cancel.Token); else await VsCodeKit.InstallAsync(s, force, Progress, Stoppable, cancel.Token); break;
                }
            }
            Log.Ok("done");
            return 0;
        }
        catch (Exception ex)
        {
            Log.Error(ex.Message);
            return 1;
        }
    }
}
