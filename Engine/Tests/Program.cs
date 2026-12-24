using System.IO.Compression;
using System.Text;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;

// The checks of Audion System Manager. They run the core (Source\Core) and the sections (Source\Kits) on throwaway folders: the project
// root of the run is a scratch folder with a copy of Presets\, so config\, Download\ and Portable\ of the real project are never written,
// and nothing here installs anything or changes the machine. With --live the sources of the versions are asked too (the network).
//
//   dotnet run -c Release [-- --live] [-- --only <word>]

if (args is ["--strata-test-launcher" or "--strata-test-wizard", var signal, var result])
{
    if (args[0]=="--strata-test-launcher")
    {
        using var wizard=StrataRemovalTests.Start("--strata-test-wizard",signal,result);
        return 0;
    }
    await Task.Delay(650);
    using var done=EventWaitHandle.OpenExisting(signal);
    done.Set();
    return int.Parse(result);
}

var live = args.Contains("--live");
var only = args.Select((a, i) => (a, i)).Where(p => p.a == "--only" && p.i + 1 < args.Length).Select(p => args[p.i + 1].ToLowerInvariant()).ToList();
var project = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
if (!File.Exists(Path.Combine(project, "Source", "AudionSystemManager.csproj")))
    project = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", ".."));
var scratch = Path.Combine(Path.GetTempPath(), "asm-tests-" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(scratch);
CopyTree(Path.Combine(project, "Presets"), Path.Combine(scratch, "Presets"));
Environment.SetEnvironmentVariable("AUDION_SYSTEM_ROOT", scratch);

var passed = 0; var failed = 0;
void Check(string name, bool ok, string detail = "")
{
    if (ok) { passed++; Console.WriteLine("OK    " + name); }
    else { failed++; Console.WriteLine("FAIL  " + name + (detail.Length > 0 ? " - " + detail : "")); }
}
bool Want(string group) => only.Count == 0 || only.Any(w => group.Contains(w, StringComparison.OrdinalIgnoreCase));

try
{
    if (only.Contains("agent recycle"))
    {
        var binProbe=Path.Combine(scratch,"Audion-Recycle-Probe-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(binProbe);
        File.WriteAllText(Path.Combine(binProbe,"test.txt"),"test");
        Check("Agent recycle "+Path.GetFileName(binProbe),AgentRecycle.Move(binProbe));
    }
    if (Want("Python Nuke")) await PythonNukeTests.Run(project, scratch, (name, ok) => Check(name, ok));
    if (Want("Agent removal")) await AgentRemovalTests.Run(scratch,(name, ok) => Check(name,ok));
    if (only.Contains("ai bridge"))
    {
        await AiBridgeTests.Run(project, scratch, (name, ok) => Check(name, ok));
    }
    if (Want("AI recovery"))
    {
        var source = Path.Combine(scratch, "fixture.zip");
        var locked = source + ".aibak";
        var restored = source + ".restored";
        var testPassword = Guid.NewGuid().ToString();
        var sample = System.Security.Cryptography.RandomNumberGenerator.GetBytes(2 * 1024 * 1024 + 19);
        File.WriteAllBytes(source, sample);
        AiArchive.Protect(source, locked, testPassword);
        AiArchive.Unlock(locked, restored, testPassword);
        Check("AI recovery: authenticated multi-chunk round trip", File.ReadAllBytes(restored).SequenceEqual(sample));
        bool Rejects(string password)
        {
            var temp = restored + ".temp";
            try { AiArchive.Unlock(locked, temp, password); return false; }
            catch (InvalidDataException) { return !File.Exists(temp); }
        }
        Check("AI recovery: wrong password leaves no plaintext", Rejects("wrong"));
        var wire = File.ReadAllBytes(locked);
        wire[^1] ^= 1;
        File.WriteAllBytes(locked, wire);
        Check("AI recovery: altered last tag rejected", Rejects(testPassword));
        File.WriteAllBytes(locked, wire[..^1]);
        Check("AI recovery: truncated ciphertext rejected", Rejects(testPassword));
    }
    if (Want("translations"))
    {
        Lang.Set("en");
        try
        {
            var labels = await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Task.Run(() =>
                Lang.T("О ПРОГРАММЕ") == "ABOUT" && Lang.T("С обновлением · 3") == "With updates · 3")));
            Check("translations: concurrent header and footer labels", labels.All(ok => ok));
        }
        finally { Lang.Set("ru"); }
    }
    if (Want("workspace")) await WorkspaceTests.Run((name, ok) => Check(name, ok));
    if (Want("basalt scenario")) await BasaltScenarioTests.RunAsync((name, ok) => Check(name, ok));

    if (Want("versions"))
    {
        Check("versions: 1.142.0 is newer than 1.132.0", Net.IsNewer("1.142.0", "1.132.0"));
        Check("versions: 7.6.10 is newer than 7.6.9", Net.IsNewer("7.6.10", "7.6.9"));
        Check("versions: v7.6.7 equals 7.6.7", Net.Compare("v7.6.7", "7.6.7") == 0);
        Check("versions: 3.12.10 equals 3.12.10.0", Net.Compare("3.12.10", "3.12.10.0") == 0);
        Check("versions: the number of '7.6.6 SHA: 2f1c'", Net.Number("7.6.6 SHA: 2f1c") == "7.6.6");
        Check("versions: no number in 'none'", Net.Number("none") == "");
        Check("versions: a tag without v", Net.CleanTag("v1.25.2733.0") == "1.25.2733.0");
        Check("versions: newer is unknown without the latest", Versions.Newer("1.0.0", "") == null);
    }

    if (Want("settings"))
    {
        var s = new Settings();
        s.SetOption("python.doc", false, false);
        Check("settings: an option equal to its default is not kept", !s.Options.ContainsKey("python.doc"));
        s.SetOption("python.doc", true, false);
        Check("settings: an option away from its default is kept", s.Options.TryGetValue("python.doc", out var v) && v);
        s.SetFolder("pwsh.portable", "   ");
        Check("settings: an empty folder means the default", s.Folder("pwsh.portable", "X") == "X");
        s.SetMode("pwsh", "portable");
        Check("settings: the mode is kept", Settings.Load().Mode("pwsh") == "portable");
        Check("settings: an unknown mode is the system one", new Settings { Modes = { ["vscode"] = "odd" } }.Mode("vscode") == "system");
    }

    if (Want("powershell"))
    {
        var none = new Dictionary<string, string>();
        var s = new Settings();
        var wanted = PowerShellKit.Options.Where(o => PowerShellKit.Wanted(s, o, none)).Select(o => o.Id).ToList();
        Check("powershell: five options on by default, remoting and telemetry off", string.Join(",", wanted) == "explorer,runps1,path,manifest,mu", string.Join(",", wanted));
        var recorded = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["EnablePSRemoting"] = "1", ["DisableTelemetry"] = "1" };
        var remoting = PowerShellKit.Options.First(o => o.Id == "remoting");
        var telemetry = PowerShellKit.Options.First(o => o.Id == "telemetry");
        Check("powershell: remoting stays on when the installer recorded it", PowerShellKit.Wanted(s, remoting, recorded));
        Check("powershell: telemetry stays off when it was switched off before", PowerShellKit.Wanted(s, telemetry, recorded));
        Check("powershell: Microsoft Update is two properties", PowerShellKit.Options.First(o => o.Id == "mu").Properties.SequenceEqual(new[] { "USE_MU", "ENABLE_MU" }));
        Check("powershell: the name of the msi", PowerShellKit.AssetName("7.6.7", "msi") == "PowerShell-7.6.7-win-x64.msi");
        // 7.7.0 came out without an MSI: the installed PowerShell takes the newest release that has one
        var withMsi = PowerShellKit.FirstWithMsiAsync(new[] { "7.7.0", "7.6.10" }, url => Task.FromResult(url.Contains("/v7.6.10/"))).GetAwaiter().GetResult();
        Check("powershell: the newest release with an MSI is taken", withMsi?.Version == "7.6.10" && withMsi.Url.EndsWith("/v7.6.10/PowerShell-7.6.10-win-x64.msi"), withMsi?.Url ?? "none");
        Check("powershell: no release with an MSI - nothing", PowerShellKit.FirstWithMsiAsync(new[] { "7.7.0" }, _ => Task.FromResult(false)).GetAwaiter().GetResult() == null);
        Versions.Put("pwsh", new Latest("7.7.0"));
        Versions.Put(PowerShellKit.MsiKey, new Latest("7.6.10"));
        var modes = new Settings { Modes = { ["pwsh"] = "system" } };
        Check("powershell: the installed one is measured against the newest release with an MSI", PowerShellKit.State(modes).Latest == "7.6.10", PowerShellKit.State(modes).Latest);
        modes.Modes["pwsh"] = "portable";
        Check("powershell: the portable one against the latest release", PowerShellKit.State(modes).Latest == "7.7.0", PowerShellKit.State(modes).Latest);
    }

    if (Want("python"))
    {
        var s = new Settings();
        var arguments = string.Join(' ', PythonKit.Arguments(s, @"C:\Python312"));
        foreach (var key in new[] { "/quiet", "InstallAllUsers=1", "TargetDir=\"C:\\Python312\"", "PrependPath=1", "Include_launcher=1", "InstallLauncherAllUsers=1",
                                    "AssociateFiles=0", "Shortcuts=0", "Include_doc=0", "Include_debug=0", "Include_symbols=0", "Include_test=0", "Include_pip=1", "Include_tcltk=1" })
            Check("python: the installer is given " + key, arguments.Contains(key), arguments);
        s.SetOption("python.doc", true, false);
        Check("python: the documentation when asked", string.Join(' ', PythonKit.Arguments(s, @"D:\Py")).Contains("Include_doc=1"));
        Check("python: a target folder with a space is quoted", string.Join(' ', PythonKit.Arguments(s, @"D:\My Py")).Contains("TargetDir=\"D:\\My Py\""));

        foreach (var secondary in new[] {"3.13", "3.14"})
        {
            var other = new Settings { PythonLine = secondary };
            var argsForOther = PythonKit.Arguments(other, PythonKit.TargetDir(other));
            Check("python: secondary " + secondary + " leaves PATH untouched", argsForOther.Contains("PrependPath=0")
                && argsForOther.Contains("AppendPath=0") && PythonKit.PrimaryLine(other) == "3.12");
        }
        var reordered = PythonPath.Promote(@"C:\Python314\Scripts\;C:\Python314\;C:\Python313;C:\Python312\Scripts\;C:\Python312\;%SystemRoot%\System32", @"C:\Python312");
        Check("python: promote primary without duplicates or losses",reordered == @"C:\Python312;C:\Python312\Scripts;C:\Python314\Scripts\;C:\Python314\;C:\Python313;%SystemRoot%\System32"
            && PythonPath.Promote(reordered,@"C:\Python312") == reordered);
        var lines = new Settings();
        Check("python: three versions, 3.12 by default", PythonKit.Lines.SequenceEqual(new[] { "3.12", "3.13", "3.14" }) && PythonKit.Line(lines) == "3.12");
        Check("python: 3.12 keeps the folder and the keys it had", PythonKit.TargetDir(lines) == @"C:\Python312" && PythonKit.VersionKey("exe", "3.12") == "python.exe"
            && PythonKit.TargetKey("3.12") == "python.target" && PythonKit.PortableKey("3.12") == "python.portable");
        lines.PythonLine = "3.14";
        Check("python: 3.14 has a folder and keys of its own", PythonKit.TargetDir(lines) == @"C:\Python314" && PythonKit.VersionKey("zip", "3.14") == "python.zip.3.14"
            && PythonKit.PortableDir(lines).EndsWith("Python314"), PythonKit.PortableDir(lines));
        Check("python: a file of one version is not taken for another", System.Text.RegularExpressions.Regex.IsMatch("python-3.14.0-amd64.exe", PythonKit.Pattern("exe", "3.14"))
            && !System.Text.RegularExpressions.Regex.IsMatch("python-3.12.10-amd64.exe", PythonKit.Pattern("exe", "3.14"))
            && !System.Text.RegularExpressions.Regex.IsMatch("python-3.14.0-amd64.zip", PythonKit.Pattern("exe", "3.14")));
        lines.PythonLine = "2.7";
        Check("python: an unknown version falls back to 3.12", PythonKit.Line(lines) == "3.12");
    }

    if (Want("vscode"))
    {
        var sections = VsCodeKit.Sections();
        Check("vscode: the lists are read", sections.Count >= 10, sections.Count.ToString());
        Check("vscode: the core has a Python section", sections.Any(x => x.List == "core" && x.Name.StartsWith("Python") && x.Ids.Contains("ms-python.python")));
        Check("vscode: four AI agents in their sections", sections.Where(x => x.List == "ai").Select(x => x.Name).SequenceEqual(new[] { "Claude", "Codex", "Kilo Code", "Grok" }),
            string.Join(",", sections.Where(x => x.List == "ai").Select(x => x.Name)));
        Check("vscode: Kilo Code warns not to bring a Claude subscription", sections.First(x => x.Name == "Kilo Code").Note.Contains("Подписку Claude сюда НЕ подключать"));
        Check("vscode: a section keeps its comment", sections.First(x => x.Name == "Grok").Note.Contains("Grok Build CLI"));
        Check("vscode: no identifier holds a space or a #", sections.SelectMany(x => x.Ids).All(id => !id.Contains(' ') && !id.Contains('#')));
        var s = new Settings();
        var chosen = VsCodeKit.Chosen(s);
        var core = sections.Where(x => x.List == "core").SelectMany(x => x.Ids).ToList();
        Check("vscode: the whole core is chosen by default", core.All(chosen.Contains));
        Check("vscode: Claude, Codex and Kilo Code by default, Grok not", chosen.Contains("anthropic.claude-code") && chosen.Contains("openai.chatgpt")
            && chosen.Contains("kilocode.Kilo-Code") && !chosen.Contains("PawelHuryn.grok-vscode-phuryn"));
        Check("vscode: nothing optional by default", !chosen.Contains("eamodio.gitlens"));
        var gitlens = sections.First(x => x.Ids.Contains("eamodio.gitlens"));
        VsCodeKit.Set(s, gitlens, "eamodio.gitlens", true);
        Check("vscode: an optional one switched on is chosen", VsCodeKit.Chosen(s).Contains("eamodio.gitlens") && s.ExtensionsOn.Contains("eamodio.gitlens"));
        VsCodeKit.Set(s, gitlens, "eamodio.gitlens", false);
        Check("vscode: switched back, nothing is kept", s.ExtensionsOn.Count == 0 && s.ExtensionsOff.Count == 0);
        var python = sections.First(x => x.Ids.Contains("ms-python.python"));
        VsCodeKit.Set(s, python, "ms-python.python", false);
        Check("vscode: a core one switched off is not chosen", !VsCodeKit.Chosen(s).Contains("ms-python.python") && s.ExtensionsOff.Contains("ms-python.python"));
        var ext = Path.Combine(scratch, "ext");
        Directory.CreateDirectory(Path.Combine(ext, "ms-python.python-2026.1.0"));
        Directory.CreateDirectory(Path.Combine(ext, "anthropic.claude-code-2.1.5-win32-x64"));
        var found = VsCodeKit.InstalledExtensions(ext);
        Check("vscode: installed extensions by their folders", found.Contains("ms-python.python") && found.Contains("anthropic.claude-code"), string.Join(",", found));
        Check("vscode: the preset settings switch off the trust in folders", VsCodeKit.TrustOff(VsCodeKit.PresetSettings) == true);
    }

    if (Want("terminal"))
    {
        Check("terminal: the preset is valid JSON", Kit.JsonProblem(TerminalKit.Preset) == null);
        Check("terminal: the preset says the Audion scheme", TerminalKit.PresetSummary().Contains("Audion") && TerminalKit.PresetSummary().Contains("#FF9807"), TerminalKit.PresetSummary());
        var broken = Path.Combine(scratch, "broken.json");
        File.WriteAllText(broken, "{ \"a\": 1, ");
        Check("terminal: a broken JSON is caught", Kit.JsonProblem(broken) != null);
        var portable = Path.Combine(scratch, "wt");
        Directory.CreateDirectory(portable);
        File.WriteAllText(Path.Combine(portable, "WindowsTerminal.exe"), "x");
        File.WriteAllText(Path.Combine(portable, ".audion-version"), "1.25.2733.0");
        Check("terminal: the release of a portable build is read beside it", TerminalKit.PortableVersion(portable) == "1.25.2733.0");
    }

    if (Want("zip"))
    {
        var archive = Path.Combine(scratch, "top.zip");
        using (var zip = ZipFile.Open(archive, ZipArchiveMode.Create))
        {
            Add(zip, "terminal-1.0.0/WindowsTerminal.exe", "exe");
            Add(zip, "terminal-1.0.0/Doc/readme.txt", "doc");
            Add(zip, "terminal-1.0.0/sub/a.txt", "a");
        }
        Check("zip: the single top folder is found", Zip.TopFolder(ZipFile.OpenRead(archive)) == "terminal-1.0.0");
        var target = Path.Combine(scratch, "unpacked");
        var files = Zip.Extract(archive, target, true, new[] { "Doc" }, null, CancellationToken.None);
        Check("zip: the top folder is taken off and Doc left out", files == 2 && File.Exists(Path.Combine(target, "WindowsTerminal.exe")) && !Directory.Exists(Path.Combine(target, "Doc")));
        var evil = Path.Combine(scratch, "evil.zip");
        using (var zip = ZipFile.Open(evil, ZipArchiveMode.Create)) Add(zip, "../outside.txt", "x");
        var threw = false;
        try { Zip.Extract(evil, Path.Combine(scratch, "evil"), false, null, null, CancellationToken.None); } catch (InvalidDataException) { threw = true; }
        Check("zip: a name that leads out of the folder is refused", threw && !File.Exists(Path.Combine(scratch, "outside.txt")));
        Check("zip: the archive holds its marker", Zip.Holds(archive, "WindowsTerminal.exe"));
    }

    if (Want("deploy"))
    {
        var empty = Path.Combine(scratch, "empty");
        Directory.CreateDirectory(empty);
        Check("deploy: an empty folder is fine", Kit.FolderProblem(empty, "Code.exe") == null);
        Check("deploy: a folder that is not there is fine", Kit.FolderProblem(Path.Combine(scratch, "nothing"), "Code.exe") == null);
        var foreign = Path.Combine(scratch, "foreign");
        Directory.CreateDirectory(foreign);
        File.WriteAllText(Path.Combine(foreign, "mine.txt"), "the owner's");
        Check("deploy: a folder of other things is refused", Kit.FolderProblem(foreign, "Code.exe") != null);
        Check("deploy: the root of a drive is refused", Kit.FolderProblem(@"C:\", "Code.exe") != null);

        var archive = Path.Combine(scratch, "code.zip");
        using (var zip = ZipFile.Open(archive, ZipArchiveMode.Create)) { Add(zip, "Code.exe", "new"); Add(zip, "resources/app.txt", "new"); }
        var folder = Path.Combine(scratch, "VSCode");
        Directory.CreateDirectory(Path.Combine(folder, "data", "extensions"));
        File.WriteAllText(Path.Combine(folder, "Code.exe"), "old");
        File.WriteAllText(Path.Combine(folder, "old-only.dll"), "old");
        File.WriteAllText(Path.Combine(folder, "data", "settings.json"), "keep");
        Kit.Deploy(archive, folder, "Code.exe", false, null, new[] { "data" }, (_, _, _) => { }, CancellationToken.None);
        Check("deploy: the program is replaced", File.ReadAllText(Path.Combine(folder, "Code.exe")) == "new" && !File.Exists(Path.Combine(folder, "old-only.dll")));
        Check("deploy: data stays", File.ReadAllText(Path.Combine(folder, "data", "settings.json")) == "keep");
        Check("deploy: no stage and no previous build are left", !Directory.EnumerateDirectories(scratch, ".VSCode.*").Any());
        var bad = Path.Combine(scratch, "bad.zip");
        using (var zip = ZipFile.Open(bad, ZipArchiveMode.Create)) Add(zip, "something.txt", "x");
        var refused = false;
        try { Kit.Deploy(bad, folder, "Code.exe", false, null, new[] { "data" }, (_, _, _) => { }, CancellationToken.None); } catch (InvalidDataException) { refused = true; }
        Check("deploy: an archive without the program leaves the folder whole", refused && File.ReadAllText(Path.Combine(folder, "Code.exe")) == "new");

        // a failure after the folder was set aside: everything goes back - the program, the owner's packages and commands
        var py = Path.Combine(scratch, "Python");
        Directory.CreateDirectory(Path.Combine(py, "Lib", "site-packages"));
        Directory.CreateDirectory(Path.Combine(py, "Scripts"));
        File.WriteAllText(Path.Combine(py, "python.exe"), "old");
        File.WriteAllText(Path.Combine(py, "Lib", "site-packages", "mine.py"), "the owner's");
        File.WriteAllText(Path.Combine(py, "Scripts", "mine.cmd"), "the owner's");
        var broken = Path.Combine(scratch, "python-broken.zip");
        // "Lib" is a file in this archive: Lib\site-packages cannot go over to the new build, after Scripts already did
        using (var zip = ZipFile.Open(broken, ZipArchiveMode.Create)) { Add(zip, "python.exe", "new"); Add(zip, "Lib", "a file"); }
        var halfway = false;
        try { Kit.Deploy(broken, py, "python.exe", false, null, new[] { "Scripts", Path.Combine("Lib", "site-packages") }, (_, _, _) => { }, CancellationToken.None); }
        catch (IOException) { halfway = true; }
        Check("deploy: a failure half-way gives the previous build back whole", halfway && File.ReadAllText(Path.Combine(py, "python.exe")) == "old"
            && File.Exists(Path.Combine(py, "Lib", "site-packages", "mine.py")) && File.Exists(Path.Combine(py, "Scripts", "mine.cmd")));
        Check("deploy: nothing of a failed run is left beside", !Directory.EnumerateDirectories(scratch, ".Python.*").Any());

        var previous=ComponentCare.Fingerprint(py,default);
        bool failedProbe=false;
        try
        {
            Kit.Deploy("probe",stage=>File.WriteAllText(Path.Combine(stage,"python.exe"),"new"),py,"python.exe",["Scripts"],
                verify:()=>throw new InvalidDataException("probe failed"));
        }
        catch(InvalidDataException){failedProbe=true;}
        Check("lifecycle: restore after probe, including carried scripts",failedProbe && previous==ComponentCare.Fingerprint(py,default));
        File.WriteAllText(Path.Combine(py,"python.exe"),"OLD");
        Check("lifecycle: same length changes the plan",previous.Hash!=ComponentCare.Fingerprint(py,default).Hash);
        File.WriteAllText(Path.Combine(py,"python.exe"),"old");

        // a folder beside that is called like a stage is someone else's
        var app = Path.Combine(scratch, "PortableApp");
        var theirs = Path.Combine(scratch, ".PortableApp.stage");
        Directory.CreateDirectory(theirs);
        File.WriteAllText(Path.Combine(theirs, "owner.txt"), "someone else's");
        try { Kit.Deploy(bad, app, "Code.exe", false, null, Array.Empty<string>(), (_, _, _) => { }, CancellationToken.None); } catch (InvalidDataException) { }
        Kit.Deploy(archive, app, "Code.exe", false, null, Array.Empty<string>(), (_, _, _) => { }, CancellationToken.None);
        Check("deploy: a folder beside with a stage's name stays, on a failure and on a success",
            File.Exists(Path.Combine(theirs, "owner.txt")) && File.ReadAllText(Path.Combine(app, "Code.exe")) == "new");

        // a file of the program held open: the folder is not touched at all
        var held = Path.Combine(scratch, "Held");
        Directory.CreateDirectory(held);
        File.WriteAllText(Path.Combine(held, "Code.exe"), "old");
        File.WriteAllText(Path.Combine(held, "lib.dll"), "old");
        var refusedHeld = false;
        using (new FileStream(Path.Combine(held, "lib.dll"), FileMode.Open, FileAccess.Read, FileShare.None))
            try { Kit.Deploy(archive, held, "Code.exe", false, null, Array.Empty<string>(), (_, _, _) => { }, CancellationToken.None); } catch (IOException) { refusedHeld = true; }
        Check("deploy: a program file held open leaves the folder as it was", refusedHeld && File.ReadAllText(Path.Combine(held, "Code.exe")) == "old"
            && File.Exists(Path.Combine(held, "lib.dll")) && !Directory.EnumerateDirectories(scratch, ".Held.*").Any());
    }

    if (Want("backup"))
    {
        var file = Path.Combine(scratch, "settings.json");
        File.WriteAllText(file, "one");
        Kit.Backup(file);
        File.WriteAllText(file, "two");
        Kit.Backup(file);
        Kit.Backup(file);
        var copies = Directory.GetFiles(scratch, "settings.json.*.bak").Select(File.ReadAllText).OrderBy(t => t).ToList();
        Check("backup: two in one minute keep both, the same twice makes one", copies.SequenceEqual(new[] { "one", "two" }), string.Join(",", copies));
    }

    if (Want("downloads"))
    {
        // a file in Download\ that does not match the published sum is never taken; one that does is taken without a download
        Directory.CreateDirectory(Paths.Downloads);
        const string pattern = @"^PowerShell-(\d+\.\d+\.\d+)-win-x64\.msi$";
        var name = "PowerShell-9.9.9-win-x64.msi";
        var path = Path.Combine(Paths.Downloads, name);
        var sum = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes("the right bytes"))).ToLowerInvariant();
        File.WriteAllText(path, "broken bytes");
        var refusedBad = false;
        try { await Kit.FetchAsync("http://127.0.0.1:9/none", name, pattern, sum, (_, _, _) => { }, CancellationToken.None); }
        catch (Exception ex) when (ex is not InvalidOperationException) { refusedBad = true; }
        Check("downloads: a file with a sum other than the published one is not taken and goes", refusedBad && !File.Exists(path));
        File.WriteAllText(path, "the right bytes");
        var taken = await Kit.FetchAsync("http://127.0.0.1:9/none", name, pattern, sum, (_, _, _) => { }, CancellationToken.None);
        Check("downloads: a file with the published sum is taken without a download", taken == path);
        // its sum is written down now: changed afterwards, it is not taken when the source cannot be reached
        File.WriteAllText(path, "changed later");
        var refusedChanged = false;
        try { await Kit.TakeOrDownloadAsync(pattern, "9.9.9", () => throw new System.Net.Http.HttpRequestException("no network")); }
        catch (InvalidDataException) { refusedChanged = true; }
        Check("downloads: with no network, a file changed since its check is not taken", refusedChanged);
    }

    if (Want("failures"))
    {
        // a Python whose pip says 25.0.1 and fails to update with 7
        var fake = Path.Combine(scratch, "fakepy");
        Directory.CreateDirectory(Path.Combine(fake, "Lib", "site-packages"));
        File.WriteAllText(Path.Combine(fake, "python.cmd"), "@echo off\r\nif \"%2\"==\"pip\" if \"%3\"==\"--version\" (echo pip 25.0.1 from here& exit /b 0)\r\nexit /b 7\r\n");
        var pipFailed = false;
        try { await PythonKit.UpgradePipAsync(Path.Combine(fake, "python.cmd"), CancellationToken.None); } catch (InvalidOperationException) { pipFailed = true; }
        Check("failures: pip that fails ends the operation failed, not 'already the latest'", pipFailed);
        // a VS Code whose code.cmd fails with 7
        var codeDir = Path.Combine(scratch, "fakecode");
        Directory.CreateDirectory(Path.Combine(codeDir, "bin"));
        File.WriteAllText(Path.Combine(codeDir, "bin", "code.cmd"), "@exit /b 7\r\n");
        var s = new Settings();
        s.SetFolder("vscode.portable", codeDir);
        var extensionsFailed = false;
        try { await VsCodeKit.UpdateExtensionsAsync(s, true, CancellationToken.None); } catch (InvalidOperationException) { extensionsFailed = true; }
        Check("failures: code --update-extensions that fails ends the operation failed", extensionsFailed);
    }

    if (Want("cli"))
    {
        bool Refused(params string[] a) => Cli.Parse(a, out _) != null;
        Check("cli: a mode with a typo is refused", Refused("--run", "pwsh", "download", "--mode", "portbale"));
        Check("cli: an unknown option is refused", Refused("--run", "pwsh", "download", "--froce"));
        Check("cli: --mode without its value is refused", Refused("--run", "pwsh", "install", "--mode"));
        Check("cli: an option twice is refused", Refused("--run", "pwsh", "install", "--force", "--force"));
        Check("cli: --state takes nothing more", Refused("--state", "--force"));
        Check("cli: an unknown section is refused", Refused("--run", "pwshh", "install"));
        Check("cli: a whole command is read", Cli.Parse(new[] { "--run", "python", "install", "--force", "--mode", "portable" }, out var command) == null
            && command is { Section: "python", Verb: "install", Mode: "portable", Force: true });
    }

    if (Want("git") && File.Exists(GitKit.SystemExe))
    {
        // the real git, a global config of this run only, the preset of the scratch copy
        var global = Path.Combine(scratch, "gitconfig-global");
        var before = (Environment.GetEnvironmentVariable("GIT_CONFIG_GLOBAL"), Environment.GetEnvironmentVariable("GIT_CONFIG_NOSYSTEM"));
        Environment.SetEnvironmentVariable("GIT_CONFIG_GLOBAL", global);
        Environment.SetEnvironmentVariable("GIT_CONFIG_NOSYSTEM", "1");
        var saved = File.ReadAllText(GitKit.Preset);
        try
        {
            File.WriteAllText(GitKit.Preset, "[core]\n\thooksPath = \"C:\\\\Audit Hooks\\\\\"\n");
            GitKit.ApplySettings(GitKit.SystemExe);
            var r = await Exec.RunAsync(GitKit.SystemExe, new[] { "config", "-f", global, "--get", "core.hookspath" });
            Check("git: a value with a backslash at its end is carried over as it is", r.Out.TrimEnd('\r', '\n') == @"C:\Audit Hooks\", r.Out.Trim());

            // an install sets again only the keys nobody changed since this program set them; the button sets the whole preset
            string Global(string key) => Exec.RunAsync(GitKit.SystemExe, new[] { "config", "-f", global, "--get", key }).GetAwaiter().GetResult().Out.TrimEnd('\r', '\n');
            File.WriteAllText(GitKit.Preset, "[pull]\n\trebase = false\n[fetch]\n\tprune = true\n");
            GitKit.ApplySettings(GitKit.SystemExe);
            await Exec.RunAsync(GitKit.SystemExe, new[] { "config", "-f", global, "pull.rebase", "true" });
            File.WriteAllText(GitKit.Preset, "[pull]\n\trebase = false\n[fetch]\n\tprune = false\n");
            GitKit.ApplySettings(GitKit.SystemExe, guarded: true);
            Check("git: an install keeps a key the owner changed and sets one nobody touched", Global("pull.rebase") == "true" && Global("fetch.prune") == "false",
                Global("pull.rebase") + " / " + Global("fetch.prune"));
            GitKit.ApplySettings(GitKit.SystemExe);
            Check("git: the button sets the whole preset", Global("pull.rebase") == "false");
        }
        finally
        {
            File.WriteAllText(GitKit.Preset, saved);
            Environment.SetEnvironmentVariable("GIT_CONFIG_GLOBAL", before.Item1);
            Environment.SetEnvironmentVariable("GIT_CONFIG_NOSYSTEM", before.Item2);
        }
    }

    if (Want("downloads"))
    {
        File.WriteAllText(Path.Combine(Paths.Downloads, "python-3.12.9-amd64.exe"), "9");
        File.WriteAllText(Path.Combine(Paths.Downloads, "python-3.12.10-amd64.exe"), "10");
        File.WriteAllText(Path.Combine(Paths.Downloads, "python-3.12.10-amd64.zip"), "zip");
        var list = Kit.Downloaded(@"^python-(3\.12\.\d+)-amd64\.exe$");
        Check("downloads: the newest by its version, not by its name", list.Count == 2 && list[0].Version == "3.12.10", string.Join(",", list.Select(l => l.Version)));
        Kit.DropOlder(@"^python-(3\.12\.\d+)-amd64\.exe$", list[0].Path);
        Check("downloads: the older of the same kind goes, the other kind stays",
            !File.Exists(Path.Combine(Paths.Downloads, "python-3.12.9-amd64.exe")) && File.Exists(Path.Combine(Paths.Downloads, "python-3.12.10-amd64.zip")));
    }

    if (Want("git"))
    {
        Check("git: a tag of a second build", GitKit.Normalize("v2.56.0.windows.2") == "2.56.0.2");
        Check("git: the first build has no fourth number", GitKit.Normalize("2.51.0.windows.1") == "2.51.0");
        Check("git: git --version", GitKit.Normalize("git version 2.56.0.windows.2") == "2.56.0.2");
        Check("git: back to the tag", GitKit.Tag("2.56.0.2") == "v2.56.0.windows.2" && GitKit.Tag("2.51.0") == "v2.51.0.windows.1");
        Check("git: 2.56.0.2 is newer than 2.56.0", Net.IsNewer("2.56.0.2", "2.56.0"));
        Check("git: user and credential keys are personal", GitKit.Personal("user.email", "a@b.c") && GitKit.Personal("credential.https://x.provider", "generic"));
        Check("git: a url with a login is personal", GitKit.Personal("remote.x.url", "https://me@github.com/x") && GitKit.Personal("http.extraheader", "AUTHORIZATION: x"));
        Check("git: core.autocrlf is not personal", !GitKit.Personal("core.autocrlf", "true"));
        var arguments = string.Join(' ', GitKit.Arguments(new Settings(), "x.log"));
        foreach (var key in new[] { "/VERYSILENT", "/o:PathOption=Cmd", "/o:EditorOption=VisualStudioCode", "/o:DefaultBranchOption=main", "/o:CRLFOption=CRLFAlways",
                                    "/o:UseCredentialManager=Enabled", "/o:CURLOption=WinSSL", "/o:EnableSymlinks=Disabled", "ext\\shellhere", "gitlfs", "windowsterminal" })
            Check("git: the installer is given " + key, arguments.Contains(key), arguments);
        Check("git: no desktop icon by default", !arguments.Contains("icons\\desktop"));
        var keys = GitKit.PresetKeys(null);
        Check("git: the preset is read without git", keys.Any(k => k.Key == "core.autocrlf" && k.Value == "true") && keys.Any(k => k.Key == "init.defaultbranch"), string.Join(",", keys.Select(k => k.Key)));
        Check("git: the preset holds nothing personal", keys.All(k => !GitKit.Personal(k.Key, k.Value)));
    }

    if (Want("terminal"))
    {
        Check("terminal: font names", TerminalKit.FontName("CascadiaCodeNFItalic.ttf") == "Cascadia Code NF Italic" && TerminalKit.FontName("CascadiaMonoPL.ttf") == "Cascadia Mono PL",
            TerminalKit.FontName("CascadiaCodeNFItalic.ttf"));
        Check("terminal: a font family is matched whole, not by its beginning",
            TerminalKit.FontEntryIs("Cascadia Mono (TrueType)", "Cascadia Mono") && TerminalKit.FontEntryIs("Cascadia Code Regular (TrueType)", "Cascadia Code")
            && TerminalKit.FontEntryIs("Cascadia Mono & Cascadia Mono Italic (TrueType)", "Cascadia Mono Italic")
            && !TerminalKit.FontEntryIs("Cascadia Code NF Italic (TrueType)", "Cascadia Code NF") && !TerminalKit.FontEntryIs("Cascadia Mono PL (TrueType)", "Cascadia Mono"));
        Check("terminal: three defaults with GUIDs", TerminalKit.Defaults.Length == 3 && TerminalKit.Defaults.All(d => Guid.TryParse(d.Console, out _) && Guid.TryParse(d.Terminal, out _)));
    }

    if (Want("ai"))
    {
        Check("ai: four agents, the exotic Antigravity CLI last", AiKit.Agents.Select(a => a.Id).SequenceEqual(new[] { "claude", "codex", "grok", "antigravity" })
            && AiKit.Agents.Select(a => a.Exotic).SequenceEqual(new[] { false, false, false, true }));
        Check("ai: their installers and versions over https", AiKit.Agents.All(a => a.Script.StartsWith("https://") && a.LatestUrl.StartsWith("https://")));
        Check("ai: every agent but the exotic one signs in and out by its own command", AiKit.Agents.Where(a => !a.Exotic).All(a => a.Login.Length > 0 && a.Logout.Length > 0));
        var picks = new Settings();
        Check("ai: the button below takes the three, not the exotic one, unless it is ticked",
            AiKit.Agents.Where(a => AiKit.Picked(picks, a)).Select(a => a.Id).SequenceEqual(new[] { "claude", "codex", "grok" }));
        Check("ai: the preset profile of PowerShell is there", File.Exists(PowerShellKit.PresetProfile));
        Check("ai: an update that reached the latest is done", AiKit.Judge("2.1.319", "2.1.322", "2.1.322") == AiKit.Outcome.Reached);
        Check("ai: an update that left the old version is stuck, whatever the command said", AiKit.Judge("2.1.319", "2.1.319", "2.1.322") == AiKit.Outcome.Stuck);
        Check("ai: an update that moved but is behind the latest is no failure", AiKit.Judge("2.1.319", "2.1.320", "2.1.322") == AiKit.Outcome.Moved);
        Check("ai: a version that cannot be read after an update is stuck", AiKit.Judge("2.1.319", "", "2.1.322") == AiKit.Outcome.Stuck);
        Check("ai: with no latest known there is nothing to compare with", AiKit.Judge("2.1.319", "2.1.319", "") == AiKit.Outcome.Reached);
        Check("ai: a fresh install behind the latest is no failure", AiKit.Judge("", "2.1.320", "2.1.322") == AiKit.Outcome.Moved);
    }

    if (Want("presets"))
    {
        // the author's settings at an install: a file changed since this program put it stays; one it put and nobody touched takes the preset again
        var target = Path.Combine(scratch, "machine", "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllText(target, "the owner's own");
        Check("presets: a file never put by this program is not taken for an edit", !Kit.ChangedSincePut(target));
        File.WriteAllText(target, "the author's");
        Kit.RememberPut(target);
        Check("presets: a file left as it was put is no edit", !Kit.ChangedSincePut(target));
        File.WriteAllText(target, "the author's, and a change of the owner");
        Check("presets: a file changed since it was put is an edit", Kit.ChangedSincePut(target));
        Check("presets: a file that is not there is no edit", !Kit.ChangedSincePut(Path.Combine(scratch, "machine", "none.json")));
        Check("presets: the record is kept in config, beside the choices", File.Exists(Path.Combine(scratch, "config", "presets.json")));
        Kit.RememberValue("git:test:pull.rebase", "false");
        Check("presets: a value left as it was set is no edit", !Kit.ValueChangedSincePut("git:test:pull.rebase", "false"));
        Check("presets: a value changed since it was set is an edit", Kit.ValueChangedSincePut("git:test:pull.rebase", "true"));
        Check("presets: a value never set by this program, or not set at all, is no edit",
            !Kit.ValueChangedSincePut("git:test:core.editor", "vim") && !Kit.ValueChangedSincePut("git:test:pull.rebase", null));
        Kit.RememberPut(target);
        Check("presets: a value record is not taken for a file that is gone", !Kit.ValueChangedSincePut("git:test:pull.rebase", "false")
            && File.ReadAllText(Path.Combine(scratch, "config", "presets.json")).Contains("git:test:pull.rebase"));
    }

    if (Want("update"))
    {
        var older = false;
        try { Kit.RefuseOlder("VS Code", "1.145.3", "1.140.0"); } catch (InvalidOperationException) { older = true; }
        Check("update: a portable build is not replaced by an older one", older);
        var others = true;
        try { Kit.RefuseOlder("VS Code", "1.145.3", "1.145.3"); Kit.RefuseOlder("VS Code", "1.140.0", "1.145.3"); Kit.RefuseOlder("VS Code", "", "1.145.3"); }
        catch { others = false; }
        Check("update: the same version, a newer one and an empty folder unpack", others);
        var olderGit = false;
        try { Kit.RefuseOlder("Git", GitKit.Normalize("git version 2.56.0.windows.2"), Net.Number("PortableGit-2.56.0-64-bit.7z.exe")); } catch (InvalidOperationException) { olderGit = true; }
        var sameGit = true;
        try { Kit.RefuseOlder("Git", GitKit.Normalize("2.56.0.windows.2"), Net.Number("PortableGit-2.56.0.2-64-bit.7z.exe")); } catch { sameGit = false; }
        Check("update: PortableGit of the first build is older than its second one, the same build unpacks again", olderGit && sameGit);
        var olderPython = false;
        try { Kit.RefuseOlder("Python", "3.12.10", Net.Number("python-3.12.9-amd64.zip")); } catch (InvalidOperationException) { olderPython = true; }
        Check("update: a portable Python is not replaced by an older release of its line", olderPython);

        var russian = "Найдено Windows Terminal [Microsoft.WindowsTerminal]\r\nВерсия: 1.25.2733.0\r\nИздатель: Microsoft\r\nURL-адрес издателя: https://www.microsoft.com\r\n";
        Check("update: the version in the answer of winget show, whatever its language", TerminalKit.WingetVersion(russian) == "1.25.2733.0"
            && TerminalKit.WingetVersion("Found Windows Terminal [Microsoft.WindowsTerminal]\nVersion: 1.26.100.0\nPublisher Url: https://www.microsoft.com\n") == "1.26.100.0"
            && TerminalKit.WingetVersion("No package found matching input criteria.") == "", TerminalKit.WingetVersion(russian));

        // the installed terminal comes from WinGet, the portable one from GitHub: each against its own source
        Versions.Put("terminal", new Latest("1.25.3131.0"));
        Versions.Put(TerminalKit.WingetKey, new Latest("1.25.2733.0"));
        var s = new Settings { Modes = { ["terminal"] = "system" } };
        Check("update: the installed terminal is measured against WinGet", TerminalKit.State(s).Latest == "1.25.2733.0", TerminalKit.State(s).Latest);
        s.Modes["terminal"] = "portable";
        Check("update: the portable terminal is measured against GitHub", TerminalKit.State(s).Latest == "1.25.3131.0", TerminalKit.State(s).Latest);
        var wt = Path.Combine(scratch, "wt-build");
        Directory.CreateDirectory(wt);
        File.WriteAllText(Path.Combine(wt, "WindowsTerminal.exe"), "x");
        Check("update: a portable terminal without its release has none to compare", TerminalKit.PortableRelease(wt) == "");

        Check("update: VS Code with no uninstall entry, in Program Files, is the machine's",
            VsCodeKit.InstalledKind(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "No Such VS Code", "Code.exe")) == "system");
        Check("update: VS Code with no uninstall entry, in the profile, is the user's",
            VsCodeKit.InstalledKind(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "No Such VS Code", "Code.exe")) == "user");
    }

    if (live && Want("live"))
    {
        foreach (var (name, ask) in new (string, Func<Task<Latest?>>)[]
        {
            ("Git", () => GitKit.LatestAsync(CancellationToken.None)),
            ("GitHub CLI", () => GhKit.LatestAsync(CancellationToken.None)),
            ("Claude Code", () => AiKit.LatestAsync(AiKit.Agents[0], CancellationToken.None)),
            ("Codex", () => AiKit.LatestAsync(AiKit.Agents[1], CancellationToken.None)),
            ("Grok", () => AiKit.LatestAsync(AiKit.Agents[2], CancellationToken.None)),
            ("Antigravity CLI", () => AiKit.LatestAsync(AiKit.Agents[3], CancellationToken.None)),
        })
        {
            var latest = await ask();
            Check("live: " + name + " answers", latest != null && latest.Version.Length > 0, latest?.Version ?? "no answer");
        }
    }

    if (live && Want("live"))
    {
        foreach (var (name, ask) in new (string, Func<Task<Latest?>>)[]
        {
            ("PowerShell", () => PowerShellKit.LatestAsync(CancellationToken.None)),
            ("Windows Terminal", () => TerminalKit.LatestAsync(CancellationToken.None)),
            ("Python 3.12 installer", () => PythonKit.LatestAsync("exe", "3.12", CancellationToken.None)),
            ("Python 3.13 installer", () => PythonKit.LatestAsync("exe", "3.13", CancellationToken.None)),
            ("Python 3.14 installer", () => PythonKit.LatestAsync("exe", "3.14", CancellationToken.None)),
            ("Python 3.14 archive", () => PythonKit.LatestAsync("zip", "3.14", CancellationToken.None)),
            ("VS Code archive", () => VsCodeKit.LatestAsync("zip", CancellationToken.None)),
        })
        {
            var latest = await ask();
            Check("live: " + name + " answers", latest != null && latest.Version.Length > 0, latest?.Version ?? "no answer");
        }
        var code = await VsCodeKit.LatestAsync("system", CancellationToken.None);
        Check("live: VS Code gives a SHA-256", code != null && code.Sha256.Length == 64);
        var msi = await PowerShellKit.LatestMsiAsync(CancellationToken.None);
        Check("live: PowerShell gives the newest release with an MSI", msi != null && msi.Url.EndsWith("-win-x64.msi"), msi?.Version ?? "no answer");
        var winget = await TerminalKit.WingetLatestAsync(CancellationToken.None);
        Check("live: WinGet gives the latest Windows Terminal", winget != null && winget.Version.Length > 0, winget?.Version ?? "no answer");
    }
}
catch (Exception ex)
{
    failed++;
    Console.WriteLine("FAIL  the checks broke: " + ex);
}
finally
{
    try { Directory.Delete(scratch, true); } catch { }
}

Console.WriteLine();
Console.WriteLine($"{passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;

static void Add(ZipArchive zip, string name, string text)
{
    var entry = zip.CreateEntry(name);
    using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
    writer.Write(text);
}

static void CopyTree(string from, string to)
{
    Directory.CreateDirectory(to);
    foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
    {
        var target = Path.Combine(to, Path.GetRelativePath(from, file));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(file, target, true);
    }
}
