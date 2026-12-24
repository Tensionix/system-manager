using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using AudionSystemManager.Core;

namespace AudionSystemManager.Kits;

public static class LocalAiKit
{
    const string StrataRepo = "Niko1221/Strata";
    public const string StrataDocs = "https://github.com/Niko1221/Strata/blob/main/docs/TERMINAL_LAUNCH.md";
    public const string OpenCodeDocs = "https://opencode.ai/docs/providers/#custom";
    public const string LlamaReleases = "https://github.com/ggml-org/llama.cpp/releases/latest";

    public static readonly IdeKit.Product Desktop = new("strata-desktop", "Strata",
        "https://github.com/Niko1221/Strata/releases/latest", StrataRepo, "Strata-{version}-windows-x64-setup.exe");
    internal static readonly IdeKit.Product OpenCode = new("opencode", "OpenCode", OpenCodeDocs, "anomalyco/opencode",
        "", "opencode-windows-x64-baseline.zip", "opencode.exe");

    public sealed record Model(string Name, string Family, string Id, string Context, string Page)
    {
        public override string ToString() => Name;
    }

    public static readonly Model[] Models =
    {
        new("Inkling 2 Mini · ISTA-DASLab IQ3_S", "inkling-2-mini", "ista-iq3", "16k", "https://huggingface.co/ISTA-DASLab/Inkling-2-Mini-GSQ-RCO-GGUF"),
        new("Inkling 2 Mini SQ-10", "inkling-2-mini", "SQ-10", "16k", "https://huggingface.co/strata-engine/Inkling-2-Mini-Strata"),
        new("Qwen Flash-Next IQ2_XS", "qwen", "iq2_xs", "16k", "https://huggingface.co/ISTA-DASLab/Qwen3.8-Flash-Next-GSQ-RCO-GGUF"),
        new("Qwen Flash-Next IQ3_XXS", "qwen", "iq3_xxs", "32k", "https://huggingface.co/ISTA-DASLab/Qwen3.8-Flash-Next-GSQ-RCO-GGUF"),
        new("Qwen Flash-Next IQ3_S", "qwen", "iq3_s", "16k", "https://huggingface.co/ISTA-DASLab/Qwen3.8-Flash-Next-GSQ-RCO-GGUF"),
        new("Qwen3.6-35B-A3B UD-Q4_K_XL", "qwen36", "ud-q4_k_xl", "16k", "https://huggingface.co/unsloth/Qwen3.6-35B-A3B-GGUF"),
    };

    public static string StrataFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Strata");
    internal static string StrataPortable => Paths.PortableDefault("Strata Terminal");
    public static string OpenCodePortable => IdeKit.PortableFolder(OpenCode);
    public static string? StrataTerminal => StrataDesktop.ChooseTerminal(StrataPortable,
        Path.Combine(StrataFolder, "terminal"), StrataDesktop.Bundled);
    public static string? OpenCodeExe => File.Exists(Path.Combine(OpenCodePortable, OpenCode.Exe))
        ? Path.Combine(OpenCodePortable, OpenCode.Exe) : Exec.Which(OpenCode.Exe);

    internal static string TerminalVersion()
    {
        if(StrataTerminal is not {} folder) return "";
        foreach(var name in new[]{"VERSION",".audion-version"})
        {
            var f=Path.Combine(folder,name);
            if(File.Exists(f)) return Net.Number(File.ReadAllText(f));
        }
        return "";
    }

