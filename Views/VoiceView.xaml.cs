using System.Windows.Media;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using GameBooster.Services;

namespace GameBooster.Views;

public partial class VoiceView : UserControl
{
    private static Models.VoiceSettings S => VoiceService.Settings;
    private readonly DispatcherTimer _meter = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private bool _loading = true;
    private bool _voicesLoaded;

    public VoiceView()
    {
        InitializeComponent();

        LoadSliders();
        MonitorBox.IsChecked = S.Monitor;
        RateSlider.Value = S.TtsRate;
        FxList.ItemsSource = TtsEffects.All;
        FxList.ItemContainerGenerator.StatusChanged += (_, _) => Dispatcher.BeginInvoke(ShowFx, System.Windows.Threading.DispatcherPriority.Loaded);
        FxList.Loaded += (_, _) => Dispatcher.BeginInvoke(ShowFx, System.Windows.Threading.DispatcherPriority.Loaded);
        HearBox.IsChecked = S.TtsHear;
        if (VoiceService.DevicesLoaded) LoadDevices();
        else VoiceService.RefreshDevicesAsync(); // hazır değilse arka planda okunur, gelince DevicesChanged
        RefreshHistory();
        _loading = false;
        ShowValues();
        Refresh();

        // Seviye göstergesi sadece ses değiştirici açıkken ve sayfa görünürken güncellenir
        BuildMeter();
        _meter.Tick += (_, _) => SetLevel(VoiceService.Level);
        Loaded += (_, _) => UpdateMeter();
        Unloaded += (_, _) => _meter.Stop();

        VoiceService.StateChanged += () => Dispatcher.BeginInvoke(OnStateChanged);
        VoiceService.DevicesChanged += () => { LoadDevices(); Refresh(); };
        HotkeyService.Changed += () => Dispatcher.BeginInvoke(Refresh);
        TtsService.StateChanged += () => Dispatcher.BeginInvoke(RefreshTts);
    }

    private void OnStateChanged()
    {
        // Profil yüklenince efekt değerleri değişmiş olabilir
        if ((int)CrackleSlider.Value != S.Crackle || (int)BassSlider.Value != S.Bass) LoadSliders();
        Refresh();
        UpdateMeter();
    }

    private void UpdateMeter()
    {
        if (VoiceService.Running && IsLoaded) _meter.Start();
        else
        {
            _meter.Stop();
            SetLevel(0);
        }
    }

    private void LoadSliders()
    {
        bool was = _loading;
        _loading = true;
        CrackleSlider.Value = S.Crackle;
        BassSlider.Value = S.Bass;
        _loading = was;
        ShowValues();
    }

    // ----- Sekmeler -----
    private void Tab_Checked(object sender, RoutedEventArgs e)
    {
        if (ChangerPanel == null) return;
        ChangerPanel.Visibility = TabChanger.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        TtsPanel.Visibility = TabTts.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        HelpPanel.Visibility = TabHelp.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (TabTts.IsChecked == true) LoadVoices();
        Refresh();
    }

    private void ShowHelp_Click(object sender, RoutedEventArgs e) => TabHelp.IsChecked = true;

