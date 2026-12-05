using System.IO;
using GameBooster.Models;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace GameBooster.Services;

/// <summary>
/// Ses değiştirici: mikrofon → efekt (cızırtı + bas) → seçili çıkış (oyunda/Discord'da kullanmak için VB-Cable "CABLE Input").
/// Oyunda mikrofon olarak "CABLE Output" seçilir. Hiçbir oyuna dokunmaz; sadece Windows ses aygıtlarını kullanır.
/// Efekt zinciri Vizor'un sade modundan (ses_motor.py, _simple_chain) uyarlanmıştır.
/// </summary>
public static class VoiceService
{
    public sealed record Device(string Id, string Name)
    {
        public override string ToString() => Name;
    }

    private static WasapiCapture? _capture;
    private static WasapiOut? _out, _monitorOut;
    private static BufferedWaveProvider? _outBuf, _monitorBuf;
    private static int _inChannels, _outChannels, _monChannels;
    private static bool _inFloat;
    private static readonly Effects Fx = new();

    public static VoiceSettings Settings => SettingsService.Current.Voice;

    public static bool Running => _capture != null;

    /// <summary>Son blokta sesin en yüksek seviyesi (0-1), seviye göstergesi için.</summary>
    public static float Level { get; private set; }

    public static event Action? StateChanged;

    public static void Init()
    {
        var hk = SettingsService.Current.Hotkeys;
        HotkeyService.Define("voice", "Ses değiştirici", () => hk.Voice, v => hk.Voice = v, Toggle);
        RefreshDevicesAsync(); // aygıtları şimdiden arka planda oku, Ses sayfası açılınca hazır olsun
        if (Settings.Enabled)
            try { Start(); } catch { Settings.Enabled = false; }
    }

    /// <summary>Profil gibi dışarıdan bir ayar değişince sayfaların güncellenmesi için.</summary>
    public static void NotifyChanged() => StateChanged?.Invoke();

    // ----- Aygıtlar -----
    // Aygıt listesi Windows'tan bir kez (arka planda) okunur ve saklanır. Her okuma birkaç COM çağrısı
    // sürdüğü için arayüz iş parçacığında tekrar tekrar okumak Ses sayfasını kasıyordu.
    // Aygıt takılıp çıkarılınca Windows haber verir (DeviceWatcher), liste o zaman yenilenir.

    private static List<Device> _inputs = new(), _outputs = new();
    private static string? _defaultInputId;
    private static volatile bool _devicesLoaded;
    private static int _refreshing;
    private static MMDeviceEnumerator? _watchEnum;
    private static DeviceWatcher? _watcher;

    /// <summary>Aygıt listesi yenilenince (arayüz iş parçacığında).</summary>
    public static event Action? DevicesChanged;

    public static bool DevicesLoaded => _devicesLoaded;

    public static List<Device> Inputs() { EnsureDevices(); return _inputs; }
    public static List<Device> Outputs() { EnsureDevices(); return _outputs; }
    public static string? DefaultInputId { get { EnsureDevices(); return _defaultInputId; } }

    /// <summary>Liste hiç okunmadıysa bir kez hemen oku (ilk açılış).</summary>
    private static void EnsureDevices()
    {
        if (_devicesLoaded) return;
        ReadDevices();
    }

