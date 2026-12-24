using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using AudionSystemManager.Core;
using Microsoft.Win32;

namespace AudionSystemManager.Kits;

internal static partial class AgentRemoval
{
    const string Protocol = @"Software\Classes\claude-cli";
    static string Standalone => Path.Combine(Home,@".codex\packages\standalone");
    static bool ProtocolMatches(string exe)
    {
        using var root = Registry.CurrentUser.OpenSubKey(Protocol);
        if(root == null || root.GetValue("URL Protocol") == null || !root.GetSubKeyNames().SequenceEqual(["shell"],CI)) return false;
        using var shell = root.OpenSubKey("shell");
        using var open = shell?.OpenSubKey("open");
        using var cmd = open?.OpenSubKey("command");
        return shell?.GetSubKeyNames().SequenceEqual(["open"],CI)==true && open?.GetSubKeyNames().SequenceEqual(["command"],CI)==true &&
            cmd?.SubKeyCount==0 && cmd.ValueCount==1 && CI.Equals(cmd.GetValue("") as string, "\""+exe+"\" --handle-uri \"%1\"");
    }

    internal static string[] Copies(string exeName,string path)
    {
        var list = new List<string>();
        foreach(var folder in path.Split(';',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries))
        {
            var dir = folder.Trim('"');
            if(!Path.IsPathFullyQualified(dir)) continue;
            foreach(var ext in new[]{".com",".exe",".bat",".cmd",".ps1"})
            {
                var file=Path.Combine(dir,Path.ChangeExtension(exeName,ext));
                if(File.Exists(file)) list.Add(Path.GetFullPath(file));
            }
        }
        return list.Distinct(CI).ToArray();
    }

    // Only the two documented, exact junctions in the standalone layout are eligible.
    static bool StandaloneParts(string bin,List<Part> parts)
    {
        var current = Path.Combine(Standalone,"current");
        var releases = Path.Combine(Standalone,"releases");
        if (!SafeParent(bin,Home) || !SafeParent(current,Home) || !CI.Equals(new DirectoryInfo(bin).LinkTarget,Path.Combine(current,"bin")) ||
            new DirectoryInfo(current).LinkTarget is not string target || !CI.Equals(Path.GetDirectoryName(target),releases) ||
            !Only(Standalone,"current","releases","auto-update-version","install.lock") || !Directory.Exists(target)) return false;
        var files=new List<Part>();
        foreach(var release in Directory.EnumerateFileSystemEntries(releases))
        {
            if(!Regex.IsMatch(Path.GetFileName(release),@"^\d+\.\d+\.\d+[-\w.]*-windows-msvc$") ||
               !Only(release,"bin","codex-path","codex-resources","codex-package.json") ||
               !File.Exists(Path.Combine(release,"codex-package.json")) || !File.Exists(Path.Combine(release,@"bin\codex.exe"))) return false;
            Add(files,release);
        }
        if(files.Count==0 || files.Any(p=>p.Kind!=ActionKind.Recycle)) return false;
        parts.Add(new(ActionKind.Junction,bin,Path.Combine(current,"bin")));
        parts.Add(new(ActionKind.Junction,current,target));
        parts.AddRange(files);
        Add(parts,Path.Combine(Standalone,"auto-update-version"));
        Add(parts,Path.Combine(Standalone,"install.lock"));
        return true;
    }

    static void ClaudeProfile(List<Part> parts)
    {
        var profile = Path.Combine(Home,".claude");
        var custom = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
        if(!string.IsNullOrWhiteSpace(custom) && !CI.Equals(Path.GetFullPath(custom),profile))
        {
            parts.Add(new(ActionKind.Blocked,"CLAUDE_CONFIG_DIR"));
            return;
        }
        Add(parts,profile,Has(profile,"projects","settings.json","history.jsonl","skills"));
        foreach(var file in new[]{".claude.json",".claude.json.backup"}) Add(parts,Path.Combine(Home,file));
        var cache=Path.Combine(Local,"claude-cli-nodejs");
        Add(parts,cache,Only(cache,"Cache"));
        var temp=Path.Combine(Local,"Temp","claude");
        Add(parts,temp,Directory.Exists(temp) && Directory.EnumerateFileSystemEntries(temp)
            .All(p=>Directory.Exists(p) && Regex.IsMatch(Path.GetFileName(p),"^([0-9a-f]{16}|bash-edit-diff|[A-Za-z0-9_-]+-claude-sandbox-status-[A-Za-z0-9]{6})$")));
    }

