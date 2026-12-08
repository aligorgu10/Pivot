using System.Windows;
using GameBooster.Models;
using GameBooster.Services;

namespace GameBooster.Views;

/// <summary>
/// Bir çözünürlük profilini güvenle uygular: önce kalıcı kaydetmeden dener, ölçeklemeyi (gerdir / siyah boşluk) ayarlar,
/// 15 saniyelik onay penceresi açar; "Koru" denmezse çözünürlüğü ve ölçeklemeyi eski haline döndürür.
/// Çözünürlük sayfası ve Profiller birlikte kullanır.
/// </summary>
public static class ResolutionFlow
{
    private static bool _busy;

    public static bool Busy => _busy;

    /// <summary>Profili uygular. Dönen metin kullanıcıya gösterilir.</summary>
    public static string Apply(ResolutionProfile p, Window? owner)
    {
        if (_busy) return "Başka bir çözünürlük değişikliği sürüyor.";
        var monitor = DisplayService.GetTargetMonitor();
        if (monitor == null) return "✗  Monitör bulunamadı";

        var device = monitor.DeviceName;
        var modes = DisplayService.GetModes(device);
        var service = new ResolutionService(SettingsService.Current.Resolution, device, modes);
        var target = new DisplayMode(p.Width, p.Height, p.Hz);
        bool needsScaling = service.NeedsScaling(target);
        if (!modes.Contains(target))
        {
            // Listede yok: NVIDIA ile özel çözünürlük olarak oluştur (dene → onay → kaydet)
            var created = CreateCustom(p, target, device, service, owner);
            if (created != null) return created;
            if (!DisplayService.GetModes(device).Contains(target))
                return $"✗  {target} oluşturuldu ama Windows listesinde görünmüyor. Bilgisayarı yeniden başlatıp tekrar dene.";

            // Kullanıcı zaten onayladı: tekrar sormadan Windows'a kalıcı yaz ve ölçeklemeyi ayarla
            int fo = needsScaling && p.Stretch ? DisplayService.DMDFO_STRETCH : DisplayService.DMDFO_DEFAULT;
            var err = DisplayService.GetCurrentMode(device) == target ? null : DisplayService.ApplyTemporarily(device, target, fo);
            err ??= DisplayService.Save(device, target, fo);
            if (err != null) return "✗  " + err;
            var scaling = needsScaling ? service.ApplyScaling(target, p.Stretch) : "";
            return $"✓  {target} NVIDIA ile oluşturuldu ve {p.Name} uygulandı" + (scaling.Length > 0 ? "\n" + scaling : "");
        }

        var old = DisplayService.GetCurrentMode(device);
        if (old == target)
        {
            // Aynı çözünürlük: sadece ölçeklemeyi tazele (ör. siyah boşluk varsa gerdir)
            return needsScaling ? service.ApplyScaling(target, p.Stretch) : $"Zaten {target} çözünürlüğündesin.";
        }

        _busy = true;
        try
        {
            // 0) Geri dönebilmek için şu anki durumu kaydet
            service.RememberNativeState();
            var before = DisplayConfig.Query(device);

            // 1) Dene (kalıcı kaydetmeden) ve ölçeklemeyi ayarla
            int fixedOutput = needsScaling && p.Stretch ? DisplayService.DMDFO_STRETCH : DisplayService.DMDFO_DEFAULT;
            var error = DisplayService.ApplyTemporarily(device, target, fixedOutput);
            if (error != null) return "✗  " + error;
            var note = needsScaling ? service.ApplyScaling(target, p.Stretch) : service.RestoreNativeScaling();

            // 2) Onay iste: 15 saniye içinde "Koru" denmezse false döner
            var dialog = new ConfirmResolutionWindow(target);
            if (owner is { IsVisible: true }) dialog.Owner = owner;
            else dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            bool keep = dialog.ShowDialog() == true;

            // 3) Onaylandıysa kalıcı yap, değilse çözünürlüğü ve ölçeklemeyi eskiye döndür
            if (keep)
            {
                error = DisplayService.Save(device, target, fixedOutput);
                return error == null
                    ? $"✓  {p.Name} uygulandı ({target})" + (note.Length > 0 ? "\n" + note : "")
                    : "✗  " + error;
            }
            if (old != null)
            {
                error = DisplayService.ApplyTemporarily(device, old);
                if (error == null && before != null) error = DisplayConfig.Restore(before);
                return error == null ? $"↺  Eski çözünürlüğe ve ölçeklemeye dönüldü ({old})" : "✗  Geri dönülemedi: " + error;
            }
            return "↺  Onaylanmadı";
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>
    /// Oyun açılınca/kapanınca (otomatik profil) kullanılır: onay penceresi AÇMAZ. Sadece Windows listesinde
    /// zaten bulunan (yani daha önce çalıştığı görülmüş) çözünürlükleri uygular; yeni özel çözünürlük oluşturmaz.
    /// </summary>
    public static string ApplyDirect(ResolutionProfile p)
    {
        if (_busy) return "Başka bir çözünürlük değişikliği sürüyor.";
        var monitor = DisplayService.GetTargetMonitor();
        if (monitor == null) return "✗  Monitör bulunamadı";
        var device = monitor.DeviceName;
        var modes = DisplayService.GetModes(device);
        var service = new ResolutionService(SettingsService.Current.Resolution, device, modes);
        var target = new DisplayMode(p.Width, p.Height, p.Hz);
        if (!modes.Contains(target))
            return $"⚠  {target} bu monitörün listesinde yok; otomatik modda atlandı (Çözünürlük sayfasından bir kez elle uygula).";

        bool needsScaling = service.NeedsScaling(target);
        if (DisplayService.GetCurrentMode(device) == target)
            return needsScaling ? service.ApplyScaling(target, p.Stretch) : $"✓  Zaten {target}";

        _busy = true;
        try
        {
            service.RememberNativeState();
            int fo = needsScaling && p.Stretch ? DisplayService.DMDFO_STRETCH : DisplayService.DMDFO_DEFAULT;
            var err = DisplayService.ApplyTemporarily(device, target, fo);
            if (err != null) return "✗  " + err;
            var note = needsScaling ? service.ApplyScaling(target, p.Stretch) : service.RestoreNativeScaling();
            err = DisplayService.Save(device, target, fo);
            return err == null ? $"✓  Çözünürlük: {target}" + (note.Length > 0 ? " · " + note : "") : "✗  " + err;
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>
    /// Monitör listesinde olmayan çözünürlüğü NVIDIA sürücüsüyle oluşturur. Önce dener, 15 sn onay ister,
    /// "Koru" denirse sürücüye kaydeder. Başarılıysa null döner (ardından normal uygulama akışı devam eder).
    /// </summary>
    private static string? CreateCustom(ResolutionProfile p, DisplayMode target, string device, ResolutionService service, Window? owner)
    {
        var (pw, ph) = service.NativeSize;
        var problem = HardwareInfo.CustomResolutionProblem(DisplayService.GetMonitors().FirstOrDefault(m => m.DeviceName == device), pw, ph, target.Hz);
        if (problem != null)
            return $"✗  {target} monitörün listesinde yok ve oluşturulamıyor: {problem}.";

        _busy = true;
        try
        {
            service.RememberNativeState();
            var old = DisplayService.GetCurrentMode(device);
            var before = DisplayConfig.Query(device);
            var (nw, nh) = service.NativeSize;

            var error = NvApi.TryCustomResolution(device, target.Width, target.Height, target.Hz, nw, nh);
            if (error != null) return "✗  " + error;

            var dialog = new ConfirmResolutionWindow(target);
            if (owner is { IsVisible: true }) dialog.Owner = owner;
            else dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            bool keep = dialog.ShowDialog() == true;

            if (!keep)
            {
                NvApi.RevertCustomResolution(device);
                if (old != null && DisplayService.GetCurrentMode(device) != old) DisplayService.ApplyTemporarily(device, old);
                if (before != null) DisplayConfig.Restore(before);
                return $"↺  {p.Name} onaylanmadı, eski çözünürlüğe dönüldü";
            }

            error = NvApi.SaveCustomResolution(device);
            if (error != null)
            {
                NvApi.RevertCustomResolution(device);
                return "✗  " + error;
            }
            return null;
        }
        finally
        {
            _busy = false;
        }
    }
}
