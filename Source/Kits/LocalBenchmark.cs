using System.Diagnostics;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AudionSystemManager.Kits;

// Never send a conversation or a local document. Run only against the server owned by this process.
internal static partial class LocalBenchmark
{
    internal sealed record Score(bool Correct,int Missing,int Extra,bool InvalidJson,bool UnexpectedScript);
    internal sealed record Measurement(int Document,Score Score,double Seconds,double? FirstTokenSeconds,
        int? GeneratedTokens,double? TokensPerSecond,string? Finish)
    {
        public string Id {get;init;}="";
        public int Attempt {get;init;}=1;
        public int Limit {get;init;}
        public int? InputTokens {get;init;}
        public int? ReasoningTokens {get;init;}
        public string Answer {get;init;}="";
        public string Status=>Outcome(Finish,Score.Correct);
    }
    internal sealed record Report(string Model,string Engine,string Gpu,int Context,string Effort,bool DFlashRequested,
        string Vision,int? PeakMiB,int? MinimumFreeMiB,Measurement[] Runs)
    {
        public string Suite {get;init;}="quick";
        public int Limit {get;init;}
        public DateTimeOffset Created {get;init;}=DateTimeOffset.Now;
        public string Driver {get;init;}="";
        public string EngineVersion {get;init;}="";
        public int Total=>Runs.Count(r=>r.Attempt==1 && r.Status!="skipped");
        public int FirstCorrect=>Runs.Count(r=>r.Attempt==1 && r.Score.Correct);
        public int Correct=>Runs.GroupBy(r=>r.Document).Count(g=>g.Last().Score.Correct);
        public double CorrectPerMinute => Correct*60/Math.Max(0.001,Runs.Sum(r=>r.Seconds));
        public int Missing => Runs.Sum(r=>r.Score.Missing);
        public int Extra => Runs.Sum(r=>r.Score.Extra);
        public bool? Headroom => MinimumFreeMiB is int n ? n>=512 : null;
    }
    const string Instructions="Извлеки все записи в исходном порядке. Ответь только JSON-массивом объектов с ключами id, city и count. Сохрани ведущие нули в строке id. Количество — целое число, для отсутствующего запиши null. Без Markdown. ";
    internal static readonly (string Input,string Expected)[] Documents=[
        ("007, Омск, 12 объектов. 019, Томск, количество не указано. 024, Пермь, 0 объектов.",
         """[{"id":"007","city":"Омск","count":12},{"id":"019","city":"Томск","count":null},{"id":"024","city":"Пермь","count":0}]"""),
        ("Список за 2026 год. 0081 — Москва — нет сведений. 0010 — Тула — 110 объектов. 0100 — Орёл — 9 объектов.",
         """[{"id":"0081","city":"Москва","count":null},{"id":"0010","city":"Тула","count":110},{"id":"0100","city":"Орёл","count":9}]"""),
        ("Код 09, город Ростов-на-Дону, объектов 0. Код 90, город Уфа, объектов 5. Код 00, город Уфа, нет данных.",
         """[{"id":"09","city":"Ростов-на-Дону","count":0},{"id":"90","city":"Уфа","count":5},{"id":"00","city":"Уфа","count":null}]""")
    ];

    internal static Score Grade(string raw,string expected)
    {
        var want=JsonNode.Parse(expected)!.AsArray();
        var script=Dirty(raw);
        try
        {
            using var doc=JsonDocument.Parse(raw,new(){AllowDuplicateProperties=false,MaxDepth=12});
            if (doc.RootElement.ValueKind!=JsonValueKind.Array) return new(false,want.Count,0,true,script);
            var got=JsonNode.Parse(raw)!.AsArray();
            var ids=want.Select(x=>x!["id"]!.GetValue<string>()).ToList();
            int extra=0;
            foreach (var row in got)
                if (row is not JsonObject obj || obj["id"] is not JsonValue id ||
                    !id.TryGetValue<string>(out var value) || !ids.Remove(value)) extra++;
            return new(JsonNode.DeepEquals(want,got),ids.Count,extra,false,script || Dirty(got.ToString()));
        }
        catch(JsonException) { return new(false,want.Count,0,true,script); }
    }

