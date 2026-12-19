using Microsoft.UI.Xaml;

namespace Launcher;

public partial class App : Application
{
    static Mutex? _mutex;
    static EventWaitHandle? _showEvent;
    static int _showPending;

    public static AppConfig Config { get; private set; } = new();
    public static MainWindow? Window { get; private set; }
    public static TrayHost? Tray { get; private set; }
    public static nint Hwnd { get; private set; }

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            LogCrash(e.Exception);
            e.Handled = true;
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
#if DEBUG
        Launch.SelfCheck();
#endif
        if (!AcquireInstance())
            return;

        Config = Store.Load();
        foreach (var app in Config.Apps)
        {
            app.RefreshIcon();
            Watch(app);
        }

        var window = new MainWindow();
        Window = window;
        Hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
        Tray = new TrayHost();
        Tray.Rebuild(Config.Apps);
        try
        {
            StartupTask.RetargetThisExe();
        }
        catch (Exception ex)
        {
            LogCrash(ex);
        }

        if (Interlocked.Exchange(ref _showPending, 0) == 1 || !TrayStart())
            window.ShowFromTray();
    }

    static void LogCrash(Exception ex)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "EasyLauncher");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "crash.log"), DateTime.Now.ToString("s") + Environment.NewLine + ex + Environment.NewLine);
        }
        catch (IOException)
        {
        }
    }

    public static void Watch(PinnedApp app) =>
        app.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PinnedApp.RunAsAdmin))
                Store.Save(Config);
        };

    public static void Persist()
    {
        Store.Save(Config);
        var queue = Window?.DispatcherQueue;
        if (queue == null)
            Tray?.Rebuild(Config.Apps);
        else
            queue.TryEnqueue(() => Tray?.Rebuild(Config.Apps));
    }

    static bool TrayStart() =>
        Environment.GetCommandLineArgs().Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase));

    static bool AcquireInstance()
    {
        _mutex = new Mutex(true, @"Local\EasyLauncher.SingleInstance", out var created);
        if (!created)
        {
            SignalShow();
            Environment.Exit(0);
            return false;
        }

        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\EasyLauncher.ShowWindow");
        var thread = new Thread(() =>
        {
            while (_showEvent.WaitOne())
            {
                var window = Window;
                if (window == null)
                    Interlocked.Exchange(ref _showPending, 1);
                else
                    window.DispatcherQueue.TryEnqueue(window.ShowFromTray);
            }
        })
        { IsBackground = true, Name = "EasyLauncher.Show" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return true;
    }

    static void SignalShow()
    {
        for (var i = 0; i < 25; i++)
        {
            try
            {
                using var ev = EventWaitHandle.OpenExisting(@"Local\EasyLauncher.ShowWindow");
                ev.Set();
                return;
            }
            catch (WaitHandleCannotBeOpenedException)
            {
                Thread.Sleep(40);
            }
        }
    }
}
