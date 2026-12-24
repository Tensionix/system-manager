using System;
using System.Runtime.InteropServices;

namespace AudionSystemManager.Core;

/// <summary>
/// The Windows service manager asked directly, for the state of one service (WinRM, for the remoting of PowerShell). sc.exe prints its answer
/// in the language of Windows, so its text cannot be parsed; the API answers with numbers, the same on every system.
/// </summary>
public static class Scm
{
    const uint ManagerConnect = 0x0001;
    const uint ServiceQueryStatus = 0x0004;
    const int ErrorServiceDoesNotExist = 1060;

    [StructLayout(LayoutKind.Sequential)]
    struct ServiceStatus
    {
        public uint ServiceType, CurrentState, ControlsAccepted, Win32ExitCode, ServiceSpecificExitCode, CheckPoint, WaitHint;
    }

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr OpenSCManagerW(string? machine, string? database, uint access);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr OpenServiceW(IntPtr manager, string name, uint access);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool QueryServiceStatus(IntPtr service, out ServiceStatus status);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool CloseServiceHandle(IntPtr handle);

    static string Name(uint state) => state switch
    {
        1 => "STOPPED", 2 => "START_PENDING", 3 => "STOP_PENDING", 4 => "RUNNING", 5 => "CONTINUE_PENDING", 6 => "PAUSE_PENDING", 7 => "PAUSED", _ => "UNKNOWN",
    };

    /// <summary>RUNNING, STOPPED, STOP_PENDING... ; "" - there is no such service; UNKNOWN - it exists but cannot be asked.</summary>
    public static string State(string service)
    {
        var manager = OpenSCManagerW(null, null, ManagerConnect);
        if (manager == IntPtr.Zero) return "UNKNOWN";
        try
        {
            var handle = OpenServiceW(manager, service, ServiceQueryStatus);
            if (handle == IntPtr.Zero) return Marshal.GetLastWin32Error() == ErrorServiceDoesNotExist ? "" : "UNKNOWN";
            try { return QueryServiceStatus(handle, out var status) ? Name(status.CurrentState) : "UNKNOWN"; }
            finally { CloseServiceHandle(handle); }
        }
        finally { CloseServiceHandle(manager); }
    }
}
