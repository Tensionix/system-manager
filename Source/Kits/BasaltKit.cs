using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.NetworkInformation;
using System.Text.Json;
using System.Text.RegularExpressions;
using AudionSystemManager.Core;

namespace AudionSystemManager.Kits;

public static class BasaltKit
{
    const string NvidiaRedist = "https://developer.download.nvidia.com/compute/cuda/redist/";
    public const string Docs = "https://github.com/jesdga95/basalt/blob/main/docs/running.md";
    public const int Port = 8081;
    public static readonly Uri Api = new($"http://127.0.0.1:{Port}/v1");
    internal static readonly IdeKit.Product Product = new("basalt", "Basalt", "https://github.com/jesdga95/basalt/releases/latest",
        "jesdga95/basalt", "", "basalt-v{version}-windows-x64.zip", "bin/basalt.exe");
    static string Folder => IdeKit.PortableFolder(Product);
    internal static string Engine => Path.Combine(Folder, Product.Exe);
    const string CudaFolder = "cuda-13.0.2";
    static string Cuda => Path.Combine(Folder, CudaFolder);
    static string Venv => Path.Combine(Folder, ".venv", "Scripts", "python.exe");
    static Process? _process;
    internal static Process? Current => _process;
    public static bool Running => _process is { HasExited: false };
    static bool CudaReady => new[] { "cudart64_13.dll", "cublas64_13.dll", "cublasLt64_13.dll" }
        .All(name => File.Exists(Path.Combine(Cuda, name)));
    public static bool Ready => File.Exists(Engine) && File.Exists(Venv) && CudaReady;

    public sealed record Model(string Name, string Repo, string File, int Context, bool ExpertTiers = false)
    {
        public string Site => $"https://huggingface.co/{Repo}/blob/main/{File}";
        public override string ToString() => Name;
    }

    public sealed record Weights(string Url, string Sha256, long Size);

    public static readonly Model[] Models =
    [
        new("Inkling 2 Mini NVFP4-MX8 · DSpark", "jesdga/Inkling-2-Mini-Basalt", "Inkling-2-Mini-NVFP4-MX8.basalt", WorkspacePlan.DefaultContext),
        new("Qwen4-35B-A3B NVFP4 · DFlash 2", "jesdga/Qwen4-35B-A3B-Basalt", "Qwen4-35B-A3B-NVFP4.basalt", WorkspacePlan.DefaultContext),
        new("Qwen Flash-Next UD-IQ1_S", "jesdga/Qwen3.8-Flash-Next-Basalt", "Qwen3.8-FN-UD-IQ1_S.basalt", 8192, true),
        new("Qwen Flash-Next UD-IQ3_XXS", "jesdga/Qwen3.8-Flash-Next-Basalt", "Qwen3.8-FN-UD-IQ3_XXS.basalt", 32768, true),
        new("Qwen3.8-27B QUASAR NVFP4", "jesdga/Qwen3.8-27B-Basalt", "Qwen3.8-27B-QUASAR-NVFP4.basalt", 8192),
        .. Glimmer.Weights.Where(p=>p.Engine=="Basalt").Select(p=>new Model(p.Title,p.Artifact.Repository,Path.GetFileName(p.Artifact.Asset.File),32768))
    ];

    public static Task<string> DownloadAsync(Progress progress, CancellationToken cancel) => IdeKit.DownloadAsync(Product, true, progress, cancel);

    public static async Task InstallAsync(Settings settings, Progress progress, Action<bool> stoppable, CancellationToken cancel)
    {
        var python = PythonKit.ExecutableFor(settings, "3.12");
        if (python == null) throw new InvalidOperationException(Lang.T("Для сервера Basalt нужен Python 3.12 из раздела «Среда»."));
        if (Running || BasaltServerKit.Running) throw new InvalidOperationException(Lang.T("Сначала останови Basalt."));
        var (archive,version) = await IdeKit.FetchRelease(Product,true,progress,cancel);
        if (Exec.RunningFrom(Folder,"basalt").Count!=0) throw new IOException(Lang.T("Сначала останови Basalt."));
        var current = await ComponentUpdates.BinaryVersion(Engine,true,cancel);
        if(File.Exists(Engine) && current.Length==0) throw new IOException("Basalt · unknown installed version");
        Kit.RefuseOlder("Basalt", current, version);
        await Task.Run(() => Kit.Deploy(archive, Folder, Product.Exe, true, null, new[] { CudaFolder },
            progress, cancel, recycleOld:true, verify:()=>PrepareAsync(python,progress,cancel).GetAwaiter().GetResult()),cancel);
        Log.Ok(Folder);
    }

