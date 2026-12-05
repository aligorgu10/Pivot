using GameBooster.Models;
using GameBooster.Services.Tweaks;

namespace GameBooster.Services;

/// <summary>
/// Oyun Modunu yönetir: ayarları sırayla uygular, eski değerleri dosyaya kaydeder, kapatınca ters sırayla geri alır.
/// </summary>
public sealed class BoostService
{
    private readonly AppSettings _settings;

    public BoostService(AppSettings settings)
    {
        _settings = settings;
        Tweaks = new ITweak[]
        {
            new PowerPlanTweak(),
            new GameModeTweak(),
            new GameDvrTweak(),
            new BackgroundAppsTweak(),
        };
        CleanUpOldVersions();
    }

    public IReadOnlyList<ITweak> Tweaks { get; }
    public PerformanceSettings Settings => _settings.Performance;
    public bool IsActive => Settings.State.IsActive;

    public bool IsApplied(ITweak t) => Settings.State.Backups.ContainsKey(t.Id);

    /// <summary>Açılıyor / kapanıyor (arka planda çalışırken true).</summary>
    public bool Busy { get; private set; }

    /// <summary>Son aç/kapa işleminin satırları (sayfada gösterilir).</summary>
    public List<string> LastLog { get; private set; } = new();

    /// <summary>Durum değişince (sayfa, yan menü, tepsi menüsü güncellensin diye). Arayüz iş parçacığında çağrılır.</summary>
    public event Action? Changed;

    /// <summary>Oyun Modunu açar/kapatır. Arka planda çalışır, pencere donmaz.</summary>
    public async Task ToggleAsync()
    {
        if (Busy) return;
        Busy = true;
        Changed?.Invoke();
        try
        {
            Func<List<string>> action = IsActive ? Deactivate : Activate;
            LastLog = await Task.Run(action);
            SoundService.Toggle(IsActive);
        }
        catch (Exception ex)
        {
            LastLog = new() { "✗  " + ex.Message };
        }
        finally
        {
            Busy = false;
            Changed?.Invoke();
        }
    }

    public void Toggle() => _ = ToggleAsync();

    public List<string> Activate()
    {
        var log = new List<string>();
        foreach (var t in Tweaks.Where(t => !IsApplied(t)))
            Add(log, ApplyOne(t));
        Settings.State.IsActive = true;
        SettingsService.Save();
        return log;
    }

    public List<string> Deactivate()
    {
        var log = new List<string>();
        foreach (var t in Tweaks.Reverse().Where(IsApplied))
            Add(log, RevertOne(t));
        // Geri alınamayan kaldıysa Oyun Modu açık görünmeye devam eder, kullanıcı tekrar deneyebilir.
        Settings.State.IsActive = Settings.State.Backups.Count > 0;
        SettingsService.Save();
        return log;
    }

    /// <summary>Şu an yavaşlatılmış işlemler (Oyun Modu kapalıysa boş).</summary>
    public List<ThrottledProcess> ThrottledProcesses =>
        Settings.State.Backups.TryGetValue(BackgroundAppsTweak.TweakId, out var b)
            ? BackgroundAppsTweak.Parse(b)
            : new();

    /// <summary>Uygulamayı "Tam hızda çalışsın" listesine ekler; yavaşlatılmışsa hemen eski hızına döndürür.</summary>
    public void AddFullSpeedApp(string name)
    {
        name = ProcessCatalog.NormalizeName(name);
        if (name.Length == 0) return;
        if (!Settings.FullSpeedApps.Any(a => a.Equals(name, StringComparison.OrdinalIgnoreCase)))
            Settings.FullSpeedApps.Add(name);

        if (Settings.State.Backups.TryGetValue(BackgroundAppsTweak.TweakId, out var b))
        {
            var list = BackgroundAppsTweak.Parse(b);
            foreach (var e in list.Where(e => ProcessCatalog.MatchesApp(e.Name, name)))
                try { BackgroundAppsTweak.Restore(e); } catch { }
            list.RemoveAll(e => ProcessCatalog.MatchesApp(e.Name, name));
            Settings.State.Backups[BackgroundAppsTweak.TweakId] = System.Text.Json.JsonSerializer.Serialize(list);
        }
        SettingsService.Save();
    }

    public void RemoveFullSpeedApp(string name)
    {
        Settings.FullSpeedApps.RemoveAll(a => a.Equals(name, StringComparison.OrdinalIgnoreCase));
        SettingsService.Save();
    }

    /// <summary>
    /// Önceki sürümlerde Oyun Modunda olup artık olmayan ayarlar (görsel efektler, program kapatma, temp temizliği).
    /// Uygulanmış kalmışlarsa eski hallerine döndürülür, sonra kayıtları silinir.
    /// </summary>
    private void CleanUpOldVersions()
    {
        var backups = Settings.State.Backups;
        var known = Tweaks.Select(t => t.Id).ToHashSet();
        var stale = backups.Keys.Where(id => !known.Contains(id)).ToList();
        if (stale.Count == 0) return;

        if (backups.TryGetValue("visualfx", out var fx))
            try { new VisualEffectsTweak().Revert(fx, Settings); } catch { }

        foreach (var id in stale) backups.Remove(id);
        if (backups.Count == 0) Settings.State.IsActive = false;
        SettingsService.Save();
    }

    private string ApplyOne(ITweak t)
    {
        try
        {
            var result = t.Apply(Settings);
            Settings.State.Backups[t.Id] = result.Backup;
            SettingsService.Save(); // her adımdan sonra kaydet: program çökerse bile geri alınabilsin
            return "✓  " + result.Message;
        }
        catch (Exception ex)
        {
            return $"✗  {t.Title}: {ex.Message}";
        }
    }

    private string RevertOne(ITweak t)
    {
        try
        {
            var msg = t.Revert(Settings.State.Backups[t.Id], Settings);
            Settings.State.Backups.Remove(t.Id);
            SettingsService.Save();
            return msg.Length > 0 ? "↺  " + msg : "";
        }
        catch (Exception ex)
        {
            return $"✗  {t.Title} geri alınamadı: {ex.Message}";
        }
    }

    private static void Add(List<string> log, string line)
    {
        if (line.Length > 0) log.Add(line);
    }
}
