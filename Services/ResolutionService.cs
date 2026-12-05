using GameBooster.Models;

namespace GameBooster.Services;

/// <summary>
/// Çözünürlük değiştirirken ölçeklemeyi (Gerdir / Siyah boşluk) yönetir.
///
/// Neden gerekli: Monitör 1440×1080 gibi bir modu kendisi destekliyorsa ekran kartı görüntüyü o boyutta gönderir,
/// büyütmeyi monitör yapar ve oranı koruyup yanlara siyah bant koyar. Gerdirmek için büyütmeyi ekran kartına
/// yaptırırız: monitöre her zaman doğal çözünürlük (ör. 1920×1080) gönderilir, görüntü ekran kartında gerilir.
/// </summary>
public sealed class ResolutionService
{
    private readonly ResolutionSettings _settings;
    private readonly string _device;

    public ResolutionService(ResolutionSettings settings, string device, IReadOnlyList<DisplayMode> modes)
    {
        _settings = settings;
        _device = device;
        // Hatırlanan doğal sinyal/ölçekleme başka bir monitöre aitse kullanılmasın
        if (_settings.NativeDevice != device)
        {
            _settings.NativeDevice = device;
            _settings.NativeScaling = null;
            _settings.NativeTargetModes.Clear();
        }
        // Monitörün doğal çözünürlüğü; okunamazsa listedeki en büyük mod
        NativeSize = DisplayConfig.GetNativeSize(device)
                     ?? modes.OrderByDescending(m => m.Width * m.Height).Select(m => (m.Width, m.Height)).FirstOrDefault();
    }

    public (int Width, int Height) NativeSize { get; }

    /// <summary>Bu çözünürlük monitörün oranından farklı mı (yani gerdirme/siyah boşluk söz konusu mu)?</summary>
    public bool NeedsScaling(DisplayMode m) =>
        NativeSize.Width > 0 && (long)m.Width * NativeSize.Height != (long)m.Height * NativeSize.Width;

    /// <summary>
    /// Bir değişiklik yapmadan önce çağrılır: monitörün doğal sinyal ayarlarını ve normal ölçeklemeyi hatırlar.
    /// </summary>
    public void RememberNativeState()
    {
        var snap = DisplayConfig.Query(_device);
        var current = DisplayService.GetCurrentMode(_device);
        if (snap == null || current == null) return;

        // Monitöre doğal çözünürlükte sinyal gidiyorsa bu sinyalin ayarlarını Hz'ine göre sakla
        if (snap.TargetMode is { } target && DisplayConfig.SizeOf(target) == NativeSize)
        {
            var path = snap.Path.targetInfo;
            int hz = path.refreshDenominator == 0 ? current.Hz
                : (int)Math.Round(path.refreshNumerator / (double)path.refreshDenominator);
            _settings.NativeTargetModes[hz] = new[] { target.a, target.b, target.c, target.d, target.e, target.f };
        }

        // Şu an normal oranlı bir çözünürlükteysek, bu ölçekleme "normal" olandır (sonra buna dönülecek)
        if (!NeedsScaling(current)) _settings.NativeScaling = snap.Scaling;

        SettingsService.Save();
    }

    /// <summary>Gerdir veya siyah boşluk ölçeklemesini ekran kartında uygular.</summary>
    /// <returns>Kullanıcıya gösterilecek sonuç.</returns>
    public string ApplyScaling(DisplayMode mode, bool stretch)
    {
        uint wanted = stretch ? DisplayConfig.ScalingStretched : DisplayConfig.ScalingAspectRatio;
        var label = stretch ? "gerdir (tam ekran)" : "siyah boşluk (oran korunur)";

        var snap = DisplayConfig.Query(_device);
        if (snap == null) return "⚠  Ölçekleme okunamadı";

        if (!IsScaledOnGpu(snap, wanted))
        {
            var error = DisplayConfig.SetScaling(_device, wanted, FindNativeTarget(mode.Hz));
            if (error != null) return "⚠  " + error;
            snap = DisplayConfig.Query(_device);
        }

        if (snap != null && IsScaledOnGpu(snap, wanted))
        {
            var t = snap.Path.targetInfo;
            int hz = t.refreshDenominator == 0 ? 0 : (int)Math.Round(t.refreshNumerator / (double)t.refreshDenominator);
            return $"Ölçekleme: {label} · ekran kartı monitöre {NativeSize.Width}×{NativeSize.Height} · {hz} Hz gönderiyor";
        }

        var size = snap?.TargetSize is { } s ? $"{s.Width}×{s.Height}" : "?";
        return $"⚠  Sürücü ölçeklemeyi uygulamadı (şu an: {DisplayConfig.ScalingName(snap?.Scaling)}, monitöre giden: {size})";
    }

    /// <summary>Normal çözünürlüğe dönünce ölçeklemeyi eski haline getirir.</summary>
    /// <returns>Kullanıcıya gösterilecek sonuç; değişiklik gerekmediyse boş.</returns>
    public string RestoreNativeScaling()
    {
        if (_settings.NativeScaling is not uint wanted) return "";
        var snap = DisplayConfig.Query(_device);
        if (snap == null || snap.Scaling == wanted) return "";

        var error = DisplayConfig.SetScaling(_device, wanted, null);
        return error == null ? $"Ölçekleme eski haline döndü ({DisplayConfig.ScalingName(wanted)})" : "⚠  " + error;
    }

    /// <summary>İstenen ölçekleme aktif mi ve büyütmeyi ekran kartı mı yapıyor (monitöre doğal çözünürlük gidiyor mu)?</summary>
    private bool IsScaledOnGpu(DisplayConfig.Snapshot snap, uint wanted) =>
        snap.Scaling == wanted && snap.TargetSize == NativeSize;

    /// <summary>Doğal çözünürlükteki sinyal ayarı: önce aynı Hz, yoksa en yüksek Hz.</summary>
    private DisplayConfig.ModeInfo? FindNativeTarget(int hz)
    {
        var modes = _settings.NativeTargetModes;
        if (modes.Count == 0) return null;
        var v = modes.TryGetValue(hz, out var exact) ? exact : modes[modes.Keys.Max()];
        if (v.Length != 6) return null;
        return new DisplayConfig.ModeInfo { infoType = 2, a = v[0], b = v[1], c = v[2], d = v[3], e = v[4], f = v[5] };
    }
}
