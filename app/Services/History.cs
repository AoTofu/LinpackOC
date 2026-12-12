using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LinpackOC.Services;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum State { Idle, Running, Pass, Warn, Fail }

public sealed class RunRecord
{
    public DateTime Time { get; set; }
    public string Mode { get; set; } = "";
    public int N { get; set; }
    public int Threads { get; set; }
    public string Library { get; set; } = "";
    public double Gflops { get; set; }
    public double Seconds { get; set; }
    public double? Residual { get; set; }
    public string Hash { get; set; } = "";
    public State Verdict { get; set; }
    public string Summary { get; set; } = "";
    public double? PeakWatts { get; set; }
    public double? AverageMhz { get; set; }
    public string Note { get; set; } = "";
    public List<string> BadCores { get; set; } = [];
    /// <summary>Version of the engine's test matrix and fingerprint; results of different versions are not compared.</summary>
    public int Format { get; set; } = 1;

    // ---- list view text
    [JsonIgnore] public string TimeText => Time.ToString("MM/dd HH:mm");
    [JsonIgnore] public string GflopsText => Gflops > 0 ? Gflops.ToString("0.0") : "--";
    [JsonIgnore] public string WattsText => PeakWatts is { } w ? $"{w:0} W" : "--";
    [JsonIgnore] public string MhzText => AverageMhz is { } m ? $"{m / 1000:0.00} GHz" : "--";
    [JsonIgnore] public string VerdictText => Verdict switch { State.Pass => "合格", State.Warn => "要確認", _ => "不安定" };
    [JsonIgnore] public bool IsPass => Verdict == State.Pass;
    [JsonIgnore] public bool IsWarn => Verdict == State.Warn;
    [JsonIgnore] public bool IsFail => Verdict == State.Fail;

    /// <summary>Plain-text result to paste into a forum post or a note.</summary>
    public string ToShareText(string cpu, string version) => string.Join(Environment.NewLine, new[]
    {
        $"Linpack OC {version} / {Time:yyyy-MM-dd HH:mm}",
        $"CPU: {cpu}",
        $"{Mode} N={N:#,0} / {Library} / {Threads}スレッド",
        $"結果: {VerdictText}" + (Summary != "" ? $"（{Summary}）" : ""),
        $"性能: {GflopsText} GFLOPS" + (Seconds > 0 ? $" / {Seconds:0.00} 秒" : "") + (Residual is { } r && r < 1e90 ? $" / 残差 {r:0.0000}" : ""),
        $"全コア平均クロック: {MhzText} / 最大電力: {WattsText}",
        Note != "" ? $"メモ: {Note}" : "",
    }.Where(s => s != ""));
}

public sealed class History
{
    const int MaxRuns = 1000;
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    static readonly string FilePath = Path.Combine(SystemInfo.DataFolder, "history.json");
    static readonly string PendingPath = Path.Combine(SystemInfo.DataFolder, "running.json");

    public List<RunRecord> Runs { get; private set; } = [];

    /// <summary>Set when the history could not be read or written; shown to the user.</summary>
    public string? Problem { get; private set; }

    public History()
    {
        try
        {
            if (File.Exists(FilePath)) Runs = JsonSerializer.Deserialize<List<RunRecord>>(File.ReadAllText(FilePath), Options) ?? [];
        }
        catch (JsonException)
        {
            Problem = "履歴ファイルが壊れていたため、history.json.broken に退避して新しく始めます。";
            try { File.Move(FilePath, FilePath + ".broken", true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Problem = $"履歴を読み込めません: {e.Message}";
        }
    }

    public void Add(RunRecord run)
    {
        Runs.Add(run);
        if (Runs.Count > MaxRuns) Runs.RemoveRange(0, Runs.Count - MaxRuns);
        Save();
    }

    public void Remove(RunRecord run)
    {
        if (Runs.Remove(run)) Save();
    }

    public void Clear()
    {
        Runs.Clear();
        Save();
    }

    void Save()
    {
        try
        {
            Write(FilePath, Runs);
            Problem = null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Problem = $"履歴を保存できません: {e.Message}";
        }
    }

    /// <summary>Replaces the file only after the new one is on the disk: the PC may die at any moment.</summary>
    internal static void Write<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        using (var f = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
        {
            JsonSerializer.Serialize(f, value, Options);
            f.Flush(true);
        }
        // the rename itself must reach the disk too, or a hard reset can undo it
        if (!MoveFileExW(temp, path, 0x1 | 0x8)) File.Move(temp, path, true);   // MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    static extern bool MoveFileExW(string from, string to, int flags);

    // ---- "a test is running" marker. If it is still there on the next start and Windows logged
    // an unexpected shutdown since, the PC went down during the test.

    public sealed record PendingRun(RunRecord Run, string Stage);

    public static void MarkRunning(RunRecord run, string stage)
    {
        try { Write(PendingPath, new PendingRun(run, stage)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static void ClearRunning()
    {
        try { File.Delete(PendingPath); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Records and returns the run during which the PC went down, if there is one.</summary>
    public RunRecord? RecoverCrash()
    {
        if (!File.Exists(PendingPath)) return null;
        PendingRun? pending = null;
        try { pending = JsonSerializer.Deserialize<PendingRun>(File.ReadAllText(PendingPath), Options); }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { }
        ClearRunning();
        if (pending?.Run is not { } run || !SystemInfo.WentDownAfter(run.Time)) return null;
        run.Verdict = State.Fail;
        run.Summary = $"{pending.Stage}に PC が落ちました。";
        Add(run);
        return run;
    }

    public double Best(int n) => Runs.Where(r => r.N == n && r.Verdict == State.Pass).Select(r => r.Gflops).DefaultIfEmpty().Max();

    /// <summary>The last passed run of this size, for the time estimate.</summary>
    public RunRecord? LastPass(int n) => Runs.LastOrDefault(r => r.N == n && r.Verdict == State.Pass && r.Seconds > 0);

    /// <summary>Compares the bit-exact fingerprint with earlier runs of the same problem.</summary>
    public (State State, string Value, string Hint) CheckRepeatable(RunRecord run)
    {
        var known = Runs.Where(r => r.N == run.N && r.Threads == run.Threads && r.Library == run.Library && r.Format == run.Format && r.Verdict != State.Fail && r.Hash != "")
                        .GroupBy(r => r.Hash).OrderByDescending(g => g.Count()).ToList();
        if (known.Count == 0) return (State.Pass, "基準を記録", "次回からこの結果と照合します");
        int top = known[0].Count();
        int same = known.FirstOrDefault(g => g.Key == run.Hash)?.Count() ?? 0;
        if (same == top) return (State.Pass, "一致", $"過去 {same} 回と完全に同じ結果");
        if (same > 0) return (State.Warn, "不一致", "過去の結果が2通りに分かれています。もう一度実行を");
        return top >= 2
            ? (State.Fail, "不一致", $"過去 {top} 回の結果と異なります")
            : (State.Warn, "不一致", "前回と結果が異なります。もう一度実行を");
    }
}
