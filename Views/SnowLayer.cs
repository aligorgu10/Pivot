using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameBooster.Services;

namespace GameBooster.Views;

/// <summary>
/// Pivot penceresinin İÇİNDE yağan kar + altta biriken kar yığını. Sadece kendi penceremize çizilir (oyunların üstüne asla).
/// Tıklamaları engellemez. Pencere gizliyken / küçültülmüşken hiç çalışmaz (işlemci harcamaz).
/// Taneler 3 katman: uzak (küçük, soluk, yavaş), orta (parlak çekirdekli), yakın (büyük bulanık taneler + dönen kristaller).
/// Taneler önceden küçük resimlere (sprite) çizilir, her karede sadece bu resimler yerleştirilir → hafif.
/// </summary>
public sealed class SnowLayer : FrameworkElement
{
    /// <summary>
    /// Kullanıcı isteği (6 Aralık 2026): kar ZORUNLU, kapatılamaz — kullanıcı "kaldır" diyene kadar.
    /// Kapatma seçeneğini geri getirmek için false yap.
    /// </summary>
    public const bool Forced = true;

    /// <summary>Alttaki kar yığınının en fazla yüksekliği (piksel). Sayfalar bu kadar alt boşluk bırakır.</summary>
    public const double MaxBank = 44;
    private const double BaseBank = 17;
    private const double Col = 5;  // yığın sütun genişliği (piksel)

    private enum Kind { Far, Mid, Bokeh, Crystal }

    private struct Flake
    {
        public Kind Kind;
        public double X, Y, Size, Speed, Phase, Sway, Angle, Spin;
    }

    private readonly Random _rnd = new();
    private readonly List<Flake> _flakes = new();
    private bool _running;
    private TimeSpan _last;
    private double _time, _wind, _windTarget, _windTimer;

    private double[] _bank = Array.Empty<double>();
    private (double X, double Phase, double Speed)[] _sparkles = Array.Empty<(double, double, double)>();

    private ImageSource? _farImg, _midImg, _bokehImg, _crystalImg;
    private Brush _bankFill = Brushes.White, _sparkleBrush = Brushes.White;
    private Pen _bankEdge = new(Brushes.White, 1.3), _bankShade = new(Brushes.Gray, 3);

    public SnowLayer()
    {
        IsHitTestVisible = false;
        IsVisibleChanged += (_, _) => Update();
        Loaded += (_, _) => { Window.GetWindow(this)!.StateChanged += (_, _) => Update(); Update(); };
        Unloaded += (_, _) => Stop();
        ThemeService.Changed += () => { MakeArt(); InvalidateVisual(); };
        MakeArt();
    }

    /// <summary>Ayarlar değişince çağrılır (aç/kapa, yoğunluk).</summary>
    public void Update()
    {
        var g = SettingsService.Current.General;
        var w = Window.GetWindow(this);
        bool want = (Forced || g.Snow) && IsVisible && w != null && w.WindowState != WindowState.Minimized;
        if (want) Start(); else Stop();
        if (_running) Fill();
    }

    // ---------------- Tane sayısı ----------------

    private int TargetCount()
    {
        double area = Math.Max(1, ActualWidth * ActualHeight) / (1180.0 * 800.0);
        int perScreen = SettingsService.Current.General.SnowAmount switch { 1 => 110, 3 => 340, _ => 210 };
        return (int)(perScreen * Math.Clamp(area, 0.4, 3));
    }

    private void Fill()
    {
        int n = TargetCount();
        while (_flakes.Count < n) _flakes.Add(NewFlake(randomY: true));
        if (_flakes.Count > n) _flakes.RemoveRange(n, _flakes.Count - n);
        EnsureBank();
    }

    private Flake NewFlake(bool randomY)
    {
        double p = _rnd.NextDouble();
        var kind = p < 0.48 ? Kind.Far : p < 0.84 ? Kind.Mid : p < 0.93 ? Kind.Bokeh : Kind.Crystal;
        double size = kind switch
        {
            Kind.Far => 2.2 + _rnd.NextDouble() * 1.6,
            Kind.Mid => 4.0 + _rnd.NextDouble() * 2.4,
            Kind.Bokeh => 8.0 + _rnd.NextDouble() * 5.0,
            _ => 9.0 + _rnd.NextDouble() * 6.0,
        };
        double speed = kind switch
        {
            Kind.Far => 22 + _rnd.NextDouble() * 12,
            Kind.Mid => 38 + _rnd.NextDouble() * 18,
            Kind.Bokeh => 62 + _rnd.NextDouble() * 22,
            _ => 48 + _rnd.NextDouble() * 18,
        };
        return new Flake
        {
            Kind = kind,
            X = _rnd.NextDouble() * Math.Max(1, ActualWidth),
            Y = randomY ? _rnd.NextDouble() * Math.Max(1, ActualHeight) : -16 - _rnd.NextDouble() * 60,
            Size = size,
            Speed = speed,
            Phase = _rnd.NextDouble() * Math.PI * 2,
            Sway = 5 + _rnd.NextDouble() * 16,
            Angle = _rnd.NextDouble() * 360,
            Spin = (_rnd.NextDouble() - 0.5) * 70,
        };
    }

