using AudionSystemManager.Core;
using Microsoft.Win32;
using System.Text.RegularExpressions;

namespace AudionSystemManager.Kits;

internal static class LlamaUpdate
{
    const string Repo="ggml-org/llama.cpp";
    static string Folder=>Paths.PortableDefault("llama.cpp");
    internal static string Exe=>Path.Combine(Folder,"llama-server.exe");
    internal static string Key=>File.Exists(Exe) ? "engine.llama.cuda13":"engine.llama.winget";

    internal static string WingetVersion()
    {
        if(LocalServer.LlamaExe==null) return "";
        foreach(var root in new[]{Registry.CurrentUser,Registry.LocalMachine})
        {
            using var keys=root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            if(keys==null) continue;
            foreach(var name in keys.GetSubKeyNames().Where(n=>n.StartsWith("ggml.llamacpp_",StringComparison.OrdinalIgnoreCase)))
            {
                using var item=keys.OpenSubKey(name);
                var version=item?.GetValue("DisplayVersion") as string ?? "";
                if(Regex.IsMatch(version,@"^b?\d+(\.\d+)*$")) return version;
            }
        }
        return "";
    }

    internal static async Task<Latest?> WingetLatest(CancellationToken ct)
    {
        if(TerminalKit.Winget() is not {} winget) return null;
        var r=await Exec.RunAsync(winget,"show --id ggml.llamacpp --exact --source winget --disable-interactivity",
            cancel:ct,timeoutMs:30000);
        var match=Regex.Match(r.Out,@"(?m)^[^:\r\n]+:\s*(b?\d+(?:\.\d+)*)\s*$");
        return r.Ok && match.Success ? new Latest(match.Groups[1].Value) : null;
    }

    internal static string BuildTag(string html)
    {
        var tag=Regex.Matches(html, @"/ggml-org/llama\.cpp/releases/tag/(b\d+)[""']")
            .Select(m=>m.Groups[1].Value).OrderByDescending(t=>long.Parse(t[1..])).FirstOrDefault();
        return tag ?? throw new InvalidDataException("llama.cpp · build");
    }

    internal static async Task<(Latest Server,Latest Cuda)> Release(CancellationToken ct)
    {
        if(!File.Exists(Path.Combine(Folder,"ggml-cuda.dll")) || !File.Exists(Path.Combine(Folder,"cudart64_13.dll")))
            throw new IOException("Portable llama.cpp · CUDA 13 x64 only");
        var tag=BuildTag(await Net.GetTextAsync($"https://github.com/{Repo}/releases",25,ct));
        var html=await Net.GetTextAsync($"https://github.com/{Repo}/releases/expanded_assets/{tag}",25,ct);
        var suffix=Regex.Matches(html,@"-bin-win-cuda-13\.(\d+)-x64\.zip")
            .Cast<Match>().Where(m=>html.Contains("llama-"+tag+m.Value) && html.Contains("cudart-llama"+m.Value))
            .OrderByDescending(m=>int.Parse(m.Groups[1].Value)).Select(m=>m.Value).FirstOrDefault()
            ?? throw new IOException("llama.cpp · CUDA 13 x64 pair unavailable");
        return (IdeKit.GithubAsset(Repo,tag,tag,"llama-"+tag+suffix,html),
            IdeKit.GithubAsset(Repo,tag,tag,"cudart-llama"+suffix,html));
    }

    static void CheckFolder()
    {
        if(Exec.RunningFrom(Folder,"llama-server","llama-cli","llama").Count>0)
            throw new IOException(Lang.T("Сначала останови llama.cpp."));
        foreach(var f in new DirectoryInfo(Folder).EnumerateFileSystemInfos())
            if(f is DirectoryInfo || f.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
                !(f.Extension is ".dll" or ".exe" || f.Name.StartsWith("LICENSE")))
                throw new IOException("Unexpected file · "+f.FullName);
    }

    internal static Task Update(Progress progress,Action<bool> stop,CancellationToken ct)=>Update(progress,stop,ct,false);
    internal static async Task Update(Progress progress,Action<bool> stop,CancellationToken ct,bool repair)
    {
        if(!File.Exists(Exe))
        {
            if(LocalServer.LlamaExe!=null && WingetVersion()=="") throw new IOException("llama.cpp · unknown package");
            await LightAiKit.InstallLlamaAsync(stop,ct);
            return;
        }
        CheckFolder();
        var (server,cuda)=await Release(ct);
        Versions.Put(Key,server);
        async Task<string> Fetch(Latest item)
        {
            var name=server.Version+"-"+Path.GetFileName(new Uri(item.Url).AbsolutePath);
            return await Kit.FetchAsync(item.Url,name,"^("+Regex.Escape(name)+")$",item.Sha256,progress,ct);
        }
        var have=await ComponentUpdates.BinaryVersion(Exe,false,ct);
        if(have=="") throw new IOException("llama.cpp · unknown build");
        Kit.RefuseOlder("llama.cpp",have,server.Version);
        if(!repair && have==server.Version){Log.Ok(have);return;}
        var files=new[]{await Fetch(server),await Fetch(cuda)};
        CheckFolder();
        if(await ComponentUpdates.BinaryVersion(Exe,false,ct)!=have) throw new IOException("llama.cpp · build changed");
        await Task.Run(()=>Kit.Deploy("llama.cpp "+server.Version,stage=>{
            foreach(var file in files)
                Zip.Extract(file,stage,true,null,(done,total)=>progress("unpack",done,total),ct);
            if(!File.Exists(Path.Combine(stage,"ggml-cuda.dll")) || !File.Exists(Path.Combine(stage,"cudart64_13.dll")) ||
                ComponentUpdates.BinaryVersion(Path.Combine(stage,"llama-server.exe"),false,ct).GetAwaiter().GetResult()!=server.Version)
                throw new InvalidDataException("llama.cpp · build mismatch");
            ct.ThrowIfCancellationRequested();
            CheckFolder();
        },Folder,"llama-server.exe",[],recycleOld:true),ct);
        Log.Ok("llama.cpp "+server.Version);
    }
}
