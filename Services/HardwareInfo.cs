using System.Collections.Concurrent;

namespace GameBooster.Services;

public enum GpuVendor { Nvidia, Amd, Intel, Other }

/// <summary>
/// Bilgisayarın donanımını Windows'tan okur (hiçbir şey sabit yazılmaz): ekran kartları, monitörler,
/// NVIDIA özelliklerinin bu sürücüde çalışıp çalışmadığı. Her şey hata vermeden "yok" döner; program çökmez.
/// </summary>
public static class HardwareInfo
{
    public const string NvidiaOnly = "Bu özellik sadece NVIDIA kartlarda var";

    /// <summary>
    /// Sadece test için: ortam değişkeni PIVOT_TEST_NO_NVIDIA=1 → NVIDIA yokmuş gibi, PIVOT_TEST_NO_CABLE=1 → VB-Cable yokmuş gibi.
    /// Normal kullanımda bu değişkenler tanımlı olmaz, hiçbir etkisi yoktur.
    /// </summary>
    public static readonly bool TestNoNvidia = Environment.GetEnvironmentVariable("PIVOT_TEST_NO_NVIDIA") == "1";
    public static readonly bool TestNoCable = Environment.GetEnvironmentVariable("PIVOT_TEST_NO_CABLE") == "1";

    public static GpuVendor VendorOf(string? gpuName)
    {
        var n = gpuName ?? "";
        if (n.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) || n.Contains("GeForce", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Quadro", StringComparison.OrdinalIgnoreCase)) return GpuVendor.Nvidia;
        if (n.Contains("AMD", StringComparison.OrdinalIgnoreCase) || n.Contains("Radeon", StringComparison.OrdinalIgnoreCase)
            || n.Contains("ATI ", StringComparison.OrdinalIgnoreCase)) return GpuVendor.Amd;
        if (n.Contains("Intel", StringComparison.OrdinalIgnoreCase)) return GpuVendor.Intel;
        return GpuVendor.Other;
    }

    public static string VendorName(GpuVendor v) => v switch
    {
        GpuVendor.Nvidia => "NVIDIA",
        GpuVendor.Amd => "AMD",
        GpuVendor.Intel => "Intel",
        _ => "Diğer"
    };

    /// <summary>Monitör bağlı ekran kartlarının adları (tekrarsız).</summary>
    public static List<string> Gpus()
    {
        try
        {
            return DisplayService.GetMonitors().Select(m => m.Description).Where(s => !string.IsNullOrWhiteSpace(s))
                                 .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch { return new List<string>(); }
    }

    /// <summary>Bu monitör bir NVIDIA kartına bağlı ve NVIDIA sürücüsü (nvapi) çalışıyor mu?</summary>
    public static bool IsNvidia(MonitorInfo? monitor)
    {
        if (monitor == null) return false;
        try { return !TestNoNvidia && VendorOf(monitor.Description) == GpuVendor.Nvidia && NvApi.IsAvailable; }
        catch { return false; }
    }

    private static readonly ConcurrentDictionary<string, string?> CustomCheck = new();

    /// <summary>
    /// NVIDIA özel çözünürlük bu monitörde/sürücüde çalışır mı? Sürücüye zararsız bir soru sorulur (doğal çözünürlüğün
    /// sinyal bilgisi). Yapı sürümü uyuşmazsa ya da hata dönerse özellik kapatılır. Sonuç: null = çalışır, değilse sebep.
    /// </summary>
    public static string? CustomResolutionProblem(MonitorInfo? monitor, int nativeWidth, int nativeHeight, int hz)
    {
        if (monitor == null) return "Monitör bulunamadı";
        if (!IsNvidia(monitor)) return NvidiaOnly;
        return CustomCheck.GetOrAdd($"{monitor.DeviceName}|{nativeWidth}x{nativeHeight}@{hz}",
            _ => NvApi.ProbeCustomResolution(monitor.DeviceName, nativeWidth, nativeHeight, hz));
    }
}