    static async Task PrepareAsync(string python, Progress progress, CancellationToken cancel)
    {
        if (!CudaReady) await InstallCudaAsync(progress, cancel);
        progress("install", 0, 0);
        await RunPythonAsync(python, new[] { "-E", "-m", "venv", Path.Combine(Folder, ".venv") }, cancel);
        var pip = new List<string> { "-I", "-m", "pip", "--isolated", "install", "--no-input", "--disable-pip-version-check",
            "--only-binary=:all:", "--index-url", "https://pypi.org/simple" };
        if (File.Exists(Path.Combine(Folder,"pyproject.toml")))
        {
            const string parse = "import tomllib,json; print(json.dumps(tomllib.load(open('pyproject.toml','rb'))['project']['dependencies']))";
            var result=await Exec.RunAsync(Venv,new[]{"-I","-c",parse},cancel:cancel,workDir:Folder);
            if(!result.Ok || JsonSerializer.Deserialize<string[]>(result.Out) is not {Length:>0} deps ||
                deps.Any(d=>!Regex.IsMatch(d,@"\A[A-Za-z0-9][A-Za-z0-9_.-]*==[0-9][A-Za-z0-9.]*\z")))
                throw new InvalidDataException("Basalt · pyproject.toml");
            pip.AddRange(deps);
        }
        else pip.AddRange(new[] { "-r", Path.Combine(Folder, "requirements.txt") });
        await RunPythonAsync(Venv,pip.ToArray(),cancel);
        await RunPythonAsync(Venv,new[]{"-I","-m","pip","check"},cancel);
        await ProbeBinaryAsync(cancel);
    }

    static async Task RunPythonAsync(string python, string[] arguments, CancellationToken cancel)
    {
        var reply = await Exec.RunAsync(python, arguments, Log.Raw, cancel, workDir: Folder);
        if (!reply.Ok) throw new InvalidOperationException(Lang.F("Подготовка Python для Basalt завершилась с кодом {0}.", reply.Code));
    }

    static async Task InstallCudaAsync(Progress progress, CancellationToken cancel)
    {
        using var manifest = JsonDocument.Parse(await Net.GetTextAsync(NvidiaRedist + "redistrib_13.0.2.json", 20, cancel));
        var archives = new List<string>();
        foreach (var component in new[] { "cuda_cudart", "libcublas" })
        {
            var windows = manifest.RootElement.GetProperty(component).GetProperty("windows-x86_64");
            var path = windows.GetProperty("relative_path").GetString() ?? "";
            var digest = windows.GetProperty("sha256").GetString() ?? "";
            if (!Regex.IsMatch(path, "^" + component + "/windows-x86_64/" + component + @"-windows-x86_64-[0-9.]+-archive\.zip$")
                || !Regex.IsMatch(digest, @"^[0-9a-fA-F]{64}$")) throw new InvalidDataException("NVIDIA CUDA manifest");
            var name = Path.GetFileName(path);
            archives.Add(await Kit.FetchAsync(NvidiaRedist + path, name, "^" + component + @"-windows-x86_64-([0-9.]+)-archive\.zip$",
                digest, progress, cancel));
        }
        Kit.Deploy("CUDA 13.0.2", stage =>
        {
            foreach (var path in archives)
            {
                using var archive = ZipFile.OpenRead(path);
                foreach (var entry in archive.Entries)
                {
                    cancel.ThrowIfCancellationRequested();
                    var segments = entry.FullName.Split('/');
                    var inBin = segments.Length == 3 && segments[1] == "bin" ||
                        segments.Length == 4 && segments[1] == "bin" && segments[2] == "x64";
                    if (!inBin || !Regex.IsMatch(entry.Name, @"^[A-Za-z0-9_.-]+\.dll$")) continue;
                    entry.ExtractToFile(Path.Combine(stage, entry.Name));
                }
                var license = archive.Entries.FirstOrDefault(e => e.FullName.Count(c => c == '/') == 1 && e.Name is "LICENSE" or "LICENSE.txt");
                license?.ExtractToFile(Path.Combine(stage, Path.GetFileNameWithoutExtension(path) + "-LICENSE.txt"));
            }
            if (!File.Exists(Path.Combine(stage, "cublas64_13.dll")) || !File.Exists(Path.Combine(stage, "cublasLt64_13.dll")))
                throw new InvalidDataException("NVIDIA cuBLAS libraries");
        }, Cuda, "cudart64_13.dll", Array.Empty<string>());
    }

    internal static string CudaPath => Cuda + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");

