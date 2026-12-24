using AudionSystemManager.Core;

namespace AudionSystemManager.Kits;

// The view and Codex both use this inventory. Only ComponentCare owns removal paths.
internal static class ComponentAudit
{
    internal sealed record Row(ComponentCare.Item Item,string Name,string Source,string State,string Latest,string? Page)
    {
        public bool CanUpdate => State=="update" && Item.Protection is not ("kit" or "external");
        public bool CanRecycle => Item.Kind is "portable" or "model" && Item.Protection=="";
    }

    internal static Row Describe(ComponentCare.Item item,string latest)
    {
        var key=item.Id;
        if(item.Kind=="model")
            return new(item,Path.GetFileName(item.Path),"Hugging Face","check-revision","",null);
        var app=ComponentUpdates.Apps.FirstOrDefault(a=>IdeKit.VersionKey(a,false)==key);
        var (name,source,page)=key switch {
            "engine.strata"=>("Strata Terminal","Strata manifest","strata-engines"),
            "engine.llama.cuda13"=>("llama.cpp CUDA","GitHub","local-ai-light"),
            "engine.llama.winget"=>("llama.cpp","WinGet","local-ai-light"),
            "engine.openvino"=>("OpenVINO GenAI","PyPI","local-ai-light"),
            "ide.basalt.zip"=>("Basalt","GitHub","strata-engines"),
            "ide.opencode.zip"=>("OpenCode","GitHub","strata-api"),
            "ide.passenger.zip"=>("Passenger Portable","GitHub","passenger"),
            "ide.strata-desktop"=>("Strata Desktop","GitHub","strata-engines"),
            "ide.lemonade"=>("Lemonade","GitHub","local-ai-light"),
            "ide.herdr"=>("Herdr","Herdr","herdr"),
            _ when app!=null=>(app.Name,"GitHub",app.Id),
            _=>throw new InvalidDataException(key)
        };
        var state=Versions.Newer(item.Version,latest) switch {true=>"update",false=>"current",_=>"unknown"};
        return new(item,name,source,state,latest,page);
    }

    internal static Row[] List(string folder)
    {
        var items=ComponentCare.List(folder).ToList();
        foreach(var app in ComponentUpdates.Apps)
        {
            var (version,path)=IdeKit.Installed(app);
            if(version!="" || path!="") items.Add(new(IdeKit.VersionKey(app,false),path,"system",version,"system"));
        }
        if(LlamaUpdate.Key=="engine.llama.winget" && LlamaUpdate.WingetVersion() is { Length:>0 } llama)
            items.Add(new(LlamaUpdate.Key,LocalServer.LlamaExe!,"system",llama,"system"));
        if(LocalAiKit.StrataTerminal is {} cli && cli!=LocalAiKit.StrataPortable && items.All(i=>i.Id!="engine.strata"))
            items.Add(new("engine.strata",cli,"system",LocalAiKit.TerminalVersion(),"external"));
        return items.Select(i=>Describe(i,Versions.Of(i.Id))).OrderByDescending(r=>r.CanUpdate)
            .ThenBy(r=>r.Item.Kind=="model").ThenBy(r=>r.Name,StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal static async Task<Row[]> Inspect(string folder,bool refresh,CancellationToken ct)
    {
        await ComponentUpdates.Scan();
        var rows=List(folder);
        if(!refresh) return rows;
        await Parallel.ForEachAsync(rows.Where(r=>r.Item.Kind!="model"),
            new ParallelOptions {MaxDegreeOfParallelism=3,CancellationToken=ct},async (row,token)=>{
                try { await ComponentUpdates.Check(row.Item.Id,token); }
                catch(Exception ex) when(!token.IsCancellationRequested) { Log.Warn(row.Name+" · "+ex.Message); }
            });
        return List(folder);
    }
}
