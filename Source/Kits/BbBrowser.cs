using System.Text;
using System.Text.Json;
using AudionSystemManager.Core;

namespace AudionSystemManager.Kits;

// A browser runtime is shared by the Pi profiles in one model library.
// Only the profile explicitly selected by the user receives the extension.
internal static partial class BbBrowser
{
    internal const string Version="1.66.0";
    const string Worker="audion-browser.cjs", Plugin="audion-browser.ts";
    internal sealed record Plan(string Launcher,string Runtime,string Extension,bool Installed,bool Upgrade=false);
    internal sealed record Check(string Chromium,string Playwright);
    static string Template(string file)=>File.ReadAllText(Path.Combine(Paths.App,"LocalAI",file));
    internal static string Render(string template,string profile,string worker)
    {
        var path=Path.GetRelativePath(profile,worker).Replace('\\','/');
        return template.Replace("__AUDION_WORKER__",JsonSerializer.Serialize(path));
    }
    static string Script(string extension,string worker)=>
        Render(Template(Plugin),Path.GetDirectoryName(Path.GetDirectoryName(extension)!)!,worker);
    static string Cli(string root)=>Path.Combine(root,"node_modules","playwright","cli.js");
    static bool Matches(string path,string text)=>File.Exists(path) && new FileInfo(path).Length<65536 &&
        File.ReadAllText(path).ReplaceLineEndings()==text.ReplaceLineEndings();

    // Only migrate exact 2.13/2.14 templates, including the path of this profile's worker.
    internal static bool Legacy(string file,string worker)
    {
        if(!File.Exists(file) || new FileInfo(file).Length>65536 ||
           File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint)) return false;
        var body=File.ReadAllText(file).ReplaceLineEndings("\n");
        if(file==worker) return Key(body)=="b3f94f45bea9042c3322da4be6bdf2bcbf40f74a59e82ba2905579deda833a83";
        var profile=Path.GetDirectoryName(Path.GetDirectoryName(file)!)!;
        var value=Render("__AUDION_WORKER__",profile,worker);
        return body.Contains(value) && Key(body.Replace(value,"__AUDION_WORKER__"))=="22f6c85ddc9d45fc92fea14e4eef9157f4a316f853e2862c292b29f550952027";
    }

    internal static string Models(Settings settings)
    {
        var folder=settings.ModelPath(Environment.MachineName);
        if (!string.IsNullOrEmpty(folder)) return folder;
        var nearby=Path.Combine(Path.GetPathRoot(Paths.Root)!,"AI","Models");
        return Directory.Exists(nearby) ? nearby : "";
    }

    internal static Plan Inspect(string models,string launcher)
    {
        if (!BbLocal.ValidLauncher(launcher)) throw new IOException("BB Local.cmd · Pi");
        var profile=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(launcher))!,"profile");
        var extension=Path.Combine(profile,"extensions",Plugin);
        var runtime=Path.Combine(LocalAiStorage.ModelDirectory(models),"Clients","playwright-"+Version);
        var worker=Path.Combine(runtime,Worker);
        foreach (var file in new[]{extension,worker,Cli(runtime),Path.Combine(runtime,"browsers")})
            LocalAiStorage.DataDrive(file);
        var cache=Path.Combine(runtime,"browsers");
        var ready=File.Exists(Cli(runtime)) && Directory.Exists(cache) &&
            Directory.EnumerateDirectories(cache,"chromium-*").Any(d=>File.Exists(Path.Combine(d,"chrome-win64","chrome.exe"))) &&
            Directory.EnumerateDirectories(cache,"chromium_headless_shell-*").Any(d=>File.Exists(Path.Combine(d,"chrome-headless-shell-win64","chrome-headless-shell.exe"))) &&
            Matches(worker,Template(Worker)) && Matches(extension,Script(extension,worker));
        return new(launcher,runtime,extension,ready,!ready && (Legacy(worker,worker)||Legacy(extension,worker)||
            (Matches(worker,Template(Worker)) && Matches(extension,Script(extension,worker)))));
    }
    static async Task Save(string file,string text,CancellationToken ct)
    {
        if (Matches(file,text)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await using var target=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        await target.WriteAsync(Encoding.UTF8.GetBytes(text),ct);
    }
    static async Task DeployScript(string file,string text,string worker,CancellationToken ct)
    {
        if(!Legacy(file,worker)){await Save(file,text,ct);return;}
        ct.ThrowIfCancellationRequested();
        var temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        await Save(temp,text,ct);
        if(!Legacy(file,worker)) throw new IOException("File changed · "+file);
        File.Move(temp,file,true);
    }
    internal static async Task<Check> Run(Plan plan,bool install,CancellationToken ct,bool visible=false)
    {
        var root=plan.Runtime;
        var node=LocalAgent.Node ?? throw new IOException("Node.js");
        var worker=Path.Combine(root,Worker);
        var code=Template(Worker);
        var extension=Script(plan.Extension,worker);
        foreach(var (file,text) in new[]{(worker,code),(plan.Extension,extension)})
            if (File.Exists(file) && !Matches(file,text) && !Legacy(file,worker)) throw new IOException("Existing file · "+file);
        if (!install && !plan.Installed) throw new IOException("Chromium · "+Lang.T("Требуется установка."));
        if (install)
        {
            var npm=Path.Combine(Path.GetDirectoryName(node)!,"node_modules","npm","bin","npm-cli.js");
            if (!File.Exists(Cli(root)))
            {
                if (Directory.Exists(root)) throw new IOException("Existing directory · "+root);
                var stage=root+"-"+Guid.NewGuid().ToString("N");
                Directory.CreateDirectory(stage);
                Log.Step("Playwright "+Version);
                var package=await Exec.RunAsync(node,[npm,"install","--prefix",stage,"--registry=https://registry.npmjs.org/",
                    "--ignore-scripts","--no-audit","--no-fund","--save-exact","playwright@"+Version],
                    cancel:ct,workDir:stage,timeoutMs:240000);
                if (!package.Ok || !File.Exists(Cli(stage))) throw new IOException("npm · Playwright · "+stage);
                Directory.Move(stage,root);
            }
            Log.Step("Chromium · Headless + Visible");
            var browser=await Exec.RunAsync(node,[Cli(root),"install","chromium"],
                environment:new Dictionary<string,string>{{"PLAYWRIGHT_BROWSERS_PATH",Path.Combine(root,"browsers")}},
                workDir:root,cancel:ct,timeoutMs:480000);
            if (!browser.Ok) throw new IOException("Chromium · "+Lang.T("Проверь сеть и доступ к серверам Playwright."));
            await DeployScript(worker,code,worker,ct);
        }
        var result=await Exec.RunAsync(node,[worker,"--check",visible?"visible":"headless"],cancel:ct,workDir:root,timeoutMs:40000);
        if (!result.Ok) throw new IOException("Chromium · "+Lang.T("Проверка запуска и клика не пройдена."));
        var check=JsonSerializer.Deserialize<Check>(result.Out,WorkspacePlan.Json);
        if (check?.Playwright!=Version || string.IsNullOrEmpty(check.Chromium))
            throw new InvalidDataException("Playwright "+Version);
        if (install)
        {
            var receipt=Receipt(plan);
            LocalAiStorage.DataDrive(receipt);
            await Save(receipt,Version,ct);
            await DeployScript(plan.Extension,extension,worker,ct);
        }
        return check;
    }
}
