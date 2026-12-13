using System.Diagnostics;
using LinpackOC.Controls;
using LinpackOC.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace LinpackOC;

/// <summary>Runs the official PYPrime 2.2 memory-latency benchmark and judges the result.</summary>
public sealed partial class PrimePage : Page
{
    sealed record Mode(string Name, string Size, int Runs);

    static readonly Mode[] Modes = [new("クイック", "1B", 3), new("標準", "2B", 7), new("高負荷", "32B", 1)];
    const ulong MemoryMargin = 1UL << 30;
    const double SpreadLimit = 2.0;     // % (standard deviation / mean) above which the timing is disturbed
    const double StartLimit = 45;       // s until the first progress line, else PYPrime could not start

    readonly PyPrime pyprime = new();
    readonly History history = AppState.History;
    readonly Settings settings = AppState.Settings;
    readonly Stopwatch quiet = new();
    // no sensor readings here: reading the clock of the pinned core stalls it and slows PYPrime down,
    // so this timer only watches for a hang
    readonly DispatcherTimer hangTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly string cpuName = SystemInfo.CpuName;

    bool running, stopRequested, hung, started, record, exeMissing;
    string? error;
    string layoutKey = "";

    // ---- state of the current run
    RunRecord run = new();
    Mode mode = Modes[1];
    int lp, core;
    readonly List<double> times = [];
    int invalidRun;
    RunRecord? shown;

