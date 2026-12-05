using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using GameBooster.Services;

namespace GameBooster.Views;

public partial class HeroBanner : UserControl
{
    private readonly List<(Func<bool> On, Ellipse Dot, TextBlock Text, Border Chip)> _chips = new();

    public HeroBanner()
    {
        InitializeComponent();
        Logo.Source = MainWindow.LoadIcon(128);
        var v = typeof(App).Assembly.GetName().Version;
        VersionText.Text = $"v{v?.Major}.{v?.Minor}";
        Greeting.Text = DateTime.Now.Hour switch
        {
            < 6 => "İyi geceler. Oyun, görüntü ve ses ayarların tek yerde.",
            < 12 => "Günaydın. Oyun, görüntü ve ses ayarların tek yerde.",
            < 18 => "İyi günler. Oyun, görüntü ve ses ayarların tek yerde.",
            _ => "İyi akşamlar. Oyun, görüntü ve ses ayarların tek yerde.",
        };

        AddChip("Oyun Modu", () => App.Boost.IsActive);
        AddChip("Filtre", () => SettingsService.Current.Color.FilterOn);
        AddChip("Crosshair", () => CrosshairService.Settings.Enabled);
        AddChip("Göz koruma", () => SettingsService.Current.Eye.Enabled);
        AddChip("Ses değiştirici", () => VoiceService.Running);
        Refresh();

        App.Boost.Changed += Refresh;
        ColorService.Changed += () => Dispatcher.BeginInvoke(Refresh);
        CrosshairService.StateChanged += () => Dispatcher.BeginInvoke(Refresh);
        VoiceService.StateChanged += () => Dispatcher.BeginInvoke(Refresh);

        // Yavaş dönen halkalar (sayfa görünürken)
        Loaded += (_, _) => Spin(true);
        Unloaded += (_, _) => Spin(false);
    }

    private void Spin(bool on)
    {
        void Run(RotateTransform t, double seconds, bool reverse)
        {
            if (!on)
            {
                t.BeginAnimation(RotateTransform.AngleProperty, null);
                return;
            }
            var a = new DoubleAnimation(0, reverse ? -360 : 360, TimeSpan.FromSeconds(seconds)) { RepeatBehavior = RepeatBehavior.Forever };
            Timeline.SetDesiredFrameRate(a, 30); // yavaş hareket: 30 fps yeter, işlemciyi yormaz
            t.BeginAnimation(RotateTransform.AngleProperty, a);
        }
        Run(RotOuter, 24, false);
        Run(RotInner, 16, true);
        Run(RotSat, 24, false);
    }

    private void AddChip(string text, Func<bool> on)
    {
        var dot = new Ellipse { Width = 7, Height = 7, VerticalAlignment = VerticalAlignment.Center };
        var label = new TextBlock { Text = text, FontSize = 12, Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(dot);
        row.Children.Add(label);
        var chip = new Border
        {
            CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 4, 11, 4), Margin = new Thickness(0, 0, 8, 6),
            BorderThickness = new Thickness(1), Child = row,
        };
        Chips.Children.Add(chip);
        _chips.Add((on, dot, label, chip));
    }

    private void Refresh()
    {
        foreach (var (on, dot, text, chip) in _chips)
        {
            bool v = on();
            dot.SetResourceReference(Shape.FillProperty, v ? "SuccessBrush" : "TextDimBrush");
            text.SetResourceReference(TextBlock.ForegroundProperty, v ? "TitleBrush" : "TextMutedBrush");
            chip.SetResourceReference(Border.BackgroundProperty, v ? "AccentSoftBrush" : "InsetBrush");
            chip.SetResourceReference(Border.BorderBrushProperty, v ? "AccentBrush" : "CardBorderBrush");
            chip.ToolTip = v ? "Açık" : "Kapalı";
        }
    }
}
