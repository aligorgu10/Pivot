using System.Windows;
using System.Windows.Threading;
using GameBooster.Models;

namespace GameBooster.Services;

/// <summary>
/// Otomatik profil: kullanıcının eklediği bir oyun açılınca seçilen profili yükler, oyun kapanınca önceki ayarlara döner.
///
/// Güvenlik (anti-cheat): oyun SADECE Windows'un işlem listesindeki ADA bakılarak tanınır (GameCatalog.AnyRunning).
/// Oyuna tutamaç açılmaz, belleği okunmaz, içine hiçbir şey enjekte edilmez, üstüne çizim yapılmaz.
/// Yüklenen profil yalnızca Windows/ekran kartı ayarlarını değiştirir (renk eğrisi, çözünürlük, güç planı...).
/// </summary>
public static class GameWatcher
{
    private static DispatcherTimer? _timer;
    private static GameRule? _active;
    private static SetupProfile? _before;
    private static string? _beforeActive;
    private static bool _working;

    public static GameRulesSettings Settings => SettingsService.Current.Games;

    /// <summary>Şu an açık olan (profili yüklenmiş) oyun.</summary>
    public static GameRule? Active => _active;

    public static event Action? Changed;

    public static void Start()
    {
        if (_timer != null) return;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _timer.Tick += async (_, _) => await TickAsync();
        _timer.Start();
    }

    /// <summary>Program kapanırken: oyun hâlâ açıksa bile önceki ayarlar geri yüklenmez (kullanıcı oyunda olabilir).</summary>
    public static void Stop() => _timer?.Stop();

    private static async Task TickAsync()
    {
        if (_working || ProfileService.Busy) return;
        _working = true;
        try
        {
            if (_active != null)
            {
                if (GameCatalog.AnyRunning(_active.Processes)) return;
                var game = _active;
                _active = null;
                if (Settings.RevertOnExit && _before != null)
                {
                    await ProfileService.ApplyAsync(_before, null, auto: true);
                    ProfileService.Settings.Active = _beforeActive;
                    SettingsService.Save();
                    ToastService.Show($"{game.Name} kapandı", "Ayarlar oyundan önceki haline döndü.", ToastService.Kind.Info);
                }
                _before = null;
                Changed?.Invoke();
                return;
            }

            if (!Settings.Enabled) return;
            foreach (var rule in Settings.Rules)
            {
                if (!rule.Enabled || rule.Profile == null || !GameCatalog.AnyRunning(rule.Processes)) continue;
                var profile = ProfileService.Settings.Items.FirstOrDefault(p => p.Name == rule.Profile);
                if (profile == null) continue;

                // Geri dönebilmek için şu anki hali, profilin değiştireceği bölümlerle birlikte sakla
                _beforeActive = ProfileService.Settings.Active;
                _before = ProfileService.Capture(ProfileService.SnapshotPrefix + "önce");
                _before.IncludeColor = profile.IncludeColor;
                _before.IncludeEye = profile.IncludeEye;
                _before.IncludeCrosshair = profile.IncludeCrosshair;
                _before.IncludeVoice = profile.IncludeVoice;
                _before.IncludeBoost = profile.IncludeBoost;
                _before.IncludeResolution = profile.IncludeResolution && _before.Resolution != null;

                _active = rule;
                Changed?.Invoke();
                var log = await ProfileService.ApplyAsync(profile, null, auto: true);
                bool warn = log.Any(l => l.StartsWith("✗") || l.StartsWith("⚠"));
                ToastService.Show($"{rule.Name} algılandı", $"\"{profile.Name}\" profili yüklendi." + (warn ? " Bazı ayarlar uygulanamadı." : ""),
                    warn ? ToastService.Kind.Warning : ToastService.Kind.Success);
                break;
            }
        }
        catch
        {
            // İzleyici asla programı düşürmesin
        }
        finally
        {
            _working = false;
        }
    }

    /// <summary>İşlem adı girişini temizler: "C:\...\Oyun.exe" → "Oyun".</summary>
    public static string CleanProcessName(string input)
    {
        input = input.Trim().Trim('"');
        try { input = System.IO.Path.GetFileName(input); } catch { }
        return ProcessCatalog.NormalizeName(input);
    }
}
