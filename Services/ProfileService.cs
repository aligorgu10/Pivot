using System.Windows;
using GameBooster.Models;
using GameBooster.Views;

namespace GameBooster.Services;

/// <summary>
/// Profiller: o anki kurulumun tamamını (görüntü, göz koruma, crosshair, ses efekti, Oyun Modu, çözünürlük)
/// bir isimle kaydeder ve tek tıkla geri yükler. Vizor'daki "Profiller" sayfasının genişletilmiş hali.
/// </summary>
public static class ProfileService
{
    public static ProfileSettings Settings => SettingsService.Current.Profiles;
    public static bool Busy { get; private set; }

    public static event Action? Changed;

    /// <summary>Şu anki ayarların anlık görüntüsü (kaydetmeden).</summary>
    public static SetupProfile Capture(string name)
    {
        var s = SettingsService.Current;
        var cur = DisplayService.GetTargetMonitor() is { } m ? DisplayService.GetCurrentMode(m.DeviceName) : null;
        ResolutionProfile? res = null;
        if (cur != null)
        {
            // Bu çözünürlük için Çözünürlük sayfasında bir profil varsa onun gerdirme ayarını al
            var match = s.Resolution.Profiles.FirstOrDefault(p => p.Width == cur.Width && p.Height == cur.Height && p.Hz == cur.Hz);
            res = new ResolutionProfile
            {
                Name = match?.Name ?? cur.ToString(), Width = cur.Width, Height = cur.Height, Hz = cur.Hz,
                Stretch = match?.Stretch ?? true,
            };
        }

        return new SetupProfile
        {
            Name = name,
            Saved = DateTime.Now,
            FilterOn = s.Color.FilterOn,
            Color = s.Color.Applied?.Clone(),
            ColorName = s.Color.AppliedName,
            EyeOn = s.Eye.Enabled,
            EyeStrength = s.Eye.Strength,
            CrosshairOn = s.Crosshair.Enabled,
            Crosshair = s.Crosshair.Current.Clone(),
            VoiceOn = VoiceService.Running,
            Crackle = s.Voice.Crackle,
            Bass = s.Voice.Bass,
            BoostOn = App.Boost.IsActive,
            Resolution = res,
        };
    }

    /// <summary>Profili kaydeder (aynı isim varsa üzerine yazar).</summary>
    public static void Save(SetupProfile p)
    {
        var i = Settings.Items.FindIndex(x => x.Name.Equals(p.Name, StringComparison.OrdinalIgnoreCase));
        if (i >= 0) Settings.Items[i] = p;
        else Settings.Items.Add(p);
        Settings.Active = p.Name;
        SettingsService.Save();
        Changed?.Invoke();
    }

    public static void Delete(string name)
    {
        Settings.Items.RemoveAll(x => x.Name == name);
        if (Settings.Active == name) Settings.Active = null;
        SettingsService.Save();
        Changed?.Invoke();
    }

    public static void Rename(string oldName, string newName)
    {
        var p = Settings.Items.FirstOrDefault(x => x.Name == oldName);
        if (p == null) return;
        p.Name = newName;
        if (Settings.Active == oldName) Settings.Active = newName;
        SettingsService.Save();
        Changed?.Invoke();
    }

