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
        ("Araçlar", new[]
        {
            ("Games", "", "Oyunlar", "#5e5ce6"),
            ("Input", "", "Fare ve klavye", "#64d2ff"),
            ("Network", "", "Ağ testi", "#34c759"),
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
    private readonly List<QuickTile> _quick = new();

    public MainWindow()
    {
        InitializeComponent();
        Title = App.Title;
        LogoImage.Source = LoadIcon(64);
        Topmost = SettingsService.Current.General.Topmost;

        // Küçük ekranlarda pencere ekrandan taşmasın
        var work = SystemParameters.WorkArea;
        if (Height > work.Height - 20) Height = Math.Max(MinHeight, work.Height - 20);
        if (Width > work.Width - 20) Width = Math.Max(MinWidth, work.Width - 20);

        BuildNav();
        BuildQuick();

        ToastService.Requested += ShowToast;
        UpdateService.Changed += () => Dispatcher.BeginInvoke(RefreshUpdateBar);
        RefreshUpdateBar();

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
                "Games"      => new GamesView(),
                "Input"      => new InputView(),
                "Network"    => new NetworkView(),
                "Appearance" => new AppearanceView(),
                "Settings"   => new SettingsView(),
                "About"      => new AboutView(),
                _ => throw new ArgumentException($"Bilinmeyen sayfa: {key}")
            };
            _pages[key] = page;
        }
        bool changed = ContentHost.Content != page;
        ContentHost.Content = page;
        PageScroll.ScrollToTop();
        if (changed) AnimatePageIn();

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
        _quick.Add(new QuickTile("Oyun Modu", "", null,
            () => App.Boost.IsActive,
            () => App.Boost.Busy ? "Bekle…" : App.Boost.IsActive ? "Açık" : "Kapalı",
            _ => App.Boost.Toggle()));
        _quick.Add(new QuickTile("Filtre", "", "filter",
            () => SettingsService.Current.Color.FilterOn,
            () => SettingsService.Current.Color.FilterOn
                ? SettingsService.Current.Color.AppliedName ?? (SettingsService.Current.Color.Applied == null ? "NVIDIA" : "Kendi ayarın")
                : "Kapalı",
            on => ColorService.SetFilter(on)));
        _quick.Add(new QuickTile("Crosshair", "", "crosshair",
            () => CrosshairService.Settings.Enabled,
            () => !CrosshairService.Settings.Enabled ? "Kapalı"
                : CrosshairService.ValorantRunning ? "Valorant'ta gizli" : CrosshairService.Settings.Current.Name,
            on => CrosshairService.SetEnabled(on)));
        _quick.Add(new QuickTile("Göz koruma", "", "eye",
            () => SettingsService.Current.Eye.Enabled,
            () => SettingsService.Current.Eye.Enabled ? $"%{SettingsService.Current.Eye.Strength}" : "Kapalı",
            on => ColorService.SetEye(on)));

        for (int i = 0; i < _quick.Count; i++)
        {
            _quick[i].Root.Margin = new Thickness(i % 2 == 0 ? 0 : 3, i < 2 ? 0 : 6, i % 2 == 0 ? 3 : 0, 0);
            QuickPanel.Children.Add(_quick[i].Root);
        }

        App.Boost.Changed += RefreshQuick;
        ColorService.Changed += () => Dispatcher.BeginInvoke(RefreshQuick);
        CrosshairService.StateChanged += () => Dispatcher.BeginInvoke(RefreshQuick);
        HotkeyService.Changed += () => Dispatcher.BeginInvoke(RefreshQuick);
        GameWatcher.Changed += () => Dispatcher.BeginInvoke(RefreshQuick);
        RefreshQuick();
    }

    private void RefreshQuick()
    {
        foreach (var q in _quick) q.Refresh();
        if (GameWatcher.Active is { } g)
        {
            GameStatus.Text = "● " + g.Name;
            GameStatus.ToolTip = $"{g.Name} açık · \"{g.Profile}\" profili yüklü";
            GameStatus.Visibility = Visibility.Visible;
        }
        else GameStatus.Visibility = Visibility.Collapsed;
    }

    /// <summary>Yan menünün altındaki kutucuk: simge, ad, durum. Tıklayınca açılır/kapanır; açıkken vurgu renginde.</summary>
    private sealed class QuickTile
    {
        public Button Root { get; }
        private readonly Border _bd = new() { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Padding = new Thickness(10, 6, 8, 6) };
        private readonly Border _dot = new() { Width = 16, Height = 16, CornerRadius = new CornerRadius(4) };
        private readonly TextBlock _glyph = new() { FontSize = 9, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock _title = new() { FontSize = 12, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly TextBlock _sub = new() { FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) };
        private readonly string? _hotkeyId;
        private readonly string _name;
        private readonly Func<bool> _get;
        private readonly Func<string> _status;

        public QuickTile(string title, string icon, string? hotkeyId, Func<bool> get, Func<string> status, Action<bool> set)
        {
            _hotkeyId = hotkeyId;
            _name = title;
            _get = get;
            _status = status;

            _glyph.Text = icon;
            _glyph.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
            _dot.Child = _glyph;
            _title.Text = title;

            // Üstte ad (bütün genişlik), altta küçük simge + durum: dar sütunda yazı kesilmesin
            var line = new DockPanel { Margin = new Thickness(0, 3, 0, 0) };
            _dot.Margin = new Thickness(0, 0, 5, 0);
            DockPanel.SetDock(_dot, Dock.Left);
            line.Children.Add(_dot);
            _sub.Margin = new Thickness(0);
            _sub.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(_sub);
            var text = new StackPanel();
            text.Children.Add(_title);
            text.Children.Add(line);
            _bd.Child = text;

            Root = new Button
            {
                Content = _bd, Cursor = Cursors.Hand, FocusVisualStyle = null, Uid = "nosound",
                Template = new ControlTemplate(typeof(Button)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) },
            };
            // Sesi özelliğin kendisi çalar (açma/kapama), düğme ayrıca "tık" çıkarmasın
            Root.Click += (_, _) => set(!_get());
            Root.MouseEnter += (_, _) => Paint();
            Root.MouseLeave += (_, _) => Paint();
        }

        public void Refresh()
        {
            _sub.Text = _status();
            var keys = _hotkeyId == null ? "" : HotkeyService.KeysOf(_hotkeyId);
            Root.ToolTip = $"{_name}: {_sub.Text}" + (keys.Length > 0
                ? HotkeyService.Suspended ? $"\nKısayol {keys} (Valorant açıkken beklemede)" : $"\nKısayol: {keys}"
                : "");
            Paint();
        }

        private void Paint()
        {
            bool on = _get();
            _bd.SetResourceReference(Border.BackgroundProperty, on ? "AccentSoftBrush" : Root.IsMouseOver ? "SidebarHoverBrush" : "SidebarBrush");
            _bd.SetResourceReference(Border.BorderBrushProperty, on ? "AccentBrush" : "CardBorderBrush");
            _dot.SetResourceReference(Border.BackgroundProperty, on ? "AccentBrush" : "HoverBrush");
            _glyph.SetResourceReference(TextBlock.ForegroundProperty, on ? "AccentTextBrush" : "TextMutedBrush");
            _title.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            _sub.SetResourceReference(TextBlock.ForegroundProperty, on ? "AccentBrush" : "TextDimBrush");
        }
    }

    // ===================== Bildirimler =====================

    private void ShowToast(string title, string? text, ToastService.Kind kind)
    {
        // Pencere gizliyse (tepside / oyun oynanırken) hiçbir şey gösterme
        if (!IsVisible || WindowState == WindowState.Minimized) return;

        var (glyph, brush) = kind switch
        {
            ToastService.Kind.Success => ("", "SuccessBrush"),
            ToastService.Kind.Warning => ("", "WarningBrush"),
            ToastService.Kind.Error => ("", "DangerBrush"),
            _ => ("", "AccentBrush"),
        };
        var icon = new TextBlock { Text = glyph, FontSize = 15, Margin = new Thickness(0, 1, 12, 0), VerticalAlignment = VerticalAlignment.Top };
        icon.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
        icon.SetResourceReference(TextBlock.ForegroundProperty, brush);
        var t1 = new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        t1.SetResourceReference(TextBlock.ForegroundProperty, "TitleBrush");
        var body = new StackPanel();
        body.Children.Add(t1);
        if (!string.IsNullOrEmpty(text))
        {
            var t2 = new TextBlock { Text = text, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) };
            t2.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            body.Children.Add(t2);
        }
        var row = new DockPanel();
        DockPanel.SetDock(icon, Dock.Left);
        row.Children.Add(icon);
        row.Children.Add(body);

        var accent = new Border { Width = 3, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 12, 0) };
        accent.SetResourceReference(Border.BackgroundProperty, brush);
        var inner = new DockPanel();
        DockPanel.SetDock(accent, Dock.Left);
        inner.Children.Add(accent);
        inner.Children.Add(row);

        var card = new Border
        {
            CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(12, 12, 16, 12),
            Margin = new Thickness(0, 8, 0, 0), Child = inner, Opacity = 0, Cursor = Cursors.Hand,
            RenderTransform = new TranslateTransform(30, 0),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.35, Color = Colors.Black },
        };
        card.SetResourceReference(Border.BackgroundProperty, "CardBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");

        void Close()
        {
            if (!ToastHost.Children.Contains(card)) return;
            var fade = new System.Windows.Media.Animation.DoubleAnimation(0, TimeSpan.FromMilliseconds(200));
            fade.Completed += (_, _) => ToastHost.Children.Remove(card);
            card.BeginAnimation(OpacityProperty, fade);
        }
        card.MouseLeftButtonUp += (_, _) => Close();

        while (ToastHost.Children.Count >= 3) ToastHost.Children.RemoveAt(0);
        ToastHost.Children.Add(card);
        var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
        card.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1, TimeSpan.FromMilliseconds(220)));
        card.RenderTransform.BeginAnimation(TranslateTransform.XProperty,
            new System.Windows.Media.Animation.DoubleAnimation(0, TimeSpan.FromMilliseconds(320)) { EasingFunction = ease });

        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(kind == ToastService.Kind.Error ? 7 : 4.5) };
        timer.Tick += (_, _) =>
        {
            if (card.IsMouseOver) return; // üstündeyken kapanmasın
            timer.Stop();
            Close();
        };
        timer.Start();
    }

    // ===================== Güncelleme şeridi =====================

    private void RefreshUpdateBar()
    {
        if (UpdateService.Available is { } r)
        {
            UpdateBarText.Text = $"Yeni sürüm hazır: {r.Tag}";
            UpdateBar.Visibility = Visibility.Visible;
        }
        else UpdateBar.Visibility = Visibility.Collapsed;
    }

    private void UpdateBar_Click(object sender, RoutedEventArgs e) => Navigate("Settings");

    // ===================== Sayfa geçişi =====================

    private void AnimatePageIn()
    {
        var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
        ContentHost.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
        PageShift.BeginAnimation(TranslateTransform.YProperty,
            new System.Windows.Media.Animation.DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(280)) { EasingFunction = ease });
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