    // ---------------- Kar yığını ----------------

    private double[] _shape = Array.Empty<double>();   // yığının kalıcı dalgalı şekli
    private double[] _extra = Array.Empty<double>();   // üstüne zamanla biriken kar
    private readonly double[] _seed = Enumerable.Range(0, 6).Select(_ => Random.Shared.NextDouble() * 100).ToArray();
    private (double X, double W, double H)[] _mounds = Array.Empty<(double, double, double)>();

    /// <summary>Yığının x noktasındaki doğal yüksekliği: birkaç dalga + birkaç tepecik.</summary>
    private double ShapeAt(double x)
    {
        double y = BaseBank
            + 7.0 * Math.Sin(x / 110.0 + _seed[0])
            + 4.0 * Math.Sin(x / 47.0 + _seed[1])
            + 1.6 * Math.Sin(x / 21.0 + _seed[2]);
        foreach (var (mx, mw, mh) in _mounds)
        {
            double d = (x - mx) / mw;
            y += mh * Math.Exp(-d * d);
        }
        return Math.Clamp(y, 5, MaxBank - 8);
    }

    private void EnsureBank()
    {
        if (ActualWidth < 50) return;   // pencere henüz ölçülmedi
        int n = (int)Math.Ceiling(ActualWidth / Col) + 2;
        if (_bank.Length == n) return;

        if (_mounds.Length == 0)
        {
            // Pencere genişliğinin her ~300 pikseline bir tepecik (tüm genişlik için, sonradan büyütülse de)
            _mounds = Enumerable.Range(0, 12).Select(k =>
                (k * 300 + _rnd.NextDouble() * 220, 40 + _rnd.NextDouble() * 55, 5 + _rnd.NextDouble() * 9)).ToArray();
        }
        var oldExtra = _extra;
        _shape = new double[n];
        _extra = new double[n];
        _bank = new double[n];
        for (int i = 0; i < n; i++)
        {
            _shape[i] = ShapeAt(i * Col);
            if (oldExtra.Length > 1) _extra[i] = oldExtra[Math.Min(oldExtra.Length - 1, i)];
            _bank[i] = Math.Min(MaxBank, _shape[i] + _extra[i]);
        }
        _sparkles = Enumerable.Range(0, Math.Max(6, n / 14))
            .Select(_ => (_rnd.NextDouble() * ActualWidth, _rnd.NextDouble() * Math.PI * 2, 1.5 + _rnd.NextDouble() * 2.5))
            .ToArray();
    }

    private double BankAt(double x)
    {
        if (_bank.Length == 0) return 0;
        double f = Math.Clamp(x / Col, 0, _bank.Length - 1.001);
        int i = (int)f;
        return _bank[i] + (_bank[i + 1] - _bank[i]) * (f - i);
    }

    /// <summary>Tane yığına düştü: o noktada yığını biraz kabart (komşulara yayarak).</summary>
    private void Land(double x, double amount)
    {
        int c = (int)(x / Col);
        for (int d = -3; d <= 3; d++)
        {
            int i = c + d;
            if (i < 0 || i >= _bank.Length) continue;
            double add = amount * (1 - Math.Abs(d) / 4.0);
            // En fazla 10 piksel birikir, yaklaştıkça yavaşlar → yığın şeklini kaybetmez, düzleşmez
            _extra[i] = Math.Min(10, _extra[i] + add * (1 - _extra[i] / 11));
            _bank[i] = Math.Min(MaxBank, _shape[i] + _extra[i]);
        }
    }

    // ---------------- Çizimler (temaya göre) ----------------

