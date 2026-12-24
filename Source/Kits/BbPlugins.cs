using System.Text.Json;
using AudionSystemManager.Core;

namespace AudionSystemManager.Kits;

internal static class BbPlugins
{
    internal sealed record Entry(string Id,string Name,string Ru,string En,string? Repo=null)
    {
        public string Source=>Repo==null ? "builtin:"+Id : "git:https://github.com/"+Repo+".git@";
        public string Url=>"https://getbb.app/marketplace/"+Id;
        public bool Installable=>Id!="connect";
        internal bool Accepts(string? source)=>Repo==null ? source==Source :
            source?.StartsWith(Source,StringComparison.Ordinal)==true;
    }
    internal static readonly Entry[] Catalog=[
        new("genui","Generative UI","Интерактивные формы и графики в чате.","Interactive forms and charts in chat.","ComicBit/bb-plugin-genui"),
        new("file-manager","File Manager","Файлы, PDF, фото и видео в домашней папке.","Files, PDF, photos and video in your home folder.","xMinor-1/bb-plugins"),
        new("bb-sidebar","BB Sidebar","Группы диалогов, сортировка и массовые действия.","Group, sort and manage threads in bulk.","yusuf8834/bb-sidebar"),
        new("agent-graph","Agent Graph","Связи агентов, их задачи и вызовы инструментов.","Live graph of agents, tasks and tool calls.","nathancolgate/bb-plugin-agent-graph"),
        new("browser-automation","Browser Automation","Управление вкладками. В 0.1.1 нет DevBrowser для Windows.","Browser control. No Windows DevBrowser in 0.1.1."),
        new("connect","BB Connect","Встроен. Доступ с телефона или ПК после входа в BB.","Built in. Access from a phone or PC after BB sign-in.")
    ];
    internal sealed record State(string Id,string Status,string? Version);

    internal static State Check(Entry entry,JsonElement list)
    {
        var p=list.EnumerateArray().FirstOrDefault(x=>x.GetProperty("id").GetString()==entry.Id);
        if (p.ValueKind==JsonValueKind.Undefined) return new(entry.Id,"missing",null);
        var status=!p.TryGetProperty("source",out var source) || !entry.Accepts(source.GetString()) ? "conflict" :
            !p.GetProperty("enabled").GetBoolean() ? "disabled" :
            p.GetProperty("status").GetString()=="running" ? "running" : "pending";
        return new(entry.Id,status,p.TryGetProperty("version",out var v) ? v.GetString() : null);
    }

    static async Task<JsonElement> Run(CancellationToken ct,params string[] command)
    {
        if (!BbLocal.Installed || LocalAgent.Node is not {} node)
            throw new IOException(Lang.T("Нужны BB Desktop и Node.js."));
        var result=await Exec.RunAsync(node,[BbLocal.Command,"plugin",..command,"--json"],cancel:ct,
            environment:new Dictionary<string,string>{{"BB_SERVER_URL",BbLocal.Server},{"BB_TELEMETRY","false"},{"PATH",Exec.FreshPath()}},
            workDir:Path.GetDirectoryName(BbLocal.Command),timeoutMs:command[0]=="install" ? 180000 : 15000);
        if (!result.Ok) throw new IOException("BB · "+command[0]+" · "+Lang.T("Проверь BB и журнал плагинов."));
        using var doc=JsonDocument.Parse(result.Out);
        return doc.RootElement.Clone();
    }
    internal static async Task<State[]> List(CancellationToken ct)
    {
        var list=(await Run(ct,"list")).GetProperty("plugins");
        return Catalog.Select(p=>Check(p,list)).ToArray();
    }
    internal static async Task<State> Install(string id,CancellationToken ct)
    {
        var entry=Catalog.SingleOrDefault(x=>x.Id==id && x.Installable) ?? throw new InvalidDataException("BB plugin");
        async Task<State> Inspect()=> (await List(ct)).Single(x=>x.Id==id);
        var current=await Inspect();
        if (current.Status=="running") return current;
        if (current.Status=="disabled") await Run(ct,"enable",id);
        else if (current.Status=="missing")
        {
            if (entry.Repo==null) await Run(ct,"install",entry.Source,"--yes");
            else
            {
                var catalog=await Run(ct,"search",id);
                if (!catalog.EnumerateArray().Any(p=>p.GetProperty("entryId").GetString()==id &&
                    p.GetProperty("pluginId").GetString()==id && p.GetProperty("marketplace").GetString()=="bb-community" &&
                    p.GetProperty("compatible").GetBoolean() && entry.Accepts(p.GetProperty("source").GetString()) &&
                    (id!="file-manager" || p.GetProperty("source").GetString()!.Contains("#plugins/file-manager "))))
                    throw new IOException("BB · "+id+" · "+Lang.T("Проверь совместимость и источник."));
                await Run(ct,"install",id+"@bb-community","--yes");
            }
        }
        else throw new IOException("BB · "+id+" · "+current.Status);
        for(int i=0;i<8;i++)
        {
            await Task.Delay(750,ct);
            current=await Inspect();
            if(current.Status=="running") return current;
        }
        throw new IOException("BB · "+id+" · "+current.Status);
    }
}
