using System.Text.Json;
using AudionSystemManager.Core;

namespace AudionSystemManager.Kits;

public static class AiTransferKit
{
    const string ResultPrefix = "::transfer::";

    public static string State => Path.Combine(Paths.State, "agent-transfer");

    public sealed record Options(bool NotesOnly = false, string Password = "", string? Fingerprint = null,
        string? Chat = null, string Query = "", int Offset = 0, bool OverwriteProfile = false,
        string? Stamp = null, Viewer? Reader = null);

    // One instance per open viewer. Never share this cache with inspection or import.
    public sealed class Viewer : IDisposable
    {
        DirectoryInfo? folder;
        FileStream? original;
        internal string? Payload { get; private set; }

        internal string Unlock(string path, string password)
        {
            if (Payload != null)
            {
                if (original?.Name != Path.GetFullPath(path)) throw new InvalidOperationException("Backup changed");
                return Payload;
            }
            original = File.OpenRead(path);
            folder = Directory.CreateTempSubdirectory("Audion-View-");
            var payload = Path.Combine(folder.FullName, "payload.zip");
            AiArchive.Unlock(path, payload, password);
            return Payload = payload;
        }

        public void Dispose()
        {
            original?.Dispose();
            if (Payload != null) File.Delete(Payload);
            if (folder != null && folder.Exists) folder.Delete();
            Payload = null;
            folder = null;
        }
    }

    public static async Task<JsonElement> RunAsync(Settings settings, string command, string? path, Guid job, bool preview,
        string[] chats, string[] categories, Dictionary<string, string> mapping, bool overwrite, bool allowSavedPaths, bool allowNewer,
        bool mergeMemory, string? planToken, CancellationToken cancel, Options? options = null)
    {
        options ??= new();
        bool locked = path != null && command is ("inspect" or "export" or "import" or "view") &&
            path.EndsWith(".aibak", StringComparison.OrdinalIgnoreCase);
        var reader = command == "view" && locked ? options.Reader : null;
        var temp = locked && reader == null ? Directory.CreateTempSubdirectory("Audion-AI-") : null;
        var zip = temp == null ? path : Path.Combine(temp.FullName, "payload.zip");
        try
        {
            if (reader != null)
                zip = await Task.Run(() => reader.Unlock(path!, options.Password), cancel);
            else if (locked && command != "export")
                await Task.Run(() => AiArchive.Unlock(path!, zip!, options.Password), cancel);
            var answer = await Call();
            if (locked && command == "export" && !preview)
                await Task.Run(() => AiArchive.Protect(zip!, path!, options.Password), cancel);
            return answer;
        }
        finally
        {
            if (temp != null)
            {
                File.Delete(zip!);
                temp.Delete();
            }
        }

        async Task<JsonElement> Call()
        {
            var python = PythonKit.ExecutableFor(settings, "3.12");
            if (python == null)
                throw new InvalidOperationException(Lang.T("Для переноса установи Python 3.12 в разделе «Среда» или разверни его портативную сборку."));
            var script = Path.Combine(AppContext.BaseDirectory, "AgentTransfer", "transfer.py");
            var request = new
            {
                command, path = zip, final_path = path, job, preview, chats, categories, mapping, overwrite, state = State,
                notes_only = options.NotesOnly, chat = options.Chat, query = options.Query, offset = options.Offset,
                fingerprint = options.Fingerprint, stamp = options.Stamp, overwrite_profile = options.OverwriteProfile,
                allow_saved_paths = allowSavedPaths, allow_newer = allowNewer, merge_memory = mergeMemory, plan_token = planToken,
            };
            var response = await Exec.RunAsync(python, new[] { "-E", "-B", "-X", "utf8", script }, cancel: cancel,
                standardInput: JsonSerializer.Serialize(request), workDir: Path.GetDirectoryName(script),
                environment: new Dictionary<string, string> { ["PYTHON_ZSTANDARD_IMPORT_POLICY"] = "cext" });
            var result = response.Out.Split('\n').LastOrDefault(line => line.StartsWith(ResultPrefix, StringComparison.Ordinal));
            if (!response.Ok || result == null)
            {
                Log.Warn(Lang.F("Движок переноса завершился с кодом {0}.", response.Code));
                throw new InvalidOperationException(Lang.T("Проверь, что Python 3.12 запускается и файлы переноса на месте."));
            }
            using var doc = JsonDocument.Parse(result[ResultPrefix.Length..]);
            if (doc.RootElement.TryGetProperty("error", out var error))
                throw new InvalidOperationException(error.GetString());
            return doc.RootElement.GetProperty("result").Clone();
        }
    }
}
