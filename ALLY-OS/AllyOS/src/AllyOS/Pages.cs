using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AllyOS.Services;

namespace AllyOS;

public partial class MainWindow
{
    private static readonly string[] TabNames = { "Ana Ekran", "Kütüphane", "Uygulamalar", "İndirmeler", "Sistem", "Ayarlar" };
    private const string Images = "Görseller|*.png;*.jpg;*.jpeg;*.bmp";
    private const string Programs = "Uygulamalar|*.exe;*.lnk;*.url";

    private string _tab = "Ana Ekran";
    private string _filter = "Tümü";
    private TextBlock? _cpu, _ram, _temp, _battery, _homeClock;
    private StackPanel? _downloads;
    private string _installStatus = "";
    private bool _installing;

    private Button Btn(string label, Action click)
    {
        var button = new Button { Content = label };
        button.Click += (_, _) => click();
        return button;
    }

    private void BuildTabs()
    {
        foreach (var name in TabNames)
        {
            var tab = Btn(name, () => Show(name));
            tab.Tag = name;
            Tabs.Children.Add(tab);
        }
    }

    private void CycleTab(int step)
    {
        var index = (Array.IndexOf(TabNames, _tab) + step + TabNames.Length) % TabNames.Length;
        Show(TabNames[index]);
        FocusFirst(Page);
    }

