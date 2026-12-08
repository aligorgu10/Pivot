using System.Diagnostics;

namespace GameBooster.Services;

/// <summary>
/// Bilinen oyunlar ve işlem adları. İki işe yarar:
/// 1) Oyunlar sayfasında "hızlı ekle" listesi.
/// 2) Bu adlara (ve kullanıcının eklediği oyunlara) Pivot ASLA bağlanmaz: Oyun Modu'nun arka plan yavaşlatması
///    bu işlemlere tutamaç bile açmaz (ProcessCatalog.IsProtectedName).
/// Oyunun açık olup olmadığı sadece Windows'un işlem listesindeki ADA bakılarak anlaşılır.
/// </summary>
public static class GameCatalog
{
    public sealed record KnownGame(string Name, string Icon, string Color, string[] Processes);

    public static readonly IReadOnlyList<KnownGame> Known = new List<KnownGame>
    {
        new("Valorant", "V", "#ff4655", new[] { "VALORANT-Win64-Shipping" }),
        new("Counter-Strike 2", "CS", "#de9b35", new[] { "cs2" }),
        new("League of Legends", "LoL", "#c89b3c", new[] { "League of Legends" }),
        new("Fortnite", "F", "#9d4dbb", new[] { "FortniteClient-Win64-Shipping" }),
        new("Apex Legends", "A", "#da292a", new[] { "r5apex", "r5apex_dx12" }),
        new("Rocket League", "RL", "#0b7bd6", new[] { "RocketLeague" }),
        new("Overwatch 2", "OW", "#f99e1a", new[] { "Overwatch" }),
        new("PUBG", "PB", "#f2a900", new[] { "TslGame" }),
        new("Rainbow Six Siege", "R6", "#5a6e8c", new[] { "RainbowSix", "RainbowSix_Vulkan" }),
        new("GTA V", "GTA", "#3f9b3a", new[] { "GTA5", "GTA5_Enhanced" }),
        new("Minecraft", "MC", "#62a83f", new[] { "Minecraft.Windows" }),
        new("Marvel Rivals", "MR", "#e8262d", new[] { "Marvel-Win64-Shipping" }),
    };

    /// <summary>Bilinen oyunların ve kullanıcının eklediği oyunların işlem adları.</summary>
    public static bool IsGameName(string processName)
    {
        foreach (var g in Known)
            foreach (var p in g.Processes)
                if (string.Equals(p, processName, StringComparison.OrdinalIgnoreCase)) return true;
        foreach (var r in SettingsService.Current.Games.Rules)
            foreach (var p in r.Processes)
                if (string.Equals(p, processName, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>
    /// Bu adlardan biri çalışıyor mu? Process.GetProcessesByName Windows'un işlem listesini okur;
    /// oyuna tutamaç açmaz, belleğine bakmaz. Nesneler hemen bırakılır.
    /// </summary>
    public static bool AnyRunning(IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            if (string.IsNullOrWhiteSpace(name)) continue;
            var list = Process.GetProcessesByName(name);
            bool found = list.Length > 0;
            foreach (var p in list) p.Dispose();
            if (found) return true;
        }
        return false;
    }
}
