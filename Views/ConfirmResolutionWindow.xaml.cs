using System.Windows;
using System.Windows.Threading;
using GameBooster.Services;

namespace GameBooster.Views;

/// <summary>
/// Çözünürlük değişince çıkan onay penceresi. "Koru"ya basılmazsa 15 saniye sonra kendiliğinden
/// "hayır" cevabıyla kapanır ve eski çözünürlüğe dönülür.
/// </summary>
public partial class ConfirmResolutionWindow : Window
{
    private const int Seconds = 15;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private int _left = Seconds;

    public ConfirmResolutionWindow(DisplayMode mode)
    {
        InitializeComponent();
        ModeText.Text = mode.ToString();
        UpdateText();

        _timer.Tick += (_, _) =>
        {
            _left--;
            if (_left <= 0) DialogResult = false; // süre doldu → geri al
            else UpdateText();
        };
        Loaded += (_, _) => { _timer.Start(); Activate(); };
        Closed += (_, _) => _timer.Stop();
    }

    private void UpdateText() => CountdownText.Text = $"{_left} saniye içinde eski çözünürlüğe dönülecek.";

    private void Keep_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    private void Revert_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
