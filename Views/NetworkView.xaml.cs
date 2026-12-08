using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GameBooster.Services;

namespace GameBooster.Views;

public partial class NetworkView : UserControl
{
    private readonly List<(PingTarget Target, TargetCard Card)> _targets = new();
    private DispatcherTimer? _timer;
    private bool _tickBusy;

    public NetworkView()
    {
        InitializeComponent();
        HostBox.Text = SettingsService.Current.Network.CustomHost ?? "";
        BuildTargets();
        Unloaded += (_, _) => Stop(); // sayfadan çıkınca ölçüm durur
    }

    private void BuildTargets()
    {
        if (_timer != null) Stop();
        _targets.Clear();
        TargetGrid.Children.Clear();
        var gw = PingService.Gateway();
        var list = new List<PingTarget>
        {
            new("Modem", gw ?? "", gw == null ? "Ağ geçidi bulunamadı" : "Evdeki bağlantı (Wi-Fi / kablo)"),
            new("Cloudflare", "1.1.1.1", "İnternet · yakın sunucu"),
            new("Google", "8.8.8.8", "İnternet · yakın sunucu"),
        };
        var custom = SettingsService.Current.Network.CustomHost;
        if (!string.IsNullOrWhiteSpace(custom)) list.Add(new("Kendi adresin", custom.Trim(), custom.Trim()));
        TargetGrid.Columns = list.Count;
        foreach (var t in list)
        {
            var card = new TargetCard(t);
            TargetGrid.Children.Add(card.Root);
            _targets.Add((t, card));
        }
    }

    private void Run_Click(object sender, RoutedEventArgs e)
    {
        if (_timer != null) Stop();
        else Start();
    }

    private void Start()
    {
        foreach (var (t, c) in _targets)
        {
            t.History.Clear();
            c.Refresh();
        }
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += async (_, _) => await Tick();
        _timer.Start();
        RunButton.Content = "Durdur";
        VerdictTitle.Text = "Ölçülüyor…";
        VerdictText.Text = PingService.OnWifi() ? "Wi-Fi ile bağlısın. Oyunda kablo (Ethernet) her zaman daha kararlıdır." : "Kablo ile bağlısın.";
        _ = Tick();
    }

    private void Stop()
    {
        _timer?.Stop();
        _timer = null;
        RunButton.Content = "Testi başlat";
    }

    private async Task Tick()
    {
        if (_tickBusy) return;
        _tickBusy = true;
        try
        {
            var tasks = _targets.Select(x => string.IsNullOrEmpty(x.Target.Host) ? Task.FromResult<long?>(null) : PingService.PingOnce(x.Target.Host)).ToArray();
            var results = await Task.WhenAll(tasks);
            for (int i = 0; i < _targets.Count; i++)
            {
                var h = _targets[i].Target.History;
                h.Add(results[i]);
                if (h.Count > PingService.Window) h.RemoveAt(0);
                _targets[i].Card.Refresh();
            }
            UpdateVerdict();
        }
        finally
        {
            _tickBusy = false;
        }
    }

    private void UpdateVerdict()
    {
        var modem = _targets.FirstOrDefault(x => x.Target.Name == "Modem").Target;
        var net = _targets.Where(x => x.Target.Name is "Cloudflare" or "Google").Select(x => x.Target).ToList();
        if (net.Count == 0 || net.All(n => n.History.Count < 3)) return;

        double? best = net.Where(n => n.Average.HasValue).Select(n => n.Average).Min();
        double loss = net.Min(n => n.LossPercent);
        double jitter = net.Where(n => n.Jitter.HasValue).Select(n => n.Jitter!.Value).DefaultIfEmpty(0).Min();
        bool modemBad = modem != null && modem.History.Count >= 3 && (modem.LossPercent >= 2 || (modem.Average ?? 0) > 8 || (modem.Jitter ?? 0) > 6);

        string title, text, brush, glyph;
        if (best == null)
        {
            (title, text, brush, glyph) = ("İnternete ulaşılamıyor", "Hiçbir sunucu cevap vermedi. Bağlantını kontrol et.", "DangerBrush", "");
        }
        else if (loss >= 2 || jitter > 15 || best > 100)
        {
            (title, text, brush, glyph) = ("Bağlantı oyun için zayıf",
                modemBad ? "Sorun büyük ihtimalle evin içinde: modeme olan bağlantı dalgalı. Kablo ile bağlanmayı ya da modeme yaklaşmayı dene."
                         : "Modem iyi görünüyor; gecikme internet sağlayıcısı tarafında.", "DangerBrush", "");
        }
        else if (best > 60 || jitter > 8 || modemBad)
        {
            (title, text, brush, glyph) = ("Bağlantı idare eder",
                modemBad ? "Modeme olan bağlantı biraz dalgalı (Wi-Fi olabilir). Kablo ile daha kararlı olur."
                         : $"Ortalama {best:0} ms. Rekabetçi oyunlarda daha düşük ping fark yaratır.", "WarningBrush", "");
        }
        else
        {
            (title, text, brush, glyph) = ("Bağlantın oyun için çok iyi",
                $"Ortalama {best:0} ms · dalgalanma {jitter:0.#} ms · kayıp %{loss:0.#}", "SuccessBrush", "");
        }
        VerdictTitle.Text = title;
        VerdictText.Text = text;
        VerdictGlyph.Text = glyph;
        VerdictGlyph.SetResourceReference(TextBlock.ForegroundProperty, brush);
    }

