using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace GameBooster.Services;

/// <summary>
/// Genel kısayol tuşları (F8 crosshair, F9 filtre, F10 göz koruma, F6 ses değiştirici).
/// Windows'un RegisterHotKey'i kullanılır: klavye kancası (hook) yok, oyuna hiçbir şey gönderilmez.
/// Valorant açıkken bütün kısayollar bırakılır (Suspended), böylece o tuşlar oyuna gider.
/// </summary>
public static class HotkeyService
{
    private sealed class Entry
    {
        public required string Id;
        public required string Title;
        public required Func<string> Get;
        public required Action<string> Set;
        public required Action Action;
        public int Number;
        public bool Registered;
    }

    private static readonly List<Entry> Entries = new();
    private static HwndSource? _window;
    private static bool _suspended;

    public static event Action? Changed;

    /// <summary>Valorant açıkken true: kısayollar çalışmaz, tuşlar oyuna gider.</summary>
    public static bool Suspended => _suspended;

    public static void Init()
    {
        if (_window != null) return;
        _window = new HwndSource(new HwndSourceParameters("PivotHotkey")
        {
            ParentWindow = new IntPtr(-3), // HWND_MESSAGE: ekranda hiç görünmez
            Width = 0, Height = 0, WindowStyle = 0,
        });
        _window.AddHook(Hook);
    }

    /// <summary>Yeni bir kısayol tanımlar ve hemen kaydeder.</summary>
    public static void Define(string id, string title, Func<string> get, Action<string> set, Action action)
    {
        Init();
        var e = new Entry { Id = id, Title = title, Get = get, Set = set, Action = action, Number = 0x4740 + Entries.Count };
        Entries.Add(e);
        if (!_suspended) Register(e);
        Changed?.Invoke();
    }

    public static IEnumerable<(string Id, string Title, string Keys, bool Active)> List() =>
        Entries.Select(e => (e.Id, e.Title, e.Get(), e.Registered));

    public static string KeysOf(string id) => Entries.FirstOrDefault(e => e.Id == id)?.Get() ?? "";
    public static bool IsActive(string id) => Entries.FirstOrDefault(e => e.Id == id)?.Registered ?? false;

    /// <summary>Kısayolu değiştirir. Hata varsa açıklamasını döndürür.</summary>
    public static string? Change(string id, string text)
    {
        var e = Entries.FirstOrDefault(x => x.Id == id);
        if (e == null) return "Bilinmeyen kısayol.";
        if (Parse(text) == null) return "Bu tuş kısayol olarak kullanılamaz.";
        var clash = Entries.FirstOrDefault(x => x != e && string.Equals(x.Get(), text, StringComparison.OrdinalIgnoreCase));
        if (clash != null) return $"\"{text}\" zaten {clash.Title} için kullanılıyor.";

        var old = e.Get();
        Unregister(e);
        e.Set(text);
        if (!_suspended && !Register(e))
        {
            e.Set(old);
            Register(e);
            return $"\"{text}\" başka bir program tarafından kullanılıyor. Başka bir tuş seç.";
        }
        SettingsService.Save();
        Changed?.Invoke();
        return null;
    }

    /// <summary>Valorant açılınca/kapanınca çağrılır.</summary>
    public static void SetSuspended(bool suspended)
    {
        if (_suspended == suspended) return;
        _suspended = suspended;
        foreach (var e in Entries)
        {
            if (suspended) Unregister(e);
            else Register(e);
        }
        Changed?.Invoke();
    }

    public static void Shutdown()
    {
        foreach (var e in Entries) Unregister(e);
        _window?.Dispose();
        _window = null;
    }

    // ----- Windows -----
    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_WIN = 8, MOD_NOREPEAT = 0x4000;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hwnd, int id);

    private static bool Register(Entry e)
    {
        if (e.Registered) return true;
        if (_window == null || Parse(e.Get()) is not { } hk) return false;
        e.Registered = RegisterHotKey(_window.Handle, e.Number, hk.Mods | MOD_NOREPEAT, hk.Vk);
        return e.Registered;
    }

    private static void Unregister(Entry e)
    {
        if (e.Registered && _window != null) UnregisterHotKey(_window.Handle, e.Number);
        e.Registered = false;
    }

    private static IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY)
        {
            var e = Entries.FirstOrDefault(x => x.Number == wParam.ToInt32());
            if (e != null)
            {
                try { e.Action(); } catch { }
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    /// <summary>"Ctrl+Shift+F8" → (değiştirici tuşlar, tuş kodu)</summary>
    public static (uint Mods, uint Vk)? Parse(string text)
    {
        uint mods = 0;
        Key? key = null;
        foreach (var part in text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            switch (part.ToUpperInvariant())
            {
                case "CTRL": mods |= MOD_CONTROL; break;
                case "ALT": mods |= MOD_ALT; break;
                case "SHIFT": mods |= MOD_SHIFT; break;
                case "WIN": mods |= MOD_WIN; break;
                default:
                    if (Enum.TryParse<Key>(part, true, out var k)) key = k;
                    else return null;
                    break;
            }
        }
        if (key is not { } kk) return null;
        int vk = KeyInterop.VirtualKeyFromKey(kk);
        return vk == 0 ? null : (mods, (uint)vk);
    }

    /// <summary>Basılan tuşlardan kısayol metni üretir (ör. "Ctrl+F8"). Sadece Ctrl/Alt/Shift'e basıldıysa null.</summary>
    public static string? TextOf(Key key, ModifierKeys mods)
    {
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin or Key.None or Key.System)
            return null;
        var parts = new List<string>();
        if (mods.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (mods.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (mods.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (mods.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(key.ToString());
        return string.Join("+", parts);
    }
}