    private void Refresh()
    {
        // Rebuilding the page drops focus, so put it back on the same item.
        var focused = (System.Windows.Input.Keyboard.FocusedElement as FrameworkElement)?.Tag as Game;
        var inPage = System.Windows.Input.Keyboard.FocusedElement is DependencyObject d && Page.IsAncestorOf(d);
        Show(_tab);
        if (!inPage) return;
        var again = focused is null ? null : Descendants(Page).FirstOrDefault(b => b.Tag is Game g && g.Id == focused.Id);
        if (again is null) FocusFirst(Page);
        else Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new Action(() => again.Focus()));
    }

    private static IEnumerable<Button> Descendants(Panel panel)
    {
        foreach (var child in panel.Children)
        {
            if (child is Button b) yield return b;
            if (child is Panel p) foreach (var inner in Descendants(p)) yield return inner;
        }
    }

    private void Show(string tab)
    {
        _tab = tab;
        _cpu = _ram = _temp = _battery = _homeClock = null;
        var home = tab == "Ana Ekran";
        Backdrop.Source = _wallpaper;
        Backdrop.Opacity = home ? 1 : 0.18;
        Status.Visibility = home ? Visibility.Hidden : Visibility.Visible;
        _downloads = null;
        Page.Children.Clear();
        Scroller.ScrollToTop();
        foreach (Button b in Tabs.Children)
        {
            var on = (string)b.Tag == tab;
            b.Content = Spaced((string)b.Tag);
            b.FontSize = 13;
            b.Background = on ? (Brush)FindResource("Panel") : Brushes.Transparent;
            b.Foreground = (Brush)FindResource(on ? "Ink" : "Muted");
        }
        switch (tab)
        {
            case "Ana Ekran": HomePage(); break;
            case "Kütüphane": LibraryPage(); break;
            case "Uygulamalar": AppsPage(); break;
            case "İndirmeler": DownloadsPage(); break;
            case "Sistem": SystemPage(); break;
            default: SettingsPage(); break;
        }
    }

    private void Heading(string text) => Page.Children.Add(new TextBlock
    { Text = text, FontSize = 22, FontWeight = FontWeights.SemiBold, Margin = new Thickness(6, 12, 0, 6) });

    private void Note(string text) => Page.Children.Add(new TextBlock
    { Text = text, Foreground = (Brush)FindResource("Muted"), Margin = new Thickness(6, 2, 0, 6), TextWrapping = TextWrapping.Wrap });

    private WrapPanel Row(params Button[] buttons)
    {
        var panel = new WrapPanel();
        foreach (var b in buttons) panel.Children.Add(b);
        Page.Children.Add(panel);
        return panel;
    }

    private Button Link(string label, string target, string? args = null) =>
        Btn(label, () => { if (!Native.Open(target, args)) Toast(label + " açılamadı. Kurulu mu?"); });

    // ---------- Games ----------
    private Button Tile(Game game, double width = 176)
    {
        var art = LoadImage(_settings.Covers.GetValueOrDefault(game.Id) ?? game.Cover, 400);
        var height = width * 1.5;
        var content = new Grid { Width = width, Height = height };
        if (art is not null) content.Children.Add(new Image { Source = art, Stretch = Stretch.UniformToFill });
        else content.Children.Add(new TextBlock
        {
            Text = game.Name, FontSize = 24, FontWeight = FontWeights.Black, TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center, Margin = new Thickness(10)
        });
        content.Children.Add(new Border
        {
            VerticalAlignment = VerticalAlignment.Bottom, Background = new SolidColorBrush(Color.FromArgb(215, 0, 0, 0)),
            Padding = new Thickness(8, 5, 8, 5),
            Child = new TextBlock { Text = (_settings.Favorites.Contains(game.Id) ? "★ " : "") + game.Name, FontSize = 14 }
        });
        content.Clip = new RectangleGeometry(new Rect(0, 0, width, height), 3, 3);

        var tile = new Button { Content = content, Padding = new Thickness(0), Tag = game };
        tile.Click += (_, _) => Play(game);
        tile.MouseRightButtonUp += (_, _) => GameOptions(game);   // long-press on touch
        tile.GotKeyboardFocus += (_, _) =>
        {
            if (_tab != "Ana Ekran") Backdrop.Source = LoadImage(game.Hero, 1920) ?? _wallpaper;
        };
        return tile;
    }

    private void Play(Game game)
    {
        if (!Native.Open(game.Target, game.Args)) { Toast(game.Name + " başlatılamadı."); return; }
        _settings.LastPlayed[game.Id] = DateTime.Now;
        _settings.Save();
        Toast(game.Name + " başlatılıyor…");
        Refresh();
    }

    private void ToggleFavorite(Game game)
    {
        if (!_settings.Favorites.Remove(game.Id)) _settings.Favorites.Add(game.Id);
        _settings.Save();
        Refresh();
    }

    private void GameOptions(Game game)
    {
        var choices = new List<(string, Action)>
        {
            ("Oyna", () => Play(game)),
            (_settings.Favorites.Contains(game.Id) ? "Favorilerden çıkar" : "Favorilere ekle", () => ToggleFavorite(game)),
            ("Kapak görseli seç (dokunmatik)", () =>
            {
                if (PickFile(Images) is not { } file) return;
                _settings.Covers[game.Id] = file; _settings.Save(); Refresh();
            }),
            ("Kütüphaneden gizle", () => { _settings.Hidden.Add(game.Id); _settings.Save(); Refresh(); })
        };
        if (game.Id.StartsWith("custom:"))
            choices.Add(("Listeden kaldır", async () =>
            {
                _settings.CustomGames.RemoveAll(c => "custom:" + c.Path == game.Id);
                _settings.Save(); await RescanAsync();
            }));
        Ask(game.Name, game.Store, choices.ToArray());
    }

    private IEnumerable<Game> Visible() => _games.Where(g => !_settings.Hidden.Contains(g.Id));

    private static string Spaced(string text) =>
        string.Join("\u2009", text.ToUpper(System.Globalization.CultureInfo.GetCultureInfo("tr-TR")).ToCharArray());

    // The middle of the screen stays empty so the wallpaper's subject is visible.
    private void HomePage()
    {
        var recent = Visible().Where(g => _settings.LastPlayed.ContainsKey(g.Id))
            .OrderByDescending(g => _settings.LastPlayed[g.Id]).Take(4).ToList();
        var shown = recent.Count > 0 ? recent : Visible().Take(4).ToList();

        var grid = new Grid { Height = 500 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(290) });
        Page.Children.Add(grid);

        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
        _homeClock = new TextBlock { Text = DateTime.Now.ToString("HH:mm"), FontSize = 82, FontWeight = FontWeights.Light, Margin = new Thickness(6, 0, 0, 0) };
        left.Children.Add(_homeClock);
        left.Children.Add(new TextBlock { Text = Spaced(DateText.Text), FontSize = 12, Foreground = (Brush)FindResource("Muted"), Margin = new Thickness(8, 0, 0, 14) });
        left.Children.Add(new Border { Height = 1, Width = 220, Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(8, 0, 0, 14) });
        left.Children.Add(new TextBlock { Text = Spaced("Hoş geldin, " + Environment.UserName), FontSize = 13, Margin = new Thickness(8, 0, 0, 14) });
        void Menu(string label, Action click)
        {
            var button = Btn(label, click);
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            button.Width = 260;
            button.HorizontalAlignment = HorizontalAlignment.Left;
            left.Children.Add(button);
        }
        if (shown.Count > 0) Menu("▶  " + shown[0].Name, () => Play(shown[0]));
        Menu("Kütüphane", () => { Show("Kütüphane"); FocusFirst(Page); });
        Menu("Windows masaüstü", GoToDesktop);
        grid.Children.Add(left);

        var right = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
        right.Children.Add(new TextBlock
        {
            Text = Spaced(_scanning ? "Taranıyor…" : shown.Count == 0 ? "Oyun bulunamadı" : recent.Count > 0 ? "Son oynananlar" : "Oyunların"),
            FontSize = 12, Foreground = (Brush)FindResource("Muted"), Margin = new Thickness(8, 0, 0, 6)
        });
        var tiles = new WrapPanel();
        foreach (var game in shown) tiles.Children.Add(Tile(game, 120));
        right.Children.Add(tiles);
        Grid.SetColumn(right, 2);
        grid.Children.Add(right);
    }

    private void LibraryPage()
    {
        var filters = new[] { "Tümü", "Favoriler", "Steam", "Epic", "Xbox", "GOG", "Eklenen" };
        Row(filters.Select(f =>
        {
            var b = Btn(f == _filter ? "● " + f : f, () => { _filter = f; Show(_tab); FocusFirst(Page); });
            return b;
        }).ToArray());
        Row(Btn("+ Oyun ekle", async () =>
            {
                if (PickFile(Programs) is not { } file) return;
                _settings.CustomGames.Add(new Shortcut { Name = Path.GetFileNameWithoutExtension(file), Path = file });
                _settings.Save(); await RescanAsync();
            }),
            Btn("Yeniden tara", async () => await RescanAsync()),
            Btn("Gizlenenleri geri getir", () => { _settings.Hidden.Clear(); _settings.Save(); Refresh(); }));

        var games = Visible().Where(g => _filter switch
        {
            "Tümü" => true,
            "Favoriler" => _settings.Favorites.Contains(g.Id),
            _ => g.Store == _filter
        }).ToList();
        if (_scanning) Note("Oyunlar taranıyor…");
        else if (games.Count == 0) Note("Bu kategoride oyun yok.");
        Row(games.Select(g => Tile(g)).ToArray());
    }

    // ---------- Apps ----------
    private void AppsPage()
    {
        Heading("Mağazalar ve araçlar");
        Row(Link("Steam", "steam://open/bigpicture"), Link("Epic Games", "com.epicgames.launcher://"),
            Link("Xbox", "xbox:"), Link("Microsoft Store", "ms-windows-store:"),
            Link("GOG Galaxy", "goggalaxy://"), Link("Tarayıcı", "https://www.bing.com"),
            Link("Dosya Gezgini", "explorer.exe"), Link("Görev Yöneticisi", "taskmgr.exe"));

        Heading("Eklediklerin");
        var mine = _settings.CustomApps.Select(a => Btn(a.Name, () =>
            Ask(a.Name, a.Path,
                ("Aç", () => { if (!Native.Open(a.Path)) Toast("Açılamadı."); }),
                ("Listeden kaldır", () => { _settings.CustomApps.Remove(a); _settings.Save(); Refresh(); })))).ToList();
        mine.Add(Btn("+ Uygulama ekle", () =>
        {
            if (PickFile(Programs) is not { } file) return;
            _settings.CustomApps.Add(new Shortcut { Name = Path.GetFileNameWithoutExtension(file), Path = file });
            _settings.Save(); Refresh();
        }));
        Row(mine.ToArray());

        Heading("Başlat menüsü");
        Row(StartMenu().Select(f => Link(Path.GetFileNameWithoutExtension(f), f)).ToArray());
    }

    private static IEnumerable<string> StartMenu()
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        return new[] { Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.Programs }
            .Select(Environment.GetFolderPath).Where(Directory.Exists)
            .SelectMany(d => Directory.EnumerateFiles(d, "*.lnk", options))
            .Where(f => !Path.GetFileName(f).Contains("uninstall", StringComparison.OrdinalIgnoreCase))
            .DistinctBy(f => Path.GetFileName(f))
            .OrderBy(f => Path.GetFileName(f));
    }

    // ---------- Downloads ----------
    private void DownloadsPage()
    {
        Heading("Devam eden indirmeler");
        _downloads = new StackPanel();
        Page.Children.Add(_downloads);
        UpdateDownloads();
        Row(Link("Steam indirmeleri", "steam://open/downloads"), Link("Epic Games", "com.epicgames.launcher://"),
            Link("Xbox", "xbox:"), Link("Store güncellemeleri", "ms-windows-store://downloadsandupdates"));
        Note("İlerleme çubuğu yalnızca Steam için okunabiliyor. Epic ve Xbox indirmeleri kendi uygulamalarında görünür.");

        Heading("Uygulama kur (winget)");
        Row(Winget.Catalog.Select(p => Btn(p.Name, () => ConfirmInstall(p))).ToArray());
    }

    private void ConfirmInstall(Package package)
    {
        if (_installing) { Toast("Önce mevcut kurulum bitsin."); return; }
        Ask(package.Name + " kurulsun mu?",
            $"Kaynak: winget ({package.Id}). Devam edersen paketin ve kaynağın lisans koşullarını kabul etmiş olursun. Windows ayrıca yönetici onayı isteyebilir.",
            ("Kur", async () =>
            {
                _installing = true;
                _installStatus = package.Name + ": başlatılıyor…";
                UpdateDownloads();
                var ok = await Winget.InstallAsync(package, line =>
                {
                    _installStatus = package.Name + ": " + line;
                    UpdateDownloads();
                });
                _installing = false;
                _installStatus = package.Name + (ok ? ": kuruldu ✓" : ": kurulamadı veya zaten güncel. Ayrıntı: " + _installStatus);
                UpdateDownloads();
                Toast(package.Name + (ok ? " kuruldu." : " kurulamadı."));
            }));
    }

    private void UpdateDownloads()
    {
        if (_downloads is null) return;
        _downloads.Children.Clear();
        void Line(string text) => _downloads.Children.Add(new TextBlock { Text = text, Margin = new Thickness(6, 3, 6, 3) });

        if (_installStatus.Length > 0) Line(_installStatus);
        if (_installing) _downloads.Children.Add(new ProgressBar { IsIndeterminate = true, Height = 6, Margin = new Thickness(6) });
        try
        {
            var list = Games.SteamDownloads();
            if (list.Count == 0 && !_installing) Line("Bekleyen Steam indirmesi yok.");
            foreach (var d in list)
            {
                Line($"{d.Name} — %{100.0 * d.Done / d.Total:0}");
                _downloads.Children.Add(new ProgressBar
                { Maximum = d.Total, Value = d.Done, Height = 8, Margin = new Thickness(6), Foreground = Brushes.White });
            }
        }
        catch (Exception ex) { Log.Error("downloads", ex); }
    }

    // ---------- System ----------
    private void SystemPage()
    {
        Heading("Performans");
        var cards = new WrapPanel();
        TextBlock Card(string title)
        {
            var value = new TextBlock { Text = "…", FontSize = 24, FontWeight = FontWeights.Bold };
            var stack = new StackPanel { Width = 250 };
            stack.Children.Add(new TextBlock { Text = title, Foreground = (Brush)FindResource("Muted") });
            stack.Children.Add(value);
            cards.Children.Add(new Border
            { Background = (Brush)FindResource("Panel"), CornerRadius = new CornerRadius(16), Padding = new Thickness(18), Margin = new Thickness(6), Child = stack });
            return value;
        }
        _cpu = Card("CPU"); _ram = Card("RAM"); _temp = Card("Termal bölge"); _battery = Card("Pil");
        Page.Children.Add(cards);
        UpdateLive();

        Heading("Hızlı ayarlar");
        Level("Ses", Native.GetVolume(), 0, Native.SetVolume);
        Level("Parlaklık", Native.GetBrightness(), 5, Native.SetBrightness);
        Row(Link("Wi‑Fi", "ms-settings:network-wifi"), Link("Bluetooth", "ms-settings:bluetooth"),
            Link("Ses ayarları", "ms-settings:sound"), Link("Ekran", "ms-settings:display"),
            Link("Bildirimler", "ms-settings:notifications"), Btn("Klavye", () => _ = ToggleKeyboard()));

        Heading("Güç ve FPS");
        Row(Btn("Armoury Crate SE", async () =>
            { if (!await Native.OpenPackageAsync("ArmouryCrate")) Toast("Armoury Crate SE bulunamadı."); }),
            Link("Windows güç modu", "ms-settings:powersleep"),
            Link("Game Bar (FPS)", "ms-gamebar:"));
        Note("FPS göstergesi için Armoury Crate SE Command Center veya Game Bar Performans penceresini kullan.");

        Heading("Oturum");
        Row(Btn("Windows masaüstü", GoToDesktop),
            Link("Dosya Gezgini", "explorer.exe"),
            Btn("Uyku / kapat", () => Ask("Güç", "Ne yapmak istersin?",
                ("Uyku", () => SetSuspendState(false, false, false)),
                ("Yeniden başlat", () => Native.Open("shutdown.exe", "/r /t 0")),
                ("Kapat", () => Native.Open("shutdown.exe", "/s /t 0")))),
            Btn("ALLY OS'tan çık", Close));
    }

    [System.Runtime.InteropServices.DllImport("powrprof.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.U1)]
    private static extern bool SetSuspendState(bool hibernate, bool force, bool disableWake);

    private void Level(string name, int? value, int minimum, Action<int> set)
    {
        if (value is null) { Note(name + ": bu cihazda uygulamadan ayarlanamıyor."); return; }
        var row = new DockPanel { Margin = new Thickness(6), Width = 700, HorizontalAlignment = HorizontalAlignment.Left };
        var label = new TextBlock { Text = name, Width = 120, FontSize = 18 };
        var number = new TextBlock { Text = "%" + value, Width = 60, FontSize = 18 };
        var slider = new Slider
        { Minimum = minimum, Maximum = 100, Value = value.Value, Height = 36, IsMoveToPointEnabled = true, SmallChange = 5 };
        slider.ValueChanged += (_, e) => { number.Text = $"%{e.NewValue:0}"; set((int)e.NewValue); };
        DockPanel.SetDock(label, Dock.Left);
        DockPanel.SetDock(number, Dock.Right);
        row.Children.Add(label);
        row.Children.Add(number);
        row.Children.Add(slider);
        Page.Children.Add(row);
    }

    private int _ticks;

    private async void UpdateLive()
    {
        if (++_ticks % 3 == 0) UpdateDownloads();
        if (_cpu is null) return;
        var temperatureCard = _temp!;
        _cpu.Text = Native.Cpu();
        _ram!.Text = Native.Ram();
        _battery!.Text = Native.Battery();
        temperatureCard.Text = await Task.Run(() => Native.Temperature());
    }

    // ---------- Settings ----------
    private void SettingsPage()
    {
        Heading("Windows");
        Row(Btn("Başlangıçta aç: " + (Native.Autostart ? "Açık" : "Kapalı"), () =>
            { Native.Autostart = !Native.Autostart; Refresh(); }),
            Btn("Görev çubuğunu gizle: " + (_settings.HideTaskbar ? "Açık" : "Kapalı"), () =>
            {
                _settings.HideTaskbar = !_settings.HideTaskbar;
                if (_settings.HideTaskbar) ApplyTaskbar(); else RestoreTaskbar();
                _settings.Save(); Refresh();
            }));

        Heading("Görünüm ve açılış");
        Row(Btn("Tema: " + _settings.Theme, () => { NextTheme(); Refresh(); }),
            Btn("Karşılama ekranı: " + OnOff(_settings.ShowWelcome), () =>
            { _settings.ShowWelcome = !_settings.ShowWelcome; _settings.Save(); Refresh(); }),
            Btn("Kurulum sihirbazını aç", () => ShowWizard(0)));

        Heading("Gamepad");
        Row(Btn("A ve B yer değiştirsin: " + OnOff(_settings.SwapAB), () =>
            { _settings.SwapAB = !_settings.SwapAB; _settings.Save(); ApplyGamepad(); Refresh(); }),
            Btn("Çubuk hassasiyeti: " + _settings.Stick, () => { NextStick(); Refresh(); }));

        Heading("Güncelleme");
        Note("Yüklü sürüm: " + Updater.Current);
        Row(Btn("Güncellemeleri denetle", async () => await CheckForUpdateAsync(silent: false)),
            Btn("Açılışta denetle: " + OnOff(_settings.CheckUpdates), () =>
            { _settings.CheckUpdates = !_settings.CheckUpdates; _settings.Save(); Refresh(); }));

        Heading("Kendi görsellerin");
        Row(Btn("Temayı bul (allyos-tema)", () =>
                Toast(FindWallpaper() ? "Tema uygulandı." : "İndirilenler veya Resimler'de allyos-tema adlı görsel yok.")),
            Btn("Karşılama görseli", () => PickImage(f => _settings.WelcomeImage = f)),
            Btn("Arka plan görseli", () => PickImage(f => _settings.BackgroundImage = f)),
            Btn("Görselleri sıfırla", () =>
            {
                _settings.WelcomeImage = _settings.BackgroundImage = null;
                _settings.Save(); ApplyImages();
            }));

        Heading("Destek");
        Row(Link("Log ve ayar klasörü", "explorer.exe", Log.Dir));
    }

    private void PickImage(Action<string> assign)
    {
        if (PickFile(Images) is not { } file) return;
        assign(file);
        _settings.Save();
        ApplyImages();
        Toast("Görsel kaydedildi.");
    }
}
