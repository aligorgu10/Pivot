using System.Windows;
using System.Windows.Media;

namespace GameBooster.Services;

/// <summary>
/// Uygulamanın renkleri. Her tema bir vurgu rengi ve koyu/açık bir zeminden oluşur.
/// Nötr renkler vurgu rengine çok hafif kaydırılır, böylece her temanın grisi kendi tonunda olur.
/// Renkler Application.Resources'a fırça olarak yazılır; DynamicResource kullanan her şey anında güncellenir.
/// </summary>
public static class ThemeService
{
    public sealed record Theme(string Key, string Name, bool Dark, string Accent, string AccentHi, string AccentText, double Tint,
        Dictionary<string, string>? Override = null, bool Winter = false);

    // Renk rolleri: SIDE yan menü, BG sayfa zemini, PANEL kart, PANEL2 kartın içindeki çukur alanlar,
    // HOVER/HOVER2 üstüne gelince, BORDER kenar, FG/MUTED/DIM/TITLE yazılar.
    private static readonly Dictionary<string, string> DarkBase = new()
    {
        ["SIDE"] = "#1b1b1c", ["BG"] = "#202021", ["PANEL"] = "#29292b", ["PANEL2"] = "#222224",
        ["HOVER"] = "#313134", ["HOVER2"] = "#404044", ["BORDER"] = "#333337", ["TRACK"] = "#46464b",
        ["FG"] = "#e4e4e7", ["MUTED"] = "#a6a6ac", ["DIM"] = "#77777d", ["TITLE"] = "#ffffff",
        ["SIDE_HOVER"] = "#252527", ["THUMB"] = "#454549", ["SUCCESS"] = "#30d158", ["WARN"] = "#f0b545",
        ["DANGER"] = "#ff6b6b",
    };

    private static readonly Dictionary<string, string> LightBase = new()
    {
        ["SIDE"] = "#ebebec", ["BG"] = "#f4f4f5", ["PANEL"] = "#ffffff", ["PANEL2"] = "#f3f3f5",
        ["HOVER"] = "#f1f1f3", ["HOVER2"] = "#e6e6e9", ["BORDER"] = "#e0e0e3", ["TRACK"] = "#c9c9ce",
        ["FG"] = "#1b1b1e", ["MUTED"] = "#5b5b61", ["DIM"] = "#8b8b91", ["TITLE"] = "#0d0d0f",
        ["SIDE_HOVER"] = "#e0e0e3", ["THUMB"] = "#c4c4c9", ["SUCCESS"] = "#1a8f3a", ["WARN"] = "#9a5b00",
        ["DANGER"] = "#c42b1c",
    };

    /// <summary>Vurgu rengine kaydırılmayan roller.</summary>
    private static readonly HashSet<string> Keep = new() { "TITLE", "SUCCESS", "WARN", "DANGER" };

    public static readonly IReadOnlyList<Theme> Themes = new List<Theme>
    {
        new("purple", "Mor", true, "#a97bff", "#bb95ff", "#12061f", 0.06),
        new("nvidia", "NVIDIA", true, "#76b900", "#87cc10", "#0b1100", 0.03),
        new("ocean", "Gece mavisi", true, "#4d9cff", "#6aafff", "#03101f", 0.06),
        new("red", "Kızıl", true, "#ff5465", "#ff7180", "#1f0407", 0.05),
        new("amber", "Gün batımı", true, "#ff9e2f", "#ffb45c", "#1f1000", 0.05),
        new("teal", "Turkuaz", true, "#2ec4b6", "#4fd6c9", "#03201d", 0.06),
        new("pink", "Pembe", true, "#ff6fae", "#ff8cbf", "#22040f", 0.05),
        new("gold", "Altın", true, "#e8b923", "#f2ca4a", "#1f1700", 0.04),
        new("oled", "OLED siyah", true, "#ededed", "#ffffff", "#000000", 0, new()
        {
            ["SIDE"] = "#000000", ["BG"] = "#000000", ["PANEL"] = "#0f0f10", ["PANEL2"] = "#070708",
            ["HOVER"] = "#19191a", ["HOVER2"] = "#262628", ["BORDER"] = "#212123", ["SIDE_HOVER"] = "#101011",
            ["THUMB"] = "#2b2b2d", ["TRACK"] = "#2e2e31",
        }),
        // Kış temaları (Görünüm'de ayrı bölüm; seçilince kar yağışı kendiliğinden açılır)
        new("winter", "Kış", true, "#8fd3ff", "#b0e0ff", "#04131f", 0.08, new()
        {
            ["SIDE"] = "#0f1824", ["BG"] = "#121c29", ["PANEL"] = "#192536", ["PANEL2"] = "#131e2c",
            ["HOVER"] = "#1f2d40", ["HOVER2"] = "#2a3b52", ["BORDER"] = "#24344a", ["SIDE_HOVER"] = "#16212f",
            ["THUMB"] = "#33455d", ["TRACK"] = "#3a4d66", ["FG"] = "#e6f0fa", ["MUTED"] = "#a5b6c8", ["DIM"] = "#71849a",
        }, Winter: true),
        new("newyear", "Yılbaşı", true, "#ef3b4a", "#ff5c69", "#ffffff", 0.03, new()
        {
            ["SIDE"] = "#0d1f16", ["SIDE_HOVER"] = "#14291e", ["BG"] = "#1c1a1b", ["PANEL"] = "#262223",
            ["PANEL2"] = "#1f1c1d", ["BORDER"] = "#3a2f2a", ["HOVER"] = "#2f2a2a", ["HOVER2"] = "#3d3433",
            ["WARN"] = "#f2c14e",
        }, Winter: true),
        new("frost", "Buz (açık)", false, "#2a86c9", "#3a95d8", "#ffffff", 0.05, new()
        {
            ["SIDE"] = "#e4eef7", ["BG"] = "#eef4fa", ["PANEL2"] = "#f1f6fb", ["SIDE_HOVER"] = "#d8e5f1",
        }, Winter: true),
        new("light", "Açık", false, "#3f7d00", "#4a8f05", "#ffffff", 0.02),
        new("light_blue", "Açık mavi", false, "#1f6fd1", "#2e7fe0", "#ffffff", 0.035),
        new("light_purple", "Lavanta", false, "#7447d6", "#8257e3", "#ffffff", 0.035),
    };

