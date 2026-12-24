using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Runtime.InteropServices;
using AudionSystemManager.Core;
using static AudionSystemManager.Kits.WorkspacePlan;

namespace AudionSystemManager.Kits;

// The window and the skill apply exactly the same local-only recipe.
internal static class LocalAgent
{
    [DllImport("kernel32.dll")]
    static extern bool GetPhysicallyInstalledSystemMemory(out ulong kib);
    internal static int RamGiB => GetPhysicallyInstalledSystemMemory(out var kib) ? (int)(kib/1048576) : 0;
    internal sealed record Advice(string? Model,int Context,string Reason);
    internal static bool IsRtx(Device d) => d.Name.Contains("RTX",StringComparison.OrdinalIgnoreCase);
    // A conservative starting point for the copied files. Never silently schedule a download.
    internal static Advice PortableAdvice(Device gpu,int ram,int available,Func<string,bool> present)
    {
        if (!IsRtx(gpu) || ram<16 || available<10 || gpu.Total<5800 || gpu.Free<4096)
            return new(null,DefaultContext,"low-memory");
        if (Glimmer.Suggest(gpu) is {} glimmer && present(Glimmer.Part(glimmer)))
            return new(glimmer,32768,"glimmer");
        if (ram>=60 && available>=42 && gpu.Total>=11500 && gpu.Free>=9500 &&
            present(LocalServer.QwenMain) && present(LocalServer.QwenNgram))
            return new(LocalServer.QwenId,65536,"qwen-strata");
        var ink=LocalServer.Catalog.Single(m=>m.Id=="inkling-local");
        if (present(ink.File) && ram>=24 && available>=14)
            return new(ink.Id,DefaultContext,"llama");
        return new(null,DefaultContext,"check-memory-models");
    }

