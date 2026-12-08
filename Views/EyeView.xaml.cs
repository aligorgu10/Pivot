using System.Windows;
using System.Windows.Controls;
using GameBooster.Services;

namespace GameBooster.Views;

public partial class EyeView : UserControl
{
    private bool _loading;

    public EyeView()
    {
        InitializeComponent();
        _loading = true;
        StrengthSlider.Value = ColorService.Eye.Strength;
        for (int h = 0; h < 24; h++)
            foreach (var m in new[] { 0, 30 })
            {
                FromBox.Items.Add($"{h:00}:{m:00}");
                ToBox.Items.Add($"{h:00}:{m:00}");
            }
        ScheduleBox.IsChecked = ColorService.Eye.Schedule;
        FromBox.SelectedItem = Normalize(ColorService.Eye.From, "21:00");
        ToBox.SelectedItem = Normalize(ColorService.Eye.To, "07:00");
        _loading = false;
        RefreshSchedule();
        Refresh();
        ColorService.Changed += () => Dispatcher.BeginInvoke(Refresh);
        HotkeyService.Changed += () => Dispatcher.BeginInvoke(Refresh);
    }

    private void Power_Click(object sender, RoutedEventArgs e) => ColorService.ToggleEye();

    // ----- Zamanlayıcı -----

    private static string Normalize(string s, string fallback) =>
        EyeSchedule.TryParse(s, out var t) ? $"{t.Hours:00}:{(t.Minutes < 30 ? 0 : 30):00}" : fallback;

    private void Schedule_Click(object sender, RoutedEventArgs e)
    {
        ColorService.Eye.Schedule = ScheduleBox.IsChecked == true;
        SettingsService.Save();
        RefreshSchedule();
        EyeSchedule.Reset();
    }

    private void Time_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || !IsInitialized) return;
        if (FromBox.SelectedItem is string f) ColorService.Eye.From = f;
        if (ToBox.SelectedItem is string t) ColorService.Eye.To = t;
        SettingsService.Save();
        RefreshSchedule();
        EyeSchedule.Reset();
    }

    private void RefreshSchedule()
    {
        bool on = ScheduleBox.IsChecked == true;
        SchedulePanel.Opacity = on ? 1 : 0.5;
        FromBox.IsEnabled = ToBox.IsEnabled = on;
        ScheduleInfo.Text = !on ? "" : EyeSchedule.InWindow(DateTime.Now) ? "Şu an aralığın içindesin." : "Şu an aralığın dışındasın.";
    }

    private void Strength_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized || _loading) return;
        ColorService.SetEyeStrength((int)Math.Round(StrengthSlider.Value));
        StrengthText.Text = $"%{StrengthSlider.Value:0}";
    }

    private void Strength_Release(object sender, RoutedEventArgs e) => SettingsService.Save();

    private void Preset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string t } || !int.TryParse(t, out int v)) return;
        _loading = true;
        StrengthSlider.Value = v;
        _loading = false;
        ColorService.Eye.Strength = v;
        if (!ColorService.Eye.Enabled) ColorService.SetEye(true);
        else
        {
            ColorService.SetEyeStrength(v);
            SettingsService.Save();
        }
    }

    private void Refresh()
    {
        bool on = ColorService.Eye.Enabled;
        int s = ColorService.Eye.Strength;
        var key = HotkeyService.KeysOf("eye");
        StrengthText.Text = $"%{s}";
        if ((int)Math.Round(StrengthSlider.Value) != s && !StrengthSlider.IsMouseCaptureWithin)
        {
            _loading = true;
            StrengthSlider.Value = s;
            _loading = false;
        }
        Power.Set(on, on ? "Göz koruma açık" : "Göz koruma kapalı",
            on ? $"Güç %{s} · {ColorService.EyeKelvin(s)} K" + (key.Length > 0 ? $"  ·  {key}" : "")
               : "Açmak için tıkla" + (key.Length > 0 ? $" ya da {key}" : ""),
            "");
        HotkeyInfo.Text = key.Length > 0
            ? $"Oyundayken {key} ile açıp kapatabilirsin."
            : "Kısayol tanımlı değil. Ayarlar'dan ekleyebilirsin.";

        // Seçili seviyeyi vurgula (açıkken ve güç tam o seviyedeyken)
        foreach (var b in LevelGrid.Children.OfType<Button>())
            b.SetResourceReference(BorderBrushProperty,
                on && Equals(b.Tag, s.ToString()) ? "AccentBrush" : "CardBorderBrush");
    }
}
