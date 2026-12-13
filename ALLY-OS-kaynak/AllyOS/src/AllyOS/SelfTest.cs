using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AllyOS.Services;

namespace AllyOS;

/// <summary>Build-server check: opens every screen, saves a picture of each, exits non-zero on any error.
/// Changes nothing in Windows.</summary>
public static class SelfTest
{
    public static async void Run(Application app, string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            app.DispatcherUnhandledException += (_, e) => { e.Handled = true; Fail(app, folder, e.Exception); };
            var window = new MainWindow(testing: true);
            app.MainWindow = window;
            window.Show();
            await window.RunScreensAsync(folder);
            app.Shutdown(0);
        }
        catch (Exception ex) { Fail(app, folder, ex); }
    }

    private static void Fail(Application app, string folder, Exception ex)
    {
        Log.Error("selftest", ex);
        File.WriteAllText(Path.Combine(folder, "selftest-error.txt"), ex.ToString());
        app.Shutdown(1);
    }
}

public partial class MainWindow
{
    internal async Task RunScreensAsync(string folder)
    {
        Welcome.Visibility = Visibility.Collapsed;
        await RescanAsync();

        async Task Capture(string name)
        {
            await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle);
            await Task.Delay(300);
            var bitmap = new RenderTargetBitmap((int)Root.ActualWidth, (int)Root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(Root);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(folder, name + ".png"));
            png.Save(file);
        }

        for (var i = 0; i < TabNames.Length; i++)
        {
            Show(TabNames[i]);
            await Capture($"sekme-{i}");
        }
        for (var step = 0; step < WizardSteps; step++)
        {
            ShowWizard(step);
            await Capture($"sihirbaz-{step}");
        }
        FinishWizard();
        foreach (var theme in Themes.Keys)
        {
            _settings.Theme = theme;
            ApplyTheme();
            Show("Ana Ekran");
            await Capture("tema-" + theme);
        }
    }
}
