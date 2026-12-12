using System.Diagnostics.Eventing.Reader;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace LinpackOC.Services;

/// <summary>Hardware errors Windows logged during a test.</summary>
/// <param name="Cpu">Machine-check and memory errors: a sign of an unstable CPU or memory overclock.</param>
/// <param name="Pcie">PCI Express errors: usually a graphics card, SSD or riser, not the CPU overclock.</param>
public sealed record HardwareErrors(int Cpu, int Pcie);

public static partial class SystemInfo
{
    public static string AppVersion =>
        typeof(SystemInfo).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "";

    public static string CpuName =>
        (Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null) as string ?? "CPU").Trim();

    public static string DataFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LinpackOC");

    /// <summary>Physical memory free right now, in bytes.</summary>
    public static ulong AvailableMemory
    {
        get
        {
            var m = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
            return GlobalMemoryStatusEx(ref m) ? m.AvailPhys : ulong.MaxValue;
        }
    }

    /// <summary>WHEA events since the given time; null when the log cannot be read.</summary>
    public static HardwareErrors? HardwareErrorsSince(DateTime start)
    {
        var ids = EventIds("Provider[@Name='Microsoft-Windows-WHEA-Logger']", start, DateTime.MaxValue);
        if (ids == null) return null;
        int pcie = ids.Count(id => id == 17);   // "A corrected hardware error has occurred ... PCI Express"
        return new HardwareErrors(ids.Count - pcie, pcie);
    }

    /// <summary>
    /// True when the PC went down without a clean shutdown (Kernel-Power 41: crash, hang or reset)
    /// in the same Windows session as the given time.
    /// </summary>
    public static bool WentDownAfter(DateTime time)
    {
        var boot = DateTime.Now - TimeSpan.FromMilliseconds(Environment.TickCount64);
        if (time >= boot) return false;                                   // still the same session: the app was killed
        var unclean = EventIds("Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=41", boot.AddMinutes(-2), DateTime.MaxValue);
        if (unclean is not { Count: > 0 }) return false;
        var boots = EventIds("Provider[@Name='Microsoft-Windows-Kernel-General'] and EventID=12", time, boot.AddMinutes(-2));
        return boots is { Count: 0 };                                     // no other start in between
    }

    static List<int>? EventIds(string filter, DateTime from, DateTime to)
    {
        try
        {
            string range = $"TimeCreated[@SystemTime>='{Utc(from)}'" + (to == DateTime.MaxValue ? "]" : $" and @SystemTime<='{Utc(to)}']");
            var query = new EventLogQuery("System", PathType.LogName, $"*[System[{filter} and {range}]]");
            using var reader = new EventLogReader(query);
            var ids = new List<int>();
            for (EventRecord? e; (e = reader.ReadEvent()) != null; e.Dispose()) ids.Add(e.Id);
            return ids;
        }
        catch (Exception e) when (e is EventLogException or UnauthorizedAccessException) { return null; }
    }

    static string Utc(DateTime t) => t.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture);

    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStatus
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalMemoryStatusEx(ref MemoryStatus status);
}
