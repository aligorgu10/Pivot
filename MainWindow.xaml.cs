using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameBooster.Services;
using GameBooster.Views;

namespace GameBooster;

public partial class MainWindow : Window
{
    /// <summary>Yan menü: grup → (sayfa anahtarı, simge, ad, simge kutusunun rengi). Vizor'daki NAV_GROUPS gibi.</summary>
    private static readonly (string Group, (string Key, string Icon, string Text, string Color)[] Items)[] NavGroups =
    {
        ("Oyun", new[]
        {
            ("GameMode", "", "Oyun Modu", "#ff9f0a"),
            ("Color", "", "Görüntü", "#0a84ff"),
            ("Crosshair", "", "Crosshair", "#ff453a"),
            ("Resolution", "", "Çözünürlük", "#bf5af2"),
            ("Voice", "", "Ses", "#30b0c7"),
        }),
        ("Kişisel", new[]
        {
            ("Profiles", "", "Profiller", "#ffb340"),
            ("Eye", "", "Göz koruma", "#30d158"),
        }),
        ("Pivot", new[]
        {
            ("Appearance", "", "Görünüm", "#ff375f"),
            ("Settings", "", "Ayarlar", "#8e8e93"),
            ("About", "\uE946", "Hakkında", "#0a84ff"),
        }),
    };

    // Her sayfa bir kez oluşturulur ve saklanır; sekmeler arasında gezinince ayarlar kaybolmaz.
    private readonly Dictionary<string, UserControl> _pages = new();
    private readonly Dictionary<string, RadioButton> _navItems = new();
    private readonly List<(TextBlock Header, List<RadioButton> Items)> _navRows = new();
    private readonly List<QuickRow> _quick = new();

    public MainWindow()
    {
        InitializeComponent();
        Title = App.Title;
        LogoImage.Source = LoadIcon(64);
        Topmost = SettingsService.Current.General.Topmost;

        BuildNav();
        BuildQuick();

        var last = SettingsService.Current.General.LastPage;
        Navigate(_navItems.ContainsKey(last) ? last : "GameMode");
    }

