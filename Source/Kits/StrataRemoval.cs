using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AudionSystemManager.Kits;

internal static class StrataRemoval
{
    // NSIS copies the wizard to a temporary directory, starts it and exits.
    // Keep the launcher handle open and follow its children, never a global Un.exe by name.
    internal static async Task<bool> WaitAsync(Process launcher,string folder,Func<bool> registered)
    {
        await launcher.WaitForExitAsync();
        if(launcher.ExitCode!=0) return false;
        var started=launcher.StartTime;
        var exited=launcher.ExitTime;
        var ok=true;
        foreach(var pid in Children(launcher.Id))
        {
            using var child=OpenChild(pid,started,exited);
            if(child==null) continue;
            await child.WaitForExitAsync();
            ok &= child.ExitCode==0;
        }
        return ok && !File.Exists(Path.Combine(folder,StrataDesktop.Executable)) && !registered();
    }

    static Process? OpenChild(int pid,DateTime started,DateTime exited)
    {
        Process? child=null;
        try
        {
            child=Process.GetProcessById(pid);
            var time=child.StartTime;
            if(time>=started && time<=exited) return child;
        }
        catch(ArgumentException) { } // Already gone. Verify the actual installation below.
        catch(InvalidOperationException) { }
        catch { child?.Dispose(); throw; }
        child?.Dispose();
        return null;
    }

    static List<int> Children(int parent)
    {
        using var snapshot=CreateToolhelp32Snapshot(2 /* TH32CS_SNAPPROCESS */,0);
        if(snapshot.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
        var entry=new ProcessEntry { Size=Marshal.SizeOf<ProcessEntry>() };
        var result=new List<int>();
        if(!Process32FirstW(snapshot,ref entry)) throw new Win32Exception(Marshal.GetLastWin32Error());
        do
        {
            if(entry.ParentId==parent) result.Add(entry.Id);
        } while(Process32NextW(snapshot,ref entry));
        var error=Marshal.GetLastWin32Error();
        if(error!=18 /* ERROR_NO_MORE_FILES */) throw new Win32Exception(error);
        return result;
    }

    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct ProcessEntry
    {
        public int Size,Usage,Id;
        public nuint Heap;
        public int Module,Threads,ParentId,Priority,Flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string? Name;
    }
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern SafeFileHandle CreateToolhelp32Snapshot(int flags,int pid);
    [DllImport("kernel32.dll",SetLastError=true,ExactSpelling=true)]
    static extern bool Process32FirstW(SafeFileHandle snapshot,ref ProcessEntry entry);
    [DllImport("kernel32.dll",SetLastError=true,ExactSpelling=true)]
    static extern bool Process32NextW(SafeFileHandle snapshot,ref ProcessEntry entry);
}