    private void OpenCable_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("https://vb-audio.com/Cable/") { UseShellExecute = true }); }
        catch { }
    }

    // ----- Ses değiştirici -----
    private void Power_Click(object sender, RoutedEventArgs e) => VoiceService.Toggle();

    private void LoadDevices()
    {
        bool was = _loading;
        _loading = true;
        try
        {
            var inputs = VoiceService.Inputs();
            InputBox.ItemsSource = inputs;
            InputBox.SelectedItem = inputs.FirstOrDefault(d => d.Id == S.InputId)
                                    ?? inputs.FirstOrDefault(d => d.Id == VoiceService.DefaultInputId)
                                    ?? inputs.FirstOrDefault();

            var outputs = VoiceService.Outputs();
            OutputBox.ItemsSource = outputs;
            var outId = VoiceService.OutputIdOrCable;
            OutputBox.SelectedItem = outputs.FirstOrDefault(d => d.Id == outId);
        }
        finally { _loading = was; }
    }

    private void Device_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        S.InputId = (InputBox.SelectedItem as VoiceService.Device)?.Id;
        S.OutputId = (OutputBox.SelectedItem as VoiceService.Device)?.Id;
        SettingsService.Save();
        if (VoiceService.Running)
        {
            try { VoiceService.Start(); } // yeni aygıtlarla yeniden başlat
            catch (Exception ex) { VoiceService.Stop(); ShowError(ex.Message); }
        }
        Refresh();
    }

    private void Effect_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || !IsInitialized) return;
        S.Crackle = (int)Math.Round(CrackleSlider.Value);
        S.Bass = (int)Math.Round(BassSlider.Value);
        ShowValues();
    }

    private void Effect_Release(object sender, MouseButtonEventArgs e) => SettingsService.Save();

    private void Preset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string t }) return;
        var parts = t.Split(',');
        CrackleSlider.Value = int.Parse(parts[0]);
        BassSlider.Value = int.Parse(parts[1]);
        SettingsService.Save();
    }

    private void Monitor_Click(object sender, RoutedEventArgs e)
    {
        try { VoiceService.SetMonitor(MonitorBox.IsChecked == true); }
        catch (Exception ex) { ShowError(ex.Message); }
    }

    // ----- Seviye göstergesi (bölmeli: yeşil → sarı → kırmızı) -----
    private const int Segments = 32;
    private readonly List<System.Windows.Shapes.Rectangle> _segments = new();
    private double _shownLevel;

    private void BuildMeter()
    {
        for (int i = 0; i < Segments; i++)
        {
            var color = i < Segments * 0.65 ? System.Windows.Media.Color.FromRgb(0x3D, 0xDC, 0x84)
                      : i < Segments * 0.85 ? System.Windows.Media.Color.FromRgb(0xFB, 0xBF, 0x24)
                      : System.Windows.Media.Color.FromRgb(0xEF, 0x44, 0x44);
            var r = new System.Windows.Shapes.Rectangle
            {
                RadiusX = 2, RadiusY = 2, Margin = new Thickness(1.5, 0, 1.5, 0),
                Fill = new System.Windows.Media.SolidColorBrush(color), Opacity = 0.14
            };
            _segments.Add(r);
            LevelMeter.Children.Add(r);
        }
    }

    private void SetLevel(double level)
    {
        // Hızlı yüksel, yavaş düş (göz daha rahat izler)
        level = Math.Clamp(level, 0, 1);
        _shownLevel = level > _shownLevel ? level : _shownLevel * 0.82 + level * 0.18;
        int lit = (int)Math.Round(_shownLevel * Segments);
        for (int i = 0; i < _segments.Count; i++) _segments[i].Opacity = i < lit ? 1 : 0.14;
    }

    // ----- Hazır sesler ve döngü uyarısı -----
    private static readonly (string Tag, string Name)[] Presets =
        { ("0,0", "Temiz"), ("70,0", "Telsiz"), ("0,70", "Kalın ses"), ("60,100", "Canavar") };

    /// <summary>Kaydırma çubukları bir hazır sese denk geliyorsa o kartı vurgular.</summary>
    private void ShowPreset()
    {
        var tag = $"{(int)CrackleSlider.Value},{(int)BassSlider.Value}";
        var name = Presets.FirstOrDefault(p => p.Tag == tag).Name;
        EffectNameText.Text = name ?? "Özel";
        foreach (var b in PresetGrid.Children.OfType<Button>())
        {
            if (Equals(b.Tag, tag)) b.SetResourceReference(BorderBrushProperty, "AccentBrush");
            else b.SetResourceReference(BorderBrushProperty, "CardBorderBrush");
        }
    }

    private static bool IsCable(VoiceService.Device? d) =>
        d != null && d.Name.Contains("CABLE", StringComparison.OrdinalIgnoreCase);

    /// <summary>Mikrofon olarak CABLE seçiliyse gerçek bir mikrofona geçer (önce Windows'un varsayılanı).</summary>
    private void FixLoop_Click(object sender, RoutedEventArgs e)
    {
        if (InputBox.ItemsSource is not IEnumerable<VoiceService.Device> inputs) return;
        var list = inputs.ToList();
        var real = list.FirstOrDefault(d => d.Id == VoiceService.DefaultInputId && !IsCable(d))
                   ?? list.FirstOrDefault(d => !IsCable(d));
        if (real == null)
        {
            ShowError("CABLE dışında mikrofon bulunamadı. Mikrofonunun takılı olduğundan emin ol.");
            return;
        }
        InputBox.SelectedItem = real; // Device_Changed kaydeder ve gerekirse yeniden başlatır
    }

    private void ShowValues()
    {
        CrackleText.Text = $"%{CrackleSlider.Value:0}";
        BassText.Text = $"%{BassSlider.Value:0}";
        var r = (int)RateSlider.Value;
        RateText.Text = r == 0 ? "Normal" : r > 0 ? $"+{r}" : r.ToString();
        ShowPreset();
    }

    private void ShowError(string? msg)
    {
        ErrorText.Text = msg ?? "";
        ErrorText.Visibility = string.IsNullOrEmpty(msg) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Refresh()
    {
        bool on = VoiceService.Running;
        var key = HotkeyService.KeysOf("voice");
        Power.Set(on, on ? "Ses değiştirici açık" : "Ses değiştirici kapalı",
            on ? "Mikrofonun efektle gidiyor" + (key.Length > 0 ? $"  ·  {key}" : "")
               : "Açmak için tıkla" + (key.Length > 0 ? $" ya da {key}" : ""),
            "");

        if (!VoiceService.DevicesLoaded)
        {
            RouteText.Text = "Ses aygıtları okunuyor…";
            return;
        }
        bool cable = VoiceService.FindCable() != null; // hafızadaki listeden, Windows'a sorulmaz
        CableWarning.Visibility = !cable && TabHelp.IsChecked != true ? Visibility.Visible : Visibility.Collapsed;
        CableStatus.Text = cable ? "✓ VB-Cable kurulu" : "VB-Cable henüz kurulu değil";
        CableStatus.SetResourceReference(TextBlock.ForegroundProperty, cable ? "SuccessBrush" : "WarningBrush");

        var outDev = OutputBox.SelectedItem as VoiceService.Device;
        RouteText.Text = outDev == null
            ? "Bir çıkış seç."
            : outDev.Name.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase)
                ? "Oyunda ve Discord'da mikrofon: \"CABLE Output\""
                : "Çıkış CABLE Input değil: oyun sesini duymaz";
        LoopWarning.Visibility = IsCable(InputBox.SelectedItem as VoiceService.Device) ? Visibility.Visible : Visibility.Collapsed;
        ShowError(VoiceService.LastError);
        RefreshTts();
    }

    // ----- Seslendir -----

    /// <summary>Sesler sadece Seslendir sekmesi ilk açılınca, arka planda yüklenir.</summary>
    private async void LoadVoices()
    {
        if (_voicesLoaded) return;
        _voicesLoaded = true;
        TtsStatus.Text = "Sesler yükleniyor…";
        var (voices, def) = await TtsService.VoicesAsync();
        bool was = _loading;
        _loading = true;
        VoiceBox.ItemsSource = voices;
        VoiceBox.SelectedItem = voices.Contains(S.TtsVoice ?? "") ? S.TtsVoice : def;
        _loading = was;
        TtsStatus.Text = voices.Count == 0 ? "Konuşma sesi bulunamadı. Yardım sekmesine bak." : "";
        RefreshTts();
    }

    private void TtsVoice_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        S.TtsVoice = VoiceBox.SelectedItem as string;
        SettingsService.Save();
    }

    private void Rate_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || !IsInitialized) return;
        S.TtsRate = (int)RateSlider.Value;
        ShowValues();
    }

    private void Hear_Click(object sender, RoutedEventArgs e)
    {
        S.TtsHear = HearBox.IsChecked == true;
        SettingsService.Save();
    }

    private void TtsBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            Speak(TtsBox.Text);
        }
    }

    private void Speak_Click(object sender, RoutedEventArgs e) => Speak(TtsBox.Text);

    private void History_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is string text) Speak(text);
    }

    private void StopTts_Click(object sender, RoutedEventArgs e) => TtsService.Stop();

    /// <summary>Komik ses seçilince kaydedilir; kutu boşsa kısa bir örnek kulaklıktan çalınır.</summary>
    private async void Fx_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string id }) return;
        S.TtsFx = id;
        SettingsService.Save();
        ShowFx();
        if (!string.IsNullOrWhiteSpace(TtsBox.Text)) return;
        try
        {
            var name = TtsEffects.All.FirstOrDefault(f => f.Id == id)?.Name ?? "";
            await TtsService.PreviewAsync($"Merhaba, ben {name.ToLowerInvariant()} sesiyim.", VoiceBox.SelectedItem as string, S.TtsRate, id);
        }
        catch (Exception ex) { TtsStatus.Text = "Örnek çalınamadı: " + ex.Message; }
    }

    private void ShowFx()
    {
        for (int i = 0; i < FxList.Items.Count; i++)
        {
            if (FxList.ItemContainerGenerator.ContainerFromIndex(i) is not ContentPresenter cp) continue;
            if (VisualTreeHelper.GetChildrenCount(cp) == 0 || VisualTreeHelper.GetChild(cp, 0) is not Button b) continue;
            b.SetResourceReference(BorderBrushProperty, Equals(b.Tag, S.TtsFx) ? "AccentBrush" : "CardBorderBrush");
        }
    }

    private async void Speak(string text)
    {
        text = text.Trim();
        if (text.Length == 0) return;
        TtsStatus.Text = "Hazırlanıyor…";
        try
        {
            await TtsService.SpeakAsync(text, VoiceBox.SelectedItem as string, S.TtsRate, S.TtsHear, S.TtsFx);
            S.TtsHistory.RemoveAll(h => h == text);
            S.TtsHistory.Insert(0, text);
            if (S.TtsHistory.Count > 10) S.TtsHistory.RemoveRange(10, S.TtsHistory.Count - 10);
            SettingsService.Save();
            TtsBox.Text = "";
            RefreshHistory();
        }
        catch (Exception ex)
        {
            TtsStatus.Text = "Seslendirilemedi: " + ex.Message;
            return;
        }
        RefreshTts();
    }

    private void RefreshTts()
    {
        if (TtsService.Speaking) TtsStatus.Text = "Konuşuyor…";
        else if (TtsStatus.Text is "Konuşuyor…" or "Hazırlanıyor…") TtsStatus.Text = "";
        if (TtsStatus.Text.Length == 0 && VoiceService.DevicesLoaded && VoiceService.FindCable() == null)
            TtsStatus.Text = "VB-Cable kurulu değil: ses sadece senin kulaklığından çıkar.";
    }

    private void RefreshHistory()
    {
        HistoryList.ItemsSource = S.TtsHistory.ToList();
        HistoryEmpty.Visibility = S.TtsHistory.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
