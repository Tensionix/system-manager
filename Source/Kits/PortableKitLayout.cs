using System.Text;
using System.Text.Json;
using AudionSystemManager.Core;
using static AudionSystemManager.Kits.WorkspacePlan;

namespace AudionSystemManager.Kits;

internal static partial class PortableKit
{
    // Only copy product trees. No user settings, browser profiles, installers, caches or log folders.
    sealed class Layout(string engines,string models)
    {
        public readonly Dictionary<string,Item> Items=new(Ignore);
        public readonly HashSet<string> Missing=new(Ignore);
        public void Add(string source,string target,FileSpec? pin=null)
        {
            target=target.Replace('\\','/');
            Child(Paths.Root,target);
            var f=new FileInfo(source);
            if(!f.Exists || f.LinkTarget!=null || f.Attributes.HasFlag(FileAttributes.ReparsePoint) || (pin!=null && f.Length!=pin.Bytes))
            {Missing.Add(source);return;}
            if(pin!=null) Local(f.DirectoryName!);
            if(!Items.TryAdd(target,new(f.FullName,target,f.Length,f.LastWriteTimeUtc.Ticks,pin?.Sha256)))
                throw new InvalidDataException("Duplicate · "+target);
        }
        void Text(string path,string content)
        {
            var text=content.ReplaceLineEndings("\r\n")+"\r\n";
            Items.Add(path,new("",path,Encoding.UTF8.GetByteCount(text),0,null,text));
        }
        static readonly EnumerationOptions Scan=new() {RecurseSubdirectories=true, IgnoreInaccessible=false,
            AttributesToSkip=FileAttributes.ReparsePoint};
        static bool Safe(string file)
        {
            var name=Path.GetFileName(file).ToLowerInvariant();
            return !file.ToLowerInvariant().Split('/').Any(s=>s is "__pycache__" or ".git" or ".cache" or "logs" or "sessions" or "profiles") &&
                !name.StartsWith(".env") && name is not ("settings.json" or "credentials.json" or "secrets.json" or "auth.json" or "tokens.json" or "direct_url.json") &&
                Path.GetExtension(name) is not (".pyc" or ".pdb" or ".log" or ".db" or ".sqlite" or ".tmp" or ".bak" or ".key" or ".pfx");
        }
        void Tree(string root,string target,Func<string,bool> allow)
        {
            if(!Directory.Exists(root)){Missing.Add(root);return;}
            Local(root);
            foreach(var file in Directory.EnumerateFiles(root,"*",Scan))
            {
                var rel=Path.GetRelativePath(root,file).Replace('\\','/');
                if((Safe(rel) || target==Manager+"/Presets" && rel is "VSCode/settings.json" or "Terminal/settings.json") && allow(rel)) Add(file,target+"/"+rel);
            }
        }
        void Require(string prefix,params string[] files)
        {
            foreach(var file in files)
                if(!Items.ContainsKey(prefix+"/"+file))Missing.Add(prefix+"/"+file);
        }
        public void Application()
        {
            foreach(var name in new[]{"Start.exe","config/version.json","LICENSE","NOTICE","README.md","SKILL.md","CHANGELOG.md"})
                Add(Path.Combine(Paths.Root,name),Manager+"/"+name);
            Tree(Paths.App,Manager+"/App",f=>!f.Contains('/') ? f.EndsWith(".dll") ||
                f is "AudionSystemManager.exe" or "AudionSystemManager.deps.json" or "AudionSystemManager.runtimeconfig.json" :
                f.StartsWith("config/") && Path.GetFileName(f) is "i18n.json" or "glimmer.json" or "inkling.json" or "qwen4.json" or "basalt-inkling.json" or "basalt-qwen4.json" or "inkling-dflash2.json" or "inkling-sq10.json" or "llm-providers.json" ||
                f.StartsWith("AgentTransfer/") && (Path.GetExtension(f) is ".py" or ".pyd" || f.Contains("/LICENSE")) ||
                f is "LocalAI/chat.html" or "LocalAI/glimmer_strata.py" or "LocalAI/mcp_server.py" or "LocalAI/codex_local.py" or "LocalAI/audion-browser.cjs" or "LocalAI/audion-browser.ts");
            Require(Manager+"/App","AudionSystemManager.exe","AudionSystemManager.dll","coreclr.dll","config/glimmer.json","LocalAI/codex_local.py","LocalAI/mcp_server.py","LocalAI/glimmer_strata.py","LocalAI/chat.html");
            foreach(var dir in new[]{"Docs","licenses","Skill","Presets"})
                Tree(Path.Combine(Paths.Root,dir),Manager+"/"+dir,f=>dir switch {
                    "Skill"=>f is "render_scenarios.py" or "scenarios.html" or "check_text.py",
                    "Docs"=>Path.GetExtension(f) is ".md" or ".pdf",
                    "Presets"=>f is "Git/gitconfig" or "PowerShell/Microsoft.PowerShell_profile.ps1" or "Terminal/settings.json" or "VSCode/settings.json" or "VSCode/extensions-ai.txt" or "VSCode/extensions-optional.txt" or "VSCode/extensions.txt" or "WSL/audion-packages.sh" or "WSL/mc/audion256.ini" or "WSL/mc/electricblue256.ini" or "WSL/micro/audion-micro-baseline.sh" or "WSL/neovim/audion-nvim-base.sh",
                    _=>Path.GetExtension(f) is ".txt" or ".json" or ".md" or ""});
        }

