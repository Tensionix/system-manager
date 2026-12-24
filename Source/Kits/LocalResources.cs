using System.Runtime.InteropServices;

namespace AudionSystemManager.Kits;

internal static class LocalResources
{
    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStatus
    {
        public uint Length, Load;
        public ulong Total, Available, TotalPage, AvailablePage, TotalVirtual, AvailableVirtual, Extended;
    }

    [DllImport("kernel32.dll")]
    static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    internal static string Capacity(double free, double total) =>
        free>=0 && total>0 && free<=total ? $"{free:N1} / {total:N1} GiB" : "—";

    internal static int AvailableGiB()
    {
        var status=new MemoryStatus{Length=(uint)Marshal.SizeOf<MemoryStatus>()};
        return GlobalMemoryStatusEx(ref status) ? (int)(status.Available>>30) : 0;
    }

    internal static string Ram()
    {
        var status=new MemoryStatus{Length=(uint)Marshal.SizeOf<MemoryStatus>()};
        return GlobalMemoryStatusEx(ref status) ? Capacity(status.Available/1073741824d,status.Total/1073741824d) : "—";
    }

    internal static string Disk(string folder, LocalAiStorage.Volume[] known, string fallback)
    {
        try
        {
            if (folder.Length<3 || !char.IsAsciiLetter(folder[0]) || folder[1]!=':' || !Path.IsPathFullyQualified(folder))
                return fallback+" —";
            var root=Path.GetPathRoot(Path.GetFullPath(folder))!;
            var drive=new DriveInfo(root);
            if (drive.DriveType!=DriveType.Fixed || !drive.IsReady) return fallback+" —";
            var kind=known.FirstOrDefault(x=>x.Root.Equals(root,StringComparison.OrdinalIgnoreCase))?.Kind;
            var label=kind=="NVMe" ? "NVMe" : kind=="SSD" ? "SSD" : fallback;
            return $"{label} {root[..2]}  {Capacity(drive.AvailableFreeSpace/1073741824d,drive.TotalSize/1073741824d)}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { return fallback+" —"; }
    }
}
