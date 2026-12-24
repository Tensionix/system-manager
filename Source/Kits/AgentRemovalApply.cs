using System.Diagnostics;
using System.Text.Json;
using AudionSystemManager.Core;
using Microsoft.Win32;

namespace AudionSystemManager.Kits;

internal static partial class AgentRemoval
{
    internal static void Confirm(Plan plan,string token,string typed,bool acknowledged)
    {
        if(!plan.CanApply || plan.Token!=token || typed!=plan.Confirmation || ((plan.Desktop||plan.Purge) && !acknowledged))
            throw new InvalidOperationException(T("План изменился или не подтверждён. Повтори проверку.", "Plan changed or not confirmed. Check again."));
    }
    static bool Running(Plan p)
    {
        foreach(var proc in Process.GetProcesses())
        using(proc)
        {
            string? file;
            try { file=proc.MainModule?.FileName; }
            catch { continue; }
            if(file==null) continue;
            if(p.App!=null && file.StartsWith(p.App.Location+"\\",StringComparison.OrdinalIgnoreCase)) return true;
            if(!p.Desktop && CI.Equals(file,p.Exe)) return true;
            if(p.Purge && file.Contains(@"\WindowsApps\Claude_",StringComparison.OrdinalIgnoreCase) &&
                file.Contains("__pzs8sxrjxfjjc\\",StringComparison.OrdinalIgnoreCase)) return true;
            if(p.Parts.Any(x=>x.Kind==ActionKind.Recycle && (CI.Equals(x.Path,file)||file.StartsWith(x.Path+"\\",StringComparison.OrdinalIgnoreCase)))) return true;
        }
        return false;
    }

    internal static async Task<List<string>> Execute(Plan p,string root,Func<Package,Task> uninstall,Func<string,bool> recycle)
    {
        var report=new List<string>();
        // An unsuccessful package uninstall must leave external data untouched.
        if(p.App!=null)
        {
            await uninstall(p.App);
            report.Add(T("Удалено","Removed")+"  "+p.App.Full);
        }
        foreach(var part in p.Parts)
        {
            if(part.Kind is ActionKind.Keep or ActionKind.Unknown)
            {
                if(Path.Exists(part.Path)) report.Add(T("Сохранено","Kept")+"  "+part.Path);
                continue;
            }
            if(part.Kind==ActionKind.Package) continue;
            var path=part.Path;
            try
            {
                switch(part.Kind)
                {
                    case ActionKind.Recycle:
                        if(!Path.Exists(path)) break;
                        if(Snapshot(path,root)!=part || !recycle(path) || Path.Exists(path))
                            throw new IOException("Changed or busy");
                        break;
                    case ActionKind.Junction:
                        if(!SafeParent(path,root) || !CI.Equals(new DirectoryInfo(path).LinkTarget,part.Mark) || !recycle(path))
                            throw new IOException("Junction changed");
                        break;
                    case ActionKind.NativeHost:
                        var key=path[5..];
                        if(!HostKeys.Contains(key) || !CI.Equals(part.Mark,HostManifest(Local))) throw new IOException("Unexpected key");
                        using(var existing=Registry.CurrentUser.OpenSubKey(key))
                        {
                            if(existing==null) break;
                            if(File.Exists(part.Mark) || !HostMatches(key,Local)) throw new IOException("Registration changed");
                        }
                        Registry.CurrentUser.DeleteSubKey(key,false);
                        break;
                    case ActionKind.Protocol:
                        if(File.Exists(p.Exe) || !ProtocolMatches(p.Exe)) throw new IOException("Registration changed");
                        using(var classes=Registry.CurrentUser.OpenSubKey(@"Software\Classes",true))
                            classes!.DeleteSubKeyTree("claude-cli",false);
                        break;
                    case ActionKind.PathEntry:
                        DropPath(path);
                        if(Exec.FreshPath().Split(';').Any(d=>CI.Equals(d.Trim().Trim('"').TrimEnd('\\'),path))) {
                            report.Add(T("Сохранено","Kept")+"  PATH  "+path); continue;
                        }
                        break;
                    default: throw new IOException("Blocked");
                }
                report.Add(T("Удалено","Removed")+"  "+path);
            }
            catch(Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                report.Add("! "+T("Заблокировано или изменено. Проверь повторно","Blocked or changed. Check again")+"  "+path);
                // Do not clear the profile after a failed program removal.
                if(!p.Desktop) break;
            }
        }
        return report;
    }

    internal static async Task<(bool Ok,string Text)> Apply(string id,string token,string typed,bool purge,bool acknowledged)
    {
        if(purge && id!="claude") throw new ArgumentException("Profile");
        var p=(await Audit(id,purge)).SingleOrDefault(x=>x.Token==token);
        if(p==null) throw new IOException(T("План устарел. Повтори проверку.", "Plan expired. Check again."));
        Confirm(p,token,typed,acknowledged);
        if(Running(p)) throw new IOException(T("Сначала закрой приложение и его фоновые процессы.","Close the app and its background processes first."));
        var report=await Execute(p,Home,Uninstall,AgentRecycle.Move);
        var after=await Audit(id,purge);
        foreach(var other in after.Where(x=>x.Active))
            report.Add("PATH  "+other.Version+"  "+other.Exe);
        foreach(var left in after.Where(x=>p.Desktop || CI.Equals(p.Exe,x.Exe)))
        {
            foreach(var item in left.Parts.Where(i=>i.Kind is not (ActionKind.Keep or ActionKind.PathEntry)))
                report.Add("! "+T("Осталось","Remaining")+"  "+item.Path);
        }
        if(!p.Desktop && !after.Any(x=>x.Active)) report.Add(T("Команды в новом PATH нет","No command in fresh PATH"));
        return (!report.Any(x=>x.StartsWith('!')),string.Join("\n",report));
    }

    internal static async Task<int> Command(string[] args)
    {
        try
        {
            if(args is ["audit"] or ["audit",_] or ["audit","claude","--profile"])
            {
                var plans=await Audit(args.ElementAtOrDefault(1),args.Length==3);
                foreach(var p in plans)
                    Console.WriteLine(JsonSerializer.Serialize(new{p.Id,p.Name,p.Method,p.Version,p.Active,p.Exe,p.Token,p.CanApply,p.Confirmation,p.Size,Plan=Describe(p)}));
                return plans.Count==0?2:0;
            }
            if(args is ["apply",var id,var token,var typed,var mode] && mode is "--program" or "--without-backup" or "--profile-without-backup")
            {
                var result=await Apply(id,token,typed,mode=="--profile-without-backup",mode!="--program");
                Console.WriteLine(result.Text);
                return result.Ok?0:1;
            }
            Console.Error.WriteLine("--agent-removal audit [id [--profile]] | apply id token name --program|--without-backup|--profile-without-backup");
            return 2;
        }
        catch(Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
    }
}
