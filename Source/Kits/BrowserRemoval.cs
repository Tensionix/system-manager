using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AudionSystemManager.Core;

namespace AudionSystemManager.Kits;

internal static partial class BbBrowser
{
    internal sealed record Removal(string Models,string Launcher,string Extension,string Runtime,bool Shared,string Hash);
    const string Links=".audion-profiles";
    static string Key(string value)=>Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    static string Receipt(Plan p)=>Path.Combine(p.Runtime,Links,Key(p.Extension.ToUpperInvariant()));
    static bool Shared(Plan p,string models)
    {
        var links=Path.Combine(p.Runtime,Links);
        if(Directory.Exists(links) && Directory.EnumerateFiles(links).Any(path=>
            !path.Equals(Receipt(p),StringComparison.OrdinalIgnoreCase))) return true;
        // 2.13 profiles predate receipts. Also check the standard legacy sibling.
        var roots=Directory.EnumerateDirectories(Path.Combine(models,"Clients"),"bb-*")
            .Append(Path.Combine(Directory.GetParent(models)!.FullName,"BB-Local"));
        return roots.Select(x=>Path.Combine(x,"profile","extensions",Plugin)).Any(x=>
            !x.Equals(p.Extension,StringComparison.OrdinalIgnoreCase) && File.Exists(x));
    }

    internal static void ValidateTree(string root)
    {
        var pending=new Stack<DirectoryInfo>();
        pending.Push(new DirectoryInfo(root));
        while(pending.TryPop(out var dir))
        {
            foreach(var entry in dir.EnumerateFileSystemInfos())
            {
                if(entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException("Link · "+entry.FullName);
                var name=entry.Name;
                if(dir.FullName==root && name is not ("node_modules" or "browsers" or Worker or "install.log" or
                    "package.json" or "package-lock.json" or Links)) throw new IOException("Unknown file · "+entry.FullName);
                if(dir.FullName==Path.Combine(root,"node_modules") && name is not ("playwright" or "playwright-core" or ".bin" or ".package-lock.json"))
                    throw new IOException("Unknown package · "+entry.FullName);
                if(dir.FullName==Path.Combine(root,"browsers") && name!=".links" &&
                    !System.Text.RegularExpressions.Regex.IsMatch(name,@"^(chromium|chromium_headless_shell|winldd|ffmpeg)-\d+$"))
                    throw new IOException("Unknown browser · "+entry.FullName);
                if(entry is DirectoryInfo sub) pending.Push(sub);
            }
        }
    }

    internal static Removal RemovalPlan(string models,string launcher)
    {
        models=LocalAiStorage.ModelDirectory(models);
        var p=Inspect(models,launcher);
        if(File.Exists(p.Extension) && File.GetAttributes(p.Extension).HasFlag(FileAttributes.ReparsePoint)) throw new IOException(p.Extension);
        var worker=Path.Combine(p.Runtime,Worker);
        if(!(Matches(worker,Template(Worker)) || Legacy(worker,worker)) ||
           !(Matches(p.Extension,Script(p.Extension,worker)) || Legacy(p.Extension,worker)))
            throw new IOException(Lang.T("Не удалось подтвердить состав Chromium и расширение Pi."));
        ValidateTree(p.Runtime);
        var shared=Shared(p,models);
        if(!shared && Exec.RunningFrom(p.Runtime,"chrome-headless-shell","headless_shell","chrome").Count!=0)
            throw new IOException(Lang.T("Дождись завершения сеанса Chromium."));
        var result=new Removal(models,launcher,p.Extension,p.Runtime,shared,"");
        return result with {Hash=Key(JsonSerializer.Serialize(result))};
    }

    internal static void Remove(Removal confirmed)
    {
        var plan=RemovalPlan(confirmed.Models,confirmed.Launcher);
        if(plan!=confirmed) throw new IOException("Plan changed");
        var p=Inspect(plan.Models,plan.Launcher);
        var target=plan.Shared ? Receipt(p) : plan.Runtime;
        var original=File.ReadAllText(plan.Extension);
        if(!Exec.ToRecycleBin(plan.Extension)) throw new IOException("Recycle Bin · "+plan.Extension);
        try
        {
            if((!plan.Shared || File.Exists(target)) && !Exec.ToRecycleBin(target))
                throw new IOException("Recycle Bin · "+target);
        }
        catch
        {
            if(Directory.Exists(p.Runtime))
                Save(p.Extension,original,default).GetAwaiter().GetResult();
            throw;
        }
    }
}
