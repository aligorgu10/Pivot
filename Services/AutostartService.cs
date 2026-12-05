using Microsoft.Win32;

namespace GameBooster.Services;

/// <summary>Windows açılınca başlama: HKCU\...\Run kaydı (yönetici izni gerekmez).</summary>
public static class AutostartService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "Pivot";

    private static string Command => $"\"{Environment.ProcessPath}\" --tray";

    public static bool IsEnabled
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey);
            return k?.GetValue(Name) is string;
        }
    }

    public static void Set(bool on)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) k.SetValue(Name, Command);
        else k.DeleteValue(Name, false);
    }

    /// <summary>Program başka bir klasöre taşındıysa kayıttaki yolu güncelle.</summary>
    public static void Sync()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey, true);
            if (k?.GetValue(Name) is string cur && cur != Command) k.SetValue(Name, Command);
        }
        catch { }
    }
}
