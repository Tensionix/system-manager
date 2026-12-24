using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AudionSystemManager.Core;
using static AudionSystemManager.Kits.WorkspacePlan;

namespace AudionSystemManager.Kits;

internal static class BbLocal
{
    const string Explorer="git:https://github.com/d-asensio/bb-plugin-memory-explorer.git";
    const string Revision="bc02538cddb349f7bd774af18b3dead63fdee03c";
    internal const string Server="http://127.0.0.1:38886";
    static readonly string[] Services=["thread-title","commit-message","voice"];
    static readonly string Home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","bb");
    static string Desktop=>Path.Combine(Home,"bb.exe");
    const string Cli=@"resources\app.asar.unpacked\node_modules\bb-app\dist\bb.js";
    internal static string Command=>Path.Combine(Home,Cli);
    internal static bool Active=>Exec.RunningFrom(Home,"bb").Count>0;
    internal static string LauncherKey=>"bb.launcher."+Settings.ModelKey(Environment.MachineName).Split('.')[^1];
    internal static bool ValidLauncher(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\") ||
            !Path.GetFileName(path).Equals("BB Local.cmd",StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) return false;
        var root=Path.GetDirectoryName(path)!;
        return File.Exists(Path.Combine(root,"bin","pi.cmd")) && File.Exists(Path.Combine(root,"profile","models.json"));
    }

