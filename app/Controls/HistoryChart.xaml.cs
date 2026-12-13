using LinpackOC.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace LinpackOC.Controls;

/// <summary>Score of each run in order; failed runs are crosses instead of dots.</summary>
public sealed partial class HistoryChart : UserControl
{
    const double PadLeft = 44, PadRight = 16, PadTop = 12, PadBottom = 12;
    const int MaxRuns = 30;

    List<RunRecord> runs = [];
    readonly List<Point> centers = [];

    public HistoryChart()
    {
        InitializeComponent();
        Plot.SizeChanged += (_, _) => Redraw();
        ActualThemeChanged += (_, _) => Redraw();
        Plot.PointerMoved += OnPointerMoved;
        Plot.PointerExited += (_, _) => Tip.Visibility = Visibility.Collapsed;
    }

    /// <summary>The number plotted for a run; GFLOPS unless set.</summary>
    public Func<RunRecord, double> Value { get; set; } = r => r.Gflops;
    /// <summary>The middle line of the tooltip.</summary>
    public Func<RunRecord, string> Describe { get; set; } = r => $"{r.GflopsText} GFLOPS\n{r.WattsText}   {r.MhzText}";

    public void Show(IEnumerable<RunRecord> all)
    {
        runs = all.TakeLast(MaxRuns).ToList();
        Tip.Visibility = Visibility.Collapsed;
        Redraw();
    }

    void Redraw()
    {
        Back.Children.Clear();
        Dots.Children.Clear();
        centers.Clear();
        Stroke.Data = null;
        EmptyText.Visibility = runs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        double w = Plot.ActualWidth, h = Plot.ActualHeight;
        if (runs.Count == 0 || w < 100 || h < 60) return;

        var scores = runs.Select(Value).Where(v => v > 0).DefaultIfEmpty(0).ToList();
        double lo = scores.Min(), hi = scores.Max(), pad = Math.Max((hi - lo) * 0.15, hi * 0.01);
        var (y0, y1, step) = LineChart.NiceScale(Math.Max(0, lo - pad), hi + pad);
        double Y(double v) => PadTop + (y1 - v) / (y1 - y0) * (h - PadTop - PadBottom);

        for (double v = y0; v <= y1 + step / 2; v += step)
        {
            Back.Children.Add(new Line { X1 = PadLeft, X2 = w - PadRight, Y1 = Y(v), Y2 = Y(v), Stroke = GridProto.Stroke, StrokeThickness = 1 });
            var t = new TextBlock
            {
                Text = v.ToString(step < 0.01 ? "0.000" : step < 0.1 ? "0.00" : step < 1 ? "0.0" : "#,0"), FontSize = 11, Width = PadLeft - 10,
                TextAlignment = TextAlignment.Right, Foreground = TickProto.Foreground,
            };
            Canvas.SetTop(t, Y(v) - 8);
            Back.Children.Add(t);
        }

        double gap = Math.Min((w - PadLeft - PadRight - 24) / Math.Max(1, runs.Count - 1), 80);
        var line = new PolyLineSegment();
        for (int i = 0; i < runs.Count; i++)
        {
            var r = runs[i];
            double value = Value(r);
            var c = new Point(PadLeft + 12 + gap * i, value > 0 ? Y(value) : h - PadBottom);
            centers.Add(c);
            line.Points.Add(c);
            Dots.Children.Add(r.IsFail ? CrossAt(c) : DotAt(c, r));
        }
        if (runs.Count > 1)
        {
            var g = new PathGeometry();
            var f = new PathFigure { StartPoint = line.Points[0], IsFilled = false };
            f.Segments.Add(line);
            g.Figures.Add(f);
            Stroke.Data = g;
        }
    }

    UIElement DotAt(Point c, RunRecord r)
    {
        var e = new Ellipse { Width = 14, Height = 14, Fill = r.IsWarn ? Theme.Brush(State.Warn) : DotProto.Fill, Stroke = DotProto.Stroke, StrokeThickness = 2 };
        Canvas.SetLeft(e, c.X - 7);
        Canvas.SetTop(e, c.Y - 7);
        return e;
    }

    static UIElement CrossAt(Point c)
    {
        var g = new GeometryGroup();
        g.Children.Add(new LineGeometry { StartPoint = new(c.X - 5, c.Y - 5), EndPoint = new(c.X + 5, c.Y + 5) });
        g.Children.Add(new LineGeometry { StartPoint = new(c.X - 5, c.Y + 5), EndPoint = new(c.X + 5, c.Y - 5) });
        return new Microsoft.UI.Xaml.Shapes.Path
        {
            Data = g, Stroke = Theme.Brush(State.Fail), StrokeThickness = 3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        };
    }

    void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (centers.Count == 0) return;
        var pos = e.GetCurrentPoint(Plot).Position;
        int i = Enumerable.Range(0, centers.Count).MinBy(k => Math.Abs(centers[k].X - pos.X));
        if (Math.Abs(centers[i].X - pos.X) > 40) { Tip.Visibility = Visibility.Collapsed; return; }
        var r = runs[i];
        TipText.Text = $"{r.TimeText}   {r.VerdictText}\n{Describe(r)}" + (r.Note != "" ? $"\n{r.Note}" : "");
        Tip.Visibility = Visibility.Visible;
        Tip.Measure(new Size(300, 200));
        double tw = Tip.DesiredSize.Width, th = Tip.DesiredSize.Height;
        Canvas.SetLeft(Tip, centers[i].X + 12 + tw > Plot.ActualWidth ? centers[i].X - tw - 12 : centers[i].X + 12);
        Canvas.SetTop(Tip, Math.Clamp(centers[i].Y - th / 2, 0, Math.Max(0, Plot.ActualHeight - th)));
    }
}
