using System.Runtime.InteropServices;
using System.Text.Json;
using GameBooster.Models;
using static GameBooster.Services.NativeMethods;

namespace GameBooster.Services.Tweaks;

/// <summary>
/// Windows animasyonlarını, gölgeleri ve saydamlığı kapatır.
/// Artık Oyun Modunda kullanılmıyor; sadece eski sürümde kapatılmış efektleri geri açmak için duruyor.
/// </summary>
public sealed class VisualEffectsTweak : ITweak
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    // (okuma kodu, yazma kodu): Windows'un SystemParametersInfo ayar numaraları
    private static readonly (uint Get, uint Set)[] Effects =
    {
        (0x1042, 0x1043), // pencere içi animasyonlar
        (0x1002, 0x1003), // menü animasyonu
        (0x1004, 0x1005), // açılır liste animasyonu
        (0x1006, 0x1007), // listelerde yumuşak kaydırma
        (0x1016, 0x1017), // ipucu animasyonu
        (0x1014, 0x1015), // seçim solması
        (0x1024, 0x1025), // pencere gölgeleri
        (0x101A, 0x101B), // fare imleci gölgesi
    };
    private const uint SPI_GETANIMATION = 0x0048, SPI_SETANIMATION = 0x0049; // küçült/büyüt animasyonu

    public string Id => "visualfx";
    public string Title => "Görsel efektler";
    public string Description =>
        "Pencere animasyonlarını, gölgeleri ve saydamlığı kapatır. Masaüstü daha sade görünür, sistem biraz hafifler.";

    private sealed class Backup
    {
        public Dictionary<uint, int> Effects { get; set; } = new();
        public int? MinAnimate { get; set; }
        public RegBackup? Transparency { get; set; }
    }

    public TweakResult Apply(PerformanceSettings settings)
    {
        var b = new Backup();
        foreach (var (get, set) in Effects)
        {
            int value = 0;
            if (SystemParametersInfo(get, 0, ref value, 0)) b.Effects[set] = value;
        }
        var anim = new ANIMATIONINFO { cbSize = (uint)Marshal.SizeOf<ANIMATIONINFO>() };
        if (SystemParametersInfo(SPI_GETANIMATION, anim.cbSize, ref anim, 0)) b.MinAnimate = anim.iMinAnimate;
        b.Transparency = RegistryHelper.Read(PersonalizeKey, "EnableTransparency");

        // Hepsini kapat
        foreach (var set in b.Effects.Keys)
            SystemParametersInfo(set, 0, IntPtr.Zero, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
        if (b.MinAnimate != null)
        {
            anim.iMinAnimate = 0;
            SystemParametersInfo(SPI_SETANIMATION, anim.cbSize, ref anim, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
        }
        RegistryHelper.SetDword(PersonalizeKey, "EnableTransparency", 0);
        BroadcastThemeChange();

        return new TweakResult(JsonSerializer.Serialize(b), "Animasyonlar, gölgeler ve saydamlık kapatıldı");
    }

    public string Revert(string backup, PerformanceSettings settings)
    {
        var b = JsonSerializer.Deserialize<Backup>(backup) ?? new Backup();
        foreach (var (set, value) in b.Effects)
            SystemParametersInfo(set, 0, new IntPtr(value), SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
        if (b.MinAnimate is int min)
        {
            var anim = new ANIMATIONINFO { cbSize = (uint)Marshal.SizeOf<ANIMATIONINFO>(), iMinAnimate = min };
            SystemParametersInfo(SPI_SETANIMATION, anim.cbSize, ref anim, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
        }
        if (b.Transparency != null) RegistryHelper.Restore(b.Transparency);
        BroadcastThemeChange();
        return "Görsel efektler eski haline döndü";
    }
}