    static void ClaudePrograms(List<Part> parts,string exe)
    {
        var versions=Path.Combine(Home,@".local\share\claude");
        var folder=Path.Combine(versions,"versions");
        Add(parts,versions,Only(versions,"versions") && Directory.Exists(folder) &&
            Directory.EnumerateFileSystemEntries(folder).All(f=>File.Exists(f) && Regex.IsMatch(Path.GetFileName(f),@"^\d+\.\d+\.\d+[-.\w]*$") &&
                FileVersionInfo.GetVersionInfo(f).ProductName=="Claude Code"));
        var cache=Path.Combine(Home,@".cache\claude");
        var state=Path.Combine(Home,@".local\state\claude");
        Add(parts,cache,Only(cache,"staging"));
        Add(parts,state,Only(state,"locks"));
        if(ProtocolMatches(exe)) parts.Add(new(ActionKind.Protocol,@"HKCU\"+Protocol));
    }

    static void Native(List<Part> parts,AiKit.Agent a,string exe,bool purge)
    {
        var bin=Path.GetDirectoryName(exe)!;
        if(a.Id=="codex" && new DirectoryInfo(bin).LinkTarget!=null)
        {
            if(!StandaloneParts(bin,parts)) parts.Add(new(ActionKind.Blocked,bin));
        }
        else Add(parts,exe);
        if(a.Id=="claude")
        {
            ClaudePrograms(parts,exe);
            if(purge) ClaudeProfile(parts);
            else parts.Add(new(ActionKind.Keep,Path.Combine(Home,".claude")));
        }
        if(a.Id=="grok" && File.Exists(Path.Combine(bin,"grove.exe")) && File.Exists(Path.Combine(bin,"agent.exe")))
            foreach(var helper in new[]{"agent.exe","grove.exe","grove-credential.exe","grove-fsmonitor.exe"})
                Add(parts,Path.Combine(bin,helper));
        if(a.Id!="claude" && Exec.FreshPath().Split(';').Any(d=>CI.Equals(d.Trim().Trim('"').TrimEnd('\\'),bin)))
            parts.Add(new(ActionKind.PathEntry,bin));
    }

    static async Task<bool> IsVendor(AiKit.Agent a,string exe)
    {
        var publisher=a.Id switch { "claude"=>"Anthropic", "codex"=>"OpenAI", "grok"=>"X Corp.", "antigravity"=>"Google", _=>throw new ArgumentException() };
        var file=exe.Replace("'","''");
        return (await Appx("$s=Get-AuthenticodeSignature -LiteralPath '"+file+"'; if($s.Status -eq 'Valid' -and $s.SignerCertificate.Subject -like 'CN=*"+publisher+"*'){ 'ok' }"))=="ok";
    }

    static async Task<List<Plan>> CliPlans(AiKit.Agent a,bool purge)
    {
        var copies=Copies(a.ExeName,Exec.FreshPath());
        var result=new List<Plan>();
        var main=a.Exes[0];
        var name=a.Id switch {"grok"=>"Grok Build CLI","codex"=>"Codex CLI",_=>a.Name};
        foreach(var exe in a.Exes.Where(File.Exists).Concat(copies).Distinct(CI))
        {
            var parts=new List<Part>();
            var version=FileVersionInfo.GetVersionInfo(exe).ProductVersion??"";
            bool native=false;
            if(CI.Equals(exe,main))
                try { native=await IsVendor(a,exe); }
                catch(IOException) { /* Unverified copies stay read-only. */ }
            if (purge && copies.Any(path=>!CI.Equals(path,main)))
            {
                parts.Add(new(ActionKind.Blocked,exe));
                native=false;
            }
            if(native)
            {
                if(version=="") version=AiKit.VersionOf(exe);
                Native(parts,a,exe,purge);
            }
            else parts.Add(new(ActionKind.Unknown,exe));
            result.Add(new(a.Id,name,native?"Native":exe.Contains(@"\WindowsApps\",StringComparison.OrdinalIgnoreCase)?
                T("Встроенная","Bundled"):T("Только проверка","Audit only"),version,exe,CI.Equals(copies.FirstOrDefault(),exe),null,parts,purge));
        }
        if(!result.Any(p=>CI.Equals(p.Exe,main)) && a.Id=="claude")
        {
            var parts = new List<Part>();
            if(result.Count==0) ClaudePrograms(parts,main);
            if(purge && result.Count==0) ClaudeProfile(parts);
            if(parts.Count>0) result.Add(new(a.Id,name,T("Остатки","Leftovers"),"",main,false,null,parts,purge));
        }
        if(result.Count==0) result.Add(new(a.Id,name,T("Не найдено","Not found"),"","",false,null,[],purge));
        return result;
    }

    internal static async Task<List<Plan>> Audit(string? id=null,bool purge=false)
    {
        var plans=new List<Plan>();
        Package[] apps=[];
        if(id==null || id.EndsWith("-desktop") || id=="codex")
        {
            apps=await Packages();
            foreach(var claude in new[]{false,true})
                if(id==null || id==(claude?"claude-desktop":"codex-desktop"))
                    plans.Add(Desktop(claude,apps,Home,Local,Roaming));
        }
        foreach(var group in await Task.WhenAll(AiKit.Agents.Where(a=>id==null || id==a.Id)
            .Select(a=>CliPlans(a,purge && a.Id=="claude")))) plans.AddRange(group);
        if (id is null or "codex" && apps.FirstOrDefault(x=>x.Family==CodexFamily) is {} codex)
        {
            var embedded=Path.Combine(codex.Location,@"app\resources\codex.exe");
            if (File.Exists(embedded) && !plans.Any(x=>CI.Equals(x.Exe,embedded)))
            {
                plans.RemoveAll(x=>x.Id=="codex" && x.Exe=="");
                plans.Add(new("codex","Codex CLI",T("Встроенная","Bundled"),
                    FileVersionInfo.GetVersionInfo(embedded).ProductVersion??"",embedded,false,null,[new(ActionKind.Unknown,embedded)]));
            }
        }
        return plans;
    }

    internal static string WithoutPath(string raw,string bin)
    {
        var entries=raw.Split(';').ToList();
        bool Match(string d)=>CI.Equals(Environment.ExpandEnvironmentVariables(d.Trim().Trim('"')).TrimEnd('\\'),bin);
        if(entries.Count(Match)!=1) return raw;
        entries.RemoveAll(Match);
        return string.Join(";",entries);
    }
    static void DropPath(string bin)
    {
        if(Directory.Exists(bin) && Directory.EnumerateFileSystemEntries(bin).Any()) return;
        using var key=Registry.CurrentUser.OpenSubKey("Environment",true);
        if(key?.GetValue("Path",null,RegistryValueOptions.DoNotExpandEnvironmentNames) is not string raw) return;
        var updated=WithoutPath(raw,bin);
        if(raw==updated) return;
        key.SetValue("Path",updated,key.GetValueKind("Path"));
        AiKit.NotifyPathChange();
    }
}
