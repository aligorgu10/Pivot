using System.Runtime.InteropServices;
using static GameBooster.Services.NativeMethods;

namespace GameBooster.Services;

public record DisplayMode(int Width, int Height, int Hz)
{
    public override string ToString() => $"{Width} × {Height} · {Hz} Hz";
}

/// <param name="DeviceName">Windows'un aygıt adı, ör. \\.\DISPLAY1</param>
/// <param name="Description">Bağlı olduğu ekran kartının adı</param>
/// <param name="IsPrimary">Ana monitör mü</param>
/// <param name="Name">Monitörün adı (okunabildiyse)</param>
public record MonitorInfo(string DeviceName, string Description, bool IsPrimary = false, string Name = "")
{
    /// <summary>"Ekran 1" gibi kısa ad (DISPLAY1 → 1).</summary>
    public string Number => new string(DeviceName.Reverse().TakeWhile(char.IsDigit).Reverse().ToArray());

    public string Label
    {
        get
        {
            var mode = DisplayService.GetCurrentMode(DeviceName);
            var name = string.IsNullOrWhiteSpace(Name) ? "" : $" · {Name}";
            return $"Ekran {Number}{(IsPrimary ? " (ana)" : "")}{name}" + (mode != null ? $" · {mode.Width}×{mode.Height} · {mode.Hz} Hz" : "");
        }
    }

    // Açılır listeler kendi şablonuyla ToString() gösterir
    public override string ToString() => Label;
}

/// <summary>
/// Windows'un kendi ekran ayarı fonksiyonlarıyla çözünürlük ve yenileme hızını okur/değiştirir.
/// (Windows Ayarlar → Ekran'daki ile aynı yöntem; oyunlara dokunmaz.)
/// </summary>
public static class DisplayService
{
    private const int ENUM_CURRENT_SETTINGS = -1;
    private const int DM_PELSWIDTH = 0x80000, DM_PELSHEIGHT = 0x100000, DM_DISPLAYFREQUENCY = 0x400000,
                      DM_DISPLAYFIXEDOUTPUT = 0x20000000;

    /// <summary>DEVMODE.dmDisplayFixedOutput değerleri: ölçekleme nasıl yapılsın.</summary>
    public const int DMDFO_DEFAULT = 0, DMDFO_STRETCH = 1, DMDFO_CENTER = 2;
    private const uint CDS_UPDATEREGISTRY = 0x01, CDS_TEST = 0x02, CDS_NORESET = 0x10000000;
    private const int DISPLAY_DEVICE_ATTACHED = 0x1, DISPLAY_DEVICE_PRIMARY = 0x4;

    /// <summary>Ana (birincil) monitör.</summary>
    public static MonitorInfo? GetPrimaryMonitor()
    {
        for (uint i = 0; ; i++)
        {
            var dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            if (!EnumDisplayDevices(null, i, ref dd, 0)) return null;
            if ((dd.StateFlags & DISPLAY_DEVICE_ATTACHED) != 0 && (dd.StateFlags & DISPLAY_DEVICE_PRIMARY) != 0)
                return new MonitorInfo(dd.DeviceName, dd.DeviceString);
        }
    }

