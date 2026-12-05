using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using GameBooster.Models;

namespace GameBooster.Services;

/// <summary>Ayarları tek bir JSON dosyasından okur ve oraya yazar.</summary>
public static class SettingsService
{
    public static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Pivot");

    public static string FilePath { get; } = Path.Combine(Folder, "settings.json");


    public static AppSettings Current { get; private set; } = new();

    private static readonly object Gate = new();
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping // Türkçe karakterler dosyada okunaklı kalsın
    };

    public static void Load()
    {

        try
        {
            if (File.Exists(FilePath))
                Current = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Options) ?? new();
        }
        catch
        {
            // Dosya bozuksa silmek yerine kenara al (içinde geri alınacak eski ayarlar olabilir).
            try { File.Copy(FilePath, Path.Combine(Folder, $"settings.bozuk-{DateTime.Now:yyyyMMdd-HHmmss}.json"), true); } catch { }
            Current = new();
        }
    }

    public static void Save()
    {
        lock (Gate)
        {
            Directory.CreateDirectory(Folder);
            // Önce geçici dosyaya yaz, sonra değiştir: yazarken elektrik kesilse bile eski dosya bozulmaz.
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Current, Options));
            File.Move(tmp, FilePath, overwrite: true);
        }
    }
}