    internal static string? Locate(Settings settings,string models)
    {
        string? Check(string? root)
        {
            if (string.IsNullOrWhiteSpace(root)) return null;
            var path=Path.Combine(root,"BB Local.cmd");
            return ValidLauncher(path) ? path : null;
        }
        if (Check(settings.Folder(LauncherKey,"")) is {} remembered) return remembered;
        if (!Path.IsPathFullyQualified(models) || models.StartsWith(@"\\") || !Directory.Exists(models)) return null;
        try
        {
            var parent=Directory.GetParent(models);
            if (parent!=null && Check(Path.Combine(parent.FullName,"BB-Local")) is {} legacy) return legacy;
            var clients=Path.Combine(models,"Clients");
            if (Directory.Exists(clients))
                return Directory.EnumerateDirectories(clients,"bb-audion-*").Where(Ready)
                    .OrderByDescending(d=>File.GetLastWriteTimeUtc(Path.Combine(d,Marker(d))))
                    .Select(Check).FirstOrDefault(path=>path!=null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        return null;
    }
    internal static string KitLauncher(Settings settings,string models)
    {
        var path=settings.Folder(LauncherKey,"");
        var clients=Path.Combine(models,"Clients");
        if (!Path.IsPathFullyQualified(path) || !Directory.Exists(path) || !Ready(path) ||
            !string.Equals(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(path))),clients,StringComparison.OrdinalIgnoreCase)
            || !System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(path),@"\Abb-audion-[0-9a-f]{12}(-pi)?\z"))
            throw new InvalidDataException("Prepare BB Local in this kit first");
        var launcher=Path.Combine(path,"BB Local.cmd");
        LocalAiStorage.DataDrive(path);
        if (!ValidLauncher(launcher) || File.GetAttributes(launcher).HasFlag(FileAttributes.ReparsePoint) ||
            File.ReadAllText(Path.Combine(path,Marker(path)))!=Path.GetFileName(path)[3..].Replace("-pi","",StringComparison.Ordinal))
            throw new IOException("Verify BB Local");
        return launcher;
    }
    internal static bool Installed=>File.Exists(Desktop) && File.Exists(Path.Combine(Home,Cli));
    internal static object Actions(string folder)=>new {
        launcher=Path.Combine(folder,"BB Local.cmd"), opensDesktop=true, provider="pi", memory="builtin:memory",
        memoryExplorer=Explorer+"@"+Revision, thirdPartyFullTrust=true, bbWideDisable=Services
    };

    internal static async Task Install(CancellationToken ct,Progress progress)
    {
        if (File.Exists(Desktop)) throw new IOException("BB · CLI missing · "+Home);
        var installer=await IdeKit.DownloadAsync(IdeKit.Find("bb")!,false,progress,ct);
        var run=await Exec.RunAsync(installer,["/S"],cancel:ct,timeoutMs:300000);
        if (!run.Ok || !Installed) throw new IOException("BB · "+Desktop);
    }

    // Different ports, contexts, model orders and modalities must not match another running Pi.
    internal static string Provider(LocalServer.Launch[] batch)
    {
        var key=JsonSerializer.SerializeToUtf8Bytes(new {LocalAgent.PiVersion,batch[0].Api,models=batch.Select(LocalAgent.PiModel)});
        return "audion-"+Convert.ToHexStringLower(SHA256.HashData(key))[..12];
    }
    internal static string Folder(LocalServer.Launch[] batch,bool memory=true)=>Path.Combine(batch[0].Folder,"Clients","bb-"+Provider(batch)+(memory?"":"-pi"));
    static string Marker(string folder)=>folder.EndsWith("-pi",StringComparison.OrdinalIgnoreCase)?".prepared":".verified";
    internal static bool Ready(string folder)=>new[]{"BB Local.cmd",@"bin\pi.cmd",@"profile\models.json",@"profile\settings.json",Marker(folder)}
        .All(file=>File.Exists(Path.Combine(folder,file)));

    internal static Dictionary<string,string> Profile(LocalServer.Launch[] batch)
    {
        var first=batch[0];
        var id=Provider(batch);
        var provider=new {baseUrl=first.Api,api="openai-completions",apiKey="local",models=batch.Select(LocalAgent.PiModel)};
        var qwen=first.Model.Id==LocalServer.QwenId && first.Context>=65536;
        object settings=qwen ? new {defaultProvider=id,defaultModel=first.Model.Id,defaultThinkingLevel="high",
            thinkingBudgets=new {high=16384},enabledModels=batch.Select(c=>id+"/"+c.Model.Id),compaction=new {reserveTokens=16384}}
            : new {defaultProvider=id,defaultModel=first.Model.Id,defaultThinkingLevel="off",
            enabledModels=batch.Select(c=>id+"/"+c.Model.Id),compaction=new {reserveTokens=Math.Min(12288,first.Context/4)}};
        return new(){
            [@"profile\models.json"]=JsonSerializer.Serialize(new{providers=new Dictionary<string,object>{{id,provider}}},Json),
            [@"profile\settings.json"]=JsonSerializer.Serialize(settings,Json),
            [@"bin\bb.cmd"]="@echo off\r\nsetlocal\r\nnode.exe \"%LOCALAPPDATA%\\Programs\\bb\\"+Cli+"\" %*\r\n",
            [@"bin\pi.cmd"]="@echo off\r\nsetlocal\r\nif not defined PI_CODING_AGENT_DIR set \"PI_CODING_AGENT_DIR=%~dp0..\\profile\"\r\nset \"PI_OFFLINE=1\"\r\n"+
                "node.exe \"%~dp0..\\..\\pi-"+LocalAgent.PiVersion+"\\"+LocalAgent.PiCli+"\" %*\r\n",
            ["BB Local.cmd"]="@echo off\r\nsetlocal\r\nset \"BB_TELEMETRY=false\"\r\nset \"PI_OFFLINE=1\"\r\n"+
                "set \"PI_CODING_AGENT_DIR=%~dp0profile\"\r\nset \"PATH=%~dp0bin;%PATH%\"\r\n"+
                "set \"BB_SERVER_URL="+Server+"\"\r\nstart \"\" \"%LOCALAPPDATA%\\Programs\\bb\\bb.exe\"\r\n"
        };
    }

    static async Task Save(string folder,string name,string body,CancellationToken ct)
    {
        var file=Path.Combine(folder,name);
        LocalAiStorage.DataDrive(file);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        if (File.Exists(file))
        {
            // Pi may update settings when a user changes models.
            if (name==@"profile\settings.json") return;
            if (name==@"bin\pi.cmd" && new FileInfo(file).Length<=65536 &&
                await File.ReadAllTextAsync(file,ct)==body.Replace("if not defined PI_CODING_AGENT_DIR set ","set "))
                return; // A previous generated wrapper already points at this exact profile.
            if (new FileInfo(file).Length>65536 || await File.ReadAllTextAsync(file,ct)!=body)
                throw new IOException("Existing profile · "+file);
            return;
        }
        await using var target=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        await target.WriteAsync(Encoding.UTF8.GetBytes(body),ct);
    }

    internal static async Task Configure(LocalServer.Launch[] batch,CancellationToken ct,bool memory=true)
    {
        var folder=Folder(batch,memory);
        var node=LocalAgent.Node ?? throw new IOException("Node.js");
        foreach (var (name,body) in Profile(batch)) await Save(folder,name,body,ct);
        // The lean profile writes only local client files. BB owns its plugins, accounts and remote access.
        if (!memory)
        {
            await Save(folder,".prepared",Provider(batch),ct);
            return;
        }
        var env=new Dictionary<string,string>{
            ["PI_CODING_AGENT_DIR"]=Path.Combine(folder,"profile"),["PI_OFFLINE"]="1",["BB_TELEMETRY"]="false",
            ["BB_SERVER_URL"]=Server,["PATH"]=Path.Combine(folder,"bin")+";"+Path.GetDirectoryName(node)+";"+Exec.FreshPath()
        };
        async Task<string?> Run(params string[] args)
        {
            var result=await Exec.RunAsync(node,[Path.Combine(Home,Cli),..args],environment:env,workDir:folder,
                cancel:ct,timeoutMs:args.Contains("install") ? 180000 : 15000);
            ct.ThrowIfCancellationRequested();
            return result.Ok ? result.Out : null;
        }
        async Task<JsonElement> Read(params string[] args)
        {
            var output=await Run([..args,"--json"]) ?? throw new IOException("BB · "+string.Join(" ",args));
            using var doc=JsonDocument.Parse(output);
            return doc.RootElement.Clone();
        }
        async Task Apply(params string[] args)
        {
            Log.Step("BB · "+string.Join(" ",args));
            if (await Run(args)==null) throw new IOException("BB · "+string.Join(" ",args));
        }
        async Task<bool> Matches()
        {
            var output=await Run("provider","models","pi","--json");
            if (output==null) return false;
            using var doc=JsonDocument.Parse(output);
            var ids=doc.RootElement.EnumerateArray().Select(x=>x.GetProperty("id").GetString()).ToHashSet();
            var provider=Provider(batch);
            return batch.All(c=>ids.Contains(provider+"/"+c.Model.Id));
        }
        var active=Active;
        if (!active)
        {
            // ShellExecute avoids passing the Skill's inherited pipe handles to the long-lived desktop.
            // Node and Git may have been installed after Dev Manager started.
            var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"cmd.exe")){
                UseShellExecute=true,WorkingDirectory=folder,WindowStyle=ProcessWindowStyle.Hidden,
                Arguments="/d /c set \"PATH=%PATH%;%ProgramFiles%\\nodejs;%ProgramFiles%\\Git\\cmd\" && call \".\\BB Local.cmd\""
            };
            using var launcher=Process.Start(start) ?? throw new IOException(Desktop);
            await launcher.WaitForExitAsync(ct);
            if (launcher.ExitCode!=0) throw new IOException(Desktop);
        }
        for (int i=0; ;i++)
        {
            if (await Run("plugin","list","--json")!=null) break;
            if (i>=20) throw new IOException("BB · "+Server);
            await Task.Delay(750,ct);
        }
        if (active && !await Matches()) throw new IOException(Lang.T("Закрой BB и повтори подготовку. Открыт другой профиль Pi."));
        var plugins=(await Read("plugin","list")).GetProperty("plugins");
        foreach (var id in new[]{"provider-pi","memory","memory-explorer"})
        {
            var existing=Find(plugins,id);
            if (existing.ValueKind!=JsonValueKind.Undefined && !Trusted(existing,id))
                throw new IOException("BB · "+id+" · "+Lang.T("Проверь источник расширения."));
        }
        var services=(await Read("settings","ai-services","show")).GetProperty("selections");
        foreach (var key in Services)
            if (!services.TryGetProperty(key,out var item) || item.GetProperty("mode").GetString()!="off")
                await Apply("settings","ai-services","set",key,"off");
        if (!(await Read("provider","list")).EnumerateArray().Any(x=>x.GetProperty("id").GetString()=="pi" &&
            x.TryGetProperty("available",out var available) && available.ValueKind==JsonValueKind.True))
            await Apply("provider","enable","pi");
        foreach (var (id,source) in new[]{("memory","builtin:memory"),("memory-explorer",Explorer+"@"+Revision)})
        {
            var current=Find(plugins,id);
            if (current.ValueKind==JsonValueKind.Undefined) await Apply("plugin","install",source,"--yes");
            else if (!current.GetProperty("enabled").GetBoolean()) await Apply("plugin","enable",id);
        }
        // BB can briefly return the previous catalog after a profile switch.
        var refresh=Stopwatch.StartNew();
        while (refresh.Elapsed<TimeSpan.FromMinutes(2))
        {
            plugins=(await Read("plugin","list")).GetProperty("plugins");
            if (new[]{"provider-pi","memory","memory-explorer"}.All(id=>Running(plugins,id)) && await Matches())
            {
                services=(await Read("settings","ai-services","show")).GetProperty("selections");
                if (Services.All(k=>services.TryGetProperty(k,out var v) && v.GetProperty("mode").GetString()=="off"))
                {
                    await Save(folder,".verified",Provider(batch),ct);
                    return;
                }
            }
            await Task.Delay(2000,ct);
        }
        throw new IOException("BB · Pi / Memory / Memory Explorer · "+Lang.T("Проверь плагины и перезапусти BB через BB Local.cmd."));
    }

    static JsonElement Find(JsonElement plugins,string id)=>plugins.EnumerateArray().FirstOrDefault(p=>p.GetProperty("id").GetString()==id);
    static bool Trusted(JsonElement p,string id)
    {
        var source=p.GetProperty("source").GetString();
        return id=="memory-explorer" ? source?.StartsWith(Explorer+"@",StringComparison.Ordinal)==true : source=="builtin:"+id;
    }
    internal static bool Running(JsonElement plugins,string id)
    {
        var p=Find(plugins,id);
        return p.ValueKind==JsonValueKind.Object && Trusted(p,id) && p.GetProperty("enabled").GetBoolean() &&
            p.GetProperty("status").GetString()=="running";
    }
}
