using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GameBooster.Services;

namespace GameBooster.Views;

public partial class SettingsView : UserControl
{
    private static Models.GeneralSettings General => SettingsService.Current.General;
    private Button? _capturing;

    public SettingsView()
    {
        InitializeComponent();
        AutostartBox.IsChecked = AutostartService.IsEnabled;
        General.Autostart = AutostartBox.IsChecked == true;
        StartHiddenBox.IsChecked = General.StartHidden;
        TrayBox.IsChecked = General.CloseToTray;
        TopmostBox.IsChecked = General.Topmost;
        SoundsBox.IsChecked = General.UiSounds;
        VolumeSlider.Value = General.UiSoundVolume;
        VolumeText.Text = $"%{General.UiSoundVolume}";
        _ready = true;
        var v = typeof(App).Assembly.GetName().Version;
        VersionText.Text = $"{App.Title} {v?.Major}.{v?.Minor}.{v?.Build}";

        RefreshHotkeys();
        HotkeyService.Changed += () => Dispatcher.BeginInvoke(RefreshHotkeys);

        AutoCheckBox.IsChecked = General.CheckUpdates;
        RefreshUpdate();
        UpdateService.Changed += () => Dispatcher.BeginInvoke(RefreshUpdate);
    }

    // ----- Güncelleme -----

    private bool _downloading;

    private void RefreshUpdate()
    {
        if (_downloading) return;
        var r = UpdateService.Available;
        if (r != null)
        {
            UpdateTitle.Text = $"Yeni sürüm hazır: Pivot {r.Tag}";
            UpdateText.Text = $"Şu an kullandığın: {UpdateService.CurrentText}. Güncelle'ye basınca kurulum açılır, Pivot kendini kapatır; kurulumda \"Güncelle\" de.";
            UpdateGlyph.Text = "";
            UpdateIcon.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            UpdateGlyph.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextBrush");
            InstallButton.Visibility = Visibility.Visible;
            NotesText.Text = string.IsNullOrWhiteSpace(r.Notes) ? "" : "Yenilikler:\n" + r.Notes;
            NotesBox.Visibility = NotesText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        else
        {
            UpdateTitle.Text = $"Pivot {UpdateService.CurrentText}";
            UpdateText.Text = UpdateService.LastCheck is { } t ? $"En yeni sürümü kullanıyorsun. (Son kontrol {t:HH:mm})" : "Yeni sürüm olup olmadığını öğrenmek için denetle.";
            UpdateGlyph.Text = "";
            UpdateIcon.SetResourceReference(Border.BackgroundProperty, "SelectedBrush");
            UpdateGlyph.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
            InstallButton.Visibility = Visibility.Collapsed;
            NotesBox.Visibility = Visibility.Collapsed;
        }
    }

    private async void CheckUpdate_Click(object sender, RoutedEventArgs e)
    {
        CheckButton.IsEnabled = false;
        UpdateText.Text = "Denetleniyor…";
        try
        {
            var r = await UpdateService.CheckAsync();
            if (r == null) ToastService.Show("Pivot güncel", $"Kullandığın sürüm ({UpdateService.CurrentText}) en yenisi.", ToastService.Kind.Success);
        }
        catch
        {
            UpdateText.Text = "Denetlenemedi. İnternet bağlantını kontrol et.";
        }
        finally
        {
            CheckButton.IsEnabled = true;
        }
    }

    private async void InstallUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (UpdateService.Available is not { } r) return;
        _downloading = true;
        InstallButton.IsEnabled = CheckButton.IsEnabled = false;
        DownloadBar.Visibility = Visibility.Visible;
        DownloadBar.Value = 0;
        UpdateText.Text = "İndiriliyor…";
        try
        {
            await UpdateService.DownloadAndRunAsync(r, new Progress<double>(p =>
            {
                DownloadBar.Value = p * 100;
                UpdateText.Text = $"İndiriliyor… %{p * 100:0}";
            }));
        }
        catch (Exception ex)
        {
            _downloading = false;
            InstallButton.IsEnabled = CheckButton.IsEnabled = true;
            DownloadBar.Visibility = Visibility.Collapsed;
            UpdateText.Text = "İndirilemedi: " + ex.Message;
        }
    }

