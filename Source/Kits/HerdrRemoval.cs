using AudionSystemManager.Core;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace AudionSystemManager.Kits;

// The vendor ships a tarball. Only the app directory managed by this installer is eligible.
internal static class HerdrRemoval
{
    const string Marker=".audion-install";
    internal static string Folder=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","herdr-app");
    static bool InPath=>Exec.FreshPath().Split(';').Any(p=>p.Trim().TrimEnd('\\').Equals(Folder,StringComparison.OrdinalIgnoreCase));
    internal static string Inventory(string path)
    {
        var items=new List<string>();
        var pending=new Stack<DirectoryInfo>();
        pending.Push(new(path));
        while(pending.TryPop(out var dir))
        {
            if(dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException(dir.FullName);
            foreach(var item in dir.EnumerateFileSystemInfos())
            {
                if(item.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException(item.FullName);
                if(item is DirectoryInfo sub) pending.Push(sub);
                var relative=Path.GetRelativePath(path,item.FullName);
                if(relative!=Marker) items.Add(relative+"|"+(item is FileInfo f?f.Length:-1));
            }
        }
        items.Sort(StringComparer.Ordinal);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n",items))));
    }

    internal static void Record(string stage)
    {
        var old=Path.Combine(Folder,Marker);
        var ownsPath=!InPath || (File.Exists(old) && File.ReadAllText(old).StartsWith("1:"));
        File.WriteAllText(Path.Combine(stage,Marker),(ownsPath?"1:":"0:")+Inventory(stage));
    }

    internal static string? Plan()
    {
        var marker=Path.Combine(Folder,Marker);
        if(!File.Exists(marker) || !File.Exists(Path.Combine(Folder,"herdr-app.exe")) ||
           !File.Exists(Path.Combine(Folder,".audion-version"))) return null;
        var text=File.ReadAllText(marker);
        return text.Length==66 && text[2..]==Inventory(Folder) ? text : null;
    }

    internal static void Remove(string receipt)
    {
        if(Plan()!=receipt || Exec.RunningFrom(Folder,"herdr-app").Count!=0)
            throw new IOException(Lang.F("Сначала закрой {0}.","Herdr"));
        if(!Exec.ToRecycleBin(Folder)) throw new IOException("Recycle Bin · "+Folder);
        if(!receipt.StartsWith("1:")) return;
        using var key=Registry.CurrentUser.OpenSubKey("Environment",true);
        if(key?.GetValue("Path",null,RegistryValueOptions.DoNotExpandEnvironmentNames) is not string path) return;
        var parts=path.Split(';').ToList();
        if(parts.Count(x=>x.Equals(Folder,StringComparison.OrdinalIgnoreCase))!=1) return;
        parts.RemoveAll(x=>x.Equals(Folder,StringComparison.OrdinalIgnoreCase));
        key.SetValue("Path",string.Join(';',parts),key.GetValueKind("Path"));
        AiKit.NotifyPathChange();
    }
}
