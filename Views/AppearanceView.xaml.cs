using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GameBooster.Services;

namespace GameBooster.Views;

public partial class AppearanceView : UserControl
{
    private readonly List<(string Key, Border Card, Border Check)> _cards = new();

    public AppearanceView()
    {
        InitializeComponent();
        foreach (var t in ThemeService.Themes)
            (t.Winter ? WinterPanel : t.Dark ? DarkPanel : LightPanel).Children.Add(MakeCard(t));
        Refresh();

        var g = SettingsService.Current.General;
        _loading = true;
        SnowBox.IsChecked = g.Snow;
        (g.SnowAmount switch { 1 => Amount1, 3 => Amount3, _ => Amount2 }).IsChecked = true;
        _loading = false;
        AmountRow.IsEnabled = g.Snow;
        AmountRow.Opacity = g.Snow ? 1 : 0.45;
#pragma warning disable CS0162
        if (SnowLayer.Forced)
        {
            // Zorunlu kar: aç/kapa düğmesi gizli, yoğunluk her zaman seçilebilir
            SnowBox.Visibility = Visibility.Collapsed;
            AmountRow.IsEnabled = true;
            AmountRow.Opacity = 1;
        }
#pragma warning restore CS0162
    }

    private bool _loading;

    private static void ApplySnow()
    {
        SettingsService.Save();
        foreach (Window w in Application.Current.Windows)
            if (w is MainWindow mw) mw.Snow.Update();
    }

    private void SetSnow(bool on)
    {
        SettingsService.Current.General.Snow = on;
        SnowBox.IsChecked = on;
        AmountRow.IsEnabled = on;
        AmountRow.Opacity = on ? 1 : 0.45;
        ApplySnow();
    }

    private void Snow_Click(object sender, RoutedEventArgs e) => SetSnow(SnowBox.IsChecked == true);

    private void Amount_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not RadioButton { Tag: string tag }) return;
        SettingsService.Current.General.SnowAmount = int.Parse(tag);
        ApplySnow();
    }

    /// <summary>Temanın küçük önizlemesi: yan menü, sayfa, kart ve vurgu renginde bir düğme.</summary>
    private FrameworkElement MakeCard(ThemeService.Theme t)
    {
        var p = ThemeService.Palette(t);
        SolidColorBrush B(string role) => ThemeService.Brush(p[role]);

        var preview = new Grid { Height = 78 };
        preview.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
        preview.ColumnDefinitions.Add(new ColumnDefinition());

        var side = new Border { Background = B("SIDE"), CornerRadius = new CornerRadius(8, 0, 0, 8) };
        var sideItems = new StackPanel { Margin = new Thickness(7, 10, 7, 0) };
        sideItems.Children.Add(new Border { Height = 7, CornerRadius = new CornerRadius(3), Background = B("ACC") });
        for (int i = 0; i < 3; i++)
            sideItems.Children.Add(new Border { Height = 5, CornerRadius = new CornerRadius(2), Background = B("HOVER2"), Margin = new Thickness(0, 6, 6, 0) });
        side.Child = sideItems;
        preview.Children.Add(side);

        var page = new Border { Background = B("BG"), CornerRadius = new CornerRadius(0, 8, 8, 0), Padding = new Thickness(9) };
        var panel = new Border { Background = B("PANEL"), CornerRadius = new CornerRadius(6), Padding = new Thickness(8) };
        var lines = new StackPanel();
        lines.Children.Add(new Border { Height = 5, Width = 54, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(2), Background = B("FG") });
        lines.Children.Add(new Border { Height = 4, Width = 80, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(2), Background = B("DIM"), Margin = new Thickness(0, 6, 0, 0) });
        lines.Children.Add(new Border { Height = 12, Width = 40, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(4), Background = B("ACC"), Margin = new Thickness(0, 9, 0, 0) });
        panel.Child = lines;
        page.Child = panel;
        Grid.SetColumn(page, 1);
        preview.Children.Add(page);

        var check = new Border
        {
            Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = B("ACC"),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 6, 0),
            Child = new TextBlock
            {
                Text = "", FontSize = 10, Foreground = B("ACC_TXT"), FontFamily = (FontFamily)FindResource("IconFont"),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        Grid.SetColumnSpan(check, 2);
        preview.Children.Add(check);

        var name = new TextBlock { Text = t.Name, FontSize = 13, Margin = new Thickness(2, 8, 0, 0) };
        name.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

        var body = new StackPanel();
        body.Children.Add(preview);
        body.Children.Add(name);

        var card = new Border
        {
            Width = 172, Padding = new Thickness(6), Margin = new Thickness(0, 0, 12, 12),
            CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(2), Child = body,
            Cursor = System.Windows.Input.Cursors.Hand, Background = Brushes.Transparent,
        };
        card.MouseLeftButtonUp += (_, _) =>
        {
            SettingsService.Current.General.Theme = t.Key;
            SettingsService.Save();
            ThemeService.Apply(t.Key);
            Refresh();
            if (t.Winter && !SettingsService.Current.General.Snow) SetSnow(true);
        };
        card.MouseEnter += (_, _) => { if (ThemeService.Current.Key != t.Key) card.SetResourceReference(Border.BorderBrushProperty, "TextDimBrush"); };
        card.MouseLeave += (_, _) => Refresh();
        _cards.Add((t.Key, card, check));
        return card;
    }

    private void Refresh()
    {
        foreach (var (key, card, check) in _cards)
        {
            bool sel = key == ThemeService.Current.Key;
            if (sel) card.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
            else card.BorderBrush = Brushes.Transparent;
            check.Visibility = sel ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