    internal sealed record Options(string Suite="quick",int Limit=0,string Effort="",bool Retry=false);
    internal static string Outcome(string? finish,bool correct)=>finish switch {
        "stop"=>correct ? "ok":"wrong","length"=>"limit","loop"=>"loop","oom"=>"vram",
        "unsupported"=>"skipped","blocked"=>"blocked","timeout"=>"timeout",_=>"error"};
    internal static bool Oom(string message)=>new[]{"out of memory","outofmemory","insufficient vram","cuda_error_out_of_memory","insufficient gpu memory","not enough vram","cudaMalloc failed"}
        .Any(x=>message.Contains(x,StringComparison.OrdinalIgnoreCase));
    static async Task<Measurement> Measure(HttpClient client,LocalServer.Launch c,int index,Test t,
        ChatGeneration generation,List<object> history,int attempt,CancellationToken cancel)
    {
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromMinutes(8));
        var ct=limit.Token;
        var watch=Stopwatch.StartNew();
        var output=new StringBuilder();
        var tail=new StringBuilder();
        double? first=null;
        int? tokens=null,input=null,reasoning=null;
        Measurement End(string? finish){
            var seconds=watch.Elapsed.TotalSeconds;
            var raw=output.ToString();
            var score=finish=="stop" ? Check(t,raw) : new Score(false,0,0,false,Dirty(raw));
            return new(index+1,score,seconds,first,tokens,tokens>1 && seconds>first ? (tokens-1)/(seconds-first) : null,finish)
                {Id=t.Id,Attempt=attempt,Limit=generation.Limit,InputTokens=input,ReasoningTokens=reasoning,
                 Answer=raw.Length>2048 ? raw[..2048] : raw};
        }
        try {
            object content=t.Kind!="image" ? t.Prompt : new object[]{
                new {type="image_url",image_url=new {url=Image.Value}},new {type="text",text=t.Prompt}};
            var messages=new List<object>(history){new {role="user",content}};
            var body=generation.Request(c,messages);
            body["temperature"]=0;
            using var request=new HttpRequestMessage(HttpMethod.Post,c.Api+"/chat/completions"){Content=JsonContent.Create(body)};
            using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
            using var reader=new StreamReader(await response.Content.ReadAsStreamAsync(ct));
            if(!response.IsSuccessStatusCode){
                var buf=new char[4096];
                var error=new string(buf,0,await reader.ReadBlockAsync(buf,ct));
                return End(Oom(error)?"oom":"http-"+(int)response.StatusCode);
            }
            int received=0;
            string? finish=null;
            while(await reader.ReadLineAsync(ct) is {} line)
            {
                if ((received+=line.Length)>8*1024*1024) return End("oversize");
                if (!line.StartsWith("data:",StringComparison.Ordinal)) continue;
                var data=line[5..].Trim();
                if (data=="[DONE]") break;
                using var doc=JsonDocument.Parse(data);
                var root=doc.RootElement;
                if (root.TryGetProperty("error",out var err) && err.ValueKind!=JsonValueKind.Null) return End(Oom(err.ToString())?"oom":"api");
                if (root.TryGetProperty("usage",out var u) && u.ValueKind==JsonValueKind.Object){
                    if (u.TryGetProperty("completion_tokens",out var count) && count.ValueKind==JsonValueKind.Number && count.TryGetInt32(out int n)) tokens=n;
                    if (u.TryGetProperty("prompt_tokens",out var pin) && pin.ValueKind==JsonValueKind.Number && pin.TryGetInt32(out int m)) input=m;
                    if (u.TryGetProperty("completion_tokens_details",out var d) && d.ValueKind==JsonValueKind.Object &&
                        d.TryGetProperty("reasoning_tokens",out var rt) && rt.ValueKind==JsonValueKind.Number && rt.TryGetInt32(out int r)) reasoning=r;
                }
                if (!root.TryGetProperty("choices",out var list) || list.GetArrayLength()==0) continue;
                var ch=list[0];
                if (ch.TryGetProperty("finish_reason",out var reason) && reason.ValueKind==JsonValueKind.String) finish=reason.GetString();
                if (!ch.TryGetProperty("delta",out var delta) || delta.ValueKind!=JsonValueKind.Object) continue;
                foreach(var part in delta.EnumerateObject())
                {
                    if (part.Name is not ("content" or "reasoning_content" or "reasoning") ||
                        part.Value.ValueKind!=JsonValueKind.String || part.Value.GetString() is not {Length:>0} text) continue;
                    first??=watch.Elapsed.TotalSeconds;
                    if(part.Name=="content") output.Append(text);
                    tail.Append(text);
                    if(tail.Length>512)tail.Remove(0,tail.Length-512);
                    if(Repeating(tail))return End("loop");
                }
            }
            return End(finish??"incomplete");
        }
        catch(OperationCanceledException) when(!cancel.IsCancellationRequested){return End("timeout");}
        catch(Exception ex) when(ex is HttpRequestException or JsonException or IOException){return End(Oom(ex.Message)?"oom":"transport");}
    }

    internal static int NextLimit(int old,int context,int? input)=>new[]{2048,4096,8192,16384,32768,65536}
        .FirstOrDefault(n=>n>old && n+(input??0)+128<context);
    public static async Task<Report> Run(LocalServer owned,CancellationToken ct,Options? options=null,Action<string>? progress=null)
    {
        var c=owned.Config;
        using var client=new HttpClient(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false}){Timeout=Timeout.InfiniteTimeSpan};
        options??=new();
        var caps=ChatGeneration.For(c);
        var effort=options.Effort!=""?options.Effort:c.ChatOptions?.Effort??caps.Efforts[0];
        var limit=options.Limit!=0 ? options.Limit : options.Suite is "quick" or "smoke" ? 1024 : c.ChatOptions?.Limit??caps.DefaultLimit;
        var settings=new ChatGeneration(limit,effort);
        if(!caps.Accepts(settings))throw new InvalidDataException("Benchmark · output / effort");
        var cases=Cases(options.Suite,c.Context,limit);
        var runs=new List<Measurement>();
        int? min=null;
        using var monitor=CancellationTokenSource.CreateLinkedTokenSource(ct);
        async Task Sample()
        {
            if(c.Device.Id=="cpu") return;
            try
            {
                while(!monitor.IsCancellationRequested)
                {
                    var gpu=(await WorkspaceRuntime.Devices(monitor.Token)).SingleOrDefault(d=>d.Id==c.Device.Id);
                    if(gpu!=null) min=Math.Min(min??int.MaxValue,gpu.Free);
                    await Task.Delay(1000,monitor.Token);
                }
            }
            catch(OperationCanceledException) when(monitor.IsCancellationRequested) {}
            catch(Exception e) when(e is IOException or TimeoutException or System.ComponentModel.Win32Exception) {}
        }
        var sampling=Sample();
        try
        {
            var history=new List<object>();
            bool blocked=false;
            for(int i=options.Suite=="smoke"?0:-1;i<cases.Length;i++)
            {
                ct.ThrowIfCancellationRequested();
                var test=i<0?new Test("warmup","Reply only OK.","OK","text"):cases[i];
                progress?.Invoke($"{i+1}/{cases.Length} · {test.Id}");
                if(!owned.Alive || test.Kind=="image" && !c.WithImages || test.Step>0 && blocked){
                    if(i>=0)runs.Add(new Measurement(i+1,new(false,0,0,false,false),0,null,null,null,
                        !owned.Alive?"stopped":test.Kind=="image"?"unsupported":"blocked"){Id=test.Id,Limit=limit});
                    continue;
                }
                List<object> prior=test.Step>0?history:[];
                var run=await Measure(client,c,i,test,settings,prior,1,ct);
                if(i<0)continue;
                runs.Add(run);
                progress?.Invoke($"{test.Id} · {run.Status} · {run.Seconds:0.0}s");
                if(options.Retry && run.Status=="limit" && NextLimit(limit,c.Context,run.InputTokens) is int next && next>0 && owned.Alive){
                    run=await Measure(client,c,i,test,new(next,effort),prior,2,ct);
                    runs.Add(run);
                }
                if(test.Step>0){
                    blocked=!run.Score.Correct;
                    history.Add(new {role="user",content=test.Prompt});
                    history.Add(new {role="assistant",content=run.Answer});
                }
            }
        }
        finally { monitor.Cancel(); await sampling; }
        string version="",driver="";
        try{
            version=c.Model.Engine switch{
                "Basalt"=>await ComponentUpdates.Installed("ide.basalt.zip",ct),
                "Strata"=>LocalAiKit.TerminalVersion(),
                _=>await ComponentUpdates.BinaryVersion(LocalServer.LlamaExe!,false,ct)};
            if(c.Device.Id!="cpu"){
                var smi=Path.Combine(Environment.SystemDirectory,"nvidia-smi.exe");
                var res=await AudionSystemManager.Core.Exec.RunAsync(smi,["-i",c.Device.Id,"--query-gpu=driver_version","--format=csv,noheader,nounits"],cancel:ct,timeoutMs:10000);
                if(res.Ok)driver=res.Out.Trim();
            }
        }catch(Exception e) when(e is not OperationCanceledException){/* Optional metadata. */}
        return new(c.Model.Id,c.Model.Engine,c.Device.Name,c.Context,effort,c.DFlash,
            !c.WithImages ? "off" : Glimmer.IsStrata(c.Model.Id) ? c.GlimmerVision : "on",
            c.Device.Total-min,min,runs.ToArray()){Suite=options.Suite,Limit=limit,Driver=driver,EngineVersion=version};
    }
}
