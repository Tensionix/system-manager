using System.Diagnostics;
using AudionSystemManager.Core;
using AudionSystemManager.Kits;

internal static class StrataRemovalTests
{
    internal static Process Start(string mode,string signal,string result)
    {
        var exe=Environment.ProcessPath!;
        var info=new ProcessStartInfo(exe)
        {
            UseShellExecute=mode=="--strata-test-launcher",CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden
        };
        if(Path.GetFileNameWithoutExtension(exe).Equals("dotnet",StringComparison.OrdinalIgnoreCase))
            info.ArgumentList.Add(typeof(StrataRemovalTests).Assembly.Location);
        foreach(var arg in new[]{mode,signal,result}) info.ArgumentList.Add(arg);
        return Process.Start(info)!;
    }

    internal static async Task Run(Action<string,bool> check)
    {
        foreach(var en in new[]{false,true})
        {
            var warning=StrataDesktop.RemovalWarning(LocalAiKit.StrataPortable,"control",en);
            check("Strata shared data warning "+(en?"EN":"RU"),warning.Contains("Also remove my Strata data") &&
                warning.Contains(en?"unchecked":"Не ставь") && warning.Contains(en?"Portable":"портативная"));
            check("Strata standalone CLI shares data",StrataDesktop.RemovalWarning("standalone",null,en).Contains("Also remove my Strata data"));
            check("Strata bundled warning retained",StrataDesktop.RemovalWarning("control","CONTROL",en).Contains("CLI"));
            check("Strata no CLI warning without Terminal",StrataDesktop.RemovalWarning(null,null,en)=="");
        }
        var folder=Directory.CreateDirectory(Path.Combine(Paths.Root,"fake-desktop")).FullName;
        async Task<bool> Removed(bool registered=false,string result="0")
        {
            var signal="strata-uninstall-test-"+Guid.NewGuid().ToString("N");
            using var done=new EventWaitHandle(false,EventResetMode.ManualReset,signal);
            using var launcher=Start("--strata-test-launcher",signal,result);
            var removed=await StrataRemoval.WaitAsync(launcher,folder,()=>registered).WaitAsync(TimeSpan.FromSeconds(15));
            check("Strata waits for delegated wizard",done.WaitOne(0));
            return removed;
        }
        check("Strata removal confirmed after wizard",await Removed());
        check("Strata registration remains",!await Removed(registered:true));
        check("Strata wizard failed",!await Removed(result:"1"));
        File.WriteAllText(Path.Combine(folder,StrataDesktop.Executable),"test");
        check("Strata executable remains",!await Removed());
    }
}
