using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AllyOS.Services;

namespace AllyOS;

public partial class MainWindow
{
    private int _wizardStep = -1;
    private TextBlock? _padTest;
    private const int WizardSteps = 7;

    private static string OnOff(bool value) => value ? "Açık" : "Kapalı";

    private static readonly Dictionary<string, string[]> Themes = new()
    {
        // Bg, Panel, Raised
        ["Galeri"] = new[] { "#050506", "#B8121214", "#1A1A1D" },
        ["Siyah"] = new[] { "#0B0B0C", "#17181A", "#25272A" },
        ["Antrasit"] = new[] { "#17191C", "#24272B", "#33373D" },
        ["Grafit"] = new[] { "#26272A", "#36383C", "#484B50" },
    };

    private void ApplyTheme()
    {
        var colors = Themes.GetValueOrDefault(_settings.Theme) ?? Themes["Galeri"];
        var keys = new[] { "Bg", "Panel", "Raised" };
        for (var i = 0; i < keys.Length; i++)
            Application.Current.Resources[keys[i]] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colors[i]));
    }

    private static string Next(IEnumerable<string> options, string current)
    {
        var list = options.ToList();
        return list[(list.IndexOf(current) + 1) % list.Count];
    }

    private void NextTheme()
    {
        _settings.Theme = Next(Themes.Keys, _settings.Theme);
        _settings.Save();
        ApplyTheme();
    }

    private void NextStick()
    {
        _settings.Stick = Next(new[] { "Hassas", "Normal", "Az hassas" }, _settings.Stick);
        _settings.Save();
        ApplyGamepad();
    }

    private void ApplyGamepad()
    {
        if (_gamepad is null) return;
        _gamepad.SwapAB = _settings.SwapAB;
        _gamepad.DeadZone = _settings.Stick switch { "Hassas" => 9000, "Az hassas" => 24000, _ => 16000 };
    }

    private void ShowWizard(int step)
    {
        _wizardStep = step;
        _padTest = null;
        Dialog.Children.Clear();

        void Text(string text, double size = 17) => Dialog.Children.Add(new TextBlock
        { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6, 0, 6, 12) });
        void Choice(string label, Action run) => Dialog.Children.Add(Btn(label, () => { run(); }));
        // Redraw the step so the button label shows the new value.
        void Toggle(string label, Action run) => Choice(label, () => { run(); _settings.Save(); ShowWizard(step); });

        Text($"Adım {step + 1} / {WizardSteps}", 14);
        switch (step)
        {
            case 0:
                Text("ALLY OS'a hoş geldin", 30);
                Text("Bir tema seç. Her ayarı sonradan Ayarlar sekmesinden değiştirebilirsin.");
                Toggle("Tema: " + _settings.Theme, NextTheme);
                break;
            case 1:
                Text("Duvar kâğıdın", 30);
                Text("KAWS görsellerini buradan ekle. Yalnızca ALLY OS içinde görünür; Windows duvar kâğıdın değişmez. Dosya seçmek için ekrana dokun.");
                Choice("Arka plan görseli seç", () => PickImage(f => _settings.BackgroundImage = f));
                Choice("Karşılama görseli seç", () => PickImage(f => _settings.WelcomeImage = f));
                break;
            case 2:
                Text("Açılış ayarları", 30);
                Toggle("Karşılama ekranı: " + OnOff(_settings.ShowWelcome), () => _settings.ShowWelcome = !_settings.ShowWelcome);
                Toggle("Windows ile birlikte başlat: " + OnOff(Native.Autostart), () => { if (!_testing) Native.Autostart = !Native.Autostart; });
                Toggle("Açılışta güncelleme denetle: " + OnOff(_settings.CheckUpdates), () => _settings.CheckUpdates = !_settings.CheckUpdates);
                break;
            case 3:
                Text("Gamepad", 30);
                Text("Tuşlara basarak dene. Hiçbir tuş görünmüyorsa Armoury Crate SE'de kontrol modunu Gamepad yap.");
                _padTest = new TextBlock { Text = "Algılanan tuş: —", FontSize = 22, Margin = new Thickness(6, 0, 6, 12) };
                Dialog.Children.Add(_padTest);
                Toggle("A ve B yer değiştirsin: " + OnOff(_settings.SwapAB), () => { _settings.SwapAB = !_settings.SwapAB; ApplyGamepad(); });
                Toggle("Çubuk hassasiyeti: " + _settings.Stick, NextStick);
                break;
            case 4:
                Text("Görev çubuğu", 30);
                Text("ALLY OS açıkken Windows görev çubuğu otomatik gizlensin mi? Çıkınca eski haline döner.");
                Toggle("Görev çubuğunu gizle: " + OnOff(_settings.HideTaskbar), () =>
                {
                    _settings.HideTaskbar = !_settings.HideTaskbar;
                    if (_testing) return;
                    if (_settings.HideTaskbar) ApplyTaskbar(); else RestoreTaskbar();
                });
                break;
            case 5:
                Text("Oyun kütüphanesi", 30);
                Text(_scanning ? "Oyunlar hâlâ taranıyor…" : $"{_games.Count} oyun bulundu.");
                Toggle("Yeniden tara", async () => { await RescanAsync(); if (_wizardStep == 5) ShowWizard(5); });
                break;
            default:
                Text("Hazırsın", 30);
                Text("Windows masaüstüne dönmek için: Sistem sekmesi > Windows masaüstü. Kapatmak için: Sistem > ALLY OS'tan çık.");
                break;
        }

        var last = step == WizardSteps - 1;
        Choice(last ? "Konsolu başlat" : "İleri", () => { if (last) FinishWizard(); else ShowWizard(step + 1); });
        if (step > 0) Choice("Geri", () => ShowWizard(step - 1));

        Shell.IsEnabled = false;
        Overlay.Visibility = Visibility.Visible;
        FocusFirst(Dialog);
    }

    private void FinishWizard()
    {
        _wizardStep = -1;
        _padTest = null;
        _settings.SetupDone = true;
        if (!_testing) _settings.Save();
        Overlay.Visibility = Visibility.Collapsed;
        Shell.IsEnabled = true;
        Show("Ana Ekran");
        FocusFirst(Page);
    }

    // ---------- Updates ----------
    private async Task CheckForUpdateAsync(bool silent)
    {
        var update = await Updater.CheckAsync();
        if (update.Release is not { } release)
        {
            if (!silent) Toast(update.Message);
            return;
        }
        // Never cover the first-run wizard or another dialog.
        if (Overlay.Visibility == Visibility.Visible) { Toast($"Yeni sürüm var: {release.Version}. Ayarlar'dan güncelleyebilirsin."); return; }

        Ask($"Yeni sürüm: {release.Version}",
            $"Yüklü sürüm {Updater.Current}. İndirilip kurulsun mu? ALLY OS kapanıp yeniden açılacak.",
            ("Güncelle", async () =>
            {
                Toast("Güncelleme indiriliyor…");
                if (await Updater.InstallAsync(release)) Close();
                else Toast("Güncelleme başarısız. Ayrıntı log dosyasında.");
            }));
    }
}
