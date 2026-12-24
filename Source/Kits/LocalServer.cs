using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.NetworkInformation;
using System.Text.Json;
using AudionSystemManager.Core;
using static AudionSystemManager.Kits.WorkspacePlan;

namespace AudionSystemManager.Kits;

// A panel session owns exactly one engine. Never adopt a listener found on the chosen port.
internal sealed class LocalServer : IAsyncDisposable
{
    internal sealed record Model(string Engine, string Title, string Id, string File, string? Preset = null,
        string? Extra = null, bool Vision = false)
    {
        public bool SupportsVision => Engine != "Strata" || Id == QwenId || Glimmer.IsStrata(Id);
        public override string ToString() => Title;
        public bool Available(string root) => root.Length > 0 && Path.IsPathFullyQualified(root)
            && !root.StartsWith(@"\\") && System.IO.File.Exists(Path.Combine(root, File))
            && (Extra == null || System.IO.File.Exists(Path.Combine(root, Extra)));
    }

    internal const string QwenId = "qwen4-35b-a3b-gsq-rco-iq3_xxs";
    internal const string QwenProjector = "mmproj-BF16.gguf";
    internal const string QwenMain = "Qwen4-35B-A3B-GSQ-RCO-IQ3_XXS-00001-of-00002.gguf";
    internal const string QwenNgram = "ngram/Qwen4-35B-A3B-ngram-Q8_0.gguf";
    internal const string InkProjector = "llama.cpp/mmproj-Inkling-2-Mini-BF16.gguf";
    const string Ink = "Inkling-2-Mini-GSQ-RCO-IQ3_S.gguf";
    const string Gemma = "llama.cpp/gemma-4-26B-A4B-it-qat-UD-Q4_K_XL.gguf";
    public static readonly Model[] Catalog = [
        .. Glimmer.Models,
        new("Basalt", "Inkling 2 Mini · NVFP4-MX8", "inkling-basalt", "Basalt/Inkling-2-Mini-NVFP4-MX8.basalt"),
        new("Basalt", "Qwen4 35B A3B · NVFP4", "qwen4-basalt", "Basalt/Qwen4-35B-A3B-NVFP4.basalt"),
        new("Basalt", "Gemma 4 26B A4B · NVFP4", "gemma-basalt", "Basalt/Gemma-4-26B-A4B-it-NVFP4-F8.basalt"),
        new("llama.cpp", "Gemma 4 26B A4B · Q4_K_XL", "gemma-local", Gemma),
        new("llama.cpp", "Gemma 4 26B A4B · Vision", "gemma-vision", Gemma, Extra:"llama.cpp/mmproj-F16.gguf", Vision:true),
        new("llama.cpp", "Inkling 2 Mini · IQ3_S", "inkling-local", Ink),
        new("llama.cpp", "Inkling 2 Mini · IQ3_S + Codex LoRA", "inkling-lora", Ink, Extra:"Inkling-2-Mini-codex-adapted-lora-F16.gguf"),
        new("Strata", "Qwen4 35B A3B · IQ3_XXS + n-gram Q8", QwenId, QwenMain, "qwen-q8", Extra:QwenNgram),
        new("Strata", "Inkling 2 Mini · IQ3_S", "inkling-2-mini-custom-ista-iq3", Ink, "strata-iq3"),
        new("Strata", "Inkling 2 Mini · SQ-10", "inkling-2-mini-custom-sq10", "Inkling-2-Mini-SQ-10.strata", "strata-sq10"),
    ];

    public sealed record Launch(Model Model, string Folder, Device Device, int Context, int Port, bool Vision = false)
    {
        public ChatGeneration? ChatOptions { get; init; }
        public bool DFlash { get; init; }
        public string ProjectorKind { get; init; } = "q8";
        public string GlimmerVision { get; init; } = "cpu";
        public string? Draft => DFlash && Glimmer.IsStrata(Model.Id) ? Glimmer.Part("draft") : null;
        public bool PleSsd { get; init; }
        public bool WithImages => Vision || Model.Vision;
        public string? Projector => !WithImages ? null : Model.Id switch
        {
            QwenId => QwenProjector,
            _ when Glimmer.IsStrata(Model.Id) => Glimmer.Part(ProjectorKind),
            "gemma-local" or "gemma-vision" => "llama.cpp/mmproj-F16.gguf",
            "inkling-local" or "inkling-lora" => InkProjector,
            _ => null
        };
        public string Root => $"http://127.0.0.1:{Port}/";
        public string Api => Root + "v1";
        public void Validate()
        {
            CheckContext(Context);
            if (Port is < 1024 or > 65535) throw new InvalidDataException("Port 1024–65535");
            if (PleSsd && Model.Id!=QwenId) throw new InvalidDataException("PLE · Qwen4");
            if (DFlash && Model.Id!=QwenId && !Glimmer.Is(Model.Id)) throw new InvalidDataException("DFlash 2 · Qwen4 / Glimmer");
            if (ProjectorKind is not ("q8" or "bf16")) throw new InvalidDataException("Vision · Q8 / BF16");
            if (GlimmerVision is not ("cpu" or "gpu")) throw new InvalidDataException("Vision · CPU/GPU");
            if (!Catalog.Contains(Model)) throw new InvalidDataException("Unknown model");
            if (ChatOptions != null && !ChatGeneration.For(this).Accepts(ChatOptions))
                throw new InvalidDataException("Invalid Web chat settings");
            if (WithImages && Model.Engine != "Basalt" && Projector == null)
                throw new InvalidDataException("Vision · " + Model.Engine);
            if (Device.Id == "cpu" && Model.Engine != "llama.cpp") throw new InvalidDataException("CPU · llama.cpp");
            if (Model.Engine == "Basalt" && !Device.BasaltCompatible) throw new InvalidDataException("Basalt · NVIDIA SM 12.0");
            if (Device.Id != "cpu" && (!Device.Id.StartsWith("GPU-", StringComparison.Ordinal) ||
                !Guid.TryParseExact(Device.Id[4..],"D",out _))) throw new InvalidDataException("Invalid GPU");
        }