    private void MakeArt()
    {
        bool dark = ThemeService.Current.Dark;
        // Koyu temada beyaz kar; açık temada beyaz görünmez → buz mavisi
        var c = dark ? Color.FromRgb(255, 255, 255) : Color.FromRgb(105, 145, 190);

        _farImg = Sprite(16, dc => Soft(dc, 8, c, 0.55, 0.0));
        _midImg = Sprite(24, dc => Soft(dc, 12, c, 0.95, 0.35));
        _bokehImg = Sprite(48, dc => Soft(dc, 24, c, 0.32, 0.15));
        _crystalImg = Sprite(64, dc => Crystal(dc, 32, c));

        // Yığın: üstü parlak beyaz, aşağı doğru hafif mavi gölge
        _bankFill = Freeze(new LinearGradientBrush(
            dark
                ? new GradientStopCollection { new(Color.FromRgb(250, 253, 255), 0), new(Color.FromRgb(222, 236, 250), 0.35), new(Color.FromRgb(184, 208, 235), 1) }
                : new GradientStopCollection { new(Color.FromRgb(255, 255, 255), 0), new(Color.FromRgb(226, 237, 248), 0.4), new(Color.FromRgb(196, 216, 238), 1) },
            90));
        _bankEdge = Freeze(new Pen(Freeze(new SolidColorBrush(dark ? Color.FromArgb(230, 255, 255, 255) : Color.FromArgb(255, 160, 190, 222))), dark ? 1.4 : 1.2));
        // Yığının üstündeki yumuşak gölge çizgisi (zeminden ayrılsın diye)
        _bankShade = Freeze(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(dark ? (byte)70 : (byte)45, 0, 20, 50))), 5));
        _sparkleBrush = Freeze(new SolidColorBrush(dark ? Colors.White : Color.FromRgb(120, 170, 225)));
    }

    private static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }

    private static ImageSource Sprite(int px, Action<DrawingContext> draw)
    {
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen()) draw(dc);
        // 2x çözünürlük: büyütülünce de pürüzsüz
        var rtb = new RenderTargetBitmap(px * 2, px * 2, 192, 192, PixelFormats.Pbgra32);
        rtb.Render(v);
        rtb.Freeze();
        return rtb;
    }

    /// <summary>Yumuşak kenarlı yuvarlak tane: ortası parlak, kenara doğru saydamlaşır.</summary>
    private static void Soft(DrawingContext dc, double r, Color c, double alpha, double core)
    {
        var b = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop(Color.FromArgb((byte)(alpha * 255), c.R, c.G, c.B), 0),
                new GradientStop(Color.FromArgb((byte)(alpha * 230), c.R, c.G, c.B), core),
                new GradientStop(Color.FromArgb((byte)(alpha * 90), c.R, c.G, c.B), 0.62),
                new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1),
            },
        };
        dc.DrawEllipse(b, null, new Point(r, r), r, r);
    }

    /// <summary>Altı kollu kar kristali: her kolda iki çift küçük dal + ortada parlak nokta + hafif ışıma.</summary>
    private static void Crystal(DrawingContext dc, double r, Color c)
    {
        var center = new Point(r, r);
        Soft(dc, r, c, 0.22, 0.1);  // arkada hafif ışıma
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(240, c.R, c.G, c.B)), r * 0.075)
            { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        var thin = new Pen(pen.Brush, r * 0.055) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        double arm = r * 0.82;
        for (int k = 0; k < 6; k++)
        {
            double a = k * Math.PI / 3 - Math.PI / 2;
            Point P(double d, double off = 0) =>
                new(center.X + Math.Cos(a) * d + Math.Cos(a + Math.PI / 2) * off,
                    center.Y + Math.Sin(a) * d + Math.Sin(a + Math.PI / 2) * off);
            dc.DrawLine(pen, center, P(arm));
            foreach (var (at, len) in new[] { (0.42, 0.24), (0.66, 0.17) })
            {
                var start = P(arm * at);
                var dirL = P(arm * at + arm * len * 0.75, arm * len);
                var dirR = P(arm * at + arm * len * 0.75, -arm * len);
                dc.DrawLine(thin, start, dirL);
                dc.DrawLine(thin, start, dirR);
            }
        }
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(255, c.R, c.G, c.B)), null, center, r * 0.12, r * 0.12);
    }

    // ---------------- Döngü ----------------

    private void Start()
    {
        if (_running) return;
        _running = true;
        _last = TimeSpan.Zero;
        CompositionTarget.Rendering += OnFrame;
    }

    private void Stop()
    {
        if (!_running) return;
        _running = false;
        CompositionTarget.Rendering -= OnFrame;
        _flakes.Clear();
        InvalidateVisual();
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == _last) return;
        double dt = _last == TimeSpan.Zero ? 0.016 : Math.Min(0.05, (now - _last).TotalSeconds);
        _last = now;
        _time += dt;

        // Rüzgâr: arada bir yön/şiddet değişir, yavaşça oraya kayar
        _windTimer -= dt;
        if (_windTimer <= 0) { _windTarget = (_rnd.NextDouble() - 0.5) * 36; _windTimer = 4 + _rnd.NextDouble() * 6; }
        _wind += (_windTarget - _wind) * Math.Min(1, dt * 0.5);

        double w = ActualWidth, h = ActualHeight;
        if (_flakes.Count == 0) Fill();
        for (int i = 0; i < _flakes.Count; i++)
        {
            var f = _flakes[i];
            double depth = f.Kind switch { Kind.Far => 0.4, Kind.Mid => 0.7, _ => 1.0 };
            f.Y += f.Speed * dt;
            f.Phase += dt * 1.2;
            f.Angle += f.Spin * dt;
            f.X += (_wind * depth + Math.Cos(f.Phase) * f.Sway * 0.6) * dt;
            if (f.X < -20) f.X += w + 40; else if (f.X > w + 20) f.X -= w + 40;

            // Yakındaki ve ortadaki taneler yığının üstüne düşünce yığına karışır; uzaktakiler arkasında kaybolur
            double ground = h - BankAt(f.X);
            if (f.Kind != Kind.Far && f.Y >= ground)
            {
                Land(f.X, f.Kind switch { Kind.Mid => 0.05, Kind.Bokeh => 0.09, _ => 0.12 });
                f = NewFlake(randomY: false);
            }
            else if (f.Y > h + 10) f = NewFlake(randomY: false);
            _flakes[i] = f;
        }

        // Biriken kar sivrileşmesin: dik yerler komşulara kayar (yavaş çığ)
        for (int i = 1; i < _extra.Length; i++)
        {
            double diff = _extra[i] - _extra[i - 1];
            if (Math.Abs(diff) > 0.8)
            {
                double m = diff * 0.1;
                _extra[i] -= m; _extra[i - 1] += m;
                _bank[i] = Math.Min(MaxBank, _shape[i] + _extra[i]);
                _bank[i - 1] = Math.Min(MaxBank, _shape[i - 1] + _extra[i - 1]);
            }
        }
        if (_bank.Length == 0) EnsureBank();
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (!_running) return;
        double h = ActualHeight;

        // Önce uzak taneler (yığının arkasında kalsınlar)
        foreach (var f in _flakes)
            if (f.Kind == Kind.Far) DrawFlake(dc, f);

        DrawBank(dc, h);

        foreach (var f in _flakes)
            if (f.Kind != Kind.Far) DrawFlake(dc, f);
    }

    private void DrawFlake(DrawingContext dc, Flake f)
    {
        double s = f.Size;
        double y = f.Y + Math.Sin(f.Phase * 0.7) * 1.5;
        switch (f.Kind)
        {
            case Kind.Far: dc.DrawImage(_farImg, new Rect(f.X - s, y - s, s * 2, s * 2)); break;
            case Kind.Mid: dc.DrawImage(_midImg, new Rect(f.X - s, y - s, s * 2, s * 2)); break;
            case Kind.Bokeh: dc.DrawImage(_bokehImg, new Rect(f.X - s, y - s, s * 2, s * 2)); break;
            default:
                dc.PushTransform(new RotateTransform(f.Angle, f.X, y));
                dc.DrawImage(_crystalImg, new Rect(f.X - s, y - s, s * 2, s * 2));
                dc.Pop();
                break;
        }
    }

    private void DrawBank(DrawingContext dc, double h)
    {
        if (_bank.Length < 2) return;
        var top = new StreamGeometry();
        var body = new StreamGeometry();
        // Noktaların ortalarından geçen yumuşak eğri
        void Surface(StreamGeometryContext ctx)
        {
            for (int i = 1; i < _bank.Length - 1; i++)
            {
                var p = new Point(i * Col, h - _bank[i]);
                var mid = new Point((i + 0.5) * Col, h - (_bank[i] + _bank[i + 1]) / 2);
                ctx.QuadraticBezierTo(p, mid, true, true);
            }
        }
        using (var ctx = body.Open())
        {
            ctx.BeginFigure(new Point(0, h + 2), true, true);
            ctx.LineTo(new Point(0, h - _bank[0]), true, true);
            Surface(ctx);
            ctx.LineTo(new Point((_bank.Length - 1) * Col, h + 2), true, true);
        }
        using (var ctx = top.Open())
        {
            ctx.BeginFigure(new Point(0, h - _bank[0]), false, false);
            Surface(ctx);
        }
        body.Freeze();
        top.Freeze();

        dc.PushTransform(new TranslateTransform(0, -2));
        dc.DrawGeometry(null, _bankShade, top);   // yumuşak gölge
        dc.Pop();
        dc.DrawGeometry(_bankFill, null, body);
        dc.DrawGeometry(null, _bankEdge, top);    // parlak üst kenar

        // Yığının üstünde ara ara parıldayan noktalar
        foreach (var (x, phase, speed) in _sparkles)
        {
            double a = Math.Sin(_time * speed + phase);
            if (a < 0.55) continue;
            double k = (a - 0.55) / 0.45;
            double y = h - BankAt(x) + 3;
            double r = 0.8 + 2.2 * k;
            dc.PushOpacity(k);
            dc.DrawRectangle(_sparkleBrush, null, new Rect(x - r, y - 0.5, r * 2, 1));
            dc.DrawRectangle(_sparkleBrush, null, new Rect(x - 0.5, y - r, 1, r * 2));
            dc.Pop();
        }
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        base.OnRenderSizeChanged(info);
        if (_running) Fill();
    }
}
