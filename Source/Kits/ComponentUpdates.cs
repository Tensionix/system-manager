using AudionSystemManager.Core;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AudionSystemManager.Kits;

internal static class ComponentUpdates
{
    internal sealed record Status(string Key,string Installed,string Latest)
    {
        public bool? Update => Versions.Newer(Installed,Latest);
        public string Ink => Update switch { true=>"UpdateInk",false=>"Run",_=>"CrumbInk" };
        public string Text => Update==true ? Installed+" → "+Latest : Installed;
    }

    internal static readonly IdeKit.Product[] Apps=[..IdeKit.Products,LocalAiKit.Desktop,LightAiKit.Lemonade];
    internal static string[] Keys=>[..Apps.Select(a=>IdeKit.VersionKey(a,false)),"ide.passenger.zip",
        "ide.basalt.zip","ide.opencode.zip","engine.strata","engine.openvino",LlamaUpdate.Key];
    static volatile Dictionary<string,string> versions=new();
    static readonly SemaphoreSlim ScanLock=new(1);
    internal static event Action? Changed;
    internal static Status Get(string key)=>new(key,versions.GetValueOrDefault(key,""),Versions.Of(key));

    static readonly Dictionary<string,(long Timestamp,string Version)> Probes=new();
    static async Task<string> Probe(string file,bool basalt)
    {
        if(!File.Exists(file)) return "";
        long timestamp=File.GetLastWriteTimeUtc(file).Ticks;
        if(Probes.TryGetValue(file,out var last) && last.Timestamp==timestamp) return last.Version;
        var version=await BinaryVersion(file,basalt,default);
        if(version!="") Probes[file]=(timestamp,version);
        return version;
    }

    internal static async Task Scan()
    {
        if(!await ScanLock.WaitAsync(0))
        {
            await ScanLock.WaitAsync();
            ScanLock.Release();
            return;
        }
        try
        {
            var next=new Dictionary<string,string>();
            foreach(var key in Keys)
                try { next[key]=key switch {
                    "ide.basalt.zip"=>await Probe(BasaltKit.Engine,true),
                    "engine.llama.cuda13"=>await Probe(LlamaUpdate.Exe,false),
                    _=>await Installed(key,default)
                }; }
                catch(Exception e){Log.Warn(key+" · "+e.Message);}
            versions=next;
            Changed?.Invoke();
        }
        finally { ScanLock.Release(); }
    }

    internal static string LlamaVersion(string text)
    {
        var match=Regex.Match(text,@"(?:\bbuild\s+|version:\s*b?)(\d+)(?=,|\s+\(|\s*$)");
        return match.Success ? "b"+match.Groups[1].Value : "";
    }

    internal static async Task<string> BinaryVersion(string path,bool basalt,CancellationToken ct)
    {
        if(!File.Exists(path)) return "";
        var r=await Exec.RunAsync(path,new[]{"--version"},cancel:ct,workDir:Path.GetDirectoryName(path),timeoutMs:10000,
            environment:basalt ? new Dictionary<string,string>{{"PATH",BasaltKit.CudaPath}} : null);
        return !r.Ok ? "" : basalt ? Net.Number(r.Out) : LlamaVersion(r.Out);
    }

    internal static async Task<string> Installed(string key,CancellationToken ct)
    {
        switch(key)
        {
            case "ide.basalt.zip": return await BinaryVersion(BasaltKit.Engine,true,ct);
            case "engine.strata":
                return LocalAiKit.TerminalVersion();
            case "engine.llama.cuda13": return await BinaryVersion(LlamaUpdate.Exe,false,ct);
            case "engine.llama.winget": return LlamaUpdate.WingetVersion();
            case "engine.openvino":
                var packages=Path.Combine(LightAiKit.OpenVinoFolder,@"Lib\site-packages");
                if(!Directory.Exists(packages)) return "";
                var versions=Directory.GetDirectories(packages,"openvino_genai-*.dist-info");
                return versions.Length==1 ? Net.Number(Path.GetFileName(versions[0])) : "";
            case "ide.opencode.zip": return IdeKit.FileState(Path.Combine(LocalAiKit.OpenCodePortable,"opencode.exe")).Version;
            case "ide.passenger.zip":
                var product=IdeKit.Find("passenger")!;
                return IdeKit.FileState(Path.Combine(IdeKit.PortableFolder(product),product.Exe)).Version;
            default: return IdeKit.Installed(Apps.Single(a=>IdeKit.VersionKey(a,false)==key)).Version;
        }
    }

