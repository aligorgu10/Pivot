using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GameBooster.Models;
using GameBooster.Services;

namespace GameBooster.Views;

public partial class CrosshairView : UserControl
{
    private static CrosshairSettings Settings => CrosshairService.Settings;
    private static readonly Regex HexRx = new("^#?[0-9a-fA-F]{6}$");

    private readonly List<CrosshairItem> _presets = CrosshairPresets.All.Select(p => new CrosshairItem(p, false)).ToList();
    private readonly List<CrosshairItem> _saved = new();
    private readonly List<RadioButton> _swatches = new();
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private bool _loading; // denetimleri kod ile doldururken "değişti" sayılmasın

    public CrosshairView()
    {
        InitializeComponent();
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SettingsService.Save(); };

        foreach (var (name, hex) in CrosshairPresets.Colors)
        {
            var rb = new RadioButton
            {
                Style = (Style)FindResource("SwatchButton"),
                Background = new SolidColorBrush(CrosshairVisual.ParseColor(hex)),
                GroupName = "Color", Tag = hex, ToolTip = name,
            };
            rb.Checked += Swatch_Checked;
            _swatches.Add(rb);
        }
        SwatchList.ItemsSource = _swatches;
        PresetList.ItemsSource = _presets;

        Preview.Spec = Settings.Current;
        LoadControls(Settings.Current);
        RefreshSaved();
        RefreshStatus();

