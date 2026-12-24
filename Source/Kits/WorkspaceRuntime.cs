using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using AudionSystemManager.Core;
using static AudionSystemManager.Kits.WorkspacePlan;

namespace AudionSystemManager.Kits;

internal static class WorkspaceRuntime
{
    public static async Task<Device[]> Devices(CancellationToken ct)
    {
        var smi = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
        if (!File.Exists(smi)) return [];
        var result = await Exec.RunAsync(smi, ["--query-gpu=index,uuid,name,memory.total,memory.free,compute_cap,driver_version",
            "--format=csv,noheader,nounits"], cancel: ct, timeoutMs: 10000);
        if (!result.Ok)
            result = await Exec.RunAsync(smi, ["--query-gpu=index,uuid,name,memory.total,memory.free",
                "--format=csv,noheader,nounits"], cancel: ct, timeoutMs: 10000);
        return result.Ok ? ParseDevices(result.Out) : [];
    }

    public static Device[] ParseDevices(string csv)
    {
        var devices = new List<Device>();
        foreach (var row in csv.Split('\n'))
            if (row.Split(',', StringSplitOptions.TrimEntries) is [var index, var id, var name, var total, var free, .. var details]
                && int.TryParse(index, out var number) && number >= 0
                && id.StartsWith("GPU-", StringComparison.Ordinal) && Guid.TryParseExact(id[4..], "D", out _)
                && int.TryParse(total, out int mb) && int.TryParse(free, out int available))
                devices.Add(new(id, name, mb, available, number, details.Length == 2 && BasaltKit.Compatible(details[0], details[1])));
        return devices.ToArray();
    }

    public static void Validate(Artifact a)
    {
        if (!Regex.IsMatch(a.Repository, @"\A[\w-]+/[\w-][\w.-]*\z") ||
            !Regex.IsMatch(a.Revision, @"\A[a-f0-9]{40}\z") || !Regex.IsMatch(a.Asset.Sha256, @"\A[a-f0-9]{64}\z") ||
            !Regex.IsMatch(a.Asset.File, @"\A((ngram/)?[\w-][\w.-]*\.gguf|Basalt/[\w-][\w.-]*\.basalt|dflash2\.safetensors|Inkling-2-Mini-SQ-10\.strata)\z") || a.Asset.Bytes < 1)
            throw new InvalidDataException("Invalid GGUF catalog");
    }

    static string Folder(Plan plan)
    {
        if (plan.Profile.Local is not { Folder.Length: > 0 } l) throw new InvalidDataException("Select a model folder");
        return LocalAiStorage.ModelDirectory(l.Folder);
    }

    public static async Task<long> Missing(Plan plan, CancellationToken ct)
    {
        if (plan.Profile.Local == null) return 0;
        if (plan.Files.Length == 0) throw new InvalidOperationException("Inspect the native engine package");
        var root = Folder(plan);
        async Task<long> Check(Artifact a)
        {
            var path = Path.Combine(root, a.Asset.File);
            LocalAiStorage.DataDrive(path);
            if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Model symlinks are not allowed");
            if (!File.Exists(path)) return a.Asset.Bytes;
            if (new FileInfo(path).Length != a.Asset.Bytes ||
                !a.Asset.Sha256.Equals(await Net.Sha256Async(path, ct), StringComparison.OrdinalIgnoreCase))
                throw new IOException("Existing file differs. Choose another folder: " + a.Asset.File);
            return 0;
        }
        // Independent files on the data drive. Never split a single SHA-256 digest.
        if (plan.Preset?.Id=="qwen-q8" && plan.Files.Length==2)
            return (await Task.WhenAll(plan.Files.Select(Check))).Sum();
        long bytes=0;
        foreach (var a in plan.Files) bytes+=await Check(a);
        return bytes;
    }

    public static async Task Prepare(Plan plan, Progress progress, CancellationToken ct)
    {
        if (plan.Files.Length == 0) throw new InvalidOperationException("No direct model package");
        var root = Folder(plan);
        var needed = await Missing(plan, ct);
        var remaining = needed - plan.Files.Where(a => !File.Exists(Path.Combine(root, a.Asset.File)))
            .Sum(a => WorkspaceDownload.Existing(Path.Combine(root, a.Asset.File), a.Asset));
        if (new DriveInfo(Path.GetPathRoot(root)!).AvailableFreeSpace < remaining + 1024L * 1024 * 1024 && needed > 0)
            throw new IOException("Insufficient storage");
        long done = 0;
        foreach (var a in plan.Files)
        {
            var file = Path.Combine(root, a.Asset.File);
            if (File.Exists(file)) continue;
            var url = ModelLibrary.Pinned(a).Url;
            await WorkspaceDownload.Fetch(Net.Client, url, file, a.Asset,
                n => progress("download", done + n, needed), ct);
            ComponentCare.RecordModel(file,ModelLibrary.Pinned(a));
            done += a.Asset.Bytes;
        }
    }

