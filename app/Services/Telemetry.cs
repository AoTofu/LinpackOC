using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace LinpackOC.Services;

/// <summary>Effective clock (MHz) and power (W), keyed by logical processor number.</summary>
public sealed record Sample(Dictionary<int, double> Mhz, Dictionary<int, double> CoreWatts, double? PackageWatts);

/// <summary>Driver-free sensor readings through Windows performance counters.</summary>
public sealed partial class Telemetry : IDisposable
{
    const uint FmtDouble = 0x200, FmtNoCap100 = 0x8000, MoreData = 0x800007D2;
    nint query, perf, freq, power;

    public Telemetry()
    {
        if (PdhOpenQueryW(null, 0, out query) != 0) { query = 0; return; }
        PdhAddEnglishCounterW(query, @"\Processor Information(*)\% Processor Performance", 0, out perf);
        PdhAddEnglishCounterW(query, @"\Processor Information(*)\Processor Frequency", 0, out freq);
        PdhAddEnglishCounterW(query, @"\Energy Meter(*)\Power", 0, out power);
        PdhCollectQueryData(query);
    }

    public Sample? Read()
    {
        if (query == 0 || PdhCollectQueryData(query) != 0) return null;
        var mhz = new Dictionary<int, double>();
        var baseMhz = Values(freq);
        foreach (var (name, pct) in Values(perf))
            if (name.StartsWith("0,", StringComparison.Ordinal) && int.TryParse(name.AsSpan(2), out int lp) && baseMhz.TryGetValue(name, out double b) && pct > 0)
                mhz[lp] = b * pct / 100;

        var watts = new Dictionary<int, double>();
        double? package = null;
        foreach (var (name, mw) in Values(power))
        {
            if (name.EndsWith("_pkg", StringComparison.OrdinalIgnoreCase)) package = (package ?? 0) + mw / 1000;
            else if (CoreName().Match(name) is { Success: true } m) watts[int.Parse(m.Groups[1].Value)] = mw / 1000;
        }
        return new Sample(mhz, watts, package);
    }

    static Dictionary<string, double> Values(nint counter)
    {
        var result = new Dictionary<string, double>();
        uint size = 0;
        if (counter == 0 || PdhGetFormattedCounterArrayW(counter, FmtDouble | FmtNoCap100, ref size, out _, 0) != MoreData) return result;
        nint buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArrayW(counter, FmtDouble | FmtNoCap100, ref size, out uint count, buffer) != 0) return result;
            for (int i = 0; i < count; i++)
            {
                nint item = buffer + i * 24;   // PDH_FMT_COUNTERVALUE_ITEM_W on x64
                if (Marshal.ReadInt32(item + 8) is not (0 or 1)) continue;
                if (Marshal.PtrToStringUni(Marshal.ReadIntPtr(item)) is { } name)
                    result[name] = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(item + 16));
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
        return result;
    }

    public void Dispose()
    {
        if (query != 0) PdhCloseQuery(query);
        query = 0;
    }

    [GeneratedRegex(@"_core(\d+)_core$", RegexOptions.IgnoreCase)]
    private static partial Regex CoreName();

    [LibraryImport("pdh.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint PdhOpenQueryW(string? source, nint user, out nint query);
    [LibraryImport("pdh.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint PdhAddEnglishCounterW(nint query, string path, nint user, out nint counter);
    [LibraryImport("pdh.dll")]
    private static partial uint PdhCollectQueryData(nint query);
    [LibraryImport("pdh.dll")]
    private static partial uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint size, out uint count, nint buffer);
    [LibraryImport("pdh.dll")]
    private static partial uint PdhCloseQuery(nint query);
}