    public static Theme Current { get; private set; } = Themes[0];

    public static event Action? Changed;

    public static Dictionary<string, string> Palette(Theme t)
    {
        var baseColors = t.Dark ? DarkBase : LightBase;
        var d = baseColors.ToDictionary(kv => kv.Key, kv => Keep.Contains(kv.Key) ? kv.Value : Mix(kv.Value, t.Accent, t.Tint));
        if (t.Override != null)
            foreach (var kv in t.Override) d[kv.Key] = kv.Value;
        d["ACC"] = t.Accent;
        d["ACC_HI"] = t.AccentHi;
        d["ACC_TXT"] = t.AccentText;
        // Seçili kart / açık anahtar zemini: kartın rengi ile vurgu renginin karışımı
        d["ACC_SOFT"] = Mix(d["PANEL"], t.Accent, t.Dark ? 0.16 : 0.10);
        return d;
    }

    public static void Apply(string key)
    {
        var t = Themes.FirstOrDefault(x => x.Key == key) ?? Themes[0];
        Current = t;
        var p = Palette(t);
        var res = Application.Current.Resources;

        void Set(string brushKey, string role) => res[brushKey] = Brush(p[role]);

        Set("WindowBackgroundBrush", "BG");
        Set("SidebarBrush", "SIDE");
        Set("SidebarHoverBrush", "SIDE_HOVER");
        Set("CardBrush", "PANEL");
        Set("CardBorderBrush", "BORDER");
        Set("InsetBrush", "PANEL2");
        Set("HoverBrush", "HOVER");
        Set("SelectedBrush", "HOVER2");
        Set("ToggleOffBrush", "TRACK");
        Set("ScrollThumbBrush", "THUMB");
        Set("TextBrush", "FG");
        Set("TextMutedBrush", "MUTED");
        Set("TextDimBrush", "DIM");
        Set("TitleBrush", "TITLE");
        Set("AccentBrush", "ACC");
        Set("AccentHoverBrush", "ACC_HI");
        Set("AccentTextBrush", "ACC_TXT");
        Set("AccentSoftBrush", "ACC_SOFT");
        Set("SuccessBrush", "SUCCESS");
        Set("WarningBrush", "WARN");
        Set("DangerBrush", "DANGER");
        res["AccentColor"] = (Color)ColorConverter.ConvertFromString(p["ACC"]);

        foreach (Window w in Application.Current.Windows)
            if (w is MainWindow mw) mw.SetDarkTitleBar(t.Dark);

        Changed?.Invoke();
    }

    public static SolidColorBrush Brush(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    public static string Mix(string a, string b, double t)
    {
        var ca = (Color)ColorConverter.ConvertFromString(a);
        var cb = (Color)ColorConverter.ConvertFromString(b);
        byte M(byte x, byte y) => (byte)Math.Round(x + (y - x) * t);
        return $"#{M(ca.R, cb.R):x2}{M(ca.G, cb.G):x2}{M(ca.B, cb.B):x2}";
    }
}