    /// <summary>Listeyi arka planda yeniden okur; bitince DevicesChanged.</summary>
    public static void RefreshDevicesAsync()
    {
        if (Interlocked.Exchange(ref _refreshing, 1) == 1) return;
        Task.Run(() =>
        {
            try { ReadDevices(); }
            finally { Interlocked.Exchange(ref _refreshing, 0); }
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => DevicesChanged?.Invoke());
        });
        StartWatching();
    }

    private static void ReadDevices()
    {
        var ins = List(DataFlow.Capture);
        var outs = List(DataFlow.Render);
        string? def = null;
        try
        {
            using var en = new MMDeviceEnumerator();
            def = en.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications).ID;
        }
        catch { }
        _inputs = ins;
        _outputs = outs;
        _defaultInputId = def;
        _devicesLoaded = true;
    }

    private static List<Device> List(DataFlow flow)
    {
        var result = new List<Device>();
        try
        {
            using var en = new MMDeviceEnumerator();
            foreach (var d in en.EnumerateAudioEndPoints(flow, DeviceState.Active))
            {
                result.Add(new Device(d.ID, d.FriendlyName));
                d.Dispose();
            }
        }
        catch { }
        return result;
    }

    private static void StartWatching()
    {
        if (_watcher != null) return;
        try
        {
            _watchEnum = new MMDeviceEnumerator();
            _watcher = new DeviceWatcher();
            _watchEnum.RegisterEndpointNotificationCallback(_watcher);
        }
        catch { _watcher = null; }
    }

    /// <summary>Windows'un "aygıt eklendi/çıkarıldı/varsayılan değişti" haberleri. Art arda gelenler tek yenilemede toplanır.</summary>
    private sealed class DeviceWatcher : NAudio.CoreAudioApi.Interfaces.IMMNotificationClient
    {
        private Timer? _debounce;

        private void Changed()
        {
            _debounce?.Dispose();
            _debounce = new Timer(_ => RefreshDevicesAsync(), null, 600, Timeout.Infinite);
        }

        public void OnDeviceStateChanged(string deviceId, DeviceState newState) => Changed();
        public void OnDeviceAdded(string pwstrDeviceId) => Changed();
        public void OnDeviceRemoved(string deviceId) => Changed();
        public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId) => Changed();
        public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) { }
    }

    /// <summary>VB-Cable kurulu mu? (Çıkış aygıtları arasında "CABLE Input" var mı?)</summary>
    public static Device? FindCable() => HardwareInfo.TestNoCable ? null :
        Outputs().FirstOrDefault(d => d.Name.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase));

    public static bool CableInstalled => FindCable() != null;

    private static MMDevice? Get(string? id, DataFlow flow)
    {
        using var en = new MMDeviceEnumerator();
        if (!string.IsNullOrEmpty(id))
            try { return en.GetDevice(id); } catch { }
        try { return en.GetDefaultAudioEndpoint(flow, Role.Communications); } catch { return null; }
    }

    /// <summary>Seçili çıkış: ayarda yoksa CABLE Input, o da yoksa null.</summary>
    public static string? OutputIdOrCable => !string.IsNullOrEmpty(Settings.OutputId) ? Settings.OutputId : FindCable()?.Id;

    // ----- Aç / kapat -----

    public static void Toggle()
    {
        try
        {
            if (Running) Stop(); else Start();
            SoundService.Toggle(Running);
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            StateChanged?.Invoke();
        }
    }

    public static string? LastError { get; private set; }

    public static void Start()
    {
        Stop(save: false);
        LastError = null;

        var outId = OutputIdOrCable
            ?? throw new InvalidOperationException("Çıkış aygıtı yok. VB-Cable'ı kur ya da bir çıkış seç.");
        var inDev = Get(Settings.InputId, DataFlow.Capture) ?? throw new InvalidOperationException("Mikrofon bulunamadı.");
        var outDev = Get(outId, DataFlow.Render) ?? throw new InvalidOperationException("Çıkış aygıtı bulunamadı.");

        try
        {
            var cap = new WasapiCapture(inDev, true, 20);
            // Windows'un ortak biçimi (32 bit float, aygıtın örnekleme hızı ve kanal sayısı)
            var mix = cap.WaveFormat;
            cap.WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(mix.SampleRate, mix.Channels);
            var fmt = cap.WaveFormat;
            _inChannels = fmt.Channels;
            _inFloat = true;

            Fx.Reset(fmt.SampleRate);

            _outChannels = 2;
            _outBuf = new BufferedWaveProvider(WaveFormat.CreateIeeeFloatWaveFormat(fmt.SampleRate, _outChannels))
            {
                DiscardOnBufferOverflow = true,
                BufferDuration = TimeSpan.FromMilliseconds(300),
                ReadFully = true,
            };
            _out = new WasapiOut(outDev, AudioClientShareMode.Shared, true, 30);
            _out.Init(_outBuf);

            if (Settings.Monitor) StartMonitor(fmt.SampleRate);

            cap.DataAvailable += OnData;
            cap.RecordingStopped += (_, e) =>
            {
                if (e.Exception != null)
                {
                    LastError = e.Exception.Message;
                    System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => Stop());
                }
            };
            _capture = cap;
            _out.Play();
            cap.StartRecording();
        }
        catch
        {
            Stop(save: false);
            throw;
        }

        Settings.Enabled = true;
        SettingsService.Save();
        StateChanged?.Invoke();
    }

    public static void Stop() => Stop(save: true);

    /// <summary>Program kapanırken: durdur ama "açık" bilgisini koru (tekrar açılınca devam etsin).</summary>
    public static void Shutdown()
    {
        Stop(save: false);
        try
        {
            if (_watcher != null) _watchEnum?.UnregisterEndpointNotificationCallback(_watcher);
            _watchEnum?.Dispose();
        }
        catch { }
    }

    private static void Stop(bool save)
    {
        var cap = _capture;
        _capture = null;
        if (cap != null)
        {
            cap.DataAvailable -= OnData;
            try { cap.StopRecording(); } catch { }
            cap.Dispose();
        }
        StopMonitor();
        try { _out?.Stop(); } catch { }
        _out?.Dispose();
        _out = null;
        _outBuf = null;
        Level = 0;
        if (save)
        {
            Settings.Enabled = false;
            SettingsService.Save();
            StateChanged?.Invoke();
        }
    }

    /// <summary>"Kendi sesimi duy" açıldı/kapandı.</summary>
    public static void SetMonitor(bool on)
    {
        Settings.Monitor = on;
        SettingsService.Save();
        if (!Running) return;
        if (on && _monitorOut == null && _capture != null) StartMonitor(_capture.WaveFormat.SampleRate);
        else if (!on) StopMonitor();
    }

    private static void StartMonitor(int rate)
    {
        MMDevice dev;
        using (var en = new MMDeviceEnumerator())
        {
            try { dev = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia); }
            catch { return; }
        }
        _monChannels = 2;
        _monitorBuf = new BufferedWaveProvider(WaveFormat.CreateIeeeFloatWaveFormat(rate, _monChannels))
        {
            DiscardOnBufferOverflow = true,
            BufferDuration = TimeSpan.FromMilliseconds(250),
            ReadFully = true,
        };
        _monitorOut = new WasapiOut(dev, AudioClientShareMode.Shared, true, 30);
        _monitorOut.Init(_monitorBuf);
        _monitorOut.Play();
    }

    private static void StopMonitor()
    {
        try { _monitorOut?.Stop(); } catch { }
        _monitorOut?.Dispose();
        _monitorOut = null;
        _monitorBuf = null;
    }

    // ----- Ses işleme (ses kartının iş parçacığında çalışır) -----

    private static float[] _mono = Array.Empty<float>();
    private static byte[] _bytes = Array.Empty<byte>();

    private static void OnData(object? sender, WaveInEventArgs e)
    {
        int bytesPerSample = _inFloat ? 4 : 2;
        int frames = e.BytesRecorded / (bytesPerSample * _inChannels);
        if (frames == 0) return;
        if (_mono.Length < frames) _mono = new float[frames];

        // Kanalların ortalaması → tek kanal
        for (int i = 0; i < frames; i++)
        {
            float sum = 0;
            for (int c = 0; c < _inChannels; c++)
            {
                int off = (i * _inChannels + c) * bytesPerSample;
                sum += _inFloat ? BitConverter.ToSingle(e.Buffer, off) : BitConverter.ToInt16(e.Buffer, off) / 32768f;
            }
            _mono[i] = sum / _inChannels;
        }

        Fx.Crackle = Settings.Crackle / 100f;
        Fx.Bass = Settings.Bass / 100f;
        float peak = Fx.Process(_mono, frames);
        Level = peak;

        Write(_outBuf, _outChannels, frames);
        if (_monitorBuf != null) Write(_monitorBuf, _monChannels, frames);
    }

    private static void Write(BufferedWaveProvider? buf, int channels, int frames)
    {
        if (buf == null) return;
        int n = frames * channels * 4;
        if (_bytes.Length < n) _bytes = new byte[n];
        for (int i = 0; i < frames; i++)
            for (int c = 0; c < channels; c++)
                BitConverter.TryWriteBytes(_bytes.AsSpan((i * channels + c) * 4, 4), _mono[i]);
        buf.AddSamples(_bytes, 0, n);
    }

    /// <summary>Vizor'un sade efekt zinciri: bas (kalınlaştırma + alçak frekans) ve cızırtı (yüksek frekans bozulma).</summary>
    private sealed class Effects
    {
        public float Crackle, Bass;
        private int _rate = 48000;
        private double _lp, _lp2, _hp;

        // Ton kaydırıcı (granüler, iki okuma kafası)
        private readonly float[] _pbuf = new float[8192];
        private int _pwrite;
        private double _pphase;
        private const double PWin = 1600.0;

        public void Reset(int rate)
        {
            _rate = rate;
            _lp = _lp2 = _hp = 0;
            Array.Clear(_pbuf);
            _pwrite = 0;
            _pphase = 0;
        }

        public float Process(float[] x, int n)
        {
            float b = Bass, c = Crackle;
            double aBass = 1.0 - Math.Exp(-2.0 * Math.PI * 200.0 / _rate);
            double aHigh = 1.0 - Math.Exp(-2.0 * Math.PI * 300.0 / _rate);
            double semis = -5.0 * b;
            double pitchRate = Math.Pow(2.0, semis / 12.0);
            double f = (1.0 - pitchRate) / PWin;
            bool doPitch = b >= 0.13f;
            float peak = 0;
            int L = _pbuf.Length;

            for (int i = 0; i < n; i++)
            {
                double s = x[i] * 4.5; // mikrofon genelde kısık gelir: sesi yükselt (sondaki sınırlayıcı patlamayı önler)

                if (b >= 0.01f)
                {
                    if (doPitch)
                    {
                        _pbuf[_pwrite] = (float)s;
                        double ph = _pphase;
                        double r1 = _pwrite - ph * PWin;
                        double r2 = _pwrite - ((ph + 0.5) % 1.0) * PWin;
                        double g1 = Math.Sin(Math.PI * ph);
                        double g2 = Math.Abs(Math.Cos(Math.PI * ph));
                        s = Interp(r1, L) * g1 + Interp(r2, L) * g2; // (Vizor'da ×0.85 sonra ÷0.85: birbirini götürür)
                        _pphase = (ph + f) % 1.0;
                        if (_pphase < 0) _pphase += 1.0;
                        _pwrite = (_pwrite + 1) % L;
                    }
                    _lp += aBass * (s - _lp);
                    _lp2 += aBass * (_lp - _lp2);
                    s += _lp2 * (11.0 * b);
                }

                if (c >= 0.01f)
                {
                    _hp += aHigh * (s - _hp);
                    double high = s - _hp;
                    double drive = 1.0 + c * 30.0;
                    double fuzz = Math.Tanh(high * drive) / Math.Tanh(drive) * 0.5;
                    double mix = 0.25 + 0.55 * c;
                    s = s * (1.0 - mix * 0.25) + fuzz * mix;
                }

                float y = (float)(Math.Tanh(s * 1.2) * 0.96); // yumuşak sınırlayıcı
                x[i] = y;
                float a = Math.Abs(y);
                if (a > peak) peak = a;
            }
            return peak;
        }

        private float Interp(double r, int L)
        {
            r %= L;
            if (r < 0) r += L;
            int i0 = (int)r;
            int i1 = (i0 + 1) % L;
            float fr = (float)(r - i0);
            return _pbuf[i0] * (1 - fr) + _pbuf[i1] * fr;
        }
    }
}
