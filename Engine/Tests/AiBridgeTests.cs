using System.Text.Json;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;

// Opt-in end-to-end test: run with --only "ai bridge" on a workstation with Python 3.12.
internal static class AiBridgeTests
{
    internal static async Task Run(string root, string scratch, Action<string, bool> check)
    {
        var original = new Dictionary<string, string?>();
        var source = Path.Combine(root, "Source", "AgentTransfer");
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            if (Path.GetExtension(file) is not (".py" or ".pyd")) continue;
            var target = Path.Combine(AppContext.BaseDirectory, "AgentTransfer", Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, true);
        }
        try
        {
            foreach (var name in new[] { "USERPROFILE", "APPDATA", "LOCALAPPDATA", "CODEX_HOME", "CODEX_SQLITE_HOME", "CLAUDE_CONFIG_DIR", "GROK_HOME" })
            {
                original[name] = Environment.GetEnvironmentVariable(name);
                Environment.SetEnvironmentVariable(name, Path.Combine(scratch, name));
            }
            var identity = Guid.NewGuid().ToString();
            var folder = Path.Combine(scratch, "CLAUDE_CONFIG_DIR", "projects", "test");
            Directory.CreateDirectory(folder);
            // Incompressible text exercises several AIBAK records as well as viewer pagination.
            var padding = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(4 * 1024 * 1024));
            var row = new { type = "user", sessionId = identity, cwd = scratch, message = new { content = "Синтетический диалог" + padding + "marker" } };
            File.WriteAllText(Path.Combine(folder, identity + ".jsonl"), JsonSerializer.Serialize(row));
            var settings = new Settings();
            var password = Guid.NewGuid().ToString();
            var backup = Path.Combine(scratch, "Проверка.aibak");
            var job = Guid.NewGuid();
            Task<JsonElement> Run(string command, string? token = null, AiTransferKit.Options? options = null) =>
                AiTransferKit.RunAsync(settings, command, backup, job, token == null, ["claude:"+identity], [], new(),
                    false, false, false, false, token, CancellationToken.None, options ?? new(Password:password, Chat:"claude:"+identity));
            var preview = await Run("export");
            await Run("export", preview.GetProperty("plan_token").GetString());
            check("AI bridge: protected export", new FileInfo(backup).Length > 3 * 1024 * 1024 && !Directory.EnumerateFiles(scratch, "*.zip").Any());
            Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", Path.Combine(scratch, "empty"));
            var data = await Run("inspect");
            check("AI bridge: verified inventory", data.GetProperty("chats")[0].GetProperty("messages").GetInt32() == 1);
            string? cached;
            using (var viewer = new AiTransferKit.Viewer())
            {
                var options = new AiTransferKit.Options(Password:password, Chat:"claude:"+identity,
                    Fingerprint:data.GetProperty("fingerprint").GetString(), Stamp:data.GetProperty("stamp").GetString(), Reader:viewer);
                var first = await Run("view", options:options);
                cached = viewer.Payload;
                check("AI bridge: first page", first.GetProperty("text").GetString()!.Contains("Синтетический диалог")
                    && first.GetProperty("more").GetBoolean() && File.Exists(cached));
                var last = await Run("view", options:options with { Password = "", Offset = padding.Length });
                check("AI bridge: later page without decryption", last.GetProperty("text").GetString()!.Contains("marker")
                    && !last.GetProperty("more").GetBoolean() && viewer.Payload == cached);
                var none = await Run("view", options: options with { Password = "", Query = "no such text" });
                check("AI bridge: search reuses session", none.GetProperty("text").GetString() == "" && viewer.Payload == cached);
            }
            check("AI bridge: close removes temporary archive", !File.Exists(cached) && !Directory.Exists(Path.GetDirectoryName(cached)));
            var plan = await Run("import");
            check("AI bridge: new profile plan", plan.GetProperty("counts").GetProperty("ADD").GetInt32() == 1);
        }
        finally
        {
            foreach (var pair in original) Environment.SetEnvironmentVariable(pair.Key, pair.Value);
        }
    }
}