        public string[] LlamaArgs()
        {
            Validate();
            if (Model.Engine != "llama.cpp") throw new InvalidOperationException("llama.cpp");
            var args = new List<string> { "--model", Path.Combine(Folder, Model.File), "--alias", Model.Id,
                "--host", "127.0.0.1", "--port", Port.ToString(), "--ctx-size", Context.ToString(),
                "--parallel", "1", "--offline", "--webui", "--no-ui-mcp-proxy", "--jinja" };
            if (Device.Id == "cpu") args.AddRange(["--device", "none", "--gpu-layers", "0"]);
            else args.AddRange(["--fit","on","--fit-target","1500","--flash-attn","on","--cache-type-k","q8_0","--cache-type-v","q8_0"]);
            if (Projector is { } projector)
            {
                args.AddRange(["--mmproj",Path.Combine(Folder,projector)]);
                if (Model.Id.StartsWith("gemma-",StringComparison.Ordinal))
                    args.AddRange(["--image-max-tokens","1120","-ub","1152","-b","2048","--reasoning","off"]);
                else args.AddRange(["-ub","2048","-b","2048"]);
            }
            if (!Model.Vision && Model.Extra != null) args.AddRange(["--lora", Path.Combine(Folder,Model.Extra)]);
            return args.ToArray();
        }
    }

    internal enum Phase { Starting, Verify, Plan, Load, Api }
    internal Phase Stage { get; private set; }
    public Launch Config { get; }
    public string Web => chat?.Url ?? Config.Root;
    public bool Alive => (strata != null && IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners()
        .Any(ep => ep.Address.Equals(IPAddress.Loopback) && ep.Port == Config.Port)) || (process != null &&
        (Config.Model.Engine != "Basalt" || ReferenceEquals(BasaltKit.Current, process)) && !process.HasExited);
    Process? process;
    string? strata;
    Mutex? reservation;
    LocalChat? chat;

    public LocalServer(Launch config) => Config = config;
    public static string? LlamaExe => File.Exists(Paths.PortableDefault(@"llama.cpp\llama-server.exe"))
        ? Paths.PortableDefault(@"llama.cpp\llama-server.exe") : WorkspaceRuntime.LlamaServer();

    public static void CheckPort(int port)
    {
        using var listener = new TcpListener(IPAddress.Loopback, port) { ExclusiveAddressUse = true };
        try { listener.Start(); }
        catch (SocketException) { throw new IOException(Lang.F("Порт {0} уже занят.", port)); }
    }

