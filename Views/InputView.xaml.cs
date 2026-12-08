using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using GameBooster.Services;

namespace GameBooster.Views;

public partial class InputView : UserControl
{
    private bool _loading;

    public InputView()
    {
        InitializeComponent();
        Loaded += (_, _) => Refresh();
        Unloaded += (_, _) => StopPoll();
        InputService.Changed += () => Dispatcher.BeginInvoke(Refresh);
    }

    private void Refresh()
    {
        _loading = true;
        var s = InputService.Read();
        AccelOffBox.IsChecked = s.Mouse[2] == 0;
        SpeedSlider.Value = s.MouseSpeed;
        SpeedText.Text = InputService.SpeedLabel(s.MouseSpeed);
        ShortcutsOffBox.IsChecked = InputService.ShortcutsOff;
        DelaySlider.Value = s.KeyDelay;
        RateSlider.Value = s.KeySpeed;
        RepeatLabels();
        DuckingOffBox.IsChecked = s.Ducking == 3;
        _loading = false;

        bool saved = InputService.Settings.Original != null;
        RestoreButton.IsEnabled = saved;
        RestoreInfo.Text = saved
            ? "Pivot ilk değişiklikten önceki ayarlarını sakladı. Bu düğme hepsini o hale döndürür."
            : "Henüz bir şey değiştirilmedi.";
    }

    private void AccelOff_Click(object sender, RoutedEventArgs e)
    {
        InputService.SetAcceleration(AccelOffBox.IsChecked != true);
        ToastService.Show(AccelOffBox.IsChecked == true ? "Fare ivmesi kapatıldı" : "Fare ivmesi açıldı", null, ToastService.Kind.Success);
    }

    private void Speed_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized || _loading) return;
        SpeedText.Text = InputService.SpeedLabel((int)SpeedSlider.Value);
    }

    private void Speed_Release(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if ((int)SpeedSlider.Value != InputService.MouseSpeed) InputService.SetMouseSpeed((int)SpeedSlider.Value);
    }

    private void SpeedDefault_Click(object sender, RoutedEventArgs e) => InputService.SetMouseSpeed(10);

    private void ShortcutsOff_Click(object sender, RoutedEventArgs e)
    {
        InputService.SetShortcutsOff(ShortcutsOffBox.IsChecked == true);
        if (ShortcutsOffBox.IsChecked == true) ToastService.Show("Yapışkan Tuşlar penceresi kapatıldı", "Shift'e 5 kez basınca artık oyun küçülmez.", ToastService.Kind.Success);
    }

    private void RepeatLabels()
    {
        int d = (int)DelaySlider.Value;
        DelayText.Text = $"{(d + 1) * 250} ms";
        int r = (int)RateSlider.Value;
        // Windows: 0 ≈ 2.5 tekrar/sn, 31 ≈ 30 tekrar/sn
        RateText.Text = $"{2.5 + r * (27.5 / 31):0.#} /sn";
    }

    private void Repeat_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized || _loading) return;
        RepeatLabels();
    }

    private void Repeat_Release(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        InputService.SetKeyRepeat((int)DelaySlider.Value, (int)RateSlider.Value);
    }

    private void DuckingOff_Click(object sender, RoutedEventArgs e)
    {
        InputService.SetDuckingOff(DuckingOffBox.IsChecked == true);
        if (DuckingOffBox.IsChecked == true) ToastService.Show("Ses kısılması kapatıldı", "Discord'da biri konuşunca oyunun sesi artık kısılmaz.", ToastService.Kind.Success);
    }

    private void Restore_Click(object sender, RoutedEventArgs e)
    {
        InputService.RestoreOriginal();
        ToastService.Show("Fare ve klavye ayarları eski haline döndü", null, ToastService.Kind.Info);
    }

    // ===================== Tarama hızı testi (Raw Input) =====================
    // Sadece Pivot'un kendi penceresi için kayıt olunur ve sadece pencere öndeyken mesaj gelir
    // (RIDEV_INPUTSINK kullanılmaz). Test bitince / sayfadan çıkınca kayıt silinir. Oyunlara hiçbir etkisi yoktur.

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTDEVICE { public ushort UsagePage, Usage; public uint Flags; public IntPtr Target; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devices, uint count, uint size);

    private const int WM_INPUT = 0x00FF;
    private const uint RIDEV_REMOVE = 0x00000001;

    private HwndSource? _src;
    private DispatcherTimer? _pollTimer;
    private readonly Stopwatch _sw = new();
    private int _count;
    private int _best;
    private readonly List<int> _samples = new();

    private void Poll_Click(object sender, RoutedEventArgs e)
    {
        if (_src != null) StopPoll();
        else StartPoll();
    }

    private void StartPoll()
    {
        if (PresentationSource.FromVisual(this) is not HwndSource src) return;
        var dev = new[] { new RAWINPUTDEVICE { UsagePage = 0x01, Usage = 0x02, Flags = 0, Target = src.Handle } };
        if (!RegisterRawInputDevices(dev, 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>()))
        {
            PollHint.Text = "Test başlatılamadı.";
            return;
        }
        _src = src;
        _src.AddHook(Hook);
        _best = 0;
        _count = 0;
        _samples.Clear();
        _sw.Restart();
        _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _pollTimer.Tick += (_, _) => Sample();
        _pollTimer.Start();
        PollButton.Content = "Testi durdur";
        PollValue.Text = "0";
        PollSub.Text = "Fareyi kutuda hızlıca oynat";
        PollHint.Text = "";
        PollArea.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
    }

    private void Sample()
    {
        double sec = _sw.Elapsed.TotalSeconds;
        _sw.Restart();
        int hz = sec > 0 ? (int)Math.Round(_count / sec) : 0;
        _count = 0;
        if (hz < 30) return; // fare duruyordu
        _samples.Add(hz);
        if (_samples.Count > 40) _samples.RemoveAt(0);
        _best = Math.Max(_best, hz);
        PollValue.Text = hz.ToString();
        PollSub.Text = $"Hz · en yüksek {_best} Hz";
        PollHint.Text = Guess(_best);
    }

    /// <summary>Ölçülen en yüksek değere en yakın standart tarama hızı.</summary>
    private static string Guess(int best)
    {
        int[] std = { 125, 250, 500, 1000, 2000, 4000, 8000 };
        int near = std.OrderBy(s => Math.Abs(s - best)).First();
        return best >= near * 0.8 ? $"Faren büyük ihtimalle {near} Hz." : "Biraz daha hızlı oynat…";
    }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_INPUT) _count++;
        return IntPtr.Zero; // DefWindowProc'a devam etsin
    }

    private void StopPoll()
    {
        if (_src == null) return;
        _pollTimer?.Stop();
        _pollTimer = null;
        _src.RemoveHook(Hook);
        var dev = new[] { new RAWINPUTDEVICE { UsagePage = 0x01, Usage = 0x02, Flags = RIDEV_REMOVE, Target = IntPtr.Zero } };
        RegisterRawInputDevices(dev, 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());
        _src = null;
        PollButton.Content = "Testi başlat";
        PollArea.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
        if (_best > 0) PollSub.Text = $"Hz · en yüksek ölçüm";
        if (_best > 0) PollValue.Text = _best.ToString();
    }
}
