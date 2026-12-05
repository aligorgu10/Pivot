using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GameBooster.Services;
using NAudio.CoreAudioApi;
using Windows.Media.SpeechSynthesis;

namespace GameBooster.Views;

/// <summary>
/// "Bilgisayarın tanındı": ilk açılışta (ve Hakkında'dan) ekran kartını, monitörleri, mikrofonu ve hangi
/// özelliklerin bu bilgisayarda çalıştığını gösterir. Sadece OKUR, hiçbir ayarı değiştirmez.
/// </summary>
public partial class WelcomeWindow : Window
{
    public WelcomeWindow()
    {
        InitializeComponent();
        Logo.Source = MainWindow.LoadIcon(128);
        Loaded += async (_, _) =>
        {
            var report = await Task.Run(HardwareReport.Read);
            Show(report);
        };
    }

    private void Show(HardwareReport r)
    {
        HardwarePanel.Children.Clear();
        AddRow("", "Ekran kartı", r.Gpus.Count == 0 ? "Bulunamadı" : string.Join("\n", r.Gpus));
        AddRow("", r.Monitors.Count > 1 ? $"Monitörler ({r.Monitors.Count})" : "Monitör",
               r.Monitors.Count == 0 ? "Bulunamadı" : string.Join("\n", r.Monitors));
        AddRow("", "Mikrofon", r.Microphone ?? "Bulunamadı");
        AddRow("", "VB-Cable", r.Cable ? "Kurulu" : "Kurulu değil (ses değiştirici için gerekli, Ses sayfasından indirebilirsin)");

        FeaturePanel.Children.Clear();
        foreach (var f in r.Features) AddFeature(f.State, f.Name, f.Note);
    }

    private void AddRow(string glyph, string title, string value)
    {
        var g = new Grid { Margin = new Thickness(0, 4, 0, 4) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        var icon = new TextBlock { Text = glyph, FontFamily = (System.Windows.Media.FontFamily)FindResource("IconFont"), FontSize = 14 };
        icon.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
        var t = new TextBlock { Text = title, FontSize = 13 };
        t.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        var v = new TextBlock { Text = value, FontSize = 13, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        v.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        Grid.SetColumn(t, 1);
        Grid.SetColumn(v, 2);
        g.Children.Add(icon);
        g.Children.Add(t);
        g.Children.Add(v);
        HardwarePanel.Children.Add(g);
    }

    private void AddFeature(FeatureState state, string name, string note)
    {
        var (mark, brush) = state switch
        {
            FeatureState.Ok => ("✓", "SuccessBrush"),
            FeatureState.Partial => ("!", "WarningBrush"),
            _ => ("✗", "TextMutedBrush")
        };
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 10, 3) };
        var m = new TextBlock { Text = mark, Width = 18, FontWeight = FontWeights.Bold, FontSize = 13 };
        m.SetResourceReference(TextBlock.ForegroundProperty, brush);
        var body = new StackPanel();
        var n = new TextBlock { Text = name, FontSize = 13 };
        n.SetResourceReference(TextBlock.ForegroundProperty, state == FeatureState.No ? "TextMutedBrush" : "TextBrush");
        body.Children.Add(n);
        if (note.Length > 0)
        {
            var d = new TextBlock { Text = note, FontSize = 11, TextWrapping = TextWrapping.Wrap, MaxWidth = 240 };
            d.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            body.Children.Add(d);
        }
        sp.Children.Add(m);
        sp.Children.Add(body);
        FeaturePanel.Children.Add(sp);
    }

    private void Drag(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left) try { DragMove(); } catch { }
    }

    private void Start_Click(object sender, RoutedEventArgs e)
    {
        SettingsService.Current.General.WelcomeShown = true;
        SettingsService.Save();
        Close();
    }
}

public enum FeatureState { Ok, Partial, No }

public sealed record Feature(FeatureState State, string Name, string Note = "");

