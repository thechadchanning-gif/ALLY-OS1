using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AllyOS.Services;

namespace AllyOS;

public partial class MainWindow : Window
{
    private readonly Settings _settings = Settings.Load();
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer _toast = new() { Interval = TimeSpan.FromSeconds(3) };
    private Gamepad? _gamepad;
    private IInputElement? _beforeDialog;
    private List<Game> _games = new();
    private bool _scanning = true;

    private readonly bool _testing;

    public MainWindow(bool testing = false)
    {
        _testing = testing;
        InitializeComponent();

        // Recover the taskbar if a previous run ended without restoring it.
        if (!testing)
        {
            RestoreTaskbar();
            ApplyTaskbar();
        }

        ApplyTheme();
        ApplyImages();
        BuildTabs();
        _clock.Tick += (_, _) => Tick();
        _toast.Tick += (_, _) => { _toast.Stop(); ToastBox.Visibility = Visibility.Collapsed; };
        _clock.Start();
        Tick();

        if (!testing) Loaded += async (_, _) => await StartAsync();
        PreviewKeyDown += OnKey;
        if (testing) return;
        Closing += (_, _) => { RestoreTaskbar(); _settings.Save(); };
        Application.Current.SessionEnding += (_, _) => RestoreTaskbar();
    }

    private async Task StartAsync()
    {
        _gamepad = new Gamepad(() => IsActive);
        _gamepad.Pressed += OnPad;
        ApplyGamepad();
        if (!File.Exists(_settings.BackgroundImage)) FindWallpaper();
        Show("Ana Ekran");

        void Ready()
        {
            Welcome.Visibility = Visibility.Collapsed;
            if (_settings.SetupDone) FocusFirst(Page); else ShowWizard(0);
        }
        if (_settings.ShowWelcome)
        {
            var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(600)) { BeginTime = TimeSpan.FromSeconds(1.4) };
            fade.Completed += (_, _) => Ready();
            Welcome.BeginAnimation(OpacityProperty, fade);
        }
        else Ready();

