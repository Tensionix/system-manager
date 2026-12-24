using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AudionSystemManager.Core;
using static AudionSystemManager.Kits.WorkspacePlan;

namespace AudionSystemManager.Kits;

// A kit is a local export. Never activate a profile or install software on the donor.
internal static partial class PortableKit
{
    const string Manager = "Audion Dev Manager";
    const string Portable = Manager + "/Portable";
    internal sealed record Request(string Folder, string Destination, string[] Models,
        bool Vision = false, bool Mtp = false, string? Engines = null, bool Smoke = false);
    internal sealed record Choice(string Id, string Engine, string Title, FileSpec[] Files);
    internal sealed record Item(string Source, string Path, long Bytes, long Modified, string? Expected, string? Text = null);
    internal sealed record Plan(Request Request, string[] Engines, FileSpec[] Models, string[] Missing,
        long Bytes, long Free, int Count, string Hash, [property:JsonIgnore] Item[] Items)
    {
        public bool Ready => Missing.Length == 0 && Free >= Bytes + Reserve;
    }
    const long Reserve = 64L << 20;
    static readonly StringComparer Ignore = StringComparer.OrdinalIgnoreCase;
    static string T(string ru, string en) => Lang.Code=="en" ? en : ru;
    internal static readonly FileSpec Mtp = new("llama.cpp/mtp-gemma-4-26B-A4B-it-Q8_0.gguf",461785600,
        "75f58e20c32281d1adc086c0569d53f147e8d81a7b8493cf4a73a028415f67af");

    internal static Choice[] Catalog(bool vision=false, bool mtp=false)
    {
        var list=new List<Choice>();
        foreach(var m in LocalServer.Catalog.Where(m=>!m.Vision && m.Id!=LocalServer.QwenId))
        {
            var names=new List<string>{m.File};
            if(m.Extra!=null) names.Add(m.Extra);
            if(Glimmer.IsStrata(m.Id))
            {
                if(vision) names.Add(Glimmer.Part("q8"));
                if(mtp) names.Add(Glimmer.Part("draft"));
            }
            if(vision && m.Engine=="llama.cpp") names.Add(m.Id=="gemma-local" ? "llama.cpp/mmproj-F16.gguf" : LocalServer.InkProjector);
            var files=names.Select(n=>ModelLibrary.Known().Single(e=>e.Asset.File==n).Asset).ToList();
            if(mtp && m.Id=="gemma-local") files.Add(Mtp);
            list.Add(new(m.Id,m.Engine,m.Title,files.ToArray()));
        }
        var qwen=LocalAgent.Files(new(LocalServer.Catalog.Single(m=>m.Id==LocalServer.QwenId),"",
            new Device("cpu","CPU"),DefaultContext,8081,vision)).Select(x=>x.Asset).ToArray();
        list.Add(new("qwen4-strata","Strata","Qwen4 35B · IQ3_XXS + n-gram Q8",qwen));
        return list.ToArray();
    }
    internal static Choice[] Selected(Request r)
    {
        if(r.Models is not {Length:>0} || r.Models.Distinct().Count()!=r.Models.Length)
            throw new InvalidDataException(T("Выбери модели без повторов.","Select models without duplicates."));
        var selected=Catalog(r.Vision,r.Mtp).Where(m=>r.Models.Contains(m.Id)).ToArray();
        if(selected.Length!=r.Models.Length || (r.Mtp && !r.Models.Contains("gemma-local") && !r.Models.Any(Glimmer.IsStrata)))
            throw new InvalidDataException("Model selection · MTP requires Gemma 4 (llama.cpp) or Glimmer (Strata)");
        return selected;
    }

