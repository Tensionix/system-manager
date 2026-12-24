using System.Text.Json;
using System.Diagnostics;
using AudionSystemManager.Core;
using static AudionSystemManager.Kits.WorkspacePlan;

namespace AudionSystemManager.Kits;

internal static class Glimmer
{
    internal const string Small = "glimmer-gsq-rco-iq2_xs", Compact = "glimmer-basalt-200";
    internal sealed record Pack(string Id,string? Build,Artifact Artifact)
    {
        internal string Engine => Id.StartsWith("glimmer-basalt-") ? "Basalt" : "Strata";
        internal string Title => "Muse Glimmer 1.5 30B · " + Build?.Replace("GSQ-RCO-","");
    }
    static readonly Lazy<Pack[]> Inventory = new(() => JsonSerializer.Deserialize<Pack[]>(
        File.ReadAllText(Path.Combine(Paths.App,"config","glimmer.json")),JsonSerializerOptions.Web)!);
    internal static IEnumerable<Pack> Weights => Inventory.Value.Where(p=>p.Build!=null);
    internal static IEnumerable<Artifact> Sidecars => Inventory.Value.Where(p=>p.Build==null).Select(x=>x.Artifact);
    internal static Pack Get(string id) => Inventory.Value.Single(x=>x.Id==id);
    internal static string Part(string id) => Get(id).Artifact.Asset.File;
    internal static IEnumerable<LocalServer.Model> Models => Weights.Select(p=>new LocalServer.Model(
        p.Engine,p.Title,p.Id,p.Artifact.Asset.File,p.Id));
    internal static IEnumerable<Preset> Profiles => Weights.Select(p=>new Preset(p.Id,p.Engine+" · "+p.Build,
        p.Engine,"glimmer","base","experimental"));
    internal static bool Is(string? id) => id?.StartsWith("glimmer-",StringComparison.Ordinal)==true;
    internal static bool IsStrata(string? id) => id?.StartsWith("glimmer-gsq-",StringComparison.Ordinal)==true;

    // Total selects the family. Free memory and compute capability select a conservative first run.
    internal static string? Suggest(Device d)
    {
        if (!LocalAgent.IsRtx(d) || d.Total<11500 || d.Free<4096) return null;
        if (d.BasaltCompatible && d.Free>=9800)
            return d.Free switch { >=21000=>"glimmer-basalt-nvfp4", >=15500=>"glimmer-basalt-300",
                >=13000=>"glimmer-basalt-250", _=>Compact };
        return d.Free switch { >=15500=>"glimmer-gsq-rco-iq3_s", >=13200=>"glimmer-gsq-rco-iq3_xxs", _=>Small };
    }
    internal static async Task<Pack?> Detect()
    {
        try
        {
            var id=(await WorkspaceRuntime.Devices(CancellationToken.None)).OrderByDescending(d=>d.Free)
                .Select(Suggest).FirstOrDefault(x=>x!=null);
            return id==null ? null : Get(id);
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or System.ComponentModel.Win32Exception or OperationCanceledException) { return null; }
    }
    internal static bool AutoDraft(string id,Device d,int context) =>
        context<=32768 && Is(id) && d.Total>=15000 && d.Free>=14500;
    internal static string Script=>Path.Combine(Paths.App,"LocalAI","glimmer_strata.py");
    internal static string Python=>Path.Combine(LocalAiKit.StrataTerminal ?? throw new IOException("Strata Terminal"),"python","python.exe");
    internal static bool Installed()
    {
        var path=Environment.GetEnvironmentVariable("STRATA_COMPONENTS_DIR");
        var root=Path.Combine(string.IsNullOrEmpty(path) ? Path.Combine(LocalAiKit.StrataFolder,"components") : path,
            "shapes","glimmer","engine");
        return Directory.Exists(root) && Directory.EnumerateDirectories(root,"*-windows-x86_64-cuda-*")
            .Any(dir=>File.Exists(Path.Combine(dir,"strata-glimmer.exe")) && File.Exists(Path.Combine(dir,"engine-component.json")));
    }
    internal static async Task Install(CancellationToken ct)
    {
        var result=await Exec.RunAsync(Python,["-I","-B","-X","utf8",Script,"--install"],cancel:ct,
            workDir:LocalAiKit.StrataTerminal,timeoutMs:1800000);
        if (!result.Ok || !Installed()) throw new IOException("Strata · Glimmer · component / CUDA");
    }
    internal static string[] ServeArgs(LocalServer.Launch c)
    {
        c.Validate();
        if (!IsStrata(c.Model.Id)) throw new InvalidDataException("Glimmer · GGUF");
        var args=new List<string>{"-I","-B","-X","utf8",Script,"--models",c.Folder,"--model",c.Model.Id,
            "--context",c.Context.ToString(),"--port",c.Port.ToString(),"--vision",c.WithImages ? c.GlimmerVision : "off",
            "--projector",c.ProjectorKind};
        if(c.DFlash) args.Add("--draft");
        return args.ToArray();
    }
    internal static async Task<Process> Start(LocalServer.Launch c,Func<Task<bool>>? accept,CancellationToken ct)
    {
        var args=ServeArgs(c);
        if(!Installed())
        {
            if(accept==null || !await accept()) throw new IOException("Strata · Glimmer · install component first");
            await Install(ct);
        }
        LocalServer.CheckPort(c.Port);
        var info=new ProcessStartInfo(Python){WorkingDirectory=LocalAiKit.StrataTerminal!,UseShellExecute=false,
            CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        info.Environment["CUDA_VISIBLE_DEVICES"]=c.Device.Id;
        info.Environment["STRATA_NO_AUTO_UPDATE"]="1";
        foreach(var arg in args) info.ArgumentList.Add(arg);
        ct.ThrowIfCancellationRequested();
        var proc=Process.Start(info) ?? throw new IOException("Strata · Glimmer");
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();
        return proc;
    }
    internal static async Task Verify(string folder,string id,CancellationToken ct)
    {
        var entry=ModelLibrary.Pinned(Get(id).Artifact);
        var path=ModelLibrary.Destination(folder,entry,false);
        if (!File.Exists(path) || await ModelLibrary.Remaining(path,entry.Asset,ct)!=0)
            throw new InvalidDataException("Glimmer · SHA-256 · "+entry.Remote);
    }
}
