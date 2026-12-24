using System.Text.Json;
using AudionSystemManager.Core;

namespace AudionSystemManager.Kits;

// The only persistent change on connect is the named, host-local Codex stdio registration.
public static class LocalAssistantKit
{
    const string Name = "audion-local";
    static string T(string ru, string en) => Lang.Code == "en" ? en : ru;
    static string Script(string name) => Path.Combine(Paths.App, "LocalAI", name + ".py");
    static string[] Args(string name, string models) => ["-I", "-B", "-X", "utf8", Script(name), "--models", models];
    static string Python(Settings settings) => PythonKit.ExecutableFor(settings, "3.12")
        ?? throw new InvalidOperationException(T("Установи Python 3.12 в разделе «Среда».", "Install Python 3.12 under Environment."));

    public static string TerminalCommand(Settings settings, string models, int gpu, string profile, bool serve, int port)
    {
        static string Quote(string value)
        {
            if (value.Any(char.IsControl) || value.IndexOfAny(['\u2018','\u2019','\u201a','\u201b']) >= 0)
                throw new ArgumentException("Unsupported character in PowerShell path");
            return "'" + value.Replace("'", "''") + "'";
        }
        LocalAiStorage.DataDrive(models);
        var args = Args("codex_local", models).Concat([serve ? "serve" : "chat", "--profile", profile,
            "--host", Environment.MachineName, "--gpu", gpu.ToString()]);
        if (serve) args = args.Concat(["--port", port.ToString()]);
        return "& " + Quote(Python(settings)) + " " + string.Join(" ", args.Select(Quote));
    }

    public static async Task<JsonElement> StatusAsync(Settings settings, string models, int? gpu = null)
    {
        LocalAiStorage.DataDrive(models);
        if (!Directory.Exists(models)) throw new DirectoryNotFoundException(models);
        var args = Args("codex_local", models).ToList();
        if (gpu != null) args.AddRange(["--gpu", gpu.Value.ToString()]);
        var result = await Exec.RunAsync(Python(settings), args, timeoutMs: 20000);
        if (!result.Ok) throw new InvalidOperationException(T("Проверь Python 3.12 и файлы LocalAI.", "Check Python 3.12 and LocalAI files."));
        using var doc = JsonDocument.Parse(result.Out);
        return doc.RootElement.Clone();
    }

    static async Task<string?> RegisteredAsync(string codex)
    {
        var result = await Exec.RunAsync(codex, ["mcp", "get", Name, "--json"], timeoutMs: 15000);
        if (!result.Ok)
        {
            if (result.Out.Contains($"No MCP server named '{Name}' found", StringComparison.Ordinal)) return null;
            throw new InvalidOperationException(T("Не удалось проверить регистрацию MCP.", "Could not verify MCP registration."));
        }
        using var doc = JsonDocument.Parse(result.Out);
        var transport = doc.RootElement.GetProperty("transport");
        if (transport.GetProperty("type").GetString() == "stdio")
        {
            var args = transport.GetProperty("args").EnumerateArray().Select(v => v.GetString()).ToArray();
            if (args is ["-I", "-B", "-X", "utf8", var script, "--models", string path]
                && string.Equals(script, Script("mcp_server"), StringComparison.OrdinalIgnoreCase)
                && Path.GetFileName(transport.GetProperty("command").GetString())?.Equals("python.exe", StringComparison.OrdinalIgnoreCase) == true)
                return path;
        }
        throw new InvalidOperationException(T("Имя audion-local занято другой установкой.", "Another installation owns audion-local."));
    }

    public static async Task<string> RegistrationAsync(Settings settings, string action, string models)
    {
        var codex = AiKit.FindExe(AiKit.Agents.Single(a => a.Id == "codex"));
        if (!codex.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(T("Нужен codex.exe.", "Install codex.exe first."));
        var previous = await RegisteredAsync(codex);
        if (action == "disconnect")
        {
            if (previous != null && (!(await Exec.RunAsync(codex, ["mcp","remove",Name], timeoutMs: 20000)).Ok ||
                await RegisteredAsync(codex) != null)) throw new InvalidOperationException(T("Не удалось отключить MCP.", "MCP removal failed."));
            return T("Регистрация audion-local удалена.", "audion-local is not registered.");
        }
        if (action == "connect")
        {
            var status = await StatusAsync(settings, models);
            models = status.GetProperty("models").GetString()!;
            if (previous != null && !string.Equals(previous, models, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(T("Сначала отключи прежнюю папку MCP.", "Disconnect the previous MCP folder first."));
            if (previous == null)
            {
                if (!File.Exists(Script("mcp_server"))) throw new FileNotFoundException(Script("mcp_server"));
                var reply = await Exec.RunAsync(codex, ["mcp","add",Name,"--",Python(settings),..Args("mcp_server",models)], timeoutMs: 20000);
                if (!reply.Ok || await RegisteredAsync(codex) != models)
                    throw new InvalidOperationException(T("Не удалось подтвердить регистрацию MCP.", "Cannot verify MCP registration."));
            }
            return T("Подключено. Открой новый чат Codex.", "Connected. Open a new Codex chat.") + "\n" + models;
        }
        if (action != "registration") throw new ArgumentException("Expected status | registration | connect | disconnect");
        return previous == null ? T("MCP не подключён.", "MCP not registered.") : "audion-local · " + previous;
    }

    public static async Task<int> RunAsync(string[] args)
    {
        try
        {
            if (args is not [_] and not [_, "--models", _]) throw new ArgumentException("--local-ai status|registration|connect|disconnect [--models PATH]");
            var settings = Settings.Load();
            var models = args.Length == 3 ? args[2] : settings.ModelPath(Environment.MachineName);
            if (args[0] == "status")
            {
                if (models.Length == 0 && args.Length == 1)
                {
                    var codex = AiKit.FindExe(AiKit.Agents.Single(a => a.Id == "codex"));
                    if (codex.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        models = await RegisteredAsync(codex) ?? "";
                }
                Console.WriteLine((await StatusAsync(settings, models)).GetRawText());
            }
            else Console.WriteLine(await RegistrationAsync(settings, args[0], models));
            return 0;
        }
        catch (Exception ex) { Console.WriteLine(ex.Message); return 1; }
    }
}