    static string Local(string raw)
    {
        if(string.IsNullOrWhiteSpace(raw) || !Path.IsPathFullyQualified(raw) || raw.StartsWith(@"\\") ||
            raw[1]!=':' || raw[2..].Contains(':') || raw.Any(char.IsControl))
            throw new InvalidDataException(T("Укажи полный локальный путь.","Enter an absolute local path."));
        var full=Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
        for(var dir=new DirectoryInfo(full); dir!=null;dir=dir.Parent)
            if(dir.LinkTarget!=null || (dir.Exists && dir.Attributes.HasFlag(FileAttributes.ReparsePoint)))
                throw new IOException("Link · "+dir.FullName);
        return full;
    }
    static bool Within(string file,string root)
    {
        var rel=Path.GetRelativePath(root,file);
        return !Path.IsPathRooted(rel) && rel!=".." && !rel.StartsWith(@"..\",StringComparison.Ordinal);
    }
    internal static string Target(string dest, params string[] sources)
    {
        var path=Local(dest);
        var name=Path.GetFileName(path);
        if(name.Length==0 || name.Length>255 || name.EndsWith(' ') || name.EndsWith('.') ||
            name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
            System.Text.RegularExpressions.Regex.IsMatch(name,@"^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(\.|$)",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            throw new InvalidDataException(T("Недопустимое имя папки.","Invalid folder name."));
        if(sources.Any(s=>Within(path,s)||Within(s,path)) || File.Exists(path) || Directory.Exists(path))
            throw new InvalidDataException(T("Укажи новую папку вне источников.","Use a new folder outside the sources."));
        if(!Directory.Exists(Path.GetDirectoryName(path)))
            throw new IOException(T("Выбери существующую родительскую папку.","Choose an existing parent folder."));
        return path;
    }
    internal static string Child(string root,string relative)
    {
        if(string.IsNullOrWhiteSpace(relative) || relative.Contains(':') || Path.IsPathRooted(relative) ||
            relative.Split('/','\\').Any(x=>x is "" or "." or ".." || x.EndsWith('.') || x.EndsWith(' ') || x.Any(char.IsControl)))
            throw new InvalidDataException("Unsafe relative path");
        return Path.GetFullPath(relative,root);
    }

    internal static Plan Inspect(Request input)
    {
        var choices=Selected(input);
        var folder=LocalAiStorage.ModelDirectory(input.Folder ?? "");
        if(!Directory.Exists(folder)) throw new DirectoryNotFoundException(folder);
        var neighbour=Path.Combine(Path.GetDirectoryName(folder)!,Manager,"Portable");
        var installed=Path.Combine(Paths.Root,"Portable");
        bool Available(string root) => choices.All(c=>Directory.Exists(Path.Combine(root,c.Engine=="Strata" ? "Strata Terminal" : c.Engine)));
        // A previous kit next to Models can be incomplete or contain a pre-Glimmer engine.
        var engines=Local(!string.IsNullOrWhiteSpace(input.Engines) ? input.Engines :
            Available(installed) && (input.Models.Any(Glimmer.Is) || !Available(neighbour)) ? installed :
            Directory.Exists(neighbour) ? neighbour : installed);
        var dest=Target(input.Destination,folder,engines,Paths.Root);
        var drive=LocalAiStorage.DataDrive(dest);
        if(drive.DriveFormat=="FAT32") throw new IOException("FAT32 · 4 GB");
        var r=input with {Folder=folder,Destination=dest,Engines=engines};
        var runtime=new Layout(engines,folder);
        runtime.Application();
        var kinds=choices.Select(m=>m.Engine).Distinct().ToArray();
        runtime.Include(kinds,r.Models,r.Vision);
        var models=choices.SelectMany(m=>m.Files).DistinctBy(x=>x.File,Ignore).ToArray();
        foreach(var model in models)
            runtime.Add(Child(folder,model.File),"Models/"+model.File,model);
        runtime.Launchers(r,choices);
        var items=runtime.Items.Values.OrderBy(x=>x.Path,StringComparer.Ordinal).ToArray();
        var missing=runtime.Missing.Order(StringComparer.Ordinal).ToArray();
        var hash=Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new{r,items,missing},Json)));
        return new(r,kinds,models,missing,items.Sum(x=>x.Bytes)+models.Where(x=>!runtime.Items.ContainsKey("Models/"+x.File)).Sum(x=>x.Bytes),
            drive.AvailableFreeSpace,items.Length,hash,items);
    }

    static StringComparison CI => StringComparison.OrdinalIgnoreCase;
    internal static async Task<Probe[]> Build(Plan plan, Progress progress, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var p=Inspect(plan.Request);
        if(p.Hash!=plan.Hash) throw new InvalidDataException(T("План изменился. Проверь заново.","Plan changed. Review again."));
        if(!p.Ready) throw new IOException(p.Missing.FirstOrDefault() ?? T("Недостаточно места.","Insufficient space."));
        var dest=p.Request.Destination;
        var stage=Path.Combine(Path.GetDirectoryName(dest)!,".audion-kit-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try
        {
            var lines=new List<string>();
            var buffer=new byte[2<<20];
            long done=0;
            var tick=Environment.TickCount64;
            foreach(var item in p.Items)
            {
                ct.ThrowIfCancellationRequested();
                var path=Child(stage,item.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if(item.Text==null)
                {
                    Local(Path.GetDirectoryName(item.Source)!);
                    var f=new FileInfo(item.Source);
                    if(f.Attributes.HasFlag(FileAttributes.ReparsePoint) || f.Length!=item.Bytes || f.LastWriteTimeUtc.Ticks!=item.Modified)
                        throw new IOException("Source changed · "+item.Source);
                }
                using Stream source=item.Text==null ? File.Open(item.Source,FileMode.Open,FileAccess.Read,FileShare.Read) :
                    new MemoryStream(Encoding.UTF8.GetBytes(item.Text));
                using var sha=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                await using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true))
                {
                    int n;
                    while((n=await source.ReadAsync(buffer,ct))>0)
                    {
                        sha.AppendData(buffer,0,n);
                        await output.WriteAsync(buffer.AsMemory(0,n),ct);
                        done+=n;
                        if(Environment.TickCount64-tick>=150){progress("copy",done,p.Bytes);tick=Environment.TickCount64;}
                    }
                    if(output.Length!=item.Bytes) throw new IOException("Size · "+item.Path);
                }
                var hash=Convert.ToHexStringLower(sha.GetHashAndReset());
                if(item.Expected!=null && !hash.Equals(item.Expected,CI)) throw new InvalidDataException("SHA-256 · "+item.Path);
                lines.Add(hash+"  "+item.Path);
            }
            await File.WriteAllLinesAsync(Path.Combine(stage,"KIT.sha256"),lines,ct);
            await Verify(stage,ct,progress);
            ct.ThrowIfCancellationRequested();
            Local(dest);
            Directory.Move(stage,dest);
        }
        catch
        {
            if(Directory.Exists(stage) && !Exec.ToRecycleBin(stage)) Log.Warn("Incomplete · "+stage);
            throw;
        }
        // The copy is complete. A failed launch on the donor must never discard the kit.
        return p.Request.Smoke ? await TestEngines(dest,p.Request.Models,p.Request.Vision,ct) : [];
    }