    private void SaveHost()
    {
        var h = HostBox.Text.Trim();
        SettingsService.Current.Network.CustomHost = h.Length == 0 ? null : h;
        SettingsService.Save();
        bool running = _timer != null;
        BuildTargets();
        if (running) Start();
    }

    private void SaveHost_Click(object sender, RoutedEventArgs e) => SaveHost();

    private void HostBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) SaveHost();
    }

    /// <summary>Bir hedefin kartı: ad, büyük ping değeri, değerlendirme, ortalama/dalgalanma/kayıp ve son 60 sn grafiği.</summary>
    private sealed class TargetCard
    {
        public Border Root { get; }
        private readonly PingTarget _t;
        private readonly TextBlock _value = new() { FontSize = 34, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI") };
        private readonly TextBlock _unit = new() { Text = " ms", FontSize = 14, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 7) };
        private readonly TextBlock _grade = new() { FontSize = 11, FontWeight = FontWeights.Bold };
        private readonly Border _gradePill = new() { CornerRadius = new CornerRadius(5), Padding = new Thickness(7, 2, 7, 2), VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock _stats = new() { FontSize = 12, Margin = new Thickness(0, 6, 0, 10) };
        private readonly Sparkline _spark = new() { Height = 46 };

        public TargetCard(PingTarget t)
        {
            _t = t;
            var name = new TextBlock { Text = t.Name, FontSize = 14, FontWeight = FontWeights.SemiBold };
            name.SetResourceReference(TextBlock.ForegroundProperty, "TitleBrush");
            var host = new TextBlock { Text = t.Note + (t.Host.Length > 0 && t.Host != t.Note ? $" · {t.Host}" : ""), FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 8) };
            host.SetResourceReference(TextBlock.ForegroundProperty, "TextDimBrush");
            _gradePill.Child = _grade;
            var head = new DockPanel();
            DockPanel.SetDock(_gradePill, Dock.Right);
            head.Children.Add(_gradePill);
            head.Children.Add(name);

            var valueRow = new StackPanel { Orientation = Orientation.Horizontal };
            valueRow.Children.Add(_value);
            valueRow.Children.Add(_unit);
            _value.SetResourceReference(TextBlock.ForegroundProperty, "TitleBrush");
            _unit.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            _stats.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");

            var sp = new StackPanel();
            sp.Children.Add(head);
            sp.Children.Add(host);
            sp.Children.Add(valueRow);
            sp.Children.Add(_stats);
            sp.Children.Add(_spark);

            Root = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(18, 16, 18, 16), Margin = new Thickness(6, 0, 6, 16), Child = sp };
            Root.SetResourceReference(Border.BackgroundProperty, "CardBrush");
            Root.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
            Refresh();
        }

        public void Refresh()
        {
            if (_t.History.Count == 0)
            {
                _value.Text = "—";
                _stats.Text = "Ortalama — · dalgalanma — · kayıp —";
                _gradePill.Visibility = Visibility.Collapsed;
            }
            else
            {
                _value.Text = _t.Last?.ToString(CultureInfo.InvariantCulture) ?? "×";
                var avg = _t.Average;
                _stats.Text = $"Ort. {(avg is { } a ? $"{a:0}" : "—")} ms · dalg. {(_t.Jitter is { } j ? $"{j:0.#}" : "—")} ms · kayıp %{_t.LossPercent:0.#}";
                var (text, brush) = PingService.Grade(avg, _t.LossPercent);
                _grade.Text = text.ToUpper(new CultureInfo("tr-TR"));
                _grade.SetResourceReference(TextBlock.ForegroundProperty, brush);
                _gradePill.SetResourceReference(Border.BackgroundProperty, "InsetBrush");
                _gradePill.Visibility = Visibility.Visible;
            }
            _spark.Values = _t.History.ToArray();
            _spark.InvalidateVisual();
        }
    }

    /// <summary>Son 60 saniyenin çubuk grafiği. Kayıp paket kırmızı tam çubuk.</summary>
    private sealed class Sparkline : FrameworkElement
    {
        public long?[] Values { get; set; } = Array.Empty<long?>();

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            var track = (Brush)FindResource("InsetBrush");
            dc.DrawRoundedRectangle(track, null, new Rect(0, 0, w, h), 6, 6);
            if (Values.Length == 0) return;
            double max = Math.Max(40, Values.Where(v => v.HasValue).Select(v => (double)v!.Value).DefaultIfEmpty(0).Max() * 1.15);
            double slot = (w - 8) / PingService.Window;
            double bw = Math.Max(1.5, slot - 1.5);
            var ok = (Brush)FindResource("SuccessBrush");
            var warn = (Brush)FindResource("WarningBrush");
            var bad = (Brush)FindResource("DangerBrush");
            int offset = PingService.Window - Values.Length;
            for (int i = 0; i < Values.Length; i++)
            {
                double x = 4 + (offset + i) * slot;
                var v = Values[i];
                double bh = v.HasValue ? Math.Max(2, (h - 8) * v.Value / max) : h - 8;
                var b = !v.HasValue ? bad : v.Value >= 100 ? bad : v.Value >= 60 ? warn : ok;
                dc.DrawRoundedRectangle(b, null, new Rect(x, h - 4 - bh, bw, bh), 1, 1);
            }
        }
    }
}