        string? Python(bool basalt)
        {
            var candidates=new[]{Path.Combine(engines,"Python"),Paths.PortableDefault("Python"),
                Path.Combine(engines,"Basalt",".venv","Scripts"),Path.Combine(engines,"Strata Terminal","python"),
                Path.GetDirectoryName(PythonKit.ExecutableFor(Settings.Load(),"3.12"))};
            var dir=candidates.FirstOrDefault(x=>x!=null && File.Exists(Path.Combine(x,"python312.dll")) && File.Exists(Path.Combine(x,"Lib","encodings","__init__.py")));
            if(dir==null)
            {
                if(basalt) Missing.Add("Python 3.12 x64 · Lib + DLLs");
                return null;
            }
            const string py=Portable+"/Python";
            Tree(dir,py,f=>f is "python.exe" or "python3.dll" or "python312.dll" or "vcruntime140.dll" or "vcruntime140_1.dll" or "LICENSE.txt" ||
                f.StartsWith("DLLs/") && Path.GetExtension(f) is ".dll" or ".pyd" ||
                f.StartsWith("Lib/") && !f.StartsWith("Lib/site-packages/",CI) && !f.StartsWith("Lib/test/") &&
                Path.GetExtension(f) is ".py" or ".txt" or ".pem" or ".dat");
            Text(py+"/python312._pth","Lib\nDLLs\n.");
            Require(py,"python.exe","python312.dll","Lib/encodings/__init__.py","DLLs/_ctypes.pyd","DLLs/_ssl.pyd");
            return dir;
        }
        void VC(string target,bool atomic=false)
        {
            foreach(var dll in new[]{"vcruntime140.dll","vcruntime140_1.dll","msvcp140.dll","msvcp140_atomic_wait.dll"})
                if((atomic || !dll.Contains("atomic")) && !Items.ContainsKey(target+"/"+dll))
                    Add(Path.Combine(Environment.SystemDirectory,dll),target+"/"+dll);
        }
        void Basalt(string? python)
        {
            var root=Path.Combine(engines,"Basalt");
            const string b=Portable+"/Basalt";
            Tree(root,b,f=>f is "LICENSE" or "README.md" or "THIRD_PARTY_LICENSES" or "requirements.txt" or "pyproject.toml" or "uv.lock" ||
                f.StartsWith("bin/") && Path.GetExtension(f) is ".dll" or ".exe" ||
                f.StartsWith("cuda-13.0.2/") && f.EndsWith(".dll") ||
                f.Split('/')[0] is "data" or "serve" or "tools" or "docs" &&
                Path.GetExtension(f) is ".py" or ".jinja" or ".prof" or ".ids" or ".bin" or ".md" or ".html" or ".js" or ".css" or ".svg" or ".png" or ".woff2" || f=="docs/models/models.json" ||
                f is "data/flags.toml" or "data/draft-vocab/inkling2-dflash2.txt" or "data/draft-vocab/qwen4-mtp.txt" ||
                f.StartsWith("serve/web/") && (f.EndsWith(".webp") || f.EndsWith("/OFL.txt")));
            // The generic tree excludes personal profiles. Only allow the shipped inference tables here.
            var stock=Path.Combine(root,"data","profiles");
            if(Directory.Exists(stock) && !File.GetAttributes(stock).HasFlag(FileAttributes.ReparsePoint))
                foreach(var name in new[]{"inkling2-24x128.prof","gemma4-30x128.prof","qwen4exp-40x256.prof","qwen4exp-48x512.prof"})
                    if(File.Exists(Path.Combine(stock,name)))Add(Path.Combine(stock,name),b+"/data/profiles/"+name);
            if(File.Exists(Path.Combine(root,"serve","flag_table.py")))Require(b,"data/flags.toml");
            VC(b+"/bin",true);
            Require(b,"bin/basalt.exe","bin/basalt-vision.exe","serve/server.py","cuda-13.0.2/cudart64_13.dll",
                "cuda-13.0.2/cublas64_13.dll","cuda-13.0.2/cublasLt64_13.dll");
            if(python==null)return;
            const string scripts=b+"/.venv/Scripts";
            foreach(var f in new[]{"python.exe","python312.dll","python3.dll","vcruntime140.dll","vcruntime140_1.dll"})
                Add(Path.Combine(python,f),scripts+"/"+f);
            var packages=Path.Combine(root,".venv","Lib","site-packages");
            if(!Directory.Exists(packages)) packages=Path.Combine(root,".venv","Scripts","Lib","site-packages");
            string[] names=["numpy","numpy.libs","jinja2","markupsafe","regex","yaml","_yaml","tqdm","PIL","pypdf","psutil","colorama"];
            const string libs=b+"/.venv/Lib/site-packages";
            Tree(packages,libs,f=>{
                var top=f.Split('/')[0];
                return names.Contains(top) || top.EndsWith(".dist-info") && (names.Concat(["pillow","pyyaml"])).Any(n=>top.StartsWith(n+"-",CI));
            });
            foreach(var name in names.Except(["numpy.libs","_yaml","colorama"]))Require(libs,name+"/__init__.py");
            if(!Items.Keys.Any(k=>k.StartsWith(libs+"/numpy.libs/") && k.EndsWith(".dll"))) Missing.Add("Basalt · numpy.libs");
            Text(scripts+"/python312._pth","..\\..\\..\\Python\\Lib\n..\\..\\..\\Python\\DLLs\n..\\Lib\\site-packages\n.\n..\\..\n..\\..\\serve");
        }
        void Shape(string shape,string exe, bool reader=false)
        {
            var path="shapes/"+shape+"/engine";
            var roots=new[]{Path.Combine(models,"..","Strata-components"),Path.Combine(engines,"..","..","Strata-components"),
                Environment.GetEnvironmentVariable("STRATA_COMPONENTS_DIR"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Strata","components")};
            foreach(var root in roots.Where(x=>!string.IsNullOrWhiteSpace(x)))
            {
                var folder=Local(Path.Combine(root!,path));
                if(!Directory.Exists(folder))continue;
                foreach(var dir in Directory.GetDirectories(folder,"*-windows-x86_64-cuda-*").OrderByDescending(Directory.GetLastWriteTimeUtc))
                {
                    Local(dir);
                    var manifest=Path.Combine(dir,"engine-component.json");
                    if(!File.Exists(Path.Combine(dir,exe)) || !File.Exists(manifest))continue;
                    var info=new FileInfo(manifest);
                    if(info.LinkTarget!=null || info.Length>1048576)throw new IOException(manifest);
                    using var json=JsonDocument.Parse(File.ReadAllBytes(manifest));
                    var target="Strata-components/"+path+"/"+Path.GetFileName(dir);
                    Add(manifest,target+"/engine-component.json");
                    foreach(var item in json.RootElement.GetProperty("files").EnumerateArray())
                    {
                        var rel=item.GetProperty("path").GetString()!;
                        if(Path.GetExtension(rel).ToLowerInvariant() is not (".exe" or ".dll" or ".txt" or ".json"))
                            throw new InvalidDataException(rel);
                        Add(Child(dir,rel),target+"/"+rel,new(rel,item.GetProperty("bytes").GetInt64(),item.GetProperty("sha256").GetString()!));
                    }
                    Require(target,exe);
                    if(reader)Require(target,"strata-vision.exe");
                    return;
                }
            }
            Missing.Add("Strata · "+exe+" · "+path);
        }
        void Strata(string[] ids,bool vision)
        {
            const string target=Portable+"/Strata Terminal";
            Tree(Path.Combine(engines,"Strata Terminal"),target,f=>f is ".audion-version" or "BUNDLE.json" or "COMMIT" or "README.txt" or "requirements.txt" or "requirements-monitor.txt" or "VERSION" or "strata.py" or "setup.py" ||
                f.Split('/')[0] is "bin" or "strata_cli" or "strata_control" or "data" or "serve" or "python" or "tools" or "third_party" or "ref" or "metal" or "docs" or "bench");
            Require(target,"strata.py","python/python.exe","python/python312.dll","setup.py","VERSION");
            if(ids.Any(x=>x.StartsWith("inkling-2-mini-")))
            {
                Shape("inkling2","strata-inkling.exe");
                foreach(var sub in new[]{"models/inkling-2-mini","packs/inkling-2-mini-custom-ista-iq3/tokenizer"})
                {
                    var path=Path.Combine(models,"Strata",sub);
                    if(Directory.Exists(path))Tree(path,"Models/Strata/"+sub,f=>f is "tokenizer.json" or "chat_template.jinja" or "merges.txt" or "token_type.json" or "vocab.json");
                }
            }
            if(ids.Any(Glimmer.IsStrata))
            {
                Shape("glimmer","strata-glimmer.exe");
                foreach(var id in ids.Where(Glimmer.IsStrata))
                {
                    var dir="Strata/packs/"+id+"/tokenizer";
                    if(Directory.Exists(Path.Combine(models,dir)))
                        Tree(Path.Combine(models,dir),"Models/"+dir,f=>f is "tokenizer.json" or
                            "chat_template.jinja" or "merges.txt" or "token_type.json" or "vocab.json");
                }
            }
            if(ids.Contains("qwen4-strata"))
            {
                Shape("q4_lite","strata.exe",vision);
                // Only tokenizer data. Never copy prepared packs, absolute paths or local client state.
                const string rel="Strata/packs/qwen4-35b-a3b-gsq-rco-iq3_xxs/tokenizer";
                var source=Path.Combine(models,rel);
                if(Directory.Exists(source)) Tree(source,"Models/"+rel,f=>f is "tokenizer.json" or
                    "chat_template.jinja" or "merges.txt" or "token_type.json" or "vocab.json");
            }
        }
        public void Include(string[] kinds,string[] ids,bool vision)
        {
            var py=Python(kinds.Contains("Basalt"));
            if(kinds.Contains("Basalt"))Basalt(py);
            if(kinds.Contains("Strata"))Strata(ids,vision);
            if(kinds.Contains("llama.cpp"))
            {
                const string target=Portable+"/llama.cpp";
                Tree(Path.Combine(engines,"llama.cpp"),target,f=>!f.Contains('/') &&
                    (f.EndsWith(".dll",CI) || f=="llama-server.exe" || f.StartsWith("LICENSE")));
                VC(target);
                Require(target,"llama-server.exe","llama.dll","ggml.dll","ggml-base.dll","ggml-cuda.dll","libomp.dll");
                foreach(var name in new[]{"cudart64_","cublas64_","cublasLt64_"})
                    if(!Items.Keys.Any(x=>x.StartsWith(target+"/"+name,CI))) Missing.Add("llama.cpp · "+name+"*.dll");
            }
        }
        const string Header="""
            @echo off
            setlocal
            cd /d "%~dp0" || exit /b 1
            set "AUDION_SYSTEM_ROOT=%~dp0Audion Dev Manager"
            set "STRATA_COMPONENTS_DIR=%~dp0Strata-components"
            set "PYTHONNOUSERSITE=1"
            set "PYTHONDONTWRITEBYTECODE=1"
            set "PYTHONHOME="
            set "PYTHONPATH="

            """;
        public void Launchers(Request r,Choice[] choices)
        {
            Text("Dev Manager.cmd",Header+"""
                start "" "%AUDION_SYSTEM_ROOT%\Start.exe"
                exit /b %errorlevel%
                """);
            Text("Verify.cmd",Header+"""
                echo Verifying application and models. This can take several minutes.
                start "" /wait "%AUDION_SYSTEM_ROOT%\App\AudionSystemManager.exe" --workspace kit-verify
                set "RC=%errorlevel%"
                if "%RC%"=="0" (echo SHA-256 OK) else (echo Verification failed. Check for missing files or updates.)
                if not "%~1"=="check" pause
                exit /b %RC%
                """);
            var help=new StringBuilder("# Local AI · Audion Dev Manager\n\n");
            Add(Path.Combine(Paths.Root,"Docs","LOCAL_AGENT_START_RU.md"),"START.md");
            Text("AGENTS.md","Сначала прочитай [START.md](START.md) и [SKILL.md](<Audion Dev Manager/SKILL.md>). Работай с этим комплектом. Проверь KIT.sha256, GPU, Models и Strata-components. Не копируй профили и не скачивай заново проверенные веса.");
            help.AppendLine("**[Начать с START.md](START.md)** · [English guide](<Audion Dev Manager/Docs/LOCAL_AGENT_START_EN.md>)\n");
            Text("BB Local.cmd",Header+"""
                start "" /wait "%AUDION_SYSTEM_ROOT%\App\AudionSystemManager.exe" --workspace kit-bb
                if not errorlevel 1 exit /b 0
                echo Close BB, then use Dev Manager - Scenarios - Local agent - BB - Prepare.
                echo See START.md
                pause
                exit /b 1
                """);
            help.AppendLine("Скопируй папку целиком на локальный несистемный диск. Установи драйвер NVIDIA. Запусти **Verify.cmd**, затем **Dev Manager.cmd**. В Local AI → Серверы выбери GPU и модель, начни с 16K. Нажми Запустить и Web. Перед сменой модели нажми Остановить. Для Basalt требуется SM 12.0.\n");
            help.AppendLine("Copy this folder to a local non-system drive. Install the NVIDIA driver. Run **Verify.cmd**, then **Dev Manager.cmd**. Under Local AI → Servers select the GPU and model, start with 16K and click Start, then Web. Stop the server before switching models. Basalt requires SM 12.0.\n");
            foreach(var c in choices) help.AppendLine("- "+c.Engine+" · "+c.Title);
            help.AppendLine("\nSHA-256 · KIT.sha256 фиксирует исходное состояние. Обновления меняют файлы. Учётные записи, IDE и регистрация MCP настраиваются отдельно. Strata может запросить вспомогательные файлы при первом запуске.\n");
            help.AppendLine("KIT.sha256 describes the original files. Updates change checksums. Set up IDEs, accounts and MCP separately. Strata may fetch auxiliary files on first use.");
            if(Items.ContainsKey(Portable+"/Python/python.exe"))
            {
                Text("Local AI.cmd",Header+"""
                    if "%~1"=="" goto status
                    "%AUDION_SYSTEM_ROOT%\Portable\Python\python.exe" -I -B -X utf8 "%AUDION_SYSTEM_ROOT%\App\LocalAI\codex_local.py" --models "%~dp0Models" %*
                    exit /b %errorlevel%
                    :status
                    "%AUDION_SYSTEM_ROOT%\Portable\Python\python.exe" -I -B -X utf8 "%AUDION_SYSTEM_ROOT%\App\LocalAI\codex_local.py" --models "%~dp0Models" status
                    pause
                    """);
                help.AppendLine("\n`Local AI.cmd status` · CLI / MCP (Basalt, Strata Glimmer, llama.cpp). Отсутствие невыбранных профилей нормально. Profiles outside this selection may be unavailable.");
            }
            if(r.Models.Contains("qwen4-strata"))
            {
                var file=choices.Single(m=>m.Id=="qwen4-strata").Files.Single(f=>f.File==LocalServer.QwenMain).File;
                var images=r.Vision ? "on" : "off";
                Text("Qwen4.cmd",Header+$$"""
                    set "ST=%AUDION_SYSTEM_ROOT%\Portable\Strata Terminal"
                    if /i "%~1"=="stop" goto stop
                    set "MODE=--plan"
                    if /i "%~1"=="plan" goto run
                    if not "%~1"=="" exit /b 2
                    echo Check available RAM and VRAM first. For smaller cards use Dev Manager instead.
                    choice /C YN /M "Start Qwen4 on this PC only, port 8081"
                    if errorlevel 2 exit /b 0
                    set "MODE=--no-tui"
                    :run
                    "%ST%\python\python.exe" -E -s -B -X utf8 "%ST%\strata.py" launch --model-path "%~dp0Models\{{file}}" --family qwen4-35b-a3b --model GSQ-RCO-IQ3_XXS --access local --port 8081 --parallel 1 --vision {{images}} --drafting off --context 65536 --data-dir "%~dp0Models\Strata" --save-preset Audion-Qwen4-Kit %MODE%
                    set "RC=%errorlevel%"
                    if /i "%~1"=="plan" exit /b %RC%
                    echo To stop run Qwen4.cmd stop
                    pause
                    exit /b %RC%
                    :stop
                    "%ST%\python\python.exe" -E -s -B -X utf8 "%ST%\strata.py" launch --stop --preset Audion-Qwen4-Kit
                    exit /b %errorlevel%
                    """);
                help.AppendLine("\nStrata · Qwen4 → Local AI → Серверы / Servers. План / plan — `Qwen4.cmd plan`. Запуск / start — `Qwen4.cmd`. Остановка / stop — `Qwen4.cmd stop`.");
            }
            Text("README.md",help.ToString());
        }
    }
}