    internal sealed record Probe(string Engine,string Model,string Status);
    internal static async Task<Probe[]> TestEngines(string folder,string[] ids,bool vision,CancellationToken ct)
    {
        var root=Local(folder);
        var manager=Child(root,Manager);
        var exe=Child(root,Manager+"/App/AudionSystemManager.exe");
        var cards=await WorkspaceRuntime.Devices(ct);
        var results=new List<Probe>();
        var models=ids.Select(id=>LocalServer.Catalog.Single(m=>m.Id==(id=="qwen4-strata"?LocalServer.QwenId:id)));
        foreach(var group in models.GroupBy(m=>m.Engine)){
            var model=group.First();
            var card=cards.Where(d=>group.Key!="Basalt" || d.BasaltCompatible).OrderByDescending(d=>d.Free).FirstOrDefault();
            if(card==null){
                results.Add(new(group.Key,model.Id,"no-compatible-gpu"));
                continue;
            }
            var images=vision && model.SupportsVision;
            try{
                var result=await Exec.RunAsync(exe,["--workspace","local-benchmark",model.Id,Child(root,"Models"),
                    card.Index.ToString(),"16384",images?"on":"off","smoke","2048","auto","once"],
                    environment:new Dictionary<string,string>{{"AUDION_SYSTEM_ROOT",manager},
                        {"STRATA_COMPONENTS_DIR",Child(root,"Strata-components")},{"PYTHONDONTWRITEBYTECODE","1"}},
                    cancel:ct,workDir:root,timeoutMs:900000);
                ct.ThrowIfCancellationRequested();
                var status="failed";
                if(result.Ok){
                    using var data=JsonDocument.Parse(result.Out);
                    status=data.RootElement.GetProperty("correct").GetInt32()==1?"ok":"wrong-answer";
                }else if(LocalBenchmark.Oom(result.Out))status="vram";
                results.Add(new(group.Key,model.Id,status));
            }catch(Exception e) when(e is not OperationCanceledException){
                results.Add(new(group.Key,model.Id,"failed"));
            }
        }
        return results.ToArray();
    }

    internal static async Task<int> Verify(string folder,CancellationToken ct,Progress? progress=null)
    {
        var root=Local(folder);
        var manifest=new FileInfo(Path.Combine(root,"KIT.sha256"));
        if(!manifest.Exists || manifest.Attributes.HasFlag(FileAttributes.ReparsePoint) || manifest.Length>32L<<20)
            throw new InvalidDataException("KIT.sha256");
        var list=await File.ReadAllLinesAsync(manifest.FullName,ct);
        var unique=new HashSet<string>(Ignore);
        long total=0,done=0;
        var files=new List<(string Path,string Hash)>();
        foreach(var line in list)
        {
            if(line.Length<67 || line[64..66]!="  ") throw new InvalidDataException("KIT.sha256");
            var path=Child(root,line[66..]);
            var info=new FileInfo(path);
            if(!unique.Add(path)||!info.Exists || info.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException(line[66..]);
            Local(info.DirectoryName!);
            total+=info.Length;
            files.Add((path,line[..64]));
        }
        if(!unique.Contains(Path.Combine(root,Manager,"Start.exe")) || !unique.Any(x=>Within(x,Path.Combine(root,"Models"))))
            throw new InvalidDataException("Incomplete KIT.sha256");
        var buffer=new byte[2<<20];
        long tick=0;
        foreach(var file in files)
        {
            ct.ThrowIfCancellationRequested();
            await using var stream=File.OpenRead(file.Path);
            using var sha=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            int n;
            while((n=await stream.ReadAsync(buffer,ct))>0)
            {
                sha.AppendData(buffer,0,n);
                done+=n;
                if(Environment.TickCount64-tick>=150){progress?.Invoke("verify",done,total);tick=Environment.TickCount64;}
            }
            if(!Convert.ToHexStringLower(sha.GetHashAndReset()).Equals(file.Hash,CI))
                throw new InvalidDataException("SHA-256 · "+file.Path);
        }
        progress?.Invoke("verify",total,total);
        return files.Count;
    }
}