    private void AutoCheck_Click(object sender, RoutedEventArgs e)
    {
        General.CheckUpdates = AutoCheckBox.IsChecked == true;
        SettingsService.Save();
    }

    private void Autostart_Click(object sender, RoutedEventArgs e)
    {
        bool on = AutostartBox.IsChecked == true;
        try
        {
            AutostartService.Set(on);
            General.Autostart = on;
            SettingsService.Save();
        }
        catch (Exception ex)
        {
            AutostartBox.IsChecked = !on;
            MessageBox.Show("Ayarlanamadı: " + ex.Message, App.Title);
        }
    }

    private void StartHidden_Click(object sender, RoutedEventArgs e)
    {
        General.StartHidden = StartHiddenBox.IsChecked == true;
        SettingsService.Save();
    }

    private void Tray_Click(object sender, RoutedEventArgs e)
    {
        General.CloseToTray = TrayBox.IsChecked == true;
        SettingsService.Save();
    }

    private void Topmost_Click(object sender, RoutedEventArgs e)
    {
        General.Topmost = TopmostBox.IsChecked == true;
        SettingsService.Save();
        if (Window.GetWindow(this) is { } w) w.Topmost = General.Topmost;
    }

    // ----- Uygulama sesleri -----
    private bool _ready;

    private void Sounds_Click(object sender, RoutedEventArgs e)
    {
        General.UiSounds = SoundsBox.IsChecked == true;
        SettingsService.Save();
        // Kapatırken de "kapama" sesi duyulsun (ayar kapandığı için zorla çal)
        if (!General.UiSounds) SoundService.Play(SoundService.Sfx.Off, force: true);
    }

    private void Volume_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready) return;
        General.UiSoundVolume = (int)Math.Round(VolumeSlider.Value);
        VolumeText.Text = $"%{General.UiSoundVolume}";
    }

    private void Volume_Release(object sender, MouseButtonEventArgs e)
    {
        SettingsService.Save();
        SoundService.Play(SoundService.Sfx.Click, force: true); // yeni seviyeyi duy
    }

    private void TestSound_Click(object sender, RoutedEventArgs e)
    {
        var sfx = (sender as Button)?.Tag switch
        {
            "on" => SoundService.Sfx.On,
            "off" => SoundService.Sfx.Off,
            _ => SoundService.Sfx.Click,
        };
        SoundService.Play(sfx, force: true); // bu düğmeler (Uid="nosound") kendi "tık" sesini çalmaz
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{SettingsService.Folder}\"") { UseShellExecute = true }); }
        catch { }
    }

    // ----- Kısayollar -----

    private sealed record HotkeyRow(string Id, string Title, string Keys, string Note);

    private void RefreshHotkeys()
    {
        if (_capturing != null) return;
        HotkeyList.ItemsSource = HotkeyService.List().Select(h => new HotkeyRow(h.Id, h.Title,
            h.Keys.Length > 0 ? h.Keys : "Yok",
            HotkeyService.Suspended ? "Valorant açık · beklemede"
            : !h.Active && h.Keys.Length > 0 ? "Başka bir program bu tuşu kullanıyor" : "")).ToList();
    }

    private void Hotkey_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b) return;
        _capturing = b;
        b.Content = "Bir tuşa bas…";
        b.Focus();
    }

    private void Hotkey_KeyDown(object sender, KeyEventArgs e)
    {
        if (_capturing == null || sender != _capturing || _capturing.Tag is not string id) return;
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape)
        {
            EndCapture();
            return;
        }
        var text = HotkeyService.TextOf(key, Keyboard.Modifiers);
        if (text == null) return; // sadece Ctrl/Alt/Shift: devamını bekle
        _capturing = null;
        var error = HotkeyService.Change(id, text);
        if (error != null) MessageBox.Show(error, App.Title);
        RefreshHotkeys();
    }

    private void Hotkey_LostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender == _capturing) EndCapture();
    }

    private void EndCapture()
    {
        _capturing = null;
        RefreshHotkeys();
    }
}
