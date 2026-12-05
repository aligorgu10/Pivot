using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using GameBooster.Helpers;
using GameBooster.Models;
using GameBooster.Services;

namespace GameBooster.Views;

public partial class ColorView : UserControl
{
    private static ColorSettings Settings => SettingsService.Current.Color;

    private readonly List<ColorItem> _items = new();
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private bool _loading; // kaydırma çubuklarını kod ile değiştirirken ayarı tekrar uygulama

    // Önizleme: kaydırırken her değişiklikte değil, kısa aralıklarla yeniden çiz
    private readonly DispatcherTimer _previewTimer = new() { Interval = TimeSpan.FromMilliseconds(40) };
    private double _split = 0.5; // önce/sonra ayırıcısının yeri (0-1)
    private bool _dragging;

    public ColorView()
    {
        InitializeComponent();
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SettingsService.Save(); };
        _previewTimer.Tick += (_, _) => { _previewTimer.Stop(); RefreshPreview(); };

        ColorService.EnsureDefaults();
        LoadSliders(Settings.Applied ?? ColorService.ReadCurrentNvidia("Şu anki"));
        RefreshProfiles();
        RefreshStatus();
        RefreshFilter();
        RefreshPreview();
        // Filtre F9, yan menü veya tepsiden de açılıp kapanabilir
        ColorService.Changed += () => Dispatcher.BeginInvoke(RefreshFilter);
        HotkeyService.Changed += () => Dispatcher.BeginInvoke(RefreshFilter);
    }

    // ----- Filtre aç/kapat (F9) -----
    private void FilterPower_Click(object sender, RoutedEventArgs e) => ColorService.ToggleFilter();

    private void RefreshFilter()
    {
        bool on = Settings.FilterOn;
        var key = HotkeyService.KeysOf("filter");
        var name = Settings.Applied == null ? "NVIDIA ayarların" : Settings.AppliedName ?? "Kendi ayarın";
        FilterPower.Set(on, on ? "Filtre açık" : "Filtre kapalı",
            on ? name + (key.Length > 0 ? $"  ·  {key}" : "")
               : "Fabrika ayarları · açmak için tıkla" + (key.Length > 0 ? $" ya da {key}" : ""));
        foreach (var i in _items) i.IsActive = on && i.Name == Settings.AppliedName;
        SchedulePreview(); // ekranın ayarı değişti: önizleme ve küçük resimler yeniden hesaplanmalı

        // Ayar başka yerden (profil) değiştiyse kaydırma çubuklarını güncelle
        if (Settings.Applied is { } a && !FromSliders().SameValues(a))
        {
            LoadSliders(a);
            AppliedText.Text = Settings.AppliedName ?? "Kendi ayarın (kaydedilmemiş)";
        }
    }

    // ----- Hazır ayarlar -----
    private void Profile_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not ColorItem item) return;
        LoadSliders(item.Profile);
        ApplyNow(item.Profile.Clone(), item.Profile.Name);
        SettingsService.Save();
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not ColorItem item || item.Profile.BuiltIn) return;
        if (MessageBox.Show($"\"{item.Name}\" silinsin mi?", App.Title, MessageBoxButton.YesNo) != MessageBoxResult.Yes)
            return;
        Settings.Profiles.Remove(item.Profile);
        if (Settings.AppliedName == item.Name) Settings.AppliedName = null;
        SettingsService.Save();
        RefreshProfiles();
        RefreshStatus();
    }

    // ----- Kendi ayarın -----
    private void Slider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return;
        ShowSliderValues();
        if (_loading) return;

        var p = FromSliders();
        var match = Settings.Profiles.FirstOrDefault(x => x.SameValues(p));
        ApplyNow(p, match?.Name);
        _saveTimer.Stop();
        _saveTimer.Start(); // kaydırırken her an dosyaya yazma, bırakınca yaz
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        if (name.Length == 0)
        {
            MessageBox.Show("Ayara bir isim ver.", App.Title);
            return;
        }
        var existing = Settings.Profiles.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (existing is { BuiltIn: true })
        {
            MessageBox.Show($"\"{existing.Name}\" hazır bir ayar, üzerine yazılamaz. Başka bir isim seç.", App.Title);
            return;
        }
        if (existing != null &&
            MessageBox.Show($"\"{existing.Name}\" zaten var. Üzerine yazılsın mı?", App.Title, MessageBoxButton.YesNo)
            != MessageBoxResult.Yes)
            return;

        var p = FromSliders();
        p.Name = name;
        p.BuiltIn = false;
        if (existing != null) Settings.Profiles[Settings.Profiles.IndexOf(existing)] = p;
        else Settings.Profiles.Add(p);
        Settings.Applied = p.Clone();
        Settings.AppliedName = name;
        SettingsService.Save();
        NameBox.Text = "";
        RefreshProfiles();
        RefreshStatus();
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        var factory = ColorService.Factory;
        LoadSliders(factory);
        var match = Settings.Profiles.FirstOrDefault(x => x.SameValues(factory));
        ApplyNow(factory, match?.Name ?? "Varsayılan");
        SettingsService.Save();
    }

    private void Unlock_Click(object sender, RoutedEventArgs e)
    {
        if (ColorService.UnlockGammaRange())
        {
            if (Settings.Applied != null) ApplyNow(Settings.Applied.Clone(), Settings.AppliedName);
            if (WarningBox.Visibility == Visibility.Visible)
                MessageBox.Show("Sınır kaldırıldı ama Windows hâlâ izin vermiyor. Bilgisayarı yeniden başlatınca çalışır.",
                    App.Title);
        }
        else
        {
            MessageBox.Show("Sınır kaldırılamadı (yönetici izni verilmedi).", App.Title);
        }
    }

    // ----- Yardımcılar -----
    private void ApplyNow(ColorProfile p, string? name)
    {
        Settings.Applied = p.Clone();
        Settings.AppliedName = name;
        var warnings = ColorService.Apply(p, out bool rampRejected);
        ShowWarnings(warnings, rampRejected);
        foreach (var i in _items) i.IsActive = i.Name == name;
        AppliedText.Text = name ?? "Kendi ayarın (kaydedilmemiş)";
        SchedulePreview();
    }

    // ----- Önizleme -----
    private void SchedulePreview()
    {
        _previewTimer.Stop();
        _previewTimer.Start();
    }

    private void RefreshPreview()
    {
        BeforeBrush.ImageSource = ColorPreview.Original();
        AfterBrush.ImageSource = ColorPreview.Render(FromSliders());
        foreach (var i in _items) i.Thumbnail = ColorPreview.Render(i.Profile, thumb: true);
        RefreshEffect(FromSliders());
    }

    // ----- Etki: ton eğrisi ve sayılar -----

    /// <summary>Ayarın etkisini fabrika ayarına (değişiklik yok) göre gösterir.</summary>
    private void RefreshEffect(ColorProfile p)
    {
        var (mr, mg, mb) = ColorService.TemperatureMultipliers(p.Temperature);
        double Out(double i) => ColorService.Curve(i, p.Brightness, p.Contrast, p.Gamma) * (mr + mg + mb) / 3;

        // Gölgeler ve parlak alanlar: o bölgedeki ortalama aydınlığın yüzde değişimi
        static double Change(Func<double, double> f, int from, int to)
        {
            double before = 0, after = 0;
            for (int i = from; i <= to; i++) { before += i; after += f(i); }
            return (after - before) / before * 100;
        }
        double shadows = Change(Out, 16, 80), highlights = Change(Out, 176, 240);
        double saturation = (p.Vibrance <= 50 ? p.Vibrance / 50.0 : 1 + (p.Vibrance - 50) / 50.0) * 100 - 100;
        double blue = (1 - mb) * 100;

        SetStat(ShadowStat, ShadowNote, shadows,
            shadows > 2 ? "Karanlıklar daha görünür" : shadows < -2 ? "Karanlıklar koyulaştı" : "Değişmedi");
        SetStat(HighlightStat, HighlightNote, highlights,
            highlights > 2 ? "Açık yerler parladı" : highlights < -2 ? "Açık yerler yumuşadı" : "Değişmedi");
        SetStat(SaturationStat, SaturationNote, saturation,
            saturation > 2 ? "Renkler daha canlı" : saturation < -2 ? "Renkler soldu" : "Değişmedi");
        SetStat(BlueStat, BlueNote, -blue, blue > 2 ? "Göz daha az yorulur" : "Değişmedi");

        DrawCurve(p, mr, mg, mb);
    }

    private static void SetStat(TextBlock value, TextBlock note, double percent, string text)
    {
        int v = (int)Math.Round(percent);
        value.Text = v == 0 ? "%0" : v > 0 ? $"+%{v}" : $"−%{-v}";
        if (v == 0) value.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        else if (v > 0) value.SetResourceReference(TextBlock.ForegroundProperty, "SuccessBrush");
        else value.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF5, 0x9E, 0x0B));
        note.Text = text;
    }

    private void DrawCurve(ColorProfile p, double mr, double mg, double mb)
    {
        CurveCanvas.Children.Clear();
        double w = CurveCanvas.Width, h = CurveCanvas.Height;
        System.Windows.Point Pt(double input, double output) => new(input / 255 * w, h - Math.Clamp(output, 0, 255) / 255 * h);

        var grid = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
        for (int k = 1; k < 4; k++)
        {
            CurveCanvas.Children.Add(new System.Windows.Shapes.Line { X1 = w * k / 4, X2 = w * k / 4, Y1 = 0, Y2 = h, Stroke = grid });
            CurveCanvas.Children.Add(new System.Windows.Shapes.Line { X1 = 0, X2 = w, Y1 = h * k / 4, Y2 = h * k / 4, Stroke = grid });
        }

        // Önce: düz çapraz çizgi
        CurveCanvas.Children.Add(new System.Windows.Shapes.Line
        {
            X1 = 0, Y1 = h, X2 = w, Y2 = 0, StrokeThickness = 1.5, StrokeDashArray = new System.Windows.Media.DoubleCollection { 3, 3 },
            Stroke = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF))
        });

        System.Windows.Media.PointCollection Points(double mult)
        {
            var pts = new System.Windows.Media.PointCollection();
            for (int i = 0; i <= 255; i += 3) pts.Add(Pt(i, ColorService.Curve(i, p.Brightness, p.Contrast, p.Gamma) * mult));
            pts.Add(Pt(255, ColorService.Curve(255, p.Brightness, p.Contrast, p.Gamma) * mult));
            return pts;
        }

        // Sonra: eğrinin altı hafif dolu + kalın çizgi. Sıcaklık değiştiyse kırmızı / yeşil / mavi ayrı çizilir.
        var main = Points(1);
        var fillPts = new System.Windows.Media.PointCollection(main) { new(w, h), new(0, h) };
        var fill = new System.Windows.Shapes.Polygon { Points = fillPts, Opacity = 0.16 };
        fill.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "AccentBrush");
        CurveCanvas.Children.Add(fill);

        if (p.Temperature != 6500)
        {
            foreach (var (mult, color) in new[] { (mr, "#FF6B6B"), (mg, "#4ADE80"), (mb, "#60A5FA") })
                CurveCanvas.Children.Add(new System.Windows.Shapes.Polyline
                {
                    Points = Points(mult), StrokeThickness = 1.5,
                    Stroke = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString(color)!
                });
        }
        var line = new System.Windows.Shapes.Polyline { Points = main, StrokeThickness = 2.5 };
        line.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "AccentBrush");
        CurveCanvas.Children.Add(line);
    }

    private void PreviewHost_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var h = Math.Round(PreviewHost.ActualWidth * ColorPreview.Height / ColorPreview.Width);
        if (double.IsNaN(PreviewHost.Height) || Math.Abs(PreviewHost.Height - h) > 0.5) PreviewHost.Height = h;
        UpdateSplit();
    }

    private void UpdateSplit()
    {
        double w = PreviewHost.ActualWidth, h = PreviewHost.ActualHeight;
        if (w <= 0 || h <= 0) return;
        double x = w * _split;
        BeforeLayer.Clip = new System.Windows.Media.RectangleGeometry(new Rect(0, 0, x, h));
        Divider.Width = 34;
        Divider.Height = h;
        DividerLine.Height = h;
        Canvas.SetLeft(Divider, x - 17);
    }

    private void MoveSplit(MouseEventArgs e)
    {
        var w = PreviewHost.ActualWidth;
        if (w <= 0) return;
        _split = Math.Clamp(e.GetPosition(PreviewHost).X / w, 0, 1);
        UpdateSplit();
    }

    private void Preview_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _dragging = true;
        PreviewHost.CaptureMouse();
        MoveSplit(e);
    }

    private void Preview_MouseMove(object sender, MouseEventArgs e)
    {
        if (_dragging) MoveSplit(e);
    }

    private void Preview_MouseUp(object sender, MouseButtonEventArgs e)
    {
        _dragging = false;
        PreviewHost.ReleaseMouseCapture();
    }

    private void ShowWarnings(List<string> warnings, bool rampRejected)
    {
        WarningText.Text = string.Join("\n", warnings);
        WarningBox.Visibility = warnings.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        UnlockPanel.Visibility = rampRejected && !ColorService.IsGammaRangeUnlocked ? Visibility.Visible : Visibility.Collapsed;
    }

    private ColorProfile FromSliders() => new()
    {
        Name = "",
        Vibrance = (int)Math.Round(VibranceSlider.Value),
        Hue = Settings.Applied?.Hue ?? 0,
        Brightness = (int)Math.Round(BrightnessSlider.Value),
        Contrast = (int)Math.Round(ContrastSlider.Value),
        Gamma = Math.Round(GammaSlider.Value, 2),
        Temperature = (int)Math.Round(TemperatureSlider.Value / 100) * 100,
    };

    private void LoadSliders(ColorProfile p)
    {
        _loading = true;
        try
        {
            VibranceSlider.Value = p.Vibrance;
            BrightnessSlider.Value = p.Brightness;
            ContrastSlider.Value = p.Contrast;
            GammaSlider.Value = p.Gamma;
            TemperatureSlider.Value = p.Temperature;
        }
        finally { _loading = false; }
        ShowSliderValues();
    }

    private void ShowSliderValues()
    {
        VibranceValue.Text = VibranceSlider.IsEnabled ? $"%{VibranceSlider.Value:0}" : "Sadece NVIDIA";
        BrightnessValue.Text = $"%{BrightnessSlider.Value:0}";
        ContrastValue.Text = $"%{ContrastSlider.Value:0}";
        GammaValue.Text = GammaSlider.Value.ToString("0.00", CultureInfo.InvariantCulture);
        TemperatureValue.Text = $"{TemperatureSlider.Value:0} K";
    }

    private void RefreshProfiles()
    {
        _items.Clear();
        foreach (var p in Settings.Profiles)
            _items.Add(new ColorItem(p) { IsActive = p.Name == Settings.AppliedName });
        ProfileList.ItemsSource = null;
        ProfileList.ItemsSource = _items;
        SchedulePreview();
    }

    private void RefreshStatus()
    {
        AppliedText.Text = Settings.Applied == null
            ? "NVIDIA ayarların (değiştirilmedi)"
            : Settings.AppliedName ?? "Kendi ayarın (kaydedilmemiş)";

        var dev = ColorService.PrimaryDevice;
        var primary = DisplayService.GetMonitors().FirstOrDefault(m => m.DeviceName == dev);
        bool nvidia = dev != null && HardwareInfo.IsNvidia(primary);
        // Renk canlılığı NVIDIA sürücüsüyle çalışır; diğer kartlarda gri ve açıklamalı
        VibranceSlider.IsEnabled = nvidia;
        VibranceSlider.ToolTip = nvidia ? null : HardwareInfo.NvidiaOnly;
        ToolTipService.SetShowOnDisabled(VibranceSlider, true);
        if (!nvidia)
        {
            VibranceValue.Text = "Sadece NVIDIA";
            var vendor = HardwareInfo.VendorName(HardwareInfo.VendorOf(primary?.Description));
            NvidiaText.Text = $"Ekran kartı: {primary?.Description ?? "bulunamadı"} · renk canlılığı {HardwareInfo.NvidiaOnly.ToLowerInvariant().Replace("bu özellik ", "")}";
            NvidiaText.ToolTip = $"{vendor} kartında parlaklık, kontrast, gamma ve renk sıcaklığı Windows'un renk eğrisiyle çalışır.";
            return;
        }
        var panel = NvApi.GetPanelColor(dev!);
        NvidiaText.Text = panel is { } c
            ? $"NVIDIA paneli: parlaklık %{c.Brightness} · kontrast %{c.Contrast} · gamma {c.Gamma.ToString("0.00", CultureInfo.InvariantCulture)}"
            : "NVIDIA paneli: fabrika ayarları";
        NvidiaText.ToolTip = "NVIDIA Denetim Masası'nda kayıtlı değerler. Program bunları değiştirmez, sadece hesaba katar.";
    }
}

