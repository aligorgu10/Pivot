using System.Diagnostics;
using System.Text;
using System.Text.Json;
using GameBooster.Models;
using static GameBooster.Services.NativeMethods;

namespace GameBooster.Services.Tweaks;

/// <summary>Yavaşlatılan bir işlemin eski hali. Geri almak için dosyaya kaydedilir.</summary>
public sealed class ThrottledProcess
{
    public int Pid { get; set; }
    /// <summary>İşlemin başlama zamanı: aynı numarayı sonradan başka bir işlem alırsa ona dokunmamak için.</summary>
    public long StartTime { get; set; }
    public string Name { get; set; } = "";
    public uint OldPriority { get; set; }
    public uint OldThrottleControl { get; set; }
    public uint OldThrottleState { get; set; }
}

/// <summary>
/// Arka plandaki uygulamaların önceliğini düşürür ve onları Verimlilik moduna (EcoQoS) alır.
/// Görev Yöneticisi'ndeki "Verimlilik modu" ile aynı şeydir. Sadece bu kullanıcının açtığı uygulamalara uygulanır.
/// Oyunlara, anti-cheat'e, Windows'un kendi işlemlerine ve "Tam hızda çalışsın" listesine dokunulmaz.
/// </summary>
public sealed class BackgroundAppsTweak : ITweak
{
    public const string TweakId = "bgapps";

    public string Id => TweakId;
    public string Title => "Arka plan uygulamalarını yavaşlat";
    public string Description =>
        "Arka plandaki uygulamaları düşük önceliğe ve Verimlilik moduna alır, işlemci oyuna kalır. " +
        "Oyunlara, anti-cheat'e, Windows'a ve \"Tam hızda çalışsın\" listesine dokunulmaz.";