    /// <summary>Masaüstüne bağlı bütün monitörler (her çağrıda Windows'tan yeniden okunur). Ana monitör başta.</summary>
    public static List<MonitorInfo> GetMonitors()
    {
        var list = new List<MonitorInfo>();
        for (uint i = 0; i < 32; i++)
        {
            var dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            if (!EnumDisplayDevices(null, i, ref dd, 0)) break;
            if ((dd.StateFlags & DISPLAY_DEVICE_ATTACHED) == 0) continue;

            string name = "";
            var mon = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            if (EnumDisplayDevices(dd.DeviceName, 0, ref mon, 0))
            {
                name = mon.DeviceString ?? "";
                // "Generic PnP Monitor" / "Genel PnP Monitör" bir şey anlatmıyor
                if (name.Contains("PnP", StringComparison.OrdinalIgnoreCase)) name = "";
            }
            list.Add(new MonitorInfo(dd.DeviceName, dd.DeviceString, (dd.StateFlags & DISPLAY_DEVICE_PRIMARY) != 0, name));
        }
        return list.OrderByDescending(m => m.IsPrimary).ThenBy(m => m.DeviceName, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// Çözünürlüğün uygulanacağı monitör: kullanıcının seçtiği (hâlâ bağlıysa), yoksa ana monitör.
    /// </summary>
    public static MonitorInfo? GetTargetMonitor()
    {
        var all = GetMonitors();
        var chosen = SettingsService.Current.Resolution.MonitorDevice;
        return all.FirstOrDefault(m => m.DeviceName == chosen) ?? all.FirstOrDefault(m => m.IsPrimary) ?? all.FirstOrDefault();
    }

    public static DisplayMode? GetCurrentMode(string device)
    {
        var dm = NewDevMode();
        return EnumDisplaySettings(device, ENUM_CURRENT_SETTINGS, ref dm)
            ? new DisplayMode(dm.dmPelsWidth, dm.dmPelsHeight, dm.dmDisplayFrequency)
            : null;
    }

    /// <summary>Monitörün ve ekran kartının desteklediği tüm modlar.</summary>
    public static List<DisplayMode> GetModes(string device)
    {
        var modes = new HashSet<DisplayMode>();
        for (int i = 0; ; i++)
        {
            var dm = NewDevMode();
            if (!EnumDisplaySettings(device, i, ref dm)) break;
            if (dm.dmBitsPerPel == 32) modes.Add(new DisplayMode(dm.dmPelsWidth, dm.dmPelsHeight, dm.dmDisplayFrequency));
        }
        return modes.OrderByDescending(m => m.Width).ThenByDescending(m => m.Height).ThenByDescending(m => m.Hz).ToList();
    }

    /// <summary>
    /// Modu hemen uygular ama KAYDETMEZ (deneme). Kalıcı olması için sonra <see cref="Save"/> çağrılır.
    /// Program bu arada kapansa bile bilgisayar yeniden başlayınca eski çözünürlük gelir.
    /// </summary>
    /// <returns>Hata mesajı; başarılıysa null.</returns>
    public static string? ApplyTemporarily(string device, DisplayMode mode, int fixedOutput = DMDFO_DEFAULT)
    {
        var dm = BuildDevMode(device, mode, fixedOutput);
        if (dm == null) return "Ekran ayarları okunamadı";
        var d = dm.Value;

        int test = ChangeDisplaySettingsEx(device, ref d, IntPtr.Zero, CDS_TEST, IntPtr.Zero);
        if (test != 0)
        {
            // Bazı sürücüler ölçekleme bayrağını kabul etmez: bayraksız dene (ölçekleme sonra CCD ile ayarlanır)
            d.dmFields &= ~DM_DISPLAYFIXEDOUTPUT;
            test = ChangeDisplaySettingsEx(device, ref d, IntPtr.Zero, CDS_TEST, IntPtr.Zero);
            if (test != 0) return ErrorText(test);
        }

        int result = ChangeDisplaySettingsEx(device, ref d, IntPtr.Zero, 0, IntPtr.Zero);
        return result == 0 ? null : ErrorText(result);
    }

    /// <summary>Şu an uygulanmış modu kalıcı yapar (ekranı tekrar değiştirmeden sadece kaydeder).</summary>
    public static string? Save(string device, DisplayMode mode, int fixedOutput = DMDFO_DEFAULT)
    {
        var dm = BuildDevMode(device, mode, fixedOutput);
        if (dm == null) return "Ekran ayarları okunamadı";
        var d = dm.Value;
        int result = ChangeDisplaySettingsEx(device, ref d, IntPtr.Zero, CDS_UPDATEREGISTRY | CDS_NORESET, IntPtr.Zero);
        if (result != 0)
        {
            d.dmFields &= ~DM_DISPLAYFIXEDOUTPUT;
            result = ChangeDisplaySettingsEx(device, ref d, IntPtr.Zero, CDS_UPDATEREGISTRY | CDS_NORESET, IntPtr.Zero);
        }
        return result == 0 ? null : ErrorText(result);
    }

    private static DEVMODE? BuildDevMode(string device, DisplayMode mode, int fixedOutput)
    {
        var dm = NewDevMode();
        if (!EnumDisplaySettings(device, ENUM_CURRENT_SETTINGS, ref dm)) return null;
        // Mevcut ayarlardan başla (konum, yön vb. korunsun), sadece boyut, Hz ve ölçeklemeyi değiştir
        dm.dmPelsWidth = mode.Width;
        dm.dmPelsHeight = mode.Height;
        dm.dmDisplayFrequency = mode.Hz;
        dm.dmDisplayFixedOutput = fixedOutput;
        dm.dmFields = DM_PELSWIDTH | DM_PELSHEIGHT | DM_DISPLAYFREQUENCY | DM_DISPLAYFIXEDOUTPUT;
        return dm;
    }

    private static DEVMODE NewDevMode() => new() { dmSize = (short)Marshal.SizeOf<DEVMODE>() };

    private static string ErrorText(int code) => code switch
    {
        1 => "Bu değişiklik için bilgisayarın yeniden başlatılması gerekiyor",
        -2 => "Monitör bu çözünürlüğü veya Hz'i desteklemiyor",
        -1 => "Ekran kartı sürücüsü değişikliği uygulayamadı",
        _ => $"Çözünürlük değiştirilemedi (kod {code})"
    };
}
