using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GameBooster.Models;
using GameBooster.Services;

namespace GameBooster.Views;

public partial class GamesView : UserControl
{
    private static GameRulesSettings S => GameWatcher.Settings;

    public GamesView()
    {
        InitializeComponent();
        EnabledBox.IsChecked = S.Enabled;
        RevertBox.IsChecked = S.RevertOnExit;
        Loaded += (_, _) => Refresh();
        GameWatcher.Changed += () => Dispatcher.BeginInvoke(Refresh);
        ProfileService.Changed += () => Dispatcher.BeginInvoke(Refresh);
    }

    private void Enabled_Click(object sender, RoutedEventArgs e)
    {
        S.Enabled = EnabledBox.IsChecked == true;
        SettingsService.Save();
    }

    private void Revert_Click(object sender, RoutedEventArgs e)
    {
        S.RevertOnExit = RevertBox.IsChecked == true;
        SettingsService.Save();
    }

    private void GoProfiles_Click(object sender, RoutedEventArgs e) => (Window.GetWindow(this) as MainWindow)?.Navigate("Profiles");

    private void Refresh()
    {
        NoProfiles.Visibility = ProfileService.Settings.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Visibility = S.Rules.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RulePanel.Children.Clear();
        for (int i = 0; i < S.Rules.Count; i++)
            RulePanel.Children.Add(MakeRow(S.Rules[i], i > 0));

        KnownPanel.Children.Clear();
        foreach (var g in GameCatalog.Known)
        {
            bool added = S.Rules.Any(r => r.Processes.Any(p => g.Processes.Contains(p, StringComparer.OrdinalIgnoreCase)));
            KnownPanel.Children.Add(MakeChip(g, added));
        }
    }