    public static async Task ProbeBinaryAsync(CancellationToken cancel)
    {
        var result = await Exec.RunAsync(Engine, new[] { "serve", "--help" }, cancel: cancel, workDir: Folder, timeoutMs: 20000,
            environment: new Dictionary<string, string> { ["PATH"] = CudaPath });
        if (!result.Ok) throw new InvalidOperationException(Lang.F("Basalt не запустился · код {0}", result.Code));
    }

    internal static bool Compatible(string capability, string version) =>
        capability == "12.0" && Version.TryParse(version, out var driver) && driver.Major >= 580;

    public static async Task<string> GpuAsync(CancellationToken cancel, int? device = null)
    {
        var smi = Exec.Which("nvidia-smi.exe") ?? Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
        var result = await Exec.RunAsync(smi, new[] { "--query-gpu=index,name,compute_cap,driver_version", "--format=csv,noheader" },
            cancel: cancel, timeoutMs: 10000);
        if (result.Ok)
        {
            foreach (var row in result.Out.Split('\n'))
            {
                var values = row.Split(',', StringSplitOptions.TrimEntries);
                if (values.Length == 4 && int.TryParse(values[0], out var number) && (device == null || device == number) && Compatible(values[2], values[3]))
                    return values[0] + "|" + values[1] + " · " + values[2] + " · " + values[3];
            }
        }
        throw new InvalidOperationException(Lang.T("Basalt требует NVIDIA Blackwell (compute capability 12.0) и драйвер ветки 580 или новее."));
    }

    static string WeightPath(Model model, string data) => Path.Combine(data, "Basalt", model.File);

    public static async Task<Weights> MetadataAsync(Model model, CancellationToken cancel)
    {
        var pack=Glimmer.Weights.FirstOrDefault(p=>p.Engine=="Basalt" && Path.GetFileName(p.Artifact.Asset.File)==model.File);
        if(pack!=null)
        {
            var pinned=ModelLibrary.Pinned(pack.Artifact);
            return new(pinned.Url,pinned.Asset.Sha256,pinned.Asset.Bytes);
        }
        var route = $"https://huggingface.co/api/models/{model.Repo}?blobs=true";
        using var json = JsonDocument.Parse(await Net.GetTextAsync(route, 25, cancel));
        var root = json.RootElement;
        var commit = root.GetProperty("sha").GetString() ?? "";
        var file = root.GetProperty("siblings").EnumerateArray().Single(e => e.GetProperty("rfilename").GetString() == model.File);
        var digest = file.GetProperty("lfs").GetProperty("sha256").GetString() ?? "";
        var size = file.GetProperty("size").GetInt64();
        if (size <= 0 || !Regex.IsMatch(commit, @"^[a-f0-9]{40}$") || !Regex.IsMatch(digest, @"^[a-f0-9]{64}$"))
            throw new InvalidDataException("Basalt model inventory");
        return new($"https://huggingface.co/{model.Repo}/resolve/{commit}/{Uri.EscapeDataString(model.File)}?download=true", digest, size);
    }