/// <summary>Hazır ayarlar listesindeki bir kart.</summary>
public sealed class ColorItem : ObservableObject
{
    public ColorItem(ColorProfile p) => Profile = p;

    public ColorProfile Profile { get; }
    public string Name => Profile.Name;
    public bool CanDelete => !Profile.BuiltIn;

    public string Description => Profile.Name switch
    {
        "Oyun" when Profile.BuiltIn => "Senin NVIDIA ayarların",
        "Varsayılan" when Profile.BuiltIn => "NVIDIA fabrika ayarları",
        "Göz Yormayan" when Profile.BuiltIn => "Az mavi ışık, sıcak renkler",
        _ => "Kendi ayarın",
    };

    /// <summary>Segoe Fluent Icons simgesi.</summary>
    public string Icon => Profile.Name switch
    {
        "Oyun" when Profile.BuiltIn => "",          // oyun kumandası
        "Varsayılan" when Profile.BuiltIn => "",    // sıfırla
        "Göz Yormayan" when Profile.BuiltIn => "",  // göz
        _ => "",                                     // renk paleti
    };

    public string VibranceText => $"%{Profile.Vibrance}";
    public string BrightnessText => $"%{Profile.Brightness}";
    public string ContrastText => $"%{Profile.Contrast}";
    public string GammaText => Profile.Gamma.ToString("0.00", CultureInfo.InvariantCulture);
    public string TemperatureText => $"{Profile.Temperature} K";

    private bool _isActive;
    public bool IsActive { get => _isActive; set => Set(ref _isActive, value); }

    private System.Windows.Media.ImageSource? _thumbnail;
    /// <summary>Bu ayarla sahnenin küçük önizlemesi.</summary>
    public System.Windows.Media.ImageSource? Thumbnail { get => _thumbnail; set => Set(ref _thumbnail, value); }
}
