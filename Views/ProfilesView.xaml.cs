using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GameBooster.Models;
using GameBooster.Services;

namespace GameBooster.Views;

public partial class ProfilesView : UserControl
{
    /// <summary>"Neler kaydedilsin" satırları: anahtar, başlık, şu anki değer, varsayılan seçili mi.</summary>
    private readonly List<(string Key, CheckBox Box, TextBlock Value)> _includes = new();

    public ProfilesView()
    {
        InitializeComponent();
        AddInclude("color", "Görüntü", true);
        AddInclude("eye", "Göz koruma", true);
        AddInclude("crosshair", "Crosshair", true);
        AddInclude("voice", "Ses efekti", true);
        AddInclude("boost", "Oyun Modu", true);
        AddInclude("resolution", "Çözünürlük", false);

        RefreshList();
        Loaded += (_, _) => { RefreshIncludes(); RefreshList(); };
        ProfileService.Changed += () => Dispatcher.BeginInvoke(RefreshList);
    }

    // ===================== Yeni profil =====================

    private void AddInclude(string key, string title, bool on)
    {
        var box = new CheckBox { IsChecked = on, Margin = new Thickness(0, 8, 0, 0) };
        box.SetResourceReference(StyleProperty, "CheckBoxDark");
        var t = new TextBlock { Text = title, FontSize = 13, Width = 120 };
        var v = new TextBlock { FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis };
        v.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(t);
        row.Children.Add(v);
        box.Content = row;
        IncludePanel.Children.Add(box);
        _includes.Add((key, box, v));
    }

    private bool Inc(string key) => _includes.First(i => i.Key == key).Box.IsChecked == true;

    /// <summary>Her satırın yanında şu anki değeri gösterir (ne kaydedileceği görünsün).</summary>
    private void RefreshIncludes()
    {
        var now = ProfileService.Capture("");
        foreach (var (key, _, value) in _includes)
        {
            value.Text = key switch
            {
                "color" => now.FilterOn ? now.ColorName ?? (now.Color == null ? "NVIDIA ayarların" : "Kendi ayarın") : "Filtre kapalı",
                "eye" => now.EyeOn ? $"Açık · güç %{now.EyeStrength}" : "Kapalı",
                "crosshair" => now.CrosshairOn ? $"Açık · {now.Crosshair?.Name}" : $"Kapalı · {now.Crosshair?.Name}",
                "voice" => $"{(now.VoiceOn ? "Açık" : "Kapalı")} · cızırtı %{now.Crackle}, bas %{now.Bass}",
                "boost" => now.BoostOn ? "Açık" : "Kapalı",
                "resolution" => now.Resolution is { } r ? $"{r.Width}×{r.Height} · {r.Hz} Hz" + (r.Stretch ? "" : " (siyah boşluk)") : "okunamadı",
                _ => "",
            };
        }
    }