    /// <summary>Profili yükler. Dönen satırlar kullanıcıya gösterilir.</summary>
    /// <param name="auto">Oyun açılınca/kapanınca: çözünürlük onay penceresiz uygulanır, ses çıkmaz.</param>
    public static async Task<List<string>> ApplyAsync(SetupProfile p, Window? owner, bool auto = false)
    {
        var log = new List<string>();
        if (Busy) return log;
        Busy = true;
        Changed?.Invoke();
        var s = SettingsService.Current;
        var mute = SoundService.Mute(); // her ayar için ayrı ses çıkmasın, sonda tek "açıldı" sesi
        try
        {
            if (p.IncludeColor)
            {
                s.Color.Applied = p.Color?.Clone();
                s.Color.AppliedName = p.ColorName;
                s.Color.FilterOn = p.FilterOn;
                var w = ColorService.Refresh();
                log.Add(w.Count == 0
                    ? $"✓  Görüntü: {(p.FilterOn ? p.ColorName ?? (p.Color == null ? "NVIDIA ayarların" : "kendi ayarın") : "filtre kapalı")}"
                    : "⚠  Görüntü: " + string.Join(" ", w));
            }

            if (p.IncludeEye)
            {
                s.Eye.Strength = p.EyeStrength;
                ColorService.SetEye(p.EyeOn);
                log.Add($"✓  Göz koruma: {(p.EyeOn ? $"açık, güç %{p.EyeStrength}" : "kapalı")}");
            }

            if (p.IncludeCrosshair)
            {
                if (p.Crosshair != null) CopySpec(p.Crosshair, s.Crosshair.Current);
                CrosshairService.SetEnabled(p.CrosshairOn);
                CrosshairService.Redraw();
                log.Add($"✓  Crosshair: {(p.CrosshairOn ? p.Crosshair?.Name ?? "açık" : "kapalı")}");
            }

            if (p.IncludeVoice)
            {
                s.Voice.Crackle = p.Crackle;
                s.Voice.Bass = p.Bass;
                try
                {
                    if (p.VoiceOn && !VoiceService.Running) VoiceService.Start();
                    else if (!p.VoiceOn && VoiceService.Running) VoiceService.Stop();
                    log.Add($"✓  Ses değiştirici: {(p.VoiceOn ? "açık" : "kapalı")} · cızırtı %{p.Crackle}, bas %{p.Bass}");
                }
                catch (Exception ex)
                {
                    log.Add("✗  Ses değiştirici: " + ex.Message);
                }
                VoiceService.NotifyChanged();
            }

            if (p.IncludeBoost && p.BoostOn != App.Boost.IsActive)
            {
                await App.Boost.ToggleAsync();
                log.Add($"✓  Oyun Modu: {(App.Boost.IsActive ? "açık" : "kapalı")}");
            }
            else if (p.IncludeBoost)
            {
                log.Add($"✓  Oyun Modu: zaten {(p.BoostOn ? "açık" : "kapalı")}");
            }

            if (p.IncludeResolution && p.Resolution != null)
                log.Add(auto ? ResolutionFlow.ApplyDirect(p.Resolution) : ResolutionFlow.Apply(p.Resolution, owner));

            if (!p.Name.StartsWith(SnapshotPrefix, StringComparison.Ordinal)) Settings.Active = p.Name;
            SettingsService.Save();
        }
        finally
        {
            mute.Dispose();
            Busy = false;
            Changed?.Invoke();
        }
        if (!auto) SoundService.On();
        return log;
    }

    /// <summary>Otomatik profilin "oyundan önceki hali" anlık görüntüsünün ad öneki (kayıtlı profil değildir).</summary>
    public const string SnapshotPrefix = "\u0001";

    // ===================== Paylaşım kodu =====================

    private const string CodePrefix = "PIVOT1:";

    /// <summary>Profili arkadaşa gönderilebilir kısa bir koda çevirir (sıkıştırılmış JSON, base64).</summary>
    public static string ToCode(SetupProfile p)
    {
        var json = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(p);
        using var ms = new System.IO.MemoryStream();
        using (var z = new System.IO.Compression.BrotliStream(ms, System.IO.Compression.CompressionLevel.SmallestSize))
            z.Write(json);
        return CodePrefix + Convert.ToBase64String(ms.ToArray());
    }

