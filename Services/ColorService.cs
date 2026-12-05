using System.Diagnostics;
using System.Runtime.InteropServices;
using GameBooster.Models;
using Microsoft.Win32;

namespace GameBooster.Services;

/// <summary>
/// Ana monitörün renklerini ayarlar.
/// - Renk canlılığı ve ton: NVIDIA sürücüsü (NVAPI), NVIDIA Denetim Masası ile aynı ayar.
/// - Parlaklık, kontrast, gamma, renk sıcaklığı: Windows'un renk eğrisi (gamma ramp).
///   NVIDIA Denetim Masası'nda zaten bir parlaklık/kontrast/gamma ayarı varsa o hesaba katılır,
///   böylece kaydırma çubuklarındaki değerler NVIDIA panelindeki değerlerle aynı anlama gelir.
/// Hiçbir oyuna dokunmaz.
/// </summary>
public static class ColorService
{
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateDC(string driver, string device, string? output, IntPtr initData);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern bool SetDeviceGammaRamp(IntPtr hdc, ushort[] ramp);

    public static ColorProfile Factory => new() { Name = "Varsayılan" };

    public static string? PrimaryDevice => DisplayService.GetPrimaryMonitor()?.DeviceName;

    /// <summary>
    /// İlk çalıştırmada hazır ayarları oluşturur. "Oyun", o anki NVIDIA ayarlarından okunur
    /// (program henüz hiçbir renk ayarı değiştirmeden önce).
    /// </summary>
    public static void EnsureDefaults()
    {
        var s = SettingsService.Current.Color;
        if (s.DefaultsCreated) return;
        var game = s.Applied == null ? ReadCurrentNvidia("Oyun") : new ColorProfile { Name = "Oyun", Vibrance = 70 };
        game.BuiltIn = true;
        s.Profiles.InsertRange(0, new[]
        {
            game,
            new ColorProfile { Name = "Varsayılan", BuiltIn = true },
            new ColorProfile { Name = "Göz Yormayan", BuiltIn = true, Brightness = 45, Temperature = 4500 },
        });
        s.DefaultsCreated = true;
        SettingsService.Save();
    }

    /// <summary>
    /// Program açılınca son ayarı tekrar uygular. Çözünürlük değişince Windows renk eğrisini sıfırladığı için
    /// o zaman da eğri yeniden uygulanır.
    /// </summary>
    public static void Start()
    {
        EnsureDefaults();
        var s = SettingsService.Current.Color;
        if (s.Applied != null || !s.FilterOn || Eye.Enabled)
            try { Refresh(); } catch { }

        SystemEvents.DisplaySettingsChanged += (_, _) =>
        {
            if (!Touched) return;
            // Windows ekranı yeni moda geçirirken biraz bekle, sonra uygula
            Task.Delay(1500).ContinueWith(_ => { try { ReapplyRamp(Effective()); } catch { } });
        };

        var hk = SettingsService.Current.Hotkeys;
        HotkeyService.Define("filter", "Filtre", () => hk.Filter, v => hk.Filter = v, ToggleFilter);
        HotkeyService.Define("eye", "Göz koruma", () => hk.Eye, v => hk.Eye = v, ToggleEye);
    }

    // ===================== Filtre aç/kapat (F9) ve göz koruma (F10) =====================

    public static EyeSettings Eye => SettingsService.Current.Eye;

    /// <summary>Filtre, göz koruma veya renk ayarı değişince (sayfaları ve yan menüyü güncellemek için).</summary>
    public static event Action? Changed;

    /// <summary>Program renklere hiç dokundu mu? Dokunmadıysa çözünürlük değişince bir şey yapılmaz.</summary>
    private static bool Touched =>
        SettingsService.Current.Color.Applied != null || !SettingsService.Current.Color.FilterOn || Eye.Enabled;

    /// <summary>Şu an uygulanması gereken renk ayarı: filtre açıksa seçili ayar, kapalıysa fabrika ayarları.</summary>
    public static ColorProfile Effective()
    {
        var s = SettingsService.Current.Color;
        if (!s.FilterOn) return Factory;
        return s.Applied ?? ReadCurrentNvidia("Şu anki");
    }

    /// <summary>Filtre + göz korumayı birlikte tekrar uygular.</summary>
    public static List<string> Refresh()
    {
        var w = ApplyCore(Effective(), out _);
        Changed?.Invoke();
        return w;
    }

    public static void SetFilter(bool on)
    {
        SettingsService.Current.Color.FilterOn = on;
        SettingsService.Save();
        Refresh();
        SoundService.Toggle(on);
    }

