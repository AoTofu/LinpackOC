using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LinpackOC.Services;

/// <summary>One JSON line from linpack-engine.exe.</summary>
public sealed class EngineEvent
{
    [JsonPropertyName("e")] public string Kind { get; set; } = "";
    [JsonPropertyName("p")] public string Phase { get; set; } = "";
    [JsonPropertyName("msg")] public string Message { get; set; } = "";
    [JsonPropertyName("lib")] public string Library { get; set; } = "";
    [JsonPropertyName("kernel")] public string Kernel { get; set; } = "";
    [JsonPropertyName("lp")] public int[] LogicalProcessors { get; set; } = [];
    [JsonPropertyName("i")] public int Core { get; set; }
    [JsonPropertyName("t")] public double Time { get; set; }
    [JsonPropertyName("f")] public double Fraction { get; set; }
    [JsonPropertyName("gf")] public double Gflops { get; set; }
    [JsonPropertyName("sec")] public double Seconds { get; set; }
    [JsonPropertyName("res")] public double Residual { get; set; }
    [JsonPropertyName("info")] public int Info { get; set; }
    [JsonPropertyName("hash")] public string Hash { get; set; } = "";
    [JsonPropertyName("fmt")] public int Format { get; set; }
    [JsonPropertyName("groups")] public int Groups { get; set; } = 1;
}

/// <summary>Runs the benchmark in a child process so that an OC crash cannot take the GUI down.</summary>
public sealed partial class Engine
{
    static readonly JsonSerializerOptions Json = new() { NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };
    static readonly nint Job = CreateKillOnCloseJob();
    Process? process;

    public static string ExePath => Path.Combine(AppContext.BaseDirectory, "engine", "linpack-engine.exe");

    /// <summary>
    /// True for exit codes that a CPU or memory computing wrong produces (bad pointer, bad
    /// instruction, corrupted stack or heap). Other codes mean something outside stopped the
    /// engine, such as security software.
    /// </summary>
    public static bool IsComputeFault(int exitCode) => unchecked((uint)exitCode) switch
    {
        0xC0000005 or 0xC000001D or 0xC0000096 or 0xC00000FD or 0xC0000409 or 0xC0000374 or 0xC0000420 => true,
        >= 0xC000008C and <= 0xC0000095 => true,   // floating point and integer faults
        _ => false,
    };

    /// <summary>Returns the exit code. Events are raised on the caller's thread.</summary>
    public async Task<int> RunAsync(int n, int coreN, string? fault, Action<EngineEvent> onEvent)
    {
        var info = new ProcessStartInfo(ExePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            WorkingDirectory = Path.GetDirectoryName(ExePath)!,
        };
        foreach (var a in (string[])["--n", $"{n}", "--core-n", $"{coreN}"]) info.ArgumentList.Add(a);
        if (fault != null) { info.ArgumentList.Add("--fault"); info.ArgumentList.Add(fault); }

        using var p = Process.Start(info)!;
        process = p;
        Adopt(p);
        try
        {
            while (await p.StandardOutput.ReadLineAsync() is { } line)
            {
                EngineEvent? e;
                try { e = JsonSerializer.Deserialize<EngineEvent>(line, Json); }
                catch (JsonException) { continue; }   // truncated line from a crash
                if (e != null) onEvent(e);
            }
            await p.WaitForExitAsync();
            return p.ExitCode;
        }
        finally
        {
            process = null;
            try { if (!p.HasExited) p.Kill(); }   // the caller failed while reading: do not leave the load running
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
    }

    /// <summary>Makes a child process die with the GUI, even if the GUI crashes.</summary>
    internal static void Adopt(Process p)
    {
        if (Job != 0) AssignProcessToJobObject(Job, p.Handle);
    }

    public void Kill()
    {
        try { process?.Kill(); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    static nint CreateKillOnCloseJob()
    {
        nint job = CreateJobObjectW(0, null);
        if (job == 0) return 0;
        var limits = new ExtendedLimits { Basic = new BasicLimits { LimitFlags = 0x2000 } };   // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
        if (!SetInformationJobObject(job, 9, ref limits, Marshal.SizeOf<ExtendedLimits>())) return 0;   // JobObjectExtendedLimitInformation
        return job;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BasicLimits
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public nuint MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass, SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ExtendedLimits
    {
        public BasicLimits Basic;
        public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes;
        public nuint ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateJobObjectW(nint attributes, string? name);
    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetInformationJobObject(nint job, int infoClass, ref ExtendedLimits info, int length);
    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AssignProcessToJobObject(nint job, nint process);
}
