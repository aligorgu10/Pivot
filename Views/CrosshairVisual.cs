using System.Windows;
using System.Windows.Media;
using GameBooster.Models;

namespace GameBooster.Views;

/// <summary>
/// Crosshair'i çizer. Hem ekrandaki crosshair penceresinde hem de önizlemelerde kullanılır.
/// Boyutlar gerçek ekran pikselidir (Windows ölçeklemesi %125 olsa bile crosshair net kalır).
/// </summary>
public sealed class CrosshairVisual : FrameworkElement
{
    public static readonly DependencyProperty SpecProperty = DependencyProperty.Register(
        nameof(Spec), typeof(CrosshairSpec), typeof(CrosshairVisual),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public CrosshairSpec? Spec
    {
        get => (CrosshairSpec?)GetValue(SpecProperty);
        set => SetValue(SpecProperty, value);
    }

    public CrosshairVisual()
    {
        IsHitTestVisible = false;
        SnapsToDevicePixels = true;
    }

    /// <summary>Spec'in içi değişince (aynı nesne) tekrar çiz.</summary>
    public void Refresh() => InvalidateVisual();

    public static Color ParseColor(string hex)
    {
        try { return (Color)ColorConverter.ConvertFromString(hex); }
        catch { return Colors.Lime; }
    }

    protected override void OnRender(DrawingContext dc)
    {
        var s = Spec;
        if (s == null) return;

        var dpi = VisualTreeHelper.GetDpi(this);
        double kx = 1 / dpi.DpiScaleX, ky = 1 / dpi.DpiScaleY; // piksel → WPF birimi
        int w = (int)Math.Round(ActualWidth * dpi.DpiScaleX), h = (int)Math.Round(ActualHeight * dpi.DpiScaleY);
        int cx = w / 2, cy = h / 2;

        var fill = new SolidColorBrush(ParseColor(s.Color));
        fill.Freeze();
        var black = Brushes.Black;
        int t = Math.Max(1, s.Thickness);
        int o = s.Outline ? Math.Max(1, s.OutlineThickness) : 0;
        int x0 = cx - t / 2, y0 = cy - t / 2; // ortadaki t×t karenin sol üstü

        // Dikdörtgenler (piksel cinsinden x, y, genişlik, yükseklik)
        var rects = new List<(int X, int Y, int W, int H)>();
        switch (s.Shape)
        {
            case CrosshairShape.Cross:
            case CrosshairShape.T:
                int len = Math.Max(1, s.Size), gap = Math.Max(0, s.Gap);
                rects.Add((x0 + t + gap, y0, len, t));        // sağ
                rects.Add((x0 - gap - len, y0, len, t));      // sol
                rects.Add((x0, y0 + t + gap, t, len));        // alt
                if (s.Shape == CrosshairShape.Cross)
                    rects.Add((x0, y0 - gap - len, t, len));  // üst (T şeklinde yok)
                if (s.CenterDot) rects.Add((x0, y0, t, t));
                break;
            case CrosshairShape.Dot:
                int d = Math.Max(1, s.Size);
                rects.Add((cx - d / 2, cy - d / 2, d, d));
                break;
            case CrosshairShape.Circle:
                if (s.CenterDot) rects.Add((x0, y0, t, t));
                break;
        }

        dc.PushOpacity(Math.Clamp(s.Opacity, 5, 100) / 100.0);

        // Daire (kenarları yumuşak)
        if (s.Shape == CrosshairShape.Circle)
        {
            var center = new Point((x0 + t / 2.0) * kx, (y0 + t / 2.0) * ky);
            double r = Math.Max(2, s.Size);
            if (o > 0) dc.DrawEllipse(null, new Pen(black, (t + 2 * o) * kx), center, r * kx, r * ky);
            dc.DrawEllipse(null, new Pen(fill, t * kx), center, r * kx, r * ky);
        }

        // Çizgiler ve nokta (kenarları keskin, piksel piksel)
        if (rects.Count > 0)
        {
            var group = new DrawingGroup();
            RenderOptions.SetEdgeMode(group, EdgeMode.Aliased);
            using (var g = group.Open())
            {
                if (o > 0) // önce bütün dış çizgiler, sonra renkli kısım (dış çizgi rengin üstüne binmesin)
                    foreach (var r in rects)
                        g.DrawRectangle(black, null, new Rect((r.X - o) * kx, (r.Y - o) * ky, (r.W + 2 * o) * kx, (r.H + 2 * o) * ky));
                foreach (var r in rects)
                    g.DrawRectangle(fill, null, new Rect(r.X * kx, r.Y * ky, r.W * kx, r.H * ky));
            }
            dc.DrawDrawing(group);
        }

        dc.Pop();
    }
}