    private static (string Icon, string Color) Look(GameRule r)
    {
        var k = GameCatalog.Known.FirstOrDefault(g => g.Processes.Any(p => r.Processes.Contains(p, StringComparer.OrdinalIgnoreCase)));
        if (k != null) return (k.Icon, k.Color);
        var initials = string.Concat(r.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => char.ToUpperInvariant(w[0])));
        return (initials.Length > 0 ? initials : "?", "#636366");
    }

    private static Border Badge(string icon, string color, double size)
    {
        return new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 4), Background = ThemeService.Brush(color),
            Child = new TextBlock
            {
                Text = icon, FontSize = icon.Length > 2 ? size * 0.3 : size * 0.38, FontWeight = FontWeights.Bold, Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
    }

    private FrameworkElement MakeRow(GameRule r, bool divider)
    {
        bool running = GameWatcher.Active == r;
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var (icon, color) = Look(r);
        var badge = Badge(icon, color, 42);
        badge.VerticalAlignment = VerticalAlignment.Center;
        badge.Opacity = r.Enabled ? 1 : 0.45;
        grid.Children.Add(badge);

        var text = new StackPanel { Margin = new Thickness(14, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
        var head = new StackPanel { Orientation = Orientation.Horizontal };
        var name = new TextBlock { Text = r.Name, FontSize = 14.5, FontWeight = FontWeights.SemiBold };
        name.SetResourceReference(TextBlock.ForegroundProperty, "TitleBrush");
        head.Children.Add(name);
        if (running)
        {
            var live = new Border { CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            live.SetResourceReference(Border.BackgroundProperty, "SuccessBrush");
            live.Child = new TextBlock { Text = "ŞU AN AÇIK", FontSize = 9.5, FontWeight = FontWeights.Bold, Foreground = ThemeService.Brush("#0f1115") };
            head.Children.Add(live);
        }
        text.Children.Add(head);
        var proc = new TextBlock { Text = string.Join(", ", r.Processes.Select(p => p + ".exe")), FontSize = 11.5, Margin = new Thickness(0, 3, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        proc.SetResourceReference(TextBlock.ForegroundProperty, "TextDimBrush");
        text.Children.Add(proc);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        // Sağ: profil seçimi, aç/kapa, sil
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var label = new TextBlock { Text = "Profil", FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        label.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        right.Children.Add(label);
        var combo = new ComboBox { Width = 190, Height = 36 };
        combo.SetResourceReference(StyleProperty, "DarkCombo");
        combo.Items.Add("— Seçilmedi —");
        foreach (var p in ProfileService.Settings.Items) combo.Items.Add(p.Name);
        combo.SelectedItem = r.Profile != null && ProfileService.Settings.Items.Any(p => p.Name == r.Profile) ? r.Profile : "— Seçilmedi —";
        combo.SelectionChanged += (_, _) =>
        {
            r.Profile = combo.SelectedIndex <= 0 ? null : combo.SelectedItem as string;
            SettingsService.Save();
        };
        right.Children.Add(combo);

        var toggle = new CheckBox { IsChecked = r.Enabled, Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Bu oyun için otomatik profil" };
        toggle.SetResourceReference(StyleProperty, "ToggleSwitch");
        toggle.Click += (_, _) =>
        {
            r.Enabled = toggle.IsChecked == true;
            SettingsService.Save();
            badge.Opacity = r.Enabled ? 1 : 0.45;
        };
        right.Children.Add(toggle);

        var del = new Button { Content = "", Margin = new Thickness(10, 0, 0, 0), Width = 32, Height = 32, ToolTip = "Listeden kaldır" };
        del.SetResourceReference(StyleProperty, "IconButton");
        del.Click += (_, _) =>
        {
            S.Rules.Remove(r);
            SettingsService.Save();
            Refresh();
        };
        right.Children.Add(del);
        Grid.SetColumn(right, 2);
        grid.Children.Add(right);

        var row = new Border { Padding = new Thickness(0, 12, 0, 12), Child = grid };
        if (divider)
        {
            row.BorderThickness = new Thickness(0, 1, 0, 0);
            row.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
        }
        return row;
    }

    private Button MakeChip(GameCatalog.KnownGame g, bool added)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(Badge(g.Icon, g.Color, 26));
        var t = new TextBlock { Text = g.Name, FontSize = 13, Margin = new Thickness(10, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
        t.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        content.Children.Add(t);
        var mark = new TextBlock { Text = added ? "" : "", FontSize = 11, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        mark.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
        mark.SetResourceReference(TextBlock.ForegroundProperty, added ? "SuccessBrush" : "TextMutedBrush");
        content.Children.Add(mark);

        var b = new Button { Content = content, Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(6, 6, 12, 6), IsEnabled = !added, ToolTip = added ? "Zaten ekli" : $"{g.Name} ekle" };
        b.SetResourceReference(StyleProperty, "SecondaryButton");
        b.Click += (_, _) => AddRule(g.Name, g.Processes);
        return b;
    }

    private void AddRule(string name, IEnumerable<string> processes)
    {
        var procs = processes.Select(GameWatcher.CleanProcessName).Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (procs.Count == 0) return;
        if (S.Rules.Any(r => r.Processes.Intersect(procs, StringComparer.OrdinalIgnoreCase).Any()))
        {
            ShowStatus("Bu oyun zaten listede.");
            return;
        }
        S.Rules.Add(new GameRule
        {
            Name = name,
            Processes = procs,
            Profile = ProfileService.Settings.Active ?? ProfileService.Settings.Items.FirstOrDefault()?.Name,
        });
        SettingsService.Save();
        Refresh();
        ToastService.Show($"{name} eklendi", "Sağdaki listeden hangi profilin yükleneceğini seç.", ToastService.Kind.Success);
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        // Sadece dosya ADI alınır; dosya açılmaz, çalıştırılmaz
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Oyun (*.exe)|*.exe", Title = "Oyunun .exe dosyasını seç" };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        CustomExe.Text = System.IO.Path.GetFileName(dlg.FileName);
        if (CustomName.Text.Trim().Length == 0)
            CustomName.Text = System.IO.Path.GetFileNameWithoutExtension(dlg.FileName);
    }

    private void AddCustom()
    {
        var exe = GameWatcher.CleanProcessName(CustomExe.Text);
        if (exe.Length == 0)
        {
            ShowStatus("Önce oyunun .exe adını yaz ya da Gözat ile seç.");
            return;
        }
        var name = CustomName.Text.Trim();
        AddRule(name.Length > 0 ? name : exe, new[] { exe });
        CustomExe.Text = "";
        CustomName.Text = "";
        AddStatus.Visibility = Visibility.Collapsed;
    }

    private void AddCustom_Click(object sender, RoutedEventArgs e) => AddCustom();

    private void CustomExe_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) AddCustom();
    }

    private void ShowStatus(string text)
    {
        AddStatus.Text = text;
        AddStatus.Visibility = Visibility.Visible;
    }
}
