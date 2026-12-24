using System.Text.Json;
using static AudionSystemManager.Kits.WorkspacePlan;
using static AudionSystemManager.Kits.WorkspaceRuntime;

namespace AudionSystemManager.Core;

internal static class WorkspaceCli
{
    public static async Task<int> Run(string[] args)
    {
        static void Print(object value) => Console.WriteLine(JsonSerializer.Serialize(value, Json));
        using var cancel = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); };
        var ct = cancel.Token;
        try
        {
            if(args is ["kit-smoke",var useImages,..var modelIds] && modelIds.Length>0 && useImages is "on" or "off")
            {
                var parent=Directory.GetParent(Paths.Root)?.FullName ?? throw new InvalidDataException("Kit root");
                if((!File.Exists(Path.Combine(parent,"KIT.sha256")) && !File.Exists(Path.Combine(parent,"BASE-runtime.sha256"))) ||
                   !Path.GetFileName(Paths.Root).Equals("Audion Dev Manager",StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Run the packaged application");
                // Run only this installed copy, never an executable selected by a JSON path.
                var probes=await Kits.PortableKit.TestEngines(parent,modelIds,useImages=="on",ct);
                Print(probes);
                return probes.All(p=>p.Status=="ok") ? 0 : 1;
            }
            if(args is ["benchmark-xlsx",var xlsx,.. var paths] && paths.Length is >0 and <=100)
            {
                if(File.Exists(xlsx))throw new IOException("Choose a new XLSX file");
                var reports=paths.Select(p=>{
                    if(!Path.GetExtension(p).Equals(".json",StringComparison.OrdinalIgnoreCase) || new FileInfo(p).Length>1048576)
                        throw new InvalidDataException("Expected benchmark JSON");
                    var r=JsonSerializer.Deserialize<Kits.LocalBenchmark.Report>(File.ReadAllText(p),Json);
                    return r?.Runs is {Length:>0 and <=64} ? r : throw new InvalidDataException("Invalid report");
                }).ToArray();
                Kits.BenchmarkWorkbook.Save(xlsx,reports,Lang.Code=="en");
                Print(new {exported=reports.Length});
                return 0;
            }
            if(args is ["local-benchmark",var testId,var folder,var gpuIndex,var ctx,var visionFlag,var suite,var output,var level,var retry,..var flags])
            {
                if(flags is not ([] or ["--draft"]) || !int.TryParse(ctx,out var size) ||
                   !int.TryParse(output,out var cap) || cap<0 || visionFlag is not ("on" or "off") ||
                   retry is not ("retry" or "once") || suite is not ("quick" or "practical" or "extended" or "smoke"))
                    throw new InvalidDataException("Local benchmark arguments");
                var cards=await Devices(ct);
                var card=cards.Single(x=>x.Id==gpuIndex || x.Index.ToString()==gpuIndex);
                var selected=Kits.LocalAgent.Select(new(testId,card.Id,Kits.LocalAiStorage.ModelDirectory(folder),"web",
                    visionFlag=="on",size,18081,DFlash:flags.Length!=0),cards);
                if(flags.Length!=0 && !Kits.Glimmer.Is(testId))throw new InvalidDataException("DFlash 2 · Glimmer");
                if(!Kits.ChatGeneration.For(selected).Accepts(new(cap==0?1024:cap,level)))throw new InvalidDataException("Limit or effort incompatible with this profile");
                await using var testServer=new Kits.LocalServer(selected);
                await testServer.StartAsync(ct);
                var result=await Kits.LocalBenchmark.Run(testServer,ct,new(suite,cap,level,retry=="retry"),suite=="smoke"?null:Console.Error.WriteLine);
                Print(result);
                return 0;
            }
            if(args is ["glimmer-benchmark",var id,var rootPath,var gpuId,var window,var mode])
            {
                if (!Kits.Glimmer.Is(id) || !int.TryParse(window,out var context) || context is <8192 or >131072 ||
                    mode is not ("on" or "off")) throw new InvalidDataException("Glimmer benchmark");
                var request=new Kits.LocalAgent.Request(id,gpuId,Kits.LocalAiStorage.ModelDirectory(rootPath),"web",
                    false,context,8081,DFlash:mode=="on");
                var config=Kits.LocalAgent.Select(request,await Devices(ct));
                await using var runner=new Kits.LocalServer(config);
                await runner.StartAsync(ct);
                Print(await Kits.LocalBenchmark.Run(runner,ct));
                return 0;
            }
            if(args is ["component-versions"] or ["component-versions","--refresh"])
            {
                var results=await Task.WhenAll(Kits.ComponentUpdates.Keys.Select(async key=>{
                    string have="",latest="",error="";
                    try
                    {
                        have=await Kits.ComponentUpdates.Installed(key,ct);
                        if(args.Length==2)
                        {
                            await Kits.ComponentUpdates.Check(key,ct);
                            latest=Versions.Of(key);
                        }
                        else latest=(await Kits.ComponentUpdates.LatestAsync(key,ct))?.Version ?? "";
                    }
                    catch(Exception ex){error=ex.Message;}
                    return new {key,have,latest,update=Versions.Newer(have,latest),error};
                }));
                Print(results);
                return 0;
            }
            string Folder(int n)=>args.Length>n?args[n]:Settings.Load().ModelPath(Environment.MachineName);
            if(args is ["component-audit"] or ["component-audit",_] or ["component-audit","--refresh",_])
            {
                bool refresh=args.Length>1 && args[1]=="--refresh";
                if(!refresh && args.Length==2 && args[1].StartsWith("--")) return 2;
                var rows=await Kits.ComponentAudit.Inspect(Folder(refresh?2:1),refresh,ct);
                Print(new {refresh,updates=rows.Count(x=>x.CanUpdate),unknown=rows.Count(x=>x.State=="unknown"),rows});
                return 0;
            }
            if(args is ["component-list"] or ["component-list",_])
            {
                await Kits.ComponentUpdates.Scan();
                Print(Kits.ComponentCare.List(Folder(1))); return 0;
            }
            if(args is ["component-remove-plan",_,..] && args.Length<=3)
            {
                await Kits.ComponentUpdates.Scan();
                Print(Kits.ComponentCare.Review(args[1],Folder(2),ct)); return 0;
            }
            if(args is ["component-remove",_,_,"--confirm",..] && args.Length<=5)
            {
                Print(Kits.ComponentCare.Remove(args[1],Folder(4),args[2],ct)); return 0;
            }
            if(args is ["model-update-plan",_,..] && args.Length<=3)
            {
                Print(await Kits.ComponentCare.UpdateModel(args[1],Folder(2),null,(_,_,_)=>{},ct)); return 0;
            }
            if(args is ["model-update",_,_,"--confirm",..] && args.Length<=5)
            {
                Print(await Kits.ComponentCare.UpdateModel(args[1],Folder(4),args[2],(_,_,_)=>{},ct)); return 0;
            }
            if(args is ["component-repair","engine.llama.cuda13","--confirm"] && File.Exists(Kits.LlamaUpdate.Exe))
            {
                await Kits.LlamaUpdate.Update((_,_,_)=>{},_=>{},ct,repair:true);
                Print(new {version=await Kits.ComponentUpdates.Installed("engine.llama.cuda13",ct)});return 0;
            }
            if(args is ["component-repair","engine.strata","--confirm"])
            {
                await Kits.LocalAiKit.InstallTerminalAsync((_,_,_)=>{},ct);
                Print(new {version=Kits.LocalAiKit.TerminalVersion()});return 0;
            }
            if(args is ["component-repair","ide.basalt.zip","--confirm"])
            {
                await Kits.BasaltKit.InstallAsync(Settings.Load(),(_,_,_)=>{},_=>{},ct);
                Print(new {ready=Kits.BasaltKit.Ready});
                return 0;
            }
            if(args is ["component-update",var keyToUpdate,var expectedVersion,"--confirm"])
            {
                var version=await Kits.ComponentUpdates.Upgrade(keyToUpdate,expectedVersion,Settings.Load(),(_,_,_)=>{},_=>{},ct);
                Print(new { key=keyToUpdate,version });
                return 0;
            }
            if(args is ["app-removal-plan"])
            {
                Print(Kits.IdeKit.Products.Select(a=>a.Id).Concat(["vscode","strata-desktop","lemonade"])
                    .Select(id=>new {id,file=Kits.WindowsApps.Target(id)?.Path}));
                return 0;
            }
            if (args is ["bb-browser-remove-plan",_,_] or ["bb-browser-remove",_,_,_])
            {
                var removal=Kits.BbBrowser.RemovalPlan(args[1],args[2]);
                if(args.Length==3) { Print(removal); return 0; }
                if(args[3]!=removal.Hash) throw new InvalidDataException("Plan changed");
                Kits.BbBrowser.Remove(removal);
                Print(new {removed=true,retainedSharedRuntime=removal.Shared});
                return 0;
            }
            if (args is ["bb-browser-plan",_,_] or ["bb-browser-check",_,_] or ["bb-browser-check",_,_,"--visible"] or ["bb-browser-install",_,_,"--confirm"])
            {
                var browser=Kits.BbBrowser.Inspect(args[1],args[2]);
                if (args[0]=="bb-browser-plan") Print(browser);
                else Print(await Kits.BbBrowser.Run(browser,args[0]=="bb-browser-install",ct,args[^1]=="--visible"));
                return 0;
            }
            if (args is ["bb-plugins"])
            {
                Print(new {plugins=Kits.BbPlugins.Catalog,states=await Kits.BbPlugins.List(ct)});
                return 0;
            }
            if (args is ["bb-plugin-install",var plugin,"--confirm"])
            {
                Print(await Kits.BbPlugins.Install(plugin,ct));
                return 0;
            }
            if (args is ["agent-recommend"] or ["agent-recommend","vision"])
            {
                var ram=Kits.LocalAgent.RamGiB;
                var vision=args.Length==2;
                var cards=Kits.LocalAgent.Rank(await Devices(ct),ram,vision);
                Print(new {ramGiB=ram,vision,devices=cards.Select(d=>new {device=d,tasks=Kits.LocalTask.All.Where(t=>t.Check(d,ram,false)==null).Select(t=>new {t.Id,model=t.ModelFor(d)}),recommendation=Kits.LocalAgent.Recommend(d,ram,vision)})});
                return 0;
            }
            if (args is ["agent-catalog"])
            {
                Print(new {defaultClient=Kits.LocalAgent.DefaultClient,clients=Kits.LocalAgent.Clients, tasks=Kits.LocalTask.All, models=Kits.LocalServer.Catalog.Select(m=>new {
                    m.Id,m.Engine,m.Title,guide=Kits.Glimmer.Is(m.Id) ? Kits.GlimmerGuide.Describe(m.Id,false) : null,vision=m.SupportsVision,requiredVision=m.Vision,
                    dFlash=Kits.Glimmer.Is(m.Id), draft=Kits.Glimmer.IsStrata(m.Id) ? Kits.Glimmer.Get("draft").Artifact.Asset : null,
                    assets=Kits.LocalAgent.Files(new(m,"",new Device("cpu","CPU"),DefaultContext,8081)).Select(f=>f.Asset),
                    withVision=Kits.LocalAgent.Files(new(m,"",new Device("cpu","CPU"),DefaultContext,8081,m.SupportsVision)).Select(f=>f.Asset)})});
                return 0;
            }
            if (args is ["files"]) { Print(Kits.ModelLibrary.Known()); return 0; }
            if (args is ["source", var repo]) { Print(await Kits.ModelLibrary.Query(repo, ct)); return 0; }
            if (args is ["catalog"]) { Print(Catalog()); return 0; }
            if (args is ["inventory"]) { Print(new { devices = await Devices(ct),
                folder = (await Kits.LocalAiStorage.SuggestAsync(ct))?.Folder }); return 0; }
            if (args is ["kit-catalog"])
            {
                Print(new { choices=Kits.PortableKit.Catalog(), projectors=Kits.PortableKit.Catalog(true)
                    .Where(c=>c.Engine=="llama.cpp" || c.Id=="qwen4-strata" || Kits.Glimmer.IsStrata(c.Id)).ToDictionary(c=>c.Id,c=>c.Files.Last()), mtp=Kits.PortableKit.Mtp, glimmerDraft=Kits.Glimmer.Get("draft").Artifact.Asset });
                return 0;
            }
            if (args is ["kit-bb"])
            {
                var parent=Directory.GetParent(Paths.Root)!.FullName;
                if(!File.Exists(Path.Combine(parent,"KIT.sha256")) || Kits.BbLocal.Active || !Kits.BbLocal.Installed)
                    throw new InvalidDataException("Close BB and prepare the local profile from this kit");
                Exec.Open(Kits.BbLocal.KitLauncher(Settings.Load(),Path.Combine(parent,"Models")));
                return 0;
            }
            if (args is ["kit-profile",_] or ["kit-profile",_,_])
            {
                var parent=Directory.GetParent(Paths.Root)!.FullName;
                if(!File.Exists(Path.Combine(parent,"KIT.sha256")) || !Kits.LocalAgent.Clients.Contains(args[1]))
                    throw new InvalidDataException("Run from a verified kit, specifying a local client");
                var cards=(await Devices(ct)).Where(Kits.LocalAgent.IsRtx).ToArray();
                var card=args.Length==3 && int.TryParse(args[2],out var index) ? cards.SingleOrDefault(x=>x.Index==index)
                    : args.Length==2 && cards.Length==1 ? cards[0] : null;
                if(card==null) throw new InvalidDataException("Select RTX by index: kit-profile native INDEX");
                var profile=Kits.LocalAgent.PortableProfile(Path.Combine(parent,"Models"),card,args[1]);
                var reviewed=await Kits.LocalAgent.Inspect(profile,Settings.Load(),ct);
                if(reviewed.DownloadBytes!=0 || reviewed.Install.Any(x=>x is "Strata Terminal" or "llama.cpp (WinGet)"))
                    throw new InvalidDataException("Incomplete portable kit · check Verify.cmd");
                Print(profile);
                return 0;
            }
            if (args is ["kit-verify"])
            {
                var root=Directory.GetParent(Paths.Root)!.FullName;
                Print(new { verified=await Kits.PortableKit.Verify(root,ct) });
                return 0;
            }
            if (args.Length is not (2 or 3) && args is not ["agent-serve",_,_,"--ple-ssd"]) return 2;
            var file = new FileInfo(args[1]);
            if (file.Length > 65536) throw new InvalidDataException("Oversize profile");
            if (args is ["kit-plan",_] or ["kit-build",_,_])
            {
                var r=JsonSerializer.Deserialize<Kits.PortableKit.Request>(await File.ReadAllTextAsync(file.FullName,ct),Json)
                    ?? throw new InvalidDataException("Empty kit");
                var kit=Kits.PortableKit.Inspect(r);
                if (args.Length==2) { Print(kit); return 0; }
                if (!kit.Hash.Equals(args[2],StringComparison.Ordinal)) throw new InvalidDataException("Plan changed");
                var probes=await Kits.PortableKit.Build(kit,(_,_,_)=>{},ct);
                Print(new {built=true,kit.Request.Destination,kit.Bytes,verified=kit.Count,probes});
                return 0;
            }
            if (args is ["agent-plan",_] or ["agent-benchmark",_,_] or ["agent-prepare",_,_] or ["agent-serve",_,_] or ["agent-serve",_,_,"--ple-ssd"])
            {
                var request=JsonSerializer.Deserialize<Kits.LocalAgent.Request>(await File.ReadAllTextAsync(file.FullName,ct),Json)
                    ?? throw new InvalidDataException("Empty profile");
                var settings=Settings.Load();
                var setup=await Kits.LocalAgent.Inspect(request,settings,ct);
                if (args.Length==2) { Print(setup); return 0; }
                if (args[2]!=setup.Hash) throw new InvalidDataException("Plan changed");
                if (args[0] is "agent-serve" or "agent-benchmark")
                {
                    // Run one already prepared model. Never install components in a headless session.
                    if (setup.DownloadBytes!=0 || setup.Request.Additional is {Length:>0})
                        throw new InvalidDataException("Prepare one model before serving");
                    var launch=Kits.LocalAgent.Select(setup.Request,await Devices(ct)) with { PleSsd=args.Length==4 };
                    await using var owned=new Kits.LocalServer(launch);
                    await owned.StartAsync(ct,enableChat:args[0]=="agent-serve" && setup.Request.Client=="web");
                    if (args[0]=="agent-benchmark")
                    {
                        Print(await Kits.LocalBenchmark.Run(owned,ct));
                        return 0;
                    }
                    Print(new {ready=true,model=launch.Model.Id,api=launch.Api,web=owned.Web,vision=launch.WithImages,
                        requestedContext=launch.Context,stop="Send STOP or close stdin"});
                    Console.Out.Flush();
                    var line=Task.Run(()=>Console.ReadLine());
                    while (!ct.IsCancellationRequested && owned.Alive)
                    {
                        if (await Task.WhenAny(line,Task.Delay(500))!=line) continue;
                        if (await line is null or "STOP") break;
                        line=Task.Run(()=>Console.ReadLine());
                    }
                    return ct.IsCancellationRequested || owned.Alive ? 0 : 1;
                }
                await Kits.LocalAgent.Prepare(setup,settings,(_,_,_)=>{},_=>{},ct);
                Print(new {prepared=true,setup.ClientFolder,setup.Request,setup.Bb});
                return 0;
            }
            var plan = Build(JsonSerializer.Deserialize<Request>(await File.ReadAllTextAsync(file.FullName, ct), Json)
                ?? throw new InvalidDataException("Empty profile"));
            switch (args)
            {
                case ["plan", _]: Print(plan); break;
                case ["check", _]:
                    var missingBytes = await Missing(plan, ct);
                    var resumeBytes = plan.Files.Sum(a => {
                        var path = Path.Combine(plan.Profile.Local!.Folder, a.Asset.File);
                        return File.Exists(path) ? 0 : Kits.WorkspaceDownload.Existing(path, a.Asset);
                    });
                    Print(new { missingBytes, resumeBytes, downloadBytes = missingBytes - resumeBytes });
                    break;
                case ["probe", _]: Print(new { model = await Probe(plan, ct) }); break;
                case ["client", _]: Console.WriteLine(Client(plan)); break;
                case ["prepare", _, var hash] when hash == plan.Hash:
                    await Prepare(plan, (_, _, _) => { }, ct); Print(new { ready = true }); break;
                case ["launch", _, var hash] when hash == plan.Hash && Kits.Glimmer.Is(plan.Alias):
                    throw new InvalidDataException("Glimmer · use --workspace serve or agent-serve for an owned offline session");
                case ["launch", _, var hash] when hash == plan.Hash:
                    await StartStrata(plan, () => Task.FromResult(false), _ => { }, ct);
                    Print(new { model = plan.Alias, endpoint = plan.Endpoint });
                    break;
                case ["stop", _, var hash] when hash == plan.Hash:
                    await StopStrata(StrataPreset(plan), ct);
                    Print(new { stopped = StrataPreset(plan) });
                    break;
                case ["serve", _, var hash] when hash==plan.Hash && Kits.Glimmer.Is(plan.Alias):
                {
                    var g=plan.Profile.Local!;
                    var config=Kits.LocalAgent.Select(new(g.Preset,g.Device,g.Folder,"web",false,g.Context,g.Port,DFlash:false),await Devices(ct));
                    await using var glimmer=new Kits.LocalServer(config);
                    await glimmer.StartAsync(ct);
                    Print(new {ready=true,model=g.Preset,api=config.Api,stop="STOP"});
                    while(glimmer.Alive && !ct.IsCancellationRequested)
                        if(await Console.In.ReadLineAsync(ct) is null or "STOP") break;
                    return 0;
                }
                case ["serve", _, var hash] when hash == plan.Hash:
                    using (var server = await Start(plan, ct))
                    {
                        using var stop = ct.Register(() => { if (!server.HasExited) server.Kill(true); });
                        await server.WaitForExitAsync();
                        return server.ExitCode;
                    }
                default: return 2;
            }
            return 0;
        }
        catch (Exception e) { Print(new { error = e.Message }); return 1; }
    }
}
