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
    public static async Task<List<string>> ApplyAsync(SetupProfile p, Window? owner)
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
                log.Add(ResolutionFlow.Apply(p.Resolution, owner));

            Settings.Active = p.Name;
            SettingsService.Save();
        }
        finally
        {
            mute.Dispose();
            Busy = false;
            Changed?.Invoke();
        }
        SoundService.On();
        return log;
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