    public static string[] LlamaArgs(Plan plan)
    {
        if (plan.Preset?.Engine != "llama.cpp" || plan.Profile.Local is not { } l)
            throw new InvalidOperationException("This preset requires its own engine");
        CheckContext(l.Context);
        var args = new List<string> { "--model", Path.Combine(l.Folder, plan.Files[0].Asset.File), "--alias", plan.Alias!,
            "--host", "127.0.0.1", "--port", l.Port.ToString(), "--ctx-size", l.Context.ToString(), "--parallel", "1" };
        if (plan.Files.Length == 2) args.AddRange(["--lora", Path.Combine(l.Folder, plan.Files[1].Asset.File)]);
        args.AddRange(["--no-webui", "--no-ui-mcp-proxy"]);
        if (l.Device == "cpu") args.AddRange(["--device", "none", "--gpu-layers", "0"]);
        else args.AddRange(["--device", "CUDA0", "--fit", "on"]);
        return args.ToArray();
    }

    public static async Task<int> GpuIndex(Plan plan, CancellationToken ct)
    {
        var cards = await Devices(ct);
        var index = Array.FindIndex(cards, d => d.Id == plan.Profile.Local?.Device);
        if (index < 0) throw new InvalidOperationException("Selected GPU unavailable");
        return cards[index].Index;
    }

    internal static string QwenDraftPath(string folder) =>
        Path.Combine(folder,"Strata","dflash2","qwen4-35b-a3b-dflash2.q4_0-selq4.pack");

    public static string[] StrataArgs(Plan p, int gpu, bool vision = false, bool dflash = false)
    {
        if (p.Profile.Local is not { } l || !IsStrataFile(l.Preset) ||
            gpu < 0 || p.Files.Length != (l.Preset is "strata-iq3-dflash" or "qwen-q8" ? 2 : 1))
            throw new InvalidOperationException("Select a Strata file profile");
        if (Glimmer.IsStrata(l.Preset)) throw new InvalidOperationException("Glimmer requires an explicit offline serve profile");
        if (l.Preset == "qwen-q8")
        {
            if (p.Files[0].Asset.File != LocalServer.QwenMain || p.Files[1].Asset.File != LocalServer.QwenNgram)
                throw new InvalidDataException("Qwen4 · IQ3_XXS + n-gram Q8_0");
            CheckContext(l.Context);
            return ["launch","--model-path",Path.Combine(l.Folder,LocalServer.QwenMain),
                "--family","qwen4-35b-a3b","--model","GSQ-RCO-IQ3_XXS","--gpu",gpu.ToString(),
                "--access","local","--port",l.Port.ToString(),"--parallel","1","--vision",vision ? "on" : "off",
                "--drafting",dflash ? "dflash2" : "off","--context",l.Context.ToString(),"--data-dir",Path.Combine(l.Folder,"Strata"),
                "--save-preset",StrataPreset(p,vision),"--output","json"];
        }
        if (vision || dflash) throw new InvalidDataException("Strata · unsupported options");
        var label = p.Alias!["inkling-2-mini-custom-".Length..];
        return CustomStrata(l.Folder, p.Files[0].Asset.File, label, l.Port, l.Context, StrataPreset(p), gpu,
            l.Preset == "strata-iq3-dflash");
    }

    internal static string[] CustomStrata(string folder, string file, string label, int port, int context,
        string preset, int? gpu = null, bool draft = false)
    {
        CheckContext(context);
        return ["launch", "--model-path", Path.Combine(folder, file), "--custom-label", label,
            .. (gpu is int index ? new[] { "--gpu", index.ToString() } : Array.Empty<string>()),
            "--access", "local", "--port", port.ToString(), "--parallel", "1", "--vision", "off",
            "--drafting", draft ? "dflash2" : "off", "--context", context.ToString(),
            "--data-dir", Path.Combine(folder, "Strata"), "--save-preset", preset, "--output", "json"];
    }