    public PrimePage()
    {
        InitializeComponent();
        CpuText.Text = cpuName;
        VersionText.Text = $"Linpack OC {SystemInfo.AppVersion}";
        (lp, core) = PyPrime.BestCore();
        CoreText.Text = $"PYPrime 2.2 ・ コア {core} で実行";
        CoreCheck.Set(State.Idle, $"コア {core}", "Windows が選んだ最速のコア");
        ModeBar.SelectedItem = ModeBar.Items[Math.Clamp(settings.PrimeMode, 0, Modes.Length - 1)];
        RunChart.XLabel = x => $"{x:0} 回目";
        HistoryChart.Value = r => r.Seconds;
        HistoryChart.Describe = r => $"{r.SecondsText} 秒（{r.SizeText}）\n{r.CoreLabel}";
        SetVerdict(State.Idle, VerdictTitle.Text, VerdictDetail.Text);
        hangTimer.Tick += (_, _) => CheckHang();
        SizeChanged += (_, e) => ApplyLayout(e.NewSize.Width);
        ShowMode();
        Loaded += (_, _) =>
        {
            if (!File.Exists(PyPrime.ExePath))
            {
                exeMissing = true;
                RunButton.IsEnabled = false;
                ShowNotice(InfoBarSeverity.Error, "PYPrime が見つかりません",
                    "PYPrime.exe がありません。セキュリティソフトに隔離されていないか確認し、アプリを再インストールしてください。");
            }
            if (Args.Contains("--prime") && Args.Contains("--run")) _ = RunAsync();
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
        pyprime.Kill();
        History.ClearRunning();
    }

    public void ShowCrash(RunRecord crash)
    {
        PhaseText.Text = "前回は PC が落ちました";
        shown = crash;
        SetVerdict(State.Fail, "不安定：前回のテスト中に PC が落ちました",
            $"{crash.Time:MM/dd HH:mm} の PYPrime {crash.Size} で、{crash.Summary} メモリーの OC 設定を緩めてください。（自分でリセットした場合も含みます）");
        ShowMode();
    }

    void ShowNotice(InfoBarSeverity severity, string title, string message)
    {
        NoticeBar.Severity = severity;
        NoticeBar.Title = title;
        NoticeBar.Message = message;
        NoticeBar.IsOpen = true;
    }

    // ---------------------------------------------------------------- layout

    void ApplyLayout(double width)
    {
        double content = Math.Min(width, Root.MaxWidth) - Root.Padding.Left - Root.Padding.Right;
        bool wide = content >= 1000;
        double right = wide ? content - 340 - 16 : content;
        int checkCols = right >= 700 ? 4 : 2, historyCols = content >= 900 ? 2 : 1;

        string key = $"{wide}{checkCols}{historyCols}";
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

        Arrange(CheckGrid, [ValidCheck, SpreadCheck, CoreCheck, WheaCheck], checkCols);
        Arrange(ChartGrid, [RunCard], 1);
        Arrange(HistoryGrid, [HistoryChart, HistoryTable], historyCols);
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

    // ---------------------------------------------------------------- controls

    async void RunButton_Click(object sender, RoutedEventArgs e)
    {
        if (running) Stop();
        else await RunAsync();
    }

    void ModeBar_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        int index = ModeBar.Items.IndexOf(ModeBar.SelectedItem);
        if (index >= 0 && settings.PrimeMode != index)
        {
            settings.PrimeMode = index;
            settings.Save();
        }
        ShowMode();
    }

    async void ClearButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = Dialog("PYPrime の履歴を消去しますか？", "タイムの推移と自己ベストが消えます。LINPACK の履歴は残ります。", "消去", "キャンセル");
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        history.Clear(RunRecord.PyPrime);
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
        var dialog = Dialog("この記録を削除しますか？", $"{r.TimeText} の PYPrime {r.SizeText}（{r.VerdictText}、{r.SecondsText} 秒）", "削除", "キャンセル");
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
        var text = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, Margin = new Thickness(0, 0, 20, 0), Text = string.Join("\n\n",
                "PYPrime は、素数を計算する時間でメモリーの速さを測るベンチマークです。主にメモリーのレイテンシー（クロックとタイミング）で結果が変わるので、メモリーの OC やタイミング調整の効果を確かめるのに向いています。タイムは小さいほど速く、1コアだけを使います。",
                "このアプリは公式の PYPrime 2.2 をそのまま実行しているので、タイムはほかの人が公開している PYPrime 2.2 のスコアと比べられます。比べるときは「標準」（2B を7回、PYPrime の既定の設定）を使ってください。",
                "クイック: 1B を3回。高負荷: 32B を1回（約4 GB のメモリーを使い、時間もかかります）。",
                "実行コア: Windows が最も速いと判定しているコア（Ryzen の「星付きコア」、Intel では P コア）に固定し、優先度を「高」にして実行します。PYPrime の作者が勧めている実行方法です。",
                "判定: 毎回の答え（見つけた最大の素数）が正しいか、テスト中に Windows がハードウェアエラーを記録しなかったか、PC や PYPrime が落ちなかったかを確かめます。タイムが大きくばらついたときは、ほかのアプリの負荷が混ざっているので「要確認」になります。",
                "注意: PYPrime は短時間のベンチマークで、メモリーの安定性を保証するものではありません。メモリーの OC 設定を決めるときは、長時間のメモリーテストでも確認してください。",
                "PYPrime は Jaakko P. さんが MIT License で公開しているソフトウェアです（github.com/mbntr/PYPrime-2.x）。"),
        };
        var dialog = Dialog("PYPrime について", null, null, "閉じる");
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
        ulong need = PyPrime.SieveBytes(m.Size);
        var parts = new List<string>();
        if (history.LastPrime(m.Size) is { } last) parts.Add($"約{last.RunTimes.Average() * m.Runs + 2:0}秒");
        parts.Add($"{m.Size} × {m.Runs}回");
        parts.Add(need >= 1UL << 30 ? $"メモリー {need / 1e9:0.0} GB" : $"メモリー {need / 1e6:0} MB");
        if (need + MemoryMargin > SystemInfo.AvailableMemory) parts.Add("空きメモリー不足");
        ModeText.Text = string.Join(" ・ ", parts);
        if (!running)
        {
            double best = history.BestPrime(m.Size);
            BestText.Text = best > 0 ? $"{m.Size} の自己ベスト {best:0.000} 秒" : "";
        }
        HistoryNote.Text = $"{m.Name} ・ {m.Size} ・ 秒（小さいほど速い、×は不安定）";
        HistoryChart.Show(history.Runs.Where(r => r.IsPyPrime && r.Size == m.Size));
        HistoryList.ItemsSource = history.Runs.Where(r => r.IsPyPrime).Reverse().ToList();
        ClearButton.IsEnabled = history.Runs.Any(r => r.IsPyPrime) && !running;
        CopyButton.Visibility = shown != null && !running ? Visibility.Visible : Visibility.Collapsed;
    }

    CheckTile[] Checks => [ValidCheck, SpreadCheck, WheaCheck];

    // ---------------------------------------------------------------- run

    async Task<bool> ConfirmAsync(Mode m)
    {
        if (!settings.CautionAccepted)
        {
            var dialog = Dialog("テストの前に", string.Join("\n\n",
                "テストは CPU とメモリーに負荷をかけます。OC 設定が不安定だと、PC がフリーズしたり突然再起動したりすることがあります。",
                "作業中のファイルを保存してから実行してください。",
                "このアプリは温度を表示できません。冷却に不安がある場合は、別のツールで温度を見ながら実行してください。"),
                "理解して開始", "キャンセル");
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return false;
            settings.CautionAccepted = true;
            settings.Save();
        }
        ulong need = PyPrime.SieveBytes(m.Size) + MemoryMargin, free = SystemInfo.AvailableMemory;
        if (need > free)
        {
            await Dialog("空きメモリーが足りません",
                $"PYPrime {m.Size} には約 {need / 1e9:0.0} GB の空きメモリーが必要ですが、いまは {free / 1e9:0.0} GB です。ほかのアプリを閉じるか、小さいモードを選んでください。",
                null, "閉じる").ShowAsync();
            return false;
        }
        return true;
    }

    async Task RunAsync()
    {
        if (running || exeMissing) return;
        var m = Selected;
        // test hook: a tiny size that does not stress the PC; not recorded
        bool light = Args.Contains("--light");
        if (light) m = m with { Size = "32M", Runs = 3 };
        else if (!await ConfirmAsync(m)) return;
        if (running) return;
        running = true;
        RunningChanged?.Invoke();
        record = !light && !Args.Contains("--no-record");
        NoticeBar.IsOpen = false;
        Begin(m);

        int exit;
        try { exit = await pyprime.RunAsync(m.Size, m.Runs, lp, OnEvent, () => Stage("PYPrime の準備中")); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException) { exit = -1; error ??= "start"; }

        History.ClearRunning();
        hangTimer.Stop();
        quiet.Stop();
        if (stopRequested && error == null && !hung) Cancelled();
        else
        {
            PhaseText.Text = "ハードウェアエラーを確認中";
            await Task.Delay(1500);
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

    void Stage(string text)
    {
        if (record) History.MarkRunning(run, text);
    }

    void Begin(Mode m)
    {
        mode = m;
        stopRequested = hung = started = false;
        error = null;
        invalidRun = 0;
        times.Clear();
        shown = null;
        (lp, core) = PyPrime.BestCore();
        run = new RunRecord
        {
            Test = RunRecord.PyPrime, Time = DateTime.Now, Mode = m.Name, Size = m.Size, Core = core,
            Library = "PYPrime 2.2", Note = NoteBox.Text.Trim(),
        };

        RunButton.Content = "停止";
        RunButton.Style = (Style)Application.Current.Resources["DefaultButtonStyle"];
        ModeBar.IsEnabled = ClearButton.IsEnabled = false;
        CopyButton.Visibility = Visibility.Collapsed;
        ScoreText.Text = "--";
        AutomationProperties.SetName(ScoreBlock, "平均タイム 計測中");
        Progress.Value = 0;
        Progress.Opacity = 1;
        PhaseText.Text = "準備中";
        RunChart.Reset();
        foreach (var c in Checks) c.Set(State.Idle, "待機中");
        CoreCheck.Set(State.Running, $"コア {core}", "優先度「高」で実行中");
        CoreText.Text = $"PYPrime 2.2 ・ コア {core} で実行";
        SetVerdict(State.Running, "テスト中", "しばらくお待ちください。止めるときは「停止」を押します。");

        quiet.Restart();
        hangTimer.Start();
    }

    void OnEvent(PrimeEvent e)
    {
        quiet.Restart();
        if (stopRequested) return;
        switch (e.Kind)
        {
            case "step":
                if (!started || e.Step == 1) Stage($"PYPrime の {e.Run} 回目");
                started = true;
                PhaseText.Text = mode.Runs > 1 ? $"{e.Run} / {mode.Runs} 回目を計算中" : "計算中";
                Progress.Value = Math.Min(1, (e.Run - 1 + e.Step / 10.0) / mode.Runs);
                ValidCheck.Set(State.Running, "確認中");
                break;

            case "run":
                started = true;
                RunChart.Add(e.Run, e.Seconds);
                Progress.Value = (double)e.Run / mode.Runs;
                if (!e.Valid)
                {
                    invalidRun = e.Run;
                    RunChart.Headline = "INVALID";
                    RunChart.Note = $"{e.Run} 回目";
                    break;
                }
                times.Add(e.Seconds);
                double score = PyPrime.Score(times);
                ScoreText.Text = score.ToString("0.000");
                RunChart.Headline = $"{e.Seconds:0.000} 秒";
                RunChart.Note = $"{e.Run} 回目";
                break;
        }
    }

    /// <summary>A hung benchmark prints nothing. The limit leaves room for slow PCs and the silent last phase.</summary>
    void CheckHang()
    {
        if (!running || hung || stopRequested || error != null) return;
        double sizeB = PyPrime.SieveBytes(mode.Size) * 8 / 1e9;
        if (!started && quiet.Elapsed.TotalSeconds > StartLimit)
        {
            error = "start";
            pyprime.Kill();
        }
        else if (started && quiet.Elapsed.TotalSeconds > 60 + 12 * sizeB)
        {
            hung = true;
            pyprime.Kill();
        }
    }

    // ---------------------------------------------------------------- result

    void Cancelled()
    {
        PhaseText.Text = "停止しました";
        foreach (var c in Checks)
            if (c.State is State.Running or State.Idle) c.Set(State.Idle, "未実行");
        CoreCheck.Set(State.Idle, $"コア {core}", "Windows が選んだ最速のコア");
        SetVerdict(State.Idle, "停止しました", "この回は記録していません。");
    }

    void Finish(int exit, HardwareErrors? whea)
    {
        CoreCheck.Set(State.Idle, $"コア {core}", "Windows が選んだ最速のコア");
        if (error != null)
        {
            PhaseText.Text = "実行できません";
            foreach (var c in Checks) c.Set(State.Idle, "未実行");
            SetVerdict(State.Warn, "PYPrime を実行できませんでした",
                "PYPrime が起動しないか、応答しませんでした。セキュリティソフトに止められていないか確認し、アプリを再インストールしてください。");
            return;
        }

        bool completed = invalidRun > 0 || times.Count >= mode.Runs;
        bool crashed = !completed && (hung || Engine.IsComputeFault(exit));
        var problems = new List<string>();
        if (invalidRun > 0) problems.Add($"{invalidRun} 回目の計算結果が正しくありません（INVALID）。");
        if (hung) problems.Add("計算が途中で止まり、応答しなくなりました。");
        else if (crashed) problems.Add($"PYPrime が異常終了しました（コード 0x{exit:X8}）。メモリーや CPU の計算ミスで起きる落ち方です。");
        if (whea?.Cpu > 0) problems.Add($"Windows がメモリー・CPU のハードウェアエラーを {whea.Cpu} 件記録しました。");

        if (whea == null) WheaCheck.Set(State.Idle, "確認不可", "イベントログを読み取れません");
        else if (whea.Cpu > 0) WheaCheck.Set(State.Fail, $"{whea.Cpu} 件", "メモリー・CPU のエラー");
        else if (whea.Pcie > 0) WheaCheck.Set(State.Warn, $"PCIe {whea.Pcie} 件", "グラフィックボードや SSD 由来のことが多く、メモリーの OC とは無関係な場合があります");
        else WheaCheck.Set(State.Pass, "なし", "テスト中の WHEA 記録");

        if (!completed && problems.Count == 0)
        {
            PhaseText.Text = "中断されました";
            foreach (var c in Checks)
                if (c.State is State.Running or State.Idle) c.Set(State.Idle, "未実行");
            SetVerdict(State.Warn, "テストが中断されました",
                $"PYPrime が途中で終了しました（コード 0x{exit:X8}）。セキュリティソフトが止めた可能性があります。この回は記録していません。");
            return;
        }

        if (invalidRun > 0) ValidCheck.Set(State.Fail, "INVALID", $"{invalidRun} 回目で答えが違いました");
        else if (completed) ValidCheck.Set(State.Pass, "すべて VALID", $"{times.Count} 回とも正しい答え");
        else ValidCheck.Set(State.Fail, "中断", "途中で終了したため確認できません");

        double spread = 0;
        if (invalidRun > 0) SpreadCheck.Set(State.Idle, "未確認", "答えが違ったため比べていません");
        else if (times.Count >= 2)
        {
            double mean = times.Average();
            spread = Math.Sqrt(times.Sum(t => (t - mean) * (t - mean)) / times.Count) / mean * 100;
            SpreadCheck.Set(spread <= SpreadLimit ? State.Pass : State.Warn, $"±{spread:0.0}%",
                spread <= SpreadLimit ? $"{times.Min():0.000} ～ {times.Max():0.000} 秒" : "ほかのアプリの負荷や温度の影響があります");
        }
        else SpreadCheck.Set(State.Idle, times.Count == 1 ? "1回のみ" : "未確認", times.Count == 1 ? "回数が1回のため比べられません" : null);

        run.RunTimes = [.. times];
        run.Seconds = invalidRun > 0 ? 0 : PyPrime.Score(times);
        ScoreText.Text = run.Seconds > 0 ? run.Seconds.ToString("0.000") : "--";
        AutomationProperties.SetName(ScoreBlock, run.Seconds > 0 ? $"平均タイム {run.Seconds:0.000} 秒" : "平均タイム なし");
        PhaseText.Text = crashed ? "異常終了しました" : "完了";

        if (problems.Count > 0)
        {
            run.Verdict = State.Fail;
            run.Summary = string.Join(" ", problems);
            SetVerdict(State.Fail, "不安定：エラーを検出しました", run.Summary + " メモリーの OC 設定を緩めてください。");
        }
        else if (spread > SpreadLimit)
        {
            run.Verdict = State.Warn;
            run.Summary = $"タイムのばらつきが大きい（±{spread:0.0}%）。";
            SetVerdict(State.Warn, "要確認：タイムがばらついています",
                "答えはすべて正しいものの、タイムが安定しませんでした。ほかのアプリを閉じてから、もう一度実行してください。");
        }
        else
        {
            run.Verdict = State.Pass;
            run.Summary = $"エラーなし、{run.Seconds:0.000} 秒";
            double best = history.BestPrime(run.Size);
            string delta = best <= 0 ? ""
                : run.Seconds < best ? $"自己ベストを {best - run.Seconds:0.000} 秒更新しました。"
                : $"自己ベスト比 {(run.Seconds / best - 1) * 100:+0.0;-0.0}%。";
            SetVerdict(State.Pass, $"エラーは見つかりませんでした（{run.Seconds:0.000} 秒）",
                delta + "PYPrime は短時間のベンチマークなので、メモリーの安定性は長時間のテストでも確認してください。");
        }
        if (record)
        {
            history.Add(run);
            shown = run;
        }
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
        FrameworkElementAutomationPeer.FromElement(VerdictTitle)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}
