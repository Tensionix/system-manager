using AudionSystemManager.Kits;
using AudionSystemManager.Core;
using System.Text.Json;
using static AudionSystemManager.Kits.WorkspacePlan;

internal static class WorkspaceTests
{
    public static async Task Run(Action<string, bool> check)
    {
        void Is(string label, bool ok) => check("workspace: " + label, ok);
        void Reject(string label, Action action)
        {
            try { action(); Is(label, false); }
            catch (Exception e) when (e is InvalidDataException or JsonException or InvalidOperationException) { Is(label, true); }
        }
        var kitRequest=new PortableKit.Request("", "", ["inkling-lora","inkling-local","inkling-2-mini-custom-ista-iq3"], true);
        var shared=PortableKit.Selected(kitRequest).SelectMany(c=>c.Files).DistinctBy(f=>f.File).ToArray();
        Is("kit shares weights and projector",shared.Length==3 && shared.Count(f=>f.File==LocalServer.InkProjector)==1);
        Is("kit Gemma optional MTP",PortableKit.Selected(kitRequest with {Models=["gemma-local"], Mtp=true}).Single().Files.Length==3);
        Is("kit Qwen optional reader",PortableKit.Selected(kitRequest with {Models=["qwen4-strata"],Vision=false}).Single().Files.Length==2 &&
            PortableKit.Selected(kitRequest with {Models=["qwen4-strata"]}).Single().Files.Last().File==LocalServer.QwenProjector);
        Is("kit Qwen requires n-gram",PortableKit.Selected(kitRequest with {Models=["qwen4-strata"]}).Single().Files.Any(f=>f.File.StartsWith("ngram/")));
        Is("kit excludes unrelated engines",PortableKit.Selected(kitRequest with {Models=["inkling-basalt"]}).Single().Files.Length==1);
        Reject("kit invalid MTP",()=>PortableKit.Selected(kitRequest with {Mtp=true}));
        Reject("kit requires models",()=>PortableKit.Selected(kitRequest with {Models=[]}));
        Reject("kit unique models",()=>PortableKit.Selected(kitRequest with {Models=["inkling-lora","inkling-lora"]}));
        Reject("kit unknown model",()=>PortableKit.Selected(kitRequest with {Models=["unknown"]}));
        Reject("kit traversal",()=>PortableKit.Child(Paths.Root,@"Models\..\outside.bin"));
        Reject("kit reserved folder",()=>PortableKit.Target(Path.Combine(Paths.Root,"CON.txt")));
        Reject("kit stream",()=>PortableKit.Child(Paths.Root,"Models/test:extra"));
        Reject("kit destination inside source",()=>PortableKit.Target(Path.Combine(Paths.Root,"kit"),Paths.Root));
        var settings = new Settings();
        Is("Orca exact registry title",WindowsApps.Matches("orca","Orca") && !WindowsApps.Matches("orca","OrcaSlicer"));
        Is("T3 Code Beta versioned title",WindowsApps.Matches("t3code","T3 Code (Beta) 0.1.16"));
        Is("VS Code stable only",WindowsApps.Matches("vscode","Microsoft Visual Studio Code (User)") &&
            !WindowsApps.Matches("vscode","Microsoft Visual Studio Code Insiders"));
        var bbExe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","bb","Uninstall bb.exe");
        var app=new WindowsApps.Entry("bb 0.52.0","0.52.0","",$"\"{bbExe}\" /currentuser",true);
        Is("interactive installer",WindowsApps.Parse("bb",app)?.Path==bbExe);
        Is("never silent",WindowsApps.Parse("bb",app with {Uninstaller=app.Uninstaller+" /S"})==null);
        Is("reject foreign uninstaller",WindowsApps.Parse("bb",app with {Uninstaller="\"C:\\other\\Uninstall bb.exe\""})==null);
        Is("reject mismatched installer scope",WindowsApps.Parse("bb",app with {User=false})==null);
        Is("MSI product id",WindowsApps.Parse("bb",app with {Msi="{c400932b-7002-4c8c-a9e1-9af0c502a8d7}"})?.Arguments.StartsWith("/x {")==true);
        Is("llama build, not semver",ComponentUpdates.LlamaVersion("version: 1.1.1-dev (build 13171, commit 88405c1af)")=="b13171");
        Is("llama legacy build",ComponentUpdates.LlamaVersion("version: 9164 (fd28d01)")=="b9164");
        Is("llama unknown",ComponentUpdates.LlamaVersion("version: 1.1.1-dev")=="");
        Is("llama latest build tag",LlamaUpdate.BuildTag("/ggml-org/llama.cpp/releases/tag/b9999\" /ggml-org/llama.cpp/releases/tag/b10000\"")=="b10000");
        Is("update orange",new ComponentUpdates.Status("ide.basalt.zip","0.7.0","0.7.3").Ink=="UpdateInk");
        Is("current green",new ComponentUpdates.Status("ide.bb","0.52.0","0.52.0.0").Ink=="Run");
        Is("neutral on failed query",new ComponentUpdates.Status("engine.strata","0.1.79","").Ink=="CrumbInk");
        Is("neutral missing",new ComponentUpdates.Status("ide.bb","","0.52.0").Ink=="CrumbInk");
        Reject("prevent downgrade",()=>Kit.RefuseOlder("llama.cpp","b13171","b12977"));
        Reject("missing release digest",()=>IdeKit.GithubAsset("x/y","b3","b3","test.zip","<li><a href=\"/x/y/releases/download/b3/test.zip\"></a></li>"));
        var strataDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Strata");
        var strataRemove=Path.Combine(strataDir,"uninstall.exe");
        var strataApp=new WindowsApps.Entry("Strata","0.2.30",strataDir,'"'+strataRemove+'"',true);
        Is("Strata interactive Desktop uninstall",WindowsApps.Parse("strata-desktop",strataApp)?.Path==strataRemove);
        Is("Strata unquoted uninstall",WindowsApps.Parse("strata-desktop",strataApp with {Uninstaller=strataRemove})?.Path==strataRemove);
        Is("Strata rejects silent deletion",WindowsApps.Parse("strata-desktop",strataApp with {Uninstaller=strataApp.Uninstaller+" /S"})==null);
        Is("Strata rejects arbitrary folder",WindowsApps.Parse("strata-desktop",strataApp with {Uninstaller=@"C:\other\uninstall.exe"})==null);
        Is("No invalid CLI fallback",StrataDesktop.ChooseTerminal(null,Path.Combine(Paths.Root,"not-a-terminal"))==null);
        await StrataRemovalTests.Run(Is);
        var profiles = LocalServer.Catalog;
        using (var snapshot = JsonDocument.Parse("""
            {
                "live":{"state":"generating","tok_s":201.6,"prefill_tok_s_mean":10},
                "requests":[
                    {"finish":"length","decode_tok_s":189.5,"prompt_tokens":35077,"reused":35000,"prompt_ms":20},
                    {"prompt_tokens":5512,"reused":5000,"prompt_ms":64}
                ],
                "hardware":{"gpus":[{"index":1,"temp":80},{"index":0,"temp":48,"util":98,"mem_used":11811160064}]}
            }
            """))
        {
            var sample = BasaltMetrics.Parse(snapshot.RootElement,0);
            Is("Basalt live decode supersedes completed rate", sample is { Decode:201.6, LiveDecode:true, LengthLimit:false });
            Is("prefill excludes cache and skips tiny reads", sample is { Prefill:8000, LivePrefill:false });
            Is("uses GPU index and binary GiB", sample is { Temperature:48, Utilization:98, VramGiB:11 });
            Is("never substitutes another card", BasaltMetrics.Parse(snapshot.RootElement,2).Temperature == null);
        }
        using (var idle = JsonDocument.Parse("""
            {"live":{"state":"idle","tok_s":500},"requests":[{"decode_tok_s":164.6,"finish":"length","prompt_ms":0}]}
            """))
            Is("idle shows last rate and truncation", BasaltMetrics.Parse(idle.RootElement,0)
                is { Decode:164.6, LiveDecode:false, Prefill:null, LengthLimit:true });
        using (var reading = JsonDocument.Parse("""
            {"live":{"state":"reading","prefill_tok_s_mean":4300},"requests":[{"decode_tok_s":null}],
             "hardware":{"gpus":[{"index":0,"util":0,"temp":"unknown","mem_used":-1}]}}
            """))
            Is("live prefill with missing sensors", BasaltMetrics.Parse(reading.RootElement,0)
                is { Decode:null, LivePrefill:true, Prefill:4300, Utilization:0, Temperature:null, VramGiB:null });
        Is("absent metrics do not leak stale values", BasaltMetrics.Parse(default,0)
            is { Decode:null, Prefill:null, Utilization:null, VramGiB:null, Temperature:null });
        Is("server catalog has three engines and unique IDs", profiles.Select(m => m.Engine).Distinct().Count() == 3 &&
            profiles.Select(m => m.Id).Distinct().Count() == profiles.Length);
        var adapter = new Device("GPU-eeeeeeee-1111-2222-3333-444444444444", "NVIDIA", 12000, 11000, 0, true);
        var launch = new LocalServer.Launch(profiles.Single(m => m.Id == "gemma-local"), @"D:\My Models", adapter, 32768, 17321);
        LocalServer.Launch Chat(string id) => launch with { Model=profiles.Single(m=>m.Id==id), Context=65536 };
        Is("memory readings reject impossible capacity",LocalResources.Capacity(4,3)=="—" && LocalResources.Capacity(-1,1)=="—" &&
            LocalResources.Capacity(0,12).EndsWith("GiB") && LocalResources.Capacity(1,0)=="—");
        Is("memory reading available",LocalResources.Ram().EndsWith("GiB"));
        Is("disk empty path",LocalResources.Disk("",[],"Disk")=="Disk —");
        var qs = Chat(LocalServer.QwenId);
        var qv = qs with { Vision=true };
        var qp = Build(new("vscode", [], "local", new(adapter.Id,"qwen-q8","opencode",launch.Folder,65536,17321)));
        var qa = WorkspaceRuntime.StrataArgs(qp, 2,true);
        Is("Qwen Strata native family and GPU",qa.Contains("qwen4-35b-a3b") && qa.Contains("GSQ-RCO-IQ3_XXS") &&
            qa.Contains("65536") && qa.Contains("17321") && qa[Array.IndexOf(qa,"--gpu")+1]=="2" && !qa.Contains("--custom-label"));
        Is("Qwen Strata Vision opt in",qa[Array.IndexOf(qa,"--vision")+1]=="on" &&
            !WorkspaceRuntime.StrataArgs(qp,2).Contains("on") && WorkspaceRuntime.StrataPreset(qp)!=WorkspaceRuntime.StrataPreset(qp,true));
        Is("Qwen DFlash 2 opt in",WorkspaceRuntime.StrataArgs(qp,2,true,true).Contains("dflash2") && !qa.Contains("dflash2"));
        Reject("Qwen missing ngram",()=>WorkspaceRuntime.StrataArgs(qp with { Files=[qp.Files[0]] },0));
        Reject("Qwen wrong ngram",()=>WorkspaceRuntime.StrataArgs(qp with { Files=[qp.Files[0],qp.Files[0]] },0));
        Is("Qwen assets",LocalAgent.Files(qs).Length==2 && LocalAgent.Files(qv).Last().Asset.File==LocalServer.QwenProjector &&
            LocalAgent.Files(qv).Last().Repository=="unsloth/Qwen4-35B-A3B-GGUF");
        var smallRtx=adapter with {Name="RTX 2060",Total=6144,Free=5100,BasaltCompatible=false};
        var middleRtx=smallRtx with {Name="RTX 4070",Total=12288,Free=10200};
        Is("RTX profile large",LocalAgent.PortableAdvice(middleRtx,64,46,x=>!x.Contains("Glimmer")) is {Model:LocalServer.QwenId,Context:65536});
        Is("RTX 20 low VRAM fallback",LocalAgent.PortableAdvice(smallRtx,32,20,_=>true) is {Model:"inkling-local",Context:16384});
        Is("No Qwen without table",LocalAgent.PortableAdvice(middleRtx,64,46,x=>x==LocalServer.QwenMain).Model==null);
        Is("No Qwen with low free RAM",LocalAgent.PortableAdvice(middleRtx,64,24,x=>!x.Contains("Glimmer")).Model=="inkling-local");
        Reject("PLE only for Strata Qwen",()=>(launch with {PleSsd=true}).Validate());
        var filter=new ChatGeneration(4096,ScriptFilter:"ban-cjk");
        var basaltChat=Chat("qwen4-basalt");
        Is("ScriptGuard on Basalt Qwen only",(string)filter.Request(basaltChat,"")["script_filter"]=="ban-cjk" &&
            !new ChatGeneration(4096).Request(qs,"").ContainsKey("script_filter"));
        Reject("No ScriptGuard on Strata",()=>filter.Request(qs,""));
        Reject("No ScriptGuard on Inkling",()=>filter.Request(Chat("inkling-basalt"),""));
        Reject("Guard invalid option",()=>(filter with {ScriptFilter="bogus"}).Request(basaltChat,""));
        var qwBody=new ChatGeneration(32768,"high",16384).Request(qv,"");
        Is("Qwen generation and reasoning",ChatGeneration.For(qs).DefaultLimit==32768 &&
            (int)qwBody["reasoning_budget_tokens"]==16384 && (string)qwBody["reasoning_effort"]=="high" && (int)qwBody["max_tokens"]==32768);
        Is("Qwen Vision must be advertised",LocalServer.HasVision(System.Text.Json.JsonSerializer.SerializeToElement(new {modalities=new {vision=true}})) &&
            !LocalServer.HasVision(System.Text.Json.JsonSerializer.SerializeToElement(new {modalities=new {vision=false}})));
        var readerPlan=System.Text.Json.JsonSerializer.SerializeToElement(new {own_files=true,gb=0.9,parts=new[]{new {kind="mmproj",gb=0.9}}});
        Is("Qwen pinned projector exception only",WorkspaceRuntime.LocalStrataPlan(readerPlan,true) &&
            !WorkspaceRuntime.LocalStrataPlan(readerPlan,false) &&
            !WorkspaceRuntime.LocalStrataPlan(System.Text.Json.JsonSerializer.SerializeToElement(new {own_files=true,gb=0.9,parts=new[]{new {kind="weights",gb=0.9}}}),true) &&
            !WorkspaceRuntime.LocalStrataPlan(System.Text.Json.JsonSerializer.SerializeToElement(new {own_files=false,gb=0.0}),true));
        var q = Chat("qwen4-basalt");
        var ink = Chat("inkling-lora");
        var strataWeb = Chat("inkling-2-mini-custom-sq10");
        var options = new ChatGeneration(16384,"xhigh",12288,true);
        var qbody = options.Request(q,Array.Empty<object>());
        var lbody = options.Request(ink,Array.Empty<object>());
        Is("web request fields", (int)qbody["max_tokens"]==16384 && (string)qbody["reasoning_effort"]=="xhigh" &&
            (int)qbody["reasoning_budget_tokens"]==12288 && qbody.ContainsKey("response_format") &&
            lbody.ContainsKey("chat_template_kwargs") && (int)lbody["reasoning_budget"]==12288);
        Is("web effort capabilities", !ChatGeneration.For(q).Efforts.Contains("medium") &&
            !ChatGeneration.For(launch).Efforts.Contains("xhigh") && !ChatGeneration.For(Chat("gemma-vision")).Budgets);
        Is("web automatic budget omitted",!new ChatGeneration(4096).Request(q,"").ContainsKey("reasoning_budget_tokens"));
        Is("web explicit no budget", (int)new ChatGeneration(4096,Budget:-1).Request(q,"")["reasoning_budget_tokens"]==-1);
        Is("web limits respect context", ChatGeneration.For(q with { Context=2048 }).DefaultLimit==1024 &&
            ChatGeneration.For(q).DefaultLimit==16384 && ChatGeneration.For(q with {Context=131072}).Limits.Contains(65536));
        Reject("web impossible limit",()=>new ChatGeneration(65536).Request(q,""));
        Reject("web invalid budget",()=>new ChatGeneration(4096,Budget:4096).Request(q,""));
        Reject("web invalid effort",()=>options.Request(launch,""));
        Reject("web disabled thinking budget",()=>new ChatGeneration(4096,"off",40).Request(q,""));
        Reject("web unsupported Strata knobs",()=>options.Request(strataWeb,""));
        Is("web Strata plain request",new ChatGeneration(2048).Request(strataWeb,"").Count==4);
        var serverArgs = launch.LlamaArgs();
        string After(string key) => serverArgs[Array.IndexOf(serverArgs, key)+1];
        Is("servers local web / device / context", launch.Api == "http://127.0.0.1:17321/v1" &&
            After("--host") == "127.0.0.1" && After("--port") == "17321" && After("--ctx-size") == "32768" &&
            After("--alias") == launch.Model.Id && After("--model").StartsWith(@"D:\My Models\") &&
            serverArgs.Contains("--offline") && serverArgs.Contains("--webui") && serverArgs.Contains("--no-ui-mcp-proxy"));
        Is("no accidental projection or LoRA", !serverArgs.Contains("--mmproj") && !serverArgs.Contains("--lora"));
        Is("CPU mode is explicit", (launch with { Device=new Device("cpu","CPU") }).LlamaArgs().Contains("none"));
        Is("vision includes matching projection", (launch with { Model=profiles.Single(m=>m.Vision) }).LlamaArgs().Contains("--mmproj"));
        Is("adapter profile uses LoRA", (launch with { Model=profiles.Single(m=>m.Id=="inkling-lora") }).LlamaArgs().Contains("--lora"));
        var rtx = adapter with {Name="NVIDIA GeForce RTX 5070"};
        var older=rtx with {Name="NVIDIA GeForce RTX 4070",BasaltCompatible=false};
        Is("Task IDs",LocalTask.All.Select(x=>x.Id).Distinct().Count()==10);
        foreach(var task in LocalTask.All)
        foreach(var gpu in new[]{rtx,older})
        {
            var id=task.ModelFor(gpu);
            var taskRequest=new LocalAgent.Request(id,gpu.Id,"Models","web",task.Vision,task.Context,DFlash:false);
            var selected=LocalAgent.Batch(taskRequest,[gpu]).Single() with {ChatOptions=task.Chat};
            selected.Validate();
            Is($"Task launch {task.Id} {gpu.Name}", task.Check(gpu,64,false)==null &&
                selected.WithImages==task.Vision && !selected.DFlash && selected.ChatOptions.Limit<selected.Context &&
                (gpu.BasaltCompatible || selected.Model.Engine!="Basalt") && LocalAgent.Files(selected).Length>0);
            var exported=System.Text.Json.JsonSerializer.Serialize(taskRequest with {WebDefaults=task.Chat});
            Is($"Task Web defaults {task.Id} {gpu.Name}",
                System.Text.Json.JsonSerializer.Deserialize<LocalAgent.Request>(exported)?.WebDefaults==task.Chat);
            Is($"Web request {task.Id} {gpu.Name}",(int)task.Chat.Request(selected,new object[0])["max_tokens"]==task.Limit);
        }
        Is("Task safeguards",LocalTask.All.All(t=>t.Check(null,64,true)!=null) &&
            LocalTask.All.Single(t=>t.Id=="analysis").Check(older with {Total=8192},64,false)!=null &&
            LocalTask.All.Single(t=>t.Id=="batch").Check(older,32,true)!=null);
        Is("5070 allocation",LocalAgent.Recommend(rtx,64,true) is {Model:Glimmer.Compact,Context:32768});
        Is("RTX only",LocalAgent.Rank([adapter,older,rtx],64,true).SequenceEqual([rtx,older]));
        Is("4070 Glimmer both modalities",LocalAgent.Recommend(older,64,false).Model==Glimmer.Small &&
            LocalAgent.Recommend(older,64,true).Model==Glimmer.Small);
        Is("Glimmer thresholds",Glimmer.Suggest(older with {Total=11000})==null &&
            Glimmer.Suggest(rtx with {Free=9200})==Glimmer.Small);
        foreach (var m in profiles.Where(m=>Glimmer.Is(m.Id)))
        {
            var c=new LocalServer.Launch(m,@"D:\Models",rtx,8192,8081,true){DFlash=true};
            c.Validate();
            Is("Glimmer Web "+m.Id,ChatGeneration.For(c with {Context=32768}).DefaultLimit==8192 &&
                new ChatGeneration(1024,"medium").Request(c,Array.Empty<object>()).ContainsKey("stream_options"));
            var ru=GlimmerGuide.Describe(m.Id,false);
            var en=GlimmerGuide.Describe(m.Id,true);
            Is("Glimmer captions "+m.Id,ru.Label!=en.Label && ru.Size.EndsWith(" ГБ") && en.Size.EndsWith(" GB") &&
                GlimmerGuide.FromFile(m.File)==m.Id && GlimmerGuide.FromFile(Path.GetFileName(m.File))==m.Id);
            Is("Glimmer assets "+m.Id,LocalAgent.Files(c).Length==(m.Engine=="Strata"?3:1));
            var gp=Build(new("vscode",[],"local",new(rtx.Id,m.Id,"opencode",c.Folder,c.Context)));
            Is("Glimmer plan "+m.Id,gp.Alias==m.Id && gp.Files.Single().Asset.File==m.File);
            if(m.Engine=="Strata")
            {
                Reject("No automatic adoption "+m.Id,()=>WorkspaceRuntime.StrataArgs(gp,0,true,true));
                var a1=Glimmer.ServeArgs(c);
                Is("Glimmer CLI "+m.Id,a1.Contains("--draft") && a1.Contains("cpu") && a1.Contains(m.Id) && !a1.Contains("--drafting"));
            }
        }
        Is("12 GB prefer context",!Glimmer.AutoDraft(Glimmer.Small,older,8192) &&
            !Glimmer.AutoDraft(Glimmer.Compact,rtx,8192));
        Is("Glimmer kit draft + vision",PortableKit.Selected(kitRequest with {Models=[Glimmer.Small],Vision=true,Mtp=true}).Single().Files.Length==3);
        var tasks=LocalBenchmark.Cases("practical",32768,8192);
        var extended=LocalBenchmark.Cases("extended",32768,8192);
        Is("practical cases",tasks.Length==16 && tasks.All(t=>LocalBenchmark.Check(t,t.Expected).Correct));
        Is("extended cases",extended.Length==8 && extended.All(t=>LocalBenchmark.Check(t,t.Expected).Correct));
        Is("no duplicate JSON keys",LocalBenchmark.Check(tasks[0],"""{"ids":[0],"ids":[2,3]}""").InvalidJson);
        Is("Russian narrator",LocalBenchmark.Check(tasks[14],"Я приехала на съёмку и проверяла оба объектива.").Correct &&
            LocalBenchmark.Check(tasks[14],"Я приехала на съёмку и проверила оба объектива.").Correct &&
            LocalBenchmark.Check(tasks[14],"Я приехал на съёмку и проверял оба объектива.").Correct &&
            !LocalBenchmark.Check(tasks[14],"Я приехала на съёмку и проверял оба объектива.").Correct &&
            !LocalBenchmark.Check(tasks[14],"Я приехал на съёмку и проверяла оба объектива.").Correct);
        Is("patch literal space",!LocalBenchmark.Check(extended[1],extended[1].Expected.Replace("newline=''","newline=' '")).Correct);
        Is("no executing proposals",!LocalBenchmark.Check(extended[0],"import os").Correct);
        Is("finish categories",LocalBenchmark.Outcome("length",false)=="limit" &&
            LocalBenchmark.Outcome("oom",false)=="vram" && LocalBenchmark.Outcome("loop",false)=="loop" &&
            LocalBenchmark.Outcome(null,false)=="error" && LocalBenchmark.Outcome("stop",false)=="wrong");
        Is("retry cap",LocalBenchmark.NextLimit(1024,32768,1000)==2048 && LocalBenchmark.NextLimit(1024,2048,500)==0);
        Is("detect loops",LocalBenchmark.Repeating(new(new string('а',256))) &&
            !LocalBenchmark.Repeating(new(new string('а',255))));
        Is("long context memory",LocalTask.All.Single(t=>t.Id=="document-vision").Check(rtx with {Free=8000},64,false)!=null);
        Is("distinct quantization measures",GlimmerGuide.Metric(Glimmer.Compact,true).Contains("Top-1") &&
            GlimmerGuide.Metric(Glimmer.Small,true).Contains("Score"));
        var probe=new LocalBenchmark.Measurement(1,new(false,0,0,false,false),1,0.12,1024,65,"length")
            {Id="limit",Limit=1024,Answer="=1+2"};
        var bookTest=new LocalBenchmark.Report("glimmer","Basalt","RTX",16384,"medium",false,"off",10000,1100,
            [probe,probe with{Attempt=2,Limit=2048,Finish="stop",Score=new(true,0,0,false,false)}]);
        Is("retry results",bookTest.FirstCorrect==0 && bookTest.Correct==1 && bookTest.Total==1);
        var bookFile=Path.Combine(Paths.State,"tests","bench-"+Guid.NewGuid().ToString("N")+".xlsx");
        Directory.CreateDirectory(Path.GetDirectoryName(bookFile)!);
        BenchmarkWorkbook.Save(bookFile,[bookTest]);
        using(var z=System.IO.Compression.ZipFile.OpenRead(bookFile)){
            using var sheet=z.GetEntry("xl/worksheets/sheet2.xml")!.Open();
            var xml=System.Xml.Linq.XDocument.Load(sheet);
            Is("workbook attempts",xml.Descendants().Count(e=>e.Name.LocalName=="row")==4 &&
                !xml.Descendants().Any(e=>e.Name.LocalName=="f") && xml.ToString().Contains("=1+2"));
        }
        var doc0=LocalBenchmark.Documents[0].Expected;
        Is("benchmark grade",LocalBenchmark.Grade(doc0,doc0).Correct &&
            LocalBenchmark.Grade(doc0.Replace("007","024"),doc0) is {Correct:false,Missing:1,Extra:1} &&
            LocalBenchmark.Grade("undefined",doc0).InvalidJson &&
            LocalBenchmark.Grade("[{\"id\":\"01\",\"id\":\"02\"}]",doc0).InvalidJson &&
            !LocalBenchmark.Grade(doc0.Replace("null","0"),doc0).Correct);
        Is("guard memory and small cards",LocalAgent.Recommend(rtx,8,true).Model==null &&
            LocalAgent.Recommend(rtx with {Free=2048},64,false).Model==null &&
            LocalAgent.Recommend(rtx with {Total=8100,Free=6900},32,true).Context==16384);
        var inkVision=launch with {Model=profiles.Single(m=>m.Id=="inkling-lora"),Vision=true};
        var argsVision=inkVision.LlamaArgs();
        Is("Inkling projector plus LoRA",argsVision.Contains("--lora") && argsVision.Contains("--mmproj") &&
            argsVision.Any(x=>x.EndsWith("mmproj-Inkling-2-Mini-BF16.gguf")) && !argsVision.Contains("--reasoning"));
        Reject("no Strata Vision",()=>(launch with {Model=profiles.Last(),Vision=true}).Validate());
        foreach (var m in profiles)
        {
            var c=launch with { Model=m,Vision=m.Engine!="Strata" };
            Is("pinned server assets "+m.Id,LocalAgent.Files(c).First().Asset.File==m.File);
        }
        var request=new LocalAgent.Request("inkling-lora",rtx.Id,launch.Folder,Vision:true,
            Additional:["inkling-local","inkling-2-mini-custom-ista-iq3","gemma-basalt","qwen4-basalt"]);
        var batch=LocalAgent.Batch(request,[rtx]);
        var defaults=LocalAgent.Batch(request with {WebDefaults=new(4096,"medium")},[rtx]);
        Is("primary Web options only",defaults[0].ChatOptions?.Effort=="medium" && defaults.Skip(1).All(c=>c.ChatOptions==null));
        Is("batch shares weights and projector",batch.SelectMany(LocalAgent.Files).DistinctBy(x=>x.Asset.File).Count()==5 &&
            !batch[2].WithImages && batch[0].WithImages && batch[3].WithImages);
        Is("Engine only default",request.Client=="native" && LocalAgent.Clients[0]=="native" &&
            JsonSerializer.Deserialize<LocalAgent.Request>("""{"model":"a","device":"b","folder":"c"}""",Json)?.Client=="native");
        Is("Client choices",LocalAgent.Direct("web") && LocalAgent.Direct("native") && !LocalAgent.Pi("native")
            && LocalAgent.Pi("pi") && LocalAgent.Pi("bb-pi") && LocalAgent.Pi("bb") && !LocalAgent.Pi("opencode"));
        Is("BB separate profiles",BbLocal.Folder(batch,false)==BbLocal.Folder(batch)+"-pi");
        var lean=new LocalAgent.Plan(request with {Client="bb-pi"},[],[],BbLocal.Folder(batch,false),0,"");
        var bbEffects=JsonSerializer.SerializeToElement(lean.Bb,Json);
        Is("BB profile only",!bbEffects.GetProperty("opensDesktop").GetBoolean() && !bbEffects.TryGetProperty("memoryExplorer",out _) && bbEffects.GetProperty("bbWideDisable").GetArrayLength()==0
            && JsonSerializer.Serialize((lean with {Request=request with { Client="bb" }}).Bb,Json).Contains("memory-explorer"));
        var installed=new ComponentCare.Item("ide.bb","test","system","1.2","system");
        var newer=ComponentAudit.Describe(installed,"1.3");
        Is("System update not recycle",newer.CanUpdate && !newer.CanRecycle && newer.Page=="bb");
        Is("Missing source not green",ComponentAudit.Describe(installed,"").State=="unknown");
        Is("Inventory kit protection",!ComponentAudit.Describe(installed with {Protection="kit"},"1.3").CanUpdate);
        Is("Weights require revision",ComponentAudit.Describe(new("model.a","file","model","abc"),"") is { State:"check-revision",CanUpdate:false,CanRecycle:true });
        foreach(var key in ComponentUpdates.Keys)
            Is("Audit route "+key,ComponentAudit.Describe(installed with {Id=key},"1.2") is {State:"current",Page:not null});
        var bb=BbLocal.Profile(batch);
        using var models=JsonDocument.Parse(bb[@"profile\models.json"]);
        var provider=BbLocal.Provider(batch);
        var config=models.RootElement.GetProperty("providers").GetProperty(provider);
        var list=config.GetProperty("models");
        Is("BB loopback and modality",config.GetProperty("baseUrl").GetString()==batch[0].Api &&
            list.GetArrayLength()==batch.Length && list[2].GetProperty("input").GetArrayLength()==1 &&
            list[0].GetProperty("input").GetArrayLength()==2);
        using var settingsBb=JsonDocument.Parse(bb[@"profile\settings.json"]);
        Is("BB all models and default",settingsBb.RootElement.GetProperty("enabledModels").GetArrayLength()==batch.Length &&
            settingsBb.RootElement.GetProperty("defaultModel").GetString()==batch[0].Model.Id);
        Is("BB separate profiles",provider!=BbLocal.Provider([batch[0] with {Port=8484}]) &&
            provider!=BbLocal.Provider(batch.Reverse().ToArray()) && provider==BbLocal.Provider(batch.ToArray()));
        Is("BB scoped launcher",bb["BB Local.cmd"].Contains("PI_CODING_AGENT_DIR") &&
            bb["BB Local.cmd"].Contains(@"%~dp0bin;%PATH%") && bb[@"bin\pi.cmd"].Contains("PI_OFFLINE=1"));
        using var mock=JsonDocument.Parse("""[{"id":"memory","enabled":true,"status":"running","source":"builtin:memory"},{"id":"memory-explorer","enabled":true,"status":"running","source":"git:other"}]""");
        Is("BB rejects unexpected plugins",BbLocal.Running(mock.RootElement,"memory") &&
            !BbLocal.Running(mock.RootElement,"provider-pi") && !BbLocal.Running(mock.RootElement,"memory-explorer"));
        Is("IDE priority",IdeKit.Products.Take(3).Select(x=>x.Id).SequenceEqual(["bb","orca","t3code"]));
        Is("BB commands stay in profile",bb[@"bin\bb.cmd"].Contains("bb-app") && !bb[@"bin\bb.cmd"].Contains("setx"));
        Is("BB recommendation scope",BbPlugins.Catalog.Length==6 && !BbPlugins.Catalog.Single(x=>x.Id=="connect").Installable);
        var genui=BbPlugins.Catalog.Single(x=>x.Id=="genui");
        Is("BB absent plugin",BbPlugins.Check(genui,mock.RootElement).Status=="missing");
        using var pluginMock=JsonDocument.Parse("""[{"id":"genui","source":"git:https://github.com/ComicBit/bb-plugin-genui.git@semver:>=0.1.0","status":"running","enabled":true,"version":"0.3.2"},{"id":"file-manager","source":"git:unrelated","enabled":true,"status":"running"},{"id":"browser-automation","source":"builtin:browser-automation","enabled":false,"status":"stopped"}]""");
        Is("BB community active",BbPlugins.Check(genui,pluginMock.RootElement) is {Status:"running",Version:"0.3.2"});
        Is("BB detect conflicts",BbPlugins.Check(BbPlugins.Catalog.Single(x=>x.Id=="file-manager"),pluginMock.RootElement).Status=="conflict");
        Is("BB disabled plugin",BbPlugins.Check(BbPlugins.Catalog.Single(x=>x.Id=="browser-automation"),pluginMock.RootElement).Status=="disabled");
        Is("BB launcher reject unrelated",!BbLocal.ValidLauncher("other.cmd") && !BbLocal.ValidLauncher(@"\\host\share\BB Local.cmd"));
        var browserScript=BbBrowser.Render("__AUDION_WORKER__", @"D:\AI Models\BB-Local\profile",
            @"D:\AI Models\Models\Clients\playwright-1.66.0\audion-browser.cjs");
        Is("BB browser relative worker",JsonSerializer.Deserialize<string>(browserScript)=="../../Models/Clients/playwright-1.66.0/audion-browser.cjs");
        Is("BB browser managed profile",BbBrowser.Render("__AUDION_WORKER__", @"D:\Models\Clients\bb-audion-test\profile",
            @"D:\Models\Clients\playwright-1.66.0\audion-browser.cjs")==JsonSerializer.Serialize("../../playwright-1.66.0/audion-browser.cjs"));
        var browserCheck=JsonSerializer.Deserialize<BbBrowser.Check>("""{"playwright":"1.66.0","chromium":"160.0.8195.19"}""",Json);
        Is("BB browser probe", browserCheck?.Playwright==BbBrowser.Version && browserCheck.Chromium.StartsWith("160."));
        Reject("duplicate batch",()=>LocalAgent.Batch(request with {Additional=["inkling-lora"]},[rtx]));
        Reject("incompatible second engine",()=>LocalAgent.Batch(request,[older]));
        var image="data:image/png;base64,iVBORw0KGgo=";
        Is("vision accepts local image",LocalChat.Valid([new("check",image)],true));
        Is("no remote images, assistant images or disabled images", !LocalChat.Valid([new("check","https://example.org/a.png")],true)
            && !LocalChat.Valid([new("a"),new("b",image),new("c")],true) && !LocalChat.Valid([new("a",image)],false));
        Is("OpenCode supports image only on request",LocalAiKit.OpenCodeConfig(new Uri(launch.Api),"local",false,vision:true).Contains("\"image\"")
            && !LocalAiKit.OpenCodeConfig(new Uri(launch.Api),"local",false).Contains("\"image\""));
        Reject("invalid server port", () => (launch with { Port=65536 }).Validate());
        Reject("invalid context", () => (launch with { Context=0 }).Validate());
        Is("large presets and custom context", ContextWindows.TakeLast(3).SequenceEqual([262144,524288,1048576])
            && ValidContext(1000000));
        foreach (var size in new[] { 262144, 524288, 1048576 })
        {
            var args = (launch with { Context=size }).LlamaArgs();
            Is("llama.cpp context " + size, args[Array.IndexOf(args,"--ctx-size")+1] == size.ToString());
        }
        foreach (var size in new[] { 2047, 1048577, int.MaxValue })
        {
            Reject("server context " + size, () => (launch with { Context=size }).Validate());
            Reject("Strata context " + size, () => LocalAiKit.ModelArgs(LocalAiKit.Models[1],launch.Folder,8081,size));
            Reject("OpenCode context " + size, () => LocalAiKit.OpenCodeConfig(new Uri(launch.Api),"local",false,context:size));
        }
        Reject("Basalt requires compatible GPU", () => (launch with { Model=profiles.Single(m=>m.Id=="inkling-basalt"), Device=adapter with { BasaltCompatible=false } }).Validate());
        Reject("arbitrary server file rejected", () => (launch with { Model=launch.Model with { File=@"..\outside.gguf" } }).Validate());
        foreach (var m in profiles.Where(m=>m.Engine=="Strata"))
        {
            var plan = Build(new("vscode", [], "local", new(adapter.Id,m.Preset!,"opencode",launch.Folder,launch.Context,launch.Port)));
            Is("Strata plan matches server " + m.Id, plan.Alias==m.Id && plan.Files.Select(f=>f.Asset.File).SequenceEqual(new[]{m.File,m.Extra}.OfType<string>()));
        }
        using (var busy = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,0))
        {
            busy.Start();
            bool blocked=false;
            try { LocalServer.CheckPort(((System.Net.IPEndPoint)busy.LocalEndpoint).Port); }
            catch(IOException) { blocked=true; }
            Is("occupied listener rejected and preserved",blocked && busy.Server.IsBound);
        }
        settings.Folders["strata.models"] = @"D:\Legacy";
        Is("legacy model folder", settings.ModelPath("desktop") == @"D:\Legacy");
        settings.Folders[Settings.ModelKey("desktop")] = @"E:\Test Models";
        Is("portable settings isolate model folders", settings.ModelPath("DESKTOP") == @"E:\Test Models" &&
            settings.ModelPath("notebook") == "");
        settings.Folders[Settings.ModelKey("notebook")] = @"F:\Models";
        Is("two locations", settings.ModelPath("desktop") != settings.ModelPath("notebook"));
        var no = new Request("bb", [], "");
        var off = Build(no);
        Is("no local inference skips storage, devices, engines and models", off.Files.Length == 0 &&
            off.Steps.SequenceEqual(["ide:bb"]) && await WorkspaceRuntime.Missing(off, default) == 0);
        var a = "GPU-" + Guid.NewGuid().ToString("D");
        var b = "GPU-" + Guid.NewGuid().ToString("D");
        var cards = WorkspaceRuntime.ParseDevices($"0, {a}, Same GPU, 12000, 5600\n3, {b}, Same GPU, 12000, 6000\ninvalid");
        Is("equal GPU names have different UUIDs", cards.Length == 2 && cards[1].Index == 3 && cards[1].Free == 6000 && cards[0].Id != cards[1].Id);
        var mixed = WorkspaceRuntime.ParseDevices($"0, {a}, Ada, 12000, 5600, 8.9, 610.88\n1, {b}, Blackwell, 12000, 5600, 12.0, 610.88");
        Is("choose Basalt on supported device only", !mixed[0].BasaltCompatible && mixed[1].BasaltCompatible &&
            !BasaltKit.Compatible("12.0", "579.9") && !cards[0].BasaltCompatible);
        foreach (var family in new[] { "inkling", "qwen4" })
            Is("select native Basalt " + family, Options(family, Harnesses(family)[0], false, true)[0].Engine == "Basalt" &&
                Options(family, Harnesses(family)[0], false)[0].Engine == "Strata");
        var local = new Local(a, "llama-merged", "codex", @"D:\Test Models");
        var r = new Request("vscode", ["codex", "grok"], "codex", local);
        var p = Build(r);
        Is("Codex merged, high, exactly one file", p.Effort == "high" && p.Bytes == 27820099264 && p.Files.Length == 1 &&
            !WorkspaceRuntime.LlamaArgs(p).Contains("--lora") && p.Endpoint == "http://127.0.0.1:8080/v1/responses");
        var other = Build(r with { Ide = "bb", Leader = "grok" });
        Is("changing IDE recalculates routes and keeps login unique", other.Routes[0].Status is "vendor-cli" or "check" &&
            other.Routes.Count(x => x.Agent == "codex") == 1 && other.Hash != p.Hash && other.Profile.Leader == "grok");
        var t3=Build(r with {Ide="t3code"});
        Is("T3 Grok sign-in stays in T3",!t3.Steps.Contains("cli:grok") && t3.Routes.Single(x=>x.Agent=="grok").Auth.Contains("SDK"));
        Is("Vendor route freshness",Resolve("bb","grok",new DateTime(2026,12,24)).Status=="vendor-acp" &&
            Resolve("t3code","codex",new DateTime(2026,12,24)).Status=="listed" && Resolve("bb","grok",new DateTime(2028,1,1)).Status=="check");
        var solo = Build(r with { Cloud = [], Leader = "local" });
        Is("local only has no cloud fallback", solo.Routes.Length == 0 && solo.Steps.All(x => !x.StartsWith("cli:")));
        Is("no GPU rebinding", p.Hash != Build(r with { Local = local with { Device = b } }).Hash);
        Is("remove Grok", Build(r with { Cloud = ["codex"] }).Routes.Length == 1);
        Is("Codex template is local", WorkspaceRuntime.Client(p).Contains("requires_openai_auth = false") &&
            WorkspaceRuntime.Client(p).Contains("127.0.0.1") && !WorkspaceRuntime.Client(p).Contains("api_key"));
        Is("same serialized plan", p.Hash == Build(JsonSerializer.Deserialize<Request>(JsonSerializer.Serialize(r, Json), Json)!).Hash);
        Reject("duplicate login", () => Build(r with { Cloud = ["codex", "codex"] }));
        Reject("missing leader", () => Build(r with { Leader = "" }));
        Reject("no shell fields", () => JsonSerializer.Deserialize<Request>("""{"ide":"bb","cloud":[],"leader":"","command":"x"}""", Json));
        Reject("invalid port", () => Build(r with { Local = local with { Port = 0 } }));
        Reject("no remote folder", () => Build(r with { Local = local with { Folder = @"\\server\data" } }));
        Reject("no unknown GPU", () => Build(r with { Local = local with { Device = "first" } }));
        Reject("model outside root", () => WorkspaceRuntime.Validate(p.Files[0] with { Asset = p.Files[0].Asset with { File = "../other.gguf" } }));
        Reject("no imaginary merged OpenCode", () => Build(r with { Local = local with { Harness = "opencode" } }));
        foreach (var preset in Presets)
        {
            var hs = Harnesses(preset.Family).Where(h => Supports(preset, h)).ToArray();
            Is(preset.Id + " harness count", hs.Length == (preset.Mode == "merged" ? 4 : 6));
            foreach (var h in hs)
            {
                var profile = Build(r with { Local = local with { Harness = h.Id, Preset = preset.Id } });
                var count = preset.Engine == "Basalt" ? 1 : preset.Mode switch { "native" => 0, "lora" or "iq3" or "q8" or "bf16" or "draft" => 2, _ => 1 };
                Is($"{preset.Id} / {h.Id}", profile.Files.Length == count && profile.Endpoint!.EndsWith(h.ApiPath) &&
                    (preset.Family != "qwen4" || preset.Engine == "Basalt" || profile.Files.Count(f => f.Asset.File.StartsWith("ngram/")) == 1));
                if (preset.Engine == "llama.cpp")
                    Is("single LoRA " + h.Id, WorkspaceRuntime.LlamaArgs(profile).Count(x => x == "--lora") == count - 1);
                else Reject("do not silently switch engine", () => WorkspaceRuntime.LlamaArgs(profile));
            }
        }
        Is("Inkling GPU default", Harnesses("inkling").All(h => Options("inkling", h, false)[0].Id == "strata-iq3"));
        Is("CPU stays on llama.cpp", Harnesses("inkling").All(h => Options("inkling", h, true).All(x => x.Engine == "llama.cpp")));
        Is("16K defaults", local.Context == 16384 && BasaltKit.Models[0].Context == local.Context && LocalAiKit.Models[0].Id == "ista-iq3");
        var q4 = Build(r with { Local = local with { Preset = "basalt-qwen4" } });
        Is("Qwen4 native pack", q4.Files.Single().Asset.Bytes == 34384266513L && q4.Alias == "qwen4-basalt" &&
            BasaltKit.Models.Any(x => x.File == Path.GetFileName(q4.Files[0].Asset.File)));
        foreach (var size in new[] { 1048577, int.MaxValue })
            Reject("oversize window " + size, () => Build(r with { Local = local with { Context = size } }));
        foreach (var size in ContextWindows.Append(24576).Append(200000))
        {
            var profile = Build(r with { Local = local with { Preset = "strata-iq3", Context = size } });
            var quick = LocalAiKit.ModelArgs(LocalAiKit.Models[0], local.Folder, 8080, size);
            var args = WorkspaceRuntime.StrataArgs(profile, 0);
            Is("IQ3_S default no draft " + size, new[] { quick, args }.All(line =>
                line[Array.IndexOf(line, "--drafting") + 1] == "off" &&
                line[Array.IndexOf(line, "--context") + 1] == size.ToString() &&
                line.Contains(Path.Combine(local.Folder, InklingIq3.Asset.File))) &&
                WorkspaceRuntime.Client(profile).Contains("model_context_window = " + size));
        }
        var bare = Build(r with { Local = local with { Preset = "llama-iq3-base" } });
        var adapted = Build(r with { Local = local with { Preset = "llama-iq3" } });
        Is("IQ3_S comparison shares one base", bare.Files.Single() == adapted.Files[0] && bare.Files[0] == InklingIq3 &&
            bare.Alias == adapted.Alias && adapted.Files[1].Asset.Bytes == 26752000);
        var bareArgs = WorkspaceRuntime.LlamaArgs(bare);
        var adapterArgs = WorkspaceRuntime.LlamaArgs(adapted).ToList();
        var overlay = adapterArgs.IndexOf("--lora");
        Is("only Codex LoRA changes", overlay >= 0 && adapterArgs[overlay+1].EndsWith("codex-adapted-lora-F16.gguf") &&
            bareArgs.SequenceEqual(adapterArgs.Take(overlay).Concat(adapterArgs.Skip(overlay + 2))));
        var strata = Build(r with { Local = local with { Preset = "strata-merged" } });
        var small = Build(r with { Local = local with { Preset = "strata-sq10" } });
        Is("Strata SQ-10 uses the pinned local pack", WorkspaceRuntime.StrataArgs(small, 0).Contains("--model-path") &&
            small.Files.Single().Asset.File == "Inkling-2-Mini-SQ-10.strata" && small.Bytes == 10471526400L);
        var light = Build(r with { Local = local with { Preset = "strata-iq3-dflash" } });
        Is("draft is a sidecar, no LoRA", light.Files[0].Asset.Bytes == 11425259648L &&
            light.Files[1].Asset.File == "dflash2.safetensors" && ModelLibrary.Pinned(light.Files[1]).Remote == "model.safetensors" &&
            WorkspaceRuntime.StrataArgs(light, 0).Contains("dflash2") && !WorkspaceRuntime.StrataArgs(light, 0).Contains("--lora"));
        var custom = WorkspaceRuntime.StrataArgs(strata, 2);
        Is("Strata selects custom file on device 2 without overlay", custom.Contains("--model-path") && custom.Contains("2") &&
            !custom.Contains("--lora") && strata.Alias == "inkling-2-mini-custom-inkling-codex");
        var mag = Build(r with { Local = local with { Preset = "magnitude", Port = 10100, ModelId = "local:inkling:test" } });
        Is("Magnitude ID and port", mag.Alias == "local:inkling:test" && WorkspaceRuntime.Client(mag).Contains("10100/inference/v1"));
        Reject("no model ID for other presets", () => Build(r with { Local = local with { ModelId = "wrong" } }));
        Reject("no config injection", () => Build(r with { Local = local with { Preset = "magnitude", ModelId = "a\\bad" } }));
        var library = ModelLibrary.Known();
        Is("deduplicated model library", library.Select(x => x.Asset.Sha256).Distinct().Count() == library.Length &&
            library.Count(x => x.Asset.File.Contains("lora-F16")) == 6 &&
            library.Count(x => x.Asset.File.StartsWith("ngram/")) == 2);
        Is("Basalt local folder is not in URL", library.Count(x => x.Remote.EndsWith(".basalt") && !x.Remote.Contains("/")) == 8);
        Is("Hub URL normalization", ModelLibrary.Repository("https://huggingface.co/test/source/") == "test/source");
        Reject("reject external host", () => ModelLibrary.Repository("https://example.com/repo/file"));
        Reject("reject traversal", () => ModelLibrary.Repository("../share"));
        Reject("reject device", () => ModelLibrary.Repository("test/con"));
        var hub = JsonSerializer.Serialize(new { sha = new string('d',40),
            siblings = new [] {"a.gguf", "folder/b.basalt", "untrusted.exe", "a.ps1", "a.exe.gguf:payload",
                "../outside.gguf", "NUL.gguf", "CON.ext.gguf", "a/b\\c.gguf", "folder/nohash.gguf" }
                .Select(n => new { rfilename=n, size=6, lfs=new { sha256 = n.Contains("nohash") ? "" : new string('f',64) } }) });
        var parsed = ModelLibrary.Parse("test/source", hub);
        Is("allow only pinned weights", parsed.Length == 2 && parsed[1].Url ==
            "https://huggingface.co/test/source/resolve/" + new string('d',40) + "/folder/b.basalt");
        Reject("refuse mutable revisions", () => ModelLibrary.Parse("test/source", hub.Replace(new string('d',40),"main")));
        var target = Path.Combine(Paths.Root, "test.gguf");
        var bytes = "abcdef"u8.ToArray();
        var spec = new FileSpec("test.gguf", bytes.Length, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)));
        var part = WorkspaceDownload.Partial(target, spec);
        File.WriteAllBytes(part, bytes[..3]);
        using var http = new HttpClient(new Ranges());
        await WorkspaceDownload.Fetch(http, "https://fixture.test/test", target, spec, _ => { }, default);
        Is("resume from byte 3, publish only verified file", File.ReadAllBytes(target).SequenceEqual(bytes) && !File.Exists(part));
        File.WriteAllBytes(part, "wrong!"u8.ToArray());
        try { await WorkspaceDownload.Fetch(http, "https://fixture.test/test", target, spec, _ => { }, default); Is("corrupt partial", false); }
        catch (IOException) { Is("mismatch preserved original", File.ReadAllBytes(target).SequenceEqual(bytes)); }
        Is("corrupt partial quarantined", !File.Exists(part) &&
            Directory.GetFiles(Paths.Root, Path.GetFileName(part) + ".*.invalid").Any(f => File.ReadAllText(f) == "wrong!"));
        var next = Path.Combine(Paths.Root, "retry.gguf");
        var prefix = WorkspaceDownload.Partial(next, spec);
        File.WriteAllBytes(prefix, bytes[..3]);
        foreach (var mode in new[] { "full response", "wrong offset", "wrong total" })
        {
            using var invalid = new HttpClient(new Ranges(mode));
            try { await WorkspaceDownload.Fetch(invalid, "https://fixture.test/test", next, spec, _ => { }, default); Is(mode, false); }
            catch (InvalidDataException)
            {
                Is(mode + " keeps prefix only", File.ReadAllBytes(prefix).SequenceEqual(bytes[..3]) && !File.Exists(next));
            }
        }
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try { await WorkspaceDownload.Fetch(http, "https://fixture.test/test", next, spec, _ => { }, cancelled.Token); Is("cancel", false); }
        catch (OperationCanceledException)
        {
            Is("cancel keeps prefix only", File.ReadAllBytes(prefix).SequenceEqual(bytes[..3]) && !File.Exists(next));
        }
        File.WriteAllBytes(prefix, "toolong"u8.ToArray());
        try { WorkspaceDownload.Existing(next, spec); Is("oversized part", false); }
        catch (IOException) { Is("oversized part preserved", File.ReadAllText(prefix) == "toolong"); }
        File.WriteAllBytes(prefix, bytes);
        await WorkspaceDownload.Fetch(http, "https://fixture.test/test", next, spec, _ => { }, default);
        Is("complete partial finalized offline", File.ReadAllBytes(next).SequenceEqual(bytes) && !File.Exists(prefix));
        var path = Path.Combine(Paths.Root, "request.json");
        File.WriteAllText(path, JsonSerializer.Serialize(r, Json));
        Is("stale prepare rejected before file or network access", await WorkspaceCli.Run(["prepare", path, other.Hash]) == 2);
    }

    sealed class Ranges(string mode = "valid") : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            if (req.Headers.Range?.ToString() != "bytes=3-5") throw new InvalidOperationException("Incorrect range");
            ct.ThrowIfCancellationRequested();
            var response = new HttpResponseMessage(mode == "full response" ? System.Net.HttpStatusCode.OK : System.Net.HttpStatusCode.PartialContent)
                { Content = new ByteArrayContent("def"u8.ToArray()) };
            response.Content.Headers.ContentRange = new System.Net.Http.Headers.ContentRangeHeaderValue(mode == "wrong offset" ? 2 : 3, 5, mode == "wrong total" ? 7 : 6);
            return Task.FromResult(response);
        }
    }
}
