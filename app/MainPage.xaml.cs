using System.Diagnostics;
using LinpackOC.Controls;
using LinpackOC.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace LinpackOC;

public sealed partial class MainPage : Page
{
    sealed record Mode(string Name, int N);

    static readonly Mode[] Modes = [new("クイック", 10000), new("標準", 20000), new("高負荷", 30000)];
    const int CoreN = 4000;
    const double ResidualLimit = 16;          // HPL pass threshold
    const ulong MemoryMargin = 1UL << 30;     // the engine keeps 1 GB free for Windows
    const double SecondsPerCore = 0.5;        // per-core check on a typical desktop CPU

    sealed record CoreResult(bool Ok, string Hash, double Gflops);

    readonly Engine engine = new();
    readonly History history = AppState.History;
    readonly Settings settings = AppState.Settings;
    readonly List<CoreTile> tiles = [];
    readonly Stopwatch clock = new();
    readonly DispatcherTimer sensorTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    readonly string cpuName = SystemInfo.CpuName;

    Telemetry? telemetry;
    bool running, stopRequested, reading, engineMissing;
    string layoutKey = "";

    // ---- state of the current run
    RunRecord run = new();
    string phase = "";
    string? error;
    bool residualOk, finished, record, hung;
    readonly Stopwatch quiet = new();   // time since the engine last said anything
    int activeCore = -1;
    int[] lps = [];
    CoreResult?[] cores = [];
    readonly List<double> luMhz = [];
    RunRecord? shown;   // the result the copy button copies

    public MainPage()
    {
        InitializeComponent();
        CpuText.Text = cpuName;
        VersionText.Text = $"Linpack OC {SystemInfo.AppVersion}";
        ModeBar.SelectedItem = ModeBar.Items[Math.Clamp(settings.Mode, 0, Modes.Length - 1)];
        MakeTiles(Math.Max(1, Environment.ProcessorCount / 2));
        SetVerdict(State.Idle, VerdictTitle.Text, VerdictDetail.Text);
        sensorTimer.Tick += async (_, _) => await ReadSensorsAsync();
        SizeChanged += (_, e) => ApplyLayout(e.NewSize.Width);
        ShowMode();
        Loaded += (_, _) =>
        {
            RunButton.Focus(FocusState.Programmatic);
            if (!File.Exists(Engine.ExePath))
            {
                engineMissing = true;
                RunButton.IsEnabled = false;
                ShowNotice(InfoBarSeverity.Error, "計算プログラムが見つかりません",
                    "linpack-engine.exe がありません。セキュリティソフトに隔離されていないか確認し、アプリを再インストールしてください。");
            }
            else if (history.Problem is { } problem) ShowNotice(InfoBarSeverity.Warning, "履歴", problem);
            if (Args.Contains("--run") && !Args.Contains("--prime")) _ = RunAsync();
        };
    }

    static string[] Args => Environment.GetCommandLineArgs();

    Mode Selected => Modes[Math.Max(0, ModeBar.Items.IndexOf(ModeBar.SelectedItem))];

    public bool IsRunning => running;

    /// <summary>Raised when a test starts or ends, so the window can lock the test switcher.</summary>
    public event Action? RunningChanged;

    public void Stop()
    {
        stopRequested = true;
        engine.Kill();
        History.ClearRunning();
    }

    void ShowNotice(InfoBarSeverity severity, string title, string message)
    {
        NoticeBar.Severity = severity;
        NoticeBar.Title = title;
        NoticeBar.Message = message;
        NoticeBar.IsOpen = true;
    }

    public void ShowCrash(RunRecord crash)
    {
        PhaseText.Text = "前回は PC が落ちました";
        shown = crash;
        SetVerdict(State.Fail, "不安定：前回のテスト中に PC が落ちました",
            $"{crash.Time:MM/dd HH:mm} の{crash.Mode}テストで、{crash.Summary} OC設定を緩めてください。（自分でリセットした場合も含みます）");
        ShowMode();
    }

    /// <summary>Remembers on disk what is being computed, in case the PC goes down.</summary>
    void Stage(string text)
    {
        if (record) History.MarkRunning(run, text);
    }