        await RescanAsync();
        if (_settings.CheckUpdates) await CheckForUpdateAsync(silent: true);
    }

    private async Task RescanAsync()
    {
        _scanning = true;
        Refresh();
        _games = await Games.ScanAsync(_settings);
        _scanning = false;
        Refresh();
    }

    private void Tick()
    {
        var tr = CultureInfo.GetCultureInfo("tr-TR");
        ClockText.Text = DateTime.Now.ToString("HH:mm");
        DateText.Text = DateTime.Now.ToString("d MMMM dddd", tr);
        BatteryText.Text = "Pil " + Native.Battery();
        WifiText.Text = Native.Wifi();
        if (_homeClock is not null) _homeClock.Text = ClockText.Text;
        UpdateLive();
    }

    // ---------- Window / Windows integration ----------
    private void ApplyTaskbar()
    {
        if (!_settings.HideTaskbar) return;
        _settings.OriginalTaskbarState ??= Native.GetTaskbarState();
        _settings.Save();
        Native.SetTaskbarState(_settings.OriginalTaskbarState.Value | 1 /* auto-hide */);
    }

    private void RestoreTaskbar()
    {
        if (_settings.OriginalTaskbarState is not { } state) return;
        Native.SetTaskbarState(state);
        _settings.OriginalTaskbarState = null;
        _settings.Save();
    }

    private void GoToDesktop()
    {
        RestoreTaskbar();
        WindowState = WindowState.Minimized;
    }

    public void BringBack()
    {
        WindowState = WindowState.Maximized;
        Activate();
        ApplyTaskbar();
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        _clock.Stop();   // nothing to redraw while a game is in front
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        if (_testing) return;
        ApplyTaskbar();
        _clock.Start();
        Tick();
    }

    // ---------- Input ----------
    private void OnPad(Pad button)
    {
        if (Welcome.Visibility == Visibility.Visible) return;
        var dialog = Overlay.Visibility == Visibility.Visible;
        if (_padTest is not null) _padTest.Text = "Algılanan tuş: " + button;
        switch (button)
        {
            case Pad.Up: Move(FocusNavigationDirection.Up); break;
            case Pad.Down: Move(FocusNavigationDirection.Down); break;
            case Pad.Left: Move(FocusNavigationDirection.Left); break;
            case Pad.Right: Move(FocusNavigationDirection.Right); break;
            case Pad.A:
                (Keyboard.FocusedElement as ButtonBase)?.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                break;
            case Pad.B: Back(); break;
            case Pad.X when !dialog: if (Focused() is { } g) ToggleFavorite(g); break;
            case Pad.Y when !dialog: if (Focused() is { } o) GameOptions(o); break;
            case Pad.LB when !dialog: CycleTab(-1); break;
            case Pad.RB when !dialog: CycleTab(1); break;
            case Pad.Menu when !dialog: Show("Sistem"); FocusFirst(Page); break;
            case Pad.View: _ = ToggleKeyboard(); break;
        }
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { Back(); e.Handled = true; }
        else if (e.Key == Key.PageUp) CycleTab(-1);
        else if (e.Key == Key.PageDown) CycleTab(1);
    }

    private void Move(FocusNavigationDirection direction)
    {
        var horizontal = direction is FocusNavigationDirection.Left or FocusNavigationDirection.Right;
        if (Keyboard.FocusedElement is Slider slider && horizontal)
            slider.Value += direction == FocusNavigationDirection.Left ? -5 : 5;
        else if (Keyboard.FocusedElement is UIElement element && element != this)
            element.MoveFocus(new TraversalRequest(direction));
        else
            FocusFirst(Overlay.Visibility == Visibility.Visible ? Dialog : Page);
    }

    private static void FocusFirst(FrameworkElement root) =>
        root.Dispatcher.BeginInvoke(DispatcherPriority.Input,
            new Action(() => root.MoveFocus(new TraversalRequest(FocusNavigationDirection.First))));

    private Game? Focused() => (Keyboard.FocusedElement as FrameworkElement)?.Tag as Game;

    private void Back()
    {
        if (_wizardStep > 0) ShowWizard(_wizardStep - 1);
        else if (_wizardStep == 0) return;
        else if (Overlay.Visibility == Visibility.Visible) CloseDialog();
        else { Show("Ana Ekran"); FocusFirst(Page); }
    }

    private async Task ToggleKeyboard()
    {
        if (!await Native.ToggleKeyboardAsync()) Toast("Dokunmatik klavye açılamadı.");
    }

    // ---------- Dialog, toast, images ----------
    public void Toast(string message)
    {
        ToastText.Text = message;
        ToastBox.Visibility = Visibility.Visible;
        _toast.Stop();
        _toast.Start();
    }

    /// <summary>In-app dialog: unlike MessageBox it works with a gamepad.</summary>
    private void Ask(string title, string body, params (string Label, Action Run)[] choices)
    {
        if (Overlay.Visibility != Visibility.Visible) _beforeDialog = Keyboard.FocusedElement;
        Dialog.Children.Clear();
        Dialog.Children.Add(new TextBlock { Text = title, FontSize = 26, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
        Dialog.Children.Add(new TextBlock { Text = body, Margin = new Thickness(0, 10, 0, 16), TextWrapping = TextWrapping.Wrap });
        foreach (var (label, run) in choices)
            Dialog.Children.Add(Btn(label, () => { CloseDialog(); run(); }));
        Dialog.Children.Add(Btn("Vazgeç", CloseDialog));
        Shell.IsEnabled = false;
        Overlay.Visibility = Visibility.Visible;
        FocusFirst(Dialog);
    }

    private void CloseDialog()
    {
        Overlay.Visibility = Visibility.Collapsed;
        Shell.IsEnabled = true;
        if (_beforeDialog is UIElement { IsVisible: true } element) element.Focus();
        else FocusFirst(Page);
    }

    private static ImageSource? LoadImage(string? path, int width)
    {
        if (path is null || !File.Exists(path)) return null;
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.UriSource = new Uri(path);
            image.DecodePixelWidth = width;
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) { Log.Error("image " + path, ex); return null; }
    }

    private ImageSource? _wallpaper;

    private void ApplyImages()
    {
        _wallpaper = LoadImage(_settings.BackgroundImage, 1920);
        Backdrop.Source = _wallpaper;
        WelcomeImage.Source = LoadImage(_settings.WelcomeImage, 1920) ?? _wallpaper;
    }

    /// <summary>A picture named "allyos-tema" in Downloads or Pictures becomes the wallpaper.</summary>
    private bool FindWallpaper()
    {
        var folders = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };
        try
        {
            var found = folders.Where(Directory.Exists)
                .SelectMany(d => Directory.EnumerateFiles(d, "allyos-tema*"))
                .Where(f => Path.GetExtension(f).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".bmp")
                .OrderByDescending(f => File.GetLastWriteTime(f))
                .FirstOrDefault();
            if (found is null) return false;
            Directory.CreateDirectory(Log.Dir);
            var copy = Path.Combine(Log.Dir, "wallpaper" + Path.GetExtension(found));
            File.Copy(found, copy, true);
            _settings.BackgroundImage = copy;
            _settings.Save();
            ApplyImages();
            return true;
        }
        catch (Exception ex) { Log.Error("wallpaper", ex); return false; }
    }

    private static string? PickFile(string filter)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = filter };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}
