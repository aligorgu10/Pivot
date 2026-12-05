using GameBooster.Models;

namespace GameBooster.Services.Tweaks;

/// <param name="Backup">Geri almak için gereken eski değerler (JSON metni).</param>
/// <param name="Message">Kullanıcıya gösterilecek sonuç.</param>
public record TweakResult(string Backup, string Message);

/// <summary>Oyun Modundaki tek bir ayar. Her ayar kendini uygulamayı ve geri almayı bilir.</summary>
public interface ITweak
{
    string Id { get; }
    string Title { get; }
    string Description { get; }

    TweakResult Apply(PerformanceSettings settings);

    /// <returns>Kullanıcıya gösterilecek mesaj (boşsa gösterilmez).</returns>
    string Revert(string backup, PerformanceSettings settings);
}