    public async Task StartAsync(CancellationToken ct, Func<Task<bool>>? acceptStrataEngine = null, bool enableChat = false)
    {
        var c = Config;
        c.Validate();
        if (reservation != null || Alive) throw new InvalidOperationException("Server already running");
        var root = LocalAiStorage.ModelDirectory(c.Folder);
        foreach (var part in new[] { c.Model.File, c.Model.Extra, c.Projector, c.Draft }.OfType<string>().Distinct())
        {
            var file = new FileInfo(Path.Combine(root, part));
            LocalAiStorage.DataDrive(file.FullName);
            if (!file.Exists || file.Length == 0 || file.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new IOException(file.FullName);
        }
        CheckPort(c.Port);
        if (BasaltKit.Running || BasaltServerKit.Running)
            throw new InvalidOperationException(Lang.T("Сначала останови Basalt."));
        if (c.Device.Id != "cpu" && !(await WorkspaceRuntime.Devices(ct)).Any(d => d.Id == c.Device.Id && d.Index == c.Device.Index))
            throw new InvalidOperationException(Lang.T("Устройство недоступно"));
        reservation = new Mutex(false, @"Local\AudionCodexLocal-" + c.Device.Id, out var created);
        try
        {
            if (!created) throw new InvalidOperationException(Lang.T("Устройство занято локальным помощником."));
            ct.ThrowIfCancellationRequested();
            switch (c.Model.Engine)
            {
                case "Basalt":
                    if (Glimmer.Is(c.Model.Id)) await Glimmer.Verify(root,c.Model.Id,ct);
                    var gemma = c.Model.Id == "gemma-basalt";
                    var model = new BasaltKit.Model(c.Model.Title, "", Path.GetFileName(c.Model.File), c.Context);
                    await BasaltKit.StartAsync(model, root, c.Port, null, null, ct, c.Device.Index, c.Model.Id, gemma, c.WithImages,
                        Glimmer.Is(c.Model.Id) ? c.DFlash : null);
                    process = BasaltKit.Current;
                    break;
                case "llama.cpp":
                    var exe = LlamaExe ?? throw new FileNotFoundException("llama-server.exe");
                    process = WorkspaceRuntime.LaunchLlama(exe, c.Device.Id, c.LlamaArgs(), ct);
                    break;
                case "Strata" when Glimmer.IsStrata(c.Model.Id):
                    Stage=Phase.Verify;
                    process=await Glimmer.Start(c,acceptStrataEngine,ct);
                    break;
                case "Strata":
                    var plan = Build(new("vscode", [], "local", new(c.Device.Id,c.Model.Preset!,"opencode",root,c.Context,c.Port)));
                    if (plan.Alias != c.Model.Id) throw new InvalidDataException("Strata model ID");
                    await WorkspaceRuntime.StartStrata(plan, acceptStrataEngine ?? (() => Task.FromResult(false)), name => strata = name, ct,
                        finishLaunchOnCancel:true, vision:c.WithImages, phase:value=>Stage=value, dflash:c.DFlash,pleSsd:c.PleSsd);
                    break;
            }
            Stage=Phase.Api;
            await WaitReady(ct);
            if (enableChat) chat = await LocalChat.StartAsync(c, () => Alive, ct);
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    internal static bool HasVision(JsonElement props) =>
        props.TryGetProperty("modalities",out var m) && m.ValueKind==JsonValueKind.Object &&
        m.TryGetProperty("vision",out var v) && v.ValueKind==JsonValueKind.True;

    async Task WaitReady(CancellationToken ct)
    {
        using var health = new HttpClient(new HttpClientHandler { UseProxy=false, AllowAutoRedirect=false })
            { Timeout=TimeSpan.FromSeconds(5), MaxResponseContentBufferSize=1024*1024 };
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromMinutes(5))
        {
            ct.ThrowIfCancellationRequested();
            if (!Alive) throw new IOException(Lang.T("Движок завершился до запуска API. Проверь модель и объём памяти."));
            try
            {
                var ids = await LocalAiKit.ModelsAsync(new Uri(Config.Api), ct);
                if (ids.Contains(Config.Model.Id))
                {
                    if (Config.Model.Engine == "Strata")
                    {
                        if (Config.WithImages || Glimmer.IsStrata(Config.Model.Id))
                        {
                            using var props = JsonDocument.Parse(await health.GetByteArrayAsync(Config.Root+"props",ct));
                            if (HasVision(props.RootElement)!=Config.WithImages)
                                throw new InvalidDataException("Strata · Vision unavailable · /props · modalities.vision");
                        }
                        return;
                    }
                    // Basalt advertises the alias while it is still allocating experts.
                    using var status = JsonDocument.Parse(await health.GetByteArrayAsync(Config.Root+"health",ct));
                    var state = status.RootElement;
                    if (state.TryGetProperty("status",out var code) && code.GetString()=="ok" &&
                        (!state.TryGetProperty("loaded",out var loaded) || loaded.ValueKind==JsonValueKind.True)) return;
                }
                else if (ids.Length > 0) throw new InvalidDataException("Unexpected API model ID");
            }
            catch (HttpRequestException) { }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
            await Task.Delay(600,ct);
        }
        throw new TimeoutException("Local API · 5 min");
    }

    public async ValueTask DisposeAsync()
    {
        if (chat != null)
        {
            try { await chat.DisposeAsync(); }
            catch (Exception ex) { Log.Warn(ex.Message); }
            chat = null;
        }
        if (strata != null)
        {
            await WorkspaceRuntime.StopStrata(strata, CancellationToken.None);
            strata = null;
        }
        if (process != null)
        {
            if (Config.Model.Engine == "Basalt")
            {
                if (ReferenceEquals(process, BasaltKit.Current)) BasaltKit.Stop();
            }
            else
            {
                if (!process.HasExited) { process.Kill(true); await process.WaitForExitAsync(); }
                process.Dispose();
            }
            process = null;
        }
        reservation?.Dispose();
        reservation = null;
    }
}