    // ---------------------------------------------------------------- layout

    /// <summary>Two columns on a wide window, one column on a narrow one.</summary>
    void ApplyLayout(double width)
    {
        double content = Math.Min(width, Root.MaxWidth) - Root.Padding.Left - Root.Padding.Right;
        bool wide = content >= 1000;
        double right = wide ? content - LeftColumn.Width.Value - 16 : content;
        int checkCols = right >= 700 ? 4 : 2, chartCols = right >= 620 ? 3 : 1, historyCols = content >= 900 ? 2 : 1;
        int maxCoreCols = Math.Clamp((int)((right - 40) / 150), 2, 8);
        int coreRows = (tiles.Count + maxCoreCols - 1) / maxCoreCols, coreCols = (tiles.Count + coreRows - 1) / coreRows;

        string key = $"{wide}{checkCols}{chartCols}{historyCols}{coreCols}{tiles.Count}";
        if (key == layoutKey) return;
        layoutKey = key;

        LeftColumn.Width = wide ? new GridLength(340) : new GridLength(1, GridUnitType.Star);
        RightColumn.Width = wide ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Root.ColumnSpacing = wide ? 16 : 0;
        Grid.SetColumnSpan(Hero, wide ? 1 : 2);
        Grid.SetRow(Results, wide ? 1 : 2);
        Grid.SetColumn(Results, wide ? 1 : 0);
        Grid.SetColumnSpan(Results, wide ? 1 : 2);
        Results.Margin = new Thickness(0, wide ? 0 : 16, 0, 0);

        Arrange(CheckGrid, [ResidualCheck, CoreCheck, RepeatCheck, WheaCheck], checkCols);
        Arrange(ChartGrid, [GflopsCard, ClockCard, PowerCard], chartCols);
        Arrange(HistoryGrid, [HistoryChart, HistoryTable], historyCols);
        Arrange(CoreGrid, [.. tiles], coreCols);
    }

    static void Arrange(Grid grid, UIElement[] items, int cols)
    {
        grid.ColumnDefinitions.Clear();
        grid.RowDefinitions.Clear();
        for (int c = 0; c < cols; c++) grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (int r = 0; r < (items.Length + cols - 1) / cols; r++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int i = 0; i < items.Length; i++)
        {
            Grid.SetRow((FrameworkElement)items[i], i / cols);
            Grid.SetColumn((FrameworkElement)items[i], i % cols);
        }
    }

    void MakeTiles(int count)
    {
        if (tiles.Count == count) return;
        tiles.Clear();
        CoreGrid.Children.Clear();
        for (int i = 0; i < count; i++)
        {
            var tile = new CoreTile(i);
            CoreGrid.Children.Add(tile);
            tiles.Add(tile);
        }
        layoutKey = "";
        ApplyLayout(ActualWidth > 0 ? ActualWidth : 1280);
    }

    // ---------------------------------------------------------------- controls

    async void RunButton_Click(object sender, RoutedEventArgs e)
    {
        if (running) Stop();
        else await RunAsync();
    }

