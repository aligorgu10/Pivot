using Microsoft.Win32;

namespace GameBooster.Services;

/// <summary>Bir kayıt defteri değerinin eski hali. Value null ise değer hiç yoktu (geri alırken silinir).</summary>
public record RegBackup(string Key, string Name, int? Value);

/// <summary>Sadece HKEY_CURRENT_USER (geçerli kullanıcı) altında çalışır; yönetici izni gerekmez.</summary>
public static class RegistryHelper
{
    public static RegBackup Read(string key, string name)
    {
        using var k = Registry.CurrentUser.OpenSubKey(key);
        return new RegBackup(key, name, k?.GetValue(name) is int v ? v : null);
    }

    public static void SetDword(string key, string name, int value)
    {
        using var k = Registry.CurrentUser.CreateSubKey(key);
        k.SetValue(name, value, RegistryValueKind.DWord);
    }

    public static void Restore(RegBackup backup)
    {
        if (backup.Value is int v)
        {
            SetDword(backup.Key, backup.Name, v);
        }
        else
        {
            using var k = Registry.CurrentUser.OpenSubKey(backup.Key, writable: true);
            k?.DeleteValue(backup.Name, throwOnMissingValue: false);
        }
    }
}