    internal static async Task<Latest?> LatestAsync(string key,CancellationToken ct)
    {
        switch(key)
        {
            case "ide.basalt.zip": return await IdeKit.PackageAsync(BasaltKit.Product,true,ct);
            case "engine.strata": return (await LocalAiKit.TerminalPackageAsync(ct)).Release;
            case "engine.llama.cuda13": return (await LlamaUpdate.Release(ct)).Server;
            case "engine.llama.winget": return await LlamaUpdate.WingetLatest(ct);
            case "engine.openvino":
                using(var doc=JsonDocument.Parse(await Net.GetTextAsync("https://pypi.org/pypi/openvino-genai/json",20,ct)))
                {
                    var v=doc.RootElement.GetProperty("info").GetProperty("version").GetString() ?? "";
                    return Regex.IsMatch(v,@"^\d+(\.\d+)+$") ? new Latest(v) : null;
                }
            case "ide.opencode.zip": return await IdeKit.PackageAsync(LocalAiKit.OpenCode,true,ct);
            case "ide.passenger.zip": return await IdeKit.PackageAsync(IdeKit.Find("passenger")!,true,ct);
            default: return await IdeKit.PackageAsync(Apps.Single(a=>IdeKit.VersionKey(a,false)==key),false,ct);
        }
    }

    internal static async Task<string> Upgrade(string key,string expected,Settings settings,Progress progress,Action<bool> stop,CancellationToken ct)
    {
        if(!Keys.Contains(key) || key.StartsWith("engine.llama.") && key!=LlamaUpdate.Key) throw new ArgumentException("Unknown component");
        var before=await Installed(key,ct);
        var target=await LatestAsync(key,ct) ?? throw new IOException("No release");
        if(before.Length==0 || target.Version!=expected || Versions.Newer(before,expected)!=true)
            throw new InvalidOperationException("Check installed and available versions again");
        Versions.Put(key,target);
        switch(key)
        {
            case "engine.strata":
                if(LocalAiKit.StrataTerminal!=LocalAiKit.StrataPortable) throw new IOException("External Strata CLI");
                await LocalAiKit.InstallTerminalAsync(progress,ct); break;
            case "ide.basalt.zip": await BasaltKit.InstallAsync(settings,progress,stop,ct); break;
            case "engine.llama.cuda13": case "engine.llama.winget": await LlamaUpdate.Update(progress,stop,ct); break;
            case "engine.openvino": await LightAiKit.InstallOpenVinoAsync(settings,ct); break;
            case "ide.opencode.zip": await LocalAiKit.InstallOpenCodeAsync(progress,stop,ct); break;
            case "ide.passenger.zip": await IdeKit.InstallAsync(IdeKit.Find("passenger")!,true,progress,stop,ct); break;
            case "ide.strata-desktop": await StrataDesktop.Install(progress,stop,ct); break;
            default: await IdeKit.InstallAsync(Apps.Single(a=>IdeKit.VersionKey(a,false)==key),false,progress,stop,ct); break;
        }
        var actual=await Installed(key,ct);
        if(actual!=expected) throw new IOException($"Expected {expected}, found {actual}. Check the installer.");
        return actual;
    }

    internal static async Task Check(string key,CancellationToken ct)
    {
        Latest? result=null;
        try { result=await LatestAsync(key,ct) ?? throw new IOException(key+" · version unavailable"); }
        finally { Versions.Put(key,result ?? new Latest("")); }
    }
}
