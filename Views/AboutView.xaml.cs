using System.Reflection;
using System.Windows.Controls;
using GameBooster.Services;

namespace GameBooster.Views;

/// <summary>Hakkında: tanıtım, özellikler, kısa yardım ve iletişim (Discord adı).</summary>
public partial class AboutView : UserControl
{
    public AboutView()
    {
        InitializeComponent();
        Logo.Source = MainWindow.LoadIcon(128);
        var v = Assembly.GetExecutingAssembly().GetName().Version;
        VersionText.Text = $"v{v?.Major}.{v?.Minor}";
        RefreshHotkeys();
        HotkeyService.Changed += () => Dispatcher.BeginInvoke(RefreshHotkeys);
    }

    private void Hardware_Click(object sender, System.Windows.RoutedEventArgs e) =>
        new WelcomeWindow { Owner = System.Windows.Window.GetWindow(this) }.ShowDialog();

    private void RefreshHotkeys()
    {
        string K(string id) { var k = HotkeyService.KeysOf(id); return k.Length > 0 ? k : "—"; }
        HotkeyStep.Text = $"Oyundayken kısayolları kullan: Filtre {K("filter")}, Göz koruma {K("eye")}, Crosshair {K("crosshair")}, Ses {K("voice")}.";
    }
}