/// <summary>Donanım özeti. Her parça ayrı ayrı okunur; biri hata verse bile diğerleri gösterilir.</summary>
public sealed class HardwareReport
{
    public List<string> Gpus { get; } = new();
    public List<string> Monitors { get; } = new();
    public string? Microphone { get; private set; }
    public bool Cable { get; private set; }
    public List<Feature> Features { get; } = new();

    public static HardwareReport Read()
    {
        var r = new HardwareReport();
        List<MonitorInfo> monitors = new();
        try { monitors = DisplayService.GetMonitors(); } catch { }

        foreach (var gpu in HardwareInfo.Gpus())
            r.Gpus.Add($"{gpu}  ({HardwareInfo.VendorName(HardwareInfo.VendorOf(gpu))})");
        foreach (var m in monitors)
            try { r.Monitors.Add(m.Label); } catch { }

        try
        {
            using var en = new MMDeviceEnumerator();
            r.Microphone = en.HasDefaultAudioEndpoint(DataFlow.Capture, Role.Communications)
                ? en.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications).FriendlyName
                : null;
            r.Cable = !HardwareInfo.TestNoCable && en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active)
                        .Any(d => d.FriendlyName.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase));
        }
        catch { }

        // --- Özellikler ---
        var primary = monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors.FirstOrDefault();
        bool nvidia = HardwareInfo.IsNvidia(primary);
        string? customProblem = "Monitör bulunamadı";
        if (primary != null)
        {
            try
            {
                var modes = DisplayService.GetModes(primary.DeviceName);
                var native = DisplayConfig.GetNativeSize(primary.DeviceName)
                             ?? modes.OrderByDescending(m => m.Width * m.Height).Select(m => (m.Width, m.Height)).FirstOrDefault();
                int hz = modes.Where(m => m.Width == native.Item1 && m.Height == native.Item2).Select(m => m.Hz).DefaultIfEmpty(60).Max();
                customProblem = HardwareInfo.CustomResolutionProblem(primary, native.Item1, native.Item2, hz);
            }
            catch (Exception ex) { customProblem = ex.Message; }
        }

        int voices = 0;
        bool turkish = false;
        try
        {
            var all = SpeechSynthesizer.AllVoices;
            voices = all.Count;
            turkish = all.Any(v => v.Language.StartsWith("tr", StringComparison.OrdinalIgnoreCase));
        }
        catch { }

        r.Features.Add(new(FeatureState.Ok, "Oyun Modu"));
        r.Features.Add(new(FeatureState.Ok, "Crosshair"));
        r.Features.Add(new(FeatureState.Ok, "Görüntü filtresi", "Parlaklık, kontrast, gamma, sıcaklık"));
        r.Features.Add(nvidia ? new(FeatureState.Ok, "Renk canlılığı")
                              : new(FeatureState.No, "Renk canlılığı", HardwareInfo.NvidiaOnly));
        r.Features.Add(new(FeatureState.Ok, "Göz koruma"));
        r.Features.Add(new(FeatureState.Ok, "Çözünürlük + gerdirme", "Monitörün desteklediği çözünürlükler"));
        r.Features.Add(customProblem == null ? new(FeatureState.Ok, "Özel çözünürlük", "Listede olmayanları NVIDIA ile oluşturur")
                                             : new(FeatureState.No, "Özel çözünürlük", customProblem));
        r.Features.Add(r.Microphone == null ? new(FeatureState.No, "Ses değiştirici", "Mikrofon bulunamadı")
                     : r.Cable ? new(FeatureState.Ok, "Ses değiştirici")
                     : new(FeatureState.Partial, "Ses değiştirici", "Oyunun duyması için VB-Cable gerekli"));
        r.Features.Add(voices == 0 ? new(FeatureState.No, "Seslendirme", "Windows konuşma sesi bulunamadı")
                     : new(turkish ? FeatureState.Ok : FeatureState.Partial, "Seslendirme + komik sesler",
                           turkish ? "" : "Türkçe ses yok: Windows Ayarlar → Konuşma'dan eklenebilir"));
        return r;
    }
}