    public static async Task InstallTerminalAsync(Progress progress, CancellationToken cancel)
    {
        if (StrataTerminal is {} active && active!=StrataPortable)
        {
            Log.Ok("Strata CLI · "+active);
            return;
        }
        var (release, archive) = await TerminalPackageAsync(cancel);
        Versions.Put("engine.strata",release);
        var current=TerminalVersion();
        if(StrataTerminal!=null && current=="") throw new IOException("Unknown Strata Terminal version");
        Kit.RefuseOlder("Strata Terminal", current, release.Version);
        var path = await Kit.FetchAsync(release.Url, archive, @"^strata-control-(\d+(?:\.\d+)+)-windows-x86_64\.zip$", release.Sha256, progress, cancel);
        if(Exec.RunningFrom(StrataPortable,"python","pythonw","strata").Count>0)
            throw new IOException(Lang.T("Сначала останови Strata Terminal."));
        if(current!=TerminalVersion()) throw new IOException("Strata Terminal · version changed");
        Kit.Deploy(path, stage =>
        {
            Zip.Extract(path, stage, false, null, (done, total) => progress("unpack", done, total), cancel);
            if (!File.Exists(Path.Combine(stage, "python", "python.exe"))) throw new InvalidDataException("strata-control: python/python.exe");
            var file=Path.Combine(stage,"VERSION");
            if(File.Exists(file) && Net.Number(File.ReadAllText(file))!=release.Version)
                throw new InvalidDataException("strata-control · version");
            File.WriteAllText(Path.Combine(stage, ".audion-version"), release.Version);
        }, StrataPortable, "strata.py", Array.Empty<string>(),recycleOld:true);
        Log.Ok(StrataPortable);
    }

    public static async Task<(Latest Release, string Archive)> TerminalPackageAsync(CancellationToken cancel)
    {
        var desktop = await IdeKit.PackageAsync(Desktop, false, cancel);
        var baseUrl = new Uri(new Uri(desktop.Url), ".");
        var manifest = await Net.GetTextAsync(new Uri(baseUrl, "install-manifest.txt").AbsoluteUri, 20, cancel);
        var row = Regex.Match(manifest, @"(?m)^windows-x86_64 (\d+(?:\.\d+)+) (strata-control-\1-windows-x86_64\.zip) ([a-fA-F0-9]{64}) [0-9]+\r?$");
        if (!row.Success) throw new InvalidDataException(Lang.T("В описи Strata нет пакета Terminal для Windows x64."));
        var file = row.Groups[2].Value;
        return (new Latest(row.Groups[1].Value, new Uri(baseUrl, file).AbsoluteUri, row.Groups[3].Value), file);
    }

    public static Task InstallOpenCodeAsync(Progress progress, Action<bool> stoppable, CancellationToken cancel) =>
        IdeKit.InstallAsync(OpenCode, true, progress, stoppable, cancel);

    public static Task<string> DownloadOpenCodeAsync(Progress progress, CancellationToken cancel) =>
        IdeKit.DownloadAsync(OpenCode, true, progress, cancel);

    static readonly HttpClient Api = new(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(7), MaxResponseContentBufferSize = 1024 * 1024 };

    public static Uri Endpoint(string input)
    {
        if (!Uri.TryCreate(input.Trim(), UriKind.Absolute, out var uri) || uri.UserInfo.Length != 0 ||
            uri.Query.Length != 0 || uri.Fragment.Length != 0 ||
            (uri.Scheme != "https" && !(uri.Scheme == "http" && uri.IsLoopback)))
            throw new InvalidOperationException(Lang.T("Укажи адрес loopback или HTTPS без логина, ключа и параметров."));
        var path = uri.AbsolutePath.TrimEnd('/');
        if (!path.EndsWith("/v1", StringComparison.Ordinal)) path += "/v1";
        return new UriBuilder(uri) { Path = path }.Uri;
    }