    public static void ToggleFilter() => SetFilter(!SettingsService.Current.Color.FilterOn);

    public static void SetEye(bool on)
    {
        Eye.Enabled = on;
        SettingsService.Save();
        Refresh();
        SoundService.Toggle(on);
    }

    public static void ToggleEye() => SetEye(!Eye.Enabled);

    /// <summary>Göz koruma gücü değişti (kaydırma çubuğu). Sadece eğriyi yeniler, kaydetmez.</summary>
    public static void SetEyeStrength(int strength)
    {
        Eye.Strength = Math.Clamp(strength, 0, 100);
        if (Eye.Enabled)
        {
            try { ReapplyRamp(Effective()); } catch { }
        }
        Changed?.Invoke();
    }

    /// <summary>Göz koruma gücü (0-100) → renk sıcaklığı. 0 = 6500 K (etkisiz), 100 = 2700 K.</summary>
    public static int EyeKelvin(int strength) => (int)Math.Round(6500 - Math.Clamp(strength, 0, 100) * 38.0);

    /// <summary>NVIDIA Denetim Masası'nda şu an kayıtlı ayarlar (canlılık, ton, parlaklık, kontrast, gamma).</summary>
    public static ColorProfile ReadCurrentNvidia(string name)
    {
        var p = new ColorProfile { Name = name };
        var dev = PrimaryDevice;
        if (dev == null) return p;
        try { p.Vibrance = NvApi.GetVibrance(dev).Current; } catch { }
        try { p.Hue = NvApi.GetHue(dev); } catch { }
        if (NvApi.GetPanelColor(dev) is { } panel)
        {
            p.Brightness = panel.Brightness;
            p.Contrast = panel.Contrast;
            p.Gamma = panel.Gamma;
        }
        return p;
    }

    /// <summary>
    /// Görüntü sayfasından bir ayar seçildi: filtreyi açar ve ayarı uygular.
    /// Dönen liste: kullanıcıya gösterilecek uyarılar (boşsa her şey yolunda).
    /// </summary>
    public static List<string> Apply(ColorProfile p, out bool rampRejected)
    {
        SettingsService.Current.Color.FilterOn = true;
        var w = ApplyCore(p, out rampRejected);
        Changed?.Invoke();
        return w;
    }

    private static List<string> ApplyCore(ColorProfile p, out bool rampRejected)
    {
        var warnings = new List<string>();
        rampRejected = false;
        var dev = PrimaryDevice;
        if (dev == null) { warnings.Add("Ana monitör bulunamadı"); return warnings; }

        if (NvApi.IsAvailable)
        {
            try { NvApi.SetVibrance(dev, p.Vibrance); }
            catch (Exception ex) { warnings.Add(ex.Message); }
            try { NvApi.SetHue(dev, p.Hue); }
            catch (Exception ex) { warnings.Add(ex.Message); }
        }
        else if (p.Vibrance != 50)
        {
            warnings.Add("Renk canlılığı sadece NVIDIA ekran kartlarında çalışır");
        }

        if (!ApplyRamp(dev, p))
        {
            rampRejected = true;
            warnings.Add("Windows bu kadar güçlü bir renk değişikliğine izin vermedi (parlaklık / gamma / sıcaklık).");
        }
        return warnings;
    }

    /// <summary>Sadece renk eğrisini tekrar uygular (çözünürlük değişince Windows eğriyi sıfırlar).</summary>
    public static void ReapplyRamp(ColorProfile p)
    {
        var dev = PrimaryDevice;
        if (dev != null) ApplyRamp(dev, p);
    }

    private static bool ApplyRamp(string device, ColorProfile p)
    {
        var basePanel = NvApi.GetPanelColor(device);
        var b = basePanel ?? (50, 50, 1.0);
        var ramp = BuildRamp(p, b.Brightness, b.Contrast, b.Gamma);
        var hdc = CreateDC("DISPLAY", device, null, IntPtr.Zero);
        if (hdc == IntPtr.Zero) return false;
        try { return SetDeviceGammaRamp(hdc, ramp); }
        finally { DeleteDC(hdc); }
    }

