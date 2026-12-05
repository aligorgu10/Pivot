using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GameBooster.Models;
using GameBooster.Services;

namespace GameBooster.Views;

public partial class ResolutionView : UserControl
{
    private readonly ResolutionSettings _settings = SettingsService.Current.Resolution;
    private readonly ObservableCollection<ProfileItem> _profiles = new();
    private MonitorInfo? _monitor;
    private ResolutionService? _service;
    private readonly List<DisplayMode> _modes = new();
    /// <summary>NVIDIA özel çözünürlük bu monitörde kullanılamıyorsa sebebi (null = kullanılabilir).</summary>
    private string? _customProblem;
    private bool _busy, _loadingMonitors;

    public ResolutionView()
    {
        InitializeComponent();
        ProfileList.ItemsSource = _profiles;
        LoadMonitor();
        CreateDefaultProfiles();
        RefreshProfiles();
        ShowHzPlaceholder();
        // Sekmeye her dönüşte güncelle (monitör takılmış/çıkarılmış ya da çözünürlük değişmiş olabilir)
        Loaded += (_, _) => { FillMonitors(); RefreshCurrent(); };
    }

    /// <summary>Hedef monitörü, desteklediği modları ve NVIDIA özel çözünürlük durumunu Windows'tan okur.</summary>
    private void LoadMonitor()
    {
        _monitor = DisplayService.GetTargetMonitor();
        _modes.Clear();
        _service = null;
        _customProblem = "Monitör bulunamadı";
        if (_monitor != null)
        {
            _modes.AddRange(DisplayService.GetModes(_monitor.DeviceName));
            _service = new ResolutionService(_settings, _monitor.DeviceName, _modes);
            var (nw, nh) = _service.NativeSize;
            int hz = _modes.Where(m => m.Width == nw && m.Height == nh).Select(m => m.Hz).DefaultIfEmpty(60).Max();
            _customProblem = HardwareInfo.CustomResolutionProblem(_monitor, nw, nh, hz);
        }
        CustomNote.Text = _customProblem == null ? ""
            : $"Monitörün listesinde olmayan çözünürlükler kullanılamıyor: {_customProblem}.";
        CustomNote.Visibility = _customProblem == null || _monitor == null ? Visibility.Collapsed : Visibility.Visible;
        FillMonitors();
    }

