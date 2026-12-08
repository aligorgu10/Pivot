using System.Runtime.InteropServices;
using GameBooster.Models;
using Microsoft.Win32;

namespace GameBooster.Services;

/// <summary>
/// Fare ve klavye ayarları. Hepsi Windows'un kendi ayarlarıdır (Denetim Masası → Fare / Klavye / Erişilebilirlik ile aynı),
/// SystemParametersInfo ile değiştirilir ve sadece bu kullanıcı için (HKCU) kaydedilir. Oyunlara hiç dokunulmaz.
/// İlk değişiklikten önce eski ayarlar saklanır; "Eski haline döndür" ile geri gelir.
/// </summary>
public static class InputService
{
    private const uint SPI_GETMOUSE = 0x0003, SPI_SETMOUSE = 0x0004;
    private const uint SPI_GETKEYBOARDSPEED = 0x000A, SPI_SETKEYBOARDSPEED = 0x000B;
    private const uint SPI_GETKEYBOARDDELAY = 0x0016, SPI_SETKEYBOARDDELAY = 0x0017;
    private const uint SPI_GETFILTERKEYS = 0x0032, SPI_SETFILTERKEYS = 0x0033;
    private const uint SPI_GETTOGGLEKEYS = 0x0034, SPI_SETTOGGLEKEYS = 0x0035;
    private const uint SPI_GETSTICKYKEYS = 0x003A, SPI_SETSTICKYKEYS = 0x003B;
    private const uint SPI_GETMOUSESPEED = 0x0070, SPI_SETMOUSESPEED = 0x0071;
    private const uint SPIF_SAVE = 0x01 | 0x02; // UPDATEINIFILE | SENDCHANGE
    private const uint HOTKEY_ACTIVE = 0x04;    // SKF_/FKF_/TKF_HOTKEYACTIVE

    [StructLayout(LayoutKind.Sequential)]
    private struct FLAGS { public uint cbSize; public uint dwFlags; }

