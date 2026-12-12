using System.Runtime.InteropServices;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;

namespace LinpackOC;

public sealed partial class MainWindow : Window
{
    bool closeConfirmed;

    public MainWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico"));
        if (!MicaController.IsSupported())
        {
            // Windows 10: no Mica, so paint a plain background instead of leaving the window black
            SystemBackdrop = null;
            RootGrid.Background = (Brush)Application.Current.Resources["SolidBackgroundFillColorBaseBrush"];
        }

        double scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        int w = Math.Min((int)(1280 * scale), area.Width - 40), h = Math.Min((int)(1040 * scale), area.Height - 40);
        AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h));
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.PreferredMinimumWidth = Math.Min((int)(640 * scale), area.Width);
            p.PreferredMinimumHeight = Math.Min((int)(480 * scale), area.Height);
        }
        AppWindow.Closing += OnClosing;
        Closed += (_, _) => Page.Stop();
    }

    async void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (!Page.IsRunning || closeConfirmed) return;
        args.Cancel = true;
        var dialog = new ContentDialog
        {
            XamlRoot = Content.XamlRoot, Title = "テスト中です", Content = "テストを止めて閉じますか？この回は記録されません。",
            PrimaryButtonText = "止めて閉じる", CloseButtonText = "続ける", DefaultButton = ContentDialogButton.Close,
            RequestedTheme = ((FrameworkElement)Content).ActualTheme,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        closeConfirmed = true;
        Page.Stop();
        Close();
    }

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(nint hwnd);
}
