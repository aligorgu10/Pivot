using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameBooster.Models;
using GameBooster.Services;

namespace GameBooster.Views;

/// <summary>
/// Görüntü sayfasındaki önizleme resmi. Resimsiz bir renk test tablosu kodla çizilir (dışarıdan resim yok),
/// sonra renk ayarı (canlılık, parlaklık, kontrast, gamma, sıcaklık) ColorService ile AYNI formüllerle uygulanır.
///
/// Önemli: filtre bütün ekranı değiştirdiği için önizleme resmi de ekranda bir kez daha değişir. Doğru görünsün diye
/// resim "ekranın şu anki ayarının tersi" ile düzeltilir: ekranda görünen = istenen ayar.
/// "Gölge detayı" kutusundaki karanlık kareler gamma / parlaklık artınca görünür hale gelir (oyunda filtrenin faydası).
/// </summary>
public static class ColorPreview
{
    public const int Width = 640, Height = 360;

    private static byte[]? _base;       // sahnenin ham pikselleri (BGRA)
    private static byte[]? _thumbBase;  // küçük hali (hazır ayar kartları için)
    public const int ThumbWidth = 256, ThumbHeight = 144;

    // ---------------- Sahne ----------------

    private static byte[] Base => _base ??= Pixels(DrawScene(), Width, Height);

    private static byte[] ThumbBase => _thumbBase ??= Pixels(
        new TransformedBitmap(DrawScene(), new ScaleTransform(ThumbWidth / (double)Width, ThumbHeight / (double)Height)),
        ThumbWidth, ThumbHeight);

    private static byte[] Pixels(BitmapSource src, int w, int h)
    {
        var fmt = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        var px = new byte[w * h * 4];
        fmt.CopyPixels(px, w * 4, 0);
        return px;
    }

    private static RenderTargetBitmap? _scene;

