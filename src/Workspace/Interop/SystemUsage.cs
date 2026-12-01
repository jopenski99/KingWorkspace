using System.Runtime.InteropServices;

namespace Workspace.Interop;

/// <summary>Whole-machine CPU load (delta between two GetSystemTimes samples) and physical memory use.</summary>
internal sealed class SystemUsage
{
    private ulong _lastIdle, _lastKernel, _lastUser;
    private bool _primed;

    /// <summary>CPU busy percentage since the previous call (0 on the first call).</summary>
    public double SampleCpu()
    {
        if (!GetSystemTimes(out var idleFt, out var kernelFt, out var userFt)) return 0;
        ulong idle = ToUlong(idleFt), kernel = ToUlong(kernelFt), user = ToUlong(userFt);
        double result = 0;
        if (_primed)
        {
            // Kernel time includes idle time.
            var total = (kernel - _lastKernel) + (user - _lastUser);
            var idleDelta = idle - _lastIdle;
            if (total > 0) result = Math.Clamp(100.0 * (total - idleDelta) / total, 0, 100);
        }
        (_lastIdle, _lastKernel, _lastUser, _primed) = (idle, kernel, user, true);
        return result;
    }

    /// <summary>Used and total physical memory in bytes.</summary>
    public static (ulong Used, ulong Total) SampleMemory()
    {
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(ref status)) return (0, 0);
        return (status.TotalPhys - status.AvailPhys, status.TotalPhys);
    }

    private static ulong ToUlong(FileTime t) => ((ulong)t.High << 32) | t.Low;

    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime
    {
        public uint Low;
        public uint High;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out FileTime idle, out FileTime kernel, out FileTime user);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);
}
