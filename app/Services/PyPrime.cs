using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace LinpackOC.Services;

/// <summary>One line of PYPrime's output that matters to the app.</summary>
public sealed record PrimeEvent(string Kind, int Run, int Step = 0, double Seconds = 0, bool Valid = false, ulong Prime = 0);

/// <summary>
/// Runs the official PYPrime 2.2 benchmark (MIT License, by Jaakko P., github.com/mbntr/PYPrime-2.x)
/// unchanged, so its times are directly comparable with scores other people post.
/// </summary>
public sealed partial class PyPrime
{
    Process? process;

    public static string Folder => Path.Combine(AppContext.BaseDirectory, "engine", "pyprime");
    public static string ExePath => Path.Combine(Folder, "PYPrime.exe");

    /// <summary>Bytes the sieve needs for a size such as "2B".</summary>
    public static ulong SieveBytes(string size) => Limit(size) / 8 + 1;

    static ulong Limit(string size) => size switch
    {
        "32M" => 32_000_000, "64M" => 64_000_000, "128M" => 128_000_000, "256M" => 256_000_000, "512M" => 512_000_000,
        "1B" => 1_024_000_000, "2B" => 2_048_000_000, "4B" => 4_096_000_000, "8B" => 8_192_000_000,
        "16B" => 16_384_000_000, "32B" => 32_768_000_000,
        _ => throw new ArgumentException(size),
    };

    /// <summary>
    /// The score PYPrime prints: the mean of the runs within one standard deviation of the mean
    /// (numpy.std, population), so a single disturbed run does not spoil it.
    /// </summary>
    public static double Score(IReadOnlyList<double> times)
    {
        if (times.Count == 0) return 0;
        double mean = times.Average(), std = Math.Sqrt(times.Sum(t => (t - mean) * (t - mean)) / times.Count);
        var kept = times.Where(t => t >= mean - std && t <= mean + std).ToList();
        return kept.Count > 0 ? kept.Average() : mean;
    }

    /// <summary>
    /// The core to run on: a performance core (Intel hybrid), and among those the one Windows ranks
    /// fastest (the "starred" core of Ryzen CPUs). Returns the logical processor and the physical core
    /// number as the LINPACK page counts them.
    /// </summary>
    public static (int Lp, int Core) BestCore()
    {
        var sets = CpuSets().Where(c => c.Group == 0 && c.Lp < 64).ToList();
        if (sets.Count == 0) return (0, 0);
        var cores = sets.GroupBy(c => c.CoreIndex).Select(g => g.OrderBy(c => c.Lp).First()).OrderBy(c => c.Lp).ToList();
        var best = cores.OrderByDescending(c => c.Efficiency).ThenByDescending(c => c.Scheduling)
                        .ThenBy(c => c.Lp == 0 ? 1 : 0)   // core 0 also serves most interrupts
                        .ThenBy(c => c.Lp).First();
        return (best.Lp, cores.IndexOf(best));
    }

    /// <summary>Runs the benchmark; returns the exit code. Events are raised on the caller's thread.</summary>
    public async Task<int> RunAsync(string size, int runs, int lp, Action<PrimeEvent> onEvent, Action onStarted)
    {
        var info = new ProcessStartInfo(ExePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            WorkingDirectory = Folder,
        };
        info.ArgumentList.Add(size);
        info.ArgumentList.Add($"{runs}");
        info.Environment["PYTHONUNBUFFERED"] = "1";     // otherwise the progress arrives only at the end
        info.Environment["PYTHONIOENCODING"] = "utf-8";

        using var p = Process.Start(info)!;
        process = p;
        Engine.Adopt(p);
        try
        {
            // what PYPrime's own run.bat does: high priority, one core
            p.PriorityClass = ProcessPriorityClass.High;
            p.ProcessorAffinity = (nint)(1L << lp);
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        onStarted();
        // PYPrime waits for ENTER before it starts and again before it exits
        await p.StandardInput.WriteLineAsync();
        await p.StandardInput.WriteLineAsync();
        p.StandardInput.Close();
        _ = p.StandardError.ReadToEndAsync();

        int done = 0;
        try
        {
            // the progress bar ends with \r, which ReadLine also treats as the end of a line
            while (await p.StandardOutput.ReadLineAsync() is { } raw)
            {
                string line = Ansi().Replace(raw, "");
                if (StepLine().Match(line) is { Success: true } s)
                    onEvent(new PrimeEvent("step", done + 1, int.Parse(s.Groups[1].Value), Number(s.Groups[2].Value)));
                else if (RunLine().Match(line) is { Success: true } r)
                {
                    done++;
                    onEvent(new PrimeEvent("run", int.Parse(r.Groups[1].Value), 0, Number(r.Groups[3].Value),
                        r.Groups[2].Value == "VALID", ulong.Parse(r.Groups[4].Value.Replace(",", ""))));
                }
            }
            await p.WaitForExitAsync();
            return p.ExitCode;
        }
        finally
        {
            process = null;
            try { if (!p.HasExited) p.Kill(true); }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
    }

    public void Kill()
    {
        try { process?.Kill(true); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    static double Number(string s) => double.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

    [GeneratedRegex(@"\x1b\[[0-9;]*m")]
    private static partial Regex Ansi();
    [GeneratedRegex(@"\|\s*step (\d+) -+ ([\d.]+) s")]
    private static partial Regex StepLine();
    [GeneratedRegex(@"Run (\d+)\s+(VALID|INVALID)\s+-+ Completed in ([\d.]+) s; Prime: ([\d,]+)")]
    private static partial Regex RunLine();

    // ---- CPU sets: core ranking without a driver

    readonly record struct CpuSet(int Group, int Lp, int CoreIndex, int Efficiency, int Scheduling);

    static List<CpuSet> CpuSets()
    {
        var list = new List<CpuSet>();
        GetSystemCpuSetInformation(0, 0, out int len, 0, 0);
        if (len <= 0) return list;
        nint buffer = Marshal.AllocHGlobal(len);
        try
        {
            if (!GetSystemCpuSetInformation(buffer, len, out len, 0, 0)) return list;
            for (int off = 0; off + 24 <= len;)
            {
                int size = Marshal.ReadInt32(buffer, off);
                if (size <= 0) break;
                // SYSTEM_CPU_SET_INFORMATION: Size, Type, Id, Group(2), LogicalProcessorIndex, CoreIndex, LastLevelCacheIndex,
                // NumaNodeIndex, EfficiencyClass, AllFlags, SchedulingClass
                if (Marshal.ReadInt32(buffer, off + 4) == 0)   // CpuSetInformation
                    list.Add(new CpuSet(Marshal.ReadInt16(buffer, off + 12), Marshal.ReadByte(buffer, off + 14), Marshal.ReadByte(buffer, off + 15),
                        Marshal.ReadByte(buffer, off + 18), Marshal.ReadByte(buffer, off + 20)));
                off += size;
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
        return list;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemCpuSetInformation(nint info, int length, out int returned, nint process, int flags);
}
