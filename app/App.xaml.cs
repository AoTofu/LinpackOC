using System.Diagnostics;
using System.Runtime.InteropServices;
using LinpackOC.Services;
using Microsoft.UI.Xaml;

namespace LinpackOC;

public partial class App : Application
{
    /// <summary>The installer checks this name to ask the user to close the app before updating.</summary>
    public const string MutexName = "LinpackOC-SingleInstance";

    static Mutex? instance;
    MainWindow? window;

    public App()
    {
        InitializeComponent();
        if (Environment.GetCommandLineArgs().Contains("--dark")) RequestedTheme = ApplicationTheme.Dark;
        UnhandledException += (_, e) => Log(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log(e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => Log(e.Exception);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // two copies would run two benchmarks at once and fight over the same files
        instance = new Mutex(true, MutexName, out bool first);
        if (!first)
        {
            ActivateOther();
            Exit();
            return;
        }
        window = new MainWindow();
        window.Activate();
    }

    static void ActivateOther()
    {
        using var self = Process.GetCurrentProcess();
        foreach (var p in Process.GetProcessesByName(self.ProcessName))
        {
            using (p)
            {
                if (p.Id == self.Id || p.MainWindowHandle == 0) continue;
                if (IsIconic(p.MainWindowHandle)) ShowWindow(p.MainWindowHandle, 9);   // SW_RESTORE
                SetForegroundWindow(p.MainWindowHandle);
                return;
            }
        }
    }

    /// <summary>Keeps a record of crashes of the app itself, for bug reports.</summary>
    static void Log(Exception? e)
    {
        if (e == null) return;
        try
        {
            Directory.CreateDirectory(SystemInfo.DataFolder);
            File.AppendAllText(Path.Combine(SystemInfo.DataFolder, "error.log"),
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} Linpack OC {SystemInfo.AppVersion} / {Environment.OSVersion}{Environment.NewLine}{e}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (Exception) { }
    }

    [DllImport("user32.dll")] static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] static extern bool ShowWindow(nint hwnd, int cmd);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint hwnd);
}
