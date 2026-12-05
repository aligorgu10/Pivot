using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace GameBooster.Views;

/// <summary>
/// Ekranın tam ortasındaki küçük, şeffaf, her şeyin üstünde duran pencere.
/// Fare tıklamaları içinden geçer (oyunu engellemez), görev çubuğunda ve Alt+Tab'da görünmez.
/// Bu sadece Windows'ta bir penceredir; oyuna hiçbir şekilde bağlanmaz.
/// </summary>
public sealed class CrosshairOverlay : Window
{
    /// <summary>Pencere boyutu (piksel). En büyük crosshair'den büyük, ekranın geri kalanına dokunmaz.</summary>
    private const int SizePx = 256;

    public CrosshairVisual Visual { get; } = new();

    public CrosshairOverlay()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        IsHitTestVisible = false;
        Title = App.Title + " Crosshair";
        Width = Height = SizePx; // SourceInitialized'da piksel olarak düzeltilir
        Content = Visual;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
        SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
        PlaceAtCenter();
    }

    /// <summary>Ana monitörün tam ortasına yerleştirir (çözünürlük değişince tekrar çağrılır) ve en üste alır.</summary>
    public void PlaceAtCenter()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        int sw = GetSystemMetrics(0), sh = GetSystemMetrics(1); // ana monitör, piksel
        SetWindowPos(hwnd, HWND_TOPMOST, sw / 2 - SizePx / 2, sh / 2 - SizePx / 2, SizePx, SizePx,
            SWP_NOACTIVATE | SWP_SHOWWINDOW_NONE);
        Visual.Refresh();
    }

    /// <summary>Başka bir pencere en üste çıktıysa crosshair'i tekrar en üste al.</summary>
    public void KeepOnTop()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x20, WS_EX_LAYERED = 0x80000, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x8000000;
    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW_NONE = 0;

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