    public static string StrataPreset(Plan p, bool vision = false)
    {
        if (!IsStrataFile(p.Preset?.Id)) throw new InvalidOperationException("Select a Strata file profile");
        // Stable across changes in account documentation and IDE selection.
        var local = JsonSerializer.SerializeToUtf8Bytes(p.Profile.Local, Json);
        return "Audion-" + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(local))[..16] + (vision ? "-vision" : "");
    }

    // Terminal 0.1.79 can report the generic picture reader even for an own GGUF
    // with the exact pinned projector. Only after full SHA-256 validation, and
    // only this single known part. LocalServer also requires /props vision=true.
    internal static bool LocalStrataPlan(JsonElement download, bool verifiedQwenProjector)
    {
        if (!download.GetProperty("own_files").GetBoolean()) return false;
        var gb=download.GetProperty("gb").GetDouble();
        if (gb==0) return true;
        if (!verifiedQwenProjector || gb!=0.9 || !download.TryGetProperty("parts",out var parts) ||
            parts.ValueKind!=JsonValueKind.Array || parts.GetArrayLength()!=1) return false;
        var part=parts[0];
        return part.TryGetProperty("kind",out var kind) && kind.GetString()=="mmproj" &&
            part.TryGetProperty("gb",out var size) && size.TryGetDouble(out var amount) && amount==gb;
    }

    public static async Task StartStrata(Plan p, Func<Task<bool>> acceptEngine, Action<string> started, CancellationToken ct,
        bool finishLaunchOnCancel = false, bool vision = false, Action<LocalServer.Phase>? phase=null, bool dflash=false, bool pleSsd=false)
    {
        var preset = StrataPreset(p,vision);
        var gpu = await GpuIndex(p, ct);
        var args = StrataArgs(p, gpu,vision,dflash);
        if (pleSsd && p.Preset?.Id!="qwen-q8") throw new InvalidDataException("PLE · Qwen4");
        if (p.Preset?.Id=="qwen-q8") Log.Info("Qwen4 · PLE requested · "+(pleSsd ? "SSD" : "Auto"));
        var elapsed=Stopwatch.StartNew();
        phase?.Invoke(LocalServer.Phase.Verify);
        Log.Step("Strata · SHA-256 · " + string.Join(" + ",p.Files.Select(f=>f.Asset.File)));
        if (vision)
        {
            var projector=ModelLibrary.Known().Single(x=>x.Asset.File==LocalServer.QwenProjector);
            var path=ModelLibrary.Destination(Folder(p),projector,false);
            if (!File.Exists(path) || await ModelLibrary.Remaining(path,projector.Asset,ct)!=0)
                throw new IOException("Vision · " + projector.Remote);
        }
        if (dflash)
        {
            var draft = QwenDraftPath(Folder(p));
            await using var file = File.OpenRead(draft);
            if (file.Length!=222655488 || Convert.ToHexStringLower(await System.Security.Cryptography.SHA256.HashDataAsync(file,ct))!=
                "5998c27230a728413d0011a3f9522ea9f856b1ccd8d7f078c4a3335b62ff008b")
                throw new InvalidDataException("DFlash 2 · SHA-256 · "+draft);
            Log.Info("Qwen4 · DFlash 2 · selq4");
        }
        if (await Missing(p, ct) != 0) throw new IOException("Download the selected weights first");
        Log.Info($"Strata · SHA-256 · {elapsed.Elapsed.TotalSeconds:F1} s");
        elapsed.Restart();
        phase?.Invoke(LocalServer.Phase.Plan);
        Log.Step("Strata · --plan");
        var check = await LocalAiKit.StrataAsync([.. args, "--plan"], ct, 60000,pleSsd);
        Log.Info($"Strata · --plan · {elapsed.Elapsed.TotalSeconds:F1} s");
        var download = check.GetProperty("plan").GetProperty("download");
        if (!LocalStrataPlan(download, vision && p.Preset?.Id=="qwen-q8"))
            throw new InvalidOperationException("Strata: unexpected model download. Check the model path.");
        if (download.GetProperty("gb").GetDouble()>0)
            Log.Info("Strata · mmproj-BF16.gguf · local SHA-256 OK · checking Vision after launch");
        if (!download.GetProperty("engine_usable").GetBoolean() && !await acceptEngine())
            throw new InvalidOperationException("Strata: engine required. Confirm its installation in the wizard.");
        if (gpu != await GpuIndex(p, ct)) throw new InvalidOperationException("GPU changed");
        using (var port = new TcpListener(IPAddress.Loopback, p.Profile.Local!.Port) { ExclusiveAddressUse = true }) port.Start();
        // The CLI hands off to a detached server. Record ownership before observing a pending panel cancellation.
        ct.ThrowIfCancellationRequested();
        elapsed.Restart();
        phase?.Invoke(LocalServer.Phase.Load);
        Log.Step($"Strata · {p.Alias} · {p.Profile.Local.Context} · CUDA {gpu}");
        await LocalAiKit.StrataAsync([.. args, "--yes", "--no-tui"], finishLaunchOnCancel ? CancellationToken.None : ct,
            finishLaunchOnCancel ? 600000 : 0,pleSsd);
        started(preset);
        Log.Info($"Strata · launch · {elapsed.Elapsed.TotalSeconds:F1} s");
        ct.ThrowIfCancellationRequested();
        await Probe(p, ct);
    }

    public static Task<JsonElement> StopStrata(string preset, CancellationToken ct) =>
        LocalAiKit.StrataAsync(["launch", "--stop", "--preset", preset, "--output", "json"], ct, 30000);

    public static string? LlamaServer()
    {
        const string exe = "llama-server.exe";
        return Exec.Which(exe, Environment.GetEnvironmentVariable("PATH")) ?? Exec.Which(exe)
            ?? Exec.Which(exe, Paths.PortableDefault("llama.cpp"));
    }

    public static async Task<Process> Start(Plan plan, CancellationToken ct)
    {
        var args = LlamaArgs(plan);
        var local = plan.Profile.Local!;
        var server = LlamaServer() ?? throw new FileNotFoundException(@"llama-server.exe · PATH / Portable\llama.cpp");
        if (await Missing(plan, ct) > 0) throw new FileNotFoundException("Download the selected weights first");
        if (local.Device != "cpu" && !(await Devices(ct)).Any(d => d.Id == local.Device))
            throw new InvalidOperationException("Selected GPU unavailable");
        using (var port = new TcpListener(IPAddress.Loopback, local.Port) { ExclusiveAddressUse = true }) port.Start();
        return LaunchLlama(server, local.Device, args, ct);
    }

    internal static Process LaunchLlama(string server, string device, string[] args, CancellationToken ct)
    {
        var info = new ProcessStartInfo(server) { UseShellExecute = false, CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(server)! };
        foreach (var key in info.Environment.Keys.Where(k => k.StartsWith("LLAMA_", StringComparison.OrdinalIgnoreCase)).ToArray())
            info.Environment.Remove(key);
        info.Environment["CUDA_VISIBLE_DEVICES"] = device == "cpu" ? "-1" : device;
        foreach (var arg in args) info.ArgumentList.Add(arg);
        ct.ThrowIfCancellationRequested();
        return Process.Start(info) ?? throw new IOException("llama-server failed");
    }

    public static async Task<string> Probe(Plan plan, CancellationToken ct)
    {
        if (plan.Endpoint == null || plan.Alias == null) throw new InvalidOperationException("No local model");
        var url = plan.Endpoint[..plan.Endpoint.IndexOf("/v1/", StringComparison.Ordinal)] + "/v1/models";
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
            { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 1024 * 1024 };
        using var json = JsonDocument.Parse(await http.GetByteArrayAsync(url, ct));
        var ids = json.RootElement.GetProperty("data").EnumerateArray().Select(x => x.GetProperty("id").GetString()).ToArray();
        if (!ids.Contains(plan.Alias)) throw new InvalidDataException("Expected " + plan.Alias + " · API: " +
            string.Join(", ", ids.Take(5).Select(id => new string((id ?? "").Where(c => !char.IsControl(c)).Take(80).ToArray()))));
        return plan.Alias;
    }

    public static string Client(Plan plan)
    {
        var l = plan.Profile.Local ?? throw new InvalidOperationException("No local model");
        CheckContext(l.Context);
        var api = plan.Endpoint![..plan.Endpoint!.IndexOf("/v1/", StringComparison.Ordinal)] + "/v1";
        if (l.Harness == "opencode") return LocalAiKit.OpenCodeConfig(new Uri(api), plan.Alias!, false, context: l.Context);
        if (l.Harness != "codex") return $"{l.Harness}\n{plan.Endpoint}\n{plan.Alias}\n{l.Context}";
        var effort = plan.Effort == null ? "" : $"model_reasoning_effort = \"{plan.Effort}\"";
        return $"""
            model_provider = "audion_local"
            model = "{plan.Alias}"
            model_context_window = {l.Context}
            {effort}
            web_search = "disabled"
            sandbox_mode = "read-only"
            [model_providers.audion_local]
            name = "Audion Local"
            base_url = "{api}"
            wire_api = "responses"
            requires_openai_auth = false
            """;
    }
}
