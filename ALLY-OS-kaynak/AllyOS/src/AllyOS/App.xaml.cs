using System.Threading;
using System.Windows;
using System.Windows.Threading;
using AllyOS.Services;

namespace AllyOS;

public partial class App : Application
{
    private Mutex? _mutex;
    private EventWaitHandle? _show;

    private EventWaitHandle? _quit;

    protected override void OnStartup(StartupEventArgs e)
    {
        if (e.Args.Contains("--uninstall")) { Maintenance.PrepareUninstall(); Shutdown(); return; }
        if (e.Args is ["--selftest", var folder]) { base.OnStartup(e); SelfTest.Run(this, folder); return; }

        _quit = new EventWaitHandle(false, EventResetMode.AutoReset, "AllyOS.Quit");
        _show = new EventWaitHandle(false, EventResetMode.AutoReset, "AllyOS.Show");
        _mutex = new Mutex(true, "AllyOS.Single", out var first);
        if (!first) { _show.Set(); Shutdown(); return; }

        base.OnStartup(e);
        DispatcherUnhandledException += OnCrash;
        TaskScheduler.UnobservedTaskException += (_, a) => { Log.Error("task", a.Exception); a.SetObserved(); };

        var window = new MainWindow();
        MainWindow = window;
        window.Show();

        // Starting the app a second time brings the running one back.
        ThreadPool.RegisterWaitForSingleObject(_show,
            (_, _) => Dispatcher.Invoke(window.BringBack), null, Timeout.Infinite, false);
        ThreadPool.RegisterWaitForSingleObject(_quit,
            (_, _) => Dispatcher.Invoke(window.Close), null, Timeout.Infinite, true);
    }

    private void OnCrash(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("unhandled", e.Exception);
        (MainWindow as MainWindow)?.Toast("Bir hata oluştu, ayrıntı log dosyasında.");
        e.Handled = true;
    }
}