    public TweakResult Apply(PerformanceSettings settings)
    {
        var list = new List<ThrottledProcess>();
        var skip = FindGameLikeProcesses();
        int me = Environment.ProcessId;
        int mySession = Process.GetCurrentProcess().SessionId;

        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    // 1) Sadece ada ve oturuma bakılır. Korunan işleme hiç bağlanılmaz.
                    if (p.Id == me || p.Id <= 4 || p.SessionId != mySession) continue;
                    var name = p.ProcessName;
                    if (ProcessCatalog.IsProtectedName(name)) continue;
                    if (settings.FullSpeedApps.Any(a => ProcessCatalog.MatchesApp(name, a))) continue;
                    if (skip.Contains(p.Id)) continue;

                    // 2) Dosya yolu okunur: Windows, oyun, anti-cheat, sürücü yazılımı ise dokunulmaz.
                    var entry = TryThrottle(p.Id, name);
                    if (entry != null) list.Add(entry);
                }
                catch
                {
                    // Erişilemeyen işlem: atla
                }
            }
        }

        var msg = list.Count == 0
            ? "Yavaşlatılacak arka plan uygulaması bulunamadı"
            : $"{list.Select(e => e.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()} arka plan uygulaması yavaşlatıldı ({list.Count} işlem)";
        return new TweakResult(JsonSerializer.Serialize(list), msg);
    }

    public string Revert(string backup, PerformanceSettings settings)
    {
        var list = Parse(backup);
        foreach (var e in list) Restore(e);
        return list.Count == 0 ? "" : "Arka plan uygulamaları eski hızına döndü";
    }

    public static List<ThrottledProcess> Parse(string backup)
    {
        try { return JsonSerializer.Deserialize<List<ThrottledProcess>>(backup) ?? new(); }
        catch { return new(); }
    }

    /// <summary>Bir işlemi eski önceliğine ve eski Verimlilik ayarına döndürür. İşlem kapanmışsa bir şey yapmaz.</summary>
    public static void Restore(ThrottledProcess e)
    {
        var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_SET_INFORMATION, false, e.Pid);
        if (h == IntPtr.Zero) return; // kapanmış
        try
        {
            if (GetStartTime(h) != e.StartTime) return; // aynı numara artık başka bir işlemde
            SetPriorityClass(h, e.OldPriority);
            var state = new PROCESS_POWER_THROTTLING_STATE
                { Version = 1, ControlMask = e.OldThrottleControl, StateMask = e.OldThrottleState };
            SetProcessInformation(h, ProcessPowerThrottling, ref state, SizeOfState);
        }
        finally { CloseHandle(h); }
    }

    private static ThrottledProcess? TryThrottle(int pid, string name)
    {
        var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_SET_INFORMATION, false, pid);
        if (h == IntPtr.Zero) return null; // yönetici olarak çalışan veya korumalı işlem: dokunamayız
        try
        {
            var path = GetPath(h);
            if (path == null || ProcessCatalog.IsProtectedPath(path)) return null;

            uint oldPriority = GetPriorityClass(h);
            // Yüksek / Gerçek zamanlı öncelik: uygulama bunu bilerek seçmiş (genelde ses veya giriş aygıtı). Dokunma.
            if (oldPriority is not (IDLE_PRIORITY_CLASS or BELOW_NORMAL_PRIORITY_CLASS
                                    or NORMAL_PRIORITY_CLASS or ABOVE_NORMAL_PRIORITY_CLASS))
                return null;

            var old = new PROCESS_POWER_THROTTLING_STATE { Version = 1 };
            if (!GetProcessInformation(h, ProcessPowerThrottling, ref old, SizeOfState))
                old = new PROCESS_POWER_THROTTLING_STATE { Version = 1 }; // okunamadıysa: Windows'a bırakılmış say

            bool alreadyEco = (old.ControlMask & old.StateMask & PROCESS_POWER_THROTTLING_EXECUTION_SPEED) != 0;
            if (oldPriority == IDLE_PRIORITY_CLASS && alreadyEco) return null; // zaten yavaş

            var entry = new ThrottledProcess
            {
                Pid = pid, StartTime = GetStartTime(h), Name = name, OldPriority = oldPriority,
                OldThrottleControl = old.ControlMask, OldThrottleState = old.StateMask,
            };

            var eco = new PROCESS_POWER_THROTTLING_STATE
            {
                Version = 1,
                ControlMask = old.ControlMask | PROCESS_POWER_THROTTLING_EXECUTION_SPEED,
                StateMask = old.StateMask | PROCESS_POWER_THROTTLING_EXECUTION_SPEED,
            };
            bool ok1 = SetPriorityClass(h, IDLE_PRIORITY_CLASS);
            bool ok2 = SetProcessInformation(h, ProcessPowerThrottling, ref eco, SizeOfState);
            if (!ok1 && !ok2) return null;
            return entry;
        }
        finally { CloseHandle(h); }
    }

    /// <summary>
    /// Oyun olabilecek işlemler: ön plandaki pencere ve ekranı tamamen kaplayan pencereler.
    /// Bunlara dokunulmaz (oyun klasörü tanınmasa bile).
    /// </summary>
    private static HashSet<int> FindGameLikeProcesses()
    {
        var result = new HashSet<int>();
        var fg = GetForegroundWindow();
        if (fg != IntPtr.Zero && GetWindowThreadProcessId(fg, out int fgPid) != 0) result.Add(fgPid);

        var shell = GetShellWindow();
        EnumWindows((hwnd, _) =>
        {
            if (hwnd == shell || !IsWindowVisible(hwnd) || !GetWindowRect(hwnd, out var r)) return true;
            var mon = MonitorFromWindow(hwnd, 2 /* MONITOR_DEFAULTTONEAREST */);
            var mi = new MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<MONITORINFO>() };
            if (mon == IntPtr.Zero || !GetMonitorInfo(mon, ref mi)) return true;
            var m = mi.rcMonitor;
            if (r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom
                && GetWindowThreadProcessId(hwnd, out int pid) != 0)
                result.Add(pid);
            return true;
        }, IntPtr.Zero);
        return result;
    }

    private static readonly int SizeOfState =
        System.Runtime.InteropServices.Marshal.SizeOf<PROCESS_POWER_THROTTLING_STATE>();

    private static long GetStartTime(IntPtr h) => GetProcessTimes(h, out var c, out _, out _, out _) ? c : 0;

    private static string? GetPath(IntPtr h)
    {
        var sb = new StringBuilder(1024);
        int size = sb.Capacity;
        return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString(0, size) : null;
    }
}