    void ModeBar_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (settings.Mode != ModeBar.Items.IndexOf(ModeBar.SelectedItem) && ModeBar.SelectedItem != null)
        {
            settings.Mode = ModeBar.Items.IndexOf(ModeBar.SelectedItem);
            settings.Save();
        }
        ShowMode();
    }

    async void ClearButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = Dialog("LINPACK の履歴を消去しますか？", "スコアの推移と、再現性の判定に使う基準が消えます。PYPrime の履歴は残ります。", "消去", "キャンセル");
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        history.Clear(RunRecord.Linpack);
        ShowMode();
    }

    void CopyButton_Click(object sender, RoutedEventArgs e)
    {
        if (shown != null) Copy(shown);
    }

    void CopyRun_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is RunRecord r) Copy(r);
    }

    async void DeleteRun_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not RunRecord r || running) return;
        var dialog = Dialog("この記録を削除しますか？", $"{r.TimeText} の{r.Mode}テスト（{r.VerdictText}、{r.GflopsText} GFLOPS）", "削除", "キャンセル");
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        history.Remove(r);
        ShowMode();
    }

    void Copy(RunRecord r)
    {
        var data = new DataPackage();
        data.SetText(r.ToShareText(cpuName, SystemInfo.AppVersion));
        Clipboard.SetContent(data);
        ShowNotice(InfoBarSeverity.Success, "コピーしました", "テスト結果をクリップボードにコピーしました。");
    }

    async void HelpButton_Click(object sender, RoutedEventArgs e)
    {
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, Margin = new Thickness(0, 0, 20, 0), Text = string.Join("\n\n",
            "テスト開始を押すと、全コアで LINPACK（大きな連立方程式）を1回解き、続けて同じ小さな問題を1コアずつ解きます。繰り返しはしないので、数秒から数十秒で終わります。",
            "計算精度: 解いた答えを元の式に戻して誤差を測ります。基準（16 未満）を超えたら計算ミスです。",
            "コア間の一致: 1コアずつ最高クロックで解いた答えを比べます。違う答えのコアは、そのコアの設定（Curve Optimizer など）が不安定です。",
            "再現性: 安定した CPU は同じ計算で毎回まったく同じ答えを出します。初回は基準として記録し、2回目からビット単位で照合します。",
            "ハードウェアエラー: テスト中に Windows が記録した CPU・メモリーのエラーを数えます。PCIe のエラーはグラフィックボードや SSD が原因のことが多いため、参考として表示します。",
            "PC が落ちた場合: 次にアプリを開いたとき、どの計算中に落ちたかを表示して記録します。",
            "注意: 短時間の簡易テストです。合格でも長時間の安定は保証しません。温度は表示できないので、冷却に不安がある場合は別のツールで確認してください。") };
        var dialog = Dialog("判定の見かた", null, null, "閉じる");
        dialog.Content = new ScrollViewer { Content = text, MaxHeight = 460 };
        await dialog.ShowAsync();
    }

    void DataFolder_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(SystemInfo.DataFolder);
        Open(SystemInfo.DataFolder);
    }

    void Licenses_Click(object sender, RoutedEventArgs e) => Open(Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-NOTICES.txt"));

    void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or FileNotFoundException)
        {
            ShowNotice(InfoBarSeverity.Warning, "開けません", path);
        }
    }

    ContentDialog Dialog(string title, string? content, string? primary, string close) => new()
    {
        XamlRoot = XamlRoot, Title = title, Content = content, PrimaryButtonText = primary ?? "", CloseButtonText = close,
        DefaultButton = primary != null ? ContentDialogButton.Primary : ContentDialogButton.Close,
        RequestedTheme = ActualTheme,
    };

    void ShowMode()
    {
        if (ModeText == null || HistoryChart == null || ModeBar.SelectedItem == null) return;   // during InitializeComponent
        var m = Selected;
        ulong need = (ulong)m.N * (ulong)m.N * 8;
        var parts = new List<string>();
        if (Estimate(m.N) is { } sec) parts.Add($"約{sec:0}秒");
        parts.Add($"N={m.N:#,0}");
        parts.Add($"メモリー {need / 1e9:0.0} GB");
        if (need + MemoryMargin > SystemInfo.AvailableMemory) parts.Add("空きメモリー不足");
        ModeText.Text = string.Join(" ・ ", parts);
        if (!running) Gauge.SetScale(history.Best(m.N));
        HistoryNote.Text = $"{m.Name} ・ N={m.N:#,0} ・ GFLOPS（×は不安定）";
        HistoryChart.Show(history.Runs.Where(r => r.IsLinpack && r.N == m.N));
        HistoryList.ItemsSource = history.Runs.Where(r => r.IsLinpack).Reverse().ToList();
        ClearButton.IsEnabled = history.Runs.Any(r => r.IsLinpack) && !running;
        CopyButton.Visibility = shown != null && !running ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Expected test length from this PC's earlier runs; null before the first run.</summary>
    double? Estimate(int n)
    {
        double overhead = 1 + SecondsPerCore * tiles.Count;
        if (history.LastPass(n) is { } same) return same.Seconds + overhead;
        var any = history.Runs.LastOrDefault(r => r.IsLinpack && r.Verdict == State.Pass && r.Gflops > 0);
        return any == null ? null : 2.0 / 3.0 * Math.Pow(n, 3) / (any.Gflops * 1e9) + overhead;
    }

    CheckTile[] Checks => [ResidualCheck, CoreCheck, RepeatCheck, WheaCheck];

    // ---------------------------------------------------------------- run

    async Task<bool> ConfirmAsync(Mode mode)
    {
        if (!settings.CautionAccepted)
        {
            var dialog = Dialog("テストの前に", string.Join("\n\n",
                "このテストは CPU とメモリーに最大の負荷をかけます。OC設定が不安定だと、PC がフリーズしたり突然再起動したりすることがあります。",
                "作業中のファイルを保存してから実行してください。",
                "このアプリは温度を表示できません。冷却に不安がある場合は、別のツールで温度を見ながら実行してください。"),
                "理解して開始", "キャンセル");
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return false;
            settings.CautionAccepted = true;
            settings.Save();
        }
        ulong need = (ulong)mode.N * (ulong)mode.N * 8 + MemoryMargin, free = SystemInfo.AvailableMemory;
        if (need > free)
        {
            await Dialog("空きメモリーが足りません",
                $"{mode.Name}モードには約 {need / 1e9:0.0} GB の空きメモリーが必要ですが、いまは {free / 1e9:0.0} GB です。ほかのアプリを閉じるか、軽いモードを選んでください。",
                null, "閉じる").ShowAsync();
            return false;
        }
        return true;
    }

    async Task RunAsync()
    {
        if (running || engineMissing) return;
        var mode = Selected;
        // test hooks: simulate a failure, or a load small enough not to stress the PC; neither is recorded
        string? fault = Args.SkipWhile(a => a != "--fault").Skip(1).FirstOrDefault();
        bool light = Args.Contains("--light");
        if (light) mode = mode with { N = 4000 };
        else if (!await ConfirmAsync(mode)) return;
        if (running) return;
        running = true;
        RunningChanged?.Invoke();
        record = fault == null && !light;
        NoticeBar.IsOpen = false;
        Begin(mode);

        int exit;
        try { exit = await engine.RunAsync(run.N, light ? 1000 : CoreN, fault, OnEvent); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException) { exit = -1; error ??= "start"; }

        History.ClearRunning();   // still alive
        sensorTimer.Stop();
        clock.Stop();
        while (reading) await Task.Delay(20);   // the sensor read still uses the query
        telemetry?.Dispose();
        telemetry = null;
        if (stopRequested) Cancelled();
        else
        {
            PhaseText.Text = "ハードウェアエラーを確認中";
            await Task.Delay(1500);   // corrected machine-check errors reach the log with a delay
            var whea = await Task.Run(() => SystemInfo.HardwareErrorsSince(run.Time));
            Finish(exit, whea);
        }
        running = false;
        RunningChanged?.Invoke();
        RunButton.Content = "テスト開始";
        RunButton.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
        ModeBar.IsEnabled = true;
        Progress.Opacity = 0;
        if (history.Problem is { } problem) ShowNotice(InfoBarSeverity.Warning, "履歴", problem);
        ShowMode();
    }

    void Begin(Mode mode)
    {
        stopRequested = finished = residualOk = hung = false;
        error = null;
        phase = "";
        activeCore = -1;
        cores = new CoreResult?[tiles.Count];
        lps = [];
        luMhz.Clear();
        shown = null;
        run = new RunRecord { Time = DateTime.Now, Mode = mode.Name, N = mode.N, Note = NoteBox.Text.Trim() };

        RunButton.Content = "停止";
        RunButton.Style = (Style)Application.Current.Resources["DefaultButtonStyle"];
        ModeBar.IsEnabled = ClearButton.IsEnabled = false;
        CopyButton.Visibility = Visibility.Collapsed;
        Gauge.Clear();
        Progress.Value = 0;
        Progress.Opacity = 1;
        PhaseText.Text = "準備中";
        foreach (var c in (LineChart[])[GflopsChart, ClockChart, PowerChart]) c.Reset();
        foreach (var t in tiles) t.Reset();
        CoreNote.Text = "";
        foreach (var c in Checks) c.Set(State.Idle, "待機中");
        SetVerdict(State.Running, "テスト中", "しばらくお待ちください。止めるときは「停止」を押します。");

        telemetry = new Telemetry();
        clock.Restart();
        quiet.Restart();
        sensorTimer.Start();
    }

    void OnEvent(EngineEvent e)
    {
        quiet.Restart();
        if (stopRequested) return;
        switch (e.Kind)
        {
            case "info":
                run.Library = $"{e.Library} {e.Kernel}";
                run.Threads = e.LogicalProcessors.Length;
                run.Format = e.Format;
                if (e.Groups > 1)
                    ShowNotice(InfoBarSeverity.Informational, "一部のコアだけをテストします",
                        "このPCは論理プロセッサーが64を超えるため、Windows のプロセッサー グループ 1つ分のコアだけをテストします。");
                LibText.Text = $"{e.Library}（{e.Kernel}）・ {run.Threads}スレッド";
                lps = e.LogicalProcessors;
                MakeTiles(lps.Length);
                cores = new CoreResult?[lps.Length];
                break;

            case "phase":
                phase = e.Phase;
                switch (phase)
                {
                    case "gen":
                        PhaseText.Text = "行列を準備中";
                        Stage("全コア LINPACK の計算中");
                        break;
                    case "lu":
                        PhaseText.Text = "LINPACK を計算中";
                        Progress.Value = 0.03;
                        foreach (var t in tiles) t.Set(State.Running, "計算中");
                        break;
                    case "verify":
                        PhaseText.Text = "答えを検証中";
                        Stage("答えの検証中");
                        Progress.Value = 0.6;
                        ResidualCheck.Set(State.Running, "確認中");
                        foreach (var t in tiles) t.Set(State.Idle, "待機");
                        break;
                    case "cores":
                        Progress.Value = 0.64;
                        CoreCheck.Set(State.Running, "確認中");
                        double now = clock.Elapsed.TotalSeconds;
                        ClockChart.SetMark(now, "コア別");
                        PowerChart.SetMark(now, "コア別");
                        break;
                }
                break;

            case "prog":
                Progress.Value = 0.03 + 0.57 * Math.Clamp(e.Fraction, 0, 1);
                PhaseText.Text = $"LINPACK を計算中 {e.Fraction:P0}";
                GflopsChart.Add(e.Time, e.Gflops);
                GflopsChart.Headline = $"{e.Gflops:0} GFLOPS";
                Gauge.Set(e.Gflops);
                break;

            case "lu":
                run.Gflops = e.Gflops;
                run.Seconds = e.Seconds;
                Gauge.Set(e.Gflops, 700);
                GflopsChart.Headline = $"{e.Gflops:0.0} GFLOPS";
                GflopsChart.Note = $"{e.Seconds:0.00} 秒";
                break;

            case "verify":
                run.Residual = e.Residual;
                run.Hash = e.Hash;
                residualOk = e.Info == 0 && double.IsFinite(e.Residual) && e.Residual < ResidualLimit;
                ResidualCheck.Set(residualOk ? State.Pass : State.Fail, residualOk ? "合格" : "不合格",
                    double.IsFinite(e.Residual) && e.Residual < 1e90 ? $"残差 {Residual(e.Residual)}（基準 16 未満）" : "答えが数値になりません");
                var rep = residualOk ? history.CheckRepeatable(run) : (State.Fail, "照合不可", "計算結果が壊れています");
                RepeatCheck.Set(rep.Item1, rep.Item2, rep.Item3);
                break;

            case "core0" when e.Core >= 0 && e.Core < tiles.Count:
                activeCore = e.Core;
                tiles[e.Core].PeakMhz = 0;
                tiles[e.Core].Set(State.Running, "計算中");
                PhaseText.Text = $"コア別チェック {e.Core + 1} / {tiles.Count}";
                CoreNote.Text = "1コアずつ最高クロックで計算中";
                Stage($"コア {e.Core} の計算中");
                break;

            case "core" when e.Core >= 0 && e.Core < cores.Length:
                cores[e.Core] = new CoreResult(e.Info == 0 && double.IsFinite(e.Residual) && e.Residual < ResidualLimit, e.Hash, e.Gflops);
                tiles[e.Core].Set(State.Idle, "照合待ち");
                tiles[e.Core].SetDetail($"{e.Gflops:0.0} GFLOPS");
                activeCore = -1;
                Progress.Value = 0.64 + 0.36 * (e.Core + 1) / tiles.Count;
                break;

            case "done":
                finished = true;
                break;

            case "error":
                error = e.Message;
                break;
        }
    }

    static string Residual(double r) => r < 100 ? r.ToString("0.0000") : r.ToString("0.0E+0");

    /// <summary>
    /// An unstable CPU sometimes hangs instead of crashing. The engine reports at least once per
    /// column block, so a long silence means it is stuck. The limit is generous for slow PCs.
    /// </summary>
    void CheckHang()
    {
        if (!running || hung || stopRequested || !quiet.IsRunning) return;
        double gflops = history.Runs.Where(r => r.Gflops > 0).Select(r => r.Gflops).DefaultIfEmpty(20).Min();
        double limit = 60 + 2 * 2.0 / 3.0 * Math.Pow(run.N, 3) / (gflops * 1e9);
        if (quiet.Elapsed.TotalSeconds < limit) return;
        hung = true;
        engine.Kill();
    }

    async Task ReadSensorsAsync()
    {
        CheckHang();
        if (reading || telemetry is not { } source) return;
        reading = true;
        Sample? s;
        try { s = await Task.Run(source.Read); }
        finally { reading = false; }
        if (s == null || !sensorTimer.IsEnabled) return;

        double t = clock.Elapsed.TotalSeconds;
        var mhz = lps.Select(lp => s.Mhz.GetValueOrDefault(lp)).ToArray();
        bool hasClock = mhz.Length > 0 && mhz.All(v => v > 0);
        if (phase == "lu" && hasClock)
        {
            luMhz.Add(mhz.Average());
            for (int i = 0; i < mhz.Length && i < tiles.Count; i++)
            {
                tiles[i].SetClock(mhz[i]);
                if (s.CoreWatts.TryGetValue(lps[i], out double w)) tiles[i].SetDetail($"{w:0.0} W");
            }
        }
        else if (phase == "cores" && activeCore >= 0 && activeCore < mhz.Length && mhz[activeCore] > 0)
        {
            var tile = tiles[activeCore];
            tile.PeakMhz = Math.Max(tile.PeakMhz, mhz[activeCore]);
            tile.SetClock(tile.PeakMhz);
        }

        // all-core average while every core is loaded, the busy core alone afterwards
        double ghz = phase switch
        {
            "lu" when hasClock => mhz.Average() / 1000,
            "cores" when activeCore >= 0 && activeCore < mhz.Length => mhz[activeCore] / 1000,
            _ => 0,
        };
        if (ghz > 0)
        {
            ClockChart.Add(t, ghz);
            ClockChart.Headline = $"{ghz:0.00} GHz";
        }
        if (s.PackageWatts is { } pkg && pkg > 0)
        {
            PowerChart.Add(t, pkg);
            PowerChart.Headline = $"{pkg:0} W";
        }
    }

    // ---------------------------------------------------------------- result

    void Cancelled()
    {
        PhaseText.Text = "停止しました";
        foreach (var t in tiles) t.Set(State.Idle, "待機");
        foreach (var c in Checks)
            if (c.State is State.Running or State.Idle) c.Set(State.Idle, "未実行");
        SetVerdict(State.Idle, "停止しました", "この回は記録していません。");
    }

    void Finish(int exit, HardwareErrors? whea)
    {
        MarkMissingSensors();
        if (error != null)
        {
            PhaseText.Text = "実行できません";
            foreach (var c in Checks) c.Set(State.Idle, "未実行");
            foreach (var t in tiles) t.Set(State.Idle, "待機");
            SetVerdict(State.Warn, "実行できませんでした", error switch
            {
                "memory" => "空きメモリーが足りません。ほかのアプリを閉じるか、軽いモードを選んでください。",
                "dll" => "libopenblas.dll を読み込めません。アプリを再インストールしてください。",
                _ => "計算プログラム（linpack-engine.exe）を起動できません。セキュリティソフトに隔離されていないか確認し、アプリを再インストールしてください。",
            });
            return;
        }

        var problems = new List<string>();
        bool crashed = !finished;
        if (hung) problems.Add("計算が途中で止まり、応答しなくなりました。OC が不安定なときに起きる止まり方です。");
        if (crashed && Engine.IsComputeFault(exit))
            problems.Add($"計算プログラムが異常終了しました（コード 0x{exit:X8}）。CPU やメモリーの計算ミスで起きる落ち方です。");
        if (run.Residual != null && !residualOk) problems.Add("LINPACK の答えが間違っています。");
        problems.AddRange(CheckCores(crashed && (hung || Engine.IsComputeFault(exit))));
        if (residualOk && RepeatCheck.State == State.Fail) problems.Add("同じ計算なのに過去の結果と一致しません。");
        if (whea?.Cpu > 0) problems.Add($"Windows が CPU・メモリーのハードウェアエラーを {whea.Cpu} 件記録しました。");

        if (run.Residual == null) ResidualCheck.Set(crashed ? State.Fail : State.Idle, "中断", "途中で終了したため検証できません");
        if (run.Hash == "") RepeatCheck.Set(State.Idle, "未確認");
        if (whea == null) WheaCheck.Set(State.Idle, "確認不可", "イベントログを読み取れません");
        else if (whea.Cpu > 0) WheaCheck.Set(State.Fail, $"{whea.Cpu} 件", "CPU・メモリーのエラー");
        else if (whea.Pcie > 0) WheaCheck.Set(State.Warn, $"PCIe {whea.Pcie} 件", "グラフィックボードや SSD 由来のことが多く、CPU の OC とは無関係な場合があります");
        else WheaCheck.Set(State.Pass, "なし", "テスト中の WHEA 記録");

        run.PeakWatts = PowerChart.Points.Count > 0 ? PowerChart.Points.Max(p => p.Y) : null;
        run.AverageMhz = luMhz.Count > 0 ? luMhz.Average() : null;
        if (run.PeakWatts is { } w) (PowerChart.Headline, PowerChart.Note) = ($"{w:0} W", "最大");
        if (run.AverageMhz is { } m) (ClockChart.Headline, ClockChart.Note) = ($"{m / 1000:0.00} GHz", "全コア平均");

        if (!crashed && problems.Count == 0 && (run.Residual == null || cores.Any(c => c == null)))
        {
            PhaseText.Text = "完了";
            SetVerdict(State.Warn, "結果の一部を受け取れませんでした", "判定できなかったため、この回は記録していません。もう一度実行してください。");
            return;
        }
        if (crashed && problems.Count == 0)
        {
            // stopped from outside (security software, task manager): not a sign of instability
            PhaseText.Text = "中断されました";
            SetVerdict(State.Warn, "テストが中断されました",
                $"計算プログラムが途中で終了しました（コード 0x{exit:X8}）。セキュリティソフトが止めた可能性があります。この回は記録していません。");
            return;
        }
        PhaseText.Text = crashed ? "異常終了しました" : "完了";

        if (problems.Count > 0)
        {
            run.Verdict = State.Fail;
            run.Summary = string.Join(" ", problems);
            SetVerdict(State.Fail, "不安定：エラーを検出しました", run.Summary + " OC設定を緩めてください。");
        }
        else if (RepeatCheck.State == State.Warn)
        {
            run.Verdict = State.Warn;
            run.Summary = "過去と計算結果が一致しません。";
            SetVerdict(State.Warn, "要確認：過去と結果が違います", "どちらかの回で計算ミスが起きた可能性があります。もう一度実行して確かめてください。");
        }
        else
        {
            run.Verdict = State.Pass;
            run.Summary = $"エラーなし、{run.Gflops:0.0} GFLOPS";
            double best = history.Best(run.N);
            string delta = best <= 0 ? ""
                : run.Gflops > best ? $"自己ベストを {run.Gflops - best:0.0} GFLOPS 更新しました。"
                : $"自己ベスト比 {(run.Gflops / best - 1) * 100:+0.0;-0.0}%。";
            string pcie = whea?.Pcie > 0 ? "PCIe のエラーが記録されましたが、CPU とは無関係なことが多いため判定には含めていません。" : "";
            SetVerdict(State.Pass, "エラーは見つかりませんでした", delta + pcie + "短時間の簡易テストなので、長時間の安定までは保証しません。");
        }
        if (record)
        {
            history.Add(run);
            shown = run;
        }
    }

    /// <summary>Some PCs do not expose clocks or power to Windows; say so instead of leaving "--".</summary>
    void MarkMissingSensors()
    {
        foreach (var chart in (LineChart[])[ClockChart, PowerChart])
            if (chart.Points.Count == 0) (chart.Headline, chart.Note) = ("--", "このPCでは取得できません");
    }

    /// <summary>Every core solved the same problem, so the answer most cores agree on is the right one.</summary>
    List<string> CheckCores(bool computeFault)
    {
        var done = cores.OfType<CoreResult>().ToList();
        if (done.Count < cores.Length)
        {
            bool died = activeCore >= 0 && computeFault;
            for (int i = 0; i < cores.Length && i < tiles.Count; i++)
                tiles[i].Set(i == activeCore && died ? State.Fail : State.Idle, i == activeCore && died ? "異常終了" : cores[i] != null ? "完了" : "未確認");
            CoreCheck.Set(died ? State.Fail : State.Idle, died ? "中断" : "未確認");
            CoreNote.Text = "";
            if (!died) return [];
            run.BadCores.Add($"{activeCore}");
            return [$"コア {activeCore} の計算中に停止しました。"];
        }

        var top = done.GroupBy(c => c.Hash).OrderByDescending(g => g.Count()).First();
        bool majority = top.Count() > done.Count / 2;
        for (int i = 0; i < cores.Length; i++)
        {
            bool ok = cores[i]!.Ok && majority && cores[i]!.Hash == top.Key;
            tiles[i].Set(ok ? State.Pass : State.Fail, ok ? "一致" : "不一致");
            if (!ok) run.BadCores.Add($"{i}");
        }
        int good = cores.Length - run.BadCores.Count;
        CoreNote.Text = "1コアずつ最高クロックで計算し、結果を照合";
        CoreCheck.Set(good == cores.Length ? State.Pass : State.Fail, $"{good} / {cores.Length} コア",
            good == cores.Length ? "すべて同じ結果" : majority ? $"コア {string.Join("、", run.BadCores)} が不一致" : "結果がばらばらです");
        if (good == cores.Length) return [];
        return [majority ? $"コア {string.Join("、", run.BadCores)} の計算結果がほかのコアと一致しません。" : "コアごとの計算結果が一致しません。"];
    }

    void SetVerdict(State state, string title, string detail)
    {
        VerdictTitle.Text = title;
        VerdictDetail.Text = detail;
        Ring.IsActive = state == State.Running;
        VerdictDisc.Fill = state == State.Idle ? Theme.Get("ControlStrongFillColorDisabledBrush") : Theme.Brush(state);
        VerdictDisc.Visibility = state == State.Running ? Visibility.Collapsed : Visibility.Visible;
        CheckMark.Visibility = state == State.Pass ? Visibility.Visible : Visibility.Collapsed;
        CrossMark.Visibility = state == State.Fail ? Visibility.Visible : Visibility.Collapsed;
        WarnMark.Visibility = state == State.Warn ? Visibility.Visible : Visibility.Collapsed;
        // screen readers announce the new verdict
        FrameworkElementAutomationPeer.FromElement(VerdictTitle)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}