    private static BitmapSource DrawScene()
    {
        if (_scene != null) return _scene;
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            // Renk test tablosu (resim yok): kalibrasyon tablolarına benzer
            dc.DrawRectangle(new SolidColorBrush(C("#15161D")), null, new Rect(0, 0, Width, Height));

            // 1) Gökkuşağı renk çubuğu
            var spectrum = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            var hues = new[] { "#FF0000", "#FF8000", "#FFFF00", "#00FF00", "#00FFFF", "#0000FF", "#FF00FF", "#FF0000" };
            for (int i = 0; i < hues.Length; i++) spectrum.GradientStops.Add(new GradientStop(C(hues[i]), i / (double)(hues.Length - 1)));
            dc.DrawRoundedRectangle(spectrum, null, new Rect(24, 46, 592, 34), 6, 6);
            // üstten alta beyaza doğru solma: doygunluk farkı görünsün
            dc.DrawRoundedRectangle(Vertical(("#00FFFFFF", 0.45), ("#B3FFFFFF", 1)), null, new Rect(24, 46, 592, 34), 6, 6);

            // 2) Siyahtan beyaza gri geçiş (16 basamak)
            for (int i = 0; i < 16; i++)
            {
                byte g = (byte)Math.Round(i * 255 / 15.0);
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(g, g, g)), null, new Rect(24 + i * 37, 88, 37, 24));
            }

            // 3) Renk kutuları
            var swatches = new[] { ("#E53935", "Kırmızı"), ("#FB8C00", "Turuncu"), ("#FDD835", "Sarı"), ("#43A047", "Yeşil"),
                                   ("#00ACC1", "Turkuaz"), ("#1E88E5", "Mavi"), ("#8E24AA", "Mor"), ("#E0A47C", "Ten") };
            for (int i = 0; i < swatches.Length; i++)
            {
                double x = 24 + i * 75;
                dc.DrawRoundedRectangle(new SolidColorBrush(C(swatches[i].Item1)), null, new Rect(x, 124, 67, 56), 6, 6);
                Text(dc, swatches[i].Item2, x + 4, 182, 10, "#99FFFFFF");
            }

            // 4) Gölge detayı: siyaha çok yakın kareler (gamma / parlaklık artınca görünür)
            dc.DrawRoundedRectangle(new SolidColorBrush(C("#000000")), new Pen(new SolidColorBrush(C("#2A2C36")), 1),
                new Rect(24, 210, 292, 126), 8, 8);
            Text(dc, "GÖLGE DETAYI", 36, 218, 10, "#66FFFFFF");
            for (int i = 0; i < 8; i++)
            {
                byte g = (byte)(2 + i * 4);
                double x = 36 + i * 34.5;
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(g, g, g)), null, new Rect(x, 246, 28, 52));
                Text(dc, (i + 1).ToString(), x + 10, 304, 10, "#55FFFFFF");
            }

            // 5) Parlak alan detayı: beyaza çok yakın kareler
            dc.DrawRoundedRectangle(new SolidColorBrush(C("#FFFFFF")), new Pen(new SolidColorBrush(C("#2A2C36")), 1),
                new Rect(324, 210, 292, 126), 8, 8);
            Text(dc, "PARLAK DETAY", 336, 218, 10, "#88000000");
            for (int i = 0; i < 8; i++)
            {
                byte g = (byte)(253 - i * 4);
                double x = 336 + i * 34.5;
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(g, g, g)), null, new Rect(x, 246, 28, 52));
                Text(dc, (i + 1).ToString(), x + 10, 304, 10, "#66000000");
            }        }
        var bmp = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(v);
        bmp.Freeze();
        return _scene = bmp;
    }

    /// <summary>Parlayan neon kontur: önce geniş saydam, sonra ince parlak çizgi.</summary>
    private static void Neon(DrawingContext dc, Geometry g, string hex)
    {
        var c = C(hex);
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(40, c.R, c.G, c.B)), 10), g);
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(90, c.R, c.G, c.B)), 5), g);
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(c), 2), g);
    }

    private static void NeonLine(DrawingContext dc, Point a, Point b, string hex)
    {
        var c = C(hex);
        dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(45, c.R, c.G, c.B)), 9), a, b);
        dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(110, c.R, c.G, c.B)), 4), a, b);
        dc.DrawLine(new Pen(new SolidColorBrush(c), 1.5), a, b);
    }

    private static void Text(DrawingContext dc, string text, double x, double y, double size, string hex)
    {
        var ft = new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
            size, new SolidColorBrush(C(hex)), 1.0);
        dc.DrawText(ft, new Point(x, y));
    }
    private static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static LinearGradientBrush Vertical(params (string Color, double Offset)[] stops) =>
        Gradient(new Point(0, 0), new Point(0, 1), stops);

    private static LinearGradientBrush Horizontal(params (string Color, double Offset)[] stops) =>
        Gradient(new Point(0, 0), new Point(1, 0), stops);

    private static LinearGradientBrush Gradient(Point a, Point b, (string Color, double Offset)[] stops)
    {
        var g = new LinearGradientBrush { StartPoint = a, EndPoint = b };
        foreach (var (c, o) in stops) g.GradientStops.Add(new GradientStop(C(c), o));
        return g;
    }

    private static Geometry Poly(params (double X, double Y)[] pts)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(new Point(pts[0].X, pts[0].Y), true, true);
            ctx.PolyLineTo(pts.Skip(1).Select(p => new Point(p.X, p.Y)).ToList(), true, false);
        }
        g.Freeze();
        return g;
    }

    // ---------------- Renk işleme ----------------

    /// <summary>Ekranın şu an uyguladığı ayar (filtre + göz koruma).</summary>
    private static Adjust ScreenTransform()
    {
        var eye = ColorService.Eye;
        return new Adjust(ColorService.Effective(), eye.Enabled ? ColorService.EyeKelvin(eye.Strength) : 6500);
    }

    /// <summary>Ayarlanmamış (fabrika) görüntü, ekranda doğru görünecek şekilde.</summary>
    public static BitmapSource Original(bool thumb = false) => Render(null, thumb);

    /// <summary>Bu ayarla görüntü, ekranda doğru görünecek şekilde.</summary>
    public static BitmapSource Render(ColorProfile? p, bool thumb = false)
    {
        var src = thumb ? ThumbBase : Base;
        int w = thumb ? ThumbWidth : Width, h = thumb ? ThumbHeight : Height;
        var wanted = p == null ? Adjust.Identity : new Adjust(p, 6500);
        var screen = ScreenTransform();

        byte[] outPx;
        if (wanted.SameAs(screen)) outPx = src; // ekran zaten tam bunu yapıyor
        else
        {
            outPx = new byte[src.Length];
            var fwd = wanted.Lut();
            var inv = screen.InverseLut();
            double s1 = wanted.Saturation, s2 = 1 / Math.Max(0.05, screen.Saturation);
            for (int i = 0; i < src.Length; i += 4)
            {
                double b = src[i], g = src[i + 1], r = src[i + 2];
                Saturate(ref r, ref g, ref b, s1);
                r = fwd[2][Clamp(r)]; g = fwd[1][Clamp(g)]; b = fwd[0][Clamp(b)];
                // ekranın ayarını geri al
                r = inv[2][Clamp(r)]; g = inv[1][Clamp(g)]; b = inv[0][Clamp(b)];
                Saturate(ref r, ref g, ref b, s2);
                outPx[i] = Clamp(b); outPx[i + 1] = Clamp(g); outPx[i + 2] = Clamp(r); outPx[i + 3] = 255;
            }
        }
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, outPx, w * 4);
        bmp.Freeze();
        return bmp;
    }

    private static void Saturate(ref double r, ref double g, ref double b, double s)
    {
        if (Math.Abs(s - 1) < 0.001) return;
        double l = 0.299 * r + 0.587 * g + 0.114 * b;
        r = l + (r - l) * s; g = l + (g - l) * s; b = l + (b - l) * s;
    }

    private static byte Clamp(double v) => (byte)Math.Clamp((int)Math.Round(v), 0, 255);

    /// <summary>Bir renk ayarının piksellere etkisi.</summary>
    private sealed class Adjust
    {
        public static readonly Adjust Identity = new(new ColorProfile(), 6500);

        private readonly ColorProfile _p;
        private readonly int _eyeKelvin;

        public Adjust(ColorProfile p, int eyeKelvin)
        {
            _p = p;
            _eyeKelvin = eyeKelvin;
        }

        /// <summary>Renk canlılığı → doygunluk çarpanı. %50 = değişiklik yok, %0 = siyah beyaz, %100 = iki kat.</summary>
        public double Saturation => _p.Vibrance <= 50 ? _p.Vibrance / 50.0 : 1 + (_p.Vibrance - 50) / 50.0;

        public bool SameAs(Adjust o) => _p.SameValues(o._p) && _eyeKelvin == o._eyeKelvin;

        /// <summary>[0]=mavi, [1]=yeşil, [2]=kırmızı; 256 basamak.</summary>
        public double[][] Lut()
        {
            var (mr, mg, mb) = ColorService.TemperatureMultipliers(_p.Temperature);
            var (er, eg, eb) = ColorService.TemperatureMultipliers(_eyeKelvin);
            var lut = new[] { new double[256], new double[256], new double[256] };
            for (int i = 0; i < 256; i++)
            {
                double y = ColorService.Curve(i, _p.Brightness, _p.Contrast, _p.Gamma);
                lut[0][i] = Math.Clamp(y * mb * eb, 0, 255);
                lut[1][i] = Math.Clamp(y * mg * eg, 0, 255);
                lut[2][i] = Math.Clamp(y * mr * er, 0, 255);
            }
            return lut;
        }

        /// <summary>Lut'un tersi: ekranda y görünmesi için hangi değer gönderilmeli?</summary>
        public double[][] InverseLut()
        {
            var lut = Lut();
            var inv = new[] { new double[256], new double[256], new double[256] };
            for (int c = 0; c < 3; c++)
            {
                int x = 0;
                for (int y = 0; y < 256; y++)
                {
                    while (x < 255 && lut[c][x] < y) x++;
                    // iki basamak arasında doğrusal ara değer
                    if (x > 0 && lut[c][x] > lut[c][x - 1] && lut[c][x] >= y)
                        inv[c][y] = x - 1 + (y - lut[c][x - 1]) / (lut[c][x] - lut[c][x - 1]);
                    else inv[c][y] = x;
                }
            }
            return inv;
        }
    }
}