    /// <summary>Uygulama simgesinin istenen boyuttaki karesi (bulanık olmasın diye).</summary>
    public static ImageSource? LoadIcon(int size)
    {
        try
        {
            var dec = new IconBitmapDecoder(new Uri("pack://application:,,,/Assets/app.ico"),
                BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            return dec.Frames.OrderBy(f => Math.Abs(f.PixelWidth - size)).First();
        }
        catch { return null; }
    }

    // ===================== Yan menü =====================

    private void BuildNav()
    {
        foreach (var (group, items) in NavGroups)
        {
            var header = new TextBlock { Text = group, Style = (Style)FindResource("NavHeader") };
            NavPanel.Children.Add(header);
            var rows = new List<RadioButton>();
            foreach (var (key, icon, text, color) in items)
            {
                var tile = new Border
                {
                    Width = 24, Height = 24, CornerRadius = new CornerRadius(7),
                    Background = ThemeService.Brush(color),
                    Child = new TextBlock
                    {
                        Text = icon, FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 13,
                        Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                };
                var label = new TextBlock { Text = text, Margin = new Thickness(11, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center };
                var content = new StackPanel { Orientation = Orientation.Horizontal };
                content.Children.Add(tile);
                content.Children.Add(label);

                var rb = new RadioButton { Style = (Style)FindResource("NavButton"), Tag = key, Content = content, ToolTip = null };
                rb.Checked += (_, _) => ShowPage(key);
                NavPanel.Children.Add(rb);
                _navItems[key] = rb;
                rows.Add(rb);
            }
            _navRows.Add((header, rows));
        }
    }

    public void Navigate(string key)
    {
        if (_navItems.TryGetValue(key, out var rb))
        {
            if (rb.IsChecked == true) ShowPage(key);
            else rb.IsChecked = true;
        }
    }

    private void ShowPage(string key)
    {
        if (!_pages.TryGetValue(key, out var page))
        {
            page = key switch
            {
                "GameMode"   => new GameModeView(),
                "Resolution" => new ResolutionView(),
                "Color"      => new ColorView(),
                "Crosshair"  => new CrosshairView(),
                "Voice"      => new VoiceView(),
                "Eye"        => new EyeView(),
                "Profiles"   => new ProfilesView(),
                "Appearance" => new AppearanceView(),
                "Settings"   => new SettingsView(),
                "About"      => new AboutView(),
                _ => throw new ArgumentException($"Bilinmeyen sayfa: {key}")
            };
            _pages[key] = page;
        }
        ContentHost.Content = page;
        PageScroll.ScrollToTop();

        if (SettingsService.Current.General.LastPage != key)
        {
            SettingsService.Current.General.LastPage = key;
            try { SettingsService.Save(); } catch { }
        }
    }

    private static string NavText(RadioButton rb) =>
        ((rb.Content as StackPanel)?.Children[1] as TextBlock)?.Text ?? "";

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var q = SearchBox.Text.Trim();
        foreach (var (header, items) in _navRows)
        {
            int shown = 0;
            foreach (var it in items)
            {
                bool match = q.Length == 0 || NavText(it).Contains(q, StringComparison.CurrentCultureIgnoreCase);
                it.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
                if (match) shown++;
            }
            header.Visibility = shown > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void SearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) SearchBox.Text = "";
        if (e.Key != Key.Enter) return;
        var first = _navRows.SelectMany(r => r.Items).FirstOrDefault(i => i.Visibility == Visibility.Visible);
        if (first != null) first.IsChecked = true;
    }

    // ===================== Hızlı aç/kapat =====================

    private void BuildQuick()
    {
        _quick.Add(new QuickRow("Oyun Modu", null,
            () => App.Boost.IsActive,
            () => App.Boost.Busy ? "Bekle…" : App.Boost.IsActive ? "Açık" : "Kapalı",
            _ => App.Boost.Toggle()));
        _quick.Add(new QuickRow("Filtre", "filter",
            () => SettingsService.Current.Color.FilterOn,
            () => SettingsService.Current.Color.FilterOn
                ? SettingsService.Current.Color.AppliedName ?? (SettingsService.Current.Color.Applied == null ? "NVIDIA ayarların" : "Kendi ayarın")
                : "Kapalı",
            on => ColorService.SetFilter(on)));
        _quick.Add(new QuickRow("Crosshair", "crosshair",
            () => CrosshairService.Settings.Enabled,
            () => !CrosshairService.Settings.Enabled ? "Kapalı"
                : CrosshairService.ValorantRunning ? "Valorant'ta gizli" : CrosshairService.Settings.Current.Name,
            on => CrosshairService.SetEnabled(on)));
        _quick.Add(new QuickRow("Göz koruma", "eye",
            () => SettingsService.Current.Eye.Enabled,
            () => SettingsService.Current.Eye.Enabled ? $"Güç %{SettingsService.Current.Eye.Strength}" : "Kapalı",
            on => ColorService.SetEye(on)));

        foreach (var q in _quick) QuickPanel.Children.Add(q.Root);

        App.Boost.Changed += RefreshQuick;
        ColorService.Changed += () => Dispatcher.BeginInvoke(RefreshQuick);
        CrosshairService.StateChanged += () => Dispatcher.BeginInvoke(RefreshQuick);
        HotkeyService.Changed += () => Dispatcher.BeginInvoke(RefreshQuick);
        RefreshQuick();
    }

    private void RefreshQuick()
    {
        foreach (var q in _quick) q.Refresh();
    }

    /// <summary>Yan menünün altındaki bir satır: ad, durum, kısayol rozeti, anahtar.</summary>
    private sealed class QuickRow
    {
        public Grid Root { get; } = new() { Margin = new Thickness(0, 7, 0, 0) };
        private readonly TextBlock _sub = new() { FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly TextBlock _key = new() { FontSize = 10.5, FontWeight = FontWeights.SemiBold };
        private readonly Border _badge;
        private readonly CheckBox _switch;
        private readonly string? _hotkeyId;
        private readonly Func<bool> _get;
        private readonly Func<string> _status;

        public QuickRow(string title, string? hotkeyId, Func<bool> get, Func<string> status, Action<bool> set)
        {
            _hotkeyId = hotkeyId;
            _get = get;
            _status = status;

            Root.ColumnDefinitions.Add(new ColumnDefinition());
            Root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var text = new StackPanel();
            var t = new TextBlock { Text = title, FontSize = 13 };
            t.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            text.Children.Add(t);
            text.Children.Add(_sub);
            Root.Children.Add(text);

            _key.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            _badge = new Border { Child = _key, Margin = new Thickness(6, 0, 10, 0) };
            _badge.SetResourceReference(FrameworkElement.StyleProperty, "KeyBadge");
            Grid.SetColumn(_badge, 1);
            Root.Children.Add(_badge);

            _switch = new CheckBox { VerticalAlignment = VerticalAlignment.Center };
            _switch.SetResourceReference(FrameworkElement.StyleProperty, "ToggleSwitch");
            _switch.Click += (_, _) => set(_switch.IsChecked == true);
            Grid.SetColumn(_switch, 2);
            Root.Children.Add(_switch);
        }

        public void Refresh()
        {
            bool on = _get();
            _switch.IsChecked = on;
            _sub.Text = _status();
            _sub.SetResourceReference(TextBlock.ForegroundProperty, on ? "AccentBrush" : "TextDimBrush");
            if (_hotkeyId == null)
            {
                _badge.Visibility = Visibility.Collapsed;
                return;
            }
            _key.Text = HotkeyService.KeysOf(_hotkeyId);
            _badge.Visibility = _key.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            _badge.ToolTip = HotkeyService.Suspended ? "Valorant açıkken kısayollar çalışmaz (tuş oyuna gider)" : "Kısayol";
            _badge.Opacity = HotkeyService.Suspended ? 0.45 : 1;
        }
    }

    // ----- Windows başlık çubuğunu koyu/açık yap -----
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_CAPTION_COLOR = 35;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        SetDarkTitleBar(ThemeService.Current.Dark);
    }

    public void SetDarkTitleBar(bool dark)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        int value = dark ? 1 : 0;
        DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref value, sizeof(int));
        // Başlık çubuğu yan menüyle aynı renkte olsun (Windows 11)
        if (TryFindResource("SidebarBrush") is SolidColorBrush b)
        {
            int bgr = b.Color.R | (b.Color.G << 8) | (b.Color.B << 16);
            DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref bgr, sizeof(int));
        }
    }
}
