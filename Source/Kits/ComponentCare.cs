using AudionSystemManager.Core;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Diagnostics;

namespace AudionSystemManager.Kits;

// A UI or CLI caller supplies an id, never a deletion path. Receipts are evidence, not paths to follow.
internal static class ComponentCare
{
    internal sealed record Item(string Id,string Path,string Kind,string Version,string Protection="");
    internal sealed record Plan(Item Item,long Bytes,int Count,string Digest);
    internal sealed record Revision(string Id,string Path,string RevisionId,long Bytes,long Remaining,string Sha256,string Digest,bool Changed);
    [System.Runtime.InteropServices.DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle file,
        out WindowsFile info);
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct WindowsFile
    {
        public uint Attributes,CreatedLow,CreatedHigh,AccessLow,AccessHigh,WriteLow,WriteHigh,Volume,SizeHigh,SizeLow,Links,IndexHigh,IndexLow;
    }
    static void CheckLinks(FileStream stream)
    {
        if(!GetFileInformationByHandle(stream.SafeFileHandle,out var info) || info.Links!=1)
            throw new IOException("Shared file · "+stream.Name);
    }
    static string Hash(string value)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
    static string Key(string file)=>Hash(Path.GetFullPath(file).ToUpperInvariant());
    static string Ledger=>Path.Combine(Paths.Root,"Portable",".audion");
    static string Record(string file)=>Path.Combine(Ledger,Key(file)+".json");
    static StringComparison CI=>StringComparison.OrdinalIgnoreCase;
    static IEnumerable<(string Id,string Folder,string Marker)> Engines()
    {
        yield return ("engine.strata",LocalAiKit.StrataPortable,"strata.py");
        yield return ("engine.llama.cuda13",Paths.PortableDefault("llama.cpp"),"llama-server.exe");
        yield return ("ide.basalt.zip",IdeKit.PortableFolder(BasaltKit.Product),BasaltKit.Product.Exe);
        yield return ("engine.openvino",LightAiKit.OpenVinoFolder,@"Scripts\python.exe");
        yield return ("ide.opencode.zip",LocalAiKit.OpenCodePortable,"opencode.exe");
        var p=IdeKit.Find("passenger")!;
        yield return ("ide.passenger.zip",IdeKit.PortableFolder(p),p.Exe);
    }
    static bool KitRoot(string? dir)=>dir!=null && new[]{"KIT.sha256","BASE-runtime.sha256","RTX-5070.sha256"}
        .Any(name=>File.Exists(Path.Combine(dir,name)));
    internal static bool Protected(string path)
    {
        for(var d=Directory.GetParent(path); d!=null; d=d.Parent)
            if(KitRoot(d.FullName)) return true;
        return false;
    }
    static void Safe(string path)
    {
        for(string? p=Path.GetFullPath(path);p!=null;p=Path.GetDirectoryName(p))
            if(Path.Exists(p) && (File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("Link · "+p);
    }
    static IEnumerable<FileInfo> Files(DirectoryInfo root)
    {
        foreach(var f in root.EnumerateFileSystemInfos().OrderBy(x=>x.Name,StringComparer.Ordinal))
        {
            if(f.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException("Link · "+f.FullName);
            if(f is DirectoryInfo dir){ foreach(var file in Files(dir)) yield return file; }
            else yield return (FileInfo)f;
        }
    }
    internal static (string Hash,long Size,int Count) Fingerprint(string folder,CancellationToken ct)
    {
        Safe(folder);
        var data=new StringBuilder();
        long bytes=0;
        int count=0;
        foreach(var file in Files(new DirectoryInfo(folder)))
        {
            ct.ThrowIfCancellationRequested();
            if(file.Directory?.Name=="__pycache__" && file.Extension==".pyc" &&
                System.Text.RegularExpressions.Regex.IsMatch(file.Name,@"\.cpython-\d+(\.opt-\d+)?\.pyc$"))continue;
            using var stream=file.OpenRead();
            CheckLinks(stream);
            data.Append(Path.GetRelativePath(folder,file.FullName)).Append('\0').Append(Convert.ToHexString(SHA256.HashData(stream))).Append('\n');
            bytes+=file.Length;
            count++;
        }
        return (Hash(data.ToString()),bytes,count);
    }
    static void Save(string path,string content)
    {
        Safe(path);
        Directory.CreateDirectory(Ledger);
        string tmp=path+"."+Guid.NewGuid().ToString("N");
        File.WriteAllText(tmp,content);
        File.Move(tmp,path,true);
    }
    internal static void CheckInstall(string folder)
    {
        if(!Engines().Any(e=>folder.Equals(e.Folder,CI)))return;
        Safe(folder);
        Safe(Record(folder));
        if(Protected(folder))throw new IOException("Kit manifest · "+folder);
        if(Directory.Exists(folder) && File.Exists(Record(folder)) &&
            !folder.Equals(LocalAiKit.OpenCodePortable,CI) && !folder.Equals(IdeKit.PortableFolder(IdeKit.Find("passenger")!),CI)
            && Fingerprint(folder,default).Hash!=File.ReadAllText(Record(folder)))
            throw new IOException("Modified files · "+folder);
    }
    internal static void RecordEngine(string folder)
    {
        if(!Engines().Any(e=>folder.Equals(e.Folder,CI)))return;
        Save(Record(folder),Fingerprint(folder,default).Hash);
    }
    internal static void RecordModel(string path,ModelLibrary.Entry entry)
    {
        if(!Protected(path))Save(Record(path),JsonSerializer.Serialize(entry));
    }
    static IEnumerable<(string File,ModelLibrary.Entry Entry)> Models(string folder)
    {
        var known=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var e in ModelLibrary.Known())
        {
            var file=ModelLibrary.Destination(folder,e,false);
            if(File.Exists(file)&&known.Add(file))yield return(file,e);
        }
        if(!Directory.Exists(Ledger))yield break;
        Safe(Ledger);
        foreach(var receipt in Directory.EnumerateFiles(Ledger,"*.json"))
        {
            Safe(receipt);
            var text=File.ReadAllText(receipt);
            if(!text.StartsWith('{'))continue;
            var e=JsonSerializer.Deserialize<ModelLibrary.Entry>(text)!;
            if(e.Asset==null || e.Remote==null || !System.Text.RegularExpressions.Regex.IsMatch(e.Revision??"",@"\A[a-f0-9]{40}\z") ||
               !System.Text.RegularExpressions.Regex.IsMatch(e.Remote,@"\A[A-Za-z0-9_.-]+(/[A-Za-z0-9_.-]+)*\.(gguf|basalt|safetensors|strata)\z") ||
               e.Remote.Split('/').Any(s=>s==".." || s==".") || ModelLibrary.Repository(e.Repository)!=e.Repository)continue;
            var file=ModelLibrary.Destination(folder,e,true);
            if(e.Asset.Bytes<=0 || !System.Text.RegularExpressions.Regex.IsMatch(e.Asset.Sha256,@"\A[a-f0-9]{64}\z"))continue;
            if(receipt.Equals(Record(file),CI)&&File.Exists(file)&&known.Add(file))yield return(file,e);
        }
    }
    internal static Item[] List(string folder)
    {
        var list=new List<Item>();
        Safe(Ledger);
        foreach(var e in Engines())
        {
            if(!File.Exists(Path.Combine(e.Folder,e.Marker)))continue;
            Safe(e.Folder);
            Safe(Record(e.Folder));
            var version=ComponentUpdates.Get(e.Id).Installed;
            if(e.Id=="engine.strata" && File.Exists(Path.Combine(e.Folder,"VERSION")))version=Net.Number(File.ReadAllText(Path.Combine(e.Folder,"VERSION")));
            list.Add(new(e.Id,e.Folder,"portable",version,
                Protected(e.Folder)?"kit":!File.Exists(Record(e.Folder))?"external":""));
        }
        if(!string.IsNullOrWhiteSpace(folder))
        foreach(var (path,e) in Models(folder))
        {
            Safe(path);
            Safe(Record(path));
            var own=File.Exists(Record(path)) && JsonSerializer.Deserialize<ModelLibrary.Entry>(File.ReadAllText(Record(path)))?.Asset.Sha256==e.Asset.Sha256;
            list.Add(new("model."+Key(path),path,"model",e.Revision[..10],Protected(path)?"kit":!own?"external":""));
        }
        return list.ToArray();
    }
    static void Idle(Item i)
    {
        if(i.Kind=="portable")
        {
            if(Exec.RunningFrom(i.Path,"python","pythonw","strata","basalt","llama-server","llama-cli","llama","opencode","passenger").Count>0)
                throw new IOException("Running · "+i.Path);
        }
        else
        {
            foreach(var p in Process.GetProcesses())
                using(p)if(new[]{"basalt","strata","llama-server","llama-cli"}.Any(n=>p.ProcessName.StartsWith(n,StringComparison.OrdinalIgnoreCase)))
                    throw new IOException("Running · "+p.ProcessName);
            using var guard=File.Open(i.Path,FileMode.Open,FileAccess.Read,FileShare.None);
        }
    }
    internal static Plan Review(string id,string folder,CancellationToken ct)
    {
        var i=List(folder).Single(x=>x.Id==id);
        if(i.Protection!="")throw new IOException(i.Protection+" · "+i.Path);
        Idle(i);
        Safe(Record(i.Path));
        string hash;
        long size;
        int count;
        if(i.Kind=="portable")
        {
            (hash,size,count)=Fingerprint(i.Path,ct);
            if(hash!=File.ReadAllText(Record(i.Path))) throw new IOException("Modified files · "+i.Path);
            if(i.Id=="ide.passenger.zip" && Directory.Exists(Path.Combine(i.Path,"data")) &&
               Directory.EnumerateFileSystemEntries(Path.Combine(i.Path,"data")).Any()) throw new IOException("Passenger · data");
        }
        else
        {
            var e=Models(folder).Single(x=>x.File==i.Path).Entry;
            if(LocalServer.Catalog.Count(m=>m.File==e.Asset.File && m.Available(folder))>1 || LocalServer.Catalog.Any(m=>m.Available(folder) && m.Extra==e.Asset.File)
                || ModelLibrary.Known().Any(k=>k.Asset.Sha256==e.Asset.Sha256 && (k.Asset.File.Contains("mmproj") ||
                   k.Asset.File.Contains("-of-") || k.Asset.File.Contains("ngram") || k.Asset.File.StartsWith("dflash-Muse-") || k.Asset.File.EndsWith(".safetensors"))))
                throw new IOException("Profile / shared file · "+i.Path);
            using var stream=File.OpenRead(i.Path);
            CheckLinks(stream);
            hash=Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
            if(hash!=e.Asset.Sha256)throw new IOException("SHA-256 · "+i.Path);
            size=stream.Length;count=1;
        }
        ct.ThrowIfCancellationRequested();
        return new(i,size,count,Hash(id+"\n"+i.Path+"\n"+hash));
    }
    internal static Plan Remove(string id,string folder,string digest,CancellationToken ct)
    {
        var plan=Review(id,folder,ct);
        if(plan.Digest!=digest)throw new IOException("Plan changed");
        Idle(plan.Item);
        ct.ThrowIfCancellationRequested();
        if(!AgentRecycle.Move(plan.Item.Path))throw new IOException("Recycle Bin · "+plan.Item.Path);
        if(!AgentRecycle.Move(Record(plan.Item.Path))) Log.Warn(Record(plan.Item.Path));
        return plan;
    }
    internal static async Task<Revision> UpdateModel(string id,string folder,string? confirmation,Progress progress,CancellationToken ct)
    {
        var (file,old)=Models(folder).Single(x=>"model."+Key(x.File)==id);
        await ModelLibrary.Remaining(file,old.Asset,ct);
        var newer=(await ModelLibrary.Query(old.Repository,ct)).Single(x=>x.Remote==old.Remote);
        bool changed=old.Asset.Sha256!=newer.Asset.Sha256;
        var path=changed?ModelLibrary.Destination(folder,newer,true):file;
        if(changed && path.Equals(file,CI))throw new IOException("Pinned file");
        var left=changed?await ModelLibrary.Remaining(path,newer.Asset,ct):0;
        var plan=new Revision(id,path,newer.Revision,newer.Asset.Bytes,left,newer.Asset.Sha256,
            Hash(id+path+newer.Revision+newer.Asset.Sha256+left),changed);
        if(confirmation!=null)
        {
            if(confirmation!=plan.Digest || !changed || File.Exists(path))throw new IOException("Plan changed / already available");
            if(LocalAiStorage.DataDrive(path).AvailableFreeSpace<left+1073741824L)throw new IOException("Disk space");
            await WorkspaceDownload.Fetch(Net.Client,newer.Url,path,newer.Asset,n=>progress("download",n,newer.Asset.Bytes),ct);
            RecordModel(path,newer);
        }
        return plan;
    }
}
