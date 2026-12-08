using System.Globalization;
using System.Windows.Threading;

namespace GameBooster.Services;

/// <summary>
/// Göz koruma zamanlayıcısı: belirlenen saatte (ör. 21:00) açar, bitiş saatinde (ör. 07:00) kapatır.
/// Sadece saat sınırını geçerken bir kez değiştirir; arada elle açıp kapatırsan ona dokunmaz.
/// </summary>
public static class EyeSchedule
{
    private static DispatcherTimer? _timer;
    private static bool? _lastIn;

    private static Models.EyeSettings Eye => SettingsService.Current.Eye;

    public static void Start()
    {
        if (_timer != null) return;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        Tick();
    }

    /// <summary>Ayar değişince: bir sonraki kontrolde şu anki duruma göre hemen uygula.</summary>
    public static void Reset()
    {
        _lastIn = null;
        Tick();
    }

    public static bool TryParse(string s, out TimeSpan t) =>
        TimeSpan.TryParseExact(s.Trim(), new[] { @"h\:mm", @"hh\:mm" }, CultureInfo.InvariantCulture, out t);

    public static bool InWindow(DateTime now)
    {
        if (!TryParse(Eye.From, out var from) || !TryParse(Eye.To, out var to) || from == to) return false;
        var t = now.TimeOfDay;
        return from < to ? t >= from && t < to : t >= from || t < to; // gece yarısını geçen aralık
    }

    private static void Tick()
    {
        if (!Eye.Schedule)
        {
            _lastIn = null;
            return;
        }
        bool inside = InWindow(DateTime.Now);
        if (_lastIn == inside) return;
        bool first = _lastIn == null;
        _lastIn = inside;
        if (inside == Eye.Enabled) return;
        if (first && !inside) return; // açılışta aralık dışındaysak kullanıcının seçimine dokunma
        using (SoundService.Mute()) ColorService.SetEye(inside);
        ToastService.Show(inside ? "Göz koruma açıldı" : "Göz koruma kapandı", $"Zamanlayıcı: {Eye.From} – {Eye.To}");
    }
}