    internal static bool IsKitFolder(string root) =>
        Path.IsPathFullyQualified(root) && Directory.Exists(root) &&
        string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(root)),"Models",StringComparison.OrdinalIgnoreCase) &&
        File.Exists(Path.Combine(root,"..","KIT.sha256"));

    internal static Request PortableProfile(string folder,Device device,string client)
    {
        var root=LocalAiStorage.ModelDirectory(folder);
        bool Has(string part)=>File.Exists(Path.Combine(root,part));
        var advice=PortableAdvice(device,RamGiB,LocalResources.AvailableGiB(),Has);
        if(advice.Model==null) throw new InvalidDataException("RTX 20–40 · "+advice.Reason+" · VRAM / RAM / Models");
        var vision=Glimmer.Is(advice.Model) ? (!Glimmer.IsStrata(advice.Model) || Has(Glimmer.Part("q8"))) : Has(advice.Model==LocalServer.QwenId ? LocalServer.QwenProjector : LocalServer.InkProjector);
        return new(advice.Model,device.Id,root,client,vision,advice.Context);
    }

    internal static Advice Recommend(Device d,int ram,bool vision)
    {
        if (!IsRtx(d)) return new(null,DefaultContext,"no-rtx");
        if (ram<16 || d.Total<5800 || d.Free<4096 || (ram<24 && d.Free<9500))
            return new(null,DefaultContext,"low-memory");
        if (Glimmer.Suggest(d) is {} id) return new(id,32768,"glimmer");
        // Account for display usage. These are conservative starting points, not engine limits.
        var context = d.Total>=15000 && d.Free>=13500 && ram>=64 ? 131072 :
            d.Total>=11500 && d.Free>=9800 && ram>=48 ? 65536 :
            d.Total>=9500 && d.Free>=8000 && ram>=32 ? 32768 :
            d.Free>=6000 && ram>=24 ? DefaultContext : 8192;
        if (d.BasaltCompatible && d.Total>=11500 && d.Free>=8000 && ram>=32)
            return new("inkling-basalt",context,"blackwell");
        if (!vision && d.Total>=7800 && d.Free>=6000 && ram>=32)
            return new("inkling-2-mini-custom-ista-iq3",Math.Min(context,32768),"strata");
        return new("inkling-local",Math.Min(context,32768),vision ? "vision" : "offload");
    }
    internal static Device[] Rank(Device[] cards,int ram,bool vision) => cards.Where(IsRtx)
        .OrderByDescending(d=>Recommend(d,ram,vision).Model!=null)
        .ThenByDescending(d=>Glimmer.Is(Recommend(d,ram,vision).Model))
        .ThenByDescending(d=>d.BasaltCompatible)
        .ThenByDescending(d=>d.Free).ThenByDescending(d=>d.Total).ToArray();

    internal sealed record Request(string Model, string Device, string Folder, string Client = DefaultClient,
        bool Vision = false, int Context = DefaultContext, int Port = 8081, string[]? Additional = null, bool? DFlash=null, string VisionDevice="cpu", string Projector="q8")
    {
        // Optional Web defaults. IDEs keep their own generation controls.
        [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public ChatGeneration? WebDefaults {get;init;}
    }
    internal sealed record Plan(Request Request, ModelLibrary.Entry[] Files, string[] Install, string? ClientFolder,
        long DownloadBytes, string Hash)
    {
        public object? Bb => Request.Client switch {
            "bb" => BbLocal.Actions(ClientFolder!),
            "bb-pi" => new { launcher=Path.Combine(ClientFolder!,"BB Local.cmd"), provider="pi",
                opensDesktop=false, thirdPartyFullTrust=false, bbWideDisable=Array.Empty<string>() },
            _ => null
        };
    }
    internal const string DefaultClient="native";
    internal static readonly string[] Clients = [DefaultClient,"pi","bb-pi","bb","orca","t3code","opencode","orca-opencode","web"];
    internal static bool IsBb(string? client) => client is "bb-pi" or "bb";
    internal static bool Direct(string client) => client is DefaultClient or "web";
    internal const string PiVersion = "1.10.0";
    internal const string PiCli = @"node_modules\@earendil-works\pi-coding-agent\dist\bundle\cli.js";
    internal static string? Node => Exec.Which("node.exe") ?? Exec.Which("node.exe", Environment.GetEnvironmentVariable("PATH"));
    internal static bool Pi(string client) => IsBb(client) || client is "pi" or "orca" or "t3code";
    static string PiRoot(string folder) => Path.Combine(folder,"Clients","pi-"+PiVersion);

    internal static LocalServer.Launch Select(Request r, Device[] devices)
    {
        if (!Clients.Contains(r.Client)) throw new InvalidDataException("Unknown client");
        var model=LocalServer.Catalog.SingleOrDefault(x=>x.Id==r.Model) ?? throw new InvalidDataException("Unknown model");
        if (r.Vision && model.Id=="gemma-local") model=LocalServer.Catalog.Single(x=>x.Id=="gemma-vision");
        var card=r.Device=="cpu" ? new Device("cpu","CPU") :
            devices.SingleOrDefault(d=>d.Id==r.Device) ?? throw new InvalidDataException("GPU · --workspace inventory");
        var launch=new LocalServer.Launch(model,r.Folder,card,r.Context,r.Port,r.Vision) {
            DFlash=Glimmer.Is(model.Id) && (r.DFlash ?? Glimmer.AutoDraft(model.Id,card,r.Context)),
            GlimmerVision=r.VisionDevice,ProjectorKind=r.Projector,ChatOptions=r.WebDefaults };
        launch.Validate();
        return launch;
    }

    internal static LocalServer.Launch[] Batch(Request r,Device[] devices)
    {
        var ids=new[]{r.Model}.Concat(r.Additional ?? []).ToArray();
        if (ids.Distinct().Count()!=ids.Length) throw new InvalidDataException("Duplicate model");
        var selected=ids.Select(id=>Select(r with {
            Model=id, WebDefaults=id==r.Model?r.WebDefaults:null, Vision=r.Vision && !LocalServer.Catalog.Any(m=>m.Id==id && !m.SupportsVision)
        },devices)).ToArray();
        if (selected.DistinctBy(c=>c.Model.Id).Count()!=selected.Length) throw new InvalidDataException("Duplicate profile");
        return selected;
    }

    static string? Profile(Request r,LocalServer.Launch c) => Direct(r.Client) ? null : Path.Combine(r.Folder,"Clients",
        $"{r.Client}-{c.Model.Id}-{r.Port}-{r.Context}"+(c.WithImages ? "-vision" : ""));

    internal static ModelLibrary.Entry[] Files(LocalServer.Launch c) =>
        new[]{ c.Model.File, c.Model.Extra, c.Projector, c.Draft }.OfType<string>().Distinct()
            .Select(name=>ModelLibrary.Known().Single(x=>x.Asset.File==name)).ToArray();

    static async Task<bool> NodeReady(CancellationToken ct)
    {
        if (Node is not { } node) return false;
        var check=await Exec.RunAsync(node,["--version"],cancel:ct,timeoutMs:10000);
        return check.Ok && Version.TryParse(check.Out.Trim().TrimStart('v'),out var version) && version>=new Version(22,19,0);
    }

    internal static async Task<Plan> Inspect(Request r, Settings settings, CancellationToken ct)
    {
        r=r with { Folder=LocalAiStorage.ModelDirectory(r.Folder) };
        var batch=Batch(r,await WorkspaceRuntime.Devices(ct));
        var files=batch.SelectMany(Files).DistinctBy(x=>x.Asset.File).ToArray();
        var engines=batch.Select(x=>x.Model.Engine).ToHashSet();
        var dependencies=new List<string>();
        if (engines.Contains("Basalt") && !BasaltKit.Ready)
        {
            if (PythonKit.ExecutableFor(settings,"3.12")==null) dependencies.Add("Python 3.12 portable");
            dependencies.Add("Basalt + CUDA + venv");
        }
        if (engines.Contains("Strata") && LocalAiKit.StrataTerminal==null) dependencies.Add("Strata Terminal");
        if (batch.Any(b=>Glimmer.IsStrata(b.Model.Id)) && !Glimmer.Installed()) dependencies.Add("Strata · Glimmer CUDA");
        if (engines.Contains("llama.cpp") && LocalServer.LlamaExe==null) dependencies.Add("llama.cpp (WinGet)");
        if (Pi(r.Client))
        {
            if (!await NodeReady(ct)) dependencies.Add("Node.js LTS (WinGet)");
            var script=Path.Combine(PiRoot(r.Folder),PiCli);
            LocalAiStorage.DataDrive(script);
            if (!File.Exists(script)) dependencies.Add("Pi "+PiVersion);
        }
        else if (!Direct(r.Client) && LocalAiKit.OpenCodeExe==null) dependencies.Add("OpenCode");
        var ide=IdeKit.Find(r.Client=="orca-opencode" ? "orca" : r.Client);
        if (IsBb(r.Client))
        {
            if (!BbLocal.Installed) dependencies.Add("bb");
            if (r.Client=="bb" && Exec.Which("git.exe")==null) dependencies.Add("Git (WinGet)");
        }
        else if (ide!=null && IdeKit.Installed(ide).Version.Length==0) dependencies.Add(ide.Name);
        var profile=IsBb(r.Client) ? BbLocal.Folder(batch,r.Client=="bb") : Profile(r,batch[0]);
        if (profile!=null) LocalAiStorage.DataDrive(profile);
        foreach (var item in batch) if (Profile(r,item) is { } path) LocalAiStorage.DataDrive(path);
        long bytes=0;
        foreach (var f in files)
        {
            var path=ModelLibrary.Destination(r.Folder,f,false);
            if (!File.Exists(path)) bytes+=f.Asset.Bytes-WorkspaceDownload.Existing(path,f.Asset);
            else if (new FileInfo(path).Length!=f.Asset.Bytes) throw new IOException("Size · "+path);
        }
        var plan=new Plan(r,files,dependencies.ToArray(),profile,bytes,"");
        var key=JsonSerializer.SerializeToUtf8Bytes(plan,Json);
        return plan with {Hash=Convert.ToHexStringLower(SHA256.HashData(key))};
    }

    internal static async Task Prepare(Plan plan,Settings settings,Progress progress,Action<bool> stop,CancellationToken ct)
    {
        var r=plan.Request;
        var current=await Inspect(r,settings,ct);
        if (current.Hash!=plan.Hash || current.DownloadBytes>plan.DownloadBytes) throw new InvalidOperationException("Plan changed");
        var batch=Batch(r,await WorkspaceRuntime.Devices(ct));
        var disk=LocalAiStorage.DataDrive(r.Folder);
        if (disk.AvailableFreeSpace < current.DownloadBytes+1073741824L) throw new IOException("Insufficient storage");
        foreach (var file in current.Files)
        {
            ct.ThrowIfCancellationRequested();
            var path=ModelLibrary.Destination(r.Folder,file,false);
            Log.Step("SHA-256 · "+file.Remote);
            if (File.Exists(path)) await ModelLibrary.Remaining(path,file.Asset,ct);
            else
            {
                await WorkspaceDownload.Fetch(Net.Client,file.Url,path,file.Asset,n=>progress("download",n,file.Asset.Bytes),ct);
                ComponentCare.RecordModel(path,file);
            }
        }
        foreach (var item in current.Install)
        {
            ct.ThrowIfCancellationRequested();
            Log.Step(item);
            switch (item)
            {
                case "Python 3.12 portable":
                    var python = new Settings {PythonLine="3.12"};
                    python.SetFolder(PythonKit.PortableKey("3.12"),settings.Folder(PythonKit.PortableKey("3.12"),PythonKit.PortableDefault("3.12")));
                    await PythonKit.DeployAsync(python,progress,ct);
                    break;
                case "Basalt + CUDA + venv": await BasaltKit.InstallAsync(settings,progress,stop,ct); break;
                case "Strata · Glimmer CUDA": await Glimmer.Install(ct); break;
                case "Strata Terminal": await LocalAiKit.InstallTerminalAsync(progress,ct); break;
                case "llama.cpp (WinGet)": await LightAiKit.InstallLlamaAsync(stop,ct); break;
                case "Node.js LTS (WinGet)":
                    var winget=TerminalKit.Winget() ?? throw new InvalidOperationException("WinGet");
                    var node=await Exec.RunAsync(winget,["install","--id","OpenJS.NodeJS.LTS","--exact","--source","winget",
                        "--accept-source-agreements","--accept-package-agreements","--disable-interactivity"],Log.Raw,ct);
                    if (!node.Ok || !await NodeReady(ct)) throw new InvalidOperationException("Node.js >=22.19.0");
                    break;
                case "Pi "+PiVersion: await InstallPi(r.Folder,ct); break;
                case "bb": await BbLocal.Install(ct,progress); break;
                case "Git (WinGet)":
                    var git=await Exec.RunAsync(TerminalKit.Winget() ?? throw new InvalidOperationException("WinGet"),
                        ["install","--id","Git.Git","--exact","--source","winget","--accept-source-agreements",
                        "--accept-package-agreements","--disable-interactivity"],Log.Raw,ct);
                    if (!git.Ok || Exec.Which("git.exe")==null) throw new InvalidOperationException("Git");
                    break;
                case "OpenCode": await LocalAiKit.InstallOpenCodeAsync(progress,stop,ct); break;
                default:
                    var ide=IdeKit.Products.Single(x=>x.Name==item);
                    await IdeKit.InstallAsync(ide,false,progress,stop,ct);
                    break;
            }
        }
        if (IsBb(r.Client))
        {
            await BbLocal.Configure(batch,ct,r.Client=="bb");
            settings.SetFolder(BbLocal.LauncherKey,current.ClientFolder);
            return;
        }
        foreach (var entry in batch)
            if (Profile(r,entry) is { } path) await WriteClient(entry,r.Client,path,ct);
    }

    static async Task InstallPi(string folder,CancellationToken ct)
    {
        var node=Node ?? throw new InvalidOperationException("Node.js");
        var npm=Path.Combine(Path.GetDirectoryName(node)!,"node_modules","npm","bin","npm-cli.js");
        if (!File.Exists(npm)) throw new FileNotFoundException("npm",npm);
        var dest=PiRoot(folder);
        LocalAiStorage.DataDrive(dest);
        if (Directory.Exists(dest)) throw new IOException(dest);
        var stage=dest+"-"+Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(stage);
        var result=await Exec.RunAsync(node,[npm,"install","--prefix",stage,"--registry=https://registry.npmjs.org/",
            "--ignore-scripts","--no-audit","--no-fund","--save-exact","@earendil-works/pi-coding-agent@"+PiVersion],
            cancel:ct,workDir:stage,timeoutMs:300000);
        if (!result.Ok || !File.Exists(Path.Combine(stage,PiCli))) throw new IOException("npm · Pi · "+stage);
        Directory.Move(stage,dest);
    }

    internal static async Task WriteClient(LocalServer.Launch c,string client,string folder,CancellationToken ct)
    {
        LocalAiStorage.DataDrive(folder);
        Directory.CreateDirectory(folder);
        async Task Save(string name,string body)
        {
            var path=Path.Combine(folder,name);
            LocalAiStorage.DataDrive(path);
            if (File.Exists(path))
            {
                if (new FileInfo(path).Length>65536 || await File.ReadAllTextAsync(path,ct)!=body)
                    throw new IOException("Existing profile · "+path);
                return;
            }
            await using var target=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
            await target.WriteAsync(Encoding.UTF8.GetBytes(body),ct);
        }
        if (!Pi(client))
        {
            await Save("opencode.json",LocalAiKit.OpenCodeConfig(new Uri(c.Api),c.Model.Id,false,
                context:c.Context,vision:c.WithImages));
            return;
        }
        var model=PiModel(c);
        var provider=new {baseUrl=c.Api,api="openai-completions",apiKey="local",models=new[]{model}};
        await Save("models.json",JsonSerializer.Serialize(new {providers=new {audion=provider}},Json));
        await Save("pi.cmd","@echo off\r\nsetlocal\r\nset \"PI_OFFLINE=1\"\r\nset \"PI_CODING_AGENT_DIR=%~dp0.\"\r\n"+
            "node.exe \"%~dp0..\\pi-"+PiVersion+"\\"+PiCli+"\" --provider audion --model "+c.Model.Id+" %*\r\n");
    }

    internal static object PiModel(LocalServer.Launch c)
    {
        if(Glimmer.Is(c.Model.Id))
            return new {id=c.Model.Id,name=c.Model.Engine+" / "+c.Model.Title,reasoning=true,
                input=c.WithImages ? new[]{"text","image"} : new[]{"text"},contextWindow=c.Context,maxTokens=Math.Min(8192,c.Context/2),
                cost=new {input=0,output=0,cacheRead=0,cacheWrite=0},
                compat=new {supportsDeveloperRole=false,supportsReasoningEffort=true,supportsStore=false,maxTokensField="max_tokens"}};
        if (c.Model.Id==LocalServer.QwenId)
            return new {id=c.Model.Id,name=c.Model.Engine+" / "+c.Model.Title,reasoning=true,
                input=c.WithImages ? new[]{"text","image"} : new[]{"text"},contextWindow=c.Context,maxTokens=Math.Min(32768,c.Context/2),
                cost=new {input=0,output=0,cacheRead=0,cacheWrite=0},
                compat=new {supportsDeveloperRole=false,supportsReasoningEffort=true,supportsStore=false,
                    maxTokensField="max_tokens",thinkingTokenBudgetField="thinking_budget"}};
        return new {id=c.Model.Id,name=c.Model.Engine+" / "+c.Model.Title,reasoning=false,
            input=c.WithImages ? new[]{"text","image"} : new[]{"text"},contextWindow=c.Context,maxTokens=Math.Min(8192,c.Context/2),
            cost=new {input=0,output=0,cacheRead=0,cacheWrite=0},
            compat=new {supportsDeveloperRole=false,supportsReasoningEffort=false,supportsStore=false,maxTokensField="max_tokens"}};
    }
}