    /// <summary>
    /// 256 basamaklı renk eğrisi. Ekran kartı NVIDIA panelindeki ayarı (base) zaten uyguladığı için,
    /// eğri önce onu geri çevirir, sonra istenen değeri uygular. İkisi aynıysa eğri düz kalır.
    /// </summary>
    private static ushort[] BuildRamp(ColorProfile p, int baseB, int baseC, double baseG)
    {
        var (mr, mg, mb) = TemperatureMultipliers(p.Temperature);
        if (Eye.Enabled && Eye.Strength > 0)
        {
            var (er, eg, eb) = TemperatureMultipliers(EyeKelvin(Eye.Strength));
            mr *= er; mg *= eg; mb *= eb;
        }
        var ramp = new ushort[768];
        bool sameAsBase = p.Brightness == baseB && p.Contrast == baseC && Math.Abs(p.Gamma - baseG) < 0.005;
        for (int i = 0; i < 256; i++)
        {
            double y = sameAsBase ? i : Curve(Inverse(i, baseB, baseC, baseG), p.Brightness, p.Contrast, p.Gamma);
            ramp[i] = ToWord(y * mr);
            ramp[256 + i] = ToWord(y * mg);
            ramp[512 + i] = ToWord(y * mb);
        }
        return ramp;
    }

    private static ushort ToWord(double v255) => (ushort)Math.Round(Math.Clamp(v255, 0, 255) / 255.0 * 65535);

    /// <summary>
    /// NVIDIA'nın parlaklık/kontrast/gamma formülü (nvidia-settings ile aynı).
    /// Girdi ve çıktı 0-255. Parlaklık/kontrast yüzde (50 = değişiklik yok).
    /// </summary>
    public static double Curve(double j, int brightnessPct, int contrastPct, double gamma)
    {
        const double num = 255.0, scale = num / 3.0;
        double contrast = (contrastPct - 50) / 50.0 * scale;
        double brightness = (brightnessPct - 50) / 50.0 * scale;

        if (contrast > 0)
        {
            double half = num / 2.0 - 1.0;
            j = (j - half) * (half / (half - contrast)) + half;
        }
        else
        {
            double half = num / 2.0;
            j = (j - half) * ((half + contrast) / half) + half;
        }
        j = Math.Clamp(j, 0, num);
        double v = Math.Abs(gamma - 1.0) < 0.001 ? j : Math.Pow(j / num, 1.0 / gamma) * num;
        return Math.Clamp(v + brightness, 0, num);
    }

    /// <summary>Curve'ün tersi: hangi girdi bu çıktıyı verir? (İkiye bölerek arama.)</summary>
    private static double Inverse(double y, int b, int c, double g)
    {
        double lo = 0, hi = 255;
        for (int k = 0; k < 40; k++)
        {
            double mid = (lo + hi) / 2;
            if (Curve(mid, b, c, g) < y) lo = mid; else hi = mid;
        }
        return (lo + hi) / 2;
    }

    /// <summary>Kelvin → kırmızı/yeşil/mavi çarpanları. 6500 K = (1, 1, 1).</summary>
    public static (double R, double G, double B) TemperatureMultipliers(int kelvin)
    {
        static (double, double, double) Raw(double k)
        {
            double t = k / 100.0;
            double r = t <= 66 ? 255 : 329.698727446 * Math.Pow(t - 60, -0.1332047592);
            double g = t <= 66 ? 99.4708025861 * Math.Log(t) - 161.1195681661 : 288.1221695283 * Math.Pow(t - 60, -0.0755148492);
            double b = t >= 66 ? 255 : t <= 19 ? 0 : 138.5177312231 * Math.Log(t - 10) - 305.0447927307;
            return (Math.Clamp(r, 0, 255), Math.Clamp(g, 0, 255), Math.Clamp(b, 0, 255));
        }
        if (kelvin == 6500) return (1, 1, 1);
        var (r0, g0, b0) = Raw(6500);
        var (r, g, b) = Raw(kelvin);
        return (Math.Min(1, r / r0), Math.Min(1, g / g0), Math.Min(1, b / b0));
    }

    // ----- Windows'un renk eğrisi sınırı -----
    private const string IcmKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ICM";

    /// <summary>Windows normalde çok güçlü renk eğrilerini reddeder. Bu ayar açıksa sınır yoktur.</summary>
    public static bool IsGammaRangeUnlocked =>
        Registry.LocalMachine.OpenSubKey(IcmKey)?.GetValue("GdiIcmGammaRange") is int v && v >= 256;

    /// <summary>
    /// Sınırı kaldırır: Windows ayarı GdiIcmGammaRange = 256. Yönetici izni ister (Windows sorar).
    /// </summary>
    public static bool UnlockGammaRange()
    {
        try
        {
            var psi = new ProcessStartInfo("reg.exe",
                $"add \"HKLM\\{IcmKey}\" /v GdiIcmGammaRange /t REG_DWORD /d 256 /f")
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            using var proc = Process.Start(psi);
            proc?.WaitForExit(15000);
            return IsGammaRangeUnlocked;
        }
        catch
        {
            return false; // kullanıcı izin vermedi
        }
    }
}
