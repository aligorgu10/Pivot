using System.IO;

namespace GameBooster.Services;

/// <summary>
/// Hangi işlemlere KESİNLİKLE dokunulmayacağını belirler.
/// Önce sadece işlem adına bakılır; korunan bir işlem ise ona hiç bağlanılmaz (tutamaç bile açılmaz).
/// </summary>
public static class ProcessCatalog
{
    /// <summary>Ada göre korunanlar (küçük harf, .exe olmadan).</summary>
    private static readonly HashSet<string> ProtectedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        // Riot / Valorant / Vanguard
        "vgc", "vgtray", "vgk", "valorant", "valorant-win64-shipping",
        "riotclientservices", "riot client", "riotclientux", "riotclientuxrender", "riotclientcrashhandler",
        "leagueclient", "leagueclientux", "leagueclientuxrender", "league of legends",
        // Diğer anti-cheat sistemleri
        "easyanticheat", "easyanticheat_eos", "eaanticheat.gameservice", "eaanticheat.installer",
        "beservice", "beservice_x64", "battleye", "faceit", "faceitclient", "faceitservice",
        "esea", "eseaclient", "eseaclientsvc", "pnkbstra", "pnkbstrb", "gamemon", "gamemon64",
        "sguard64", "sguardsvc64", "xigncode", "ace-tray", "ace-guard", "mhyprot", "mhyprot2", "mhyprot3",
        "gameguard", "npggnt", "nprotect", "vanguard", "easyanticheat_launcher", "start_protected_game",
        "eac_launcher", "javelin", "randgrid",
        // Oyun platformları (oyunlar bunlara bağlı çalışır, oyun içi arayüzleri var)
        "steam", "steamwebhelper", "steamservice", "gameoverlayui", "gameoverlayui64",
        "epicgameslauncher", "epicwebhelper", "epiconlineservices", "epiconlineserviceshost",
        "battle.net", "eadesktop", "eabackgroundservice", "origin", "upc", "ubisoftconnect", "uplaywebcore",
        "galaxyclient", "xboxpcapp", "xboxapp", "xboxservice", "gamingservices", "gameinputrawinputproxy",
        "gameinputredistservice", "gamebar", "gamebarftserver",
        // Ekran kartı, ses, giriş aygıtları, ağ
        "nvdisplay.container", "nvcontainer", "nvidia overlay", "nvidia share", "nvsphelper64", "nvidia app",
        "rtss", "rtsshooksloader64", "msiafterburner", "noisecancelingengine", "audiodg",
        "goodbyedpi", "winws", "warp-svc", "lghub", "lghub_agent", "lghub_system_tray",
        // Bu program
        "gamebooster",
    };

    /// <summary>Dosya yolunda bunlardan biri geçen işlemlere dokunulmaz (sürücü yazılımları, anti-cheat, oyun klasörleri).</summary>
    private static readonly string[] ProtectedPathParts =
    {
        // Anti-cheat ve Riot
        @"\riot games\", @"\riot vanguard\", "easyanticheat", "battleye", "faceit", "anticheat", "anti-cheat",
        // Oyun klasörleri
        @"\steamapps\", @"\epic games\", @"\xboxgames\", @"\ea games\", @"\origin games\", @"\ubisoft",
        @"\gog galaxy\", @"\battle.net\", @"\modifiablewindowsapps\", @"\games\", @"\oyunlar\", @"\game\",
        @"\rockstar games\", @"\riot\", @"\minecraft",
        @"\microsoft gameinput\", @"\xboxservice\",
        // Donanım: ekran kartı, ses, fare/klavye, kasa yazılımları
        "nvidia", @"\amd\", "advanced micro devices", @"\intel\", "realtek", "logitech", "lghub", "razer",
        "steelseries", "corsair", "hyperx", "wooting", @"\asus\", "armoury", "rivatuner", "msi afterburner",
        "fifine", "voicemeeter", "vb-audio", "nahimic", "dolby",
        // Ağ / VPN
        "goodbyedpi", "wireguard", "openvpn", "cloudflare",
    };

    private static readonly string WindowsDir =
        Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + @"\";

    /// <summary>Sadece ada bakarak: bu işleme hiç dokunulmamalı mı?</summary>
    public static bool IsProtectedName(string processName) =>
        ProtectedNames.Contains(processName) || GameCatalog.IsGameName(processName);

    /// <summary>Dosya yoluna bakarak: Windows'un kendi dosyası, oyun, anti-cheat veya sürücü yazılımı mı?</summary>
    public static bool IsProtectedPath(string fullPath)
    {
        if (fullPath.StartsWith(WindowsDir, StringComparison.OrdinalIgnoreCase)) return true;
        var lower = fullPath.ToLowerInvariant();
        if (ProtectedPathParts.Any(lower.Contains)) return true;
        return IsProtectedName(Path.GetFileNameWithoutExtension(fullPath));
    }

    /// <summary>"Tam hızda çalışsın" listesindeki bir girişle eşleşiyor mu? ("Discord" → Discord, DiscordSystemHelper...)</summary>
    public static bool MatchesApp(string processName, string entry)
    {
        var e = NormalizeName(entry);
        return e.Length > 0 && processName.StartsWith(e, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>"Spotify.exe", " spotify " → "Spotify"</summary>
    public static string NormalizeName(string name)
    {
        name = name.Trim();
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        return name.Trim();
    }
}