        CrosshairService.StateChanged += OnServiceChanged;
        Unloaded += (_, _) => CrosshairService.StateChanged -= OnServiceChanged;
        Loaded += (_, _) => { CrosshairService.StateChanged -= OnServiceChanged; CrosshairService.StateChanged += OnServiceChanged; RefreshStatus(); };
    }

    private void OnServiceChanged() => Dispatcher.BeginInvoke(() =>
    {
        RefreshStatus();
        // Crosshair başka yerden (profil) değiştiyse denetimleri ve önizlemeyi güncelle
        LoadControls(Settings.Current);
        Preview.Refresh();
        MarkActive();
    });

    // ----- Aç / kapat -----
    private void EnabledToggle_Click(object sender, RoutedEventArgs e)
    {
        bool on = EnabledToggle.IsChecked == true;
        if (on != Settings.Enabled) CrosshairService.SetEnabled(on);
    }

    private void RefreshStatus()
    {
        EnabledToggle.IsChecked = Settings.Enabled;
        if (!HotkeyBox.IsKeyboardFocused) HotkeyBox.Text = Settings.Hotkey;

        StatusText.Text = CrosshairService.ValorantRunning
            ? "⏸  Valorant açık: crosshair gizlendi, kısayol tuşu da oyuna bırakıldı. Valorant kapanınca geri gelir."
            : Settings.Enabled
                ? $"Crosshair ekranda. Kapatmak için {Settings.Hotkey} tuşuna basabilirsin."
                : $"Crosshair kapalı. Açmak için anahtarı aç veya {Settings.Hotkey} tuşuna bas.";
        if (!CrosshairService.ValorantRunning && !CrosshairService.HotkeyActive)
            StatusText.Text += $"\n⚠  {Settings.Hotkey} tuşu başka bir program tarafından kullanılıyor, başka bir tuş seç.";
    }

    // ----- Kısayol tuşu -----
    private void HotkeyBox_GotFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        HotkeyBox.Text = "Bir tuşa bas…";
        HotkeyHint.Text = "Örnek: F8, Ctrl+F8, Alt+X. Vazgeçmek için Esc.";
    }

    private void HotkeyBox_LostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        HotkeyBox.Text = Settings.Hotkey;
        HotkeyHint.Text = "Değiştirmek için kutuya tıkla, sonra yeni tuşa bas.";
    }

    private void HotkeyBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape) { MoveFocusAway(); return; }

        var text = CrosshairService.HotkeyText(key, Keyboard.Modifiers);
        if (text == null) return; // sadece Ctrl/Alt/Shift'e basıldı, asıl tuşu bekle

        var error = CrosshairService.SetHotkey(text);
        if (error != null) MessageBox.Show(error, App.Title);
        MoveFocusAway();
        RefreshStatus();
    }

    private void MoveFocusAway()
    {
        Keyboard.ClearFocus();
        HotkeyBox.Text = Settings.Hotkey;
    }

    // ----- Crosshair ayarları -----
    private void Control_Changed(object sender, RoutedEventArgs e) => OnEdited();
    private void Slider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e) => OnEdited();

    private void Swatch_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not RadioButton { Tag: string hex }) return;
        _loading = true;
        HexBox.Text = hex;
        _loading = false;
        OnEdited();
    }

    private void HexBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading || !HexRx.IsMatch(HexBox.Text.Trim())) return;
        _loading = true;
        foreach (var s in _swatches)
            s.IsChecked = string.Equals((string)s.Tag, Hex(), StringComparison.OrdinalIgnoreCase);
        _loading = false;
        OnEdited();
    }

    private string Hex()
    {
        var t = HexBox.Text.Trim().ToUpperInvariant();
        return t.StartsWith('#') ? t : "#" + t;
    }

    /// <summary>Herhangi bir ayar değişti: önizlemeyi ve ekrandaki crosshair'i hemen güncelle.</summary>
    private void OnEdited()
    {
        if (!IsInitialized || _loading) return;
        var s = Settings.Current;
        s.Shape = ShapeDot.IsChecked == true ? CrosshairShape.Dot
                : ShapeCircle.IsChecked == true ? CrosshairShape.Circle
                : ShapeT.IsChecked == true ? CrosshairShape.T
                : CrosshairShape.Cross;
        if (HexRx.IsMatch(HexBox.Text.Trim())) s.Color = Hex();
        s.Size = (int)SizeSlider.Value;
        s.Thickness = (int)ThicknessSlider.Value;
        s.Gap = (int)GapSlider.Value;
        s.Opacity = (int)OpacitySlider.Value;
        s.Outline = OutlineToggle.IsChecked == true;
        s.OutlineThickness = (int)OutlineSlider.Value;
        s.CenterDot = CenterDotToggle.IsChecked == true;

        ShowValues();
        Preview.Refresh();
        CrosshairService.Redraw();
        MarkActive();
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void LoadControls(CrosshairSpec s)
    {
        _loading = true;
        try
        {
            ShapeCross.IsChecked = s.Shape == CrosshairShape.Cross;
            ShapeDot.IsChecked = s.Shape == CrosshairShape.Dot;
            ShapeCircle.IsChecked = s.Shape == CrosshairShape.Circle;
            ShapeT.IsChecked = s.Shape == CrosshairShape.T;
            HexBox.Text = s.Color;
            foreach (var sw in _swatches)
                sw.IsChecked = string.Equals((string)sw.Tag, s.Color, StringComparison.OrdinalIgnoreCase);
            SizeSlider.Value = s.Size;
            ThicknessSlider.Value = s.Thickness;
            GapSlider.Value = s.Gap;
            OpacitySlider.Value = s.Opacity;
            OutlineToggle.IsChecked = s.Outline;
            OutlineSlider.Value = s.OutlineThickness;
            CenterDotToggle.IsChecked = s.CenterDot;
        }
        finally { _loading = false; }
        ShowValues();
        MarkActive();
    }

    private void ShowValues()
    {
        var shape = Settings.Current.Shape;
        SizeLabel.Text = shape switch
        {
            CrosshairShape.Dot => "Boyut (çap)",
            CrosshairShape.Circle => "Boyut (yarıçap)",
            _ => "Boyut (uzunluk)",
        };
        SizeValue.Text = $"{SizeSlider.Value:0} px";
        ThicknessValue.Text = $"{ThicknessSlider.Value:0} px";
        GapValue.Text = $"{GapSlider.Value:0} px";
        OpacityValue.Text = $"%{OpacitySlider.Value:0}";
        OutlineValue.Text = $"{OutlineSlider.Value:0} px";

        // Bu şekilde işe yaramayan ayarları soluk göster
        bool lines = shape is CrosshairShape.Cross or CrosshairShape.T;
        GapSlider.IsEnabled = lines;
        ThicknessSlider.IsEnabled = shape != CrosshairShape.Dot;
        CenterDotToggle.IsEnabled = shape != CrosshairShape.Dot;
        OutlineSlider.IsEnabled = OutlineToggle.IsChecked == true;
        GapSlider.Opacity = GapSlider.IsEnabled ? 1 : 0.35;
        ThicknessSlider.Opacity = ThicknessSlider.IsEnabled ? 1 : 0.35;
        OutlineSlider.Opacity = OutlineSlider.IsEnabled ? 1 : 0.35;
        CenterDotToggle.Opacity = CenterDotToggle.IsEnabled ? 1 : 0.35;
    }

    // ----- Hazır / kayıtlı -----
    private void Tile_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not CrosshairItem item) return;
        Settings.Current = item.Spec.Clone();
        Preview.Spec = Settings.Current;
        LoadControls(Settings.Current);
        Preview.Refresh();
        CrosshairService.Redraw();
        SettingsService.Save();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        if (name.Length == 0)
        {
            MessageBox.Show("Crosshair'e bir isim ver.", App.Title);
            return;
        }
        var existing = Settings.Saved.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (existing != null &&
            MessageBox.Show($"\"{existing.Name}\" zaten var. Üzerine yazılsın mı?", App.Title, MessageBoxButton.YesNo)
            != MessageBoxResult.Yes)
            return;

        Settings.Current.Name = name;
        var copy = Settings.Current.Clone();
        if (existing != null) Settings.Saved[Settings.Saved.IndexOf(existing)] = copy;
        else Settings.Saved.Add(copy);
        SettingsService.Save();
        NameBox.Text = "";
        RefreshSaved();
    }

    private void DeleteSaved_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not CrosshairItem { CanDelete: true } item) return;
        if (MessageBox.Show($"\"{item.Name}\" silinsin mi?", App.Title, MessageBoxButton.YesNo) != MessageBoxResult.Yes)
            return;
        Settings.Saved.Remove(item.Spec);
        SettingsService.Save();
        RefreshSaved();
    }

    private void RefreshSaved()
    {
        _saved.Clear();
        _saved.AddRange(Settings.Saved.Select(s => new CrosshairItem(s, true)));
        SavedList.ItemsSource = null;
        SavedList.ItemsSource = _saved;
        SavedEmpty.Visibility = _saved.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        MarkActive();
    }

    /// <summary>Şu anki crosshair hangi karta eşitse onu "SEÇİLİ" göster.</summary>
    private void MarkActive()
    {
        var cur = Settings.Current;
        foreach (var i in _saved.Concat(_presets))
            i.IsActive = i.Spec.SameValues(cur);
    }
}
