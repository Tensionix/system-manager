using AudionSystemManager.Kits;
using static AudionSystemManager.Kits.AgentRemoval;

internal static class AgentRemovalTests
{
    internal static async Task Run(string root,Action<string,bool> check)
    {
        void Test(string name,bool ok)=>check("Agent removal: "+name,ok);
        var home=Path.Combine(root,"TestUser");
        var local=Path.Combine(home,"Local");
        var roaming=Path.Combine(home,"Roaming");
        string FileAt(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path,"fixture");
            return path;
        }
        var outside=FileAt(Path.Combine(root,"OtherUser","settings"));
        var memory=FileAt(Path.Combine(home,".claude","projects","chat"));
        var codex=FileAt(Path.Combine(home,".codex","sessions","chat"));
        var backup=FileAt(Path.Combine(root,"backup.zip"));
        var other=FileAt(Path.Combine(local,"Packages",CodexFamily,"LocalState","test"));
        var otherRuntime=FileAt(Path.Combine(local,"Packages","OpenAI.CodexPrimaryRuntime","test"));
        var data=FileAt(Path.Combine(local,"Claude-Data",ClaudeFamily,"Local Storage","test"));
        var package=FileAt(Path.Combine(local,"Packages",ClaudeFamily,"LocalState","app"));
        var apps=new[]{new Package(ClaudeFamily,"Claude_1",local,"1"),new Package(CodexFamily,"Codex_1",local,"1")};
        Plan Scan(bool c=true)=>Desktop(c,apps,home,local,roaming);
        var plan=Scan();
        Test("independent desktop scopes",plan.CanApply && Scan(false).CanApply && !Scan(false).Parts.Any(x=>x.Path.Contains("Claude")) &&
            !plan.Parts.Any(x=>x.Path.Contains("Codex")) && Scan(false).Parts.All(x=>!x.Path.Contains("Runtime")));
        bool Rejected(Plan p,string token,string typed,bool ok)
        {
            try { Confirm(p,token,typed,ok);return false; } catch(InvalidOperationException){return true;}
        }
        Test("stable preview",plan.Token==Scan().Token);
        Test("no backup decision",Rejected(plan,plan.Token,"Claude",false));
        Test("wrong typed client",Rejected(plan,plan.Token,"Codex",true));
        Test("confirmation",!Rejected(plan,plan.Token,"Claude",true));
        File.AppendAllText(data,"new");
        Test("change invalidates approval",Rejected(Scan(),plan.Token,"Claude",true));
        var moved=new List<string>();
        bool Recycle(string path)
        {
            var dst=Path.Combine(root,Guid.NewGuid().ToString());
            if(Directory.Exists(path)) Directory.Move(path,dst); else File.Move(path,dst);
            moved.Add(path);return true;
        }
        try { await Execute(Scan(),home,_=>throw new IOException(),Recycle); } catch(IOException){}
        Test("failure preserves data",File.Exists(data) && moved.Count==0);
        var locked=await Execute(Scan(),home,_=>Task.CompletedTask,_=>false);
        Test("recycle denied",locked.Any(s=>s.StartsWith('!')) && File.Exists(package));
        var changed=await Execute(plan,home,_=>Task.CompletedTask,Recycle);
        Test("late edits kept",changed.Any(s=>s.StartsWith('!')) && File.Exists(data));
        Test("leftovers only",Desktop(true,[],home,local,roaming).CanApply);
        await Execute(Desktop(true,[],home,local,roaming),home,_=>throw new Exception(),Recycle);
        Test("idempotent",!Desktop(true,[],home,local,roaming).CanApply && !File.Exists(data));
        Test("other user, CLI and backup preserved",new[]{other,otherRuntime,backup,memory,codex,outside}.All(File.Exists));
        Test("reinstall detected",Scan().CanApply);
        try { Snapshot(outside,home); Test("outside rejected",false); } catch(IOException){Test("outside rejected",true);}
        var archive=FileAt(Path.Combine(home,"Documents","Audion-AI-backup.zip"));
        try { Snapshot(Path.GetDirectoryName(archive)!,home); Test("archive protected",false); } catch(IOException){Test("archive protected",true);}
        Test("exact host manifest",HostManifest(local).StartsWith(Path.Combine(local,"Packages",ClaudeFamily)+"\\"));
        var link=Path.Combine(home,"link");
        var proc=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
            Path.Combine(Environment.SystemDirectory,"cmd.exe"),$"/d /c mklink /J \"{link}\" \"{Path.GetDirectoryName(outside)}\"") {CreateNoWindow=true,UseShellExecute=false,RedirectStandardOutput=true})!;
        await proc.WaitForExitAsync();
        if(proc.ExitCode!=0) throw new IOException("Fixture junction");
        try {
            foreach(var path in new[]{link,Path.Combine(link,"settings")})
                try { Snapshot(path,home); Test("junction",false); } catch(IOException){Test("junction",true);}
        } finally {Directory.Delete(link);}
        var bin=Path.Combine(home,"bin");
        var second=Path.Combine(home,"another");
        var sibling=FileAt(Path.Combine(bin,"other.exe"));
        foreach(var agent in AiKit.Agents)
        {
            var a=FileAt(Path.Combine(bin,agent.ExeName));
            var b=FileAt(Path.Combine(second,agent.ExeName));
            var search=bin+";"+second+";"+bin;
            Test(agent.Id+" ordered copies",Copies(agent.ExeName,search).SequenceEqual([a,b]));
            Plan cli=new(agent.Id,agent.Name,"Native","1",a,true,null,[Snapshot(a,home)]);
            await Execute(cli,home,_=>throw new Exception(),Recycle);
            Test(agent.Id+" next PATH copy",Copies(agent.ExeName,search).SequenceEqual([b]) && File.Exists(sibling));
            FileAt(a);
            Test(agent.Id+" reinstall",Copies(agent.ExeName,search)[0]==a);
            Test(agent.Id+" unknown read-only",!(cli with {Parts=[new(ActionKind.Unknown,a)]}).CanApply);
        }
        Test("only exact PATH",WithoutPath(bin+"-other;"+bin+";"+second,bin)==bin+"-other;"+second);
        Test("ambiguous PATH",WithoutPath(bin+";"+bin,bin)==bin+";"+bin);
    }
}
