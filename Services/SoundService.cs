using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace GameBooster.Services;

/// <summary>
/// Uygulama sesleri: tıklama, açma, kapama. Sesler dosyadan değil, kodda üretilir (kısa, yumuşak tonlar).
/// Varsayılan hoparlör/kulaklığa çalınır. Ses aygıtı sadece çalarken açık tutulur, 4 sn sessizlikten sonra kapanır
/// (sürekli açık bir ses akışı Windows'un uykuya geçmesini engelleyebilir).
/// </summary>
public static class SoundService
{
    public enum Sfx { Click, On, Off }

    private const int Rate = 48000;
    private static readonly Dictionary<Sfx, float[]> Clips = new()
    {
        [Sfx.Click] = MakeClick(),
        [Sfx.On] = MakeChime(740, 1109),
        [Sfx.Off] = MakeChime(1109, 740),
    };

    private static readonly object Gate = new();
    private static WasapiOut? _out;
    private static MixingSampleProvider? _mixer;
    private static Timer? _idle;
    private static Sfx? _lastSfx;
    private static DateTime _lastTime;
    private static int _mute;

    private static Models.GeneralSettings General => SettingsService.Current.General;

    public static void Click() => Play(Sfx.Click);
    public static void On() => Play(Sfx.On);
    public static void Off() => Play(Sfx.Off);
    public static void Toggle(bool on) => Play(on ? Sfx.On : Sfx.Off);

    /// <summary>
    /// Bu blok süresince ses çalma (ör. profil yüklenirken her ayar için ayrı ses çıkmasın,
    /// program açılırken ses değiştirici kendiliğinden başlarken ses çıkmasın).
    /// </summary>
    public static IDisposable Mute()
    {
        Interlocked.Increment(ref _mute);
        return new Unmute();
    }

    private sealed class Unmute : IDisposable
    {
        private int _done;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) == 0) Interlocked.Decrement(ref _mute);
        }
    }

    public static void Play(Sfx sfx, bool force = false)
    {
        if (!force && (!General.UiSounds || _mute > 0)) return;
        float vol = Math.Clamp(General.UiSoundVolume, 0, 100) / 100f;
        if (vol <= 0) return;

        lock (Gate)
        {
            // Aynı ses art arda gelirse (ör. anahtar tıklandı + servis de haber verdi) bir kez çal
            var now = DateTime.UtcNow;
            if (!force && _lastSfx == sfx && (now - _lastTime).TotalMilliseconds < 180) return;
            // Aç/kapa sesi tıklamanın hemen ardından gelirse tıklama zaten duyuldu, ikisi üst üste binmesin
            if (sfx == Sfx.Click && _lastSfx is Sfx.On or Sfx.Off && (now - _lastTime).TotalMilliseconds < 180) return;
            _lastSfx = sfx;
            _lastTime = now;

            try
            {
                EnsureOutput();
                _mixer!.AddMixerInput(new ClipProvider(Clips[sfx], vol * 0.55f));
                _idle?.Change(4000, Timeout.Infinite);
            }
            catch
            {
                CloseOutput(); // ses aygıtı yoksa / değiştiyse sessizce vazgeç
            }
        }
    }

    private static void EnsureOutput()
    {
        if (_out != null) return;
        using var en = new MMDeviceEnumerator();
        var dev = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Console);
        _mixer = new MixingSampleProvider(WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2)) { ReadFully = true };
        _out = new WasapiOut(dev, AudioClientShareMode.Shared, true, 40);
        _out.Init(_mixer);
        _out.Play();
        _idle ??= new Timer(_ => { lock (Gate) CloseOutput(); }, null, Timeout.Infinite, Timeout.Infinite);
    }

    private static void CloseOutput()
    {
        try { _out?.Stop(); } catch { }
        _out?.Dispose();
        _out = null;
        _mixer = null;
    }

    public static void Shutdown()
    {
        lock (Gate) CloseOutput();
        _idle?.Dispose();
    }

    // ----- Ses üretimi -----

    /// <summary>Kısa, yumuşak "tık": hızla sönen yüksek bir ton + çok az gürültü.</summary>
    private static float[] MakeClick()
    {
        int n = (int)(Rate * 0.028);
        var a = new float[n];
        var rnd = new Random(7);
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)Rate;
            double env = Math.Exp(-t / 0.0045);
            double attack = Math.Min(1, i / (Rate * 0.0008));
            double tone = Math.Sin(2 * Math.PI * 1900 * t) * 0.8 + Math.Sin(2 * Math.PI * 3800 * t) * 0.12;
            double noise = (rnd.NextDouble() * 2 - 1) * 0.15 * Math.Exp(-t / 0.0015);
            a[i] = (float)((tone + noise) * env * attack * 0.5);
        }
        return a;
    }

    /// <summary>İki notalı kısa ses: yükselen = açıldı, alçalan = kapandı.</summary>
    private static float[] MakeChime(double f1, double f2)
    {
        double d1 = 0.055, d2 = 0.11;
        int n1 = (int)(Rate * d1), n = (int)(Rate * (d1 + d2));
        var a = new float[n];
        for (int i = 0; i < n; i++)
        {
            bool first = i < n1;
            double f = first ? f1 : f2;
            double t = (first ? i : i - n1) / (double)Rate;
            double len = first ? d1 : d2;
            double attack = Math.Min(1, t / 0.004);
            double release = first ? Math.Min(1, (len - t) / 0.01) : Math.Exp(-t / 0.045);
            double v = Math.Sin(2 * Math.PI * f * t) + 0.18 * Math.Sin(2 * Math.PI * f * 2 * t) + 0.06 * Math.Sin(2 * Math.PI * f * 3 * t);
            a[i] = (float)(v * attack * Math.Max(0, release) * (first ? 0.32 : 0.4));
        }
        return a;
    }

    /// <summary>Tek kanallı sesi iki kanala çalar, bitince karıştırıcıdan kendiliğinden çıkar.</summary>
    private sealed class ClipProvider : ISampleProvider
    {
        private readonly float[] _clip;
        private readonly float _vol;
        private int _pos;

        public ClipProvider(float[] clip, float vol)
        {
            _clip = clip;
            _vol = vol;
        }

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2);

        public int Read(float[] buffer, int offset, int count)
        {
            int frames = Math.Min(count / 2, _clip.Length - _pos);
            for (int i = 0; i < frames; i++)
            {
                float v = _clip[_pos++] * _vol;
                buffer[offset + i * 2] = v;
                buffer[offset + i * 2 + 1] = v;
            }
            return frames * 2;
        }
    }
}
