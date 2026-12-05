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
        _loading = false;
        Refresh();
        ColorService.Changed += () => Dispatcher.BeginInvoke(Refresh);
        HotkeyService.Changed += () => Dispatcher.BeginInvoke(Refresh);
    }

    private void Power_Click(object sender, RoutedEventArgs e) => ColorService.ToggleEye();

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
