using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AudionSystemManager.Core;
using Microsoft.Win32;

namespace AudionSystemManager.Kits;

// Plans are rebuilt from the current user's installation. A caller never supplies deletion paths.
internal static partial class AgentRemoval
{
    internal const string ClaudeFamily = "Claude_pzs8sxrjxfjjc", CodexFamily = "OpenAI.Codex_2p2nqsd0c76g0";
    static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    static string Roaming => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    static readonly StringComparer CI = StringComparer.OrdinalIgnoreCase;
    static string T(string ru, string en) => Lang.Code == "en" ? en : ru;
    static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
    internal enum ActionKind { Recycle, Keep, Unknown, Blocked, Package, Protocol, NativeHost, Junction, PathEntry }
    internal record Part(ActionKind Kind, string Path, string Mark = "", long Bytes = 0);
    internal record Package(string Family, string Full, string Location, string Version);
    internal record Plan(string Id, string Name, string Method, string Version, string Exe, bool Active,
        Package? App, List<Part> Parts, bool Purge = false)
    {
        public bool Desktop => Id.EndsWith("-desktop");
        public string Confirmation => Desktop ? Name.Replace(" Nuke","") : Name;
        public bool CanApply => Parts.Any(x => x.Kind is ActionKind.Recycle or ActionKind.Package or ActionKind.Junction or ActionKind.Protocol or ActionKind.NativeHost)
            && !Parts.Any(x => x.Kind == ActionKind.Blocked);
        public string Token => Hash(JsonSerializer.Serialize(this, new JsonSerializerOptions { IgnoreReadOnlyProperties=true }));
        public string Size => $"{Parts.Sum(x => x.Bytes)/1048576d:N1} MiB";
        public override string ToString() => $"{(Active ? "PATH • " : "")}{Method}  {Version}  {Exe}";
    }

    internal static string Describe(Plan p)
    {
        var lines = new List<string> { p.Name + " · " + p, Home, T("Текущий пользователь Windows · без повышения прав","Current Windows user · no elevation") };
        if (p.Desktop) lines.Add(T("Закрой клиент. Локальные настройки, чаты, вход и задачи могут исчезнуть. Экспорт не гарантирует возврат всех данных. Общий профиль CLI остаётся.",
            "Close the client. Local settings, chats, sign-in and tasks may be lost. Export cannot guarantee full recovery. The shared CLI profile stays."));
        else lines.Add(T("Закрой агент. Интеграции IDE могут перестать работать.", "Close the agent. IDE integrations may stop working."));
        if (p.Purge && p.CanApply) lines.Add(T("Будут удалены чаты, вход, память, навыки и настройки Claude Code.", "Claude Code chats, sign-in, memory, skills and settings will be removed."));
        foreach (var item in p.Parts)
        {
            var label = item.Kind switch {
                ActionKind.Recycle or ActionKind.Junction => T("Корзина","Recycle Bin"),
                ActionKind.Package => T("Удалить MSIX","Uninstall MSIX"),
                ActionKind.Protocol or ActionKind.NativeHost => T("Снять регистрацию","Unregister"),
                ActionKind.PathEntry => T("Убрать из PATH при освобождении","Remove from PATH if empty"),
                ActionKind.Blocked => T("Заблокировано","Blocked"),
                ActionKind.Unknown => T("Неизвестно · сохранить","Unknown · keep"),
                _ => T("Сохранить","Keep") };
            if (item.Kind==ActionKind.Keep && !Path.Exists(item.Path)) continue;
            lines.Add(label + "  " + item.Path + (item.Bytes > 0 ? $"  ({item.Bytes/1048576d:N1} MiB)" : ""));
        }
        return string.Join("\n", lines);
    }