    public static async Task DownloadModelAsync(Model model, Weights weights, string data, Progress progress, CancellationToken cancel)
    {
        var path = WeightPath(model, data);
        var disk = LocalAiStorage.DataDrive(path);
        if (File.Exists(path) && new FileInfo(path).Length == weights.Size &&
            string.Equals(await Net.Sha256Async(path, cancel), weights.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            Log.Ok(path);
            return;
        }
        if (disk.AvailableFreeSpace < weights.Size)
            throw new IOException(Lang.F("На разделе {0} нужно {1:N1} ГБ. Свободно {2:N1} ГБ.", disk.Name, weights.Size / 1e9, disk.AvailableFreeSpace / 1e9));
        await Net.DownloadAsync(weights.Url, path, (done, total) => progress("download", done, total), cancel, weights.Sha256);
        Log.Ok(path);
    }

    public static Task StartAsync(Model model, string data, CancellationToken cancel)
    {
        if (BasaltServerKit.Running) throw new InvalidOperationException(Lang.T("Сначала останови сервер Basalt в сценариях."));
        return StartAsync(model, data, Port, null, null, cancel);
    }

    internal static async Task StartAsync(Model model, string data, int port, string? keyFile, string? key, CancellationToken cancel,
        int? device = null, string? alias = null, bool gemma = false, bool vision = false, bool? glimmerDraft = null)
    {
        WorkspacePlan.CheckContext(model.Context);
        if (Running) throw new InvalidOperationException(Lang.T("Сначала останови Basalt."));
        var path = WeightPath(model, data);
        _ = LocalAiStorage.DataDrive(path);
        if (!Ready) throw new InvalidOperationException(Lang.T("Сначала разверни Basalt и его зависимости."));
        if (!File.Exists(path)) throw new FileNotFoundException(Lang.T("Сначала скачай выбранную модель Basalt."), path);
        if (IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(listener => listener.Port == port &&
            (IPAddress.IsLoopback(listener.Address) || listener.Address.Equals(IPAddress.Any) || listener.Address.Equals(IPAddress.IPv6Any))))
            throw new InvalidOperationException(Lang.F("Порт {0} уже занят.", port));
        var gpu = (await GpuAsync(cancel, device)).Split('|', 2)[0];
        var process = new ProcessStartInfo(Engine) { WorkingDirectory = Folder, UseShellExecute = false, CreateNoWindow = true };
        process.Environment["PATH"] = Path.GetDirectoryName(Venv) + Path.PathSeparator + CudaPath;
        process.Environment["VIRTUAL_ENV"] = Path.Combine(Folder, ".venv");
        process.Environment["PYTHONUTF8"] = "1";
        foreach (var argument in new[] { "serve", "--model", path, "--host", "127.0.0.1", "--port", port.ToString(CultureInfo.InvariantCulture),
                     "--gpu", gpu, "--max-context", model.Context.ToString(CultureInfo.InvariantCulture), "--kv", gemma ? "fp8" : "int8" })
            process.ArgumentList.Add(argument);
        if (model.File.StartsWith("Muse-Glimmer-",StringComparison.OrdinalIgnoreCase)) glimmerDraft??=false;
        if (glimmerDraft is bool useDraft)
            foreach (var arg in new[] { "--max-running","1","--spec",useDraft ? "16" : "0","--vram-reserve-mib","512" })
                process.ArgumentList.Add(arg);
        if (vision)
        {
            process.ArgumentList.Add("--vision");
            process.ArgumentList.Add("dynamic");
        }
        if (model.ExpertTiers) process.ArgumentList.Add("--resident-experts");
        if (alias != null && keyFile == null)
        {
            process.ArgumentList.Add("--alias");
            process.ArgumentList.Add(alias);
        }
        if (keyFile != null)
        {
            foreach (var arg in new[] { "--alias", BasaltServerKit.ModelId, "--api-key-file", keyFile }) process.ArgumentList.Add(arg);
            var home = Path.Combine(data, "Basalt", "Runtime");
            _ = LocalAiStorage.DataDrive(home);
            Directory.CreateDirectory(home);
            process.Environment["HOME"] = home;
            process.Environment["USERPROFILE"] = home;
        }
        var api = new UriBuilder("http", "127.0.0.1", port, "/v1").Uri;
        _process?.Dispose();
        process.RedirectStandardOutput=process.RedirectStandardError=true;
        _process = Process.Start(process) ?? throw new InvalidOperationException(Lang.T("Basalt не удалось запустить."));
        try
        {
            _process.BeginOutputReadLine();
            _process.BeginErrorReadLine();
            var timeout = Stopwatch.StartNew();
            while (timeout.Elapsed < TimeSpan.FromMinutes(5))
            {
                cancel.ThrowIfCancellationRequested();
                if (_process.HasExited) throw new InvalidOperationException(Lang.F("Basalt не запустился · код {0}", _process.ExitCode));
                try
                {
                    var models = await LocalAiKit.ModelsAsync(api, cancel, key);
                    if (alias != null ? models.Contains(alias) : key == null ? models.Length > 0 : models.Contains(BasaltServerKit.ModelId)) {
                        if(glimmerDraft.HasValue && keyFile==null)
                        {
                            using var http=new HttpClient(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false})
                                {Timeout=TimeSpan.FromMinutes(3),MaxResponseContentBufferSize=1024*1024};
                            var payload=new {model=alias??models.First(),messages=new[]{new {role="user",content="OK"}},max_tokens=1,stream=false};
                            using var test=await http.PostAsync(api.AbsoluteUri.TrimEnd('/')+"/chat/completions",
                                System.Net.Http.Json.JsonContent.Create(payload),cancel);
                            if(!test.IsSuccessStatusCode)
                                throw new IOException($"Basalt · Glimmer · HTTP {(int)test.StatusCode} · VRAM / --spec / --max-context · Strata IQ2_XS");
                        }
                        Log.Ok(api.AbsoluteUri); return;
                    }
                }
                catch (HttpRequestException) { }
                catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { }
                await Task.Delay(1500, cancel);
            }
            throw new TimeoutException(Lang.T("Basalt не открыл API в течение пяти минут."));
        }
        catch
        {
            Stop();
            throw;
        }
    }

    public static void Stop()
    {
        if (_process == null) return;
        if (!_process.HasExited)
        {
            _process.Kill(entireProcessTree: true);
            _process.WaitForExit(3000);
        }
        _process.Dispose();
        _process = null;
    }
}
