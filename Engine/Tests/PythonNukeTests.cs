using AudionSystemManager.Core;
using AudionSystemManager.Kits;

internal static class PythonNukeTests
{
    internal static async Task Run(string project, string scratch, Action<string,bool> check)
    {
        void Test(string name, bool pass) => check("Python Nuke: " + name, pass);
        static bool Refuses(Action action)
        {
            try { action(); return false; }
            catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or ArgumentOutOfRangeException) { return true; }
        }
        var audit = PythonNuke.Parse("[Found] WinGet  Python.Python.3.12\nCount=1", true, false);
        Test("audit can never apply",Refuses(()=>PythonNuke.ApplyArgs(audit,"NUKE")));
        Test("rejects incomplete output",Refuses(()=>PythonNuke.Parse("Count=1",false,false)));
        var text = "[Plan] Recycle  C:\\Python312\r\nCount=1\r\nPlanHash=" + new string('A',64);
        var plan = PythonNuke.Parse(text,false,false);
        Test("requires exact confirmation", Refuses(()=>PythonNuke.ApplyArgs(plan,"nuke")));
        Test("no additional shell arguments", Refuses(()=>PythonNuke.ApplyArgs(plan with {Hash=plan.Hash+" -Extra"},"NUKE")));
        Test("WinGet policy follows preview", !PythonNuke.ApplyArgs(plan,"NUKE").Contains("-KeepWinget") &&
            PythonNuke.ApplyArgs(PythonNuke.Parse(text,false,true),"NUKE").Contains("-KeepWinget"));
        Test("one version only",PythonNuke.UninstallLineArgs("3.13").SequenceEqual(
            new[]{"uninstall","--id","Python.Python.3.13","--exact","--source","winget"}) &&
            Refuses(()=>PythonNuke.UninstallLineArgs("3.12*")));

        // Parse the production file, load only the read-only path guard and exercise it on fixtures.
        var script = Path.Combine(project,@"Source\PythonNuke\Invoke-PythonNuke.ps1");
        var root = Path.Combine(scratch,"Python312");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root,"python.exe"),"test");
        var probe = """
            $ErrorActionPreference='Stop'
            $ast=[Management.Automation.Language.Parser]::ParseFile($env:TEST_SCRIPT,[ref]$null,[ref]$null)
            $guard=$ast.Find({param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Assert-SafePath'},$true)
            . ([scriptblock]::Create($guard.Extent.Text))
            Assert-SafePath $env:TEST_ROOT
            [IO.File]::WriteAllText((Join-Path $env:TEST_ROOT 'pyvenv.cfg'),'test')
            try { Assert-SafePath $env:TEST_ROOT } catch { if ($_.Exception.Message -like 'Project*') { exit 0 } }
            exit 1
            """;
        var shell = Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
        var result = await Exec.RunAsync(shell,new[]{"-NoProfile","-NonInteractive","-EncodedCommand",
            Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(probe))},
            environment:new Dictionary<string,string>{{"TEST_SCRIPT",script},{"TEST_ROOT",root}},timeoutMs:15000);
        Test("venv blocks recycling",result.Ok && File.Exists(Path.Combine(root,"python.exe")));
    }
}