    [StructLayout(LayoutKind.Sequential)]
    private struct FILTERKEYS { public uint cbSize, dwFlags, iWaitMSec, iDelayMSec, iRepeatMSec, iBounceMSec; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint a, uint u, int[] p, uint w);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint a, uint u, ref int p, uint w);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint a, uint u, IntPtr p, uint w);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint a, uint u, ref FLAGS p, uint w);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint a, uint u, ref FILTERKEYS p, uint w);

    private const string AudioKey = @"Software\Microsoft\Multimedia\Audio";

    public static InputSettings Settings => SettingsService.Current.Input;
    public static event Action? Changed;

    // ===================== Okuma =====================

    public static InputSnapshot Read()
    {
        var s = new InputSnapshot();
        var m = new int[3];
        if (SystemParametersInfo(SPI_GETMOUSE, 0, m, 0)) s.Mouse = m;
        int v = 0;
        if (SystemParametersInfo(SPI_GETMOUSESPEED, 0, ref v, 0)) s.MouseSpeed = v;
        if (SystemParametersInfo(SPI_GETKEYBOARDDELAY, 0, ref v, 0)) s.KeyDelay = v;
        if (SystemParametersInfo(SPI_GETKEYBOARDSPEED, 0, ref v, 0)) s.KeySpeed = v;
        var f = NewFlags();
        if (SystemParametersInfo(SPI_GETSTICKYKEYS, f.cbSize, ref f, 0)) s.StickyFlags = f.dwFlags;
        f = NewFlags();
        if (SystemParametersInfo(SPI_GETTOGGLEKEYS, f.cbSize, ref f, 0)) s.ToggleFlags = f.dwFlags;
        var fk = NewFilter();
        if (SystemParametersInfo(SPI_GETFILTERKEYS, fk.cbSize, ref fk, 0)) s.FilterFlags = fk.dwFlags;
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(AudioKey);
            s.Ducking = k?.GetValue("UserDuckingPreference") is int d ? d : null;
        }
        catch { }
        return s;
    }

    public static bool AccelerationOn => Read().Mouse[2] != 0;
    /// <summary>1-20 (10 = Windows varsayılanı, "6/11").</summary>
    public static int MouseSpeed => Read().MouseSpeed;
    public static bool ShortcutsOff
    {
        get
        {
            var s = Read();
            return (s.StickyFlags & HOTKEY_ACTIVE) == 0 && (s.FilterFlags & HOTKEY_ACTIVE) == 0 && (s.ToggleFlags & HOTKEY_ACTIVE) == 0;
        }
    }
    /// <summary>Windows, Discord'da biri konuşunca diğer sesleri kısmıyor mu? (3 = "Hiçbir şey yapma")</summary>
    public static bool DuckingOff => Read().Ducking == 3;

    // ===================== Değiştirme =====================

    /// <summary>İlk değişiklikten önce eski ayarları sakla.</summary>
    private static void Remember()
    {
        if (Settings.Original != null) return;
        Settings.Original = Read();
        SettingsService.Save();
    }

    /// <summary>Fare ivmesi ("İşaretçi hassasiyetini artır"). Kapalıyken fareyi aynı mesafe oynatınca imleç hep aynı yere gider.</summary>
    public static void SetAcceleration(bool on)
    {
        Remember();
        var m = on ? (Settings.Original?.Mouse is { Length: 3 } o && o[2] != 0 ? o : new[] { 6, 10, 1 }) : new[] { 0, 0, 0 };
        SystemParametersInfo(SPI_SETMOUSE, 0, m, SPIF_SAVE);
        Changed?.Invoke();
    }

    public static void SetMouseSpeed(int speed)
    {
        Remember();
        SystemParametersInfo(SPI_SETMOUSESPEED, 0, (IntPtr)Math.Clamp(speed, 1, 20), SPIF_SAVE);
        Changed?.Invoke();
    }

    /// <summary>Shift'e 5 kez basınca / Shift'i basılı tutunca / Num Lock'u 5 sn tutunca açılan pencereler.</summary>
    public static void SetShortcutsOff(bool off)
    {
        Remember();
        var orig = Settings.Original;
        var f = NewFlags();
        if (SystemParametersInfo(SPI_GETSTICKYKEYS, f.cbSize, ref f, 0))
        {
            f.dwFlags = off ? f.dwFlags & ~HOTKEY_ACTIVE : f.dwFlags | (orig != null ? orig.StickyFlags & HOTKEY_ACTIVE : HOTKEY_ACTIVE);
            SystemParametersInfo(SPI_SETSTICKYKEYS, f.cbSize, ref f, SPIF_SAVE);
        }
        f = NewFlags();
        if (SystemParametersInfo(SPI_GETTOGGLEKEYS, f.cbSize, ref f, 0))
        {
            f.dwFlags = off ? f.dwFlags & ~HOTKEY_ACTIVE : f.dwFlags | (orig != null ? orig.ToggleFlags & HOTKEY_ACTIVE : HOTKEY_ACTIVE);
            SystemParametersInfo(SPI_SETTOGGLEKEYS, f.cbSize, ref f, SPIF_SAVE);
        }
        var fk = NewFilter();
        if (SystemParametersInfo(SPI_GETFILTERKEYS, fk.cbSize, ref fk, 0))
        {
            fk.dwFlags = off ? fk.dwFlags & ~HOTKEY_ACTIVE : fk.dwFlags | (orig != null ? orig.FilterFlags & HOTKEY_ACTIVE : HOTKEY_ACTIVE);
            SystemParametersInfo(SPI_SETFILTERKEYS, fk.cbSize, ref fk, SPIF_SAVE);
        }
        Changed?.Invoke();
    }

    /// <summary>Tuş tekrarı: gecikme 0 (kısa) - 3 (uzun), hız 0 (yavaş) - 31 (hızlı).</summary>
    public static void SetKeyRepeat(int delay, int speed)
    {
        Remember();
        SystemParametersInfo(SPI_SETKEYBOARDDELAY, (uint)Math.Clamp(delay, 0, 3), IntPtr.Zero, SPIF_SAVE);
        SystemParametersInfo(SPI_SETKEYBOARDSPEED, (uint)Math.Clamp(speed, 0, 31), IntPtr.Zero, SPIF_SAVE);
        Changed?.Invoke();
    }

    /// <summary>
    /// Windows'un "iletişim etkinliği algılandığında" ses kısması (Ses ayarları → İletişim sekmesi).
    /// Kapalıyken Discord'da biri konuşunca oyunun sesi kısılmaz.
    /// </summary>
    public static void SetDuckingOff(bool off)
    {
        Remember();
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(AudioKey);
            if (off) k.SetValue("UserDuckingPreference", 3, RegistryValueKind.DWord);
            else if (Settings.Original?.Ducking is int d && d != 3) k.SetValue("UserDuckingPreference", d, RegistryValueKind.DWord);
            else k.DeleteValue("UserDuckingPreference", false);
        }
        catch { }
        Changed?.Invoke();
    }

    /// <summary>Pivot'un ilk değişikliğinden önceki hale döner.</summary>
    public static void RestoreOriginal()
    {
        var o = Settings.Original;
        if (o == null) return;
        SystemParametersInfo(SPI_SETMOUSE, 0, o.Mouse, SPIF_SAVE);
        SystemParametersInfo(SPI_SETMOUSESPEED, 0, (IntPtr)Math.Clamp(o.MouseSpeed, 1, 20), SPIF_SAVE);
        SystemParametersInfo(SPI_SETKEYBOARDDELAY, (uint)Math.Clamp(o.KeyDelay, 0, 3), IntPtr.Zero, SPIF_SAVE);
        SystemParametersInfo(SPI_SETKEYBOARDSPEED, (uint)Math.Clamp(o.KeySpeed, 0, 31), IntPtr.Zero, SPIF_SAVE);
        var f = NewFlags();
        if (SystemParametersInfo(SPI_GETSTICKYKEYS, f.cbSize, ref f, 0))
        {
            f.dwFlags = (f.dwFlags & ~HOTKEY_ACTIVE) | (o.StickyFlags & HOTKEY_ACTIVE);
            SystemParametersInfo(SPI_SETSTICKYKEYS, f.cbSize, ref f, SPIF_SAVE);
        }
        f = NewFlags();
        if (SystemParametersInfo(SPI_GETTOGGLEKEYS, f.cbSize, ref f, 0))
        {
            f.dwFlags = (f.dwFlags & ~HOTKEY_ACTIVE) | (o.ToggleFlags & HOTKEY_ACTIVE);
            SystemParametersInfo(SPI_SETTOGGLEKEYS, f.cbSize, ref f, SPIF_SAVE);
        }
        var fk = NewFilter();
        if (SystemParametersInfo(SPI_GETFILTERKEYS, fk.cbSize, ref fk, 0))
        {
            fk.dwFlags = (fk.dwFlags & ~HOTKEY_ACTIVE) | (o.FilterFlags & HOTKEY_ACTIVE);
            SystemParametersInfo(SPI_SETFILTERKEYS, fk.cbSize, ref fk, SPIF_SAVE);
        }
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(AudioKey);
            if (o.Ducking is int d) k.SetValue("UserDuckingPreference", d, RegistryValueKind.DWord);
            else k.DeleteValue("UserDuckingPreference", false);
        }
        catch { }
        Settings.Original = null;
        SettingsService.Save();
        Changed?.Invoke();
    }

    private static FLAGS NewFlags() => new() { cbSize = (uint)Marshal.SizeOf<FLAGS>() };
    private static FILTERKEYS NewFilter() => new() { cbSize = (uint)Marshal.SizeOf<FILTERKEYS>() };

    /// <summary>Fare hızı → Windows'taki gösterim ("6/11" gibi) ve çarpan.</summary>
    public static string SpeedLabel(int speed)
    {
        double[] mult = { 0, 0.03125, 0.0625, 0.125, 0.25, 0.375, 0.5, 0.625, 0.75, 0.875, 1.0, 1.25, 1.5, 1.75, 2.0, 2.25, 2.5, 2.75, 3.0, 3.25, 3.5 };
        speed = Math.Clamp(speed, 1, 20);
        return $"{speed}/20 · ×{mult[speed]:0.###}" + (speed == 10 ? " (önerilen)" : "");
    }
}