    private void NameBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Save();
    }

    private void Save_Click(object sender, RoutedEventArgs e) => Save();

    private void Save()
    {
        var name = NameBox.Text.Trim();
        if (name.Length == 0) name = $"Profil {ProfileService.Settings.Items.Count + 1}";
        if (_includes.All(i => i.Box.IsChecked != true))
        {
            ShowSaveStatus("Kaydedilecek en az bir bölüm seç.");
            return;
        }
        var existing = ProfileService.Settings.Items.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (existing != null &&
            MessageBox.Show($"\"{existing.Name}\" zaten var. Üzerine yazılsın mı?", App.Title, MessageBoxButton.YesNo) != MessageBoxResult.Yes)
            return;

        var p = ProfileService.Capture(existing?.Name ?? name);
        SetIncludes(p);
        ProfileService.Save(p);
        NameBox.Text = "";
        ShowSaveStatus($"✓  \"{p.Name}\" profili kaydedildi.");
    }

    private void SetIncludes(SetupProfile p)
    {
        p.IncludeColor = Inc("color");
        p.IncludeEye = Inc("eye");
        p.IncludeCrosshair = Inc("crosshair");
        p.IncludeVoice = Inc("voice");
        p.IncludeBoost = Inc("boost");
        p.IncludeResolution = Inc("resolution");
    }

    private void ShowSaveStatus(string text)
    {
        SaveStatus.Text = text;
        SaveStatus.Visibility = Visibility.Visible;
    }

    // ===================== Kayıtlı profiller =====================

    private void RefreshList()
    {
        ListPanel.Children.Clear();
        var items = ProfileService.Settings.Items;
        EmptyText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        for (int i = 0; i < items.Count; i++)
            ListPanel.Children.Add(MakeRow(items[i], i > 0));
    }

    private FrameworkElement MakeRow(SetupProfile p, bool divider)
    {
        bool active = ProfileService.Settings.Active == p.Name;
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // Sol: baş harfli renkli kutu
        var tile = new Border
        {
            Width = 40, Height = 40, CornerRadius = new CornerRadius(10), VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = p.Name.Length > 0 ? p.Name[..1].ToUpper() : "?", FontSize = 17, FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        tile.SetResourceReference(Border.BackgroundProperty, active ? "AccentBrush" : "SelectedBrush");
        ((TextBlock)tile.Child).SetResourceReference(TextBlock.ForegroundProperty, active ? "AccentTextBrush" : "TextBrush");
        grid.Children.Add(tile);

        // Orta: ad, "ŞU AN" rozeti, özet
        var text = new StackPanel { Margin = new Thickness(14, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
        var head = new StackPanel { Orientation = Orientation.Horizontal };
        var name = new TextBlock { Text = p.Name, FontSize = 14.5, FontWeight = FontWeights.SemiBold };
        name.SetResourceReference(TextBlock.ForegroundProperty, "TitleBrush");
        head.Children.Add(name);
        if (active)
        {
            var badge = new Border { CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            badge.SetResourceReference(Border.BackgroundProperty, "SuccessBrush");
            badge.Child = new TextBlock { Text = "SON YÜKLENEN", FontSize = 9.5, FontWeight = FontWeights.Bold, Foreground = ThemeService.Brush("#0f1115") };
            head.Children.Add(badge);
        }
        text.Children.Add(head);
        var sum = new TextBlock { Text = ProfileService.Summary(p), FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) };
        sum.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        text.Children.Add(sum);
        var date = new TextBlock { Text = "Kaydedildi: " + p.Saved.ToString("d MMMM yyyy HH:mm"), FontSize = 11, Margin = new Thickness(0, 2, 0, 0) };
        date.SetResourceReference(TextBlock.ForegroundProperty, "TextDimBrush");
        text.Children.Add(date);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        // Sağ: Yükle, Güncelle, Sil
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var load = new Button { Content = "Yükle", FontSize = 13, Padding = new Thickness(20, 7, 20, 7), IsEnabled = !ProfileService.Busy };
        load.SetResourceReference(StyleProperty, "AccentButton");
        load.Click += async (_, _) => await Load(p);
        var update = new Button { Content = "Güncelle", Margin = new Thickness(8, 0, 0, 0), ToolTip = "Şu anki ayarları bu profilin üzerine kaydet" };
        update.SetResourceReference(StyleProperty, "SecondaryButton");
        update.Click += (_, _) => UpdateProfile(p);
        var del = new Button { Content = "Sil", Margin = new Thickness(8, 0, 0, 0), MinWidth = 64 };
        del.SetResourceReference(StyleProperty, "SecondaryButton");
        del.Click += (_, _) => Delete(p, del);
        var share = new Button { Content = "Paylaş", Margin = new Thickness(8, 0, 0, 0), ToolTip = "Arkadaşına gönderebileceğin bir kod kopyalar" };
        share.SetResourceReference(StyleProperty, "SecondaryButton");
        share.Click += (_, _) => Share(p);
        buttons.Children.Add(load);
        buttons.Children.Add(update);
        buttons.Children.Add(share);
        buttons.Children.Add(del);
        Grid.SetColumn(buttons, 2);
        grid.Children.Add(buttons);

        var row = new Border { Padding = new Thickness(0, 12, 0, 12), Child = grid };
        if (divider)
        {
            row.BorderThickness = new Thickness(0, 1, 0, 0);
            row.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
        }
        return row;
    }

    private async Task Load(SetupProfile p)
    {
        LogText.Text = $"\"{p.Name}\" yükleniyor…";
        LogBox.Visibility = Visibility.Visible;
        var log = await ProfileService.ApplyAsync(p, Window.GetWindow(this));
        LogText.Text = $"\"{p.Name}\" yüklendi:\n" + string.Join("\n", log);
        RefreshIncludes();
    }

    private void UpdateProfile(SetupProfile old)
    {
        if (MessageBox.Show($"\"{old.Name}\" şu anki ayarlarla güncellensin mi?", App.Title, MessageBoxButton.YesNo) != MessageBoxResult.Yes)
            return;
        var p = ProfileService.Capture(old.Name);
        // Hangi bölümlerin kaydedileceği eskisi gibi kalsın
        p.IncludeColor = old.IncludeColor;
        p.IncludeEye = old.IncludeEye;
        p.IncludeCrosshair = old.IncludeCrosshair;
        p.IncludeVoice = old.IncludeVoice;
        p.IncludeBoost = old.IncludeBoost;
        p.IncludeResolution = old.IncludeResolution;
        ProfileService.Save(p);
    }

    // ===================== Paylaşım kodu =====================

    private static void Share(SetupProfile p)
    {
        try
        {
            Clipboard.SetText(ProfileService.ToCode(p));
            ToastService.Show("Kod kopyalandı", $"\"{p.Name}\" profilinin kodunu arkadaşına yapıştır (Discord vb.).", ToastService.Kind.Success);
        }
        catch (Exception ex)
        {
            ToastService.Show("Kopyalanamadı", ex.Message, ToastService.Kind.Error);
        }
    }

    private void CodeBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Import();
    }

    private void Import_Click(object sender, RoutedEventArgs e) => Import();

    private void Import()
    {
        var p = ProfileService.FromCode(CodeBox.Text);
        if (p == null)
        {
            ToastService.Show("Kod geçersiz", "Kodun tamamını (PIVOT1: ile başlayan) kopyaladığından emin ol.", ToastService.Kind.Warning);
            return;
        }
        // Aynı isim varsa sonuna sayı ekle (kendi profilinin üzerine yazmasın)
        var baseName = p.Name;
        for (int i = 2; ProfileService.Settings.Items.Any(x => x.Name.Equals(p.Name, StringComparison.OrdinalIgnoreCase)); i++)
            p.Name = $"{baseName} ({i})";
        var keepActive = ProfileService.Settings.Active;
        ProfileService.Save(p);
        ProfileService.Settings.Active = keepActive; // eklenen profil henüz yüklenmedi
        SettingsService.Save();
        CodeBox.Text = "";
        RefreshList();
        ToastService.Show($"\"{p.Name}\" eklendi", "Listeden \"Yükle\" ile kullanabilirsin.", ToastService.Kind.Success);
    }

    /// <summary>Vizor'daki gibi: ilk tık "Emin misin?" diye sorar, 3 sn içinde ikinci tık siler.</summary>
    private void Delete(SetupProfile p, Button b)
    {
        if (b.Content as string != "Emin misin?")
        {
            b.Content = "Emin misin?";
            b.SetResourceReference(ForegroundProperty, "DangerBrush");
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            t.Tick += (_, _) =>
            {
                t.Stop();
                b.Content = "Sil";
                b.SetResourceReference(ForegroundProperty, "TextBrush");
            };
            t.Start();
            return;
        }
        ProfileService.Delete(p.Name);
    }
}