    /// <summary>Koddan profil okur. Kod geçersizse null.</summary>
    public static SetupProfile? FromCode(string code)
    {
        try
        {
            code = code.Trim();
            if (!code.StartsWith(CodePrefix, StringComparison.OrdinalIgnoreCase)) return null;
            var data = Convert.FromBase64String(code[CodePrefix.Length..].Trim());
            using var z = new System.IO.Compression.BrotliStream(new System.IO.MemoryStream(data), System.IO.Compression.CompressionMode.Decompress);
            using var outMs = new System.IO.MemoryStream();
            z.CopyTo(outMs);
            var p = System.Text.Json.JsonSerializer.Deserialize<SetupProfile>(outMs.ToArray());
            if (p == null) return null;
            // Güvenlik: değerleri makul aralıklara sıkıştır (bozuk/kasıtlı kodla ekran bozulmasın)
            p.Name = (p.Name ?? "").Trim();
            if (p.Name.Length == 0 || p.Name.Length > 40) p.Name = "Paylaşılan profil";
            p.EyeStrength = Math.Clamp(p.EyeStrength, 0, 100);
            p.Crackle = Math.Clamp(p.Crackle, 0, 100);
            p.Bass = Math.Clamp(p.Bass, 0, 100);
            if (p.Color is { } c)
            {
                c.Vibrance = Math.Clamp(c.Vibrance, 0, 100);
                c.Brightness = Math.Clamp(c.Brightness, 0, 100);
                c.Contrast = Math.Clamp(c.Contrast, 0, 100);
                c.Gamma = Math.Clamp(c.Gamma, 0.3, 2.8);
                c.Temperature = Math.Clamp(c.Temperature, 1900, 10000);
                c.Hue = Math.Clamp(c.Hue, 0, 359);
            }
            if (p.Crosshair is { } x)
            {
                x.Size = Math.Clamp(x.Size, 1, 60);
                x.Thickness = Math.Clamp(x.Thickness, 1, 20);
                x.Gap = Math.Clamp(x.Gap, 0, 40);
                x.Opacity = Math.Clamp(x.Opacity, 0, 100);
                x.OutlineThickness = Math.Clamp(x.OutlineThickness, 0, 5);
                x.Name = string.IsNullOrWhiteSpace(x.Name) ? "Paylaşılan" : x.Name.Trim()[..Math.Min(x.Name.Trim().Length, 30)];
                try { System.Windows.Media.ColorConverter.ConvertFromString(x.Color); }
                catch { x.Color = "#00FF00"; }
            }
            if (p.Resolution is { } r && (r.Width < 640 || r.Height < 480 || r.Width > 8000 || r.Height > 5000 || r.Hz is < 24 or > 600))
            {
                p.Resolution = null;
                p.IncludeResolution = false;
            }
            p.Saved = DateTime.Now;
            return p;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Crosshair ayarlarını mevcut nesneye kopyalar (Crosshair sayfası aynı nesneyi kullanıyor).</summary>
    private static void CopySpec(CrosshairSpec from, CrosshairSpec to)
    {
        to.Name = from.Name;
        to.Shape = from.Shape;
        to.Color = from.Color;
        to.Size = from.Size;
        to.Thickness = from.Thickness;
        to.Gap = from.Gap;
        to.Opacity = from.Opacity;
        to.Outline = from.Outline;
        to.OutlineThickness = from.OutlineThickness;
        to.CenterDot = from.CenterDot;
    }

    /// <summary>Kart üzerindeki kısa özet: "Oyun · Göz kapalı · Crosshair: Klasik Artı · 1440×1080".</summary>
    public static string Summary(SetupProfile p)
    {
        var parts = new List<string>();
        if (p.IncludeColor) parts.Add(p.FilterOn ? $"Görüntü: {p.ColorName ?? (p.Color == null ? "NVIDIA" : "kendi ayarın")}" : "Filtre kapalı");
        if (p.IncludeEye) parts.Add(p.EyeOn ? $"Göz koruma %{p.EyeStrength}" : "Göz koruma kapalı");
        if (p.IncludeCrosshair) parts.Add(p.CrosshairOn ? $"Crosshair: {p.Crosshair?.Name}" : "Crosshair kapalı");
        if (p.IncludeVoice) parts.Add(p.VoiceOn ? $"Ses efekti açık (cızırtı %{p.Crackle}, bas %{p.Bass})" : "Ses efekti kapalı");
        if (p.IncludeBoost) parts.Add(p.BoostOn ? "Oyun Modu açık" : "Oyun Modu kapalı");
        if (p.IncludeResolution && p.Resolution != null)
            parts.Add($"{p.Resolution.Width}×{p.Resolution.Height} · {p.Resolution.Hz} Hz" + (p.Resolution.Stretch ? "" : " (siyah boşluk)"));
        return string.Join("  ·  ", parts);
    }
}