    public static async Task<string[]> ModelsAsync(Uri endpoint, CancellationToken cancel, string? key = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, endpoint.AbsoluteUri.TrimEnd('/') + "/models");
        if (key != null) request.Headers.Authorization = new("Bearer", key);
        using var response = await Api.SendAsync(request, cancel);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new InvalidOperationException(Lang.T("API доступен и требует ключ. Настрой ключ в клиенте Strata или OpenCode."));
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(cancel));
        if (!json.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException(Lang.T("Проверь, что адрес ведёт на OpenAI-совместимый API."));
        return data.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object && e.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String)
            .Select(e => e.GetProperty("id").GetString()!).Where(id => id.Length is > 0 and <= 256 && !id.Any(char.IsControl)).Distinct().ToArray();
    }

    public static string OpenCodeConfig(Uri endpoint, string model, bool envKey, string providerId = "audion-local",
        string keyVariable = "STRATA_API_KEY", int? context = null, bool vision = false)
    {
        var settings = new Dictionary<string, string> { ["baseURL"] = endpoint.AbsoluteUri.TrimEnd('/') };
        if (envKey) settings["apiKey"] = "{env:" + keyVariable + "}";
        var entry = new Dictionary<string, object> { ["modelID"] = model, ["name"] = model };
        if (vision) entry["capabilities"] = new { input = new[] { "text", "image" }, output = new[] { "text" } };
        if (context is { } tokens)
        {
            WorkspacePlan.CheckContext(tokens);
            entry["limit"] = new { context = tokens, output = Math.Min(tokens, 4096) };
        }
        var json = new Dictionary<string, object>
        {
            ["$schema"] = "https://opencode.ai/config.json",
            ["model"] = providerId + "/local-model",
            ["providers"] = new Dictionary<string, object>
            {
                [providerId] = new
                {
                    name = "Local AI",
                    package = "@opencode/ai/providers/openai-compatible",
                    settings,
                    models = new Dictionary<string, object> { ["local-model"] = entry },
                },
            },
        };
        return JsonSerializer.Serialize(json, new JsonSerializerOptions { WriteIndented = true });
    }

    public static string[] ModelArgs(Model model, string data, int port, int? context = null)
    {
        if (context is int tokens) WorkspacePlan.CheckContext(tokens);
        if (model.Id == "ista-iq3") return WorkspaceRuntime.CustomStrata(data, WorkspacePlan.InklingIq3.Asset.File,
            model.Id, port, context ?? WorkspacePlan.DefaultContext, "Audion-" + model.Id);
        return [
            "launch", "--family", model.Family, "--model", model.Id, "--context", context?.ToString() ?? model.Context,
            "--parallel", "1", "--vision", "off", "--access", "local", "--port", port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "--data-dir", data, "--save-preset", "Audion-" + model.Id, "--output", "json",
        ];
    }

    public static async Task<JsonElement> StrataAsync(IReadOnlyList<string> args, CancellationToken cancel, int timeoutMs = 0, bool pleSsd = false)
    {
        var folder = StrataTerminal ?? throw new InvalidOperationException(Lang.T("Сначала разверни Strata Terminal на странице «Движки»."));
        var python = Path.Combine(folder, "python", "python.exe");
        var command = new[] { "-E", "-s", "-B", "-X", "utf8", Path.Combine(folder, "strata.py") }.Concat(args).ToArray();
        // Do not change the process environment or subsequent launches.
        var result = await Exec.RunAsync(python, command, cancel: cancel, workDir: folder, timeoutMs: timeoutMs,
            environment: pleSsd ? new Dictionary<string,string>{{"STRATA_PLE_AUTO_RAM","0"},{"PYTHONDONTWRITEBYTECODE","1"}}
                : new Dictionary<string,string>{{"PYTHONDONTWRITEBYTECODE","1"}});
        if (result.TimedOut) throw new TimeoutException(Lang.T("Strata не ответил вовремя."));
        // The vendor response can contain API keys. Use only specific fields and keep the raw response out of logs.
        // Terminal 0.1.79 can complete a preset stop with exit code 0 and no JSON.
        if (result.Ok && args is ["launch", "--stop", "--preset", _, "--output", "json"] &&
            !result.Out.Split('\n').Any(line => line.TrimStart().StartsWith('{')))
            return JsonSerializer.SerializeToElement(new { ok = true });
        var jsonLine = result.Out.Split('\n').LastOrDefault(line => line.TrimStart().StartsWith('{'));
        if (jsonLine != null)
        {
            using var json = JsonDocument.Parse(jsonLine);
            var value = json.RootElement;
            if (result.Ok && (!value.TryGetProperty("ok", out var ok) || ok.ValueKind == JsonValueKind.True)) return value.Clone();
        }
        throw new InvalidOperationException(Lang.F("Strata не выполнил команду · код {0}", result.Code));
    }
}
