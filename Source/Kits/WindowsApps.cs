using Microsoft.Win32;
using System.Text.RegularExpressions;
using AudionSystemManager.Core;

namespace AudionSystemManager.Kits;

internal static class WindowsApps
{
    internal sealed record Entry(string Name,string Version,string Location,string Uninstaller,bool User,string Msi="");
    static readonly Dictionary<string,string[]> Names=new()
    {
        ["bb"]=["bb"], ["orca"]=["Orca"], ["t3code"]=["T3 Code","T3 Code (Beta)"],
        ["zed"]=["Zed"], ["passenger"]=["Passenger"], ["strata-desktop"]=["Strata","Strata Desktop"],
        ["lemonade"]=["Lemonade","Lemonade Server"],
        ["vscode"]=["Microsoft Visual Studio Code","Microsoft Visual Studio Code (User)"]
    };

    internal static bool Matches(string id,string name) => Names.TryGetValue(id,out var names) &&
        names.Any(n=>name.StartsWith(n,StringComparison.OrdinalIgnoreCase) &&
            (name.Length==n.Length || Regex.IsMatch(name[n.Length..],@"^ v?\d+(?:\.\d+)+$")));

    internal static IEnumerable<Entry> Find(string id)
    {
        if(!Names.ContainsKey(id)) yield break;
        foreach(var hive in new[]{RegistryHive.CurrentUser,RegistryHive.LocalMachine})
        foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32})
        {
            using var registry=RegistryKey.OpenBaseKey(hive,view);
            using var keys=registry.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            if(keys==null) continue;
            foreach(var key in keys.GetSubKeyNames())
            {
                using var item=keys.OpenSubKey(key);
                if(item?.GetValue("DisplayName") is not string title || !Matches(id,title)) continue;
                yield return new(title,Net.Number(item.GetValue("DisplayVersion") as string),
                    item.GetValue("InstallLocation") as string ?? "",item.GetValue("UninstallString") as string ?? "",
                    hive==RegistryHive.CurrentUser,item.GetValue("WindowsInstaller") is 1 && Guid.TryParseExact(key,"B",out var guid)
                        ? guid.ToString("B") : "");
            }
        }
    }

    // Never pass a registry command line to a shell. Only known interactive uninstallers.
    internal static (string Path,string Arguments)? Parse(string id,Entry app)
    {
        if(!Matches(id,app.Name)) return null;
        if(Guid.TryParseExact(app.Msi,"B",out var guid))
            return (Path.Combine(Environment.SystemDirectory,"msiexec.exe"),"/x "+guid.ToString("B"));
        if(id=="strata-desktop" && app.Uninstaller.EndsWith(@"\uninstall.exe",StringComparison.OrdinalIgnoreCase))
            app=app with {Uninstaller="\""+app.Uninstaller+"\""};
        var match=Regex.Match(app.Uninstaller,@"^""([^""]+\.exe)""(?: (/(?:currentuser|allusers)))?\z",RegexOptions.IgnoreCase);
        if(!match.Success) return null;
        var args=match.Groups[2].Value;
        if(args.Length>0 && !args.Equals(app.User?"/currentuser":"/allusers",StringComparison.OrdinalIgnoreCase)) return null;
        var file=match.Groups[1].Value;
        var root=app.User ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs")
            : Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var dir=Path.Combine(root,id switch { "vscode"=>"Microsoft VS Code","strata-desktop"=>"Strata",_=>id });
        var leaf=Path.GetFileName(file);
        if(!file.Equals(Path.Combine(dir,leaf),StringComparison.OrdinalIgnoreCase)) return null;
        if(id=="strata-desktop" && args=="" && leaf.Equals("uninstall.exe",StringComparison.OrdinalIgnoreCase))
            return (file,args);
        if(!Regex.IsMatch(leaf,@"^unins\d{3}\.exe$",RegexOptions.IgnoreCase) &&
            !Names[id].Any(n=>leaf.Equals($"Uninstall {n}.exe",StringComparison.OrdinalIgnoreCase))) return null;
        return (file,args);
    }

    internal static (string Path,string Arguments)? Target(string id)
    {
        var list=Find(id).Distinct().ToList();
        if(list.Count!=1 || (Exec.IsAdmin && list[0].User)) return null;
        if(Parse(id,list[0]) is not {} exe || !File.Exists(exe.Path)) return null;
        if(id=="strata-desktop" && !File.Exists(Path.Combine(Path.GetDirectoryName(exe.Path)!,StrataDesktop.Executable))) return null;
        if(File.GetAttributes(exe.Path).HasFlag(FileAttributes.ReparsePoint) ||
           File.GetAttributes(Path.GetDirectoryName(exe.Path)!).HasFlag(FileAttributes.ReparsePoint)) return null;
        return exe;
    }
}
