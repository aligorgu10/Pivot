using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using GameBooster.Services;
using GameBooster.Services.Tweaks;

namespace GameBooster.Views;

public partial class GameModeView : UserControl
{
    private readonly BoostService _boost = App.Boost;
    private readonly SystemMonitor _monitor = new();
    private readonly ObservableCollection<TweakItem> _tweaks = new();
    private readonly ObservableCollection<string> _log = new();
    private bool _busy;

    public GameModeView()
    {
        InitializeComponent();

        foreach (var t in _boost.Tweaks)
            _tweaks.Add(new TweakItem(t) { IsApplied = _boost.IsApplied(t) });

        TweakList.ItemsSource = _tweaks;
        LogList.ItemsSource = _log;

        // Ölçüm arka planda yapılır, ekran güncellemesi arayüz iş parçacığında
        _monitor.Updated += s => Dispatcher.InvokeAsync(() => ShowSample(s));
        Loaded += (_, _) => _monitor.Start();
        Unloaded += (_, _) => _monitor.Stop();

        RefreshState();
        if (_boost.IsActive)
            _log.Add("Oyun Modu önceki oturumdan açık kaldı. Kapattığında ayarlar eski haline döner.");

        // Oyun Modu yan menüden veya tepsi menüsünden de açılıp kapanabilir
        _boost.Changed += OnBoostChanged;
    }

    private void OnBoostChanged()
    {
        _busy = _boost.Busy;
        BoostButton.IsEnabled = !_busy;
        if (_busy)
        {
            StatusText.Text = _boost.IsActive ? "Ayarlar geri alınıyor…" : "Oyun Modu açılıyor…";
            return;
        }
        _log.Clear();
        foreach (var line in _boost.LastLog) _log.Add(line);
        RefreshState();
    }

    private async void BoostButton_Click(object sender, RoutedEventArgs e) => await _boost.ToggleAsync();

    // ----- Tam hızda çalışsın listesi -----
    private void AddFullSpeed_Click(object sender, RoutedEventArgs e) => AddFullSpeed(FullSpeedBox.Text);

    private void FullSpeedBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter) AddFullSpeed(FullSpeedBox.Text);
    }

    private void AddFullSpeed(string text)
    {
        var name = ProcessCatalog.NormalizeName(text);
        if (name.Length < 3)
        {
            MessageBox.Show("Uygulamanın adını yaz (en az 3 harf), ör. obs64 veya chrome.exe", App.Title);
            return;
        }
        _boost.AddFullSpeedApp(name);
        FullSpeedBox.Text = "";
        RefreshBackgroundApps();
    }

    private void RemoveFullSpeed_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is string name)
        {
            _boost.RemoveFullSpeedApp(name);
            RefreshBackgroundApps();
        }
    }

    private void ExemptThrottled_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is ThrottledAppItem item)
        {
            _boost.AddFullSpeedApp(item.Name);
            RefreshBackgroundApps();
        }
    }

    private void RefreshBackgroundApps()
    {
        FullSpeedList.ItemsSource = _boost.Settings.FullSpeedApps.ToList();
        FullSpeedEmpty.Visibility = _boost.Settings.FullSpeedApps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var groups = _boost.ThrottledProcesses
            .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => new ThrottledAppItem(g.First().Name, g.Count()))
            .ToList();
        ThrottledList.ItemsSource = groups;
        ThrottledTitle.Text = groups.Count > 0 ? $"Yavaşlatılan uygulamalar ({groups.Count})" : "Yavaşlatılan uygulamalar";
        ThrottledEmpty.Text = !_boost.IsActive
            ? "Oyun Modu kapalı. Açınca yavaşlatılan uygulamalar burada görünür."
            : _boost.IsApplied(_boost.Tweaks.First(t => t.Id == BackgroundAppsTweak.TweakId))
                ? (groups.Count == 0 ? "Yavaşlatılan uygulama yok." : "")
                : "Oyun Modu bu özellik eklenmeden önce açılmış. Kapatıp tekrar açınca uygulamalar yavaşlatılır.";
        ThrottledEmpty.Visibility = ThrottledEmpty.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshState()
    {
        RefreshBackgroundApps();
        bool active = _boost.IsActive;
        StatusText.Text = active ? "Oyun Modu açık" : "Oyun Modu kapalı";
        StatusDot.SetResourceReference(Shape.FillProperty, active ? "SuccessBrush" : "ToggleOffBrush");
        BoostButton.Tag = active ? "on" : null;
        BoostLabel.Text = active ? "KAPAT" : "AÇ";
        BoostButton.ToolTip = active ? "Oyun Modunu kapat (ayarlar eski haline döner)" : "Oyun Modunu aç";
        foreach (var item in _tweaks) item.IsApplied = _boost.IsApplied(item.Tweak);
        ShowPowerPlan();
    }

    /// <summary>Etkin güç planını Windows'tan okuyup gösterir (Denetim Masası'ndan değiştirilse bile güncel kalır).</summary>
    private void ShowPowerPlan() => PowerPlanText.Text = NativeMethods.GetActivePowerPlanName() ?? "okunamadı";

    private void ShowSample(MonitorSample s)
    {
        CpuText.Text = $"{s.Cpu:0}%";
        CpuRing.Value = s.Cpu;
        RamText.Text = $"{s.RamPercent:0}%";
        RamRing.Value = s.RamPercent;
        RamDetail.Text = $"{s.RamUsedGb:0.0} / {s.RamTotalGb:0.0} GB";
        GpuText.Text = s.Gpu is double g ? $"{g:0}%" : "—";
        GpuRing.Value = s.Gpu ?? 0;
        if (!_busy) ShowPowerPlan();
    }
}