    // Only metadata is hashed. Never read history, credentials or application settings.
    internal static Part Snapshot(string path, string home)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(home));
        path = Path.GetFullPath(path);
        if (!SafeParent(path,root)) throw new IOException("Outside profile or linked parent");
        var pending = new Stack<string>();
        pending.Push(path);
        var rows = new List<string>();
        long total = 0;
        while (pending.TryPop(out var next))
        {
            var attr = File.GetAttributes(next);
            if (attr.HasFlag(FileAttributes.ReparsePoint)) throw new IOException("Linked file");
            bool folder = attr.HasFlag(FileAttributes.Directory);
            if (!folder && (next.EndsWith(".aibak",StringComparison.OrdinalIgnoreCase) ||
                (Path.GetFileName(next).StartsWith("Audion-AI-",StringComparison.OrdinalIgnoreCase) && next.EndsWith(".zip",StringComparison.OrdinalIgnoreCase))))
                throw new IOException("Backup in target directory");
            long length = folder ? 0 : new FileInfo(next).Length;
            rows.Add($"{next}|{attr}|{length}|{File.GetLastWriteTimeUtc(next).Ticks}|{File.GetCreationTimeUtc(next).Ticks}");
            total += length;
            if (folder)
                foreach (var child in Directory.EnumerateFileSystemEntries(next)) pending.Push(child);
        }
        rows.Sort(StringComparer.Ordinal);
        return new(ActionKind.Recycle,path,Hash(string.Join("\n",rows)),total);
    }

    static void Add(List<Part> items, string path, bool known = true)
    {
        if (!Path.Exists(path)) return;
        if (!known) { items.Add(new(ActionKind.Unknown,path)); return; }
        try { items.Add(Snapshot(path,Home)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { items.Add(new(ActionKind.Blocked,path)); }
    }

    static async Task<string> Appx(string script)
    {
        var ps = Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
        var source = @"$env:PSModulePath=$PSHOME+'\Modules'; $ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; [Console]::OutputEncoding=[Text.Encoding]::UTF8; " + script;
        var result = await Exec.RunAsync(ps, new [] {"-NoLogo","-NoProfile","-NonInteractive","-EncodedCommand",
            Convert.ToBase64String(Encoding.Unicode.GetBytes(source))}, encoding:Encoding.UTF8, timeoutMs:180000);
        if (!result.Ok) throw new IOException(T("Сбой AppX. Закрой приложение и повтори проверку.", "AppX failed. Close the app and check again.") + " " + result.Code);
        return result.Out.Trim();
    }

    static async Task<Package[]> Packages()
    {
        var json = await Appx(@"$apps = @(foreach ($name in 'Claude','OpenAI.Codex') {
            Get-AppxPackage -Name $name | ForEach-Object {
                [pscustomobject]@{ Family=$_.PackageFamilyName; Full=$_.PackageFullName; Location=$_.InstallLocation; Version=$_.Version.ToString() }
            }
        }); ConvertTo-Json -InputObject $apps -Compress");
        return JsonSerializer.Deserialize<Package[]>(json) ?? [];
    }

    static async Task Uninstall(Package app)
    {
        if (app.Family is not (ClaudeFamily or CodexFamily) || !Regex.IsMatch(app.Full,@"\A[A-Za-z0-9._-]+\z"))
            throw new IOException("Unrecognized package");
        await Appx("$p = @(Get-AppxPackage -Name '"+app.Family.Split('_')[0]+"' | Where-Object { $_.PackageFullName -ceq '"+app.Full+
            "' -and $_.PackageFamilyName -ceq '"+app.Family+"' }); if ($p.Count -ne 1) {throw 'Package changed'}; Remove-AppxPackage -Package $p[0].PackageFullName");
        if ((await Packages()).Any(x => x.Family==app.Family)) throw new IOException(T("Пакет остался. Проверь после перезагрузки.", "Package remains. Check after restart."));
    }

    const string HostName = "com.anthropic.claude_browser_extension";
    static readonly string[] HostKeys = new[] { @"Google\Chrome", @"Microsoft\Edge", @"Mozilla", @"BraveSoftware\Brave-Browser" }
        .Select(browser=>@"Software\"+browser+@"\NativeMessagingHosts\"+HostName).ToArray();
    internal static string HostManifest(string local) =>
        Path.Combine(local,"Packages",ClaudeFamily,@"LocalCache\Roaming\Claude-NativeHost",HostName+".json");

    static bool HostMatches(string key,string local)
    {
        if(!HostKeys.Contains(key)) return false;
        using var entry=Registry.CurrentUser.OpenSubKey(key);
        return entry?.ValueCount==1 && entry.SubKeyCount==0 && CI.Equals(entry.GetValue("") as string,HostManifest(local));
    }

    internal static bool SafeParent(string path,string home)
    {
        if (!Path.GetFullPath(path).StartsWith(Path.TrimEndingDirectorySeparator(home)+"\\", StringComparison.OrdinalIgnoreCase)) return false;
        for(var dir=Path.GetDirectoryName(path);dir!=null;dir=Path.GetDirectoryName(dir))
        {
            if (File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint)) return false;
            if (CI.Equals(dir,home)) return true;
        }
        return false;
    }

    static bool Has(string root, params string[] markers) => markers.Any(x => Path.Exists(Path.Combine(root,x)));
    static bool Only(string path, params string[] names) => Directory.Exists(path) && Directory.EnumerateFileSystemEntries(path).All(x=>names.Contains(Path.GetFileName(x),CI));
    internal static Plan Desktop(bool claude, Package[] packages, string home, string local, string roaming)
    {
        var family = claude ? ClaudeFamily : CodexFamily;
        var name = claude ? "Claude" : "Codex";
        var app = packages.SingleOrDefault(p=>p.Family==family);
        var parts = new List<Part>();
        void Data(string path, bool known)
        {
            if (!Path.Exists(path)) return;
            if (!known) { parts.Add(new(ActionKind.Unknown,path)); return; }
            try { parts.Add(Snapshot(path,home)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { parts.Add(new(ActionKind.Blocked,path)); }
        }
        if (app != null) parts.Add(new(ActionKind.Package,app.Full));
        foreach (var other in packages.Where(x=>x.Family.StartsWith(family.Split('_')[0]+"_",StringComparison.OrdinalIgnoreCase) && x.Family!=family))
            parts.Add(new(ActionKind.Blocked, other.Full));
        Data(Path.Combine(local,"Packages",family),true);
        var legacy = Path.Combine(roaming,name);
        if (claude)
        {
            if(CI.Equals(home,Home) && CI.Equals(local,Local))
            {
                foreach(var key in HostKeys)
                    if(HostMatches(key,local)) parts.Add(new(ActionKind.NativeHost,@"HKCU\"+key,HostManifest(local)));
                var logs=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),@"Claude\Logs\cowork-service.log");
                if(File.Exists(logs)) parts.Add(new(ActionKind.Keep,logs));
            }
            // New Claude MSIX stores the actual profile outside the Windows package.
            var parent = Path.Combine(local,"Claude-Data");
            var owned = Path.Combine(parent,ClaudeFamily);
            if (Directory.Exists(owned) && Only(parent,ClaudeFamily,"README.txt")) Data(parent,true);
            else { Data(owned,true); Data(parent,false); }
            Data(legacy,Has(legacy,"claude_desktop_config.json","claude-code-sessions","local-agent-mode-sessions"));
            var old = Path.Combine(local,"Claude");
            Data(old,Only(old,"logs") && Has(old,@"logs\claude.ai-web.log",@"logs\cowork_vm_node.log",@"logs\chrome-native-host.log"));
            var third = Path.Combine(local,"Claude-3p");
            Data(third,app!=null && Only(third));
            parts.Add(new(ActionKind.Keep,Path.Combine(home,".claude")));
            parts.Add(new(ActionKind.Keep,Path.Combine(home,".claude.json")));
        }
        else
        {
            Data(legacy,Has(legacy,".codex-global-state.json","codex-desktop.json") || (app!=null && Has(legacy,"Local State") && Has(legacy,"Preferences")));
            var desktop = Path.Combine(local,"OpenAI","Codex");
            Data(desktop, Only(desktop,"runtimes","bin","chrome-native-hosts-v2.json") && Has(desktop,"chrome-native-hosts-v2.json"));
            parts.Add(new(ActionKind.Keep,Path.Combine(home,".codex")));
            parts.Add(new(ActionKind.Keep,Path.Combine(local,"Programs","OpenAI","Codex")));
        }
        foreach(var folder in new[]{ Path.Combine(local,"Programs",name),Path.Combine(local,name) })
            if(File.Exists(Path.Combine(folder,name+".exe")) || File.Exists(Path.Combine(folder,"Update.exe")))
                parts.Add(new(ActionKind.Blocked,folder));
        return new(claude?"claude-desktop":"codex-desktop",name+" Nuke",app!=null?"MSIX":parts.Any(x=>x.Kind!=ActionKind.Keep)?T("Остатки","Leftovers"):T("Не найдено","Not found"),
            app?.Version??"",app?.Location??"",false,app,parts);
    }
}