    /// <summary>Birden fazla monitör varsa seçim kutusu görünür.</summary>
    private void FillMonitors()
    {
        var all = DisplayService.GetMonitors();
        _loadingMonitors = true;
        MonitorCombo.ItemsSource = all;
        MonitorCombo.SelectedItem = all.FirstOrDefault(m => m.DeviceName == _monitor?.DeviceName);
        _loadingMonitors = false;
        MonitorPicker.Visibility = all.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Monitor_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingMonitors || MonitorCombo.SelectedItem is not MonitorInfo m || m.DeviceName == _monitor?.DeviceName) return;
        _settings.MonitorDevice = m.DeviceName;
        SettingsService.Save();
        LoadMonitor();
        RefreshProfiles();
        Input_Changed(this, null!);
        ShowStatus($"Çözünürlük artık {m.Label} için uygulanacak.");
    }

    /// <summary>İlk açılışta iki hazır profil: şu anki çözünürlük ("Varsayılan") ve aynı yükseklikte 4:3.</summary>
    private void CreateDefaultProfiles()
    {
        if (_settings.DefaultsCreated || _monitor == null || _service == null) return;
        var now = DisplayService.GetCurrentMode(_monitor.DeviceName);
        if (now == null) return;

        // "Varsayılan" = monitörün kendi (doğal) çözünürlüğü, en yüksek Hz'i. Okunamazsa şu anki mod.
        var (nw, nh) = _service.NativeSize;
        var current = _modes.Where(m => m.Width == nw && m.Height == nh).OrderByDescending(m => m.Hz).FirstOrDefault() ?? now;
        _settings.Profiles.Add(new ResolutionProfile
            { Name = "Varsayılan", Width = current.Width, Height = current.Height, Hz = current.Hz });

        // 4:3 → genişlik = yükseklik × 4 / 3 (1080 için 1440). Mümkünse aynı Hz, değilse en yüksek Hz.
        int width43 = current.Height * 4 / 3;
        var mode43 = _modes.Where(m => m.Width == width43 && m.Height == current.Height)
                           .OrderByDescending(m => m.Hz == current.Hz).ThenByDescending(m => m.Hz)
                           .FirstOrDefault();
        if (mode43 != null)
            _settings.Profiles.Add(new ResolutionProfile
                { Name = "4:3 Stretched", Width = mode43.Width, Height = mode43.Height, Hz = mode43.Hz, Stretch = true });

        _settings.DefaultsCreated = true;
        SettingsService.Save();
    }

    private void RefreshProfiles()
    {
        _profiles.Clear();
        foreach (var p in _settings.Profiles)
            _profiles.Add(new ProfileItem(p, _service?.NeedsScaling(new DisplayMode(p.Width, p.Height, p.Hz)) ?? false));
        EmptyText.Visibility = _profiles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RefreshPresets();
        RefreshCurrent();
    }

    private void RefreshCurrent()
    {
        if (_monitor == null)
        {
            CurrentText.Text = "—";
            MonitorText.Text = "Monitör bulunamadı";
            return;
        }
        var current = DisplayService.GetCurrentMode(_monitor.DeviceName);
        CurrentText.Text = current?.ToString() ?? "—";

        var scaling = DisplayConfig.Query(_monitor.DeviceName)?.Scaling;
        MonitorText.Text = $"{(_monitor.IsPrimary ? "Ana monitör" : $"Ekran {_monitor.Number}")} · {_monitor.Description} · Ölçekleme: {DisplayConfig.ScalingName(scaling)}";
        foreach (var item in _profiles) item.IsActive = item.Mode == current;
    }

    private void ShowStatus(string text)
    {
        StatusText.Text = text;
        StatusText.Visibility = Visibility.Visible;
    }

    // ---------- Profil uygula ----------

    private void Profile_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _monitor == null || _service == null || sender is not Button { DataContext: ProfileItem item }) return;

        _busy = true;
        try
        {
            // Dene → 15 sn onay → kalıcı yap ya da geri al (Views\ResolutionFlow.cs)
            ShowStatus(ResolutionFlow.Apply(item.Profile, Window.GetWindow(this)));
        }
        finally
        {
            _busy = false;
            // NVIDIA ile yeni çözünürlük oluşturulmuş olabilir: listeyi tazele
            if (_monitor != null)
            {
                _modes.Clear();
                _modes.AddRange(DisplayService.GetModes(_monitor.DeviceName));
            }
            RefreshPresets();
            RefreshCurrent();
        }
    }

    /// <summary>Gerdir anahtarı değişti: kaydet, profil şu an kullanılıyorsa hemen uygula.</summary>
    private void Stretch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { DataContext: ProfileItem item }) return;
        SettingsService.Save();
        if (item.IsActive && _service != null)
        {
            ShowStatus(_service.ApplyScaling(item.Mode, item.Stretch));
            RefreshCurrent();
        }
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: ProfileItem item }) return;
        _settings.Profiles.Remove(item.Profile);
        SettingsService.Save();
        ShowStatus($"\"{item.Name}\" silindi.");
        RefreshProfiles();
    }

    // ---------- Hızlı ekle (hazır çözünürlükler) ----------

    /// <summary>Oyuncuların sık kullandığı çözünürlükler (monitörden büyük olanlar gösterilmez).</summary>
    private static readonly (int W, int H, string Label)[] Presets =
    {
        (1280, 1080, "Stretched"),
        (1440, 1080, "4:3 Stretched"),
        (1350, 1080, "5:4 Stretched"),
        (1280, 960,  "4:3"),
        (1280, 1024, "5:4"),
        (1024, 768,  "4:3 · eski usul"),
        (1728, 1080, "16:10"),
        (1680, 1050, "16:10"),
        (1600, 900,  "16:9 · daha çok FPS"),
        (1280, 720,  "16:9 · en çok FPS"),
    };

    private void RefreshPresets()
    {
        if (_service == null) { PresetList.ItemsSource = null; return; }
        var (nw, nh) = _service.NativeSize;
        PresetList.ItemsSource = Presets
            .Where(p => p.W <= nw && p.H <= nh)
            .Select(p => new PresetItem(p.W, p.H, p.Label, InList(p.W, p.H),
                _settings.Profiles.Any(x => x.Width == p.W && x.Height == p.H), _customProblem))
            .ToList();
    }

    private void Preset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: PresetItem p }) return;
        var hz = BestHz(p.Width, p.Height);
        if (hz == null) return;
        AddProfile(p.Label == "Stretched" ? $"{p.Width}×{p.Height} Stretched" : $"{p.Width}×{p.Height} {p.Label.Split(" · ")[0]}",
                   p.Width, p.Height, hz.Value, stretch: true);
    }

    // ---------- Kendi çözünürlüğün ----------

    private bool InList(int w, int h) => _modes.Any(m => m.Width == w && m.Height == h);

    /// <summary>
    /// Bu boyut için kullanılabilecek Hz değerleri. Listede varsa monitörün listesi; yoksa (NVIDIA ile oluşturulacak)
    /// monitörün doğal çözünürlüğündeki Hz'ler, çünkü monitöre o sinyal gönderilir.
    /// </summary>
    private List<int> HzOptions(int w, int h)
    {
        var list = _modes.Where(m => m.Width == w && m.Height == h).Select(m => m.Hz);
        if (!list.Any() && _service != null)
        {
            var (nw, nh) = _service.NativeSize;
            list = _modes.Where(m => m.Width == nw && m.Height == nh && m.Hz >= 60).Select(m => m.Hz);
        }
        return list.Distinct().OrderByDescending(x => x).ToList();
    }

    /// <summary>Şu anki Hz varsa o, yoksa en yüksek Hz.</summary>
    private int? BestHz(int w, int h)
    {
        var options = HzOptions(w, h);
        if (options.Count == 0) return null;
        var currentHz = _monitor == null ? 0 : DisplayService.GetCurrentMode(_monitor.DeviceName)?.Hz ?? 0;
        return options.Contains(currentHz) ? currentHz : options[0];
    }

    private void Number_PreviewTextInput(object sender, TextCompositionEventArgs e) =>
        e.Handled = !e.Text.All(char.IsDigit); // sadece rakam yazılabilsin

    private void Input_Changed(object sender, TextChangedEventArgs e)
    {
        // Hz listesini yeni boyuta göre doldur, uygun olanı seç
        HzCombo.Items.Clear();
        if (int.TryParse(WidthBox.Text, out var w) && int.TryParse(HeightBox.Text, out var h))
        {
            foreach (var hz in HzOptions(w, h)) HzCombo.Items.Add(new ComboBoxItem { Content = $"{hz} Hz", Tag = hz });
            var best = BestHz(w, h);
            HzCombo.SelectedItem = HzCombo.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (int)i.Tag == best);
        }
        ShowHzPlaceholder();
        HintText.Text = CheckInput(out _);
    }

    /// <summary>Boyut yazılmamışken Hz kutusunda soluk "Hz" yazsın.</summary>
    private void ShowHzPlaceholder()
    {
        if (HzCombo.Items.Count > 0) { HzCombo.IsEnabled = true; return; }
        var placeholder = new ComboBoxItem { Content = "Hz", Tag = "none" };
        placeholder.SetResourceReference(ForegroundProperty, "TextMutedBrush");
        HzCombo.Items.Add(placeholder);
        HzCombo.SelectedIndex = 0;
        HzCombo.IsEnabled = false;
    }

    private void HzCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) => HintText.Text = CheckInput(out _);

    /// <summary>Hızlı oran: yazılan yüksekliğe göre genişliği hesaplar (yükseklik boşsa monitörün yüksekliği).</summary>
    private void Ratio_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag } || _service == null) return;
        var parts = tag.Split(':');
        int rw = int.Parse(parts[0]), rh = int.Parse(parts[1]);
        if (!int.TryParse(HeightBox.Text, out var h) || h <= 0) h = _service.NativeSize.Height;
        int w = (int)Math.Round(h * rw / (double)rh / 2) * 2; // çift sayı olsun
        HeightBox.Text = h.ToString();
        WidthBox.Text = w.ToString();
    }

    /// <summary>Girilen değerleri kontrol eder; kullanıcıya gösterilecek açıklamayı döndürür.</summary>
    private string CheckInput(out DisplayMode? valid)
    {
        valid = null;
        if (!int.TryParse(WidthBox.Text, out var w) || !int.TryParse(HeightBox.Text, out var h))
            return "Örnek: 1280 × 1080";
        if (w < 640 || h < 480)
            return "✗  En az 640 × 480 olmalı.";
        if (_service != null && (w > _service.NativeSize.Width || h > _service.NativeSize.Height))
            return $"✗  Monitörünün kendi çözünürlüğünden ({_service.NativeSize.Width} × {_service.NativeSize.Height}) büyük olamaz.";
        if (HzCombo.SelectedItem is not ComboBoxItem { Tag: int hz })
            return "✗  Bu boyut için uygun Hz bulunamadı.";

        valid = new DisplayMode(w, h, hz);
        if (InList(w, h))
            return $"✓  Monitörün {valid} modunu destekliyor.";
        if (_customProblem != null)
        {
            valid = null;
            return $"✗  {w} × {h} monitörünün listesinde yok. {_customProblem}.";
        }
        return $"✦  {w} × {h} monitörünün listesinde yok. İlk kullandığında NVIDIA ile oluşturulur (15 sn onaylı, oyuna dokunmaz).";
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var hint = CheckInput(out var mode);
        if (mode == null)
        {
            HintText.Text = hint.StartsWith("✗") ? hint : "✗  Önce genişlik ve yükseklik yaz.";
            return;
        }

        var name = NameBox.Text.Trim();
        if (name.Length == 0) name = $"{mode.Width}×{mode.Height}";
        if (AddProfile(name, mode.Width, mode.Height, mode.Hz, AddStretchBox.IsChecked == true))
        {
            NameBox.Clear();
            WidthBox.Clear();
            HeightBox.Clear();
        }
    }

    /// <summary>Yeni profil ekler. Aynısı varsa eklemez.</summary>
    private bool AddProfile(string name, int w, int h, int hz, bool stretch)
    {
        var same = _settings.Profiles.FirstOrDefault(p => p.Width == w && p.Height == h && p.Hz == hz);
        if (same != null)
        {
            HintText.Text = $"Bu çözünürlük zaten var: \"{same.Name}\".";
            return false;
        }

        _settings.Profiles.Add(new ResolutionProfile { Name = name, Width = w, Height = h, Hz = hz, Stretch = stretch });
        SettingsService.Save();
        RefreshProfiles();
        HintText.Text = $"✓  \"{name}\" ({w} × {h} · {hz} Hz) eklendi. Uygulamak için yukarıdaki kartına tıkla.";
        ShowStatus($"✓  \"{name}\" profillerine eklendi. Kullanmak için kartına tıkla.");
        return true;
    }
}
